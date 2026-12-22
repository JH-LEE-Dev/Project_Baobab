using System;
using UnityEngine;

/// <summary>
/// 환경설정 값의 소유·적용·저장을 총괄하는 싱글턴입니다.
/// UI(UI_Option)는 이 매니저의 값을 읽어 표시하고, 변경 요청만 위임합니다.
/// 씬에 배치할 필요 없이 최초 접근 시 자동으로 생성됩니다.
/// </summary>
public class SettingsManager : MonoBehaviour
{
    private static SettingsManager instance;

    public static SettingsManager Instance
    {
        get
        {
            if (null == instance)
            {
                GameObject _go = new GameObject("[SettingsManager]");
                instance = _go.AddComponent<SettingsManager>();
            }
            return instance;
        }
    }

    /// <summary>
    /// 인스턴스를 새로 생성하지 않고 존재 여부만 확인합니다.
    /// 씬 종료(OnDisable/OnDestroy) 중에는 Instance 게터를 호출하면 이미 파괴된 싱글턴이
    /// 그 시점에 새로 생성되어 정리되지 못한 채 남는 문제가 있어, 그런 경로에서는 이걸 써야 합니다.
    /// </summary>
    public static bool HasInstance => null != instance;

    /// <summary>언어가 실제로 변경되어 로컬라이징이 갱신된 뒤 발생합니다.</summary>
    public event Action<EOptionLanguage> OnLanguageChangedEvent;

    /// <summary>해상도 선택 가능 여부에 영향을 주는 창 모드가 바뀌었을 때 발생합니다.</summary>
    public event Action<EWindowMode> OnWindowModeChangedEvent;

    /// <summary>
    /// 볼륨 설정이 적용될 때 발생합니다. AudioManager 등이 구독해 자기 몫만 반영합니다.
    /// (SettingsManager가 하위 시스템을 직접 알지 않도록 의존성 방향을 뒤집기 위한 것)
    /// </summary>
    public event Action<SettingsData> OnAudioSettingsAppliedEvent;

    /// <summary>포스트프로세싱·카메라 등 그래픽 관련 설정이 적용될 때 발생합니다.</summary>
    public event Action<SettingsData> OnGraphicsSettingsAppliedEvent;

    /// <summary>입력 관련 설정(패드 아이콘 표기)을 하위 시스템이 가져가도록 알립니다. InputManager가 구독합니다.</summary>
    public event Action<SettingsData> OnInputSettingsAppliedEvent;

    /// <summary>
    /// 데이터 수집 동의가 실제로 바뀌었을 때 발생합니다. DataConsentGate가 구독해 SDK에 반영합니다.
    /// (SettingsManager가 Sentry를 직접 알지 않도록 의존성 방향을 뒤집기 위한 것)
    /// </summary>
    public event Action<EDataConsent> OnDataConsentChangedEvent;

    /// <summary>
    /// 실제 화면 크기(_width, _height)가 정해질 때(부팅 시 포함) 발생합니다.
    /// OnGraphicsSettingsAppliedEvent와 달리 Bootstrap에서도 발생하므로,
    /// PixelPerfectCamera의 기준 해상도처럼 게임 시작부터 맞아 있어야 하는
    /// 화면 크기 의존 로직은 이 이벤트를 구독해야 합니다.
    /// </summary>
    public event Action<int, int> OnScreenTargetResolvedEvent;

    // 언어 이름 표기는 여기에 두지 않는다. OptionUI.json의 LanguageKorean~LanguageJapanese 항목에
    // 있고 UI_Option.GetLanguageText가 읽는다. (창모드·On/Off 표기와 같은 방식)
    // 코드에 문자열로 박아두면 로컬라이징 문자셋 생성기가 그 글자를 수집하지 못해,
    // 정적 아틀라스로 구운 CJK 폰트에서 언어 이름이 통째로 깨진다. 실제로 그런 상태였다.
    //
    // 언어를 추가하려면 다음을 함께 손봐야 한다:
    //   1) EOptionLanguage 항목 추가 + SettingsData.SUPPORTED_LANGUAGE_COUNT
    //      (기존 항목의 정수값이 Settings.json에 저장되어 있으므로 반드시 뒤에 붙인다)
    //   2) Language 항목 추가 + LocalizationEntry의 언어 열 + LocalizationManager.ResolveText
    //   3) ApplyLanguageToLocalization의 Language 매핑 (매핑되지 않은 항목은 모두 EN이 된다)
    //   4) LocalizationManager가 읽는 로컬라이징 데이터 (OptionUI.json의 언어 이름 항목 포함)
    //   5) UI_Option.GetLanguageText의 분기
    //   6) UI_InitialSetupPopup의 languageBindings + 프리팹의 언어 라벨·페이지 점
    //      (Docs/LocalizationLanguageGuide.md 4장 참고)
    //   7) LocalizationFontTable의 해당 언어 폰트 +
    //      LocalizationFontCharacterSetGenerator의 Languages/베이킹 경로 세 배열
    //      (폰트를 새로 쓰면 그 폰트의 문자셋을 만들고 구울 경로까지 같이 등록해야 한다.
    //       기존 폰트를 공유한다면 그 항목의 열 목록에 한 줄 추가하면 된다)
    //   8) LanguageAutoDetect의 매핑 두 곳 (빠뜨리면 그 언어권 유저가 첫 실행에 영어로 시작한다)
    //      (번역보다 폰트가 늦는 언어는 enum·매핑만 먼저 넣고 SUPPORTED_LANGUAGE_COUNT 밖에 둘 수 있다.
    //       LanguageAutoDetect.Accept가 걸러내므로 그 언어권 유저는 영어로 시작한다)
    //   9) Tools/Localization/Generate Keys 실행 (LocKeys 갱신)
    //  10) Tools/Localization/Generate Character Sets and Bake Atlases 실행
    //      언어 이름(Français, Русский …)은 OptionUI.json의 모든 열에 같은 값으로 들어가므로
    //      CJK 폰트에도 그 글자가 필요하다. CJK 폰트는 정적 아틀라스라 구워 넣지 않으면 두부로 나온다.
    //      Generate Keys는 문자셋 txt만 다시 쓰고 아틀라스는 굽지 않으므로, 이 항목을 따로 돌려야 한다.

    // 표기 문자열은 SettingsData의 해상도 목록에서 파생해 1회만 생성한다.
    // (손으로 관리하면 크기와 표기가 어긋날 수 있고, 컴파일러가 잡아주지 못한다)
    private static readonly string[] resolutionLabels = BuildResolutionLabels();

    private static string[] BuildResolutionLabels()
    {
        string[] _labels = new string[SettingsData.ResolutionCount];
        for (int i = 0; i < _labels.Length; i++)
        {
            SettingsData.GetResolutionSize((EResolution)i, out int _width, out int _height);
            _labels[i] = _width + "x" + _height;
        }
        return _labels;
    }

    // 프레임 상한은 유저 설정 없이 60으로 고정한다.
    private const int TARGET_FPS = 60;

    private SettingsData current = SettingsData.CreateDefault();
    private LocalizationManager locManager;
    private bool isLoaded = false;

    // 유저가 실제로 값을 바꿨을 때만 파일에 기록한다.
    // 이 플래그가 없으면 옵션 창을 한 번도 열지 않고 종료해도 기본값이 저장되어,
    // 다음 실행부터 Player Settings의 시작 해상도가 덮어써진다.
    // 뜻은 "파일이 최신이 아님" 하나뿐이며, Save()가 내린다.
    private bool isDirty = false;

    /// <summary>
    /// 아직 하위 시스템에 반영(적용)되지 않은 변경분이 있는지입니다.
    ///
    /// isDirty("파일이 최신이 아님")와 반드시 분리해야 합니다. 언어(팝업)·데이터 동의처럼 바로
    /// 저장되는 항목이 하나라도 있으면 그 Save()가 isDirty를 내려버리는데, CommitChanges가
    /// 그 플래그로 할 일을 판단하면 "해상도를 바꾼 뒤 동의를 바꾸고 적용을 누르면 화면이
    /// 그대로"인 증상이 됩니다. 적용 여부와 저장 여부는 서로 독립이므로 플래그도 따로 둡니다.
    /// </summary>
    private bool isApplyPending = false;

    // 화면(해상도·창모드·백그라운드 일시정지) 항목이 바뀌었는지를 따로 추적한다.
    // isApplyPending은 "무언가 바뀜"일 뿐이라, 이걸 구분하지 않으면 볼륨만 조정하고 창을 닫아도
    // 해상도가 다시 적용되어 창 크기가 튄다.
    private bool isDisplayDirty = false;

    /// <summary>
    /// 값이 바뀌었음을 기록합니다. 값을 수정하는 모든 경로는 isDirty를 직접 세우지 말고
    /// 이 메서드를 거쳐야 합니다. (한쪽만 세우면 저장은 되는데 적용이 안 되거나 그 반대가 됩니다)
    /// </summary>
    private void MarkDirty()
    {
        isDirty = true;
        isApplyPending = true;
    }

    /// <summary>현재 설정값 스냅샷입니다. (구조체이므로 복사본이 반환됩니다)</summary>
    public SettingsData Current
    {
        get
        {
            EnsureLoaded();
            return current;
        }
    }

    // 초기화
    private void Awake()
    {
        if (null != instance && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
    }

    /// <summary>
    /// 설정을 읽어 화면 관련 항목을 게임 시작 시 반영합니다.
    /// 언어·볼륨은 의존 시스템이 준비된 뒤 Bind에서 처리합니다.
    ///
    /// AfterSceneLoad를 쓰는 이유: BeforeSceneLoad 시점에는 씬이 존재하지 않아
    /// 그때 만든 GameObject의 DontDestroyOnLoad 보호가 보장되지 않습니다.
    /// (첫 씬 로드에서 파괴되면 설정이 조용히 매번 초기화됩니다)
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        SettingsManager _mgr = Instance;
        _mgr.EnsureLoaded();

        // 저장된 설정이 없어도(첫 실행) SettingsData.CreateDefault()의 값(60fps/전체화면 등)을
        // 그대로 적용한다. Player Settings의 기본값보다 이 기본값을 우선한다.
        _mgr.ApplyDisplaySettings();
    }

    /// <summary>
    /// 설정 파일을 아직 읽지 않았다면 지금 읽습니다.
    /// Bootstrap(AfterSceneLoad)은 첫 씬의 Awake 이후에 실행되므로, Awake 체인에서
    /// 초기화되는 UI가 먼저 값을 조회하면 기본값을 읽어가는 문제가 생깁니다.
    /// 값에 접근하는 모든 경로에서 이 메서드를 먼저 호출해 로드 순서를 보장합니다.
    /// </summary>
    private void EnsureLoaded()
    {
        if (true == isLoaded) return;

        // Load 안에서 Current를 다시 타더라도 무한 재귀에 빠지지 않도록 먼저 세운다.
        isLoaded = true;
        Load();
    }

    /// <summary>
    /// LocalizationManager를 주입하고, 로드된 언어 설정을 실제로 반영합니다.
    /// 씬마다 UI가 새로 생성되므로 여러 번 호출될 수 있습니다.
    /// </summary>
    public void Bind(LocalizationManager _locManager)
    {
        // 이미 유효한 참조를 null로 덮어쓰지 않는다.
        // (컨텍스트가 불완전한 씬에서 Bind(null)이 불리면 이후 언어 변경이 조용히 먹통이 된다)
        if (null == _locManager) return;

        EnsureLoaded();
        locManager = _locManager;

        // 부팅 시점에는 LocalizationManager가 없어 미뤄둔 언어 적용을 여기서 수행한다.
        // 값이 바뀐 게 아니라 반영만 하는 것이므로 변경 이벤트는 발행하지 않는다.
        ApplyLanguageToLocalization();
    }

    // 값 변경 (UI의 좌/우 화살표에 대응)
    // 값을 바꾸는 모든 경로는 먼저 EnsureLoaded를 거친다.
    // 로드 전에 current를 수정하면 뒤늦은 Load가 그 변경을 파일 내용으로 덮어써 버린다.
    public EOptionLanguage CurrentLanguage
    {
        get
        {
            EnsureLoaded();
            return current.language;
        }
    }

    public void SetLanguage(EOptionLanguage _lang)
    {
        EnsureLoaded();
        if (current.language == _lang) return;

        current.language = _lang;
        MarkDirty();
        ApplyLanguage();

        // 초기 설정 팝업에는 '적용'이 없으므로 여기서 바로 기록한다. (옵션 창의 화살표는 저장하지 않는 CycleLanguage를 쓴다)
        // 이 저장이 없으면 팝업에서, 뒤이어 동의를 저장하는 SetDataConsent에 언어까지 얹혀가는
        // 암묵적 결합에 기대게 된다. 팝업에 취소 경로가 생기는 순간 조용히 깨진다.
        Save();
    }

    /// <summary>옵션 창의 언어 화살표용입니다. 글자는 바로 바뀌지만 저장은 '적용'(CommitChanges)에서 합니다.</summary>
    public void CycleLanguage(int _delta)
    {
        EnsureLoaded();

        EOptionLanguage _next = (EOptionLanguage)IterateEnum((int)current.language, SettingsData.SUPPORTED_LANGUAGE_COUNT, _delta);
        if (_next == current.language) return;

        current.language = _next;
        MarkDirty();
        ApplyLanguage();

        // 여기서 저장하지 않는다. Save()는 설정 전체를 쓰므로, 아직 적용을 누르지 않은 해상도·음량까지
        // 파일에 남아 그사이 비정상 종료되면 다음 실행이 그 값으로 켜진다.
    }

    /// <summary>데이터 수집 동의 상태입니다. (NotAsked = 아직 묻지 않음)</summary>
    public EDataConsent DataConsent
    {
        get
        {
            EnsureLoaded();
            return current.dataConsent;
        }
    }

    /// <summary>
    /// 데이터 수집 동의를 설정하고 즉시 파일에 기록합니다.
    ///
    /// 다른 항목처럼 CommitChanges를 기다리지 않고 여기서 바로 저장하는 이유가 두 가지 있습니다.
    ///  - 최초 동의 팝업은 옵션 창이 아니므로 CommitChanges를 부르는 주체가 없습니다. 저장이
    ///    미뤄지면 그 실행에서 강제 종료됐을 때 다음 실행에 또 묻게 됩니다.
    ///  - 동의 철회는 유저가 "지금 그만 보내라"고 말한 것입니다. 그 의사가 파일에 남기 전에
    ///    게임이 죽으면 다음 실행에서 아무 일도 없었던 것처럼 다시 수집이 시작됩니다.
    /// </summary>
    public void SetDataConsent(EDataConsent _consent)
    {
        EnsureLoaded();
        if (current.dataConsent == _consent) return;

        // 설정은 파일 하나에 통째로 직렬화되므로, 여기서 저장하면 아직 "적용"을 누르지 않은
        // 다른 변경분(해상도·볼륨 등)까지 같이 기록된다. 그것 자체는 문제가 되지 않는다.
        // Save()는 isDirty("파일이 최신이 아님")만 내리고 isApplyPending("아직 적용되지 않음")은
        // 건드리지 않으므로, 이후 유저가 적용을 눌렀을 때 CommitChanges가 정상적으로 동작한다.
        current.dataConsent = _consent;
        MarkDirty();

        // 화면 설정과 무관하므로 isDisplayDirty는 세우지 않는다. (세우면 동의만 바꿔도 창 크기가 튄다)
        Save();

        OnDataConsentChangedEvent?.Invoke(current.dataConsent);
    }

    /// <summary>
    /// 옵션 창의 좌/우 화살표용 순환입니다. NotAsked는 유저가 고를 수 있는 값이 아니므로
    /// Granted <-> Declined 두 값만 오갑니다. (아직 묻지 않은 상태에서 화살표를 누르면
    /// 동의 쪽이 아니라 거부 쪽으로 먼저 이동합니다 - 무심코 누른 것이 동의가 되면 안 됩니다)
    /// </summary>
    public void CycleDataConsent(int _delta)
    {
        EnsureLoaded();
        if (0 == _delta) return;

        EDataConsent _next = (EDataConsent.Granted == current.dataConsent)
            ? EDataConsent.Declined
            : EDataConsent.Granted;

        if (EDataConsent.NotAsked == current.dataConsent)
        {
            _next = EDataConsent.Declined;
        }

        SetDataConsent(_next);
    }

    /// <summary>
    /// 인스턴스를 만들지 않고 저장된 동의 상태만 읽습니다.
    ///
    /// Sentry는 RuntimeInitializeLoadType.SubsystemRegistration에서 자기 자신을 초기화하며,
    /// 그 시점에는 씬이 아직 없어서 Instance 게터로 GameObject를 만들면 DontDestroyOnLoad
    /// 보호가 보장되지 않습니다. (SettingsManager.Bootstrap의 AfterSceneLoad 주석과 같은 이유)
    /// 그래서 그 경로에서는 이 메서드로 파일만 직접 읽습니다.
    ///
    /// 이미 매니저가 살아 있으면 로드된 값을 그대로 돌려주므로, 실행 중에 바뀐 값과
    /// 어긋나지 않습니다. 즉 진실의 출처는 여전히 하나입니다.
    /// </summary>
    public static EDataConsent ReadPersistedConsent()
    {
        if (true == HasInstance) return instance.DataConsent;

        SettingsRepository.TryLoad(out SettingsData _data);

        // 변조·손상된 값이 그대로 "동의함"으로 읽히지 않도록 여기서도 교정한다.
        _data.Validate();
        return _data.dataConsent;
    }

    /// <summary>
    /// 현재 모니터에서 실제로 적용되는 해상도입니다.
    /// UI 표시·선택기 순환·화면 적용이 모두 이 값을 기준으로 동작해야
    /// "보이는 값"과 "동작하는 값"이 어긋나지 않습니다.
    /// </summary>
    public EResolution EffectiveResolution
    {
        get
        {
            EnsureLoaded();

            // 상한은 모니터 전체 크기다. 작업 표시줄을 뺀 작업 영역이 아니다.
            // 창모드에서 창이 작업 표시줄에 가려지거나 화면 밖으로 밀려나는 것은 허용한다.
            // (작업 영역을 상한으로 쓰면 1920x1080 모니터에서 창모드 최대값이 1280x800으로
            //  떨어져, 흔한 환경에서 고를 수 있는 해상도가 크게 줄어든다)
            DisplayUtil.GetMainDisplaySize(out int _maxWidth, out int _maxHeight);
            return SettingsData.ClampResolution(current.resolution, _maxWidth, _maxHeight);
        }
    }

    /// <summary>
    /// 현재 모니터에서 표시 가능한 해상도만 순환합니다.
    /// 시작점은 저장값이 아니라 실제 적용값(EffectiveResolution)이어야
    /// 유저가 화면에서 보고 있는 항목의 다음/이전으로 이동합니다.
    /// </summary>
    public void CycleResolution(int _delta)
    {
        EnsureLoaded();

        // 디스플레이 조회는 루프 밖에서 한 번만 수행한다.
        // 상한 기준은 EffectiveResolution과 같아야 한다. (모니터 전체 크기)
        DisplayUtil.GetMainDisplaySize(out int _maxWidth, out int _maxHeight);

        // enum 인덱스가 아니라 표시 순서를 순환한다. 유저가 화면에서 보는 나열 순서와
        // 좌우 이동 순서가 같아야 하기 때문이다. (SettingsData.displayOrder)
        EResolution _effective = SettingsData.ClampResolution(current.resolution, _maxWidth, _maxHeight);
        int _order = SettingsData.GetDisplayOrderIndex(_effective);

        for (int i = 0; i < SettingsData.ResolutionCount; i++)
        {
            _order = IterateEnum(_order, SettingsData.ResolutionCount, _delta);
            EResolution _candidate = SettingsData.GetResolutionAtDisplayOrder(_order);

            // 강등되지 않는 값 == 이 모니터에서 표시 가능한 값
            if (_candidate == SettingsData.ClampResolution(_candidate, _maxWidth, _maxHeight))
            {
                current.resolution = _candidate;
                MarkDisplayDirty();
                return;
            }
        }

        // 여기에는 도달하지 않는다. 목록에서 가장 작은 해상도는 어떤 모니터에도 들어간다고
        // 가정하므로, 순환이 그 후보에 닿는 순간 위에서 반드시 return한다.
        // (ClampResolution의 하한 처리를 바꾸면 이 전제도 함께 검토해야 한다)
    }

    public void CycleWindowMode(int _delta)
    {
        EnsureLoaded();

        current.windowMode = (EWindowMode)IterateEnum((int)current.windowMode, SettingsData.WINDOW_MODE_COUNT, _delta);
        MarkDisplayDirty();
        OnWindowModeChangedEvent?.Invoke(current.windowMode);
    }

    public void CyclePauseOnUnfocus(int _delta)
    {
        EnsureLoaded();

        current.pauseOnUnfocus = (EOnOff)IterateEnum((int)current.pauseOnUnfocus, SettingsData.ON_OFF_COUNT, _delta);
        MarkDisplayDirty();
    }

    /// <summary>
    /// 창 모드 커서 가두기를 순환시킵니다. '적용'을 눌러야 반영됩니다. (CommitChanges)
    /// 화면 항목이 아니므로 MarkDisplayDirty가 아니라 MarkDirty만 부릅니다. 화면 dirty를 세우면 이것만 바꿔도
    /// '적용' 때 해상도가 다시 걸려 창이 튈 수 있습니다.
    /// </summary>
    public void CycleConfineCursorInWindow(int _delta)
    {
        EnsureLoaded();

        current.confineCursorInWindow = (EOnOff)IterateEnum((int)current.confineCursorInWindow, SettingsData.ON_OFF_COUNT, _delta);
        MarkDirty();
    }

    // 화면 항목 직접 지정 (되돌리기처럼 "이 값으로 만들어라"가 필요한 경로용)
    //
    // Cycle 계열을 목표값에 닿을 때까지 반복 호출하는 방식으로 대신하면 안 된다.
    // CycleResolution은 현재 모니터에서 표시 가능한 값만 고르는데, 저장된 값은 표시 불가능한
    // 값일 수 있기 때문이다(큰 모니터에서 맞춘 설정을 작은 모니터에서 실행한 경우).
    // 그 상태에서 반복 호출하면 목표에 영영 닿지 못해 메인 스레드가 무한 루프에 빠진다.
    //
    // 표시 불가능한 값도 그대로 받는 것이 맞다. 저장값은 유저의 원래 선택이고, 현재 모니터에
    // 맞춘 강등은 적용 시점에만 수행하기 때문이다. (SettingsData.ClampResolution 주석 참고)

    /// <summary>해상도를 직접 지정합니다. 현재 모니터에서 표시 불가능한 값도 그대로 보존합니다.</summary>
    public void SetResolution(EResolution _res)
    {
        EnsureLoaded();
        if (current.resolution == _res) return;

        current.resolution = _res;
        MarkDisplayDirty();
    }

    public void SetWindowMode(EWindowMode _mode)
    {
        EnsureLoaded();
        if (current.windowMode == _mode) return;

        current.windowMode = _mode;
        MarkDisplayDirty();
        OnWindowModeChangedEvent?.Invoke(current.windowMode);
    }

    public void SetPauseOnUnfocus(EOnOff _val)
    {
        EnsureLoaded();
        if (current.pauseOnUnfocus == _val) return;

        current.pauseOnUnfocus = _val;
        MarkDisplayDirty();
    }

    public void SetConfineCursorInWindow(EOnOff _val)
    {
        EnsureLoaded();
        if (current.confineCursorInWindow == _val) return;

        current.confineCursorInWindow = _val;
        MarkDirty();
    }

    /// <summary>
    /// 패드 아이콘 표기를 순환시킵니다. 화면 항목이 아니므로 MarkDisplayDirty가 아니라 MarkDirty만 부릅니다.
    /// (여기서 화면 dirty를 세우면 표기만 바꿔도 해상도가 다시 적용되어 창 크기가 튑니다)
    ///
    /// 선택 즉시 화면의 아이콘이 바뀌어야 유저가 무엇을 고르는지 알 수 있으므로,
    /// 볼륨 슬라이더와 같은 방식으로 여기서 곧바로 실시간 반영까지 합니다. (저장은 CommitChanges)
    /// </summary>
    public void CycleGamepadIconPreference(int _delta)
    {
        EnsureLoaded();

        EGamepadIconPreference _next = (EGamepadIconPreference)IterateEnum((int)current.gamepadIconPreference, SettingsData.GAMEPAD_ICON_PREFERENCE_COUNT, _delta);
        if (_next == current.gamepadIconPreference) return;

        current.gamepadIconPreference = _next;
        MarkDirty();

        ApplyInputSettingsLive();
    }

    /// <summary>
    /// 패드 진동 세기를 설정합니다. (0~100, 0 = 진동 끔)
    /// 다른 슬라이더와 달리 여기서 곧바로 실시간 반영까지 하므로, UI는 이 메서드만 부르면 됩니다.
    /// (조절하는 동안 실제로 패드가 울려야 세기를 가늠할 수 있기 때문입니다. 저장은 CommitChanges)
    /// </summary>
    public void SetHapticStrength(float _val)
    {
        EnsureLoaded();

        if (Mathf.Approximately(_val, current.hapticStrength)) return;

        current.hapticStrength = _val;
        MarkDirty();

        ApplyInputSettingsLive();
    }

    /// <summary>
    /// 특성 UI 가상 커서의 감도를 설정합니다. (0~100, 가운데 50이 기본 배율)
    ///
    /// 진동 세기와 마찬가지로 여기서 곧바로 실시간 반영까지 하므로 UI는 이 메서드만 부르면 됩니다.
    /// 감도는 숫자로는 가늠이 안 되고 직접 움직여 봐야 알 수 있는 값이라 실시간 반영이 특히 중요합니다.
    /// (저장은 CommitChanges)
    /// </summary>
    public void SetVirtualCursorSensitivity(float _val)
    {
        EnsureLoaded();

        if (Mathf.Approximately(_val, current.virtualCursorSensitivity)) return;

        current.virtualCursorSensitivity = _val;
        MarkDirty();

        ApplyInputSettingsLive();
    }

    /// <summary>패드 아이콘 표기를 직접 지정합니다. (순환이 아닌 목록형 UI용)</summary>
    public void SetGamepadIconPreference(EGamepadIconPreference _preference)
    {
        EnsureLoaded();

        if (_preference == current.gamepadIconPreference) return;

        current.gamepadIconPreference = _preference;
        MarkDirty();

        ApplyInputSettingsLive();
    }

    /// <summary>
    /// 캐릭터 강조 표시를 순환시킵니다. 화면 항목이 아니므로 MarkDirty만 부릅니다.
    /// 고르는 즉시 캐릭터에 보여야 무엇을 고르는지 알 수 있으므로 여기서 바로 그래픽 설정을 알립니다. (저장은 CommitChanges)
    /// </summary>
    public void CycleCharacterHighlight(int _delta)
    {
        EnsureLoaded();

        ECharacterHighlight _next = (ECharacterHighlight)IterateEnum((int)current.characterHighlight, SettingsData.CHARACTER_HIGHLIGHT_COUNT, _delta);
        SetCharacterHighlight(_next);
    }

    /// <summary>캐릭터 강조 표시를 직접 지정하고 바로 반영합니다. (되돌리기용)</summary>
    public void SetCharacterHighlight(ECharacterHighlight _value)
    {
        EnsureLoaded();
        if (_value == current.characterHighlight) return;

        current.characterHighlight = _value;
        MarkDirty();

        ApplyGraphicsSettingsLive();
    }

    /// <summary>
    /// 캐릭터 강조 표시 색을 순환시킵니다. 강조 표시와 같이 고르는 즉시 그래픽 설정을 알립니다. (저장은 CommitChanges)
    /// </summary>
    public void CycleCharacterHighlightColor(int _delta)
    {
        EnsureLoaded();

        ECharacterHighlightColor _next = (ECharacterHighlightColor)IterateEnum((int)current.characterHighlightColor, SettingsData.CHARACTER_HIGHLIGHT_COLOR_COUNT, _delta);
        SetCharacterHighlightColor(_next);
    }

    /// <summary>캐릭터 강조 표시 색을 직접 지정하고 바로 반영합니다. (되돌리기용)</summary>
    public void SetCharacterHighlightColor(ECharacterHighlightColor _value)
    {
        EnsureLoaded();
        if (_value == current.characterHighlightColor) return;

        current.characterHighlightColor = _value;
        MarkDirty();

        ApplyGraphicsSettingsLive();
    }

    public void SetCameraShake(float _val) { EnsureLoaded(); current.cameraShake = _val; MarkDirty(); }
    public void SetCrosshairBrightness(float _val) { EnsureLoaded(); current.crosshairBrightness = _val; MarkDirty(); }
    public void SetChromaticAberration(float _val) { EnsureLoaded(); current.chromaticAberration = _val; MarkDirty(); }
    public void SetBrightness(float _val) { EnsureLoaded(); current.brightness = _val; MarkDirty(); }
    public void SetSaturation(float _val) { EnsureLoaded(); current.saturation = _val; MarkDirty(); }
    public void SetBloom(float _val) { EnsureLoaded(); current.bloom = _val; MarkDirty(); }

    public void SetMasterVolume(float _val) { EnsureLoaded(); current.masterVolume = _val; MarkDirty(); }
    public void SetBgmVolume(float _val) { EnsureLoaded(); current.bgmVolume = _val; MarkDirty(); }
    public void SetSfxVolume(float _val) { EnsureLoaded(); current.sfxVolume = _val; MarkDirty(); }

    /// <summary>
    /// 볼륨을 조작하는 즉시 소리에 반영합니다. (슬라이더를 드래그하는 동안 실시간 피드백용)
    /// 저장은 '적용'(CommitChanges)에서 하고, 적용 없이 닫으면 옵션 창이 원래 값으로 되돌립니다.
    /// </summary>
    public void ApplyAudioSettingsLive()
    {
        EnsureLoaded();
        OnAudioSettingsAppliedEvent?.Invoke(current);
    }

    /// <summary>
    /// 색수차·명도·채도를 조작하는 즉시 화면에 반영합니다. (슬라이더를 드래그하는 동안 실시간 피드백용)
    /// 저장은 '적용'(CommitChanges)에서 하고, 적용 없이 닫으면 옵션 창이 원래 값으로 되돌립니다.
    /// </summary>
    public void ApplyGraphicsSettingsLive()
    {
        EnsureLoaded();
        OnGraphicsSettingsAppliedEvent?.Invoke(current);
    }

    /// <summary>
    /// 패드 아이콘 표기를 바꾸는 즉시 화면에 반영합니다. (옵션 창에서 선택하는 동안의 실시간 피드백용)
    /// 저장은 '적용'(CommitChanges)에서 하고, 적용 없이 닫으면 옵션 창이 원래 값으로 되돌립니다.
    /// </summary>
    public void ApplyInputSettingsLive()
    {
        EnsureLoaded();
        OnInputSettingsAppliedEvent?.Invoke(current);
    }

    private void MarkDisplayDirty()
    {
        MarkDirty();
        isDisplayDirty = true;
    }

    // 표기용 헬퍼 (로컬라이징이 불필요한 항목만 담당)
    public static string GetResolutionLabel(EResolution _res)
    {
        int _idx = (int)_res;
        if (_idx >= 0 && _idx < resolutionLabels.Length) return resolutionLabels[_idx];
        return "Unknown";
    }

    /// <summary>전체화면일 때 표기할 현재 모니터 해상도 문자열입니다.</summary>
    public static string GetMonitorResolutionLabel()
    {
        DisplayUtil.GetMainDisplaySize(out int _width, out int _height);
        return _width + "x" + _height;
    }

    // 실제 적용 및 저장
    /// <summary>
    /// 화면(해상도·창모드·FPS)은 건드리지 않고, 하위 시스템에만 현재 값을 다시 알립니다.
    ///
    /// 옵션 창을 닫으며 실시간 미리보기(밝기·크로스헤어·패드 감도 등)를 원래 값으로 되돌릴 때처럼
    /// "값은 다시 반영해야 하지만 화면은 그대로여야 하는" 경우를 위한 경로입니다.
    /// 해상도·창 모드는 '적용'을 눌러야 화면에 걸리므로, 적용 없이 닫을 때는 되돌릴 화면이 없습니다.
    /// </summary>
    public void ApplyNonDisplaySettings()
    {
        EnsureLoaded();

        ApplyConfineCursorSetting();
        OnAudioSettingsAppliedEvent?.Invoke(current);
        OnGraphicsSettingsAppliedEvent?.Invoke(current);
        OnInputSettingsAppliedEvent?.Invoke(current);
    }

    /// <summary>
    /// 유저가 값을 바꾼 경우에만 적용하고 저장합니다. (옵션 창의 '적용')
    ///
    /// 판단 기준은 isDirty("파일이 최신이 아님")가 아니라 isApplyPending("아직 적용되지 않음")이다.
    /// 데이터 동의는 '적용' 안에서 이 함수보다 먼저 Save()까지 하므로, isDirty를 보면 "해상도와 동의를 함께 바꾸고
    /// 적용을 누르면 화면이 그대로"인 증상이 된다.
    /// </summary>
    public void CommitChanges()
    {
        if (false == isApplyPending && false == isDisplayDirty) return;

        EnsureLoaded();

        // 화면 항목을 건드린 경우에만, 그중 실제로 달라진 것만 다시 적용한다.
        // 볼륨만 조정했는데 창 크기가 바뀌는 일을 막기 위한 구분이다.
        if (true == isDisplayDirty)
        {
            ApplyChangedDisplaySettings();
            isDisplayDirty = false;
        }

        // 화면 항목이 아니라 위에서 빠질 수 있으므로 따로 반영한다. (값이 같으면 아무것도 하지 않는다)
        ApplyConfineCursorSetting();

        // 세 계열을 모두 알린다. ApplyNonDisplaySettings와 통지 범위가 달라지면
        // "적용을 눌렀는데 이 항목만 반영이 안 된다"는 경로가 생긴다.
        OnAudioSettingsAppliedEvent?.Invoke(current);
        OnGraphicsSettingsAppliedEvent?.Invoke(current);
        OnInputSettingsAppliedEvent?.Invoke(current);

        isApplyPending = false;

        Save();
    }

    /// <summary>
    /// 엔진 API만으로 적용 가능한 화면 관련 설정입니다.
    /// 다른 시스템에 의존하지 않으므로 부팅 시점에도 안전하게 호출할 수 있습니다.
    /// </summary>
    private void ApplyDisplaySettings()
    {
        ApplyScreen();
        ApplyFrameRate();

        // 백그라운드 일시정지 옵션. Off일 경우 백그라운드에서도 게임이 계속 실행됨
        Application.runInBackground = (EOnOff.Off == current.pauseOnUnfocus);

        ApplyConfineCursorSetting();
    }

    /// <summary>
    /// 화면 항목 중 마지막으로 건 값과 달라진 것만 적용합니다. (CommitChanges 전용)
    ///
    /// isDisplayDirty는 "건드린 적 있음"일 뿐이라 원래 값으로 되돌려도 내려가지 않습니다. 그대로 전부 다시 걸면
    /// 창 모드를 바꿨다 되돌린 뒤 음량만 적용해도 Screen.SetResolution이 실행됩니다.
    ///
    /// 반대로 값 비교만으로 판단해서도 안 됩니다. 못 읽었던 설정 파일을 되찾은 경우(RecoverUnreadableFileBeforeSave)에는
    /// current와 화면이 일부러 어긋나 있고, 그 화면은 다음 실행에 반영하기로 되어 있습니다.
    /// </summary>
    private void ApplyChangedDisplaySettings()
    {
        Application.runInBackground = (EOnOff.Off == current.pauseOnUnfocus);

        // 전체화면끼리는 해상도 값이 화면에 영향을 주지 않는다.
        bool _bothFullscreen = (EWindowMode.Fullscreen == appliedWindowMode) && (EWindowMode.Fullscreen == current.windowMode);
        bool _screenMatches = (appliedWindowMode == current.windowMode)
            && (true == _bothFullscreen || appliedResolution == current.resolution);

        if (true == bScreenApplied && true == _screenMatches)
        {
            // 화면은 걸지 않아도 확정한 해상도는 맞춰 둔다. 옵션 창을 연 채 Alt+Enter로 창 모드가 되면 이 값으로 창을 연다.
            appliedResolution = current.resolution;
            return;
        }

        ApplyScreen();
        ApplyFrameRate();
    }

    // 창 모드 커서 가두기

    // '적용'으로 반영된 값. current는 옵션 창에서 고르기만 한 값일 수 있어 따로 둔다.
    private EOnOff appliedConfineCursorInWindow = EOnOff.Off;
#if !(UNITY_STANDALONE_WIN && !UNITY_EDITOR)
    private bool bCursorLockApplied = false;
    private CursorLockMode appliedCursorLockMode = CursorLockMode.None;
#endif

    /// <summary>
    /// 지금 설정값의 창 모드 커서 가두기를 반영합니다. 화면 항목이 아니라서 적용 경로 세 곳이 모두 부릅니다.
    /// (ApplyDisplaySettings - 부팅, CommitChanges - '적용', ApplyNonDisplaySettings - 옵션 창 되돌리기)
    /// </summary>
    private void ApplyConfineCursorSetting()
    {
        EnsureLoaded();

        appliedConfineCursorInWindow = current.confineCursorInWindow;
        UpdateCursorConfine();
    }

    /// <summary>
    /// 창 모드이고 옵션이 켜져 있고 게임 창이 활성일 때만 커서를 창 안에 가둡니다. 그 밖에는 풉니다.
    /// 창 모드 여부는 설정값이 아니라 실제 화면(Screen.fullScreen)으로 본다. Alt+Enter로 바뀐 직후에도 맞게 따라가도록.
    /// 매 프레임 불리지만 바뀔 때만 엔진에 넣는다.
    /// </summary>
    private void UpdateCursorConfine()
    {
        bool _confine = EOnOff.On == appliedConfineCursorInWindow
            && false == Screen.fullScreen
            && true == Application.isFocused;

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        // Windows 빌드: Unity의 Confined는 커서 기준점만 가둬 나무 커서 그림이 오른쪽·아래로 창 밖에 삐져나간다.
        // 그림 크기만큼 줄인 영역을 직접 건다. 창 이동·크기 변경을 따라가야 해서 걸려 있는 동안은 매 프레임 비교한다.
        if (true == _confine) CursorClipWin32.Confine();
        else CursorClipWin32.Release();
        return;
#else
        CursorLockMode _mode = true == _confine ? CursorLockMode.Confined : CursorLockMode.None;
        if (true == bCursorLockApplied && _mode == appliedCursorLockMode) return;

        bCursorLockApplied = true;
        appliedCursorLockMode = _mode;
        Cursor.lockState = _mode;
#endif
    }

    /// <summary>
    /// 지금 설정대로라면 실제 적용될(또는 이미 적용되어 있는) 화면 크기를 계산만 합니다.
    /// Screen.SetResolution을 호출하지 않으므로, 화면을 실제로 바꾸지 않고도
    /// "지금 화면이 어떤 크기일지" 미리 알아야 하는 곳(PixelPerfectCamera 기준 해상도
    /// 계산 등)에서 안전하게 쓸 수 있습니다. ApplyScreen과 로직을 공유합니다.
    /// </summary>
    public void GetCurrentScreenTarget(out int _width, out int _height)
    {
        EnsureLoaded();

        GetScreenTarget(current.windowMode, current.resolution, out _width, out _height);
    }

    private static void GetScreenTarget(EWindowMode _windowMode, EResolution _resolution, out int _width, out int _height)
    {
        if (EWindowMode.Fullscreen == _windowMode)
        {
            // 전체화면 시 현재 모니터 해상도로 덮어쓰기 (기획 의도에 따라 다를 수 있음)
            DisplayUtil.GetMainDisplaySize(out _width, out _height);
        }
        else
        {
            // 저장된 값은 그대로 두고, 표시 불가능한 경우에만 적용 시점에 낮춘다. (EffectiveResolution과 같은 계산)
            DisplayUtil.GetMainDisplaySize(out int _maxWidth, out int _maxHeight);
            SettingsData.GetResolutionSize(SettingsData.ClampResolution(_resolution, _maxWidth, _maxHeight), out _width, out _height);
        }
    }

    private void ApplyScreen()
    {
        ApplyScreen(current.windowMode, current.resolution);
    }

    private void ApplyScreen(EWindowMode _windowMode, EResolution _resolution)
    {
        bool _isFullscreen = (EWindowMode.Fullscreen == _windowMode);

        // Alt+Enter 감지(CheckFullscreenToggledOutside)의 기준. 방금 건 전환이 엔진에 반영될 때까지는 어긋나도 기다린다.
        bScreenApplied = true;
        appliedWindowMode = _windowMode;
        appliedResolution = _resolution;
        fullscreenSettleDeadline = Time.unscaledTime + FULLSCREEN_SETTLE_SECONDS;
        fullscreenSettleFrame = Time.frameCount + FULLSCREEN_SETTLE_FRAMES;

        GetScreenTarget(_windowMode, _resolution, out int _width, out int _height);

        if (_width <= 0 || _height <= 0)
        {
            // 해상도를 알아내지 못했더라도 전체화면 여부는 반영해야 한다.
            // (그냥 return하면 유저가 전체화면을 골라도 아무 반응이 없다)
            Screen.fullScreen = _isFullscreen;

            // 크기는 몰라도 화면은 실제로 바뀌었으므로 구독자에게 알린다. 이 통지를 건너뛰면
            // 줌 연출이 꺼둔 CinemachinePixelPerfect가 복구되지 않는다.
            // (CameraMoveController.HandleScreenTargetResolved가 유일한 런타임 복구 경로다)
            // 이 시점의 Screen 값은 아직 변경 전이지만, 구독자들은 "바뀌었다"는 사실만 쓰거나
            // 다음 프레임에 실제 값으로 스스로 보정한다.
            OnScreenTargetResolvedEvent?.Invoke(Screen.width, Screen.height);
            return;
        }

        Screen.SetResolution(_width, _height, _isFullscreen);
        OnScreenTargetResolvedEvent?.Invoke(_width, _height);
    }

    /// <summary>
    /// 목표 fps와 모니터 주사율을 "같다"고 볼 허용 오차(Hz)입니다.
    /// 모니터는 60을 59.94로, 165를 164.8로 보고하는 등 정수로 떨어지지 않습니다.
    /// </summary>
    private const float refreshRateTolerance = 1.5f;

    private FrameRateLimiter frameRateLimiter;

    /// <summary>
    /// 엔진 설정과 무관하게 상한을 보장하는 리미터입니다. 싱글턴 오브젝트에 붙여 두므로
    /// 씬 전환에도 유지되고, 이 매니저와 수명을 같이합니다.
    /// </summary>
    private FrameRateLimiter Limiter
    {
        get
        {
            if (null == frameRateLimiter)
            {
                // 프리팹으로 배치된 경우 이미 붙어 있을 수 있으므로 먼저 찾아본다.
                frameRateLimiter = GetComponent<FrameRateLimiter>();

                if (null == frameRateLimiter)
                {
                    frameRateLimiter = gameObject.AddComponent<FrameRateLimiter>();
                }
            }
            return frameRateLimiter;
        }
    }

    /// <summary>QualitySettings.vSyncCount가 받는 최대값입니다. (4 = 네 번째 vblank마다 1프레임)</summary>
    private const int MAX_VSYNC_INTERVAL = 4;

    /// <summary>창이 다른 주사율의 모니터로 옮겨졌는지 확인하는 간격(초)입니다.</summary>
    private const float REFRESH_CHECK_INTERVAL = 1f;

    /// <summary>ApplyFrameRate가 아직 한 번도 판정하지 않았음을 뜻하는 값입니다.</summary>
    private const float REFRESH_NOT_APPLIED = -1f;

    /// <summary>마지막 ApplyFrameRate가 VSync 판정에 쓴 주사율입니다. (알 수 없었으면 0)</summary>
    private float appliedRefreshRate = REFRESH_NOT_APPLIED;

    private float nextRefreshCheckTime;

    /// <summary>벤치마크 측정 실행에서 상한을 모두 풀었는지입니다. 설정 파일에는 기록하지 않습니다.</summary>
    private bool isFrameCapLifted = false;

#if UNITY_EDITOR || BAOBAB_BENCHMARK
    /// <summary>
    /// 프레임 상한을 모두 풉니다. BenchmarkHarness가 -benchmark 실행에서만 부릅니다.
    /// 상한이 걸린 측정은 게임 성능이 아니라 리미터의 모양을 재기 때문입니다. (BenchmarkHarness의 [측정 유효성] 참고)
    /// 하네스와 같은 조건으로 컴파일되므로 출하 빌드에는 이 경로가 아예 없습니다.
    /// </summary>
    public void LiftFrameCapForBenchmark()
    {
        if (true == isFrameCapLifted) return;

        isFrameCapLifted = true;
        ApplyFrameRate();
    }
#endif

    private void ApplyFrameRate()
    {
        if (true == isFrameCapLifted)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Limiter.SetLimit(-1);
            return;
        }

        int _target = TARGET_FPS;
        float _refresh = GetMonitorRefreshRate(); // 알 수 없으면 0
        appliedRefreshRate = _refresh;

        // 1. 모니터 주사율이 목표 fps의 정수배(60/120/240Hz)면 VSync 간격으로 처리한다.
        //    120Hz면 두 번째, 240Hz면 네 번째 vblank마다 한 프레임을 내보내 60을 고르게 맞춘다.
        //    targetFrameRate 리미터는 스캔아웃과 무관한 타이머라 프레임 간격이 흔들리는데,
        //    이 프로젝트의 저해상도 RT + 픽셀 스냅(SubpixelSnapper) 파이프라인에서는
        //    그 지터가 Mathf.Round 경계를 넘나들며 픽셀 우글거림으로 증폭된다.
        //
        //    예전에 이 분기를 제거했던 이유는, vSyncCount가 0이 아니면 Unity가
        //    targetFrameRate를 아예 무시하는데 드라이버의 "수직 동기화: 끄기"가 VSync까지
        //    덮어쓰면 상한이 하나도 남지 않아 200+ FPS로 치솟았기 때문이다.
        //    이제는 FrameRateLimiter가 드라이버와 무관하게 상한을 보장하므로 안전하다.
        //
        //    주사율과 정수비가 아닌 조합(144/165Hz 모니터 등)은 원리상 균등 배분이
        //    불가능하므로 VSync를 쓰지 않고 기존대로 targetFrameRate로 제한한다.
        //    (VSync를 켜면 찢어짐은 없지만 프레임이 2·3 vblank로 번갈아 나가 끊겨 보인다)
        int _interval = (_refresh > 0f) ? Mathf.RoundToInt(_refresh / _target) : 0;
        bool _matchesRefresh = _interval >= 1
                               && _interval <= MAX_VSYNC_INTERVAL
                               && Mathf.Abs(_refresh - _target * _interval) <= refreshRateTolerance;

        QualitySettings.vSyncCount = _matchesRefresh ? _interval : 0;
        Application.targetFrameRate = _matchesRefresh ? -1 : _target;

        // 2. 어느 경로를 타든 최종 상한은 리미터가 보장한다.
        Limiter.SetLimit(_target);
    }

    /// <summary>
    /// 창이 다른 주사율의 모니터로 옮겨졌으면 프레임레이트 판정을 다시 합니다.
    /// VSync 간격은 주사율에 따라 정해지므로, 60Hz에서 켠 뒤 144Hz로 옮기면 그대로 두는 순간
    /// 144Hz vblank 위에서 리미터가 60으로 재우게 되어 프레임 간격이 들쭉날쭉해집니다.
    /// </summary>
    private void CheckRefreshRateChanged()
    {
        if (Time.unscaledTime < nextRefreshCheckTime) return;
        nextRefreshCheckTime = Time.unscaledTime + REFRESH_CHECK_INTERVAL;

        // 부팅 적용 전이거나 벤치마크로 상한을 푼 상태면 주사율과 무관하다.
        if (REFRESH_NOT_APPLIED == appliedRefreshRate || true == isFrameCapLifted) return;

        if (Mathf.Abs(GetMonitorRefreshRate() - appliedRefreshRate) <= refreshRateTolerance) return;

        ApplyFrameRate();
    }

    /// <summary>현재 모니터의 주사율(Hz)입니다. 알 수 없으면 0입니다.</summary>
    public static float GetMonitorRefreshRate()
    {
        return DisplayUtil.GetMainDisplayRefreshRate();
    }

    /// <summary>언어는 예외적으로 선택 즉시 화면에 반영됩니다. (저장은 부르는 쪽이 정합니다)</summary>
    private void ApplyLanguage()
    {
        ApplyLanguageToLocalization();
        OnLanguageChangedEvent?.Invoke(current.language);
    }

    private void ApplyLanguageToLocalization()
    {
        if (null == locManager) return;

        Language _langToSet = current.language switch
        {
            EOptionLanguage.Korean => Language.KR,
            EOptionLanguage.ChineseSimplified => Language.ZH_HANS,
            EOptionLanguage.ChineseTraditional => Language.ZH_HANT,
            EOptionLanguage.Japanese => Language.JA,
            EOptionLanguage.German => Language.DE,
            EOptionLanguage.French => Language.FR,
            EOptionLanguage.Portuguese => Language.PT,
            EOptionLanguage.Spanish => Language.ES,
            EOptionLanguage.Russian => Language.RU,
            EOptionLanguage.Polish => Language.PL,
            EOptionLanguage.Turkish => Language.TR,
            EOptionLanguage.SpanishLatAm => Language.ES_LATAM,
            EOptionLanguage.Italian => Language.IT,
            EOptionLanguage.Ukrainian => Language.UK,
            EOptionLanguage.Czech => Language.CS,
            EOptionLanguage.Indonesian => Language.ID,
            EOptionLanguage.Vietnamese => Language.VI,
            _ => Language.EN
        };
        locManager.SetLanguage(_langToSet);
    }

    /// <summary>
    /// 저장된 설정을 읽어옵니다. 파일이 없거나 손상되었으면 기본값을 사용합니다.
    /// isLoaded와 짝을 이루어야 하므로 반드시 EnsureLoaded를 통해서만 호출합니다.
    /// (직접 부르면 상태가 어긋납니다)
    /// </summary>
    private void Load()
    {
        ESettingsLoadResult _result = SettingsRepository.TryLoad(out current);

        // 유저가 고른 언어가 아직 없으면(첫 실행이거나 파일을 폐기한 경우) 기본값인 한국어를 그대로
        // 쓰지 않고 환경에서 추론한다. 근거와 우선순위는 LanguageAutoDetect 주석 참고.
        // Loaded일 때는 파일에 유저의 선택이 들어 있으므로 절대 건드리지 않는다.
        if (ESettingsLoadResult.Loaded != _result)
        {
            current.language = LanguageAutoDetect.Resolve();
        }

        // 손상·변조된 값만 교정한다. 현재 모니터에 맞춘 해상도 보정은 적용 시점에만 수행하며
        // 저장값에는 반영하지 않는다. (작은 화면에 임시로 연결한 것만으로 설정이 사라지지 않도록)
        bool _corrected = current.Validate();

        // 다음 두 경우에는 정리된 값을 한 번 기록해 파일을 최신 상태로 만든다.
        //  - Discarded: 못 쓰는 파일(구버전·손상)이 남아 있어, 그대로 두면 매 실행 같은 경고가 반복된다.
        //  - Loaded + 교정 발생: 범위를 벗어난 값이 파일에 계속 남지 않도록 한다.
        // Unreadable은 일부러 빠져 있다. 파일 내용이 멀쩡한데 잠깐 못 읽었을 뿐일 수 있어, 여기서
        // 기록하면 유저가 맞춰둔 설정을 기본값으로 덮어쓰게 된다. 다음 실행에서 다시 읽어보게 둔다.
        isDirty = (ESettingsLoadResult.Discarded == _result)
               || (ESettingsLoadResult.Loaded == _result && true == _corrected);

        // 못 읽은 경우는 저장할 때 파일을 다시 읽어 합친다(RecoverUnreadableFileBeforeSave).
        bLoadedUnreadable = (ESettingsLoadResult.Unreadable == _result);
        unreadableBaseline = current;

        // 로드 직후의 적용은 Bootstrap이 담당하므로 여기서는 세우지 않는다.
        // (여기서 세우면 유저가 아무것도 바꾸지 않았는데 옵션 창을 닫는 것만으로 화면이 다시 적용된다)
        isDisplayDirty = false;
        isApplyPending = false;
    }

    /// <summary>
    /// 유저가 값을 바꾼 적이 있을 때만 파일에 기록합니다.
    /// _force는 값 변경 여부와 무관하게 기록해야 할 때만 사용합니다.
    /// </summary>
    public void Save(bool _force = false)
    {
        // 예약된 지연 저장이 있었다면 지금 기록으로 갈음된다.
        pendingSaveTime = NO_PENDING_SAVE;

        if (false == isDirty && false == _force) return;

        // 시작할 때 파일을 못 읽어 기본값으로 진행 중이면, 덮어쓰기 전에 파일을 다시 읽는다(아래 함수 참고).
        if (true == bLoadedUnreadable && false == RecoverUnreadableFileBeforeSave()) return;

        // 기록에 실패하면 isDirty를 그대로 둔다. 내려버리면 이후 Save()(종료 저장 포함)가 "바뀐 게 없음"으로
        // 건너뛰어, 파일에 예전 값이 남은 채 다음 실행이 그 값으로 켜진다(동의 철회가 기록되지 않아 수집이 다시 켜지는 등).
        // 다음 저장 · 종료 저장 때 다시 시도한다.
        if (false == SettingsRepository.Save(current)) return;

        isDirty = false;
    }

    // 시작할 때 설정 파일이 있었는데 읽지 못했다(잠금 등, ESettingsLoadResult.Unreadable). 이번 실행은 기본값으로 진행 중이다.
    // 이 상태에서는 첫 실행처럼 보여 언어 · 동의 팝업이 뜨고, 답하는 순간의 저장이 유저 설정 파일을 기본값으로 덮어썼다.
    private bool bLoadedUnreadable;

    // 읽기 직후의 값(기본값 + 언어 추론). 이번 실행에서 유저가 바꾼 항목을 가려내는 기준이다.
    private SettingsData unreadableBaseline;

    private static System.Reflection.FieldInfo[] settingsDataFields;

    /// <summary>
    /// 덮어쓰기 전에 파일을 다시 읽는다. 지금은 읽히면 파일 값 위에 이번 실행에서 바꾼 항목만 얹어 저장하고,
    /// 여전히 못 읽으면 저장하지 않는다(파일을 지키고 다음 저장 · 종료 때 다시 시도). 파일이 없거나 못 쓰는 파일이면 그대로 저장한다.
    /// </summary>
    private bool RecoverUnreadableFileBeforeSave()
    {
        ESettingsLoadResult _result = SettingsRepository.TryLoad(out SettingsData _fileData);

        if (ESettingsLoadResult.Unreadable == _result)
        {
            Debug.LogWarning("[SettingsManager] The settings file is still unreadable; the save is held so the file is not overwritten.");
            return false;
        }

        bLoadedUnreadable = false;
        if (ESettingsLoadResult.Loaded != _result) return true;

        _fileData.Validate();
        current = MergeSessionChanges(_fileData, unreadableBaseline, current);

        // 되찾은 설정을 언어 · 소리 · 입력에 바로 반영한다. 화면(해상도 · 창 모드)은 실행 중에 창이 튀지 않도록 다음 실행에 반영된다.
        ApplyLanguage();
        ApplyNonDisplaySettings();
        return true;
    }

    // _fileData 위에, _session에서 _baseline과 달라진 필드(이번 실행에서 유저가 바꾼 것)만 덮는다.
    private static SettingsData MergeSessionChanges(SettingsData _fileData, SettingsData _baseline, SettingsData _session)
    {
        if (null == settingsDataFields)
        {
            settingsDataFields = typeof(SettingsData).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        }

        object _merged = _fileData;
        object _base = _baseline;
        object _now = _session;
        for (int i = 0; i < settingsDataFields.Length; i++)
        {
            System.Reflection.FieldInfo _field = settingsDataFields[i];
            object _sessionValue = _field.GetValue(_now);
            if (Equals(_sessionValue, _field.GetValue(_base))) continue;

            _field.SetValue(_merged, _sessionValue);
        }

        return (SettingsData)_merged;
    }

    private const float NO_PENDING_SAVE = -1f;

    /// <summary>
    /// 마지막 호출로부터 이 시간(초)만큼 조용해지면 실제로 파일에 기록합니다.
    /// 드래그 중에는 계속 뒤로 밀리고, 손을 뗀 뒤 한 번만 기록됩니다.
    /// </summary>
    private const float SAVE_DEBOUNCE_SECONDS = 0.5f;

    /// <summary>다음 지연 저장 시각(unscaled). NO_PENDING_SAVE면 예약 없음.</summary>
    private float pendingSaveTime = NO_PENDING_SAVE;

    /// <summary>
    /// 저장을 조금 뒤로 미룹니다. 슬라이더처럼 값이 연속으로 쏟아지는 조작에 씁니다.
    ///
    /// 매 변화마다 Save()를 부르면 드래그하는 동안 프레임당 한 번씩
    /// JSON 직렬화 + 임시 파일 쓰기 + File.Replace가 돌아 프레임이 끊긴다.
    ///
    /// 미뤄둔 사이에 게임이 죽어도 값을 잃지 않는다. isDirty가 그대로 서 있어서
    /// OnApplicationQuit의 Save()가 기록하고, '적용'의 CommitChanges도 마찬가지다.
    /// </summary>
    public void SaveDeferred()
    {
        EnsureLoaded();
        if (false == isDirty) return;

        pendingSaveTime = Time.unscaledTime + SAVE_DEBOUNCE_SECONDS;
    }

    // 모니터 주사율 변화를 확인하고, 예약된 지연 저장을 흘려보내는 곳.
    // 둘 다 할 일이 없으면 시각 비교 몇 번으로 끝난다.
    private void Update()
    {
        CheckRefreshRateChanged();
        CheckFullscreenToggledOutside();
        UpdateCursorConfine();

        if (NO_PENDING_SAVE == pendingSaveTime) return;
        if (Time.unscaledTime < pendingSaveTime) return;

        Save();
    }

    // Alt+Enter(Player Settings의 allowFullscreenSwitch)는 엔진이 직접 창 모드를 뒤집어 설정값이 따라가지 않았다.
    // 옵션에는 이전 창 모드가 남고, 창 모드 → 전체화면은 창 크기 그대로 늘려 그려 픽셀 크기가 고르지 않았다.
    // ApplyScreen이 마지막으로 건 창 모드와 실제 화면이 어긋나면 바깥에서 바뀐 것으로 보고 설정을 그쪽으로 맞춘다.
    private bool bScreenApplied = false;
    private EWindowMode appliedWindowMode = EWindowMode.Fullscreen;
    private EResolution appliedResolution;

    // ApplyScreen 직후에는 전환이 아직 반영 전일 수 있어 어긋나도 기다린다. 시간(2초)과 프레임(10프레임)을 둘 다 넘겨야
    // 바깥 전환으로 본다 - 포커스 없이 떠 플레이어 루프가 멈춰 있던 동안 시간만 흐른 경우(반영할 프레임이 없었음)에
    // 유저가 방금 고른 모드를 엔진에 남은 예전 모드로 되돌리지 않도록. 한 번 맞으면 NOT_SETTLING.
    private const float FULLSCREEN_SETTLE_SECONDS = 2f;
    private const int FULLSCREEN_SETTLE_FRAMES = 10;
    private const float NOT_SETTLING = -1f;
    private float fullscreenSettleDeadline = NOT_SETTLING;
    private int fullscreenSettleFrame;

    // 옵션 창이 열려 있어 미룬 동기화 저장. 창이 닫히며 BeforeQuitSaveRevert가 비워질 때 기록한다.
    private bool bWindowModeSyncSavePending = false;

    /// <summary>
    /// Alt+Enter처럼 설정 밖에서 바뀐 창 모드를 설정값에 맞췄을 때 알립니다. 옵션 창이 되돌리기 기준을 옮기는 데 씁니다.
    /// (OnWindowModeChangedEvent도 함께 발행됩니다)
    /// </summary>
    public event Action<EWindowMode> OnWindowModeSyncedFromScreenEvent;

    private void CheckFullscreenToggledOutside()
    {
        // 에디터 게임 뷰는 설정과 무관하게 늘 창 모드로 읽혀, 여기서 맞추면 설정 파일을 창 모드로 바꿔 버린다.
        if (true == Application.isEditor) return;
        if (false == bScreenApplied) return;
        // Alt+Enter는 게임 창에 포커스가 있을 때만 일어난다. 최소화 · 다른 창 전환 중에는 창 상태가 잠깐 다르게 읽힐 수 있어
        // (백그라운드 실행이 켜져 있다) 판단하지 않는다. 돌아온 뒤에도 어긋나 있으면 그때 맞춘다.
        if (false == Application.isFocused) return;

        bool _isFullscreenNow = Screen.fullScreen;
        if (_isFullscreenNow == (EWindowMode.Fullscreen == appliedWindowMode))
        {
            fullscreenSettleDeadline = NOT_SETTLING;
            return;
        }

        if (NOT_SETTLING != fullscreenSettleDeadline
            && (Time.unscaledTime < fullscreenSettleDeadline || Time.frameCount < fullscreenSettleFrame)) return;

        SyncWindowModeFromScreen(true == _isFullscreenNow ? EWindowMode.Fullscreen : EWindowMode.Windowed);
    }

    private void SyncWindowModeFromScreen(EWindowMode _mode)
    {
        EnsureLoaded();

        Debug.Log($"[SettingsManager] Window mode changed outside the settings (Alt+Enter): {appliedWindowMode} -> {_mode}");

        current.windowMode = _mode;
        isDirty = true;

        // 화면을 설정 규칙대로 다시 건다: 전체화면은 모니터 해상도, 창 모드는 설정 해상도.
        // 옵션 창이 열려 있으면(BeforeQuitSaveRevert가 있으면) 바꾸기만 하고 적용하지 않은 해상도가 current에 있을 수 있어
        // 마지막으로 적용한 해상도를 쓴다.
        bool _optionsOpen = (null != beforeQuitSaveRevert);
        ApplyScreen(_mode, true == _optionsOpen ? appliedResolution : current.resolution);

        // 옵션 창이 열려 있으면 적용하지 않은 값까지 기록되지 않도록, 창이 닫혀(되돌리기 · 적용 뒤) BeforeQuitSaveRevert가
        // 비워질 때 저장한다. 그 전에 꺼지면 isDirty가 서 있어 종료 저장이 기록한다.
        if (true == _optionsOpen)
        {
            bWindowModeSyncSavePending = true;
        }
        else
        {
            Save();
        }

        OnWindowModeChangedEvent?.Invoke(current.windowMode);
        OnWindowModeSyncedFromScreenEvent?.Invoke(current.windowMode);
    }

    // 유틸리티
    private static int IterateEnum(int _current, int _length, int _delta)
    {
        if (_length <= 0) return 0;

        // 나머지 연산으로 감싼다. 한 칸씩 이동(_delta = ±1)에서는 이전 구현과 결과가 같고,
        // 두 칸 이상 이동해도 양 끝으로 튀지 않고 제대로 순환한다.
        int _newVal = (_current + _delta) % _length;
        if (_newVal < 0) _newVal += _length;
        return _newVal;
    }

    /// <summary>
    /// 옵션 창을 닫지 않고 게임을 종료해도 변경분이 남도록 보강합니다.
    /// 바꾼 게 없으면 Save()가 스스로 스킵하므로 빈 파일이 생기지 않습니다.
    /// (SaveDeferred로 미뤄둔 변경분도 여기서 함께 기록됩니다)
    /// </summary>
    private void OnApplicationQuit()
    {
        // 옵션 창이 열린 채 꺼지면, 창이 "적용"을 눌러야 반영되는 항목(창 모드·해상도 등)의 바꾸기만 한 값을 먼저 되돌린다.
        // 그대로 저장하면 적용하지 않은 창 모드로 다음 실행이 켜진다. 바로 반영되는 항목(음량 등)은 그대로 저장한다.
        // 필드로 직접 비운다. 속성으로 비우면 미룬 동기화 저장(아래 setter)이 되돌리기 전에 먼저 기록해 버린다.
        Action revert = beforeQuitSaveRevert;
        beforeQuitSaveRevert = null;
        bWindowModeSyncSavePending = false;
        revert?.Invoke();

        Save();

        // 에디터는 플레이 모드를 나가도 커서 가두기가 남을 수 있다. 빌드에서는 프로세스가 끝나며 풀린다.
        Cursor.lockState = CursorLockMode.None;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        CursorClipWin32.Release();
#endif
    }

    /// <summary>
    /// 종료 저장 직전에 부를 되돌리기. 옵션 창이 열려 있는 동안만 창이 넣고, 닫을 때 비운다.
    /// </summary>
    public Action BeforeQuitSaveRevert
    {
        get { return beforeQuitSaveRevert; }
        set
        {
            beforeQuitSaveRevert = value;

            // 옵션 창이 닫혔다(UI_Option.ForceHide가 되돌리기 뒤에 비운다). 열려 있는 동안 미룬 Alt+Enter 동기화를 지금 기록한다.
            if (null == value && true == bWindowModeSyncSavePending)
            {
                bWindowModeSyncSavePending = false;
                Save();
            }
        }
    }

    private Action beforeQuitSaveRevert;

    private void OnDestroy()
    {
        OnLanguageChangedEvent = null;
        OnWindowModeChangedEvent = null;
        OnWindowModeSyncedFromScreenEvent = null;
        OnAudioSettingsAppliedEvent = null;
        OnGraphicsSettingsAppliedEvent = null;
        OnInputSettingsAppliedEvent = null;
        OnScreenTargetResolvedEvent = null;
        OnDataConsentChangedEvent = null;

        if (instance == this)
        {
            instance = null;
        }
    }
}
