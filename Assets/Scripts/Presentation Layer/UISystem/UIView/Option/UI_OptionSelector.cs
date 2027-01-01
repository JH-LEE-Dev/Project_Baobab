using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using UnityEngine.InputSystem;
using DG.Tweening;

/// <summary>
/// 언어, 화면 모드 등 좌우 버튼으로 단순 선택지를 바꾸는 옵션 항목의 UI입니다.
/// 행(Row) 자체가 Selectable로 동작하여 게임패드 포커스 및 좌우 조작을 처리합니다.
/// </summary>
public class UI_OptionSelector : Selectable, IMoveHandler
{
    // 외부 컴포넌트 참조
    [Header("UI Components")]
    [SerializeField] private TextMeshProUGUI titleText;
    [SerializeField] private TextMeshProUGUI valueText;
    [SerializeField] private UI_OptionButton leftArrowButton;
    [SerializeField] private UI_OptionButton rightArrowButton;

    public UI_OptionButton LeftArrowButton => leftArrowButton;
    public UI_OptionButton RightArrowButton => rightArrowButton;

    [Header("Visual")]
    [SerializeField] private UI_OptionRowVisual rowVisual;

    [Header("Cursor Settings")]
    [SerializeField] private Vector2 cursorPadding = new Vector2(10f, 6f);
    [SerializeField] private Vector2 cursorOffset = Vector2.zero;

    // 내부 상태
    private Action onLeftClicked;
    private Action onRightClicked;
    private Action cachedHandleLeft;
    private Action cachedHandleRight;
    private int pendingDirection = 0;
    private ICursorBoxUI cursorBoxUI;
    private InputManager inputManager;
    private UI_CustomScroll customScroll;

    // rowVisual이 없는 선택기(첫 실행 언어 선택 창)의 화살표 밀기에만 쓴다.
    private RectTransform leftArrowRect;
    private RectTransform rightArrowRect;
    private Vector2 leftArrowBasePosition;
    private Vector2 rightArrowBasePosition;
    private const float ArrowNudgeDistance = 3f;
    private const float ArrowNudgeSeconds = 0.1f;

    // 줄 오른쪽 끝에서 왼쪽 화살표 칸까지(163)와 제목 칸 사이 간격(4)
    private const float TitleReserve = 167f;

    public void ApplyFocusVisual(bool _isFocused)
    {
        if (true == _isFocused)
        {
            if (null == inputManager || false == inputManager.IsGamepadMode) return;
        }

        SetHighlight(_isFocused);
    }

    private void SetHighlight(bool _isHighlighted)
    {
        if (null != rowVisual) rowVisual.SetHighlighted(_isHighlighted);
    }

    // 마우스로 줄에 올릴 때 패드 이동과 같은 소리를 냅니다. 흐린 줄과 막대를 끄는 중에는 내지 않습니다.
    // 화살표 위로 바로 들어오면 화살표가 같은 소리를 내므로 겹치지 않게 건너뜁니다.
    private void PlayHoverSound(PointerEventData _eventData)
    {
        if (false == IsInteractable) return;
        if (null != _eventData && true == _eventData.dragging) return;
        if (null != leftArrowButton && true == leftArrowButton.IsMouseOver()) return;
        if (null != rightArrowButton && true == rightArrowButton.IsMouseOver()) return;

        Sound.PlayUI(SoundID.MainMenuDot01);
    }

    private void ApplyRowWidth()
    {
        // Selectable은 편집 모드에서도 돈다. 여기서 값을 쓰면 프리팹에 덮어쓰기 값이 저장되므로 플레이 중에만 놓는다.
        if (false == Application.isPlaying) return;

        float _rowWidth = ((RectTransform)transform).rect.width;
        if (0f >= _rowWidth || null == titleText) return;

        RectTransform _title = titleText.rectTransform;
        _title.sizeDelta = new Vector2(_rowWidth - TitleReserve - (_title.anchoredPosition.x - ((null != rowVisual) ? rowVisual.TitleShift : 0f)), _title.sizeDelta.y);
    }

    // 퍼블릭 초기화 및 제어 메서드
    public void Initialize(string _title, string _initialValue, Action _onLeft, Action _onRight)
    {
        onLeftClicked = _onLeft;
        onRightClicked = _onRight;

        // 화살표 콜백을 감싸 입력 방향을 기록한다. 콜백 안에서 UpdateValue가 불리면 그 방향으로 연출한다.
        if (null == cachedHandleLeft) cachedHandleLeft = HandleLeftClicked;
        if (null == cachedHandleRight) cachedHandleRight = HandleRightClicked;
        CacheArrowBasePositions();
        if (null != leftArrowButton)
        {
            leftArrowButton.Initialize(cachedHandleLeft);
            Navigation _noneNav = new Navigation();
            _noneNav.mode = Navigation.Mode.None;
            leftArrowButton.navigation = _noneNav;
        }
        if (null != rightArrowButton)
        {
            rightArrowButton.Initialize(cachedHandleRight);
            Navigation _noneNav = new Navigation();
            _noneNav.mode = Navigation.Mode.None;
            rightArrowButton.navigation = _noneNav;
        }

        if (null != titleText)
        {
            titleText.text = _title;
        }

        UpdateValue(_initialValue);
    }

    public void SetCustomScroll(UI_CustomScroll _scroll)
    {
        customScroll = _scroll;
    }

    public void UpdateValue(string _value)
    {
        if (null != valueText)
        {
            string _previous = valueText.text;
            bool _changed = false == string.Equals(_previous, _value);
            valueText.text = _value;

            if (0 != pendingDirection && true == _changed && null != rowVisual)
            {
                rowVisual.PlayValueSwap(_previous, pendingDirection);
            }
        }
    }

    private void HandleLeftClicked()
    {
        InvokeWithDirection(onLeftClicked, -1);
    }

    private void HandleRightClicked()
    {
        InvokeWithDirection(onRightClicked, 1);
    }

    private void InvokeWithDirection(Action _callback, int _direction)
    {
        pendingDirection = _direction;
        if (null != rowVisual) rowVisual.PlayArrowNudge(_direction);
        else PlayArrowNudge(_direction);

        _callback?.Invoke();

        pendingDirection = 0;
    }

    private void CacheArrowBasePositions()
    {
        if (null != rowVisual) return;

        if (null == leftArrowRect && null != leftArrowButton)
        {
            leftArrowRect = leftArrowButton.transform as RectTransform;
            leftArrowBasePosition = leftArrowRect.anchoredPosition;
        }
        if (null == rightArrowRect && null != rightArrowButton)
        {
            rightArrowRect = rightArrowButton.transform as RectTransform;
            rightArrowBasePosition = rightArrowRect.anchoredPosition;
        }
    }

    /// <summary>누른 쪽 화살표가 바깥으로 밀렸다 돌아옵니다. rowVisual이 있는 줄은 rowVisual이 같은 연출을 맡습니다.</summary>
    private void PlayArrowNudge(int _direction)
    {
        RectTransform _arrow = (0 < _direction) ? rightArrowRect : leftArrowRect;
        if (null == _arrow || false == _arrow.gameObject.activeInHierarchy) return;

        _arrow.DOKill();
        Vector2 _base = (0 < _direction) ? rightArrowBasePosition : leftArrowBasePosition;
        _arrow.anchoredPosition = new Vector2(_base.x + _direction * ArrowNudgeDistance, _base.y);
        _arrow.DOAnchorPosX(_base.x, ArrowNudgeSeconds, true).SetEase(Ease.OutQuad).SetUpdate(true);
    }

    private void ResetArrowNudge()
    {
        if (null != leftArrowRect)
        {
            leftArrowRect.DOKill();
            leftArrowRect.anchoredPosition = leftArrowBasePosition;
        }
        if (null != rightArrowRect)
        {
            rightArrowRect.DOKill();
            rightArrowRect.anchoredPosition = rightArrowBasePosition;
        }
    }

    public new bool IsInteractable => interactable && ((null != leftArrowButton && true == leftArrowButton.IsInteractable) || (null != rightArrowButton && true == rightArrowButton.IsInteractable));

    public void SetInteractable(bool _isInteractable)
    {
        interactable = _isInteractable;

        if (null != leftArrowButton) leftArrowButton.SetInteractable(_isInteractable);
        if (null != rightArrowButton) rightArrowButton.SetInteractable(_isInteractable);
        
        // 시각적 피드백 처리 (알파값 조절 등)
        if (null != valueText)
        {
            Color _color = valueText.color;
            _color.a = true == _isInteractable ? 1f : 0.5f;
            valueText.color = _color;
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
        Camera _cam = (null != _canvas && _canvas.renderMode != RenderMode.ScreenSpaceOverlay) ? _canvas.worldCamera : null;
        RectTransform _rect = transform as RectTransform;
        if (null == _rect) return false;

        return RectTransformUtility.RectangleContainsScreenPoint(_rect, _mousePos, _cam);
    }

    public override void OnPointerEnter(PointerEventData eventData)
    {
        base.OnPointerEnter(eventData);
        if (null != inputManager && true == inputManager.IsGamepadMode) return;
        SetHighlight(true);
        PlayHoverSound(eventData);
    }

    public override void OnPointerExit(PointerEventData eventData)
    {
        base.OnPointerExit(eventData);
        if (null != inputManager && true == inputManager.IsGamepadMode) return;
        SetHighlight(false);
    }

    public override void OnSelect(BaseEventData eventData)
    {
        base.OnSelect(eventData);
        if (null == inputManager || false == inputManager.IsGamepadMode) return;

        ShowCursor();
        ApplyFocusVisual(true);
        Sound.PlayUI(SoundID.MainMenuDot01);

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

    protected override void Awake()
    {
        base.Awake();
        transition = Transition.None;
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
        ResetArrowNudge();
        ApplyFocusVisual(false);
        HideCursor();
    }

    public override void OnMove(AxisEventData eventData)
    {
        if (false == IsInteractable) return;

        if (MoveDirection.Left == eventData.moveDir)
        {
            if (null != leftArrowButton)
            {
                leftArrowButton.OnPointerClick(null);
            }
            else
            {
                onLeftClicked?.Invoke();
                Sound.PlayUI(SoundID.OptionClick);
            }
            eventData.Use();
            return;
        }
        else if (MoveDirection.Right == eventData.moveDir)
        {
            if (null != rightArrowButton)
            {
                rightArrowButton.OnPointerClick(null);
            }
            else
            {
                onRightClicked?.Invoke();
                Sound.PlayUI(SoundID.OptionClick);
            }
            eventData.Use();
            return;
        }

        base.OnMove(eventData);
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        onLeftClicked = null;
        onRightClicked = null;
        cachedHandleLeft = null;
        cachedHandleRight = null;
        cursorBoxUI = null;
        inputManager = null;
        customScroll = null;
    }
}
