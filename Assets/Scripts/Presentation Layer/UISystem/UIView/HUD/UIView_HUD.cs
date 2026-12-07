using System;
using UnityEngine;
using PresentationLayer.UISystem.UIView.HUD.Equipment;
using PresentationLayer.UISystem.UIView.HUD.DirectionalIndicator;
using PresentationLayer.DOTweenAnimationSystem;

public class UIView_HUD : UIView
{
    [Header("UI References")]
    [SerializeField] private Transform uiRoot; //일단 에디터에서 자기 자신 넣으면 됨.
    [SerializeField] private GameObject moveHUD;
    [SerializeField] private GameObject hudEquipmentPrefab;
    [SerializeField] private GameObject hudSteminaBarPrefab;
    [SerializeField] private GameObject hudDirectionalIndicatorPrefab;
    [SerializeField] private GameObject hudMessagePrefab;
    [SerializeField] private GameObject hudScreenBloodPrefab;
    [SerializeField] private ObjectMotionPlayer omp;
    [SerializeField] private string mapTransitionMotionTag = "GoDown";

    [System.Serializable]
    public struct BuffHudIconEntry
    {
        public EBuffHudId id;
        public Sprite icon;
    }

    // 버프 id별 아이콘(12x12, Point 필터). 없으면 HUD_BuffBar의 임시 아이콘이 쓰인다.
    [SerializeField] private BuffHudIconEntry[] buffHudIcons;

    private HUD_Equipment hudEquipment;
    private HUD_Stemina hudStaminaBar;
    private HUD_BuffBar hudBuffBar;
    private HUD_DashGauge hudDashGauge;
    private HUD_RelicSkillGauge hudMeteorShowerGauge;
    private HUD_RelicSkillGauge hudEarthquakeGauge;
    private HUD_DirIndicator hudDirIndicator;
    private HUD_Message hudMessage;
    private HUD_ScreenBlood hudScreenBlood;

    // 던전 입장 배너(HUD_Message) 연출이 끝까지 재생된 순간. 대지역 기믹 안내 Quest UI를 이 뒤에 띄운다.
    public event Action DungeonMessageCompletedEvent;

    // 던전 입장 배너가 재생 중인지(시작 지연 구간 포함).
    public bool IsDungeonMessagePlaying => null != hudMessage && hudMessage.IsPlaying;

    // 모션 중첩 방지를 위한 현재 재생 중인 엔트리 참조
    private MotionEntry goDownEntry;
    private MotionEntry goUpEntry;

    private ICharacter character;
    // 스태미나 순간 변화 이벤트 구독용. 구독/해제에 같은 델리게이트 인스턴스를 써야 하므로 한 번만 만든다.
    private IPHealthComponent subscribedHealthComponent;
    private Action<float> cachedOnStaminaDamaged;
    private Action<float> cachedOnStaminaRecovered;
    private Action cachedOnStaminaRecoverWasted;

    private MapType currentMapType;
    private ForestType currentForestType;

    // 대시 충전 상태(잔여 횟수·충전 진행도). 표시는 아직 없다 - 아래 "HUD_Dash Logic"의 두 메서드에서 그리면 된다.
    private IDashState dashState;
    private bool bDashShownUnlocked = false;
    private int dashShownCharges = 0;
    private int dashShownMax = 0;
    private float dashLastProgress = 0f;

    // 전리품 발동 스킬(유성우·지진) HUD 캐시 상태. 프리팹 초기화 전이나 맵 전환 전 신호가 와도 놓치지 않는다.
    private bool bMeteorUnlocked = false;
    private int meteorCurrent = 0;
    private int meteorMax = 1;
    private bool bQuakeUnlocked = false;
    private int quakeCurrent = 0;
    private int quakeMax = 1;

    [Header("Indicator Settings")]
    [SerializeField] private float dirIndicatorShowDelay = 1f;

    #region Default Logic

    public override void Initialize(UIViewContext _ctx)
    {
        base.Initialize(_ctx);

        if (null != omp)
            omp.Initialize();

        currentMapType = MapType.Town;

        Init_HUDEquipment();
        Init_HUDMessage();
        Init_HUDDirIndicator();
        Init_HUDScreenBlood();
        Init_HUDStaminaBar();

        bool isTown = MapType.Town == currentMapType;

        ChangedActiveStateEquipment(isTown);
        ChangedActiveStateStemina(isTown);
    }
    public override void OnDestroy()
    {
        UnbindStaminaEvents();
        UnbindDashState();

        hudEquipment?.OnDestroy();

        if (null != hudMessage)
        {
            hudMessage.PlayCompletedEvent -= OnDungeonMessageCompleted;
            hudMessage.Release();
        }

        DungeonMessageCompletedEvent = null;
    }

    protected override void OnShow() //이 UI가 켜졌을 때 호출 됨.
    {
        base.OnShow();
    }

    protected override void OnHide() //이 UI가 꺼졌을 때 호출 됨.
    {
        base.OnHide();
    }

    public void SetCharacter(ICharacter _character)
    {
        UnbindStaminaEvents();
        UnbindDashState();

        character = _character;

        BindStaminaEvents();
        BindDashState();

        hudEquipment?.BindingRef(character);
    }

    private void BindStaminaEvents()
    {
        if (null == character || null == character.pHealthComponent)
            return;

        if (null == cachedOnStaminaDamaged)
            cachedOnStaminaDamaged = OnStaminaDamaged;

        if (null == cachedOnStaminaRecovered)
            cachedOnStaminaRecovered = OnStaminaRecovered;

        if (null == cachedOnStaminaRecoverWasted)
            cachedOnStaminaRecoverWasted = OnStaminaRecoverWasted;

        subscribedHealthComponent = character.pHealthComponent;
        subscribedHealthComponent.StaminaDamagedEvent += cachedOnStaminaDamaged;
        subscribedHealthComponent.StaminaRecoveredEvent += cachedOnStaminaRecovered;
        subscribedHealthComponent.StaminaRecoverWastedEvent += cachedOnStaminaRecoverWasted;
    }

    private void UnbindStaminaEvents()
    {
        if (null == subscribedHealthComponent)
            return;

        subscribedHealthComponent.StaminaDamagedEvent -= cachedOnStaminaDamaged;
        subscribedHealthComponent.StaminaRecoveredEvent -= cachedOnStaminaRecovered;
        subscribedHealthComponent.StaminaRecoverWastedEvent -= cachedOnStaminaRecoverWasted;
        subscribedHealthComponent = null;
    }

    private void OnStaminaRecoverWasted()
    {
        hudStaminaBar?.PlayRecoverWasted();
    }

    /// <summary>캐릭터가 맞은 순간(나무 열기): 붉은 화면을 한 번 띄우고 피로도 바를 가볍게 흔든다. 피로도 감소량과 무관하다.</summary>
    public void PlayHitFeedback()
    {
        if (null != hudScreenBlood)
            hudScreenBlood.PlayHitPulse();

        hudStaminaBar?.PlayHitShake();
    }

    private void OnStaminaDamaged(float _lossRatio)
    {
        hudStaminaBar?.PlayDamaged(_lossRatio);
    }

    private void OnStaminaRecovered(float _gainRatio)
    {
        hudStaminaBar?.PlayRecovered(_gainRatio);
    }

    public override void Update()
    {
        if (null != character && null != character.pHealthComponent)
        {
            UsedSteminaEvent(character.pHealthComponent.GetCurrentStamina(), character.pHealthComponent.GetMaxStamina());
            hudStaminaBar?.SetResting(character.pHealthComponent.IsInRestArea);
        }

        if (null != dashState)
        {
            UpdateDashRecharge(dashState.RechargeProgress);
        }
    }

    #endregion

    #region HUD_Dash Logic

    private void BindDashState()
    {
        if (null == character || null == character.dashState)
            return;

        dashState = character.dashState;
        dashState.DashStateChangedEvent += OnDashStateChanged;

        OnDashStateChanged();
    }

    private void UnbindDashState()
    {
        if (null == dashState)
            return;

        dashState.DashStateChangedEvent -= OnDashStateChanged;
        dashState = null;
    }

    private void OnDashStateChanged()
    {
        if (null == dashState)
            return;

        UpdateDashCharges(dashState.bUnlocked, dashState.CurrentCharges, dashState.MaxCharges);
    }

    /// <summary>
    /// [UI 작업용] 대시 해금 여부·찬 횟수·최대 횟수가 바뀔 때 불린다(최초 바인딩 때도 한 번).
    /// _bUnlocked가 false면 대시를 쓸 수 없는 상태(전리품 미보유, 마을)라 숨기면 된다.
    /// </summary>
    private void UpdateDashCharges(bool _bUnlocked, int _currentCharges, int _maxCharges)
    {
        bDashShownUnlocked = _bUnlocked;
        dashShownCharges = _currentCharges;
        dashShownMax = _maxCharges;

        if (null == hudDashGauge)
            return;

        // 막 보이게 되는 순간의 칸 상태는 연출(사용/충전 완료 번쩍임) 없이 곧바로 맞춘다
        bool _bBecameVisible = true == _bUnlocked && false == hudDashGauge.IsUnlocked;

        hudDashGauge.SetMaxCharges(_maxCharges);
        hudDashGauge.SetUnlocked(_bUnlocked);
        ApplyDashCells(_bBecameVisible);
    }

    /// <summary>
    /// [UI 작업용] 매 프레임 불린다. 다음 1회가 차오른 정도(0~1)이며, 전부 찼으면 1이다.
    /// </summary>
    private void UpdateDashRecharge(float _rechargeProgress)
    {
        dashLastProgress = _rechargeProgress;

        if (null == hudDashGauge)
            return;

        // 차오르는 칸 하나만 갱신하면 된다(찬 칸/빈 칸은 UpdateDashCharges에서 정해짐)
        if (dashShownCharges < dashShownMax)
            hudDashGauge.SetCharge(dashShownCharges, _rechargeProgress);
    }

    // 찬 칸은 1, 다음에 차오르는 칸은 진행도, 그 뒤 칸은 0
    private void ApplyDashCells(bool _bSilent)
    {
        for (int i = 0; i < HUD_DashGauge.MaxCells; i++)
        {
            float _ratio = 0f;

            if (i < dashShownCharges)
                _ratio = 1f;
            else if (i == dashShownCharges)
                _ratio = dashLastProgress;

            if (true == _bSilent)
                hudDashGauge.SetChargeSilently(i, _ratio);
            else
                hudDashGauge.SetCharge(i, _ratio);
        }
    }

    #endregion

    #region HUD_Equipment Logic

    private void Init_HUDEquipment()
    {
        hudEquipment = Instantiate(hudEquipmentPrefab, moveHUD.transform).GetComponent<HUD_Equipment>();

        if (null != hudEquipment)
        {
            hudEquipment.Initialize(viewCtx?.inputManager, viewCtx?.localizationManager);
        }
    }

    #endregion

    // 대시 게이지(조합 프리팹을 쓰지 않으면 null)
    public HUD_DashGauge DashGauge
    {
        get { return hudDashGauge; }
    }

    // 버프 줄(조합 프리팹을 쓰지 않으면 null)
    public HUD_BuffBar BuffBar
    {
        get { return hudBuffBar; }
    }

    public HUD_RelicSkillGauge MeteorShowerGauge
    {
        get { return hudMeteorShowerGauge; }
    }

    public HUD_RelicSkillGauge EarthquakeGauge
    {
        get { return hudEarthquakeGauge; }
    }

    #region HUD_Buff Logic

    public void ApplyBuffHud(in BuffHudSignal _s)
    {
        if (null == hudBuffBar)
            return;

        int _id = (int)_s.id;

        switch (_s.op)
        {
            case EBuffHudOp.Add:
                // 버프 줄이 숨겨진 동안(마을)에는 새로 띄우지 않는다
                if (MapType.Town == currentMapType)
                    return;

                // 스택형은 이미 떠 있으면 값만 바꾼다(AddOrUpdate 재호출은 지속형 갱신용)
                if (BuffGaugeKind.Duration != _s.kind && true == hudBuffBar.Contains(_id))
                {
                    hudBuffBar.SetValue(_id, _s.value);
                    return;
                }

                BuffDisplayInfo _info = new BuffDisplayInfo();
                _info.id = _id;
                _info.kind = _s.kind;
                _info.icon = FindBuffHudIcon(_s.id);
                _info.duration = _s.duration;
                _info.maxValue = _s.max;
                _info.initialValue = _s.value;
                _info.thresholdValue = _s.threshold;
                _info.decayDelay = _s.decayDelay;
                _info.decayInterval = _s.decayInterval;
                _info.decayPerSecond = _s.decayPerSecond;
                hudBuffBar.AddOrUpdate(_info);
                break;

            case EBuffHudOp.SetValue:
                hudBuffBar.SetValue(_id, _s.value);
                break;

            case EBuffHudOp.Trigger:
                hudBuffBar.Trigger(_id);
                break;

            case EBuffHudOp.Dispel:
                hudBuffBar.Dispel(_id);
                break;

            case EBuffHudOp.Remove:
                hudBuffBar.Remove(_id);
                break;

            case EBuffHudOp.ClearAll:
                hudBuffBar.Clear();
                break;
        }
    }

    private Sprite FindBuffHudIcon(EBuffHudId _id)
    {
        if (null == buffHudIcons)
            return null;

        for (int i = 0; i < buffHudIcons.Length; i++)
        {
            if (_id == buffHudIcons[i].id)
                return buffHudIcons[i].icon;
        }

        return null;
    }

    #endregion

    #region HUD_RelicSkill Logic

    public void ApplyRelicSkillHud(in RelicSkillHudSignal _signal)
    {
        if (ERelicSkillHudId.MeteorShower == _signal.id)
        {
            bMeteorUnlocked = _signal.bUnlocked;

            if (ERelicSkillHudOp.SetCharge == _signal.op)
            {
                meteorCurrent = _signal.current;
                meteorMax = 0 < _signal.max ? _signal.max : 1;
            }
            else if (ERelicSkillHudOp.Trigger == _signal.op)
            {
                meteorCurrent = 0;
            }

            ApplyRelicSignalToGauge(hudMeteorShowerGauge, bMeteorUnlocked, meteorCurrent, meteorMax, in _signal);
            return;
        }

        if (ERelicSkillHudId.Earthquake == _signal.id)
        {
            bQuakeUnlocked = _signal.bUnlocked;

            if (ERelicSkillHudOp.SetCharge == _signal.op)
            {
                quakeCurrent = _signal.current;
                quakeMax = 0 < _signal.max ? _signal.max : 1;
            }
            else if (ERelicSkillHudOp.Trigger == _signal.op)
            {
                quakeCurrent = 0;
            }

            ApplyRelicSignalToGauge(hudEarthquakeGauge, bQuakeUnlocked, quakeCurrent, quakeMax, in _signal);
        }
    }

    private static void ApplyRelicSignalToGauge(HUD_RelicSkillGauge _gauge, bool _bUnlocked,
        int _current, int _max, in RelicSkillHudSignal _signal)
    {
        if (null == _gauge)
            return;

        bool _bVisible = true == _bUnlocked;
        bool _bBecameVisible = true == _bVisible && false == _gauge.IsUnlocked;

        // 쿨타임 음영은 숨겨져 있어도 시각 기준으로 맞춰 둔다(다시 보일 때 남은 만큼 그려진다)
        if (ERelicSkillHudOp.SetCharge == _signal.op || ERelicSkillHudOp.Trigger == _signal.op)
        {
            _gauge.SetCooldown(_signal.cooldownRemaining, _signal.cooldownTotal);
        }

        _gauge.SetUnlocked(_bVisible);

        if (ERelicSkillHudOp.Trigger == _signal.op)
        {
            _gauge.PlayTriggered(_signal.duration);
            return;
        }

        if (ERelicSkillHudOp.SetCharge == _signal.op || true == _bBecameVisible)
        {
            _gauge.SetCharge(_current, _max, _bBecameVisible);
        }
    }

    private void RefreshRelicSkillHudVisibility()
    {
        SyncSingleRelicGauge(hudMeteorShowerGauge, true == bMeteorUnlocked, meteorCurrent, meteorMax);
        SyncSingleRelicGauge(hudEarthquakeGauge, true == bQuakeUnlocked, quakeCurrent, quakeMax);
    }

    private static void SyncSingleRelicGauge(HUD_RelicSkillGauge _gauge, bool _bVisible, int _current, int _max)
    {
        if (null == _gauge)
            return;

        bool _bBecameVisible = true == _bVisible && false == _gauge.IsUnlocked;
        _gauge.SetUnlocked(_bVisible);

        if (true == _bVisible)
        {
            _gauge.SetCharge(_current, _max, _bBecameVisible);
        }
    }

    #endregion

    #region HUD_Stemina Logic

    private void Init_HUDScreenBlood()
    {
        hudScreenBlood = Instantiate(hudScreenBloodPrefab, uiRoot.transform).GetComponent<HUD_ScreenBlood>();

        if (null != hudScreenBlood)
        {
            hudScreenBlood.Initialize();
            hudScreenBlood.transform.SetAsLastSibling();
        }
    }

    private void Init_HUDStaminaBar()
    {
        GameObject _staminaObject = Instantiate(hudSteminaBarPrefab, moveHUD.transform);
        HUD_StaminaGroup _group = _staminaObject.GetComponent<HUD_StaminaGroup>();

        // 스태미나 + 버프 조합 프리팹이면 그룹이 둘을 함께 초기화한다. 단독 스태미나 프리팹이면 기존 방식 그대로.
        if (null != _group)
        {
            _group.Initialize(hudScreenBlood);
            hudStaminaBar = _group.Stamina;
            hudBuffBar = _group.BuffBar;
            hudDashGauge = _group.DashGauge;
            hudMeteorShowerGauge = _group.MeteorShowerGauge;
            hudEarthquakeGauge = _group.EarthquakeGauge;

            RefreshRelicSkillHudVisibility();

            // 캐릭터 바인딩이 HUD 생성보다 먼저였다면 그때 받은 대시 상태를 지금 반영한다
            if (null != dashState)
                UpdateDashCharges(bDashShownUnlocked, dashShownCharges, dashShownMax);
            return;
        }

        hudStaminaBar = _staminaObject.GetComponent<HUD_Stemina>();

        if (null != hudStaminaBar)
        {
            hudStaminaBar.Initialize(hudScreenBlood);
        }
    }

    private void Init_HUDDirIndicator()
    {
        if (null == hudDirIndicator)
            hudDirIndicator = Instantiate(hudDirectionalIndicatorPrefab, uiRoot.transform).GetComponent<HUD_DirIndicator>();

        if (null != hudDirIndicator)
        {
            hudDirIndicator.Initialize();
        }
    }

    private void Init_HUDMessage()
    {
        if (null == hudMessage)
        {
            hudMessage = Instantiate(hudMessagePrefab, viewCtx.overlayCanvas.transform).GetComponent<HUD_Message>();
            // OverlayRoot(Clone) 보다 위(이전)에 배치하여 ResultUI 등 팝업류가 HUD_Message 위에 그려지게 함
            hudMessage.transform.SetSiblingIndex(1);
        }

        if (null != hudMessage)
        {
            hudMessage.Initialize(viewCtx?.localizationManager);
            hudMessage.PlayCompletedEvent -= OnDungeonMessageCompleted;
            hudMessage.PlayCompletedEvent += OnDungeonMessageCompleted;
        }
    }

    private void OnDungeonMessageCompleted()
    {
        DungeonMessageCompletedEvent?.Invoke();
    }


    private void UsedSteminaEvent(float _currentStemina, float _maxStemina)
    {
        float newRatio = _currentStemina / _maxStemina;
        hudStaminaBar?.UpdateValue(Mathf.Clamp01(newRatio));
    }

    /// <summary>
    /// 스태미나 무적 구간 시작(true) / 종료(false). 원인별로 온다(EStaminaInvincibleSource 참고).
    /// </summary>
    public void StaminaInvincibleStateChanged(EStaminaInvincibleSource _source, bool _bInvincible)
    {
        // ?. 대신 Unity null 비교를 쓴다. 휴식 구역 이탈 알림은 씬 언로드 중 차량의 OnDisable에서도 오는데,
        // 그때 게이지가 먼저 파괴됐으면 ?.는 걸러내지 못한다(파괴된 오브젝트는 C# 참조로는 null이 아니다).
        if (null != hudStaminaBar)
            hudStaminaBar.SetInvincible(_source, _bInvincible);
    }

    #endregion

    //무기 모드 변환 시 호출. 기본값은 Axe
    public void WeaponModeChanged(WeaponMode _currentWeaponMode, bool _isMapChanged = false)
    {

    }

    public override void Refresh()
    {
        if (null != hudEquipment)
        {
            hudEquipment.UpdateAxeDurability();
        }
    }

    public void SetCurrentMapType(MapType _currentMapType, ForestType _currentForestType)
    {
        currentMapType = _currentMapType;
        currentForestType = _currentForestType;

        bool bTown = MapType.Town == currentMapType;

        if (true == bTown)
        {
            hudDirIndicator?.OnHide();
        }

        ChangedActiveStateEquipment(bTown);
        ChangedActiveStateStemina(bTown);
        RefreshRelicSkillHudVisibility();

        // 과열 게이지는 맵이 바뀌는 순간 일단 화면 밖에 대기시키고, HUD가 다 올라온 뒤(HUDGoUp 완료) 튀어 오르게 한다.
        hudEquipment?.SetHeatGaugeVisible(false, false);
    }

    #region HUD_HeatGauge Logic

    // "예열" 특성(입장하자마자 과열 수치를 받는 특성, 아무 스테이지에서나 사용 가능)이 켜져 있는지.
    private bool bPreheatActive;

    /// <summary>
    /// [연결 자리] "예열" 특성이 켜지고 꺼질 때 부른다. 특성이 아직 없으므로 지금은 아무도 부르지 않는다.
    /// 특성이 생기면 그 SkillCommand(Execute / Undo) → 신호 → GameplayUICoordinator → 이 메서드 순서로 이어 주면 된다.
    /// 던전 안에서 바뀌면 그 자리에서 등장 / 퇴장 연출을 한다. 입장 시 과열 수치를 실제로 부여하는 일은 특성 쪽이 맡는다.
    /// </summary>
    public void SetPreheatActive(bool _bActive)
    {
        if (_bActive == bPreheatActive)
            return;

        bPreheatActive = _bActive;

        if (MapType.Town != currentMapType)
            hudEquipment?.SetHeatGaugeVisible(IsHeatGaugeRequired(), true);
    }

    // 4스테이지(MagmaForest)는 맵 규칙으로 과열이 쌓이고, 다른 스테이지는 "예열" 특성이 있을 때만 과열이 있다.
    // 마을에서는 보이지 않는다.
    private bool IsHeatGaugeRequired()
    {
        if (MapType.Town == currentMapType)
            return false;

        return MapType.MagmaForest == currentMapType || true == bPreheatActive;
    }

    private void ShowHeatGaugeIfRequired()
    {
        if (true == IsHeatGaugeRequired())
            hudEquipment?.SetHeatGaugeVisible(true, true);
    }

    #endregion

    private void ChangedActiveStateEquipment(bool _isTwon)
    {
        if (null == hudEquipment)
            return;

        //WeaponModeChanged(WeaponMode.Axe, !_isTwon);
        hudEquipment.gameObject.SetActive(!_isTwon);

        if (!_isTwon)
            Refresh();
    }

    private void ChangedActiveStateStemina(bool _isTwon)
    {
        // 버프 줄도 마을에서는 숨긴다. 숨기기 전에 남은 버프/입자를 비워 다음 던전에서 이어 보이지 않게 한다.
        if (null != hudBuffBar)
        {
            if (true == _isTwon)
                hudBuffBar.Clear();

            hudBuffBar.gameObject.SetActive(!_isTwon);
        }

        if (null == hudStaminaBar)
            return;

        hudStaminaBar.SetActivate(!_isTwon);
    }

    public void OffroadSpawned(IOffroadProvider _offroadProvider)
    {
        hudDirIndicator?.SetTarget(_offroadProvider.transform);
    }

    public void HUDGoDown()
    {
        Sound.PlayUI(SoundID.HUDDown);

        hudDirIndicator?.OnHide();

        if (null != hudScreenBlood)
            hudScreenBlood.ResetAnimation(false);

        if (null != omp)
        {
            // 올라가는 모션이 재생 중이라면 강제 종료하여 모션 중첩을 방지합니다.
            omp.SettingEntryMotion(goUpEntry, true, true);
            goDownEntry = omp.Play(mapTransitionMotionTag, bReset: true);
        }

        // HUD가 내려가는 동안 과열 게이지도 함께 아래로 빠진다(보이지 않던 상태면 아무 일도 없다).
        // 올라가는 모션을 끊을 때 그 완료 콜백이 게이지를 띄울 수 있으므로 모션 처리 뒤에 숨긴다.
        hudEquipment?.SetHeatGaugeVisible(false, true);
    }

    /// <param name="_onCompleted">HUD가 완전히 다 올라온 시점에 호출된다. 모션이 없으면 즉시 호출된다.</param>
    /// <param name="_bSuppressDungeonStateBanner">MainMenu → Dungeon 튜토리얼의 최초 HUD 노출처럼, 던전 상태 배너(HUD_Message)를
    /// 띄우면 안 되는 경우 true로 넘긴다.</param>
    public void HUDGoUp(Action _onCompleted = null, bool _bSuppressDungeonStateBanner = false)
    {
        Sound.PlayUI(SoundID.HUDUp);

        if (null != omp)
        {
            // 내려가는 모션이 재생 중이라면 강제 종료하여 모션 중첩을 방지합니다.
            omp.SettingEntryMotion(goDownEntry, true, true);
            // 과열 게이지는 HUD가 다 올라온 뒤에 튀어 오른다(올라오는 모션과 겹치면 쫀득함이 묻힌다).
            goUpEntry = omp.PlayBackward(mapTransitionMotionTag, _onComplete: () =>
            {
                ShowHeatGaugeIfRequired();
                _onCompleted?.Invoke();
            }, bReset: true);
        }
        else
        {
            ShowHeatGaugeIfRequired();
            _onCompleted?.Invoke();
        }

        if (MapType.Town != currentMapType)
        {
            if (false == _bSuppressDungeonStateBanner)
                hudMessage?.Play();

            hudDirIndicator?.ShowAfterDelay(dirIndicatorShowDelay);
        }
    }

    //Dungeon State가 선언됨. 
    public void DungeonStateDeclared(MapType _mapType, ForestType _forestType, DungeonState _dungeonState)
    {
        hudMessage?.SetMessage(_forestType, _dungeonState);
    }
}
