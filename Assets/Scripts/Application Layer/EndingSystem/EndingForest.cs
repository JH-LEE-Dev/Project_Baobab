using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using PresentationLayer.VFX;

/// <summary>
/// 엔딩의 숲. 본편 지형 생성기(TileMapGenerator)와 같은 타일·장식·밀도(Stage1~4TileData)와
/// 같은 나무 그림(Tree.prefab + Tree Visual Data Base)을 쓰되, 게임플레이 로직(충돌·체력·벌목)은 붙이지 않는다.
///
/// [크레딧 오솔길] 셀 좌표 y가 줄어드는 쪽(화면 우하단)으로 곧게 뻗은 흙길. 차가 달리는 동안 앞쪽 줄을 만들고
///   지나간 줄은 지우고 나무는 풀에 돌려 쓴다. 크레딧 길이(빨리 감기 포함)와 무관하게 메모리가 일정하다.
///   길 이쪽(화면 아래, 셀 x가 음수)의 숲은 수관이 차를 가리지 않도록 길에서 충분히 떨어뜨리고, 그 사이 빈 띠에는
///   나무를 드문드문만 심는다. 빈 띠 나무는 차가 뒤로 지나갈 때 본편(EnvironmentInteractionManager)처럼 반투명해진다.
/// [스테이지 전환] 길은 1스테이지(풀빛너른숲)에서 출발해 2(포자솜숲)·3(별뿌리숲)·4(용암숲) 순으로 바뀐다.
///   땅에 고정된 경계선은 없다. 화면 가운데가 전환 줄(PlanStageBoundary로 정한 줄 + 전환 구간 절반)에 오면 차 근처에서
///   빛 물결(3스테이지 숲의 숨결과 같은 모양) 하나가 퍼지고, 앞머리가 지나간 칸부터 다음 스테이지 땅·물·장식·나무로 바뀐다
///   (StartStageWave·UpdateWaves). 앞머리는 숨결과 같은 노이즈로 굽이쳐 칸이 섬처럼 따로 떨어지지 않는다. 물결은 차가 달리는
///   만큼 더 빨리 퍼져 앞쪽에 만들어 둔 줄까지 다 바꾼 뒤 끝나고, 그 뒤 만드는 줄은 처음부터 새 스테이지다.
///   스테이지마다 Grid 프리팹 묶음(EndingBiomeLayer)을 따로 두어 각자 재질로 그린다.
///   분위기 연출(전역값·색보정·파티클)과 물결 빛은 EndingStageAmbience가 물결에 맞춰 바꾼다.
/// [별뿌리숲 별자리] 본편 3스테이지처럼 별 표식 나무(3~5그루)를 본편 점선(VFX_ConstellationDottedLine)으로 잇는다.
///   별자리는 길을 따라 constellationRowSpacing 줄마다 길 저편·이편을 번갈아 두고, 별 자리는 셀 좌표 해시로 정한다(본편 별 간격·크기 규칙).
///   별자리 안쪽(별을 이은 다각형)과 별 둘레는 다른 나무를 심지 않는 빈터로 두어 별 표식 나무와 점선이 숲에 묻히지 않게 한다.
///   별 칸이 모두 별뿌리숲으로 깔리면 점선이 나타나고, 별 하나라도 다른 스테이지로 바뀌거나 지나가면 걷는다.
/// [물·용암 웅덩이] 본편처럼 노이즈로 만든 웅덩이를 길 양옆에 둔다(물가 테두리·모서리·스텐실·물 장식·물가 모래 포함).
///   웅덩이는 한 스테이지 안에만 생기도록 경계 앞뒤 waterMarginRows 줄에는 두지 않는다.
/// [소풍] 오솔길을 모두 지운 뒤 같은 자리에 풀빛너른숲 3(소나무 60 · 자작나무 40)의 빈터를 한 번에 만든다.
///
/// 오브젝트 위치는 본편과 같이 셀 중심에서 반 칸 위(TileMapGenerator.worldPosMap), 정렬은 -y × 100이다.
/// 같은 셀은 언제 만들어도 같은 모습이 되도록 셀 좌표 해시로 무작위를 정한다(바위·나비 종류는 본편 생성기가 고른다).
/// </summary>
public class EndingForest : MonoBehaviour
{
    [SerializeField] private Grid grid;
    [SerializeField] private Tilemap groundTilemap;
    [Tooltip("1스테이지(풀빛너른숲) 타일 데이터. 소풍 빈터도 이것으로 만든다.")]
    [SerializeField] private StageTileDataSO tileData;
    [SerializeField] private TreeVisualDataBase treeVisualDataBase;
    [SerializeField] private GameObject treePrefab;

    [Header("스테이지 전환")]
    [Tooltip("1스테이지 다음에 차례로 지나갈 스테이지 타일 데이터(2·3·4스테이지).")]
    [SerializeField] private StageTileDataSO[] laterStageTileDatas;
    [Tooltip("본편 던전과 같은 Grid 프리팹. 2스테이지부터 스테이지마다 하나씩 만들어 그 스테이지 재질로 그린다.")]
    [SerializeField] private GameObject gridPrefab;
    [Tooltip("전환 구간 줄 수. 이 구간 한가운데에서 전환 물결이 시작되고, 웅덩이는 이 구간 앞뒤에 두지 않는다.")]
    [SerializeField] private int stageBandRows = 18;
    [Tooltip("전환 물결이 퍼지는 빠르기(땅 거리/초). 차가 달린 거리만큼은 따로 더해 물결이 늘 차보다 앞서 퍼진다.")]
    [SerializeField] private float transitionWaveSpeed = 7f;
    [Tooltip("땅이 숲의 숨결을 직접 그리지 않는 스테이지에서 물결 빛을 바닥 위에 겹쳐 그리는 머티리얼(새 게임+ 별빛 물결과 같은 M_NGPlusStarWaveGround).")]
    [SerializeField] private Material transitionWaveGroundMaterial;
    [Tooltip("전환 물결 빛 띠가 땅을 밝히는 세기(0~1, 숲의 숨결 groundSheen). 칸이 바뀌는 자리가 가장 밝아 바뀌는 순간이 빛에 잠긴다.")]
    [SerializeField, Range(0f, 1f)] private float waveGroundSheen = 0.45f;
    [Tooltip("전환 물결 앞머리를 따라 땅에 흩뿌려지는 이슬 반짝임 칸 비율(0~1, 숲의 숨결 groundGlintCoverage).")]
    [SerializeField, Range(0f, 1f)] private float waveGroundGlintCoverage = 0.8f;
    [Tooltip("물결이 화면 안 나무를 바꿀 때 새 나무가 물결 빛 색으로 은은하게 빛나는 최대 세기(0~1)와 시간(초). " +
        "새 나무는 본편 묘목이 다 자랄 때처럼 튕기며 커진다.")]
    [SerializeField, Range(0f, 1f)] private float treeGlowPeak = 0.55f;
    [SerializeField] private float treeGlowSeconds = 0.7f;
    [Tooltip("한 스테이지가 이어지는 최소 줄 수(전환 구간 제외). 크레딧이 짧아 한 스테이지는 약 48줄(13초)이므로 그보다 작게 둔다.")]
    [SerializeField] private int minStageRows = 20;

    [Header("별뿌리숲 별자리 (본편 3스테이지)")]
    [Tooltip("별자리를 두는 스테이지 순서(0부터, 2 = 3스테이지 별뿌리숲).")]
    [SerializeField] private int constellationStage = 2;
    [Tooltip("본편 별자리 점선(VFX_ConstellationDottedLine). 별 표식 나무 윗부분을 잇는다.")]
    [SerializeField] private ConstellationDottedLine constellationLinePrefab;
    [Tooltip("별자리 사이 줄 간격. 길 저편·이편을 번갈아 둔다.")]
    [SerializeField] private int constellationRowSpacing = 8;
    [Tooltip("별자리 가운데 셀 x(길 저편). 별이 화면 위 끝에 걸리지 않고 길 쪽 흙에 들지 않는 자리.")]
    [SerializeField] private float constellationFarCenterX = 6f;
    [Tooltip("별자리 가운데 셀 x(길 이편, 음수). 별이 화면 아래 끝과 빈 띠(차를 가리는 자리)에 들지 않는 자리.")]
    [SerializeField] private float constellationNearCenterX = -10f;
    [Tooltip("별자리 가운데에서 별까지 길 방향 땅 거리(최소~최대). 본편 별자리 크기 하한(2.0)과 마법진 링 안쪽에 맞춘다.")]
    [SerializeField] private Vector2 constellationReach = new Vector2(2.1f, 2.9f);
    [Tooltip("길을 가로지르는 방향 폭 = 길 방향 거리 × 이 값. 화면은 길을 따라 길게 보이므로 별자리를 길 따라 길쭉하게 두어 화면 위아래 끝에 걸리지 않게 한다.")]
    [SerializeField, Range(0.3f, 1f)] private float constellationAcrossRatio = 0.6f;
    [Tooltip("별 둘레 빈터 반지름(땅 거리). 별자리 안쪽 다각형과 이 둘레에는 다른 나무를 심지 않는다.")]
    [SerializeField] private float constellationClearRadius = 0.9f;
    [Tooltip("빈터를 화면 아래쪽(앞줄)으로 더 비우는 높이(월드). 앞줄 나무 수관이 위로 솟아 점선·별 표식 나무를 덮지 않게 수관 키만큼 비운다.")]
    [SerializeField] private float constellationCanopyClear = 1.0f;

    [Header("물·용암 웅덩이")]
    [Tooltip("전환 구간 앞뒤로 웅덩이를 두지 않는 줄 수(전환 구간 안에는 늘 두지 않는다). 웅덩이가 섞이는 칸에 걸치지 않게 한다. " +
        "한 스테이지가 약 48줄로 짧아 크게 잡으면 2·3스테이지에 웅덩이가 거의 안 생긴다. " +
        "물 연출 전역값은 한 스테이지 것만 걸리지만, 새 연출은 새 스테이지 땅 쪽에서만 켜지므로(EndingStageAmbience) 다른 스테이지 웅덩이는 연출 없이 원래 그림으로 보인다.")]
    [SerializeField] private int waterMarginRows = 4;
    [Tooltip("웅덩이가 없는 구간에서 있는 구간으로 넘어갈 때 웅덩이가 점점 커지는 줄 수.")]
    [SerializeField] private int waterFadeRows = 4;
    [Tooltip("길 가운데에서 이 칸 수 안쪽(|x| 기준)에는 웅덩이를 두지 않는다.")]
    [SerializeField] private int waterRoadClearX = 6;
    [SerializeField] private float waterNoiseScale = 0.075f;
    [Tooltip("노이즈가 이 값보다 낮은 칸이 물이 된다(본편 waterThreshold와 같은 뜻).")]
    [SerializeField] private float waterThreshold = 0.34f;
    [Tooltip("둘레 2칸이 모두 물인 칸에 물 장식(연잎·물고기 등)을 띄울 확률.")]
    [SerializeField] private float waterAnimatedObjChance = 0.05f;
    [Tooltip("스테이지마다 길 이편(화면 아래) 가까이에 반드시 두는 웅덩이의 반지름(칸). 한 스테이지가 짧아도 물·용암 연출" +
        "(물 반짝임·물 위 포자·용암 불씨·기둥·빛 등)이 화면에 나오게 한다. 0이면 두지 않는다.")]
    [SerializeField] private float guaranteedPondRadius = 5.5f;
    [Tooltip("반드시 두는 웅덩이 가운데의 셀 x(음수 = 길 이편).")]
    [SerializeField] private int guaranteedPondX = -12;
    [Tooltip("반드시 두는 웅덩이 가운데가 그 스테이지 순수 구간(전환 구간 다음) 시작에서 몇 줄 뒤인지.")]
    [SerializeField] private int guaranteedPondRowOffset = 12;

    [Header("화면 파티클 (본편 EnvironmentSystem의 EnvironmentParticleSystem과 같은 설정)")]
    [Tooltip("맵마다 화면 전체에 휘날리는 파티클(1스테이지 나뭇잎 등). 스테이지 순서대로(1·2·3·4).")]
    [SerializeField] private Project_Baobab.Presentation.EnvironmentSystem.MapParticleMapping[] screenParticleMappings;

    [Header("오솔길")]
    [Tooltip("셀 x 범위(길 가운데가 0). 카메라가 위에서 내려오는 순간과 크레딧 중 왼쪽으로 옮겨간 화면까지 덮는다.")]
    [SerializeField] private int roadMinX = -38;
    [SerializeField] private int roadMaxX = 54;
    [Tooltip("차가 있는 줄 기준으로 앞(진행 방향)으로 미리 만들어 두는 줄 수.")]
    [SerializeField] private int rowsAhead = 44;
    [Tooltip("차가 있는 줄 기준으로 뒤에 남겨 두는 줄 수. 시작 직후 카메라가 위에서 내려오는 동안은 RoadKeepBehindAtStart를 쓴다.")]
    [SerializeField] private int rowsBehind = 32;
    [SerializeField] private int rowsBehindAtStart = 50;
    [Tooltip("길 가장자리(|x| = 2)가 흙이 될 확률. 가장자리를 들쭉날쭉하게 만든다.")]
    [SerializeField] private float roadEdgeSandChance = 0.3f;
    [Tooltip("길 저편(화면 위쪽) 나무가 시작하는 셀 x.")]
    [SerializeField] private int farSideTreeStartX = 3;
    [Tooltip("길 이편(화면 아래쪽) 나무가 시작하는 셀 x(음수). 수관 높이(약 3유닛)가 차를 가리지 않는 거리.")]
    [SerializeField] private int nearSideTreeStartX = -7;
    [Tooltip("오솔길 양옆 숲의 나무 밀도(덩어리 노이즈의 성긴 곳~빽빽한 곳). 소풍 빈터는 아래 treeDensityMin/Max를 쓴다.")]
    [SerializeField] private float roadTreeDensityMin = 0.1f;
    [SerializeField] private float roadTreeDensityMax = 0.45f;
    [Tooltip("길 이편 빈 띠(nearSideTreeStartX 안쪽)에 나무를 심기 시작하는 셀 x(음수). 이 칸부터 nearSideTreeStartX 직전까지가 빈 띠다.")]
    [SerializeField] private int nearVergeTreeStartX = -3;
    [Tooltip("빈 띠의 나무 밀도 = 숲 밀도 × 이 값.")]
    [SerializeField] private float nearVergeDensityScale = 0.65f;

    [Header("빈 띠 나무 반투명 (본편 EnvironmentInteractionManager와 같은 값)")]
    [SerializeField] private float occludedAlpha = 0.5f;
    [SerializeField] private float occlusionFadeDuration = 0.3f;
    [SerializeField] private float occlusionInterval = 0.1f;
    [Tooltip("차체 그림 영역 중 이 비율 이상을 수관이 덮을 때만 반투명하게 한다(그림 여백끼리 모서리만 닿는 경우 제외).")]
    [SerializeField, Range(0f, 1f)] private float occlusionMinCoverage = 0.2f;
    [SerializeField] private float treeDensityMin = 0.03f;
    [SerializeField] private float treeDensityMax = 0.22f;
    [SerializeField] private float treeClumpScale = 0.11f;

    [Header("소풍 빈터 (풀빛너른숲 3)")]
    [SerializeField] private int picnicHalfExtent = 34;
    [Tooltip("빈터 반지름(아이소 타원, 가로 기준 월드 유닛).")]
    [SerializeField] private float picnicClearingRadius = 3.8f;
    [Tooltip("빈터 앞쪽(화면 아래) 나무가 인물을 가리지 않도록 비우는 깊이(월드 유닛).")]
    [SerializeField] private float picnicFrontClearDepth = 2.4f;
    [Tooltip("돗자리 주변에 장식(풀·돌·나비)을 두지 않는 반지름(월드 유닛).")]
    [SerializeField] private float picnicMatClearRadius = 1.6f;
    [Tooltip("나무·바위를 두지 않는 자리(빈터 가운데 기준). 세워 둔 차 등.")]
    [SerializeField] private Vector2[] picnicKeepClearPoints = { new Vector2(-3.25f, 1.6f) };
    [SerializeField] private float picnicKeepClearRadius = 2.2f;
    [Tooltip("빈터 둘레 나무 밀도 하한. 둘레가 빽빽해야 숲속 빈터로 읽힌다.")]
    [SerializeField] private float picnicRimDensity = 0.22f;
    [Tooltip("둘레 밀도가 보통 숲 밀도로 돌아오는 거리(빈터 반지름 바깥, 월드 유닛).")]
    [SerializeField] private float picnicRimWidth = 3f;

    [Header("그림자 (본편 LightingController와 같은 식, 시각 고정)")]
    [SerializeField, Range(0f, 1f)] private float timeOfDay = 0.4f;
    [SerializeField] private float shadowAngleOffset = 34f;
    [SerializeField] private float minShadowHeightScale = 0.75f;
    [SerializeField] private float maxShadowHeightScale = 1.5f;

    // 스테이지별 오솔길 나무 구성(Density Data Base의 스테이지별 나무 세 종을 같은 비율로).
    private static readonly TreeType[][] StageTreeTypes =
    {
        new[] { TreeType.OakTree, TreeType.PineTree, TreeType.BirchTree },
        new[] { TreeType.SporepuffTree, TreeType.FluffyMyceliumTree, TreeType.BellpineTree },
        new[] { TreeType.StarrootTree, TreeType.MoonhaloTree, TreeType.GalaxygrainTree },
        new[] { TreeType.CinderTree, TreeType.LavasapTree, TreeType.ObsidianTree },
    };
    private static readonly float[] RoadTreeWeights = { 0.4f, 0.35f, 0.25f };
    // 풀빛너른숲 3의 나무 구성(Density Data Base: PineTree 60, BirchTree 40).
    private static readonly TreeType[] PicnicTreeTypes = { TreeType.PineTree, TreeType.BirchTree };
    private static readonly float[] PicnicTreeWeights = { 0.6f, 0.4f };

    private const int NotPlanned = int.MaxValue;
    // 웅덩이 판정에 쓰는 이웃 범위(열림 연산 2칸 + 둘레 확인 2칸). 이만큼 앞줄까지 물 지도를 미리 정해 둔다.
    private const int WaterLookAheadRows = 4;

    private class TreeView
    {
        public GameObject root;
        public TreeVisualComponent visual;
        public CustomSortable sortable;
        public Shadow topShadow;
        public Shadow bottomShadow;
        // 수관 영역을 잴 렌더러(그림자 제외). 빈 띠 나무가 차를 가리는지 볼 때만 쓴다.
        public SpriteRenderer[] bodyRenderers;
        // 본편 묘목 성장 연출(튕기며 커지고 최대일 때 번쩍임). 전환 물결로 새로 피어나는 나무에 쓴다.
        public SaplingVEComponent sapling;
        // 본편 3스테이지 별 표식 나무.
        public bool bStar;
        // 별 표식 나무의 윗부분 자리(점선 꼭짓점). 심을 때(크기 1일 때) 잰다.
        public Vector3 starTop;
        public bool bVerge;
        public bool bFaded;
    }

    private readonly Stack<TreeView> treePool = new Stack<TreeView>();
    // 줄마다 칸별로 깐 스테이지·띄운 장식(바위·나비·물 장식)·심은 나무. 전환 물결이 칸을 바꿀 때 그 칸 것만 걷는다.
    private class RowCells
    {
        public byte[] stage;
        public Component[] deco;
        public TreeView[] tree;
        // 줄의 모든 칸이 같은 스테이지면 그 값, 섞여 있으면 -1(물결이 다 지나간 줄은 다시 살피지 않는다).
        public int uniformStage;
    }
    private readonly Dictionary<int, RowCells> rowCells = new Dictionary<int, RowCells>();
    private readonly Stack<RowCells> rowCellsPool = new Stack<RowCells>();

    // 스테이지 전환 물결(스테이지 1부터 하나씩). 반지름은 땅 거리(아이소는 세로를 두 배로 편다).
    private class StageWave
    {
        public bool bStarted;
        public bool bComplete;
        public Vector2 origin;
        public float radius;
        public float startTime;
    }
    private StageWave[] stageWaves;
    // 물결 모양(폭·흔들림). 숲의 숨결이 켜진 스테이지(3스테이지) 설정을 쓴다.
    private ForestBreathSettings waveLook;
    private float lastWaveViewRow = float.NaN;
    // 셀 중심(월드) = cellOrigin + x * cellAxisX + y * cellAxisY (아이소 그리드는 선형이다).
    private Vector2 cellOrigin;
    private Vector2 cellAxisX;
    private Vector2 cellAxisY;
    // 이만큼 오래 돌면 남은 칸을 한꺼번에 바꾸고 끝낸다(앞쪽 줄이 끝없이 늘어나도 멈추지 않게).
    private const float WaveMaxSeconds = 30f;
    private readonly List<int> waveFlipIndices = new List<int>(128);
    private readonly List<byte> waveFlipTargets = new List<byte>(128);
    private List<int>[] waveClearCells;
    private List<int>[] waveAddCells;

    // 새 나무 은은한 빛(물결 빛 색, 빠르게 차올라 천천히 잦아든다).
    private AnimationCurve treeGlowCurve;
    // 새 나무가 피어나는 연출을 걸 화면 범위(월드, 여유 포함). 밖의 칸은 그대로 바꾼다.
    private Rect waveViewRect;
    private const float WaveViewMargin = 2f;

    // 별자리 하나: 별 칸(셀 x, 줄)과 지금 그리는 점선.
    private class ConstellationSite
    {
        public Vector2Int[] stars;
        // 다른 나무를 심지 않는 빈터 칸(별자리 안쪽과 별 둘레, 별 칸 제외).
        public Vector2Int[] grove;
        public int minRow;
        public int maxRow;
        public ConstellationDottedLine line;
        public bool bDirty;
    }
    // 본편 별자리 규칙(Stage3TreeGenerationStrategySO): 별 3~5개, 별끼리 땅 거리 1.8 이상.
    private const int MinConstellationStars = 3;
    private const int MaxConstellationStars = 5;
    private const float ConstellationStarSpacing = 1.8f;
    private const int ConstellationPickAttempts = 16;
    // 빈터를 수관 높이만큼 훑을 때 나누는 칸 수와 수관 반폭(월드).
    private const int GroveCanopySteps = 4;
    private const float GroveCanopyHalfWidth = 0.3f;
    // 별자리를 이 줄 수만큼 미리 정해 둔다(별 칸이 만들어지기 전에 정해져 있어야 한다).
    private const int ConstellationLookAheadRows = 12;
    private readonly Dictionary<int, ConstellationSite> constellationSites = new Dictionary<int, ConstellationSite>();
    private readonly Dictionary<Vector2Int, ConstellationSite> constellationStarCells = new Dictionary<Vector2Int, ConstellationSite>();
    private readonly Dictionary<Vector2Int, ConstellationSite> constellationGroveCells = new Dictionary<Vector2Int, ConstellationSite>();
    private readonly List<Vector2Int> constellationGroveBuffer = new List<Vector2Int>(64);
    private readonly List<Vector2> constellationHullBuffer = new List<Vector2>(MaxConstellationStars);
    private readonly List<ConstellationSite> dirtyConstellations = new List<ConstellationSite>(8);
    private readonly List<int> constellationSiteKeys = new List<int>(16);
    private readonly Stack<ConstellationDottedLine> constellationLinePool = new Stack<ConstellationDottedLine>();
    private readonly List<Vector3> constellationTops = new List<Vector3>(MaxConstellationStars);
    private readonly List<ConstellationNode> constellationNodes = new List<ConstellationNode>(MaxConstellationStars);
    private readonly List<Vector2Int> constellationPickBuffer = new List<Vector2Int>(MaxConstellationStars);
    private int nextConstellationSite = int.MinValue;
    private Transform constellationLineRoot;

    // 물가 갈대(1스테이지만 있다). 물결이 그 칸을 바꾸면 걷는다.
    private struct ReedEntry
    {
        public Component obj;
        public Vector2Int cell;
        public int stage;
    }
    private readonly List<ReedEntry> reedEntries = new List<ReedEntry>(64);
    // 줄마다 타일을 깐 스테이지 묶음(비트). 줄을 지울 때 그 묶음만 지운다.
    private readonly Dictionary<int, int> rowLayerMasks = new Dictionary<int, int>();
    private readonly List<TreeView> picnicTrees = new List<TreeView>();
    private readonly List<TreeView> vergeTrees = new List<TreeView>();
    private float occlusionTimer;

    // 물 지도(줄 → 칸별 값). raw는 노이즈 판정, water는 가는 물길·자투리를 걷어낸 최종 물 칸.
    private readonly Dictionary<int, bool[]> rawWaterRows = new Dictionary<int, bool[]>();
    private readonly Dictionary<int, bool[]> waterRows = new Dictionary<int, bool[]>();
    private readonly Stack<bool[]> waterRowPool = new Stack<bool[]>();
    private readonly List<int> waterRowKeys = new List<int>();

    private EndingBiomeLayer[] layers;
    private readonly StageTileFrameAnimation tileFrameAnimation = new StageTileFrameAnimation();
    private int[] stageStartRows;
    private EndingStageAmbience ambience;

    private Transform poolRoot;
    private Transform objectRoot;
    private bool bRoadActive;
    private int builtMinRow;
    private int builtMaxRow;
    private int keepBehind;
    private float shadowAngle;
    private float shadowScaleY;
    private Vector3Int[] rowPositions;
    private Vector2 picnicCenter;

    // 용암 빛 지도(4스테이지 바닥 재질이 읽는다)를 그릴 스테이지(-1 = 없음)와, 마지막으로 그린 줄 범위.
    private int waterMapStage = -1;
    private int waterMapBuiltMin = int.MinValue;
    private int waterMapBuiltMax = int.MinValue;
    private TileBase[] waterMapTiles;
    private TileBase[] waterMapGroundTiles;
    // 물가·용암 바다 지도에 넘기는, 칸 번호를 옮긴 보조 타일맵(RefreshWaterMaps).
    private Tilemap waterMapFrame;

    /// <summary>셀 한 줄(진행 방향으로 한 칸)을 지날 때 월드에서 움직이는 거리.</summary>
    public Vector3 RowStep => null != grid ? grid.CellToWorld(new Vector3Int(0, -1, 0)) - grid.CellToWorld(Vector3Int.zero) : new Vector3(0.5f, -0.25f, 0f);

    /// <summary>길 가운데 줄(셀 x = 0)의 _row번째 줄 위 지면 위치. _row는 소수도 된다(차가 셀 사이에 있을 때).</summary>
    public Vector3 GetRoadPoint(float _row)
    {
        return ObjectPosition(Vector3Int.zero) + RowStep * _row;
    }

    /// <summary>월드 위치 _position이 길을 따라 몇 번째 줄 높이에 있는지(길 방향으로 투영, 소수).</summary>
    public float GetRowAt(Vector3 _position)
    {
        Vector3 step = RowStep;
        float lengthSq = step.x * step.x + step.y * step.y;
        if (lengthSq < 0.000001f) return 0f;

        Vector3 offset = _position - ObjectPosition(Vector3Int.zero);
        return (offset.x * step.x + offset.y * step.y) / lengthSq;
    }

    public Vector3 PicnicCenter => ObjectPosition(Vector3Int.zero);

    public float ShadowAngle => shadowAngle;
    public float ShadowScaleY => shadowScaleY;

    /// <summary>오솔길에서 지나갈 스테이지 수(1스테이지 포함).</summary>
    public int StageCount => null != layers ? layers.Length : 0;

    /// <summary>_stage 스테이지의 화면 파티클 설정(없으면 null).</summary>
    public Project_Baobab.Presentation.EnvironmentSystem.MapParticleMapping GetScreenParticleMapping(int _stage)
    {
        if (null == screenParticleMappings || _stage < 0 || _stage >= screenParticleMappings.Length) return null;
        return screenParticleMappings[_stage];
    }
    public int StageBandRows => stageBandRows;
    public EndingBiomeLayer GetLayer(int _stage) => null != layers && _stage >= 0 && _stage < layers.Length ? layers[_stage] : null;

    /// <summary>_stage 스테이지 땅이 번지기 시작하는 줄(1스테이지는 int.MinValue, 아직 안 정했으면 int.MaxValue).</summary>
    public int GetStageStartRow(int _stage)
    {
        if (null == stageStartRows || _stage < 0 || _stage >= stageStartRows.Length) return NotPlanned;
        return stageStartRows[_stage];
    }

    private void Awake()
    {
        GameObject pool = new GameObject("Pool");
        pool.SetActive(false);
        poolRoot = pool.transform;
        poolRoot.SetParent(transform, false);

        objectRoot = new GameObject("Objects").transform;
        objectRoot.SetParent(transform, false);

        // LightingController.UpdateShadow와 같은 식으로 그림자 각도·길이를 한 번 정한다.
        shadowAngle = Mathf.Repeat(shadowAngleOffset + (timeOfDay - 0.25f) * 360f, 360f);
        float sinValue = Mathf.Sin(timeOfDay * Mathf.PI * 2f);
        shadowScaleY = Mathf.Lerp(minShadowHeightScale, maxShadowHeightScale, sinValue * sinValue);

        int width = roadMaxX - roadMinX + 1;
        rowPositions = new Vector3Int[width];

        ambience = new EndingStageAmbience(this, gameObject.scene.name);
    }

    // 1스테이지는 씬에 놓인 Grid를, 2스테이지부터는 같은 Grid 프리팹을 같은 자리에 하나씩 만들어 쓴다.
    // 장식 생성기가 컬링에 Camera.main을 쓰므로 씬의 모든 오브젝트가 켜진 뒤(처음 쓸 때, EndingDirector.Start 이후) 만든다.
    private void EnsureLayers()
    {
        if (null != layers) return;

        int rowWidth = rowPositions.Length;
        List<EndingBiomeLayer> list = new List<EndingBiomeLayer>(4);
        list.Add(new EndingBiomeLayer(tileData, grid, StageTreeTypes[0], RoadTreeWeights, rowWidth));

        if (null != laterStageTileDatas && null != gridPrefab && null != grid)
        {
            Transform source = grid.transform;
            for (int i = 0; i < laterStageTileDatas.Length && list.Count < StageTreeTypes.Length; i++)
            {
                StageTileDataSO data = laterStageTileDatas[i];
                if (null == data) continue;

                GameObject go = Instantiate(gridPrefab, source.position, source.rotation);
                go.name = "EndingGrid_Stage" + (list.Count + 1);
                go.transform.localScale = source.lossyScale;
                if (go.scene != gameObject.scene) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, gameObject.scene);

                list.Add(new EndingBiomeLayer(data, go.GetComponent<Grid>(), StageTreeTypes[list.Count], RoadTreeWeights, rowWidth));
            }
        }

        layers = list.ToArray();

        // 물·물가·스텐실 타일 애니메이션을 본편 던전처럼 셰이더 시계 하나로 돌린다(네 스테이지 모두 같은 박자의 타일이라 한 번에 켠다).
        // 타일을 줄마다 다른 때에 깔아도 모든 칸이 같은 박자로 움직인다. 켜지지 않으면 원래 애니메이션 타일을 그대로 깐다.
        List<StageTileFrameAnimation.Layer> frameLayers = new List<StageTileFrameAnimation.Layer>(layers.Length * 4);
        for (int s = 0; s < layers.Length; s++) layers[s].AddFrameAnimationLayers(frameLayers);
        if (tileFrameAnimation.Begin(true, gameObject.scene.name, frameLayers.ToArray()))
        {
            for (int s = 0; s < layers.Length; s++) layers[s].FrameAnimation = tileFrameAnimation;
        }

        stageStartRows = new int[layers.Length];
        stageStartRows[0] = int.MinValue;
        for (int i = 1; i < stageStartRows.Length; i++) stageStartRows[i] = NotPlanned;

        stageWaves = new StageWave[layers.Length];
        waveClearCells = new List<int>[layers.Length];
        waveAddCells = new List<int>[layers.Length];
        for (int i = 0; i < layers.Length; i++)
        {
            stageWaves[i] = new StageWave();
            waveClearCells[i] = new List<int>(64);
            waveAddCells[i] = new List<int>(64);
            ForestBreathSettings breath = null != layers[i].Data ? layers[i].Data.ForestBreath : null;
            if (null == waveLook && null != breath && breath.enabled)
            {
                // 3스테이지 숲의 숨결 모양을 그대로 베껴 땅 빛 띠만 더 밝게 한다(원본 설정은 건드리지 않는다).
                waveLook = new ForestBreathSettings();
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(breath), waveLook);
                waveLook.groundSheen = Mathf.Max(waveLook.groundSheen, waveGroundSheen);
                waveLook.groundGlintCoverage = Mathf.Max(waveLook.groundGlintCoverage, waveGroundGlintCoverage);
            }
        }

        float peak = Mathf.Clamp01(treeGlowPeak);
        treeGlowCurve = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.12f, peak), new Keyframe(1f, 0f));

        Vector3Int zero = Vector3Int.zero;
        cellOrigin = CellCenter(zero);
        cellAxisX = CellCenter(new Vector3Int(1, 0, 0)) - cellOrigin;
        cellAxisY = CellCenter(new Vector3Int(0, 1, 0)) - cellOrigin;
    }

    #region Stage Ambience

    /// <summary>
    /// 1스테이지(풀빛너른숲) 분위기 연출을 켠다(EndingStageAmbience.ApplyImmediate). 돌풍·꽃잎·구름 그림자·색보정과
    /// 그 스테이지의 파티클 연출을 본편 던전과 같은 함수·같은 설정으로 켠다.
    /// 씬이 열릴 때 전역값이 꺼지므로(StageAmbienceShaderGlobals.HandleSceneLoaded) 그 뒤(Start)에 부른다.
    /// 메인메뉴 씬이 열리면 같은 훅이 다시 끈다.
    /// </summary>
    public void ApplyStageAmbience()
    {
        EnsureLayers();
        if (null != ambience) ambience.ApplyImmediate(0);
    }

    /// <summary>화면 가운데가 _viewRow번째 줄일 때 스테이지 경계의 분위기 연출을 바꾼다. 차가 달리는 동안 매 프레임 부른다.</summary>
    public void UpdateAmbience(float _viewRow)
    {
        UpdateWaves(_viewRow);
        RefreshConstellations();
        if (null != ambience) ambience.Update(_viewRow);
    }

    /// <summary>전환 물결 모양(3스테이지 숲의 숨결 설정, 없으면 null).</summary>
    public ForestBreathSettings WaveLook => waveLook;

    /// <summary>땅이 숨결을 직접 그리지 않는 스테이지에서 물결 빛을 겹쳐 그리는 머티리얼.</summary>
    public Material TransitionWaveGroundMaterial => transitionWaveGroundMaterial;

    /// <summary>
    /// _stage 스테이지로 바꾸는 물결을 월드 _origin(차 근처 길 위)에서 시작한다. 이미 시작했으면 아무것도 하지 않는다.
    /// 앞머리가 지나간 칸부터 _stage 스테이지로 바뀐다(UpdateWaves).
    /// </summary>
    public void StartStageWave(int _stage, Vector3 _origin)
    {
        EnsureLayers();
        if (null == stageWaves || _stage <= 0 || _stage >= stageWaves.Length) return;

        StageWave wave = stageWaves[_stage];
        if (wave.bStarted) return;

        wave.bStarted = true;
        wave.bComplete = false;
        wave.origin = _origin;
        wave.radius = 0f;
        wave.startTime = Time.time;
    }

    /// <summary>전환 물결 빛 색(새 나무·차가 바뀔 때 은은히 빛나는 색).</summary>
    public Color WaveGlowColor => null != waveLook ? waveLook.groundGlowColor : Color.white;

    /// <summary>
    /// 월드 _position 자리가 지금 될 스테이지: 시작한 물결 중 앞머리가 칸을 바꾸는 만큼(가장 밝은 자리) 지나간 가장 늦은 물결의 스테이지.
    /// 차 모습을 칸이 바뀌는 때에 맞춰 바꿀 때 쓴다.
    /// </summary>
    public int GetWaveStageAt(Vector3 _position)
    {
        if (null == stageWaves) return 0;

        Vector2 point = _position;
        float lag = WaveSwapLag;
        for (int k = stageWaves.Length - 1; k >= 1; k--)
        {
            StageWave wave = stageWaves[k];
            if (false == wave.bStarted) continue;
            if (wave.bComplete || GetWavePassed(wave, point) >= lag) return k;
        }

        return 0;
    }

    /// <summary>_stage 물결이 퍼지는 중이면 중심과 지금 반지름(땅 거리). 시작하지 않았으면 false.</summary>
    public bool TryGetStageWave(int _stage, out Vector2 _origin, out float _radius)
    {
        _origin = Vector2.zero;
        _radius = 0f;
        if (null == stageWaves || _stage <= 0 || _stage >= stageWaves.Length || false == stageWaves[_stage].bStarted) return false;

        _origin = stageWaves[_stage].origin;
        _radius = stageWaves[_stage].radius;
        return true;
    }

    /// <summary>
    /// 물·용암 칸에 맞춘 연출 지도(본편 TileMapGenerator.ApplyStageAmbienceMaps: 용암 빛·용암 바다·물가)를 그릴 스테이지(-1이면 지운다).
    /// 분위기 연출이 그 스테이지로 바뀔 때 부른다.
    /// </summary>
    public void SetWaterMapStage(int _stage)
    {
        EndingBiomeLayer layer = GetLayer(_stage);
        waterMapStage = null != layer && null != layer.Data && null != layer.Water ? _stage : -1;
        waterMapBuiltMin = int.MinValue;
        waterMapBuiltMax = int.MinValue;

        if (waterMapStage >= 0)
        {
            RefreshWaterMaps();
        }
        else
        {
            StageLavaGlow.Clear();
            StageLavaSeaMap.Clear();
            StageShoreMap.Clear();
        }
    }

    // 지금 만들어 둔 줄 범위로 물 연출 지도를 다시 만든다(본편은 맵 생성 때 한 번, 엔딩은 길이 이어지므로 줄이 바뀔 때마다).
    // 물·용암 칸은 모두 넣는다. 전환 물결이 아직 닿지 않은 이전 스테이지 웅덩이도 곧 이 스테이지로 바뀌고,
    // 그동안은 새 연출이 물결 원 안에서만 보이므로(StageAmbienceFade 원) 이전 스테이지 웅덩이에 새 연출이 비치지 않는다.
    private void RefreshWaterMaps()
    {
        if (waterMapStage < 0 || false == bRoadActive) return;
        if (builtMinRow == waterMapBuiltMin && builtMaxRow == waterMapBuiltMax) return;

        EndingBiomeLayer layer = GetLayer(waterMapStage);
        if (null == layer || null == layer.Water || null == layer.Data || builtMaxRow < builtMinRow) return;

        waterMapBuiltMin = builtMinRow;
        waterMapBuiltMax = builtMaxRow;

        int width = roadMaxX - roadMinX + 1;
        int height = builtMaxRow - builtMinRow + 1;
        int size = width * height;
        if (null == waterMapTiles || waterMapTiles.Length != size) waterMapTiles = new TileBase[size];

        // 셀 y = -줄이므로 경계 아래쪽(yMin)이 가장 먼 앞줄이다.
        int yMin = -builtMaxRow;
        TileBase marker = layer.Data.WaterTile;
        for (int y = 0; y < height; y++)
        {
            int row = -(yMin + y);
            waterRows.TryGetValue(row, out bool[] water);
            for (int x = 0; x < width; x++)
            {
                bool bWater = null != water && water[x];
                waterMapTiles[x + y * width] = bWater ? marker : null;
            }
        }

        StageTileDataSO data = layer.Data;
        if (null != data.LavaGlow && data.LavaGlow.enabled)
        {
            StageLavaGlow.Apply(data.LavaGlow, waterMapTiles, new BoundsInt(roadMinX, yMin, 0, width, height, 1), layer.Water);
        }
        else
        {
            StageLavaGlow.Clear();
        }

        ApplyFramedWaterMaps(layer, data, width, height, yMin, marker);
    }

    // 용암 바다 지도·물가 지도는 칸 번호가 0부터인 본편 맵 그리드를 전제로 한다(음수 칸은 맵 밖으로 본다).
    // 만들어 둔 범위의 칸 번호를 옮긴 보조 타일맵(같은 칸 배치, 위치만 옮김)을 넘겨, 본편 코드를 그대로 쓴다.
    // 보조 그리드는 사방 한 칸씩 더 넓혀, 만들어 둔 범위 끝에 걸린 웅덩이를 바다(맵 끝과 이어진 물)로 보지 않게 한다.
    private void ApplyFramedWaterMaps(EndingBiomeLayer _layer, StageTileDataSO _data, int _width, int _height, int _yMin, TileBase _marker)
    {
        Tilemap frame = GetWaterMapFrame(_layer.Water, roadMinX - 1, _yMin - 1);
        if (null == frame)
        {
            StageLavaSeaMap.Clear();
            StageShoreMap.Clear();
            return;
        }

        int gridWidth = _width + 2;
        int gridHeight = _height + 2;
        int gridSize = gridWidth * gridHeight;
        if (null == waterMapGroundTiles || waterMapGroundTiles.Length != gridSize) waterMapGroundTiles = new TileBase[gridSize];
        System.Array.Clear(waterMapGroundTiles, 0, gridSize);
        for (int y = 0; y < _height; y++)
        {
            for (int x = 0; x < _width; x++)
            {
                if (null == waterMapTiles[x + y * _width]) waterMapGroundTiles[(x + 1) + (y + 1) * gridWidth] = _marker;
            }
        }

        BoundsInt bounds = new BoundsInt(1, 1, 0, _width, _height, 1);
        StageLavaSeaMap.Apply(_data, waterMapTiles, bounds, gridWidth, gridHeight, frame);
        StageShoreMap.Apply(_data, waterMapTiles, bounds, gridWidth, gridHeight, waterMapGroundTiles, frame);
    }

    // 칸 (0, 0)이 _source의 칸 (_cellX, _cellY)에 오도록 옮긴 보조 타일맵. 그림은 그리지 않는다(칸 ↔ 월드 변환에만 쓴다).
    // _source(그 스테이지 물 타일맵)와 같은 부모 아래 같은 회전·크기·타일 기준점으로 두고 위치만 옮긴다.
    private Tilemap GetWaterMapFrame(Tilemap _source, int _cellX, int _cellY)
    {
        if (null == _source) return null;
        Grid sourceGrid = _source.layoutGrid;
        if (null == sourceGrid) return null;

        if (null == waterMapFrame)
        {
            GameObject root = new GameObject("EndingWaterMapFrame");
            Grid frameGrid = root.AddComponent<Grid>();
            frameGrid.cellLayout = sourceGrid.cellLayout;
            frameGrid.cellSize = sourceGrid.cellSize;
            frameGrid.cellGap = sourceGrid.cellGap;
            frameGrid.cellSwizzle = sourceGrid.cellSwizzle;

            GameObject child = new GameObject("Frame");
            child.transform.SetParent(root.transform, false);
            waterMapFrame = child.AddComponent<Tilemap>();
        }

        Transform sourceRoot = sourceGrid.transform;
        Transform frameRoot = waterMapFrame.layoutGrid.transform;
        if (frameRoot.parent != sourceRoot.parent) frameRoot.SetParent(sourceRoot.parent, false);
        frameRoot.localRotation = sourceRoot.localRotation;
        frameRoot.localScale = sourceRoot.localScale;
        Vector3 shift = _source.CellToWorld(new Vector3Int(_cellX, _cellY, 0)) - _source.CellToWorld(Vector3Int.zero);
        frameRoot.position = sourceRoot.position + shift;

        Transform frameMap = waterMapFrame.transform;
        frameMap.localPosition = _source.transform.localPosition;
        frameMap.localRotation = _source.transform.localRotation;
        frameMap.localScale = _source.transform.localScale;
        waterMapFrame.tileAnchor = _source.tileAnchor;
        waterMapFrame.orientation = _source.orientation;
        return waterMapFrame;
    }

    private void OnDestroy()
    {
        // 엔딩 씬이 내려갈 때 다음 씬 로드 훅보다 먼저 지워도 결과는 같다(본편 TileMapGenerator.OnDestroy와 같다).
        StageAmbienceShaderGlobals.Clear();
        tileFrameAnimation.End();
        StageLavaSeaMap.Clear();
        StageShoreMap.Clear();
        StageAmbienceFade.Discard();
    }

    #endregion

    #region Stage Boundaries

    /// <summary>
    /// _stage 스테이지(1 이상) 땅이 번지기 시작할 줄을 _targetRow 근처로 정한다. 매 프레임 다시 불러도 된다.
    /// 이미 만든 줄의 웅덩이가 경계 여유(waterMarginRows) 안에 들지 않도록 아직 만들지 않은 줄보다 앞으로는 당기지 않고,
    /// 경계가 그 여유 안으로 들어오면 더는 바꾸지 않는다. 길을 만들기 전(BeginRoad 앞)에도 부를 수 있고, 그때 정한 경계는 BeginRoad가 지우지 않는다.
    /// </summary>
    public void PlanStageBoundary(int _stage, float _targetRow)
    {
        EnsureLayers();
        if (null == stageStartRows || _stage <= 0 || _stage >= stageStartRows.Length) return;

        int earliest = bRoadActive ? builtMaxRow + 1 + WaterLookAheadRows + waterMarginRows : waterMarginRows;
        int current = stageStartRows[_stage];
        if (NotPlanned != current && current < earliest) return;

        if (_stage > 1)
        {
            int previous = stageStartRows[_stage - 1];
            if (NotPlanned == previous) return;
            earliest = Mathf.Max(earliest, previous + stageBandRows + minStageRows);
        }

        float target = Mathf.Clamp(_targetRow, int.MinValue / 4, int.MaxValue / 4);
        stageStartRows[_stage] = Mathf.Max(earliest, Mathf.RoundToInt(target));
    }

    // 전환 구간을 빼고 본 줄의 스테이지(경계 줄부터 다음 스테이지).
    private int GetRowStage(int _row)
    {
        int stage = 0;
        for (int i = 1; i < stageStartRows.Length; i++)
        {
            if (stageStartRows[i] <= _row) stage = i;
        }

        return stage;
    }

    #endregion

    #region Transition Waves

    private Vector2 CellCenterFast(int _x, int _y) => cellOrigin + cellAxisX * _x + cellAxisY * _y;

    // 땅 거리(아이소 바닥 평면, 세로 두 배)로 잰 길 한 줄의 길이.
    private float PlaneRowLength => new Vector2(RowStep.x, RowStep.y * 2f).magnitude;

    // 앞머리가 이만큼(땅 거리) 지나간 칸을 바꾼다. 물결 빛이 차올라 가장 밝은 자리다.
    private float WaveSwapLag => null != waveLook ? Mathf.Max(0.05f, waveLook.riseWidth) : 1.2f;
    private float WaveWobble => null != waveLook ? Mathf.Max(0f, waveLook.frontWobble) : 0f;

    // _wave 앞머리가 월드 _center 칸을 지나간 거리(땅 거리, 아직 안 닿았으면 0 이하). 숨결 셰이더와 같은 흔들림으로 굽이친다.
    private float GetWavePassed(StageWave _wave, Vector2 _center)
    {
        Vector2 offset = _center - _wave.origin;
        offset.y *= 2f;
        float rough = _wave.radius - offset.magnitude;
        float wobble = WaveWobble;
        if (rough < -wobble - 0.01f || null == waveLook) return rough;

        return rough - StageForestBreath.FrontWobble(waveLook, _center);
    }

    // 지금 이 칸이 될 스테이지: 시작한 물결 중 앞머리가 지나간(또는 끝난) 가장 늦은 물결의 스테이지.
    private int GetWaveStage(int _x, int _row)
    {
        if (null == stageWaves) return 0;

        Vector2 center = CellCenterFast(_x, -_row);
        float lag = WaveSwapLag;
        for (int k = stageWaves.Length - 1; k >= 1; k--)
        {
            StageWave wave = stageWaves[k];
            if (false == wave.bStarted) continue;
            if (wave.bComplete || GetWavePassed(wave, center) >= lag) return k;
        }

        return 0;
    }

    // 만들어 둔 칸이면 깐 스테이지, 아니면 지금 깔 스테이지.
    private int GetCellStageNow(int _x, int _row)
    {
        int i = _x - roadMinX;
        if (i >= 0 && i < rowPositions.Length && rowCells.TryGetValue(_row, out RowCells cells)) return cells.stage[i];
        return GetWaveStage(_x, _row);
    }

    // 물결을 넓히고, 앞머리가 지나간 칸을 새 스테이지로 바꾼다. 차가 달린 거리만큼 반지름을 더해 물결이 늘 차보다 앞서 퍼진다.
    private void UpdateWaves(float _viewRow)
    {
        float driven = float.IsNaN(lastWaveViewRow) ? 0f : Mathf.Max(0f, _viewRow - lastWaveViewRow) * PlaneRowLength;
        lastWaveViewRow = _viewRow;
        if (false == bRoadActive || null == stageWaves) return;

        bool bAny = false;
        for (int k = 1; k < stageWaves.Length; k++)
        {
            StageWave wave = stageWaves[k];
            if (false == wave.bStarted || wave.bComplete) continue;

            wave.radius += Time.deltaTime * transitionWaveSpeed + driven;
            // 만들어 둔 범위의 가장 먼 모서리까지 앞머리가 다 지나갔으면 끝(그 뒤 만드는 줄은 처음부터 이 스테이지).
            if (wave.radius - WaveWobble - WaveSwapLag > GetBuiltReach(wave.origin) + 1f || Time.time - wave.startTime > WaveMaxSeconds)
            {
                wave.bComplete = true;
            }
            bAny = true;
        }

        if (false == bAny) return;

        Camera cam = Camera.main;
        if (null != cam)
        {
            float halfHeight = cam.orthographicSize + WaveViewMargin;
            float halfWidth = cam.orthographicSize * cam.aspect + WaveViewMargin;
            Vector3 c = cam.transform.position;
            waveViewRect = Rect.MinMaxRect(c.x - halfWidth, c.y - halfHeight, c.x + halfWidth, c.y + halfHeight);
        }
        else
        {
            waveViewRect = Rect.zero;
        }

        int top = 0;
        for (int k = stageWaves.Length - 1; k >= 1; k--)
        {
            if (stageWaves[k].bStarted) { top = k; break; }
        }

        for (int row = builtMinRow; row <= builtMaxRow; row++)
        {
            if (false == rowCells.TryGetValue(row, out RowCells cells) || cells.uniformStage == top) continue;
            FlipRowCells(row, cells);
        }
    }

    // 만들어 둔 칸 범위(평행사변형)에서 _origin과 가장 먼 모서리까지의 땅 거리.
    private float GetBuiltReach(Vector2 _origin)
    {
        float reach = 0f;
        reach = Mathf.Max(reach, PlaneDistance(CellCenterFast(roadMinX, -builtMinRow), _origin));
        reach = Mathf.Max(reach, PlaneDistance(CellCenterFast(roadMaxX, -builtMinRow), _origin));
        reach = Mathf.Max(reach, PlaneDistance(CellCenterFast(roadMinX, -builtMaxRow), _origin));
        reach = Mathf.Max(reach, PlaneDistance(CellCenterFast(roadMaxX, -builtMaxRow), _origin));
        return reach;
    }

    private static float PlaneDistance(Vector2 _a, Vector2 _b)
    {
        Vector2 d = _a - _b;
        d.y *= 2f;
        return d.magnitude;
    }

    // _row 줄에서 지금 될 스테이지가 깐 스테이지와 다른 칸만 다시 만든다(걷은 칸의 장식·나무·갈대는 돌려준다).
    private void FlipRowCells(int _row, RowCells _cells)
    {
        waveFlipIndices.Clear();
        waveFlipTargets.Clear();
        int uniform = -2;
        for (int i = 0; i < rowPositions.Length; i++)
        {
            int target = GetWaveStage(roadMinX + i, _row);
            if (target != _cells.stage[i])
            {
                waveFlipIndices.Add(i);
                waveFlipTargets.Add((byte)target);
            }

            if (-2 == uniform) uniform = target;
            else if (uniform != target) uniform = -1;
        }
        _cells.uniformStage = uniform;
        if (0 == waveFlipIndices.Count) return;

        int cellY = -_row;
        for (int i = 0; i < rowPositions.Length; i++) rowPositions[i] = new Vector3Int(roadMinX + i, cellY, 0);
        for (int s = 0; s < layers.Length; s++)
        {
            layers[s].ResetRow();
            waveClearCells[s].Clear();
            waveAddCells[s].Clear();
        }

        int mask = rowLayerMasks.TryGetValue(_row, out int oldMask) ? oldMask : 0;
        for (int f = 0; f < waveFlipIndices.Count; f++)
        {
            int i = waveFlipIndices[f];
            int from = _cells.stage[i];
            int to = waveFlipTargets[f];

            Vector3Int cell = rowPositions[i];
            // 칸은 물결 빛 띠가 가장 밝은 자리에서 통째로 바뀐다(타일은 늘 불투명하게 둔다).
            ReleaseCellObjects(_cells, i, from, new Vector2Int(cell.x, cellY));
            waveClearCells[from].Add(i);

            BuildCell(layers[to], i, cell, _row, _cells);
            _cells.stage[i] = (byte)to;
            waveAddCells[to].Add(i);
            mask |= 1 << to;

            // 화면 안 새 나무는 본편 묘목이 다 자랄 때처럼 튕기며 커지고, 물결 빛 색으로 은은하게 빛났다 잦아든다.
            TreeView tree = _cells.tree[i];
            if (null != tree && null != tree.visual && waveViewRect.Contains(CellCenterFast(cell.x, cell.y)))
            {
                if (null != tree.sapling) tree.sapling.AnimateSaplingVE(false);
                if (null != waveLook && null != treeGlowCurve && treeGlowSeconds > 0f)
                {
                    tree.visual.PlayTintFlash(waveLook.groundGlowColor, treeGlowSeconds);
                    TreeFlashSystem.Begin(tree.visual, treeGlowCurve, treeGlowSeconds);
                }
            }
        }

        for (int s = 0; s < layers.Length; s++) layers[s].ApplyCells(rowPositions, waveClearCells[s], true);
        for (int s = 0; s < layers.Length; s++) layers[s].ApplyCells(rowPositions, waveAddCells[s], false);
        rowLayerMasks[_row] = mask;
    }

    // 칸 하나에 띄운 장식·나무·갈대를 돌려준다.
    private void ReleaseCellObjects(RowCells _cells, int _index, int _stage, Vector2Int _cell)
    {
        MarkConstellationCell(_cell.x, -_cell.y);

        Component deco = _cells.deco[_index];
        if (null != deco)
        {
            EndingBiomeLayer layer = GetLayer(_stage);
            if (null != layer && null != layer.Generator) layer.Generator.Despawn(deco);
            _cells.deco[_index] = null;
        }

        TreeView tree = _cells.tree[_index];
        if (null != tree)
        {
            ReleaseTree(tree);
            _cells.tree[_index] = null;
        }

        for (int r = reedEntries.Count - 1; r >= 0; r--)
        {
            ReedEntry reed = reedEntries[r];
            if (reed.cell != _cell) continue;

            EndingBiomeLayer layer = GetLayer(reed.stage);
            if (null != layer && null != layer.Generator) layer.Generator.Despawn(reed.obj);
            reedEntries.RemoveAt(r);
        }
    }

    private RowCells RentRowCells()
    {
        int width = rowPositions.Length;
        RowCells cells = rowCellsPool.Count > 0 ? rowCellsPool.Pop() : new RowCells
        {
            stage = new byte[width],
            deco = new Component[width],
            tree = new TreeView[width],
        };
        System.Array.Clear(cells.stage, 0, width);
        System.Array.Clear(cells.deco, 0, width);
        System.Array.Clear(cells.tree, 0, width);
        cells.uniformStage = -1;
        return cells;
    }

    private void ResetWaves()
    {
        if (null == stageWaves) return;
        for (int k = 0; k < stageWaves.Length; k++)
        {
            stageWaves[k].bStarted = false;
            stageWaves[k].bComplete = false;
            stageWaves[k].radius = 0f;
        }
    }

    #endregion

    #region Water

    // 이 줄의 칸에 웅덩이를 둘 수 있는 정도(0~1). 경계 앞뒤 여유 안이면 0이고, 여유에서 멀어지며 1까지 커진다.
    private float GetWaterRowAllowance(int _row)
    {
        int stage = GetRowStage(_row);
        EndingBiomeLayer layer = GetLayer(stage);
        if (null == layer || null == layer.Data || null == layer.Data.WaterTile) return 0f;

        float distance = float.MaxValue;
        if (stage > 0)
        {
            int after = stageStartRows[stage] + stageBandRows + waterMarginRows;
            distance = Mathf.Min(distance, _row - after);
        }

        if (stage + 1 < stageStartRows.Length && NotPlanned != stageStartRows[stage + 1])
        {
            int before = stageStartRows[stage + 1] - waterMarginRows;
            distance = Mathf.Min(distance, before - 1 - _row);
        }

        if (distance < 0f) return 0f;
        return Mathf.Clamp01((distance + 1f) / Mathf.Max(1, waterFadeRows));
    }

    private bool[] RentWaterRow()
    {
        bool[] row = waterRowPool.Count > 0 ? waterRowPool.Pop() : new bool[rowPositions.Length];
        System.Array.Clear(row, 0, row.Length);
        return row;
    }

    // 노이즈 판정 물 칸(이 줄을 처음 볼 때 한 번 정하고 다시 바꾸지 않는다).
    private bool[] GetRawWaterRow(int _row)
    {
        if (rawWaterRows.TryGetValue(_row, out bool[] row)) return row;

        row = RentWaterRow();
        float rowAllowance = GetWaterRowAllowance(_row);
        if (rowAllowance > 0f)
        {
            int cellY = -_row;
            float pondRow = GetGuaranteedPondRow(GetRowStage(_row));
            for (int i = 0; i < row.Length; i++)
            {
                int x = roadMinX + i;
                int ax = Mathf.Abs(x);
                // 길 옆과 만드는 범위의 끝(화면 밖)에는 두지 않는다. 길 쪽으로 다가가며 웅덩이가 작아진다.
                if (ax < waterRoadClearX || x <= roadMinX + 1 || x >= roadMaxX - 1) continue;

                float allowance = rowAllowance * Mathf.Clamp01((ax - waterRoadClearX + 1f) / 4f);
                float threshold = waterThreshold * allowance;

                // 반드시 두는 웅덩이: 가운데에 가까울수록 기준을 올려 노이즈와 상관없이 물이 되게 한다(가장자리는 노이즈 모양을 따른다).
                if (guaranteedPondRadius > 0f && pondRow > float.MinValue)
                {
                    float dx = x - guaranteedPondX;
                    float dr = _row - pondRow;
                    float t = 1f - (dx * dx + dr * dr) / (guaranteedPondRadius * guaranteedPondRadius);
                    if (t > 0f) threshold = Mathf.Max(threshold, allowance * Mathf.Lerp(0.4f, 1f, t));
                }

                row[i] = WaterNoise(x, cellY) < threshold;
            }
        }

        rawWaterRows[_row] = row;
        return row;
    }

    // _stage 스테이지에 반드시 두는 웅덩이 가운데 줄(그 스테이지 순수 구간 시작 + guaranteedPondRowOffset). 정할 수 없으면 float.MinValue.
    // 스테이지 시작 줄은 그 스테이지 줄을 만들기 전에 잠기므로 웅덩이 자리가 중간에 바뀌지 않는다.
    private float GetGuaranteedPondRow(int _stage)
    {
        if (_stage < 0 || null == stageStartRows || _stage >= stageStartRows.Length) return float.MinValue;
        if (0 == _stage) return guaranteedPondRowOffset;

        int start = stageStartRows[_stage];
        if (NotPlanned == start) return float.MinValue;
        return start + stageBandRows + guaranteedPondRowOffset;
    }

    // 본편 GenerateNoiseMap처럼 좌표를 구부린 노이즈로 물감 번진 듯한 웅덩이 모양을 만든다.
    private float WaterNoise(int _x, int _y)
    {
        float nx = _x * waterNoiseScale + 211.3f;
        float ny = _y * waterNoiseScale + 97.7f;
        float warpX = Mathf.PerlinNoise(nx * 0.5f + 11.1f, ny * 0.5f + 11.1f) - 0.5f;
        float warpY = Mathf.PerlinNoise(nx * 0.5f + 22.2f, ny * 0.5f + 22.2f) - 0.5f;
        float baseVal = Mathf.PerlinNoise(nx + warpX * 1.5f, ny + warpY * 1.5f);
        float detailVal = Mathf.PerlinNoise(nx * 2f + 51.7f, ny * 2f + 51.7f);
        return baseVal * 0.85f + detailVal * 0.15f;
    }

    private bool IsRawWater(int _x, int _row)
    {
        int i = _x - roadMinX;
        if (i < 0 || i >= rowPositions.Length) return false;
        return GetRawWaterRow(_row)[i];
    }

    // 상하좌우가 모두 물인 칸(열림 연산의 깎기).
    private bool IsErodedWater(int _x, int _row)
    {
        return IsRawWater(_x, _row) && IsRawWater(_x + 1, _row) && IsRawWater(_x - 1, _row)
            && IsRawWater(_x, _row + 1) && IsRawWater(_x, _row - 1);
    }

    // 최종 물 칸 줄. 깎은 칸을 다시 넓혀(열림 연산) 한 칸 폭 물길·자투리를 걷어낸다.
    private bool[] GetWaterRow(int _row)
    {
        if (waterRows.TryGetValue(_row, out bool[] row)) return row;

        row = RentWaterRow();
        for (int i = 0; i < row.Length; i++)
        {
            int x = roadMinX + i;
            if (false == IsRawWater(x, _row)) continue;

            row[i] = IsErodedWater(x, _row) || IsErodedWater(x + 1, _row) || IsErodedWater(x - 1, _row)
                || IsErodedWater(x, _row + 1) || IsErodedWater(x, _row - 1);
        }

        waterRows[_row] = row;
        return row;
    }

    private bool IsWater(int _x, int _row)
    {
        int i = _x - roadMinX;
        if (i < 0 || i >= rowPositions.Length) return false;
        return GetWaterRow(_row)[i];
    }

    // 셀 좌표(x, y) 기준 이웃 판정. 줄 = -y.
    private bool IsWaterCell(int _x, int _y) => IsWater(_x, -_y);
    private bool IsLandCell(int _x, int _y) => false == IsWater(_x, -_y);

    private bool IsShoreCell(int _x, int _y)
    {
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if ((dx != 0 || dy != 0) && IsWaterCell(_x + dx, _y + dy)) return true;
            }
        }

        return false;
    }

    private bool IsWaterAround(int _x, int _y, int _radius)
    {
        for (int dy = -_radius; dy <= _radius; dy++)
        {
            for (int dx = -_radius; dx <= _radius; dx++)
            {
                if (false == IsWaterCell(_x + dx, _y + dy)) return false;
            }
        }

        return true;
    }

    // 지나간 줄의 물 지도를 풀로 돌린다.
    private void TrimWaterRows(int _minRow)
    {
        TrimWaterRows(rawWaterRows, _minRow);
        TrimWaterRows(waterRows, _minRow);
    }

    private void TrimWaterRows(Dictionary<int, bool[]> _rows, int _minRow)
    {
        waterRowKeys.Clear();
        foreach (KeyValuePair<int, bool[]> pair in _rows)
        {
            if (pair.Key < _minRow) waterRowKeys.Add(pair.Key);
        }

        for (int i = 0; i < waterRowKeys.Count; i++)
        {
            waterRowPool.Push(_rows[waterRowKeys[i]]);
            _rows.Remove(waterRowKeys[i]);
        }
    }

    private void ClearWaterRows()
    {
        TrimWaterRows(int.MaxValue);
    }

    // 본편 TileMapGenerator.GetWaterTile과 같은 규칙(땅과 맞닿은 변에 따라 테두리 타일).
    private TileBase GetWaterTile(StageTileDataSO _data, int _x, int _y)
    {
        int mask = 0;
        if (IsLandCell(_x + 1, _y)) mask |= 1;  // RU
        if (IsLandCell(_x, _y - 1)) mask |= 2;  // RD
        if (IsLandCell(_x, _y + 1)) mask |= 4;  // LU
        if (IsLandCell(_x - 1, _y)) mask |= 8;  // LD

        switch (mask)
        {
            case 1: return _data.WaterTileBorderRU;
            case 2: return _data.WaterTileBorderRD;
            case 3: return _data.WaterTileBorderRURD;
            case 4: return _data.WaterTileBorderLU;
            case 5: return _data.WaterTileBorderRULU;
            case 6: return _data.WaterTileBorderRDLU;
            case 7: return _data.WaterTileBorderRURDLU;
            case 8: return _data.WaterTileBorderLD;
            case 9: return _data.WaterTileBorderRULD;
            case 10: return _data.WaterTileBorderRDLD;
            case 11: return _data.WaterTileBorderRURDLD;
            case 12: return _data.WaterTileBorderLULD;
            case 13: return _data.WaterTileBorderRULULD;
            case 14: return _data.WaterTileBorderRDLULD;
            case 15: return _data.WaterTileBorderAll;
            default: return _data.WaterTile;
        }
    }

    // 본편 TileMapGenerator.GetWaterCornerTile과 같은 규칙(대각선만 땅인 모서리).
    private TileBase GetWaterCornerTile(StageTileDataSO _data, int _x, int _y)
    {
        int cornerMask = 0;
        if (IsLandCell(_x + 1, _y + 1) && false == IsLandCell(_x + 1, _y) && false == IsLandCell(_x, _y + 1)) cornerMask |= 1;  // U
        if (IsLandCell(_x + 1, _y - 1) && false == IsLandCell(_x + 1, _y) && false == IsLandCell(_x, _y - 1)) cornerMask |= 2;  // R
        if (IsLandCell(_x - 1, _y - 1) && false == IsLandCell(_x, _y - 1) && false == IsLandCell(_x - 1, _y)) cornerMask |= 4;  // D
        if (IsLandCell(_x - 1, _y + 1) && false == IsLandCell(_x, _y + 1) && false == IsLandCell(_x - 1, _y)) cornerMask |= 8;  // L

        switch (cornerMask)
        {
            case 1: return _data.WaterTileCornerU;
            case 2: return _data.WaterTileCornerR;
            case 3: return _data.WaterTileCornerUR;
            case 4: return _data.WaterTileCornerD;
            case 5: return _data.WaterTileCornerUD;
            case 6: return _data.WaterTileCornerRD;
            case 7: return _data.WaterTileCornerURD;
            case 8: return _data.WaterTileCornerL;
            case 9: return _data.WaterTileCornerUL;
            case 10: return _data.WaterTileCornerRL;
            case 11: return _data.WaterTileCornerURL;
            case 12: return _data.WaterTileCornerDL;
            case 13: return _data.WaterTileCornerUDL;
            case 14: return _data.WaterTileCornerRDL;
            case 15: return _data.WaterTileCornerAll;
            default: return null;
        }
    }

    // 본편 TileMapGenerator.ApplyTiles의 물 칸 처리와 같다: 물(테두리)·모서리·스텐실·블룸 물 장식, 깊은 물이면 물 장식 타일.
    private Component BuildWaterCell(EndingBiomeLayer _layer, int _index, Vector3Int _cell)
    {
        StageTileDataSO data = _layer.Data;
        int x = _cell.x;
        int y = _cell.y;

        _layer.RowWater[_index] = GetWaterTile(data, x, y);
        _layer.RowWaterCorner[_index] = GetWaterCornerTile(data, x, y);
        _layer.RowWaterStencil[_index] = data.StencilTile;
        _layer.bRowWater = true;
        _layer.bRowUsed = true;

        List<TileBase> bloomWaterDecos = data.BloomWaterDecoTiles;
        if (null != bloomWaterDecos && bloomWaterDecos.Count > 0
            && (false == data.UseBloomWaterDecoDensity || Hash(x, y, 20) < data.BloomWaterDecoDensity))
        {
            _layer.RowBloomWaterDeco[_index] = bloomWaterDecos[Mathf.Min(bloomWaterDecos.Count - 1, (int)(Hash(x, y, 21) * bloomWaterDecos.Count))];
        }

        if (false == IsWaterAround(x, y, 1)) return null;

        List<TileBase> waterDecos = data.WaterDecoTiles;
        if (null != waterDecos && waterDecos.Count > 0 && Hash(x, y, 22) < data.WaterDecoDensity)
        {
            _layer.RowWaterDeco[_index] = waterDecos[Mathf.Min(waterDecos.Count - 1, (int)(Hash(x, y, 23) * waterDecos.Count))];
        }

        // 물 장식(연잎 등)은 그림이 물가에 걸치지 않도록 둘레 2칸이 모두 물인 칸에만 띄운다.
        if (null != _layer.Generator && null != data.WaterAnimatedObjPrefabs && data.WaterAnimatedObjPrefabs.Count > 0
            && Hash(x, y, 24) < waterAnimatedObjChance && IsWaterAround(x, y, 2))
        {
            return _layer.Generator.SpawnWaterAnimatedObj(ObjectPosition(_cell));
        }

        return null;
    }

    #endregion

    #region Shore reeds

    // 물가 갈대. 본편 TileMapGenerator.PlaceShoreReeds와 같은 규칙으로 놓는다(같은 상수·같은 무리 고르기).
    // 본편은 맵 전체를 한 번에 보지만 엔딩 길은 줄마다 이어지므로, 웅덩이 하나가 모두 정해진 뒤(웅덩이가 물 지도를 정해 둔
    // 맨 앞줄에 닿지 않을 때) 그 웅덩이의 갈대를 한꺼번에 놓는다. 앞줄은 차보다 rowsAhead만큼 앞이라 놓는 모습은 보이지 않는다.
    // 엔딩 웅덩이는 모두 맵 끝에 닿지 않는 웅덩이라 바다 규칙(clusterDensity)은 쓰지 않는다.
    // 본편은 갈대를 물 장식(연잎 등) 자리와 겹치지 않게 놓는데, 엔딩 물 장식은 둘레 2칸이 모두 물인 칸에만 떠서 물가 칸과 겹치지 않는다.
    private const int ShoreReedMaxClusterCells = 8;
    private const float ShoreReedAlongJitter = 0.06f;
    private const float ShoreReedTouchX = 0.6f;
    private const float ShoreReedTouchY = 0.35f;
    private const int ShoreReedCandidatesPerPick = 12;
    private const int ShoreReedMaxRandomTries = 64;
    private const int TilePixelWidth = 32;
    private const float WaterSurfaceOffsetPixels = 1f;
    // 이만큼 뒤로 밀린 줄의 웅덩이는 앞줄까지 이어져도 아는 만큼으로 놓는다(아주 긴 웅덩이 때문에 멈추지 않게).
    private const int ShoreReedForceRows = 24;

    private struct ShoreReedSeed
    {
        public Vector2 position;
        public int row;
    }

    // 이 줄 앞까지는 웅덩이를 다 살펴봤다.
    private int shoreReedScanRow = int.MinValue;
    private readonly Dictionary<int, bool[]> shoreReedVisitedRows = new Dictionary<int, bool[]>();
    private readonly Queue<Vector2Int> shoreReedQueue = new Queue<Vector2Int>();
    private readonly List<Vector2Int> shoreReedComponent = new List<Vector2Int>(128);
    private readonly List<Vector2Int> shoreReedCells = new List<Vector2Int>(64);
    private readonly HashSet<Vector2Int> shoreReedEligible = new HashSet<Vector2Int>();
    private readonly List<Vector2Int> shoreReedClusterCells = new List<Vector2Int>(ShoreReedMaxClusterCells);
    private readonly List<ShoreReedSeed> shoreReedClusterSeeds = new List<ShoreReedSeed>(32);
    private readonly List<Vector2> shoreReedClusterReeds = new List<Vector2>(16);
    private readonly List<int> shoreReedRowKeys = new List<int>();

    // 물 지도를 정해 둔 줄(builtMaxRow + WaterLookAheadRows)까지 다 정해진 웅덩이에 갈대를 놓는다.
    private void UpdateShoreReeds()
    {
        int knownMax = builtMaxRow + WaterLookAheadRows;
        if (shoreReedScanRow < builtMinRow) shoreReedScanRow = builtMinRow;

        while (shoreReedScanRow < knownMax)
        {
            bool bForce = shoreReedScanRow < builtMaxRow - ShoreReedForceRows;
            if (false == ScanShoreReedRow(shoreReedScanRow, knownMax, bForce)) break;
            shoreReedScanRow++;
        }

        // 지나간 줄의 기록은 버린다.
        shoreReedRowKeys.Clear();
        foreach (KeyValuePair<int, bool[]> pair in shoreReedVisitedRows)
        {
            if (pair.Key < builtMinRow) shoreReedRowKeys.Add(pair.Key);
        }
        for (int i = 0; i < shoreReedRowKeys.Count; i++) shoreReedVisitedRows.Remove(shoreReedRowKeys[i]);

        for (int i = shoreReedClusterSeeds.Count - 1; i >= 0; i--)
        {
            if (shoreReedClusterSeeds[i].row < builtMinRow - ShoreReedMaxClusterCells) shoreReedClusterSeeds.RemoveAt(i);
        }

        // 지나간 줄의 갈대는 더 바뀌지 않으므로 기록만 버린다(갈대는 생성기 컬링이 끄고 오솔길을 걷을 때 한꺼번에 돌려받는다).
        for (int i = reedEntries.Count - 1; i >= 0; i--)
        {
            if (-reedEntries[i].cell.y < builtMinRow) reedEntries.RemoveAt(i);
        }
    }

    private void ClearShoreReeds()
    {
        reedEntries.Clear();
        shoreReedScanRow = int.MinValue;
        shoreReedVisitedRows.Clear();
        shoreReedClusterSeeds.Clear();
    }

    private bool[] GetShoreReedVisitedRow(int _row)
    {
        if (false == shoreReedVisitedRows.TryGetValue(_row, out bool[] row))
        {
            row = new bool[rowPositions.Length];
            shoreReedVisitedRows[_row] = row;
        }
        return row;
    }

    // _row 줄에서 시작하는 웅덩이를 모두 살핀다. 앞줄(_knownMax)까지 이어져 아직 다 정해지지 않은 웅덩이가 있으면 false(다음에 다시 본다).
    private bool ScanShoreReedRow(int _row, int _knownMax, bool _bForce)
    {
        bool[] visited = GetShoreReedVisitedRow(_row);
        for (int i = 0; i < rowPositions.Length; i++)
        {
            int x = roadMinX + i;
            if (visited[i] || false == IsWater(x, _row)) continue;

            // 웅덩이(4방향으로 이어진 물 덩어리)를 모은다. 정해 둔 줄 밖으로는 넘어가지 않는다.
            shoreReedComponent.Clear();
            shoreReedQueue.Clear();
            shoreReedQueue.Enqueue(new Vector2Int(x, _row));
            visited[i] = true;
            bool bOpen = false;
            while (shoreReedQueue.Count > 0)
            {
                Vector2Int cell = shoreReedQueue.Dequeue();
                shoreReedComponent.Add(cell);
                if (cell.y >= _knownMax) bOpen = true;

                TryEnqueueShoreReedCell(cell.x + 1, cell.y, _knownMax);
                TryEnqueueShoreReedCell(cell.x - 1, cell.y, _knownMax);
                TryEnqueueShoreReedCell(cell.x, cell.y + 1, _knownMax);
                TryEnqueueShoreReedCell(cell.x, cell.y - 1, _knownMax);
            }

            if (bOpen && false == _bForce)
            {
                // 다음에 다시 모으도록 표시를 되돌린다.
                for (int c = 0; c < shoreReedComponent.Count; c++)
                {
                    Vector2Int cell = shoreReedComponent[c];
                    GetShoreReedVisitedRow(cell.y)[cell.x - roadMinX] = false;
                }
                return false;
            }

            PlaceShoreReedsInPond();
        }
        return true;
    }

    private void TryEnqueueShoreReedCell(int _x, int _row, int _knownMax)
    {
        if (_row < builtMinRow || _row > _knownMax) return;
        int i = _x - roadMinX;
        if (i < 0 || i >= rowPositions.Length) return;

        bool[] visited = GetShoreReedVisitedRow(_row);
        if (visited[i] || false == IsWater(_x, _row)) return;

        visited[i] = true;
        shoreReedQueue.Enqueue(new Vector2Int(_x, _row));
    }

    // 모은 웅덩이 하나에 본편처럼 무리 수를 정하고, 놓인 무리에서 가장 먼 물가 칸부터 무리를 놓는다.
    private void PlaceShoreReedsInPond()
    {
        if (0 == shoreReedComponent.Count) return;

        Vector2Int first = shoreReedComponent[0];
        EndingBiomeLayer layer = GetLayer(GetCellStageNow(first.x, first.y));
        if (null == layer || null == layer.Data || null == layer.Generator) return;

        ShoreReedSettings settings = layer.Data.ShoreReeds;
        if (null == settings || false == settings.enabled || null == settings.prefab || settings.pondClusterDensity <= 0f) return;

        // 육지를 등진 물 칸(뒤쪽 +u 또는 +v 이웃이 육지이고, 앞쪽 -u·-v·대각선 앞 이웃은 물)만 쓴다. 셀 좌표 y = -줄.
        shoreReedCells.Clear();
        shoreReedEligible.Clear();
        for (int c = 0; c < shoreReedComponent.Count; c++)
        {
            Vector2Int cell = shoreReedComponent[c];
            int x = cell.x;
            int y = -cell.y;
            if (false == IsLandCell(x + 1, y) && false == IsLandCell(x, y + 1)) continue;
            if (IsLandCell(x - 1, y) || IsLandCell(x, y - 1) || IsLandCell(x - 1, y - 1)) continue;

            Vector2Int eligible = new Vector2Int(x, y);
            shoreReedCells.Add(eligible);
            shoreReedEligible.Add(eligible);
        }
        if (0 == shoreReedCells.Count) return;

        bool bFlip = false;
        WindGustSettings wind = layer.Data.WindGust;
        if (settings.flipToWind && null != wind && wind.enabled) bFlip = wind.direction.x > 0f;

        float spacingSq = settings.minClusterSpacing * settings.minClusterSpacing;
        int target = ComputeDistributedCount(shoreReedComponent.Count, settings.pondClusterDensity);
        int placedClusters = 0;
        while (placedClusters < target && shoreReedCells.Count > 0)
        {
            int bestIdx = -1;
            float bestScore = -1f;
            int valid = 0;
            for (int t = 0; t < ShoreReedMaxRandomTries && valid < ShoreReedCandidatesPerPick && shoreReedCells.Count > 0; t++)
            {
                int idx = Random.Range(0, shoreReedCells.Count);
                float score = GetShoreReedSeedScore(shoreReedCells[idx]);
                if (score < spacingSq)
                {
                    if (bestIdx == shoreReedCells.Count - 1) bestIdx = idx;
                    RemoveShoreReedCandidateAt(idx);
                    continue;
                }

                valid++;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestIdx = idx;
                }
            }
            if (bestIdx < 0)
            {
                for (int idx = shoreReedCells.Count - 1; idx >= 0; idx--)
                {
                    float score = GetShoreReedSeedScore(shoreReedCells[idx]);
                    if (score < spacingSq)
                    {
                        if (bestIdx == shoreReedCells.Count - 1) bestIdx = idx;
                        RemoveShoreReedCandidateAt(idx);
                        continue;
                    }
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestIdx = idx;
                    }
                }
            }
            if (bestIdx < 0) break;

            Vector2Int seed = shoreReedCells[bestIdx];
            RemoveShoreReedCandidateAt(bestIdx);

            if (PlaceShoreReedCluster(layer, seed, settings, bFlip) > 0)
            {
                shoreReedClusterSeeds.Add(new ShoreReedSeed { position = GetShoreReedCellCenter(seed), row = -seed.y });
                placedClusters++;
            }
        }
    }

    // 본편 ComputeDistributedCount와 같다(기댓값의 소수부를 확률로 올리고, 최소 1개).
    private static int ComputeDistributedCount(int _poolSize, float _density)
    {
        if (_poolSize <= 0 || _density <= 0f) return 0;

        float expected = _poolSize * _density;
        int intPart = Mathf.FloorToInt(expected);
        float frac = expected - intPart;
        if (Random.value < frac) intPart++;
        if (intPart <= 0) intPart = 1;
        return Mathf.Min(intPart, _poolSize);
    }

    private void RemoveShoreReedCandidateAt(int _idx)
    {
        int last = shoreReedCells.Count - 1;
        shoreReedCells[_idx] = shoreReedCells[last];
        shoreReedCells.RemoveAt(last);
    }

    private float GetShoreReedSeedScore(Vector2Int _cell)
    {
        Vector2 pos = GetShoreReedCellCenter(_cell);
        float best = float.MaxValue;
        for (int k = 0; k < shoreReedClusterSeeds.Count; k++)
        {
            float d = (shoreReedClusterSeeds[k].position - pos).sqrMagnitude;
            if (d < best) best = d;
        }
        return best;
    }

    // 본편 PlaceShoreReedCluster와 같다. 무리 칸은 이 웅덩이의 물가 칸으로만 잇는다.
    private int PlaceShoreReedCluster(EndingBiomeLayer _layer, Vector2Int _seed, ShoreReedSettings _settings, bool _bFlip)
    {
        int minCount = Mathf.Max(1, Mathf.Min(_settings.clusterSizeMin, _settings.clusterSizeMax));
        int maxCount = Mathf.Max(minCount, _settings.clusterSizeMax);
        int count = Random.Range(minCount, maxCount + 1);

        shoreReedClusterCells.Clear();
        shoreReedClusterCells.Add(_seed);
        shoreReedClusterReeds.Clear();
        for (int head = 0; head < shoreReedClusterCells.Count && shoreReedClusterReeds.Count < count; head++)
        {
            Vector2Int cell = shoreReedClusterCells[head];
            if (false == AddShoreReedSlots(cell, _settings)) continue;
            if (shoreReedClusterCells.Count >= ShoreReedMaxClusterCells) continue;

            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    // 화면 가로로 한 칸(1월드) 떨어진 대각선 이웃(+u-v, -u+v)은 갈대가 끊겨 보이므로 잇지 않는다.
                    if (dx == 0 && dy == 0) continue;
                    if (dx == -dy) continue;
                    Vector2Int n = new Vector2Int(cell.x + dx, cell.y + dy);
                    if (shoreReedEligible.Contains(n) && false == shoreReedClusterCells.Contains(n) && shoreReedClusterCells.Count < ShoreReedMaxClusterCells)
                    {
                        shoreReedClusterCells.Add(n);
                    }
                }
            }
        }

        if (shoreReedClusterReeds.Count < minCount) return 0;

        // 무리 첫 칸이 이미 다른 스테이지로 바뀌었으면 두지 않는다(웅덩이 한쪽만 전환 물결이 지나간 경우).
        int stage = System.Array.IndexOf(layers, _layer);
        if (GetCellStageNow(_seed.x, -_seed.y) != stage) return 0;

        int placed = Mathf.Min(count, shoreReedClusterReeds.Count);
        for (int r = 0; r < placed; r++)
        {
            GameObject reed = _layer.Generator.SpawnShoreReed(_settings.prefab, shoreReedClusterReeds[r], _settings.material, _bFlip);
            if (null != reed) reedEntries.Add(new ReedEntry { obj = reed.transform, cell = _seed, stage = stage });
        }
        return placed;
    }

    // 본편 AddShoreReedSlots와 같다(물 장식 겹침 확인은 위 설명대로 뺀다).
    private bool AddShoreReedSlots(Vector2Int _cell, ShoreReedSettings _settings)
    {
        int x = _cell.x;
        int y = _cell.y;
        bool bLandU = IsLandCell(x + 1, y);
        bool bLandV = IsLandCell(x, y + 1);
        float lo = Mathf.Min(_settings.shoreOffsetRange.x, _settings.shoreOffsetRange.y);
        float hi = Mathf.Max(_settings.shoreOffsetRange.x, _settings.shoreOffsetRange.y);
        float half = Mathf.Max(0f, _settings.alongBankSpacing) * 0.5f;

        Vector2 first = default;
        for (int s = 0; s < 2; s++)
        {
            float along = (s == 0 ? -half : half) + Random.Range(-ShoreReedAlongJitter, ShoreReedAlongJitter);
            float shore = Random.Range(lo, hi);
            float du;
            float dv;
            if (bLandU && bLandV)
            {
                du = s == 0 ? shore : -half;
                dv = s == 0 ? -half : shore;
            }
            else if (bLandU)
            {
                du = shore;
                dv = along;
            }
            else
            {
                du = along;
                dv = shore;
            }

            Vector2 pos = GetShoreReedPosition(x + du, y + dv);
            if (s == 0)
            {
                first = pos;
                continue;
            }

            if (false == AreShoreReedsTouching(first, pos)) return false;
            if (shoreReedClusterReeds.Count > 0)
            {
                bool bFirstTouches = IsTouchingPlacedShoreReed(first);
                if (false == bFirstTouches && false == IsTouchingPlacedShoreReed(pos)) return false;
                if (false == bFirstTouches)
                {
                    Vector2 tmp = first;
                    first = pos;
                    pos = tmp;
                }
            }
            shoreReedClusterReeds.Add(first);
            shoreReedClusterReeds.Add(pos);
        }
        return true;
    }

    private static bool AreShoreReedsTouching(Vector2 _a, Vector2 _b)
    {
        return Mathf.Abs(_a.x - _b.x) < ShoreReedTouchX && Mathf.Abs(_a.y - _b.y) < ShoreReedTouchY;
    }

    private bool IsTouchingPlacedShoreReed(Vector2 _pos)
    {
        for (int i = 0; i < shoreReedClusterReeds.Count; i++)
        {
            if (AreShoreReedsTouching(_pos, shoreReedClusterReeds[i])) return true;
        }
        return false;
    }

    private Vector2 GetShoreReedCellCenter(Vector2Int _cell)
    {
        return GetShoreReedPosition(_cell.x, _cell.y, false);
    }

    // 칸 좌표(수면 중심 기준) 자리를 월드로 옮겨 장식 픽셀 격자에 맞춘다(본편 waterGridOrigin·waterGridAxisU/V와 같은 식).
    private Vector2 GetShoreReedPosition(float _u, float _v, bool _bSnap = true)
    {
        Vector2 center = CellCenter(Vector3Int.zero);
        Vector2 axisU = CellCenter(new Vector3Int(1, 0, 0)) - center;
        Vector2 axisV = CellCenter(new Vector3Int(0, 1, 0)) - center;
        float pw = grid.cellSize.x / TilePixelWidth;
        Vector2 p = center + new Vector2(0f, WaterSurfaceOffsetPixels * pw) + axisU * _u + axisV * _v;
        if (false == _bSnap) return p;
        return new Vector2(Mathf.Round(p.x / pw) * pw, Mathf.Round(p.y / pw) * pw);
    }

    private Vector2 CellCenter(Vector3Int _cell)
    {
        return null != groundTilemap ? groundTilemap.GetCellCenterWorld(_cell) : grid.GetCellCenterWorld(_cell);
    }

    #endregion

    #region Road

    /// <summary>차가 _row번째 줄에 있을 때 보이는 범위를 모두 만든다.</summary>
    public void BeginRoad(float _row)
    {
        EnsureLayers();

        // 길을 만들기 전에 정해 둔 스테이지 경계는 남긴다(ClearAll은 소풍 장면을 위해 경계를 지운다).
        int[] planned = (int[])stageStartRows.Clone();
        ClearAll();
        System.Array.Copy(planned, stageStartRows, planned.Length);

        bRoadActive = true;
        keepBehind = rowsBehindAtStart;
        int row = Mathf.FloorToInt(_row);
        builtMinRow = row - keepBehind;
        builtMaxRow = builtMinRow - 1;
        nextConstellationSite = FloorDiv(builtMinRow, Mathf.Max(1, constellationRowSpacing)) - 1;
        UpdateRoad(_row);
    }

    /// <summary>카메라가 내려온 뒤에는 뒤쪽을 덜 남긴다.</summary>
    public void ShrinkRoadBehind()
    {
        keepBehind = rowsBehind;
    }

    /// <summary>차(또는 카메라)가 있는 줄. 앞쪽 줄을 만들고, 뒤로 멀어진 줄을 지운다.</summary>
    public void UpdateRoad(float _row)
    {
        if (false == bRoadActive) return;

        int row = Mathf.FloorToInt(_row);
        while (builtMaxRow < row + rowsAhead)
        {
            builtMaxRow++;
            BuildRoadRow(builtMaxRow);
        }

        while (builtMinRow < row - keepBehind)
        {
            ClearRoadRow(builtMinRow);
            builtMinRow++;
        }

        UpdateShoreReeds();
        TrimWaterRows(builtMinRow - WaterLookAheadRows);
        RefreshWaterMaps();
        TrimConstellations();
        RefreshConstellations();
    }

    // _row번째 줄 = 셀 y가 -_row인 줄. 셀 x는 길을 가로지르는 방향이다.
    private void BuildRoadRow(int _row)
    {
        int cellY = -_row;
        RowCells cells = RentRowCells();
        EnsureConstellationSites(_row + ConstellationLookAheadRows);

        for (int s = 0; s < layers.Length; s++) layers[s].ResetRow();

        int uniform = -2;
        for (int i = 0; i < rowPositions.Length; i++)
        {
            int x = roadMinX + i;
            Vector3Int cell = new Vector3Int(x, cellY, 0);
            rowPositions[i] = cell;

            int stage = GetWaveStage(x, _row);
            cells.stage[i] = (byte)stage;
            if (-2 == uniform) uniform = stage;
            else if (uniform != stage) uniform = -1;

            BuildCell(layers[stage], i, cell, _row, cells);
        }
        cells.uniformStage = uniform;

        int mask = 0;
        for (int s = 0; s < layers.Length; s++)
        {
            if (false == layers[s].bRowUsed) continue;

            layers[s].ApplyRow(rowPositions, false);
            mask |= 1 << s;
        }

        rowLayerMasks[_row] = mask;
        rowCells[_row] = cells;

        ReleaseReedsOffStage(_row, cells);
    }

    // 갈대는 물 지도를 미리 정한 줄(아직 안 만든 줄)에도 놓이는데, 그 사이 전환 물결이 지나가면 줄이 다른 스테이지로
    // 만들어진다. 갈대를 걷는 곳(ReleaseCellObjects)은 이미 만든 줄을 뒤집을 때뿐이라, 줄을 만들 때도 같은 기준
    // (무리 첫 칸)으로 스테이지가 달라진 갈대를 걷는다.
    private void ReleaseReedsOffStage(int _row, RowCells _cells)
    {
        for (int r = reedEntries.Count - 1; r >= 0; r--)
        {
            ReedEntry reed = reedEntries[r];
            if (-reed.cell.y != _row) continue;

            int i = reed.cell.x - roadMinX;
            if (i < 0 || i >= _cells.stage.Length || _cells.stage[i] == reed.stage) continue;

            EndingBiomeLayer layer = GetLayer(reed.stage);
            if (null != layer && null != layer.Generator) layer.Generator.Despawn(reed.obj);
            reedEntries.RemoveAt(r);
        }
    }

    // 칸 하나를 _layer 스테이지로 만든다: 타일은 _layer의 줄 배열 _index 칸에 채우고(깔기는 부른 쪽), 장식·나무는 띄워 _cells에 적는다.
    private void BuildCell(EndingBiomeLayer _layer, int _index, Vector3Int _cell, int _row, RowCells _cells)
    {
        _cells.deco[_index] = null;
        _cells.tree[_index] = null;
        // 별 칸이면 스테이지가 바뀌었으니 그 별자리를 다시 본다(물·흙이 되어 별이 없어져도).
        MarkConstellationCell(_cell.x, _row);
        if (null == _layer.Data) return;

        int x = _cell.x;
        int cellY = _cell.y;
        int i = _index;
        bool bConstellationLayer = _layer == GetLayer(constellationStage);
        bool bStarCell = bConstellationLayer && constellationStarCells.ContainsKey(new Vector2Int(x, _row));
        bool bGroveCell = bConstellationLayer && false == bStarCell && constellationGroveCells.ContainsKey(new Vector2Int(x, _row));

        if (IsWater(x, _row))
        {
            _cells.deco[i] = BuildWaterCell(_layer, i, _cell);
            return;
        }

        _layer.bRowUsed = true;

        int ax = Mathf.Abs(x);
        bool bShore = IsShoreCell(x, cellY);
        bool bRoadSand = ax <= 1 || (2 == ax && Hash(x, cellY, 1) < roadEdgeSandChance);
        bool bSand = bRoadSand || bShore;
        // 차가 지나가는 칸(|x| <= 1)과 별자리 빈터(별 칸 포함)에는 바위를 두지 않는다.
        bool bLane = ax <= 1 || bStarCell || bGroveCell;

        _layer.RowGround[i] = PickGround(_layer.Data, bSand, x, cellY);
        // 물가 칸에는 본편처럼 육지 스텐실을 깐다(물 위 그림자·반사 가리기).
        if (bShore) _layer.RowGroundStencil[i] = _layer.Data.GroundStencilTile;

        DecorateCell(_layer, _cell, bSand, bShore, bLane, ref _layer.RowGround[i], ref _layer.RowDeco[i], ref _layer.RowBloomDeco[i], out bool bBlocked, out Component spawned);
        _cells.deco[i] = spawned;

        bool bVerge = x < 0 && x > nearSideTreeStartX && x <= nearVergeTreeStartX;
        // 별 칸은 밀도와 상관없이 별 표식 나무를 심는다(본편 별자리 나무와 같다).
        if (bStarCell && false == bSand && false == bBlocked)
        {
            TreeView star = PlaceTree(_cell, PickWeighted(_layer.TreeTypes, _layer.TreeWeights, Hash(x, cellY, 3)));
            if (null != star)
            {
                _cells.tree[i] = star;
                star.bStar = true;
                if (null != star.visual)
                {
                    star.visual.SetConstellationMarkActive(true);
                    star.starTop = star.visual.GetTopRootPosition();
                }
                else
                {
                    star.starTop = star.root.transform.position;
                }
            }
            return;
        }

        if (bGroveCell) return;

        if (false == bSand && false == bBlocked && (x >= farSideTreeStartX || x <= nearSideTreeStartX || bVerge))
        {
            float clump = Mathf.PerlinNoise((x + 1000f) * treeClumpScale, (cellY + 1000f) * treeClumpScale);
            float density = Mathf.Lerp(roadTreeDensityMin, roadTreeDensityMax, Mathf.SmoothStep(0f, 1f, clump));
            if (bVerge)
            {
                density *= nearVergeDensityScale;
            }
            else
            {
                // 길 바로 옆은 조금 성기게 해서 길이 숲 사이로 트여 보이게 한다.
                int edgeDistance = x > 0 ? x - farSideTreeStartX : nearSideTreeStartX - x;
                if (edgeDistance < 2) density *= 0.5f;
            }

            if (Hash(x, cellY, 2) < density)
            {
                TreeType type = PickWeighted(_layer.TreeTypes, _layer.TreeWeights, Hash(x, cellY, 3));
                TreeView tree = PlaceTree(_cell, type);
                if (null != tree)
                {
                    _cells.tree[i] = tree;

                    if (bVerge)
                    {
                        tree.bVerge = true;
                        vergeTrees.Add(tree);
                    }
                }
            }
        }
    }

    private void ClearRoadRow(int _row)
    {
        int cellY = -_row;
        for (int i = 0; i < rowPositions.Length; i++)
        {
            rowPositions[i] = new Vector3Int(roadMinX + i, cellY, 0);
        }

        if (rowLayerMasks.TryGetValue(_row, out int mask))
        {
            for (int s = 0; s < layers.Length; s++)
            {
                if (0 == (mask & (1 << s))) continue;

                layers[s].ResetRow();
                layers[s].ApplyRow(rowPositions, true);
            }

            rowLayerMasks.Remove(_row);
        }

        // 바위·나비·물 장식은 생성기 컬링이 끄고 오솔길을 걷을 때 한꺼번에 돌려받는다(기록만 버린다).
        if (rowCells.TryGetValue(_row, out RowCells cells))
        {
            for (int i = 0; i < cells.tree.Length; i++)
            {
                if (null != cells.tree[i]) ReleaseTree(cells.tree[i]);
            }
            rowCells.Remove(_row);
            rowCellsPool.Push(cells);
        }
    }

    /// <summary>
    /// 빈 띠 나무 중 수관이 _occludee(차체 그림 영역)와 겹치는 나무를 반투명하게, 벗어난 나무를 되돌린다.
    /// 본편 EnvironmentInteractionManager처럼 일정 간격으로만 판정하고 알파는 트윈으로 바꾼다.
    /// </summary>
    public void UpdateOcclusion(Bounds _occludee)
    {
        occlusionTimer += Time.deltaTime;
        if (occlusionTimer < occlusionInterval) return;
        occlusionTimer = 0f;

        float occludeeArea = Mathf.Max(0.0001f, _occludee.size.x * _occludee.size.y);
        for (int i = 0; i < vergeTrees.Count; i++)
        {
            TreeView tree = vergeTrees[i];
            if (null == tree.visual) continue;

            bool bCover = false;
            if (TryGetCanopyBounds(tree, out Bounds canopy))
            {
                float overlapX = Mathf.Min(canopy.max.x, _occludee.max.x) - Mathf.Max(canopy.min.x, _occludee.min.x);
                float overlapY = Mathf.Min(canopy.max.y, _occludee.max.y) - Mathf.Max(canopy.min.y, _occludee.min.y);
                bCover = overlapX > 0f && overlapY > 0f && overlapX * overlapY >= occludeeArea * occlusionMinCoverage;
            }
            if (bCover == tree.bFaded) continue;

            tree.bFaded = bCover;
            tree.visual.FadeAlpha(bCover ? occludedAlpha : 1f, occlusionFadeDuration);
        }
    }

    private static bool TryGetCanopyBounds(TreeView _tree, out Bounds _bounds)
    {
        _bounds = default;
        bool bAny = false;
        if (null == _tree.bodyRenderers) return false;

        for (int i = 0; i < _tree.bodyRenderers.Length; i++)
        {
            SpriteRenderer sr = _tree.bodyRenderers[i];
            if (null == sr || false == sr.enabled || null == sr.sprite || false == sr.gameObject.activeInHierarchy) continue;

            if (bAny) _bounds.Encapsulate(sr.bounds);
            else _bounds = sr.bounds;
            bAny = true;
        }

        return bAny;
    }

    #endregion

    #region Picnic

    /// <summary>오솔길을 모두 지우고 같은 자리(셀 0,0 중심)에 소풍 빈터를 만든다.</summary>
    public void BuildPicnic()
    {
        EnsureLayers();
        ClearAll();
        picnicCenter = PicnicCenter;

        EndingBiomeLayer layer = layers[0];
        int size = picnicHalfExtent * 2 + 1;
        Vector3Int[] positions = new Vector3Int[size * size];
        TileBase[] ground = new TileBase[positions.Length];
        TileBase[] deco = new TileBase[positions.Length];
        TileBase[] bloom = new TileBase[positions.Length];
        int index = 0;

        for (int y = -picnicHalfExtent; y <= picnicHalfExtent; y++)
        {
            for (int x = -picnicHalfExtent; x <= picnicHalfExtent; x++)
            {
                Vector3Int cell = new Vector3Int(x, y, 0);
                Vector2 offset = (Vector2)ObjectPosition(cell) - picnicCenter;
                bool bMatArea = offset.magnitude < picnicMatClearRadius || IsNearKeepClearPoint(offset, picnicKeepClearRadius * 0.7f);

                positions[index] = cell;
                ground[index] = PickGround(layer.Data, false, x, y);

                bool bBlocked = false;
                if (false == bMatArea)
                {
                    DecorateCell(layer, cell, false, false, false, ref ground[index], ref deco[index], ref bloom[index], out bBlocked, out _);
                }

                if (false == bBlocked && CanPlacePicnicTree(offset))
                {
                    float clump = Mathf.PerlinNoise((x + 500f) * treeClumpScale, (y + 500f) * treeClumpScale);
                    // 빈터 둘레는 빽빽하게 두르고, 멀어지면 보통 숲 밀도로 돌아온다. 둘레가 성기면 빈터 경계가 흐려 보인다.
                    float forest = Mathf.Lerp(treeDensityMin, treeDensityMax, Mathf.SmoothStep(0f, 1f, clump));
                    float edge = Mathf.InverseLerp(picnicClearingRadius, picnicClearingRadius + picnicRimWidth, IsoRadius(offset));
                    float density = Mathf.Lerp(Mathf.Max(forest * 1.5f, picnicRimDensity), forest, edge);

                    if (Hash(x, y, 12) < density)
                    {
                        TreeType type = PickWeighted(PicnicTreeTypes, PicnicTreeWeights, Hash(x, y, 13));
                        TreeView tree = PlaceTree(cell, type);
                        if (null != tree) picnicTrees.Add(tree);
                    }
                }

                index++;
            }
        }

        if (null != layer.Ground) layer.Ground.SetTiles(positions, ground);
        if (null != layer.Deco) layer.Deco.SetTiles(positions, deco);
        if (null != layer.BloomDeco) layer.BloomDeco.SetTiles(positions, bloom);
    }

    private bool CanPlacePicnicTree(Vector2 _offset)
    {
        if (IsoRadius(_offset) < picnicClearingRadius) return false;
        if (IsNearKeepClearPoint(_offset, picnicKeepClearRadius)) return false;

        // 빈터 앞쪽(화면 아래)의 나무는 수관이 인물을 가린다. 인물 정면 띠는 더 깊이 비운다.
        if (_offset.y < 0f && _offset.y > -picnicFrontClearDepth && Mathf.Abs(_offset.x) < picnicClearingRadius + 1f) return false;

        return true;
    }

    private bool IsNearKeepClearPoint(Vector2 _offset, float _radius)
    {
        if (null == picnicKeepClearPoints) return false;

        for (int i = 0; i < picnicKeepClearPoints.Length; i++)
        {
            if (IsoRadius(_offset - picnicKeepClearPoints[i]) < _radius) return true;
        }

        return false;
    }

    // 아이소 화면에서 둥글게 보이는 거리(세로를 두 배로 친다).
    private static float IsoRadius(Vector2 _offset)
    {
        return new Vector2(_offset.x, _offset.y * 2f).magnitude;
    }

    #endregion

    #region Cells

    private static TileBase PickGround(StageTileDataSO _data, bool _bSand, int _x, int _y)
    {
        if (null == _data) return null;

        List<TileBase> tiles = _bSand ? _data.SandTiles : _data.GrassTiles;
        if (null == tiles || 0 == tiles.Count) return null;
        return tiles[Mathf.Min(tiles.Count - 1, (int)(Hash(_x, _y, 4) * tiles.Count))];
    }

    // TileMapGenerator.ApplyTiles의 장식 순서와 밀도를 그대로 따른다: 바위(StaticObj) → 나비 등(AnimatedObj) → 땅 장식 → 풀 장식.
    // 물가 칸은 본편처럼 물가 전용 바위·장식 목록과 밀도를 쓴다.
    private void DecorateCell(EndingBiomeLayer _layer, Vector3Int _cell, bool _bSand, bool _bShore, bool _bNoRock,
        ref TileBase _ground, ref TileBase _deco, ref TileBase _bloom, out bool _bBlocked, out Component _spawned)
    {
        _bBlocked = false;
        _spawned = null;
        StageTileDataSO data = _layer.Data;
        AnimatedObjGenerator generator = _layer.Generator;
        if (null == data) return;

        int x = _cell.x;
        int y = _cell.y;
        Vector3 pos = ObjectPosition(_cell);

        List<StaticObj> staticPrefabs;
        float staticDensity;
        if (_bShore)
        {
            staticPrefabs = data.ShorelineStaticObjPrefabs;
            staticDensity = data.ShorelineStaticObjDensity;
        }
        else if (_bSand)
        {
            staticPrefabs = data.SandStaticObjPrefabs;
            staticDensity = data.SandStaticObjDensity;
        }
        else
        {
            staticPrefabs = data.GrassStaticObjPrefabs;
            staticDensity = data.GrassStaticObjDensity;
        }

        if (false == _bNoRock && null != generator && null != staticPrefabs && staticPrefabs.Count > 0 && Hash(x, y, 5) < staticDensity)
        {
            StaticObj placed = _bShore ? generator.SpawnShorelineStaticObj(pos)
                : _bSand ? generator.SpawnSandStaticObj(pos)
                : generator.SpawnGrassStaticObj(pos);
            if (null != placed)
            {
                _bBlocked = true;
                _spawned = placed;
                return;
            }
        }

        bool bAnimated = false;
        if (null != generator)
        {
            if (_bShore)
            {
                List<AnimatedObj> shorePrefabs = data.ShorelineAnimatedObjPrefabs;
                if (null != shorePrefabs && shorePrefabs.Count > 0 && Hash(x, y, 7) < data.ShorelineAnimatedObjDensity)
                {
                    _spawned = generator.SpawnShorelineAnimatedObj(pos);
                    bAnimated = null != _spawned;
                }
            }
            else if (false == _bSand)
            {
                List<AnimatedObj> animatedPrefabs = data.AnimatedObjPrefabs;
                if (null != animatedPrefabs && animatedPrefabs.Count > 0 && Hash(x, y, 7) < data.AnimatedObjDensity)
                {
                    _spawned = generator.SpawnAnimatedObj(pos);
                    bAnimated = null != _spawned;
                }
            }
        }

        if (bAnimated) return;

        bool bReplaceGround = data.UseGroundTilemapForDeco;
        float groundDecoProb = _bSand ? data.SandDecoDensity : data.GroundDecoDensity;
        float bloomDecoProb = _bSand ? data.BloomSandDecoDensity : data.BloomGroundDecoDensity;
        List<TileBase> groundDecos = data.GroundDecoTiles;
        List<TileBase> bloomGroundDecos = data.BloomGroundDecoTiles;

        if (null != groundDecos && groundDecos.Count > 0 && Hash(x, y, 9) < groundDecoProb)
        {
            PlaceDeco(groundDecos[Mathf.Min(groundDecos.Count - 1, (int)(Hash(x, y, 10) * groundDecos.Count))], bReplaceGround, ref _ground, ref _deco);
            return;
        }

        if (null != bloomGroundDecos && bloomGroundDecos.Count > 0 && Hash(x, y, 9) < groundDecoProb + bloomDecoProb)
        {
            _bloom = bloomGroundDecos[Mathf.Min(bloomGroundDecos.Count - 1, (int)(Hash(x, y, 10) * bloomGroundDecos.Count))];
            return;
        }

        if (_bSand) return;

        List<TileBase> grassDecos = data.GrassDecoTiles;
        List<TileBase> bloomGrassDecos = data.BloomGrassDecoTiles;
        float grassValue = Hash(x, y, 11);
        if (null != grassDecos && grassDecos.Count > 0 && grassValue < data.GrassDecoDensity)
        {
            PlaceDeco(grassDecos[Mathf.Min(grassDecos.Count - 1, (int)(Hash(x, y, 14) * grassDecos.Count))], bReplaceGround, ref _ground, ref _deco);
        }
        else if (null != bloomGrassDecos && bloomGrassDecos.Count > 0 && grassValue < data.GrassDecoDensity + data.BloomGrassDecoDensity)
        {
            _bloom = bloomGrassDecos[Mathf.Min(bloomGrassDecos.Count - 1, (int)(Hash(x, y, 14) * bloomGrassDecos.Count))];
        }
    }

    private static void PlaceDeco(TileBase _decoTile, bool _bReplaceGround, ref TileBase _ground, ref TileBase _deco)
    {
        if (null == _decoTile) return;

        if (_bReplaceGround) _ground = _decoTile;
        else _deco = _decoTile;
    }

    // 본편 오브젝트 위치: 셀 중심에서 반 칸 위(TileMapGenerator.worldPosMap).
    private Vector3 ObjectPosition(Vector3Int _cell)
    {
        if (null == grid) return Vector3.zero;

        Vector3 center = null != groundTilemap ? groundTilemap.GetCellCenterWorld(_cell) : grid.GetCellCenterWorld(_cell);
        return center + new Vector3(0f, grid.cellSize.y * 0.5f, 0f);
    }

    private static TreeType PickWeighted(TreeType[] _types, float[] _weights, float _value)
    {
        float total = 0f;
        for (int i = 0; i < _weights.Length; i++) total += _weights[i];

        float pick = _value * total;
        for (int i = 0; i < _types.Length; i++)
        {
            pick -= _weights[i];
            if (pick < 0f) return _types[i];
        }

        return _types[_types.Length - 1];
    }

    // 셀 좌표와 용도(_salt)로 정해지는 0~1 값. 같은 셀은 언제 만들어도 같은 모습이 된다.
    private static float Hash(int _x, int _y, int _salt)
    {
        unchecked
        {
            uint h = (uint)_x * 374761393u + (uint)_y * 668265263u + (uint)_salt * 2246822519u + 0x9E3779B9u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0x00FFFFFF) / 16777216f;
        }
    }

    #endregion

    #region Constellations

    private static int FloorDiv(int _a, int _b)
    {
        int q = _a / _b;
        if ((_a % _b != 0) && ((_a < 0) != (_b < 0))) q--;
        return q;
    }

    // _row 줄까지 별 칸이 들 수 있는 별자리를 정해 둔다.
    private void EnsureConstellationSites(int _row)
    {
        if (int.MinValue == nextConstellationSite) return;

        int spacing = Mathf.Max(1, constellationRowSpacing);
        while (nextConstellationSite * spacing <= _row)
        {
            CreateConstellationSite(nextConstellationSite);
            nextConstellationSite++;
        }
    }

    // _index번째 별자리: 가운데 줄은 _index × 간격 근처, 짝수는 길 저편·홀수는 길 이편. 별은 가운데를 고르게 둘러싸도록
    // 각도를 나눠 놓고 본편 별 간격(1.8)을 지키는 조합을 셀 좌표 해시로 고른다. 못 고르면 그 자리는 비운다.
    private void CreateConstellationSite(int _index)
    {
        int spacing = Mathf.Max(1, constellationRowSpacing);
        bool bFar = 0 == (_index & 1);
        float centerRow = _index * spacing + (Hash(_index, 0, 41) - 0.5f) * spacing * 0.5f;
        float centerX = (bFar ? constellationFarCenterX : constellationNearCenterX) + (Hash(_index, 0, 42) - 0.5f);
        Vector2 center = cellOrigin + cellAxisX * centerX + cellAxisY * (-centerRow);
        // 땅 평면(세로 두 배)에서 길 방향·길을 가로지르는 방향 단위 벡터(아이소 셀 축은 땅 평면에서 서로 수직이다).
        Vector2 alongGround = new Vector2(-cellAxisY.x, -cellAxisY.y * 2f).normalized;
        Vector2 acrossGround = new Vector2(cellAxisX.x, cellAxisX.y * 2f).normalized;

        // 땅 거리(세로 두 배) → 셀 좌표로 되돌리는 2×2 역행렬.
        float det = cellAxisX.x * cellAxisY.y - cellAxisX.y * cellAxisY.x;
        if (Mathf.Abs(det) < 0.000001f) return;

        float reachMin = Mathf.Max(0.5f, Mathf.Min(constellationReach.x, constellationReach.y));
        float reachMax = Mathf.Max(reachMin, constellationReach.y);

        for (int attempt = 0; attempt < ConstellationPickAttempts; attempt++)
        {
            int salt = 50 + attempt * 8;
            int count = MinConstellationStars + Mathf.Min(MaxConstellationStars - MinConstellationStars, (int)(Hash(_index, attempt, salt) * (MaxConstellationStars - MinConstellationStars + 1)));
            float baseAngle = Hash(_index, attempt, salt + 1) * Mathf.PI * 2f;
            float step = Mathf.PI * 2f / count;

            constellationPickBuffer.Clear();
            bool bOk = true;
            for (int k = 0; k < count && bOk; k++)
            {
                float angle = baseAngle + step * k + (Hash(_index, attempt * 8 + k, salt + 2) - 0.5f) * step * 0.6f;
                float reach = Mathf.Lerp(reachMin, reachMax, Hash(_index, attempt * 8 + k, salt + 3));
                // 길 따라 길쭉한 타원 위 자리(땅 거리) → 월드(세로를 반으로 누른다, VFX_ConstellationNova.GroundSquashY).
                Vector2 ground = alongGround * (Mathf.Cos(angle) * reach) + acrossGround * (Mathf.Sin(angle) * reach * constellationAcrossRatio);
                Vector2 world = center + new Vector2(ground.x, ground.y * VFX_ConstellationNova.GroundSquashY);
                Vector2 d = world - cellOrigin;
                int cx = Mathf.RoundToInt((d.x * cellAxisY.y - d.y * cellAxisY.x) / det);
                int cy = Mathf.RoundToInt((cellAxisX.x * d.y - cellAxisX.y * d.x) / det);
                Vector2Int star = new Vector2Int(cx, -cy);

                bOk = IsConstellationStarCellAllowed(star, bFar) && false == constellationStarCells.ContainsKey(star);
                for (int j = 0; j < constellationPickBuffer.Count && bOk; j++)
                {
                    Vector2Int other = constellationPickBuffer[j];
                    bOk = VFX_ConstellationNova.GetGroundDistance(CellCenterFast(star.x, -star.y), CellCenterFast(other.x, -other.y)) >= ConstellationStarSpacing;
                }
                if (bOk) constellationPickBuffer.Add(star);
            }

            if (false == bOk) continue;

            ConstellationSite site = new ConstellationSite
            {
                stars = constellationPickBuffer.ToArray(),
                grove = CollectGroveCells(constellationPickBuffer),
                minRow = int.MaxValue,
                maxRow = int.MinValue,
            };
            for (int k = 0; k < site.stars.Length; k++)
            {
                site.minRow = Mathf.Min(site.minRow, site.stars[k].y);
                site.maxRow = Mathf.Max(site.maxRow, site.stars[k].y);
                constellationStarCells[site.stars[k]] = site;
            }
            for (int k = 0; k < site.grove.Length; k++)
            {
                if (false == constellationGroveCells.ContainsKey(site.grove[k])) constellationGroveCells[site.grove[k]] = site;
            }
            constellationSites[_index] = site;
            return;
        }
    }

    // 별자리 빈터 칸: 별 칸 중심을 이은 볼록 다각형 안이거나 어느 별에서든 땅 거리 constellationClearRadius 안인 칸(별 칸 제외).
    // 나무는 칸보다 위로 솟아 보이므로, 칸 자리를 수관 높이(constellationCanopyClear)·폭만큼 위로 훑어 그 안에 들면 비운다
    // (점선은 별 표식 나무 윗부분을 잇으므로 앞줄 나무 수관이 그 자리를 덮지 않게).
    // 별자리는 별 칸이 만들어지기 몇 줄 전에 정하므로 빈터 칸도 깔리기 전에 정해진다.
    private Vector2Int[] CollectGroveCells(List<Vector2Int> _stars)
    {
        constellationGroveBuffer.Clear();
        constellationHullBuffer.Clear();
        if (null == _stars || _stars.Count < 3) return constellationGroveBuffer.ToArray();

        // 땅 평면(세로 두 배) 점을 가운데 기준 각도 순으로 늘어놓는다(별은 가운데를 고르게 둘러싸므로 볼록에 가깝다).
        Vector2 centroid = Vector2.zero;
        for (int k = 0; k < _stars.Count; k++)
        {
            Vector2 c = CellCenterFast(_stars[k].x, -_stars[k].y);
            constellationHullBuffer.Add(new Vector2(c.x, c.y * 2f));
            centroid += constellationHullBuffer[k];
        }
        centroid /= _stars.Count;
        constellationHullBuffer.Sort((_a, _b) => Mathf.Atan2(_a.y - centroid.y, _a.x - centroid.x).CompareTo(Mathf.Atan2(_b.y - centroid.y, _b.x - centroid.x)));

        int minX = int.MaxValue, maxX = int.MinValue, minRow = int.MaxValue, maxRow = int.MinValue;
        for (int k = 0; k < _stars.Count; k++)
        {
            minX = Mathf.Min(minX, _stars[k].x);
            maxX = Mathf.Max(maxX, _stars[k].x);
            minRow = Mathf.Min(minRow, _stars[k].y);
            maxRow = Mathf.Max(maxRow, _stars[k].y);
        }
        float clear = Mathf.Max(0f, constellationClearRadius);
        float canopy = Mathf.Max(0f, constellationCanopyClear);
        // 수관 높이 h만큼 위는 셀 (x-2h, 줄+2h)쯤이라 그만큼 더 본다.
        int pad = Mathf.CeilToInt(clear * 2f) + Mathf.CeilToInt(canopy * 2f) + 2;

        for (int row = minRow - pad; row <= maxRow + pad; row++)
        {
            for (int x = minX - pad; x <= maxX + pad; x++)
            {
                Vector2Int cell = new Vector2Int(x, row);
                if (_stars.Contains(cell)) continue;

                Vector2 c = CellCenterFast(x, -row);
                bool bIn = false;
                for (int h = -1; h <= GroveCanopySteps && false == bIn; h++)
                {
                    for (int w = -1; w <= 1 && false == bIn; w++)
                    {
                        Vector2 p = c + new Vector2(w * GroveCanopyHalfWidth, h * canopy / GroveCanopySteps);
                        bIn = IsInsideConvex(constellationHullBuffer, new Vector2(p.x, p.y * 2f));
                        for (int k = 0; k < _stars.Count && false == bIn; k++)
                        {
                            bIn = VFX_ConstellationNova.GetGroundDistance(p, CellCenterFast(_stars[k].x, -_stars[k].y)) < clear;
                        }
                    }
                }
                if (bIn) constellationGroveBuffer.Add(cell);
            }
        }

        return constellationGroveBuffer.ToArray();
    }

    // _point가 각도 순으로 늘어놓은 _poly(볼록) 안인지. 꼭짓점 방향(시계·반시계)과 상관없이 모든 변의 같은 쪽이면 안이다.
    private static bool IsInsideConvex(List<Vector2> _poly, Vector2 _point)
    {
        int sign = 0;
        for (int k = 0; k < _poly.Count; k++)
        {
            Vector2 a = _poly[k];
            Vector2 b = _poly[(k + 1) % _poly.Count];
            float cross = (b.x - a.x) * (_point.y - a.y) - (b.y - a.y) * (_point.x - a.x);
            int side = cross > 0f ? 1 : (cross < 0f ? -1 : 0);
            if (0 == side) continue;
            if (0 == sign) sign = side;
            else if (side != sign) return false;
        }
        return true;
    }

    // 별 칸이 될 수 있는 자리: 그쪽 숲 안(길 쪽 흙·빈 띠 밖)이고 만드는 범위 끝(화면 밖)이 아닌 칸.
    private bool IsConstellationStarCellAllowed(Vector2Int _cell, bool _bFar)
    {
        if (_cell.x <= roadMinX + 1 || _cell.x >= roadMaxX - 1) return false;
        return _bFar ? _cell.x >= farSideTreeStartX + 1 : _cell.x <= nearSideTreeStartX - 1;
    }

    // 별 칸(셀 x, 줄)이면 그 별자리를 다시 보게 한다.
    private void MarkConstellationCell(int _x, int _row)
    {
        if (0 == constellationStarCells.Count) return;
        if (false == constellationStarCells.TryGetValue(new Vector2Int(_x, _row), out ConstellationSite site)) return;
        if (site.bDirty) return;

        site.bDirty = true;
        dirtyConstellations.Add(site);
    }

    // 다시 볼 별자리마다: 별 칸이 모두 만들어졌고 모두 별뿌리숲이면, 심긴 별 표식 나무(3그루 이상)를 점선으로 잇는다.
    // 별 칸이 물·흙이라 빠진 별은 건너뛴다. 아직 만들지 않은 칸이 있거나 다른 스테이지 칸이 있으면 점선을 걷는다.
    private void RefreshConstellations()
    {
        if (0 == dirtyConstellations.Count) return;

        for (int d = 0; d < dirtyConstellations.Count; d++)
        {
            ConstellationSite site = dirtyConstellations[d];
            site.bDirty = false;

            constellationTops.Clear();
            bool bReady = bRoadActive && site.minRow >= builtMinRow && site.maxRow <= builtMaxRow;
            for (int k = 0; k < site.stars.Length && bReady; k++)
            {
                Vector2Int star = site.stars[k];
                int i = star.x - roadMinX;
                if (false == rowCells.TryGetValue(star.y, out RowCells cells) || cells.stage[i] != constellationStage)
                {
                    bReady = false;
                    break;
                }

                TreeView tree = cells.tree[i];
                if (null != tree && tree.bStar) constellationTops.Add(tree.starTop);
            }

            if (bReady && constellationTops.Count >= MinConstellationStars) ShowConstellationLine(site);
            else HideConstellationLine(site);
        }
        dirtyConstellations.Clear();
    }

    private void ShowConstellationLine(ConstellationSite _site)
    {
        if (null != _site.line || null == constellationLinePrefab) return;

        if (null == constellationLineRoot)
        {
            constellationLineRoot = new GameObject("Constellations").transform;
            constellationLineRoot.SetParent(transform, false);
        }

        ConstellationDottedLine line = constellationLinePool.Count > 0 ? constellationLinePool.Pop() : Instantiate(constellationLinePrefab, constellationLineRoot);
        line.gameObject.SetActive(true);
        // 점선 메쉬는 꼭짓점 월드 좌표를 그대로 쓰므로 월드 원점에 둔다(본편 InDungeonVFXManager.ShowDottedLine과 같다).
        line.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        // 본편처럼 레이저와 같은 꼬임 풀기로 꼭짓점 순서를 정돈한다.
        ConstellationPixelLaser.UntanglePoints(constellationTops, 0);
        constellationNodes.Clear();
        for (int k = 0; k < constellationTops.Count; k++) constellationNodes.Add(new ConstellationNode(constellationTops[k], false));
        line.SetNodes(constellationNodes, true);

        _site.line = line;
    }

    private void HideConstellationLine(ConstellationSite _site)
    {
        if (null == _site.line) return;

        _site.line.ReturnToPool();
        constellationLinePool.Push(_site.line);
        _site.line = null;
    }

    // 지나간 줄에 별이 있던 별자리는 걷는다.
    private void TrimConstellations()
    {
        if (0 == constellationSites.Count) return;

        constellationSiteKeys.Clear();
        foreach (KeyValuePair<int, ConstellationSite> pair in constellationSites)
        {
            if (pair.Value.minRow < builtMinRow) constellationSiteKeys.Add(pair.Key);
        }

        for (int k = 0; k < constellationSiteKeys.Count; k++)
        {
            ConstellationSite site = constellationSites[constellationSiteKeys[k]];
            RemoveConstellationSite(site);
            constellationSites.Remove(constellationSiteKeys[k]);
        }
    }

    private void RemoveConstellationSite(ConstellationSite _site)
    {
        HideConstellationLine(_site);
        for (int k = 0; k < _site.stars.Length; k++)
        {
            if (constellationStarCells.TryGetValue(_site.stars[k], out ConstellationSite owner) && owner == _site) constellationStarCells.Remove(_site.stars[k]);
        }
        for (int k = 0; k < _site.grove.Length; k++)
        {
            if (constellationGroveCells.TryGetValue(_site.grove[k], out ConstellationSite owner) && owner == _site) constellationGroveCells.Remove(_site.grove[k]);
        }
        if (_site.bDirty)
        {
            dirtyConstellations.Remove(_site);
            _site.bDirty = false;
        }
    }

    private void ClearConstellations()
    {
        foreach (ConstellationSite site in constellationSites.Values) HideConstellationLine(site);
        constellationSites.Clear();
        constellationStarCells.Clear();
        constellationGroveCells.Clear();
        dirtyConstellations.Clear();
        nextConstellationSite = int.MinValue;
    }

    #endregion

    #region Objects

    private TreeView PlaceTree(Vector3Int _cell, TreeType _type)
    {
        if (null == treeVisualDataBase) return null;

        TreeView tree = GetTree();
        if (null == tree) return null;

        Transform t = tree.root.transform;
        t.SetParent(objectRoot, false);
        t.position = ObjectPosition(_cell);

        if (null != tree.visual)
        {
            tree.visual.ApplyVisual(new TreeData(_type, TreeGrade.Normal, treeVisualDataBase.Get(_type), default));
        }

        if (null != tree.topShadow) tree.topShadow.ManualUpdate(shadowAngle, shadowScaleY, true);
        if (null != tree.bottomShadow) tree.bottomShadow.ManualUpdate(shadowAngle, shadowScaleY, true);
        if (null != tree.sortable) tree.sortable.ManualLateUpdate();
        if (null != tree.visual) tree.visual.UpdateSortingOrder();

        return tree;
    }

    // Tree.prefab을 그림으로만 쓴다. 비활성 부모 아래에서 만들어 TreeObj 등의 OnEnable이 돌기 전에 로직·충돌을 떼어 낸다.
    private TreeView GetTree()
    {
        if (treePool.Count > 0) return treePool.Pop();
        if (null == treePrefab) return null;

        GameObject go = Instantiate(treePrefab, poolRoot);
        go.name = "EndingTree";

        TreeObj treeObj = go.GetComponent<TreeObj>();
        Shadow topShadow = null;
        Shadow bottomShadow = null;
        if (null != treeObj) topShadow = treeObj.TopShadowObject;

        Shadow[] shadows = go.GetComponentsInChildren<Shadow>(true);
        for (int i = 0; i < shadows.Length; i++)
        {
            if (shadows[i] == topShadow) continue;
            if (null == topShadow && shadows[i].name.Contains("Top")) topShadow = shadows[i];
            else if (null == bottomShadow) bottomShadow = shadows[i];
        }

        Collider2D[] colliders = go.GetComponentsInChildren<Collider2D>(true);
        for (int i = 0; i < colliders.Length; i++) DestroyImmediate(colliders[i]);

        EHealthComponent health = go.GetComponent<EHealthComponent>();
        if (null != treeObj) DestroyImmediate(treeObj);
        if (null != health) DestroyImmediate(health);

        Rigidbody2D[] bodies = go.GetComponentsInChildren<Rigidbody2D>(true);
        for (int i = 0; i < bodies.Length; i++) DestroyImmediate(bodies[i]);

        TreeView tree = new TreeView
        {
            root = go,
            visual = go.GetComponentInChildren<TreeVisualComponent>(true),
            sortable = go.GetComponent<CustomSortable>(),
            topShadow = topShadow,
            bottomShadow = bottomShadow,
        };

        // 본편 TreeObj.Initialize처럼 묘목 성장 연출을 나무 그림에 붙인다.
        tree.sapling = go.GetComponentInChildren<SaplingVEComponent>(true);
        if (null != tree.sapling && null != tree.visual)
        {
            tree.sapling.Initialize(tree.visual.transform);
        }
        else
        {
            tree.sapling = null;
        }

        if (null != topShadow) topShadow.Initialize();
        if (null != bottomShadow) bottomShadow.Initialize();
        if (null != tree.visual) tree.visual.Initialize(null != topShadow ? topShadow.transform : go.transform, tree.sortable);

        // 수관 영역은 땅에 눕는 그림자를 뺀 그림으로 잰다.
        List<SpriteRenderer> body = new List<SpriteRenderer>(8);
        if (null != tree.visual)
        {
            SpriteRenderer[] renderers = tree.visual.GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Transform t = renderers[i].transform;
                if (renderers[i].name.Contains("Shadow")) continue;
                if (null != topShadow && t.IsChildOf(topShadow.transform)) continue;
                if (null != bottomShadow && t.IsChildOf(bottomShadow.transform)) continue;
                body.Add(renderers[i]);
            }
        }
        tree.bodyRenderers = body.ToArray();

        return tree;
    }

    private void ReleaseTree(TreeView _tree)
    {
        if (null == _tree || null == _tree.root) return;

        if (_tree.bVerge)
        {
            vergeTrees.Remove(_tree);
            _tree.bVerge = false;
        }

        if (_tree.bFaded)
        {
            if (null != _tree.visual) _tree.visual.SetAlpha(1f);
            _tree.bFaded = false;
        }

        if (_tree.bStar)
        {
            if (null != _tree.visual) _tree.visual.SetConstellationMarkActive(false);
            _tree.bStar = false;
        }

        // 피어나던 중이면 성장 연출·빛을 멈추고 크기를 되돌린다.
        // (빛이 도중에 멈춘 채 남지 않게 세기 0을 바로 넣는다.)
        if (null != _tree.visual && null != treeGlowCurve) TreeFlashSystem.Begin(_tree.visual, treeGlowCurve, 0f);
        if (null != _tree.sapling && null != _tree.visual)
        {
            _tree.sapling.KillScaleTweenOn(_tree.visual.transform);
            _tree.visual.transform.localScale = Vector3.one;
        }

        _tree.root.transform.SetParent(poolRoot, false);
        treePool.Push(_tree);
    }

    /// <summary>만든 타일과 오브젝트를 모두 걷는다(나무는 풀로, 바위·나비·물 장식은 스테이지별 생성기로 돌아간다).</summary>
    public void ClearAll()
    {
        bRoadActive = false;

        if (null != layers)
        {
            for (int s = 0; s < layers.Length; s++) layers[s].ClearAll();
        }

        foreach (KeyValuePair<int, RowCells> pair in rowCells)
        {
            TreeView[] trees = pair.Value.tree;
            for (int i = 0; i < trees.Length; i++)
            {
                if (null != trees[i]) ReleaseTree(trees[i]);
            }
            rowCellsPool.Push(pair.Value);
        }
        rowCells.Clear();
        ResetWaves();
        ClearConstellations();
        rowLayerMasks.Clear();
        ClearWaterRows();
        ClearShoreReeds();

        for (int i = 0; i < picnicTrees.Count; i++) ReleaseTree(picnicTrees[i]);
        picnicTrees.Clear();

        if (null != stageStartRows)
        {
            for (int i = 1; i < stageStartRows.Length; i++) stageStartRows[i] = NotPlanned;
        }

        waterMapBuiltMin = int.MinValue;
        waterMapBuiltMax = int.MinValue;
    }

    #endregion
}
