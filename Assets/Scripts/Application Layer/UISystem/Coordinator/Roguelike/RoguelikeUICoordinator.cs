using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 로그라이크 시스템과 로그라이크 UIView 사이의 연결. GameplayUICoordinator와 같은 역할 분담을 따른다.
///   시스템 → UI: SignalHub 시그널을 받아 뷰 메서드를 부른다. 데이터는 IRoguelikeRunInfo에서 읽어 ViewData로 바꾼다.
///   UI → 시스템: 뷰의 이벤트를 받아 요청 시그널로 다시 발행한다.
///
/// 뷰가 비어 있어도(프리팹 미등록) 흐름이 멈추지 않는다. 기다려야 하는 지점(카드 연출 완료, 결과 확인)은
/// 뷰가 없으면 곧바로 완료 시그널을 보낸다.
/// </summary>
public sealed class RoguelikeUICoordinator
{
    private SignalHub signalHub;
    private IRoguelikeRunInfo runInfo;

    private UIView_RoguelikeHUD hudUI;
    private UIView_RoguelikeCardSelect cardSelectUI;
    private UIView_RoguelikeOwnedCards ownedCardsUI;
    private UIView_RoguelikeResult resultUI;
    private UIView_ESC escUI;
    // 본편 하단 팝업(코인 HUD·가방). 로그라이크에는 골드도 인벤토리도 없어 둘 다 숨긴다(기획서 v2.4 10-1).
    private UIView_Popup mainPopupUI;
    // 본편 HUD. 도끼 내구도 HUD(장비 HUD)를 숨기는 데만 쓴다(기획서 v2.2 10-1).
    private UIView_HUD mainHudUI;
    // 도전과제 달성 팝업 제목 번역용(팝업은 이미 번역된 제목을 받는다, 기획서 v3.1 8-3).
    private LocalizationManager localizationManager;
    // 카드 선택 화면이 떠 있는 동안 달성한 도전과제(카드를 고른 순간 판정되는 프리즘 · MAX · 루비). 팝업은 HUD 캔버스에 있어
    // 위에 그려지는 카드 선택 화면의 딤(0.85)에 등장 연출이 묻히므로, 화면이 닫힐 때까지 인덱스만 모아 두었다가 띄운다.
    private readonly int[] pendingChallengeToasts = new int[RoguelikeChallenges.Count];
    private int pendingChallengeToastCount;

    private readonly List<RoguelikeCardViewData> cardViewBuffer = new List<RoguelikeCardViewData>(8);
    private readonly List<RoguelikeOwnedCardViewData> ownedViewBuffer = new List<RoguelikeOwnedCardViewData>(32);

    private Action cardPresentationDoneHandler;
    private Action ownedCardsHiddenHandler;
    private Action<bool> escChallengesVisibilityHandler;
    private Action<bool> escVisibilityHandler;

    // 보유 카드 창이 건 일시정지(기획서 5-2 "전투 중에도 확인" → 여는 동안 정지). 열기 직전 timeScale을 기억했다가
    // 닫힐 때 되돌린다. ESC 메뉴는 닫을 때 timeScale을 1로 되돌리므로, 창이 열린 채 ESC 메뉴가 닫히면 Tick이 다시 건다.
    private bool bOwnedCardsPaused;
    private float timeScaleBeforeOwnedCards = 1f;

    // HUD 임계치 바는 매 프레임 같은 값을 넣지 않도록 마지막 값을 기억한다.
    private int lastTreeCount = -1;
    private int lastThreshold = -1;
    private EPressureState lastPressureState;
    // 스태미너 바·붉은 화면 경고도 바뀔 때만 HUD에 넣는다(임계점을 넘었는지 / 손실 경고 초 안에 바닥나는지).
    private bool bLastPressureExceeded;
    private bool bLastPressureLethal;
    // 손실 펄스(1초마다)가 스태미너 바에 알리는 손실 비율. 최대 스태미너가 이 계층에 없어 스태미너 바의 최소 반응 비율(1%)로 고정한다.
    private const float PressurePulseLossRatio = 0.01f;
    // 보관함 트레이 숫자판(레어 · 일반 장수)도 바뀔 때만 넣는다. -1이면 다음 계산 값을 반드시 넣는다.
    private int lastRareCount = -1;
    private int lastNormalCount = -1;

    // 이번 런의 첫 웨이브가 시작됐는지. 로그라이크 HUD(웨이브 배지 · 바 · 보관함 트레이)는 입장 연출 → 웨이브 1 카드 선택 동안 숨겨 두고,
    // 조작이 풀리는 첫 전투 시작(WaveStarted)에 들여온다. 그 뒤로는 런 단계(카드 선택 포함) 내내 보인다.
    private bool bRunHudShown;

    public void Initialize(SignalHub _signalHub, IRoguelikeRunInfo _runInfo, UIView_RoguelikeHUD _hudUI, UIView_RoguelikeCardSelect _cardSelectUI,
        UIView_RoguelikeOwnedCards _ownedCardsUI, UIView_RoguelikeResult _resultUI, UIView_ESC _escUI,
        UIView_Popup _mainPopupUI, UIView_HUD _mainHudUI, LocalizationManager _localizationManager)
    {
        localizationManager = _localizationManager;

        // 로그라이크는 아이템 드롭·인벤토리(기획서 v2.2 3-1)도 골드(v2.4)도 쓰지 않는다. 가방 HUD와 코인 HUD를 모두 숨긴다.
        mainPopupUI = _mainPopupUI;
        mainPopupUI?.SetInventoryVisibleForRun(false);
        mainPopupUI?.SetCoinVisibleForRun(false);

        // 도끼 내구도는 무제한이라 내구도 HUD를 숨긴다(기획서 v2.2 3-1, 10-1).
        mainHudUI = _mainHudUI;
        mainHudUI?.SetEquipmentHiddenForRun(true);
        mainHudUI?.SetBuffHiddenForRun(true);

        signalHub = _signalHub;
        runInfo = _runInfo;
        hudUI = _hudUI;
        cardSelectUI = _cardSelectUI;
        ownedCardsUI = _ownedCardsUI;
        // 보유 카드 창이 HUD 우하단 트레이 칸에서 펼쳐지고 접히도록, 트레이 연출과 위치를 창에 연결한다.
        ownedCardsUI?.SetTray(hudUI?.OwnedTray);
        resultUI = _resultUI;
        escUI = _escUI;

        hudUI?.SetGoldVisible(false);

        cardPresentationDoneHandler = OnCardPresentationDone;
        ownedCardsHiddenHandler = OnOwnedCardsHidden;
        escChallengesVisibilityHandler = OnEscChallengesVisibilityChanged;
        escVisibilityHandler = OnEscVisibilityChanged;

        SubscribeSignals();
        BindEvents();
    }

    public void Release()
    {
        UnSubscribeSignals();
        ReleaseEvents();
        escUI?.SetLobbyMode(false);
        mainPopupUI?.SetInventoryVisibleForRun(true);
        mainPopupUI?.SetCoinVisibleForRun(true);
        mainHudUI?.SetEquipmentHiddenForRun(false);
        mainHudUI?.SetBuffHiddenForRun(false);
        ResumeFromOwnedCards();
    }

    /// <summary>
    /// 본편 HUD·하단 팝업의 맵 전환 내림·올림 모션이 재생 중인지. 입장 암전은 이 모션이 끝난 뒤 걷힌다 -
    /// 그 전에 걷히면 HUD가 내려가는 모습이 페이드 아웃 사이로 보인다.
    /// </summary>
    public bool IsMainHudMotionPlaying =>
        (null != mainHudUI && mainHudUI.IsMapTransitionMotionPlayingForRun) || (null != mainPopupUI && mainPopupUI.IsMapTransitionMotionPlayingForRun);

    /// <summary>카드 연출 완료를 끝내 받지 못하고 다음 단계로 넘어갈 때. 남아 있는 카드 선택 화면을 닫는다.</summary>
    public void ForceCloseCardSelection()
    {
        if (null != cardSelectUI && cardSelectUI.IsVisible) cardSelectUI.Hide();
    }

    /// <summary>매 프레임. 바뀐 값만 HUD에 넣는다.</summary>
    public void Tick()
    {
        // 카드 연출 완료 없이 강제로 닫힌 경우(ForceCloseCardSelection)에도 기다리던 달성 팝업이 남지 않게 한다.
        if (0 < pendingChallengeToastCount) FlushPendingChallengeToasts();

        // 보유 카드 창이 열려 있는 동안은 계속 멈춰 있어야 한다. ESC 메뉴가 그 위에서 열렸다 닫히며 1로 돌려놓은 경우를 되잡는다.
        if (bOwnedCardsPaused && 0f != UnityEngine.Time.timeScale && (null == escUI || false == escUI.IsVisible))
        {
            UnityEngine.Time.timeScale = 0f;
        }

        if (null == hudUI || null == runInfo) return;

        int treeCount = runInfo.FieldTreeCount;
        int threshold = runInfo.Threshold;
        EPressureState state = runInfo.PressureState;

        // 임계점 경고: 넘었으면 스태미너 바 + 붉은 화면, 아직 안 넘었어도 남은 스태미너가 초당 손실 × 경고 초 이하면 스태미너 바만. 스태미너가 바뀔 때마다 달라질 수 있어 임계치 값 비교보다 먼저 본다.
        bool bExceeded = EPressureState.Safe != state;
        bool bLethal = runInfo.PressureLossLethal;
        if (bExceeded != bLastPressureExceeded || bLethal != bLastPressureLethal)
        {
            bLastPressureExceeded = bExceeded;
            bLastPressureLethal = bLethal;
            if (null != mainHudUI) mainHudUI.SetRoguelikePressureWarning(bExceeded || bLethal, bExceeded);
        }

        if (treeCount == lastTreeCount && threshold == lastThreshold && state == lastPressureState)
        {
            return;
        }

        lastTreeCount = treeCount;
        lastThreshold = threshold;
        lastPressureState = state;

        hudUI.SetThreshold(treeCount, threshold, runInfo.SpawnCap, state);
    }

    private void SubscribeSignals()
    {
        signalHub.Subscribe<RoguelikePhaseChangedSignal>(PhaseChanged);
        signalHub.Subscribe<RoguelikeWaveStartedSignal>(WaveStarted);
        signalHub.Subscribe<RoguelikeWaveProgressSignal>(WaveProgress);
        signalHub.Subscribe<RoguelikePressurePulseSignal>(PressurePulse);
        signalHub.Subscribe<RoguelikeCardSelectionOpenedSignal>(CardSelectionOpened);
        signalHub.Subscribe<RoguelikeOfferSlotChangedSignal>(OfferSlotChanged);
        signalHub.Subscribe<RoguelikeCardPurchasedSignal>(CardPurchased);
        signalHub.Subscribe<RoguelikeCardSelectionSkippedSignal>(CardSelectionSkipped);
        signalHub.Subscribe<RoguelikeCardShopRejectedSignal>(CardShopRejected);
        signalHub.Subscribe<RoguelikeResultReadySignal>(ResultReady);
        signalHub.Subscribe<RoguelikeRunEndedSignal>(RunEnded);
        signalHub.Subscribe<RoguelikeEntryScreenCoveredSignal>(EntryScreenCovered);
        signalHub.Subscribe<RoguelikeRunStartedSignal>(RunStarted);
        signalHub.Subscribe<RoguelikeModifiersChangedSignal>(ModifiersChanged);
        signalHub.Subscribe<RoguelikeChallengeClearedSignal>(ChallengeCleared);
    }

    private void UnSubscribeSignals()
    {
        signalHub.UnSubscribe<RoguelikePhaseChangedSignal>(PhaseChanged);
        signalHub.UnSubscribe<RoguelikeWaveStartedSignal>(WaveStarted);
        signalHub.UnSubscribe<RoguelikeWaveProgressSignal>(WaveProgress);
        signalHub.UnSubscribe<RoguelikePressurePulseSignal>(PressurePulse);
        signalHub.UnSubscribe<RoguelikeCardSelectionOpenedSignal>(CardSelectionOpened);
        signalHub.UnSubscribe<RoguelikeOfferSlotChangedSignal>(OfferSlotChanged);
        signalHub.UnSubscribe<RoguelikeCardPurchasedSignal>(CardPurchased);
        signalHub.UnSubscribe<RoguelikeCardSelectionSkippedSignal>(CardSelectionSkipped);
        signalHub.UnSubscribe<RoguelikeCardShopRejectedSignal>(CardShopRejected);
        signalHub.UnSubscribe<RoguelikeResultReadySignal>(ResultReady);
        signalHub.UnSubscribe<RoguelikeRunEndedSignal>(RunEnded);
        signalHub.UnSubscribe<RoguelikeEntryScreenCoveredSignal>(EntryScreenCovered);
        signalHub.UnSubscribe<RoguelikeRunStartedSignal>(RunStarted);
        signalHub.UnSubscribe<RoguelikeModifiersChangedSignal>(ModifiersChanged);
        signalHub.UnSubscribe<RoguelikeChallengeClearedSignal>(ChallengeCleared);
    }

    private void BindEvents()
    {
        if (null != cardSelectUI)
        {
            cardSelectUI.BuyRequestedEvent -= BuyRequested;
            cardSelectUI.BuyRequestedEvent += BuyRequested;
            cardSelectUI.SlotRerollRequestedEvent -= SlotRerollRequested;
            cardSelectUI.SlotRerollRequestedEvent += SlotRerollRequested;
        }

        // 결과 화면의 두 버튼. 화면은 호환용으로 ConfirmRequestedEvent도 함께 올리지만 구독하지 않는다(두 번 처리되지 않게).
        if (null != resultUI)
        {
            resultUI.RetryRequestedEvent -= ResultRetryRequested;
            resultUI.RetryRequestedEvent += ResultRetryRequested;
            resultUI.MainMenuRequestedEvent -= ResultMainMenuRequested;
            resultUI.MainMenuRequestedEvent += ResultMainMenuRequested;
        }

        if (null != ownedCardsUI)
        {
            ownedCardsUI.HiddenEvent -= ownedCardsHiddenHandler;
            ownedCardsUI.HiddenEvent += ownedCardsHiddenHandler;
        }

        if (null != escUI)
        {
            escUI.ChallengesViewVisibilityChangedEvent -= escChallengesVisibilityHandler;
            escUI.ChallengesViewVisibilityChangedEvent += escChallengesVisibilityHandler;
            escUI.VisibilityChangedEvent -= escVisibilityHandler;
            escUI.VisibilityChangedEvent += escVisibilityHandler;
        }

        // 지금 ESC 메뉴가 떠 있는지로 처음 상태를 맞춘다(이후로는 열림/닫힘 통지가 맞춘다).
        cardSelectUI?.SetOverlayInputBlocked(null != escUI && true == escUI.IsVisible);
    }

    private void ReleaseEvents()
    {
        if (null != cardSelectUI)
        {
            cardSelectUI.BuyRequestedEvent -= BuyRequested;
            cardSelectUI.SlotRerollRequestedEvent -= SlotRerollRequested;
        }

        if (null != resultUI)
        {
            resultUI.RetryRequestedEvent -= ResultRetryRequested;
            resultUI.MainMenuRequestedEvent -= ResultMainMenuRequested;
        }
        if (null != ownedCardsUI) ownedCardsUI.HiddenEvent -= ownedCardsHiddenHandler;
        if (null != escUI)
        {
            escUI.ChallengesViewVisibilityChangedEvent -= escChallengesVisibilityHandler;
            escUI.VisibilityChangedEvent -= escVisibilityHandler;
        }
        cardSelectUI?.SetOverlayInputBlocked(false);
    }

    /// <summary>ESC 메뉴가 열려 있는 동안(옵션 · 도전과제 · 경고 창 포함, 닫기 연출이 끝날 때까지) 카드 선택 화면의 호버 · 선택 · 클릭을 막는다.</summary>
    private void OnEscVisibilityChanged(bool _bVisible)
    {
        cardSelectUI?.SetOverlayInputBlocked(_bVisible);
    }

    /// <summary>ESC 메뉴에서 연 도전과제 창이 열리고 닫힐 때 카드 선택 화면을 보유 카드 창과 같은 연출로 숨기고 되돌린다.</summary>
    private void OnEscChallengesVisibilityChanged(bool _bVisible)
    {
        if (null == cardSelectUI) return;
        if (true == _bVisible && false == cardSelectUI.IsVisible) return;
        cardSelectUI.SetCoveredByOwnedCards(_bVisible);
    }

    // // 시스템 → UI

    private void PhaseChanged(RoguelikePhaseChangedSignal _signal)
    {
        bool bCombatPhase = IsCombatPhase(_signal.phase);

        // 보유 카드를 열 수 없는 단계(쓰러짐·결과·입장 연출)로 넘어가면 열려 있던 창과 일시정지를 걷는다.
        if (false == CanOpenOwnedCards(_signal.phase)) CloseOwnedCards();

        // 런 도중 ESC의 메인메뉴 버튼은 "포기"다(기획서 3-7). 입장 연출·결과 화면 동안은 ESC가 잠겨 있다.
        escUI?.SetLobbyMode(bCombatPhase);

        // 전투 단계를 벗어나면(결과·입장 연출 등) 임계점 경고(스태미너 바 + 붉은 화면)를 확실히 끈다.
        if (false == bCombatPhase && (bLastPressureExceeded || bLastPressureLethal))
        {
            bLastPressureExceeded = false;
            bLastPressureLethal = false;
            if (null != mainHudUI) mainHudUI.SetRoguelikePressureWarning(false, false);
        }

        // 런 단계를 벗어나면(결과·입장 연출) 다음 런은 첫 전투가 시작될 때 HUD를 다시 들여온다.
        if (false == bCombatPhase) bRunHudShown = false;

        if (null == hudUI) return;
        hudUI.SetCombatVisible(bCombatPhase && bRunHudShown);
    }

    /// <summary>
    /// 로그라이크 HUD가 보일 수 있는 런 단계. 입장 연출(Entering)과 결과 화면(Result)은 빠진다.
    /// 쓰러짐(GameOver)은 결과 화면이 뜰 때까지 HUD를 남긴다(결과 화면이 뜨는 프레임에 함께 빠진다).
    /// </summary>
    private static bool IsCombatPhase(ERunPhase _phase)
    {
        switch (_phase)
        {
            case ERunPhase.RunStarting:
            case ERunPhase.CardSelect:
            case ERunPhase.TierTransition:
            case ERunPhase.WaveCombat:
            case ERunPhase.WaveClear:
            case ERunPhase.RunClear:
            case ERunPhase.GameOver:
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// 도전과제 달성 팝업(기획서 v3.1 8-3, B안). 팝업은 제목만 쓰고 머리말은 스스로 번역한다.
    /// 여러 개가 한꺼번에 달성되어도 팝업이 대기열(용량 13)에 쌓아 하나씩 보여 주므로 여기서는 줄 세우지 않는다.
    /// </summary>
    private void ChallengeCleared(RoguelikeChallengeClearedSignal _signal)
    {
        if (null == hudUI) return;

        // 카드 선택 화면이 떠 있으면 닫힌 뒤(OnCardPresentationDone, 강제로 닫힌 경우는 Tick)에 띄운다.
        if (null != cardSelectUI && cardSelectUI.IsVisible)
        {
            if (pendingChallengeToastCount < pendingChallengeToasts.Length) pendingChallengeToasts[pendingChallengeToastCount++] = _signal.challengeIndex;
            return;
        }

        ShowChallengeToast(_signal.challengeIndex);
    }

    private void ShowChallengeToast(int _challengeIndex)
    {
        RoguelikeChallengeViewData data = new RoguelikeChallengeViewData
        {
            title = RoguelikeChallenges.BuildTitle(_challengeIndex, localizationManager),
            tip = string.Empty,
            bCleared = true,
        };
        hudUI.ShowChallengeToast(in data);
    }

    /// <summary>카드 선택 화면이 닫혔으면 모아 둔 달성 팝업을 달성 순서대로 띄운다(팝업이 대기열로 하나씩 보여 준다).</summary>
    private void FlushPendingChallengeToasts()
    {
        if (0 == pendingChallengeToastCount || null == hudUI) return;
        if (null != cardSelectUI && cardSelectUI.IsVisible) return;

        int count = pendingChallengeToastCount;
        pendingChallengeToastCount = 0;
        for (int i = 0; i < count; i++) ShowChallengeToast(pendingChallengeToasts[i]);
    }

    private void WaveStarted(RoguelikeWaveStartedSignal _signal)
    {
        if (null == hudUI) return;

        hudUI.SetWave(_signal.spec.waveNumber, _signal.spec.bUnlimit, _signal.spec.unlimitIndex, runInfo?.RegionStartWaves);
        hudUI.SetWaveProgress(0, _signal.spec.killTarget);

        // 입장(또는 다시 도전) 뒤 첫 전투: 조작이 풀리는 순간 HUD를 들여온다. 웨이브 값을 먼저 넣고 들여온다.
        if (false == bRunHudShown)
        {
            bRunHudShown = true;
            hudUI.SetCombatVisible(true);
        }

        // 웨이브 시작의 첫 임계치 값이 반드시 HUD에 들어가게 한다(임계치 바가 그 값으로 곧바로 선다).
        lastTreeCount = -1;
    }

    private void WaveProgress(RoguelikeWaveProgressSignal _signal)
    {
        hudUI?.SetWaveProgress(_signal.killed, _signal.target);
    }

    private void PressurePulse(RoguelikePressurePulseSignal _signal)
    {
        hudUI?.PlayPressurePulse(PressurePulseLossRatio);
    }

    private void CardSelectionOpened(RoguelikeCardSelectionOpenedSignal _signal)
    {
        if (null == cardSelectUI)
        {
            ResolveSelectionWithoutView();
            return;
        }

        BuildCardViewData();
        cardSelectUI.OpenSelection(cardViewBuffer);
    }

    /// <summary>
    /// 카드 선택 화면이 없으면(프리팹 미등록) 고를 수단이 없어 런이 이 단계에서 멈춘다. 결과·순위표 화면이 없을 때처럼
    /// 흐름을 이어 준다: 건너뛰기가 없으므로(기획서 v2.4 4-1) 제시된 첫 카드를 고른다.
    /// </summary>
    private void ResolveSelectionWithoutView()
    {
        UnityEngine.Debug.LogWarning("[RoguelikeUICoordinator] UIView_RoguelikeCardSelect가 없어 카드 선택을 자동으로 처리합니다. GameplayUIManager의 viewPrefabs를 확인하십시오.");

        IReadOnlyList<CardOffer> offers = runInfo.CurrentOffers;
        for (int i = 0; i < offers.Count; i++)
        {
            if (false == offers[i].IsValid) continue;

            signalHub.Publish(new RoguelikeCardBuyRequestedSignal(i));
            return;
        }

        UnityEngine.Debug.LogError("[RoguelikeUICoordinator] 카드 선택이 열렸는데 고를 수 있는 카드가 없습니다. 런이 카드 선택에서 멈춥니다.");
    }

    /// <summary>리롤로 한 칸의 카드만 바뀌었다. 그 칸만 다시 뒤집는다(다른 칸 · 포커스는 그대로).</summary>
    private void OfferSlotChanged(RoguelikeOfferSlotChangedSignal _signal)
    {
        if (null == cardSelectUI) return;

        BuildCardViewData();
        if (_signal.offerIndex < 0 || _signal.offerIndex >= cardViewBuffer.Count) return;

        cardSelectUI.ReplaceOffer(_signal.offerIndex, cardViewBuffer[_signal.offerIndex]);
    }

    private void CardPurchased(RoguelikeCardPurchasedSignal _signal)
    {
        if (null == cardSelectUI || false == cardSelectUI.IsVisible)
        {
            OnCardPresentationDone();
            return;
        }

        RoguelikeCardPurchaseViewData purchase = new RoguelikeCardPurchaseViewData
        {
            offerIndex = _signal.result.offerIndex,
            newLevel = _signal.result.newLevel,
            bNewCard = _signal.result.bNewCard,
            displayGrade = _signal.result.displayGrade,
        };

        cardSelectUI.PlayPurchase(in purchase, runInfo.LastDiscardedOfferIndices, cardPresentationDoneHandler);
    }

    /// <summary>카드 선택이 건너뛰어졌다(포기). 포기 시 닫는 연출 없이 즉시 닫는다(기획서 8-2, 10-2).</summary>
    private void CardSelectionSkipped(RoguelikeCardSelectionSkippedSignal _signal)
    {
        if (null != cardSelectUI && cardSelectUI.IsVisible) ForceCloseCardSelection();

        OnCardPresentationDone();
    }

    /// <summary>
    /// 새 런 시작. 이어서 오는 보유 카드 갱신(ModifiersChanged)이 이전 런 값과 같아도 0 · 0을 반드시 넣게 한다.
    /// 로그라이크 HUD는 첫 전투가 시작될 때까지 숨겨 둔다(WaveStarted).
    /// </summary>
    private void RunStarted(RoguelikeRunStartedSignal _signal)
    {
        lastRareCount = -1;
        lastNormalCount = -1;
        pendingChallengeToastCount = 0;

        bRunHudShown = false;
    }

    /// <summary>
    /// 보유 카드가 바뀌었다(런 시작 · 카드 획득 · 레벨업). 트레이 숫자판을 다시 센다. 표시 등급은 레벨에 따라 변하므로
    /// (MAX 도달 시 에메랄드) 장수가 그대로여도 레어 · 일반 구분이 바뀔 수 있다. 보유 카드 창(ToOwnedView)과 같은 규칙이다.
    /// </summary>
    private void ModifiersChanged(RoguelikeModifiersChangedSignal _signal)
    {
        if (null == hudUI || null == runInfo) return;

        int rareCount = 0;
        int normalCount = 0;
        RunBuildState build = runInfo.Build;
        IReadOnlyList<CardDefinitionSO> owned = build.OwnedCards;
        for (int i = 0; i < owned.Count; i++)
        {
            if (null == owned[i]) continue;

            if (CardRarity.IsRare(CardRarity.GetDisplayGrade(owned[i], build.GetLevel(owned[i])))) rareCount++;
            else normalCount++;
        }

        if (rareCount == lastRareCount && normalCount == lastNormalCount) return;

        lastRareCount = rareCount;
        lastNormalCount = normalCount;
        hudUI.SetOwnedCardCounts(rareCount, normalCount);
    }

    private void CardShopRejected(RoguelikeCardShopRejectedSignal _signal)
    {
        cardSelectUI?.PlayRejected(_signal.reason, _signal.offerIndex);
    }

    private void ResultReady(RoguelikeResultReadySignal _signal)
    {
        // 결과 창 하나에만 시선이 가도록, 결과 창이 등장하는 같은 프레임에 로그라이크 HUD(웨이브 배지 · 바 · 보관함 트레이)를
        // 방향별 퇴장 모션으로 뺀다. 본편 HUD(스태미너 바 · 대쉬 게이지)는 시스템이 같은 프레임에 내린다(RoguelikeSystem.FinishRunRoutine).
        hudUI?.SetCombatVisible(false);

        if (null == resultUI)
        {
            // 결과 화면이 없으면 기다릴 대상이 없다. 바로 다시 도전으로 처리해 다음 런으로 넘긴다.
            signalHub.Publish(new RoguelikeResultConfirmedSignal(ERoguelikeResultChoice.Retry));
            return;
        }

        RunRecordEntry entry = runInfo.LastRunRecord;
        List<RoguelikeOwnedCardViewData> cards = new List<RoguelikeOwnedCardViewData>(null != entry ? entry.cards.Count : 0);
        if (null != entry) FillRecordCards(entry, cards);

        RoguelikeResultViewData data = new RoguelikeResultViewData
        {
            reachedWave = null != entry ? entry.reachedWave : 0,
            bUnlimit = null != entry && entry.bCleared,
            unlimitWave = null != entry ? entry.reachedUnlimitWave : 0,
            bAbandoned = null != entry && entry.bAbandoned,
            playTimeSeconds = null != entry ? entry.playTimeSeconds : 0f,
            treesFelled = null != entry ? entry.treesFelled : 0,
            cards = cards,
            clearRank = runInfo.LastClearRank,
            unlimitRank = runInfo.LastUnlimitRank,
        };

        resultUI.OpenResult(in data);
    }

    // // UI → 시스템

    private void BuyRequested(int _offerIndex) => signalHub.Publish(new RoguelikeCardBuyRequestedSignal(_offerIndex));
    private void SlotRerollRequested(int _offerIndex) => signalHub.Publish(new RoguelikeCardRerollRequestedSignal(_offerIndex));
    private void OnCardPresentationDone()
    {
        // 카드 선택 화면은 닫힌 뒤(Hide) 이 콜백을 부른다. 화면 아래에서 기다리던 달성 팝업을 이때 띄운다.
        FlushPendingChallengeToasts();
        signalHub.Publish(new RoguelikeCardSelectionPresentationDoneSignal());
    }

    // 다시 도전은 결과 화면을 여기서 닫지 않는다. 결과 화면 위에 디스토션이 걸리고(기획서 4-1 · 3-7) 암전으로 덮인 뒤 닫는다(EntryScreenCovered).
    private void ResultRetryRequested() => signalHub.Publish(new RoguelikeResultConfirmedSignal(ERoguelikeResultChoice.Retry));

    // 메인메뉴는 덮어 주는 암전 없이 카메라 상승 · 구름으로 넘어가므로 누르는 순간 결과 화면을 닫는다.
    private void ResultMainMenuRequested()
    {
        if (null != resultUI && resultUI.IsVisible) resultUI.Hide();
        signalHub.Publish(new RoguelikeResultConfirmedSignal(ERoguelikeResultChoice.MainMenu));
    }

    /// <summary>보유 카드 창이 떠 있는지(닫기 연출 중 포함). 인벤토리 키 리다이렉트가 UI 모드에서도 키를 통과시킬지 정하는 데 쓴다.</summary>
    public bool IsOwnedCardsOpen()
    {
        return null != ownedCardsUI && true == ownedCardsUI.IsVisible;
    }

    /// <summary>인벤토리 키를 UI 모드에서도 통과시킬지. 보유 카드 창이 떠 있거나(같은 키로 닫기), 카드 선택 화면이 고를 수 있는 상태이고 ESC 메뉴가 닫혀 있을 때(같은 키로 열기).</summary>
    public bool CanPassOwnedCardsKeyInUIMode()
    {
        if (true == IsOwnedCardsOpen()) return true;
        if (null != escUI && true == escUI.IsVisible) return false;
        return null != cardSelectUI && true == cardSelectUI.CanBeCoveredByOwnedCards;
    }

    /// <summary>
    /// 보유 카드 창 토글. 로그라이크 세션 동안 인벤토리 키(Tab · 패드 LT)가 RoguelikeSystem의 리다이렉트를 거쳐 부른다.
    /// 닫혀 있으면 열고, 열려 있으면 닫는다(ESC · 패드 B · 딤 클릭의 닫기와 같은 Hide다 - 열리는 중이면 열기가 끝난 뒤, 닫히는 중이면 무시).
    /// </summary>
    public void RequestOwnedCards()
    {
        if (null == ownedCardsUI) return;

        if (true == ownedCardsUI.IsVisible)
        {
            ownedCardsUI.Hide();
            return;
        }

        if (false == CanOpenOwnedCards(runInfo.Phase)) return;

        ownedViewBuffer.Clear();
        RunBuildState build = runInfo.Build;
        IReadOnlyList<CardDefinitionSO> owned = build.OwnedCards;
        for (int i = 0; i < owned.Count; i++)
        {
            ownedViewBuffer.Add(ToOwnedView(owned[i], build.GetLevel(owned[i])));
        }

        ownedCardsUI.SetCards(ownedViewBuffer);

        // 여는 동안 일시정지(전투 중에 열어도 스폰·임계치 피해가 진행되지 않는다). 닫히면 OnOwnedCardsHidden이 푼다.
        PauseForOwnedCards();

        // 카드 선택 화면이 떠 있으면 보유 카드 창이 열리는 동안 연출로 가라앉아 사라진다(닫히면 OnOwnedCardsHidden이 되돌린다).
        if (null != cardSelectUI && true == cardSelectUI.IsVisible) cardSelectUI.SetCoveredByOwnedCards(true);

        ownedCardsUI.Show();
    }

    private void OnOwnedCardsHidden()
    {
        ResumeFromOwnedCards();

        if (null != cardSelectUI) cardSelectUI.SetCoveredByOwnedCards(false);
    }

    /// <summary>
    /// 판이 끝났다(게임오버·포기). 결과 화면과 그 뒤 연출이 멈춘 시간 위에서 돌지 않게 보유 카드 창을 닫는다.
    /// 카드 선택 중에 포기하면 화면이 닫히는 때가 결과 화면이므로, 기다리던 달성 팝업은 버린다(달성 기록은 이미 저장되어 있다, 결과 화면에는 띄우지 않는다).
    /// </summary>
    private void RunEnded(RoguelikeRunEndedSignal _signal)
    {
        pendingChallengeToastCount = 0;
        CloseOwnedCards();
    }

    /// <summary>입장 암전이 화면을 덮었다. 디스토션이 걸려 있던 결과 화면을 닫는다.</summary>
    private void EntryScreenCovered(RoguelikeEntryScreenCoveredSignal _signal)
    {
        if (null != resultUI && resultUI.IsVisible) resultUI.Hide();
    }

    /// <summary>
    /// 보유 카드 창을 열 수 있는 단계. 런이 진행 중인 단계만 허용한다. 쓰러짐(GameOver)·결과·입장 연출에서 열면
    /// 일시정지가 쓰러짐 애니메이션과 결과 → 다시 도전 연출(스케일 시간)을 창을 닫을 때까지 멈춰 세운다.
    /// 런 클리어 연출(RunClear)은 슬로우 모션(timeScale)을 직접 걸기 때문에 그동안은 열지 않는다.
    /// </summary>
    private static bool CanOpenOwnedCards(ERunPhase _phase)
    {
        switch (_phase)
        {
            case ERunPhase.RunStarting:
            case ERunPhase.CardSelect:
            case ERunPhase.TierTransition:
            case ERunPhase.WaveCombat:
            case ERunPhase.WaveClear:
                return true;
            default:
                return false;
        }
    }

    private void CloseOwnedCards()
    {
        // 시스템이 화면을 바꾸는 순간이라 닫기 연출 없이 바로 닫는다(연출이 결과 · 입장 연출 위에 겹쳐 뜨지 않게).
        if (null != ownedCardsUI && ownedCardsUI.IsVisible) ownedCardsUI.HideImmediate();
        ResumeFromOwnedCards();
    }

    private void PauseForOwnedCards()
    {
        if (bOwnedCardsPaused) return;

        timeScaleBeforeOwnedCards = UnityEngine.Time.timeScale;
        UnityEngine.Time.timeScale = 0f;
        bOwnedCardsPaused = true;
    }

    private void ResumeFromOwnedCards()
    {
        if (false == bOwnedCardsPaused) return;

        bOwnedCardsPaused = false;
        UnityEngine.Time.timeScale = timeScaleBeforeOwnedCards;
    }

    // // 변환

    private void BuildCardViewData()
    {
        cardViewBuffer.Clear();

        IReadOnlyList<CardOffer> offers = runInfo.CurrentOffers;

        for (int i = 0; i < offers.Count; i++)
        {
            CardOffer offer = offers[i];
            CardDefinitionSO card = offer.card;
            if (null == card) continue;

            cardViewBuffer.Add(new RoguelikeCardViewData
            {
                cardId = card.cardId,
                nameKey = card.nameKey,
                descriptionKey = card.descriptionKey,
                card = card,
                icon = card.icon,
                kind = card.kind,
                displayGrade = offer.displayGrade,
                levelAfterPurchase = offer.levelAfterPurchase,
                maxLevel = card.EffectiveMaxLevel,
                bRuby = ECardDisplayGrade.Ruby == offer.displayGrade,
                bNewCard = offer.bNewCard,
                bFirstSeen = offer.bFirstSeen,
                bRare = CardRarity.IsRare(offer.displayGrade),
                bCanReroll = runInfo.CanRerollSlot(i),
            });
        }
    }

    private static RoguelikeOwnedCardViewData ToOwnedView(CardDefinitionSO _card, int _level)
    {
        if (null == _card) return default;

        return new RoguelikeOwnedCardViewData
        {
            cardId = _card.cardId,
            nameKey = _card.nameKey,
            descriptionKey = _card.descriptionKey,
            card = _card,
            icon = _card.icon,
            kind = _card.kind,
            displayGrade = CardRarity.GetDisplayGrade(_card, _level),
            level = _level,
            maxLevel = _card.EffectiveMaxLevel,
            bRuby = ECardKind.Ruby == _card.kind,
        };
    }

    private void FillRecordCards(RunRecordEntry _entry, List<RoguelikeOwnedCardViewData> _results)
    {
        if (null == _entry.cards) return;

        CardDatabaseSO db = runInfo.CardDatabase;
        for (int i = 0; i < _entry.cards.Count; i++)
        {
            RunRecordCard recordCard = _entry.cards[i];
            CardDefinitionSO card = null != db ? db.FindById(recordCard.cardId) : null;

            if (null != card)
            {
                _results.Add(ToOwnedView(card, recordCard.level));
            }
            else
            {
                // 기록 이후 삭제된 카드. ID와 레벨만 넘긴다.
                _results.Add(new RoguelikeOwnedCardViewData { cardId = recordCard.cardId, level = recordCard.level });
            }
        }
    }

}
