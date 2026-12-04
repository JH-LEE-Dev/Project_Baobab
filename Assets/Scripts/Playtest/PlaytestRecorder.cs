// 에디터에서는 디파인이 꺼져 있어도 컴파일만 해서(실행은 안 함) 게임 코드가 바뀌어 이 파일이 깨지는 것을 바로 알게 한다.
// 빌드에서는 BAOBAB_PLAYTEST가 켜졌을 때만 들어간다.
#if BAOBAB_PLAYTEST || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// 지인 플레이 테스트용 기록 본체입니다. 밸런스 확인용 사건을 한 줄에 하나씩 JSON으로 남깁니다.
///
/// [파일]
///   %LOCALAPPDATA%\&lt;세이브 폴더&gt;\Playtest\playtest_log.jsonl   사건 기록(이어 붙임)
///   %LOCALAPPDATA%\&lt;세이브 폴더&gt;\Playtest\playtest_state.json  테스터 ID·누적 시간(다음 실행에 이어 셈)
///   에디터 플레이는 Playtest_Editor 폴더에 따로 씁니다.
///
/// [시간 세 갈래] 모든 줄에 이 세이브 기준 누적값(act / idle / out, 초)이 붙습니다.
///   act  : 마을·던전에서 마지막 입력 후 IDLE_PLAY_SECONDS 안쪽인 시간 = 플레이 시간
///   idle : 마을·던전에 있지만 IDLE_PLAY_SECONDS 넘게 입력이 없던 시간(잠수 의심)
///   out  : 메인 메뉴·엔딩·로딩·일시정지(ESC·옵션)·창 포커스 잃음
///   연출(구름 전환, 튜토리얼 인트로) 중에는 입력이 없어도 act로 칩니다.
///   IDLE_EVENT_SECONDS 넘는 무입력 구간은 idle_gap 사건으로 원래 길이를 남기므로, 분석할 때
///   잠수 기준을 30초 이상 아무 값으로 바꿔 다시 계산할 수 있습니다.
///
/// [개인정보] 이름·계정·경로·기기 고유 ID를 남기지 않습니다. 테스터 구분은 처음 실행 때 만든 무작위 ID뿐입니다.
/// 파일은 테스터 PC에만 쓰고 어디에도 보내지 않습니다.
/// </summary>
public class PlaytestRecorder : MonoBehaviour
{
    private const float IDLE_PLAY_SECONDS = 60f;
    private const float IDLE_EVENT_SECONDS = 30f;
    private const float MAX_FRAME_SECONDS = 0.5f;
    private const float STATE_SAVE_INTERVAL = 30f;
    private const float PRESENTATION_TIMEOUT = 30f;
    private const float BOOTSTRAP_LOOKUP_INTERVAL = 1f;

    private const string LOG_FILE_NAME = "playtest_log.jsonl";
    private const string STATE_FILE_NAME = "playtest_state.json";

    [Serializable]
    private class State
    {
        public string testerId;
        public int sessionCount;
        public int newGameCount;
        public double act;
        public double idle;
        public double outside;
        public bool bSessionOpen;
    }

    private class Expedition
    {
        public ForestType forest;
        public bool bTutorial;
        public bool bRetry;
        public double act, idle, outside;
        public double activateAt = -1, staminaEmptyAt = -1;
        public int boxStart = -1;
        public int trees;
        public readonly int[] gems = new int[4];
        public int dashes, sporeBlasts, meteorShowers, quakes;
        public readonly List<string> loots = new List<string>();
        public float maxStamina;
        public double Total => act + idle + outside;
    }

    private class TownVisit
    {
        public double act, idle, outside;
        public long coinsArrive;
        public long income;
        public long spentCoin;
        public int traitsBought;
        public int sawmillIn;
    }

    private enum EOutReason { None, Focus, Pause, Loading, Scene }

    private static PlaytestRecorder instance;
    private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
    private static SkillType[] allSkillTypes;

    private string folder;
    private string logPath;
    private string statePath;
    private State state;
    private bool bWriteFailed;
    private readonly StringBuilder line = new StringBuilder(512);

    // 게임 쪽 참조(Attach마다 새로 받음)
    private SaveManager saveManager;
    private SignalHub signalHub;
    private SkillSystem skillSystem;
    private InventoryManager inventoryManager;
    private DensityManager densityManager;
    private InDungeonObjectManager inDungeonObjectManager;
    private TutorialSystem tutorialSystem;
    private OffroadContainer offroadContainer;
    private Character character;
    private IDashState dashState;
    private int lastDashCharges;

    private BootStrap bootstrap;
    private InputManager inputManager;
    private float nextBootstrapLookup;

    // 시간
    private SceneType lastScene = SceneType.None;
    private EOutReason lastOutReason = EOutReason.Scene;
    private float outReasonSince;
    private float lastInputTime;
    private bool bGapOpen;
    private bool bGapSawmillBusyAtStart;
    private string gapPlace;
    private bool bPresentation;
    private float presentationSince;
    private float nextStateSave;
    private EInputDeviceType lastDevice;
    private bool bDeviceKnown;

    // 진행
    private Expedition expedition;
    private TownVisit town;
    private bool bPendingRetry;
    private bool bSawmillBusy;
    private bool bForestSetReady;
    private bool bPendingForestCheck;
    private bool bPendingSnapshot;
    private readonly HashSet<ForestType> accessibleForests = new HashSet<ForestType>();

    #region 생성 · 정적 진입점

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
    }

#if BAOBAB_PLAYTEST
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void CreateOnStartup()
    {
        if (null != instance) return;

        GameObject _go = new GameObject("[PlaytestRecorder]");
        DontDestroyOnLoad(_go);
        instance = _go.AddComponent<PlaytestRecorder>();
    }
#endif

    public static void Attach(SaveManager _saveManager, SignalHub _signalHub, SkillSystem _skillSystem, InventoryManager _inventoryManager,
        DensityManager _densityManager, InDungeonObjectManager _inDungeonObjectManager, TutorialSystem _tutorialSystem, OffroadContainer _offroadContainer)
    {
        if (null == instance) return;
        instance.AttachInternal(_saveManager, _signalHub, _skillSystem, _inventoryManager, _densityManager, _inDungeonObjectManager, _tutorialSystem, _offroadContainer);
    }

    public static void Detach()
    {
        if (null == instance) return;
        instance.DetachInternal();
    }

    public static void NewGame()
    {
        if (null == instance) return;

        instance.state.newGameCount++;
        instance.state.act = 0;
        instance.state.idle = 0;
        instance.state.outside = 0;
        instance.SaveState();

        instance.Begin("new_game").F("count", instance.state.newGameCount).End();
    }

    public static void SaveLoaded()
    {
        if (null == instance) return;

        instance.Begin("save_loaded").End();

        // 이 호출은 세이브 적용 맨 앞에서 온다. 특성·숲 해금이 다 들어간 다음 프레임에 스냅숏을 찍는다.
        instance.bPendingSnapshot = true;
        instance.bForestSetReady = false;
    }

    public static void TraitBought(SkillType _type, int _newLevel, int _maxLevel, long _moneyCost, long _carrotCost)
    {
        if (null == instance) return;

        PlaytestRecorder _r = instance;

        if (null != _r.town)
        {
            _r.town.traitsBought++;
            _r.town.spentCoin += _moneyCost;
        }

        _r.Begin("trait_buy")
            .F("skill", _type.ToString())
            .F("lv", _newLevel)
            .F("max", _maxLevel)
            .F("coin", _moneyCost)
            .F("carrot", _carrotCost)
            .F("coinsLeft", _r.GetCoins())
            .F("prestige", _r.GetPrestige())
            .End();
    }

    public static void SporeBigExplosion(int _tier)
    {
        if (null == instance || null == instance.expedition) return;
        instance.expedition.sporeBlasts++;
    }

    #endregion

    #region 유니티

    private void Awake()
    {
        folder = Path.Combine(GamePaths.SaveFolder, Application.isEditor ? "Playtest_Editor" : "Playtest");
        logPath = Path.Combine(folder, LOG_FILE_NAME);
        statePath = Path.Combine(folder, STATE_FILE_NAME);

        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception _e)
        {
            ReportWriteFailure(_e);
        }

        LoadState();

        bool _bPrevUnclean = state.bSessionOpen;

        state.sessionCount++;
        state.bSessionOpen = true;
        SaveState();

        lastInputTime = Time.realtimeSinceStartup;
        outReasonSince = lastInputTime;

        Begin("session_start")
            .F("id", state.testerId)
            .F("build", Application.version)
            .F("variant", BuildVariantName())
            .F("store", StoreName())
            .F("prevUnclean", _bPrevUnclean)
            .F("os", SystemInfo.operatingSystem)
            .F("gpu", SystemInfo.graphicsDeviceName)
            .F("res", Screen.width + "x" + Screen.height)
            .F("hz", Screen.currentResolution.refreshRateRatio.value)
            .End();
    }

    private void Update()
    {
        float _now = Time.realtimeSinceStartup;
        float _dt = Mathf.Min(Time.unscaledDeltaTime, MAX_FRAME_SECONDS);

        LookupBootstrap(_now);

        SceneType _scene = null != bootstrap ? bootstrap.CurrentSceneType : SceneType.None;
        bool _bTransitioning = null != bootstrap && bootstrap.IsSceneTransitioning;

        if (false == _bTransitioning && _scene != lastScene)
        {
            OnSceneChanged(lastScene, _scene);
            lastScene = _scene;
        }

        TrackInputDevice();

        // 1. 이번 프레임에 "사람이 있다"고 볼 근거
        bool _bFocused = Application.isFocused;
        bool _bInput = null != inputManager && inputManager.AnyInputThisFrame;

        if (true == bPresentation)
        {
            // 연출이 끝나 조작이 풀렸으면 끝으로 본다. 메인 메뉴 → 마을(이어하기)처럼 끝 신호가 따로 오지 않는 경로가 있어서다
            // (2026-12-04 샌드박스 확인: 이 처리가 없으면 30초 상한까지 입력이 있는 것으로 쳐서 잠수가 덜 잡혔다).
            bool _bControlUnlocked = false == _bTransitioning && (SceneType.Town == _scene || SceneType.DungeonScene == _scene)
                && null != inputManager && false == inputManager.IsMovePaused;

            if (true == _bControlUnlocked || _now - presentationSince > PRESENTATION_TIMEOUT) bPresentation = false;
            else _bInput = true;
        }

        // 2. 바깥 시간인지
        bool _bInGame = false == _bTransitioning && (SceneType.Town == _scene || SceneType.DungeonScene == _scene);
        EOutReason _out =
            false == _bFocused ? EOutReason.Focus :
            true == _bTransitioning ? EOutReason.Loading :
            false == _bInGame ? EOutReason.Scene :
            0f == Time.timeScale ? EOutReason.Pause :
            EOutReason.None;

        if (_out != lastOutReason)
        {
            OnOutReasonChanged(lastOutReason, _out, _now);
            lastOutReason = _out;
            outReasonSince = _now;
        }

        // 3. 무입력 구간 닫기(입력이 오거나 바깥으로 나갔을 때) - 길이는 마지막 입력부터 지금까지
        if (true == bGapOpen && (true == _bInput || EOutReason.None != _out))
        {
            CloseGap(_now);
        }

        // 바깥에 있는 동안은 잠수 시계를 세우지 않는다(돌아온 순간부터 다시 잰다).
        if (true == _bInput || EOutReason.None != _out) lastInputTime = _now;

        // 4. 시간 나누기
        double _sinceInput = _now - lastInputTime;
        int _bucket = EOutReason.None != _out ? 2 : (_sinceInput <= IDLE_PLAY_SECONDS ? 0 : 1);
        AddTime(_bucket, _dt);

        // 5. 무입력 구간 열기
        if (EOutReason.None == _out && false == bGapOpen && _sinceInput >= IDLE_EVENT_SECONDS)
        {
            bGapOpen = true;
            bGapSawmillBusyAtStart = bSawmillBusy;
            gapPlace = CurrentPlace();
        }

        // 6. 다음 프레임에 하기로 미룬 것들
        if (null != densityManager && (false == bForestSetReady || true == bPendingForestCheck))
        {
            CheckForestAccess(bForestSetReady);
            bForestSetReady = true;
            bPendingForestCheck = false;
        }

        if (true == bPendingSnapshot && null != skillSystem && null != skillSystem.skillManager)
        {
            bPendingSnapshot = false;
            LogSnapshot("snapshot_after_load");
        }

        if (_now >= nextStateSave)
        {
            nextStateSave = _now + STATE_SAVE_INTERVAL;
            SaveState();
        }
    }

    private void OnApplicationQuit()
    {
        float _now = Time.realtimeSinceStartup;

        if (true == bGapOpen) CloseGap(_now);

        EndExpedition("quit");
        EndTownVisit("quit");

        state.bSessionOpen = false;
        SaveState();

        Begin("session_end").F("sessionSec", Round(_now)).End();
    }

    #endregion

    #region 연결

    private void AttachInternal(SaveManager _saveManager, SignalHub _signalHub, SkillSystem _skillSystem, InventoryManager _inventoryManager,
        DensityManager _densityManager, InDungeonObjectManager _inDungeonObjectManager, TutorialSystem _tutorialSystem, OffroadContainer _offroadContainer)
    {
        DetachInternal();

        saveManager = _saveManager;
        signalHub = _signalHub;
        skillSystem = _skillSystem;
        inventoryManager = _inventoryManager;
        densityManager = _densityManager;
        inDungeonObjectManager = _inDungeonObjectManager;
        tutorialSystem = _tutorialSystem;
        offroadContainer = _offroadContainer;

        bForestSetReady = false;
        bSawmillBusy = false;

        // 찾은 경우에만 바꾼다(BootStrap 오브젝트가 아닌 SaveManager가 넘어와도 이미 찾은 값을 지우지 않게).
        if (null != saveManager)
        {
            BootStrap _bootstrap = saveManager.GetComponent<BootStrap>();
            if (null != _bootstrap) bootstrap = _bootstrap;

            InputManager _inputManager = saveManager.GetComponent<InputManager>();
            if (null != _inputManager) inputManager = _inputManager;
        }

        if (null != signalHub)
        {
            signalHub.Subscribe<CharacterSpawnedSignal>(OnCharacterSpawned);
            signalHub.Subscribe<DungeonReadySignal>(OnDungeonReady);
            signalHub.Subscribe<ActivateCharacterSignal>(OnActivateCharacter);
            signalHub.Subscribe<CharacterStaminaIsEmptySignal>(OnStaminaEmpty);
            signalHub.Subscribe<GameEndSignal>(OnGameEnd);
            signalHub.Subscribe<RetryButtonClickedSignal>(OnRetryClicked);
            signalHub.Subscribe<GoToMainMenuRequestedSignal>(OnGoToMainMenuRequested);
            signalHub.Subscribe<TreeIsDeadSignal>(OnTreeDead);
            signalHub.Subscribe<TreeGemTransformedSignal>(OnTreeGemTransformed);
            signalHub.Subscribe<PrestigeLevelIncreasedSignal>(OnPrestigeLevelIncreased);
            signalHub.Subscribe<MoneyEarnedSignal>(OnMoneyEarned);
            signalHub.Subscribe<ItemAddedToLogContainerSignal>(OnItemAddedToLogContainer);
            signalHub.Subscribe<LogItemProcessorActiveStateSignal>(OnLogProcessorActiveState);
            signalHub.Subscribe<StartSkyProductionSignal>(OnStartSkyProduction);
            signalHub.Subscribe<TownArrivalControlUnlockedSignal>(OnTownArrivalControlUnlocked);
            signalHub.Subscribe<ReturnToTownCameraDownEndedSignal>(OnReturnToTownCameraDownEnded);
            signalHub.Subscribe<StudioLogoRevealSignal>(OnStudioLogoReveal);
            signalHub.Subscribe<TutorialIntroEndedSignal>(OnTutorialIntroEnded);
            signalHub.Subscribe<TutorialStepStartedSignal>(OnTutorialStepStarted);
            signalHub.Subscribe<TutorialStepCompletedSignal>(OnTutorialStepCompleted);
            signalHub.Subscribe<RegionGuideStartedSignal>(OnRegionGuideStarted);
            signalHub.Subscribe<RegionGuideCompletedSignal>(OnRegionGuideCompleted);
            signalHub.Subscribe<RegionGuideAbortedSignal>(OnRegionGuideAborted);
            signalHub.Subscribe<AutoSaveRequestedSignal>(OnAutoSaveRequested);
        }

        if (null != inDungeonObjectManager)
        {
            inDungeonObjectManager.LootAcquiredEvent += OnLootAcquired;
            inDungeonObjectManager.MeteorShowerStartedEvent += OnMeteorShowerStarted;
            inDungeonObjectManager.QuakeTriggeredEvent += OnQuakeTriggered;
        }
    }

    private void DetachInternal()
    {
        if (null != signalHub)
        {
            signalHub.UnSubscribe<CharacterSpawnedSignal>(OnCharacterSpawned);
            signalHub.UnSubscribe<DungeonReadySignal>(OnDungeonReady);
            signalHub.UnSubscribe<ActivateCharacterSignal>(OnActivateCharacter);
            signalHub.UnSubscribe<CharacterStaminaIsEmptySignal>(OnStaminaEmpty);
            signalHub.UnSubscribe<GameEndSignal>(OnGameEnd);
            signalHub.UnSubscribe<RetryButtonClickedSignal>(OnRetryClicked);
            signalHub.UnSubscribe<GoToMainMenuRequestedSignal>(OnGoToMainMenuRequested);
            signalHub.UnSubscribe<TreeIsDeadSignal>(OnTreeDead);
            signalHub.UnSubscribe<TreeGemTransformedSignal>(OnTreeGemTransformed);
            signalHub.UnSubscribe<PrestigeLevelIncreasedSignal>(OnPrestigeLevelIncreased);
            signalHub.UnSubscribe<MoneyEarnedSignal>(OnMoneyEarned);
            signalHub.UnSubscribe<ItemAddedToLogContainerSignal>(OnItemAddedToLogContainer);
            signalHub.UnSubscribe<LogItemProcessorActiveStateSignal>(OnLogProcessorActiveState);
            signalHub.UnSubscribe<StartSkyProductionSignal>(OnStartSkyProduction);
            signalHub.UnSubscribe<TownArrivalControlUnlockedSignal>(OnTownArrivalControlUnlocked);
            signalHub.UnSubscribe<ReturnToTownCameraDownEndedSignal>(OnReturnToTownCameraDownEnded);
            signalHub.UnSubscribe<StudioLogoRevealSignal>(OnStudioLogoReveal);
            signalHub.UnSubscribe<TutorialIntroEndedSignal>(OnTutorialIntroEnded);
            signalHub.UnSubscribe<TutorialStepStartedSignal>(OnTutorialStepStarted);
            signalHub.UnSubscribe<TutorialStepCompletedSignal>(OnTutorialStepCompleted);
            signalHub.UnSubscribe<RegionGuideStartedSignal>(OnRegionGuideStarted);
            signalHub.UnSubscribe<RegionGuideCompletedSignal>(OnRegionGuideCompleted);
            signalHub.UnSubscribe<RegionGuideAbortedSignal>(OnRegionGuideAborted);
            signalHub.UnSubscribe<AutoSaveRequestedSignal>(OnAutoSaveRequested);
        }

        if (null != inDungeonObjectManager)
        {
            inDungeonObjectManager.LootAcquiredEvent -= OnLootAcquired;
            inDungeonObjectManager.MeteorShowerStartedEvent -= OnMeteorShowerStarted;
            inDungeonObjectManager.QuakeTriggeredEvent -= OnQuakeTriggered;
        }

        SetCharacter(null);

        signalHub = null;
        skillSystem = null;
        inventoryManager = null;
        densityManager = null;
        inDungeonObjectManager = null;
        tutorialSystem = null;
        offroadContainer = null;
        saveManager = null;
        bPresentation = false;
    }

    private void LookupBootstrap(float _now)
    {
        if (null != bootstrap || _now < nextBootstrapLookup) return;

        nextBootstrapLookup = _now + BOOTSTRAP_LOOKUP_INTERVAL;
        bootstrap = FindAnyObjectByType<BootStrap>();

        if (null != bootstrap) inputManager = bootstrap.GetComponent<InputManager>();
    }

    private void SetCharacter(Character _character)
    {
        if (null != dashState) dashState.DashStateChangedEvent -= OnDashStateChanged;

        character = _character;
        dashState = null != _character ? ((ICharacter)_character).dashState : null;

        if (null != dashState)
        {
            lastDashCharges = dashState.CurrentCharges;
            dashState.DashStateChangedEvent += OnDashStateChanged;
        }
    }

    #endregion

    #region 시간

    private void AddTime(int _bucket, double _dt)
    {
        switch (_bucket)
        {
            case 0: state.act += _dt; break;
            case 1: state.idle += _dt; break;
            default: state.outside += _dt; break;
        }

        if (null != expedition)
        {
            switch (_bucket)
            {
                case 0: expedition.act += _dt; break;
                case 1: expedition.idle += _dt; break;
                default: expedition.outside += _dt; break;
            }
        }

        if (null != town)
        {
            switch (_bucket)
            {
                case 0: town.act += _dt; break;
                case 1: town.idle += _dt; break;
                default: town.outside += _dt; break;
            }
        }
    }

    private void CloseGap(float _now)
    {
        bGapOpen = false;

        double _sec = _now - lastInputTime;

        Begin("idle_gap")
            .F("sec", Round(_sec))
            .F("countedIdle", Round(Math.Max(0, _sec - IDLE_PLAY_SECONDS)))
            .F("place", gapPlace)
            .F("sawmillBusyStart", bGapSawmillBusyAtStart)
            .F("sawmillBusyEnd", bSawmillBusy)
            .End();
    }

    private void OnOutReasonChanged(EOutReason _prev, EOutReason _next, float _now)
    {
        double _sec = _now - outReasonSince;

        // 로딩·씬(메뉴·엔딩)은 scene 사건으로 충분하다. 사람의 선택인 포커스·일시정지만 따로 남긴다.
        if (EOutReason.Focus == _prev) Begin("focus_back").F("sec", Round(_sec)).End();
        else if (EOutReason.Pause == _prev) Begin("resume").F("sec", Round(_sec)).F("place", CurrentPlace()).End();

        if (EOutReason.Focus == _next) Begin("focus_lost").F("place", CurrentPlace()).End();
        else if (EOutReason.Pause == _next) Begin("pause").F("place", CurrentPlace()).End();
    }

    private void TrackInputDevice()
    {
        if (null == inputManager) return;

        EInputDeviceType _device = inputManager.CurrentDevice;

        if (true == bDeviceKnown && _device == lastDevice) return;

        bDeviceKnown = true;
        lastDevice = _device;

        Begin("input_device").F("device", _device.ToString()).End();
    }

    private string CurrentPlace()
    {
        if (null != expedition) return expedition.forest.ToString();
        return lastScene.ToString();
    }

    #endregion

    #region 씬 · 원정 · 마을

    private void OnSceneChanged(SceneType _from, SceneType _to)
    {
        Begin("scene").F("from", _from.ToString()).F("to", _to.ToString()).End();

        if (SceneType.Town == _to)
        {
            StartTownVisit();
        }
        else
        {
            EndTownVisit(SceneType.DungeonScene == _to ? "depart" : "left_" + _to);
        }

        if (SceneType.DungeonScene != _to) EndExpedition("left_" + _to);

        if (SceneType.MainMenu == _to || SceneType.Ending == _to) bPresentation = false;
    }

    private void StartTownVisit()
    {
        if (null != town) return;

        town = new TownVisit { coinsArrive = GetCoins() };

        Begin("town_arrive").F("coins", town.coinsArrive).F("prestige", GetPrestige()).End();
    }

    private void EndTownVisit(string _reason)
    {
        if (null == town) return;

        TownVisit _t = town;
        town = null;

        CountAffordableTraits(out int _affordable, out long _cheapestLocked);

        Begin("town_leave")
            .F("reason", _reason)
            .F("actSec", Round(_t.act))
            .F("idleSec", Round(_t.idle))
            .F("outSec", Round(_t.outside))
            .F("coinsArrive", _t.coinsArrive)
            .F("coinsLeave", GetCoins())
            .F("income", _t.income)
            .F("spentCoin", _t.spentCoin)
            .F("traitsBought", _t.traitsBought)
            .F("sawmillIn", _t.sawmillIn)
            .F("affordableTraits", _affordable)
            .F("cheapestNotAffordable", _cheapestLocked)
            .F("sawmillBusy", bSawmillBusy)
            .End();
    }

    private void StartExpedition(ForestType _forest)
    {
        EndExpedition("restarted");

        expedition = new Expedition
        {
            forest = _forest,
            bTutorial = null != tutorialSystem && tutorialSystem.IsTutorialInProgress,
            bRetry = bPendingRetry,
        };

        bPendingRetry = false;

        Begin("expedition_start")
            .F("forest", _forest.ToString())
            .F("tutorial", expedition.bTutorial)
            .F("retry", expedition.bRetry)
            .F("prestige", GetPrestige())
            .F("coins", GetCoins())
            .F("traitLevels", SumTraitLevels())
            .End();
    }

    private void EndExpedition(string _reason)
    {
        if (null == expedition) return;

        Expedition _e = expedition;
        expedition = null;

        int _boxEnd = null != offroadContainer ? offroadContainer.currentItemCount : -1;
        int _boxCap = null != offroadContainer ? offroadContainer.maxCapacity : -1;
        float _staminaLeft = -1f;

        if (null != character && null != character.pHealthComponent)
        {
            float _max = character.pHealthComponent.GetMaxStamina();
            if (_max > 0f) _staminaLeft = character.pHealthComponent.GetCurrentStamina() / _max;
        }

        Begin("expedition_end")
            .F("forest", _e.forest.ToString())
            .F("reason", _reason)
            .F("tutorial", _e.bTutorial)
            .F("retry", _e.bRetry)
            .F("sec", Round(_e.Total))
            .F("actSec", Round(_e.act))
            .F("idleSec", Round(_e.idle))
            .F("outSec", Round(_e.outside))
            .F("controlAt", Round(_e.activateAt))
            .F("staminaEmptyAt", Round(_e.staminaEmptyAt))
            .F("maxStamina", Round(_e.maxStamina))
            .F("staminaLeft", Round(_staminaLeft * 100.0) / 100.0)
            .F("trees", _e.trees)
            .FRaw("gems", "[" + _e.gems[1] + "," + _e.gems[2] + "," + _e.gems[3] + "]")
            .F("logs", _e.boxStart >= 0 && _boxEnd >= 0 ? _boxEnd - _e.boxStart : -1)
            .F("box", _boxEnd)
            .F("boxCap", _boxCap)
            .F("dashes", _e.dashes)
            .F("sporeBlasts", _e.sporeBlasts)
            .F("meteorShowers", _e.meteorShowers)
            .F("quakes", _e.quakes)
            .FRaw("loots", JsonStringArray(_e.loots))
            .End();
    }

    private void OnDungeonReady(DungeonReadySignal _signal)
    {
        EndTownVisit("depart");
        StartExpedition(_signal.forestType);
    }

    private void OnActivateCharacter(ActivateCharacterSignal _signal)
    {
        bPresentation = false;

        if (null == expedition || expedition.activateAt >= 0) return;

        expedition.activateAt = expedition.Total;
        expedition.boxStart = null != offroadContainer ? offroadContainer.currentItemCount : -1;

        if (null != character && null != character.pHealthComponent)
        {
            expedition.maxStamina = character.pHealthComponent.GetMaxStamina();
        }
    }

    private void OnStaminaEmpty(CharacterStaminaIsEmptySignal _signal)
    {
        if (null == expedition || expedition.staminaEmptyAt >= 0) return;
        expedition.staminaEmptyAt = expedition.Total;
    }

    private void OnGameEnd(GameEndSignal _signal)
    {
        string _reason = "unknown";

        if (null != inDungeonObjectManager)
        {
            switch (inDungeonObjectManager.RunEndState)
            {
                case ERunEndState.EndingByDeath: _reason = "exhausted"; break;
                case ERunEndState.EndingByReturn: _reason = "return"; break;
            }
        }

        EndExpedition(_reason);
    }

    private void OnRetryClicked(RetryButtonClickedSignal _signal) => bPendingRetry = true;

    private void OnGoToMainMenuRequested(GoToMainMenuRequestedSignal _signal)
    {
        EndExpedition("main_menu");
        EndTownVisit("main_menu");
    }

    private void OnCharacterSpawned(CharacterSpawnedSignal _signal) => SetCharacter(_signal.character);

    private void OnDashStateChanged()
    {
        if (null == dashState) return;

        int _charges = dashState.CurrentCharges;

        if (_charges < lastDashCharges && null != expedition) expedition.dashes += lastDashCharges - _charges;

        lastDashCharges = _charges;
    }

    private void OnTreeDead(TreeIsDeadSignal _signal)
    {
        if (null != expedition) expedition.trees++;
    }

    private void OnTreeGemTransformed(TreeGemTransformedSignal _signal)
    {
        if (null == expedition || null == _signal.treeObj) return;

        // 나무 하나는 드러난 가장 높은 단계로 한 번만 센다(PlayStatsTracker와 같은 기준).
        int _stage = _signal.treeObj.gemStage;
        if (_stage < 1 || _stage > 3) return;

        expedition.gems[_stage]++;
        if (_stage > 1 && expedition.gems[_stage - 1] > 0) expedition.gems[_stage - 1]--;
    }

    private void OnLootAcquired(LootType _loot)
    {
        if (null != expedition) expedition.loots.Add(_loot.ToString());

        Begin("loot_get").F("loot", _loot.ToString()).F("place", CurrentPlace()).End();
    }

    private void OnMeteorShowerStarted(float _duration)
    {
        if (null != expedition) expedition.meteorShowers++;
    }

    private void OnQuakeTriggered()
    {
        if (null != expedition) expedition.quakes++;
    }

    private void OnMoneyEarned(MoneyEarnedSignal _signal)
    {
        if (null != town) town.income += _signal.money;
    }

    private void OnItemAddedToLogContainer(ItemAddedToLogContainerSignal _signal)
    {
        if (null != town) town.sawmillIn++;
    }

    private void OnLogProcessorActiveState(LogItemProcessorActiveStateSignal _signal) => bSawmillBusy = _signal.state;

    private void OnPrestigeLevelIncreased(PrestigeLevelIncreasedSignal _signal)
    {
        Begin("prestige_up").F("lv", _signal.level).End();

        // 숲 해금은 같은 신호를 받는 EnvironmentSystem이 처리한다. 신호는 나중에 구독한 쪽부터 불리므로
        // 지금은 아직 반영 전이라, 다음 프레임에 비교한다.
        bPendingForestCheck = true;
    }

    private void OnAutoSaveRequested(AutoSaveRequestedSignal _signal)
    {
        if (AutoSaveReason.DepartToEnding == _signal.reason) Begin("ending_depart").F("prestige", GetPrestige()).End();
    }

    #endregion

    #region 연출 · 튜토리얼

    private void OnStartSkyProduction(StartSkyProductionSignal _signal) => BeginPresentation();
    private void OnTownArrivalControlUnlocked(TownArrivalControlUnlockedSignal _signal) => bPresentation = false;
    private void OnReturnToTownCameraDownEnded(ReturnToTownCameraDownEndedSignal _signal) => bPresentation = false;
    private void OnStudioLogoReveal(StudioLogoRevealSignal _signal) => BeginPresentation();
    private void OnTutorialIntroEnded(TutorialIntroEndedSignal _signal) => bPresentation = false;

    private void BeginPresentation()
    {
        bPresentation = true;
        presentationSince = Time.realtimeSinceStartup;
    }

    private void OnTutorialStepStarted(TutorialStepStartedSignal _signal) => Begin("tutorial").F("step", _signal.step.ToString()).F("phase", "start").End();
    private void OnTutorialStepCompleted(TutorialStepCompletedSignal _signal) => Begin("tutorial").F("step", _signal.step.ToString()).F("phase", "done").End();
    private void OnRegionGuideStarted(RegionGuideStartedSignal _signal) => Begin("region_guide").F("step", _signal.step.ToString()).F("phase", "start").End();
    private void OnRegionGuideCompleted(RegionGuideCompletedSignal _signal) => Begin("region_guide").F("step", _signal.step.ToString()).F("phase", "done").End();
    private void OnRegionGuideAborted(RegionGuideAbortedSignal _signal) => Begin("region_guide").F("step", _signal.step.ToString()).F("phase", "aborted").End();

    #endregion

    #region 게임 상태 읽기

    private long GetCoins() => null != inventoryManager ? inventoryManager.GetCurrentMoney() : -1;

    private int GetPrestige() => null != skillSystem && null != skillSystem.skillManager ? skillSystem.skillManager.GetCurrentPrestigeLevel() : -1;

    private static SkillType[] AllSkillTypes
    {
        get
        {
            if (null == allSkillTypes) allSkillTypes = (SkillType[])Enum.GetValues(typeof(SkillType));
            return allSkillTypes;
        }
    }

    private int SumTraitLevels()
    {
        if (null == skillSystem || null == skillSystem.skillManager) return -1;

        int _sum = 0;
        SkillType[] _types = AllSkillTypes;

        for (int i = 0; i < _types.Length; i++)
        {
            if (true == skillSystem.skillManager.IsApplied(_types[i], out int _level)) _sum += _level;
        }

        return _sum;
    }

    /// <summary>지금 돈으로 바로 살 수 있는 특성 수, 그리고 돈만 모자란 특성 중 가장 싼 값(-1이면 없음).</summary>
    private void CountAffordableTraits(out int _affordable, out long _cheapestNotAffordable)
    {
        _affordable = -1;
        _cheapestNotAffordable = -1;

        if (null == skillSystem || null == skillSystem.skillManager) return;

        SkillManager _skills = skillSystem.skillManager;
        SkillType[] _types = AllSkillTypes;
        _affordable = 0;

        for (int i = 0; i < _types.Length; i++)
        {
            AbilityLevelUpRejectReason _reason = _skills.CanApplySkill(_types[i]);

            if (AbilityLevelUpRejectReason.Pass == _reason)
            {
                _affordable++;
            }
            else if (AbilityLevelUpRejectReason.NotEnoughMoney == _reason)
            {
                long _cost = _skills.GetSkillInfo(_types[i]).nextCost;
                if (_cheapestNotAffordable < 0 || _cost < _cheapestNotAffordable) _cheapestNotAffordable = _cost;
            }
        }
    }

    private void CheckForestAccess(bool _bReport)
    {
        MapEnvironmentDatabase _db = densityManager.GetMapEnvironmentDatabase();
        if (null == _db.mapDatas) return;

        List<string> _newForests = null;

        for (int i = 0; i < _db.mapDatas.Count; i++)
        {
            var _forests = _db.mapDatas[i].forestDatas;
            if (null == _forests) continue;

            for (int j = 0; j < _forests.Count; j++)
            {
                if (false == _forests[j].bCanAccess) continue;
                if (false == accessibleForests.Add(_forests[j].forestType)) continue;

                if (true == _bReport)
                {
                    if (null == _newForests) _newForests = new List<string>();
                    _newForests.Add(_forests[j].forestType.ToString());
                }
            }
        }

        if (null != _newForests) Begin("forest_unlock").FRaw("forests", JsonStringArray(_newForests)).F("prestige", GetPrestige()).End();
    }

    private void LogSnapshot(string _ev)
    {
        StringBuilder _traits = new StringBuilder(256);
        _traits.Append('{');

        SkillType[] _types = AllSkillTypes;
        bool _bFirst = true;

        for (int i = 0; i < _types.Length; i++)
        {
            if (false == skillSystem.skillManager.IsApplied(_types[i], out int _level)) continue;

            if (false == _bFirst) _traits.Append(',');
            _bFirst = false;
            _traits.Append('"').Append(_types[i].ToString()).Append("\":").Append(_level);
        }

        _traits.Append('}');

        List<string> _forests = new List<string>();
        foreach (ForestType _f in accessibleForests) _forests.Add(_f.ToString());

        Begin(_ev)
            .F("prestige", GetPrestige())
            .F("coins", GetCoins())
            .FRaw("traits", _traits.ToString())
            .FRaw("forests", JsonStringArray(_forests))
            .End();
    }

    #endregion

    #region 파일

    private void LoadState()
    {
        state = null;

        try
        {
            if (File.Exists(statePath)) state = JsonUtility.FromJson<State>(File.ReadAllText(statePath, Utf8NoBom));
        }
        catch (Exception _e)
        {
            Debug.LogWarning("[Playtest] 상태 파일을 읽지 못해 새로 시작합니다: " + GamePaths.Redact(_e.Message));
        }

        if (null == state) state = new State();

        if (true == string.IsNullOrEmpty(state.testerId))
        {
            // 기기·계정과 무관한 무작위 값. 테스터 구분용일 뿐이다.
            state.testerId = Guid.NewGuid().ToString("N").Substring(0, 8);
        }
    }

    private void SaveState()
    {
        if (true == bWriteFailed || null == state) return;

        try
        {
            File.WriteAllText(statePath, JsonUtility.ToJson(state), Utf8NoBom);
        }
        catch (Exception _e)
        {
            ReportWriteFailure(_e);
        }
    }

    private void ReportWriteFailure(Exception _e)
    {
        if (true == bWriteFailed) return;

        bWriteFailed = true;
        Debug.LogWarning("[Playtest] 기록 파일을 쓰지 못해 이번 실행은 기록을 멈춥니다: " + GamePaths.Redact(_e.Message));
    }

    private PlaytestRecorder Begin(string _ev)
    {
        line.Clear();
        line.Append("{\"t\":\"").Append(DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)).Append('"');
        line.Append(",\"ses\":").Append(null != state ? state.sessionCount : 0);
        line.Append(",\"act\":").Append(Num(null != state ? state.act : 0));
        line.Append(",\"idle\":").Append(Num(null != state ? state.idle : 0));
        line.Append(",\"out\":").Append(Num(null != state ? state.outside : 0));
        line.Append(",\"ev\":\"").Append(_ev).Append('"');
        return this;
    }

    private PlaytestRecorder F(string _key, string _value)
    {
        line.Append(",\"").Append(_key).Append("\":");
        AppendJsonString(line, _value);
        return this;
    }

    private PlaytestRecorder F(string _key, long _value)
    {
        line.Append(",\"").Append(_key).Append("\":").Append(_value);
        return this;
    }

    private PlaytestRecorder F(string _key, double _value)
    {
        line.Append(",\"").Append(_key).Append("\":").Append(Num(_value));
        return this;
    }

    private PlaytestRecorder F(string _key, bool _value)
    {
        line.Append(",\"").Append(_key).Append("\":").Append(true == _value ? "true" : "false");
        return this;
    }

    private PlaytestRecorder FRaw(string _key, string _rawJson)
    {
        line.Append(",\"").Append(_key).Append("\":").Append(_rawJson);
        return this;
    }

    private void End()
    {
        line.Append("}\n");

        if (true == bWriteFailed) return;

        try
        {
            File.AppendAllText(logPath, line.ToString(), Utf8NoBom);
        }
        catch (Exception _e)
        {
            ReportWriteFailure(_e);
        }
    }

    private static double Round(double _v) => Math.Round(_v, 1);

    private static string Num(double _v) => Math.Round(_v, 2).ToString("0.##", CultureInfo.InvariantCulture);

    private static string JsonStringArray(List<string> _items)
    {
        StringBuilder _sb = new StringBuilder(16 + _items.Count * 16);
        _sb.Append('[');

        for (int i = 0; i < _items.Count; i++)
        {
            if (i > 0) _sb.Append(',');
            AppendJsonString(_sb, _items[i]);
        }

        _sb.Append(']');
        return _sb.ToString();
    }

    private static void AppendJsonString(StringBuilder _sb, string _value)
    {
        if (null == _value)
        {
            _sb.Append("null");
            return;
        }

        _sb.Append('"');

        for (int i = 0; i < _value.Length; i++)
        {
            char _c = _value[i];

            switch (_c)
            {
                case '"': _sb.Append("\\\""); break;
                case '\\': _sb.Append("\\\\"); break;
                case '\n': _sb.Append("\\n"); break;
                case '\r': _sb.Append("\\r"); break;
                case '\t': _sb.Append("\\t"); break;
                default:
                    if (_c < 0x20) _sb.Append("\\u").Append(((int)_c).ToString("x4"));
                    else _sb.Append(_c);
                    break;
            }
        }

        _sb.Append('"');
    }

    private static string BuildVariantName()
    {
#if BAOBAB_FULL_RELEASE
        return "full";
#else
        return "demo";
#endif
    }

    private static string StoreName()
    {
#if BAOBAB_STOVE
        return "stove";
#elif BAOBAB_ITCH
        return "itch";
#else
        return "steam";
#endif
    }

    #endregion
}
#endif
