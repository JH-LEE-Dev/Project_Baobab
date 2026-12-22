using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using UnityEngine.InputSystem;

/// <summary>
/// 옵션 창의 개별 탭 버튼을 담당합니다. 클로저 할당 방지를 위해 IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler를 직접 구현합니다.
/// </summary>
public class UI_OptionTabButton : Selectable, IPointerClickHandler, ISubmitHandler
{
    // 외부 컴포넌트 참조
    [Header("Visual Settings")]
    [SerializeField] private Image targetImage;
    [SerializeField] private Sprite normalSprite;
    [SerializeField] private Sprite hoveredSprite;
    [SerializeField] private Sprite selectedSprite;

    [Header("Text Settings")]
    [SerializeField] private TextMeshProUGUI tabText;
    [SerializeField] private Color normalTextColor = Color.gray;
    [SerializeField] private Color hoveredTextColor = Color.white;
    [SerializeField] private Color selectedTextColor = Color.white;

    [Header("Shadow Settings")]
    [SerializeField] private Coffee.UIEffects.UIEffect uiEffect;
    [SerializeField, ColorUsage(true, true)] private Color normalOutlineColor = Color.black;
    [SerializeField, ColorUsage(true, true)] private Color hoveredOutlineColor = Color.black;
    [SerializeField, ColorUsage(true, true)] private Color selectedOutlineColor = Color.white;

    [Header("Changed Mark")]
    [SerializeField] private Image changedMark;
    [SerializeField] private Color markColor = new Color32(0x5F, 0xA6, 0x4B, 0xFF);
    [SerializeField] private Color selectedMarkColor = new Color32(0xA7, 0xE0, 0x8A, 0xFF);

    private const float HighlightRate = 26f;
    private const float HighlightSnap = 0.02f;
    private const float MarkInSeconds = 0.12f;
    private const float MarkOutSeconds = 0.14f;
    private const float MarkWidth = 3f;
    private const float MarkHeight = 10f;
    private const float PressDeep = 0.08f;
    private const float PressEnd = 0.12f;
    private const float PressDepth = 2f;

    // 내부 상태
    private UI_OptionTabGroup parentGroup;
    private int tabIndex;
    private bool isSelected;
    private bool isHovered;

    // 움직임
    private UI_OptionMotion motion;
    private CanvasGroup appearGroup;
    private Image overlayImage;          // 옅어지거나 물드는 동안만 켜는 남색 판
    private RectTransform plateRect;
    private Vector2 plateOffsetMin;
    private Vector2 plateOffsetMax;
    private Vector2 textPosition;
    private Vector2 markPosition;
    private float highlightAmount = 0f;
    private float markAmount = 0f;
    private bool isChanged = false;
    private bool isTinted = false;
    private bool isHeld = false;
    private float pressTime = PressEnd;
    private float pressDepth = 0f;
    private float appearY = 0f;

    protected override void Awake()
    {
        base.Awake();
        transition = Transition.None;
    }

    // 퍼블릭 초기화 및 제어 메서드
    public void Initialize(UI_OptionTabGroup _parent, int _index)
    {
        parentGroup = _parent;
        tabIndex = _index;
    }

    public void SetSelected(bool _isSelected)
    {
        isSelected = _isSelected;

        if (null != motion && true == motion.IsFrozen) return;

        if (null == motion || false == motion.IsLive)
        {
            highlightAmount = (true == isSelected) ? 1f : 0f;
        }
        else
        {
            motion.Wake();
        }
        UpdateVisualState();
    }

    public void BindMotion(UI_OptionMotion _motion)
    {
        motion = _motion;

        if (false == TryGetComponent(out appearGroup)) appearGroup = gameObject.AddComponent<CanvasGroup>();

        if (null != targetImage)
        {
            plateRect = targetImage.rectTransform;
            plateOffsetMin = plateRect.offsetMin;
            plateOffsetMax = plateRect.offsetMax;

            if (null == overlayImage) overlayImage = CreateOverlay(targetImage);
        }
        if (null != tabText) textPosition = tabText.rectTransform.anchoredPosition;
        if (null != changedMark) markPosition = changedMark.rectTransform.anchoredPosition;

        Snap();
    }

    /// <summary>열기 연출의 투명도와 위로 밀린 거리입니다. (1, 0)이면 원래 모습입니다.</summary>
    public void SetAppear(float _alpha, float _y)
    {
        if (null != appearGroup) appearGroup.alpha = _alpha;
        appearY = _y;
        ApplyPose();
    }

    /// <summary>진행 중인 움직임을 끝내고 지금 상태의 모습으로 맞춥니다.</summary>
    public void Snap()
    {
        highlightAmount = (true == isSelected) ? 1f : 0f;
        markAmount = (true == isChanged) ? 1f : 0f;
        pressTime = PressEnd;
        pressDepth = 0f;
        isHeld = false;
        UpdateVisualState();
        ApplyMark();
        ApplyPose();
    }

    /// <returns>아직 움직이는 것이 있으면 true</returns>
    public bool Tick(float _dt)
    {
        bool _moving = false;

        float _target = (true == isSelected) ? 1f : 0f;
        if (highlightAmount != _target)
        {
            highlightAmount += (_target - highlightAmount) * (1f - Mathf.Exp(-HighlightRate * _dt));
            if (HighlightSnap > Mathf.Abs(highlightAmount - _target)) highlightAmount = _target;
            UpdateVisualState();
            _moving = true;
        }

        float _mark = (true == isChanged) ? 1f : 0f;
        if (markAmount != _mark)
        {
            markAmount = Mathf.MoveTowards(markAmount, _mark, _dt / ((0f < _mark) ? MarkInSeconds : MarkOutSeconds));
            ApplyMark();
            _moving = true;
        }

        if (PressEnd > pressTime)
        {
            pressTime += _dt;
            _moving = true;
        }

        float _depth = (true == isHeld || PressDeep > pressTime) ? PressDepth : (PressEnd > pressTime) ? 1f : 0f;
        if (pressDepth != _depth)
        {
            pressDepth = _depth;
            ApplyPose();
            _moving = true;
        }

        return _moving;
    }

    /// <summary>이 탭에 적용하지 않은 변경이 있는지에 따라 초록 표시를 켜고 끕니다.</summary>
    public void SetChanged(bool _isChanged)
    {
        isChanged = _isChanged;
        if (null != motion && true == motion.IsFrozen) return;

        if (null == motion || false == motion.IsLive)
        {
            markAmount = (true == isChanged) ? 1f : 0f;
            ApplyMark();
            return;
        }
        motion.Wake();
    }

    public void SetText(string _text)
    {
        if (null != tabText)
        {
            tabText.text = _text;
        }
    }

    // 남색 판은 겹친 판의 투명도로만 섞고, 글자색과 외곽선은 절반을 넘는 순간에 바뀐다.
    private void UpdateVisualState()
    {
        bool _isFull = 1f <= highlightAmount;
        bool _isBlending = 0f < highlightAmount && false == _isFull;
        isTinted = 0.5f < highlightAmount;

        if (null != targetImage)
        {
            Sprite _sprite = (true == _isFull) ? selectedSprite : (true == isHovered && null != hoveredSprite) ? hoveredSprite : normalSprite;
            if (null != _sprite && targetImage.sprite != _sprite) targetImage.sprite = _sprite;
        }

        if (null != overlayImage)
        {
            overlayImage.enabled = _isBlending;
            overlayImage.canvasRenderer.SetAlpha(highlightAmount);
        }

        Color _textColor = (true == isTinted) ? selectedTextColor : (true == isHovered) ? hoveredTextColor : normalTextColor;
        if (null != tabText && tabText.color != _textColor) tabText.color = _textColor;

        if (null != uiEffect)
        {
            uiEffect.shadowColor = (true == isTinted) ? selectedOutlineColor : (true == isHovered) ? hoveredOutlineColor : normalOutlineColor;
        }

        if (null != changedMark) changedMark.color = (true == isTinted) ? selectedMarkColor : markColor;
    }

    private Image CreateOverlay(Image _source)
    {
        GameObject _object = new GameObject("IMG_Highlight", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        _object.layer = _source.gameObject.layer;

        RectTransform _rect = (RectTransform)_object.transform;
        RectTransform _sourceRect = _source.rectTransform;
        _rect.SetParent(_sourceRect.parent, false);
        _rect.SetSiblingIndex(_sourceRect.GetSiblingIndex() + 1);
        _rect.anchorMin = _sourceRect.anchorMin;
        _rect.anchorMax = _sourceRect.anchorMax;
        _rect.pivot = _sourceRect.pivot;
        _rect.offsetMin = _sourceRect.offsetMin;
        _rect.offsetMax = _sourceRect.offsetMax;

        Image _overlay = _object.GetComponent<Image>();
        _overlay.sprite = selectedSprite;
        _overlay.type = _source.type;
        _overlay.pixelsPerUnitMultiplier = _source.pixelsPerUnitMultiplier;
        _overlay.material = _source.material;
        _overlay.raycastTarget = false;
        _overlay.enabled = false;
        return _overlay;
    }

    private void ApplyMark()
    {
        if (null == changedMark) return;

        float _rest = 1f - markAmount;
        changedMark.enabled = 0f < markAmount;
        changedMark.rectTransform.sizeDelta = new Vector2(MarkWidth, MarkHeight * (1f - (_rest * _rest * _rest)));
    }

    // 열기 연출로 밀린 거리와 눌림을 안쪽 그림에만 적용한다. (탭 자리는 가로 정렬이 정한다)
    private void ApplyPose()
    {
        Vector2 _appear = new Vector2(0f, appearY);
        Vector2 _press = new Vector2(0f, pressDepth);

        if (null != plateRect)
        {
            plateRect.offsetMin = plateOffsetMin + _appear;
            plateRect.offsetMax = plateOffsetMax + _appear - _press;
        }
        if (null != overlayImage)
        {
            overlayImage.rectTransform.offsetMin = plateOffsetMin + _appear;
            overlayImage.rectTransform.offsetMax = plateOffsetMax + _appear - _press;
        }
        if (null != tabText && null != plateRect) tabText.rectTransform.anchoredPosition = textPosition + _appear - _press;
        if (null != changedMark && null != plateRect) changedMark.rectTransform.anchoredPosition = markPosition + _appear - _press;
    }

    [Header("Cursor Settings")]
    [SerializeField] private Vector2 cursorPadding = new Vector2(2f, 2f);
    [SerializeField] private Vector2 cursorOffset = Vector2.zero;

    private ICursorBoxUI cursorBoxUI;
    private InputManager inputManager;

    public void SetCursorBoxUI(ICursorBoxUI _cursorBoxUI, InputManager _inputManager = null)
    {
        cursorBoxUI = _cursorBoxUI;
        inputManager = _inputManager;
    }

    public void ShowCursor()
    {
        if (null == cursorBoxUI) return;
        if (null == inputManager || false == inputManager.IsGamepadMode) return;

        RectTransform _targetRect = transform as RectTransform;
        if (null != _targetRect)
        {
            Vector2 _size = _targetRect.rect.size + cursorPadding;
            cursorBoxUI.Show(_targetRect, _size, cursorOffset, CursorMotionSettings.Subtle);
        }
    }

    public void HideCursor()
    {
        if (null == cursorBoxUI) return;
        RectTransform _targetRect = transform as RectTransform;
        if (null != _targetRect)
        {
            cursorBoxUI.Hide(_targetRect);
        }
        else
        {
            cursorBoxUI.Hide();
        }
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        isHovered = false;
        isHeld = false;
        HideCursor();
    }

    // 유니티 이벤트 함수
    public override void OnPointerDown(PointerEventData _eventData)
    {
        base.OnPointerDown(_eventData);
        if (null != _eventData && PointerEventData.InputButton.Left != _eventData.button) return;
        if (null == motion || false == motion.IsLive) return;

        isHeld = true;
        motion.Wake();
    }

    public override void OnPointerUp(PointerEventData _eventData)
    {
        base.OnPointerUp(_eventData);
        if (null != _eventData && PointerEventData.InputButton.Left != _eventData.button) return;
        if (false == isHeld) return;

        isHeld = false;
        pressTime = 0.05f;
        motion.Wake();
    }

    public override void OnPointerEnter(PointerEventData _eventData)
    {
        base.OnPointerEnter(_eventData);
        if (null != inputManager && true == inputManager.IsGamepadMode) return;

        isHovered = true;
        Sound.PlayUI(SoundID.MainMenuDot01);
        UpdateVisualState();
    }

    public override void OnPointerExit(PointerEventData _eventData)
    {
        base.OnPointerExit(_eventData);
        if (null != inputManager && true == inputManager.IsGamepadMode) return;

        isHovered = false;
        UpdateVisualState();
        HideCursor();
    }

    public bool IsMouseOver()
    {
        if (false == gameObject.activeInHierarchy) return false;
        Vector2 _mousePos = Vector2.zero;
        if (null != Mouse.current)
        {
            _mousePos = Mouse.current.position.ReadValue();
        }
        else
        {
            return false;
        }

        Canvas _canvas = GetComponentInParent<Canvas>();
        Camera _cam = (null != _canvas && _canvas.renderMode != RenderMode.ScreenSpaceOverlay) ? _canvas.worldCamera : null;
        RectTransform _rect = transform as RectTransform;
        if (null == _rect) return false;

        return RectTransformUtility.RectangleContainsScreenPoint(_rect, _mousePos, _cam);
    }

    public override void OnSelect(BaseEventData _eventData)
    {
        base.OnSelect(_eventData);
        if (null == inputManager || false == inputManager.IsGamepadMode) return;

        if (true == isHovered)
        {
            ShowCursor();
            if (null != parentGroup)
            {
                parentGroup.OnTabClicked(tabIndex);
            }
            return;
        }

        isHovered = true;
        UpdateVisualState();
        ShowCursor();

        if (null != parentGroup)
        {
            parentGroup.OnTabClicked(tabIndex);
        }
    }

    public override void OnDeselect(BaseEventData _eventData)
    {
        base.OnDeselect(_eventData);
        if (null == inputManager || false == inputManager.IsGamepadMode) return;

        isHovered = false;
        UpdateVisualState();
        HideCursor();
    }

    public void OnSubmit(BaseEventData _eventData)
    {
        OnPointerClick(null);
    }

    public void OnPointerClick(PointerEventData _eventData)
    {
        if (null != _eventData && PointerEventData.InputButton.Left != _eventData.button) return;
        if (null != parentGroup)
        {
            parentGroup.OnTabClicked(tabIndex);
        }

        if (null == inputManager || false == inputManager.IsGamepadMode)
        {
            HideCursor();
        }
    }
}
