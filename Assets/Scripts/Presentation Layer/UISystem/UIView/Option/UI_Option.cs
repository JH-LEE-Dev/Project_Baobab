using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using DG.Tweening;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>
/// 옵션 UI 시스템 전체를 총괄하는 최상위 컨트롤러입니다.
/// 메인 메뉴나 ESC 메뉴에서 호출되어 옵션 창을 띄우고 닫는 역할을 합니다.
/// 설정값의 소유·적용·저장은 SettingsManager가 담당하며, 이 클래스는 표시와 입력 전달만 합니다.
/// </summary>
public class UI_Option : MonoBehaviour, IUIDepthCloseable
{
    public event Action<EOptionLanguage> OnLanguageOptionChangedEvent;

    // 외부 컴포넌트 참조
    [Header("Core System")]
    [SerializeField] private UI_OptionTabGroup tabGroup;
    [SerializeField] private GameObject optionPanelRoot;
    [SerializeField] private UI_OptionButton applyButton;
    [SerializeField] private UI_OptionButton closeButton;
    [SerializeField] private UI_WarningPopup warningPopup;
    [SerializeField, Tooltip("게임플레이·그래픽 탭 목록 오른쪽의 미리보기 창")] private UI_OptionPreview optionPreview;

    [Header("Tab Localization Keys")]
    [SerializeField, Tooltip("탭 이름으로 쓸 LocKeys.OptionUI 변수명 (예: tabGameplay)")]
    private string[] tabLocalizeKeys = { "tabGameplay", "tabSound", "tabGraphic", "tabControl" };

    [Header("Gameplay Options")]
    [SerializeField] private UI_OptionSelector languageSelector;
    [SerializeField] private UI_OptionSelector resolutionSelector;
    [SerializeField] private UI_OptionSelector windowModeSelector;
    [SerializeField] private UI_OptionSelector pauseOnUnfocusSelector;

    [Tooltip("창 모드에서 마우스 커서를 게임 창 안에 가두는 항목입니다. 전체 화면이면 조작할 수 없게 흐려집니다.")]
    [SerializeField] private UI_OptionSelector confineCursorSelector;
    [SerializeField] private UI_OptionSelector gamepadIconPreferenceSelector;

    [Tooltip("데이터 수집(크래시 리포트·플레이 통계) 동의 항목입니다. 게임플레이 탭 맨 아래 " +
        "OPT_DataConsent 행을 연결하세요. 비워두면 유저가 최초 팝업에서 한 번 답한 뒤로는 " +
        "동의를 철회할 방법이 사라집니다.")]
    [SerializeField] private UI_OptionSelector dataConsentSelector;

    [Tooltip("캐릭터 강조 표시(끄기/윤곽선/실루엣) 항목입니다. 이펙트가 많은 화면에서 캐릭터를 찾기 쉽게 합니다.")]
    [SerializeField] private UI_OptionSelector characterHighlightSelector;

    [Tooltip("캐릭터 강조 표시(윤곽선·실루엣)의 색 항목입니다.")]
    [SerializeField] private UI_OptionSelector characterHighlightColorSelector;

    [SerializeField] private UI_OptionSlider cameraShakeSlider;
    [SerializeField] private UI_OptionSlider crosshairBrightnessSlider;
    [SerializeField] private UI_OptionSlider hapticStrengthSlider;
    [SerializeField] private UI_OptionSlider virtualCursorSensitivitySlider;
    [SerializeField] private UI_OptionSlider chromaticAberrationSlider;
    [SerializeField] private UI_OptionSlider brightnessSlider;
    [SerializeField] private UI_OptionSlider saturationSlider;

    [Tooltip("블룸(빛 번짐) 세기 항목입니다. 화면 전체 블룸 세기에 배율로 곱해져 모든 이펙트의 빛 번짐이 함께 조절됩니다(0%는 원래 세기의 50%).")]
    [SerializeField] private UI_OptionSlider bloomSlider;

    [Header("Sound Options")]
    [SerializeField] private UI_OptionSlider masterVolumeSlider;
    [SerializeField] private UI_OptionSlider bgmVolumeSlider;
    [SerializeField] private UI_OptionSlider sfxVolumeSlider;

    [SerializeField, Tooltip("효과음 슬라이더를 조작할 때 들려줄 미리듣기 사운드. UI 그룹으로 우회 " +
        "재생되어(PlayUI bypassDucking) 일시정지 음소거 중에도 예외적으로 들린다. UiVolume이 효과음 " +
        "슬라이더 값과 동기화되어 있어(AudioManager.ApplyVolumeSettings) 조절한 볼륨은 그대로 반영된다.")]
    private SoundID sfxVolumePreviewSound = SoundID.OptionSFXBarTick;

    // 슬라이더는 소수점 단위로 값이 들어오지만, 미리듣기는 화면에 표시되는 정수(%) 눈금이
    // 바뀔 때만 울려야 "매 틱마다 재생"이라는 의도와 맞는다. 그 위에 0.03초 쿨타임을 안전장치로
    // 둬서, 아주 짧은 시간에 여러 눈금을 오가더라도 소리가 겹쳐 울리지 않게 한다.
    private const float SfxPreviewInterval = 0.03f;
    private float lastSfxPreviewTime = float.NegativeInfinity;
    private int lastSfxPreviewTick = int.MinValue;

    private const float HapticPreviewInterval = 0.05f;
    private float lastHapticPreviewTime = float.NegativeInfinity;
    private int lastHapticPreviewTick = int.MinValue;

    [Header("Control Options")]
    [SerializeField] private Transform keyBindRowContainer;           // 키보드/마우스 행 부모 Transform (KeyMo_Contents)
    [SerializeField] private Transform gamepadKeyBindRowContainer;    // 게임패드 행 부모 Transform (Pad_Contents)
    [SerializeField] private UI_OptionKeyBindRow keyBindRowPrefab;    // 키보드/마우스 행 프리팹
    [SerializeField] private UI_OptionGamepadKeyBindRow gamepadKeyBindRowPrefab; // 게임패드 행 프리팹
    [SerializeField] private UI_OptionButton resetAllBindingsButton;  // "전체 초기화" 버튼
    [SerializeField] private GameObject rebindOverlay;                // "키를 입력하세요" 오버레이
    [SerializeField] private TextMeshProUGUI rebindOverlayText;       // 오버레이 안내 텍스트
    [SerializeField] private KeyIconDatabase keyIconDatabase;         // 키 아이콘 매핑 DB

    [Header("Rebind Overlay Animation Settings")]
    [SerializeField] private CanvasGroup rebindOverlayCanvasGroup;
    [SerializeField] private RectTransform rebindWindowRoot;
    [SerializeField] private CanvasGroup rebindDimCanvasGroup;
    [SerializeField] private float rebindAnimationDuration = 0.25f;
    [SerializeField] private float rebindSlideOffset = 50f;
    [SerializeField] private Ease rebindOpenEase = Ease.OutCubic;
    [SerializeField] private Ease rebindCloseEase = Ease.InCubic;
    [SerializeField, Range(0f, 1f)] private float rebindDimTargetAlpha = 0.8f;
    [SerializeField] private float rebindDimAnimationDuration = 0.25f;

    private Sequence rebindSequence;
    private Vector2 originalRebindRootAnchoredPosition;
    private bool isRebindRootPosInitialized = false;
    private TweenCallback cachedOnRebindCloseComplete;

    private void EnsureRebindComponents()
    {
        if (null == rebindOverlay)
        {
            Transform _overlay = transform.Find("RebindOverlay") 
                ?? transform.Find("UI_RebindOverlay") 
                ?? transform.parent?.Find("UI_RebindOverlay")
                ?? transform.parent?.Find("RebindOverlay");
            if (null != _overlay)
            {
                rebindOverlay = _overlay.gameObject;
            }
        }

        if (null != rebindOverlay)
        {
            if (null == rebindOverlayCanvasGroup)
            {
                rebindOverlayCanvasGroup = rebindOverlay.GetComponent<CanvasGroup>();
                if (null == rebindOverlayCanvasGroup)
                {
                    rebindOverlayCanvasGroup = rebindOverlay.AddComponent<CanvasGroup>();
                }
            }

            if (null == rebindWindowRoot)
            {
                Transform _window = rebindOverlay.transform.Find("Border") 
                    ?? rebindOverlay.transform.Find("PopupWindowRoot");
                if (null != _window)
                {
                    rebindWindowRoot = _window as RectTransform;
                }
            }

            if (null != rebindWindowRoot && null == rebindWindowRoot.GetComponent<CanvasGroup>())
            {
                rebindWindowRoot.gameObject.AddComponent<CanvasGroup>();
            }

            if (null == rebindDimCanvasGroup)
            {
                Transform _dim = rebindOverlay.transform.Find("DimBG");
                if (null != _dim)
                {
                    rebindDimCanvasGroup = _dim.GetComponent<CanvasGroup>();
                    if (null == rebindDimCanvasGroup)
                    {
                        rebindDimCanvasGroup = _dim.gameObject.AddComponent<CanvasGroup>();
                    }
                }
            }

            if (null == rebindOverlayText)
            {
                rebindOverlayText = rebindOverlay.GetComponentInChildren<TextMeshProUGUI>(true);
            }
        }

        if (null != rebindWindowRoot && false == isRebindRootPosInitialized)
        {
            originalRebindRootAnchoredPosition = rebindWindowRoot.anchoredPosition;
            isRebindRootPosInitialized = true;
        }
    }

    private void Awake()
    {
        EnsureRebindComponents();
        cachedOnRebindCloseComplete = HandleRebindCloseComplete;
    }

    private Action onCloseAction;
    private Action hideAction;

    // 델리게이트 캐싱 (클로저 할당 원천 차단)
    private Action onLanguageLeft;
    private Action onLanguageRight;
    private Action onResolutionLeft;
    private Action onResolutionRight;
    private Action onWindowModeLeft;
    private Action onWindowModeRight;
    private Action onPauseLeft;
    private Action onPauseRight;
    private Action onConfineCursorLeft;
    private Action onConfineCursorRight;
    private Action onGamepadIconPreferenceLeft;
    private Action onGamepadIconPreferenceRight;
    private Action onDataConsentLeft;
    private Action onDataConsentRight;
    private Action onCharacterHighlightLeft;
    private Action onCharacterHighlightRight;
    private Action onCharacterHighlightColorLeft;
    private Action onCharacterHighlightColorRight;
    private EDataConsent pendingDataConsent = EDataConsent.NotAsked;
    private EDataConsent savedDataConsent = EDataConsent.NotAsked;

    private Action<float> onCameraShakeChanged;
    private Action<float> onCrosshairBrightnessChanged;
    private Action<float> onHapticStrengthChanged;
    private Action<float> onVirtualCursorSensitivityChanged;
    private Action<float> onChromaticAberrationChanged;
    private Action<float> onBrightnessChanged;
    private Action<float> onSaturationChanged;
    private Action<float> onBloomChanged;
    private Action<float> onMasterVolumeChanged;
    private Action<float> onBgmVolumeChanged;
    private Action<float> onSfxVolumeChanged;

    private Action<bool> cachedOnGamepadConnectionChanged;
    private Action<EOptionLanguage> onSettingsLanguageChanged;
    private Action<EWindowMode> onSettingsWindowModeChanged;
    private Action<EWindowMode> onSettingsWindowModeSyncedFromScreen;

    private bool isInitialized = false;
    private bool isUnsavedWarningOpen = false;
    private LocalizationManager locManager;
    private SettingsManager settings;
    private InputManager inputManager;
    private UIDepthController depthController;
    private int lastHideFrame = -1;

    //내부 의존성 (움직임)
    private UI_OptionMotion motion;
    private Action cachedCompleteClose;

    //내부 의존성 (미리보기 창)
    private Action<UI_OptionRowVisual, bool> cachedOnRowHighlightChanged;
    private UI_OptionRowVisual previewFocusRow;     // 지금 강조되어 미리보기 효과를 켠 줄

    //상태 변수 (닫기)
    private bool isClosing = false;                 // 닫기 연출 중. 입력을 받지 않는다
    private bool isLanguageRevertPending = false;   // 글자가 바뀌는 것이 보이지 않게 창을 끈 뒤에 되돌린다
    private bool isDeactivatePending = false;       // 닫는 도중 부모가 꺼져 창 끄기를 미룬 상태
    private bool isAppQuitting = false;
    private Action cachedOnAppQuitting;
    private int tabShiftDirection = 0;

    public bool IsActive => gameObject.activeSelf;
    private System.Collections.Generic.List<UI_OptionKeyBindRow> keyBindRows 
        = new System.Collections.Generic.List<UI_OptionKeyBindRow>();
    private System.Collections.Generic.List<UI_OptionGamepadKeyBindRow> gamepadKeyBindRows 
        = new System.Collections.Generic.List<UI_OptionGamepadKeyBindRow>();
    private Action<ERebindableAction> cachedOnGamepadRowRebindRequested;
    private string[] cachedTabTexts;

    // 이동 연결을 잡을 때 쓰는 행 목록. 비워서 다시 쓴다.
    private readonly List<OptionRowNav> validRowsBuffer = new List<OptionRowNav>(16);

    private readonly struct ApplyTargetSettingsSnapshot
    {
        public readonly EWindowMode windowMode;
        public readonly EResolution resolution;
        public readonly EOnOff pauseOnUnfocus;
        public readonly EOnOff confineCursorInWindow;
        public readonly float cameraShake;
        public readonly float crosshairBrightness;
        public readonly float hapticStrength;
        public readonly float virtualCursorSensitivity;
        public readonly EGamepadIconPreference gamepadIconPreference;
        public readonly EDataConsent dataConsent;
        public readonly ECharacterHighlight characterHighlight;
        public readonly ECharacterHighlightColor characterHighlightColor;
        public readonly float chromaticAberration;
        public readonly float brightness;
        public readonly float saturation;
        public readonly float bloom;
        public readonly float masterVolume;
        public readonly float bgmVolume;
        public readonly float sfxVolume;
        public readonly EOptionLanguage language;

        public ApplyTargetSettingsSnapshot(in SettingsData _data)
        {
            windowMode = _data.windowMode;
            resolution = _data.resolution;
            pauseOnUnfocus = _data.pauseOnUnfocus;
            confineCursorInWindow = _data.confineCursorInWindow;
            cameraShake = _data.cameraShake;
            crosshairBrightness = _data.crosshairBrightness;
            hapticStrength = _data.hapticStrength;
            virtualCursorSensitivity = _data.virtualCursorSensitivity;
            gamepadIconPreference = _data.gamepadIconPreference;
            dataConsent = _data.dataConsent;
            characterHighlight = _data.characterHighlight;
            characterHighlightColor = _data.characterHighlightColor;
            chromaticAberration = _data.chromaticAberration;
            brightness = _data.brightness;
            saturation = _data.saturation;
            bloom = _data.bloom;
            masterVolume = _data.masterVolume;
            bgmVolume = _data.bgmVolume;
            sfxVolume = _data.sfxVolume;
            language = _data.language;
        }

        private ApplyTargetSettingsSnapshot(in ApplyTargetSettingsSnapshot _source, EWindowMode _windowMode)
        {
            windowMode = _windowMode;
            resolution = _source.resolution;
            pauseOnUnfocus = _source.pauseOnUnfocus;
            confineCursorInWindow = _source.confineCursorInWindow;
            cameraShake = _source.cameraShake;
            crosshairBrightness = _source.crosshairBrightness;
            hapticStrength = _source.hapticStrength;
            virtualCursorSensitivity = _source.virtualCursorSensitivity;
            gamepadIconPreference = _source.gamepadIconPreference;
            dataConsent = _source.dataConsent;
            characterHighlight = _source.characterHighlight;
            characterHighlightColor = _source.characterHighlightColor;
            chromaticAberration = _source.chromaticAberration;
            brightness = _source.brightness;
            saturation = _source.saturation;
            bloom = _source.bloom;
            masterVolume = _source.masterVolume;
            bgmVolume = _source.bgmVolume;
            sfxVolume = _source.sfxVolume;
            language = _source.language;
        }

        public ApplyTargetSettingsSnapshot WithWindowMode(EWindowMode _windowMode)
        {
            return new ApplyTargetSettingsSnapshot(this, _windowMode);
        }

        public bool Equals(in SettingsData _current)
        {
            bool _windowModeMatches = (windowMode == _current.windowMode);
            bool _resolutionMatches = (EWindowMode.Fullscreen == windowMode && EWindowMode.Fullscreen == _current.windowMode)
                || (resolution == _current.resolution);

            return true == _windowModeMatches
                && true == _resolutionMatches
                && pauseOnUnfocus == _current.pauseOnUnfocus
                && confineCursorInWindow == _current.confineCursorInWindow
                && true == IsSameSliderValue(cameraShake, _current.cameraShake)
                && true == IsSameSliderValue(crosshairBrightness, _current.crosshairBrightness)
                && true == IsSameSliderValue(hapticStrength, _current.hapticStrength)
                && true == IsSameSliderValue(virtualCursorSensitivity, _current.virtualCursorSensitivity)
                && true == IsSameSliderValue(chromaticAberration, _current.chromaticAberration)
                && true == IsSameSliderValue(brightness, _current.brightness)
                && true == IsSameSliderValue(saturation, _current.saturation)
                && true == IsSameSliderValue(bloom, _current.bloom)
                && true == IsSameSliderValue(masterVolume, _current.masterVolume)
                && true == IsSameSliderValue(bgmVolume, _current.bgmVolume)
                && true == IsSameSliderValue(sfxVolume, _current.sfxVolume)
                && language == _current.language
                && gamepadIconPreference == _current.gamepadIconPreference
                && dataConsent == _current.dataConsent
                && characterHighlight == _current.characterHighlight
                && characterHighlightColor == _current.characterHighlightColor;
        }

        // 슬라이더는 화면에 보이는 정수(%)가 같으면 같은 값으로 본다.
        private static bool IsSameSliderValue(float _saved, float _current)
        {
            return Mathf.RoundToInt(_saved) == Mathf.RoundToInt(_current);
        }
    }

    private ApplyTargetSettingsSnapshot savedSnapshot;

    // 캐싱 델리게이트
    private Action cachedOnApplyClicked;
    private Action cachedConfirmDiscardAndClose;
    private Action cachedCancelDiscardAndClose;
    private Action<ERebindableAction> cachedOnRowRebindRequested;
    private Action cachedOnResetAllClicked;
    private Action cachedRefreshKeyBindRows;
    private Action<int> cachedOnTabShift;
    private Action cachedOnUICancel;
    private Action<EInputDeviceType> cachedOnInputDeviceChanged;
    private Action<EGamepadIconSet> cachedOnGamepadIconSetChanged;

    private Coroutine rebindCoroutine;
    private ICursorBoxUI cursorBoxUI;

    //상태 변수 (입력 대기 창 닫기)
    private const int RebindReleaseGraceFrames = 2;
    private bool isRebindClosing = false;             // 닫기 시작 뒤 창을 끄기 전
    private bool isRebindCloseAnimationDone = false;
    private ButtonControl rebindReleaseControl;       // 지정에 써서 떼기를 기다리는 컨트롤
    private int rebindReleasedFrame = -1;
    private bool isRebindNavigationBlocked = false;
    private EventSystem navigationBlockedEventSystem;
    private bool previousSendNavigationEvents;

    private bool isAudioPreviewOn = false;            // 이 창이 미리듣기를 켰는지

    // 키 스왑 관련 내부 의존성
    private delegate bool TryGetBindingTargetDelegate(
        ERebindableAction _action,
        EInputDeviceType _device,
        out InputAction _inputAction,
        out int _bindingIndex);

    private TryGetBindingTargetDelegate tryGetBindingTargetDelegate;
    private MethodInfo tryGetBindingTargetMethod;
    private readonly object[] tryGetBindingTargetArgs = new object[4];
    private FieldInfo keyBindingsChangedEventField;

    private ERebindableAction lastRebindingAction;
    private EInputDeviceType lastRebindingDevice;
    private string lastRebindingOldPath;

    // 키 바꾸기의 저장·되돌리기. 창을 열 때와 적용에 성공했을 때의 키를 (동작 × 장치) 칸에 적어 둔다.
    private const int KeyBindingDeviceCount = 2;   // 0: 키보드/마우스, 1: 게임패드
    private string[] savedEffectivePaths;          // 바뀜 판정용 실제 키
    private string[] savedOverridePaths;           // 되돌리기용 변경 값 (없으면 null)
    private bool isKeyBindingDirty = false;
    private bool isKeyRecordActive = false;        // 적어 둔 키가 유효한지. 꺼져 있으면 키는 바꾸는 즉시 저장한다.
    private bool[] changedKeySlots;                // 초록 표시용. 적어 둔 키와 다른 칸

    // 퍼블릭 초기화 및 제어 메서드
    public void Initialize(UIViewContext _ctx)
    {
        if (true == isInitialized) return;

        if (null != _ctx)
        {
            locManager = _ctx.localizationManager;
            inputManager = _ctx.inputManager;
            depthController = _ctx.depthController;
            cursorBoxUI = _ctx.cursorBoxUI;
        }

        settings = SettingsManager.Instance;
        settings.Bind(locManager);

        CacheDelegates();
        CacheControlDelegates();
        EnsureInputReaderReflection();

        settings.OnLanguageChangedEvent -= onSettingsLanguageChanged;
        settings.OnLanguageChangedEvent += onSettingsLanguageChanged;
        settings.OnWindowModeChangedEvent -= onSettingsWindowModeChanged;
        settings.OnWindowModeChangedEvent += onSettingsWindowModeChanged;
        settings.OnWindowModeSyncedFromScreenEvent -= onSettingsWindowModeSyncedFromScreen;
        settings.OnWindowModeSyncedFromScreenEvent += onSettingsWindowModeSyncedFromScreen;

        if (null == hideAction) hideAction = Hide;

        if (null != tabGroup)
        {
            tabGroup.Initialize(BuildTabTexts());
            tabGroup.SetCursorBoxUI(cursorBoxUI, inputManager);
            tabGroup.OnTabChanged -= OnTabGroupChanged;
            tabGroup.OnTabChanged += OnTabGroupChanged;
        }

        if (null != applyButton)
        {
            applyButton.Initialize(cachedOnApplyClicked, SoundID.MainButtonHover, SoundID.MainClick);
            applyButton.SetCursorBoxUI(cursorBoxUI, inputManager);
        }

        if (null != closeButton)
        {
            closeButton.Initialize(hideAction, SoundID.MainButtonHover, SoundID.None);
            closeButton.SetCursorBoxUI(cursorBoxUI, inputManager);
        }

        if (null != warningPopup)
        {
            warningPopup.Initialize(_ctx);
        }

        InitializeSelectors();
        InitializeSliders();
        InitializeControlTab();

        RefreshResolutionSelector();
        RefreshShortcutIcons();
        InitializePreview();
        InitializeMotion();

        if (null == cachedOnAppQuitting) cachedOnAppQuitting = OnAppQuitting;
        Application.quitting += cachedOnAppQuitting;

        isInitialized = true;
    }

    public void Show(Action _onCloseCallback = null)
    {
        gameObject.SetActive(true);

        if (false == isInitialized)
        {
            Debug.LogError("UI_Option is not initialized properly (Missing Context).");
            return;
        }

        // 닫는 도중 다시 열면 남은 닫기 처리를 취소하고, 미뤄 둔 언어 되돌리기만 마저 한다.
        bool _wasClosing = isClosing;
        if (true == _wasClosing)
        {
            isClosing = false;
            motion.EndSession();
            FinishRevert();
        }
        isDeactivatePending = false;

        // 닫기가 끝나지 않았는데 새 콜백 없이 다시 열면 이전 콜백을 다음 닫기에서 부른다.
        if (false == _wasClosing || null != _onCloseCallback) onCloseAction = _onCloseCallback;
        lastHideFrame = -1;

        if (null != settings)
        {
            savedDataConsent = settings.Current.dataConsent;
            pendingDataConsent = savedDataConsent;
            savedSnapshot = new ApplyTargetSettingsSnapshot(settings.Current);

            // 창이 열린 채 게임이 꺼지면 적용하지 않은 값을 되돌린 뒤 저장되게 한다(닫을 때 비운다).
            if (null == cachedRevertApplyTargetsForQuit) cachedRevertApplyTargetsForQuit = RevertApplyTargetsForQuit;
            settings.BeforeQuitSaveRevert = cachedRevertApplyTargetsForQuit;
        }

        CaptureKeyBindings();
        RefreshResetAllButtonVisibility();
        RefreshAllUIFromSettings();

        depthController?.RegisterView(this);

        // 옵션 창은 ESC 메뉴(일시정지)에서 열리는데, 그 상태에서는 덕킹(로우패스)으로 소리가 먹먹하다.
        // BGM 슬라이더를 원래 음색 기준으로 판단할 수 있도록 창이 열려 있는 동안만 덕킹을 푼다.
        // 일시정지 음소거(SFX/Ambience) 자체는 ESC와 동일하게 유지되며, 효과음 미리듣기만
        // PlaySfxVolumePreview에서 UI 그룹으로 우회 재생해 예외적으로 들리게 한다.
        SetAudioPreview(true);

        if (null != optionPanelRoot)
        {
            optionPanelRoot.SetActive(true);
        }

        RefreshGamepadOptionsVisibility();
        RefreshControlTabVisibility();

        if (null != inputManager)
        {
            inputManager.inputReader.KeyBindingsChangedEvent -= cachedRefreshKeyBindRows;
            inputManager.inputReader.KeyBindingsChangedEvent += cachedRefreshKeyBindRows;
            inputManager.inputReader.GamepadConnectionChangedEvent -= cachedOnGamepadConnectionChanged;
            inputManager.inputReader.GamepadConnectionChangedEvent += cachedOnGamepadConnectionChanged;
            inputManager.inputReader.UITabShiftEvent -= cachedOnTabShift;
            inputManager.inputReader.UITabShiftEvent += cachedOnTabShift;
            inputManager.inputReader.UICancelEvent -= cachedOnUICancel;
            inputManager.inputReader.UICancelEvent += cachedOnUICancel;
            inputManager.inputReader.InputDeviceChangedEvent -= cachedOnInputDeviceChanged;
            inputManager.inputReader.InputDeviceChangedEvent += cachedOnInputDeviceChanged;
            inputManager.inputReader.GamepadIconSetChangedEvent -= cachedOnGamepadIconSetChanged;
            inputManager.inputReader.GamepadIconSetChangedEvent += cachedOnGamepadIconSetChanged;
            RefreshKeyBindRows();
        }

        FitToVisibleWidth(OptionFrameWidth > appliedFrameWidth);
        SetupOptionNavigation();

        if (null != inputManager && true == inputManager.IsGamepadMode)
        {
            SelectDefaultFocusElement();
        }

        UpdateApplyButtonState();
        RefreshCurrentTabScrollbar();
        OpenPreview();

        motion.BeginOpen(tabGroup.CurrentTabIndex);
    }

    private void SetAudioPreview(bool _isOn)
    {
        if (_isOn == isAudioPreviewOn) return;

        isAudioPreviewOn = _isOn;
        Sound.SetAudioPreviewMode(_isOn);
    }

    private void OnAppQuitting()
    {
        isAppQuitting = true;
    }

    private void InitializeMotion()
    {
        if (false == TryGetComponent(out motion)) motion = gameObject.AddComponent<UI_OptionMotion>();
        if (null == cachedCompleteClose) cachedCompleteClose = CompleteClose;

        motion.Initialize(transform, tabGroup, closeButton, applyButton, resetAllBindingsButton, optionPreview, cachedCompleteClose);
        motion.ListenButtons();
    }

    private void InitializePreview()
    {
        if (null == optionPreview || null == optionPanelRoot) return;

        optionPreview.Initialize(settings);

        if (null == cachedOnRowHighlightChanged) cachedOnRowHighlightChanged = OnRowHighlightChanged;
        UI_OptionRowVisual[] _rows = optionPanelRoot.GetComponentsInChildren<UI_OptionRowVisual>(true);
        for (int i = 0; _rows.Length > i; i++) _rows[i].SetHighlightListener(cachedOnRowHighlightChanged);
    }

    // 창은 게임플레이·그래픽 탭에만 있고, 틀이 줄어드는 좁은 화면에서는 두지 않는다.
    private bool HasPreview(int _tabIndex)
    {
        return null != optionPreview
            && (PreviewGameplayTab == _tabIndex || PreviewGraphicTab == _tabIndex)
            && OptionFrameWidth <= appliedFrameWidth;
    }

    private void OpenPreview()
    {
        if (null == optionPreview) return;

        previewFocusRow = null;
        optionPreview.Open(OptionFrameWidth <= appliedFrameWidth);
        optionPreview.SetVisible(HasPreview(tabGroup.CurrentTabIndex));
    }

    private void RefreshPreviewVisibility()
    {
        if (null == optionPreview || null == tabGroup || true == isClosing) return;

        bool _wasShown = optionPreview.IsShown;
        optionPreview.SetVisible(HasPreview(tabGroup.CurrentTabIndex));
        if (false == _wasShown && true == optionPreview.IsShown && null != motion) motion.PlayPreviewAppear();
    }

    // 고른 줄에 맞는 장면을 띄운다. 강조가 풀리면 장면은 두고 색수차·흔들림만 끈다.
    private void OnRowHighlightChanged(UI_OptionRowVisual _row, bool _isHighlighted)
    {
        if (true == isClosing) return;

        if (false == _isHighlighted)
        {
            if (previewFocusRow != _row) return;

            previewFocusRow = null;
            optionPreview.SetEffects(false, false);
            return;
        }

        if (IsRebindOverlayOpen() || (null != warningPopup && true == warningPopup.IsActive)) return;

        previewFocusRow = _row;
        Transform _target = _row.transform;
        EOptionPreviewScene _scene = EOptionPreviewScene.Fire;
        if (IsRow(crosshairBrightnessSlider, _target)) _scene = EOptionPreviewScene.Crosshair;
        else if (IsRow(characterHighlightSelector, _target) || IsRow(characterHighlightColorSelector, _target)) _scene = EOptionPreviewScene.Highlight;

        optionPreview.SetScene(_scene);
        optionPreview.SetEffects(IsRow(chromaticAberrationSlider, _target), IsRow(cameraShakeSlider, _target));
    }

    private static bool IsRow(Selectable _row, Transform _target)
    {
        return null != _row && _row.transform == _target;
    }

    // 옵션 창 틀 값(640×360 기준). 보이는 가로가 모자라면 틀 폭을 줄인다.
    private const float OptionFrameWidth = 516f;
    private const float OptionPreviewListWidth = 404f;  // 미리보기 창이 있는 탭의 목록 폭 (간격 8 + 창 104를 뺀 값)
    private const int PreviewGameplayTab = 0;
    private const int PreviewGraphicTab = 1;
    private const float OptionNarrowEdgeMargin = 4f;
    private const float OptionNarrowMaxCut = 124f;
    private const float OptionOneColumnBelow = 480f;    // 틀이 이보다 좁으면 컨트롤 탭을 한 줄씩 놓는다
    private const float OptionScrollReserve = 12f;      // 간격 4 + 스크롤바 8
    private const float OptionTabGap = 4f;
    private const float OptionColumnGap = 8f;
    private const int OptionRowsPerColumn = 5;
    private const float OptionRowHeight = 32f;
    private const float OptionTitleHeight = 24f;
    private const float OptionTabTextWidth = 118f;
    private const float OptionTabTextMinWidth = 92f;
    private const float OptionApplyHalfWidth = 24f;
    private const float OptionBackHalfWidth = 14f;
    private const float OptionResetOffset = 56f;        // 적용 버튼 왼쪽 간격 8
    private const float OptionResetPadOffset = 91f;     // 패드는 Y 그림 자리를 비운다
    // 탭 글과 탭 버튼 끝 사이 여백
    private const float OptionNarrowTabTextPad = 6f;
    private float appliedFrameWidth = OptionFrameWidth;
    private RectTransform narrowRootCanvasRect;
    private int narrowCursorRefreshFrame = -1;
    private RectTransform narrowCursorTarget;
    private Vector2 narrowCursorTargetSize;

    // 옵션 창은 열린 채로 해상도를 바꿀 수 있다. 캔버스 크기가 바뀌면 이 창(화면 전체로 늘어남)의 크기도 바뀌므로 그때 다시 맞춘다.
    private void OnRectTransformDimensionsChange()
    {
        if (false == isInitialized || false == gameObject.activeInHierarchy) return;

        RectTransform _cursorTarget = GetNarrowCursorTarget();
        Vector2 _cursorTargetSize = (null != _cursorTarget) ? _cursorTarget.rect.size : Vector2.zero;
        if (true == FitToVisibleWidth())
        {
            SetupOptionNavigation();
            RefreshShortcutIcons();
            RefreshCurrentTabScrollbar();
            RequestNarrowCursorBoxRefresh(_cursorTarget, _cursorTargetSize);
        }
    }

    /// <summary>
    /// 좁게 맞춘 창에서 처음 켜지는 탭·행(그래픽·사운드·조작 탭, 게임패드 전용 행)을 다시 맞춥니다.
    /// 한 번도 켜진 적 없는 글(TMP)은 Awake 전이라 줄 수를 셀 수 없어, 처음 맞출 때 꺾인 제목 행을 높이지 못했기 때문입니다.
    /// 지금은 켜진 뒤라 줄 수를 셀 수 있습니다. 맞춤이 적용된 때만 하므로 보이는 가로 640 화면에서는 아무것도 하지 않습니다.
    /// </summary>
    private void RefitNarrowWidthAfterRowsShown()
    {
        if (OptionFrameWidth <= appliedFrameWidth || false == isInitialized || false == gameObject.activeInHierarchy) return;

        RectTransform _cursorTarget = GetNarrowCursorTarget();
        Vector2 _cursorTargetSize = (null != _cursorTarget) ? _cursorTarget.rect.size : Vector2.zero;
        if (true == FitToVisibleWidth(true))
        {
            RefreshCurrentTabScrollbar();
            RequestNarrowCursorBoxRefresh(_cursorTarget, _cursorTargetSize);
        }
    }

    /// <summary>
    /// 창이 열린 채 다시 맞추면 행·탭 크기가 바뀌는데, 커서 상자는 처음 띄울 때 잡은 크기를 계속 쓴다.
    /// 행 폭은 레이아웃이 그 프레임 끝에 다시 정하므로, 다음 프레임 Update에서 커서가 가리키던 행의 크기가
    /// 맞추기 전과 달라졌을 때만 그 행이 커서를 다시 띄우게 한다. (크기가 그대로면 아무것도 하지 않는다)
    /// 맞춤을 바꾸거나 되돌린 때만 요청하므로 보이는 가로 640 화면에서는 요청되지 않는다.
    /// </summary>
    private RectTransform GetNarrowCursorTarget()
    {
        if (null == cursorBoxUI || false == cursorBoxUI.IsShowing) return null;

        RectTransform _target = cursorBoxUI.CurrentTarget;
        return (null != _target && true == _target.IsChildOf(transform)) ? _target : null;
    }

    private void RequestNarrowCursorBoxRefresh(RectTransform _target, Vector2 _sizeBeforeFit)
    {
        if (null == _target) return;

        narrowCursorRefreshFrame = Time.frameCount;
        narrowCursorTarget = _target;
        narrowCursorTargetSize = _sizeBeforeFit;
    }

    private void RefreshNarrowCursorBox()
    {
        if (0 > narrowCursorRefreshFrame || Time.frameCount <= narrowCursorRefreshFrame) return;
        narrowCursorRefreshFrame = -1;

        RectTransform _target = GetNarrowCursorTarget();
        RectTransform _requested = narrowCursorTarget;
        narrowCursorTarget = null;
        if (null == _target || _target != _requested || _target.rect.size == narrowCursorTargetSize) return;

        if (_target.TryGetComponent(out UI_OptionSlider _slider)) _slider.ShowCursor();
        else if (_target.TryGetComponent(out UI_OptionSelector _selector)) _selector.ShowCursor();
        else if (_target.TryGetComponent(out UI_OptionKeyBindRow _keyRow)) _keyRow.ShowCursor();
        else if (_target.TryGetComponent(out UI_OptionGamepadKeyBindRow _padRow)) _padRow.ShowCursor();
        else if (_target.TryGetComponent(out UI_OptionTabButton _tab)) _tab.ShowCursor();
        else if (_target.TryGetComponent(out UI_OptionButton _button)) _button.ShowCursor();
    }

    /// <summary>
    /// 옵션 창 틀(516)을 보이는 가로에 맞춥니다. 16:9·16:10·울트라와이드는 516 그대로라 아무것도 쓰지 않습니다.
    /// 1024×768(512)은 틀 504에 컨트롤 두 칸, 800×600(400)은 틀 392에 컨트롤 한 줄 + 스크롤입니다.
    /// 배치는 모두 틀 폭에서 다시 계산하므로 화면이 다시 넓어지면 원래 값이 됩니다.
    /// </summary>
    /// <param name="_force">틀 폭이 같아도 다시 놓습니다. (처음 켜지는 행의 제목 줄바꿈 확인)</param>
    /// <returns>배치를 다시 놓았으면 true</returns>
    private bool FitToVisibleWidth(bool _force = false)
    {
        if (null == narrowRootCanvasRect) narrowRootCanvasRect = NarrowScreenLayout.FindRootCanvasRect(transform);

        float _frameWidth = OptionFrameWidth;
        if (null != narrowRootCanvasRect && 0f < NarrowScreenLayout.GetShortfall(narrowRootCanvasRect))
        {
            Rect _visible = NarrowScreenLayout.GetVisibleRect(narrowRootCanvasRect);
            float _fit = NarrowScreenLayout.FloorToEven(_visible.width - (OptionNarrowEdgeMargin * 2f));
            _frameWidth = Mathf.Clamp(_fit, OptionFrameWidth - OptionNarrowMaxCut, OptionFrameWidth);
        }

        if (false == _force && _frameWidth == appliedFrameWidth) return false;
        if (null == tabGroup || null == optionPanelRoot || null == closeButton || null == applyButton) return false;

        appliedFrameWidth = _frameWidth;

        // 배치를 다시 잡기 전에 연출로 밀린 위치를 원래대로 돌린다.
        if (null != motion) motion.ResetOffsets();

        float _half = _frameWidth * 0.5f;
        SetAnchoredX(applyButton.transform as RectTransform, _half - OptionApplyHalfWidth);
        SetAnchoredX(closeButton.transform as RectTransform, -_half + OptionBackHalfWidth);
        RefreshResetButtonPosition();
        LayoutTabs(_frameWidth);

        for (int i = 0; tabGroup.TabCount > i; i++)
        {
            GameObject _panel = tabGroup.GetTabPanel(i);
            if (null != _panel) LayoutPanel(_panel.transform, _frameWidth, HasPreview(i));
        }
        RefreshPreviewVisibility();

        return true;
    }

    private static void SetAnchoredX(RectTransform _target, float _x)
    {
        if (null == _target || _target.anchoredPosition.x == _x) return;

        _target.anchoredPosition = new Vector2(_x, _target.anchoredPosition.y);
    }

    private static void SetWidth(RectTransform _target, float _width)
    {
        if (null == _target || _target.sizeDelta.x == _width) return;

        _target.sizeDelta = new Vector2(_width, _target.sizeDelta.y);
    }

    private void RefreshResetButtonPosition()
    {
        if (null == resetAllBindingsButton) return;

        bool _isPad = (null != inputManager && true == inputManager.IsGamepadMode);
        float _applyX = (appliedFrameWidth * 0.5f) - OptionApplyHalfWidth;
        SetAnchoredX(resetAllBindingsButton.transform as RectTransform, _applyX - (true == _isPad ? OptionResetPadOffset : OptionResetOffset));
    }

    private void LayoutTabs(float _frameWidth)
    {
        RectTransform _tabRoot = tabGroup.transform as RectTransform;
        UI_OptionTabButton[] _tabs = _tabRoot.GetComponentsInChildren<UI_OptionTabButton>(true);
        if (0 == _tabs.Length) return;

        float _baseWidth = (OptionFrameWidth - (OptionTabGap * (_tabs.Length - 1))) / _tabs.Length;
        int[] _tabDeltas = GetNarrowTabDeltas(_tabs, Mathf.RoundToInt(OptionFrameWidth - _frameWidth), _baseWidth);
        for (int i = 0; _tabs.Length > i; i++)
        {
            RectTransform _tabRect = _tabs[i].transform as RectTransform;
            float _width = _baseWidth + _tabDeltas[i];
            SetWidth(_tabRect, _width);

            TMP_Text _label = _tabRect.GetComponentInChildren<TMP_Text>(true);
            if (null != _label)
            {
                SetWidth(_label.rectTransform, Mathf.Clamp(_width - 8f, OptionTabTextMinWidth, OptionTabTextWidth));
            }
        }

        LayoutRebuilder.ForceRebuildLayoutImmediate(_tabRoot);
    }

    // 탭마다 폭을 바꿀 양(음수). 2px씩 돌아가며 덜고, 글 + 양쪽 여백이 폭보다 넓은 탭에는 여유 있는 탭의 폭을 옮긴다.
    // 폭은 모두 짝수로 유지돼 가운데 기준 배치가 반 픽셀에 걸리지 않는다.
    private static int[] GetNarrowTabDeltas(UI_OptionTabButton[] _tabs, int _cut, float _baseWidth)
    {
        int _count = _tabs.Length;
        int[] _deltas = new int[_count];
        if (0 >= _cut) return _deltas;

        int _base = Mathf.RoundToInt(_baseWidth);
        int[] _width = new int[_count];
        int[] _required = new int[_count];
        for (int i = 0; _count > i; i++) _width[i] = _base;
        for (int i = 0; _cut / 2 > i; i++) _width[i % _count] -= 2;

        for (int i = 0; _count > i; i++)
        {
            TMP_Text _label = _tabs[i].GetComponentInChildren<TMP_Text>(true);
            float _textWidth = (null != _label) ? _label.GetPreferredValues(_label.text, float.PositiveInfinity, float.PositiveInfinity).x : 0f;
            int _req = Mathf.CeilToInt(_textWidth + (OptionNarrowTabTextPad * 2f) - 0.01f);
            _required[i] = Mathf.Min(_base, _req + (_req & 1));
        }

        // 한 번에 2px씩: 가장 모자란 탭이 가장 여유 있는 탭에게서 받는다. 모자란 탭이나 줄 수 있는 탭이 없으면 멈춘다.
        for (int _step = 0; _cut > _step; _step++)
        {
            int _taker = -1;
            int _giver = -1;
            for (int i = 0; _count > i; i++)
            {
                int _short = _required[i] - _width[i];
                if (0 < _short && (-1 == _taker || _short > _required[_taker] - _width[_taker])) _taker = i;

                int _spare = _width[i] - _required[i];
                if (2 <= _spare && (-1 == _giver || _spare > _width[_giver] - _required[_giver])) _giver = i;
            }
            if (-1 == _taker || -1 == _giver) break;

            _width[_taker] += 2;
            _width[_giver] -= 2;
        }

        for (int i = 0; _count > i; i++) _deltas[i] = _width[i] - _base;
        return _deltas;
    }

    // 목록 칸·스크롤바·행. 항목이 다섯을 넘는 목록만 스크롤바 자리를 뺀다.
    private void LayoutPanel(Transform _panel, float _frameWidth, bool _hasPreview)
    {
        RectTransform _view = _panel.Find("ViewRect") as RectTransform;
        if (null == _view) return;

        bool _isControl = (null != keyBindRowContainer && keyBindRowContainer.parent == _view);
        bool _isOneColumn = OptionOneColumnBelow > _frameWidth;
        bool _scrolls = (true == _isControl) ? _isOneColumn : (OptionRowsPerColumn < GetRowCount(_view));
        float _listWidth = (true == _hasPreview) ? OptionPreviewListWidth : _frameWidth;    // 왼쪽 끝은 같고 오른쪽만 줄인다
        float _viewWidth = (true == _scrolls) ? _listWidth - OptionScrollReserve : _listWidth;

        SetWidth(_view, _viewWidth);
        SetAnchoredX(_view, (_viewWidth - _frameWidth) * 0.5f);

        Transform _scrollbar = _panel.Find("VerticalScrollBar");
        if (null != _scrollbar)
        {
            SetAnchoredX(_scrollbar as RectTransform, _listWidth - (_frameWidth * 0.5f) - 4f);
            _scrollbar.gameObject.SetActive(_scrolls);
        }

        for (int c = 0; _view.childCount > c; c++)
        {
            RectTransform _contents = _view.GetChild(c) as RectTransform;
            if (_contents.TryGetComponent(out GridLayoutGroup _grid))
            {
                float _cellWidth = (true == _isOneColumn) ? _viewWidth : (_viewWidth - OptionColumnGap) * 0.5f;
                _grid.constraint = (true == _isOneColumn) ? GridLayoutGroup.Constraint.FixedColumnCount : GridLayoutGroup.Constraint.FixedRowCount;
                _grid.constraintCount = (true == _isOneColumn) ? 1 : OptionRowsPerColumn;
                _grid.cellSize = new Vector2(_cellWidth, OptionRowHeight);
                continue;
            }

            if (false == _contents.gameObject.activeInHierarchy) continue;

            // 행 폭이 정해진 뒤에 제목 줄 수를 세고, 꺾인 행만 높인다.
            for (int r = 0; _contents.childCount > r; r++) SetRowHeight(_contents.GetChild(r) as RectTransform, 0f);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_contents);
            for (int r = 0; _contents.childCount > r; r++)
            {
                RectTransform _row = _contents.GetChild(r) as RectTransform;
                SetRowHeight(_row, GetTitleExtraHeight(_row));
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(_contents);
        }
    }

    private static int GetRowCount(RectTransform _view)
    {
        return 0 < _view.childCount ? _view.GetChild(0).childCount : 0;
    }

    private static void SetRowHeight(RectTransform _row, float _extra)
    {
        if (null == _row) return;

        Vector2 _size = _row.sizeDelta;
        if (_size.y != OptionRowHeight + _extra) _row.sizeDelta = new Vector2(_size.x, OptionRowHeight + _extra);

        RectTransform _title = _row.Find("Visuals/TMP_Title") as RectTransform;
        if (null != _title && _title.sizeDelta.y != OptionTitleHeight + _extra)
        {
            _title.sizeDelta = new Vector2(_title.sizeDelta.x, OptionTitleHeight + _extra);
        }
    }

    /// <returns>제목이 줄바꿈되어 늘려야 하는 높이(줄 간격 × 늘어난 줄 수, 짝수로 올림). 한 줄이면 0</returns>
    private static float GetTitleExtraHeight(RectTransform _row)
    {
        Transform _title = _row.Find("Visuals/TMP_Title");
        if (null == _title || false == _title.TryGetComponent(out TMP_Text _text)) return 0f;

        // 줄 수와 줄 간격은 실제 배치로 잰다. (이 글꼴들은 preferred 높이가 줄 수와 맞지 않는다)
        _text.ForceMeshUpdate(true, true);
        TMP_TextInfo _info = _text.textInfo;
        if (2 > _info.lineCount) return 0f;

        float _pitch = _info.lineInfo[0].baseline - _info.lineInfo[1].baseline;
        int _extra = Mathf.CeilToInt((_pitch * (_info.lineCount - 1)) - 0.01f);
        return (0 == (_extra & 1)) ? _extra : _extra + 1;
    }

    public void Hide()
    {
        if (true == isClosing) return;

        lastHideFrame = Time.frameCount;

        // 안내판이 사라지며 버튼 떼기를 기다리는 동안의 취소 입력은 버린다.
        if (true == isRebindClosing) return;

        // 키 바인딩 오버레이 또는 리바인딩 코루틴/오퍼레이션이 활성화되어 있으면 오버레이만 닫고 조기 반환 (옵션 패널 유지)
        if ((null != rebindOverlay && true == rebindOverlay.activeSelf)
            || null != rebindCoroutine
            || (null != inputManager && true == inputManager.IsRebinding))
        {
            CancelRebindOverlay();
            return;
        }

        // Option이 ESC가 아닌 다른 경로(escUI.Hide() 등)로 강제로 닫힐 때, 그 안에 중첩된 경고
        // 팝업(warningPopup)이 아직 열려 있으면 뎁스 스택에 좀비로 남는다. 팝업부터 확실히 닫아 정리한다.
        if (null != warningPopup && true == warningPopup.IsActive)
        {
            warningPopup.Hide();
            ResetWarningDefaultButton();
            return;
        }

        if (true == IsDirty())
        {
            if (null != closeButton)
            {
                closeButton.PlayClickFeedback();
            }

            if (null != warningPopup && null != locManager)
            {
                ShowUnsavedChangesWarning(cachedConfirmDiscardAndClose, cachedCancelDiscardAndClose);
            }
            else
            {
                OnDiscardAndCloseConfirmed();
            }
        }
        else
        {
            ForceHide(true);
        }
    }

    /// <summary>
    /// 연출 없이 바로 닫습니다. 적용하지 않은 변경은 묻지 않고 되돌립니다.
    /// ESC 메뉴가 강제로 닫힐 때처럼 창이 남으면 안 되는 곳에서 씁니다.
    /// </summary>
    public void HideImmediately()
    {
        if (false == gameObject.activeSelf) return;

        lastHideFrame = Time.frameCount;

        if (null != warningPopup && true == warningPopup.IsActive)
        {
            warningPopup.HideImmediately();
            ResetWarningDefaultButton();
        }

        if (false == isClosing) ForceHide(false);
        CompleteClose();
    }

    // 입력·되돌리기·저장은 바로 처리하고, 창 끄기와 onCloseAction은 닫기 연출 뒤(CompleteClose)에 처리한다.
    private void ForceHide(bool _playSound = true)
    {
        if (true == isClosing) return;

        if (true == _playSound)
        {
            Sound.PlayUI(SoundID.MainClick);
            if (null != closeButton)
            {
                closeButton.PlayClickFeedback();
            }
        }

        depthController?.UnregisterView(this);
        cursorBoxUI?.HideImmediately();

        if (null != warningPopup && true == warningPopup.IsActive)
        {
            warningPopup.Hide();
            ResetWarningDefaultButton();
        }

        // 이 뒤의 되돌리기가 화면에 보이지 않도록 먼저 닫는 상태로 만든다.
        isClosing = true;
        if (null != motion) motion.BeginClose();
        if (null != optionPreview) optionPreview.Freeze();

        if (null != inputManager)
        {
            // 되돌리기 알림이 닫히는 이 창을 다시 갱신하지 않게 먼저 구독을 푼다.
            inputManager.inputReader.KeyBindingsChangedEvent -= cachedRefreshKeyBindRows;
            inputManager.inputReader.GamepadConnectionChangedEvent -= cachedOnGamepadConnectionChanged;
            inputManager.inputReader.UITabShiftEvent -= cachedOnTabShift;
            inputManager.inputReader.UICancelEvent -= cachedOnUICancel;
            inputManager.inputReader.InputDeviceChangedEvent -= cachedOnInputDeviceChanged;
            inputManager.inputReader.GamepadIconSetChangedEvent -= cachedOnGamepadIconSetChanged;
        }

        RestoreSnapshot(savedSnapshot);
        RevertKeyBindings();

        // 창을 닫으면 원래의 덕킹 상태로 되돌린다(ESC 메뉴로 복귀하는 경우 등).
        SetAudioPreview(false);

        if (null != inputManager)
        {
            // 리바인딩 진행 중이면 취소
            if (null != rebindCoroutine)
            {
                StopCoroutine(rebindCoroutine);
                rebindCoroutine = null;
            }
            if (true == inputManager.IsRebinding)
            {
                inputManager.CancelRebind();
            }
            HideRebindOverlayImmediately();
        }

        // 리바인딩 취소 콜백이 '즉시 저장' 경로를 타지 않도록 취소가 끝난 뒤에 끈다.
        isKeyRecordActive = false;

        // 닫히는 동안 패드·키보드로 눌리지 않게 선택을 푼다.
        if (null != EventSystem.current)
        {
            GameObject _selected = EventSystem.current.currentSelectedGameObject;
            if (null != _selected && true == _selected.transform.IsChildOf(transform))
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
        }

        if (null == motion || false == gameObject.activeInHierarchy) CompleteClose();
    }

    private void CompleteClose()
    {
        if (false == isClosing) return;
        isClosing = false;

        if (null != motion) motion.EndSession();
        if (null != optionPreview) optionPreview.Release();

        if (null != optionPanelRoot)
        {
            optionPanelRoot.SetActive(false);
        }

        gameObject.SetActive(false);
        FinishRevert();
        InvokeCloseAction();
    }

    // 창이 보이지 않게 된 뒤의 마무리. 언어를 되돌리고 종료 저장용 되돌리기를 푼다.
    private void FinishRevert()
    {
        if (true == isLanguageRevertPending)
        {
            isLanguageRevertPending = false;
            if (null != settings)
            {
                settings.SetLanguage(savedSnapshot.language);
                settings.Save();
            }
        }
        ClearQuitRevert();
    }

    private void InvokeCloseAction()
    {
        if (null == onCloseAction) return;

        Action _action = onCloseAction;
        onCloseAction = null;
        _action.Invoke();
    }

    private void OnDiscardAndCloseConfirmed()
    {
        PlayUnsavedWarningClickSound();
        ResetWarningDefaultButton();

        // 되돌리기는 ForceHide 안의 RestoreSnapshot이 담당한다. 여기서 한 번 더 부르면
        // 같은 프레임에 Screen.SetResolution이 두 번 실행된다.
        // 패널은 곧바로 비활성화되고 UI 갱신은 다음 Show가 처음부터 다시 하므로
        // 여기서의 RefreshAllUIFromSettings도 필요 없다.
        // 닫는 소리는 경고 팝업이 자체적으로 재생하므로 여기서는 끈다.
        ForceHide(false);
    }

    private void OnDiscardAndCloseCancelled()
    {
        PlayUnsavedWarningClickSound();
        ResetWarningDefaultButton();
    }

    // 경고 팝업은 ESC 메뉴의 다른 확인 창과 같은 객체라, 취소 우선 지정은 닫힐 때 원래대로 돌린다.
    private void ResetWarningDefaultButton()
    {
        if (null != warningPopup) warningPopup.SetPreferCancelOnOpen(false);
    }

    // 다른 경고판(메인 메뉴 새 게임)과 같이 확인/취소 버튼의 클릭음에 MainClick을 함께 울린다.
    // 경고판 없이 곧바로 실행되는 폴백 경로에서는 플래그가 꺼져 있어 울리지 않는다.
    private void PlayUnsavedWarningClickSound()
    {
        if (false == isUnsavedWarningOpen)
            return;

        isUnsavedWarningOpen = false;
        Sound.PlayUI(SoundID.MainClick);
    }

    // 뒤로가기에서만 띄우는 "저장하지 않고 나가시겠습니까?" 팝업. 패드에서는 실수로 버리지 않게 취소를 먼저 잡는다.
    private void ShowUnsavedChangesWarning(Action _onConfirm, Action _onCancel)
    {
        isUnsavedWarningOpen = true;
        string _warningMsg = locManager.GetText(LocKeys.OptionUI.unsavedChangesWarning);
        if (true == string.IsNullOrEmpty(_warningMsg))
        {
            _warningMsg = "변경된 설정을 저장하지 않고 나가시겠습니까?";
        }

        warningPopup.SetPreferCancelOnOpen(true);
        warningPopup.ShowWarning(
            _warningMsg,
            _onConfirm,
            _onCancel,
            SoundID.ResultUIOpen,
            SoundID.ResultUIClose,
            SoundID.ResultUIHover);
    }

    private void OnApplyClicked()
    {
        if (true == isClosing) return;

        if (null != settings)
        {
            if (pendingDataConsent != settings.Current.dataConsent)
            {
                settings.SetDataConsent(pendingDataConsent);
            }
            settings.CommitChanges();
            savedSnapshot = new ApplyTargetSettingsSnapshot(settings.Current);
        }

        savedDataConsent = pendingDataConsent;

        // 겹친 키가 남아 저장되지 않으면 기억을 갱신하지 않아 적용 버튼이 켜진 채 남는다.
        bool _isKeySaveFailed = false;
        if (true == isKeyBindingDirty)
        {
            if (true == CommitKeyBindingsIfResolved()) CaptureKeyBindings();
            else _isKeySaveFailed = true;
        }

        // 연출이 적용 가능 상태의 변화를 읽으므로 버튼 갱신보다 먼저 시작한다.
        if (false == _isKeySaveFailed && null != motion) motion.PlayApply();
        UpdateApplyButtonState();
    }

    // 초기화 관련 프라이빗 메서드
    private void CacheDelegates()
    {
        onLanguageLeft = OnLanguageLeft;
        onLanguageRight = OnLanguageRight;

        onResolutionLeft = OnResolutionLeft;
        onResolutionRight = OnResolutionRight;

        onWindowModeLeft = OnWindowModeLeft;
        onWindowModeRight = OnWindowModeRight;

        onPauseLeft = OnPauseLeft;
        onPauseRight = OnPauseRight;

        onConfineCursorLeft = OnConfineCursorLeft;
        onConfineCursorRight = OnConfineCursorRight;

        onGamepadIconPreferenceLeft = OnGamepadIconPreferenceLeft;
        onGamepadIconPreferenceRight = OnGamepadIconPreferenceRight;

        onDataConsentLeft = OnDataConsentLeft;
        onDataConsentRight = OnDataConsentRight;

        onCharacterHighlightLeft = OnCharacterHighlightLeft;
        onCharacterHighlightRight = OnCharacterHighlightRight;
        onCharacterHighlightColorLeft = OnCharacterHighlightColorLeft;
        onCharacterHighlightColorRight = OnCharacterHighlightColorRight;

        onCameraShakeChanged = OnCameraShakeChanged;
        onCrosshairBrightnessChanged = OnCrosshairBrightnessChanged;
        onHapticStrengthChanged = OnHapticStrengthChanged;
        onVirtualCursorSensitivityChanged = OnVirtualCursorSensitivityChanged;
        onChromaticAberrationChanged = OnChromaticAberrationChanged;
        onBrightnessChanged = OnBrightnessChanged;
        onSaturationChanged = OnSaturationChanged;
        onBloomChanged = OnBloomChanged;

        onMasterVolumeChanged = OnMasterVolumeChanged;
        onBgmVolumeChanged = OnBgmVolumeChanged;
        onSfxVolumeChanged = OnSfxVolumeChanged;

        cachedOnGamepadConnectionChanged = OnGamepadConnectionChanged;
        onSettingsLanguageChanged = HandleLanguageChanged;
        onSettingsWindowModeChanged = HandleWindowModeChanged;
        onSettingsWindowModeSyncedFromScreen = HandleWindowModeSyncedFromScreen;
    }

    private void CacheControlDelegates()
    {
        cachedOnApplyClicked = OnApplyClicked;
        cachedConfirmDiscardAndClose = OnDiscardAndCloseConfirmed;
        cachedCancelDiscardAndClose = OnDiscardAndCloseCancelled;

        cachedOnRowRebindRequested = OnRowRebindRequested;
        cachedOnGamepadRowRebindRequested = OnGamepadRowRebindRequested;
        cachedOnResetAllClicked = OnResetAllClicked;
        cachedRefreshKeyBindRows = HandleKeyBindingsChanged;

        cachedOnTabShift = HandleTabShift;
        cachedOnUICancel = HandleUICancel;
        cachedOnInputDeviceChanged = OnInputDeviceChanged;
        cachedOnGamepadIconSetChanged = OnGamepadIconSetChanged;
    }

    private void OnGamepadIconSetChanged(EGamepadIconSet _iconSet)
    {
        RefreshKeyBindRows();
        RefreshShortcutIcons();
    }

    private void OnInputDeviceChanged(EInputDeviceType _device)
    {
        // 장치가 바뀌면 대기 중인 목록이 숨으므로 키는 그대로 두고 대기를 취소한다.
        if (true == IsRebindOverlayOpen()
            || null != rebindCoroutine
            || (null != inputManager && true == inputManager.IsRebinding))
        {
            CancelRebindOverlay();
        }

        RefreshGamepadOptionsVisibility();
        RefreshControlTabVisibility(EInputDeviceType.Gamepad == _device);
        RefitNarrowWidthAfterRowsShown();
        SetupOptionNavigation();
        RefreshShortcutIcons();
        if (null != motion) motion.RefreshRows();

        if (null != warningPopup && true == warningPopup.IsActive)
        {
            return;
        }

        if (EInputDeviceType.KeyboardMouse == _device)
        {
            cursorBoxUI?.HideImmediately();
            ResetAllRowsFocusVisuals();
            if (null != EventSystem.current)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
            if (null != applyButton) applyButton.ForceUnhover();
            if (null != closeButton) closeButton.ForceUnhover();
            if (null != resetAllBindingsButton) resetAllBindingsButton.ForceUnhover();
        }
        else if (EInputDeviceType.Gamepad == _device)
        {
            // 마우스를 올려 둔 줄의 강조가 패드 강조와 함께 두 줄에 남지 않게 먼저 지운다.
            ResetAllRowsFocusVisuals();
            Selectable _hoveredSelectable = GetMouseHoveredSelectable();
            // 올려 둔 줄·버튼이 비활성이면 선택해도 방향 입력이 먹지 않으므로 가장 가까운 조작 가능한 줄로 바꾼다.
            Selectable _targetSelectable = GetUsableFocusTarget(_hoveredSelectable);

            // 바꾼 경우에는 올려 둔 줄의 이동 연결(갱신되지 않은 값)을 따르지 않는다.
            if (null != _hoveredSelectable && _hoveredSelectable == _targetSelectable)
            {
                MoveDirection _dir = GetTriggeringMoveDirection();
                if (MoveDirection.Down == _dir && null != _hoveredSelectable.navigation.selectOnDown && true == _hoveredSelectable.navigation.selectOnDown.gameObject.activeInHierarchy)
                {
                    _targetSelectable = _hoveredSelectable.navigation.selectOnDown;
                }
                else if (MoveDirection.Up == _dir && null != _hoveredSelectable.navigation.selectOnUp && true == _hoveredSelectable.navigation.selectOnUp.gameObject.activeInHierarchy)
                {
                    _targetSelectable = _hoveredSelectable.navigation.selectOnUp;
                }
                else if (MoveDirection.Left == _dir && null != _hoveredSelectable.navigation.selectOnLeft && true == _hoveredSelectable.navigation.selectOnLeft.gameObject.activeInHierarchy)
                {
                    _targetSelectable = _hoveredSelectable.navigation.selectOnLeft;
                }
                else if (MoveDirection.Right == _dir && null != _hoveredSelectable.navigation.selectOnRight && true == _hoveredSelectable.navigation.selectOnRight.gameObject.activeInHierarchy)
                {
                    _targetSelectable = _hoveredSelectable.navigation.selectOnRight;
                }
            }

            if (null != _targetSelectable && true == _targetSelectable.gameObject.activeInHierarchy)
            {
                if (null != EventSystem.current)
                {
                    EventSystem.current.SetSelectedGameObject(_targetSelectable.gameObject);
                }
                ApplyFocusOnSelectable(_targetSelectable);
            }
            else
            {
                GameObject _selected = EventSystem.current?.currentSelectedGameObject;
                bool _hasValidSelection = (null != _selected && true == _selected.activeInHierarchy && true == _selected.transform.IsChildOf(transform));

                if (false == _hasValidSelection)
                {
                    SelectDefaultFocusElement();
                }
                else
                {
                    ApplyFocusOnGameObject(_selected);
                }
            }
        }
    }

    private Selectable GetMouseHoveredSelectable()
    {
        if (null != tabGroup)
        {
            for (int i = 0; tabGroup.TabCount > i; i++)
            {
                UI_OptionTabButton _tab = tabGroup.GetTabButton(i);
                if (null != _tab && true == _tab.IsMouseOver()) return _tab;
            }
        }

        if (null != applyButton && true == applyButton.IsMouseOver()) return applyButton;
        if (null != closeButton && true == closeButton.IsMouseOver()) return closeButton;
        if (null != resetAllBindingsButton && true == resetAllBindingsButton.IsMouseOver()) return resetAllBindingsButton;

        if (null != languageSelector && true == languageSelector.IsMouseOver()) return languageSelector;
        if (null != resolutionSelector && true == resolutionSelector.IsMouseOver()) return resolutionSelector;
        if (null != windowModeSelector && true == windowModeSelector.IsMouseOver()) return windowModeSelector;
        if (null != pauseOnUnfocusSelector && true == pauseOnUnfocusSelector.IsMouseOver()) return pauseOnUnfocusSelector;
        if (null != confineCursorSelector && true == confineCursorSelector.IsMouseOver()) return confineCursorSelector;
        if (null != gamepadIconPreferenceSelector && true == gamepadIconPreferenceSelector.IsMouseOver()) return gamepadIconPreferenceSelector;
        if (null != dataConsentSelector && true == dataConsentSelector.IsMouseOver()) return dataConsentSelector;
        if (null != characterHighlightSelector && true == characterHighlightSelector.IsMouseOver()) return characterHighlightSelector;
        if (null != characterHighlightColorSelector && true == characterHighlightColorSelector.IsMouseOver()) return characterHighlightColorSelector;

        if (null != cameraShakeSlider && true == cameraShakeSlider.IsMouseOver()) return cameraShakeSlider;
        if (null != crosshairBrightnessSlider && true == crosshairBrightnessSlider.IsMouseOver()) return crosshairBrightnessSlider;
        if (null != hapticStrengthSlider && true == hapticStrengthSlider.IsMouseOver()) return hapticStrengthSlider;
        if (null != virtualCursorSensitivitySlider && true == virtualCursorSensitivitySlider.IsMouseOver()) return virtualCursorSensitivitySlider;
        if (null != chromaticAberrationSlider && true == chromaticAberrationSlider.IsMouseOver()) return chromaticAberrationSlider;
        if (null != brightnessSlider && true == brightnessSlider.IsMouseOver()) return brightnessSlider;
        if (null != saturationSlider && true == saturationSlider.IsMouseOver()) return saturationSlider;
        if (null != bloomSlider && true == bloomSlider.IsMouseOver()) return bloomSlider;

        if (null != masterVolumeSlider && true == masterVolumeSlider.IsMouseOver()) return masterVolumeSlider;
        if (null != bgmVolumeSlider && true == bgmVolumeSlider.IsMouseOver()) return bgmVolumeSlider;
        if (null != sfxVolumeSlider && true == sfxVolumeSlider.IsMouseOver()) return sfxVolumeSlider;

        if (null != keyBindRows)
        {
            for (int i = 0; keyBindRows.Count > i; i++)
            {
                if (null != keyBindRows[i] && true == keyBindRows[i].IsMouseOver()) return keyBindRows[i];
            }
        }

        if (null != gamepadKeyBindRows)
        {
            for (int i = 0; gamepadKeyBindRows.Count > i; i++)
            {
                if (null != gamepadKeyBindRows[i] && true == gamepadKeyBindRows[i].IsMouseOver()) return gamepadKeyBindRows[i];
            }
        }

        return null;
    }

    private static bool IsUsableFocusTarget(Selectable _target)
    {
        if (_target is UI_OptionSelector _selector) return _selector.IsInteractable;
        if (_target is UI_OptionSlider _slider) return _slider.IsInteractable;
        if (_target is UI_OptionKeyBindRow _keyRow) return _keyRow.IsInteractable;
        if (_target is UI_OptionGamepadKeyBindRow _padRow) return _padRow.IsInteractable;
        if (_target is UI_OptionButton _button) return _button.IsInteractable;
        return _target.IsInteractable();
    }

    // 패드 강조 대상이 조작할 수 없으면 화면에서 가장 가까운 조작 가능한 줄(없으면 지금 탭 버튼)을 돌려준다.
    private Selectable GetUsableFocusTarget(Selectable _target)
    {
        if (null == _target || null == tabGroup || true == IsUsableFocusTarget(_target)) return _target;

        List<OptionRowNav> _rows = GetTabValidRows(tabGroup.CurrentTabIndex);
        Vector3 _from = _target.transform.position;
        Selectable _nearest = null;
        float _best = float.MaxValue;
        for (int i = 0; _rows.Count > i; i++)
        {
            PickNearer(_rows[i].left, _from, ref _nearest, ref _best);
            PickNearer(_rows[i].right, _from, ref _nearest, ref _best);
        }
        return (null != _nearest) ? _nearest : tabGroup.GetTabButton(tabGroup.CurrentTabIndex);
    }

    private static void PickNearer(Selectable _candidate, Vector3 _from, ref Selectable _nearest, ref float _best)
    {
        // 목록 창 밖으로 잘린 줄은 고르지 않는다. 화면에 안 보이는 줄로 강조와 스크롤이 튀는 것을 막는다.
        if (null == _candidate || false == IsInsideListView(_candidate)) return;

        float _distance = (_candidate.transform.position - _from).sqrMagnitude;
        if (_best <= _distance) return;

        _best = _distance;
        _nearest = _candidate;
    }

    private static bool IsInsideListView(Selectable _target)
    {
        RectMask2D _view = _target.GetComponentInParent<RectMask2D>();
        if (null == _view) return true;

        RectTransform _rect = (RectTransform)_target.transform;
        Vector3 _center = _view.rectTransform.InverseTransformPoint(_rect.TransformPoint(_rect.rect.center));
        return _view.rectTransform.rect.Contains(_center);
    }

    private void ApplyFocusOnSelectable(Selectable _sel)
    {
        if (null == _sel) return;
        ApplyFocusOnGameObject(_sel.gameObject);
    }

    private void ApplyFocusOnGameObject(GameObject _selected)
    {
        if (null == _selected) return;

        UI_OptionSelector _selector = _selected.GetComponent<UI_OptionSelector>();
        if (null != _selector)
        {
            _selector.ShowCursor();
            _selector.ApplyFocusVisual(true);
            return;
        }

        UI_OptionSlider _slider = _selected.GetComponent<UI_OptionSlider>();
        if (null != _slider)
        {
            _slider.ShowCursor();
            _slider.ApplyFocusVisual(true);
            return;
        }

        UI_OptionGamepadKeyBindRow _padRow = _selected.GetComponent<UI_OptionGamepadKeyBindRow>();
        if (null != _padRow)
        {
            _padRow.ShowCursor();
            _padRow.ApplyFocusVisual(true);
            return;
        }

        UI_OptionKeyBindRow _keyRow = _selected.GetComponent<UI_OptionKeyBindRow>();
        if (null != _keyRow)
        {
            _keyRow.ShowCursor();
            _keyRow.ApplyFocusVisual(true);
            return;
        }

        UI_OptionButton _btn = _selected.GetComponent<UI_OptionButton>();
        if (null != _btn)
        {
            _btn.ShowCursor();
            return;
        }

        UI_OptionTabButton _tab = _selected.GetComponent<UI_OptionTabButton>();
        if (null != _tab)
        {
            _tab.ShowCursor();
            return;
        }
    }

    private MoveDirection GetTriggeringMoveDirection()
    {
        Gamepad _pad = Gamepad.current;
        if (null == _pad) return MoveDirection.None;

        if (true == _pad.dpad.down.isPressed || _pad.leftStick.y.ReadValue() < -0.5f) return MoveDirection.Down;
        if (true == _pad.dpad.up.isPressed || _pad.leftStick.y.ReadValue() > 0.5f) return MoveDirection.Up;
        if (true == _pad.dpad.left.isPressed || _pad.leftStick.x.ReadValue() < -0.5f) return MoveDirection.Left;
        if (true == _pad.dpad.right.isPressed || _pad.leftStick.x.ReadValue() > 0.5f) return MoveDirection.Right;

        return MoveDirection.None;
    }

    private void ResetAllRowsFocusVisuals()
    {
        if (null != languageSelector) languageSelector.ApplyFocusVisual(false);
        if (null != resolutionSelector) resolutionSelector.ApplyFocusVisual(false);
        if (null != windowModeSelector) windowModeSelector.ApplyFocusVisual(false);
        if (null != pauseOnUnfocusSelector) pauseOnUnfocusSelector.ApplyFocusVisual(false);
        if (null != confineCursorSelector) confineCursorSelector.ApplyFocusVisual(false);
        if (null != gamepadIconPreferenceSelector) gamepadIconPreferenceSelector.ApplyFocusVisual(false);
        if (null != dataConsentSelector) dataConsentSelector.ApplyFocusVisual(false);
        if (null != characterHighlightSelector) characterHighlightSelector.ApplyFocusVisual(false);
        if (null != characterHighlightColorSelector) characterHighlightColorSelector.ApplyFocusVisual(false);

        if (null != cameraShakeSlider) cameraShakeSlider.ApplyFocusVisual(false);
        if (null != crosshairBrightnessSlider) crosshairBrightnessSlider.ApplyFocusVisual(false);
        if (null != hapticStrengthSlider) hapticStrengthSlider.ApplyFocusVisual(false);
        if (null != virtualCursorSensitivitySlider) virtualCursorSensitivitySlider.ApplyFocusVisual(false);
        if (null != chromaticAberrationSlider) chromaticAberrationSlider.ApplyFocusVisual(false);
        if (null != brightnessSlider) brightnessSlider.ApplyFocusVisual(false);
        if (null != saturationSlider) saturationSlider.ApplyFocusVisual(false);
        if (null != bloomSlider) bloomSlider.ApplyFocusVisual(false);

        if (null != masterVolumeSlider) masterVolumeSlider.ApplyFocusVisual(false);
        if (null != bgmVolumeSlider) bgmVolumeSlider.ApplyFocusVisual(false);
        if (null != sfxVolumeSlider) sfxVolumeSlider.ApplyFocusVisual(false);

        if (null != keyBindRows)
        {
            for (int i = 0; keyBindRows.Count > i; i++)
            {
                if (null != keyBindRows[i])
                {
                    keyBindRows[i].ApplyFocusVisual(false);
                }
            }
        }

        if (null != gamepadKeyBindRows)
        {
            for (int i = 0; gamepadKeyBindRows.Count > i; i++)
            {
                if (null != gamepadKeyBindRows[i])
                {
                    gamepadKeyBindRows[i].ApplyFocusVisual(false);
                }
            }
        }
    }

    private void SelectDefaultFocusElement()
    {
        if (null == tabGroup) return;

        int _curTab = tabGroup.CurrentTabIndex;
        Selectable _target = tabGroup.GetTabButton(_curTab);

        if (null != _target && true == _target.gameObject.activeInHierarchy)
        {
            if (null != EventSystem.current)
            {
                EventSystem.current.firstSelectedGameObject = _target.gameObject;
                EventSystem.current.SetSelectedGameObject(_target.gameObject);
            }
        }
    }


    private void HandleTabShift(int _direction)
    {
        if (false == gameObject.activeInHierarchy || false == IsActive) return;
        if (null != warningPopup && true == warningPopup.IsActive) return;
        if (null != rebindOverlay && true == rebindOverlay.activeSelf) return;
        if (null != tabGroup)
        {
            tabShiftDirection = _direction;
            tabGroup.ShiftTab(_direction);
            tabShiftDirection = 0;
        }
    }

    private void HandleUICancel()
    {
        if (false == gameObject.activeInHierarchy || false == IsActive || true == isClosing) return;

        // 이미 같은 프레임에서 UIDepthController 등을 통해 Hide()가 실행되었다면 중복 처리 방지
        if (Time.frameCount == lastHideFrame) return;

        // 안내판이 사라지며 버튼 떼기를 기다리는 동안의 취소 입력은 버린다.
        if (true == isRebindClosing) return;

        // 키 바인딩 오버레이 또는 리바인딩 진행 중이면 오버레이만 닫고 조기 반환
        if ((null != rebindOverlay && true == rebindOverlay.activeSelf)
            || null != rebindCoroutine
            || (null != inputManager && true == inputManager.IsRebinding))
        {
            CancelRebindOverlay();
            return;
        }

        // 경고 팝업이 열려 있으면 팝업 자체의 Cancel/DepthController 처리에 맡기고 조기 반환
        if (null != warningPopup && true == warningPopup.IsActive)
        {
            return;
        }

        Hide();
    }

    private string GetText(int _compositeKey, string _fallback)
    {
        if (null != locManager)
        {
            string _res = locManager.GetText(_compositeKey);
            if (false == string.IsNullOrEmpty(_res)) return _res;
        }
        return _fallback;
    }

    private static System.Collections.Generic.Dictionary<string, int> locKeyCache;

    private string GetTextFromKeyString(string _keyName, string _fallback)
    {
        if (true == string.IsNullOrEmpty(_keyName)) return _fallback;

        if (null == locKeyCache)
        {
            locKeyCache = new System.Collections.Generic.Dictionary<string, int>();
            System.Reflection.FieldInfo[] _fields = typeof(LocKeys.OptionUI).GetFields(
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            for (int i = 0; _fields.Length > i; i++)
            {
                locKeyCache[_fields[i].Name] = (int)_fields[i].GetValue(null);
            }
        }

        int _compositeKey;
        if (true == locKeyCache.TryGetValue(_keyName, out _compositeKey))
        {
            return GetText(_compositeKey, _fallback);
        }

        return _fallback;
    }

    private string[] BuildTabTexts()
    {
        if (null == tabLocalizeKeys || 0 == tabLocalizeKeys.Length) return null;

        if (null == cachedTabTexts || cachedTabTexts.Length != tabLocalizeKeys.Length) cachedTabTexts = new string[tabLocalizeKeys.Length];
        for (int i = 0; tabLocalizeKeys.Length > i; i++)
        {
            cachedTabTexts[i] = GetTextFromKeyString(tabLocalizeKeys[i], "Tab");
        }
        return cachedTabTexts;
    }

    /// <summary>
    /// SettingsManager의 최신 설정값을 모든 셀렉터, 슬라이더, 키 바인딩 UI에 동기화합니다.
    /// </summary>
    public void RefreshAllUIFromSettings()
    {
        if (null == settings) return;

        SettingsData _data = settings.Current;

        // 1) 셀렉터 동기화
        if (null != languageSelector) languageSelector.UpdateValue(GetLanguageText(_data.language));
        RefreshConfineCursorSelector();
        RefreshResolutionSelector();
        if (null != windowModeSelector) windowModeSelector.UpdateValue(GetWindowModeText(_data.windowMode));
        if (null != pauseOnUnfocusSelector) pauseOnUnfocusSelector.UpdateValue(GetOnOffText(_data.pauseOnUnfocus));
        if (null != gamepadIconPreferenceSelector) gamepadIconPreferenceSelector.UpdateValue(GetGamepadIconPreferenceText(_data.gamepadIconPreference));
        if (null != dataConsentSelector) dataConsentSelector.UpdateValue(GetDataConsentText(pendingDataConsent));
        if (null != characterHighlightSelector) characterHighlightSelector.UpdateValue(GetCharacterHighlightText(_data.characterHighlight));
        if (null != characterHighlightColorSelector) characterHighlightColorSelector.UpdateValue(GetCharacterHighlightColorText(_data.characterHighlightColor));

        // 2) 슬라이더 동기화
        if (null != cameraShakeSlider) cameraShakeSlider.UpdateValue(_data.cameraShake);
        if (null != crosshairBrightnessSlider) crosshairBrightnessSlider.UpdateValue(_data.crosshairBrightness);
        if (null != chromaticAberrationSlider) chromaticAberrationSlider.UpdateValue(_data.chromaticAberration);
        if (null != brightnessSlider) brightnessSlider.UpdateValue(_data.brightness);
        if (null != saturationSlider) saturationSlider.UpdateValue(_data.saturation);
        if (null != bloomSlider) bloomSlider.UpdateValue(_data.bloom);

        if (null != masterVolumeSlider) masterVolumeSlider.UpdateValue(_data.masterVolume);
        if (null != bgmVolumeSlider) bgmVolumeSlider.UpdateValue(_data.bgmVolume);
        if (null != sfxVolumeSlider) sfxVolumeSlider.UpdateValue(_data.sfxVolume);

        if (null != hapticStrengthSlider) hapticStrengthSlider.UpdateValue(_data.hapticStrength);
        if (null != virtualCursorSensitivitySlider) virtualCursorSensitivitySlider.UpdateValue(_data.virtualCursorSensitivity);

        // 3) 키 바인딩 및 가시성/버튼 갱신
        RefreshKeyBindRows();
        RefreshGamepadOptionsVisibility();
        RefreshControlTabVisibility();
        RefreshShortcutIcons();
        UpdateApplyButtonState();
    }

    private void InitializeSelectors()
    {
        SettingsData _data = settings.Current;

        if (null != languageSelector)
        {
            languageSelector.Initialize(GetText(LocKeys.OptionUI.language, "언어"), GetLanguageText(_data.language), onLanguageLeft, onLanguageRight);
            languageSelector.SetCursorBoxUI(cursorBoxUI, inputManager);
        }
        if (null != resolutionSelector)
        {
            resolutionSelector.Initialize(GetText(LocKeys.OptionUI.resolution, "해상도"), SettingsManager.GetResolutionLabel(settings.EffectiveResolution), onResolutionLeft, onResolutionRight);
            resolutionSelector.SetCursorBoxUI(cursorBoxUI, inputManager);
        }
        if (null != windowModeSelector)
        {
            windowModeSelector.Initialize(GetText(LocKeys.OptionUI.windowMode, "화면"), GetWindowModeText(_data.windowMode), onWindowModeLeft, onWindowModeRight);
            windowModeSelector.SetCursorBoxUI(cursorBoxUI, inputManager);
        }
        if (null != pauseOnUnfocusSelector)
        {
            pauseOnUnfocusSelector.Initialize(GetText(LocKeys.OptionUI.pauseOnUnfocus, "비활성화 중 게임 일시정지"), GetOnOffText(_data.pauseOnUnfocus), onPauseLeft, onPauseRight);
            pauseOnUnfocusSelector.SetCursorBoxUI(cursorBoxUI, inputManager);
        }
        if (null != confineCursorSelector)
        {
            confineCursorSelector.Initialize(GetText(LocKeys.OptionUI.confineCursorInWindow, "창 모드 커서 가두기"), GetOnOffText(_data.confineCursorInWindow), onConfineCursorLeft, onConfineCursorRight);
            confineCursorSelector.SetCursorBoxUI(cursorBoxUI, inputManager);
            RefreshConfineCursorSelector();
        }
        if (null != gamepadIconPreferenceSelector)
        {
            gamepadIconPreferenceSelector.Initialize(GetText(LocKeys.OptionUI.gamepadIconPreference, "게임패드 버튼 표기"), GetGamepadIconPreferenceText(_data.gamepadIconPreference), onGamepadIconPreferenceLeft, onGamepadIconPreferenceRight);
            gamepadIconPreferenceSelector.SetCursorBoxUI(cursorBoxUI, inputManager);
        }
        if (null != dataConsentSelector)
        {
            dataConsentSelector.Initialize(GetText(LocKeys.OptionUI.dataConsent, "오류 보고 및 통계 수집"), GetDataConsentText(pendingDataConsent), onDataConsentLeft, onDataConsentRight);
            dataConsentSelector.SetCursorBoxUI(cursorBoxUI, inputManager);
        }
        if (null != characterHighlightSelector)
        {
            characterHighlightSelector.Initialize(GetText(LocKeys.OptionUI.characterHighlight, "캐릭터 강조 표시"), GetCharacterHighlightText(_data.characterHighlight), onCharacterHighlightLeft, onCharacterHighlightRight);
            characterHighlightSelector.SetCursorBoxUI(cursorBoxUI, inputManager);
        }
        if (null != characterHighlightColorSelector)
        {
            characterHighlightColorSelector.Initialize(GetText(LocKeys.OptionUI.highlightColor, "강조 색"), GetCharacterHighlightColorText(_data.characterHighlightColor), onCharacterHighlightColorLeft, onCharacterHighlightColorRight);
            characterHighlightColorSelector.SetCursorBoxUI(cursorBoxUI, inputManager);
        }
    }

    private void InitializeSliders()
    {
        SettingsData _data = settings.Current;

        if (null != cameraShakeSlider)
        {
            cameraShakeSlider.Initialize(GetText(LocKeys.OptionUI.cameraShake, "카메라 흔들림"), _data.cameraShake, 0f, 100f, onCameraShakeChanged);
            cameraShakeSlider.SetCursorBoxUI(cursorBoxUI, inputManager);
        }
        if (null != crosshairBrightnessSlider)
        {
            crosshairBrightnessSlider.Initialize(GetText(LocKeys.OptionUI.crosshairBrightness, "캐릭터 조준 인디케이터 밝기"), _data.crosshairBrightness, 0f, 100f, onCrosshairBrightnessChanged);
            crosshairBrightnessSlider.SetCursorBoxUI(cursorBoxUI, inputManager);
        }
        if (null != hapticStrengthSlider)
        {
            hapticStrengthSlider.Initialize(GetText(LocKeys.OptionUI.hapticStrength, "컨트롤러 진동"), _data.hapticStrength, 0f, 100f, onHapticStrengthChanged);
            hapticStrengthSlider.SetCursorBoxUI(cursorBoxUI, inputManager);
        }
        if (null != virtualCursorSensitivitySlider)
        {
            virtualCursorSensitivitySlider.Initialize(GetText(LocKeys.OptionUI.virtualCursorSensitivity, "가상 커서 감도"), _data.virtualCursorSensitivity, 0f, 100f, onVirtualCursorSensitivityChanged);
            virtualCursorSensitivitySlider.SetCursorBoxUI(cursorBoxUI, inputManager);
        }
        if (null != chromaticAberrationSlider)
        {
            chromaticAberrationSlider.Initialize(GetText(LocKeys.OptionUI.chromaticAberration, "색수차 효과"), _data.chromaticAberration, 0f, 100f, onChromaticAberrationChanged);
            chromaticAberrationSlider.SetCursorBoxUI(cursorBoxUI, inputManager);
        }
        if (null != brightnessSlider)
        {
            brightnessSlider.Initialize(GetText(LocKeys.OptionUI.screenBrightness, "화면 명도"), _data.brightness, 0f, 100f, onBrightnessChanged);
            brightnessSlider.SetCursorBoxUI(cursorBoxUI, inputManager);
        }
        if (null != saturationSlider)
        {
            saturationSlider.Initialize(GetText(LocKeys.OptionUI.screenSaturation, "화면 채도"), _data.saturation, 0f, 100f, onSaturationChanged);
            saturationSlider.SetCursorBoxUI(cursorBoxUI, inputManager);
        }
        if (null != bloomSlider)
        {
            bloomSlider.Initialize(GetText(LocKeys.OptionUI.bloom, "블룸 효과"), _data.bloom, 0f, 100f, onBloomChanged);
            bloomSlider.SetCursorBoxUI(cursorBoxUI, inputManager);
        }

        if (null != masterVolumeSlider)
        {
            masterVolumeSlider.Initialize(GetText(LocKeys.OptionUI.masterVolume, "마스터 볼륨"), _data.masterVolume, 0f, 100f, onMasterVolumeChanged);
            masterVolumeSlider.SetCursorBoxUI(cursorBoxUI, inputManager);
        }
        if (null != bgmVolumeSlider)
        {
            bgmVolumeSlider.Initialize(GetText(LocKeys.OptionUI.bGMVolume, "배경음악 볼륨"), _data.bgmVolume, 0f, 100f, onBgmVolumeChanged);
            bgmVolumeSlider.SetCursorBoxUI(cursorBoxUI, inputManager);
        }
        if (null != sfxVolumeSlider)
        {
            sfxVolumeSlider.Initialize(GetText(LocKeys.OptionUI.sFXVolume, "사운드 볼륨"), _data.sfxVolume, 0f, 100f, onSfxVolumeChanged);
            sfxVolumeSlider.SetCursorBoxUI(cursorBoxUI, inputManager);
        }
    }

    private void InitializeControlTab()
    {
        if (null == inputManager) return;

        System.Collections.Generic.IReadOnlyList<ERebindableAction> _actions = inputManager.GetRebindableActions();

        // 1) 키보드/마우스 행 초기화
        if (null != keyBindRowContainer && null != keyBindRowPrefab)
        {
            for (int i = 0; keyBindRows.Count > i; i++)
            {
                if (null != keyBindRows[i]) Destroy(keyBindRows[i].gameObject);
            }
            keyBindRows.Clear();

            UI_CustomScroll _customScroll = keyBindRowContainer.GetComponentInParent<UI_CustomScroll>();

            for (int i = 0; _actions.Count > i; i++)
            {
                ERebindableAction _action = _actions[i];
                UI_OptionKeyBindRow _row = Instantiate(keyBindRowPrefab, keyBindRowContainer);

                string _label = GetActionLabel(_action);
                string _bindingPath = inputManager.GetBindingPath(_action, EInputDeviceType.KeyboardMouse);
                string _displayString = inputManager.GetBindingDisplayString(_action, EInputDeviceType.KeyboardMouse);
                bool _isConflict = inputManager.IsConflicting(_action, EInputDeviceType.KeyboardMouse);

                _row.Initialize(_action, _label, _bindingPath, _displayString, _isConflict,
                                keyIconDatabase, cachedOnRowRebindRequested);
                _row.SetCursorBoxUI(cursorBoxUI, inputManager);
                _row.SetCustomScroll(_customScroll);
                keyBindRows.Add(_row);
            }
        }

        // 2) 게임패드 행 초기화
        if (null != gamepadKeyBindRowContainer && null != gamepadKeyBindRowPrefab)
        {
            for (int i = 0; gamepadKeyBindRows.Count > i; i++)
            {
                if (null != gamepadKeyBindRows[i]) Destroy(gamepadKeyBindRows[i].gameObject);
            }
            gamepadKeyBindRows.Clear();

            UI_CustomScroll _customScroll = gamepadKeyBindRowContainer.GetComponentInParent<UI_CustomScroll>();

            for (int i = 0; _actions.Count > i; i++)
            {
                ERebindableAction _action = _actions[i];
                UI_OptionGamepadKeyBindRow _padRow = Instantiate(gamepadKeyBindRowPrefab, gamepadKeyBindRowContainer);

                string _label = GetActionLabel(_action);
                string _bindingPath = inputManager.GetBindingPath(_action, EInputDeviceType.Gamepad);
                string _displayString = inputManager.GetBindingDisplayString(_action, EInputDeviceType.Gamepad);
                bool _isConflict = inputManager.IsConflicting(_action, EInputDeviceType.Gamepad);
                bool _isRebindable = GamepadDefaultBindings.IsRebindableOnGamepad(_action);

                EGamepadIconSet _iconSet = (null != inputManager) ? inputManager.CurrentGamepadIconSet : EGamepadIconSet.Xbox;
                _padRow.Initialize(_action, _label, _bindingPath, _displayString, _isConflict, _isRebindable,
                                   keyIconDatabase, cachedOnGamepadRowRebindRequested, _iconSet);
                _padRow.SetCursorBoxUI(cursorBoxUI, inputManager);
                _padRow.SetCustomScroll(_customScroll);
                gamepadKeyBindRows.Add(_padRow);
            }
        }

        // 전체 초기화 버튼
        if (null != resetAllBindingsButton)
        {
            resetAllBindingsButton.Initialize(cachedOnResetAllClicked, SoundID.MainButtonHover, SoundID.MainClick);
            resetAllBindingsButton.SetCursorBoxUI(cursorBoxUI, inputManager);
        }

        // 오버레이 숨김
        HideRebindOverlayImmediately();

        RefreshControlTabVisibility();
        SetupOptionNavigation();
    }

    private void RefreshControlTabVisibility(bool? _isGamepadOverride = null)
    {
        bool _isGamepad = _isGamepadOverride ?? (null != inputManager && true == inputManager.IsGamepadMode);

        if (null == keyBindRowContainer && null != tabGroup)
        {
            GameObject _controlPanel = tabGroup.GetTabPanel(3);
            if (null != _controlPanel)
            {
                Transform _km = _controlPanel.transform.Find("ViewRect/KeyMo_Contents");
                if (null != _km) keyBindRowContainer = _km;
            }
        }

        if (null == gamepadKeyBindRowContainer && null != tabGroup)
        {
            GameObject _controlPanel = tabGroup.GetTabPanel(3);
            if (null != _controlPanel)
            {
                Transform _pad = _controlPanel.transform.Find("ViewRect/Pad_Contents");
                if (null != _pad) gamepadKeyBindRowContainer = _pad;
            }
        }

        if (null != keyBindRowContainer)
        {
            keyBindRowContainer.gameObject.SetActive(false == _isGamepad);
        }

        if (null != gamepadKeyBindRowContainer)
        {
            gamepadKeyBindRowContainer.gameObject.SetActive(true == _isGamepad);
        }

        Transform _activeContainer = (true == _isGamepad) ? gamepadKeyBindRowContainer : keyBindRowContainer;
        if (null != _activeContainer)
        {
            UI_CustomScroll _customScroll = _activeContainer.GetComponentInParent<UI_CustomScroll>();
            if (null != _customScroll)
            {
                _customScroll.SetContent(_activeContainer as RectTransform);
            }
        }
    }

    private string GetActionLabel(ERebindableAction _action)
    {
        switch (_action)
        {
            case ERebindableAction.MoveUp:        return GetText(LocKeys.OptionUI.moveUp, "위로 이동");
            case ERebindableAction.MoveDown:      return GetText(LocKeys.OptionUI.moveDown, "아래로 이동");
            case ERebindableAction.MoveLeft:      return GetText(LocKeys.OptionUI.moveLeft, "왼쪽 이동");
            case ERebindableAction.MoveRight:     return GetText(LocKeys.OptionUI.moveRight, "오른쪽 이동");
            case ERebindableAction.Inventory:     return GetText(LocKeys.OptionUI.inventory, "인벤토리");
            case ERebindableAction.Interaction:   return GetText(LocKeys.OptionUI.interaction, "상호작용");
            case ERebindableAction.Attack:        return GetText(LocKeys.OptionUI.attack, "공격");
            case ERebindableAction.Dash:          return GetText(LocKeys.OptionUI.dash, "대시");
            case ERebindableAction.LogSwap:       return GetText(LocKeys.OptionUI.logSwap, "원목 교체");
            default:                              return _action.ToString();
        }
    }

    // 로컬라이징이 필요한 Enum 표기 변환기
    /// <summary>
    /// 언어 이름은 각 언어 자체 표기(한국어/English/日本語 …)를 씁니다. 어느 언어로 UI가 떠 있든
    /// 자기 언어를 찾을 수 있어야 하기 때문이며, 그래서 로컬라이징 데이터의 모든 열에 같은 값이
    /// 들어 있습니다. 값을 바꾸고 싶으면 OptionUI.json만 고치면 됩니다.
    /// 코드에 문자열을 박지 않는 이유는 그래야 폰트 문자셋 생성기가 이 글자들을 수집하기 때문입니다.
    /// </summary>
    // 언어 선택기의 값 텍스트는 폭이 100px뿐이라, 긴 언어명("Español (España)", "Español (Latinoamérica)", "Bahasa Indonesia")은
    // 줄바꿈되어 행 밖으로 벗어난다. 그래서 이 세 언어만 100px 안에 들어오는 설정 화면 전용 키(...Short)를 쓴다.
    // (초기 언어 설정 팝업은 폭이 넉넉해 전체 이름 키를 그대로 쓴다)
    private string GetLanguageText(EOptionLanguage _lang)
    {
        switch (_lang)
        {
            case EOptionLanguage.Korean: return GetText(LocKeys.OptionUI.languageKorean, "한국어");
            case EOptionLanguage.English: return GetText(LocKeys.OptionUI.languageEnglish, "English");
            case EOptionLanguage.ChineseSimplified: return GetText(LocKeys.OptionUI.languageChineseSimplified, "简体中文");
            case EOptionLanguage.ChineseTraditional: return GetText(LocKeys.OptionUI.languageChineseTraditional, "繁體中文");
            case EOptionLanguage.Japanese: return GetText(LocKeys.OptionUI.languageJapanese, "日本語");
            case EOptionLanguage.German: return GetText(LocKeys.OptionUI.languageGerman, "Deutsch");
            case EOptionLanguage.French: return GetText(LocKeys.OptionUI.languageFrench, "Français");
            case EOptionLanguage.Portuguese: return GetText(LocKeys.OptionUI.languagePortuguese, "Português");
            case EOptionLanguage.Spanish: return GetText(LocKeys.OptionUI.languageSpanishShort, "Español");
            case EOptionLanguage.Russian: return GetText(LocKeys.OptionUI.languageRussian, "Русский");
            case EOptionLanguage.Polish: return GetText(LocKeys.OptionUI.languagePolish, "Polski");
            case EOptionLanguage.Turkish: return GetText(LocKeys.OptionUI.languageTurkish, "Türkçe");
            case EOptionLanguage.SpanishLatAm: return GetText(LocKeys.OptionUI.languageSpanishLatAmShort, "Español (LA)");
            case EOptionLanguage.Italian: return GetText(LocKeys.OptionUI.languageItalian, "Italiano");
            case EOptionLanguage.Ukrainian: return GetText(LocKeys.OptionUI.languageUkrainian, "Українська");
            case EOptionLanguage.Czech: return GetText(LocKeys.OptionUI.languageCzech, "Čeština");
            case EOptionLanguage.Indonesian: return GetText(LocKeys.OptionUI.languageIndonesianShort, "Indonesia");
            case EOptionLanguage.Vietnamese: return GetText(LocKeys.OptionUI.languageVietnamese, "Tiếng Việt");
        }
        return _lang.ToString();
    }

    private string GetWindowModeText(EWindowMode _mode)
    {
        switch (_mode)
        {
            case EWindowMode.Windowed: return GetText(LocKeys.OptionUI.windowed, "Windowed");
            case EWindowMode.Fullscreen: return GetText(LocKeys.OptionUI.fullscreen, "Fullscreen");
        }
        return _mode.ToString();
    }

    private string GetOnOffText(EOnOff _state)
    {
        switch (_state)
        {
            case EOnOff.On: return GetText(LocKeys.OptionUI.on, "On");
            case EOnOff.Off: return GetText(LocKeys.OptionUI.off, "Off");
        }
        return _state.ToString();
    }

    private string GetGamepadIconSetShortName(EGamepadIconSet _iconSet)
    {
        switch (_iconSet)
        {
            case EGamepadIconSet.Xbox: return "Xbox";
            case EGamepadIconSet.PlayStation: return "PS";
        }
        return _iconSet.ToString();
    }

    private string GetGamepadIconPreferenceText(EGamepadIconPreference _pref)
    {
        switch (_pref)
        {
            case EGamepadIconPreference.Auto:
                string _autoText = GetText(LocKeys.OptionUI.gamepadIconAuto, "자동");
                // 판별 결과가 "일반"이면 괄호 없이 "자동"만 쓴다. (괄호까지 붙이면 유럽어·베트남어에서 값 칸 100px을 넘는다)
                if (null != inputManager && EGamepadIconSet.Generic != inputManager.DetectedGamepadIconSet)
                {
                    return $"{_autoText} ({GetGamepadIconSetShortName(inputManager.DetectedGamepadIconSet)})";
                }
                return _autoText;
            case EGamepadIconPreference.Xbox: return "Xbox";
            case EGamepadIconPreference.PlayStation: return "PS";
            case EGamepadIconPreference.Generic: return GetText(LocKeys.OptionUI.gamepadIconGeneric, "Generic");
        }
        return _pref.ToString();
    }

    private void RefreshGamepadOptionsVisibility()
    {
        bool _isConnected = (null != inputManager && true == inputManager.IsGamepadConnected);

        if (null != gamepadIconPreferenceSelector)
        {
            gamepadIconPreferenceSelector.gameObject.SetActive(_isConnected);
        }

        if (null != hapticStrengthSlider)
        {
            hapticStrengthSlider.gameObject.SetActive(_isConnected);
        }

        if (null != virtualCursorSensitivitySlider)
        {
            virtualCursorSensitivitySlider.gameObject.SetActive(_isConnected);
        }

        SetupOptionNavigation();
        RefreshCurrentTabScrollbar();
    }

    private void RefreshCurrentTabScrollbar()
    {
        if (null == tabGroup) return;
        GameObject _panel = tabGroup.GetTabPanel(tabGroup.CurrentTabIndex);
        if (null != _panel)
        {
            UI_CustomScroll _scroll = _panel.GetComponentInChildren<UI_CustomScroll>(true);
            if (null != _scroll)
            {
                _scroll.UpdateScrollbarSize();
            }
        }
    }

    private struct OptionRowNav
    {
        public Selectable left;
        public Selectable right;

        public OptionRowNav(Selectable _single)
        {
            left = _single;
            right = _single;
        }

        public OptionRowNav(Selectable _left, Selectable _right)
        {
            left = _left;
            right = _right;
        }

        public bool IsValid => null != left || null != right;
    }

    private void SetupOptionNavigation()
    {
        if (null == tabGroup) return;

        for (int t = 0; tabGroup.TabCount > t; t++)
        {
            SetupTabPanelNav(t);
        }

        SetupBottomButtonsNavigation();
    }

    // 아래 줄의 뒤로 <-> 초기화(컨트롤 탭) <-> 적용. 흐려졌거나 꺼진 버튼은 건너뛴다.
    private void SetupBottomButtonsNavigation()
    {
        if (null == tabGroup) return;

        int _curTab = tabGroup.CurrentTabIndex;
        List<OptionRowNav> _validRows = GetTabValidRows(_curTab);

        Selectable _elementAboveBottom = null;
        Selectable _elementAboveBack = null;
        if (0 < _validRows.Count)
        {
            _elementAboveBottom = _validRows[_validRows.Count - 1].left ?? _validRows[_validRows.Count - 1].right;
            // 두 칸일 때 뒤로 위는 왼쪽 칸 맨 아래 줄이다.
            _elementAboveBack = (true == IsTwoColumnTab(_curTab)) ? _validRows[Mathf.Min(OptionRowsPerColumn, _validRows.Count) - 1].left : _elementAboveBottom;
        }
        else
        {
            _elementAboveBottom = tabGroup.GetTabButton(_curTab);
            _elementAboveBack = _elementAboveBottom;
        }

        bool _isApplyValid = (null != applyButton && true == applyButton.gameObject.activeSelf && true == applyButton.IsInteractable);
        bool _isResetAllValid = (null != resetAllBindingsButton && true == resetAllBindingsButton.gameObject.activeSelf && true == resetAllBindingsButton.IsInteractable);
        bool _isCloseValid = (null != closeButton && true == closeButton.gameObject.activeSelf && true == closeButton.IsInteractable);

        Selectable _tabButton = tabGroup.GetTabButton(_curTab);

        if (true == _isCloseValid)
        {
            Selectable _closeRight = true == _isResetAllValid ? (Selectable)resetAllBindingsButton : (true == _isApplyValid ? (Selectable)applyButton : closeButton);
            SetBottomButtonNavigation(closeButton, _elementAboveBack, _tabButton, closeButton, _closeRight);
        }

        if (true == _isResetAllValid)
        {
            Selectable _resetLeft = true == _isCloseValid ? (Selectable)closeButton : resetAllBindingsButton;
            Selectable _resetRight = true == _isApplyValid ? (Selectable)applyButton : resetAllBindingsButton;
            SetBottomButtonNavigation(resetAllBindingsButton, _elementAboveBottom, _tabButton, _resetLeft, _resetRight);
        }

        if (true == _isApplyValid)
        {
            Selectable _applyLeft = true == _isResetAllValid ? (Selectable)resetAllBindingsButton : (true == _isCloseValid ? (Selectable)closeButton : applyButton);
            SetBottomButtonNavigation(applyButton, _elementAboveBottom, _tabButton, _applyLeft, applyButton);
        }
    }

    private static void SetBottomButtonNavigation(Selectable _button, Selectable _up, Selectable _down, Selectable _left, Selectable _right)
    {
        Navigation _nav = new Navigation();
        _nav.mode = Navigation.Mode.Explicit;
        _nav.selectOnUp = _up;
        _nav.selectOnDown = _down;
        _nav.selectOnLeft = _left;
        _nav.selectOnRight = _right;
        _button.navigation = _nav;
    }

    // 초기화 버튼은 컨트롤 탭에서만 켠다. 이동 코드가 activeSelf로 판단하므로 이동 연결을 잡기 전에 부른다.
    private void RefreshResetAllButtonVisibility()
    {
        if (null == resetAllBindingsButton || null == tabGroup) return;

        resetAllBindingsButton.gameObject.SetActive(3 == tabGroup.CurrentTabIndex);
    }

    private void OnTabGroupChanged(int _index)
    {
        RefreshResetAllButtonVisibility();
        RefreshControlTabVisibility();
        RefitNarrowWidthAfterRowsShown();
        SetupOptionNavigation();
        RefreshShortcutIcons();
        RefreshCurrentTabScrollbar();
        if (null != motion) motion.BeginTabChange(_index, tabShiftDirection);
        if (null != optionPreview)
        {
            // 탭을 넘기면 고른 줄이 없으므로 기본 장면(모닥불)부터 보여 준다.
            previewFocusRow = null;
            optionPreview.SetScene(EOptionPreviewScene.Fire);
            optionPreview.SetEffects(false, false);
            RefreshPreviewVisibility();
        }

        if (null != inputManager && true == inputManager.IsGamepadMode)
        {
            GameObject _selected = EventSystem.current?.currentSelectedGameObject;
            bool _hasValidSelection = (null != _selected && true == _selected.activeInHierarchy && true == _selected.transform.IsChildOf(transform));
            if (false == _hasValidSelection)
            {
                SelectDefaultFocusElement();
            }
        }
    }

    private RectTransform GetContentRoot(GameObject _tabPanel)
    {
        if (null == _tabPanel) return null;

        Transform _gpContents = _tabPanel.transform.Find("ViewRect/GP_Contents");
        if (null != _gpContents) return _gpContents as RectTransform;

        Transform _contents = _tabPanel.transform.Find("ViewRect/Contents");
        if (null != _contents) return _contents as RectTransform;

        VerticalLayoutGroup _vlg = _tabPanel.GetComponentInChildren<VerticalLayoutGroup>(true);
        if (null != _vlg) return _vlg.transform as RectTransform;

        return _tabPanel.transform as RectTransform;
    }

    private List<OptionRowNav> GetTabValidRows(int _tabIndex)
    {
        List<OptionRowNav> _validRows = validRowsBuffer;
        _validRows.Clear();
        if (null == tabGroup) return _validRows;

        // 조작 탭(3)의 경우 키보드마우스 / 게임패드 행 목록을 분기하여 반환
        if (3 == _tabIndex)
        {
            if (null != inputManager && true == inputManager.IsGamepadMode)
            {
                for (int i = 0; gamepadKeyBindRows.Count > i; i++)
                {
                    UI_OptionGamepadKeyBindRow _padRow = gamepadKeyBindRows[i];
                    if (null != _padRow && true == _padRow.gameObject.activeSelf && true == _padRow.IsInteractable)
                    {
                        _validRows.Add(new OptionRowNav(_padRow));
                    }
                }
            }
            else
            {
                for (int i = 0; keyBindRows.Count > i; i++)
                {
                    UI_OptionKeyBindRow _keyRow = keyBindRows[i];
                    if (null == _keyRow || false == _keyRow.gameObject.activeSelf) continue;

                    if (true == _keyRow.IsInteractable)
                    {
                        _validRows.Add(new OptionRowNav(_keyRow));
                    }
                }
            }

            return _validRows;
        }

        GameObject _panel = tabGroup.GetTabPanel(_tabIndex);
        if (null == _panel) return _validRows;

        RectTransform _contentRoot = GetContentRoot(_panel);
        if (null != _contentRoot)
        {
            for (int i = 0; _contentRoot.childCount > i; i++)
            {
                Transform _child = _contentRoot.GetChild(i);
                if (false == _child.gameObject.activeSelf) continue;

                // 1) UI_OptionSelector
                UI_OptionSelector _selector = _child.GetComponent<UI_OptionSelector>();
                if (null != _selector)
                {
                    if (true == _selector.IsInteractable)
                    {
                        _validRows.Add(new OptionRowNav(_selector));
                    }
                    continue;
                }

                // 2) UI_OptionSlider
                UI_OptionSlider _slider = _child.GetComponent<UI_OptionSlider>();
                if (null != _slider)
                {
                    if (true == _slider.IsInteractable)
                    {
                        _validRows.Add(new OptionRowNav(_slider));
                    }
                    continue;
                }

                // 3) UI_OptionKeyBindRow
                UI_OptionKeyBindRow _keyRow = _child.GetComponent<UI_OptionKeyBindRow>();
                if (null != _keyRow)
                {
                    if (true == _keyRow.IsInteractable)
                    {
                        _validRows.Add(new OptionRowNav(_keyRow));
                    }
                    continue;
                }

                // 4) UI_OptionGamepadKeyBindRow
                UI_OptionGamepadKeyBindRow _padRow = _child.GetComponent<UI_OptionGamepadKeyBindRow>();
                if (null != _padRow)
                {
                    if (true == _padRow.IsInteractable)
                    {
                        _validRows.Add(new OptionRowNav(_padRow));
                    }
                    continue;
                }

                // 5) UI_OptionButton
                UI_OptionButton _btn = _child.GetComponent<UI_OptionButton>();
                if (null != _btn)
                {
                    if (true == _btn.IsInteractable)
                    {
                        _validRows.Add(new OptionRowNav(_btn));
                    }
                    continue;
                }

                // 6) 기타 Selectable
                Selectable _sel = _child.GetComponent<Selectable>();
                if (null != _sel && true == _sel.interactable)
                {
                    _validRows.Add(new OptionRowNav(_sel));
                }
            }
        }

        return _validRows;
    }

    private void SetupTabPanelNav(int _tabIndex)
    {
        if (null == tabGroup) return;
        UI_OptionTabButton _tabBtn = tabGroup.GetTabButton(_tabIndex);
        if (null == _tabBtn) return;

        List<OptionRowNav> _validRows = GetTabValidRows(_tabIndex);
        ApplyRowsExplicitNavigation(_tabIndex, _tabBtn, _validRows);
    }

    private void ApplyRowsExplicitNavigation(int _tabIndex, UI_OptionTabButton _tabBtn, List<OptionRowNav> _validRows)
    {
        if (null == _tabBtn) return;

        bool _isApplyValid = (null != applyButton && true == applyButton.gameObject.activeSelf && true == applyButton.IsInteractable);
        bool _isCloseValid = (null != closeButton && true == closeButton.gameObject.activeSelf && true == closeButton.IsInteractable);
        Selectable _bottomEntry = true == _isApplyValid ? (Selectable)applyButton : (true == _isCloseValid ? (Selectable)closeButton : null);

        // 컨트롤 탭의 마지막 줄 아래는 초기화다. 거기서 좌우로 뒤로와 적용에 닿는다.
        if (3 == _tabIndex && null != resetAllBindingsButton && true == resetAllBindingsButton.gameObject.activeSelf && true == resetAllBindingsButton.IsInteractable)
        {
            _bottomEntry = resetAllBindingsButton;
        }

        if (true == IsTwoColumnTab(_tabIndex) && null != _validRows && 0 < _validRows.Count)
        {
            ApplyTwoColumnNavigation(_tabBtn, _validRows, _bottomEntry, (true == _isCloseValid) ? closeButton : null);
        }
        else if (null != _validRows && 0 < _validRows.Count)
        {
            Selectable _firstElement = _validRows[0].left ?? _validRows[0].right;
            Navigation _tabNav = _tabBtn.navigation;
            _tabNav.selectOnUp = _bottomEntry;
            _tabNav.selectOnDown = _firstElement;
            _tabBtn.navigation = _tabNav;

            for (int i = 0; _validRows.Count > i; i++)
            {
                OptionRowNav _cur = _validRows[i];
                Selectable _prevLeft = (0 == i) ? (Selectable)_tabBtn : (_validRows[i - 1].left ?? _validRows[i - 1].right);
                Selectable _prevRight = (0 == i) ? (Selectable)_tabBtn : (_validRows[i - 1].right ?? _validRows[i - 1].left);
                Selectable _nextLeft = (_validRows.Count - 1 == i) ? _bottomEntry : (_validRows[i + 1].left ?? _validRows[i + 1].right);
                Selectable _nextRight = (_validRows.Count - 1 == i) ? _bottomEntry : (_validRows[i + 1].right ?? _validRows[i + 1].left);

                if (null != _cur.left && null != _cur.right && _cur.left != _cur.right)
                {
                    Navigation _leftNav = new Navigation();
                    _leftNav.mode = Navigation.Mode.Explicit;
                    _leftNav.selectOnLeft = _cur.left;
                    _leftNav.selectOnRight = _cur.right;
                    _leftNav.selectOnUp = _prevLeft;
                    _leftNav.selectOnDown = _nextLeft;
                    _cur.left.navigation = _leftNav;

                    Navigation _rightNav = new Navigation();
                    _rightNav.mode = Navigation.Mode.Explicit;
                    _rightNav.selectOnLeft = _cur.left;
                    _rightNav.selectOnRight = _cur.right;
                    _rightNav.selectOnUp = _prevRight;
                    _rightNav.selectOnDown = _nextRight;
                    _cur.right.navigation = _rightNav;
                }
                else
                {
                    Selectable _single = _cur.left ?? _cur.right;
                    if (null != _single)
                    {
                        Navigation _singleNav = new Navigation();
                        _singleNav.mode = Navigation.Mode.Explicit;
                        _singleNav.selectOnLeft = _single;
                        _singleNav.selectOnRight = _single;

                        _singleNav.selectOnUp = _prevLeft;
                        _singleNav.selectOnDown = _nextLeft;
                        _single.navigation = _singleNav;
                    }
                }
            }
        }
        else
        {
            Navigation _tabNav = _tabBtn.navigation;
            _tabNav.selectOnUp = _bottomEntry;
            _tabNav.selectOnDown = _bottomEntry;
            _tabBtn.navigation = _tabNav;
        }
    }

    private bool IsTwoColumnTab(int _tabIndex)
    {
        return 3 == _tabIndex && OptionOneColumnBelow <= appliedFrameWidth;
    }

    // 컨트롤 탭 두 칸. 왼쪽 맨 아래는 뒤로, 오른쪽 맨 아래는 초기화로 내려간다.
    private static void ApplyTwoColumnNavigation(UI_OptionTabButton _tabBtn, List<OptionRowNav> _rows, Selectable _bottomRight, Selectable _bottomLeft)
    {
        int _count = _rows.Count;
        int _leftCount = Mathf.Min(OptionRowsPerColumn, _count);

        Navigation _tabNav = _tabBtn.navigation;
        _tabNav.selectOnUp = _bottomRight;
        _tabNav.selectOnDown = _rows[0].left;
        _tabBtn.navigation = _tabNav;

        for (int i = 0; _count > i; i++)
        {
            Selectable _self = _rows[i].left;
            bool _isLeft = _leftCount > i;
            int _first = (true == _isLeft) ? 0 : _leftCount;
            int _last = (true == _isLeft) ? _leftCount - 1 : _count - 1;

            Navigation _nav = new Navigation();
            _nav.mode = Navigation.Mode.Explicit;
            _nav.selectOnUp = (_first == i) ? _tabBtn : _rows[i - 1].left;
            _nav.selectOnDown = (_last == i) ? ((true == _isLeft && null != _bottomLeft) ? _bottomLeft : _bottomRight) : _rows[i + 1].left;
            _nav.selectOnLeft = (true == _isLeft) ? _self : _rows[i - _leftCount].left;
            _nav.selectOnRight = (true == _isLeft && _count > _leftCount) ? _rows[Mathf.Min(i + _leftCount, _count - 1)].left : _self;
            _self.navigation = _nav;
        }
    }

    // SettingsManager 이벤트 반영
    private void HandleLanguageChanged(EOptionLanguage _lang)
    {
        // 언어 텍스트 재로드 후 UI 갱신
        InitializeSelectors();
        // InitializeSelectors는 창모드와 무관하게 저장 해상도를 표기하므로, Initialize와 같이
        // 바로 이어서 전체화면 표기(모니터 해상도)와 조작 가능 여부를 바로잡는다.
        RefreshResolutionSelector();
        InitializeSliders();
        RefreshControlTabLabels();

        if (null != tabGroup)
        {
            string[] _tabTexts = BuildTabTexts();
            if (null != _tabTexts) tabGroup.RefreshTabTexts(_tabTexts);
        }

        RefreshShortcutIcons();

        // 좁은 화면에서는 제목 칸 폭이 문구에 따라 정해지므로, 창이 열린 채 언어를 바꾸면 다시 맞춘다.
        if (true == gameObject.activeInHierarchy)
        {
            RectTransform _cursorTarget = GetNarrowCursorTarget();
            Vector2 _cursorTargetSize = (null != _cursorTarget) ? _cursorTarget.rect.size : Vector2.zero;
            if (true == FitToVisibleWidth(OptionFrameWidth > appliedFrameWidth))
            {
                SetupOptionNavigation();
                RefreshCurrentTabScrollbar();
                RequestNarrowCursorBoxRefresh(_cursorTarget, _cursorTargetSize);
            }
        }

        if (null != OnLanguageOptionChangedEvent) OnLanguageOptionChangedEvent.Invoke(_lang);
    }

    private void RefreshControlTabLabels()
    {
        if (null == inputManager) return;

        System.Collections.Generic.IReadOnlyList<ERebindableAction> _actions = inputManager.GetRebindableActions();
        for (int i = 0; keyBindRows.Count > i && _actions.Count > i; i++)
        {
            if (null == keyBindRows[i]) continue;
            keyBindRows[i].RefreshLabel(GetActionLabel(_actions[i]));
        }

        for (int i = 0; gamepadKeyBindRows.Count > i && _actions.Count > i; i++)
        {
            if (null == gamepadKeyBindRows[i]) continue;
            gamepadKeyBindRows[i].RefreshLabel(GetActionLabel(_actions[i]));
        }
    }

    private void RefreshShortcutIcons()
    {
        bool _isPad = (null != inputManager && true == inputManager.IsGamepadMode);
        EGamepadIconSet _set = (null != inputManager) ? inputManager.CurrentGamepadIconSet : EGamepadIconSet.Xbox;

        Sprite _yIcon = (null != keyIconDatabase) ? keyIconDatabase.GetIcon("<Gamepad>/buttonNorth", _set) : null;
        Sprite _bIcon = (null != keyIconDatabase) ? keyIconDatabase.GetIcon("<Gamepad>/buttonEast", _set) : null;
        Sprite _xIcon = (null != keyIconDatabase) ? keyIconDatabase.GetIcon("<Gamepad>/buttonWest", _set) : null;

        if (null != closeButton)
        {
            closeButton.SetShortcutIcon(_bIcon, _isPad);
        }

        if (null != applyButton)
        {
            applyButton.SetShortcutIcon(_yIcon, _isPad);
        }
        if (null != resetAllBindingsButton)
        {
            resetAllBindingsButton.SetShortcutIcon(_xIcon, _isPad);
        }
        RefreshResetButtonPosition();
    }

    private void Update()
    {
        if (true == isDeactivatePending)
        {
            isDeactivatePending = false;
            if (null != optionPanelRoot) optionPanelRoot.SetActive(false);
            gameObject.SetActive(false);
            return;
        }

        if (true == isRebindClosing) TickRebindClose();

        // 닫히는 동안에는 '선택이 없으면 첫 항목 고르기'도 하지 않는다.
        if (false == gameObject.activeInHierarchy || false == IsActive || true == isClosing) return;
        RefreshNarrowCursorBox();
        if (null == inputManager || false == inputManager.IsGamepadMode) return;
        if (null != rebindOverlay && true == rebindOverlay.activeSelf) return;
        if (null != warningPopup && true == warningPopup.IsActive) return;

        if (null != EventSystem.current)
        {
            GameObject _selected = EventSystem.current.currentSelectedGameObject;
            if (null == _selected || false == _selected.activeInHierarchy)
            {
                SelectDefaultFocusElement();
            }
        }

        Gamepad _pad = Gamepad.current;
        if (null == _pad) return;

        // Y는 네 탭 모두 적용, X는 컨트롤 탭(초기화 버튼이 켜진 탭)에서 초기화.
        if (_pad.buttonNorth.wasPressedThisFrame)
        {
            if (null != applyButton && true == applyButton.gameObject.activeSelf && true == applyButton.IsInteractable)
            {
                Sound.PlayUI(SoundID.MainClick);
                applyButton.PlayClickFeedback();
                OnApplyClicked();
            }
        }
        else if (_pad.buttonWest.wasPressedThisFrame)
        {
            if (null != resetAllBindingsButton && true == resetAllBindingsButton.gameObject.activeSelf && true == resetAllBindingsButton.IsInteractable)
            {
                Sound.PlayUI(SoundID.MainClick);
                resetAllBindingsButton.PlayClickFeedback();
                OnResetAllClicked();
            }
        }
    }

    private void HandleWindowModeChanged(EWindowMode _mode)
    {
        if (true == isClosing) return;   // 되돌리기 알림. 다음에 열 때 다시 읽는다

        if (null != windowModeSelector) windowModeSelector.UpdateValue(GetWindowModeText(_mode));
        RefreshConfineCursorSelector();
        RefreshResolutionSelector();
    }

    /// <summary>
    /// 커서 가두기 셀렉터의 표기와 조작 가능 여부를 갱신합니다. 전체 화면에서는 효과가 없으므로 해상도 셀렉터처럼 흐리게 막습니다.
    /// 행 이동 목록이 조작 가능 여부를 보므로 SetupOptionNavigation(RefreshResolutionSelector 안)보다 먼저 불러야 합니다.
    /// </summary>
    private void RefreshConfineCursorSelector()
    {
        if (null == confineCursorSelector) return;

        SettingsData _data = settings.Current;
        confineCursorSelector.SetInteractable(EWindowMode.Fullscreen != _data.windowMode);
        confineCursorSelector.UpdateValue(GetOnOffText(_data.confineCursorInWindow));
    }

    // Alt+Enter로 화면의 창 모드가 이미 바뀌었다(SettingsManager가 설정값을 맞춤). 되돌리기 기준(마지막 적용 값)도
    // 같이 옮긴다. 그대로 두면 "저장 안 하고 닫기"·종료 때 되돌리기가 창 모드를 Alt+Enter 이전으로 다시 뒤집는다.
    // 창이 닫혀 있을 때는 다음에 열 때 스냅샷을 새로 뜨므로 옮겨도 영향이 없다.
    private void HandleWindowModeSyncedFromScreen(EWindowMode _mode)
    {
        savedSnapshot = savedSnapshot.WithWindowMode(_mode);
        UpdateApplyButtonState();
    }

    /// <summary>전체화면 여부에 따라 해상도 셀렉터의 조작 가능 여부와 표기를 갱신합니다.</summary>
    private void RefreshResolutionSelector()
    {
        if (null == resolutionSelector) return;

        SettingsData _data = settings.Current;
        bool _isFullscreen = (EWindowMode.Fullscreen == _data.windowMode);

        resolutionSelector.SetInteractable(false == _isFullscreen);

        if (true == _isFullscreen)
        {
            // 전체화면일 때는 모니터 해상도로 강제 표기
            resolutionSelector.UpdateValue(SettingsManager.GetMonitorResolutionLabel());
        }
        else
        {
            // 실제로 적용되는 값을 보여준다. 선택기 순환도 같은 값을 기준으로 돌므로
            // 화면에 보이는 항목과 화살표 조작 결과가 일치한다.
            // 저장된 값 자체는 그대로 남아, 큰 모니터로 돌아가면 원래 설정이 복원된다.
            resolutionSelector.UpdateValue(SettingsManager.GetResolutionLabel(settings.EffectiveResolution));
        }

        SetupOptionNavigation();
    }

    // 명시적 델리게이트 바인딩 메서드들 (GC 할당 방지)
    // CycleLanguage가 적용과 저장까지 직접 처리한다. 여기서 CommitChanges를 부르면
    // 아직 적용을 누르지 않은 해상도·창모드 변경분까지 같이 확정되어 화면이 튄다.
    // 언어도 적용 대상이라, 적용하지 않고 닫으면 원래 언어로 되돌린다.
    private void OnLanguageLeft() { settings.CycleLanguage(-1); UpdateApplyButtonState(); }
    private void OnLanguageRight() { settings.CycleLanguage(1); UpdateApplyButtonState(); }

    // 표기 규칙(전체화면 강제 표기, 표시 불가 해상도 강등)이 한 곳에만 있도록 갱신을 위임한다.
    private void OnResolutionLeft()
    {
        settings.CycleResolution(-1);
        RefreshResolutionSelector();
        UpdateApplyButtonState();
    }

    private void OnResolutionRight()
    {
        settings.CycleResolution(1);
        RefreshResolutionSelector();
        UpdateApplyButtonState();
    }

    private void OnWindowModeLeft() { settings.CycleWindowMode(-1); UpdateApplyButtonState(); }
    private void OnWindowModeRight() { settings.CycleWindowMode(1); UpdateApplyButtonState(); }

    private void OnPauseLeft()
    {
        settings.CyclePauseOnUnfocus(-1);
        if (null != pauseOnUnfocusSelector) pauseOnUnfocusSelector.UpdateValue(GetOnOffText(settings.Current.pauseOnUnfocus));
        UpdateApplyButtonState();
    }

    private void OnPauseRight()
    {
        settings.CyclePauseOnUnfocus(1);
        if (null != pauseOnUnfocusSelector) pauseOnUnfocusSelector.UpdateValue(GetOnOffText(settings.Current.pauseOnUnfocus));
        UpdateApplyButtonState();
    }

    private void OnConfineCursorLeft()
    {
        settings.CycleConfineCursorInWindow(-1);
        if (null != confineCursorSelector) confineCursorSelector.UpdateValue(GetOnOffText(settings.Current.confineCursorInWindow));
        UpdateApplyButtonState();
    }

    private void OnConfineCursorRight()
    {
        settings.CycleConfineCursorInWindow(1);
        if (null != confineCursorSelector) confineCursorSelector.UpdateValue(GetOnOffText(settings.Current.confineCursorInWindow));
        UpdateApplyButtonState();
    }

    /// <summary>
    /// 동의 상태의 표기 문자열입니다. NotAsked는 옵션 창에 도달할 무렵이면 이미 최초 팝업에서
    /// 해소되어 있어야 하지만, 팝업을 건너뛴 경로(팝업 참조 누락 등)가 생기더라도 화면이
    /// 비어 보이지 않도록 "동의 안 함"과 같게 표기합니다. 실제 동작도 그와 같으므로
    /// 표기와 동작이 어긋나지 않습니다.
    /// </summary>
    private string GetDataConsentText(EDataConsent _consent)
    {
        if (EDataConsent.Granted == _consent)
        {
            return GetText(LocKeys.OptionUI.dataConsentGranted, "동의함");
        }
        return GetText(LocKeys.OptionUI.dataConsentDeclined, "동의 안 함");
    }

    /// <summary>
    /// 데이터 수집 동의를 바꿉니다.
    /// 즉각 반영하지 않고, 다른 설정들처럼 유저가 '적용' 버튼을 누를 때 반영되도록 변경 사항을 대기시킵니다.
    ///
    /// 고를 수 있는 값이 동의/거부 둘뿐이라 좌우 방향은 결과가 같습니다. 그래서 _delta는 쓰지 않습니다.
    ///
    /// 아직 묻지 않은 상태(NotAsked)에서 첫 입력은 반드시 거부 쪽으로 갑니다.
    /// 무심코 누른 것이 동의가 되면 안 되기 때문이며, SettingsManager.CycleDataConsent에
    /// 적힌 것과 같은 규칙입니다. 두 곳의 규칙이 갈리지 않도록 여기서도 그대로 지킵니다.
    ///
    /// 그 결과 NotAsked에서 화살표를 처음 누르면 표기("동의 안 함")는 그대로인데 '적용'만 켜집니다.
    /// 알고 두는 것입니다. 옵션 창에 도달할 무렵이면 최초 팝업에서 이미 동의/거부가 정해져 있어
    /// (UIView_MainMenu가 NotAsked일 때 팝업을 강제합니다) 정상 경로에서는 나오지 않는 상태이고,
    /// 이걸 없애자고 첫 입력 방향을 동의 쪽으로 돌리는 것은 기본값을 바꾸는 일이라 하지 않습니다.
    /// </summary>
    private void ApplyDataConsentCycle(int _delta)
    {
        EDataConsent _next = (EDataConsent.Granted == pendingDataConsent)
            ? EDataConsent.Declined
            : EDataConsent.Granted;

        if (EDataConsent.NotAsked == pendingDataConsent) _next = EDataConsent.Declined;
        pendingDataConsent = _next;

        if (null != dataConsentSelector)
        {
            dataConsentSelector.UpdateValue(GetDataConsentText(pendingDataConsent));
        }
        UpdateApplyButtonState();
    }

    private void OnDataConsentLeft()
    {
        ApplyDataConsentCycle(-1);
    }

    private void OnDataConsentRight()
    {
        ApplyDataConsentCycle(1);
    }

    private string GetCharacterHighlightText(ECharacterHighlight _value)
    {
        switch (_value)
        {
            case ECharacterHighlight.Outline: return GetText(LocKeys.OptionUI.characterHighlightOutline, "윤곽선");
            case ECharacterHighlight.Silhouette: return GetText(LocKeys.OptionUI.characterHighlightSilhouette, "실루엣");
            case ECharacterHighlight.OutlineAndSilhouette: return GetText(LocKeys.OptionUI.characterHighlightOutlineAndSilhouette, "윤곽선+실루엣");
        }
        return GetOnOffText(EOnOff.Off);
    }

    // 고르는 즉시 캐릭터에 보인다(SettingsManager가 그래픽 설정을 알린다). 저장은 '적용'에서 하고,
    // 적용하지 않고 닫으면 스냅샷 복원이 원래 값으로 되돌린다. (조준 인디케이터 밝기와 같은 방식)
    private void OnCharacterHighlightLeft()
    {
        settings.CycleCharacterHighlight(-1);
        if (null != characterHighlightSelector) characterHighlightSelector.UpdateValue(GetCharacterHighlightText(settings.Current.characterHighlight));
        UpdateApplyButtonState();
    }

    private void OnCharacterHighlightRight()
    {
        settings.CycleCharacterHighlight(1);
        if (null != characterHighlightSelector) characterHighlightSelector.UpdateValue(GetCharacterHighlightText(settings.Current.characterHighlight));
        UpdateApplyButtonState();
    }

    private string GetCharacterHighlightColorText(ECharacterHighlightColor _value)
    {
        switch (_value)
        {
            case ECharacterHighlightColor.Yellow: return GetText(LocKeys.OptionUI.highlightColorYellow, "노란색");
            case ECharacterHighlightColor.Cyan: return GetText(LocKeys.OptionUI.highlightColorCyan, "하늘색");
            case ECharacterHighlightColor.Pink: return GetText(LocKeys.OptionUI.highlightColorPink, "분홍색");
            case ECharacterHighlightColor.Lime: return GetText(LocKeys.OptionUI.highlightColorLime, "연두색");
        }
        return GetText(LocKeys.OptionUI.highlightColorWhite, "흰색");
    }

    // 강조 표시와 같이 고르는 즉시 캐릭터에 보이고, 저장은 '적용'에서, 적용 없이 닫으면 되돌린다.
    private void OnCharacterHighlightColorLeft()
    {
        settings.CycleCharacterHighlightColor(-1);
        if (null != characterHighlightColorSelector) characterHighlightColorSelector.UpdateValue(GetCharacterHighlightColorText(settings.Current.characterHighlightColor));
        UpdateApplyButtonState();
    }

    private void OnCharacterHighlightColorRight()
    {
        settings.CycleCharacterHighlightColor(1);
        if (null != characterHighlightColorSelector) characterHighlightColorSelector.UpdateValue(GetCharacterHighlightColorText(settings.Current.characterHighlightColor));
        UpdateApplyButtonState();
    }

    private void OnGamepadIconPreferenceLeft()
    {
        settings.CycleGamepadIconPreference(-1);
        if (null != gamepadIconPreferenceSelector)
        {
            gamepadIconPreferenceSelector.UpdateValue(GetGamepadIconPreferenceText(settings.Current.gamepadIconPreference));
        }
        RefreshKeyBindRows();
        UpdateApplyButtonState();
    }

    private void OnGamepadIconPreferenceRight()
    {
        settings.CycleGamepadIconPreference(1);
        if (null != gamepadIconPreferenceSelector)
        {
            gamepadIconPreferenceSelector.UpdateValue(GetGamepadIconPreferenceText(settings.Current.gamepadIconPreference));
        }
        RefreshKeyBindRows();
        UpdateApplyButtonState();
    }

    private void OnHapticStrengthChanged(float _val)
    {
        settings.SetHapticStrength(_val);
        PlayHapticPreview(_val);
        UpdateApplyButtonState();
    }

    private void OnVirtualCursorSensitivityChanged(float _val)
    {
        settings.SetVirtualCursorSensitivity(_val);
        UpdateApplyButtonState();
    }

    private void OnGamepadConnectionChanged(bool _isConnected)
    {
        RefreshGamepadOptionsVisibility();
        RefitNarrowWidthAfterRowsShown();
    }

    private void OnCameraShakeChanged(float _val) { settings.SetCameraShake(_val); UpdateApplyButtonState(); }

    // 밝기는 숫자로 가늠이 안 되므로 조작하는 동안 인디케이터에 바로 비춘다. 저장은 '적용'에서 하고,
    // 적용하지 않고 닫으면 스냅샷 복원이 원래 값으로 되돌린다. (진동 세기·커서 감도와 같은 방식)
    private void OnCrosshairBrightnessChanged(float _val)
    {
        settings.SetCrosshairBrightness(_val);
        settings.ApplyGraphicsSettingsLive();
        UpdateApplyButtonState();
    }

    // 화면 효과와 볼륨은 조작 즉시 화면·소리에 반영한다. 저장은 '적용'에서 하고,
    // 적용하지 않고 닫으면 스냅샷 복원이 원래 값으로 되돌린다.
    private void OnChromaticAberrationChanged(float _val)
    {
        settings.SetChromaticAberration(_val);
        settings.ApplyGraphicsSettingsLive();
        UpdateApplyButtonState();
    }

    private void OnBrightnessChanged(float _val)
    {
        settings.SetBrightness(_val);
        settings.ApplyGraphicsSettingsLive();
        UpdateApplyButtonState();
    }

    private void OnSaturationChanged(float _val)
    {
        settings.SetSaturation(_val);
        settings.ApplyGraphicsSettingsLive();
        UpdateApplyButtonState();
    }

    private void OnBloomChanged(float _val)
    {
        settings.SetBloom(_val);
        settings.ApplyGraphicsSettingsLive();
        UpdateApplyButtonState();
    }

    private void OnMasterVolumeChanged(float _val)
    {
        settings.SetMasterVolume(_val);
        settings.ApplyAudioSettingsLive();
        UpdateApplyButtonState();
    }

    private void OnBgmVolumeChanged(float _val)
    {
        settings.SetBgmVolume(_val);
        settings.ApplyAudioSettingsLive();
        UpdateApplyButtonState();
    }

    private void OnSfxVolumeChanged(float _val)
    {
        settings.SetSfxVolume(_val);
        settings.ApplyAudioSettingsLive();
        PlaySfxVolumePreview(_val);
        UpdateApplyButtonState();
    }

    // 효과음은 BGM과 달리 조작하는 동안 계속 울리는 소리가 없어서, 슬라이더를 움직여도 지금
    // 몇 %인지 귀로 알 수 없다. 그래서 화면에 표시되는 정수(%) 눈금이 바뀔 때마다 짧게 재생해
    // 유저가 바로 체감하게 한다. 옵션 창이 열려 있는 동안에도 ESC와 동일하게 일시정지 음소거가
    // 유지되므로(SetAudioPreviewMode 참고), 이 미리듣기만은 예외로 들려야 해서 UI 그룹으로 우회
    // 재생한다(bypassDucking: true) - 그 외 게임플레이 SFX/Ambience는 계속 음소거된 채로 남는다.
    private void PlaySfxVolumePreview(float _val)
    {
        int _tick = Mathf.RoundToInt(_val);
        if (_tick == lastSfxPreviewTick) return;

        float _now = Time.unscaledTime;
        if (SfxPreviewInterval > _now - lastSfxPreviewTime) return;

        lastSfxPreviewTick = _tick;
        lastSfxPreviewTime = _now;
        Sound.PlayUI(sfxVolumePreviewSound, bypassDucking: true);
    }

    private void PlayHapticPreview(float _val)
    {
        if (null == inputManager || false == inputManager.IsGamepadConnected) return;

        int _tick = Mathf.RoundToInt(_val);
        if (_tick == lastHapticPreviewTick) return;

        float _now = Time.unscaledTime;
        if (HapticPreviewInterval > _now - lastHapticPreviewTime) return;

        lastHapticPreviewTick = _tick;
        lastHapticPreviewTime = _now;

        if (0f < _val)
        {
            inputManager.Haptics.Play(0.8f, 0.4f, 0.12f);
        }
        else
        {
            inputManager.Haptics.Stop();
        }
    }

    private void RefreshKeyBindRows()
    {
        if (null == inputManager) return;

        System.Collections.Generic.IReadOnlyList<ERebindableAction> _actions = inputManager.GetRebindableActions();

        // 1) 키보드/마우스 행 갱신
        for (int i = 0; keyBindRows.Count > i && _actions.Count > i; i++)
        {
            if (null == keyBindRows[i]) continue;

            string _bindingPath = inputManager.GetBindingPath(_actions[i], EInputDeviceType.KeyboardMouse);
            string _displayString = inputManager.GetBindingDisplayString(_actions[i], EInputDeviceType.KeyboardMouse);
            bool _isConflict = inputManager.IsConflicting(_actions[i], EInputDeviceType.KeyboardMouse);
            keyBindRows[i].Refresh(_bindingPath, _displayString, _isConflict);
        }

        // 2) 게임패드 행 갱신
        for (int i = 0; gamepadKeyBindRows.Count > i && _actions.Count > i; i++)
        {
            if (null == gamepadKeyBindRows[i]) continue;

            string _bindingPath = inputManager.GetBindingPath(_actions[i], EInputDeviceType.Gamepad);
            string _displayString = inputManager.GetBindingDisplayString(_actions[i], EInputDeviceType.Gamepad);
            bool _isConflict = inputManager.IsConflicting(_actions[i], EInputDeviceType.Gamepad);
            bool _isRebindable = GamepadDefaultBindings.IsRebindableOnGamepad(_actions[i]);
            EGamepadIconSet _iconSet = (null != inputManager) ? inputManager.CurrentGamepadIconSet : EGamepadIconSet.Xbox;
            gamepadKeyBindRows[i].Refresh(_bindingPath, _displayString, _isConflict, _isRebindable, _iconSet);
        }

        SetupOptionNavigation();
    }

    private void OnRowRebindRequested(ERebindableAction _action)
    {
        if (null == inputManager || true == inputManager.IsRebinding) return;

        lastRebindingAction = _action;
        lastRebindingDevice = EInputDeviceType.KeyboardMouse;
        lastRebindingOldPath = inputManager.GetBindingPath(_action, EInputDeviceType.KeyboardMouse);

        string _prompt = GetText(LocKeys.OptionUI.pressKeyPrompt, "변경할 키를 입력하세요.\n(ESC: 취소)");
        PlayRebindOpenProduction(_prompt);

        inputManager.StartRebind(_action, EInputDeviceType.KeyboardMouse, OnRebindFinished);
    }

    private void OnGamepadRowRebindRequested(ERebindableAction _action)
    {
        if (null == inputManager || true == inputManager.IsRebinding) return;
        if (false == GamepadDefaultBindings.IsRebindableOnGamepad(_action)) return;

        lastRebindingAction = _action;
        lastRebindingDevice = EInputDeviceType.Gamepad;
        lastRebindingOldPath = inputManager.GetBindingPath(_action, EInputDeviceType.Gamepad);

        string _prompt = GetText(LocKeys.OptionUI.pressGamepadPrompt, "변경할 패드 버튼을 입력하세요.");
        PlayRebindOpenProduction(_prompt);

        if (null != rebindCoroutine)
        {
            StopCoroutine(rebindCoroutine);
        }
        rebindCoroutine = StartCoroutine(CoStartGamepadRebind(_action));
    }

    private IEnumerator CoStartGamepadRebind(ERebindableAction _action)
    {
        // 1) 행 선택을 위해 누른 Submit 버튼(A 버튼 / South)이 완전히 떼어질 때까지 대기
        while (null != inputManager && true == inputManager.IsGamepadUIConfirmHeld)
        {
            yield return null;
        }

        // 2) 바운스 방지용 추가 2프레임 대기 (Input System 내부 버퍼 잔여 이벤트 플러시)
        yield return null;
        yield return null;

        if (null != inputManager)
        {
            lastRebindingAction = _action;
            lastRebindingDevice = EInputDeviceType.Gamepad;
            lastRebindingOldPath = inputManager.GetBindingPath(_action, EInputDeviceType.Gamepad);

            inputManager.StartRebind(_action, EInputDeviceType.Gamepad, OnRebindFinished);
        }
    }

    private void OnRebindFinished(ERebindResult _result, ERebindableAction? _conflict)
    {
        if (null != rebindCoroutine)
        {
            StopCoroutine(rebindCoroutine);
            rebindCoroutine = null;
        }

        // 중복 충돌 발생 시 기존 키와 새로 입력한 키를 서로 맞바꿈(스왑)
        if (ERebindResult.Duplicate == _result && true == _conflict.HasValue)
        {
            SwapConflictingBinding(_conflict.Value);
        }

        // 지정에 쓴 버튼을 뗄 때까지 안내판을 남겨 뒤의 줄이 다시 눌리지 않게 한다.
        if (ERebindResult.Success == _result || ERebindResult.Duplicate == _result)
        {
            rebindReleaseControl = FindLastReboundControl();
        }

        // 오버레이 닫기 연출 재생
        PlayRebindCloseProduction();

        // 되돌릴 수 없는 상태면 예전처럼 바꾸는 즉시 저장한다. 평소에는 '적용'에서 저장한다.
        if (false == isKeyRecordActive) CommitKeyBindingsIfResolved();

        RefreshKeyBindRows();
    }

    // 장치가 여러 개일 수 있어 지금 쓰는 장치에서 찾는다.
    private ButtonControl FindLastReboundControl()
    {
        if (null == inputManager) return null;

        string _path = inputManager.GetBindingPath(lastRebindingAction, lastRebindingDevice);
        if (true == string.IsNullOrEmpty(_path)) return null;

        InputDevice _inputDevice;
        if (EInputDeviceType.Gamepad == lastRebindingDevice) _inputDevice = Gamepad.current;
        else if (true == _path.StartsWith("<Mouse>", StringComparison.Ordinal)) _inputDevice = Mouse.current;
        else _inputDevice = Keyboard.current;

        if (null == _inputDevice) return null;
        return InputControlPath.TryFindControl(_inputDevice, _path) as ButtonControl;
    }

    private void SwapConflictingBinding(ERebindableAction _conflictAction)
    {
        if (null == inputManager || null == inputManager.inputReader) return;

        if (true == TryGetBindingTarget(_conflictAction, lastRebindingDevice, out InputAction _conflictInputAction, out int _conflictBindingIndex))
        {
            if (false == string.IsNullOrEmpty(lastRebindingOldPath))
            {
                _conflictInputAction.ApplyBindingOverride(_conflictBindingIndex, lastRebindingOldPath);
            }
            else
            {
                _conflictInputAction.RemoveBindingOverride(_conflictBindingIndex);
            }

            NotifyKeyBindingsChanged();
        }
    }

    private bool TryGetBindingTarget(
        ERebindableAction _action,
        EInputDeviceType _device,
        out InputAction _inputAction,
        out int _bindingIndex)
    {
        EnsureInputReaderReflection();

        if (null != tryGetBindingTargetDelegate)
        {
            return tryGetBindingTargetDelegate(_action, _device, out _inputAction, out _bindingIndex);
        }

        if (null != tryGetBindingTargetMethod && null != inputManager && null != inputManager.inputReader)
        {
            tryGetBindingTargetArgs[0] = _action;
            tryGetBindingTargetArgs[1] = _device;
            tryGetBindingTargetArgs[2] = null;
            tryGetBindingTargetArgs[3] = null;

            bool _result = (bool)tryGetBindingTargetMethod.Invoke(inputManager.inputReader, tryGetBindingTargetArgs);
            _inputAction = (InputAction)tryGetBindingTargetArgs[2];
            _bindingIndex = (int)tryGetBindingTargetArgs[3];
            return _result;
        }

        _inputAction = null;
        _bindingIndex = -1;
        return false;
    }

    private void EnsureInputReaderReflection()
    {
        if (null != tryGetBindingTargetDelegate || null != tryGetBindingTargetMethod) return;
        if (null == inputManager || null == inputManager.inputReader) return;

        try
        {
            MethodInfo _method = typeof(InputReader).GetMethod(
                "TryGetBindingTarget",
                BindingFlags.Instance | BindingFlags.NonPublic);

            if (null != _method)
            {
                tryGetBindingTargetMethod = _method;
                try
                {
                    tryGetBindingTargetDelegate = (TryGetBindingTargetDelegate)Delegate.CreateDelegate(
                        typeof(TryGetBindingTargetDelegate),
                        inputManager.inputReader,
                        _method);
                }
                catch
                {
                    tryGetBindingTargetDelegate = null;
                }
            }
        }
        catch (Exception _ex)
        {
            Debug.LogWarning($"[UI_Option] EnsureInputReaderReflection failed: {_ex.Message}");
        }

        if (null == keyBindingsChangedEventField)
        {
            try
            {
                keyBindingsChangedEventField = typeof(InputReader).GetField(
                    "KeyBindingsChangedEvent",
                    BindingFlags.Instance | BindingFlags.NonPublic);
            }
            catch (Exception _ex)
            {
                Debug.LogWarning($"[UI_Option] KeyBindingsChangedEvent reflection failed: {_ex.Message}");
            }
        }
    }

    private void NotifyKeyBindingsChanged()
    {
        if (null != keyBindingsChangedEventField && null != inputManager && null != inputManager.inputReader)
        {
            Action _handler = keyBindingsChangedEventField.GetValue(inputManager.inputReader) as Action;
            _handler?.Invoke();
        }
    }

    private void CancelRebindOverlay()
    {
        if (null != rebindCoroutine)
        {
            StopCoroutine(rebindCoroutine);
            rebindCoroutine = null;
        }

        if (null != inputManager && true == inputManager.IsRebinding)
        {
            inputManager.CancelRebind();
        }

        PlayRebindCloseProduction();
    }

    /// <summary>
    /// 입력 대기 안내판이 열려 있는 상태인지입니다. 닫기 연출이 시작되면 interactable이 꺼지므로
    /// 등장/퇴장 효과음이 중복 호출(취소 콜백이 닫기를 두 번 부르는 경우 등)되어도 한 번만 재생하는 기준으로 씁니다.
    /// </summary>
    private bool IsRebindOverlayOpen()
    {
        if (null == rebindOverlay || false == rebindOverlay.activeSelf || true == isRebindClosing) return false;

        return null == rebindOverlayCanvasGroup || true == rebindOverlayCanvasGroup.interactable;
    }

    private void PlayRebindOpenProduction(string _promptText)
    {
        EnsureRebindComponents();

        if (false == IsRebindOverlayOpen())
        {
            Sound.PlayUI(SoundID.ResultUIOpen);
        }

        if (null != rebindOverlayText)
        {
            rebindOverlayText.text = _promptText;
        }

        ResetRebindCloseState();

        if (null != rebindOverlay)
        {
            rebindOverlay.SetActive(true);
            SetRebindNavigationBlocked(true);
        }

        KillRebindSequence();

        if (null != rebindOverlayCanvasGroup)
        {
            rebindOverlayCanvasGroup.interactable = true;
            rebindOverlayCanvasGroup.blocksRaycasts = true;
            rebindOverlayCanvasGroup.alpha = 0f;
        }

        if (null != rebindWindowRoot)
        {
            rebindWindowRoot.anchoredPosition = originalRebindRootAnchoredPosition + new Vector2(0f, -rebindSlideOffset);
        }

        if (null != rebindDimCanvasGroup)
        {
            rebindDimCanvasGroup.alpha = 0f;
        }

        rebindSequence = DOTween.Sequence().SetUpdate(true);

        if (null != rebindOverlayCanvasGroup)
        {
            rebindSequence.Join(rebindOverlayCanvasGroup.DOFade(1f, rebindAnimationDuration).SetEase(rebindOpenEase));
        }

        if (null != rebindWindowRoot)
        {
            rebindSequence.Join(rebindWindowRoot.DOAnchorPosY(originalRebindRootAnchoredPosition.y, rebindAnimationDuration).SetEase(rebindOpenEase));
        }

        if (null != rebindDimCanvasGroup)
        {
            rebindSequence.Join(rebindDimCanvasGroup.DOFade(rebindDimTargetAlpha, rebindDimAnimationDuration));
        }
    }

    private void PlayRebindCloseProduction()
    {
        // 옵션이 닫히는 중이면 ForceHide가 소리 없이 바로 끈다. 이미 닫는 중이면 연출을 다시 시작하지 않는다.
        if (true == isClosing || true == isRebindClosing) return;

        EnsureRebindComponents();
        if (null == rebindOverlay || false == rebindOverlay.activeSelf) return;

        if (true == IsRebindOverlayOpen())
        {
            Sound.PlayUI(SoundID.ResultUIClose);
        }

        KillRebindSequence();
        isRebindClosing = true;
        rebindReleasedFrame = -1;

        if (null == rebindOverlayCanvasGroup || null == rebindWindowRoot)
        {
            if (null != rebindOverlayCanvasGroup)
            {
                rebindOverlayCanvasGroup.alpha = 0f;
                rebindOverlayCanvasGroup.interactable = false;
            }
            isRebindCloseAnimationDone = true;
            return;
        }

        // 투명해진 뒤에도 창을 끄기 전까지는 클릭을 막는다.
        rebindOverlayCanvasGroup.interactable = false;
        rebindOverlayCanvasGroup.blocksRaycasts = true;

        rebindSequence = DOTween.Sequence().SetUpdate(true);

        float _targetY = originalRebindRootAnchoredPosition.y - rebindSlideOffset;

        rebindSequence.Join(rebindOverlayCanvasGroup.DOFade(0f, rebindAnimationDuration).SetEase(rebindCloseEase));
        rebindSequence.Join(rebindWindowRoot.DOAnchorPosY(_targetY, rebindAnimationDuration).SetEase(rebindCloseEase));

        if (null != rebindDimCanvasGroup)
        {
            rebindSequence.Join(rebindDimCanvasGroup.DOFade(0f, rebindDimAnimationDuration).SetEase(rebindCloseEase));
        }

        if (null != cachedOnRebindCloseComplete)
        {
            rebindSequence.OnComplete(cachedOnRebindCloseComplete);
        }
    }

    private void HandleRebindCloseComplete()
    {
        isRebindCloseAnimationDone = true;
        rebindSequence = null;
    }

    // 닫기 연출이 끝나고, 지정에 쓴 버튼을 뗀 뒤 2프레임이 지나야 창을 끈다.
    private void TickRebindClose()
    {
        if (null != rebindReleaseControl
            && true == rebindReleaseControl.device.added
            && true == rebindReleaseControl.isPressed)
        {
            rebindReleasedFrame = -1;
            return;
        }

        if (0 > rebindReleasedFrame) rebindReleasedFrame = Time.frameCount;

        if (false == isRebindCloseAnimationDone || RebindReleaseGraceFrames > Time.frameCount - rebindReleasedFrame) return;

        HideRebindOverlayImmediately();
    }

    private void HideRebindOverlayImmediately()
    {
        KillRebindSequence();
        if (null != rebindOverlay) rebindOverlay.SetActive(false);
        ResetRebindCloseState();
        SetRebindNavigationBlocked(false);
    }

    private void ResetRebindCloseState()
    {
        isRebindClosing = false;
        isRebindCloseAnimationDone = false;
        rebindReleaseControl = null;
        rebindReleasedFrame = -1;
    }

    // 안내판이 떠 있는 동안 뒤의 UI가 패드·키보드로 눌리지 않게 막는다. 되돌리지 못하면 게임 전체의 이동이 죽는다.
    private void SetRebindNavigationBlocked(bool _isBlocked)
    {
        if (_isBlocked == isRebindNavigationBlocked) return;

        if (true == _isBlocked)
        {
            if (null == EventSystem.current) return;

            navigationBlockedEventSystem = EventSystem.current;
            previousSendNavigationEvents = navigationBlockedEventSystem.sendNavigationEvents;
            navigationBlockedEventSystem.sendNavigationEvents = false;
        }
        else
        {
            if (null != navigationBlockedEventSystem)
            {
                navigationBlockedEventSystem.sendNavigationEvents = previousSendNavigationEvents;
            }
            navigationBlockedEventSystem = null;
        }

        isRebindNavigationBlocked = _isBlocked;
    }

    // 밖에서 꺼지면 Update가 멈춰 창을 마무리할 수 없다. 꺼지는 중에는 SetActive를 부르지 않고
    // 입력만 바로 풀며, 남은 창은 다시 켜졌을 때 Update가 끈다.
    private void ReleaseRebindOverlayOnDisable()
    {
        SetRebindNavigationBlocked(false);
        if (null == rebindOverlay || false == rebindOverlay.activeSelf) return;

        if (null != rebindCoroutine)
        {
            StopCoroutine(rebindCoroutine);
            rebindCoroutine = null;
        }
        if (null != inputManager) inputManager.CancelRebindSilently();
        KillRebindSequence();

        if (null != rebindOverlayCanvasGroup)
        {
            rebindOverlayCanvasGroup.alpha = 0f;
            rebindOverlayCanvasGroup.interactable = false;
            rebindOverlayCanvasGroup.blocksRaycasts = false;
        }

        ResetRebindCloseState();
        isRebindClosing = true;
        isRebindCloseAnimationDone = true;
    }

    private void KillRebindSequence()
    {
        if (null != rebindSequence && true == rebindSequence.IsActive())
        {
            rebindSequence.Kill();
            rebindSequence = null;
        }
    }

    // 저장 전이라 뒤로가기로 되돌릴 수 있으므로 확인 창 없이 바로 기본값을 보여 준다.
    private void OnResetAllClicked()
    {
        if (null == inputManager) return;

        inputManager.ResetAllBindings();
        if (null != motion) motion.PlayReset();

        if (false == isKeyRecordActive) CommitKeyBindingsIfResolved();
    }

    /// <summary>
    /// 중복이 남아 있지 않을 때만 키 바인딩을 파일에 기록합니다. 기록을 요청했으면 true입니다.
    ///
    /// 중복이 남는 것은 정상 경로가 아닙니다. 리바인딩에서 충돌이 나면 SwapConflictingBinding이
    /// 기존 키와 맞바꿔 해소하게 되어 있어서, 여기까지 중복이 남아 왔다면 그 스왑이 실패한 것입니다.
    /// 원인을 추적할 수 있도록 경고를 남깁니다.
    /// </summary>
    private bool CommitKeyBindingsIfResolved()
    {
        if (null == inputManager) return false;

        if (true == inputManager.HasAnyConflict())
        {
            Debug.LogWarning("[UI_Option] 키 중복이 남아 있어 바인딩을 저장하지 않았습니다.");
            return false;
        }

        return inputManager.CommitEditSession();
    }

    // 키 되돌리기에 필요한 InputReader 내부 함수와 알림 필드를 모두 찾았는지.
    private bool CanRevertKeyBindings()
    {
        if (null == inputManager || null == inputManager.inputReader) return false;

        EnsureInputReaderReflection();

        return (null != tryGetBindingTargetDelegate || null != tryGetBindingTargetMethod)
            && null != keyBindingsChangedEventField;
    }

    // 지금 키를 비교·되돌리기 기준으로 적어 둔다. 배열은 처음 한 번만 만든다.
    private void CaptureKeyBindings()
    {
        isKeyBindingDirty = false;
        isKeyRecordActive = false;

        if (null == inputManager) return;

        if (false == CanRevertKeyBindings())
        {
            Debug.LogWarning("[UI_Option] 키를 되돌리는 내부 함수를 찾지 못해, 키 변경은 바꾸는 즉시 저장합니다.");
            return;
        }

        IReadOnlyList<ERebindableAction> _actions = inputManager.GetRebindableActions();
        int _slotCount = _actions.Count * KeyBindingDeviceCount;

        if (null == savedEffectivePaths || _slotCount != savedEffectivePaths.Length)
        {
            savedEffectivePaths = new string[_slotCount];
            savedOverridePaths = new string[_slotCount];
            changedKeySlots = new bool[_slotCount];
        }
        Array.Clear(changedKeySlots, 0, changedKeySlots.Length);

        for (int i = 0; _slotCount > i; i++)
        {
            ERebindableAction _action = _actions[i / KeyBindingDeviceCount];

            if (true == TryGetBindingTarget(_action, GetKeyBindingSlotDevice(i), out InputAction _inputAction, out int _bindingIndex))
            {
                savedEffectivePaths[i] = _inputAction.bindings[_bindingIndex].effectivePath;
                savedOverridePaths[i] = _inputAction.bindings[_bindingIndex].overridePath;
            }
            else
            {
                savedEffectivePaths[i] = null;
                savedOverridePaths[i] = null;
            }
        }

        isKeyRecordActive = true;
    }

    private static EInputDeviceType GetKeyBindingSlotDevice(int _slot)
    {
        return 0 == (_slot % KeyBindingDeviceCount) ? EInputDeviceType.KeyboardMouse : EInputDeviceType.Gamepad;
    }

    // 실제 키로 비교한다. 바꿨다가 원래 키로 돌려놓으면 바뀌지 않은 것이다.
    private bool HasKeyBindingChanged()
    {
        if (false == isKeyRecordActive) return false;

        IReadOnlyList<ERebindableAction> _actions = inputManager.GetRebindableActions();
        bool _bAnyChanged = false;

        for (int i = 0; savedEffectivePaths.Length > i; i++)
        {
            ERebindableAction _action = _actions[i / KeyBindingDeviceCount];
            if (false == TryGetBindingTarget(_action, GetKeyBindingSlotDevice(i), out InputAction _inputAction, out int _bindingIndex)) continue;

            changedKeySlots[i] = false == string.Equals(savedEffectivePaths[i], _inputAction.bindings[_bindingIndex].effectivePath);
            _bAnyChanged |= changedKeySlots[i];
        }

        return _bAnyChanged;
    }

    // 달라진 칸만 적어 둔 값으로 되돌리고, 알림은 끝에 한 번만 보낸다. 파일은 바뀐 적이 없으므로 쓰지 않는다.
    private void RevertKeyBindings()
    {
        isKeyBindingDirty = false;
        if (null != changedKeySlots) Array.Clear(changedKeySlots, 0, changedKeySlots.Length);

        if (false == isKeyRecordActive || null == inputManager || null == inputManager.inputReader) return;

        IReadOnlyList<ERebindableAction> _actions = inputManager.GetRebindableActions();
        bool _bChanged = false;

        for (int i = 0; savedOverridePaths.Length > i; i++)
        {
            ERebindableAction _action = _actions[i / KeyBindingDeviceCount];
            if (false == TryGetBindingTarget(_action, GetKeyBindingSlotDevice(i), out InputAction _inputAction, out int _bindingIndex)) continue;

            string _savedOverride = savedOverridePaths[i];
            if (true == string.Equals(_savedOverride, _inputAction.bindings[_bindingIndex].overridePath)) continue;

            if (null == _savedOverride)
            {
                _inputAction.RemoveBindingOverride(_bindingIndex);
            }
            else
            {
                _inputAction.ApplyBindingOverride(_bindingIndex, _savedOverride);
            }
            _bChanged = true;
        }

        if (true == _bChanged) NotifyKeyBindingsChanged();
    }

    // 키가 바뀌었다는 알림을 받는 곳. 바뀜 판정은 이때만 다시 하고 결과를 기억해 둔다.
    private void HandleKeyBindingsChanged()
    {
        isKeyBindingDirty = HasKeyBindingChanged();
        RefreshKeyBindRows();
        UpdateApplyButtonState();
    }

    private bool IsDirty()
    {
        if (null == settings) return false;
        bool _settingsDirty = false == savedSnapshot.Equals(settings.Current);
        bool _consentDirty = (pendingDataConsent != savedDataConsent);
        return _settingsDirty || _consentDirty || isKeyBindingDirty;
    }

    // 줄마다·탭마다 초록 표시를 켜고 끈다. 슬라이더를 끄는 내내 불리므로 할당이 없어야 한다.
    // 비교 기준은 ApplyTargetSettingsSnapshot.Equals와 같다.
    private void RefreshChangedMarks()
    {
        if (null == settings || null == tabGroup) return;

        SettingsData _current = settings.Current;
        bool _bothFullscreen = (EWindowMode.Fullscreen == savedSnapshot.windowMode) && (EWindowMode.Fullscreen == _current.windowMode);

        bool _gameplay = false;
        _gameplay |= MarkRow(languageSelector, savedSnapshot.language != _current.language);
        _gameplay |= MarkRow(resolutionSelector, false == _bothFullscreen && savedSnapshot.resolution != _current.resolution);
        _gameplay |= MarkRow(windowModeSelector, savedSnapshot.windowMode != _current.windowMode);
        _gameplay |= MarkRow(pauseOnUnfocusSelector, savedSnapshot.pauseOnUnfocus != _current.pauseOnUnfocus);
        _gameplay |= MarkRow(confineCursorSelector, savedSnapshot.confineCursorInWindow != _current.confineCursorInWindow);
        _gameplay |= MarkRow(gamepadIconPreferenceSelector, savedSnapshot.gamepadIconPreference != _current.gamepadIconPreference);
        _gameplay |= MarkRow(dataConsentSelector, savedSnapshot.dataConsent != _current.dataConsent || pendingDataConsent != savedDataConsent);
        _gameplay |= MarkRow(characterHighlightSelector, savedSnapshot.characterHighlight != _current.characterHighlight);
        _gameplay |= MarkRow(characterHighlightColorSelector, savedSnapshot.characterHighlightColor != _current.characterHighlightColor);
        _gameplay |= MarkRow(cameraShakeSlider, savedSnapshot.cameraShake, _current.cameraShake);
        _gameplay |= MarkRow(crosshairBrightnessSlider, savedSnapshot.crosshairBrightness, _current.crosshairBrightness);
        _gameplay |= MarkRow(hapticStrengthSlider, savedSnapshot.hapticStrength, _current.hapticStrength);
        _gameplay |= MarkRow(virtualCursorSensitivitySlider, savedSnapshot.virtualCursorSensitivity, _current.virtualCursorSensitivity);

        bool _graphic = false;
        _graphic |= MarkRow(chromaticAberrationSlider, savedSnapshot.chromaticAberration, _current.chromaticAberration);
        _graphic |= MarkRow(brightnessSlider, savedSnapshot.brightness, _current.brightness);
        _graphic |= MarkRow(saturationSlider, savedSnapshot.saturation, _current.saturation);
        _graphic |= MarkRow(bloomSlider, savedSnapshot.bloom, _current.bloom);

        bool _sound = false;
        _sound |= MarkRow(masterVolumeSlider, savedSnapshot.masterVolume, _current.masterVolume);
        _sound |= MarkRow(bgmVolumeSlider, savedSnapshot.bgmVolume, _current.bgmVolume);
        _sound |= MarkRow(sfxVolumeSlider, savedSnapshot.sfxVolume, _current.sfxVolume);

        for (int i = 0; keyBindRows.Count > i; i++)
        {
            if (null != keyBindRows[i]) keyBindRows[i].SetChanged(IsKeySlotChanged(i * KeyBindingDeviceCount));
        }
        for (int i = 0; gamepadKeyBindRows.Count > i; i++)
        {
            if (null != gamepadKeyBindRows[i]) gamepadKeyBindRows[i].SetChanged(IsKeySlotChanged((i * KeyBindingDeviceCount) + 1));
        }

        MarkTab(0, _gameplay);
        MarkTab(1, _graphic);
        MarkTab(2, _sound);
        MarkTab(3, isKeyBindingDirty);
    }

    private bool IsKeySlotChanged(int _slot)
    {
        return null != changedKeySlots && changedKeySlots.Length > _slot && true == changedKeySlots[_slot];
    }

    private static bool MarkRow(UI_OptionSelector _row, bool _isChanged)
    {
        if (null != _row) _row.SetChanged(_isChanged);
        return _isChanged;
    }

    private static bool MarkRow(UI_OptionSlider _row, float _saved, float _current)
    {
        // 화면에 보이는 정수(%)가 같으면 같은 값이다.
        bool _isChanged = Mathf.RoundToInt(_saved) != Mathf.RoundToInt(_current);
        if (null != _row) _row.SetChanged(_isChanged);
        return _isChanged;
    }

    private void MarkTab(int _index, bool _isChanged)
    {
        UI_OptionTabButton _tab = tabGroup.GetTabButton(_index);
        if (null != _tab) _tab.SetChanged(_isChanged);
    }

    private void UpdateApplyButtonState()
    {
        if (null == applyButton) return;
        RefreshChangedMarks();
        bool _dirty = IsDirty();

        // 슬라이더를 끄는 내내 불리므로, 적용 가능 여부가 바뀐 때만 이동 연결과 단축키 그림을 다시 잡는다.
        if (_dirty == applyButton.IsInteractable) return;

        bool _wasFocusedOnApply = (null != EventSystem.current && 
            EventSystem.current.currentSelectedGameObject == applyButton.gameObject);

        applyButton.SetInteractable(_dirty);
        SetupOptionNavigation();
        RefreshShortcutIcons();

        if (false == _dirty && true == _wasFocusedOnApply)
        {
            if (null != inputManager && true == inputManager.IsGamepadMode)
            {
                if (null != closeButton && true == closeButton.gameObject.activeInHierarchy && true == closeButton.IsInteractable)
                {
                    if (null != EventSystem.current)
                    {
                        EventSystem.current.SetSelectedGameObject(closeButton.gameObject);
                    }
                    closeButton.ShowCursor();
                }
                else
                {
                    SelectDefaultFocusElement();
                }
            }
            else
            {
                if (null != EventSystem.current)
                {
                    EventSystem.current.SetSelectedGameObject(null);
                }
            }
        }
    }

    private void RestoreSnapshot(in ApplyTargetSettingsSnapshot _snapshot)
    {
        if (null == settings) return;

        // 화면 항목이 실제로 달라졌는지 되돌리기 전에 먼저 판정해 둔다. 아래 while 루프가
        // 값을 스냅샷과 같게 만들어버리므로, 그 뒤에는 비교해도 항상 "같음"이 나온다.
        // 전체화면끼리는 해상도 값이 화면에 영향을 주지 않으므로 Equals와 같은 기준으로 무시한다.
        SettingsData _before = settings.Current;
        bool _bothFullscreen = (EWindowMode.Fullscreen == _before.windowMode)
            && (EWindowMode.Fullscreen == _snapshot.windowMode);
        bool _displayChanged = (_before.windowMode != _snapshot.windowMode)
            || (false == _bothFullscreen && _before.resolution != _snapshot.resolution);

        // 값 지정 함수는 같은 값이어도 '바뀜'으로 표시하므로 실제로 다를 때만 부른다. (닫기만 했는데 파일을 쓰지 않게)
        if (_before.cameraShake != _snapshot.cameraShake) settings.SetCameraShake(_snapshot.cameraShake);
        if (_before.crosshairBrightness != _snapshot.crosshairBrightness) settings.SetCrosshairBrightness(_snapshot.crosshairBrightness);
        if (_before.hapticStrength != _snapshot.hapticStrength) settings.SetHapticStrength(_snapshot.hapticStrength);
        if (_before.virtualCursorSensitivity != _snapshot.virtualCursorSensitivity) settings.SetVirtualCursorSensitivity(_snapshot.virtualCursorSensitivity);
        if (_before.chromaticAberration != _snapshot.chromaticAberration) settings.SetChromaticAberration(_snapshot.chromaticAberration);
        if (_before.brightness != _snapshot.brightness) settings.SetBrightness(_snapshot.brightness);
        if (_before.saturation != _snapshot.saturation) settings.SetSaturation(_snapshot.saturation);
        if (_before.bloom != _snapshot.bloom) settings.SetBloom(_snapshot.bloom);
        if (_before.masterVolume != _snapshot.masterVolume) settings.SetMasterVolume(_snapshot.masterVolume);
        if (_before.bgmVolume != _snapshot.bgmVolume) settings.SetBgmVolume(_snapshot.bgmVolume);
        if (_before.sfxVolume != _snapshot.sfxVolume) settings.SetSfxVolume(_snapshot.sfxVolume);
        settings.SetGamepadIconPreference(_snapshot.gamepadIconPreference);
        if (false == isClosing && null != gamepadIconPreferenceSelector)
        {
            gamepadIconPreferenceSelector.UpdateValue(GetGamepadIconPreferenceText(_snapshot.gamepadIconPreference));
        }
        settings.SetCharacterHighlight(_snapshot.characterHighlight);
        if (false == isClosing && null != characterHighlightSelector)
        {
            characterHighlightSelector.UpdateValue(GetCharacterHighlightText(_snapshot.characterHighlight));
        }
        settings.SetCharacterHighlightColor(_snapshot.characterHighlightColor);
        if (false == isClosing && null != characterHighlightColorSelector)
        {
            characterHighlightColorSelector.UpdateValue(GetCharacterHighlightColorText(_snapshot.characterHighlightColor));
        }

        pendingDataConsent = savedDataConsent;
        if (false == isClosing && null != dataConsentSelector)
        {
            dataConsentSelector.UpdateValue(GetDataConsentText(pendingDataConsent));
        }

        // 화면 항목은 Cycle을 반복 호출하지 않고 값을 직접 되돌린다.
        // CycleResolution은 현재 모니터에서 표시 가능한 값만 고르는데, 스냅샷에 담긴 값은
        // 표시 불가능한 값일 수 있어서(큰 모니터에서 맞춘 설정을 작은 모니터에서 연 경우)
        // 반복 호출하면 목표에 영영 닿지 못하고 무한 루프에 빠진다.
        settings.SetWindowMode(_snapshot.windowMode);
        settings.SetResolution(_snapshot.resolution);
        settings.SetPauseOnUnfocus(_snapshot.pauseOnUnfocus);
        settings.SetConfineCursorInWindow(_snapshot.confineCursorInWindow);
        if (false == isClosing && null != confineCursorSelector) confineCursorSelector.UpdateValue(GetOnOffText(_snapshot.confineCursorInWindow));

        // 옵션 창의 해상도·창모드 셀렉터는 실시간 적용이 아니라 값만 바꾼다. 즉 화면은 애초에
        // 바뀐 적이 없으므로, 화면 항목을 건드리지 않았다면 되돌릴 것도 없다. 그런데도
        // ApplySettings를 부르면 창을 열었다 닫기만 해도 Screen.SetResolution이 실행된다.
        if (true == _displayChanged)
        {
            settings.ApplySettings();
        }
        else
        {
            settings.ApplyNonDisplaySettings();
        }

        Application.runInBackground = (EOnOff.Off == _snapshot.pauseOnUnfocus);

        // 언어는 바꾸는 순간 설정 전체가 파일에 쓰이므로, 다른 값을 모두 되돌린 뒤 마지막에 되돌린다.
        // 닫는 중이면 글자가 바뀌는 것이 보이므로 창을 끈 뒤(FinishRevert)에 되돌린다.
        if (_before.language != _snapshot.language)
        {
            if (true == isClosing) isLanguageRevertPending = true;
            else settings.SetLanguage(_snapshot.language);
        }

        // 언어·데이터 동의를 바꾸며 적용하지 않은 값이 파일에 섞였을 수 있어 되돌린 값으로 다시 쓴다. (바뀐 게 없으면 쓰지 않는다)
        settings.Save();
    }

    private Action cachedRevertApplyTargetsForQuit;

    // 종료 저장 직전(SettingsManager.OnApplicationQuit)에 불린다. 적용 버튼으로 반영되는 설정을 마지막 적용 값으로 되돌린다.
    // 꺼지는 중이라 화면 적용(Screen.SetResolution 등)은 하지 않고 저장될 값만 맞춘다. 동의 항목은 적용 전까지 설정 값에 들어가지 않는다.
    private void RevertApplyTargetsForQuit()
    {
        // Equals는 둘 다 전체 화면이면 해상도를 비교하지 않는다(적용 버튼용). 창 모드가 Alt+Enter로 전체 화면으로 옮겨진 뒤
        // 적용하지 않은 해상도가 남아 있을 수 있으므로, 종료 저장에서는 해상도가 다르면 따로 되돌린다.
        if (null == settings) return;
        SettingsData _current = settings.Current;
        if (true == savedSnapshot.Equals(_current) && savedSnapshot.resolution == _current.resolution) return;

        settings.SetWindowMode(savedSnapshot.windowMode);
        settings.SetResolution(savedSnapshot.resolution);
        settings.SetPauseOnUnfocus(savedSnapshot.pauseOnUnfocus);
        settings.SetConfineCursorInWindow(savedSnapshot.confineCursorInWindow);
        settings.SetCameraShake(savedSnapshot.cameraShake);
        settings.SetCrosshairBrightness(savedSnapshot.crosshairBrightness);
        settings.SetHapticStrength(savedSnapshot.hapticStrength);
        settings.SetVirtualCursorSensitivity(savedSnapshot.virtualCursorSensitivity);
        settings.SetGamepadIconPreference(savedSnapshot.gamepadIconPreference);
        settings.SetCharacterHighlight(savedSnapshot.characterHighlight);
        settings.SetCharacterHighlightColor(savedSnapshot.characterHighlightColor);
        settings.SetChromaticAberration(savedSnapshot.chromaticAberration);
        settings.SetBrightness(savedSnapshot.brightness);
        settings.SetSaturation(savedSnapshot.saturation);
        settings.SetBloom(savedSnapshot.bloom);
        settings.SetMasterVolume(savedSnapshot.masterVolume);
        settings.SetBgmVolume(savedSnapshot.bgmVolume);
        settings.SetSfxVolume(savedSnapshot.sfxVolume);

        // 언어는 바꾸는 순간 파일에 쓰이므로 마지막에 되돌린다.
        settings.SetLanguage(savedSnapshot.language);
    }

    private void ClearQuitRevert()
    {
        if (null != settings && (object)settings.BeforeQuitSaveRevert == cachedRevertApplyTargetsForQuit)
        {
            settings.BeforeQuitSaveRevert = null;
        }
    }

    // 유니티 이벤트 함수
    private void OnDisable()
    {
        ReleaseRebindOverlayOnDisable();

        // 닫는 도중 밖에서 꺼지면 남은 닫기 처리를 여기서 한 번만 한다.
        if (false == isClosing) return;
        isClosing = false;

        if (null != motion) motion.EndSession();
        if (null != optionPreview) optionPreview.Release();
        // 꺼지는 중에는 자신을 다시 끌 수 없어, 부모만 꺼진 경우는 다음에 켜졌을 때 끈다.
        isDeactivatePending = gameObject.activeSelf;
        FinishRevert();

        // 씬이 내려가거나 앱이 꺼지는 중이면 돌아갈 화면도 사라지는 중이라 닫힘 알림은 보내지 않는다.
        if (false == isAppQuitting && true == gameObject.scene.isLoaded) InvokeCloseAction();
        else onCloseAction = null;
    }

    private void OnDestroy()
    {
        Application.quitting -= cachedOnAppQuitting;

        // 리바인딩이 걸린 채 파괴되면 그 상태가 InputReader(앱 수명)에 그대로 남는다.
        // 증상은 두 가지이고 둘 다 게임을 껐다 켤 때까지 풀리지 않는다.
        //   - IsRebinding이 true로 굳어 패드 UI 확인/취소가 전부 죽는다
        //   - StartRebind()가 꺼둔 대상 액션이 꺼진 채로 남아 그 키가 죽는다
        // Hide()는 리바인딩 중이면 조기 return으로 닫기를 거부하므로(위 Hide 참고) 지금은
        // 이 상태로 파괴되는 경로가 없지만, InputReader의 [수명 규약] 주석대로
        // "잠금을 거는 쪽이 자기 OnDestroy에서도 반납한다"를 여기서도 지킨다.
        //
        // CancelRebind()가 아니라 Silently인 이유: 그쪽은 완료 콜백(OnRebindFinished)을
        // 되돌려 주는데, 지금은 이 뷰가 정리되는 중이라 이미 파괴된 UI를 다시 만지게 된다.
        if (null != inputManager)
        {
            inputManager.CancelRebindSilently();
        }

        SetRebindNavigationBlocked(false);
        SetAudioPreview(false);

        // 적용하지 않은 채 옵션이 열린 상태로 화면이 사라지면 바꾼 키가 게임에 남는다.
        if (true == isKeyRecordActive && null != inputManager && null != inputManager.inputReader)
        {
            inputManager.inputReader.KeyBindingsChangedEvent -= cachedRefreshKeyBindRows;
            RevertKeyBindings();
            isKeyRecordActive = false;
        }

        depthController?.UnregisterView(this);

        if (null != tabGroup)
        {
            tabGroup.OnTabChanged -= OnTabGroupChanged;
        }

        if (null != settings)
        {
            settings.OnLanguageChangedEvent -= onSettingsLanguageChanged;
            settings.OnWindowModeChangedEvent -= onSettingsWindowModeChanged;
            settings.OnWindowModeSyncedFromScreenEvent -= onSettingsWindowModeSyncedFromScreen;

            // 옵션이 열린 채 파괴되면 적용하지 않은 설정값이 남으므로 되돌린 뒤 푼다.
            if (null != cachedRevertApplyTargetsForQuit && (object)settings.BeforeQuitSaveRevert == cachedRevertApplyTargetsForQuit)
            {
                RevertApplyTargetsForQuit();
            }
            ClearQuitRevert();
            settings = null;
        }

        OnLanguageOptionChangedEvent = null;

        onLanguageLeft = null; onLanguageRight = null;
        onResolutionLeft = null; onResolutionRight = null;
        onWindowModeLeft = null; onWindowModeRight = null;
        onPauseLeft = null; onPauseRight = null;
        onConfineCursorLeft = null; onConfineCursorRight = null;
        onCharacterHighlightLeft = null; onCharacterHighlightRight = null;
        onCharacterHighlightColorLeft = null; onCharacterHighlightColorRight = null;
        onGamepadIconPreferenceLeft = null; onGamepadIconPreferenceRight = null;
        onDataConsentLeft = null; onDataConsentRight = null;

        onCameraShakeChanged = null;
        onCrosshairBrightnessChanged = null;
        onHapticStrengthChanged = null;
        onVirtualCursorSensitivityChanged = null;
        onChromaticAberrationChanged = null;
        onBrightnessChanged = null;
        onSaturationChanged = null;
        onBloomChanged = null;
        onMasterVolumeChanged = null;
        onBgmVolumeChanged = null;
        onSfxVolumeChanged = null;

        cachedOnGamepadConnectionChanged = null;
        onSettingsLanguageChanged = null;
        onSettingsWindowModeChanged = null;
        onSettingsWindowModeSyncedFromScreen = null;

        if (null != inputManager)
        {
            inputManager.inputReader.KeyBindingsChangedEvent -= cachedRefreshKeyBindRows;
            inputManager.inputReader.GamepadConnectionChangedEvent -= cachedOnGamepadConnectionChanged;
            inputManager.inputReader.UITabShiftEvent -= cachedOnTabShift;
            inputManager.inputReader.UICancelEvent -= cachedOnUICancel;
            inputManager.inputReader.InputDeviceChangedEvent -= cachedOnInputDeviceChanged;
            inputManager.inputReader.GamepadIconSetChangedEvent -= cachedOnGamepadIconSetChanged;
        }

        if (null != optionPreview) optionPreview.Release();
        previewFocusRow = null;
        cachedOnRowHighlightChanged = null;

        motion = null;
        cachedCompleteClose = null;
        onCloseAction = null;

        cachedOnApplyClicked = null;
        cachedConfirmDiscardAndClose = null;
        cachedCancelDiscardAndClose = null;

        cachedOnRowRebindRequested = null;
        cachedOnGamepadRowRebindRequested = null;
        cachedOnResetAllClicked = null;
        cachedRefreshKeyBindRows = null;
        cachedOnTabShift = null;
        cachedOnUICancel = null;
        cachedOnInputDeviceChanged = null;

        tryGetBindingTargetDelegate = null;
        tryGetBindingTargetMethod = null;
        keyBindingsChangedEventField = null;
        lastRebindingOldPath = null;

        keyBindRows.Clear();
        gamepadKeyBindRows.Clear();
        validRowsBuffer.Clear();
        savedEffectivePaths = null;
        savedOverridePaths = null;

        if (null != rebindCoroutine)
        {
            StopCoroutine(rebindCoroutine);
            rebindCoroutine = null;
        }

        KillRebindSequence();
        cachedOnRebindCloseComplete = null;

        cursorBoxUI?.HideImmediately();
        cursorBoxUI = null;

        if (null != warningPopup)
        {
            warningPopup.Release();
        }
    }
}
