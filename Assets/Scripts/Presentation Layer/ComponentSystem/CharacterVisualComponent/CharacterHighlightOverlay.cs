using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 옵션 "캐릭터 강조 표시". 이펙트가 많은 화면에서 캐릭터를 찾기 쉽게 한다.
///   - 윤곽선: 캐릭터를 이펙트보다 위(WorldUI 정렬 층 맨 아래)에 한 번 더 그린다. 캐릭터 둘레 1픽셀을 한 가지 색으로 칠하고,
///     그 안에 캐릭터 그림(원본 재질·색·플래시·무적 깜빡임 그대로)을 그린다. 아래 [모양 옮기기]·[그리는 순서]는 이 모드 이야기다.
///   - 실루엣: 캐릭터가 무언가에 가려진 픽셀에만 한 가지 색(강조 색)을 칠한다. 가려지지 않은 부분은 원래 화면 그대로다.
///     조각을 만들지 않고 CharacterOcclusionSilhouettePass에 원본 스프라이트를 넘긴다(그 파일 참고).
/// 꺼짐(기본)이면 그리는 것도 갱신하는 것도 없다.
///
/// [모양 옮기기] Base Visuals 아래 스프라이트(몸통·팔(도끼)·얼굴)를 매 프레임 그대로 옮겨 찍는다(대시 잔상과 같은 방식).
///   옮겨 찍는 조각은 이 오브젝트(Visuals) 아래에 두고 Visuals 기준 상대 자리로 놓는다. 그래서 Visuals를 옮기거나 늘이는 연출
///   (지진 출렁임 QuakeObjectRide, 아이템 획득 뽀잉)이 언제 일어나든 원본과 같이 움직인다. 캐릭터가 꺼지면(차량 탑승) 같이 꺼진다.
///   원본 렌더러의 값은 읽기만 한다.
///
/// [그리는 순서] 조각마다 WorldUI 층 정렬 순서를 매 프레임 직접 넣는다.
///   1) 표시: 캐릭터 모양에 스텐실 128  2) 윤곽  3) 캐릭터 그림  4) 지우기(128 지움)
///   - 정렬 그룹(SortingGroup)으로 묶으면 그룹 사이에서 스텐실이 이어지지 않았다(임시 씬 렌더로 확인). 그래서 그룹을 쓰지 않는다.
///   - 캐릭터의 CustomSortable은 초기화 때 자식 SpriteRenderer를 모두 모아 정렬 순서를 매 프레임 덮어쓴다. 조각이 그보다 먼저 생기면
///     같이 모이므로, 조각 묶음을 만들 때 부모 정렬기들에서 뺀다(ExcludeChildRenderers - 나중에 다시 모아도 빠진다).
///     조각의 정렬 순서는 이 컴포넌트만 넣는다(달라졌을 때만).
///   - 캐릭터 그림 조각은 원본끼리의 정렬 순서 차이(도끼가 몸통 앞/뒤로 바뀌는 것)를 그대로 옮기고, 순서가 같은 원본끼리는
///     Base Visuals 계층 순서(몸통 → 팔 → 얼굴(눈) → 깜빡임 얼굴 → 기절 별)대로 한 칸씩 벌린다. 몸통과 얼굴은 층·순서·정렬 기준점·
///     피벗·재질이 모두 같아 엔진이 앞뒤를 정하지 않으므로(같은 값이면 실행 조건에 따라 몸통이 앞에 나와 눈이 가려졌다),
///     조각끼리 앞뒤를 직접 정해야 한다.
/// 셰이더 설명은 CharacterHighlight.shader 참고.
/// </summary>
[DefaultExecutionOrder(10000)] // 몸통·팔·얼굴 스프라이트와 팔 회전이 이번 프레임 값으로 바뀐 뒤에 옮겨 찍는다
public class CharacterHighlightOverlay : MonoBehaviour
{
    [SerializeField] private Shader highlightShader;
    [SerializeField, Tooltip("실루엣 모드의 가려짐 판단·칠하기 셰이더(CharacterOcclusionSilhouette)")] private Shader silhouetteShader;
    [SerializeField, Tooltip("옮겨 찍을 캐릭터 그림 묶음(Base Visuals)")] private Transform sourceRoot;

    private const string SortingLayerName = "WorldUI";
    // WorldUI 층의 다른 것(나무 체력 막대 등)보다 아래, 이펙트(FlyingItem 층까지)보다 위.
    private const int MaskOrder = -30000;
    private const int OutlineOrder = -29999;
    private const int ArtOrder = -29990;          // + 원본끼리의 순서 차이 × ArtRankCount + 계층 순위(0 ~ ArtOrderRange - 1)
    private const int ArtRankCount = 8;           // 순서가 같은 원본끼리 계층 순서로 벌리는 칸 수(원본 스프라이트 수보다 커야 한다)
    private const int ArtOrderRange = 40;
    private const int ArtMaxOrderDelta = (ArtOrderRange - 1) / ArtRankCount; // 원본끼리의 순서 차이 상한(4)
    private const int ClearOrder = ArtOrder + ArtOrderRange + 1;
    private const float PixelsPerUnit = 32f;
    private const int StencilBit = 128;
    private const int OutlineDirectionCount = 4;

    private static readonly Vector3[] OutlineOffsets =
    {
        new Vector3(1f / PixelsPerUnit, 0f, 0f),
        new Vector3(-1f / PixelsPerUnit, 0f, 0f),
        new Vector3(0f, 1f / PixelsPerUnit, 0f),
        new Vector3(0f, -1f / PixelsPerUnit, 0f)
    };

    private ECharacterHighlight mode = ECharacterHighlight.Off;
    private bool bBuilt;
    private bool bSubscribed;

    private SpriteRenderer[] sources;
    private GameObject overlayRoot;
    private SpriteRenderer[] maskParts;
    private SpriteRenderer[] outlineParts;   // sources.Length × 4
    private SpriteRenderer[] artParts;       // 원본 재질을 그대로 쓴다
    private SpriteRenderer[] clearParts;

    private Material maskMaterial;
    private Material outlineMaterial;
    private Material clearMaterial;

    private MaterialPropertyBlock propertyBlock;
    private readonly List<Renderer> silhouetteScratch = new List<Renderer>(16);

    // 강조 색(윤곽선 색, 실루엣 색). 옵션 "강조 색"(SettingsData.characterHighlightColor)을 따른다.
    private Color highlightColor = Color.white;

    public Color SilhouetteColor => highlightColor;

    /// <summary>
    /// 옵션 "강조 색"의 실제 색. 배경(숲·용암·물·던전)에 따라 잘 보이는 색이 달라 플레이어가 고르게 한다.
    /// </summary>
    public static Color GetHighlightColor(ECharacterHighlightColor _color)
    {
        switch (_color)
        {
            case ECharacterHighlightColor.Yellow: return new Color(1f, 0.86f, 0.2f, 1f);
            case ECharacterHighlightColor.Cyan: return new Color(0.35f, 0.9f, 1f, 1f);
            case ECharacterHighlightColor.Pink: return new Color(1f, 0.45f, 0.8f, 1f);
            case ECharacterHighlightColor.Lime: return new Color(0.6f, 1f, 0.3f, 1f);
        }
        return Color.white;
    }

    private void OnEnable()
    {
        if (false == bSubscribed)
        {
            SettingsManager.Instance.OnGraphicsSettingsAppliedEvent += HandleGraphicsSettingsApplied;
            bSubscribed = true;
        }
        SetHighlightColor(SettingsManager.Instance.Current.characterHighlightColor);
        SetMode(SettingsManager.Instance.Current.characterHighlight);
    }

    // 캐릭터가 꺼지면(차량 탑승) 실루엣 그리기에서도 빠진다. 다시 켜지면 OnEnable이 모드를 다시 넣는다.
    private void OnDisable()
    {
        CharacterOcclusionSilhouettePass.Unregister(this);
    }

    private void OnDestroy()
    {
        // 종료 중에 Instance 게터를 쓰면 싱글턴이 되살아나므로 HasInstance로 확인한다.
        if (true == bSubscribed && true == SettingsManager.HasInstance)
        {
            SettingsManager.Instance.OnGraphicsSettingsAppliedEvent -= HandleGraphicsSettingsApplied;
        }
        bSubscribed = false;

        DestroyMaterial(maskMaterial);
        DestroyMaterial(outlineMaterial);
        DestroyMaterial(clearMaterial);
    }

    private void HandleGraphicsSettingsApplied(SettingsData _data)
    {
        SetHighlightColor(_data.characterHighlightColor);
        SetMode(_data.characterHighlight);
    }

    // 실루엣은 렌더 때마다 SilhouetteColor를 읽고, 윤곽선은 재질 색을 바꾼다.
    private void SetHighlightColor(ECharacterHighlightColor _color)
    {
        highlightColor = GetHighlightColor(_color);
        if (null != outlineMaterial) outlineMaterial.SetColor("_Color", highlightColor);
    }

    private void SetMode(ECharacterHighlight _mode)
    {
        mode = _mode;

        if (ECharacterHighlight.Silhouette == mode && null != sourceRoot) CharacterOcclusionSilhouettePass.Register(this, silhouetteShader);
        else CharacterOcclusionSilhouettePass.Unregister(this);

        if (ECharacterHighlight.Outline != mode)
        {
            if (null != overlayRoot && true == overlayRoot.activeSelf) overlayRoot.SetActive(false);
            return;
        }

        if (false == EnsureBuilt()) return;

        if (false == overlayRoot.activeSelf) overlayRoot.SetActive(true);
        Refresh();
    }

    private void LateUpdate()
    {
        if (ECharacterHighlight.Outline != mode || false == bBuilt) return;
        Refresh();
    }

    /// <summary>
    /// 실루엣 모드: Base Visuals 아래 지금 보이는 렌더러(몸통·팔·얼굴 스프라이트 + 도끼 궤적 메쉬)를 그리는 순서대로 넣는다.
    /// 렌더 직전(beginCameraRendering)에 불린다. 도끼 궤적은 스윙 때 나중에 생기므로 매번 다시 모은다.
    /// 궤적도 넣는 까닭: 궤적은 몸 앞을 지나가며 불투명하게(알파 1) 그려지는 캐릭터 자신의 그림이라, 빼면 스윙마다 가림으로 잡힌다.
    /// _orderA는 (정렬 층, 정렬 순서, 계층 순서), _orderB는 정렬 층·순서가 같은 것끼리만 계층 역순이다
    /// (몸통·얼굴처럼 정렬 값이 모두 같으면 엔진이 앞뒤를 정하지 않아 화면에는 어느 쪽이든 나올 수 있다).
    /// </summary>
    public void CollectSilhouetteParts(List<Renderer> _orderA, List<Renderer> _orderB)
    {
        if (null == sourceRoot) return;

        silhouetteScratch.Clear();
        sourceRoot.GetComponentsInChildren(false, silhouetteScratch);

        int startA = _orderA.Count;
        int startB = _orderB.Count;
        for (int i = 0; i < silhouetteScratch.Count; i++)
        {
            Renderer source = silhouetteScratch[i];
            if (false == IsSilhouettePart(source)) continue;

            int layerValue = SortingLayer.GetLayerValueFromID(source.sortingLayerID);
            int order = source.sortingOrder;

            // 계층 순서대로 돌므로 A는 키가 같은 것 뒤에, B는 키가 같은 것 앞에 넣는다.
            _orderA.Insert(FindInsertIndex(_orderA, startA, layerValue, order, true), source);
            _orderB.Insert(FindInsertIndex(_orderB, startB, layerValue, order, false), source);
        }
        silhouetteScratch.Clear();
    }

    // 스프라이트와 메쉬(도끼 궤적)만 기대 색으로 그릴 수 있다. 그 밖의 렌더러(파티클 등)가 Base Visuals 아래 생기면 가리는 것으로 본다.
    private static bool IsSilhouettePart(Renderer _renderer)
    {
        if (_renderer is SpriteRenderer sprite) return IsVisible(sprite);
        if (false == (_renderer is MeshRenderer)) return false;
        return true == _renderer.enabled && false == _renderer.forceRenderingOff && null != _renderer.sharedMaterial;
    }

    private static int FindInsertIndex(List<Renderer> _list, int _start, int _layerValue, int _order, bool _bAfterEqual)
    {
        for (int i = _start; i < _list.Count; i++)
        {
            int layerValue = SortingLayer.GetLayerValueFromID(_list[i].sortingLayerID);
            int order = _list[i].sortingOrder;
            int compare = layerValue != _layerValue ? layerValue.CompareTo(_layerValue) : order.CompareTo(_order);
            if (compare > 0 || (0 == compare && false == _bAfterEqual)) return i;
        }
        return _list.Count;
    }

    private void Refresh()
    {
        Matrix4x4 rootWorldToLocal = transform.worldToLocalMatrix;

        // 캐릭터 그림 조각의 정렬 순서 기준: 보이는 원본 중 가장 작은 순서
        int minSourceOrder = int.MaxValue;
        for (int i = 0; i < sources.Length; i++)
        {
            if (true == IsVisible(sources[i]) && sources[i].sortingOrder < minSourceOrder) minSourceOrder = sources[i].sortingOrder;
        }

        for (int i = 0; i < sources.Length; i++)
        {
            SpriteRenderer source = sources[i];
            bool bVisible = IsVisible(source);

            Vector3 localPosition = Vector3.zero;
            Quaternion localRotation = Quaternion.identity;
            Vector3 localScale = Vector3.one;
            if (true == bVisible)
            {
                Decompose(rootWorldToLocal * source.transform.localToWorldMatrix, out localPosition, out localRotation, out localScale);
            }

            CopyPart(source, maskParts[i], bVisible, localPosition, localRotation, localScale, MaskOrder);
            CopyPart(source, clearParts[i], bVisible, localPosition, localRotation, localScale, ClearOrder);

            for (int d = 0; d < OutlineDirectionCount; d++)
            {
                // 1픽셀은 월드 기준이다. Visuals가 늘었다 줄어도(뽀잉) 윤곽 두께는 1픽셀 그대로다.
                Vector3 offset = bVisible ? transform.InverseTransformVector(OutlineOffsets[d]) : Vector3.zero;
                CopyPart(source, outlineParts[i * OutlineDirectionCount + d], bVisible, localPosition + offset, localRotation, localScale, OutlineOrder);
            }

            int artOrder = ArtOrder;
            if (true == bVisible)
            {
                int orderDelta = Mathf.Clamp(source.sortingOrder - minSourceOrder, 0, ArtMaxOrderDelta);
                artOrder += orderDelta * ArtRankCount + Mathf.Min(i, ArtRankCount - 1);
            }
            SpriteRenderer art = artParts[i];
            CopyPart(source, art, bVisible, localPosition, localRotation, localScale, artOrder);
            if (true == bVisible) CopyArtLook(source, art);
        }
    }

    // 캐릭터 그림 조각은 원본과 똑같이 보이게 재질·색·정렬 기준점·속성 블록(플래시·무적 깜빡임·용암 빛)을 그대로 옮긴다.
    private void CopyArtLook(SpriteRenderer _source, SpriteRenderer _art)
    {
        if (_art.sharedMaterial != _source.sharedMaterial) _art.sharedMaterial = _source.sharedMaterial;
        if (_art.color != _source.color) _art.color = _source.color;
        if (_art.spriteSortPoint != _source.spriteSortPoint) _art.spriteSortPoint = _source.spriteSortPoint;

        if (null == propertyBlock) propertyBlock = new MaterialPropertyBlock();
        _source.GetPropertyBlock(propertyBlock);
        _art.SetPropertyBlock(propertyBlock);
    }

    private static bool IsVisible(SpriteRenderer _source)
    {
        return null != _source && true == _source.enabled && true == _source.gameObject.activeInHierarchy
            && false == _source.forceRenderingOff && null != _source.sprite && 0.01f < _source.color.a;
    }

    private static void CopyPart(SpriteRenderer _source, SpriteRenderer _part, bool _bShow, Vector3 _localPosition, Quaternion _localRotation, Vector3 _localScale, int _sortingOrder)
    {
        if (false == _bShow)
        {
            if (true == _part.enabled) _part.enabled = false;
            return;
        }

        Transform partTransform = _part.transform;
        partTransform.SetLocalPositionAndRotation(_localPosition, _localRotation);
        partTransform.localScale = _localScale;

        if (_part.sprite != _source.sprite) _part.sprite = _source.sprite;
        if (_part.flipX != _source.flipX) _part.flipX = _source.flipX;
        if (_part.flipY != _source.flipY) _part.flipY = _source.flipY;
        if (_part.sortingOrder != _sortingOrder) _part.sortingOrder = _sortingOrder;
        if (false == _part.enabled) _part.enabled = true;
    }

    // 2D 회전·크기를 행렬의 두 축에서 직접 꺼낸다. 팔은 회전한 채 부모의 좌우 반전을 받으므로 반전은 x 크기의 부호로 둔다(DashAfterimage와 같다).
    private static void Decompose(Matrix4x4 _m, out Vector3 _position, out Quaternion _rotation, out Vector3 _scale)
    {
        Vector2 axisX = new Vector2(_m.m00, _m.m10);
        Vector2 axisY = new Vector2(_m.m01, _m.m11);

        float scaleX = axisX.magnitude;
        float scaleY = axisY.magnitude;
        if (axisX.x * axisY.y - axisX.y * axisY.x < 0f) scaleX = -scaleX;

        float angle = Mathf.Atan2(-axisY.x, axisY.y) * Mathf.Rad2Deg;

        _position = new Vector3(_m.m03, _m.m13, _m.m23);
        _rotation = Quaternion.Euler(0f, 0f, angle);
        _scale = new Vector3(scaleX, scaleY, 1f);
    }

    private bool EnsureSources()
    {
        if (null != sources) return 0 < sources.Length;
        if (null == sourceRoot) return false;

        sources = sourceRoot.GetComponentsInChildren<SpriteRenderer>(true);
        return 0 < sources.Length;
    }

    private bool EnsureBuilt()
    {
        if (true == bBuilt) return true;
        if (null == highlightShader || false == EnsureSources()) return false;

        CreateMaterials();

        // 조각은 캐릭터와 같은 레이어에 둔다(카메라 컬링 마스크를 캐릭터와 똑같이 따르게).
        overlayRoot = new GameObject("CharacterHighlight") { layer = gameObject.layer };
        overlayRoot.transform.SetParent(transform, false);

        // 캐릭터 정렬기가 조각까지 모아 매 프레임 순서를 덮어쓰고 이 컴포넌트가 다시 넣던 것을 없앤다.
        // 조각은 꺼져 있으면 그려지지 않고, 켤 때는 CopyPart가 순서를 먼저 넣으므로 그려지는 순서는 같다.
        CustomSortable[] sortables = GetComponentsInParent<CustomSortable>(true);
        for (int i = 0; i < sortables.Length; i++) sortables[i].ExcludeChildRenderers(overlayRoot.transform);

        int count = sources.Length;
        maskParts = CreateGroup("Mask", count, maskMaterial);
        outlineParts = CreateGroup("Outline", count * OutlineDirectionCount, outlineMaterial);
        artParts = CreateGroup("Art", count, null);
        clearParts = CreateGroup("Clear", count, clearMaterial);

        bBuilt = true;
        return true;
    }

    // 묶음 오브젝트는 계층 정리용일 뿐이다(정렬 그룹 없음, 정렬 순서는 Refresh가 조각마다 넣는다).
    private SpriteRenderer[] CreateGroup(string _name, int _count, Material _material)
    {
        GameObject groupObject = new GameObject(_name) { layer = overlayRoot.layer };
        groupObject.transform.SetParent(overlayRoot.transform, false);
        return CreatePartsIn(groupObject.transform, _count, _material);
    }

    private static SpriteRenderer[] CreatePartsIn(Transform _parent, int _count, Material _material)
    {
        SpriteRenderer[] parts = new SpriteRenderer[_count];
        for (int i = 0; i < _count; i++)
        {
            GameObject partObject = new GameObject("Part") { layer = _parent.gameObject.layer };
            partObject.transform.SetParent(_parent, false);

            SpriteRenderer sr = partObject.AddComponent<SpriteRenderer>();
            if (null != _material) sr.sharedMaterial = _material;
            sr.sortingLayerName = SortingLayerName;
            sr.enabled = false;
            parts[i] = sr;
        }
        return parts;
    }

    private void CreateMaterials()
    {
        const ColorWriteMask Rgb = ColorWriteMask.Red | ColorWriteMask.Green | ColorWriteMask.Blue;

        // 표시: 화면 색은 그대로 두고(Blend Zero One) 캐릭터 모양에 128을 찍는다.
        maskMaterial = CreateMaterial("CharacterHighlight_Mask", BlendOp.Add, BlendMode.Zero, BlendMode.One, Rgb,
            StencilBit, StencilBit, StencilBit, CompareFunction.Always, StencilOp.Replace, Color.white);

        // 윤곽: 128이 없는 칸(캐릭터 바깥)에만 색.
        outlineMaterial = CreateMaterial("CharacterHighlight_Outline", BlendOp.Add, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, ColorWriteMask.All,
            StencilBit, StencilBit, 0, CompareFunction.NotEqual, StencilOp.Keep, highlightColor);

        // 지우기: 화면 색은 그대로 두고(Blend Zero One) 캐릭터 모양의 128을 지운다.
        clearMaterial = CreateMaterial("CharacterHighlight_Clear", BlendOp.Add, BlendMode.Zero, BlendMode.One, Rgb,
            0, StencilBit, StencilBit, CompareFunction.Always, StencilOp.Replace, Color.white);
    }

    private Material CreateMaterial(string _name, BlendOp _blendOp, BlendMode _src, BlendMode _dst, ColorWriteMask _colorMask,
        int _stencilRef, int _readMask, int _writeMask, CompareFunction _comp, StencilOp _pass, Color _color)
    {
        Material material = new Material(highlightShader) { name = _name, hideFlags = HideFlags.DontSave };
        material.SetFloat("_BlendOp", (float)_blendOp);
        material.SetFloat("_SrcBlend", (float)_src);
        material.SetFloat("_DstBlend", (float)_dst);
        material.SetFloat("_ColorMask", (float)_colorMask);
        material.SetFloat("_StencilRef", _stencilRef);
        material.SetFloat("_StencilReadMask", _readMask);
        material.SetFloat("_StencilWriteMask", _writeMask);
        material.SetFloat("_StencilComp", (float)_comp);
        material.SetFloat("_StencilPass", (float)_pass);
        material.SetColor("_Color", _color);
        return material;
    }

    private static void DestroyMaterial(Material _material)
    {
        if (null != _material) Destroy(_material);
    }
}
