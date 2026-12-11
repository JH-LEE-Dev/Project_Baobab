using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 옵션 "캐릭터 강조 표시 - 실루엣". 캐릭터가 무언가(나무·이펙트 등)에 가려진 픽셀에만 한 가지 색을 칠한다.
/// 실루엣 모드인 CharacterHighlightOverlay가 Register한 동안에만 카메라 렌더 직전(beginCameraRendering)에 월드 카메라 렌더러에 끼워 넣는다.
/// 등록한 것이 없으면(끔·윤곽 모드) 구독조차 하지 않아 비용이 없다.
///
/// [판단] 모든 정렬 층을 그린 뒤(후처리 전) 캐릭터 둘레 사각형 안에서만:
///   1) 기대 색 A/B: 캐릭터 그림(Base Visuals 아래 스프라이트·도끼 궤적)을 원본 렌더러·재질·속성 블록 그대로
///      (플래시·무적 깜빡임·용암 빛 포함) 빈 텍스처에 그린다. 둘 다 조명을 받지 않아(Unlit) 화면에 그려진 색과 같은 값이 나온다.
///      A는 (정렬 층, 정렬 순서, 계층 순서) 순, B는 정렬 값이 같은 조각끼리만 계층 역순(엔진이 앞뒤를 정하지 않는 몸통·얼굴 등).
///   2) UI 덮임: WorldUI 층부터 위(월드 UI·메인 카메라 HUD)를 같은 사각형 안에만 다시 그려 덮인 칸을 구한다(UI는 가리는 것으로 보지 않는다).
///   3) 비교: 캐릭터가 불투명한 칸에서 최종 화면 색이 A·B 어느 쪽과도 다르면 가려진 칸.
///   4) 가려진 칸만 단색으로 칠한다.
/// 세부 조건(허용 오차, 반투명 칸 제외)은 CharacterOcclusionSilhouette.shader 참고.
/// </summary>
public sealed class CharacterOcclusionSilhouettePass : ScriptableRenderPass
{
    private const int ClearPass = 0;
    private const int ComparePass = 1;
    private const int CompositePass = 2;
    private const string UISortingLayerName = "WorldUI";
    private const float BoundsPadding = 2f / 32f; // 2픽셀(32 PPU)

    private static readonly int QuadRectID = Shader.PropertyToID("_QuadRect");
    private static readonly int QuadZID = Shader.PropertyToID("_QuadZ");
    private static readonly int SceneColorID = Shader.PropertyToID("_SceneColor");
    private static readonly int ExpectedAID = Shader.PropertyToID("_ExpectedA");
    private static readonly int ExpectedBID = Shader.PropertyToID("_ExpectedB");
    private static readonly int UICoverageID = Shader.PropertyToID("_UICoverage");
    private static readonly int OccludedMaskID = Shader.PropertyToID("_OccludedMask");
    private static readonly int SilhouetteColorID = Shader.PropertyToID("_SilhouetteColor");
    private static readonly ShaderTagId LightModeTag = new ShaderTagId("LightMode");
    private static readonly ShaderTagId Universal2DTag = new ShaderTagId("Universal2D");
    private static readonly ShaderTagId SRPDefaultUnlitTag = new ShaderTagId("SRPDefaultUnlit");
    private static readonly ShaderTagId UniversalForwardTag = new ShaderTagId("UniversalForward");

    // 2D 렌더러가 스프라이트·UI를 그릴 때 쓰는 패스 태그와 같다(DrawRenderer2DPass).
    private static readonly List<ShaderTagId> UIShaderTags = new List<ShaderTagId>
    {
        new ShaderTagId("Universal2D"),
        new ShaderTagId("SRPDefaultUnlit"),
        new ShaderTagId("UniversalForward"),
    };

    private static readonly List<CharacterHighlightOverlay> overlays = new List<CharacterHighlightOverlay>(2);
    private static CharacterOcclusionSilhouettePass instance;

    private static readonly Dictionary<Shader, int> drawPassCache = new Dictionary<Shader, int>(4);

    private Material material;
    private readonly List<Renderer> partsA = new List<Renderer>(16);
    private readonly List<Renderer> partsB = new List<Renderer>(16);
    private Bounds bounds;
    private Color silhouetteColor;

    private sealed class ExpectedPassData
    {
        public List<Renderer> parts;
        public Material material;
    }

    private sealed class UIPassData
    {
        public RendererListHandle rendererList;
        public Material material;
        public Rect scissor;
    }

    private sealed class ComparePassData
    {
        public TextureHandle sceneColor;
        public TextureHandle expectedA;
        public TextureHandle expectedB;
        public TextureHandle uiCoverage;
        public Material material;
        public MaterialPropertyBlock properties;
    }

    private sealed class CompositePassData
    {
        public TextureHandle occludedMask;
        public Material material;
        public MaterialPropertyBlock properties;
        public Color color;
    }

    private readonly MaterialPropertyBlock compareProperties = new MaterialPropertyBlock();
    private readonly MaterialPropertyBlock compositeProperties = new MaterialPropertyBlock();

    private CharacterOcclusionSilhouettePass(Shader _shader)
    {
        renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
        material = CoreUtils.CreateEngineMaterial(_shader);
    }

    /// <summary>
    /// 실루엣 모드가 된 강조 표시 컴포넌트를 등록한다. 첫 등록 때 렌더 구독을 시작한다.
    /// </summary>
    public static void Register(CharacterHighlightOverlay _overlay, Shader _shader)
    {
        if (null == _overlay || null == _shader || true == overlays.Contains(_overlay)) return;

        if (null == instance) instance = new CharacterOcclusionSilhouettePass(_shader);
        overlays.Add(_overlay);
        if (1 == overlays.Count) RenderPipelineManager.beginCameraRendering += HandleBeginCameraRendering;
    }

    /// <summary>
    /// 등록을 푼다. 마지막 등록이 풀리면 구독과 재질을 정리한다.
    /// </summary>
    public static void Unregister(CharacterHighlightOverlay _overlay)
    {
        if (false == overlays.Remove(_overlay)) return;
        if (0 != overlays.Count) return;

        RenderPipelineManager.beginCameraRendering -= HandleBeginCameraRendering;
        if (null != instance)
        {
            CoreUtils.Destroy(instance.material);
            instance = null;
        }
    }

    private static void HandleBeginCameraRendering(ScriptableRenderContext _context, Camera _camera)
    {
        if (null == instance || null == instance.material) return;
        if (CameraType.Game != _camera.cameraType) return;
        if (false == instance.Gather(_camera)) return;
        if (false == _camera.TryGetComponent(out UniversalAdditionalCameraData cameraData)) return;
        if (CameraRenderType.Base != cameraData.renderType || null == cameraData.scriptableRenderer) return;

        cameraData.scriptableRenderer.EnqueuePass(instance);
    }

    // 이 카메라가 그리는 캐릭터의 보이는 스프라이트를 모으고 둘레 사각형을 구한다. 그릴 것이 없으면 false.
    private bool Gather(Camera _camera)
    {
        partsA.Clear();
        partsB.Clear();
        bool bHasBounds = false;

        for (int i = 0; i < overlays.Count; i++)
        {
            CharacterHighlightOverlay overlay = overlays[i];
            if (null == overlay) continue;
            if (0 == (_camera.cullingMask & (1 << overlay.gameObject.layer))) continue;

            int start = partsA.Count;
            overlay.CollectSilhouetteParts(partsA, partsB);
            if (start == partsA.Count) continue;

            if (false == bHasBounds) silhouetteColor = overlay.SilhouetteColor;
            for (int p = start; p < partsA.Count; p++)
            {
                Bounds partBounds = partsA[p].bounds;
                if (false == bHasBounds)
                {
                    bounds = partBounds;
                    bHasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(partBounds);
                }
            }
        }

        if (false == bHasBounds) return false;
        bounds.Expand(new Vector3(BoundsPadding * 2f, BoundsPadding * 2f, 0f));
        return true;
    }

    public override void RecordRenderGraph(RenderGraph _renderGraph, ContextContainer _frameData)
    {
        UniversalResourceData resourceData = _frameData.Get<UniversalResourceData>();
        if (true == resourceData.isActiveTargetBackBuffer) return; // 화면 색을 텍스처로 읽을 수 없다

        UniversalCameraData cameraData = _frameData.Get<UniversalCameraData>();
        UniversalRenderingData renderingData = _frameData.Get<UniversalRenderingData>();
        UniversalLightData lightData = _frameData.Get<UniversalLightData>();

        TextureHandle sceneColor = resourceData.activeColorTexture;
        if (false == sceneColor.IsValid()) return;

        TextureDesc desc = _renderGraph.GetTextureDesc(sceneColor);
        desc.depthBufferBits = DepthBits.None;
        desc.msaaSamples = MSAASamples.None;
        desc.bindTextureMS = false;
        desc.clearBuffer = false;
        desc.enableRandomWrite = false;
        desc.useMipMap = false;
        desc.autoGenerateMips = false;
        desc.filterMode = FilterMode.Point;
        desc.format = GraphicsFormat.R16G16B16A16_SFloat;
        desc.name = "CharacterSilhouette_ExpectedA";
        TextureHandle expectedA = _renderGraph.CreateTexture(desc);
        desc.name = "CharacterSilhouette_ExpectedB";
        TextureHandle expectedB = _renderGraph.CreateTexture(desc);
        desc.name = "CharacterSilhouette_UICoverage";
        TextureHandle uiCoverage = _renderGraph.CreateTexture(desc);
        desc.format = GraphicsFormat.R8_UNorm;
        desc.name = "CharacterSilhouette_OccludedMask";
        TextureHandle occludedMask = _renderGraph.CreateTexture(desc);

        material.SetVector(QuadRectID, new Vector4(bounds.min.x, bounds.min.y, bounds.max.x, bounds.max.y));
        material.SetFloat(QuadZID, bounds.center.z);

        RecordExpected(_renderGraph, "CharacterSilhouette Expected A", expectedA, partsA);
        RecordExpected(_renderGraph, "CharacterSilhouette Expected B", expectedB, partsB);

        // UI 덮임
        using (IRasterRenderGraphBuilder builder = _renderGraph.AddRasterRenderPass("CharacterSilhouette UI Coverage", out UIPassData passData))
        {
            DrawingSettings drawSettings = RenderingUtils.CreateDrawingSettings(UIShaderTags, renderingData, cameraData, lightData, SortingCriteria.CommonTransparent);
            FilteringSettings filterSettings = new FilteringSettings(RenderQueueRange.all)
            {
                sortingLayerRange = new SortingLayerRange((short)SortingLayer.GetLayerValueFromName(UISortingLayerName), short.MaxValue)
            };
            passData.rendererList = _renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, drawSettings, filterSettings));
            passData.material = material;
            passData.scissor = GetPixelRect(cameraData.camera, desc.width, desc.height);

            builder.UseRendererList(passData.rendererList);
            builder.SetRenderAttachment(uiCoverage, 0);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc((UIPassData _data, RasterGraphContext _context) =>
            {
                _context.cmd.DrawProcedural(Matrix4x4.identity, _data.material, ClearPass, MeshTopology.Triangles, 6);
                _context.cmd.EnableScissorRect(_data.scissor);
                _context.cmd.DrawRendererList(_data.rendererList);
                _context.cmd.DisableScissorRect();
            });
        }

        // 비교
        using (IRasterRenderGraphBuilder builder = _renderGraph.AddRasterRenderPass("CharacterSilhouette Compare", out ComparePassData passData))
        {
            passData.sceneColor = sceneColor;
            passData.expectedA = expectedA;
            passData.expectedB = expectedB;
            passData.uiCoverage = uiCoverage;
            passData.material = material;
            passData.properties = compareProperties;

            builder.UseTexture(sceneColor);
            builder.UseTexture(expectedA);
            builder.UseTexture(expectedB);
            builder.UseTexture(uiCoverage);
            builder.SetRenderAttachment(occludedMask, 0);
            builder.SetRenderFunc((ComparePassData _data, RasterGraphContext _context) =>
            {
                _data.properties.SetTexture(SceneColorID, (RTHandle)_data.sceneColor);
                _data.properties.SetTexture(ExpectedAID, (RTHandle)_data.expectedA);
                _data.properties.SetTexture(ExpectedBID, (RTHandle)_data.expectedB);
                _data.properties.SetTexture(UICoverageID, (RTHandle)_data.uiCoverage);
                _context.cmd.DrawProcedural(Matrix4x4.identity, _data.material, ComparePass, MeshTopology.Triangles, 6, 1, _data.properties);
            });
        }

        // 가려진 칸만 단색
        using (IRasterRenderGraphBuilder builder = _renderGraph.AddRasterRenderPass("CharacterSilhouette Composite", out CompositePassData passData))
        {
            passData.occludedMask = occludedMask;
            passData.material = material;
            passData.properties = compositeProperties;
            passData.color = silhouetteColor;

            builder.UseTexture(occludedMask);
            builder.SetRenderAttachment(sceneColor, 0);
            builder.SetRenderFunc((CompositePassData _data, RasterGraphContext _context) =>
            {
                _data.properties.SetTexture(OccludedMaskID, (RTHandle)_data.occludedMask);
                _data.properties.SetColor(SilhouetteColorID, _data.color);
                _context.cmd.DrawProcedural(Matrix4x4.identity, _data.material, CompositePass, MeshTopology.Triangles, 6, 1, _data.properties);
            });
        }
    }

    private void RecordExpected(RenderGraph _renderGraph, string _name, TextureHandle _target, List<Renderer> _parts)
    {
        using (IRasterRenderGraphBuilder builder = _renderGraph.AddRasterRenderPass(_name, out ExpectedPassData passData))
        {
            passData.parts = _parts;
            passData.material = material;

            builder.SetRenderAttachment(_target, 0);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc((ExpectedPassData _data, RasterGraphContext _context) =>
            {
                _context.cmd.DrawProcedural(Matrix4x4.identity, _data.material, ClearPass, MeshTopology.Triangles, 6);
                for (int i = 0; i < _data.parts.Count; i++)
                {
                    Renderer part = _data.parts[i];
                    if (null == part) continue;
                    Material partMaterial = part.sharedMaterial;
                    if (null == partMaterial) continue;
                    int shaderPass = GetDrawPass(partMaterial.shader);
                    if (shaderPass < 0) continue;
                    _context.cmd.DrawRenderer(part, partMaterial, 0, shaderPass);
                }
            });
        }
    }

    // 캐릭터 둘레 사각형의 픽셀 범위(왼쪽 아래 원점). 가위 사각형으로 UI 다시 그리기를 이 범위로 줄인다.
    private Rect GetPixelRect(Camera _camera, int _width, int _height)
    {
        Vector3 min = _camera.WorldToViewportPoint(new Vector3(bounds.min.x, bounds.min.y, bounds.center.z));
        Vector3 max = _camera.WorldToViewportPoint(new Vector3(bounds.max.x, bounds.max.y, bounds.center.z));

        float xMin = Mathf.Floor(Mathf.Min(min.x, max.x) * _width) - 1f;
        float yMin = Mathf.Floor(Mathf.Min(min.y, max.y) * _height) - 1f;
        float xMax = Mathf.Ceil(Mathf.Max(min.x, max.x) * _width) + 1f;
        float yMax = Mathf.Ceil(Mathf.Max(min.y, max.y) * _height) + 1f;

        xMin = Mathf.Clamp(xMin, 0f, _width);
        yMin = Mathf.Clamp(yMin, 0f, _height);
        xMax = Mathf.Clamp(xMax, 0f, _width);
        yMax = Mathf.Clamp(yMax, 0f, _height);
        return new Rect(xMin, yMin, Mathf.Max(0f, xMax - xMin), Mathf.Max(0f, yMax - yMin));
    }

    // 2D 렌더러가 이 셰이더로 그리는 패스: Universal2D가 있으면 그것, 없으면 첫 SRPDefaultUnlit(LightMode 없음 포함)·UniversalForward 패스.
    private static int GetDrawPass(Shader _shader)
    {
        if (null == _shader) return -1;
        if (true == drawPassCache.TryGetValue(_shader, out int pass)) return pass;

        pass = -1;
        int fallback = -1;
        for (int i = 0; i < _shader.passCount; i++)
        {
            ShaderTagId lightMode = _shader.FindPassTagValue(i, LightModeTag);
            if (Universal2DTag == lightMode)
            {
                pass = i;
                break;
            }
            if (fallback < 0 && (ShaderTagId.none == lightMode || SRPDefaultUnlitTag == lightMode || UniversalForwardTag == lightMode)) fallback = i;
        }
        if (pass < 0) pass = fallback;
        drawPassCache[_shader] = pass;
        return pass;
    }
}
