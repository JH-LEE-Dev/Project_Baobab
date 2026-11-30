using System;
using System.Collections.Generic;
using System.Globalization;
using DG.Tweening;
using PresentationLayer.VFX;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

/// <summary>
/// 도전과제 창. 메인메뉴의 로그라이크 하위 메뉴 "도전과제"에서 연다. 기록 창(UIView_RoguelikeRecords)과 같은 판 디자인이다.
/// 창은 RoguelikeChallengeViewData 목록을 받아 그리기만 한다(정의 · 달성 판정 · 저장은 Application Layer 몫). 목록이 비면 안내 문구를 보인다.
///
/// [구성] 어두운 딤 위 가운데 한 장(Panel_Book 360x282): 위쪽 가장자리의 명판(폭 272, "도전과제") + 본문 340x250 + 오른쪽 여백의 세로 스크롤바.
///   본문은 위쪽 머리줄(높이 30: "달성" 라벨 · "n / 총수" · 백분율 · 달성 게이지) + 칸 목록 뷰포트 340x220(세로 ScrollRect)이다(시안 B 리본, Docs/Roguelike/_Work/ChallengeUI_B_Ribbon_Plan.md).
///   한 칸은 UI_RoguelikeChallengeRow(최소 높이 42, 간격 0 - 칸 아래 구분선으로 나눔)이다.
///   뒤로 버튼(BTN_Back)은 옵션 창 BTN_Close와 같은 모양(UI_OptionButton)으로 판 아래 테두리 바깥, 판 왼쪽 끝에 놓는다. 패드 모드에서만 버튼 오른쪽에 B 아이콘이 뜬다.
///   정렬 명판(기본 · 달성순 · 미달성순)은 판 아래 테두리 바깥 오른쪽 끝이다. 기록 창 탭 명판과 같은 모양(양 끝 화살표 클릭, 패드 모드에서만 화살표 안쪽 LB / RB 아이콘)이다.
///
/// [조작] 닫기 = 딤 클릭 · 뒤로 버튼 · 패드 B(UICancelEvent) · Esc(SetStandaloneClose(true)로 직접 받는다 - 메인메뉴는 깊이 관리가 없다).
///   입력 모드 UI는 모달 공통(RoguelikeModalInput)이 건다. 칸은 읽기 전용이라 호버 · 선택 · 포커스(효과음 · 커서 상자)가 없고, 목록은 위아래로 스크롤만 한다.
///   마우스: 휠 한 칸 16px을 목표로 부드럽게 따라간다(지수 보간, 그리는 위치는 정수 픽셀 - 장치 모드와 상관없이 받는다). 끌기 · 스크롤바도 그대로 되고,
///   포인터를 누르는 순간 남은 보간은 그 자리에서 멈춘다. 정렬은 명판 양 끝 화살표 클릭.
///   패드: 왼쪽 · 오른쪽 스틱과 D패드 위아래로 계속 스크롤(같은 보간), LB / RB = 정렬 바꾸기(UITabShiftEvent, 패드 모드에서만 - 기록 창 탭과 같다).
///   창이 떠 있는 동안 EventSystem 선택은 비워 둔다(뒤쪽 화면 버튼이 패드 이동으로 움직이지 않게).
/// </summary>
public class UIView_RoguelikeChallenges : UIView_RoguelikeModalBase
{
    // 판 크기는 기록 창과 같다. 칸 높이는 최소 42(빌더의 ChallengeRowHeight와 같은 값)이고, 언어별 리본 높이 · 팁 줄 수에 맞춰 칸마다 늘어난다(UI_RoguelikeChallengeRow.FitHeight).
    private const float RowHeight = 42f;
    private const float RowGap = 0f;
    // 18개 언어 규격 명판 최소 폭(기록 창 탭 명판과 같은 272). 글자가 더 넓으면 글자 폭 + 양쪽 여백 만큼 넓힌다.
    private const float SpecPlateWidth = 272f;
    private const float PlatePadding = 24f;

    private const float SlideEpsilon = 0.01f;
    // 본문 세로 스크롤(unscaled): 휠 한 칸 = 16px(이전 ScrollRect 휠 감도 6 x 8/3과 같은 거리, 기록 창과 같다). 위치는 목표를 지수 보간으로 따라가고(초당 계수 18, 약 0.13초에 95%)
    // 목표와 0.5px 안이면 붙인다. 패드는 스틱 · D패드 기울기만큼 초당 240px로 목표를 민다(데드존 0.25 바깥을 0~1로 다시 매핑, D패드는 1).
    private const float WheelNotchPixels = 16f;
    private const float ScrollSmoothing = 18f;
    private const float ScrollSnapEpsilon = 0.5f;
    private const float PadScrollSpeed = 240f;
    private const float PadStickDeadzone = 0.25f;
    // ScrollRect 기본 휠은 끈다(이 창이 UIScrollNotchEvent로 받아 보간한다). 끌기 · 관성은 ScrollRect 그대로다.
    private const float BodyWheelSensitivity = 0f;

    // 정렬: 0 = 기본(정의 순서), 1 = 달성순(달성 칸 먼저), 2 = 미달성순(미달성 칸 먼저). 같은 무리 안은 정의 순서를 지킨다.
    private const int SortDefault = 0;
    private const int SortCleared = 1;
    private const int SortUncleared = 2;
    private const int SortCount = 3;
    // 정렬 명판 폭 = 세 정렬 이름 중 가장 넓은 글자 + 양쪽 (화살표 22 + LB/RB 아이콘 자리 17) + 여백 10, 짝수로 올림(기록 창 탭 명판과 같은 공식). 바꿀 때 폭이 흔들리지 않는다.
    private const float SortArrowWidth = 22f;
    private const float SortKeyIconWidth = 17f;
    private const float SortPlateSlack = 10f;
    // 정렬을 바꿀 때 피드백(기록 창 탭 전환 · 옵션 선택기와 같은 값): 누른 쪽 화살표가 바깥으로 3px 밀렸다가 0.1초 OutQuad로 돌아오고,
    // 이름은 누른 방향에서 12px 미끄러져 들어오며(0.14초 OutBack) 금색에서 원래 색으로 돌아온다(0.22초).
    private const float ArrowNudgeDistance = 3f;
    private const float ArrowNudgeSeconds = 0.1f;
    private const float SortSlideDistance = 12f;
    private const float SortSlideSeconds = 0.14f;
    private const float SortColorSeconds = 0.22f;
    private static readonly Color SortFlashColor = new Color(1f, 0.835f, 0.31f, 1f);

    private const float DimFadeSeconds = 0.18f;
    private const float PanelEnterSeconds = 0.2f;
    private const float PanelEnterOffset = 6f;
    private const int InitialRowCapacity = 8;

    // 리본 펼침: 첫 달성 칸은 0.30초 뒤, 이후 (보이는) 달성 칸마다 0.06초씩 늦게 시작한다.
    private const float ClearGlowFirstDelay = 0.30f;
    private const float ClearGlowStagger = 0.06f;
    // 칸 등장: 0.10초 + (보이는) 칸 순번 x 0.04초 뒤 5px 아래에서 올라오며 나타난다.
    private const float RowEntranceFirstDelay = 0.10f;
    private const float RowEntranceStagger = 0.04f;

    // 머리줄(높이 30, 본문 340 안 위쪽): 글자 영역은 게이지 위 18px, 게이지는 y 18에 높이 7.
    private const int HeaderGaugeY = 18;
    private const int HeaderGaugeHeight = 7;
    private const float HeaderLabelX = 2f;
    private const float HeaderCountGap = 6f;
    private const float HeaderPercentRight = 2f;
    private const float HeaderTextSlack = 2f;
    private const float HeaderGaugeFillDelay = 0.15f;
    private const float HeaderGaugeFillSeconds = 0.5f;
    private const float HeaderGaugeShineSpeed = 90f;
    private const int HeaderGaugeShineMargin = 40;
    private const int HeaderGaugeShineWidth = 3;
    private const float HeaderTickRate = 60f;
    // 칸 안 리본 위아래 여백(윗선 1 + 여백 2 / 여백 2 + 아랫선 1)
    private const int RibbonInkPadding = 3;
    private const int DefaultRibbonHeight = 15;
    private const float MeasureWidth = 10000f;
    private static readonly Color32 GaugeBackColor = new Color32(0x16, 0x0D, 0x09, 255);
    private static readonly Color32 GaugeTopLineColor = new Color32(0x4A, 0x32, 0x26, 255);
    private static readonly Color32 GaugeFillColor = new Color32(0xE8, 0xA8, 0x38, 255);
    private static readonly Color32 GaugeFillTopColor = new Color32(0xFF, 0xF2, 0xB8, 255);
    private static readonly Color32 GaugeFillBottomColor = new Color32(0xA8, 0x61, 0x1C, 255);
    private static readonly Color32 GaugeTickColor = new Color32(0x2A, 0x1A, 0x12, 255);
    private static readonly Color32 GaugeShineColor = new Color32(255, 255, 255, 115);
    private const int ClearShardSeedStep = 977;
    private const int ClearShardSeedBase = 13;

    // 문구 키(RoguelikeUI.json)
    private const string TitleKey = "Roguelike_Menu_Challenges";
    private const string EmptyKey = "Roguelike_Challenges_Empty";
    private const string ClearedLabelKey = "Roguelike_Challenges_ClearedLabel";
    // 정렬 이름(SortDefault · SortCleared · SortUncleared 순서). 검수 도구(RoguelikeChallengeListValidator)가 같은 배열을 쓴다.
    public static readonly string[] SortKeys = { "Roguelike_Challenges_Sort_Default", "Roguelike_Challenges_Sort_Cleared", "Roguelike_Challenges_Sort_Uncleared" };

    public event Action ClosedEvent;

    //외부 의존성 (프리팹에서 연결 - LumberBoy/UI/Build Roguelike Challenges)
    [Header("화면")]
    [SerializeField] private CanvasGroup dimGroup;
    [SerializeField] private Button dimButton;
    [SerializeField] private RectTransform panelRoot;

    [Header("명판")]
    [SerializeField] private RectTransform titlePlate;
    [SerializeField] private TMP_Text titleText;

    [Header("본문")]
    [SerializeField] private RectTransform rowRoot;
    [SerializeField] private UI_RoguelikeChallengeRow rowTemplate;
    [SerializeField] private TMP_Text emptyText;

    [Header("머리줄")]
    [SerializeField, Tooltip("본문 위쪽 머리줄(340x30). 달성 칸이 없는 빈 목록이면 끈다.")] private RectTransform headerRoot;
    [SerializeField, Tooltip("\"달성\" 라벨.")] private TMP_Text headerLabel;
    [SerializeField, Tooltip("\"달성 수 / 총수\".")] private TMP_Text headerCount;
    [SerializeField, Tooltip("달성 비율(백분율). 오른쪽 끝 정렬.")] private TMP_Text headerPercent;
    [SerializeField, Tooltip("달성 게이지(바탕 · 채움 · 눈금 · 광택)를 그리는 그래픽(기본 UI 머티리얼, 원점 = 머리줄 왼쪽 아래).")] private UI_LootGlowParticles headerGauge;

    [Header("본문 세로 스크롤")]
    [SerializeField, Tooltip("본문 칸 목록(340x220 마스크)의 세로 ScrollRect. rowRoot(칸 묶음)가 content다.")] private ScrollRect bodyScroll;
    [SerializeField] private RectTransform bodyViewport;
    [SerializeField, Tooltip("본문 오른쪽 여백의 세로 스크롤바(보유 카드 창과 같은 그림). 내용이 넘칠 때만 보인다.")] private UI_RoguelikeScrollbar bodyBar;
    [SerializeField, Tooltip("달성 칸에서 튀는 조각 공용 층(판 아래, 본문 마스크 밖).")] private UI_ChallengeClearShards clearShards;

    [Header("뒤로 · 패드 아이콘")]
    [SerializeField, Tooltip("판 아래 왼쪽의 뒤로 버튼(옵션 BTN_Close와 같은 UI_OptionButton). 마우스 클릭용 - 패드는 B 단축키.")]
    private UI_OptionButton backButton;
    [SerializeField, Tooltip("패드 모드에서만 켜는 아이콘 묶음(뒤로 버튼의 B). 키보드 모드에서는 끈다.")]
    private RectTransform[] padOnlyItems = new RectTransform[0];
    [SerializeField] private UI_KeyboardImage[] keyGuideImages = new UI_KeyboardImage[0];

    [Header("정렬")]
    [SerializeField, Tooltip("판 아래 오른쪽의 정렬 명판(기록 창 탭 명판과 같은 그림). 폭은 정렬 이름에 맞춰 런타임이 정한다.")] private RectTransform sortPlate;
    [SerializeField, Tooltip("지금 정렬 이름(기본 · 달성순 · 미달성순).")] private TMP_Text sortText;
    [SerializeField, Tooltip("명판 왼쪽 화살표(이전 정렬).")] private Button sortPrevButton;
    [SerializeField, Tooltip("명판 오른쪽 화살표(다음 정렬).")] private Button sortNextButton;
    [SerializeField, Tooltip("왼쪽 화살표 그림(누르면 바깥으로 밀렸다 돌아온다).")] private RectTransform sortPrevArrow;
    [SerializeField, Tooltip("오른쪽 화살표 그림(누르면 바깥으로 밀렸다 돌아온다).")] private RectTransform sortNextArrow;

    //내부 의존성
    private LocalizationManager localizationManager;
    private InputManager inputManager;
    // 받은 목록(정의 순서 그대로)과 지금 정렬로 보이는 순서(challenges의 번호). 칸 i에는 challenges[displayOrder[i]]가 들어간다.
    private readonly List<RoguelikeChallengeViewData> challenges = new List<RoguelikeChallengeViewData>(InitialRowCapacity);
    private readonly List<int> displayOrder = new List<int>(InitialRowCapacity);
    private readonly List<UI_RoguelikeChallengeRow> rows = new List<UI_RoguelikeChallengeRow>(InitialRowCapacity);

    //상태 변수
    private bool bStandaloneClose;
    private Vector2 panelBasePosition;
    private bool bPanelBaseCaptured;
    private float bodyContentHeight;
    private int ribbonHeight = DefaultRibbonHeight;
    private int titleBaseline = RibbonInkPadding;
    private float headerRatio;
    private float openElapsed;
    private int lastGaugeTick = int.MinValue;
    // 정렬은 창을 닫았다 열어도 유지한다(게임을 끄면 기본으로 돌아온다, 저장하지 않는다).
    private int currentSort = SortDefault;
    // 본문 스크롤: 보간 중인 실제 값(소수) · 목표 · 마지막으로 이 창이 rowRoot에 넣은 값(이와 다르면 끌기 · 관성 · 스크롤바가 옮긴 것).
    private float scrollCurrent;
    private float scrollTarget;
    private float lastAppliedScroll;
    private Vector2 sortTextBasePosition;
    private Color sortTextBaseColor = Color.white;
    private bool bSortTextBaseCaptured;
    private Vector2 sortPrevArrowBase;
    private Vector2 sortNextArrowBase;
    private bool bSortArrowBaseCaptured;

    // 캐싱 델리게이트
    private Action cancelHandler;
    private Action escHandler;
    private Action languageChangedHandler;
    private Action<EInputDeviceType> deviceChangedHandler;
    private Action<int> tabShiftHandler;
    private Action<int> scrollNotchHandler;
    private UnityEngine.Events.UnityAction sortPrevHandler;
    private UnityEngine.Events.UnityAction sortNextHandler;
    private UnityEngine.Events.UnityAction<Vector2> bodyScrolledHandler;
    private Action<float> bodyBarHandler;

    private bool IsGamepadMode => null != inputManager && true == inputManager.IsGamepadMode;

    public override void Initialize(UIViewContext _ctx)
    {
        base.Initialize(_ctx);

        localizationManager = viewCtx?.localizationManager;
        inputManager = viewCtx?.inputManager;

        cancelHandler = RequestClose;
        escHandler = RequestClose;
        tabShiftHandler = OnTabShift;
        scrollNotchHandler = OnScrollNotch;
        sortPrevHandler = OnSortPrevClicked;
        sortNextHandler = OnSortNextClicked;
        bodyScrolledHandler = OnBodyScrolled;
        bodyBarHandler = OnBodyBarRequested;
        languageChangedHandler = OnLanguageChanged;
        deviceChangedHandler = OnDeviceChanged;

        if (null != dimButton)
        {
            dimButton.onClick.RemoveListener(RequestClose);
            dimButton.onClick.AddListener(RequestClose);
        }

        for (int i = 0; keyGuideImages.Length > i; i++)
        {
            if (null != keyGuideImages[i]) keyGuideImages[i].Initialize(inputManager);
        }

        if (null != backButton) backButton.Initialize(RequestClose, SoundID.MainMenuDot01, SoundID.None);
        if (null != sortPrevButton)
        {
            sortPrevButton.onClick.RemoveListener(sortPrevHandler);
            sortPrevButton.onClick.AddListener(sortPrevHandler);
        }
        if (null != sortNextButton)
        {
            sortNextButton.onClick.RemoveListener(sortNextHandler);
            sortNextButton.onClick.AddListener(sortNextHandler);
        }

        if (null != rowTemplate) rowTemplate.gameObject.SetActive(false);
        if (null != bodyScroll)
        {
            bodyScroll.scrollSensitivity = BodyWheelSensitivity;
            bodyScroll.onValueChanged.RemoveListener(bodyScrolledHandler);
            bodyScroll.onValueChanged.AddListener(bodyScrolledHandler);
        }
        if (null != bodyBar)
        {
            bodyBar.ScrollRequestedEvent -= bodyBarHandler;
            bodyBar.ScrollRequestedEvent += bodyBarHandler;
        }
    }

    /// <summary>깊이 관리(ESC 닫기)가 없는 화면(메인메뉴)에서 열 때 켠다. 켜면 키보드 Esc를 이 창이 직접 받아 닫는다.</summary>
    public void SetStandaloneClose(bool _bStandalone)
    {
        bStandaloneClose = _bStandalone;
    }

    /// <summary>목록을 복사해 창을 열고 등장 연출을 시작한다. 목록이 비면(null 포함) 안내 문구가 나온다.</summary>
    public void OpenChallenges(IReadOnlyList<RoguelikeChallengeViewData> _challenges)
    {
        challenges.Clear();
        if (null != _challenges)
        {
            for (int i = 0; _challenges.Count > i; i++) challenges.Add(_challenges[i]);
        }

        Show();
        Sound.PlayUI(SoundID.ResultUIOpen);

        // 칸은 선택 대상이 아니다: 여는 쪽(메인메뉴 · ESC 메뉴)이 남긴 선택과 커서 상자를 걷어 뒤쪽 버튼이 패드 이동으로 움직이지 않게 한다. 닫히면 여는 쪽이 자기 선택을 되돌린다.
        ClearSelection();
        viewCtx?.cursorBoxUI?.Hide();
        ResetSortFeedback();
        ApplyStaticTexts();
        RefreshPadGuide();
        ApplyHeaderValues();
        RefreshRows();
        ResetBodyScroll();
        PlayClearGlows(true);
        PlayEnter();
    }

    protected override void OnShowContent()
    {
        if (null != inputManager && null != inputManager.inputReader)
        {
            inputManager.inputReader.UICancelEvent -= cancelHandler;
            inputManager.inputReader.UICancelEvent += cancelHandler;
            inputManager.inputReader.ESCButtonPressedEvent -= escHandler;
            if (true == bStandaloneClose) inputManager.inputReader.ESCButtonPressedEvent += escHandler;
            inputManager.inputReader.InputDeviceChangedEvent -= deviceChangedHandler;
            inputManager.inputReader.InputDeviceChangedEvent += deviceChangedHandler;
            inputManager.inputReader.UITabShiftEvent -= tabShiftHandler;
            inputManager.inputReader.UITabShiftEvent += tabShiftHandler;
            inputManager.inputReader.UIScrollNotchEvent -= scrollNotchHandler;
            inputManager.inputReader.UIScrollNotchEvent += scrollNotchHandler;
        }

        if (null != localizationManager)
        {
            localizationManager.OnLanguageChanged -= languageChangedHandler;
            localizationManager.OnLanguageChanged += languageChangedHandler;
        }
    }

    protected override void OnHideContent()
    {
        UnbindInput();
        ReleaseSelection();
        ResetBodyScroll();
        if (null != dimGroup) dimGroup.DOKill();
        if (null != panelRoot) panelRoot.DOKill();
        ResetSortFeedback();
        StopClearGlows();
        ClosedEvent?.Invoke();
    }

    // // 칸 등장 · 달성 칸 리본 연출

    /// <summary>
    /// 창이 열릴 때 1회: 켜진 칸을 위에서부터 훑어 본문 뷰포트에 일부라도 보이는 칸은 순번(보이는 칸 순서)대로 등장 연출을 켜고,
    /// 보이는 달성 칸은 순번(보이는 달성 칸 순서)대로 지연을 주어 리본 펼침을 켠 뒤 튀는 조각을 리본 위로 예약한다(조각 층은 판 아래라 본문 마스크에 잘리지 않는다).
    /// 보이지 않는 칸은 등장 연출 없이 바로 보이고, 보이지 않는 달성 칸은 리본이 이미 펼쳐진 채 반복 연출(광택 · 반짝임)만 돈다. 광택 위상(order)은 달성 칸 전체 순번이다.
    /// _bUnfurl이 false면(정렬을 바꿀 때) 칸 등장만 다시 하고 리본은 펼쳐진 채로 두며 튀는 조각도 내지 않는다.
    /// </summary>
    private void PlayClearGlows(bool _bUnfurl)
    {
        if (null != clearShards) clearShards.Clear();
        SyncShardView();

        int order = 0;
        int visibleOrder = 0;
        int visibleClearedOrder = 0;
        for (int i = 0; rows.Count > i; i++)
        {
            UI_RoguelikeChallengeRow row = rows[i];
            if (false == row.gameObject.activeSelf)
            {
                row.StopEntrance();
                row.StopClearGlow();
                continue;
            }

            bool bVisible = IsRowOverlappingBody(row.Rect);
            if (true == bVisible)
            {
                row.PlayEntrance(RowEntranceFirstDelay + visibleOrder * RowEntranceStagger);
                visibleOrder++;
            }
            else
            {
                row.StopEntrance();
            }

            if (false == row.IsCleared)
            {
                row.StopClearGlow();
                continue;
            }

            float delay = ClearGlowFirstDelay + visibleClearedOrder * ClearGlowStagger;
            row.PlayClearGlow(delay, order, true == _bUnfurl && true == bVisible);

            if (true == _bUnfurl && true == bVisible)
            {
                visibleClearedOrder++;
                if (null != clearShards && null != rowRoot)
                {
                    // 튀는 조각은 펼침이 끝난 리본 위에서 터진다(시작점 = 리본 몸통 사각형). (좌표는 본문 내용 기준 - 스크롤하면 칸을 따라간다)
                    row.GetRibbonRect(out int ribbonX, out int ribbonY, out int ribbonWidth, out int ribbonRectHeight);
                    Transform layer = clearShards.transform;
                    Vector3 local = layer.InverseTransformPoint(row.Rect.TransformPoint(new Vector3(ribbonX, -ribbonY, 0f)));
                    Vector3 origin = layer.InverseTransformPoint(rowRoot.TransformPoint(Vector3.zero));
                    Vector3 rowTop = layer.InverseTransformPoint(row.Rect.TransformPoint(new Vector3(0f, row.Rect.rect.yMax, 0f)));
                    float originX = Mathf.Round(origin.x);
                    float originY = Mathf.Round(origin.y);
                    clearShards.Burst(new Vector2(Mathf.Round(local.x) - originX, Mathf.Round(local.y) - originY), ribbonWidth, ribbonRectHeight, Mathf.Round(rowTop.y) - originY, row.Rect.rect.height, delay + UI_ChallengeClearGlow.RevealSeconds, ClearShardSeedBase + order * ClearShardSeedStep);
                }
            }

            order++;
        }
    }

    private void StopClearGlows()
    {
        for (int i = 0; rows.Count > i; i++)
        {
            rows[i].StopClearGlow();
            rows[i].StopEntrance();
        }
        if (null != clearShards) clearShards.Clear();
    }

    /// <summary>매 프레임(unscaled): 조각 층에 지금 스크롤 위치를 먼저 넘긴 뒤, 조각 층과, 본문 뷰포트와 세로로 겹치는 칸의 등장 연출 · 달성 칸 리본 연출만 60fps로 진행한다. 가려진 칸은 멈췄다가 다시 보이면 이어서 돈다.</summary>
    private void TickClearGlows()
    {
        float deltaTime = Time.unscaledDeltaTime;
        SyncShardView();
        if (null != clearShards) clearShards.Tick(deltaTime);

        for (int i = 0; rows.Count > i; i++)
        {
            UI_RoguelikeChallengeRow row = rows[i];
            if (false == row.gameObject.activeSelf) continue;
            if (false == IsRowOverlappingBody(row.Rect)) continue;

            row.TickEntrance(deltaTime);
            if (true == row.IsCleared) row.TickClearGlow(deltaTime);
        }
    }

    /// <summary>칸이 본문 뷰포트와 세로로 겹치는지 본다(칸 위치와 스크롤 값으로 계산, 월드 코너를 쓰지 않는다).</summary>
    private bool IsRowOverlappingBody(RectTransform _row)
    {
        if (null == rowRoot || null == bodyViewport) return true;

        float top = rowRoot.anchoredPosition.y + _row.anchoredPosition.y;
        return top > -bodyViewport.rect.height && top - _row.rect.height < 0f;
    }

    /// <summary>조각 층에 내용 원점(정수 px)과 본문 뷰포트 사각형(위 · 아래 · 왼 · 오른)을 그 층의 로컬 좌표로 넘긴다. 할당 없음.</summary>
    private void SyncShardView()
    {
        if (null == clearShards || null == rowRoot || null == bodyViewport) return;

        Transform layer = clearShards.transform;
        Vector3 origin = layer.InverseTransformPoint(rowRoot.TransformPoint(Vector3.zero));
        Rect viewRect = bodyViewport.rect;
        Vector3 viewTopLeft = layer.InverseTransformPoint(bodyViewport.TransformPoint(new Vector3(viewRect.xMin, viewRect.yMax, 0f)));
        Vector3 viewBottomRight = layer.InverseTransformPoint(bodyViewport.TransformPoint(new Vector3(viewRect.xMax, viewRect.yMin, 0f)));
        clearShards.SetView(new Vector2Int(Mathf.RoundToInt(origin.x), Mathf.RoundToInt(origin.y)), Mathf.Round(viewTopLeft.y), Mathf.Round(viewBottomRight.y), Mathf.Round(viewTopLeft.x), Mathf.Round(viewBottomRight.x));
    }

    // // 칸 · 배치 (정수 픽셀)

    private UI_RoguelikeChallengeRow GetRow(int _index)
    {
        while (rows.Count <= _index && null != rowTemplate && null != rowRoot)
        {
            UI_RoguelikeChallengeRow row = Instantiate(rowTemplate, rowRoot);
            row.Initialize();
            rows.Add(row);
        }
        return rows[_index];
    }

    /// <summary>지금 정렬대로 칸을 채운다. 칸은 풀로 돌려 쓰고(모자랄 때만 만들고 남는 칸은 끈다) 비면 안내 문구를 켠다.</summary>
    private void RefreshRows()
    {
        BuildDisplayOrder();

        int count = displayOrder.Count;
        for (int i = 0; count > i; i++)
        {
            UI_RoguelikeChallengeRow row = GetRow(i);
            if (null == row) { count = i; break; }

            RoguelikeChallengeViewData data = challenges[displayOrder[i]];
            row.SetChallenge(in data);
        }

        for (int i = 0; rows.Count > i; i++) rows[i].gameObject.SetActive(i < count);
        if (null != emptyText) emptyText.gameObject.SetActive(0 == count);

        LayoutRows();
    }

    /// <summary>정렬 순서: 기본은 정의 순서 그대로, 달성순은 달성 칸 → 미달성 칸, 미달성순은 미달성 칸 → 달성 칸(같은 무리 안은 정의 순서). 할당 없음.</summary>
    private void BuildDisplayOrder()
    {
        displayOrder.Clear();
        int count = challenges.Count;
        if (SortDefault == currentSort)
        {
            for (int i = 0; count > i; i++) displayOrder.Add(i);
            return;
        }

        bool bClearedFirst = SortCleared == currentSort;
        for (int pass = 0; 2 > pass; pass++)
        {
            bool bWantCleared = (0 == pass) == bClearedFirst;
            for (int i = 0; count > i; i++)
            {
                if (bWantCleared == challenges[i].bCleared) displayOrder.Add(i);
            }
        }
    }

    private void LayoutRows()
    {
        if (null == rowRoot) return;

        RefreshInkMetrics();
        LayoutHeader();

        float width = Mathf.Round(rowRoot.rect.width);
        float y = 0f;
        for (int i = 0; rows.Count > i; i++)
        {
            if (false == rows[i].gameObject.activeSelf) continue;

            RectTransform rect = rows[i].Rect;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rows[i].SetRibbonMetrics(ribbonHeight, titleBaseline);
            float height = rows[i].FitHeight(RowHeight);
            rect.sizeDelta = new Vector2(width, height);
            rows[i].ApplyLayout(width, height);
            rect.anchoredPosition = new Vector2(0f, -y);
            y += height + RowGap;
        }

        // 판은 항상 같은 크기다. 내용이 본문 높이를 넘을 때만 세로 스크롤 + 스크롤바가 켜진다.
        bodyContentHeight = Mathf.Max(0f, y - RowGap);
        float viewportHeight = null != bodyViewport ? bodyViewport.rect.height : bodyContentHeight;
        rowRoot.sizeDelta = new Vector2(width, Mathf.Max(bodyContentHeight, viewportHeight));
        if (null != bodyScroll) bodyScroll.vertical = bodyContentHeight > viewportHeight + SlideEpsilon;
        ClampBodyScroll();
        UpdateBodyBar();
    }

    // // 머리줄

    /// <summary>머리줄 값: 달성 수 / 총수 · 백분율 문자열과 게이지 목표 비율. 목록이 비면 머리줄을 끈다.</summary>
    private void ApplyHeaderValues()
    {
        int total = challenges.Count;
        int cleared = 0;
        for (int i = 0; total > i; i++)
        {
            if (true == challenges[i].bCleared) cleared++;
        }

        headerRatio = 0 < total ? cleared / (float)total : 0f;
        int percent = Mathf.FloorToInt(headerRatio * 100f + 0.5f);
        if (null != headerCount) headerCount.text = string.Concat(cleared.ToString(CultureInfo.InvariantCulture), " / ", total.ToString(CultureInfo.InvariantCulture));
        if (null != headerPercent) headerPercent.text = string.Concat(percent.ToString(CultureInfo.InvariantCulture), "%");
        if (null != headerRoot) headerRoot.gameObject.SetActive(0 < total);
    }

    /// <summary>
    /// 이 언어의 리본 높이와 제목 기준선을 실제 폰트로 잰다(1-4 공식): 도전과제 제목 전부 + 머리줄 문구의 잉크 범위(기준선 위 + 아래)를 합쳐
    /// ribbonHeight = 1 + 2 + 잉크 높이 + 2 + 1, titleBaseline = 3 + 잉크 위쪽. 모든 칸이 같은 값을 쓰므로 칸마다 글자 높이가 달라지지 않는다. 폰트 교체 이후에 불러야 한다.
    /// </summary>
    private void RefreshInkMetrics()
    {
        ribbonHeight = DefaultRibbonHeight;
        titleBaseline = RibbonInkPadding;
        if (null == headerLabel || null == headerLabel.font) return;

        TMP_FontAsset font = headerLabel.font;
        float fontSize = headerLabel.fontSize;
        float top = float.MinValue;
        float bottom = float.MaxValue;
        for (int i = 0; challenges.Count > i; i++) UI_RoguelikeChallengeRow.MeasureInk(font, fontSize, challenges[i].title, ref top, ref bottom);
        UI_RoguelikeChallengeRow.MeasureInk(font, fontSize, headerLabel.text, ref top, ref bottom);
        if (null != headerCount) UI_RoguelikeChallengeRow.MeasureInk(font, fontSize, headerCount.text, ref top, ref bottom);
        if (null != headerPercent) UI_RoguelikeChallengeRow.MeasureInk(font, fontSize, headerPercent.text, ref top, ref bottom);
        if (top < bottom) return;

        int above = Mathf.Max(0, Mathf.CeilToInt(top));
        int below = Mathf.Max(0, Mathf.CeilToInt(-bottom));
        ribbonHeight = RibbonInkPadding * 2 + above + below;
        titleBaseline = RibbonInkPadding + above;
    }

    /// <summary>머리줄 글자 배치: 라벨 x 2, 수치는 라벨 오른쪽 6px, 백분율은 오른쪽 끝(x 338) 오른쪽 정렬. 세로는 머리줄 문구의 잉크 높이로 게이지 위 18px 안에서 가운데 맞춘다.</summary>
    private void LayoutHeader()
    {
        if (null == headerLabel || null == headerLabel.font) return;

        float top = float.MinValue;
        float bottom = float.MaxValue;
        float fontSize = headerLabel.fontSize;
        UI_RoguelikeChallengeRow.MeasureInk(headerLabel.font, fontSize, headerLabel.text, ref top, ref bottom);
        if (null != headerCount) UI_RoguelikeChallengeRow.MeasureInk(headerLabel.font, fontSize, headerCount.text, ref top, ref bottom);
        if (null != headerPercent) UI_RoguelikeChallengeRow.MeasureInk(headerLabel.font, fontSize, headerPercent.text, ref top, ref bottom);

        int above = top < bottom ? 0 : Mathf.Max(0, Mathf.CeilToInt(top));
        int below = top < bottom ? 0 : Mathf.Max(0, Mathf.CeilToInt(-bottom));
        int margin = Mathf.Max(0, (HeaderGaugeY - (above + below)) / 2);
        float rectTop = margin + above - Mathf.Round(UI_RoguelikeChallengeRow.MeasureAscent(headerLabel));
        float lineHeight = Mathf.Ceil(UI_RoguelikeChallengeRow.MeasureLineHeight(headerLabel));

        float labelWidth = Mathf.Ceil(headerLabel.GetPreferredValues(headerLabel.text, MeasureWidth, MeasureWidth).x);
        headerLabel.rectTransform.sizeDelta = new Vector2(labelWidth + HeaderTextSlack, lineHeight);
        headerLabel.rectTransform.anchoredPosition = new Vector2(HeaderLabelX, -rectTop);

        if (null != headerCount)
        {
            float countWidth = Mathf.Ceil(headerCount.GetPreferredValues(headerCount.text, MeasureWidth, MeasureWidth).x);
            headerCount.rectTransform.sizeDelta = new Vector2(countWidth + HeaderTextSlack, lineHeight);
            headerCount.rectTransform.anchoredPosition = new Vector2(HeaderLabelX + labelWidth + HeaderCountGap, -rectTop);
        }

        if (null != headerPercent)
        {
            float percentWidth = Mathf.Ceil(headerPercent.GetPreferredValues(headerPercent.text, MeasureWidth, MeasureWidth).x);
            headerPercent.rectTransform.sizeDelta = new Vector2(percentWidth + HeaderTextSlack, lineHeight);
            headerPercent.rectTransform.anchoredPosition = new Vector2(-HeaderPercentRight, -rectTop);
        }
    }

    /// <summary>
    /// 매 프레임(unscaled): 60fps 틱이 바뀔 때만 게이지를 다시 그린다. 채움은 0.15 ~ 0.65초에 0 -> 달성 비율(OutCubic),
    /// 채운 구간 안에서만 3x4 흰색 45% 광택이 초당 90px로 왼 -> 오른쪽으로 지나가고, 25 · 50 · 75% 눈금이 위에 겹친다.
    /// </summary>
    private void TickHeaderGauge(float _deltaTime)
    {
        if (null == headerGauge || null == headerRoot || false == headerRoot.gameObject.activeInHierarchy) return;

        openElapsed += _deltaTime;
        int tick = Mathf.FloorToInt(openElapsed * HeaderTickRate);
        if (tick == lastGaugeTick) return;

        lastGaugeTick = tick;

        int width = Mathf.RoundToInt(headerRoot.rect.width);
        int height = Mathf.RoundToInt(headerRoot.rect.height);
        float t = Mathf.Clamp01((tick / HeaderTickRate - HeaderGaugeFillDelay) / HeaderGaugeFillSeconds);
        float inverse = 1f - t;
        int fillWidth = Mathf.FloorToInt((width - 2) * headerRatio * (1f - inverse * inverse * inverse) + 0.5f);

        // 머리줄 위 기준 y(아래로 증가)를 그래픽 좌표(왼쪽 아래 원점, 위로 증가)로 뒤집어 쌓는다. 게이지 7줄 = [gaugeBottom, gaugeBottom + 7).
        headerGauge.BeginQuads();
        int gaugeBottom = height - HeaderGaugeY - HeaderGaugeHeight;
        int gaugeTop = gaugeBottom + HeaderGaugeHeight;
        headerGauge.Rect(0, gaugeBottom, width, gaugeTop, GaugeBackColor);
        headerGauge.Rect(0, gaugeTop - 1, width, gaugeTop, GaugeTopLineColor);
        if (0 < fillWidth)
        {
            // 채움 5줄: 위 1px 밝은 줄, 아래 1px 어두운 줄
            headerGauge.Rect(1, gaugeBottom + 1, 1 + fillWidth, gaugeTop - 1, GaugeFillColor);
            headerGauge.Rect(1, gaugeTop - 2, 1 + fillWidth, gaugeTop - 1, GaugeFillTopColor);
            headerGauge.Rect(1, gaugeBottom + 1, 1 + fillWidth, gaugeBottom + 2, GaugeFillBottomColor);

            int shine = Mathf.FloorToInt(tick / HeaderTickRate * HeaderGaugeShineSpeed % (width + HeaderGaugeShineMargin) - HeaderGaugeShineMargin * 0.5f + 0.5f);
            if (0 < shine && shine < fillWidth)
            {
                int x0 = 1 + shine;
                int x1 = Mathf.Min(x0 + HeaderGaugeShineWidth, 1 + fillWidth);
                headerGauge.Rect(x0, gaugeBottom + 2, x1, gaugeBottom + 6, GaugeShineColor);
            }
        }

        for (int q = 1; 4 > q; q++)
        {
            int x = Mathf.FloorToInt(width * q / 4f + 0.5f);
            headerGauge.Rect(x, gaugeBottom, x + 1, gaugeTop, GaugeTickColor);
        }

        headerGauge.Commit();
    }

    private void LayoutTitlePlate()
    {
        if (null == titlePlate || null == titleText) return;

        float textWidth = Mathf.Ceil(titleText.GetPreferredValues(titleText.text, 10000f, 10000f).x);
        float width = Mathf.Max(SpecPlateWidth, textWidth + PlatePadding * 2f);
        int even = Mathf.CeilToInt(width);
        if (0 != even % 2) even++;
        titlePlate.sizeDelta = new Vector2(even, titlePlate.sizeDelta.y);
    }

    private void CapturePanelBase()
    {
        if (true == bPanelBaseCaptured || null == panelRoot) return;

        panelBasePosition = panelRoot.anchoredPosition;
        bPanelBaseCaptured = true;
    }

    private void PlayEnter()
    {
        openElapsed = 0f;
        lastGaugeTick = int.MinValue;
        TickHeaderGauge(0f);

        if (null != dimGroup)
        {
            dimGroup.DOKill();
            dimGroup.alpha = 0f;
            dimGroup.DOFade(1f, DimFadeSeconds).SetUpdate(true);
        }

        if (null != panelRoot)
        {
            CapturePanelBase();
            panelRoot.DOKill();
            panelRoot.anchoredPosition = panelBasePosition + new Vector2(0f, -PanelEnterOffset);
            panelRoot.DOAnchorPos(panelBasePosition, PanelEnterSeconds, true).SetEase(Ease.OutCubic).SetUpdate(true);
        }
    }

    // // 닫기 · 문구

    /// <summary>딤 클릭 · 뒤로 버튼 · 패드 B(UICancelEvent) · 메인메뉴의 Esc.</summary>
    private void RequestClose()
    {
        if (false == IsVisible) return;

        Hide();
    }

    /// <summary>닫힘 효과음은 여기서 낸다(어떤 경로로 닫아도 한 번).</summary>
    public override void Hide()
    {
        if (true == IsVisible) Sound.PlayUI(SoundID.MainClick);
        base.Hide();
    }

    private void ApplyStaticTexts()
    {
        if (null != titleText) titleText.text = Localize(TitleKey);
        if (null != emptyText) emptyText.text = Localize(EmptyKey);
        if (null != headerLabel) headerLabel.text = Localize(ClearedLabelKey);
        if (null != sortText) sortText.text = Localize(SortKeys[currentSort]);
        LayoutTitlePlate();
        LayoutSortPlate();
    }

    /// <summary>정렬 명판 폭: 이 언어의 세 정렬 이름 중 가장 넓은 글자 + 양쪽 (화살표 + LB/RB 자리) + 여백, 짝수(가운데 글자가 반 픽셀에 걸리지 않게).</summary>
    private void LayoutSortPlate()
    {
        if (null == sortPlate || null == sortText) return;

        float textWidth = 0f;
        for (int i = 0; SortKeys.Length > i; i++) textWidth = Mathf.Max(textWidth, Mathf.Ceil(sortText.GetPreferredValues(Localize(SortKeys[i]), MeasureWidth, MeasureWidth).x));
        int even = Mathf.CeilToInt(textWidth + (SortArrowWidth + SortKeyIconWidth) * 2f + SortPlateSlack);
        if (0 != even % 2) even++;
        sortPlate.sizeDelta = new Vector2(even, sortPlate.sizeDelta.y);
    }

    /// <summary>뒤로 버튼의 B 아이콘과 정렬 명판의 LB / RB 아이콘은 패드 모드에서만 보인다. 판 · 명판 크기는 그대로 둔다.</summary>
    private void RefreshPadGuide()
    {
        bool bPad = true == IsGamepadMode;
        for (int i = 0; padOnlyItems.Length > i; i++)
        {
            if (null != padOnlyItems[i]) padOnlyItems[i].gameObject.SetActive(bPad);
        }
    }

    private void OnDeviceChanged(EInputDeviceType _device)
    {
        if (false == IsVisible) return;
        RefreshPadGuide();
    }

    // // 정렬

    /// <summary>패드 LB / RB: 이전 / 다음 정렬. 키보드 · 마우스 모드는 명판 화살표 클릭만 받는다(기록 창 탭과 같다).</summary>
    private void OnTabShift(int _direction)
    {
        if (false == IsVisible || false == IsGamepadMode || 0 == _direction) return;

        ChangeSort(0 < _direction ? 1 : -1);
    }

    private void OnSortPrevClicked()
    {
        if (false == IsVisible) return;
        ChangeSort(-1);
    }

    private void OnSortNextClicked()
    {
        if (false == IsVisible) return;
        ChangeSort(1);
    }

    /// <summary>
    /// 정렬을 한 칸 넘긴다(세 가지를 돈다): 명판 피드백(화살표 밀림 · 이름 미끄러짐 · 금색 번쩍임) · 탭 전환과 같은 클릭음, 칸을 새 순서로 채우고 맨 위로 돌린 뒤
    /// 보이는 칸의 등장 연출만 다시 한다(리본은 펼쳐진 채, 튀는 조각 없음).
    /// </summary>
    private void ChangeSort(int _direction)
    {
        currentSort = (currentSort + SortCount + _direction) % SortCount;
        PlaySortFeedback(_direction);
        if (null != sortText) sortText.text = Localize(SortKeys[currentSort]);
        Sound.PlayUI(SoundID.OptionClick);

        RefreshRows();
        ResetBodyScroll();
        PlayClearGlows(false);
    }

    private void CaptureSortFeedbackBase()
    {
        if (false == bSortTextBaseCaptured && null != sortText)
        {
            sortTextBasePosition = sortText.rectTransform.anchoredPosition;
            sortTextBaseColor = sortText.color;
            bSortTextBaseCaptured = true;
        }

        if (false == bSortArrowBaseCaptured)
        {
            if (null != sortPrevArrow) sortPrevArrowBase = sortPrevArrow.anchoredPosition;
            if (null != sortNextArrow) sortNextArrowBase = sortNextArrow.anchoredPosition;
            bSortArrowBaseCaptured = true;
        }
    }

    /// <summary>정렬 명판 피드백을 멈추고 화살표 · 이름을 제자리 · 원래 색으로 돌린다.</summary>
    private void ResetSortFeedback()
    {
        CaptureSortFeedbackBase();
        if (null != sortPrevArrow)
        {
            sortPrevArrow.DOKill();
            sortPrevArrow.anchoredPosition = sortPrevArrowBase;
        }
        if (null != sortNextArrow)
        {
            sortNextArrow.DOKill();
            sortNextArrow.anchoredPosition = sortNextArrowBase;
        }
        if (null == sortText) return;

        sortText.rectTransform.DOKill();
        sortText.DOKill();
        sortText.rectTransform.anchoredPosition = sortTextBasePosition;
        sortText.color = sortTextBaseColor;
    }

    /// <summary>기록 창 탭 전환과 같은 피드백: 누른 쪽 화살표가 바깥으로 밀렸다 돌아오고, 이름은 누른 방향에서 정수 픽셀로 미끄러져 들어오며 금색에서 원래 색으로 돌아온다(unscaled).</summary>
    private void PlaySortFeedback(int _direction)
    {
        ResetSortFeedback();

        RectTransform arrow = 0 < _direction ? sortNextArrow : sortPrevArrow;
        if (null != arrow)
        {
            Vector2 arrowBase = 0 < _direction ? sortNextArrowBase : sortPrevArrowBase;
            float outward = 0 < _direction ? 1f : -1f;
            arrow.anchoredPosition = new Vector2(arrowBase.x + outward * ArrowNudgeDistance, arrowBase.y);
            arrow.DOAnchorPosX(arrowBase.x, ArrowNudgeSeconds, true).SetEase(Ease.OutQuad).SetUpdate(true);
        }

        if (null == sortText) return;

        float dir = 0 < _direction ? 1f : -1f;
        sortText.rectTransform.anchoredPosition = new Vector2(sortTextBasePosition.x + dir * SortSlideDistance, sortTextBasePosition.y);
        sortText.rectTransform.DOAnchorPosX(sortTextBasePosition.x, SortSlideSeconds, true).SetEase(Ease.OutBack).SetUpdate(true);

        Color from = SortFlashColor;
        from.a = sortTextBaseColor.a;
        sortText.color = from;
        sortText.DOColor(sortTextBaseColor, SortColorSeconds).SetEase(Ease.OutQuad).SetUpdate(true);
    }

    /// <summary>
    /// 제목 · 팁은 호출한 쪽이 번역해 넘긴 문자열이라 여기서는 명판 · 정렬 이름 · 안내 문구만 새 언어로 바꾸고, 칸 높이를 다시 맞춘다.
    /// LocalizationManager.SetLanguage가 폰트 교체(FontLocalizer.SetLanguage)를 마친 뒤 이 이벤트를 부르므로 새 폰트 기준으로 잴 수 있다.
    /// </summary>
    private void OnLanguageChanged()
    {
        if (false == IsVisible) return;
        ApplyStaticTexts();
        LayoutRows();
    }

    private string Localize(string _key)
    {
        return null != localizationManager ? localizationManager.GetText(_key) : string.Empty;
    }

    private void UnbindInput()
    {
        if (null != inputManager && null != inputManager.inputReader)
        {
            inputManager.inputReader.UICancelEvent -= cancelHandler;
            inputManager.inputReader.ESCButtonPressedEvent -= escHandler;
            inputManager.inputReader.InputDeviceChangedEvent -= deviceChangedHandler;
            inputManager.inputReader.UITabShiftEvent -= tabShiftHandler;
            inputManager.inputReader.UIScrollNotchEvent -= scrollNotchHandler;
        }

        if (null != localizationManager) localizationManager.OnLanguageChanged -= languageChangedHandler;
    }

    // // 스크롤 (본문 세로)

    /// <summary>본문 세로 스크롤이 바뀌었다(끌기 · 관성 · 스크롤바 · 보간).</summary>
    private void OnBodyScrolled(Vector2 _normalized)
    {
        UpdateBodyBar();
        SyncShardView();
    }

    private void UpdateBodyBar()
    {
        if (null == bodyBar || null == rowRoot || null == bodyViewport) return;

        bodyBar.Refresh(bodyViewport.rect.height, bodyContentHeight, rowRoot.anchoredPosition.y);
    }

    /// <summary>스크롤바를 누르거나 끌었다: 그 위치로 바로 옮긴다(보간 없이, 목표도 같이).</summary>
    private void OnBodyBarRequested(float _ratio)
    {
        if (null == rowRoot || null == bodyViewport) return;

        if (null != bodyScroll) bodyScroll.StopMovement();
        JumpBodyScroll(Mathf.Round(_ratio * GetMaxScroll()));
    }

    private float GetMaxScroll()
    {
        float viewportHeight = null != bodyViewport ? bodyViewport.rect.height : bodyContentHeight;
        return Mathf.Max(0f, bodyContentHeight - viewportHeight);
    }

    private void SetBodyScroll(float _scroll)
    {
        if (null == rowRoot) return;

        rowRoot.anchoredPosition = new Vector2(rowRoot.anchoredPosition.x, _scroll);
        lastAppliedScroll = _scroll;
        UpdateBodyBar();
    }

    /// <summary>보간 없이 그 자리로 옮기고 목표 · 현재 값을 맞춘다.</summary>
    private void JumpBodyScroll(float _scroll)
    {
        scrollCurrent = _scroll;
        scrollTarget = _scroll;
        SetBodyScroll(_scroll);
    }

    /// <summary>본문 스크롤을 맨 위로 되돌린다(창을 열 때 · 닫을 때 · 정렬을 바꿀 때).</summary>
    private void ResetBodyScroll()
    {
        if (null != bodyScroll) bodyScroll.StopMovement();
        JumpBodyScroll(0f);
    }

    /// <summary>내용이 줄어 스크롤 범위를 벗어난 본문 위치와 목표를 범위 안으로 돌린다.</summary>
    private void ClampBodyScroll()
    {
        if (null == rowRoot) return;

        float max = GetMaxScroll();
        scrollTarget = Mathf.Clamp(scrollTarget, 0f, max);
        float scroll = rowRoot.anchoredPosition.y;
        float clamped = Mathf.Clamp(scroll, 0f, max);
        if (clamped == scroll) return;

        if (null != bodyScroll) bodyScroll.StopMovement();
        JumpBodyScroll(clamped);
    }

    /// <summary>
    /// 마우스 휠 한 칸(위 +1 / 아래 -1): 목표를 16px 옮긴다. 실제 위치는 AdvanceScroll이 보간으로 따라간다. 내용이 본문보다 짧으면 받지 않는다.
    /// 장치 모드는 보지 않는다: 장치 전환은 Update에서 폴링으로 정해져 휠 이벤트보다 늦으므로, 패드 모드에서 굴린 첫 칸도 받아야 버려지지 않는다(예전 ScrollRect 휠과 같다).
    /// 끌기로 던진 관성이 남아 있으면 먼저 멈춘다: 관성이 도는 동안은 AdvanceScroll이 그 위치를 받아들이기만 해서 휠 목표가 덮여 버린다. 목표는 관성이 멈춘 그 자리에서 잡는다.
    /// </summary>
    private void OnScrollNotch(int _direction)
    {
        if (false == IsVisible || null == rowRoot || null == bodyScroll || false == bodyScroll.vertical) return;

        if (0f < bodyScroll.velocity.sqrMagnitude) bodyScroll.StopMovement();
        AdoptExternalScroll();
        scrollTarget = Mathf.Clamp(scrollTarget - _direction * WheelNotchPixels, 0f, GetMaxScroll());
    }

    /// <summary>끌기 · 관성 · 스크롤바처럼 이 창 밖에서 옮긴 위치를 보간의 현재 값 · 목표로 받아들인다(서로 싸우지 않게).</summary>
    private bool AdoptExternalScroll()
    {
        if (null == rowRoot) return false;

        float scroll = rowRoot.anchoredPosition.y;
        if (Mathf.Abs(scroll - lastAppliedScroll) <= SlideEpsilon) return false;

        scrollCurrent = scroll;
        scrollTarget = scroll;
        lastAppliedScroll = scroll;
        return true;
    }

    /// <summary>
    /// 패드 세로 입력(-1 ~ 1, 위가 +): 왼쪽 · 오른쪽 스틱 중 더 기운 쪽을 데드존 바깥에서 0~1로 다시 매핑하고, D패드가 눌려 있으면 그쪽(1)을 쓴다.
    /// 이 창 전용 입력이라 본편 액션 맵을 건드리지 않고 장치를 직접 읽는다(카드 도감 LT/RT와 같은 방식).
    /// </summary>
    private static float ReadPadScrollAxis()
    {
        UnityEngine.InputSystem.Gamepad pad = UnityEngine.InputSystem.Gamepad.current;
        if (null == pad) return 0f;

        float dpad = pad.dpad.y.ReadValue();
        if (0.5f <= Mathf.Abs(dpad)) return Mathf.Sign(dpad);

        float left = pad.leftStick.y.ReadValue();
        float right = pad.rightStick.y.ReadValue();
        float stick = Mathf.Abs(left) >= Mathf.Abs(right) ? left : right;
        float magnitude = Mathf.Abs(stick);
        if (PadStickDeadzone >= magnitude) return 0f;

        return Mathf.Sign(stick) * Mathf.InverseLerp(PadStickDeadzone, 1f, Mathf.Min(magnitude, 1f));
    }

    /// <summary>
    /// 포인터(마우스 왼쪽 · 터치 · 펜)를 누르고 있는지. 누른 채로는 끌기가 시작될 수 있어 보간을 세운다.
    /// ScrollRect는 끌기 시작 위치 + 포인터 이동량으로 자리를 정하므로, 포인터가 멈춘 사이 보간이 본문을 옮기면 다시 움직이는 순간 되돌아가며 튄다.
    /// </summary>
    private static bool IsPointerHeld()
    {
        UnityEngine.InputSystem.Pointer pointer = UnityEngine.InputSystem.Pointer.current;
        return null != pointer && true == pointer.press.isPressed;
    }

    /// <summary>
    /// 매 프레임(unscaled): 끌기 · 관성 · 스크롤바 조작 중에는 그 위치를 받아들이기만 한다(포인터를 1:1로 따라간다).
    /// 포인터를 누르고 있으면 남은 보간을 지금 자리에서 끝낸다(끌기와 싸우지 않게).
    /// 그 밖에는 패드 입력으로 목표를 밀고, 현재 값이 목표를 지수 보간으로 따라가며, 본문에는 정수 픽셀로 반올림한 값을 넣는다.
    /// </summary>
    private void AdvanceScroll()
    {
        if (null == rowRoot) return;

        bool bExternal = AdoptExternalScroll();
        bool bInertia = null != bodyScroll && 1f <= bodyScroll.velocity.sqrMagnitude;
        if (true == bExternal || true == bInertia || (null != bodyBar && true == bodyBar.IsHeld)) return;

        if (true == IsPointerHeld())
        {
            scrollCurrent = rowRoot.anchoredPosition.y;
            scrollTarget = scrollCurrent;
            return;
        }

        float deltaTime = Time.unscaledDeltaTime;
        float max = GetMaxScroll();
        if (true == IsGamepadMode && 0f < max)
        {
            float axis = ReadPadScrollAxis();
            if (0f != axis) scrollTarget -= axis * PadScrollSpeed * deltaTime;
        }

        scrollTarget = Mathf.Clamp(scrollTarget, 0f, max);
        if (scrollCurrent != scrollTarget)
        {
            scrollCurrent = Mathf.Lerp(scrollCurrent, scrollTarget, 1f - Mathf.Exp(-ScrollSmoothing * deltaTime));
            if (ScrollSnapEpsilon > Mathf.Abs(scrollTarget - scrollCurrent)) scrollCurrent = scrollTarget;
        }

        // 관성이 멈춘 자리처럼 소수 위치에 있으면 정수로 맞춘다.
        float shown = Mathf.Round(scrollCurrent);
        if (shown != rowRoot.anchoredPosition.y) SetBodyScroll(shown);
    }

    // // 선택

    /// <summary>EventSystem 선택을 비운다(창을 열 때 - 여는 쪽 버튼이 패드 이동으로 움직이지 않게).</summary>
    private static void ClearSelection()
    {
        EventSystem eventSystem = EventSystem.current;
        if (null != eventSystem && null != eventSystem.currentSelectedGameObject) eventSystem.SetSelectedGameObject(null);
    }

    /// <summary>EventSystem 선택이 이 창 안의 것(뒤로 버튼 · 정렬 화살표를 눌러 생긴 선택)이면 푼다.</summary>
    private void ReleaseSelection()
    {
        EventSystem eventSystem = EventSystem.current;
        if (null == eventSystem || null == eventSystem.currentSelectedGameObject) return;
        if (false == eventSystem.currentSelectedGameObject.transform.IsChildOf(transform)) return;

        eventSystem.SetSelectedGameObject(null);
    }

    // // 유니티 라이프사이클

    public override void Update()
    {
        base.Update();

        if (false == IsVisible) return;

        AdvanceScroll();
        TickClearGlows();
        TickHeaderGauge(Time.unscaledDeltaTime);

        // 뒤로 버튼 · 정렬 화살표를 눌러 생긴 선택은 풀어 둔다(선택할 것이 없는 창이다).
        ReleaseSelection();
    }

    public override void OnDestroy()
    {
        UnbindInput();
        if (null != dimGroup) dimGroup.DOKill();
        if (null != panelRoot) panelRoot.DOKill();
        if (null != sortPrevArrow) sortPrevArrow.DOKill();
        if (null != sortNextArrow) sortNextArrow.DOKill();
        if (null != sortText)
        {
            sortText.rectTransform.DOKill();
            sortText.DOKill();
        }
        if (null != bodyScroll && null != bodyScrolledHandler) bodyScroll.onValueChanged.RemoveListener(bodyScrolledHandler);
        if (null != bodyBar) bodyBar.ScrollRequestedEvent -= bodyBarHandler;
        if (null != dimButton) dimButton.onClick.RemoveListener(RequestClose);
        if (null != sortPrevButton && null != sortPrevHandler) sortPrevButton.onClick.RemoveListener(sortPrevHandler);
        if (null != sortNextButton && null != sortNextHandler) sortNextButton.onClick.RemoveListener(sortNextHandler);
        ClosedEvent = null;
        base.OnDestroy();
    }
}
