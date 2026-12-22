using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.InputSystem;

/// <summary>
/// 옵션 패널 - 컨트롤(조작) 탭의 키보드/마우스 전용 키 변경 행 컴포넌트입니다.
/// 행 자체가 단일 Selectable 버튼으로 작동하며, 마우스 클릭 또는 패드/키보드 선택 후 Submit 시 리바인딩 프롬프트를 엽니다.
/// </summary>
public class UI_OptionKeyBindRow : Selectable,
    IMoveHandler,
    ISubmitHandler,
    IPointerClickHandler,
    IPointerEnterHandler,
    IPointerExitHandler
{
    [Header("UI Components")]
    [SerializeField] private TextMeshProUGUI actionNameText;     // 액션 한글 이름
    [SerializeField] private Image keyIconImage;                  // 키 아이콘 이미지
    [SerializeField] private TextMeshProUGUI keyFallbackText;    // 아이콘 없을 때 폴백 텍스트

    [Header("Conflict Warning")]
    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color conflictColor = Color.red;

    [Header("Visual")]
    [SerializeField] private UI_OptionRowVisual rowVisual;

    [Header("Cursor Settings")]
    [SerializeField] private Vector2 cursorPadding = new Vector2(10f, 10f);
    [SerializeField] private Vector2 cursorOffset = Vector2.zero;

    [Header("Sound Settings")]
    [SerializeField] private SoundID hoverSoundId = SoundID.MainMenuDot01;
    [SerializeField] private SoundID clickSoundId = SoundID.OptionClick;

    private ERebindableAction boundAction;
    private KeyIconDatabase iconDatabase;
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

    public ERebindableAction BoundAction => boundAction;
    public new bool IsInteractable => isInteractableState && interactable;

    public void Initialize(
        ERebindableAction _action,
        string _label,
        string _bindingPath,
        string _displayString,
        bool _isConflict,
        KeyIconDatabase _iconDB,
        Action<ERebindableAction> _onRebind)
    {
        boundAction = _action;
        iconDatabase = _iconDB;
        onRebindRequested = _onRebind;

        if (null != actionNameText)
        {
            actionNameText.text = _label;
        }

        Refresh(_bindingPath, _displayString, _isConflict);
    }

    public void SetInteractable(bool _interactable)
    {
        isInteractableState = _interactable;
        interactable = _interactable;
        if (false == _interactable)
        {
            ApplyFocusVisual(false);
            HideCursor();
        }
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

    public void SetCustomScroll(UI_CustomScroll _customScroll)
    {
        customScroll = _customScroll;
    }

    public void Refresh(string _bindingPath, string _displayString, bool _isConflict)
    {
        Sprite _icon = null;
        if (null != iconDatabase && false == string.IsNullOrEmpty(_bindingPath))
        {
            _icon = iconDatabase.GetIcon(_bindingPath);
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
                keyFallbackText.text = _displayString;
            }
        }

        ApplyKeyColor();
        ApplyRowWidth();

        if (true == _isNewKey && null != rowVisual) rowVisual.PlayStamp(StampDelay);
    }

    public void RefreshLabel(string _label)
    {
        if (null != actionNameText)
        {
            actionNameText.text = _label;
        }

        ApplyRowWidth();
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
            keyIconImage.color = (true == isConflict) ? conflictColor : normalColor;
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
        float _titleLeft = _title.anchoredPosition.x - ((null != rowVisual) ? rowVisual.TitleShift : 0f);
        _title.sizeDelta = new Vector2(_rowWidth - _titleLeft - RowSidePadding - KeyIconWidth - KeyNameGap, _title.sizeDelta.y);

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
