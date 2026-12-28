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
    void Zoom(float _multiplier, float _inTime, float _holdTime, float _outTime); // 다른 확대가 진행 중이면 건너뛴다
    bool IsStopped { get; }     // 게임 전체가 순간 멈춘 동안
    void Stop(float _seconds);  // 게임 전체를 실제 시간으로 _seconds초 멈춘다
}

/// <summary>
/// [새 게임+ 전용] 도끼군무의 필살 일격. 발동하자마자 차례로 베기 시작하고, 마지막에 한 번 더 차례로 크게 벤 뒤 땅에 박는다.
/// 나무+(10자루)는 도끼가 흩어진다: 캐릭터 곁에서 바깥으로 번지며 베는 동안 도끼마다 나무에서 나무로 뛰고, 바깥에서 안으로 되돌아오며 크게 벤다.
/// 씨앗+(5자루)는 한 무리다: 가장 가까운 나무부터 캐릭터 둘레를 한 바퀴 몰며 묶음마다 큰 초승달을 긋고, 같은 방향으로 한 바퀴를 더 돌며 벤다.
/// 도끼는 벤 기세 그대로 휘어 기본 공격으로 돌아간다. 액티브 동안 바닥색이 빠졌다가, 나무의 70%를 벤 순간 돌아온다.
///
/// 나무마다 다섯 타를 나눠 준다.
///   나무+: 차례가 된 순간 1타 → 난무에 베일 때마다 1타(4타까지) → 큰 베기에서 많아야 2타 → 땅에 박힐 때 남은 타
///   씨앗+: 첫째·셋째·다섯째 자루가 꽂힐 때 1타씩 → 큰 베기 1타 → 땅에 박힐 때 남은 타
/// 첫 타로 쓰러지는 나무는 바로 쓰러진다. 그다음부터 쓰러질 타는 땅에 박힐 때까지 미룬다(WouldFall). 한 프레임에 때리는 타 수를 넘으면 다음 프레임으로 넘긴다.
///
/// 자리는 월드 땅 좌표, "등각"은 세로를 두 배로 편 평면이다. 중심과 범위, 나무의 차례와 도끼의 길은 Begin에서 한 번 정하고 끝까지 바꾸지 않는다.
/// 시간은 Tick(dt)로만 흐른다. 순간 멈춤은 게임 전체를 멈추며(host.Stop), 그동안 이 시계는 흐르지 않는다.
/// </summary>
public sealed class NGPlusAxeDanceUltimate
{
    private const float Ppu = 32f;
    private const float Hover = 0.45f;
    private const float TurnSpeed = 720f;
    private const int TargetCapacity = 512;
    private const int MaxHits = NGPlusTuning.AxeDanceUltimateHits;
    private const int FullCutLimit = 40;         // 틈과 불길까지 모두 그리는 나무 수
    private const int SeamCapacity = 256;        // 베고 한 박자 뒤에 터질 것
    private const int HitsPerFrame = 8;          // 한 프레임에 때리는 타 수. 넘으면 그 나무의 몫까지만 때린다
    private const int FallsPerFrame = 8;         // 한 프레임에 미룬 타를 받는 나무 수(한꺼번에 쓰러지는 비용을 나눈다)

    // 도끼의 길
    private const int Hops = 4;                  // 나무+: 도끼마다 나무에서 나무로 뛰는 수
    private const int StopLimit = 12;            // 씨앗+: 무리가 멈추는 곳의 수
    private const int LeastStops = 5;
    private const int GroupLimit = 5;            // 씨앗+: 큰 초승달 한 장이 덮는 묶음 수
    private const int PathSlots = StopLimit + 2; // 출발 자리 + 멈추는 곳 + 끝자리
    private const float PoseWindow = 0.042f;     // 나무를 지나는 앞뒤로 구르며 베는 시간
    private const float SparkRate = 50f;         // 나는 도끼가 1초에 흘리는 불티

    // 휘어 날기(끝난 뒤). 등각 거리와 라디안
    private const float SteerTurn = 4.36f;
    private const float SteerAccel = 19.2f;
    private const float SteerGain = 7f;
    private const float SteerSpeedBlend = 3.5f;

    // 베기와 연출
    private const float RiseTime = 0.1f;         // 큰 베기 전에 나무가 떠오르는 시간
    private const float DrainIn = 0.05f;
    private const float DrainHold = 0.03f;
    private const float DrainOut = 0.12f;
    private const float ShakePerPixel = 0.22f;   // 흔들림 픽셀 → 카메라 흔들림 세기
    private const float KickDistance = 0.28f;
    private const float KickTime = 0.4f;
    private const float GroupKickDistance = 0.12f;
    private const float GroupKickTime = 0.18f;
    private const float CutSoundGap = 0.05f;     // 이 안의 타격음은 하나로 묶는다
    private const float FallDelay = 0.04f;       // 내리꽂힌 나무가 땅에 닿기까지. 미룬 타는 이때 들어간다
    private const float LossMargin = 1.25f;      // 직전 타의 감소량으로 쓰러질지 가늠할 때의 여유(도중에 과열이 오를 수 있다)
    private const float ShortFlash = 0.05f;      // 본편 번쩍임(0.15초)은 베는 간격보다 길어 나무가 내내 덮인다
    private const float SeamFlash = 0.018f;
    private const float SlashFlat = 0.42f;       // 눕힌 베기 면이 기우는 정도
    private const float SlashLife = 1.12f;       // 감아 치기가 머무는 시간 배율
    private const int BigCrescentSize = 3;

    // 베기마다 면이 기우는 쪽, 베기 크기 차례(번지는 베기, 난무)
    private static readonly int[] CutShears = { 0, 0, 1, 0, -1 };
    private static readonly int[] SpreadSizes = { 2, 1, 2, 1, 0 };
    private static readonly int[] HopSizes = { 2, 1, 2, 0, 1 };
    private static readonly Color CutGray = new Color32(133, 122, 127, 255);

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

        // 길(등각, 가운데 기준). 0은 출발 자리, 마지막은 끝자리
        internal int pathCount;
        internal int next;          // 다음에 지날 곳
        internal readonly Vector2[] points = new Vector2[PathSlots];
        internal readonly Vector2[] pointVelocities = new Vector2[PathSlots];
        internal readonly float[] times = new float[PathSlots];
        internal readonly float[] spins = new float[PathSlots];
        internal readonly int[] marks = new int[PathSlots]; // 나무+: 마무리 번호, 씨앗+: 멈추는 곳 번호. 벨 것이 없으면 -1

        // 마지막으로 휘도는 동안
        internal float swingAngle;
        internal float swingRadius;

        // 휘어 날기(등각 평면)
        internal float heading;     // 가는 방향(라디안)
        internal float cruise;      // 빠르기
        internal float turning;     // 꺾는 속도
    }

    private struct Target
    {
        public TreeObj tree;
        public int reuse;
        public int hits;
        public int due;             // 지금까지 준 몫(타)
        public int routed;          // 난무 길이 지나는 횟수
        public int arrivals;        // 꽂힌 도끼 수
        public float loss;          // 한 타에 줄어든 가장 큰 체력(0이면 아직 모른다)
        public float guardLoss;     // 배리어나 포자막이 있을 때 한 타에 줄어든 가장 큰 체력(음수면 아직 모른다)
        public bool bQueued;
        public bool bWhite;         // 번쩍임 색: 마지막 베기부터 흰색
    }

    // 나무 한 그루의 차례. 마지막 베기와 박힘의 때는 마지막 베기를 시작한 때부터 잰다
    private struct Finale
    {
        public int target;
        public float order;         // 마지막 베기의 차례를 정하는 값
        public float firstTime;     // 처음에는 차례를 정하는 값, 나무+는 그 뒤에 번지는 베기의 때
        public float strikeTime;    // 큰 베기
        public float landTime;      // 땅에 박힘
        public float angle;         // 가운데에서 본 방향(라디안)
        public int variant;
        public int group;           // 씨앗+의 큰 초승달 묶음
        public bool bFull;          // 틈과 불길까지 그린다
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
        public bool bWhite;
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
    private readonly List<Finale> finale = new List<Finale>(TargetCapacity); // 마지막 베기 차례로 놓는다
    private readonly List<Seam> seams = new List<Seam>(SeamCapacity);
    private readonly List<TreeObj> nearTrees = new List<TreeObj>(TargetCapacity);
    private readonly Vector2[] isoSpots = new Vector2[TargetCapacity]; // 장부 번호마다 나무의 등각 자리(가운데 기준)
    private readonly int[] firstOrder = new int[TargetCapacity]; // 처음 베는 차례의 마무리 번호
    private readonly int[] hitQueue = new int[TargetCapacity];   // 때릴 차례를 기다리는 장부 번호
    private readonly bool[] groupStruck = new bool[GroupLimit];
    private readonly int[] axeOrder = new int[NGPlusTuning.AxeDanceCountTier3];

    //상태 변수
    private bool bBig;
    private int count;
    private Vector2 center;
    private Vector2 halfExtents;
    private float range;
    private float time;
    private float stopAt;
    private float colorAt;      // 나무의 70%를 벤 때
    private float cutSoundAt;   // 마지막으로 타격음을 낸 때
    private int queueHead;
    private int queueCount;
    private int frameHits;      // 이번 프레임에 때린 타 수
    private int stopCount;      // 씨앗+: 무리가 멈추는 곳의 수
    private int lastStop;
    private int firstNext;      // 나무+: 다음에 벨 번지는 베기
    private int hopCuts;        // 난무로 벤 수
    private int fallIndex;      // 여기 앞의 나무는 모두 땅에 닿았다
    private bool bSwinging;     // 도끼가 길을 마치고 휘도는 중
    private bool bPeaked;       // 70%의 순간이 지났다
    private bool bZoomed;       // 마지막 확대를 불렀다
    private bool bHome;

    public bool Running { get; private set; }
    public Flyer this[int _index] => flyers[_index];

    /// <summary>바닥색이 빠진 정도(0~1).</summary>
    public float Drain
    {
        get
        {
            if (false == Running) return 0f;
            return Smooth(Mathf.Clamp01(time / DrainIn)) * (1f - Mathf.Clamp01((time - colorAt - DrainHold) / DrainOut));
        }
    }

    private float FinalAt => true == bBig ? 0.64f : 0.66f;   // 마지막 베기를 시작하는 때
    private float SwingTime => true == bBig ? 0.6f : 0.462f; // 그 뒤 도끼가 휘도는 시간
    private float HopPixels => true == bBig ? 24f : 13f;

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
        cutSoundAt = -1f;
        queueHead = queueCount = firstNext = hopCuts = fallIndex = 0;
        lastStop = -1;
        bSwinging = bPeaked = bZoomed = bHome = false;
        targets.Clear();
        targetIndices.Clear();
        finale.Clear();
        seams.Clear();
        System.Array.Clear(groupStruck, 0, groupStruck.Length);
        CollectNear();
        Running = true;

        for (int i = 0; i < count; i++)
        {
            Flyer flyer = flyers[i];
            flyer.order = i;
            flyer.bSpin = false;
            flyer.trailLife = 0f;
            flyer.trailWidth = 1f;
            StartPath(flyer);
        }
        Gather();
        if (0 == finale.Count) PlanCircle();
        else if (true == bBig) PlanHops();
        else PlanPack();
        for (int i = 0; i < count; i++) ClosePath(flyers[i], i);

        int peak = (finale.Count * 7 + 9) / 10 - 1;
        colorAt = FinalAt + (0 <= peak ? finale[peak].strikeTime : 0.15f);

        Ignite();
        if (true == bBig) host.Zoom(1.055f, 0.05f, 0f, 0.3f);
        else host.Zoom(1.1f, 0.07f, colorAt - 0.07f, 0.15f);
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
        queueHead = queueCount = 0;
    }

    public void Tick(float _dt)
    {
        if (false == Running || 0f >= _dt || true == host.IsStopped) return;
        time += _dt;
        frameHits = 0;
        if (0f <= stopAt && time >= stopAt)
        {
            stopAt = -1f;
            // 규칙 6-6의 0.1초를 프레임 길이가 흔들려도 넘지 않게 조금 짧게 건다
            host.Stop(true == bBig ? 0.09f : 0.085f);
        }
        TickSeams();
        // 나무+는 큰 흔들림 앞의 0.35초 동안 천천히 당긴다
        if (true == bBig && false == bZoomed && 0 < finale.Count && time >= colorAt - 0.35f)
        {
            bZoomed = true;
            host.Zoom(1.06f, 0.35f, 0f, 0.1f);
        }

        float since = time - FinalAt;
        if (false == bSwinging)
        {
            if (true == bBig) SpreadCuts();
            if (false == Running) return;
            for (int i = 0; i < count; i++)
            {
                Flyer flyer = flyers[i];
                Pass(flyer, i, Mathf.Min(time, FinalAt));
                if (false == Running) return;
                if (0f > since) Fly(flyer, _dt);
            }
            if (0f <= since) BeginSwing();
        }
        if (true == bSwinging)
        {
            if (since < SwingTime) Swing(since, _dt);
            else GoHome(_dt);
        }

        FinishingCuts(since);
        if (false == Running) return;
        ProcessHits();
        if (false == Running) return;

        // 미룬 타를 다 주기 전에는 끝내지 않는다
        if (since < SwingTime + 0.64f || fallIndex < finale.Count) return;
        Running = false;
        for (int i = 0; i < count; i++) flyers[i].trailLife = 0f;
    }

    // // 차례 정하기

    // 범위 안의 나무마다 베이는 때와 모양을 정한다
    private void Gather()
    {
        float nearest = float.MaxValue;
        float nearestAngle = 0f;
        for (int i = 0; i < nearTrees.Count; i++)
        {
            Vector2 iso = ToIso((Vector2)nearTrees[i].transform.position - center);
            int index = Find(nearTrees[i]);
            if (0 <= index) isoSpots[index] = iso;
            float d = iso.magnitude;
            if (d >= nearest) continue;
            nearest = d;
            nearestAngle = Mathf.Atan2(iso.y, iso.x);
        }

        for (int i = 0; i < nearTrees.Count; i++)
        {
            int index = Find(nearTrees[i]);
            if (0 > index) continue;

            Vector2 iso = isoSpots[index];
            float d = iso.magnitude;
            float angle = Mathf.Atan2(iso.y, iso.x);
            Finale item = default;
            item.target = index;
            item.angle = angle;
            item.variant = random.Next(100);
            if (true == bBig)
            {
                // 번질 때는 안에서 바깥으로, 마지막에는 바깥에서 안으로
                float far = Mathf.Clamp01(d / 12.5f);
                item.firstTime = Mathf.Pow(far, 0.9f) + Range(0f, 0.12f);
                item.order = 1f - far + Range(0f, 0.12f);
            }
            else
            {
                // 가장 가까운 나무에서 시작해 한 바퀴
                float turn = Mathf.Repeat((angle - nearestAngle) / (2f * Mathf.PI), 1f);
                item.firstTime = d <= nearest + 0.01f ? 0f : 0.1f + 0.75f * turn + 0.15f * Mathf.Clamp01(d / range);
                item.order = item.firstTime + Range(0f, 0.12f);
            }

            int at = finale.Count;
            finale.Add(default);
            while (0 < at && finale[at - 1].order > item.order)
            {
                finale[at] = finale[at - 1];
                at--;
            }
            finale[at] = item;
        }

        // 많으면 고르게 뽑은 나무만 틈과 불길까지 그린다. 피해는 모두 같다.
        int total = finale.Count;
        float step = (true == bBig ? 0.3f : 0.17f) / Mathf.Max(1, total - 1);
        for (int i = 0; i < total; i++)
        {
            Finale item = finale[i];
            item.strikeTime = 0.01f + step * i;
            item.landTime = item.strikeTime + (true == bBig ? 0.17f : 0.14f);
            item.bFull = FullCutLimit >= total || (i + 1) * FullCutLimit / total != i * FullCutLimit / total;
            finale[i] = item;

            int at = i;
            while (0 < at && finale[firstOrder[at - 1]].firstTime > item.firstTime)
            {
                firstOrder[at] = firstOrder[at - 1];
                at--;
            }
            firstOrder[at] = i;
        }

        int group = 0;
        int groups = Mathf.Min(GroupLimit, total);
        for (int p = 0; p < total; p++)
        {
            Finale item = finale[firstOrder[p]];
            if (true == bBig)
            {
                item.firstTime = 0.02f + 0.34f * p / Mathf.Max(1, total - 1);
            }
            else
            {
                while (p >= (group + 1) * total / groups) group++;
                item.group = group;
            }
            finale[firstOrder[p]] = item;
        }
    }

    // // 도끼의 길

    private void StartPath(Flyer _flyer)
    {
        Vector2 velocity = ToIso(_flyer.velocity);
        _flyer.pathCount = 1;
        _flyer.next = 1;
        _flyer.points[0] = ToIso(_flyer.position - center);
        _flyer.pointVelocities[0] = new Vector2(Mathf.Clamp(velocity.x, -26f, 26f), Mathf.Clamp(velocity.y, -26f, 26f));
        _flyer.times[0] = 0f;
        _flyer.marks[0] = -1;
    }

    private void AddPoint(Flyer _flyer, Vector2 _point, float _time, int _mark)
    {
        int i = _flyer.pathCount++;
        _flyer.points[i] = _point;
        _flyer.times[i] = _time;
        _flyer.marks[i] = _mark;
        _flyer.spins[i] = Range(-30f, 30f);
    }

    // 끝자리를 더하고 지나는 곳마다의 속도를 정한다
    private void ClosePath(Flyer _flyer, int _axe)
    {
        bool bPack = false == bBig && 0 < finale.Count;
        int last = _flyer.pathCount - 1;
        Vector2 from = _flyer.points[last];
        float radius = Mathf.Max(2f, from.magnitude);
        float angle = Mathf.Atan2(from.y, from.x) + (true == bPack ? (_axe + 1) * 0.42f : Mathf.Min(1.1f, 4.6f / radius));
        float reach = true == bBig ? Mathf.Clamp(radius + 0.8f, 3f, 11.4f) : Mathf.Min(range, radius + 0.8f);
        float speed = true == bPack ? 30f : 40f;
        AddPoint(_flyer, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * reach, Mathf.Max(FinalAt, _flyer.times[last] + (true == bPack ? 0.05f : 0.08f)), -1);
        _flyer.pointVelocities[_flyer.pathCount - 1] = new Vector2(-Mathf.Sin(angle), Mathf.Cos(angle)) * speed;

        float smooth = true == bPack ? 0.9f : 0.95f;
        for (int i = 1; i < _flyer.pathCount - 1; i++)
        {
            _flyer.pointVelocities[i] = (_flyer.points[i + 1] - _flyer.points[i - 1]) / (_flyer.times[i + 1] - _flyer.times[i - 1]) * smooth;
        }
    }

    // 나무가 없으면 둘레를 한 바퀴 돌고 돌아간다
    private void PlanCircle()
    {
        for (int j = 0; j < count; j++)
        {
            Flyer flyer = flyers[j];
            Vector2 start = flyer.points[0];
            float angle = Mathf.Atan2(start.y, start.x);
            for (int i = 0; i < LeastStops; i++)
            {
                angle += 2f * Mathf.PI / LeastStops;
                AddPoint(flyer, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 3f, 0.07f + 0.5f * i / (LeastStops - 1) + j * 0.017f, -1);
            }
        }
    }

    // 나무+: 도끼마다 안쪽 나무에서 바깥 나무로 네 번 뛴다. 뛸수록 간격이 짧아진다
    private void PlanHops()
    {
        for (int i = 0; i < count; i++) axeOrder[i] = i;
        float total = count * Hops;
        for (int hop = 0; hop < Hops; hop++)
        {
            for (int i = count - 1; 0 < i; i--)
            {
                int k = random.Next(i + 1);
                int swap = axeOrder[i];
                axeOrder[i] = axeOrder[k];
                axeOrder[k] = swap;
            }
            for (int n = 0; n < count; n++)
            {
                Flyer flyer = flyers[axeOrder[n]];
                int best = NextHop(flyer, hop);
                if (0 > best) continue;

                Target target = targets[finale[best].target];
                target.routed++;
                targets[finale[best].target] = target;
                Vector2 spot = isoSpots[finale[best].target] + new Vector2(0f, -0.24f);
                AddPoint(flyer, spot, 0.1f + 0.49f * Mathf.Pow((hop * count + n + 0.5f) / total, 0.58f), best);
            }
        }
    }

    // 다음에 뛸 나무의 마무리 번호. 없으면 -1
    private int NextHop(Flyer _flyer, int _hop)
    {
        Vector2 from = _flyer.points[_flyer.pathCount - 1];
        Vector2 came = 1 < _flyer.pathCount ? from - _flyer.points[_flyer.pathCount - 2] : Vector2.zero;
        came = 0.001f < came.magnitude ? came.normalized : Vector2.zero;
        float ring = 0 == _hop ? 3f : 1 == _hop ? 5.8f : 2 == _hop ? 8.6f : 11f;
        int best = -1;
        float bestScore = float.MaxValue;
        for (int i = 0; i < finale.Count; i++)
        {
            Target target = targets[finale[i].target];
            Vector2 iso = isoSpots[finale[i].target];
            // 화면 안: 월드로 가로 10.4, 세로 5.8(등각 세로는 두 배)
            if (10.4f <= Mathf.Abs(iso.x) || 11.6f <= Mathf.Abs(iso.y) || true == IsOnPath(_flyer, i)) continue;

            Vector2 to = iso - from;
            float length = Mathf.Max(0.001f, to.magnitude);
            Vector2 way = to / length;
            Vector2 middle = (from + iso) * 0.5f;
            float wayCost = 3.2f * (1f + (middle.y * way.x - middle.x * way.y) / Mathf.Max(0.001f, middle.magnitude));
            float score = Mathf.Abs(length - (0 < _hop ? 4.8f : 4f)) + target.routed * 8f + Range(0f, 1f) + wayCost * 1.3f
                          + Mathf.Abs(iso.magnitude - ring) * 1.5f;
            if (2f > length) score += 6f;
            if (1 < _flyer.pathCount) score += 1.5f * (1f - Vector2.Dot(way, came));
            if (bestScore <= score) continue;

            bestScore = score;
            best = i;
        }
        return best;
    }

    private static bool IsOnPath(Flyer _flyer, int _mark)
    {
        for (int i = 1; i < _flyer.pathCount; i++)
        {
            if (_flyer.marks[i] == _mark) return true;
        }
        return false;
    }

    // 씨앗+: 다섯 자루가 한 무리로 둘레를 돈다. 나무가 적으면 같은 순서를 되풀이하고, 한 그루뿐이면 다섯 방향에서 번갈아 지난다
    private void PlanPack()
    {
        int total = finale.Count;
        stopCount = Mathf.Clamp(total, LeastStops, StopLimit);
        for (int j = 0; j < count; j++)
        {
            float q = (j - 2) * 0.32f;
            for (int s = 0; s < stopCount; s++)
            {
                StopRange(s, out int first, out int end);
                Finale item = finale[firstOrder[first + j % (end - first)]];
                Vector2 spot = isoSpots[item.target];
                if (1 == total) spot += new Vector2(Mathf.Cos(s * 2.513f), Mathf.Sin(s * 2.513f)) * 1.2f;
                AddPoint(flyers[j], spot + new Vector2(q, -0.24f + q * 0.5f), 0.07f + 0.5f * s / (stopCount - 1) + j * 0.017f, s);
            }
        }
    }

    // 무리가 _stop번째로 멈추는 곳에서 베는 나무(firstOrder의 자리). 남는 나무는 이웃과 함께 벤다
    private void StopRange(int _stop, out int _first, out int _end)
    {
        int total = finale.Count;
        if (StopLimit < total)
        {
            _first = _stop * total / StopLimit;
            _end = (_stop + 1) * total / StopLimit;
            return;
        }
        _first = _stop % total;
        _end = _first + 1;
    }

    // // 날아가며 베기

    private static float SpinAt(float _z) => -10f - 128f * (_z + 0.3f * Mathf.Sin(Mathf.PI * _z) / Mathf.PI * 2f);

    private void Fly(Flyer _flyer, float _dt)
    {
        int leg = 0;
        while (leg < _flyer.pathCount - 2 && time >= _flyer.times[leg + 1]) leg++;
        float length = _flyer.times[leg + 1] - _flyer.times[leg];
        float k = Mathf.Clamp01((time - _flyer.times[leg]) / length);
        Vector2 iso = Curve(_flyer.points[leg], _flyer.pointVelocities[leg], _flyer.points[leg + 1], _flyer.pointVelocities[leg + 1], k, length);
        Place(_flyer, iso, _dt, Mathf.Lerp(_flyer.lift, 0.22f, Mathf.Min(1f, _dt * 14f)), 4f);
        _flyer.trailLife = 0.04f;
        _flyer.trailWidth = 1.4f;

        int pose = -1;
        for (int i = 1; i < _flyer.pathCount - 1; i++)
        {
            if (PoseWindow > Mathf.Abs(time - _flyer.times[i])) pose = i;
        }
        _flyer.bSpin = 0 <= pose;
        if (true == _flyer.bSpin)
        {
            _flyer.trailLife = 0f;
            VFX_NGPlusAxeDance.SpinPose(Angle(_flyer.pointVelocities[pose]), _flyer.spins[pose] + SpinAt((time - _flyer.times[pose]) / PoseWindow),
                out _flyer.spinHandle, out _flyer.spinEdge);
        }

        if (null == vfx || Value() >= SparkRate * _dt) return;
        Vector2 blade = BladeOf(_flyer);
        Vector2 moving = ToIso(_flyer.velocity) * (Ppu * 0.3f);
        vfx.Spray(blade.x, blade.y, -moving.x * Range(0.05f, 0.2f), -moving.y * Range(0.05f, 0.2f) + Range(5f, 40f), Range(1.4f, 2.6f),
            _flyer.position.y * Ppu, random.Next(3), 0.5f > Value() ? VFX_NGPlusAxeDance.KindDiamond : VFX_NGPlusAxeDance.KindStreak, Range(0.2f, 0.42f), 3f);
    }

    // _until까지 지난 곳에서 벤다
    private void Pass(Flyer _flyer, int _axe, float _until)
    {
        while (_flyer.next < _flyer.pathCount - 1 && _until >= _flyer.times[_flyer.next])
        {
            int at = _flyer.next++;
            int mark = _flyer.marks[at];
            if (0 > mark) continue;

            if (true == bBig) HopCut(mark, Angle(_flyer.pointVelocities[at]));
            else PackHit(mark, _axe);
            if (false == Running) return;
        }
    }

    // 나무+: 캐릭터 곁에서 바깥으로 차례가 된 나무를 벤다
    private void SpreadCuts()
    {
        while (firstNext < finale.Count && time >= finale[firstOrder[firstNext]].firstTime)
        {
            int n = firstNext++;
            Finale item = finale[firstOrder[n]];
            if (0 == n) ShakePixels(7f, 0.4f);
            else ShakePixels(3.2f, 0.12f);

            Target target = targets[item.target];
            if (false == IsPresent(target.tree, target.reuse)) continue;

            Vector2 spot = CutSpot(target.tree);
            float angle = item.angle + (0 != n % 2 ? 0.5f : -0.5f) + Range(-0.25f, 0.25f);
            Cleave(target.tree, spot.x, spot.y, angle, n, SpreadSizes[n % SpreadSizes.Length], 1.15f, 0.26f, 0.05f, item.bFull, false);
            if (null != vfx && true == item.bFull)
            {
                vfx.AddBurn(target.tree, 0.6f, 0.9f);
                vfx.Chips(spot.x, spot.y, Range(0f, 360f), 6, 300f, 2.9f, target.tree.transform.position.y * Ppu);
                vfx.Glitter(spot.x, spot.y, 3, 20f, 24f);
            }
            ride.Hop(target.tree, 150f);
            Flash(target.tree, false);
            Request(item.target, 1, MaxHits - 1, false);
        }
    }

    // 나무+의 난무: 뛰어 지나는 나무를 벤다. _heading은 도끼가 나아가는 방향(도)
    private void HopCut(int _mark, float _heading)
    {
        Finale item = finale[_mark];
        Target target = targets[item.target];
        int n = hopCuts++;
        if (false == IsPresent(target.tree, target.reuse)) return;

        // 둘레를 도는 방향에서 50도 안으로 긋는다
        float around = item.angle * Mathf.Rad2Deg + 90f;
        float cut = (around + Mathf.Clamp(Mathf.DeltaAngle(around, _heading), -50f, 50f)) * Mathf.Deg2Rad;
        Vector2 spot = CutSpot(target.tree);
        Cleave(target.tree, spot.x, spot.y, cut - Mathf.PI * 0.5f, n, HopSizes[n % HopSizes.Length], 0.95f, 0.29f, 0.05f, item.bFull, false);
        if (null != vfx && true == item.bFull)
        {
            vfx.AddFlash(spot.x, spot.y, 5f, 0.055f);
            vfx.Chips(spot.x, spot.y, cut * Mathf.Rad2Deg, 7, 270f, 2.8f, target.tree.transform.position.y * Ppu);
            vfx.AddBurn(target.tree, 0.5f, 0.85f);
        }
        ride.Hop(target.tree, 135f);
        ride.Jolt(target.tree, new Vector2(Mathf.Cos(_heading * Mathf.Deg2Rad) * 4f, 0f));
        ShakePixels(1.6f + n / (float)(count * Hops) * 2.2f, 0.1f);
        Flash(target.tree, false);
        Request(item.target, 1, MaxHits - 1, false);
    }

    // 씨앗+: 도끼 한 자루가 _stop번째 곳에 꽂힌다. 묶음에 처음 닿으면 큰 초승달을 긋는다
    private void PackHit(int _stop, int _axe)
    {
        if (_stop > lastStop)
        {
            lastStop = _stop;
            ShakePixels(5f, 0.15f);
            host.Kick(GroupKickDistance, GroupKickTime);
        }

        StopRange(_stop, out int first, out int end);
        for (int p = first; p < end && true == Running; p++)
        {
            Finale item = finale[firstOrder[p]];
            if (false == groupStruck[item.group])
            {
                groupStruck[item.group] = true;
                BigCrescent(item.group, 1f);
            }
            HeavyCut(in item, _stop * 3 + _axe);
        }
    }

    // 한 그루에 첫 자루만 긋고(틈 하나), 둘째·셋째는 조각만 튄다
    private void HeavyCut(in Finale _finale, int _variant)
    {
        Target target = targets[_finale.target];
        if (false == IsPresent(target.tree, target.reuse)) return;

        int n = target.arrivals++;
        targets[_finale.target] = target;
        Vector2 spot = CutSpot(target.tree);
        float floor = target.tree.transform.position.y * Ppu;
        if (0 == n)
        {
            Cleave(target.tree, spot.x, spot.y, _finale.angle + Range(-0.15f, 0.15f), _variant, 1, 1.35f, 0.28f, 0.045f, _finale.bFull, false);
            if (null != vfx && true == _finale.bFull)
            {
                vfx.AddFlash(spot.x, spot.y, 7f, 0.06f);
                vfx.AddBurn(target.tree, 0.6f, 0.95f);
                vfx.Chips(spot.x, spot.y, Range(0f, 360f), 8, 320f, 3f, floor);
                vfx.Glitter(spot.x, spot.y, 4, 20f, 24f);
            }
            ride.Hop(target.tree, 190f);
            Flash(target.tree, false);
        }
        else if (3 > n)
        {
            if (null != vfx && true == _finale.bFull) vfx.Chips(spot.x, spot.y, Range(0f, 360f), 5, 290f, 2.8f, floor);
            ride.Hop(target.tree, 120f);
        }
        if (0 == (n & 1) && 4 >= n) Request(_finale.target, 1, MaxHits - 2, false);
    }

    // 묶음 전체를 덮는 큰 초승달 한 장. 앞뒤 가림은 묶음에서 가장 뒤의 나무가 기준이다
    private void BigCrescent(int _group, float _power)
    {
        if (null == vfx) return;
        Vector2 sum = Vector2.zero;
        int found = 0;
        float back = float.MinValue;
        int total = finale.Count;
        int groups = Mathf.Min(GroupLimit, total);
        for (int p = _group * total / groups; p < (_group + 1) * total / groups; p++)
        {
            Target target = targets[finale[firstOrder[p]].target];
            if (false == IsPresent(target.tree, target.reuse)) continue;
            Vector2 position = target.tree.transform.position;
            sum += position;
            found++;
            back = Mathf.Max(back, position.y);
        }
        if (0 == found) return;

        Vector2 middle = sum / found;
        Vector2 iso = ToIso(middle - center);
        float angle = Mathf.Atan2(iso.y, iso.x);
        float x = middle.x * Ppu;
        float y = middle.y * Ppu + 22f;
        float floor = back * Ppu;
        vfx.PutSlash(1, BigCrescentSize, x, y, angle, 1f, y - floor, 0.32f * _power);

        int sparks = Mathf.RoundToInt(14f * _power);
        for (int i = 0; i < sparks; i++)
        {
            float b = angle + Mathf.PI * 0.5f + Range(-0.5f, 0.5f);
            float v = Range(160f, 420f);
            vfx.Spray(x + Range(-26f, 26f), y + Range(-14f, 12f), Mathf.Cos(b) * v, Mathf.Sin(b) * v * 0.5f + Range(20f, 80f),
                Range(1.8f, 3.3f), floor + Range(-3f, 10f), 0 != i % 3 ? i % 2 : 0,
                0 != i % 3 ? VFX_NGPlusAxeDance.KindDiamond : VFX_NGPlusAxeDance.KindStreak, Range(0.3f, 0.6f), 2.6f);
        }
    }

    // // 마지막 베기 → 땅에 박힘

    // 길을 마친 자리에서 그대로 휘돈다
    private void BeginSwing()
    {
        bSwinging = true;
        System.Array.Clear(groupStruck, 0, groupStruck.Length);
        for (int i = 0; i < count; i++)
        {
            Flyer flyer = flyers[i];
            Vector2 iso = ToIso(flyer.position - center);
            flyer.swingAngle = Angle(iso);
            flyer.swingRadius = iso.magnitude;
            flyer.bSpin = false;
        }
    }

    // 도끼는 같은 방향으로 크게 휘돈다
    private void Swing(float _since, float _dt)
    {
        float u = Mathf.Clamp01(_since / ((true == bBig ? 0.51f : 0.406f) * 0.9f));
        float e = 1f - (1f - u) * (1f - u) * (1f - u);
        for (int i = 0; i < count; i++)
        {
            Flyer flyer = flyers[i];
            float a = flyer.swingAngle + e * 96f + _since * 30f;
            flyer.trailLife = 0f;
            Place(flyer, Direction(a) * (flyer.swingRadius * (1f + e * 0.05f)), _dt, 0.05f, 6f);
        }
    }

    // 나무마다 제 차례에: 떠오름 → 큰 베기 → 땅에 박힘. _since는 마지막 베기를 시작한 때부터 잰 시간
    private void FinishingCuts(float _since)
    {
        // 큰 베기의 때는 차례대로 늦어지고 fallIndex 앞은 모두 끝났으므로, 차례가 오지 않은 나무에서 멈춘다
        for (int i = fallIndex; i < finale.Count; i++)
        {
            Finale item = finale[i];
            if (_since < item.strikeTime - RiseTime) break;
            if (true == item.bLanded) continue;
            Target target = targets[item.target];
            if (true == IsPresent(target.tree, target.reuse))
            {
                ride.SetSpeed(target.tree, 0f);
                if (false == item.bStruck)
                {
                    float left = 1f - Mathf.Clamp01((_since - item.strikeTime + RiseTime) / RiseTime);
                    ride.Hold(target.tree, HopPixels * (1f - left * left * left));
                }
            }

            if (false == item.bStruck && _since >= item.strikeTime)
            {
                item.bStruck = true;
                finale[i] = item;
                BigCut(in item);
                if (false == Running) return;
            }
            if (_since >= item.landTime)
            {
                item.bLanded = true;
                finale[i] = item;
                Thud(in item);
            }
        }
        Peak();
        Fall(_since);
    }

    // 나무의 70%를 벤 순간: 큰 흔들림, 한 박자 뒤 순간 멈춤
    private void Peak()
    {
        if (true == bPeaked || 0 == finale.Count || time < colorAt) return;
        bPeaked = true;
        ShakePixels(13f, true == bBig ? 0.45f : 0.24f);
        if (true == bBig) host.Kick(KickDistance, KickTime);
        stopAt = time + (true == bBig ? 0.115f : 0.09f);
    }

    private void BigCut(in Finale _finale)
    {
        if (false == bBig && false == groupStruck[_finale.group])
        {
            groupStruck[_finale.group] = true;
            BigCrescent(_finale.group, 1.05f);
            host.Kick(GroupKickDistance, GroupKickTime);
        }

        Target target = targets[_finale.target];
        if (false == IsPresent(target.tree, target.reuse)) return;

        Vector2 spot = CutSpot(target.tree);
        ride.Raise(target.tree, 5f);
        if (false == bPeaked) ShakePixels(4f, 0.12f);
        Cleave(target.tree, spot.x, spot.y, _finale.angle + Range(-0.12f, 0.12f), _finale.variant, true == bBig ? 2 : 1, 1.35f, 0.27f, 0.05f, _finale.bFull, true);
        if (null != vfx && true == _finale.bFull) vfx.Glitter(spot.x, spot.y, true == bBig ? 6 : 4, 20f, 24f);
        Flash(target.tree, true);
        Request(_finale.target, true == bBig ? 2 : 1, MaxHits, true);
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
        for (int i = fallIndex; 0 < left && HitsPerFrame > frameHits && i < finale.Count; i++)
        {
            Finale item = finale[i];
            if (true == item.bFallen || false == item.bLanded || _since < item.landTime + FallDelay) continue;
            item.bFallen = true;
            finale[i] = item;
            Target target = targets[item.target];
            if (MaxHits <= target.hits || false == IsPresent(target.tree, target.reuse)) continue;

            left--;
            target.due = MaxHits;
            targets[item.target] = target;
            BringUpTo(item.target, false);
            if (false == Running) return;
        }
        while (fallIndex < finale.Count && true == finale[fallIndex].bFallen) fallIndex++;
    }

    // // 벤 자리

    private Vector2 CutSpot(TreeObj _tree)
    {
        Vector2 position = _tree.transform.position;
        return new Vector2(position.x * Ppu, position.y * Ppu + 21f + ride.HeightOf(_tree));
    }

    // 넓은 날이 지나가고, 한 박자 뒤 그 길대로 틈이 벌어지며 불똥이 벤 쪽으로 쏟아진다. _x,_y는 벤 자리(픽셀), _angle은 라디안.
    // _bFull이 아니면 날 한 장만 그린다.
    private void Cleave(TreeObj _tree, float _x, float _y, float _angle, int _n, int _size, float _power, float _life, float _seam, bool _bFull, bool _bWhite)
    {
        if (null == vfx) return;
        Vector2 ground = (Vector2)_tree.transform.position * Ppu;
        int shear = CutShears[_n % CutShears.Length];
        vfx.PutSlash(_n % 2, _size, _x, _y, _angle, 1f, _y - ground.y, _life * SlashLife, shear);
        if (false == _bFull) return;

        float jitter = (0.5f > Value() ? -1f : 1f) * Range(0.1f, 0.4f);
        vfx.PutGap(1.2f < _power ? 1 : 0, _x, _y, -Mathf.PI * 0.5f - shear * SlashFlat / 0.86f + jitter, 1f, _seam);
        if (SeamCapacity <= seams.Count) return;
        float sin = Mathf.Sin(_angle);
        seams.Add(new Seam
        {
            tree = _tree, reuse = _tree.ReuseCount, time = time + _seam, x = _x, y = _y, ground = ground, power = _power, bWhite = _bWhite,
            way = new Vector2(-sin, Mathf.Cos(_angle) * 0.5f + sin * SlashFlat * shear),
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
            _seam.tree.treeVisualComponent.PlayTintFlash(true == _seam.bWhite ? Color.white : CutGray, SeamFlash);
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

    // // 피해

    // 나무의 몫을 _add타 늘린다(_cap까지). 때리는 것은 ProcessHits가 한 프레임의 수를 지키며 한다
    private void Request(int _target, int _add, int _cap, bool _bWhite)
    {
        Target target = targets[_target];
        target.due = Mathf.Max(target.due, Mathf.Min(_cap, target.due + _add));
        target.bWhite |= _bWhite;
        if (false == target.bQueued && target.hits < target.due)
        {
            target.bQueued = true;
            hitQueue[(queueHead + queueCount++) % TargetCapacity] = _target;
        }
        targets[_target] = target;
    }

    private void ProcessHits()
    {
        while (0 < queueCount && HitsPerFrame > frameHits)
        {
            int index = hitQueue[queueHead];
            queueHead = (queueHead + 1) % TargetCapacity;
            queueCount--;
            Target target = targets[index];
            target.bQueued = false;
            targets[index] = target;
            BringUpTo(index, true);
            if (false == Running) return;
        }
    }

    private void Flash(TreeObj _tree, bool _bWhite) => _tree.treeVisualComponent.PlayTintFlash(true == _bWhite ? Color.white : CutGray, ShortFlash);

    // 나무의 몫만큼 때린다. 타격음은 가까이 겹치면 하나만 낸다.
    // _bDefer면 첫 타 뒤로 쓰러질 타를 미루고 타격음만 낸다.
    private void BringUpTo(int _target, bool _bDefer)
    {
        Target target = targets[_target];
        int goal = Mathf.Min(MaxHits, target.due);
        bool bSounded = time - cutSoundAt < CutSoundGap;
        bool bHit = false;
        while (target.hits < goal && true == IsPresent(target.tree, target.reuse) && true == host.CanHit(target.tree))
        {
            if (true == _bDefer && 0 < target.hits && true == WouldFall(target))
            {
                if (false == bSounded)
                {
                    host.PlayHitSound(target.tree);
                    cutSoundAt = time;
                }
                break;
            }

            target.hits++;
            targets[_target] = target;
            bool bSound = false == bSounded;
            if (true == bSound) cutSoundAt = time;
            bSounded = true;
            frameHits++;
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

        // 때린 뒤에는 본편 번쩍임 대신 짧은 번쩍임으로 덮는다
        if (true == bHit && true == IsPresent(target.tree, target.reuse)) Flash(target.tree, target.bWhite);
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

    // 벤 기세 그대로 휘어 날며 기본 공격으로 돌아간다(멈추지 않는다)
    private void GoHome(float _dt)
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
    }

    // // 대상

    private void CollectNear()
    {
        host.CollectTrees(center, true == bBig ? halfExtents : FromIso(new Vector2(range, range)), nearTrees);
        if (true == bBig) return;
        for (int i = nearTrees.Count - 1; 0 <= i; i--)
        {
            if (ToIso((Vector2)nearTrees[i].transform.position - center).sqrMagnitude <= range * range) continue;
            nearTrees[i] = nearTrees[nearTrees.Count - 1];
            nearTrees.RemoveAt(nearTrees.Count - 1);
        }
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
        targets.Add(new Target { tree = _tree, reuse = _tree.ReuseCount, guardLoss = -1f });
        return targets.Count - 1;
    }

    // // 움직임과 계산

    // 발동하는 순간 도끼마다 불티가 튄다
    private void Ignite()
    {
        ShakePixels(true == bBig ? 6f : 3.5f, 0.22f);
        if (null == vfx) return;
        for (int i = 0; i < count; i++)
        {
            Vector2 blade = BladeOf(flyers[i]);
            vfx.Ignite(blade.x, blade.y, true == bBig ? 7f : 6f);
        }
    }

    // 날 자리(픽셀)
    private static Vector2 BladeOf(Flyer _flyer)
    {
        int frame = Mathf.RoundToInt((90f - _flyer.facing) / 22.5f) & 15;
        return new Vector2(_flyer.position.x, _flyer.position.y + Hover + _flyer.lift) * Ppu + VFX_NGPlusAxeDance.BladeOffset(frame);
    }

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
