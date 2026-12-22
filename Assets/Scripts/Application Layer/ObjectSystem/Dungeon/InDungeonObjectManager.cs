using UnityEngine;
using UnityEngine.Pool;
using System.Collections.Generic;
using System.Collections;
using System;

/// <summary>
/// 이번 원정이 어떻게 끝나는 중인지. 원정을 끝내는 진입점은 사망(MarkRunEndedByDeath)과
/// 귀환 확정(HandleGameEnd) 둘뿐이고, 하나가 선점하면 다른 쪽과 그 뒤에 따라오는 트리거
/// (차량 상호작용, 경고창 답, 지연된 탑승)는 전부 거부된다.
///
/// 예전엔 이 둘이 서로를 몰라 각자 플래그(bDead / bRide / bRetryGame …)만 봤다. 그래서 사망 직후
/// 상호작용 키로 띄운 귀환 경고창이 결과창 뒤에 그대로 남았다가, 재도전 연출 도중 "예"로 닫히면
/// 이미 끝난 원정의 귀환 탑승(HandleGameEnd → RideOffroad)이 새 원정 위에서 실행되어 캐릭터가
/// 비활성화되고, 0.7초 뒤 ActivateCharacterSignal이 꺼진 캐릭터에 도착했다.
/// </summary>
public enum ERunEndState
{
    None,
    EndingByDeath,
    EndingByReturn,
}

public class InDungeonObjectManager : MonoBehaviour, IInDungeonObjProvider, IInDungeonObjManagerCH, IPathfindTreeProvider, ISporeShieldStatProvider, IOverheatDamageProvider, ILootDataProvider
{
    // // 이벤트
    public event Action ActivateWarningUIEvent;
    public event Action DropAllItemEvent;
    public event Action RideOffroadEvent;
    public event Action<bool> OffroadInteractStateChangedEvent;
    public event Action<bool> RepairBoxInteractStateChangedEvent;
    public event Action<OffroadVehicleObj> OffroadSpawnedEvent;
    public event Action<TreeType, bool> TreeDeadEvent;
    public event Action PortalActivatedEvent;
    public event Action<Item> ItemAcquiredEvent;
    public event Action<CarrotItem> CarrotItemAcquiredEvent;
    public event Action<GemOreItem> GemOreItemAcquiredEvent;
    public event Action<TreeObj> TreeGetHitEvent;
    // 나무 열기에 맞아 밀려난 순간(본편, 쓰러지지 않았을 때만). HUD 피격 연출(붉은 화면·피로도 바 흔들림)용.
    public event Action TreeHeatHitEvent;
    // 나무가 보석 단계로 변했을 때 발생. InDungeonSystem이 받아 신호로 발행한다.
    public event Action<TreeObj> TreeGemTransformedEvent;
    public event Action<TreeObj> TreeShieldRecoveringEvent;
    // 대지역 기믹 안내(RegionGuideSystem) 클리어 판정용 알림. 게임 로직에는 관여하지 않는다.
    public event Action TreeShieldBrokenNotifyEvent;
    public event Action ConstellationManifestedEvent;
    // 용암숲 안내 중 첫 나무에서 나온 불씨를 모두 주운 순간.
    public event Action EmberGuideCollectedNotifyEvent;
    public event Action<bool> NPCPauseRequestedEvent;
    public event Action FlyingItemPauseRequestedEvent;
    public event Action FlyingItemResumeRequestedEvent;
    public event Action<LootType> LootAcquiredEvent;
    public event Action<LootType, int> LootGrowthTierChangedEvent;

    // "별빛 나침반" 유성우 - 이펙트·사운드를 붙일 자리. 유성우가 시작될 때(지속시간 초) / 유성이 떨어질 때(착지 위치).
    public event Action<float> MeteorShowerStartedEvent;
    public event Action<Vector3> MeteorImpactEvent;
    // "별빛 나침반" 유성우 게이지 - 버프 HUD용. (지금까지 게이지를 채운 벌목 수, 가득 차는 벌목 수). 가득 찬 순간 (최대, 최대)를
    // 한 번 보낸 뒤 게이지가 비워지고 유성우가 쏟아진다. 숲 방문 초기화 때는 (0, 최대)를 보낸다.
    public event Action<int, int> MeteorShowerChargeChangedEvent;

    // "흑요 부적" 지진 게이지 - 버프 HUD용. (지금까지 주운 불씨 수, 가득 차는 불씨 수). 가득 찬 순간 (최대, 최대)를 한 번 보내고,
    // 지진이 실제로 발동할 때(쿨타임이 남아 있으면 끝나는 순간) QuakeTriggeredEvent를 보낸다. 숲 방문 초기화 때는 (0, 최대)를 보낸다.
    public event Action<int, int> QuakeChargeChangedEvent;
    public event Action QuakeTriggeredEvent;

    // // 외부 의존성
    private IEnvironmentProvider environmentProvider;
    public ItemManager itemManager { get; private set; }
    private DungeonData dungeonData;
    private LootManager lootManager;
    private InputManager inputManager;
    private IInventory characterInventory;

    // "1-2"(WideGreenForest_2) 확률 드랍 / "1-3" 이후 보장 드랍용 - 세이브 데이터와 연동되는 영구 획득 플래그.
    // 획득 데이터가 확정(OnLootDataCommitted)됐을 때만 true로 세팅한다. 확정 시점은 캐릭터에게 도착한
    // 순간이고, 런이 끝나는 순간(사망 판정 / 귀환 확정) 아직 공중에 있었다면 그 순간이다
    // (LootManager.CommitRunEnd). 그래서 드랍된 전리품은 흡입이 끝나기 전에 런이 끝나도 유실되지 않는다.
    public bool bHasAcquiredLostAndFoundBox { get; set; }
    // 같은 던전 진행(run) 동안 이미 스폰을 시도했는지 - 습득 완료 전까지 중복 스폰을 막는 런타임 전용
    // 플래그. 매 던전 진입마다(SetupForForestType) 리셋된다.
    private bool bLostAndFoundBoxSpawnedThisRun;
    private ForestType currentForestType;
    // "1-2" 드랍 확률 - 기본값에서 시작해, 이 스테이지에서 나무를 벨 때마다(못 얻은 채로) 한 그루당
    // lostAndFoundBoxDropChanceIncreasePerKill만큼 계속 올라간다. 스테이지 진입마다 리셋된다.
    [SerializeField] private float lostAndFoundBoxDropChance = 0.1f;
    [SerializeField] private float lostAndFoundBoxDropChanceIncreasePerKill = 0.005f;
    private int lostAndFoundBoxWideGreenTreeKillCount;

    // "1-3"(WideGreenForest_3) 이후 모든 숲의 구제(pity) 드랍 - "1-2"에서 못 얻었을 경우를 대비해,
    // 나무를 min~max그루 베면 확률과 무관하게 무조건 드랍시킨다. 임계값은 스테이지 진입마다 다시 뽑는다
    // (구제 드랍 공통 규칙은 PityStart 상수 주석 참조).
    [SerializeField] private int lostAndFoundBoxPityMinKills = 4;
    [SerializeField] private int lostAndFoundBoxPityMaxKills = 5;
    private int lostAndFoundBoxPityThreshold;

    // "원목 보험 증서" 성장(I → II → III). 프레스티지 레벨이 기준에 닿으면 한 단계씩 오른다.
    // 단계별 효과(대시 저장 횟수·충전 쿨타임)는 Character의 Dash Settings에 있고, 던전 입장 때 그 판의
    // 단계로 적용된다(GameInstaller → UnitSystem.SetDashTier). 전리품 UI는 ILootDataProvider의
    // GetLootGrowthTier / LootGrowthTierChangedEvent로 단계를 읽는다.
    [SerializeField] private int lostAndFoundBoxTier2PrestigeLevel = 4;
    [SerializeField] private int lostAndFoundBoxTier3PrestigeLevel = 7;
    private int currentPrestigeLevel;

    // "포자 포션" - "2-1,2-2,2-3"(FluffySporeForest_1/2/3)에서 확률 드랍, "3-1"(StarrootForest_1) 이후
    // 모든 숲에서 구제 보장. 포자막 폭발 특성을 배운 뒤에만 드랍된다. 한 번 획득하면 영구 소지한다(세이브 데이터와 연동).
    // 효과: 나무를 벌목하면 확률로 "포자 대폭발"이 일어나, 쓰러진 나무 자리 기준 등각 타원 범위의 나무에 피해를 주고
    // 맞은 나무는 이후 받는 피해가 영구히 증폭된다(TreeObj.ApplySporeDamageAmplify). 프레스티지 레벨에 따라
    // I → II → III으로 성장하고, 효과는 다음 숲 방문부터 적용된다(sporePotionTierThisRun).
    public bool bHasAcquiredSporePotion { get; set; }
    private bool bSporePotionSpawnedThisRun;
    [SerializeField] private float sporePotionDropChance = 0.05f;
    [SerializeField] private float sporePotionDropChanceIncreasePerKill = 0.005f;
    private int sporePotionFluffyTreeKillCount;
    [SerializeField] private int sporePotionPityMinKills = 4;
    [SerializeField] private int sporePotionPityMaxKills = 5;
    private int sporePotionPityThreshold;

    // "포자 포션" 성장 기준 프레스티지 레벨과 단계별 포자 대폭발 수치(피해 / 발동 확률 / 맞은 나무의 피해 증폭률).
    [SerializeField] private int sporePotionTier2PrestigeLevel = 8;
    [SerializeField] private int sporePotionTier3PrestigeLevel = 10;
    [SerializeField, Tooltip("포자 대폭발 범위 - 등각 타원의 장반경(타일 가로폭 단위). 2.5면 가로 5타일 폭의 타원")]
    private float sporeBigExplosionRange = 2.5f;
    [SerializeField] private float sporeBigExplosionTier1Damage = 50f;
    [SerializeField] private float sporeBigExplosionTier1Chance = 0.05f;
    [SerializeField] private float sporeBigExplosionTier1DamageAmplify = 0.2f;
    [SerializeField] private float sporeBigExplosionTier2Damage = 100f;
    [SerializeField] private float sporeBigExplosionTier2Chance = 0.075f;
    [SerializeField] private float sporeBigExplosionTier2DamageAmplify = 0.3f;
    [SerializeField] private float sporeBigExplosionTier3Damage = 200f;
    [SerializeField] private float sporeBigExplosionTier3Chance = 0.1f;
    [SerializeField] private float sporeBigExplosionTier3DamageAmplify = 0.5f;
    // 이번 숲 방문에 적용되는 단계(0이면 효과 없음). 숲에 들어올 때 정하고 방문 도중에는 바꾸지 않는다.
    private int sporePotionTierThisRun;
    // 던전 정리 때 올라간다. 한 프레임 뒤에 터지려고 기다리던 대폭발이 다음 맵의 나무를 때리지 않게 한다.
    private int sporeBigExplosionVersion = 0;

    // [새 게임+ 전용] 포자 대폭발에 "균사망 연쇄"를 덧붙인다. 대폭발(판정·이펙트·소리)은 그대로 두고, 대폭발이 터지면
    // 그 나무 밑동에서 균사가 사방으로 퍼져 범위 밖 나무로 뻗어 닿는 나무마다 터지고, 터진 나무에서 다시 다음 나무로 뻗는다
    // (대폭발과 같은 단계 피해 + 피해 증폭, NGPlusMyceliumBuilder, VFX_NGPlusMycelium). 대폭발 범위 안 나무는 잇지 않는다(이미 맞았다).
    // 잇는 그루 수·거리·빠르기는 밸런스 작업 전 임시값이다. 일반 모드는 쓰지 않는다.
    [Header("새 게임+ 균사망 연쇄")]
    [SerializeField, Range(1, NGPlusMycelium_MaxLinks), Tooltip("I단계 균사가 잇는 나무 수")]
    private int ngPlusMyceliumTier1Links = 6;
    [SerializeField, Range(1, NGPlusMycelium_MaxLinks)] private int ngPlusMyceliumTier2Links = 9;
    [SerializeField, Range(1, NGPlusMycelium_MaxLinks)] private int ngPlusMyceliumTier3Links = 12;
    [SerializeField, Tooltip("I단계 대폭발 중심에서 균사가 닿을 수 있는 거리 - 등각 타원 장반경(대폭발 범위와 같은 단위)")]
    private float ngPlusMyceliumTier1Reach = 6f;
    [SerializeField] private float ngPlusMyceliumTier2Reach = 7f;
    [SerializeField] private float ngPlusMyceliumTier3Reach = 8f;
    [SerializeField, Tooltip("균사가 마디에서 다음 나무로 한 번에 건너는 최대 거리(등각, 첫 가지는 대폭발 가장자리부터 잰다)")]
    private float ngPlusMyceliumHopMax = 3f;
    [SerializeField, Tooltip("균사가 바닥을 기어 자라는 빠르기(월드/초) - 닿은 나무가 터지면 그 나무에서 다음 균사가 돋는다")]
    private float ngPlusMyceliumGrowSpeed = 6f;
    [SerializeField, Tooltip("균사망 연쇄 재질(BrandWrapGlow 셰이더)")]
    private Material ngPlusMyceliumMaterial;
    private const int NGPlusMycelium_MaxLinks = PresentationLayer.VFX.NGPlusMyceliumNetwork.MaxNodes - 4;
    // 균사에 맞은 나무가 단계 색으로 번쩍이는 길이(기본 흰 번쩍임 0.15초보다 조금 길게)
    private const float NGPlusMyceliumTreeFlashDuration = 0.24f;
    // 대폭발이 터지는 순간 그 나무 밑동에서 균사가 뻗기 시작한다.
    private static float NGPlusMyceliumRootStartTime => PresentationLayer.VFX.VFX_SporeBigExplosion.BurstDelay;
    // 밑동에서 나는 가지 수(못 찾은 가지는 범위 밖까지 조금 기다 멈춘다), 마디마다 갈라지는 가지 수 - 한 덩어리로 뭉치지 않고 덩굴처럼 뻗는다.
    private const int NGPlusMyceliumRootBranches = 3;
    private const int NGPlusMyceliumBranches = 2;
    private readonly Stack<NGPlusMyceliumChain> spareMyceliumChains = new Stack<NGPlusMyceliumChain>();

    // "별빛 나침반" - "3-2"(StarrootForest_2)에서 확률 드랍, "3-3"(StarrootForest_3) 이후 모든 숲에서 구제 보장.
    // 한 곳에서 획득하면 다른 숲에서는 더 이상 드랍되지 않는다(영구 플래그).
    // 효과: 플레이어 공격으로 나무를 벨 때마다 유성우 게이지가 차고, 가득 차면 지속시간 동안 발동 순간의 캐릭터 주변
    // 무작위 위치에 유성이 떨어져 착지 위치 기준 등각 타원 범위의 나무에 피해를 준다. 프레스티지 레벨에 따라 I → II → III으로
    // 성장하고, 효과는 다음 숲 방문부터 적용된다(starCompassTierThisRun). 이펙트는 VFX_StarRain(별 비)이고,
    // 낙하 위치/시각은 이펙트와 같은 시드로 계산해 그림과 판정을 맞춘다(MeteorShowerRoutine).
    public bool bHasAcquiredStarCompass { get; set; }
    private bool bStarCompassSpawnedThisRun;
    // "3-2" 드랍 확률 - 기본값에서 시작해, 이 스테이지에서 나무를 벨 때마다(못 얻은 채로) 한 그루당
    // starCompassDropChanceIncreasePerKill만큼 계속 올라간다. 스테이지 진입마다 리셋된다.
    [SerializeField] private float starCompassDropChance = 0.05f;
    [SerializeField] private float starCompassDropChanceIncreasePerKill = 0.005f;
    private int starCompassTreeKillCount;

    // "별빛 나침반" 성장 기준 프레스티지 레벨과 유성우 수치. 단계별 수치는 밸런스 작업 전 임시값이다.
    [SerializeField] private int starCompassTier2PrestigeLevel = 9;
    [SerializeField] private int starCompassTier3PrestigeLevel = 11;
    [SerializeField, Tooltip("유성우가 발동하는 유성우 스택(버프 HUD 최대치)")]
    private int meteorShowerMaxStack = 100;
    [SerializeField, Tooltip("플레이어 공격으로 나무 한 그루를 벨 때 오르는 유성우 스택 최소값(포함)")]
    private int meteorShowerStackPerKillMin = 6;
    [SerializeField, Tooltip("플레이어 공격으로 나무 한 그루를 벨 때 오르는 유성우 스택 최대값(포함)")]
    private int meteorShowerStackPerKillMax = 12;
    [SerializeField, Tooltip("유성 하나의 피해 범위 - 착지 위치 기준 등각 타원의 장반경(타일 가로폭 단위)")]
    private float meteorImpactRange = 1f;
    // 단계별 발동 지속시간(초)과 그동안 떨어지는 유성 수. 별 비 이펙트(VFX_StarRain)가 받는 범위로 입력을 막는다 -
    // 지속시간은 2~10초, 유성 수는 최대 100개이고 지속시간 x 초당 3개(올림)보다 적으면 그 수로 올라간다(VFX_StarRain.ClampCount).
    [SerializeField] private float meteorShowerTier1Damage = 100f;
    [SerializeField, Tooltip("I단계 낙하 사정거리 - 캐릭터 기준 등각 타원의 장반경(타일 가로폭 단위)")]
    private float meteorShowerTier1FallRange = 3.5f;
    [SerializeField, Range(PresentationLayer.VFX.VFX_StarRain.MinDuration, PresentationLayer.VFX.VFX_StarRain.MaxDuration), Tooltip("I단계 유성우 지속시간(초)")]
    private float meteorShowerTier1Duration = 3f;
    [SerializeField, Range(1, PresentationLayer.VFX.VFX_StarRain.MaxCount), Tooltip("I단계 지속시간 동안 떨어지는 유성 수. 지속시간 x 3(올림)보다 적으면 그 수로 올라간다")]
    private int meteorShowerTier1Count = 15;
    [SerializeField] private float meteorShowerTier2Damage = 100f;
    [SerializeField] private float meteorShowerTier2FallRange = 3.5f;
    [SerializeField, Range(PresentationLayer.VFX.VFX_StarRain.MinDuration, PresentationLayer.VFX.VFX_StarRain.MaxDuration)] private float meteorShowerTier2Duration = 4f;
    [SerializeField, Range(1, PresentationLayer.VFX.VFX_StarRain.MaxCount)] private int meteorShowerTier2Count = 20;
    [SerializeField] private float meteorShowerTier3Damage = 100f;
    [SerializeField] private float meteorShowerTier3FallRange = 3.5f;
    [SerializeField, Range(PresentationLayer.VFX.VFX_StarRain.MinDuration, PresentationLayer.VFX.VFX_StarRain.MaxDuration)] private float meteorShowerTier3Duration = 5f;
    [SerializeField, Range(1, PresentationLayer.VFX.VFX_StarRain.MaxCount)] private int meteorShowerTier3Count = 25;

    // [새 게임+ 전용] 별빛 물결 유성우(NGPlusStarWave). 발동하면 숲의 숨결 물결이 화면을 한쪽에서 반대쪽으로 쓸고 지나가고,
    // 유성이 그 앞머리를 따라 화면 전체에 빽빽하게 떨어진다. 유성 하나하나가 일반 유성우와 같은 피해(단계별 Damage)·범위(meteorImpactRange)로 때린다.
    // 낙하 사정거리 대신 발동 순간의 화면 전체가 범위다. 단계별 지속시간·유성 수는 밸런스 작업 전 임시값이다. 일반 모드는 읽지 않는다.
    [Header("새 게임+ 별빛 물결 유성우")]
    [SerializeField, Range(PresentationLayer.VFX.VFX_StarRain.MinDuration, PresentationLayer.VFX.VFX_StarRain.MaxDuration), Tooltip("I단계 지속시간(초) - 물결이 화면을 다 지나가는 시간")]
    private float ngPlusMeteorShowerTier1Duration = 5f;
    [SerializeField, Range(PresentationLayer.VFX.VFX_StarRain.MinDuration, PresentationLayer.VFX.VFX_StarRain.MaxDuration)] private float ngPlusMeteorShowerTier2Duration = 5.5f;
    [SerializeField, Range(PresentationLayer.VFX.VFX_StarRain.MinDuration, PresentationLayer.VFX.VFX_StarRain.MaxDuration)] private float ngPlusMeteorShowerTier3Duration = 6f;
    [SerializeField, Range(1, PresentationLayer.VFX.VFX_StarRain.WaveMaxCount), Tooltip("I단계 유성 수(화면 전체)")]
    private int ngPlusMeteorShowerTier1Count = 80;
    [SerializeField, Range(1, PresentationLayer.VFX.VFX_StarRain.WaveMaxCount)] private int ngPlusMeteorShowerTier2Count = 100;
    [SerializeField, Range(1, PresentationLayer.VFX.VFX_StarRain.WaveMaxCount)] private int ngPlusMeteorShowerTier3Count = 120;
    [SerializeField, Tooltip("별빛 물결 모양(폭·밝기·색). 폭·빠르기는 3스테이지 숲의 숨결과 같고, 밝기는 유성우답게 더 화려하게 올렸다. 사이 시간·땅 머티리얼은 쓰지 않는다.")]
    private ForestBreathSettings ngPlusMeteorWaveLook = new ForestBreathSettings
    {
        flowerBrightness = 2.4f,
        decoBrightness = 1.5f,
        waterSparkleCoverage = 1f,
        shoreGlow = 1f,
        surfaceSheen = 0.18f,
        treeStarBrightness = 9f,
        treeBrightness = 0.9f,
        groundGlowColor = new Color(0.7f, 0.9f, 1f, 1f),
        groundSheen = 0.14f,
        groundGlintCoverage = 0.7f,
        groundGlintBrightness = 2.6f,
    };
    [SerializeField, Tooltip("땅이 숲의 숨결을 직접 그리지 않는 스테이지(1·2·4)에서 바닥 위에 겹쳐 그리는 머티리얼(NGPlusStarWaveGround)")]
    private Material ngPlusMeteorWaveGroundMaterial;
    // 이번 숲 방문에 적용되는 단계(0이면 효과 없음). 숲에 들어올 때 정하고 방문 도중에는 바꾸지 않는다.
    private int starCompassTierThisRun;
    // 유성우 스택(0~meteorShowerMaxStack). 원정이 끝나도(마을 귀환·재도전 포함) 유지되고 세이브에 저장된다.
    private int meteorShowerStack;
    // 유성우가 쏟아지는 중인지. 그동안은 게이지가 차지 않는다.
    private bool bMeteorShowerActive;
    // 던전 정리 때 올라간다. 쏟아지던 유성우가 다음 맵의 나무를 때리지 않게 한다.
    private int meteorShowerVersion = 0;
    // 유성우 한 번의 낙하 목록(이펙트와 같은 시드로 계산)과 처리 여부. 유성우는 한 번에 하나만 쏟아지므로 재사용한다.
    // 새 게임+ 별빛 물결 유성우는 WaveMaxCount개까지 쓴다(일반 유성우는 앞의 MaxCount개만).
    private readonly PresentationLayer.VFX.StarRainImpact[] meteorImpacts = new PresentationLayer.VFX.StarRainImpact[PresentationLayer.VFX.VFX_StarRain.WaveMaxCount];
    private readonly bool[] meteorImpactDone = new bool[PresentationLayer.VFX.VFX_StarRain.WaveMaxCount];

    /// <summary>유성우 게이지(0~1).</summary>
    public float MeteorShowerCharge => (float)meteorShowerStack / GetMeteorShowerMaxStack();
    /// <summary>지금 유성우 스택. HUD 게이지 기준이다.</summary>
    public int MeteorShowerStack => meteorShowerStack;
    /// <summary>세이브할 유성우 스택.</summary>
    public int SavedMeteorShowerStack => meteorShowerStack;
    /// <summary>이번 숲 방문에서 별빛 나침반(유성우) 효과가 활성화되어 있는지.</summary>
    public bool IsMeteorShowerActiveThisRun => 0 < starCompassTierThisRun;
    /// <summary>이번 숲 방문에서 흑요 부적(지진) 효과가 활성화되어 있는지.</summary>
    public bool IsQuakeActiveThisRun => 0 < obsidianCharmTierThisRun;
    /// <summary>유성우 발동 목표 스택.</summary>
    public int MeteorShowerMaxStack => GetMeteorShowerMaxStack();
    /// <summary>지진 발동 목표 스택.</summary>
    public int QuakeMaxStack => GetQuakeMaxStack();
    /// <summary>지진 발동 후 쿨타임(초).</summary>
    public float QuakeCooldown => quakeCooldown;
    // 남은 지진 쿨타임(초). HUD 쿨타임 음영용.
    public float QuakeCooldownRemaining => quakeCooldownRemaining;
    [SerializeField] private int starCompassPityMinKills = 4;
    [SerializeField] private int starCompassPityMaxKills = 5;
    private int starCompassPityThreshold;

    // "흑요 부적"(기획 이름 용암 씨앗/나무, 코드 이름은 안 바꿈) - "4-1"(MagmaForest_1)에서 확률 드랍,
    // "4-2"(MagmaForest_2) 이후 모든 숲에서 구제 보장.
    // 효과: 불씨를 주울 때마다 지진 게이지가 차고, 가득 차면 캐릭터 자리에서 지진이 일어난다. 바닥 물결(EnvironmentSystem의
    // 지진 물결 연출)의 앞머리가 지나가는 순서대로 화면 전체(기준 화면 1920×1080 크기) 나무에 피해를 준다(QuakeRoutine).
    // 나무 지진(III)의 연출 구성은 본편과 새 게임+가 같고 색만 다르다(본편 용암빛, 새 게임+ 과열 3단계와 같은 푸른 불꽃).
    // 본편 씨앗 지진(I)은 틈에서 솟는 불길이 없고, 용암 숲에서는 앞머리를 따라 용암이 분출한다. 새 게임+에서만 "과열 지진"이라
    // 맞은 나무에 과열 화상이 걸린다. 프레스티지 레벨에 따라
    // I(씨앗) → III(나무)로 성장하고(꽃 단계 없음), 효과는 다음 숲 방문부터 적용된다(obsidianCharmTierThisRun).
    public bool bHasAcquiredObsidianCharm { get; set; }
    private bool bObsidianCharmSpawnedThisRun;
    [SerializeField] private float obsidianCharmDropChance = 0.05f;
    [SerializeField] private float obsidianCharmDropChanceIncreasePerKill = 0.005f;
    private int obsidianCharmTreeKillCount;
    [SerializeField] private int obsidianCharmPityMinKills = 4;
    [SerializeField] private int obsidianCharmPityMaxKills = 5;
    private int obsidianCharmPityThreshold;

    // "흑요 부적" 성장 기준 프레스티지 레벨(II 없이 I → III)과 지진 수치. 단계별 수치는 밸런스 작업 전 임시값이다.
    // 피해는 맞는 나무의 최대 체력 비율이다(I 10% / III 15%). 과열 배율(최대 3배) 등 나무 피해 배율은 다른 공격처럼 뒤에 곱해진다.
    [SerializeField] private int obsidianCharmTier3PrestigeLevel = 11;
    [SerializeField, Tooltip("지진이 발동하는 지진 스택(버프 HUD 최대치)")]
    private int quakeMaxStack = 100;
    [SerializeField, Tooltip("불씨 하나를 주울 때 오르는 지진 스택 최소값(포함). 불씨 관련 특성 배율과 무관하다")]
    private int quakeStackPerEmberMin = 1;
    [SerializeField, Tooltip("불씨 하나를 주울 때 오르는 지진 스택 최대값(포함). 불씨 관련 특성 배율과 무관하다")]
    private int quakeStackPerEmberMax = 2;
    [SerializeField, Tooltip("지진 쿨타임(초, 게임 시간). 지진이 발동한 순간부터 센다. 스택이 가득 차도 쿨타임이 끝나야 발동한다(숲 방문 시작 때는 바로 발동 가능)")]
    [Min(0f)] private float quakeCooldown = 15f;
    // III(나무) 범위는 화면 전체다. 해상도·화면비마다 보이는 넓이가 달라도 똑같이 맞도록 기준 화면(1920×1080) 크기로 고정한다.
    // I(씨앗) 범위는 진원 둘레 등각 타원(quakeTier1Radius)이고, 바닥 물결·나무 떨림 연출도 그 타원 끝에서 멈춘다(연출 범위 = 피해 범위).
    [SerializeField, Tooltip("흑요 부적 I(씨앗) 지진 범위(바닥 평면 거리 - 세로 차이를 두 배로 편 거리, 가로로 이만큼·세로로 절반). " +
                             "이 안의 나무만 맞고, 바닥 물결·흙먼지·나무 떨림·충격파 연출도 여기까지만 퍼진다. III(나무)는 화면 전체 그대로다")]
    private float quakeTier1Radius = 8f;
    [SerializeField, Tooltip("흑요 부적 I(씨앗) 지진이 터지는 순간 섬광 세기 배율(노출·주황빛을 함께 줄인다)")]
    [Range(0f, 1f)] private float quakeTier1FlashScale = 0.5f;
    [SerializeField, Tooltip("흑요 부적 III(나무) 지진이 터지는 순간 섬광 세기 배율(노출·주황빛을 함께 줄인다)")]
    [Range(0f, 1f)] private float quakeTier3FlashScale = 0.7f;
    [SerializeField, Tooltip("흑요 부적 I(씨앗) 지진 피해 = 맞는 나무 최대 체력 × 이 비율")]
    private float quakeTier1MaxHpRatio = 0.10f;
    [SerializeField, Tooltip("흑요 부적 III(나무) 지진 피해 = 맞는 나무 최대 체력 × 이 비율")]
    private float quakeTier3MaxHpRatio = 0.15f;
    // 이번 숲 방문에 적용되는 단계(0이면 효과 없음). 숲에 들어올 때 정하고 방문 도중에는 바꾸지 않는다.
    private int obsidianCharmTierThisRun;
    // 지진 스택(0~quakeMaxStack). 유성우 스택과 같이 원정이 끝나도 유지되고 세이브에 저장된다.
    private int quakeStack;
    // 남은 지진 쿨타임(초). 발동할 때 quakeCooldown으로 채우고 Update에서 줄인다. 숲 방문마다 0으로 비운다.
    private float quakeCooldownRemaining;
    // 이번 숲 방문에서 스택이 가득 찼는데 쿨타임이 남아 기다리는 중인지. 이때만 쿨타임이 끝나는 순간 저절로 발동한다(TickQuakeCooldown).
    // 지난 원정에서 가득 찬 채 넘어온 스택은 이 표시 없이 기다리다가 다음 불씨를 주울 때 발동한다(ChargeQuake).
    private bool bQuakeWaitingCooldown;
    // 이번 숲 방문에서 캐릭터가 움직일 수 있게 됐는지(ActivateCharacterSignal - 입장 카메라 하강이 끝나고 HUD가 올라오는 순간).
    // 그 전에 스택이 가득 차면 쿨타임 대기처럼 가득 찬 채 기다렸다가 이 순간 발동한다(ChargeQuake, TickQuakeCooldown).
    // III(나무) 지진의 피해 범위는 발동 순간의 카메라 중심으로 정해지는데, 하강 중에는 카메라가 캐릭터보다 위에 있어 범위가 위로 밀렸다.
    private bool bQuakeCharacterActivated;
    // 던전 정리 때 올라간다. 퍼지던 지진이 다음 맵의 나무를 때리지 않게 한다.
    private int quakeVersion = 0;
    // 지진에 쓰러진 나무가 공중으로 튀어 올랐다 터지는 연출(렌더링 전용 - QuakeTreeLaunch). 처음 쓸 때 만든다.
    private QuakeTreeLaunch quakeTreeLaunch;
    // 지진 피해를 주는 동안만 켜진다. 그 사이 쓰러진 나무는 사망 이펙트를 바로 터뜨리지 않고 튀어 오른 꼭대기에서 터뜨린다(OnTreeDead).
    private bool bQuakeStrikeInProgress;
    private float quakeStrikeLaunchHeight;
    private float quakeStrikeLaunchTilt;
    // 쓰러진 나무가 튀어 오르는 높이(월드): 진원 바로 옆 ~ 피해 범위 끝. 기우는 각도(도)는 진원 반대쪽으로 이 사이에서 고른다.
    private const float QuakeLaunchHeightNear = 0.8f;
    private const float QuakeLaunchHeightFar = 0.45f;
    private const float QuakeLaunchTiltMin = 4f;
    private const float QuakeLaunchTiltMax = 9f;

    /// <summary>지진 게이지(0~1).</summary>
    public float QuakeCharge => (float)quakeStack / GetQuakeMaxStack();
    /// <summary>지금 지진 스택. HUD 게이지 기준이다.</summary>
    public int QuakeStack => quakeStack;
    /// <summary>세이브할 지진 스택.</summary>
    public int SavedQuakeStack => quakeStack;

    /// <summary>세이브에서 유성우·지진 스택을 되돌린다. 발동 목표 스택 범위로 자른다.</summary>
    public void RestoreRelicStacks(int _meteorShowerStack, int _quakeStack)
    {
        int meteor = Mathf.Clamp(_meteorShowerStack, 0, GetMeteorShowerMaxStack());
        int quake = Mathf.Clamp(_quakeStack, 0, GetQuakeMaxStack());

        meteorShowerStack = meteor;
        quakeStack = quake;
    }

    // 구제(pity) 드랍 공통 규칙
    //
    // 각 전리품의 구제는 "보장 시작 숲"만이 아니라 그 이후의 모든 숲에서 적용된다. 숲 해금은 명성 레벨만
    // 보고(DensityManager.PrestigeLevelIncreased) 이전 숲 방문을 요구하지 않으므로, 보장 숲에 한 번도
    // 들어가지 않고 다음 숲으로 넘어갈 수 있다. 예전엔 보장이 그 숲 하나에만 걸려 있어서 그렇게 건너뛰면
    // 해당 전리품을 영영 얻을 수 없었다. ForestType 열거 순서가 진행 순서와 같으므로 ">= 시작 숲"으로 판정한다.
    //
    // 한 런에 구제 대상이 여럿이면(뒤늦게 따라잡는 경우) 같은 나무에서 한꺼번에 쏟아지지 않도록, 오래된
    // 지역 것부터 "앞 전리품 뒤 다시 min~max그루"씩 임계값을 이어 붙인다(SetupForForestType).
    // 벌목 수는 런 단위 하나(pityTreeKillCount)로 세고, 진입마다 0부터 다시 센다.
    private const ForestType LostAndFoundBoxPityStart = ForestType.WideGreenForest_3;
    private const ForestType SporePotionPityStart = ForestType.StarrootForest_1;
    private const ForestType StarCompassPityStart = ForestType.StarrootForest_3;
    private const ForestType ObsidianCharmPityStart = ForestType.MagmaForest_2;
    private int pityTreeKillCount;

    // "황금 나무" 보장 (데모 빌드 전용)
    //
    // 데모에서 "황금 나무 확률"(SkillType.GoldTreeChance) 특성을 찍으면, 붙어 있는 확률(현재 1.5%)만
    // 믿고 기다리게 두지 않고 "나무 min~max그루를 베는 사이에 황금 나무를 한 번은 본다"를 보장한다.
    // 임계값은 특성을 찍는 순간 한 번만 뽑고, 벌목 수는 던전을 몇 번 드나들든 이어서 센다
    // (다른 전리품 구제와 달리 SetupForForestType에서 리셋하지 않는다).
    //
    // 임계값에 닿기 전에 순수 확률로 황금 나무가 먼저 떠 주면 보장은 그대로 소모되고 끝난다.
    // 즉 이 장치가 황금 나무를 "한 번 더" 얹어주는 일은 없다.
    [Header("황금 나무 보장 (데모 전용)")]
    [Tooltip("데모에서 '황금 나무 확률' 특성을 찍은 뒤, 나무를 이 범위 안의 그루째 벨 때 황금 나무를 한 번 보장한다. 임계값은 특성을 찍는 순간 이 범위에서 뽑는다.")]
    [SerializeField] private int goldTreePityMinKills = 3;
    [SerializeField] private int goldTreePityMaxKills = 7;
    // 보장이 대기 중인지(특성을 찍었고 아직 황금 나무를 못 봤는지)와 그 진행도.
    //
    // 세 값 모두 세이브와 연동된다. 예전엔 런타임 전용이라 게임을 다시 켤 때마다
    // TryArmGoldTreePity가 임계값을 새로 뽑고 벌목 수를 0으로 되돌렸다. 그러면 보장이
    // "영구히 한 번"이 아니라 "한 세션 안에 임계값만큼 베면 한 번"이 되어, 짧게 끊어
    // 플레이하는 유저에게는 영영 터지지 않는다. 진행도를 저장해 세션을 넘어 누적시킨다.
    private bool bGoldTreePityArmed;
    private int goldTreePityThreshold;
    private int goldTreePityTreeKillCount;
    // 보장이 이미 끝났는지(보장으로 띄웠든 순수 확률로 떴든). 세이브 데이터와 연동되는 영구 플래그라,
    // 게임을 다시 켜서 특성 효과가 재적용되어도 두 번 무장되지 않는다.
    public bool bGoldTreePityDone { get; set; }

    /// <summary>세이브에 적을 보장 진행도. 셋을 함께 저장해야 세션을 넘어 누적된다.</summary>
    public bool IsGoldTreePityArmed => bGoldTreePityArmed;
    public int GoldTreePityThreshold => goldTreePityThreshold;
    public int GoldTreePityKillCount => goldTreePityTreeKillCount;

    /// <summary>
    /// 세이브에서 보장 진행도를 되돌린다. 세이브 로드는 스킬 재적용(1단계)이 먼저 돌고 이 복원이
    /// 뒤(8-2단계)라, 방금 TryArmGoldTreePity가 새로 뽑아둔 임계값을 저장값으로 덮어써 준다.
    /// </summary>
    public void RestoreGoldTreePity(bool _armed, int _threshold, int _killCount)
    {
        // 임계값은 무장될 때 반드시 1 이상이 되므로(TryArmGoldTreePity의 Mathf.Max(1, ...)),
        // 0이라는 것은 이 세이브에 진행도 키가 아예 없다는 뜻이다 - 이 기능보다 먼저 저장된
        // 세이브다. 그때는 아무것도 덮어쓰지 않고 1단계가 방금 무장해 둔 상태를 그대로 살린다.
        // 덮어쓰면 이미 특성을 찍어둔 기존 데모 유저의 보장이 통째로 사라진다.
        if (_threshold <= 0) return;

        bGoldTreePityArmed = _armed;
        goldTreePityThreshold = _threshold;
        goldTreePityTreeKillCount = _killCount;
    }

    // // 내부 의존성
    [Header("Tree Settings")]
    [SerializeField] private TreeObj treePrefab;

    [Header("Optimization")]
    [SerializeField] private bool enableCulling = true;
    [SerializeField] private float cullingDistance = 25f;

    [Header("Tree Spawn Batching (초기 스폰 프레임 분산)")]
    [Tooltip("초기 나무 스폰 중 한 프레임에 이 시간(ms)을 넘겨 쓰면 다음 프레임으로 넘긴다.")]
    [SerializeField] private float treeSpawnFrameTimeBudgetMs = 2f;
    [Tooltip("프레임당 최소 스폰 개수 - 이 개수를 채우기 전에는 시간 예산을 넘겨도 끊지 않는다.")]
    [SerializeField] private int treeSpawnMinPerFrame = 1;
    [Tooltip("프레임당 최대 스폰 개수 - 시간 예산이 남아도 이 개수에 도달하면 다음 프레임으로 넘긴다.")]
    [SerializeField] private int treeSpawnMaxPerFrame = 40;
    // 켜면 초기 스폰을 프레임으로 나누지 않고 한 프레임에 전부 심는다(위 예산/개수 제한은 무시).
    // 초기 스폰은 카메라가 상공에 있고 구름이 화면을 덮은 동안 돌기 때문에, 한 프레임이 길어져도 보이지 않고
    // 나눠 심느라 늘어나던 체공 시간이 사라진다.
    [SerializeField] private bool spawnInitialTreesInOneFrame = true;

    public bool SpawnInitialTreesInOneFrame => spawnInitialTreesInOneFrame;
    public float TreeSpawnFrameTimeBudgetMs => treeSpawnFrameTimeBudgetMs;
    public int TreeSpawnMinPerFrame => treeSpawnMinPerFrame;
    public int TreeSpawnMaxPerFrame => treeSpawnMaxPerFrame;

    [Header("Portal")]
    [SerializeField] private OffroadVehicleObj offroadVehiclePrefab;

    // // 내부 상태 및 컬렉션
    public OffroadVehicleObj offroadVehicle;
    private List<Vector3> grassTileWorldPositions;
    private List<Vector3> availablePositions = new List<Vector3>(2500);
    private List<TreeObj> activeTrees = new List<TreeObj>(2500);
    private List<LootType> currentOwnedLoots = new List<LootType>();
    
    public IReadOnlyList<LootType> CurrentOwnedLoots => currentOwnedLoots;

    // 처음 얻었지만 아직 마을에서 기둥 등장 연출(하늘에서 떨어짐)을 보지 못한 전리품. 영구 획득 플래그가 처음 켜질 때 넣고,
    // 마을에서 연출이 시작될 때 LootPillarManager가 뺀다. 세이브에 남아 연출 전에 게임을 꺼도 다음 마을 도착 때 재생된다.
    // 이 키가 없는 예전 세이브는 빈 목록이라, 업데이트 전에 이미 얻은 전리품의 기둥은 떨어지지 않고 그대로 서 있다.
    private readonly List<LootType> pendingPillarReveals = new List<LootType>(4);

    public IReadOnlyList<LootType> PendingPillarReveals => pendingPillarReveals;

    public bool IsPillarRevealPending(LootType _lootType) => pendingPillarReveals.Contains(_lootType);

    public void ConsumePillarReveal(LootType _lootType) => pendingPillarReveals.Remove(_lootType);

    public void RestorePendingPillarReveals(List<LootType> _loots)
    {
        pendingPillarReveals.Clear();
        if (_loots == null) return;

        for (int i = 0; i < _loots.Count; i++)
        {
            if (false == pendingPillarReveals.Contains(_loots[i])) pendingPillarReveals.Add(_loots[i]);
        }
    }

    // 전리품 화면에서 마지막으로 본 성장 단계. 이 키가 없는 예전 세이브는 빈 목록이며, 기록이 없는 전리품은
    // GetSeenLootGrowthTier에서 처음 조회할 때 현재 단계를 기록한다.
    private readonly List<LootGrowthSeenEntry> lootGrowthSeenTiers = new List<LootGrowthSeenEntry>(4);

    public IReadOnlyList<LootGrowthSeenEntry> LootGrowthSeenTiers => lootGrowthSeenTiers;

    public void RestoreLootGrowthSeenTiers(List<LootGrowthSeenEntry> _entries)
    {
        lootGrowthSeenTiers.Clear();
        if (null == _entries) return;

        // 같은 전리품이 중복되면 뒤 값이 우선한다.
        for (int i = 0; i < _entries.Count; i++)
        {
            SetSeenLootGrowthTier(_entries[i].lootType, _entries[i].tier);
        }
    }

    public int GetSeenLootGrowthTier(LootType _lootType)
    {
        int index = FindSeenLootGrowthIndex(_lootType);
        if (0 <= index) return lootGrowthSeenTiers[index].tier;

        // 기록이 없으면 지금 단계를 본 것으로 친다. 아직 얻지 않았으면(0) 기록하지 않는다.
        int currentTier = GetLootGrowthTier(_lootType);
        if (0 < currentTier) SetSeenLootGrowthTier(_lootType, currentTier);
        return currentTier;
    }

    public void MarkLootGrowthTierSeen(LootType _lootType, int _tier)
    {
        SetSeenLootGrowthTier(_lootType, _tier);
    }

    private int FindSeenLootGrowthIndex(LootType _lootType)
    {
        for (int i = 0; i < lootGrowthSeenTiers.Count; i++)
        {
            if (_lootType == lootGrowthSeenTiers[i].lootType) return i;
        }
        return -1;
    }

    private void SetSeenLootGrowthTier(LootType _lootType, int _tier)
    {
        LootGrowthSeenEntry entry = new LootGrowthSeenEntry { lootType = _lootType, tier = _tier };
        int index = FindSeenLootGrowthIndex(_lootType);
        if (0 <= index) lootGrowthSeenTiers[index] = entry;
        else lootGrowthSeenTiers.Add(entry);
    }

    // 영구 획득 플래그가 이번에 처음 켜졌을 때만 기둥 등장 연출을 예약한다.
    private void QueuePillarRevealIfFirst(bool _bWasAcquired, LootType _lootType)
    {
        if (true == _bWasAcquired || true == pendingPillarReveals.Contains(_lootType)) return;

        pendingPillarReveals.Add(_lootType);
    }

    // 나무 이벤트 핸들러 델리게이트 캐시. 메서드 그룹을 그대로 += / -= 하면 Get/Release마다
    // 델리게이트가 새로 할당되므로(생애당 27개) 처음 한 번만 만들어 재사용한다.
    private Action<TreeObj> onTreeDeadHandler;
    private Action<TreeObj> onTreeHitHandler;
    private Action<TreeObj> onTreeShieldBrokenHandler;
    private Action<TreeObj> onTreeShieldRecoveringHandler;
    private Action<TreeObj> onTreeHeatEmitHandler;
    // "예열" 특성을 이번 원정에 이미 적용했는지(BeginEmberRun마다 되돌린다).
    private bool bPreheatAppliedThisRun;
    private Action<TreeObj, float> onTreeHeatCountdownStartedHandler;
    private Action<TreeObj> onTreeGemTransformedHandler;
    private Action<TreeObj> onTreeAboutToDieHandler;
    private Action<TreeObj> onTreeBarrierBlockedHandler;
    private Action<TreeObj, Vector3> onTreeBarrierBrokenHandler;

    // 최적화: 인덱스 기반 관리로 HashSet 제거
    private List<TreeObj> activeTreesForUpdate = new List<TreeObj>(2500);
    public IReadOnlyList<TreeObj> ActiveTrees => activeTrees;

    private IObjectPool<TreeObj> treePool;
    private Coroutine growthCoroutine;
    private Coroutine spawnTreesCoroutine;

    // 스폰 지점 옆 칸들을 뒤늦게 개방하는 타이머. 맵마다 한 번만 돈다.
    private Coroutine delayedGrassOpenCoroutine;

    // 던전 진입(초기 스폰 완료) 후 스폰 지점 옆 칸을 개방하기까지의 시간.
    // 예전에 TileMapGenerator의 코루틴이 쓰던 값과 같다.
    private const float DelayedGrassOpenDelay = 5f;
    private CullingGroup cullingGroup;
    private BoundingSphere[] spheres;
    private float[] cullingDistances;
    private CullingGroup.StateChanged onCullingStateChangedDelegate;
    private Camera mainCam; // 최적화: 카메라 캐싱

    private TreeObj[] treeGridMap;
    private int gridWidth;

    public ITreeObj GetTreeAt(int _index)
    {
        if (_index < 0 || _index >= treeGridMap.Length) return null;
        return treeGridMap[_index];
    }

    public ITreeObj GetTreeAt(Vector3Int _cellPos)
    {
        int index = _cellPos.x + _cellPos.y * gridWidth;
        if (index < 0 || index >= treeGridMap.Length) return null;
        return treeGridMap[index];
    }

    public IReadOnlyList<ITreeObj> trees => activeTrees;

    [SerializeField] private TreeVisualDataBase treeVisualDataBase;
    [SerializeField] private TreeStatDataBase treeStatDataBase;
    // 새 게임+ 전용 나무 스탯(TreeStatDataBase_NGPlus.asset). NG+로 플레이할 때만 이걸 쓰고, 비어 있으면 위의 기본 값을 쓴다.
    // 기획자가 이 에셋만 고쳐 NG+ 밸런스를 맞춘다(처음에는 기본 값과 완전히 같다). 데모 빌드에서는 참조를 끊는다(DemoContentStripper).
    [SerializeField] private TreeStatDataBase ngPlusTreeStatDataBase;
    [SerializeField] private List<TreeGradeStatMultiplierData> treeGradeStatMultiplierDatas;
    // 모든 스테이지 공용 TreeGrade 확률 (스테이지별 독립 테이블이 아님).
    // Normal보다 높은 등급의 당첨 확률만 퍼센트(0~100)로 넣는다. Normal은 나머지 확률을 자동으로
    // 가져가므로 항목을 두지 않는다. 스킬(IncreaseTreeGradeProb)이 여기에 값을 더한다.
    [SerializeField] private List<TreeGradeProb> treeGradeProbs;
    // 새 게임+ 전용 나무 등급 확률·등급 배율(TreeBalanceData_NGPlus). 새 게임+일 때만 위 두 목록을 이것의 사본으로 바꾼다. 비우면 일반 값.
    [SerializeField] private TreeBalanceData ngPlusTreeBalanceData;
    // 사본으로 바꾸는 일은 한 번만 한다(특성이 확률을 더한 뒤 다시 바꾸면 특성 몫이 사라진다).
    private bool bNewGamePlusBalanceApplied;

    [System.Serializable]
    public struct MapTypeTreeGenerationData
    {
        public MapType mapType;
        public TreeGenerationStrategySO strategy;
    }

    [Header("Tree Generation")]
    [SerializeField] private TreeGenerationStrategySO currentTreeGenerationStrategy;

    // SetupForMapType이 Instantiate로 만든 런타임 사본. 인스펙터에서 직접 꽂아둔 에셋과
    // 구분하기 위해 따로 들고 있는다 - 에셋을 Destroy하면 에셋 자체가 날아간다.
    private TreeGenerationStrategySO ownedStrategyInstance;
    [SerializeField] private List<MapTypeTreeGenerationData> mapTypeTreeGenerationDatas;

    private float treeGrowTime = 10f;

    // [미사용 확정] 히든맵은 쓰지 않기로 확정됐습니다. 이 값을 None 밖으로 바꾸는 유일한 경로인
    // InDungeonSystem.SetHiddenMapGrade()는 호출부가 0이라, 이 필드는 영원히 None입니다.
    // 아래 hiddenMapTreeGradeDatas를 읽는 분기(CalculateRandomTreeData)도 따라서 죽어 있습니다.
    // 되살리기 전 주의사항은 HiddenmapManager 클래스 주석에 정리해 뒀습니다.
    private HiddenMapGrade hiddenMapGrade = HiddenMapGrade.None;

    // [미사용 확정] 위 hiddenMapGrade가 None으로 고정이라 인스펙터 값이 읽히지 않습니다.
    // 값은 채워져 있으나(Advanced 등급 맵이면 Advanced 나무 20% 등) 지금은 아무 효과도 없습니다.
    [SerializeField] private List<HiddenMapTreeGradeProbData> hiddenMapTreeGradeDatas;

    private Character character;
    private OffroadContainer offroadContainer;
    private IInventoryChecker inventoryChecker;
    private InDungeonResultManager inDungeonResultManager;
    private MapType currentMapType;

    private InDungeonVFXManager inDungeonVFXManager;

    private float growthSpeedMul = 0f;
    private PercentAccumulator growthSpeedAccum;
    public float GrowthSpeedMul => growthSpeedMul;

    // 포자막(Shield) 관련 스킬 스탯 - EHealthComponent가 ISporeShieldStatProvider로 읽어감
    private float shieldDamageMultiplier = 1f;   // 포자 절단
    private ValueAccumulator shieldDamageAccum;
    private float shieldPenetrationPercent = 0f; // 포자 관통력
    private PercentAccumulator shieldPenetrationAccum;
    private float shieldRegenReductionMul = 0f;  // 포자 회복 억제
    private PercentAccumulator shieldRegenReductionAccum;

    public float ShieldDamageMultiplier => shieldDamageMultiplier;
    public float ShieldPenetrationPercent => shieldPenetrationPercent;
    public float ShieldRegenReductionMul => shieldRegenReductionMul;

    // 포자막 폭발 관련 스킬 스탯
    [SerializeField] private LayerMask treeLayerForExplosion;
    [SerializeField] private float baseShieldExplosionDamage = 20f;
    private const float BaseShieldExplosionRange = 1.5f; // 맞은 타일 주변 8개 이웃 타일(대각선 포함 3x3)이 포함되는 반경

    private bool bShieldExplosionUnlocked = false;
    private float shieldExplosionDamageMultiplier = 1f;
    private PercentAccumulator shieldExplosionDamageAccum;
    private float shieldExplosionRangeMultiplier = 1f;
    private PercentAccumulator shieldExplosionRangeAccum;
    private float shieldExplosionResearchChance = 0f;
    private PercentAccumulator shieldExplosionResearchAccum;

    // 포자막 폭발 VFX - top/bottom 주변에서 인터벌을 두고 연쇄적으로 재생
    private const int SporeExplosionVfxMinCount = 4;
    private const int SporeExplosionVfxMaxCount = 4;
    private const float SporeExplosionVfxInterval = 0.15f;
    private const float SporeExplosionVfxSpread = 0.25f;
    // 폭발 시작 랜덤 지연 상한(초) - 연쇄 폭발이 같은 프레임에 몰려 VFX/폭발음이 겹치지 않도록 흩어 놓는다.
    private const float SporeExplosionStartDelayMax = 0.1f;
    // ClearTrees마다 증가. 지연·연타 중이던 포자막 폭발이 이 값이 바뀐 것을 보고 다음 맵의 나무를 때리지 않고 끝난다.
    private int shieldExplosionVersion = 0;
    // 코루틴 루프에서 매번 new WaitForSeconds를 생성하면 반복마다 GC 쓰레기가 생기므로 캐싱해서 재사용한다.
    private static readonly WaitForSeconds sporeExplosionVfxWait = new WaitForSeconds(SporeExplosionVfxInterval);

    // 별자리(Constellation) 관련 스킬 스탯 - StarrootForest 전용
    private const float BaseConstellationDamage = 200f;
    // 별자리 잔상 간격 - 잔상마다 노바 마법진이 다시 터지므로 앞 폭발과 구분되게 1초를 둔다.
    private const float ConstellationHitInterval = 1.0f;
    private static readonly WaitForSeconds constellationHitWait = new WaitForSeconds(ConstellationHitInterval);

    // 별자리 발현 폭발 기본 범위 - 별자리 중심의 바닥 타원(가로 반지름, 세로는 절반).
    private const float BaseConstellationBlastRadius = 4.0f;

    // 현재 별자리 발현 폭발 범위(가로 반지름). 폭발 판정과 노바 마법진이 발현 시점에 이 값을 같이 써서 보이는 범위와
    // 피격 범위를 항상 같게 하고, Stage3TreeGenerationStrategySO는 별자리 생성 시점의 이 값 안쪽에 별을 놓는다.
    // 범위 증가 특성이 생기면 여기서 배율을 곱한다(모든 별자리에 똑같이 적용되고, 범위가 줄지 않는 한 별은 링 안에 남는다).
    public float CurrentConstellationBlastRadius => BaseConstellationBlastRadius;

    // 폭발 판정 후보 조회 반경 여유 - 나무 윗부분(topRoot)은 밑동보다 위에 있어, 윗부분만 타원에 드는 나무도 놓치지 않게 넓힌다.
    private const float ConstellationBlastScanMargin = 1.5f;

    // 별자리 발현 광선 VFX - VFX_ConstellationPixelLaser. 서로 다른 그룹(또는 별자리 잔상의 여러 발)이
    // 동시에 발현될 수 있으므로 풀에서 매번 새 인스턴스를 꺼내 쓴다. 예전 VFX_LightningZap 풀러가 있던
    // 슬롯을 그대로 이어받는다.
    [UnityEngine.Serialization.FormerlySerializedAs("lightningZapCreator")]
    [SerializeField] private ConstellationPixelLaserCreator constellationLaserCreator;

    // 현재 비행/발광 중인 레이저들 - 던전 이탈 시(ClearObjManager) 강제 반환하기 위해 추적한다.
    private readonly List<PresentationLayer.VFX.ConstellationPixelLaser> activeConstellationLasers = new List<PresentationLayer.VFX.ConstellationPixelLaser>();

    // 반환 이벤트를 이미 구독한 레이저 인스턴스(풀 인스턴스당 한 번만 구독한다).
    private readonly HashSet<PresentationLayer.VFX.ConstellationPixelLaser> subscribedConstellationLasers = new HashSet<PresentationLayer.VFX.ConstellationPixelLaser>();

    // 별자리 폭발 판정 - 노바 충격파가 퍼지며 타원 범위 안의 나무를 중심에서 바깥 순서로 맞힌다.
    // 폭발 시점에 범위 안 나무마다 "파동 선두가 닿는 시각"을 미리 계산해 두고, 시간 순으로 적용한다.
    private struct ConstellationHit
    {
        public TreeObj tree;
        public Vector3 rootPos;   // 계산 시점의 위치 - 그 사이 풀로 반환/재사용된 나무를 걸러내는 데 쓴다.
        public float hitTime;     // 폭발 후 파동 선두가 닿는 시각(초)
    }

    // 발현한 별자리의 군집 나무 전체와 각 나무의 스폰 밑동 좌표(같은 순서) - Stage3TreeGenerationStrategySO가 넘긴 목록을 그대로 쓴다.
    private struct ConstellationCluster
    {
        public List<TreeObj> trees;
        public List<Vector3> rootPositions;
    }

    private static readonly Comparison<ConstellationHit> ConstellationHitTimeComparison = (a, b) => a.hitTime.CompareTo(b.hitTime);
    // 같은 비교를 IComparer로 감싼 것. List.Sort(Comparison)이 정렬마다 만드는 비교 객체를 없앤다.
    private static readonly IComparer<ConstellationHit> ConstellationHitTimeComparer = Comparer<ConstellationHit>.Create(ConstellationHitTimeComparison);

    // 발현 폭발 타격음 칸(초). 파동(0.4초) 안에서 범위 안쪽 나무는 거의 한꺼번에 맞아, 나무마다 타격음을 내면 체력 비율마다
    // 다른 피치의 타격음이 수십 개 겹친다. 폭발 한 번 안에서 이 간격의 칸마다 처음 맞은 나무 한 그루만 타격음을 내고
    // 나머지는 소리 없이 맞는다(피해·진동·낙인은 같다) - 타격음이 파동을 따라 몇 번만 이어 들린다.
    private const float ConstellationHitSoundSlot = 0.08f;

    // 폭발마다 쓰는 타격 목록 - 잔상으로 여러 폭발이 동시에 돌 수 있어 폭발별로 하나씩 빌려 쓰고 돌려놓는다.
    private readonly Stack<List<ConstellationHit>> spareConstellationHitLists = new Stack<List<ConstellationHit>>();

    // 포자막 폭발/별똥별 착탄 범위 판정용 결과 리스트 풀. 판정 도중 다른 판정이 중첩될 수 있으므로 호출마다 하나씩 빌려 쓰고 돌려준다.
    private readonly Stack<List<IStaticCollidable>> spareExplosionScanLists = new Stack<List<IStaticCollidable>>();

    private List<IStaticCollidable> RentExplosionScanList()
    {
        return 0 < spareExplosionScanLists.Count ? spareExplosionScanLists.Pop() : new List<IStaticCollidable>(32);
    }

    private void ReturnExplosionScanList(List<IStaticCollidable> _list)
    {
        _list.Clear();
        spareExplosionScanLists.Push(_list);
    }

    // 활성 나무의 그림자 반경/충돌 오프셋 상한. EnvironmentInteractionManager가 그림자 판정 후보를 공간 해시로 모을 때
    // 보수적인 탐색 반경을 잡는 데 쓴다. 한 번 커지면 줄이지 않는다(상한이므로 결과에 영향 없음).
    private float maxTreeTopShadowRadius = 0f;
    private float maxTreeCollisionOffsetMagnitude = 0f;
    public float MaxTreeTopShadowRadius => maxTreeTopShadowRadius;
    public float MaxTreeCollisionOffsetMagnitude => maxTreeCollisionOffsetMagnitude;

    // 폭발 판정 후보 조회 버퍼 - 계산은 콜백 없이 동기로 끝나므로 하나를 공유해도 안전하다.
    private readonly List<IStaticCollidable> constellationScanBuffer = new List<IStaticCollidable>(64);

    private bool bConstellationManifestUnlocked = false;

    // 별자리 발현(별 등장·점선·발현)이 켜져 있는지. 3스테이지(별자리 숲 전략)에서는 맵 기본 기믹이라 특성과 무관하게 항상 켜지고,
    // 그 밖에서는 예전처럼 "별자리 발현" 특성 여부를 따른다.
    private bool IsConstellationManifestActive =>
        currentTreeGenerationStrategy is Stage3TreeGenerationStrategySO || bConstellationManifestUnlocked;

    private float starMarkDamageMultiplier = 1f;          // 별표식 베기
    private ValueAccumulator starMarkDamageAccum;

    // 3스테이지 배리어의 데미지 감소율. 기본 100%(모든 피해를 막음)에서 "배리어 관통력" 특성이 N%p씩 낮춘다.
    private const float BaseBarrierDamageReduction = 1f;
    private float barrierPenetrationPercent = 0f;         // 배리어 관통력 (0.1 = 10%p)
    private PercentAccumulator barrierPenetrationAccum;
    public float BarrierDamageReduction => Mathf.Clamp01(BaseBarrierDamageReduction - barrierPenetrationPercent);
    private float constellationDamageMultiplier = 1f;     // 별자리 데미지
    private PercentAccumulator constellationDamageAccum;
    private int constellationHitCount = 1;                // 별자리 잔상
    private float manifestationBrandBonusMultiplier = 0f; // 발현 낙인
    private ValueAccumulator manifestationBrandBonusAccum;

    // 그룹별 재진입 방지 가드 - groupStarPositions[groupId]와 동일한 List<Vector3> 참조를 키로 쓴다.
    // 발현 폭발 자신의 데미지가 같은 그룹의 다른 별 표식 나무를 맞혀 재귀적으로 재트리거하는 것만 막고,
    // 서로 다른 그룹(다른 List 인스턴스)은 동시에 진행돼도 서로 막지 않는다.
    private readonly HashSet<List<Vector3>> activeConstellationGroups = new HashSet<List<Vector3>>();

    // 그룹의 별이 전부 안착 -> 사라짐 연출을 마쳐 InDungeonVFXManager.ConstellationManifestReadyEvent가
    // 발생할 때까지, 별자리 VFX에 필요한 별 위치 목록을 groupId 기준으로 보관해둔다.
    private readonly Dictionary<int, List<Vector3>> pendingConstellationStarPositions = new Dictionary<int, List<Vector3>>();
    // 같은 기간 동안 보관하는 군집 나무 목록 - 발현 폭발이 범위 밖 군집 나무의 배리어까지 깨는 데 쓴다.
    private readonly Dictionary<int, ConstellationCluster> pendingConstellationClusters = new Dictionary<int, ConstellationCluster>();

    // ClearTrees마다 증가 - 대기 중이던 ConstellationManifestRoutine이 이전 런의 발현을 이어서 쏘지 않게 한다.
    private int constellationManifestVersion = 0;

    // 발현 낙인이 찍힌 나무와, 그 나무를 감싸고 도는 별 이펙트(VFX_BrandStarWrap). 풀/프리팹이 없어 별을
    // 띄우지 못한 나무는 null로 들어간다 - 그래도 키가 있어야 같은 나무가 다시 맞았을 때 각인이 반복되지 않는다.
    // 낙인은 나무가 풀로 돌아갈 때(ResetTree)만 풀리므로, 별 이펙트도 OnReleaseTree에서 함께 걷는다.
    private readonly Dictionary<TreeObj, PresentationLayer.VFX.VFX_BrandStarWrap> manifestationBrandWraps
        = new Dictionary<TreeObj, PresentationLayer.VFX.VFX_BrandStarWrap>();

    public float StarMarkDamageMultiplier => starMarkDamageMultiplier;
    // 과열(4스테이지 불씨) 피해 배율. 나무가 받는 피해(화상 틱 제외)의 마지막에 곱한다. 캐릭터가 없거나 과열이 0이면 1이다.
    public float OverheatDamageMultiplier => character != null ? character.OverheatDamageMultiplier : 1f;

    // 별의 주시(Star Gaze) - 모든 숲에서 발동, 화면 범위 내 가장 가까운 나무에 주기적으로 별똥별 낙하
    private const float StarGazeInterval = 10f;
    private const float StarGazeDamage = 10000f;
    private const float StarGazeImpactRange = BaseShieldExplosionRange; // 포자막 폭발과 동일한 범위(고정값, 업그레이드와 무관)

    private bool bStarGazeUnlocked = false;
    private Coroutine starGazeCoroutine;

    // 귀환 절차(GameEnd)가 시작되어 별똥별을 더 이상 떨어뜨리면 안 되는 상태인지.
    //
    // StarGazeRoutine은 매니저 생애주기 동안 도는 무한 루프인데, 나무가 정리되는 시점은 씬 전환의
    // ClearObjManager()라 그 사이(차량 탑승 ~ 카메라 상승) 구간에는 activeTrees가 그대로 살아 있다.
    // 그래서 하늘로 올라가는 연출 도중에 별똥별이 떨어지고 카메라까지 흔들렸다.
    //
    // NPCPauseRequestedEvent / FlyingItemPauseRequestedEvent와 완전히 같은 생애주기를 따른다.
    // (GameEnd에서 세우고, 경고창을 취소한 경우에만 AbortGameEnd에서 되돌린다)
    private bool bStarGazeSuspendedByGameEnd = false;

    // [본편] 원정이 끝난 순간(귀환 확정 · 쓰러짐)부터 숲의 나무가 피해를 받지 않게 막았는지(FreezeTreesForRunEnd).
    // 막은 뒤에 새로 돋는 나무도 같이 막는다(SpawnTreeAt). 다음 원정의 ClearObjManager가 되돌리고, 나무 표시는 풀 반환 때 ResetTree가 푼다.
    private bool bTreesFrozenForRunEnd = false;

    /// <summary>이번 원정의 종료 상태. 진입점/거부 규칙은 ERunEndState 주석 참조. ResetRunEnd()로 되돌린다.</summary>
    public ERunEndState RunEndState { get; private set; } = ERunEndState.None;

    // GameEnd()가 경고창을 띄우며 걸어둔 PauseInteractKey(+1)가 아직 답을 못 받은 상태인지.
    // 사망으로 원정이 먼저 끝나면 그 답은 오지 않으므로(결과창이 경고창을 결과 신호 없이 닫는다)
    // MarkRunEndedByDeath()가 대신 상쇄한다. PauseInteractKey는 카운터라 짝이 안 맞으면
    // 상호작용 키가 다음 세션까지 죽는다.
    private bool bWarningPending = false;

    // HandleGameEnd()의 "아이템 떨구기 → 탑승" 지연 타이머. 이 매니저는 씬을 넘어 살아남으므로
    // (GameInstaller 소속) 원정이 리셋될 때 반드시 같이 멈춰야 새 원정에서 뒤늦게 탑승이 터지지 않는다.
    private Coroutine gameEndRoutine;

    // // 퍼블릭 초기화 및 제어 메서드

    public void Initialize(IEnvironmentProvider _environmentProvider, IInventoryChecker _inventoryChecker, InputManager _inputManager,
    IInventory _characterInventory, OffroadContainer _offroadContainer, InDungeonResultManager _inDungeonResultManager)
    {
        ApplyNewGamePlusBalance();
        offroadContainer = _offroadContainer;
        characterInventory = _characterInventory;
        inputManager = _inputManager;
        environmentProvider = _environmentProvider;
        mainCam = Camera.main;
        inventoryChecker = _inventoryChecker;
        inDungeonResultManager = _inDungeonResultManager;

        itemManager = GetComponentInChildren<ItemManager>();
        itemManager.Initialize(_inventoryChecker, character, environmentProvider);

        lootManager = GetComponentInChildren<LootManager>();
        lootManager.Initialize();
        lootManager.LootDataCommittedEvent -= OnLootDataCommitted;
        lootManager.LootDataCommittedEvent += OnLootDataCommitted;
        lootManager.LootArrivedEvent -= OnLootArrived;
        lootManager.LootArrivedEvent += OnLootArrived;

        inDungeonVFXManager = GetComponentInChildren<InDungeonVFXManager>();
        inDungeonVFXManager.Initialize();
        inDungeonVFXManager.ConstellationManifestReadyEvent -= OnConstellationManifestReady;
        inDungeonVFXManager.ConstellationManifestReadyEvent += OnConstellationManifestReady;

        // "별자리 발현" 특성이나 맵 전략이 매니저 초기화보다 먼저 정해졌을 수도 있으므로 점선 표시 여부를 현재 상태로 맞춘다.
        RefreshConstellationDottedLinesVisible();

        if (constellationLaserCreator != null)
        {
            constellationLaserCreator.LaserDestroyedEvent -= OnConstellationLaserDestroyed;
            constellationLaserCreator.LaserDestroyedEvent += OnConstellationLaserDestroyed;
            constellationLaserCreator.Initialize();
        }

        gridWidth = environmentProvider.tilemapDataProvider.GridWidth;
        int gridHeight = environmentProvider.tilemapDataProvider.GridHeight;
        treeGridMap = new TreeObj[gridWidth * gridHeight];

        cullingDistances = new float[] { cullingDistance };
        spheres = new BoundingSphere[2500]; // 최대 개수에 맞춰 미리 할당
        onCullingStateChangedDelegate = OnCullingStateChanged;

        treePool = new ObjectPool<TreeObj>(
            createFunc: OnCreateTree,
            actionOnGet: OnGetTree,
            actionOnRelease: OnReleaseTree,
            actionOnDestroy: OnDestroyTree,
            collectionCheck: PoolSettings.CollectionCheck,
            defaultCapacity: 200,
            maxSize: 2500
        );

        if (itemManager != null)
        {
            itemManager.LogItemAcquiredEvent -= OnItemAcquired;
            itemManager.LogItemAcquiredEvent += OnItemAcquired;

            itemManager.CarrotItemAcquiredEvent -= CarrotItemAcquired;
            itemManager.CarrotItemAcquiredEvent += CarrotItemAcquired;

            itemManager.GemOreItemAcquiredEvent -= GemOreItemAcquired;
            itemManager.GemOreItemAcquiredEvent += GemOreItemAcquired;

            itemManager.EmberItemAcquiredEvent -= EmberItemAcquired;
            itemManager.EmberItemAcquiredEvent += EmberItemAcquired;

            itemManager.EmberGuideCollectedEvent -= EmberGuideCollected;
            itemManager.EmberGuideCollectedEvent += EmberGuideCollected;
        }
    }

    // MainMenu → Dungeon 튜토리얼 하차 연출(InDungeonSystem.TutorialRideExitCoroutine)에서 호출하는 공개 래퍼.
    public void PlayCharacterGetOffVFX(Vector3 _position)
    {
        inDungeonVFXManager?.PlayCharacterGetOffVFX(_position);
    }

    public void Release()
    {
        StopGrowth();
        ClearTrees();

        if (offroadVehicle != null)
        {
            offroadVehicle.PortalActivated -= OnPortalActivated;
        }

        if (cullingGroup != null)
        {
            cullingGroup.onStateChanged = null;
            cullingGroup.Dispose();
            cullingGroup = null;
        }

        itemManager.LogItemAcquiredEvent -= OnItemAcquired;

        itemManager.CarrotItemAcquiredEvent -= CarrotItemAcquired;
        itemManager.GemOreItemAcquiredEvent -= GemOreItemAcquired;
        itemManager.EmberItemAcquiredEvent -= EmberItemAcquired;
        itemManager.EmberGuideCollectedEvent -= EmberGuideCollected;

        if (lootManager != null)
        {
            lootManager.LootDataCommittedEvent -= OnLootDataCommitted;
            lootManager.LootArrivedEvent -= OnLootArrived;
        }

        if (constellationLaserCreator != null)
        {
            constellationLaserCreator.LaserDestroyedEvent -= OnConstellationLaserDestroyed;
        }

        if (inDungeonVFXManager != null)
        {
            inDungeonVFXManager.ConstellationManifestReadyEvent -= OnConstellationManifestReady;
        }
    }

    public void SetupItemManagerCulling()
    {
        itemManager.SetupCulling();
    }

    public void SetupForMapType(MapType _mapType)
    {
        currentMapType = _mapType;

        // 먼저 반드시 비운다. 예전엔 목록에서 해당 MapType을 못 찾거나 strategy가 비어 있으면 그대로
        // return해버려서 "직전 던전의 전략"이 그대로 남았다. 그러면 예컨대 별무리 숲에서 나온 직후
        // 데이터가 빠진 숲으로 들어갔을 때 별 표식/별자리 발현 로직이 엉뚱한 숲에서 계속 돈다.
        // 인스펙터 기본값(currentTreeGenerationStrategy)은 비어 있으므로 여기서 null로 두면
        // 나무가 아예 생성되지 않아, 데이터 누락이 조용히 묻히지 않고 즉시 드러난다.
        // 직전 던전에서 만든 런타임 사본을 반드시 파괴한다. Instantiate로 만든 ScriptableObject는
        // 어떤 씬에도 속하지 않아서, 참조만 끊으면 회수되지 않고 그대로 남는다(진입마다 하나씩 누적).
        // 별뿌리 숲 전략은 그 사본이 treeTriggerGroupDict/groupStarPositions까지 붙들고 있다.
        // 인스펙터에서 직접 꽂아둔 에셋은 절대 파괴하면 안 되므로 우리가 만든 사본만 지운다.
        DestroyOwnedStrategyInstance();

        currentTreeGenerationStrategy = null;

        if (mapTypeTreeGenerationDatas != null)
        {
            for (int i = 0; i < mapTypeTreeGenerationDatas.Count; i++)
            {
                if (mapTypeTreeGenerationDatas[i].mapType != _mapType) continue;
                if (mapTypeTreeGenerationDatas[i].strategy == null) break;

                currentTreeGenerationStrategy = Instantiate(mapTypeTreeGenerationDatas[i].strategy);
                ownedStrategyInstance = currentTreeGenerationStrategy;
                currentTreeGenerationStrategy.currentMapType = _mapType;
                RefreshConstellationDottedLinesVisible();
                return;
            }
        }

        RefreshConstellationDottedLinesVisible();

        // Debug.LogError는 Sentry가 스택과 함께 자동 수집하므로 별도 전송 코드가 필요 없다.
        Debug.LogError($"[InDungeonObjectManager] MapType '{_mapType}'에 대응하는 TreeGenerationStrategy를 " +
            "찾지 못했습니다(mapTypeTreeGenerationDatas 확인 필요). 이 던전에서는 나무가 생성되지 않습니다.");
    }

    /// <summary>
    /// 현재 던전의 ForestType을 기록한다. 전리품별 확률 드랍 숲과 구제(보장) 드랍 범위를 OnTreeDead에서
    /// 이 값으로 판정한다(구제 범위는 PityStart 상수 주석 참조). 또한 매 던전 진입마다 런 단위 상태를
    /// 리셋하고, 이번 런의 구제 임계값을 뽑는다.
    /// </summary>
    public void SetupForForestType(ForestType _forestType)
    {
        currentForestType = _forestType;
        bLostAndFoundBoxSpawnedThisRun = false;
        lostAndFoundBoxWideGreenTreeKillCount = 0;

        bSporePotionSpawnedThisRun = false;
        sporePotionFluffyTreeKillCount = 0;
        sporePotionTierThisRun = GetLootGrowthTier(LootType.SporePotion);
        // [새 게임+] 균사망 연쇄 드라이버를 첫 발동 전에 만들어 둔다(첫 발동 프레임에 메쉬를 만들지 않게).
        if (NewGamePlusMode.IsActive && 0 < sporePotionTierThisRun) PresentationLayer.VFX.VFX_NGPlusMycelium.Prepare(ngPlusMyceliumMaterial);

        bStarCompassSpawnedThisRun = false;
        starCompassTreeKillCount = 0;
        starCompassTierThisRun = GetLootGrowthTier(LootType.StarCompass);
        BeginMeteorShowerVisit();

        bObsidianCharmSpawnedThisRun = false;
        obsidianCharmTreeKillCount = 0;
        obsidianCharmTierThisRun = GetLootGrowthTier(LootType.ObsidianCharm);
        BeginQuakeVisit();

        // 구제 임계값 - 이번 런에 구제 대상인 것만, 오래된 지역 것부터 "앞 전리품 뒤 다시 min~max그루"씩
        // 이어 붙인다. 대상이 하나면 지금까지와 같은 min~max그루째이고, 여럿이면 같은 나무에서 한꺼번에
        // 쏟아지지 않고 차례로 나온다. 대상이 아닌 전리품의 임계값은 OnTreeDead에서 읽히지 않는다.
        pityTreeKillCount = 0;
        int pityKillsSoFar = 0;
        lostAndFoundBoxPityThreshold = RollPityThreshold(IsPityPending(bHasAcquiredLostAndFoundBox, LostAndFoundBoxPityStart),
            lostAndFoundBoxPityMinKills, lostAndFoundBoxPityMaxKills, ref pityKillsSoFar);
        // "포자 포션"은 포자막 폭발 특성을 배운 뒤에만 드랍 대상이다. 안 배웠으면 구제 순번도 차지하지 않는다.
        sporePotionPityThreshold = RollPityThreshold(bShieldExplosionUnlocked && IsPityPending(bHasAcquiredSporePotion, SporePotionPityStart),
            sporePotionPityMinKills, sporePotionPityMaxKills, ref pityKillsSoFar);
        starCompassPityThreshold = RollPityThreshold(IsPityPending(bHasAcquiredStarCompass, StarCompassPityStart),
            starCompassPityMinKills, starCompassPityMaxKills, ref pityKillsSoFar);
        obsidianCharmPityThreshold = RollPityThreshold(IsPityPending(bHasAcquiredObsidianCharm, ObsidianCharmPityStart),
            obsidianCharmPityMinKills, obsidianCharmPityMaxKills, ref pityKillsSoFar);
    }

    /// <summary>아직 얻지 못한 전리품이고, 현재 숲이 그 전리품의 구제 범위(시작 숲 이후)에 들어가는지.</summary>
    private bool IsPityPending(bool _bHasAcquired, ForestType _pityStartForest)
    {
        return !_bHasAcquired && currentForestType >= _pityStartForest;
    }

    /// <summary>
    /// 구제 대상이면 앞선 대상의 임계값(_pityKillsSoFar) 뒤에 min~max그루를 더한 값을 돌려주고 누적값을 갱신한다.
    /// 대상이 아니면 0을 돌려주고 누적값은 그대로 둔다.
    /// </summary>
    private static int RollPityThreshold(bool _bPending, int _minKills, int _maxKills, ref int _pityKillsSoFar)
    {
        if (!_bPending) return 0;

        _pityKillsSoFar += UnityEngine.Random.Range(_minKills, _maxKills + 1);
        return _pityKillsSoFar;
    }

    /// <summary>
    /// 지금 프레스티지 레벨을 맞춘다. 씬 진입마다(세이브 로드 직후 포함) GameInstaller가 부르며, 성장 알림은
    /// 보내지 않는다 - 로드로 값이 처음 채워지는 것을 "성장"으로 보면 안 되기 때문이다.
    /// </summary>
    public void SyncPrestigeLevel(int _prestigeLevel)
    {
        currentPrestigeLevel = _prestigeLevel;
    }

    /// <summary>
    /// 프레스티지 레벨이 실제로 올랐을 때(PrestigeLevelIncreasedSignal). 성장형 전리품의 단계가 바뀌면 알린다.
    /// </summary>
    public void PrestigeLevelIncreased(int _prestigeLevel)
    {
        Span<int> tiersBefore = stackalloc int[GrowthLootTypes.Length];
        for (int i = 0; i < GrowthLootTypes.Length; i++)
        {
            tiersBefore[i] = GetLootGrowthTier(GrowthLootTypes[i]);
        }

        currentPrestigeLevel = _prestigeLevel;

        for (int i = 0; i < GrowthLootTypes.Length; i++)
        {
            int tierAfter = GetLootGrowthTier(GrowthLootTypes[i]);
            if (tiersBefore[i] != tierAfter)
            {
                // 본 단계 기록이 아직 없으면 바뀌기 전 단계를 먼저 기록한다(전리품 화면을 안 연 채 성장해도 "방금 성장"이 뜨게).
                if (0 > FindSeenLootGrowthIndex(GrowthLootTypes[i]) && 0 < tiersBefore[i])
                {
                    SetSeenLootGrowthTier(GrowthLootTypes[i], tiersBefore[i]);
                }

                LootGrowthTierChangedEvent?.Invoke(GrowthLootTypes[i], tierAfter);
            }
        }
    }

    // 프레스티지 레벨에 따라 성장하는 전리품(GetLootGrowthTier가 0이 아닌 값을 돌려줄 수 있는 것).
    private static readonly LootType[] GrowthLootTypes = { LootType.LostAndFoundBox, LootType.SporePotion, LootType.StarCompass, LootType.ObsidianCharm };

    public int GetLootGrowthTier(LootType _lootType)
    {
        switch (_lootType)
        {
            case LootType.LostAndFoundBox:
                return bHasAcquiredLostAndFoundBox ? GetGrowthTier(lostAndFoundBoxTier2PrestigeLevel, lostAndFoundBoxTier3PrestigeLevel) : 0;
            case LootType.SporePotion:
                return bHasAcquiredSporePotion ? GetGrowthTier(sporePotionTier2PrestigeLevel, sporePotionTier3PrestigeLevel) : 0;
            case LootType.StarCompass:
                return bHasAcquiredStarCompass ? GetGrowthTier(starCompassTier2PrestigeLevel, starCompassTier3PrestigeLevel) : 0;
            case LootType.ObsidianCharm:
                // II(꽃) 단계 없이 I → III으로 바로 자란다.
                return bHasAcquiredObsidianCharm ? GetGrowthTier(obsidianCharmTier3PrestigeLevel, obsidianCharmTier3PrestigeLevel) : 0;
            default:
                return 0;
        }
    }

    public int GetNextGrowthPrestigeLevel(LootType _lootType)
    {
        int tier = GetLootGrowthTier(_lootType);
        if (tier <= 0 || 3 <= tier) return 0;

        switch (_lootType)
        {
            case LootType.LostAndFoundBox:
                return 1 == tier ? lostAndFoundBoxTier2PrestigeLevel : lostAndFoundBoxTier3PrestigeLevel;
            case LootType.SporePotion:
                return 1 == tier ? sporePotionTier2PrestigeLevel : sporePotionTier3PrestigeLevel;
            case LootType.StarCompass:
                return 1 == tier ? starCompassTier2PrestigeLevel : starCompassTier3PrestigeLevel;
            case LootType.ObsidianCharm:
                return obsidianCharmTier3PrestigeLevel;
            default:
                return 0;
        }
    }

    private int GetGrowthTier(int _tier2PrestigeLevel, int _tier3PrestigeLevel)
    {
        if (currentPrestigeLevel >= _tier3PrestigeLevel) return 3;
        if (currentPrestigeLevel >= _tier2PrestigeLevel) return 2;
        return 1;
    }

    public void RestoreOwnedLoots(List<LootType> _loots)
    {
        currentOwnedLoots.Clear();
        if (_loots != null)
        {
            currentOwnedLoots.AddRange(_loots);
        }
    }

    /// <summary>
    /// 새 게임+ 시작 혜택: 바람개비 씨앗(LostAndFoundBox)을 처음부터 가진 상태로 만든다.
    /// 숲에서 줍는 획득(OnLootDataCommitted)과 달리 결과창 집계·획득 이벤트·도전과제는 거치지 않는다.
    /// 기본으로 주어진다는 것을 보여 주도록 마을 기둥 첫 등장 연출(하늘에서 떨어짐)은 예약해, 첫 마을에서
    /// 조작이 풀리는 순간(메인메뉴 → 마을: MainMenuIntroEnd) 숲에서 처음 얻은 전리품과 같은 연출로 떨어진다.
    /// 대시는 평소처럼 GameInstaller가 씬 진입 때 이 영구 획득 여부로 켠다.
    /// </summary>
    public void GrantStartingLostAndFoundBox()
    {
        if (!currentOwnedLoots.Contains(LootType.LostAndFoundBox))
        {
            currentOwnedLoots.Add(LootType.LostAndFoundBox);
        }

        QueuePillarRevealIfFirst(bHasAcquiredLostAndFoundBox, LootType.LostAndFoundBox);
        bHasAcquiredLostAndFoundBox = true;
    }

    /// <summary>
    /// 전리품 획득 데이터 확정. 런 진행 중에는 도착 순간에, 런이 끝나는 순간 공중에 있던 것은
    /// 도착을 기다리지 않고 바로 불린다(LootManager.CommitRunEnd). 전리품 하나당 한 번만 불린다.
    /// </summary>
    private void OnLootDataCommitted(LootType _lootType)
    {
        if (!currentOwnedLoots.Contains(_lootType))
        {
            currentOwnedLoots.Add(_lootType);
        }

        // currentOwnedLoots는 "영구 소지 목록"이라 예전 런에서 얻은 것도 들어 있다.
        // 결과창은 "이번 런에서 얻은 것"만 보여줘야 하므로 런 단위 집계를 따로 남긴다.
        inDungeonResultManager?.AddAcquiredLoot(_lootType);

        LootAcquiredEvent?.Invoke(_lootType);

        if (_lootType == LootType.LostAndFoundBox)
        {
            // 대시는 여기서 켜지 않는다. 다음 숲 방문부터 GameInstaller가 영구 획득 여부로 켠다.
            QueuePillarRevealIfFirst(bHasAcquiredLostAndFoundBox, _lootType);
            bHasAcquiredLostAndFoundBox = true;
        }
        else if (_lootType == LootType.SporePotion)
        {
            QueuePillarRevealIfFirst(bHasAcquiredSporePotion, _lootType);
            bHasAcquiredSporePotion = true;
        }
        else if (_lootType == LootType.StarCompass)
        {
            // 별자리 표식은 이제 항상 기본으로 표시되므로, 이 아이템은 획득해도 별도 효과가 없다.
            QueuePillarRevealIfFirst(bHasAcquiredStarCompass, _lootType);
            bHasAcquiredStarCompass = true;
        }
        else if (_lootType == LootType.ObsidianCharm)
        {
            QueuePillarRevealIfFirst(bHasAcquiredObsidianCharm, _lootType);
            bHasAcquiredObsidianCharm = true;
        }

        // 씨앗 획득 도전과제. 이미 해금됐으면 아무 일도 없다. (이어하기 때 GameInstaller.LoadGame에서도 다시 시도)
        SteamAchievementService.UnlockSeed(_lootType);
    }

    /// <summary>
    /// 전리품이 실제로 캐릭터에게 도착한 순간의 획득 피드백. 데이터는 OnLootDataCommitted가 맡는다.
    /// </summary>
    private void OnLootArrived(LootType _lootType)
    {
        // LogItem 획득과 동일한 획득 피드백(사운드 + 캐릭터 뽀잉 연출)을 LootItem 획득 시에도 재생한다.
        Sound.PlayUI(SoundID.GetItem);
        character?.PlayItemAcquireBounce();
        character?.PlayItemAcquireFlash();
    }

    public void SetDungeonData(DungeonData _dungeonData)
    {
        dungeonData = _dungeonData;
    }

    /// <summary>
    /// 나무 초기 스폰은 (특히 3스테이지처럼 개체수가 많은 맵에서) 프레임 분산 코루틴으로 실행되므로
    /// 즉시 끝나지 않을 수 있다. 스폰이 실제로 끝난 뒤 이어져야 하는 로직(구름 걷힘, NPC 스폰 등)은
    /// 이 호출 다음 줄이 아니라 반드시 _onSpawnComplete 콜백에서 처리해야 한다.
    /// </summary>
    public void ReadyTrees(List<Vector3> _grassTileWorldPositions, Action _onSpawnComplete = null)
    {
        grassTileWorldPositions = _grassTileWorldPositions;

        if (spawnTreesCoroutine != null)
        {
            StopCoroutine(spawnTreesCoroutine);

            // StopCoroutine으로 중단된 이터레이터는 try/finally의 finally가 실행된다는 보장이 없다.
            // 일괄 스폰 구간(SpawnInitialTreesRoutine)에서 끊기면 deferCullingSync가 true로 굳어버리고,
            // 그 뒤로 스폰되는 나무가 전부 "비활성"으로만 설정된 채 다시 켜지지 않는다.
            // (지금은 아래 루틴이 곧 ClearTrees()를 거치며 finally로 되돌려주지만, 그 간접 의존을
            //  믿지 않고 중단 지점에서 바로 불변식을 복구한다)
            deferCullingSync = false;

            // 같은 이유로 스폰 타일 배치도 여기서 닫는다. 이미 심은 나무의 충돌/데코 타일을 반영해 두어야
            // 중단 전 상태가 "나무마다 즉시 SetTile 하던 때"와 같아진다(바로 뒤 루틴의 ClearTrees가 그 위에서 정리한다).
            environmentProvider?.tilemapDataProvider?.EndTreeSpawnTileBatch();
        }
        spawnTreesCoroutine = StartCoroutine(SpawnInitialTreesRoutine(_onSpawnComplete));
    }

    public void ReadyPortal()
    {
        if (offroadVehicle == null)
        {
            offroadVehicle = Instantiate(offroadVehiclePrefab, transform);
            offroadVehicle.Initialize(PortalType.ToTownPortal, environmentProvider, inputManager, characterInventory, offroadContainer,
            character.centerTransform);
            OffroadSpawnedEvent?.Invoke(offroadVehicle);

            // 차량이 없던 동안(= 타운에서 스킬을 적용/재적용하는 내내) 쌓아둔 수리 스킬 값을 지금 반영한다.
            // 아래 ResetObject()가 ResetRepairBox()로 이 값들을 읽으므로 반드시 그보다 먼저 호출해야 하고,
            // 이 생성 블록 안에 있어야 이후 회차에서 이중 적용되지 않는다.
            ApplyPendingRepairSkillsToVehicle();
        }

        Vector3 pos = GetVehicleSpawnPosition();

        offroadVehicle.transform.position = pos;
        // ResetPortal() 내부에서 발밑 타일 재등록 코루틴(StartCoroutine)을 실행하므로,
        // 코루틴이 비활성 상태의 게임 오브젝트에서 시작 실패하지 않도록 활성화를 먼저 한다.
        offroadVehicle.gameObject.SetActive(true);
        offroadVehicle.ResetObject();
        offroadVehicle.SetCanTravel(true);
        offroadVehicle.col.enabled = false;
        offroadVehicle.SetPicnicBasket(bHasPicnicBasket);
        BindPortalEvents();

        if (currentMapType == MapType.StarrootForest || currentMapType == MapType.MagmaForest)
        {
            offroadVehicle.ChangeSprite(currentMapType);
        }
        else
        {
            offroadVehicle.ResetSprite();
        }
    }

    public Vector3 GetPlayerStartPos()
    {
        return environmentProvider.tilemapDataProvider.GetPlayerSpawnPosition();
    }

    public void ClearObjManager()
    {
        // 이번 원정의 귀환 절차는 여기서 끝난다. 다음 던전은 다시 별똥별이 떨어져야 하므로
        // 플래그를 반드시 되돌린다. (starGazeCoroutine 자체는 매니저 생애주기 동안 계속 돈다)
        bStarGazeSuspendedByGameEnd = false;
        // 나무 피해 막기도 같은 지점에서 끝난다(막혀 있던 나무는 아래 ClearTrees의 풀 반환 · ResetTree가 푼다).
        bTreesFrozenForRunEnd = false;

        // 원정 종료 상태도 같은 지점에서 끝난다(재도전은 카메라 상승 완료, 귀환은 마을 셋업).
        ResetRunEnd();

        // 쿨타임 대기로 가득 찬 채 기다리던 지진("흑요 부적")의 자동 발동을 끈다. 이 매니저는 마을에서도 Update가 돌아서,
        // 끄지 않으면 바로 위 ResetRunEnd로 귀환 대기가 풀린 뒤 쿨타임이 끝나는 순간 마을에서 지진이 발동했다. 스택은 버리지 않고 남긴다 - 가득 찬 채 넘어간 스택은
        // 다음 숲에서 불씨를 주울 때 발동한다(BeginQuakeVisit, ChargeQuake).
        quakeCooldownRemaining = 0f;
        bQuakeWaitingCooldown = false;
        // 다음 숲의 입장 연출이 끝날 때(NotifyCharacterActivatedForQuake)까지 지진은 발동하지 않는다.
        bQuakeCharacterActivated = false;

        if (offroadVehicle != null)
        {
            offroadVehicle.SetVisualActive(false);
            offroadVehicle.gameObject.SetActive(false);
        }

        if (itemManager != null)
            itemManager.ReleaseAllItems();

        // LogItem/CarrotItem과 달리 이 호출이 빠져 있으면, 흡입 중이던 LootItem(예: 분실물 보관함)이
        // 씬 전환 후에도 영속 오브젝트 하위에 그대로 남아 계속 움직이는 버그가 생긴다.
        // 획득 데이터는 런 종료 시점(사망 판정 / 귀환 확정)에 이미 확정됐으므로 여기서는 정리만 한다.
        // 혹시 확정되지 않은 것이 남아 있으면 유실되지 않도록 이 자리에서 확정한다.
        if (lootManager != null)
            lootManager.CommitAndReleaseAllActive();

        // currentOwnedLoots는 "이번 런에서 얻은 것"이 아니라 "영구 소지 중인 전리품" 목록이라
        // 여기서 비우면 안 된다. 이 메서드는 마을 도착 시 GameInstaller.SetupGameInstaller()에서
        // 자동저장(AutoSaveReason.ArriveTown) 직전에 호출되므로, 예전엔 세이브에 항상 빈 목록이
        // 기록됐고 이어하기 시 HUD 포션 슬롯이 영영 복구되지 않았다.

        // 초기 스폰 코루틴이 아직 진행 중인 상태로 여길 진입하는 경우는 사실상 없지만(스폰이 끝나야
        // 던전이 플레이어에게 공개되므로), ClearTrees()가 activeTrees를 비운 뒤에도 스폰 코루틴이 계속
        // SpawnTreeAt을 호출해 activeTrees/풀 상태가 어긋나는 걸 방지하기 위해 방어적으로 먼저 멈춘다.
        if (spawnTreesCoroutine != null)
        {
            StopCoroutine(spawnTreesCoroutine);
            spawnTreesCoroutine = null;

            // ReadyTrees()와 같은 이유. 중단된 코루틴의 finally 실행은 보장되지 않으므로,
            // 일괄 스폰용 플래그를 중단 지점에서 직접 되돌린다.
            deferCullingSync = false;
            // 스폰 타일 배치도 같은 이유로 여기서 닫는다(이미 심은 나무의 타일을 반영한 뒤 아래 ClearTrees가 정리한다).
            environmentProvider?.tilemapDataProvider?.EndTreeSpawnTileBatch();
        }

        StopGrowth();
        StopDelayedGrassOpen();
        ClearTrees();

        // 원정이 끝났으니 이번 원정에 맞춰 만든 나무 사망 이펙트 공유 이미터를 해제한다(마을·다음 원정에서 매 프레임 갱신되지 않게).
        // 다음 원정은 나오는 나무에 맞춰 다시 만든다.
        inDungeonVFXManager?.ReleaseTreeDeadEffectEmitters();
    }

    // 이번 원정에서 나무가 오를 수 있는 최고 보석 단계(1 황금 ~ 3 무지개). 보석 사망 이펙트 공유 이미터를 원정 준비 중에 미리 만드는 데 쓴다.
    // 등급 확률(특성)로 뽑힐 수 있는 가장 높은 등급과, 쓰러지기 직전 Fascinating으로 올려 주는 황금 나무 보장을 본다.
    private int GetMaxGemStageThisRun()
    {
        TreeGrade maxGrade = TreeGrade.Normal;
        if (treeGradeProbs != null)
        {
            for (int i = 0; i < treeGradeProbs.Count; i++)
            {
                if (treeGradeProbs[i].probability > 0f && treeGradeProbs[i].grade > maxGrade) maxGrade = treeGradeProbs[i].grade;
            }
        }

        if (bGoldTreePityArmed && false == bGoldTreePityDone && maxGrade < TreeGrade.Fascinating) maxGrade = TreeGrade.Fascinating;

        return (int)maxGrade - (int)TreeGrade.Normal;
    }

    // // 프라이빗 로직 메서드

    private IEnumerator SpawnInitialTreesRoutine(Action _onSpawnComplete)
    {
        if (grassTileWorldPositions != null && grassTileWorldPositions.Count > 0)
        {
            SetupCullingGroup();
            StopGrowth();
            StopDelayedGrassOpen();
            ClearTrees();

            // 별뿌리숲 기믹 안내 화살표는 캐릭터가 조작 가능해질 때(이 뒤) 안내가 다시 뜨면 켜진다.
            SetStarMarkGuideActive(false);

            // 보석 사망 이펙트 공유 이미터를 던전이 공개되기 전에 만든다(이번 원정에서 나올 수 있는 단계만).
            // 계열·1스테이지 임팩트는 아래 초기 스폰에서 나무가 나올 때 만든다(OnGetTree).
            inDungeonVFXManager?.PrewarmGemTreeDeadVFX(GetMaxGemStageThisRun());

            // 4스테이지 불씨: 이전 원정의 불씨를 치우고 이번 맵에서 나오는지 정한다.
            // "산불 조심" 특성이면 다른 숲에서도 나오고, "불씨 드랍량 증가" 특성 배율을 이번 원정 동안 쓴다.
            itemManager?.BeginEmberRun(currentMapType, CanSpawnMoreEmbers,
                character != null && character.bEmberEverywhere, character != null ? character.EmberDropMultiplier : 1f, IsInOpenRestArea);
            bPreheatAppliedThisRun = false;

            // 일괄 스폰 구간에서는 나무마다 컬링 개수를 갱신하지 않는다. 스폰이 끝난 직후의
            // RefreshCullingGroup()이 개수 설정과 전체 가시성 재계산을 한 번에 처리한다.
            // (이 코루틴이 끝나야 던전이 플레이어에게 공개되므로 중간에 안 보여도 문제없다)
            deferCullingSync = true;
            // 초기 스폰 구간에서는 나무마다 Tilemap.SetTile을 부르지 않고 모아 뒀다가 End에서 SetTiles로 한 번에 심는다.
            // 스폰이 끝나야 던전이 공개되고 캐릭터가 켜지므로 그 사이 타일맵을 읽는 쪽이 없다. 성장/별똥별 등 이후 개별 스폰은 배치 밖이라 즉시 반영된다.
            environmentProvider.tilemapDataProvider.BeginTreeSpawnTileBatch();
            try
            {
                if (currentTreeGenerationStrategy != null)
                {
                    yield return currentTreeGenerationStrategy.SpawnInitialTrees(this, grassTileWorldPositions);
                }
            }
            finally
            {
                deferCullingSync = false;
                environmentProvider.tilemapDataProvider.EndTreeSpawnTileBatch();
            }

            RefreshCullingGroup();

            // 나무가 다 심어진 뒤 그 옆 빈 칸에 불씨를 드문드문 놓는다(불씨가 나오는 맵에서만).
            itemManager?.SpawnInitialEmbers(activeTrees);

            // 3. 5초 후 성장 루틴 시작
            growthCoroutine = StartCoroutine(StartGrowthAfterDelay());

            // 스폰 지점 옆 칸 개방도 여기서 예약한다. 초기 스폰이 끝난 뒤에 걸어야
            // availablePositions가 이미 채워진 상태라 추가분이 섞여도 안전하다.
            delayedGrassOpenCoroutine = StartCoroutine(OpenDelayedGrassAfterDelay());

            // 별의 주시: 맵 전환과 무관하게 매니저 생애주기 동안 한 번만 시작해 계속 순환시킨다
            // (루틴 내부에서 currentMapType/스킬 해금 여부를 매 주기 확인하므로 재시작할 필요가 없다).
            if (starGazeCoroutine == null)
            {
                starGazeCoroutine = StartCoroutine(StarGazeRoutine());
            }
        }

        spawnTreesCoroutine = null;
        _onSpawnComplete?.Invoke();
    }

    private IEnumerator StartGrowthAfterDelay()
    {
        yield return new WaitForSeconds(0.1f);
        if (currentTreeGenerationStrategy != null)
        {
            growthCoroutine = StartCoroutine(currentTreeGenerationStrategy.GrowthRoutine(this));
        }
    }

    private void StopDelayedGrassOpen()
    {
        if (delayedGrassOpenCoroutine == null)
            return;

        StopCoroutine(delayedGrassOpenCoroutine);
        delayedGrassOpenCoroutine = null;
    }

    /// <summary>
    /// 스폰 지점(플레이어/포탈) 바로 옆이라 진입 직후에는 비워둔 칸들을, 일정 시간이 지난 뒤
    /// 스폰 후보(availablePositions)에 합류시킨다. 여기부터는 성장 루틴이 그 자리에도
    /// 나무를 심을 수 있다.
    ///
    /// 안전구역(centerSafeZoneRadius) 안쪽은 이 목록에 애초에 들어오지 않으므로 영향받지 않는다.
    /// 개방 대상은 "안전구역 밖이면서 스폰 지점 월드 1.5 이내"인 몇 칸뿐이다
    /// (두 판정의 단위가 달라서 - 안전구역은 셀 인덱스, 스폰 배제는 월드 거리 - 생기는 좁은 고리).
    /// </summary>
    private IEnumerator OpenDelayedGrassAfterDelay()
    {
        yield return new WaitForSeconds(DelayedGrassOpenDelay);

        List<Vector3> _delayed = environmentProvider?.tilemapDataProvider?.GetDelayedGrassTileWorldPositions();
        if (_delayed != null)
        {
            for (int i = 0; i < _delayed.Count; i++)
            {
                AddAvailablePosition(_delayed[i]);
            }
        }

        delayedGrassOpenCoroutine = null;
    }

    public IEnvironmentProvider EnvironmentProvider => environmentProvider;
    public int AvailablePositionsCount => availablePositions.Count;

    public void ClearAvailablePositions()
    {
        availablePositions.Clear();
    }

    public void AddAvailablePosition(Vector3 _pos)
    {
        availablePositions.Add(_pos);
    }

    public void ShuffleAvailablePositions()
    {
        ShufflePositions(availablePositions);
    }

    public void SwapRandomAvailablePositionWithLast()
    {
        int lastIdx = availablePositions.Count - 1;
        int swapIdx = UnityEngine.Random.Range(0, lastIdx);
        Vector3 temp = availablePositions[lastIdx];
        availablePositions[lastIdx] = availablePositions[swapIdx];
        availablePositions[swapIdx] = temp;
    }

    public TreeObj SpawnTreeAt(Vector3 _spawnPos, bool _isGrowing)
    {
        Vector3Int cellPos = environmentProvider.tilemapDataProvider.WorldToCell(_spawnPos);

        if (!environmentProvider.pathfindGridProvider.IsOccupied(cellPos) &&
            !environmentProvider.tilemapDataProvider.HasRockDeco(cellPos))
        {
            TreeObj tree = treePool.Get();
            tree.transform.position = _spawnPos;

            bool isWaterNearby = environmentProvider.tilemapDataProvider.IsWaterTile(cellPos + new Vector3Int(-1, -1, 0)) ||
                                 environmentProvider.tilemapDataProvider.IsWaterTile(cellPos + new Vector3Int(-2, -2, 0));
            tree.SetOnWaterObjectState(isWaterNearby);

            tree.SetCellPos(cellPos);
            float mapTreeHeat = environmentProvider.tilemapDataProvider.TreeHeatStaminaDamage;
            tree.SetHeatDamageAmount(mapTreeHeat);
            // 깎인 모습(금·숯불)은 렌더링 전용이라 맵(나무 열기가 있는 맵)대로 켠다.
            tree.SetDamageLookEnabled(0f < mapTreeHeat);

            tree.PoolIndex = activeTrees.Count;
            activeTrees.Add(tree);
            // 원정이 끝난 뒤에 돋은 나무도 피해를 받지 않게 한다(FreezeTreesForRunEnd).
            if (true == bTreesFrozenForRunEnd) tree.FreezeDamageForExit();

            int flatIdx = cellPos.x + cellPos.y * gridWidth;
            if (flatIdx >= 0 && flatIdx < treeGridMap.Length)
            {
                treeGridMap[flatIdx] = tree;
            }

            if (enableCulling)
            {
                if (spheres.Length <= tree.PoolIndex)
                {
                    System.Array.Resize(ref spheres, Mathf.Max(spheres.Length * 2, tree.PoolIndex + 1));
                    cullingGroup.SetBoundingSpheres(spheres);
                }
                spheres[tree.PoolIndex] = new BoundingSphere(_spawnPos, 3f);
            }

            environmentProvider.tilemapDataProvider.SetTreeCollisionTile(_spawnPos);
            // 나무 밑동에 데코가 겹치지 않도록 이 칸의 데코 타일을 걷어낸다.
            // 걷어낸 타일은 제공자가 보관하고 있다가 나무가 사라질 때 되돌린다.
            environmentProvider.tilemapDataProvider.ClearDecoTileForTree(_spawnPos);
            environmentProvider.densityProvider.UpdateTreeCnt(true);

            if (enableCulling && cullingGroup != null)
            {
                if (false == deferCullingSync)
                {
                    cullingGroup.SetBoundingSphereCount(activeTrees.Count);
                    UpdateTreeVisibility(tree, cullingGroup.IsVisible(tree.PoolIndex) && (cullingGroup.GetDistance(tree.PoolIndex) == 0));
                }
                else
                {
                    // 일괄 스폰 중에는 네이티브 컬링 갱신만 건너뛰고, 상태는 반드시 "비활성"으로
                    // 맞춰둔다. 스폰이 끝난 뒤 RefreshCullingGroup()이 보이는 것만 다시 켠다.
                    //
                    // 이 else가 없으면 안 된다: 풀이 비어 처음 Instantiate된 나무는 프리팹이 활성이라
                    // 그대로 활성 상태로 나온다. 여기서 꺼주지 않으면 첫 던전에서만 스폰 중인 나무
                    // 수천 그루가 전부 켜진 채 렌더링되고, 두 번째 던전부터는(풀에서 꺼내와 이미
                    // 비활성) 그렇지 않아 회차마다 동작이 달라진다.
                    UpdateTreeVisibility(tree, false);
                }
            }
            else
            {
                // 풀에서 꺼낸(비활성) 나무는 SetActive(true)의 OnEnable이 이미 올바른 셀에 등록하므로 다시 등록하지 않는다
                // (예전엔 여기서 한 번 더 Register → 내부 Unregister+Register로 같은 자리에 다시 넣는 중복 작업이었다).
                // Instantiate로 처음 생성된 나무는 이미 active 상태라 SetActive(true)가 OnEnable을 재실행하지 않으므로
                // 그 경우에만 수동으로 올바른 위치에 재등록한다 (Register 내부에서 중복 등록은 안전하게 처리됨).
                bool bWasActive = tree.gameObject.activeSelf;
                tree.gameObject.SetActive(true);
                if (bWasActive)
                {
                    CollisionSystem.Instance?.Register(tree, true);
                }

                if (tree.UpdateIndex == -1)
                {
                    tree.UpdateIndex = activeTreesForUpdate.Count;
                    activeTreesForUpdate.Add(tree);
                }
            }

            if (_isGrowing)
            {
                // speedMul이 1 이상이 되어 시간이 0이 되면 무한루프에 빠질 수 있으므로, 최소 성장 시간(0.1초) 보장
                float scaledGrowTime = Mathf.Max(0.1f, treeGrowTime * (1f - growthSpeedMul));
                tree.SetIsSapling(true, scaledGrowTime);
            }

            tree.SetSortOrder();
            tree.EnableOutline();

            // 3스테이지(본편 별뿌리 숲) - 모든 나무를 배리어로 감싸고 스폰한다. 별자리 별 표식을 받는 나무는
            // Stage3TreeGenerationStrategySO.AssignConstellationStars가 곧바로 배리어를 걷는다.
            if (currentTreeGenerationStrategy is Stage3TreeGenerationStrategySO)
            {
                tree.SetBarrier(true);
            }

            return tree;
        }

        return null;
    }

    public bool SpawnOneTreeFromAvailable(bool _isGrowing)
    {
        int count = availablePositions.Count;
        if (count == 0) return false;

        // 랜덤한 시작 지점부터 순회하며 빈 공간을 찾음
        int startIdx = UnityEngine.Random.Range(0, count);
        for (int i = 0; i < count; i++)
        {
            int checkIdx = (startIdx + i) % count;
            Vector3 spawnPos = availablePositions[checkIdx];

            // 스폰 가부(타일 점유/바위 데코) 판정은 SpawnTreeAt이 단독으로 책임진다.
            // 예전엔 여기서 같은 조건을 한 번 더 검사하고, 통과하면 위치를 "먼저" 지운 뒤
            // SpawnTreeAt을 불렀다. 두 검사가 항상 같은 답을 내는 동안에는 무해했지만,
            // SpawnTreeAt에 조건이 하나라도 늘면 루프가 계속 돌게 되고 - 그때 위에서 스냅샷해 둔
            // count가 이미 줄어든 리스트를 넘어 IndexOutOfRangeException으로 터지는 구조였다.
            // 성공했을 때만 위치를 지우면 루프 도중 리스트 길이가 변하지 않고,
            // 실패해도 그 자리를 잃지 않는다.
            if (SpawnTreeAt(spawnPos, _isGrowing) == null) continue;

            int lastIdx = availablePositions.Count - 1;
            availablePositions[checkIdx] = availablePositions[lastIdx];
            availablePositions.RemoveAt(lastIdx);
            return true;
        }

        return false;
    }

    // _bStopPooledVfx: 재생 중인 단발 이펙트도 풀로 되돌린다(모든 호출이 기본값 true).
    private void ClearTrees(bool _bStopPooledVfx = true)
    {
        // 전량 반환 중에는 나무마다 cullingGroup 개수를 다시 세지 않고, 충돌 타일 쓰기도 모아둔다.
        // 둘 다 루프가 끝난 직후 한 번에 반영한다. 루프 안의 다른 처리(걷기 가능 복원, 밀도 카운트,
        // 풀 반환)는 순서와 시점이 예전과 완전히 동일하다.
        deferCullingSync = true;
        environmentProvider.tilemapDataProvider.BeginTreeCollisionTileBatch();

        try
        {
            for (int i = activeTrees.Count - 1; i >= 0; i--)
            {
                if (activeTrees[i] != null)
                {
                    Vector3 treePos = activeTrees[i].transform.position;
                    environmentProvider.tilemapDataProvider.ClearTreeCollisionTile(treePos);
                    // 나무를 치웠으니 이 칸에서 걷어냈던 데코를 되돌린다. 아래에서 위치를 맵 밖으로
                    // 옮기므로 반드시 그 전에 호출해야 한다. 배치 구간이라 Tilemap 쓰기는 End에서 한 번에 반영된다.
                    environmentProvider.tilemapDataProvider.RestoreDecoTileForTree(treePos);
                    environmentProvider.densityProvider.UpdateTreeCnt(false);

                    activeTrees[i].transform.position = new Vector2(-10000f, -10000f);

                    // 이미 반환된 나무를 다시 반환하면 풀이 오염되므로 IsPooled로 사전에 걸러낸다.
                    // 예전에는 collectionCheck가 던지는 예외를 catch해서 넘겼는데, 예외 처리는 비싼 데다
                    // 릴리즈 빌드에서 collectionCheck를 끄면 아예 동작하지 않는다.
                    TryReleaseTree(activeTrees[i]);
                }
            }
        }
        finally
        {
            // 루프가 중간에 빠져나가도 모아둔 타일 쓰기는 반드시 반영하고 배치를 닫는다.
            // 여기서 흘리면 나무가 사라진 자리에 충돌 타일이 남아 길이 막힌다.
            environmentProvider.tilemapDataProvider.EndTreeCollisionTileBatch();
            deferCullingSync = false;
        }

        activeTrees.Clear();
        activeTreesForUpdate.Clear();
        System.Array.Clear(treeGridMap, 0, treeGridMap.Length);

        if (enableCulling && cullingGroup != null) cullingGroup.SetBoundingSphereCount(0);

        // 아직 발현되지 않은 별자리 그라운드 마크가 남아있다면 여기서 정리한다. 이 시점 이후
        // Stage3TreeGenerationStrategySO의 groupId 카운터가 0부터 다시 시작되므로, 정리하지 않으면
        // 이전 런의 미발현 마크가 다음 런의 같은 groupId 그룹과 뒤섞인다.
        if (inDungeonVFXManager != null)
        {
            inDungeonVFXManager.ClearAllConstellationGroundMarks();
            inDungeonVFXManager.ClearAllConstellationDottedLines();

            // 위에서 나무를 풀로 돌리며 OnReleaseTree가 이미 하나씩 걷었지만, 혹시 남은 별 감쌈이 있으면 전부 회수한다.
            inDungeonVFXManager.ReleaseAllBrandStarWraps();

            // 재생 중이던 피격/사망 등 단발 VFX도 전부 풀로 되돌린다. 나무가 사라진 자리에 남을 이유가 없고,
            // 남겨두면 다음 런의 풀 상한을 잠식한다.
            if (_bStopPooledVfx) inDungeonVFXManager.StopAllPooledVFX();
        }
        manifestationBrandWraps.Clear();

        // 비행/발광 중이던 별자리 레이저도 강제로 풀에 반환한다. 반환 이벤트(OnConstellationLaserReturned)가
        // activeConstellationLasers에서 스스로를 빼므로 뒤에서부터 순회한다.
        // 한 인스턴스의 반환이 예외로 실패해도 나머지 레이저 회수와 아래 정리(버전 증가 등)는 반드시 진행되게 한다.
        for (int i = activeConstellationLasers.Count - 1; i >= 0; i--)
        {
            if (i >= activeConstellationLasers.Count) continue;

            try
            {
                activeConstellationLasers[i].ReturnToPool();
            }
            catch (Exception e)
            {
                Debug.LogError("[InDungeonObjectManager] 별자리 레이저 강제 반환 중 예외가 발생했습니다. 나머지 정리는 계속 진행합니다.");
                Debug.LogException(e);
            }
        }
        activeConstellationLasers.Clear();

        // 별자리 잔상(ConstellationManifestRoutine)이 다음 발사를 기다리는 중이었거나 폭발 판정
        // (ConstellationBlastRoutine)이 진행 중이었다면, 버전이 바뀐 것을 보고 더 쏘거나 때리지 않고 끝난다.
        // (그 finally가 뒤늦게 activeConstellationGroups.Remove를 호출해도 무해하다)
        constellationManifestVersion++;
        activeConstellationGroups.Clear();

        // 시작 지연 중이거나 "톡 톡 톡 톡" 연타 중이던 포자막 폭발도 같은 방식으로 더 때리지 않고 끝나게 한다.
        shieldExplosionVersion++;
        // 한 프레임 뒤에 터지려고 기다리던 포자 대폭발("포자 포션" 효과)도 마찬가지다.
        sporeBigExplosionVersion++;
        // 쏟아지던 유성우("별빛 나침반" 효과)도 멈춘다.
        meteorShowerVersion++;
        bMeteorShowerActive = false;
        // 새 게임+ 별빛 물결도 바로 끝낸다(숲의 숨결 전역값을 돌려준다).
        NGPlusStarWave.End();
        // 새 게임+ 균사망도 지운다(판정은 위 sporeBigExplosionVersion으로 멈춘다). 일반 모드에서는 드라이버가 없어 아무것도 하지 않는다.
        PresentationLayer.VFX.VFX_NGPlusMycelium.StopAll();
        // 퍼지던 지진("흑요 부적" 효과)도 더 때리지 않는다. 바닥 물결 연출은 EnvironmentSystem이 맵을 바꿀 때 멈춘다.
        quakeVersion++;
        // 지진에 쓰러져 공중에 떠 있던 나무 대역은 터뜨리지 않고 숨긴다.
        quakeTreeLaunch?.Clear();

        // 마크를 강제 회수한 위 호출은 ConstellationManifestReadyEvent를 발생시키지 않으므로, 별 사라짐을
        // 기다리던 발현 대기 목록도 짝을 맞춰 비운다(이전 런의 별 위치 리스트를 붙들고 있지 않도록).
        pendingConstellationStarPositions.Clear();
        pendingConstellationClusters.Clear();
    }

    private void StopGrowth()
    {
        if (growthCoroutine != null)
        {
            StopCoroutine(growthCoroutine);
            growthCoroutine = null;
        }
    }

    /// <summary>
    /// [본편] 숲에서 ESC → 메인 메뉴로 나갈 때(InDungeonSystem.GoToMainMenuRequested) 부른다. 카메라가 올라가는 동안에도
    /// 부메랑 · 드론 · 지진 물결 · 별자리 폭발 · 화상 틱 등이 그대로 돌아 나무가 쓰러지던 것을 막는다 - 지금 숲에 있는 나무가
    /// 피해를 받지 않게 하고(TreeObj.FreezeDamageForExit), 새 나무가 돋지 않게 성장을 멈추며, 별똥별 · 유성우 · 지진 발동도
    /// 귀환 절차와 같은 플래그로 멈춘다. 공격 연출 자체는 그대로 보인다. 플래그는 다음 원정의 ClearObjManager가 되돌리고,
    /// 나무 표시는 풀 반환 · 재사용 때 ResetTree가 푼다.
    /// </summary>
    public void FreezeTreesForMainMenuExit()
    {
        bStarGazeSuspendedByGameEnd = true;
        StopGrowth();

        for (int i = activeTrees.Count - 1; i >= 0; i--)
        {
            if (null != activeTrees[i]) activeTrees[i].FreezeDamageForExit();
        }
    }

    /// <summary>
    /// [본편] 원정이 끝난 순간(귀환 확정 HandleGameEnd · 쓰러짐 OnCharacterDeathStarted)부터 숲의 나무가 피해를 받지 않게 한다.
    /// 예전엔 끝난 뒤에도 충격파 · 포자 대폭발 · 화상 틱 · 회오리 등 남은 공격이 나무를 쓰러뜨려 결과 창 벌목 수 · 원목 · 유성우 충전이
    /// 늘었다(쓰러진 뒤의 부메랑은 Character.StaminaIsEmpty가 따로 없앤다). 메인 메뉴 이탈(FreezeTreesForMainMenuExit)과 같은
    /// 나무 표시를 쓰고, 공격 연출 자체는 그대로 보인다.
    /// </summary>
    private void FreezeTreesForRunEnd()
    {
        if (true == bTreesFrozenForRunEnd) return;

        bTreesFrozenForRunEnd = true;
        for (int i = activeTrees.Count - 1; i >= 0; i--)
        {
            if (null != activeTrees[i]) activeTrees[i].FreezeDamageForExit();
        }
    }

    // 캐릭터가 쓰러지는 그 순간(Character.StaminaIsEmpty). 원정 종료 신호(MarkRunEndedByDeath)는 0.5초 뒤에야 오므로
    // 그 사이에 남은 공격이 나무를 쓰러뜨리지 않게 여기서 막는다.
    private void OnCharacterDeathStarted()
    {
        FreezeTreesForRunEnd();
    }

    private void SetupCullingGroup()
    {
        if (!enableCulling) return;

        if (cullingGroup == null)
        {
            cullingGroup = new CullingGroup();
            cullingGroup.onStateChanged = onCullingStateChangedDelegate;
        }

        mainCam = Camera.main;

        cullingGroup.targetCamera = mainCam;
        cullingGroup.SetBoundingDistances(cullingDistances);
        cullingGroup.SetDistanceReferencePoint(mainCam.transform);
        cullingGroup.SetBoundingSpheres(spheres);
    }

    private void RefreshCullingGroup()
    {
        if (!enableCulling || cullingGroup == null) return;

        // 최적화: 전체 갱신은 던전 시작 시나 대규모 변경 시에만 사용 (O(N))
        int count = activeTrees.Count;
        for (int i = 0; i < count; i++)
        {
            spheres[i].position = activeTrees[i].transform.position;
            spheres[i].radius = 3f;
            activeTrees[i].PoolIndex = i;
        }

        cullingGroup.SetBoundingSphereCount(count);

        activeTreesForUpdate.Clear();
        for (int i = 0; i < count; i++)
        {
            bool shouldBeActive = cullingGroup.IsVisible(i) && (cullingGroup.GetDistance(i) == 0);
            UpdateTreeVisibility(activeTrees[i], shouldBeActive);
        }
    }

    private void OnCullingStateChanged(CullingGroupEvent _ev)
    {
        if (!enableCulling) return;
        if (_ev.index >= activeTrees.Count) return;

        bool shouldBeActive = _ev.isVisible && (_ev.currentDistance == 0);
        UpdateTreeVisibility(activeTrees[_ev.index], shouldBeActive);
    }

    private void UpdateTreeVisibility(TreeObj _tree, bool _shouldBeActive)
    {
        if (_tree.bDead == true && _shouldBeActive == true)
            return;

        if (_tree.gameObject.activeSelf != _shouldBeActive)
        {
            _tree.gameObject.SetActive(_shouldBeActive);
        }

        if (_shouldBeActive)
        {
            if (_tree.UpdateIndex == -1)
            {
                _tree.UpdateIndex = activeTreesForUpdate.Count;
                activeTreesForUpdate.Add(_tree);
            }
        }
        else
        {
            int idx = _tree.UpdateIndex;
            if (idx != -1)
            {
                int lastIdx = activeTreesForUpdate.Count - 1;
                if (idx != lastIdx)
                {
                    TreeObj lastTree = activeTreesForUpdate[lastIdx];
                    activeTreesForUpdate[idx] = lastTree;
                    lastTree.UpdateIndex = idx;
                }
                activeTreesForUpdate.RemoveAt(lastIdx);
                _tree.UpdateIndex = -1;
            }
        }
    }

    private void ShufflePositions(List<Vector3> _list)
    {
        for (int i = 0; i < _list.Count; i++)
        {
            int randomIndex = UnityEngine.Random.Range(i, _list.Count);
            Vector3 temp = _list[i];
            _list[i] = _list[randomIndex];
            _list[randomIndex] = temp;
        }
    }

    private void OnItemAcquired(Item _item)
    {
        // 캐릭터가 보석 원목(황금·다이아·무지개)을 주웠으면 캐릭터 몸에서 단계별 연출을 터뜨린다(그림만, 획득 처리와 무관).
        if (_item is LogItem logItem && logItem.logState > LogState.Normal && character != null)
        {
            inDungeonVFXManager?.PlayGemLogPickup(character.transform, (int)logItem.logState - (int)LogState.Normal);
        }

        ItemAcquiredEvent?.Invoke(_item);
    }

    private void BindPortalEvents()
    {
        if (offroadVehicle == null) return;
        offroadVehicle.PortalActivated -= OnPortalActivated;
        offroadVehicle.PortalActivated += OnPortalActivated;

        offroadVehicle.GameEndEvent -= GameEnd;
        offroadVehicle.GameEndEvent += GameEnd;

        offroadVehicle.OffroadInteractStateChangedEvent -= OffroadInteractStateChanged;
        offroadVehicle.OffroadInteractStateChangedEvent += OffroadInteractStateChanged;

        offroadVehicle.RepairBoxInteractStateChangedEvent -= RepairBoxInteractStateChanged;
        offroadVehicle.RepairBoxInteractStateChangedEvent += RepairBoxInteractStateChanged;
    }

    private void OnPortalActivated()
    {
        PortalActivatedEvent?.Invoke();
    }

    private void OnTreeDead(TreeObj _treeObj)
    {
        // 이미 풀로 반환된(= 활성 목록에서 빠진) 나무가 중복 사망 이벤트로 다시 들어오면
        // 여기서 걸러서 아이템 중복 지급, 밀도 카운트 오염, 풀 이중 반환 예외를 막는다.
        if (_treeObj.PoolIndex == -1) return;

        using var _profile = ChopProfilerMarkers.TreeDead.Auto();

        // 폭발 연구: 뭉글 포자 숲이 아닌 곳에서도 나무 벌목 시 일정 확률로 포자막 폭발 발생
        if (bShieldExplosionUnlocked && currentMapType != MapType.FluffySporeForest && shieldExplosionResearchChance > 0f)
        {
            if (UnityEngine.Random.value < shieldExplosionResearchChance)
            {
                TriggerShieldExplosion(_treeObj);
            }
        }

        // "포자 포션" 효과 - 플레이어 공격(도끼·충격파·부메랑·드론)으로 벌목하면 확률로 포자 대폭발.
        // 폭발류(포자 대폭발 자신·포자막 폭발 등)나 지속 피해로 쓰러진 나무는 터뜨리지 않는다 - 대폭발이 포자막을 깨고
        // 그 폭발이 다시 대폭발을 부르는 식의 연쇄를 막는다(PlayerAttackDamageScope 참고).
        if (0 < sporePotionTierThisRun && PlayerAttackDamageScope.IsActive)
        {
            if (UnityEngine.Random.value < GetSporeBigExplosionChance(sporePotionTierThisRun))
            {
                TriggerSporeBigExplosion(_treeObj.transform.position, sporePotionTierThisRun);
            }
        }

        // "별빛 나침반" 효과 - 플레이어 공격으로 벌목할 때마다 유성우 게이지가 차고, 가득 차면 유성우가 쏟아진다.
        // 유성에 쓰러진 나무로는 차지 않고(PlayerAttackDamageScope), 유성우가 쏟아지는 동안에도 차지 않는다.
        if (0 < starCompassTierThisRun && PlayerAttackDamageScope.IsActive && false == bMeteorShowerActive)
        {
            ChargeMeteorShower();
        }

        // 보석 나무는 최종 보석 단계(황금/다이아/무지개)의 전용 이펙트로 터진다(일반 나무는 0).
        // 지진에 쓰러진 나무는 공중으로 튀어 오른 꼭대기에서 터진다(띄우지 못하면 예전처럼 바로 터진다).
        if (false == (bQuakeStrikeInProgress && TryLaunchQuakeTree(_treeObj)))
        {
            inDungeonVFXManager.PlayTreeDeadVFX(_treeObj.treeVisualComponent, _treeObj.treeData.type, _treeObj.gemStage);
        }

        // 아래에서 나무 위치를 여러 번 쓴다. 나무는 스폰(SpawnTreeAt)과 정리(ClearTrees) 때만 움직이고 이 사이에는
        // 둘 다 일어나지 않으므로 한 번만 읽는다.
        Vector3 treePos = _treeObj.transform.position;
        // 보석 나무는 Tree_Dead 자리에만 전용 사운드를 대신 재생한다. 함께 울리는 Prize2는 그대로 유지.
        Sound.Play(_treeObj.bIsGemStage ? SoundID.TreeDeadMine : SoundID.TreeDead, treePos);
        Sound.Play(SoundID.Prize2, treePos);

        if (_treeObj.bStarMarked && _treeObj.treeVisualComponent != null)
        {
            // 점선에서 벌목된 나무 노드를 푸른 큰 별 색으로 기록한다. 점선 노드는 별자리 경로
            // (Stage3TreeGenerationStrategySO.groupStarPositions)와 같은 top 좌표라 이 좌표로 짝을 맞춘다.
            // 특성이 아직 없어 점선이 숨겨져 있어도 기록해 두어, 나중에 보이게 될 때 그대로 반영된다.
            inDungeonVFXManager.SetConstellationDottedLineNodeFelled(
                _treeObj.StarGroupId,
                _treeObj.treeVisualComponent.GetTopRootPosition());

            // 별은 3스테이지에서는 항상, 그 밖에서는 "별자리 발현" 특성이 있을 때만 등장한다.
            if (IsConstellationManifestActive)
            {
                inDungeonVFXManager.PlayConstellationGroundMarkVFX(
                    treePos,
                    _treeObj.treeVisualComponent.GetTopSortingOrder(),
                    _treeObj.StarGroupId);
                Sound.Play(SoundID.Starappear, treePos);
            }
        }

        environmentProvider.tilemapDataProvider.ClearTreeCollisionTile(treePos);
        environmentProvider.tilemapDataProvider.RestoreDecoTileForTree(treePos);
        environmentProvider.densityProvider.UpdateTreeCnt(false);

        float dropMultiplier = GetTreeGradeDropMultiplier(_treeObj.treeData.grade);

        // 보석 단계를 거쳐 쓰러진 나무는 원목 대신 원석을 떨어뜨린다.
        // (원석은 인벤토리가 아니라 재화로 들어가므로, 원목 드랍과 배타적으로 처리한다)
        //
        // SYSTEM_VAR.GEM_ORE_SYSTEM_ENABLED가 꺼져 있으면 이 분기를 타지 않는다.
        // 원석 계열이 들어오기 전에는 보석 나무도 그냥 원목을 떨궜으므로, 그때의 동작 그대로다.
        // 여기가 원석이 게임에 들어오는 유일한 입구라, 이 한 줄만 막으면 원석은 생성 자체가 없다.
        if (SYSTEM_VAR.GEM_ORE_SYSTEM_ENABLED && _treeObj.bIsGemStage)
        {
            itemManager.SpawnGemOre(_treeObj, dropMultiplier);
        }
        else
        {
            SpawnTreeStageLogs(_treeObj, _treeObj.gemStage, _treeObj.treeData.grade, dropMultiplier);
        }

        // 4스테이지 불씨 - 쓰러진 나무마다 튀어나온다(희귀나무는 등급이 바뀔 때도, OnTreeGemTransformed).
        itemManager.SpawnEmberDrop(treePos);

        // 죽은 위치 재사용 준비
        Vector3 deadPos = treePos;

        // 구제(보장) 드랍용 런 단위 벌목 수. 전리품별 임계값은 SetupForForestType에서 이 값 기준으로 뽑아 둔다.
        pityTreeKillCount++;

        // "분실물 보관함" - 나무를 죽여 LogItem이 드랍될 때 함께 스폰을 시도한다.
        // 이미 획득했거나(영구 저장 플래그) 이번 런에서 이미 스폰을 시도했으면(습득 완료 전 중복 방지)
        // 더 이상 시도하지 않는다. 영구 플래그는 획득 데이터 확정 시점(OnLootDataCommitted)에만 세팅된다.
        if (!bHasAcquiredLostAndFoundBox && !bLostAndFoundBoxSpawnedThisRun && lootManager != null && character != null)
        {
            bool bShouldSpawnLostAndFoundBox = false;

            if (currentForestType == ForestType.WideGreenForest_2)
            {
                // "1-2" - 확률적으로 드랍. 못 얻은 채로 나무를 벨 때마다 확률이 계속 누적 상승한다.
                float effectiveChance = lostAndFoundBoxDropChance
                    + lostAndFoundBoxWideGreenTreeKillCount * lostAndFoundBoxDropChanceIncreasePerKill;
                bShouldSpawnLostAndFoundBox = UnityEngine.Random.value < effectiveChance;
                lostAndFoundBoxWideGreenTreeKillCount++;
            }
            else if (currentForestType >= LostAndFoundBoxPityStart)
            {
                // "1-3" 이후 모든 숲 - "1-2"에서 못 얻었을 경우의 구제책. 임계값 그루째에 확률과 무관하게 보장 드랍.
                bShouldSpawnLostAndFoundBox = pityTreeKillCount >= lostAndFoundBoxPityThreshold;
            }

            if (bShouldSpawnLostAndFoundBox)
            {
                lootManager.SpawnLootItem(deadPos, LootType.LostAndFoundBox, character.centerTransform);
                bLostAndFoundBoxSpawnedThisRun = true;
            }
        }

        // "포자 포션" - "2-1,2-2,2-3"에서 확률적으로 드랍(못 얻은 채로 벨 때마다 누적 상승), "3-1" 이후 모든 숲에서 구제 보장.
        // 포자막 폭발 특성(SC_ShieldExplosionUnlock)을 배운 뒤에만 드랍된다. 배우기 전 벌목은 확률 누적에도 세지 않는다.
        if (bShieldExplosionUnlocked && !bHasAcquiredSporePotion && !bSporePotionSpawnedThisRun && lootManager != null && character != null)
        {
            bool bShouldSpawnSporePotion = false;

            if (currentForestType == ForestType.FluffySporeForest_1 || currentForestType == ForestType.FluffySporeForest_2
                || currentForestType == ForestType.FluffySporeForest_3)
            {
                float effectiveChance = sporePotionDropChance
                    + sporePotionFluffyTreeKillCount * sporePotionDropChanceIncreasePerKill;
                bShouldSpawnSporePotion = UnityEngine.Random.value < effectiveChance;
                sporePotionFluffyTreeKillCount++;
            }
            else if (currentForestType >= SporePotionPityStart && 0 < sporePotionPityThreshold)
            {
                // "3-1" 이후 모든 숲 - "2-1,2-2,2-3"에서 못 얻었을 경우의 구제책. 임계값 그루째에 확률과 무관하게 보장 드랍.
                // 임계값이 0이면 숲 진입 때 특성이 없어 구제 대상이 아니었던 것이다(방문 도중 배워도 첫 그루에 바로 떨어지지 않게).
                bShouldSpawnSporePotion = pityTreeKillCount >= sporePotionPityThreshold;
            }

            if (bShouldSpawnSporePotion)
            {
                lootManager.SpawnLootItem(deadPos, LootType.SporePotion, character.centerTransform);
                bSporePotionSpawnedThisRun = true;
            }
        }

        // "별빛 나침반" - "3-2"에서 확률 드랍(못 얻은 채로 벨 때마다 누적 상승), "3-3" 이후 모든 숲에서 구제 보장.
        // 어느 한 곳에서 획득하면 영구 플래그가 세팅되어 더 이상 드랍되지 않는다.
        if (!bHasAcquiredStarCompass && !bStarCompassSpawnedThisRun && lootManager != null && character != null)
        {
            bool bShouldSpawnStarCompass = false;

            if (currentForestType == ForestType.StarrootForest_2)
            {
                float effectiveChance = starCompassDropChance + starCompassTreeKillCount * starCompassDropChanceIncreasePerKill;
                bShouldSpawnStarCompass = UnityEngine.Random.value < effectiveChance;
                starCompassTreeKillCount++;
            }
            else if (currentForestType >= StarCompassPityStart)
            {
                // "3-3" 이후 모든 숲 - "3-2"에서 못 얻었을 경우의 구제책. 임계값 그루째에 확률과 무관하게 보장 드랍.
                bShouldSpawnStarCompass = pityTreeKillCount >= starCompassPityThreshold;
            }

            if (bShouldSpawnStarCompass)
            {
                lootManager.SpawnLootItem(deadPos, LootType.StarCompass, character.centerTransform);
                bStarCompassSpawnedThisRun = true;
            }
        }

        // "흑요 부적" - "4-1"에서 확률 드랍(못 얻은 채로 벨 때마다 누적 상승), "4-2" 이후 모든 숲에서 구제 보장.
        if (!bHasAcquiredObsidianCharm && !bObsidianCharmSpawnedThisRun && lootManager != null && character != null)
        {
            if (currentForestType == ForestType.MagmaForest_1)
            {
                float effectiveChance = obsidianCharmDropChance + obsidianCharmTreeKillCount * obsidianCharmDropChanceIncreasePerKill;
                if (UnityEngine.Random.value < effectiveChance)
                {
                    lootManager.SpawnLootItem(deadPos, LootType.ObsidianCharm, character.centerTransform);
                    bObsidianCharmSpawnedThisRun = true;
                }
                obsidianCharmTreeKillCount++;
            }
            else if (currentForestType >= ObsidianCharmPityStart)
            {
                if (pityTreeKillCount >= obsidianCharmPityThreshold)
                {
                    lootManager.SpawnLootItem(deadPos, LootType.ObsidianCharm, character.centerTransform);
                    bObsidianCharmSpawnedThisRun = true;
                }
            }
        }

        if (currentTreeGenerationStrategy != null)
        {
            currentTreeGenerationStrategy.OnTreeDead(this, _treeObj, deadPos);
        }

        // 풀 반환(TryReleaseTree -> OnReleaseTree -> ResetTree)이 bLastHitByPlayer를 true로 되돌리므로,
        // "누가 마지막 타격을 넣었는지"는 반드시 반환 전에 읽어둬야 한다. 예전엔 반환 뒤에 읽어서
        // 럼버잭 NPC가 벤 나무까지 전부 플레이어 킬로 집계됐고, 그 결과 NPC가 나무를 벨 때마다
        // 피로도 회복(UnitSystem.TreeIsDead -> SourceOfStaminaRecover)이 공짜로 발생했다.
        TreeType deadTreeType = _treeObj.treeData.type;
        bool bKilledByPlayer = _treeObj.bLastHitByPlayer;

        TryReleaseTree(_treeObj);
        TreeDeadEvent?.Invoke(deadTreeType, bKilledByPlayer);

        inDungeonResultManager.IncreaseTreeKillCnt();
        // 엔딩 기록 화면의 벌목한 나무 수(본편만, 원정 결과창 벌목 수와 같은 기준, 게임 동작과 무관).
        PlayStatsTracker.AddTreeKill();
    }

    // // 오브젝트 풀 콜백

    /// <summary>
    /// 일괄 스폰·정리 중에는 true. 이 동안에는 나무 하나마다 cullingGroup 개수를 다시 세지 않고,
    /// 작업이 끝난 뒤 RefreshCullingGroup()(또는 SetBoundingSphereCount(0))에서 한 번에 맞춘다.
    /// 나무 2500그루 기준 네이티브 호출 2500회가 1회로 줄어든다.
    /// </summary>
    private bool deferCullingSync = false;

    /// <summary>
    /// 이미 풀에 들어가 있는 나무를 다시 반환하지 않도록 막고 반환한다. 반환이 실제로
    /// 일어났으면 true. IsPooled는 OnGetTree/OnReleaseTree에서만 갱신된다.
    /// </summary>
    private bool TryReleaseTree(TreeObj _tree)
    {
        if (_tree == null || _tree.IsPooled) return false;

        treePool.Release(_tree);
        return true;
    }

    private TreeObj OnCreateTree()
    {
        TreeObj tree = Instantiate(treePrefab, transform);
        tree.Initialize(environmentProvider, this, this);
        return tree;
    }

    private TreeData CalculateRandomTreeData()
    {
        TreeType type = environmentProvider.densityProvider.GetTreeTypeToSpawn();
        TreeGrade grade = TreeGrade.Normal;

        // 1. 등급 결정 (히든 맵 또는 일반 던전 데이터 기반)
        //
        // [미사용 확정] 첫 갈래(히든맵)는 죽은 길입니다. hiddenMapGrade를 None 밖으로 바꾸는
        // InDungeonSystem.SetHiddenMapGrade()에 호출부가 없어, 실제로는 항상 아래 else 갈래
        // (treeGradeProbs = 특성이 올려주는 확률)만 탑니다.
        if (hiddenMapGrade != HiddenMapGrade.None && hiddenMapTreeGradeDatas != null)
        {
            for (int i = 0; i < hiddenMapTreeGradeDatas.Count; i++)
            {
                if (hiddenMapTreeGradeDatas[i].grade == hiddenMapGrade)
                {
                    List<HiddenMapTreeGradeData> probList = hiddenMapTreeGradeDatas[i].probability;
                    if (probList != null && probList.Count > 0)
                    {
                        float rand = UnityEngine.Random.Range(0f, 100f);
                        float cumulative = 0f;
                        for (int j = 0; j < probList.Count; j++)
                        {
                            cumulative += probList[j].probability;
                            if (rand <= cumulative)
                            {
                                grade = probList[j].treeGrade;
                                break;
                            }
                        }
                    }
                    break;
                }
            }
        }
        else if (treeGradeProbs != null && treeGradeProbs.Count > 0)
        {
            // treeGradeProbs에는 Normal보다 높은 등급의 당첨 확률만 퍼센트(0~100)로 담는다.
            // Normal은 남은 확률(100 - 상위 등급 합)을 자동으로 가져가므로 별도 항목이 필요 없다.
            // 이렇게 해야 스킬이 Fascinating에 +10을 더했을 때 정확히 10%가 된다.
            float upperTotal = 0f;
            for (int i = 0; i < treeGradeProbs.Count; i++)
            {
                if (treeGradeProbs[i].grade <= TreeGrade.Normal) continue;
                upperTotal += Mathf.Max(0f, treeGradeProbs[i].probability);
            }

            // 상위 등급 합이 100을 넘으면 Normal 몫은 사라지고 상위 등급끼리 비율대로 나눠 갖는다.
            // 분모를 100으로 고정하면 뒤쪽 등급이 영영 뽑히지 않으므로 합계까지 넓힌다.
            float denominator = Mathf.Max(100f, upperTotal);
            float rand = UnityEngine.Random.Range(0f, denominator);
            float cumulative = 0f;

            for (int i = 0; i < treeGradeProbs.Count; i++)
            {
                if (treeGradeProbs[i].grade <= TreeGrade.Normal) continue;

                // 확률 0인 등급이 뽑히지 않도록 '<'로 비교한다 ('<='면 rand가 정확히 0일 때 0% 등급이 당첨된다).
                cumulative += Mathf.Max(0f, treeGradeProbs[i].probability);
                if (rand < cumulative)
                {
                    grade = treeGradeProbs[i].grade;
                    break;
                }
            }
            // 어느 구간에도 걸리지 않으면 초기값 Normal을 그대로 쓴다.
        }

        // 2. 스탯 계산 (배율 적용)
        // 새 게임+에서만 NG+ 전용 나무 스탯을 고른다. 일반 모드는 항상 기본 값 그대로다.
        TreeStatDataBase statDataBase = (NewGamePlusMode.IsActive && null != ngPlusTreeStatDataBase) ? ngPlusTreeStatDataBase : treeStatDataBase;
        TreeStatData statData = statDataBase.Get(type);
        float multiplier = 1f;

        if (treeGradeStatMultiplierDatas != null)
        {
            for (int i = 0; i < treeGradeStatMultiplierDatas.Count; i++)
            {
                if (treeGradeStatMultiplierDatas[i].treeGrade == grade)
                {
                    multiplier = treeGradeStatMultiplierDatas[i].hpMultiplier;
                    break;
                }
            }
        }

        statData.hp *= multiplier;

        return new TreeData(type, grade, treeVisualDataBase.Get(type), statData);
    }

    /// <summary>
    /// 3스테이지 별 표식 나무는 희귀나무(보석 회생)가 되지 않는다. 별자리 별로 고른 순간 Normal 등급으로 되돌리고,
    /// 최대 체력도 등급 체력 배율을 Normal 것으로 바꿔 다시 맞춘다(배율이 같으면 체력은 그대로).
    /// </summary>
    public void ForceNormalGrade(TreeObj _tree)
    {
        if (null == _tree || _tree.treeData.grade <= TreeGrade.Normal) return;

        float gradeMul = GetGradeHpMultiplier(_tree.treeData.grade);
        float normalMul = GetGradeHpMultiplier(TreeGrade.Normal);
        float hp = _tree.treeData.treeStatData.hp;
        if (gradeMul > 0f) hp = hp / gradeMul * normalMul;

        _tree.DemoteToNormalGrade(hp);
    }

    private float GetGradeHpMultiplier(TreeGrade _grade)
    {
        if (treeGradeStatMultiplierDatas != null)
        {
            for (int i = 0; i < treeGradeStatMultiplierDatas.Count; i++)
            {
                if (treeGradeStatMultiplierDatas[i].treeGrade == _grade) return treeGradeStatMultiplierDatas[i].hpMultiplier;
            }
        }

        return 1f;
    }

    private void EnsureTreeEventHandlers()
    {
        if (onTreeDeadHandler != null) return;

        onTreeDeadHandler = OnTreeDead;
        onTreeHitHandler = OnTreeHit;
        onTreeShieldBrokenHandler = OnTreeShieldBroken;
        onTreeShieldRecoveringHandler = OnTreeShieldRecovering;
        onTreeHeatEmitHandler = OnTreeHeatEmit;
        onTreeHeatCountdownStartedHandler = OnTreeHeatCountdownStarted;
        onTreeGemTransformedHandler = OnTreeGemTransformed;
        onTreeAboutToDieHandler = OnTreeAboutToDie;
        onTreeBarrierBlockedHandler = OnTreeBarrierBlocked;
        onTreeBarrierBrokenHandler = OnTreeBarrierBroken;
    }

    private void OnGetTree(TreeObj _tree)
    {
        EnsureTreeEventHandlers();

        _tree.IsPooled = false;
        _tree.ApplyData(CalculateRandomTreeData());
        // 이 나무가 쓰러질 때 쓸 사망 이펙트의 공유 이미터를 미리 만든다(이 던전에 나오는 계열·보석 단계만, 이미 있으면 바로 돌아간다)
        if (inDungeonVFXManager != null) inDungeonVFXManager.PrewarmTreeDeadVFX(_tree.treeData.type, _tree.treeData.grade);

        if (_tree.TopShadowRadius > maxTreeTopShadowRadius) maxTreeTopShadowRadius = _tree.TopShadowRadius;
        float treeOffsetMagnitude = _tree.Offset.magnitude;
        if (treeOffsetMagnitude > maxTreeCollisionOffsetMagnitude) maxTreeCollisionOffsetMagnitude = treeOffsetMagnitude;
        _tree.TreeDeadEvent -= onTreeDeadHandler;
        _tree.TreeDeadEvent += onTreeDeadHandler;
        _tree.TreeGetHitEvent -= onTreeHitHandler;
        _tree.TreeGetHitEvent += onTreeHitHandler;
        _tree.TreeShieldBrokenEvent -= onTreeShieldBrokenHandler;
        _tree.TreeShieldBrokenEvent += onTreeShieldBrokenHandler;
        _tree.TreeShieldRecoveringEvent -= onTreeShieldRecoveringHandler;
        _tree.TreeShieldRecoveringEvent += onTreeShieldRecoveringHandler;
        _tree.TreeHeatEmitEvent -= onTreeHeatEmitHandler;
        _tree.TreeHeatEmitEvent += onTreeHeatEmitHandler;
        _tree.TreeHeatCountdownStartedEvent -= onTreeHeatCountdownStartedHandler;
        _tree.TreeHeatCountdownStartedEvent += onTreeHeatCountdownStartedHandler;
        _tree.TreeGemTransformedEvent -= onTreeGemTransformedHandler;
        _tree.TreeGemTransformedEvent += onTreeGemTransformedHandler;
        _tree.TreeAboutToDieEvent -= onTreeAboutToDieHandler;
        _tree.TreeAboutToDieEvent += onTreeAboutToDieHandler;
        _tree.TreeBarrierBlockedEvent -= onTreeBarrierBlockedHandler;
        _tree.TreeBarrierBlockedEvent += onTreeBarrierBlockedHandler;
        _tree.TreeBarrierBrokenEvent -= onTreeBarrierBrokenHandler;
        _tree.TreeBarrierBrokenEvent += onTreeBarrierBrokenHandler;
    }

    /// <summary>
    /// 나무가 HP 0에 도달해 "죽을지 / 보석 단계로 회생할지"가 갈리기 직전에 호출된다.
    /// 데모 황금 나무 보장이 여기서 등급을 올려, 그 나무가 곧바로 황금으로 회생하게 만든다.
    /// </summary>
    private void OnTreeAboutToDie(TreeObj _treeObj)
    {
        if (_treeObj == null) return;
        if (!bGoldTreePityArmed || bGoldTreePityDone) return;

        // 이미 풀로 돌아간 나무는 세지도, 승급시키지도 않는다.
        //
        // 풀에 들어간 나무도 TreeIsDead가 다시 돌 수 있다. healthComponent.EnemyIsDeadEvent 구독은
        // 풀 반환 때 끊기지 않고(OnDestroy에서만 끊는다), 다음 스폰의 Setup() 전까지 체력이 0으로
        // 남아 있어서, 들고 있던 참조로 한 번 더 때리면 그대로 사망 분기를 탄다.
        // ResetTree가 bDead/currentGemStage/bLastHitByPlayer는 되돌리지만 treeData.grade는 그대로
        // 두기 때문에, 그런 유령 나무도 이 아래 판정을 멀쩡히 통과한다.
        //
        // 데모에 실리는 콘텐츠(1-1~1-3, 도끼/셰이크웨이브)만 놓고 보면 그렇게 때릴 수 있는 호출부를
        // 찾지 못했다. 연쇄 포자막 폭발은 뭉글 포자 숲 전용이라 데모에 없고, 셰이크웨이브는 hitTargets로 같은
        // 나무를 두 번 때리지 않는다. 그래도 가드를 두는 이유는 실패가 조용하고 영구적이기 때문이다.
        // 한 번 유령 나무에 소모되면 bGoldTreePityDone이 서고, 그 세이브에서는 황금 나무가 영영 안 뜬다.
        // (OnReleaseTree에서 이 이벤트를 끊어두므로 평소엔 여기까지 오지 않는다 - 이중 안전장치다)
        if (_treeObj.IsPooled) return;

        // 이미 보석 단계인 나무는 이번이 "두 번째 이후 쓰러짐"이라 한 그루를 두 번 세게 된다.
        // 보통은 여기까지 오지 않는다 - 그 나무의 첫 번째 쓰러짐(= 황금으로 변한 순간)에서
        // 아래 "등급이 Normal보다 높다" 갈래를 타고 이미 보장이 소모되었기 때문이다.
        if (_treeObj.bIsGemStage) return;

        // 순수 확률로 황금(이상) 등급을 뽑은 나무라면, 이 타격으로 황금 나무가 눈앞에 뜬다.
        // 보장은 할 일이 없어졌으니 그대로 소모하고 끝낸다.
        if (_treeObj.treeData.grade > TreeGrade.Normal)
        {
            FinishGoldTreePity();
            return;
        }

        // 벌목 수는 플레이어가 직접 벤 나무만 센다. 보장으로 띄우는 황금 나무는 플레이어 도끼
        // 밑에서 떠야 의미가 있으므로, 럼버잭 NPC가 벤 나무로는 카운트가 오르지 않는다.
        if (!_treeObj.bLastHitByPlayer) return;

        goldTreePityTreeKillCount++;
        if (goldTreePityTreeKillCount < goldTreePityThreshold) return;

        // 3스테이지 별 표식 나무는 희귀나무가 되지 않는다. 보장은 소모하지 않고 다음에 쓰러지는 나무로 넘긴다.
        if (_treeObj.StarGroupId >= 0) return;

        // 임계값에 닿았다. 등급만 올려 주면 TreeObj가 이 나무를 황금 단계로 회생시킨다.
        _treeObj.PromoteGrade(TreeGrade.Fascinating);
        FinishGoldTreePity();
    }

    /// <summary>
    /// 데모 황금 나무 보장을 무장한다. "황금 나무 확률" 특성을 찍는 순간(세이브 로드로 효과가
    /// 재적용되는 순간 포함) 한 번만 임계값을 뽑는다.
    /// </summary>
    private void TryArmGoldTreePity(TreeGrade _grade, float _amount)
    {
        if (!BuildInfo.IsDemo) return;
        if (_grade != TreeGrade.Fascinating) return;
        // Undo(-amount)로 들어온 호출은 무장 대상이 아니다.
        if (_amount <= 0f) return;
        if (bGoldTreePityArmed || bGoldTreePityDone) return;

        int min = Mathf.Max(1, goldTreePityMinKills);
        int max = Mathf.Max(min, goldTreePityMaxKills);

        bGoldTreePityArmed = true;
        goldTreePityThreshold = UnityEngine.Random.Range(min, max + 1);
        goldTreePityTreeKillCount = 0;
    }

    private void FinishGoldTreePity()
    {
        bGoldTreePityArmed = false;
        bGoldTreePityDone = true;
        goldTreePityTreeKillCount = 0;

        // goldTreePityThreshold는 일부러 0으로 되돌리지 않는다. 0은 RestoreGoldTreePity에서
        // "진행도 키가 없는 예전 세이브"를 뜻하는 신호라, 여기서 비우면 다음 로드에서 복원이
        // 통째로 건너뛰어진다(bGoldTreePityDone이 따로 막아주긴 하지만 신호를 흐리지 않는다).
    }

    // 보석 나무가 쓰러질 때 튄 원목을 잠깐 모아 두는 목록(잔광 꼬리용, 매번 비워 다시 쓴다).
    private readonly List<LogItem> gemLaunchedLogs = new List<LogItem>(32);

    // 보석 단계별 원목 튀는 높이 배율(1 황금, 2 다이아, 3 무지개).
    private static float GetGemLogHeightScale(int _gemStage)
    {
        if (3 <= _gemStage) return 1.6f;
        if (2 == _gemStage) return 1.45f;
        if (1 == _gemStage) return 1.3f;
        return 1f;
    }

    // 나무 등급별 원목 드랍 배율(treeGradeStatMultiplierDatas에 없는 등급은 1배).
    private float GetTreeGradeDropMultiplier(TreeGrade _grade)
    {
        if (treeGradeStatMultiplierDatas != null)
        {
            for (int i = 0; i < treeGradeStatMultiplierDatas.Count; i++)
            {
                if (treeGradeStatMultiplierDatas[i].treeGrade == _grade)
                {
                    return treeGradeStatMultiplierDatas[i].dropMultiplier;
                }
            }
        }

        return 1f;
    }

    // 보석 단계 _gemStage(0 일반, 1 황금, 2 다이아, 3 무지개)의 나무가 쓰러질 때의 원목을 _grade 등급으로 떨어뜨린다.
    // 쓰러질 때(OnTreeDead)와 다음 단계로 변할 때(OnTreeGemTransformed, 직전 단계 원목) 모두 이 길로 같은 원목을 뿌린다.
    private void SpawnTreeStageLogs(TreeObj _treeObj, int _gemStage, TreeGrade _grade, float _dropMultiplier)
    {
        if (0 < _gemStage)
        {
            // 보석 나무 원목은 단계가 높을수록 더 높이 튄다(비행 시간·착지 자리는 그대로). 다이아 이상은 튄 원목마다 잔광 꼬리가 붙는다.
            gemLaunchedLogs.Clear();
            itemManager.SpawnLogItem(_treeObj, _dropMultiplier, GetGemLogHeightScale(_gemStage), 2 <= _gemStage ? gemLaunchedLogs : null, _grade);
            if (0 < gemLaunchedLogs.Count)
            {
                inDungeonVFXManager?.PlayGemLogTrails(gemLaunchedLogs, _gemStage);
                gemLaunchedLogs.Clear();
            }
        }
        else
        {
            itemManager.SpawnLogItem(_treeObj, _dropMultiplier, 1f, null, _grade);
        }
    }

    // 나무가 보석 단계(황금/다이아/무지개)로 변할 때마다 전용 이펙트를 재생한다.
    // 변환 순간의 타격감은 예전엔 일반 사망 VFX를 함께 터뜨려 냈는데, 지금은 그 자리에 껍질이 갈라지며 보석 빛이 새어 나오는
    // 단계별 연출(PlayGemTransformBurst)을 쓴다(실제로 죽는 것이 아니므로 킬 처리는 일어나지 않는다).
    private void OnTreeGemTransformed(TreeObj _treeObj)
    {
        if (_treeObj == null) return;

        if (inDungeonVFXManager != null)
        {
            // 스폰 뒤에 등급이 오른 나무(PromoteGrade)도 마지막 사망 전에 보석 이펙트 공유 이미터가 준비되게 한다
            inDungeonVFXManager.PrewarmTreeDeadVFX(_treeObj.treeData.type, _treeObj.treeData.grade);
            inDungeonVFXManager.PlayGemTransformBurst(_treeObj.treeVisualComponent, _treeObj.gemStage);
            inDungeonVFXManager.PlayTreeTransformVFX(_treeObj.treeVisualComponent, _treeObj.gemStage);
        }

        // 변하기 직전 단계의 벌목 원목을 그 단계 나무가 쓰러질 때와 똑같이 떨어뜨린다
        // (일반→황금이면 일반 원목, 황금→다이아면 황금 원목, 다이아→프리즘이면 다이아 원목. 마지막 단계 원목은 OnTreeDead).
        // 이 이벤트 시점에는 gemStage가 이미 한 단계 올라가 있다. 단계 s의 원목 등급은 Normal + s다(TreeObj.GetMaxGemStage와 같은 대응).
        int prevGemStage = _treeObj.gemStage - 1;
        if (itemManager != null && 0 <= prevGemStage)
        {
            TreeGrade prevGrade = (TreeGrade)((int)TreeGrade.Normal + prevGemStage);
            SpawnTreeStageLogs(_treeObj, prevGemStage, prevGrade, GetTreeGradeDropMultiplier(prevGrade));
        }

        // 4스테이지 불씨 - 희귀나무는 등급이 바뀔 때마다 불씨를 떨어뜨린다(마지막 파괴는 OnTreeDead).
        itemManager?.SpawnEmberDrop(_treeObj.transform.position);

        // 엔딩 기록 화면의 발견한 보석 나무 수(본편만, 게임 동작과 무관).
        PlayStatsTracker.AddGemTreeStage(_treeObj.gemStage);

        // VFX 유무와 무관하게 외부(UI 등)에 어떤 나무가 변했는지 알린다.
        TreeGemTransformedEvent?.Invoke(_treeObj);
    }

    private void OnReleaseTree(TreeObj _tree)
    {
        using var _profile = ChopProfilerMarkers.TreeRelease.Auto();

        // 최적화: 업데이트 리스트에서 제거
        UpdateTreeVisibility(_tree, false);

        // 풀로 돌아가면 아래 ResetTree()가 낙인을 풀므로, 이 나무를 감싸던 별도 여기서 걷는다. 나무는 이미 사라지는
        // 중이라 퇴장 연출은 보이지 않으므로 즉시 회수한다 - 퇴장 연출을 기다리는 사이 이 나무가 풀에서 다른 자리로
        // 재사용되면 별이 그 나무를 따라가 버린다.
        if (manifestationBrandWraps.TryGetValue(_tree, out PresentationLayer.VFX.VFX_BrandStarWrap brandWrap))
        {
            manifestationBrandWraps.Remove(_tree);
            inDungeonVFXManager?.ReleaseBrandStarWrap(brandWrap);
        }

        // 별뿌리숲 기믹 안내 중이면 이 나무 위 화살표를 내린다(쓰러짐·원정 정리 모두 여기를 지난다).
        if (0 < starMarkGuideIndicators.Count) HideStarMarkGuideIndicator(_tree, true);

        // 나무는 스폰 뒤 이동하지 않으므로 스폰 때 기록한 셀(SetCellPos)을 그대로 쓴다 - Tilemap.WorldToCell 네이티브 호출 생략.
        // (ClearTrees는 반환 전에 위치를 맵 밖으로 옮겨 예전엔 음수 셀로 건너뛰었지만, 어차피 직후 treeGridMap 전체를 비우므로 결과는 같다)
        Vector3Int cellPos = _tree.CellPos;
        int flatIdx = cellPos.x + cellPos.y * gridWidth;
        if (flatIdx >= 0 && flatIdx < treeGridMap.Length)
        {
            treeGridMap[flatIdx] = null;
        }

        // 최적화: Swap-with-last O(1) 증분 업데이트로 마스터 리스트에서 제거
        int index = _tree.PoolIndex;
        if (index >= 0 && index < activeTrees.Count)
        {
            int lastIdx = activeTrees.Count - 1;
            if (index != lastIdx)
            {
                TreeObj lastTree = activeTrees[lastIdx];
                activeTrees[index] = lastTree;
                lastTree.PoolIndex = index;
                if (enableCulling && spheres != null) spheres[index] = spheres[lastIdx];
            }
            activeTrees.RemoveAt(lastIdx);

            if (enableCulling && cullingGroup != null && false == deferCullingSync)
            {
                cullingGroup.SetBoundingSphereCount(activeTrees.Count);
            }
        }

        _tree.IsPooled = true;
        _tree.PoolIndex = -1;
        _tree.UpdateIndex = -1;

        // 여기서 bDead = true를 세워봐야 바로 아래 ResetTree()가 첫 줄에서 false로 되돌리므로
        // 아무 의미가 없었다(풀에 들어간 나무의 bDead는 결국 false). "풀에 있는 나무 = 죽은 상태"라는
        // 전제로 코드를 덧붙이면 바로 깨지는 함정이라, 오해를 남기지 않도록 지운다.
        // 풀 안에 있는지는 IsPooled로 판단한다.
        _tree.ResetTree();
        EnsureTreeEventHandlers();
        _tree.TreeDeadEvent -= onTreeDeadHandler;
        _tree.TreeGetHitEvent -= onTreeHitHandler;
        _tree.TreeShieldBrokenEvent -= onTreeShieldBrokenHandler;
        _tree.TreeShieldRecoveringEvent -= onTreeShieldRecoveringHandler;
        _tree.TreeHeatEmitEvent -= onTreeHeatEmitHandler;
        _tree.TreeHeatCountdownStartedEvent -= onTreeHeatCountdownStartedHandler;
        _tree.TreeGemTransformedEvent -= onTreeGemTransformedHandler;
        _tree.TreeAboutToDieEvent -= onTreeAboutToDieHandler;
        _tree.TreeBarrierBlockedEvent -= onTreeBarrierBlockedHandler;
        _tree.TreeBarrierBrokenEvent -= onTreeBarrierBrokenHandler;
        //_tree.transform.position = new Vector2(-10000f, -10000f);
        _tree.gameObject.SetActive(false);
    }

    private void DestroyOwnedStrategyInstance()
    {
        if (ownedStrategyInstance == null)
            return;

        Destroy(ownedStrategyInstance);
        ownedStrategyInstance = null;
    }

    private void OnDestroyTree(TreeObj _tree)
    {
        if (_tree != null) Destroy(_tree.gameObject);
    }

    // // 유니티 이벤트 함수

    private void Update()
    {
        // 최적화 및 버그 수정: ManualUpdate 중 나무가 죽거나 상태가 변하여 리스트가 변형될 수 있으므로 역순 순회
        // 추가 최적화: 더 이상 업데이트가 필요 없는 경우(ManualUpdate가 false 반환 시) 즉시 O(1)로 제외
        for (int i = activeTreesForUpdate.Count - 1; i >= 0; i--)
        {
            TreeObj tree = activeTreesForUpdate[i];
            if (!tree.ManualUpdate())
            {
                int lastIdx = activeTreesForUpdate.Count - 1;
                if (i != lastIdx)
                {
                    TreeObj lastTree = activeTreesForUpdate[lastIdx];
                    activeTreesForUpdate[i] = lastTree;
                    lastTree.UpdateIndex = i;
                }
                activeTreesForUpdate.RemoveAt(lastIdx);
                tree.UpdateIndex = -1;
            }
        }

        quakeTreeLaunch?.Tick(Time.deltaTime);

        TickQuakeCooldown();

        // 별뿌리숲 기믹 안내 중에만 화면 근처 별 표식 나무에 화살표를 나눠 띄운다(안내 중이 아니면 바로 돌아간다).
        TickStarMarkGuide();
    }

    private void OnDestroy()
    {
        StopGrowth();
        StopDelayedGrassOpen();
        ClearTrees();
        DestroyOwnedStrategyInstance();

        if (null != character) character.DeathStartedEvent -= OnCharacterDeathStarted;

        if (offroadVehicle != null)
        {
            offroadVehicle.PortalActivated -= OnPortalActivated;
            offroadVehicle.GameEndEvent -= GameEnd;
            offroadVehicle.OffroadInteractStateChangedEvent -= OffroadInteractStateChanged;
            offroadVehicle.RepairBoxInteractStateChangedEvent -= RepairBoxInteractStateChanged;
        }

        if (cullingGroup != null)
        {
            cullingGroup.onStateChanged = null;
            cullingGroup.Dispose();
            cullingGroup = null;
        }
    }

    // 배리어가 막은 타격 - 공격한 쪽(캐릭터) 방향의 껍질 위 자리에서 번쩍임 고리와 스파크를 낸다.
    // 막힌 타격은 피격 이벤트(OnTreeHit)를 내지 않으므로 나무 피격 이펙트, 전략 훅, 외부 TreeGetHitEvent도 없다.
    private void OnTreeBarrierBlocked(TreeObj _treeObj)
    {
        if (_treeObj == null) return;

        Vector3 root = _treeObj.transform.position;
        // 캐릭터가 없으면(연출 중 등) 껍질 중심 바로 위쪽에서 맞은 것으로 본다.
        Vector3 source = character != null
            ? character.transform.position + new Vector3(0f, BarrierHitSourceHeight, 0f)
            : root + new Vector3(0f, 10f, 0f);

        Vector3 impact = PresentationLayer.VFX.VFX_TreeBarrier.GetImpactPoint(root, source, out Vector2 normal);
        _treeObj.PlayBarrierHit(impact);

        if (inDungeonVFXManager != null && _treeObj.treeVisualComponent != null)
        {
            inDungeonVFXManager.PlayTreeBarrierSparkVFX(impact, normal, _treeObj.treeVisualComponent.GetFrontEffectSortingOrder() + 1);
        }
    }

    private void OnTreeBarrierBroken(TreeObj _treeObj, Vector3 _impact)
    {
        if (_treeObj == null || inDungeonVFXManager == null || _treeObj.treeVisualComponent == null) return;

        inDungeonVFXManager.PlayTreeBarrierShatterVFX(_treeObj.transform.position, _impact, _treeObj.treeVisualComponent.GetFrontEffectSortingOrder() + 1);
    }

    // 배리어 피격 방향을 정할 때 캐릭터 발밑 대신 쓰는 높이(월드). 도끼를 휘두르는 가슴 높이쯤이다.
    private const float BarrierHitSourceHeight = 0.45f;

    private void OnTreeHit(TreeObj _treeObj)
    {
        // 한 프레임에 몰린 화상 틱은 TreeObj가 bSkipHitVfx로 피격 이펙트 생략을 요청한다(아래 이벤트 전달은 그대로).
        if (false == _treeObj.bSkipHitVfx)
        {
            // 보석 단계 나무는 전용 임팩트 이펙트만 단독 재생하고, 일반 나무는 기본 피격 이펙트를 재생한다.
            if (true == _treeObj.bIsGemStage)
            {
                inDungeonVFXManager.PlayTreeGemHitVFX(_treeObj.treeVisualComponent, _treeObj.gemStage);
            }
            else
            {
                inDungeonVFXManager.PlayTreeHitVFX(_treeObj.treeVisualComponent);
                // 포자막이 남은 나무면 막 결정 번쩍임·조각(켜진 스테이지에서만, 꺼진 곳은 아무 일도 하지 않는다)
                StageSporeShieldFx.NotifyHit(_treeObj.treeVisualComponent, _treeObj.health);
            }

            // 치명타면 피격 이펙트 위에 치명타 전용 임팩트를 더한다(보석 나무 포함).
            if (true == _treeObj.bCriticalHitInProgress)
            {
                inDungeonVFXManager.PlayCriticalImpactVFX(_treeObj.treeVisualComponent);
            }

            // "약점 타격" 특성: 보너스가 들어간 도끼 타격이면 관통, 아니면 이 피격으로 절반 이하로 내려온 순간에 노출 표식(특성이 있을 때만).
            int axeAccent = _treeObj.AxeAccentInProgress;
            if (0 != (axeAccent & TreeObj.AxeAccentWeakPoint))
            {
                int exitDirX = 0 != (axeAccent & TreeObj.AxeAccentFromRight) ? -1 : 1;
                inDungeonVFXManager.PlayWeakPointHitVFX(_treeObj.treeVisualComponent, PresentationLayer.VFX.VFX_WeakPointHit.ModeStrike, exitDirX);
            }
            else if (_treeObj.bCrossedHalfHpInProgress && null != character && null != character.statComponent
                && character.statComponent.weakPointDamageMul > 0f)
            {
                inDungeonVFXManager.PlayWeakPointHitVFX(_treeObj.treeVisualComponent, PresentationLayer.VFX.VFX_WeakPointHit.ModeExpose, 1);
            }

            // "첫 인사" 특성: 처음 맞은 나무에 보너스가 들어간 도끼 타격. 쓰러지지 않았으면 나무 꼭대기가 화답한다.
            if (0 != (axeAccent & TreeObj.AxeAccentHello))
            {
                int awayDirX = 0 != (axeAccent & TreeObj.AxeAccentFromRight) ? -1 : 1;
                inDungeonVFXManager.PlayHelloHitVFX(_treeObj.treeVisualComponent, awayDirX, false == _treeObj.bDead);
            }
        }

        if (null != currentTreeGenerationStrategy)
        {
            currentTreeGenerationStrategy.OnTreeGetHit(this, _treeObj);
        }
        TreeGetHitEvent?.Invoke(_treeObj);
    }

    // 상하좌우+대각선 8방향 오프셋(열기 넉백 방향). 매번 새로 할당하지 않도록 static readonly로 한 번만 생성한다.
    private static readonly Vector3Int[] TreeHeatOffsets = new Vector3Int[]
    {
        new Vector3Int(-1, -1, 0), new Vector3Int(0, -1, 0), new Vector3Int(1, -1, 0),
        new Vector3Int(-1, 0, 0), new Vector3Int(1, 0, 0),
        new Vector3Int(-1, 1, 0), new Vector3Int(0, 1, 0), new Vector3Int(1, 1, 0),
    };

    // 나무가 열기 카운트다운을 시작한 순간 호출된다. 방출 범위(나무 밑동 중심 타원, OnTreeHeatEmit 판정과 같은 범위)를 바닥에 미리 보여준다.
    private void OnTreeHeatCountdownStarted(TreeObj _tree, float _delay)
    {
        if (inDungeonVFXManager == null || _tree == null) return;

        inDungeonVFXManager.PlayTreeHeatIndicator(_tree, _delay);
    }

    // 열기 범위 타원의 가로 반지름(인디케이터를 못 찾았을 때만 쓰는 기본값, InDungeonVFXManager.treeHeatIndicatorRadius와 같은 값).
    private const float DefaultTreeHeatRadiusX = 1.5f;

    // 나무의 열기 타이머가 만료된 순간 호출된다. 바닥에 그린 예고 타원(TreeHeatIndicator)과 같은 범위,
    // 즉 나무 밑동을 중심으로 한 등각 타원(가로 반지름 R, 세로 R/2) 안에 캐릭터 발밑이 있을 때만 맞는다.
    // 넉백/기절 중이거나 맞은 뒤 무적 시간(3초) 동안은 맞지 않는다(Character.bTreeHeatImmune).
    //
    // 예전에는 캐릭터가 선 칸이 나무 칸의 인접 8칸인지로 판정했는데, 그 3x3 마름모는 예고 타원 안에 들어가는
    // 더 작은 범위라 타원 안쪽(특히 나무 옆 대각선 방향 바깥쪽)에 서 있어도 맞지 않는 구역이 있었다.
    private void OnTreeHeatEmit(TreeObj _tree)
    {
        if (character == null || _tree == null) return;

        if (inDungeonVFXManager != null && _tree.treeVisualComponent != null)
        {
            inDungeonVFXManager.PlayTreeHeatEmitVFX(_tree.treeVisualComponent);
        }

        // 피치 랜덤 범위와 볼륨은 TreeFireExplosion 큐/DB에서 조절한다
        Sound.Play(SoundID.TreeFireExplosion, _tree.transform.position);

        if (character.bTreeHeatImmune) return; // 넉백/기절·무적 중엔 열기 영향 없음

        // 귀환 경고창이 떠 있는 동안이나 귀환/사망으로 원정이 끝나는 중에는 열기 영향(데미지+넉백)을 주지 않는다.
        // 이 구간은 캐릭터 조작과 피로도 감소가 멈춘 상태인데, 예전엔 여기 걸리는 조건이 없어서 원목을 떨구며
        // 기다리는 캐릭터가 한 칸 밀리고 기절 연출이 재생됐다. (발산 VFX/사운드는 위에서 그대로 나온다)
        if (RunEndState != ERunEndState.None || bWarningPending) return;

        // 캐릭터 루트가 발밑이다(스프라이트 피벗이 발 픽셀). 인디케이터도 나무 transform 위치(밑동)를 중심으로 그린다.
        Vector2 delta = (Vector2)(character.transform.position - _tree.transform.position);
        float radiusX = null != inDungeonVFXManager ? Mathf.Max(0.01f, inDungeonVFXManager.TreeHeatRadiusX) : DefaultTreeHeatRadiusX;
        float radiusY = radiusX * 0.5f;
        float ellipse = (delta.x * delta.x) / (radiusX * radiusX) + (delta.y * delta.y) / (radiusY * radiusY);
        if (ellipse > 1f) return;

        // 피해(최대 피로도의 15%)·넉백·기절·무적은 캐릭터가 건다("열기 내성 강화" 반영). 나무의 HeatDamageAmount는
        // 이제 피해량이 아니라 이 맵에 나무 열기가 있는지(0보다 큰지)만 정한다(TreeObj가 카운트다운을 시작하는 조건).
        // 면역 100%("열기 내성 강화")면 맞는 연출을 하나도 내지 않는다. 나무가 열기를 뿜는 VFX·폭발음은 위에서 그대로 나온다.
        if (character.ApplyTreeHeatHit(GetTreeHeatKnockbackOffset(_tree, delta)))
        {
            PlayTreeHeatHitFeedback(_tree);
        }
    }

    // 넉백 방향(8방향 셀 오프셋). 나무 칸 → 캐릭터 칸 차이를 한 칸으로 줄여 쓰고(인접 칸이면 예전과 같은 방향),
    // 같은 칸으로 잡히면 화면상 나무 → 발밑 방향에 가장 가까운 8방향을 고른다.
    private Vector3Int GetTreeHeatKnockbackOffset(TreeObj _tree, Vector2 _worldDelta)
    {
        Vector3Int cellDelta = character.CurrentCell - _tree.CellPos;
        Vector3Int offset = new Vector3Int(Mathf.Clamp(cellDelta.x, -1, 1), Mathf.Clamp(cellDelta.y, -1, 1), 0);
        if (Vector3Int.zero != offset) return offset;

        ITilemapDataProvider tilemap = environmentProvider.tilemapDataProvider;
        Vector2 origin = tilemap.CellToWorld(Vector3Int.zero);
        Vector2 dir = 0.0001f < _worldDelta.sqrMagnitude ? _worldDelta.normalized : Vector2.down;

        Vector3Int best = TreeHeatOffsets[1];
        float bestDot = float.MinValue;
        for (int i = 0; i < TreeHeatOffsets.Length; i++)
        {
            Vector2 offsetWorld = (Vector2)tilemap.CellToWorld(TreeHeatOffsets[i]) - origin;
            float dot = Vector2.Dot(dir, offsetWorld.normalized);
            if (dot > bestDot)
            {
                bestDot = dot;
                best = TreeHeatOffsets[i];
            }
        }
        return best;
    }

    // 열기에 맞아 밀려날 때의 손맛(본편만). 피해·넉백은 위에서 이미 끝났고 여기서는 느낌만 더한다.
    // 밀려나는 방향(나무 → 캐릭터)으로 카메라를 한 번 찍고 짧게 흔들며, 패드가 "퍽" 울리고, 캐릭터가 그을린 색으로 깜빡인다.
    // 쓰러질 때와 같은 카메라 확대 펀치와 사망 효과음(Character_Die)을 같이 내고, HUD에 알려 붉은 화면·피로도 바 흔들림을 낸다.
    private const float TreeHeatHitKickDistance = 0.12f;
    private const float TreeHeatHitKickSeconds = 0.22f;
    private const float TreeHeatHitShakeIntensity = 1.5f;
    private const float TreeHeatHitShakeSeconds = 0.15f;

    private void PlayTreeHeatHitFeedback(TreeObj _tree)
    {
        // 이 피해로 쓰러졌으면 사망 연출(흔들림·진동·하얀 플래시)에 맡긴다.
        if (character.bDead) return;

        Vector3 pushDirection = character.transform.position - _tree.transform.position;
        pushDirection.z = 0f;
        if (pushDirection.sqrMagnitude < 0.0001f) pushDirection = Vector3.down;

        CameraMoveController.Instance?.ShakeCameraKick(pushDirection.normalized, TreeHeatHitKickDistance, TreeHeatHitKickSeconds,
            TreeHeatHitShakeIntensity, TreeHeatHitShakeSeconds);
        // 쓰러질 때(Character.StaminaIsEmpty)의 확대 펀치와 같은 값.
        // 다른 확대(지진 등)가 진행 중이면 덮어쓰지 않는다. 덮어쓰면 그 확대가 원래 크기로 튄 뒤 다시 시작된다.
        CameraMoveController cameraController = CameraMoveController.Instance;
        if (null != cameraController && false == cameraController.IsZooming)
        {
            cameraController.ZoomCamera(1.05f, 0.08f, 0.05f, 0.15f);
        }
        Sound.Play(SoundID.CharacterDie, character.transform.position);
        Rumble.Play(EHapticEvent.TreeHeatHit);
        character.PlayScorchFlash();
        TreeHeatHitEvent?.Invoke();
    }

    public void CreateWelcomeNoobLoot()
    {
        if (lootManager == null)
            return;

        lootManager.AcquireLootItem(LootType.WelcomeNoob);
    }

    public void SpawnCarrots(Animal _animal)
    {
        itemManager.SpawnCarrotItem(_animal.transform.position, _animal.animalType);
    }

    private void CarrotItemAcquired(CarrotItem _item)
    {
        CarrotItemAcquiredEvent?.Invoke(_item);
    }

    private void GemOreItemAcquired(GemOreItem _item)
    {
        // 원목 획득과 동일한 획득 피드백(사운드 + 캐릭터 뽀잉 연출)
        Sound.PlayUI(SoundID.GetItem);
        character?.PlayItemAcquireBounce();
        character?.PlayItemAcquireFlash();

        GemOreItemAcquiredEvent?.Invoke(_item);
    }

    // 4스테이지 불씨를 주운 순간. 과열이 이미 최대여도 줍기는 하되 효과는 없다.
    private void EmberItemAcquired(EmberItem _ember)
    {
        if (character == null) return;

        // "불씨 획득량 증가" 특성 배율과, 지금 과열이 높을수록 줄어드는 불씨 효율을 곱한다(특성이 없으면 배율 1).
        EmberItemController emberController = itemManager.emberItemController;
        float overheatPerEmber = emberController != null ? emberController.OverheatPerEmber : 1f;
        float gainEfficiency = emberController != null ? emberController.GetGainEfficiency(character.OverheatValue) : 1f;
        character.AddOverheat(overheatPerEmber * character.OverheatGainMultiplier * gainEfficiency);

        // 캐릭터 머리 위에 지금 공격력 · 공격속도 배율을 잠깐 띄운다(과열을 올린 뒤의 값).
        if (emberController != null) emberController.PlayMultiplierPopup();

        // "흑요 부적" 지진 게이지는 과열과 따로 찬다(과열이 최대여도 찬다).
        if (0 < obsidianCharmTierThisRun) ChargeQuake();

        // 원목 획득과 같은 손맛(짧은 진동 + 획득음 + 캐릭터 뽀잉 + 하얀 번쩍임)
        Rumble.Play(EHapticEvent.ItemPickup);
        Sound.PlayUI(SoundID.GetItem);
        character.PlayItemAcquireBounce();
        character.PlayItemAcquireFlash();
    }

    private void EmberGuideCollected()
    {
        EmberGuideCollectedNotifyEvent?.Invoke();
    }

    /// <summary>
    /// 용암숲 기믹 안내(Quest UI)가 시작되거나(true) 끝날 때(false) InDungeonSystem이 부른다.
    /// 켜져 있는 동안 바닥 불씨에 화살표를 띄우고, 첫 벌목 불씨를 다 주우면 EmberGuideCollectedNotifyEvent를 보낸다.
    /// </summary>
    public void SetEmberGuideActive(bool _bActive)
    {
        itemManager?.SetEmberGuideActive(_bActive);
    }

    /// <summary>기믹 안내 중 화살표가 떠 있는 불씨를 _results에 담는다(안내 중이 아니면 비운다).</summary>
    public void CollectGuideEmbers(List<EmberItem> _results)
    {
        if (itemManager != null) itemManager.CollectGuideEmbers(_results);
        else _results.Clear();
    }

    // ── 별뿌리숲 기믹 안내: 별 표식 나무 화살표 ──
    // 안내(Quest UI)가 떠 있는 동안만 별 표식 나무에 화살표(용암숲 불씨 화살표와 같은 프리팹)를 띄운다.
    // 숲 하나에 별 표식 나무가 500그루 넘게 있어(2026-11-29 실측 510~535) 전부 띄우면 안내가 켜지는 한 프레임에 화살표 생성이
    // 몰리고(500개 생성만 에디터 7~8ms), 화면 밖 화살표까지 매 프레임 위치를 갱신한다. 그래서
    // - 카메라 화면에 여유(starMarkGuideShowMargin)를 더한 범위 안의 나무에만 띄우고, 그보다 넓은 범위(starMarkGuideHideMargin) 밖으로
    //   나가면 내린다(경계에서 깜빡이지 않게 두 범위를 둔다). 범위 밖 화살표는 화면에 안 보이므로 연출 없이 바로 내린다.
    // - 새로 띄우는 화살표는 한 프레임에 starMarkGuideMaxShowsPerFrame개까지, 화면 가운데에 가까운 나무부터 띄운다.
    // 쓰러진 나무는 풀로 돌아갈 때(OnReleaseTree) 화살표를 내리고, 안내가 끝나면(클리어·못 깸) 전부 내린다.
    [Header("별뿌리숲 기믹 안내")]
    [SerializeField, Tooltip("별 표식 나무 윗부분 그림의 위 끝에서 화살표를 더 띄우는 높이(월드 단위)")]
    private float starMarkGuideIndicatorMargin = 0.5f;
    [SerializeField, Tooltip("카메라 화면 가장자리에서 이만큼 바깥(월드 단위, 나무 밑동 기준)까지의 별 표식 나무에 화살표를 띄운다. 화살표가 밑동보다 2유닛쯤 위에 떠서 그보다 크게 잡는다")]
    private float starMarkGuideShowMargin = 3f;
    [SerializeField, Tooltip("화살표를 띄운 나무가 화면 가장자리에서 이만큼 바깥(월드 단위)으로 벗어나면 내린다. 띄우는 범위보다 커야 경계에서 깜빡이지 않는다")]
    private float starMarkGuideHideMargin = 5f;
    [SerializeField, Min(1), Tooltip("한 프레임에 새로 띄우는 화살표 수 상한(화면 가운데에 가까운 나무부터)")]
    private int starMarkGuideMaxShowsPerFrame = 6;

    // 안내 대상 나무 하나. 나무는 스폰 뒤 움직이지 않으므로(SpawnTreeAt·ClearTrees 때만 움직임) 밑동 위치는 안내가 켜질 때 한 번만 읽는다.
    private struct StarMarkGuideCandidate
    {
        public TreeObj tree;
        public Vector2 position;
        public bool bShown;
    }

    private struct StarMarkGuidePending
    {
        public int candidateIndex;
        public float sqrDistance;
    }

    private bool bStarMarkGuideActive;
    private readonly List<StarMarkGuideCandidate> starMarkGuideCandidates = new List<StarMarkGuideCandidate>(64);
    private readonly List<StarMarkGuidePending> starMarkGuidePending = new List<StarMarkGuidePending>(32);
    private readonly Dictionary<TreeObj, QuestIndicator> starMarkGuideIndicators = new Dictionary<TreeObj, QuestIndicator>(16);
    private readonly Stack<QuestIndicator> freeStarMarkGuideIndicators = new Stack<QuestIndicator>(16);
    private readonly List<TreeObj> starMarkGuideCleanupList = new List<TreeObj>(16);
    private Camera starMarkGuideCamera;
    // 나무에는 반짝임을 넣지 않는다. 반짝임은 나무 피격 번쩍임과 같은 셰이더 값(_FlashAmount)을 매 프레임 덮어써 타격감을 지운다.
    private static readonly SpriteRenderer[] NoShimmerRenderers = new SpriteRenderer[0];
    // List.Sort(Comparison)은 정렬마다 비교 객체를 새로 만들어서 IComparer 하나를 두고 쓴다.
    private sealed class StarMarkGuidePendingComparer : IComparer<StarMarkGuidePending>
    {
        public static readonly StarMarkGuidePendingComparer Instance = new StarMarkGuidePendingComparer();
        public int Compare(StarMarkGuidePending _a, StarMarkGuidePending _b) => _a.sqrDistance.CompareTo(_b.sqrDistance);
    }

    /// <summary>
    /// 별뿌리숲 기믹 안내(Quest UI)가 시작되거나(true) 끝날 때(false) InDungeonSystem이 부른다.
    /// 켜지면 살아 있는 별 표식 나무를 후보로 모으고, 화살표는 TickStarMarkGuide가 화면 근처 나무에만 나눠 띄운다.
    /// </summary>
    public void SetStarMarkGuideActive(bool _bActive)
    {
        bStarMarkGuideActive = _bActive;
        starMarkGuideCandidates.Clear();
        starMarkGuidePending.Clear();
        // 게임 카메라는 씬마다 새로 생긴다(CameraFinder가 씬을 불러올 때 다시 찾는다). 지난 씬의 카메라가 남아 있어도
        // 그것을 계속 쓰지 않도록 안내가 켜지고 꺼질 때마다 다시 찾게 한다.
        starMarkGuideCamera = null;

        if (false == _bActive)
        {
            HideAllStarMarkGuideIndicators();
            return;
        }

        for (int i = 0; i < activeTrees.Count; i++)
        {
            TreeObj tree = activeTrees[i];
            if (tree == null || false == tree.bStarMarked || tree.bDead) continue;

            starMarkGuideCandidates.Add(new StarMarkGuideCandidate
            {
                tree = tree,
                position = tree.transform.position,
                bShown = starMarkGuideIndicators.ContainsKey(tree),
            });
        }
    }

    // Update에서 부른다. 안내 중이 아니면 바로 돌아간다.
    private void TickStarMarkGuide()
    {
        if (false == bStarMarkGuideActive || 0 == starMarkGuideCandidates.Count) return;

        if (starMarkGuideCamera == null)
        {
            starMarkGuideCamera = CameraFinder.Instance != null ? CameraFinder.Instance.PPMainCamera : null;
            if (starMarkGuideCamera == null) starMarkGuideCamera = Camera.main;
            if (starMarkGuideCamera == null) return;
        }

        // 풀로 돌아갔거나 쓰러진 나무는 후보에서 뺀다(화살표는 OnReleaseTree가 이미 내렸다).
        // 아래 범위 검사가 후보 번호를 기록하므로 빼기는 먼저 따로 한다.
        for (int i = starMarkGuideCandidates.Count - 1; i >= 0; i--)
        {
            TreeObj tree = starMarkGuideCandidates[i].tree;
            if (tree != null && false == tree.IsPooled && false == tree.bDead && tree.bStarMarked) continue;

            if (tree != null) HideStarMarkGuideIndicator(tree, true);

            int lastIdx = starMarkGuideCandidates.Count - 1;
            if (i != lastIdx) starMarkGuideCandidates[i] = starMarkGuideCandidates[lastIdx];
            starMarkGuideCandidates.RemoveAt(lastIdx);
        }

        Transform cameraTransform = starMarkGuideCamera.transform;
        Vector3 cameraPos = cameraTransform.position;
        float halfHeight = starMarkGuideCamera.orthographicSize;
        float halfWidth = halfHeight * starMarkGuideCamera.aspect;
        float showMargin = starMarkGuideShowMargin;
        float hideMargin = Mathf.Max(starMarkGuideShowMargin, starMarkGuideHideMargin);

        starMarkGuidePending.Clear();
        for (int i = 0; i < starMarkGuideCandidates.Count; i++)
        {
            StarMarkGuideCandidate candidate = starMarkGuideCandidates[i];
            float dx = Mathf.Abs(candidate.position.x - cameraPos.x) - halfWidth;
            float dy = Mathf.Abs(candidate.position.y - cameraPos.y) - halfHeight;

            if (candidate.bShown)
            {
                if (dx <= hideMargin && dy <= hideMargin) continue;

                HideStarMarkGuideIndicator(candidate.tree, true);
                candidate.bShown = false;
                starMarkGuideCandidates[i] = candidate;
            }
            else if (dx <= showMargin && dy <= showMargin)
            {
                float cx = candidate.position.x - cameraPos.x;
                float cy = candidate.position.y - cameraPos.y;
                starMarkGuidePending.Add(new StarMarkGuidePending { candidateIndex = i, sqrDistance = cx * cx + cy * cy });
            }
        }

        if (0 == starMarkGuidePending.Count) return;

        int showCount = Mathf.Min(starMarkGuidePending.Count, Mathf.Max(1, starMarkGuideMaxShowsPerFrame));
        if (showCount < starMarkGuidePending.Count) starMarkGuidePending.Sort(StarMarkGuidePendingComparer.Instance);

        for (int k = 0; k < showCount; k++)
        {
            int index = starMarkGuidePending[k].candidateIndex;
            StarMarkGuideCandidate candidate = starMarkGuideCandidates[index];
            if (false == ShowStarMarkGuideIndicator(candidate.tree)) break;

            candidate.bShown = true;
            starMarkGuideCandidates[index] = candidate;
        }

        starMarkGuidePending.Clear();
    }

    // 화살표를 띄웠으면(이미 떠 있으면) true. 프리팹이 없으면 false.
    private bool ShowStarMarkGuideIndicator(TreeObj _tree)
    {
        if (starMarkGuideIndicators.ContainsKey(_tree)) return true;

        QuestIndicator indicator;
        if (0 < freeStarMarkGuideIndicators.Count)
        {
            indicator = freeStarMarkGuideIndicators.Pop();
        }
        else
        {
            EmberItemController emberController = itemManager != null ? itemManager.emberItemController : null;
            QuestIndicator prefab = emberController != null ? emberController.GuideIndicatorPrefab : null;
            if (prefab == null) return false;

            indicator = Instantiate(prefab, transform);
            indicator.HideImmediately();
        }

        // 나무는 스폰 뒤 움직이지 않으므로 꼭대기 높이는 띄우는 순간 한 번만 잰다.
        Vector3 treePos = _tree.transform.position;
        float topY = _tree.treeVisualComponent != null ? _tree.treeVisualComponent.GetTopSpriteTopWorldY() : treePos.y;
        Vector3 offset = new Vector3(0f, topY - treePos.y + starMarkGuideIndicatorMargin, 0f);

        starMarkGuideIndicators.Add(_tree, indicator);
        indicator.Show(_tree.transform, offset, NoShimmerRenderers);
        return true;
    }

    // _bImmediately: 나무가 풀로 돌아갈 때. 퇴장 연출 중에도 화살표는 대상을 따라가므로, 그 사이 이 나무가 다른 자리로
    // 재사용되면 화살표가 따라가 버린다. 나무가 사라지는 순간이라 연출 없이 바로 내린다.
    private void HideStarMarkGuideIndicator(TreeObj _tree, bool _bImmediately)
    {
        if (false == starMarkGuideIndicators.TryGetValue(_tree, out QuestIndicator indicator)) return;

        starMarkGuideIndicators.Remove(_tree);
        if (indicator == null) return;

        if (_bImmediately) indicator.HideImmediately();
        else indicator.Hide();
        freeStarMarkGuideIndicators.Push(indicator);
    }

    private void HideAllStarMarkGuideIndicators()
    {
        if (0 == starMarkGuideIndicators.Count) return;

        starMarkGuideCleanupList.Clear();
        starMarkGuideCleanupList.AddRange(starMarkGuideIndicators.Keys);
        for (int i = 0; i < starMarkGuideCleanupList.Count; i++)
        {
            HideStarMarkGuideIndicator(starMarkGuideCleanupList[i], false);
        }
        starMarkGuideCleanupList.Clear();
    }

    /// <summary>
    /// "예열" 특성 - 캐릭터가 움직일 수 있게 된 순간(InDungeonSystem의 ActivateCharacterSignal) 과열 수치를 올린다.
    /// "산불 조심" 없이도 모든 숲에서 원정마다 한 번 적용한다.
    /// 과열 리셋(Character.SetWhereIsCharacter)보다 늦은 시점이라 지워지지 않는다.
    /// </summary>
    public void ApplyPreheat()
    {
        if (bPreheatAppliedThisRun || character == null) return;

        bPreheatAppliedThisRun = true;
        if (character.PreheatAmount > 0f)
        {
            character.AddOverheat(character.PreheatAmount);
        }
    }

    // 원정마다 차량이 놓이는 자리(ReadyPortal). 원정 중에는 옮겨지지 않는다.
    private Vector3 GetVehicleSpawnPosition()
    {
        Vector3 pos = environmentProvider.tilemapDataProvider.GetPortalSpawnPosition();
        pos.y -= 0.25f;
        return pos;
    }

    // 휴식 구역 모양(타원 반지름·중심 오프셋). 입장 불씨 배치는 차량을 놓기(ReadyPortal) 전이라 프리팹 값을 읽는다(런타임에 바꾸는 곳 없음).
    private StaminaRecoverCircle restAreaShape;

    // 불씨를 놓으면 안 되는 자리: "휴식" 특성으로 열린 차량 휴식 구역 안(StaminaRecoverCircle과 같은 타원·같은 개방 조건).
    private bool IsInOpenRestArea(Vector3 _worldPosition)
    {
        if (character == null || character.statComponent == null || character.statComponent.staminaRecoverAmount <= 0f) return false;

        if (restAreaShape == null)
        {
            if (offroadVehiclePrefab == null) return false;
            restAreaShape = offroadVehiclePrefab.GetComponent<StaminaRecoverCircle>();
            if (restAreaShape == null) return false;
        }

        return restAreaShape.ContainsAt(GetVehicleSpawnPosition(), _worldPosition);
    }

    // 불씨를 더 만들어도 되는지(자연 생성·벌목 드랍). 차에서 내리기 전(입장 연출)이거나 원정이 끝나는 중이거나
    // 쓰러졌으면 만들지 않는다. 과열이 최대여도 계속 만든다.
    private bool CanSpawnMoreEmbers()
    {
        return RunEndState == ERunEndState.None && false == bWarningPending
            && character != null && false == character.bDead && false == character.bRide;
    }

    /// <summary>
    /// <b>[미사용 확정] 히든맵 기능은 쓰지 않습니다.</b> 이 세터를 부르는 InDungeonSystem의
    /// SetHiddenMapGrade() / ResetHiddenMapGrade()가 둘 다 호출부 0이라, 실제로는 불리지 않습니다.
    /// </summary>
    public void SetHiddenMapGrade(HiddenMapGrade _hiddenMapGrade)
    {
        hiddenMapGrade = _hiddenMapGrade;
    }

    public void SetCharacter(Character _character)
    {
        if (null != character) character.DeathStartedEvent -= OnCharacterDeathStarted;
        character = _character;
        if (null != character)
        {
            character.DeathStartedEvent -= OnCharacterDeathStarted;
            character.DeathStartedEvent += OnCharacterDeathStarted;
        }

        // Initialize() 시점엔 캐릭터가 아직 스폰되기 전이라 itemManager에 null이 주입된다. 그대로 두면
        // LogItem이 들고 있는 character가 영원히 null이라 "캐릭터가 죽으면 흡입을 중단한다"는 판정
        // (LogItem.UpdateSucking)이 통째로 죽은 코드가 되고, 탈진 사망 시 흡입 중이던 원목이 시체
        // 위치까지 날아가 그대로 습득된다. 캐릭터가 스폰된 이 시점에 뒤늦게 주입해준다.
        itemManager?.SetCharacter(_character);
    }

    private void GameEnd()
    {
        // 원정이 이미 끝나는 중이면(사망 / 귀환 확정) 차량 상호작용은 무시한다.
        // 사망은 0.5초 뒤에야 신호로 도착하므로(Character.StaminaIsEmptyRoutine → CharacterStaminaIsEmptySignal)
        // 그 사이는 bDead로 직접 막는다. 예전엔 둘 다 없어서 시체 옆 차량에 상호작용 키가 먹혔다.
        if (RunEndState != ERunEndState.None) return;
        if (character != null && character.bDead == true) return;

        if (CheckWarningUIActivate() == false)
        {
            NPCPauseRequestedEvent?.Invoke(true);
            bStarGazeSuspendedByGameEnd = true;
            HandleGameEnd();
            return;
        }

        NPCPauseRequestedEvent?.Invoke(true);
        bStarGazeSuspendedByGameEnd = true;
        FlyingItemPauseRequestedEvent?.Invoke();
        character.PauseBoomerangs();
        character.PauseDrones();

        StopGrowth();

        character.SetStaminaDecrease(false);
        character.PauseCharacter(true);
        inputManager.PauseMove(true);
        inputManager.PauseInteractKey(true);
        bWarningPending = true;

        ActivateWarningUIEvent?.Invoke();
    }

    /// <summary>
    /// 사망으로 원정이 끝났음을 기록한다(InDungeonSystem이 CharacterStaminaIsEmptySignal로 호출).
    /// 이후의 차량 상호작용 / 경고창 답 / 귀환 확정은 전부 거부된다.
    /// </summary>
    public void MarkRunEndedByDeath()
    {
        // 귀환이 이미 확정된 뒤의 사망: 원정 종료는 귀환 쪽이 선점했으므로 상태는 그대로 두되,
        // Character.StaminaIsEmpty가 걸어둔 상호작용 잠금(+1)은 HandleGameEnd의 잠금과 중복이라 여기서 상쇄한다
        // (다음 원정 진입은 원정당 한 번의 잠금만 풀어준다). 지금은 HandleGameEnd/GameEnd()가
        // SetStaminaDecrease(false)를 걸고 모든 피로도 감소/피해 경로가 그 값을 보므로 도달하지 않지만,
        // 그 전제가 깨져도 카운터가 어긋나지 않도록 막아 둔다.
        if (RunEndState == ERunEndState.EndingByReturn)
        {
            inputManager.PauseInteractKey(false);
            return;
        }

        if (RunEndState != ERunEndState.None) return;

        RunEndState = ERunEndState.EndingByDeath;
        // 엔딩 기록 화면의 탈진 횟수(본편만, 게임 동작과 무관).
        PlayStatsTracker.AddExhaustion();

        // 쓰러지는 순간 공중에 있던 전리품의 획득 데이터를 지금 확정한다(연출은 그대로 시체로 빨려 든다).
        // 마지막으로 벤 나무에서 나온 전리품도 이번 원정의 획득으로 남는다(결과창 집계·영구 획득 여부).
        lootManager?.CommitRunEnd();

        // 답을 받지 못한 채 닫히는 경고창의 상호작용 잠금(+1)을 여기서 상쇄한다.
        // 나머지(NPC 정지, 성장 정지, 이동 잠금)는 사망 상태에서 그대로 유지되는 것이 맞다.
        if (bWarningPending == true)
        {
            bWarningPending = false;
            inputManager.PauseInteractKey(false);
        }
    }

    /// <summary>
    /// 원정 종료 상태와 그 잔여물(지연 탑승 타이머, 미답 경고창 표시)을 비운다.
    /// 새 원정이 시작되는 모든 지점(재도전 카메라 상승 완료 → ClearObjManager, StartDungeonSystem)에서 부른다.
    /// </summary>
    public void ResetRunEnd()
    {
        RunEndState = ERunEndState.None;
        bWarningPending = false;
        lootManager?.ResetRunEndCommit();

        if (gameEndRoutine != null)
        {
            StopCoroutine(gameEndRoutine);
            gameEndRoutine = null;
        }
    }

    public void AbortGameEnd(bool _bAbort)
    {
        // 사망으로 원정이 끝난 뒤에 도착한 경고창의 답은 무시한다. 잠금 카운터 정리는
        // MarkRunEndedByDeath()가 하므로 여기서 손대지 않는다.
        if (RunEndState == ERunEndState.EndingByDeath) return;

        // 사망 신호(0.5초 지연)보다 답이 먼저 온 경우 - 경고창이 걸어둔 상호작용 잠금만 상쇄하고
        // 나머지(이동 잠금 해제, 피로도 감소 재개 등)는 시체에 적용하면 안 되므로 건너뛴다.
        if (character != null && character.bDead == true)
        {
            if (bWarningPending == true)
            {
                bWarningPending = false;
                inputManager.PauseInteractKey(false);
            }
            return;
        }

        bWarningPending = false;

        if (_bAbort == true)
        {
            character.SetStaminaDecrease(true);
            NPCPauseRequestedEvent?.Invoke(false);
            bStarGazeSuspendedByGameEnd = false;
            FlyingItemResumeRequestedEvent?.Invoke();
            character.ResumeBoomerangs();
            character.ResumeDrones();

            // 성장 루틴 재개도 "진짜 취소"일 때만 한다.
            //
            // 예전엔 이 블록 밖에 있어서, 귀환이 확정된 경우(HandleGameEnd가 초기화 목적으로
            // AbortGameEnd(false)를 호출한다)에도 GameEnd()의 StopGrowth()로 비워진 핸들을 보고
            // 성장을 다시 켜버렸다. 그 결과 경고창을 거친 귀환에서만 탑승/카메라 상승 연출 내내
            // 나무가 계속 돋아났다(경고창 없는 경로는 StopGrowth를 거치지 않아 재시작되지 않는다).
            if (growthCoroutine == null && currentTreeGenerationStrategy != null)
            {
                growthCoroutine = StartCoroutine(currentTreeGenerationStrategy.GrowthRoutine(this));
            }

            // 조준 재개도 "진짜 취소"일 때만 한다.
            //
            // 귀환 확정(HandleGameEnd) 경로에서는 바로 뒤의 DisableAttackComponent()가 조준을 다시 끄므로
            // 켤 이유가 없는데, 예전엔 여기서 잠깐 켰다. 꺼져 있던 조준이 켜지는 순간 SetCursorEnable(true)가
            // 조준점을 현재 마우스 위치(경고창 "예" 버튼 쪽)로 옮겨 버려서, 원목을 떨구는 대기 동안
            // 몸은 E를 누를 때 방향 그대로(조준이 꺼지면 방향 갱신 안 함)인데 팔만 그 조준점으로 돌아가
            // 목이 꺾인 것처럼 보였다.
            character.PauseCharacter(false);
        }

        inputManager.PauseMove(false);
        inputManager.PauseInteractKey(false);
    }

    public void HandleGameEnd()
    {
        // 귀환 확정은 원정당 한 번, 그리고 사망보다 먼저일 때만 유효하다(ERunEndState 주석 참조).
        // 경고창의 "예"가 결과창/재도전 이후에 뒤늦게 도착하는 경우가 여기서 걸러진다.
        if (RunEndState != ERunEndState.None) return;
        if (character != null && character.bDead == true) return;

        RunEndState = ERunEndState.EndingByReturn;

        // 귀환이 확정된 순간부터 남은 공격(충격파 · 포자 대폭발 · 화상 틱 등)이 나무를 쓰러뜨리지 않게 한다.
        // 경고창이 떠 있는 동안은 "아니오"로 돌아갈 수 있어 막지 않는다.
        FreezeTreesForRunEnd();

        // 공중에 있던 전리품의 획득 데이터를 지금 확정한다. 연출은 그대로 이어져 캐릭터에게 빨려 들고,
        // 결과창(탑승 종료 후)은 이미 확정된 목록을 읽는다.
        lootManager?.CommitRunEnd();

        // 이미 발사되어 공중에 있는 원목은 소멸시키지 않고 그대로 운반 상자에 착지시킨다.
        // 경고창을 거친 경로라면 GameEnd()에서 멈춰 둔 상태이므로 여기서 다시 날려 보낸다.
        // 탑승 연출 동안 스스로 착지하며, 혹시 남은 것은 결과창 직전(InDungeonSystem.GameEnd)에 확정한다.
        FlyingItemResumeRequestedEvent?.Invoke();
        character.DismissBoomerangsWithShrink();

        AbortGameEnd(false);

        // 경고창을 거친 귀환이면 GameEnd()에서 멈춰 둔 드론을 다시 움직이게 한다. 예전엔 멈춘 채 결과 창으로
        // 넘어가 경고 없는 귀환(드론이 계속 따라다님)과 달랐다. 공격은 바로 아래 DisableAttackComponent가
        // 끝내므로(Drone.Deactivate - 따라다니기만 유지) 다시 쏘지는 않는다.
        character.ResumeDrones();

        character.DisableAttackComponent();
        character.SetStaminaDecrease(false);

        // 흡입 중이거나 흡입 대기 중이던 주변 아이템은 더 이상 습득되지 않도록 차단한다.
        // (DisableAttackComponent가 끄는 bCanAcquiredItem은 새로운 감지만 막을 뿐, 이미 캐릭터를
        // 향해 날아가고 있던 아이템은 그대로 도착해 습득되어 버리는 문제가 있었다.)
        itemManager?.CancelActiveSucking();

        inputManager.PauseMove(true);
        inputManager.PauseInteractKey(true);

        // 귀환이 확정된 시점부터 ESC를 막는다. 여기서 시작되는 "아이템 떨구기 → 차량 탑승" 구간은
        // 이미 취소 불가능한데, 그동안 ESC가 열려 있으면 일시정지 메뉴를 닫는 순간
        // GameplayUICoordinator가 PauseMove(false)를 무조건 호출해 위에서 건 이동 잠금을 풀어버린다.
        // (PauseMove는 소유자별 잠금이 아니라 단일 bool이다) 그러면 아이템이 떨어지는 동안 캐릭터가
        // 걸어다니다가, GameEndRoutine이 끝나며 차량 탑승 위치로 순간이동한다.
        // 종료 시점은 뒤이어 걸리는 CharacterRideRoutine의 잠금과 동일하게
        // InDungeonProductionManager.CameraDownIsEnd()(타운 도착), 메인메뉴로 이탈한 경우엔
        // BootStrap.SetupMainMenuScene().
        inputManager.PauseESCKey(true);

        if (inventoryChecker.bInventoryIsEmpty == false)
        {
            float dropDuration = 0f;
            if (characterInventory is InventoryManager invMgr)
            {
                dropDuration = invMgr.GetDropVisualDuration();
            }
            DropAllItemEvent?.Invoke();
            gameEndRoutine = StartCoroutine(GameEndRoutine(dropDuration + 0.1f));
        }
        else
            RideOffroadEvent?.Invoke();
    }

    private IEnumerator GameEndRoutine(float _delay)
    {
        yield return new WaitForSeconds(_delay);

        gameEndRoutine = null;
        RideOffroadEvent?.Invoke();
    }

    private void OffroadInteractStateChanged(bool _boolean)
    {
        OffroadInteractStateChangedEvent?.Invoke(_boolean);
    }

    private void RepairBoxInteractStateChanged(bool _boolean)
    {
        RepairBoxInteractStateChangedEvent?.Invoke(_boolean);
    }

    private bool CheckWarningUIActivate()
    {
        // 정확히 같을 때만 걸러내면, 어떤 경로로든 용량을 넘겨버린 상태(currentItemCount > maxCapacity)에서
        // "아직 더 담을 수 있다"고 오판해 넣을 수도 없는 경고창을 띄운다. 포화 이상은 전부 가득 찬 것으로 본다.
        if (offroadContainer.currentItemCount >= offroadContainer.maxCapacity)
        {
            return false;
        }

        if (characterInventory == null || characterInventory.inventorySlots == null)
        {
            return false;
        }

        int slotCount = characterInventory.currentSlotCnt;
        for (int i = 0; i < slotCount; i++)
        {
            var slot = characterInventory.inventorySlots[i];
            if (slot != null && slot.itemData is ItemData itemData && slot.count > 0)
            {
                if (offroadContainer.CanAddItemByData(itemData))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // 엔딩 특성(소풍 바구니). 던전 오프로드의 운반 상자도 바구니 모습으로 보인다.
    private bool bHasPicnicBasket;

    public void SetPicnicBasket(bool _bPicnicBasket)
    {
        bHasPicnicBasket = _bPicnicBasket;

        if (offroadVehicle != null)
            offroadVehicle.SetPicnicBasket(bHasPicnicBasket);
    }

    public void IncreaseGrowthSpeed(float _amount)
    {
        growthSpeedMul = growthSpeedAccum.Add(growthSpeedMul, _amount);
    }

    public void IncreaseShieldDamageMultiplier(float _amount)
    {
        shieldDamageMultiplier = shieldDamageAccum.Add(shieldDamageMultiplier, _amount);
    }

    public void IncreaseShieldPenetration(float _amount)
    {
        shieldPenetrationPercent = shieldPenetrationAccum.Add(shieldPenetrationPercent, _amount);
    }

    public void IncreaseShieldRegenReduction(float _amount)
    {
        shieldRegenReductionMul = shieldRegenReductionAccum.Add(shieldRegenReductionMul, _amount);
    }

    public void UnlockShieldExplosion(bool _boolean)
    {
        bShieldExplosionUnlocked = _boolean;
    }

    public void IncreaseShieldExplosionDamage(float _amount)
    {
        shieldExplosionDamageMultiplier = shieldExplosionDamageAccum.Add(shieldExplosionDamageMultiplier, _amount);
    }

    public void IncreaseShieldExplosionRange(float _amount)
    {
        shieldExplosionRangeMultiplier = shieldExplosionRangeAccum.Add(shieldExplosionRangeMultiplier, _amount);
    }

    public void IncreaseShieldExplosionResearchChance(float _amount)
    {
        shieldExplosionResearchChance = shieldExplosionResearchAccum.Add(shieldExplosionResearchChance, _amount);
    }

    private void OnTreeShieldBroken(TreeObj _treeObj)
    {
        // 포자막 파괴 VFX는 포자막 폭발 스킬/맵 여부와 무관하게 항상 재생된다.
        inDungeonVFXManager.PlayShieldBrokenVFX(_treeObj.treeVisualComponent, _treeObj.GetTreeType());
        // 막을 깬 타격의 결정 조각(켜진 스테이지에서만, 꺼진 곳은 아무 일도 하지 않는다)
        StageSporeShieldFx.NotifyShieldBroken(_treeObj.treeVisualComponent);

        TreeShieldBrokenNotifyEvent?.Invoke();

        if (!bShieldExplosionUnlocked) return;
        if (currentMapType != MapType.FluffySporeForest) return;

        TriggerShieldExplosion(_treeObj);
    }

    private void OnTreeShieldRecovering(TreeObj _treeObj)
    {
        // 묘목은 HP 바를 띄우지 않는다(본편 묘목은 포자막이 가득 찬 채로 생겨 회복 알림이 없다).
        if (false == _treeObj.bCanApplyDamage) return;

        // 포자막 차오름 연출(켜진 스테이지에서만, 꺼진 곳은 아무 일도 하지 않는다)
        StageSporeShieldFx.NotifyRecovering(_treeObj.treeVisualComponent, _treeObj.health);

        TreeShieldRecoveringEvent?.Invoke(_treeObj);
    }

    private void TriggerShieldExplosion(TreeObj _source)
    {
        if (_source == null) return;

        StartCoroutine(ShieldExplosionRoutine(_source));
    }

    /// <summary>
    /// 포자막 폭발. 0~SporeExplosionStartDelayMax초 랜덤 지연 뒤 SporeExplosionVfxInterval 간격으로 "톡 톡 톡 톡" 터지며,
    /// 터질 때마다 폭발 피해를 터지는 횟수로 나눠 범위 안 나무에 준다.
    /// 시작 지연은 연쇄 폭발로 여러 그루가 같은 프레임에 터질 때 VFX와 폭발음이 한 순간에 겹치는 것을 흩어 놓기 위함이다.
    /// </summary>
    private IEnumerator ShieldExplosionRoutine(TreeObj _source)
    {
        int version = shieldExplosionVersion;

        // 지연·연타 도중 원본 나무가 쓰러져 풀로 돌아가거나 다른 자리에 재사용될 수 있으므로 위치는 지금 잡아 둔다.
        Vector3 bottomPos = _source.transform.position;
        Vector3 topPos = _source.treeVisualComponent != null ? _source.treeVisualComponent.GetTopRootPosition() : bottomPos;

        float damage = baseShieldExplosionDamage * Mathf.Max(0f, shieldExplosionDamageMultiplier);
        float range = BaseShieldExplosionRange * Mathf.Max(0f, shieldExplosionRangeMultiplier);

        int count = UnityEngine.Random.Range(SporeExplosionVfxMinCount, SporeExplosionVfxMaxCount + 1);
        float damagePerPop = damage / count;

        // 최소 한 프레임은 반드시 기다린다. 연쇄 폭발(TakeDamage -> ShieldBrokenEvent -> TriggerShieldExplosion)이
        // 바깥 폭발의 판정 루프 안에서 동기로 다시 들어오지 않고 다음 프레임 이후로 흩어진다.
        float startDelay = UnityEngine.Random.Range(0f, SporeExplosionStartDelayMax);
        do
        {
            yield return null;
            startDelay -= Time.deltaTime;
        }
        while (startDelay > 0f);

        bool nextTopLeft = UnityEngine.Random.value < 0.5f;
        bool nextBottomLeft = UnityEngine.Random.value < 0.5f;
        bool bHapticPlayed = false;

        for (int i = 0; i < count; i++)
        {
            // 지연·연타 도중 나무가 전부 정리됐다면(던전 이탈/런 종료) 다음 맵의 나무를 때리지 않고 끝낸다.
            if (version != shieldExplosionVersion) yield break;

            bool useTop = i % 2 == 0;
            Vector3 basePos = useTop ? topPos : bottomPos;
            bool useLeft = useTop ? nextTopLeft : nextBottomLeft;

            if (useTop)
                nextTopLeft = !nextTopLeft;
            else
                nextBottomLeft = !nextBottomLeft;

            float horizontalOffset = UnityEngine.Random.Range(0f, SporeExplosionVfxSpread);
            Vector3 randomOffset = new Vector3(
                useLeft ? -horizontalOffset : horizontalOffset,
                UnityEngine.Random.Range(-SporeExplosionVfxSpread, SporeExplosionVfxSpread),
                0f);

            inDungeonVFXManager.PlaySporeExplosionVFX(basePos + randomOffset, randomOffset);
            // 폭발 VFX가 SporeExplosionVfxInterval 간격으로 "타타탕" 연달아 터지므로, 터질 때마다 그 자리에서 한 번씩 울린다.
            Sound.Play(SoundID.SporeExplosion, basePos + randomOffset);

            // 진동은 폭발 한 번당 한 번 - 무언가를 처음 맞힌 타격에서만 울리고, 나머지 연타는 사운드/이펙트만 낸다.
            if (ApplyShieldExplosionDamage(_source, bottomPos, range, damagePerPop, false == bHapticPlayed))
            {
                bHapticPlayed = true;
            }

            if (i < count - 1)
            {
                yield return sporeExplosionVfxWait;
            }
        }
    }

    // 포자막 폭발 한 번 터질 때의 피해 판정. 원본 나무 자리(_centerPos) 기준 등각 타원 범위 안의 나무를 때린다.
    // 터질 때마다 다시 조회하므로 앞선 타격에 쓰러진 나무는 빠지고(bCanApplyDamage), 원본 나무는 계속 제외된다.
    // 한 그루라도 맞혔으면 true. 같은 타격 안에서 여러 그루가 진동을 내도 Rumble이 한 사건으로 묶는다.
    private bool ApplyShieldExplosionDamage(TreeObj _source, Vector3 _centerPos, float _range, float _damage, bool _bPlayHaptic)
    {
        if (CollisionSystem.Instance == null) return false;

        bool bHitAny = false;

        // 판정 루프 안에서 다른 폭발·별똥별 판정이 끼어들어도 공유 버퍼가 덮어써지지 않도록 호출마다 풀에서 리스트를 빌려 쓴다.
        List<IStaticCollidable> scanResults = RentExplosionScanList();
        // 이번 타격으로 쓰러지는 나무들의 타일맵 쓰기를 루프가 끝날 때 한 번에 반영한다(결과는 같다 - TreeTileWriteBatch 참고).
        TreeTileWriteBatch.Begin();
        try
        {
            CollisionSystem.Instance.GetCollidablesInRadius(_centerPos, _range, treeLayerForExplosion.value, scanResults);

            float rangeSq = _range * _range;

            for (int i = 0; i < scanResults.Count; i++)
            {
                if (scanResults[i] is TreeObj tree && tree != _source && tree.bCanApplyDamage)
                {
                    Vector3 targetPos = tree.transform.position;
                    float dx = targetPos.x - _centerPos.x;
                    float dy = (targetPos.y - _centerPos.y) * 2f; // 등각 타원 보정 (ShockWave와 동일 공식)
                    float isoDistSq = dx * dx + dy * dy;

                    if (isoDistSq <= rangeSq)
                    {
                        tree.TakeDamage(_damage, _bPlayHaptic);
                        bHitAny = true;
                    }
                }
            }
        }
        finally
        {
            TreeTileWriteBatch.End();
            ReturnExplosionScanList(scanResults);
        }

        return bHitAny;
    }

    /// <summary>
    /// 이번 원정에서 포자 대폭발이 일어날 수 있으면, 맞은 나무에 붙는 디버프 이펙트의 준비(나무 그림 실루엣 읽기, 텍스처 굽기,
    /// 렌더러 생성)를 미리 해 둔다. 첫 대폭발 프레임에 몰리던 것을 나무 초기 스폰이 끝난 로딩 시점으로 옮길 뿐이라 결과는 같다.
    /// 본편 원정 시작(InDungeonSystem.OnTreesReady)에서만 부른다.
    /// </summary>
    public void PrewarmSporeDebuffVfx()
    {
        if (0 >= sporePotionTierThisRun) return;

        float damageAmplify = (3 == sporePotionTierThisRun) ? sporeBigExplosionTier3DamageAmplify : (2 == sporePotionTierThisRun) ? sporeBigExplosionTier2DamageAmplify : sporeBigExplosionTier1DamageAmplify;
        PresentationLayer.VFX.TreeSporeDebuffVfx.Prewarm(activeTrees, damageAmplify);
    }

    /// <summary>
    /// 이번 원정에서 지진(흑요 부적)이 일어날 수 있으면, 바닥 물결의 첫 준비(복제 타일맵 만들기, 타일 옮겨 쓰기, 물체 모으기)를
    /// 시작 지점 둘레에서 숨긴 채 미리 한 번 돌려 둔다. 게임을 켠 뒤 첫 지진의 시작 프레임들에 몰리던 것을 나무 초기 스폰이 끝난
    /// 로딩 시점으로 옮길 뿐이라 결과는 같다. 본편 원정 시작(InDungeonSystem.OnTreesReady)에서만 부른다.
    /// </summary>
    public void PrewarmQuakeRipple()
    {
        if (0 >= obsidianCharmTierThisRun) return;

        environmentProvider.PrewarmQuakeRipple(GetPlayerStartPos(), HasQuakeCrackFlame(obsidianCharmTierThisRun));
    }

    private float GetSporeBigExplosionChance(int _tier)
    {
        return (3 == _tier) ? sporeBigExplosionTier3Chance : (2 == _tier) ? sporeBigExplosionTier2Chance : sporeBigExplosionTier1Chance;
    }

    private void TriggerSporeBigExplosion(Vector3 _centerPos, int _tier)
    {
        PlaytestLog.SporeBigExplosion(_tier); // PLAYTEST

        // 이펙트는 나무가 쓰러진 이 프레임에 시작한다(응집 0.2초 뒤 폭발). 범위는 판정과 같은 값을 넘겨 보이는 범위를 맞춘다.
        inDungeonVFXManager?.PlaySporeBigExplosionVFX(_centerPos, sporeBigExplosionRange, _tier);
        StartCoroutine(SporeBigExplosionRoutine(_centerPos, _tier));
        StartCoroutine(SporeBigExplosionSoundRoutine(_centerPos));

        // [새 게임+ 전용] 대폭발 나무 밑동에서 균사망 연쇄가 퍼져 나간다.
        if (NewGamePlusMode.IsActive) StartCoroutine(NGPlusMyceliumRoutine(_centerPos, _tier));
    }

    /// <summary>
    /// [새 게임+ 전용] 포자 대폭발에 덧붙는 균사망 연쇄. 대폭발 범위 밖에서 균사가 닿는 나무를 하나씩 찾아 이어 가고(그물은 발동 순간 한 번 정한다),
    /// 균사가 닿아 밑동을 감은 나무마다 터지며 대폭발과 같은 단계 피해를 주고 피해 증폭을 건다(나무는 단계 색으로 번쩍인다).
    /// 이펙트와 같은 시각표(NGPlusMyceliumNetwork)를 쓴다. 이을 때 있던 나무가 그 사이 쓰러지거나 다른 자리에 다시 쓰였으면 건너뛴다.
    /// 대폭발 판정과 같은 이유로 한 프레임 뒤에 시작하고, 던전 정리(sporeBigExplosionVersion)에 멈춘다.
    /// </summary>
    private IEnumerator NGPlusMyceliumRoutine(Vector3 _rootPos, int _tier)
    {
        int version = sporeBigExplosionVersion;

        yield return null;

        if (version != sporeBigExplosionVersion || CollisionSystem.Instance == null) yield break;

        int links = (3 == _tier) ? ngPlusMyceliumTier3Links : (2 == _tier) ? ngPlusMyceliumTier2Links : ngPlusMyceliumTier1Links;
        float reach = Mathf.Max(0f, (3 == _tier) ? ngPlusMyceliumTier3Reach : (2 == _tier) ? ngPlusMyceliumTier2Reach : ngPlusMyceliumTier1Reach);
        float damage = (3 == _tier) ? sporeBigExplosionTier3Damage : (2 == _tier) ? sporeBigExplosionTier2Damage : sporeBigExplosionTier1Damage;
        float damageAmplify = (3 == _tier) ? sporeBigExplosionTier3DamageAmplify : (2 == _tier) ? sporeBigExplosionTier2DamageAmplify : sporeBigExplosionTier1DamageAmplify;
        uint seed = (uint)UnityEngine.Random.Range(1, int.MaxValue);

        NGPlusMyceliumChain chain = 0 < spareMyceliumChains.Count ? spareMyceliumChains.Pop() : new NGPlusMyceliumChain();
        try
        {
            List<IStaticCollidable> scanResults = RentExplosionScanList();
            try
            {
                CollisionSystem.Instance.GetCollidablesInRadius(_rootPos, reach, treeLayerForExplosion.value, scanResults);
                NGPlusMyceliumBuilder.Build(chain, _rootPos, scanResults, links, sporeBigExplosionRange, reach, ngPlusMyceliumHopMax,
                    NGPlusMyceliumRootBranches, NGPlusMyceliumBranches, seed, NGPlusMyceliumRootStartTime, ngPlusMyceliumGrowSpeed,
                    environmentProvider?.tilemapDataProvider);
            }
            finally
            {
                ReturnExplosionScanList(scanResults);
            }

            PresentationLayer.VFX.NGPlusMyceliumNetwork network = chain.network;
            PresentationLayer.VFX.VFX_NGPlusMycelium.Play(network, _tier, seed);

            // 이펙트와 같은 시각(재생 시작 = 0초)으로 센다. 막다른 끝은 터질 나무가 없어 세지 않는다.
            float elapsed = 0f;
            int remaining = 0;
            for (int i = 1; i < network.count; i++)
            {
                if (null != chain.trees[i]) remaining++;
                else chain.popped[i] = true;
            }
            bool bHapticPlayed = false;
            Color treeFlashColor = PresentationLayer.VFX.VFX_NGPlusMycelium.GetTreeFlashColor(_tier);

            while (0 < remaining)
            {
                yield return null;
                elapsed += Time.deltaTime;

                // 기다리는 사이 던전을 떠났으면 다음 맵의 나무를 때리지 않는다.
                if (version != sporeBigExplosionVersion) yield break;

                bool bBatchOpen = false;
                try
                {
                    for (int i = 1; i < network.count; i++)
                    {
                        if (chain.popped[i] || network.PopTime(i) > elapsed) continue;

                        chain.popped[i] = true;
                        remaining--;

                        TreeObj tree = chain.trees[i];
                        if (false == NGPlusMyceliumBuilder.IsSameLiveTree(tree, chain.treePositions[i])) continue;

                        // 이번 프레임에 터지는 나무들의 타일맵 쓰기를 한 번에 반영한다(결과는 같다 - TreeTileWriteBatch 참고).
                        if (false == bBatchOpen)
                        {
                            TreeTileWriteBatch.Begin();
                            bBatchOpen = true;
                        }

                        // 진동은 연쇄 한 번에 한 번만 낸다.
                        tree.TakeDamage(damage, false == bHapticPlayed);
                        bHapticPlayed = true;
                        tree.ApplySporeDamageAmplify(damageAmplify);

                        // 균사에 맞은 나무는 흰색 대신 단계 색으로 번쩍인다(쓰러져 풀로 돌아갔으면 건너뛴다).
                        if (NGPlusMyceliumBuilder.IsSameLiveTree(tree, chain.treePositions[i]) && null != tree.treeVisualComponent)
                        {
                            tree.treeVisualComponent.PlayTintFlash(treeFlashColor, NGPlusMyceliumTreeFlashDuration);
                        }
                    }
                }
                finally
                {
                    if (bBatchOpen) TreeTileWriteBatch.End();
                }
            }
        }
        finally
        {
            chain.Clear();
            spareMyceliumChains.Push(chain);
        }
    }

    // 포자 대폭발 음원(SporeBigExplosion 큐 3종)은 재생 후 약 0.1초에 터지는 소리가 시작된다.
    private const float SporeBigExplosionSoundLead = 0.1f;
    // 대기 길이가 상수라(BurstDelay = 상수 PreTime) 매번 같은 값이므로 하나를 같이 쓴다. 유니티는 yield 때 초를 읽기만 해서 겹쳐 써도 된다.
    private static readonly WaitForSeconds SporeBigExplosionSoundWait = new WaitForSeconds(Mathf.Max(0f, PresentationLayer.VFX.VFX_SporeBigExplosion.BurstDelay - SporeBigExplosionSoundLead));

    /// <summary>
    /// 폭발음이 이펙트의 응집이 끝나고 터지는 순간(VFX_SporeBigExplosion.BurstDelay)에 들리도록 늦춰 재생한다.
    /// </summary>
    private IEnumerator SporeBigExplosionSoundRoutine(Vector3 _centerPos)
    {
        int version = sporeBigExplosionVersion;

        yield return SporeBigExplosionSoundWait;

        // 기다리는 사이 던전을 떠났으면 울리지 않는다.
        if (version != sporeBigExplosionVersion) yield break;

        Sound.Play(SoundID.SporeBigExplosion, _centerPos);
    }

    /// <summary>
    /// "포자 포션" 효과인 포자 대폭발. 쓰러진 나무 자리(_centerPos) 기준 등각 타원 범위의 나무에 피해를 주고,
    /// 맞은 나무는 이후 받는 피해가 영구히 증폭된다. 이펙트와 사운드는 TriggerSporeBigExplosion에서 재생한다.
    /// </summary>
    private IEnumerator SporeBigExplosionRoutine(Vector3 _centerPos, int _tier)
    {
        int version = sporeBigExplosionVersion;

        // 벌목은 도끼 다중 타격·다른 폭발의 판정 루프 안에서 일어날 수 있다. 그 안에서 동기로 다시 피해를 주지 않도록
        // 한 프레임 뒤에 터뜨린다(포자막 폭발과 같은 이유).
        yield return null;

        // 기다리는 사이 던전을 떠났으면(나무 정리) 다음 맵의 나무를 때리지 않는다.
        if (version != sporeBigExplosionVersion) yield break;

        float damage = (3 == _tier) ? sporeBigExplosionTier3Damage : (2 == _tier) ? sporeBigExplosionTier2Damage : sporeBigExplosionTier1Damage;
        float damageAmplify = (3 == _tier) ? sporeBigExplosionTier3DamageAmplify : (2 == _tier) ? sporeBigExplosionTier2DamageAmplify : sporeBigExplosionTier1DamageAmplify;

        ApplySporeBigExplosion(_centerPos, damage, damageAmplify);
    }

    private void ApplySporeBigExplosion(Vector3 _centerPos, float _damage, float _damageAmplify)
    {
        if (CollisionSystem.Instance == null) return;

        float range = sporeBigExplosionRange;

        // 판정 루프 안에서 다른 폭발 판정이 끼어들어도 공유 버퍼가 덮어써지지 않도록 풀에서 리스트를 빌려 쓴다.
        List<IStaticCollidable> scanResults = RentExplosionScanList();
        // 이번 대폭발로 쓰러지는 나무들의 타일맵 쓰기를 루프가 끝날 때 한 번에 반영한다(결과는 같다 - TreeTileWriteBatch 참고).
        TreeTileWriteBatch.Begin();
        try
        {
            CollisionSystem.Instance.GetCollidablesInRadius(_centerPos, range, treeLayerForExplosion.value, scanResults);

            float rangeSq = range * range;
            bool bHapticPlayed = false;

            for (int i = 0; i < scanResults.Count; i++)
            {
                if (scanResults[i] is TreeObj tree && tree.bCanApplyDamage)
                {
                    Vector3 targetPos = tree.transform.position;
                    float dx = targetPos.x - _centerPos.x;
                    float dy = (targetPos.y - _centerPos.y) * 2f; // 등각 타원 보정 (포자막 폭발과 같은 공식)
                    if (dx * dx + dy * dy > rangeSq) continue;

                    // 진동은 대폭발 한 번에 한 번만 낸다.
                    tree.TakeDamage(_damage, false == bHapticPlayed);
                    bHapticPlayed = true;

                    // 맞은 뒤에 증폭을 건다 - 이번 대폭발 피해 자체는 증폭하지 않는다. 이 피해로 쓰러져 풀로 돌아간 나무는
                    // 다시 스폰될 때 ResetTree가 지운다.
                    tree.ApplySporeDamageAmplify(_damageAmplify);
                }
            }
        }
        finally
        {
            TreeTileWriteBatch.End();
            ReturnExplosionScanList(scanResults);
        }
    }

    // 나무 한 그루를 벨 때마다 유성우 스택이 무작위(최소~최대, 둘 다 포함)로 오르고, 최대치에 닿으면 유성우가 발동한다.
    // 넘친 몫은 버린다(발동하면 0부터 다시 찬다).
    private void ChargeMeteorShower()
    {
        int maxStack = GetMeteorShowerMaxStack();
        meteorShowerStack = Mathf.Min(maxStack, meteorShowerStack + RollStackGain(meteorShowerStackPerKillMin, meteorShowerStackPerKillMax));

        if (meteorShowerStack < maxStack)
        {
            MeteorShowerChargeChangedEvent?.Invoke(meteorShowerStack, maxStack);
            return;
        }

        MeteorShowerChargeChangedEvent?.Invoke(maxStack, maxStack);

        // 귀환 절차 중(경고창 · 귀환 확정 뒤 탑승)이나 쓰러진 뒤에는 별똥별이 떨어지지 않아(StarGaze와 같은 bStarGazeSuspendedByGameEnd)
        // 발동해도 아무것도 맞히지 못하고 모은 스택만 0이 됐다. 지진(ChargeQuake)처럼 가득 찬 채 기다리고, 다음 처치에서 발동한다
        // (경고창 "아니오"로 돌아오면 이 숲에서, "예"면 가득 찬 스택이 넘어가 다음 숲의 첫 처치에서).
        if (bStarGazeSuspendedByGameEnd || character == null || character.bDead) return;

        meteorShowerStack = 0;
        StartCoroutine(NewGamePlusMode.IsActive ? NGPlusMeteorShowerRoutine(starCompassTierThisRun) : MeteorShowerRoutine(starCompassTierThisRun));
    }

    // 숲 방문 시작. 스택은 지난 원정에서 이어 가고(발동 목표 범위로만 자른다), 지금 스택을 HUD에 알린다.
    private void BeginMeteorShowerVisit()
    {
        meteorShowerStack = Mathf.Clamp(meteorShowerStack, 0, GetMeteorShowerMaxStack());
        MeteorShowerChargeChangedEvent?.Invoke(meteorShowerStack, GetMeteorShowerMaxStack());
    }

    // 유성우가 발동하는 스택. 버프 HUD 숫자·게이지 기준이다.
    private int GetMeteorShowerMaxStack()
    {
        return Mathf.Max(1, meteorShowerMaxStack);
    }

    // 한 번에 오르는 스택 수(최소~최대, 둘 다 포함). 0 미만은 0으로, 최대가 최소보다 작으면 최소로 맞춘다.
    private static int RollStackGain(int _min, int _max)
    {
        int min = Mathf.Max(0, _min);
        int max = Mathf.Max(min, _max);
        return UnityEngine.Random.Range(min, max + 1);
    }

    /// <summary>
    /// "별빛 나침반" 효과인 유성우. 발동 순간의 캐릭터 발밑을 중심으로 등각 타원(낙하 사정거리) 안에 유성이 떨어진다.
    /// 낙하 위치/시각은 별 비 이펙트(VFX_StarRain)와 같은 시드로 미리 계산해(ComputeImpacts), 이펙트의 별이 땅에 닿는
    /// 그 시각에 그 자리에서 피해를 준다. 이펙트는 월드에 고정되므로 낙하 범위도 캐릭터를 따라가지 않는다.
    /// </summary>
    private IEnumerator MeteorShowerRoutine(int _tier)
    {
        int version = meteorShowerVersion;
        bMeteorShowerActive = true;

        float damage = (3 == _tier) ? meteorShowerTier3Damage : (2 == _tier) ? meteorShowerTier2Damage : meteorShowerTier1Damage;
        float fallRange = (3 == _tier) ? meteorShowerTier3FallRange : (2 == _tier) ? meteorShowerTier2FallRange : meteorShowerTier1FallRange;
        float duration = (3 == _tier) ? meteorShowerTier3Duration : (2 == _tier) ? meteorShowerTier2Duration : meteorShowerTier1Duration;
        int requestedCount = (3 == _tier) ? meteorShowerTier3Count : (2 == _tier) ? meteorShowerTier2Count : meteorShowerTier1Count;

        // 낙하 수와 낙하 목록. 이펙트와 판정에 같은 원점/시드/수/지속시간/범위를 넘겨야 그림과 판정이 맞는다.
        int count = PresentationLayer.VFX.VFX_StarRain.ClampCount(requestedCount, duration);
        int seed = UnityEngine.Random.Range(1, int.MaxValue);
        Vector3 origin = null != character ? character.transform.position : Vector3.zero;
        int impactCount = PresentationLayer.VFX.VFX_StarRain.ComputeImpacts(origin, seed, count, duration, fallRange, meteorImpacts);
        System.Array.Clear(meteorImpactDone, 0, meteorImpactDone.Length);

        inDungeonVFXManager?.PlayStarRainVFX(origin, count, duration, fallRange, seed, _tier);
        // 발동 연출(캐릭터 발밑 섬광 -> 솟는 별)과 함께 세 소리를 겹쳐 울린다.
        Sound.Play(SoundID.SFXShootingStar1, origin);
        Sound.Play(SoundID.SFXShootingStar2, origin);
        Sound.Play(SoundID.SFXShootingStarChime, origin);
        MeteorShowerStartedEvent?.Invoke(duration);

        // 벌목 판정 루프(플레이어 공격 구간) 안에서 시작되므로 첫 유성은 다음 프레임부터 떨어뜨린다. 같은 호출 안에서
        // 바로 떨어뜨리면 유성에 쓰러진 나무가 플레이어 공격으로 벌목한 것으로 잡힌다(PlayerAttackDamageScope).
        // 이펙트도 재생한 프레임에는 시간을 더하지 않으므로, 다음 프레임부터 같은 시계로 센다.
        yield return null;

        float elapsed = Time.deltaTime;
        int processedCount = 0;

        while (processedCount < impactCount || elapsed < duration)
        {
            // 던전을 떠났으면(나무 정리) 다음 맵의 나무를 때리지 않고 끝낸다. 그때 bMeteorShowerActive는 정리 쪽이 끈다.
            if (version != meteorShowerVersion) yield break;

            for (int i = 0; i < impactCount; i++)
            {
                if (meteorImpactDone[i] || meteorImpacts[i].time > elapsed) continue;

                meteorImpactDone[i] = true;
                processedCount++;

                // 귀환 절차 중(경고창·탑승 연출)이나 쓰러진 뒤에는 피해를 주지 않는다. 시간은 그대로 흐른다(별똥별과 같은 규칙).
                if (bStarGazeSuspendedByGameEnd || character == null || character.bDead) continue;

                MeteorImpactEvent?.Invoke(meteorImpacts[i].position);
                ApplyMeteorImpactDamage(meteorImpacts[i].position, damage);
            }

            yield return null;
            elapsed += Time.deltaTime;
        }

        bMeteorShowerActive = false;
    }

    /// <summary>
    /// [새 게임+ 전용] 별빛 물결 유성우. 발동 순간의 화면을 기준으로 화면 밖에서 출발한 숲의 숨결 물결이 화면을 쓸고 지나가고,
    /// 유성이 그 앞머리를 따라 화면 전체에 떨어진다(NGPlusStarWave). 낙하 목록 하나를 이펙트와 판정이 같이 쓰고, 유성마다 착지 자리에서 피해를 준다.
    /// 시계·발동 연출·소리·판정 규칙(귀환 절차 중·쓰러진 뒤엔 피해 없음, 던전 정리 때 멈춤)은 일반 유성우와 같다.
    /// 유성이 모두 떨어지면 게이지가 다시 차기 시작하고, 물결은 화면을 다 지나갈 때까지 이어진다.
    /// </summary>
    private IEnumerator NGPlusMeteorShowerRoutine(int _tier)
    {
        int version = meteorShowerVersion;
        bMeteorShowerActive = true;

        float damage = (3 == _tier) ? meteorShowerTier3Damage : (2 == _tier) ? meteorShowerTier2Damage : meteorShowerTier1Damage;
        float duration = Mathf.Clamp((3 == _tier) ? ngPlusMeteorShowerTier3Duration : (2 == _tier) ? ngPlusMeteorShowerTier2Duration : ngPlusMeteorShowerTier1Duration,
            PresentationLayer.VFX.VFX_StarRain.MinDuration, PresentationLayer.VFX.VFX_StarRain.MaxDuration);
        int requestedCount = (3 == _tier) ? ngPlusMeteorShowerTier3Count : (2 == _tier) ? ngPlusMeteorShowerTier2Count : ngPlusMeteorShowerTier1Count;

        int seed = UnityEngine.Random.Range(1, int.MaxValue);
        Vector3 origin = null != character ? character.transform.position : Vector3.zero;
        int impactCount = NGPlusStarWave.BuildImpacts(origin, duration, requestedCount, seed, ngPlusMeteorWaveLook, meteorImpacts);
        System.Array.Clear(meteorImpactDone, 0, meteorImpactDone.Length);

        inDungeonVFXManager?.PlayStarRainWaveVFX(origin, meteorImpacts, impactCount, seed, _tier, NGPlusStarWave.WaveOrigin);
        int waveId = NGPlusStarWave.Begin(ngPlusMeteorWaveLook, ngPlusMeteorWaveGroundMaterial);
        Sound.Play(SoundID.SFXShootingStar1, origin);
        Sound.Play(SoundID.SFXShootingStar2, origin);
        Sound.Play(SoundID.SFXShootingStarChime, origin);
        MeteorShowerStartedEvent?.Invoke(duration);

        // 일반 유성우와 같은 이유로 첫 유성은 다음 프레임부터 떨어뜨리고, 이펙트와 같은 시계로 센다.
        yield return null;

        float elapsed = Time.deltaTime;
        int processedCount = 0;

        while (processedCount < impactCount || elapsed < duration)
        {
            // 던전을 떠났으면(나무 정리) 다음 맵의 나무를 때리지 않고 끝낸다. 물결과 bMeteorShowerActive는 정리 쪽이 끈다.
            if (version != meteorShowerVersion) yield break;

            NGPlusStarWave.Tick(waveId, elapsed);

            for (int i = 0; i < impactCount; i++)
            {
                if (meteorImpactDone[i] || meteorImpacts[i].time > elapsed) continue;

                meteorImpactDone[i] = true;
                processedCount++;

                if (bStarGazeSuspendedByGameEnd || character == null || character.bDead) continue;

                MeteorImpactEvent?.Invoke(meteorImpacts[i].position);
                ApplyMeteorImpactDamage(meteorImpacts[i].position, damage);
            }

            yield return null;
            elapsed += Time.deltaTime;
        }

        bMeteorShowerActive = false;

        // 물결 꼬리가 화면을 다 지나갈 때까지 이어 간다(판정은 끝났다).
        while (version == meteorShowerVersion && NGPlusStarWave.Tick(waveId, elapsed))
        {
            yield return null;
            elapsed += Time.deltaTime;
        }
    }

    // 유성 하나의 피해 판정. 착지 위치 기준 등각 타원 범위의 나무를 때린다(포자 대폭발과 같은 방식).
    private void ApplyMeteorImpactDamage(Vector3 _landingPos, float _damage)
    {
        if (CollisionSystem.Instance == null) return;

        float range = Mathf.Max(0f, meteorImpactRange);

        List<IStaticCollidable> scanResults = RentExplosionScanList();
        // 유성으로 쓰러지는 나무들의 타일맵 쓰기를 루프가 끝날 때 한 번에 반영한다(결과는 같다 - TreeTileWriteBatch 참고).
        TreeTileWriteBatch.Begin();
        try
        {
            CollisionSystem.Instance.GetCollidablesInRadius(_landingPos, range, treeLayerForExplosion.value, scanResults);

            float rangeSq = range * range;

            for (int i = 0; i < scanResults.Count; i++)
            {
                if (scanResults[i] is TreeObj tree && tree.bCanApplyDamage)
                {
                    Vector3 targetPos = tree.transform.position;
                    float dx = targetPos.x - _landingPos.x;
                    float dy = (targetPos.y - _landingPos.y) * 2f; // 등각 타원 보정
                    if (dx * dx + dy * dy > rangeSq) continue;

                    // 맞은 나무의 2스테이지 포자막·3스테이지 배리어를 먼저 걷어, 아래 같은 타격의 피해가 막에 흡수되거나 막히지 않고 체력에 들어가게 한다
                    // (별자리 발현 ApplyConstellationHit과 같은 순서). 막이 없는 나무(다른 숲)는 둘 다 아무 일도 하지 않는다.
                    // 포자막이 깨지면 타격으로 깨질 때와 같이 깨짐 연출과 포자 대폭발(해금 시)이 이어진다.
                    tree.BreakSporeShield();
                    tree.BreakBarrier(_landingPos);

                    // 진동은 이펙트와 함께 따로 붙인다(유성이 연달아 떨어져 매번 울리면 과하다).
                    tree.TakeDamage(_damage, false);
                }
            }
        }
        finally
        {
            TreeTileWriteBatch.End();
            ReturnExplosionScanList(scanResults);
        }
    }

    // 불씨를 하나 주울 때마다 지진 스택이 무작위(최소~최대, 둘 다 포함)로 오르고, 최대치에 닿으면 지진이 발동한다.
    // 불씨 관련 특성(획득량·효율 배율)은 곱하지 않는다. 넘친 몫은 버린다(발동하면 0부터 다시 찬다).
    // 가득 찼어도 쿨타임(quakeCooldown)이 남아 있으면 가득 찬 채로 기다렸다가 쿨타임이 끝나는 순간 발동한다(TickQuakeCooldown).
    // 지난 원정에서 가득 찬 채 넘어온 스택은 숲 방문 시작 때 쿨타임이 비어 있으므로, 이 숲의 첫 불씨에서 바로 발동한다.
    private void ChargeQuake()
    {
        int maxStack = GetQuakeMaxStack();
        // 쿨타임 대기로 이미 가득 찬 채였으면 게이지는 그대로라 HUD에 다시 보내지 않는다.
        bool bWasFull = maxStack <= quakeStack;
        quakeStack = Mathf.Min(maxStack, quakeStack + RollStackGain(quakeStackPerEmberMin, quakeStackPerEmberMax));

        if (quakeStack < maxStack)
        {
            QuakeChargeChangedEvent?.Invoke(quakeStack, maxStack);
            return;
        }

        if (false == bWasFull) QuakeChargeChangedEvent?.Invoke(maxStack, maxStack);

        // 귀환 경고창이 떠 있는 동안(bStarGazeSuspendedByGameEnd)은 아이템 획득이 꺼지지 않아 흡입 중이던 불씨가 도착할 수 있다.
        // 그때 바로 발동하면 경고창 뒤에서 물결이 돌고("예"면 충전이 통째로 사라짐, "아니오"면 막혀 있던 앞 구간 피해가 빠짐),
        // 쿨타임 대기와 똑같이 가득 찬 채 기다린다 - "아니오"로 풀리면 TickQuakeCooldown이 발동하고, "예"면 가득 찬 스택이
        // 저장돼 다음 숲의 첫 불씨에서 발동한다.
        // 입장 연출 중(캐릭터 활성화 전)에도 같은 방법으로 기다린다. 흡입 범위가 넓으면 시작 지점 둘레 불씨가 카메라가 내려오는 동안
        // 빨려 와 발동했는데, 그때 카메라가 캐릭터보다 위에 있어 III의 피해 범위가 위로 밀려 캐릭터 아래쪽 나무가 맞지 않았다.
        if (0f < quakeCooldownRemaining || false == bQuakeCharacterActivated || bStarGazeSuspendedByGameEnd || character == null || character.bDead)
        {
            bQuakeWaitingCooldown = true;
            return;
        }

        TriggerQuake(obsidianCharmTierThisRun);
    }

    // 쿨타임을 줄이고, 이번 숲 방문에서 스택이 가득 찬 채 기다리던 지진을 쿨타임이 끝나면 발동한다.
    // 귀환 절차 중(경고창·탑승 연출)이나 쓰러진 뒤에는 발동하지 않고 계속 기다린다(그때는 불씨를 주워 발동할 수도 없다).
    // 지난 원정에서 넘어온 가득 찬 스택(bQuakeWaitingCooldown 꺼짐)은 여기서 발동하지 않는다 - 숲 도착 연출 중에 터지지 않게
    // 다음 불씨를 기다린다(ChargeQuake).
    private void TickQuakeCooldown()
    {
        if (0f < quakeCooldownRemaining)
        {
            quakeCooldownRemaining -= Time.deltaTime;
            if (0f < quakeCooldownRemaining) return;
            quakeCooldownRemaining = 0f;
        }

        if (false == bQuakeWaitingCooldown || false == bQuakeCharacterActivated) return;
        if (0 >= obsidianCharmTierThisRun || quakeStack < GetQuakeMaxStack()) return;
        if (bStarGazeSuspendedByGameEnd || character == null || character.bDead) return;

        TriggerQuake(obsidianCharmTierThisRun);
    }

    // 지진 게이지가 가득 찼을 때 지진을 일으킨다. 게이지를 비우고 쿨타임을 시작한 뒤 캐릭터 자리에서 지진(바닥 물결 + 피해)을 시작한다.
    private void TriggerQuake(int _tier)
    {
        quakeStack = 0;
        bQuakeWaitingCooldown = false;
        quakeCooldownRemaining = Mathf.Max(0f, quakeCooldown);
        QuakeTriggeredEvent?.Invoke();
        StartCoroutine(QuakeRoutine(_tier));
    }

    // 숲 방문 시작. 스택은 지난 원정에서 이어 가고(발동 목표 범위로만 자른다), 쿨타임은 비워 첫 지진은 가득 차면 바로 발동한다.
    // 가득 찬 채 넘어온 스택은 자동 발동 대기 없이 다음 불씨를 기다린다. 지금 스택을 HUD에 알린다.
    private void BeginQuakeVisit()
    {
        quakeStack = Mathf.Clamp(quakeStack, 0, GetQuakeMaxStack());
        quakeCooldownRemaining = 0f;
        bQuakeWaitingCooldown = false;
        bQuakeCharacterActivated = false;
        QuakeChargeChangedEvent?.Invoke(quakeStack, GetQuakeMaxStack());
    }

    /// <summary>
    /// 숲에서 캐릭터가 움직일 수 있게 된 순간(InDungeonSystem의 ActivateCharacterSignal). 입장 연출 중에 가득 차 기다리던 지진은
    /// 다음 Update의 TickQuakeCooldown이 발동한다(카메라가 캐릭터 자리로 내려온 뒤라 III 피해 범위가 화면과 맞는다).
    /// </summary>
    public void NotifyCharacterActivatedForQuake()
    {
        bQuakeCharacterActivated = true;
    }

    // 지진이 발동하는 스택. 버프 HUD 숫자·게이지 기준이다.
    private int GetQuakeMaxStack()
    {
        return Mathf.Max(1, quakeMaxStack);
    }

    /// <summary>
    /// "흑요 부적" 효과인 지진. 발동 순간의 캐릭터 발밑에서 바닥 물결 연출(IEnvironmentProvider.PlayQuakeRipple)을 시작하고,
    /// 물결 앞머리가 나무에 닿는 순간 그 나무에 피해를 준다. 앞머리는 바닥 평면 거리(세로 차이를 두 배로 편 거리)로 일정하게
    /// 퍼지므로 진원에서 가까운 나무부터 차례로 맞는다. 진원은 캐릭터를 따라가지 않는다.
    /// III(나무) 피해 범위는 화면 전체다. 발동 순간의 카메라 중심에 기준 화면(1920×1080) 크기의 직사각형을 고정하고(해상도·화면비가 달라도 같다),
    /// 앞머리가 그 직사각형의 가장 먼 모서리에 닿으면 끝난다.
    /// I(씨앗) 피해 범위는 진원 둘레 등각 타원(바닥 평면 거리 quakeTier1Radius)이고, 연출도 그 타원 끝에서 멈춘다.
    /// </summary>
    private IEnumerator QuakeRoutine(int _tier)
    {
        if (null == environmentProvider) yield break;

        int version = quakeVersion;
        // 새 게임+면 과열 지진(맞은 나무 과열 화상, 푸른 불꽃 연출 - 연출 색은 EnvironmentSystem이 같은 판정으로 고른다),
        // 일반 모드면 용암빛으로 내고 화상은 없다(씨앗 지진은 틈 불길 없음 - HasQuakeCrackFlame, 용암 숲에서는 용암 분출).
        bool bOverheatQuake = NewGamePlusMode.IsActive;

        bool bScreenWide = 3 == _tier;
        float maxHpRatio = bScreenWide ? quakeTier3MaxHpRatio : quakeTier1MaxHpRatio;
        Vector3 origin = null != character ? character.transform.position : Vector3.zero;
        origin.z = 0f;

        Rect strikeRect;
        float range;
        if (bScreenWide)
        {
            Camera viewCamera = Camera.main;
            Vector2 viewCenter = null != viewCamera ? (Vector2)viewCamera.transform.position : (Vector2)origin;
            Vector2 viewHalf = CameraBoundsUtil.GetReferenceViewHalfExtents();
            strikeRect = new Rect(viewCenter - viewHalf, viewHalf * 2f);

            // 앞머리가 직사각형 전체를 쓸고 지나가는 거리 = 진원에서 가장 먼 모서리까지의 바닥 평면 거리.
            float farX = Mathf.Max(Mathf.Abs(strikeRect.xMin - origin.x), Mathf.Abs(strikeRect.xMax - origin.x));
            float farY = Mathf.Max(Mathf.Abs(strikeRect.yMin - origin.y), Mathf.Abs(strikeRect.yMax - origin.y)) * 2f;
            range = Mathf.Sqrt(farX * farX + farY * farY);
        }
        else
        {
            // 타원(가로 반지름 range, 세로 반지름 range/2)을 넉넉히 덮는 사각형. 판정은 타원(ApplyQuakeDamage의 바닥 평면 거리)으로만 갈린다.
            range = Mathf.Max(0.1f, quakeTier1Radius);
            const float rectMargin = 1f;
            strikeRect = new Rect(origin.x - range - rectMargin, origin.y - range * 0.5f - rectMargin, (range + rectMargin) * 2f, (range * 0.5f + rectMargin) * 2f);
        }

        // 연출(카메라 흔들림·진동 포함)을 못 내는 경우(화면에 바닥이 없는 등)에도 피해는 같은 속도로 준다.
        // 피해 범위를 넘겨 그 안이 크게 출렁이고 나무가 크게 떨게 한다(물결 앞머리와 피해가 같은 거리 공식).
        // III: 가장 먼 모서리 거리를 넘겨 화면 전체가 출렁인다. I: 물결·나무 떨림이 피해 범위 끝에서 멈춘다(범위 밖은 출렁이지 않는다).
        // 히트스톱은 III(나무)만 건다. 섬광 세기는 단계별 배율(quakeTier3FlashScale / quakeTier1FlashScale)로 낸다.
        environmentProvider.PlayQuakeRipple(origin, range, false == bScreenWide, bScreenWide, bScreenWide ? quakeTier3FlashScale : quakeTier1FlashScale, HasQuakeCrackFlame(_tier));
        float frontSpeed = environmentProvider.QuakeRippleFrontSpeed;

        // 연출은 몇 프레임 준비(복제층 옮겨 쓰기)하고 전조(약 0.35초 땅 떨림)를 거친 뒤에 퍼지기 시작한다. 피해도 그때까지 기다려 앞머리와 함께 간다.
        while (environmentProvider.IsQuakeRipplePreparing)
        {
            yield return null;
            if (version != quakeVersion) yield break;
        }

        // 불씨 줍기는 물체 처리 도중에 일어날 수 있어 첫 피해는 다음 프레임부터 준다. 물결도 게임 시간으로 퍼지므로 같은 시계로 센다.
        yield return null;

        float elapsed = Time.deltaTime;
        // 앞머리가 이미 지나간 거리. 이 안쪽 나무는 이미 맞았다(음수면 아직 아무도 안 맞았다).
        float reached = -1f;

        // [본편 씨앗 지진] 용암 숲(4스테이지)이면 앞머리가 지나가는 바닥 몇 곳에서 용암이 터져 오른다(연출만, 피해 없음).
        List<Vector3> eruptions = false == bScreenWide && false == bOverheatQuake && MapType.MagmaForest == currentMapType && null != inDungeonVFXManager
            ? PickQuakeEruptionPoints(origin, strikeRect, range)
            : null;
        int nextEruption = 0;

        while (reached < range)
        {
            // 던전을 떠났으면(나무 정리) 다음 맵의 나무를 때리지 않고 끝낸다.
            if (version != quakeVersion) yield break;

            float front = Mathf.Min(range, elapsed * frontSpeed);

            while (null != eruptions && nextEruption < eruptions.Count && eruptions[nextEruption].z <= front)
            {
                Vector3 ground = eruptions[nextEruption];
                ground.z = 0f;
                inDungeonVFXManager.PlayQuakeEruptionVFX(ground);
                nextEruption++;
            }

            // 귀환 절차 중(경고창·탑승 연출)이나 쓰러진 뒤에는 피해를 주지 않는다. 앞머리는 그대로 퍼진다(유성우와 같은 규칙).
            if (false == (bStarGazeSuspendedByGameEnd || character == null || character.bDead))
            {
                ApplyQuakeDamage(origin, reached, front, maxHpRatio, range, strikeRect, bOverheatQuake);
            }

            reached = front;
            yield return null;
            elapsed += Time.deltaTime;
        }
    }

    // 이 단계의 지진이 틈에서 솟는 불길을 쓰는지. 본편 씨앗 지진(I)만 쓰지 않는다.
    private static bool HasQuakeCrackFlame(int _tier) => 3 == _tier || NewGamePlusMode.IsActive;

    // [본편 씨앗 지진(I)] 용암 분출 개수와, 진원에서 이 바닥 평면 거리 안쪽은 고르지 않는 거리(캐릭터 발밑에서 터지지 않게).
    private const int QuakeEruptionCount = 12;
    private const float QuakeEruptionMinDistance = 2f;
    private const int QuakeEruptionTries = 4;
    // 지진 연출(분출 자리·쓰러진 나무 기울기) 전용 난수. 게임 판정이 쓰는 UnityEngine.Random 순서를 건드리지 않도록 따로 둔다.
    private static readonly System.Random quakeVisualRandom = new System.Random();

    // 분출 자리 정렬 비교(z 오름차순). 정렬마다 비교 객체를 새로 만들지 않도록 하나를 쓴다(같은 비교, 같은 정렬 알고리즘).
    private sealed class QuakeEruptionPointZComparer : IComparer<Vector3>
    {
        public int Compare(Vector3 _a, Vector3 _b) => _a.z.CompareTo(_b.z);
    }

    private static readonly QuakeEruptionPointZComparer QuakeEruptionPointComparer = new QuakeEruptionPointZComparer();

    // 피해 범위(_strikeRect 안, 진원에서 바닥 평면 거리 _maxDistance 이하) 안에서 분출 자리를 고른다.
    // x·y = 바닥 자리, z = 진원에서의 바닥 평면 거리(앞머리가 닿는 순서로 정렬).
    private static List<Vector3> PickQuakeEruptionPoints(Vector3 _origin, Rect _strikeRect, float _maxDistance)
    {
        List<Vector3> points = new List<Vector3>(QuakeEruptionCount);
        float minSq = QuakeEruptionMinDistance * QuakeEruptionMinDistance;
        float maxSq = _maxDistance * _maxDistance;

        for (int i = 0; i < QuakeEruptionCount; i++)
        {
            for (int t = 0; t < QuakeEruptionTries; t++)
            {
                float x = _strikeRect.xMin + (float)quakeVisualRandom.NextDouble() * _strikeRect.width;
                float y = _strikeRect.yMin + (float)quakeVisualRandom.NextDouble() * _strikeRect.height;
                float dx = x - _origin.x;
                float dy = (y - _origin.y) * 2f;
                float distSq = dx * dx + dy * dy;
                if (distSq < minSq || distSq > maxSq) continue;

                points.Add(new Vector3(x, y, Mathf.Sqrt(distSq)));
                break;
            }
        }

        points.Sort(QuakeEruptionPointComparer);
        return points;
    }

    // 지진 피해 탐색에서 나무 위치(transform)와 충돌 격자에 등록된 중심(위치 + 충돌 오프셋, 0.2 이하)의 차이로 넉넉히 잡은 값.
    private const float QuakeScanPositionSlack = 0.5f;

    // 진원 기준 등각 타원 띠(_inner 초과 ~ _outer 이하, 바닥 평면 거리) 가운데 _strikeRect(화면 전체 피해 범위) 안의 나무를 때린다.
    // _range는 앞머리가 가는 거리 전체(쓰러진 나무가 튀어 오르는 높이를 진원 거리로 정할 때만 쓴다).
    // 피해는 나무마다 맞는 순간의 최대 체력 × _maxHpRatio다. _bOverheatBurn(새 게임+ 과열 지진)이면 맞은 나무에 과열 화상도 건다.
    private void ApplyQuakeDamage(Vector3 _origin, float _inner, float _outer, float _maxHpRatio, float _range, Rect _strikeRect, bool _bOverheatBurn)
    {
        if (CollisionSystem.Instance == null || _outer <= _inner) return;

        List<IStaticCollidable> scanResults = RentExplosionScanList();
        // 이번 프레임에 쓰러지는 나무들의 타일맵 쓰기를 루프가 끝날 때 한 번에 반영한다(결과는 같다 - TreeTileWriteBatch 참고).
        TreeTileWriteBatch.Begin();
        try
        {
            // 이미 지나간 안쪽·띠 바깥·피해 범위 밖 셀은 아래 판정에서 모두 버려지므로 훑지 않는다(남는 나무와 순서는 같다).
            CollisionSystem.Instance.GetCollidablesInRadiusEllipseBand(_origin, _outer, treeLayerForExplosion.value, scanResults,
                _strikeRect, _origin, 2f, _inner, _outer, QuakeScanPositionSlack);

            float innerSq = _inner < 0f ? -1f : _inner * _inner;
            float outerSq = _outer * _outer;

            for (int i = 0; i < scanResults.Count; i++)
            {
                if (scanResults[i] is TreeObj tree && tree.bCanApplyDamage)
                {
                    Vector3 targetPos = tree.transform.position;
                    if (false == _strikeRect.Contains((Vector2)targetPos)) continue;

                    float dx = targetPos.x - _origin.x;
                    float dy = (targetPos.y - _origin.y) * 2f; // 등각 타원 보정
                    float distSq = dx * dx + dy * dy;
                    if (distSq <= innerSq || distSq > outerSq) continue;

                    // 이 타격으로 쓰러지면 진원에 가까울수록 높이, 진원 반대쪽으로 기울며 튀어 오른다(OnTreeDead - 연출만).
                    float distanceRatio = 0f < _range ? Mathf.Clamp01(Mathf.Sqrt(distSq) / _range) : 0f;
                    quakeStrikeLaunchHeight = Mathf.Lerp(QuakeLaunchHeightNear, QuakeLaunchHeightFar, distanceRatio);
                    float side = Mathf.Abs(dx) > 0.05f ? Mathf.Sign(dx) : (quakeVisualRandom.NextDouble() < 0.5 ? -1f : 1f);
                    quakeStrikeLaunchTilt = -side * Mathf.Lerp(QuakeLaunchTiltMin, QuakeLaunchTiltMax, (float)quakeVisualRandom.NextDouble());
                    bQuakeStrikeInProgress = true;

                    // 진동은 지진 연출이 한 번 낸다.
                    tree.TakeDamage(tree.health.GetMaxHealth() * _maxHpRatio, false);
                    bQuakeStrikeInProgress = false;
                    // [새 게임+] 과열 지진: 맞은 나무에 과열 화상(충격파·부메랑·드론과 같은 화상 - 방금 들어간 피해의 비율, 지금 과열 구간 값)을 건다.
                    // 이 타격으로 쓰러졌으면 ApplyOverheatBurn이 풀 반환·비활성 가드로 알아서 무시한다. 일반 모드 지진은 화상이 없다.
                    if (_bOverheatBurn) character.ApplyOverheatBurn(tree);
                    // 맞은 나무만 위로 한 번 튀어 보인다(물결 위 물체 연출).
                    environmentProvider?.NotifyQuakeStruck(tree.transform);
                }
            }
        }
        finally
        {
            bQuakeStrikeInProgress = false;
            TreeTileWriteBatch.End();
            ReturnExplosionScanList(scanResults);
        }
    }

    // 지진에 방금 쓰러진 나무를 공중으로 띄운다(ApplyQuakeDamage가 정한 높이·기울기). 못 띄우면 false.
    private bool TryLaunchQuakeTree(TreeObj _treeObj)
    {
        if (null == inDungeonVFXManager) return false;

        quakeTreeLaunch ??= new QuakeTreeLaunch(inDungeonVFXManager, transform);
        return quakeTreeLaunch.TryLaunch(_treeObj, quakeStrikeLaunchHeight, quakeStrikeLaunchTilt);
    }

    public void UnlockConstellationManifest(bool _boolean)
    {
        bConstellationManifestUnlocked = _boolean;

        // 이어하기 로드처럼 나무 스폰 뒤에 특성이 적용되는 경우에도 이미 등록된 점선이 즉시 반영되도록 여기서 바로 맞춘다.
        RefreshConstellationDottedLinesVisible();
    }

    // 별자리 점선 표시 여부를 IsConstellationManifestActive(3스테이지 맵 기본 또는 특성)에 맞춘다.
    private void RefreshConstellationDottedLinesVisible()
    {
        if (inDungeonVFXManager != null) inDungeonVFXManager.SetConstellationDottedLinesVisible(IsConstellationManifestActive);
    }

    public void IncreaseStarMarkDamage(float _amount)
    {
        starMarkDamageMultiplier = starMarkDamageAccum.Add(starMarkDamageMultiplier, _amount);
    }

    public void IncreaseBarrierPenetration(float _amount)
    {
        barrierPenetrationPercent = barrierPenetrationAccum.Add(barrierPenetrationPercent, _amount);
    }

    public void IncreaseConstellationDamage(float _amount)
    {
        constellationDamageMultiplier = constellationDamageAccum.Add(constellationDamageMultiplier, _amount);
    }

    public void IncreaseConstellationHitCount(float _amount)
    {
        constellationHitCount += Mathf.RoundToInt(_amount);
    }

    public void IncreaseManifestationBrandBonus(float _amount)
    {
        manifestationBrandBonusMultiplier = manifestationBrandBonusAccum.Add(manifestationBrandBonusMultiplier, _amount);
    }

    // 별길 걸음 - 별 표식 나무 벌목 시 Stage3TreeGenerationStrategySO가 호출
    public void TriggerStarPathSpeedBoost()
    {
        character?.statComponent?.ActivateStarPathSpeedBoost();
    }

    // 별자리 점선 이음선 등록 - Stage3TreeGenerationStrategySO가 별자리 그룹 스폰을 마칠 때 호출.
    // 점선 표시 여부는 IsConstellationManifestActive를 따른다(3스테이지는 항상 보임). 숨겨져 있을 때도 등록은 해 두어,
    // 나중에 보이게 될 때 곧바로 그려지게 한다.
    public void RegisterConstellationDottedLine(int _groupId, List<Vector3> _starPositions)
    {
        inDungeonVFXManager?.RegisterConstellationDottedLine(_groupId, _starPositions);
    }

    // 별자리 발현 - 그룹의 모든 별 표식 나무가 벌목되면 Stage3TreeGenerationStrategySO가 호출.
    // _clusterTrees/_clusterRootPositions는 이 별자리 군집의 나무 전체와 스폰 밑동 좌표(같은 순서, 없으면 null)로,
    // 발현 폭발은 이 군집의 나무 전체와 폭발 범위 안의 나무에 배리어 깨기·피해·낙인을 준다.
    public void TriggerConstellationManifestation(int _groupId, List<Vector3> _starPositions, List<TreeObj> _clusterTrees, List<Vector3> _clusterRootPositions)
    {
        // 특성 없이 그룹을 전부 벤 경우 등 - 발현(레이저)은 없으므로 점선 기록을 거둔다.
        // (발현되는 경우 점선은 별이 모두 사라진 뒤 레이저가 같은 외곽선을 그릴 때 거둔다)
        // 그룹 도중 특성이 해제됐다면 이미 나와 있던 별이 있을 수 있으므로, 별 사라짐 연출은 그대로 돌려
        // 바닥에 영원히 남지 않게 한다. 발현 대기 목록에 넣지 않았으니 연출이 끝나도 레이저는 나가지 않는다.
        if (!IsConstellationManifestActive || _starPositions == null || _starPositions.Count < 2)
        {
            inDungeonVFXManager.RemoveConstellationDottedLine(_groupId);
            inDungeonVFXManager.BeginConstellationGroundMarkManifest(_groupId);
            return;
        }

        // 광선 자체의 데미지가 같은 그룹의 다른 별 표식 나무를 맞혀 이 발현을 재귀적으로 다시 트리거하는 것을
        // 막는다. _starPositions(그룹별로 항상 같은 List 인스턴스)를 키로 재진입만 막아서, 같은 그룹의 자기
        // 재트리거는 막되 서로 다른 그룹은 동시에 진행되게 둔다.
        if (activeConstellationGroups.Contains(_starPositions)) return;
        activeConstellationGroups.Add(_starPositions);

        pendingConstellationStarPositions[_groupId] = _starPositions;

        if (_clusterTrees != null && _clusterRootPositions != null && _clusterTrees.Count == _clusterRootPositions.Count)
        {
            pendingConstellationClusters[_groupId] = new ConstellationCluster { trees = _clusterTrees, rootPositions = _clusterRootPositions };
        }
        else
        {
            pendingConstellationClusters.Remove(_groupId);
        }

        // 그룹의 별이 전부 땅에 안착하면 -> 전부 회전하며 작아지고 -> 모두 사라진 뒤에야 InDungeonVFXManager가
        // ConstellationManifestReadyEvent를 보낸다. 별자리 VFX(레이저)는 그때 OnConstellationManifestReady에서 시작한다.
        inDungeonVFXManager.BeginConstellationGroundMarkManifest(_groupId);
    }

    // 그룹의 별 사라짐 연출이 전부 끝났을 때 InDungeonVFXManager가 호출한다 - 비로소 별자리 VFX를 시작한다.
    private void OnConstellationManifestReady(int _groupId)
    {
        if (!pendingConstellationStarPositions.TryGetValue(_groupId, out List<Vector3> _starPositions)) return;
        pendingConstellationStarPositions.Remove(_groupId);

        pendingConstellationClusters.TryGetValue(_groupId, out ConstellationCluster cluster);
        pendingConstellationClusters.Remove(_groupId);

        // 이제 레이저가 같은 외곽선을 그리므로 점선을 거둔다.
        inDungeonVFXManager.RemoveConstellationDottedLine(_groupId);

        // 레이저 외곽선용 경로. 레이저는 받은 좌표를 내부에서 꼬임 풀기(UntanglePoints)로 한 번 더 정돈하므로
        // 여기서는 각도 순 정렬만 한다.
        List<Vector3> path = BuildSimplePolygonPath(_starPositions);

        float damage = BaseConstellationDamage * Mathf.Max(0f, constellationDamageMultiplier);
        int hitCount = Mathf.Max(1, constellationHitCount);

        // 별자리 중심 - 별 좌표의 평균. 폭발 판정, 노바 마법진, 발현음이 모두 이 점을 쓴다.
        // 별 좌표는 나무 윗부분(topRoot) 기준이지만, 판정이 나무마다 밑동과 윗부분을 둘 다 보므로 윗부분끼리 일관되게 맞는다.
        Vector3 constellationCenter = Vector3.zero;
        for (int i = 0; i < path.Count; i++) constellationCenter += path[i];
        constellationCenter /= path.Count;

        // 발현음과 마법진 + 별 폭발 연출(노바)은 잔상마다 ConstellationManifestRoutine이 폭발과 함께 재생한다.
        float blastRadius = CurrentConstellationBlastRadius;

        StartCoroutine(ConstellationManifestRoutine(_starPositions, path, constellationCenter, blastRadius, damage, hitCount, cluster));

        ConstellationManifestedEvent?.Invoke();
    }

    // 중심점(centroid) 기준 각도 순으로 정렬해서 폐곡선을 만든다. 최근접 이웃(greedy) 방식과 달리,
    // 각도가 단조 증가하는 순서로만 변을 이으면 두 변이 서로 교차할 수 없다는 성질이 수학적으로
    // 보장되므로 - 어떤 별 배치에서도 항상 자기교차 없는 단순 다각형(simple polygon)이 나온다.
    // 최단 경로는 아닐 수 있지만, 별자리 그룹이 2~5개뿐이라 비용도 무시할 만하고 꼬임 방지가 우선이다.
    //
    // 반환값은 고유한 N개의 꼭짓점만 담는다 - 시작점을 끝에 다시 붙이지 않는다. ConstellationPixelLaser.PlayLaser가
    // isClosedLoop일 때 (i + 1) % N으로 스스로 닫기 때문에, 중복 좌표를 넘기면 길이 0인 변이 생겨 빔이 깨진다.
    private List<Vector3> BuildSimplePolygonPath(List<Vector3> _points)
    {
        List<Vector3> sorted = new List<Vector3>(_points);

        Vector3 centroid = Vector3.zero;
        for (int i = 0; i < sorted.Count; i++) centroid += sorted[i];
        centroid /= sorted.Count;

        // 등각 투영 보정 - 기존 최근접 판정과 동일하게 Y축을 2배로 보정해서, 화면상 배치와 일관된
        // 순서로 각도를 계산한다.
        sorted.Sort((a, b) =>
        {
            float angleA = Mathf.Atan2((a.y - centroid.y) * 2f, a.x - centroid.x);
            float angleB = Mathf.Atan2((b.y - centroid.y) * 2f, b.x - centroid.x);
            return angleA.CompareTo(angleB);
        });

        return sorted;
    }

    // 별자리 잔상(hitCount)만큼 인터벌을 두고 레이저 연출, 노바 마법진, 폭발을 함께 반복한다. 데미지는 레이저 선이 아니라
    // 별자리 중심의 바닥 타원 폭발(ConstellationBlastRoutine)이 준다. 레이저는 외곽선을 그리는 연출만 한다.
    // 잔상의 모든 폭발과 노바는 발현 시점의 반지름(_blastRadius)을 쓴다. 피격 대상은 군집 나무 전체(_cluster)와
    // 그 반지름 범위 안의 나무이며, 잔상마다 다시 맞는다.
    private IEnumerator ConstellationManifestRoutine(List<Vector3> _groupKey, List<Vector3> _path, Vector3 _center, float _blastRadius, float _damagePerHit, int _hitCount, ConstellationCluster _cluster)
    {
        int version = constellationManifestVersion;

        try
        {
            for (int hit = 0; hit < _hitCount; hit++)
            {
                // 발현음은 별자리 중심에서 잔상마다 울린다(긴 소리라 앞 잔상의 소리와 겹친다).
                Sound.Play(SoundID.StarExplosion, _center);

                // 노바를 레이저보다 먼저 꺼내 첫 발현의 재생 순서(같은 소팅 순서끼리의 앞뒤)를 예전과 같게 둔다.
                inDungeonVFXManager.PlayConstellationNovaVFX(_center, _blastRadius);
                FireConstellationLaser(_path);
                StartCoroutine(ConstellationBlastRoutine(_center, _blastRadius, _damagePerHit, _cluster));

                if (hit < _hitCount - 1)
                {
                    yield return constellationHitWait;

                    // 기다리는 사이 던전을 나갔다면(ClearTrees) 이전 런의 발현을 이어서 쏘지 않는다.
                    if (version != constellationManifestVersion) yield break;
                }
            }
        }
        finally
        {
            activeConstellationGroups.Remove(_groupKey);
        }
    }

    private void FireConstellationLaser(List<Vector3> _path)
    {
        PresentationLayer.VFX.ConstellationPixelLaser laser = null != constellationLaserCreator ? constellationLaserCreator.Get() : null;
        if (null == laser) return;

        // 반환 이벤트는 풀 인스턴스당 한 번만 구독한다.
        if (subscribedConstellationLasers.Add(laser))
        {
            laser.ReturnToPoolEvent += OnConstellationLaserReturned;
        }

        activeConstellationLasers.Add(laser);
        laser.PlayLaser(_path, true);
    }

    // 레이저가 연출(비행 -> 서스테인 -> 페이드아웃)을 마치거나 강제 회수되어 풀로 반환될 때 호출된다.
    private void OnConstellationLaserReturned(PresentationLayer.VFX.ConstellationPixelLaser _laser)
    {
        activeConstellationLasers.Remove(_laser);
    }

    // 풀이 maxSize를 넘은 레이저를 파괴할 때 호출된다(ReturnToPoolEvent 안에서 풀러가 Release할 때). 같은
    // 이벤트에 걸린 OnConstellationLaserReturned는 이 뒤에 이어서 정상 실행되므로, 여기서는 구독 기록만 지운다.
    private void OnConstellationLaserDestroyed(PresentationLayer.VFX.ConstellationPixelLaser _laser)
    {
        subscribedConstellationLasers.Remove(_laser);
        _laser.ReturnToPoolEvent -= OnConstellationLaserReturned;
    }

    // 별자리 폭발 판정 - 노바 충격파가 퍼지는 대로 군집 나무 전체(_cluster)와 타원 범위 안의 나무를 중심에서 바깥 순서로 때린다.
    // 폭발 시점에 나무마다 파동 선두가 닿는 시각을 계산해 두고, 시간이 흐르는 대로 순서대로 적용한다.
    private IEnumerator ConstellationBlastRoutine(Vector3 _center, float _radius, float _damage, ConstellationCluster _cluster)
    {
        int version = constellationManifestVersion;
        List<ConstellationHit> hits = 0 < spareConstellationHitLists.Count
            ? spareConstellationHitLists.Pop()
            : new List<ConstellationHit>(32);

        try
        {
            // 군집 나무 전체 + 타원 범위 안의 나머지 나무(군집에 이미 든 나무는 한 번만). 둘을 모은 뒤 맞는 시각 순으로 정렬한다.
            CollectConstellationClusterHits(_center, _radius, _cluster, hits);
            CollectConstellationBlastHits(_center, _radius, hits);
            hits.Sort(ConstellationHitTimeComparer);

            float elapsed = 0f;
            int next = 0;
            int lastHitSoundSlot = -1;
            while (true)
            {
                while (next < hits.Count && hits[next].hitTime <= elapsed)
                {
                    // 칸은 파동이 닿는 시각(hitTime) 기준이라 프레임 길이와 상관없이 같은 나무가 소리를 낸다.
                    int slot = Mathf.FloorToInt(hits[next].hitTime / ConstellationHitSoundSlot);
                    bool bPlayHitSound = slot != lastHitSoundSlot;
                    if (ApplyConstellationHit(hits[next], _damage, _center, bPlayHitSound) && bPlayHitSound)
                    {
                        lastHitSoundSlot = slot;
                    }
                    next++;
                }

                if (next >= hits.Count) yield break;

                yield return null;

                // 폭발 도중 던전을 나갔다면(ClearTrees) 이전 런의 나무를 계속 때리지 않는다.
                if (version != constellationManifestVersion) yield break;

                elapsed += Time.deltaTime;
            }
        }
        finally
        {
            hits.Clear();
            spareConstellationHitLists.Push(hits);
        }
    }

    // 별자리 중심의 바닥 타원(가로 반지름 _radius, 세로는 GroundSquashY배) 안에 드는 나무를 모아, 노바 충격파
    // 선두가 그 나무에 닿는 시각과 함께 _hits 뒤에 붙인다. 거리는 노바 마법진과 같은 비율의 바닥 거리
    // (VFX_ConstellationNova.GetGroundDistance)로 잰다. 나무는 밑동과 윗부분 중 중심에 더 가까운 쪽 기준이다(레이저 판정과 같은 정책).
    // _hits에 이미 든 나무(군집 타격)는 다시 넣지 않는다. 정렬은 호출부가 한다.
    private void CollectConstellationBlastHits(Vector3 _center, float _radius, List<ConstellationHit> _hits)
    {
        if (CollisionSystem.Instance == null || _radius <= 0f) return;

        int existingCount = _hits.Count;

        // 광역 조회는 원이므로, 타원(가로 반지름 R, 세로는 그보다 작음)을 감싸는 반경 R에 윗부분 여유를 더해 후보만 모은다.
        constellationScanBuffer.Clear();
        CollisionSystem.Instance.GetCollidablesInRadius(_center, _radius + ConstellationBlastScanMargin, treeLayerForExplosion.value, constellationScanBuffer);

        float invRadius = 1f / _radius;

        for (int i = 0; i < constellationScanBuffer.Count; i++)
        {
            if (!(constellationScanBuffer[i] is TreeObj tree) || !tree.bCanApplyDamage) continue;

            Vector3 rootPos = tree.transform.position;
            Vector3 topPos = tree.treeVisualComponent != null ? tree.treeVisualComponent.GetTopRootPosition() : rootPos;

            float normalizedDistance = Mathf.Min(
                PresentationLayer.VFX.VFX_ConstellationNova.GetGroundDistance(rootPos, _center),
                PresentationLayer.VFX.VFX_ConstellationNova.GetGroundDistance(topPos, _center)) * invRadius;

            if (normalizedDistance > 1f) continue;

            bool bAlreadyListed = false;
            for (int h = 0; h < existingCount; h++)
            {
                if (_hits[h].tree == tree)
                {
                    bAlreadyListed = true;
                    break;
                }
            }
            if (bAlreadyListed) continue;

            _hits.Add(new ConstellationHit
            {
                tree = tree,
                rootPos = rootPos,
                hitTime = PresentationLayer.VFX.VFX_ConstellationNova.EvaluateShockArrivalTime(normalizedDistance)
            });
        }
    }

    // 발현한 별자리의 군집 나무 전체를 타격 목록으로 채운다(배리어 깨기·피해·낙인 모두). 범위 판정은 하지 않는다.
    // 맞는 시각은 범위 판정과 같은 바닥 거리로 잰 파동 도착 시각이며, 타원 밖의 나무는 파동이 끝에 닿는 시각(정규화 거리 1)에 맞는다.
    // 사라졌거나 다른 자리로 재사용된 나무는 넣지 않는다. 군집 목록이 없으면 아무것도 넣지 않는다. 정렬은 호출부가 한다.
    private void CollectConstellationClusterHits(Vector3 _center, float _radius, ConstellationCluster _cluster, List<ConstellationHit> _hits)
    {
        List<TreeObj> trees = _cluster.trees;
        List<Vector3> rootPositions = _cluster.rootPositions;
        if (trees == null || rootPositions == null || trees.Count != rootPositions.Count) return;

        float invRadius = _radius > 0f ? 1f / _radius : 0f;

        for (int i = 0; i < trees.Count; i++)
        {
            TreeObj tree = trees[i];
            if (tree == null || tree.IsPooled || !tree.bCanApplyDamage) continue;

            Vector3 rootPos = rootPositions[i];
            if ((tree.transform.position - rootPos).sqrMagnitude > 0.0001f) continue;

            float normalizedDistance = 1f;
            if (invRadius > 0f)
            {
                Vector3 topPos = tree.treeVisualComponent != null ? tree.treeVisualComponent.GetTopRootPosition() : rootPos;
                normalizedDistance = Mathf.Min(1f, Mathf.Min(
                    PresentationLayer.VFX.VFX_ConstellationNova.GetGroundDistance(rootPos, _center),
                    PresentationLayer.VFX.VFX_ConstellationNova.GetGroundDistance(topPos, _center)) * invRadius);
            }

            _hits.Add(new ConstellationHit
            {
                tree = tree,
                rootPos = rootPos,
                hitTime = PresentationLayer.VFX.VFX_ConstellationNova.EvaluateShockArrivalTime(normalizedDistance)
            });
        }
    }

    // 나무를 실제로 때렸으면 true(건너뛴 나무는 false - 그 칸의 타격음을 다음 나무가 이어받는다).
    // _bPlayHitSound가 false면 도끼 타격음(Tree_Hit/Pitch_Hit 등) 없이 맞는다(ConstellationHitSoundSlot 참고).
    private bool ApplyConstellationHit(ConstellationHit _hit, float _damage, Vector3 _center, bool _bPlayHitSound)
    {
        TreeObj tree = _hit.tree;
        if (tree == null || tree.IsPooled || !tree.bCanApplyDamage) return false;

        // 계산 이후 다른 원인으로 죽어 풀로 돌아갔다가 다른 자리에 재사용된 나무는 건너뛴다.
        // (풀에 들어간 채 아직 재사용되지 않은 나무는 위치가 그대로라 이 검사를 통과하므로 위의 IsPooled로 거른다)
        if ((tree.transform.position - _hit.rootPos).sqrMagnitude > 0.0001f) return false;

        // 한 그루의 타격이 연쇄(사망 처리, 다른 그룹 발현 등) 중 예외로 실패해도 폭발의 나머지 나무는 계속 맞힌다.
        try
        {
            // 3스테이지 배리어 - 발현 폭발은 배리어를 먼저 깨고, 같은 타격의 피해와 낙인도 그대로 들어간다.
            // 배리어를 먼저 꺼 두어야 아래 TakeDamage가 배리어 감소율에 막히지 않는다.
            tree.BreakBarrier(_center);

            if (_bPlayHitSound) tree.TakeDamage(_damage);
            else tree.TakeDamageWithoutHitSound(_damage);

            // 죽지 않고 살아남은 나무에만 낙인을 적용한다. TakeDamage로 나무가 죽으면 같은 프레임 안에서
            // 풀로 반환되고 ResetTree()가 bDead를 다시 false로 되돌리므로, bDead로는 사망을 판별할 수 없다.
            // bDead로 거르면 방금 죽어 풀에 들어간 나무에 낙인이 찍혀, 풀에서 재사용된 나무에 낙인과 별이 따라간다.
            if (manifestationBrandBonusMultiplier > 0f && !tree.IsPooled)
            {
                tree.health.ApplyDamageBrand(1f + manifestationBrandBonusMultiplier);
                StartManifestationBrandVfx(tree);
            }

            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("[InDungeonObjectManager] 별자리 폭발 타격 처리 중 예외가 발생했습니다. 나머지 타격은 계속 진행합니다.");
            Debug.LogException(e);
            return false;
        }
    }

    // 나무에 발현 낙인이 처음 찍히는 순간 각인 VFX(VFX_BrandStamp)를 한 번 재생하고, 낙인이 유지되는 동안 나무를
    // 감싸고 도는 별(VFX_BrandStarWrap)을 띄운다. 이미 낙인 연출 중인 나무(별자리 잔상 등으로 다시 맞은 경우)는 무시한다.
    // 별은 나무가 풀로 돌아갈 때(= 낙인이 풀릴 때) OnReleaseTree에서 걷으므로 매 프레임 낙인 상태를 확인할 필요가 없다.
    // Stage3TreeGenerationStrategySO 등 외부에서도(테스트용 강제 낙인 등) 재사용할 수 있도록 public으로 둔다.
    public void StartManifestationBrandVfx(TreeObj _tree)
    {
        if (_tree == null || _tree.IsPooled || _tree.treeVisualComponent == null) return;
        if (manifestationBrandWraps.ContainsKey(_tree)) return;

        inDungeonVFXManager.PlayManifestationBrandStampVFX(_tree.treeVisualComponent);

        // 풀/프리팹이 없을 때만 null - 그 경우에도 낙인은 그대로 걸리고 별만 생략된다.
        manifestationBrandWraps[_tree] = inDungeonVFXManager.BeginBrandStarWrap(_tree.treeVisualComponent);
    }

    // 광선은 두 지점을 잇는 고정 폭 캡슐 형태라, 원형 AoE(ShockWave 등)와 달리 등각 보정이 필요 없다.
    // 보정을 넣으면 오히려 광선 방향에 따라 두께가 달라지는 문제가 생긴다.
    private static float DistancePointToSegment(Vector3 _point, Vector3 _segA, Vector3 _segB)
    {
        Vector3 ab = _segB - _segA;
        float abLenSq = ab.sqrMagnitude;

        if (abLenSq < 0.0001f) return Vector3.Distance(_point, _segA);

        float t = Mathf.Clamp01(Vector3.Dot(_point - _segA, ab) / abLenSq);
        Vector3 projection = _segA + ab * t;
        return Vector3.Distance(_point, projection);
    }

    public void UnlockStarGaze(bool _boolean)
    {
        bStarGazeUnlocked = _boolean;
    }

    /// <summary>
    /// 스킬이 특정 등급의 스폰 확률을 퍼센트(0~100) 단위로 가산한다.
    /// 등급끼리 서로 경쟁하지 않고 각자 Normal의 몫에서 자기 지분을 떼어오므로,
    /// 어떤 순서로 어떤 등급을 찍든 항상 그만큼 확률이 오른다.
    /// </summary>
    /// <summary>
    /// 새 게임+일 때 나무 등급 시작 확률·등급 배율을 전용 데이터의 사본으로 바꾼다(한 번만). 일반 모드는 아무것도 하지 않는다.
    /// </summary>
    private void ApplyNewGamePlusBalance()
    {
        if (true == bNewGamePlusBalanceApplied) return;
        bNewGamePlusBalanceApplied = true;
        if (false == NewGamePlusMode.IsActive || null == ngPlusTreeBalanceData) return;

        if (null != ngPlusTreeBalanceData.treeGradeProbs) treeGradeProbs = new List<TreeGradeProb>(ngPlusTreeBalanceData.treeGradeProbs);
        if (null != ngPlusTreeBalanceData.treeGradeStatMultiplierDatas) treeGradeStatMultiplierDatas = new List<TreeGradeStatMultiplierData>(ngPlusTreeBalanceData.treeGradeStatMultiplierDatas);
    }

    public void IncreaseTreeGradeProb(TreeGrade _grade, float _amount)
    {
        // Normal 이하는 나머지 확률로 자동 계산되는 몫이라 직접 올릴 대상이 아니다.
        if (_grade <= TreeGrade.Normal) return;

        // 새 게임+ 시작 확률로 먼저 바꿔 둔다(Initialize보다 특성이 먼저 와도 특성 몫이 사라지지 않게).
        ApplyNewGamePlusBalance();

        // 데모에서는 이 호출이 곧 "황금 나무 확률" 특성을 찍었다는 신호다(데모 어빌리티 트리에서
        // Fascinating 확률을 올리는 노드는 GoldTreeChance 하나뿐이다).
        TryArmGoldTreePity(_grade, _amount);

        if (treeGradeProbs == null) treeGradeProbs = new List<TreeGradeProb>();

        for (int i = 0; i < treeGradeProbs.Count; i++)
        {
            if (treeGradeProbs[i].grade != _grade) continue;

            // Undo(-amount)로 음수가 되면 누적 판정이 깨지므로 0 아래로는 내려가지 않게 막는다.
            TreeGradeProb probData = treeGradeProbs[i];
            probData.probability = Mathf.Max(0f, probData.probability + _amount);
            treeGradeProbs[i] = probData;
            return;
        }

        // 인스펙터에 해당 등급 항목이 없으면 스킬이 조용히 무효가 되므로 여기서 만들어 준다.
        treeGradeProbs.Add(new TreeGradeProb(_grade, Mathf.Max(0f, _amount)));
    }

    private IEnumerator StarGazeRoutine()
    {
        while (true)
        {
            yield return new WaitForSeconds(StarGazeInterval);

            if (!bStarGazeUnlocked) continue;
            if (bStarGazeSuspendedByGameEnd) continue;
            if (character == null) continue;

            // 탈진 사망은 차량 탑승(GameEnd)을 거치지 않아 위 플래그가 서지 않는다.
            // 사망 연출과 그 뒤 결과창이 떠 있는 동안에도 별똥별이 떨어지면 안 되므로 함께 막는다.
            if (character.bDead) continue;

            TreeObj nearest = FindNearestTreeInScreenEllipse();
            if (nearest == null) continue;

            Vector3 landingPos = nearest.transform.position;
            int explosionSortingOrder = nearest.treeVisualComponent != null
                ? nearest.treeVisualComponent.GetTopHighlightSortingOrder() + 1
                : 0;

            inDungeonVFXManager.PlayShootingStarVFX(landingPos, explosionSortingOrder, () =>
            {
                inDungeonVFXManager.PlayStarImpactExplosionVFX(landingPos, explosionSortingOrder);
                ApplyStarImpactDamage(landingPos);
                CameraMoveController.Instance?.ShakeCamera(9f, 0.45f);
            });
        }
    }

    // "타원 범위로(화면 전체) 나무가 있다면, 가장 가까운 나무로 별똥별이 떨어진다" -
    // 화면(카메라 타원) 경계 안에 있는 나무들 중에서만 등각 거리 기준 최근접 나무를 찾는다.
    private TreeObj FindNearestTreeInScreenEllipse()
    {
        Vector3 charPos = character.transform.position;
        TreeObj nearest = null;
        float nearestIsoSqr = float.MaxValue;

        for (int i = 0; i < activeTrees.Count; i++)
        {
            TreeObj tree = activeTrees[i];
            if (tree == null || tree.bDead || !tree.bCanApplyDamage) continue;

            Vector3 treePos = tree.transform.position;

            float dx = treePos.x - charPos.x;
            float dy = (treePos.y - charPos.y) * 2f; // 등각 보정
            float isoSqr = dx * dx + dy * dy;

            // 지금까지의 최근접보다 가깝지 않으면 아래 화면 범위 검사를 통과해도 뽑히지 않으므로 먼저 거른다.
            // 화면 범위 검사(카메라 조회가 섞인 GetMaxDistanceToEdge)와 거리 검사는 후보를 빼기만 하고 부작용이
            // 없으므로, 순서를 바꿔도 뽑히는 나무는 같다(같은 순회 순서, 같은 엄격한 < 비교).
            if (!(isoSqr < nearestIsoSqr)) continue;

            Vector3 dirToTree = treePos - charPos;
            float actualDist = dirToTree.magnitude;
            if (actualDist < 0.001f) continue;

            float maxDist = CameraBoundsUtil.GetMaxDistanceToEdge(dirToTree, 0f, 1f);
            if (maxDist <= 0.1f || actualDist > maxDist) continue; // 화면 타원 범위 밖

            nearestIsoSqr = isoSqr;
            nearest = tree;
        }

        return nearest;
    }

    private void ApplyStarImpactDamage(Vector3 _landingPos)
    {
        if (CollisionSystem.Instance == null) return;

        List<IStaticCollidable> scanResults = RentExplosionScanList();
        // 낙하 충격으로 쓰러지는 나무들의 타일맵 쓰기를 루프가 끝날 때 한 번에 반영한다(결과는 같다 - TreeTileWriteBatch 참고).
        TreeTileWriteBatch.Begin();
        try
        {
            CollisionSystem.Instance.GetCollidablesInRadius(_landingPos, StarGazeImpactRange, treeLayerForExplosion.value, scanResults);

            float rangeSq = StarGazeImpactRange * StarGazeImpactRange;

            for (int i = 0; i < scanResults.Count; i++)
            {
                if (scanResults[i] is TreeObj tree && tree.bCanApplyDamage)
                {
                    Vector3 targetPos = tree.transform.position;
                    float dx = targetPos.x - _landingPos.x;
                    float dy = (targetPos.y - _landingPos.y) * 2f; // 등각 타원 보정
                    float isoDistSq = dx * dx + dy * dy;

                    if (isoDistSq <= rangeSq)
                    {
                        tree.TakeDamage(StarGazeDamage);
                    }
                }
            }
        }
        finally
        {
            TreeTileWriteBatch.End();
            ReturnExplosionScanList(scanResults);
        }
    }

    // 수리 관련 스킬 값 보관용.
    //
    // offroadVehicle은 던전에 처음 들어가 ReadyPortal()이 돌 때야 생성되는데, 스킬 적용/재적용은
    // 그보다 훨씬 이른 타운 진입 시점에 일어난다(BootStrap.SetupScene -> GameInstaller.LoadGame ->
    // SaveManager.LoadGameData -> SkillManager.LoadSaveData가 레벨 1~N의 커맨드를 전부 재발행).
    // 그 시점의 차량은 항상 null이라, 예전엔 아래 두 메서드가 조용히 값을 버렸다 - 이어하기를 할
    // 때마다 수리 상자/수리량 스킬이 통째로 사라졌고, 세션 첫 던전 진입 전에 텐트에서 찍은 수리
    // 스킬도 마찬가지로 유실됐다. 여기에 보관해뒀다가 차량이 만들어지는 즉시 밀어넣는다.
    //
    // 각 값의 누적 방식은 OffroadVehicleObj 쪽 구현과 정확히 같게 맞춘다
    // (모루 해금은 대입, 초당 수리량 보너스는 누적). 그래야 보관해뒀다 미는 것과
    // 곧바로 미는 것의 결과가 항상 동일하다.
    private bool bRepairBoxUnlockAssigned;
    private bool bPendingRepairBoxUnlocked;
    private float pendingRepairRatePercentTotal;

    public void SetRepairBoxUnlocked(bool _bUnlocked)
    {
        bRepairBoxUnlockAssigned = true;
        bPendingRepairBoxUnlocked = _bUnlocked;

        if (offroadVehicle != null)
        {
            offroadVehicle.SetRepairBoxUnlocked(_bUnlocked);
        }
    }

    public void IncreaseRepairRatePercent(float _amount)
    {
        pendingRepairRatePercentTotal += _amount;

        if (offroadVehicle != null)
        {
            offroadVehicle.IncreaseRepairRatePercent(_amount);
        }
    }

    /// <summary>
    /// 차량이 막 생성된 직후 한 번만 호출한다. 그 전까지 쌓아둔 수리 스킬 값을 차량에 반영한다.
    /// 반드시 ResetObject()(내부에서 ResetRepairBox()가 모루 해금/초당 수리량 보너스를 읽는다)보다
    /// 먼저 호출되어야 하고, 생성 시점에만 호출해야 이후의 직접 호출과 이중 적용되지 않는다.
    /// </summary>
    private void ApplyPendingRepairSkillsToVehicle()
    {
        if (offroadVehicle == null) return;

        // 스킬이 한 번도 값을 정한 적 없으면 건드리지 않는다(프리팹 기본값을 덮어쓰지 않기 위해).
        if (bRepairBoxUnlockAssigned)
        {
            offroadVehicle.SetRepairBoxUnlocked(bPendingRepairBoxUnlocked);
        }

        if (pendingRepairRatePercentTotal != 0f)
        {
            offroadVehicle.IncreaseRepairRatePercent(pendingRepairRatePercentTotal);
        }
    }
}
