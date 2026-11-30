using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>본편 연출을 그대로 쓰지 못하는(코드에서 꺼낼 수 없는) 에셋만 따로 꽂는다.</summary>
[Serializable]
public sealed class RoguelikeSkillVfxAssets
{
    [Tooltip("포자 수류탄이 날아가는 동안의 그림(기획서 v2.5: Booty Items_16x의 초록 포자 주머니, 두 번째 칸).")]
    public Sprite sporeBombSprite;
    [Tooltip("포자 수류탄이 날아가는 시간(초)과 포물선 높이. 대폭발은 착지 뒤 sporeBombLandHoldSeconds가 지나서 시작한다(판정도 그 뒤다).")]
    public float sporeBombThrowSeconds = 0.45f;
    public float sporeBombArcHeight = 1.6f;
    [Tooltip("착지한 뒤 대폭발 연출(응집)이 시작되기까지 기다리는 시간(초). 떨어진 수류탄이 출렁이는 모습이 폭발에 묻히지 않게 한다.")]
    public float sporeBombLandHoldSeconds = 0.2f;
    [Tooltip("날아가는 동안 빙글빙글 도는 속도(도/초).")]
    public float sporeBombSpinSpeed = 720f;
    [Tooltip("내려오다 이 높이(유닛) 아래가 되면 나무보다 위 층(FlyingItem)에서 Objects 층으로 내려와, 나무 · 캐릭터와 같은 바닥 기준(그림 아랫단의 땅 위치)으로 앞뒤가 정해진다.")]
    public float sporeBombGroundSortHeight = 0.5f;
    [Tooltip("수류탄 본체 머티리얼. 아웃라인과 같은 월드 픽셀 격자(32 PPU)에 맞춰 그리는 Custom-Sprite-Default를 쓴다 - 돌거나 늘어나도 게임 픽셀보다 잘게 쪼개지지 않는다.")]
    public Material sporeBombBodyMaterial;
    [Tooltip("수류탄 아웃라인 스텐실 작성기 / 아웃라인 머티리얼(본편 전리품 기둥 등과 같은 월드 픽셀 스냅 짝 OutlineStencilWriter / Outline). 둘 다 있어야 아웃라인을 그린다.")]
    public Material sporeBombOutlineWriterMaterial;
    public Material sporeBombOutlineMaterial;
    public Color sporeBombOutlineColor = Color.white;
    [Tooltip("수류탄 그림자. 원목 그림자와 같은 리소스(WoodShadow_4LOD_1 + LogItem Shadow Material)와 같은 규칙을 쓴다: 땅 위 비행 경로에 놓이고, 높이가 오를수록 작아지며(배율 1 - 높이 x 0.25, 최소 0.3) 정점 대비 높이를 스프라이트 알파로 넘겨 더 작은 프레임을 고른다.")]
    public Sprite sporeBombShadowSprite;
    public Material sporeBombShadowMaterial;
    [Tooltip("수류탄 그림 아랫단이 수류탄 중심(땅 위치)에서 내려간 거리(유닛). 그림자 중심을 여기 두고, 바닥 정렬의 기준점으로도 쓴다.")]
    public float sporeBombShadowOffsetY = -0.2f;
    [Tooltip("수류탄에 늘 붙어 있는 빛무리(M_RoguelikeSporeBombAura). 둘레의 둥근 포자 안개 + 체커 바깥 띠 + 도는 포자 알갱이를 월드 픽셀 격자로 그린다. 색 · 크기는 머티리얼 값.")]
    public Material sporeBombAuraMaterial;
    [Tooltip("빛무리 쿼드 한 변(유닛). 머티리얼 반지름 + 숨쉬기 + 바깥 띠 + 알갱이 궤도가 다 들어가게 둔다.")]
    public float sporeBombAuraSize = 1.25f;
    [Tooltip("비행 꼬리 알갱이 머티리얼(M_RoguelikeSporeBombTrail, 본편 2스테이지 포자 알갱이와 같은 MushroomSpore 셰이더). 비우면 꼬리를 그리지 않는다.")]
    public Material sporeBombTrailMaterial;
    [Tooltip("꼬리 심선: 지나간 자리에 이 간격(픽셀)마다 알갱이를 남기고, 이 시간(초) 동안 계단식으로 바뀌며 사라진다.\n" +
             "머리(앞 35%)는 2픽셀 밝은 연두, 꼬리는 1픽셀 초록으로 가늘어지고, 알갱이 하나 걸러 하나는 수명이 짧아 끝이 점선(체커)으로 끊긴다.")]
    public float sporeBombTrailCoreSpacingPixels = 1f;
    public float sporeBombTrailCoreLifetime = 0.11f;
    public int sporeBombTrailCoreSizePixels = 2;
    public Color sporeBombTrailCoreColor = new Color(0.88f, 1f, 0.84f, 1f);
    [Tooltip("흩날리는 포자: 꼬리 심선 알갱이 이만큼마다 하나씩 흩날리는 포자를 떨군다(크기 1~2픽셀, 수명 범위, 퍼지는 속도 범위).")]
    public int sporeBombTrailSporeEvery = 3;
    public Vector2 sporeBombTrailSporeLifetime = new Vector2(0.3f, 0.55f);
    public Vector2 sporeBombTrailSporeSpeed = new Vector2(0.15f, 0.45f);
    public Color sporeBombTrailSporeColorA = new Color(0.77f, 0.97f, 0.74f, 1f);
    public Color sporeBombTrailSporeColorB = new Color(0.56f, 0.85f, 0.54f, 1f);
    [Tooltip("날아가는 동안의 스쿼시/스트레치 세기. 오르내릴 때(빠를 때) 세로로 늘어나고 꼭대기에서 원래 모양으로 돌아온다.")]
    [Range(0f, 1f)] public float sporeBombFlightStretch = 0.3f;
    [Tooltip("착지 뒤 찌그러졌다 출렁이다 부풀며 사라질 때까지의 시간(초). 착지 대기(sporeBombLandHoldSeconds) + 대폭발 응집(0.2초)과 같게 두면 터지는 순간 사라진다.")]
    public float sporeBombLandSeconds = 0.4f;
    [Tooltip("착지 순간 찌그러지는 세기(세로가 1 - 이 값까지 납작해진다).")]
    [Range(0f, 0.9f)] public float sporeBombLandSquash = 0.45f;
    [Tooltip("착지 뒤 출렁임의 초당 진동 수와 감쇠(클수록 빨리 잦아든다).")]
    public float sporeBombWobbleFrequency = 9f;
    public float sporeBombWobbleDamping = 7f;
    [Tooltip("터지기 직전 부풀어 오르는 최대 배율.")]
    public float sporeBombPopScale = 1.35f;
    [Tooltip("포자 수류탄이 터질 때 본편 대폭발 위에 덧그리는 강화 연출 머티리얼(M_RoguelikeSporeBurst: 공중 섬광 + X자 광선 / 얇은 바닥 충격파 고리 / 연막 위 반짝임).\n" +
             "본편 연막이 범위 안쪽을 덮으므로 연막 밖으로 뻗는 모양이다. 색은 포자 단계(1~3)에 맞춰 본편 대폭발 팔레트를 코드가 넣는다.\n" +
             "비우면 덧그리지 않는다(대폭발음은 그대로 난다). 포자 조합 대폭발에는 쓰지 않는다.")]
    public Material sporeBurstMaterial;
    [Tooltip("공중 섬광(X자 광선 포함)과 바닥 충격파가 다 사라지기까지의 시간(초). 터지는 순간(본편 응집 0.2초 뒤)부터 잰다.")]
    public float sporeBurstFlashSeconds = 0.3f;
    public float sporeBurstShockSeconds = 0.4f;
    [Tooltip("연막 위 반짝임: 연막이 피어 있는 동안(초) 연막 안 무작위 자리에서 십자 별과 터지는 포자 고리가 시간차로 번갈아 반짝이는 수(최대 24).")]
    public float sporeBurstCloudSeconds = 0.75f;
    public int sporeBurstCloudSparkleCount = 24;
    [Tooltip("터지는 순간 연막 안에서 연막 위로 솟구치며 반짝이는 포자(1~2픽셀): 개수, 수명 범위(초), 상승 속도 범위(유닛/초). 절반 남짓은 터질 때, 나머지는 조금 뒤에 뿜는다. 꼬리와 같은 포자 알갱이 머티리얼을 쓴다.")]
    public int sporeBurstMoteCount = 36;
    public Vector2 sporeBurstMoteLifetime = new Vector2(0.6f, 1.2f);
    public Vector2 sporeBurstMoteRiseSpeed = new Vector2(1.4f, 2.8f);
    [Tooltip("폭죽 불꽃: 터지는 순간부터 뿜는 시간(초) 동안 섬광 핵 안 아무 데서나 불규칙한 간격 · 묶음으로 뿜어져 나와(처음 한 번에 일부, 나머지는 띄엄띄엄)\n" +
             "위쪽 위주의 제멋대로 방향 · 속도로 튀고, 공기 저항과 중력으로 느려지며 휘어 떨어지는 불티(머리 1~2픽셀 + 짧게 꼬리를 끄는 1픽셀 줄, 제각각 깜빡임).\n" +
             "개수(대략 - 터질 때마다 ±30%), 뿜는 시간, 속도 범위(유닛/초, 범위 80픽셀 기준 - 범위의 제곱근에 비례), 수명 범위(초), 중력 배율. 꼬리와 같은 포자 알갱이 머티리얼을 쓴다.")]
    public int sporeBurstSparkCount = 24;
    public float sporeBurstSparkSpewSeconds = 0.4f;
    public Vector2 sporeBurstSparkSpeed = new Vector2(2f, 7f);
    public Vector2 sporeBurstSparkLifetime = new Vector2(0.45f, 0.95f);
    public float sporeBurstSparkGravity = 0.9f;
    [Tooltip("본편 드론 레이저(VFX_DroneLaser.prefab). 스텔라+드론의 이음선 빔 - 기획서 \"드론 레이저가 이음선 위로 발사되는 형태\".")]
    public PresentationLayer.VFX.VFX_DroneLaser droneLaserPrefab;
}

/// <summary>
/// 로그라이크 신규 스킬·조합의 연출을 본편 연출로 재생한다(기획서 3-3 "본편 ~을 그대로 사용한다/활용한다").
///   스텔라 별: 본편 3스테이지 별 표식 나무에서 나오는 땅 별(TreeStarMark_Ground) + 등장음 / 사라질 때 본편 회전 소멸.
///              별마다 로그라이크 전용 폭발 범위 링(VFX_StellaRange)과 유지시간 게이지(VFX_StellaDurationGauge)를 붙인다.
///   별 공격: 로그라이크 전용 스텔라 폭발(VFX_StellaBurst) + 본편 별 폭발음.
///   오프로드 소환 위치: 로그라이크 전용 이동 경로 표시(VFX_OffroadLane, 발동 주기 내내 - BeginOffroadLane).
///   포자 폭발: 본편 포자 폭발(4연발 + 포자 폭발음). v2.6부터 포자 조합 3종도 대폭발을 써서 지금은 내는 곳이 없다.
///   포자 폭탄: 흰 아웃라인 · 늘 붙어 있는 포자 빛무리를 두르고, 포자 알갱이 꼬리를 남기며 나무보다 위 층에서 포물선으로 던지고, 떨어져 잠깐 출렁인 뒤 본편 포자 대폭발(2스테이지 전리품 연출 + 대폭발음).
///              터지는 순간 공중 섬광 · X자 광선 · 바닥 충격파 · 연막 위 반짝임 · 솟구치는 포자 · 불규칙하게 뿜어져 휘어 떨어지는 폭죽 불꽃을 덧그린다(로그라이크 전용). 오염된 나무에는 본편 포자 디버프 표시.
///              포자 조합 3종(포자 레이저 · 방구차 · 포자 충격파)의 대폭발도 같은 연출이다(던지기 없이 그 자리에서).
///   별 이음선 빔·노바(스텔라+드론): 본편 드론 레이저(+ 드론 발사음)·별자리 노바 마법진, 이음선은 본편 별자리 점선.
///   회전베기+부메랑: 본편 회전베기 VFX + 카메라 흔들림.
/// 판정·피해는 RoguelikeSkillController가 이미 끝낸 뒤라 여기서는 그리기만 한다. 이펙트 담당은 같은 지점의
/// RoguelikeSkillVfxSignal로 덧붙이거나 바꾼다.
/// </summary>
public sealed class RoguelikeSkillVfxPlayer
{
    // 본편 별자리 그룹 번호(0부터 증가)와 겹치지 않는 구간.
    private const int StarGroupBase = -100000;
    private const int LinkGroupBase = -200000;
    private const int SporeBursts = 4;
    private const float SporeBurstInterval = 0.15f;
    private const float SporeBurstSpread = 0.25f;
    private const float SporeBigExplosionShakeInterval = 0.2f;

    private InDungeonVFXManager vfx;
    private ConstellationPixelLaserCreator laserCreator;
    private RoguelikeSkillVfxAssets assets;
    private MonoBehaviour host;
    private readonly List<Vector3> linkPoints = new List<Vector3>(2) { Vector3.zero, Vector3.zero };
    private int registeredLinkCount;
    // 포자 수류탄 그림 하나. 부모(root)는 위치와 찌그러짐, 자식(spin)은 회전, 그 아래 본체 · 아웃라인 짝(스텐실 작성기 → 아웃라인)을 둔다.
    // 그림자는 찌그러짐 · 회전을 받지 않도록 root와 따로 둔다(땅 위 비행 경로를 따라간다).
    private sealed class SporeBombVisual
    {
        public GameObject root;
        public Transform spin;
        public SpriteRenderer body;
        public SpriteRenderer outlineWriter;
        public SpriteRenderer outline;
        public SpriteRenderer shadow;
        // 늘 붙어 있는 빛무리(수류탄 중심을 따라간다, 찌그러짐 · 회전은 받지 않는다).
        public MeshRenderer aura;
        // 비행 꼬리(심선 + 흩날리는 포자). 월드 공간 입자라 수류탄이 사라져도 남은 알갱이는 제 수명대로 옅어진다(host 아래에 따로 둔다).
        public ParticleSystem trailCore;
        public ParticleSystemRenderer trailCoreRenderer;
        public ParticleSystem trail;
        public ParticleSystemRenderer trailRenderer;
    }
    private static Mesh auraQuad;
    // 꼬리 심선 머리(2픽셀)가 1픽셀로 가늘어지는 나이, 하나 걸러 짧게 사는 알갱이의 수명 비율(이 나이부터 꼬리가 점선이 된다).
    private const float CoreHeadShare = 0.35f;
    private const float CoreShortLifetimeShare = 0.65f;
    // 꼬리 무작위 값은 게임 쪽 UnityEngine.Random 순서를 건드리지 않게 따로 둔다.
    private readonly System.Random trailRandom = new System.Random(5077);
    // 원목 그림자(LogItem.UpdateShadowScale · SetShadowFlightHeight)와 같은 값.
    private const float ShadowShrinkPerUnit = 0.25f;
    private const float ShadowMinScale = 0.3f;
    private const float ShadowFlightPixelScale = 3f;
    private const float ShadowHeightMaxPixels = 2.5f;
    private const float ShadowHeightAlphaSpan = 0.8f;
    private static readonly int ShadowHeightPixelsId = Shader.PropertyToID("_ShadowHeightPixels");
    private readonly List<SporeBombVisual> projectilePool = new List<SporeBombVisual>(4);
    // 날아가는 수류탄은 나무에 가리지 않게 나무(Objects)보다 위 층에, 대폭발(FlyingItem 10)보다 위에 그린다. 착지하면 Objects 층 바닥 순서로 돌아온다.
    private const string SporeBombFlightLayer = "FlyingItem";
    private const int SporeBombFlightOrder = 100;
    private const string SporeBombGroundLayer = "Objects";
    private const string SporeBombShadowLayer = "ItemShadow";
    private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
    private static readonly int OutlineExpandId = Shader.PropertyToID("_OutlineExpand");
    private MaterialPropertyBlock outlineBlock;
    // 별 표식이 찍힌 나무 -> 그 나무를 감싸고 도는 별 이펙트
    private readonly Dictionary<TreeObj, PresentationLayer.VFX.VFX_BrandStarWrap> markWraps = new Dictionary<TreeObj, PresentationLayer.VFX.VFX_BrandStarWrap>(32);

    // 드론 레이저 한 번이 다 그려지는 시간(본편 VFX_DroneLaser 0.05 + 0.10 + 0.15초)보다 조금 길게. 그 안이면 쓰는 중으로 본다.
    private const float DroneLaserBusySeconds = 0.35f;
    private readonly List<PresentationLayer.VFX.VFX_DroneLaser> droneLasers = new List<PresentationLayer.VFX.VFX_DroneLaser>(8);
    private readonly List<float> droneLaserLastPlay = new List<float>(8);
    private int lastBeamSoundFrame = -1;
    // 회전베기+부메랑: 날고 있는 부메랑마다 붙어 반복 재생되는 회전베기(부메랑 Transform -> 연출, 재생 번호).
    // 상시 발동이라 화면 흔들림은 내지 않는다(기획서 v3.0 11-13 6-2).
    private struct AttachedWhirlwind
    {
        public WhirlwindVFX vfx;
        public int playId;
    }
    private readonly Dictionary<Transform, AttachedWhirlwind> spinBoomerangWhirlwinds = new Dictionary<Transform, AttachedWhirlwind>(8);
    private readonly List<Transform> spinBoomerangDetachBuffer = new List<Transform>(8);
    private float lastSporeShakeTime = float.NegativeInfinity;
    // 포자 연출 회차. StopCombatEffects가 올리면 진행 중이던 포자 폭발·폭탄 연출이 다음 단계에서 멈춘다.
    private int sporeGeneration;

    // 포자 수류탄 대폭발음: 본편(InDungeonObjectManager.SporeBigExplosionSoundRoutine)과 같이 음원 앞 0.1초를 당겨, 응집이 끝나고 터지는 순간에 들리게 한다.
    private const float SporeBigExplosionSoundLead = 0.1f;
    private static readonly WaitForSeconds SporeBigExplosionSoundWait =
        new WaitForSeconds(Mathf.Max(0f, PresentationLayer.VFX.VFX_SporeBigExplosion.BurstDelay - SporeBigExplosionSoundLead));
    private static readonly WaitForSeconds SporeBurstAfterSoundWait =
        new WaitForSeconds(Mathf.Min(SporeBigExplosionSoundLead, PresentationLayer.VFX.VFX_SporeBigExplosion.BurstDelay));
    // 포자 수류탄 강화 연출 한 벌: 공중 섬광 쿼드 + 바닥 충격파 쿼드(같은 셰이더, _Shape로 나눈다).
    private sealed class SporeBurstVisual
    {
        public MeshRenderer flash;
        public MeshRenderer shock;
        public MeshRenderer cloud;
    }
    private readonly List<SporeBurstVisual> sporeBurstPool = new List<SporeBurstVisual>(4);
    private ParticleSystem sporeBurstMotes;
    private ParticleSystem sporeBurstSparks;
    private MaterialPropertyBlock sporeBurstBlock;
    // 섬광은 본편 대폭발 연막(FlyingItem 9 이하) · 공중 메쉬(10) 위, 날아가는 수류탄(100) 아래. 충격파는 본편 바닥 메쉬(ShockWave 0) 바로 위.
    private const string SporeBurstFlashLayer = "FlyingItem";
    private const int SporeBurstFlashOrder = 40;
    private const string SporeBurstShockLayer = "ShockWave";
    private const int SporeBurstShockOrder = 1;
    // 연막 위 반짝임은 본편 연막(FlyingItem 9 이하) · 공중 메쉬(10) 위, 섬광(40) 바로 아래.
    private const int SporeBurstCloudOrder = 39;
    // 본편 대폭발 크기 기준(VFX_SporeBigExplosion: 범위 80픽셀일 때 배율 1, 연막 중심 18픽셀 위)과 같은 값.
    private const float SporeBurstSizeBasePixels = 80f;
    private const float SporeBurstPuffHeightPixels = 18f;
    // 범위(픽셀)에 대한 비율: 섬광 핵 반지름, X자 광선 길이(연막 밖까지), 충격파 최종 반지름(연막 가장자리를 살짝 넘는 정도).
    private const float SporeBurstFlashRadiusShare = 0.22f;
    private const float SporeBurstSpikeShare = 1.15f;
    private const float SporeBurstShockRadiusShare = 0.75f;
    // 연막 위 반짝임이 놓이는 연막 타원: 범위 대비 가로 반지름, 세로 비율(연막 중심 기준).
    private const float SporeBurstCloudRadiusShare = 0.5f;
    private const float SporeBurstCloudSquash = 0.75f;
    // 솟구치는 포자가 처음 놓이는 연막 안 타원(범위 대비 가로 · 세로 비율)과, 터질 때 뿜는 몫(나머지는 0.12초 뒤).
    private const float SporeBurstMoteSpreadX = 0.6f;
    private const float SporeBurstMoteSpreadY = 0.3f;
    private const float SporeBurstMoteFirstShare = 0.6f;
    private const float BurstPixelsPerUnit = 32f;
    // 본편 포자 대폭발 단계 팔레트(VFX_SporeBigExplosion 1~3단계의 짙은 · 기본 · 밝은 색). 0번은 쓰지 않는다(민트, 로그라이크 단계는 1~3).
    private static readonly Color[] SporeBurstDeep = { new Color32(159, 228, 213, 255), new Color32(143, 217, 138, 255), new Color32(201, 184, 242, 255), new Color32(240, 207, 131, 255) };
    private static readonly Color[] SporeBurstBase = { new Color32(201, 255, 247, 255), new Color32(196, 247, 189, 255), new Color32(228, 218, 251, 255), new Color32(255, 233, 180, 255) };
    private static readonly Color[] SporeBurstLight = { new Color32(255, 255, 255, 255), new Color32(244, 255, 240, 255), new Color32(248, 244, 255, 255), new Color32(255, 251, 238, 255) };
    private static readonly int BurstShapeId = Shader.PropertyToID("_Shape");
    private static readonly int BurstProgressId = Shader.PropertyToID("_Progress");
    private static readonly int BurstMaxRadiusId = Shader.PropertyToID("_MaxRadiusPixels");
    private static readonly int BurstSpikeId = Shader.PropertyToID("_SpikePixels");
    private static readonly int BurstLightColorId = Shader.PropertyToID("_LightColor");
    private static readonly int BurstBaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int BurstDeepColorId = Shader.PropertyToID("_DeepColor");
    private static readonly int BurstSquashId = Shader.PropertyToID("_Squash");
    private static readonly int BurstCountId = Shader.PropertyToID("_Count");
    private static readonly int BurstSeedId = Shader.PropertyToID("_Seed");

    // 별마다 붙는 폭발 범위 링·유지시간 게이지. 별 번호로 찾아 별이 터지거나 사라질 때 End()로 거둔다.
    private struct StarOverlay
    {
        public int starId;
        public PresentationLayer.VFX.VFX_StellaRange range;
        public PresentationLayer.VFX.VFX_StellaDurationGauge gauge;
    }
    private readonly List<StarOverlay> starOverlays = new List<StarOverlay>(12);

    /// <summary>본편 땅 별을 쓸 수 있어 로그라이크 별 자체 그림을 숨겨도 되는지.</summary>
    public bool bUsesMainStarVisual => null != vfx;

    // 땅 별 그림 중심이 별 위치(판정·스폰 지점)에서 떠 있는 거리. 이음선·빔·별 폭발은 그림 중심끼리 잇는다.
    private Vector3 starCenterOffset;

    /// <summary>땅 별 그림 중심이 별 바닥 위치에서 떠 있는 거리(본편 땅 별을 못 쓰면 0).</summary>
    public Vector3 StarCenterOffset => starCenterOffset;

    public void Initialize(InDungeonObjectManager _objectManager, RoguelikeSkillVfxAssets _assets, MonoBehaviour _host)
    {
        assets = _assets ?? new RoguelikeSkillVfxAssets();
        host = _host;
        vfx = null != _objectManager ? _objectManager.GetComponentInChildren<InDungeonVFXManager>(true) : null;
        laserCreator = null != _objectManager ? _objectManager.GetComponentInChildren<ConstellationPixelLaserCreator>(true) : null;
        starCenterOffset = null != vfx ? vfx.ConstellationGroundMarkVisualOffset : Vector3.zero;
    }

    public void Play(in RoguelikeSkillVfxSignal _signal, IReadOnlyList<RoguelikeStar> _stars, IReadOnlyList<Vector2Int> _links)
    {
        switch (_signal.type)
        {
            case ERoguelikeSkillVfx.StarSpawned:
                vfx?.PlayConstellationGroundMarkVFX(_signal.position, Order(_signal.position) + 20, StarGroupBase - _signal.id);
                Sound.Play(SoundID.Starappear, _signal.position);
                PlayStarOverlay(_signal.id, _signal.position, _signal.radius, _signal.duration);
                break;

            case ERoguelikeSkillVfx.StarBlast:
                vfx?.SetConstellationGroundMarkHighlightForRun(StarGroupBase - _signal.id, false);
                vfx?.BeginConstellationGroundMarkManifest(StarGroupBase - _signal.id);
                // 범위 링을 밝게 강조한 뒤 폭발을 내고, 링·게이지를 거둔다. 폭발은 별의 바닥 위치에 놓는다(별 높이는 이펙트가 맡는다).
                ActivateStarRange(_signal.id);
                vfx?.PlayStellaBurstVFX(_signal.position, _signal.radius, Order(_signal.position) + 40);
                EndStarOverlay(_signal.id);
                Sound.Play(SoundID.StarExplosion, _signal.position + starCenterOffset);
                CameraMoveController.Instance?.ShakeCamera(3f, 0.2f);
                break;

            case ERoguelikeSkillVfx.StarBlastRepeat:
                // 같은 자리의 뒤이은 폭발. 땅 별·범위 링·게이지는 첫 폭발에서 이미 거뒀으므로 폭발 그림·소리·흔들림만 낸다.
                vfx?.PlayStellaBurstVFX(_signal.position, _signal.radius, Order(_signal.position) + 40);
                Sound.Play(SoundID.StarExplosion, _signal.position + starCenterOffset);
                CameraMoveController.Instance?.ShakeCamera(3f, 0.2f);
                break;

            case ERoguelikeSkillVfx.StarHighlightOn:
            case ERoguelikeSkillVfx.StarHighlightOff:
                // 도끼 범위에 들어온 별은 나무 아웃라인처럼 강조한다(본편 땅 별이 더 밝게 번진다).
                vfx?.SetConstellationGroundMarkHighlightForRun(StarGroupBase - _signal.id, ERoguelikeSkillVfx.StarHighlightOn == _signal.type);
                break;

            case ERoguelikeSkillVfx.StarExpired:
                vfx?.SetConstellationGroundMarkHighlightForRun(StarGroupBase - _signal.id, false);
                vfx?.BeginConstellationGroundMarkManifest(StarGroupBase - _signal.id);
                EndStarOverlay(_signal.id);
                break;

            case ERoguelikeSkillVfx.SporeExplosion:
                if (null != host && host.isActiveAndEnabled) host.StartCoroutine(SporeBurstRoutine(_signal.position, sporeGeneration));
                break;

            case ERoguelikeSkillVfx.SporeBombThrown:
                if (null != host && host.isActiveAndEnabled) host.StartCoroutine(SporeBombRoutine(_signal.position2, _signal.position, _signal.duration, sporeGeneration));
                break;

            case ERoguelikeSkillVfx.SporeBigExplosion:
                // 본편 2스테이지 전리품 "포자 대폭발" 연출(응집 → 폭발). 범위는 판정과 같은 값을 넘겨 보이는 범위를 맞춘다.
                vfx?.PlaySporeBigExplosionVFX(_signal.position, _signal.radius, Mathf.Clamp(_signal.id, 1, 3));
                // 던진 포자 수류탄(duration > 0)은 본편 전리품과 같은 대폭발음을 터지는 순간에 내고 강화 연출을 덧그린다.
                // 포자 조합 대폭발은 지금처럼 포자 폭발음만 바로 낸다.
                if (_signal.duration > 0f && null != host && host.isActiveAndEnabled)
                    host.StartCoroutine(SporeGrenadeBurstRoutine(_signal.position, _signal.radius, Mathf.Clamp(_signal.id, 1, 3), sporeGeneration));
                else
                    Sound.Play(SoundID.SporeExplosion, _signal.position);
                // 포자 조합 3종은 맞힌 나무마다 대폭발이 일어나 연달아 터진다. 흔들림은 최소 간격을 두어 화면이 계속 떨리지 않게 한다.
                if (Time.time - lastSporeShakeTime >= SporeBigExplosionShakeInterval)
                {
                    lastSporeShakeTime = Time.time;
                    CameraMoveController.Instance?.ShakeCamera(2f, 0.15f);
                }
                break;

            case ERoguelikeSkillVfx.StarLinkBeam:
                FireLaser(_signal.position + starCenterOffset, _signal.position2 + starCenterOffset);
                break;

            // DroneStarShot: 레이저 그림은 본편 드론 연쇄 번개가 총구 → 별 그림 중심 → 체인 나무로 이미 그린다(Character.OnDronePriorityShot).

            case ERoguelikeSkillVfx.StarNova:
                // 섬 중심에서 섬 전체를 치는 노바라 아레나 가장자리에 맞춘 마름모 노바를 쓴다(position2 = 반폭 · 반높이, 기획서 부록 C-3 4-11).
                vfx?.PlayRoguelikeArenaNovaVFX(_signal.position, _signal.position2.x, _signal.position2.y);
                Sound.Play(SoundID.StarExplosion, _signal.position);
                CameraMoveController.Instance?.ShakeCamera(6f, 0.35f);
                break;

            case ERoguelikeSkillVfx.StarLinksChanged:
                RebuildLinkLines(_stars, _links);
                break;
        }
    }

    /// <summary>회전베기+부메랑: 날기 시작한 부메랑에 회전베기를 붙여 회수될 때까지 반복 재생한다. _radius는 회전베기 판정 반경.</summary>
    public void AttachSpinBoomerang(Transform _boomerang, float _radius)
    {
        if (null == _boomerang) return;

        DetachSpinBoomerang(_boomerang);
        WhirlwindVFX whirlwind = WhirlwindVFX.SpawnAttached(_boomerang, _radius);
        if (null == whirlwind) return;

        spinBoomerangWhirlwinds[_boomerang] = new AttachedWhirlwind { vfx = whirlwind, playId = whirlwind.PlayId };
    }

    /// <summary>회전베기+부메랑: 부메랑이 회수되거나 강제 종료되면 붙어 있던 회전베기를 바로 걷는다.</summary>
    public void DetachSpinBoomerang(Transform _boomerang)
    {
        // 파괴된 부메랑도 키로는 남아 있으므로 Unity의 null 비교가 아니라 참조로 거른다.
        if (ReferenceEquals(_boomerang, null) || false == spinBoomerangWhirlwinds.TryGetValue(_boomerang, out AttachedWhirlwind attached)) return;

        spinBoomerangWhirlwinds.Remove(_boomerang);
        if (null != attached.vfx) attached.vfx.Stop(attached.playId);
    }

    /// <summary>회전베기+부메랑: 부메랑이 멈춘 동안(WarningUI) 붙어 있는 회전베기도 그 자리에 멈춘다.</summary>
    public void SetSpinBoomerangPaused(Transform _boomerang, bool _bPaused)
    {
        if (ReferenceEquals(_boomerang, null) || false == spinBoomerangWhirlwinds.TryGetValue(_boomerang, out AttachedWhirlwind attached)) return;
        if (null != attached.vfx) attached.vfx.SetPaused(attached.playId, _bPaused);
    }

    /// <summary>회전베기+부메랑: 붙어 있는 회전베기를 모두 걷는다(웨이브 · 런 종료).</summary>
    public void DetachAllSpinBoomerangs()
    {
        if (0 == spinBoomerangWhirlwinds.Count) return;

        spinBoomerangDetachBuffer.Clear();
        foreach (KeyValuePair<Transform, AttachedWhirlwind> pair in spinBoomerangWhirlwinds) spinBoomerangDetachBuffer.Add(pair.Key);
        for (int i = 0; i < spinBoomerangDetachBuffer.Count; i++) DetachSpinBoomerang(spinBoomerangDetachBuffer[i]);
        spinBoomerangDetachBuffer.Clear();
    }

    /// <summary>
    /// 남아 있는 별(스텔라+드론 - 노바 때까지 웨이브를 넘어 유지된다)의 땅 별과 이음선 점선을 다시 그린다. 본편 나무 정리
    /// (InDungeonObjectManager.ClearTrees)가 땅 별·점선을 일괄 회수하므로 그 뒤에 부른다.
    /// </summary>
    public void RestoreStars(IReadOnlyList<RoguelikeStar> _stars, IReadOnlyList<Vector2Int> _links)
    {
        if (null == vfx || null == _stars) return;

        // 남는 별은 스텔라+드론의 별뿐이고 여기에는 범위 링·게이지를 붙이지 않으므로 다시 그릴 것이 없다.
        // 본편 정리(StopAllPooledVFX)가 풀로 거둔 항목이 남아 있으면 비운다.
        EndAllStarOverlays();

        for (int i = 0; i < _stars.Count; i++)
        {
            Vector3 pos = _stars[i].transform.position;
            // 등장 연출 없이 내려앉은 모습으로 다시 놓는다(새로 생기는 별처럼 튀어나오지 않게).
            vfx.PlayConstellationGroundMarkLandedForRun(pos, Order(pos) + 20, StarGroupBase - _stars[i].StarId);
        }

        // 본편 정리가 점선을 이미 거뒀다. 지운 적 없는 번호를 다시 지우지 않게 등록 수를 비우고 새로 깐다.
        registeredLinkCount = 0;
        RebuildLinkLines(_stars, _links);
    }

    /// <summary>
    /// 전투가 끝났다(웨이브·런 종료). 웨이브와 함께 끝나는 연출(포자 폭발·폭탄)을 멈춘다. 별은 건드리지 않는다
    /// (스텔라+드론의 별은 웨이브를 넘어 남는다 - Clear는 따로 부른다).
    /// </summary>
    public void StopCombatEffects()
    {
        sporeGeneration++;
        for (int i = 0; i < projectilePool.Count; i++)
        {
            HideSporeBomb(projectilePool[i]);
            if (null != projectilePool[i].trail) projectilePool[i].trail.Clear();
            if (null != projectilePool[i].trailCore) projectilePool[i].trailCore.Clear();
        }
        for (int i = 0; i < sporeBurstPool.Count; i++) HideSporeBurst(sporeBurstPool[i]);
        if (null != sporeBurstMotes) sporeBurstMotes.Clear();
        if (null != sporeBurstSparks) sporeBurstSparks.Clear(true);
    }

    /// <summary>
    /// 포자폭탄으로 오염된 나무 표시. 본편 포자 대폭발에 맞은 나무의 디버프 표시(TreeSporeDebuff)를 그대로 쓰고,
    /// 중첩 수(1~3)를 표시 단계로 쓴다.
    /// </summary>
    public void SetContaminated(TreeObj _tree, int _stacks)
    {
        if (null == _tree) return;
        PresentationLayer.VFX.TreeSporeDebuffVfx.Apply(_tree, ContaminationDisplayAmplify(_stacks));
    }

    /// <summary>
    /// 오염이 풀렸다. _bRestoreMain이면 본편 전리품 포자 대폭발의 피해 증폭(로그라이크에도 적용된다)이 남아 있는 나무는 그 표시로 되돌린다.
    /// 전투가 끝나 나무가 곧 정리될 때는 지우기만 한다(지우기는 관리자를 새로 만들지 않는다).
    /// </summary>
    public void ClearContaminated(TreeObj _tree, bool _bRestoreMain)
    {
        if (null == _tree) return;

        // 표시는 더 큰 단계로만 올라가므로 지운 뒤 다시 건다.
        PresentationLayer.VFX.TreeSporeDebuffVfx.Clear(_tree);
        if (_bRestoreMain && _tree.SporeDamageAmplify > 0f) PresentationLayer.VFX.TreeSporeDebuffVfx.Apply(_tree, _tree.SporeDamageAmplify);
    }

    /// <summary>
    /// 오프로드 소환 위치 · 진행 방향 표시(VFX_OffroadLane)를 시작한다(기획서 v2.8: 발동 주기 시작 ~ 발동). _halfWidth는 돌진 폭의 반폭이다.
    /// 돌려받은 표시는 컨트롤러가 들고 있다가 발동 때 Fire, 웨이브 종료 때 Cancel을 부른다. 이펙트가 없으면 null.
    /// _tiles(필드 타일맵)를 주면 물 타일 칸은 표시하지 않는다(null이면 가리지 않는다).
    /// </summary>
    public PresentationLayer.VFX.VFX_OffroadLane BeginOffroadLane(Vector3 _from, Vector3 _to, float _halfWidth, ITilemapDataProvider _tiles = null)
    {
        return null != vfx ? vfx.PlayOffroadLaneVFX(_from, _to, _halfWidth, _tiles) : null;
    }

    /// <summary>
    /// 별 표식이 찍힌 나무에 본편 별 감싸기(VFX_BrandStarWrap, 타원 궤도를 빙글빙글 도는 별)를 시작한다.
    /// 이미 같은 나무에 감싸기가 돌고 있으면 아무 일도 하지 않는다. 풀/프리팹이 없으면 조용히 건너뛴다.
    /// </summary>
    public void BeginMarkWrap(TreeObj _tree)
    {
        if (null == vfx || null == _tree || null == _tree.treeVisualComponent) return;

        PresentationLayer.VFX.VFX_BrandStarWrap existing;
        if (true == markWraps.TryGetValue(_tree, out existing))
        {
            // 던전 정리 등으로 이미 회수된 낡은 항목이면(감싸는 나무가 비어 있음) 버리고 새로 시작한다
            if (null != existing && _tree.treeVisualComponent == existing.Visual) return;
            markWraps.Remove(_tree);
        }

        PresentationLayer.VFX.VFX_BrandStarWrap wrap = vfx.BeginBrandStarWrap(_tree.treeVisualComponent);
        if (null != wrap) markWraps[_tree] = wrap;
    }

    /// <summary>
    /// 표식이 풀렸다. _bImmediate가 거짓이면 별들이 궤도 안쪽으로 모이며 사라지는 퇴장 연출 뒤 스스로 풀에 돌아가고,
    /// 참이면(나무가 죽거나 풀로 돌아가는 중) 연출 없이 바로 회수한다.
    /// </summary>
    public void EndMarkWrap(TreeObj _tree, bool _bImmediate)
    {
        if (null == _tree) return;

        PresentationLayer.VFX.VFX_BrandStarWrap wrap;
        if (false == markWraps.TryGetValue(_tree, out wrap)) return;

        markWraps.Remove(_tree);
        if (null == wrap) return;

        if (true == _bImmediate) wrap.ForceRelease();
        else wrap.End();
    }

    /// <summary>웨이브/런 종료. 표식 별 감싸기를 연출 없이 전부 회수한다.</summary>
    public void ClearMarkWraps()
    {
        foreach (KeyValuePair<TreeObj, PresentationLayer.VFX.VFX_BrandStarWrap> pair in markWraps)
        {
            if (null != pair.Value) pair.Value.ForceRelease();
        }

        markWraps.Clear();
    }

    /// <summary>중첩 수를 디버프 표시 단계(1~3)로 바꾸는 증폭 값. 단계 경계는 TreeSporeDebuffVfx.TierFromAmplify를 따른다.</summary>
    private static float ContaminationDisplayAmplify(int _stacks)
    {
        if (_stacks >= 3) return PresentationLayer.VFX.TreeSporeDebuffVfx.Tier3Threshold;
        if (_stacks >= 2) return PresentationLayer.VFX.TreeSporeDebuffVfx.Tier2Threshold;
        return PresentationLayer.VFX.TreeSporeDebuffVfx.Tier2Threshold * 0.5f;
    }

    /// <summary>웨이브가 끝나 별·이음선이 한꺼번에 치워질 때. 남은 땅 별과 점선, 범위 링·게이지를 거둔다.</summary>
    public void Clear()
    {
        if (null == vfx) return;

        vfx.ClearAllConstellationGroundMarks();
        RemoveLinkLines();
        EndAllStarOverlays();
    }

    // // 내부

    private static int Order(Vector3 _position) => -Mathf.RoundToInt(_position.y * 100f);

    /// <summary>
    /// 새 별에 폭발 범위 링(_radius)과 유지시간 게이지(_lifetime초)를 붙인다. 0 이하인 쪽은 붙이지 않는다
    /// (스텔라+드론의 별은 쳐도 터지지 않고 사라지지도 않아 둘 다 0으로 온다).
    /// </summary>
    private void PlayStarOverlay(int _starId, Vector3 _position, float _radius, float _lifetime)
    {
        if (null == vfx) return;

        StarOverlay overlay = new StarOverlay { starId = _starId };

        if (_radius > 0f)
        {
            ParticleSystem effect = vfx.PlayStellaRangeVFX(_position, _radius);
            overlay.range = null != effect ? effect.GetComponentInChildren<PresentationLayer.VFX.VFX_StellaRange>(true) : null;
        }

        if (_lifetime > 0f)
        {
            // 땅 별(+20)·폭발(+40)보다 위에 그린다.
            ParticleSystem effect = vfx.PlayStellaGaugeVFX(_position, _lifetime, Order(_position) + 50);
            overlay.gauge = null != effect ? effect.GetComponentInChildren<PresentationLayer.VFX.VFX_StellaDurationGauge>(true) : null;
        }

        if (null == overlay.range && null == overlay.gauge) return;

        ForgetReusedOverlay(overlay.range, overlay.gauge);
        starOverlays.Add(overlay);
    }

    /// <summary>
    /// 방금 꺼낸 인스턴스를 아직 들고 있는 다른 별 항목에서 뺀다. 게이지는 수명이 다하면 스스로, 링은 루트 수명(60초)이 끝나면
    /// 풀로 돌아가므로 그 사이 다른 별이 같은 인스턴스를 꺼낼 수 있다 - 옛 별의 End()가 새 별의 그림을 끄지 않게 한다.
    /// </summary>
    private void ForgetReusedOverlay(PresentationLayer.VFX.VFX_StellaRange _range, PresentationLayer.VFX.VFX_StellaDurationGauge _gauge)
    {
        for (int i = starOverlays.Count - 1; i >= 0; i--)
        {
            StarOverlay overlay = starOverlays[i];
            if (null != _range && overlay.range == _range) overlay.range = null;
            if (null != _gauge && overlay.gauge == _gauge) overlay.gauge = null;

            if (null == overlay.range && null == overlay.gauge) starOverlays.RemoveAt(i);
            else starOverlays[i] = overlay;
        }
    }

    private int FindStarOverlay(int _starId)
    {
        for (int i = 0; i < starOverlays.Count; i++)
        {
            if (starOverlays[i].starId == _starId) return i;
        }

        return -1;
    }

    /// <summary>별이 터지기 직전 범위 링을 밝게 강조한다(VFX_StellaBurst 재생 직전).</summary>
    private void ActivateStarRange(int _starId)
    {
        int index = FindStarOverlay(_starId);
        if (index < 0) return;

        PresentationLayer.VFX.VFX_StellaRange range = starOverlays[index].range;
        if (null != range && range.isActiveAndEnabled) range.Activate();
    }

    /// <summary>별이 터지거나 사라졌다. 링은 깜빡이며, 게이지는 퇴장 연출 뒤 스스로 풀로 돌아간다.</summary>
    private void EndStarOverlay(int _starId)
    {
        int index = FindStarOverlay(_starId);
        if (index < 0) return;

        EndOverlay(starOverlays[index]);
        starOverlays.RemoveAt(index);
    }

    private void EndAllStarOverlays()
    {
        for (int i = 0; i < starOverlays.Count; i++) EndOverlay(starOverlays[i]);
        starOverlays.Clear();
    }

    // 이미 풀로 돌아간(꺼진) 인스턴스는 건드리지 않는다.
    private static void EndOverlay(StarOverlay _overlay)
    {
        if (null != _overlay.range && _overlay.range.isActiveAndEnabled) _overlay.range.End();
        if (null != _overlay.gauge && _overlay.gauge.isActiveAndEnabled) _overlay.gauge.End();
    }

    /// <summary>
    /// 이음선 하나에 본편 드론 레이저를 쏜다. 레이저 한 개는 다시 쏘면 처음부터 다시 터지므로(본편 Drone.chainZap) 이음선마다
    /// 따로 둔다. 발사음은 본편 드론 발사음(발사·타격·전기 세 겹)을 한 번의 발사(같은 프레임의 이음선 전부)에 한 번만 낸다.
    /// </summary>
    private void FireLaser(Vector3 _from, Vector3 _to)
    {
        PresentationLayer.VFX.VFX_DroneLaser laser = GetDroneLaser();
        if (null != laser)
        {
            laser.PlayZap(_from, _to);
        }
        else
        {
            // 드론 레이저 에셋이 없으면 본편 별자리 레이저로 대신 그린다.
            PresentationLayer.VFX.ConstellationPixelLaser fallback = null != laserCreator ? laserCreator.Get() : null;
            if (null != fallback)
            {
                fallback.ApplyStellaTint();
                fallback.PlayLaser(_from, _to);
            }
        }

        if (lastBeamSoundFrame == Time.frameCount) return;
        lastBeamSoundFrame = Time.frameCount;

        Vector3 mid = (_from + _to) * 0.5f;
        Sound.Play(SoundID.SFXBeamFire, mid);
        Sound.Play(SoundID.SFXPunchImpact, mid);
        Sound.Play(SoundID.SFXVoltageImpact, mid);
    }

    private PresentationLayer.VFX.VFX_DroneLaser GetDroneLaser()
    {
        if (null == assets.droneLaserPrefab || null == host) return null;

        float now = Time.time;
        for (int i = 0; i < droneLasers.Count; i++)
        {
            if (null == droneLasers[i] || now - droneLaserLastPlay[i] < DroneLaserBusySeconds) continue;
            droneLaserLastPlay[i] = now;
            return droneLasers[i];
        }

        PresentationLayer.VFX.VFX_DroneLaser created = UnityEngine.Object.Instantiate(assets.droneLaserPrefab, host.transform);
        created.transform.localPosition = Vector3.zero;
        // 이음선 레이저는 스텔라 + 드론 조합에서만 쏘므로 늘 조합 푸른색이다(기획서 v3.0 11-12 6-2).
        created.SetTint(PresentationLayer.VFX.EDroneLaserTint.Stella);
        droneLasers.Add(created);
        droneLaserLastPlay.Add(now);
        return created;
    }

    private void RebuildLinkLines(IReadOnlyList<RoguelikeStar> _stars, IReadOnlyList<Vector2Int> _links)
    {
        if (null == vfx) return;

        RemoveLinkLines();
        if (null == _stars || null == _links || 0 == _links.Count) return;

        // 별자리 점선 전체의 표시 여부("별자리 발현" 특성)는 건드리지 않는다 - 그러면 같은 필드의 본편 별자리 점선까지
        // 켜지거나 꺼진다. 로그라이크 이음선만 늘 보이게 등록한다.
        for (int i = 0; i < _links.Count; i++)
        {
            Vector2Int link = _links[i];
            if (link.x < 0 || link.y < 0 || link.x >= _stars.Count || link.y >= _stars.Count) continue;

            linkPoints[0] = _stars[link.x].transform.position + starCenterOffset;
            linkPoints[1] = _stars[link.y].transform.position + starCenterOffset;
            vfx.RegisterConstellationDottedLineAlwaysVisibleForRun(LinkGroupBase - i, linkPoints, true);
            registeredLinkCount = i + 1;
        }
    }

    private void RemoveLinkLines()
    {
        if (null == vfx) return;
        for (int i = 0; i < registeredLinkCount; i++) vfx.RemoveConstellationDottedLine(LinkGroupBase - i);
        registeredLinkCount = 0;
    }

    /// <summary>본편 포자 폭발(InDungeonObjectManager.ShieldExplosionRoutine)과 같은 4연발: 좌우를 번갈아 퍼지며 폭발음이 난다.</summary>
    private IEnumerator SporeBurstRoutine(Vector3 _position, int _generation)
    {
        if (null == vfx) yield break;

        for (int i = 0; i < SporeBursts; i++)
        {
            if (_generation != sporeGeneration) yield break;

            float side = 0 == (i & 1) ? -1f : 1f;
            Vector2 offset = new Vector2(side * SporeBurstSpread, (i < 2 ? 0.5f : 0f) + UnityEngine.Random.Range(-0.1f, 0.1f));
            Vector3 pos = _position + (Vector3)offset;
            vfx.PlaySporeExplosionVFX(pos, offset);
            Sound.Play(SoundID.SporeExplosion, pos);

            yield return new WaitForSeconds(SporeBurstInterval);
        }
    }

    /// <summary>
    /// 던진 포자 수류탄의 대폭발. 본편 연출(응집 0.2초 → 폭발)은 신호 순간 이미 시작됐다.
    ///   소리: 본편 전리품 포자 대폭발과 같이 터지는 순간보다 음원 앞 무음(0.1초)만큼 먼저 SporeBigExplosion을 낸다.
    ///   강화 연출(터지는 순간부터): 본편 연막이 범위 안쪽을 덮으므로 연막 밖으로 뻗게 그린다.
    ///     공중 섬광(흰 핵 → 단계 색 띠) + 연막 밖까지 뻗는 X자 광선, 연막 가장자리를 살짝 넘는 얇고 반투명한 바닥 충격파(체커 꼬리 · 디더로 흩어짐),
    ///     연막이 피어 있는 동안 연막 위에서 번갈아 반짝이는 십자 별 · 터지는 포자 고리, 연막 위로 솟구치며 깜빡이는 포자, 터질 때부터 불규칙하게 뿜어져 짧은 불티 줄을 끌며 휘어 떨어지는 폭죽 불꽃.
    ///     색은 본편 대폭발과 같은 단계(1~3) 팔레트.
    /// </summary>
    private IEnumerator SporeGrenadeBurstRoutine(Vector3 _position, float _radius, int _tier, int _generation)
    {
        yield return SporeBigExplosionSoundWait;
        if (_generation != sporeGeneration) yield break;
        Sound.Play(SoundID.SporeBigExplosion, _position);

        yield return SporeBurstAfterSoundWait;
        if (_generation != sporeGeneration) yield break;

        SporeBurstVisual visual = GetSporeBurst();
        if (null == visual) yield break;

        // 본편 대폭발과 같은 크기 기준: 범위(픽셀) / 80 배율, 연막 중심은 바닥에서 18픽셀 x 배율 위.
        float rangePixels = Mathf.Clamp(Mathf.Round(_radius * BurstPixelsPerUnit), 4f, 140f);
        float sizeScale = rangePixels / SporeBurstSizeBasePixels;
        float flashRadius = Mathf.Max(5f, Mathf.Round(rangePixels * SporeBurstFlashRadiusShare));
        float spikePixels = Mathf.Round(rangePixels * SporeBurstSpikeShare);
        float shockRadius = Mathf.Round(rangePixels * SporeBurstShockRadiusShare);
        float cloudRadius = Mathf.Max(4f, Mathf.Round(rangePixels * SporeBurstCloudRadiusShare));
        Vector3 flashCenter = _position + new Vector3(0f, Mathf.Round(SporeBurstPuffHeightPixels * sizeScale) / BurstPixelsPerUnit, 0f);

        // 섬광 쿼드는 X자 광선(대각선이라 가로 · 세로 0.71배)과 핵이, 충격파 쿼드는 땅 타원(세로 0.5배) 고리가 들어가게 둔다.
        float flashHalf = Mathf.Max(spikePixels * 0.7071f, flashRadius) + 2f;
        float flashSide = 2f * flashHalf / BurstPixelsPerUnit;
        float shockWidth = 2f * (shockRadius + 2f) / BurstPixelsPerUnit;
        float shockHeight = 2f * (shockRadius * PresentationLayer.VFX.VFX_SporeBigExplosion.GroundSquashY + 2f) / BurstPixelsPerUnit;

        Transform flashTransform = visual.flash.transform;
        flashTransform.position = flashCenter;
        flashTransform.localScale = new Vector3(flashSide, flashSide, 1f);
        Transform shockTransform = visual.shock.transform;
        shockTransform.position = _position;
        shockTransform.localScale = new Vector3(shockWidth, shockHeight, 1f);
        // 반짝임 쿼드는 연막 타원 + 큰 별 팔(5픽셀) · 고리와 그 테두리(1픽셀)가 들어가게 둔다.
        Transform cloudTransform = visual.cloud.transform;
        cloudTransform.position = flashCenter;
        cloudTransform.localScale = new Vector3(2f * (cloudRadius + 7f) / BurstPixelsPerUnit, 2f * (cloudRadius * SporeBurstCloudSquash + 7f) / BurstPixelsPerUnit, 1f);

        SetSporeBurstBlock(visual.flash, 0f, flashRadius, spikePixels, _tier);
        SetSporeBurstBlock(visual.shock, 1f, shockRadius, 0f, _tier);
        SetSporeBurstBlock(visual.cloud, 2f, cloudRadius, 0f, _tier);
        visual.cloud.GetPropertyBlock(sporeBurstBlock);
        sporeBurstBlock.SetFloat(BurstSquashId, SporeBurstCloudSquash);
        sporeBurstBlock.SetFloat(BurstCountId, Mathf.Clamp(assets.sporeBurstCloudSparkleCount, 0, 24));
        // 터질 때마다 반짝이는 자리가 달라지게 한다(게임 쪽 UnityEngine.Random 순서는 건드리지 않는다).
        sporeBurstBlock.SetFloat(BurstSeedId, (float)(trailRandom.NextDouble() * 97.0));
        visual.cloud.SetPropertyBlock(sporeBurstBlock);
        visual.flash.gameObject.SetActive(true);
        visual.shock.gameObject.SetActive(true);
        visual.cloud.gameObject.SetActive(true);

        int moteCount = Mathf.Max(0, assets.sporeBurstMoteCount);
        int firstMotes = Mathf.RoundToInt(moteCount * SporeBurstMoteFirstShare);
        EmitSporeBurstMotes(flashCenter, rangePixels, _tier, firstMotes);
        // 폭죽 불꽃: 개수를 터질 때마다 흔들고, 처음 한 번에 일부를 뿜은 뒤 나머지는 불규칙한 간격 · 묶음으로 뿜는다.
        float sparkScatter = flashRadius * 0.6f / BurstPixelsPerUnit;
        int sparksLeft = Mathf.RoundToInt(Mathf.Max(0, assets.sporeBurstSparkCount) * Mathf.Lerp(0.7f, 1.3f, (float)trailRandom.NextDouble()));
        int firstSparks = Mathf.Min(sparksLeft, Mathf.RoundToInt(sparksLeft * Mathf.Lerp(0.25f, 0.45f, (float)trailRandom.NextDouble())));
        EmitSporeBurstSparks(flashCenter, sparkScatter, sizeScale, _tier, firstSparks);
        sparksLeft -= firstSparks;
        float sparkSpewSeconds = Mathf.Max(0f, assets.sporeBurstSparkSpewSeconds);
        float nextSparkAt = Mathf.Lerp(0.01f, 0.06f, (float)trailRandom.NextDouble());

        float flashSeconds = Mathf.Max(0.05f, assets.sporeBurstFlashSeconds);
        float shockSeconds = Mathf.Max(0.05f, assets.sporeBurstShockSeconds);
        float cloudSeconds = Mathf.Max(0.05f, assets.sporeBurstCloudSeconds);
        float secondMotesAt = 0.12f;
        bool bSecondMotes = false;
        float elapsed = 0f;
        while (elapsed < flashSeconds || elapsed < shockSeconds || elapsed < cloudSeconds || false == bSecondMotes || (sparksLeft > 0 && elapsed < sparkSpewSeconds))
        {
            yield return null;
            if (_generation != sporeGeneration) break;

            elapsed += Time.deltaTime;
            UpdateSporeBurstProgress(visual.flash, elapsed / flashSeconds);
            UpdateSporeBurstProgress(visual.shock, elapsed / shockSeconds);
            UpdateSporeBurstProgress(visual.cloud, elapsed / cloudSeconds);

            // 띄엄띄엄 뿜기: 1~4개 묶음을 0.02~0.09초 간격으로. 뿜는 시간이 끝나면 남은 것을 마지막 묶음으로 낸다.
            if (sparksLeft > 0 && elapsed >= nextSparkAt)
            {
                double roll = trailRandom.NextDouble();
                int clump = roll < 0.45 ? 1 : (roll < 0.75 ? 2 : (roll < 0.92 ? 3 : 4));
                if (elapsed >= sparkSpewSeconds) clump = sparksLeft;
                clump = Mathf.Min(clump, sparksLeft);
                EmitSporeBurstSparks(flashCenter, sparkScatter, sizeScale, _tier, clump);
                sparksLeft -= clump;
                nextSparkAt = elapsed + Mathf.Lerp(0.02f, 0.09f, (float)trailRandom.NextDouble());
            }

            // 나머지 포자는 조금 뒤에 뿜어 한 번에 다 솟고 끝나지 않고 이어서 피어오르게 한다.
            if (false == bSecondMotes && elapsed >= secondMotesAt)
            {
                bSecondMotes = true;
                EmitSporeBurstMotes(flashCenter, rangePixels, _tier, moteCount - firstMotes);
            }
        }

        HideSporeBurst(visual);
    }

    private void UpdateSporeBurstProgress(MeshRenderer _renderer, float _progress)
    {
        if (false == _renderer.gameObject.activeSelf) return;
        if (_progress >= 1f)
        {
            _renderer.gameObject.SetActive(false);
            return;
        }

        _renderer.GetPropertyBlock(sporeBurstBlock);
        sporeBurstBlock.SetFloat(BurstProgressId, _progress);
        _renderer.SetPropertyBlock(sporeBurstBlock);
    }

    private void SetSporeBurstBlock(MeshRenderer _renderer, float _shape, float _radiusPixels, float _spikePixels, int _tier)
    {
        int tier = Mathf.Clamp(_tier, 0, SporeBurstBase.Length - 1);
        _renderer.GetPropertyBlock(sporeBurstBlock);
        sporeBurstBlock.SetFloat(BurstShapeId, _shape);
        sporeBurstBlock.SetFloat(BurstMaxRadiusId, _radiusPixels);
        sporeBurstBlock.SetFloat(BurstSpikeId, _spikePixels);
        sporeBurstBlock.SetFloat(BurstProgressId, 0f);
        sporeBurstBlock.SetColor(BurstLightColorId, SporeBurstLight[tier]);
        sporeBurstBlock.SetColor(BurstBaseColorId, SporeBurstBase[tier]);
        sporeBurstBlock.SetColor(BurstDeepColorId, SporeBurstDeep[tier]);
        _renderer.SetPropertyBlock(sporeBurstBlock);
    }

    /// <summary>
    /// 연막 안(연막 중심 둘레의 납작한 타원)에서 반짝이 포자를 _count개 솟구치게 한다. 흰 · 밝은 · 기본 색이 섞인 1~2픽셀이고,
    /// 바깥쪽으로 조금 벌어지며 연막 위로 올라가 천천히 느려지고, 깜빡이다 사라진다.
    /// </summary>
    private void EmitSporeBurstMotes(Vector3 _center, float _rangePixels, int _tier, int _count)
    {
        if (null == sporeBurstMotes || _count <= 0) return;

        int tier = Mathf.Clamp(_tier, 0, SporeBurstBase.Length - 1);
        float spreadX = _rangePixels * SporeBurstMoteSpreadX / BurstPixelsPerUnit;
        float spreadY = _rangePixels * SporeBurstMoteSpreadY / BurstPixelsPerUnit;
        for (int i = 0; i < _count; i++)
        {
            float angle = (float)trailRandom.NextDouble() * Mathf.PI * 2f;
            float distance = Mathf.Sqrt((float)trailRandom.NextDouble());
            Vector3 offset = new Vector3(Mathf.Cos(angle) * spreadX, Mathf.Sin(angle) * spreadY, 0f) * distance;
            float rise = Mathf.Lerp(assets.sporeBurstMoteRiseSpeed.x, assets.sporeBurstMoteRiseSpeed.y, (float)trailRandom.NextDouble());
            double pick = trailRandom.NextDouble();
            Color color = pick < 0.5 ? Color.white : (pick < 0.8 ? SporeBurstLight[tier] : SporeBurstBase[tier]);

            ParticleSystem.EmitParams mote = new ParticleSystem.EmitParams
            {
                position = _center + offset,
                velocity = new Vector3(offset.x * 0.8f, rise, 0f),
                startSize = (trailRandom.NextDouble() < 0.55 ? 1f : 2f) / BurstPixelsPerUnit,
                startLifetime = Mathf.Lerp(assets.sporeBurstMoteLifetime.x, assets.sporeBurstMoteLifetime.y, (float)trailRandom.NextDouble()),
                startColor = color,
                applyShapeToPosition = false,
            };
            sporeBurstMotes.Emit(mote, 1);
        }
    }

    /// <summary>
    /// 폭죽 불꽃 _count개: 섬광 핵 안(_center 둘레 반지름 _scatter 유닛) 아무 데서나, 위쪽으로 치우친 제멋대로 방향
    /// (위를 중심으로 ±85도 - 아래로 쏘는 것 없이, 가운데가 잦은 삼각 분포)과 넓게 흩은 속도 · 수명으로 튄다. 크기 · 색 · 깜빡임도 제각각.
    /// 속도는 범위의 제곱근에 비례한다(본편 대폭발 크기 기준 배율).
    /// </summary>
    private void EmitSporeBurstSparks(Vector3 _center, float _scatter, float _sizeScale, int _tier, int _count)
    {
        if (null == sporeBurstSparks || _count <= 0) return;

        int tier = Mathf.Clamp(_tier, 0, SporeBurstBase.Length - 1);
        float speedScale = Mathf.Sqrt(Mathf.Max(0.5f, _sizeScale));
        for (int i = 0; i < _count; i++)
        {
            float spread = ((float)trailRandom.NextDouble() + (float)trailRandom.NextDouble() - 1f) * 85f;
            float angle = (90f + spread) * Mathf.Deg2Rad;
            // 속도는 느린 쪽이 조금 더 잦게(제곱) 흩어 짧게 튀는 것과 멀리 날아가는 것이 섞이게 한다.
            float speedRoll = (float)trailRandom.NextDouble();
            float speed = Mathf.Lerp(assets.sporeBurstSparkSpeed.x, assets.sporeBurstSparkSpeed.y, speedRoll * speedRoll) * speedScale;
            float offsetAngle = (float)trailRandom.NextDouble() * Mathf.PI * 2f;
            float offsetDistance = Mathf.Sqrt((float)trailRandom.NextDouble()) * _scatter;
            Vector3 offset = new Vector3(Mathf.Cos(offsetAngle), Mathf.Sin(offsetAngle) * 0.7f, 0f) * offsetDistance;
            double pick = trailRandom.NextDouble();
            Color color = pick < 0.45 ? Color.white : (pick < 0.75 ? SporeBurstLight[tier] : SporeBurstBase[tier]);

            ParticleSystem.EmitParams spark = new ParticleSystem.EmitParams
            {
                position = _center + offset,
                velocity = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * speed,
                startSize = (trailRandom.NextDouble() < 0.6 ? 2f : 1f) / BurstPixelsPerUnit,
                startLifetime = Mathf.Lerp(assets.sporeBurstSparkLifetime.x, assets.sporeBurstSparkLifetime.y, (float)trailRandom.NextDouble()),
                startColor = color,
                applyShapeToPosition = false,
            };
            sporeBurstSparks.Emit(spark, 1);
        }
    }

    private static void HideSporeBurst(SporeBurstVisual _visual)
    {
        if (null != _visual.flash) _visual.flash.gameObject.SetActive(false);
        if (null != _visual.shock) _visual.shock.gameObject.SetActive(false);
        if (null != _visual.cloud) _visual.cloud.gameObject.SetActive(false);
    }

    private SporeBurstVisual GetSporeBurst()
    {
        if (null == assets.sporeBurstMaterial || null == host) return null;

        for (int i = 0; i < sporeBurstPool.Count; i++)
        {
            SporeBurstVisual pooled = sporeBurstPool[i];
            if (null != pooled.flash && null != pooled.shock && null != pooled.cloud
                && false == pooled.flash.gameObject.activeSelf && false == pooled.shock.gameObject.activeSelf && false == pooled.cloud.gameObject.activeSelf) return pooled;
        }

        if (null == sporeBurstBlock) sporeBurstBlock = new MaterialPropertyBlock();
        if (null == sporeBurstMotes && null != assets.sporeBombTrailMaterial) sporeBurstMotes = CreateSporeBurstMoteSystem();
        if (null == sporeBurstSparks && null != assets.sporeBombTrailMaterial) sporeBurstSparks = CreateSporeBurstSparkSystem();

        SporeBurstVisual visual = new SporeBurstVisual
        {
            flash = CreateSporeBurstQuad("RoguelikeSporeBurstFlash", SporeBurstFlashLayer, SporeBurstFlashOrder),
            shock = CreateSporeBurstQuad("RoguelikeSporeBurstShock", SporeBurstShockLayer, SporeBurstShockOrder),
            cloud = CreateSporeBurstQuad("RoguelikeSporeBurstCloudSparkles", SporeBurstFlashLayer, SporeBurstCloudOrder),
        };
        sporeBurstPool.Add(visual);
        return visual;
    }

    /// <summary>
    /// 솟구치는 포자 입자계. 꼬리의 흩날리는 포자와 같은 구성에서, 높이 솟도록 감속을 약하게 하고
    /// 알파를 계단식으로 껐다 켜 깜빡이게 한다(수명이 저마다 달라 깜빡이는 때가 어긋난다).
    /// </summary>
    private ParticleSystem CreateSporeBurstMoteSystem()
    {
        ParticleSystem system = CreateTrailSystem("RoguelikeSporeBurstMotes", false, out ParticleSystemRenderer renderer);
        renderer.sortingLayerName = SporeBurstFlashLayer;
        renderer.sortingOrder = SporeBurstFlashOrder + 1;

        ParticleSystem.LimitVelocityOverLifetimeModule limit = system.limitVelocityOverLifetime;
        limit.dampen = 0.03f;

        Gradient twinkle = new Gradient { mode = GradientMode.Fixed };
        twinkle.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[]
            {
                new GradientAlphaKey(1f, 0.45f), new GradientAlphaKey(0.3f, 0.53f), new GradientAlphaKey(1f, 0.63f), new GradientAlphaKey(0.3f, 0.71f),
                new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0.3f, 0.88f), new GradientAlphaKey(0.85f, 0.95f), new GradientAlphaKey(0f, 1f),
            });
        ParticleSystem.ColorOverLifetimeModule colorOverLifetime = system.colorOverLifetime;
        colorOverLifetime.color = new ParticleSystem.MinMaxGradient(twinkle);
        return system;
    }

    /// <summary>
    /// 폭죽 불꽃 입자계. 머리(1~2픽셀, 2픽셀은 수명 60%부터 1픽셀)는 공기 저항으로 금방 느려져(떨어지는 속도도 낮게 묶여) 폭발 둘레에서 휘어 내려앉고,
    /// 두 가지 깜빡임 중 하나를 무작위로 받아(수명도 제각각이라 박자가 어긋난다) 반짝이다 꺼진다.
    /// 자식 입자계가 머리가 지나간 픽셀마다 머리 색 1픽셀을 남겨 짧게 끌리는 불티 줄(길이 제각각)을 만든다.
    /// </summary>
    private ParticleSystem CreateSporeBurstSparkSystem()
    {
        ParticleSystem system = CreateTrailSystem("RoguelikeSporeBurstSparks", false, out ParticleSystemRenderer renderer);
        renderer.sortingLayerName = SporeBurstFlashLayer;
        renderer.sortingOrder = SporeBurstFlashOrder + 3;

        ParticleSystem.MainModule main = system.main;
        main.gravityModifier = assets.sporeBurstSparkGravity;
        ParticleSystem.LimitVelocityOverLifetimeModule limit = system.limitVelocityOverLifetime;
        limit.dampen = 0.045f;

        Gradient flickerA = new Gradient { mode = GradientMode.Fixed };
        flickerA.SetKeys(
            new[] { new GradientColorKey(Color.white, 0.5f), new GradientColorKey(new Color(0.85f, 0.85f, 0.85f), 1f) },
            new[]
            {
                new GradientAlphaKey(1f, 0.35f), new GradientAlphaKey(0.45f, 0.42f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0.3f, 0.66f),
                new GradientAlphaKey(0.9f, 0.8f), new GradientAlphaKey(0.35f, 0.88f), new GradientAlphaKey(0.7f, 0.95f), new GradientAlphaKey(0f, 1f),
            });
        Gradient flickerB = new Gradient { mode = GradientMode.Fixed };
        flickerB.SetKeys(
            new[] { new GradientColorKey(Color.white, 0.6f), new GradientColorKey(new Color(0.8f, 0.8f, 0.8f), 1f) },
            new[]
            {
                new GradientAlphaKey(1f, 0.55f), new GradientAlphaKey(0.35f, 0.6f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0.5f, 0.76f),
                new GradientAlphaKey(0.85f, 0.9f), new GradientAlphaKey(0f, 1f),
            });
        ParticleSystem.ColorOverLifetimeModule colorOverLifetime = system.colorOverLifetime;
        colorOverLifetime.color = new ParticleSystem.MinMaxGradient(flickerA, flickerB);

        ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
        size.enabled = true;
        AnimationCurve step = new AnimationCurve(new Keyframe(0f, 1f, 0f, 0f), new Keyframe(0.6f, 1f, 0f, 0f), new Keyframe(0.601f, 0.5f, 0f, 0f), new Keyframe(1f, 0.5f, 0f, 0f));
        size.size = new ParticleSystem.MinMaxCurve(1f, step);

        // 불티 줄: 머리가 지나간 픽셀마다 1픽셀을 남긴다(머리 색을 물려받는다). 남는 시간이 제각각이라 줄 길이가 들쭉날쭉하다.
        GameObject tailGo = new GameObject("RoguelikeSporeBurstSparkTails");
        tailGo.transform.SetParent(system.transform, false);
        ParticleSystem tail = tailGo.AddComponent<ParticleSystem>();
        tail.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule tailMain = tail.main;
        tailMain.playOnAwake = false;
        tailMain.loop = true;
        tailMain.duration = 10f;
        tailMain.simulationSpace = ParticleSystemSimulationSpace.World;
        tailMain.scalingMode = ParticleSystemScalingMode.Hierarchy;
        tailMain.maxParticles = 2048;
        tailMain.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        tailMain.startLifetime = new ParticleSystem.MinMaxCurve(0.1f, 0.28f);
        tailMain.startSpeed = 0f;
        tailMain.startSize = 1f / BurstPixelsPerUnit;
        tailMain.startColor = Color.white;
        ParticleSystem.EmissionModule tailEmission = tail.emission;
        tailEmission.enabled = true;
        tailEmission.rateOverTime = 0f;
        tailEmission.rateOverDistance = BurstPixelsPerUnit;
        ParticleSystem.ShapeModule tailShape = tail.shape;
        tailShape.enabled = false;

        Gradient tailFade = new Gradient { mode = GradientMode.Fixed };
        tailFade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0.3f), new GradientColorKey(new Color(0.8f, 0.8f, 0.8f), 0.65f), new GradientColorKey(new Color(0.6f, 0.6f, 0.6f), 1f) },
            new[] { new GradientAlphaKey(0.9f, 0.3f), new GradientAlphaKey(0.6f, 0.65f), new GradientAlphaKey(0.3f, 1f) });
        ParticleSystem.ColorOverLifetimeModule tailColor = tail.colorOverLifetime;
        tailColor.enabled = true;
        tailColor.color = new ParticleSystem.MinMaxGradient(tailFade);

        ParticleSystemRenderer tailRenderer = tailGo.GetComponent<ParticleSystemRenderer>();
        tailRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        tailRenderer.alignment = ParticleSystemRenderSpace.View;
        tailRenderer.sharedMaterial = assets.sporeBombTrailMaterial;
        tailRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        tailRenderer.receiveShadows = false;
        tailRenderer.minParticleSize = 0f;
        tailRenderer.maxParticleSize = 1f;
        tailRenderer.sortingLayerName = SporeBurstFlashLayer;
        tailRenderer.sortingOrder = SporeBurstFlashOrder + 2;

        ParticleSystem.SubEmittersModule subEmitters = system.subEmitters;
        subEmitters.enabled = true;
        subEmitters.AddSubEmitter(tail, ParticleSystemSubEmitterType.Birth, ParticleSystemSubEmitterProperties.InheritColor);
        system.Play(true);
        return system;
    }

    private MeshRenderer CreateSporeBurstQuad(string _name, string _layer, int _order)
    {
        GameObject go = new GameObject(_name);
        go.transform.SetParent(host.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = GetAuraQuad();
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = assets.sporeBurstMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.sortingLayerName = _layer;
        renderer.sortingOrder = _order;
        go.SetActive(false);
        return renderer;
    }

    /// <summary>
    /// 캐릭터 쪽에서 포자 수류탄을 포물선으로 던진다(기획서 v2.5 6-1 포자 수류탄 연출).
    ///   비행: 빙글빙글 돌며 날아가고, 빠르게 오르내릴 때 세로로 늘어났다가 꼭대기에서 원래 모양으로 돌아온다(스쿼시/스트레치).
    ///         높이 날 때는 나무에 가리지 않게 나무보다 위 층(FlyingItem)에 그리고, 내려오다 sporeBombGroundSortHeight 아래가 되면
    ///         Objects 층에서 땅 위치(그림 아랫단) 기준으로 나무 · 캐릭터와 앞뒤를 맞춘다(뒤쪽 나무 앞, 앞쪽 나무 뒤).
    ///   착지: 같은 바닥 정렬로 납작하게 찌그러졌다가 감쇠하며 출렁이고(젤리 같은 탄성), 마지막에 부풀어 오르며 사라진다.
    /// 찌그러짐은 부모(월드 축), 회전은 자식에 걸어 돌면서도 늘어나는 방향이 화면 위아래로 유지된다.
    /// 대폭발은 착지 뒤 착지 대기(sporeBombLandHoldSeconds)가 지나 SporeBigExplosion 신호가 그린다.
    /// </summary>
    private IEnumerator SporeBombRoutine(Vector3 _from, Vector3 _to, float _throwSeconds, int _generation)
    {
        SporeBombVisual projectile = GetProjectile();
        if (null == projectile) yield break;

        Transform squash = projectile.root.transform;
        Transform spin = projectile.spin;

        float throwSeconds = Mathf.Max(0.05f, _throwSeconds);
        float stretchAmount = Mathf.Clamp01(assets.sporeBombFlightStretch);
        float groundSortHeight = Mathf.Max(0f, assets.sporeBombGroundSortHeight);
        squash.localScale = Vector3.one;
        spin.localRotation = Quaternion.identity;
        SetSporeBombSorting(projectile, SporeBombFlightLayer, SporeBombFlightOrder);
        PlaceSporeBombShadow(projectile, _from, 0f);
        projectile.root.SetActive(true);
        if (null != projectile.shadow) projectile.shadow.gameObject.SetActive(true);
        PlaceSporeBombAura(projectile, _from);
        if (null != projectile.aura) projectile.aura.gameObject.SetActive(true);

        // 꼬리: 지난 프레임 위치에서 이번 위치까지 지나간 거리를 일정 간격으로 끊어 알갱이를 남긴다(프레임 속도와 무관한 촘촘함).
        Vector3 trailFrom = _from;
        float trailCarry = 0f;
        int trailCount = 0;

        float elapsed = 0f;
        while (elapsed < throwSeconds)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / throwSeconds);
            Vector3 ground = Vector3.Lerp(_from, _to, t);
            float height = Mathf.Sin(t * Mathf.PI) * assets.sporeBombArcHeight;
            Vector3 pos = ground;
            pos.y += height;
            squash.position = pos;
            PlaceSporeBombShadow(projectile, ground, height);
            PlaceSporeBombAura(projectile, pos);
            EmitSporeBombTrail(projectile, trailFrom, pos, ref trailCarry, ref trailCount);
            trailFrom = pos;

            // 내려오는 중 낮아지면 땅 위치(그림 아랫단) 기준 바닥 정렬로 바꾼다. 매 프레임 땅 위치를 따라 순서를 갱신한다.
            if (t > 0.5f && height < groundSortHeight)
                SetSporeBombSorting(projectile, SporeBombGroundLayer, GroundOrder(ground));

            // 세로 속도(포물선의 기울기)가 클수록 늘어난다. 부피가 대략 유지되게 가로는 그만큼 줄인다.
            float stretch = 1f + stretchAmount * Mathf.Abs(Mathf.Cos(t * Mathf.PI));
            squash.localScale = new Vector3(1f / Mathf.Sqrt(stretch), stretch, 1f);
            spin.Rotate(0f, 0f, -assets.sporeBombSpinSpeed * Time.deltaTime);
            yield return null;

            if (_generation != sporeGeneration)
            {
                HideSporeBomb(projectile);
                yield break;
            }
        }

        // 착지. 회전을 바로 세우고(바닥에 철퍼덕 붙는다), 찌그러졌다 출렁이다 부풀며 사라진다.
        squash.position = _to;
        spin.localRotation = Quaternion.identity;
        PlaceSporeBombShadow(projectile, _to, 0f);
        PlaceSporeBombAura(projectile, _to);
        EmitSporeBombTrail(projectile, trailFrom, _to, ref trailCarry, ref trailCount);
        SetSporeBombSorting(projectile, SporeBombGroundLayer, GroundOrder(_to));

        float landSeconds = Mathf.Max(0.05f, assets.sporeBombLandSeconds);
        float squashAmount = Mathf.Clamp(assets.sporeBombLandSquash, 0f, 0.9f);
        float omega = Mathf.Max(0f, assets.sporeBombWobbleFrequency) * 2f * Mathf.PI;
        // 마지막 이 비율 동안 부풀어 오른다.
        const float PopShare = 0.3f;

        elapsed = 0f;
        while (elapsed < landSeconds)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / landSeconds);

            // 감쇠 진동: 0초에 가장 납작(세로 1 - squash, 가로 1 + squash)하고, 출렁이며 원래 모양으로 잦아든다.
            float wobble = squashAmount * Mathf.Exp(-assets.sporeBombWobbleDamping * elapsed) * Mathf.Cos(omega * elapsed);
            float pop = t > 1f - PopShare ? Mathf.Lerp(1f, Mathf.Max(1f, assets.sporeBombPopScale), (t - (1f - PopShare)) / PopShare) : 1f;
            squash.localScale = new Vector3((1f + wobble) * pop, (1f - wobble) * pop, 1f);

            yield return null;

            if (_generation != sporeGeneration) break;
        }

        squash.localScale = Vector3.one;
        HideSporeBomb(projectile);
    }

    /// <summary>수류탄 그림 아랫단(땅 위치 + sporeBombShadowOffsetY)을 나무 · 캐릭터와 같은 바닥 정렬 규칙(-y x 100)으로 바꾼 순서.</summary>
    private int GroundOrder(Vector3 _ground) => Order(new Vector3(_ground.x, _ground.y + assets.sporeBombShadowOffsetY, _ground.z));

    private static void HideSporeBomb(SporeBombVisual _visual)
    {
        if (null != _visual.root) _visual.root.SetActive(false);
        if (null != _visual.shadow) _visual.shadow.gameObject.SetActive(false);
        if (null != _visual.aura) _visual.aura.gameObject.SetActive(false);
    }

    /// <summary>빛무리를 수류탄 중심에 둔다. 셰이더가 중심 칸을 월드 픽셀로 맞추므로 소수 위치 그대로 둔다.</summary>
    private static void PlaceSporeBombAura(SporeBombVisual _visual, Vector3 _center)
    {
        if (null != _visual.aura) _visual.aura.transform.position = _center;
    }

    /// <summary>
    /// _from에서 _to까지 지나간 길을 꼬리 심선 간격(픽셀)으로 끊어 알갱이를 남긴다. 남은 거리(_carry)는 다음 프레임으로 넘긴다.
    ///   심선: 밝은 알갱이가 그 자리에 머물며 짧게 옅어진다(이어진 빛줄기처럼 보인다).
    ///   흩날리는 포자: 심선 몇 개마다 하나, 1~2픽셀 초록 포자가 아무 방향으로 천천히 퍼지며 더 오래 남는다.
    /// </summary>
    private void EmitSporeBombTrail(SporeBombVisual _visual, Vector3 _from, Vector3 _to, ref float _carry, ref int _count)
    {
        ParticleSystem trail = _visual.trail;
        ParticleSystem trailCore = _visual.trailCore;
        if (null == trail || null == trailCore) return;

        float spacing = Mathf.Max(0.25f, assets.sporeBombTrailCoreSpacingPixels) / 32f;
        Vector3 delta = _to - _from;
        float length = delta.magnitude;
        if (length <= 0f) return;

        Vector3 direction = delta / length;
        float coreSize = Mathf.Max(1, assets.sporeBombTrailCoreSizePixels) / 32f;
        float coreLifetime = Mathf.Max(0.02f, assets.sporeBombTrailCoreLifetime);
        int sporeEvery = Mathf.Max(1, assets.sporeBombTrailSporeEvery);

        float distance = spacing - _carry;
        while (distance <= length)
        {
            Vector3 point = _from + direction * distance;

            // 하나 걸러 하나는 수명을 줄여, 꼬리 끝(오래된 쪽)이 한 칸씩 끊긴 점선으로 남는다.
            ParticleSystem.EmitParams core = new ParticleSystem.EmitParams
            {
                position = point,
                velocity = Vector3.zero,
                startSize = coreSize,
                startLifetime = 0 == (_count & 1) ? coreLifetime : coreLifetime * CoreShortLifetimeShare,
                startColor = assets.sporeBombTrailCoreColor,
                applyShapeToPosition = false,
            };
            trailCore.Emit(core, 1);

            _count++;
            if (0 == _count % sporeEvery)
            {
                float angle = (float)trailRandom.NextDouble() * Mathf.PI * 2f;
                float speed = Mathf.Lerp(assets.sporeBombTrailSporeSpeed.x, assets.sporeBombTrailSporeSpeed.y, (float)trailRandom.NextDouble());
                ParticleSystem.EmitParams spore = new ParticleSystem.EmitParams
                {
                    position = point,
                    velocity = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * speed,
                    startSize = (trailRandom.NextDouble() < 0.5 ? 1f : 2f) / 32f,
                    startLifetime = Mathf.Lerp(assets.sporeBombTrailSporeLifetime.x, assets.sporeBombTrailSporeLifetime.y, (float)trailRandom.NextDouble()),
                    startColor = Color.Lerp(assets.sporeBombTrailSporeColorA, assets.sporeBombTrailSporeColorB, (float)trailRandom.NextDouble()),
                    applyShapeToPosition = false,
                };
                trail.Emit(spore, 1);
            }

            distance += spacing;
        }
        _carry = length - (distance - spacing);
    }

    /// <summary>
    /// 그림자를 땅 위 _ground(비행 경로의 바닥 위치)에 둔다. 원목 그림자와 같은 규칙: 높이(유닛)만큼 작아지고(1 - 높이 x 0.25, 최소 0.3),
    /// 이번 비행 정점 대비 높이(0~1) x 3픽셀을 스프라이트 알파로 넘겨 그림자 셰이더가 더 작은 프레임을 고르게 한다(LogItem.SetShadowFlightHeight와 같은 식).
    /// </summary>
    private void PlaceSporeBombShadow(SporeBombVisual _visual, Vector3 _ground, float _height)
    {
        SpriteRenderer shadow = _visual.shadow;
        if (null == shadow) return;

        Transform t = shadow.transform;
        t.position = new Vector3(_ground.x, _ground.y + assets.sporeBombShadowOffsetY, _ground.z);

        float scale = Mathf.Max(ShadowMinScale, 1f - _height * ShadowShrinkPerUnit);
        t.localScale = new Vector3(scale, scale, 1f);

        float normalized = assets.sporeBombArcHeight > 0.0001f ? Mathf.Clamp01(_height / assets.sporeBombArcHeight) : 0f;
        float pixels = normalized * ShadowFlightPixelScale;
        float alpha = 1f - ShadowHeightAlphaSpan * (Mathf.Min(pixels, ShadowHeightMaxPixels) / ShadowHeightMaxPixels);
        shadow.color = new Color(1f, 1f, 1f, alpha);
    }

    /// <summary>본체 · 아웃라인 짝을 한 층에 둔다. 스텐실 작성기 → 본체 → 아웃라인 순으로 그린다(본편 전리품 기둥과 같은 순서).</summary>
    private static void SetSporeBombSorting(SporeBombVisual _visual, string _layer, int _order)
    {
        // 꼬리 → 빛무리 → 수류탄(작성기 · 본체 · 아웃라인) 순으로 겹친다. 꼬리는 바닥 정렬로 바뀔 때 함께 내려온다.
        if (null != _visual.trailRenderer)
        {
            _visual.trailRenderer.sortingLayerName = _layer;
            _visual.trailRenderer.sortingOrder = _order - 3;
        }
        if (null != _visual.trailCoreRenderer)
        {
            _visual.trailCoreRenderer.sortingLayerName = _layer;
            _visual.trailCoreRenderer.sortingOrder = _order - 2;
        }
        if (null != _visual.aura)
        {
            _visual.aura.sortingLayerName = _layer;
            _visual.aura.sortingOrder = _order - 1;
        }
        if (null != _visual.outlineWriter)
        {
            _visual.outlineWriter.sortingLayerName = _layer;
            _visual.outlineWriter.sortingOrder = _order;
        }
        _visual.body.sortingLayerName = _layer;
        _visual.body.sortingOrder = _order + 1;
        if (null != _visual.outline)
        {
            _visual.outline.sortingLayerName = _layer;
            _visual.outline.sortingOrder = _order + 2;
        }
    }

    private SporeBombVisual GetProjectile()
    {
        if (null == assets.sporeBombSprite || null == host) return null;

        for (int i = 0; i < projectilePool.Count; i++)
        {
            if (null != projectilePool[i].root && false == projectilePool[i].root.activeSelf) return projectilePool[i];
        }

        // 부모(RoguelikeSporeBomb)는 위치와 찌그러짐, 자식(Sprite)은 회전만 맡는다. 아웃라인 짝은 Sprite 아래에 붙여 같이 돈다.
        GameObject go = new GameObject("RoguelikeSporeBomb");
        go.transform.SetParent(host.transform, false);
        GameObject sprite = new GameObject("Sprite");
        sprite.transform.SetParent(go.transform, false);
        SpriteRenderer renderer = sprite.AddComponent<SpriteRenderer>();
        renderer.sprite = assets.sporeBombSprite;
        if (null != assets.sporeBombBodyMaterial) renderer.sharedMaterial = assets.sporeBombBodyMaterial;

        SporeBombVisual visual = new SporeBombVisual { root = go, spin = sprite.transform, body = renderer };

        if (null != assets.sporeBombOutlineWriterMaterial && null != assets.sporeBombOutlineMaterial)
        {
            visual.outlineWriter = CreateOutlinePart(sprite.transform, "OutlineStencilWriter", assets.sporeBombOutlineWriterMaterial);
            visual.outline = CreateOutlinePart(sprite.transform, "Outline", assets.sporeBombOutlineMaterial);
        }

        if (null != assets.sporeBombShadowSprite && null != assets.sporeBombShadowMaterial)
        {
            // 원목 그림자와 같이 ItemShadow 층(나무 · 캐릭터 아래)에 둔다. 찌그러짐 · 회전을 받지 않게 root와 따로 host 아래에 둔다.
            GameObject shadowGo = new GameObject("RoguelikeSporeBombShadow");
            shadowGo.transform.SetParent(host.transform, false);
            SpriteRenderer shadow = shadowGo.AddComponent<SpriteRenderer>();
            shadow.sprite = assets.sporeBombShadowSprite;
            shadow.sharedMaterial = assets.sporeBombShadowMaterial;
            shadow.sortingLayerName = SporeBombShadowLayer;
            shadow.sortingOrder = 0;

            // 원목 그림자와 같은 블록 내용(_ShadowHeightPixels = 0, 높이는 스프라이트 알파로 넘긴다).
            if (null == outlineBlock) outlineBlock = new MaterialPropertyBlock();
            shadow.GetPropertyBlock(outlineBlock);
            outlineBlock.SetFloat(ShadowHeightPixelsId, 0f);
            shadow.SetPropertyBlock(outlineBlock);

            shadowGo.SetActive(false);
            visual.shadow = shadow;
        }

        if (null != assets.sporeBombAuraMaterial)
        {
            // 빛무리도 그림자처럼 찌그러짐 · 회전을 받지 않게 host 아래에 따로 두고 수류탄 중심을 따라가게 한다.
            GameObject auraGo = new GameObject("RoguelikeSporeBombAura");
            auraGo.transform.SetParent(host.transform, false);
            float auraSize = Mathf.Max(0.1f, assets.sporeBombAuraSize);
            auraGo.transform.localScale = new Vector3(auraSize, auraSize, 1f);
            auraGo.AddComponent<MeshFilter>().sharedMesh = GetAuraQuad();
            MeshRenderer aura = auraGo.AddComponent<MeshRenderer>();
            aura.sharedMaterial = assets.sporeBombAuraMaterial;
            aura.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            aura.receiveShadows = false;
            auraGo.SetActive(false);
            visual.aura = aura;
        }

        if (null != assets.sporeBombTrailMaterial)
        {
            visual.trailCore = CreateTrailSystem("RoguelikeSporeBombTrailCore", true, out visual.trailCoreRenderer);
            visual.trail = CreateTrailSystem("RoguelikeSporeBombTrailSpores", false, out visual.trailRenderer);
        }

        SetSporeBombSorting(visual, SporeBombGroundLayer, 0);
        go.SetActive(false);
        projectilePool.Add(visual);
        return visual;
    }

    /// <summary>중심이 원점인 한 변 1짜리 쿼드(빛무리용, 모든 수류탄이 같이 쓴다).</summary>
    private static Mesh GetAuraQuad()
    {
        if (null != auraQuad) return auraQuad;

        auraQuad = new Mesh { name = "RoguelikeSporeBombAuraQuad" };
        auraQuad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
        auraQuad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        auraQuad.RecalculateBounds();
        return auraQuad;
    }

    /// <summary>
    /// 비행 꼬리 입자계(본편 StageMushroomSpores와 같은 구성: 월드 공간, 직접 Emit, MushroomSpore 셰이더 빌보드).
    /// 심선(_bCore): 나이에 따라 계단식으로 머리 2픽셀 밝은 연두 → 1픽셀 연두 → 1픽셀 초록, 알파도 단계로 내려간다.
    /// 흩날리는 포자: 퍼지다가 느려지고 끝에서 옅어진다.
    /// </summary>
    private ParticleSystem CreateTrailSystem(string _name, bool _bCore, out ParticleSystemRenderer _renderer)
    {
        GameObject go = new GameObject(_name);
        go.transform.SetParent(host.transform, false);
        ParticleSystem system = go.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = system.main;
        main.playOnAwake = false;
        main.loop = true;
        main.duration = 10f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.maxParticles = 512;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

        ParticleSystem.EmissionModule emission = system.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = system.shape;
        shape.enabled = false;

        ParticleSystem.LimitVelocityOverLifetimeModule limit = system.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.limit = 0f;
        limit.dampen = 0.06f;

        ParticleSystem.ColorOverLifetimeModule colorOverLifetime = system.colorOverLifetime;
        colorOverLifetime.enabled = true;
        Gradient fade = new Gradient();
        if (true == _bCore)
        {
            // 계단식(Fixed): 각 키 시간까지 그 값을 유지한다. 시작 색(밝은 연두)에 곱해진다.
            fade.mode = GradientMode.Fixed;
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, CoreHeadShare), new GradientColorKey(new Color(0.82f, 0.94f, 0.8f), 0.65f), new GradientColorKey(new Color(0.62f, 0.85f, 0.6f), 1f) },
                new[] { new GradientAlphaKey(1f, CoreHeadShare), new GradientAlphaKey(0.85f, 0.65f), new GradientAlphaKey(0.6f, 1f) });

            // 머리만 2픽셀, 그 뒤로는 1픽셀(크기 1배 → 0.5배 계단).
            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
            size.enabled = true;
            AnimationCurve step = new AnimationCurve(new Keyframe(0f, 1f, 0f, 0f), new Keyframe(CoreHeadShare, 1f, 0f, 0f), new Keyframe(CoreHeadShare + 0.001f, 0.5f, 0f, 0f), new Keyframe(1f, 0.5f, 0f, 0f));
            size.size = new ParticleSystem.MinMaxCurve(1f, step);
        }
        else
        {
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.45f), new GradientAlphaKey(0f, 1f) });
        }
        colorOverLifetime.color = new ParticleSystem.MinMaxGradient(fade);

        ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.alignment = ParticleSystemRenderSpace.View;
        renderer.sharedMaterial = assets.sporeBombTrailMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.minParticleSize = 0f;
        renderer.maxParticleSize = 1f;
        renderer.sortingLayerName = SporeBombFlightLayer;
        renderer.sortingOrder = SporeBombFlightOrder - 2;

        system.Play();
        _renderer = renderer;
        return system;
    }

    /// <summary>아웃라인 짝 한쪽. 굵기는 머티리얼 값(게임 1픽셀)을 그대로 써서 원목 · 나무 아웃라인과 같은 굵기로 둔다.</summary>
    private SpriteRenderer CreateOutlinePart(Transform _parent, string _name, Material _material)
    {
        GameObject go = new GameObject(_name);
        go.transform.SetParent(_parent, false);
        SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = assets.sporeBombSprite;
        renderer.sharedMaterial = _material;

        if (null == outlineBlock) outlineBlock = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(outlineBlock);
        outlineBlock.SetColor(OutlineColorId, assets.sporeBombOutlineColor);
        // 쿼드 넓히기는 끈다. 이 그림은 둘레에 빈 칸이 이미 있고, 넓힌 여백은 시트의 옆 칸(Booty Items_16x_2) 픽셀까지
        // 읽어 수류탄에서 떨어진 자리에 흰 점을 찍는다.
        outlineBlock.SetFloat(OutlineExpandId, 0f);
        renderer.SetPropertyBlock(outlineBlock);
        return renderer;
    }
}
