using System.Collections.Generic;
using UnityEngine;

/// <summary>도끼군무 액티브가 게임에 시키는 일. 판정과 카메라는 부르는 쪽이 맡는다.</summary>
public interface INGPlusAxeDanceHost
{
    void CollectTrees(Vector2 _center, Vector2 _half, List<TreeObj> _results); // _center ± _half 안의 벨 수 있는 나무
    bool CanHit(TreeObj _tree);
    void HitTree(TreeObj _tree, int _reuse, bool _bSound); // 한 타
    void PlayHitSound(TreeObj _tree); // 피해 없이 나무 타격음만
    void Shake(float _intensity, float _time);
    void Kick(float _distance, float _time);
    bool IsStopped { get; }     // 게임 전체가 순간 멈춘 동안
    void Stop(float _seconds);  // 게임 전체를 실제 시간으로 _seconds초 멈춘다
}

/// <summary>
/// [새 게임+ 전용] 도끼군무의 필살 일격. 차례를 기다리는 도끼가 휘어 날다가 한 자루씩 뛰쳐나가 난무하고, 그 기세로 회오리에 올라탄다.
/// 두 무리(나무+)가 반대로 돌며 감아 치기를 흩뿌리고, 다 퍼지면 도는 방향을 따라 나무가 차례로 뜬다.
/// 나무마다 때와 횟수가 다른 작은 베기 뒤에 큰 베기를 긋고 땅에 박은 다음, 도끼는 벤 기세 그대로 휘어 기본 공격으로 돌아간다.
/// 씨앗+는 짧고 작게, 나무+는 화면 전체를 크게 벤다.
///
/// 나무마다 다섯 타를 정해진 박자에 나눠 준다. 작은 베기가 적은 나무는 큰 베기에서 밀린 타를 함께 받는다.
///   씨앗+: 난무(안 베이면 회오리) → 회오리 → 작은 베기 1~2번(한 타씩, 세 번째 타까지) → 큰 베기(네 번째) → 땅에 박힐 때
///   나무+: 난무·회오리 중 먼저 → 작은 베기 2~3번(한 타씩, 네 번째 타까지) → 큰 베기(다섯 번째)
/// 몰아 베는 도중 쓰러질 나무는 그 타부터 땅에 박힐 때까지 미룬다(WouldFall). 끝까지 베이고, 박히는 순간 한꺼번에 터진다.
///
/// 자리는 월드 땅 좌표, "등각"은 세로를 두 배로 편 평면이다. 중심과 범위는 Begin에서 한 번 정하고 끝까지 바꾸지 않는다.
/// 시간은 Tick(dt)로만 흐른다. 순간 멈춤은 게임 전체를 멈추며(host.Stop), 그동안 이 시계는 흐르지 않는다.
/// </summary>
public sealed class NGPlusAxeDanceUltimate
{
    private const float Ppu = 32f;
    private const float Hover = 0.45f;
    private const float TurnSpeed = 720f;
    private const int TargetCapacity = 512;
    private const int MaxHits = NGPlusTuning.AxeDanceUltimateHits;
    private const int MaxCuts = 3;
    private const float FxRate = 60f;            // 시안의 불씨 수는 한 장(1/60초) 기준이다. 주사율이 달라도 양이 같게 맞춘다
    private const int FullCutLimit = 40;         // 몰아 베기에서 겹 베기를 모두 그리는 나무 수
    private const int SeamCapacity = 256;        // 베고 한 박자 뒤에 터질 것

    // 난무
    private const float FirstDeparture = 0.05f;
    private const float LegTime = 0.25f;
    private const float LastLegTime = 0.32f;
    private const float CutWindow = 0.08f;       // 나무를 지나는 앞뒤로 구르며 베는 시간
    private const float CutStep = 0.0025f;
    private const float CutTrailLife = 0.125f;

    // 휘어 날기(차례를 기다리는 동안, 끝난 뒤). 등각 거리와 라디안
    private const float SteerTurn = 4.36f;
    private const float SteerAccel = 19.2f;
    private const float SteerGain = 7f;
    private const float SteerSpeedBlend = 3.5f;

    // 회오리 → 떠오름 → 몰아 베기
    private const float JoinTime = 0.52f;
    private const float WhipTime = 0.2f;         // 마지막으로 휘돌며 불씨를 뿌리는 시간
    private const float ShakePerPixel = 0.22f;   // 시안의 흔들림 픽셀 → 카메라 흔들림 세기
    private const float KickDistance = 0.28f;
    private const float KickTime = 0.4f;
    private const float WhirlSoundGap = 0.2f;
    private const float FlightLead = 0.13f;      // 도끼에서 나무로 날아가는 참격이 첫 베기보다 먼저 떠나는 시간
    private const float CutSoundGap = 0.05f;     // 몰아 베기에서 이 안의 타격음은 하나로 묶는다
    private const float FallDelay = 0.04f;       // 내리꽂힌 나무가 땅에 닿기까지. 미룬 타는 이때 들어간다
    private const int FallsPerFrame = 8;         // 한 프레임에 미룬 타를 받는 나무 수(한꺼번에 쓰러지는 비용을 나눈다)
    private const float LossMargin = 1.25f;      // 직전 타의 감소량으로 쓰러질지 가늠할 때의 여유(도중에 과열이 오를 수 있다)
    private const float ShortFlash = 0.05f;      // 회오리와 몰아 베기의 번쩍임. 본편(0.15초)은 베는 간격보다 길어 나무가 내내 하얗게 덮인다
    private const float WhirlJolt = 4f;          // 베이며 밀리는 거리(px). 도끼가 지나는 방향으로 민다
    private const float CutJolt = 2f;
    private const float SlashFlat = 0.42f;       // 눕힌 베기 면이 기우는 정도
    private const float SlashLife = 1.12f;       // 감아 치기가 머무는 시간 배율

    // 베기마다 면이 기우는 쪽, 도는 도끼가 흩뿌리는 감아 치기의 크기 차례
    private static readonly int[] CutShears = { 0, 1, -1, 0, -1, 1 };
    private static readonly int[] BigOrbitSizes = { 1, 2, 1, 0, 1, 2, 0 };
    private static readonly int[] SmallOrbitSizes = { 0, 1, 0 };
    private static readonly float[] OrbitGaps = { 1f, 0.8f, 1.15f };

    /// <summary>도끼 한 자루. Begin 전에 자리를 채우고, Tick 뒤에 읽어 그린다.</summary>
    public sealed class Flyer
    {
        public Vector2 position;
        public Vector2 velocity;
        public float lift;
        public float facing;
        public bool bSpin;          // 옆모습 그림을 눕혀 굴리는 중
        public Vector2 spinHandle;
        public Vector2 spinEdge;
        public float trailLife;     // 빛 잔상 수명(0이면 남기지 않는다)
        public float trailWidth;

        internal int order;
        internal float departure;
        internal bool bRouted;
        internal bool bJoined;

        // 난무 길
        internal int legCount;
        internal int cutCount;
        internal int passed;
        internal float routeTime;
        internal float routeLength;
        internal readonly Vector2[] points = new Vector2[MaxCuts + 2];
        internal readonly Vector2[] pointVelocities = new Vector2[MaxCuts + 2];
        internal readonly float[] legStart = new float[MaxCuts + 1];
        internal readonly float[] legLength = new float[MaxCuts + 1];
        internal readonly Vector2[] legAxis = new Vector2[MaxCuts + 1];
        internal readonly float[] legBend = new float[MaxCuts + 1];
        internal readonly Cut[] cuts = new Cut[MaxCuts];

        // 회오리
        internal int band;
        internal float slot;
        internal float joinTime;
        internal float joinLength;
        internal Vector2 joinFrom;
        internal Vector2 joinVelocity;
        internal float joinRadius;
        internal float joinTurn;
        internal float angle;
        internal float radius;
        internal float ride;        // 회오리에 올라탄 정도
        internal int seed;
        internal bool bArrived;
        internal float swingAngle;
        internal float swingRadius;

        // 휘어 날기(등각 평면)
        internal float heading;     // 가는 방향(라디안)
        internal float cruise;      // 빠르기
        internal float turning;     // 꺾는 속도

        // 흩뿌리는 감아 치기
        internal Vector2 blade;     // 지난 프레임의 날 자리(픽셀)
        internal bool bBlade;
        internal int slashNo;
        internal float slashWait;
        internal int thrown;        // 나무로 날린 참격 수
    }

    internal struct Cut
    {
        public TreeObj tree;
        public int reuse;
        public float time;          // 길 위에서 나무를 지나는 때
        public bool bStarted;
        public float heading;
        public float drawn;
        public float spinStart;
        public float radius;
        public int trail;
    }

    private struct Target
    {
        public TreeObj tree;
        public int reuse;
        public int hits;
        public int routed;
        public float loss;          // 한 타에 줄어든 가장 큰 체력(0이면 아직 모른다)
        public float guardLoss;     // 배리어나 포자막이 있을 때 한 타에 줄어든 가장 큰 체력(음수면 아직 모른다)
        public float whirlTime;
    }

    // 몰아 베기에서 나무 한 그루의 차례. 때는 몰아 베기를 시작한 때부터 잰다
    private struct Finale
    {
        public int target;
        public float order;         // 뜨고 베이는 차례(0~1): 도는 방향과 가운데에서의 거리
        public float cut0;          // 작은 베기의 때
        public float cut1;
        public float cut2;
        public float strikeTime;    // 큰 베기
        public float landTime;      // 땅에 박힘
        public float angle;         // 첫 베기 방향(라디안)
        public int cutCount;
        public int next;            // 다음 작은 베기
        public int variant;
        public bool bFull;          // 겹 베기를 모두 그린다. 아니면 큰 베기 한 장만
        public bool bLaunched;
        public bool bStruck;
        public bool bLanded;
        public bool bFallen;
    }

    // 베고 한 박자 뒤에 틈에서 터지는 것
    private struct Seam
    {
        public TreeObj tree;
        public int reuse;
        public float time;
        public float x, y;          // 벤 자리(픽셀)
        public Vector2 way;         // 불똥이 쏟아지는 쪽(y 위)
        public Vector2 ground;      // 나무 밑동(픽셀)
        public float power;
    }

    //외부 의존성
    private readonly INGPlusAxeDanceHost host;
    private readonly NGPlusTreeRide ride;
    private VFX_NGPlusAxeDance vfx;

    //내부 의존성
    private readonly System.Random random = new System.Random();
    private readonly List<Flyer> flyers = new List<Flyer>(NGPlusTuning.AxeDanceCountTier3);
    private readonly List<Target> targets = new List<Target>(TargetCapacity);
    private readonly Dictionary<TreeObj, int> targetIndices = new Dictionary<TreeObj, int>(TargetCapacity);
    private readonly List<Finale> finale = new List<Finale>(TargetCapacity);
    private readonly List<Seam> seams = new List<Seam>(SeamCapacity);
    // 범위 안의 나무. 시작할 때 모으고, 마무리 대상을 정할 때(떠오르는 순간) 다시 모은다
    private readonly List<TreeObj> nearTrees = new List<TreeObj>(TargetCapacity);
    private readonly float[] bandAngle = new float[2];
    private readonly float[] slotAngle = new float[NGPlusTuning.AxeDanceCountTier3];
    private readonly int[] slotBand = new int[NGPlusTuning.AxeDanceCountTier3];
    private readonly bool[] slotTaken = new bool[NGPlusTuning.AxeDanceCountTier3];

    //상태 변수
    private bool bBig;
    private int count;
    private Vector2 center;
    private Vector2 halfExtents;
    private float range;
    private float time;
    private float stopAt;
    private float whirlTime;    // 도끼가 모두 올라탄 뒤 흐른 시간(-1이면 아직)
    private float finishTime;   // 몰아 베기를 시작한 때(-1이면 아직)
    private float whirlSoundAt;
    private float cutSoundAt;   // 몰아 베기에서 마지막으로 타격음을 낸 때
    private float cutBase;      // 몰아 베기가 시작될 때(날아가는 참격은 그 전에 떠난다)
    private int joined;
    private int arrived;
    private int crossings;      // 두 무리가 스친 횟수
    private int strikes;        // 회오리가 나무를 벤 횟수
    private int fallIndex;      // 여기 앞의 나무는 모두 땅에 닿았다
    private bool bGathered;
    private bool bStruck;       // 첫 큰 베기가 지나갔다
    private bool bHome;

    public bool Running { get; private set; }
    public Flyer this[int _index] => flyers[_index];

    public NGPlusAxeDanceUltimate(INGPlusAxeDanceHost _host, NGPlusTreeRide _ride, int _count)
    {
        host = _host;
        ride = _ride;
        SetCount(_count);
    }

    public void SetCount(int _count)
    {
        count = _count;
        while (flyers.Count < _count) flyers.Add(new Flyer());
    }

    public void SetVfx(VFX_NGPlusAxeDance _vfx) => vfx = _vfx;

    /// <summary>_bBig(나무+)면 _center ± _half 사각형, 아니면 _center에서 등각 반지름 _range 안의 나무가 대상이다.</summary>
    public void Begin(bool _bBig, Vector2 _center, Vector2 _half, float _range)
    {
        bBig = _bBig;
        center = _center;
        halfExtents = _half;
        range = _range;
        time = 0f;
        stopAt = -1f;
        whirlTime = -1f;
        finishTime = -1f;
        whirlSoundAt = -1f;
        cutSoundAt = -1f;
        cutBase = -1f;
        joined = arrived = crossings = strikes = fallIndex = 0;
        bGathered = bStruck = bHome = false;
        targets.Clear();
        targetIndices.Clear();
        finale.Clear();
        seams.Clear();
        CollectNear();
        Running = true;

        bandAngle[0] = Range(0f, 360f);
        bandAngle[1] = bandAngle[0] + (true == bBig ? 34f : 0f);
        for (int i = 0; i < count; i++)
        {
            slotBand[i] = true == bBig ? i % 2 : 0;
            slotAngle[i] = (true == bBig ? (i >> 1) * 360f / 5f : i * 360f / count);
            slotTaken[i] = false;
        }

        // 가운데에 가까운 도끼부터 한 자루씩 출발한다
        for (int i = 0; i < count; i++)
        {
            Flyer flyer = flyers[i];
            float distance = ToIso(flyer.position - center).sqrMagnitude;
            int order = 0;
            for (int k = 0; k < count; k++)
            {
                float other = ToIso(flyers[k].position - center).sqrMagnitude;
                if (other < distance || (other == distance && k < i)) order++;
            }
            flyer.order = order;
            flyer.bRouted = flyer.bJoined = flyer.bArrived = flyer.bSpin = false;
            flyer.ride = 0f;
            flyer.seed = random.Next(10000);
            flyer.trailLife = 0f;
            flyer.trailWidth = 1f;
            Vector2 velocity = ToIso(flyer.velocity);
            flyer.heading = 0.5f < velocity.magnitude ? Mathf.Atan2(velocity.y, velocity.x) : flyer.facing * Mathf.Deg2Rad;
            flyer.cruise = Mathf.Clamp(velocity.magnitude, 5f, 13f);
            flyer.turning = 0f;
            flyer.bBlade = false;
            flyer.slashNo = i * 2 + (i >> 1);
            flyer.slashWait = i % 3 * 0.03f;
            flyer.thrown = 0;
        }
        float departure = FirstDeparture;
        for (int order = 0; order < count; order++)
        {
            for (int i = 0; i < count; i++)
            {
                if (flyers[i].order == order) flyers[i].departure = departure;
            }
            departure += Mathf.Lerp(true == bBig ? 0.17f : 0.24f, true == bBig ? 0.07f : 0.13f, Mathf.Min(1f, order / Mathf.Max(1f, count - 1f) * 1.5f));
        }

        if (null != vfx)
        {
            vfx.VortexPull = 0f;
            vfx.VortexSpin = 1f;
            vfx.SetVortexCenter(center * Ppu);
        }
    }

    /// <summary>중간에 그만둔다(던전 정리, 원정 끝).</summary>
    public void Cancel()
    {
        Running = false;
        targets.Clear();
        targetIndices.Clear();
        finale.Clear();
        seams.Clear();
        nearTrees.Clear();
    }

    public void Tick(float _dt)
    {
        if (false == Running || 0f >= _dt || true == host.IsStopped) return;
        time += _dt;

        for (int i = 0; i < count && true == Running; i++)
        {
            Flyer flyer = flyers[i];
            if (true == flyer.bJoined) continue;
            if (time < flyer.departure)
            {
                Drift(flyer, _dt);
                continue;
            }
            if (false == flyer.bRouted) Route(flyer);
            Flurry(flyer, _dt);
        }
        if (true == Running) Storm(_dt);
    }

    // // 난무

    // 가까우면서 덜 맞은 나무를 이어 가는 길
    private void Route(Flyer _flyer)
    {
        Vector2 at = _flyer.position;
        Vector2 previous = Vector2.zero;
        int cuts = true == bBig ? 3 : 2;
        _flyer.cutCount = 0;
        for (int i = 0; i < cuts; i++)
        {
            TreeObj best = null;
            float bestScore = float.MaxValue;
            for (int t = 0; t < nearTrees.Count; t++)
            {
                TreeObj tree = nearTrees[t];
                if (false == host.CanHit(tree) || false == InRange(tree) || true == IsOnRoute(_flyer, tree)) continue;

                Vector2 to = ToIso((Vector2)tree.transform.position - at);
                float length = to.magnitude;
                float score = Mathf.Abs(length - 4.2f) + Routed(tree) * 7f + Range(0f, 1.2f);
                if (1.6f > length) score += 5f;
                if (0 < i && 0.001f < length) score += 1.6f * (1f - Vector2.Dot(to / length, previous));
                if (bestScore <= score) continue;

                bestScore = score;
                best = tree;
            }
            if (null == best) break;

            int index = Find(best);
            if (0 <= index)
            {
                Target target = targets[index];
                target.routed++;
                targets[index] = target;
            }
            Vector2 spot = best.transform.position;
            Vector2 step = ToIso(spot - at);
            previous = 0.001f < step.magnitude ? step.normalized : previous;
            _flyer.cuts[_flyer.cutCount] = new Cut { tree = best, reuse = best.ReuseCount, trail = -1 };
            _flyer.points[++_flyer.cutCount] = spot + new Vector2(0f, -0.12f);
            at = spot + new Vector2(0f, -0.12f);
        }

        _flyer.points[0] = _flyer.position;
        Vector2 last = _flyer.points[_flyer.cutCount];
        Vector2 outward = ToIso(last - center);
        outward = 0.001f < outward.magnitude ? outward.normalized : Vector2.zero;
        _flyer.points[_flyer.cutCount + 1] = last + new Vector2(-outward.y * 4f - outward.x * 0.8f, (outward.x * 4f - outward.y * 0.8f) * 0.5f);

        _flyer.legCount = _flyer.cutCount + 1;
        for (int i = 0; i < _flyer.legCount; i++)
        {
            Vector2 way = ToIso(_flyer.points[i + 1] - _flyer.points[i]);
            float length = way.magnitude;
            bool bLast = i == _flyer.legCount - 1;
            _flyer.legLength[i] = true == bLast ? LastLegTime : LegTime * (0.75f + 0.25f * Mathf.Min(1.6f, length / 4f));
            _flyer.legAxis[i] = 0.001f < length ? way / length : Vector2.right;
            float side = 0 != (_flyer.order + i) % 2 ? 1f : -1f;
            _flyer.legBend[i] = side * length * (true == bLast ? 0.3f : 0.2f) * Range(0.8f, 1.2f);
        }

        // 나무를 지나는 방향: 들어온 쪽과 나갈 쪽의 가운데
        _flyer.pointVelocities[0] = _flyer.velocity;
        _flyer.pointVelocities[_flyer.legCount] = Vector2.zero;
        for (int i = 1; i < _flyer.legCount; i++)
        {
            _flyer.pointVelocities[i] = ((_flyer.points[i] - _flyer.points[i - 1]) / _flyer.legLength[i - 1] * 0.75f
                                         + (_flyer.points[i + 1] - _flyer.points[i]) / _flyer.legLength[i] * 0.3f) * 0.55f;
        }

        float total = 0f;
        for (int i = 0; i < _flyer.legCount; i++)
        {
            _flyer.legStart[i] = total;
            total += _flyer.legLength[i];
            if (i < _flyer.cutCount) _flyer.cuts[i].time = total;
        }
        _flyer.routeLength = total;
        _flyer.routeTime = 0f;
        _flyer.passed = 0;
        _flyer.bRouted = true;
    }

    private static bool IsOnRoute(Flyer _flyer, TreeObj _tree)
    {
        for (int i = 0; i < _flyer.cutCount; i++)
        {
            if (_flyer.cuts[i].tree == _tree) return true;
        }
        return false;
    }

    private static Vector2 OnRoute(Flyer _flyer, float _time)
    {
        int leg = 0;
        for (int i = 1; i < _flyer.legCount; i++)
        {
            if (_time >= _flyer.legStart[i]) leg = i;
        }
        float length = _flyer.legLength[leg];
        float z = Mathf.Clamp01((_time - _flyer.legStart[leg]) / length);
        float k = z * z * z * (z * (z * 6f - 15f) + 10f);
        float sine = Mathf.Sin(Mathf.PI * k);
        float bend = _flyer.legBend[leg] * sine * sine;
        Vector2 position = Curve(_flyer.points[leg], _flyer.pointVelocities[leg], _flyer.points[leg + 1], _flyer.pointVelocities[leg + 1], k, length);
        return position + new Vector2(-_flyer.legAxis[leg].y * bend, _flyer.legAxis[leg].x * bend * 0.5f);
    }

    private static float SpinAt(float _z) => -10f - 128f * (_z + 0.3f * Mathf.Sin(Mathf.PI * _z) / Mathf.PI * 2f);

    private void Flurry(Flyer _flyer, float _dt)
    {
        float before = _flyer.routeTime;
        float now = Mathf.Min(_flyer.routeLength, before + _dt);
        _flyer.routeTime = now;
        Vector2 position = OnRoute(_flyer, now);
        Vector2 moved = position - _flyer.position;
        _flyer.velocity = moved / _dt;
        _flyer.trailLife = 0.075f;
        _flyer.trailWidth = 1.4f;

        int cutting = -1;
        for (int i = 0; i < _flyer.cutCount; i++)
        {
            ref Cut cut = ref _flyer.cuts[i];
            if (CutWindow > Mathf.Abs(now - cut.time)) cutting = i;
            if (now < cut.time - CutWindow || before > cut.time + CutWindow) continue;

            if (false == cut.bStarted)
            {
                Vector2 way = ToIso(OnRoute(_flyer, cut.time + 0.03f) - OnRoute(_flyer, cut.time - 0.03f));
                cut.bStarted = true;
                cut.heading = Angle(way);
                cut.drawn = cut.time - CutWindow;
                cut.spinStart = Range(-30f, 30f) + (0 != _flyer.passed % 2 ? 165f : 0f);
                cut.radius = Range(37f, 43f);
                cut.trail = null != vfx ? vfx.OpenTrail(CutTrailLife, 1.3f) : -1;
            }
            if (null == vfx) continue;

            VFX_NGPlusAxeDance.SpinPlane(cut.heading, out Vector2 e1, out Vector2 e2);
            float end = Mathf.Min(now, cut.time + CutWindow);
            while (cut.drawn < end)
            {
                cut.drawn = Mathf.Min(end, cut.drawn + CutStep);
                float z = (cut.drawn - cut.time) / CutWindow;
                Vector2 spot = OnRoute(_flyer, cut.drawn);
                Vector2 pivot = new Vector2(spot.x * Ppu, (spot.y + Hover + 0.25f) * Ppu - 1f);
                float a = (cut.spinStart + SpinAt(z)) * Mathf.Deg2Rad;
                float r = cut.radius * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Clamp01((z + 1.12f) / 2.24f))), 0.45f);
                Vector2 v = Mathf.Cos(a) * e1 + Mathf.Sin(a) * e2;
                vfx.AddTrailPoint(cut.trail, now - cut.drawn, pivot + v * r, pivot + v * (r * 0.18f));
            }
        }

        _flyer.position = position;
        _flyer.lift += (0.25f - _flyer.lift) * Mathf.Min(1f, _dt * 14f);
        if (0 <= cutting)
        {
            ref Cut cut = ref _flyer.cuts[cutting];
            _flyer.bSpin = true;
            _flyer.trailLife = 0f;
            VFX_NGPlusAxeDance.SpinPose(cut.heading, cut.spinStart + SpinAt((now - cut.time) / CutWindow), out _flyer.spinHandle, out _flyer.spinEdge);
        }
        else
        {
            _flyer.bSpin = false;
            Turn(_flyer, ToIso(moved), _dt * 4f);
        }

        while (_flyer.passed < _flyer.cutCount && now >= _flyer.cuts[_flyer.passed].time)
        {
            Cut cut = _flyer.cuts[_flyer.passed++];
            if (false == IsPresent(cut.tree, cut.reuse)) continue;

            if (null != vfx)
            {
                vfx.Impact(cut.tree, cut.heading, 0.62f);
                vfx.HitFx(cut.tree, cut.heading, 1f);
            }
            ride.Jolt(cut.tree, new Vector2(Mathf.Cos(cut.heading * Mathf.Deg2Rad) * 4.5f, Mathf.Sin(cut.heading * Mathf.Deg2Rad) * 2f));
            if (1 == _flyer.passed) ShakePixels(1.2f, 0.1f);
            bool bSounded = false;
            BringUpTo(Find(cut.tree), 1, ref bSounded, true, 0f);
            if (false == Running) return;
        }

        if (0 == _flyer.cutCount || now >= _flyer.cuts[_flyer.cutCount - 1].time + CutWindow) Join(_flyer);
    }

    // // 휘어 날기

    // 차례를 기다리는 도끼는 멈추지 않고 휘어 난다
    private void Drift(Flyer _flyer, float _dt)
    {
        Steer(_flyer, _flyer.heading + (0 != _flyer.order % 2 ? 0.55f : -0.55f), 6.5f, _dt);
        _flyer.lift += (0.12f - _flyer.lift) * (1f - Mathf.Exp(-6f * _dt));
        _flyer.trailLife = 0.26f;
        _flyer.trailWidth = 1f;
        _flyer.bSpin = false;
    }

    // 가고 싶은 쪽(_heading, 라디안)으로 꺾는 속도를 조금씩 바꿔 가며 난다
    private void Steer(Flyer _flyer, float _heading, float _speed, float _dt)
    {
        float off = Mathf.DeltaAngle(_flyer.heading * Mathf.Rad2Deg, _heading * Mathf.Rad2Deg) * Mathf.Deg2Rad;
        float turn = Mathf.Clamp(off * SteerGain, -SteerTurn, SteerTurn);
        _flyer.turning += Mathf.Clamp(turn - _flyer.turning, -SteerAccel * _dt, SteerAccel * _dt);
        _flyer.cruise += (_speed - _flyer.cruise) * (1f - Mathf.Exp(-SteerSpeedBlend * _dt));
        _flyer.heading += _flyer.turning * _dt;
        Vector2 moved = FromIso(new Vector2(Mathf.Cos(_flyer.heading), Mathf.Sin(_flyer.heading)) * (_flyer.cruise * _dt));
        _flyer.position += moved;
        _flyer.velocity = moved / _dt;
        Turn(_flyer, ToIso(moved), _dt);
    }

    // // 회오리

    private float SpreadTime => true == bBig ? 0.95f : 0.7f;
    private float LiftTime => true == bBig ? 0.24f : 0.17f;
    private float SwingTime => true == bBig ? 0.55f : 0.28f;
    private float HomeTime => true == bBig ? 0.8f : 0.48f;
    private float HopPixels => true == bBig ? 24f : 13f;
    private float Power => true == bBig ? 1f : 0.5f;

    private float BandStart(int _band) => true == bBig ? (0 == _band ? 3.1f : 5.2f) : range * 0.5f;
    private float BandEnd(int _band) => true == bBig ? (0 == _band ? 7.7f : 12.7f) : range;

    private float BandRadius(int _band)
    {
        float v = 0f > whirlTime ? 0f : Mathf.Clamp01(whirlTime / SpreadTime);
        return Mathf.Lerp(BandStart(_band), BandEnd(_band), Mathf.Pow(v, 1.25f) * (1.25f - 0.25f * v));
    }

    // 도는 쪽. 둘째 무리는 반대로 돈다
    private static float Way(int _band) => 0 != _band ? -1f : 1f;

    // 두 무리가 안팎으로 자리를 바꾸는 흐름의 위상
    private float WeavePhase() => 1.1f + whirlTime * 4.6f + whirlTime * whirlTime * 2.2f;

    // 다 올라탄 뒤에는 두 무리가 서로를 가로지르며 안팎으로 오간다
    private float Weave(int _band)
    {
        if (0f > whirlTime) return 0f;
        float inner = BandRadius(0);
        float outer = BandRadius(1);
        float middle = true == bBig ? (inner + outer) * 0.5f : inner * 0.78f;
        float swing = true == bBig ? (outer - inner) * 0.5f + 0.6f : inner * 0.3f;
        float to = middle - swing * Mathf.Cos(WeavePhase() - 1.1f + (0 != _band ? Mathf.PI : 0f)) - BandRadius(_band);
        return Mathf.Lerp(0f, to, Smooth(Mathf.Clamp01(whirlTime / 0.2f)));
    }

    // 마지막 나무를 벤 도끼가 벤 기세 그대로 휘어 들어와 흐름에 올라탄다
    private void Join(Flyer _flyer)
    {
        Vector2 offset = ToIso(_flyer.position - center);
        float th = Angle(offset);
        float radius = offset.magnitude;
        int best = -1;
        float bestScore = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            if (true == slotTaken[i]) continue;
            float d = Mathf.DeltaAngle(th, bandAngle[slotBand[i]] + slotAngle[i]);
            float score = Mathf.Abs(d + 60f) + Mathf.Abs(radius - BandStart(slotBand[i])) * 6f;
            if (bestScore <= score) continue;
            bestScore = score;
            best = i;
        }
        slotTaken[best] = true;

        _flyer.bJoined = true;
        _flyer.bSpin = false;
        _flyer.band = slotBand[best];
        _flyer.slot = slotAngle[best];
        _flyer.joinTime = 0f;
        _flyer.joinFrom = offset;
        _flyer.joinVelocity = new Vector2(Mathf.Clamp(_flyer.velocity.x, -26f, 26f), Mathf.Clamp(_flyer.velocity.y * 2f, -26f, 26f));
        _flyer.joinRadius = radius;
        _flyer.joinTurn = Mathf.DeltaAngle(th, bandAngle[_flyer.band] + _flyer.slot);
        _flyer.joinLength = JoinTime + 0.3f * Mathf.Clamp01((_flyer.joinTurn + 20f) / 200f) * Mathf.Clamp01(radius / 9f);
        joined++;
    }

    private void Emit(Flyer _flyer, float _count)
    {
        if (null == vfx) return;
        Vector2 ground = center * Ppu;
        float way = Way(_flyer.band);
        for (int i = 0; i < _count; i++)
        {
            if (Value() >= _count - i) continue;
            float b = (_flyer.angle - way * Range(6f, 34f)) * Mathf.Deg2Rad;
            float z = _flyer.radius * Ppu + Range(-16f, 10f);
            float pick = Value();
            vfx.Vortex(ground.x + Mathf.Cos(b) * z, ground.y + Mathf.Sin(b) * z * 0.5f, (_flyer.lift + Hover) * Ppu + Range(-10f, 10f),
                way * Range(230f, 620f), Range(-10f, 60f), Range(-10f, 60f), Range(0.4f, 1.1f),
                pick < 0.42f ? VFX_NGPlusAxeDance.KindStreak : Value() < 0.45f ? VFX_NGPlusAxeDance.KindDiamond : Value() < 0.6f ? VFX_NGPlusAxeDance.KindCross : VFX_NGPlusAxeDance.KindDot,
                Range(1.1f, 2.7f), Value() < 0.55f ? 0 : 1);
        }
    }

    private void Storm(float _dt)
    {
        if (0f <= stopAt && time >= stopAt)
        {
            stopAt = -1f;
            host.Stop(true == bBig ? 0.1f : 0.055f);
        }
        TickSeams();

        float spread = SpreadTime;
        if (0f <= whirlTime) whirlTime += _dt;
        float q = 0f > whirlTime ? -1f : whirlTime - spread;
        float v = 0f > whirlTime ? 0f : Mathf.Clamp01(whirlTime / spread);

        if (0f > finishTime)
        {
            Whirl(_dt, q, v);
            Scatter(_dt, 0f > whirlTime ? 0f : Mathf.Clamp01(whirlTime / (spread + LiftTime)));
            if (0f <= whirlTime && 0.1f > q) Cross();
        }

        if (0f > q)
        {
            if (0 < joined && 0f > finishTime) Sweep(_dt);
        }
        else if (0f > finishTime)
        {
            Lift(q, _dt);
        }
        if (0f <= finishTime && true == Running) FinishingCuts(_dt);
    }

    private void Whirl(float _dt, float _q, float _v)
    {
        float speed = 0f > whirlTime ? 27f : Mathf.Lerp(29f, 72f, _v * _v * (0.4f + 0.6f * _v));
        float boost = 0f < _q ? 1.15f : 1f;
        for (int k = 0; k < 2; k++) bandAngle[k] += Way(k) * speed * boost / Mathf.Max(6f, BandRadius(k)) * Mathf.Rad2Deg * _dt;

        int full = 0;
        for (int i = 0; i < count; i++)
        {
            Flyer flyer = flyers[i];
            if (false == flyer.bJoined) continue;

            flyer.joinTime += _dt;
            float k = Mathf.Clamp01(flyer.joinTime / flyer.joinLength);
            float e = Smooth(k);
            float r = Mathf.Lerp(flyer.joinRadius, BandRadius(flyer.band) + Weave(flyer.band), e);
            float th = bandAngle[flyer.band] + flyer.slot - flyer.joinTurn * (1f - e);
            Vector2 p = Direction(th) * r;
            float w = Smooth(Mathf.Clamp01(flyer.joinTime / 0.24f));
            float z = (1f - Mathf.Exp(-5f * flyer.joinTime)) / 5f;
            flyer.angle = th;
            flyer.radius = r;
            flyer.ride = Smooth(Mathf.Clamp01((k - 0.15f) / 0.7f));
            if (0.6f < k) full++;
            flyer.trailLife = 0.35f < flyer.ride ? 0f : 0.05f;
            flyer.trailWidth = 1.5f;
            float lift = 0.05f + (0f < _q ? 0f : 0.36f * Mathf.Sin(_v * Mathf.PI)) + (0 != flyer.band ? 0f : 0.14f);
            Place(flyer, Vector2.Lerp(flyer.joinFrom + flyer.joinVelocity * z, p, w), _dt, Mathf.Lerp(flyer.lift, lift, Mathf.Min(1f, _dt * 9f)), 6f);

            if (0.95f < k && false == flyer.bArrived)
            {
                flyer.bArrived = true;
                arrived++;
                ShakePixels(1.4f + arrived * 0.12f, 0.09f);
                Emit(flyer, 12f);
            }
            if (0f > _q) Emit(flyer, 1.6f * flyer.ride * FxRate * _dt);
        }

        if (full == count && 0f > whirlTime)
        {
            whirlTime = 0f;
            ShakePixels(4.5f * Power, 0.22f);
        }
    }

    // 날 자리(픽셀)
    private static Vector2 BladeOf(Flyer _flyer)
    {
        int frame = Mathf.RoundToInt((90f - _flyer.facing) / 22.5f) & 15;
        return new Vector2(_flyer.position.x, _flyer.position.y + Hover + _flyer.lift) * Ppu + VFX_NGPlusAxeDance.BladeOffset(frame);
    }

    // 도는 도끼가 감아 치기를 하나씩 흩뿌린다. 도끼마다 순서·크기·간격이 다르다. _g는 회오리가 무르익은 정도
    private void Scatter(float _dt, float _g)
    {
        if (null == vfx) return;
        for (int i = 0; i < count; i++)
        {
            Flyer flyer = flyers[i];
            Vector2 blade = BladeOf(flyer);
            Vector2 moved = true == flyer.bBlade ? blade - flyer.blade : Vector2.zero;
            flyer.blade = blade;
            flyer.bBlade = true;
            if (false == flyer.bJoined || 0.12f > flyer.ride) continue;

            float vx = moved.x / _dt;
            float vy = moved.y * 2f / _dt;
            if (150f * 150f > vx * vx + vy * vy) continue;
            flyer.slashWait -= _dt;
            if (0f < flyer.slashWait) continue;

            int n = flyer.slashNo++;
            float way = Way(flyer.band);
            int shape = n % 2;
            int size = true == bBig ? BigOrbitSizes[(n + i * 3) % BigOrbitSizes.Length] : SmallOrbitSizes[(n + i) % SmallOrbitSizes.Length];
            float life = Mathf.Lerp(0.31f, 0.27f, _g) * SlashLife;
            flyer.slashWait = Mathf.Lerp(0.15f, 0.1f, _g) * 1.15f * OrbitGaps[(n + i) % OrbitGaps.Length];
            float a = 3f + (0 != n % 2 ? Mathf.PI : 0f) - way * 0.35f;
            float radius = VFX_NGPlusAxeDance.SlashRadius(shape, size) * 0.8f;
            vfx.PutSlash(shape, size, blade.x + Mathf.Cos(a) * radius, blade.y + Mathf.Sin(a) * radius * 0.5f, a, way,
                blade.y - flyer.position.y * Ppu, life, 0.065f, 0f, vx * 0.3f, vy * 0.15f);
        }
    }

    // 두 무리가 스치는 순간 불티가 튀고 화면이 짧게 흔들린다
    private void Cross()
    {
        int n = Mathf.FloorToInt((WeavePhase() - 1.1f) / Mathf.PI + 0.5f);
        if (n == crossings) return;
        crossings = n;
        ShakePixels(3.4f * Power, 0.12f);
        if (null == vfx) return;

        for (int i = 0; i < count; i++)
        {
            Flyer flyer = flyers[i];
            if (false == flyer.bJoined) continue;
            Vector2 blade = BladeOf(flyer);
            if (0 == flyer.band) vfx.AddFlash(blade.x, blade.y, 5f, 0.05f);
            for (int k = 0; k < 6; k++)
            {
                float a = Range(0f, 2f * Mathf.PI);
                vfx.Spark(blade.x, blade.y, Mathf.Cos(a) * Range(80f, 240f), Mathf.Sin(a) * Range(60f, 150f), Range(0.25f, 0.5f),
                    0 != k % 3 ? VFX_NGPlusAxeDance.KindStreak : VFX_NGPlusAxeDance.KindDiamond, Range(1.6f, 3f), random.Next(3), 0f, -430f, 3f);
            }
        }
    }

    // 퍼지는 회오리가 안쪽 나무를 휘게 하고, 도끼가 지나는 나무를 벤다
    private void Sweep(float _dt)
    {
        float reach = 0f > whirlTime ? BandStart(1) * Mathf.Clamp01(joined / (float)count * 1.4f) : BandRadius(1) + 1f;
        float power = Mathf.Clamp01(joined / (float)count);
        for (int t = 0; t < nearTrees.Count && true == Running; t++)
        {
            TreeObj tree = nearTrees[t];
            if (false == host.CanHit(tree) || false == InRange(tree)) continue;

            Vector2 position = tree.transform.position;
            Vector2 offset = ToIso(position - center);
            float d = offset.magnitude;
            if (d < reach && 0.001f < d)
            {
                ride.Push(tree, -offset.y / d * 1500f * power * (0.65f + 0.5f * Mathf.Sin(time * 17f + position.x * 2f)) * _dt);
            }

            for (int i = 0; i < count && true == Running; i++)
            {
                Flyer flyer = flyers[i];
                if (false == flyer.bJoined || 0.7f >= flyer.ride) continue;
                if (1.4f * 1.4f <= ToIso(position - flyer.position).sqrMagnitude) continue;

                int index = Find(tree);
                if (0 > index) break;
                Target target = targets[index];
                if (time - target.whirlTime <= (0f > whirlTime ? 0.6f : 0.4f)) continue;
                bool bFirst = 0f > target.whirlTime;
                target.whirlTime = time;
                targets[index] = target;
                WhirlHit(tree, flyer, index, bFirst);
                // 이 베기에 쓰러진 나무는 다른 도끼가 다시 베지 않는다
                if (false == Running || false == IsPresent(target.tree, target.reuse)) break;
            }
        }
    }

    private void WhirlHit(TreeObj _tree, Flyer _flyer, int _target, bool _bFirst)
    {
        Vector2 p = Direction(_flyer.angle) * Way(_flyer.band);
        float g = Angle(new Vector2(-p.y, p.x));
        ride.Jolt(_tree, new Vector2(-p.y * WhirlJolt, 0f));
        ride.Push(_tree, -p.y * 260f);
        ride.SetSpeed(_tree, 170f);
        float power = 0f > whirlTime ? 0.8f : 0.95f;
        ride.Hop(_tree, 125f * power);
        if (null != vfx)
        {
            Vector2 ground = (Vector2)_tree.transform.position * Ppu;
            float x = ground.x;
            float y = ground.y + 21f + ride.HeightOf(_tree);
            int n = strikes++;
            Cleave(_tree, x, y, g * Mathf.Deg2Rad + Range(-0.5f, 0.5f), 0 != n % 2 ? 1f : -1f, n, 1, power * 0.95f, 0.26f, 0.055f, true);
            vfx.AddFlash(x, y, 4.5f * power, 0.05f);
            vfx.Drops(x, ground.y + 8f, 4, 110f, 180f, ground.y);
            for (int i = 0; i < 5; i++)
            {
                vfx.Vortex(x + Range(-12f, 12f), ground.y + Range(-3f, 3f), Range(16f, 46f), Range(220f, 460f), Range(-20f, 50f), Range(10f, 90f), Range(0.5f, 1.1f),
                    0 != i % 3 ? VFX_NGPlusAxeDance.KindDiamond : VFX_NGPlusAxeDance.KindCross, Range(1.2f, 2.7f), i % 2);
            }
        }
        if (0f <= whirlTime) ShakePixels(2.4f, 0.1f);

        // 씨앗+는 난무에서 벤 나무면 두 번째, 아니면 첫 번째. 나무+는 첫 번째만.
        int goal = true == bBig || 0 == targets[_target].hits ? 1 : 2;
        bool bSounded = time - whirlSoundAt < WhirlSoundGap;
        bool bBefore = bSounded;
        BringUpTo(_target, goal, ref bSounded, _bFirst, ShortFlash);
        if (bSounded != bBefore) whirlSoundAt = time;
    }

    // // 한 칼에 베기

    // 넓은 날이 지나가고, 한 박자 뒤 그 길대로 틈이 벌어지며 불똥이 벤 쪽으로 쏟아진다. _x,_y는 벤 자리(픽셀), _angle은 라디안.
    // _bFull이 아니면 날 한 장만 그린다.
    private void Cleave(TreeObj _tree, float _x, float _y, float _angle, float _side, int _n, int _size, float _power, float _life, float _seam, bool _bFull)
    {
        if (null == vfx) return;
        Vector2 ground = (Vector2)_tree.transform.position * Ppu;
        float angle = 0.25f < Mathf.Sin(_angle) && 0 != _n % 3 ? -_angle : _angle;
        int shear = CutShears[_n % CutShears.Length];
        int size = 0 != shear ? 1 : _size;
        vfx.PutSlash(VFX_NGPlusAxeDance.SlashFirstCutShape + _n % 2, size, _x, _y, angle, _side, _y - ground.y, _life * SlashLife, 0f, 0f, 0f, 0f, shear);
        if (false == _bFull) return;

        vfx.PutGap(1.2f < _power ? 2 : 0.8f < _power ? 1 : 0, _x, _y, -Mathf.PI * 0.5f - shear * SlashFlat / 0.86f, _side, _seam);
        if (SeamCapacity <= seams.Count) return;
        float sin = Mathf.Sin(angle);
        seams.Add(new Seam
        {
            tree = _tree, reuse = _tree.ReuseCount, time = time + _seam, x = _x, y = _y, ground = ground, power = _power,
            way = new Vector2(-_side * sin, _side * (Mathf.Cos(angle) * 0.5f + sin * SlashFlat * shear)),
        });
    }

    private void TickSeams()
    {
        for (int i = seams.Count - 1; 0 <= i; i--)
        {
            Seam seam = seams[i];
            if (time < seam.time) continue;
            seams[i] = seams[seams.Count - 1];
            seams.RemoveAt(seams.Count - 1);
            Burst(in seam);
        }
    }

    // 벌어진 틈에서 솟는 불길과 불똥
    private void Burst(in Seam _seam)
    {
        if (null == vfx) return;
        bool bPresent = IsPresent(_seam.tree, _seam.reuse);
        float power = _seam.power;
        float floor = _seam.ground.y;
        float root = floor - 2f + (true == bPresent ? ride.HeightOf(_seam.tree) : 0f);
        int gushes = 1f < power ? 3 : 1;
        for (int i = 0; i < gushes; i++)
        {
            vfx.AddGush(_seam.ground.x + (0 < i ? i * 18f - 27f : Range(-5f, 5f)), root + (0 < i ? 2f : 0f),
                (0 < i ? 22f : 34f) * power * Range(0.85f, 1.15f), 0 < i ? 3.6f : 5.4f, Range(0.26f, 0.36f));
        }
        vfx.Drops(_seam.x, _seam.y, 1f < power ? 6 : 3, 150f * power, 190f * power, floor);
        if (true == bPresent)
        {
            _seam.tree.treeVisualComponent.PlayTintFlash(Color.white, 0.035f);
            ride.SetPush(_seam.tree, (0f <= _seam.way.x ? 1f : -1f) * (200f + 120f * Mathf.Abs(_seam.way.x)) * power);
        }

        Vector2 way = _seam.way;
        int sparks = Mathf.RoundToInt(7f * power);
        for (int i = 0; i < sparks; i++)
        {
            float v = Range(120f, 360f) * power;
            float b = Range(-0.28f, 0.28f);
            vfx.Spray(_seam.x + way.x * Range(-14f, 20f), _seam.y + way.y * Range(-14f, 20f), (way.x + way.y * b) * v, (way.y - way.x * b) * v + Range(10f, 60f),
                Range(1.8f, 3.3f), floor + Range(-10f, 3f), 0 != i % 3 ? i % 2 : 0,
                0 != i % 3 ? VFX_NGPlusAxeDance.KindStreak : VFX_NGPlusAxeDance.KindDiamond, Range(0.3f, 0.6f), 2.6f);
        }
    }

    // // 떠오름 → 몰아 베기 → 땅에 박힘

    // 바람이 멎으며 나무가 도는 방향을 따라 차례로 떠오르고 불씨가 가운데로 빨려 든다
    private void Lift(float _q, float _dt)
    {
        if (false == bGathered)
        {
            Gather();
            cutBase = time + LiftTime - _q;
        }

        float lift = LiftTime;
        float k = Mathf.Clamp01(_q / lift);
        if (null != vfx)
        {
            vfx.VortexPull = -620f * Power * Mathf.Sin(k * Mathf.PI * 0.5f);
            vfx.VortexSpin = 1f + k * 0.9f;
        }
        for (int i = 0; i < finale.Count; i++)
        {
            Finale item = finale[i];
            Target target = targets[item.target];
            if (false == IsPresent(target.tree, target.reuse)) continue;
            float up = Mathf.Clamp01((_q - item.order * lift * 0.42f) / (lift * 0.58f));
            if (0f < up)
            {
                ride.SetSpeed(target.tree, 0f);
                ride.Hold(target.tree, HopPixels * (1f - (1f - up) * (1f - up) * (1f - up)));
            }
            if (null == vfx || 0.4f * FxRate * _dt <= Value()) continue;
            Vector2 ground = (Vector2)target.tree.transform.position * Ppu;
            vfx.Vortex(ground.x + Range(-10f, 10f), ground.y + Range(-3f, 3f), Range(0f, 14f), Range(60f, 160f), 0f, Range(60f, 150f), Range(0.22f, 0.45f),
                Value() < 0.5f ? VFX_NGPlusAxeDance.KindDot : VFX_NGPlusAxeDance.KindCross, Range(1f, 2.2f), 0);
        }
        Launch(time - cutBase);
        if (_q < lift) return;

        // 다 떠오르면 멈추지 않고 곧바로 벤다
        finishTime = time;
        ShakePixels(4f * Power, 0.3f);
        if (null != vfx)
        {
            vfx.VortexPull = 760f * Power;
            vfx.VortexSpin = true == bBig ? 1.6f : 1.2f;
        }
        for (int i = 0; i < count; i++)
        {
            flyers[i].swingAngle = flyers[i].angle;
            flyers[i].swingRadius = flyers[i].radius;
        }
    }

    // 떠오르기 시작하는 순간 범위 안에 있는 나무를 모아, 나무마다 베이는 때·횟수·방향을 정한다. 첫 베기가 이른 순서로 놓는다.
    private void Gather()
    {
        bGathered = true;
        finale.Clear();
        CollectNear();
        for (int i = 0; i < nearTrees.Count; i++)
        {
            TreeObj tree = nearTrees[i];
            int index = Find(tree);
            if (0 > index) continue;

            Finale item = Plan((Vector2)tree.transform.position - center);
            item.target = index;
            int at = finale.Count;
            finale.Add(default);
            while (0 < at && finale[at - 1].cut0 > item.cut0)
            {
                finale[at] = finale[at - 1];
                at--;
            }
            finale[at] = item;
        }

        // 많으면 고르게 뽑은 나무만 겹 베기를 모두 그린다. 피해는 모두 같다.
        int total = finale.Count;
        for (int i = 0; i < total; i++)
        {
            Finale item = finale[i];
            item.bFull = FullCutLimit >= total || (i + 1) * FullCutLimit / total != i * FullCutLimit / total;
            finale[i] = item;
        }
    }

    // 도는 방향으로 번지고, 마지막 큰 한 번도 물결처럼 지나간다
    private Finale Plan(Vector2 _offset)
    {
        Vector2 iso = ToIso(_offset);
        float far = Mathf.Clamp01(iso.magnitude / (true == bBig ? 13f : 7f));
        float turn = Mathf.Repeat(Angle(iso) - bandAngle[0], 360f) / 360f;
        Finale item = default;
        item.order = 0.62f * turn + 0.38f * far;
        item.strikeTime = (true == bBig ? 0.42f : 0.19f) + (true == bBig ? 0.17f : 0.07f) * (0.75f * far + 0.25f * turn) + Range(-0.012f, 0.012f);
        float at = (true == bBig ? 0.24f : 0.09f) * item.order + Range(0f, 0.025f);
        int cuts = true == bBig ? 2 + (Value() < 0.45f ? 1 : 0) : 1 + (Value() < 0.4f ? 1 : 0);
        while (item.cutCount < cuts && at < item.strikeTime - 0.055f)
        {
            if (0 == item.cutCount) item.cut0 = at;
            else if (1 == item.cutCount) item.cut1 = at;
            else item.cut2 = at;
            item.cutCount++;
            at += Range(0.06f, 0.11f);
        }
        item.landTime = item.strikeTime + (true == bBig ? 0.13f : 0.09f) + Range(0f, 0.03f);
        item.variant = random.Next(100);
        item.angle = Range(0f, 2f * Mathf.PI);
        return item;
    }

    // 도끼에서 나무로 날아가는 참격. 닿는 순간이 첫 베기다. _since는 몰아 베기가 시작되는 때부터 잰 시간
    private void Launch(float _since)
    {
        if (null == vfx) return;
        for (int i = 0; i < finale.Count; i++)
        {
            Finale item = finale[i];
            if (true == item.bLaunched || false == item.bFull || _since < item.cut0 - FlightLead) continue;
            item.bLaunched = true;
            finale[i] = item;
            Target target = targets[item.target];
            if (false == IsPresent(target.tree, target.reuse)) continue;

            Vector2 to = (Vector2)target.tree.transform.position * Ppu;
            to.y += 30f;
            Flyer from = null;
            Vector2 blade = Vector2.zero;
            float best = float.MaxValue;
            for (int k = 0; k < count; k++)
            {
                Flyer flyer = flyers[k];
                if (false == flyer.bJoined) continue;
                Vector2 at = BladeOf(flyer);
                float score = ToIso(at - to).magnitude + flyer.thrown * 45f;
                if (best <= score) continue;
                best = score;
                from = flyer;
                blade = at;
            }
            if (null == from) continue;

            from.thrown++;
            float way = 0 != item.variant % 2 ? 1f : -1f;
            float angle = Mathf.Atan2((to.y - blade.y) * 2f, to.x - blade.x) + way * Mathf.PI * 0.5f;
            vfx.FlySlash(blade.x, blade.y, target.tree, angle, way, Mathf.Max(0.05f, item.cut0 - _since));
        }
    }

    private void FinishingCuts(float _dt)
    {
        float since = time - finishTime;
        if (null != vfx)
        {
            vfx.VortexPull *= Mathf.Exp(-5f * _dt);
            vfx.VortexSpin = 1f + (vfx.VortexSpin - 1f) * Mathf.Exp(-4f * _dt);
        }
        Launch(time - cutBase);
        if ((true == bBig ? 0.13f : 0.07f) > since) Scatter(_dt, 1f);

        // 나무마다 제 차례에 벤다: 작은 베기 → 큰 베기 → 땅에 박힘
        for (int i = 0; i < finale.Count; i++)
        {
            Finale item = finale[i];
            if (true == item.bLanded) continue;
            Target target = targets[item.target];
            if (true == IsPresent(target.tree, target.reuse))
            {
                if (false == item.bStruck) ride.Hold(target.tree, HopPixels);
                else ride.SetSpeed(target.tree, 0f);
            }

            while (item.next < item.cutCount && since >= (0 == item.next ? item.cut0 : 1 == item.next ? item.cut1 : item.cut2))
            {
                int n = item.next++;
                finale[i] = item;
                SmallCut(in item, n);
                if (false == Running) return;
            }
            if (false == item.bStruck && since >= item.strikeTime)
            {
                item.bStruck = true;
                finale[i] = item;
                BigCut(in item);
                if (false == Running) return;
            }
            if (since >= item.landTime)
            {
                item.bLanded = true;
                finale[i] = item;
                Thud(in item);
            }
        }

        Fall(since);
        if (false == Running) return;

        // 도끼는 마지막으로 한 번 더 크게 휘돌고 흩어진다
        if (since < HomeTime)
        {
            float u = Mathf.Clamp01(since / (SwingTime * 0.9f));
            float e = 1f - (1f - u) * (1f - u) * (1f - u);
            for (int i = 0; i < count; i++)
            {
                Flyer flyer = flyers[i];
                float a = flyer.swingAngle + Way(flyer.band) * (e * (0 != flyer.band ? 62f : 96f) + since * 30f);
                float r = flyer.swingRadius * (1f + e * 0.05f);
                flyer.angle = a;
                flyer.radius = r;
                flyer.trailLife = 0f;
                Place(flyer, Direction(a) * r, _dt, 0.05f, 6f);
                if (since < WhipTime) Emit(flyer, 2.2f * FxRate * _dt);
            }
        }
        else
        {
            if (null != vfx) vfx.VortexSpin = 1f;
            GoHome(since - HomeTime, _dt);
        }
    }

    // 작은 베기: 한 타씩 준다. 큰 베기 몫은 남긴다
    private void SmallCut(in Finale _finale, int _n)
    {
        Target target = targets[_finale.target];
        if (false == IsPresent(target.tree, target.reuse)) return;

        float x = target.tree.transform.position.x * Ppu;
        float y = target.tree.transform.position.y * Ppu + 21f + ride.HeightOf(target.tree) + Range(-5f, 5f);
        ride.Raise(target.tree, 2f);
        if (0 == _n) ride.Jolt(target.tree, new Vector2(CutJolt, 0f));
        if (true == _finale.bFull)
        {
            int n = _finale.variant + _n;
            Cleave(target.tree, x, y, _finale.angle + _n * 1.9f, 0 != n % 2 ? 1f : -1f, n, 0 < _n ? 1 : _finale.variant % 2, 0.85f, 0.22f, 0.04f, true);
        }
        CutHit(_finale.target, Mathf.Min(target.hits + 1, true == bBig ? MaxHits - 1 : MaxHits - 2));
    }

    // 큰 베기: 밀린 타를 함께 준다. 첫 번째에 화면이 흔들리고 순간 멈춘다
    private void BigCut(in Finale _finale)
    {
        Target target = targets[_finale.target];
        if (false == IsPresent(target.tree, target.reuse)) return;

        float x = target.tree.transform.position.x * Ppu;
        float y = target.tree.transform.position.y * Ppu + 21f + ride.HeightOf(target.tree);
        ride.Raise(target.tree, 5f);
        if (false == bStruck)
        {
            bStruck = true;
            ShakePixels(13f * Power, true == bBig ? 0.45f : 0.24f);
            if (true == bBig)
            {
                host.Kick(KickDistance, KickTime);
                if (null != vfx) vfx.VortexPull = 760f;
            }
            stopAt = time + (true == bBig ? 0.06f : 0.03f);
        }
        Cleave(target.tree, x, y, _finale.angle + 2.6f, 0 != _finale.variant % 2 ? 1f : -1f, _finale.variant + 3,
            true == bBig ? 2 : 1, true == bBig ? 1.35f : 1.1f, 0.32f, 0.06f, _finale.bFull);
        if (null != vfx && true == _finale.bFull) vfx.Glitter(x, y, true == bBig ? 6 : 4, 20f, 24f);
        CutHit(_finale.target, true == bBig ? MaxHits : MaxHits - 1);
    }

    // 몰아 베기의 한 타. 가까이 겹친 타격음은 하나만 낸다
    private void CutHit(int _target, int _goal)
    {
        bool bSounded = time - cutSoundAt < CutSoundGap;
        bool bBefore = bSounded;
        BringUpTo(_target, _goal, ref bSounded, true, ShortFlash, true);
        if (bSounded != bBefore) cutSoundAt = time;
    }

    private void Thud(in Finale _finale)
    {
        Target target = targets[_finale.target];
        if (false == IsPresent(target.tree, target.reuse)) return;

        ride.SetSpeed(target.tree, true == bBig ? -640f : -330f);
        if (null != vfx && true == _finale.bFull)
        {
            Vector2 ground = (Vector2)target.tree.transform.position * Ppu;
            float x = ground.x;
            float y = ground.y;
            if (false == bBig)
            {
                for (int i = 0; i < 3; i++)
                {
                    float z = (i - 1) * 8f + Range(-3f, 3f);
                    vfx.AddGush(x + z, y - 3f + Mathf.Abs(z) * 0.2f, (1 == i ? 27f : 0 == i ? 15f : 17f) * Range(0.85f, 1.15f), Range(3f, 4.6f), Range(0.16f, 0.26f));
                }
                vfx.Drops(x, y + 4f, 6, 150f, 190f, y);
                vfx.Blaze(x, y + 6f, 3, 170f, 4f, 45f);
                vfx.AddBurn(target.tree, 0.42f, 0.8f);
            }
            else
            {
                for (int i = 0; i < 5; i++)
                {
                    float z = (i - 2) * 7.5f + Range(-3f, 3f);
                    float height = 2 == i ? 50f : 1 == i ? 32f : 3 == i ? 34f : 0 == i ? 18f : 20f;
                    vfx.AddGush(x + z, y - 4f + Mathf.Abs(z) * 0.2f, height * Range(0.85f, 1.15f), Range(3.4f, 5.4f), Range(0.2f, 0.36f));
                }
                vfx.Drops(x, y + 4f, 12, 210f, 260f, y);
                vfx.Blaze(x, y + 6f, 7, 230f, 5f, 60f);
                vfx.Chips(x, y + 8f, 90f, 8, 230f, 3f, y);
                vfx.AddBurn(target.tree, 0.6f, 1f);
            }
        }
    }

    // 땅에 닿은 나무에 남은 타를 모두 준다. 미룬 나무는 이때 한꺼번에 쓰러진다.
    private void Fall(float _since)
    {
        int left = FallsPerFrame;
        for (int i = fallIndex; 0 < left && i < finale.Count; i++)
        {
            Finale item = finale[i];
            if (true == item.bFallen || false == item.bLanded || _since < item.landTime + FallDelay) continue;
            item.bFallen = true;
            finale[i] = item;
            if (MaxHits <= targets[item.target].hits || false == IsPresent(targets[item.target].tree, targets[item.target].reuse)) continue;

            left--;
            bool bSounded = time - cutSoundAt < CutSoundGap;
            bool bBefore = bSounded;
            BringUpTo(item.target, MaxHits, ref bSounded, false, ShortFlash);
            if (false == Running) return;
            if (bSounded != bBefore) cutSoundAt = time;
        }
        while (fallIndex < finale.Count && true == finale[fallIndex].bFallen) fallIndex++;
    }

    // 벤 기세 그대로 휘어 날며 기본 공격으로 돌아간다(멈추지 않는다)
    private void GoHome(float _time, float _dt)
    {
        if (false == bHome)
        {
            bHome = true;
            for (int i = 0; i < count; i++)
            {
                Flyer flyer = flyers[i];
                Vector2 velocity = ToIso(flyer.velocity);
                flyer.bSpin = false;
                flyer.heading = 0.5f < velocity.magnitude ? Mathf.Atan2(velocity.y, velocity.x) : flyer.facing * Mathf.Deg2Rad;
                flyer.cruise = Mathf.Clamp(velocity.magnitude, 7f, 12f);
                flyer.turning = 0f;
            }
        }

        for (int i = 0; i < count; i++)
        {
            Flyer flyer = flyers[i];
            Vector2 offset = ToIso(flyer.position - center);
            float side = 0 != flyer.order % 2 ? 1f : -1f;
            float target = 0.2f < (offset.magnitude - 3f) / 4f
                ? Mathf.Atan2(-offset.y, -offset.x) + side * 0.7f
                : flyer.heading + side * 0.5f;
            Steer(flyer, target, 7f, _dt);
            flyer.lift += (0.1f - flyer.lift) * (1f - Mathf.Exp(-6f * _dt));
            flyer.trailLife = 0.3f;
            flyer.trailWidth = 1f;
        }

        // 미룬 타를 다 주기 전에는 끝내지 않는다
        if (0.64f >= _time || fallIndex < finale.Count) return;
        Running = false;
        for (int i = 0; i < count; i++) flyers[i].trailLife = 0f;
    }

    // // 대상

    private void CollectNear()
    {
        host.CollectTrees(center, true == bBig ? halfExtents : FromIso(new Vector2(range, range)), nearTrees);
        if (true == bBig) return;
        for (int i = nearTrees.Count - 1; 0 <= i; i--)
        {
            if (true == InRange(nearTrees[i])) continue;
            nearTrees[i] = nearTrees[nearTrees.Count - 1];
            nearTrees.RemoveAt(nearTrees.Count - 1);
        }
    }

    private bool InRange(TreeObj _tree)
    {
        Vector2 offset = (Vector2)_tree.transform.position - center;
        if (true == bBig) return Mathf.Abs(offset.x) <= halfExtents.x && Mathf.Abs(offset.y) <= halfExtents.y;
        return ToIso(offset).sqrMagnitude <= range * range;
    }

    // 나무의 장부 번호. 처음이면 더한다. 자리가 없으면 -1.
    private int Find(TreeObj _tree)
    {
        if (targetIndices.TryGetValue(_tree, out int index))
        {
            if (targets[index].reuse == _tree.ReuseCount) return index;
            // 쓰러진 자리의 나무가 다시 쓰이면 새 장부를 준다
            targetIndices.Remove(_tree);
        }
        if (TargetCapacity <= targets.Count) return -1;
        targetIndices.Add(_tree, targets.Count);
        targets.Add(new Target { tree = _tree, reuse = _tree.ReuseCount, guardLoss = -1f, whirlTime = -9f });
        return targets.Count - 1;
    }

    private int Routed(TreeObj _tree) => targetIndices.TryGetValue(_tree, out int index) && targets[index].reuse == _tree.ReuseCount ? targets[index].routed : 0;

    // 나무가 _goal타를 채울 때까지 때린다. 한 박자에 타격음은 한 번만 낸다. 몰아 베는 동안(나무가 떠 있는 동안)에는 쓰러질 타를 미루고 타격음만 낸다.
    // _bFlashWhenDone이면 때리지 않은 베기도 번쩍인다. _flash는 번쩍이는 시간(초)이고, 0이면 본편 번쩍임을 그대로 쓴다.
    private void BringUpTo(int _target, int _goal, ref bool _bSounded, bool _bFlashWhenDone, float _flash, bool _bDefer = false)
    {
        if (0 > _target) return;
        Target target = targets[_target];
        int goal = Mathf.Min(MaxHits, _goal);
        bool bHit = false;
        while (target.hits < goal && true == IsPresent(target.tree, target.reuse) && true == host.CanHit(target.tree))
        {
            if (true == _bDefer && true == WouldFall(target))
            {
                if (false == _bSounded) host.PlayHitSound(target.tree);
                _bSounded = true;
                break;
            }

            target.hits++;
            targets[_target] = target;
            bool bSound = false == _bSounded;
            _bSounded = true;
            bHit = true;
            bool bGuarded = IsGuarded(target.tree);
            float before = target.tree.health.GetCurrentHealth();
            host.HitTree(target.tree, target.reuse, bSound);
            // 벤 나무를 처리하는 도중 던전이 정리되면 장부가 비워진다
            if (false == Running) return;
            if (false == IsPresent(target.tree, target.reuse)) return;

            float lost = before - target.tree.health.GetCurrentHealth();
            if (true == bGuarded) target.guardLoss = Mathf.Max(target.guardLoss, Mathf.Max(0f, lost));
            else target.loss = Mathf.Max(target.loss, lost);
            targets[_target] = target;
        }

        if ((false == bHit && false == _bFlashWhenDone) || false == IsPresent(target.tree, target.reuse)) return;
        if (0f < _flash) target.tree.treeVisualComponent.PlayTintFlash(Color.white, _flash);
        else if (false == bHit) target.tree.treeVisualComponent.PlayHitFlash();
    }

    // 한 타 더 맞으면 쓰러질 나무인지. 배율은 나무가 정하므로 직전 타에 실제로 줄어든 체력으로 가늠하고, 아직 모르면 그렇다고 본다.
    // 배리어나 포자막이 남아 있으면 막이 있을 때 줄어든 체력으로 따로 가늠한다. 체력이 줄지 않았다면 다음 타에도 쓰러지지 않는다.
    private static bool WouldFall(in Target _target)
    {
        float health = _target.tree.health.GetCurrentHealth();
        if (true == IsGuarded(_target.tree)) return 0f > _target.guardLoss || health <= _target.guardLoss * LossMargin;
        return 0f >= _target.loss || health <= _target.loss * LossMargin;
    }

    private static bool IsGuarded(TreeObj _tree) => true == _tree.bBarrierActive || 0f < _tree.health.GetCurrentSP();

    private static bool IsPresent(TreeObj _tree, int _reuse) => null != _tree && _reuse == _tree.ReuseCount && false == _tree.bDead && true == _tree.gameObject.activeInHierarchy;

    // // 움직임과 계산

    private void Place(Flyer _flyer, Vector2 _iso, float _dt, float _lift, float _turnRate)
    {
        Vector2 position = center + FromIso(_iso);
        Vector2 moved = position - _flyer.position;
        _flyer.velocity = moved / _dt;
        _flyer.position = position;
        _flyer.lift = _lift;
        Turn(_flyer, ToIso(moved), _dt * _turnRate);
    }

    private static void Turn(Flyer _flyer, Vector2 _isoDirection, float _dt)
    {
        if (_isoDirection.sqrMagnitude < 0.0001f) return;
        _flyer.facing = Mathf.MoveTowardsAngle(_flyer.facing, Angle(_isoDirection), TurnSpeed * _dt);
    }

    private void ShakePixels(float _pixels, float _time) => host.Shake(_pixels * ShakePerPixel, _time);

    // 두 자리를 양 끝 속도에 맞춰 잇는 곡선
    private static Vector2 Curve(Vector2 _from, Vector2 _fromVelocity, Vector2 _to, Vector2 _toVelocity, float _u, float _duration)
    {
        float u2 = _u * _u;
        float u3 = u2 * _u;
        return _from * (2f * u3 - 3f * u2 + 1f) + _fromVelocity * ((u3 - 2f * u2 + _u) * _duration)
             + _to * (3f * u2 - 2f * u3) + _toVelocity * ((u3 - u2) * _duration);
    }

    private float Value() => (float)random.NextDouble();
    private float Range(float _min, float _max) => _min + (_max - _min) * (float)random.NextDouble();
    private static float Smooth(float _t) => _t * _t * (3f - 2f * _t);
    private static Vector2 ToIso(Vector2 _world) => new Vector2(_world.x, _world.y * 2f);
    private static Vector2 FromIso(Vector2 _iso) => new Vector2(_iso.x, _iso.y * 0.5f);
    private static float Angle(Vector2 _iso) => Mathf.Atan2(_iso.y, _iso.x) * Mathf.Rad2Deg;
    private static Vector2 Direction(float _degrees) => new Vector2(Mathf.Cos(_degrees * Mathf.Deg2Rad), Mathf.Sin(_degrees * Mathf.Deg2Rad));
}
