using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using DG.Tweening;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// 게임 최초 실행 시 스플래시 직후 언어 설정 및 데이터 수집 약관 동의를 진행하는 팝업 컨트롤러입니다.
/// 1단계: 언어 선택 패널 -> 2단계: 약관 동의 패널 순으로 진행됩니다.
/// </summary>
public class UI_InitialSetupPopup : MonoBehaviour, IUIDepthCloseable
{
    private const int MAIN_MENU_JSON_ID = 8;

    // 마우스 휠로 언어를 넘길 때 한 칸 사이의 최소 간격(초)입니다. 터치패드처럼 한 번 쓸어도 휠 값이
    // 여러 프레임에 잘게 들어오는 장치에서 언어가 순식간에 몇 칸씩 넘어가는 것을 막습니다.
    // 한 칸마다 로컬라이징 전환·전체 텍스트 폰트 교체·설정 파일 저장이 돌므로, 패드 좌우를 길게 누를 때의
    // 반복 간격(InputSystemUIInputModule.moveRepeatRate = 0.1)보다 자주 돌지 않게 같은 값으로 둡니다.
    private const float LANGUAGE_SCROLL_INTERVAL = 0.03f;

    /// <summary>
    /// 언어 이름 라벨 하나와 그 언어의 짝입니다. 라벨은 각자 그 언어를 표시할 폰트(갈무리/FusionPixel/Lorem)와
    /// LocalizedFontTracker를 그대로 들고 있어서, 폰트를 코드로 바꿔 끼우지 않고 켜고 끄기만 합니다.
    /// (FontLocalizer가 텍스트 갱신 때마다 현재 앱 언어 기준으로 폰트를 다시 맞추므로, 폰트를 코드로 바꾸면 덮어씌워집니다)
    /// </summary>
    [Serializable]
    private struct LanguageLabelEntry
    {
        public EOptionLanguage language;
        public TextMeshProUGUI label;
    }

    [Header("Root & Background")]
    [SerializeField] private CanvasGroup rootCanvasGroup;
    [SerializeField] private RectTransform windowRoot;
    [SerializeField] private Image backgroundDimmer;
    [SerializeField] [Range(0f, 1f)] private float dimmerTargetAlpha = 0.75f;
    [SerializeField] private float fadeDuration = 0.25f;
    [SerializeField] private float slideOffset = 50f;
    [SerializeField] private Ease openEase = Ease.OutCubic;
    [SerializeField] private Ease closeEase = Ease.InCubic;

    [Header("1. Language Panel")]
    [SerializeField] private CanvasGroup languagePanel;
    [SerializeField] private UI_OptionSelector languageSelector;        // < 현재 언어 > 선택기 (좌우 입력/화살표 버튼으로 언어 순환)
    [SerializeField] private UI_PopupButton languageConfirmButton;      // 선택한 언어로 확정하는 체크 버튼
    [SerializeField] private LanguageLabelEntry[] languageLabels;       // 언어별 이름 라벨(선택기 중앙에 겹쳐 두고 현재 언어 것만 켠다)
    [SerializeField] private TextMeshProUGUI languageTitleText;         // 지구본 아이콘 옆 제목("언어"). 앱 언어가 바뀔 때마다 그 언어 문구로 갱신된다
    [SerializeField] private TextMeshProUGUI languageSubtitleText;      // 이름 아래의 영어 언어명(Korean, Japanese ...). 영어는 비워서 자리만 유지한다
    [SerializeField] private Image[] languageDots;                      // 이름 아래의 페이지 점. 언어 목록과 같은 순서이고 현재 언어의 점만 밝다
    [SerializeField] private Color languageDotActiveColor = Color.white;
    [SerializeField] private Color languageDotInactiveColor = new Color(0.35f, 0.36f, 0.45f, 1.0f);
    [SerializeField] private RectTransform languageDotCursor;           // 현재 언어의 점 위에서 미끄러지는 5x5 커서 (레이아웃 제외)
    [SerializeField] private Color languageFlashColor = new Color(1.0f, 0.835f, 0.31f, 1.0f); // 이름이 바뀔 때 번쩍이는 색 (#FFD54F)
    [SerializeField] private float languageSlideDistance = 12f;         // 이름이 들어오는 거리(px). 정수 스냅으로 움직여 픽셀이 뭉개지지 않는다

    [Header("2. Consent Panel")]
    [SerializeField] private CanvasGroup consentPanel;
    [SerializeField] private TextMeshProUGUI consentTitleText;
    [SerializeField] private TextMeshProUGUI consentDescText;
    [SerializeField] private Toggle consentToggle;
    [SerializeField] private TextMeshProUGUI consentToggleLabel;
    [SerializeField] private Toggle consentDisagreeToggle;
    [SerializeField] private TextMeshProUGUI consentDisagreeToggleLabel;
    [SerializeField] private UI_PopupButton confirmButton;

    [Header("3. Consent Visual Colors")]
    [SerializeField] private Color consentNormalTextColor = Color.white;
    [SerializeField] private Color consentSelectedTextColor = new Color(1.0f, 0.835f, 0.31f, 1.0f); // #FFD54F (골드 옐로우)

    // 외부 의존성
    private InputManager inputManager;
    private LocalizationManager localizationManager;
    private ICursorBoxUI cursorBoxUI;
    private UIDepthController depthController;

    // 내부 상태
    private Action onCompletedCallback;
    private Action<EInputDeviceType> cachedOnDeviceChanged;
    private Sequence panelTransitionTween;
    private bool isConsentPhase = false;
    private bool isInputAllowed = true;

    // 닫기 연출이 도는 동안 확인 버튼이 다시 눌리는 것을 막는다. blocksRaycasts는 마우스만
    // 막고 게임패드 Submit은 그대로 통과하므로, 플래그와 interactable을 함께 써야 한다.
    private bool isClosing = false;
    private bool isTransitioning = false;
    private bool isInternalToggleUpdating = false;
    private bool suppressNextConsentSelectAudio = false;
    private Toggle hoveredConsentToggle = null;
    private Action cachedOnLanguagePrev;
    private Action cachedOnLanguageNext;
    private Action cachedOnLanguageConfirm;
    private UnityEngine.Events.UnityAction<BaseEventData> cachedOnLanguageSelectorSubmit;
    private int languageIndex = 0;
    private Vector2[] languageLabelBasePositions;
    private Color[] languageLabelBaseColors;
    private Color languageTitleBaseColor = Color.white;
    private Color languageSubtitleBaseColor = Color.white;
    private Sequence languageFeedbackTween;
    private Selectable lastFocusedLanguageSelectable;
    private Selectable lastFocusedConsentSelectable;
    private Vector2 originalWindowPos = Vector2.zero;
    private float nextLanguageScrollTime = 0f;

    /// <summary>
    /// 언어 선택기가 순환하는 언어 목록입니다. 목록 순서가 곧 좌우 이동 순서이고, 끝에서 처음으로 이어집니다.
    ///
    /// 언어를 늘릴 때는 여기에 한 줄을 넣고, 프리팹의 선택기 프레임 안에 그 언어의 이름 라벨을
    /// (그 언어를 표시할 폰트로) 만들어 languageLabels에 연결하면 됩니다.
    /// </summary>
    private static readonly LanguageBinding[] languageBindings = new LanguageBinding[]
    {
        new LanguageBinding(EOptionLanguage.Korean, LocKeys.OptionUI.languageKorean, "한국어", "Korean"),
        new LanguageBinding(EOptionLanguage.English, LocKeys.OptionUI.languageEnglish, "English", ""),
        new LanguageBinding(EOptionLanguage.Japanese, LocKeys.OptionUI.languageJapanese, "日本語", "Japanese"),
        new LanguageBinding(EOptionLanguage.ChineseSimplified, LocKeys.OptionUI.languageChineseSimplified, "简体中文", "Chinese (Simplified)"),
        new LanguageBinding(EOptionLanguage.ChineseTraditional, LocKeys.OptionUI.languageChineseTraditional, "繁體中文", "Chinese (Traditional)"),
        new LanguageBinding(EOptionLanguage.German, LocKeys.OptionUI.languageGerman, "Deutsch", "German"),
        new LanguageBinding(EOptionLanguage.French, LocKeys.OptionUI.languageFrench, "Français", "French"),
        new LanguageBinding(EOptionLanguage.Portuguese, LocKeys.OptionUI.languagePortuguese, "Português", "Portuguese"),
        new LanguageBinding(EOptionLanguage.Spanish, LocKeys.OptionUI.languageSpanish, "Español (España)", "Spanish (Spain)"),
        new LanguageBinding(EOptionLanguage.SpanishLatAm, LocKeys.OptionUI.languageSpanishLatAm, "Español (Latinoamérica)", "Spanish (Latin America)"),
        new LanguageBinding(EOptionLanguage.Russian, LocKeys.OptionUI.languageRussian, "Русский", "Russian"),
        new LanguageBinding(EOptionLanguage.Polish, LocKeys.OptionUI.languagePolish, "Polski", "Polish"),
        new LanguageBinding(EOptionLanguage.Turkish, LocKeys.OptionUI.languageTurkish, "Türkçe", "Turkish"),
        new LanguageBinding(EOptionLanguage.Italian, LocKeys.OptionUI.languageItalian, "Italiano", "Italian"),
        new LanguageBinding(EOptionLanguage.Ukrainian, LocKeys.OptionUI.languageUkrainian, "Українська", "Ukrainian"),
        new LanguageBinding(EOptionLanguage.Czech, LocKeys.OptionUI.languageCzech, "Čeština", "Czech"),
        new LanguageBinding(EOptionLanguage.Indonesian, LocKeys.OptionUI.languageIndonesian, "Bahasa Indonesia", "Indonesian"),
        new LanguageBinding(EOptionLanguage.Vietnamese, LocKeys.OptionUI.languageVietnamese, "Tiếng Việt", "Vietnamese")
    };

    private readonly struct LanguageBinding
    {
        public readonly EOptionLanguage Language;

        /// <summary>표시 이름을 읽어올 로컬라이징 키입니다.</summary>
        public readonly int LocKey;

        /// <summary>로컬라이징 데이터가 아직 로드되지 않았을 때 쓰는 표기입니다.</summary>
        public readonly string FallbackName;

        /// <summary>이름 아래에 작게 보여주는 영어 언어명입니다. 비어 있으면 부제를 비웁니다. (영문뿐이라 어느 폰트에서도 깨지지 않습니다)</summary>
        public readonly string EnglishName;

        public LanguageBinding(EOptionLanguage _language, int _locKey, string _fallbackName, string _englishName)
        {
            Language = _language;
            LocKey = _locKey;
            FallbackName = _fallbackName;
            EnglishName = _englishName;
        }
    }

    public bool IsActive => gameObject.activeInHierarchy && (null == rootCanvasGroup || 0f < rootCanvasGroup.alpha);

    public void Hide()
    {
        // 초기 언어 설정 및 약관 동의는 게임 진입 전 필수 완료 단계이므로 취소 키(ESC / 패드 B)로 닫힐 수 없습니다.
        // 약관 단계에서는 한 단계 뒤인 언어 선택으로 되돌아가고, 언어 단계에서는 아무것도 하지 않고
        // 입력만 소비하여 하위 뷰로 관통되는 것을 막습니다.
        //
        // 연타로 같은 프레임에 두 번 들어와도 isTransitioning이 두 번째 호출을 걸러준다.
        if (false == isConsentPhase
            || true == isTransitioning
            || true == isClosing
            || false == isInputAllowed) return;

        TransitionToLanguagePanel();
    }

    private void Awake()
    {
        EnsureRootCanvasGroup();
        if (null != windowRoot)
        {
            originalWindowPos = windowRoot.anchoredPosition;
        }
    }

    private void EnsureRootCanvasGroup()
    {
        if (null == rootCanvasGroup)
        {
            rootCanvasGroup = GetComponent<CanvasGroup>();
            if (null == rootCanvasGroup)
            {
                rootCanvasGroup = gameObject.AddComponent<CanvasGroup>();
            }
        }
    }

    public void Initialize(InputManager _inputManager, LocalizationManager _locManager, ICursorBoxUI _cursorBoxUI, UIDepthController _depthController = null)
    {
        EnsureRootCanvasGroup();
        inputManager = _inputManager;
        localizationManager = _locManager;
        cursorBoxUI = _cursorBoxUI;
        depthController = _depthController;
        cachedOnDeviceChanged = OnDeviceChanged;
        cachedOnLanguagePrev = HandleLanguagePrevClicked;
        cachedOnLanguageNext = HandleLanguageNextClicked;
        cachedOnLanguageConfirm = HandleLanguageConfirmClicked;
        cachedOnLanguageSelectorSubmit = HandleLanguageSelectorSubmit;

        if (null != rootCanvasGroup)
        {
            rootCanvasGroup.alpha = 0f;
            rootCanvasGroup.interactable = false;
            rootCanvasGroup.blocksRaycasts = false;
        }

        InitLanguageSelector();
        InitConsentPanel();
        SetupSpatialNavigations();

        gameObject.SetActive(false);
    }

    private void SetupSpatialNavigations()
    {
        // 1. 언어 단계: 선택기 행 <-> 체크 버튼 상하 연결 (좌우는 선택기가 직접 언어를 바꾼다)
        SetupLanguageNavigation();

        // 2. Consent 패널 상하 네비게이션 연결 (Toggle <-> DisagreeToggle <-> ConfirmButton)
        UpdateConsentNavigations();
    }

    private void SetupLanguageNavigation()
    {
        if (null != languageSelector)
        {
            languageSelector.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = null,
                selectOnDown = languageConfirmButton,
                selectOnLeft = null,
                selectOnRight = null
            };
        }

        if (null != languageConfirmButton)
        {
            languageConfirmButton.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = languageSelector,
                selectOnDown = null,
                selectOnLeft = null,
                selectOnRight = null
            };
        }
    }

    private void UpdateConsentNavigations()
    {
        if (null != consentToggle)
        {
            consentToggle.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = null,
                selectOnDown = consentDisagreeToggle ?? (Selectable)confirmButton,
                selectOnLeft = null,
                selectOnRight = null
            };
        }

        if (null != consentDisagreeToggle)
        {
            consentDisagreeToggle.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = consentToggle,
                selectOnDown = (null != confirmButton && true == confirmButton.interactable) ? (Selectable)confirmButton : null,
                selectOnLeft = null,
                selectOnRight = null
            };
        }

        if (null != confirmButton)
        {
            confirmButton.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = consentDisagreeToggle ?? (Selectable)consentToggle,
                selectOnDown = null,
                selectOnLeft = null,
                selectOnRight = null
            };
        }
    }

    private void InitLanguageSelector()
    {
        // 라벨에 표기를 채운다. 언어 이름은 어느 언어로 봐도 같은 값이 나오도록 OptionUI.json의 모든 열에 들어 있고,
        // 코드에 박아두면 폰트 문자셋 생성기가 그 글자를 수집하지 못해 CJK 폰트에서 통째로 깨진다. (UI_Option.GetLanguageText와 같은 방식)
        if (null != languageLabels)
        {
            for (int i = 0; i < languageLabels.Length; i++)
            {
                if (null == languageLabels[i].label) continue;

                languageLabels[i].label.text = GetLocalizedName(languageLabels[i].language);
            }
        }

        if (null != languageSelector)
        {
            languageSelector.Initialize(string.Empty, string.Empty, cachedOnLanguagePrev, cachedOnLanguageNext);
            languageSelector.SetCursorBoxUI(cursorBoxUI, inputManager);
            BindLanguageSelectorSubmit();
        }

        CacheLanguageFeedbackBase();

        if (null != languageConfirmButton)
        {
            languageConfirmButton.Initialize(inputManager, cursorBoxUI, cachedOnLanguageConfirm);
        }
    }

    /// <summary>
    /// 해당 언어의 표기입니다. 표에서 언어로 직접 찾으므로 표 순서가 바뀌어도 어긋나지 않습니다.
    /// </summary>
    private string GetLocalizedName(EOptionLanguage _language)
    {
        for (int i = 0; i < languageBindings.Length; i++)
        {
            if (languageBindings[i].Language != _language) continue;
            return GetLocalizedName(in languageBindings[i]);
        }

        // 표에 없는 언어. 표기는 투박해지지만 어느 언어인지는 드러난다.
        return _language.ToString();
    }

    private string GetLocalizedName(in LanguageBinding _binding)
    {
        if (null == localizationManager) return _binding.FallbackName;

        string _text = localizationManager.GetText(_binding.LocKey);
        return string.IsNullOrEmpty(_text) ? _binding.FallbackName : _text;
    }

    /// <summary>
    /// 처음 보여줄 언어의 목록 위치입니다. 부팅 때 시스템 언어로 이미 적용된 현재 언어를 그대로 보여주므로,
    /// 대부분의 유저는 체크만 누르면 됩니다. 목록에 없는 언어는 첫 항목(한국어)으로 둡니다.
    /// </summary>
    private int ResolveInitialLanguageIndex()
    {
        EOptionLanguage _current = SettingsManager.Instance.CurrentLanguage;
        for (int i = 0; i < languageBindings.Length; i++)
        {
            if (languageBindings[i].Language == _current) return i;
        }

        return 0;
    }

    /// <summary>현재 언어의 이름 라벨만 켜고 나머지는 끕니다. 영어 부제와 페이지 점도 함께 갱신합니다.</summary>
    private void UpdateLanguageDisplay()
    {
        EOptionLanguage _current = languageBindings[languageIndex].Language;

        if (null != languageLabels)
        {
            for (int i = 0; i < languageLabels.Length; i++)
            {
                TextMeshProUGUI _label = languageLabels[i].label;
                if (null == _label) continue;

                bool _isCurrent = (languageLabels[i].language == _current);
                if (_label.gameObject.activeSelf != _isCurrent)
                {
                    _label.gameObject.SetActive(_isCurrent);
                }
            }
        }

        // 부제는 비활성화하지 않고 문구만 비운다. 켜고 끄면 레이아웃 높이가 언어마다 달라진다.
        if (null != languageSubtitleText)
        {
            languageSubtitleText.text = languageBindings[languageIndex].EnglishName;
        }

        if (null != languageDots)
        {
            for (int i = 0; i < languageDots.Length; i++)
            {
                if (null == languageDots[i]) continue;

                languageDots[i].color = (i == languageIndex) ? languageDotActiveColor : languageDotInactiveColor;
            }
        }
    }

    /// <summary>연출이 되돌아갈 기준 위치/색을 한 번만 저장합니다.</summary>
    private void CacheLanguageFeedbackBase()
    {
        if (null != languageLabels)
        {
            languageLabelBasePositions = new Vector2[languageLabels.Length];
            languageLabelBaseColors = new Color[languageLabels.Length];
            for (int i = 0; i < languageLabels.Length; i++)
            {
                if (null == languageLabels[i].label) continue;

                languageLabelBasePositions[i] = languageLabels[i].label.rectTransform.anchoredPosition;
                languageLabelBaseColors[i] = languageLabels[i].label.color;
            }
        }

        if (null != languageTitleText) languageTitleBaseColor = languageTitleText.color;
        if (null != languageSubtitleText) languageSubtitleBaseColor = languageSubtitleText.color;
    }

    /// <summary>진행 중인 연출을 멈추고 모든 요소를 기준 위치/색으로 되돌립니다. 연타해도 최종 모습이 항상 같도록 하는 안전장치입니다.</summary>
    private void ResetLanguageFeedback()
    {
        if (null != languageFeedbackTween && true == languageFeedbackTween.IsActive())
        {
            languageFeedbackTween.Kill();
        }

        languageFeedbackTween = null;

        if (null != languageDotCursor) languageDotCursor.DOKill();

        if (null != languageLabels && null != languageLabelBasePositions)
        {
            for (int i = 0; i < languageLabels.Length; i++)
            {
                TextMeshProUGUI _label = languageLabels[i].label;
                if (null == _label) continue;

                _label.rectTransform.DOKill();
                _label.DOKill();
                _label.rectTransform.anchoredPosition = languageLabelBasePositions[i];
                _label.color = languageLabelBaseColors[i];
            }
        }

        if (null != languageTitleText)
        {
            languageTitleText.DOKill();
            languageTitleText.color = languageTitleBaseColor;
        }

        if (null != languageSubtitleText)
        {
            languageSubtitleText.DOKill();
            languageSubtitleText.color = languageSubtitleBaseColor;
        }
    }

    private bool HasLanguageDotCursorTarget()
    {
        return null != languageDotCursor && null != languageDots
            && languageIndex < languageDots.Length && null != languageDots[languageIndex];
    }

    /// <summary>
    /// 점 커서를 현재 언어의 점에 바로 붙입니다. (연출 없이)
    /// 커서는 활성 점의 자식으로 로컬 (0, 0)에 놓이므로 레이아웃이 아직 안정되기 전이어도 점과 항상 겹칩니다.
    /// 점 중심이 .5 픽셀이라 5x5 커서도 같은 중심에 놓여야 가장자리가 정수 픽셀에 떨어진다.
    /// </summary>
    private void SnapLanguageDotCursor()
    {
        if (false == HasLanguageDotCursorTarget()) return;

        languageDotCursor.DOKill();
        languageDotCursor.SetParent(languageDots[languageIndex].rectTransform, false);
        languageDotCursor.anchoredPosition = Vector2.zero;
    }

    /// <summary>
    /// 언어를 넘길 때의 피드백입니다. 이름은 누른 방향에서 정수 픽셀로 미끄러져 들어오며 금색에서 흰색으로 돌아오고,
    /// 점 커서는 새 점으로 미끄러집니다. (화살표 밀기는 UI_OptionSelector가 담당합니다)
    /// 텍스트에는 스케일과 알파 페이드를 쓰지 않습니다. (픽셀 폰트가 뭉개지고, 빠르게 넘길 때 화면이 깜빡임)
    /// </summary>
    private void PlayLanguageSwitchFeedback(int _direction)
    {
        ResetLanguageFeedback();

        float _dir = (0 < _direction) ? 1f : -1f;
        float _slide = Mathf.Round(languageSlideDistance);
        Sequence _seq = DOTween.Sequence();

        // 이름: 누른 방향에서 슬라이드 인 + 금색 -> 흰색 (알파는 항상 유지)
        EOptionLanguage _current = languageBindings[languageIndex].Language;
        for (int i = 0; i < languageLabels.Length; i++)
        {
            TextMeshProUGUI _label = languageLabels[i].label;
            if (null == _label || _current != languageLabels[i].language) continue;

            Vector2 _base = languageLabelBasePositions[i];
            Color _from = languageFlashColor;
            _from.a = languageLabelBaseColors[i].a;

            _label.rectTransform.anchoredPosition = new Vector2(_base.x + _dir * _slide, _base.y);
            _label.color = _from;
            _seq.Join(_label.rectTransform.DOAnchorPosX(_base.x, 0.14f, true).SetEase(Ease.OutBack));
            _seq.Join(_label.DOColor(languageLabelBaseColors[i], 0.22f).SetEase(Ease.OutQuad));
        }

        // 점 커서: 새 점의 자식으로 옮기되 월드 위치를 유지해 이전 위치에서 출발하고, 로컬 (0, 0)으로 미끄러진다
        if (true == HasLanguageDotCursorTarget())
        {
            languageDotCursor.SetParent(languageDots[languageIndex].rectTransform, true);
            _seq.Join(languageDotCursor.DOAnchorPos(Vector2.zero, 0.12f).SetEase(Ease.OutBack));
        }

        languageFeedbackTween = _seq;
    }

    private void CycleLanguage(int _delta)
    {
        int _count = languageBindings.Length;
        languageIndex = (languageIndex + _delta + _count) % _count;
        UpdateLanguageDisplay();

        // 옵션 화면의 언어 선택과 같이, 넘길 때마다 앱 언어를 바로 바꾼다. 제목 문구와 폰트(FontLocalizer)는
        // 기존 로컬라이징 시스템이 갱신하므로 선택한 언어로 실시간 표시된다.
        // (같은 언어면 SetLanguage가 아무것도 하지 않고, 바뀌면 설정에 바로 저장한다)
        SettingsManager.Instance.SetLanguage(languageBindings[languageIndex].Language);
        RefreshLocalizedTexts();

        PlayLanguageSwitchFeedback(_delta);
    }

    // 동의 패널로 넘어가는 연출이 도는 동안, 닫히는 동안, 이미 동의 단계인 동안에는 언어 입력을 무시한다.
    // 이 구간에서 선택기와 체크 버튼은 아직 살아 있어서 게임패드 입력이 그대로 들어오고, 그때마다
    // 전환 시퀀스가 Kill되고 처음부터 다시 재생되어 화면이 넘어가지 않는다.
    private bool IsLanguageInputBlocked()
    {
        return true == isTransitioning || true == isClosing || true == isConsentPhase;
    }

    /// <summary>
    /// 선택기 행에서 A/Enter(UI.Submit)를 누르면 체크 버튼으로 포커스(호버)를 넘기도록 Submit 트리거를 붙입니다.
    /// 공용 UI_OptionSelector는 Submit을 처리하지 않아 설정 화면의 선택기에는 영향이 없도록, 이 팝업의 선택기에만 붙입니다.
    /// </summary>
    private void BindLanguageSelectorSubmit()
    {
        EventTrigger _trigger = languageSelector.GetComponent<EventTrigger>();
        if (null == _trigger)
        {
            _trigger = languageSelector.gameObject.AddComponent<EventTrigger>();
        }

        for (int i = 0; i < _trigger.triggers.Count; i++)
        {
            if (EventTriggerType.Submit == _trigger.triggers[i].eventID) return;
        }

        AddTriggerEntry(_trigger, EventTriggerType.Submit, cachedOnLanguageSelectorSubmit);
    }

    /// <summary>
    /// 언어를 맞춘 뒤 선택기 행에서 A를 누르면 확정하지 않고 체크 버튼으로 호버만 옮깁니다. (확정은 체크 버튼에서 A를 한 번 더)
    /// 아래 키로 체크 버튼에 내려가 A를 누르는 기존 경로와 함께 쓸 수 있습니다.
    /// 체크 버튼이 꺼져 있거나 비활성이면 옮기지 않아, 선택이 null이 되어 패드가 먹통이 되는 일을 막습니다.
    /// </summary>
    private void HandleLanguageSelectorSubmit(BaseEventData _eventData)
    {
        if (null != _eventData) _eventData.Use();
        if (true == IsLanguageInputBlocked()) return;
        if (null == languageConfirmButton || false == languageConfirmButton.gameObject.activeInHierarchy || false == languageConfirmButton.interactable) return;

        FocusLanguageSelectable(languageConfirmButton);
    }

    private void HandleLanguagePrevClicked()
    {
        if (true == IsLanguageInputBlocked()) return;

        CycleLanguage(-1);
    }

    private void HandleLanguageNextClicked()
    {
        if (true == IsLanguageInputBlocked()) return;

        CycleLanguage(1);
    }

    private void Update()
    {
        HandleLanguageScroll();
        TrackGamepadFocus();
        RecoverLostGamepadFocus();
    }

    /// <summary>
    /// 패드 모드에서 현재 선택을 매 프레임 기억합니다. (패드 내비게이션으로 옮긴 선택은 FocusXxx를 거치지 않아 기록되지 않음)
    /// 마우스로 전환하는 순간에는 UI_MainMenu의 장치 전환 핸들러가 먼저 돌아 선택을 지워 버리므로,
    /// 전환 이벤트 안에서는 이미 늦어 이렇게 미리 기억해 둬야 패드로 돌아올 때 같은 자리에서 시작할 수 있습니다.
    /// 비활성인 확인 버튼은 기억하지 않습니다. (비활성 버튼에 포커스를 두면 패드 조작이 먹통이 됩니다)
    /// </summary>
    private void TrackGamepadFocus()
    {
        if (false == isInputAllowed || true == isTransitioning || true == isClosing) return;
        if (null == inputManager || false == inputManager.IsGamepadMode) return;
        if (null == EventSystem.current) return;

        GameObject _selected = EventSystem.current.currentSelectedGameObject;
        if (null == _selected) return;

        if (false == isConsentPhase)
        {
            if (null != languageSelector && _selected == languageSelector.gameObject)
            {
                lastFocusedLanguageSelectable = languageSelector;
            }
            else if (null != languageConfirmButton && _selected == languageConfirmButton.gameObject)
            {
                lastFocusedLanguageSelectable = languageConfirmButton;
            }
        }
        else
        {
            if (null != consentToggle && _selected == consentToggle.gameObject)
            {
                lastFocusedConsentSelectable = consentToggle;
            }
            else if (null != consentDisagreeToggle && _selected == consentDisagreeToggle.gameObject)
            {
                lastFocusedConsentSelectable = consentDisagreeToggle;
            }
            else if (null != confirmButton && _selected == confirmButton.gameObject && true == confirmButton.interactable)
            {
                lastFocusedConsentSelectable = confirmButton;
            }
        }
    }

    /// <summary>
    /// 패드 모드에서 선택이 사라지면(null이거나 꺼진 오브젝트) 현재 단계의 기본 대상으로 포커스를 다시 잡습니다.
    /// 선택이 없으면 패드 입력이 어디에도 닿지 않아 조작이 완전히 먹통이 되므로(게임패드 가이드 3-8), 매 프레임 확인합니다.
    /// 전환 중이거나 닫는 중, 입력이 아직 열리지 않은 때는 각 전환 콜백이 포커스를 잡으므로 건드리지 않습니다.
    /// </summary>
    private void RecoverLostGamepadFocus()
    {
        if (false == isInputAllowed || true == isTransitioning || true == isClosing) return;
        if (null == inputManager || false == inputManager.IsGamepadMode) return;
        if (null == EventSystem.current) return;

        // 열기/전환 연출이 도는 동안은 연출 완료 콜백(HandleShowCompleted 등)이 포커스를 잡는다.
        if (null != panelTransitionTween && true == panelTransitionTween.IsActive()) return;

        GameObject _selected = EventSystem.current.currentSelectedGameObject;
        if (null != _selected && true == _selected.activeInHierarchy) return;

        if (false == IsActive) return;

        if (false == isConsentPhase)
        {
            FocusLanguageSelectable(GetDefaultLanguageSelectable());
        }
        else
        {
            // 복구는 유저가 조작한 포커스 이동이 아니므로 hover음은 내지 않는다.
            suppressNextConsentSelectAudio = true;
            FocusConsentItem(GetDefaultConsentSelectable());
            suppressNextConsentSelectAudio = false;
        }
    }

    /// <summary>
    /// 언어 단계에서 마우스 휠로 언어를 넘깁니다. 휠을 위로 굴리면 이전(왼쪽), 아래로 굴리면 다음(오른쪽) 언어입니다.
    /// 팝업이 화면을 덮는 모달이라 커서 위치와 상관없이 받습니다.
    /// </summary>
    private void HandleLanguageScroll()
    {
        if (false == isInputAllowed || true == IsLanguageInputBlocked()) return;

        // 언어 패널은 되돌아오는 페이드인이 끝날 때까지 interactable이 꺼져 있다. (HandleLanguagePanelReturned)
        if (null == languagePanel || false == languagePanel.interactable) return;

        Mouse _mouse = Mouse.current;
        if (null == _mouse) return;

        float _scrollY = _mouse.scroll.ReadValue().y;
        if (0f == _scrollY) return;

        if (Time.unscaledTime < nextLanguageScrollTime) return;
        nextLanguageScrollTime = Time.unscaledTime + LANGUAGE_SCROLL_INTERVAL;

        StepLanguageByScroll((0f < _scrollY) ? -1 : 1);
    }

    /// <summary>
    /// 선택기의 화살표 버튼을 누른 것과 똑같이 처리해, 클릭음·화살표 밀기·이름 슬라이드 연출이 키보드 좌우 입력과 같게 나오게 합니다.
    /// (UI_OptionSelector.OnMove와 같은 경로)
    /// </summary>
    private void StepLanguageByScroll(int _direction)
    {
        UI_OptionButton _arrow = null;
        if (null != languageSelector)
        {
            _arrow = (0 > _direction) ? languageSelector.LeftArrowButton : languageSelector.RightArrowButton;
        }

        if (null != _arrow && true == _arrow.IsInteractable)
        {
            _arrow.OnPointerClick(null);
            return;
        }

        // 화살표 버튼이 없는 프리팹이면 선택기 콜백을 직접 부른다. (UI_OptionSelector.OnMove의 대체 경로와 같다)
        Sound.PlayUI(SoundID.OptionClick);
        if (0 > _direction)
        {
            HandleLanguagePrevClicked();
        }
        else
        {
            HandleLanguageNextClicked();
        }
    }

    private void InitConsentPanel()
    {
        isInternalToggleUpdating = true;
        if (null != consentToggle)
        {
            consentToggle.isOn = false;
            consentToggle.onValueChanged.RemoveListener(HandleConsentToggleValueChanged);
            consentToggle.onValueChanged.AddListener(HandleConsentToggleValueChanged);
            BindConsentToggleTriggers(consentToggle, consentToggleLabel);
        }

        if (null != consentDisagreeToggle)
        {
            consentDisagreeToggle.isOn = false;
            consentDisagreeToggle.onValueChanged.RemoveListener(HandleConsentDisagreeToggleValueChanged);
            consentDisagreeToggle.onValueChanged.AddListener(HandleConsentDisagreeToggleValueChanged);
            BindConsentToggleTriggers(consentDisagreeToggle, consentDisagreeToggleLabel);
        }
        isInternalToggleUpdating = false;

        if (null != confirmButton)
        {
            // 클릭음은 기본값(OptionClick)을 쓴다. 안내판의 확인 버튼과 같게 클릭음 + 닫기음(Close의 ResultUIClose) 순으로 울린다.
            // 닫기가 시작되면 SetInteractable(false)로 버튼이 막히므로 재입력으로 확인음이 겹쳐 울리지 않는다.
            confirmButton.Initialize(inputManager, cursorBoxUI, HandleConfirmButtonClicked);
        }

        UpdateConfirmButtonState(true);
    }

    private void BindConsentToggleTriggers(Toggle _toggle, TextMeshProUGUI _label)
    {
        if (null == _toggle) return;

        BindSingleToggleEvents(_toggle.gameObject, _toggle, _label, false);

        if (null != _label)
        {
            _label.raycastTarget = true;
            BindSingleToggleEvents(_label.gameObject, _toggle, _label, true);
        }
    }

    private void BindSingleToggleEvents(GameObject _targetGo, Toggle _toggle, TextMeshProUGUI _label, bool _isLabel)
    {
        if (null == _targetGo) return;

        EventTrigger _trigger = _targetGo.GetComponent<EventTrigger>();
        if (null == _trigger)
        {
            _trigger = _targetGo.AddComponent<EventTrigger>();
        }
        else
        {
            _trigger.triggers.Clear();
        }

        AddTriggerEntry(_trigger, EventTriggerType.PointerEnter, (_eventData) =>
        {
            bool _isNewHover = (hoveredConsentToggle != _toggle);
            hoveredConsentToggle = _toggle;
            if (null != inputManager && true == inputManager.IsGamepadMode) return;
            if (true == _isNewHover)
            {
                Sound.PlayUI(SoundID.ResultUIHover);
                ShowConsentToggleCursor(_toggle, _label);
            }
        });

        AddTriggerEntry(_trigger, EventTriggerType.PointerExit, (_eventData) =>
        {
            if (_eventData is PointerEventData _ped && null != _ped.pointerCurrentRaycast.gameObject)
            {
                GameObject _nextGo = _ped.pointerCurrentRaycast.gameObject;
                if (_nextGo == _toggle.gameObject || (null != _label && _nextGo == _label.gameObject) || _nextGo.transform.IsChildOf(_toggle.transform))
                {
                    return;
                }
            }

            if (hoveredConsentToggle == _toggle)
            {
                hoveredConsentToggle = null;
            }
            if (null != inputManager && true == inputManager.IsGamepadMode) return;
            HideConsentToggleCursor(_toggle);
        });

        if (true == _isLabel)
        {
            AddTriggerEntry(_trigger, EventTriggerType.PointerClick, (_eventData) =>
            {
                if (null != inputManager && true == inputManager.IsGamepadMode) return;
                _toggle.isOn = !_toggle.isOn;
            });
        }
        else
        {
            AddTriggerEntry(_trigger, EventTriggerType.Select, (_eventData) =>
            {
                if (null != inputManager && false == inputManager.IsGamepadMode) return;
                if (false == suppressNextConsentSelectAudio)
                {
                    Sound.PlayUI(SoundID.ResultUIHover);
                }
                suppressNextConsentSelectAudio = false;
                ShowConsentToggleCursor(_toggle, _label);
            });

            AddTriggerEntry(_trigger, EventTriggerType.Deselect, (_eventData) =>
            {
                if (null != inputManager && false == inputManager.IsGamepadMode) return;
                HideConsentToggleCursor(_toggle);
            });
        }
    }

    private void AddTriggerEntry(EventTrigger _trigger, EventTriggerType _type, UnityEngine.Events.UnityAction<BaseEventData> _callback)
    {
        if (null == _trigger || null == _callback) return;

        EventTrigger.Entry _entry = new EventTrigger.Entry();
        _entry.eventID = _type;
        _entry.callback.AddListener(_callback);
        _trigger.triggers.Add(_entry);
    }

    private void HandleConsentToggleValueChanged(bool _isOn)
    {
        if (true == isInternalToggleUpdating) return;

        Sound.PlayUI(SoundID.OptionClick);
        if (true == _isOn)
        {
            if (null != consentDisagreeToggle && true == consentDisagreeToggle.isOn)
            {
                isInternalToggleUpdating = true;
                consentDisagreeToggle.isOn = false;
                isInternalToggleUpdating = false;
            }
        }
        UpdateConfirmButtonState();
    }

    private void HandleConsentDisagreeToggleValueChanged(bool _isOn)
    {
        if (true == isInternalToggleUpdating) return;

        Sound.PlayUI(SoundID.OptionClick);
        if (true == _isOn)
        {
            if (null != consentToggle && true == consentToggle.isOn)
            {
                isInternalToggleUpdating = true;
                consentToggle.isOn = false;
                isInternalToggleUpdating = false;
            }
        }
        UpdateConfirmButtonState();
    }

    private void UpdateConfirmButtonState(bool _instant = false)
    {
        bool _hasSelection = (null != consentToggle && true == consentToggle.isOn)
            || (null != consentDisagreeToggle && true == consentDisagreeToggle.isOn);

        if (null != confirmButton)
        {
            confirmButton.SetInteractable(_hasSelection, _instant);
        }

        UpdateConsentToggleTextColors();
        UpdateConsentNavigations();
    }

    private void UpdateConsentToggleTextColors()
    {
        if (null != consentToggleLabel && null != consentToggle)
        {
            consentToggleLabel.color = (true == consentToggle.isOn)
                ? consentSelectedTextColor
                : consentNormalTextColor;
        }

        if (null != consentDisagreeToggleLabel && null != consentDisagreeToggle)
        {
            consentDisagreeToggleLabel.color = (true == consentDisagreeToggle.isOn)
                ? consentSelectedTextColor
                : consentNormalTextColor;
        }
    }

    public void Show(Action _onCompleted, bool _allowInput = true)
    {
        onCompletedCallback = _onCompleted;
        isConsentPhase = false;
        isInputAllowed = _allowInput;
        isClosing = false;
        isTransitioning = false;
        suppressNextConsentSelectAudio = false;
        gameObject.SetActive(true);
        depthController?.RegisterView(this);

        if (true == _allowInput)
        {
            Sound.PlayUI(SoundID.ResultUIOpen);
            SetInputInteractable(true);
        }
        else
        {
            SetInputInteractable(false);
        }

        if (null != inputManager)
        {
            inputManager.SetInputMode(EInputMode.UI);
            if (null != inputManager.inputReader && null != cachedOnDeviceChanged)
            {
                inputManager.inputReader.InputDeviceChangedEvent -= cachedOnDeviceChanged;
                inputManager.inputReader.InputDeviceChangedEvent += cachedOnDeviceChanged;
            }
        }

        // 1단계 언어 패널 먼저 활성화
        if (null != languagePanel)
        {
            languagePanel.gameObject.SetActive(true);
            languagePanel.alpha = 1f;
            languagePanel.interactable = _allowInput;
            languagePanel.blocksRaycasts = _allowInput;
        }

        if (null != consentPanel)
        {
            consentPanel.gameObject.SetActive(false);
            consentPanel.alpha = 0f;
            consentPanel.blocksRaycasts = false;
        }

        if (null != confirmButton)
        {
            confirmButton.gameObject.SetActive(false);
        }

        SetupSpatialNavigations();
        RefreshLocalizedTexts();

        // 처음 보여줄 언어를 정한다. 선택은 체크 버튼을 눌러야 적용된다.
        languageIndex = ResolveInitialLanguageIndex();
        UpdateLanguageDisplay();
        ResetLanguageFeedback();
        SnapLanguageDotCursor();
        lastFocusedLanguageSelectable = languageSelector;

        if (null != languageConfirmButton)
        {
            languageConfirmButton.SetInteractable(true, true);
        }

        // 루트 페이드인 및 슬라이드 연출
        KillTransition();
        Sequence _seq = DOTween.Sequence();
        if (null != rootCanvasGroup)
        {
            _seq.Join(rootCanvasGroup.DOFade(1f, fadeDuration).SetEase(openEase));
        }
        if (null != windowRoot)
        {
            windowRoot.DOKill();
            windowRoot.anchoredPosition = new Vector2(originalWindowPos.x, originalWindowPos.y - slideOffset);
            _seq.Join(windowRoot.DOAnchorPosY(originalWindowPos.y, fadeDuration).SetEase(openEase));
        }
        if (null != backgroundDimmer)
        {
            backgroundDimmer.DOKill();
            backgroundDimmer.gameObject.SetActive(true);
            Color _dimColor = backgroundDimmer.color;
            _dimColor.a = 0f;
            backgroundDimmer.color = _dimColor;
            _seq.Join(backgroundDimmer.DOFade(dimmerTargetAlpha, fadeDuration).SetEase(openEase));
        }
        _seq.OnComplete(HandleShowCompleted);
        _seq.SetTarget(this);
        panelTransitionTween = _seq;
    }

    public void ActivateInput()
    {
        if (true == isInputAllowed) return;

        isInputAllowed = true;
        Sound.PlayUI(SoundID.ResultUIOpen);
        SetInputInteractable(true);

        if (null != languagePanel && false == isConsentPhase)
        {
            languagePanel.interactable = true;
            languagePanel.blocksRaycasts = true;
        }
        else if (null != consentPanel && true == isConsentPhase)
        {
            consentPanel.interactable = true;
            consentPanel.blocksRaycasts = true;
        }

        if (null != inputManager && true == inputManager.IsGamepadMode)
        {
            if (false == isConsentPhase)
            {
                FocusLanguageSelectable(GetDefaultLanguageSelectable());
            }
            else
            {
                FocusConsentItem(lastFocusedConsentSelectable ?? (Selectable)consentToggle);
            }
        }
        else if (null != EventSystem.current)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }
    }

    private void SetInputInteractable(bool _interactable)
    {
        if (null != rootCanvasGroup)
        {
            rootCanvasGroup.interactable = _interactable;
            rootCanvasGroup.blocksRaycasts = _interactable;
        }
    }

    private void HandleShowCompleted()
    {
        if (false == isInputAllowed)
        {
            ActivateInput();
            return;
        }

        if (null != inputManager && true == inputManager.IsGamepadMode)
        {
            FocusLanguageSelectable(GetDefaultLanguageSelectable());
        }
        else if (null != EventSystem.current)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }
    }

    /// <summary>패드 포커스를 둘 언어 단계의 기본 대상입니다. 마지막으로 포커스했던 것이 살아 있으면 그것, 아니면 선택기 행입니다.</summary>
    private Selectable GetDefaultLanguageSelectable()
    {
        if (null != lastFocusedLanguageSelectable && true == lastFocusedLanguageSelectable.gameObject.activeInHierarchy)
        {
            return lastFocusedLanguageSelectable;
        }

        return languageSelector;
    }

    private void FocusLanguageSelectable(Selectable _target)
    {
        if (null == _target) return;
        lastFocusedLanguageSelectable = _target;

        if (null == EventSystem.current) return;

        if (EventSystem.current.currentSelectedGameObject != _target.gameObject)
        {
            EventSystem.current.SetSelectedGameObject(_target.gameObject);
            return;
        }

        // 이미 선택된 대상이면 OnSelect가 다시 오지 않으므로 커서와 포커스 표시를 직접 다시 띄운다.
        if (_target == languageSelector)
        {
            languageSelector.ShowCursor();
            languageSelector.ApplyFocusVisual(true);
        }
        else if (_target == languageConfirmButton)
        {
            languageConfirmButton.ForceHover();
        }
    }

    /// <summary>
    /// 패드 포커스를 둘 약관 단계의 기본 대상입니다. 마지막으로 포커스했던 것이 살아 있고 조작 가능하면 그것, 아니면 첫 토글입니다.
    /// (비활성인 확인 버튼에 포커스를 두면 패드 조작이 먹통이 됩니다)
    /// </summary>
    private Selectable GetDefaultConsentSelectable()
    {
        Selectable _last = lastFocusedConsentSelectable;
        if (null != _last && true == _last.gameObject.activeInHierarchy && true == _last.interactable)
        {
            return _last;
        }

        return consentToggle;
    }

    private void FocusConsentItem(Selectable _target)
    {
        if (null == _target) return;
        lastFocusedConsentSelectable = _target;

        if (_target == consentToggle)
        {
            if (null != confirmButton) confirmButton.ForceUnhover();
            HideConsentToggleCursor(consentDisagreeToggle);
            ShowConsentToggleCursor(consentToggle, consentToggleLabel);
        }
        else if (_target == consentDisagreeToggle)
        {
            if (null != confirmButton) confirmButton.ForceUnhover();
            HideConsentToggleCursor(consentToggle);
            ShowConsentToggleCursor(consentDisagreeToggle, consentDisagreeToggleLabel);
        }
        else if (_target == confirmButton)
        {
            HideConsentToggleCursor();
            if (null != confirmButton && null != EventSystem.current && EventSystem.current.currentSelectedGameObject == _target.gameObject)
            {
                confirmButton.ForceHover();
            }
        }

        if (null != EventSystem.current)
        {
            if (EventSystem.current.currentSelectedGameObject != _target.gameObject)
            {
                EventSystem.current.SetSelectedGameObject(_target.gameObject);
            }
        }
    }

    private void ShowConsentToggleCursor(Toggle _toggle, TextMeshProUGUI _label)
    {
        if (null == cursorBoxUI || null == _toggle) return;

        RectTransform _rect = _toggle.GetComponent<RectTransform>();
        if (null == _rect) return;

        float _width = (_rect.rect.width > 0f) ? _rect.rect.width : 160f;
        Vector2 _size = new Vector2(_width + 12f, 28f);

        cursorBoxUI.Show(_rect, _size, Vector2.zero, CursorMotionSettings.RowSubtle);
    }

    private void HideConsentToggleCursor(Toggle _toggle = null)
    {
        if (null == cursorBoxUI) return;

        if (null != _toggle)
        {
            RectTransform _rect = _toggle.GetComponent<RectTransform>();
            if (null != _rect)
            {
                cursorBoxUI.Hide(_rect);
                return;
            }
        }

        if (null != consentToggle)
        {
            RectTransform _rect1 = consentToggle.GetComponent<RectTransform>();
            if (null != _rect1) cursorBoxUI.Hide(_rect1);
        }
        if (null != consentDisagreeToggle)
        {
            RectTransform _rect2 = consentDisagreeToggle.GetComponent<RectTransform>();
            if (null != _rect2) cursorBoxUI.Hide(_rect2);
        }
    }


    private void HandleLanguageConfirmClicked()
    {
        if (true == IsLanguageInputBlocked()) return;

        // 메인 메뉴 버튼/안내판의 확인과 같이, 버튼의 클릭음(OptionClick)에 메인 메뉴 클릭음(MainClick)을 함께 울린다.
        Sound.PlayUI(SoundID.MainClick);

        isTransitioning = true;
        ResetLanguageFeedback();

        // 1. 선택한 언어 확정. 넘기는 동안 이미 적용되어 있으므로 보통은 아무 일도 하지 않는다.
        EOptionLanguage _selected = languageBindings[languageIndex].Language;
        SettingsManager.Instance.SetLanguage(_selected);

        RefreshLocalizedTexts();

        // 2. 언어 패널 -> 약관 동의 패널 전환
        TransitionToConsentPanel();
    }

    private void TransitionToConsentPanel()
    {
        KillTransition();
        isConsentPhase = true;

        if (null != languagePanel)
        {
            // blocksRaycasts는 마우스 클릭만 막는다. 게임패드 Submit은 Selectable의
            // IsInteractable()만 보므로 interactable까지 꺼야 실제로 입력이 차단된다.
            languagePanel.interactable = false;
            languagePanel.blocksRaycasts = false;
        }

        Sequence _seq = DOTween.Sequence();

        if (null != languagePanel)
        {
            _seq.Append(languagePanel.DOFade(0f, fadeDuration * 0.7f).SetEase(Ease.InQuad));
        }

        _seq.AppendCallback(SetupConsentPanelOnTransition);

        if (null != consentPanel)
        {
            _seq.Append(consentPanel.DOFade(1f, fadeDuration * 0.7f).SetEase(Ease.OutQuad));
        }

        _seq.OnComplete(HandleConsentPanelShown);
        _seq.SetTarget(this);
        panelTransitionTween = _seq;
    }

    private void SetupConsentPanelOnTransition()
    {
        if (null != languagePanel) languagePanel.gameObject.SetActive(false);
        if (null != consentPanel)
        {
            consentPanel.gameObject.SetActive(true);
            consentPanel.alpha = 0f;
            consentPanel.interactable = true;
            consentPanel.blocksRaycasts = true;
        }
        if (null != confirmButton)
        {
            confirmButton.gameObject.SetActive(true);
        }

        isInternalToggleUpdating = true;
        if (null != consentToggle) consentToggle.isOn = false;
        if (null != consentDisagreeToggle) consentDisagreeToggle.isOn = false;
        isInternalToggleUpdating = false;

        UpdateConfirmButtonState(true);

        FitConsentPanelToVisibleWidth();
        SnapConsentTogglesPixelPerfect();

        Sound.PlayUI(SoundID.ResultUIOpen);
    }

    private void HandleConsentPanelShown()
    {
        isTransitioning = false;
        if (null != inputManager && true == inputManager.IsGamepadMode)
        {
            // 패널이 열리며 자동으로 잡는 첫 포커스에서는 hover음을 내지 않는다.
            // SetSelectedGameObject가 Select 이벤트를 동기로 발생시키므로 이 구간만 감싸면 된다.
            // 미리 세워 두면 Select 트리거가 마우스 모드에서 플래그를 소비하기 전에 반환해
            // true로 남고, 나중에 패드로 바꿨을 때 첫 hover음이 대신 사라진다.
            suppressNextConsentSelectAudio = true;
            FocusConsentItem(lastFocusedConsentSelectable ?? (Selectable)consentToggle);
            suppressNextConsentSelectAudio = false;
        }
    }

    /// <summary>
    /// 약관 동의 패널에서 취소 키(ESC / 패드 B)를 눌렀을 때 언어 선택 패널로 되돌아갑니다.
    /// TransitionToConsentPanel의 역순 연출이며, 선택기는 방금 고른 언어를 그대로 보여줍니다.
    /// </summary>
    private void TransitionToLanguagePanel()
    {
        KillTransition();
        isTransitioning = true;

        // 페이드아웃 동안 약관 쪽 입력을 끊는다. 확인 버튼은 ConsentPanel의 자식이 아니라 형제라
        // 패널의 CanvasGroup이 막아주지 않으므로 따로 내리고(내부에서 ForceUnhover까지 처리),
        // 선택도 비워서 게임패드 Submit이 토글에 들어가지 않게 한다.
        if (null != consentPanel)
        {
            consentPanel.interactable = false;
            consentPanel.blocksRaycasts = false;
        }
        if (null != confirmButton)
        {
            confirmButton.SetInteractable(false);
        }
        if (null != EventSystem.current)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }
        hoveredConsentToggle = null;
        ForceUnhoverAll();

        Sound.PlayUI(SoundID.ResultUIClose);

        Sequence _seq = DOTween.Sequence();

        if (null != consentPanel)
        {
            _seq.Append(consentPanel.DOFade(0f, fadeDuration * 0.7f).SetEase(Ease.InQuad));
        }

        _seq.AppendCallback(SetupLanguagePanelOnReturn);

        if (null != languagePanel)
        {
            _seq.Append(languagePanel.DOFade(1f, fadeDuration * 0.7f).SetEase(Ease.OutQuad));
        }

        _seq.OnComplete(HandleLanguagePanelReturned);
        _seq.SetTarget(this);
        panelTransitionTween = _seq;
    }

    private void SetupLanguagePanelOnReturn()
    {
        // 약관 단계 표시를 여기서 내린다. 페이드아웃 도중에 내리면 그 사이 언어 입력 차단
        // (IsLanguageInputBlocked)과 장치 전환 처리가 아직 꺼져 있는 언어 패널을 대상으로 동작한다.
        isConsentPhase = false;

        if (null != consentPanel) consentPanel.gameObject.SetActive(false);
        if (null != confirmButton) confirmButton.gameObject.SetActive(false);

        if (null != languagePanel)
        {
            // 입력은 페이드인이 끝난 HandleLanguagePanelReturned에서 연다. 여기서 열면 그 사이 클릭이
            // isTransitioning에 막혀 클릭음만 나고 아무 일도 일어나지 않는다.
            languagePanel.gameObject.SetActive(true);
            languagePanel.alpha = 0f;
            languagePanel.interactable = false;
            languagePanel.blocksRaycasts = false;
        }

        // 패널이 꺼져 있던 동안 멈춘 연출이 있을 수 있으니 이름/점 커서를 현재 언어 기준으로 다시 맞춘다.
        UpdateLanguageDisplay();
        ResetLanguageFeedback();
        SnapLanguageDotCursor();

        // 되돌아온 목적은 언어를 다시 고르는 것이므로 패드 포커스는 체크 버튼이 아니라 선택기에서 시작한다.
        lastFocusedLanguageSelectable = languageSelector;

        // 다시 약관으로 넘어가면 토글이 모두 꺼진 상태로 초기화되므로(SetupConsentPanelOnTransition),
        // 지난번 포커스가 비활성 확인 버튼에 남아 있으면 첫 포커스가 그리로 가 버린다.
        lastFocusedConsentSelectable = null;
    }

    private void HandleLanguagePanelReturned()
    {
        isTransitioning = false;
        if (null != languagePanel)
        {
            languagePanel.interactable = true;
            languagePanel.blocksRaycasts = true;
        }

        if (null != inputManager && true == inputManager.IsGamepadMode)
        {
            FocusLanguageSelectable(GetDefaultLanguageSelectable());
        }
    }

    private void HandleConfirmButtonClicked()
    {
        // 닫기 연출 중 재입력 무시. 그냥 두면 확인음이 겹쳐 울리고 닫기 시퀀스가 매번
        // 다시 시작되어 팝업이 사라지지 않는다.
        if (true == isClosing) return;

        if (null != consentToggle && true == consentToggle.isOn)
        {
            SettingsManager.Instance.SetDataConsent(EDataConsent.Granted);
        }
        else if (null != consentDisagreeToggle && true == consentDisagreeToggle.isOn)
        {
            SettingsManager.Instance.SetDataConsent(EDataConsent.Declined);
        }
        else
        {
            return;
        }

        // 메인 메뉴 안내판의 확인(UI_MainMenu.ExecuteNewGame)과 같이, 버튼의 클릭음(OptionClick)과 닫기음(Close의 ResultUIClose)에
        // 메인 메뉴 클릭음(MainClick)을 함께 울린다. 확정되지 않는 경우(선택 없음/닫는 중)에는 위에서 이미 반환한다.
        Sound.PlayUI(SoundID.MainClick);

        Close();
    }

    public void Close()
    {
        if (true == isClosing) return;
        isClosing = true;
        depthController?.UnregisterView(this);

        KillTransition();

        // 확인 버튼은 연출이 끝나는 HandleCloseCompleted에서야 비활성화된다. 그때까지
        // 게임패드 Submit이 들어오지 않도록 interactable도 함께 내린다.
        SetInputInteractable(false);
        if (null != confirmButton)
        {
            confirmButton.SetInteractable(false);
        }

        if (null != cursorBoxUI)
        {
            cursorBoxUI.Hide();
        }

        Sound.PlayUI(SoundID.ResultUIClose);

        Sequence _seq = DOTween.Sequence();
        if (null != rootCanvasGroup)
        {
            _seq.Join(rootCanvasGroup.DOFade(0f, fadeDuration).SetEase(closeEase));
        }
        if (null != windowRoot)
        {
            windowRoot.DOKill();
            float _targetY = originalWindowPos.y - slideOffset;
            _seq.Join(windowRoot.DOAnchorPosY(_targetY, fadeDuration).SetEase(closeEase));
        }
        if (null != backgroundDimmer)
        {
            _seq.Join(backgroundDimmer.DOFade(0f, fadeDuration).SetEase(closeEase));
        }

        _seq.OnComplete(HandleCloseCompleted);
        _seq.SetTarget(this);
        panelTransitionTween = _seq;
    }

    private void HandleCloseCompleted()
    {
        if (null != confirmButton)
        {
            confirmButton.gameObject.SetActive(false);
        }

        if (null != backgroundDimmer)
        {
            backgroundDimmer.gameObject.SetActive(false);
        }

        if (null != inputManager)
        {
            if (null != inputManager.inputReader && null != cachedOnDeviceChanged)
            {
                inputManager.inputReader.InputDeviceChangedEvent -= cachedOnDeviceChanged;
            }
            inputManager.SetInputMode(EInputMode.Gameplay);
        }

        isConsentPhase = false;
        isClosing = false;
        gameObject.SetActive(false);

        Action _cb = onCompletedCallback;
        onCompletedCallback = null;
        if (null != _cb)
        {
            _cb.Invoke();
        }
    }

    private void RefreshLocalizedTexts()
    {
        if (null == localizationManager) return;

        if (null != languageTitleText)
        {
            string _title = localizationManager.GetText(LocKeys.OptionUI.language);
            if (false == string.IsNullOrEmpty(_title)) languageTitleText.text = _title;
        }

        if (null != consentTitleText)
        {
            string _txt = localizationManager.GetText(MAIN_MENU_JSON_ID, 101);
            if (false == string.IsNullOrEmpty(_txt)) consentTitleText.text = _txt;
        }

        if (null != consentDescText)
        {
            string _txt = localizationManager.GetText(MAIN_MENU_JSON_ID, 102);
            if (false == string.IsNullOrEmpty(_txt)) consentDescText.text = _txt;
        }

        if (null != consentToggleLabel)
        {
            string _txt = localizationManager.GetText(MAIN_MENU_JSON_ID, 103);
            if (false == string.IsNullOrEmpty(_txt)) consentToggleLabel.text = _txt;
        }

        if (null != consentDisagreeToggleLabel)
        {
            string _txt = localizationManager.GetText(MAIN_MENU_JSON_ID, 105);
            if (false == string.IsNullOrEmpty(_txt)) consentDisagreeToggleLabel.text = _txt;
        }

        FitConsentPanelToVisibleWidth();
        SnapConsentTogglesPixelPerfect();
    }

    // 좁은 화면 맞춤 값. 패널 테두리와 화면 끝 사이 여백(가로·세로), 패널 안쪽 좌우 여백을 줄이는 양,
    // 세로가 넘칠 때만 줄이는 위아래 안쪽 여백의 최대치(위 40 → 18이면 제목이 테두리 아래 9px), 화면 위아래 여백.
    // 그래도 넘칠 때만 쓰는 마지막 단계 값: 확인 버튼 위 간격(10)·항목 간격(20, 두 토글 줄 사이 거리이기도 해서 16까지만)·위 여백 추가 축소량.
    private const float ConsentNarrowEdgeMargin = 8f;
    private const int ConsentNarrowSidePaddingCut = 8;
    private const int ConsentNarrowMaxVerticalPaddingCut = 22;
    private const float ConsentNarrowEdgeMarginY = 4f;
    private const int ConsentNarrowMaxStackSpacingCut = 6;
    private const int ConsentNarrowMaxSpacingCut = 4;
    private const int ConsentNarrowMaxExtraTopPaddingCut = 12;
    // 위 단계를 다 써도 세로가 넘칠 때만: 화면 끝 여백과 패널 안쪽 좌우 여백을 더 줄여 글 칸을 넓힌다(줄 수를 줄이려고).
    private const float ConsentNarrowLastEdgeMargin = 4f;
    private const int ConsentNarrowLastSidePaddingCut = 4;
    // 그래도 넘칠 때 본문 줄 간격을 줄이는 하한. (라틴 글꼴 12px의 원래 줄 간격)
    private const int ConsentNarrowMinLinePitch = 16;
    private float consentDescBaseLineSpacing = float.NaN;
    private float consentBaseSpacing = -1f;
    private float consentStackBaseSpacing = -1f;
    private float consentTitleBaseWidth = -1f;
    private float consentDescBaseWidth = -1f;
    private RectOffset consentBasePadding;

    // 동의 패널이 떠 있는 동안 화면 크기가 바뀌면(Alt+Enter로 창모드 ↔ 전체화면 등) 다시 맞춘다. 이 창은 캔버스 전체로
    // 늘어나 있어 캔버스 크기가 바뀔 때 불린다. 언어를 바꿀 때(RefreshLocalizedTexts)와 같은 순서로 맞추고 토글을 픽셀에 붙인다.
    private void OnRectTransformDimensionsChange()
    {
        if (null == consentPanel || false == consentPanel.gameObject.activeInHierarchy)
            return;

        FitConsentPanelToVisibleWidth();
        SnapConsentTogglesPixelPerfect();
    }

    /// <summary>
    /// 좁은 화면(보이는 가로 640 미만)에서 동의 패널이 화면 밖으로 나가지 않게 맞춥니다.
    ///  1) 원래 크기로 화면에 들어가면 그대로 둡니다. (기준 화면 16:9·16:10·울트라와이드 포함)
    ///  2) 넘치면 패널 안쪽 좌우 여백을 20 → 12로 줄이고, 제목·본문 칸 폭을 화면에 맞춰 줄바꿈합니다. 글자 크기는 그대로입니다.
    ///     패널 폭은 레이아웃(VerticalLayoutGroup + ContentSizeFitter)이 글 칸 폭 + 좌우 여백으로 정하고, 칸 폭은 짝수로 맞춰
    ///     가운데 정렬된 패널 끝이 반 픽셀에 걸리지 않게 합니다.
    ///  3) 줄이 늘어(또는 화면 세로가 짧아) 확인 버튼까지 화면 세로를 넘으면, 넘친 만큼만 위아래 안쪽 여백을 줄입니다(최대 22씩, 러시아어처럼 본문이 9줄일 때).
    ///  4) 그래도 넘치면 확인 버튼 위 간격, 항목 사이 간격, 위 여백 순으로 조금씩 더 줄입니다. (아래 본문 참고)
    ///  5) 800×600(보이는 400×300)처럼 그래도 넘치면 글 칸을 16 넓혀 줄 수를 줄여 보고, 6) 그래도 넘치면 본문 줄 간격을 16까지 줄입니다.
    /// 기준 화면에서는 여백·간격·칸 폭이 모두 프리팹 값 그대로이며 값이 같으면 쓰지 않습니다.
    /// </summary>
    private void FitConsentPanelToVisibleWidth()
    {
        if (null == consentPanel) return;
        VerticalLayoutGroup _layout = consentPanel.GetComponent<VerticalLayoutGroup>();
        if (null == _layout) return;

        if (0f > consentTitleBaseWidth && null != consentTitleText) consentTitleBaseWidth = consentTitleText.rectTransform.sizeDelta.x;
        if (0f > consentDescBaseWidth && null != consentDescText) consentDescBaseWidth = consentDescText.rectTransform.sizeDelta.x;
        if (null == consentBasePadding) consentBasePadding = new RectOffset(_layout.padding.left, _layout.padding.right, _layout.padding.top, _layout.padding.bottom);

        RectTransform _rootRect = NarrowScreenLayout.FindRootCanvasRect(transform);
        float _baseTextWidth = Mathf.Max(consentTitleBaseWidth, consentDescBaseWidth);
        float _visibleWidth = NarrowScreenLayout.GetVisibleRect(_rootRect).width;
        bool _bNarrowScreen = 0f < NarrowScreenLayout.GetShortfall(_rootRect);
        bool _bNarrowed = true == _bNarrowScreen
            && _baseTextWidth + consentBasePadding.horizontal > _visibleWidth - (ConsentNarrowEdgeMargin * 2f);

        int _left = consentBasePadding.left;
        int _right = consentBasePadding.right;
        float _maxTextWidth = float.MaxValue;
        if (true == _bNarrowed)
        {
            _left = Mathf.Max(0, _left - ConsentNarrowSidePaddingCut);
            _right = Mathf.Max(0, _right - ConsentNarrowSidePaddingCut);
            _maxTextWidth = NarrowScreenLayout.FloorToEven(_visibleWidth - (ConsentNarrowEdgeMargin * 2f) - (_left + _right));
        }

        SetConsentTextWidth(consentTitleText, consentTitleBaseWidth, _maxTextWidth);
        SetConsentTextWidth(consentDescText, consentDescBaseWidth, _maxTextWidth);
        SetConsentPadding(_layout, _left, _right, consentBasePadding.top, consentBasePadding.bottom);
        if (null != consentDescText)
        {
            if (float.IsNaN(consentDescBaseLineSpacing)) consentDescBaseLineSpacing = consentDescText.lineSpacing;
            SetConsentDescLineSpacing(consentDescBaseLineSpacing);
        }

        RectTransform _stack = consentPanel.transform.parent as RectTransform;
        VerticalLayoutGroup _stackLayout = (null != _stack) ? _stack.GetComponent<VerticalLayoutGroup>() : null;
        if (0f > consentBaseSpacing) consentBaseSpacing = _layout.spacing;
        if (0f > consentStackBaseSpacing && null != _stackLayout) consentStackBaseSpacing = _stackLayout.spacing;
        SetLayoutSpacing(_layout, consentBaseSpacing);
        if (null != _stackLayout) SetLayoutSpacing(_stackLayout, consentStackBaseSpacing);

        // 세로 맞춤은 가로를 좁히지 않은 좁은 화면에서도 본다. 2240×1260(보이는 560×315)처럼 가로는 원래 폭으로 들어가도
        // 세로가 짧아 패널과 확인 버튼이 위아래로 넘치는 화면이 있다. 기준 화면(보이는 가로 640)에서는 여기서 끝난다.
        if (false == _bNarrowScreen || null == _stack || null == _rootRect) return;

        float _over = MeasureConsentOver(_stack, _rootRect);
        if (0f >= _over) return;

        _over = FitConsentPanelVertically(_layout, _stackLayout, _left, _right, _over);
        if (0f >= _over || false == _bNarrowed) return;

        // 5) 그래도 넘치면(800×600, 보이는 400×300의 프랑스어·러시아어처럼 본문 한 줄 끝 단어가 혼자 다음 줄로 넘어간 경우)
        //    화면 끝 여백 8 → 4, 패널 안쪽 좌우 여백 12 → 8로 줄여 글 칸을 16 넓히고, 세로 맞춤을 처음부터 다시 합니다.
        //    넓어진 글 칸에서 줄이 줄면 그만큼 위 단계에서 덜 줄입니다.
        _left = Mathf.Max(0, _left - ConsentNarrowLastSidePaddingCut);
        _right = Mathf.Max(0, _right - ConsentNarrowLastSidePaddingCut);
        _maxTextWidth = NarrowScreenLayout.FloorToEven(_visibleWidth - (ConsentNarrowLastEdgeMargin * 2f) - (_left + _right));
        SetConsentTextWidth(consentTitleText, consentTitleBaseWidth, _maxTextWidth);
        SetConsentTextWidth(consentDescText, consentDescBaseWidth, _maxTextWidth);
        SetConsentPadding(_layout, _left, _right, consentBasePadding.top, consentBasePadding.bottom);
        SetLayoutSpacing(_layout, consentBaseSpacing);
        if (null != _stackLayout) SetLayoutSpacing(_stackLayout, consentStackBaseSpacing);

        _over = MeasureConsentOver(_stack, _rootRect);
        if (0f >= _over) return;

        _over = FitConsentPanelVertically(_layout, _stackLayout, _left, _right, _over);
        if (0f >= _over) return;

        // 6) 그래도 넘치면(러시아어 800×600: 끝 단어가 넘어가는 줄이 모두 400 가까이라 넓혀도 8줄) 본문 줄 간격을 줄입니다.
        //    러시아어처럼 줄 간격이 라틴 글꼴(16)보다 넓은 글꼴만 해당하며 16 아래로는 줄이지 않습니다.
        //    줄어드는 총량((줄 수 - 1) × 줄인 양)이 짝수가 되게 해 가운데 정렬된 묶음이 반 픽셀에 걸리지 않게 하고, 세로 맞춤을 처음부터 다시 합니다.
        int _pitchCut = GetConsentDescPitchCut(_over);
        if (0 >= _pitchCut) return;

        SetConsentDescLineSpacing(consentDescBaseLineSpacing - (_pitchCut * 100f / consentDescText.fontSize));
        SetConsentPadding(_layout, _left, _right, consentBasePadding.top, consentBasePadding.bottom);
        SetLayoutSpacing(_layout, consentBaseSpacing);
        if (null != _stackLayout) SetLayoutSpacing(_stackLayout, consentStackBaseSpacing);

        _over = MeasureConsentOver(_stack, _rootRect);
        if (0f >= _over) return;

        FitConsentPanelVertically(_layout, _stackLayout, _left, _right, _over);
    }

    // 본문 줄 간격을 줄일 양(px). 줄 간격이 최소(16)보다 넓을 때만, 넘친 양을 줄 사이 개수로 나눠 올림합니다.
    private int GetConsentDescPitchCut(float _over)
    {
        if (null == consentDescText) return 0;

        consentDescText.ForceMeshUpdate();
        TMP_TextInfo _info = consentDescText.textInfo;
        int _gaps = _info.lineCount - 1;
        if (0 >= _gaps) return 0;

        int _pitch = Mathf.RoundToInt(_info.lineInfo[0].baseline - _info.lineInfo[1].baseline);
        int _maxCut = _pitch - ConsentNarrowMinLinePitch;
        if (0 >= _maxCut) return 0;

        int _cut = Mathf.CeilToInt((_over - 0.01f) / _gaps);
        if (1 == (_gaps & 1) && 1 == (_cut & 1)) _cut++;
        if (_cut > _maxCut) _cut = (1 == (_gaps & 1)) ? (_maxCut & ~1) : _maxCut;
        return _cut;
    }

    private void SetConsentDescLineSpacing(float _lineSpacing)
    {
        if (null == consentDescText || consentDescText.lineSpacing == _lineSpacing) return;

        consentDescText.lineSpacing = _lineSpacing;
    }

    // 묶음(패널 + 확인 버튼)이 화면 세로(위아래 여백 제외)를 넘는 양.
    private float MeasureConsentOver(RectTransform _stack, RectTransform _rootRect)
    {
        // 패널 크기(ContentSizeFitter)를 먼저 확정해야 바깥 묶음(패널 + 확인 버튼)이 그 높이로 쌓인다.
        LayoutRebuilder.ForceRebuildLayoutImmediate(consentPanel.transform as RectTransform);
        LayoutRebuilder.ForceRebuildLayoutImmediate(_stack);

        return _stack.rect.height - (_rootRect.rect.height - (ConsentNarrowEdgeMarginY * 2f));
    }

    /// <returns>모든 단계를 다 써도 남는 넘침(0 이하면 다 들어옴)</returns>
    private float FitConsentPanelVertically(VerticalLayoutGroup _layout, VerticalLayoutGroup _stackLayout, int _left, int _right, float _over)
    {
        int _cut = Mathf.Min(ConsentNarrowMaxVerticalPaddingCut, Mathf.CeilToInt(_over * 0.5f));
        SetConsentPadding(_layout, _left, _right, consentBasePadding.top - _cut, consentBasePadding.bottom - _cut);

        // 4) 여백을 다 줄여도 넘치면(러시아어 1280×960처럼 보이는 세로 320에 본문 9줄), 넘친 만큼만 다음 순서로 더 줄입니다.
        //    a. 패널과 확인 버튼 사이 간격 10 → 최대 4
        //    b. 패널 안 항목 사이 간격 20 → 최대 16. 두 토글은 레이아웃 높이가 0이라 이 간격이 곧 두 토글 줄 사이 거리이므로
        //       토글 원 크기(16)보다 줄이지 않습니다. (그보다 줄이면 두 줄이 겹칩니다)
        //    c. 위 안쪽 여백만 최대 12 더(위 18 → 6이면 제목 글자가 테두리 아래 7px). 아래 여백은 더 줄이지 않습니다.
        //       토글이 레이아웃 높이 0이라 아래 토글 글자가 반쯤 아래 여백 쪽으로 내려와 있어, 아래를 줄이면 테두리에 닿습니다.
        //    줄이는 총량이 모두 짝수라 가운데 정렬된 묶음이 반 픽셀에 걸리지 않습니다.
        _over -= _cut * 2;
        if (0f >= _over) return _over;

        if (null != _stackLayout)
        {
            int _stackCut = Mathf.Min(ConsentNarrowMaxStackSpacingCut, CeilToEven(_over));
            SetLayoutSpacing(_stackLayout, consentStackBaseSpacing - _stackCut);
            _over -= _stackCut;
            if (0f >= _over) return _over;
        }

        int _gapCut = Mathf.Min(ConsentNarrowMaxSpacingCut, CeilToEven(_over / 3f));
        SetLayoutSpacing(_layout, consentBaseSpacing - _gapCut);
        _over -= _gapCut * 3;
        if (0f >= _over) return _over;

        int _extraCut = Mathf.Min(ConsentNarrowMaxExtraTopPaddingCut, CeilToEven(_over));
        SetConsentPadding(_layout, _left, _right, consentBasePadding.top - _cut - _extraCut, consentBasePadding.bottom - _cut);
        return _over - _extraCut;
    }

    private static int CeilToEven(float _value)
    {
        int _ceil = Mathf.CeilToInt(_value - 0.001f);
        return (0 == (_ceil & 1)) ? _ceil : _ceil + 1;
    }

    private static void SetLayoutSpacing(VerticalLayoutGroup _layout, float _spacing)
    {
        if (null == _layout || _layout.spacing == _spacing) return;

        _layout.spacing = _spacing;
    }

    private static void SetConsentPadding(VerticalLayoutGroup _layout, int _left, int _right, int _top, int _bottom)
    {
        RectOffset _padding = _layout.padding;
        if (_padding.left == _left && _padding.right == _right && _padding.top == _top && _padding.bottom == _bottom) return;

        _layout.padding = new RectOffset(_left, _right, _top, _bottom);
    }

    private static void SetConsentTextWidth(TextMeshProUGUI _text, float _baseWidth, float _maxWidth)
    {
        if (null == _text || 0f > _baseWidth) return;

        float _width = Mathf.Min(_baseWidth, _maxWidth);
        Vector2 _size = _text.rectTransform.sizeDelta;
        if (_size.x == _width) return;

        _size.x = _width;
        _text.rectTransform.sizeDelta = _size;
    }

    private void SnapConsentTogglesPixelPerfect()
    {
        if (null == consentToggle || null == consentDisagreeToggle) return;

        // 1. 두 토글의 텍스트 레이블 raycastTarget 보장 및 preferredWidth 계산
        int _textWidthAgree = 0;
        int _textHeightAgree = 16;
        if (null != consentToggleLabel)
        {
            consentToggleLabel.raycastTarget = true;
            _textWidthAgree = Mathf.CeilToInt(consentToggleLabel.preferredWidth);
            _textHeightAgree = Mathf.Max(16, Mathf.CeilToInt(consentToggleLabel.preferredHeight));
        }

        int _textWidthDisagree = 0;
        int _textHeightDisagree = 16;
        if (null != consentDisagreeToggleLabel)
        {
            consentDisagreeToggleLabel.raycastTarget = true;
            _textWidthDisagree = Mathf.CeilToInt(consentDisagreeToggleLabel.preferredWidth);
            _textHeightDisagree = Mathf.Max(16, Mathf.CeilToInt(consentDisagreeToggleLabel.preferredHeight));
        }

        // 2. 체크박스(Background) 규격
        int _boxSize = 16;
        int _spacing = 8;

        // 3. 두 항목 중 더 긴 항목 기준으로 공통 너비 계산 (짝수 스냅으로 .5px 방지)
        int _maxTextWidth = Mathf.Max(_textWidthAgree, _textWidthDisagree);
        int _commonTotalWidth = _boxSize + _spacing + _maxTextWidth;
        if (0 != (_commonTotalWidth % 2))
        {
            _commonTotalWidth += 1;
        }

        int _commonHeight = Mathf.Max(_boxSize, Mathf.Max(_textHeightAgree, _textHeightDisagree));

        // 4. 두 토글에 동일한 공통 너비 및 왼쪽 정렬 기준점 적용 -> 두 체크박스의 X위치 일치 및 전체 중앙 정렬
        SnapSingleToggleWithCommonWidth(consentToggle, consentToggleLabel, _textWidthAgree, _textHeightAgree, _commonTotalWidth, _commonHeight, _boxSize, _spacing);
        SnapSingleToggleWithCommonWidth(consentDisagreeToggle, consentDisagreeToggleLabel, _textWidthDisagree, _textHeightDisagree, _commonTotalWidth, _commonHeight, _boxSize, _spacing);

        UpdateConsentToggleTextColors();
    }

    private void SnapSingleToggleWithCommonWidth(Toggle _toggle, TextMeshProUGUI _label, int _textWidth, int _textHeight, int _commonTotalWidth, int _commonHeight, int _boxSize, int _spacing)
    {
        if (null == _toggle) return;

        RectTransform _toggleRect = _toggle.GetComponent<RectTransform>();
        if (null == _toggleRect) return;

        // Toggle 부모 앵커 및 크기 스냅 (두 토글 모두 동일한 너비)
        _toggleRect.anchorMin = new Vector2(0.5f, 0.5f);
        _toggleRect.anchorMax = new Vector2(0.5f, 0.5f);
        _toggleRect.pivot = new Vector2(0.5f, 0.5f);
        _toggleRect.sizeDelta = new Vector2(_commonTotalWidth, _commonHeight);
        _toggleRect.anchoredPosition = new Vector2(0f, Mathf.Round(_toggleRect.anchoredPosition.y));

        // 원형 체크박스 (Background): 공통 너비의 가장 왼쪽 시작점에 배치 -> 두 토글의 X좌표가 정확히 일치!
        Transform _bgTransform = _toggle.transform.Find("Background");
        if (null != _bgTransform)
        {
            RectTransform _bgRect = _bgTransform.GetComponent<RectTransform>();
            if (null != _bgRect)
            {
                _bgRect.anchorMin = new Vector2(0.5f, 0.5f);
                _bgRect.anchorMax = new Vector2(0.5f, 0.5f);
                _bgRect.pivot = new Vector2(0.5f, 0.5f);
                _bgRect.sizeDelta = new Vector2(_boxSize, _boxSize);
                int _bgPosX = -(_commonTotalWidth / 2) + (_boxSize / 2);
                _bgRect.anchoredPosition = new Vector2(_bgPosX, 0f);
            }
        }

        // 텍스트 (ToggleTMP): 체크박스 오른쪽 8px에서 시작하도록 배치
        if (null != _label)
        {
            RectTransform _labelRect = _label.rectTransform;
            if (null != _labelRect)
            {
                _labelRect.anchorMin = new Vector2(0.5f, 0.5f);
                _labelRect.anchorMax = new Vector2(0.5f, 0.5f);
                _labelRect.pivot = new Vector2(0.5f, 0.5f);
                _labelRect.sizeDelta = new Vector2(_textWidth, _textHeight);
                int _labelPosX = -(_commonTotalWidth / 2) + _boxSize + _spacing + (_textWidth / 2);
                _labelRect.anchoredPosition = new Vector2(_labelPosX, 0f);
            }
        }
    }

    private void OnDeviceChanged(EInputDeviceType _device)
    {
        if (false == IsActive || false == isInputAllowed) return;

        if (EInputDeviceType.Gamepad == _device)
        {
            // 패널 전환 중에는 포커스를 잡지 않는다. 전환 완료 콜백(HandleConsentPanelShown /
            // HandleLanguagePanelReturned)이 그 시점의 장치를 보고 포커스를 잡아준다.
            // 특히 마우스 모드에서 패드 B로 되돌아갈 때는 취소 콜백(Input System 업데이트)이
            // 장치 전환 폴링(InputManager.Update)보다 먼저 돌아서, 여기서 막지 않으면 사라지는
            // 중인 약관 토글에 포커스·커서·hover음이 들어간다.
            if (true == isTransitioning) return;

            if (false == isConsentPhase)
            {
                // 마우스가 올라가 있던 대상으로 포커스를 옮긴다. 없으면 마지막 포커스(처음엔 선택기 행)다.
                Selectable _targetLanguage;
                if (null != languageConfirmButton && true == languageConfirmButton.IsMouseOver())
                {
                    _targetLanguage = languageConfirmButton;
                }
                else if (null != languageSelector && true == languageSelector.IsMouseOver())
                {
                    _targetLanguage = languageSelector;
                }
                else
                {
                    _targetLanguage = GetDefaultLanguageSelectable();
                }

                ForceUnhoverAll();
                FocusLanguageSelectable(_targetLanguage);
            }
            else
            {
                Selectable _target = (null != hoveredConsentToggle)
                    ? (Selectable)hoveredConsentToggle
                    : GetDefaultConsentSelectable();
                ForceUnhoverAll();
                FocusConsentItem(_target);
            }
        }
        else if (EInputDeviceType.KeyboardMouse == _device)
        {
            // 마우스로 바꾸면 선택이 지워지므로, 패드로 돌아올 때 같은 자리에서 시작하도록 지금 포커스를 기억해 둔다.
            if (false == isConsentPhase && null != EventSystem.current && null != EventSystem.current.currentSelectedGameObject)
            {
                GameObject _selectedGo = EventSystem.current.currentSelectedGameObject;
                if (_selectedGo == languageSelector.gameObject || _selectedGo == languageConfirmButton.gameObject)
                {
                    lastFocusedLanguageSelectable = _selectedGo.GetComponent<Selectable>();
                }
            }

            if (null != EventSystem.current)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }

            ForceUnhoverAll();
            if (null != cursorBoxUI)
            {
                cursorBoxUI.Hide();
            }
        }
    }

    private void ForceUnhoverAll()
    {
        if (null != languageSelector)
        {
            languageSelector.HideCursor();
            languageSelector.ApplyFocusVisual(false);

            if (null != languageSelector.LeftArrowButton) languageSelector.LeftArrowButton.ForceUnhover();
            if (null != languageSelector.RightArrowButton) languageSelector.RightArrowButton.ForceUnhover();
        }

        if (null != languageConfirmButton)
        {
            languageConfirmButton.ForceUnhover();
        }

        if (null != confirmButton)
        {
            confirmButton.ForceUnhover();
        }

        HideConsentToggleCursor();
    }

    private void KillTransition()
    {
        if (null != panelTransitionTween && true == panelTransitionTween.IsActive())
        {
            panelTransitionTween.Kill();
            panelTransitionTween = null;
        }
    }

    private void OnDisable()
    {
        if (null != inputManager && null != inputManager.inputReader && null != cachedOnDeviceChanged)
        {
            inputManager.inputReader.InputDeviceChangedEvent -= cachedOnDeviceChanged;
        }
    }

    private void OnDestroy()
    {
        KillTransition();
        ResetLanguageFeedback();
        onCompletedCallback = null;
        if (null != inputManager && null != inputManager.inputReader && null != cachedOnDeviceChanged)
        {
            inputManager.inputReader.InputDeviceChangedEvent -= cachedOnDeviceChanged;
        }
    }
}
