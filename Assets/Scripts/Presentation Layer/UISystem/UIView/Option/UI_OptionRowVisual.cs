using System;
using Coffee.UIEffects;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 옵션 행 하나의 겉모습(고른 줄 남색 판, 글자·화살표 색, 초록 바뀜 표시, 키 그림 외곽선)과 그 움직임을 맡습니다.
/// 행 컴포넌트는 상태만 전달하고 색과 움직임은 여기서 정합니다.
/// 자체 Update는 없고 UI_OptionMotion이 Tick으로 진행합니다. 창이 열려 있지 않으면 상태를 바로 반영합니다.
/// </summary>
public class UI_OptionRowVisual : MonoBehaviour
{
    //외부 의존성
    [Header("Plate")]
    [SerializeField] private Image highlightImage;
    [SerializeField] private Sprite pressedSprite;              // 눌린 판(그늘 1px)
    [SerializeField] private Image changedMark;

    [Header("Tinted")]
    [SerializeField] private TMP_Text[] texts;
    [SerializeField] private UI_OptionButton[] arrowButtons;
    [SerializeField] private Graphic[] iconGraphics;           // 밝은 판에서는 글자색, 고른 줄에서는 원래 색 (언어 줄 지구본)

    [Header("Slider (Optional)")]
    [SerializeField] private Image barImage;
    [SerializeField] private Sprite barSprite;
    [SerializeField] private Sprite barHighlightSprite;
    [SerializeField] private RectTransform barFill;             // Slider가 아니라 여기서 움직이는 채움
    [SerializeField] private RectTransform barHandle;           // Slider가 아니라 여기서 움직이는 손잡이
    [SerializeField] private RectTransform barGhost;            // 바뀐 구간

    [Header("Motion Targets")]
    [SerializeField] private RectTransform titleRoot;           // 고른 줄에서 오른쪽으로 밀리는 제목(패드 키 줄은 자물쇠 묶음)
    [SerializeField] private RectTransform[] pressTargets;      // 눌리면 함께 내려가는 줄 안의 것들
    [SerializeField] private RectTransform prevArrowArt;
    [SerializeField] private RectTransform nextArrowArt;

    [Header("Value Swap (Optional)")]
    [SerializeField] private RectMask2D valueClip;              // 값이 바뀌는 동안만 켠다
    [SerializeField] private TMP_Text valueText;
    [SerializeField] private TMP_Text outgoingValueText;

    [Header("Key Icon (Optional)")]
    [SerializeField] private UIEffect keyIconEffect;
    [SerializeField] private Image keyIconImage;
    [SerializeField] private Image keyFlashImage;               // 새 키가 찍힐 때 남는 금색
    [SerializeField] private RectTransform keyTextRect;         // 그림이 없는 키의 글자

    [Header("Lock Icon (Optional)")]
    [SerializeField] private Image lockImage;
    [SerializeField] private Color lockColor = new Color32(0x8D, 0x8F, 0x9F, 0xFF);
    [SerializeField] private Color highlightLockColor = new Color32(0xA9, 0xAB, 0xD0, 0xFF);

    [Header("Colors")]
    [SerializeField] private Color textColor = new Color32(0x26, 0x28, 0x3C, 0xFF);
    [SerializeField] private Color highlightTextColor = Color.white;
    [SerializeField] private Color markColor = new Color32(0x5F, 0xA6, 0x4B, 0xFF);
    [SerializeField] private Color highlightMarkColor = new Color32(0xA7, 0xE0, 0x8A, 0xFF);

    // 화살표 올림·누름은 글자색에 이 배율을 곱한다.
    private const float ArrowHoverShade = 0.8f;
    private const float ArrowClickShade = 0.6f;

    private const float HighlightRate = 26f;
    private const float HighlightSnap = 0.02f;
    private const float TitleShiftDistance = 3f;
    private const float MarkInSeconds = 0.12f;
    private const float MarkOutSeconds = 0.14f;
    private const float MarkWidth = 3f;
    private const float MarkHeight = 14f;
    private const float BarRate = 34f;
    private const float BarSnap = 0.0015f;
    private const float GhostHold = 0.12f;
    private const float GhostRate = 16f;
    private const float GhostSnap = 0.004f;
    private const float HandleRaise = 2f;
    private const float HandleHeight = 4f;          // Slider가 쓰던 손잡이의 sizeDelta.y
    private const float BumpSeconds = 0.16f;
    private const float BumpDistance = 2.4f;
    private const float NudgeSeconds = 0.12f;
    private const float NudgeDistance = 3f;
    private const float SwapSeconds = 0.15f;
    private const float SwapFlashSeconds = 0.24f;
    private const float SwapWidth = 104f;
    private const float PressDeep = 0.08f;
    private const float PressEnd = 0.12f;
    private const float PressDepth = 2f;
    private const float StampHidden = 0.09f;
    private const float StampDrop = 0.1f;
    private const float StampOffset = 6f;
    private const float StampEnd = 0.2f;
    private const float ShakeSeconds = 0.28f;
    private const float ShakePeriod = 0.093f;
    private const float ShakeDistance = 2.4f;
    private const float Idle = -1f;

    private static readonly Color SwapFlashColor = new Color32(0xFF, 0xD5, 0x4F, 0xFF);

    //내부 의존성
    private UI_OptionMotion motion;
    private RectTransform plate;
    private CanvasGroup plateGroup;
    private Action onTintChanged;
    private Action<UI_OptionRowVisual, bool> onHighlightChanged;
    private Vector2[] pressBasePositions;
    private Vector2 titleBasePosition;
    private Vector2 valueBasePosition;
    private Vector2 keyIconBasePosition;
    private Vector2 keyTextBasePosition;
    private Vector2 lockBasePosition;
    private bool isCached = false;

    //상태 변수
    private bool isHighlighted = false;
    private bool isChanged = false;
    private bool isTinted = false;
    private float highlightAmount = 0f;
    private float markAmount = 0f;
    private float barTarget = 0f;
    private float barShown = 0f;
    private float barGhostShown = 0f;
    private float barChangedTime = 0f;
    private bool isBarMoving = false;
    private bool isDragging = false;
    private float bumpTime = Idle;
    private float bumpDirection = 0f;
    private float nudgeTime = Idle;
    private int nudgeDirection = 0;
    private float swapTime = Idle;
    private float swapDirection = 0f;
    private float pressTime = Idle;
    private float pressDepth = 0f;
    private float stampTime = 0f;
    private bool isStamping = false;
    private float shakeTime = Idle;
    private Vector2 appearOffset = Vector2.zero;

    /// <summary>지금 판 상태의 글자색입니다. 값 바뀜 연출이 되돌아갈 색도 이 값입니다.</summary>
    public Color CurrentTextColor => (true == isTinted) ? highlightTextColor : textColor;

    /// <summary>제목이 지금 밀려 있는 거리입니다. 제목 칸 폭을 잴 때 뺍니다.</summary>
    public float TitleShift => (null != titleRoot && true == isCached) ? titleRoot.anchoredPosition.x - titleBasePosition.x : 0f;

    /// <summary>키 그림이 있는 줄인지입니다.</summary>
    public bool HasKey => null != keyIconImage;

    /// <summary>창이 열려 있어 새 키를 찍거나 값을 움직여 보여 줄 수 있는 상태인지입니다.</summary>
    public bool CanPlay => null != motion && true == motion.IsLive && true == gameObject.activeInHierarchy;

    /// <summary>창이 닫히는 중인지입니다. 이 동안에는 보이는 모습을 바꾸지 않습니다.</summary>
    public bool IsClosing => null != motion && true == motion.IsFrozen && true == gameObject.activeInHierarchy;

    //퍼블릭 초기화 및 제어 메서드
    public void BindMotion(UI_OptionMotion _motion)
    {
        motion = _motion;
        EnsureCached();
    }

    /// <summary>글자색이 바뀌는 순간을 알려 줄 곳을 정합니다. (글자로 나오는 키의 색)</summary>
    public void SetTintListener(Action _listener)
    {
        onTintChanged = _listener;
    }

    /// <summary>줄이 강조되거나 풀리는 순간을 알려 줄 곳을 정합니다. 마우스·패드 모두 여기로 모입니다. (미리보기 창)</summary>
    public void SetHighlightListener(Action<UI_OptionRowVisual, bool> _listener)
    {
        onHighlightChanged = _listener;
    }

    public void SetHighlighted(bool _isHighlighted)
    {
        bool _isSame = isHighlighted == _isHighlighted;
        isHighlighted = _isHighlighted;
        if (false == _isSame) onHighlightChanged?.Invoke(this, _isHighlighted);
        if (true == IsClosing) return;

        if (false == CanPlay)
        {
            highlightAmount = (true == isHighlighted) ? 1f : 0f;
            EnsureCached();
            ApplyHighlight(true);
            return;
        }
        motion.Wake();
    }

    public void SetChanged(bool _isChanged)
    {
        isChanged = _isChanged;
        if (true == IsClosing) return;

        if (false == CanPlay)
        {
            markAmount = (true == isChanged) ? 1f : 0f;
            ApplyMark();
            return;
        }
        motion.Wake();
    }

    /// <summary>막대의 값(0~1)을 정합니다. 막대 길이가 바뀐 때에도 다시 부릅니다.</summary>
    /// <param name="_isAnimated">버튼·방향키로 한 칸 움직인 경우만 따라가며 움직입니다. 끌기는 즉시입니다.</param>
    public void SetBarValue(float _value, bool _isAnimated)
    {
        if (true == IsClosing) return;

        bool _isChangedValue = barTarget != _value;
        barTarget = _value;

        if (false == _isAnimated || false == CanPlay)
        {
            // 값이 그대로면 진행 중인 움직임을 두고 자리만 다시 놓는다.
            if (true == _isChangedValue || false == isBarMoving)
            {
                barShown = _value;
                barGhostShown = _value;
                isBarMoving = false;
            }
            ApplyBar();
            return;
        }

        if (false == _isChangedValue) return;

        barChangedTime = 0f;
        isBarMoving = true;
        motion.Wake();
    }

    /// <summary>막대를 끄는 동안 손잡이를 키웁니다. 손을 떼면 스스로 돌아옵니다.</summary>
    public void SetDragging()
    {
        if (false == CanPlay || null == Mouse.current || false == Mouse.current.leftButton.isPressed) return;

        isDragging = true;
        ApplyBar();
        motion.Wake();
    }

    /// <summary>막대 끝에서 더 누르면 손잡이가 끝에 부딪혔다 돌아옵니다.</summary>
    public void PlayEndBump(int _direction)
    {
        if (false == CanPlay) return;

        bumpDirection = _direction;
        bumpTime = 0f;
        motion.Wake();
    }

    public void PlayArrowNudge(int _direction)
    {
        if (false == CanPlay) return;

        ResetArrows();
        nudgeDirection = _direction;
        nudgeTime = 0f;
        ApplyArrows();
        motion.Wake();
    }

    /// <summary>이전 값이 나가고 지금 값이 누른 쪽에서 들어옵니다.</summary>
    public void PlayValueSwap(string _previousValue, int _direction)
    {
        if (false == CanPlay || null == valueText) return;

        EnsureCached();
        swapDirection = _direction;
        swapTime = 0f;
        if (null != valueClip) valueClip.enabled = true;
        if (null != outgoingValueText)
        {
            outgoingValueText.text = _previousValue;
            outgoingValueText.enabled = true;
        }
        ApplySwap();
        motion.Wake();
    }

    public void PlayPress()
    {
        if (false == CanPlay) return;

        pressTime = 0f;
        ApplyPress();
        motion.Wake();
    }

    /// <summary>키 그림이 _delay 뒤에 위에서 찍히고 금색이 잠깐 남습니다.</summary>
    public void PlayStamp(float _delay)
    {
        if (false == CanPlay || null == keyIconImage) return;

        EnsureCached();
        stampTime = -_delay;
        isStamping = true;
        ApplyStamp();
        motion.Wake();
    }

    public void PlayLockShake()
    {
        if (false == CanPlay || null == lockImage) return;

        if (0f > shakeTime) lockBasePosition = lockImage.rectTransform.anchoredPosition;
        shakeTime = 0f;
        motion.Wake();
    }

    /// <summary>열기·탭 넘기기의 투명도와 밀린 거리입니다. (1, 0, 0)이면 원래 모습입니다.</summary>
    public void SetAppear(float _alpha, float _x, float _y)
    {
        EnsureCached();
        if (null != plateGroup) plateGroup.alpha = _alpha;
        appearOffset = new Vector2(_x, _y);
        ApplyPlate();
    }

    /// <summary>진행 중인 움직임을 끝내고 지금 상태의 모습으로 맞춥니다.</summary>
    public void Snap()
    {
        EnsureCached();

        highlightAmount = (true == isHighlighted) ? 1f : 0f;
        markAmount = (true == isChanged) ? 1f : 0f;
        barShown = barTarget;
        barGhostShown = barTarget;
        isBarMoving = false;
        isDragging = false;
        bumpTime = Idle;

        ResetArrows();
        EndSwap();
        EndPress();
        EndStamp();
        EndShake();

        ApplyHighlight(true);
        ApplyMark();
        ApplyBar();
    }

    /// <returns>아직 움직이는 것이 있으면 true</returns>
    public bool Tick(float _dt)
    {
        if (false == gameObject.activeInHierarchy) return false;

        bool _moving = false;
        _moving |= TickHighlight(_dt);
        _moving |= TickMark(_dt);
        _moving |= TickBar(_dt);

        if (0f <= nudgeTime)
        {
            nudgeTime += _dt;
            if (NudgeSeconds <= nudgeTime) ResetArrows();
            else ApplyArrows();
            _moving = true;
        }

        if (0f <= swapTime)
        {
            swapTime += _dt;
            if (SwapFlashSeconds <= swapTime) EndSwap();
            else ApplySwap();
            _moving = true;
        }

        if (0f <= pressTime)
        {
            pressTime += _dt;
            if (PressEnd <= pressTime) EndPress();
            else ApplyPress();
            _moving = true;
        }

        if (true == isStamping)
        {
            stampTime += _dt;
            if (StampEnd <= stampTime) EndStamp();
            else ApplyStamp();
            _moving = true;
        }

        if (0f <= shakeTime)
        {
            shakeTime += _dt;
            if (ShakeSeconds <= shakeTime)
            {
                EndShake();
            }
            else
            {
                float _x = ShakeDistance * Mathf.Sin(shakeTime * Mathf.PI * 2f / ShakePeriod) * (1f - (shakeTime / ShakeSeconds));
                lockImage.rectTransform.anchoredPosition = lockBasePosition + new Vector2(_x, 0f);
            }
            _moving = true;
        }

        return _moving;
    }

    //내부 메서드
    private void EnsureCached()
    {
        if (true == isCached) return;
        isCached = true;

        Transform _visuals = transform.Find("Visuals");
        if (null != _visuals)
        {
            plate = _visuals as RectTransform;
            if (false == _visuals.TryGetComponent(out plateGroup))
            {
                plateGroup = _visuals.gameObject.AddComponent<CanvasGroup>();
            }
        }

        if (null != titleRoot) titleBasePosition = titleRoot.anchoredPosition;
        if (null != valueText) valueBasePosition = valueText.rectTransform.anchoredPosition;
        if (null != keyIconImage) keyIconBasePosition = keyIconImage.rectTransform.anchoredPosition;
        if (null != keyTextRect) keyTextBasePosition = keyTextRect.anchoredPosition;

        pressBasePositions = new Vector2[(null != pressTargets) ? pressTargets.Length : 0];
        for (int i = 0; pressBasePositions.Length > i; i++)
        {
            if (null != pressTargets[i]) pressBasePositions[i] = pressTargets[i].anchoredPosition;
        }
    }

    private static float OutCubic(float _t)
    {
        float _rest = 1f - Mathf.Clamp01(_t);
        return 1f - (_rest * _rest * _rest);
    }

    private bool TickHighlight(float _dt)
    {
        float _target = (true == isHighlighted) ? 1f : 0f;
        if (highlightAmount == _target) return false;

        highlightAmount += (_target - highlightAmount) * (1f - Mathf.Exp(-HighlightRate * _dt));
        if (HighlightSnap > Mathf.Abs(highlightAmount - _target)) highlightAmount = _target;
        ApplyHighlight(false);
        return true;
    }

    // 남색 판은 투명도로만 섞고, 글자색 등은 절반을 넘는 순간 한 번만 바꾼다. (글자를 매 프레임 다시 만들지 않는다)
    private void ApplyHighlight(bool _forceTint)
    {
        if (null != highlightImage)
        {
            highlightImage.enabled = 0f < highlightAmount;
            highlightImage.canvasRenderer.SetAlpha(highlightAmount);
        }

        if (null != titleRoot)
        {
            float _y = titleRoot.anchoredPosition.y;
            titleRoot.anchoredPosition = new Vector2(titleBasePosition.x + (TitleShiftDistance * highlightAmount), _y);
        }

        bool _isTinted = 0.5f < highlightAmount;
        if (false == _forceTint && _isTinted == isTinted) return;

        isTinted = _isTinted;
        ApplyTint();
    }

    private void ApplyTint()
    {
        Color _color = CurrentTextColor;
        for (int i = 0; null != texts && texts.Length > i; i++)
        {
            if (null == texts[i]) continue;

            // 비활성 흐림(알파)은 그대로 둔다.
            Color _next = _color;
            _next.a = texts[i].color.a;
            texts[i].color = _next;
        }

        for (int i = 0; null != arrowButtons && arrowButtons.Length > i; i++)
        {
            if (null == arrowButtons[i]) continue;
            arrowButtons[i].SetGraphicColors(_color, Shade(_color, ArrowHoverShade), Shade(_color, ArrowClickShade));
        }

        for (int i = 0; null != iconGraphics && iconGraphics.Length > i; i++)
        {
            if (null != iconGraphics[i]) iconGraphics[i].color = _color;
        }

        if (null != barImage)
        {
            barImage.sprite = (true == isTinted) ? barHighlightSprite : barSprite;
        }

        if (null != changedMark)
        {
            changedMark.color = (true == isTinted) ? highlightMarkColor : markColor;
        }

        if (null != lockImage)
        {
            lockImage.color = (true == isTinted) ? highlightLockColor : lockColor;
        }

        if (null != keyIconEffect)
        {
            // 외곽선 설정(Outline8, 흰색)은 프리팹에 두고 켜고 끈다. 실행 중 shadowMode를 바꾸면 재질이 갱신되지 않아 외곽선이 그려지지 않는다.
            keyIconEffect.enabled = isTinted;
        }

        onTintChanged?.Invoke();
    }

    private bool TickMark(float _dt)
    {
        float _target = (true == isChanged) ? 1f : 0f;
        if (markAmount == _target) return false;

        markAmount = Mathf.MoveTowards(markAmount, _target, _dt / ((0f < _target) ? MarkInSeconds : MarkOutSeconds));
        ApplyMark();
        return true;
    }

    private void ApplyMark()
    {
        if (null == changedMark) return;

        changedMark.enabled = 0f < markAmount;
        changedMark.rectTransform.sizeDelta = new Vector2(MarkWidth, MarkHeight * OutCubic(markAmount));
    }

    private bool TickBar(float _dt)
    {
        bool _moving = false;

        if (true == isDragging)
        {
            if (null == Mouse.current || false == Mouse.current.leftButton.isPressed)
            {
                isDragging = false;
                ApplyBar();
            }
            _moving = true;
        }

        if (true == isBarMoving)
        {
            barShown += (barTarget - barShown) * (1f - Mathf.Exp(-BarRate * _dt));
            if (BarSnap > Mathf.Abs(barShown - barTarget)) barShown = barTarget;

            barChangedTime += _dt;
            if (GhostHold < barChangedTime)
            {
                barGhostShown += (barTarget - barGhostShown) * (1f - Mathf.Exp(-GhostRate * _dt));
                if (GhostSnap > Mathf.Abs(barGhostShown - barTarget)) barGhostShown = barTarget;
            }

            isBarMoving = barShown != barTarget || barGhostShown != barTarget;
            ApplyBar();
            _moving = true;
        }

        if (0f <= bumpTime)
        {
            bumpTime += _dt;
            if (BumpSeconds <= bumpTime) bumpTime = Idle;
            ApplyBar();
            _moving = true;
        }

        return _moving;
    }

    // Slider가 채움·손잡이를 놓던 것과 같은 방식(앵커)으로 놓는다.
    private void ApplyBar()
    {
        if (null == barFill || null == barHandle) return;

        barFill.anchorMin = Vector2.zero;
        barFill.anchorMax = new Vector2(barShown, 1f);

        // 채움 영역의 폭이 막대 안쪽 길이다.
        float _length = ((RectTransform)barFill.parent).rect.width;
        float _end = Mathf.Max(0f, (barShown * _length) + 2f - _length);
        float _bump = (0f <= bumpTime) ? bumpDirection * BumpDistance * Mathf.Sin(Mathf.PI * bumpTime / BumpSeconds) : 0f;

        barHandle.anchorMin = new Vector2(barShown, 0f);
        barHandle.anchorMax = new Vector2(barShown, 1f);
        barHandle.anchoredPosition = new Vector2(_bump - _end, 0f);
        barHandle.sizeDelta = new Vector2(barHandle.sizeDelta.x, HandleHeight + ((true == isDragging) ? HandleRaise : 0f));

        if (null != barGhost)
        {
            float _from = Mathf.Min(barShown, barGhostShown);
            float _width = Mathf.Abs(barGhostShown - barShown) * _length;
            bool _show = 0.01f < _width;
            if (barGhost.gameObject.activeSelf != _show) barGhost.gameObject.SetActive(_show);
            if (true == _show)
            {
                barGhost.anchoredPosition = new Vector2((_from * _length) + 1f, 0f);
                barGhost.sizeDelta = new Vector2(_width, 0f);
            }
        }
    }

    private void ApplyArrows()
    {
        RectTransform _art = (0 < nudgeDirection) ? nextArrowArt : prevArrowArt;
        if (null == _art) return;

        _art.anchoredPosition = new Vector2(nudgeDirection * NudgeDistance * (1f - OutCubic(nudgeTime / NudgeSeconds)), 0f);
    }

    private void ResetArrows()
    {
        nudgeTime = Idle;
        if (null != prevArrowArt) prevArrowArt.anchoredPosition = Vector2.zero;
        if (null != nextArrowArt) nextArrowArt.anchoredPosition = Vector2.zero;
    }

    private void ApplySwap()
    {
        float _slide = OutCubic(swapTime / SwapSeconds);
        valueText.rectTransform.anchoredPosition = valueBasePosition + new Vector2(swapDirection * SwapWidth * (1f - _slide), 0f);

        Color _base = CurrentTextColor;
        Color _color = Color.Lerp(_base, SwapFlashColor, 1f - (swapTime / SwapFlashSeconds));
        _color.a = valueText.color.a;
        valueText.color = _color;

        if (null == outgoingValueText) return;

        bool _showOutgoing = SwapSeconds > swapTime;
        if (outgoingValueText.enabled != _showOutgoing) outgoingValueText.enabled = _showOutgoing;
        if (false == _showOutgoing) return;

        _base.a = _color.a;
        if (outgoingValueText.color != _base) outgoingValueText.color = _base;
        outgoingValueText.rectTransform.anchoredPosition = valueBasePosition - new Vector2(swapDirection * SwapWidth * _slide, 0f);
    }

    private void EndSwap()
    {
        if (0f > swapTime) return;
        swapTime = Idle;

        valueText.rectTransform.anchoredPosition = valueBasePosition;
        Color _color = CurrentTextColor;
        _color.a = valueText.color.a;
        valueText.color = _color;

        if (null != outgoingValueText) outgoingValueText.enabled = false;
        if (null != valueClip) valueClip.enabled = false;
    }

    private void ApplyPress()
    {
        pressDepth = (PressDeep > pressTime) ? PressDepth : 1f;
        ApplyPressPose();
    }

    private void EndPress()
    {
        pressTime = Idle;
        if (0f == pressDepth) return;

        pressDepth = 0f;
        ApplyPressPose();
    }

    // 판은 위쪽만 내려오고(아래는 그대로) 눌린 판 그림은 그늘이 얇다. 안의 것들은 눌린 만큼 내려간다.
    private void ApplyPressPose()
    {
        ApplyPlate();
        if (null != highlightImage)
        {
            // 눌린 그림에는 위쪽 2px 빈칸이 이미 있어, 끝까지 눌린 동안에는 그만큼 위로 늘려 판의 윗변과 맞춘다.
            bool _useArt = PressDepth <= pressDepth && null != pressedSprite;
            highlightImage.overrideSprite = (true == _useArt) ? pressedSprite : null;
            highlightImage.rectTransform.offsetMax = new Vector2(0f, (true == _useArt) ? PressDepth : 0f);
        }

        // 판 가운데가 절반 내려가므로 나머지 절반을 더 내린다.
        for (int i = 0; pressBasePositions.Length > i; i++)
        {
            if (null == pressTargets[i]) continue;

            Vector2 _position = pressTargets[i].anchoredPosition;
            pressTargets[i].anchoredPosition = new Vector2(_position.x, pressBasePositions[i].y - (pressDepth * 0.5f));
        }
    }

    private void ApplyPlate()
    {
        if (null == plate) return;

        plate.offsetMin = appearOffset;
        plate.offsetMax = appearOffset - new Vector2(0f, pressDepth);
    }

    private void ApplyStamp()
    {
        // 찍히기 직전 잠깐 비었다가, 위에서 내려앉는다. 글자가 아닌 렌더러 투명도로만 가린다.
        bool _hidden = 0f > stampTime && -StampHidden < stampTime;
        float _drop = (0f <= stampTime && PressEnd > stampTime) ? StampOffset * (1f - OutCubic(stampTime / StampDrop)) : 0f;
        Vector2 _offset = new Vector2(0f, _drop);

        keyIconImage.canvasRenderer.SetAlpha((true == _hidden) ? 0f : 1f);
        keyIconImage.rectTransform.anchoredPosition = keyIconBasePosition + _offset - new Vector2(0f, pressDepth * 0.5f);
        if (null != keyTextRect)
        {
            keyTextRect.anchoredPosition = keyTextBasePosition + _offset - new Vector2(0f, pressDepth * 0.5f);
            SetTextAlpha(keyTextRect, (true == _hidden) ? 0f : 1f);
        }

        if (null != keyFlashImage)
        {
            bool _flash = 0f <= stampTime && true == keyIconImage.enabled;
            keyFlashImage.enabled = _flash;
            if (true == _flash)
            {
                keyFlashImage.sprite = keyIconImage.sprite;
                keyFlashImage.canvasRenderer.SetAlpha(Mathf.Clamp01(1f - (stampTime / StampEnd)));
            }
        }
    }

    private void EndStamp()
    {
        if (false == isStamping) return;
        isStamping = false;

        keyIconImage.canvasRenderer.SetAlpha(1f);
        keyIconImage.rectTransform.anchoredPosition = keyIconBasePosition;
        if (null != keyTextRect)
        {
            keyTextRect.anchoredPosition = keyTextBasePosition;
            SetTextAlpha(keyTextRect, 1f);
        }
        if (null != keyFlashImage) keyFlashImage.enabled = false;
    }

    private static void SetTextAlpha(RectTransform _text, float _alpha)
    {
        if (true == _text.TryGetComponent(out CanvasRenderer _renderer)) _renderer.SetAlpha(_alpha);
    }

    private void EndShake()
    {
        if (0f > shakeTime) return;
        shakeTime = Idle;
        lockImage.rectTransform.anchoredPosition = lockBasePosition;
    }

    private static Color Shade(Color _color, float _scale)
    {
        return new Color(_color.r * _scale, _color.g * _scale, _color.b * _scale, _color.a);
    }

    //유니티 이벤트 함수
    private void Awake()
    {
        EnsureCached();
        highlightAmount = (true == isHighlighted) ? 1f : 0f;
        markAmount = (true == isChanged) ? 1f : 0f;
        ApplyHighlight(true);
        ApplyMark();
    }

    private void OnDisable()
    {
        SetAppear(1f, 0f, 0f);
        Snap();
    }
}
