using System;
using PresentationLayer.UISystem.CustomNumber;
using UnityEngine;
using UnityEngine.UI;

public class UIView_Tent : UIView
{
    // ESC로 닫힐 때는 UIDepthController가 Hide()를 직접 호출해 TentInteractSignal(false) 경로를
    // 거치지 않으므로, 닫힘을 항상 감지하려면 상호작용 토글이 아니라 이 UI 자체의 Hide 시점을 봐야 한다.
    public event Action TentUIClosedEvent;

    private ISkillSystemProvider skillSystemProvider;
    private IMoneyData moneyData;

    [Header("UI References")]
    [SerializeField] private Transform uiRoot;
    [SerializeField] private UI_TentAbilityComponent abilityUIComponent;
    [SerializeField] private RectTransform moneyPivot;
    [SerializeField] private GameObject currencyCounterHUDPrefab;
    [SerializeField] private Sprite costSortingIcon;
    [SerializeField] private KeyIconDatabase costFilterKeyIcons;
    [SerializeField] private Sprite[] costTierGlyphs;

    [Header("Tutorial HUD Presentation")]
    [SerializeField, Min(0.0f)] private float tutorialHUDRevealDelay = 0.2f;
    [SerializeField, Min(0.0f)] private float tutorialHUDFadeDuration = 0.5f;

    private CurrencyCounterHUD coinCounter;
    private AbilityHUD abilityHUD;
    private CanvasGroup abilityHUDCanvasGroup;
    private CanvasGroup coinCounterCanvasGroup;
    private CanvasGroup costFilterCanvasGroup;
    private AbilityCostFilter costFilter;

    private bool isInitialOpen = false;
    private bool playSoundsForCurrentPresentation;
    private bool isUICancelPausedForPresentation;

    // 이 창을 열기 직전의 입력 모드/이동 잠금 상태. 닫을 때 Gameplay·false를 박는 대신 이 값으로 되돌린다.
    //
    // 입력 모드는 스택이 아니라 단일 값이고 PauseMove도 소유자별 잠금이 아니라 단일 bool이라
    // (InputReader.IsMovePaused 참고), 무조건 되돌리면 아직 잠겨 있어야 하는 다른 시스템의 잠금까지
    // 함께 풀린다. UIView_ESC와 같은 방식으로 열기 직전 값을 보존한다.
    //
    // 저장은 OnShow()의 조기 return(isInitialOpen)보다 위에서 한다. OnShow()는 최초 1회 잠금을
    // 걸지 않고 빠져나가는데 OnHide()는 그때도 실행되므로, 그 최초 여닫기가 남이 걸어둔 잠금을
    // 풀어버리지 않으려면 저장이 반드시 return보다 앞서야 한다.
    private EInputMode inputModeBeforeShow = EInputMode.Gameplay;
    private bool bMovePausedBeforeShow = false;
    private bool isTutorialState;
    private bool isTutorialUpgradeAxeQuestUIHidden;
    private bool isTutorialHUDRevealPlaying;
    private float tutorialHUDRevealElapsed;
    private float tutorialHUDAlpha = 1.0f;

    #region Default Logic

    // Tent UI 초기 설정을 진행한다.
    public override void Initialize(UIViewContext _ctx)
    {
        base.Initialize(_ctx);
        InitializeComponents();
        RefreshMoneyTexts(false);
    }

    // Tent UI가 사용하는 하위 컴포넌트들을 초기화한다.
    private void InitializeComponents()
    {
        InitializeCostFilter();
        abilityUIComponent?.Initialize(skillSystemProvider, viewCtx?.inputManager, viewCtx?.localizationManager);
        InitializeMoneyCounters();
        ApplyTutorialHUDAlpha(tutorialHUDAlpha);
    }

    // 외부에서 전달된 스킬 시스템과 재화 데이터를 보관한다.
    public void DependencyInjection(ISkillSystemProvider _skillSystemProvider, IMoneyData _moneyData)
    {
        skillSystemProvider = _skillSystemProvider;
        moneyData = _moneyData;
        abilityUIComponent?.Initialize(skillSystemProvider, viewCtx?.inputManager, viewCtx?.localizationManager);
        RefreshMoneyTexts(false);
    }

    // Tent UI가 사용할 루트 Transform을 찾는다.
    public override void SetupUI()
    {
        base.SetupUI();

        if (uiRoot == null)
            uiRoot = transform;

        if (moneyPivot == null)
            moneyPivot = FindChildByName(transform, "MoneyPivot") as RectTransform;
    }

    private void InitializeCostFilter()
    {
        if (costFilter != null || abilityUIComponent == null || costSortingIcon == null || costTierGlyphs == null ||
            costTierGlyphs.Length != 4 || Array.Exists(costTierGlyphs, sprite => sprite == null))
            return;

        if (moneyPivot == null)
            moneyPivot = FindChildByName(transform, "MoneyPivot") as RectTransform;
        if (moneyPivot == null)
            return;

        var filterObject = new GameObject("Cost Filter", typeof(RectTransform), typeof(Image), typeof(Button),
            typeof(CanvasGroup), typeof(AbilityCostFilter));
        filterObject.layer = moneyPivot.gameObject.layer;
        filterObject.transform.SetParent(moneyPivot.parent, false);
        costFilterCanvasGroup = filterObject.GetComponent<CanvasGroup>();
        costFilter = filterObject.GetComponent<AbilityCostFilter>();
        costFilter.Initialize(moneyPivot, costSortingIcon, costTierGlyphs, costFilterKeyIcons, abilityUIComponent);
        abilityUIComponent.BindCostFilter(costFilter);
    }

    // 능력창이 열려 있는 동안 입력 처리와 상태 갱신을 진행한다.
    public override void Update()
    {
        abilityUIComponent?.Tick();
        UpdateTutorialHUDPresentation();

        InputManager _inputManager = viewCtx?.inputManager;
        bool _canProcessCancel = null == abilityUIComponent ||
                                 true == abilityUIComponent.CanProcessGamepadUICancelThisFrame;

        if (true == IsVisible && null != _inputManager && true == _inputManager.IsGamepadMode &&
            true == _canProcessCancel && true == _inputManager.WasGamepadUICancelPressedThisFrame)
        {
            Hide();
        }
    }

    protected override void OnShow()
    {
        base.OnShow();
        PauseSharedUICancelForPresentation();

        // 반드시 아래의 조기 return과 SetInputMode(UI)/PauseMove(true)보다 먼저 읽는다.
        // (inputModeBeforeShow 주석 참고)
        inputModeBeforeShow = viewCtx?.inputManager?.CurrentInputMode ?? EInputMode.Gameplay;
        bMovePausedBeforeShow = null != viewCtx?.inputManager && viewCtx.inputManager.IsMovePaused;

        Sound.RequestAudioDuck();

        if (false == isInitialOpen)
        {
            isInitialOpen = true;
            return;
        }

        playSoundsForCurrentPresentation = true;
        Sound.PlayUI(SoundID.AbilityOpen);

        viewCtx.inputManager.SetInputMode(EInputMode.UI);
        viewCtx.inputManager.PauseMove(true);

        RefreshMoneyTexts(false);
        ApplyTutorialHUDAlpha(tutorialHUDAlpha);
        abilityUIComponent?.Open();
    }


    protected override void OnHide()
    {
        base.OnHide();
        ResumeSharedUICancelAfterPresentation();

        Sound.ReleaseAudioDuck();

        if (playSoundsForCurrentPresentation)
        {
            Sound.PlayUI(SoundID.ResultUIClose);
            playSoundsForCurrentPresentation = false;
        }

        // Gameplay/false를 박지 않고 열기 직전 값으로 되돌린다. (inputModeBeforeShow 주석 참고)
        // 원래 Gameplay + 잠금 없음이었다면 결과는 종전과 완전히 동일하다.
        viewCtx.inputManager.SetInputMode(inputModeBeforeShow);
        viewCtx.inputManager.PauseMove(bMovePausedBeforeShow);

        abilityUIComponent?.Close();

        TentUIClosedEvent?.Invoke();
    }

    private void PauseSharedUICancelForPresentation()
    {
        if (true == isUICancelPausedForPresentation || null == viewCtx?.inputManager)
            return;

        // B는 이 뷰의 Update에서 전용 입력으로 처리한다. 공용 UICancelEvent까지 살아 있으면
        // UIDepthController가 먼저 Hide를 호출하여 전환 프레임 방어와 포커스 판정을 우회한다.
        viewCtx.inputManager.PauseUICancelKey(true);
        isUICancelPausedForPresentation = true;
    }

    private void ResumeSharedUICancelAfterPresentation()
    {
        if (false == isUICancelPausedForPresentation)
            return;

        viewCtx?.inputManager?.PauseUICancelKey(false);
        isUICancelPausedForPresentation = false;
    }

    #endregion


    #region Money UI

    // 캐릭터가 특정 재화를 획득했을 때 현재 재화 텍스트를 갱신한다.
    public void CharacterEarnMoney(MoneyType _moneyType)
    {
        if (_moneyType != MoneyType.Coin)
            return;

        RefreshMoneyTexts(true);
        if (IsVisible)
            abilityUIComponent?.RequestMoneyVisualRefresh();
    }

    // 캐릭터의 전체 재화 값이 바뀌었을 때 현재 재화 텍스트를 갱신한다.
    public void CharactersMoneyChanged()
    {
        RefreshMoneyTexts(true);
        if (IsVisible)
            abilityUIComponent?.RequestMoneyVisualRefresh();
    }

    // 현재 보유 중인 코인과 당근 수치를 텍스트로 갱신한다.
    private void RefreshMoneyTexts(bool _withMotion)
    {
        InitializeMoneyCounters();

        if (coinCounter == null)
            return;

        long _coinValue = moneyData?.money ?? 0L;
        coinCounter.gameObject.SetActive(true);

        if (_withMotion)
            coinCounter.SetNumberAnimated(_coinValue);
        else
            coinCounter.SetNumber(_coinValue);
    }

    private void InitializeMoneyCounters()
    {
        if (coinCounter != null)
            return;

        if (moneyPivot == null)
            moneyPivot = FindChildByName(transform, "MoneyPivot") as RectTransform;

        if (moneyPivot == null || currencyCounterHUDPrefab == null)
            return;

        GameObject _counterObject = Instantiate(currencyCounterHUDPrefab, moneyPivot);
        _counterObject.name = "CurrencyCounterHUD_Coin";
        SetLayerRecursive(_counterObject, gameObject.layer);

        RectTransform _counterRect = _counterObject.GetComponent<RectTransform>();
        if (null != _counterRect)
        {
            _counterRect.anchorMin = new Vector2(0.0f, 1.0f);
            _counterRect.anchorMax = new Vector2(0.0f, 1.0f);
            _counterRect.pivot = new Vector2(0.0f, 0.5f);
            _counterRect.anchoredPosition = Vector2.zero;
        }

        coinCounter = _counterObject.GetComponent<CurrencyCounterHUD>();
        if (coinCounter == null)
            return;

        coinCounter.Initialize();
        coinCounter.SetMoneyType(MoneyType.Coin);
        coinCounter.SetNumber(0);
        coinCounter.gameObject.SetActive(true);
        coinCounterCanvasGroup = GetOrAddCanvasGroup(coinCounter.gameObject);
        ApplyCanvasGroupAlpha(coinCounterCanvasGroup, tutorialHUDAlpha);
    }

    private Transform FindChildByName(Transform _root, string _name)
    {
        if (_root == null)
            return null;

        if (_root.name == _name)
            return _root;

        for (int i = 0; i < _root.childCount; i++)
        {
            Transform _found = FindChildByName(_root.GetChild(i), _name);
            if (_found != null)
                return _found;
        }

        return null;
    }

    private void SetLayerRecursive(GameObject _target, int _layer)
    {
        if (_target == null)
            return;

        _target.layer = _layer;

        Transform _targetTransform = _target.transform;
        for (int i = 0; i < _targetTransform.childCount; i++)
        {
            SetLayerRecursive(_targetTransform.GetChild(i).gameObject, _layer);
        }
    }

    #endregion


    // Tent UI 정리 시 확장 포인트로 남겨둔다.
    public override void OnDestroy()
    {
        ResumeSharedUICancelAfterPresentation();

        // TentUI는 ESC 뎁스 스택에 등록되는 뷰(bCloseableByESC)라, 파괴 시 등록 해제를
        // 담당하는 base.OnDestroy()를 반드시 거쳐야 한다.
        base.OnDestroy();
    }

    public override void Refresh() //저장 파일 로드할 때 호출됨.
    {
        RefreshMoneyTexts(false);
        abilityUIComponent?.Refresh();
    }

    // Legacy accumulated-value notice is intentionally ignored after AbilityNotice removal.
    public void DeclareSkillAccumulativeValue(SkillAccumulatedValueData _data)
    {
    }

    public void SkillAccumulatedValuePreviewProvided(SkillAccumulatedValueChangeData _data)
    {
        abilityUIComponent?.SkillAccumulatedValuePreviewProvided(_data);
    }

    // 이 TentUI 오픈이 튜토리얼 "도끼를 강화하세요" 스텝 중인지 전달한다. GameplayUICoordinator가
    // TentUI를 열기(Show) 직전에 호출한다.
    public void SetTutorialState(bool _bIsTutorial)
    {
        isTutorialState = _bIsTutorial;
        abilityUIComponent?.SetTutorialState(_bIsTutorial);

        if (false == isTutorialState)
        {
            isTutorialUpgradeAxeQuestUIHidden = false;
            StopTutorialHUDReveal();
            ApplyTutorialHUDAlpha(1.0f);
            return;
        }

        if (isTutorialUpgradeAxeQuestUIHidden)
        {
            if (false == isTutorialHUDRevealPlaying)
                ApplyTutorialHUDAlpha(1.0f);

            return;
        }

        StopTutorialHUDReveal();
        ApplyTutorialHUDAlpha(0.0f);
    }

    // "도끼를 강화하세요" 퀘스트 안내 UI가 화면에서 완전히 사라진 시점에 GameplayUICoordinator가 호출한다.
    public void NotifyTutorialUpgradeAxeQuestUIHidden()
    {
        abilityUIComponent?.NotifyTutorialUpgradeAxeQuestUIHidden();

        if (isTutorialUpgradeAxeQuestUIHidden)
            return;

        isTutorialUpgradeAxeQuestUIHidden = true;

        if (false == isTutorialState)
        {
            ApplyTutorialHUDAlpha(1.0f);
            return;
        }

        tutorialHUDRevealElapsed = 0.0f;
        isTutorialHUDRevealPlaying = true;
        ApplyTutorialHUDAlpha(0.0f);
    }

    private void UpdateTutorialHUDPresentation()
    {
        if (false == isTutorialHUDRevealPlaying)
            return;

        tutorialHUDRevealElapsed += Time.unscaledDeltaTime;

        float _delay = Mathf.Max(0.0f, tutorialHUDRevealDelay);
        if (tutorialHUDRevealElapsed < _delay)
        {
            ApplyTutorialHUDAlpha(0.0f);
            return;
        }

        float _fadeDuration = Mathf.Max(0.0f, tutorialHUDFadeDuration);
        float _fadeElapsed = tutorialHUDRevealElapsed - _delay;
        float _progress = _fadeDuration <= 0.0f
            ? 1.0f
            : Mathf.Clamp01(_fadeElapsed / _fadeDuration);

        ApplyTutorialHUDAlpha(_progress);

        if (_progress < 1.0f)
            return;

        isTutorialHUDRevealPlaying = false;
        tutorialHUDRevealElapsed = 0.0f;
    }

    private void StopTutorialHUDReveal()
    {
        isTutorialHUDRevealPlaying = false;
        tutorialHUDRevealElapsed = 0.0f;
    }

    private void ApplyTutorialHUDAlpha(float _alpha)
    {
        tutorialHUDAlpha = Mathf.Clamp01(_alpha);

        if (abilityHUD == null)
            abilityHUD = GetComponentInChildren<AbilityHUD>(true);

        if (abilityHUD != null && abilityHUDCanvasGroup == null)
            abilityHUDCanvasGroup = GetOrAddCanvasGroup(abilityHUD.gameObject);

        if (coinCounter != null && coinCounterCanvasGroup == null)
            coinCounterCanvasGroup = GetOrAddCanvasGroup(coinCounter.gameObject);

        ApplyCanvasGroupAlpha(abilityHUDCanvasGroup, tutorialHUDAlpha);
        ApplyCanvasGroupAlpha(coinCounterCanvasGroup, tutorialHUDAlpha);
        ApplyCanvasGroupAlpha(costFilterCanvasGroup, tutorialHUDAlpha);
        if (costFilterCanvasGroup != null)
            costFilterCanvasGroup.interactable = costFilterCanvasGroup.blocksRaycasts = tutorialHUDAlpha > 0.01f;
    }

    private CanvasGroup GetOrAddCanvasGroup(GameObject _target)
    {
        if (_target == null)
            return null;

        CanvasGroup _canvasGroup = _target.GetComponent<CanvasGroup>();
        if (_canvasGroup == null)
            _canvasGroup = _target.AddComponent<CanvasGroup>();

        return _canvasGroup;
    }

    private void ApplyCanvasGroupAlpha(CanvasGroup _canvasGroup, float _alpha)
    {
        if (_canvasGroup == null)
            return;

        _canvasGroup.alpha = Mathf.Clamp01(_alpha);
    }
}
