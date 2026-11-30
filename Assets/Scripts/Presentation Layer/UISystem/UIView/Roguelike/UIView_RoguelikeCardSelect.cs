using System;
using System.Collections.Generic;
using PresentationLayer.UISystem;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 카드 선택 화면. 기획서 v2.4 4-1·4-2 "선택 단계 규칙", 10-2 "카드 선택 화면 조작"·"카드 선택 화면 연출", 10-3 "카드 UI 연출".
///
/// 골드·가격·건너뛰기·감정이 없다. 카드는 모두 무료이고, 한 장 고르거나 카드 칸마다 1회 리롤한다(기획서 v3.4 4-1).
///
/// [시스템 → 뷰] RoguelikeUICoordinator가 아래 public 메서드를 부른다.
/// [뷰 → 시스템] 플레이어 입력은 이벤트로만 올린다. 뷰는 선택 판정을 하지 않는다(시스템이 거절하면 PlayRejected로 돌려준다).
///
/// [리롤] 카드마다 바로 아래에 20x20 리롤 아이콘 버튼(UI_RoguelikeCardSlot). 누르면 SlotRerollRequestedEvent(칸 번호). 버튼 활성은 RoguelikeCardViewData.bCanReroll.
///
/// [흐름]
///   OpenSelection → (SlotRerollRequested → ReplaceOffer(그 칸만 다시 뒤집힘))* → BuyRequested(선택)
///   → 시스템이 결과를 판정 → PlayPurchase(선택 연출)
///   → 연출이 끝나면 뷰가 _onComplete를 부른다 → 시스템이 다음 단계(지형 전환/전투)로 넘어간다.
///   _onComplete를 부르지 않으면 시스템이 다음으로 넘어가지 못한다(대기 상한 뒤 강제 진행).
///
/// [구성] 어두운 딤 배경 위에 카드 줄(UI_RoguelikeCardSlot 최대 slots.Length칸) - 카드마다 바로 아래 리롤 아이콘 버튼 - 툴팁(설명 패널).
///   리롤 포커스 표시는 공용 커서 박스(버튼 둘레) + 버튼 배경 밝아짐이다. 리롤 버튼에 포커스가 오면 그 칸 카드는 올라가지 않고 나머지 카드가 어두워진다.
///   마우스 호버·패드 선택은 같은 포커스로 모아 같은 연출(위로 6px + 말랑한 출렁임 + 커서 박스)을 준다.
///
/// [툴팁 - 본편 인크리멘탈 툴팁과 통일] 이름·설명은 포커스가 있을 때만 툴팁으로 보인다(호버가 아니면 숨겨 카드 줄 주변을 넓게 비운다).
///   모양은 본편 특성 툴팁 바탕(NewAbilityToolTip, 흰 테두리 + 상태색 틴트: 고를 수 있음 = 초록, 리롤 사용 불가 = 붉은색) + 구분선,
///   글자 색은 본편 규칙(업그레이드 초록 · 불가 붉은색 · 최대 하늘색 - UI_RoguelikeCardDescPanel).
///   연출도 본편 툴팁 수치 그대로다(UI_RoguelikeTooltipMotion: 등장 12px 아래에서 흔들리며 0.45초 · 대기 1px 들썩임 · 퇴장 0.1초 · 리롤로 내용이 바뀌면 클릭 찌그러짐).
///   자리는 포커스한 카드(또는 그 칸 리롤 버튼) 바로 아래 - 리롤 버튼 줄 다음 고정 높이, 가로는 그 칸 가운데(화면 밖으로 나가지 않게 당김). 폭은 내용에 맞추되 TooltipMaxWidth까지.
///   마우스 모드는 열릴 때 아무것도 포커스하지 않고(툴팁 없음), 마우스가 카드 · 리롤 버튼 밖으로 나가면 포커스를 풀어 툴팁을 숨긴다.
///   패드 모드는 열리면 제일 왼쪽 카드가 포커스된 채로 시작한다(패드는 항상 무언가를 가리킨다). 마우스 모드에서 패드로 바뀌면 제일 왼쪽 카드를 포커스한다.
///
/// [시간] 이 화면이 떠 있는 동안에도 보유 카드 창(Time.timeScale = 0)이나 ESC 메뉴로 일시정지가 걸릴 수 있다.
///   모든 연출은 unscaled 시간으로 돌린다(슬롯·이 클래스 Update). 구매 연출 대기 상한은 게임 시간이라 그동안 함께 멈춘다.
///
/// [폴리싱 - 시안 v4] 카드 줄 위 제목 명판(카드를 고르세요), 왼쪽 위 WAVE 배지(SetWave - 시스템이 부르기 전에는 숨김),
///   툴팁 위끝은 카드 줄 아래 리롤 버튼 줄 다음(ControlsRowHeight로 고정). 화면 세로 배치는 툴팁이 가장 크게 자랐을 때도 화면 안에 들어오게 잡는다.
///   키 안내는 패드 모드에서만 왼쪽 아래에 보인다(키보드 · 마우스 모드는 마우스 GUI 조작 - 키보드 단축키를 두지 않는다).
///
/// [빛기둥 소환] 처음 열 때(OpenSelection)만 카드 뒤집힘 앞에 소환 단계가 붙는다(리롤은 아래의 칸 하나 소환). t = 0은 화면이 켜지는 순간이다.
///   0.00  딤이 기본 알파에서 진하게(남은 밝기의 약 37%를 더 가림) 깔리고 카드 칸은 비어 있다(툴팁도 숨김). 0.10  제목 글자 바운스.
///   기둥 k - 0.20 예고(바닥 빛 줄 + 피어오르는 알갱이) → 기둥 k 빛기둥 쾅(번쩍 · 화면 흔들림 · 입자 · 그 칸에 뒷면이 흰 실루엣으로 나타남). 일반 카드를 왼쪽부터 0.30초에 시작해 0.26초 간격,
///   희귀 카드는 마지막에 0.25초 더 뜸을 들이고 등급색 굵은 기둥(뒤집기 전에 미리 드러남). 마지막 기둥 + 0.38초에 딤이 기본으로 돌아오고 칸별 리롤 버튼이 0.15초에 나타난다
///   (툴팁은 이때부터 포커스한 카드가 앞면이 되면 등장 연출로 나타난다).
///   이어서 지금과 같은 뒤집힘(일반 0.13초 간격 → 희귀는 마지막 일반 + 0.3초에 두근). 칸별 리롤(ReplaceOffer)은 바뀌는 칸에만 예고 0.2초 → 기둥 → 0.12초 뒤 뒤집힘(딤 · 다른 칸 그대로).
///   기둥 · 입자는 UI_RoguelikeSummonPillarFx, 번쩍 · 흔들림(Content 정수 px 오프셋)은 이 클래스가 StrikeEvent를 받아 처리한다. 닫기 · 구매 · 보유 카드 창으로 가려짐 · 다시 열기에서는 StopSummon이 모두 원래대로 돌린다.
///
/// [퇴장 단계] 연출이 끝나면 Complete 전에 퇴장 0.18초가 돈다: 화면 전체(딤 포함)가 흐려지고(screenGroup) Content가 4px 떠오른다. 끝나면 Complete.
///
/// [레어 카드 케이스] 레어(에메랄드 · 프리즘 · 루비)를 고르면 기존 이동 · 잠깐 머묾 대신 아크릴 케이스에 끼우는 연출(UI_RoguelikeAcrylicCase, 약 1.26초)이 돈다.
///   카드가 케이스 위쪽에 걸친 자리로 이동 → 쏙 끼움 → 딸깍(반동 · 번쩍 · 입자 · 효과음) → 광택 → 정지 → 보관 연출 → Complete.
///
/// [보관 연출] 이동 · 머묾(일반) 또는 케이스 연출(레어)이 끝나면 Exit(퇴장) 대신 보관 연출(UI_RoguelikeCardStoreDrop)이 돈다.
///   일반 카드는 슬리브가 씌워진 뒤(0.18초), 레어 카드는 케이스째, 카드가 위로 살짝 떴다 아래로 뚝 떨어진다(0.3초, 화면 밖). 낙하가 시작되는 순간 딤만 0.18초 동안 걷힌다(카드는 흐려지지 않는다).
///   낙하가 끝나면 HUD 보관함 트레이(RoguelikeHUDLink.OwnedTray)가 도착 반응을 하고(트레이가 꺼져 있으면 생략) 화면이 닫힌다(Complete). 합계 일반 약 1.18초, 레어 약 1.86초.
///   트레이 숫자는 시스템이 PlayPurchase보다 먼저 새 값으로 보낸다 - PlayPurchase가 직전 값으로 되돌려 잡아 두었다가(HoldPreviousCount) 도착 순간 푼다.
///   storeDrop · dimImage가 연결되어 있지 않으면 기존 퇴장(Exit)으로 닫는다.
///
/// [아직 없는 것] 보관함 쇼케이스 칸 보관(레어 케이스를 쇼케이스 칸으로 옮기고 접는 것), 카드 착지 · 보관 도착 효과음(호출 지점만 UI_RoguelikeCardSlot.StartLanding · UI_RoguelikeOwnedCardTray.ReleaseCountWithEffect 주석).
/// </summary>
public class UIView_RoguelikeCardSelect : UIView_RoguelikeModalBase
{
    private enum EPhase
    {
        Idle,
        PurchaseFade,
        PurchaseMove,
        PurchaseHold,
        PurchaseRareCase,
        PurchaseStore,
        Exit,
    }

    private const float IntroIntervalSeconds = 0.13f;
    // 일반 카드 선택음(SFXCardSelectNormal, 데이터 기본 볼륨 1 · 최고점 +0.9dB)의 이 화면 전용 배율. 1이면 400ms 최대 음량이 약 -24로
    // 같은 자리에서 나는 레어 선택음(GetItem, 약 -35)보다 12dB 가까이 튀었다. 0.3이면 약 -34로 레어 선택음 · 클릭(-30) 사이에 온다(카드 도감 뒤집힘과 같은 값).
    private const float NormalSelectVolume = 0.3f;
    // 희귀 카드 등장 연출의 순서(⓪): 일반 카드를 먼저 뒤집고, 마지막 일반 카드 시작 + 0.3초에 희귀 카드를 시작한다. 희귀가 여럿이면 앞 희귀 시작 + 0.9초씩.
    private const float RareAfterNormalSeconds = 0.3f;
    private const float RareIntervalSeconds = 0.9f;
    private const float FadeSeconds = 0.3f;
    private const float ExclusiveFadeSeconds = 0.15f;
    private const float MoveSeconds = 0.3f;
    private const float HoldSeconds = 0.1f;
    private const float CloseSeconds = 0.2f;
    private const float ExitSeconds = 0.18f;
    private const float DimFadeSeconds = 0.18f;
    private const int ExitLiftPixels = 4;
    // 보유 카드 창이 열리는 동안 이 화면이 가라앉으며 사라지는(Out) / 창이 닫히면 떠오르며 돌아오는(In) 연출.
    private const float CoverOutSeconds = 0.15f;
    private const float CoverInSeconds = 0.18f;
    private const int CoverSinkPixels = 6;
    private const float ShakeStepSeconds = 0.03f;
    private const int CursorPadding = 4;
    // 18개 언어 중 가장 긴 제목 문구로 잰 명판 최소 폭.
    private const float SpecTitlePlateWidth = 200f;
    private const float TitleGap = 6f;
    // 툴팁 최대 폭(내용이 짧으면 더 좁다). 본편 툴팁처럼 카드 근처에 뜨는 크기.
    private const float TooltipMaxWidth = 300f;
    private const float DescGap = 10f;
    // 카드 줄 바닥에서 설명 패널 위끝까지 = RerollGap + ControlsRowHeight + DescGap(46px). 이 사이에 칸별 리롤 버튼(카드 아래 5 ~ 25px)이 있다.
    // (예전 공용 리롤 버튼 줄의 간격 · 높이와 같은 값이라 설명 패널 자리는 그 버튼이 있을 때와 같다.)
    private const float RerollGap = 8f;
    private const float ControlsRowHeight = 28f;
    private const float ScreenMargin = 6f;
    private const float HoverHeadroom = 6f;
    private static readonly int[] ShakePattern = { -2, 2, -2, 2, -1, 1, 0 };
    // 툴팁 바탕 상태색 - 본편 특성 툴팁(UI_TentAbilityComponent)의 "적용 가능" 초록과 "적용 불가" 붉은색.
    private static readonly Color TooltipAvailableColor = new Color32(84, 216, 106, 255);
    private static readonly Color TooltipUnavailableColor = new Color32(185, 74, 66, 255);
    // 빛기둥 소환(진입 연출) 수치 - 승인 시안 그대로.
    private const float SummonFirstStrikeSeconds = 0.3f;
    private const float SummonStrikeIntervalSeconds = 0.26f;
    private const float SummonRareExtraSeconds = 0.25f;
    private const float SummonEndAfterLastSeconds = 0.38f;
    private const float SummonTitleDelaySeconds = 0.1f;
    private const float SummonControlsFadeSeconds = 0.15f;
    // 시안 딤 62% → 76%: 남은 밝기(1 - 기본 알파) 중 이 비율만큼 더 가린다(기본 알파가 높아도 1.0에 붙지 않게).
    private const float SummonDimDeepen = (0.76f - 0.62f) / (1f - 0.62f);
    private const float SummonDimLerpRate = 8f;
    private const float SummonDimReturnLeadSeconds = 0.05f;
    private const float SummonDimEpsilon = 0.004f;
    private const float SummonTopMargin = 8f;
    private const float RerollSummonDelaySeconds = 0.2f;
    private const float RerollFlipDelaySeconds = 0.32f;
    private const float ImpactFlashDecayPerSecond = 2.6f;
    private const float ImpactShakeDecayPerSecond = 10f;
    private const float ImpactStepRate = 30f;
    private const float NormalFlashAlpha = 0.2f;
    private const float RareFlashAlpha = 0.5f;
    private const float NormalShakePixels = 2f;
    private const float RareShakePixels = 3.5f;

    /// <summary>제시된 _offerIndex번 카드를 고르겠다.</summary>
    public event Action<int> BuyRequestedEvent;
    /// <summary>제시된 _offerIndex번 칸의 카드를 다른 카드로 바꾸겠다(카드 칸마다 1회, 기획서 v3.4 4-1).</summary>
    public event Action<int> SlotRerollRequestedEvent;

    protected readonly List<RoguelikeCardViewData> offers = new List<RoguelikeCardViewData>(8);

    //외부 의존성 (프리팹에서 연결)
    [Header("카드")]
    [SerializeField] private UI_RoguelikeCardSlot[] slots = new UI_RoguelikeCardSlot[0];
    [SerializeField] private RectTransform contentRoot;
    [Tooltip("화면 전체(딤 포함)를 흐리게 하는 루트 CanvasGroup. 퇴장 연출에 쓴다.")]
    [SerializeField] private CanvasGroup screenGroup;
    [Tooltip("카드 줄 아래쪽 y(Content 기준). 슬롯 피벗이 왼쪽 아래라 이 값이 카드 바닥이다.")]
    [SerializeField] private float cardRowY = 6f;
    [SerializeField] private float slotGap = 22f;
    [SerializeField] private UI_RoguelikeCardDescPanel descPanel;
    [Tooltip("툴팁(설명 패널) 등장 · 퇴장 · 클릭 · 대기 연출(본편 툴팁 수치). 비어 있으면 툴팁이 연출 없이 바로 켜지고 꺼진다.")]
    [SerializeField] private UI_RoguelikeTooltipMotion descMotion;

    [Header("레어 카드 케이스")]
    [SerializeField] private UI_RoguelikeAcrylicCase acrylicCase;

    [Header("보관 연출")]
    [SerializeField] private UI_RoguelikeCardStoreDrop storeDrop;
    [Tooltip("화면 전체를 어둡게 덮는 딤 이미지. 보관 낙하가 시작되면 이것만 걷힌다(카드 · 화면 전체는 흐려지지 않는다).")]
    [SerializeField] private Image dimImage;

    [Header("빛기둥 소환 (진입 연출)")]
    [Tooltip("칸마다 빛기둥을 내리꽂는 화면 단위 이펙트(Content/PillarFxFront에 붙은 컴포넌트). 비어 있으면 소환 없이 예전 순차 뒤집힘으로 열린다.")]
    [SerializeField] private UI_RoguelikeSummonPillarFx pillarFx;
    [Tooltip("전체 화면 번쩍 이미지(흰색, 알파 0, 레이캐스트 끔). 기둥이 칠 때 기둥 색 · 알파로 바뀐다.")]
    [SerializeField] private Image flashImage;

    [Header("머리 줄 · 키 안내")]
    [SerializeField] private RectTransform titlePlate;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMPInlineStyleAnimator titleAnimator;
    [SerializeField] private TMPInlineStyleAnimator titleShadowAnimator;
    [SerializeField] private RectTransform waveBadge;
    [SerializeField] private TMP_Text waveText;
    [SerializeField] private RectTransform padGuideRow;
    [SerializeField] private TMP_Text hintMoveText;
    [SerializeField] private TMP_Text hintSelectText;
    [SerializeField] private UI_KeyboardImage[] padGuideImages = new UI_KeyboardImage[0];

    //상태 변수
    private EPhase phase;
    private float phaseTime;
    private int slotCount;
    private UI_RoguelikeSelectRelay focusedRelay;
    private UI_RoguelikeCardSlot chosenSlot;
    private Action pendingComplete;
    private bool bLocked;
    private bool bRarePurchase;
    // 희귀 카드의 두근 ~ 유지 시작 사이(그 카드를 뺀 나머지를 어둡게). 없으면 null.
    private UI_RoguelikeCardSlot rareSpotlightSlot;
    private float[] introDelays = new float[0];
    private LocalizationManager localizationManager;
    private Action languageChangedHandler;
    private Action rareCaseDoneHandler;
    private Action storeDropStartHandler;
    private Action storeDropDoneHandler;
    private bool bDimFading;
    private float dimFadeTime;
    private float dimBaseAlpha = 1f;
    private float contentDefaultY;
    private float exitDuration;
    private float exitBaseY;
    // 보유 카드 창에 덮이는 상태. coverAmount 0 = 보임, 1 = 완전히 사라짐. coverBaseY = 덮이기 직전 Content 위치.
    private bool bCovered;
    private float coverAmount;
    private float coverBaseY;
    // 입력 차단 사유. 덮임(보유 카드 · ESC 도전과제 창)과 ESC 메뉴가 따로 걸고 풀며, 하나라도 켜져 있으면 막는다(ApplyInputBlocked).
    private bool bCoverInputBlocked;
    private bool bOverlayInputBlocked;
    private bool bWaveSet;
    private Action<EInputDeviceType> deviceChangedHandler;
    // 툴팁이 지금 보여 주는 대상(카드 · 리롤 relay). 대상이 바뀌면 등장 연출을 다시, 같은 대상의 내용만 바뀌면 클릭 찌그러짐.
    private UI_RoguelikeSelectRelay tooltipRelay;
    // 소환 중(리롤 버튼이 나타나기 전)에는 툴팁을 띄우지 않는다.
    private bool bTooltipSuppressed;
    // 막힘이 풀릴 때 마우스가 포커스한 대상 위에 있는지 보는 레이캐스트(재사용 - 호출당 할당 없음).
    private PointerEventData pointerProbe;
    private EventSystem pointerProbeSystem;
    private readonly List<RaycastResult> pointerProbeResults = new List<RaycastResult>(8);
    private readonly System.Text.StringBuilder waveBuilder = new System.Text.StringBuilder(16);

    private const string PickKey = "Roguelike_CardSelect_Pick";
    private const string SlotRerollNameKey = "Roguelike_CardSelect_RerollCard";
    private const string SlotRerollDescKey = "Roguelike_CardSelect_RerollCardDesc";
    // 제목 연출 태그: 파도 + 민트(#7EEDBE) · 금(#EDD87E) 2색 순환.
    private const string TitleTagOpen = "<wave><color=#7EEDBE,#EDD87E>";
    private const string TitleTagClose = "</color></wave>";
    private string titlePlainText = string.Empty;
    private const string HintMoveKey = "Roguelike_Hint_Move";
    private const string HintSelectKey = "Roguelike_Hint_Select";
    private CursorMotionSettings cursorMotion;

    private RectTransform shakeRect;
    private Vector2 shakeBasePosition;
    private float shakeTime;

    // 빛기둥 소환. summonDelays = 칸별 기둥이 치는 시각(OpenSelection 기준 초), summonEndTime = 마지막 기둥 + 0.38초(딤 복귀 · 설명 패널 표시 시각).
    private bool bSummonActive;
    private float summonTime;
    private float summonEndTime;
    private float summonControlsTime = -1f;
    private float summonDimAlpha;
    private bool bSummonTitleShown;
    private float[] summonDelays = new float[0];
    // 기둥이 칠 때의 번쩍(알파) · 흔들림(픽셀). 소환이 끝나도 감쇠가 끝날 때까지 이어지므로 소환 진행과 따로 돈다.
    private float flashAlpha;
    private float shakeAmount;
    private float impactClock;
    private int impactStep;
    private int impactAppliedX;
    private int impactAppliedY;

    /// <summary>보유 카드 창 · ESC 도전과제 창으로 덮을 수 있는 상태인가(고를 수 있는 상태: 화면이 떠 있고 Idle · 잠금 아님 · 구매/퇴장 연출 아님). 코디네이터의 인벤토리 키 통과 판정에 쓴다.</summary>
    public bool CanBeCoveredByOwnedCards => true == IsVisible && EPhase.Idle == phase && false == bLocked;

    // 덮이는 중이거나 덮여 있는가(복귀 연출 중 포함).
    private bool IsCoverActive => true == bCovered || 0f < coverAmount;

    /// <summary>
    /// [시스템 연결 지점] 왼쪽 위 WAVE 배지. 언리밋이면 Unlimit-N. 한 번도 부르지 않으면 배지를 숨긴다(기획서 v3.2 C-2).
    /// </summary>
    public void SetWave(int _waveNumber, bool _bUnlimit, int _unlimitIndex)
    {
        bWaveSet = true;
        waveBuilder.Clear();
        if (true == _bUnlimit) waveBuilder.Append("Unlimit-").Append(_unlimitIndex);
        else waveBuilder.Append("WAVE ").Append(_waveNumber);
        if (null != waveText) waveText.text = waveBuilder.ToString();
        if (null != waveBadge) waveBadge.gameObject.SetActive(true);
    }

    /// <summary>
    /// 선택 화면을 연다. 화면이 켜지고 카드 등장 연출을 시작한다.
    /// </summary>
    public virtual void OpenSelection(IReadOnlyList<RoguelikeCardViewData> _offers)
    {
        CopyOffers(_offers);

        Show();
        OnOffersPresented();
    }

    /// <summary>
    /// 리롤: _index번 칸의 카드만 _offer로 바꾸고 그 칸만 다시 뒤집는다. 다른 칸 · 제목 연출 · 포커스는 그대로다.
    /// 포커스가 그 칸의 버튼이면 설명 패널만 갱신된다(다 썼으면 사용 불가 문구). 포커스가 그 카드면 뒤집히는 동안 커서를 숨기고 착지 때 다시 띄운다.
    /// 칸이 없으면 경고 후 무시한다. 구매 연출 중(잠금)에도 무시한다.
    /// </summary>
    public virtual void ReplaceOffer(int _index, RoguelikeCardViewData _offer)
    {
        UI_RoguelikeCardSlot slot = FindSlotByOffer(_index);
        if (0 > _index || offers.Count <= _index || null == slot)
        {
            Debug.LogWarning("[UIView_RoguelikeCardSelect] ReplaceOffer(" + _index + ")를 무시합니다. 해당 칸이 없습니다.");
            return;
        }

        if (true == bLocked) return;

        offers[_index] = _offer;
        slot.Bind(_index, _offer);
        bool bRare = CardRarity.IsRare(_offer.displayGrade);
        if (null != pillarFx)
        {
            // 그 칸만 빛기둥: 예고 0.2초 → 기둥 → 흰 실루엣 뒷면 → 0.12초 뒤 기존 뒤집힘. 딤 · 다른 칸은 그대로(번쩍 · 흔들림은 기둥이 알린다).
            slot.PlaySummonIntro(RerollSummonDelaySeconds, RerollFlipDelaySeconds, bRare);
            pillarFx.Play(_index, GetPillarBottomCenter(slot), GetScreenTopLocal(), RerollSummonDelaySeconds, bRare, slot.Card.GradeIndex);
        }
        else
        {
            slot.PlayIntro(0f, bRare);
        }

        slot.SetRerollAvailable(_offer.bCanReroll);

        // Bind가 카드 호버 · 어둡게를 초기화하므로 현재 포커스에 맞게 다시 건다.
        if (null != focusedRelay && slot.Relay == focusedRelay)
        {
            slot.SetFocused(true);
            HideCursor();
        }

        ApplyDimming(GetFocusedSlot());
        // 새 카드로 설명 최대 높이가 달라질 수 있어 배치를 다시 잡는다(내비게이션은 바뀌지 않는다).
        LayoutControls();
        // 그 칸 리롤 버튼의 툴팁이 떠 있으면 내용이 바뀐 것을 클릭 찌그러짐으로 알린다(카드 툴팁은 뒤집히는 동안 숨는다).
        RefreshDescription(true);
    }

    /// <summary>
    /// 구매가 확정됐다. 고르지 않은 카드는 흐려지며 사라지고(배타 카드는 더 빠르게) → 고른 카드가 화면 중앙으로 → 잠깐 머문 뒤
    /// 보관 연출(UI_RoguelikeCardStoreDrop: 일반은 슬리브 0.18초 + 아래로 뚝 0.3초, 레어는 케이스째 0.3초, 낙하 시작과 함께 딤만 걷힘, 일반 약 1.18초 / 레어 약 1.86초)
    /// → HUD 트레이 도착 반응 → 화면을 닫고 _onComplete를 부른다.
    /// 레어 카드(_purchase.displayGrade)는 이동 · 잠깐 머묾 대신 아크릴 케이스에 끼우는 연출(UI_RoguelikeAcrylicCase)이 돈다.
    /// 트레이가 켜져 있으면 숫자를 직전 값으로 되돌려 잡아 둔다(시스템이 보유 카드 갱신을 이 호출보다 먼저 보낸다).
    /// </summary>
    public virtual void PlayPurchase(in RoguelikeCardPurchaseViewData _purchase, IReadOnlyList<int> _discardedIndices, Action _onComplete)
    {
        if (false == IsVisible)
        {
            _onComplete?.Invoke();
            return;
        }

        StopSummon();
        pendingComplete = _onComplete;
        bLocked = true;
        chosenSlot = FindSlotByOffer(_purchase.offerIndex);
        bRarePurchase = null != acrylicCase && null != chosenSlot && true == CardRarity.IsRare(_purchase.displayGrade);

        ApplyDimming(null);
        chosenSlot?.PlayFlash();

        for (int i = 0; i < slotCount; i++)
        {
            UI_RoguelikeCardSlot slot = slots[i];
            if (slot == chosenSlot) continue;

            slot.PlayFade(ContainsIndex(_discardedIndices, slot.OfferIndex) ? ExclusiveFadeSeconds : FadeSeconds);
        }

        SetControlsVisible(false);
        HideCursor();
        phase = EPhase.PurchaseFade;
        phaseTime = 0f;
        // 일반 카드는 전용 선택음(기획서 v3.1 10-2), 레어 카드(MAX · 프리즘 · 계약)는 기존 공통 소리 그대로.
        if (true == CardRarity.IsRare(_purchase.displayGrade)) Sound.PlayUI(SoundID.GetItem);
        else Sound.PlayUI(SoundID.SFXCardSelectNormal, NormalSelectVolume);

        UI_RoguelikeOwnedCardTray tray = GetActiveTray();
        if (null != tray) tray.HoldPreviousCount();
    }

    /// <summary>런 강제 종료 등으로 구매 없이 닫는다. 화면 전체가 흐려지며 닫힌 뒤 _onComplete를 부른다.</summary>
    public virtual void CloseSelection(Action _onComplete)
    {
        if (false == IsVisible)
        {
            _onComplete?.Invoke();
            return;
        }

        StopSummon();
        pendingComplete = _onComplete;
        bLocked = true;
        chosenSlot = null;
        bRarePurchase = false;

        SetControlsVisible(false);
        HideCursor();
        StartExit(CloseSeconds);
    }

    /// <summary>선택·리롤이 거절됐다. 해당 카드(선택)나 그 칸의 리롤 버튼(리롤)이 정수 픽셀로 흔들린다.</summary>
    public virtual void PlayRejected(ECardShopResult _reason, int _offerIndex)
    {
        Sound.PlayUI(SoundID.AbilityUpgradeFailed);
        UI_RoguelikeCardSlot slot = FindSlotByOffer(_offerIndex);
        if (null == slot) return;

        if (ECardShopResult.RerollNotAllowed == _reason && null != slot.RerollButton)
        {
            StartButtonShake(slot.RerollButton);
            return;
        }

        slot.PlayReject();
    }

    /// <summary>
    /// 보유 카드 창 · ESC 도전과제 창이 열리고 닫히는 동안 이 화면을 가라앉혀 숨기거나(true) 떠올려 되돌린다(false). 코디네이터가 두 창의 열기/닫힘에 맞춰 부른다.
    /// 덮여 있는 동안에는 입력을 받지 않는다. 복귀가 끝나면 이전 포커스 카드에 커서를 다시 띄우고, 패드 모드이며 이 화면 위에 뜬 UI(ESC 메뉴 등)가 선택을 쥐고 있지 않으면 그 카드를 다시 선택한다(마우스 모드는 선택하지 않는다).
    /// 고를 수 있는 상태(Idle)가 아니면 덮지 않는다(퇴장 · 구매 연출의 화면 투명도와 겹치지 않게).
    /// </summary>
    public void SetCoveredByOwnedCards(bool _bCovered)
    {
        if (_bCovered == bCovered) return;

        if (true == _bCovered)
        {
            if (false == CanBeCoveredByOwnedCards) return;

            // 소환 연출 중이면 중단하고 원래대로 돌린다(Content 흔들림이 coverBaseY에 섞이지 않게 먼저).
            StopSummon();
            if (0f >= coverAmount) coverBaseY = contentRoot.anchoredPosition.y;
            bCovered = true;
            HideCursor();
            SetCoverInputBlocked(true);
            return;
        }

        bCovered = false;
    }

    /// <summary>덮임 입력 차단. 덮여 있는 동안 화면 안의 카드 · 리롤이 마우스 · 제출을 받지 않게 한다.</summary>
    private void SetCoverInputBlocked(bool _bBlocked)
    {
        bCoverInputBlocked = _bBlocked;
        ApplyInputBlocked();
    }

    /// <summary>
    /// ESC 메뉴(옵션 · 도전과제 · 경고 창 포함)가 이 화면 위에 떠 있는 동안 카드 · 리롤이 호버 · 선택 · 클릭 · 패드 이동을 받지 않게 한다(true).
    /// 코디네이터가 ESC 메뉴가 열릴 때 true, 완전히 닫힐 때 false로 부른다. 화면이 닫혀 있어도 상태는 기억해 다음에 열릴 때 그대로 적용된다.
    /// 막혀 있지 않으면 ESC 메뉴 틈으로 카드를 골라 구매가 진행되고, 카드 선택 화면이 닫히며 Gameplay로 돌려놓은 입력 모드를
    /// ESC 메뉴가 닫힐 때 열기 직전 값(UI)으로 되돌려 조작이 먹통이 됐다.
    /// 포커스 중이던 카드의 모양(올라감 · 커서 박스)은 그대로 두고, 이 화면 안에 잡혀 있던 EventSystem 선택만 비운다(키보드 · 패드 제출 · 이동이 카드로 가지 않게).
    /// </summary>
    public void SetOverlayInputBlocked(bool _bBlocked)
    {
        if (_bBlocked == bOverlayInputBlocked) return;

        bOverlayInputBlocked = _bBlocked;
        ApplyInputBlocked();

        if (false == _bBlocked)
        {
            // 메뉴가 떠 있는 사이 마우스가 포커스한 카드 밖으로 나갔으면 포커스를 푼다(툴팁 · 들린 카드가 호버 없이 남지 않게).
            ReleaseFocusIfPointerLeft();
            return;
        }

        EventSystem eventSystem = EventSystem.current;
        if (null != eventSystem && null != eventSystem.currentSelectedGameObject && eventSystem.currentSelectedGameObject.transform.IsChildOf(transform))
        {
            eventSystem.SetSelectedGameObject(null);
        }
    }

    /// <summary>덮임 · ESC 메뉴 중 하나라도 막고 있으면 화면 전체의 레이캐스트 · 상호작용을 끈다.</summary>
    private void ApplyInputBlocked()
    {
        if (null == screenGroup) return;

        bool bBlocked = true == bCoverInputBlocked || true == bOverlayInputBlocked;
        screenGroup.blocksRaycasts = false == bBlocked;
        screenGroup.interactable = false == bBlocked;
    }

    /// <summary>덮임 연출 진행(unscaled). Out은 EaseIn(t²)로 가라앉고, In은 같은 곡선을 거꾸로 되짚어 EaseOut으로 떠오른다. Content는 정수 픽셀로만 움직인다.</summary>
    private void UpdateCover()
    {
        if (false == IsCoverActive) return;

        float target = true == bCovered ? 1f : 0f;
        float duration = true == bCovered ? CoverOutSeconds : CoverInSeconds;
        coverAmount = Mathf.MoveTowards(coverAmount, target, Time.unscaledDeltaTime / duration);

        float eased = coverAmount * coverAmount;
        if (null != screenGroup) screenGroup.alpha = 1f - eased;
        contentRoot.anchoredPosition = new Vector2(contentRoot.anchoredPosition.x, coverBaseY - Mathf.Round(CoverSinkPixels * eased));

        if (true == bCovered || 0f < coverAmount) return;

        // 복귀 완료: 입력을 되살리고 이전 포커스 카드에 커서를 다시 띄운다.
        // 투명도 · Content 위치는 위에서 이미 원래 값(eased = 0)이 됐다. 이 시점은 bCovered = false, coverAmount = 0이라
        // ResetCoverState의 가드(IsCoverActive)에 걸리므로 입력 차단만 직접 푼다.
        SetCoverInputBlocked(false);
        // 덮여 있는 사이 마우스가 포커스한 카드 밖으로 나갔으면 포커스를 푼다(덮인 동안에는 "마우스가 나감"을 받지 않는다).
        ReleaseFocusIfPointerLeft();
        if (null == focusedRelay) return;

        // 소환 도중에 덮였다 돌아왔으면 툴팁이 아직 뜨지 않았을 수 있다(StopSummon이 툴팁 대기를 풀었다).
        if (null == tooltipRelay) RefreshDescription();
        ShowCursor(focusedRelay);
        if (false == bOverlayInputBlocked && null != viewCtx && null != viewCtx.inputManager && true == viewCtx.inputManager.IsGamepadMode && true == CanRestoreSelection(EventSystem.current)) SelectInEventSystem(focusedRelay);
    }

    /// <summary>덮임 상태를 처음으로 돌린다(투명도 · Content 위치 · 입력). 덮인 채 강제로 닫혀도 다음 열기에 남지 않게 열기/닫기/복귀 완료에서 부른다.</summary>
    private void ResetCoverState()
    {
        if (false == IsCoverActive) return;

        bCovered = false;
        coverAmount = 0f;
        if (null != screenGroup) screenGroup.alpha = 1f;
        contentRoot.anchoredPosition = new Vector2(contentRoot.anchoredPosition.x, coverBaseY);
        SetCoverInputBlocked(false);
    }

    /// <summary>카드가 처음 제시됐을 때 카드를 놓고 순차로 뒤집는다(리롤은 ReplaceOffer가 그 칸만 다시 뒤집는다).</summary>
    protected virtual void OnOffersPresented()
    {
        int count = Mathf.Min(offers.Count, slots.Length);
        if (offers.Count > slots.Length)
        {
            Debug.LogWarning("[UIView_RoguelikeCardSelect] 제시 카드(" + offers.Count + "장)가 슬롯(" + slots.Length + "칸)보다 많아 앞의 " + slots.Length + "장만 그립니다.");
        }

        slotCount = count;
        chosenSlot = null;
        bRarePurchase = false;
        bLocked = false;
        phase = EPhase.Idle;
        StopSummon();
        if (null != acrylicCase) acrylicCase.ResetCase();
        SetControlsVisible(true);
        // 빛기둥 소환이 붙는다. 소환이면 제목 바운스는 0.1초 뒤(UpdateSummon)로 미룬다.
        bool bSummon = null != pillarFx;
        // 뷰가 열릴 때 제목 글자가 차례로 튀어나온다. 이후 wave는 계속된다.
        if (false == bSummon) PlayTitleBounce();

        PlaceSlots(count, bSummon);
        LayoutControls();
        RebuildNavigation();

        // 패드 모드는 제일 왼쪽 카드를 포커스한 채로 시작한다. 마우스 모드는 아무것도 포커스하지 않는다(툴팁 없이 넓게 - 호버하면 뜬다).
        UI_RoguelikeSelectRelay first = count > 0 && true == IsGamepadMode ? slots[0].Relay : null;
        SetFocus(first, true);
        // ESC 메뉴가 떠 있으면 그 메뉴의 선택을 빼앗지 않는다(메뉴가 닫히면 Update가 패드 모드에서 되돌린다).
        if (false == bOverlayInputBlocked) SelectInEventSystem(first);

        // 배치(Content 위치)가 끝난 뒤에 시작한다 - 기둥이 화면 위 끝까지 닿는 높이를 Content 위치에서 잰다.
        if (true == bSummon) BeginSummon(count);
    }

    // // 입력 전달

    protected void RequestBuy(int _offerIndex) => BuyRequestedEvent?.Invoke(_offerIndex);

    private void CopyOffers(IReadOnlyList<RoguelikeCardViewData> _offers)
    {
        offers.Clear();
        if (null == _offers) return;

        for (int i = 0; i < _offers.Count; i++) offers.Add(_offers[i]);
    }

    // // 배치

    private void PlaceSlots(int _count, bool _bSummon)
    {
        float slotWidth = 0 < slots.Length && null != slots[0] ? ((RectTransform)slots[0].transform).rect.width : 0f;
        float totalWidth = 0 < _count ? _count * slotWidth + (_count - 1) * slotGap : 0f;
        float left = Mathf.Floor(-totalWidth * 0.5f);
        if (true == _bSummon) ComputeSummonSchedule(_count);
        else ComputeIntroDelays(_count);

        for (int i = 0; i < slots.Length; i++)
        {
            UI_RoguelikeCardSlot slot = slots[i];
            if (i >= _count)
            {
                slot.Unbind();
                continue;
            }

            slot.Bind(i, offers[i]);
            slot.SetPosition(new Vector2(left + Mathf.Round(i * (slotWidth + slotGap)), cardRowY));
            bool bRare = CardRarity.IsRare(offers[i].displayGrade);
            if (true == _bSummon) slot.PlaySummonIntro(summonDelays[i], introDelays[i], bRare);
            else slot.PlayIntro(introDelays[i], bRare);
            slot.SetRerollVisible(true);
            slot.SetRerollAvailable(offers[i].bCanReroll);
        }
    }

    /// <summary>
    /// 카드별 뒤집기 시작 지연(초). 희귀 카드가 없으면 예전과 같은 i * 0.13초다.
    /// 희귀 카드가 있으면 일반 카드를 제시 순서대로 0, 0.13, 0.26... 초에 먼저 시작하고(희귀 칸은 건너뜀), 희귀 카드는 마지막 일반 카드 시작 + 0.3초에 시작한다(일반 카드가 없으면 0).
    /// 희귀가 여러 장이면 두 번째부터 앞 희귀 시작 + 0.9초.
    /// </summary>
    private void ComputeIntroDelays(int _count)
    {
        if (introDelays.Length < _count) introDelays = new float[_count];

        bool bAnyRare = false;
        for (int i = 0; i < _count; i++)
        {
            if (true == CardRarity.IsRare(offers[i].displayGrade))
            {
                bAnyRare = true;
                break;
            }
        }

        if (false == bAnyRare)
        {
            for (int i = 0; i < _count; i++) introDelays[i] = i * IntroIntervalSeconds;
            return;
        }

        int normalCount = 0;
        float lastNormal = 0f;
        for (int i = 0; i < _count; i++)
        {
            if (true == CardRarity.IsRare(offers[i].displayGrade)) continue;

            introDelays[i] = normalCount * IntroIntervalSeconds;
            lastNormal = introDelays[i];
            normalCount++;
        }

        float rareStart = 0 < normalCount ? lastNormal + RareAfterNormalSeconds : 0f;
        for (int i = 0; i < _count; i++)
        {
            if (false == CardRarity.IsRare(offers[i].displayGrade)) continue;

            introDelays[i] = rareStart;
            rareStart += RareIntervalSeconds;
        }
    }

    /// <summary>
    /// 빛기둥 소환 일정. 기둥은 일반 카드를 왼쪽부터 0.30초에 시작해 0.26초 간격, 희귀 카드는 맨 뒤에서 기둥마다 0.25초 더 뜸을 들인다(summonDelays).
    /// 뒤집힘 시작 지연(introDelays)은 기존 규칙(일반 0.13초 간격, 희귀는 마지막 일반 + 0.3초)에 마지막 기둥 + 0.38초를 더한 값이다.
    /// </summary>
    private void ComputeSummonSchedule(int _count)
    {
        ComputeIntroDelays(_count);
        if (summonDelays.Length < _count) summonDelays = new float[_count];

        float strike = SummonFirstStrikeSeconds;
        float last = strike;
        for (int pass = 0; pass < 2; pass++)
        {
            bool bRarePass = 1 == pass;
            for (int i = 0; i < _count; i++)
            {
                if (bRarePass != CardRarity.IsRare(offers[i].displayGrade)) continue;

                if (true == bRarePass) strike += SummonRareExtraSeconds;
                summonDelays[i] = strike;
                last = strike;
                strike += SummonStrikeIntervalSeconds;
            }
        }

        summonEndTime = last + SummonEndAfterLastSeconds;
        for (int i = 0; i < _count; i++) introDelays[i] += summonEndTime;
    }

    private string Localize(int _key)
    {
        return null != localizationManager ? localizationManager.GetText(_key) : string.Empty;
    }

    private string Localize(string _key)
    {
        return null != localizationManager ? localizationManager.GetText(_key) : string.Empty;
    }

    /// <summary>칸별 리롤 버튼의 이름·설명. 이미 썼으면 설명 자리에 이유(사용 불가)를 보여 준다.</summary>
    private void GetSlotRerollInfo(bool _bAvailable, out string _name, out string _description)
    {
        _name = Localize(SlotRerollNameKey);
        // 사용 불가 문구는 본편 규칙의 "불가" 색(쨍하지 않은 붉은색).
        _description = true == _bAvailable ? Localize(SlotRerollDescKey) : "<color=" + UI_RoguelikeCardDescPanel.FailColorHex + ">" + Localize(LocKeys.RoguelikeUI.roguelikeCardSelectUnavailable) + "</color>";
    }

    /// <summary>
    /// 제목 명판 · 설명 패널 배치. (칸별 리롤 버튼은 카드 슬롯에 붙어 있어 여기서 놓지 않는다.)
    ///   제목: 카드 줄(호버로 떠오른 높이 포함) 바로 위 가운데. 폭은 18개 언어 최소 폭과 현재 문구 폭 중 큰 값.
    ///   설명 패널: 리롤 버튼 줄 아래 고정 자리(아래로 자라므로 위끝은 설명 길이와 상관없이 고정). 그 뒤 화면 안에 들어오도록 Content 위치를 조정한다.
    /// </summary>
    private void LayoutControls()
    {
        if (null != titlePlate && null != titleText)
        {
            float cardHeight = 0 < slots.Length ? ((RectTransform)slots[0].transform).rect.height : 0f;
            float plateWidth = Mathf.Max(SpecTitlePlateWidth, Mathf.Ceil(titleText.GetPreferredValues(titlePlainText, 10000f, 10000f).x) + 32f);
            titlePlate.sizeDelta = new Vector2(Mathf.Ceil(plateWidth * 0.5f) * 2f, titlePlate.sizeDelta.y);
            titlePlate.anchoredPosition = new Vector2(0f, Mathf.Round(cardRowY + cardHeight + UI_RoguelikeCard.HoverLiftPixels + TitleGap));
        }

        float y = TooltipTopY;
        // 툴팁 등장 연출은 ShowDropPixels 아래에서 올라오므로 그만큼 아래 여유를 더 잡는다(화면이 낮아 못 잡으면 연출이 여유만큼만 내려간다 - PlaceTooltip).
        float showDrop = null != descMotion ? UI_RoguelikeTooltipMotion.ShowDropPixels : 0f;
        FitContentVertically(y - PrepareDescriptionPanel() - showDrop);
        PlaceTooltip();
    }

    /// <summary>툴팁 위끝(Content 기준). 카드 줄 바닥 - 리롤 버튼 줄 - 간격.</summary>
    private float TooltipTopY => cardRowY - RerollGap - ControlsRowHeight - DescGap;

    /// <summary>
    /// 툴팁을 지금 포커스한 칸 아래에 놓는다. 가로는 그 칸 가운데, 화면 밖으로 나가면 안으로 당긴다(정수 픽셀). 포커스한 칸이 없으면 자리를 그대로 둔다.
    /// 연출(UI_RoguelikeTooltipMotion)이 있으면 그 기준 자리로 넘긴다(등장 · 대기 오프셋은 연출이 더한다).
    /// </summary>
    private void PlaceTooltip()
    {
        UI_RoguelikeCardSlot slot = GetFocusedSlot();
        if (null == slot) return;

        RectTransform panel = (RectTransform)descPanel.transform;
        RectTransform screen = (RectTransform)contentRoot.parent;
        float halfWidth = panel.sizeDelta.x * 0.5f;
        float offsetX = contentRoot.anchoredPosition.x;
        float maxX = screen.rect.width * 0.5f - ScreenMargin - halfWidth - offsetX;
        float minX = -screen.rect.width * 0.5f + ScreenMargin + halfWidth - offsetX;
        float x = Mathf.Clamp(GetPillarBottomCenter(slot).x, minX, Mathf.Max(minX, maxX));
        // 패널 피벗이 가운데라 폭이 홀수면 반 픽셀에 걸린다 - 왼쪽 끝이 정수 픽셀이 되게 맞춘다.
        x = Mathf.Round(x - halfWidth) + halfWidth;

        Vector2 position = new Vector2(x, TooltipTopY);
        if (null == descMotion)
        {
            panel.anchoredPosition = position;
            return;
        }

        // 연출이 아래로 내려가도(등장 시작 · 퇴장 · 대기) 툴팁 아래끝이 화면 아래끝을 넘지 않게 여유를 넘긴다(Content는 화면 가운데 기준).
        float bottom = contentRoot.anchoredPosition.y - impactAppliedY + TooltipTopY - descPanel.TargetHeight;
        descMotion.SetMaxDrop(bottom + screen.rect.height * 0.5f);
        descMotion.SetBasePosition(position);
    }

    /// <summary>
    /// 툴팁이 보여 줄 수 있는 모든 내용(제시된 카드, 리롤 설명)을 한 번씩 재서 가장 큰 높이를 돌려준다(화면 세로 배치용 - 호버를 옮겨도 화면이 움직이지 않는다).
    /// 끝나면 패널을 비운다(호출한 쪽이 현재 포커스의 설명을 다시 채운다).
    /// </summary>
    private float PrepareDescriptionPanel()
    {
        RectTransform screen = (RectTransform)contentRoot.parent;
        // 툴팁: 폭은 내용에 맞추되 TooltipMaxWidth(화면이 좁으면 화면 폭)까지. 높이는 대상마다 바뀌지만 화면 세로 배치는 가장 큰 높이 기준으로 잡는다.
        descPanel.SetWidthLimit(Mathf.Min(TooltipMaxWidth, screen.rect.width - ScreenMargin * 2f));
        descPanel.SetFixedWidth(0f);

        descPanel.Clear();
        float height = descPanel.TargetHeight;
        for (int i = 0; i < slotCount; i++) height = Mathf.Max(height, descPanel.MeasureCardHeight(slots[i].Data));
        GetSlotRerollInfo(true, out string slotName, out string slotAvailableDescription);
        height = Mathf.Max(height, descPanel.MeasureInfoHeight(slotName, slotAvailableDescription));
        GetSlotRerollInfo(false, out slotName, out string slotUnavailableDescription);
        height = Mathf.Max(height, descPanel.MeasureInfoHeight(slotName, slotUnavailableDescription));

        descPanel.Clear();
        return height;
    }

    /// <summary>
    /// 카드 줄부터 설명 패널 맨 아래(패널이 가장 크게 자랐을 때)까지가 화면 안에 들어오도록 Content를 위아래로 옮긴다.
    /// 화면 비율에 따라 UI 높이가 달라지고(폭 기준 스케일), 언어마다 패널 높이가 달라지기 때문이다.
    /// 패널은 호버한 카드마다 높이가 바뀌므로 현재 높이가 아니라 최대 높이를 기준으로 해서 호버 중에 화면이 움직이지 않게 한다.
    /// </summary>
    private void FitContentVertically(float _bottomLocal)
    {
        RectTransform screen = (RectTransform)contentRoot.parent;
        float halfHeight = screen.rect.height * 0.5f;
        if (0f >= halfHeight) return;

        float cardHeight = 0 < slots.Length ? ((RectTransform)slots[0].transform).rect.height : 0f;
        float titleHeight = null != titlePlate ? titlePlate.sizeDelta.y + TitleGap : 0f;
        float topLocal = cardRowY + cardHeight + UI_RoguelikeCard.HoverLiftPixels + HoverHeadroom + titleHeight;

        float minY = -halfHeight + ScreenMargin - _bottomLocal;
        float maxY = halfHeight - ScreenMargin - topLocal;

        float y = contentDefaultY;
        if (y < minY) y = minY;
        if (y > maxY) y = maxY;

        // 기둥 흔들림 오프셋이 걸려 있으면 그 위에 얹는다(흔들림이 이 배치에 지워지거나 누적되지 않게).
        contentRoot.anchoredPosition = new Vector2(contentRoot.anchoredPosition.x, Mathf.Round(y) + impactAppliedY);
    }

    private void SetControlsVisible(bool _bVisible)
    {
        for (int i = 0; i < slotCount; i++) slots[i].SetRerollVisible(_bVisible);

        descPanel.gameObject.SetActive(_bVisible);
        if (false == _bVisible) HideTooltip(false);
        if (null != titlePlate) titlePlate.gameObject.SetActive(_bVisible);
        if (null != waveBadge) waveBadge.gameObject.SetActive(_bVisible && bWaveSet);
        RefreshPadGuide(_bVisible);
    }

    /// <summary>
    /// 패드·키보드 이동. Automatic은 픽셀 아트 배치에서 엉뚱한 곳으로 가므로 Explicit으로 직접 잇는다.
    /// 카드 i는 좌우 옆 카드, 아래는 카드 i의 리롤 버튼. 리롤 버튼 i는 위가 카드 i, 좌우는 옆 칸 리롤 버튼, 아래는 없음.
    /// 리롤을 이미 써서 못 쓰는 상태여도 선택은 된다(설명 패널에서 사용 불가 사유를 읽을 수 있게).
    /// </summary>
    private void RebuildNavigation()
    {
        for (int i = 0; i < slotCount; i++)
        {
            SetExplicitNavigation(slots[i].SelectButton, i > 0 ? slots[i - 1].SelectButton : null,
                i < slotCount - 1 ? slots[i + 1].SelectButton : null, null, slots[i].RerollButton);
            SetExplicitNavigation(slots[i].RerollButton, i > 0 ? slots[i - 1].RerollButton : null,
                i < slotCount - 1 ? slots[i + 1].RerollButton : null, slots[i].SelectButton, null);
        }
    }

    private static void SetExplicitNavigation(Button _button, Selectable _left, Selectable _right, Selectable _up, Selectable _down)
    {
        Navigation navigation = new Navigation
        {
            mode = Navigation.Mode.Explicit,
            selectOnLeft = _left,
            selectOnRight = _right,
            selectOnUp = _up,
            selectOnDown = _down,
        };
        _button.navigation = navigation;
    }

    // // 포커스(호버·선택)

    private void SetFocus(UI_RoguelikeSelectRelay _relay, bool _bForce)
    {
        if (false == _bForce && _relay == focusedRelay) return;

        // 열릴 때의 첫 포커스(_bForce)와 포커스 해제에는 소리를 내지 않는다.
        if (false == _bForce && null != _relay) Sound.PlayUI(SoundID.ResultUIHover);

        FindSlotByRelay(focusedRelay)?.SetFocused(false);
        FindSlotByRerollRelay(focusedRelay)?.SetRerollFocused(false);
        focusedRelay = _relay;

        if (null == _relay)
        {
            ApplyDimming(null);
            HideTooltip(true);
            HideCursor();
            return;
        }

        UI_RoguelikeCardSlot slot = FindSlotByRelay(_relay);
        if (null != slot) slot.SetFocused(true);

        // 칸별 리롤 버튼에 포커스가 오면 그 칸 카드는 올라가지 않고 나머지 카드만 어둡게 해 어느 카드를 바꾸는지 보이게 한다.
        UI_RoguelikeCardSlot rerollSlot = FindSlotByRerollRelay(_relay);
        if (null != rerollSlot) rerollSlot.SetRerollFocused(true);

        ApplyDimming(null != slot ? slot : rerollSlot);
        RefreshDescription();
        ShowCursor(_relay);
    }

    /// <summary>카드가 선택 중이면 나머지 카드를 어둡게 해 밝기로도 선택 중인 카드를 구분한다. 포커스가 없으면 모두 원래 밝기. 칸별 리롤 버튼이면 그 칸 외의 카드를 어둡게 한다(_focusedSlot = 그 칸).</summary>
    private void ApplyDimming(UI_RoguelikeCardSlot _focusedSlot)
    {
        // 희귀 카드의 두근 ~ 유지 시작 사이에는 그 카드를 뺀 나머지를 어둡게 한다(희귀 등장 연출의 스포트라이트).
        if (null != rareSpotlightSlot)
        {
            for (int i = 0; i < slotCount; i++) slots[i].SetDimmed(slots[i] != rareSpotlightSlot);
            return;
        }

        for (int i = 0; i < slotCount; i++) slots[i].SetDimmed(null != _focusedSlot && slots[i] != _focusedSlot);
    }

    private void RefreshDescription()
    {
        RefreshDescription(false);
    }

    /// <summary>
    /// 포커스가 있는 대상(카드·리롤)의 이름·설명을 툴팁에 채우고 보인다. 아직 뒤집히는 중인 카드 · 소환 중 · 포커스 없음이면 툴팁을 숨긴다.
    /// 대상이 바뀌었거나 숨어 있었으면 등장 연출을 다시 한다. 같은 대상이면 _bContentChanged일 때만 클릭 찌그러짐(리롤로 내용이 바뀜).
    /// </summary>
    private void RefreshDescription(bool _bContentChanged)
    {
        UI_RoguelikeCardSlot slot = FindSlotByRelay(focusedRelay);
        UI_RoguelikeCardSlot rerollSlot = null == slot ? FindSlotByRerollRelay(focusedRelay) : null;
        bool bCanShow = false == bTooltipSuppressed && descPanel.gameObject.activeInHierarchy && (null != rerollSlot || (null != slot && slot.IsRevealed));
        if (false == bCanShow)
        {
            HideTooltip(true);
            return;
        }

        if (null != slot)
        {
            descPanel.SetCard(slot.Data);
            descPanel.SetFrameColor(TooltipAvailableColor);
        }
        else
        {
            bool bAvailable = rerollSlot.Data.bCanReroll;
            GetSlotRerollInfo(bAvailable, out string slotName, out string slotDescription);
            descPanel.SetInfo(slotName, slotDescription);
            descPanel.SetFrameColor(true == bAvailable ? TooltipAvailableColor : TooltipUnavailableColor);
        }

        bool bNewTarget = tooltipRelay != focusedRelay || null == descMotion || false == descMotion.IsShown;
        if (true == bNewTarget) descPanel.SnapHeight();
        tooltipRelay = focusedRelay;
        PlaceTooltip();

        if (null == descMotion) return;
        if (true == bNewTarget) descMotion.PlayShow();
        else if (true == _bContentChanged) descMotion.PlayClick();
    }

    /// <summary>툴팁을 숨긴다(_bAnimate면 본편 툴팁 퇴장 연출, 아니면 바로).</summary>
    private void HideTooltip(bool _bAnimate)
    {
        tooltipRelay = null;
        if (null == descMotion) return;

        if (true == _bAnimate) descMotion.PlayHide();
        else descMotion.HideImmediately();
    }

    private void ShowCursor(UI_RoguelikeSelectRelay _relay)
    {
        ICursorBoxUI cursor = viewCtx?.cursorBoxUI;
        if (null == cursor) return;

        // 카드는 뒤집히는 동안 커서 박스를 띄우지 않는다(착지하는 순간 OnSlotLanded에서 나타난다).
        // 이전 대상(리롤 직후의 리롤 버튼 등)에 커서 박스가 남지 않게 착지 전까지 감춘다.
        UI_RoguelikeCardSlot slot = FindSlotByRelay(_relay);
        if (null != slot && slot.IsIntroPlaying)
        {
            HideCursor();
            return;
        }

        RectTransform target = _relay.CursorTarget;
        cursor.Show(target, target.rect.size + new Vector2(CursorPadding, CursorPadding), Vector2.zero, cursorMotion);
    }

    private void HideCursor()
    {
        viewCtx?.cursorBoxUI?.Hide();
    }

    private void SelectInEventSystem(UI_RoguelikeSelectRelay _relay)
    {
        EventSystem eventSystem = EventSystem.current;
        if (null == eventSystem || null == _relay) return;
        if (eventSystem.currentSelectedGameObject == _relay.gameObject) return;

        eventSystem.SetSelectedGameObject(_relay.gameObject);
    }

    private UI_RoguelikeCardSlot FindSlotByRelay(UI_RoguelikeSelectRelay _relay)
    {
        if (null == _relay) return null;

        for (int i = 0; i < slotCount; i++)
        {
            if (slots[i].Relay == _relay) return slots[i];
        }

        return null;
    }

    /// <summary>그 relay가 칸별 리롤 버튼인 칸. 카드 relay · 공용 리롤 relay면 null.</summary>
    private UI_RoguelikeCardSlot FindSlotByRerollRelay(UI_RoguelikeSelectRelay _relay)
    {
        if (null == _relay) return null;

        for (int i = 0; i < slotCount; i++)
        {
            if (slots[i].RerollRelay == _relay) return slots[i];
        }

        return null;
    }

    /// <summary>포커스가 카드 또는 칸별 리롤 버튼에 있으면 그 칸, 아니면 null.</summary>
    private UI_RoguelikeCardSlot GetFocusedSlot()
    {
        UI_RoguelikeCardSlot slot = FindSlotByRelay(focusedRelay);
        return null != slot ? slot : FindSlotByRerollRelay(focusedRelay);
    }

    private UI_RoguelikeCardSlot FindSlotByOffer(int _offerIndex)
    {
        for (int i = 0; i < slotCount; i++)
        {
            if (slots[i].OfferIndex == _offerIndex) return slots[i];
        }

        return null;
    }

    private static bool ContainsIndex(IReadOnlyList<int> _indices, int _index)
    {
        if (null == _indices) return false;

        for (int i = 0; i < _indices.Count; i++)
        {
            if (_indices[i] == _index) return true;
        }

        return false;
    }

    // // 이벤트 핸들러

    private void OnLanguageChanged()
    {
        ApplyStaticTexts();
        LayoutControls();
        RefreshDescription();
    }

    private void OnRelayFocused(UI_RoguelikeSelectRelay _relay)
    {
        if (bLocked || bOverlayInputBlocked) return;

        SetFocus(_relay, false);
        SelectInEventSystem(_relay);
    }

    /// <summary>
    /// 마우스가 카드 · 리롤 버튼 밖으로 나갔다. 마우스 모드면 포커스를 풀어 툴팁을 숨기고 카드를 내려놓는다(호버가 아닐 땐 툴팁 없음).
    /// 패드 모드는 포커스를 유지한다(패드는 항상 무언가를 가리킨다). 다른 대상으로 옮겨 가면 그 대상의 FocusedEvent가 이어서 온다.
    /// </summary>
    private void OnRelayPointerExited(UI_RoguelikeSelectRelay _relay)
    {
        if (bLocked || bOverlayInputBlocked || true == IsCoverActive) return;
        if (_relay != focusedRelay || true == IsGamepadMode) return;

        ClearMouseFocus();
    }

    /// <summary>
    /// 덮개(보유 카드 창) · ESC 메뉴가 떠 있는 동안에는 공용 커서 박스를 지키려고 "마우스가 나감"을 받지 않는다(OnRelayPointerExited).
    /// 그래서 막힘이 풀리는 순간, 마우스 모드에서 포인터가 포커스한 대상 위에 없으면 그때 포커스를 푼다. 다른 대상 위에 있으면 입력 모듈이 이어서 그 대상의 FocusedEvent를 보낸다.
    /// </summary>
    private void ReleaseFocusIfPointerLeft()
    {
        if (null == focusedRelay || bLocked || bOverlayInputBlocked || true == IsCoverActive || true == IsGamepadMode) return;
        if (true == IsPointerOver(focusedRelay)) return;

        ClearMouseFocus();
    }

    private void ClearMouseFocus()
    {
        UI_RoguelikeSelectRelay relay = focusedRelay;
        SetFocus(null, false);
        EventSystem eventSystem = EventSystem.current;
        if (null != eventSystem && null != relay && eventSystem.currentSelectedGameObject == relay.gameObject) eventSystem.SetSelectedGameObject(null);
    }

    /// <summary>
    /// 마우스 포인터가 지금 그 대상 위에 있는가. 입력 모듈과 같은 규칙(RaycastAll의 맨 앞 결과가 대상 아래인가)으로 본다(UI_EscapeMenuButton과 같은 방식).
    /// 마우스 · EventSystem이 없으면 알 수 없으므로 true(포커스를 건드리지 않는다).
    /// </summary>
    private bool IsPointerOver(UI_RoguelikeSelectRelay _relay)
    {
        EventSystem eventSystem = EventSystem.current;
        if (null == Mouse.current || null == eventSystem) return true;

        if (null == pointerProbe || pointerProbeSystem != eventSystem)
        {
            pointerProbe = new PointerEventData(eventSystem);
            pointerProbeSystem = eventSystem;
        }

        pointerProbe.Reset();
        pointerProbe.position = Mouse.current.position.ReadValue();
        pointerProbeResults.Clear();
        eventSystem.RaycastAll(pointerProbe, pointerProbeResults);

        GameObject topHit = null;
        for (int i = 0; i < pointerProbeResults.Count; i++)
        {
            if (null == pointerProbeResults[i].gameObject) continue;
            topHit = pointerProbeResults[i].gameObject;
            break;
        }
        pointerProbeResults.Clear();

        return null != topHit && topHit.transform.IsChildOf(_relay.transform);
    }

    private bool IsGamepadMode => null != viewCtx && null != viewCtx.inputManager && true == viewCtx.inputManager.IsGamepadMode;

    private void OnSlotClicked(UI_RoguelikeCardSlot _slot)
    {
        if (bLocked || bOverlayInputBlocked) return;

        RequestBuy(_slot.OfferIndex);
    }

    private void OnSlotRevealed(UI_RoguelikeCardSlot _slot)
    {
        if (null != focusedRelay && _slot.Relay == focusedRelay) RefreshDescription();
    }

    private void OnSlotLanded(UI_RoguelikeCardSlot _slot)
    {
        if (null != focusedRelay && _slot.Relay == focusedRelay) ShowCursor(focusedRelay);
    }

    private void OnSlotRareSpotlight(UI_RoguelikeCardSlot _slot, bool _bOn)
    {
        if (true == _bOn) rareSpotlightSlot = _slot;
        else if (_slot == rareSpotlightSlot) rareSpotlightSlot = null;

        ApplyDimming(GetFocusedSlot());
    }

    private void OnSlotRerollClicked(UI_RoguelikeCardSlot _slot)
    {
        if (bLocked || bOverlayInputBlocked) return;
        // 그 칸이 뒤집히는 중이면 무시한다(새 카드가 드러나기 전에 또 바꾸지 못하게).
        if (true == _slot.IsIntroPlaying) return;

        Sound.PlayUI(SoundID.MainClick);
        SlotRerollRequestedEvent?.Invoke(_slot.OfferIndex);
    }

    // // 빛기둥 소환

    /// <summary>카드 아래 가운데(Content 기준 px). 기둥은 여기서 화면 위 끝까지 선다.</summary>
    private static Vector2 GetPillarBottomCenter(UI_RoguelikeCardSlot _slot)
    {
        Vector2 position = _slot.GetPosition();
        return new Vector2(position.x + Mathf.Round(((RectTransform)_slot.transform).rect.width * 0.5f), position.y);
    }

    /// <summary>화면 위 끝(Content 기준 px). 흔들림 오프셋은 빼고 잰다.</summary>
    private float GetScreenTopLocal()
    {
        RectTransform screen = (RectTransform)contentRoot.parent;
        return screen.rect.height * 0.5f - (contentRoot.anchoredPosition.y - impactAppliedY) + SummonTopMargin;
    }

    private void PlayTitleBounce()
    {
        if (null != titleAnimator) titleAnimator.PlayRevealBounce();
        if (null != titleShadowAnimator) titleShadowAnimator.PlayRevealBounce();
    }

    /// <summary>
    /// 소환 시작(처음 열 때). 제목 · 툴팁 · 칸별 리롤 버튼을 숨기고 칸마다 기둥을 예약한다(카드 숨김과 뒤집힘 일정은 PlaceSlots가 슬롯에 이미 넘겼다).
    /// 딤은 UpdateSummon이 기본 알파에서 진하게 올렸다가 마지막 기둥 + 0.38초에 기본으로 돌린다.
    /// </summary>
    private void BeginSummon(int _count)
    {
        bSummonActive = true;
        summonTime = 0f;
        summonControlsTime = -1f;
        bSummonTitleShown = false;
        summonDimAlpha = null != dimImage ? dimImage.color.a : 0f;

        if (null != titlePlate) titlePlate.gameObject.SetActive(false);
        bTooltipSuppressed = true;
        HideTooltip(false);

        for (int i = 0; i < _count; i++)
        {
            slots[i].SetRerollFade(0f);
            slots[i].SetRerollVisible(false);
        }

        pillarFx.StopAll();
        float topY = GetScreenTopLocal();
        for (int i = 0; i < _count; i++)
        {
            UI_RoguelikeCardSlot slot = slots[i];
            pillarFx.Play(i, GetPillarBottomCenter(slot), topY, summonDelays[i], CardRarity.IsRare(offers[i].displayGrade), slot.Card.GradeIndex);
        }
    }

    /// <summary>
    /// 소환 · 번쩍 · 흔들림을 모두 멈추고 원래대로 돌린다(닫기 · 구매 · 보유 카드 창으로 가려짐 · 다시 열기). 숨은 카드는 슬롯이 되돌리고, 소환이 진행 중이었다면 딤 · 제목 · 설명 · 리롤 버튼도 바로 보이게 한다.
    /// </summary>
    private void StopSummon()
    {
        StopImpact();
        if (null != pillarFx) pillarFx.StopAll();
        for (int i = 0; i < slots.Length; i++) slots[i].EndSummon();

        if (false == bSummonActive) return;

        bSummonActive = false;
        summonControlsTime = -1f;
        RestoreDim();
        for (int i = 0; i < slotCount; i++) slots[i].SetRerollFade(1f);
        SetControlsVisible(true);
        bTooltipSuppressed = false;
    }

    /// <summary>번쩍 이미지를 끄고 Content 흔들림 오프셋을 되돌린다.</summary>
    private void StopImpact()
    {
        flashAlpha = 0f;
        if (null != flashImage) flashImage.enabled = false;
        shakeAmount = 0f;
        ApplyImpactOffset(0, 0);
    }

    /// <summary>Content에 걸린 흔들림 오프셋을 (_x, _y)로 바꾼다. 기준 위치는 건드리지 않고 차이만 더한다(레이아웃이 따로 정한 위치를 보존).</summary>
    private void ApplyImpactOffset(int _x, int _y)
    {
        if (_x == impactAppliedX && _y == impactAppliedY) return;

        contentRoot.anchoredPosition += new Vector2(_x - impactAppliedX, _y - impactAppliedY);
        impactAppliedX = _x;
        impactAppliedY = _y;
    }

    /// <summary>기둥이 쳤다: 기둥 색으로 화면이 번쩍이고(일반 0.2 / 희귀 0.5) 화면이 흔들린다(일반 2px / 희귀 3.5px).</summary>
    private void OnPillarStrike(int _slot, bool _bRare)
    {
        flashAlpha = Mathf.Max(flashAlpha, true == _bRare ? RareFlashAlpha : NormalFlashAlpha);
        if (null != flashImage)
        {
            Color32 color = pillarFx.LastStrikeColor;
            flashImage.color = new Color32(color.r, color.g, color.b, (byte)Mathf.RoundToInt(flashAlpha * 255f));
            flashImage.enabled = true;
        }

        shakeAmount = Mathf.Max(shakeAmount, true == _bRare ? RareShakePixels : NormalShakePixels);
        impactStep = -1;
    }

    /// <summary>번쩍은 초당 2.6, 흔들림은 초당 10px씩 줄어든다(unscaled). 흔들림 방향은 30Hz로 바뀌고 Content는 정수 px로만 움직인다.</summary>
    private void UpdateImpact()
    {
        if (0f >= flashAlpha && 0f >= shakeAmount && 0 == impactAppliedX && 0 == impactAppliedY) return;

        float dt = Time.unscaledDeltaTime;
        if (0f < flashAlpha)
        {
            flashAlpha -= dt * ImpactFlashDecayPerSecond;
            if (0f >= flashAlpha)
            {
                flashAlpha = 0f;
                if (null != flashImage) flashImage.enabled = false;
            }
            else if (null != flashImage)
            {
                Color color = flashImage.color;
                color.a = flashAlpha;
                flashImage.color = color;
            }
        }

        if (0f >= shakeAmount)
        {
            ApplyImpactOffset(0, 0);
            return;
        }

        shakeAmount = Mathf.Max(0f, shakeAmount - dt * ImpactShakeDecayPerSecond);
        impactClock += dt;
        int step = (int)(impactClock * ImpactStepRate);
        if (0f < shakeAmount && step == impactStep) return;

        impactStep = step;
        if (0f >= shakeAmount)
        {
            ApplyImpactOffset(0, 0);
            return;
        }

        ApplyImpactOffset(Mathf.RoundToInt((Hash01(step * 2) * 2f - 1f) * shakeAmount), Mathf.RoundToInt((Hash01(step * 2 + 1) * 2f - 1f) * shakeAmount));
    }

    // 상태 없는 해시 난수 0 이상 1 미만.
    private static float Hash01(int _n)
    {
        return Mathf.Repeat(Mathf.Sin(_n * 12.9898f) * 43758.5453f, 1f);
    }

    /// <summary>소환 진행: 제목 바운스(0.1초) · 딤 진하게/복귀 · 마지막 기둥 + 0.38초부터 리롤 버튼이 0.15초에 나타남(툴팁 허용).</summary>
    private void UpdateSummon()
    {
        if (false == bSummonActive) return;

        float dt = Time.unscaledDeltaTime;
        summonTime += dt;

        if (false == bSummonTitleShown && SummonTitleDelaySeconds <= summonTime)
        {
            bSummonTitleShown = true;
            if (null != titlePlate) titlePlate.gameObject.SetActive(true);
            PlayTitleBounce();
        }

        if (0f > summonControlsTime)
        {
            if (summonEndTime <= summonTime) BeginSummonControls();
        }
        else if (SummonControlsFadeSeconds > summonControlsTime)
        {
            summonControlsTime += dt;
            ApplySummonControlsFade(Mathf.Clamp01(summonControlsTime / SummonControlsFadeSeconds));
        }

        bool bDimDone = UpdateSummonDim(dt);
        if (true == bDimDone && SummonControlsFadeSeconds <= summonControlsTime) bSummonActive = false;
    }

    /// <summary>칸별 리롤 버튼을 켜고 알파 0에서 시작한다. 툴팁도 이때부터 뜰 수 있다(포커스한 카드가 앞면이 되면 등장).</summary>
    private void BeginSummonControls()
    {
        summonControlsTime = 0f;

        for (int i = 0; i < slotCount; i++) slots[i].SetRerollVisible(true);

        ApplySummonControlsFade(0f);
        bTooltipSuppressed = false;
        RefreshDescription();
    }

    private void ApplySummonControlsFade(float _fade)
    {
        for (int i = 0; i < slotCount; i++) slots[i].SetRerollFade(_fade);
    }

    /// <summary>딤: 기본 알파 → 진하게(마지막 기둥 + 0.33초 전까지) → 기본으로 돌아옴(지수 접근 초당 8). 기본에 닿으면 true.</summary>
    private bool UpdateSummonDim(float _dt)
    {
        if (null == dimImage) return true;

        float target = summonTime < summonEndTime - SummonDimReturnLeadSeconds ? dimBaseAlpha + (1f - dimBaseAlpha) * SummonDimDeepen : dimBaseAlpha;
        summonDimAlpha += (target - summonDimAlpha) * Mathf.Min(1f, _dt * SummonDimLerpRate);

        bool bDone = summonEndTime <= summonTime && Mathf.Abs(summonDimAlpha - dimBaseAlpha) < SummonDimEpsilon;
        if (true == bDone) summonDimAlpha = dimBaseAlpha;

        Color color = dimImage.color;
        color.a = summonDimAlpha;
        dimImage.color = color;
        return bDone;
    }

    // // 연출 진행

    private void StartButtonShake(Button _button)
    {
        if (null != shakeRect) shakeRect.anchoredPosition = shakeBasePosition;

        shakeRect = (RectTransform)_button.transform;
        shakeBasePosition = shakeRect.anchoredPosition;
        shakeTime = 0f;
    }

    private void UpdateButtonShake()
    {
        if (null == shakeRect) return;

        shakeTime += Time.unscaledDeltaTime;
        int step = (int)(shakeTime / ShakeStepSeconds);

        if (step >= ShakePattern.Length)
        {
            shakeRect.anchoredPosition = shakeBasePosition;
            shakeRect = null;
            return;
        }

        shakeRect.anchoredPosition = shakeBasePosition + new Vector2(ShakePattern[step], 0f);
    }

    private void UpdatePhase()
    {
        if (EPhase.Idle == phase) return;

        phaseTime += Time.unscaledDeltaTime;

        switch (phase)
        {
            case EPhase.PurchaseFade:
                if (phaseTime < FadeSeconds) break;
                if (true == bRarePurchase)
                {
                    StartRareCase();
                    break;
                }

                chosenSlot?.PlayMove(GetCenterPosition(), MoveSeconds);
                phase = EPhase.PurchaseMove;
                phaseTime = 0f;
                break;

            case EPhase.PurchaseMove:
                if (phaseTime < MoveSeconds) break;
                phase = EPhase.PurchaseHold;
                phaseTime = 0f;
                break;

            case EPhase.PurchaseHold:
                if (phaseTime < HoldSeconds) break;
                StartStore();
                break;

            case EPhase.PurchaseRareCase:
                // 끝은 아크릴 케이스가 알려 준다(OnRareCaseDone).
                break;

            case EPhase.PurchaseStore:
                // 끝은 보관 연출이 알려 준다(OnStoreDropDone). 딤은 낙하가 시작된 뒤 따로 걷힌다.
                UpdateDimFade();
                break;

            case EPhase.Exit:
                float t = Mathf.Clamp01(phaseTime / exitDuration);
                float eased = t * t;
                if (null != screenGroup) screenGroup.alpha = 1f - eased;
                contentRoot.anchoredPosition = new Vector2(contentRoot.anchoredPosition.x, exitBaseY + Mathf.Round(ExitLiftPixels * eased));
                if (1f <= t) Complete();
                break;
        }
    }

    /// <summary>퇴장 단계 시작. 화면 전체가 흐려지며 Content가 ExitLiftPixels만큼 떠오른다.</summary>
    private void StartExit(float _duration)
    {
        exitDuration = Mathf.Max(0.01f, _duration);
        exitBaseY = contentRoot.anchoredPosition.y;
        phase = EPhase.Exit;
        phaseTime = 0f;
    }

    /// <summary>퇴장 연출로 바뀐 Content 위치 · 화면 투명도를 원래대로 돌린다. phase를 바꾸기 전에 불러야 한다.</summary>
    private void RestoreExitState()
    {
        ResetCoverState();
        if (EPhase.Exit == phase) contentRoot.anchoredPosition = new Vector2(contentRoot.anchoredPosition.x, exitBaseY);
        if (null != screenGroup) screenGroup.alpha = 1f;
        RestoreDim();
    }

    /// <summary>보관 연출이 걷은 딤 알파를 원래대로 돌린다.</summary>
    private void RestoreDim()
    {
        bDimFading = false;
        dimFadeTime = 0f;
        if (null == dimImage) return;

        Color color = dimImage.color;
        color.a = dimBaseAlpha;
        dimImage.color = color;
    }

    /// <summary>딤 이미지만 1 - t^2로 걷는다(카드 · 화면 전체는 그대로). 낙하가 시작된 뒤(OnStoreDropStart)부터 DimFadeSeconds 동안.</summary>
    private void UpdateDimFade()
    {
        if (false == bDimFading || null == dimImage) return;

        dimFadeTime += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(dimFadeTime / DimFadeSeconds);
        Color color = dimImage.color;
        color.a = dimBaseAlpha * (1f - t * t);
        dimImage.color = color;
    }

    /// <summary>HUD 보관함 트레이. 연결되어 있지 않거나 꺼져 있으면(첫 선택) null - 트레이 관련 호출을 모두 건너뛴다.</summary>
    private static UI_RoguelikeOwnedCardTray GetActiveTray()
    {
        UI_RoguelikeOwnedCardTray tray = RoguelikeHUDLink.OwnedTray;
        return null != tray && true == tray.gameObject.activeInHierarchy ? tray : null;
    }

    /// <summary>
    /// 레어 카드: 카드를 케이스 위에 걸친 자리(최종 위치 + InsertDepthPixels)로 보내면서 케이스가 떠오르게 한다. 그 뒤 끼움 · 딸깍 · 광택은 케이스가 카드(슬롯) 위치까지 직접 움직여 진행한다.
    /// 케이스에 끼울 카드라 호버로 떠 있던 것을 풀고(최종 위치에서 케이스 안쪽 4px 정렬이 어긋나지 않게) 밑 그림자를 끈다.
    /// </summary>
    private void StartRareCase()
    {
        Vector2 finalPosition = GetCenterPosition();

        chosenSlot.SetFocused(false);
        chosenSlot.Card.SetShadowVisible(false);
        chosenSlot.PlayMove(finalPosition + new Vector2(0f, UI_RoguelikeAcrylicCase.InsertDepthPixels), MoveSeconds);
        acrylicCase.Play((RectTransform)chosenSlot.transform, finalPosition, rareCaseDoneHandler);

        phase = EPhase.PurchaseRareCase;
        phaseTime = 0f;
    }

    private void OnRareCaseDone()
    {
        if (EPhase.PurchaseRareCase != phase) return;

        StartStore();
    }

    /// <summary>
    /// 보관 연출 시작(일반: 이동 · 머묾 뒤, 레어: 케이스 연출 뒤). 고른 카드(레어는 케이스째)가 아래로 뚝 떨어진다.
    /// 호버로 떠 있던 것을 풀고 카드 밑 그림자를 끈다(레어는 StartRareCase가 이미 했다). storeDrop · dimImage · 고른 슬롯 중 하나라도 없으면 기존 퇴장으로 닫는다
    /// (이때 PlayPurchase가 잡아 둔 트레이 숫자는 화면이 닫힐 때 OnHideContent가 반응 없이 푼다).
    /// </summary>
    private void StartStore()
    {
        if (null == storeDrop || null == dimImage || null == chosenSlot)
        {
            StartExit(ExitSeconds);
            return;
        }

        chosenSlot.SetFocused(false);
        chosenSlot.Card.SetShadowVisible(false);

        // Play 안에서 낙하 시작 콜백이 바로 불릴 수 있으므로(슬리브 없음) 단계를 먼저 바꾼다.
        phase = EPhase.PurchaseStore;
        phaseTime = 0f;
        storeDrop.Play((RectTransform)chosenSlot.transform, true == bRarePurchase ? acrylicCase : null, false == bRarePurchase, storeDropStartHandler, storeDropDoneHandler);
    }

    private void OnStoreDropStart()
    {
        if (EPhase.PurchaseStore != phase) return;

        bDimFading = true;
        dimFadeTime = 0f;
    }

    private void OnStoreDropDone()
    {
        if (EPhase.PurchaseStore != phase) return;

        UI_RoguelikeOwnedCardTray tray = GetActiveTray();
        if (null != tray) tray.ReleaseCountWithEffect();

        Complete();
    }

    /// <summary>고른 카드가 멈출 곳. 카드 한 장의 중심이 화면 중앙에 오는 Content 기준 정수 좌표.</summary>
    private Vector2 GetCenterPosition()
    {
        RectTransform slotRect = (RectTransform)chosenSlot.transform;
        Vector2 contentOffset = null != contentRoot ? contentRoot.anchoredPosition : Vector2.zero;
        return new Vector2(Mathf.Floor(-slotRect.rect.width * 0.5f - contentOffset.x), Mathf.Floor(-slotRect.rect.height * 0.5f - contentOffset.y));
    }

    private void UnsubscribeLanguage()
    {
        if (null != localizationManager) localizationManager.OnLanguageChanged -= languageChangedHandler;
    }

    /// <summary>연출이 끝났다. 화면을 닫고 시스템에 알린다(닫은 뒤 콜백 - 시스템이 다음 단계로 넘어간다).</summary>
    private void Complete()
    {
        Action callback = pendingComplete;
        pendingComplete = null;
        RestoreExitState();
        phase = EPhase.Idle;

        Hide();
        callback?.Invoke();
    }

    /// <summary>제목 · 키 안내 문구. 언어가 바뀌면 다시 채운다.</summary>
    private void ApplyStaticTexts()
    {
        titlePlainText = null != localizationManager ? localizationManager.GetText(PickKey) : string.Empty;
        // 파도 + 색 순환 태그로 감싼다. 태그는 TMPInlineStyleAnimator가 제거하므로 판 폭은 titlePlainText 기준으로 잰다.
        if (null != titleText) titleText.text = TitleTagOpen + titlePlainText + TitleTagClose;
        if (null != hintMoveText) hintMoveText.text = null != localizationManager ? localizationManager.GetText(HintMoveKey) : string.Empty;
        if (null != hintSelectText) hintSelectText.text = null != localizationManager ? localizationManager.GetText(HintSelectKey) : string.Empty;
    }

    /// <summary>키 안내는 패드 모드에서만 보인다(키보드 · 마우스 모드는 마우스 GUI 조작).</summary>
    private void RefreshPadGuide(bool _bVisible)
    {
        if (null == padGuideRow) return;
        bool bPad = null != viewCtx && null != viewCtx.inputManager && true == viewCtx.inputManager.IsGamepadMode;
        padGuideRow.gameObject.SetActive(_bVisible && bPad);
    }

    private void OnDeviceChanged(EInputDeviceType _device)
    {
        RefreshPadGuide(null != titlePlate && titlePlate.gameObject.activeSelf);

        // 마우스 모드에서 아무것도 포커스하지 않은 채 패드로 바뀌면 제일 왼쪽 카드를 포커스한다(패드는 항상 무언가를 가리킨다).
        if (false == IsVisible || EPhase.Idle != phase || true == bLocked || true == IsCoverActive || true == bOverlayInputBlocked) return;
        if (null != focusedRelay || 0 >= slotCount || false == IsGamepadMode) return;

        SetFocus(slots[0].Relay, true);
        SelectInEventSystem(slots[0].Relay);
    }

    protected override void OnShowContent()
    {
        StopSummon();
        UnsubscribeLanguage();
        localizationManager = viewCtx?.localizationManager;
        if (null != localizationManager) localizationManager.OnLanguageChanged += languageChangedHandler;

        descPanel.Initialize(localizationManager);
        ApplyStaticTexts();

        InputManager input = viewCtx?.inputManager;
        if (null != input && null != input.inputReader)
        {
            input.inputReader.InputDeviceChangedEvent -= deviceChangedHandler;
            input.inputReader.InputDeviceChangedEvent += deviceChangedHandler;
        }
        for (int i = 0; padGuideImages.Length > i; i++)
        {
            if (null != padGuideImages[i]) padGuideImages[i].Initialize(input);
        }

        ResetCoverState();
        if (null != screenGroup) screenGroup.alpha = 1f;
        RestoreDim();
        LayoutControls();
        pendingComplete = null;
        phase = EPhase.Idle;
        bLocked = false;
        bRarePurchase = false;
        focusedRelay = null;
        bTooltipSuppressed = false;
        HideTooltip(false);
        if (null != storeDrop) storeDrop.ResetDrop();
        if (null != acrylicCase) acrylicCase.ResetCase();
    }

    /// <summary>
    /// 화면이 닫힌다. 연출 중 밖에서 닫혔다면(ForceCloseCardSelection) 대기 중이던 완료 콜백은 부르지 않고 버린다 -
    /// 시스템은 이미 다음 단계로 넘어간 뒤라 늦은 완료 신호가 다음 단계를 건드릴 수 있다.
    /// </summary>
    protected override void OnHideContent()
    {
        StopSummon();
        RestoreExitState();
        pendingComplete = null;
        phase = EPhase.Idle;
        bLocked = false;
        bRarePurchase = false;
        chosenSlot = null;
        // 연출 중 밖에서 닫혀도(ForceCloseCardSelection) 슬리브를 숨기고 카드 · 케이스를 원래 자리로 돌린다(완료 콜백은 부르지 않는다).
        // 보관 낙하는 케이스를 같이 옮기므로 낙하를 먼저 되돌린 뒤 케이스를 되돌린다.
        if (null != storeDrop) storeDrop.ResetDrop();
        if (null != acrylicCase) acrylicCase.ResetCase();
        // 보관 연출이 잡아 둔 트레이 숫자가 강제 닫힘으로 묶이지 않게 반응 없이 푼다(정상 종료는 OnStoreDropDone이 이미 풀었다).
        UI_RoguelikeOwnedCardTray tray = RoguelikeHUDLink.OwnedTray;
        if (null != tray) tray.ReleaseCount();
        FindSlotByRelay(focusedRelay)?.SetFocused(false);
        FindSlotByRerollRelay(focusedRelay)?.SetRerollFocused(false);
        focusedRelay = null;
        bTooltipSuppressed = false;
        HideTooltip(false);
        UnsubscribeLanguage();
        if (null != viewCtx && null != viewCtx.inputManager && null != viewCtx.inputManager.inputReader)
        {
            viewCtx.inputManager.inputReader.InputDeviceChangedEvent -= deviceChangedHandler;
        }

        // 닫힌 화면 안의 오브젝트가 EventSystem 선택으로 남지 않게 정리한다(비활성 오브젝트가 선택된 채로 남으면 다른 UI의 패드 조작이 먹통이 될 수 있다).
        EventSystem eventSystem = EventSystem.current;
        if (null != eventSystem && null != eventSystem.currentSelectedGameObject && eventSystem.currentSelectedGameObject.transform.IsChildOf(transform))
        {
            eventSystem.SetSelectedGameObject(null);
        }

        if (null != shakeRect)
        {
            shakeRect.anchoredPosition = shakeBasePosition;
            shakeRect = null;
        }

        HideCursor();
    }

    protected override void Awake()
    {
        base.Awake();

        languageChangedHandler = OnLanguageChanged;
        rareCaseDoneHandler = OnRareCaseDone;
        storeDropStartHandler = OnStoreDropStart;
        storeDropDoneHandler = OnStoreDropDone;
        cursorMotion = CursorMotionSettings.Card;
        if (null != acrylicCase) acrylicCase.Initialize();
        if (null != storeDrop) storeDrop.Initialize();
        if (null != dimImage) dimBaseAlpha = dimImage.color.a;
        if (null != flashImage) flashImage.enabled = false;
        if (null != pillarFx) pillarFx.StrikeEvent += OnPillarStrike;

        // 프리팹에 잡아 둔 Content 기본 위치. 이후 레이아웃은 이 값에서 다시 계산한다.
        contentDefaultY = contentRoot.anchoredPosition.y;
        deviceChangedHandler = OnDeviceChanged;
        if (null != waveBadge) waveBadge.gameObject.SetActive(false);

        for (int i = 0; i < slots.Length; i++)
        {
            slots[i].ClickedEvent += OnSlotClicked;
            slots[i].RevealedEvent += OnSlotRevealed;
            slots[i].LandedEvent += OnSlotLanded;
            slots[i].RareSpotlightEvent += OnSlotRareSpotlight;
            slots[i].Relay.FocusedEvent += OnRelayFocused;
            slots[i].Relay.PointerExitedEvent += OnRelayPointerExited;
            slots[i].RerollClickedEvent += OnSlotRerollClicked;
            if (null != slots[i].RerollRelay)
            {
                slots[i].RerollRelay.FocusedEvent += OnRelayFocused;
                slots[i].RerollRelay.PointerExitedEvent += OnRelayPointerExited;
            }
        }
    }

    public override void Update()
    {
        base.Update();

        UpdatePhase();
        UpdateCover();
        UpdateButtonShake();
        UpdateSummon();
        UpdateImpact();

        // 보유 카드 창에 덮여 있거나 ESC 메뉴가 떠 있는 동안에는 선택 복구를 하지 않는다(그 창이 선택을 쥐고 있다).
        // ESC 메뉴는 등장 연출이 끝나야 자기 버튼을 선택하므로, 그 사이 비어 있는 선택을 카드가 다시 가져가지 않게 막는다.
        if (true == IsCoverActive || true == bOverlayInputBlocked) return;

        // 선택 중이던 것이 비활성화되면 EventSystem 선택이 null이 되어 패드 조작이 먹통이 된다. 포커스가 있으면 되돌려 준다.
        // 패드 모드에서만 되돌리고, ESC 메뉴 · 옵션 창처럼 이 화면 위에 뜬 UI가 선택을 쥐고 있는 동안에는 빼앗지 않는다(CanRestoreSelection).
        EventSystem eventSystem = EventSystem.current;
        bool bCanRestore = CanRestoreSelection(eventSystem);
        if (true == bCanRestore && EPhase.Idle == phase && false == bLocked && null != focusedRelay && focusedRelay.gameObject.activeInHierarchy
            && null != viewCtx && null != viewCtx.inputManager && true == viewCtx.inputManager.IsGamepadMode)
        {
            eventSystem.SetSelectedGameObject(focusedRelay.gameObject);
        }
    }

    public override void OnDestroy()
    {
        BuyRequestedEvent = null;
        SlotRerollRequestedEvent = null;
        pendingComplete = null;
        if (null != pillarFx) pillarFx.StrikeEvent -= OnPillarStrike;
        UnsubscribeLanguage();
        base.OnDestroy();
    }
}
