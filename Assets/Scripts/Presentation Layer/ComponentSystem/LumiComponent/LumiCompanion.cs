using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 루미(새 게임+ 특성 "루미", SkillCommandType.Lumi) - 원정에 함께 가는 작은 요정.
///
/// [동작]
/// 도끼 평타·회전베기(AttackComponent.ProcessAxeHit)나 충격파(ShockWave)가 나무에 피해를 주면 ReportHit으로 알려 온다.
/// 루미는 그 나무를 타겟으로 예약해 두었다가(최대 MaxReservations = 40개, 같은 나무 중복 가능, 꽉 차면 새 예약은 버린다)
/// 예약 순서대로 한 발씩 쏜다. 한 발마다 ShotCooldown(0.04초) 쿨타임이 있고, 화살은 strikeDelay 뒤 꽂히며
/// 그 피해의 statComponent.lumiDamageRatio(20 = 20%)만큼 때린다(비율은 예약할 때 정한다).
/// 부메랑+·벌목 로봇+가 부른 예약은 따로 줄을 선다: 도끼·충격파 예약을 모두 쏜 뒤에 쏘고, 두 줄을 합쳐 40개가 꽉 차면
/// 도끼·충격파 예약이 들어올 때마다 가장 늦게 들어온 무기 예약을 버려 자리를 낸다(무기 타격이 많아도 도끼 몫이 밀리지 않게).
/// 쏠 차례나 꽂힐 때 나무가 쓰러졌거나 풀로 돌아갔으면 그 발은 건너뛴다(쏠 차례에 건너뛰면 쿨타임도 쓰지 않는다).
/// 부메랑+·벌목 로봇+(관통·감전 파동)는 "루미 : 부메랑+"·"루미 : 벌목 로봇+" 특성이 있을 때만 발동한다(NGPlusLumiTrigger).
/// 다른 공격(화상·전리품 등)에는 발동하지 않는다.
/// 루미의 타격은 나무 타격음·진동 없이 피해만 주고(TreeObj.TakeLumiDamage), 소리는 루미 전용 발사음(Lumi_Shot, 피치 ±1반음 랜덤)과
/// 적중음(Lumi_Hit)만 낸다. 같은 프레임에 여러 발이 겹치면(낮은 프레임에서 밀린 발을 한꺼번에 처리할 때) 소리는 한 번만 낸다.
/// [성능] 예약은 고정 크기 고리 버퍼, 날아가는 화살은 미리 잡은 목록이라 매 프레임 할당이 없고, 한 프레임 처리량은 예약 수(40)로 묶인다.
///
/// [모습] 캐릭터 곁을 도는 작은 발광 구체. 픽셀 격자에서 가장자리 농도와 명암을 계산하고, 지나온 자리에는 빛 잔상이 짧게 남는다.
/// 전용 재질이 없으면 Dot 스프라이트를 HDR 색으로 띄운다.
/// 바로 아래 땅에는 작은 타원 그림자(NGPlusLumiShadow)가 지고, 위아래로 흔들려도 땅 위 자리를 지킨다. 캐릭터 그림자가 보일 때만 보인다.
/// 날아가는 화살 머리도 같은 재질로 땅에 작은 그림자를 드리운다(꼬리·가루는 빛이라 그림자 없음, 꽂히면 사라짐).
///
/// [타격 연출] 루미는 화살을 쏘며 캐릭터 후방으로 이동하고, 3초간 추가 공격이 없으면 다시 주변을 돈다.
/// 쏠 때 도트가 번쩍이며 살짝 반동하고, 금빛 꼬리 화살(NGPlusLumiTracer)이 뒤로 빠져 휘었다가 직선으로 가속한다.
/// 화살이 나무 줄기에 꽂히는 순간 피해가 들어가며 별빛 섬광(NGPlusLumiSpark)이 터진다.
/// 피해 규칙(지연·양·대상)은 연출과 무관하게 그대로다.
/// 연출 렌더러는 미리 만든 것을 돌려 쓰고(풀), 재질은 렌더러 색으로 진행 값을 받아 SRP Batcher 묶음을 깨지 않는다. 그림이 없으면(체험판) 연출만 빠진다.
///
/// 캐릭터(Character)가 던전이나 마을에 들어설 때(SetWhereIsCharacter) 루미 비율이 0보다 크면 켠다(마을에서도 곁을 맴돈다).
/// 마을에서 특성을 찍거나 되돌리면 그 자리에서 켜지고 꺼진다(StatComponent.LumiDamageRatioChangedEvent).
/// 캐릭터의 자식이라 차량 탑승으로 캐릭터가 꺼지면 함께 숨는다.
/// </summary>
public class LumiCompanion : MonoBehaviour
{
    // 쏘기를 기다리는 타겟.
    private struct Reservation
    {
        public TreeObj tree;
        // 예약할 때의 나무 재사용 횟수. 그 사이 나무가 쓰러져 풀로 돌아갔다가 다른 자리에 다시 나왔으면 값이 달라져 치지 않는다.
        public int reuseCount;
        public float damage;
    }

    // 예약 고리 버퍼(앞에서 꺼내고 뒤에 넣는다). 개수 한도는 두 줄을 합쳐 Enqueue가 지키므로 넘치지 않는다.
    private sealed class ReservationQueue
    {
        private readonly Reservation[] items = new Reservation[MaxReservations];
        private int head;
        public int Count { get; private set; }

        public void Push(in Reservation _r)
        {
            int tail = head + Count;
            if (tail >= MaxReservations) tail -= MaxReservations;
            items[tail] = _r;
            Count++;
        }

        public Reservation Pop()
        {
            Reservation r = items[head];
            items[head].tree = null;
            head++;
            if (head >= MaxReservations) head = 0;
            Count--;
            return r;
        }

        /// <summary>가장 늦게 들어온 예약을 버린다.</summary>
        public void DropLast()
        {
            Count--;
            int last = head + Count;
            if (last >= MaxReservations) last -= MaxReservations;
            items[last].tree = null;
        }

        // 나무 참조를 붙들고 있지 않게 비운다(크기 40이라 통째로 지워도 싸다).
        public void Clear()
        {
            System.Array.Clear(items, 0, MaxReservations);
            head = 0;
            Count = 0;
        }
    }

    // 쏘아서 날아가는 중인 화살. dueTime에 꽂힌다.
    private struct Flight
    {
        public TreeObj tree;
        public int reuseCount;
        public float damage;
        public float dueTime;
    }

    private struct TracerFx
    {
        public SpriteRenderer renderer;
        public float launchTime;
        public float seed;
        // 머리 그림자(그림자 재질이 없으면 null). 셰이더와 같은 곡선을 C#에서 다시 계산해 땅 위 자리를 구한다.
        public SpriteRenderer shadow;
        public Vector2 from;            // 출발점(월드)
        public Vector2 dir;             // 출발점 → 착탄점 방향
        public Vector2 nrm;
        public Vector2 turn;            // 곡선 조절점(픽셀, x = dir 쪽, y = nrm 쪽). 셰이더 frag와 같은 값
        public Vector2 pullback;
        public Vector2 approach;
        public float distancePx;
        public float launchAltitude;    // 쏠 때 루미의 땅 위 높이(월드). 착탄점 높이(strikeHeight)까지 비행 시간 비율로 내려온다.
    }

    private struct SparkFx
    {
        public SpriteRenderer renderer;
        public float startTime;
    }

    // ── 공격 규칙 고정 값(기획) ──
    private const float ShotCooldown = 0.04f;       // 한 발 쏠 때마다의 쿨타임(초)
    private const int MaxReservations = 40;         // 예약할 수 있는 타겟 수(같은 나무 중복 가능, 도끼·충격파와 무기 줄을 합친 수). 넘치면 더 예약하지 않는다.
    private const float ShotPitchSemitones = 1f;    // 발사음 피치를 ±1반음 안에서 살짝 흔든다

    // ── 타격 연출 고정 값 ──
    private const float TracerFadeTime = 0.24f;     // 꽂힌 뒤 꼬리가 빨려 들고 요정 가루가 떨어지며 사라지는 시간(셰이더 _FadeTime과 같게)
    // 셰이더가 쿼드에서 출발점과 착탄점을 복원할 때 같은 여백을 사용한다.
    private const float TracerBackPadding = 1.65f;
    private const float TracerFrontPadding = 0.3f;
    private const float TracerWidth = 2.1f;
    private const float TracerSideOffset = 0.37f;
    private const float TracerPullbackSideRatio = 0.65f * 0.56f / 1.62f; // 셰이더의 출발 접선과 같은 비율
    private const float SparkDuration = 0.3f;       // 별빛 섬광 8프레임(약 27fps)
    private const float SparkSize = 1.125f;         // 섬광 쿼드 한 변(36픽셀 - 가장 멀리 퍼진 금가루까지)
    private const int MaxActiveTracers = 48;        // 넘치면 연출만 건너뛴다(피해는 그대로)
    private const int MaxActiveSparks = 48;
    private const int TracerSortingOrder = 30000;   // FlyingItem 층 맨 위(나무 위로 날아간다)
    private const int SparkSortingOffset = 100;     // 맞은 나무보다 앞에(포자 폭발과 같은 값)
    private const float FlareDuration = 0.1f;       // 쏠 때 도트가 번쩍이는 시간
    private const float FlareBoost = 2.5f;          // 번쩍일 때 밝기 배율 추가분
    private const float RecoilDistance = 3f / PixelsPerUnit;
    private const float RecoilQuickReturnDuration = 0.042f;
    private const float RecoilHoldMinGap = 0.1f;   // 직전 발과 이보다 가까우면 연사로 보고 배회 위치를 붙잡지 않는다(ShotCooldown의 2배 이상)
    private const float RecoilReturnDuration = 0.18f;
    private const float RecoilSlowReturnShare = 0.2f;
    private const float AttackOrbitDuration = 3f;
    private const float AttackOrbitDistance = 0.63f;
    private const float AttackOrbitArc = 0.5f;
    private const float AttackOrbitVerticalScale = 0.48f; // 아이소메트릭 지면의 세로 방향을 압축한다.

    // ── 반딧불이 본체 고정 값 ──
    private const float PixelsPerUnit = 32f;
    private const int TrailCapacity = 16;           // 셰이더 MAX_CELLS와 같게
    private const float TrailLife = 0.15f;
    private const float TrailSpacing = 1.1f;       // 잔상 표본 사이의 픽셀 거리
    private const float TrailMaxDistance = 10f;      // 빠르게 이동해도 빛 잔상이 긴 선으로 이어지지 않게 한다.
    private const float FireflySize = 1.2f;          // 지름 2픽셀을 기준으로 20% 확대
    private const float FireflyQuadPadding = 3f;    // 본체와 잔상의 반투명 가장자리까지 덮는 픽셀 여백
    private const float FireflyFlareBoost = 1.2f;   // 쏠 때 본체 밝기 배율 추가분(블룸이 너무 번지지 않게 Dot보다 작게)

    // ── 그림자 고정 값 ──
    // 루미 그림자 타원 반지름(픽셀). 중심을 픽셀 중심에 고정해 늘 7 x 3(.XXXXX. / XXXXXXX / .XXXXX.) 납작한 타원이 된다.
    // 높이에 따라 키우고 줄이면 이 크기에서는 모양이 한 칸씩 튀어 깜박여 보여서 크기는 고정한다.
    private const float ShadowRadiusX = 3.3f;
    private const float ShadowRadiusY = 1.35f;
    // 화살 머리 그림자는 한 단계 작은 5 x 3(.XXX. / XXXXX / .XXX.) 타원 - 루미 그림자와 크기로 구별된다.
    // 빛줄기인 꼬리와 요정 가루에는 그림자를 두지 않는다.
    private const float TracerShadowRadiusX = 2.3f;
    private const float TracerShadowRadiusY = 1.25f;
    // NGPlusLumiTracer.shader의 FlightPoint·frag와 같은 곡선 값
    private const float TracerCurveEnd = 0.64f;
    private const float TracerArcWidthScale = 0.56f;

    // 지금 원정에서 활동 중인 루미. 평타·회전베기·충격파 쪽이 ReportHit으로 부른다(없으면 아무 일도 없다).
    private static LumiCompanion active;

    [Header("Strike")]
    [SerializeField, Tooltip("루미가 쏜 화살이 나무에 꽂히기까지의 시간(초)")]
    private float strikeDelay = 0.15f;

    [Header("Visual")]
    [SerializeField, ColorUsage(true, true)]
    private Color dotColor = new Color(1.6f, 1.5f, 1.05f, 1f);
    [SerializeField] private float orbitRadiusX = 0.42f;
    [SerializeField] private float orbitRadiusY = 0.2f;
    [SerializeField] private float orbitHeight = 0.55f;
    [SerializeField] private float orbitSpeed = 2.4f; // rad/s
    [SerializeField] private float wobbleAmount = 0.1f;
    [SerializeField] private float followSmoothTime = 0.12f;
    [SerializeField] private float strikeHeight = 0.35f; // 화살이 꽂히는 줄기 높이(나무 밑동 기준)

    private Transform followTarget;
    // 정렬 기준이 되는 캐릭터 발밑(캐릭터 루트). followTarget(몸 중심)은 발보다 위라 그걸로 정렬하면 늘 캐릭터 뒤로 간다.
    private Transform groundTarget;
    private Transform cachedTransform;
    private SpriteRenderer dotRenderer;
    private StatComponent stat;
    private CharacterVisualComponent characterVisual;
    // 예약 줄 둘. 도끼·충격파 줄을 늘 먼저 쏜다. 날아가는 화살은 쏜 순서 = 꽂히는 순서라 앞에서부터 꺼낸다.
    private readonly ReservationQueue axeReservations = new ReservationQueue();
    private readonly ReservationQueue weaponReservations = new ReservationQueue();
    private int ReserveCount => axeReservations.Count + weaponReservations.Count;
    private readonly List<Flight> flights = new List<Flight>(16);
    private float nextShotTime;
    private int lastShotSoundFrame = -1;
    private int lastHitSoundFrame = -1;
    private Vector3 velocity;
    private float orbitAngle;
    private float time;
    private float attackOrbitUntil;
    private bool bRunning;

    // 타격 연출(NG+ 연출 묶음이 있을 때만)
    private Material tracerMaterial;
    private Material sparkMaterial;
    private Sprite quadSprite;
    private Transform fxRoot;
    private int tracerSortingLayerID;
    private int sparkSortingLayerID;
    private readonly List<TracerFx> tracers = new List<TracerFx>(16);
    private readonly List<SparkFx> sparks = new List<SparkFx>(16);
    private readonly Stack<SpriteRenderer> freeTracers = new Stack<SpriteRenderer>(16);
    private readonly Stack<SpriteRenderer> freeSparks = new Stack<SpriteRenderer>(16);
    private float flareTimer;
    private Vector3 recoilOffset;
    private float recoilStartTime;
    private int recoilFrame = -1;
    private int lastShotFrame = -10;
    private uint rng = 0x6C8E9CF5u;

    // 반딧불이 본체(재질이 있을 때만). 이동 경로를 일정한 간격으로 샘플링해 고리 버퍼에 쌓는다.
    private bool bFirefly;
    private MaterialPropertyBlock fireflyBlock;
    private readonly Vector2[] trailPositions = new Vector2[TrailCapacity];
    private readonly float[] trailTimes = new float[TrailCapacity];
    private readonly Vector4[] cellData = new Vector4[TrailCapacity];
    private int trailHead = -1;
    private int trailCount;
    private Vector2 previousFireflyPosition;
    private float trailDistanceRemainder;
    private static readonly int BodyID = Shader.PropertyToID("_Body");
    private static readonly int BodyShapeID = Shader.PropertyToID("_BodyShape");
    private static readonly int CellsID = Shader.PropertyToID("_Cells");
    private static readonly int CellCountID = Shader.PropertyToID("_CellCount");

    // 그림자(재질이 있을 때만). 루미 바로 아래 땅에 진다. 위아래 흔들림(wobbleY)은 땅 위 자리가 아니라 높이로 보고,
    // 본체와 같은 SmoothDamp로 따라가 본체가 오르내릴 때 그림자는 땅에서 제자리를 지킨다.
    private SpriteRenderer shadowRenderer;
    private float shadowLift;
    private float shadowLiftVelocity;
    // 화살 머리 그림자(같은 재질, 풀로 돌려 쓴다)
    private Material shadowMaterial;
    private readonly Stack<SpriteRenderer> freeTracerShadows = new Stack<SpriteRenderer>(16);

    /// <summary>지금 활동 중인 루미의 스탯. 루미가 없으면 null(NGPlusLumiTrigger가 특성을 읽는다).</summary>
    public static StatComponent ActiveStat => null != active ? active.stat : null;

    /// <summary>평타·회전베기·충격파가 나무에 피해를 준 직후 부른다. 루미가 없거나 비율이 0이면 아무 일도 없다.</summary>
    public static void ReportHit(TreeObj _tree, float _damage)
    {
        if (null == active || null == _tree || _damage <= 0f) return;
        active.Enqueue(_tree, _damage, false);
    }

    /// <summary>부메랑+·벌목 로봇+가 나무에 피해를 준 직후 부른다(특성 확인은 NGPlusLumiTrigger). 도끼·충격파 예약보다 뒤에 쏘고, 꽉 차면 먼저 버린다.</summary>
    public static void ReportWeaponHit(TreeObj _tree, float _damage)
    {
        if (null == active || null == _tree || _damage <= 0f) return;
        active.Enqueue(_tree, _damage, true);
    }

    /// <summary>Character가 처음 한 번 만든다. _dotSprite는 본편 VFX의 Dot 스프라이트. _vfx가 없으면(체험판) 타격 연출만 빠진다.</summary>
    public static LumiCompanion Create(Transform _owner, Transform _followTarget, StatComponent _stat, CharacterVisualComponent _characterVisual, Sprite _dotSprite, int _sortingLayerID, NGPlusVfxSet _vfx)
    {
        GameObject go = new GameObject("Lumi");
        go.transform.SetParent(_owner, false);
        LumiCompanion lumi = go.AddComponent<LumiCompanion>();
        lumi.cachedTransform = go.transform;
        lumi.followTarget = _followTarget;
        lumi.groundTarget = _owner;
        lumi.stat = _stat;
        lumi.characterVisual = _characterVisual;

        GameObject dot = new GameObject("LumiDot");
        dot.transform.SetParent(go.transform, false);
        lumi.dotRenderer = dot.AddComponent<SpriteRenderer>();
        lumi.dotRenderer.sprite = _dotSprite;
        lumi.dotRenderer.color = lumi.dotColor;
        lumi.dotRenderer.sortingLayerID = _sortingLayerID;
        // 대체 Dot 스프라이트도 흰 2x2 픽셀을 기준으로 같은 비율만큼 키운다.
        dot.transform.localScale = Vector3.one * FireflySize;

        if (null != _vfx && null != _vfx.quadSprite && null != _vfx.lumiFireflyMaterial)
        {
            // 반딧불이 본체: 같은 렌더러를 절차적 쿼드로 바꿔 쓴다(위치·크기는 LateUpdate가 매 프레임 본체·꼬리를 덮게 맞춘다).
            lumi.bFirefly = true;
            lumi.dotRenderer.sprite = _vfx.quadSprite;
            lumi.dotRenderer.sharedMaterial = _vfx.lumiFireflyMaterial;
            lumi.dotRenderer.color = Color.white;
            lumi.fireflyBlock = new MaterialPropertyBlock();
        }

        if (null != _vfx && null != _vfx.quadSprite && null != _vfx.lumiShadowMaterial)
        {
            // 루미의 자식이라 루미가 꺼지면(특성 해제·차량 탑승) 함께 숨는다. 정렬 층·순서는 LateUpdate가 캐릭터 그림자를 따라 맞춘다.
            GameObject shadow = new GameObject("LumiShadow");
            shadow.transform.SetParent(go.transform, false);
            lumi.shadowRenderer = shadow.AddComponent<SpriteRenderer>();
            lumi.shadowRenderer.sprite = _vfx.quadSprite;
            lumi.shadowRenderer.sharedMaterial = _vfx.lumiShadowMaterial;
            lumi.shadowRenderer.color = ShadowRadiusColor(ShadowRadiusX, ShadowRadiusY);
            lumi.shadowRenderer.enabled = false;
            lumi.shadowMaterial = _vfx.lumiShadowMaterial;
        }

        if (null != _vfx && null != _vfx.quadSprite && null != _vfx.lumiTracerMaterial && null != _vfx.lumiSparkMaterial)
        {
            lumi.quadSprite = _vfx.quadSprite;
            lumi.tracerMaterial = _vfx.lumiTracerMaterial;
            lumi.sparkMaterial = _vfx.lumiSparkMaterial;
            lumi.tracerSortingLayerID = SortingLayer.NameToID("FlyingItem");
            lumi.sparkSortingLayerID = SortingLayer.NameToID("Objects");
            // 연출은 월드에 남아야 하므로(캐릭터를 따라가면 안 됨) 캐릭터 밖 같은 씬에 둔다. 루미가 파괴될 때 함께 지운다.
            lumi.fxRoot = new GameObject("LumiFx").transform;
            // 캐릭터와 같은 씬에 둬서 수명을 맞춘다(활성 씬이 달라도 루미보다 먼저 사라지지 않게).
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lumi.fxRoot.gameObject, _owner.gameObject.scene);
        }

        lumi.bRunning = false;
        go.SetActive(false);
        return lumi;
    }

    public bool IsRunning => bRunning;

    /// <summary>켜기(true) / 끄기(false). 켤 때는 캐릭터 곁에서 바로 시작한다.</summary>
    public void SetRunning(bool _bRunning)
    {
        ClearStrikes();
        // 켜진 채로 다시 켤 때(마을 <-> 던전, 재도전)도 앞 씬에서 날아가던 화살·섬광을 거둔다.
        ReleaseAllFx();
        flareTimer = 0f;
        recoilOffset = Vector3.zero;
        recoilFrame = -1;
        attackOrbitUntil = 0f;
        bRunning = _bRunning;
        gameObject.SetActive(_bRunning);

        if (true == _bRunning)
        {
            velocity = Vector3.zero;
            orbitAngle = NextRandom01() * (Mathf.PI * 2f); // 전역 Random을 건드리지 않게 자체 난수(마을 진입·특성 구매 때도 불린다)
            cachedTransform.position = GetOrbitPosition();
            shadowLift = GetWobbleY();
            shadowLiftVelocity = 0f;
            ResetTrail();
        }
    }

    private void OnEnable()
    {
        if (true == bRunning) active = this;
    }

    private void OnDisable()
    {
        if (active == this) active = null;
        // 캐릭터가 꺼지는 동안(차량 탑승·씬 전환)에는 예약된 타격과 날아가던 화살을 버린다. 연출도 함께 거둔다.
        ClearStrikes();
        attackOrbitUntil = 0f;
        ReleaseAllFx();
        if (null != dotRenderer && false == bFirefly) dotRenderer.color = dotColor;
        flareTimer = 0f;
        recoilOffset = Vector3.zero;
        recoilFrame = -1;
        ResetTrail();
    }

    private void OnDestroy()
    {
        if (null != fxRoot) Destroy(fxRoot.gameObject);
    }

    private void ClearStrikes()
    {
        axeReservations.Clear();
        weaponReservations.Clear();
        flights.Clear();
        nextShotTime = 0f;
    }

    private void Enqueue(TreeObj _tree, float _damage, bool _bWeapon)
    {
        float ratio = null != stat ? stat.lumiDamageRatio : 0f;
        if (ratio <= 0f) return;

        // 이 타격으로 이미 쓰러진 나무(막타는 TakeDamage가 bDead를 먼저 세운 뒤 알려 온다)는 예약 자리를 차지하지 않게 받지 않는다.
        if (false == CanStrike(_tree, _tree.ReuseCount)) return;

        // 예약은 두 줄을 합쳐 최대 40그루까지. 넘치면 이 타격은 루미 타겟으로 예약하지 않는다.
        // 단 도끼·충격파 타격이면 가장 늦게 들어온 무기 예약을 버리고 그 자리에 넣는다.
        if (ReserveCount >= MaxReservations)
        {
            if (_bWeapon || 0 == weaponReservations.Count) return;
            weaponReservations.DropLast();
        }

        float now = Time.time;
        // 쉬다가 새로 예약이 들어오면 지금부터 쏜다(쉬는 동안 지난 쿨타임을 몰아 쏘지 않게).
        // 쏘는 중(예약이 남아 있음)이면 앞 발의 쿨타임 순서를 그대로 잇는다.
        if (0 == ReserveCount && nextShotTime < now) nextShotTime = now;

        Reservation reservation = new Reservation { tree = _tree, reuseCount = _tree.ReuseCount, damage = _damage * ratio };
        if (_bWeapon) weaponReservations.Push(reservation);
        else axeReservations.Push(reservation);

        // 쿨타임이 끝나 있으면 이 프레임에 바로 쏜다(루미 Update보다 늦게 들어온 타격도 한 프레임 밀리지 않게).
        FireReady(now);
    }

    // 쿨타임이 찬 만큼 예약을 앞에서부터 쏜다. 도끼·충격파 줄이 빌 때만 무기 줄을 쏜다. 반복은 남은 예약 수(최대 40)로 끝난다.
    private void FireReady(float _now)
    {
        while (ReserveCount > 0 && nextShotTime <= _now)
        {
            Reservation r = axeReservations.Count > 0 ? axeReservations.Pop() : weaponReservations.Pop();

            // 그 사이 쓰러진 나무는 쏘지 않고 다음 예약으로 넘어간다(쿨타임도 쓰지 않는다).
            if (false == CanStrike(r.tree, r.reuseCount)) continue;

            // 밀린 발은 쿨타임 순서대로 원래 쐈어야 할 시각(shotTime)을 기준으로 날아가게 한다 - 프레임 간격과 무관하게 초당 25발.
            float shotTime = nextShotTime;
            nextShotTime += ShotCooldown;
            Fire(r, shotTime);
        }
    }

    private void Fire(Reservation _r, float _shotTime)
    {
        flights.Add(new Flight { tree = _r.tree, reuseCount = _r.reuseCount, damage = _r.damage, dueTime = _shotTime + strikeDelay });
        attackOrbitUntil = _shotTime + AttackOrbitDuration;
        if (null != fxRoot) LaunchTracer(_r.tree, _shotTime);

        int frame = Time.frameCount;
        if (lastShotSoundFrame != frame)
        {
            lastShotSoundFrame = frame;
            // ±1반음 안에서 살짝 흔든다(전역 Random을 건드리지 않게 자체 난수).
            float pitch = Mathf.Pow(2f, (NextRandom01() * 2f - 1f) * ShotPitchSemitones / 12f);
            Sound.Play(SoundID.LumiShot, cachedTransform.position, 1f, true, pitch);
        }
    }

    private void Update()
    {
        float now = Time.time;

        // 꽂힐 시각이 된 화살을 쏜 순서대로 처리한다.
        int done = 0;
        while (done < flights.Count && flights[done].dueTime <= now)
        {
            ApplyStrike(flights[done]);
            done++;
        }
        // 피해 처리 도중 루미가 꺼져(OnDisable) 목록이 비었을 수도 있어 남은 개수 안에서만 지운다.
        if (done > 0) flights.RemoveRange(0, Mathf.Min(done, flights.Count));

        FireReady(now);
        UpdateFx(now);
    }

    private void ApplyStrike(Flight _flight)
    {
        TreeObj tree = _flight.tree;
        if (false == CanStrike(tree, _flight.reuseCount)) return;

        // 루미 타격으로 쓰러지는 나무도 플레이어 공격으로 벌목된 것이다(PlayerAttackDamageScope 참고).
        using (PlayerAttackDamageScope.Enter())
        {
            tree.TakeLumiDamage(_flight.damage);
        }

        SpawnSpark(tree);

        int frame = Time.frameCount;
        if (lastHitSoundFrame != frame)
        {
            lastHitSoundFrame = frame;
            Sound.Play(SoundID.LumiHit, GetStrikePoint(tree));
        }
    }

    private Vector3 GetStrikePoint(TreeObj _tree)
    {
        return (Vector3)(_tree.Position + _tree.Offset) + new Vector3(0f, strikeHeight, 0f);
    }

    private float NextRandom01()
    {
        rng ^= rng << 13;
        rng ^= rng >> 17;
        rng ^= rng << 5;
        return (rng & 0xFFFFFF) / 16777216f;
    }

    // ── 타격 연출 ──

    private void LaunchTracer(TreeObj _tree, float _now)
    {
        Vector3 from = cachedTransform.position + GetRecoilOffset();
        Vector3 to = GetStrikePoint(_tree);
        Vector2 delta = to - from;
        float length = delta.magnitude;
        if (length < 0.05f) return;
        Vector2 dir = delta / length;

        // 스프라이트 색의 8비트 양자화 후에도 셰이더가 같은 쪽을 선택하게 한다.
        float seed = Mathf.Round(NextRandom01() * 255f) / 255f;
        float sideSign = seed < 0.5f ? -1f : 1f;
        Vector2 normal = new Vector2(-dir.y, dir.x);
        Vector2 launchDirection = -dir + normal * (sideSign * TracerPullbackSideRatio);
        // 발사할 때 3픽셀로 즉시 튕긴다. 연사 중에도 이전 변위를 덮어써 상한을 지킨다.
        recoilOffset = (Vector3)(-launchDirection.normalized * RecoilDistance);
        // 배회 위치를 한 프레임 붙잡는 건 연사의 첫 발에만 한다. 연사 중(직전 발과 간격이 짧음)에도 매번 붙잡으면
        // 쏘는 프레임마다 배회 이동을 건너뛰어, 프레임이 낮으면 연사 내내 궤도 이동이 멈추고 높아도 뚝뚝 끊긴다.
        // 프레임이 아주 낮으면(10fps 이하) 한 프레임 간격이 RecoilHoldMinGap을 넘으므로, 바로 앞 프레임에도 쐈으면 연사로 본다.
        int frame = Time.frameCount;
        bool bBurst = Time.time - recoilStartTime < RecoilHoldMinGap || lastShotFrame >= frame - 1;
        if (false == bBurst) recoilFrame = frame;
        lastShotFrame = frame;
        recoilStartTime = Time.time;
        flareTimer = FlareDuration;

        if (tracers.Count >= MaxActiveTracers) return;
        SpriteRenderer sr = PopFree(freeTracers) ?? CreateFxRenderer("LumiTracer", tracerMaterial, tracerSortingLayerID);
        sr.sortingOrder = TracerSortingOrder;
        Transform tr = sr.transform;
        // 곡선이 펼쳐지는 쪽으로만 쿼드를 옮겨 뒤쪽의 빈 영역을 줄인다.
        Vector2 center = (Vector2)from + dir * ((length + TracerFrontPadding - TracerBackPadding) * 0.5f);
        center += normal * (sideSign * TracerSideOffset);
        tr.position = new Vector3(center.x, center.y, 0f);
        tr.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
        tr.localScale = new Vector3(length + TracerBackPadding + TracerFrontPadding, TracerWidth, 1f);
        sr.color = new Color(0f, 0f, seed, strikeDelay);
        sr.enabled = true;

        TracerFx fx = new TracerFx { renderer = sr, launchTime = _now, seed = seed };
        if (null != shadowMaterial)
        {
            fx.shadow = PopFree(freeTracerShadows) ?? CreateTracerShadow();
            fx.from = from;
            fx.dir = dir;
            fx.nrm = normal;
            // NGPlusLumiTracer.shader frag와 같은 순서로 곡선 조절점을 만든다(픽셀 단위, 화살 좌표계).
            float distancePx = Mathf.Max(length * PixelsPerUnit, 1f);
            float seed2 = seed * 2f;
            float arcSize = Mathf.Clamp(distancePx * 0.57f, 22f, 50f) * Mathf.Lerp(0.82f, 1f, seed2 - Mathf.Floor(seed2));
            float arc = arcSize * sideSign;
            Vector2 target = new Vector2(distancePx, 0f);
            Vector2 turn = new Vector2(Mathf.Min(distancePx * 0.28f, 26f), arc);
            Vector2 pullback = new Vector2(-arcSize * 1.62f, arc * 0.65f);
            Vector2 approach = turn - (target - turn).normalized * (arcSize * 1.22f);
            turn.y *= TracerArcWidthScale;
            pullback.y *= TracerArcWidthScale;
            approach.y *= TracerArcWidthScale;
            fx.turn = turn;
            fx.pullback = pullback;
            fx.approach = approach;
            fx.distancePx = distancePx;
            fx.launchAltitude = GetCenterLift() + orbitHeight + shadowLift;
            UpdateTracerShadow(ref fx, 0f, GetVisibleCharacterShadow());
        }
        tracers.Add(fx);
    }

    private SpriteRenderer CreateTracerShadow()
    {
        SpriteRenderer sr = CreateFxRenderer("LumiTracerShadow", shadowMaterial, 0);
        sr.color = ShadowRadiusColor(TracerShadowRadiusX, TracerShadowRadiusY);
        float w = (Mathf.Ceil(TracerShadowRadiusX) + 1f) * 2f / PixelsPerUnit;
        float h = (Mathf.Ceil(TracerShadowRadiusY) + 1f) * 2f / PixelsPerUnit;
        sr.transform.localScale = new Vector3(w, h, 1f);
        return sr;
    }

    // 화살 머리가 지금 있는 곳 바로 아래 땅(높이는 쏠 때 루미 높이 → 착탄점 높이로 비행 시간 비율만큼 내려온다)에 그림자를 둔다.
    // 날아가는 동안만 보이고, 꽂히면(_head 1 이후 사라짐 단계) 숨긴다. 캐릭터 그림자가 안 보이면 함께 숨는다.
    private void UpdateTracerShadow(ref TracerFx _fx, float _head, SpriteRenderer _characterShadow)
    {
        SpriteRenderer sr = _fx.shadow;
        bool bShow = null != _characterShadow && _head < 1f;
        if (sr.enabled != bShow) sr.enabled = bShow;
        if (false == bShow) return;

        if (sr.sortingLayerID != _characterShadow.sortingLayerID) sr.sortingLayerID = _characterShadow.sortingLayerID;
        if (sr.sortingOrder != _characterShadow.sortingOrder) sr.sortingOrder = _characterShadow.sortingOrder;

        Vector2 p = TracerFlightPoint(_head, new Vector2(_fx.distancePx, 0f), _fx.turn, _fx.pullback, _fx.approach);
        Vector2 world = _fx.from + (_fx.dir * p.x + _fx.nrm * p.y) / PixelsPerUnit;
        world.y -= Mathf.Lerp(_fx.launchAltitude, strikeHeight, _head);
        // 모양이 깜박이지 않게 루미 그림자처럼 중심을 픽셀 중심에 고정한다(홀수 폭·홀수 높이).
        float x = (Mathf.Floor(world.x * PixelsPerUnit) + 0.5f) / PixelsPerUnit;
        float y = (Mathf.Floor(world.y * PixelsPerUnit) + 0.5f) / PixelsPerUnit;
        sr.transform.position = new Vector3(x, y, 0f);
    }

    // NGPlusLumiTracer.shader의 FlightPoint와 같은 식(루미 쪽에서 뒤로 빠져 한쪽으로 돈 뒤 나무로 가속한다).
    private static Vector2 TracerFlightPoint(float _time, Vector2 _target, Vector2 _turn, Vector2 _pullback, Vector2 _approach)
    {
        if (_time >= TracerCurveEnd)
        {
            float u = (_time - TracerCurveEnd) / (1f - TracerCurveEnd);
            return Vector2.LerpUnclamped(_turn, _target, u * (0.35f + 0.65f * u));
        }

        float t = _time / TracerCurveEnd;
        float s = 1f - t;
        return 3f * s * s * t * _pullback + 3f * s * t * t * _approach + t * t * t * _turn;
    }

    // 그림자 셰이더(NGPlusLumiShadow)는 렌더러 색 r·g로 타원 반지름(픽셀 / 4)을 받는다.
    private static Color ShadowRadiusColor(float _radiusX, float _radiusY)
    {
        return new Color(_radiusX / 4f, _radiusY / 4f, 0f, 1f);
    }

    // 캐릭터 그림자가 지금 보이면 그 렌더러, 아니면 null(해 그림자 꺼짐·사망·DisableShadow).
    private SpriteRenderer GetVisibleCharacterShadow()
    {
        SpriteRenderer source = null != characterVisual ? characterVisual.ShadowRenderer : null;
        return null != source && source.enabled && source.gameObject.activeInHierarchy ? source : null;
    }

    // 궤도 중심(몸 중심)이 발밑보다 위에 있는 높이.
    private float GetCenterLift()
    {
        return null != followTarget && null != groundTarget ? followTarget.position.y - groundTarget.position.y : 0f;
    }

    private Vector3 GetRecoilOffset()
    {
        float elapsed = Time.time - recoilStartTime;
        float quick = Mathf.Clamp01(1f - elapsed / RecoilQuickReturnDuration);
        float slow = Mathf.Clamp01(1f - elapsed / RecoilReturnDuration);
        // 다음 발 전에 대부분 복귀시키고, 끝의 작은 움직임만 천천히 되돌린다.
        return recoilOffset * Mathf.Lerp(quick * quick, slow * slow, RecoilSlowReturnShare);
    }

    private void SpawnSpark(TreeObj _tree)
    {
        if (null == fxRoot || sparks.Count >= MaxActiveSparks) return;
        SpriteRenderer sr = PopFree(freeSparks) ?? CreateFxRenderer("LumiSpark", sparkMaterial, sparkSortingLayerID);
        Vector3 p = GetStrikePoint(_tree);
        Transform tr = sr.transform;
        // 셰이더가 월드 픽셀 격자에 찍도록 중심을 1/32 격자에 맞춘다.
        tr.position = new Vector3(Mathf.Round(p.x * 32f) / 32f, Mathf.Round(p.y * 32f) / 32f, 0f);
        tr.localScale = new Vector3(SparkSize, SparkSize, 1f);
        // 맞은 나무(밑동 기준)보다 앞에 그린다.
        float baseY = _tree.Position.y + _tree.Offset.y;
        sr.sortingOrder = -Mathf.RoundToInt(baseY * 100f) + SparkSortingOffset;
        sr.color = new Color(0f, NextRandom01(), 0f, 1f);
        sr.enabled = true;
        sparks.Add(new SparkFx { renderer = sr, startTime = Time.time });
    }

    // 풀에서 하나 꺼낸다. 이미 지워진 렌더러(씬 정리 등)는 버린다. 없으면 null.
    private static SpriteRenderer PopFree(Stack<SpriteRenderer> _free)
    {
        while (_free.Count > 0)
        {
            SpriteRenderer sr = _free.Pop();
            if (null != sr) return sr;
        }
        return null;
    }

    private SpriteRenderer CreateFxRenderer(string _name, Material _material, int _sortingLayerID)
    {
        GameObject go = new GameObject(_name);
        go.transform.SetParent(fxRoot, false);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = quadSprite;
        sr.sharedMaterial = _material;
        sr.sortingLayerID = _sortingLayerID;
        sr.enabled = false;
        return sr;
    }

    private void UpdateFx(float _now)
    {
        SpriteRenderer characterShadow = tracers.Count > 0 ? GetVisibleCharacterShadow() : null;
        for (int i = tracers.Count - 1; i >= 0; i--)
        {
            TracerFx fx = tracers[i];
            float t = _now - fx.launchTime;
            if (t >= strikeDelay + TracerFadeTime || null == fx.renderer)
            {
                ReleaseTracerAt(i);
                continue;
            }
            float head = Mathf.Clamp01(t / Mathf.Max(strikeDelay, 0.001f));
            float fade = Mathf.Clamp01((t - strikeDelay) / TracerFadeTime);
            fx.renderer.color = new Color(head, fade, fx.seed, strikeDelay);
            if (null != fx.shadow) UpdateTracerShadow(ref fx, head, characterShadow);
        }

        for (int i = sparks.Count - 1; i >= 0; i--)
        {
            SparkFx fx = sparks[i];
            float t = _now - fx.startTime;
            if (t >= SparkDuration || null == fx.renderer)
            {
                ReleaseAt(sparks, freeSparks, i, fx.renderer);
                continue;
            }
            Color c = fx.renderer.color;
            c.r = t / SparkDuration;
            fx.renderer.color = c;
        }
    }

    private static void ReleaseAt<T>(List<T> _list, Stack<SpriteRenderer> _free, int _index, SpriteRenderer _renderer)
    {
        int last = _list.Count - 1;
        _list[_index] = _list[last];
        _list.RemoveAt(last);
        if (null == _renderer) return;
        _renderer.enabled = false;
        _free.Push(_renderer);
    }

    // 화살과 머리 그림자를 함께 풀로 돌려보낸다.
    private void ReleaseTracerAt(int _index)
    {
        SpriteRenderer shadow = tracers[_index].shadow;
        if (null != shadow)
        {
            shadow.enabled = false;
            freeTracerShadows.Push(shadow);
        }
        ReleaseAt(tracers, freeTracers, _index, tracers[_index].renderer);
    }

    private void ReleaseAllFx()
    {
        for (int i = tracers.Count - 1; i >= 0; i--) ReleaseTracerAt(i);
        for (int i = sparks.Count - 1; i >= 0; i--) ReleaseAt(sparks, freeSparks, i, sparks[i].renderer);
    }

    // 예약 때의 그 나무가 아직 그 자리에 살아 있는지(풀로 돌아갔거나, 돌아갔다가 다른 나무로 다시 나오지 않았는지).
    private static bool CanStrike(TreeObj tree, int _reuseCount)
    {
        return null != tree && false == tree.IsPooled && tree.ReuseCount == _reuseCount
            && tree.gameObject.activeInHierarchy && false == tree.bDead && tree.bCanApplyDamage;
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        time += dt;
        // 반딧불이처럼 빠르기가 들쭉날쭉하게(연출 전용 - 피해와 무관).
        orbitAngle += orbitSpeed * (1f + 0.35f * Mathf.Sin(time * 1.3f)) * dt;

        // 쏘는 프레임엔 반동이 배회 이동과 상쇄되지 않게 배회 위치를 한 프레임 유지한다.
        Vector3 pos = cachedTransform.position;
        if (recoilFrame != Time.frameCount)
        {
            Vector3 desired = GetOrbitPosition();
            desired.z = pos.z;
            pos = Vector3.SmoothDamp(pos, desired, ref velocity, followSmoothTime);
            // 본체 위치에 섞인 위아래 흔들림을 같은 방식으로 따라가 그림자 높이 계산에 쓴다.
            shadowLift = Mathf.SmoothDamp(shadowLift, GetWobbleY(), ref shadowLiftVelocity, followSmoothTime);
        }
        // 궤도 중심(몸 중심)은 발밑보다 위에 있다. 그만큼과 궤도 높이를 빼야 발밑 기준 앞뒤가 맞는다.
        float centerLift = null != followTarget && null != groundTarget ? followTarget.position.y - groundTarget.position.y : 0f;
        float heightAboveGround = centerLift + orbitHeight;

        cachedTransform.position = pos;
        Vector3 renderedPosition = pos + GetRecoilOffset();

        if (bFirefly)
        {
            UpdateFirefly(renderedPosition, dt);
        }
        else if (null != dotRenderer)
        {
            dotRenderer.transform.position = renderedPosition;
            if (flareTimer > 0f)
            {
                flareTimer -= dt;
                float k = Mathf.Max(0f, flareTimer) / FlareDuration;
                Color c = dotColor * (1f + FlareBoost * k);
                c.a = dotColor.a;
                dotRenderer.color = c;
            }
        }

        // 아이소메트릭 정렬: 캐릭터와 같은 규칙(order = -지면Y×100, 지면 Y가 낮을수록 앞)으로, 공중 높이를 뺀 자리를 지면으로 본다.
        // 궤도 앞쪽 반(캐릭터 발보다 아래)에서는 캐릭터 앞에, 뒤쪽 반에서는 캐릭터 뒤에 그려진다.
        if (null != dotRenderer)
        {
            float groundY = pos.y - heightAboveGround;
            dotRenderer.sortingOrder = -Mathf.RoundToInt(groundY * 100f);
        }

        // 반동은 가로만 그림자에 옮긴다(세로 반동은 높이 변화로 본다).
        UpdateShadow(renderedPosition.x, pos.y, heightAboveGround);
    }

    // ── 그림자 ──

    // 루미 바로 아래 땅(본체 높이 = 궤도 높이 + 흔들림만큼 아래)에 작은 타원을 그린다.
    // 캐릭터 그림자가 보일 때만 보이고(해 그림자 꺼짐·사망·DisableShadow를 그대로 따름), 같은 정렬 층에 그린다.
    private void UpdateShadow(float _x, float _bodyY, float _heightAboveGround)
    {
        if (null == shadowRenderer) return;

        SpriteRenderer source = GetVisibleCharacterShadow();
        bool bShow = null != source;
        if (shadowRenderer.enabled != bShow) shadowRenderer.enabled = bShow;
        if (false == bShow) return;

        if (shadowRenderer.sortingLayerID != source.sortingLayerID) shadowRenderer.sortingLayerID = source.sortingLayerID;
        if (shadowRenderer.sortingOrder != source.sortingOrder) shadowRenderer.sortingOrder = source.sortingOrder;

        float altitude = _heightAboveGround + shadowLift;

        // 움직이는 동안 모양이 픽셀 하나씩 깜박이지 않게 중심을 픽셀 중심에 고정한다(홀수 폭·홀수 높이).
        // 셰이더는 쿼드 중심을 타원 중심으로, 렌더러 색을 반지름으로 읽는다.
        float cx = Mathf.Floor(_x * PixelsPerUnit) + 0.5f;
        float cy = Mathf.Floor((_bodyY - altitude) * PixelsPerUnit) + 0.5f;

        // 쿼드는 타원을 덮는 크기로만 둔다.
        Transform tr = shadowRenderer.transform;
        float w = (Mathf.Ceil(ShadowRadiusX) + 1f) * 2f / PixelsPerUnit;
        float h = (Mathf.Ceil(ShadowRadiusY) + 1f) * 2f / PixelsPerUnit;
        tr.position = new Vector3(cx / PixelsPerUnit, cy / PixelsPerUnit, tr.position.z);
        Vector3 parentScale = cachedTransform.lossyScale;
        tr.localScale = new Vector3(w / NonZero(parentScale.x), h / NonZero(parentScale.y), 1f);
    }

    // ── 반딧불이 본체 ──

    private void ResetTrail()
    {
        trailHead = -1;
        trailCount = 0;
        trailDistanceRemainder = 0f;
    }

    private void PushTrailSample(Vector2 _position, float _time)
    {
        trailHead = (trailHead + 1) % TrailCapacity;
        trailPositions[trailHead] = _position;
        trailTimes[trailHead] = _time;
        if (trailCount < TrailCapacity) trailCount++;
    }

    private void SampleTrail(Vector2 _center, float _dt)
    {
        float distance = Vector2.Distance(previousFireflyPosition, _center);
        if (trailHead < 0 || distance > TrailSpacing * TrailCapacity)
        {
            ResetTrail();
            PushTrailSample(_center, time);
        }
        else if (distance > 0f)
        {
            float along = TrailSpacing - trailDistanceRemainder;
            for (; along <= distance; along += TrailSpacing)
            {
                float fraction = along / distance;
                PushTrailSample(Vector2.Lerp(previousFireflyPosition, _center, fraction), time - _dt * (1f - fraction));
            }
            trailDistanceRemainder = Mathf.Clamp(distance - along + TrailSpacing, 0f, TrailSpacing);
        }
        previousFireflyPosition = _center;
    }

    private void UpdateFirefly(Vector3 _pos, float _dt)
    {
        Vector2 center = (Vector2)_pos * PixelsPerUnit;
        SampleTrail(center, _dt);

        // 밝기: 천천히 숨 쉬듯 오르내리고, 쏠 때 잠깐 번쩍인다.
        float brightness = 0.86f + 0.14f * Mathf.Sin(time * 5.3f);
        if (flareTimer > 0f)
        {
            flareTimer -= _dt;
            brightness *= 1f + FireflyFlareBoost * (Mathf.Max(0f, flareTimer) / FlareDuration);
        }

        int n = 0;
        Vector2 min = center;
        Vector2 max = center;
        for (int i = 0; i < trailCount; i++)
        {
            int idx = (trailHead - i + TrailCapacity) % TrailCapacity;
            float age = time - trailTimes[idx];
            if (age >= TrailLife) break;
            Vector2 sample = trailPositions[idx];
            float distance = Vector2.Distance(sample, center);
            if (distance >= TrailMaxDistance) continue;
            cellData[n] = new Vector4(sample.x, sample.y, age / TrailLife, distance / TrailMaxDistance);
            n++;
            min = Vector2.Min(min, sample);
            max = Vector2.Max(max, sample);
        }

        // 축이 부드럽게 바뀌면서, 구체의 바깥 픽셀에 들어오는 빛의 양도 조금씩 달라진다.
        float tilt = time * 2.2f + 0.3f * Mathf.Sin(time * 2.9f);
        float stretch = 0.045f + 0.075f * Mathf.Sin(time * 5.6f + 0.5f);
        float asymmetry = 0.07f * Mathf.Sin(time * 4.1f + 0.8f);
        fireflyBlock.SetVector(BodyID, new Vector4(center.x, center.y, brightness, FireflySize));
        fireflyBlock.SetVector(BodyShapeID, new Vector4(Mathf.Cos(tilt), Mathf.Sin(tilt), stretch, asymmetry));
        fireflyBlock.SetVectorArray(CellsID, cellData);
        fireflyBlock.SetFloat(CellCountID, n);
        dotRenderer.SetPropertyBlock(fireflyBlock);

        // 쿼드가 본체와 잔상의 가장자리까지 덮도록 월드 픽셀 단위로 올림한다.
        Transform tr = dotRenderer.transform;
        float x0 = Mathf.Floor(min.x - FireflyQuadPadding) / PixelsPerUnit;
        float y0 = Mathf.Floor(min.y - FireflyQuadPadding) / PixelsPerUnit;
        float x1 = Mathf.Ceil(max.x + FireflyQuadPadding) / PixelsPerUnit;
        float y1 = Mathf.Ceil(max.y + FireflyQuadPadding) / PixelsPerUnit;
        tr.position = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, tr.position.z);
        Vector3 parentScale = cachedTransform.lossyScale;
        tr.localScale = new Vector3((x1 - x0) / NonZero(parentScale.x), (y1 - y0) / NonZero(parentScale.y), 1f);
    }

    private static float NonZero(float _v)
    {
        return Mathf.Abs(_v) < 0.0001f ? 0.0001f : _v;
    }

    // 캐릭터 둘레 타원 궤도 + 살짝 흔들림(팅커벨처럼 맴돌기).
    private Vector3 GetOrbitPosition()
    {
        Vector3 center = null != followTarget ? followTarget.position : cachedTransform.position;
        // 느린 흔들림 + 빠른 잔떨림을 겹쳐 반딧불이처럼 갈팡질팡 돌아다니게 한다.
        float wobbleX = Mathf.Sin(time * 3.1f) * wobbleAmount + Mathf.Sin(time * 7.9f + 0.7f) * wobbleAmount * 0.45f;
        float wobbleY = Mathf.Sin(time * 4.7f + 1.3f) * wobbleAmount + Mathf.Sin(time * 9.3f + 2.1f) * wobbleAmount * 0.4f;
        Vector2 orbit = new Vector2(Mathf.Cos(orbitAngle) * orbitRadiusX, Mathf.Sin(orbitAngle) * orbitRadiusY);
        if (Time.time < attackOrbitUntil && null != characterVisual)
        {
            float rearAngle = (characterVisual.CurrentFacingAngle + 180f) * Mathf.Deg2Rad;
            float angle = rearAngle + Mathf.Sin(orbitAngle) * AttackOrbitArc;
            float distance = AttackOrbitDistance + Mathf.Cos(orbitAngle) * 0.14f;
            orbit = new Vector2(Mathf.Cos(angle) * distance, Mathf.Sin(angle) * distance * AttackOrbitVerticalScale);
        }

        return center + new Vector3(orbit.x + wobbleX, orbitHeight + orbit.y + wobbleY, 0f);
    }

    // 그림자 높이용 - GetOrbitPosition의 wobbleY와 같은 식(본체 위치 계산은 건드리지 않게 따로 둔다).
    private float GetWobbleY()
    {
        return Mathf.Sin(time * 4.7f + 1.3f) * wobbleAmount + Mathf.Sin(time * 9.3f + 2.1f) * wobbleAmount * 0.4f;
    }
}
