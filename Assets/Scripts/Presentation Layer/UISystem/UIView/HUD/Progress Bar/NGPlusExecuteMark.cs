using System.Collections.Generic;
using PresentationLayer.DOTweenAnimationSystem;
using PresentationLayer.VFX;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// [새 게임+ 전용] 나무 체력바의 남은 체력(빨간 칸) 중 블랙홀 처형 기준치까지를 다른 색으로 칠한다. 남은 체력이 전부 이 색이면 블랙홀에 빨려 든다.
/// 테두리와 빈 칸은 칠하지 않는다. 배리어 나무는 게이지가 30%로 옅어지지만 이 표시는 묻히지 않게 늘 또렷하게 둔다.
/// 본편 체력바 프리팹은 건드리지 않고, 새 게임+에서 만들어진 체력바에 이 컴포넌트를 붙여 두었다가(Prepare) 처음 표시할 때 채움 칸 옆에 그림 한 장을 덧붙인다.
/// 블랙홀이 떠 있는 동안에만 켜지고, 범위 안에 든 나무(Enter)의 체력바만 표시한다. 체력바가 풀로 돌아가면 저절로 숨는다.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(100)]
public sealed class NGPlusExecuteMark : MonoBehaviour
{
    private static readonly List<NGPlusExecuteMark> marks = new List<NGPlusExecuteMark>(64);
    private static readonly List<HUD_ShieldHPBar> barBuffer = new List<HUD_ShieldHPBar>(64);
    private static readonly HashSet<object> owners = new HashSet<object>();
    private static UIView_Unit view;
    private static float ratio;

    private HUD_ShieldHPBar bar;
    private Slider slider;
    private Shape shape;
    // 체력바를 이루는 그림(화면에 겹친 순서)과 각 그림에 걸린 투명도 묶음. 처음 모습을 베낄 때 한 번 모은다.
    private Image[] images;
    private CanvasGroup[][] groups;
    private static readonly Vector3[] corners = new Vector3[4];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        marks.Clear();
        owners.Clear();
        view = null;
        ratio = 0f;
    }

    /// <summary>화면에 있는 나무 체력바 전부에 표시를 붙여 둔다(숲 입장 때 한 번, 이미 붙어 있으면 아무것도 하지 않는다).</summary>
    public static void Prepare()
    {
        if (null != view) return;

        marks.Clear();
        owners.Clear();
        view = FindAnyObjectByType<UIView_Unit>();
        if (null == view) return;

        view.GetComponentsInChildren(true, barBuffer);
        for (int i = 0; i < barBuffer.Count; i++)
        {
            if (false == barBuffer[i].TryGetComponent(out NGPlusExecuteMark mark)) mark = barBuffer[i].gameObject.AddComponent<NGPlusExecuteMark>();
            mark.bar = barBuffer[i];
            mark.enabled = false;
            marks.Add(mark);
        }
        barBuffer.Clear();
    }

    /// <summary>지금 처형 기준치(0 ~ 1).</summary>
    public static void SetRatio(float _ratio)
    {
        ratio = _ratio;
    }

    /// <summary>범위 안에 든 나무로 올린다.</summary>
    public static void Enter(ITreeObj _tree)
    {
        if (0 == owners.Count) SetAllEnabled(true);
        owners.Add(_tree);
    }

    public static void Leave(ITreeObj _tree)
    {
        owners.Remove(_tree);
    }

    /// <summary>모든 표시를 지운다.</summary>
    public static void Clear()
    {
        ratio = 0f;
        owners.Clear();
        SetAllEnabled(false);
    }

    /// <summary>나무의 체력바를 띄우고 떠 있는 시간을 늘린다.</summary>
    public static void ShowBar(ITreeObj _tree)
    {
        if (null != view) view.TreeShieldRecovering(_tree);
    }

    /// <summary>
    /// 나무의 체력바를 치운다(빨려 드는 순간). 떠 있던 모습을 _picture에 베꼈으면 바로 없애고 true를 돌려준다(부른 쪽이 그 그림을 이어 그린다).
    /// 베끼지 않으면(_picture가 null이거나 이미 사라지는 중) 예전처럼 서서히 사라진다.
    /// </summary>
    /// <param name="_gemStage">나무가 삼켜지며 변한 보석 단계. 체력바 색도 이 단계로 맞춘다.</param>
    public static bool HideBar(ITreeObj _tree, int _gemStage, NGPlusBarPicture _picture)
    {
        for (int i = 0; i < marks.Count; i++)
        {
            if (null == marks[i] || false == ReferenceEquals(marks[i].bar.Owner, _tree) || false == marks[i].gameObject.activeSelf) continue;

            HUD_ShieldHPBar bar = marks[i].bar;
            bool bTaken = null != _picture && false == bar.IsHiding && true == marks[i].Take(_gemStage, _picture);
            bar.OnHide(0f);
            // 사라지는 모션을 끝으로 넘긴다. 끝나면 본편이 체력바를 풀로 돌려준다.
            if (true == bTaken && true == marks[i].TryGetMotion(out ObjectMotionPlayer motion)) motion.Skip("Show", true);
            return bTaken;
        }
        return false;
    }

    private bool TryGetMotion(out ObjectMotionPlayer _motion)
    {
        _motion = GetComponentInChildren<ObjectMotionPlayer>(true);
        return null != _motion;
    }

    // 지금 보이는 체력바를 그대로 베낀다
    private bool Take(int _gemStage, NGPlusBarPicture _picture)
    {
        Slider value = bar.Slider;
        if (null == value || null == value.fillRect) return false;

        if (null == images)
        {
            images = GetComponentsInChildren<Image>(true);
            groups = new CanvasGroup[images.Length][];
            for (int i = 0; i < images.Length; i++) groups[i] = images[i].GetComponentsInParent<CanvasGroup>(true);
        }
        if (images.Length > NGPlusBarPicture.LayerCount) return false;

        bar.SetGradeByGemStage(_gemStage);
        for (int i = 0; i < NGPlusBarPicture.LayerCount; i++)
        {
            Image image = i < images.Length ? images[i] : null;
            bool bShown = null != image && true == image.enabled && true == image.gameObject.activeInHierarchy;
            _picture.sprites[i] = bShown ? image.sprite : null;
            if (false == bShown) continue;

            Color tint = image.color;
            for (int g = 0; g < groups[i].Length; g++) tint.a *= groups[i][g].alpha;
            _picture.tints[i] = tint;
            image.rectTransform.GetWorldCorners(corners);
            _picture.centers[i] = (corners[0] + corners[2]) * 0.5f;
            _picture.sizes[i] = corners[2] - corners[0];
            bool bFilled = Image.Type.Filled == image.type;
            _picture.fills[i] = new Vector4(bFilled ? image.fillAmount : 1f, image.rectTransform == value.fillRect ? 1f : 0f, 0f, 0f);
        }
        _picture.center = transform.position;
        _picture.value = value.normalizedValue;
        _picture.limit = ratio > 0f && true == owners.Contains(bar.Owner) ? ratio : 0f;
        _picture.markColor = Shape.AreaColor;
        return true;
    }

    private static void SetAllEnabled(bool _bEnabled)
    {
        for (int i = 0; i < marks.Count; i++)
        {
            if (null != marks[i]) marks[i].enabled = _bEnabled;
        }
    }

    private void Build(Slider _slider)
    {
        if (null == _slider || null == _slider.fillRect) return;

        slider = _slider;

        GameObject part = new GameObject("NGPlusExecuteMark", typeof(RectTransform), typeof(CanvasRenderer));
        part.layer = _slider.gameObject.layer;
        RectTransform rect = (RectTransform)part.transform;
        rect.SetParent(_slider.fillRect.parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.sizeDelta = Vector2.zero;
        rect.SetAsLastSibling();
        shape = part.AddComponent<Shape>();
        shape.raycastTarget = false;
    }

    // 남은 체력은 부활 차오름처럼 여러 프레임에 걸쳐 움직이므로 매 프레임 따라간다(바뀔 때만 다시 그린다).
    private void LateUpdate()
    {
        bool bShow = ratio > 0f && null != bar.Owner && true == owners.Contains(bar.Owner);
        if (true == bShow && null == shape) Build(bar.Slider);
        if (null == shape) return;

        if (shape.enabled != bShow) shape.enabled = bShow;
        if (true == bShow) shape.Set(ratio, slider.normalizedValue);
    }

    private void OnDisable()
    {
        if (null != shape) shape.enabled = false;
    }

    /// <summary>체력바 채움 그림(HpBar_Fill)의 칠해진 칸과 같은 모양. 테두리 한 칸을 비우고, 맨 윗줄과 맨 아랫줄은 양 끝을 한 칸씩 더 비운다.</summary>
    private sealed class Shape : MaskableGraphic
    {
        public static readonly Color AreaColor = new Color(0.86f, 0.76f, 1f, 1f);
        private static readonly Color LineColor = Color.white;

        private float shownLimit = -1f;
        private float shownValue = -1f;

        public void Set(float _limit, float _value)
        {
            if (shownLimit == _limit && shownValue == _value) return;

            shownLimit = _limit;
            shownValue = _value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper _vh)
        {
            _vh.Clear();
            Rect rect = rectTransform.rect;
            float remain = rect.width * Mathf.Clamp01(shownValue);
            // 기준선은 픽셀 단위로 움직인다(반 픽셀에 걸쳐 흐려지지 않게)
            float edge = Mathf.Max(2f, Mathf.Round(rect.width * Mathf.Clamp01(shownLimit)));
            // 기준선은 그 너머에 빨간 칸이 남아 있을 때만 있다
            float areaEnd = remain > edge ? edge - 1f : remain;

            AddRow(_vh, rect, 1f, 1f, 2f, areaEnd, edge, remain);
            AddRow(_vh, rect, 2f, rect.height - 4f, 1f, areaEnd, edge, remain);
            AddRow(_vh, rect, rect.height - 2f, 1f, 2f, areaEnd, edge, remain);
        }

        private void AddRow(VertexHelper _vh, Rect _rect, float _bottom, float _height, float _inset, float _areaEnd, float _edge, float _remain)
        {
            float right = _rect.width - _inset;
            AddBox(_vh, _rect, _inset, Mathf.Min(_areaEnd, right), _bottom, _height, AreaColor);
            if (_remain > _edge) AddBox(_vh, _rect, Mathf.Max(_edge - 1f, _inset), Mathf.Min(_edge, right), _bottom, _height, LineColor);
        }

        private void AddBox(VertexHelper _vh, Rect _rect, float _left, float _right, float _bottom, float _height, Color _color)
        {
            if (_right <= _left) return;

            int first = _vh.currentVertCount;
            float x0 = _rect.xMin + _left, x1 = _rect.xMin + _right, y0 = _rect.yMin + _bottom, y1 = y0 + _height;
            _vh.AddVert(new Vector3(x0, y0), _color, Vector4.zero);
            _vh.AddVert(new Vector3(x0, y1), _color, Vector4.zero);
            _vh.AddVert(new Vector3(x1, y1), _color, Vector4.zero);
            _vh.AddVert(new Vector3(x1, y0), _color, Vector4.zero);
            _vh.AddTriangle(first, first + 1, first + 2);
            _vh.AddTriangle(first + 2, first + 3, first);
        }
    }
}
