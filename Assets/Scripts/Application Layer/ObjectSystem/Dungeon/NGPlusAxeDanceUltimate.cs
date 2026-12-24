using System.Collections.Generic;
using UnityEngine;

/// <summary>도끼군무 액티브가 게임에 시키는 일. 판정과 카메라는 부르는 쪽이 맡는다.</summary>
public interface INGPlusAxeDanceHost
{
    IReadOnlyList<TreeObj> Trees { get; }
    bool CanHit(TreeObj _tree);
    void HitTree(TreeObj _tree, int _reuse, bool _bSound); // 한 타
    void PlayHitSound(TreeObj _tree); // 피해 없이 나무 타격음만
    void Shake(float _intensity, float _time);
    void Kick(float _distance, float _time);
    bool IsStopped { get; }     // 게임 전체가 순간 멈춘 동안
    void Stop(float _seconds);  // 게임 전체를 실제 시간으로 _seconds초 멈춘다
}

/// <summary>
/// [새 게임+ 전용] 도끼군무의 필살 일격. 한 자루씩 뛰쳐나가 난무하다가 그 기세로 불 회오리에 올라타고,
/// 회오리가 다 퍼지면 휩쓸린 나무가 떠오르고, 몰아 벤 뒤 나무가 땅에 박힌다. 씨앗+는 짧고 작게, 나무+는 화면 전체를 크게 벤다.
///
/// 나무마다 다섯 타를 정해진 박자에 나눠 준다. 덜 맞은 나무는 몰아 베기 첫 번째에서 밀린 타를 함께 받는다.
///   씨앗+: 난무(안 베이면 회오리) → 회오리 → 몰아 1 → 몰아 2 → 땅에 박힐 때
///   나무+: 난무·회오리 중 먼저 → 몰아 1 → 2 → 3 → 4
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

    // 난무
    private const float FirstDeparture = 0.05f;
    private const float LegTime = 0.25f;
    private const float LastLegTime = 0.32f;
    private const float CutWindow = 0.08f;       // 나무를 지나는 앞뒤로 구르며 베는 시간
    private const float CutStep = 0.0025f;
    private const float CutTrailLife = 0.125f;

    // 회오리 → 떠오름 → 몰아 베기
    private const float JoinTime = 0.52f;
    private const float WhipTime = 0.2f;         // 마지막으로 휘돌며 불씨를 뿌리는 시간
    private const float ShakePerPixel = 0.22f;   // 시안의 흔들림 픽셀 → 카메라 흔들림 세기
    private const float KickDistance = 0.28f;
    private const float KickTime = 0.4f;
    private const float WhirlSoundGap = 0.2f;
    private const float CutDelayPerDistance = 0.003f;
    private const float ThudDelayPerDistance = 0.0025f;
    private const float FallDelay = 0.04f;       // 내리꽂힌 나무가 땅에 닿기까지. 미룬 타는 이때 들어간다
    private const int FallsPerFrame = 8;         // 한 프레임에 미룬 타를 받는 나무 수(한꺼번에 쓰러지는 비용을 나눈다)
    private const float LossMargin = 1.25f;      // 직전 타의 감소량으로 쓰러질지 가늠할 때의 여유(도중에 과열이 오를 수 있다)
    private const float ShortFlash = 0.05f;      // 회오리와 몰아 베기의 번쩍임. 본편(0.15초)은 베는 간격보다 길어 나무가 내내 하얗게 덮인다
    private const float WhirlJolt = 4f;          // 베이며 밀리는 거리(px). 도끼가 지나는 방향으로 민다
    private const float CutJolt = 2f;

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

        // 돌아가기
        internal Vector2 from;
        internal Vector2 fromVelocity;
        internal Vector2 home;
        internal float fromLift;
        internal float homeTime;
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

    private struct Finale
    {
        public int target;
        public float distance;
        public bool bFull;          // 겹 베기를 모두 그린다. 아니면 섬광과 베기 하나만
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
    // 시작할 때 범위 안에 있던 나무. 숲 전체를 매 프레임 훑지 않으려고 추려 둔다(마무리 대상은 떠오르는 순간 다시 모은다)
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
    private int joined;
    private int arrived;
    private int beats;
    private int cutIndex;
    private int thudIndex;
    private int fallIndex;
    private bool bGathered;
    private bool bHeld;
    private bool bThud;
    private bool bHome;
    private bool bCutSounded;
    private bool bFallSounded;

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
        joined = arrived = beats = cutIndex = thudIndex = fallIndex = 0;
        bGathered = bHeld = bThud = bHome = bCutSounded = bFallSounded = false;
        targets.Clear();
        targetIndices.Clear();
        finale.Clear();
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
                float e = Mathf.Exp(-7f * _dt);
                flyer.velocity *= e;
                flyer.position += flyer.velocity * _dt;
                flyer.trailLife = 0.12f;
                flyer.trailWidth = 1f;
                flyer.bSpin = false;
                continue;
            }
            if (false == flyer.bRouted) Route(flyer);
            Flurry(flyer, _dt);
        }
        if (true == Running) Storm(_dt);
    }

    /// <summary>이번 프레임의 회오리 띠를 그린다. 멈춘 프레임에도 부른다.</summary>
    public void Paint()
    {
        if (false == Running || null == vfx || true == bHome) return;

        float q = 0f > whirlTime ? -1f : whirlTime - SpreadTime;
        float since = 0f <= finishTime ? time - finishTime : -1f;
        float thin = 0f <= since ? Mathf.Clamp01((since - (ThudTime - 0.12f)) / 0.2f) : 0f < q ? Mathf.Clamp01(q / LiftTime) * 0.6f : 0f;
        if (1f <= thin) return;

        Vector2 ground = center * Ppu;
        float most = 360f / (true == bBig ? 5 : count) * 0.74f;
        float wide = 0f <= since ? 1.3f : 1f;
        for (int i = 0; i < count; i++)
        {
            Flyer flyer = flyers[i];
            if (false == flyer.bJoined || 0f >= flyer.ride) continue;

            float height = (flyer.lift + Hover) * Ppu;
            float r = flyer.radius * Ppu + 13f;
            float arc = Mathf.Min(most, (0 != flyer.band ? 112f : 92f) * wide / r * Mathf.Rad2Deg) * flyer.ride;
            float thickness = Mathf.Lerp(15f, 25f, Mathf.Clamp01(r / 200f)) * (true == bBig ? 1f : 0.74f) * flyer.ride * (0f <= since ? 1.2f : 1f);
            vfx.AddSweep(ground.x, ground.y + height, ground.y, r - thickness * 0.3f, flyer.angle - arc * 0.05f, arc * 0.8f, thickness * 0.95f, thin, time * 9f + 3f, flyer.seed + 7, 0.38f, 0.45f);
            vfx.AddSweep(ground.x, ground.y + height, ground.y, r, flyer.angle + 3f, arc, thickness, thin, time * 11f, flyer.seed, 0f, 0.36f);
        }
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

    // // 회오리

    private float SpreadTime => true == bBig ? 0.95f : 0.7f;
    private float LiftTime => true == bBig ? 0.24f : 0.17f;
    private float ThudTime => true == bBig ? 0.45f : 0.3f;
    private float HomeTime => true == bBig ? 0.68f : 0.46f;
    private float HopPixels => true == bBig ? 24f : 13f;
    private float Power => true == bBig ? 1f : 0.5f;

    private float BandStart(int _band) => true == bBig ? (0 == _band ? 3.1f : 5.2f) : range * 0.5f;
    private float BandEnd(int _band) => true == bBig ? (0 == _band ? 7.7f : 12.7f) : range;

    private float BandRadius(int _band)
    {
        float v = 0f > whirlTime ? 0f : Mathf.Clamp01(whirlTime / SpreadTime);
        return Mathf.Lerp(BandStart(_band), BandEnd(_band), Mathf.Pow(v, 1.25f) * (1.25f - 0.25f * v));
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
        for (int i = 0; i < _count; i++)
        {
            if (Value() >= _count - i) continue;
            float b = (_flyer.angle - Range(6f, 34f)) * Mathf.Deg2Rad;
            float z = _flyer.radius * Ppu + Range(-16f, 10f);
            float pick = Value();
            vfx.Vortex(ground.x + Mathf.Cos(b) * z, ground.y + Mathf.Sin(b) * z * 0.5f, (_flyer.lift + Hover) * Ppu + Range(-10f, 10f),
                Range(230f, 620f), Range(-10f, 60f), Range(-10f, 60f), Range(0.4f, 1.1f),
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

        float spread = SpreadTime;
        if (0f <= whirlTime) whirlTime += _dt;
        float q = 0f > whirlTime ? -1f : whirlTime - spread;
        float v = 0f > whirlTime ? 0f : Mathf.Clamp01(whirlTime / spread);

        if (0f > finishTime) Whirl(_dt, q, v);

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
        float speed = 0f > whirlTime ? 31f : Mathf.Lerp(33f, 56f, _v);
        float slow = 0f < _q ? Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(_q / LiftTime)) : 1f;
        for (int k = 0; k < 2; k++) bandAngle[k] += speed * slow / BandRadius(k) * Mathf.Rad2Deg * _dt;

        int full = 0;
        for (int i = 0; i < count; i++)
        {
            Flyer flyer = flyers[i];
            if (false == flyer.bJoined) continue;

            flyer.joinTime += _dt;
            float k = Mathf.Clamp01(flyer.joinTime / flyer.joinLength);
            float e = Smooth(k);
            float r = Mathf.Lerp(flyer.joinRadius, BandRadius(flyer.band), e);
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

    // 퍼지는 회오리가 안쪽 나무를 휘게 하고, 도끼가 지나는 나무를 벤다
    private void Sweep(float _dt)
    {
        float reach = 0f > whirlTime ? BandStart(1) * Mathf.Clamp01(joined / (float)count * 1.4f) : BandRadius(1) + 1f;
        float power = Mathf.Clamp01(joined / (float)count);
        for (int t = 0; t < nearTrees.Count && true == Running; t++)
        {
            TreeObj tree = nearTrees[t];
            if (false == host.CanHit(tree) || false == InRange(tree)) continue;

            Vector2 offset = ToIso((Vector2)tree.transform.position - center);
            float d = offset.magnitude;
            if (d < reach && 0.001f < d)
            {
                ride.Push(tree, -offset.y / d * 1500f * power * (0.65f + 0.5f * Mathf.Sin(time * 17f + tree.transform.position.x * 2f)) * _dt);
            }

            for (int i = 0; i < count && true == Running; i++)
            {
                Flyer flyer = flyers[i];
                if (false == flyer.bJoined || 0.7f >= flyer.ride) continue;
                if (1.4f <= ToIso((Vector2)tree.transform.position - flyer.position).magnitude) continue;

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
        Vector2 p = Direction(_flyer.angle);
        float g = Angle(new Vector2(-p.y, p.x));
        ride.Jolt(_tree, new Vector2(-p.y * WhirlJolt, 0f));
        ride.Push(_tree, -p.y * 260f);
        ride.SetSpeed(_tree, 170f);
        if (null != vfx)
        {
            Vector2 ground = (Vector2)_tree.transform.position * Ppu;
            float x = ground.x;
            float y = ground.y;
            vfx.Roll(x, y + 20f, g, 30f, 19f, 0.26f, 200f, 240f);
            vfx.HitFx(_tree, g, 0f > whirlTime ? 0.8f : 0.95f);
            vfx.Blaze(x, y + 16f, 4, 230f, 4.2f, 50f, true, g);
            vfx.Drops(x, y + 8f, 6, 110f, 180f, y);
            for (int i = 0; i < 9; i++)
            {
                vfx.Vortex(x + Range(-12f, 12f), y + Range(-3f, 3f), Range(16f, 46f), Range(220f, 460f), Range(-20f, 50f), Range(10f, 90f), Range(0.5f, 1.1f),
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

    // // 떠오름 → 몰아 베기 → 땅에 박힘

    // 바람이 멎으며 나무가 다 같이 떠오르고 불씨가 가운데로 빨려 든다
    private void Lift(float _q, float _dt)
    {
        if (false == bGathered) Gather();

        float k = Mathf.Clamp01(_q / LiftTime);
        float rise = 1f - (1f - k) * (1f - k) * (1f - k);
        if (null != vfx)
        {
            vfx.VortexPull = -620f * Power * Mathf.Sin(k * Mathf.PI * 0.5f);
            vfx.VortexSpin = 1f + k * 0.9f;
        }
        for (int i = 0; i < finale.Count; i++)
        {
            Target target = targets[finale[i].target];
            if (false == IsPresent(target.tree, target.reuse)) continue;
            ride.SetSpeed(target.tree, 0f);
            ride.Hold(target.tree, HopPixels * rise);
            if (null == vfx || 0.4f * FxRate * _dt <= Value()) continue;
            Vector2 ground = (Vector2)target.tree.transform.position * Ppu;
            vfx.Vortex(ground.x + Range(-10f, 10f), ground.y + Range(-3f, 3f), Range(0f, 14f), Range(60f, 160f), 0f, Range(60f, 150f), Range(0.22f, 0.45f),
                Value() < 0.5f ? VFX_NGPlusAxeDance.KindDot : VFX_NGPlusAxeDance.KindCross, Range(1f, 2.2f), 0);
        }
        if (_q < LiftTime) return;

        // 다 떠오르면 한 번 멈췄다가 벤다
        if (false == bHeld)
        {
            bHeld = true;
            host.Stop(true == bBig ? 0.075f : 0.04f);
            return;
        }

        finishTime = time;
        stopAt = time + 0.07f;
        ShakePixels(11f * Power, 0.5f);
        if (true == bBig) host.Kick(KickDistance, KickTime);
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

    // 떠오르기 시작하는 순간 범위 안에 있는 나무를 가까운 순서로 모은다
    private void Gather()
    {
        bGathered = true;
        finale.Clear();
        IReadOnlyList<TreeObj> trees = host.Trees;
        for (int i = 0; i < trees.Count; i++)
        {
            TreeObj tree = trees[i];
            if (false == host.CanHit(tree) || false == InRange(tree)) continue;
            int index = Find(tree);
            if (0 > index) continue;

            float distance = ToIso((Vector2)tree.transform.position - center).magnitude;
            int at = finale.Count;
            finale.Add(default);
            while (0 < at && finale[at - 1].distance > distance)
            {
                finale[at] = finale[at - 1];
                at--;
            }
            finale[at] = new Finale { target = index, distance = distance };
        }

        // 많으면 가까운 순서에서 고르게 뽑은 나무만 겹 베기를 모두 그린다. 피해는 모두 같다.
        int total = finale.Count;
        for (int i = 0; i < total; i++)
        {
            Finale item = finale[i];
            item.bFull = FullCutLimit >= total || (i + 1) * FullCutLimit / total != i * FullCutLimit / total;
            finale[i] = item;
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

        if (since < ThudTime)
        {
            for (int i = 0; i < finale.Count; i++)
            {
                Target target = targets[finale[i].target];
                if (true == IsPresent(target.tree, target.reuse)) ride.Hold(target.tree, HopPixels);
            }
        }

        // 첫 번째: 가까운 나무부터 촥 벤다
        while (cutIndex < finale.Count && since >= finale[cutIndex].distance * CutDelayPerDistance)
        {
            FirstCut(finale[cutIndex++]);
            if (false == Running) return;
        }

        if (false == bBig)
        {
            if (0.11f <= since && 0 == beats) SeedSecondCut();
        }
        else
        {
            while (3 > beats && since >= (0 == beats ? 0.085f : 1 == beats ? 0.165f : 0.27f))
            {
                BigCut(beats++);
                if (false == Running) return;
            }
        }
        if (false == Running) return;

        // 쿵: 떠 있던 나무가 땅에 박히며 뿌리에서 불길이 솟는다
        if (since >= ThudTime)
        {
            if (false == bThud)
            {
                bThud = true;
                ShakePixels(12f * Power, true == bBig ? 0.45f : 0.25f);
                if (true == bBig) host.Kick(KickDistance, KickTime);
            }
            while (thudIndex < finale.Count && since - ThudTime >= finale[thudIndex].distance * ThudDelayPerDistance)
            {
                Thud(finale[thudIndex++]);
            }
            Fall(since - ThudTime);
            if (false == Running) return;
        }

        // 도끼는 마지막으로 한 번 더 크게 휘돌고 흩어진다
        if (since < HomeTime)
        {
            float u = Mathf.Clamp01(since / (ThudTime * 0.9f));
            float e = 1f - (1f - u) * (1f - u) * (1f - u);
            for (int i = 0; i < count; i++)
            {
                Flyer flyer = flyers[i];
                float a = flyer.swingAngle + e * (0 != flyer.band ? 62f : 96f) + since * 30f;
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

    private void FirstCut(in Finale _finale)
    {
        Target target = targets[_finale.target];
        if (false == IsPresent(target.tree, target.reuse)) return;

        Vector2 spot = target.tree.transform.position;
        float g = Angle(ToIso(spot - center)) + 90f + Range(-12f, 12f);
        ride.Hold(target.tree, HopPixels);
        if (null != vfx)
        {
            float x = spot.x * Ppu;
            float y = spot.y * Ppu + 21f + ride.HeightOf(target.tree);
            vfx.AddFlash(x, y, 6f, 0.06f);
            vfx.Roll(x, y, g, 28f, 17f, 0.17f, Range(0f, 360f), 230f, 0f, Sign());
            if (true == _finale.bFull)
            {
                vfx.Blaze(x, y, 4, 220f, 4.4f, 40f, true, g);
                vfx.Chips(x, y, g, 6, 260f, 2.6f, spot.y * Ppu);
            }
        }
        ride.Jolt(target.tree, new Vector2(CutJolt, 0f));
        ride.Push(target.tree, Range(-220f, 220f));
        BringUpTo(_finale.target, true == bBig ? 2 : 3, ref bCutSounded, true, ShortFlash);
    }

    private void SeedSecondCut()
    {
        beats = 1;
        ShakePixels(5.5f, 0.24f);
        stopAt = time + 0.05f;
        bool bSounded = false;
        for (int i = 0; i < finale.Count; i++)
        {
            Target target = targets[finale[i].target];
            if (false == IsPresent(target.tree, target.reuse)) continue;

            Vector2 spot = target.tree.transform.position;
            float g = Angle(ToIso(spot - center)) + 160f + Range(-14f, 14f);
            ride.Raise(target.tree, 3f);
            if (null != vfx && true == finale[i].bFull)
            {
                float x = spot.x * Ppu;
                float y = spot.y * Ppu + 21f + ride.HeightOf(target.tree);
                float f = Sign();
                vfx.AddFlash(x, y, 6f, 0.065f);
                vfx.Roll(x, y, g, 32f, 21f, 0.26f, Range(0f, 360f), 210f, 0f, f);
                vfx.Roll(x + Range(-3f, 3f), y + Range(-3f, 3f), g + Range(60f, 80f), 26f, 14f, 0.23f, Range(0f, 360f), 210f, 0.045f, -f, Range(-0.2f, 0.2f));
                vfx.Blaze(x, y, 5, 240f, 4.6f, 50f);
                vfx.Chips(x, y, Range(0f, 360f), 8, 270f, 2.8f, spot.y * Ppu);
            }
            ride.Push(target.tree, (0f <= Mathf.Cos(g * Mathf.Deg2Rad) ? 1f : -1f) * 230f);
            BringUpTo(finale[i].target, 4, ref bSounded, true, ShortFlash);
            if (false == Running) return;
        }
    }

    // 나무+의 두세네 번째: 벨 때마다 각도를 바꿔 몰아치고, 마지막 한 번을 가장 크게
    private void BigCut(int _beat)
    {
        bool bLast = 2 == _beat;
        ShakePixels(true == bLast ? 13f : 5f, true == bLast ? 0.45f : 0.12f);
        if (true == bLast)
        {
            host.Kick(KickDistance, KickTime);
            stopAt = time + 0.06f;
        }

        bool bSounded = false;
        for (int i = 0; i < finale.Count; i++)
        {
            Target target = targets[finale[i].target];
            if (false == IsPresent(target.tree, target.reuse)) continue;

            Vector2 spot = target.tree.transform.position;
            float g = Angle(ToIso(spot - center)) + 90f + (_beat + 1) * 67f + Range(-12f, 12f);
            float x = spot.x * Ppu;
            float y = spot.y * Ppu + 21f + ride.HeightOf(target.tree) + Range(-5f, 5f);
            ride.Raise(target.tree, true == bLast ? 6f : 3f);
            if (true == bLast)
            {
                if (true == finale[i].bFull) BigBurst(x, y, g, Mathf.Lerp(1.1f, 1.24f, Mathf.Clamp01(finale[i].distance / 12f)), spot.y * Ppu);
                ride.Push(target.tree, (0f <= Mathf.Cos(g * Mathf.Deg2Rad) ? 1f : -1f) * 330f);
            }
            else
            {
                if (null != vfx && true == finale[i].bFull)
                {
                    vfx.Roll(x + Range(-5f, 5f), y, g, 29f + _beat * 2f, 18f, 0.17f, Range(0f, 360f), 230f, 0f, 0 != _beat % 2 ? 1f : -1f, Range(-0.2f, 0.2f));
                    vfx.Blaze(x, y, 3, 230f, 4.4f, 40f, true, g);
                    vfx.Chips(x, y, g, 6, 270f, 2.7f, spot.y * Ppu);
                }
                ride.SetPush(target.tree, (0 != _beat % 2 ? 1f : -1f) * 260f);
            }
            BringUpTo(finale[i].target, 3 + _beat, ref bSounded, true, ShortFlash);
            if (false == Running) return;
        }
    }

    // 크게 세 겹
    private void BigBurst(float _x, float _y, float _g, float _z, float _floor)
    {
        if (null == vfx) return;
        float f = Sign();
        vfx.AddFlash(_x, _y, 6.5f * _z, 0.07f);
        vfx.Roll(_x, _y, _g, 33f * _z, 23f * _z, 0.28f, Range(0f, 360f), 210f, 0f, f);
        vfx.Roll(_x + Range(-3f, 3f), _y + Range(-4f, 4f), _g + Range(55f, 75f), 30f * _z, 18f * _z, 0.27f, Range(0f, 360f), 210f, 0.035f, -f, Range(-0.2f, 0.2f));
        vfx.Roll(_x + Range(-3f, 3f), _y + Range(-4f, 4f), _g - Range(55f, 75f), 27f * _z, 15f * _z, 0.25f, Range(0f, 360f), 210f, 0.075f, f, Range(-0.2f, 0.2f));
        vfx.Blaze(_x, _y, 7, 280f, 5.2f, 60f);
        vfx.Chips(_x, _y, Range(0f, 360f), 13, 320f, 3.2f, _floor);
        vfx.Glitter(_x, _y, 10, 20f, 24f);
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
    private void Fall(float _time)
    {
        int left = FallsPerFrame;
        while (0 < left && fallIndex < finale.Count && _time >= FallDelay + finale[fallIndex].distance * ThudDelayPerDistance)
        {
            int index = finale[fallIndex++].target;
            if (MaxHits <= targets[index].hits || false == IsPresent(targets[index].tree, targets[index].reuse)) continue;

            left--;
            BringUpTo(index, MaxHits, ref bFallSounded, false, ShortFlash);
            if (false == Running) return;
        }
    }

    private void GoHome(float _time, float _dt)
    {
        if (false == bHome)
        {
            bHome = true;
            for (int i = 0; i < count; i++)
            {
                Flyer flyer = flyers[i];
                flyer.bSpin = false;
                flyer.from = ToIso(flyer.position - center);
                flyer.fromVelocity = new Vector2(Mathf.Clamp(flyer.velocity.x, -22f, 22f), Mathf.Clamp(flyer.velocity.y * 2f, -22f, 22f)) * 0.3f;
                flyer.fromLift = flyer.lift;
                Vector2 away = Direction(Angle(flyer.from) + 180f + Range(-60f, 60f)) * Range(3f, 6.5f);
                flyer.home = new Vector2(Mathf.Clamp(flyer.from.x + away.x, -9f, 9f), Mathf.Clamp(flyer.from.y + away.y, -8f, 8f));
                flyer.homeTime = 0.4f + 0.02f * flyer.order;
            }
        }

        for (int i = 0; i < count; i++)
        {
            Flyer flyer = flyers[i];
            float k = Mathf.Clamp01(_time / flyer.homeTime);
            flyer.trailLife = 0.05f;
            flyer.trailWidth = 0.8f;
            if (1f <= k) continue;

            Vector2 b = Direction(Angle(flyer.home - flyer.from) + (0 != flyer.order % 2 ? 60f : -60f)) * 6f;
            Vector2 position = Curve(flyer.from, flyer.fromVelocity, flyer.home, b, k, flyer.homeTime);
            Place(flyer, position, _dt, Mathf.Lerp(flyer.fromLift, 0f, Smooth(k)) + Mathf.Sin(k * Mathf.PI) * 0.35f, 3f);
        }

        // 미룬 타를 다 주기 전에는 끝내지 않는다
        if (0.64f >= _time || fallIndex < finale.Count) return;
        Running = false;
        for (int i = 0; i < count; i++)
        {
            Flyer flyer = flyers[i];
            float speed = ToIso(flyer.velocity).magnitude;
            flyer.velocity *= Mathf.Min(1f, 5f / Mathf.Max(1f, speed));
            flyer.trailLife = 0f;
            flyer.bSpin = false;
        }
    }

    // // 대상

    private void CollectNear()
    {
        nearTrees.Clear();
        IReadOnlyList<TreeObj> trees = host.Trees;
        for (int i = 0; i < trees.Count && TargetCapacity > nearTrees.Count; i++)
        {
            if (true == host.CanHit(trees[i]) && true == InRange(trees[i])) nearTrees.Add(trees[i]);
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
    private void BringUpTo(int _target, int _goal, ref bool _bSounded, bool _bFlashWhenDone, float _flash)
    {
        if (0 > _target) return;
        Target target = targets[_target];
        int goal = Mathf.Min(MaxHits, _goal);
        bool bHit = false;
        while (target.hits < goal && true == IsPresent(target.tree, target.reuse) && true == host.CanHit(target.tree))
        {
            if (0f <= finishTime && false == bThud && true == WouldFall(target))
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
    private float Sign() => random.NextDouble() < 0.5 ? 1f : -1f;
    private static float Smooth(float _t) => _t * _t * (3f - 2f * _t);
    private static Vector2 ToIso(Vector2 _world) => new Vector2(_world.x, _world.y * 2f);
    private static Vector2 FromIso(Vector2 _iso) => new Vector2(_iso.x, _iso.y * 0.5f);
    private static float Angle(Vector2 _iso) => Mathf.Atan2(_iso.y, _iso.x) * Mathf.Rad2Deg;
    private static Vector2 Direction(float _degrees) => new Vector2(Mathf.Cos(_degrees * Mathf.Deg2Rad), Mathf.Sin(_degrees * Mathf.Deg2Rad));
}
