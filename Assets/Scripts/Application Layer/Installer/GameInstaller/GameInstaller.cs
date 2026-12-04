using System;
using UnityEngine;

public class GameInstaller : MonoBehaviour
{
    // BootStrap이 SignalHub에 접근할 수 없으므로, MainMenu 커튼 롤백 시점을 plain event로 한 번 더 감싸 노출한다.
    public event Action TownIntroCurtainRollbackEvent;
    // Town/Dungeon → MainMenu 카메라 상승 시작 시점. Town/Dungeon 둘 중 활성화된 쪽만 실제로 발행한다.
    public event Action GoToMainMenuCurtainRevealEvent;

    //외부 의존성
    private InputManager inputManager;
    private IBootStrapProvider bootStrapProvider;
    private LocalizationManager localizationManager;
    private SaveManager saveManager;

    //내부 의존성
    private UnitSpawner unitSpawner;
    private CameraManager cameraManager;
    private SignalHub signalHub;
    private TeleportManager teleportManager;
    private UnitLogicManager unitLogicManager;
    private GameplayUIInstaller gameplayUIInstaller;
    private InventoryManager inventoryManager;
    private SkillDispatcher skillDispatcher;
    private SkillManager skillManager;
    private OffroadContainer offroadContainer;
    private SkyCameraProductionManager skyCameraProductionManager;
    private InDungeonResultManager inDungeonResultManager;
    private TutorialQuestIndicatorManager tutorialQuestIndicatorManager;

    //시스템 객체들
    private UnitSystem unitSystem;
    private TownSystem townSystem;
    private InDungeonSystem inDungeonSystem;
    private EnvironmentSystem environmentSystem;

    private SkillSystem skillSystem;
    private GameSystem gameSystem;
    private TutorialSystem tutorialSystem;
    private RegionGuideSystem regionGuideSystem;

    [Header("Roguelike")]
    [Tooltip("로그라이크 세션에서만 생성된다. 본편 세션에서는 쓰이지 않는다.")]
    [SerializeField] private RoguelikeSystem roguelikeSystemPrefab;
    private RoguelikeSystem roguelikeSystem;

    // 지금 씬이 마을인지. 마을에서 프레스티지로 대시 단계가 바뀌면 바로 반영한다(LootGrowthTierChanged).
    private bool bTownScene = false;

    public void Initialize(IBootStrapProvider _bootStrapProvider, InputManager _inputManager, LocalizationManager _localizeManager, SaveManager _saveManager)
    {
        DontDestroyOnLoad(gameObject);

        unitSystem = new UnitSystem();
        signalHub = new SignalHub();
        skillSystem = new SkillSystem();
        gameSystem = new GameSystem();
        tutorialSystem = new TutorialSystem();
        regionGuideSystem = new RegionGuideSystem();

        inputManager = _inputManager;
        bootStrapProvider = _bootStrapProvider;
        localizationManager = _localizeManager;
        saveManager = _saveManager;

        unitSpawner = GetComponentInChildren<UnitSpawner>();
        cameraManager = GetComponent<CameraManager>();
        teleportManager = GetComponent<TeleportManager>();
        unitLogicManager = GetComponentInChildren<UnitLogicManager>();
        townSystem = GetComponentInChildren<TownSystem>();
        inDungeonSystem = GetComponentInChildren<InDungeonSystem>();
        environmentSystem = GetComponentInChildren<EnvironmentSystem>();
        gameplayUIInstaller = GetComponentInChildren<GameplayUIInstaller>();
        inventoryManager = GetComponentInChildren<InventoryManager>();
        skillManager = GetComponentInChildren<SkillManager>();
        skillDispatcher = GetComponentInChildren<SkillDispatcher>();
        offroadContainer = GetComponentInChildren<OffroadContainer>();
        skyCameraProductionManager = GetComponentInChildren<SkyCameraProductionManager>();
        inDungeonResultManager = GetComponentInChildren<InDungeonResultManager>();
        tutorialQuestIndicatorManager = GetComponentInChildren<TutorialQuestIndicatorManager>(true);

        inDungeonResultManager.Initialize();
        skyCameraProductionManager.Initialize();
        unitLogicManager.Initialize(inputManager);
        environmentSystem.Initialize(signalHub, unitLogicManager);
        cameraManager.Initialize(signalHub, inputManager);
        unitSpawner.Initialize(inputManager, environmentSystem);
        teleportManager.Initialize(signalHub, bootStrapProvider, inputManager);
        inventoryManager.Initialize();
        offroadContainer.Initialize(inventoryManager, inputManager);
        townSystem.Initialize(signalHub, environmentSystem, inputManager, inventoryManager, offroadContainer, skyCameraProductionManager);
        inDungeonSystem.Initialize(signalHub, environmentSystem, inventoryManager, inputManager, inventoryManager, offroadContainer
        , skyCameraProductionManager, inDungeonResultManager);
        skillManager.Initialize(inventoryManager);
        gameplayUIInstaller.Initialize(bootStrapProvider, signalHub, inputManager, inventoryManager, inDungeonSystem.inDungeonObjectManager,
        townSystem.logProcessingManager.logContainer, townSystem.logProcessingManager, skillManager, townSystem.logProcessingManager.shopNPC,
        inventoryManager, localizationManager, environmentSystem.densityManager, environmentSystem.weatherManager, environmentSystem.timeController,
        offroadContainer, inDungeonSystem.inDungeonResultManager);

        skillDispatcher.Initialize(signalHub,
         inventoryManager,
          townSystem.logProcessingManager.logContainer,
           townSystem.logProcessingManager,
        townSystem.logProcessingManager,
         environmentSystem.densityManager,
          inDungeonSystem.inDungeonObjectManager.itemManager.carrrotItemController,
           townSystem.townObjectManager,
            townSystem.logProcessingManager,
             inDungeonSystem.inDungeonObjectManager.itemManager.logItemController,
             offroadContainer,
             inDungeonSystem.inDungeonObjectManager,
             inDungeonSystem.inDungeonUnitSpawner,
             townSystem.townUnitSpawner,
             townSystem.blastFurnaceManager);

        unitSystem.Initialize(signalHub, unitSpawner, unitLogicManager, inventoryManager, offroadContainer, inDungeonSystem.inDungeonResultManager,
        environmentSystem);
        skillSystem.Initialize(signalHub, skillManager, skillDispatcher);
        tutorialSystem.Initialize(signalHub, inventoryManager);
        regionGuideSystem.Initialize(signalHub);

        // 튜토리얼 퀘스트 목표 오브젝트 위에 뜨는 화살표 인디케이터. 대상(차량/보관함 등)은 런타임에
        // 생성되므로 참조가 아니라 매니저를 넘겨 퀘스트가 시작될 때마다 현재 오브젝트를 찾아가게 한다.
        tutorialQuestIndicatorManager?.Initialize(signalHub, offroadContainer,
            inDungeonSystem.inDungeonObjectManager, townSystem.townObjectManager,
            townSystem.logProcessingManager, townSystem.tentManager);

        _saveManager.Initialize(signalHub, tutorialSystem, regionGuideSystem, skillSystem, inventoryManager, townSystem.logProcessingManager,
        environmentSystem.densityManager, inDungeonSystem.inDungeonObjectManager, townSystem.townObjectManager, offroadContainer,
        townSystem.townUnitSpawner, townSystem.blastFurnaceManager);

        // 로그라이크 세션이면 캐릭터 생성(CharacterSpawnedSignal) 전에 만들어 둔다. 본편 세션은 이 분기를 타지 않는다.
        if (GameModeContext.IsRoguelike)
        {
            CreateRoguelikeSystem();
        }

        unitSystem.CreateCharacter();
        environmentSystem.DI(environmentSystem, townSystem.townObjectManager, inDungeonSystem.inDungeonObjectManager,
        inDungeonSystem.inDungeonUnitSpawner, townSystem.townUnitSpawner);

        gameSystem.Initialize(inDungeonSystem, townSystem);

        BindEvents();
    }

    public void LoadGame()
    {
        saveManager.LoadGameData();
        townSystem.SetEndingSeen(saveManager.bEndingSeen);

        // 엔딩 도전과제는 엔딩 출발 순간 한 번만 시도되고, 그 뒤로는 CanStartEnding이 막혀 다시 기회가 없다.
        // 엔딩 시청 기록은 출발 순간 세이브에 남으므로, 그때 해금이 실패했으면(스팀 미실행·통계 미수신·서버 저장 실패)
        // 이어하기로 이 세이브를 불러올 때 다시 시도한다. 이미 해금됐으면 아무 일도 없다.
        if (true == saveManager.bEndingSeen)
        {
            SteamAchievementService.Unlock(AchievementID.EndingStarted);
        }

        // 씨앗 획득 도전과제도 획득 순간에 해금이 실패했거나(스팀 미실행 등) 도전과제 도입 전에 얻은 세이브라면
        // 이어하기 때 다시 시도한다. 제재소 3개 도전과제는 로드가 부르는 ActiveLineCountChangedEvent(TownSystem)에서 처리된다.
        if (false == GameModeContext.IsRoguelike)
        {
            InDungeonObjectManager _dungeonObjects = inDungeonSystem.inDungeonObjectManager;
            if (true == _dungeonObjects.bHasAcquiredLostAndFoundBox) SteamAchievementService.UnlockSeed(LootType.LostAndFoundBox);
            if (true == _dungeonObjects.bHasAcquiredSporePotion) SteamAchievementService.UnlockSeed(LootType.SporePotion);
            if (true == _dungeonObjects.bHasAcquiredStarCompass) SteamAchievementService.UnlockSeed(LootType.StarCompass);
            if (true == _dungeonObjects.bHasAcquiredObsidianCharm) SteamAchievementService.UnlockSeed(LootType.ObsidianCharm);
        }

        // 세이브 로드가 소지금을 덮어쓰므로, 캐릭터 프리팹의 디버그 소지금은 로드 후 한 번 더 적용해야 한다.
        unitSystem.ApplyDebugStartMoney();
        PublishRelicSkillHudState(false, false);
        gameplayUIInstaller.Refresh();
    }

    public void SetupGameInstaller(SceneChangeData _sceneChangeData)
    {
        // 씬 전환마다(던전 재도전 포함) 충돌 풀 사용량을 남긴다. 타운을 거치지 않는 재도전 경로에서는
        // CollisionSystem.ClearAll()이 호출되지 않으므로, 슬롯이 새고 있다면 이 값이 계속 커진다.
        CollisionSystem.Instance?.LogPoolUsage($"SetupGameInstaller({_sceneChangeData.currentScene})");

        cameraManager.ResetCamera();

        // 성장형 전리품 단계가 지금 프레스티지 레벨을 보도록 맞춘다(세이브 로드 직후 포함).
        inDungeonSystem.inDungeonObjectManager.SyncPrestigeLevel(skillManager.GetCurrentPrestigeLevel());

        bTownScene = _sceneChangeData.currentScene != SceneType.Roguelike && _sceneChangeData.currentScene != SceneType.DungeonScene;

        if (_sceneChangeData.currentScene == SceneType.Roguelike)
        {
            // 로그라이크: 던전 원정 흐름(InDungeonSystem)과 마을 흐름(TownSystem)을 모두 타지 않고
            // RoguelikeSystem이 필드·웨이브를 직접 돌린다. 마을 도착 자동저장도 없다.
            gameplayUIInstaller.SetupCanvas();
            unitSystem.SetWhereIsCharacter(true);
            // 대시는 본편 전리품("원목 보험 증서") 효과라 로그라이크에서는 쓰지 않는다.
            unitSystem.SetDashTier(0);
            PublishRelicSkillHudState(true, false);
            roguelikeSystem?.StartSession();
        }
        else if (_sceneChangeData.currentScene == SceneType.DungeonScene)
        {
            environmentSystem.SetupForMapType(_sceneChangeData.forestType, _sceneChangeData.mapType);
            inDungeonSystem.StartDungeonSystem(_sceneChangeData);
            gameplayUIInstaller.SetupCanvas();
            unitSystem.SetWhereIsCharacter(true);

            // 대시는 "원목 보험 증서" 전리품 효과다. 영구 획득 여부와 프레스티지 성장 단계로 켠다(0이면 미보유).
            // 원정 도중 얻거나 단계가 오르면 여기서, 즉 다음 숲 방문(재도전 포함)부터 적용된다.
            unitSystem.SetDashTier(inDungeonSystem.inDungeonObjectManager.GetLootGrowthTier(LootType.LostAndFoundBox));
            PublishRelicSkillHudState(false, true);
        }
        else
        {
            environmentSystem.SetupForTownMap();
            inDungeonSystem.ClearInDungeonSystem();
            townSystem.StartTownSystem(_sceneChangeData);
            townSystem.lootPillarManager?.SpawnAcquiredPillars(inDungeonSystem.inDungeonObjectManager);
            townSystem.ApplyLootPillarColliderState(inDungeonSystem.inDungeonObjectManager);
            // Town 초기화(그리드 생성, NPC 스폰)가 끝난 뒤에만 구름이 걷히도록 여기서 명시적으로 트리거한다.
            inDungeonSystem.NotifyTownSystemReady();
            unitSystem.SetWhereIsCharacter(false);
            // 마을에서도 던전과 같은 기준(영구 획득 여부·프레스티지 성장 단계)으로 대시를 켠다.
            unitSystem.SetDashTier(inDungeonSystem.inDungeonObjectManager.GetLootGrowthTier(LootType.LostAndFoundBox));
            PublishRelicSkillHudState(false, false);

            // 마을 도착(최초 진입/이어하기 포함) 시점 자동저장.
            signalHub.Publish(new AutoSaveRequestedSignal(AutoSaveReason.ArriveTown));
        }
    }

    // 해제 순서는 기존과 동일하다. 달라진 건 "한 단계가 예외로 실패해도 나머지 단계와 Destroy가
    // 반드시 실행된다"는 점뿐이다. 예전엔 앞 단계에서 예외가 나면 뒤쪽 시스템이 시그널 구독을 남긴 채
    // 좀비로 남고, 호출자(BootStrap.TransitionToScene)의 씬 로드까지 도달하지 못했다.
    public void Release()
    {
        // 로그라이크 세션에서만 존재한다. 나무 매니저·캐릭터를 쓰므로 그것들보다 먼저 정리한다.
        if (null != roguelikeSystem)
        {
            SafeRelease("roguelikeSystem", ReleaseRoguelikeSystem);
        }

        SafeRelease("unitSystem", () => unitSystem.Release());
        SafeRelease("cameraManager", () => cameraManager.Release());
        SafeRelease("teleportManager", () => teleportManager.Release());
        SafeRelease("townSystem", () => townSystem.Release());
        SafeRelease("inDungeonSystem", () => inDungeonSystem.Release());
        SafeRelease("environmentSystem", () => environmentSystem.Release());
        SafeRelease("gameplayUIInstaller", () => gameplayUIInstaller.Release());
        SafeRelease("skillSystem", () => skillSystem.Release());
        SafeRelease("skillDispatcher", () => skillDispatcher.Release());
        SafeRelease("saveManager", () => saveManager.Release());
        SafeRelease("gameSystem", () => gameSystem.Release());
        SafeRelease("tutorialSystem", () => tutorialSystem.Release());
        SafeRelease("regionGuideSystem", () => regionGuideSystem.Release());
        SafeRelease("tutorialQuestIndicatorManager", () => tutorialQuestIndicatorManager?.Release());

        SafeRelease("ReleaseEvents", ReleaseEvents);
        Destroy(gameObject);
    }

    /// <summary>
    /// 해제 단계 하나를 예외로부터 격리한다. 실패하면 어느 단계였는지 에러 로그로 남기고 다음 단계로 넘어간다.
    /// (Debug.LogError는 Sentry가 스택과 함께 자동 수집하므로 별도 전송 코드가 필요 없다)
    /// </summary>
    private void SafeRelease(string _stepName, Action _step)
    {
        // 멈춤(무한 루프/블로킹) 지점을 특정하기 위한 진입 흔적.
        // 에디터가 먹통이 됐을 때 Editor.log에 마지막으로 남은 이 로그가 곧 범인 단계다.
        // 씬 전환당 한 번씩만 찍히므로 로그 부담은 없다.
        Debug.Log($"[GameInstaller] Release 단계 진입: {_stepName}");
        System.Diagnostics.Stopwatch _sw = System.Diagnostics.Stopwatch.StartNew();

        try
        {
            _step();
        }
        catch (Exception e)
        {
            Debug.LogError($"[GameInstaller] Release 단계 '{_stepName}'에서 예외가 발생했습니다. 나머지 해제는 계속 진행합니다.");
            Debug.LogException(e);
        }

        // 정상 종료라도 오래 걸린 단계는 남긴다. 멈춘 게 아니라 느린 경우를 잡기 위해서다.
        if (_sw.ElapsedMilliseconds >= 50)
        {
            Debug.LogWarning($"[GameInstaller] Release 단계 '{_stepName}'가 {_sw.ElapsedMilliseconds}ms 걸렸습니다.");
        }
    }

    private void Awake()
    {

    }

    private void OnDestroy()
    {

    }

    private void SaveGame()
    {
        saveManager.SaveGameData();
    }

    private void PublishRelicSkillHudState(bool _bForceHide, bool _bDungeonRun)
    {
        if (null == signalHub || null == inDungeonSystem || null == inDungeonSystem.inDungeonObjectManager)
            return;

        InDungeonObjectManager _objMgr = inDungeonSystem.inDungeonObjectManager;
        bool _bMeteor = false == _bForceHide && (true == _bDungeonRun ? _objMgr.IsMeteorShowerActiveThisRun : _objMgr.bHasAcquiredStarCompass);
        bool _bQuake = false == _bForceHide && (true == _bDungeonRun ? _objMgr.IsQuakeActiveThisRun : _objMgr.bHasAcquiredObsidianCharm);

        // 스택은 원정이 끝나도 유지되므로 마을·던전에서는 지금 스택을 보낸다(로그라이크는 숨기므로 지금처럼 0).
        int _meteorStack = true == _bForceHide ? 0 : _objMgr.MeteorShowerStack;
        int _quakeStack = true == _bForceHide ? 0 : _objMgr.QuakeStack;

        signalHub.Publish(RelicSkillHudSignal.SetCharge(ERelicSkillHudId.MeteorShower, _bMeteor, _meteorStack, _objMgr.MeteorShowerMaxStack));
        signalHub.Publish(RelicSkillHudSignal.SetCharge(ERelicSkillHudId.Earthquake, _bQuake, _quakeStack, _objMgr.QuakeMaxStack));
    }

    private void BindEvents()
    {
        gameplayUIInstaller.SaveGameEvent -= SaveGame;
        gameplayUIInstaller.SaveGameEvent += SaveGame;

        townSystem.MainMenuCurtainRollbackEvent -= TownIntroCurtainRollback;
        townSystem.MainMenuCurtainRollbackEvent += TownIntroCurtainRollback;

        townSystem.GoToMainMenuCurtainRevealEvent -= GoToMainMenuCurtainReveal;
        townSystem.GoToMainMenuCurtainRevealEvent += GoToMainMenuCurtainReveal;

        inDungeonSystem.GoToMainMenuCurtainRevealEvent -= GoToMainMenuCurtainReveal;
        inDungeonSystem.GoToMainMenuCurtainRevealEvent += GoToMainMenuCurtainReveal;

        inDungeonSystem.inDungeonObjectManager.LootGrowthTierChangedEvent -= LootGrowthTierChanged;
        inDungeonSystem.inDungeonObjectManager.LootGrowthTierChangedEvent += LootGrowthTierChanged;

        townSystem.EndingStartedEvent -= EndingStarted;
        townSystem.EndingStartedEvent += EndingStarted;

        townSystem.EndingDepartedEvent -= EndingDeparted;
        townSystem.EndingDepartedEvent += EndingDeparted;
    }

    // 엔딩 시작(탑승 순간). 엔딩을 본 것으로 기록하고, 모든 특성이 최대 레벨이면 로그라이크를 해금한 뒤 저장한다.
    // 엔딩 도중 게임을 꺼도 본 것으로 남는다.
    private void EndingStarted()
    {
        EndingContext.bShowRoguelikeUnlockMessage = saveManager.MarkEndingSeen(skillManager.AreAllSkillsMaxed());
        townSystem.SetEndingSeen(true);
    }

    private void EndingDeparted()
    {
        // 엔딩 마지막 기록 화면에 띄울 누적 기록(떠나기 직전 자동저장과 같은 값).
        EndingContext.playStats = PlayStatsTracker.Snapshot();
        bootStrapProvider.GoToEndingScene();
    }

    private void ReleaseEvents()
    {
        gameplayUIInstaller.SaveGameEvent -= SaveGame;
        townSystem.MainMenuCurtainRollbackEvent -= TownIntroCurtainRollback;
        townSystem.GoToMainMenuCurtainRevealEvent -= GoToMainMenuCurtainReveal;
        inDungeonSystem.GoToMainMenuCurtainRevealEvent -= GoToMainMenuCurtainReveal;
        inDungeonSystem.inDungeonObjectManager.LootGrowthTierChangedEvent -= LootGrowthTierChanged;
        townSystem.EndingStartedEvent -= EndingStarted;
        townSystem.EndingDepartedEvent -= EndingDeparted;
    }

    // 마을(특성 창)에서 프레스티지가 올라 대시 전리품 단계가 바뀌면 다음 씬 진입을 기다리지 않고 바로 적용한다.
    // 던전은 들어갈 때 단계를 다시 읽으므로(SetupGameInstaller) 여기서는 마을만 맡는다.
    private void LootGrowthTierChanged(LootType _lootType, int _tier)
    {
        if (LootType.LostAndFoundBox != _lootType || false == bTownScene) return;

        unitSystem.SetDashTier(_tier);
    }

    private void CreateRoguelikeSystem()
    {
        if (null == roguelikeSystemPrefab)
        {
            Debug.LogError("[GameInstaller] roguelikeSystemPrefab이 비어 있어 로그라이크 모드를 시작할 수 없습니다.");
            return;
        }

        roguelikeSystem = Instantiate(roguelikeSystemPrefab, transform);
        roguelikeSystem.Initialize(signalHub, inputManager, environmentSystem, inDungeonSystem.inDungeonObjectManager,
            unitLogicManager, townSystem, gameplayUIInstaller, skyCameraProductionManager);

        roguelikeSystem.GoToMainMenuCurtainRevealEvent -= GoToMainMenuCurtainReveal;
        roguelikeSystem.GoToMainMenuCurtainRevealEvent += GoToMainMenuCurtainReveal;
    }

    private void ReleaseRoguelikeSystem()
    {
        roguelikeSystem.GoToMainMenuCurtainRevealEvent -= GoToMainMenuCurtainReveal;
        roguelikeSystem.Release();
        roguelikeSystem = null;
    }

    private void TownIntroCurtainRollback()
    {
        TownIntroCurtainRollbackEvent?.Invoke();
    }

    private void GoToMainMenuCurtainReveal()
    {
        GoToMainMenuCurtainRevealEvent?.Invoke();
    }
}
