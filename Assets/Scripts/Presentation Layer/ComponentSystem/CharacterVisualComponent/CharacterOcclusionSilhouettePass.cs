using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 옵션 "캐릭터 강조 표시 - 실루엣". 캐릭터가 물체(나무·바위·건물·차량 등)에 가려진 픽셀에만 한 가지 색을 칠한다.
/// 이펙트·파티클·화면을 덮는 연출(구름 그림자 등)·캐릭터 색 변화(나무 그늘)는 가림으로 보지 않는다
/// (이펙트 속에서 캐릭터를 찾는 일은 윤곽선 모드가 맡는다).
/// 실루엣 모드인 CharacterHighlightOverlay가 Register한 동안에만 카메라 렌더 직전(beginCameraRendering)에 월드 카메라 렌더러에 끼워 넣는다.
/// 등록한 것이 없으면(끔·윤곽 모드) 구독조차 하지 않아 비용이 없다.
///
/// [가림 물체] 정렬기(CustomSortable)로 y 정렬되는 월드 물체 중 움직이거나 줍는 것(아이템·부메랑·드론·동물·NPC)과 캐릭터 자신을 뺀 것
///   (IsOccluderSortable). 그 정렬기가 정렬하는 스프라이트(정렬 그룹이 있으면 그룹 아래 스프라이트) 중
///   캐릭터보다 뒤에 그려지고(정렬 층·순서가 더 큼, 같으면 엔진이 앞뒤를 정하지 않으므로 뺀다) 캐릭터 둘레와 겹치는 것만 쓴다.
///
/// [판단] 모든 정렬 층을 그린 뒤(후처리 전) 캐릭터 둘레 사각형 안에서만:
///   1) 캐릭터 그림: Base Visuals 아래 스프라이트·도끼 궤적을 원본 렌더러·재질·속성 블록 그대로(무적 깜빡임 투명도 포함) 빈 텍스처에 그린다.
///   2) 물체 그림: 위 가림 물체 스프라이트를 원본 재질 그대로 다른 빈 텍스처에 그린다(바람 흔들림 등 정점 움직임이 화면과 같다).
///      DrawRenderer는 SpriteRenderer.color를 넣지 않으므로 반투명해진 나무(TreeFadeMask)도 불투명하게 찍힌다 - 그 뒤의 캐릭터는 가려진 것으로 본다.
///   3) UI 덮임: WorldUI 층부터 위(월드 UI·메인 카메라 HUD)를 같은 사각형 안에만 다시 그려 덮인 칸을 구한다(UI 위는 칠하지 않는다).
///      윤곽선 모드 조각(OutlineOverlayRenderingLayer)은 UI가 아니므로 뺀다 - 윤곽선+실루엣 모드에서는 그 위에 칠한다.
///   4) 캐릭터 그림과 물체 그림이 겹치는 칸만 단색으로 칠한다.
/// 세부 조건(문턱값)은 CharacterOcclusionSilhouette.shader 참고.
/// </summary>
public sealed class CharacterOcclusionSilhouettePass : ScriptableRenderPass
{
    private const int ClearPass = 0;
    private const int MaskPass = 1;
    private const int CompositePass = 2;
    private const string UISortingLayerName = "WorldUI";
    private const float BoundsPadding = 2f / 32f; // 2픽셀(32 PPU)
    private const int OccluderCacheLimit = 4096;

    /// <summary>
    /// 윤곽선 모드 조각(CharacterHighlightOverlay가 WorldUI 층에 그리는 캐릭터 복사본·윤곽)이 쓰는 렌더링 레이어.
    /// UI 덮임 계산은 이 레이어를 뺀다(윤곽선+실루엣 모드에서 조각을 UI로 보면 캐릭터 위를 하나도 칠하지 못한다).
    /// </summary>
    public const uint OutlineOverlayRenderingLayer = 1u << 31;
    // 한 프레임에 그림 범위를 다시 재는 정렬기 수(ReachRefreshPerFrame). 숲의 정렬기 약 670개를 약 40프레임에 한 바퀴 돈다.
    private const int ReachRefreshPerFrame = 16;

    private static readonly int QuadRectID = Shader.PropertyToID("_QuadRect");
    private static readonly int QuadZID = Shader.PropertyToID("_QuadZ");
    private static readonly int CharacterCoverageID = Shader.PropertyToID("_CharacterCoverage");
    private static readonly int OccluderCoverageID = Shader.PropertyToID("_OccluderCoverage");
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
    private readonly List<Renderer> characterParts = new List<Renderer>(16);
    private readonly List<Renderer> occluderParts = new List<Renderer>(16);
    private readonly List<CustomSortable> sortableBuffer = new List<CustomSortable>(256);
    private readonly List<SpriteRenderer> groupScratch = new List<SpriteRenderer>(16);
    // 정렬기마다 가림 물체인지(구성 요소로 정해지고 바뀌지 않는다). 풀에서 다시 쓰이므로 키는 그대로 남는다.
    private readonly Dictionary<CustomSortable, bool> occluderSortableCache = new Dictionary<CustomSortable, bool>(256);
    private Bounds bounds;
    private Color silhouetteColor;

    // 가림 물체 그림이 지면 위치(GroundPosition)에서 뻗는 최대 거리(월드 단위). 렌더러마다 확인하기 전에 정렬기 단위로 먼 것을 거른다.
    // 처음 값은 마을·1~2스테이지 실측 최대(위 2.13, 아래 1.87, 옆 2.44)에 여유를 둔 값이고,
    // 매 프레임 일부 정렬기의 실제 그림 범위를 다시 재어 더 큰 것이 나오면 늘린다(줄이지 않고, 모드를 껐다 켜도 유지). 그래서 새로 큰 물체가 생겨도 한 바퀴 안에 맞춰진다.
    private static float reachUp = 4f;
    private static float reachDown = 3f;
    private static float reachSide = 3.5f;
    private int reachRefreshCursor;

    private sealed class CoveragePassData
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

    private sealed class MaskPassData
    {
        public TextureHandle characterCoverage;
        public TextureHandle occluderCoverage;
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

    private readonly MaterialPropertyBlock maskProperties = new MaterialPropertyBlock();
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

    // 이 카메라가 그리는 캐릭터의 보이는 그림과 그 앞을 가리는 물체 그림을 모으고 둘레 사각형을 구한다. 가리는 것이 없으면 false.
    private bool Gather(Camera _camera)
    {
        characterParts.Clear();
        occluderParts.Clear();
        bool bHasBounds = false;

        for (int i = 0; i < overlays.Count; i++)
        {
            CharacterHighlightOverlay overlay = overlays[i];
            if (null == overlay) continue;
            if (0 == (_camera.cullingMask & (1 << overlay.gameObject.layer))) continue;
            if (false == overlay.TryGetSortKey(out int sortLayer, out int sortOrder)) continue;

            int start = characterParts.Count;
            overlay.CollectSilhouetteParts(characterParts);
            if (start == characterParts.Count) continue;

            Bounds overlayBounds = characterParts[start].bounds;
            for (int p = start + 1; p < characterParts.Count; p++) overlayBounds.Encapsulate(characterParts[p].bounds);

            int occluderStart = occluderParts.Count;
            CollectOccluders(_camera, overlay, overlayBounds, sortLayer, sortOrder);
            if (occluderStart == occluderParts.Count)
            {
                // 가리는 물체가 없으면 이 캐릭터는 그리지 않는다.
                characterParts.RemoveRange(start, characterParts.Count - start);
                continue;
            }

            if (false == bHasBounds)
            {
                silhouetteColor = overlay.SilhouetteColor;
                bounds = overlayBounds;
                bHasBounds = true;
            }
            else
            {
                bounds.Encapsulate(overlayBounds);
            }
        }

        if (false == bHasBounds) return false;
        bounds.Expand(new Vector3(BoundsPadding * 2f, BoundsPadding * 2f, 0f));
        return true;
    }

    // 캐릭터 둘레(_area)와 겹치고 캐릭터보다 뒤에 그려지는 가림 물체 스프라이트를 occluderParts에 담는다.
    private void CollectOccluders(Camera _camera, CharacterHighlightOverlay _overlay, Bounds _area, int _sortLayer, int _sortOrder)
    {
        if (occluderSortableCache.Count > OccluderCacheLimit) occluderSortableCache.Clear();

        CustomSortable.CollectEnabled(sortableBuffer);
        RefreshReach();

        for (int i = 0; i < sortableBuffer.Count; i++)
        {
            CustomSortable sortable = sortableBuffer[i];
            if (null == sortable) continue;

            // 지면 위치에서 그림이 뻗을 수 있는 범위가 캐릭터 둘레에 닿지 않으면 렌더러를 볼 필요가 없다.
            Vector3 ground = sortable.GroundPosition;
            if (ground.x - reachSide > _area.max.x || ground.x + reachSide < _area.min.x) continue;
            if (ground.y - reachDown > _area.max.y || ground.y + reachUp < _area.min.y) continue;

            if (false == IsOccluderSortable(sortable, _overlay)) continue;

            SortingGroup group = sortable.SortingGroup;
            if (null != group && true == group.isActiveAndEnabled)
            {
                // 그룹 단위로 정렬되므로 그룹 값으로 앞뒤를 정하고, 그룹 아래 스프라이트를 모두 쓴다.
                if (false == IsDrawnAfter(group.sortingLayerID, group.sortingOrder, _sortLayer, _sortOrder)) continue;
                groupScratch.Clear();
                group.GetComponentsInChildren(false, groupScratch);
                for (int r = 0; r < groupScratch.Count; r++) TryAddOccluder(_camera, groupScratch[r], _area, false, 0, 0);
                groupScratch.Clear();
            }
            else
            {
                IReadOnlyList<SpriteRenderer> renderers = sortable.SortedRenderers;
                for (int r = 0; r < renderers.Count; r++) TryAddOccluder(_camera, renderers[r], _area, true, _sortLayer, _sortOrder);
            }
        }
        sortableBuffer.Clear();
    }

    // 정렬기 몇 개의 실제 그림 범위를 재어 reachUp·reachDown·reachSide를 늘린다(가림 물체로 보는 것만, 줄이지는 않는다).
    private void RefreshReach()
    {
        int count = sortableBuffer.Count;
        if (0 == count) return;

        int steps = Mathf.Min(ReachRefreshPerFrame, count);
        for (int k = 0; k < steps; k++)
        {
            reachRefreshCursor = (reachRefreshCursor + 1) % count;
            CustomSortable sortable = sortableBuffer[reachRefreshCursor];
            if (null == sortable || false == IsOccluderKind(sortable)) continue;

            Vector3 ground = sortable.GroundPosition;
            SortingGroup group = sortable.SortingGroup;
            if (null != group && true == group.isActiveAndEnabled)
            {
                groupScratch.Clear();
                group.GetComponentsInChildren(false, groupScratch);
                for (int r = 0; r < groupScratch.Count; r++) GrowReach(groupScratch[r], ground);
                groupScratch.Clear();
            }
            else
            {
                IReadOnlyList<SpriteRenderer> renderers = sortable.SortedRenderers;
                for (int r = 0; r < renderers.Count; r++) GrowReach(renderers[r], ground);
            }
        }
    }

    private void GrowReach(SpriteRenderer _renderer, Vector3 _ground)
    {
        if (null == _renderer || false == _renderer.enabled || null == _renderer.sprite) return;

        Bounds b = _renderer.bounds;
        reachUp = Mathf.Max(reachUp, b.max.y - _ground.y);
        reachDown = Mathf.Max(reachDown, _ground.y - b.min.y);
        reachSide = Mathf.Max(reachSide, Mathf.Max(b.max.x - _ground.x, _ground.x - b.min.x));
    }

    private void TryAddOccluder(Camera _camera, SpriteRenderer _renderer, Bounds _area, bool _bCheckOrder, int _sortLayer, int _sortOrder)
    {
        if (null == _renderer || false == _renderer.enabled || false == _renderer.gameObject.activeInHierarchy) return;
        if (null == _renderer.sprite || null == _renderer.sharedMaterial || true == _renderer.forceRenderingOff) return;
        if (0 == (_camera.cullingMask & (1 << _renderer.gameObject.layer))) return;
        // 색 알파로 숨겨 둔 그림(DrawRenderer는 색을 넣지 않으므로 그대로 그리면 보이지 않는 그림이 가림으로 잡힌다)
        if (_renderer.color.a < 0.01f) return;
        if (true == _bCheckOrder && false == IsDrawnAfter(_renderer.sortingLayerID, _renderer.sortingOrder, _sortLayer, _sortOrder)) return;

        Bounds b = _renderer.bounds;
        if (b.max.x < _area.min.x || b.min.x > _area.max.x || b.max.y < _area.min.y || b.min.y > _area.max.y) return;
        if (GetDrawPass(_renderer.sharedMaterial.shader) < 0) return;

        occluderParts.Add(_renderer);
    }

    private static bool IsDrawnAfter(int _layerID, int _order, int _characterLayer, int _characterOrder)
    {
        int layer = SortingLayer.GetLayerValueFromID(_layerID);
        if (layer != _characterLayer) return layer > _characterLayer;
        return _order > _characterOrder;
    }

    // 가림 물체로 보는 정렬기: 캐릭터 자신과, 움직이거나 줍는 것(아이템·부메랑·드론·동물·NPC)을 뺀 월드 물체(나무·바위·식물·건물·차량 등).
    private bool IsOccluderSortable(CustomSortable _sortable, CharacterHighlightOverlay _overlay)
    {
        if (false == IsOccluderKind(_sortable)) return false;
        return false == _overlay.transform.IsChildOf(_sortable.transform);
    }

    private bool IsOccluderKind(CustomSortable _sortable)
    {
        if (true == occluderSortableCache.TryGetValue(_sortable, out bool bOccluder)) return bOccluder;

        bOccluder = false == _sortable.TryGetComponent(out Item _)
            && false == _sortable.TryGetComponent(out Character _)
            && false == _sortable.TryGetComponent(out Boomerang _)
            && false == _sortable.TryGetComponent(out Drone _)
            && false == _sortable.TryGetComponent(out Animal _)
            && false == _sortable.TryGetComponent(out LumberjackNPC _)
            && false == _sortable.TryGetComponent(out OffroadPorterNPC _);
        occluderSortableCache[_sortable] = bOccluder;
        return bOccluder;
    }

    public override void RecordRenderGraph(RenderGraph _renderGraph, ContextContainer _frameData)
    {
        UniversalResourceData resourceData = _frameData.Get<UniversalResourceData>();
        if (true == resourceData.isActiveTargetBackBuffer) return; // 화면 색 버퍼에 직접 그릴 수 없다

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
        desc.format = GraphicsFormat.R8G8B8A8_UNorm;
        desc.name = "CharacterSilhouette_CharacterCoverage";
        TextureHandle characterCoverage = _renderGraph.CreateTexture(desc);
        desc.name = "CharacterSilhouette_OccluderCoverage";
        TextureHandle occluderCoverage = _renderGraph.CreateTexture(desc);
        desc.name = "CharacterSilhouette_UICoverage";
        TextureHandle uiCoverage = _renderGraph.CreateTexture(desc);
        desc.format = GraphicsFormat.R8_UNorm;
        desc.name = "CharacterSilhouette_OccludedMask";
        TextureHandle occludedMask = _renderGraph.CreateTexture(desc);

        material.SetVector(QuadRectID, new Vector4(bounds.min.x, bounds.min.y, bounds.max.x, bounds.max.y));
        material.SetFloat(QuadZID, bounds.center.z);

        RecordCoverage(_renderGraph, "CharacterSilhouette Character", characterCoverage, characterParts);
        RecordCoverage(_renderGraph, "CharacterSilhouette Occluders", occluderCoverage, occluderParts);

        // UI 덮임
        using (IRasterRenderGraphBuilder builder = _renderGraph.AddRasterRenderPass("CharacterSilhouette UI Coverage", out UIPassData passData))
        {
            DrawingSettings drawSettings = RenderingUtils.CreateDrawingSettings(UIShaderTags, renderingData, cameraData, lightData, SortingCriteria.CommonTransparent);
            FilteringSettings filterSettings = new FilteringSettings(RenderQueueRange.all)
            {
                sortingLayerRange = new SortingLayerRange((short)SortingLayer.GetLayerValueFromName(UISortingLayerName), short.MaxValue),
                renderingLayerMask = ~OutlineOverlayRenderingLayer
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

        // 겹침
        using (IRasterRenderGraphBuilder builder = _renderGraph.AddRasterRenderPass("CharacterSilhouette Mask", out MaskPassData passData))
        {
            passData.characterCoverage = characterCoverage;
            passData.occluderCoverage = occluderCoverage;
            passData.uiCoverage = uiCoverage;
            passData.material = material;
            passData.properties = maskProperties;

            builder.UseTexture(characterCoverage);
            builder.UseTexture(occluderCoverage);
            builder.UseTexture(uiCoverage);
            builder.SetRenderAttachment(occludedMask, 0);
            builder.SetRenderFunc((MaskPassData _data, RasterGraphContext _context) =>
            {
                _data.properties.SetTexture(CharacterCoverageID, (RTHandle)_data.characterCoverage);
                _data.properties.SetTexture(OccluderCoverageID, (RTHandle)_data.occluderCoverage);
                _data.properties.SetTexture(UICoverageID, (RTHandle)_data.uiCoverage);
                _context.cmd.DrawProcedural(Matrix4x4.identity, _data.material, MaskPass, MeshTopology.Triangles, 6, 1, _data.properties);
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

    // _parts를 원본 렌더러·재질·속성 블록 그대로 빈 텍스처에 그린다(알파가 그림이 덮은 정도).
    private void RecordCoverage(RenderGraph _renderGraph, string _name, TextureHandle _target, List<Renderer> _parts)
    {
        using (IRasterRenderGraphBuilder builder = _renderGraph.AddRasterRenderPass(_name, out CoveragePassData passData))
        {
            passData.parts = _parts;
            passData.material = material;

            builder.SetRenderAttachment(_target, 0);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc((CoveragePassData _data, RasterGraphContext _context) =>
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
