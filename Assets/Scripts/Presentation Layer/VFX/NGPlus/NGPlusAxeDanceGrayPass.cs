using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// [새 게임+ 전용] 도끼군무 액티브 동안 화면 전체를 한 번에 흑백으로 바꾸는 그리기 단계.
/// 모든 정렬 층을 그린 뒤 후처리 전에: 1) 화면을 복사하고 2) 색을 남길 것만 빈 텍스처에 다시 그린 뒤 3) 셰이더 하나로 배경만 흑백으로 바꾼다.
///
/// 색을 남길 것은 정렬 층과 물체 층으로 고른다: 위험 표시(Indicators)와 ShockWave~Portal의 이펙트·캐릭터(흑백인 물체 층은 뺀다), WorldUI부터 위.
/// 화면을 되비치는 것(블랙홀·열기 왜곡)도 실제 화면처럼 휘도록, Objects 층까지 다시 그린 것을 복사해 두고 그 위 층에 캡처 텍스처로 묶는다.
/// 앞의 두 묶음에서 흑백으로 둘 렌더러는 NGPlusAxeDanceGrayMask가 렌더링 레이어로 표시해 둔다.
/// 세기가 0보다 큰 동안에만 구독해 카메라에 끼워 넣는다. CharacterOcclusionSilhouettePass의 색이 흑백이 되지 않게 그보다 하나 앞에서 그린다.
/// </summary>
public sealed class NGPlusAxeDanceGrayPass : ScriptableRenderPass
{
    private const int CopyPass = 0;
    private const int GroundPass = 1;
    private const int WaterPass = 2;
    private const uint DefaultRenderingLayer = 1u << 0;

    private static readonly int SceneId = Shader.PropertyToID("_GrayScene");
    private static readonly int KeepId = Shader.PropertyToID("_GrayKeep");
    private static readonly int ToneId = Shader.PropertyToID("_GrayTone");
    private static readonly int LavaId = Shader.PropertyToID("_GrayLava");
    private static readonly int CaptureId = Shader.PropertyToID("_CameraSortingLayerTexture");

    // 화면에 그려지는 순서가 같도록 2D 렌더러가 쓰는 패스 태그를 쓴다
    private static readonly List<ShaderTagId> KeepShaderTags = new List<ShaderTagId>
    {
        new ShaderTagId("SRPDefaultUnlit"),
        new ShaderTagId("Universal2D"),
    };

    private sealed class CopyData
    {
        public TextureHandle source;
        public Material material;
        public MaterialPropertyBlock properties;
    }

    private sealed class KeepData
    {
        public TextureHandle capture;     // 그리는 동안 화면 캡처 자리에 묶을 것
        public TextureHandle black;       // 그린 뒤 묶어 둘 것
        public RendererListHandle first;
        public RendererListHandle second;
    }

    private sealed class MixData
    {
        public TextureHandle scene;
        public TextureHandle keep;
        public Material material;
        public MaterialPropertyBlock properties;
        public Vector4 tone;
        public Vector4 lava;
    }

    private static int grayObjectLayers;

    /// <summary>색을 남기지 않는 물체 층. 이 층의 렌더러는 표시하지 않아도 흑백이 된다.</summary>
    public static int GrayObjectLayers
    {
        get
        {
            if (0 == grayObjectLayers) grayObjectLayers = LayerMask.GetMask("Tree", "Item", "Machine", "Portal", "Dirt", "ColliderTiles", "TreeShadow", "Water", "Animals", "NPC", "Outline");
            return grayObjectLayers;
        }
    }

    //외부 의존성
    private readonly Material material;

    //내부 의존성
    private readonly MaterialPropertyBlock copyProperties = new MaterialPropertyBlock();
    private readonly MaterialPropertyBlock mixProperties = new MaterialPropertyBlock();
    private readonly System.Action<ScriptableRenderContext, Camera> onBeginCamera;
    private readonly SortingLayerRange indicatorRange;
    private readonly SortingLayerRange captureRange;   // ShockWave~Objects. 화면 캡처에 들어가는 쪽
    private readonly SortingLayerRange effectRange;    // FlyingItem~Portal. 캡처를 읽어 휠 수 있는 쪽
    private readonly SortingLayerRange uiRange;

    //상태 변수
    private Camera targetCamera;
    private Vector4 tone;
    private Vector4 lava;
    private bool bSubscribed;

    public NGPlusAxeDanceGrayPass(Material _material)
    {
        material = _material;
        renderPassEvent = (RenderPassEvent)((int)RenderPassEvent.BeforeRenderingPostProcessing - 1);
        onBeginCamera = OnBeginCameraRendering;

        short indicators = (short)SortingLayer.GetLayerValueFromName("Indicators");
        indicatorRange = new SortingLayerRange(indicators, indicators);
        // 두 범위의 경계는 URP 캡처 경계(Renderer2D.asset의 m_CameraSortingLayersTextureBound = Objects)와 같아야 되비치는 것이 실제 화면처럼 보인다
        captureRange = new SortingLayerRange((short)SortingLayer.GetLayerValueFromName("ShockWave"), (short)SortingLayer.GetLayerValueFromName("Objects"));
        effectRange = new SortingLayerRange((short)SortingLayer.GetLayerValueFromName("FlyingItem"), (short)SortingLayer.GetLayerValueFromName("Portal"));
        uiRange = new SortingLayerRange((short)SortingLayer.GetLayerValueFromName("WorldUI"), short.MaxValue);
    }

    /// <summary>
    /// _camera의 화면을 _tone.x(0~1)만큼 흑백으로 바꾼다. 나머지 값의 뜻은 셰이더(_GrayTone, _GrayLava)와 같다.
    /// 세기가 0이거나 _camera가 없으면 끈다.
    /// </summary>
    public void Set(Vector4 _tone, Vector4 _lava, Camera _camera)
    {
        tone = _tone;
        lava = _lava;
        targetCamera = _camera;
        Subscribe(0f < _tone.x && null != _camera);
    }

    public void Release()
    {
        targetCamera = null;
        Subscribe(false);
    }

    public override void RecordRenderGraph(RenderGraph _renderGraph, ContextContainer _frameData)
    {
        UniversalResourceData resourceData = _frameData.Get<UniversalResourceData>();
        if (true == resourceData.isActiveTargetBackBuffer) return; // 화면 색 버퍼는 읽을 수 없다

        TextureHandle sceneColor = resourceData.activeColorTexture;
        TextureHandle sceneDepth = resourceData.activeDepthTexture;
        if (false == sceneColor.IsValid() || false == sceneDepth.IsValid()) return;

        UniversalCameraData cameraData = _frameData.Get<UniversalCameraData>();
        UniversalRenderingData renderingData = _frameData.Get<UniversalRenderingData>();
        UniversalLightData lightData = _frameData.Get<UniversalLightData>();

        TextureDesc desc = _renderGraph.GetTextureDesc(sceneColor);
        desc.depthBufferBits = DepthBits.None;
        desc.msaaSamples = MSAASamples.None;
        desc.bindTextureMS = false;
        desc.clearBuffer = false;
        desc.filterMode = FilterMode.Point;
        desc.name = "NGPlusAxeDanceGray_Scene";
        TextureHandle scene = _renderGraph.CreateTexture(desc);
        desc.name = "NGPlusAxeDanceGray_Keep";
        desc.clearBuffer = true;
        desc.clearColor = Color.clear;
        TextureHandle keep = _renderGraph.CreateTexture(desc);
        desc.name = "NGPlusAxeDanceGray_Capture";
        desc.clearBuffer = false;
        desc.filterMode = FilterMode.Bilinear; // URP의 화면 캡처와 같다
        TextureHandle capture = _renderGraph.CreateTexture(desc);

        AddCopyPass(_renderGraph, "NGPlusAxeDanceGray Copy", sceneColor, scene);

        DrawingSettings drawSettings = RenderingUtils.CreateDrawingSettings(KeepShaderTags, renderingData, cameraData, lightData, SortingCriteria.CommonTransparent);
        FilteringSettings indicators = new FilteringSettings(RenderQueueRange.all, ~GrayObjectLayers, DefaultRenderingLayer) { sortingLayerRange = indicatorRange };
        FilteringSettings lower = new FilteringSettings(RenderQueueRange.all, ~GrayObjectLayers, DefaultRenderingLayer) { sortingLayerRange = captureRange };
        FilteringSettings upper = new FilteringSettings(RenderQueueRange.all, ~GrayObjectLayers, DefaultRenderingLayer) { sortingLayerRange = effectRange };
        FilteringSettings ui = new FilteringSettings(RenderQueueRange.all) { sortingLayerRange = uiRange };
        TextureHandle black = _renderGraph.defaultResources.blackTexture;

        // 캡처에 들어가는 쪽을 그리는 동안에는 캡처가 아직 없으므로 검은 화면을 비추게 한다
        AddKeepPass(_renderGraph, "NGPlusAxeDanceGray Keep", keep, false, default, black,
            _renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, drawSettings, indicators)),
            _renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, drawSettings, lower)));
        AddCopyPass(_renderGraph, "NGPlusAxeDanceGray Capture", keep, capture);
        // 2D 렌더러는 카메라를 그릴 때마다 캡처를 다시 묶지만, 임시 텍스처가 전역에 남지 않게 검은 텍스처로 바꿔 둔다
        AddKeepPass(_renderGraph, "NGPlusAxeDanceGray Keep Upper", keep, true, capture, black,
            _renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, drawSettings, upper)),
            _renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, drawSettings, ui)));

        using (IRasterRenderGraphBuilder builder = _renderGraph.AddRasterRenderPass("NGPlusAxeDanceGray Mix", out MixData passData))
        {
            passData.scene = scene;
            passData.keep = keep;
            passData.material = material;
            passData.properties = mixProperties;
            passData.tone = tone;
            passData.lava = lava;

            builder.UseTexture(scene);
            builder.UseTexture(keep);
            builder.SetRenderAttachment(sceneColor, 0);
            builder.SetRenderAttachmentDepth(sceneDepth, AccessFlags.Read);
            builder.SetRenderFunc(static (MixData _data, RasterGraphContext _context) =>
            {
                _data.properties.SetTexture(SceneId, (RTHandle)_data.scene);
                _data.properties.SetTexture(KeepId, (RTHandle)_data.keep);
                _data.properties.SetVector(ToneId, _data.tone);
                _data.properties.SetVector(LavaId, _data.lava);
                _context.cmd.DrawProcedural(Matrix4x4.identity, _data.material, GroundPass, MeshTopology.Triangles, 3, 1, _data.properties);
                _context.cmd.DrawProcedural(Matrix4x4.identity, _data.material, WaterPass, MeshTopology.Triangles, 3, 1, _data.properties);
            });
        }
    }

    private void AddCopyPass(RenderGraph _renderGraph, string _name, TextureHandle _source, TextureHandle _destination)
    {
        using (IRasterRenderGraphBuilder builder = _renderGraph.AddRasterRenderPass(_name, out CopyData passData))
        {
            passData.source = _source;
            passData.material = material;
            passData.properties = copyProperties;

            builder.UseTexture(_source);
            builder.SetRenderAttachment(_destination, 0);
            builder.SetRenderFunc(static (CopyData _data, RasterGraphContext _context) =>
            {
                _data.properties.SetTexture(SceneId, (RTHandle)_data.source);
                _context.cmd.DrawProcedural(Matrix4x4.identity, _data.material, CopyPass, MeshTopology.Triangles, 3, 1, _data.properties);
            });
        }
    }

    // _keep에 이어 그린다(지우는 것은 처음 쓸 때 한 번이다)
    private static void AddKeepPass(RenderGraph _renderGraph, string _name, TextureHandle _keep, bool _bCopied, TextureHandle _capture, TextureHandle _black, RendererListHandle _first, RendererListHandle _second)
    {
        using (IRasterRenderGraphBuilder builder = _renderGraph.AddRasterRenderPass(_name, out KeepData passData))
        {
            passData.capture = true == _bCopied ? _capture : _black;
            passData.black = _black;
            passData.first = _first;
            passData.second = _second;

            builder.UseTexture(_black);
            if (true == _bCopied) builder.UseTexture(_capture);
            builder.UseRendererList(_first);
            builder.UseRendererList(_second);
            builder.SetRenderAttachment(_keep, 0, AccessFlags.ReadWrite);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc(static (KeepData _data, RasterGraphContext _context) =>
            {
                _context.cmd.SetGlobalTexture(CaptureId, _data.capture);
                _context.cmd.DrawRendererList(_data.first);
                _context.cmd.DrawRendererList(_data.second);
                _context.cmd.SetGlobalTexture(CaptureId, _data.black);
            });
        }
    }

    private void Subscribe(bool _bOn)
    {
        if (_bOn == bSubscribed) return;
        bSubscribed = _bOn;
        if (true == _bOn) RenderPipelineManager.beginCameraRendering += onBeginCamera;
        else RenderPipelineManager.beginCameraRendering -= onBeginCamera;
    }

    private void OnBeginCameraRendering(ScriptableRenderContext _context, Camera _camera)
    {
        if (_camera != targetCamera || null == material) return;
        if (false == _camera.TryGetComponent(out UniversalAdditionalCameraData cameraData) || null == cameraData.scriptableRenderer) return;

        cameraData.scriptableRenderer.EnqueuePass(this);
    }
}
