using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using DG.Tweening;
using PresentationLayer.DOTweenAnimationSystem;
using TMPro;
public class HUD_PopupNav_Main : MonoBehaviour
{
    [Header("Demo Version Settings")]
    [Tooltip("데모 버전에서 플레이 가능한 최대 대지역 (기본: WideGreenForest)")]
    [SerializeField] private MapType maxPlayableMapTypeInDemo = MapType.WideGreenForest;
    [Header("Demo Notice Group")]
    [Tooltip("데모 버전 제한 시 노출되는 안내 UI 컴포넌트")]
    [SerializeField] private HUD_PopupNav_DemoNotice demoNotice;
    // 외부 의존성
    [Header("Nav Image Animation")]
    [Tooltip("내비게이션 이미지 전체를 묶는 컨테이너 (아래에서 위로 등장)")]
    [SerializeField] private RectTransform navImageContainer;
    [Tooltip("내비게이션 이미지 바운스 업 연출 시간")]
    [SerializeField] private float navImageBounceDuration = 0.35f;
    [Tooltip("내비게이션 이미지 바운스 업 이즈(Ease)")]
    [SerializeField] private Ease navImageBounceEase = Ease.OutBack;
    [Header("Dim Background Animation")]
    [Tooltip("빈 배경(Dim) 클릭 감지용 영역 (레이캐스트용 이미지)")]
    [SerializeField] private Image backgroundDimImage;
    [Tooltip("빈 배경(Dim) (알파값 등장용)")]
    [SerializeField] private CanvasGroup dimBackgroundCanvasGroup;
    [Tooltip("DimBG 알파 페이드 인 연출 시간")]
    [SerializeField] private float dimFadeDuration = 0.2f;
    [Tooltip("DimBG 알파 페이드 인 이즈(Ease)")]
    [SerializeField] private Ease dimFadeEase = Ease.Linear;
    [Header("Interactive UI Panel Animation")]
    [Tooltip("상호작용 가능한 UI 요소들을 담고 있는 배경 패널 (Y 스케일 등장)")]
    [SerializeField] private RectTransform interactiveUIPanel;
    [Tooltip("상호작용 패널 Y 스케일 쫀득한 펴짐 연출 시간")]
    [SerializeField] private float panelScaleDuration = 0.3f;
    [Tooltip("상호작용 패널 Y 스케일 쫀득한 펴짐 이즈(Ease)")]
    [SerializeField] private Ease panelScaleEase = Ease.OutBack;
    [Tooltip("버튼들 순차 등장 시작 전 대기 딜레이")]
    [SerializeField] private float delayBeforeButtons = 0.01f;
    [Header("Region Name UI")]
    [Tooltip("현재 선택된 대지역 이름을 표시할 텍스트")]
    [SerializeField] private TextMeshProUGUI currentRegionNameText;
    [Tooltip("이름 변경 시 Y 스케일 축소(뽀잉) 연출 강도 (예: 0.5)")]
    [SerializeField] private float regionNamePunchScaleY = 0.5f;
    [Tooltip("이름 변경 연출 시간")]
    [SerializeField] private float regionNameAnimDuration = 0.25f;
    [Tooltip("이름 변경 연출 진동수 (Vibrato)")]
    [SerializeField] private int regionNameAnimVibrato = 5;
    [Tooltip("이름 변경 연출 탄성 (Elasticity)")]
    [SerializeField] private float regionNameAnimElasticity = 1f;
    private Tween regionNameTween;
    [Header("Navigation Groups")]
    [Tooltip("대지역 관리 그룹")]
    [SerializeField] private HUD_PopupNav_RegionGroup regionGroup;
    [Tooltip("서브지역 관리 그룹")]
    [SerializeField] private HUD_PopupNav_SubRegionGroup subRegionGroup;
    [Tooltip("나무 비주얼 데이터베이스")]
    [SerializeField] private TreeVisualDataBase treeVisualDataBase;
    private Tween appearTween;
    private Tween disappearTween;
    [Header("SubRegion Field Animation")]
    [Tooltip("서브지역 영역 (오른쪽에서 날아옴)")]
    [SerializeField] private RectTransform subRegionFieldTransform;
    [Tooltip("시작 시 화면 우측 밖으로 밀려나는 거리 (Offset X)")]
    [SerializeField] private float subRegionFieldOffsetX = 1500f;
    [Tooltip("이동 연출 이즈(Ease)")]
    [SerializeField] private Ease subRegionFieldEase = Ease.OutBack;
    [Tooltip("바운스(반동) 강도 (낮을수록 약함, 기본 1.0 / DOTween 기본 1.7)")]
    [SerializeField] private float subRegionFieldOvershoot = 1.0f;
    [Header("Title Band Animation")]
    [Tooltip("타이틀 배경 검은색 띠 (가운데서 X축 쫙 펴짐)")]
    [SerializeField] private RectTransform titleBandTransform;
    [Tooltip("펼쳐지는 연출 이즈(Ease)")]
    [SerializeField] private Ease titleBandEase = Ease.OutBack;
    [Tooltip("바운스(반동) 강도 (낮을수록 약함, 기본 1.0 / DOTween 기본 1.7)")]
    [SerializeField] private float titleBandOvershoot = 1.0f;
    [Header("Sync Animation Settings")]
    [Tooltip("두 연출의 강제 재생 시간 (0이면 Region 버튼 전체 연출 시간과 동일하게 자동 동기화)")]
    [SerializeField] private float additionalAnimDurationOverride = 0f;
    private Vector2 subRegionFieldOriginalPos;
    [Header("Settings")]
    [Tooltip("다중 대지역 해금 시 배속 (예: 2배속이면 2.0)")]
    [SerializeField] private float multiRegionUnlockSpeedRate = 2.0f;
    [Tooltip("닫힘(내려가는) 연출이 끝난 뒤 던전 확정 콜백을 호출하기까지의 지연 시간")]
    [SerializeField] private float dungeonConfirmDelay = 0.25f;
#if UNITY_EDITOR || BAOBAB_TRAILER
    // 모든 맵을 여는 테스트 스위치라 배포 빌드에서는 코드째 뺀다. 켜 둔 채 커밋돼도 데모에서 맵이 열리지 않는다.
    // 트레일러 촬영용 빌드(BuildRunner.RunTrailer, BAOBAB_TRAILER)에서만 함께 들어간다.
    [Header("Debug (배포 빌드에는 포함되지 않음, 촬영용 빌드에는 포함)")]
    [Tooltip("체크 시 내비게이션을 열 때 모든 지역 및 서브지역을 강제로 해금 처리합니다.")]
    [SerializeField] private bool debugForceUnlockAll = false;
#endif
    // 내부 의존성
    private IMapDataProvider mapDataProvider;
    private LocalizationManager localizationManager;
    private ICursorBoxUI cursorBoxUI;
    private UIDepthController depthController;
    private InputManager inputManager;
    private Action onNavigationClosedCallback;
    private Action cachedOnSubRegionsShown;
    private Action<MapType, ForestType> onConfirmMapSelectedCallback;
    private Tween delayedCallTween;
    // 세션 유지 데이터 (게임 실행 중 유지)
    private static ENavFocusArea runtimeLastHoveredArea = ENavFocusArea.None;
    private static MapType runtimeLastHoveredMapType = MapType.None;
    private static ForestType runtimeLastHoveredForestType = ForestType.None;
    private static MapType runtimeLastSelectedMapType = MapType.None;
    private static MapType runtimeLastVisitedMapType = MapType.None;
    private static ForestType runtimeLastVisitedForestType = ForestType.None;
    public enum ENavFocusArea
    {
        None,
        RegionList,
        SubRegionList
    }

    private ENavFocusArea currentFocusArea = ENavFocusArea.None;
    private int focusedRegionIndex = 0;
    private int focusedSubRegionIndex = 0;
    private bool isNavigationAxisInUse = false;
    private float nextNavigationAllowedTime = 0f;
    private const float NAVIGATION_ACTIVATE_THRESHOLD = 0.6f;
    private const float NAVIGATION_RELEASE_THRESHOLD = 0.2f;
    private const float NAVIGATION_COOLDOWN = 0.2f;
    private const float NAVIGATION_REPEAT_INITIAL_DELAY = 0.35f;
    private const float NAVIGATION_REPEAT_INTERVAL = 0.12f;
    // 위/아래 길게 누르기 반복: 반복 중인 대지역 이동 방향(-1 위, +1 아래, 0 반복 없음)과 다음 반복 시각
    private int navigationRepeatDelta = 0;
    private float nextNavigationRepeatTime = 0f;
    // 소지역 등장 연출 중에 오른쪽/A로 소지역 진입을 요청한 경우, 등장이 끝나면(OnSubRegionsShown) 진입한다
    private bool isSubFocusPendingAfterTransition = false;
    // 상태 변수
    private bool isUnlockingProductionActive = false;
    private bool isRegionUnlockActive = false;
    private bool isPendingSubRegionUnlock = false;
    private bool hasPlayedUnlockStartSound = false;
    private bool isClosing = false;
    private bool isInputBlocked = false;
    private ForestType currentSelectedForestType = ForestType.None;
    private MapType currentSelectedMapType = MapType.None;
    private bool isPendingUnlockProcess = false;
    private bool hasRegionUnlockProductionPlayed = false;
    private MapType highestRegionBeforeUnlock = MapType.None;
    // 던전 확정 콜백은 닫힘(내려가는) 연출이 끝난 뒤 발동해야 하므로,
    // HandleSubRegionSelected에서 즉시 호출하지 않고 이 플래그로 예약해둔다.
    private bool hasPendingDungeonConfirm = false;
    private MapType pendingConfirmMapType = MapType.None;
    private ForestType pendingConfirmForestType = ForestType.None;
    private Tween dungeonConfirmDelayTween;
    // 언락 큐 구조체
    private struct UnlockInfo
    {
        public bool isRegion;
        public MapType mapType;
        public ForestType forestType;
    }

    private readonly List<UnlockInfo> regionUnlockList = new List<UnlockInfo>(4);
    private readonly List<UnlockInfo> subRegionUnlockList = new List<UnlockInfo>(8);
    private readonly List<ForestType> pendingSubRegionUnlockForestTypes = new List<ForestType>(4);
    private MapType pendingRegionUnlockMapType = MapType.None;
    private float cachedUnlockSpeedRate = 1.0f;
    // 캐싱된 델리게이트 (GC Alloc 방지)
    private TweenCallback onAppearMidwayCallback;
    private TweenCallback onAppearCompleteCallback;
    private TweenCallback onSubRegionUnlockDelayCompleteCallback;
    private TweenCallback onDungeonConfirmDelayCompleteCallback;
    private TweenCallback onPanelOpenStartedCallback;
    private TweenCallback onAdditionalElementsAppearStartedCallback;
    private TweenCallback onNavImageDownStartedCallback;
    private Action<Vector2> cachedOnMoveEvent;
    private Action<EInputDeviceType> cachedOnInputDeviceChanged;
    private UnityEngine.Events.UnityAction onBackgroundDimClickedAction;
    private float demoNoticeClosedGraceTime = 0f;
    public bool IsInputBlocked => IsInputBlockedExceptTransition || IsTransitioning;
    // 소지역 등장 연출(IsTransitioning)만 뺀 차단 판정. 연출 중 대지역 이동을 허용하는 대지역 입력 경로(패드·마우스)에서 쓴다.
    public bool IsInputBlockedExceptTransition => isInputBlocked || isUnlockingProductionActive || isClosing || (null != demoNotice && demoNotice.IsDemoNoticeActive) || (Time.unscaledTime < demoNoticeClosedGraceTime);
    public bool IsClosing => isClosing;
    public bool IsUnlockingProductionActive => isUnlockingProductionActive;
    public bool IsDemoNoticeShowing => null != demoNotice && demoNotice.IsDemoNoticeActive;
    public bool IsTransitioning { get; private set; }

    /// <summary>
    /// 던전 선택이 확정됐지만(HandleSubRegionSelected) 아직 확정 콜백(OnDungeonConfirmDelayComplete)이
    /// 돌지 않은 구간입니다. 닫힘 연출 + dungeonConfirmDelay 동안 true이며, 이 구간은 이미 취소
    /// 불가능한 선택이면서도 하차 차단(bCanGetOff = false)은 아직 걸리기 전입니다.
    /// </summary>
    public bool IsDungeonConfirmPending => hasPendingDungeonConfirm || (null != dungeonConfirmDelayTween && true == dungeonConfirmDelayTween.IsActive());
    public MapType MaxPlayableMapTypeInDemo { get => maxPlayableMapTypeInDemo; set => maxPlayableMapTypeInDemo = value; }
    public event Action OnUnlockProductionStarted;
    public event Action OnUnlockProductionEnded;
    // 플레이어가 들어갈 던전(하위 지역)을 클릭해 선택을 확정한 바로 그 순간에 발행된다.
    // 실제 DungeonSelectedEvent(HandleEnterDungeon)는 UI가 닫히는 연출 + dungeonConfirmDelay만큼
    // 늦게 발동되는데, 그 사이 구간도 이미 취소 불가능한 선택이므로 ESC는 이 시점부터 막아야 한다.
    public event Action DungeonConfirmStartedEvent;
    private void StartUnlockProduction()
    {
        if (false == isUnlockingProductionActive)
        {
            isUnlockingProductionActive = true;
            hasPlayedUnlockStartSound = false;
            OnUnlockProductionStarted?.Invoke();
        }
    }

    public void PlayUnlockStartSoundIfNeeded()
    {
        if (false == isUnlockingProductionActive || true == hasPlayedUnlockStartSound)
        {
            return;
        }

        hasPlayedUnlockStartSound = true;
        Sound.PlayUI(SoundID.NaviUnLockStart);
    }

    private void EndUnlockProduction()
    {
        if (true == isUnlockingProductionActive)
        {
            isUnlockingProductionActive = false;
            isRegionUnlockActive = false;
            isPendingSubRegionUnlock = false;
            isInputBlocked = false;
            OnUnlockProductionEnded?.Invoke();
            if (null != regionGroup)
            {
                regionGroup.EvaluateAllHoverStates();
            }

            if (null != subRegionGroup)
            {
                subRegionGroup.EvaluateAllHoverStates();
            }

            if (null != inputManager && true == inputManager.IsGamepadMode)
            {
                SetupInitialGamepadFocus();
            }
        }
    }

    // 퍼블릭 초기화 및 제어 메서드
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ResetRuntimeSessionState()
    {
        runtimeLastHoveredArea = ENavFocusArea.None;
        runtimeLastHoveredMapType = MapType.None;
        runtimeLastHoveredForestType = ForestType.None;
        runtimeLastSelectedMapType = MapType.None;
        runtimeLastVisitedMapType = MapType.None;
        runtimeLastVisitedForestType = ForestType.None;
    }

    public void Initialize(
    IMapDataProvider _provider,
    LocalizationManager _localizer,
    ICursorBoxUI _cursorBoxUI,
    Action _onClose,
    Action<MapType, ForestType> _onConfirm,
    UIDepthController _depthController = null,
    InputManager _inputManager = null)
    {
        mapDataProvider = _provider;
        localizationManager = _localizer;
        cursorBoxUI = _cursorBoxUI;
        onNavigationClosedCallback = _onClose;
        cachedOnSubRegionsShown = OnSubRegionsShown;
        onConfirmMapSelectedCallback = _onConfirm;
        depthController = _depthController;
        inputManager = _inputManager;
        onAppearMidwayCallback = OnAppearMidway;
        onAppearCompleteCallback = OnAppearComplete;
        onSubRegionUnlockDelayCompleteCallback = OnSubRegionUnlockDelayComplete;
        onDungeonConfirmDelayCompleteCallback = OnDungeonConfirmDelayComplete;
        onPanelOpenStartedCallback = PlayPanelOpenSound;
        onAdditionalElementsAppearStartedCallback = PlayAdditionalElementsAppearSounds;
        onNavImageDownStartedCallback = PlayNavImageDownSound;
        onBackgroundDimClickedAction = OnBackgroundDimClicked;
        if (null == cachedOnMoveEvent) cachedOnMoveEvent = OnMoveInputReceived;
        if (null == cachedOnInputDeviceChanged) cachedOnInputDeviceChanged = OnInputDeviceChanged;
        if (null != inputManager && null != inputManager.inputReader)
        {
            inputManager.inputReader.MoveEvent -= cachedOnMoveEvent;
            inputManager.inputReader.MoveEvent += cachedOnMoveEvent;
            inputManager.inputReader.InputDeviceChangedEvent -= cachedOnInputDeviceChanged;
            inputManager.inputReader.InputDeviceChangedEvent += cachedOnInputDeviceChanged;
        }

        if (null != regionGroup)
        {
            regionGroup.Initialize(this, localizationManager, cursorBoxUI);
        }

        if (null != subRegionGroup)
        {
            subRegionGroup.Initialize(this, localizationManager, cursorBoxUI, treeVisualDataBase);
        }

        if (null != demoNotice)
        {
            demoNotice.Initialize(this, localizationManager, depthController, cursorBoxUI, inputManager);
        }

        if (null != subRegionFieldTransform)
        {
            subRegionFieldOriginalPos = subRegionFieldTransform.anchoredPosition;
        }

        BindClickEvents();
    }

    public class SimpleClickHandler : MonoBehaviour, IPointerClickHandler
    {
        public UnityEngine.Events.UnityAction onClick;
        public void OnPointerClick(PointerEventData eventData) { onClick?.Invoke(); }
    }

    private void AddClickListener(GameObject _go, UnityEngine.Events.UnityAction _action)
    {
        if (null == _go) return;
        Button _btn = _go.GetComponent<Button>();
        if (null != _btn)
        {
            _btn.onClick.RemoveAllListeners();
            _btn.onClick.AddListener(_action);
        }
        else
        {
            SimpleClickHandler _handler = _go.GetComponent<SimpleClickHandler>();
            if (null == _handler) _handler = _go.AddComponent<SimpleClickHandler>();
            _handler.onClick = _action;
        }
    }

    private void BindClickEvents()
    {
        if (null != backgroundDimImage) AddClickListener(backgroundDimImage.gameObject, onBackgroundDimClickedAction);
    }

    public void Open()
    {
        gameObject.SetActive(true);
        isClosing = false;
        isInputBlocked = true;
        Sound.PlayUI(SoundID.ResultUIOpen);
        ResetOpenState();
        InitFirstPlayableRegionUnlock();
        CheckAndStartUnlockProduction();
        PlayAppearSequence();
    }

    private void ResetOpenState()
    {
        if (null != demoNotice)
        {
            demoNotice.ResetNotice();
        }

        if (null != cursorBoxUI)
        {
            cursorBoxUI.HideImmediately();
        }

        // 아래 직접 대입으로 플래그를 지우기 전에, 짝을 잃은 잠금이 있으면 먼저 갚는다.
        // 그냥 지우면 EndUnlockProduction()의 자체 가드(isUnlockingProductionActive)에 걸려
        // 그 +1을 갚을 방법이 영영 사라진다 - 재오픈해도 회수되지 않는다는 뜻이다.
        // (정상 흐름에서는 플래그가 이미 false라 아무 일도 하지 않는다)
        ReleaseStrandedUnlockProductionLock();

        isUnlockingProductionActive = false;
        isRegionUnlockActive = false;
        isPendingSubRegionUnlock = false;
        hasPendingDungeonConfirm = false;
        hasRegionUnlockProductionPlayed = false;
        highestRegionBeforeUnlock = MapType.None;
        currentSelectedMapType = MapType.None;
        currentSelectedForestType = ForestType.None;
        currentFocusArea = ENavFocusArea.None;
        isNavigationAxisInUse = false;
        navigationRepeatDelta = 0;
        isSubFocusPendingAfterTransition = false;
        // 등장 연출 도중 닫히면(패드 B → UIView_MenuPopup.Hide 경로) StopAllAnimations가 완료 콜백을 지워
        // OnSubRegionsShown이 오지 않아 true로 남는다. 여는 쪽에서 항상 비운다.
        IsTransitioning = false;
        if (null != dungeonConfirmDelayTween && true == dungeonConfirmDelayTween.IsActive())
        {
            dungeonConfirmDelayTween.Kill();
            dungeonConfirmDelayTween = null;
        }

        if (null != currentRegionNameText)
        {
            currentRegionNameText.text = "";
            currentRegionNameText.transform.localScale = Vector3.one;
        }

#if UNITY_EDITOR || BAOBAB_TRAILER
        if (true == debugForceUnlockAll && null != mapDataProvider)
        {
            ForceUnlockAllMapsForDebug();
        }
#endif

        if (null != appearTween && true == appearTween.IsActive())
        {
            appearTween.Kill();
            appearTween = null;
        }

        // 이전 닫기의 퇴장 트윈이 아직 돌고 있으면 여기서 끊는다. ESC/패드B로 닫는 경로는
        // UIDepthController.TryCloseTopView() → UIView_MenuPopup.OnHide()가 즉시 실행되어
        // 입력 모드 복귀와 OffroadVehicleObj.SetUIActivated(false)까지 끝내버리는 반면, 이 팝업의
        // 퇴장 트윈만 남아서 계속 돈다. 그 사이에 상호작용 키로 다시 열면 뒤늦게 도착한 이전 트윈의
        // OnComplete(OnMainPopupDisappearComplete)가 방금 열린 UI를 그대로 닫아버린다.
        // (상호작용 키로 닫을 때만 멀쩡했던 건 CloseNavigationUI()가 lastActivatedTime을 갱신해
        //  차량의 0.5초 쿨다운이 재입력을 막아줬기 때문이고, 퇴장 트윈 길이와의 차이가 0.05초뿐이라
        //  연출 시간을 조금만 늘려도 그쪽도 같이 깨지는 우연한 방어였다)
        if (null != disappearTween && true == disappearTween.IsActive())
        {
            disappearTween.Kill();
            disappearTween = null;
        }

        // 소지역 상태 초기화는 여는 쪽에서 한다. 원래는 퇴장 트윈의 완료 콜백
        // (OnMainPopupDisappearComplete)에만 있었는데, 그러면 "닫힘 연출이 끝까지 재생된 경우"에만
        // 정리가 돌아 위처럼 트윈을 끊고 다시 여는 경로에서 통째로 건너뛰어졌다. 그 상태로 다시 열면
        // currentDisplayedMapType과 activeSubRegionButtons가 직전 값 그대로라, 같은 지역이 복원될 때
        // ShowSubRegionsForMap이 조기 반환해 등장 시퀀스를 아예 재생하지 않는다. 버튼도 ResetState를
        // 못 받아 죽은 트윈이 남긴 중간 스케일과 이전 선택 하이라이트를 그대로 달고 나온다.
        // 여기서 하면 직전 닫기가 어떻게 끝났든(정상 완료 / 중간 취소 / 즉시 닫기) 항상 깨끗하게
        // 시작한다. 이미 정리된 상태면 아무 일도 하지 않는 멱등 호출이다.
        if (null != subRegionGroup)
        {
            subRegionGroup.ResetState();
        }
    }

#if UNITY_EDITOR || BAOBAB_TRAILER
    private void ForceUnlockAllMapsForDebug()
    {
        MapEnvironmentDatabase _db = mapDataProvider.GetMapEnvironmentDatabase();
        if (null != _db.mapDatas)
        {
            for (int i = 0; i < _db.mapDatas.Count; i++)
            {
                if (false == _db.mapDatas[i].isUnlocked)
                {
                    mapDataProvider.MarkMapUnlocked(_db.mapDatas[i].mapType);
                    mapDataProvider.MarkMapUnlockAnimationPlayed(_db.mapDatas[i].mapType);
                }

                if (null != _db.mapDatas[i].forestDatas)
                {
                    for (int j = 0; j < _db.mapDatas[i].forestDatas.Count; j++)
                    {
                        if (false == _db.mapDatas[i].forestDatas[j].isUnlocked)
                        {
                            mapDataProvider.MarkUnlocked(_db.mapDatas[i].mapType, _db.mapDatas[i].forestDatas[j].forestType);
                            mapDataProvider.MarkUnlockAnimationPlayed(_db.mapDatas[i].mapType, _db.mapDatas[i].forestDatas[j].forestType);
                        }
                    }
                }
            }
        }
    }
#endif

    private void CheckAndStartUnlockProduction()
    {
        BuildUnlockQueues();
        if (0 < regionUnlockList.Count || 0 < subRegionUnlockList.Count)
        {
            isPendingUnlockProcess = true;
            StartUnlockProduction();
        }
    }

    // ─── 좁은 화면 맞춤 ───────────────────────────────────────────────────────
    // 팝업 테두리와 화면 끝 사이 최소 여백, 팝업 배경(BG.png) 안쪽 무늬의 반복 주기(이 배수로만 폭을 줄여야 이음매가 없다).
    private const float NavNarrowEdgeMargin = 4f;
    private const float NavPopupWidthStep = 8f;
    private bool hasNavNarrowBase;
    private float navPopupBaseWidth;
    private float navSubFieldBaseWidth;
    private Image navPopupImage;
    private Image.Type navPopupBaseImageType;
    private Image[] navSubFieldImages;
    private Image.Type[] navSubFieldBaseImageTypes;

    /// <summary>
    /// 좁은 화면(5:4 1280×1024 등 보이는 가로 488 미만)에서 팝업(480)이 화면 밖으로 나가지 않게 줄입니다.
    ///  - 팝업 폭을 8의 배수만큼 줄이고, 배경은 그때만 타일(양 끝 4px 고정, 안쪽 8px 주기 무늬 반복)로 그려 픽셀을 늘이지 않습니다.
    ///  - 대지역 버튼은 팝업 왼쪽에 붙어 있어 그대로 따라옵니다. 하위 지역 칸은 같은 폭만큼 줄이되 중심은 그대로라
    ///    왼쪽 대지역 버튼과의 간격, 팝업 오른쪽 테두리와의 간격, 열림 연출(원래 X로 미끄러져 들어옴)이 모두 유지됩니다.
    ///    칸 그림은 그때만 9분할(왼쪽 사선 50px·오른쪽 4px 고정, 가운데는 모두 같은 열)로 그려 픽셀을 늘이지 않습니다.
    ///  - 하위 지역 버튼은 줄어든 칸 안에 실제 폭대로 같은 간격을 두고 놓입니다. (HUD_PopupNav_SubRegionGroup.SetNarrowLayout)
    /// 원래 크기가 화면에 들어가면(기준 화면 16:9·16:10·울트라와이드 포함) 아무것도 바꾸지 않습니다.
    /// </summary>
    public void FitToVisibleWidth()
    {
        if (null == interactiveUIPanel || null == subRegionFieldTransform)
            return;

        if (false == hasNavNarrowBase)
        {
            CacheNavNarrowBase();
        }

        RectTransform _rootRect = NarrowScreenLayout.FindRootCanvasRect(transform);
        float _visibleWidth = NarrowScreenLayout.GetVisibleRect(_rootRect).width;
        float _cut = 0f;
        if (0f < NarrowScreenLayout.GetShortfall(_rootRect) && navPopupBaseWidth + (NavNarrowEdgeMargin * 2f) > _visibleWidth)
        {
            float _over = navPopupBaseWidth + (NavNarrowEdgeMargin * 2f) - _visibleWidth;
            _cut = Mathf.Ceil(_over / NavPopupWidthStep) * NavPopupWidthStep;
        }

        bool _bNarrow = 0f < _cut;
        SetWidth(interactiveUIPanel, navPopupBaseWidth - _cut);
        SetWidth(subRegionFieldTransform, navSubFieldBaseWidth - _cut);
        SetImageType(navPopupImage, true == _bNarrow ? Image.Type.Tiled : navPopupBaseImageType);
        for (int i = 0; null != navSubFieldImages && i < navSubFieldImages.Length; i++)
        {
            SetImageType(navSubFieldImages[i], true == _bNarrow ? Image.Type.Sliced : navSubFieldBaseImageTypes[i]);
        }

        if (null != subRegionGroup)
        {
            subRegionGroup.SetNarrowLayout(_bNarrow);
        }
    }

    // 떠 있는 동안 화면 크기가 바뀌면(Alt+Enter로 창모드 ↔ 전체화면 등) 다시 맞춘다. 이 창은 캔버스 전체로 늘어나 있어
    // 캔버스 크기가 바뀔 때 불린다. 팝업 폭이 바뀌었으면 이미 놓인 하위 지역 버튼도 새 칸 폭에 다시 놓는다.
    // 기준 화면에서는 맞춤이 아무 값도 쓰지 않아 폭이 그대로이므로 다시 놓지 않는다.
    private void OnRectTransformDimensionsChange()
    {
        if (false == hasNavNarrowBase || true == isClosing || false == gameObject.activeInHierarchy || null == interactiveUIPanel)
            return;

        float _widthBefore = interactiveUIPanel.sizeDelta.x;
        FitToVisibleWidth();
        if (_widthBefore != interactiveUIPanel.sizeDelta.x && null != subRegionGroup)
        {
            subRegionGroup.RelayoutForWidthChange();
        }
    }

    private void CacheNavNarrowBase()
    {
        hasNavNarrowBase = true;
        navPopupBaseWidth = interactiveUIPanel.sizeDelta.x;
        navSubFieldBaseWidth = subRegionFieldTransform.sizeDelta.x;

        navPopupImage = interactiveUIPanel.GetComponent<Image>();
        navPopupBaseImageType = null != navPopupImage ? navPopupImage.type : Image.Type.Simple;

        // 하위 지역 칸의 바탕(BG)과 테두리(Frame). 칸을 꽉 채우는(늘어나는) 그림만 대상이다.
        List<Image> _images = new List<Image>(2);
        for (int i = 0; i < subRegionFieldTransform.childCount; i++)
        {
            RectTransform _child = subRegionFieldTransform.GetChild(i) as RectTransform;
            Image _image = null != _child ? _child.GetComponent<Image>() : null;
            if (null == _image || null == _image.sprite) continue;
            if (Vector2.zero != _child.anchorMin || Vector2.one != _child.anchorMax) continue;
            _images.Add(_image);
        }

        navSubFieldImages = _images.ToArray();
        navSubFieldBaseImageTypes = new Image.Type[navSubFieldImages.Length];
        for (int i = 0; i < navSubFieldImages.Length; i++)
        {
            navSubFieldBaseImageTypes[i] = navSubFieldImages[i].type;
        }
    }

    private static void SetWidth(RectTransform _rect, float _width)
    {
        Vector2 _size = _rect.sizeDelta;
        if (_size.x == _width)
            return;

        _size.x = _width;
        _rect.sizeDelta = _size;
    }

    private static void SetImageType(Image _image, Image.Type _type)
    {
        if (null == _image || _image.type == _type)
            return;

        _image.type = _type;
    }

    private void PlayAppearSequence()
    {
        FitToVisibleWidth();

        if (null != navImageContainer)
        {
            navImageContainer.anchoredPosition = new Vector2(navImageContainer.anchoredPosition.x, -200f);
        }

        if (null != dimBackgroundCanvasGroup)
        {
            dimBackgroundCanvasGroup.alpha = 0f;
        }

        if (null != interactiveUIPanel)
        {
            interactiveUIPanel.localScale = new Vector3(1f, 0f, 1f);
        }

        if (null != regionGroup)
        {
            regionGroup.SetupRegions(mapDataProvider);
        }

        Sequence _seq = DOTween.Sequence();
        if (null != navImageContainer)
        {
            _seq.Append(navImageContainer.DOAnchorPosY(0f, navImageBounceDuration).SetEase(navImageBounceEase));
        }

        if (null != dimBackgroundCanvasGroup)
        {
            _seq.Insert(navImageBounceDuration * 0.5f, dimBackgroundCanvasGroup.DOFade(1f, dimFadeDuration).SetEase(dimFadeEase));
        }

        if (null != interactiveUIPanel)
        {
            _seq.InsertCallback(navImageBounceDuration, onPanelOpenStartedCallback);
            _seq.Insert(navImageBounceDuration, interactiveUIPanel.DOScaleY(1f, panelScaleDuration).SetEase(panelScaleEase));
        }

        _seq.AppendInterval(delayBeforeButtons);
        Sequence _simultaneousSeq = DOTween.Sequence();
        float _animDuration = 0.5f;
        if (null != regionGroup)
        {
            Sequence _regionSeq = regionGroup.PlayAppearSequence();
            _simultaneousSeq.Join(_regionSeq);
            if (null != _regionSeq) _animDuration = _regionSeq.Duration();
            if (0f < additionalAnimDurationOverride)
            {
                _animDuration += additionalAnimDurationOverride;
            }
        }

        if (null != subRegionFieldTransform)
        {
            subRegionFieldTransform.anchoredPosition = new Vector2(subRegionFieldOriginalPos.x + subRegionFieldOffsetX, subRegionFieldOriginalPos.y);
            _simultaneousSeq.Join(subRegionFieldTransform.DOAnchorPosX(subRegionFieldOriginalPos.x, _animDuration).SetEase(subRegionFieldEase, subRegionFieldOvershoot));
        }

        if (null != titleBandTransform)
        {
            titleBandTransform.localScale = new Vector3(0f, 1f, 1f);
            _simultaneousSeq.Join(titleBandTransform.DOScaleX(1f, _animDuration).SetEase(titleBandEase, titleBandOvershoot));
        }

        _seq.AppendCallback(onAdditionalElementsAppearStartedCallback);
        _seq.Append(_simultaneousSeq);
        _seq.AppendCallback(onAppearMidwayCallback);
        _seq.OnComplete(onAppearCompleteCallback);
        appearTween = _seq;
    }

    private void OnAppearMidway()
    {
        if (true == isClosing) return;
        InitFirstPlayableRegionUnlock();
        OnMainPopupAppearCompleteForAnimation();
    }

    private void OnAppearComplete()
    {
        if (true == isClosing) return;
        if (true == isUnlockingProductionActive || true == isPendingUnlockProcess || 0 < regionUnlockList.Count || 0 < subRegionUnlockList.Count)
        {
            return;
        }

        isInputBlocked = false;
        if (null != inputManager && true == inputManager.IsGamepadMode)
        {
            if (ENavFocusArea.None == currentFocusArea)
            {
                SetupInitialGamepadFocus();
            }
        }
    }

    private void PlayPanelOpenSound()
    {
        Sound.PlayUI(SoundID.NaviOpen);
    }

    private void PlayAdditionalElementsAppearSounds()
    {
        Sound.PlayUI(SoundID.NaviRowAppear);
        Sound.PlayUI(SoundID.NaviSubBGAppear);
    }

    private void PlayNavImageDownSound()
    {
        Sound.PlayUI(SoundID.ResultUIClose);
    }

    private void OnMainPopupAppearCompleteForAnimation()
    {
        if (true == isClosing) return;
        BuildUnlockQueues();
        if (0 < regionUnlockList.Count || 0 < subRegionUnlockList.Count)
        {
            isPendingUnlockProcess = true;
        }

        RestoreSessionState();
        if (true == isPendingUnlockProcess)
        {
            isPendingUnlockProcess = false;
            ProcessNextUnlock();
        }
    }

    public void Close(bool _isInstant = false, bool _playCloseSound = true)
    {
        if (true == isClosing)
        {
            return;
        }

        CloseMainPopup(_isInstant, _playCloseSound);
    }

    private void SaveLastHoverState()
    {
        // 1. 게임패드 모드인 경우: 마우스 화면 좌표를 완전히 배제하고 오직 패드 포커스 상태만 반영
        if (null != inputManager && true == inputManager.IsGamepadMode)
        {
            if (ENavFocusArea.SubRegionList == currentFocusArea && null != subRegionGroup)
            {
                IReadOnlyList<HUD_PopupNav_SubRegionBtn> _subs = subRegionGroup.GetActiveSubRegionButtons();
                if (null != _subs && 0 <= focusedSubRegionIndex && focusedSubRegionIndex < _subs.Count && null != _subs[focusedSubRegionIndex] && true == _subs[focusedSubRegionIndex].IsUnlocked)
                {
                    runtimeLastHoveredArea = ENavFocusArea.SubRegionList;
                    runtimeLastHoveredMapType = currentSelectedMapType;
                    runtimeLastHoveredForestType = _subs[focusedSubRegionIndex].GetForestType();
                    runtimeLastVisitedForestType = runtimeLastHoveredForestType;
                    return;
                }
                else if (ForestType.None != runtimeLastHoveredForestType && true == IsSubRegionActuallyUnlocked(currentSelectedMapType, runtimeLastHoveredForestType))
                {
                    runtimeLastHoveredArea = ENavFocusArea.SubRegionList;
                    runtimeLastHoveredMapType = currentSelectedMapType;
                    runtimeLastVisitedForestType = runtimeLastHoveredForestType;
                    return;
                }
            }

            // 대지역에 포커스가 있거나 소지역 포커스가 유효하지 않은 경우 -> 대지역으로 저장
            runtimeLastHoveredArea = ENavFocusArea.RegionList;
            runtimeLastHoveredForestType = ForestType.None;
            if (null != regionGroup)
            {
                IReadOnlyList<HUD_PopupNav_RegionBtn> _regions = regionGroup.GetActiveRegionButtons();
                if (null != _regions && 0 <= focusedRegionIndex && focusedRegionIndex < _regions.Count && null != _regions[focusedRegionIndex])
                {
                    runtimeLastHoveredMapType = _regions[focusedRegionIndex].GetMapType();
                }
                else
                {
                    runtimeLastHoveredMapType = currentSelectedMapType;
                }
            }
            else
            {
                runtimeLastHoveredMapType = currentSelectedMapType;
            }
            return;
        }

        // 2. 키보드/마우스 모드인 경우
        if (null != subRegionGroup)
        {
            HUD_PopupNav_SubRegionBtn _hoveredSub = subRegionGroup.GetHoveredSubRegionButton();
            if (null != _hoveredSub && true == _hoveredSub.IsUnlocked)
            {
                runtimeLastHoveredArea = ENavFocusArea.SubRegionList;
                runtimeLastHoveredMapType = currentSelectedMapType;
                runtimeLastHoveredForestType = _hoveredSub.GetForestType();
                runtimeLastVisitedForestType = runtimeLastHoveredForestType;
                return;
            }
        }

        if (null != regionGroup)
        {
            HUD_PopupNav_RegionBtn _hoveredRegion = regionGroup.GetHoveredRegionButton();
            if (null != _hoveredRegion && true == _hoveredRegion.IsUnlocked && false == IsDemoRestrictedMapType(_hoveredRegion.GetMapType()))
            {
                runtimeLastHoveredArea = ENavFocusArea.RegionList;
                runtimeLastHoveredMapType = _hoveredRegion.GetMapType();
                runtimeLastHoveredForestType = ForestType.None;
                return;
            }
        }

        if (MapType.None != currentSelectedMapType)
        {
            runtimeLastHoveredArea = ENavFocusArea.RegionList;
            runtimeLastHoveredMapType = currentSelectedMapType;
            runtimeLastHoveredForestType = ForestType.None;
        }
    }

    private void CloseMainPopup(bool _isInstant = false, bool _playCloseSound = true)
    {
        SaveLastHoverState();
        MarkCurrentRegionAsRead();
        MarkAllUnlockedAsRead();
        isClosing = true;
        isInputBlocked = true;
        hasRegionUnlockProductionPlayed = false;
        highestRegionBeforeUnlock = MapType.None;
        navigationRepeatDelta = 0;
        isSubFocusPendingAfterTransition = false;

        if (null != appearTween && true == appearTween.IsActive())
        {
            appearTween.Kill();
            appearTween = null;
        }

        if (null != regionNameTween && true == regionNameTween.IsActive())
        {
            regionNameTween.Kill();
            regionNameTween = null;
        }

        if (null != delayedCallTween && true == delayedCallTween.IsActive())
        {
            delayedCallTween.Kill();
            delayedCallTween = null;
        }

        if (null != dungeonConfirmDelayTween && true == dungeonConfirmDelayTween.IsActive())
        {
            dungeonConfirmDelayTween.Kill();
            dungeonConfirmDelayTween = null;
        }

        if (null != cursorBoxUI)
        {
            cursorBoxUI.HideImmediately();
        }

        if (null != demoNotice)
        {
            demoNotice.ResetNotice();
        }

        if (null != subRegionGroup)
        {
            subRegionGroup.StopAllAnimations();
            subRegionGroup.ClearAllNewIndicators();
            subRegionGroup.StopAllHoverEffects();
        }

        if (null != regionGroup)
        {
            regionGroup.StopAllAnimations();
            regionGroup.ClearAllNewIndicators();
            regionGroup.StopAllHoverEffects();
        }

        if (null != disappearTween && true == disappearTween.IsActive())
        {
            disappearTween.Kill();
            disappearTween = null;
        }

        if (true == _isInstant)
        {
            OnMainPopupDisappearComplete();
            return;
        }

        if (true == _playCloseSound)
        {
            Sound.PlayUI(SoundID.NaviClose);
        }

        Sequence _seq = DOTween.Sequence();
        float _currentTime = 0f;
        // 패널 Y스케일 축소 (동시 진행)
        if (null != interactiveUIPanel)
        {
            _seq.Insert(_currentTime, interactiveUIPanel.DOScaleY(0f, panelScaleDuration).SetEase(panelScaleEase));
        }

        _currentTime += panelScaleDuration;
        // 2. Dim 배경 알파 감소
        if (null != dimBackgroundCanvasGroup)
        {
            _seq.Insert(_currentTime, dimBackgroundCanvasGroup.DOFade(0f, dimFadeDuration).SetEase(Ease.OutQuad));
        }

        _currentTime += dimFadeDuration;
        // 3. 내비게이션 이미지가 아래로 내려가며 퇴장
        if (null != navImageContainer)
        {
            _seq.InsertCallback(_currentTime, onNavImageDownStartedCallback);
            _seq.Insert(_currentTime, navImageContainer.DOAnchorPosY(-200f, navImageBounceDuration).SetEase(Ease.InBack));
        }

        _seq.OnComplete(OnMainPopupDisappearComplete);
        disappearTween = _seq;
    }

    // 내부 이벤트 핸들러
    private void OnBackgroundDimClicked()
    {
        if (null != demoNotice && true == demoNotice.IsDemoNoticeActive)
        {
            if (false == demoNotice.IsHiding)
            {
                demoNotice.HideDemoNoticeOverlay();
            }

            return;
        }

        if (true == IsInputBlocked)
        {
            return;
        }

        Close();
    }

    private void OnCloseButtonClicked()
    {
        if (true == IsInputBlocked)
        {
            return;
        }

        Close();
    }

    private void OnMainPopupDisappearComplete()
    {
        // 퇴장 트윈이 도는 사이에 다시 열렸다면(Open()이 isClosing을 false로 되돌린다) 이 완료
        // 콜백은 이미 취소된 닫기의 것이므로 그대로 흘려보낸다. ResetOpenState()에서 트윈을
        // 죽이므로 정상 경로에선 도달하지 않지만, 즉시 닫기(_isInstant) 등 트윈을 거치지 않는
        // 호출부도 있어 상태 기준으로 한 번 더 막는다.
        if (false == isClosing)
        {
            return;
        }

        gameObject.SetActive(false);
        // 던전 선택 확정 콜백(DungeonSelectedEvent로 이어짐)은 UI가 완전히 내려간 뒤,
        // dungeonConfirmDelay만큼 추가로 기다렸다가 발동한다.
        // onNavigationClosedCallback(TeleportUIClosedEvent)도 함께 미뤄야 한다 - 이 콜백이 바로
        // TownSystem.GetOffFromTheVehicle()로 이어지는데, 던전 확정 콜백(bCanGetOff=false 설정)보다
        // 먼저 실행되면 아직 bCanGetOff가 true인 상태라 캐릭터가 차에서 잘못 내려버린다.
        if (true == hasPendingDungeonConfirm)
        {
            hasPendingDungeonConfirm = false;
            if (null != dungeonConfirmDelayTween && true == dungeonConfirmDelayTween.IsActive())
            {
                dungeonConfirmDelayTween.Kill();
                dungeonConfirmDelayTween = null;
            }

            dungeonConfirmDelayTween = DOVirtual.DelayedCall(dungeonConfirmDelay, onDungeonConfirmDelayCompleteCallback).SetEase(Ease.Linear);
            return;
        }

        onNavigationClosedCallback?.Invoke();
    }

    private void OnDungeonConfirmDelayComplete()
    {
        dungeonConfirmDelayTween = null;
        // 순서 중요: 확정 콜백(bCanGetOff=false 등 상태 처리)이 onNavigationClosedCallback(TeleportUIClosedEvent)보다
        // 먼저 실행되어야 GetOffFromTheVehicle()이 안전하게 막힌다.
        onConfirmMapSelectedCallback?.Invoke(pendingConfirmMapType, pendingConfirmForestType);
        onNavigationClosedCallback?.Invoke();
    }

    // 내부 로직 - 해금 관리
    private void InitFirstPlayableRegionUnlock()
    {
        if (null == mapDataProvider)
        {
            return;
        }

        MapEnvironmentDatabase _db = mapDataProvider.GetMapEnvironmentDatabase();
        if (null == _db.mapDatas)
        {
            return;
        }

        for (int i = 0; i < _db.mapDatas.Count; i++)
        {
            MapEnvironmentDataInfo _regionInfo = _db.mapDatas[i];
            if (MapType.Town == _regionInfo.mapType)
            {
                continue;
            }

            if (false == _regionInfo.isUnlocked)
            {
                mapDataProvider.MarkMapUnlocked(_regionInfo.mapType);
                mapDataProvider.MarkMapUnlockAnimationPlayed(_regionInfo.mapType);
                mapDataProvider.MarkMapLevelAsRead(_regionInfo.mapType);
                if (null != _regionInfo.forestDatas && 0 < _regionInfo.forestDatas.Count)
                {
                    ForestType _firstSubRegion = _regionInfo.forestDatas[0].forestType;
                    mapDataProvider.MarkUnlocked(_regionInfo.mapType, _firstSubRegion);
                    mapDataProvider.MarkUnlockAnimationPlayed(_regionInfo.mapType, _firstSubRegion);
                    mapDataProvider.MarkMapAsRead(_regionInfo.mapType, _firstSubRegion);
                }
            }

            break; // 첫 번째 플레이 가능한 지역 하나만 체크하고 종료
        }
    }

    private void BuildUnlockQueues()
    {
        regionUnlockList.Clear();
        subRegionUnlockList.Clear();
        if (null == mapDataProvider)
        {
            return;
        }

        MapEnvironmentDatabase _db = mapDataProvider.GetMapEnvironmentDatabase();
        if (null == _db.mapDatas)
        {
            return;
        }

        for (int i = 0; i < _db.mapDatas.Count; i++)
        {
            MapEnvironmentDataInfo _regionInfo = _db.mapDatas[i];
            if (MapType.Town == _regionInfo.mapType)
            {
                continue;
            }

            if (true == _regionInfo.bCanAccess && false == _regionInfo.isUnlocked)
            {
                UnlockInfo _info;
                _info.isRegion = true;
                _info.mapType = _regionInfo.mapType;
                _info.forestType = ForestType.None;
                regionUnlockList.Add(_info);
            }

            if (null != _regionInfo.forestDatas)
            {
                for (int j = 0; j < _regionInfo.forestDatas.Count; j++)
                {
                    ForestEnvironmentInfo _subInfo = _regionInfo.forestDatas[j];
                    if (true == _subInfo.bCanAccess && false == _subInfo.isUnlocked)
                    {
                        UnlockInfo _subUnlockInfo;
                        _subUnlockInfo.isRegion = false;
                        _subUnlockInfo.mapType = _regionInfo.mapType;
                        _subUnlockInfo.forestType = _subInfo.forestType;
                        subRegionUnlockList.Add(_subUnlockInfo);
                    }
                }
            }
        }

        if (0 < regionUnlockList.Count)
        {
            hasRegionUnlockProductionPlayed = true;
            if (MapType.None == highestRegionBeforeUnlock)
            {
                highestRegionBeforeUnlock = GetHighestPlayableUnlockedRegion(_excludePendingUnlocks: true);
            }
        }
    }

    private void ProcessNextUnlock()
    {
        // 1순위: 현재 선택된(보여지고 있는) 맵의 서브지역 해금이 존재할 경우
        bool _hasCurrentMapSubRegionUnlock = false;
        for (int i = 0; i < subRegionUnlockList.Count; i++)
        {
            if (currentSelectedMapType == subRegionUnlockList[i].mapType)
            {
                _hasCurrentMapSubRegionUnlock = true;
                break;
            }
        }

        if (true == _hasCurrentMapSubRegionUnlock)
        {
            StartUnlockProduction();
            pendingSubRegionUnlockForestTypes.Clear();
            for (int i = subRegionUnlockList.Count - 1; 0 <= i; i--)
            {
                UnlockInfo _subInfo = subRegionUnlockList[i];
                if (currentSelectedMapType == _subInfo.mapType)
                {
                    pendingSubRegionUnlockForestTypes.Add(_subInfo.forestType);
                    subRegionUnlockList.RemoveAt(i);
                }
            }

            pendingRegionUnlockMapType = currentSelectedMapType; // mapType 캐싱 재사용

            if (true == IsTransitioning)
            {
                // 소지역 버튼들이 아직 등장 중이므로, 등장 연출 완료(OnSubRegionsShown) 시점까지 대기
                isPendingSubRegionUnlock = true;
                return;
            }

            // 트랜지션이 이미 완료된 상태라면 짧은 딜레이 후 바로 연출 진행
            float _delay = 0.1f;
            delayedCallTween = DOVirtual.DelayedCall(_delay, onSubRegionUnlockDelayCompleteCallback).SetEase(Ease.Linear);
            return;
        }

        // 2순위: 대지역 해금이 1개 이상 존재할 경우
        if (0 < regionUnlockList.Count)
        {
            StartUnlockProduction();
            bool _isMultiRegion = 1 < regionUnlockList.Count;
            float _speedRate = true == _isMultiRegion ? multiRegionUnlockSpeedRate : 1.0f;
            PlayNextRegionUnlock(_speedRate);
            return;
        }

        // 3순위: 그 외(현재 보고 있지 않은) 대지역의 서브지역 해금은 조용히 해금 처리 (NEW 뱃지만 표시됨)
        if (0 < subRegionUnlockList.Count)
        {
            for (int i = 0; i < subRegionUnlockList.Count; i++)
            {
                UnlockInfo _subInfo = subRegionUnlockList[i];
                mapDataProvider.MarkUnlocked(_subInfo.mapType, _subInfo.forestType);
                mapDataProvider.MarkUnlockAnimationPlayed(_subInfo.mapType, _subInfo.forestType);
            }

            subRegionUnlockList.Clear();
        }

        EndUnlockProduction();
    }

    private void OnSubRegionUnlockDelayComplete()
    {
        for (int i = 0; i < pendingSubRegionUnlockForestTypes.Count; i++)
        {
            mapDataProvider.MarkUnlocked(pendingRegionUnlockMapType, pendingSubRegionUnlockForestTypes[i]);
        }

        if (null != subRegionGroup)
        {
            subRegionGroup.PlayUnlockProduction(pendingSubRegionUnlockForestTypes, OnSubRegionUnlockMotionComplete);
        }
        else
        {
            OnSubRegionUnlockMotionComplete();
        }
    }

    private void OnSubRegionUnlockMotionComplete()
    {
        for (int i = 0; i < pendingSubRegionUnlockForestTypes.Count; i++)
        {
            mapDataProvider.MarkUnlockAnimationPlayed(pendingRegionUnlockMapType, pendingSubRegionUnlockForestTypes[i]);
        }

        pendingSubRegionUnlockForestTypes.Clear();
        ProcessNextUnlock();
    }

    // IPointerClickHandler 구현은 개별 컴포넌트(SimpleClickHandler)로 위임하여 제거함
    private void PlayNextRegionUnlock(float _speedRate)
    {
        if (0 == regionUnlockList.Count)
        {
            isRegionUnlockActive = false;
            ProcessNextUnlock();
            return;
        }

        isRegionUnlockActive = true;
        UnlockInfo _target = regionUnlockList[0];
        regionUnlockList.RemoveAt(0);
        mapDataProvider.MarkMapUnlocked(_target.mapType);
        pendingRegionUnlockMapType = _target.mapType;
        cachedUnlockSpeedRate = _speedRate;
        if (null != regionGroup)
        {
            regionGroup.PlayUnlockProduction(_target.mapType, _speedRate, OnRegionUnlockProductionComplete);
        }
        else
        {
            OnRegionUnlockProductionComplete();
        }
    }

    private void OnRegionUnlockProductionComplete()
    {
        mapDataProvider.MarkMapUnlockAnimationPlayed(pendingRegionUnlockMapType);
        PlayNextRegionUnlock(cachedUnlockSpeedRate);
    }

    private bool IsSubRegionActuallyUnlocked(MapType _mapType, ForestType _forestType)
    {
        if (null == mapDataProvider) return false;
        MapEnvironmentDatabase _db = mapDataProvider.GetMapEnvironmentDatabase();
        if (null == _db.mapDatas) return false;

        for (int i = 0; i < _db.mapDatas.Count; i++)
        {
            if (_mapType == _db.mapDatas[i].mapType)
            {
                List<ForestEnvironmentInfo> _forests = _db.mapDatas[i].forestDatas;
                if (null == _forests) return false;
                for (int j = 0; j < _forests.Count; j++)
                {
                    if (_forestType == _forests[j].forestType)
                    {
                        return _forests[j].isUnlocked;
                    }
                }
                break;
            }
        }
        return false;
    }

    private bool RestoreSessionState()
    {
        // 잔류된 소지역 세션 기록이 현재 세이브에서 실제로 해금된 상태인지 검증 (잠긴 소지역 기록 무효화)
        if (ENavFocusArea.SubRegionList == runtimeLastHoveredArea)
        {
            if (ForestType.None == runtimeLastHoveredForestType || false == IsSubRegionActuallyUnlocked(runtimeLastHoveredMapType, runtimeLastHoveredForestType))
            {
                runtimeLastHoveredArea = ENavFocusArea.None;
                runtimeLastHoveredMapType = MapType.None;
                runtimeLastHoveredForestType = ForestType.None;
            }
        }
        else if (ForestType.None != runtimeLastHoveredForestType)
        {
            if (false == IsSubRegionActuallyUnlocked(runtimeLastHoveredMapType, runtimeLastHoveredForestType))
            {
                runtimeLastHoveredArea = ENavFocusArea.None;
                runtimeLastHoveredMapType = MapType.None;
                runtimeLastHoveredForestType = ForestType.None;
            }
        }

        if (ForestType.None != runtimeLastVisitedForestType)
        {
            if (false == IsSubRegionActuallyUnlocked(runtimeLastVisitedMapType, runtimeLastVisitedForestType))
            {
                runtimeLastVisitedForestType = ForestType.None;
            }
        }

        // [규칙 4] 대지역 해금이 1개 이상 대기 중이거나 연출이 진행된 경우:
        // 해금 전에 내가 갈 수 있었던 최상 대지역을 선택 (만약 대지역 2가 해금됐으면 대지역 1에 위치)
        if (0 < regionUnlockList.Count || true == hasRegionUnlockProductionPlayed)
        {
            if (MapType.None == highestRegionBeforeUnlock)
            {
                highestRegionBeforeUnlock = GetHighestPlayableUnlockedRegion(_excludePendingUnlocks: true);
            }

            MapType _highestBeforeUnlock = (MapType.None != highestRegionBeforeUnlock)
                ? highestRegionBeforeUnlock
                : GetHighestPlayableUnlockedRegion(_excludePendingUnlocks: true);

            if (MapType.None != _highestBeforeUnlock)
            {
                HandleRegionSelected(_highestBeforeUnlock, true, true);
                return true;
            }
        }

        // [규칙 2] 소지역 해금이거나 일반 오픈인 경우:
        // 1번에서 저장한 마지막 Hover 위치에서 시작
        if (ENavFocusArea.SubRegionList == runtimeLastHoveredArea && MapType.None != runtimeLastHoveredMapType && false == IsDemoRestrictedMapType(runtimeLastHoveredMapType))
        {
            HandleRegionSelected(runtimeLastHoveredMapType, true, true);
            return true;
        }

        if (ENavFocusArea.RegionList == runtimeLastHoveredArea && MapType.None != runtimeLastHoveredMapType && false == IsDemoRestrictedMapType(runtimeLastHoveredMapType))
        {
            HandleRegionSelected(runtimeLastHoveredMapType, true, true);
            return true;
        }

        // 이전 방문 기록 폴백
        if (ForestType.None != runtimeLastVisitedForestType && MapType.None != runtimeLastVisitedMapType && false == IsDemoRestrictedMapType(runtimeLastVisitedMapType))
        {
            HandleRegionSelected(runtimeLastVisitedMapType, true, true);
            return true;
        }

        if (MapType.None != runtimeLastSelectedMapType && false == IsDemoRestrictedMapType(runtimeLastSelectedMapType))
        {
            HandleRegionSelected(runtimeLastSelectedMapType, true, true);
            return true;
        }

        // [규칙 3] 1번에서 언급된 Hover 위치가 저장되어 있지 않을 땐
        // 내가 갈 수 있는 최상 대지역에 Hover된다. (게임 처음 시작 or 메인 후 이어하기 상황)
        MapType _highestPlayable = GetHighestPlayableUnlockedRegion(_excludePendingUnlocks: false);
        if (MapType.None != _highestPlayable)
        {
            HandleRegionSelected(_highestPlayable, true, true);
            return true;
        }

        return false;
    }

    private void MarkCurrentRegionAsRead()
    {
        if (MapType.None != currentSelectedMapType && null != mapDataProvider)
        {
            mapDataProvider.MarkMapLevelAsRead(currentSelectedMapType);
            MapEnvironmentDatabase _db = mapDataProvider.GetMapEnvironmentDatabase();
            if (null != _db.mapDatas)
            {
                for (int i = 0; i < _db.mapDatas.Count; i++)
                {
                    if (currentSelectedMapType == _db.mapDatas[i].mapType)
                    {
                        List<ForestEnvironmentInfo> _forestDatas = _db.mapDatas[i].forestDatas;
                        if (null != _forestDatas)
                        {
                            for (int j = 0; j < _forestDatas.Count; j++)
                            {
                                mapDataProvider.MarkMapAsRead(currentSelectedMapType, _forestDatas[j].forestType);
                            }
                        }

                        break;
                    }
                }
            }

            if (null != regionGroup)
            {
                regionGroup.ClearNewIndicator(currentSelectedMapType);
            }
        }
    }

    private void MarkAllUnlockedAsRead()
    {
        if (null == mapDataProvider) return;
        MapEnvironmentDatabase _db = mapDataProvider.GetMapEnvironmentDatabase();
        if (null != _db.mapDatas)
        {
            for (int i = 0; i < _db.mapDatas.Count; i++)
            {
                if (true == _db.mapDatas[i].isUnlocked)
                {
                    mapDataProvider.MarkMapLevelAsRead(_db.mapDatas[i].mapType);
                    List<ForestEnvironmentInfo> _forestDatas = _db.mapDatas[i].forestDatas;
                    if (null != _forestDatas)
                    {
                        for (int j = 0; j < _forestDatas.Count; j++)
                        {
                            if (true == _forestDatas[j].isUnlocked)
                            {
                                mapDataProvider.MarkMapAsRead(_db.mapDatas[i].mapType, _forestDatas[j].forestType);
                            }
                        }
                    }
                }
            }
        }
    }

    // 퍼블릭 콜백 핸들러 (버튼들에서 호출)
    public void HandleRegionSelected(MapType _mapType, bool _force = false, bool _playClickAnim = true)
    {
        if (true == isClosing)
        {
            return;
        }

        if (false == _force && true == IsInputBlockedExceptTransition && false == isUnlockingProductionActive)
        {
            return;
        }

        if (currentSelectedMapType == _mapType)
        {
            if (true == _force && true == _playClickAnim)
            {
                Sound.PlayUI(SoundID.NaviSelectStart);
                if (null != currentRegionNameText)
                {
                    if (null != regionNameTween && true == regionNameTween.IsActive())
                    {
                        regionNameTween.Kill();
                        regionNameTween = null;
                        currentRegionNameText.transform.localScale = Vector3.one;
                    }

                    regionNameTween = currentRegionNameText.transform.DOPunchScale(
                    new Vector3(0f, -regionNamePunchScaleY, 0f),
                    regionNameAnimDuration,
                    regionNameAnimVibrato,
                    regionNameAnimElasticity
                    );
                }
            }

            // 동일한 대지역 재클릭 무시 (토글 안함)
            return;
        }

        // 데모 버전 체크: 첫 대지역 해금 연출 이후 해당 대지역 클릭 시 데모 안내 표시
        if (false == _force && true == IsDemoRestrictedMapType(_mapType))
        {
            ShowDemoNoticeOverlay(_mapType);
            return;
        }

        IsTransitioning = true;
        MarkCurrentRegionAsRead();
        currentSelectedMapType = _mapType;
        runtimeLastSelectedMapType = _mapType;
        currentSelectedForestType = ForestType.None;
        if (true == _playClickAnim)
        {
            Sound.PlayUI(SoundID.NaviSelectStart);
        }

        if (null != currentRegionNameText && null != localizationManager)
        {
            string _localizedName = localizationManager.GetText(_mapType);
            if (false == string.IsNullOrEmpty(_localizedName))
            {
                currentRegionNameText.text = _localizedName;
                if (null != regionNameTween && true == regionNameTween.IsActive())
                {
                    regionNameTween.Kill();
                    regionNameTween = null;
                    currentRegionNameText.transform.localScale = Vector3.one;
                }

                if (true == _playClickAnim)
                {
                    regionNameTween = currentRegionNameText.transform.DOPunchScale(
                    new Vector3(0f, -regionNamePunchScaleY, 0f),
                    regionNameAnimDuration,
                    regionNameAnimVibrato,
                    regionNameAnimElasticity
                    );
                }
            }
        }

        if (null != regionGroup)
        {
            regionGroup.SetSelectRegion(_mapType, _playClickAnim);
            Transform _regionBtnTransform = regionGroup.GetRegionTransform(_mapType);
            if (MapType.None != _mapType && null != subRegionGroup)
            {
                subRegionGroup.ShowSubRegionsForMap(_mapType, _regionBtnTransform, mapDataProvider, cachedOnSubRegionsShown);
            }
            else
            {
                IsTransitioning = false;
            }
        }
        else
        {
            IsTransitioning = false;
        }
    }

    private void OnSubRegionsShown()
    {
        IsTransitioning = false;
        // 진입 예약은 이번 등장에만 유효하다. 아래 조기 반환 경로에서도 남지 않게 먼저 꺼낸다.
        bool _isSubFocusPending = isSubFocusPendingAfterTransition;
        isSubFocusPendingAfterTransition = false;

        if (true == isClosing)
        {
            return;
        }

        // 대기 중인 소지역 해금 연출이 있다면 지금 시작
        if (true == isPendingSubRegionUnlock)
        {
            isPendingSubRegionUnlock = false;
            float _delay = 0.1f;
            delayedCallTween = DOVirtual.DelayedCall(_delay, onSubRegionUnlockDelayCompleteCallback).SetEase(Ease.Linear);
            return;
        }

        // 해금 연출이 진행 중이거나 대기 중인 경우 포커스를 잡지 않고 대기
        if (true == isUnlockingProductionActive || 0 < regionUnlockList.Count || true == isRegionUnlockActive)
        {
            return;
        }

        // 등장 연출 중 데모 대지역으로 이동을 시도해 안내가 떠 있으면 포커스를 잡지 않는다.
        // (안내 뒤의 대지역 버튼에 커서가 놓이는 것을 막는다. 닫힐 때 HandleDemoNoticeClosed가 포커스를 잡는다)
        if (null != demoNotice && true == demoNotice.IsDemoNoticeActive)
        {
            return;
        }

        if (null != inputManager && true == inputManager.IsGamepadMode)
        {
            if (true == _isSubFocusPending && ENavFocusArea.RegionList == currentFocusArea)
            {
                EnterSubRegionField(currentSelectedMapType);
                return;
            }

            if (ENavFocusArea.SubRegionList == runtimeLastHoveredArea && null != subRegionGroup)
            {
                ForestType _targetForest = runtimeLastHoveredForestType;
                if (ForestType.None != _targetForest)
                {
                    int _subIdx = subRegionGroup.GetSubRegionIndex(_targetForest);
                    if (0 <= _subIdx)
                    {
                        IReadOnlyList<HUD_PopupNav_SubRegionBtn> _subs = subRegionGroup.GetActiveSubRegionButtons();
                        if (null != _subs && _subIdx < _subs.Count && null != _subs[_subIdx] && true == _subs[_subIdx].IsUnlocked)
                        {
                            currentFocusArea = ENavFocusArea.SubRegionList;
                            focusedSubRegionIndex = _subIdx;
                            subRegionGroup.FocusSubRegionButton(focusedSubRegionIndex);
                            Sound.PlayUI(SoundID.NaviSubHover);
                            if (null != regionGroup) regionGroup.StopAllHoverEffects();
                            return;
                        }
                    }
                }
            }

            // 이전 유효한 소지역 호버 기록이 없거나 잠겨있는 경우 소지역 호버 효과 차단 및 대지역 포커스 유지
            if (null != subRegionGroup)
            {
                subRegionGroup.StopAllHoverEffects();
            }
            currentFocusArea = ENavFocusArea.RegionList;
            if (null != regionGroup)
            {
                int _expectedIdx = regionGroup.GetActiveRegionIndex(currentSelectedMapType);
                if (0 <= _expectedIdx)
                {
                    focusedRegionIndex = _expectedIdx;
                }
                else
                {
                    IReadOnlyList<HUD_PopupNav_RegionBtn> _activeRegions = regionGroup.GetActiveRegionButtons();
                    if (null != _activeRegions && (0 > focusedRegionIndex || focusedRegionIndex >= _activeRegions.Count))
                    {
                        focusedRegionIndex = 0;
                    }
                }
                regionGroup.FocusRegionButton(focusedRegionIndex);
            }
        }
        else
        {
            if (null != subRegionGroup)
            {
                subRegionGroup.EvaluateAllHoverStates();
            }

            if (null != regionGroup)
            {
                regionGroup.EvaluateAllHoverStates();
            }
        }
    }

    public void HandleSubRegionHovered(ForestType _forestType, Transform _subRegionTransform, ForestEnvironmentInfo _info)
    {
        if (true == IsInputBlocked)
        {
            return;
        }

        runtimeLastHoveredArea = ENavFocusArea.SubRegionList;
        runtimeLastHoveredMapType = currentSelectedMapType;
        runtimeLastHoveredForestType = _forestType;
        runtimeLastVisitedForestType = _forestType;
    }

    public void HandleSubRegionUnhovered()
    {
        if (true == IsInputBlocked)
        {
            return;
        }
    }

    public void HandleRegionHovered(MapType _mapType)
    {
        if (true == IsInputBlockedExceptTransition)
        {
            return;
        }

        runtimeLastHoveredArea = ENavFocusArea.RegionList;
        runtimeLastHoveredMapType = _mapType;
        runtimeLastHoveredForestType = ForestType.None;
    }

    public void HandleRegionUnhovered()
    {
        if (true == IsInputBlocked)
        {
            return;
        }
    }

    public void HandleSubRegionSelected(ForestType _forestType)
    {
        if (true == IsInputBlocked)
        {
            return;
        }

        currentSelectedForestType = _forestType;
        runtimeLastHoveredArea = ENavFocusArea.SubRegionList;
        runtimeLastHoveredMapType = currentSelectedMapType;
        runtimeLastHoveredForestType = _forestType;
        runtimeLastVisitedMapType = currentSelectedMapType;
        runtimeLastVisitedForestType = _forestType;
        runtimeLastSelectedMapType = currentSelectedMapType;
        if (null != subRegionGroup)
        {
            subRegionGroup.SetSelectSubRegion(_forestType);
        }

        if (MapType.None != currentSelectedMapType && ForestType.None != currentSelectedForestType)
        {
            hasPendingDungeonConfirm = true;
            pendingConfirmMapType = currentSelectedMapType;
            pendingConfirmForestType = currentSelectedForestType;
            DungeonConfirmStartedEvent?.Invoke();
            Close(_playCloseSound: false);
        }
    }

#region Gamepad Navigation

    public MapType GetHighestPlayableUnlockedRegion(bool _excludePendingUnlocks = false)
    {
        if (null == mapDataProvider) return MapType.None;

        MapEnvironmentDatabase _db = mapDataProvider.GetMapEnvironmentDatabase();
        if (null == _db.mapDatas) return MapType.None;

        MapType _highest = MapType.None;

        for (int i = 0; i < _db.mapDatas.Count; i++)
        {
            MapEnvironmentDataInfo _data = _db.mapDatas[i];
            if (MapType.Town == _data.mapType) continue;
            if (true == IsDemoRestrictedMapType(_data.mapType)) continue;

            if (true == _excludePendingUnlocks)
            {
                bool _isPending = false;
                for (int p = 0; p < regionUnlockList.Count; p++)
                {
                    if (regionUnlockList[p].mapType == _data.mapType)
                    {
                        _isPending = true;
                        break;
                    }
                }
                if (true == _isPending) continue;
            }

            if (true == _data.isUnlocked)
            {
                _highest = _data.mapType;
            }
        }

        return _highest;
    }

    public int GetHighestUnlockedAndPlayableRegionIndex(bool _excludePendingUnlocks = false)
    {
        if (null == regionGroup) return 0;
        IReadOnlyList<HUD_PopupNav_RegionBtn> _activeRegions = regionGroup.GetActiveRegionButtons();
        if (null == _activeRegions || 0 == _activeRegions.Count) return 0;

        int _highestIdx = -1;
        for (int i = 0; i < _activeRegions.Count; i++)
        {
            HUD_PopupNav_RegionBtn _btn = _activeRegions[i];
            if (null == _btn) continue;

            MapType _map = _btn.GetMapType();
            if (true == IsDemoRestrictedMapType(_map)) continue;

            if (true == _excludePendingUnlocks)
            {
                bool _isPending = false;
                for (int p = 0; p < regionUnlockList.Count; p++)
                {
                    if (regionUnlockList[p].mapType == _map)
                    {
                        _isPending = true;
                        break;
                    }
                }
                if (true == _isPending) continue;
            }

            if (true == _btn.IsUnlocked)
            {
                _highestIdx = i;
            }
        }

        return (0 <= _highestIdx) ? _highestIdx : 0;
    }

    public int GetFirstUnlockedAndPlayableRegionIndex()
    {
        if (null == regionGroup) return 0;
        IReadOnlyList<HUD_PopupNav_RegionBtn> _activeRegions = regionGroup.GetActiveRegionButtons();
        if (null == _activeRegions || 0 == _activeRegions.Count) return 0;

        for (int i = 0; i < _activeRegions.Count; i++)
        {
            if (null != _activeRegions[i] && true == _activeRegions[i].IsUnlocked && false == IsDemoRestrictedMapType(_activeRegions[i].GetMapType()))
            {
                return i;
            }
        }
        return 0;
    }

    private void SetupInitialGamepadFocus()
    {
        if (null == inputManager || false == inputManager.IsGamepadMode)
        {
            currentFocusArea = ENavFocusArea.None;
            return;
        }

        if (true == isClosing)
        {
            return;
        }

        // 해금 연출이 대기 중이거나 진행 중인 경우 연출이 모두 끝날 때까지 포커스 및 커서 박스 대기 (숨김)
        if (true == isUnlockingProductionActive || true == isPendingUnlockProcess || 0 < regionUnlockList.Count || true == isRegionUnlockActive || 0 < subRegionUnlockList.Count)
        {
            if (null != regionGroup) regionGroup.StopAllHoverEffects();
            if (null != subRegionGroup) subRegionGroup.StopAllHoverEffects();
            if (null != cursorBoxUI) cursorBoxUI.HideImmediately();
            return;
        }

        // [규칙 4] 대지역 해금 연출이 실행된 경우:
        // 해금 전에 내가 갈 수 있었던 최상 대지역에 Hover된다. (만약 대지역 2가 해금됐으면 대지역 1에 위치)
        if (true == hasRegionUnlockProductionPlayed)
        {
            hasRegionUnlockProductionPlayed = false;
            MapType _targetMap = (MapType.None != highestRegionBeforeUnlock)
                ? highestRegionBeforeUnlock
                : GetHighestPlayableUnlockedRegion(_excludePendingUnlocks: false);
            highestRegionBeforeUnlock = MapType.None;

            currentFocusArea = ENavFocusArea.RegionList;
            if (null != regionGroup)
            {
                int _regIdx = regionGroup.GetActiveRegionIndex(_targetMap);
                focusedRegionIndex = (0 <= _regIdx) ? _regIdx : 0;
                regionGroup.FocusRegionButton(focusedRegionIndex);
            }

            if (null != subRegionGroup)
            {
                subRegionGroup.StopAllHoverEffects();
            }

            runtimeLastHoveredArea = ENavFocusArea.RegionList;
            runtimeLastHoveredMapType = _targetMap;
            runtimeLastHoveredForestType = ForestType.None;
            runtimeLastSelectedMapType = _targetMap;
            currentSelectedMapType = _targetMap;
            return;
        }

        // [규칙 1 & 2] 마지막 Hover 위치가 소지역이었던 경우:
        if (ENavFocusArea.SubRegionList == runtimeLastHoveredArea && null != subRegionGroup)
        {
            ForestType _targetForest = runtimeLastHoveredForestType;
            if (ForestType.None != _targetForest)
            {
                int _visitedSubIdx = subRegionGroup.GetSubRegionIndex(_targetForest);
                if (0 <= _visitedSubIdx)
                {
                    IReadOnlyList<HUD_PopupNav_SubRegionBtn> _subs = subRegionGroup.GetActiveSubRegionButtons();
                    if (null != _subs && _visitedSubIdx < _subs.Count && null != _subs[_visitedSubIdx] && true == _subs[_visitedSubIdx].IsUnlocked)
                    {
                        currentFocusArea = ENavFocusArea.SubRegionList;
                        focusedSubRegionIndex = _visitedSubIdx;
                        if (true == IsTransitioning)
                        {
                            if (null != regionGroup) regionGroup.StopAllHoverEffects();
                            if (null != subRegionGroup) subRegionGroup.StopAllHoverEffects();
                            return;
                        }

                        subRegionGroup.FocusSubRegionButton(focusedSubRegionIndex);
                        Sound.PlayUI(SoundID.NaviSubHover);
                        if (null != regionGroup) regionGroup.StopAllHoverEffects();
                        return;
                    }
                }
            }
        }

        // [규칙 1 & 2] 마지막 Hover 위치가 대지역이었던 경우:
        if (ENavFocusArea.RegionList == runtimeLastHoveredArea && null != regionGroup)
        {
            MapType _targetMap = runtimeLastHoveredMapType;
            if (MapType.None != _targetMap && false == IsDemoRestrictedMapType(_targetMap))
            {
                int _curIdx = regionGroup.GetActiveRegionIndex(_targetMap);
                IReadOnlyList<HUD_PopupNav_RegionBtn> _regions = regionGroup.GetActiveRegionButtons();
                if (0 <= _curIdx && null != _regions && _curIdx < _regions.Count && null != _regions[_curIdx] && true == _regions[_curIdx].IsUnlocked)
                {
                    currentFocusArea = ENavFocusArea.RegionList;
                    focusedRegionIndex = _curIdx;
                    if (true == IsTransitioning)
                    {
                        if (null != regionGroup) regionGroup.StopAllHoverEffects();
                        if (null != subRegionGroup) subRegionGroup.StopAllHoverEffects();
                        return;
                    }

                    regionGroup.FocusRegionButton(focusedRegionIndex);
                    if (null != subRegionGroup) subRegionGroup.StopAllHoverEffects();
                    if (currentSelectedMapType != _targetMap)
                    {
                        HandleRegionSelected(_targetMap, _force: true, _playClickAnim: false);
                    }
                    return;
                }
            }
        }

        // [규칙 3] 1번에서 언급된 Hover 위치가 저장되어 있지 않을 땐
        // 내가 갈 수 있는 최상 대지역에 Hover된다. (게임 처음 시작 or 메인 후 이어하기 상황)
        currentFocusArea = ENavFocusArea.RegionList;
        if (null != regionGroup)
        {
            MapType _targetMap = currentSelectedMapType;
            if (MapType.None == _targetMap || true == IsDemoRestrictedMapType(_targetMap))
            {
                _targetMap = GetHighestPlayableUnlockedRegion(_excludePendingUnlocks: false);
                currentSelectedMapType = _targetMap;
            }

            int _curIdx = regionGroup.GetActiveRegionIndex(_targetMap);
            IReadOnlyList<HUD_PopupNav_RegionBtn> _regions = regionGroup.GetActiveRegionButtons();
            if (0 <= _curIdx && null != _regions && _curIdx < _regions.Count && null != _regions[_curIdx] && true == _regions[_curIdx].IsUnlocked && false == IsDemoRestrictedMapType(_regions[_curIdx].GetMapType()))
            {
                focusedRegionIndex = _curIdx;
            }
            else
            {
                focusedRegionIndex = GetHighestUnlockedAndPlayableRegionIndex(_excludePendingUnlocks: false);
            }

            if (true == IsTransitioning)
            {
                if (null != regionGroup) regionGroup.StopAllHoverEffects();
                if (null != subRegionGroup) subRegionGroup.StopAllHoverEffects();
                return;
            }

            regionGroup.FocusRegionButton(focusedRegionIndex);
        }

        if (null != subRegionGroup)
        {
            subRegionGroup.StopAllHoverEffects();
        }
    }

    private void Update()
    {
        if (false == gameObject.activeInHierarchy || true == isClosing) return;
        if (null == inputManager || false == inputManager.IsGamepadMode) return;

        // 1. 방향 입력 (LeftStick & D-Pad & Keyboard)
        Vector2 _dir = Vector2.zero;
        if (null != Gamepad.current)
        {
            Vector2 _stick = Gamepad.current.leftStick.ReadValue();
            if (Mathf.Abs(_stick.x) >= 0.5f || Mathf.Abs(_stick.y) >= 0.5f)
            {
                _dir = _stick;
            }
            else
            {
                // 스틱이 임계값 미만일 때만 십자키를 읽는다(판정 결과는 이전과 같다).
                Vector2 _dpad = Gamepad.current.dpad.ReadValue();
                if (Mathf.Abs(_dpad.x) >= 0.5f || Mathf.Abs(_dpad.y) >= 0.5f)
                    _dir = _dpad;
            }
        }

        if (Vector2.zero == _dir && null != Keyboard.current)
        {
            if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) _dir.y = 1f;
            else if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) _dir.y = -1f;
            if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) _dir.x = -1f;
            else if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) _dir.x = 1f;
        }

        ProcessDirectionalInput(_dir);
        // 2. 선택/확정 버튼: 게임패드 UI 확인(A) 또는 키보드 Enter/Space
        bool _confirmPressed = false;
        if (null != inputManager && true == inputManager.WasGamepadUIConfirmPressedThisFrame)
        {
            _confirmPressed = true;
        }
        else if (null != Keyboard.current && (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame))
        {
            _confirmPressed = true;
        }

        if (true == _confirmPressed)
        {
            OnUIConfirmPressed();
        }
    }

    private void ProcessDirectionalInput(Vector2 _input)
    {
        float _absX = Mathf.Abs(_input.x);
        float _absY = Mathf.Abs(_input.y);
        bool _hasDirectionalInput = (_absX >= NAVIGATION_ACTIVATE_THRESHOLD || _absY >= NAVIGATION_ACTIVATE_THRESHOLD);
        bool _isReleased = (_absX < NAVIGATION_RELEASE_THRESHOLD && _absY < NAVIGATION_RELEASE_THRESHOLD);
        if (true == _isReleased)
        {
            isNavigationAxisInUse = false;
            navigationRepeatDelta = 0;
            return;
        }

        if (true == isNavigationAxisInUse)
        {
            TryRepeatVerticalNavigation(_input);
            return;
        }

        if (false == _hasDirectionalInput)
        {
            return;
        }

        if (Time.unscaledTime < nextNavigationAllowedTime)
        {
            return;
        }

        // 데모 안내 패널이 열려있는 경우: 데모 패널에 방향 입력 위임 후 메인 네비게이션 차단
        if (null != demoNotice && true == demoNotice.IsDemoNoticeShowing)
        {
            isNavigationAxisInUse = true;
            navigationRepeatDelta = 0;
            nextNavigationAllowedTime = Time.unscaledTime + NAVIGATION_COOLDOWN;
            demoNotice.HandleDirectionalInput(_input);
            return;
        }

        // 소지역 등장 연출(IsTransitioning)은 여기서 막지 않는다 - 연출 중에도 대지역 이동은 허용한다.
        if (true == IsInputBlockedExceptTransition)
        {
            return;
        }

        // 연출 중에는 대지역 칸 입력만 받는다(소지역 버튼이 아직 다 나오지 않았다).
        // 대지역 칸의 오른쪽 입력은 EnterSubRegionField에서 진입 예약으로 바뀐다.
        if (true == IsTransitioning && ENavFocusArea.RegionList != currentFocusArea)
        {
            return;
        }

        isNavigationAxisInUse = true;
        navigationRepeatDelta = 0;
        nextNavigationAllowedTime = Time.unscaledTime + NAVIGATION_COOLDOWN;
        if (ENavFocusArea.RegionList == currentFocusArea)
        {
            HandleRegionNavigationInput(_input);
        }
        else if (ENavFocusArea.SubRegionList == currentFocusArea)
        {
            HandleSubRegionNavigationInput(_input);
        }
        else
        {
            SetupInitialGamepadFocus();
        }
    }

    // 위/아래를 계속 누르고 있으면 NAVIGATION_REPEAT_INITIAL_DELAY 뒤부터 NAVIGATION_REPEAT_INTERVAL마다 대지역을 한 칸씩 옮긴다.
    // 반복 간격이 새 입력 쿨다운(NAVIGATION_COOLDOWN)보다 짧으므로 쿨다운은 보지 않는다.
    private void TryRepeatVerticalNavigation(Vector2 _input)
    {
        if (0 == navigationRepeatDelta)
        {
            return;
        }

        // 가로를 함께 누르거나 방향이 바뀌면 반복하지 않는다(기존처럼 놓았다 다시 눌러야 한다).
        if (Mathf.Abs(_input.x) >= NAVIGATION_ACTIVATE_THRESHOLD || navigationRepeatDelta != GetVerticalRegionDelta(_input))
        {
            return;
        }

        if (Time.unscaledTime < nextNavigationRepeatTime)
        {
            return;
        }

        if (true == IsInputBlockedExceptTransition || ENavFocusArea.RegionList != currentFocusArea)
        {
            navigationRepeatDelta = 0;
            return;
        }

        if (true == MoveRegionFocus(navigationRepeatDelta))
        {
            nextNavigationRepeatTime = Time.unscaledTime + NAVIGATION_REPEAT_INTERVAL;
        }
        else
        {
            // 끝·잠김·데모 안내에 닿으면 멈춘다(잠김 소리가 반복 간격마다 울리지 않게).
            navigationRepeatDelta = 0;
        }
    }

    private void BeginVerticalRepeat(int _delta)
    {
        navigationRepeatDelta = _delta;
        nextNavigationRepeatTime = Time.unscaledTime + NAVIGATION_REPEAT_INITIAL_DELAY;
    }

    // 위 입력 = 인덱스 -1(위쪽 대지역), 아래 입력 = +1. 기존 HandleRegionNavigationInput의 판정과 같다.
    private int GetVerticalRegionDelta(Vector2 _input)
    {
        if (_input.y >= NAVIGATION_ACTIVATE_THRESHOLD)
        {
            return -1;
        }

        if (_input.y <= -NAVIGATION_ACTIVATE_THRESHOLD)
        {
            return 1;
        }

        return 0;
    }

    private void OnMoveInputReceived(Vector2 _input)
    {
        ProcessDirectionalInput(_input);
    }

    private void HandleRegionNavigationInput(Vector2 _input)
    {
        if (null == regionGroup) return;
        IReadOnlyList<HUD_PopupNav_RegionBtn> _activeRegions = regionGroup.GetActiveRegionButtons();
        if (null == _activeRegions || 0 == _activeRegions.Count) return;
        // 우측 입력 (Right Stick / DPad Right / D / RightArrow) -> 소지역 필드로 포커스 이동
        if (_input.x >= NAVIGATION_ACTIVATE_THRESHOLD)
        {
            if (0 <= focusedRegionIndex && focusedRegionIndex < _activeRegions.Count)
            {
                HUD_PopupNav_RegionBtn _curBtn = _activeRegions[focusedRegionIndex];
                if (null != _curBtn && true == _curBtn.IsUnlocked)
                {
                    if (true == IsDemoRestrictedMapType(_curBtn.GetMapType()))
                    {
                        ShowDemoNoticeOverlay(_curBtn.GetMapType());
                        return;
                    }

                    EnterSubRegionField(_curBtn.GetMapType());
                    return;
                }
                else
                {
                    Sound.PlayUI(SoundID.NaviLocked);

                    if (null != _curBtn)
                    {
                        _curBtn.PlayLockedInteraction();
                    }

                    return;
                }
            }
        }

        // 상하 입력 -> 대지역 간 이동
        int _delta = GetVerticalRegionDelta(_input);
        if (true == MoveRegionFocus(_delta))
        {
            BeginVerticalRepeat(_delta);
        }
    }

    // 대지역 포커스를 _delta칸 옮기고 그 대지역을 선택한다. 실제로 옮겼으면 true.
    // 끝(이동 없음)·잠김(잠김 소리)·데모 제한(안내 표시)이면 false.
    private bool MoveRegionFocus(int _delta)
    {
        if (0 == _delta || null == regionGroup) return false;
        IReadOnlyList<HUD_PopupNav_RegionBtn> _activeRegions = regionGroup.GetActiveRegionButtons();
        if (null == _activeRegions || 0 == _activeRegions.Count) return false;
        int _prevIdx = focusedRegionIndex;
        int _nextIdx = Mathf.Clamp(focusedRegionIndex + _delta, 0, _activeRegions.Count - 1);
        if (_prevIdx == _nextIdx) return false;
        HUD_PopupNav_RegionBtn _candidateBtn = _activeRegions[_nextIdx];
        if (null == _candidateBtn) return false;
        if (false == _candidateBtn.IsUnlocked)
        {
            Sound.PlayUI(SoundID.NaviLocked);
            _candidateBtn.PlayLockedInteraction();
            return false;
        }

        if (true == IsDemoRestrictedMapType(_candidateBtn.GetMapType()))
        {
            ShowDemoNoticeOverlay(_candidateBtn.GetMapType());
            return false;
        }

        // 다른 대지역으로 옮기면 직전 대지역에 걸어둔 소지역 진입 예약은 취소한다.
        isSubFocusPendingAfterTransition = false;
        focusedRegionIndex = _nextIdx;
        regionGroup.FocusRegionButton(focusedRegionIndex);
        Sound.PlayUI(SoundID.NaviSelectStart);
        HandleRegionSelected(_candidateBtn.GetMapType(), _force: true, _playClickAnim: false);

        runtimeLastHoveredArea = ENavFocusArea.RegionList;
        runtimeLastHoveredMapType = _candidateBtn.GetMapType();
        runtimeLastHoveredForestType = ForestType.None;
        return true;
    }

    private bool IsRegionMoveAtEdge(int _delta)
    {
        if (null == regionGroup) return true;
        IReadOnlyList<HUD_PopupNav_RegionBtn> _activeRegions = regionGroup.GetActiveRegionButtons();
        if (null == _activeRegions || 0 == _activeRegions.Count) return true;
        int _nextIdx = Mathf.Clamp(focusedRegionIndex + _delta, 0, _activeRegions.Count - 1);
        return _nextIdx == focusedRegionIndex;
    }

    // 대지역 → 소지역 필드 진입(오른쪽 입력 / A 공용). 이 선택으로 소지역 등장 연출이 진행 중이면
    // 아직 나오지 않은 버튼에 커서를 놓지 않고 예약만 걸어 둔다(OnSubRegionsShown에서 진입).
    private void EnterSubRegionField(MapType _mapType)
    {
        HandleRegionSelected(_mapType, _force: true, _playClickAnim: false);
        if (true == IsTransitioning)
        {
            isSubFocusPendingAfterTransition = true;
            return;
        }

        currentFocusArea = ENavFocusArea.SubRegionList;
        if (null != regionGroup)
        {
            regionGroup.StopAllHoverEffects();
        }

        if (null != subRegionGroup)
        {
            focusedSubRegionIndex = subRegionGroup.GetFirstUnlockedSubRegionIndex();
            subRegionGroup.FocusSubRegionButton(focusedSubRegionIndex);
            Sound.PlayUI(SoundID.NaviSubHover);

            IReadOnlyList<HUD_PopupNav_SubRegionBtn> _subs = subRegionGroup.GetActiveSubRegionButtons();
            if (null != _subs && 0 <= focusedSubRegionIndex && focusedSubRegionIndex < _subs.Count && null != _subs[focusedSubRegionIndex])
            {
                runtimeLastHoveredArea = ENavFocusArea.SubRegionList;
                runtimeLastHoveredMapType = currentSelectedMapType;
                runtimeLastHoveredForestType = _subs[focusedSubRegionIndex].GetForestType();
                runtimeLastVisitedForestType = runtimeLastHoveredForestType;
            }
        }
    }

    // 소지역 필드 → 대지역 필드 복귀(1번 소지역에서 왼쪽 / 소지역에서 위·아래 공용)
    private void ReturnFocusToRegionList(bool _playSound)
    {
        currentFocusArea = ENavFocusArea.RegionList;
        if (null != subRegionGroup)
        {
            subRegionGroup.StopAllHoverEffects();
        }

        if (null != regionGroup)
        {
            int _curIdx = regionGroup.GetActiveRegionIndex(currentSelectedMapType);
            if (0 <= _curIdx)
            {
                focusedRegionIndex = _curIdx;
            }
            regionGroup.FocusRegionButton(focusedRegionIndex);
            if (true == _playSound)
            {
                Sound.PlayUI(SoundID.NaviMainHover);
            }
        }

        runtimeLastHoveredArea = ENavFocusArea.RegionList;
        runtimeLastHoveredMapType = currentSelectedMapType;
        runtimeLastHoveredForestType = ForestType.None;
    }

    private void HandleSubRegionNavigationInput(Vector2 _input)
    {
        if (null == subRegionGroup) return;
        IReadOnlyList<HUD_PopupNav_SubRegionBtn> _activeSubRegions = subRegionGroup.GetActiveSubRegionButtons();
        if (null == _activeSubRegions || 0 == _activeSubRegions.Count) return;
        // 소지역 필드: 좌우는 소지역 간 이동, (좌우 입력이 없을 때) 위·아래는 대지역 칸으로 돌아가며 대지역 변경
        int _delta = 0;
        if (_input.x <= -NAVIGATION_ACTIVATE_THRESHOLD)
        {
            _delta = -1;
        }
        else if (_input.x >= NAVIGATION_ACTIVATE_THRESHOLD)
        {
            _delta = 1;
        }

        if (0 == _delta)
        {
            int _regionDelta = GetVerticalRegionDelta(_input);
            if (0 == _regionDelta) return;

            ReturnFocusToRegionList(_playSound: false);
            // 더 갈 대지역이 없으면 대지역 칸으로 돌아온 것만 알린다
            if (true == IsRegionMoveAtEdge(_regionDelta))
            {
                Sound.PlayUI(SoundID.NaviMainHover);
                return;
            }

            if (true == MoveRegionFocus(_regionDelta))
            {
                BeginVerticalRepeat(_regionDelta);
            }
            return;
        }

        int _candidateIdx = focusedSubRegionIndex + _delta;
        // 좌측으로 범위를 벗어날 경우(1번 소지역에서 좌측 입력) -> 대지역 필드로 포커스 복귀
        if (0 > _candidateIdx)
        {
            ReturnFocusToRegionList(_playSound: true);
            return;
        }

        if (_activeSubRegions.Count <= _candidateIdx)
        {
            return;
        }

        HUD_PopupNav_SubRegionBtn _candidateBtn = _activeSubRegions[_candidateIdx];
        if (null == _candidateBtn) return;
        // 요구사항 2: 잠긴 소지역으로 넘어가려고 하면 잠김 연출을 보여주고 실제로 키를 옮기지 않는다!
        if (false == _candidateBtn.IsUnlocked)
        {
            Sound.PlayUI(SoundID.NaviLocked);
            _candidateBtn.PlayLockedInteraction();
            return;
        }

        focusedSubRegionIndex = _candidateIdx;
        subRegionGroup.FocusSubRegionButton(focusedSubRegionIndex);
        Sound.PlayUI(SoundID.NaviSubHover);

        runtimeLastHoveredArea = ENavFocusArea.SubRegionList;
        runtimeLastHoveredMapType = currentSelectedMapType;
        runtimeLastHoveredForestType = _candidateBtn.GetForestType();
        runtimeLastVisitedForestType = runtimeLastHoveredForestType;
    }

    private void OnUIConfirmPressed()
    {
        if (false == gameObject.activeInHierarchy || true == isClosing) return;

        // 데모 안내 패널이 열려있는 경우: IsInputBlocked 검사 전에 팝업에 입력 위임
        if (null != demoNotice && true == demoNotice.IsDemoNoticeShowing)
        {
            demoNotice.HandleConfirmKey();
            return;
        }

        if (true == IsInputBlockedExceptTransition) return;
        // 소지역 등장 연출 중에는 대지역 칸의 A만 받는다(EnterSubRegionField에서 진입 예약으로 바뀐다).
        if (true == IsTransitioning && ENavFocusArea.RegionList != currentFocusArea) return;

        if (ENavFocusArea.RegionList == currentFocusArea)
        {
            if (null == regionGroup) return;
            IReadOnlyList<HUD_PopupNav_RegionBtn> _activeRegions = regionGroup.GetActiveRegionButtons();
            if (null == _activeRegions || focusedRegionIndex >= _activeRegions.Count) return;
            HUD_PopupNav_RegionBtn _btn = _activeRegions[focusedRegionIndex];
            if (null == _btn) return;
            if (false == _btn.IsUnlocked)
            {
                Sound.PlayUI(SoundID.NaviLocked);
                _btn.PlayLockedInteraction();
                return;
            }

            if (true == IsDemoRestrictedMapType(_btn.GetMapType()))
            {
                ShowDemoNoticeOverlay(_btn.GetMapType());
                return;
            }

            // 요구사항 1: 대지역에서 A버튼(선택)을 눌러야 소지역 필드로 키가 넘어감
            EnterSubRegionField(_btn.GetMapType());
        }
        else if (ENavFocusArea.SubRegionList == currentFocusArea)
        {
            if (null == subRegionGroup) return;
            IReadOnlyList<HUD_PopupNav_SubRegionBtn> _activeSubRegions = subRegionGroup.GetActiveSubRegionButtons();
            if (null == _activeSubRegions || focusedSubRegionIndex >= _activeSubRegions.Count) return;
            HUD_PopupNav_SubRegionBtn _btn = _activeSubRegions[focusedSubRegionIndex];
            if (null == _btn) return;
            if (false == _btn.IsUnlocked)
            {
                Sound.PlayUI(SoundID.NaviLocked);
                _btn.PlayLockedInteraction();
                return;
            }

            Sound.PlayUI(SoundID.MainClick);
            HandleSubRegionSelected(_btn.GetForestType());
        }
    }

    /// <summary>
    /// 취소(패드 B / ESC)가 이 창을 닫기 전에 불립니다(UIView_MenuPopup.TryHandleBack ← UIDepthController).
    /// 패드 커서가 소지역 칸에 있으면 대지역 칸으로 돌려보내고 true(= 창을 닫지 않음)를 반환합니다.
    ///
    /// 취소 입력은 UICancelEvent를 직접 구독하지 않고 뎁스 스택 한 경로로만 받습니다. 직접 구독하면
    /// B 한 번이 여기와 GameplayUICoordinator(→ TryCloseTopView) 양쪽에 동시에 가서, 커서를 돌려보내도
    /// 창이 같이 닫히거나 위에 뜬 다른 팝업만 닫으려던 B에 내비까지 닫힙니다. 창 닫기와 데모 안내 닫기는
    /// 뎁스 스택이 처리합니다(데모 안내는 스스로 스택에 올라가 내비 창보다 위에 있습니다).
    /// </summary>
    public bool TryHandleBack()
    {
        if (false == gameObject.activeInHierarchy || true == isClosing) return false;
        if (null == inputManager) return false;
        // 패드 B로 들어온 취소만 되돌린다. 같은 TryCloseTopView를 타는 ESC 액션(키보드 ESC · 패드 Start)은
        // 예전처럼 창을 닫는다. 장치 판정(IsGamepadMode)만 보면 안 되는 이유: 판정은 InputManager.Update에서
        // 갱신되고 ESC 콜백은 그보다 먼저 오므로, 패드 모드에서 키보드 ESC를 누르면 아직 패드 모드로 읽혀
        // 첫 ESC가 닫기 대신 되돌리기로 먹힌다.
        // "이번 프레임 눌림"이 아니라 "지금 누르고 있음"으로 본다. B 액션 콜백 시점에는 버튼 상태가 이미
        // 기록돼 있어 확실히 참이고, 키보드 ESC·Start와 B를 동시에 누르고 있는 경우만 구분하지 못한다.
        if (false == inputManager.IsGamepadUICancelHeld) return false;
        if (ENavFocusArea.SubRegionList != currentFocusArea) return false;
        // 해금 연출·데모 안내 등으로 입력이 막혀 있으면 기존처럼 닫기 쪽으로 넘긴다.
        if (true == IsInputBlockedExceptTransition) return false;

        // isNavigationAxisInUse는 건드리지 않는다. 풀면 스틱을 오른쪽으로 민 채 B를 누를 때 다음 프레임의
        // 오른쪽 입력이 새 입력으로 읽혀 대지역에서 곧바로 소지역으로 다시 들어간다.
        navigationRepeatDelta = 0;
        ReturnFocusToRegionList(_playSound: true);
        return true;
    }

    private void OnInputDeviceChanged(EInputDeviceType _device)
    {
        if (false == gameObject.activeInHierarchy || true == isClosing) return;
        if (true == IsInputBlocked) return;

        // 데모 안내 패널이 열려있는 동안에는 메인 맵의 포커스 계승 로직을 실행하지 않음
        if (null != demoNotice && true == demoNotice.IsDemoNoticeShowing) return;

        HUD_PopupNav_SubRegionBtn _hoveredSubBtn = (null != subRegionGroup) ? subRegionGroup.GetHoveredSubRegionButton() : null;
        HUD_PopupNav_RegionBtn _hoveredRegionBtn = (null != regionGroup) ? regionGroup.GetHoveredRegionButton() : null;
        if (EInputDeviceType.Gamepad == _device)
        {
            if (null != _hoveredSubBtn && true == _hoveredSubBtn.IsUnlocked)
            {
                // 마우스가 해금된 소지역 버튼 위에 있었던 경우: 소지역 필드 포커스 시작
                currentFocusArea = ENavFocusArea.SubRegionList;
                int _subIdx = subRegionGroup.GetSubRegionIndex(_hoveredSubBtn.GetForestType());
                focusedSubRegionIndex = (0 <= _subIdx) ? _subIdx : subRegionGroup.GetFirstUnlockedSubRegionIndex();
                subRegionGroup.FocusSubRegionButton(focusedSubRegionIndex);
                if (null != regionGroup) regionGroup.StopAllHoverEffects();
            }
            else if (null != _hoveredRegionBtn && true == _hoveredRegionBtn.IsUnlocked && false == IsDemoRestrictedMapType(_hoveredRegionBtn.GetMapType()))
            {
                // 마우스가 해금되고 데모 제한이 아닌 유효 대지역 버튼 위에 있었던 경우만 포커스 시작
                currentFocusArea = ENavFocusArea.RegionList;
                int _regIdx = regionGroup.GetActiveRegionIndex(_hoveredRegionBtn.GetMapType());
                focusedRegionIndex = (0 <= _regIdx) ? _regIdx : GetFirstUnlockedAndPlayableRegionIndex();
                regionGroup.FocusRegionButton(focusedRegionIndex);
                if (null != subRegionGroup) subRegionGroup.StopAllHoverEffects();

                runtimeLastHoveredArea = ENavFocusArea.RegionList;
                runtimeLastHoveredMapType = _hoveredRegionBtn.GetMapType();
                runtimeLastHoveredForestType = ForestType.None;

                if (currentSelectedMapType != _hoveredRegionBtn.GetMapType())
                {
                    HandleRegionSelected(_hoveredRegionBtn.GetMapType(), _force: true, _playClickAnim: false);
                }
            }
            else
            {
                // 마우스가 없거나, 잠긴 버튼/데모 제한 버튼 위에 있었던 경우: 안전한 초기 포커스로 보정
                if (null != regionGroup) regionGroup.StopAllHoverEffects();
                if (null != subRegionGroup) subRegionGroup.StopAllHoverEffects();
                SetupInitialGamepadFocus();
            }
        }
        else if (EInputDeviceType.KeyboardMouse == _device)
        {
            currentFocusArea = ENavFocusArea.None;
            if (null != _hoveredSubBtn)
            {
                // 마우스 위치에 소지역 버튼이 있으면 호버 유지 및 나머지 정리
                if (null != regionGroup) regionGroup.StopAllHoverEffects();
                if (null != subRegionGroup)
                {
                    int _subIdx = subRegionGroup.GetSubRegionIndex(_hoveredSubBtn.GetForestType());
                    subRegionGroup.FocusSubRegionButton(_subIdx);
                }
            }
            else if (null != _hoveredRegionBtn)
            {
                // 마우스 위치에 대지역 버튼이 있으면 호버 유지 및 나머지 정리
                if (null != subRegionGroup) subRegionGroup.StopAllHoverEffects();
                if (null != regionGroup)
                {
                    int _regIdx = regionGroup.GetActiveRegionIndex(_hoveredRegionBtn.GetMapType());
                    regionGroup.FocusRegionButton(_regIdx);
                }
            }
            else
            {
                // 조이스틱 호버 비주얼 잔재를 선행 정리한 뒤, 마우스 좌표 기준으로 호버 상태 재평가
                if (null != subRegionGroup) subRegionGroup.StopAllHoverEffects();
                if (null != regionGroup) regionGroup.StopAllHoverEffects();

                if (null != regionGroup) regionGroup.EvaluateAllHoverStates();
                if (null != subRegionGroup) subRegionGroup.EvaluateAllHoverStates();
                if (null != subRegionGroup && null == subRegionGroup.GetHoveredSubRegionButton() &&
                null != regionGroup && null == regionGroup.GetHoveredRegionButton() &&
                null != cursorBoxUI)
                {
                    cursorBoxUI.HideImmediately();
                }
            }
        }
    }

#endregion

    /// <summary>
    /// 데모 제한을 적용해야 하는지입니다.
    ///
    /// 인스펙터 값은 보지 않고 BuildInfo만 따릅니다. 데모/정식은 세이브 변형과 Steam 앱까지
    /// 갈리는 구분이라, 씬 값에 맡기면 체크를 깜빡한 채로 업로드될 수 있기 때문입니다.
    /// BAOBAB_FULL_RELEASE 디파인 하나가 전부 결정합니다.
    ///
    /// 예전에는 같은 목적의 인스펙터 토글(isDemoVersion)이 함께 있었지만, 위 이유로 읽지 않게 된 뒤
    /// 값만 남아 "켰는데 왜 안 먹지"를 유발했습니다. 제거했으니 다시 만들지 마십시오.
    /// 에디터에서 <b>제한을 푸는</b> 방향은 아래 debugForceUnlockAll로 됩니다. 반대로 정식 빌드에서
    /// 데모 제한 화면을 봐야 한다면 디파인을 빼고 재컴파일하는 것이 유일한 경로이며, 그래야
    /// 실제 데모와 같은 물건을 보게 됩니다. (개발 중 기본값이 데모라 평소에는 이미 제한이 걸려 있습니다)
    /// </summary>
    private bool IsDemoRestrictionEnabled
    {
        get
        {
#if UNITY_EDITOR || BAOBAB_TRAILER
            if (true == debugForceUnlockAll)
            {
                return false;
            }
#endif
            return BuildInfo.IsDemo;
        }
    }

    public bool IsGamepadMode => (null != inputManager && true == inputManager.IsGamepadMode);
    public HUD_PopupNav_RegionGroup RegionGroup => regionGroup;
    public HUD_PopupNav_SubRegionGroup SubRegionGroup => subRegionGroup;

    public void StopAllSubRegionHoverEffects()
    {
        if (null != subRegionGroup)
        {
            subRegionGroup.StopAllHoverEffects();
        }
    }

    public void StopAllRegionHoverEffects()
    {
        if (null != regionGroup)
        {
            regionGroup.StopAllHoverEffects();
        }
    }

    // 지정된 소지역 버튼을 제외한 나머지 소지역 호버 효과 강제 종료 (동일 그룹 내 상호 배타성 보장)
    public void StopAllSubRegionHoverEffectsExcept(HUD_PopupNav_SubRegionBtn _exceptBtn)
    {
        if (null != subRegionGroup)
        {
            subRegionGroup.StopAllHoverEffectsExcept(_exceptBtn);
        }
    }

    // 지정된 대지역 버튼을 제외한 나머지 대지역 호버 효과 강제 종료 (동일 그룹 내 상호 배타성 보장)
    public void StopAllRegionHoverEffectsExcept(HUD_PopupNav_RegionBtn _exceptBtn)
    {
        if (null != regionGroup)
        {
            regionGroup.StopAllHoverEffectsExcept(_exceptBtn);
        }
    }

    public bool IsDemoRestrictedMapType(MapType _mapType)
    {
        if (false == IsDemoRestrictionEnabled) return false;
        if (MapType.None == _mapType || MapType.Town == _mapType) return false;
        return maxPlayableMapTypeInDemo < _mapType;
    }

    public void ShowDemoNoticeOverlay(MapType _restrictedMapType = MapType.None)
    {
        if (null != demoNotice)
        {
            if (null != cursorBoxUI)
            {
                cursorBoxUI.HideImmediately();
            }

            demoNotice.ShowDemoNoticeOverlay(_restrictedMapType);
        }
    }

    public void HideDemoNoticeOverlay()
    {
        if (null != demoNotice)
        {
            demoNotice.HideDemoNoticeOverlay();
        }
    }

    public void HandleDemoNoticeClosing()
    {
        // 데모 패널이 닫히기 시작할 때 대지역 버튼들을 부드럽게 언호버 및 선택 지역 상태로 복귀
        MapType _targetMap = GetHighestPlayableUnlockedRegion(_excludePendingUnlocks: false);
        if (null != regionGroup)
        {
            regionGroup.SetSelectRegion(_targetMap, true);
        }
    }

    public void HandleDemoNoticeClosed()
    {
        demoNoticeClosedGraceTime = Time.unscaledTime + 0.15f;
        // 요구사항 1: 데모패널이 닫힐 때 닫히는 연출이 끝난 후 이전에 갈 수 있는 대지역 최상 버튼으로 포커스
        MapType _targetMap = GetHighestPlayableUnlockedRegion(_excludePendingUnlocks: false);

        currentSelectedMapType = _targetMap;

        if (null != regionGroup)
        {
            regionGroup.SetSelectRegion(_targetMap, false);
            regionGroup.EvaluateAllHoverStates();
            int _regIdx = regionGroup.GetActiveRegionIndex(_targetMap);
            focusedRegionIndex = (0 <= _regIdx) ? _regIdx : 0;
        }

        if (null != subRegionGroup)
        {
            subRegionGroup.StopAllHoverEffects();
        }

        if (null != inputManager && true == inputManager.IsGamepadMode && null != regionGroup)
        {
            currentFocusArea = ENavFocusArea.RegionList;
            regionGroup.FocusRegionButton(focusedRegionIndex);
        }

        runtimeLastHoveredArea = ENavFocusArea.RegionList;
        runtimeLastHoveredMapType = _targetMap;
        runtimeLastHoveredForestType = ForestType.None;
        runtimeLastSelectedMapType = _targetMap;
    }

    /// <summary>
    /// 해금 연출이 걸어둔 상호작용 키 잠금 중 <b>짝을 잃은 것</b>을 반납합니다.
    /// 파괴(OnDestroy)와 재오픈(ResetOpenState) 두 곳에서 부릅니다.
    ///
    /// StartUnlockProduction()이 올린 +1은 EndUnlockProduction()이 내려야 짝이 맞는데,
    /// 이 컴포넌트가 연출 도중 파괴되면 그 호출이 영영 오지 않습니다. InputReader는
    /// InputManager(BootStrap)가 들고 있어 씬보다 오래 살기 때문에, 그 +1은 메인 메뉴를 거쳐
    /// 다음 세션까지 따라가 상호작용 키를 통째로 죽입니다.
    /// (같은 실패를 막는 코드가 InDungeonSystem/TownSystem의 귀환 코루틴에도 들어 있습니다)
    ///
    /// EndUnlockProduction()을 그대로 부르지 않는 이유가 둘 있습니다.
    ///  1. 그쪽은 OnUnlockProductionEnded 이벤트로 잠금을 되돌리는데, 그 구독자(UIView_MenuPopup)는
    ///     자기 OnDestroy에서 구독을 끊습니다. 두 컴포넌트의 OnDestroy 순서는 보장되지 않으므로
    ///     이벤트에 기대면 반납이 조용히 유실될 수 있습니다.
    ///  2. 그쪽은 호버/패드 포커스 재평가까지 하는데, 파괴 중에는 그 대상들이 이미 없을 수 있습니다.
    ///
    /// 그래서 여기서는 잠금만 직접 갚습니다. 현재 OnUnlockProductionEnded의 구독자는
    /// GameplayUICoordinator 하나이고 그 핸들러가 하는 일도 PauseInteractKey(false) 하나뿐이라
    /// 결과가 같습니다. 구독자가 늘어나면 이 메서드도 함께 손봐야 합니다.
    ///
    /// 평상시에는 아무 일도 하지 않습니다(연출 중 닫기가 UIView_MenuPopup.Hide()의 조기 return과
    /// IsInputBlocked 가드로 막혀 있어, 실제로 플래그가 선 채 이 지점에 오는 경로는 현재 없습니다).
    /// </summary>
    private void ReleaseStrandedUnlockProductionLock()
    {
        if (false == isUnlockingProductionActive)
        {
            return;
        }

        isUnlockingProductionActive = false;

        if (null != inputManager)
        {
            inputManager.PauseInteractKey(false);
        }
    }

    private void OnDestroy()
    {
        // inputManager를 null로 비우는 아래 정리보다 반드시 먼저 부른다.
        ReleaseStrandedUnlockProductionLock();

        if (null != appearTween && appearTween.IsActive()) { appearTween.Kill(); appearTween = null; }
        if (null != disappearTween && disappearTween.IsActive()) { disappearTween.Kill(); disappearTween = null; }
        if (null != delayedCallTween && delayedCallTween.IsActive()) { delayedCallTween.Kill(); delayedCallTween = null; }
        if (null != regionNameTween && regionNameTween.IsActive()) { regionNameTween.Kill(); regionNameTween = null; }
        if (null != dungeonConfirmDelayTween && dungeonConfirmDelayTween.IsActive()) { dungeonConfirmDelayTween.Kill(); dungeonConfirmDelayTween = null; }
        if (null != demoNotice) { demoNotice.KillTweens(); }
        if (null != inputManager && null != inputManager.inputReader)
        {
            if (null != cachedOnMoveEvent) inputManager.inputReader.MoveEvent -= cachedOnMoveEvent;
            if (null != cachedOnInputDeviceChanged) inputManager.inputReader.InputDeviceChangedEvent -= cachedOnInputDeviceChanged;
        }

        cachedOnMoveEvent = null;
        cachedOnInputDeviceChanged = null;
        inputManager = null;
    }
}
