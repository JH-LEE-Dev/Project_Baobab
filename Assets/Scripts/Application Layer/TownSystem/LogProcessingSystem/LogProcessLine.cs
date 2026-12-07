using System;
using UnityEngine;

// LogInBelt(입고) + LogCutter + LogInBelt(출고) + LogEvaluator 한 세트를 감싸는 배선 전용 래퍼.
// 세트 내부에서 완결되는 배선(입고벨트->커터->출고벨트)만 여기서 처리하고,
// 매니저 전역 상태(preCutItemCnt, bStop, logProcessingStack 등)를 건드리는 로직은
// 이벤트로 릴레이만 하고 LogProcessingManager에 그대로 둔다.
public class LogProcessLine : MonoBehaviour
{
    [SerializeField] private int lineIndex;
    [SerializeField] private LogInBelt inBelt;
    [SerializeField] private LogInBelt outBelt;
    [SerializeField] private LogCutter cutter;
    [SerializeField] private LogEvaluator evaluator;

    public event Action<LogProcessLine> LineBusyEvent;
    // (라인, 가공을 마친 원목 수). 원목 수는 동시 가공 묶음이면 2 이상이다.
    public event Action<LogProcessLine, int> LineFreedEvent;
    public event Action<LogProcessLine, LogItem, ILogItemData> LogReadyForEvaluationEvent;
    // (번 돈, 평가한 원목 수)
    public event Action<long, int> LineMoneyEarnedEvent;

    private bool isBusy = false;

    // 특등품 평가 연출(쌍둥이 원목 + 평가기 "쾅"). 동작에는 관여하지 않는 순수 연출이라 프리팹을 건드리지 않고
    // 처음 쓸 때 붙인다. 라인 GameObject에 붙어 있어서 라인이 꺼지면(철거·세이브 로드) 함께 멈추고 정리된다.
    private TopgradeAssessmentPresenter topgradePresenter;

    // 평가 순간 평가기에서 상점으로 금화가 날아가는 연출을 그려 줄 상점. 돈 처리(LineMoneyEarnedEvent)와는 별개인 그림 통로다.
    private ShopNPC moneyVisualShop;

    public int LineIndex => lineIndex;
    public LogInBelt InBelt => inBelt;
    public LogInBelt OutBelt => outBelt;
    public LogCutter Cutter => cutter;
    public LogEvaluator Evaluator => evaluator;
    public bool IsBusy => isBusy;

    public void Initialize()
    {
        isBusy = false;
        inBelt.Initialize();
        outBelt.Initialize();
        outBelt.SetStopsOnLogOut(false); // 평가기는 용량 제약이 없으므로 outBelt는 배출 시 멈추지 않는다.
        cutter.Initialize();
        cutter.SetFeedBelt(inBelt);
        evaluator.Initialize();
        BindEvents();
    }

    public void Release()
    {
        ReleaseEvents();
    }

    /// <summary>새 게임+ 전용 원목 가치·가공량 표를 이 라인의 평가기·커터에 넣는다(LogProcessingManager가 새 게임+일 때만 부른다).</summary>
    public void ApplyNewGamePlusBalance(LogItemValueDataBase _valueDataBase, LogDurabilityDataBase _durabilityDataBase)
    {
        evaluator.UseNewGamePlusValueDataBase(_valueDataBase);
        cutter.UseNewGamePlusDurability(_durabilityDataBase);
    }

    private void BindEvents()
    {
        inBelt.LogOutEvent -= LogToCutter;
        inBelt.LogOutEvent += LogToCutter;

        inBelt.BeltStopEvent -= OnBeltStop;
        inBelt.BeltStopEvent += OnBeltStop;

        cutter.CuttingDoneEvent -= CuttingDone;
        cutter.CuttingDoneEvent += CuttingDone;

        outBelt.LogOutEvent -= OnLogOutToEvaluator;
        outBelt.LogOutEvent += OnLogOutToEvaluator;

        evaluator.logEvaluatedEvent -= OnLogEvaluated;
        evaluator.logEvaluatedEvent += OnLogEvaluated;

        evaluator.TopgradeAssessedEvent -= OnTopgradeAssessedVisual;
        evaluator.TopgradeAssessedEvent += OnTopgradeAssessedVisual;
    }

    private void ReleaseEvents()
    {
        inBelt.LogOutEvent -= LogToCutter;
        inBelt.BeltStopEvent -= OnBeltStop;
        cutter.CuttingDoneEvent -= CuttingDone;
        outBelt.LogOutEvent -= OnLogOutToEvaluator;
        evaluator.logEvaluatedEvent -= OnLogEvaluated;
        evaluator.TopgradeAssessedEvent -= OnTopgradeAssessedVisual;
    }

    public void LogIn(LogItem _item)
    {
        inBelt.LogIn(_item);
    }

    private void LogToCutter(LogItem _item, ILogItemData _itemData)
    {
        cutter.StartCutting(_item, _itemData);
    }

    private void OnBeltStop()
    {
        isBusy = true;
        LineBusyEvent?.Invoke(this);
    }

    private void CuttingDone()
    {
        isBusy = false;
        inBelt.StartBelt();

        LogItem cutLog = cutter.GetCuttingLogItem();
        // 특등품 평가를 여기서 미리 굴린다(확률은 평가 순간과 같다). 결과는 원목에 적혀 평가기까지 간다.
        // 동시 가공 묶음이면 원목마다 따로 굴리고, 묶인 원목 수 + 당첨 수만큼 쌍둥이가 커터에서 튀어나온다.
        evaluator.PreRollTopgrade(cutLog);
        outBelt.LogIn(cutLog);
        if (topgradePresenter != null) topgradePresenter.OnLogCut(cutLog);

        LineFreedEvent?.Invoke(this, cutLog != null ? cutLog.ProcessBundleCount : 1);
    }

    /// <summary>
    /// 특등품 연출이 쓸 원목 풀을 넘겨 연출을 준비한다. 꺼져 있는 라인에도 미리 불러 둘 수 있다
    /// (라인이 켜질 때 그대로 쓰인다). 여러 번 불러도 연출 컴포넌트는 하나만 붙는다.
    /// </summary>
    public void SetupTopgradePresentation(LogItemPoolingManager _pool)
    {
        if (topgradePresenter == null)
        {
            topgradePresenter = GetComponent<TopgradeAssessmentPresenter>();
            if (topgradePresenter == null) topgradePresenter = gameObject.AddComponent<TopgradeAssessmentPresenter>();
        }

        topgradePresenter.Setup(_pool, cutter, outBelt, evaluator);
    }

    private void OnLogOutToEvaluator(LogItem _item, ILogItemData _itemData)
    {
        LogReadyForEvaluationEvent?.Invoke(this, _item, _itemData);
    }

    private void OnLogEvaluated(long _money, int _logCount)
    {
        LineMoneyEarnedEvent?.Invoke(_money, _logCount);

        if (moneyVisualShop != null && evaluator.Storage != null)
            moneyVisualShop.PlayDepositVisual(evaluator.Storage.transform.position, false);
    }

    // 특등품이면 금화가 더 날아간다(돈은 이미 2배로 처리된 뒤다).
    private void OnTopgradeAssessedVisual(long _basePrice, long _finalPrice)
    {
        if (moneyVisualShop != null && evaluator.Storage != null)
            moneyVisualShop.PlayDepositVisual(evaluator.Storage.transform.position, true);
    }

    /// <summary>평가 순간 금화가 날아갈 상점을 넘긴다(그림 전용). 꺼진 라인에도 미리 불러 둘 수 있다.</summary>
    public void SetupMoneyPresentation(ShopNPC _shop)
    {
        moneyVisualShop = _shop;
    }

    public void SetGlobalSpeedMultiplier(float _mul)
    {
        inBelt.SetGlobalSpeedMultiplier(_mul);
        outBelt.SetGlobalSpeedMultiplier(_mul);
        cutter.SetGlobalSpeedMultiplier(_mul);
    }

    /// <summary>가공 콤보 스택에 따른 벨트·커터 루프 사운드 피치 배율(1 = 콤보 없음). 소리 높이만 바꾼다.</summary>
    public void SetComboPitchMultiplier(float _multiplier)
    {
        inBelt.SetComboPitchMultiplier(_multiplier);
        outBelt.SetComboPitchMultiplier(_multiplier);
        cutter.SetComboPitchMultiplier(_multiplier);
    }

    public void IncreaseConveyorSpeed(float _percentage)
    {
        inBelt.IncreaseSpeed(_percentage);
        outBelt.IncreaseSpeed(_percentage);
    }

    /// <summary>
    /// 이 라인이 컨테이너에서 원목을 꺼내오는 주기에 곱할 배율. 입고벨트의 컨베이어 특성 배율을
    /// 그대로 쓴다. 출고 주기가 벨트 속도에 반비례해야 벨트 위 원목 사이 "거리"가 특성과 무관하게
    /// 일정하게 유지된다(빨라진 벨트 뒤로 빈 구간만 길어지는 것을 막는다).
    /// </summary>
    public float SupplyRateMultiplier => inBelt.SpeedMultiplier;

    /// <summary>입고벨트 투입 지점 근처(_minDistance 안)에 원목이 없어 새 원목을 올려도 겹치지 않으면 true.</summary>
    public bool IsEntryClear(float _minDistance) => inBelt.IsEntryClear(_minDistance);

    public void SetMapType(MapType _mapType)
    {
        cutter.SetMapType(_mapType);
        inBelt.SetMapType(_mapType);
        outBelt.SetMapType(_mapType);
        evaluator.SetMapType(_mapType);
        if (topgradePresenter != null) topgradePresenter.SetMapType(_mapType);
    }

    public void ShiftItems(Vector3 _offset)
    {
        inBelt.ShiftItems(_offset);
        outBelt.ShiftItems(_offset);
    }

    public void PopulateSaveData(ref LogProcessLineSaveData _saveData)
    {
        inBelt.PopulateSaveData(ref _saveData.inBeltData);
        outBelt.PopulateSaveData(ref _saveData.outBeltData);
        _saveData.cutterData = cutter.GetSaveData();
    }

    public void LoadSaveData(LogProcessLineSaveData _data, LogItemPoolingManager _poolingManager)
    {
        inBelt.LoadSaveData(_data.inBeltData, _poolingManager);
        outBelt.LoadSaveData(_data.outBeltData, _poolingManager);
        cutter.LoadSaveData(_data.cutterData, _poolingManager);

        // 커터 가공 중이거나, 입고벨트 끝단에서 커터 투입을 대기 중인 아이템이 있으면 라인은 바쁜 상태다.
        // (출고벨트 위 아이템은 이미 가공이 끝난 것이라 라인 바쁨과 무관.)
        bool inBeltHasPending = _data.inBeltData.deactivatingItems != null
                                && _data.inBeltData.deactivatingItems.Count > 0;
        isBusy = _data.cutterData.bIsCutting || inBeltHasPending;
        inBelt.SetHeldByCutter(isBusy);
    }

    /// <summary>출고 타이머가 이번에 진행할 양(라인 시간). 입고벨트가 실제로 움직인 만큼이며, 커터를 기다리는 동안은 0이다.</summary>
    public float ConsumeSupplyProgress() => inBelt.ConsumeSupplyProgress();
}
