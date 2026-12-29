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
/// [새 게임+ 전용] 도끼군무의 필살 일격.
/// 나무+(10자루)는 도끼가 흩어진다: 가운데에서 바깥으로 번지며 베는 동안 도끼마다 자리에서 자리로 뛰고, 바깥에서 안으로 되돌아오며 크게 벤 뒤 땅에 박는다.
/// 씨앗+(5자루)는 다섯 송이 불꽃이다: 발동한 자리를 가운데 두고 큰 날을 제자리에서 두 번 휘두른다(먼저 왼쪽 절반, 다음에 오른쪽 절반).
/// 그동안 도끼마다 정해진 자리에서 기본 공격 모양의 베기를 두 번 긋는다. 도끼는 베는 동안 자기 날의 머리를 따라 돌고, 옮겨 가는 동안에는 이어진 꼬리를 남긴다.
/// 도끼는 벤 기세 그대로 휘어 기본 공격으로 돌아간다. 액티브 동안 바닥색이 빠졌다가, 나무+는 고정 자리의 70%를 벤 순간, 씨앗+는 두 번째 날이 다 돈 때 돌아온다.
///
/// 연출과 타격을 나눈다. 연출은 가운데를 기준으로 정해 둔 자리와 때대로만 움직이며 나무의 수와 자리에 영향을 받지 않는다.
/// 나무+는 만들 때 고정 자리 30곳의 차례, 도끼의 길, 베기의 값(cues)을 한 번 구워 두고, 범위 안의 나무는 가장 가까운 자리를 벨 때 맞는다.
///
/// 나무마다 다섯 타를 나눠 준다.
///   나무+: 차례가 된 순간 1타 → 난무에 베일 때마다 1타(4타까지) → 큰 베기에서 많아야 2타 → 땅에 박힐 때 남은 타
///   씨앗+: 큰 날이 닿는 순간 2타, 도끼의 베기가 지날 때마다 1타, 그 나무를 마지막으로 지나는 날에서 4타까지 → 내리꽂힐 때 남은 타.
///          도끼의 베기가 지나지 않는 나무는 큰 날 2타 → 0.05초 뒤 2타 → 남은 타
/// 첫 타로 쓰러지는 나무는 바로 쓰러진다. 그다음부터 쓰러질 타는 땅에 박힐 때까지 미룬다(WouldFall). 한 프레임에 때리는 타 수를 넘으면 다음 프레임으로 넘긴다.
///
/// 자리는 월드 땅 좌표, "등각"은 세로를 두 배로 편 평면이다. 중심과 범위, 나무의 차례는 Begin에서 한 번 정하고 끝까지 바꾸지 않는다.
/// 시간은 Tick(dt)로만 흐른다. 순간 멈춤은 게임 전체를 멈추며(host.Stop), 그동안 이 시계는 흐르지 않는다.
/// </summary>
public sealed class NGPlusAxeDanceUltimate
{
    private const float Ppu = 32f;
    private const float Hover = 0.45f;
    private const float TurnSpeed = 720f;
    private const int TargetCapacity = 512;
    private const int MaxHits = NGPlusTuning.AxeDanceUltimateHits;
    private const int FullCutLimit = 40;         // 자국과 불까지 붙이는 나무 수
    private const int SeamCapacity = 256;        // 베고 한 박자 뒤에 터질 것
    private const int HitsPerFrame = 8;          // 한 프레임에 때리는 타 수. 넘으면 그 나무의 몫까지만 때린다
    private const int FallsPerFrame = 8;         // 한 프레임에 미룬 타를 받는 나무 수(한꺼번에 쓰러지는 비용을 나눈다)

    // 도끼의 길
    private const int Hops = 4;                  // 나무+: 도끼마다 자리에서 자리로 뛰는 수
    private const int PathSlots = Hops + 2;      // 출발 자리 + 지나는 곳 + 끝자리
    private const float PoseWindow = 0.042f;     // 자리를 지나는 앞뒤로 구르며 베는 시간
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
    private const float CutSoundGap = 0.05f;     // 이 안의 타격음은 하나로 묶는다
    private const float FallDelay = 0.04f;       // 내리꽂힌 나무가 땅에 닿기까지. 미룬 타는 이때 들어간다
    private const float LossMargin = 1.25f;      // 직전 타의 감소량으로 쓰러질지 가늠할 때의 여유(도중에 과열이 오를 수 있다)
    private const float ShortFlash = 0.05f;      // 본편 번쩍임(0.15초)은 베는 간격보다 길어 나무가 내내 덮인다
    private const float SeamFlash = 0.018f;
    private const float SlashFlat = 0.42f;       // 눕힌 베기 면이 기우는 정도
    private const float SlashLife = 1.12f;       // 베기가 머무는 시간 배율
    private const int BloomShapes = 4;           // 나무+의 난무용 베기 모양 수(VFX의 모양 0~3)

    // 나무+의 고정 자리와 길
    private const int SpotCount = 30;
    private const int ShowSeed = 533;            // 난무가 자리마다 한두 번씩 퍼지고 길이 덜 겹치는 씨앗
    private const float StartRing = 1.6f;        // 길을 구울 때 도끼가 출발한다고 보는 둘레(등각)
    private const float CutHeight = 21f;         // 땅에서 벤 자리까지의 높이(px)
    private const float SpreadWithin = 0.04f;    // 한 자리에 붙은 나무들이 나눠 맞는 시간
    private const float SlitPower = 0.8f;        // 맞은 나무의 자국 크기
    private const float SeamDelay = 0.05f;       // 벤 뒤 틈이 터지는 때

    // 연출 한 건의 종류
    private const int CueSpread = 0;
    private const int CueHop = 1;
    private const int CueBig = 2;
    private const int CueThud = 3;

    // 나무+의 때
    private const float FinalAt = 0.64f;         // 마지막 베기를 시작하는 때
    private const float SwingTime = 0.6f;        // 그 뒤 도끼가 휘도는 시간
    private const float HopPixels = 24f;         // 큰 베기 전에 나무가 떠오르는 높이

    // 씨앗+의 두 번 휘두르기
    private const int SweepCount = 2;
    private const int BladeSize = 3;
    private const float BladeLife = 0.56f;       // 큰 날 한 장의 수명
    private const float BladeSpan = 0.224f;      // 날 머리가 다 도는 시간(수명의 0.4)
    private const float BladeHeight = 20f;       // 날이 도는 높이(px)
    private const float SwingLift = 0.3f;
    private const float FollowDelay = 0.05f;     // 벤 뒤 둘째 몫(2타)까지
    private const float HomeDelay = 0.05f;       // 둘째 휘두름 끝에서 기본 공격으로 돌아가기까지
    private const float ThudDelay = 0.1f;        // 그 뒤 내리꽂기까지
    private const float HomeTime = 0.42f;        // 돌아가기 시작해 액티브가 끝나기까지
    private const float MidStop = 0.035f;        // 휘두르는 한가운데의 순간 멈춤
    private const float LastStop = 0.05f;        // 마지막 나무의 순간 멈춤
    private const float PackFlashTime = 0.042f;

    // 씨앗+의 다섯 송이 불꽃: 도끼마다 두 자리에서 한 번씩 벤다
    private const int Petals = 5;                // 도끼 수
    private const int PetalCount = Petals * 2;   // 베는 자리 수
    private const int PetalOrders = 3125;        // 도끼와 첫 자리를 짝짓는 가짓수를 훑는 범위(5의 5제곱)
    private const float PetalStart = 0.065f;     // 첫 베기의 때
    private const float PetalGap = 0.026f;       // 도끼 차례마다 늦어지는 시간
    private const float PetalAgain = 0.27f;      // 두 번째 베기까지
    private const float PetalTurn = 0.15f;       // 도끼가 날을 따라 도는 시간
    private const float PetalLife = 0.52f;       // 베기 한 장의 수명
    private const int PetalSize = 2;
    private const float PetalHeight = 20f;       // 베는 높이(px)
    private const float PetalSlit = 0.8f;
    private const float PetalInner = 0.3f;       // 날이 지나는 띠의 안쪽 끝(날 반지름에 대한 비율)
    private const float PetalFly = 38f;          // 날아가는 도끼가 한 프레임(60fps)에 넘기지 않으려는 거리(px)
    private const float FlySpin = 900f;          // 날아가며 도는 각속도(도/초)
    private const float CutSpin = 1700f;         // 베며 도는 각속도
    private const int TailSteps = 8;             // 한 프레임의 길을 나눠 꼬리에 넣는 수

    private static readonly int[] PetalOrder = { 0, 2, 4, 1, 3 };

    private static readonly float[] SweepStarts = { 0.04f, 0.32f };
    private static readonly Color PackFlash = new Color32(255, 243, 210, 255);

    // 베기마다 면이 기우는 쪽, 베기 크기 차례(번지는 베기, 난무)
    private static readonly int[] CutShears = { 0, 0, 1, 0, -1 };
    private static readonly int[] SpreadSizes = { 2, 1, 2, 1, 0 };
    private static readonly int[] HopSizes = { 2, 1, 2, 0, 1 };
    private static readonly Color CutGray = new Color32(133, 122, 127, 255);

    // 가운데에서 본 고정 자리(월드)
    private static readonly Vector2[] Spots =
    {
        new Vector2(-8.5f, 3.9f), new Vector2(-6f, 4.3f), new Vector2(-3.4f, 3.5f), new Vector2(-1f, 4.2f), new Vector2(1.7f, 3.6f),
        new Vector2(4.4f, 4.1f), new Vector2(7f, 2.8f), new Vector2(-7.4f, 1.9f), new Vector2(-4.8f, 1.6f), new Vector2(-2.1f, 1.5f),
        new Vector2(0.9f, 1.6f), new Vector2(3.4f, 1.8f), new Vector2(5.7f, 1.1f), new Vector2(8.7f, 0.8f), new Vector2(-8.8f, -0.5f),
        new Vector2(-6f, -0.8f), new Vector2(-3.6f, -0.9f), new Vector2(1.35f, -0.35f), new Vector2(3.9f, -0.9f), new Vector2(6.9f, -1.2f),
        new Vector2(-7.2f, -2.9f), new Vector2(-4.6f, -3.1f), new Vector2(-1.8f, -2.7f), new Vector2(0.8f, -3f), new Vector2(3.2f, -3.3f),
        new Vector2(5.6f, -3.4f), new Vector2(8.6f, -3.1f), new Vector2(-2.6f, -4.9f), new Vector2(2f, -5f), new Vector2(6.9f, -5f),
    };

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
        internal readonly Vector2[] points = new Vector2[PathSlots];
        internal readonly Vector2[] pointVelocities = new Vector2[PathSlots];
        internal readonly float[] times = new float[PathSlots];
        internal readonly float[] spins = new float[PathSlots];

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
        public float loss;          // 한 타에 줄어든 가장 큰 체력(0이면 아직 모른다)
        public float guardLoss;     // 배리어나 포자막이 있을 때 한 타에 줄어든 가장 큰 체력(음수면 아직 모른다)
        public bool bQueued;
        public bool bWhite;         // 번쩍임 색: 마지막 베기부터 흰색
    }

    // 씨앗+의 도끼 베기 한 곳. (x, y)는 PutBloom에 넣는 벤 자리(px)
    private struct Petal
    {
        public float time, x, y, angle, side;
        public bool bCut;
    }

    // 씨앗+의 도끼 베기가 나무를 지나는 한 번
    private struct Pass
    {
        public float time, angle, side;
        public int finale;
        public bool bLast;        // 그 나무를 마지막으로 지나는 것(여기서 4타까지 채운다)
    }

    // 나무 한 그루의 차례. 나무+의 큰 베기와 박힘의 때는 마지막 베기를 시작한 때부터 잰다
    private struct Finale
    {
        public int target;
        public float order;         // 차례를 정하는 값
        public int spot;            // 나무+: 맞춰 맞는 고정 자리
        public int hops;            // 나무+: 난무에 맞은 수
        public float delay;         // 나무+: 자리의 때보다 늦게 맞는 시간
        public float firstTime;     // 나무+: 번지는 베기의 때. 씨앗+: 날에 베인 때
        public float strikeTime;    // 나무+: 큰 베기. 씨앗+: 휘두름을 시작하고 날이 닿기까지
        public float landTime;      // 땅에 박힘
        public float angle;         // 씨앗+: 가운데에서 본 방향(라디안)
        public bool bFull;          // 자국과 불까지 붙인다
        public bool bStruck;
        public bool bLanded;
        public bool bFallen;
        public int passes;        // 씨앗+: 지나는 도끼 베기 수
        public float lastPass;    // 씨앗+: 그 가운데 마지막 때
    }

    // 씨앗+: 휘두름 한 번
    private struct Sweep
    {
        public float angle;         // 휘두름의 가운데 방향(라디안)
        public float side;          // 도는 쪽(1, -1)
        public float time;          // 시작한 때
        public int first, end;      // 벨 나무(finale의 자리)
        public bool bStarted;
        public bool bMiddle;
    }

    // 베고 한 박자 뒤에 터지는 것. bSpot이면 고정 자리에서 솟는 불길과 불똥, 아니면 그 나무의 번쩍임과 밀림
    private struct Seam
    {
        public TreeObj tree;
        public int reuse;
        public int cue;             // 벤 연출의 번호(cues)
        public bool bSpot;
        public float time;
        public float x, y;          // 벤 자리(픽셀)
        public Vector2 way;         // 불똥이 쏟아지는 쪽(y 위)
        public float power;
        public bool bWhite;
    }

    // 나무+의 고정 자리 하나. 때는 구울 때 정한다
    private struct Spot
    {
        public float angle;         // 가운데에서 본 방향(라디안)
        public float firstTime;     // 번지는 베기의 때
        public float strikeTime;    // 큰 베기. 마지막 베기를 시작한 때부터 잰다
        public int spread, hopA, hopB, big; // 이 자리를 베는 cues의 번호(없으면 -1)
    }

    // 나무+의 연출 한 건. 때 차례로 놓는다
    private struct Cue
    {
        public float time;
        public int kind;
        public int spot;
        public int order;           // 같은 종류 안의 차례
        public float heading;       // 난무: 도끼가 나아가는 방향(도)
        public float cut;           // 난무: 긋는 방향(도)
        public float angle;         // 벤 방향(라디안)
        public float side;          // 도는 쪽(1, -1)
        public float life;
        public float power;
        public float gapAngle;
        public int size, shape, shear;
        public bool bGap;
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
    private readonly Sweep[] sweeps = new Sweep[SweepCount];
    // 씨앗+의 다섯 송이 불꽃. petals는 [자리 * 2 + 몇 번째], 도끼별 값은 [도끼 번호]
    private readonly Petal[] petals = new Petal[PetalCount];
    private readonly int[] petalOf = new int[Petals];          // 도끼가 맡은 자리
    private readonly Vector2[] petalFrom = new Vector2[Petals];    // 발동할 때 그려지던 자리(px)
    private readonly Vector2[] petalSpeed = new Vector2[Petals];   // 그때의 속도(px/초)
    private readonly float[] petalLift = new float[Petals];
    private readonly float[] petalFar = new float[Petals * Petals]; // [도끼 * 5 + 자리] 첫 자리까지의 거리(px)
    private readonly float[] petalAngle = new float[Petals];       // 도는 도끼의 각도(도)
    private readonly Vector2[] tailAt = new Vector2[Petals];       // 꼬리를 마지막으로 넣은 자리(px)
    private readonly Pass[] passes = new Pass[TargetCapacity * PetalCount]; // 도끼의 베기가 나무를 지나는 때(때 차례)
    private int passCount;
    private int passNext;
    private readonly Flyer[] plans = new Flyer[NGPlusTuning.AxeDanceCountTier3]; // 나무+: 구워 둔 도끼의 길
    private readonly Spot[] spots = new Spot[SpotCount];
    private readonly int[] spotCounts = new int[SpotCount];      // 자리에 붙은 나무 수
    private readonly int[] spotRanks = new int[SpotCount];
    private Cue[] cues;

    //상태 변수
    private bool bBig;
    private int count;
    private Vector2 center;
    private Vector2 halfExtents;
    private float range;
    private float time;
    private float stopAt;
    private float colorAt;      // 바닥색이 돌아오기 시작하는 때
    private float cutSoundAt;   // 마지막으로 타격음을 낸 때
    private int queueHead;
    private int queueCount;
    private int frameHits;      // 이번 프레임에 때린 타 수
    private int cutNext;        // 씨앗+: 다음에 날이 닿을 나무(finale의 자리)
    private int followNext;     // 씨앗+: 다음에 둘째 몫을 받을 나무
    private float stopFor;      // 씨앗+: 이번 프레임에 걸 순간 멈춤
    private bool bThudded;      // 씨앗+: 내리꽂았다
    private int firstNext;      // 나무+: 다음에 벨 번지는 베기
    private int cueNext;        // 나무+: 다음에 낼 연출
    private uint showDice;      // 고정 자리 연출의 난수. 연출마다 같은 씨앗으로 다시 시작한다
    private uint sparkDice;     // 나는 도끼가 흘리는 불티의 난수. 발동마다 같은 씨앗으로 다시 시작한다
    private int fallIndex;      // 여기 앞의 나무는 모두 땅에 닿았다
    private bool bSwinging;     // 나무+: 도끼가 길을 마치고 휘도는 중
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

    public NGPlusAxeDanceUltimate(INGPlusAxeDanceHost _host, NGPlusTreeRide _ride, int _count)
    {
        host = _host;
        ride = _ride;
        SetCount(_count);
        for (int i = 0; i < plans.Length; i++) plans[i] = new Flyer();
        BakeShow(ShowSeed);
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
        queueHead = queueCount = firstNext = cueNext = fallIndex = cutNext = followNext = passCount = passNext = 0;
        sparkDice = DiceOf(ShowSeed);
        bSwinging = bPeaked = bZoomed = bHome = bThudded = false;
        targets.Clear();
        targetIndices.Clear();
        finale.Clear();
        seams.Clear();
        CollectNear();
        Running = true;

        for (int i = 0; i < count; i++)
        {
            Flyer flyer = flyers[i];
            flyer.order = i;
            flyer.bSpin = false;
            flyer.trailLife = 0f;
            flyer.trailWidth = 1f;
        }

        if (true == bBig)
        {
            TakePaths();
            Gather();
            colorAt = FinalAt + StrikeAt((SpotCount * 7 + 9) / 10 - 1);
        }
        else
        {
            PlanSweeps();
            PlanPetals();
            PlanPasses();
            colorAt = float.MaxValue; // 두 번째 날이 다 돈 때 정해진다
        }

        Ignite();
        if (true == bBig)
        {
            host.Zoom(1.055f, 0.05f, 0f, 0.3f);
            return;
        }
        // 확대는 두 번째 날이 다 도는 때에 함께 풀린다
        float last = SweepStarts[SweepCount - 1] + BladeSpan;
        host.Zoom(1.1f, 0.07f, last - 0.07f, 0.15f);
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
        if (false == bBig)
        {
            TickSweeps(_dt);
            return;
        }
        if (0f <= stopAt && time >= stopAt)
        {
            stopAt = -1f;
            // 규칙 6-6의 0.1초를 프레임 길이가 흔들려도 넘지 않게 조금 짧게 건다
            host.Stop(0.09f);
        }
        TickSeams();
        // 큰 흔들림 앞의 0.35초 동안 천천히 당긴다
        if (false == bZoomed && time >= colorAt - 0.35f)
        {
            bZoomed = true;
            host.Zoom(1.06f, 0.35f, 0f, 0.1f);
        }

        PlayCues();
        float since = time - FinalAt;
        if (false == bSwinging)
        {
            SpreadCuts();
            TreeHops();
            for (int i = 0; i < count; i++)
            {
                if (0f > since) Fly(flyers[i], _dt);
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
        Finish();
    }

    private void Finish()
    {
        Running = false;
        for (int i = 0; i < count; i++) flyers[i].trailLife = 0f;
    }

    // // 차례 정하기

    // 나무+: 범위 안의 나무를 가장 가까운 고정 자리에 붙이고 베이는 때를 정한다
    private void Gather()
    {
        for (int i = 0; i < nearTrees.Count; i++)
        {
            int index = Find(nearTrees[i]);
            if (0 > index) continue;

            Vector2 at = (Vector2)nearTrees[i].transform.position - center;
            Finale item = default;
            item.target = index;
            item.order = float.MaxValue;
            for (int s = 0; s < SpotCount; s++)
            {
                float distance = (Spots[s] - at).sqrMagnitude;
                if (item.order <= distance) continue;
                item.order = distance;
                item.spot = s;
            }
            Insert(in item);
        }

        // 한 자리에 붙은 나무는 가까운 것부터 나눠 맞는다
        System.Array.Clear(spotCounts, 0, SpotCount);
        System.Array.Clear(spotRanks, 0, SpotCount);
        int total = finale.Count;
        for (int i = 0; i < total; i++) spotCounts[finale[i].spot]++;
        for (int i = 0; i < total; i++)
        {
            Finale item = finale[i];
            item.delay = SpreadWithin * spotRanks[item.spot]++ / spotCounts[item.spot];
            item.firstTime = spots[item.spot].firstTime + item.delay;
            item.strikeTime = spots[item.spot].strikeTime + item.delay;
            item.landTime = item.strikeTime + 0.17f;
            item.order = item.strikeTime;
            finale[i] = item;
        }

        // 큰 베기 차례로 다시 놓는다
        for (int i = 1; i < total; i++)
        {
            Finale item = finale[i];
            int at = i;
            while (0 < at && finale[at - 1].order > item.order)
            {
                finale[at] = finale[at - 1];
                at--;
            }
            finale[at] = item;
        }

        for (int i = 0; i < total; i++)
        {
            Finale item = finale[i];
            item.bFull = IsFull(i, total);
            finale[i] = item;

            int at = i;
            while (0 < at && finale[firstOrder[at - 1]].firstTime > item.firstTime)
            {
                firstOrder[at] = firstOrder[at - 1];
                at--;
            }
            firstOrder[at] = i;
        }
    }

    // order가 작은 것부터 놓는다(같으면 먼저 넣은 것이 앞)
    private void Insert(in Finale _item)
    {
        int at = finale.Count;
        finale.Add(default);
        while (0 < at && finale[at - 1].order > _item.order)
        {
            finale[at] = finale[at - 1];
            at--;
        }
        finale[at] = _item;
    }

    // 많으면 고르게 뽑은 나무만 자국과 불까지 붙인다. 피해는 모두 같다.
    private static bool IsFull(int _index, int _total) => FullCutLimit >= _total || (_index + 1) * FullCutLimit / _total != _index * FullCutLimit / _total;

    // 씨앗+: 나무를 왼쪽과 오른쪽 절반으로 나눠 날 머리가 지나는 차례로 놓는다
    private void PlanSweeps()
    {
        for (int i = 0; i < nearTrees.Count; i++)
        {
            int index = Find(nearTrees[i]);
            if (0 <= index) isoSpots[index] = ToIso((Vector2)nearTrees[i].transform.position - center);
        }

        sweeps[0] = new Sweep { angle = Mathf.PI, side = 1f };
        sweeps[1] = new Sweep { angle = 0f, side = -1f };

        float sweep = VFX_NGPlusAxeDance.BloomSweepOf(VFX_NGPlusAxeDance.BloomHeavy);
        int second = 0;
        for (int t = 0; t < targets.Count; t++)
        {
            Finale item = default;
            item.target = t;
            item.angle = Mathf.Atan2(isoSpots[t].y, isoSpots[t].x);
            int s = 0f < Mathf.Cos(item.angle) ? 1 : 0;
            second += s;
            float turn = (item.angle - sweeps[s].angle) * sweeps[s].side;
            turn = Mathf.Atan2(Mathf.Sin(turn), Mathf.Cos(turn));
            // 날 머리가 그 나무의 각도를 지나는 때
            float head = Mathf.Clamp(0.5f + turn / sweep, 0.08f, 1f);
            item.strikeTime = VFX_NGPlusAxeDance.BloomArrive(VFX_NGPlusAxeDance.BloomHeavy, head) * BladeLife * 0.1f;
            item.order = s * 10f + turn;
            Insert(in item);
        }

        int total = finale.Count;
        for (int i = 0; i < total; i++)
        {
            Finale item = finale[i];
            item.bFull = IsFull(i, total);
            finale[i] = item;
        }
        sweeps[0].end = sweeps[1].first = total - second;
        sweeps[1].end = total;
    }

    // 다섯 송이 불꽃의 자리 열 곳을 정하고, 도끼마다 첫 자리를 맡긴다. 자리는 가운데만 따르고 나무에 영향을 받지 않는다
    private void PlanPetals()
    {
        for (int j = 0; j < Petals; j++)
        {
            for (int l = 0; l < 2; l++)
            {
                float around = Mathf.PI * 2f * (j / (float)Petals + 0.03f) + (1 == l ? Mathf.PI * 2f * 0.1f : 0f);
                float distance = 0 == l ? (0 == j % 2 ? 4.2f : 3.1f) : (0 == j % 2 ? 3.2f : 4.2f);
                Vector2 ground = center + FromIso(new Vector2(Mathf.Cos(around), Mathf.Sin(around)) * distance);
                petals[j * 2 + l] = new Petal
                {
                    time = PetalStart + PetalGap * PetalOrder[j] + PetalAgain * l,
                    x = ground.x * Ppu,
                    y = ground.y * Ppu + PetalHeight,
                    angle = around + (0 == l ? 0.7f : -0.7f),
                    side = 0 != (j + l) % 2 ? 1f : -1f,
                };
            }
        }

        for (int i = 0; i < Petals; i++)
        {
            Flyer flyer = flyers[i];
            petalFrom[i] = (flyer.position + new Vector2(0f, Hover + flyer.lift)) * Ppu;
            petalSpeed[i] = flyer.velocity * Ppu;
            petalLift[i] = flyer.lift;
            petalAngle[i] = i * 72f;
            tailAt[i] = petalFrom[i];
        }
        MatchPetals();
    }

    // 도끼와 첫 자리를 짝짓는 모든 경우에서, 한 프레임에 멀리 날아야 하는 짝을 피하고 거리 제곱의 합이 가장 작은 것을 고른다
    private void MatchPetals()
    {
        // 짝마다 거리를 한 번만 구해 둔다
        for (int j = 0; j < Petals; j++)
        {
            Vector2 head = HeadOf(in petals[j * 2], 0f);
            for (int i = 0; i < Petals; i++) petalFar[i * Petals + j] = (head - petalFrom[i]).magnitude;
        }

        int best = 0;
        float bestScore = float.MaxValue;
        for (int code = 0; code < PetalOrders; code++)
        {
            int rest = code;
            int used = 0;
            float sum = 0f;
            float far = 0f;
            int i = 0;
            for (; i < Petals; i++)
            {
                int j = rest % Petals;
                rest /= Petals;
                if (0 != (used & 1 << j)) break;
                used |= 1 << j;
                float distance = petalFar[i * Petals + j];
                sum += distance * distance;
                far = Mathf.Max(far, distance / petals[j * 2].time);
            }
            if (Petals != i) continue;
            float score = sum + 1000000f * Mathf.Max(0f, far / 60f - PetalFly);
            if (score >= bestScore) continue;
            bestScore = score;
            best = code;
        }
        for (int i = 0; i < Petals; i++)
        {
            petalOf[i] = best % Petals;
            best /= Petals;
        }
    }

    // 도끼의 베기마다 지나는 나무와 그 때를 한 번 계산해 때 차례로 담고, 나무마다 마지막으로 지나는 것을 표시한다
    private void PlanPasses()
    {
        float radius = VFX_NGPlusAxeDance.BloomRadiusOf(VFX_NGPlusAxeDance.BloomCircle, PetalSize);
        float sweep = VFX_NGPlusAxeDance.BloomSweepOf(VFX_NGPlusAxeDance.BloomCircle);
        for (int f = 0; f < finale.Count; f++)
        {
            Finale item = finale[f];
            Target target = targets[item.target];
            if (false == IsPresent(target.tree, target.reuse)) continue;
            Vector2 foot = (Vector2)target.tree.transform.position * Ppu;
            for (int s = 0; s < PetalCount; s++)
            {
                Petal petal = petals[s];
                Vector2 offset = new Vector2(foot.x - petal.x, (foot.y - (petal.y - PetalHeight)) / VFX_NGPlusAxeDance.BloomFlatOf(VFX_NGPlusAxeDance.BloomCircle));
                float reach = offset.magnitude / radius;
                if (PetalInner > reach || 1f < reach) continue;

                float around = Mathf.Atan2(offset.y, offset.x);
                float turn = around - VFX_NGPlusAxeDance.BloomWay(petal.angle);
                turn = petal.side * Mathf.Atan2(Mathf.Sin(turn), Mathf.Cos(turn));
                float head = Mathf.Clamp(0.5f + turn / sweep, 0.02f, 1f);
                float age = Mathf.Max(0f, VFX_NGPlusAxeDance.BloomArrive(VFX_NGPlusAxeDance.BloomCircle, head)) * PetalLife * 0.1f;
                Pass pass = new Pass { time = petal.time + age, finale = f, angle = around, side = petal.side };

                int at = passCount++;
                while (0 < at && passes[at - 1].time > pass.time)
                {
                    passes[at] = passes[at - 1];
                    at--;
                }
                passes[at] = pass;
                item.passes++;
                item.lastPass = Mathf.Max(item.lastPass, pass.time);
            }
            finale[f] = item;
        }

        // 마지막으로 지나는 것이 큰 날이 아니라 도끼의 베기면, 그 베기에서 4타까지 채운다
        for (int p = 0; p < passCount; p++)
        {
            Pass pass = passes[p];
            Finale item = finale[pass.finale];
            pass.bLast = pass.time >= item.lastPass && item.lastPass > BigCutAt(pass.finale);
            passes[p] = pass;
        }
    }

    // finale의 _index번째 나무를 큰 날이 지나는 때
    private float BigCutAt(int _index) => SweepStarts[_index < sweeps[0].end ? 0 : 1] + finale[_index].strikeTime;

    private static Vector2 HeadOf(in Petal _petal, float _age) =>
        VFX_NGPlusAxeDance.BloomHeadAt(PetalSize, _petal.x, _petal.y, _petal.angle, _petal.side, _age, PetalLife);

    // // 고정 자리의 연출 굽기(나무+). 만들 때 한 번만 부른다

    // 자리마다 번지는 차례와 마지막 차례를 정하고, 도끼의 길과 베기의 값을 때 차례로 놓는다
    private void BakeShow(int _seed)
    {
        System.Random dice = new System.Random(_seed);
        int axes = plans.Length;
        float[] firsts = new float[SpotCount];
        float[] orders = new float[SpotCount];
        for (int s = 0; s < SpotCount; s++)
        {
            Vector2 iso = ToIso(Spots[s]);
            // 번질 때는 안에서 바깥으로, 마지막에는 바깥에서 안으로
            float far = Mathf.Clamp01(iso.magnitude / 12.5f);
            firsts[s] = Mathf.Pow(far, 0.9f) + Range(dice, 0f, 0.12f);
            orders[s] = 1f - far + Range(dice, 0f, 0.12f);
            spots[s] = new Spot { angle = Mathf.Atan2(iso.y, iso.x), hopA = -1, hopB = -1 };
        }
        int[] spreadRank = new int[SpotCount];
        for (int s = 0; s < SpotCount; s++)
        {
            int strike = 0;
            for (int o = 0; o < SpotCount; o++)
            {
                if (orders[o] < orders[s] || (orders[o] == orders[s] && o < s)) strike++;
                if (firsts[o] < firsts[s] || (firsts[o] == firsts[s] && o < s)) spreadRank[s]++;
            }
            spots[s].strikeTime = StrikeAt(strike);
            spots[s].firstTime = 0.02f + 0.34f * spreadRank[s] / (SpotCount - 1);
        }

        int[,] marks = new int[axes, PathSlots]; // 길의 칸마다 지나는 자리
        int[] routed = new int[SpotCount];
        int[] turns = new int[axes];
        for (int i = 0; i < axes; i++)
        {
            Flyer plan = plans[i];
            plan.pathCount = 1;
            plan.points[0] = Direction(360f * i / axes) * StartRing;
            plan.pointVelocities[0] = Vector2.zero;
            plan.times[0] = 0f;
            turns[i] = i;
        }
        float total = axes * Hops;
        int hops = 0;
        for (int hop = 0; hop < Hops; hop++)
        {
            for (int i = axes - 1; 0 < i; i--)
            {
                int k = dice.Next(i + 1);
                int swap = turns[i];
                turns[i] = turns[k];
                turns[k] = swap;
            }
            for (int n = 0; n < axes; n++)
            {
                int axe = turns[n];
                int best = NextHop(axe, hop, marks, routed, dice);
                if (0 > best) continue;

                routed[best]++;
                Flyer plan = plans[axe];
                marks[axe, plan.pathCount] = best;
                AddPoint(plan, ToIso(Spots[best]) + new Vector2(0f, -0.24f), 0.1f + 0.49f * Mathf.Pow((hop * axes + n + 0.5f) / total, 0.58f), dice);
                hops++;
            }
        }
        for (int i = 0; i < axes; i++) ClosePath(plans[i], dice);

        // 번지는 베기, 난무, 큰 베기, 내리꽂기를 모아 때 차례로 놓는다
        cues = new Cue[SpotCount * 3 + hops];
        int filled = 0;
        for (int s = 0; s < SpotCount; s++)
        {
            cues[filled++] = new Cue { time = spots[s].firstTime, kind = CueSpread, spot = s, order = spreadRank[s] };
            cues[filled++] = new Cue { time = FinalAt + spots[s].strikeTime, kind = CueBig, spot = s };
            cues[filled++] = new Cue { time = FinalAt + spots[s].strikeTime + 0.17f, kind = CueThud, spot = s };
        }
        for (int i = 0; i < axes; i++)
        {
            Flyer plan = plans[i];
            for (int j = 1; j < plan.pathCount - 1; j++)
            {
                cues[filled++] = new Cue { time = plan.times[j], kind = CueHop, spot = marks[i, j], heading = Angle(plan.pointVelocities[j]) };
            }
        }
        for (int i = 1; i < cues.Length; i++)
        {
            Cue cue = cues[i];
            int at = i;
            while (0 < at && cues[at - 1].time > cue.time)
            {
                cues[at] = cues[at - 1];
                at--;
            }
            cues[at] = cue;
        }

        // 벨 때마다 도는 쪽을 뒤집고, 같은 자리의 다음 베기는 반대로 되돌아온다
        int[] spotTurns = new int[SpotCount];
        for (int s = 0; s < SpotCount; s++) spotTurns[s] = FirstTurn(Spots[s]);
        int mix = 0;
        int hopOrder = 0;
        for (int i = 0; i < cues.Length; i++)
        {
            Cue cue = cues[i];
            ref Spot spot = ref spots[cue.spot];
            if (CueThud == cue.kind) continue;

            if (CueSpread == cue.kind)
            {
                spot.spread = i;
                cue.angle = spot.angle + (0 != cue.order % 2 ? 0.5f : -0.5f) + Range(dice, -0.25f, 0.25f);
                cue.size = SpreadSizes[cue.order % SpreadSizes.Length];
                cue.power = 1.15f;
                cue.life = 0.26f;
            }
            else if (CueHop == cue.kind)
            {
                if (0 > spot.hopA) spot.hopA = i;
                else spot.hopB = i;
                cue.order = hopOrder++;
                // 둘레를 도는 방향에서 50도 안으로 긋는다
                float around = spot.angle * Mathf.Rad2Deg + 90f;
                cue.cut = around + Mathf.Clamp(Mathf.DeltaAngle(around, cue.heading), -50f, 50f);
                cue.angle = cue.cut * Mathf.Deg2Rad - Mathf.PI * 0.5f;
                cue.size = HopSizes[cue.order % HopSizes.Length];
                cue.power = 0.95f;
                cue.life = 0.29f;
            }
            else
            {
                spot.big = i;
                cue.angle = spot.angle + Range(dice, -0.12f, 0.12f);
                cue.size = 2;
                cue.power = 1.35f;
                cue.life = 0.27f;
            }

            mix++;
            int turn = spotTurns[cue.spot]++;
            cue.side = 0 != mix % 2 ? 1f : -1f;
            if (0 != turn % 2) cue.angle += Mathf.PI;
            if (0f > cue.side && 0 != (turn & 2)) cue.angle += Mathf.PI;
            cue.shear = CutShears[mix % CutShears.Length];
            cue.shape = mix % BloomShapes;
            float jitter = (0 == dice.Next(2) ? -1f : 1f) * Range(dice, 0.1f, 0.4f);
            cue.gapAngle = cue.angle + jitter;
            // 작은 베기의 틈은 두 번에 한 번
            cue.bGap = 1.2f <= cue.power || 0 == mix % 2;
            cues[i] = cue;
        }
    }

    // _order번째(0부터)로 크게 베는 때
    private static float StrikeAt(int _order) => 0.01f + 0.3f / (SpotCount - 1) * _order;

    private static void AddPoint(Flyer _plan, Vector2 _point, float _time, System.Random _dice)
    {
        int i = _plan.pathCount++;
        _plan.points[i] = _point;
        _plan.times[i] = _time;
        _plan.spins[i] = Range(_dice, -30f, 30f);
    }

    // 끝자리를 더하고 지나는 곳마다의 속도를 정한다
    private static void ClosePath(Flyer _plan, System.Random _dice)
    {
        int last = _plan.pathCount - 1;
        Vector2 from = _plan.points[last];
        float radius = Mathf.Max(2f, from.magnitude);
        float angle = Mathf.Atan2(from.y, from.x) + Mathf.Min(1.1f, 4.6f / radius);
        float reach = Mathf.Clamp(radius + 0.8f, 3f, 11.4f);
        AddPoint(_plan, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * reach, Mathf.Max(FinalAt, _plan.times[last] + 0.08f), _dice);
        _plan.pointVelocities[_plan.pathCount - 1] = new Vector2(-Mathf.Sin(angle), Mathf.Cos(angle)) * 40f;

        for (int i = 1; i < _plan.pathCount - 1; i++)
        {
            _plan.pointVelocities[i] = (_plan.points[i + 1] - _plan.points[i - 1]) / (_plan.times[i + 1] - _plan.times[i - 1]) * 0.95f;
        }
    }

    // _axe번째 도끼가 다음에 뛸 자리. 없으면 -1
    private int NextHop(int _axe, int _hop, int[,] _marks, int[] _routed, System.Random _dice)
    {
        Flyer plan = plans[_axe];
        Vector2 from = plan.points[plan.pathCount - 1];
        Vector2 came = 1 < plan.pathCount ? from - plan.points[plan.pathCount - 2] : Vector2.zero;
        came = 0.001f < came.magnitude ? came.normalized : Vector2.zero;
        float ring = 0 == _hop ? 3f : 1 == _hop ? 5.8f : 2 == _hop ? 8.6f : 11f;
        int best = -1;
        float bestScore = float.MaxValue;
        for (int i = 0; i < SpotCount; i++)
        {
            bool bPassed = false;
            for (int j = 1; j < plan.pathCount; j++) bPassed |= _marks[_axe, j] == i;
            if (true == bPassed) continue;

            Vector2 iso = ToIso(Spots[i]);
            Vector2 to = iso - from;
            float length = Mathf.Max(0.001f, to.magnitude);
            Vector2 way = to / length;
            Vector2 middle = (from + iso) * 0.5f;
            float wayCost = 3.2f * (1f + (middle.y * way.x - middle.x * way.y) / Mathf.Max(0.001f, middle.magnitude));
            float score = Mathf.Abs(length - (0 < _hop ? 4.8f : 4f)) + _routed[i] * 8f + Range(_dice, 0f, 1f) + wayCost * 1.3f
                          + Mathf.Abs(iso.magnitude - ring) * 1.5f;
            if (2f > length) score += 6f;
            if (1 < plan.pathCount) score += 1.5f * (1f - Vector2.Dot(way, came));
            if (bestScore <= score) continue;

            bestScore = score;
            best = i;
        }
        return best;
    }

    // 도끼마다 지금 자리에서 첫 자리가 가까운 길을 맡긴다. 첫 구간의 출발점과 속도만 그 도끼의 지금 값이다
    private void TakePaths()
    {
        int flying = Mathf.Min(count, plans.Length);
        int taken = 0;   // 비트마다 맡은 길
        int busy = 0;    // 비트마다 길을 맡은 도끼
        for (int n = 0; n < flying; n++)
        {
            int axe = 0;
            int path = 0;
            float best = float.MaxValue;
            for (int i = 0; i < flying; i++)
            {
                if (0 != (busy & 1 << i)) continue;
                Vector2 from = ToIso(flyers[i].position - center);
                for (int p = 0; p < plans.Length; p++)
                {
                    if (0 != (taken & 1 << p)) continue;
                    float distance = (plans[p].points[1] - from).sqrMagnitude;
                    if (best <= distance) continue;
                    best = distance;
                    axe = i;
                    path = p;
                }
            }
            busy |= 1 << axe;
            taken |= 1 << path;

            Flyer flyer = flyers[axe];
            Flyer plan = plans[path];
            flyer.pathCount = plan.pathCount;
            System.Array.Copy(plan.points, flyer.points, plan.pathCount);
            System.Array.Copy(plan.pointVelocities, flyer.pointVelocities, plan.pathCount);
            System.Array.Copy(plan.times, flyer.times, plan.pathCount);
            System.Array.Copy(plan.spins, flyer.spins, plan.pathCount);
            Vector2 velocity = ToIso(flyer.velocity);
            flyer.points[0] = ToIso(flyer.position - center);
            flyer.pointVelocities[0] = new Vector2(Mathf.Clamp(velocity.x, -26f, 26f), Mathf.Clamp(velocity.y, -26f, 26f));
        }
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

        if (null == vfx || Next(ref sparkDice, 0f, 1f) >= SparkRate * _dt) return;
        Vector2 blade = BladeOf(_flyer);
        Vector2 moving = ToIso(_flyer.velocity) * (Ppu * 0.3f);
        float vx = -moving.x * Next(ref sparkDice, 0.05f, 0.2f);
        float vy = -moving.y * Next(ref sparkDice, 0.05f, 0.2f) + Next(ref sparkDice, 5f, 40f);
        float size = Next(ref sparkDice, 1.4f, 2.6f);
        int tone = (int)Next(ref sparkDice, 0f, 3f);
        int kind = 0.5f > Next(ref sparkDice, 0f, 1f) ? VFX_NGPlusAxeDance.KindDiamond : VFX_NGPlusAxeDance.KindStreak;
        vfx.Spray(blade.x, blade.y, vx, vy, size, _flyer.position.y * Ppu, tone, kind, Next(ref sparkDice, 0.2f, 0.42f), 3f);
    }

    // // 고정 자리의 연출(나무+). 나무를 읽지 않는다

    private void PlayCues()
    {
        while (cueNext < cues.Length && time >= cues[cueNext].time)
        {
            int index = cueNext++;
            Cue cue = cues[index];
            showDice = DiceOf(index);
            Vector2 ground = (center + Spots[cue.spot]) * Ppu;
            if (CueThud == cue.kind)
            {
                SpotThud(ground);
                continue;
            }

            float x = ground.x;
            float y = ground.y + CutHeight;
            if (CueSpread == cue.kind)
            {
                if (0 == cue.order) ShakePixels(7f, 0.4f);
                else ShakePixels(3.2f, 0.12f);
                CutShow(index, x, y, ground.y);
                if (null == vfx) continue;
                vfx.Chips(x, y, ShowRange(0f, 360f), 6, 300f, 2.9f, ground.y);
                vfx.Glitter(x, y, 3, 20f, 24f);
            }
            else if (CueHop == cue.kind)
            {
                ShakePixels(1.6f + cue.order / (float)(plans.Length * Hops) * 2.2f, 0.1f);
                CutShow(index, x, y, ground.y);
                if (null == vfx) continue;
                vfx.AddFlash(x, y, 5f, 0.055f);
                vfx.Chips(x, y, cue.cut, 7, 270f, 2.8f, ground.y);
            }
            else
            {
                if (false == bPeaked) ShakePixels(4f, 0.12f);
                y += HopPixels;
                CutShow(index, x, y, ground.y);
                if (null != vfx) vfx.Glitter(x, y, 6, 20f, 24f);
            }
        }
    }

    // 넓은 날이 지나가고, 한 박자 뒤 그 길대로 틈이 벌어지며 불똥이 벤 쪽으로 쏟아진다. _x,_y는 벤 자리(픽셀)
    private void CutShow(int _cue, float _x, float _y, float _ground)
    {
        if (null == vfx) return;
        Cue cue = cues[_cue];
        vfx.PutBloom(cue.shape, cue.size, _x, _y, cue.angle, cue.side, _y - _ground, cue.life * SlashLife, cue.shear);
        if (true == cue.bGap) vfx.PutGap(1.2f < cue.power ? 1 : 0, _x, _y, cue.gapAngle, cue.side, SeamDelay);
        AddSeam(null, _cue, _x, _y, CutWay(in cue), cue.power);
    }

    // 베기가 나아가며 불똥을 쏟는 쪽(y 위)
    private static Vector2 CutWay(in Cue _cue)
    {
        float sin = Mathf.Sin(_cue.angle);
        return _cue.side * new Vector2(-sin, Mathf.Cos(_cue.angle) * 0.5f + sin * SlashFlat * _cue.shear);
    }

    private void AddSeam(TreeObj _tree, int _cue, float _x, float _y, Vector2 _way, float _power)
    {
        if (SeamCapacity <= seams.Count) return;
        seams.Add(new Seam
        {
            tree = _tree, reuse = null == _tree ? 0 : _tree.ReuseCount, bSpot = null == _tree, cue = _cue, time = time + SeamDelay, x = _x, y = _y, way = _way,
            power = _power, bWhite = CueBig == cues[_cue].kind,
        });
    }

    // 고정 자리에서 솟는 불길과 튀는 것. _ground는 자리의 밑동(픽셀)
    private void SpotThud(Vector2 _ground)
    {
        if (null == vfx) return;
        float x = _ground.x;
        float y = _ground.y;
        for (int i = 0; i < 5; i++)
        {
            float z = (i - 2) * 7.5f + ShowRange(-3f, 3f);
            float height = 2 == i ? 50f : 1 == i ? 32f : 3 == i ? 34f : 0 == i ? 18f : 20f;
            float tall = height * ShowRange(0.85f, 1.15f);
            float width = ShowRange(3.4f, 5.4f);
            vfx.AddGush(x + z, y - 4f + Mathf.Abs(z) * 0.2f, tall, width, ShowRange(0.2f, 0.36f));
        }
        vfx.Drops(x, y + 4f, 12, 210f, 260f, y);
        vfx.Blaze(x, y + 6f, 7, 230f, 5f, 60f);
        vfx.Chips(x, y + 8f, 90f, 8, 230f, 3f, y);
    }

    // // 맞은 나무(나무+)

    // 차례가 된 나무를 가운데에서 바깥으로 벤다
    private void SpreadCuts()
    {
        while (firstNext < finale.Count && time >= finale[firstOrder[firstNext]].firstTime)
        {
            Finale item = finale[firstOrder[firstNext++]];
            Target target = targets[item.target];
            if (false == IsPresent(target.tree, target.reuse)) continue;

            if (null != vfx && true == item.bFull) vfx.AddBurn(target.tree, 0.6f, 0.9f);
            ride.Hop(target.tree, 150f);
            Flash(target.tree, false);
            Request(item.target, 1, MaxHits - 1, false);
            Mark(in item, target.tree, spots[item.spot].spread);
        }
    }

    // 난무가 지나는 자리의 나무를 벤다
    private void TreeHops()
    {
        for (int i = 0; i < finale.Count; i++)
        {
            Finale item = finale[i];
            while (2 > item.hops)
            {
                int cue = 0 == item.hops ? spots[item.spot].hopA : spots[item.spot].hopB;
                if (0 > cue || time < cues[cue].time + item.delay) break;
                item.hops++;
                finale[i] = item;

                Target target = targets[item.target];
                if (false == IsPresent(target.tree, target.reuse)) continue;

                if (null != vfx && true == item.bFull) vfx.AddBurn(target.tree, 0.5f, 0.85f);
                ride.Hop(target.tree, 135f);
                ride.Jolt(target.tree, new Vector2(Mathf.Cos(cues[cue].heading * Mathf.Deg2Rad) * 4f, 0f));
                Flash(target.tree, false);
                Request(item.target, 1, MaxHits - 1, false);
                Mark(in item, target.tree, cue);
            }
        }
    }

    // 맞은 나무에는 그 자리 베기의 방향으로 자국이 남고 한 박자 뒤에 밀린다
    private void Mark(in Finale _item, TreeObj _tree, int _cue)
    {
        if (null == vfx || false == _item.bFull) return;
        Cue cue = cues[_cue];
        Vector2 way = cue.side * new Vector2(-Mathf.Sin(cue.angle), 0.5f * Mathf.Cos(cue.angle));
        vfx.AddSlit(_tree, way.normalized, SlitPower);
        Vector2 spot = CutSpot(_tree);
        AddSeam(_tree, _cue, spot.x, spot.y, CutWay(in cue), cue.power);
    }

    // // 씨앗+: 제자리에서 크게 두 번 휘두르기

    private void TickSweeps(float _dt)
    {
        stopFor = 0f;
        for (int s = 0; s < SweepCount; s++)
        {
            if (true == sweeps[s].bStarted || time < SweepStarts[s]) continue;
            sweeps[s].bStarted = true;
            sweeps[s].time = time;
            if (null != vfx)
            {
                vfx.PutBloom(VFX_NGPlusAxeDance.BloomHeavy, BladeSize, center.x * Ppu, center.y * Ppu + BladeHeight, sweeps[s].angle, sweeps[s].side,
                    BladeHeight, BladeLife);
            }
        }

        for (int s = 0; s < SweepCount; s++)
        {
            if (false == sweeps[s].bStarted) break;
            bool bLast = SweepCount - 1 == s;
            if (false == sweeps[s].bMiddle && time >= sweeps[s].time + BladeSpan * 0.5f)
            {
                sweeps[s].bMiddle = true;
                ShakePixels(true == bLast ? 13f : 8f, true == bLast ? 0.3f : 0.18f);
                stopFor = Mathf.Max(stopFor, MidStop);
            }
            while (cutNext < sweeps[s].end && time >= sweeps[s].time + finale[cutNext].strikeTime)
            {
                SweepCut(cutNext++, bLast);
                if (false == Running) return;
            }
        }

        // 두 번째 날이 다 돈 때: 색이 돌아오고 카메라를 찍는다
        Sweep last = sweeps[SweepCount - 1];
        float since = true == last.bStarted ? time - last.time - BladeSpan : -1f;
        if (false == bPeaked && 0f <= since)
        {
            bPeaked = true;
            colorAt = time;
            host.Kick(KickDistance, KickTime);
            stopFor = Mathf.Max(stopFor, LastStop);
        }

        while (followNext < cutNext && time >= finale[followNext].firstTime + FollowDelay)
        {
            Finale item = finale[followNext++];
            Target target = targets[item.target];
            if (0 == item.passes && true == IsPresent(target.tree, target.reuse)) Request(item.target, 2, MaxHits - 1, false);
        }

        while (passNext < passCount && time >= passes[passNext].time)
        {
            PetalCut(passes[passNext++]);
            if (false == Running) return;
        }

        if (HomeDelay > since) MovePetals(_dt);
        else GoHome(_dt);

        if (false == bThudded && HomeDelay + ThudDelay <= since)
        {
            bThudded = true;
            ShakePixels(6f, 0.2f);
            for (int i = 0; i < finale.Count; i++)
            {
                Finale item = finale[i];
                item.bLanded = true;
                item.landTime = time;
                finale[i] = item;
                Thud(in item, item.bFull && i >= last.first);
            }
        }
        Fall(time);
        if (false == Running) return;
        ProcessHits();
        if (false == Running) return;

        // 두 멈춤이 한 프레임에 겹치면 긴 쪽 하나만 건다
        if (0f < stopFor) host.Stop(stopFor);
        if (true == bThudded && HomeDelay + HomeTime <= since && fallIndex >= finale.Count) Finish();
    }

    // 날이 닿은 나무: 번쩍이고 벤 방향으로 자국이 그어지며 튀어 오른 뒤 불이 붙는다
    private void SweepCut(int _index, bool _bLast)
    {
        Finale item = finale[_index];
        item.firstTime = time;
        finale[_index] = item;
        Target target = targets[item.target];
        if (false == IsPresent(target.tree, target.reuse)) return;

        // 날이 나아가는 방향(화면, y 위)
        float side = sweeps[true == _bLast ? SweepCount - 1 : 0].side;
        Vector2 way = (side * new Vector2(-Mathf.Sin(item.angle), 0.5f * Mathf.Cos(item.angle))).normalized;
        Vector2 spot = CutSpot(target.tree);
        ride.Hop(target.tree, true == _bLast ? 210f : 170f);
        ride.SetPush(target.tree, (0f <= way.x ? 1f : -1f) * 340f);
        Flash(target.tree, false);
        // 도끼의 베기가 앞서 지나고 큰 날이 마지막이면 여기서 4타까지 채운다
        bool bFill = 0 < item.passes && item.lastPass <= BigCutAt(_index);
        Request(item.target, true == bFill ? MaxHits - 1 : 2, MaxHits - 1, false);
        if (null == vfx || false == item.bFull || false == Running) return;

        float power = true == _bLast ? 1.15f : 1f;
        vfx.AddSlit(target.tree, way, power);
        vfx.AddBurn(target.tree, 0.36f, 1f, FollowDelay);

        float floor = target.tree.transform.position.y * Ppu;
        int sparks = Mathf.RoundToInt(13f * power);
        for (int i = 0; i < sparks; i++)
        {
            float v = Range(150f, 430f);
            float spread = Range(-0.42f, 0.42f);
            float ahead = Range(-4f, 14f);
            vfx.Spray(spot.x + way.x * ahead, spot.y + way.y * ahead + Range(-3f, 3f),
                (way.x + way.y * spread) * v, (way.y - way.x * spread) * v * 0.8f + Range(20f, 90f),
                Range(1.5f, 2.7f), floor + Range(-10f, 3f), 0 != i % 3 ? i % 2 : 1,
                0 != i % 3 ? VFX_NGPlusAxeDance.KindDiamond : VFX_NGPlusAxeDance.KindCross, Range(0.3f, 0.6f), 2.4f, -420f);
        }
    }

    // 도끼의 베기가 나무를 지난 때: 번쩍이고 작은 자국이 남는다. 나무가 튀어 오르는 것은 큰 날에만 둔다
    private void PetalCut(in Pass _pass)
    {
        Finale item = finale[_pass.finale];
        Target target = targets[item.target];
        if (false == IsPresent(target.tree, target.reuse)) return;

        Flash(target.tree, false);
        Request(item.target, true == _pass.bLast ? MaxHits - 1 : 1, MaxHits - 1, false);
        if (null == vfx || false == item.bFull || false == Running) return;

        Vector2 way = (_pass.side * new Vector2(-Mathf.Sin(_pass.angle), 0.5f * Mathf.Cos(_pass.angle))).normalized;
        vfx.AddSlit(target.tree, way, PetalSlit);
    }

    // 때가 된 베기를 내고, 도끼를 길 위에 놓는다
    private void MovePetals(float _dt)
    {
        for (int s = 0; s < PetalCount; s++)
        {
            if (true == petals[s].bCut || time < petals[s].time) continue;
            petals[s].bCut = true;
            if (null == vfx) continue;
            Petal petal = petals[s];
            // 프레임이 어디에서 끊기든 날과 도끼가 같은 시각을 따르게, 지난 만큼 나이를 준다(이번 Tick에서 _dt가 더해진다)
            vfx.PutBloom(VFX_NGPlusAxeDance.BloomCircle, PetalSize, petal.x, petal.y, petal.angle, petal.side, PetalHeight, PetalLife,
                0f, time - petal.time - _dt);
        }

        float from = Mathf.Max(0f, time - _dt);
        for (int i = 0; i < Petals && i < count; i++)
        {
            Flyer flyer = flyers[i];
            Petal first = petals[petalOf[i] * 2];
            Petal second = petals[petalOf[i] * 2 + 1];
            Vector2 drawn = PetalPath(i, time);
            float lift = Mathf.Lerp(petalLift[i], SwingLift, Mathf.Clamp01(time / first.time));
            Place(flyer, ToIso(drawn / Ppu - new Vector2(0f, Hover + lift) - center), _dt, lift, 6f);

            Petal near = time < first.time + PetalTurn ? first : second;
            bool bCutting = time >= near.time && time < near.time + PetalTurn;
            petalAngle[i] -= near.side * (true == bCutting ? CutSpin : FlySpin) * _dt;
            flyer.bSpin = true;
            VFX_NGPlusAxeDance.SpinPose(Mathf.Atan2(flyer.velocity.y, flyer.velocity.x) * Mathf.Rad2Deg, petalAngle[i],
                out flyer.spinHandle, out flyer.spinEdge);
            flyer.trailLife = 0f;

            // 꼬리는 옮겨 가는 동안에만 남긴다
            if (null == vfx) continue;
            Vector2 last = tailAt[i];
            for (int k = 1; k <= TailSteps; k++)
            {
                float at = from + (time - from) * k / TailSteps;
                Vector2 point = PetalPath(i, at);
                bool bSlashing = at >= first.time - 0.004f && at < first.time + PetalTurn - 0.01f
                    || at >= second.time - 0.004f && at < second.time + PetalTurn - 0.01f;
                if (true == bSlashing) vfx.BreakTail(i);
                else vfx.AddTail(i, last, point, _dt * (k - 1) / TailSteps, _dt * k / TailSteps);
                last = point;
            }
            tailAt[i] = last;
        }
    }

    // _index번째 도끼가 _at초에 그려질 자리(px): 첫 자리로 날아가 베고, 둘째 자리로 옮겨 다시 벤 뒤 그 기세로 조금 더 나아간다
    private Vector2 PetalPath(int _index, float _at)
    {
        Petal first = petals[petalOf[_index] * 2];
        Petal second = petals[petalOf[_index] * 2 + 1];
        if (_at < first.time) return FlyTo(petalFrom[_index], petalSpeed[_index], in first, 0f, _at);
        if (_at < first.time + PetalTurn) return HeadOf(in first, _at - first.time);

        if (_at < second.time)
        {
            Vector2 leave = HeadOf(in first, PetalTurn);
            return FlyTo(leave, leave - HeadOf(in first, PetalTurn - 0.012f), in second, first.time + PetalTurn, _at);
        }
        if (_at < second.time + PetalTurn) return HeadOf(in second, _at - second.time);

        Vector2 end = HeadOf(in second, PetalTurn);
        float drift = 1f - Mathf.Exp(-(_at - second.time - PetalTurn) * 9f);
        return end + (end - HeadOf(in second, PetalTurn - 0.02f)) * (2.2f * drift);
    }

    // 떠나는 방향과 날이 나아가는 방향을 이은 곡선
    private static Vector2 FlyTo(Vector2 _from, Vector2 _leave, in Petal _petal, float _start, float _at)
    {
        float u = Mathf.Clamp01((_at - _start) / (_petal.time - _start));
        Vector2 to = HeadOf(in _petal, 0f);
        Vector2 ahead = HeadOf(in _petal, 0.012f) - to;
        float bend = (to - _from).magnitude * 0.9f;
        return Curve(_from, _leave.normalized * bend, to, ahead.normalized * bend, u, 1f);
    }

    // // 마지막 베기 → 땅에 박힘

    // 길을 마친 자리에서 그대로 휘돈다
    private void BeginSwing()
    {
        bSwinging = true;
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
        float u = Mathf.Clamp01(_since / (0.51f * 0.9f));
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
                Thud(in item, item.bFull);
            }
        }
        Peak();
        Fall(_since);
    }

    // 고정 자리의 70%를 벤 순간: 큰 흔들림, 한 박자 뒤 순간 멈춤
    private void Peak()
    {
        if (true == bPeaked || time < colorAt) return;
        bPeaked = true;
        ShakePixels(13f, 0.45f);
        host.Kick(KickDistance, KickTime);
        stopAt = time + 0.115f;
    }

    private void BigCut(in Finale _finale)
    {
        Target target = targets[_finale.target];
        if (false == IsPresent(target.tree, target.reuse)) return;

        ride.Raise(target.tree, 5f);
        Flash(target.tree, true);
        Request(_finale.target, 2, MaxHits, true);
        Mark(in _finale, target.tree, spots[_finale.spot].big);
    }

    // _bEffect가 아니면 나무만 내리꽂는다
    private void Thud(in Finale _finale, bool _bEffect)
    {
        Target target = targets[_finale.target];
        if (false == IsPresent(target.tree, target.reuse)) return;

        ride.SetSpeed(target.tree, true == bBig ? -640f : -330f);
        if (null == vfx || false == _bEffect) return;
        if (true == bBig)
        {
            // 솟는 불길은 고정 자리에서 나고, 나무에는 불만 붙는다
            vfx.AddBurn(target.tree, 0.6f, 1f);
            return;
        }

        Vector2 ground = (Vector2)target.tree.transform.position * Ppu;
        float x = ground.x;
        float y = ground.y;
        for (int i = 0; i < 3; i++)
        {
            float z = (i - 1) * 8f + Range(-3f, 3f);
            vfx.AddGush(x + z, y - 3f + Mathf.Abs(z) * 0.2f, (1 == i ? 27f : 0 == i ? 15f : 17f) * Range(0.85f, 1.15f), Range(3f, 4.6f), Range(0.16f, 0.26f));
        }
        vfx.Drops(x, y + 4f, 6, 150f, 190f, y);
        vfx.Blaze(x, y + 6f, 3, 170f, 4f, 45f);
        vfx.AddBurn(target.tree, 0.42f, 0.8f);
    }

    // 땅에 닿은 나무에 남은 타를 모두 준다. 미룬 나무는 이때 한꺼번에 쓰러진다.
    private void Fall(float _since)
    {
        int left = FallsPerFrame;
        for (int i = fallIndex; 0 < left && HitsPerFrame > frameHits && i < finale.Count; i++)
        {
            Finale item = finale[i];
            if (true == item.bFallen || false == item.bLanded || _since < item.landTime + FallDelay) continue;
            // 씨앗+: 남은 타가 이번 프레임의 한도를 넘기면 다음 프레임에 준다
            if (false == bBig && 0 < frameHits && HitsPerFrame < frameHits + MaxHits - targets[item.target].hits) break;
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

    // 자리로 정하는 처음 차례 값(0~3). 시안의 hash와 같은 섞기
    private static int FirstTurn(Vector2 _position)
    {
        unchecked
        {
            int h = (int)(_position.x * 10f) * 374761393 + (int)(_position.y * 10f) * 668265263;
            h = (h ^ (int)((uint)h >> 13)) * 1274126177;
            return (int)((uint)(h ^ (int)((uint)h >> 16)) >> 30);
        }
    }

    // 담은 순서를 지킨다. 나무의 것이 섞여도 고정 자리의 것이 터지는 순서는 같다
    private void TickSeams()
    {
        int live = 0;
        for (int i = 0; i < seams.Count; i++)
        {
            Seam seam = seams[i];
            if (time < seam.time) seams[live++] = seam;
            else Burst(in seam);
        }
        seams.RemoveRange(live, seams.Count - live);
    }

    // 고정 자리: 벌어진 틈에서 솟는 불길과 불똥. 나무: 번쩍이고 밀린다
    private void Burst(in Seam _seam)
    {
        if (null == vfx) return;
        float power = _seam.power;
        if (false == _seam.bSpot)
        {
            if (false == IsPresent(_seam.tree, _seam.reuse)) return;
            _seam.tree.treeVisualComponent.PlayTintFlash(true == _seam.bWhite ? Color.white : CutGray, SeamFlash);
            ride.SetPush(_seam.tree, (0f <= _seam.way.x ? 1f : -1f) * (200f + 120f * Mathf.Abs(_seam.way.x)) * power);
            return;
        }

        // 구운 난수와 겹치지 않는 씨앗
        showDice = DiceOf(cues.Length + _seam.cue);
        Vector2 ground = (center + Spots[cues[_seam.cue].spot]) * Ppu;
        // 불길은 벤 높이에서 CutHeight만큼 내려 솟는다(큰 베기는 떠오른 높이만큼 위다)
        float root = _seam.y - CutHeight - 2f;
        int gushes = 1f < power ? 3 : 1;
        for (int i = 0; i < gushes; i++)
        {
            float at = ground.x + (0 < i ? i * 18f - 27f : ShowRange(-5f, 5f));
            float height = (0 < i ? 22f : 34f) * power * ShowRange(0.85f, 1.15f);
            vfx.AddGush(at, root + (0 < i ? 2f : 0f), height, 0 < i ? 3.6f : 5.4f, ShowRange(0.26f, 0.36f));
        }
        vfx.Drops(_seam.x, _seam.y, 1f < power ? 6 : 3, 150f * power, 190f * power, ground.y);

        Vector2 way = _seam.way;
        int sparks = Mathf.RoundToInt(4f * power);
        for (int i = 0; i < sparks; i++)
        {
            float v = ShowRange(120f, 360f) * power;
            float b = ShowRange(-0.28f, 0.28f);
            float px = _seam.x + way.x * ShowRange(-14f, 20f);
            float py = _seam.y + way.y * ShowRange(-14f, 20f);
            float vx = (way.x + way.y * b) * v;
            float vy = (way.y - way.x * b) * v + ShowRange(10f, 60f);
            float size = ShowRange(1.8f, 3.3f);
            float low = ground.y + ShowRange(-10f, 3f);
            vfx.Spray(px, py, vx, vy, size, low, 0 != i % 3 ? i % 2 : 0,
                0 != i % 3 ? VFX_NGPlusAxeDance.KindStreak : VFX_NGPlusAxeDance.KindDiamond, ShowRange(0.3f, 0.6f), 2.6f);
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
            // 씨앗+는 한 그루에 두 타씩 주므로, 이번 프레임의 한도를 넘기면 다음 프레임으로 넘긴다
            if (false == bBig && 0 < frameHits && HitsPerFrame < frameHits + Mathf.Min(MaxHits, targets[index].due) - targets[index].hits) return;
            queueHead = (queueHead + 1) % TargetCapacity;
            queueCount--;
            Target target = targets[index];
            target.bQueued = false;
            targets[index] = target;
            BringUpTo(index, true);
            if (false == Running) return;
        }
    }

    // 씨앗+는 회색이 된 나무 위에서도 보이는 크림색
    private void Flash(TreeObj _tree, bool _bWhite)
    {
        if (false == bBig) _tree.treeVisualComponent.PlayTintFlash(PackFlash, PackFlashTime);
        else _tree.treeVisualComponent.PlayTintFlash(true == _bWhite ? Color.white : CutGray, ShortFlash);
    }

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
            if (true == bBig)
            {
                flyer.trailLife = 0.3f;
                flyer.trailWidth = 1f;
                continue;
            }
            // 씨앗+는 돌아가는 길도 끊기지 않는 꼬리를 남긴다
            flyer.trailLife = 0f;
            if (Petals <= i) continue;   // 앞선 나무+의 도끼가 남아 있어도 꼬리는 다섯 자루까지만
            Vector2 drawn = (flyer.position + new Vector2(0f, Hover + flyer.lift)) * Ppu;
            if (null != vfx) vfx.AddTail(i, tailAt[i], drawn, 0f, _dt);
            tailAt[i] = drawn;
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

    private static float Range(System.Random _dice, float _min, float _max) => _min + (_max - _min) * (float)_dice.NextDouble();
    // 할당 없이 씨앗을 다시 넣을 수 있는 난수(xorshift)
    private static uint DiceOf(int _seed) => (uint)(_seed + 1) * 2654435761u | 1u;
    private static float Next(ref uint _dice, float _min, float _max)
    {
        _dice ^= _dice << 13;
        _dice ^= _dice >> 17;
        _dice ^= _dice << 5;
        return _min + (_max - _min) * ((_dice >> 8) * (1f / 16777216f));
    }
    private float ShowRange(float _min, float _max) => Next(ref showDice, _min, _max);
    private float Range(float _min, float _max) => _min + (_max - _min) * (float)random.NextDouble();
    private static float Smooth(float _t) => _t * _t * (3f - 2f * _t);
    private static Vector2 ToIso(Vector2 _world) => new Vector2(_world.x, _world.y * 2f);
    private static Vector2 FromIso(Vector2 _iso) => new Vector2(_iso.x, _iso.y * 0.5f);
    private static float Angle(Vector2 _iso) => Mathf.Atan2(_iso.y, _iso.x) * Mathf.Rad2Deg;
    private static Vector2 Direction(float _degrees) => new Vector2(Mathf.Cos(_degrees * Mathf.Deg2Rad), Mathf.Sin(_degrees * Mathf.Deg2Rad));
}
