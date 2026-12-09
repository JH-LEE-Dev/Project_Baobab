using System.Collections.Generic;
using PresentationLayer.ObjectSystem;
using UnityEngine;

/// <summary>
/// 유닛(나무, 동물 등)의 상태를 나타내는 UI 요소(HP 바, 차지 바 등)를 관리하는 UIView 클래스입니다.
/// 풀링 시스템을 통해 효율적으로 UI 요소를 생성하고 재사용합니다.
/// </summary>
public class UIView_Unit : UIView
{
    // //외부 의존성
    private ICharacter character;

    // //내부 의존성
    [Header("UI References")]
    [SerializeField] private Transform uiRoot;
    [SerializeField] private GameObject hpBarPrefab;
    [SerializeField] private GameObject interactionUnitPrefab;
    [SerializeField] private GameObject speechBubbleUnitPrefab;
    [Tooltip("캐릭터 발 밑에 뜨는 대시 충전 게이지(UI_DashCharaGauge). 비워 두면 만들지 않는다.")]
    [SerializeField] private GameObject dashGaugePrefab;
    [SerializeField] private float speechBubbleDuration = 3.5f;
    [SerializeField] private float speechBubbleCooldown = 3.5f;

    [Header("Offset Settings")]
    [SerializeField] private Vector2 interactionYOffset = new Vector2(0.0f, 0.75f);
    [SerializeField] private Vector2 speechBubbleYOffset = new Vector2(0.0f, 0.5f);
    [Tooltip("캐릭터 발 밑 중앙 기준 대시 게이지 오프셋(월드 단위)")]
    [SerializeField] private Vector2 dashGaugeOffset = new Vector2(0.0f, -0.2f);
    [SerializeField] private float treesYOffset = 1.5f;
    [SerializeField] private float animalsYOffset = 1.5f;

    [Header("Display Settings")]
    [SerializeField] private float hpBarShowDuration = 2.0f;
    [SerializeField] private float hpBarDeadShowDelay = 0.2f;

    [Header("HP Bar Pool Settings")]
    [Tooltip("동시에 떠 있을 수 있는 HP 바의 상한. 과열 충격파처럼 수백 그루가 한 번에 맞아도 이 수를 넘겨 새 바를 만들지 않는다(그 이상은 읽을 수도 없고 캔버스 리빌드만 키운다).")]
    [SerializeField] private int maxActiveHpBars = 64;
    [Tooltip("로딩 때 미리 만들어 두는 HP 바 개수. 상한(maxActiveHpBars)과 같게 두면 플레이 중 Instantiate가 일어나지 않는다.")]
    [SerializeField] private int prewarmHpBarCount = 64;
    [Tooltip("화면 밖 대상에게는 새 HP 바를 만들지 않는다. 화면 가장자리에서 이 비율만큼 바깥까지는 화면 안으로 본다.")]
    [SerializeField] private float hpBarViewportMargin = 0.15f;

    [Header("Localization Settings")]
    [SerializeField] private int speechBubbleJsonId = 5;

    private Dictionary<object, HUD_ShieldHPBar> activeHpBars = new Dictionary<object, HUD_ShieldHPBar>(64);
    private List<HUD_ShieldHPBar> hpBarPool = new List<HUD_ShieldHPBar>(32);
    private System.Action<HUD_ShieldHPBar> returnToPoolAction;
    // 상한이 찼을 때 자리를 넘겨받을 바 후보(TryReclaimBar가 프레임마다 한 번 화면 밖·화면 안으로 나눠 모은다).
    private readonly List<HUD_ShieldHPBar> offViewBarCandidates = new List<HUD_ShieldHPBar>(64);
    private readonly List<HUD_ShieldHPBar> visibleBarCandidates = new List<HUD_ShieldHPBar>(64);
    private int reclaimScanFrame = -1;
    private int visibleReclaimsThisFrame = 0;
    // 화면 안 바는 마지막 갱신에서 이 시간(초)이 지나야 넘겨준다(방금 맞은 바를 지키고, 같은 나무들끼리 바를 빼앗는 반복을 막는다).
    private const float HP_BAR_VISIBLE_RECLAIM_MIN_AGE = 0.5f;
    // 한 프레임에 화면 안 바를 넘겨주는 최대 횟수(광역 피격 프레임에 바를 대량으로 갈아 끼우는 비용을 막는다).
    private const int HP_BAR_VISIBLE_RECLAIM_PER_FRAME = 2;


    private UI_InteractionUnit interactionUnit;
    private UI_SpeechBubble speechBubble;
    private UI_DashCharaGauge dashGauge;

    //private bool isInitialOpen = false;

    // //퍼블릭 초기화 및 제어 메서드

    public override void Initialize(UIViewContext _ctx)
    {
        base.Initialize(_ctx);

        returnToPoolAction = ReturnHPBarToPool;

        InitHPBarPool();
        InitInteractionUnit();
        InitSpeechBubbleUnit();
        InitDashGauge();

        if (null != viewCtx?.localizationManager)
        {
            viewCtx.localizationManager.OnLanguageChanged -= RefreshSpeechBubbleText;
            viewCtx.localizationManager.OnLanguageChanged += RefreshSpeechBubbleText;
        }
    }

    public override void OnDestroy()
    {
        dashGauge?.Unbind();

        if (null != viewCtx?.localizationManager)
            viewCtx.localizationManager.OnLanguageChanged -= RefreshSpeechBubbleText;

        base.OnDestroy();
    }

    public void SetCharacter(ICharacter _character)
    {
        character = _character;

        if (null != character)
        {
            IAxeComponent axeComponent = character.armComponent?.axeComponent;
            if (null != axeComponent)
            {
                axeComponent.DurabilityEmptyEvent -= AxeDurabilityEmpty;
                axeComponent.DurabilityEmptyEvent += AxeDurabilityEmpty;
                axeComponent.DurabilityRestoredEvent -= AxeDurabilityRestored;
                axeComponent.DurabilityRestoredEvent += AxeDurabilityRestored;
            }

            interactionUnit?.SetTarget(character.GetTransform(), interactionYOffset);
            speechBubble?.SetTarget(character.GetTransform(), speechBubbleYOffset);

            // 캐릭터 발 밑 대시 게이지: 상류 IDashState를 그대로 읽는다(해금/횟수/충전 진행도).
            if (null != dashGauge)
            {
                dashGauge.SetTarget(character.GetTransform(), dashGaugeOffset);
                dashGauge.Bind(character.dashState);
            }
        }
    }

    public void TreeGetHit(ITreeObj _treeObj)
    {
        if (null == _treeObj)
            return;

        ProcessUnitHit(_treeObj, _treeObj.health, _treeObj.bDead, _treeObj.GetTransform(), treesYOffset, true);

        // Compare this hit's actual HP loss, including the first hit before a bar existed.
        // Shield-only damage and accumulated small hits do not trigger the shake.
        float _maxHp = _treeObj.health.GetMaxHealth();
        float _hpLost = _treeObj.health.GetPrevHealth() - _treeObj.health.GetCurrentHealth();
        if (0.0f < _maxHp && _hpLost >= _maxHp * 0.4f
            && activeHpBars.TryGetValue(_treeObj, out HUD_ShieldHPBar _bar)
            && Time.frameCount != _bar.LastRevivalFrame)
        {
            _bar.PlayImpactShake();
        }
    }

    /// <summary>
    /// 나무가 보석 단계(황금/다이아/무지개)로 변한 순간 호출됩니다. 어떤 나무가 변했는지 전달받습니다.
    /// 이 시점에 나무는 죽지 않고 체력이 100%로 회복된 상태이므로, HP Bar를 갱신해 회복된 값을 보여줍니다.
    /// </summary>
    public void TreeGemTransformed(ITreeObj _treeObj)
    {
        if (null == _treeObj)
            return;

        if (false == activeHpBars.TryGetValue(_treeObj, out HUD_ShieldHPBar _bar))
        {
            // 일반 피격과 같은 기준을 적용한다. 화면 밖이거나 이미 상한만큼 떠 있으면 새 바를 만들지 않는다
            // (전환 연출 자체는 나무 쪽 VFX가 맡고, 이 바는 회복된 체력을 보여 주는 보조 표시다).
            Transform _treeTf = _treeObj.GetTransform();
            if (null == _treeTf || false == IsInsideCameraView(_treeTf.position))
                return;

            if (activeHpBars.Count >= maxActiveHpBars && false == TryReclaimBar(true))
                return;

            _bar = GetHPBarFromPool();
            if (null == _bar)
                return;

            float _maxHp = _treeObj.health.GetMaxHealth();
            float _prevRatio = 0.0f < _maxHp ? Mathf.Clamp01(_treeObj.health.GetPrevHealth() / _maxHp) : 1.0f;
            float _maxSp = _treeObj.health.GetMaxSP();
            float _prevSpRatio = 0.0f < _maxSp ? Mathf.Clamp01(_treeObj.health.GetPrevSP() / _maxSp) : 0.0f;
            bool _useShield = 0.0f < _maxSp;

            _bar.SetOwner(_treeObj, _prevRatio, _prevSpRatio, _useShield);
            activeHpBars.Add(_treeObj, _bar);
        }

        Transform _tf = _treeObj.GetTransform();
        if (null != _tf)
        {
            _bar.Setup(_tf.gameObject, treesYOffset, hpBarShowDuration);
            _bar.PlayTreeRevivalPresentation(_treeObj.gemStage, 1.0f);

            // 한 방에 변환되는 나무는 여기서 바가 새로 만들어지므로 반환 콜백이 없다. 이후 숨김이 끝나도 풀로 돌아가지 못하고
            // activeHpBars에 죽은 나무 키로 남는 것을 막기 위해 항상 콜백을 걸어 둔다.
            _bar.TriggerActive(returnToPoolAction);
        }
    }

    public void AnimalGetHit(IAnimalObj _animalObj)
    {
        if (null == _animalObj)
            return;

        ProcessUnitHit(_animalObj, _animalObj.health, _animalObj.bDead, _animalObj.GetTransform(), animalsYOffset, true);
    }

    /// <summary>
    /// 나무의 쉴드 회복 중 지속적으로 호출하여 HP Bar를 갱신하고 노출 시간을 유지시킵니다.
    /// </summary>
    public void TreeShieldRecovering(ITreeObj _treeObj)
    {
        if (null == _treeObj)
            return;

        // 보호막 회복은 맞은 것이 아니므로 화면 안 다른 바를 넘겨받지 않는다(회복 중인 나무가 많으면 매 프레임 바를 빼앗는 반복이 된다).
        ProcessUnitHit(_treeObj, _treeObj.health, false, _treeObj.GetTransform(), treesYOffset, false);
    }

    public void WeaponModeChanged(WeaponMode _currentWeaponMode)
    {
    }

    public void DependencyInjection(IReadOnlyList<ITreeObj> _trees)
    {
        // NOTE: GameplayUIManager 구조 유지를 위해 정의만 둡니다.
    }

    // //프라이빗 메서드

    private void InitHPBarPool()
    {
        if (null == hpBarPrefab || null == hpBarPool)
            return;

        for (int _i = 0; prewarmHpBarCount > _i; _i++)
        {
            HUD_ShieldHPBar _bar = CreateNewHPBar();

            if (null != _bar)
            {
                hpBarPool.Add(_bar);
                _bar.OnHide(_bSkip: true);
            }
        }
    }

    private void InitInteractionUnit()
    {
        if (null == interactionUnitPrefab)
            return;

        interactionUnit = Instantiate(interactionUnitPrefab, uiRoot.transform).GetComponent<UI_InteractionUnit>();

        if (null != interactionUnit)
        {
            InputManager _inputMgr = null != viewCtx ? viewCtx.inputManager : null;
            interactionUnit.Initialize(_inputMgr);
        }
    }

    private void InitDashGauge()
    {
        if (null == dashGaugePrefab)
            return;

        dashGauge = Instantiate(dashGaugePrefab, uiRoot.transform).GetComponent<UI_DashCharaGauge>();
    }

    private void InitSpeechBubbleUnit()
    {
        if (null == speechBubbleUnitPrefab)
            return;

        speechBubble = Instantiate(speechBubbleUnitPrefab, uiRoot.transform).GetComponent<UI_SpeechBubble>();

        if (null != speechBubble)
        {
            speechBubble.Initialize();
            speechBubble.SetDuplicateCooldown(speechBubbleCooldown);
            speechBubble.Hide(true);
        }
    }

    private HUD_ShieldHPBar CreateNewHPBar()
    {
        GameObject _obj = Instantiate(hpBarPrefab, null != uiRoot ? uiRoot : this.transform);
        
        if (null == _obj)
            return null;

        HUD_ShieldHPBar _bar = _obj.GetComponent<HUD_ShieldHPBar>();
        
        if (null != _bar)
            _bar.Initialize();
            
        _obj.SetActive(false);

        return _bar;
    }

    // _bRealHit: 진짜 피격이면 true. 상한이 찼을 때 화면 안의 오래된 바까지 넘겨받을 수 있다(보호막 회복 갱신은 false).
    private void ProcessUnitHit(object _owner, IHealthComponent _health, bool _bDead, Transform _tf, float _yOffset, bool _bRealHit)
    {
        if (null == _owner || null == _health || null == _tf)
            return;

        if (true == activeHpBars.TryGetValue(_owner, out HUD_ShieldHPBar _bar))
        {
            if (_owner is ITreeObj _treeObj)
                _bar.SetGradeByGemStage(_treeObj.gemStage);

            // 변환 직후 같은 프레임의 중복 갱신은 건너뛰되, 같은 프레임에 죽은 경우에는 숨김 처리를 건너뛰면 안 된다.
            if (false == _bDead && Time.frameCount == _bar.LastRevivalFrame)
                return;

            UpdateHPBarState(_bar, _health, _bDead, _tf, _yOffset);
        }
        else
        {
            if (true == _bDead)
                return;

            // 화면 밖 대상의 바는 사용자가 볼 수 없으므로 만들지 않는다(충격파로 맞은 수백 그루의 바 생성/활성화 비용 절감).
            // 이미 바가 있는 대상은 위 분기에서 그대로 갱신된다.
            if (false == IsInsideCameraView(_tf.position))
                return;

            // 화면 안이라도 이미 상한만큼 떠 있으면 새 바를 만들지 않는다. 기존 바는 위 분기에서 계속 갱신되고,
            // 숨김이 끝나 풀로 돌아간 만큼 자리가 비면 다음 피격부터 다시 만든다.
            // 단, 상한을 채운 바 중 화면 밖으로 나간 바나 화면 안에서 오래 안 맞은 바가 있으면 그 자리를 넘겨받는다(아래 TryReclaimBar).
            if (activeHpBars.Count >= maxActiveHpBars && false == TryReclaimBar(_bRealHit))
                return;

            HUD_ShieldHPBar _newBar = GetHPBarFromPool();
            
            if (null != _newBar)
            {
                float _maxHp = _health.GetMaxHealth();
                float _prevRatio = 0.0f < _maxHp ? Mathf.Clamp01(_health.GetPrevHealth() / _maxHp) : 1.0f;
                float _maxSp = _health.GetMaxSP();
                float _prevSpRatio = 0.0f < _maxSp ? Mathf.Clamp01(_health.GetPrevSP() / _maxSp) : 0.0f;
                bool _useShield = 0.0f < _maxSp;

                _newBar.SetOwner(_owner, _prevRatio, _prevSpRatio, _useShield);

                if (_owner is ITreeObj _treeObj)
                    _newBar.SetGradeByGemStage(_treeObj.gemStage);

                activeHpBars.Add(_owner, _newBar);
                UpdateHPBarState(_newBar, _health, _bDead, _tf, _yOffset);
            }
        }
    }

    private void UpdateHPBarState(HUD_ShieldHPBar _bar, IHealthComponent _health, bool _bDead, Transform _tf, float _yOffset)
    {
        _bar.Setup(_tf.gameObject, _yOffset, hpBarShowDuration);

        float _currentHp = _health.GetCurrentHealth();
        float _maxHp = _health.GetMaxHealth();
        float _ratio = 0.0f < _maxHp ? Mathf.Clamp01(_currentHp / _maxHp) : 0.0f;
        
        float _currentSp = _health.GetCurrentSP();
        float _maxSp = _health.GetMaxSP();
        float _spRatio = 0.0f < _maxSp ? Mathf.Clamp01(_currentSp / _maxSp) : 0.0f;

        _bar.UpdateValues(_ratio, _spRatio);
        
        // bDead 타이밍 보완: 실제 체력이 0 이하인 경우도 사망으로 간주
        bool _isDead = (true == _bDead || 0.0f >= _currentHp);

        if (true == _isDead)
        {
            // 반환 콜백이 비어 있는 바(변환 시점에 새로 만들어진 바 등)도 숨김이 끝나면 풀로 돌아가도록 보장한다.
            _bar.TriggerActive(returnToPoolAction);
            _bar.OnHide(hpBarDeadShowDelay);
            return;
        }

        _bar.TriggerActive(returnToPoolAction);
    }

    // 월드 위치가 메인 카메라 화면(+여유 마진) 안인지. 카메라를 못 찾으면 판정하지 않고 true를 돌려 바를 항상 만든다.
    private bool IsInsideCameraView(Vector3 _worldPos)
    {
        Camera _camera = null != CameraFinder.Instance ? CameraFinder.Instance.PPMainCamera : null;
        if (null == _camera)
            return true;

        Vector3 _viewport = _camera.WorldToViewportPoint(_worldPos);
        float _min = -hpBarViewportMargin;
        float _max = 1.0f + hpBarViewportMargin;
        return 0.0f < _viewport.z && _min <= _viewport.x && _viewport.x <= _max && _min <= _viewport.y && _viewport.y <= _max;
    }

    // 상한(maxActiveHpBars)이 찼을 때 떠 있는 바 하나를 풀로 돌려 자리를 비운다. 비웠으면 true.
    //
    // [왜] 마그마 숲처럼 광역 피격이 잦으면 바가 상한을 채운 채로 계속 연장되어, 그동안 새로 맞은 나무에는 바가 안 떴다
    //   (3단계 최대 부하 실측: 30초에 화면 안 피격 252번이 바 없이 지나감). 상한은 그대로 두고 덜 중요한 바의 자리를 넘겨준다.
    // [순서] 1) 화면 밖으로 나간 바(보이지 않음. 상한에 닿은 프레임에서 바의 약 29%) 2) 화면 안에서 가장 오래 안 맞은 바
    //   (숨김 예정 시각이 가장 이른 바 - 원래도 곧 사라질 바가 조금 일찍 사라진다). 2)는 진짜 피격일 때만 한다(_bAllowVisible).
    // [지키는 바] 숨는 중인 바(끝나면 스스로 돌아가고, 숨김 모션 중간에 다시 쓰면 반환 콜백이 꼬일 수 있음), 보석 변환 연출 중인 바,
    //   숨김 타이머가 멈춘 바, 그리고 화면 안 바 중 마지막 갱신이 HP_BAR_VISIBLE_RECLAIM_MIN_AGE초 안인 바.
    // [반복 막기] 화면 안 바 넘기기는 프레임당 HP_BAR_VISIBLE_RECLAIM_PER_FRAME번까지. 화면 안 나무 수십 그루가 계속 맞는 동안
    //   바를 서로 빼앗아 프레임마다 대량으로 갈아 끼우는 일이 없도록, 최근에 갱신된 바를 지키는 조건과 함께 횟수를 묶는다.
    // [기준] 화면 판정은 바 자체의 위치(나무 위 yOffset 자리)로, 새 바를 만들 때와 같은 함수(IsInsideCameraView)를 쓴다.
    // [비용] 상한이 찬 상태에서 새 바가 필요할 때만, 프레임마다 한 번 떠 있는 바(최대 64개)를 훑어 후보를 나눠 둔다.
    private bool TryReclaimBar(bool _bAllowVisible)
    {
        if (reclaimScanFrame != Time.frameCount)
        {
            reclaimScanFrame = Time.frameCount;
            visibleReclaimsThisFrame = 0;
            offViewBarCandidates.Clear();
            visibleBarCandidates.Clear();

            foreach (KeyValuePair<object, HUD_ShieldHPBar> _pair in activeHpBars)
            {
                HUD_ShieldHPBar _candidate = _pair.Value;
                if (null == _candidate || true == _candidate.IsHiding)
                    continue;

                if (false == IsInsideCameraView(_candidate.transform.position))
                    offViewBarCandidates.Add(_candidate);
                else
                    visibleBarCandidates.Add(_candidate);
            }
        }

        // 1) 화면 밖 바
        while (0 < offViewBarCandidates.Count)
        {
            int _last = offViewBarCandidates.Count - 1;
            HUD_ShieldHPBar _candidate = offViewBarCandidates[_last];
            offViewBarCandidates.RemoveAt(_last);

            // 같은 프레임 안에서 이미 돌아갔거나 다른 나무에 다시 쓰였거나(그러면 화면 안 새 나무 자리로 옮겨 있다) 숨기 시작한 바는 건너뛴다.
            if (false == IsLiveBar(_candidate) || true == IsInsideCameraView(_candidate.transform.position))
                continue;

            ReturnHPBarToPool(_candidate);
            return true;
        }

        // 2) 화면 안에서 가장 오래 안 맞은 바
        if (false == _bAllowVisible || HP_BAR_VISIBLE_RECLAIM_PER_FRAME <= visibleReclaimsThisFrame)
            return false;

        // 숨김 예정 시각이 이 값보다 늦으면 최근 MIN_AGE초 안에 갱신된 바다(갱신 때 hideAt = 그 시각 + hpBarShowDuration).
        float _latestHideAt = Time.time + hpBarShowDuration - HP_BAR_VISIBLE_RECLAIM_MIN_AGE;
        int _bestIndex = -1;
        float _bestHideAt = float.MaxValue;

        for (int _i = 0; _i < visibleBarCandidates.Count; _i++)
        {
            HUD_ShieldHPBar _candidate = visibleBarCandidates[_i];
            if (false == IsLiveBar(_candidate) || true == _candidate.IsSpecialRecovering || false == _candidate.IsHideTimerActive)
                continue;

            float _hideAt = _candidate.HideAtTime;
            if (_hideAt > _latestHideAt || _hideAt >= _bestHideAt)
                continue;

            _bestIndex = _i;
            _bestHideAt = _hideAt;
        }

        if (0 > _bestIndex)
            return false;

        HUD_ShieldHPBar _victim = visibleBarCandidates[_bestIndex];
        visibleBarCandidates.RemoveAt(_bestIndex);
        visibleReclaimsThisFrame++;
        ReturnHPBarToPool(_victim);
        return true;
    }

    // 아직 자기 주인 자리에 떠 있고 숨는 중이 아닌 바인지(같은 프레임에 풀로 돌아갔거나 다른 주인에게 다시 쓰인 경우를 거른다 -
    // 다시 쓰인 바는 새 주인 키로 등록되어 있어 이 검사는 통과하므로, 호출하는 쪽이 위치·갱신 시각으로 한 번 더 거른다).
    private bool IsLiveBar(HUD_ShieldHPBar _bar)
    {
        return null != _bar && null != _bar.Owner && false == _bar.IsHiding
            && true == activeHpBars.TryGetValue(_bar.Owner, out HUD_ShieldHPBar _current)
            && true == ReferenceEquals(_current, _bar);
    }

    private HUD_ShieldHPBar GetHPBarFromPool()
    {
        HUD_ShieldHPBar _bar = null;

        if (0 < hpBarPool.Count)
        {
            int _lastIndex = hpBarPool.Count - 1;
            _bar = hpBarPool[_lastIndex];
            hpBarPool.RemoveAt(_lastIndex);
        }
        else
            _bar = CreateNewHPBar();

        return _bar;
    }

    private void ReturnHPBarToPool(HUD_ShieldHPBar _bar)
    {
        if (null == _bar)
            return;

        if (null != _bar.Owner)
            activeHpBars.Remove(_bar.Owner);

        _bar.OnDespawn();
        hpBarPool.Add(_bar);
    }

    // //유니티 이벤트 함수

    protected override void OnShow()
    {
        base.OnShow();
    }

    protected override void OnHide()
    {
        base.OnHide();
    }

    public void LogContainerInteractStateChanged(bool _state)
    {
        InteractionStateChange(_state);
    }

    public void OffroadContainerInteractStateChanged(bool _state)
    {
        InteractionStateChange(_state);
    }

    public void TentInteractStateChanged(bool _state)
    {
        InteractionStateChange(_state);
    }

    public void OffroadInteractStateChanged(bool _state)
    {
        InteractionStateChange(_state);
    }

    public void RepairBoxInteractStateChanged(bool _state)
    {
        InteractionStateChange(_state);
    }

    public void ShopInteractStateChanged(bool _state)
    {
        InteractionStateChange(_state);
    }

    public void LootPillarInteractStateChanged(bool _state)
    {
        InteractionStateChange(_state);
    }

    public void BlastFurnaceInteractStateChanged(bool _state)
    {
        InteractionStateChange(_state);
    }

    public void PuppyInteractStateChanged(bool _state)
    {
        InteractionStateChange(_state);
    }

    private void InteractionStateChange(bool _state)
    {
        if (true == _state)
        {
            if (null != interactionUnit)
                interactionUnit.ShowInteraction();
        }
        else
        {
            if (null != interactionUnit)
            {
                bool _stopFollowing = (null != character && true == character.bRide);
                interactionUnit.HideInteraction(_bSkip: false, _stopFollowing: _stopFollowing);
            }
        }
    }

    /// <summary>
    /// 인벤토리가 가득 차 아이템을 못 받았을 때의 말풍선.
    ///
    /// <b>원목 인벤토리와 원석 주머니가 이 하나를 같이 쓴다.</b> 원석 주머니가 가득 차
    /// 바닥의 원석을 못 줍는 순간에도 InventoryManager가 같은 InventoryIsFullEvent를 쏜다
    /// (InventoryManager.ReserveGemOre). 그래서 지금은 두 가지 한계가 있다.
    ///
    ///   - 문구가 "인벤토리가 가득 찼어요"라 원석 상황에는 어긋난다.
    ///   - 던전 안에서는 ID당 한 번만 노출되므로(UI_SpeechBubble.Play의 enableLock + shownIds),
    ///     원목 인벤토리가 먼저 찼으면 주머니 안내는 그 런 내내 뜨지 않는다. 반대도 마찬가지다.
    ///
    /// 주머니 전용 안내가 필요하면 ESpeechBubbleId에 항목을 하나 더 만들고 번역문을 채운 뒤,
    /// ReserveGemOre가 쏘는 이벤트를 그쪽으로 갈라주면 된다.
    /// </summary>
    public void InventoryIsFull()
    {
        InventoryRejectedSpeechBubble();
    }

    /// <summary>
    /// 빈칸은 있지만 다른 품목이라 못 넣었을 때. 빈칸이 없을 때(InventoryIsFull)와 같은 말풍선 하나로 묶는다.
    /// </summary>
    public void ItemCantAcquired_Inventory()
    {
        InventoryRejectedSpeechBubble();
    }

    /// <summary>
    /// 인벤토리가 아이템을 받지 못한 모든 경우(빈칸 없음 / 다른 품목)에 공통으로 띄우는 단일 말풍선입니다.
    /// </summary>
    private void InventoryRejectedSpeechBubble()
    {
        int id = (int)ESpeechBubbleId.InventoryFull;
        SpeechBubblePlay(id, viewCtx.localizationManager.GetText(speechBubbleJsonId, id));
    }

    private void AxeDurabilityEmpty()
    {
        int id = (int)ESpeechBubbleId.AxeDurabilityEmpty;
        SpeechBubblePlay(id, viewCtx.localizationManager.GetText(speechBubbleJsonId, id));
    }

    private void AxeDurabilityRestored()
    {
        if (null != speechBubble)
        {
            speechBubble.RemoveShownId((int)ESpeechBubbleId.AxeDurabilityEmpty);
        }
    }

    private void SpeechBubblePlay(int _id, string _text)
    {
        if (null != speechBubble)
            speechBubble.Play(_id, _text, speechBubbleDuration, speechBubbleCooldown);
    }

    /// <summary>
    /// 언어가 바뀌면 말풍선에 채워진 문구를 새 언어로 다시 채웁니다.
    ///
    /// 말풍선 노출 시간과 숨김 모션은 모두 스케일 시간으로 흐르므로, ESC 일시정지 중에는 말풍선이
    /// 떠 있는(또는 반쯤 사라지는) 채로 멈춘다. 그 상태에서 옵션으로 언어를 바꾸면 FontLocalizer가
    /// 폰트만 교체해 이전 언어 문구를 새 폰트로 다시 그리게 되어, 재개해서 사라질 때까지 옛 문구가 남는다.
    /// 다 숨겨진 말풍선도 오브젝트는 활성으로 남아 같은 식으로 다시 조판되므로 함께 갱신한다.
    /// (UI_SpeechBubble.Initialize 주석 참고)
    /// </summary>
    private void RefreshSpeechBubbleText()
    {
        if (null == speechBubble || null == viewCtx?.localizationManager)
            return;

        int _textId = speechBubble.LastTextId;
        if (0 >= _textId)
            return;

        speechBubble.SetText(viewCtx.localizationManager.GetText(speechBubbleJsonId, _textId));
    }

    public void TownStarted()
    {
        if (null != speechBubble)
        {
            speechBubble.ResetSpeechBubble();
            speechBubble.SetLockEnabled(false);
        }
    }

    public void DungeonStarted()
    {
        if (null != speechBubble)
        {
            speechBubble.ResetSpeechBubble();
            speechBubble.SetLockEnabled(true);
        }
    }

    public void InventoryItemToOffroadContainer()
    {
        if (null != speechBubble)
        {
            speechBubble.RemoveShownId((int)ESpeechBubbleId.InventoryFull);
        }
    }

    /// <summary>
    /// 던전 진입 연출(차량 시동 꺼짐 → 캐릭터 하차)이 끝나고 실제로 조작 가능해지는 시점에 호출된다.
    /// CompleteDungeonEntrySignal(InDungeonSystem에서 발행) 수신 시 GameplayUICoordinator를 통해 호출됨.
    /// </summary>
    public void CompleteDungeonEntry()
    {
        interactionUnit?.ShowTutorialKey(TutorialKeyType.Move);
    }

    /// <summary>
    /// 튜토리얼 중 플레이어가 첫 나무를 벌목(CutTree 스텝 완료)한 즉시 호출된다.
    /// GameplayUICoordinator.TutorialStepCompleted(TutorialStepCompletedSignal)에서 step이 CutTree일 때 호출됨.
    /// </summary>
    public void TutorialOffroadResultUIOpened()
    {
        interactionUnit?.HideAllTutorialKeys();
    }

    /// <summary>
    /// 튜토리얼 진행 중(GameplayUICoordinator.bIsTutorialActive)에만 호출된다. AttackComponent의
    /// 공격 범위 안에 나무가 하나도 없다가 처음 감지된 시점에 한 번만 호출되며, 감지된 나무가
    /// 다른 나무로 바뀌거나 매 탐지 주기(0.2초)마다 호출되지는 않는다.
    /// </summary>
    public void TreeDetected()
    {
        interactionUnit?.ShowTutorialKey(TutorialKeyType.Attack);
    }

    /// <summary>
    /// TreeDetected()로 감지가 통지된 뒤, 공격 범위에 감지되어 있던 나무가 전부 사라진 시점에
    /// 한 번만 호출된다(TreeDetected()와 항상 쌍으로 호출됨).
    /// </summary>
    public void TreeDetectionCleared()
    {
        interactionUnit?.ShowTutorialKey(TutorialKeyType.Move);
    }
}
