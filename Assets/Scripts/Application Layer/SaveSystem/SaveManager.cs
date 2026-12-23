using UnityEngine;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.IO;

/// <summary>
/// 메인 메뉴가 세이브 파일 상태를 확인하는 과정의 진행 상태입니다. UI는 이 값만 보고 그리면 됩니다.
/// </summary>
public enum ESaveCheckState
{
    /// <summary>아직 확인을 시작하지 않았습니다.</summary>
    NotStarted,

    /// <summary>확인 중입니다. 이 동안 메인 메뉴 상호작용을 막아야 합니다.</summary>
    Checking,

    /// <summary>결론이 났습니다. 세이브가 있든 없든 메인 메뉴를 평소대로 진행하면 됩니다.</summary>
    Ready,

    /// <summary>
    /// 제한 시간 안에 결론을 내지 못했습니다. 파일은 있는데 계속 읽지 못하는 상태입니다.
    /// "다시 시도 / 기존 세이브 포기하고 새로 시작 / 종료"만 제시해야 합니다.
    /// 평소의 새로하기 버튼을 열어두면 유저가 멀쩡한 세이브를 스스로 지웁니다.
    /// </summary>
    Failed
}

public class SaveManager : MonoBehaviour, IMainMenuSaveSystem, ISaveCheckSystem
{
    private BootStrap bootstrap;
    private bool bBootstrapLookupFailed;
    private SignalHub signalHub;
    private TutorialSystem tutorialSystem;
    private RegionGuideSystem regionGuideSystem;
    private SkillSystem skillSystem;
    private Character character;
    private InventoryManager inventoryManager;
    private LogProcessingManager logProcessingManager;
    private BlastFurnaceManager blastFurnaceManager;
    private DensityManager densityManager;
    private InDungeonObjectManager inDungeonObjectManager;
    private TownObjectManager townObjectManager;
    private OffroadContainer offroadContainer;
    private TownUnitSpawner townUnitSpawner;

    // // 내부 의존성 및 설정
    // 암호화 키 (보안을 위해 실제 서비스 시에는 더 안전한 방식으로 관리 권장)
    private readonly byte[] encryptionKey = Encoding.UTF8.GetBytes("BaobabProjectKey2026!@#$01234567"); // 32바이트 (AES-256)
    private readonly byte[] encryptionIV = Encoding.UTF8.GetBytes("BaobabIV_2026!@#"); // 16바이트

    // GC Alloc 최적화를 위한 캐싱된 세이브 데이터 객체
    private GameSaveData cachedSaveData = new GameSaveData();

    // 엔딩 진행 상태. 불러오기/새로하기 때 갱신되고 저장 때마다 그대로 기록된다.
    public bool bEndingSeen { get; private set; }

    // 플레이 시간에 한 프레임으로 더하는 최대 초(절전 · 멈춤 뒤 한꺼번에 들어오는 시간을 막는다).
    private const float MAX_PLAY_SECONDS_PER_FRAME = 0.5f;

    // 이어하기 가능 여부(HasSaveData) 판정 캐시. 판정에 복호화+파싱이 필요해졌고 UI가 버튼 상태를
    // 갱신할 때마다 여러 번 물어보므로, 세이브 파일이 그대로면 직전 결과를 재사용한다.
    private string cachedSaveStateKey;
    private bool bCachedHasUsableSave;

    // 다른 변형(정식) 세이브 보존을 세션당 한 번만 시도하기 위한 플래그. (아래 PreserveForeignSaveOnce 참고)
    private bool bForeignSavePreserveChecked;

    // 세이브 파일이 디스크에 있는데 읽지 못해 로드를 포기했을 때 켜진다. 이 세션 동안 저장을 막는다.
    // (LoadGameData의 설명 참고. "새로하기"로 세이브를 지우면 지킬 것이 없어지므로 함께 풀린다)
    private bool bSaveBlockedByUnreadableSave;

    // 불러온 세이브의 새 게임+ 표시가 출발 때 정한 모드(=이미 고른 특성 데이터 세트)와 다를 때 켜진다.
    // 그대로 저장하면 세이브의 회차 표시가 바뀌고 다른 특성 데이터 기준의 스킬 기록이 섞이므로 이 세션 동안 저장을 막는다.
    // 다음 불러오기(이어하기)나 새로하기에서 풀린다.
    private bool bSaveBlockedByModeMismatch;

    // 저장이 막힌 사실을 자동저장마다 반복해서 찍지 않기 위한 플래그.
    private bool bReportedSaveBlock;

    // 위 차단을 LoadGameData가 "읽지 못해서" 건 것인지. 같은 세션에서 나중에 이어하기가 세이브를 정상으로
    // 읽어 적용하면 지킬 파일이 이미 메모리에 올라온 것이므로 이 경우에만 차단을 푼다.
    // (다른 곳에서 일부러 건 차단은 건드리지 않는다)
    private bool bSaveBlockSetByUnreadableLoad;

    /// <summary>
    /// 포커스 상실 저장이 마지막으로 돈 시각입니다. (Time.unscaledTime)
    ///
    /// 이 값만으로 판단하는 것은 의도적입니다. SaveGameData 전체의 마지막 저장 시각을 쓰면
    /// 기존 저장 경로에 필드 갱신을 끼워 넣어야 하는데, 그 경로는 이미 검증된 코드라
    /// 건드리지 않는 편이 낫습니다. 체크포인트 저장 직후 alt-tab 하면 한 번 더 저장되지만
    /// 그건 무해합니다.
    /// </summary>
    private float lastFocusSaveTime = float.NegativeInfinity;

    /// <summary>
    /// 포커스 상실 저장의 최소 간격입니다. alt-tab을 반복해도 디스크 쓰기가 몰리지 않게 합니다.
    /// </summary>
    private const float FOCUS_SAVE_MIN_INTERVAL_SECONDS = 5f;

    // // 메인 메뉴 세이브 확인
    // 파일이 잠겨 있어도 대개 몇 초 안에 풀린다(백신 스캔, 런처의 클라우드 복원 직후 등).
    // SafeFileIO의 동기 재시도는 0.5초 만에 포기하는데, 그건 파일이 나빠서가 아니라 그 이상 멈추면
    // 유저에게 프리즈로 보이기 때문이다. "확인 중" 화면을 띄울 수 있으면 훨씬 오래 기다려도 되고,
    // 그만큼 실패 자체가 줄어든다. 그러려면 시도 사이에 프레임을 넘겨야 하므로 코루틴으로 돈다.
    private const float SAVE_CHECK_TIMEOUT_SECONDS = 8f;
    private const float SAVE_CHECK_INTERVAL_SECONDS = 0.25f;

    private ESaveCheckState saveCheckState = ESaveCheckState.NotStarted;
    private float saveCheckElapsedSeconds;

    /// <summary>메인 메뉴 세이브 확인의 진행 상태입니다.</summary>
    public ESaveCheckState SaveCheckState => saveCheckState;

    /// <summary>
    /// 확인을 시작한 뒤 흐른 시간입니다.
    /// "0.3초를 넘길 때만 확인 중 화면을 띄운다" 같은 판단에 씁니다. 대부분은 첫 시도에 끝나므로
    /// 그대로 띄우면 화면이 한 프레임 깜빡였다 사라집니다.
    /// </summary>
    public float SaveCheckElapsedSeconds => saveCheckElapsedSeconds;

    private void Awake()
    {
        bootstrap = GetComponent<BootStrap>();
    }

    public void Initialize(SignalHub _signalHub, TutorialSystem _tutorialSystem, RegionGuideSystem _regionGuideSystem, SkillSystem _skillSystem, InventoryManager _inventoryManager, LogProcessingManager _logProcessingManager,
    DensityManager _densityManager, InDungeonObjectManager _inDungeonObjectManager,TownObjectManager _townObjectManager, OffroadContainer _offroadContainer,
    TownUnitSpawner _townUnitSpawner, BlastFurnaceManager _blastFurnaceManager)
    {
        blastFurnaceManager = _blastFurnaceManager;
        signalHub = _signalHub;
        tutorialSystem = _tutorialSystem;
        regionGuideSystem = _regionGuideSystem;
        inDungeonObjectManager = _inDungeonObjectManager;
        densityManager = _densityManager;
        skillSystem = _skillSystem;
        inventoryManager = _inventoryManager;
        logProcessingManager = _logProcessingManager;
        townObjectManager = _townObjectManager;
        offroadContainer = _offroadContainer;
        townUnitSpawner = _townUnitSpawner;

        SubscribeSignals();

        PlaytestLog.Attach(this, _signalHub, _skillSystem, _inventoryManager, _densityManager, _inDungeonObjectManager, _tutorialSystem, _offroadContainer); // PLAYTEST
    }

    public void Release()
    {
        UnSubscribeSignals();

        PlaytestLog.Detach(); // PLAYTEST
    }

    private void SubscribeSignals()
    {
        signalHub.Subscribe<CharacterSpawnedSignal>(CharacterSpawned);
        signalHub.Subscribe<AutoSaveRequestedSignal>(AutoSaveRequested);
    }

    private void UnSubscribeSignals()
    {
        signalHub.UnSubscribe<CharacterSpawnedSignal>(CharacterSpawned);
        signalHub.UnSubscribe<AutoSaveRequestedSignal>(AutoSaveRequested);
    }

    public void CharacterSpawned(CharacterSpawnedSignal _signal)
    {
        character = _signal.character;
    }

    // 마을 도착 / 숲 출발 시점에 발행되는 자동저장 요청. (게임 종료 시 자동저장은 OnApplicationQuit에서 별도 처리)
    private void AutoSaveRequested(AutoSaveRequestedSignal _signal)
    {
        if (false == IsAutoSaveEnabled())
        {
            Debug.Log($"[SaveManager] Auto save skipped ({_signal.reason}) - auto save is disabled on BootStrap. Press F4 to save manually.");
            return;
        }

        Debug.Log($"[SaveManager] Auto save triggered ({_signal.reason})");
        SaveGameData();
    }

    // 런타임 도중 게임이 종료되면(Alt+F4, 인게임 종료 등 OnApplicationQuit이 호출되는 정상 종료 경로) 마지막 상태를 보존한다.
    // 작업 관리자 강제 종료/크래시/정전처럼 OnApplicationQuit 자체가 호출되지 않는 경우는 이 훅으로 막을 수 없다.
    // saveManager는 BootStrap(DontDestroyOnLoad)에 붙어있는 영구 싱글톤이라 MainMenu로 돌아가도 파괴되지 않으며,
    // 세션 없이(메인메뉴에서) 종료해도 이 메서드는 매번 호출된다. 이때 SaveGameData()가 조용히 아무 일도
    // 하지 않는 건, GameInstaller가 파괴되며 character(MonoBehaviour)가 유니티의 파괴된-오브젝트 null 비교
    // 규칙에 의해 "character == null"로 평가되어 위쪽 가드에서 걸러지기 때문이다(세션 밖이라 호출 자체가
    // 안 되는 게 아님). character를 유니티 오브젝트가 아닌 형태로 바꾸거나 Release()에서 필드를 명시적으로
    // 비우게 되면 이 안전장치가 사라지므로 주의.
    private void OnApplicationQuit()
    {
        if (null == bootstrap)
        {
            bootstrap = GetComponent<BootStrap>();
        }

        if (null != bootstrap && SceneType.DungeonScene == bootstrap.CurrentSceneType)
        {
            Debug.Log("[SaveManager] Currently in DungeonScene; skipping auto-save on ApplicationQuit.");
            return;
        }

        if (false == IsAutoSaveEnabled())
        {
            Debug.Log("[SaveManager] Auto save skipped (ApplicationQuit) - auto save is disabled on BootStrap.");
            return;
        }

        Debug.Log("[SaveManager] Auto save triggered (ApplicationQuit)");
        SaveGameData();
    }

    /// <summary>
    /// 창이 포커스를 잃을 때 저장합니다. (alt-tab, 런처가 앞으로 나옴, 창 최소화 등)
    ///
    /// [왜 필요한가 - 스토브 클라우드]
    /// STOVE 클라우드 세이빙은 런처가 세이브 폴더를 통째로 동기화하는 방식입니다. 런처가 언제
    /// 업로드하는지(프로세스 종료를 기다리는지)는 공개 문서에 없어서 확정할 수 없었습니다.
    /// 만약 OnApplicationQuit의 저장보다 먼저 업로드가 일어나면 그 직전 진행이 클라우드에
    /// 반영되지 않습니다.
    ///
    /// 창을 벗어나는 시점에 이미 저장되어 있으면 그 경합 자체가 의미를 잃습니다. 런처가 언제
    /// 읽든 최신 파일을 보게 됩니다.
    ///
    /// [노출 범위가 좁은 이유]
    /// 던전에서는 SaveGameData가 원래 저장하지 않습니다(아래 가드). 그래서 실제로 이 훅이
    /// 지켜주는 것은 <b>마을에서 ArriveTown 자동저장 이후에 한 행동</b>(판매·업그레이드·정리)입니다.
    /// 던전 진행은 애초에 종료 저장 대상이 아니라 경합할 것도 없습니다.
    ///
    /// [기존 동작에 영향이 없는 이유]
    /// 저장 경로를 새로 만들지 않고 기존 SaveGameData()를 그대로 부릅니다. 던전/튜토리얼/
    /// character null/저장 차단 가드가 모두 그대로 적용되고, 쓰는 내용도 다른 자동저장과 같습니다.
    /// SaveGameData는 런타임 상태를 바꾸지 않습니다(AppendTransitToSaveData 계열은 세이브
    /// 데이터에만 정산하고 라이브 상태는 건드리지 않습니다). 즉 "저장이 일어날 수 있는 시점"만
    /// 늘어나고 저장 결과는 달라지지 않습니다.
    ///
    /// [막지 못하는 것]
    /// 포커스 이벤트 없이 프로세스가 죽는 경우(작업 관리자 강제 종료, 크래시, 정전)는 그대로
    /// 못 막습니다. OnApplicationQuit과 같은 한계입니다.
    /// </summary>
    private void OnApplicationFocus(bool _hasFocus)
    {
        // 포커스를 얻을 때는 할 일이 없다. (에디터/빌드 모두 시작 시 true로 한 번 불린다)
        if (true == _hasFocus) return;

        // alt-tab을 반복해도 디스크 쓰기가 몰리지 않게 한다.
        if (Time.unscaledTime - lastFocusSaveTime < FOCUS_SAVE_MIN_INTERVAL_SECONDS) return;

        if (null == bootstrap)
        {
            bootstrap = GetComponent<BootStrap>();
        }

        // 던전에서는 어차피 SaveGameData가 저장하지 않는다. 여기서 미리 걸러 로그만이라도 줄인다.
        if (null != bootstrap && SceneType.DungeonScene == bootstrap.CurrentSceneType) return;

        // 자동저장을 끈 개발 세션에서는 포커스 상실 저장도 하지 않는다. (에디터에서 창을 오갈 때마다 저장되는 것이 이 스위치를 끄는 이유다)
        if (false == IsAutoSaveEnabled()) return;

        lastFocusSaveTime = Time.unscaledTime;

        Debug.Log("[SaveManager] Auto save triggered (LostFocus)");
        SaveGameData();
    }

    /// <summary>
    /// BootStrap의 자동저장 스위치를 읽습니다. 빌드에서는 항상 true입니다. (BootStrap.IsAutoSaveEnabled 참고)
    /// </summary>
    private bool IsAutoSaveEnabled()
    {
        // BootStrap이 없는 오브젝트(GameInstaller 프리팹에 남은 SaveManager)는 매 프레임(Update) 찾아도 계속 없다.
        // 런타임에 BootStrap을 붙이는 곳이 없으므로 한 번 못 찾으면 다시 찾지 않는다(에디터에서는 실패한 GetComponent가 매번 오류 문구를 할당한다).
        if (null == bootstrap && false == bBootstrapLookupFailed)
        {
            bootstrap = GetComponent<BootStrap>();
            if (null == bootstrap) bBootstrapLookupFailed = true;
        }

        return null == bootstrap || bootstrap.IsAutoSaveEnabled;
    }

    /// <summary>
    /// 자동저장을 끈 개발 세션에서 F4로 그 시점에 저장합니다.
    /// 저장 경로는 SaveGameData 그대로라 던전/튜토리얼/세션 밖/저장 차단 가드가 모두 적용됩니다.
    /// 즉 던전에서 F4를 눌러도 저장되지 않습니다.
    /// 자동저장이 켜져 있으면(빌드 포함) 아무 일도 하지 않습니다.
    /// </summary>
    private void Update()
    {
        // 본편 플레이 시간: 마을·던전에 있는 동안만 센다(일시정지 포함 실제 시간). BootStrap에 붙은 SaveManager만 센다
        // (GameInstaller 프리팹에 남은 SaveManager가 같이 세면 두 배가 된다).
        bool bAutoSave = IsAutoSaveEnabled();
        if (null != bootstrap && false == bootstrap.IsSceneTransitioning
            && (SceneType.Town == bootstrap.CurrentSceneType || SceneType.DungeonScene == bootstrap.CurrentSceneType))
        {
            // 한 프레임 간격에 상한을 둔다. PC 절전 · 창 멈춤 뒤 첫 프레임은 멈춰 있던 시간 전체가 한 번에 들어오기 때문.
            PlayStatsTracker.AddPlaySeconds(Mathf.Min(Time.unscaledDeltaTime, MAX_PLAY_SECONDS_PER_FRAME));
        }

        if (true == bAutoSave) return;

        UnityEngine.InputSystem.Keyboard _keyboard = UnityEngine.InputSystem.Keyboard.current;

        if (null == _keyboard) return;
        if (false == _keyboard.f4Key.wasPressedThisFrame) return;

        // Alt+F4는 종료 입력이다. 저장 요청으로 받지 않는다.
        if (true == _keyboard.altKey.isPressed) return;

        if (null != bootstrap && SceneType.DungeonScene == bootstrap.CurrentSceneType)
        {
            Debug.LogWarning("[SaveManager] F4 manual save ignored - saving is not allowed in DungeonScene.");
            return;
        }

        // 전환 도중에는 CurrentSceneType이 아직 이전 씬(Town)을 가리키지만, 마을 → 숲 출발은 DepartToForest 저장 직후
        // townObjectManager를 비운 채로 전환을 시작한다. 이때 저장하면 마을 오브젝트가 빈 세이브가 된다.
        if (null != bootstrap && true == bootstrap.IsSceneTransitioning)
        {
            Debug.LogWarning("[SaveManager] F4 manual save ignored - scene transition in progress.");
            return;
        }

        // 세션 밖(메인 메뉴)에서는 SaveGameData가 조용히 돌아간다. "저장됨"으로 오해하지 않게 여기서 알린다.
        if (null == character)
        {
            Debug.LogWarning("[SaveManager] F4 manual save ignored - no game session (main menu).");
            return;
        }

        Debug.Log("[SaveManager] Manual save triggered (F4)");
        SaveGameData();
    }

    private string GetSaveFilePath()
    {
        // 경로 규칙은 GamePaths에서 단일 관리한다. (환경설정 파일과 같은 폴더, 다른 파일)
        return GamePaths.GameSaveFile;
    }

    // BootStrap이 메인 메뉴 UI(이어하기 버튼 등)를 만들기 직전에 명시적으로 호출한다.
    // Unity의 Start()에 맡기면 sceneLoaded 이벤트(메인 메뉴 UI 생성 시점)보다 늦게 실행되어
    // 클라우드 복원 전에 버튼 상태가 이미 결정돼버리는 경합이 생긴다.
    // 이후 HasSaveData()/LoadGameData()는 그대로 로컬 파일만 보면 되므로 별도 수정이 필요 없다.
    public void SyncCloudSaveIfNewer()
    {
        if (!SteamCloudSaveService.IsAvailable) return;

        if (!SteamCloudSaveService.TryGetCloudTimestampUtc(out DateTime cloudTimeUtc))
        {
            // 클라우드에 파일이 없다. 지우려던 대상이 이미 사라졌으므로 표식도 정리한다.
            ClearCloudTombstone();
            return;
        }

        if (TryResolveCloudTombstone(cloudTimeUtc)) return;

        string path = GetSaveFilePath();
        bool localExists = File.Exists(path);
        bool cloudIsNewer = !localExists || cloudTimeUtc > File.GetLastWriteTimeUtc(path);

        // 업로드는 로컬 쓰기 직후라 시각만 보면 로컬이 거의 늘 최신이다. 그래서 로컬 메인이 깨져도(정전 등) 클라우드의
        // 멀쩡한 사본을 받지 않아, 백업까지 깨졌으면 이어하기가 사라지고 새로하기가 클라우드 사본까지 지웠다.
        // 메인이 깨졌는지는 두 경우 모두 본다 - 클라우드로 덮을 때 손상본이 살아 있는 백업 자리를 차지하지 않게 하려고.
        bool localCorrupted = localExists && IsLocalSaveCorrupted(path);
        bool replaceCorruptedLocal = !cloudIsNewer && localCorrupted && IsBackupOlderThanCloud(cloudTimeUtc);

        if (!cloudIsNewer && !replaceCorruptedLocal) return;

        if (!SteamCloudSaveService.TryDownload(out byte[] cloudData)) return;

        // 손상된 클라우드 데이터가 멀쩡한 로컬 파일/백업을 덮어쓰지 않도록 반영 전 검증한다.
        if (!TryParseSaveBytes(cloudData, out GameSaveData cloudSaveData))
        {
            Debug.LogError("[SaveManager] Cloud save data is corrupted; keeping local copy.");
            return;
        }

        // 데모/정식은 스팀 App ID가 달라 클라우드 저장소도 분리되지만, 개발용 App ID를 공유하거나
        // 데모→정식 전환기에 잔여 데이터가 넘어오면 로컬 진행도를 덮어쓸 수 있으므로 여기서도 막는다.
        if (!BuildInfo.IsSaveVariantCompatible(cloudSaveData.buildVariant))
        {
            Debug.LogWarning($"[SaveManager] Cloud save was created by another build variant ({cloudSaveData.buildVariant}); current build is {BuildInfo.Variant}. Keeping local copy.");
            return;
        }

        // 손상된 메인 위에 평소처럼 쓰면 File.Replace가 그 손상본을 백업 자리로 밀어 넣어 살아 있는 백업을 덮는다.
        // 백업은 건드리지 않고 메인만 원자적으로 교체한다(먼저 지우는 방식은 쓰기가 실패하면 메인이 사라진다).
        if (WriteSaveFileWithBackup(cloudData, "CloudSync", localCorrupted))
        {
            Debug.Log(replaceCorruptedLocal
                ? "[SaveManager] Local save was corrupted; cloud save applied to local."
                : "[SaveManager] Cloud save applied to local (newer than local copy).");
        }
    }

    // 로컬 메인이 확실히 깨졌는지(Corrupted - 잠깐 못 읽은 Unreadable은 아님). 못 읽은 경우는 판단하지 않는다 -
    // LoadGameData가 저장을 막아 파일을 지킨다.
    private bool IsLocalSaveCorrupted(string _path)
    {
        return ESaveSlotState.Corrupted == ReadSaveSlot(_path, out _, out _, SafeFileIO.SINGLE_ATTEMPT, false);
    }

    // 메인이 깨졌을 때, 백업으로는 클라우드만큼 최신 상태를 되찾을 수 없으면 true. 백업이 클라우드 이후에 쓰였으면
    // 기존처럼 LoadGameData가 백업으로 복구한다. 백업을 못 읽은 경우(잠금 등)는 판단하지 않는다.
    private bool IsBackupOlderThanCloud(DateTime _cloudTimeUtc)
    {
        string backupPath = GamePaths.GameSaveBackupFile;
        ESaveSlotState backupState = ReadSaveSlot(backupPath, out _, out _, SafeFileIO.SINGLE_ATTEMPT, false);

        if (ESaveSlotState.Unreadable == backupState) return false;
        if (ESaveSlotState.Usable == backupState && File.GetLastWriteTimeUtc(backupPath) >= _cloudTimeUtc) return false;

        Debug.LogWarning($"[SaveManager] Local save is corrupted (backup={backupState}); using the cloud save instead.");
        return true;
    }

    public void SaveGameData()
    {
        if (null == character || null == character.statComponent) return;

        // 읽지 못한 세이브가 디스크에 남아있다. 지금 쓰면 그 파일을 덮어써버린다. (LoadGameData 참고)
        if (bSaveBlockedByUnreadableSave)
        {
            if (false == bReportedSaveBlock)
            {
                bReportedSaveBlock = true;
                Debug.LogError("[SaveManager] Saving is disabled for this session because an existing save file could not be read. Progress in this session will not be kept.");
            }

            return;
        }

        // 세이브의 새 게임+ 표시와 이번 세션의 특성 데이터 세트가 어긋났다. 지금 쓰면 회차 표시가 뒤집힌다. (ApplyLoadedData 참고)
        if (bSaveBlockedByModeMismatch)
        {
            if (false == bReportedSaveBlock)
            {
                bReportedSaveBlock = true;
                Debug.LogError("[SaveManager] Saving is disabled for this session because the save's New Game+ flag does not match the loaded ability data. Return to the main menu and continue again.");
            }

            return;
        }

        if (null == bootstrap)
        {
            bootstrap = GetComponent<BootStrap>();
        }

        if (null != bootstrap && SceneType.DungeonScene == bootstrap.CurrentSceneType)
        {
            Debug.LogWarning("[SaveManager] SaveGameData skipped because current scene is DungeonScene.");
            return;
        }

        // 튜토리얼 진행 중(마지막 스텝 완료 전)에는 자동/종료 저장을 하지 않는다.
        // 마지막 스텝이 완료되어 다시 던전으로 향하는 순간(DepartToForest 자동저장)부터 정상 저장된다.
        if (null != tutorialSystem && tutorialSystem.IsTutorialInProgress)
        {
            Debug.LogWarning("[SaveManager] SaveGameData skipped because tutorial is in progress.");
            return;
        }

        // 기존 데이터 클리어 (리스트 등 재사용)
        cachedSaveData.Clear();

        // 0. 이 세이브를 만든 빌드를 각인한다. 정식 빌드는 데모 세이브를 이어받지 않고 그대로 덮어쓴다.
        cachedSaveData.buildVariant = BuildInfo.Variant;
        cachedSaveData.saveVersion = CURRENT_SAVE_VERSION;

        // 0-1. 엔딩 시청
        cachedSaveData.bEndingSeen = bEndingSeen;
        cachedSaveData.bNewGamePlus = NewGamePlusMode.IsActive;
        cachedSaveData.playStats = PlayStatsTracker.ToSaveData();

        // 1. 스킬 데이터 추출 (리스트 재사용)
        if (null != skillSystem && null != skillSystem.skillManager)
        {
            skillSystem.skillManager.PopulateSkillSaveData(ref cachedSaveData.skillTreeSaveData);
        }

        // 3. 인벤토리 데이터 추출 (리스트 재사용)
        if (null != inventoryManager)
        {
            inventoryManager.PopulateInventorySaveData(ref cachedSaveData.inventorySaveData);
        }

        // 4. 로그 가공 시스템 데이터 추출 (리스트 재사용)
        if (null != logProcessingManager)
        {
            logProcessingManager.PopulateSaveData(ref cachedSaveData.logProcessingSaveData);
        }

        // 4-1. 용광로 상태 추출(넣어둔 원석 / 진행 중인 가공량)
        if (null != blastFurnaceManager)
        {
            blastFurnaceManager.PopulateSaveData(ref cachedSaveData.blastFurnaceSaveDatas);
        }

        // 5. 환경 밀도 데이터 추출
        if (null != densityManager)
        {
            densityManager.PopulateSaveData(ref cachedSaveData.environmentSaveData);
        }

        // 8. 오프로드 컨테이너 데이터 추출
        if (null != offroadContainer)
        {
            offroadContainer.PopulateSaveData(ref cachedSaveData.offroadContainerSaveData);
        }

        // 8-2. "분실물 보관함" 영구 획득 플래그, "포자 포션" 획득 여부/충전량
        if (null != inDungeonObjectManager)
        {
            cachedSaveData.bHasAcquiredLostAndFoundBox = inDungeonObjectManager.bHasAcquiredLostAndFoundBox;
            cachedSaveData.bHasAcquiredSporePotion = inDungeonObjectManager.bHasAcquiredSporePotion;
            cachedSaveData.bHasAcquiredStarCompass = inDungeonObjectManager.bHasAcquiredStarCompass;
            cachedSaveData.bHasAcquiredObsidianCharm = inDungeonObjectManager.bHasAcquiredObsidianCharm;
            cachedSaveData.meteorShowerStack = inDungeonObjectManager.SavedMeteorShowerStack;
            cachedSaveData.quakeStack = inDungeonObjectManager.SavedQuakeStack;
            cachedSaveData.bGoldTreePityDone = inDungeonObjectManager.bGoldTreePityDone;
            cachedSaveData.bGoldTreePityArmed = inDungeonObjectManager.IsGoldTreePityArmed;
            cachedSaveData.goldTreePityThreshold = inDungeonObjectManager.GoldTreePityThreshold;
            cachedSaveData.goldTreePityTreeKillCount = inDungeonObjectManager.GoldTreePityKillCount;

            cachedSaveData.currentOwnedLoots.Clear();
            if (null != inDungeonObjectManager.CurrentOwnedLoots)
            {
                cachedSaveData.currentOwnedLoots.AddRange(inDungeonObjectManager.CurrentOwnedLoots);
            }

            if (null == cachedSaveData.pendingLootPillarReveals) cachedSaveData.pendingLootPillarReveals = new List<LootType>(4);
            cachedSaveData.pendingLootPillarReveals.Clear();
            cachedSaveData.pendingLootPillarReveals.AddRange(inDungeonObjectManager.PendingPillarReveals);

            if (null == cachedSaveData.lootGrowthSeenTiers) cachedSaveData.lootGrowthSeenTiers = new List<LootGrowthSeenEntry>(4);
            cachedSaveData.lootGrowthSeenTiers.Clear();
            cachedSaveData.lootGrowthSeenTiers.AddRange(inDungeonObjectManager.LootGrowthSeenTiers);
        }

        // 8-3. 2·3·4 대지역 기믹 안내(Quest UI) 클리어 여부
        if (null != regionGuideSystem)
        {
            cachedSaveData.bSporeForestGuideDone = regionGuideSystem.IsSporeForestGuideDone;
            cachedSaveData.bStarrootForestGuideDone = regionGuideSystem.IsStarrootForestGuideDone;
            cachedSaveData.bMagmaForestGuideDone = regionGuideSystem.IsMagmaForestGuideDone;
        }

        // 8-1. 운반 중(포터 인벤토리/컨테이너 사이 비행) 로그 정산.
        //      라이브 상태는 건드리지 않고, 위에서 채운 세이브 데이터에만 가상으로 합산한다.
        //      - LogContainer로 납품되던 비행분 -> LogContainer 세이브로 착지
        //      - OffroadContainer<->캐릭터/포터 비행분, 포터가 들고 있던 분 -> 각 규칙대로 정산
        //      (반드시 모든 Populate 이후에 호출: 슬롯 리스트가 구성된 뒤여야 병합 가능)
        if (null != logProcessingManager)
        {
            logProcessingManager.AppendTransitToSaveData(ref cachedSaveData.logProcessingSaveData);
        }

        if (null != offroadContainer)
        {
            int characterMaxPerSlot = null != inventoryManager ? inventoryManager.GetMaxItemsPerSlot() : 0;
            int logContainerMaxPerSlot = null != logProcessingManager ? logProcessingManager.GetContainerMaxItemsPerSlot() : 0;
            IReadOnlyList<OffroadPorterNPC> porters = null != townUnitSpawner ? townUnitSpawner.NPCs : null;
            // OffroadContainer가 가득이면 포터 로그를 LogContainer 세이브로 전진 납품(fallback)하므로
            // 그 LogContainer 세이브 데이터도 ref로 넘긴다. (LogContainer 자체 운반분은 위에서 이미 정산됨)
            offroadContainer.AppendTransitToSaveData(ref cachedSaveData.offroadContainerSaveData,
                ref cachedSaveData.inventorySaveData, ref cachedSaveData.logProcessingSaveData.containerInventoryData,
                characterMaxPerSlot, logContainerMaxPerSlot, porters);
        }

        // 9. JSON 직렬화 및 바이너리 암호화 저장
        string json = JsonUtility.ToJson(cachedSaveData);
        byte[] encryptedData = Encrypt(json);

        if (WriteSaveFileWithBackup(encryptedData, "SaveGameData"))
        {
            // 로컬 쓰기가 실패했는데 클라우드에 업로드하면, 클라우드의 "최신" 스냅샷과 로컬 파일이 어긋난다.
            if (SteamCloudSaveService.Upload(encryptedData))
            {
                // 클라우드가 새 진행도로 교체됐으니, 삭제 대상이던 예전 세이브는 더 이상 존재하지 않는다.
                ClearCloudTombstone();
            }

            Debug.Log(GamePaths.Redact($"[SaveManager] Game Data Encrypted & Saved to: {GetSaveFilePath()} (variant={cachedSaveData.buildVariant}, Alloc-minimized)"));
        }
        else
        {
            Debug.LogError("[SaveManager] Local save failed; skipping cloud upload to avoid diverging from local state.");
        }
    }

    // 파일이 있어도 (1) 복호화/파싱이 안 되거나 (2) 다른 빌드 변형(데모↔정식)의 세이브면 이어하기가
    // 불가능하므로 "세이브 없음"으로 취급한다. 메인이 못 쓰는 상태여도 백업이 살아있으면 이어하기가 가능하다.
    // 정식 빌드에서 데모 세이브를 만나면 여기서 false가 되어 이어하기 버튼이 사라지고, 새 게임 저장이
    // 그 파일을 그대로 덮어쓴다.
    public bool HasSaveData()
    {
        string stateKey = BuildSaveStateKey();
        if (null != cachedSaveStateKey && stateKey == cachedSaveStateKey)
        {
            return bCachedHasUsableSave;
        }

        cachedSaveStateKey = stateKey;
        bCachedHasUsableSave = IsContinuable(ReadSaveSlot(GetSaveFilePath(), out _, out _))
                            || IsContinuable(ReadSaveSlot(GamePaths.GameSaveBackupFile, out _, out _));

        return bCachedHasUsableSave;
    }

    // ───── 새 게임+ ─────
    // 메인 메뉴는 세이브를 불러오기 전이라 디스크의 세이브를 직접 들여다본다(엔딩 시청 여부·새 게임+ 회차 여부).
    // 슬롯 우선순위는 LoadGameData와 같다(메인을 쓸 수 있으면 메인, 메인이 "지금 못 읽힘"이면 백업으로 내려가지 않음).
    // 메인 메뉴에서 여러 번 불리므로 기다리지 않고 한 번만 읽고, 파일이 그대로면 직전 결과를 재사용한다.
    private string cachedSaveFlagsStateKey;
    private bool bCachedDiskEndingSeen;
    private bool bCachedDiskNewGamePlus;

    private void PeekSaveFlags(out bool _bEndingSeen, out bool _bNewGamePlus, int _maxAttempts = SafeFileIO.SINGLE_ATTEMPT)
    {
        string stateKey = BuildSaveStateKey();
        if (null != cachedSaveFlagsStateKey && stateKey == cachedSaveFlagsStateKey)
        {
            _bEndingSeen = bCachedDiskEndingSeen;
            _bNewGamePlus = bCachedDiskNewGamePlus;
            return;
        }

        GameSaveData data = null;
        bool bResolved = true;
        ESaveSlotState mainState = ReadSaveSlot(GetSaveFilePath(), out GameSaveData mainData, out _, _maxAttempts, false);
        if (ESaveSlotState.Usable == mainState)
        {
            data = mainData;
        }
        else if (ESaveSlotState.Unreadable == mainState)
        {
            bResolved = false;
        }
        else
        {
            ESaveSlotState backupState = ReadSaveSlot(GamePaths.GameSaveBackupFile, out GameSaveData backupData, out _, _maxAttempts, false);
            if (ESaveSlotState.Usable == backupState) data = backupData;
            else if (ESaveSlotState.Unreadable == backupState) bResolved = false;
        }

        _bEndingSeen = null != data && data.bEndingSeen;
        _bNewGamePlus = null != data && data.bNewGamePlus;

        // 못 읽은 경우는 캐시하지 않아 다음 갱신 때 다시 읽는다.
        cachedSaveFlagsStateKey = bResolved ? stateKey : null;
        bCachedDiskEndingSeen = _bEndingSeen;
        bCachedDiskNewGamePlus = _bNewGamePlus;
    }

    /// <summary>
    /// 메인 메뉴의 새 게임+ 버튼을 보일지. 엔딩을 한 번이라도 봤으면 해금이다.
    /// 새 게임+·새로하기는 세이브를 지우므로 세이브 밖 표식(GamePaths.NewGamePlusUnlockFile)도 함께 본다.
    /// 에디터에서는 이 PC의 해금 기록과 상관없이 숨어 있고, Tools/새 게임+/에디터에서 해금 토글을 켜거나
    /// 이번 플레이에서 엔딩을 봤을 때만 보인다(NewGamePlusEditorUnlock).
    /// </summary>
    public bool IsNewGamePlusUnlocked()
    {
        if (false == BuildInfo.IsNewGamePlusAvailable) return false;
#if UNITY_EDITOR
        return NewGamePlusEditorUnlock.IsOn || NewGamePlusEditorUnlock.bEndingSeenThisPlay;
#else
        return HasNewGamePlusUnlockRecord();
#endif
    }

    // 표식 파일을 쓰지 못한 경우에도 이번 실행에서는 해금 연출을 되풀이하지 않는다.
    private bool bNewGamePlusRevealedThisRun;

    /// <summary>
    /// 새 게임+가 해금됐는데 메인 메뉴에서 해금 연출을 아직 보여 주지 않았는지.
    /// 엔딩 뒤 메뉴로 돌아오기 전에 게임을 껐거나, 이 연출이 생기기 전에 엔딩을 본 경우에도 다음 메인 메뉴에서 한 번 보여 준다.
    /// 에디터에서는 이번 플레이에서 엔딩을 봤을 때만 재생하고, 이 PC의 표식 파일은 읽지도 쓰지도 않는다(빌드와 세이브 폴더를 함께 쓴다).
    /// </summary>
    public bool IsNewGamePlusRevealPending()
    {
        if (true == bNewGamePlusRevealedThisRun || false == IsNewGamePlusUnlocked()) return false;
#if UNITY_EDITOR
        return NewGamePlusEditorUnlock.bEndingSeenThisPlay;
#else
        if (true == HasNewGamePlusRevealedFile()) return false;

        // 이미 새 게임+를 하고 있는 세이브(다른 PC에서 받은 클라우드 세이브 등)에는 해금을 새로 알리지 않는다.
        PeekSaveFlags(out _, out bool bNewGamePlusOnDisk);
        return false == bNewGamePlusOnDisk;
#endif
    }

    private static bool HasNewGamePlusRevealedFile()
    {
        try
        {
            return File.Exists(GamePaths.NewGamePlusRevealedFile);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>메인 메뉴가 해금 연출을 보여 줬다(버튼이 풀린 순간). 이후로는 처음부터 풀린 채로 보인다.</summary>
    public void MarkNewGamePlusRevealed()
    {
        bNewGamePlusRevealedThisRun = true;
#if !UNITY_EDITOR
        if (false == SafeFileIO.TryWriteAllText(GamePaths.NewGamePlusRevealedFile, "1", out Exception error))
        {
            Debug.LogError(GamePaths.Redact($"[SaveManager] Failed to write the new game plus revealed file: {error?.Message}"));
        }
#endif
    }

    /// <summary>
    /// 이 빌드에서 이 PC에 새 게임+ 해금 기록이 실제로 있는지. 에디터 잠금·토글과 무관하다.
    /// 엔딩에서 '이번에 처음 해금됐는지'를 가릴 때 쓴다(BootStrap.MarkEndingSeen).
    /// </summary>
    public bool HasNewGamePlusUnlockRecordForBuild()
    {
        if (false == BuildInfo.IsNewGamePlusAvailable) return false;
        return HasNewGamePlusUnlockRecord();
    }

    // 이 PC에 새 게임+ 해금 기록이 있는지(빌드가 새 게임+를 잠갔는지와 무관). 새로하기로 세이브를 지우기 전에 표식으로 옮길지 정하는 데도 쓴다.
    private bool HasNewGamePlusUnlockRecord()
    {
        if (true == HasNewGamePlusUnlockFile()) return true;

        // 새 게임+ 회차 세이브도 해금으로 본다. 표식 파일은 PC마다 따로라, 다른 PC에서 클라우드로 받은 새 게임+ 세이브에는
        // 엔딩 시청 기록이 없을 수 있다.
        PeekSaveFlags(out bool bEndingSeenOnDisk, out bool bNewGamePlusOnDisk);
        return bEndingSeenOnDisk || bNewGamePlusOnDisk;
    }

    /// <summary>
    /// 이어하기 직전, 디스크 세이브가 새 게임+ 회차인지. BootStrap이 GameInstaller를 만들기 전에 NewGamePlusMode를 맞추는 데 쓴다
    /// (특성 데이터 세트는 GameInstaller가 만들어질 때 골라지고, 세이브는 그 뒤에 읽힌다).
    /// </summary>
    public bool ReadNewGamePlusFromDisk()
    {
        // 메인 메뉴 표시용과 달리 실제 불러오기(LoadGameData)와 같은 횟수로 재시도한다. 잠깐 잠긴 파일을 한 번에 못 읽고
        // "본편"으로 출발하면 불러온 새 게임+ 세이브와 특성 데이터가 어긋난다.
        PeekSaveFlags(out _, out bool bNewGamePlusOnDisk, SafeFileIO.MAX_ATTEMPTS_DEFAULT);
        return bNewGamePlusOnDisk;
    }

    // 새 게임+ 해금 표식(GamePaths.NewGamePlusUnlockFile). 본편 세이브 밖에 있어 새로하기·새 게임+가 지우지 않는다.
    private static bool HasNewGamePlusUnlockFile()
    {
        try
        {
            return File.Exists(GamePaths.NewGamePlusUnlockFile);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void WriteNewGamePlusUnlockFile()
    {
        if (true == BuildInfo.IsDemo) return;
        if (true == HasNewGamePlusUnlockFile()) return;

        if (false == SafeFileIO.TryWriteAllText(GamePaths.NewGamePlusUnlockFile, "1", out Exception error))
        {
            Debug.LogError(GamePaths.Redact($"[SaveManager] Failed to write the new game plus unlock file: {error?.Message}"));
        }
    }

    // 세이브 파일들의 상태를 갱신 시각/크기로 요약한다. 저장/클라우드 반영/외부 삭제가 일어나면 값이 달라져
    // HasSaveData 캐시가 자연히 무효화된다.
    private string BuildSaveStateKey()
    {
        return $"{DescribeFileState(GetSaveFilePath())}|{DescribeFileState(GamePaths.GameSaveBackupFile)}";
    }

    private static string DescribeFileState(string _path)
    {
        FileInfo info = new FileInfo(_path);
        if (false == info.Exists) return "-";

        return $"{info.LastWriteTimeUtc.Ticks}:{info.Length}";
    }

    /// <summary>
    /// 세이브 슬롯(메인/백업) 하나를 읽어본 결과입니다.
    ///
    /// Unreadable과 Corrupted를 반드시 구분해야 합니다. 전자는 "지금 못 읽었다"일 뿐 파일 내용은
    /// 멀쩡할 수 있습니다. 이것을 손상으로 취급해 백업으로 치유하면, 백신이 잠깐 파일을 잡고 있었다는
    /// 이유만으로 멀쩡한 최신 진행도가 한 판 전으로 영구히 되돌아갑니다.
    /// </summary>
    private enum ESaveSlotState
    {
        /// <summary>읽고, 복호화/파싱까지 되고, 현재 빌드에서 이어서 플레이해도 되는 변형입니다.</summary>
        Usable,

        /// <summary>파일이 없습니다.</summary>
        Missing,

        /// <summary>파일은 있으나 읽지 못했습니다. (잠금/권한/장치 문제) 내용은 멀쩡할 수 있습니다.</summary>
        Unreadable,

        /// <summary>읽었지만 복호화/파싱에 실패했습니다. 내용 자체가 깨졌습니다.</summary>
        Corrupted,

        /// <summary>멀쩡하지만 다른 빌드 변형(데모↔정식)의 세이브라 이어서 플레이할 수 없습니다.</summary>
        ForeignVariant
    }

    // 슬롯 하나를 읽어 상태를 판정한다.
    // 복구 시 원본 바이트를 그대로 재사용할 수 있도록 읽어들인 바이트도 함께 돌려준다(파일을 두 번 읽지 않기 위함).
    // _data와 _rawBytes는 파싱에 성공했으면 채워진다(ForeignVariant 포함). 반드시 상태를 먼저 확인하고 쓸 것.
    //
    // _maxAttempts에 SafeFileIO.SINGLE_ATTEMPT를 주면 이 안에서 기다리지 않는다. 대기를 코루틴이
    // 쥐는 메인 메뉴 확인 경로에서 쓴다. 그 경로는 같은 실패를 초당 여러 번 만나므로 _bLogFailures를
    // 꺼서 Sentry가 같은 사건을 수십 번 받지 않게 한다. (최종 판정만 호출부가 한 번 찍는다)
    private ESaveSlotState ReadSaveSlot(string _path, out GameSaveData _data, out byte[] _rawBytes,
                                        int _maxAttempts = SafeFileIO.MAX_ATTEMPTS_DEFAULT, bool _bLogFailures = true)
    {
        _data = null;
        _rawBytes = null;

        if (false == File.Exists(_path)) return ESaveSlotState.Missing;

        if (!SafeFileIO.TryReadAllBytes(_path, out byte[] encryptedData, out Exception readError, _maxAttempts))
        {
            // File.Exists 직후에 지워졌다면 없는 것과 같다. (외부 삭제, 클라우드 정리 등)
            if (readError is FileNotFoundException || readError is DirectoryNotFoundException)
            {
                return ESaveSlotState.Missing;
            }

            if (_bLogFailures)
            {
                Debug.LogError(GamePaths.Redact($"[SaveManager] Failed to read save file '{_path}': {readError.Message}"));
            }

            return ESaveSlotState.Unreadable;
        }

        if (!TryParseSaveBytes(encryptedData, out GameSaveData data))
        {
            return ESaveSlotState.Corrupted;
        }

        _data = data;
        _rawBytes = encryptedData;

        if (!BuildInfo.IsSaveVariantCompatible(data.buildVariant))
        {
            Debug.LogWarning(GamePaths.Redact($"[SaveManager] '{_path}' was created by another build variant ({data.buildVariant}); current build is {BuildInfo.Variant}. Treating it as no save data (it will be overwritten by the next save)."));
            return ESaveSlotState.ForeignVariant;
        }

        return ESaveSlotState.Usable;
    }

    // 이어하기 버튼을 살려둘 상태인지 판정한다.
    // Unreadable을 "세이브 없음"으로 취급하면 버튼이 사라지고, 유저가 새 게임을 골라 멀쩡히 살아있는
    // 진행도를 스스로 지우게 된다. 실제로 못 읽으면 LoadGameData가 저장을 막아 파일을 지켜낸다.
    private static bool IsContinuable(ESaveSlotState _state)
    {
        return ESaveSlotState.Usable == _state || ESaveSlotState.Unreadable == _state;
    }

    // // 메인 메뉴 세이브 확인
    // BootStrap이 메인 메뉴를 세우기 전에 여기를 통과시킨다. 파일을 읽을 수 있는지 결론이 날 때까지
    // 천천히 재시도하고, 그동안 UI는 SaveCheckState를 보고 "확인 중" 화면으로 상호작용을 막는다.

    /// <summary>
    /// 확인이 시작됐음을 먼저 알립니다.
    /// 확인 코루틴 앞에 스팀 클라우드 동기화처럼 프레임을 안 넘기는 동기 작업이 있을 때,
    /// 그 구간까지 "확인 중" 화면으로 덮기 위해 미리 세워둡니다.
    /// </summary>
    public void BeginSaveCheck()
    {
        saveCheckState = ESaveCheckState.Checking;
        saveCheckElapsedSeconds = 0f;
    }

    /// <summary>
    /// 세이브 파일을 읽을 수 있는지 결론이 날 때까지 재시도합니다.
    /// 정상적인 경우 첫 시도에 끝나 프레임을 한 번도 넘기지 않습니다.
    /// </summary>
    public IEnumerator CheckSaveAvailabilityRoutine()
    {
        BeginSaveCheck();

        while (true)
        {
            if (TryResolveSaveAvailabilityOnce(out bool bHasUsableSave))
            {
                CacheSaveAvailability(bHasUsableSave);
                saveCheckState = ESaveCheckState.Ready;
                yield break;
            }

            if (saveCheckElapsedSeconds >= SAVE_CHECK_TIMEOUT_SECONDS)
            {
                // 파일은 있는데 끝내 못 읽었다. 이어하기는 열어둔다. 내용이 멀쩡할 수 있고,
                // 실제 로드가 또 실패하면 LoadGameData가 저장을 막아 파일을 지켜낸다.
                CacheSaveAvailability(true);
                saveCheckState = ESaveCheckState.Failed;

                Debug.LogError($"[SaveManager] Save files could not be read within {SAVE_CHECK_TIMEOUT_SECONDS} seconds. They are left untouched; asking the player what to do.");
                yield break;
            }

            // 메뉴에서 Time.timeScale이 0일 수 있으므로 Realtime으로 기다린다.
            yield return new WaitForSecondsRealtime(SAVE_CHECK_INTERVAL_SECONDS);
            saveCheckElapsedSeconds += SAVE_CHECK_INTERVAL_SECONDS;
        }
    }

    /// <summary>실패 화면의 "다시 시도"가 부릅니다. 잠금이 그새 풀렸으면 그대로 복구됩니다.</summary>
    public void RetrySaveAvailabilityCheck()
    {
        if (ESaveCheckState.Checking == saveCheckState) return;

        StartCoroutine(CheckSaveAvailabilityRoutine());
    }

    /// <summary>
    /// 실패 화면의 "기존 세이브를 포기하고 새로 시작"이 부릅니다.
    ///
    /// 파일을 여기서 지우지는 않습니다. 지금 못 읽는 파일은 대개 지우지도 못하고, 지운다 해도
    /// 이 시점에 그럴 이유가 없습니다. 대신 "세이브 없음"으로 결론을 확정하고 저장 차단을 풀어
    /// 유저가 평소의 새로하기 경로를 그대로 타게 합니다. 그 경로의 DeleteSaveData가 삭제를
    /// 시도하고, 실패하더라도 첫 저장이 File.Replace로 덮어씁니다.
    ///
    /// 되돌릴 수 없는 선택입니다. 부르기 전에 "기존 진행도를 덮어씁니다"를 확인 팝업으로 반드시
    /// 알려야 하며, 스팀 클라우드 사본도 새로하기 경로에서 함께 정리된다는 점까지 포함해야 합니다.
    /// </summary>
    public void AbandonUnreadableSaveAndStartFresh()
    {
        Debug.LogError("[SaveManager] The player chose to abandon the unreadable save and start fresh. The existing file will be overwritten by the first save.");

        bSaveBlockedByUnreadableSave = false;
        bSaveBlockSetByUnreadableLoad = false;
        bReportedSaveBlock = false;

        CacheSaveAvailability(false);
        saveCheckState = ESaveCheckState.Ready;
    }

    // 확인 결과를 HasSaveData 캐시에 심어, 메인 메뉴 UI가 같은 파일을 곧바로 다시 읽지 않게 한다.
    private void CacheSaveAvailability(bool _bHasUsableSave)
    {
        cachedSaveStateKey = BuildSaveStateKey();
        bCachedHasUsableSave = _bHasUsableSave;
    }

    // 한 번만 시도해 결론이 나는지 본다. Unreadable이 하나라도 있으면 아직 결론이 아니다.
    // 초당 여러 번 도는 경로라 실패 로그는 끄고, 최종 판정만 호출부가 한 번 남긴다.
    private bool TryResolveSaveAvailabilityOnce(out bool _bHasUsableSave)
    {
        _bHasUsableSave = false;

        ESaveSlotState mainState = ReadSaveSlot(GetSaveFilePath(), out _, out _, SafeFileIO.SINGLE_ATTEMPT, false);

        if (ESaveSlotState.Unreadable == mainState) return false;

        if (ESaveSlotState.Usable == mainState)
        {
            _bHasUsableSave = true;
            return true;
        }

        ESaveSlotState backupState = ReadSaveSlot(GamePaths.GameSaveBackupFile, out _, out _, SafeFileIO.SINGLE_ATTEMPT, false);

        if (ESaveSlotState.Unreadable == backupState) return false;

        _bHasUsableSave = (ESaveSlotState.Usable == backupState);
        return true;
    }

    // "새로하기" 진입 시 기존 진행도를 즉시 제거한다. 이 호출이 없어도 SetupScene()의 bNewGame 가드가
    // 로드는 막아주지만, 파일 자체는 다음 자동저장 전까지 디스크에 남아있어 그 사이 강제 종료되면
    // 이전 진행도가 그대로 살아남는다. 메인/백업 파일을 모두 지워 확실히 새 시작을 보장한다.
    public void DeleteSaveData()
    {
        // 데모 빌드에서 남아있는 정식 빌드 세이브를 삭제하기 전에 먼저 보존한다.
        // (WriteSaveFileWithBackup 경로와 동일한 보호: PreserveForeignSaveOnce 참고)
        PreserveForeignSaveOnce();

        // 새 게임+ 해금은 새로하기·새 게임+로 지우지 않는다. 표식이 생기기 전 세이브(세이브 안에만 엔딩 시청 기록)도
        // 지우기 전에 읽어 표식으로 옮겨 둔다. 새 게임+를 잠근 빌드에서도 옮긴다(잠금을 푼 빌드에서 그대로 해금되도록).
        if (false == BuildInfo.IsDemo && (true == bEndingSeen || true == HasNewGamePlusUnlockRecord())) WriteNewGamePlusUnlockFile();

        TryDeleteFile(GetSaveFilePath());
        TryDeleteFile(GamePaths.GameSaveBackupFile);

        // 로컬만 지우면 다음 실행 시 SyncCloudSaveIfNewer()가 "로컬 없음 = 클라우드가 최신"으로 오판해
        // 방금 지운 세이브를 클라우드에서 그대로 복원해버린다. 클라우드도 함께 지워야 삭제가 유지된다.
        // 오프라인 등으로 지금 못 지웠다면 표식을 남겨 다음 실행에서 정리한다.
        if (SteamCloudSaveService.Delete())
        {
            ClearCloudTombstone();
        }
        else
        {
            WriteCloudTombstone();
        }

        // 캐시를 무효화해 다음 HasSaveData() 호출이 삭제된 상태를 바로 반영하도록 한다.
        cachedSaveStateKey = null;
        bCachedHasUsableSave = false;

        // 읽지 못한 세이브 때문에 저장을 막아둔 상태였더라도, 유저가 직접 새로하기를 골랐으면
        // 더 지킬 진행도가 없다. 막아두면 새 게임이 통째로 저장되지 않으므로 여기서 푼다.
        bSaveBlockedByUnreadableSave = false;
        bSaveBlockSetByUnreadableLoad = false;
        bSaveBlockedByModeMismatch = false;
        bReportedSaveBlock = false;

        // 새 게임 진입 시 내비게이션 팝업의 런타임 정적 세션 기록도 완전 초기화
        HUD_PopupNav_Main.ResetRuntimeSessionState();

        bEndingSeen = false;
        PlayStatsTracker.Reset();

        PlaytestLog.NewGame(); // PLAYTEST

        Debug.Log("[SaveManager] Existing save data deleted for New Game.");
    }

    public void LoadGameData()
    {
        // 읽을 세이브가 없으면 엔딩 상태도 처음부터다. 읽으면 ApplyLoadedData에서 덮어쓴다.
        bEndingSeen = false;
        PlayStatsTracker.Reset();
        bSaveBlockedByModeMismatch = false;

        string path = GetSaveFilePath();
        string backupPath = GamePaths.GameSaveBackupFile;

        ESaveSlotState mainState = ReadSaveSlot(path, out GameSaveData saveData, out _);

        if (ESaveSlotState.Usable == mainState)
        {
            ApplyLoadedData(saveData);
            ClearUnreadableSaveBlockAfterSuccessfulLoad();
            Debug.Log(GamePaths.Redact($"[SaveManager] Game Data Decrypted & Loaded from: {path}"));
            return;
        }

        // 메인이 "지금 못 읽혔을 뿐"이면 백업으로 내려가지 않는다.
        //
        // 백업은 정의상 한 판 전 상태다. 여기서 백업을 로드해버리면 유저는 되돌아간 진행도로 계속
        // 플레이하고, 다음 자동저장이 그 상태를 메인 자리에 써버린다. 즉 "잠깐 못 읽었다"가 "진행도가
        // 되돌아갔다"로 확정된다. 백업이 살아있어도 마찬가지이므로 백업 상태를 보기 전에 멈춘다.
        if (ESaveSlotState.Unreadable == mainState)
        {
            BlockSavingToProtectUnreadableSave("main save file");
            return;
        }

        if (ESaveSlotState.Missing != mainState)
        {
            Debug.LogWarning($"[SaveManager] Main save file is unusable ({mainState}). Trying backup...");
        }

        ESaveSlotState backupState = ReadSaveSlot(backupPath, out GameSaveData backupData, out byte[] backupBytes);

        if (ESaveSlotState.Usable != backupState)
        {
            // 메인은 못 쓰는 게 확실한데 백업은 읽지도 못한 상태다. 백업 안에 멀쩡한 진행도가
            // 들어있을 수 있으므로 위와 같은 이유로 저장을 막는다.
            if (ESaveSlotState.Unreadable == backupState)
            {
                BlockSavingToProtectUnreadableSave("backup save file");
                return;
            }

            if (ESaveSlotState.Missing != mainState || ESaveSlotState.Missing != backupState)
            {
                Debug.LogError($"[SaveManager] No usable save file (main={mainState}, backup={backupState}). Load aborted.");
            }
            else
            {
                Debug.LogWarning("[SaveManager] Save file not found.");
            }

            return;
        }

        ApplyLoadedData(backupData);
        ClearUnreadableSaveBlockAfterSuccessfulLoad();
        Debug.LogWarning("[SaveManager] Recovered game data from backup save file.");

        // 메인 파일을 백업 내용으로 치유해서 다음 실행부터 같은 손상 파일을 다시 만나지 않게 한다.
        // 여기까지 왔다면 메인은 Missing/Corrupted/ForeignVariant 중 하나로, 못 쓰는 것이 확실하다.
        // (Unreadable은 위에서 이미 걸러졌다)
        //
        // 단, 손상된 메인이 남아 있는 채로 WriteSaveFileWithBackup을 부르면 File.Replace가
        // 그 손상본을 백업 자리로 밀어넣어 방금 복구에 성공한 백업을 덮어써버린다.
        // 먼저 지워서 File.Move 경로(백업 미변경)를 타게 한다.
        // 이 경로에서는 파일이 지워진 뒤 WriteSaveFileWithBackup이 호출되므로, 그 안의 보존 로직이
        // 원본을 못 보게 된다. 지우기 전에 먼저 보존을 시도한다.
        PreserveForeignSaveOnce();

        if (!File.Exists(path) || TryDeleteFile(path))
        {
            WriteSaveFileWithBackup(backupBytes, "RecoverFromBackup");
        }
    }

    // 디스크에 세이브가 있는데 읽지 못한 상태다. 그대로 게임을 진행시키면 다음 자동저장이 그 파일을
    // 덮어써, 복구 가능했을 진행도가 영영 사라진다. 이 세션 동안 저장을 막아 파일을 손대지 않고 남긴다.
    // 유저가 "새로하기"를 고르면 지킬 것이 없어지므로 DeleteSaveData에서 다시 풀린다.
    private void BlockSavingToProtectUnreadableSave(string _which)
    {
        bSaveBlockedByUnreadableSave = true;
        bSaveBlockSetByUnreadableLoad = true;

        Debug.LogError($"[SaveManager] The {_which} exists but could not be read (locked, or inaccessible). Load aborted and saving is disabled for this session so the file is left intact for recovery.");
    }

    // 앞서 못 읽어 저장을 막았던 세이브를 이번 로드가 정상으로 읽어 적용했다. 지키려던 진행도가 이제
    // 메모리에 있으므로, 막아두면 이번 세션의 진행이 통째로 저장되지 않고 사라진다. 그래서 푼다.
    private void ClearUnreadableSaveBlockAfterSuccessfulLoad()
    {
        if (false == bSaveBlockSetByUnreadableLoad) return;

        bSaveBlockSetByUnreadableLoad = false;
        bSaveBlockedByUnreadableSave = false;
        bReportedSaveBlock = false;

        Debug.LogWarning("[SaveManager] The save file that could not be read earlier was loaded successfully. Saving is enabled again.");
    }

    /// <summary>
    /// 엔딩 씬이 마지막 화면(감사 문구·플레이 기록)에 도착했을 때 부른다(EndingDirector → BootStrap.MarkEndingSeen).
    /// 그 전에 게임을 끄면 엔딩을 보지 않은 것으로 남아, 이어하기 후 소풍 바구니를 가진 채 차에 타면 엔딩을 다시 시작한다.
    /// </summary>
    public void MarkEndingSeen()
    {
        bEndingSeen = true;
#if UNITY_EDITOR
        // 에디터에서 엔딩을 볼 때마다 메인 메뉴의 해금 연출을 확인할 수 있게 한다.
        NewGamePlusEditorUnlock.bEndingSeenThisPlay = true;
        bNewGamePlusRevealedThisRun = false;
#endif

        // 새 게임+ 해금(세이브 밖 표식). 자동저장 설정과 무관하게 남긴다.
        WriteNewGamePlusUnlockFile();

        if (IsAutoSaveEnabled()) WriteEndingSeenToDisk();
    }

    // 엔딩 씬에는 GameInstaller가 없어 SaveGameData가 진행도를 모을 수 없다(character == null 가드).
    // 마을을 떠날 때의 자동저장(DepartToEnding)이 디스크에 남긴 세이브를 그대로 읽어 엔딩 시청 표시만 더해 다시 쓴다.
    private void WriteEndingSeenToDisk()
    {
        // SaveGameData와 같은 저장 차단(읽지 못한 세이브 보호·새 게임+ 회차 불일치). 이 경우 DepartToEnding 저장도 건너뛰었다.
        if (bSaveBlockedByUnreadableSave || bSaveBlockedByModeMismatch) return;

        ESaveSlotState state = ReadSaveSlot(GetSaveFilePath(), out GameSaveData data, out _);
        if (ESaveSlotState.Usable != state)
        {
            Debug.LogWarning($"[SaveManager] Could not record the ending as seen: the save file is not usable ({state}).");
            return;
        }

        if (true == data.bEndingSeen) return;

        data.bEndingSeen = true;
        byte[] encryptedData = Encrypt(JsonUtility.ToJson(data));

        if (WriteSaveFileWithBackup(encryptedData, "MarkEndingSeen"))
        {
            if (SteamCloudSaveService.Upload(encryptedData))
            {
                ClearCloudTombstone();
            }

            Debug.Log("[SaveManager] Ending recorded as seen in the save file.");
        }
        else
        {
            Debug.LogError("[SaveManager] Local save failed while recording the ending as seen; skipping cloud upload.");
        }
    }

    private void ApplyLoadedData(GameSaveData _data)
    {
        // 0. 엔딩 시청
        bEndingSeen = _data.bEndingSeen;
        // 엔딩을 본 세이브면 새 게임+ 해금 표식도 남긴다(표식이 생기기 전 세이브).
        if (true == _data.bEndingSeen) WriteNewGamePlusUnlockFile();

        // 새 게임+ 회차 여부는 BootStrap이 이어하기 출발 때 디스크에서 이미 읽어 맞춰 뒀다(특성 데이터가 그 값으로 골라짐).
        // 여기서 다르면(그 사이 세이브가 바뀐 경우 등) 이미 고른 특성 데이터와 어긋난다. 이 상태로 저장하면 세이브의
        // 회차 표시가 뒤집혀(새 게임+ 세이브가 본편으로) 되돌릴 수 없으므로, 이 세션 동안 저장을 막는다.
        if (_data.bNewGamePlus != NewGamePlusMode.IsActive && false == BuildInfo.IsDemo)
        {
            bSaveBlockedByModeMismatch = true;
            Debug.LogError($"[SaveManager] 세이브의 새 게임+ 표시({_data.bNewGamePlus})가 출발 때 정한 모드({NewGamePlusMode.IsActive})와 다릅니다. 이 세션 동안 저장을 막습니다.");
        }

        PlayStatsTracker.Load(_data.playStats);

        PlaytestLog.SaveLoaded(); // PLAYTEST

        // 1. 스킬 데이터 복구
        if (skillSystem != null && skillSystem.skillManager != null)
        {
            skillSystem.skillManager.LoadSaveData(_data.skillTreeSaveData);
        }

        // 3. 인벤토리 데이터 복구
        if (inventoryManager != null)
        {
            inventoryManager.LoadSaveData(_data.inventorySaveData);
        }

        // 4. 로그 가공 시스템 데이터 복구
        if (logProcessingManager != null)
        {
            logProcessingManager.LoadSaveData(_data.logProcessingSaveData);
        }

        // 4-1. 용광로 상태 복구. 이 키가 없는 예전 세이브는 null이 들어오고, 그때는 빈 상태로 둔다.
        if (blastFurnaceManager != null)
        {
            blastFurnaceManager.LoadSaveData(_data.blastFurnaceSaveDatas);
        }

        // 5. 환경 밀도 데이터 복구
        if (densityManager != null)
        {
            densityManager.LoadSaveData(_data.environmentSaveData);
        }

        // 8. 오프로드 컨테이너 데이터 복구
        if (offroadContainer != null)
        {
            offroadContainer.LoadSaveData(_data.offroadContainerSaveData);
        }

        // 8-2. "분실물 보관함" 영구 획득 플래그, "포자 포션" 획득 여부/충전량 복구
        if (inDungeonObjectManager != null)
        {
            inDungeonObjectManager.bHasAcquiredLostAndFoundBox = _data.bHasAcquiredLostAndFoundBox;
            inDungeonObjectManager.bHasAcquiredSporePotion = _data.bHasAcquiredSporePotion;
            inDungeonObjectManager.bHasAcquiredStarCompass = _data.bHasAcquiredStarCompass;
            inDungeonObjectManager.bHasAcquiredObsidianCharm = _data.bHasAcquiredObsidianCharm;
            inDungeonObjectManager.RestoreRelicStacks(_data.meteorShowerStack, _data.quakeStack);
            inDungeonObjectManager.bGoldTreePityDone = _data.bGoldTreePityDone;

            // 이 복원은 스킬 재적용(1단계)보다 뒤라, 1단계의 TryArmGoldTreePity가 방금 새로
            // 뽑아둔 임계값·벌목 수를 저장값으로 덮어쓴다. 그래야 보장 진행도가 세션을 넘어
            // 누적되어 "영구히 한 번"이 된다. 진행도 키가 없는 예전 세이브는 안에서 걸러진다.
            inDungeonObjectManager.RestoreGoldTreePity(
                _data.bGoldTreePityArmed, _data.goldTreePityThreshold, _data.goldTreePityTreeKillCount);

            inDungeonObjectManager.RestoreOwnedLoots(_data.currentOwnedLoots);
            inDungeonObjectManager.RestorePendingPillarReveals(_data.pendingLootPillarReveals);
            inDungeonObjectManager.RestoreLootGrowthSeenTiers(_data.lootGrowthSeenTiers);
        }

        // 8-3. 2·3·4 대지역 기믹 안내 클리어 여부 복구. 키가 없는 예전 세이브는 false로 읽혀 1회 안내된다.
        if (null != regionGuideSystem)
        {
            regionGuideSystem.LoadSaveData(_data.bSporeForestGuideDone, _data.bStarrootForestGuideDone, _data.bMagmaForestGuideDone);
        }
    }

    // 대상이 애초에 없으면 File.Delete는 예외 없이 통과하므로 true가 된다.
    private bool TryDeleteFile(string _path)
    {
        if (SafeFileIO.TryDelete(_path, out Exception _error)) return true;

        Debug.LogError(GamePaths.Redact($"[SaveManager] Failed to delete file '{_path}': {_error.Message}"));
        return false;
    }

    // 복호화 + JSON 파싱만 담당한다(서브시스템 반영은 ApplyLoadedData에서). 클라우드 데이터 사전 검증에도 재사용된다.
    private bool TryParseSaveBytes(byte[] _encryptedData, out GameSaveData _data)
    {
        _data = null;

        string json = Decrypt(_encryptedData);
        if (string.IsNullOrEmpty(json))
        {
            return false;
        }

        try
        {
            GameSaveData saveData = JsonUtility.FromJson<GameSaveData>(json);
            if (saveData == null)
            {
                return false;
            }

            UpgradeSaveData(saveData);

            _data = saveData;
            return true;
        }
        catch (Exception _e)
        {
            Debug.LogError($"[SaveManager] Failed to parse save JSON: {_e.Message}");
            return false;
        }
    }

    // // 세이브 형식 번호
    // 필드를 새로 추가하기만 하는 변경은 번호를 올리지 않아도 된다(키가 없는 예전 세이브는 기본값으로 읽힌다).
    // 기존 필드의 이름·뜻·형식을 바꾸거나 저장되는 열거형의 순서를 바꿀 때는 CURRENT_SAVE_VERSION을 1 올리고,
    // UpgradeSaveData에 "if (_data.saveVersion < N) { 예전 형식 -> 새 형식 변환 }" 단계를 순서대로 덧붙인다.
    public const int CURRENT_SAVE_VERSION = 1;

    private static bool bLoggedNewerSaveVersion;

    // 파싱 직후 호출된다. 읽기 경로(로컬·백업·클라우드 사전 검증·메인 메뉴 확인)가 모두 TryParseSaveBytes를
    // 지나므로 어디서 읽어도 현재 형식의 데이터를 받는다. 같은 데이터에 여러 번 불려도 결과가 같아야 한다.
    private static void UpgradeSaveData(GameSaveData _data)
    {
        if (_data.saveVersion > CURRENT_SAVE_VERSION)
        {
            // 이 빌드보다 새 빌드가 만든 세이브(베타 브랜치에서 되돌린 경우 등). 지금은 읽는 방식을 바꾸지 않고 기록만 남긴다.
            if (false == bLoggedNewerSaveVersion)
            {
                bLoggedNewerSaveVersion = true;
                Debug.LogWarning($"[SaveManager] Save was created by a newer save format (version {_data.saveVersion}); this build supports up to {CURRENT_SAVE_VERSION}.");
            }
            return;
        }

        // 0 -> 1: 번호가 새로 생겼을 뿐 내용 형식은 같다.

        _data.saveVersion = CURRENT_SAVE_VERSION;
    }

    // 임시 파일에 먼저 쓰고 File.Replace(원자적 교체 + 기존 파일을 백업으로 자동 이동)로 반영한다.
    // 실패 시 기존 main/backup 파일은 전혀 건드려지지 않은 상태로 남는다.
    // _bKeepBackup: 기존 메인을 백업으로 옮기지 않고 백업을 그대로 둔다(기존 메인이 손상본일 때).
    private bool WriteSaveFileWithBackup(byte[] _data, string _context, bool _bKeepBackup = false)
    {
        PreserveForeignSaveOnce();

        string path = GetSaveFilePath();
        string tempPath = GamePaths.GameSaveTempFile;
        string backupPath = _bKeepBackup ? null : GamePaths.GameSaveBackupFile;

        if (!SafeFileIO.TryWriteAllBytes(tempPath, _data, out Exception writeError))
        {
            Debug.LogError(GamePaths.Redact($"[SaveManager] ({_context}) Failed to write temp save file: {writeError.Message}"));

            // 반쯤 쓰인 임시 파일을 남겨두지 않는다. 다음 저장이 덮어쓰긴 하지만, 그때까지
            // 동기화 폴더에 찌꺼기가 올라가고 유저 눈에도 보인다.
            SafeFileIO.CleanUpTempFile(tempPath);
            return false;
        }

        // 새 내용 반영 + 기존 파일을 backupPath로 이동이 한 번에 원자적으로 처리된다.
        // (대상이 없으면 백업할 것도 없으므로 단순 이동이 된다. SafeFileIO 참고)
        if (SafeFileIO.TryReplaceOrMove(tempPath, path, backupPath, out Exception replaceError))
        {
            return true;
        }

        // 백업 자리를 다른 프로그램(백신·백업 도구 등)이 쥐고 있으면 File.Replace가 기존 백업을 치우지 못해
        // "Unable to remove the file to be replaced"로 실패한다. 이때 메인·백업·임시 파일은 모두 그대로다.
        // 백업은 지금 것(한 판 더 이전 상태)으로 두고 메인만 교체한다. 손상된 메인 복구(_bKeepBackup)와 같은 길이며,
        // 교체 자체는 그대로 원자적이다. (2026-12-20 Sentry: 백업이 2분 넘게 잡혀 저장이 연달아 실패한 사례)
        if (null != backupPath && SafeFileIO.TryReplaceOrMove(tempPath, path, null, out _))
        {
            Debug.LogWarning(GamePaths.Redact($"[SaveManager] ({_context}) Saved without rotating the backup; the backup file could not be replaced: {replaceError.Message}"));
            return true;
        }

        Debug.LogError(GamePaths.Redact($"[SaveManager] ({_context}) Failed to replace save file: {replaceError.Message}"));
        SafeFileIO.CleanUpTempFile(tempPath);

        return false;
    }

    // // 클라우드 삭제 표식(tombstone)
    // "새로하기"로 로컬 세이브를 지웠는데 그 시점에 클라우드까지 지우지 못하면(오프라인/스팀 미실행),
    // 다음 실행에서 SyncCloudSaveIfNewer가 "로컬 없음 = 클라우드가 최신"으로 판단해 방금 지운 세이브를
    // 그대로 복원해버린다. 삭제 시각을 남겨두고, 다음 실행에서 그보다 오래된 클라우드 세이브는
    // 복원 대신 삭제하도록 한다.

    /// <summary>
    /// 삭제 표식이 남아있는지 확인하고, 남아있다면 클라우드 세이브를 지금 정리한다.
    /// 이번 동기화를 중단해야 하면(= 복원하면 안 되면) true를 반환한다.
    /// </summary>
    private bool TryResolveCloudTombstone(DateTime _cloudTimeUtc)
    {
        if (!TryReadCloudTombstoneUtc(out DateTime deletedAtUtc)) return false;

        // 삭제 이후에 기록된 클라우드 세이브라면 다른 기기에서 이어서 플레이한 정상 진행도다.
        // 이 경우엔 표식을 버리고 평소 동기화 규칙을 그대로 따른다.
        if (_cloudTimeUtc > deletedAtUtc)
        {
            Debug.Log("[SaveManager] Cloud save is newer than the recorded deletion; treating it as valid progress from another device.");
            ClearCloudTombstone();
            return false;
        }

        // 우리가 지우려다 실패했던 바로 그 세이브다. 복원하지 않고 이제야 지운다.
        if (SteamCloudSaveService.Delete())
        {
            ClearCloudTombstone();
            Debug.Log("[SaveManager] Deleted the leftover cloud save from an earlier offline New Game.");
        }
        else
        {
            // 아직도 못 지웠다면 표식을 유지해 다음 실행에서 다시 시도한다.
            Debug.LogWarning("[SaveManager] Could not delete the leftover cloud save; keeping the tombstone for a later attempt.");
        }

        return true;
    }

    private void WriteCloudTombstone()
    {
        if (SafeFileIO.TryWriteAllText(GamePaths.GameSaveCloudTombstoneFile, DateTime.UtcNow.Ticks.ToString(), out Exception _error))
        {
            Debug.Log("[SaveManager] Cloud delete pending; wrote tombstone to clean it up on a later launch.");
            return;
        }

        Debug.LogError(GamePaths.Redact($"[SaveManager] Failed to write cloud tombstone: {_error.Message}"));
    }

    private bool TryReadCloudTombstoneUtc(out DateTime _deletedAtUtc)
    {
        _deletedAtUtc = default;

        string path = GamePaths.GameSaveCloudTombstoneFile;
        if (false == File.Exists(path)) return false;

        if (!SafeFileIO.TryReadAllText(path, out string raw, out Exception _error))
        {
            // 읽지 못했을 뿐이므로 표식은 지우지 않는다. 다음 실행에서 다시 판단하게 둔다.
            Debug.LogError(GamePaths.Redact($"[SaveManager] Failed to read cloud tombstone: {_error.Message}"));
            return false;
        }

        if (!long.TryParse(raw.Trim(), out long ticks) || ticks < 0 || ticks > DateTime.MaxValue.Ticks)
        {
            // 내용이 깨졌으면 판단 기준이 없다. 표식을 지우고 기존 동기화 로직에 맡긴다.
            Debug.LogWarning("[SaveManager] Cloud tombstone is corrupted; removing it.");
            ClearCloudTombstone();
            return false;
        }

        _deletedAtUtc = new DateTime(ticks, DateTimeKind.Utc);
        return true;
    }

    private void ClearCloudTombstone()
    {
        if (false == File.Exists(GamePaths.GameSaveCloudTombstoneFile)) return;

        TryDeleteFile(GamePaths.GameSaveCloudTombstoneFile);
    }

    // 데모 빌드가 정식 빌드의 세이브를 덮어쓰기 직전에 한 번만 따로 복사해두는 안전망이다.
    //
    // 예전에는 데모와 정식이 같은 폴더의 같은 파일(SaveData.dat)을 썼기 때문에 실제로 필요했다.
    // 지금은 GamePaths가 파일 이름을 변형별로 가르므로(GAME_SAVE_FILE_NAME) 두 빌드가 서로의
    // 파일을 만나지 않고, 이 경로는 사실상 돌지 않는다. 그래도 남겨두는 이유는 두 가지다.
    //   1) 파일이 갈리기 전에 배포된 데모가 여전히 돌아다닌다. 그 빌드에는 이 코드가 들어 있다.
    //   2) 언젠가 파일 이름을 되돌리거나 합치면, 이 안전망이 없는 쪽이 조용히 진행도를 덮는다.
    //
    // 첫 저장 이후에는 메인 파일이 우리 것이 되므로 세션당 한 번만 확인하면 충분하다.
    private void PreserveForeignSaveOnce()
    {
        if (bForeignSavePreserveChecked) return;

        if (BuildInfo.IsFullRelease)
        {
            bForeignSavePreserveChecked = true;
            return;
        }

        string path = GetSaveFilePath();
        ESaveSlotState state = ReadSaveSlot(path, out GameSaveData existingData, out _);

        // 읽지 못했다면 누구의 세이브인지 판단할 수 없다. 여기서 확인 완료로 표시해버리면 이번 세션에는
        // 다시 보지 않게 되므로, 플래그를 그대로 두어 다음 호출에서 한 번 더 시도하게 한다.
        if (ESaveSlotState.Unreadable == state) return;

        bForeignSavePreserveChecked = true;

        if (ESaveSlotState.ForeignVariant != state) return;

        try
        {
            File.Copy(path, GamePaths.GameSaveForeignBackupFile, overwrite: true);
            Debug.LogWarning(GamePaths.Redact($"[SaveManager] Preserved a {existingData.buildVariant} save to '{GamePaths.GameSaveForeignBackupFile}' before this demo build overwrites it."));
        }
        catch (Exception _e)
        {
            // 예외 메시지에 C:\Users\<이름>\... 경로가 들어 있다. LogError 는 Sentry 이벤트가 되므로 다른 파일 로그처럼 가린다.
            Debug.LogError(GamePaths.Redact($"[SaveManager] Failed to preserve the save from another build variant: {_e.Message}"));
        }
    }

    // // 프라이빗 암호화 로직

    private byte[] Encrypt(string _plainText)
    {
        using (Aes aes = Aes.Create())
        {
            aes.Key = encryptionKey;
            aes.IV = encryptionIV;

            ICryptoTransform encryptor = aes.CreateEncryptor(aes.Key, aes.IV);

            using (MemoryStream ms = new MemoryStream())
            {
                using (CryptoStream cs = new CryptoStream(ms, encryptor, CryptoStreamMode.Write))
                {
                    using (StreamWriter sw = new StreamWriter(cs))
                    {
                        sw.Write(_plainText);
                    }
                    return ms.ToArray();
                }
            }
        }
    }

    private string Decrypt(byte[] _cipherText)
    {
        try
        {
            using (Aes aes = Aes.Create())
            {
                aes.Key = encryptionKey;
                aes.IV = encryptionIV;

                ICryptoTransform decryptor = aes.CreateDecryptor(aes.Key, aes.IV);

                using (MemoryStream ms = new MemoryStream(_cipherText))
                {
                    using (CryptoStream cs = new CryptoStream(ms, decryptor, CryptoStreamMode.Read))
                    {
                        using (StreamReader sr = new StreamReader(cs))
                        {
                            return sr.ReadToEnd();
                        }
                    }
                }
            }
        }
        catch (System.Exception _e)
        {
            Debug.LogError($"[SaveManager] Decryption Error: {_e.Message}");
            return null;
        }
    }
}
