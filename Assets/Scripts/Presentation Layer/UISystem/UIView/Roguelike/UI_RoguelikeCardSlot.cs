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

    private struct ParticleMotion
    {
        public Vector2 startOffset;
        public Vector2 endOffset;
        public float delay;
        public float travelSeconds;
        public float lifetime;
        public int startFrame;
        public float startAlpha;
        public float fadeStart;
        public float fadePower;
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
    private static readonly System.Random VisualRandom = new System.Random();
    private static readonly float[] DustFrameStarts = { 0.29f, 0.52f, 0.83f, 0.93f };
    private const float ShakeStepSeconds = 0.03f;
    private static readonly int[] ShakePattern = { -2, 2, -2, 2, -1, 1, 0 };
    public const float RerollOnLift = 3f;
    public const float RerollHoverLift = 2f;
    private const float RerollOffLift = 1f;
    private const float RerollConsumeSeconds = 0.06f;
    private const float RerollLiftSeconds = 0.14f;
    private const float RerollHoverSeconds = 0.32f;
    private const float RerollHoverStretch = 0.09f;
    private const float RerollExitStretch = -0.045f;
    private const int RerollDustCount = 3;
    private const float RerollDustSeconds = 0.32f;
    private const int LandingSmokeCount = 8;
    private const float LandingSmokeSeconds = 0.88f;
    private static readonly Vector2 RerollDustPixelOffset = new Vector2(0f, 0.5f);

    public event Action<UI_RoguelikeCardSlot> ClickedEvent;
    public event Action<UI_RoguelikeCardSlot> RevealedEvent;
    public event Action<UI_RoguelikeCardSlot> LandedEvent;
    public event Action<UI_RoguelikeCardSlot> RerollClickedEvent;

    //외부 의존성 (프리팹에서 연결)
    [SerializeField] private UI_RoguelikeCard card;
    [SerializeField] private Sprite cardShadowSprite;
    [SerializeField] private Sprite[] landingDustFrames;
    [SerializeField] private Sprite[] landingSmokeFrames;
    [SerializeField] private UI_RoguelikeSelectRelay relay;
    [SerializeField] private Button button;
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private UI_RoguelikeRareRevealFx rareFx;
    [Header("칸별 리롤 버튼")]
    [SerializeField] private Button rerollButton;
    [SerializeField] private CanvasGroup rerollGroup;
    [SerializeField] private UI_RoguelikeSelectRelay rerollRelay;
    [SerializeField] private Image rerollFace;
    [SerializeField] private Sprite rerollOnSprite;
    [SerializeField] private Sprite rerollOffSprite;
    [SerializeField] private Sprite rerollOutlineSprite;

    //상태 변수
    private RoguelikeCardViewData data;
    private int offerIndex;
    private EAnim anim;
    private float animTime;
    private float animDuration;
    private Vector2 moveFrom;
    private Vector2 moveTo;
    private bool bRevealed;
    private bool bLanded;
    private bool bFocused;
    private float landedTime = -1f;
    private float bobPhase;
    private float bobSpeed;
    private float tiltPhase;
    private float tiltSpeed;
    private bool bRerollAvailable = true;
    private bool bRerollVisible;
    private Image rerollOutline;
    private Image rerollOnFade;
    private float rerollConsumeTime = RerollConsumeSeconds;
    private bool bRerollFocused;
    private float rerollHoverTime = RerollHoverSeconds;
    private float rerollStartLift;
    private float rerollStartStretch;
    private Image[] landingSmoke;
    private readonly ParticleMotion[] landingSmokeMotion = new ParticleMotion[LandingSmokeCount];
    private float landingSmokeTime = LandingSmokeSeconds;
    private Image[] rerollDust;
    private readonly ParticleMotion[] rerollDustMotion = new ParticleMotion[RerollDustCount];
    private float rerollDustTime = RerollDustSeconds;

    public int OfferIndex => offerIndex;
    public RoguelikeCardViewData Data => data;
    public bool IsRevealed => bRevealed;
    public bool IsIntroPlaying => EAnim.Intro == anim;
    public UI_RoguelikeSelectRelay Relay => relay;
    public Button SelectButton => button;
    public UI_RoguelikeCard Card => card;
    public Button RerollButton => rerollButton;
    public bool IsRerollAvailable => bRerollAvailable;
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

    public void SetRerollVisible(bool _bVisible)
    {
        if (null == rerollButton) return;

        bRerollVisible = _bVisible;
        if (false == _bVisible)
        {
            ResetRerollMotion();
            if (null != rerollDust) DrawDust(rerollDust, rerollDustMotion, RerollDustSeconds, RerollDustPixelOffset);
            rerollDustTime = RerollDustSeconds;
        }
        rerollButton.gameObject.SetActive(_bVisible && false == IsIntroPlaying);
    }

    public void SetRerollAvailable(bool _bAvailable, bool _bAnimateConsumption = false)
    {
        if (null == rerollButton) return;

        bool bPlayConsumption = _bAnimateConsumption && bRerollAvailable && false == _bAvailable;
        bRerollAvailable = _bAvailable;
        rerollButton.interactable = _bAvailable;
        rerollGroup.blocksRaycasts = _bAvailable;
        rerollFace.sprite = _bAvailable ? rerollOnSprite : rerollOffSprite;
        if (bPlayConsumption) StartRerollConsumption();
        else ResetRerollMotion();
    }

    public void SetRerollFocused(bool _bFocused)
    {
        bool bFocusedNow = _bFocused && bRerollAvailable;
        if (null == rerollOutline || bFocusedNow == bRerollFocused) return;

        RectTransform face = rerollFace.rectTransform;
        bRerollFocused = bFocusedNow;
        rerollOutline.enabled = bFocusedNow;
        rerollStartLift = face.anchoredPosition.y;
        rerollStartStretch = face.localScale.y - 1f;
        rerollHoverTime = 0f;
    }

    private void ResetRerollMotion()
    {
        StopRerollHover();
        rerollConsumeTime = RerollConsumeSeconds;
        if (null != rerollOnFade) rerollOnFade.enabled = false;
        ApplyRerollPose(bRerollAvailable ? RerollOnLift : RerollOffLift, 0f);
    }

    private void StopRerollHover()
    {
        bRerollFocused = false;
        rerollHoverTime = RerollHoverSeconds;
        if (null != rerollOutline) rerollOutline.enabled = false;
    }

    private void UpdateRerollHover(float _dt)
    {
        if (RerollHoverSeconds <= rerollHoverTime) return;

        rerollHoverTime = Mathf.Min(rerollHoverTime + _dt, RerollHoverSeconds);
        float liftRemaining = 1f - Mathf.Clamp01(rerollHoverTime / RerollLiftSeconds);
        float targetLift = RerollOnLift + (bRerollFocused ? RerollHoverLift : 0f);
        float lift = Mathf.Lerp(targetLift, rerollStartLift, liftRemaining * liftRemaining);

        float phase = rerollHoverTime / RerollHoverSeconds;
        float remaining = 1f - phase;
        float kick = bRerollFocused ? RerollHoverStretch : RerollExitStretch;
        float stretch = (rerollStartStretch + kick * Mathf.Sin(phase * 2f * Mathf.PI)) * remaining * remaining;
        ApplyRerollPose(Mathf.Round(lift), stretch);
    }

    private void ApplyRerollPose(float _lift, float _stretch)
    {
        RectTransform face = rerollFace.rectTransform;
        face.anchoredPosition = Vector2.up * _lift;
        face.localScale = new Vector3(1f - _stretch, 1f + _stretch, 1f);
    }

    private void StartRerollConsumption()
    {
        StopRerollHover();
        RectTransform face = rerollFace.rectTransform;
        rerollStartLift = face.anchoredPosition.y;
        rerollStartStretch = face.localScale.y - 1f;
        if (null == rerollOnFade)
        {
            GameObject overlay = new GameObject("RerollOnFade", typeof(RectTransform), typeof(Image));
            overlay.layer = gameObject.layer;
            RectTransform rect = (RectTransform)overlay.transform;
            rect.SetParent(face, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            rerollOnFade = overlay.GetComponent<Image>();
            rerollOnFade.sprite = rerollOnSprite;
            rerollOnFade.raycastTarget = false;
        }

        rerollConsumeTime = 0f;
        rerollOnFade.color = Color.white;
        rerollOnFade.enabled = true;
    }

    private void UpdateRerollConsumption(float _dt)
    {
        if (RerollConsumeSeconds <= rerollConsumeTime) return;

        rerollConsumeTime += _dt;
        if (RerollConsumeSeconds <= rerollConsumeTime)
        {
            rerollOnFade.enabled = false;
            ApplyRerollPose(RerollOffLift, 0f);
            PlayRerollDust();
            return;
        }

        float t = rerollConsumeTime / RerollConsumeSeconds;
        rerollOnFade.color = new Color(1f, 1f, 1f, Mathf.SmoothStep(1f, 0f, t));
        float lift = Mathf.Lerp(rerollStartLift, RerollOffLift, t * t * t);
        // Keep the face one pixel above contact until the Off art is fully visible.
        ApplyRerollPose(Mathf.Max(RerollOffLift + 1f, Mathf.Round(lift)), rerollStartStretch * (1f - t));
    }

    private void PlayRerollDust()
    {
        if (null == rerollButton || null == landingDustFrames || 0 == landingDustFrames.Length) return;

        rerollDust ??= CreateParticleImages((RectTransform)rerollButton.transform, RerollDustCount, landingDustFrames[0], "Dust");
        Vector2 origin = Vector2.up * Mathf.Ceil(rerollFace.rectTransform.rect.height * 0.5f + RerollOffLift);
        for (int i = 0; i < rerollDust.Length; i++)
        {
            float x = (i - 1) * 4f;
            rerollDustMotion[i] = new ParticleMotion
            {
                startOffset = origin + new Vector2(x * 0.5f, 0f),
                endOffset = new Vector2(x, VisualRange(4f, 9f)),
                delay = i * 0.018f,
                travelSeconds = VisualRange(0.12f, 0.18f),
                lifetime = VisualRange(0.19f, 0.27f),
                startFrame = Mathf.Max(0, landingDustFrames.Length - 3 + i % 2),
            };
        }
        rerollDustTime = 0f;
        DrawDust(rerollDust, rerollDustMotion, rerollDustTime, RerollDustPixelOffset);
    }

    private void OnRerollButtonClicked()
    {
        if (bRerollAvailable) RerollClickedEvent?.Invoke(this);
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

    public void PlayIntro(float _delay, bool _bKeepRerollVisible = false)
    {
        StopLandedEffects();
        ClearEntrance();
        anim = EAnim.Intro;
        animTime = -_delay;
        bRevealed = false;
        bLanded = false;
        if (null != rerollButton && false == _bKeepRerollVisible) rerollButton.gameObject.SetActive(false);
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
        landingSmokeTime = LandingSmokeSeconds;
        if (null == landingSmoke) return;

        for (int i = 0; i < landingSmoke.Length; i++) landingSmoke[i].enabled = false;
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
            float remaining = 1f - t;
            float scale = Mathf.Max(0f, 1f + remaining * remaining * (2.6f - 3.6f * remaining));
            float recoil = Mathf.Cos(1.8f * Mathf.PI * t);
            float pinch = 0.40f * recoil * remaining * remaining;
            var twistedScale = new Vector2(scale * (1f - pinch), scale * (1f + 0.45f * pinch));
            float direction = 0 == (offerIndex & 1) ? -1f : 1f;
            float twist = direction * 24f * recoil * Mathf.Pow(remaining, 1.45f);
            float white = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.10f, 0.86f, t));
            card.SetEntrancePose(twistedScale, EntranceHeightPixels, 1f, white, twist);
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
            StartLandingSmoke(contact);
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

    private void StartLandingSmoke(float _elapsed)
    {
        if (null == landingSmokeFrames || 0 == landingSmokeFrames.Length) return;

        if (null == landingSmoke)
        {
            GameObject layer = new GameObject("LandingSmoke", typeof(RectTransform));
            layer.layer = gameObject.layer;
            RectTransform root = (RectTransform)layer.transform;
            root.SetParent(transform, false);
            root.SetAsFirstSibling();
            root.anchorMin = root.anchorMax = Vector2.zero;
            RectTransform face = card.FaceRect;
            root.anchoredPosition = face.anchoredPosition + face.rect.size * 0.5f;
            root.sizeDelta = Vector2.zero;
            landingSmoke = CreateParticleImages(root, LandingSmokeCount, landingSmokeFrames[0], "Smoke");
        }

        for (int i = 0; i < landingSmoke.Length; i++)
        {
            float side = 0 == (i & 1) ? -1f : 1f;
            // Four directions per side, staggered around the card center.
            float heading = (i / 2 - 1.5f) * 31f * side + VisualRange(-11f, 11f);
            float angle = heading * Mathf.Deg2Rad;
            Vector2 direction = new Vector2(side * Mathf.Cos(angle), Mathf.Sin(angle));
            bool bSmall = VisualRange(0f, 1f) < 0.60f;
            float lifetime = VisualRange(0.32f, 0.74f);
            landingSmokeMotion[i] = new ParticleMotion
            {
                startOffset = new Vector2(side * VisualRange(15f, 24f), direction.y * VisualRange(10f, 17f)),
                endOffset = new Vector2(direction.x * VisualRange(15f, 25f), direction.y * VisualRange(13f, 24f)),
                delay = VisualRange(0f, i < 2 ? 0.018f : 0.12f),
                travelSeconds = lifetime * VisualRange(0.53f, 0.84f),
                lifetime = lifetime,
                startFrame = VisualRandom.Next(Mathf.Min(3, landingSmokeFrames.Length)),
                startAlpha = VisualRange(0.28f, 0.82f),
                fadeStart = VisualRange(0.12f, 0.52f),
                fadePower = VisualRange(0.65f, 1.8f),
            };
            Image image = landingSmoke[i];
            image.rectTransform.sizeDelta = landingSmokeFrames[0].rect.size * (bSmall ? 0.25f : 0.5f);
            image.rectTransform.localScale = new Vector3(side, 1f, 1f);
        }
        landingSmokeTime = Mathf.Min(_elapsed, LandingSmokeSeconds);
        DrawLandingSmoke();
    }

    private void UpdateLandingSmoke(float _dt)
    {
        if (LandingSmokeSeconds <= landingSmokeTime) return;
        landingSmokeTime = Mathf.Min(LandingSmokeSeconds, landingSmokeTime + _dt);
        DrawLandingSmoke();
    }

    private void DrawLandingSmoke()
    {
        for (int i = 0; i < landingSmoke.Length; i++)
        {
            ParticleMotion motion = landingSmokeMotion[i];
            float age = landingSmokeTime - motion.delay;
            Image image = landingSmoke[i];
            image.enabled = 0f <= age && age < motion.lifetime;
            if (false == image.enabled) continue;

            float remaining = 1f - Mathf.Clamp01(age / motion.travelSeconds);
            Vector2 offset = motion.startOffset + motion.endOffset * (1f - remaining * remaining * remaining);
            image.rectTransform.anchoredPosition = new Vector2(Mathf.Round(offset.x), Mathf.Round(offset.y));
            float progress = age / motion.lifetime;
            int frame = Mathf.FloorToInt(Mathf.Lerp(motion.startFrame, landingSmokeFrames.Length, progress));
            image.sprite = landingSmokeFrames[Mathf.Min(frame, landingSmokeFrames.Length - 1)];
            float fade = 1f - Mathf.InverseLerp(motion.fadeStart, 1f, progress);
            float alpha = motion.startAlpha * Mathf.Pow(fade, motion.fadePower);
            image.color = new Color(1f, 1f, 1f, alpha);
        }
    }

    private static float VisualRange(float _min, float _max)
    {
        return Mathf.Lerp(_min, _max, (float)VisualRandom.NextDouble());
    }

    private Image[] CreateParticleImages(RectTransform _parent, int _count, Sprite _initialFrame, string _name)
    {
        Image[] particles = new Image[_count];
        for (int i = 0; i < particles.Length; i++)
        {
            GameObject particle = new GameObject(_name, typeof(RectTransform), typeof(Image));
            particle.layer = gameObject.layer;
            particle.transform.SetParent(_parent, false);
            Image image = particle.GetComponent<Image>();
            image.sprite = _initialFrame;
            image.rectTransform.sizeDelta = image.sprite.rect.size;
            image.color = Color.white;
            image.raycastTarget = false;
            image.enabled = false;
            particles[i] = image;
        }
        return particles;
    }

    private void DrawDust(Image[] _particles, ParticleMotion[] _motions, float _time, Vector2 _pixelOffset = default)
    {
        for (int i = 0; i < _particles.Length; i++)
        {
            ParticleMotion motion = _motions[i];
            float age = _time - motion.delay;
            Image image = _particles[i];
            image.enabled = 0f <= age && age < motion.lifetime;
            if (false == image.enabled) continue;

            float remaining = 1f - Mathf.Clamp01(age / motion.travelSeconds);
            Vector2 offset = motion.startOffset + motion.endOffset * (1f - remaining * remaining * remaining);
            image.rectTransform.anchoredPosition = new Vector2(Mathf.Round(offset.x), Mathf.Round(offset.y)) + _pixelOffset;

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
            GameObject outlineObject = new GameObject("RerollOutline", typeof(RectTransform), typeof(Image));
            outlineObject.layer = rerollFace.gameObject.layer;
            RectTransform outlineRect = (RectTransform)outlineObject.transform;
            outlineRect.SetParent(rerollFace.rectTransform, false);
            outlineRect.anchorMin = outlineRect.anchorMax = new Vector2(0.5f, 0.5f);
            outlineRect.anchoredPosition = Vector2.zero;
            outlineRect.sizeDelta = rerollOutlineSprite.rect.size;
            rerollOutline = outlineObject.GetComponent<Image>();
            rerollOutline.sprite = rerollOutlineSprite;
            rerollOutline.raycastTarget = false;
            rerollOutline.enabled = false;
        }

        relay.PressedEvent += OnPressedChanged;
        relay.SubmittedEvent += OnSubmitted;
    }

    private void Update()
    {
        UpdateLandingSmoke(Time.unscaledDeltaTime);
        UpdateLandedEffects(Time.unscaledDeltaTime);
        switch (anim)
        {
            case EAnim.Intro: UpdateIntro(Time.unscaledDeltaTime); break;
            case EAnim.Fade: UpdateFade(); break;
            case EAnim.Move: UpdateMove(); break;
            case EAnim.Shake: UpdateShake(); break;
        }

        UpdateRerollHover(Time.unscaledDeltaTime);
        if (rerollDustTime < RerollDustSeconds)
        {
            rerollDustTime += Time.unscaledDeltaTime;
            DrawDust(rerollDust, rerollDustMotion, rerollDustTime, RerollDustPixelOffset);
        }
        UpdateRerollConsumption(Time.unscaledDeltaTime);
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
