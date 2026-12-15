using System;
using System.Collections.Generic;
using UnityEngine;

public class LogProcessingManager : MonoBehaviour, ILogProcessingSystemCH, ICutterCH, ILogEvaluatorCH, ILogCutterProvider
{
    public event Action<bool> LogProcessorIsActiveEvent;
    public event Action<bool> ShopInteracteStateChangedEvent;
    public event Action<long> ShopMoneyChangedEvent;
    public event Action LogContainerSpecChangedEvent;
    public event Action<long> EarnMoneyEvent;
    public event Action ContainerUpdatedEvent;
    public event Action ItemAddedToLogContainerEvent;
    public event Action<bool> InteractStateChangedEvent;

    // 활성 가공 라인 수가 바뀔 때(증설/철거, 세이브 로드) 알린다. TownSystem이 이 값에 맞춰
    // 마을 Grid의 증설분 건물 충돌 타일맵을 켜고 끈다.
    public event Action<int> ActiveLineCountChangedEvent;

    // 자동 입금 특성으로 상점이 잠기거나 풀릴 때(true = 잠김) 알린다. TownSystem이 강아지 우선 구역에서 상점을 빼고 넣는다.
    public event Action<bool> ShopRemoteDepositLockChangedEvent;

    /// <summary>자동 입금 특성이 적용되어 상점 상호작용이 잠겨 있는지.</summary>
    public bool IsShopRemoteDepositLocked => shopNPC != null && shopNPC.IsRemoteDepositLocked;

    // 외부 의존성

    [SerializeField] GameObject shopPrefab;
    [SerializeField] GameObject shopSpawnPoint;

    [Header("새 게임+ 전용 밸런스 (일반 모드는 읽지 않는다, 비우면 일반 값)")]
    // 원목 판매가(수종별 기본 가치 + 등급 배율). 순서 매기기용 LogValue는 InventoryManager가 같은 표로 바꾼다.
    [SerializeField] LogItemValueDataBase ngPlusLogItemValueDataBase;
    // 원목 가공량(수종별 내구도 + 등급 배율). 가공 시간 = 가공량 / 절단 속도.
    [SerializeField] LogDurabilityDataBase ngPlusLogDurabilityDataBase;

    private GameObject shopObj;

    private IInventory inventory;
    private InputManager inputManager;
    private LogItemPoolingManager logItemPoolingManager;

    // LogInBelt(입고/출고) + LogCutter + LogEvaluator 한 세트. 씬에는 최대 3세트까지 배치되고,
    // activeLineCount만큼만 활성화되어 실제로 라우팅 대상이 된다.
    private List<LogProcessLine> allLines = new List<LogProcessLine>(3);
    private int activeLineCount = 0;

    // 라인별 독립 출고 타이머. 각 라인은 다른 라인의 상태와 무관하게 자기 타이머로만
    // 컨테이너에서 원목을 꺼내온다(라인이 하나뿐일 때와 동일한 진입 간격을 보장하기 위함).
    // Time.time 절대값 대신 "커터가 바쁘지 않은 시간"만 누적하는 방식이라, 가공 중에는
    // 진행이 멈춘다(가공이 오래 걸릴수록 다음 출고가 즉시 튀어나오는 것을 방지).
    private float[] lineElapsedTime;
    private LogProcessLine pendingRequestLine;

    // 새 원목을 올릴 때 투입 지점에서 앞 원목까지 최소한 비어 있어야 하는 거리(유닛). PollLineSupply 참고.
    private const float MinEntryClearance = 0.5f;

    /// <summary>현재 가동 중인 가공 라인 수(1~3). 제재소 건물 증설 단계와 1:1로 대응한다.</summary>
    public int ActiveLineCount => activeLineCount;

    // ILogCutterProvider - UI가 라인마다 커터 진행률을 따로 표시할 수 있도록 라인 번호로 커터를 꺼내준다.
    public ILogCutter GetCutter(int _lineIdx)
    {
        return (_lineIdx >= 0 && _lineIdx < allLines.Count) ? allLines[_lineIdx].Cutter : null;
    }

    public LogContainer logContainer { get; private set; }

    public ShopNPC shopNPC { get; private set; }

    private Collider2D logContainerCol;
    private Collider2D shopNPCCol;

    private Character character;

    private int preCutItemCnt = 0;
    // 가공(절단)은 끝났지만 아직 평가기에 닿지 않은 원목 수(활성 라인 출고벨트 위). preCutItemCnt와 합쳐
    // 제재소 파이프라인(상자 → 입고벨트 → 커터 → 출고벨트) 전체가 비었는지 본다.
    private int postCutItemCnt = 0;
    private bool bLogProcessorActive = false;
    private float logProcessorSpeedMul = 1f;
    private int logProcessingStack = 0;
    private float amountMultiplier = 0f;

    // "동시 가공" 특성: 라인이 상자에서 원목을 꺼낼 때 같은 종류·등급을 이만큼 더 꺼내 한 묶음(벨트 위 그림은 1개)으로 가공한다.
    // 0이면 예전처럼 한 개씩. 세이브에는 남기지 않는다(특성이 로드 때 다시 적용한다).
    private int simultaneousProcessExtra = 0;

    // 자동 입금(RemoteDeposit) 특성.
    //  - 보유(bRemoteDepositOwned): 특성을 가지고 있는지.
    //  - 적용(IsRemoteDepositApplied): 상점이 잠기고 상점 돈 HUD가 사라진 상태. 특성 창에서 찍었으면 창을 닫은 뒤에야 적용된다.
    //  - 입금 중(ShopNPC.IsRemoteDepositRunning): 평가된 돈이 상점에 쌓이지 않고 캐릭터에게 바로 간다. 마을에서만, 원격 운반 서비스
    //    (OffroadContainer.UpdateRemoteTransportGate)와 같은 시점에 시작·정지한다 - 마을에 도착해 캐릭터가 처음 움직일 수 있게
    //    된 순간 시작하고, 마을을 떠나는 카메라 상승(숲 출발·메인메뉴 이탈·엔딩)이 시작되면 멈춘다. 숲에 있는 동안 번 돈은
    //    잠긴 상점에 쌓였다가 다음 마을 도착 때 입금이 시작되며 한 번에 캐릭터에게 들어간다.
    private bool bRemoteDepositOwned = false;
    private bool bRemoteDepositWaitTentClose = false;
    private bool bRemoteDepositStarted = false;
    private bool bRemoteDepositDeparted = false;
    private bool bTentUIOpen = false;

    private bool IsRemoteDepositApplied => bRemoteDepositOwned && !bRemoteDepositWaitTentClose;

    // 가공 콤보(LogProcessorSpeedUp) 최대 중첩 수.
    private const int MaxProcessingStack = 10;
    // 콤보가 최대로 쌓였을 때 벨트·커터 루프 사운드가 올라가는 피치 배율(새 소리 없이 같은 루프의 높이만 바꾼다).
    private const float MaxComboLoopPitch = 1.3f;

    // 가공 콤보 연출(톱밥·달아오름·연기). 그림만 그리고 가공 동작에는 관여하지 않는다.
    private SawmillComboPresenter comboPresenter;
    private MapType currentMapType = MapType.Town;

    /// <summary>지금 쌓인 가공 콤보 수(0~ProcessorComboMaxStack).</summary>
    public int ProcessorComboStack => logProcessingStack;
    /// <summary>가공 콤보 최대 중첩 수.</summary>
    public int ProcessorComboMaxStack => MaxProcessingStack;
    /// <summary>가공 콤보 특성을 가지고 있으면 true(스택이 0이어도).</summary>
    public bool IsProcessorComboActive => amountMultiplier > 0f;
    /// <summary>제재소가 지금 보이는 맵(마을이 아니면 제재소는 화면 밖에서 돈다).</summary>
    public MapType CurrentMapType => currentMapType;


    public void Initialize(InputManager _inputManager)
    {
        inputManager = _inputManager;

        logItemPoolingManager = GetComponentInChildren<LogItemPoolingManager>();
        logItemPoolingManager.Initialize(false);

        shopObj = Instantiate(shopPrefab, shopSpawnPoint.transform.position,
        Quaternion.identity, this.transform);

        logContainer = shopObj.GetComponentInChildren<LogContainer>();
        logContainer.Initialize(inputManager, logItemPoolingManager);
        logContainerCol = logContainer.GetComponent<Collider2D>();

        shopNPC = shopObj.GetComponentInChildren<ShopNPC>();
        shopNPC.Initialize(inputManager);
        shopNPCCol = shopNPC.GetComponent<Collider2D>();

        allLines.Clear();
        allLines.AddRange(shopObj.GetComponentsInChildren<LogProcessLine>(true));
        allLines.Sort((a, b) => a.LineIndex.CompareTo(b.LineIndex));

        // 새 게임+ 전용 원목 가치·가공량 표(꺼진 라인 포함). 일반 모드는 프리팹 값 그대로다.
        if (true == NewGamePlusMode.IsActive)
        {
            for (int i = 0; i < allLines.Count; i++) allLines[i].ApplyNewGamePlusBalance(ngPlusLogItemValueDataBase, ngPlusLogDurabilityDataBase);
        }

        // 특등품 평가 연출 준비(꺼진 라인 포함). 쌍둥이 원목은 벨트 원목과 같은 풀에서 빌린다.
        for (int i = 0; i < allLines.Count; i++) allLines[i].SetupTopgradePresentation(logItemPoolingManager);

        // 평가 순간 평가기 -> 상점 금화 연출(그림 전용, 꺼진 라인 포함).
        for (int i = 0; i < allLines.Count; i++) allLines[i].SetupMoneyPresentation(shopNPC);

        if (activeLineCount <= 0) activeLineCount = 1; // 세이브 로드 전 기본값 (LoadSaveData에서 덮어씀)
        activeLineCount = Mathf.Clamp(activeLineCount, 1, allLines.Count);

        lineElapsedTime = new float[allLines.Count];
        ResetLineTimers(0, lineElapsedTime.Length);

        for (int i = 0; i < allLines.Count; i++)
        {
            bool bActive = i < activeLineCount;
            allLines[i].gameObject.SetActive(bActive);
            if (bActive)
            {
                allLines[i].Initialize();
                BindLineEvents(allLines[i]);
            }
        }

        BindEvents();

        // 가공 콤보 연출은 상점 오브젝트에 붙인다(상점이 던전 동안 화면 밖으로 옮겨질 때 함께 움직인다).
        comboPresenter = shopObj.GetComponent<SawmillComboPresenter>();
        if (comboPresenter == null) comboPresenter = shopObj.AddComponent<SawmillComboPresenter>();
        comboPresenter.Setup(this);
    }

    public void Release()
    {
        logContainer.Release();
        shopNPC.Release();
        ReleaseEvents();
    }

    public void DI_Inventory(IInventory _inventory)
    {
        inventory = _inventory;
        logContainer.DI_Inventory(inventory);
    }

    public void CancelPlayerTransfer()
    {
        if (logContainer != null)
            logContainer.CancelPlayerTransfer();
    }

    public void SetCharacter(Character _character)
    {
        character = _character;
        logContainer.SetCharTransform(character.centerTransform);
        shopNPC.SetCharacterTransform(character.centerTransform);
        shopNPC.SetCharacter(character);
    }

    private void BindEvents()
    {
        logContainer.ContainerUpdatedEvent -= ContainerUpdated;
        logContainer.ContainerUpdatedEvent += ContainerUpdated;

        logContainer.InteractStateEvent -= InteractStateChanged;
        logContainer.InteractStateEvent += InteractStateChanged;

        logContainer.LogOutEvent -= LogOutFromContainer;
        logContainer.LogOutEvent += LogOutFromContainer;

        shopNPC.EarnMoneyEvent -= EarnMoney;
        shopNPC.EarnMoneyEvent += EarnMoney;

        shopNPC.ShopMoneyChangedEvent -= OnShopMoneyChanged;
        shopNPC.ShopMoneyChangedEvent += OnShopMoneyChanged;

        logContainer.ContainerSpecChangedEvent -= LogContainerSpecChanged;
        logContainer.ContainerSpecChangedEvent += LogContainerSpecChanged;

        shopNPC.InteractStateEvent -= ShopInteractStateChanged;
        shopNPC.InteractStateEvent += ShopInteractStateChanged;

        logContainer.ItemAddedEvent -= ItemAddedInContainer;
        logContainer.ItemAddedEvent += ItemAddedInContainer;
    }

    private void ReleaseEvents()
    {
        logContainer.ContainerUpdatedEvent -= ContainerUpdated;
        logContainer.InteractStateEvent -= InteractStateChanged;
        logContainer.LogOutEvent -= LogOutFromContainer;
        shopNPC.EarnMoneyEvent -= EarnMoney;
        shopNPC.ShopMoneyChangedEvent -= OnShopMoneyChanged;
        logContainer.ContainerSpecChangedEvent -= LogContainerSpecChanged;
        shopNPC.InteractStateEvent -= ShopInteractStateChanged;
        logContainer.ItemAddedEvent -= ItemAddedInContainer;

        for (int i = 0; i < activeLineCount; i++) ReleaseLineEvents(allLines[i]);
    }

    private void BindLineEvents(LogProcessLine _line)
    {
        _line.LineFreedEvent -= OnLineFreed;
        _line.LineFreedEvent += OnLineFreed;

        _line.LogReadyForEvaluationEvent -= LogToEvaluator;
        _line.LogReadyForEvaluationEvent += LogToEvaluator;

        _line.LineMoneyEarnedEvent -= LogEvaluated;
        _line.LineMoneyEarnedEvent += LogEvaluated;
    }

    private void ReleaseLineEvents(LogProcessLine _line)
    {
        _line.LineFreedEvent -= OnLineFreed;
        _line.LogReadyForEvaluationEvent -= LogToEvaluator;
        _line.LineMoneyEarnedEvent -= LogEvaluated;
    }

    public void PopulateSaveData(ref LogProcessingSaveData _saveData)
    {
        // 리스트 초기화 (중요)
        _saveData.Initialize();

        if (logContainer != null)
        {
            logContainer.PopulateContainerSaveData(ref _saveData.containerInventoryData);
            _saveData.bStop = logContainer.GetbStop();
            _saveData.transferInterval = logContainer.GetTransferInterval();

            // 타이밍 정보 저장
            _saveData.lastTransferTimeElapsed = logContainer.GetLastTransferTimeElapsed();
            _saveData.lastOutputTimeElapsed = logContainer.GetLastOutputTimeElapsed();
            _saveData.lastInterval = logContainer.GetLastInterval();
        }

        if (shopNPC != null)
        {
            _saveData.shopMoney = shopNPC.GetMoney();
            _saveData.shopStoredLogCount = shopNPC.GetStoredLogCount();
            _saveData.bFirstTimeEarnMoney = shopNPC.GetbFirstTimeEarnMoney();
        }

        _saveData.activeLineCount = activeLineCount;
        for (int i = 0; i < activeLineCount; i++)
        {
            LogProcessLineSaveData lineData = new LogProcessLineSaveData();
            lineData.Initialize();
            allLines[i].PopulateSaveData(ref lineData);

            // 라인별 독립 출고 타이머도 그대로 저장해서, 로드 시 "이 라인이 다음 원목을 받기까지
            // 얼마나 남았는지"를 저장 시점과 동일하게 복원한다.
            lineData.lastOutputTimeElapsed = (lineElapsedTime != null && i < lineElapsedTime.Length)
                ? lineElapsedTime[i]
                : 0f;

            _saveData.lineDatas.Add(lineData);
        }

        _saveData.logProcessingStack = logProcessingStack;
    }

    /// <summary>
    /// 저장 시점에 LogContainer로 날아오던(아직 커밋 안 된) 로그를 세이브 데이터에만 가상 착지시킨다.
    /// 반드시 PopulateSaveData 이후에 호출해야 한다(슬롯 리스트가 초기화/구성된 뒤여야 병합 가능).
    /// </summary>
    public void AppendTransitToSaveData(ref LogProcessingSaveData _saveData)
    {
        if (logContainer != null)
        {
            logContainer.AppendTransitToSaveData(ref _saveData.containerInventoryData);
        }

        if (shopNPC != null)
        {
            // 수금 순간 상점 잔액은 0이 되고, 실제 지급은 첫 코인이 캐릭터에 닿을 때 일어난다.
            // 그 사이의 금액은 상점에도 캐릭터 소지금에도 없어서, 위 PopulateSaveData가 적은
            // shopMoney(=0)만으로 저장하면 통째로 유실된다. ESC 메뉴는 timeScale = 0이라 코인이
            // 얼어붙은 채 대기하고, 메인메뉴 이탈 자동저장은 timeScale이 1로 돌아오기 전에
            // 실행되므로 이 구간은 실제로 재현된다.
            // 비행 원목과 같은 방식으로 라이브 상태는 건드리지 않고 세이브에만 되돌려 적어둔다.
            // 다음 로드에서 상점 잔액으로 복원되어 다시 수금하면 되고, 저장 후에도 게임이 계속되는
            // 경로(DepartToForest)에서는 코인이 도착해 라이브 소지금에 들어가지만 그 세션의
            // 라이브 상태는 로드 시 버려지므로 이중 지급이 되지 않는다.
            _saveData.shopMoney += shopNPC.GetPendingBatchMoney();
            // 위에서 되돌려 적은 돈의 원목 수도 함께 되돌려 적는다(다음 정산 금화 수).
            _saveData.shopStoredLogCount += shopNPC.GetPendingLogCount();
        }
    }

    /// <summary>
    /// OffroadContainer 저장 정산이 되돌릴 자리가 없을 때 LogContainer로 전진 납품(fallback)하기 위해
    /// LogContainer의 슬롯당 최대 보관 개수를 노출한다.
    /// </summary>
    public int GetContainerMaxItemsPerSlot()
    {
        return logContainer != null ? logContainer.maxItemCntPerSlot : 0;
    }

    public void LoadSaveData(LogProcessingSaveData _data)
    {
        if (logContainer != null)
        {
            logContainer.LoadSaveData(_data);
        }

        if (shopNPC != null)
        {
            // 자동 입금 특성이 있으면 복원된 상점 잔액은 잠긴 상점에 그대로 두고, 마을에 도착해 입금이 시작될 때
            // (UpdateRemoteDepositState) 쌓인 원목 수만큼의 금화에 실려 캐릭터에게 들어간다.
            shopNPC.LoadSaveData(_data.shopMoney, _data.bFirstTimeEarnMoney, _data.shopStoredLogCount);
        }

        int savedLineCount = Mathf.Clamp(_data.activeLineCount > 0 ? _data.activeLineCount : 1, 1, allLines.Count);

        for (int i = 0; i < allLines.Count; i++)
        {
            bool bWasActive = i < activeLineCount;
            bool bShouldBeActive = i < savedLineCount;

            if (bShouldBeActive && !bWasActive)
            {
                allLines[i].gameObject.SetActive(true);
                allLines[i].Initialize();
                BindLineEvents(allLines[i]);
            }
            else if (!bShouldBeActive && bWasActive)
            {
                ReleaseLineEvents(allLines[i]);
                allLines[i].gameObject.SetActive(false);
            }

            if (bShouldBeActive && i < _data.lineDatas.Count)
            {
                allLines[i].LoadSaveData(_data.lineDatas[i], logItemPoolingManager);
            }
        }
        activeLineCount = savedLineCount;
        ActiveLineCountChangedEvent?.Invoke(activeLineCount);

        // 라인별 독립 출고 타이머를 저장된 값 그대로 복원한다. 세이브 시점에 "다음 원목까지
        // 남은 시간"이 얼마였는지를 정확히 재현해서, 저장/로드가 제재소 상태를 바꿔놓지 않게 한다.
        if (lineElapsedTime == null || lineElapsedTime.Length != allLines.Count)
            lineElapsedTime = new float[allLines.Count];

        for (int i = 0; i < activeLineCount; i++)
        {
            if (i < _data.lineDatas.Count)
                lineElapsedTime[i] = _data.lineDatas[i].lastOutputTimeElapsed;
            else
                ResetLineTimers(i, i + 1); // 저장된 라인 데이터가 없으면(비정상 케이스) 즉시 출고 가능하게 대체
        }

        logProcessingStack = _data.logProcessingStack;

        // 로드 후 현재 가공 전(컨테이너 + 활성 라인의 입고벨트 + 커터)인 아이템 총 개수로 preCutItemCnt 동기화
        if (logContainer != null)
        {
            // 동시 가공 묶음 원목은 묶인 원목 수만큼 센다(예전 세이브는 묶음 수가 없어 1개로 읽힌다).
            preCutItemCnt = ((IInventory)logContainer).currentItemCount;
            for (int i = 0; i < activeLineCount && i < _data.lineDatas.Count; i++)
            {
                var activeItems = _data.lineDatas[i].inBeltData.activeItems;
                if (activeItems != null)
                    for (int k = 0; k < activeItems.Count; k++) preCutItemCnt += activeItems[k].itemData.ProcessBundleCount;
                // 입고벨트 끝단 퇴출대기(커터 투입 직전) 아이템도 아직 가공 전이므로 포함
                var deactivatingItems = _data.lineDatas[i].inBeltData.deactivatingItems;
                if (deactivatingItems != null)
                    for (int k = 0; k < deactivatingItems.Count; k++) preCutItemCnt += deactivatingItems[k].itemData.ProcessBundleCount;
                if (_data.lineDatas[i].cutterData.bIsCutting)
                    preCutItemCnt += _data.lineDatas[i].cutterData.cuttingItemData.ProcessBundleCount;
            }

            UpdateProcessorActiveState();
        }

        // 출고벨트 위(가공 끝, 평가 전) 원목 수도 복원된 벨트 그대로 센다. 파이프라인이 비어 있으면 콤보도 0이어야 한다
        // (예전 규칙 "상자가 비면 초기화"로 저장된 세이브는 빈 파이프라인에 콤보가 남아 있을 수 있다).
        RecountPostCutItems();
        if (IsPipelineEmpty()) logProcessingStack = 0;

        UpdateProcessorSpeed();

        Debug.Log("[LogProcessingManager] Log Processing System Save Data Loaded.");
    }

    private void ContainerUpdated()
    {
        ContainerUpdatedEvent.Invoke();
    }

    private void InteractStateChanged(bool _boolean)
    {
        InteractStateChangedEvent.Invoke(_boolean);
    }

    private void LogOutFromContainer(LogItemData _itemData, int _takenCount)
    {
        // TakeFirstItem()은 항상 라인별 폴링(PollLineSupply)에서, 어느 라인이 요청했는지를
        // pendingRequestLine에 미리 담아둔 뒤 동기 호출된다. 그래서 이 이벤트는 항상 그 라인으로
        // 바로 전달하면 되고, 더 이상 "지금 비어있는 라인"을 다시 찾을 필요가 없다.
        LogItem item = logItemPoolingManager.GetLogItem(_itemData);
        // 동시 가공으로 함께 꺼낸 원목 수는 벨트에 올라가는 원목 하나에 적는다(그림은 1개).
        if (item != null && _takenCount > 1) item.SetProcessBundleCount(_takenCount);
        pendingRequestLine?.LogIn(item);
    }

    private void OnLineFreed(LogProcessLine _line, int _bundleCount)
    {
        // 절단이 끝난 원목은 LogProcessLine.CuttingDone에서 이미 출고벨트에 올라갔다.
        // 동시 가공 묶음이면 묶인 원목 수만큼 가공 전 수에서 뺀다(상자에 들어올 때 하나씩 셌다).
        preCutItemCnt -= Mathf.Max(1, _bundleCount);
        ++postCutItemCnt;
        UpdateProcessorActiveState();
    }

    private void LogToEvaluator(LogProcessLine _line, LogItem _item, ILogItemData _itemData)
    {
        if (postCutItemCnt > 0) --postCutItemCnt;

        // 가공 콤보: 원목이 평가기에 닿을 때마다 쌓이고, 이 원목이 제재소 파이프라인의 마지막 원목이면
        // (상자·입고벨트·커터·출고벨트 모두 빔) 초기화한다.
        if (IsPipelineEmpty())
        {
            logProcessingStack = 0;
        }
        else
        {
            ++logProcessingStack;
            if (logProcessingStack >= MaxProcessingStack)
                logProcessingStack = MaxProcessingStack;
        }

        UpdateProcessorSpeed();

        // 커터에서 미리 굴린 특등품 판정과 동시 가공 묶음 수는 원목에 적혀 있다. 원목이 풀로 돌아가기 전에 읽어 둔다.
        ETopgradePreRoll topgradePreRoll = _item != null ? _item.TopgradePreRoll : ETopgradePreRoll.None;
        int topgradeHitCount = _item != null ? _item.TopgradeHitCount : 0;
        int bundleCount = _item != null ? _item.ProcessBundleCount : 1;

        logItemPoolingManager.ReturnLogItem(_item);
        _line.Evaluator.EvaluateLog(_itemData, topgradePreRoll, bundleCount, topgradeHitCount);
    }

    private void LogEvaluated(long _money, int _logCount)
    {
        if (shopNPC.IsRemoteDepositRunning)
        {
            // 돈은 상점에서 캐릭터로 날아가는 금화가 닿을 때 들어간다(금화를 띄우지 못하면 ShopNPC가 바로 넣는다).
            shopNPC.QueueRemoteDepositMoney(_money, _logCount);
        }
        else
        {
            shopNPC.InsertLogMoney(_money, _logCount);
        }
    }

    public void SetRemoteDeposit(bool _bActive)
    {
        bool bWasOwned = bRemoteDepositOwned;
        bRemoteDepositOwned = _bActive;

        if (_bActive)
        {
            // 특성 창에서 찍었으면 창을 닫은 뒤에 적용한다(세이브 로드처럼 창이 닫혀 있으면 바로 적용).
            if (!bWasOwned) bRemoteDepositWaitTentClose = bTentUIOpen;
        }
        else
        {
            bRemoteDepositWaitTentClose = false;
        }

        UpdateRemoteDepositState();
    }

    /// <summary>특성 창(TentUI)이 열리고 닫힐 때 TownSystem이 알려준다. 자동 입금은 특성 창을 닫은 뒤에 적용된다.</summary>
    public void SetTentUIOpen(bool _bOpen)
    {
        bTentUIOpen = _bOpen;
        if (!_bOpen) bRemoteDepositWaitTentClose = false;

        UpdateRemoteDepositState();
    }

    /// <summary>HUD가 올라오고 내려갈 때 TownSystem이 알려준다. 자동 입금의 쌓인 돈 "+금액"·정산 금화는 HUD가 올라온 뒤에 나간다(입금 시작 시점은 그대로).</summary>
    public void SetPopupUIUp(bool _bUp)
    {
        shopNPC?.SetPopupUIUp(_bUp);
    }

    /// <summary>
    /// 마을을 떠나는 카메라 상승이 시작됐다(OffroadContainer.StopRemoteTransportForDeparture와 같은 시점). 이번 마을 방문에서는
    /// 더 이상 자동 입금하지 않고, 그 뒤 평가된 돈은 잠긴 상점에 쌓인다. TownSystem이 부른다.
    /// </summary>
    public void StopRemoteDepositForDeparture()
    {
        bRemoteDepositDeparted = true;
        UpdateRemoteDepositState();
    }

    private void UpdateRemoteDepositState()
    {
        if (shopNPC == null) return;

        bool bApplied = IsRemoteDepositApplied;
        if (shopNPC.IsRemoteDepositLocked != bApplied)
        {
            shopNPC.SetRemoteDepositLock(bApplied);
            ShopRemoteDepositLockChangedEvent?.Invoke(bApplied);
        }

        bool bRunning = bApplied && UpdateRemoteDepositGate();
        if (bRunning == shopNPC.IsRemoteDepositRunning) return;

        shopNPC.SetRemoteDepositRunning(bRunning);

        // 입금이 시작되는 순간 상점에 쌓여 있던 돈은 쌓인 원목 수만큼(최대 50개)의 금화에 실려 캐릭터에게 날아간다.
        if (bRunning) shopNPC.ClearMoneyToPlayer();
    }

    // 원격 운반 서비스의 시작 조건(OffroadContainer.UpdateRemoteTransportGate)과 같다: 마을에 있고, 떠나는 중이 아니며,
    // 이번 마을 방문에서 캐릭터가 차에서 내려 움직일 수 있게 된 적이 있다(한 번 시작하면 그 뒤 UI 때문에 이동이 잠겨도 이어진다).
    private bool UpdateRemoteDepositGate()
    {
        if (MapType.Town != currentMapType || bRemoteDepositDeparted) return false;

        if (!bRemoteDepositStarted)
        {
            if (inputManager == null || inputManager.IsMovePaused) return false;
            if (character == null || !character.gameObject.activeInHierarchy || ((ICharacter)character).bRide) return false;

            bRemoteDepositStarted = true;
        }

        return true;
    }

    private void EarnMoney(long _money)
    {
        EarnMoneyEvent?.Invoke(_money);
    }

    private void OnShopMoneyChanged()
    {
        ShopMoneyChangedEvent?.Invoke(shopNPC.GetMoney());
    }

    private void LogContainerSpecChanged()
    {
        LogContainerSpecChangedEvent.Invoke();
    }

    // 영구 스킬 효과는 아직 비활성인 라인까지 포함해 모든 라인에 적용한다.
    // (증설되어 나중에 활성화될 때 이미 반영돼 있어야 base 스탯으로 돌아가지 않음.
    //  Initialize()는 이 수치들을 리셋하지 않으므로 미리 적용해 둬도 안전하다.)
    public void IncreaseConveyorSpeed(float _percentage)
    {
        for (int i = 0; i < allLines.Count; i++) allLines[i].IncreaseConveyorSpeed(_percentage);
    }

    public void SetMapType(MapType _mapType)
    {
        currentMapType = _mapType;
        if (comboPresenter != null) comboPresenter.SetMapType(_mapType);

        // 맵에 새로 도착할 때마다 자동 입금은 캐릭터가 움직일 수 있게 된 뒤 다시 시작한다(OffroadContainer.SetInTown과 같다).
        bRemoteDepositStarted = false;
        bRemoteDepositDeparted = false;
        bTentUIOpen = false;
        bRemoteDepositWaitTentClose = false;

        for (int i = 0; i < allLines.Count; i++) allLines[i].SetMapType(_mapType);
        shopNPC?.SetMapType(_mapType);
        logContainer?.SetMapType(_mapType);

        UpdateRemoteDepositState();
    }

    private void ShopInteractStateChanged(bool _boolean)
    {
        ShopInteracteStateChangedEvent.Invoke(_boolean);
    }

    private void UpdateProcessorActiveState()
    {
        bool currentActive = preCutItemCnt > 0;
        if (currentActive != bLogProcessorActive)
        {
            bLogProcessorActive = currentActive;
            LogProcessorIsActiveEvent?.Invoke(currentActive);
        }
    }

    private void ItemAddedInContainer()
    {
        ++preCutItemCnt;
        UpdateProcessorActiveState();
        ItemAddedToLogContainerEvent?.Invoke();
    }

    public void DisableShopObj()
    {
        if (shopObj != null)
        {
            Vector3 targetPos = new Vector3(-99f, -99f, 0f);
            Vector3 offset = targetPos - shopObj.transform.position;

            for (int i = 0; i < activeLineCount; i++) allLines[i].ShiftItems(offset);

            shopObj.transform.position = targetPos;
        }
    }

    public void EnableShopObj()
    {
        if (shopObj != null && shopSpawnPoint != null)
        {
            Vector3 targetPos = shopSpawnPoint.transform.position;
            Vector3 offset = targetPos - shopObj.transform.position;

            for (int i = 0; i < activeLineCount; i++) allLines[i].ShiftItems(offset);

            shopObj.transform.position = targetPos;
        }
    }

    private void Update()
    {
        UpdateRemoteDepositState();
        CalcDistForInteraction();
        PollLineSupply();
    }

    // 라인마다 독립된 타이머로 컨테이너에서 원목을 하나씩 꺼내온다. 다른 라인이 바쁜지 여부는
    // 전혀 참조하지 않으므로, 라인이 여러 개여도 각 라인은 자기 혼자 있을 때와 동일한 진입
    // 간격을 유지한다(라운드로빈으로 인해 진입 타이밍이 뒤섞여 벨트 간격이 불규칙해지던 문제 해결).
    private void PollLineSupply()
    {
        if (logContainer == null || lineElapsedTime == null) return;

        float baseInterval = logContainer.GetEffectiveTransferInterval();

        for (int i = 0; i < activeLineCount; i++)
        {
            // 타이머는 입고벨트가 넘겨주는 진행량(라인 시간)만큼 간다. 벨트가 등속으로 돌면 흐른 시간 x 가공 콤보
            // 배율과 같고(콤보 배속은 벨트와 같은 "라인 시간"이라 배율이 언제 바뀌어도 간격이 일정하다), 가감속 중에는
            // 벨트가 실제로 간 거리만큼만 간다. 예전처럼 시간만 세면 벨트가 커터 때문에 서며 미끄러진 거리와 다시
            // 출발하며 덜 간 거리가 원목 간격에 남아, 컨베이어 특성이 높을수록 간격이 크게 들쭉날쭉했다.
            //
            // 커터가 가공 중(라인이 바쁨)인 동안 벨트는 서 있으므로 진행량도 0이다(멈추며 미끄러지는 거리만 센다).
            // 가공이 오래 걸려도 그동안 경과시간이 쌓여 가공 완료 즉시 다음 원목이 튀어나오는 일은 없다.
            // 이 정지 덕분에 라인의 실제 처리 주기는 "절단 시간 + max(출고 간격, 벨트 이동 시간)"
            // 아래로 내려가지 않는다. 그래서 컨베이어 특성으로 출고 간격이 줄어도 처리량은 절단
            // 시간에 수렴할 뿐 라인 증설(ProcessLineExpand)을 대체하지 못한다. 정지를 없애지 말 것.
            //
            // 멈추며 미끄러지는 동안 간격만큼 갔으면 라인이 바빠도 그 자리에서 원목을 올린다. 커터를 기다리는 벨트는
            // 새 원목이 올라와도 다시 돌지 않고(LogInBelt.LogIn), 가공이 끝나면 함께 출발한다.
            lineElapsedTime[i] += allLines[i].ConsumeSupplyProgress();

            if (lineElapsedTime[i] < GetLineSupplyInterval(baseInterval, i)) continue;
            if (!logContainer.HasAvailableItem()) continue;

            // 가공 콤보 배속이 아주 높으면 한 프레임이 출고 간격보다 길어져, 프레임 단위 타이머만으로는 벨트 위
            // 간격을 지킬 수 없다(그 프레임 중간에 벨트가 서도 타이머는 한 프레임을 통째로 센다). 앞 원목이 아직
            // 투입 지점 근처에 있으면 이번에는 올리지 않고, 타이머는 그대로 둬 자리가 나는 즉시 올린다.
            // 정상 출고 간격의 원목 사이 거리(약 0.75 이상)보다 짧게 잡아 평소에는 걸리지 않는다.
            if (!allLines[i].IsEntryClear(MinEntryClearance)) continue;

            pendingRequestLine = allLines[i];
            logContainer.TakeFirstItem(1 + simultaneousProcessExtra);
            pendingRequestLine = null;

            lineElapsedTime[i] = 0f;
        }
    }

    // 라인 i의 실제 출고 간격. 컨테이너의 기본 간격(가공 콤보 배율은 타이머 쪽에서 반영)을 그 라인 입고벨트의
    // 컨베이어 특성 배율로 나눈다. 배율은 모든 라인에 같은 값이 브로드캐스트되지만, 라인이 자기
    // 벨트 상태를 기준으로 삼아야 나중에 라인별 차등이 생겨도 벨트 위 간격이 항상 일정하게 유지된다.
    private float GetLineSupplyInterval(float _baseInterval, int _lineIdx)
    {
        return _baseInterval / Mathf.Max(0.01f, allLines[_lineIdx].SupplyRateMultiplier);
    }

    private void ResetLineTimers(int _fromIdx, int _toIdxExclusive)
    {
        if (lineElapsedTime == null) return;

        float baseInterval = logContainer != null ? logContainer.GetEffectiveTransferInterval() : 0f;
        for (int i = _fromIdx; i < _toIdxExclusive && i < lineElapsedTime.Length; i++)
        {
            // 즉시 출고 가능하도록 경과시간을 그 라인의 인터벌만큼 채워둔다.
            lineElapsedTime[i] = GetLineSupplyInterval(baseInterval, i);
        }
    }

    private void CalcDistForInteraction()
    {
        if (character == null || logContainer == null || shopNPC == null) return;

        bool containerActive = logContainer.gameObject.activeInHierarchy;
        bool shopNPCActive = shopNPC.gameObject.activeInHierarchy;

        if (!containerActive && !shopNPCActive) return;

        if (!containerActive)
        {
            shopNPC.SetCanReach(true);
            return;
        }

        if (!shopNPCActive)
        {
            logContainer.SetCanReach(true);
            return;
        }

        // 자동 입금으로 상점이 잠겨 있으면 상점은 상호작용 대상이 아니므로 원목 보관함과 다투지 않는다(창문 열림 연출만 한다).
        if (logContainer.isPhysicalOverlapped && shopNPC.isPhysicalOverlapped && !shopNPC.IsRemoteDepositLocked)
        {
            Vector3 playerPos = character.centerTransform.position;
            float distToContainerSq = (logContainerCol != null) ? (logContainerCol.ClosestPoint(playerPos) - (Vector2)playerPos).sqrMagnitude : (logContainer.transform.position - playerPos).sqrMagnitude;
            float distToShopNPCSq = (shopNPCCol != null) ? (shopNPCCol.ClosestPoint(playerPos) - (Vector2)playerPos).sqrMagnitude : (shopNPC.transform.position - playerPos).sqrMagnitude;

            // 두 콜라이더의 교집합 영역에 있을 경우 (둘 다 거리 0) 중심점 기준으로 다시 판별
            if (distToContainerSq == 0f && distToShopNPCSq == 0f)
            {
                distToContainerSq = (logContainer.transform.position - playerPos).sqrMagnitude;
                distToShopNPCSq = (shopNPC.transform.position - playerPos).sqrMagnitude;
            }

            if (distToContainerSq <= distToShopNPCSq)
            {
                logContainer.SetCanReach(true);
                shopNPC.SetCanReach(false);
            }
            else
            {
                logContainer.SetCanReach(false);
                shopNPC.SetCanReach(true);
            }
        }
        else
        {
            logContainer.SetCanReach(true);
            shopNPC.SetCanReach(true);
        }
    }

    /// <summary>
    /// "동시 가공" 특성. 라인이 한 번에 가공하는 원목 수를 _amount개 늘린다(같은 종류·등급일 때만 묶인다).
    /// 음수면 되돌린다(특성 Undo). 이미 벨트에 올라간 묶음은 그대로 끝까지 간다.
    /// </summary>
    public void IncreaseSimultaneousProcessing(float _amount)
    {
        simultaneousProcessExtra = Mathf.Max(0, simultaneousProcessExtra + Mathf.RoundToInt(_amount));
    }

    public void LogProcessorSpeedUp(float _amount)
    {
        amountMultiplier = _amount;
        UpdateProcessorSpeed();
    }

    private void UpdateProcessorSpeed()
    {
        if (logProcessingStack == 0 || amountMultiplier <= 0f)
        {
            logProcessorSpeedMul = 1f; // 스택이 0이거나 배수가 안 들어왔을 때는 기본 속도(1배)
        }
        else
        {
            // 기본 1배 + 스택당 amount 배수만큼 가산 (최소 1배 보장)
            logProcessorSpeedMul = Mathf.Max(1f, 1f + (amountMultiplier * logProcessingStack));
        }

        for (int i = 0; i < activeLineCount; i++) allLines[i].SetGlobalSpeedMultiplier(logProcessorSpeedMul);

        // 콤보가 쌓인 만큼 벨트·커터 루프 소리를 높인다(배율이 아니라 스택 기준이라 수치가 커도 상한이 일정하다).
        float comboPitch = (amountMultiplier > 0f)
            ? Mathf.Lerp(1f, MaxComboLoopPitch, logProcessingStack / (float)MaxProcessingStack)
            : 1f;
        for (int i = 0; i < activeLineCount; i++) allLines[i].SetComboPitchMultiplier(comboPitch);
        // 출고 주기에는 입고벨트가 배율만큼 빨리 도는 만큼 PollLineSupply의 타이머 진행량도 커져 반영된다(컨테이너 간격은 배율 1 기준).
    }

    // 제재소 파이프라인 전체(상자 + 활성 라인의 입고벨트·커터·출고벨트)에 가공·평가를 기다리는 원목이 하나도 없으면 true.
    private bool IsPipelineEmpty()
    {
        return preCutItemCnt <= 0 && postCutItemCnt <= 0;
    }

    // 활성 라인 출고벨트 위 원목 수를 실제 벨트 상태로 다시 센다(세이브 로드·라인 증설/철거 직후, 이벤트 처리 중이 아닐 때만).
    private void RecountPostCutItems()
    {
        postCutItemCnt = 0;
        for (int i = 0; i < activeLineCount && i < allLines.Count; i++)
        {
            if (allLines[i].OutBelt != null) postCutItemCnt += allLines[i].OutBelt.ItemCount;
        }
    }

    // 세트(입고벨트+출고벨트+커터+평가기) 증설 - 스킬/재화 트리 등에서 호출
    public void ExpandProcessLineCnt(float _amount)
    {
        int previousCount = activeLineCount;
        int newCount = Mathf.Clamp(activeLineCount + (int)_amount, 1, allLines.Count);

        for (int i = activeLineCount; i < newCount; i++)
        {
            allLines[i].gameObject.SetActive(true);
            allLines[i].Initialize();
            BindLineEvents(allLines[i]);
        }

        for (int i = newCount; i < activeLineCount; i++)
        {
            ReleaseLineEvents(allLines[i]);
            allLines[i].gameObject.SetActive(false);
        }

        activeLineCount = newCount;

        // 켜진 라인은 Initialize로 벨트가 비고, 꺼진 라인의 출고벨트 원목은 더 이상 평가기에 닿지 않으므로 다시 센다.
        RecountPostCutItems();

        // 라인 수가 바뀌었으니 현재 전역 속도 배율을 새로 활성화된 라인에도 반영
        UpdateProcessorSpeed();

        // 새로 활성화된 라인은 자기 타이머부터 시작해야 하므로, 즉시 출고 가능한 상태로 리셋한다.
        if (newCount > previousCount)
        {
            ResetLineTimers(previousCount, newCount);
        }

        // 제재소 건물(증설분 충돌 타일맵)도 라인 수에 맞춰 켜고 꺼야 한다.
        if (newCount != previousCount)
        {
            ActiveLineCountChangedEvent?.Invoke(activeLineCount);
        }
    }

    // ICutterCH - 스킬 효과를 (비활성 포함) 모든 라인의 커터에 브로드캐스트
    public void IncreaseCutSpeed(float _amount)
    {
        for (int i = 0; i < allLines.Count; i++) allLines[i].Cutter.IncreaseCutSpeed(_amount);
    }

    public void SetPowerSupply(bool _bPowerSupply, float _multiplier)
    {
        for (int i = 0; i < allLines.Count; i++) allLines[i].Cutter.SetPowerSupply(_bPowerSupply, _multiplier);
    }

    // ILogEvaluatorCH - 스킬 효과를 (비활성 포함) 모든 라인의 평가기에 브로드캐스트
    /// <summary>
    /// "원목 판매 가치" 특성 배율. 모든 라인의 평가기에 같은 값이 들어가므로 첫 라인 값을 대표로 돌려준다.
    /// 용광로가 주괴 가격에 같은 배율을 걸 때 읽는다.
    /// </summary>
    public float LogValueMultiplier => allLines.Count > 0 && allLines[0].Evaluator != null
        ? allLines[0].Evaluator.LogValueMultiplier
        : 1f;

    public void IncreaseLogValueMultiplier(float _amount)
    {
        for (int i = 0; i < allLines.Count; i++) allLines[i].Evaluator.IncreaseLogValueMultiplier(_amount);
    }

    public void IncreaseTopgradeAssessmentChance(float _amount)
    {
        for (int i = 0; i < allLines.Count; i++) allLines[i].Evaluator.IncreaseTopgradeAssessmentChance(_amount);
    }
}
