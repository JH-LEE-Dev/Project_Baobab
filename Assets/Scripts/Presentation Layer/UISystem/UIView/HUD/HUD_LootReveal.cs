using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using DG.Tweening;
using DG.Tweening.Core;
using UnityEngine;
using UnityEngine.UI;
using PresentationLayer.UISystem;
using PresentationLayer.VFX;

/// <summary>
/// 전리품 획득 시 화면 전체를 덮으며 등장하는 시네마틱 스타일의 정보 표시 UI입니다.
/// 연출은 4단계로 구성됩니다:
///   1단계 - 배경 가로 띠 조각들이 중앙에서 상하/좌우 대칭(CenterOutward)으로 확장
///   2단계 - 마스킹된 기둥 이미지가 빠르게 상승
///   3단계 - VFX 이펙트 + 전리품 이미지 뽀잉 등장
///   4단계 - 전리품 이름 → 설명 텍스트 마스킹 슬라이드 등장
/// </summary>
public class HUD_LootReveal : MonoBehaviour
{
    // ─── References ──────────────────────────────────────────────────────────
    [Header("── References ──────────────────────────────────────────────────")]
    [SerializeField] private CanvasGroup rootCanvasGroup;
    [SerializeField] private RectTransform bgRoot;          // 콘텐츠 마스크 루트(DimBG)
    [SerializeField] private CanvasGroup contentCanvasGroup;// DimBG 내부 콘텐츠 페이드용 그룹

    [Header("── DataBase ────────────────────────────────────────────────────")]
    [SerializeField] private LootItemTypeDataBase lootDataBase;

    // ─── Slice BG (UI_EscapeMenu CenterOutward 통일) ─────────────────────────
    [Header("── Slice BG (CenterOutward) ────────────────────────────────────")]
    [SerializeField] private RectTransform sliceBgRoot;     // 가로 띠(BG_0..) 부모 루트
    [SerializeField] private int sliceCount = 6;            // 슬라이스 분할 개수(144 / 6 = 24px)
    [SerializeField] private float bgOpenDuration = 0.25f;  // 조각 1개 확장/축소 시간
    [SerializeField] private float bgPieceOpenDelay = 0.04f;// 중앙에서 외곽까지 조각별 지연
    [SerializeField] private float bgTargetWidth = 700f;    // 확장 목표 가로 폭
    [SerializeField] private float bgTargetAlpha = 0.969f;  // 목표 알파(기존 DimBG와 동일)
    [SerializeField] private Ease bgOpenEase = Ease.OutCubic;
    [SerializeField] private Ease bgCloseEase = Ease.InCubic;
    [SerializeField] private float hideContentFadeDuration = 0.14f;

    // ─── Pillar ───────────────────────────────────────────────────────────────
    [Header("── Pillar ───────────────────────────────────────────────────────")]
    [SerializeField] private RectTransform pillarMaskRoot;  // Mask 컴포넌트 부착 루트
    [SerializeField] private RectTransform pillarRect;
    [SerializeField] private float pillarStartY = -300f;    // 시작 Y (마스크 하단 밖)
    [SerializeField] private float pillarTargetY = 0f;      // 최종 Y
    [SerializeField] private float pillarMoveDuration = 0.35f;
    [SerializeField] private Ease pillarMoveEase = Ease.OutCubic;

    // ─── Particles ────────────────────────────────────────────────────────────
    [Header("── Particles ────────────────────────────────────────────────────")]
    [SerializeField] private RectTransform particlesRoot;
    
    [Tooltip("기둥(Pillar)을 쫓아갈 때의 지연 시간. 값이 클수록 늦게(고무줄처럼) 따라갑니다.")]
    [SerializeField] private float particlesFollowSmoothTime = 0.15f; 
    
    [Space(5)]
    [Tooltip("파티클이 위아래로 움직일 최대 거리(폭). 좁을수록 은은합니다.")]
    [SerializeField] private float particleFloatDistance = 3f;
    
    [Tooltip("파티클 1회 왕복에 걸리는 최소 시간 (매우 느리게 하려면 6 이상)")]
    [SerializeField] private float particleFloatDurationMin = 8.0f;
    
    [Tooltip("파티클 1회 왕복에 걸리는 최대 시간 (매우 느리게 하려면 10 이상)")]
    [SerializeField] private float particleFloatDurationMax = 12.0f;

    private RectTransform[] childParticles;
    private Vector2 particlesVelocity = Vector2.zero;

    // ─── Loot Item ────────────────────────────────────────────────────────────
    [Header("── Loot Item ────────────────────────────────────────────────────")]
    [SerializeField] private RectTransform lootItemRect;
    [SerializeField] private Image lootItemImage;
    [SerializeField] private float lootPopDuration = 0.25f;
    [SerializeField] private Vector3 lootPopOvershoot = new Vector3(1.3f, 1.3f, 1f);

    [Tooltip("기둥 윗판 중앙 - 전리품 이미지의 원래 중심 기준(UI 단위). 확대 그림의 밑둥(LootGrowthVisualData.spriteBase)을 여기에 맞춘다.")]
    [SerializeField] private Vector2 lootBaseAnchor = new Vector2(0f, -18f);

    private float lootInitialX;
    private float lootInitialY;
    // 지금 그림의 밑둥을 기둥 윗판 중앙에 맞추는 이동량(SetLootSprite에서 정한다)
    private Vector2 lootBaseOffset;

    // 성장 정보 원천(현재 단계, 다음 단계가 되는 프레스티지 레벨). 윗단이 SetGrowthInfoSource로 연결해 준다.
    private Func<LootType, int> growthTierGetter;
    private LootType revealLootType;
    private Func<LootType, int> growthNextLevelGetter;
    private const string GrowthNextKey = "growth_next";
    private const string GrowthMaxKey = "growth_max";
    private const string GrowthPreviewHintKey = "growth_preview_hint";
    private const string GrowthLevelKey = "growth_level_label";
    // 평소 줄의 성장 조건과 키 안내 사이 간격, 최대 성장과 방금 성장 배지
    private const string GrowthHintGapTag = "<space=10>";
    private const string GrowthMaxHeadTag = "<sprite=\"LootGrowthIcons\" name=\"master\"> ";
    private const string GrowthSparkHeadTag = "<sprite=\"LootGrowthIcons\" name=\"up\">";
    [SerializeField] private Ease lootPopEase = Ease.OutBack;

    // ─── VFX ──────────────────────────────────────────────────────────────────
    [Header("── VFX ──────────────────────────────────────────────────────────")]
    [SerializeField] private VFXComponent vfxComponent;
    [SerializeField] private string vfxTag;
    [SerializeField] private Transform effectSpawnPoint;
    [SerializeField] private UI_ItemAuraEffectController auraEffect;
    [SerializeField, Tooltip("전리품 빛(등장 발광 + 평상시 오라). 연결돼 있으면 기존 방사형 광선(auraEffect) 대신 재생한다.")]
    private UI_LootRevealGlow revealGlow;

    // ─── Text ─────────────────────────────────────────────────────────────────
    [Header("── Text ─────────────────────────────────────────────────────────")]
    [SerializeField] private RectTransform nameMaskRoot;
    [SerializeField] private TMP_Text lootNameText;
    [SerializeField] private float nameSlideFromX = -250f;
    [SerializeField] private float nameSlideDuration = 0.3f;
    [SerializeField] private Ease nameSlideEase = Ease.OutCubic;
    [SerializeField] private RectTransform descMaskRoot;
    [SerializeField] private TMP_Text lootDescText;
    [SerializeField] private float descSlideDelay = 0.1f;
    [SerializeField] private float descSlideFromX = -250f;
    [SerializeField] private float descSlideDuration = 0.3f;
    [SerializeField] private Ease descSlideEase = Ease.OutCubic;

    // ─── Growth (다음 성장 시점 안내) ─────────────────────────────────────────
    [Header("── Growth ───────────────────────────────────────────────────────")]
    [Tooltip("설명 아래 한 줄. \"[꽃 아이콘] N 에서 성장\" 또는 \"최대 성장\"을 보여 준다. 성장하지 않는 전리품이거나 정보가 연결되지 않으면 숨긴다.")]
    [SerializeField] private TMP_Text lootGrowthText;
    [Tooltip("단계별 스프라이트(씨앗/꽃/나무). 비워 두면 LootItemTypeDataBase의 기본 스프라이트를 쓴다.")]
    [SerializeField] private LootGrowthVisualData growthVisualData;

    // ─── Growth Change (다음 성장 미리보기 / 방금 성장 증가량) ─────────────────
    [Header("── Growth Change ────────────────────────────────────────────────")]
    [Tooltip("평소/최대 성장 줄(lootGrowthText)의 알파 그룹. 증가량 줄과 교차 페이드한다.")]
    [SerializeField] private CanvasGroup lootGrowthCanvasGroup;
    [Tooltip("증가량 묶음(머리표 + 최대 2줄)의 루트. 열림 슬라이드를 이 단위로 한다.")]
    [SerializeField] private RectTransform lootGrowthChangeRoot;
    [SerializeField] private CanvasGroup lootGrowthChangeCanvasGroup;
    [Tooltip("증가량 첫 줄 앞 머리표. 미리보기 = 꽃 아이콘 + 다음 성장 레벨, 방금 성장 = UP 배지.")]
    [SerializeField] private TMP_Text lootGrowthChangeHeadText;
    [Tooltip("증가량 줄 글자(최대 2칸). 머리표 칸 오른쪽에 왼쪽 정렬한다.")]
    [SerializeField] private TMP_Text[] lootGrowthChangeRowTexts;
    [Tooltip("머리표 칸 폭(px). 행 글자는 이 폭만큼 오른쪽에서 시작한다.")]
    [SerializeField] private float growthHeadWidthPreview = 36f;
    [SerializeField] private float growthHeadWidthJustGrown = 20f;
    [Tooltip("미리보기 머리표 글자 폭이 기본 칸 폭보다 넓을 때(두 자리 숫자·넓은 폰트) 머리표 글자 폭에 더하는 여백. 잉크 끝이 preferredWidth보다 약 1px 넓어 실제 간격은 약 4px.")]
    [SerializeField] private float growthHeadPaddingPreview = 5f;
    [Tooltip("증가량 줄의 기준선 위치(성장 마스크 중심 기준 Y). 글자 칸은 기준선 정렬이라 칸 중심이 곧 기준선이다.")]
    [SerializeField] private float growthChangeTopRowY = 3f;
    [SerializeField] private float growthChangeBottomRowY = -14f;
    [SerializeField] private float growthChangeSingleRowY = 3f;
    [Tooltip("평소 ↔ 미리보기 전환: 이전 줄이 사라지는 시간(초). 새 줄은 알파 1로 바로 두고 글자 등장 연출(PlayRevealBounce)로 나타난다.")]
    [SerializeField] private float growthFadeOutDuration = 0.1f;

    // ─── Key Icon (설명 문구 속 {key:액션명} → 키 아이콘) ─────────────────────
    [Header("── Key Icon ─────────────────────────────────────────────────────")]
    [Tooltip("설명 문구의 {key:Dash} 같은 토큰을 지금 장치·바인딩의 키 아이콘으로 바꿀 때 쓴다. 비우면 \"[키 이름]\" 텍스트로 대신 나온다.")]
    [SerializeField] private KeyIconDatabase keyIconDatabase;

    // 윗단이 SetInputManager로 넣어 준다. 장치 전환·리바인딩 시 설명을 다시 채우려고 이벤트를 구독한다.
    private InputManager inputManager;
    private LocalizationManager revealLocManager;
    private readonly StringBuilder keyIconBuilder = new StringBuilder(256);
    private Action<EInputDeviceType> cachedOnInputDeviceChanged;
    private Action<EGamepadIconSet> cachedOnGamepadIconSetChanged;
    private Action cachedOnKeyBindingsChanged;

    // 단계별 로컬라이즈 키. 인덱스 = 성장 단계 - 1 (1 씨앗 / 2 꽃 / 3 나무). 용암은 꽃 없이 씨앗 → 나무로 자란다.
    private static readonly string[] lostAndFoundBoxNameKeys = { "name_lostandfoundbox_t1", "name_lostandfoundbox_t2", "name_lostandfoundbox_t3" };
    private static readonly string[] sporePotionNameKeys = { "name_sporepotion_t1", "name_sporepotion_t2", "name_sporepotion_t3" };
    private static readonly string[] starCompassNameKeys = { "name_starcompass_t1", "name_starcompass_t2", "name_starcompass_t3" };
    private static readonly string[] obsidianCharmNameKeys = { "name_obsidiancharm_t1", "name_obsidiancharm_t1", "name_obsidiancharm_t3" };
    private static readonly string[] lostAndFoundBoxDescKeys = { "desc_lostandfoundbox_t1", "desc_lostandfoundbox_t2", "desc_lostandfoundbox_t3" };
    private static readonly string[] sporePotionDescKeys = { "desc_sporepotion_t1", "desc_sporepotion_t2", "desc_sporepotion_t3" };
    private static readonly string[] starCompassDescKeys = { "desc_starcompass_t1", "desc_starcompass_t2", "desc_starcompass_t3" };
    private static readonly string[] obsidianCharmDescKeys = { "desc_obsidiancharm_t1", "desc_obsidiancharm_t1", "desc_obsidiancharm_t3" };

    // ─── Timing ───────────────────────────────────────────────────────────────
    [Header("── Timing ───────────────────────────────────────────────────────")]
    [SerializeField] private float pillarStartDelay = 0f;   // BG 조립 후 기둥 딜레이 (0초 시 즉시 실행)
    [SerializeField] private float lootStartDelay = 0.1f;   // 기둥 안착 후 아이템 딜레이
    [SerializeField] private float textStartDelay = 0.05f;  // 아이템 등장 후 텍스트 딜레이

    // ─── UIView_ScreenModal 연동 준비 ─────────────────────────────────────────
    public event Action OnRevealCompleted;
    public event Action OnHideCompleted;

    // ─── 런타임 상태 ──────────────────────────────────────────────────────────
    private Coroutine revealCoroutine;
    private bool isShowing = false;

    // 닫힘 페이드가 진행 중인지. isShowing은 페이드가 끝나야 false가 되므로 그 사이 들어온 Hide()(ESC/E 광클)를
    // 걸러내지 못한다. 걸러내지 않으면 매번 닫힘 SFX가 다시 울리고 페이드 트윈이 처음부터 재시작돼 닫힘이 계속 밀린다.
    private bool isHiding = false;

    // 가로 슬라이스(CenterOutward) 런타임 상태
    private RectTransform[] sliceRects = Array.Empty<RectTransform>();
    private Graphic[] sliceGraphics = Array.Empty<Graphic>();
    private float[] sliceOpenDelays = Array.Empty<float>();
    private float[] sliceCloseDelays = Array.Empty<float>();
    private float[] sliceCloseStartWidths = Array.Empty<float>();
    private float sliceCloseStartAlpha = 1f;
    private float totalBgProductionDuration = 0.33f;
    private Tween bgAnimTween;
    private float bgAnimTime = 0f;
    private bool isClosingBg = false;

    private DOGetter<float> cachedGetBgAnimTime;
    private DOSetter<float> cachedSetBgAnimTime;
    private TweenCallback cachedOnHideFadeComplete;

    // 성장 줄 상태. Normal/Max = lootGrowthText, JustGrown/Preview = 증가량 묶음(lootGrowthChangeRoot)이 보인다.
    private enum GrowthDisplayState
    {
        Hidden,
        Normal,
        Max,
        JustGrown,
        Preview,
    }

    // 본 단계 조회/기록, 인벤토리 키 홀드 원천. 윗단이 SetGrowthSeenSource / SetGrowthPreviewSource로 연결해 준다.
    private Func<LootType, int> growthSeenGetter;
    private Action<LootType, int> growthSeenSetter;
    private Func<bool> growthPreviewHeldGetter;

    private GrowthDisplayState growthState = GrowthDisplayState.Hidden;
    private int growthNextLevel;
    private bool hasPreviewRows;
    private readonly List<LootGrowthVisualData.GrowthChangeRow> justGrownRows = new List<LootGrowthVisualData.GrowthChangeRow>(LootGrowthVisualData.MaxChangeRows);
    private readonly List<LootGrowthVisualData.GrowthChangeRow> previewRows = new List<LootGrowthVisualData.GrowthChangeRow>(LootGrowthVisualData.MaxChangeRows);
    private readonly StringBuilder growthBuilder = new StringBuilder(256);

    // 평소 ↔ 미리보기 전환(이전 줄 알파 1 → 0, 새 줄은 알파 1 + 글자별 등장)
    private Tween growthFadeTween;
    private float growthFadeTime;
    private CanvasGroup growthFadeOutGroup;
    private float growthFadeOutStartAlpha;
    private TMPInlineStyleAnimator growthNormalAnimator;
    private TMPInlineStyleAnimator growthHeadAnimator;
    private TMPInlineStyleAnimator[] growthRowAnimators;
    private DOGetter<float> cachedGetGrowthFadeTime;
    private DOSetter<float> cachedSetGrowthFadeTime;

    private WaitForSeconds cachedHalfBgOpenDelay;
    private WaitForSeconds cachedPillarDelay;
    private WaitForSeconds cachedLootDelay;
    private WaitForSeconds cachedTextDelay;
    private WaitForSeconds cachedDescSlideDelay;
    private WaitForSeconds cachedTextSlideEndDelay;

    // ─── 초기화 ───────────────────────────────────────────────────────────────

    private void Awake()
    {
        if (false == isShowing)
        {
            gameObject.SetActive(false);
        }
        InitParticles();
        CacheSliceBGPieces();

        if (null != lootItemRect)
        {
            lootInitialX = lootItemRect.anchoredPosition.x;
            lootInitialY = lootItemRect.anchoredPosition.y;
        }

        // UI 첫 오픈 시 셰이더 컴파일 지연 방지를 위한 사전 웜업
        if (null != auraEffect)
        {
            auraEffect.gameObject.SetActive(true);
            auraEffect.Stop();
        }

        if (null != revealGlow)
        {
            revealGlow.Stop();
        }

        cachedGetBgAnimTime = GetBgAnimTime;
        cachedSetBgAnimTime = SetBgAnimTime;
        cachedOnHideFadeComplete = OnHideFadeComplete;
        cachedGetGrowthFadeTime = GetGrowthFadeTime;
        cachedSetGrowthFadeTime = SetGrowthFadeTime;
        CacheGrowthAnimators();

        if (0f < totalBgProductionDuration)
        {
            cachedHalfBgOpenDelay = new WaitForSeconds(totalBgProductionDuration * 0.5f);
        }

        if (0f < pillarStartDelay)
        {
            cachedPillarDelay = new WaitForSeconds(pillarStartDelay);
        }
        cachedLootDelay = new WaitForSeconds(lootStartDelay);
        cachedTextDelay = new WaitForSeconds(textStartDelay);
        cachedDescSlideDelay = new WaitForSeconds(descSlideDelay);
        cachedTextSlideEndDelay = new WaitForSeconds(Mathf.Max(nameSlideDuration, descSlideDuration + descSlideDelay));
    }

    private void InitParticles()
    {
        if (null == particlesRoot) return;

        int _childCount = particlesRoot.childCount;
        childParticles = new RectTransform[_childCount];
        for (int i = 0; i < _childCount; i++)
        {
            childParticles[i] = particlesRoot.GetChild(i) as RectTransform;
        }

        if (null != pillarRect)
        {
            particlesRoot.SetParent(pillarRect.parent, true);
            particlesRoot.SetAsLastSibling();
        }

        foreach (var _p in childParticles)
        {
            if (null == _p) continue;
            
            float _duration = UnityEngine.Random.Range(particleFloatDurationMin, particleFloatDurationMax);
            float _dist = UnityEngine.Random.Range(particleFloatDistance * 0.5f, particleFloatDistance);
            float _delay = UnityEngine.Random.Range(0f, 1f);
            
            _p.DOAnchorPosY(_p.anchoredPosition.y + _dist, _duration)
              .SetEase(Ease.InOutSine)
              .SetDelay(_delay)
              .SetLoops(-1, LoopType.Yoyo);
        }
    }
    
    private void Update()
    {
        if (null != particlesRoot && null != pillarRect)
        {
            particlesRoot.anchoredPosition = Vector2.SmoothDamp(
                particlesRoot.anchoredPosition, 
                pillarRect.anchoredPosition, 
                ref particlesVelocity,
                particlesFollowSmoothTime
            );
        }

        UpdateGrowthPreview();
    }

    private void OnDestroy()
    {
        KillGrowthFade();

        if (null != auraEffect)
        {
            auraEffect.Stop();
        }

        if (null != revealGlow)
        {
            revealGlow.Stop();
        }

        if (null != childParticles)
        {
            foreach (var _p in childParticles)
            {
                if (null != _p) _p.DOKill();
            }
        }

        if (null != bgAnimTween && true == bgAnimTween.IsActive())
        {
            bgAnimTween.Kill();
            bgAnimTween = null;
        }

        if (null != contentCanvasGroup)
        {
            contentCanvasGroup.DOKill();
        }

        if (null != rootCanvasGroup)
        {
            rootCanvasGroup.DOKill();
        }

        UnsubscribeInputEvents();
    }

    /// <summary>
    /// 설명 문구의 키 아이콘을 지금 장치·바인딩에 맞추려고 InputManager를 연결한다. 윗단(UIView_ScreenModal)이 한 번 호출한다.
    /// 연결하지 않으면 키 토큰은 "[액션명]" 텍스트로 나온다.
    /// </summary>
    public void SetInputManager(InputManager _inputManager)
    {
        UnsubscribeInputEvents();

        inputManager = _inputManager;

        if (null == cachedOnInputDeviceChanged)
        {
            cachedOnInputDeviceChanged = OnInputDeviceChanged;
            cachedOnGamepadIconSetChanged = OnGamepadIconSetChanged;
            cachedOnKeyBindingsChanged = RefreshDescText;
        }

        if (null != inputManager && null != inputManager.inputReader)
        {
            inputManager.inputReader.InputDeviceChangedEvent += cachedOnInputDeviceChanged;
            inputManager.inputReader.GamepadIconSetChangedEvent += cachedOnGamepadIconSetChanged;
            inputManager.inputReader.KeyBindingsChangedEvent += cachedOnKeyBindingsChanged;
        }
    }

    private void UnsubscribeInputEvents()
    {
        if (null == inputManager || null == inputManager.inputReader || null == cachedOnInputDeviceChanged)
            return;

        inputManager.inputReader.InputDeviceChangedEvent -= cachedOnInputDeviceChanged;
        inputManager.inputReader.GamepadIconSetChangedEvent -= cachedOnGamepadIconSetChanged;
        inputManager.inputReader.KeyBindingsChangedEvent -= cachedOnKeyBindingsChanged;
    }

    private void OnInputDeviceChanged(EInputDeviceType _device)
    {
        RefreshDescText();
    }

    private void OnGamepadIconSetChanged(EGamepadIconSet _iconSet)
    {
        RefreshDescText();
    }

    // 떠 있는 동안 장치가 바뀌거나 키를 다시 정하면 설명만 다시 채운다(슬라이드 연출은 건드리지 않는다).
    private void RefreshDescText()
    {
        if (false == isShowing || true == isHiding)
            return;

        SetDescText(revealLootType, revealLocManager);
        FitNarrowHeight();
        RefreshGrowthTexts();
    }

    /// <summary>
    /// 성장 정보 원천을 연결한다. _tierGetter는 현재 단계(1~3, 성장하지 않으면 0), _nextLevelGetter는 다음 단계가 되는
    /// 프레스티지 레벨(이미 최대면 0)을 돌려준다. 연결하지 않으면 성장 줄은 숨겨진다.
    /// </summary>
    public void SetGrowthInfoSource(Func<LootType, int> _tierGetter, Func<LootType, int> _nextLevelGetter)
    {
        growthTierGetter = _tierGetter;
        growthNextLevelGetter = _nextLevelGetter;
    }

    /// <summary>
    /// 전리품별 "본 단계" 원천을 연결한다. _seenGetter는 마지막으로 열람한 성장 단계(처음이면 0), _seenSetter는 열람한 단계를 기록한다.
    /// 성장 후 첫 열람(1 &lt;= 본 단계 &lt; 현재 단계)에는 방금 성장 증가량을 보이고, 열람하는 즉시 현재 단계로 기록한다.
    /// 연결하지 않으면 방금 성장은 나오지 않는다.
    /// </summary>
    public void SetGrowthSeenSource(Func<LootType, int> _seenGetter, Action<LootType, int> _seenSetter)
    {
        growthSeenGetter = _seenGetter;
        growthSeenSetter = _seenSetter;
    }

    /// <summary>
    /// 인벤토리 키를 누르고 있는지 읽는 원천을 연결한다. 평소 상태에서 누르고 있는 동안 다음 성장 증가량을 미리 보여 준다.
    /// 연결하지 않으면 키 안내와 미리보기는 나오지 않는다.
    /// </summary>
    public void SetGrowthPreviewSource(Func<bool> _isPreviewHeld)
    {
        growthPreviewHeldGetter = _isPreviewHeld;
    }

    /// <summary>[새 게임+ 전용] 비석과 돌파편 그림을 새 게임+ 그림으로 바꾼다.</summary>
    public void SetNGPlusPillar(NGPlusVfxSet _vfxSet)
    {
        NGPlusLootPillar.ApplyDetail(pillarRect, particlesRoot, _vfxSet);
    }

    public void Show(LootType _lootType, LocalizationManager _locManager)
    {
        // 광클 락 해제: 완전히 켜져있는 상태라도 닫히는 중일 수 있으므로 무조건 초기화하고 다시 연출합니다.
        isShowing = true;
        isHiding = false;
        gameObject.SetActive(true);
        Sound.PlayUI(SoundID.ResultUIOpen);

        if (null != revealCoroutine)
        {
            StopCoroutine(revealCoroutine);
            revealCoroutine = null;
        }

        revealLootType = _lootType;
        FitToVisibleWidth();
        SetLocalizedTexts(_lootType, _locManager);
        FitNarrowHeight();
        SetLootSprite(_lootType, lootDataBase);
        
        // 렌더 및 트윈 완벽 초기화
        ResetState();

        revealCoroutine = StartCoroutine(PlayRevealSequence());
    }

    // ─── 좁은 화면 맞춤 ───────────────────────────────────────────────────────
    // 기둥 왼쪽 끝과 화면 사이 최소 여백. 기둥보다 20px씩 넓게 퍼지는 빛(CoreTint 120px)이 화면에 걸리지 않을 만큼.
    private const float NarrowMinLeftMargin = 20f;
    // 글 칸 오른쪽 끝과 화면 사이 최소 여백.
    private const float NarrowMinRightMargin = 8f;

    private RectTransform[] narrowWidthRects;   // 줄일 때 왼쪽 끝을 지키며 폭을 함께 줄이는 글 칸들
    private Vector2[] narrowBaseWidthAndX;      // 위 칸들의 원래 (폭, X)
    private float narrowBaseBgX;
    private bool hasNarrowBase;
    private float narrowAppliedShift;
    private float narrowAppliedCut;

    /// <summary>
    /// 좁은 화면(보이는 가로 640 미만)에서 기둥 + 글 묶음이 화면에 잘릴 때만 화면 안에 들어오게 맞춥니다.
    /// 원래 자리에서 잘리지 않으면 좁은 화면이라도 아무것도 바꾸지 않습니다.
    ///  1) 묶음(DimBG 아래 전체: 기둥·빛·파티클·글)을 옮겨, 기준 화면의 좌우 여백 비율(왼쪽 110 : 오른쪽 60)을 그대로 나눠 갖게 합니다.
    ///  2) 여백을 최소(왼쪽 20, 오른쪽 8)까지 줄여도 모자라면 글 칸의 폭만 줄여 줄바꿈으로 받습니다. 글자 크기는 그대로입니다.
    /// 옮기는 양과 줄이는 폭은 정수 픽셀이고, 기준 화면(16:9·16:10·울트라와이드)에서는 둘 다 0이라 아무것도 쓰지 않습니다.
    /// </summary>
    public void FitToVisibleWidth()
    {
        if (null == bgRoot || null == pillarRect || null == descMaskRoot)
            return;

        if (false == hasNarrowBase)
        {
            CacheNarrowBase();
        }

        RectTransform _rootRect = NarrowScreenLayout.FindRootCanvasRect(transform);
        float _shift = 0f;
        float _cut = 0f;

        if (0f < NarrowScreenLayout.GetShortfall(_rootRect))
        {
            // 지금 적용된 이동·축소를 빼서 프리팹 원래 상태의 가로 범위를 구한다.
            float _contentLeft = NarrowScreenLayout.GetHorizontalExtent(pillarRect, _rootRect).x - narrowAppliedShift;
            float _contentRight = NarrowScreenLayout.GetHorizontalExtent(descMaskRoot, _rootRect).y - narrowAppliedShift + narrowAppliedCut;

            Rect _visible = NarrowScreenLayout.GetVisibleRect(_rootRect);

            // 원래 자리에서 화면에 잘리지 않으면(기둥 빛이 왼쪽 끝 안, 글 칸이 오른쪽 끝 안) 옮기지 않는다.
            // 좁은 화면이라도 원래 정상이던 해상도(16:10 2880×1800, 3:2, 1680×1050 등)는 기준 화면과 똑같이 둔다.
            bool _bClipped = _contentLeft < _visible.xMin + NarrowMinLeftMargin || _contentRight > _visible.xMax;
            if (false == _bClipped)
            {
                ApplyNarrowLayout(0f, 0f);
                FitNarrowHeight();
                return;
            }

            float _referenceLeft = _visible.center.x - (NarrowScreenLayout.ReferenceWidth * 0.5f);
            float _referenceRight = _visible.center.x + (NarrowScreenLayout.ReferenceWidth * 0.5f);
            float _baseLeftMargin = Mathf.Max(0f, _contentLeft - _referenceLeft);
            float _baseRightMargin = Mathf.Max(0f, _referenceRight - _contentRight);

            float _slack = _visible.width - (_contentRight - _contentLeft);
            if (_slack >= NarrowMinLeftMargin + NarrowMinRightMargin)
            {
                float _ratio = (0f < _baseLeftMargin + _baseRightMargin) ? _baseLeftMargin / (_baseLeftMargin + _baseRightMargin) : 0.5f;
                float _leftMargin = Mathf.Clamp(_slack * _ratio, NarrowMinLeftMargin, _slack - NarrowMinRightMargin);
                _shift = Mathf.Round(_visible.xMin + _leftMargin - _contentLeft);
            }
            else
            {
                _shift = Mathf.Round(_visible.xMin + NarrowMinLeftMargin - _contentLeft);
                float _over = (_contentRight + _shift) - (_visible.xMax - NarrowMinRightMargin);
                // 가운데 피벗 칸의 양 끝이 반 픽셀에 걸리지 않게 짝수로 줄인다.
                _cut = Mathf.Max(0f, Mathf.Ceil(_over / 2f) * 2f);
            }
        }

        ApplyNarrowLayout(_shift, _cut);
        FitNarrowHeight();
    }

    // 떠 있는 동안 화면 크기가 바뀌면(Alt+Enter로 창모드 ↔ 전체화면 등) 다시 맞춘다. 이 창은 캔버스 전체로 늘어나 있어
    // 캔버스 크기가 바뀔 때 불린다. 맞춤은 지금 적용된 이동·축소를 빼고 다시 계산하므로 몇 번 불러도 결과가 같고,
    // 기준 화면에서는 아무 값도 쓰지 않는다. 글은 이미 채워져 있으므로 Show의 배치 단계(폭 → 세로)만 다시 한다.
    private void OnRectTransformDimensionsChange()
    {
        if (false == isShowing || true == isHiding || false == hasNarrowBase || false == gameObject.activeInHierarchy)
            return;

        FitToVisibleWidth();
    }

    // ─── 좁은 화면 세로 맞춤 ──────────────────────────────────────────────────
    private RectTransform narrowTopStrip;       // 가로 띠 중 맨 위 / 맨 아래 조각. 이 둘의 높이만 늘려 띠 전체를 키운다.
    private RectTransform narrowBottomStrip;
    private RectTransform[] narrowMaskRects;    // 이름·설명 마스크(같은 칸이면 하나)
    private Vector2[] narrowBaseMaskHeightAndY;
    private Vector2 narrowBaseTopStrip;         // (높이, Y)
    private Vector2 narrowBaseBottomStrip;
    private Vector2 narrowBaseName;             // (높이, Y)
    private Vector2 narrowBaseDesc;
    private float narrowBaseGrowthMaskY;
    private float narrowBaseGrowthMaskHeight;
    private float narrowAppliedGrowthExtra;
    private float narrowGrowthChangeExtra;      // 마지막으로 조립한 증가량 묶음이 원래 두 칸보다 아래로 늘어난 높이
    private bool narrowGrowthRecomposed;        // 좁은 화면 폭으로 성장 줄을 다시 조립한 적이 있음(기준 화면으로 돌아오면 되돌린다)
    private float[] narrowBaseRowWidth;         // 증가량 줄 글자 칸의 원래 폭·줄바꿈·줄 간격
    private TextWrappingModes[] narrowBaseRowWrap;
    private float[] narrowBaseRowLineSpacing;
    private float narrowBaseBgHeight;
    private float narrowBaseSliceBgHeight;
    private bool hasNarrowHeightBase;
    private float narrowAppliedGrow;
    private float narrowAppliedNameExtra;
    private float narrowAppliedDescExtra;

    /// <summary>
    /// 좁은 화면에서 글 칸 폭을 줄여(FitToVisibleWidth) 이름·설명이 기준 화면보다 줄이 늘면, 늘어난 높이만큼 띠를 위아래로 키우고
    /// 이름 → 설명 → 성장 줄 순서를 그대로 아래로 풀어 놓는다. 글자 크기와 줄 간격은 그대로다.
    /// 띠의 위·아래 여백과 기둥의 세로 위치(띠 가운데)는 기준 화면과 같다. 줄이 늘지 않으면(기준 화면 포함) 아무것도 쓰지 않는다.
    /// 글자가 바뀐 뒤(Show, 설명 다시 채우기)에 부른다.
    /// </summary>
    public void FitNarrowHeight()
    {
        if (false == hasNarrowBase || null == bgRoot || null == lootNameText || null == lootDescText)
            return;

        if (false == hasNarrowHeightBase)
        {
            CacheNarrowHeightBase();
        }

        float _nameExtra = 0f;
        float _descExtra = 0f;
        float _growthExtra = 0f;
        if (0f < narrowAppliedCut)
        {
            _nameExtra = GetNarrowExtraHeight(lootNameText, narrowBaseWidthAndX[2].x);
            _descExtra = GetNarrowExtraHeight(lootDescText, narrowBaseWidthAndX[3].x);
            _growthExtra = MeasureNarrowGrowthExtra();
            narrowGrowthRecomposed = true;
        }
        else if (true == narrowGrowthRecomposed)
        {
            // 좁은 화면에서 접어 둔 증가량 줄을 기준 화면 값(줄바꿈 없음·원래 폭·원래 위치)으로 되돌린다. 기준 화면에서만 연 경우는 오지 않는다.
            narrowGrowthRecomposed = false;
            for (int i = 0; null != lootGrowthChangeRowTexts && i < lootGrowthChangeRowTexts.Length && i < narrowBaseRowWidth.Length; i++)
            {
                if (null != lootGrowthChangeRowTexts[i])
                    SetRowLayout(lootGrowthChangeRowTexts[i], narrowBaseRowWidth[i], narrowBaseRowWrap[i], narrowBaseRowLineSpacing[i]);
            }
            ComposeGrowthTexts(revealLocManager);
        }

        // 띠는 위아래로 같은 양(짝수: 맨 위·아래 조각의 중심이 정수 픽셀에 남도록)만큼 늘린다.
        float _grow = 0f;
        if (0f < _nameExtra + _descExtra + _growthExtra)
        {
            _grow = Mathf.Ceil(((_nameExtra + _descExtra + _growthExtra) * 0.5f) / 2f) * 2f;
        }

        if (_grow == narrowAppliedGrow && _nameExtra == narrowAppliedNameExtra && _descExtra == narrowAppliedDescExtra
            && _growthExtra == narrowAppliedGrowthExtra)
            return;

        narrowAppliedGrow = _grow;
        narrowAppliedNameExtra = _nameExtra;
        narrowAppliedDescExtra = _descExtra;
        narrowAppliedGrowthExtra = _growthExtra;

        SetHeight(bgRoot, narrowBaseBgHeight + (2f * _grow));
        if (null != sliceBgRoot)
        {
            SetHeight(sliceBgRoot, narrowBaseSliceBgHeight + (2f * _grow));
        }

        if (null != narrowTopStrip && null != narrowBottomStrip && narrowTopStrip != narrowBottomStrip)
        {
            SetHeightAndY(narrowTopStrip, narrowBaseTopStrip.x + _grow, narrowBaseTopStrip.y + (_grow * 0.5f));
            SetHeightAndY(narrowBottomStrip, narrowBaseBottomStrip.x + _grow, narrowBaseBottomStrip.y - (_grow * 0.5f));
        }

        for (int i = 0; i < narrowMaskRects.Length; i++)
        {
            if (null != narrowMaskRects[i])
                SetHeightAndY(narrowMaskRects[i], narrowBaseMaskHeightAndY[i].x + (2f * _grow), narrowBaseMaskHeightAndY[i].y);
        }

        // 이름 위끝은 띠 위끝과 함께 _grow만큼 올라가고, 설명은 이름 아래끝에 붙어 내려오며, 성장 줄은 띠 아래끝과 함께 내려간다.
        SetHeightAndY(lootNameText.rectTransform, narrowBaseName.x + _nameExtra, narrowBaseName.y + _grow - (_nameExtra * 0.5f));
        SetHeightAndY(lootDescText.rectTransform, narrowBaseDesc.x + _descExtra, narrowBaseDesc.y + _grow - _nameExtra - (_descExtra * 0.5f));

        // 성장 묶음은 띠 아래끝과 함께 내려가되, 접혀 아래로 늘어난 줄(_growthExtra)만큼 위로 올려 띠 아래 여백을 지킨다.
        // 마스크는 가운데 기준이라 자식(성장 줄·증가량 묶음)이 함께 올라가고, 늘어난 줄이 잘리지 않게 위아래로 _growthExtra씩 넓힌다
        // (위로 넓힌 자리에는 그릴 것이 없다).
        RectTransform _growthMask = null != lootGrowthText ? lootGrowthText.rectTransform.parent as RectTransform : null;
        if (null != _growthMask)
        {
            SetHeightAndY(_growthMask, narrowBaseGrowthMaskHeight + (2f * _growthExtra), narrowBaseGrowthMaskY - _grow + _growthExtra);
        }

        lootNameText.ForceMeshUpdate(true);
        lootDescText.ForceMeshUpdate(true);
    }

    // 좁은 화면에서 성장 줄이 원래 두 칸(위·아래 기준선)보다 아래로 늘어난 높이(px). 지금 폭으로 다시 조립해 잰다.
    // 평소 상태에서 미리보기가 가능하면 키를 누를 때 띠가 출렁이지 않도록 미리보기 줄도 미리 조립해(알파 0 쪽) 큰 쪽에 맞춘다.
    private float MeasureNarrowGrowthExtra()
    {
        if (GrowthDisplayState.Hidden == growthState || null == revealLocManager || null == lootGrowthText
            || false == lootGrowthText.gameObject.activeSelf)
            return 0f;

        switch (growthState)
        {
            case GrowthDisplayState.Normal:
            case GrowthDisplayState.Preview:
                ComposeNormalText(revealLocManager, true);
                float _extra = GetNormalTextExtra();
                if (true == hasPreviewRows)
                {
                    ComposeChangeTexts(previewRows, true, revealLocManager);
                    _extra = Mathf.Max(_extra, narrowGrowthChangeExtra);
                }
                return _extra;
            case GrowthDisplayState.Max:
                ComposeNormalText(revealLocManager, false);
                return GetNormalTextExtra();
            case GrowthDisplayState.JustGrown:
                ComposeChangeTexts(justGrownRows, false, revealLocManager);
                return narrowGrowthChangeExtra;
        }

        return 0f;
    }

    // 평소·최대 성장 줄(줄바꿈 칸)이 아래 기준선(growthChangeBottomRowY)보다 내려간 양
    private float GetNormalTextExtra()
    {
        float _lastBaselineY = lootGrowthText.rectTransform.anchoredPosition.y - GetWrapDrop(lootGrowthText);
        return Mathf.Max(0f, growthChangeBottomRowY - _lastBaselineY);
    }

    private void CacheNarrowHeightBase()
    {
        hasNarrowHeightBase = true;
        narrowBaseBgHeight = bgRoot.sizeDelta.y;
        narrowBaseSliceBgHeight = null != sliceBgRoot ? sliceBgRoot.sizeDelta.y : 0f;

        if (null != sliceBgRoot)
        {
            for (int i = 0; i < sliceBgRoot.childCount; i++)
            {
                RectTransform _rt = sliceBgRoot.GetChild(i) as RectTransform;
                if (null == _rt || false == _rt.name.StartsWith("BG_", StringComparison.Ordinal))
                    continue;

                if (null == narrowTopStrip || _rt.anchoredPosition.y > narrowTopStrip.anchoredPosition.y)
                    narrowTopStrip = _rt;
                if (null == narrowBottomStrip || _rt.anchoredPosition.y < narrowBottomStrip.anchoredPosition.y)
                    narrowBottomStrip = _rt;
            }
        }

        if (null != narrowTopStrip)
            narrowBaseTopStrip = new Vector2(narrowTopStrip.sizeDelta.y, narrowTopStrip.anchoredPosition.y);
        if (null != narrowBottomStrip)
            narrowBaseBottomStrip = new Vector2(narrowBottomStrip.sizeDelta.y, narrowBottomStrip.anchoredPosition.y);

        narrowMaskRects = new RectTransform[] { nameMaskRoot, descMaskRoot != nameMaskRoot ? descMaskRoot : null };
        narrowBaseMaskHeightAndY = new Vector2[narrowMaskRects.Length];
        for (int i = 0; i < narrowMaskRects.Length; i++)
        {
            if (null != narrowMaskRects[i])
                narrowBaseMaskHeightAndY[i] = new Vector2(narrowMaskRects[i].sizeDelta.y, narrowMaskRects[i].anchoredPosition.y);
        }

        narrowBaseName = new Vector2(lootNameText.rectTransform.sizeDelta.y, lootNameText.rectTransform.anchoredPosition.y);
        narrowBaseDesc = new Vector2(lootDescText.rectTransform.sizeDelta.y, lootDescText.rectTransform.anchoredPosition.y);

        RectTransform _growthMask = null != lootGrowthText ? lootGrowthText.rectTransform.parent as RectTransform : null;
        narrowBaseGrowthMaskY = null != _growthMask ? _growthMask.anchoredPosition.y : 0f;
        narrowBaseGrowthMaskHeight = null != _growthMask ? _growthMask.sizeDelta.y : 0f;
    }

    // 줄인 폭에서 늘어난 줄 수 × 줄 간격(px). 가운데 피벗 칸이 정수 픽셀에 남도록 짝수로 올린다.
    // TMP의 선호 높이(GetPreferredValues)는 이 글꼴들에서 줄 수와 맞지 않아(이름 1줄·2줄 모두 같은 값) 실제 줄 배치로 센다.
    // 원래 폭으로 한 번 배치해 줄 수를 세고 줄인 폭으로 되돌린다(좁은 화면에서만 불린다).
    private static float GetNarrowExtraHeight(TMP_Text _text, float _baseWidth)
    {
        if (string.IsNullOrEmpty(_text.text))
            return 0f;

        RectTransform _rect = _text.rectTransform;
        Vector2 _narrowSize = _rect.sizeDelta;

        _rect.sizeDelta = new Vector2(_baseWidth, _narrowSize.y);
        _text.ForceMeshUpdate(true);
        int _baseLines = _text.textInfo.lineCount;

        _rect.sizeDelta = _narrowSize;
        _text.ForceMeshUpdate(true);
        TMP_TextInfo _info = _text.textInfo;
        int _narrowLines = _info.lineCount;

        if (_narrowLines <= _baseLines || 2 > _narrowLines)
            return 0f;

        float _lineStep = _info.lineInfo[0].baseline - _info.lineInfo[1].baseline;
        float _extra = (_narrowLines - _baseLines) * _lineStep;
        if (0.5f >= _extra)
            return 0f;

        return Mathf.Ceil(_extra / 2f) * 2f;
    }

    private static void SetHeight(RectTransform _rect, float _height)
    {
        Vector2 _size = _rect.sizeDelta;
        if (_size.y == _height)
            return;

        _size.y = _height;
        _rect.sizeDelta = _size;
    }

    private static void SetHeightAndY(RectTransform _rect, float _height, float _y)
    {
        SetHeight(_rect, _height);
        Vector2 _position = _rect.anchoredPosition;
        if (_position.y == _y)
            return;

        _position.y = _y;
        _rect.anchoredPosition = _position;
    }

    private void CacheNarrowBase()
    {
        hasNarrowBase = true;
        narrowBaseBgX = bgRoot.anchoredPosition.x;

        RectTransform _growthMask = null != lootGrowthText ? lootGrowthText.rectTransform.parent as RectTransform : null;
        narrowWidthRects = new RectTransform[]
        {
            nameMaskRoot,
            descMaskRoot != nameMaskRoot ? descMaskRoot : null,
            null != lootNameText ? lootNameText.rectTransform : null,
            null != lootDescText ? lootDescText.rectTransform : null,
            _growthMask,
            null != lootGrowthText ? lootGrowthText.rectTransform : null,
            lootGrowthChangeRoot,
        };

        narrowBaseWidthAndX = new Vector2[narrowWidthRects.Length];
        for (int i = 0; i < narrowWidthRects.Length; i++)
        {
            RectTransform _rect = narrowWidthRects[i];
            if (null != _rect)
                narrowBaseWidthAndX[i] = new Vector2(_rect.sizeDelta.x, _rect.anchoredPosition.x);
        }

        int _rowCount = null != lootGrowthChangeRowTexts ? lootGrowthChangeRowTexts.Length : 0;
        narrowBaseRowWidth = new float[_rowCount];
        narrowBaseRowWrap = new TextWrappingModes[_rowCount];
        narrowBaseRowLineSpacing = new float[_rowCount];
        for (int i = 0; i < _rowCount; i++)
        {
            TMP_Text _rowText = lootGrowthChangeRowTexts[i];
            if (null == _rowText)
                continue;

            narrowBaseRowWidth[i] = _rowText.rectTransform.sizeDelta.x;
            narrowBaseRowWrap[i] = _rowText.textWrappingMode;
            narrowBaseRowLineSpacing[i] = _rowText.lineSpacing;
        }
    }

    private void ApplyNarrowLayout(float _shift, float _cut)
    {
        if (_shift == narrowAppliedShift && _cut == narrowAppliedCut)
            return;

        Vector2 _bgPosition = bgRoot.anchoredPosition;
        _bgPosition.x = narrowBaseBgX + _shift;
        bgRoot.anchoredPosition = _bgPosition;

        bool _cutChanged = _cut != narrowAppliedCut;
        for (int i = 0; true == _cutChanged && i < narrowWidthRects.Length; i++)
        {
            RectTransform _rect = narrowWidthRects[i];
            if (null == _rect)
                continue;

            Vector2 _size = _rect.sizeDelta;
            _size.x = narrowBaseWidthAndX[i].x - _cut;
            _rect.sizeDelta = _size;

            // 글자는 왼쪽 정렬이므로 왼쪽 끝을 지킨다. 피벗이 0(왼쪽)인 칸은 X가 그대로이고(슬라이드 연출의 도착 X도 그대로),
            // 가운데 피벗인 마스크 칸만 줄어든 폭의 절반만큼 X를 옮긴다.
            if (0f != _rect.pivot.x)
            {
                Vector2 _position = _rect.anchoredPosition;
                _position.x = narrowBaseWidthAndX[i].y - (_cut * _rect.pivot.x);
                _rect.anchoredPosition = _position;
            }
        }

        narrowAppliedShift = _shift;
        narrowAppliedCut = _cut;
    }

    public void Hide()
    {
        if (null != auraEffect)
        {
            auraEffect.Stop();
        }

        if (null != revealGlow)
        {
            revealGlow.Stop();
        }

        if (false == isShowing)
        {
            // 이미 닫혀있어도 호출자(UIView_ScreenModal)가 OnHideCompleted를 기다리고 있을 수 있으므로
            // 즉시 완료로 처리해 알려준다.
            OnHideCompleted?.Invoke();
            return;
        }

        // 이미 닫히는 중이면 진행 중인 페이드를 그대로 둔다. 그 페이드의 완료 콜백이 OnHideCompleted를 보내므로
        // 호출자(UIView_ScreenModal)의 대기 카운트도 정상적으로 풀린다.
        if (true == isHiding)
        {
            return;
        }

        isHiding = true;
        KillGrowthFade();
        StopGrowthReveals();
        Sound.PlayUI(SoundID.ResultUIClose);

        if (null != revealCoroutine)
        {
            StopCoroutine(revealCoroutine);
            revealCoroutine = null;
        }

        if (null != contentCanvasGroup)
        {
            contentCanvasGroup.DOKill();
            contentCanvasGroup.DOFade(0f, hideContentFadeDuration)
                .SetEase(Ease.OutQuad)
                .SetUpdate(true);
        }

        if (0 < sliceRects.Length)
        {
            StartSliceBgClose();
            return;
        }

        if (null != rootCanvasGroup)
        {
            rootCanvasGroup.DOKill();
            rootCanvasGroup.DOFade(0f, 0.25f).SetUpdate(true).OnComplete(cachedOnHideFadeComplete);
        }
        else
        {
            isShowing = false;
            isHiding = false;
            gameObject.SetActive(false);
            OnHideCompleted?.Invoke();
        }
    }

    private void OnHideFadeComplete()
    {
        bgAnimTween = null;

        // 닫힘 중 다시 Show가 불렸으면 비활성화하지 않는다
        if (true == isHiding)
        {
            isShowing = false;
            isHiding = false;
            gameObject.SetActive(false);
            OnHideCompleted?.Invoke();
        }
    }

    private void ResetState()
    {
        if (null != auraEffect)
        {
            auraEffect.Stop();
        }

        if (null != revealGlow)
        {
            revealGlow.Stop();
        }

        if (null != bgAnimTween && true == bgAnimTween.IsActive())
        {
            bgAnimTween.Kill();
            bgAnimTween = null;
        }

        if (null != rootCanvasGroup)
        {
            rootCanvasGroup.DOKill();
            rootCanvasGroup.alpha = 1f;
        }

        if (null != contentCanvasGroup)
        {
            contentCanvasGroup.DOKill();
            contentCanvasGroup.alpha = 1f;
        }

        PrepareSliceBgOpenState();

        if (null != pillarRect)
        {
            pillarRect.DOKill();
            pillarRect.anchoredPosition = new Vector2(pillarRect.anchoredPosition.x, GetPillarStartY());
            
            if (null != particlesRoot)
            {
                particlesRoot.anchoredPosition = pillarRect.anchoredPosition;
                particlesVelocity = Vector2.zero;
            }
        }

        if (null != lootItemRect)
        {
            lootItemRect.DOKill(); // 부유 및 스케일 모션 강제 정지
            lootItemRect.localScale = Vector3.zero;
            lootItemRect.anchoredPosition = new Vector2(lootInitialX + lootBaseOffset.x, lootInitialY + lootBaseOffset.y);
            lootItemRect.gameObject.SetActive(false);
        }

        if (null != lootNameText)
        {
            lootNameText.rectTransform.DOKill();
            lootNameText.rectTransform.anchoredPosition =
                new Vector2(nameSlideFromX, lootNameText.rectTransform.anchoredPosition.y);
            lootNameText.ForceMeshUpdate(true);
        }
        if (null != lootDescText)
        {
            lootDescText.rectTransform.DOKill();
            lootDescText.rectTransform.anchoredPosition =
                new Vector2(descSlideFromX, lootDescText.rectTransform.anchoredPosition.y);
            lootDescText.ForceMeshUpdate(true);
        }

        if (null != lootGrowthText)
        {
            lootGrowthText.rectTransform.DOKill();
            lootGrowthText.rectTransform.anchoredPosition =
                new Vector2(descSlideFromX, lootGrowthText.rectTransform.anchoredPosition.y);
        }

        if (null != lootGrowthChangeRoot)
        {
            lootGrowthChangeRoot.DOKill();
            lootGrowthChangeRoot.anchoredPosition =
                new Vector2(descSlideFromX, lootGrowthChangeRoot.anchoredPosition.y);
        }

        // 페이드가 진행 중이었으면 멈추고, 지금 상태에 맞는 쪽만 보이게 알파를 되돌린다
        KillGrowthFade();
        ApplyGrowthGroupAlpha();
    }

    private IEnumerator PlayRevealSequence()
    {
        if (null != rootCanvasGroup)
        {
            rootCanvasGroup.DOKill();
            rootCanvasGroup.alpha = 1f;
        }

        StartSliceBgOpen();

        if (null != cachedHalfBgOpenDelay)
        {
            yield return cachedHalfBgOpenDelay;
        }

        if (0f < pillarStartDelay && null != cachedPillarDelay)
        {
            yield return cachedPillarDelay;
        }

        // 기둥 상승과 텍스트 슬라이드를 동시에 시작
        StartCoroutine(PlayTextSlide());
        yield return StartCoroutine(PlayPillarReveal());

        if (0f < lootStartDelay && null != cachedLootDelay)
        {
            yield return cachedLootDelay;
        }

        PlayVFX();
        yield return StartCoroutine(PlayLootPop());

        OnRevealCompleted?.Invoke();
    }

    private void CacheSliceBGPieces()
    {
        sliceRects = Array.Empty<RectTransform>();
        sliceGraphics = Array.Empty<Graphic>();
        sliceOpenDelays = Array.Empty<float>();
        sliceCloseDelays = Array.Empty<float>();
        sliceCloseStartWidths = Array.Empty<float>();

        if (null == sliceBgRoot)
            return;

        int _childCount = sliceBgRoot.childCount;
        List<RectTransform> _rects = new List<RectTransform>(0 < _childCount ? _childCount : Mathf.Max(1, sliceCount));
        List<Graphic> _graphics = new List<Graphic>(0 < _childCount ? _childCount : Mathf.Max(1, sliceCount));

        for (int i = 0; i < _childCount; i++)
        {
            RectTransform _rt = sliceBgRoot.GetChild(i) as RectTransform;
            if (null == _rt || false == _rt.name.StartsWith("BG_", StringComparison.Ordinal))
                continue;

            Graphic _g = _rt.GetComponent<Graphic>();
            if (null == _g)
                continue;

            _rects.Add(_rt);
            _graphics.Add(_g);
        }

        if (0 == _rects.Count)
        {
            int _count = Mathf.Max(1, sliceCount);
            float _totalHeight = 0f < sliceBgRoot.rect.height ? sliceBgRoot.rect.height : sliceBgRoot.sizeDelta.y;
            if (0f >= _totalHeight)
                _totalHeight = 144f;

            float _stripHeight = _totalHeight / _count;

            for (int i = 0; i < _count; i++)
            {
                GameObject _go = new GameObject("BG_" + (_count - 1 - i), typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                _go.layer = sliceBgRoot.gameObject.layer;
                RectTransform _rt = (RectTransform)_go.transform;
                _rt.SetParent(sliceBgRoot, false);
                _rt.anchorMin = new Vector2(0.5f, 0.5f);
                _rt.anchorMax = new Vector2(0.5f, 0.5f);
                _rt.pivot = new Vector2(0.5f, 0.5f);
                float _y = ((_count - 1) * 0.5f - i) * _stripHeight;
                _rt.anchoredPosition = new Vector2(0f, _y);
                _rt.sizeDelta = new Vector2(bgTargetWidth, _stripHeight);

                Image _img = _go.GetComponent<Image>();
                _img.color = new Color(0f, 0f, 0f, bgTargetAlpha);
                _img.raycastTarget = false;

                _rects.Add(_rt);
                _graphics.Add(_img);
            }
        }

        // Y 내림차순(위 -> 아래) 정렬
        for (int i = 0; i < _rects.Count - 1; i++)
        {
            for (int j = i + 1; j < _rects.Count; j++)
            {
                if (_rects[j].anchoredPosition.y > _rects[i].anchoredPosition.y)
                {
                    RectTransform _tmpR = _rects[i];
                    _rects[i] = _rects[j];
                    _rects[j] = _tmpR;

                    Graphic _tmpG = _graphics[i];
                    _graphics[i] = _graphics[j];
                    _graphics[j] = _tmpG;
                }
            }
        }

        int _finalCount = _rects.Count;
        sliceRects = _rects.ToArray();
        sliceGraphics = _graphics.ToArray();
        sliceOpenDelays = new float[_finalCount];
        sliceCloseDelays = new float[_finalCount];
        sliceCloseStartWidths = new float[_finalCount];

        if (0 == _finalCount)
            return;

        float _mid = (_finalCount - 1) * 0.5f;
        int _maxDist = 0;

        for (int i = 0; i < _finalCount; i++)
        {
            int _dist = Mathf.FloorToInt(Mathf.Abs(i - _mid));
            if (_dist > _maxDist)
                _maxDist = _dist;
        }

        for (int i = 0; i < _finalCount; i++)
        {
            int _dist = Mathf.FloorToInt(Mathf.Abs(i - _mid));
            sliceOpenDelays[i] = _dist * bgPieceOpenDelay;
            sliceCloseDelays[i] = (_maxDist - _dist) * bgPieceOpenDelay;
        }

        totalBgProductionDuration = bgOpenDuration + _maxDist * bgPieceOpenDelay;
    }

    private void PrepareSliceBgOpenState()
    {
        for (int i = 0; i < sliceRects.Length; i++)
        {
            if (null != sliceRects[i])
            {
                sliceRects[i].SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 0f);
            }

            if (null != sliceGraphics[i])
            {
                Color _c = sliceGraphics[i].color;
                _c.a = 0f;
                sliceGraphics[i].color = _c;
            }
        }
    }

    private void StartSliceBgOpen()
    {
        if (0 == sliceRects.Length)
            return;

        if (null != bgAnimTween && true == bgAnimTween.IsActive())
        {
            bgAnimTween.Kill();
        }

        isClosingBg = false;
        bgAnimTime = 0f;
        PrepareSliceBgOpenState();

        bgAnimTween = DOTween.To(cachedGetBgAnimTime, cachedSetBgAnimTime, totalBgProductionDuration, totalBgProductionDuration)
            .SetEase(Ease.Linear)
            .SetUpdate(true)
            .SetLink(gameObject);
    }

    private void StartSliceBgClose()
    {
        if (null != bgAnimTween && true == bgAnimTween.IsActive())
        {
            bgAnimTween.Kill();
        }

        isClosingBg = true;
        bgAnimTime = 0f;

        sliceCloseStartAlpha = 0f < sliceGraphics.Length && null != sliceGraphics[0]
            ? sliceGraphics[0].color.a
            : bgTargetAlpha;

        for (int i = 0; i < sliceRects.Length; i++)
        {
            sliceCloseStartWidths[i] = null != sliceRects[i] ? sliceRects[i].rect.width : 0f;
        }

        bgAnimTween = DOTween.To(cachedGetBgAnimTime, cachedSetBgAnimTime, totalBgProductionDuration, totalBgProductionDuration)
            .SetEase(Ease.Linear)
            .SetUpdate(true)
            .SetLink(gameObject)
            .OnComplete(cachedOnHideFadeComplete);
    }

    private float GetBgAnimTime()
    {
        return bgAnimTime;
    }

    private void SetBgAnimTime(float _time)
    {
        bgAnimTime = _time;
        float _dur = Mathf.Max(0.001f, bgOpenDuration);
        float _alphaT = Mathf.Clamp01(_time / _dur);

        if (false == isClosingBg)
        {
            float _alpha = bgTargetAlpha * _alphaT;

            for (int i = 0; i < sliceRects.Length; i++)
            {
                float _localT = Mathf.Clamp01((_time - sliceOpenDelays[i]) / _dur);
                float _eased = DOVirtual.EasedValue(0f, 1f, _localT, bgOpenEase);

                if (null != sliceRects[i])
                {
                    sliceRects[i].SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, bgTargetWidth * _eased);
                }

                if (null != sliceGraphics[i])
                {
                    Color _c = sliceGraphics[i].color;
                    _c.a = _alpha;
                    sliceGraphics[i].color = _c;
                }
            }
            return;
        }

        float _closeAlpha = sliceCloseStartAlpha * (1f - _alphaT);

        for (int i = 0; i < sliceRects.Length; i++)
        {
            float _localT = Mathf.Clamp01((_time - sliceCloseDelays[i]) / _dur);
            float _eased = 1f - DOVirtual.EasedValue(0f, 1f, _localT, bgCloseEase);

            if (null != sliceRects[i])
            {
                sliceRects[i].SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, sliceCloseStartWidths[i] * _eased);
            }

            if (null != sliceGraphics[i])
            {
                Color _c = sliceGraphics[i].color;
                _c.a = _closeAlpha;
                sliceGraphics[i].color = _c;
            }
        }
    }

    // 기둥은 띠(마스크) 아래끝 바로 밖에서 출발해 올라온다. 좁은 화면에서 줄이 늘어 띠를 위아래로 _grow만큼 키웠으면
    // 아래끝도 그만큼 내려가므로 출발점도 같이 내린다. 그러지 않으면 출발 순간 기둥 윗부분이 띠 안에 이미 보인다.
    // 기준 화면(늘린 양 0)에서는 원래 출발점 그대로다. 도착점·이동 시간은 그대로다.
    private float GetPillarStartY()
    {
        return pillarStartY - narrowAppliedGrow;
    }

    private IEnumerator PlayPillarReveal()
    {
        if (null == pillarRect)
            yield break;

        Sound.PlayUI(SoundID.LootUIShelfUp);
        pillarRect.anchoredPosition = new Vector2(pillarRect.anchoredPosition.x, GetPillarStartY());

        Sequence _pillarSeq = DOTween.Sequence();
        _pillarSeq.Append(
            pillarRect.DOAnchorPosY(pillarTargetY, pillarMoveDuration).SetEase(pillarMoveEase)
        );

        yield return _pillarSeq.WaitForCompletion();
    }

    private void PlayVFX()
    {
        if (null != vfxComponent && false == string.IsNullOrEmpty(vfxTag))
        {
            Vector3 _pos = null != effectSpawnPoint ? effectSpawnPoint.position : transform.position;
            Sound.PlayUI(SoundID.LootUIShiny);
            vfxComponent.Play(new VFXPlaySettings(vfxTag, _pos, Quaternion.identity));
        }

        if (null != revealGlow)
        {
            bool _bHasColor = TryGetGrowthAuraColor(out Color _auraColor);
            revealGlow.Play(_auraColor, _bHasColor);
        }
        else if (null != auraEffect)
        {
            ApplyGrowthAuraColors();
            auraEffect.Play();
        }
    }

    // 성장 단계(1~3)의 아우라 색(선형 HDR). 단계가 없으면 false(기둥 빛이 기본 금색을 쓴다).
    private bool TryGetGrowthAuraColor(out Color _color)
    {
        _color = default;
        int _tier = null != growthTierGetter ? growthTierGetter(revealLootType) : 0;
        return 0 < _tier && null != growthVisualData && true == growthVisualData.TryGetAuraColor(_tier, out _color);
    }

    // 성장 단계(1~3)가 있으면 그 단계 색으로 상세보기 아우라를 칠하고, 없으면 아우라 기본색으로 되돌린다.
    private void ApplyGrowthAuraColors()
    {
        int _tier = null != growthTierGetter ? growthTierGetter(revealLootType) : 0;

        if (0 < _tier && null != growthVisualData && true == growthVisualData.TryGetAuraColor(_tier, out Color _tierColor))
        {
            Color _core = Color.Lerp(_tierColor, new Color(2f, 2f, 2f, 1f), 0.45f);
            _core *= 1.6f;
            Color _outer = _tierColor * 0.55f;
            _core.a = 1f;
            _outer.a = 1f;
            _tierColor.a = 1f;
            auraEffect.SetColors(_core, _tierColor, _outer);
        }
        else
        {
            auraEffect.ResetColors();
        }
    }

    // 3단계 ─ 전리품 이미지 뽀잉 등장
    private IEnumerator PlayLootPop()
    {
        if (null == lootItemRect)
            yield break;

        lootItemRect.gameObject.SetActive(true);
        lootItemRect.localScale = Vector3.zero;

        Sequence _popSeq = DOTween.Sequence();
        _popSeq.Append(lootItemRect.DOScale(lootPopOvershoot, lootPopDuration * 0.6f).SetEase(lootPopEase));
        _popSeq.Append(lootItemRect.DOScale(Vector3.one, lootPopDuration * 0.4f).SetEase(Ease.OutQuad));
        
        // 등장 뒤에는 떠다니지 않고 기둥 위에 그대로 서 있는다(밑둥이 윗판 중앙에 고정).
        yield return _popSeq.WaitForCompletion();
    }

    // 4단계 ─ 이름/설명 텍스트 마스킹 슬라이드
    private IEnumerator PlayTextSlide()
    {
        // 이름 텍스트 슬라이드
        if (null != lootNameText)
        {
            RectTransform _nameRT = lootNameText.rectTransform;
            _nameRT.anchoredPosition = new Vector2(nameSlideFromX, _nameRT.anchoredPosition.y);
            _nameRT.DOAnchorPosX(0f, nameSlideDuration).SetEase(nameSlideEase);
        }

        yield return cachedDescSlideDelay;

        // 설명 텍스트 슬라이드
        if (null != lootDescText)
        {
            RectTransform _descRT = lootDescText.rectTransform;
            _descRT.anchoredPosition = new Vector2(descSlideFromX, _descRT.anchoredPosition.y);
            _descRT.DOAnchorPosX(0f, descSlideDuration).SetEase(descSlideEase);
        }

        // 성장 줄은 설명 슬라이드가 끝나갈 즈음 뒤따라 들어온다. 평소/최대 줄과 증가량 묶음을 함께 밀어 넣어
        // 나중에 교차 페이드로 바뀌어도 둘 다 제자리에 있게 한다(안 보이는 쪽은 알파 0).
        if (null != lootGrowthText && true == lootGrowthText.gameObject.activeSelf)
        {
            RectTransform _growthRT = lootGrowthText.rectTransform;
            _growthRT.anchoredPosition = new Vector2(descSlideFromX, _growthRT.anchoredPosition.y);
            _growthRT.DOAnchorPosX(0f, descSlideDuration).SetEase(descSlideEase).SetDelay(descSlideDelay);
        }

        if (null != lootGrowthChangeRoot && true == lootGrowthChangeRoot.gameObject.activeSelf)
        {
            lootGrowthChangeRoot.anchoredPosition = new Vector2(descSlideFromX, lootGrowthChangeRoot.anchoredPosition.y);
            lootGrowthChangeRoot.DOAnchorPosX(0f, descSlideDuration).SetEase(descSlideEase).SetDelay(descSlideDelay);
        }

        yield return cachedTextSlideEndDelay;
    }

    // ─── 로컬라이징 ───────────────────────────────────────────────────────────

    private void SetLocalizedTexts(LootType _lootType, LocalizationManager _locManager)
    {
        revealLocManager = _locManager;
        ClearGrowthState();

        if (null == _locManager)
            return;

        string _nameKey = GetNameKey(_lootType, GetRevealTier(_lootType));

        if (null != lootNameText)
        {
            lootNameText.text = _locManager.GetText(_nameKey);
            lootNameText.ForceMeshUpdate(true);
        }

        SetDescText(_lootType, _locManager);
        SetGrowthText(_lootType, _locManager);
    }

    // 설명에 든 {key:액션명} 토큰은 지금 장치·바인딩의 키 아이콘으로 바꿔 넣는다.
    private void SetDescText(LootType _lootType, LocalizationManager _locManager)
    {
        if (null == lootDescText || null == _locManager)
            return;

        string _desc = _locManager.GetText(GetDescKey(_lootType, GetRevealTier(_lootType)));
        lootDescText.text = TMPKeyIconFormatter.Format(_desc, inputManager, keyIconDatabase, keyIconBuilder);
        lootDescText.ForceMeshUpdate(true);
    }

    // 이름·설명을 고를 성장 단계. 아직 얻지 않았거나(0) 정보가 연결되지 않았으면 첫 단계(씨앗) 문구를 쓴다.
    private int GetRevealTier(LootType _lootType)
    {
        int _tier = null != growthTierGetter ? growthTierGetter(_lootType) : 0;
        return Mathf.Clamp(_tier, 1, 3);
    }

    // 설명 아래 성장 줄. 정보가 없으면 줄 자체를 숨긴다. 상태는 Show 때 한 번 정한다.
    //  - 평소: "[꽃] N 에서 성장" (+ 미리보기 원천이 연결돼 있으면 키 안내)
    //  - 최대: "최대 성장"
    //  - 방금 성장: 성장 후 첫 열람. 본 단계 → 현재 단계 증가량 (이번 열람 동안 유지)
    private void SetGrowthText(LootType _lootType, LocalizationManager _locManager)
    {
        if (null == lootGrowthText)
            return;

        int _tier = null != growthTierGetter ? growthTierGetter(_lootType) : 0;

        if (0 >= _tier || null == growthNextLevelGetter)
        {
            lootGrowthText.gameObject.SetActive(false);
            SetGrowthChangeActive(false);
            return;
        }

        growthNextLevel = growthNextLevelGetter(_lootType);
        DecideGrowthState(_lootType, _tier);

        lootGrowthText.gameObject.SetActive(true);
        SetGrowthChangeActive(true);
        ComposeGrowthTexts(_locManager);
    }

    // 본 단계와 현재 단계, 다음 성장 데이터로 성장 줄 상태를 정한다. 본 단계는 여기서 현재 단계로 기록한다.
    private void DecideGrowthState(LootType _lootType, int _tier)
    {
        bool _bSeenConnected = null != growthSeenGetter && null != growthSeenSetter;
        int _seenTier = true == _bSeenConnected ? growthSeenGetter(_lootType) : _tier;

        if (true == _bSeenConnected)
        {
            if (1 <= _seenTier && _seenTier < _tier
                && null != growthVisualData
                && 0 < growthVisualData.GetChangeRows(_lootType, _seenTier, _tier, justGrownRows))
            {
                growthState = GrowthDisplayState.JustGrown;
            }

            // 처음 얻은 전리품(본 단계 0)도 방금 성장 없이 현재 단계로 기록한다.
            if (_seenTier != _tier)
            {
                growthSeenSetter(_lootType, _tier);
            }
        }

        if (GrowthDisplayState.JustGrown == growthState)
            return;

        if (0 >= growthNextLevel)
        {
            growthState = GrowthDisplayState.Max;
            return;
        }

        growthState = GrowthDisplayState.Normal;
        hasPreviewRows = FindPreviewRows(_lootType, _tier);
    }

    // 다음 성장(현재 → 다음 단계) 증가량을 찾는다. 용암처럼 꽃이 없으면 한 단계 건너뛴 전환(1 → 3)을 쓴다.
    // 미리보기 원천이 연결돼 있지 않으면 보여 줄 수 없으므로 찾지 않는다.
    private bool FindPreviewRows(LootType _lootType, int _tier)
    {
        previewRows.Clear();

        if (null == growthPreviewHeldGetter || null == growthVisualData)
            return false;

        for (int _next = _tier + 1; _next <= LootGrowthVisualData.MaxTier; _next++)
        {
            if (0 < growthVisualData.GetChangeRows(_lootType, _tier, _next, previewRows))
                return true;
        }

        return false;
    }

    private void ClearGrowthState()
    {
        KillGrowthFade();
        StopGrowthReveals();
        growthState = GrowthDisplayState.Hidden;
        growthNextLevel = 0;
        hasPreviewRows = false;
        justGrownRows.Clear();
        previewRows.Clear();

        // 지난 열람의 글자가 남지 않게 비운다(안 보이는 쪽도 알파 0일 뿐 그려지고 있다).
        if (null != lootGrowthText)
        {
            lootGrowthText.text = string.Empty;
        }

        if (null != lootGrowthChangeHeadText)
        {
            lootGrowthChangeHeadText.text = string.Empty;
        }

        for (int i = 0; null != lootGrowthChangeRowTexts && i < lootGrowthChangeRowTexts.Length; i++)
        {
            if (null != lootGrowthChangeRowTexts[i])
            {
                lootGrowthChangeRowTexts[i].text = string.Empty;
            }
        }
    }

    private void SetGrowthChangeActive(bool _bActive)
    {
        if (null != lootGrowthChangeRoot)
        {
            lootGrowthChangeRoot.gameObject.SetActive(_bActive);
        }
    }

    // 지금 상태로 보이는 쪽의 글자를 (다시) 조립한다. 상태가 정해질 때, 장치·바인딩이 바뀔 때만 부른다(매 프레임 금지).
    private void ComposeGrowthTexts(LocalizationManager _locManager)
    {
        if (null == _locManager)
            return;

        switch (growthState)
        {
            case GrowthDisplayState.Normal:
                ComposeNormalText(_locManager, true);
                break;
            case GrowthDisplayState.Max:
                ComposeNormalText(_locManager, false);
                break;
            case GrowthDisplayState.JustGrown:
                ComposeChangeTexts(justGrownRows, false, _locManager);
                break;
            case GrowthDisplayState.Preview:
                ComposeChangeTexts(previewRows, true, _locManager);
                break;
        }
    }

    private void RefreshGrowthTexts()
    {
        ComposeGrowthTexts(revealLocManager);
    }

    // 성장 조건(+ 키 안내) 또는 "[M 배지] 최대 성장". 키 안내는 미리보기가 가능한 평소 상태에서만 붙인다.
    private void ComposeNormalText(LocalizationManager _locManager, bool _bNormal)
    {
        if (null == lootGrowthText)
            return;

        if (false == _bNormal)
        {
            growthBuilder.Clear();
            growthBuilder.Append(GrowthMaxHeadTag);
            growthBuilder.Append(_locManager.GetText(GrowthMaxKey));
            lootGrowthText.text = growthBuilder.ToString();
            lootGrowthText.ForceMeshUpdate(true);
            return;
        }

        growthBuilder.Clear();
        growthBuilder.AppendFormat(_locManager.GetText(GrowthNextKey), FormatGrowthLevel(_locManager));

        if (true == hasPreviewRows)
        {
            growthBuilder.Append(GrowthHintGapTag);
            growthBuilder.Append(TMPKeyIconFormatter.Format(_locManager.GetText(GrowthPreviewHintKey), inputManager, keyIconDatabase, keyIconBuilder));
        }

        lootGrowthText.text = growthBuilder.ToString();
        lootGrowthText.ForceMeshUpdate(true);
    }

    private string FormatGrowthLevel(LocalizationManager _locManager) =>
        string.Format(_locManager.GetText(GrowthLevelKey), growthNextLevel + 1);

    // 증가량 묶음: 머리표(미리보기 = 표시 레벨 / 방금 성장 = UP 배지) + 최대 2줄.
    private void ComposeChangeTexts(List<LootGrowthVisualData.GrowthChangeRow> _rows, bool _bPreview, LocalizationManager _locManager)
    {
        int _rowCount = Mathf.Min(_rows.Count, null != lootGrowthChangeRowTexts ? lootGrowthChangeRowTexts.Length : 0);
        float _headWidth = true == _bPreview ? growthHeadWidthPreview : growthHeadWidthJustGrown;
        float _topY = 2 <= _rowCount ? growthChangeTopRowY : growthChangeSingleRowY;
        float _pushDown = 0f;
        float _lowestBaselineY = growthChangeBottomRowY;

        if (null != lootGrowthChangeHeadText)
        {
            if (true == _bPreview)
            {
                lootGrowthChangeHeadText.text = FormatGrowthLevel(_locManager);
            }
            else
            {
                lootGrowthChangeHeadText.text = GrowthSparkHeadTag;
            }

            RectTransform _headRT = lootGrowthChangeHeadText.rectTransform;
            _headRT.anchoredPosition = new Vector2(0f, _topY);
            lootGrowthChangeHeadText.ForceMeshUpdate(true);

            // 미리보기 머리표가 기본 칸보다 넓으면 줄 글자가 붙지 않게 칸을 넓힌다.
            if (true == _bPreview)
            {
                _headWidth = Mathf.Max(_headWidth, lootGrowthChangeHeadText.preferredWidth + growthHeadPaddingPreview);
            }
        }

        for (int i = 0; null != lootGrowthChangeRowTexts && i < lootGrowthChangeRowTexts.Length; i++)
        {
            TMP_Text _rowText = lootGrowthChangeRowTexts[i];

            if (null == _rowText)
                continue;

            if (_rowCount <= i)
            {
                _rowText.text = string.Empty;
                continue;
            }

            _rowText.text = BuildChangeRowText(_rows[i], _locManager);
            FitChangeRowToMask(i, _rowText, _headWidth);

            // 좁은 화면에서 윗줄이 두 줄로 접히면 아랫줄을 그만큼 내린다(기준 화면은 접히지 않아 _pushDown = 0, 원래 위치 그대로).
            float _rowY = 0 == i ? _topY : growthChangeBottomRowY - _pushDown;
            _rowText.rectTransform.anchoredPosition = new Vector2(_headWidth, _rowY);
            _rowText.ForceMeshUpdate(true);

            float _wrapDrop = GetWrapDrop(_rowText);
            _pushDown += _wrapDrop;
            _lowestBaselineY = Mathf.Min(_lowestBaselineY, _rowY - _wrapDrop);
        }

        // 증가량 묶음이 원래 두 칸(윗줄·아랫줄 기준선)보다 아래로 내려간 양. 좁은 화면 세로 맞춤(FitNarrowHeight)이 띠를 키울 때 쓴다.
        narrowGrowthChangeExtra = Mathf.Max(0f, growthChangeBottomRowY - _lowestBaselineY);
    }

    // 좁은 화면(글 칸을 줄인 화면)에서 줄 글자가 줄어든 증가량 묶음 오른쪽 끝(= 성장 마스크 끝)을 넘어 잘릴 때만,
    // 그 줄 폭을 묶음 안으로 줄이고 줄바꿈으로 받는다. 글자 크기·X는 그대로다. 잘리지 않으면(기준 화면 포함) 프리팹 원래 값(줄바꿈 없음)으로 둔다.
    private void FitChangeRowToMask(int _index, TMP_Text _rowText, float _headWidth)
    {
        if (null == narrowBaseRowWidth || _index >= narrowBaseRowWidth.Length)
            return;

        // 먼저 프리팹 원래 값(줄바꿈 없음)으로 둔다. 원래 값 그대로면 아무것도 쓰지 않는다.
        float _baseWidth = narrowBaseRowWidth[_index];
        TextWrappingModes _baseWrap = narrowBaseRowWrap[_index];
        float _baseLineSpacing = narrowBaseRowLineSpacing[_index];
        SetRowLayout(_rowText, _baseWidth, _baseWrap, _baseLineSpacing);

        if (0f >= narrowAppliedCut || null == lootGrowthChangeRoot)
            return;

        // 한 줄 폭은 색 태그를 뺀 실제 배치 폭으로 잰다(GetPreferredValues(string)은 태그까지 글자로 세어 훨씬 넓게 나온다).
        float _available = Mathf.Floor(lootGrowthChangeRoot.sizeDelta.x - _headWidth);
        if (_rowText.preferredWidth <= _available || 0f >= _available)
            return;

        SetRowLayout(_rowText, _available, TextWrappingModes.Normal, _baseLineSpacing);
        _rowText.ForceMeshUpdate(true);

        TMP_TextInfo _info = _rowText.textInfo;
        if (2 > _info.lineCount)
        {
            // 줄여도 한 줄로 들어가면(선호 폭이 실제 배치보다 조금 넓게 나온 경우) 원래 값으로 둔다.
            SetRowLayout(_rowText, _baseWidth, _baseWrap, _baseLineSpacing);
            return;
        }

        // 접힌 줄도 증가량 줄 사이 간격(윗줄·아랫줄 기준선 거리)과 같은 간격으로 놓는다. 글꼴 기본 줄 간격은 이보다 넓어
        // 그대로 두면 접힌 줄이 다음 줄에 붙어 보인다. 줄 간격(lineSpacing)은 em/100 단위라 글자 크기로 환산한다.
        float _pitch = growthChangeTopRowY - growthChangeBottomRowY;
        float _naturalStep = _info.lineInfo[0].baseline - _info.lineInfo[1].baseline;
        if (_naturalStep > _pitch && 0f < _rowText.fontSize)
        {
            SetRowLayout(_rowText, _available, TextWrappingModes.Normal, _baseLineSpacing + ((_pitch - _naturalStep) / (_rowText.fontSize * 0.01f)));
        }
    }

    private static void SetRowLayout(TMP_Text _rowText, float _width, TextWrappingModes _wrap, float _lineSpacing)
    {
        RectTransform _rect = _rowText.rectTransform;
        if (_rect.sizeDelta.x != _width)
        {
            _rect.sizeDelta = new Vector2(_width, _rect.sizeDelta.y);
        }

        if (_rowText.textWrappingMode != _wrap)
        {
            _rowText.textWrappingMode = _wrap;
        }

        if (_rowText.lineSpacing != _lineSpacing)
        {
            _rowText.lineSpacing = _lineSpacing;
        }
    }

    // 줄바꿈으로 늘어난 줄이 첫 줄 기준선보다 내려간 거리(정수 px). 한 줄이면 0. 실수 오차(0.01 미만)는 올림하지 않는다.
    private static float GetWrapDrop(TMP_Text _text)
    {
        TMP_TextInfo _info = _text.textInfo;
        if (null == _info || 2 > _info.lineCount)
            return 0f;

        return Mathf.Ceil(_info.lineInfo[0].baseline - _info.lineInfo[_info.lineCount - 1].baseline - 0.01f);
    }

    // 문구의 {0} = 이전 값, {1} = 새 값. 색·화살표·▲는 문구(현지화 JSON) 쪽에 있다. 수치는 2.5처럼 최소 자릿수로 쓴다.
    private string BuildChangeRowText(in LootGrowthVisualData.GrowthChangeRow _row, LocalizationManager _locManager)
    {
        string _format = _locManager.GetText(_row.locKey);
        if (NewGamePlusMode.IsActive && NGPlusLootText.IsDashChargesRow(_row.locKey)) _format = _locManager.GetText(NGPlusLootText.GetTeleportChargesKey());

        if (false == _row.hasValues)
            return _format;

        return string.Format(_format,
            _row.fromValue.ToString("0.##", CultureInfo.InvariantCulture),
            _row.toValue.ToString("0.##", CultureInfo.InvariantCulture));
    }

    // 평소 상태에서 인벤토리 키를 누르고 있는 동안만 미리보기. 홀드 값이 바뀐 프레임에만 교차 페이드를 시작한다.
    private void UpdateGrowthPreview()
    {
        if (null == growthPreviewHeldGetter || false == hasPreviewRows || false == isShowing || true == isHiding)
            return;

        bool _bPreview = GrowthDisplayState.Preview == growthState;

        if (false == _bPreview && GrowthDisplayState.Normal != growthState)
            return;

        if (growthPreviewHeldGetter() == _bPreview)
            return;

        StartGrowthFade(true == _bPreview ? GrowthDisplayState.Normal : GrowthDisplayState.Preview);
    }

    private CanvasGroup GetGrowthGroup(GrowthDisplayState _state)
    {
        return GrowthDisplayState.JustGrown == _state || GrowthDisplayState.Preview == _state
            ? lootGrowthChangeCanvasGroup
            : lootGrowthCanvasGroup;
    }

    // 지금 상태에 맞는 쪽만 알파 1, 나머지는 0
    private void ApplyGrowthGroupAlpha()
    {
        bool _bChangeVisible = GrowthDisplayState.JustGrown == growthState || GrowthDisplayState.Preview == growthState;

        if (null != lootGrowthCanvasGroup)
        {
            lootGrowthCanvasGroup.alpha = true == _bChangeVisible ? 0f : 1f;
        }

        if (null != lootGrowthChangeCanvasGroup)
        {
            lootGrowthChangeCanvasGroup.alpha = true == _bChangeVisible ? 1f : 0f;
        }
    }

    // 성장 TMP 4개의 글자별 등장 연출 참조를 1회 캐싱한다(없으면 null, 그 줄은 알파만 즉시 1).
    private void CacheGrowthAnimators()
    {
        growthNormalAnimator = null != lootGrowthText ? lootGrowthText.GetComponent<TMPInlineStyleAnimator>() : null;
        growthHeadAnimator = null != lootGrowthChangeHeadText ? lootGrowthChangeHeadText.GetComponent<TMPInlineStyleAnimator>() : null;

        int _rowCount = null != lootGrowthChangeRowTexts ? lootGrowthChangeRowTexts.Length : 0;
        growthRowAnimators = new TMPInlineStyleAnimator[_rowCount];

        for (int i = 0; i < _rowCount; i++)
        {
            growthRowAnimators[i] = null != lootGrowthChangeRowTexts[i] ? lootGrowthChangeRowTexts[i].GetComponent<TMPInlineStyleAnimator>() : null;
        }
    }

    // 들어오는 쪽에서 글자가 있는 TMP의 왼쪽부터 번지는 등장 연출을 시작한다. 글자는 이미 ForceMeshUpdate로 조립된 뒤여야 한다.
    private void PlayGrowthReveals(GrowthDisplayState _state)
    {
        if (GrowthDisplayState.Normal == _state)
        {
            PlayGrowthReveal(growthNormalAnimator, lootGrowthText);
            return;
        }

        if (GrowthDisplayState.Preview != _state)
            return;

        PlayGrowthReveal(growthHeadAnimator, lootGrowthChangeHeadText);

        for (int i = 0; null != growthRowAnimators && i < growthRowAnimators.Length; i++)
        {
            PlayGrowthReveal(growthRowAnimators[i], lootGrowthChangeRowTexts[i]);
        }
    }

    private void PlayGrowthReveal(TMPInlineStyleAnimator _animator, TMP_Text _text)
    {
        if (null == _animator || null == _text || 0 >= _text.text.Length)
            return;

        _animator.PlayRevealBounce();
    }

    private void StopGrowthReveals()
    {
        if (null != growthNormalAnimator)
        {
            growthNormalAnimator.StopRevealBounce(true);
        }

        if (null != growthHeadAnimator)
        {
            growthHeadAnimator.StopRevealBounce(true);
        }

        for (int i = 0; null != growthRowAnimators && i < growthRowAnimators.Length; i++)
        {
            if (null != growthRowAnimators[i])
            {
                growthRowAnimators[i].StopRevealBounce(true);
            }
        }
    }

    // 평소 ↔ 미리보기 전환. 새 줄 글자를 먼저 채우고 알파 1 + 글자별 등장 연출을 시작한 뒤, 이전 줄 알파만 1 → 0(growthFadeOutDuration)으로 트윈한다.
    private void StartGrowthFade(GrowthDisplayState _nextState)
    {
        CanvasGroup _outGroup = GetGrowthGroup(growthState);
        CanvasGroup _inGroup = GetGrowthGroup(_nextState);

        KillGrowthFade();
        growthState = _nextState;
        ComposeGrowthTexts(revealLocManager);

        if (null != _inGroup)
        {
            _inGroup.alpha = 1f;
        }

        PlayGrowthReveals(_nextState);

        growthFadeOutGroup = _outGroup;
        growthFadeOutStartAlpha = null != _outGroup ? _outGroup.alpha : 0f;
        growthFadeTime = 0f;

        float _total = Mathf.Max(0f, growthFadeOutDuration);

        if (0f >= _total)
        {
            SetGrowthFadeTime(0f);
            return;
        }

        growthFadeTween = DOTween.To(cachedGetGrowthFadeTime, cachedSetGrowthFadeTime, _total, _total)
            .SetEase(Ease.Linear)
            .SetUpdate(true)
            .SetLink(gameObject);
    }

    private void KillGrowthFade()
    {
        if (null != growthFadeTween && true == growthFadeTween.IsActive())
        {
            growthFadeTween.Kill();
        }

        growthFadeTween = null;
    }

    private float GetGrowthFadeTime()
    {
        return growthFadeTime;
    }

    private void SetGrowthFadeTime(float _time)
    {
        growthFadeTime = _time;

        float _outDuration = Mathf.Max(0f, growthFadeOutDuration);
        float _outT = 0f < _outDuration ? Mathf.Clamp01(_time / _outDuration) : 1f;

        if (null != growthFadeOutGroup)
        {
            growthFadeOutGroup.alpha = growthFadeOutStartAlpha * (1f - _outT);
        }
    }

    // _tier는 1~3 (GetRevealTier로 보정된 값)
    private string GetNameKey(LootType _type, int _tier)
    {
        if (NewGamePlusMode.IsActive && LootType.LostAndFoundBox == _type) return NGPlusLootText.GetPinwheelNameKey(_tier);
        if (NewGamePlusMode.IsActive && LootType.SporePotion == _type) return NGPlusLootText.GetSporeNameKey(_tier);
        if (NewGamePlusMode.IsActive && LootType.StarCompass == _type) return NGPlusLootText.GetBlackHoleNameKey(_tier);
        switch (_type)
        {
            case LootType.LostAndFoundBox:  return lostAndFoundBoxNameKeys[_tier - 1];
            case LootType.SporePotion:      return sporePotionNameKeys[_tier - 1];
            case LootType.StarCompass:      return starCompassNameKeys[_tier - 1];
            case LootType.ObsidianCharm:    return obsidianCharmNameKeys[_tier - 1];
            default:                        return string.Empty;
        }
    }

    // _tier는 1~3 (GetRevealTier로 보정된 값)
    private string GetDescKey(LootType _type, int _tier)
    {
        if (NewGamePlusMode.IsActive && LootType.LostAndFoundBox == _type) return NGPlusLootText.GetPinwheelDescKey(_tier);
        if (NewGamePlusMode.IsActive && LootType.SporePotion == _type) return NGPlusLootText.GetSporeDescKey(_tier);
        if (NewGamePlusMode.IsActive && LootType.StarCompass == _type) return NGPlusLootText.GetBlackHoleDescKey(_tier);
        switch (_type)
        {
            case LootType.LostAndFoundBox:  return lostAndFoundBoxDescKeys[_tier - 1];
            case LootType.SporePotion:      return sporePotionDescKeys[_tier - 1];
            case LootType.StarCompass:      return starCompassDescKeys[_tier - 1];
            case LootType.ObsidianCharm:    return obsidianCharmDescKeys[_tier - 1];
            default:                        return string.Empty;
        }
    }

    // ─── 스프라이트 설정 ──────────────────────────────────────────────────────

    private void SetLootSprite(LootType _lootType, LootItemTypeDataBase _db)
    {
        lootBaseOffset = Vector2.zero;

        if (null == lootItemImage || null == _db)
            return;

        LootItemTypeData _data = _db.Get(_lootType);
        if (null != _data)
            lootItemImage.sprite = _data.sprite;

        // 성장 단계별 확대 스프라이트가 등록돼 있으면 그것을 쓴다(씨앗/꽃/나무). 없으면 위 기본 스프라이트 그대로.
        // 성장하지 않는 전리품(단계 0)은 그 전리품의 가장 낮은 단계 스프라이트를 쓴다.
        int _tier = null != growthTierGetter ? growthTierGetter(_lootType) : 0;

        if (null != growthVisualData
            && true == growthVisualData.TryGetSpriteEntry(_lootType, _tier, out LootGrowthVisualData.TierSprite _entry))
        {
            Sprite _tierSprite = _entry.sprite;
            lootItemImage.sprite = _tierSprite;

            // 그림마다 밑둥이 다른 곳에 있다 - 밑둥(스프라이트 유닛 → 이미지 픽셀)이 기둥 윗판 중앙에 오도록 옮긴다. 픽셀 단위로 맞춘다.
            if (null != _tierSprite && 0f < _tierSprite.rect.width)
            {
                float _scale = _tierSprite.pixelsPerUnit * lootItemImage.rectTransform.rect.width / _tierSprite.rect.width;
                Vector2 _offset = lootBaseAnchor - _entry.spriteBase * _scale;
                lootBaseOffset = new Vector2(Mathf.Floor(_offset.x + 0.5f), Mathf.Floor(_offset.y + 0.5f));
            }
        }
    }

    // ─── 에디터 테스트 ────────────────────────────────────────────────────────
#if UNITY_EDITOR
    // (TestGridBuild 버튼 삭제됨)

    [Header("── Editor Test (플레이 중에만) ──────────────────────────────────")]
    [SerializeField] private LootType testLootType = LootType.LostAndFoundBox;
    [Tooltip("방금 성장 테스트의 본 단계(이전 단계)")]
    [SerializeField, Range(1, LootGrowthVisualData.MaxTier)] private int testFromTier = 1;
    [Tooltip("방금 성장 테스트의 현재 단계")]
    [SerializeField, Range(1, LootGrowthVisualData.MaxTier)] private int testToTier = 2;
    [Tooltip("다음 성장 레벨 N(0이면 최대 성장)")]
    [SerializeField] private int testNextLevel = 7;
    private bool testPreviewHeld;

    [NaughtyAttributes.Button("▶ Reset State")]
    private void TestReset()
    {
        ResetState();
    }

    // 윗단 연결 없이 방금 성장을 확인한다. 성장 정보·본 단계·미리보기 원천을 테스트 값으로 바꿔 끼우고 다시 보여 준다.
    // (플레이 세션 동안 윗단이 넣어 준 원천을 덮어쓴다 - 에디터 확인 전용)
    [NaughtyAttributes.Button("▶ Test JustGrown")]
    private void TestJustGrown()
    {
        if (false == Application.isPlaying)
        {
            Debug.LogWarning("[HUD_LootReveal] 플레이 중에만 테스트할 수 있습니다.");
            return;
        }

        LocalizationManager _locManager = null != revealLocManager ? revealLocManager : FindAnyObjectByType<LocalizationManager>();

        if (null == _locManager)
        {
            Debug.LogWarning("[HUD_LootReveal] LocalizationManager를 찾지 못했습니다.");
            return;
        }

        growthTierGetter = TestGetTier;
        growthNextLevelGetter = TestGetNextLevel;
        growthSeenGetter = TestGetSeenTier;
        growthSeenSetter = TestSetSeenTier;

        if (null == growthPreviewHeldGetter)
        {
            growthPreviewHeldGetter = TestGetPreviewHeld;
        }

        Show(testLootType, _locManager);
    }

    // 미리보기 키를 누른 상태를 토글한다(원천이 연결돼 있지 않으면 테스트용으로 대체한다).
    [NaughtyAttributes.Button("▶ Toggle Preview Held")]
    private void TestTogglePreviewHeld()
    {
        growthPreviewHeldGetter = TestGetPreviewHeld;
        testPreviewHeld = false == testPreviewHeld;
    }

    private int TestGetTier(LootType _lootType)
    {
        return testToTier;
    }

    private int TestGetNextLevel(LootType _lootType)
    {
        return testNextLevel;
    }

    private int TestGetSeenTier(LootType _lootType)
    {
        return testFromTier;
    }

    private void TestSetSeenTier(LootType _lootType, int _tier)
    {
    }

    private bool TestGetPreviewHeld()
    {
        return testPreviewHeld;
    }
#endif
}
