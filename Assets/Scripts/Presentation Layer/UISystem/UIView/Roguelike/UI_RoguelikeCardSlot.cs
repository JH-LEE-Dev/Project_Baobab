using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Handles card selection, entrance motion, and slot feedback.</summary>
public class UI_RoguelikeCardSlot : MonoBehaviour
{
    private enum EAnim
    {
        Idle,
        Intro,
        Fade,
        Move,
        Shake,
    }

    private struct DustMotion
    {
        public Vector2 endOffset;
        public float delay;
        public float travelSeconds;
        public float lifetime;
        public int startFrame;
    }

    private const float GrowSeconds = 0.34f;
    private const float AirHoldSeconds = 0.065f;
    private const float DropSeconds = 0.08f;
    private const float LandSquashSeconds = 0.027f;
    private const float LandRecoilSeconds = 0.073f;
    private const float LandReboundSeconds = 0.114f;
    private const float LandSeconds = 0.17f;
    private const float ArrivalSeconds = GrowSeconds + AirHoldSeconds + DropSeconds;
    private const int EntranceHeightPixels = 22;
    private const float ShineDelaySeconds = 1f;
    private const float ShineDurationSeconds = 0.30f;
    private const float ShineIntervalSeconds = 3f;
    private const float IdleFloatRampSeconds = 0.32f;
    private const int DustCount = 12;
    private const int DustStartFrameCount = 5;
    private static readonly System.Random VisualRandom = new System.Random();
    private const float MaxDustDelay = 0.055f;
    private const float MaxDustLifetime = 0.88f;
    private const float DustSeconds = MaxDustLifetime + MaxDustDelay;
    private static readonly float[] DustFrameStarts = { 0.29f, 0.52f, 0.83f, 0.93f };
    private const float ShakeStepSeconds = 0.03f;
    private static readonly int[] ShakePattern = { -2, 2, -2, 2, -1, 1, 0 };
    private const float DisabledButtonAlpha = 0.4f;
    private const float RerollFocusSeconds = 0.1f;
    private static readonly Color RerollIdleColor = new Color(0.9f, 0.88f, 0.84f, 1f);
    private static readonly Color RerollFocusColor = Color.white;
    // 리롤 버튼 말랑 스프링(찌그러짐 q: 배율 (1 + q, 1 - q)). 첫 정점 크기로 적고 속도로 바꿀 때 감쇠 몫(1.5배)을 곱한다.
    private const float RerollJellyOmega = 30f;
    private const float RerollJellyDamping = 0.28f;
    private const float RerollJellyFocusKick = -0.12f;
    private const float RerollJellyClickKick = 0.2f;
    private const float RerollJellyKickCompensation = 1.5f;
    private const float RerollJellyMax = 0.25f;
    private const float RerollJellyStep = 1f / 120f;

    public event Action<UI_RoguelikeCardSlot> ClickedEvent;
    public event Action<UI_RoguelikeCardSlot> RevealedEvent;
    public event Action<UI_RoguelikeCardSlot> LandedEvent;
    public event Action<UI_RoguelikeCardSlot> RerollClickedEvent;

    //외부 의존성 (프리팹에서 연결)
    [SerializeField] private UI_RoguelikeCard card;
    [SerializeField] private Sprite cardShadowSprite;
    [SerializeField] private Sprite[] landingDustFrames;
    [SerializeField] private UI_RoguelikeSelectRelay relay;
    [SerializeField] private Button button;
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private UI_RoguelikeRareRevealFx rareFx;
    [Header("칸별 리롤 버튼")]
    [SerializeField] private Button rerollButton;
    [SerializeField] private CanvasGroup rerollGroup;
    [SerializeField] private UI_RoguelikeSelectRelay rerollRelay;
    [SerializeField] private Image rerollBackground;
    [SerializeField] private RectTransform rerollIconRect;

    //상태 변수
    private RoguelikeCardViewData data;
    private int offerIndex;
    private EAnim anim;
    private float animTime;
    private float animDuration;
    private Vector2 moveFrom;
    private Vector2 moveTo;
    private bool bRevealed;
    private bool bFocused;
    private bool bLanded;
    private float landedTime = -1f;
    private float bobPhase;
    private float bobSpeed;
    private float tiltPhase;
    private float tiltSpeed;
    private Image[] landingDust;
    private readonly DustMotion[] dustMotion = new DustMotion[DustCount];
    private float dustTime = DustSeconds;
    private bool bRerollAvailable = true;
    private bool bRerollVisible;
    private float rerollFocusTarget;
    private float rerollFocusAmount;
    private float rerollIconBaseY;
    private float rerollJelly;
    private float rerollJellyVelocity;
    private float rerollJellyClock;
    private bool bRerollJellyActive;

    public int OfferIndex => offerIndex;
    public RoguelikeCardViewData Data => data;
    public bool IsRevealed => bRevealed;
    public bool IsIntroPlaying => EAnim.Intro == anim;
    public UI_RoguelikeSelectRelay Relay => relay;
    public Button SelectButton => button;
    public UI_RoguelikeCard Card => card;
    public Button RerollButton => rerollButton;
    public UI_RoguelikeSelectRelay RerollRelay => rerollRelay;

    /// <summary>이 칸에 카드를 채우고 켠다. 앞면·원래 위치·불투명 상태로 시작한다.</summary>
    public void Bind(int _offerIndex, in RoguelikeCardViewData _data)
    {
        offerIndex = _offerIndex;
        data = _data;
        bFocused = false;

        gameObject.SetActive(true);
        StopLandedEffects();
        ClearEntrance();
        if (null != rareFx) rareFx.Stop();
        card.SetSelectionStyle(cardShadowSprite);
        card.SetData(_data);

        anim = EAnim.Idle;
        bRevealed = true;
        canvasGroup.alpha = 1f;
        card.SetFaceDown(false);
        card.SetFlipWidth(card.FrameWidth);
        card.SetShakeOffset(0);
        card.ResetMotion();
    }

    public void Unbind()
    {
        StopLandedEffects();
        anim = EAnim.Idle;
        ClearEntrance();
        if (null != rareFx) rareFx.Stop();
        SetRerollVisible(false);
        gameObject.SetActive(false);
    }

    /// <summary>칸별 리롤 버튼을 보이거나 숨긴다. 숨기면 포커스 표시도 처음 상태로 돌린다.</summary>
    public void SetRerollVisible(bool _bVisible)
    {
        if (null == rerollButton) return;

        bRerollVisible = _bVisible;
        if (false == _bVisible) ResetRerollFocus();
        rerollButton.gameObject.SetActive(_bVisible && false == IsIntroPlaying);
    }

    /// <summary>칸별 리롤 버튼 사용 가능 여부. 못 쓰면 회색(알파 DisabledButtonAlpha)이 되고 Button이 클릭을 막는다.</summary>
    public void SetRerollAvailable(bool _bAvailable)
    {
        if (null == rerollButton) return;

        bRerollAvailable = _bAvailable;
        rerollButton.interactable = _bAvailable;
        ApplyRerollAlpha();
    }

    private void ApplyRerollAlpha()
    {
        if (null == rerollGroup) return;

        rerollGroup.alpha = true == bRerollAvailable ? 1f : DisabledButtonAlpha;
    }

    /// <summary>칸별 리롤 버튼 포커스 표시: 배경이 밝아지고 아이콘이 1px 뜬다(0.1초, unscaled).</summary>
    public void SetRerollFocused(bool _bFocused)
    {
        if (true == _bFocused && 1f > rerollFocusTarget) KickRerollJelly(RerollJellyFocusKick);
        rerollFocusTarget = true == _bFocused ? 1f : 0f;
    }

    private void KickRerollJelly(float _peak)
    {
        rerollJellyVelocity += _peak * RerollJellyOmega * RerollJellyKickCompensation;
        bRerollJellyActive = true;
    }

    /// <summary>리롤 버튼 말랑 스프링 진행(unscaled, 고정 단계). 멈추면 배율을 정확히 1로 맞춘다.</summary>
    private void UpdateRerollJelly()
    {
        if (false == bRerollJellyActive) return;

        rerollJellyClock += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        while (RerollJellyStep <= rerollJellyClock)
        {
            rerollJellyClock -= RerollJellyStep;
            rerollJellyVelocity += (-RerollJellyOmega * RerollJellyOmega * rerollJelly - 2f * RerollJellyDamping * RerollJellyOmega * rerollJellyVelocity) * RerollJellyStep;
            rerollJelly = Mathf.Clamp(rerollJelly + rerollJellyVelocity * RerollJellyStep, -RerollJellyMax, RerollJellyMax);
        }

        if (Mathf.Abs(rerollJelly) < 0.002f && Mathf.Abs(rerollJellyVelocity) < 0.06f) ResetRerollJelly();
        else rerollButton.transform.localScale = new Vector3(1f + rerollJelly, 1f - rerollJelly, 1f);
    }

    private void ResetRerollJelly()
    {
        rerollJelly = 0f;
        rerollJellyVelocity = 0f;
        rerollJellyClock = 0f;
        bRerollJellyActive = false;
        if (null != rerollButton) rerollButton.transform.localScale = Vector3.one;
    }

    private void ResetRerollFocus()
    {
        ResetRerollJelly();
        rerollFocusTarget = 0f;
        rerollFocusAmount = 0f;
        if (null == rerollBackground) return;

        rerollBackground.color = RerollIdleColor;
        Vector2 iconPosition = rerollIconRect.anchoredPosition;
        rerollIconRect.anchoredPosition = new Vector2(iconPosition.x, rerollIconBaseY);
    }

    private void UpdateRerollFocus()
    {
        if (rerollFocusAmount == rerollFocusTarget) return;

        rerollFocusAmount = Mathf.MoveTowards(rerollFocusAmount, rerollFocusTarget, Time.unscaledDeltaTime / RerollFocusSeconds);
        rerollBackground.color = Color.Lerp(RerollIdleColor, RerollFocusColor, rerollFocusAmount);

        Vector2 iconPosition = rerollIconRect.anchoredPosition;
        rerollIconRect.anchoredPosition = new Vector2(iconPosition.x, rerollIconBaseY + Mathf.Round(rerollFocusAmount));
    }

    private void OnRerollButtonClicked()
    {
        KickRerollJelly(RerollJellyClickKick);
        RerollClickedEvent?.Invoke(this);
    }

    /// <summary>화면 안 위치(정수 픽셀). 칸의 앵커·피벗은 프리팹에서 가운데 앵커, 왼쪽 아래 피벗이다.</summary>
    public void SetPosition(Vector2 _position)
    {
        ((RectTransform)transform).anchoredPosition = _position;
    }

    public Vector2 GetPosition()
    {
        return ((RectTransform)transform).anchoredPosition;
    }

    public void SetFocused(bool _bFocused)
    {
        bFocused = _bFocused;
        if (false == IsIntroPlaying) card.SetHovered(_bFocused);
    }

    /// <summary>다른 카드가 선택 중일 때 어둡게(밝기 대비).</summary>
    public void SetDimmed(bool _bDimmed)
    {
        card.SetDimmed(_bDimmed);
    }

    /// <summary>선택하는 순간 프레임이 짧게 번쩍이며 쫀득하게 찌그러졌다 튄다.</summary>
    public void PlayFlash()
    {
        card.PlayFlash();
        card.PlayPop();
    }

    public void PlayIntro(float _delay)
    {
        StopLandedEffects();
        ClearEntrance();
        anim = EAnim.Intro;
        animTime = -_delay;
        bRevealed = false;
        bLanded = false;
        if (null != rerollButton) rerollButton.gameObject.SetActive(false);
        card.SetHovered(false);
        card.SetSummonHidden(true);
    }

    public void FinishEntrance()
    {
        ClearEntrance();
        CompleteIntro();
    }

    private void ClearEntrance()
    {
        card.SetSummonHidden(false);
        card.ClearEntrancePose();
        dustTime = DustSeconds;
        if (null == landingDust) return;

        for (int i = 0; i < landingDust.Length; i++) landingDust[i].enabled = false;
    }

    private void CompleteIntro()
    {
        if (false == IsIntroPlaying) return;

        anim = EAnim.Idle;
        SetRerollVisible(bRerollVisible);
        card.SetSummonHidden(false);
        card.ClearEntrancePose();
        card.SetHovered(bFocused);
        if (landedTime < 0f) StartLandedEffects(0f);
        bRevealed = true;
        RevealedEvent?.Invoke(this);
        LandedEvent?.Invoke(this);
    }

    /// <summary>_duration초 동안 흐려지며 사라진다(고르지 않은 카드).</summary>
    public void PlayFade(float _duration)
    {
        FinishEntrance();
        StopLandedEffects();
        SetRerollVisible(false);
        anim = EAnim.Fade;
        animTime = 0f;
        animDuration = Mathf.Max(0.01f, _duration);
    }

    /// <summary>_to(정수 픽셀)로 _duration초 동안 이동한다(고른 카드가 화면 중앙으로).</summary>
    public void PlayMove(Vector2 _to, float _duration)
    {
        FinishEntrance();
        StopLandedEffects();
        SetRerollVisible(false);
        anim = EAnim.Move;
        animTime = 0f;
        animDuration = Mathf.Max(0.01f, _duration);
        moveFrom = GetPosition();
        moveTo = _to;
    }

    /// <summary>구매·리롤이 거절됐을 때 좌우로 정수 픽셀 흔들린다.</summary>
    public void PlayReject()
    {
        FinishEntrance();
        anim = EAnim.Shake;
        animTime = 0f;
    }

    /// <summary>마우스를 누르는 동안 카드가 눌린다. 뒷면에서는 반응하지 않는다.</summary>
    private void OnPressedChanged(bool _bPressed)
    {
        card.SetPressed(_bPressed && bRevealed);
    }

    /// <summary>패드·키보드 제출 순간 짧게 눌린다.</summary>
    private void OnSubmitted()
    {
        if (bRevealed) card.PlayPressPulse();
    }

    private void OnButtonClicked()
    {
        if (false == bRevealed) return;

        ClickedEvent?.Invoke(this);
    }

    private void UpdateIntro(float _dt)
    {
        animTime += _dt;
        EvaluateIntro(animTime);
    }

    private void EvaluateIntro(float _time)
    {
        if (_time < 0f) return;

        card.SetSummonHidden(false);
        if (_time < GrowSeconds)
        {
            float t = Mathf.Clamp01(_time / GrowSeconds);
            float x = t - 1f;
            float scale = 1f + 3.6f * x * x * x + 2.6f * x * x;
            float white = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.10f, 0.86f, t));
            card.SetEntrancePose(Vector2.one * Mathf.Max(0f, scale), EntranceHeightPixels, 1f, white);
            return;
        }

        if (_time < ArrivalSeconds)
        {
            float drop = Mathf.InverseLerp(GrowSeconds + AirHoldSeconds, ArrivalSeconds, _time);
            float fall = drop * drop;
            card.SetEntrancePose(Vector2.one, Mathf.RoundToInt(EntranceHeightPixels * (1f - fall)), 1f - fall, 0f);
            return;
        }

        float contact = _time - ArrivalSeconds;
        if (false == bLanded)
        {
            bLanded = true;
            StartLandedEffects(contact);
            StartLandingDust();
            dustTime = Mathf.Min(contact, DustSeconds);
            DrawLandingDust(dustTime);
        }

        if (LandSeconds <= contact)
        {
            CompleteIntro();
            return;
        }

        float squash = EvaluateLandingSquash(contact);
        card.SetEntrancePose(new Vector2(1f + 0.72f * squash, 1f - squash), 0, 0f, 0f);
    }

    private static float EvaluateLandingSquash(float _contact)
    {
        if (_contact < LandSquashSeconds)
            return Mathf.SmoothStep(0f, 0.23f, _contact / LandSquashSeconds);
        if (_contact < LandRecoilSeconds)
            return Mathf.SmoothStep(0.23f, -0.10f, Mathf.InverseLerp(LandSquashSeconds, LandRecoilSeconds, _contact));
        if (_contact < LandReboundSeconds)
            return Mathf.SmoothStep(-0.10f, 0.036f, Mathf.InverseLerp(LandRecoilSeconds, LandReboundSeconds, _contact));

        return Mathf.SmoothStep(0.036f, 0f, Mathf.InverseLerp(LandReboundSeconds, LandSeconds, _contact));
    }

    private void StartLandedEffects(float _elapsed)
    {
        landedTime = _elapsed;
        bobPhase = VisualRange(0f, 2f * Mathf.PI);
        bobSpeed = VisualRange(1.9f, 2.6f);
        tiltPhase = VisualRange(0f, 2f * Mathf.PI);
        tiltSpeed = VisualRange(1.2f, 1.8f);
    }

    public void StopLandedEffects()
    {
        if (landedTime < 0f) return;

        landedTime = -1f;
        card.SetLandedIdlePose(0f, 0f);
        card.SetLandedShine(-1f);
    }

    private void UpdateLandedEffects(float _dt)
    {
        if (landedTime < 0f) return;

        landedTime += _dt;
        float idleTime = Mathf.Max(0f, landedTime - LandSeconds);
        float ramp = Mathf.SmoothStep(0f, 1f, idleTime / IdleFloatRampSeconds);
        float bob = 1f + 0.76f * Mathf.Sin(bobSpeed * idleTime + bobPhase)
            + 0.24f * Mathf.Sin(0.71f * bobSpeed * idleTime - bobPhase);
        float angle = 2.04f * Mathf.Sin(tiltSpeed * idleTime + tiltPhase)
            + 0.80f * Mathf.Sin(0.65f * tiltSpeed * idleTime - tiltPhase);
        card.SetLandedIdlePose(bob * ramp, angle * ramp);

        float sinceFirstShine = landedTime - ShineDelaySeconds;
        float shineTime = sinceFirstShine < 0f ? -1f : Mathf.Repeat(sinceFirstShine, ShineIntervalSeconds);
        card.SetLandedShine(0f <= shineTime && shineTime < ShineDurationSeconds ? shineTime / ShineDurationSeconds : -1f);
    }

    private void StartLandingDust()
    {
        EnsureLandingDust();
        if (null == landingDust) return;

        for (int i = 0; i < landingDust.Length; i++)
        {
            float angle = (i + VisualRange(-0.35f, 0.35f)) * (2f * Mathf.PI / DustCount);
            float distance = VisualRange(36f, 60f);
            float lifetime = VisualRange(0.43f, MaxDustLifetime);
            dustMotion[i] = new DustMotion
            {
                endOffset = distance * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)),
                delay = VisualRange(0f, MaxDustDelay),
                travelSeconds = lifetime * VisualRange(0.46f, 0.71f),
                lifetime = lifetime,
                startFrame = VisualRandom.Next(Mathf.Min(DustStartFrameCount, landingDustFrames.Length)),
            };
        }
    }

    private static float VisualRange(float _min, float _max)
    {
        return Mathf.Lerp(_min, _max, (float)VisualRandom.NextDouble());
    }

    private void EnsureLandingDust()
    {
        if (null == landingDustFrames || 0 == landingDustFrames.Length || null != landingDust) return;

        landingDust = new Image[DustCount];
        GameObject layer = new GameObject("LandingDust", typeof(RectTransform));
        layer.layer = gameObject.layer;
        RectTransform root = (RectTransform)layer.transform;
        root.SetParent(transform, false);
        root.SetAsFirstSibling();
        root.anchorMin = root.anchorMax = Vector2.zero;
        RectTransform face = card.VisualRect;
        root.anchoredPosition = face.rect.size * 0.5f;
        root.anchoredPosition = new Vector2(root.anchoredPosition.x, Mathf.Floor(root.anchoredPosition.y));
        root.sizeDelta = Vector2.zero;
        for (int i = 0; i < DustCount; i++)
        {
            GameObject particle = new GameObject("Dust", typeof(RectTransform), typeof(Image));
            particle.layer = gameObject.layer;
            particle.transform.SetParent(root, false);
            Image image = particle.GetComponent<Image>();
            image.sprite = landingDustFrames[0];
            image.rectTransform.sizeDelta = image.sprite.rect.size;
            image.color = Color.white;
            image.raycastTarget = false;
            image.enabled = false;
            landingDust[i] = image;
        }
    }

    private void UpdateLandingDust(float _dt)
    {
        if (null == landingDust || dustTime >= DustSeconds) return;

        dustTime = Mathf.Min(dustTime + _dt, DustSeconds);
        DrawLandingDust(dustTime);
    }

    private void DrawLandingDust(float _time)
    {
        if (null == landingDust) return;

        for (int i = 0; i < landingDust.Length; i++)
        {
            DustMotion motion = dustMotion[i];
            float age = _time - motion.delay;
            Image image = landingDust[i];
            image.enabled = 0f <= age && age < motion.lifetime;
            if (false == image.enabled) continue;

            float remaining = 1f - Mathf.Clamp01(age / motion.travelSeconds);
            Vector2 offset = motion.endOffset * (1f - remaining * remaining * remaining);
            image.rectTransform.anchoredPosition = new Vector2(Mathf.Round(offset.x), Mathf.Round(offset.y));

            float lifetime = age / motion.lifetime;
            int frame = 0;
            while (frame < DustFrameStarts.Length && DustFrameStarts[frame] <= lifetime) frame++;
            float progress = frame / (float)DustFrameStarts.Length;
            int lod = Mathf.FloorToInt(Mathf.Lerp(motion.startFrame, landingDustFrames.Length - 1, progress) + 0.5f);
            Sprite sprite = landingDustFrames[lod];
            if (sprite == image.sprite) continue;

            image.sprite = sprite;
            image.rectTransform.sizeDelta = sprite.rect.size;
        }
    }

    private void UpdateFade()
    {
        animTime += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(animTime / animDuration);
        canvasGroup.alpha = 1f - t;
        if (1f <= t) anim = EAnim.Idle;
    }

    private void UpdateMove()
    {
        animTime += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(animTime / animDuration);
        float eased = 1f - (1f - t) * (1f - t);
        Vector2 position = Vector2.LerpUnclamped(moveFrom, moveTo, eased);
        SetPosition(new Vector2(Mathf.Round(position.x), Mathf.Round(position.y)));
        if (1f <= t) anim = EAnim.Idle;
    }

    private void UpdateShake()
    {
        animTime += Time.unscaledDeltaTime;
        int step = (int)(animTime / ShakeStepSeconds);

        if (step >= ShakePattern.Length)
        {
            card.SetShakeOffset(0);
            anim = EAnim.Idle;
            return;
        }

        card.SetShakeOffset(ShakePattern[step]);
    }

    private void Awake()
    {
        if (null != button) button.onClick.AddListener(OnButtonClicked);
        if (null != rerollButton)
        {
            rerollButton.onClick.AddListener(OnRerollButtonClicked);
            rerollIconBaseY = rerollIconRect.anchoredPosition.y;
        }

        relay.PressedEvent += OnPressedChanged;
        relay.SubmittedEvent += OnSubmitted;
    }

    private void Update()
    {
        UpdateLandingDust(Time.unscaledDeltaTime);
        UpdateLandedEffects(Time.unscaledDeltaTime);
        switch (anim)
        {
            case EAnim.Intro: UpdateIntro(Time.unscaledDeltaTime); break;
            case EAnim.Fade: UpdateFade(); break;
            case EAnim.Move: UpdateMove(); break;
            case EAnim.Shake: UpdateShake(); break;
        }

        if (null != rerollButton)
        {
            UpdateRerollFocus();
            UpdateRerollJelly();
        }
    }

    private void OnDestroy()
    {
        ClickedEvent = null;
        RevealedEvent = null;
        LandedEvent = null;
        RerollClickedEvent = null;
        if (null != button) button.onClick.RemoveListener(OnButtonClicked);
        if (null != rerollButton) rerollButton.onClick.RemoveListener(OnRerollButtonClicked);
        if (null != relay)
        {
            relay.PressedEvent -= OnPressedChanged;
            relay.SubmittedEvent -= OnSubmitted;
        }
    }
}
