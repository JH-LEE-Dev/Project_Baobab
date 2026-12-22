using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.InputSystem;

/// <summary>
/// 옵션 패널 - 컨트롤(조작) 탭의 게임패드 전용 키 변경 행 컴포넌트입니다.
/// 행 자체가 단일 Selectable 버튼으로 작동하며, 패드로 선택 후 A 버튼(Submit) 클릭 시 리바인딩 프롬프트를 엽니다.
/// </summary>
public class UI_OptionGamepadKeyBindRow : Selectable,
    IMoveHandler,
    ISubmitHandler,
    IPointerClickHandler,
    IPointerEnterHandler,
    IPointerExitHandler
{
    [Header("UI Components")]
    [SerializeField] private TextMeshProUGUI actionNameText;     // 액션 한글 이름
    [SerializeField] private Image keyIconImage;                  // 패드 버튼 아이콘 이미지
    [SerializeField] private TextMeshProUGUI keyFallbackText;    // 아이콘 없을 때 폴백 텍스트
    [SerializeField] private GameObject lockIndicator;           // 리바인드 불가(이동 등) 잠금 표시 UI

    [Header("Conflict Warning")]
    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color conflictColor = Color.red;
    [SerializeField] private Color disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.5f);

    [Header("Visual")]
    [SerializeField] private UI_OptionRowVisual rowVisual;
    [SerializeField] private RectTransform nameGroup;           // 자물쇠 + 액션 이름 묶음

    [Header("Cursor Settings")]
    [SerializeField] private Vector2 cursorPadding = new Vector2(10f, 10f);
    [SerializeField] private Vector2 cursorOffset = Vector2.zero;

    [Header("Sound Settings")]
    [SerializeField] private SoundID hoverSoundId = SoundID.MainMenuDot01;
    [SerializeField] private SoundID clickSoundId = SoundID.OptionClick;

    private ERebindableAction boundAction;
    private bool isRebindable = true;
    private KeyIconDatabase iconDatabase;
    private EGamepadIconSet iconSet = EGamepadIconSet.Xbox;
    private Action<ERebindableAction> onRebindRequested;
    private ICursorBoxUI cursorBoxUI;
    private InputManager inputManager;
    private UI_CustomScroll customScroll;
    private bool isInteractableState = true;
    private bool isConflict = false;
    private string shownBindingPath;      // 새 키가 찍히는 연출을 할지 비교하는 값
    private Action cachedApplyKeyColor;

    private const float RowSidePadding = 12f;
    private const float KeyIconWidth = 16f;
    private const float KeyNameGap = 6f;
    private const float StampDelay = 0.16f; // 키 입력 창이 걷히는 동안 기다린다
    private const float LockAdvance = 15f; // 자물쇠 9 + 간격 6

    public ERebindableAction BoundAction => boundAction;
    public bool IsRebindable => isRebindable;
    public new bool IsInteractable => isInteractableState && interactable;

    public void Initialize(
        ERebindableAction _action,
        string _label,
        string _bindingPath,
        string _displayString,
        bool _isConflict,
        bool _isRebindable,
        KeyIconDatabase _iconDB,
        Action<ERebindableAction> _onRebind,
        EGamepadIconSet _iconSet = EGamepadIconSet.Xbox)
    {
        boundAction = _action;
        iconDatabase = _iconDB;
        onRebindRequested = _onRebind;
        iconSet = _iconSet;

        if (null != actionNameText)
        {
            actionNameText.text = _label;
        }

        Refresh(_bindingPath, _displayString, _isConflict, _isRebindable, _iconSet);
    }

    public void Refresh(string _bindingPath, string _displayString, bool _isConflict, bool _isRebindable = true, EGamepadIconSet? _iconSet = null)
    {
        if (null != _iconSet)
        {
            iconSet = _iconSet.Value;
        }
        isRebindable = _isRebindable;

        if (null != lockIndicator)
        {
            lockIndicator.SetActive(false == _isRebindable);
        }

        Sprite _icon = null;
        if (null != iconDatabase && false == string.IsNullOrEmpty(_bindingPath))
        {
            _icon = iconDatabase.GetIcon(_bindingPath, iconSet);
        }

        isConflict = _isConflict;

        // 창이 열린 채 키가 바뀐 줄은 새 키가 찍힌다. (열 때의 갱신은 CanPlay가 꺼져 있어 조용히 반영된다)
        bool _isNewKey = null != shownBindingPath && false == string.Equals(shownBindingPath, _bindingPath);
        shownBindingPath = _bindingPath;

        if (null != _icon)
        {
            if (null != keyIconImage)
            {
                keyIconImage.sprite = _icon;
                keyIconImage.enabled = true;
            }
            if (null != keyFallbackText)
            {
                keyFallbackText.gameObject.SetActive(false);
            }
        }
        else
        {
            if (null != keyIconImage)
            {
                keyIconImage.enabled = false;
            }
            if (null != keyFallbackText)
            {
                keyFallbackText.gameObject.SetActive(true);
                keyFallbackText.text = FormatGamepadDisplayString(_bindingPath, _displayString);
            }
        }

        ApplyKeyColor();
        ApplyRowWidth();

        if (true == _isNewKey && null != rowVisual) rowVisual.PlayStamp(StampDelay);
    }

    private string FormatGamepadDisplayString(string _bindingPath, string _rawDisplayString)
    {
        if (false == string.IsNullOrWhiteSpace(_rawDisplayString))
        {
            return _rawDisplayString;
        }

        if (true == string.IsNullOrEmpty(_bindingPath)) return string.Empty;

        if (true == _bindingPath.Contains("buttonSouth")) return "A";
        if (true == _bindingPath.Contains("buttonEast")) return "B";
        if (true == _bindingPath.Contains("buttonWest")) return "X";
        if (true == _bindingPath.Contains("buttonNorth")) return "Y";
        if (true == _bindingPath.Contains("leftTrigger")) return "LT";
        if (true == _bindingPath.Contains("rightTrigger")) return "RT";
        if (true == _bindingPath.Contains("leftShoulder")) return "LB";
        if (true == _bindingPath.Contains("rightShoulder")) return "RB";
        if (true == _bindingPath.Contains("leftStickPress")) return "LS";
        if (true == _bindingPath.Contains("rightStickPress")) return "RS";
        if (true == _bindingPath.Contains("leftStick")) return "Left Stick";
        if (true == _bindingPath.Contains("rightStick")) return "Right Stick";
        if (true == _bindingPath.Contains("dpad/up")) return "D-Up";
        if (true == _bindingPath.Contains("dpad/down")) return "D-Down";
        if (true == _bindingPath.Contains("dpad/left")) return "D-Left";
        if (true == _bindingPath.Contains("dpad/right")) return "D-Right";
        if (true == _bindingPath.Contains("start")) return "Start";
        if (true == _bindingPath.Contains("select")) return "Select";

        return _bindingPath.Replace("<Gamepad>/", "");
    }

    public void RefreshLabel(string _label)
    {
        if (null != actionNameText)
        {
            actionNameText.text = _label;
        }

        ApplyRowWidth();
    }

    /// <summary>적용하지 않은 변경이 있는 줄이면 초록 표시를 켭니다.</summary>
    public void SetChanged(bool _isChanged)
    {
        if (null != rowVisual) rowVisual.SetChanged(_isChanged);
    }

    public void SetCursorBoxUI(ICursorBoxUI _cursorBoxUI, InputManager _inputManager = null)
    {
        cursorBoxUI = _cursorBoxUI;
        inputManager = _inputManager;
    }

    public void SetCustomScroll(UI_CustomScroll _scroll)
    {
        customScroll = _scroll;
    }

    public void ApplyFocusVisual(bool _isFocused)
    {
        if (null != rowVisual) rowVisual.SetHighlighted(_isFocused);
        ApplyKeyColor();
    }

    // 겹친 키는 빨강, 그 밖에는 아이콘은 원래 색, 글자 키는 판에 맞는 글자색입니다.
    private void ApplyKeyColor()
    {
        if (null != keyIconImage)
        {
            keyIconImage.color = (true == isConflict) ? conflictColor : ((false == isRebindable) ? disabledColor : normalColor);
        }
        if (null != keyFallbackText && null != rowVisual)
        {
            keyFallbackText.color = (true == isConflict) ? conflictColor : rowVisual.CurrentTextColor;
        }
    }

    /// <summary>줄 폭에 맞춰 이름 칸을 정하고, 글자로 나오는 키는 이름 뒤에 남는 폭에서 말줄임합니다.</summary>
    private void ApplyRowWidth()
    {
        // Selectable은 편집 모드에서도 돈다. 여기서 값을 쓰면 프리팹에 덮어쓰기 값이 저장되므로 플레이 중에만 놓는다.
        if (false == Application.isPlaying) return;

        float _rowWidth = ((RectTransform)transform).rect.width;
        if (0f >= _rowWidth || null == actionNameText) return;

        RectTransform _title = actionNameText.rectTransform;
        float _lockWidth = (false == isRebindable) ? LockAdvance : 0f;
        float _titleLeft = RowSidePadding + _lockWidth;
        float _titleWidth = _rowWidth - _titleLeft - RowSidePadding - KeyIconWidth - KeyNameGap;
        if (null != nameGroup) nameGroup.sizeDelta = new Vector2(_titleWidth + _lockWidth, nameGroup.sizeDelta.y);
        _title.sizeDelta = new Vector2(_titleWidth, _title.sizeDelta.y);

        if (null != keyFallbackText && true == keyFallbackText.gameObject.activeSelf)
        {
            float _nameWidth = Mathf.Min(_title.sizeDelta.x, Mathf.Ceil(actionNameText.preferredWidth));
            RectTransform _key = keyFallbackText.rectTransform;
            _key.sizeDelta = new Vector2(Mathf.Floor(_rowWidth - _titleLeft - _nameWidth - KeyNameGap - RowSidePadding), _key.sizeDelta.y);
        }
    }

    public void ShowCursor()
    {
        if (null == cursorBoxUI) return;
        if (null == inputManager || false == inputManager.IsGamepadMode) return;

        RectTransform _targetRect = transform as RectTransform;
        if (null != _targetRect)
        {
            Vector2 _size = _targetRect.rect.size + cursorPadding;
            cursorBoxUI.Show(_targetRect, _size, cursorOffset, CursorMotionSettings.RowSubtle);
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
        Camera _cam = (null != _canvas && RenderMode.ScreenSpaceOverlay != _canvas.renderMode) ? _canvas.worldCamera : null;
        RectTransform _rect = transform as RectTransform;
        if (null == _rect) return false;

        return RectTransformUtility.RectangleContainsScreenPoint(_rect, _mousePos, _cam);
    }

    public override void OnSelect(BaseEventData eventData)
    {
        base.OnSelect(eventData);
        if (null == inputManager || false == inputManager.IsGamepadMode) return;

        ShowCursor();
        ApplyFocusVisual(true);
        Sound.PlayUI(hoverSoundId);

        if (null == customScroll)
        {
            customScroll = GetComponentInParent<UI_CustomScroll>();
        }
        if (null != customScroll)
        {
            customScroll.EnsureVisible(transform as RectTransform);
        }
    }

    public override void OnDeselect(BaseEventData eventData)
    {
        base.OnDeselect(eventData);
        if (null == inputManager || false == inputManager.IsGamepadMode) return;

        ApplyFocusVisual(false);
        HideCursor();
    }

    public override void OnPointerEnter(PointerEventData eventData)
    {
        base.OnPointerEnter(eventData);
        if (null != inputManager && true == inputManager.IsGamepadMode) return;
        ApplyFocusVisual(true);
        // 흐린 줄과 누른 채 끄는 중에는 소리를 내지 않습니다.
        if (false == IsInteractable || (null != eventData && true == eventData.dragging)) return;
        Sound.PlayUI(hoverSoundId);
    }

    public override void OnPointerExit(PointerEventData eventData)
    {
        base.OnPointerExit(eventData);
        if (null != inputManager && true == inputManager.IsGamepadMode) return;
        ApplyFocusVisual(false);
    }

    public void OnSubmit(BaseEventData eventData)
    {
        ExecuteRebindRequest();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (null != eventData && PointerEventData.InputButton.Left != eventData.button) return;
        ExecuteRebindRequest();
    }

    private void ExecuteRebindRequest()
    {
        if (false == IsInteractable) return;
        if (false == isRebindable)
        {
            if (null != rowVisual) rowVisual.PlayLockShake();
            return;
        }

        Sound.PlayUI(clickSoundId);
        if (null != rowVisual) rowVisual.PlayPress();

        if (null != onRebindRequested)
        {
            onRebindRequested.Invoke(boundAction);
        }
    }

    public override void OnMove(AxisEventData eventData)
    {
        if (false == IsInteractable) return;

        base.OnMove(eventData);
    }

    protected override void Awake()
    {
        base.Awake();
        transition = Transition.None;

        if (null != rowVisual && true == Application.isPlaying)
        {
            cachedApplyKeyColor = ApplyKeyColor;
            rowVisual.SetTintListener(cachedApplyKeyColor);
        }
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        ApplyRowWidth();
    }

    protected override void OnRectTransformDimensionsChange()
    {
        base.OnRectTransformDimensionsChange();
        ApplyRowWidth();
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        ApplyFocusVisual(false);
        HideCursor();
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        onRebindRequested = null;
        cachedApplyKeyColor = null;
        cursorBoxUI = null;
        inputManager = null;
        customScroll = null;
    }
}
