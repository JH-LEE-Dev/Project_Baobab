using System;
using System.Collections.Generic;
using UnityEngine;
using DG.Tweening;

public class LogItem : Item, IStaticCollidable
{
    // 이벤트
    public event Action<LogItem> LogItemActivatedEvent;
    public event Action<LogItem> LogItemDeActivatedEvent;
    public event Action<LogItem> LogItemAcquired;
    // 던전/마을 이동 시 인벤토리를 강제로 버릴 때(DropAllItem) 처럼, 착지하지 않고 공중에서
    // 페이드아웃되어 사라지는 연출이 끝났을 때 발생한다.
    public event Action<LogItem> LogItemVanishedEvent;

    // IStaticCollidable 구현
    public Vector2 Position => transform.position;
    public Vector2 Offset => Vector2.zero;
    public float Radius => 0.1f;
    public int Layer => gameObject.layer;

    // 내부 의존성
    public LogState logState { get; private set; }
    public TreeType treeType { get; private set; }



    public SpriteRenderer spriteRenderer;
    private Transform visualTransform;

    // 상태 변수
    private ItemMoveState state = ItemMoveState.None;
    public ItemMoveState MoveState => state;
    public bool IsMoving => state != ItemMoveState.Dropped && state != ItemMoveState.None;

    // 이펙트가 날아가는 원목을 따라갈 때 읽는 값(읽기 전용). 보석 나무 원목 잔광(VFX_GemLogTrail)이 쓴다.
    public bool IsLaunching => state == ItemMoveState.Launching;
    public Vector3 VisualPosition => visualTransform != null ? visualTransform.position : transform.position;

    public void GetSpriteSorting(out int _sortingLayerID, out int _sortingOrder)
    {
        if (spriteRenderer != null)
        {
            _sortingLayerID = spriteRenderer.sortingLayerID;
            _sortingOrder = spriteRenderer.sortingOrder;
            return;
        }

        _sortingLayerID = 0;
        _sortingOrder = 0;
    }
    private Transform suckTarget;
    private Transform dynamicTarget;
    private bool bDrop = true;
    public float durability = 0f;

    private IInventoryChecker inventoryChecker;
    // 특정 대상(NPC 등)이 흡입을 시도할 때, 전역 inventoryChecker 대신 이 값을 우선 사용한다
    private IInventoryChecker suckerChecker;
    private IItemAcquirer customAcquirer;
    public IItemAcquirer CustomAcquirer => customAcquirer;

    // 이동 관련 변수 (캐싱)
    private Vector3 startPos;
    private Vector3 endPos;
    private Vector3 trajectoryJitter;
    private float height;
    private float duration;
    // TransferLaunch / ContainerTransferLaunch 비행에서 원목이 줄어들기 시작하는 진행도(0~1). 기본 0.7.
    private float transferShrinkStartT = 0.7f;
    private float elapsed;
    private float rotationSpeed;
    private float totalRotation;
    private float suckSpeed;
    private const float SuckAccel = 16f;
    private const float MinAcquireDist = 0.2f;

    private Sprite timberSprite;

    // 커터를 통과해 제재목으로 가공된 상태인지. 세이브/로드로 외형을 복원하는 데 쓴다.
    // (기존에는 스프라이트만 바꾸고 상태를 남기지 않아, 로드하면 원목 모습으로 되돌아갔다)
    private bool bIsTimber = false;
    public bool BIsTimber => bIsTimber;

    // 제재소 "특등품 평가"를 커터에서 미리 굴린 결과와, 그 판정에 붙인 번호.
    // 번호는 쌍둥이 원목 연출이 "아직 같은 원목인지"(풀로 돌아갔다 다른 원목으로 재사용되지 않았는지)를 가리는 데 쓴다.
    // 세이브에는 남기지 않는다 - 복원된 원목은 None이 되어 평가 순간에 예전처럼 굴린다. 풀에서 꺼낼 때(ResetItem) 지운다.
    public ETopgradePreRoll TopgradePreRoll { get; private set; } = ETopgradePreRoll.None;
    public int TopgradeTicket { get; private set; } = 0;

    public void SetTopgradePreRoll(ETopgradePreRoll _preRoll, int _ticket, int _hitCount)
    {
        TopgradePreRoll = _preRoll;
        TopgradeTicket = _ticket;
        TopgradeHitCount = Mathf.Max(0, _hitCount);
    }

    // 특등품에 당첨된 원목 수. 동시 가공 묶음은 원목마다 따로 굴리므로 2 이상일 수 있다(Hit이면 1 이상, 아니면 0).
    public int TopgradeHitCount { get; private set; } = 0;

    // 제재소 "동시 가공" 특성: 이 원목 하나가 실제로 대표하는 원목 수(같은 종류·등급만 묶인다). 벨트·커터 위 그림은
    // 늘 1개이고, 평가할 때 이 수만큼 원목마다 따로 값을 매긴다. 1이면 평소 원목. 풀에서 꺼낼 때(ResetItem) 1로 돌아간다.
    public int ProcessBundleCount { get; private set; } = 1;

    /// <summary>커터에서 원목과 함께 튀어나와 업혀 갈 쌍둥이 수 = (묶음 수 - 1) + 특등품 당첨 수.</summary>
    public int ProcessTwinCount => (ProcessBundleCount - 1) + TopgradeHitCount;

    // 연출 번호(TopgradeTicket)를 나눠 주는 일련번호. 0은 "번호 없음"이라 1부터 쓴다.
    private static int presentationTicketSeq = 0;

    public static int NextPresentationTicket()
    {
        ++presentationTicketSeq;
        if (presentationTicketSeq <= 0) presentationTicketSeq = 1; // int가 한 바퀴 도는 경우에도 0(번호 없음)은 피한다
        return presentationTicketSeq;
    }

    /// <summary>
    /// 동시 가공으로 묶인 원목 수를 적는다. 묶음이면 쌍둥이 연출이 원목을 알아볼 번호도 붙인다
    /// (세이브에서 복원된 묶음 원목은 특등품 판정이 없어도 쌍둥이를 다시 얹어야 한다). 커터에서 판정을 굴리면 번호는 새로 붙는다.
    /// </summary>
    public void SetProcessBundleCount(int _count)
    {
        ProcessBundleCount = Mathf.Max(1, _count);
        if (ProcessBundleCount > 1 && TopgradeTicket == 0) TopgradeTicket = NextPresentationTicket();
    }

    // 관리용 인덱스
    public int PoolIndex { get; set; } = -1;
    public int UpdateIndex { get; set; } = -1;

    // 이 오브젝트가 현재 풀 안에 들어가 있는지. 이중 반납을 O(1)로 차단하기 위한 플래그로,
    // 풀의 actionOnGet/actionOnRelease에서만 갱신한다. (자세한 배경은 PoolSettings 참조)
    public bool IsPooled { get; set; } = false;

    // 쫀득한 착지 연출용 변수
    private float landingDampTime = 0.5f;
    private const float landingDampDuration = 0.5f;

    private bool bSuckAccelerating = false; // 튕김이 끝나고 흡입이 시작됨을 감지하는 플래그

    bool bCanAcquired = true;

    private Material originalMaterial;

    private MaterialPropertyBlock mpb;

    // 그림자 스프라이트 색의 알파에 마지막으로 넣은 값(날아가는 높이를 담는다 - SetShadowFlightHeight). 같은 값이면 다시 쓰지 않는다.
    private float shadowHeightAlphaWritten = float.NaN;
    private const float ShadowHeightMaxPixels = 2.5f;
    private const float ShadowHeightAlphaSpan = 0.8f;

    private CustomSortable customSortable;

    private bool bDisableCustomSortable = false;
    private float originalDurability;
    private static readonly int UseFloatingPropertyID = Shader.PropertyToID("_UseFloating");
    private static readonly int FloatingOffsetPropertyID = Shader.PropertyToID("_FloatingOffset");
    private static readonly int ShinyEnabledPropertyID = Shader.PropertyToID("_ShinyEnabled");
    private static readonly int ShadowFrameRect0PropertyID = Shader.PropertyToID("_ShadowFrameRect0");
    private static readonly int ShadowFrameRect1PropertyID = Shader.PropertyToID("_ShadowFrameRect1");
    private static readonly int ShadowFrameRect2PropertyID = Shader.PropertyToID("_ShadowFrameRect2");
    private static readonly int ShadowFrameRect3PropertyID = Shader.PropertyToID("_ShadowFrameRect3");
    private static readonly int ShadowHeightPixelsPropertyID = Shader.PropertyToID("_ShadowHeightPixels");
    private static readonly int ShadowBaseColorPropertyID = Shader.PropertyToID("_BaseColor");
    private static readonly int ShadowLocalOffsetPropertyID = Shader.PropertyToID("_ShadowLocalOffset");
    // 그림자 프레임 Rect/오프셋은 같은 머티리얼을 쓰는 모든 LogItem에 동일하므로, 머티리얼당 1회만 구워두면 된다.
    private static readonly HashSet<Material> initializedShadowMaterials = new HashSet<Material>();

    [SerializeField] private GameObject shadow;
    private Transform shadowTransform;
    private SpriteRenderer shadowRenderer;

    [Header("Shadow Sprites By Height Position")]
    [Tooltip("원목이 -1 위치에 있을 때(바닥 아래로 1픽셀 내려갔을 때)")]
    [SerializeField] private Sprite shadowSprite_Minus1;
    [Tooltip("원목이 0 위치에 있을 때(기본 착지 위치)")]
    [SerializeField] private Sprite shadowSprite_0;
    [Tooltip("원목이 1 위치에 있을 때(바닥 위로 1픽셀 올라갔을 때)")]
    [SerializeField] private Sprite shadowSprite_1;
    [Tooltip("원목이 2 위치 이상에 있을 때(포물선 비행 중)")]
    [SerializeField] private Sprite shadowSprite_2Plus;
    [Tooltip("포물선 비행 중 그림자 프레임 전환 폭(값이 클수록 정점 부근에서 3번 프레임을 더 오래 유지)")]
    [SerializeField] private float shadowFlightPixelScale = 3f;

    // 착지하지 않고 공중에서 서서히 사라지는 연출(버려진 아이템 등) 관련 상태
    private bool bFadeAndVanish = false;
    private const float VanishFadeStartT = 0.35f; // 이 시점(t) 이후부터 착지 시점(t=1)까지 알파를 1->0으로 서서히 감소

    private Color originalColor;
    private Color originalOutlineColor;
    private Color originalShadowColor;
    // Shadow 오브젝트의 프리팹 기본 활성 상태. LogItem은 항상 켜져 있고, LogItem_ToCut은 꺼져 있다.
    private bool originalShadowActive = true;
    // 그림자 머티리얼의 _BaseColor. 페이드아웃 연출에서 이 알파에 비율을 곱해 넣는다.
    private Color shadowBaseColor = Color.black;
    // 그림자 _BaseColor를 실제로 깎아둔 상태인지. 페이드를 쓴 원목만 ResetItem()에서 되돌리기 위한 것.
    private bool bShadowFadeApplied = false;
    // CacheRenderers()가 렌더러와 원본 색을 확보했는지. 프리팹에 spriteRenderer가 바인딩되어 있지 않아
    // 런타임에 찾아야 하므로, 중복 탐색과 원본 색 재캡처를 함께 막는다.
    private bool bRenderersCached = false;

    // 프리팹 구성 그대로의 자식 SpriteRenderer들과, 그때의 루트 자식 수(GetOwnSortableRenderers 참조)
    private SpriteRenderer[] ownSortableRenderers;
    private int ownSortableRootChildCount = -1;
    // 캡처할 때 고리가 몸통 밑으로 옮겨져 있었는지. 본편은 첫 Initialize에서 고리를 루트 자식에서 몸통 자식으로 옮겨
    // 루트 자식 수가 하나 줄어드는데(ApplyOutlineParenting), 렌더러 묶음은 그대로이므로 비교 때 그만큼 맞춘다.
    private bool bOwnSortableCapturedParented;

    // PlayBeltEnter/ExitAnimation이 transform/visualTransform에 트윈을 건 적이 있는지.
    // 원목 트랜스폼에 트윈을 거는 곳은 이 두 함수뿐이라, 한 번도 안 걸린 원목은 ResetItem에서
    // DOKill(활성 트윈 전체를 훑는다)을 부를 필요가 없다. 던전 원목은 벨트를 타지 않아 늘 false다.
    private bool bBeltTweenStarted = false;

    private const string flyingItemSortingLayerName = "FlyingItem";
    private const string objectsSortingLayerName = "Objects";
    private static int objectsSortingLayerID = -1;
    private static int flyingItemSortingLayerID = -1;

    [SerializeField] private GameObject outlineObj;
    private Transform outlineTransform; // outlineObj.transform 프로퍼티(네이티브 호출)를 매 프레임 반복하지 않도록 캐싱
    private TweenCallback syncOutlineCallback; // 벨트 트윈마다 메서드 그룹 델리게이트를 새로 할당하지 않도록 캐싱
    [SerializeField] private SpriteRenderer outlineStencilSR;
    // 비어 있으면 외곽선을 고리 한 번으로 그리는 구성이다: outlineStencilSR이 OutlineRing_LogItem 재질로 외곽선 색을 바로 칠한다(LogItem 프리팹).
    // 채워져 있으면 예전 구성이다: outlineStencilSR이 스텐실만 쓰고 이 렌더러가 몸통 뒤에 외곽선을 칠한다(LogItem_ToCut 프리팹).
    [SerializeField] private SpriteRenderer outlineSR;

    [Header("Outline Color")]
    [SerializeField] private Color normalOutlineColor = Color.white;
    private static readonly int OutlineColorPropertyID = Shader.PropertyToID("_OutlineColor");

    /// <summary>
    /// 본편에서 몸통과 외곽선 고리의 재질을 합친 셰이더(LogItemBodyRingMerged) 재질로 바꿔 끼운다. 끄면 프리팹 재질 그대로 쓴다(비교·진단용).
    /// 값을 바꾼 뒤 원목마다 RefreshRingMergeMaterials를 불러야 반영된다.
    /// </summary>
    public static bool bMergedRingShader = true;

    // 합친 셰이더(Assets/Shaders/LogItem/LogItemBodyRingMerged.shader). 이름으로 찾으므로 항상 포함 셰이더에 들어 있어야 빌드에서 찾힌다.
    private const string MergedRingShaderName = "Custom/2D/LogItemBodyRingMerged";
    private const string RingMergeBodyShaderName = "Custom/2D/Custom-Sprite-Default_LogItem";
    private const string RingMergeRingShaderName = "Custom/OutlineRing_LogItem";
    private static readonly int LogRingPropertyID = Shader.PropertyToID("_LogRing");
    private static readonly int OutlineWidthPropertyID = Shader.PropertyToID("_OutlineWidth");
    private static Shader mergedRingShader;
    private static bool bMergedRingShaderLooked;
    // 프리팹 재질 → 합친 셰이더 재질(모든 원목이 같이 쓴다). 합칠 수 없는 재질은 null로 적어 두어 다시 따지지 않는다.
    private static readonly Dictionary<Material, Material> mergedBodyMaterials = new Dictionary<Material, Material>();
    private static readonly Dictionary<Material, Material> mergedRingMaterials = new Dictionary<Material, Material>();
    /// <summary>
    /// 본편에서 외곽선 고리 오브젝트를 몸통 그림의 자식으로 둔다. 끄면 프리팹 구조 그대로(형제)이고 매 프레임 트랜스폼을 베껴 맞춘다(비교·진단용).
    /// 값을 바꾼 뒤 원목마다 RefreshOutlineParenting을 불러야 반영된다.
    /// </summary>
    public static bool bOutlineUnderVisual = true;

    /// <summary>
    /// 본편 숲에서 날아가는 원목(포물선 · 전송 · 흡입 중)의 정렬 순서를 이 프레임 수에 한 번만 다시 맞춘다(원목마다 박자를 흩음).
    /// 겹쳐 날아가는 원목끼리의 앞뒤가 최대 (값 - 1)프레임 늦게 바뀐다. 1 이하면 예전처럼 매 프레임 맞춘다(비교 · 진단용).
    /// 숲의 원목 갱신 루프(LogItemController.Update)가 bFlyingSortLagScope를 켠 동안에만 적용되고, 마을 · 차량 전송 등 다른 갱신 경로는 매 프레임 그대로다.
    /// </summary>
    public static int FlyingSortInterval = 3;
    /// <summary>지금 도는 갱신 루프가 날아가는 원목의 정렬 늦추기를 허용하는지(LogItemController.Update만 켠다).</summary>
    public static bool bFlyingSortLagScope;
    private static int nextSortPhase;
    // 이 원목의 박자(프레임 번호에 더해 나머지를 본다)와, 풀에서 꺼낸 뒤 정렬을 한 번이라도 맞췄는지
    private int sortPhase;
    private bool bSortedSinceInitialize;

    // 고리 오브젝트가 지금 몸통 그림의 자식인지와, 되돌릴 원래 부모
    private bool bOutlineParented;
    private Transform outlineOriginalParent;

    /// <summary>
    /// 몸통 반짝임(_ShinyEnabled)을 바탕 재질과 다른 값으로 줄 때 속성 블록 대신 같은 값을 담은 재질 사본으로 준다(그림 같음).
    /// 블록이 걸린 렌더러는 SRP Batcher 밖에서 하나씩 그려진다. 끄면 예전처럼 블록으로 준다(비교·진단용, 바꾼 뒤 원목마다 RefreshShinyMode).
    /// </summary>
    public static bool bShinyByMaterial = true;
    // 바탕 재질 → 반짝임 1 / 0 사본, 사본 → 바탕 재질(모든 원목이 같이 쓴다)
    private static readonly Dictionary<Material, Material> shinyOnMaterials = new Dictionary<Material, Material>();
    private static readonly Dictionary<Material, Material> shinyOffMaterials = new Dictionary<Material, Material>();
    private static readonly Dictionary<Material, Material> shinyVariantBaseMaterials = new Dictionary<Material, Material>();
    // 이 원목 몸통에 바탕 재질과 다른 반짝임 값을 주고 있는지와 그 값(예전에 속성 블록에 들어 있던 값)
    private bool bBodyShinyOverride;
    private float bodyShinyOverrideValue;

    // 이 원목의 프리팹 재질(처음 Initialize 때 한 번 잡는다)
    private Material prefabBodyMaterial;
    private Material prefabRingMaterial;
    private bool bPrefabRingMaterialsCaptured;

    private ICharacter character;

    private ParticleSystem particleEffect;
    private VFXComponent vfxComponent;

    // 보석 등급 원목에 붙는 아우라. 소유자(LogItemController)가 풀로 관리하며 여기서는 빌려 쓴다.
    private ILogItemAuraProvider auraProvider;

    // "수종 개량" 특성이 습득 직전에 수종을 바꿔줄 통로. 공급자가 없으면 수종은 그대로 간다.
    private ILogSpeciesImprovementProvider speciesImprovementProvider;

    // 지금 적용 중인 수종 데이터와, 드랍될 때의 원래 수종 데이터.
    // 개량을 되돌리는 데 원래 데이터가 필요한데, 그건 이미 Initialize가 인자로 받은 값이다.
    // (수종을 TreeType으로 납작하게 만들어 소유자에게 되묻지 않고 여기서 바로 복구한다)
    private LogItemTypeData currentTypeData;
    private LogItemTypeData originalTypeData;
    private ItemAuraEffectController gemAura;

    //private string objectSortingLayerName = "Objects";

    // 소팅 레이어 ID 캐싱. Initialize()에서만 채우면 풀 Get -> ResetItem()이 Initialize()보다 먼저
    // 불리는 경로(LogItemController.OnGetLogItem)에서 아직 -1인 값이 렌더러에 대입되어
    // "Invalid layer id" 에러가 난다. ID를 쓰는 쪽마다 이 메서드로 먼저 보장한다.
    private static void EnsureSortingLayerIDs()
    {
        if (objectsSortingLayerID == -1)
        {
            objectsSortingLayerID = SortingLayer.NameToID(objectsSortingLayerName);
        }

        if (flyingItemSortingLayerID == -1)
        {
            flyingItemSortingLayerID = SortingLayer.NameToID(flyingItemSortingLayerName);
        }
    }

    public void Initialize(LogItemTypeData _logItemTypeData, Color _color, LogState _logState, ICharacter _character, bool _bDisableCustomSortable = false)
    {
        base.Initialize(_logItemTypeData.itemType);

        character = _character;
        bDisableCustomSortable = _bDisableCustomSortable;
        bSortedSinceInitialize = false;
        sortPhase = nextSortPhase++ & 1023;
        logState = _logState;
        ApplyOutlineColor();
        // 아웃라인은 공중에서 사라지는 연출(DropAllItem, Launch에서 끈다)을 빼고는 언제나 켠다.
        // 보관함/제재소 전송, 벨트, 재단기(제재목)처럼 Launch를 거치지 않는 경로도 모두 여기서 켜진다.
        SetOutlineVisible(true);
        treeType = _logItemTypeData.treeType;
        currentTypeData = _logItemTypeData;
        originalTypeData = _logItemTypeData;
        state = ItemMoveState.None;
        suckTarget = null;
        suckerChecker = null;
        customAcquirer = null;
        dynamicTarget = null;
        // 원목 상태(황금/다이아/무지개)에 따라 다른 스프라이트로 드랍된다.
        sprite = _logItemTypeData.GetSprite(_logState);
        durability = _logItemTypeData.durability;
        originalDurability = durability;
        elapsed = 0;
        // 제재목도 원목 상태(황금/다이아/무지개)에 따라 다른 스프라이트를 쓴다.
        timberSprite = _logItemTypeData.GetTimberSprite(_logState);
        landingDampTime = landingDampDuration;
        color = _color;

        // 최적화: GetComponentInChildren 캐싱 (Awake에서 이미 끝났으면 즉시 반환한다)
        CacheRenderers();

        // 몸통 · 고리 재질을 합친 셰이더 재질로 맞춘다(bMergedRingShader가 꺼져 있으면 프리팹 재질, 풀에서 다시 꺼낸 원목도 매번 맞춘다)
        ApplyRingMergeMaterials();
        // 고리 오브젝트를 몸통 그림의 자식으로
        ApplyOutlineParenting();

        if (spriteRenderer != null)
        {
            SetBodySprite(sprite);
        }

        InitializeShadowFrames();

        EnsureSortingLayerIDs();

        transform.localScale = Vector3.one;
        originalMaterial = spriteRenderer.sharedMaterial;

        if (customSortable == null)
        {
            customSortable = GetComponent<CustomSortable>();
        }

        if (customSortable != null)
        {
            // 정렬 기준(Anchor)을 상하 이동하는 visualTransform으로 설정
            Transform sortAnchor = visualTransform != null ? visualTransform : transform;
            SpriteRenderer[] ownRenderers = GetOwnSortableRenderers();
            if (ownRenderers != null)
                customSortable.Initialize(sortAnchor, ownRenderers);
            else
                customSortable.Initialize(sortAnchor);
            customSortable.AddSpriteRenderer(spriteRenderer);
            customSortable.AddSpriteRenderer(outlineSR);
        }

        // 첫 정렬 갱신 전에 그려지는 프레임(벨트 투입 직후 등)에도 스텐실 작성기가 본체보다 먼저 그려지도록
        // 아웃라인 렌더러 순서만 본체에 맞춘다. 본체 순서는 건드리지 않는다.
        if (outlineSR != null && outlineStencilSR != null)
        {
            outlineSR.sortingOrder = spriteRenderer.sortingOrder;
            outlineStencilSR.sortingOrder = spriteRenderer.sortingOrder - 1;
        }
        else if (outlineStencilSR != null)
        {
            // 외곽선을 고리 한 번으로 그리는 구성(outlineSR 없음): 고리 렌더러만 몸통보다 한 칸 앞에 둔다
            outlineStencilSR.sortingOrder = spriteRenderer.sortingOrder - 1;
        }

        // 원본 색은 CacheRenderers()가 프리팹 상태 그대로일 때 한 번만 잡아둔다.
        // (여기서 매번 다시 잡으면 연출로 변형된 색을 원본으로 굳혀버릴 수 있다)
    }

    /// <summary>
    /// 렌더러/트랜스폼과 색 원본값을 한 번만 캐싱한다.
    ///
    /// 풀에서 갓 생성된 인스턴스는 Get 시점의 ResetItem()이 Initialize()보다 먼저 불린다.
    /// 그때 spriteRenderer가 아직 null이면 ResetItem()의 색 복원과 SetShaderFloating(false)가
    /// 통째로 스킵되고, _ShinyEnabled가 머티리얼 기본값으로 남아 드랍 비행 중에 샤이니가
    /// 한 번 스쳐 지나가 보인다. 그래서 Awake와 ResetItem 양쪽에서 미리 확보한다.
    /// </summary>
    private void CacheRenderers()
    {
        if (bRenderersCached)
            return;

        if (spriteRenderer == null)
            spriteRenderer = GetComponentInChildren<SpriteRenderer>();

        // 아직 준비되지 않았으면 캐싱 완료로 표시하지 않고 다음 호출에서 다시 시도한다
        if (spriteRenderer == null)
            return;

        visualTransform = spriteRenderer.transform;
        if (outlineObj != null && outlineTransform == null)
            outlineTransform = outlineObj.transform;

        if (shadow != null && shadowTransform == null)
        {
            shadowTransform = shadow.transform;
            // includeInactive가 필요하다. 그림자를 비활성으로 두고 비행 중에만 켜는 프리팹
            // (LogItem_ToCut - 벨트/재단기 위에서는 그림자를 쓰지 않는다)에서는 이 시점에 Shadow가
            // 꺼져 있어서, 빼면 shadowRenderer가 영영 null로 남는다.
            shadowRenderer = shadow.GetComponentInChildren<SpriteRenderer>(true);
            // 프리팹이 정한 기본 노출 여부. 비행 때 켠 그림자를 풀 반납 시 이 값으로 되돌린다.
            originalShadowActive = shadow.activeSelf;

            Material sharedShadowMat = shadowRenderer != null ? shadowRenderer.sharedMaterial : null;
            if (sharedShadowMat != null)
            {
                shadowBaseColor = sharedShadowMat.GetColor(ShadowBaseColorPropertyID);
            }
        }

        originalColor = spriteRenderer.color;
        originalOutlineColor = outlineSR != null ? outlineSR.color : Color.white;
        originalShadowColor = shadowRenderer != null ? shadowRenderer.color : Color.white;

        bRenderersCached = true;
    }

    /// <summary>
    /// CustomSortable에 넘길 원목 자신의 SpriteRenderer 목록. 인자 없이 Initialize하면 CustomSortable이
    /// 원목을 꺼낼 때마다 GetComponentsInChildren으로 자식 전체를 다시 훑는데, 그 결과는 프리팹 구성 그대로라
    /// 매번 같다. 아무것도 붙기 전(Awake 또는 첫 Initialize)에 한 번 잡아두고 그 배열을 넘긴다.
    ///
    /// 다만 원목 루트에는 보석 아우라(SpriteRenderer 보유)나 반짝임 파티클이 잠시 붙었다 떨어진다.
    /// 아우라가 붙어 있거나 루트 자식 수가 캡처 때와 다르면 null을 돌려, 예전처럼 그 순간의 자식을
    /// 전부 다시 훑게 한다(외부 자식이 섞인 경우의 결과까지 이전과 같게 유지한다).
    /// </summary>
    private SpriteRenderer[] GetOwnSortableRenderers()
    {
        CaptureOwnSortableRenderers();

        int expectedRootChildCount = ownSortableRootChildCount;
        if (bOutlineParented != bOwnSortableCapturedParented)
            expectedRootChildCount += bOutlineParented ? -1 : 1;

        if (gemAura != null || transform.childCount != expectedRootChildCount)
            return null;

        return ownSortableRenderers;
    }

    private void CaptureOwnSortableRenderers()
    {
        if (ownSortableRenderers != null)
            return;

        ownSortableRenderers = GetComponentsInChildren<SpriteRenderer>(true);
        ownSortableRootChildCount = transform.childCount;
        bOwnSortableCapturedParented = bOutlineParented;
    }

    public void SetVfxComponent(VFXComponent _vfxComponent)
    {
        vfxComponent = _vfxComponent;
    }

    public void SetAuraProvider(ILogItemAuraProvider _auraProvider)
    {
        auraProvider = _auraProvider;
    }

    public void SetSpeciesImprovementProvider(ILogSpeciesImprovementProvider _provider)
    {
        speciesImprovementProvider = _provider;
    }

    /// <summary>
    /// 이 원목이 습득되는 순간 수종 개량이 끌어올릴 "바닥 수종". 개량이 꺼져 있거나 공급자가 없는
    /// 경로(마을 등)에서는 TreeType.None이다. 물어보기만 할 뿐 아무것도 바꾸지 않는다.
    ///
    /// 흡입 순서를 정하는 쪽(ItemDetector.SortByPickupPriority)이 쓴다. 바닥에 떨어져 있는 수종만
    /// 보고 줄을 세우면, 개량으로 어차피 같은 수종이 될 원목들을 원래 수종 순서로 잘못 줄 세우게 된다.
    /// </summary>
    public TreeType SpeciesImprovementFloor =>
        speciesImprovementProvider != null ? speciesImprovementProvider.GetImprovementFloor() : TreeType.None;

    /// <summary>
    /// 원목의 수종을 갈아끼운다("수종 개량" 특성). 등급(logState)과 이동 상태는 건드리지 않는다.
    ///
    /// <b>여기서는 데이터만 바꾸고 겉모습은 건드리지 않는다.</b> 습득 판정은 담지 못할 때마다
    /// 바꿨다 되돌리기를 반복하는데(CheckAcquireCondition), 그때마다 렌더러를 칠했다 지우면
    /// 화면에 한 프레임도 나타나지 않는 스프라이트 쓰기만 쌓인다. 겉모습은 캐릭터에게 흡수되어
    /// 사라지는 순간(NotifyAcquired) ApplySpeciesVisual()이 한 번만 반영한다.
    /// </summary>
    public void ChangeSpecies(LogItemTypeData _logItemTypeData)
    {
        if (_logItemTypeData == null) return;

        currentTypeData = _logItemTypeData;
        treeType = _logItemTypeData.treeType;
        color = _logItemTypeData.color;
    }

    /// <summary>
    /// 바뀐 수종의 겉모습을 실제로 반영한다. <b>흡수되어 사라지는 순간(NotifyAcquired)에만
    /// 부른다</b> - 바닥에 있는 동안은 물론 캐릭터로 날아오는 동안에도 원래 수종으로 보여야 한다.
    ///
    /// 스프라이트 해석(GetSprite/GetTimberSprite는 stateSprites를 선형 탐색한다)도 여기로 모았다.
    /// 그림자는 모든 원목이 같은 스프라이트시트를 공유하고, 보석 아우라는 수종이 아니라 logState를
    /// 따르므로 둘 다 다시 잡을 필요가 없다.
    /// </summary>
    private void ApplySpeciesVisual()
    {
        if (currentTypeData == null) return;

        sprite = currentTypeData.GetSprite(logState);
        timberSprite = currentTypeData.GetTimberSprite(logState);

        if (spriteRenderer != null)
        {
            SetBodySprite(sprite);
        }
    }

    /// <summary>
    /// 벨트 진입 시 통통 튀는 팝업 연출을 재생한다.
    /// 루트 Transform이 아닌 visualTransform을 스케일링하여, 자식으로 부착된 파티클이나 그림자의 스케일 왜곡을 방지한다.
    /// </summary>
    public void PlayBeltEnterAnimation()
    {
        bBeltTweenStarted = true;
        transform.DOKill();
        transform.localScale = Vector3.one;

        if (null != visualTransform)
        {
            visualTransform.DOKill();
            visualTransform.localScale = Vector3.zero;
            SyncOutlineTransform();
            // 벨트는 원목을 멈춰 있는 동안 갱신하지 않으므로, 아웃라인은 트윈이 직접 따라가게 한다
            VisualScaleTween(Vector3.one, 0.5f).SetEase(Ease.OutElastic, 1.7f, 0.3f).OnUpdate(GetSyncOutlineCallback()).SetLink(visualTransform.gameObject);
        }
    }

    // DOScale·DOMove 본문(DOTween.To(getter, setter, 끝값, 시간) 뒤 DOMove만 SetOptions(snapping: false), 둘 다 SetTarget(대상))과
    // 같은 트윈을 만들되, 벨트를 지날 때마다 getter/setter 대리자를 새로 만들지 않도록 대상별로 한 번만 만든다.
    private Transform visualScaleTweenTarget;
    private DG.Tweening.Core.DOGetter<Vector3> visualScaleGetter;
    private DG.Tweening.Core.DOSetter<Vector3> visualScaleSetter;
    private DG.Tweening.Core.DOGetter<Vector3> rootPositionGetter;
    private DG.Tweening.Core.DOSetter<Vector3> rootPositionSetter;

    private DG.Tweening.Core.TweenerCore<Vector3, Vector3, DG.Tweening.Plugins.Options.VectorOptions> VisualScaleTween(Vector3 _endValue, float _duration)
    {
        if (visualScaleTweenTarget != visualTransform || null == visualScaleGetter)
        {
            Transform target = visualTransform;
            visualScaleGetter = () => target.localScale;
            visualScaleSetter = x => target.localScale = x;
            visualScaleTweenTarget = visualTransform;
        }

        var t = DOTween.To(visualScaleGetter, visualScaleSetter, _endValue, _duration);
        t.SetTarget(visualTransform);
        return t;
    }

    private DG.Tweening.Core.TweenerCore<Vector3, Vector3, DG.Tweening.Plugins.Options.VectorOptions> RootMoveTween(Vector3 _endValue, float _duration)
    {
        if (null == rootPositionGetter)
        {
            Transform target = transform;
            rootPositionGetter = () => target.position;
            rootPositionSetter = x => target.position = x;
        }

        var t = DOTween.To(rootPositionGetter, rootPositionSetter, _endValue, _duration);
        t.SetOptions(false).SetTarget(transform);
        return t;
    }

    /// <summary>
    /// 벨트 퇴출 시 축소 이동 연출을 재생한다.
    /// </summary>
    public void PlayBeltExitAnimation(Vector3 _targetPos, float _duration)
    {
        bBeltTweenStarted = true;
        transform.DOKill();
        RootMoveTween(_targetPos, _duration).SetEase(Ease.Linear).SetLink(gameObject);

        if (null != visualTransform)
        {
            visualTransform.DOKill();
            VisualScaleTween(Vector3.zero, _duration).SetEase(Ease.InBack).OnUpdate(GetSyncOutlineCallback()).SetLink(visualTransform.gameObject);
        }
    }

    /// <summary>
    /// Fascinating 등급 이상 원목의 반짝임 파티클을 재생한다.
    /// 던전 착지뿐 아니라 마을 벨트에 안착했을 때(제재목 포함)도 같은 이펙트를 쓴다.
    /// </summary>
    /// <summary>
    /// 외부(벨트 등)에서 원목을 직접 배치했을 때 반짝임을 붙인다.
    /// 벨트는 Launch/Transfer를 쓰지 않고 위치만 옮기므로, 자동 재생 지점을 타지 않는다.
    /// </summary>
    public void PlayGemShiny()
    {
        PlayShinyEffect();
    }

    private void PlayShinyEffect()
    {
        if (null == vfxComponent || logState <= LogState.Normal) return;

        // 이전 재생분이 남아 있으면 정리하고 새로 붙인다(전송 -> 안착 경로에서 중복 부착 방지).
        // 이미 풀로 돌아가 다른 원목에 다시 붙은 인스턴스(낡은 참조)는 끄지 않는다 - StopGemShiny와 같은 소유 확인.
        if (null != particleEffect)
        {
            if (particleEffect.transform.IsChildOf(transform))
                vfxComponent.Stop(particleEffect, false);
            particleEffect = null;
        }

        particleEffect = vfxComponent.Play("Shiny", transform.position, transform.rotation, transform);
        if (null == particleEffect) return;

        particleEffect.transform.localScale = Vector3.one;
        SyncParticleSorting();
    }

    /// <summary>
    /// 붙어 있는 반짝임 파티클을 즉시 풀로 회수한다.
    /// 오브젝트를 비활성화하기 전에 반드시 호출해야 한다. 자식으로 매달린 채 부모가 꺼지면
    /// 파티클의 activeSelf는 true로 남아 풀이 "사용 중"으로 오인하고, 그 인스턴스는 영영
    /// 재사용되지 못한 채 누수된다(풀이 마르면 반짝임이 아예 붙지 않는다).
    /// </summary>
    public void StopGemShiny()
    {
        if (null == particleEffect) return;

        if (null != vfxComponent && particleEffect.transform.IsChildOf(transform))
            vfxComponent.Stop(particleEffect, true);

        particleEffect = null;
    }

    /// <summary>
    /// 반짝임 파티클을 원목 본체 바로 앞에 그린다.
    /// 레이어를 "Objects"로 고정하지 않고 본체를 따라가게 해야, 벨트/컨테이너로 옮겨지며
    /// FlyingItem 레이어로 전환됐을 때도 파티클이 함께 따라간다.
    /// </summary>
    private void SyncParticleSorting()
    {
        if (vfxComponent == null || particleEffect == null || spriteRenderer == null) return;

        if (!particleEffect.transform.IsChildOf(transform))
        {
            particleEffect = null;
            return;
        }

        // sortingLayerName 게터는 호출마다 string을 할당하므로 ID 오버로드를 사용한다(매 프레임 호출됨).
        vfxComponent.SetSortingSettings(particleEffect, spriteRenderer.sortingLayerID, spriteRenderer.sortingOrder + 1);
    }

    /// <summary>
    /// 보석 등급(Normal 초과) 원목이 땅에 놓였을 때 등급별 아우라를 붙인다.
    /// Shiny 파티클과 함께 재생되며, 흡입이 시작되거나 풀로 반환될 때 회수된다.
    /// </summary>
    private void PlayGemAura()
    {
        // 이미 붙어 있으면 중복 부착하지 않는다(착지 -> 흡입취소 -> 재착지 경로에서 새는 것을 막는다).
        if (auraProvider == null || gemAura != null) return;
        if (logState <= LogState.Normal) return;

        gemAura = auraProvider.GetAura(logState);
        if (gemAura == null) return;

        Transform auraTransform = gemAura.transform;
        auraTransform.SetParent(transform, false);
        auraTransform.localPosition = Vector3.zero;

        SyncGemAura();
        gemAura.Play();
    }

    /// <summary>
    /// 아우라를 원목 그림에 맞춰 따라가게 한다. 매 프레임 호출된다.
    ///
    /// 위치: 본체 transform은 지면 좌표를 선형 보간할 뿐이고(그림자가 그 자리에 있다),
    /// 포물선 높이는 visualTransform.localPosition이 들고 있다. 아우라가 원목과 함께
    /// 날아가려면 그 높이를 따라가야 한다. outlineObj도 같은 방식으로 맞춘다.
    /// visualTransform에 직접 붙이지 않는 이유는 착지 스쿼시(비균등 스케일)까지 상속받아
    /// 방사형 아우라가 타원으로 찌그러지기 때문이다.
    ///
    /// 정렬: 프리셋 프리팹은 Default 레이어(맨 뒤)라 맞추지 않으면 가려지고,
    /// sortingOrder는 CustomSortable이 위치에 따라 매 프레임 다시 계산하므로 한 번만 설정하면 어긋난다.
    /// </summary>
    private void SyncGemAura()
    {
        if (gemAura == null) return;

        if (visualTransform != null)
        {
            gemAura.transform.localPosition = visualTransform.localPosition;
        }

        if (spriteRenderer == null) return;

        gemAura.SetSortingLayer(spriteRenderer.sortingLayerID);
        // 원목 뒤에 그린다. 원목의 렌더러들이 order와 order-1(아웃라인 스텐실)을 이미 쓰고 있어,
        // -1로 두면 스텐실과 순서가 같아져 그리기 순서가 불안정해지므로 한 칸 더 뒤로 뺀다.
        gemAura.SetSortingOrder(spriteRenderer.sortingOrder - 2);
    }

    /// <summary>
    /// 풀로 반환될 때 빌려온 아우라만 즉시 돌려준다.
    /// ResetItem은 다음 획득 시점에 호출되므로, 그대로 두면 원목이 풀에서 쉬는 동안에도
    /// 아우라가 대여 상태로 묶여 실제 동시 사용량보다 풀이 크게 잡힌다.
    /// 아우라 외의 상태는 일절 건드리지 않는다.
    /// </summary>
    public void ReleaseGemAura()
    {
        StopGemAura();
    }

    private void StopGemAura()
    {
        if (gemAura == null) return;

        gemAura.Stop();
        // logState는 다음 Initialize 전까지 바뀌지 않으므로, 꺼낸 풀로 정확히 되돌아간다.
        auraProvider?.ReleaseAura(logState, gemAura);
        gemAura = null;
    }

    public void SetParticleEffect(ParticleSystem _particleEffect)
    {
        particleEffect = _particleEffect;
    }

    public void SetInventoryChecker(IInventoryChecker _inventoryChecker)
    {
        inventoryChecker = _inventoryChecker;
    }

    public void IsDropItem(bool _boolean)
    {
        bDrop = _boolean;
    }

    // 활성화하면 다음 Launch()의 포물선 비행 도중 알파가 서서히 0으로 줄어들어, 착지 전에
    // 사라진 채로 비행을 마친다(= 땅에 떨어져 보이지 않고 공중에서 소멸).
    public void SetFadeAndVanish(bool _boolean)
    {
        bFadeAndVanish = _boolean;
    }

    /// <param name="_durationScale">계산된 비행시간에 곱하는 배율(궤적은 그대로). 1보다 작으면 같은 포물선을 더 빨리 난다.</param>
    public void Launch(Vector3 _start, Vector3 _end, float _height, float _totalRotation = 0f, float _durationScale = 1f)
    {
        startPos = _start;
        endPos = _end;
        height = _height;

        // 포물선의 높이에 따라서만 비행시간(duration) 동적 계산
        float gravityConstant = 15f;
        duration = 2f * Mathf.Sqrt(2f * _height / gravityConstant);
        if (duration < 0.1f)
        {
            duration = 0.1f; // 최소 비행시간 제한
        }
        duration *= _durationScale;

        trajectoryJitter = Vector3.zero;
        rotationSpeed = 0f;
        totalRotation = _totalRotation;
        elapsed = 0f;
        // 포물선 비행 중에만 그림자를 쓰는 프리팹(LogItem_ToCut)을 위해 여기서 켠다.
        SetShadowVisible(true);
        state = ItemMoveState.Launching;
        LogItemActivatedEvent?.Invoke(this);
        transform.localScale = Vector3.zero;

        // 공중에서 페이드아웃되어 사라지는 연출(버려진 아이템)도 다른 원목과 같게 아웃라인을 켠다.
        // 흐려지는 동안에는 ApplyLaunchFadeAlpha가 외곽선도 몸통과 같은 비율로 흐리게 한다.
        SetOutlineVisible(true);
        SyncOutlineTransform();

        // (예전엔 여기서 GetPropertyBlock→SetPropertyBlock을 그대로 되돌려 쓰는 no-op이 있었다. 실제 값은 바로 아래 SetShaderFloating/UpdateShadowScale이 쓴다)

        // 활성화 상태라면 등록 (OnEnable에서도 처리됨)
        if (gameObject.activeInHierarchy)
        {
            CollisionSystem.Instance?.Register(this, false);
        }

        // 보석 등급 아우라는 착지가 아니라 생성(발사) 시점부터 붙어, 포물선 비행 내내 보인다.
        PlayGemAura();
    }

    /// <param name="_shrinkStartT">원목이 줄어들기 시작하는 진행도(0~1). 멀리서 높게 날아오는 비행은 값을 키워야
    /// 도착 지점 근처에서 흡수되는 것처럼 보인다(기본 0.7은 캐릭터 -> 보관함처럼 짧은 비행 기준).</param>
    public void TransferLaunch(Vector3 _start, Vector3 _end, float _height, float _duration, Vector3 _jitter, float _rotationSpeed = 0f,
        float _shrinkStartT = 0.7f)
    {
        startPos = _start;
        endPos = _end;
        height = _height;
        duration = _duration;
        transferShrinkStartT = Mathf.Clamp(_shrinkStartT, 0.4f, 0.99f);
        trajectoryJitter = _jitter;
        rotationSpeed = _rotationSpeed;
        elapsed = 0f;
        // 포물선 비행 중에만 그림자를 쓰는 프리팹(LogItem_ToCut)을 위해 여기서 켠다.
        SetShadowVisible(true);
        state = ItemMoveState.Transferring;
        LogItemActivatedEvent?.Invoke(this);
        transform.localScale = Vector3.zero;

        if (gameObject.activeInHierarchy)
        {
            CollisionSystem.Instance?.Register(this, false);
        }
    }

    /// <param name="_shrinkStartT">원목이 줄어들기 시작하는 진행도(0~1). TransferLaunch와 같다(기본 0.7은 상자 사정권 안의 짧은 비행 기준).</param>
    public void ContainerTransferLaunch(Vector3 _start, Vector3 _end, float _height, float _duration, Vector3 _jitter, float _rotationSpeed = 0f,
        float _shrinkStartT = 0.7f)
    {
        startPos = _start;
        endPos = _end;
        height = _height;
        duration = _duration;
        transferShrinkStartT = Mathf.Clamp(_shrinkStartT, 0.4f, 0.99f);
        trajectoryJitter = _jitter;
        rotationSpeed = _rotationSpeed;
        elapsed = 0f;
        // 포물선 비행 중에만 그림자를 쓰는 프리팹(LogItem_ToCut)을 위해 여기서 켠다.
        SetShadowVisible(true);
        state = ItemMoveState.ContainerTransferring;
        LogItemActivatedEvent?.Invoke(this);
        transform.localScale = Vector3.zero;

        if (gameObject.activeInHierarchy)
        {
            CollisionSystem.Instance?.Register(this, false);
        }
    }

    public void DynamicTransferLaunch(Vector3 _start, Transform _target, float _height, float _duration, Vector3 _jitter, float _rotationSpeed = 0f)
    {
        startPos = _start;
        dynamicTarget = _target;
        endPos = _target != null ? _target.position : _start;
        height = _height;
        duration = _duration;
        trajectoryJitter = _jitter;
        rotationSpeed = _rotationSpeed;
        elapsed = 0f;
        // 포물선 비행 중에만 그림자를 쓰는 프리팹(LogItem_ToCut)을 위해 여기서 켠다.
        SetShadowVisible(true);
        state = ItemMoveState.DynamicTransferring;
        LogItemActivatedEvent?.Invoke(this);
        transform.localScale = Vector3.zero;

        if (gameObject.activeInHierarchy)
        {
            CollisionSystem.Instance?.Register(this, false);
        }
    }

    private void Awake()
    {
        CacheRenderers();
        CaptureOwnSortableRenderers();
    }

    private void OnEnable()
    {
        // Launch나 TransferLaunch가 이미 호출된 상태에서 활성화될 때만 등록
        if (state != ItemMoveState.None)
        {
            CollisionSystem.Instance?.Register(this, false);
        }
    }

    private void OnDisable()
    {
        CollisionSystem.Instance?.Unregister(this, false);
    }

    private void OnDestroy()
    {
        // 씬 전환(GameInstaller 파괴 등)으로 이 오브젝트가 사라질 때, 아직 재생 중이던 벨트 연출 트윈이
        // 이미 파괴된 Transform의 position/scale을 계속 쓰다가 DOTween 세이프 모드에 NRE로 잡히는 것을 막는다.
        // (Town -> MainMenu 전환에서 gameInstaller.Release()가 계층을 통째로 파괴하는데,
        //  카메라 상승 연출 1.8초 동안에도 벨트는 계속 돌아 0.1초짜리 퇴출 트윈이 그 순간에 물릴 수 있다)
        //
        // 여기서 죽는 트윈은 PlayBeltEnter/ExitAnimation의 순수 시각 연출뿐이고 완료 콜백이 하나도 없으므로,
        // 중간에 끊겨도 게임 로직에 영향을 주지 않는다. 각 트윈에 걸어둔 SetLink가 이미 같은 일을 하지만,
        // 링크를 빠뜨린 경로나 트윈이 추가되더라도 덮이도록 남겨두는 안전망이다.
        transform.DOKill();

        if (null != visualTransform)
        {
            visualTransform.DOKill();
        }
    }

    public override void ResetItem()
    {
        base.ResetItem();

        // 프리팹이 비활성 상태로 생성되어 Awake가 아직 안 돌았을 수도 있으므로 여기서도 확보한다
        CacheRenderers();

        StopGemShiny();
        StopGemAura();

        state = ItemMoveState.None;
        suckTarget = null;
        suckerChecker = null;
        customAcquirer = null;
        dynamicTarget = null;
        elapsed = 0;
        trajectoryJitter = Vector3.zero;
        rotationSpeed = 0f;
        totalRotation = 0f;
        bCanAcquired = true;

        // bDrop은 의도적으로 여기서 건드리지 않는다. ResetItem()은 풀 Get 시점에 불리는데,
        // LogItemPoolingManager를 쓰는 벨트/재단기 쪽(LogInBelt, LogCutter, LogProcessingManager)은
        // 생성 시 한 번 설정된 IsDropItem(false)에 의존하고 Get 이후 다시 설정하지 않는다.
        // 여기서 true로 되돌리면 그 사용처들의 동작이 함께 바뀐다.
        // 던전 드랍 아이템의 bDrop 보장은 LogItemController.OnGetLogItem에서 국소적으로 한다.
        bFadeAndVanish = false;
        // 풀에서 재사용될 때 이전 소유자(예: DropAllItem)가 남긴 구독이 새 사용처로 잘못 넘어가지 않도록 초기화
        LogItemVanishedEvent = null;
        // 벨트 연출 트윈이 걸린 적 없는 원목은 죽일 트윈이 없다(DOKill이 아무것도 하지 않는다)
        bool bKillBeltTweens = bBeltTweenStarted;
        bBeltTweenStarted = false;
        if (bKillBeltTweens)
            transform.DOKill();
        transform.localScale = Vector3.one;
        landingDampTime = landingDampDuration;
        durability = originalDurability;

        SetOutlineVisible(false);

        if (null != outlineSR)
        {
            outlineSR.SetPropertyBlock(null);
            outlineSR.color = originalOutlineColor; // FadeAndVanish 연출로 줄어든 알파 복구
        }
        else if (null != outlineStencilSR)
        {
            // 고리 한 번 구성에서는 고리 렌더러가 외곽선 색 블록을 들고 있다(ApplyOutlineColor 참고)
            outlineStencilSR.SetPropertyBlock(null);
        }

        if (null != shadowRenderer)
        {
            SetShadowFlightHeight(0f); // 그림자 색을 원래대로(알파 1 = 높이 0)

            // 페이드로 _BaseColor 알파를 깎아둔 채 풀에 반납됐을 때만 되돌린다(씬 전환으로 연출이
            // 중간에 끊기는 경로가 있어서, 페이드가 끝까지 간 시점이 아니라 여기서 복구해야 한다).
            // 페이드를 쓰지 않은 원목은 애초에 건드린 적이 없으므로 그대로 둔다.
            if (bShadowFadeApplied)
            {
                if (mpb == null) mpb = new MaterialPropertyBlock();
                shadowRenderer.GetPropertyBlock(mpb);
                mpb.SetColor(ShadowBaseColorPropertyID, shadowBaseColor);
                shadowRenderer.SetPropertyBlock(mpb);

                bShadowFadeApplied = false;
            }
        }

        // 비행 연출로 켰던 그림자를 프리팹 기본값으로 되돌린다. 이게 없으면 LogContainer로 날아갔던
        // 인스턴스가 풀에서 재사용될 때 벨트 위에서도 그림자를 달고 나온다.
        // bRenderersCached 가드: 아직 CacheRenderers()가 성공하지 못했다면 originalShadowActive는
        // 필드 초기값(true)일 뿐 프리팹 기본값이 아니므로, 그 값으로 덮어써서는 안 된다.
        if (bRenderersCached)
        {
            SetShadowVisible(originalShadowActive);
        }

        if (null != spriteRenderer)
        {
            EnsureSortingLayerIDs();
            spriteRenderer.color = originalColor;
            spriteRenderer.SetPropertyBlock(null);
            // 반짝임 값을 따로 주던 것도 없앤다(재질 사본이면 바탕 재질로)
            bBodyShinyOverride = false;
            if (true == bShinyByMaterial) ApplyBodyShiny(GetBodyBaseMaterial());
            spriteRenderer.sortingLayerID = objectsSortingLayerID;
            SetOutlineSortingLayer(objectsSortingLayerID);
        }

        // 풀 재사용 시 원목 스프라이트로 되돌아가므로 가공 상태도 함께 해제한다.
        bIsTimber = false;
        TopgradePreRoll = ETopgradePreRoll.None;
        TopgradeTicket = 0;
        TopgradeHitCount = 0;
        ProcessBundleCount = 1;

        if (null != sprite && null != spriteRenderer)
            SetBodySprite(sprite);

        if (null != visualTransform)
        {
            if (bKillBeltTweens)
                visualTransform.DOKill();
            visualTransform.localRotation = Quaternion.identity;
            visualTransform.localScale = Vector3.one;
            SyncOutlineTransform();
        }

        if (null != customSortable)
        {
            customSortable.SetHeight(0f);
        }

        if (null != shadowTransform)
        {
            shadowTransform.localScale = Vector3.one;
        }

        SetShaderFloating(false);
    }

    // 제재목 스프라이트는 이미 색이 입혀진 그림이라 색을 따로 입히지 않는다.
    // (렌더러 색은 ResetItem이 복원해 둔 originalColor = 프리팹의 흰색을 그대로 쓴다)
    public void SetTimberSprite()
    {
        bIsTimber = true;

        if (spriteRenderer != null)
        {
            // 아웃라인도 제재목 모양을 따라가야 하므로 함께 바꾼다
            SetBodySprite(timberSprite);
        }
    }

    public void ManualUpdate(float _deltaTime)
    {
        switch (state)
        {
            case ItemMoveState.Launching:
                UpdateLaunching(_deltaTime);
                break;
            case ItemMoveState.Transferring:
                UpdateTransferring(_deltaTime);
                break;
            case ItemMoveState.ContainerTransferring:
                UpdateContainerTransferring(_deltaTime);
                break;
            case ItemMoveState.DynamicTransferring:
                UpdateDynamicTransferring(_deltaTime);
                break;
            case ItemMoveState.Sucking:
                UpdateSucking(_deltaTime);
                break;
            case ItemMoveState.Dropped:
                UpdateDropped(_deltaTime);
                break;
        }

        if (bDisableCustomSortable == false && true == IsSortDueThisFrame())
        {
            customSortable.ManualLateUpdate();
            SyncOutlineStencilOrder();
            bSortedSinceInitialize = true;
        }

        // 모든 이동 상태(포물선/전송/흡입/착지)에서 아웃라인이 본체 그림을 따라가게 한 곳에서 맞춘다
        SyncOutlineTransform();

        SyncGemAura();

        SyncParticleSorting();
    }

    // 이번 프레임에 정렬 순서를 다시 맞출 차례인지. 늦추기가 허용된 루프(숲의 원목 갱신 루프) 안에서 날아가는 중일 때만 건너뛴다.
    // 풀에서 꺼낸 뒤 첫 갱신과, 멈춰 있는 상태(착지 · 대기)는 늘 맞춘다 - 착지한 프레임에 마지막 자리로 맞춰지므로 놓인 원목의 순서는 예전과 같다.
    private bool IsSortDueThisFrame()
    {
        if (false == bFlyingSortLagScope || FlyingSortInterval <= 1 || false == bSortedSinceInitialize || false == IsMoving)
        {
            return true;
        }

        return 0 == (Time.frameCount + sortPhase) % FlyingSortInterval;
    }

    // 정렬기가 자식 렌더러 전부에 같은 순서를 넣은 뒤, 스텐실 작성기(또는 고리)만 몸통보다 한 칸 앞으로 옮긴다.
    // 외곽선 렌더러가 있는 구성은 예전 그대로 외곽선 순서를 기준으로 하고(몸통과 같은 값), 없는 구성은 몸통 순서를 기준으로 한다.
    private void SyncOutlineStencilOrder()
    {
        if (outlineStencilSR == null) return;

        if (outlineSR != null)
            outlineStencilSR.sortingOrder = outlineSR.sortingOrder - 1;
        else if (spriteRenderer != null)
            outlineStencilSR.sortingOrder = spriteRenderer.sortingOrder - 1;
    }

    public void UpdateSortingOrder()
    {
        if (bDisableCustomSortable == false)
        {
            customSortable.ManualLateUpdate();
            SyncOutlineStencilOrder();
        }

        SyncOutlineTransform();
        SyncGemAura();
        SyncParticleSorting();
    }

    private void UpdateLaunching(float _deltaTime)
    {
        elapsed += _deltaTime;
        float t = Mathf.Clamp01(elapsed / duration);

        // 1. 가로 이동: 등속도(고정된 속도)로 목적지까지 이동
        Vector3 currentGroundPos = Vector3.Lerp(startPos, endPos, t);

        // 2. 높이 계산 (포물선)
        float heightOffset = -4f * height * (t - 0.5f) * (t - 0.5f) + height;

        if (visualTransform != null)
        {
            transform.position = currentGroundPos;
            visualTransform.localPosition = new Vector3(0, heightOffset, 0);
            visualTransform.localRotation = Quaternion.Euler(0, 0, totalRotation * t);

            if (customSortable != null)
            {
                customSortable.SetHeight(heightOffset);
            }

            // 3. Uniform Scale (수직 속도에 비례하여 부피감이 변함)
            // t=0.5(정점)에서 추가 스케일이 0이 되고, 시작과 끝에서 최대가 됨
            float verticalVelocity = -8f * height * (t - 0.5f) / duration;
            float pulse = Mathf.Abs(verticalVelocity) * 0.03f;
            pulse = Mathf.Min(pulse, 0.2f); // 최대 변형치 제한

            visualTransform.localScale = Vector3.one * (1f + pulse);
        }
        else
        {
            transform.position = currentGroundPos + new Vector3(0, heightOffset, 0);
        }

        UpdateShadowScale(heightOffset);

        // 4. 전체 Scale 팝업 (0.4까지 BackEaseOut 효과로 탄력 있게 커짐)
        float targetScale = 1f;
        if (t < 0.8f)
        {
            float nt = t / 0.8f;
            const float s = 2.5f; // 약간 더 과장된 탄성 계수
            float t1 = nt - 1f;
            targetScale = Mathf.Max(0, (t1 * t1 * ((s + 1f) * t1 + s) + 1f));
        }
        transform.localScale = Vector3.one * targetScale;

        // 착지 전에 서서히 사라지는 연출: VanishFadeStartT 시점부터 착지(t=1)까지 알파를 1->0으로 선형 감소
        if (bFadeAndVanish)
        {
            float fadeT;
            fadeT = t <= VanishFadeStartT ? 0f : (t - VanishFadeStartT) / (1f - VanishFadeStartT);
            ApplyLaunchFadeAlpha(1f - fadeT);
        }

        CollisionSystem.Instance?.UpdatePosition(this, transform.position);

        if (t >= 1.0f)
        {
            transform.position = GlobalPixelSnapper.Snap(endPos);
            if (visualTransform != null)
            {
                visualTransform.localPosition = Vector3.zero;
                visualTransform.localRotation = Quaternion.identity;
            }
            transform.localScale = Vector3.one;

            if (customSortable != null)
            {
                customSortable.SetHeight(0f);
            }

            UpdateShadowScale(0f);

            // 착지 시점(t=1)에는 이미 완전히 투명해진 상태이므로, 일반 착지 처리(줍기 판정/샤이니 VFX 등) 없이
            // 바로 소멸을 알리고 종료한다.
            if (bFadeAndVanish)
            {
                ApplyLaunchFadeAlpha(0f);
                state = ItemMoveState.None;
                LogItemVanishedEvent?.Invoke(this);
                return;
            }

            landingDampTime = 0f;

            state = ItemMoveState.Dropped;
            SetShaderFloating(true);
            // 다른 착지 경로와 같은 함수로 붙인다 - 이전 반짝임이 남아 있으면 먼저 정리해, 두 번 착지한 원목에
            // 루프 파티클이 참조를 잃은 채 겹쳐 남지 않게 한다(조건 vfxComponent/logState 확인도 함수 안에서 같다).
            PlayShinyEffect();
            CheckAcquireCondition();
        }
    }

    private void ApplyLaunchFadeAlpha(float _alpha)
    {
        if (spriteRenderer != null)
        {
            Color c = spriteRenderer.color;
            c.a = _alpha;
            spriteRenderer.color = c;
        }

        if (outlineSR != null)
        {
            Color c = outlineSR.color;
            c.a = _alpha;
            outlineSR.color = c;
        }
        else if (outlineStencilSR != null)
        {
            // 고리 한 번 구성(OutlineRing_LogItem / 합친 셰이더의 고리)은 렌더러 색을 읽지 않고 _OutlineColor를 그대로 칠하므로,
            // 본체와 같은 비율을 외곽선 색 알파에 곱해 넣는다. 이 블록은 ResetItem이 비우고 Initialize의 ApplyOutlineColor가 다시 채운다.
            if (mpb == null) mpb = new MaterialPropertyBlock();
            outlineStencilSR.GetPropertyBlock(mpb);

            Color c = normalOutlineColor;
            c.a *= _alpha;
            mpb.SetColor(OutlineColorPropertyID, c);

            outlineStencilSR.SetPropertyBlock(mpb);
        }

        // 그림자는 SpriteRenderer.color로 못 낮춘다. Shadow_LogItem 셰이더는 스프라이트 색의 알파를 날아가는 높이로만 읽고
        // (SetShadowFlightHeight) 최종 알파는 texColor.a * _BaseColor.a 로만 내므로, 렌더러 색으로는 그림자가 흐려지지 않는다.
        // 그래서 본체와 같은 비율을 머티리얼의 _BaseColor 알파에 곱해 넣는다.
        // (_ShadowHeightPixels와 같은 프로퍼티 블록을 쓰므로 반드시 Get -> 수정 -> Set 순서를 지킨다)
        if (shadowRenderer != null)
        {
            if (mpb == null) mpb = new MaterialPropertyBlock();
            shadowRenderer.GetPropertyBlock(mpb);

            Color c = shadowBaseColor;
            c.a *= _alpha;
            mpb.SetColor(ShadowBaseColorPropertyID, c);

            shadowRenderer.SetPropertyBlock(mpb);
            bShadowFadeApplied = true;
        }
    }

    private void UpdateTransferring(float _deltaTime)
    {
        float currentT = duration > 0 ? (elapsed / duration) : 1f;
        float speedMultiplier = 1f;

        if (currentT > 0.7f)
        {
            // 0.7f부터 가속도 적용 (도착할수록 속도 배율 증가)
            speedMultiplier = 1f + (currentT - 0.7f) * 15f;
        }

        elapsed += _deltaTime * speedMultiplier;
        float t = Mathf.Clamp01(elapsed / duration);

        // 시점과 종점은 jitter가 0이고 중간에서 최대가 되도록 (Parabolic factor: 4 * t * (1-t))
        float jitterFactor = 4f * t * (1f - t);
        Vector3 currentGroundPos = Vector3.Lerp(startPos, endPos, t) + (trajectoryJitter * jitterFactor);

        float heightOffset = -4 * height * (t - 0.5f) * (t - 0.5f) + height;

        if (visualTransform != null)
        {
            transform.position = currentGroundPos;
            visualTransform.localPosition = new Vector3(0, heightOffset, 0);
            visualTransform.Rotate(Vector3.forward, rotationSpeed * _deltaTime);

            if (customSortable != null)
            {
                customSortable.SetHeight(heightOffset);
            }
        }
        else
        {
            transform.position = currentGroundPos + new Vector3(0, heightOffset, 0);
        }

        UpdateShadowScale(heightOffset);

        // Scale 연출 (0.4까지 스프링 댐퍼(Overshoot) 효과로 커지고, transferShrinkStartT(기본 0.7)부터 작아짐)
        float targetScale = 1f;
        if (t < 0.4f)
        {
            float nt = t / 0.4f;
            const float s = 1.70158f; // BackEaseOut 탄성 계수
            float t1 = nt - 1f;
            // (t-1)^2 * ((s+1)(t-1) + s) + 1 공식 적용
            targetScale = Mathf.Max(0, (t1 * t1 * ((s + 1f) * t1 + s) + 1f));
        }
        else if (t > transferShrinkStartT)
        {
            float nt = (t - transferShrinkStartT) / (1f - transferShrinkStartT);
            targetScale = 1f - nt;
        }

        transform.localScale = Vector3.one * targetScale;

        CollisionSystem.Instance?.UpdatePosition(this, transform.position);

        if (t >= 1.0f)
        {
            transform.position = GlobalPixelSnapper.Snap(endPos);
            if (visualTransform != null) visualTransform.localPosition = Vector3.zero;

            visualTransform.rotation = Quaternion.identity;

            UpdateShadowScale(0f);

            state = ItemMoveState.Dropped;
            SetShaderFloating(true);

            // 벨트/컨테이너에 안착했을 때도 보석 등급이면 반짝임을 붙인다(제재목 포함).
            PlayShinyEffect();
        }
    }

    private void UpdateContainerTransferring(float _deltaTime)
    {
        float currentT = duration > 0 ? (elapsed / duration) : 1f;
        float speedMultiplier = 1f;

        if (currentT > 0.7f)
        {
            // 오프로드 컨테이너 전용: 가속도를 대폭 완화 (15f -> 3f)하여 끊김 현상 방지
            speedMultiplier = 1f + (currentT - 0.7f) * 3f;
        }

        elapsed += _deltaTime * speedMultiplier;
        float t = Mathf.Clamp01(elapsed / duration);

        float jitterFactor = 4f * t * (1f - t);
        Vector3 currentGroundPos = Vector3.Lerp(startPos, endPos, t) + (trajectoryJitter * jitterFactor);

        float heightOffset = -4 * height * (t - 0.5f) * (t - 0.5f) + height;

        if (visualTransform != null)
        {
            transform.position = currentGroundPos;
            visualTransform.localPosition = new Vector3(0, heightOffset, 0);
            visualTransform.Rotate(Vector3.forward, rotationSpeed * _deltaTime);

            if (customSortable != null)
            {
                customSortable.SetHeight(heightOffset);
            }
        }
        else
        {
            transform.position = currentGroundPos + new Vector3(0, heightOffset, 0);
        }

        UpdateShadowScale(heightOffset);

        // Scale 연출 동일하게 적용 (transferShrinkStartT(기본 0.7)부터 작아짐)
        float targetScale = 1f;
        if (t < 0.4f)
        {
            float nt = t / 0.4f;
            const float s = 1.70158f;
            float t1 = nt - 1f;
            targetScale = Mathf.Max(0, (t1 * t1 * ((s + 1f) * t1 + s) + 1f));
        }
        else if (t > transferShrinkStartT)
        {
            float nt = (t - transferShrinkStartT) / (1f - transferShrinkStartT);
            targetScale = 1f - nt;
        }

        transform.localScale = Vector3.one * targetScale;

        CollisionSystem.Instance?.UpdatePosition(this, transform.position);

        if (t >= 1.0f)
        {
            transform.position = GlobalPixelSnapper.Snap(endPos);
            if (visualTransform != null) visualTransform.localPosition = Vector3.zero;
            visualTransform.rotation = Quaternion.identity;

            UpdateShadowScale(0f);

            state = ItemMoveState.Dropped;
            SetShaderFloating(true);

            // 벨트/컨테이너에 안착했을 때도 보석 등급이면 반짝임을 붙인다(제재목 포함).
            PlayShinyEffect();
        }
    }

    private void UpdateDynamicTransferring(float _deltaTime)
    {
        if (dynamicTarget == null)
        {
            state = ItemMoveState.Dropped;
            // 다른 착지 경로와 맞춰, 보석 등급이면 셰이더 샤이니를 다시 켜준다
            SetShaderFloating(true);
            
            if (vfxComponent != null && particleEffect != null)
            {
                vfxComponent.Stop(particleEffect, false);
            }
            return;
        }

        float currentT = duration > 0 ? (elapsed / duration) : 1f;
        float speedMultiplier = 1f;

        if (currentT > 0.7f)
        {
            speedMultiplier = 1f + (currentT - 0.7f) * 3f;
        }

        elapsed += _deltaTime * speedMultiplier;
        float t = Mathf.Clamp01(elapsed / duration);

        // 타겟 위치로 계속 업데이트
        endPos = dynamicTarget.position;

        float jitterFactor = 4f * t * (1f - t);
        Vector3 currentGroundPos = Vector3.Lerp(startPos, endPos, t) + (trajectoryJitter * jitterFactor);

        float heightOffset = -4 * height * (t - 0.5f) * (t - 0.5f) + height;

        if (visualTransform != null)
        {
            transform.position = currentGroundPos;
            visualTransform.localPosition = new Vector3(0, heightOffset, 0);
            visualTransform.Rotate(Vector3.forward, rotationSpeed * _deltaTime);

            if (customSortable != null)
            {
                customSortable.SetHeight(heightOffset);
            }
        }
        else
        {
            transform.position = currentGroundPos + new Vector3(0, heightOffset, 0);
        }

        UpdateShadowScale(heightOffset);

        // Scale 연출 동일하게 적용
        float targetScale = 1f;
        if (t < 0.4f)
        {
            float nt = t / 0.4f;
            const float s = 1.70158f;
            float t1 = nt - 1f;
            targetScale = Mathf.Max(0, (t1 * t1 * ((s + 1f) * t1 + s) + 1f));
        }
        else if (t > 0.7f)
        {
            float nt = (t - 0.7f) / 0.3f;
            targetScale = 1f - nt;
        }

        transform.localScale = Vector3.one * targetScale;

        CollisionSystem.Instance?.UpdatePosition(this, transform.position);

        if (t >= 1.0f)
        {
            transform.position = GlobalPixelSnapper.Snap(endPos);
            if (visualTransform != null) visualTransform.localPosition = Vector3.zero;
            visualTransform.rotation = Quaternion.identity;

            UpdateShadowScale(0f);

            state = ItemMoveState.Dropped;
            SetShaderFloating(true);

            // 벨트/컨테이너에 안착했을 때도 보석 등급이면 반짝임을 붙인다(제재목 포함).
            PlayShinyEffect();
        }
    }

    /// <summary>
    /// 캐릭터(또는 NPC)에게 흡수되어 사라지는 순간. 소유자에게 알리기 직전에, "수종 개량"으로
    /// 바뀐 수종의 겉모습을 여기서야 반영한다.
    ///
    /// <b>겉모습을 이 시점까지 미루는 이유</b> - 바닥에 떨어져 있는 동안은 물론이고 캐릭터로 빨려
    /// 들어오는 동안에도 원래 수종 그대로 보여야 한다. 여기서의 렌더러 쓰기는 화면에 나타나지
    /// 않는다. 알림을 받은 LogItemController가 곧바로 풀에 반납하므로(TryReleaseLogItem) 같은
    /// 프레임 안에 사라지고, 그 사이에 렌더링되는 프레임이 없다.
    ///
    /// <b>그래도 스프라이트는 갱신해야 한다</b> - 인벤토리에 담기는 ItemData가 이 값을 그대로
    /// 복사해 가므로(ItemData.CopyFrom이 sprite/color를 가져간다), 건너뛰면 가방과 UI에 개량 전
    /// 수종이 남는다. 그래서 "안 보이는 렌더러 쓰기"가 아니라 "데이터 갱신"이 본체다.
    /// </summary>
    private void NotifyAcquired()
    {
        // currentTypeData가 originalTypeData와 다르면 개량이 실제로 일어난 것이다
        // (담지 못해 되돌린 경우 ChangeSpecies(originalTypeData)로 다시 같아진다).
        if (currentTypeData != originalTypeData)
        {
            ApplySpeciesVisual();
        }

        LogItemAcquired?.Invoke(this);
    }

    private void UpdateSucking(float _deltaTime)
    {
        if (suckTarget == null || (character != null && character.bDead))
        {
            suckTarget = null;
            transform.localScale = Vector3.one;
            if (visualTransform != null) visualTransform.localScale = Vector3.one;
            state = ItemMoveState.Dropped;

            // 흡수되기 전에 중단됐으므로 아직 먹은 게 아니다. "수종 개량"은 흡수되는 순간에만
            // 확정되어야 하므로(NotifyAcquired) 여기서 원래 수종으로 되돌린다. 되돌리지 않으면
            // 바닥에 원래 수종으로 보이면서 속은 개량된 원목이 남는다.
            // 겉모습은 애초에 손대지 않았으므로 데이터만 되돌리면 끝이다.
            if (currentTypeData != originalTypeData)
            {
                ChangeSpecies(originalTypeData);
            }

            // 다른 착지 경로와 맞춰, 보석 등급이면 셰이더 샤이니를 다시 켜준다
            SetShaderFloating(true);

            if (vfxComponent != null && logState > LogState.Normal)
            {
                particleEffect = vfxComponent.Play("Shiny", transform.position, transform.rotation, transform);
                if (particleEffect != null) particleEffect.transform.localScale = Vector3.one;
            }

            PlayGemAura();

            return;
        }

        elapsed += _deltaTime;

        Vector3 targetPos = suckTarget.position;
        Vector3 diff = targetPos - transform.position;
        float sqrDistance = diff.sqrMagnitude;

        // 프레임 드랍 방어 가드: 다음 이동 거리가 남은 거리보다 크거나 같다면 오버슈트 방지를 위해 바로 획득 처리
        if (suckSpeed > 0f)
        {
            float nextMoveStep = suckSpeed * _deltaTime;
            if (nextMoveStep * nextMoveStep >= sqrDistance)
            {
                transform.position = targetPos;
                NotifyAcquired();

                return;
            }
        }

        // 도착 조건: 거리가 가깝고 타겟을 향해 이동 중일 때
        if (suckSpeed > 0f && sqrDistance < (MinAcquireDist * MinAcquireDist))
        {
            NotifyAcquired();

            return;
        }

        // 가속도 계산: 튕김 구간과 흡수 구간 분리 및 탄력적 가속 적용
        if (suckSpeed < 0f)
        {
            // 뒤로 튕기는 구간 (기존 가속 30f에서 24f로 완화하여 튕김 모션 확보)
            suckSpeed += (SuckAccel * 2.0f) * _deltaTime;
        }
        else
        {
            // 튕김이 끝나고 본격적으로 전진하기 시작하는 첫 프레임 감지
            if (!bSuckAccelerating)
            {
                bSuckAccelerating = true;
                elapsed = 0f; // 스프링 댐핑 애니메이션 리셋
            }

            // 끌려갈 때 속도가 빨라질수록 가속도도 기하급수적으로 증가하는 탄성 가속
            float dynamicAccel = SuckAccel * 2.5f * (1f + suckSpeed * 0.15f);
            suckSpeed += dynamicAccel * _deltaTime;

            // 가속도 폭발 방지 (최대 속도 제한)
            suckSpeed = Mathf.Min(suckSpeed, 35f);
        }

        // 타겟 방향으로 부드럽게 이동
        Vector3 dir = diff.normalized;
        transform.position += dir * suckSpeed * _deltaTime;

        if (visualTransform != null)
        {
            visualTransform.localPosition = Vector3.Lerp(visualTransform.localPosition, Vector3.zero, _deltaTime * 10f);

            visualTransform.localScale = Vector3.one;

            if (customSortable != null)
            {
                customSortable.SetHeight(visualTransform.localPosition.y);
            }

            UpdateShadowScale(visualTransform.localPosition.y);
        }

        // 타겟에 매우 가까워지면 전체 스케일 축소 (최소 0.25 유지)
        if (suckSpeed > 0f && sqrDistance < (1.5f * 1.5f))
        {
            float distance = Mathf.Sqrt(sqrDistance);
            float scaleT = distance / 1.5f;
            scaleT = Mathf.Max(0.35f, scaleT);
            transform.localScale = Vector3.one * scaleT;
        }

        CollisionSystem.Instance?.UpdatePosition(this, transform.position);
    }

    private void UpdateDropped(float _deltaTime)
    {
        if (visualTransform != null)
        {
            // 셰이더 연동용 기본값 설정 (CPU 연산 없음)
            // 흡입 취소/동적 전송 실패 등 착지 블록을 거치지 않고 Dropped로 들어오는 경로가 있어 매 프레임 되돌리는 동작을 유지한다.
            visualTransform.localPosition = Vector3.zero;
            if (customSortable != null)
            {
                customSortable.SetHeight(0f);
            }
            UpdateShadowScale(0f);

            // 착지 후 스프링 댐퍼 쫀득한 Scale 연출
            if (landingDampTime < landingDampDuration)
            {
                landingDampTime += _deltaTime;

                // 스프링 댐퍼 감쇠 코사인파 (착지 시 찌그러진 상태에서 시작하여 진동 감쇠)
                float freq = 25f; // 진동 속도
                float decay = 7f; // 감쇠율
                float amp = 0.4f; // 최초 충격 변형량

                float springEffect = Mathf.Cos(landingDampTime * freq) * Mathf.Exp(-landingDampTime * decay) * amp;

                // Squash & Stretch: 수평(X)은 늘어나고 수직(Y)은 찌그러짐
                visualTransform.localScale = new Vector3(1f + springEffect, 1f - springEffect, 1f);

                if (landingDampTime >= landingDampDuration)
                {
                    visualTransform.localScale = Vector3.one;
                    LogItemDeActivatedEvent?.Invoke(this);
                }
            }
            else
            {
                visualTransform.localScale = Vector3.one;
            }
        }
    }

    /// <summary>
    /// 흡입 가능 여부를 판정하고, 가능하면 그 자리에서 흡입을 시작한다.
    ///
    /// <b>재시도 주기는 이 아이템이 아니라 Character가 쥐고 있다.</b> 여기서 실패하면 suckTarget을
    /// 비우므로 아이템이 스스로 다시 검사하는 일은 없고, Character의 아이템 감지 틱
    /// (itemDetectionInterval = 0.2초)이 반경 안의 원목 전부에 SetSuckTarget을 다시 걸어준다.
    /// 예전에 UpdateDropped 꼬리에 있던 0.15초 자체 재검사 타이머는 그래서 죽은 코드였다 -
    /// Dropped인 동안 suckTarget이 항상 null이라 그 앞의 가드에서 100% 조기 반환했다. 지웠다.
    /// </summary>
    private void CheckAcquireCondition()
    {
        IInventoryChecker checker = suckerChecker ?? inventoryChecker;

        if (suckTarget != null && checker != null)
        {
            // 수종 개량("수종 개량" 특성)은 반드시 CanAcquired()보다 먼저 끝나야 한다. 공간 검사와
            // 자리 예약이 수종을 보고 이뤄지므로, 검사 뒤에 바꾸면 "소나무 자리를 예약해두고
            // 자작나무를 담는" 어긋남이 생겨 예약이 샌다.
            // 겉모습은 여기서 건드리지 않는다. 바닥에 있는 동안은 물론이고 캐릭터로 날아오는
            // 동안에도 원래 수종 그대로 보여야 하며, 실제로 흡수되어 사라지는 순간에야 바뀐다
            // (NotifyAcquired).
            TreeType originalTreeType = treeType;
            speciesImprovementProvider?.ApplySpeciesImprovement(this);

            if (checker.CanAcquired(this) && bCanAcquired == true)
            {
                StartSucking(suckTarget);

                return;
            }

            // 못 담았다면 아직 먹은 게 아니다. 인벤토리가 꽉 찬 채로 옆을 스쳐 지나갔을 뿐인데
            // 바닥의 원목이 다른 수종으로 변해 있으면 안 되므로 원래 수종으로 되돌린다.
            // 겉모습은 애초에 손대지 않았으므로 데이터만 되돌리면 끝이다.
            if (treeType != originalTreeType)
            {
                ChangeSpecies(originalTypeData);
            }
        }

        suckTarget = null;
    }

    public override void SetSuckTarget(Transform _target)
    {
        if (state != ItemMoveState.Dropped || !bDrop || bCanAcquired == false) return;

        suckTarget = _target;
        // 특정 소비자 지정 없이 호출된 경우(플레이어 경로) 이전에 남아있을 수 있는
        // NPC용 checker/acquirer를 지워 전역 inventoryChecker/이벤트 체인으로 되돌린다
        suckerChecker = null;
        customAcquirer = null;

        if (state == ItemMoveState.Dropped)
        {
            CheckAcquireCondition();
        }
    }

    /// <summary>
    /// 특정 소비자(NPC 등)를 지정해 흡입을 시도합니다. 전역 inventoryChecker/이벤트 체인을 타지 않고
    /// 지정된 checker/acquirer로만 습득 여부를 판단하고 귀속시킵니다.
    /// </summary>
    public void SetSuckTarget(Transform _target, IInventoryChecker _checker, IItemAcquirer _acquirer)
    {
        if (state != ItemMoveState.Dropped || !bDrop || bCanAcquired == false) return;

        suckTarget = _target;
        suckerChecker = _checker;
        customAcquirer = _acquirer;

        if (state == ItemMoveState.Dropped)
        {
            CheckAcquireCondition();
        }
    }

    private void StartSucking(Transform _target)
    {
        if (vfxComponent != null && particleEffect != null)
        {
            vfxComponent.Stop(particleEffect, false);
        }

        StopGemAura();

        suckTarget = _target;
        suckSpeed = -5.0f; // 뒤로 튕기는 동작을 더 크게 하기 위해 초기 음수 속도 상향
        elapsed = 0f;
        bSuckAccelerating = false; // 플래그 초기화
        state = ItemMoveState.Sucking;
        SetShaderFloating(false);
        LogItemActivatedEvent?.Invoke(this);
    }

    /// <summary>
    /// 지금 습득 대상이 될 수 있는지. 교체·DropAllItem이 흘리는 연출 원목과 정리 중인 원목은 false다.
    /// </summary>
    public bool CanBeAcquired => bCanAcquired;

    public void SetbCanAcquired(bool _boolean)
    {
        bCanAcquired = _boolean;
    }

    private void UpdateShadowScale(float _heightOffset)
    {
        if (shadowTransform == null) return;

        float shadowScale = Mathf.Max(0.3f, 1f - (_heightOffset * 0.25f));
        shadowTransform.localScale = new Vector3(shadowScale, shadowScale, 1f);

        // Dropped 상태에서는 그림자의 높이-프레임 판정(둥둥 뜨는 움직임 포함)이 Shadow_LogItem 셰이더 내부에서
        // 전부 처리되므로(CPU 연산 없음), 여기서 프로퍼티 블록을 갱신하지 않는다.
        if (state == ItemMoveState.Dropped || shadowRenderer == null) return;

        // 실제 월드 높이(height)는 던지기마다 제각각 크기 때문에 그대로 픽셀로 환산하면 3번 프레임에
        // 순식간에 도달해 버린다(대부분의 비행 구간에서 3번 프레임에 "무작정" 고정). 대신 이번 비행의
        // 정점(height) 대비 진행률로 정규화해서, 솟아오를 때 1->2->3, 떨어질 때 3->2->1로 자연스럽게
        // 전환되고 착지 순간(heightOffset=0)에는 항상 1번 프레임으로 정확히 이어지도록 한다.
        float normalizedHeight = height > 0.0001f ? Mathf.Clamp01(_heightOffset / height) : 0f;
        float shadowHeightPixels = normalizedHeight * shadowFlightPixelScale;

        SetShadowFlightHeight(shadowHeightPixels);
    }

    /// <summary>
    /// 그림자 셰이더(Shadow_LogItem)에 날아가는 높이(픽셀, 0 이상)를 넘긴다. 예전에는 렌더러별 속성 블록(_ShadowHeightPixels)으로 넘겼는데,
    /// 블록 내용이 원목마다 달라 날아가는 원목의 그림자가 하나씩 따로 그려졌다(날아가는 원목 270개일 때 그리기 준비 약 0.9ms).
    /// 스프라이트 색은 렌더러마다 달라도 함께 그려지므로 알파에 담는다: 알파 1 = 0픽셀, 알파 0.2 = 2.5픽셀 이상.
    /// 셰이더는 2.5픽셀 이상이면 언제나 마지막 그림자 프레임을 고르므로(둥둥 값이 -1 이상) 잘라도 결과가 같다.
    /// 속성 블록은 없애지 않는다 - 모든 원목 그림자가 같은 내용(_ShadowHeightPixels = 0, InitializeShadowFrames)을 들고 있어야
    /// 엔진이 예전과 같은 길로 그린다(블록을 비우면 그림자 그림이 달라지는 것을 화면 대조로 확인했다).
    /// 그림자 셰이더는 스프라이트 색을 이 용도로만 읽는다. 그림자를 흐리게 하려면 색이 아니라 _BaseColor를 써야 한다(ApplyLaunchFadeAlpha).
    /// </summary>
    private void SetShadowFlightHeight(float _pixels)
    {
        if (shadowRenderer == null) return;

        float alpha = 1f - ShadowHeightAlphaSpan * (Mathf.Min(_pixels, ShadowHeightMaxPixels) / ShadowHeightMaxPixels);
        if (alpha == shadowHeightAlphaWritten) return;

        shadowRenderer.color = new Color(originalShadowColor.r, originalShadowColor.g, originalShadowColor.b, alpha);
        shadowHeightAlphaWritten = alpha;
    }

    // 그림자용 4프레임 스프라이트의 UV 사각형을 계산해 셰이더에 1회 전달한다(스폰/재사용 시 1회만 실행).
    // Dropped 상태의 둥둥 뜨는 애니메이션에 따른 프레임 선택은 Shadow_LogItem 셰이더가 LogItem 본체와 동일한
    // 사인파 공식으로 직접 계산하므로, 매 프레임 CPU 개입이 전혀 없다.
    private void InitializeShadowFrames()
    {
        if (shadowRenderer == null) return;

        shadowRenderer.sprite = shadowSprite_0 != null ? shadowSprite_0 : shadowRenderer.sprite;

        // 모든 LogItem이 같은 그림자 스프라이트시트를 공유하므로, 프레임 Rect는 인스턴스별이 아니라
        // 공유 머티리얼에 직접 굽는다(인스턴싱 버퍼로 개별 전달했을 때의 신뢰성 문제를 피하기 위함).
        Material sharedShadowMaterial = shadowRenderer.sharedMaterial;
        if (sharedShadowMaterial != null && initializedShadowMaterials.Add(sharedShadowMaterial))
        {
            sharedShadowMaterial.SetVector(ShadowFrameRect0PropertyID, GetSpriteUVRect(shadowSprite_Minus1));
            sharedShadowMaterial.SetVector(ShadowFrameRect1PropertyID, GetSpriteUVRect(shadowSprite_0));
            sharedShadowMaterial.SetVector(ShadowFrameRect2PropertyID, GetSpriteUVRect(shadowSprite_1));
            sharedShadowMaterial.SetVector(ShadowFrameRect3PropertyID, GetSpriteUVRect(shadowSprite_2Plus));

            // Shadow 오브젝트가 본체(Animator)와 다른 로컬 오프셋을 가질 수 있으므로, 셰이더가 본체와 동일한
            // 월드 기준점으로 둥둥 뜨는 위상을 계산할 수 있도록 그 오프셋을 전달한다(회전/스케일 없는 형제 관계 전제).
            Vector3 localOffset = shadowTransform != null ? shadowTransform.localPosition : Vector3.zero;
            sharedShadowMaterial.SetVector(ShadowLocalOffsetPropertyID, new Vector4(localOffset.x, localOffset.y, 0f, 0f));
        }

        // 날아가는 높이는 스프라이트 색의 알파로 넘긴다(SetShadowFlightHeight). 블록의 _ShadowHeightPixels는 언제나 0으로 둔다 -
        // 모든 원목 그림자의 블록 내용이 같아야 함께 그려진다.
        if (mpb == null) mpb = new MaterialPropertyBlock();
        shadowRenderer.GetPropertyBlock(mpb);
        mpb.SetFloat(ShadowHeightPixelsPropertyID, 0f);
        shadowRenderer.SetPropertyBlock(mpb);
        SetShadowFlightHeight(0f);
    }

    private static Vector4 GetSpriteUVRect(Sprite _sprite)
    {
        if (_sprite == null || _sprite.texture == null) return new Vector4(0f, 0f, 1f, 1f);

        Rect r = _sprite.textureRect;
        float texWidth = _sprite.texture.width;
        float texHeight = _sprite.texture.height;

        return new Vector4(r.xMin / texWidth, r.yMin / texHeight, r.xMax / texWidth, r.yMax / texHeight);
    }

    public void SetHeight(float _height)
    {
        customSortable.SetHeight(_height);
    }

    /// <summary>
    /// 그림자 노출을 켜고 끈다. 그림자를 비활성으로 두는 프리팹(LogItem_ToCut)이 포물선 비행 동안에만
    /// 그림자를 쓰기 위한 것으로, 각 Launch에서 켜고 ResetItem()이 프리팹 기본값으로 되돌린다.
    /// 그림자가 항상 켜져 있는 LogItem 프리팹에서는 사실상 아무 일도 하지 않는다.
    /// </summary>
    public void SetShadowVisible(bool _visible)
    {
        if (shadow == null || shadow.activeSelf == _visible) return;

        shadow.SetActive(_visible);
    }

    public void SetFlyingItemSortingLayer()
    {
        EnsureSortingLayerIDs();
        spriteRenderer.sortingLayerID = flyingItemSortingLayerID;
        // 아웃라인이 Objects 레이어에 남으면 본체와 다른 레이어에 그려져 상자 등에 가려진다
        SetOutlineSortingLayer(flyingItemSortingLayerID);
    }

    private void SetOutlineSortingLayer(int _sortingLayerID)
    {
        if (outlineSR != null) outlineSR.sortingLayerID = _sortingLayerID;
        if (outlineStencilSR != null) outlineStencilSR.sortingLayerID = _sortingLayerID;
    }

    private void SetOutlineVisible(bool _visible)
    {
        if (outlineObj == null || outlineObj.activeSelf == _visible) return;

        outlineObj.SetActive(_visible);
    }

    // 아웃라인은 본체(visualTransform)의 형제라 상속받지 못하므로, 본체의 로컬 변형을 그대로 복사한다
    /// <summary>bOutlineUnderVisual을 바꾼 뒤 이 원목의 고리 오브젝트 자리를 다시 맞춘다(비교·진단용).</summary>
    public void RefreshOutlineParenting()
    {
        ApplyOutlineParenting();
    }

    // 외곽선 고리 오브젝트를 몸통 그림(visualTransform)의 자식으로 둔다(본편만). 프리팹에서는 둘이 형제라 움직이는 원목마다 매 프레임
    // 위치 · 회전 · 크기를 몸통 그림에서 베껴 써야 했다(SyncOutlineTransform). 자식이면 엔진이 따라 움직여 주므로 그 쓰기가 필요 없고 그림은 같다
    // (형제일 때 베껴 쓴 값 = 자식일 때의 제자리). 고리 한 번 구성이고 둘이 같은 부모 아래일 때만 옮긴다.
    private void ApplyOutlineParenting()
    {
        if (outlineObj == null || visualTransform == null) return;
        if (outlineTransform == null) outlineTransform = outlineObj.transform;

        bool bWant = true == bOutlineUnderVisual && null == outlineSR && null != outlineStencilSR;
        if (bWant == bOutlineParented) return;

        if (true == bWant)
        {
            if (false == ReferenceEquals(outlineTransform.parent, visualTransform.parent)) return;

            outlineOriginalParent = outlineTransform.parent;
            outlineTransform.SetParent(visualTransform, false);
            outlineTransform.localPosition = Vector3.zero;
            outlineTransform.localRotation = Quaternion.identity;
            outlineTransform.localScale = Vector3.one;
            bOutlineParented = true;
        }
        else
        {
            outlineTransform.SetParent(outlineOriginalParent, false);
            bOutlineParented = false;
            SyncOutlineTransform();
        }
    }

    private void SyncOutlineTransform()
    {
        // 고리가 몸통 그림의 자식이면 따라 움직이므로 맞출 것이 없다(ApplyOutlineParenting)
        if (true == bOutlineParented) return;
        if (outlineObj == null || visualTransform == null) return;

        if (outlineTransform == null) outlineTransform = outlineObj.transform;
        outlineTransform.localPosition = visualTransform.localPosition;
        outlineTransform.localRotation = visualTransform.localRotation;
        outlineTransform.localScale = visualTransform.localScale;
    }

    private TweenCallback GetSyncOutlineCallback()
    {
        if (syncOutlineCallback == null)
            syncOutlineCallback = SyncOutlineTransform;

        return syncOutlineCallback;
    }

    // 본체와 아웃라인(스텐실 포함)은 항상 같은 스프라이트를 써야 테두리가 모양에 맞는다
    private void SetBodySprite(Sprite _sprite)
    {
        spriteRenderer.sprite = _sprite;
        if (outlineStencilSR != null)
            outlineStencilSR.sprite = _sprite;
        if (outlineSR != null)
            outlineSR.sprite = _sprite;
    }

    private void SetShaderFloating(bool _enable)
    {
        // GPU 인스턴싱(SRP Batcher) 유지를 위해 MaterialPropertyBlock 사용을 제거하고 셰이더 내부 연산으로 대체함
        // outlineSR은 _OutlineColor를 인스턴스 프로퍼티 블록에 유지해야 하므로 여기서 초기화하지 않는다
        // 샤이니 효과는 Dropped 상태이면서 logState가 Normal보다 높을 때만 노출되어야 하므로 원목마다 따로 제어한다(아래 재질 사본)
        bool shinyEnabled = _enable && logState > LogState.Normal;

        if (spriteRenderer != null)
        {
            float shinyValue = shinyEnabled ? 1f : 0f;
            // 본체에 따로 줄 값은 _ShinyEnabled 하나뿐이다. 그 값이 바탕 재질 값과 같으면 따로 줄 것이 없고, 다르면 그 값을 준다.
            // 예전에는 다른 값을 속성 블록으로 줬는데, 블록이 걸린 렌더러는 SRP Batcher 밖에서 하나씩 그려져 마을 제재소 원목처럼
            // 반짝이는 원목이 많은 장면에서 비쌌다. 지금은 같은 값을 담은 재질 사본(바탕 재질 하나당 값별 하나, 모든 원목이 같이 씀)으로
            // 바꿔 끼운다. 셰이더가 받는 값이 같아 그림은 그대로다(bShinyByMaterial, ApplyBodyShiny 참고).
            Material bodyBase = GetBodyBaseMaterial();
            bBodyShinyOverride = false == (bodyBase != null && bodyBase.HasFloat(ShinyEnabledPropertyID) && bodyBase.GetFloat(ShinyEnabledPropertyID) == shinyValue);
            bodyShinyOverrideValue = shinyValue;
            ApplyBodyShiny(bodyBase);
        }
        // 고리 한 번 구성(outlineSR 없음)에서는 작성기 자리의 렌더러가 외곽선 색 블록을 들고 있으므로 비우지 않는다
        if (outlineStencilSR != null && outlineSR != null) outlineStencilSR.SetPropertyBlock(null);
    }

    /// <summary>bMergedRingShader를 바꾼 뒤 이 원목의 재질을 다시 맞춘다(비교·진단용).</summary>
    public void RefreshRingMergeMaterials()
    {
        ApplyRingMergeMaterials();
    }

    // 몸통과 외곽선 고리가 같은 셰이더를 쓰게 재질을 바꿔 끼운다(본편만). 두 렌더러가 번갈아 그려질 때 셰이더를 갈아 끼우지 않게 하려는 것이고
    // 그림은 같다(LogItemBodyRingMerged.shader 머리말 참고). 재질 값(외곽선 색 · 반짝임)은 프리팹 재질과 같게 옮겨 두므로 속성 블록 판단도 그대로다.
    private void ApplyRingMergeMaterials()
    {
        // 외곽선을 고리 한 번으로 그리는 구성(outlineSR 없음)만 해당한다
        if (null == spriteRenderer || null == outlineStencilSR || null != outlineSR) return;

        if (false == bPrefabRingMaterialsCaptured)
        {
            // 반짝임 사본이 끼워져 있으면 그 바탕 재질을 잡는다
            prefabBodyMaterial = GetBodyBaseMaterial();
            prefabRingMaterial = outlineStencilSR.sharedMaterial;
            bPrefabRingMaterialsCaptured = true;
        }

        Material body = prefabBodyMaterial;
        Material ring = prefabRingMaterial;
        if (true == bMergedRingShader)
        {
            Material mergedBody = GetMergedRingMaterial(prefabBodyMaterial, false);
            Material mergedRing = GetMergedRingMaterial(prefabRingMaterial, true);
            // 둘 다 합친 셰이더여야 뜻이 있다
            if (null != mergedBody && null != mergedRing)
            {
                body = mergedBody;
                ring = mergedRing;
            }
        }

        // 반짝임 값을 따로 주고 있으면 새 바탕 재질의 같은 값 사본으로(예전 블록은 재질을 바꿔도 남아 있었다)
        Material bodyWant = true == bShinyByMaterial ? GetBodyMaterialFor(body) : body;
        if (false == ReferenceEquals(spriteRenderer.sharedMaterial, bodyWant)) spriteRenderer.sharedMaterial = bodyWant;
        if (false == ReferenceEquals(outlineStencilSR.sharedMaterial, ring)) outlineStencilSR.sharedMaterial = ring;
    }

    /// <summary>bShinyByMaterial을 바꾼 뒤 이 원목의 몸통 반짝임 표현을 다시 맞춘다(비교·진단용).</summary>
    public void RefreshShinyMode()
    {
        ApplyBodyShiny(GetBodyBaseMaterial());
    }

    // 몸통의 바탕 재질(반짝임 사본이 끼워져 있으면 그 사본의 원래 재질)
    private Material GetBodyBaseMaterial()
    {
        Material current = null != spriteRenderer ? spriteRenderer.sharedMaterial : null;
        if (null != current && shinyVariantBaseMaterials.TryGetValue(current, out Material baseMaterial) && null != baseMaterial) return baseMaterial;
        return current;
    }

    // 바탕 재질에 이 원목의 반짝임 값을 얹은 재질(따로 줄 값이 없으면 바탕 재질 그대로).
    // 셰이더에 _ShinyEnabled가 없으면(마을 제재소 원목의 Custom-Sprite-Default-NoSnap) 어떤 값을 줘도 그림에 닿지 않으므로 바탕 재질 그대로다.
    // 예전에는 이런 몸통에도 블록을 걸어 반짝이는 등급(황금 이상)의 제재소 원목이 모두 SRP Batcher 밖에서 하나씩 그려졌다.
    private Material GetBodyMaterialFor(Material _base)
    {
        if (false == bBodyShinyOverride || null == _base || false == _base.HasFloat(ShinyEnabledPropertyID)) return _base;

        Dictionary<Material, Material> map = bodyShinyOverrideValue > 0.5f ? shinyOnMaterials : shinyOffMaterials;
        // 플레이를 다시 시작해 지워진 사본은 다시 만든다
        if (map.TryGetValue(_base, out Material variant) && null != variant) return variant;

        variant = new Material(_base);
        variant.SetFloat(ShinyEnabledPropertyID, bodyShinyOverrideValue);
        variant.name = _base.name + (bodyShinyOverrideValue > 0.5f ? " (Shiny)" : " (ShinyOff)");
        map[_base] = variant;
        shinyVariantBaseMaterials[variant] = _base;
        return variant;
    }

    // 지금 반짝임 상태(bBodyShinyOverride · bodyShinyOverrideValue)를 몸통에 반영한다
    private void ApplyBodyShiny(Material _base)
    {
        if (null == spriteRenderer) return;

        if (true == bShinyByMaterial)
        {
            Material want = GetBodyMaterialFor(_base);
            if (null != want && false == ReferenceEquals(spriteRenderer.sharedMaterial, want)) spriteRenderer.sharedMaterial = want;
            if (spriteRenderer.HasPropertyBlock()) spriteRenderer.SetPropertyBlock(null);
            return;
        }

        // 예전 방식: 바탕 재질 + 속성 블록
        if (null != _base && false == ReferenceEquals(spriteRenderer.sharedMaterial, _base)) spriteRenderer.sharedMaterial = _base;
        if (false == bBodyShinyOverride)
        {
            spriteRenderer.SetPropertyBlock(null);
        }
        else
        {
            if (mpb == null) mpb = new MaterialPropertyBlock();
            spriteRenderer.GetPropertyBlock(mpb);
            mpb.SetFloat(ShinyEnabledPropertyID, bodyShinyOverrideValue);
            spriteRenderer.SetPropertyBlock(mpb);
        }
    }

    // 프리팹 재질에 대응하는 합친 셰이더 재질(없으면 만든다). 합칠 수 없으면 null.
    private static Material GetMergedRingMaterial(Material _source, bool _bRing)
    {
        if (null == _source) return null;

        Dictionary<Material, Material> map = _bRing ? mergedRingMaterials : mergedBodyMaterials;
        if (map.TryGetValue(_source, out Material merged))
        {
            // 합칠 수 없다고 적어 둔 재질이거나 만들어 둔 재질이 살아 있으면 그대로 쓴다(플레이를 다시 시작해 지워진 재질은 아래에서 다시 만든다)
            if (ReferenceEquals(merged, null) || null != merged) return merged;
        }

        if (false == bMergedRingShaderLooked)
        {
            bMergedRingShaderLooked = true;
            mergedRingShader = Shader.Find(MergedRingShaderName);
        }

        merged = null;
        string sourceShaderName = null != _source.shader ? _source.shader.name : string.Empty;
        if (null != mergedRingShader && true == mergedRingShader.isSupported && (_bRing ? RingMergeRingShaderName : RingMergeBodyShaderName) == sourceShaderName)
        {
            if (true == _bRing)
            {
                // 고리 셰이더의 값 세 가지만 옮긴다(텍스처는 스프라이트 렌더러가 넣는다)
                merged = new Material(mergedRingShader);
                merged.SetColor(OutlineColorPropertyID, _source.GetColor(OutlineColorPropertyID));
                merged.SetFloat(OutlineWidthPropertyID, _source.GetFloat(OutlineWidthPropertyID));
                // _BaseColor(그림자 재질과 같은 이름의 속성이라 같은 번호를 쓴다)
                merged.SetColor(ShadowBaseColorPropertyID, _source.GetColor(ShadowBaseColorPropertyID));
                merged.renderQueue = _source.renderQueue;
                merged.enableInstancing = _source.enableInstancing;
            }
            else
            {
                merged = new Material(_source);
                merged.shader = mergedRingShader;
            }

            merged.SetFloat(LogRingPropertyID, _bRing ? 1f : 0f);
            merged.name = _source.name + " (RingMerged)";
        }

        map[_source] = merged;
        return merged;
    }

    private void ApplyOutlineColor()
    {
        // 외곽선 색을 받는 렌더러: 예전 구성은 몸통 뒤의 외곽선 렌더러, 고리 한 번 구성(OutlineRing_LogItem)은 작성기 자리의 렌더러
        SpriteRenderer colorRenderer = outlineSR != null ? outlineSR : outlineStencilSR;
        if (colorRenderer == null) return;

        // 외곽선 블록에 들어가는 값은 _OutlineColor 하나뿐이다. 재질 색과 정확히 같으면 블록을 비운다(본체와 같은 이유, SetShaderFloating 참고).
        Material outlineMaterial = colorRenderer.sharedMaterial;
        if (outlineMaterial != null && outlineMaterial.HasColor(OutlineColorPropertyID) && outlineMaterial.GetColor(OutlineColorPropertyID).Equals(normalOutlineColor))
        {
            colorRenderer.SetPropertyBlock(null);
            return;
        }

        if (mpb == null) mpb = new MaterialPropertyBlock();
        colorRenderer.GetPropertyBlock(mpb);
        mpb.SetColor(OutlineColorPropertyID, normalOutlineColor);
        colorRenderer.SetPropertyBlock(mpb);
    }
}
