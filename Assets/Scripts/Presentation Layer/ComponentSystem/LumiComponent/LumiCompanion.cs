using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 루미(새 게임+ 특성 "루미", SkillCommandType.Lumi) - 원정에 함께 가는 작은 요정.
///
/// [동작]
/// 도끼 평타(AttackComponent.ProcessAxeHit, 회전베기 제외)나 충격파(ShockWave)가 나무에 피해를 주면 ReportHit으로 알려 온다.
/// 루미는 그 피해의 statComponent.lumiDamageRatio(20 = 20%)만큼 짧은 지연(strikeDelay) 뒤 같은 나무를 한 번 더 때린다.
/// 그 사이 나무가 쓰러졌거나 풀로 돌아갔으면 때리지 않는다. 다른 공격(회전베기·부메랑·드론·화상 등)에는 발동하지 않는다.
/// 루미의 타격은 타격음·진동 없이 피해만 준다(TreeObj.TakeLumiDamage) - 주 타격 소리와 겹치지 않게.
///
/// [모습] 캐릭터 곁을 돌아다니는 반딧불이. 본체는 1 ~ 2픽셀 도트뿐이고 HDR 밝기로 블룸을 받아 화면에서 3 ~ 5픽셀쯤의 빛으로 보인다.
/// 도트 모양은 짧게 바뀌며 일렁이고(2x2 · 1픽셀 · 가로 2 · 세로 2), 밝기도 천천히 숨 쉬듯 오르내린다. 지나온 픽셀은 1픽셀 꼬리로 남아 금빛으로 식는다.
/// 모두 월드 픽셀 격자에 찍는 셰이더(NGPlusLumiFirefly) 하나로 그린다(픽셀 퍼펙트). 그 재질이 없으면(체험판) 예전처럼 Dot 스프라이트(가운데 2x2)를 HDR 색으로 띄운다.
///
/// [타격 연출] 루미는 캐릭터 곁에서 맴돈 채로, 타격 시각에 정확히 꽂히도록 조금 앞서(TracerFlightTime) 요정 화살을 쏜다.
/// 쏠 때 도트가 번쩍이며 살짝 반동하고, 금빛 꼬리 화살(NGPlusLumiTracer: 십자 별 머리 + 단계 띠 꼬리 + 떨어지며 반짝이는 요정 가루)이
/// 나무 줄기에 꽂히는 순간 피해가 들어가며 별빛 섬광(NGPlusLumiSpark: 흰 마름모·십자 빛살 → 금가루 별이 퍼짐 → 작은 별 반짝임, 금빛 한 계열)이 터진다.
/// 피해 규칙(지연·양·대상)은 연출과 무관하게 그대로다.
/// 연출 렌더러는 미리 만든 것을 돌려 쓰고(풀), 재질은 렌더러 색으로 진행 값을 받아 SRP Batcher 묶음을 깨지 않는다. 그림이 없으면(체험판) 연출만 빠진다.
///
/// 캐릭터(Character)가 던전에 들어설 때(SetWhereIsCharacter) 루미 비율이 0보다 크면 켜고, 마을에서는 끈다.
/// 캐릭터의 자식이라 차량 탑승으로 캐릭터가 꺼지면 함께 숨는다.
/// </summary>
public class LumiCompanion : MonoBehaviour
{
    private struct PendingStrike
    {
        public TreeObj tree;
        // 예약할 때의 나무 재사용 횟수. 그 사이 나무가 쓰러져 풀로 돌아갔다가 다른 자리에 다시 나왔으면 값이 달라져 치지 않는다.
        public int reuseCount;
        public float damage;
        public float dueTime;
        public bool bLaunched; // 요정 화살을 이미 쏘았는가
    }

    private struct TracerFx
    {
        public SpriteRenderer renderer;
        public float launchTime;
        public float seed;
    }

    private struct SparkFx
    {
        public SpriteRenderer renderer;
        public float startTime;
    }

    // ── 타격 연출 고정 값 ──
    private const float TracerFlightTime = 0.07f;   // 화살이 루미에서 나무까지 날아가는 시간(타격 시각에 꽂히도록 이만큼 앞서 쏜다)
    private const float TracerFadeTime = 0.24f;     // 꽂힌 뒤 꼬리가 빨려 들고 요정 가루가 떨어지며 사라지는 시간(셰이더 _FadeTime과 같게)
    private const float TracerWidth = 0.56f;        // 화살 쿼드 폭(18픽셀 - 양옆으로 흩어져 떨어지는 요정 가루까지 덮는다)
    private const float SparkDuration = 0.3f;       // 별빛 섬광 8프레임(약 27fps)
    private const float SparkSize = 1.125f;         // 섬광 쿼드 한 변(36픽셀 - 가장 멀리 퍼진 금가루까지)
    private const int MaxActiveTracers = 48;        // 넘치면 연출만 건너뛴다(피해는 그대로)
    private const int MaxActiveSparks = 48;
    private const int TracerSortingOrder = 30000;   // FlyingItem 층 맨 위(나무 위로 날아간다)
    private const int SparkSortingOffset = 100;     // 맞은 나무보다 앞에(포자 폭발과 같은 값)
    private const float FlareDuration = 0.1f;       // 쏠 때 도트가 번쩍이는 시간
    private const float FlareBoost = 2.5f;          // 번쩍일 때 밝기 배율 추가분
    private const float RecoilSpeed = 2f;           // 쏠 때 반대쪽으로 튕기는 속도(맴돌기 SmoothDamp 속도에 더한다)

    // ── 반딧불이 본체 고정 값 ──
    private const float PixelsPerUnit = 32f;
    private const int TrailCapacity = 24;           // 꼬리 픽셀 최대 수(셰이더 MAX_CELLS와 같게)
    private const float TrailLife = 0.22f;          // 꼬리 픽셀 하나가 식어 사라지는 시간
    private const float FireflyFlareBoost = 1.2f;   // 쏠 때 본체 밝기 배율 추가분(블룸이 너무 번지지 않게 Dot보다 작게)
    private const float ShapeMinTime = 0.05f;       // 본체 모양이 바뀌는 간격(무작위 범위)
    private const float ShapeMaxTime = 0.13f;

    // 지금 원정에서 활동 중인 루미. 평타·충격파 쪽이 ReportHit으로 부른다(없으면 아무 일도 없다).
    private static LumiCompanion active;

    [Header("Strike")]
    [SerializeField, Tooltip("주 타격 뒤 루미 타격까지의 지연(초)")]
    private float strikeDelay = 0.15f;
    [SerializeField, Tooltip("한 번에 기다릴 수 있는 루미 타격 수. 넘치면 가장 오래된 것부터 바로 친다.")]
    private int maxPending = 32;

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
    private readonly List<PendingStrike> pending = new List<PendingStrike>(32);
    private Vector3 velocity;
    private float orbitAngle;
    private float time;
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
    private uint rng = 0x6C8E9CF5u;

    // 반딧불이 본체(재질이 있을 때만). 꼬리는 지나온 픽셀을 고리 버퍼에 쌓는다(가장 새 것이 trailHead).
    private bool bFirefly;
    private MaterialPropertyBlock fireflyBlock;
    private readonly Vector2Int[] trailCells = new Vector2Int[TrailCapacity];
    private readonly float[] trailTimes = new float[TrailCapacity];
    private readonly Vector4[] cellData = new Vector4[TrailCapacity];
    private int trailHead = -1;
    private int trailCount;
    private Vector2Int lastCell;
    private float lastCellTime;
    private int bodyShape;
    private float shapeTimer;
    private static readonly int BodyID = Shader.PropertyToID("_Body");
    private static readonly int CellsID = Shader.PropertyToID("_Cells");
    private static readonly int CellCountID = Shader.PropertyToID("_CellCount");

    /// <summary>평타·충격파가 나무에 피해를 준 직후 부른다. 루미가 없거나 비율이 0이면 아무 일도 없다.</summary>
    public static void ReportHit(TreeObj _tree, float _damage)
    {
        if (null == active || null == _tree || _damage <= 0f) return;
        active.Enqueue(_tree, _damage);
    }

    /// <summary>Character가 처음 한 번 만든다. _dotSprite는 본편 VFX의 Dot 스프라이트. _vfx가 없으면(체험판) 타격 연출만 빠진다.</summary>
    public static LumiCompanion Create(Transform _owner, Transform _followTarget, StatComponent _stat, Sprite _dotSprite, int _sortingLayerID, NGPlusVfxSet _vfx)
    {
        GameObject go = new GameObject("Lumi");
        go.transform.SetParent(_owner, false);
        LumiCompanion lumi = go.AddComponent<LumiCompanion>();
        lumi.cachedTransform = go.transform;
        lumi.followTarget = _followTarget;
        lumi.groundTarget = _owner;
        lumi.stat = _stat;

        GameObject dot = new GameObject("LumiDot");
        dot.transform.SetParent(go.transform, false);
        lumi.dotRenderer = dot.AddComponent<SpriteRenderer>();
        lumi.dotRenderer.sprite = _dotSprite;
        lumi.dotRenderer.color = lumi.dotColor;
        lumi.dotRenderer.sortingLayerID = _sortingLayerID;
        // Dot 스프라이트는 32x32 캔버스(32 PPU) 한가운데에 흰 2x2 픽셀만 있는 그림이라, 원래 크기 그대로 두면 화면에 2x2 도트로 찍힌다.
        // (줄이면 안 보일 만큼 작아진다.) 재질도 바꾸지 않는다 - 숲에 떨어지는 전리품의 위성(ItemAuraOrbitController)과 같은 방식.
        dot.transform.localScale = Vector3.one;

        if (null != _vfx && null != _vfx.quadSprite && null != _vfx.lumiFireflyMaterial)
        {
            // 반딧불이 본체: 같은 렌더러를 절차적 쿼드로 바꿔 쓴다(위치·크기는 LateUpdate가 매 프레임 본체·꼬리를 덮게 맞춘다).
            lumi.bFirefly = true;
            lumi.dotRenderer.sprite = _vfx.quadSprite;
            lumi.dotRenderer.sharedMaterial = _vfx.lumiFireflyMaterial;
            lumi.dotRenderer.color = Color.white;
            lumi.fireflyBlock = new MaterialPropertyBlock();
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

    /// <summary>던전에 들어설 때(true) / 마을로 갈 때(false). 켤 때는 캐릭터 곁에서 바로 시작한다.</summary>
    public void SetRunning(bool _bRunning)
    {
        pending.Clear();
        bRunning = _bRunning;
        gameObject.SetActive(_bRunning);

        if (true == _bRunning)
        {
            velocity = Vector3.zero;
            orbitAngle = Random.Range(0f, Mathf.PI * 2f);
            cachedTransform.position = GetOrbitPosition();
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
        // 캐릭터가 꺼지는 동안(차량 탑승·씬 전환)에는 예약된 타격을 버린다. 연출도 함께 거둔다.
        pending.Clear();
        ReleaseAllFx();
        if (null != dotRenderer && false == bFirefly) dotRenderer.color = dotColor;
        flareTimer = 0f;
        ResetTrail();
    }

    private void OnDestroy()
    {
        if (null != fxRoot) Destroy(fxRoot.gameObject);
    }

    private void Enqueue(TreeObj _tree, float _damage)
    {
        float ratio = null != stat ? stat.lumiDamageRatio : 0f;
        if (ratio <= 0f) return;

        if (pending.Count >= maxPending)
        {
            ApplyStrike(pending[0]);
            pending.RemoveAt(0);
        }

        pending.Add(new PendingStrike { tree = _tree, reuseCount = _tree.ReuseCount, damage = _damage * ratio, dueTime = Time.time + strikeDelay });
    }

    private void Update()
    {
        float now = Time.time;

        // 타격 시각에 꽂히도록 조금 앞서 요정 화살을 쏜다(예약은 시간 순서라 아직 때가 아닌 것을 만나면 멈춘다).
        if (null != fxRoot)
        {
            for (int i = 0; i < pending.Count; i++)
            {
                PendingStrike p = pending[i];
                if (p.dueTime - TracerFlightTime > now) break;
                if (p.bLaunched) continue;
                p.bLaunched = true;
                pending[i] = p;
                LaunchTracer(p);
            }
        }

        // 예약된 루미 타격을 시간 순서대로 처리한다.
        int done = 0;
        while (done < pending.Count && pending[done].dueTime <= now)
        {
            ApplyStrike(pending[done]);
            done++;
        }
        if (done > 0) pending.RemoveRange(0, done);

        UpdateFx(now);
    }

    private void ApplyStrike(PendingStrike _strike)
    {
        TreeObj tree = _strike.tree;
        if (false == IsSameLiveTree(_strike)) return;
        if (tree.bDead || false == tree.bCanApplyDamage) return;

        // 루미 타격으로 쓰러지는 나무도 플레이어 공격으로 벌목된 것이다(PlayerAttackDamageScope 참고).
        using (PlayerAttackDamageScope.Enter())
        {
            tree.TakeLumiDamage(_strike.damage);
        }

        SpawnSpark(tree);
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

    private void LaunchTracer(PendingStrike _strike)
    {
        if (false == IsSameLiveTree(_strike)) return;

        Vector3 from = cachedTransform.position;
        Vector3 to = GetStrikePoint(_strike.tree);
        Vector2 delta = to - from;
        float length = delta.magnitude;
        if (length < 0.05f) return;
        Vector2 dir = delta / length;

        // 쏠 때 도트가 번쩍이고 반대쪽으로 살짝 튕긴다.
        flareTimer = FlareDuration;
        velocity -= (Vector3)(dir * RecoilSpeed);

        if (tracers.Count >= MaxActiveTracers) return;
        SpriteRenderer sr = PopFree(freeTracers) ?? CreateFxRenderer("LumiTracer", tracerMaterial, tracerSortingLayerID);
        sr.sortingOrder = TracerSortingOrder;
        Transform tr = sr.transform;
        tr.position = new Vector3((from.x + to.x) * 0.5f, (from.y + to.y) * 0.5f, 0f);
        tr.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
        tr.localScale = new Vector3(length, TracerWidth, 1f);
        float seed = NextRandom01();
        sr.color = new Color(0f, 0f, seed, 1f);
        sr.enabled = true;
        tracers.Add(new TracerFx { renderer = sr, launchTime = Time.time, seed = seed });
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
        for (int i = tracers.Count - 1; i >= 0; i--)
        {
            TracerFx fx = tracers[i];
            float t = _now - fx.launchTime;
            if (t >= TracerFlightTime + TracerFadeTime || null == fx.renderer)
            {
                ReleaseAt(tracers, freeTracers, i, fx.renderer);
                continue;
            }
            float head = Mathf.Clamp01(t / TracerFlightTime);
            float fade = Mathf.Clamp01((t - TracerFlightTime) / TracerFadeTime);
            fx.renderer.color = new Color(head, fade, fx.seed, 1f);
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

    private void ReleaseAllFx()
    {
        for (int i = tracers.Count - 1; i >= 0; i--) ReleaseAt(tracers, freeTracers, i, tracers[i].renderer);
        for (int i = sparks.Count - 1; i >= 0; i--) ReleaseAt(sparks, freeSparks, i, sparks[i].renderer);
    }

    // 예약 때의 그 나무가 아직 그 자리에 살아 있는지(풀로 돌아갔거나, 돌아갔다가 다른 나무로 다시 나오지 않았는지).
    private static bool IsSameLiveTree(PendingStrike _strike)
    {
        TreeObj tree = _strike.tree;
        return null != tree && false == tree.IsPooled && tree.ReuseCount == _strike.reuseCount && tree.gameObject.activeInHierarchy;
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        time += dt;
        // 반딧불이처럼 빠르기가 들쭉날쭉하게(연출 전용 - 피해와 무관).
        orbitAngle += orbitSpeed * (1f + 0.35f * Mathf.Sin(time * 1.3f)) * dt;

        // 루미는 늘 캐릭터 곁에서 맴돌고, 타격은 요정 화살로 한다(LaunchTracer). 쏠 때의 반동은 velocity에 더해져 SmoothDamp로 돌아온다.
        Vector3 pos = cachedTransform.position;
        Vector3 desired = GetOrbitPosition();
        desired.z = pos.z;
        pos = Vector3.SmoothDamp(pos, desired, ref velocity, followSmoothTime);
        // 궤도 중심(몸 중심)은 발밑보다 위에 있다. 그만큼과 궤도 높이를 빼야 발밑 기준 앞뒤가 맞는다.
        float centerLift = null != followTarget && null != groundTarget ? followTarget.position.y - groundTarget.position.y : 0f;
        float heightAboveGround = centerLift + orbitHeight;

        cachedTransform.position = pos;

        if (bFirefly)
        {
            UpdateFirefly(pos, dt);
        }
        // 쏠 때 번쩍임(밝기만 올린다 - 2x2 도트 크기는 그대로).
        else if (flareTimer > 0f && null != dotRenderer)
        {
            flareTimer -= dt;
            float k = Mathf.Max(0f, flareTimer) / FlareDuration;
            Color c = dotColor * (1f + FlareBoost * k);
            c.a = dotColor.a;
            dotRenderer.color = c;
        }

        // 아이소메트릭 정렬: 캐릭터와 같은 규칙(order = -지면Y×100, 지면 Y가 낮을수록 앞)으로, 공중 높이를 뺀 자리를 지면으로 본다.
        // 궤도 앞쪽 반(캐릭터 발보다 아래)에서는 캐릭터 앞에, 뒤쪽 반에서는 캐릭터 뒤에 그려진다.
        if (null != dotRenderer)
        {
            float groundY = pos.y - heightAboveGround;
            dotRenderer.sortingOrder = -Mathf.RoundToInt(groundY * 100f);
        }
    }

    // ── 반딧불이 본체 ──

    private void ResetTrail()
    {
        trailHead = -1;
        trailCount = 0;
    }

    private void PushTrailCell(Vector2Int _cell, float _time)
    {
        trailHead = (trailHead + 1) % TrailCapacity;
        trailCells[trailHead] = _cell;
        trailTimes[trailHead] = _time;
        if (trailCount < TrailCapacity) trailCount++;
    }

    // 본체 픽셀(2x2의 왼쪽 아래)을 정하고, 지나온 픽셀을 꼬리에 쌓고, 셰이더 값과 쿼드 크기를 맞춘다.
    private void UpdateFirefly(Vector3 _pos, float _dt)
    {
        float now = time;
        Vector2Int cell = new Vector2Int(Mathf.RoundToInt(_pos.x * PixelsPerUnit) - 1, Mathf.RoundToInt(_pos.y * PixelsPerUnit) - 1);

        if (trailHead < 0)
        {
            PushTrailCell(cell, now);
        }
        else if (cell != lastCell)
        {
            // 한 프레임에 여러 픽셀을 건너뛰면 사이 픽셀도 채워 꼬리가 끊기지 않게 한다(시간도 사이를 나눠 넣는다).
            int dx = cell.x - lastCell.x;
            int dy = cell.y - lastCell.y;
            int steps = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy));
            if (steps > TrailCapacity)
            {
                ResetTrail();
                PushTrailCell(cell, now);
            }
            else
            {
                for (int s = 1; s <= steps; s++)
                {
                    float k = (float)s / steps;
                    Vector2Int c = new Vector2Int(lastCell.x + Mathf.RoundToInt(dx * k), lastCell.y + Mathf.RoundToInt(dy * k));
                    PushTrailCell(c, Mathf.Lerp(lastCellTime, now, k));
                }
            }
        }
        if (cell != lastCell || trailHead < 0)
        {
            lastCell = cell;
            lastCellTime = now;
        }

        // 본체 모양은 짧은 간격으로 무작위로 바뀐다(2x2가 가장 잦다).
        shapeTimer -= _dt;
        if (shapeTimer <= 0f)
        {
            shapeTimer = Mathf.Lerp(ShapeMinTime, ShapeMaxTime, NextRandom01());
            float r = NextRandom01();
            bodyShape = r < 0.55f ? 0 : (r < 0.8f ? 1 : (r < 0.9f ? 2 : 3));
        }

        // 밝기: 천천히 숨 쉬듯 오르내리고, 쏠 때 잠깐 번쩍인다.
        float brightness = 0.86f + 0.14f * Mathf.Sin(time * 5.3f);
        if (flareTimer > 0f)
        {
            flareTimer -= _dt;
            brightness *= 1f + FireflyFlareBoost * (Mathf.Max(0f, flareTimer) / FlareDuration);
        }

        // 살아 있는 꼬리 픽셀(새 것부터). 본체가 덮는 픽셀은 건너뛴다.
        int n = 0;
        int minX = cell.x, minY = cell.y, maxX = cell.x + 1, maxY = cell.y + 1;
        for (int i = 0; i < trailCount; i++)
        {
            int idx = (trailHead - i + TrailCapacity) % TrailCapacity;
            float age = now - trailTimes[idx];
            if (age >= TrailLife) break;
            Vector2Int c = trailCells[idx];
            if (BodyCovers(c.x - cell.x, c.y - cell.y)) continue;
            cellData[n] = new Vector4(c.x, c.y, age / TrailLife, n);
            n++;
            if (c.x < minX) minX = c.x;
            if (c.y < minY) minY = c.y;
            if (c.x > maxX) maxX = c.x;
            if (c.y > maxY) maxY = c.y;
        }
        for (int i = n; i < TrailCapacity; i++) cellData[i] = new Vector4(float.MaxValue, float.MaxValue, 1f, 99f);

        fireflyBlock.SetVector(BodyID, new Vector4(cell.x, cell.y, brightness, bodyShape));
        fireflyBlock.SetVectorArray(CellsID, cellData);
        fireflyBlock.SetFloat(CellCountID, n);
        dotRenderer.SetPropertyBlock(fireflyBlock);

        // 쿼드가 본체·꼬리 픽셀을 1픽셀 여유로 덮게 둔다(부모의 크기·뒤집기를 되돌려 월드 크기로 맞춘다).
        Transform tr = dotRenderer.transform;
        float x0 = (minX - 1) / PixelsPerUnit, y0 = (minY - 1) / PixelsPerUnit;
        float x1 = (maxX + 2) / PixelsPerUnit, y1 = (maxY + 2) / PixelsPerUnit;
        tr.position = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, tr.position.z);
        Vector3 parentScale = cachedTransform.lossyScale;
        tr.localScale = new Vector3((x1 - x0) / NonZero(parentScale.x), (y1 - y0) / NonZero(parentScale.y), 1f);
    }

    // 지금 본체 모양이 기준 픽셀에서 (dx, dy)만큼 떨어진 픽셀을 덮는가(셰이더 BodyPixel과 같은 규칙).
    private bool BodyCovers(int _dx, int _dy)
    {
        switch (bodyShape)
        {
            case 0: return _dx >= 0 && _dx <= 1 && _dy >= 0 && _dy <= 1;
            case 1: return _dx == 0 && _dy == 0;
            case 2: return _dy == 0 && _dx >= 0 && _dx <= 1;
            default: return _dx == 0 && _dy >= 0 && _dy <= 1;
        }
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
        return center + new Vector3(
            Mathf.Cos(orbitAngle) * orbitRadiusX + wobbleX,
            orbitHeight + Mathf.Sin(orbitAngle) * orbitRadiusY + wobbleY,
            0f);
    }
}
