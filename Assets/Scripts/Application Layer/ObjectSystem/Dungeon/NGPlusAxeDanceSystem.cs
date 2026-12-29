using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 4스테이지 전리품(용암 씨앗+/나무+) 효과인 "도끼군무". 떠다니는 도끼들이 화면 안 나무를 베고, 불씨로 게이지가 차면 필살 일격을 낸다.
/// 게이지·쿨타임·발동 조건은 본편 지진 자리(InDungeonObjectManager.ChargeQuake)를 그대로 쓰고, 지진 대신 Ultimate가 불린다.
///
///  - 베기: 나무를 크게 휘감아 돌며 안으로 감겨들다가, 둥글게 꺾어 나무를 곧게 꿰뚫고 지나간다. 빠져나온 기세 그대로 휘어 다음 나무로 이어지며 한순간도 멈추지 않는다.
///    타겟과, 타겟에서 진행 방향으로 뻗은 직선 범위의 나무가 맞는다.
///  - 집중: 앞의 다섯 자루는 플레이어 평타가 나무에 맞으면 그 나무 하나를 저마다 휘감아 돌며, 서로 때를 어긋나게 나눠 벤다. 평타가 끊기면 다시 흩어진다.
///  - 나무+(III)의 나머지 다섯 자루는 플레이어와 상관없이 늘 자유롭게 벤다.
///  - 필살 일격: 발동하자마자 차례로 베고, 한 번 더 차례로 크게 벤 뒤 땅에 박는다. 그동안 바닥색이 빠진다(NGPlusAxeDanceUltimate).
///
/// 그림은 VFX_NGPlusAxeDance(빛 잔상·굴러 베기·불꽃), 맞은 나무가 튀고 휘는 것은 NGPlusTreeRide가 맡는다.
///
/// 자리는 땅 위 좌표이고 그림만 HoverHeight만큼 띄운다. "등각"은 세로를 두 배로 편 바닥 평면이다.
/// 앞뒤는 나무·캐릭터와 같은 정렬기(CustomSortable)로 땅 위 자리에 맞춰 정한다. 나무 뒤를 돌면 가려지고 앞으로 나오면 나무를 덮는다.
/// 숲에 들어올 때 새 게임+이고 전리품이 있을 때만 만들어지고(Prepare), 씬이 내려가면 함께 사라진다. 그림이 없어도 판정은 그대로 돈다.
/// </summary>
public sealed class NGPlusAxeDanceSystem : MonoBehaviour, INGPlusAxeDanceHost
{
    private const string SortingLayerName = "Objects"; // 나무·캐릭터·드론과 같은 층
    private const string ShadowSortingLayerName = "TreeShadow"; // 드론·부메랑 그림자와 같은 층
    private const int FrameCount = 16;
    private const float Ppu = 32f;
    private const float FxRate = 60f; // 시안의 불씨 수는 한 장(1/60초) 기준이다. 주사율이 달라도 양이 같게 맞춘다

    private const float HoverHeight = 0.45f;
    private const float BobHeight = 0.06f;
    private const float BobSpeed = 3f;
    private const float TurnSpeed = 720f; // 도끼가 보는 방향이 도는 속도(도/초)

    // 벨 나무가 없어 떠다닐 때
    private const float RoamSpeed = 5f;         // 등각 거리/초
    private const float RoamFarDistance = 10f;  // 이보다 멀어지면(텔레포트 등) 그만큼 빨리 따라온다
    private const float RoamPointTime = 2.5f;
    private const float RoamArea = 0.8f;        // 기준 화면에서 떠다니는 범위 비율
    private const float LiftSettleSpeed = 6f;
    private const float RetryTime = 0.3f;

    // 비행(등각 거리·초·라디안). 보는 쪽으로만 나아가고 도는 빠르기에 한도가 있어, 타겟이 바뀌어도 늘 매끄러운 곡선이 된다.
    private const float FlySpeed = 6f;
    private const float FlySpeedMax = 13f;
    private const float FlyNearSpeed = 8f;      // 나무 둘레에서 낼 수 있는 가장 빠른 속도
    private const float FlyNearMargin = 2f;
    private const float FlyNearSlope = 3f;
    private const float FlySpeedBlend = 3.5f;
    private const float FlyTurn = 4.36f;
    private const float FlyTurnAccel = 19.2f;
    private const float FlyTurnGain = 7f;
    private const float FlyStep = 1f / 60f;     // 이보다 긴 프레임은 나눠 계산한다
    private const int FlyStepMax = 20;
    // 나무를 도는 반지름. 처음에는 넓게 돌다가 벨 때가 가까워질수록 안으로 감겨든다.
    private const float OrbitFromMin = 3.2f;
    private const float OrbitFromMax = 4.4f;
    private const float OrbitToMin = 1.9f;
    private const float OrbitToMax = 2.3f;
    private const float OrbitLoop = 1.6f;       // 제때 닿을 속도를 정할 때 둘레를 도는 몫(반지름의 배수)
    private const float OrbitLift = 0.12f;
    private const float OrbitTiltMin = 0.15f;   // 도는 면을 저마다 다르게 기울인다
    private const float OrbitTiltMax = 0.6f;
    private const float OrbitBehindLift = 0.35f; // 나무 뒤를 돌 때 더 띄우는 높이
    private const float SameTreeScore = 3f;     // 방금 벤 나무를 다시 고르기 어렵게 한다

    // 꺾어 들기: 돌던 기세로 바깥으로 부풀며 들어 올리고, 둥글게 꺾어 나무로 파고든다
    private const float WindTime = 0.32f;
    private const float WindRaiseTime = 0.24f;
    private const float WindLift = 0.8f;
    private const float WindTurn = 110f;        // 힘을 모으며 눕힌 도끼가 도는 각도
    private const float WindLayDelay = 0.12f;   // 나무 쪽으로 고개를 돌린 뒤 눕는다
    private const float WindLayTime = 0.12f;
    private const float WindFaceSpeed = 900f;
    private const float HookPullTime = 0.2f;    // 바깥으로 부푸는 시간
    private const float HookPull = 0.45f;
    private const float HookCurveTime = 0.38f;  // 이때부터는 곧게 들어간다
    private const float HookDivePower = 2.2f;
    private const float HookTurnMax = 5f;
    private const float HookReach = 1.2f;       // 도는 자리에서 이 안에 들어와야 꺾어 든다
    private const float HookAlong = 0.6f;       // 나무 둘레를 따라 날고 있어야 하는 정도
    private const float HookPatience = 1.5f;    // 이만큼 늦어지면 덜 가려서 들어간다

    // 굴러 베기: 파고들기 → 나무에 물려 긁기 → 굴러 빠져나가며 감속. 도끼는 내내 회전면에서 돈다.
    private const float DiveTime = 0.2f;
    private const float DivePower = 1.7f;
    private const float ContactAlong = -0.1f; // 물기 시작하는 자리
    private const float BiteEndAlong = 0.45f;
    private const float ContactLift = 0.42f;
    private const float BiteTime = 0.15f;
    private const float BiteShake = 0.045f;
    private const float CutTime = 0.3f;
    private const float CutEase = 0.38f;       // 끝에서 도는 속도가 줄어드는 정도
    private const float SpinTurn = 830f;       // 베는 동안 도는 각도
    private const float ArcStep = 0.0025f;     // 쓸고 간 면에 점을 남기는 간격(초)
    private const float ArcLife = 0.082f;
    private const float ArcRadius = 30f;       // 픽셀
    private const float ArcTail = 0.02f;       // 물기가 끝난 뒤 나선 면이 더 그려지는 시간. 그 뒤로는 나무를 도는 초승달이 이어받는다
    private const int CutVariants = 4;         // 회전 베기의 마무리 종류
    private const float ExitSpeed = 7.5f; // 베고 빠져나가는 등각 거리/초. 이 속도 그대로 비행으로 이어진다
    private const float FirstHitMin = 1.9f;  // 숲에 들어와 처음 베기까지
    private const float ScatterTime = 0.35f; // 처음 나올 때와 필살 일격 뒤에 흩어지는 시간

    private const float TreeMaxRadius = 0.75f;
    private const float TreeQueryMargin = 1f; // 충돌 중심이 나무 자리에서 벗어난 만큼까지 넉넉히 찾는다
    private const float DismissTime = 0.25f; // 원정이 끝날 때 줄어들며 사라지는 시간(부메랑과 같다)
    private const float StopTimeScale = 0.02f; // 순간 멈춤 동안의 게임 시간 배율(본편 지진과 같다)

    private enum State
    {
        Roam,
        Fly,
        Wind,
        Strike,
    }

    private struct Hit
    {
        public TreeObj tree;
        public int reuse;
        public float along;
    }

    // 초승달이 나무를 도는 동안 기다리는 피해. 크게 베는 순간에 준다.
    private struct Cut
    {
        public Hit hit;
        public float time;
        public float at;
    }

    private sealed class Axe
    {
        public SpriteRenderer renderer;
        public CustomSortable sortable;
        public SpriteRenderer shadow; // 바로 아래 땅에 지는 그림자. 그림이 없으면 null
        public int frame;
        public int index;
        public bool bFocuses;      // 플레이어 평타를 따라가는 도끼
        public State state;
        public float time;         // 지금 상태에 머문 시간
        public float hitAt;        // 다음에 나무를 물 시각. 여기서 쿨타임이 돈다
        public float contactAt;    // 지금 꺾어 드는 베기가 나무를 무는 시각
        public Vector2 position;
        public Vector2 velocity;
        public float heading;      // 나아가는 등각 방향(라디안)
        public float speed;        // 등각 거리/초
        public float turn;         // 도는 빠르기(라디안/초)
        public float facing;       // 등각 각도(도)
        public float bobPhase;
        public float bobWeight;
        public float lift;         // 떠 있는 높이에 더하는 높이
        public bool bSpin;         // 눕혀 도는 중(16방향 그림 대신 VFX가 그린다)
        public Vector2 spinHandle;
        public Vector2 spinEdge;
        public float spinLay;
        public float trailLife;    // 빛 잔상 수명(0은 기본, 음수면 남기지 않는다)
        public float trailWidth;
        public int arc0;           // 날이 쓸고 간 면(두 자락)
        public int arc1;
        public float arcDrawn;     // 점을 남긴 베기 시각
        public float windLift;     // 힘을 모아 들어 올렸을 때 높이

        public Vector2 roamOffset; // 화면 가운데 기준
        public float roamUntil;
        public float idleUntil;    // 이때까지는 새 타겟을 고르지 않는다
        public float coastUntil;   // 이때까지는 나오던 쪽으로 곧게 나아간다

        public TreeObj target;
        public int targetReuse;
        public Vector2 center;     // 타겟 밑동
        public TreeObj lastTarget; // 바로 앞에 벤 나무
        public float legStart;     // 이 나무로 날기 시작한 시각
        public float orbitFrom;
        public float orbitTo;
        public float orbitSign;    // 1이면 반시계, -1이면 시계
        public float tilt;
        public float tiltAngle;

        public float hookRadius;   // 꺾어 들기 시작한 자리와 움직임(나무 기준)
        public float hookAngle;
        public float hookRadial;
        public float hookTurn;
        public float hookLift;
        public float hookPeak;
        public Vector2 strikeDir;  // 등각 단위 벡터

        public readonly List<Hit> hits = new List<Hit>(16);
        public int nextHit;
    }

    private static readonly System.Comparison<Hit> HitOrder = (_a, _b) => _a.along.CompareTo(_b.along);

    private static NGPlusAxeDanceSystem instance;

    private readonly List<Axe> axes = new List<Axe>(NGPlusTuning.AxeDanceCountTier3);
    private readonly List<IStaticCollidable> query = new List<IStaticCollidable>(256);
    private readonly List<TreeObj> nearby = new List<TreeObj>(256);
    private readonly List<Cut> cuts = new List<Cut>(NGPlusTuning.AxeDanceCountTier3 * 2);
    private readonly NGPlusTreeRide ride = new NGPlusTreeRide();
    private VFX_NGPlusAxeDance vfx;
    private NGPlusAxeDanceUltimate ultimate;

    private InDungeonObjectManager manager;
    private Character character;
    private Sprite[] frames;
    private Sprite[] shadowFrames;
    private int treeLayerMask;
    private int tier;
    private System.Random random;
    private bool bRunning;
    private float dismissLeft; // 0보다 크면 줄어들며 사라지는 중
    private float stopLeft; // 순간 멈춤이 풀릴 때까지 남은 실제 시간
    private float clock; // 귀환 경고창이 떠 있는 동안에는 흐르지 않는다
    private Vector2 viewCenter; // 이번 프레임의 화면 가운데와 기준 화면 반 크기
    private Vector2 viewHalf;

    private TreeObj focusTree;
    private int focusReuse;
    private Vector2 focusPosition;
    private float focusUntil;

    private int cutTurn; // 다음 회전 베기의 마무리 종류
    private bool bUltimate;
    private TreeVisualComponent strikingVisual; // 지금 피해를 주는 나무. 피해를 주는 동안에만 있다

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
    }

    /// <summary>숲에 들어올 때 도끼를 미리 만들어 숨겨 둔다.</summary>
    public static void Prepare(InDungeonObjectManager _manager, int _tier, int _treeLayerMask, NGPlusVfxSet _vfx)
    {
        if (null == instance)
        {
            instance = new GameObject("[NGPlus] AxeDanceSystem").AddComponent<NGPlusAxeDanceSystem>();
            instance.random = new System.Random();
        }
        instance.Setup(_manager, _tier, _treeLayerMask, _vfx);
    }

    /// <summary>캐릭터가 움직일 수 있게 된 순간 캐릭터 자리에서 도끼들이 나온다.</summary>
    public static void Begin(Character _character)
    {
        if (null != instance && null != _character) instance.Run(_character);
    }

    /// <summary>플레이어 평타에 맞은 가장 가까운 나무. 앞의 다섯 자루가 이 나무로 타겟을 바꾼다. 이미 쓰러졌으면 그 자리에서 가장 가까운 나무로 잇는다.</summary>
    public static void NotifySwingHit(TreeObj _tree)
    {
        if (null == instance || false == instance.bRunning || null == _tree) return;

        instance.focusTree = _tree;
        instance.focusReuse = _tree.ReuseCount;
        instance.focusPosition = _tree.transform.position;
        instance.focusUntil = instance.clock + NGPlusTuning.AxeDanceFocusHold;
    }

    /// <summary>게이지가 가득 찼을 때의 필살 일격.</summary>
    public static void Ultimate()
    {
        if (null != instance && true == instance.bRunning) instance.BeginUltimate();
    }

    /// <summary>지금 도끼군무가 때리는 나무면 본편 밑동 피격 이펙트(고리·흰 별)를 내지 않는다. 연쇄로 맞은 다른 나무는 해당하지 않는다.</summary>
    public static bool HidesHitVfx(TreeVisualComponent _visual)
    {
        return null != instance && null != _visual && _visual == instance.strikingVisual;
    }

    /// <summary>도끼를 모두 거둔다(던전 정리). 다음 Begin까지 아무것도 하지 않는다.</summary>
    public static void StopAll()
    {
        if (null != instance) instance.Clear();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        ReleaseStop();
        ride.Clear();
        if (null != vfx) vfx.Dispose();
    }

    private void Setup(InDungeonObjectManager _manager, int _tier, int _treeLayerMask, NGPlusVfxSet _vfx)
    {
        if (null == vfx) vfx = new VFX_NGPlusAxeDance(_vfx, transform, ride, NGPlusTuning.AxeDanceCountTier3);
        if (null == ultimate) ultimate = new NGPlusAxeDanceUltimate(this, ride, NGPlusTuning.AxeDanceCountTier3);
        ultimate.SetVfx(vfx);
        Clear();
        manager = _manager;
        tier = _tier;
        treeLayerMask = _treeLayerMask;
        frames = null != _vfx && null != _vfx.axeDanceFrames && FrameCount == _vfx.axeDanceFrames.Length ? _vfx.axeDanceFrames : null;
        shadowFrames = null != frames && null != _vfx.axeDanceShadowMaterial && null != _vfx.axeDanceShadowFrames && FrameCount == _vfx.axeDanceShadowFrames.Length ? _vfx.axeDanceShadowFrames : null;

        int count = NGPlusTuning.AxeDanceCount(_tier);
        int layer = SortingLayer.NameToID(SortingLayerName);
        int shadowLayer = SortingLayer.NameToID(ShadowSortingLayerName);
        while (axes.Count < count)
        {
            SpriteRenderer sprite = new GameObject("Axe").AddComponent<SpriteRenderer>();
            sprite.transform.SetParent(transform, false);
            if (null != _vfx && null != _vfx.axeDanceMaterial) sprite.sharedMaterial = _vfx.axeDanceMaterial;
            sprite.sortingLayerID = layer;
            sprite.enabled = false;
            CustomSortable sortable = sprite.gameObject.AddComponent<CustomSortable>();
            sortable.Initialize(sprite.transform, new[] { sprite });
            // 꺼 두어도 ManualLateUpdate는 그대로 된다. 켜 두면 캐릭터 가림 실루엣이 지나가는 도끼를 가림 물체(나무·바위 등)로 센다.
            sortable.enabled = false;
            SpriteRenderer shadow = null;
            if (null != shadowFrames)
            {
                shadow = new GameObject("AxeShadow").AddComponent<SpriteRenderer>();
                shadow.transform.SetParent(transform, false);
                shadow.sharedMaterial = _vfx.axeDanceShadowMaterial;
                shadow.sortingLayerID = shadowLayer;
                shadow.enabled = false;
            }
            axes.Add(new Axe { renderer = sprite, sortable = sortable, shadow = shadow, index = axes.Count, frame = -1, bFocuses = axes.Count < NGPlusTuning.AxeDanceFocusCount });
        }
    }

    private void Run(Character _character)
    {
        Clear();
        character = _character;
        bRunning = true;
        clock = 0f;

        for (int i = 0; i < axes.Count; i++)
        {
            Axe axe = axes[i];
            float angle = 360f * i / axes.Count;
            axe.position = _character.transform.position;
            axe.velocity = FromIso(Direction(angle) * ExitSpeed);
            axe.facing = angle;
            axe.lift = 0f;
            axe.bobWeight = 0f;
            axe.bobPhase = Range(0f, Mathf.PI * 2f);
            axe.contactAt = 0f;
            axe.bSpin = false;
            axe.trailLife = 0f;
            axe.trailWidth = 1f;
            // 처음에는 저마다 다른 때에 움직이기 시작하게 흩어 놓는다
            axe.hitAt = Range(FirstHitMin, NGPlusTuning.AxeDanceCooldownMax);
            axe.lastTarget = null;
            SyncFlight(axe);
            EnterRoam(axe, ScatterTime);
            axe.coastUntil = ScatterTime;
            Draw(axe, 0f);
            SetVisible(axe, null != frames);
        }
    }

    private void Clear()
    {
        Halt();
        dismissLeft = 0f;
        for (int i = 0; i < axes.Count; i++) SetVisible(axes[i], false);
        vfx.Clear();
        ride.Clear();
    }

    // 베기를 모두 끝낸다. 그림은 그대로 둔다.
    private void Halt()
    {
        ReleaseStop();
        bRunning = false;
        bUltimate = false;
        focusTree = null;
        focusUntil = 0f;
        cuts.Clear();
        ultimate.Cancel();
        vfx.SetDrain(0f, null);
        vfx.ReleaseAxes();
        for (int i = 0; i < axes.Count; i++)
        {
            axes[i].target = null;
            axes[i].hits.Clear();
            if (false == axes[i].bSpin) continue;
            axes[i].bSpin = false;
            axes[i].renderer.enabled = null != frames;
        }
    }

    // 그 자리에서 줄어들며 사라진다. 다 줄면 숨긴다.
    private void TickDismiss()
    {
        dismissLeft -= Time.deltaTime;
        if (dismissLeft <= 0f)
        {
            dismissLeft = 0f;
            for (int i = 0; i < axes.Count; i++) SetVisible(axes[i], false);
            return;
        }

        Vector3 scale = Vector3.one * (dismissLeft / DismissTime);
        for (int i = 0; i < axes.Count; i++)
        {
            axes[i].renderer.transform.localScale = scale;
            if (null != axes[i].shadow) axes[i].shadow.transform.localScale = scale;
        }
    }

    private void Update()
    {
        TickStop();
        if (false == bRunning)
        {
            // 들린 나무는 내려앉고 남은 불꽃은 마저 사라진다
            ride.Tick(Time.deltaTime);
            vfx.Tick(Time.deltaTime);
            if (0f < dismissLeft) TickDismiss();
            return;
        }

        // 원정이 끝났거나 쓰러지면 부메랑처럼 줄어들며 사라진다. 귀환 경고창이 떠 있는 동안은 그 자리에 멈춰 있는다(드론·부메랑과 같다).
        if (null == manager || null == character || true == character.bDead || ERunEndState.None != manager.RunEndState)
        {
            Halt();
            dismissLeft = DismissTime;
            return;
        }
        if (true == manager.bStarGazeSuspendedByGameEnd)
        {
            // 메인 메뉴로 나가는 중이면 원정이 끝났을 때처럼 거둔다
            if (false == IsLeavingForMainMenu()) return;
            Halt();
            dismissLeft = DismissTime;
            return;
        }

        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        clock += dt;
        viewCenter = ViewCenter();
        viewHalf = CameraBoundsUtil.GetReferenceViewHalfExtents();
        // 순간 멈춤 동안에는 이펙트와 나무의 시계를 완전히 멈춘다(게임 시간은 아주 느리게 흐른다)
        float fxStep = 0f < stopLeft ? 0f : dt;

        // 이번에 쓰러지는 나무들의 타일맵 쓰기를 한 번에 반영한다(TreeTileWriteBatch 참고).
        TreeTileWriteBatch.Begin();
        try
        {
            if (true == bUltimate)
            {
                TickUltimate(dt);
            }
            else
            {
                UpdateFocus();
                // 벤 나무를 처리하는 도중 던전이 정리되면 멈춘다
                for (int i = 0; i < axes.Count && true == bRunning; i++) Tick(axes[i], dt);
            }
            TickCuts(fxStep);
        }
        finally
        {
            TreeTileWriteBatch.End();
        }

        if (false == bRunning) return;
        ride.Tick(fxStep);
        for (int i = 0; i < axes.Count; i++)
        {
            Axe axe = axes[i];
            bool bFloating = false == bUltimate && (State.Roam == axe.state || State.Fly == axe.state);
            axe.bobWeight = Mathf.MoveTowards(axe.bobWeight, true == bFloating ? 1f : 0f, dt * 5f);
            Draw(axe, fxStep);
        }
        vfx.Tick(fxStep);
    }

    // // 도끼 한 자루

    private void Tick(Axe _axe, float _dt)
    {
        _axe.time += _dt;

        // 집중 중인 도끼는 꺾어 드는 도중만 아니면 곧바로 타겟을 바꾼다. 날던 기세는 그대로 이어진다.
        bool bFocusing = true == _axe.bFocuses && null != focusTree;
        if (true == bFocusing && State.Wind != _axe.state && State.Strike != _axe.state && _axe.idleUntil <= clock && _axe.target != focusTree)
        {
            BeginFly(_axe, focusTree);
        }

        switch (_axe.state)
        {
            case State.Roam:
                Roam(_axe, _dt);
                if (true == bFocusing || clock < _axe.idleUntil) break;

                TreeObj next = PickTarget(_axe);
                if (null != next) BeginFly(_axe, next);
                else _axe.idleUntil = clock + RetryTime;
                break;

            case State.Fly:
                // 노리던 나무가 쓰러지거나 화면 밖으로 나가면 다른 나무를 찾는다
                if (false == IsTargetAlive(_axe) || (false == bFocusing && false == IsInTargetArea(_axe.center)))
                {
                    EnterRoam(_axe, 0f);
                    Roam(_axe, _dt);
                    break;
                }
                Fly(_axe, _dt);
                if (true == CanBeginWind(_axe)) BeginWind(_axe);
                break;

            case State.Wind:
                Vector2 before = _axe.position;
                _axe.position = _axe.center + FromIso(HookOffset(_axe, _axe.time));
                _axe.velocity = (_axe.position - before) / _dt;
                float raise = Mathf.Clamp01(_axe.time / WindRaiseTime);
                raise = 1f - (1f - raise) * (1f - raise) * (1f - raise);
                _axe.lift = Mathf.Lerp(_axe.hookLift, _axe.windLift, raise);
                _axe.facing = Mathf.MoveTowardsAngle(_axe.facing, Angle(_axe.strikeDir), WindFaceSpeed * _dt);
                if (WindLayDelay <= _axe.time) SetSpin(_axe, WindSpin(_axe.time), Smooth(Mathf.Clamp01((_axe.time - WindLayDelay) / WindLayTime)));
                // 날로 불씨가 모여든다
                if (random.NextDouble() < FxRate * _dt) Gather(_axe, Range(0.12f, 0.24f), 0 == random.Next(2) ? VFX_NGPlusAxeDance.KindDot : VFX_NGPlusAxeDance.KindDiamond, 0);
                if (WindTime <= _axe.time) BeginStrike(_axe);
                break;

            case State.Strike:
                Strike(_axe, _dt);
                break;
        }
    }

    private static void SetState(Axe _axe, State _state)
    {
        _axe.state = _state;
        _axe.time = 0f;
        // 힘을 모으던 회전면은 베기로 이어진다
        if (State.Strike != _state) _axe.bSpin = false;
    }

    private void EnterRoam(Axe _axe, float _idleTime)
    {
        SetState(_axe, State.Roam);
        _axe.target = null;
        _axe.idleUntil = clock + _idleTime;
        _axe.roamUntil = 0f;
    }

    private void Roam(Axe _axe, float _dt)
    {
        _axe.lift = Mathf.Lerp(_axe.lift, 0f, 1f - Mathf.Exp(-LiftSettleSpeed * _dt));

        Vector2 to = ToIso(viewCenter + _axe.roamOffset - _axe.position);
        if (_axe.roamUntil <= clock || to.sqrMagnitude < 4f)
        {
            Vector2 half = viewHalf * RoamArea;
            _axe.roamOffset = new Vector2(Range(-half.x, half.x), Range(-half.y, half.y));
            _axe.roamUntil = clock + RoamPointTime;
            to = ToIso(viewCenter + _axe.roamOffset - _axe.position);
        }

        float speed = RoamSpeed + Mathf.Max(0f, to.magnitude - RoamFarDistance) * 2f;
        // 흩어지는 동안은 나오던 쪽으로 곧게 나아간다
        float heading = clock < _axe.coastUntil ? _axe.heading : Mathf.Atan2(to.y, to.x);
        int steps = StepCount(_dt);
        for (int i = 0; i < steps; i++) Steer(_axe, heading, speed, _dt / steps);
        _axe.velocity = FromIso(new Vector2(Mathf.Cos(_axe.heading), Mathf.Sin(_axe.heading)) * _axe.speed);
        Turn(_axe, ToIso(_axe.velocity), _dt);
    }

    // 지금 날던 방향과 속도 그대로 나무를 휘감아 도는 비행으로 이어 간다
    private void BeginFly(Axe _axe, TreeObj _tree)
    {
        _axe.target = _tree;
        _axe.targetReuse = _tree.ReuseCount;
        _axe.center = _tree.transform.position;
        _axe.legStart = clock;
        _axe.orbitFrom = Range(OrbitFromMin, OrbitFromMax);
        _axe.orbitTo = Range(OrbitToMin, OrbitToMax);
        _axe.tilt = Range(OrbitTiltMin, OrbitTiltMax);
        _axe.tiltAngle = Range(0f, Mathf.PI * 2f);

        // 나무가 나아가는 길의 왼쪽에 있으면 반시계로, 오른쪽에 있으면 시계로 감는다. 거의 정면이나 바로 뒤면 아무 쪽이나 고른다.
        Vector2 to = ToIso(_axe.center - _axe.position);
        float side = Mathf.Cos(_axe.heading) * to.y - Mathf.Sin(_axe.heading) * to.x;
        if (Mathf.Abs(side) <= 0.35f * to.magnitude) side = 0 == random.Next(2) ? 1f : -1f;
        _axe.orbitSign = 0f < side ? 1f : -1f;
        SetState(_axe, State.Fly);
    }

    private void Fly(Axe _axe, float _dt)
    {
        float windAt = _axe.hitAt - (WindTime + DiveTime);
        float progress = Mathf.Clamp01((clock - _axe.legStart) / Mathf.Max(0.1f, windAt - _axe.legStart));
        float orbit = Mathf.Lerp(_axe.orbitFrom, _axe.orbitTo, Smooth(progress));

        int steps = StepCount(_dt);
        for (int i = 0; i < steps; i++)
        {
            Vector2 to = ToIso(_axe.center - _axe.position);
            float distance = to.magnitude;
            // 둘레 밖이면 둘레에 스치는 쪽으로, 안이면 살짝 바깥으로 틀어 돈다
            float aside = orbit < distance ? Mathf.Asin(orbit / distance) : Mathf.PI * 0.5f + (orbit - distance) / orbit;
            float heading = Mathf.Atan2(to.y, to.x) - _axe.orbitSign * aside;

            // 남은 시간에 맞춰 닿을 만큼 빠르게 난다. 나무 가까이에서는 잘 휘도록 늦춘다.
            float length = Mathf.Sqrt(Mathf.Max(0f, distance * distance - orbit * orbit)) + orbit * OrbitLoop;
            float speed = Mathf.Clamp(length / Mathf.Max(0.1f, windAt - clock), FlySpeed, FlySpeedMax + Mathf.Max(0f, distance - RoamFarDistance) * 2f);
            speed = Mathf.Min(speed, FlyNearSpeed + Mathf.Max(0f, distance - orbit - FlyNearMargin) * FlyNearSlope);
            Steer(_axe, heading, speed, _dt / steps);
        }

        // 저마다 다르게 기운 면을 돈다. 나무에서 멀면 낮게 난다.
        Vector2 offset = ToIso(_axe.position - _axe.center);
        float near = Mathf.Clamp01((orbit + 3f - offset.magnitude) / 3f);
        float angle = Mathf.Atan2(offset.y, offset.x);
        float lift = OrbitLift + near * (_axe.tilt * (0.5f + 0.5f * Mathf.Sin(angle - _axe.tiltAngle)) + OrbitBehindLift * Mathf.Max(0f, Mathf.Sin(angle)));
        _axe.lift = Mathf.Lerp(_axe.lift, lift, 1f - Mathf.Exp(-LiftSettleSpeed * _dt));

        _axe.velocity = FromIso(new Vector2(Mathf.Cos(_axe.heading), Mathf.Sin(_axe.heading)) * _axe.speed);
        Turn(_axe, ToIso(_axe.velocity), _dt);
    }

    // 보는 쪽으로 나아가며 _heading 쪽으로 조금씩 튼다. 도는 빠르기도 서서히 바뀌어 길이 꺾이지 않는다.
    private static void Steer(Axe _axe, float _heading, float _speed, float _dt)
    {
        float off = Mathf.DeltaAngle(_axe.heading * Mathf.Rad2Deg, _heading * Mathf.Rad2Deg) * Mathf.Deg2Rad;
        _axe.turn = Mathf.MoveTowards(_axe.turn, Mathf.Clamp(off * FlyTurnGain, -FlyTurn, FlyTurn), FlyTurnAccel * _dt);
        _axe.speed = Mathf.Lerp(_axe.speed, _speed, 1f - Mathf.Exp(-FlySpeedBlend * _dt));
        _axe.heading += _axe.turn * _dt;
        _axe.position += FromIso(new Vector2(Mathf.Cos(_axe.heading), Mathf.Sin(_axe.heading)) * (_axe.speed * _dt));
    }

    private static int StepCount(float _dt) => Mathf.Clamp(Mathf.CeilToInt(_dt / FlyStep - 0.01f), 1, FlyStepMax);

    // 다른 움직임(나올 때, 필살 일격)이 남긴 속도에서 비행을 잇는다
    private static void SyncFlight(Axe _axe)
    {
        Vector2 velocity = ToIso(_axe.velocity);
        _axe.speed = Mathf.Clamp(velocity.magnitude, RoamSpeed, FlySpeedMax);
        _axe.heading = 0.01f < velocity.sqrMagnitude ? Mathf.Atan2(velocity.y, velocity.x) : _axe.facing * Mathf.Deg2Rad;
        _axe.turn = 0f;
    }

    // 벨 때가 되었고, 나무 둘레를 돌고 있고, 같은 나무를 거의 동시에 베는 도끼가 없으면 꺾어 든다
    private bool CanBeginWind(Axe _axe)
    {
        float late = clock + WindTime + DiveTime - _axe.hitAt;
        if (0f > late) return false;

        Vector2 offset = ToIso(_axe.position - _axe.center);
        float distance = offset.magnitude;
        bool bLate = HookPatience < late;
        if (_axe.orbitTo + HookReach + (bLate ? 1.5f : 0f) < distance) return false;
        float along = Mathf.Abs(Mathf.Sin(_axe.heading - Mathf.Atan2(offset.y, offset.x)));
        if (false == bLate && HookAlong > along) return false;

        float contact = clock + WindTime + DiveTime;
        for (int i = 0; i < axes.Count; i++)
        {
            Axe other = axes[i];
            if (other == _axe || other.target != _axe.target || (State.Wind != other.state && State.Strike != other.state)) continue;
            if (Mathf.Abs(other.contactAt - contact) < NGPlusTuning.AxeDanceFocusGap) return false;
        }
        return true;
    }

    // 쿨타임 범위 안에서, 같은 무리의 다른 도끼들이 베는 때와 가장 멀리 떨어진 때를 고른다
    private float PickCooldown(Axe _axe, float _from)
    {
        const int Tries = 8;
        float period = (NGPlusTuning.AxeDanceCooldownMin + NGPlusTuning.AxeDanceCooldownMax) * 0.5f;
        float best = 0f;
        float bestGap = -1f;
        for (int i = 0; i < Tries; i++)
        {
            float cooldown = Range(NGPlusTuning.AxeDanceCooldownMin, NGPlusTuning.AxeDanceCooldownMax);
            float gap = period;
            for (int j = 0; j < axes.Count; j++)
            {
                Axe other = axes[j];
                if (other == _axe || other.bFocuses != _axe.bFocuses) continue;
                float apart = Mathf.Repeat(_from + cooldown - (clock < other.contactAt ? other.contactAt : other.hitAt), period);
                gap = Mathf.Min(gap, Mathf.Min(apart, period - apart));
            }
            if (gap <= bestGap) continue;

            bestGap = gap;
            best = cooldown;
        }
        return best;
    }

    // 꺾어 들기 시작한 뒤 _time초의 자리(나무 기준 등각). 돌던 기세로 부풀었다가 둥글게 꺾어 나무를 향해 곧게 파고든다.
    private static Vector2 HookOffset(Axe _axe, float _time)
    {
        float u = Mathf.Clamp01(_time / HookCurveTime);
        float angle = _axe.hookAngle + _axe.hookTurn * HookCurveTime * (u - 0.4f * u * u * Mathf.Sqrt(u));
        float radius;
        if (_time < HookPullTime)
        {
            float k = _time / HookPullTime;
            radius = Mathf.Lerp(_axe.hookRadius, _axe.hookPeak, Smooth(k)) + _axe.hookRadial * HookPullTime * k * (1f - k) * (1f - k);
        }
        else
        {
            float k = Mathf.Clamp01((_time - HookPullTime) / (WindTime + DiveTime - HookPullTime));
            radius = Mathf.Lerp(_axe.hookPeak, -ContactAlong, Mathf.Pow(k, HookDivePower));
        }
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
    }

    private static float WindSpin(float _time)
    {
        float k = 1f - Mathf.Clamp01((_time - WindLayDelay) / (WindTime - WindLayDelay));
        return WindTurn * (1f - k * k);
    }

    private void BeginStrike(Axe _axe)
    {
        float over = _axe.time - WindTime;
        SetState(_axe, State.Strike);
        _axe.time = over; // 꺾어 들던 흐름이 한 프레임도 끊기지 않게 넘친 시간을 넘긴다
        _axe.arcDrawn = 0f;
        _axe.arc0 = vfx.OpenTrail(ArcLife, 1.05f);
        _axe.arc1 = vfx.OpenTrail(ArcLife, 0.95f);
        _axe.nextHit = 0;
        _axe.hits.Clear();

        // 타겟은 늘 첫 번째로 맞는다
        if (true == IsTargetAlive(_axe)) _axe.hits.Add(new Hit { tree = _axe.target, reuse = _axe.targetReuse, along = 0f });
        if (null == CollisionSystem.Instance) return;

        float width = NGPlusTuning.AxeDanceStrikeHalfWidth;
        float reach = NGPlusTuning.AxeDanceStrikeReach;
        CollisionSystem.Instance.GetCollidablesNearSegment(_axe.center, _axe.center + FromIso(_axe.strikeDir * reach), width, TreeMaxRadius, treeLayerMask, query);
        for (int i = 0; i < query.Count; i++)
        {
            if (false == (query[i] is TreeObj tree) || tree == _axe.target || false == CanHit(tree)) continue;

            Vector2 offset = ToIso((Vector2)tree.transform.position - _axe.center);
            float along = Vector2.Dot(offset, _axe.strikeDir);
            float across = Mathf.Abs(offset.x * _axe.strikeDir.y - offset.y * _axe.strikeDir.x);
            if (along < 0f || reach < along || width < across) continue;

            _axe.hits.Add(new Hit { tree = tree, reuse = tree.ReuseCount, along = along });
        }
        query.Clear();
        _axe.hits.Sort(HitOrder);
    }

    private void Strike(Axe _axe, float _dt)
    {
        float time = _axe.time;
        float end = DiveTime + BiteTime + CutTime;
        StrikePose(_axe, time, out Vector2 offset, out float along, out float height, out float spin);
        _axe.lift = height;
        _axe.facing = Angle(_axe.strikeDir);
        SetSpin(_axe, spin, 1f);

        bool bBite = DiveTime <= time && time < DiveTime + BiteTime;
        float u = bBite ? (time - DiveTime) / BiteTime : 0f;
        float shake = bBite ? Mathf.Sin(u * Mathf.PI * 9f) * BiteShake * (1f - u) : 0f;
        _axe.position = _axe.center + FromIso(offset) + new Vector2(shake, 0f);
        DrawStrikeArc(_axe, time, _dt);
        // 물려 긁는 동안 불티가 튄다
        if (true == bBite) SprayBite(_axe, _dt);
        if (time < DiveTime) return;

        // 타겟은 물리는 순간부터 초승달이 돌고 크게 베일 때 맞는다. 그 뒤 나무는 도끼가 지나가는 순간 맞는다.
        float passed = Mathf.Max(0f, along);
        while (_axe.nextHit < _axe.hits.Count && _axe.hits[_axe.nextHit].along <= passed)
        {
            Hit hit = _axe.hits[_axe.nextHit];
            bool bFirst = 0 == _axe.nextHit;
            _axe.nextHit++;
            if (false == IsAlive(hit.tree, hit.reuse)) continue;

            float angle = Angle(_axe.strikeDir);
            if (true == bFirst)
            {
                vfx.SpinCut(hit.tree, angle, cutTurn);
                cutTurn = (cutTurn + 1) % CutVariants;
                cuts.Add(new Cut { hit = hit, at = VFX_NGPlusAxeDance.CutDelay(angle) });
            }
            else
            {
                vfx.Graze(hit.tree, angle);
                Damage(hit, false);
            }
        }
        if (time < end || false == bRunning) return;

        _axe.hits.Clear();
        // 빠져나가던 기세 그대로 다음 나무로 휘어 간다
        _axe.lastTarget = _axe.target;
        _axe.velocity = FromIso(_axe.strikeDir * ExitSpeed);
        _axe.position += _axe.velocity * (time - end);
        SyncFlight(_axe);
        EnterRoam(_axe, 0f);
    }

    // 초승달이 크게 베는 순간이 된 피해를 준다. 이펙트와 같은 시계(_dt)를 쓴다. 타격음은 한 번 벨 때 여기서 한 번만 낸다.
    // 도는 동안 나무가 다른 공격에 쓰러졌으면 Damage가 그냥 돌아온다. 피해를 주는 도중 던전이 정리되면 목록이 비고 멈춘다.
    private void TickCuts(float _dt)
    {
        for (int i = cuts.Count - 1; 0 <= i && true == bRunning; i--)
        {
            Cut cut = cuts[i];
            cut.time += _dt;
            if (cut.time < cut.at)
            {
                cuts[i] = cut;
                continue;
            }
            cuts.RemoveAt(i);
            Damage(cut.hit, true);
        }
    }

    // 베기 시작 _time초 뒤의 자리(타겟 기준 등각), 타겟에서 진행 방향 거리, 높이, 도는 각도
    private static void StrikePose(Axe _axe, float _time, out Vector2 _offset, out float _along, out float _height, out float _spin)
    {
        float bitten = DiveTime + BiteTime;
        float u = Mathf.Clamp01((_time - bitten) / CutTime);
        float turned = _time - Mathf.Max(0f, _time - bitten) + CutTime * (u - u * u * CutEase);
        _spin = WindTurn - SpinTurn * turned / (bitten + CutTime * (1f - CutEase));

        if (_time < DiveTime)
        {
            float k = Mathf.Pow(Mathf.Max(0f, _time) / DiveTime, DivePower);
            _offset = HookOffset(_axe, WindTime + _time);
            _along = Vector2.Dot(_offset, _axe.strikeDir);
            _height = Mathf.Lerp(_axe.windLift, ContactLift, k);
            return;
        }
        if (_time < bitten)
        {
            _along = Mathf.Lerp(ContactAlong, BiteEndAlong, (_time - DiveTime) / BiteTime);
            _height = ContactLift;
        }
        else
        {
            // 빠져나가는 속도까지 고르게 줄어들며 비행으로 이어진다
            float reach = NGPlusTuning.AxeDanceStrikeReach - BiteEndAlong;
            float first = 2f * reach / CutTime - ExitSpeed;
            _along = BiteEndAlong + CutTime * (first * u + (ExitSpeed - first) * u * u * 0.5f);
            _height = Mathf.Lerp(ContactLift, 0f, u * u * u);
        }
        _offset = _axe.strikeDir * _along;
    }

    private static void SetSpin(Axe _axe, float _spin, float _lay)
    {
        _axe.bSpin = true;
        _axe.spinLay = _lay;
        VFX_NGPlusAxeDance.SpinPose(Angle(_axe.strikeDir), _spin, out _axe.spinHandle, out _axe.spinEdge);
    }

    // 날이 쓸고 간 두 자락의 나선 면과, 날에서 접선 방향으로 흩어지는 불티
    private void DrawStrikeArc(Axe _axe, float _time, float _dt)
    {
        float end = Mathf.Min(_time, DiveTime + BiteTime + ArcTail);
        VFX_NGPlusAxeDance.SpinPlane(Angle(_axe.strikeDir), out Vector2 e1, out Vector2 e2);
        while (_axe.arcDrawn < end)
        {
            _axe.arcDrawn = Mathf.Min(end, _axe.arcDrawn + ArcStep);
            StrikePose(_axe, _axe.arcDrawn, out Vector2 offset, out _, out float height, out float spin);
            Vector2 pivot = ArcPivot(_axe, offset, height);
            float radius = ArcRadius * Mathf.Min(1f, 0.45f + _axe.arcDrawn / 0.2f * 0.6f);
            for (int i = 0; i < 2; i++)
            {
                float a = spin * Mathf.Deg2Rad + i * Mathf.PI;
                Vector2 v = (Mathf.Cos(a) * e1 + Mathf.Sin(a) * e2) * (radius * (0 == i ? 1f : 0.9f));
                Vector2 lift = new Vector2(0f, 4f);
                vfx.AddTrailPoint(0 == i ? _axe.arc0 : _axe.arc1, _time - _axe.arcDrawn, pivot + v + lift, pivot + v * 0.25f + lift);
            }
        }

        StrikePose(_axe, _time, out Vector2 nowOffset, out _, out float nowHeight, out float nowSpin);
        Vector2 center = ArcPivot(_axe, nowOffset, nowHeight) + new Vector2(0f, 4f);
        float count = _dt * 240f;
        for (int i = 0; i < count; i++)
        {
            if (random.NextDouble() >= count - i) continue;
            float a = nowSpin * Mathf.Deg2Rad;
            Vector2 at = center + (Mathf.Cos(a) * e1 + Mathf.Sin(a) * e2) * (ArcRadius * Range(0.5f, 1f));
            Vector2 tangent = (Mathf.Sin(a) * e1 - Mathf.Cos(a) * e2) * Range(60f, 190f);
            double pick = random.NextDouble();
            vfx.Spark(at.x, at.y, tangent.x, tangent.y + 10f, Range(0.2f, 0.55f),
                pick < 0.6 ? VFX_NGPlusAxeDance.KindStreak : pick < 0.8 ? VFX_NGPlusAxeDance.KindDot : VFX_NGPlusAxeDance.KindDiamond,
                Range(0.9f, 2f), 0, Range(0f, 10f), random.Next(2) == 0 ? 20f : -120f, 3f);
        }
    }

    // 나선이 감기는 가운데(픽셀)
    private static Vector2 ArcPivot(Axe _axe, Vector2 _offset, float _height)
    {
        Vector2 spot = _axe.center + FromIso(_offset);
        return new Vector2(spot.x * Ppu, (spot.y + HoverHeight + _height) * Ppu - 5f);
    }

    private void SprayBite(Axe _axe, float _dt)
    {
        Vector2 spot = _axe.center * Ppu;
        float count = 2f * FxRate * _dt;
        for (int i = 0; i < count; i++)
        {
            if (random.NextDouble() >= count - i) continue;
            float a = Range(0f, Mathf.PI * 2f);
            float v = Range(80f, 260f);
            vfx.Spray(spot.x + Range(-6f, 6f), spot.y + 17f + Range(-7f, 7f), Mathf.Cos(a) * v, -Mathf.Sin(a) * v * 0.7f + 50f, Range(1.1f, 2.3f), spot.y + Range(-12f, 6f), random.Next(3));
        }
    }

    private void BeginWind(Axe _axe)
    {
        SetState(_axe, State.Wind);
        _axe.contactAt = clock + WindTime + DiveTime;
        _axe.hitAt = _axe.contactAt + PickCooldown(_axe, _axe.contactAt);

        Vector2 offset = ToIso(_axe.position - _axe.center);
        _axe.hookRadius = offset.magnitude;
        _axe.hookAngle = Mathf.Atan2(offset.y, offset.x);
        _axe.hookRadial = _axe.speed * Mathf.Cos(_axe.heading - _axe.hookAngle);
        _axe.hookTurn = Mathf.Clamp(_axe.speed * Mathf.Sin(_axe.heading - _axe.hookAngle) / Mathf.Max(0.5f, _axe.hookRadius), -HookTurnMax, HookTurnMax);
        _axe.hookPeak = _axe.hookRadius + HookPull;
        _axe.hookLift = _axe.lift;
        _axe.windLift = Mathf.Max(WindLift, _axe.lift + 0.35f);
        _axe.strikeDir = -Direction((_axe.hookAngle + _axe.hookTurn * HookCurveTime * 0.6f) * Mathf.Rad2Deg);
        for (int i = 0; i < 9; i++) Gather(_axe, Range(0.18f, 0.32f), i % 3, i % 2);
    }

    // 도끼 날 둘레에서 날로 빨려 드는 불씨 하나
    private void Gather(Axe _axe, float _life, int _kind, int _tone)
    {
        Vector2 head = new Vector2(_axe.position.x * Ppu, (_axe.position.y + HoverHeight + _axe.lift) * Ppu);
        float a = Range(0f, Mathf.PI * 2f);
        float r = Range(14f, 32f);
        vfx.Converge(head.x + Mathf.Cos(a) * r, head.y + Mathf.Sin(a) * r, _axe.index, _life, _kind, Range(1f, 2.2f), _tone);
    }

    // // 타겟

    // 평타로 때리던 나무가 쓰러지면 그 자리에서 가장 가까운 나무로 잇고, 평타가 끊기거나 이을 나무가 없으면 집중을 푼다
    private void UpdateFocus()
    {
        if (null == focusTree) return;
        if (focusUntil <= clock)
        {
            focusTree = null;
            return;
        }
        if (true == IsAlive(focusTree, focusReuse)) return;

        TreeObj best = null;
        float bestDistance = NGPlusTuning.AxeDanceFocusNextRange;
        CollectTrees(focusPosition, FromIso(new Vector2(bestDistance, bestDistance)), nearby);
        for (int i = 0; i < nearby.Count; i++)
        {
            float distance = ToIso((Vector2)nearby[i].transform.position - focusPosition).magnitude;
            if (bestDistance <= distance) continue;

            bestDistance = distance;
            best = nearby[i];
        }

        focusTree = best;
        if (null == best) return;
        focusReuse = best.ReuseCount;
        focusPosition = best.transform.position;
    }

    // 화면 안에서 가까운 나무를 고르되 조금씩 흔들어 고른다. 다른 도끼가 노리는 나무와 배리어 나무는 다른 나무가 없을 때만 고른다.
    private TreeObj PickTarget(Axe _axe)
    {
        TreeObj best = null;
        float bestScore = float.MaxValue;
        CollectTrees(viewCenter, viewHalf * NGPlusTuning.AxeDanceTargetArea, nearby);
        for (int i = 0; i < nearby.Count; i++)
        {
            TreeObj tree = nearby[i];
            Vector2 position = tree.transform.position;
            float score = (2f + ToIso(position - _axe.position).magnitude) * Range(0.5f, 1.5f);
            if (tree == _axe.lastTarget) score *= SameTreeScore;
            if (true == tree.bBarrierActive) score += 1000f;
            if (true == IsTargeted(tree)) score += 500f;
            if (bestScore <= score) continue;

            bestScore = score;
            best = tree;
        }
        return best;
    }

    // _center ± _half 사각형 안의 벨 수 있는 나무를 모은다. 숲 전체를 훑지 않고 충돌 격자에서 그 둘레만 찾는다.
    private void CollectTrees(Vector2 _center, Vector2 _half, List<TreeObj> _results)
    {
        _results.Clear();
        if (null == CollisionSystem.Instance) return;

        Vector2 side = new Vector2(_half.x, 0f);
        CollisionSystem.Instance.GetCollidablesNearSegment(_center - side, _center + side, _half.y + TreeQueryMargin, TreeMaxRadius, treeLayerMask, query);
        for (int i = 0; i < query.Count; i++)
        {
            if (false == (query[i] is TreeObj tree) || false == CanHit(tree)) continue;

            Vector2 offset = (Vector2)tree.transform.position - _center;
            if (Mathf.Abs(offset.x) <= _half.x && Mathf.Abs(offset.y) <= _half.y) _results.Add(tree);
        }
        query.Clear();
    }

    // 귀환 경고창과 메인 메뉴 이탈은 같은 표시로 멈춘다. 나갈 때는 숲의 나무가 모두 피해를 받지 않게 되므로 그것으로 가른다.
    private bool IsLeavingForMainMenu()
    {
        IReadOnlyList<TreeObj> trees = manager.ActiveTrees;
        for (int i = 0; i < trees.Count; i++)
        {
            if (null != trees[i] && false == trees[i].bIsSapling) return false == trees[i].bCanApplyDamage;
        }
        return false;
    }

    private bool IsInTargetArea(Vector2 _position)
    {
        Vector2 offset = _position - viewCenter;
        Vector2 half = viewHalf * NGPlusTuning.AxeDanceTargetArea;
        return Mathf.Abs(offset.x) <= half.x && Mathf.Abs(offset.y) <= half.y;
    }

    private bool IsTargeted(TreeObj _tree)
    {
        for (int i = 0; i < axes.Count; i++)
        {
            if (axes[i].target == _tree) return true;
        }
        return false;
    }

    private static bool CanHit(TreeObj _tree)
    {
        return null != _tree && true == _tree.bCanApplyDamage && false == _tree.IsPooled && false == _tree.bDead && true == _tree.gameObject.activeInHierarchy;
    }

    private static bool IsAlive(TreeObj _tree, int _reuse)
    {
        return true == CanHit(_tree) && _reuse == _tree.ReuseCount;
    }

    private static bool IsTargetAlive(Axe _axe)
    {
        return true == IsAlive(_axe.target, _axe.targetReuse);
    }

    // 최대 체력 비율 피해. 별 표식·포자 증폭·과열 배율과 배리어는 다른 공격처럼 나무가 처리한다. 지진처럼 플레이어 공격으로 세지 않는다.
    private void Damage(Hit _hit, bool _bSound)
    {
        if (false == IsAlive(_hit.tree, _hit.reuse)) return;

        float damage = _hit.tree.health.GetMaxHealth() * NGPlusTuning.AxeDanceDamageRatio(tier);
        strikingVisual = _hit.tree.treeVisualComponent;
        try
        {
            if (true == _bSound) _hit.tree.TakeDamage(damage, false);
            else _hit.tree.TakeNGPlusSplashDamage(damage, false);
        }
        finally
        {
            strikingVisual = null;
        }
    }

    // // 필살 일격

    private void BeginUltimate()
    {
        bUltimate = true;

        // 나무+는 기준 화면 전체, 씨앗+는 캐릭터 둘레 등각 타원(본편 지진과 같은 범위 규칙). 가운데와 범위는 여기서 정하고 따라 움직이지 않는다.
        bool bBig = 3 == tier;
        Vector2 center = true == bBig ? ViewCenter() : (Vector2)character.transform.position;

        IReadOnlyList<TreeObj> trees = manager.ActiveTrees;
        for (int i = 0; i < trees.Count; i++)
        {
            if (null == trees[i]) continue;
            vfx.SetDrainForest(trees[i].GetTreeType());
            break;
        }

        ultimate.SetCount(axes.Count);
        for (int i = 0; i < axes.Count; i++)
        {
            Axe axe = axes[i];
            axe.hits.Clear();
            axe.target = null;
            SetState(axe, State.Roam);
            NGPlusAxeDanceUltimate.Flyer flyer = ultimate[i];
            flyer.position = axe.position;
            flyer.velocity = axe.velocity;
            flyer.lift = axe.lift;
            flyer.facing = axe.facing;
        }
        ultimate.Begin(bBig, center, CameraBoundsUtil.GetReferenceViewHalfExtents(), NGPlusTuning.AxeDanceUltimateRadius);
    }

    private void TickUltimate(float _dt)
    {
        ultimate.Tick(_dt);
        // 벤 나무를 처리하는 도중 던전이 정리되면 멈춘다
        if (false == bRunning) return;
        vfx.SetDrain(ultimate.Drain, null != CameraFinder.Instance ? CameraFinder.Instance.PPMainCamera : null);

        for (int i = 0; i < axes.Count; i++)
        {
            Axe axe = axes[i];
            NGPlusAxeDanceUltimate.Flyer flyer = ultimate[i];
            axe.position = flyer.position;
            axe.velocity = flyer.velocity;
            axe.lift = flyer.lift;
            axe.facing = flyer.facing;
            axe.bSpin = flyer.bSpin;
            axe.spinHandle = flyer.spinHandle;
            axe.spinEdge = flyer.spinEdge;
            axe.spinLay = 1f;
            axe.trailLife = 0f < flyer.trailLife ? flyer.trailLife : -1f;
            axe.trailWidth = flyer.trailWidth;
        }
        if (true == ultimate.Running) return;

        bUltimate = false;
        for (int i = 0; i < axes.Count; i++)
        {
            Axe axe = axes[i];
            axe.bSpin = false;
            axe.trailLife = 0f;
            axe.trailWidth = 1f;
            axe.contactAt = 0f;
            axe.hitAt = clock + PickCooldown(axe, clock);
            axe.lastTarget = null;
            SyncFlight(axe);
            EnterRoam(axe, Range(0f, ScatterTime));
            axe.coastUntil = axe.idleUntil;
        }
    }

    void INGPlusAxeDanceHost.CollectTrees(Vector2 _center, Vector2 _half, List<TreeObj> _results) => CollectTrees(_center, _half, _results);

    bool INGPlusAxeDanceHost.CanHit(TreeObj _tree) => CanHit(_tree);

    void INGPlusAxeDanceHost.HitTree(TreeObj _tree, int _reuse, bool _bSound) => Damage(new Hit { tree = _tree, reuse = _reuse }, _bSound);

    // 피해를 미룬 베기의 타격음. 높낮이는 본편 나무 타격음처럼 체력이 많이 줄었을수록 높다.
    void INGPlusAxeDanceHost.PlayHitSound(TreeObj _tree)
    {
        float maxHealth = _tree.health.GetMaxHealth();
        float lostRatio = 0f < maxHealth ? Mathf.Clamp01(1f - _tree.health.GetCurrentHealth() / maxHealth) : 0f;
        Sound.Play(SoundID.TreeHit, _tree.transform.position, 1f, true, Mathf.Lerp(1f, 1.3f, lostRatio));
    }

    void INGPlusAxeDanceHost.Shake(float _intensity, float _time)
    {
        if (null != CameraMoveController.Instance) CameraMoveController.Instance.ShakeCameraIfStronger(_intensity, _time);
    }

    void INGPlusAxeDanceHost.Kick(float _distance, float _time)
    {
        if (null != CameraMoveController.Instance) CameraMoveController.Instance.ShakeCameraKick(Vector3.down, _distance, _time, 0f, 0f);
    }

    // 본편 확대는 도중에 다시 부르면 처음 크기로 튀므로, 다른 확대가 진행 중이면 건너뛴다. 카메라 흔들림 옵션 비율만큼 줄인다.
    void INGPlusAxeDanceHost.Zoom(float _multiplier, float _inTime, float _holdTime, float _outTime)
    {
        CameraMoveController cameraController = CameraMoveController.Instance;
        if (null == cameraController || true == cameraController.IsZooming) return;

        float shakeScale = null != SettingsManager.Instance ? SettingsManager.Instance.Current.cameraShake / SettingsData.SLIDER_MAX : 1f;
        float zoom = 1f + (_multiplier - 1f) * shakeScale;
        if (1.0001f < zoom) cameraController.ZoomCamera(zoom, _inTime, _holdTime, _outTime);
    }

    bool INGPlusAxeDanceHost.IsStopped => 0f < stopLeft;

    // // 순간 멈춤: 게임 전체를 멈춘다. 새 게임+ 규칙 6-6의 예외이며, 본편 지진(QuakeImpactFeedback)과 같은 방식과 안전장치를 쓴다.

    void INGPlusAxeDanceHost.Stop(float _seconds)
    {
        // 일시정지·슬로우 모션 중이면 걸지 않는다(되돌릴 때 그쪽 배율을 덮어쓰게 된다)
        if (0f >= _seconds || false == Mathf.Approximately(Time.timeScale, 1f)) return;

        Time.timeScale = StopTimeScale;
        stopLeft = _seconds;
    }

    private void TickStop()
    {
        if (0f >= stopLeft) return;

        float scale = Time.timeScale;
        // 일시정지 중이면 풀릴 때까지 기다린다
        if (0f >= scale) return;
        // 다른 곳(일시정지 해제 등)이 이미 배율을 정했다
        if (false == Mathf.Approximately(scale, StopTimeScale))
        {
            stopLeft = 0f;
            return;
        }

        stopLeft -= Time.unscaledDeltaTime;
        // 다음 프레임까지 두면 넘치므로 남은 시간이 한 프레임보다 짧으면 지금 푼다(새 게임+ 규칙 6-6: 최대 0.1초)
        if (Time.unscaledDeltaTime <= stopLeft) return;
        stopLeft = 0f;
        Time.timeScale = 1f;
    }

    private void ReleaseStop()
    {
        if (0f >= stopLeft) return;
        stopLeft = 0f;
        if (Mathf.Approximately(Time.timeScale, StopTimeScale)) Time.timeScale = 1f;
    }

    // // 그림

    private static void SetVisible(Axe _axe, bool _bVisible)
    {
        _axe.renderer.enabled = _bVisible;
        _axe.renderer.transform.localScale = Vector3.one;
        if (null == _axe.shadow) return;
        _axe.shadow.enabled = _bVisible;
        _axe.shadow.transform.localScale = Vector3.one;
    }

    private void Draw(Axe _axe, float _dt)
    {
        float bob = Mathf.Sin(clock * BobSpeed + _axe.bobPhase) * BobHeight * _axe.bobWeight;
        float height = HoverHeight + _axe.lift + bob;
        _axe.renderer.transform.position = new Vector3(_axe.position.x, _axe.position.y + height, 0f);
        _axe.sortable.SetHeight(height);
        _axe.sortable.ManualLateUpdate();
        // 도끼가 떠오르거나 내리꽂혀도 그림자는 땅 위 자리에 남는다
        if (null != _axe.shadow) _axe.shadow.transform.position = new Vector3(_axe.position.x, _axe.position.y, 0f);
        if (null == frames) return;

        // 0번은 도끼머리가 화면 안쪽, 4번은 오른쪽, 8번은 앞쪽, 12번은 왼쪽을 본다
        int frame = Mathf.RoundToInt((90f - _axe.facing) / (360f / FrameCount)) & (FrameCount - 1);
        if (frame != _axe.frame)
        {
            _axe.frame = frame;
            _axe.renderer.sprite = frames[frame];
            if (null != _axe.shadow) _axe.shadow.sprite = shadowFrames[frame];
        }
        DrawFx(_axe, _dt);
    }

    // 벨 차례가 가까운 정도(0~1). 가까울수록 잔상이 굵고 길게 타오르며 불씨를 흘린다
    private float CutHeat(Axe _axe)
    {
        if (true == bUltimate) return 0f;
        if (State.Wind == _axe.state || State.Strike == _axe.state) return 1f;
        if (State.Fly != _axe.state) return 0f;
        return Smooth(Mathf.Clamp01(1f - (_axe.hitAt - clock - 0.45f) / 1.5f));
    }

    // 빛 잔상과 눕혀 도는 도끼. 눕혀 도는 동안에는 16방향 그림을 숨긴다.
    private void DrawFx(Axe _axe, float _dt)
    {
        if (false == vfx.Enabled) return;

        Vector2 head = (Vector2)_axe.renderer.transform.position * Ppu;
        int order = _axe.renderer.sortingOrder;
        _axe.renderer.enabled = false == _axe.bSpin;
        // 잔상은 베는 동안에도 끊기지 않는다
        bool bTrail = 0f <= _axe.trailLife;
        bool bSettle = false == bUltimate && (State.Wind == _axe.state || State.Strike == _axe.state);
        float heat = CutHeat(_axe);
        if (false == _axe.bSpin)
        {
            vfx.HideSpin(_axe.index);
            vfx.SetAxe(_axe.index, head, head + VFX_NGPlusAxeDance.BladeOffset(_axe.frame), bTrail, _axe.trailLife, _axe.trailWidth, order, _dt, heat, bSettle, bUltimate);
            return;
        }

        Vector2 center = head + _axe.spinHandle * (6f * _axe.spinLay);
        Vector2 blade = head + _axe.spinHandle * (6f * _axe.spinLay + 5f) + _axe.spinEdge * 6f;
        vfx.SetAxe(_axe.index, head, blade, bTrail, _axe.trailLife, _axe.trailWidth, order, _dt, heat, bSettle, bUltimate);
        // 베는 순간의 도끼는 불꽃 위에 보인다. 힘을 모을 때는 평소처럼 나무에 가려진다.
        bool bFront = State.Strike == _axe.state || true == bUltimate;
        vfx.SetSpin(_axe.index, center, _axe.spinHandle, _axe.spinEdge, true == bFront ? VFX_NGPlusAxeDance.FrontSortingOrder : order);
    }

    private static void Turn(Axe _axe, Vector2 _isoDirection, float _dt)
    {
        if (_isoDirection.sqrMagnitude < 0.0001f) return;
        _axe.facing = Mathf.MoveTowardsAngle(_axe.facing, Angle(_isoDirection), TurnSpeed * _dt);
    }

    // // 계산

    private Vector2 ViewCenter()
    {
        Camera camera = null != CameraFinder.Instance ? CameraFinder.Instance.PPMainCamera : null;
        return null != camera ? camera.transform.position : character.transform.position;
    }

    private float Range(float _min, float _max) => _min + (_max - _min) * (float)random.NextDouble();
    private static float Smooth(float _t) => _t * _t * (3f - 2f * _t);
    private static Vector2 ToIso(Vector2 _world) => new Vector2(_world.x, _world.y * 2f);
    private static Vector2 FromIso(Vector2 _iso) => new Vector2(_iso.x, _iso.y * 0.5f);
    private static float Angle(Vector2 _iso) => Mathf.Atan2(_iso.y, _iso.x) * Mathf.Rad2Deg;
    private static Vector2 Direction(float _degrees) => new Vector2(Mathf.Cos(_degrees * Mathf.Deg2Rad), Mathf.Sin(_degrees * Mathf.Deg2Rad));
}
