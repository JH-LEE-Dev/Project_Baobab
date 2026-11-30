using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 카드 선택 화면의 카드 한 칸. 카드 그림(UI_RoguelikeCard) + 마우스·패드 판정(HitBox)을 묶는다(v2.4 - 가격 태그 없음).
///
/// 연출은 이 칸이 스스로 돌린다(등장 뒤집힘 · 흐려짐 · 중앙으로 이동 · 거절 흔들림). 전부 unscaled 시간이라
/// 보관함·ESC 메뉴가 timeScale을 0으로 만들어도 멈추지 않는다. 트윈 라이브러리를 쓰지 않아 호출당 힙 할당이 없다.
/// 한 번에 연출 하나만 돈다(새 연출이 시작되면 이전 연출은 그 자리에서 끝난 것으로 본다).
///
/// [뒤집힘] 폭을 짝수 정수 픽셀 단계로 줄였다 늘린다(3D 회전 금지 - 기획서 10장 픽셀 UI 규칙). 한 장 0.5초:
///   접힘(앞 40%)  폭이 점점 빨라지며 가장 얇은 폭(EdgeWidth)까지 줄고, 그동안 카드가 HopHeight만큼 뜬다.
///   옆면(7%)      가장 얇은 폭으로 두 프레임쯤 머문다(60fps에서 프레임이 이 순간을 건너뛰지 않게). 이때 뒷면 → 앞면으로 바뀌고(앞면이 드러남 = IsRevealed),
///                 카드 두께(옆면)가 앞면 테두리 색으로 보이고 프레임이 약하게 번쩍이며, 희귀 카드는 대각 광택 띠가 지나가며 레어로 바뀐다.
///   펼침(53%)     폭이 목표를 살짝 지나쳤다(최대 +4px) 돌아오고, 카드가 내려와 착지한다.
///   착지          0.08초 동안 1px 눌렸다 돌아오고 먼지·지면 링·금빛 반짝이 퍼진다(PlayLandingDust). 뒤집힘이 끝나면 LandedEvent.
/// 뒷면에서는 구매 요청을 보내지 않는다(IsRevealed).
///
/// [칸별 리롤 버튼] 카드 바로 아래 가운데 20x20 아이콘 버튼(슬롯 루트의 자식 - 호버로 올라가는 카드 그림과 따로 움직인다). 칸별 모드(기획서 4-1)에서만 화면이 켠다.
///   누르면 RerollClickedEvent. 사용 여부는 SetRerollAvailable(회색 + 클릭 막음), 포커스 표시는 SetRerollFocused(배경 밝아짐 + 아이콘 1px 뜸).
///   버튼도 카드처럼 말랑하다: 포커스가 오면 길쭉하게 솟았다 출렁이고, 누르면 본편 툴팁 클릭처럼 납작하게 찌그러졌다 튄다(배율만, 멈추면 정확히 1).
///   슬롯 canvasGroup은 구매 연출의 흐려짐에만 쓰고(카드 어둡게 하기는 카드 그림 안의 별도 처리) 버튼은 구매 연출이 시작되면 숨긴다.
///
/// [희귀 등장 연출] 희귀 카드(에메랄드 · 프리즘 · 루비)는 PlayIntro(_delay, true)로 시작하면 rareFx(UI_RoguelikeRareRevealFx)가 함께 돈다.
///   두근 0.45초(뒷면이 박자마다 1px 떨림) → 뒤집힘(뜀 10px) → 공개 순간 흰 실루엣(flash · 와이프 없음) → 팡 · 타다다닥 · 유지(후광 · 빛살 · 입자는 rareFx가 슬롯 밖 층에 그린다).
///   슬롯은 매 프레임 자기 위치 · 알파 · 카드 모양을 rareFx에 넘기고, rareFx가 정한 실루엣 색을 카드에 덮는다. rareFx가 비어 있으면 일반 카드와 똑같이 동작한다.
///   두근 시작 ~ 유지 시작 사이에는 RareSpotlightEvent(true)로 화면이 다른 카드를 어둡게 한다.
///
/// [빛기둥 소환] PlaySummonIntro(_summonDelay, _flipDelay, _bRare)는 _summonDelay까지 카드 그림을 숨기고(UI_RoguelikeCard.SetSummonHidden), 그 순간 뒷면이 흰 실루엣으로 나타나
///   약 0.3초에 걸쳐 원래 뒷면으로 돌아오고, 0.05초 뒤 1px 눌림 착지한다(먼지 없음). 빛기둥 자체는 화면(UI_RoguelikeSummonPillarFx)이 그린다. 이후 _flipDelay에 기존 뒤집힘이 이어진다.
///   숨김은 슬롯 canvasGroup(구매 흐려짐 전용)이 아니라 카드 그림 쪽에서 처리한다.
/// </summary>
public class UI_RoguelikeCardSlot : MonoBehaviour
{
    private enum EAnim
    {
        Idle,
        Intro,
        Fade,
        Move,
        Shake,
        Landing,
    }

    public const float IntroFlipSeconds = 0.5f;
    private const float FoldRatio = 0.4f;
    private const float EdgeHoldRatio = 0.07f;
    private const int EdgeWidth = 4;
    private const int HopHeight = 5;
    private const int RareHopHeight = 10;
    private const float RareBeatSeconds = 0.1f;   // 박자마다 3/30초 동안 떨림
    private static readonly int[] RareBeatShake = { 1, -1, 1 };
    private const int LandingDipPixels = 1;
    private const float LandingSeconds = 0.08f;
    private const float RevealFlashAlpha = 0.35f;
    private const float ShakeStepSeconds = 0.03f;
    private static readonly int[] ShakePattern = { -2, 2, -2, 2, -1, 1, 0 };
    // 빛기둥 소환: 흰 실루엣은 1.3에서 초당 4씩 줄어(약 0.3초) 사라지고, 기둥 + 0.05초에 1px 눌려 0.08초 머문다.
    private const float SummonWhiteStart = 1.3f;
    private const float SummonWhiteDecay = 4f;
    private const float SummonPressDelay = 0.05f;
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

    /// <summary>앞면이 된 카드를 눌렀다(구매 요청).</summary>
    public event Action<UI_RoguelikeCardSlot> ClickedEvent;
    /// <summary>뒤집히다 앞면이 드러났다.</summary>
    public event Action<UI_RoguelikeCardSlot> RevealedEvent;
    /// <summary>뒤집힘이 끝났다(커서 박스는 이때 나타난다). 뒤집힘이 다른 연출에 끊겨도 마무리되며 한 번 온다.</summary>
    public event Action<UI_RoguelikeCardSlot> LandedEvent;
    /// <summary>희귀 카드의 두근이 시작됐다(true) / 유지가 시작되었거나 연출이 중단됐다(false). 화면이 다른 카드를 어둡게 하는 구간이다.</summary>
    public event Action<UI_RoguelikeCardSlot, bool> RareSpotlightEvent;
    /// <summary>칸별 리롤 버튼을 눌렀다(칸별 모드).</summary>
    public event Action<UI_RoguelikeCardSlot> RerollClickedEvent;

    //외부 의존성 (프리팹에서 연결)
    [SerializeField] private UI_RoguelikeCard card;
    [SerializeField] private UI_RoguelikeSelectRelay relay;
    [SerializeField] private Button button;
    [SerializeField] private CanvasGroup canvasGroup;
    [Tooltip("희귀 등장 연출(뒤 층 RareFxBack_n에 붙은 컴포넌트). 비어 있으면 희귀 카드도 일반 카드처럼 뒤집힌다.")]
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
    private bool bRareIntro;
    private bool bRareFxActive;
    private bool bRareSpotlight;
    private int rareShake;
    private Color32 lastSilhouette;
    // 빛기둥 소환 상태. summonStartTime = 기둥이 치는 시각(animTime 기준, 지연 때문에 보통 음수).
    private bool bSummoning;
    private bool bSummonShown;
    private bool bSummonSilhouette;
    private bool bSummonPressed;
    private float summonStartTime;
    private bool bRerollAvailable = true;
    private float rerollFade = 1f;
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

        gameObject.SetActive(true);
        StopRareFx();
        EndSummon();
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
        anim = EAnim.Idle;
        StopRareFx();
        EndSummon();
        SetRerollVisible(false);
        gameObject.SetActive(false);
    }

    /// <summary>칸별 리롤 버튼을 보이거나 숨긴다. 숨기면 포커스 표시도 처음 상태로 돌린다.</summary>
    public void SetRerollVisible(bool _bVisible)
    {
        if (null == rerollButton) return;

        if (false == _bVisible) ResetRerollFocus();
        rerollButton.gameObject.SetActive(_bVisible);
    }

    /// <summary>칸별 리롤 버튼 사용 가능 여부. 못 쓰면 회색(알파 DisabledButtonAlpha)이 되고 Button이 클릭을 막는다.</summary>
    public void SetRerollAvailable(bool _bAvailable)
    {
        if (null == rerollButton) return;

        bRerollAvailable = _bAvailable;
        rerollButton.interactable = _bAvailable;
        ApplyRerollAlpha();
    }

    /// <summary>칸별 리롤 버튼 나타남 정도(0 ~ 1). 빛기둥 소환이 끝난 뒤 버튼이 0.15초에 나타날 때 쓴다. 사용 불가 회색(알파)에 곱해진다.</summary>
    public void SetRerollFade(float _fade)
    {
        rerollFade = _fade;
        ApplyRerollAlpha();
    }

    private void ApplyRerollAlpha()
    {
        if (null == rerollGroup) return;

        rerollGroup.alpha = (true == bRerollAvailable ? 1f : DisabledButtonAlpha) * rerollFade;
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
        card.SetHovered(_bFocused);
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

    /// <summary>뒷면으로 있다가 _delay초 뒤 뒤집히며 앞면이 된다.</summary>
    public void PlayIntro(float _delay)
    {
        PlayIntro(_delay, false);
    }

    /// <summary>
    /// _bRare가 true이고 rareFx가 연결된 희귀 카드면 _delay초 뒤 두근(0.45초) → 뒤집힘(뜀 10px) → 팡 · 타다다닥 · 유지 연출로 앞면이 된다.
    /// 아니면 일반 카드와 똑같이 뒤집힌다.
    /// </summary>
    public void PlayIntro(float _delay, bool _bRare)
    {
        StopRareFx();

        anim = EAnim.Intro;
        animTime = -_delay;
        bRevealed = false;
        canvasGroup.alpha = 1f;
        card.SetFaceDown(true);
        card.SetFlipWidth(card.FrameWidth);

        bRareIntro = true == _bRare && null != rareFx && 0 <= card.GradeIndex;
        if (true == bRareIntro)
        {
            rareFx.Play(card.GradeIndex, _delay);
            bRareFxActive = true;
        }
    }

    /// <summary>
    /// 빛기둥 소환 등장. _summonDelay초까지 카드 그림을 숨기고, 그 순간(기둥이 치는 순간) 뒷면이 흰 실루엣으로 나타났다가 약 0.3초에 걸쳐 원래 뒷면으로 돌아오고
    /// 0.05초 뒤 1px 눌림 착지한다. 이어서 _flipDelay초에 PlayIntro(_flipDelay, _bRare)와 같은 뒤집힘이 시작된다(_flipDelay는 _summonDelay보다 충분히 커야 한다).
    /// 기둥 · 번쩍 · 흔들림은 화면(UI_RoguelikeSummonPillarFx 등)이 같은 시각 기준으로 따로 그린다.
    /// </summary>
    public void PlaySummonIntro(float _summonDelay, float _flipDelay, bool _bRare)
    {
        PlayIntro(_flipDelay, _bRare);

        bSummoning = true;
        bSummonShown = false;
        bSummonPressed = false;
        summonStartTime = _summonDelay - _flipDelay;
        card.SetSummonHidden(true);
    }

    /// <summary>
    /// 빛기둥 소환 연출을 끝내고 카드 그림을 되돌린다(흰 실루엣 · 눌림 해제). 뒤집힘 일정은 그대로 이어진다.
    /// 화면이 소환 연출을 중단할 때(보유 카드 창 · 강제 종료) 숨은 카드가 남지 않게 부른다. 소환 중이 아니면 아무 일도 하지 않는다.
    /// </summary>
    public void EndSummon()
    {
        if (false == bSummoning) return;

        bSummoning = false;
        card.SetSummonHidden(false);
        if (true == bSummonSilhouette)
        {
            bSummonSilhouette = false;
            card.SetSilhouette(default, null);
        }

        if (true == bSummonPressed)
        {
            bSummonPressed = false;
            card.SetFlipLift(0);
        }
    }

    /// <summary>소환 연출 진행: 기둥이 치는 순간 카드가 나타나 흰 실루엣이 걷히고, 0.05초 뒤 1px 눌렸다 돌아온다.</summary>
    private void UpdateSummon()
    {
        float time = animTime - summonStartTime;
        if (0f > time) return;

        if (false == bSummonShown)
        {
            bSummonShown = true;
            card.SetSummonHidden(false);
        }

        float whiteAlpha = Mathf.Clamp01(SummonWhiteStart - time * SummonWhiteDecay);
        if (0f < whiteAlpha)
        {
            bSummonSilhouette = true;
            card.SetSilhouette(new Color(1f, 1f, 1f, whiteAlpha), null != rareFx ? rareFx.SilhouetteMaterial : null);
        }
        else if (true == bSummonSilhouette)
        {
            bSummonSilhouette = false;
            card.SetSilhouette(default, null);
        }

        if (false == bSummonPressed && SummonPressDelay <= time && time < SummonPressDelay + LandingSeconds)
        {
            bSummonPressed = true;
            card.SetFlipLift(-LandingDipPixels);
            // [효과음 지점] 카드 착지(소환)
        }
        else if (true == bSummonPressed && SummonPressDelay + LandingSeconds <= time)
        {
            bSummonPressed = false;
            card.SetFlipLift(0);
        }

        if (SummonPressDelay + LandingSeconds <= time && false == bSummonSilhouette && false == bSummonPressed) bSummoning = false;
    }

    /// <summary>뒤집히는 중이면 그 자리에서 앞면·정상 폭으로 마무리한다(다른 연출이 끼어들 때 폭이 줄어든 채 남지 않게).</summary>
    private void CompleteIntro()
    {
        if (EAnim.Intro != anim) return;

        EndSummon();
        anim = EAnim.Idle;
        card.SetFaceDown(false);
        card.SetFlipWidth(card.FrameWidth);
        card.SetFlipLift(0);

        if (false == bRevealed)
        {
            bRevealed = true;
            RevealedEvent?.Invoke(this);
        }

        LandedEvent?.Invoke(this);
    }

    /// <summary>다른 연출(흐려짐·이동·흔들림)이 끼어든다. 뒤집히는 중이면 앞면으로 마무리하고, 착지 중이면 눌림을 푼다.</summary>
    private void InterruptFlip()
    {
        EndSummon();

        // 희귀 연출이 아직 공개 순간에 닿지 않았다면(지연 · 두근 중) 중단한다. 공개 뒤라면 후광 · 빛살은 그대로 따라간다.
        if (EAnim.Intro == anim && true == bRareIntro && false == bRevealed) StopRareFx();

        CompleteIntro();
        card.SetFlipLift(0);
    }

    /// <summary>_duration초 동안 흐려지며 사라진다(고르지 않은 카드).</summary>
    public void PlayFade(float _duration)
    {
        InterruptFlip();
        SetRerollVisible(false);
        anim = EAnim.Fade;
        animTime = 0f;
        animDuration = Mathf.Max(0.01f, _duration);
    }

    /// <summary>_to(정수 픽셀)로 _duration초 동안 이동한다(고른 카드가 화면 중앙으로).</summary>
    public void PlayMove(Vector2 _to, float _duration)
    {
        InterruptFlip();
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
        InterruptFlip();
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

    private void UpdateIntro()
    {
        animTime += Time.unscaledDeltaTime;
        if (true == bSummoning) UpdateSummon();
        EvaluateIntro(animTime);
    }

    /// <summary>뒤집힘의 _time초 시점 모습을 그린다(시간에서 바로 계산하므로 프레임이 튀어도 곡선이 어긋나지 않는다).</summary>
    private void EvaluateIntro(float _time)
    {
        if (_time < 0f) return;

        float flipTime = _time;
        int hopHeight = HopHeight;
        if (true == bRareIntro)
        {
            // 희귀 카드: 두근 0.45초 뒤에 뒤집힘이 시작되고 뜀이 두 배다.
            flipTime = _time - UI_RoguelikeRareRevealFx.TeaseSeconds;
            hopHeight = RareHopHeight;
            if (flipTime < 0f)
            {
                EvaluateRareTease(_time);
                return;
            }

            ApplyRareShake(0);
        }

        float t = flipTime / IntroFlipSeconds;
        int frameWidth = card.FrameWidth;

        if (1f <= t)
        {
            // 프레임이 크게 튀어 중간을 건너뛰어도 앞면은 반드시 드러내고 착지한다.
            CompleteIntro();
            StartLanding();
            return;
        }

        if (t < FoldRatio)
        {
            // 접힘: 점점 빨라지며(ease-in) 가장 얇은 폭까지, 뜀은 빠르게 올라갔다 정점에서 느려진다(ease-out).
            float u = t / FoldRatio;
            card.SetFlipWidth(ToEvenWidth(Mathf.Lerp(frameWidth, EdgeWidth, u * u)));
            card.SetFlipLift(Mathf.RoundToInt(hopHeight * (1f - (1f - u) * (1f - u))));
            return;
        }

        if (false == bRevealed) RevealAtEdge();

        if (t < FoldRatio + EdgeHoldRatio)
        {
            // 옆면: 가장 얇은 폭·가장 높은 곳에서 잠깐 멈춘다.
            card.SetFlipWidth(EdgeWidth);
            card.SetFlipLift(hopHeight);
            return;
        }

        // 펼침: 목표를 살짝 지나쳤다 돌아오고(ease-out-back), 카드는 점점 빨라지며 내려온다(ease-in).
        float v = (t - FoldRatio - EdgeHoldRatio) / (1f - FoldRatio - EdgeHoldRatio);
        card.SetFlipWidth(Mathf.Min(frameWidth + 4, ToEvenWidth(Mathf.LerpUnclamped(EdgeWidth, frameWidth, EaseOutBack(v)))));
        card.SetFlipLift(Mathf.RoundToInt(hopHeight * (1f - v * v)));
    }

    /// <summary>희귀 두근: 박자(0 · 0.2 · 0.34초)마다 3/30초 동안 x 오프셋이 +1, -1, +1px로 떨린다.</summary>
    private void EvaluateRareTease(float _time)
    {
        int shake = 0;
        for (int i = 0; i < UI_RoguelikeRareRevealFx.BeatTimes.Length; i++)
        {
            float d = _time - UI_RoguelikeRareRevealFx.BeatTimes[i];
            if (0f <= d && d < RareBeatSeconds) shake = RareBeatShake[Mathf.Min(RareBeatShake.Length - 1, (int)(d * 30f))];
        }

        // 희귀 두근 박자 효과음은 UI_RoguelikeRareRevealFx.PlaySoundCues가 낸다(같은 박자표, 한 곳에서만).
        ApplyRareShake(shake);
    }

    private void ApplyRareShake(int _shake)
    {
        if (_shake == rareShake) return;

        rareShake = _shake;
        card.SetShakeOffset(_shake);
    }

    /// <summary>가장 얇은 순간: 앞면으로 바뀌고 프레임이 약하게 번쩍인다.</summary>
    private void RevealAtEdge()
    {
        bRevealed = true;
        card.SetFaceDown(false);
        if (true == bRareIntro)
        {
            // 희귀 카드: 반짝 대신 rareFx의 흰 실루엣이 덮고, 프레임은 와이프 없이 곧바로 레어가 된다.
            card.PlayGradeReveal(true);
        }
        else
        {
            card.PlayFlash(RevealFlashAlpha);
            card.PlayGradeReveal();
        }

        RevealedEvent?.Invoke(this);
        // 희귀 팡(공개 순간)은 기존 AbilityAppear를 그대로 쓴다. 두근 박자 · 타다다닥 틱 · 만남 차임은 UI_RoguelikeRareRevealFx.PlaySoundCues가 낸다.
        Sound.PlayUI(SoundID.AbilityAppear);
    }

    /// <summary>희귀 연출을 즉시 멈추고 층을 숨긴다. 카드 위 실루엣도 걷고, 두근 구간이었다면 스포트라이트 해제를 알린다.</summary>
    private void StopRareFx()
    {
        bRareFxActive = false;
        rareShake = 0;
        card.SetJellyLocked(false);
        if (null == rareFx) return;

        rareFx.Stop();
        lastSilhouette = default;
        card.SetSilhouette(default, null);

        if (true == bRareSpotlight)
        {
            bRareSpotlight = false;
            RareSpotlightEvent?.Invoke(this, false);
        }
    }

    /// <summary>매 프레임: 슬롯 위치 · 알파 · 카드 모양을 rareFx에 넘기고, rareFx가 정한 실루엣을 카드에 덮는다.</summary>
    private void UpdateRareFx()
    {
        rareFx.Tick(Time.unscaledDeltaTime, GetPosition(), canvasGroup.alpha, card.FlipWidthPixels, card.FlipLiftPixels, card.VisualOffset, bRevealed);
        // 카드 사각형 모양의 빛(테두리 빛 · 충격파 · 테두리를 도는 빛)이 도는 동안(유지 단계 전까지)은 카드 출렁임을 끈다 - 빛이 카드 테두리에서 어긋나지 않게.
        card.SetJellyLocked(rareFx.IsSpotlight);

        Color32 silhouette = rareFx.SilhouetteColor;
        if (silhouette.r != lastSilhouette.r || silhouette.g != lastSilhouette.g || silhouette.b != lastSilhouette.b || silhouette.a != lastSilhouette.a)
        {
            lastSilhouette = silhouette;
            card.SetSilhouette(silhouette, rareFx.SilhouetteMaterial);
        }

        bool bSpotlight = rareFx.IsSpotlight;
        if (bSpotlight != bRareSpotlight)
        {
            bRareSpotlight = bSpotlight;
            RareSpotlightEvent?.Invoke(this, bSpotlight);
        }
    }

    private void StartLanding()
    {
        anim = EAnim.Landing;
        animTime = 0f;
        card.SetFlipLift(-LandingDipPixels);
        card.PlayLandingDust();
        // [효과음 지점] 카드 착지
    }

    private void UpdateLanding()
    {
        animTime += Time.unscaledDeltaTime;
        EvaluateLanding(animTime);
    }

    /// <summary>착지 _time초 시점: 눌림은 LandingSeconds 동안 유지되고 풀린다.</summary>
    private void EvaluateLanding(float _time)
    {
        if (_time < LandingSeconds) return;

        card.SetFlipLift(0);
        anim = EAnim.Idle;
    }

    private static float EaseOutBack(float _t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float x = _t - 1f;
        return 1f + c3 * x * x * x + c1 * x * x;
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

    /// <summary>폭을 짝수 정수 픽셀로 맞춘다. 가운데 기준 폭이 홀수면 가장자리가 반 픽셀에 걸려 흐려진다.</summary>
    private static int ToEvenWidth(float _width)
    {
        return Mathf.Max(EdgeWidth, Mathf.RoundToInt(_width * 0.5f) * 2);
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
        switch (anim)
        {
            case EAnim.Intro: UpdateIntro(); break;
            case EAnim.Fade: UpdateFade(); break;
            case EAnim.Move: UpdateMove(); break;
            case EAnim.Shake: UpdateShake(); break;
            case EAnim.Landing: UpdateLanding(); break;
        }

        if (true == bRareFxActive) UpdateRareFx();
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
        RareSpotlightEvent = null;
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
