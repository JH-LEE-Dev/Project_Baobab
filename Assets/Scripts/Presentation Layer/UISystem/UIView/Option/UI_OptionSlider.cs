using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using UnityEngine.InputSystem;

/// <summary>
/// 볼륨, 밝기 등 연속적인 범위의 값을 좌우 버튼 및 슬라이더 드래그로 조절하는 옵션 항목의 UI입니다.
/// 행(Row) 자체가 Selectable로 동작하여 게임패드 포커스 및 좌우 미세 조절을 처리합니다.
/// </summary>
public class UI_OptionSlider : Selectable, IMoveHandler
{
    // 외부 컴포넌트 참조
    [Header("UI Components")]
    [SerializeField] private TextMeshProUGUI titleText;
    [SerializeField] private TextMeshProUGUI valueText;
    [SerializeField] private Slider slider;
    [SerializeField] private UI_OptionButton leftArrowButton;
    [SerializeField] private UI_OptionButton rightArrowButton;

    public UI_OptionButton LeftArrowButton => leftArrowButton;
    public UI_OptionButton RightArrowButton => rightArrowButton;

    [Header("Settings")]
    [SerializeField] private float stepValue = 5f; // 좌우 버튼 클릭 시 변하는 양
    [SerializeField] private string valueFormat = "{0}%"; // 값 표기 형식

    [Header("Visual")]
    [SerializeField] private UI_OptionRowVisual rowVisual;
    [SerializeField] private Graphic leftArrowGraphic;
    [SerializeField] private Graphic rightArrowGraphic;

    [Header("Cursor Settings")]
    [SerializeField] private Vector2 cursorPadding = new Vector2(10f, 6f);
    [SerializeField] private Vector2 cursorOffset = Vector2.zero;

    // 내부 상태
    private Action<float> onValueChanged;
    private Action onLeftClicked;
    private Action onRightClicked;
    private ICursorBoxUI cursorBoxUI;
    private InputManager inputManager;
    private UI_CustomScroll customScroll;
    private bool isStepping = false;      // 버튼·방향키로 한 칸 움직이는 중 (아니면 끌기·막대 클릭)

    // 줄 폭이 이 값 이상이면 막대 안쪽이 200px, 아니면 100px입니다.
    private const float WideRowWidth = 504f;
    private const float NarrowBarLength = 100f;
    private const float WideBarLength = 200f;
    // 줄 오른쪽 끝에서 잰 거리: 숫자 오른쪽 끝, 왼쪽 화살표 칸 오른쪽 끝, 막대 틀 왼쪽 끝
    private const float NarrowValueRight = 170f;
    private const float WideValueRight = 282f;
    private const float NarrowLeftArrowRight = 139f;
    private const float WideLeftArrowRight = 251f;
    private const float NarrowBarLeft = 136f;
    private const float WideBarLeft = 242f;
    // 제목 칸과 숫자 사이에 남기는 폭("100%" + 간격)
    private const float ValueReserve = 38f;
    private const float EndArrowAlpha = 0.5f; // 선형 색 공간에서 시안(0.3, sRGB 혼합)과 같은 밝기가 되는 값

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

    /// <summary>줄 폭에 맞춰 막대 길이와 오른쪽 요소의 자리, 제목 칸 폭을 정합니다.</summary>
    private void ApplyRowWidth()
    {
        // Selectable은 편집 모드에서도 돈다. 여기서 값을 쓰면 프리팹에 덮어쓰기 값이 저장되므로 플레이 중에만 놓는다.
        if (false == Application.isPlaying) return;

        float _rowWidth = ((RectTransform)transform).rect.width;
        if (0f >= _rowWidth || null == slider) return;

        bool _isWide = WideRowWidth <= _rowWidth;
        float _barLength = (true == _isWide) ? WideBarLength : NarrowBarLength;
        float _valueRight = (true == _isWide) ? WideValueRight : NarrowValueRight;

        RectTransform _bar = (RectTransform)slider.transform;
        _bar.anchoredPosition = new Vector2(-((true == _isWide) ? WideBarLeft : NarrowBarLeft), _bar.anchoredPosition.y);
        _bar.sizeDelta = new Vector2(_barLength + 4f, _bar.sizeDelta.y);

        if (null != valueText)
        {
            RectTransform _value = valueText.rectTransform;
            _value.anchoredPosition = new Vector2(-_valueRight, _value.anchoredPosition.y);
        }
        if (null != leftArrowButton)
        {
            RectTransform _arrow = (RectTransform)leftArrowButton.transform;
            _arrow.anchoredPosition = new Vector2(-((true == _isWide) ? WideLeftArrowRight : NarrowLeftArrowRight), _arrow.anchoredPosition.y);
        }
        if (null != titleText)
        {
            RectTransform _title = titleText.rectTransform;
            _title.sizeDelta = new Vector2(_rowWidth - _valueRight - ValueReserve - (_title.anchoredPosition.x - GetTitleShift()), _title.sizeDelta.y);
        }

        UpdateBarEnds(false);
    }

    private float GetTitleShift()
    {
        return (null != rowVisual) ? rowVisual.TitleShift : 0f;
    }

    /// <summary>보이는 채움·손잡이를 값에 맞추고, 더 갈 수 없는 쪽 화살표를 흐립니다.</summary>
    private void UpdateBarEnds(bool _isAnimated)
    {
        if (null == slider) return;

        if (null != rowVisual) rowVisual.SetBarValue(slider.normalizedValue, _isAnimated);

        if (null != leftArrowGraphic) leftArrowGraphic.canvasRenderer.SetAlpha(slider.value <= slider.minValue ? EndArrowAlpha : 1f);
        if (null != rightArrowGraphic) rightArrowGraphic.canvasRenderer.SetAlpha(slider.value >= slider.maxValue ? EndArrowAlpha : 1f);
    }

    // 퍼블릭 초기화 및 제어 메서드
    public void Initialize(string _title, float _initialValue, float _minValue, float _maxValue, Action<float> _onValueChanged)
    {
        onValueChanged = _onValueChanged;
        
        if (null == onLeftClicked) onLeftClicked = OnLeftButtonClicked;
        if (null == onRightClicked) onRightClicked = OnRightButtonClicked;

        if (null != leftArrowButton)
        {
            leftArrowButton.Initialize(onLeftClicked);
            Navigation _noneNav = new Navigation();
            _noneNav.mode = Navigation.Mode.None;
            leftArrowButton.navigation = _noneNav;
        }
        if (null != rightArrowButton)
        {
            rightArrowButton.Initialize(onRightClicked);
            Navigation _noneNav = new Navigation();
            _noneNav.mode = Navigation.Mode.None;
            rightArrowButton.navigation = _noneNav;
        }

        if (null != slider)
        {
            // 정수 단위로만 움직여 화면의 숫자가 바뀔 때만 알린다. 저장된 소수 값은 만지지 않으면 그대로다.
            slider.wholeNumbers = true;
            slider.minValue = _minValue;
            slider.maxValue = _maxValue;

            // 알림 없이 초기값을 넣는다. 그냥 slider.value에 대입하면 프리팹에 저장된 값과
            // 다를 때 onValueChanged가 발화하는데, 이 콜백은 "유저가 값을 바꿨다"는 뜻이라
            // 옵션 창을 한 번도 열지 않아도 설정이 변경·저장되고 효과음 미리듣기까지 울린다.
            // (UI 생성 시점에 Initialize가 호출되므로 메인메뉴 진입만으로 발생한다)
            slider.SetValueWithoutNotify(_initialValue);

            Navigation _noneNav = new Navigation();
            _noneNav.mode = Navigation.Mode.None;
            slider.navigation = _noneNav;
        }

        if (null != titleText)
        {
            titleText.text = _title;
        }

        // 슬라이더가 클램프·정수화한 뒤의 값을 표기해야 눈금과 숫자가 어긋나지 않는다.
        UpdateValueDisplay(null != slider ? slider.value : _initialValue);
    }

    public void SetCustomScroll(UI_CustomScroll _scroll)
    {
        customScroll = _scroll;
    }

    /// <summary>
    /// 바깥(설정값)의 현재 상태를 UI에 반영합니다.
    ///
    /// 유저 조작이 아니므로 onValueChanged를 발화시키지 않습니다. 여기서 콜백이 돌면 UI가 방금
    /// 읽어온 값을 그대로 되돌려 써서 "변경됨"으로 취급되고, 창을 열기만 해도 설정이 저장됩니다.
    /// 대신 내부 리스너가 돌지 않으므로 표기는 직접 갱신합니다.
    /// </summary>
    public void UpdateValue(float _value)
    {
        if (null != slider)
        {
            slider.SetValueWithoutNotify(_value);
            UpdateValueDisplay(slider.value);
        }
        else
        {
            UpdateValueDisplay(_value);
        }
    }

    private void UpdateValueDisplay(float _value, bool _isAnimated = false)
    {
        if (null != valueText)
        {
            valueText.SetText(valueFormat, Mathf.RoundToInt(_value));
        }

        UpdateBarEnds(_isAnimated);
    }

    public new bool IsInteractable => interactable && ((null != leftArrowButton && true == leftArrowButton.IsInteractable) || (null != rightArrowButton && true == rightArrowButton.IsInteractable) || (null != slider && true == slider.interactable));

    public void SetInteractable(bool _isInteractable)
    {
        interactable = _isInteractable;

        if (null != slider) slider.interactable = _isInteractable;
        if (null != leftArrowButton) leftArrowButton.SetInteractable(_isInteractable);
        if (null != rightArrowButton) rightArrowButton.SetInteractable(_isInteractable);

        if (null != valueText)
        {
            Color _color = valueText.color;
            _color.a = true == _isInteractable ? 1f : 0.5f;
            valueText.color = _color;
        }
    }

    private void OnSliderValueChanged(float _newValue)
    {
        // 닫히는 동안 잡고 있던 막대를 끌어도 되돌린 설정을 다시 바꾸지 않는다.
        if (null != rowVisual && true == rowVisual.IsClosing) return;

        UpdateValueDisplay(_newValue, isStepping);
        if (false == isStepping && null != rowVisual) rowVisual.SetDragging();

        if (null != onValueChanged)
        {
            onValueChanged.Invoke(_newValue);
        }
    }

    private bool ChangeSliderValue(float _delta)
    {
        if (null == slider) return false;
        float _oldValue = slider.value;
        float _newValue = Mathf.Clamp(slider.value + _delta, slider.minValue, slider.maxValue);
        if (Mathf.Approximately(_oldValue, _newValue)) return false;
        isStepping = true;
        slider.value = _newValue;
        isStepping = false;
        return true;
    }

    private void OnLeftButtonClicked()
    {
        StepWithFeedback(-1);
    }

    private void OnRightButtonClicked()
    {
        StepWithFeedback(1);
    }

    private void StepWithFeedback(int _direction)
    {
        bool _isMoved = ChangeSliderValue(_direction * stepValue);
        if (null == rowVisual) return;

        if (true == _isMoved) rowVisual.PlayArrowNudge(_direction);
        else rowVisual.PlayEndBump(_direction);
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
        Camera _cam = (null != _canvas && RenderMode.ScreenSpaceOverlay != _canvas.renderMode) ? _canvas.worldCamera : null;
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

        if (null != slider)
        {
            slider.onValueChanged.AddListener(OnSliderValueChanged);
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
                if (true == ChangeSliderValue(-stepValue))
                {
                    Sound.PlayUI(SoundID.OptionClick);
                }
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
                if (true == ChangeSliderValue(stepValue))
                {
                    Sound.PlayUI(SoundID.OptionClick);
                }
            }
            eventData.Use();
            return;
        }

        base.OnMove(eventData);
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        if (null != slider)
        {
            slider.onValueChanged.RemoveListener(OnSliderValueChanged);
        }
        onValueChanged = null;
        onLeftClicked = null;
        onRightClicked = null;
        cursorBoxUI = null;
        inputManager = null;
        customScroll = null;
    }
}
