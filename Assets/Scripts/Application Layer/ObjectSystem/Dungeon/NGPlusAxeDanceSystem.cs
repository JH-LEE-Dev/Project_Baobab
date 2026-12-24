using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 4스테이지 전리품(용암 씨앗+/나무+) 효과인 "도끼군무". 떠다니는 도끼들이 화면 안 나무를 베고, 불씨로 게이지가 차면 필살 일격을 낸다.
/// 게이지·쿨타임·발동 조건은 본편 지진 자리(InDungeonObjectManager.ChargeQuake)를 그대로 쓰고, 지진 대신 Ultimate가 불린다.
///
///  - 베기: 나무 둘레를 위쪽으로 감아 돌아 자세를 잡은 뒤 나무를 꿰뚫고 지나간다. 타겟과, 타겟에서 진행 방향으로 뻗은 직선 범위의 나무가 맞는다.
///  - 집중: 앞의 다섯 자루는 플레이어 평타가 나무에 맞으면 그 나무 위쪽에 둘러서서 저마다 쿨타임이 찰 때마다 벤다. 평타가 끊기면 다시 흩어진다.
///  - 나무+(III)의 나머지 다섯 자루는 플레이어와 상관없이 늘 자유롭게 벤다.
///  - 필살 일격: 한 자루씩 난무하다가 불 회오리에 올라타고, 휩쓸린 나무가 떠오르면 몰아 벤 뒤 땅에 박는다(NGPlusAxeDanceUltimate).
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

    // 자유롭게 떠다닐 때(월드/초)
    private const float RoamSpeed = 4f;
    private const float RoamAccel = 14f;
    private const float RoamFarDistance = 10f; // 이보다 멀어지면(텔레포트 등) 그만큼 빨리 따라온다
    private const float RoamPointTime = 2.5f;
    private const float RoamArea = 0.8f;       // 기준 화면에서 떠다니는 범위 비율
    private const float LiftSettleSpeed = 6f;

    // 나무에 다가가 자세를 잡을 때(등각 거리). 먼저 둘레까지 다가온 뒤 속도를 죽이며 감아 돈다.
    private const float ReadyRadius = 1.7f;
    private const float ReadyLift = 0.12f;
    private const float ReadyBehindLift = 0.65f; // 나무 바로 뒤에 설 때 더 띄우는 높이. 가려져도 도끼머리는 나무 위로 보인다.
    private const float ApproachTimeMin = 0.7f;
    private const float ApproachTimeMax = 1.6f;
    private const float ApproachTimePerDistance = 0.07f;
    private const float ApproachBlendTime = 0.4f;
    private const float ApproachReachPart = 0.75f; // 둘레에 닿는 때(접근 시간 비율)
    private const float ApproachTurnPart = 0.3f;   // 감아 돌기 시작하는 때
    private const float ApproachLead = 1.9f;       // 쿨타임이 이만큼 남으면 미리 다가간다. 일찍 닿을 것 같으면 그만큼 천천히 온다.
    private const float RetryTime = 0.3f;

    // 힘 모으기: 뒤로 빠지며 들어 올리고 도끼머리를 옆으로 젖힌다
    private const float WindTime = 0.32f;
    private const float WindRaiseTime = 0.24f;
    private const float WindPull = 1.1f;
    private const float WindLift = 0.8f;
    private const float WindTurn = 110f;     // 힘을 모으며 눕힌 도끼가 도는 각도
    private const float WindLayTime = 0.16f; // 회전면에 눕는 시간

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
    private const float StrikeLead = 0.1f;     // 파고드는 시간이 길어진 만큼 일찍 힘을 모은다(나무에 닿는 때와 주기는 그대로)
    private const float ArcStep = 0.0025f;     // 쓸고 간 면에 점을 남기는 간격(초)
    private const float ArcLife = 0.082f;
    private const float ArcRadius = 30f;       // 픽셀
    private const float ArcTail = 0.02f;       // 물기가 끝난 뒤 나선 면이 더 그려지는 시간. 그 뒤로는 나무를 도는 초승달이 이어받는다
    private const int CutVariants = 4;         // 회전 베기의 마무리 종류
    private const float ExitSpeed = 5f;   // 등각 거리/초
    private const float CoastTime = 0.35f;
    private const float CoastDrag = 2.5f;

    private const float TreeMaxRadius = 0.75f;
    private const float DismissTime = 0.25f; // 원정이 끝날 때 줄어들며 사라지는 시간(부메랑과 같다)
    private const float StopTimeScale = 0.02f; // 순간 멈춤 동안의 게임 시간 배율(본편 지진과 같다)

    private enum State
    {
        Roam,
        Approach,
        Ready,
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
        public float cooldown;
        public Vector2 position;
        public Vector2 velocity;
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
        public float readyLift;    // 자세를 잡았을 때 높이
        public float windLift;     // 힘을 모아 들어 올렸을 때 높이

        public Vector2 roamOffset; // 화면 가운데 기준
        public float roamUntil;
        public float idleUntil;    // 이때까지는 새 타겟을 고르지 않는다
        public float coastUntil;   // 이때까지는 베던 힘으로 미끄러진다

        public TreeObj target;
        public int targetReuse;
        public Vector2 center;     // 타겟 밑동
        public Vector2 approachStart;
        public Vector2 approachVelocity;
        public float approachTime;
        public float approachLift;
        public float radius0;
        public float angle0;
        public float angleDelta;
        public Vector2 strikeDir;  // 등각 단위 벡터

        public readonly List<Hit> hits = new List<Hit>(16);
        public int nextHit;
    }

    private static readonly System.Comparison<Hit> HitOrder = (_a, _b) => _a.along.CompareTo(_b.along);

    private static NGPlusAxeDanceSystem instance;

    private readonly List<Axe> axes = new List<Axe>(NGPlusTuning.AxeDanceCountTier3);
    private readonly List<IStaticCollidable> query = new List<IStaticCollidable>(128);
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
            axe.velocity = FromIso(Direction(angle)) * ExitSpeed;
            axe.facing = angle;
            axe.lift = 0f;
            axe.bobWeight = 0f;
            axe.bobPhase = Range(0f, Mathf.PI * 2f);
            axe.bSpin = false;
            axe.trailLife = 0f;
            axe.trailWidth = 1f;
            // 처음에는 저마다 다른 때에 움직이기 시작하게 흩어 놓는다
            axe.cooldown = Range(ApproachLead, NGPlusTuning.AxeDanceCooldownMax);
            EnterRoam(axe, CoastTime);
            axe.coastUntil = CoastTime;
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
        vfx.VortexPull = 0f;
        vfx.VortexSpin = 1f;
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
        if (true == manager.bStarGazeSuspendedByGameEnd) return;

        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        clock += dt;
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
            bool bFloating = false == bUltimate && (State.Roam == axe.state || State.Approach == axe.state || State.Ready == axe.state);
            axe.bobWeight = Mathf.MoveTowards(axe.bobWeight, true == bFloating ? 1f : 0f, dt * 5f);
            Draw(axe, fxStep);
        }
        if (true == bUltimate) ultimate.Paint();
        vfx.Tick(fxStep);
    }

    // // 도끼 한 자루

    private void Tick(Axe _axe, float _dt)
    {
        _axe.cooldown -= _dt;
        _axe.time += _dt;

        // 집중 중인 도끼는 베는 도중만 아니면 곧바로 타겟을 바꾼다
        bool bFocusing = true == _axe.bFocuses && null != focusTree;
        if (true == bFocusing && State.Wind != _axe.state && State.Strike != _axe.state && _axe.idleUntil <= clock && _axe.target != focusTree)
        {
            BeginApproach(_axe, focusTree, true);
        }

        switch (_axe.state)
        {
            case State.Roam:
                Roam(_axe, _dt);
                if (true == bFocusing || ApproachLead < _axe.cooldown || clock < _axe.idleUntil) break;

                TreeObj next = PickTarget(_axe);
                if (null != next) BeginApproach(_axe, next, false);
                else _axe.idleUntil = clock + RetryTime;
                break;

            case State.Approach:
                if (false == IsTargetAlive(_axe)) { EnterRoam(_axe, 0f); break; }
                Approach(_axe, _dt);
                break;

            case State.Ready:
                if (false == IsTargetAlive(_axe)) { EnterRoam(_axe, 0f); break; }
                PlaceAtReady(_axe, 0f);
                _axe.lift = _axe.readyLift;
                Turn(_axe, _axe.strikeDir, _dt);
                // 평타가 끊겨 집중이 풀리면 쿨타임이 많이 남은 도끼는 다시 흩어진다
                if (true == _axe.bFocuses && false == bFocusing && ApproachLead < _axe.cooldown) { EnterRoam(_axe, 0f); break; }
                // 힘을 모으는 시간을 빼고 시작해, 나무에 닿는 순간이 쿨타임이 끝나는 때와 맞게 한다
                if (_axe.cooldown <= WindTime + StrikeLead) BeginWind(_axe);
                break;

            case State.Wind:
                float raise = Mathf.Clamp01(_axe.time / WindRaiseTime);
                raise = 1f - (1f - raise) * (1f - raise) * (1f - raise);
                PlaceAtReady(_axe, WindPull * raise);
                _axe.lift = Mathf.Lerp(_axe.readyLift, _axe.windLift, raise);
                _axe.facing = Angle(_axe.strikeDir);
                SetSpin(_axe, WindTurn * raise, Smooth(Mathf.Clamp01(_axe.time / WindLayTime)));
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
        _axe.coastUntil = 0f;
    }

    private void Roam(Axe _axe, float _dt)
    {
        _axe.lift = Mathf.Lerp(_axe.lift, 0f, 1f - Mathf.Exp(-LiftSettleSpeed * _dt));
        if (clock < _axe.coastUntil)
        {
            _axe.velocity *= Mathf.Exp(-CoastDrag * _dt);
            _axe.position += _axe.velocity * _dt;
            return;
        }

        Vector2 view = ViewCenter();
        Vector2 to = view + _axe.roamOffset - _axe.position;
        if (_axe.roamUntil <= clock || to.sqrMagnitude < 1f)
        {
            Vector2 half = CameraBoundsUtil.GetReferenceViewHalfExtents() * RoamArea;
            _axe.roamOffset = new Vector2(Range(-half.x, half.x), Range(-half.y, half.y));
            _axe.roamUntil = clock + RoamPointTime;
            to = view + _axe.roamOffset - _axe.position;
        }

        float far = Mathf.Max(0f, to.magnitude - RoamFarDistance);
        _axe.velocity = Vector2.MoveTowards(_axe.velocity, to.normalized * (RoamSpeed + far * 2f), (RoamAccel + far * 6f) * _dt);
        _axe.position += _axe.velocity * _dt;
        Turn(_axe, ToIso(_axe.velocity), _dt);
    }

    // 지금 자리에서 나무 둘레 자세 자리까지 감아 도는 길을 정한다. 자세 자리는 늘 나무 위쪽을 지나서 닿는다.
    private void BeginApproach(Axe _axe, TreeObj _tree, bool _bFocus)
    {
        _axe.target = _tree;
        _axe.targetReuse = _tree.ReuseCount;
        _axe.center = _tree.transform.position;
        _axe.approachStart = _axe.position;
        _axe.approachVelocity = _axe.velocity;

        Vector2 from = ToIso(_axe.position - _axe.center);
        _axe.radius0 = from.magnitude;
        _axe.angle0 = 0.01f < _axe.radius0 ? Mathf.Atan2(from.y, from.x) * Mathf.Rad2Deg : 90f;
        _axe.approachLift = _axe.lift;
        _axe.approachTime = Mathf.Clamp(0.55f + _axe.radius0 * ApproachTimePerDistance, ApproachTimeMin, ApproachTimeMax);
        if (false == _bFocus) _axe.approachTime = Mathf.Clamp(_axe.cooldown - (WindTime + StrikeLead), _axe.approachTime, ApproachLead);

        if (true == _bFocus)
        {
            // 나무 위쪽을 부채꼴로 나눠 선다(20 ~ 160도)
            float slot = Mathf.Lerp(20f, 160f, _axe.index / (float)Mathf.Max(1, NGPlusTuning.AxeDanceFocusCount - 1));
            _axe.angleDelta = Mathf.DeltaAngle(_axe.angle0, slot);
        }
        else
        {
            // 오른쪽에서 오면 왼쪽으로, 왼쪽에서 오면 오른쪽으로 위를 넘어 돈다. 끝 자리는 반대편 옆을 조금 지난 곳까지다.
            bool bRight = Mathf.Cos(_axe.angle0 * Mathf.Deg2Rad) >= 0f;
            float side = true == bRight ? _axe.angle0 : Mathf.DeltaAngle(_axe.angle0, 180f);
            float sweep = Mathf.Min(200f - side, Range(110f, 200f));
            _axe.angleDelta = true == bRight ? sweep : -sweep;
        }

        _axe.strikeDir = -Direction(_axe.angle0 + _axe.angleDelta);
        float behind = Mathf.Max(0f, -_axe.strikeDir.y);
        _axe.readyLift = ReadyLift + ReadyBehindLift * behind * behind;
        _axe.windLift = Mathf.Max(WindLift, _axe.readyLift + 0.35f);
        SetState(_axe, State.Approach);
    }

    private void Approach(Axe _axe, float _dt)
    {
        float u = Mathf.Clamp01(_axe.time / _axe.approachTime);
        float radius = Mathf.Lerp(_axe.radius0, ReadyRadius, Smooth(Mathf.Clamp01(u / ApproachReachPart)));
        float angle = _axe.angle0 + _axe.angleDelta * Smooth(Mathf.Clamp01((u - ApproachTurnPart) / (1f - ApproachTurnPart)));
        _axe.lift = Mathf.Lerp(_axe.approachLift, _axe.readyLift, Smooth(u));
        Vector2 position = _axe.center + FromIso(Direction(angle) * radius);

        // 날아오던 속도에서 매끄럽게 이어지게 처음 잠깐 섞는다
        float blend = Smooth(Mathf.Clamp01(_axe.time / ApproachBlendTime));
        if (blend < 1f) position = Vector2.Lerp(_axe.approachStart + _axe.approachVelocity * _axe.time, position, blend);

        Vector2 moved = position - _axe.position;
        _axe.velocity = moved / _dt;
        _axe.position = position;

        // 오는 동안은 나아가는 쪽을, 가까워지면 나무를 본다
        Vector2 look = 0.55f < u ? _axe.center - position : moved;
        Turn(_axe, ToIso(look), _dt);

        if (1f <= u)
        {
            _axe.velocity = Vector2.zero;
            SetState(_axe, State.Ready);
        }
    }

    private void PlaceAtReady(Axe _axe, float _pull)
    {
        _axe.position = _axe.center - FromIso(_axe.strikeDir * (ReadyRadius + _pull));
    }

    private void BeginStrike(Axe _axe)
    {
        SetState(_axe, State.Strike);
        _axe.cooldown = Range(NGPlusTuning.AxeDanceCooldownMin, NGPlusTuning.AxeDanceCooldownMax) + StrikeLead;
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
        StrikePose(_axe, time, out float along, out float height, out float spin);
        _axe.lift = height;
        _axe.facing = Angle(_axe.strikeDir);
        SetSpin(_axe, spin, 1f);

        bool bBite = DiveTime <= time && time < DiveTime + BiteTime;
        float u = bBite ? (time - DiveTime) / BiteTime : 0f;
        float shake = bBite ? Mathf.Sin(u * Mathf.PI * 9f) * BiteShake * (1f - u) : 0f;
        _axe.position = _axe.center + FromIso(_axe.strikeDir * along) + new Vector2(shake, 0f);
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
        _axe.velocity = FromIso(_axe.strikeDir) * ExitSpeed;
        EnterRoam(_axe, CoastTime);
        _axe.coastUntil = clock + CoastTime;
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

    // 베기 시작 _time초 뒤의 자리(타겟에서 진행 방향 거리), 높이, 도는 각도
    private static void StrikePose(Axe _axe, float _time, out float _along, out float _height, out float _spin)
    {
        float bitten = DiveTime + BiteTime;
        float u = Mathf.Clamp01((_time - bitten) / CutTime);
        float turned = _time - Mathf.Max(0f, _time - bitten) + CutTime * (u - u * u * CutEase);
        _spin = WindTurn - SpinTurn * turned / (bitten + CutTime * (1f - CutEase));

        if (_time < DiveTime)
        {
            float k = Mathf.Pow(Mathf.Max(0f, _time) / DiveTime, DivePower);
            _along = Mathf.Lerp(-(ReadyRadius + WindPull), ContactAlong, k);
            _height = Mathf.Lerp(_axe.windLift, ContactLift, k);
        }
        else if (_time < bitten)
        {
            _along = Mathf.Lerp(ContactAlong, BiteEndAlong, (_time - DiveTime) / BiteTime);
            _height = ContactLift;
        }
        else
        {
            float eased = 1f - (1f - u) * (1f - u);
            _along = BiteEndAlong + (NGPlusTuning.AxeDanceStrikeReach - BiteEndAlong) * (eased * 0.75f + u * 0.25f);
            _height = Mathf.Lerp(ContactLift, 0f, u * u * u);
        }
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
            StrikePose(_axe, _axe.arcDrawn, out float along, out float height, out float spin);
            Vector2 pivot = ArcPivot(_axe, along, height);
            float radius = ArcRadius * Mathf.Min(1f, 0.45f + _axe.arcDrawn / 0.2f * 0.6f);
            for (int i = 0; i < 2; i++)
            {
                float a = spin * Mathf.Deg2Rad + i * Mathf.PI;
                Vector2 v = (Mathf.Cos(a) * e1 + Mathf.Sin(a) * e2) * (radius * (0 == i ? 1f : 0.9f));
                Vector2 lift = new Vector2(0f, 4f);
                vfx.AddTrailPoint(0 == i ? _axe.arc0 : _axe.arc1, _time - _axe.arcDrawn, pivot + v + lift, pivot + v * 0.25f + lift);
            }
        }

        StrikePose(_axe, _time, out float nowAlong, out float nowHeight, out float nowSpin);
        Vector2 center = ArcPivot(_axe, nowAlong, nowHeight) + new Vector2(0f, 4f);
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
    private static Vector2 ArcPivot(Axe _axe, float _along, float _height)
    {
        Vector2 spot = _axe.center + FromIso(_axe.strikeDir * _along);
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
        IReadOnlyList<TreeObj> trees = manager.ActiveTrees;
        for (int i = 0; i < trees.Count; i++)
        {
            if (false == CanHit(trees[i])) continue;

            float distance = ToIso((Vector2)trees[i].transform.position - focusPosition).magnitude;
            if (bestDistance <= distance) continue;

            bestDistance = distance;
            best = trees[i];
        }

        focusTree = best;
        if (null == best) return;
        focusReuse = best.ReuseCount;
        focusPosition = best.transform.position;
    }

    // 화면 안에서 가까운 나무를 고르되 조금씩 흔들어 고른다. 다른 도끼가 노리는 나무와 배리어 나무는 다른 나무가 없을 때만 고른다.
    private TreeObj PickTarget(Axe _axe)
    {
        Vector2 view = ViewCenter();
        Vector2 half = CameraBoundsUtil.GetReferenceViewHalfExtents() * NGPlusTuning.AxeDanceTargetArea;
        TreeObj best = null;
        float bestScore = float.MaxValue;
        IReadOnlyList<TreeObj> trees = manager.ActiveTrees;
        for (int i = 0; i < trees.Count; i++)
        {
            TreeObj tree = trees[i];
            if (false == CanHit(tree)) continue;

            Vector2 position = tree.transform.position;
            if (half.x < Mathf.Abs(position.x - view.x) || half.y < Mathf.Abs(position.y - view.y)) continue;

            float score = (2f + ToIso(position - _axe.position).magnitude) * Range(0.5f, 1.5f);
            if (true == tree.bBarrierActive) score += 1000f;
            if (true == IsTargeted(tree)) score += 500f;
            if (bestScore <= score) continue;

            bestScore = score;
            best = tree;
        }
        return best;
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
            axe.cooldown = Range(NGPlusTuning.AxeDanceCooldownMin, NGPlusTuning.AxeDanceCooldownMax);
            EnterRoam(axe, Range(0f, CoastTime));
        }
    }

    IReadOnlyList<TreeObj> INGPlusAxeDanceHost.Trees => manager.ActiveTrees;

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
        if (0f < stopLeft) return;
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

    // 빛 잔상과 눕혀 도는 도끼. 눕혀 도는 동안에는 16방향 그림을 숨긴다.
    private void DrawFx(Axe _axe, float _dt)
    {
        if (false == vfx.Enabled) return;

        Vector2 head = (Vector2)_axe.renderer.transform.position * Ppu;
        int order = _axe.renderer.sortingOrder;
        _axe.renderer.enabled = false == _axe.bSpin;
        // 베는 동안에는 나선 면이 대신하므로 잔상을 남기지 않는다
        bool bTrail = State.Strike != _axe.state && 0f <= _axe.trailLife;
        if (false == _axe.bSpin)
        {
            vfx.HideSpin(_axe.index);
            vfx.SetAxe(_axe.index, head, head + VFX_NGPlusAxeDance.BladeOffset(_axe.frame), bTrail, _axe.trailLife, _axe.trailWidth, order, _dt);
            return;
        }

        Vector2 center = head + _axe.spinHandle * (6f * _axe.spinLay);
        Vector2 blade = head + _axe.spinHandle * (6f * _axe.spinLay + 5f) + _axe.spinEdge * 6f;
        vfx.SetAxe(_axe.index, head, blade, bTrail, _axe.trailLife, _axe.trailWidth, order, _dt);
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
