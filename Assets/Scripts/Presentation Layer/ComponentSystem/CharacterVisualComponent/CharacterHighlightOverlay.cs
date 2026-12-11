using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 옵션 "캐릭터 강조 표시". 이펙트가 많은 화면에서 캐릭터를 찾기 쉽게, 캐릭터를 이펙트보다 위(WorldUI 정렬 층 맨 아래)에 한 번 더 그린다.
/// 두 모드 모두 캐릭터 그림(원본 재질·색·플래시·무적 깜빡임 그대로)은 보인다.
///   - 윤곽선: 캐릭터 둘레 1픽셀을 한 가지 색으로 칠하고, 그 안에 캐릭터 그림을 그대로 그린다.
///   - 반전 실루엣: 캐릭터 모양 안의 화면 색을 반전한 위에(1 - 색, 이펙트에 덮인 칸은 이펙트의 보색) 캐릭터 그림을 반투명하게 겹친다.
/// 꺼짐(기본)이면 그리는 것도 갱신하는 것도 없다.
///
/// [모양 옮기기] Base Visuals 아래 스프라이트(몸통·팔(도끼)·얼굴)를 매 프레임 그대로 옮겨 찍는다(대시 잔상과 같은 방식).
///   옮겨 찍는 조각은 이 오브젝트(Visuals) 아래에 두고 Visuals 기준 상대 자리로 놓는다. 그래서 Visuals를 옮기거나 늘이는 연출
///   (지진 출렁임 QuakeObjectRide, 아이템 획득 뽀잉)이 언제 일어나든 원본과 같이 움직인다. 캐릭터가 꺼지면(차량 탑승) 같이 꺼진다.
///   원본 렌더러의 값은 읽기만 한다.
///
/// [그리는 순서] 조각마다 WorldUI 층 정렬 순서를 매 프레임 직접 넣는다.
///   1) 표시: 캐릭터 모양에 스텐실 128(+ 화면 색 상한)  2) 윤곽(윤곽 모드)  3) 반전(반전 모드, 128 지움)  4) 캐릭터 그림  5) 지우기(128 지움)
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
    [SerializeField, Tooltip("옮겨 찍을 캐릭터 그림 묶음(Base Visuals)")] private Transform sourceRoot;
    [SerializeField] private Color outlineColor = Color.white;
    [SerializeField, Range(0f, 1f), Tooltip("반전 실루엣 위에 겹치는 캐릭터 그림의 불투명도")] private float silhouetteArtAlpha = 0.65f;

    private const string SortingLayerName = "WorldUI";
    // WorldUI 층의 다른 것(나무 체력 막대 등)보다 아래, 이펙트(FlyingItem 층까지)보다 위.
    private const int MaskOrder = -30000;
    private const int OutlineOrder = -29999;
    private const int InvertOrder = -29998;
    private const int ArtOrder = -29990;          // + 원본끼리의 순서 차이 × ArtRankCount + 계층 순위(0 ~ ArtOrderRange - 1)
    private const int ArtRankCount = 8;           // 순서가 같은 원본끼리 계층 순서로 벌리는 칸 수(원본 스프라이트 수보다 커야 한다)
    private const int ArtOrderRange = 40;
    private const int ArtMaxOrderDelta = (ArtOrderRange - 1) / ArtRankCount; // 원본끼리의 순서 차이 상한(4)
    private const int ClearOrder = ArtOrder + ArtOrderRange + 1;
    private const float PixelsPerUnit = 32f;
    private const int StencilBit = 128;
    private const int OutlineDirectionCount = 4;

    private static readonly int ColorID = Shader.PropertyToID("_Color");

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
    private SpriteRenderer[] invertParts;
    private SpriteRenderer[] artParts;       // 원본 재질을 그대로 쓴다
    private SpriteRenderer[] clearParts;

    private Material maskMaterial;
    private Material outlineMaterial;
    private Material clearMaterial;
    private Material invertMaterial;

    private MaterialPropertyBlock propertyBlock;

    private void OnEnable()
    {
        if (false == bSubscribed)
        {
            SettingsManager.Instance.OnGraphicsSettingsAppliedEvent += HandleGraphicsSettingsApplied;
            bSubscribed = true;
        }
        SetMode(SettingsManager.Instance.Current.characterHighlight);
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
        DestroyMaterial(invertMaterial);
    }

    private void HandleGraphicsSettingsApplied(SettingsData _data)
    {
        SetMode(_data.characterHighlight);
    }

    private void SetMode(ECharacterHighlight _mode)
    {
        mode = _mode;

        if (ECharacterHighlight.Off == mode)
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
        if (ECharacterHighlight.Off == mode || false == bBuilt) return;
        Refresh();
    }

    private void Refresh()
    {
        bool bOutline = ECharacterHighlight.Outline == mode;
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
            CopyPart(source, invertParts[i], bVisible && false == bOutline, localPosition, localRotation, localScale, InvertOrder);
            CopyPart(source, clearParts[i], bVisible, localPosition, localRotation, localScale, ClearOrder);

            for (int d = 0; d < OutlineDirectionCount; d++)
            {
                // 1픽셀은 월드 기준이다. Visuals가 늘었다 줄어도(뽀잉) 윤곽 두께는 1픽셀 그대로다.
                Vector3 offset = bVisible && bOutline ? transform.InverseTransformVector(OutlineOffsets[d]) : Vector3.zero;
                CopyPart(source, outlineParts[i * OutlineDirectionCount + d], bVisible && bOutline, localPosition + offset, localRotation, localScale, OutlineOrder);
            }

            int artOrder = ArtOrder;
            if (true == bVisible)
            {
                int orderDelta = Mathf.Clamp(source.sortingOrder - minSourceOrder, 0, ArtMaxOrderDelta);
                artOrder += orderDelta * ArtRankCount + Mathf.Min(i, ArtRankCount - 1);
            }
            SpriteRenderer art = artParts[i];
            CopyPart(source, art, bVisible, localPosition, localRotation, localScale, artOrder);
            if (true == bVisible) CopyArtLook(source, art, bOutline ? 1f : silhouetteArtAlpha);
        }
    }

    // 캐릭터 그림 조각은 원본과 똑같이 보이게 재질·색·정렬 기준점·속성 블록(플래시·무적 깜빡임·용암 빛)을 그대로 옮긴다.
    // 반전 모드는 속성 블록의 _Color 알파만 낮춰 반전된 바탕이 비치게 한다(원본 속성 블록은 건드리지 않는다).
    private void CopyArtLook(SpriteRenderer _source, SpriteRenderer _art, float _alpha)
    {
        if (_art.sharedMaterial != _source.sharedMaterial) _art.sharedMaterial = _source.sharedMaterial;
        if (_art.color != _source.color) _art.color = _source.color;
        if (_art.spriteSortPoint != _source.spriteSortPoint) _art.spriteSortPoint = _source.spriteSortPoint;

        if (null == propertyBlock) propertyBlock = new MaterialPropertyBlock();
        _source.GetPropertyBlock(propertyBlock);
        if (_alpha < 1f)
        {
            Color tint = propertyBlock.HasColor(ColorID) ? propertyBlock.GetColor(ColorID) : Color.white;
            tint.a *= _alpha;
            propertyBlock.SetColor(ColorID, tint);
        }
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

    private bool EnsureBuilt()
    {
        if (true == bBuilt) return true;
        if (null == highlightShader || null == sourceRoot) return false;

        sources = sourceRoot.GetComponentsInChildren<SpriteRenderer>(true);
        if (0 == sources.Length) return false;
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
        invertParts = CreateGroup("Invert", count, invertMaterial);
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

        // 스텐실을 찍고 지우는 패스는 "화면 색을 1 이하로 자르기"(BlendOp Min, 흰색)를 겸한다. 1 이하인 칸은 색이 그대로다.
        // 자르기는 반전 전에 꼭 필요하다(HDR 화면은 1을 넘을 수 있고 1 - 색이 음수가 된다).

        // 표시: 캐릭터 모양에 128을 찍고 화면 색을 1 이하로 자른다.
        maskMaterial = CreateMaterial("CharacterHighlight_Mask", BlendOp.Min, BlendMode.One, BlendMode.One, Rgb,
            StencilBit, StencilBit, StencilBit, CompareFunction.Always, StencilOp.Replace, Color.white);

        // 윤곽: 128이 없는 칸(캐릭터 바깥)에만 색.
        outlineMaterial = CreateMaterial("CharacterHighlight_Outline", BlendOp.Add, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, ColorWriteMask.All,
            StencilBit, StencilBit, 0, CompareFunction.NotEqual, StencilOp.Keep, outlineColor);

        // 반전: 128이 있는 칸만 한 번 1 - 색으로 바꾸고 128을 지운다(몸통·얼굴·도끼가 겹친 칸을 두 번 반전하지 않게).
        invertMaterial = CreateMaterial("CharacterHighlight_Invert", BlendOp.Add, BlendMode.OneMinusDstColor, BlendMode.Zero, Rgb,
            StencilBit, StencilBit, StencilBit, CompareFunction.Equal, StencilOp.Zero, Color.white);

        // 지우기: 화면 색은 그대로 두고(Blend Zero One) 캐릭터 모양의 128을 지운다.
        // 자르기를 겸하지 않는 까닭: 용암 빛을 받은 캐릭터 그림은 1을 넘을 수 있어 자르면 블룸이 약해진다.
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
