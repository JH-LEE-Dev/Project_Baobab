using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 4스테이지 전리품(용암 씨앗+/나무+) 효과인 "도끼군무". 떠다니는 도끼들이 화면 안 나무를 베고, 불씨로 게이지가 차면 필살 일격을 낸다.
/// 게이지·쿨타임·발동 조건은 본편 지진 자리(InDungeonObjectManager.ChargeQuake)를 그대로 쓰고, 지진 대신 Ultimate가 불린다.
///
///  - 베기: 나무 둘레를 위쪽으로 감아 돌아 자세를 잡은 뒤 나무를 꿰뚫고 지나간다. 타겟과, 타겟에서 진행 방향으로 뻗은 직선 범위의 나무가 맞는다.
///  - 집중: 앞의 다섯 자루는 플레이어 평타가 나무에 맞으면 그 나무 위쪽에 둘러서서 저마다 쿨타임이 찰 때마다 벤다. 평타가 끊기면 다시 흩어진다.
///  - 나무+(III)의 나머지 다섯 자루는 플레이어와 상관없이 늘 자유롭게 벤다.
///  - 필살 일격: 모든 도끼가 범위 전체를 방향을 바꿔 가며 쓸고 지나간 뒤, 마지막에 높이 떠올랐다가 한꺼번에 내리꽂힌다. 도끼가 지나가는 순간 그 줄의 나무가 맞는다.
///
/// 자리는 땅 위 좌표이고 그림만 HoverHeight만큼 띄운다. "등각"은 세로를 두 배로 편 바닥 평면이다.
/// 앞뒤는 나무·캐릭터와 같은 정렬기(CustomSortable)로 땅 위 자리에 맞춰 정한다. 나무 뒤를 돌면 가려지고 앞으로 나오면 나무를 덮는다.
/// 숲에 들어올 때 새 게임+이고 전리품이 있을 때만 만들어지고(Prepare), 씬이 내려가면 함께 사라진다. 그림이 없어도 판정은 그대로 돈다.
/// </summary>
public sealed class NGPlusAxeDanceSystem : MonoBehaviour
{
    private const string SortingLayerName = "Objects"; // 나무·캐릭터·드론과 같은 층
    private const string ShadowSortingLayerName = "TreeShadow"; // 드론·부메랑 그림자와 같은 층
    private const int FrameCount = 16;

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
    private const float WindTurn = 68f;

    // 내리꽂기 → 나무에 박혀 잠깐 멈춤 → 뚫고 나가며 감속
    private const float DiveTime = 0.1f;
    private const float DivePower = 2.4f;
    private const float ContactAlong = 0.3f; // 나무를 막 지난 자리라, 뒤에서 와도 박힌 도끼가 나무 앞에 보인다
    private const float ContactLift = -0.15f;
    private const float BiteTime = 0.075f;
    private const float BiteShake = 0.035f;
    private const float CutTime = 0.27f;
    private const float CutTurn = 45f;
    private const float ExitSpeed = 5f;   // 등각 거리/초
    private const float CoastTime = 0.35f;
    private const float CoastDrag = 2.5f;

    // 필살 일격(등각 거리)
    private const float UltimateGatherTime = 0.55f;
    private const float UltimateStagger = 0.12f;  // 도끼마다 늦게 출발하는 최대 시간. 돌아 나오는 시간보다 짧아야 한다.
    private const float UltimateSpeed = 32f;      // 평균. 도끼가 한 프레임에 제 길이보다 멀리 가지 않아야 눈에 보인다.
    private const float UltimateSpeedSwing = 0.25f;
    private const float UltimateTurnTime = 0.24f;
    private const float UltimateTurnLift = 0.5f;
    private const float UltimateTurnAngle = 144f; // 다음 방향. 지나간 끝에서 36도 옆이 다음 출발 자리다.
    private const float UltimateRiseTime = 0.42f;
    private const float UltimateRiseLift = 2.4f;
    private const float UltimateHangTime = 0.16f;
    private const float UltimateSlamTime = 0.11f;
    private const float UltimateSlamSpread = 0.8f; // 내리꽂는 자리가 퍼지는 범위 비율
    private const float UltimateSlamFront = 45f;   // 내리꽂은 자리에서 피해가 퍼지는 속도
    private const float UltimateBuryTime = 0.2f;

    private const float TreeMaxRadius = 0.75f;
    private const float DismissTime = 0.25f; // 원정이 끝날 때 줄어들며 사라지는 시간(부메랑과 같다)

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
        public int axe; // 필살 일격에서 이 나무가 있는 줄의 도끼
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
        public float swingSide;    // 도끼머리를 젖히는 쪽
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

        // 필살 일격(등각, 범위 가운데 기준)
        public float delay;
        public Vector2 ultimateFrom;
        public Vector2 ultimateFromVelocity;
        public Vector2 slamSpot;
    }

    private static readonly System.Comparison<Hit> HitOrder = (_a, _b) => _a.along.CompareTo(_b.along);

    private static NGPlusAxeDanceSystem instance;

    private readonly List<Axe> axes = new List<Axe>(NGPlusTuning.AxeDanceCountTier3);
    private readonly List<IStaticCollidable> query = new List<IStaticCollidable>(128);
    private readonly List<Hit> ultimateHits = new List<Hit>(256);

    private InDungeonObjectManager manager;
    private Character character;
    private Sprite[] frames;
    private Sprite[] shadowFrames;
    private int treeLayerMask;
    private int tier;
    private System.Random random;
    private bool bRunning;
    private float dismissLeft; // 0보다 크면 줄어들며 사라지는 중
    private float clock; // 귀환 경고창이 떠 있는 동안에는 흐르지 않는다

    private TreeObj focusTree;
    private int focusReuse;
    private Vector2 focusPosition;
    private float focusUntil;

    private bool bUltimate;
    private float ultimateTime;
    private int ultimateWave; // 지금 맞을 나무를 모아 둔 차례(-1이면 아직 모이는 중)
    private bool bUltimateSounded;
    private Vector2 ultimateCenter;
    private Rect ultimateRect;
    private float ultimateExtent;
    private float ultimateSweepTime;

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

    /// <summary>도끼를 모두 거둔다(던전 정리). 다음 Begin까지 아무것도 하지 않는다.</summary>
    public static void StopAll()
    {
        if (null != instance) instance.Clear();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private void Setup(InDungeonObjectManager _manager, int _tier, int _treeLayerMask, NGPlusVfxSet _vfx)
    {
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
            // 처음에는 저마다 다른 때에 움직이기 시작하게 흩어 놓는다
            axe.cooldown = Range(ApproachLead, NGPlusTuning.AxeDanceCooldownMax);
            EnterRoam(axe, CoastTime);
            axe.coastUntil = CoastTime;
            Draw(axe);
            SetVisible(axe, null != frames);
        }
    }

    private void Clear()
    {
        Halt();
        dismissLeft = 0f;
        for (int i = 0; i < axes.Count; i++) SetVisible(axes[i], false);
    }

    // 베기를 모두 끝낸다. 그림은 그대로 둔다.
    private void Halt()
    {
        bRunning = false;
        bUltimate = false;
        focusTree = null;
        focusUntil = 0f;
        ultimateHits.Clear();
        for (int i = 0; i < axes.Count; i++)
        {
            axes[i].target = null;
            axes[i].hits.Clear();
        }
    }

    // 그 자리에서 줄어들며 사라진다. 다 줄면 숨긴다.
    private void TickDismiss()
    {
        dismissLeft -= Time.deltaTime;
        if (dismissLeft <= 0f)
        {
            Clear();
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
        if (false == bRunning)
        {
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
        }
        finally
        {
            TreeTileWriteBatch.End();
        }

        if (false == bRunning) return;
        for (int i = 0; i < axes.Count; i++)
        {
            Axe axe = axes[i];
            bool bFloating = false == bUltimate && (State.Roam == axe.state || State.Approach == axe.state || State.Ready == axe.state);
            axe.bobWeight = Mathf.MoveTowards(axe.bobWeight, true == bFloating ? 1f : 0f, dt * 5f);
            Draw(axe);
        }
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
                // 힘을 모으는 시간을 빼고 시작해, 내리꽂는 순간이 쿨타임이 끝나는 때와 맞게 한다
                if (_axe.cooldown <= WindTime) SetState(_axe, State.Wind);
                break;

            case State.Wind:
                float raise = Mathf.Clamp01(_axe.time / WindRaiseTime);
                raise = 1f - (1f - raise) * (1f - raise) * (1f - raise);
                PlaceAtReady(_axe, WindPull * raise);
                _axe.lift = Mathf.Lerp(_axe.readyLift, _axe.windLift, raise);
                _axe.facing = Angle(_axe.strikeDir) + _axe.swingSide * WindTurn * raise;
                if (WindTime <= _axe.time) BeginStrike(_axe);
                break;

            case State.Strike:
                Strike(_axe);
                break;
        }
    }

    private static void SetState(Axe _axe, State _state)
    {
        _axe.state = _state;
        _axe.time = 0f;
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
        if (false == _bFocus) _axe.approachTime = Mathf.Clamp(_axe.cooldown - WindTime, _axe.approachTime, ApproachLead);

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
        _axe.swingSide = 0f <= _axe.angleDelta ? 1f : -1f;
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
        _axe.cooldown = Range(NGPlusTuning.AxeDanceCooldownMin, NGPlusTuning.AxeDanceCooldownMax);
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

    private void Strike(Axe _axe)
    {
        float reach = NGPlusTuning.AxeDanceStrikeReach;
        float cutLength = reach - ContactAlong;
        float time = _axe.time;
        float angle = Angle(_axe.strikeDir);
        float along;
        float shake = 0f;
        bool bEnd = false;

        if (time < DiveTime)
        {
            float u = Mathf.Pow(time / DiveTime, DivePower);
            along = Mathf.Lerp(-(ReadyRadius + WindPull), ContactAlong, u);
            _axe.lift = Mathf.Lerp(_axe.windLift, ContactLift, u);
            _axe.facing = angle + _axe.swingSide * WindTurn * (1f - u);
        }
        else if (time < DiveTime + BiteTime)
        {
            float u = (time - DiveTime) / BiteTime;
            along = ContactAlong;
            shake = Mathf.Sin(u * Mathf.PI * 4f) * BiteShake * (1f - u);
            _axe.lift = ContactLift;
            _axe.facing = angle;
        }
        else
        {
            float u = Mathf.Clamp01((time - DiveTime - BiteTime) / CutTime);
            bEnd = 1f <= u;
            // 끝에서 ExitSpeed가 남게 감속한다
            float rest = ExitSpeed * CutTime / cutLength;
            along = ContactAlong + cutLength * ((1f - (1f - u) * (1f - u) * (1f - u)) * (1f - rest) + u * rest);
            _axe.lift = Mathf.Lerp(ContactLift, 0f, Smooth(u));
            _axe.facing = angle - _axe.swingSide * CutTurn * (1f - (1f - u) * (1f - u));
        }
        _axe.position = _axe.center + FromIso(_axe.strikeDir * along) + new Vector2(shake, 0f);
        if (time < DiveTime) return;

        // 타겟은 박히는 순간, 그 뒤 나무는 도끼가 지나가는 순간 맞는다
        float passed = Mathf.Max(0f, along);
        while (_axe.nextHit < _axe.hits.Count && _axe.hits[_axe.nextHit].along <= passed)
        {
            Hit hit = _axe.hits[_axe.nextHit];
            // 타격음은 한 번 벨 때 한 번만 낸다
            Damage(hit, 0 == _axe.nextHit);
            _axe.nextHit++;
        }
        if (false == bEnd || false == bRunning) return;

        _axe.hits.Clear();
        _axe.velocity = FromIso(_axe.strikeDir) * ExitSpeed;
        EnterRoam(_axe, CoastTime);
        _axe.coastUntil = clock + CoastTime;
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
        if (true == _bSound) _hit.tree.TakeDamage(damage, false);
        else _hit.tree.TakeNGPlusSplashDamage(damage, false);
    }

    // // 필살 일격

    private void BeginUltimate()
    {
        bUltimate = true;
        ultimateWave = -1;
        ultimateTime = 0f;

        // 나무+는 기준 화면 전체, 씨앗+는 캐릭터 둘레 등각 타원(본편 지진과 같은 범위 규칙)
        Vector2 half = CameraBoundsUtil.GetReferenceViewHalfExtents();
        if (3 == tier)
        {
            ultimateCenter = ViewCenter();
            ultimateExtent = Mathf.Max(half.x, half.y * 2f);
        }
        else
        {
            ultimateCenter = character.transform.position;
            ultimateExtent = NGPlusTuning.AxeDanceUltimateRadius;
            half = new Vector2(ultimateExtent, ultimateExtent * 0.5f);
        }
        ultimateRect = new Rect(ultimateCenter - half, half * 2f);
        ultimateSweepTime = ultimateExtent * 2f / UltimateSpeed;

        for (int i = 0; i < axes.Count; i++)
        {
            Axe axe = axes[i];
            axe.hits.Clear();
            axe.target = null;
            axe.delay = Range(0f, UltimateStagger);
            axe.ultimateFrom = ToIso(axe.position - ultimateCenter);
            axe.ultimateFromVelocity = Vector2.ClampMagnitude(ToIso(axe.velocity), UltimateSpeed);
            axe.approachLift = axe.lift;
            // 해바라기 씨처럼 범위에 고르게 흩어진 자리
            axe.slamSpot = Direction(137.5f * i + 90f) * (ultimateExtent * UltimateSlamSpread * Mathf.Sqrt((i + 0.5f) / axes.Count));
        }
    }

    // 쓸고 지나가는 횟수. 마지막 한 번은 내리꽂기다.
    private static int SweepCount => NGPlusTuning.AxeDanceUltimateHits - 1;

    // _wave번째 쓸기가 시작되는 때(도끼마다 늦는 시간은 빼고). SweepCount번째면 떠오르기 시작하는 때다.
    private float WaveStart(int _wave) => UltimateGatherTime + _wave * (ultimateSweepTime + UltimateTurnTime) - (SweepCount == _wave ? UltimateTurnTime : 0f);

    // 모두 한꺼번에 내리꽂히는 때
    private float SlamTime => WaveStart(SweepCount) + UltimateStagger + UltimateRiseTime + UltimateHangTime + UltimateSlamTime;

    // 도끼가 맡은 줄(-1 ~ 1). 방향이 바뀔 때마다 좌우가 뒤집혀야 가까운 자리로 돌아 나온다.
    private float Lane(int _index, int _wave)
    {
        float lane = (_index + 0.5f) / axes.Count * 2f - 1f;
        return 1 == _wave % 2 ? -lane : lane;
    }

    private Vector2 LanePosition(Axe _axe, int _wave, float _along)
    {
        Vector2 direction = WaveDirection(_wave);
        return direction * _along + new Vector2(-direction.y, direction.x) * (Lane(_axe.index, _wave) * ultimateExtent);
    }

    private static Vector2 WaveDirection(int _wave) => Direction(-90f + UltimateTurnAngle * _wave);

    // 쓸고 지나간 거리(-범위 ~ 범위). 가운데에서 조금 빠르고 양 끝에서 조금 느리다.
    private float SweepAlong(float _time)
    {
        float u = Mathf.Clamp01(_time / ultimateSweepTime);
        return ultimateExtent * 2f * (u - UltimateSpeedSwing * Mathf.Sin(u * Mathf.PI * 2f) / (Mathf.PI * 2f)) - ultimateExtent;
    }

    private void TickUltimate(float _dt)
    {
        ultimateTime += _dt;
        for (int i = 0; i < axes.Count; i++) MoveUltimate(axes[i], _dt);

        // 맞을 나무는 그 차례가 시작될 때 모은다. 앞 차례는 그 전에 모두 끝난다(UltimateStagger < UltimateTurnTime).
        // 프레임이 길게 끊겨도 앞 차례를 빠뜨리지 않게 남은 나무부터 처리한다.
        ApplyUltimateHits();
        if (false == bRunning) return;
        if (ultimateWave + 1 < SweepCount && WaveStart(ultimateWave + 1) <= ultimateTime) CollectWave(ultimateWave + 1);
        else if (ultimateWave + 1 == SweepCount && SlamTime <= ultimateTime) CollectWave(SweepCount);
        ApplyUltimateHits();
        if (false == bRunning || ultimateWave < SweepCount || ultimateTime < SlamTime + UltimateBuryTime || 0 < ultimateHits.Count) return;

        bUltimate = false;
        for (int i = 0; i < axes.Count; i++)
        {
            Axe axe = axes[i];
            axe.velocity = Vector2.zero;
            axe.cooldown = Range(NGPlusTuning.AxeDanceCooldownMin, NGPlusTuning.AxeDanceCooldownMax);
            EnterRoam(axe, Range(0f, CoastTime));
        }
    }

    private void MoveUltimate(Axe _axe, float _dt)
    {
        Vector2 before = _axe.position;
        float edgeSpeed = UltimateSpeed * (1f - UltimateSpeedSwing);
        float time = ultimateTime - _axe.delay;
        Vector2 position;

        if (time < WaveStart(0))
        {
            // 저마다 있던 자리에서 첫 줄의 출발 자리로
            float duration = UltimateGatherTime + _axe.delay;
            float u = ultimateTime / duration;
            position = Curve(_axe.ultimateFrom, _axe.ultimateFromVelocity, LanePosition(_axe, 0, -ultimateExtent), WaveDirection(0) * edgeSpeed, u, duration);
            _axe.lift = Mathf.Lerp(_axe.approachLift, 0f, Smooth(u));
        }
        else if (time < WaveStart(SweepCount))
        {
            float period = ultimateSweepTime + UltimateTurnTime;
            int wave = Mathf.Min(SweepCount - 1, (int)((time - WaveStart(0)) / period));
            float local = time - WaveStart(0) - wave * period;
            if (local < ultimateSweepTime || SweepCount - 1 == wave)
            {
                position = LanePosition(_axe, wave, SweepAlong(local));
                _axe.lift = 0f;
            }
            else
            {
                // 지나간 기세로 바깥을 돌아 다음 줄의 출발 자리로
                float u = (local - ultimateSweepTime) / UltimateTurnTime;
                position = Curve(LanePosition(_axe, wave, ultimateExtent), WaveDirection(wave) * edgeSpeed,
                    LanePosition(_axe, wave + 1, -ultimateExtent), WaveDirection(wave + 1) * edgeSpeed, u, UltimateTurnTime);
                _axe.lift = Mathf.Sin(u * Mathf.PI) * UltimateTurnLift;
            }
        }
        else
        {
            MoveSlam(_axe, _dt, edgeSpeed);
            return;
        }

        _axe.position = ultimateCenter + FromIso(position);
        Turn(_axe, ToIso(_axe.position - before), _dt * 2f);
    }

    // 떠올라 잠깐 멈췄다가 모두 같은 순간에 내리꽂힌다
    private void MoveSlam(Axe _axe, float _dt, float _edgeSpeed)
    {
        float dive = SlamTime - UltimateSlamTime;
        float start = WaveStart(SweepCount) + _axe.delay;
        if (ultimateTime < dive)
        {
            float duration = dive - UltimateHangTime - start;
            float u = Mathf.Clamp01((ultimateTime - start) / duration);
            Vector2 position = Curve(LanePosition(_axe, SweepCount - 1, ultimateExtent), WaveDirection(SweepCount - 1) * _edgeSpeed, _axe.slamSpot, Vector2.zero, u, duration);
            _axe.position = ultimateCenter + FromIso(position);
            _axe.lift = UltimateRiseLift * (1f - (1f - u) * (1f - u));
            // 가운데를 보며 자세를 잡는다
            Turn(_axe, -_axe.slamSpot, _dt);
            return;
        }

        float fall = Mathf.Clamp01((ultimateTime - dive) / UltimateSlamTime);
        fall = Mathf.Pow(fall, DivePower);
        _axe.position = ultimateCenter + FromIso(_axe.slamSpot);
        _axe.lift = Mathf.Lerp(UltimateRiseLift, ContactLift, fall);
    }

    // 두 자리를 양 끝 속도에 맞춰 잇는 곡선
    private static Vector2 Curve(Vector2 _from, Vector2 _fromVelocity, Vector2 _to, Vector2 _toVelocity, float _u, float _duration)
    {
        float u2 = _u * _u;
        float u3 = u2 * _u;
        return _from * (2f * u3 - 3f * u2 + 1f) + _fromVelocity * ((u3 - 2f * u2 + _u) * _duration)
             + _to * (3f * u2 - 2f * u3) + _toVelocity * ((u3 - u2) * _duration);
    }

    // 이번 차례에 맞을 나무를 모은다. along은 쓸기면 나아가는 방향의 자리, 내리꽂기면 가장 가까운 도끼까지의 거리다.
    private void CollectWave(int _wave)
    {
        ultimateWave = _wave;
        bUltimateSounded = false;
        ultimateHits.Clear();
        if (null == CollisionSystem.Instance) return;

        bool bSlam = SweepCount == _wave;
        Vector2 direction = WaveDirection(_wave);
        CollisionSystem.Instance.GetCollidablesInRadius(ultimateCenter, (ultimateRect.size * 0.5f).magnitude + TreeMaxRadius, treeLayerMask, query);
        for (int i = 0; i < query.Count; i++)
        {
            if (false == (query[i] is TreeObj tree) || false == CanHit(tree)) continue;

            Vector2 position = tree.transform.position;
            Vector2 offset = ToIso(position - ultimateCenter);
            if (3 == tier ? false == ultimateRect.Contains(position) : ultimateExtent < offset.magnitude) continue;

            int nearest = 0;
            float along;
            if (true == bSlam)
            {
                along = float.MaxValue;
                for (int k = 0; k < axes.Count; k++) along = Mathf.Min(along, (axes[k].slamSpot - offset).magnitude);
            }
            else
            {
                // 화면 모서리는 도끼가 멈추는 곳보다 멀 수 있어 끝에서 맞는다
                along = Mathf.Clamp(Vector2.Dot(offset, direction), -ultimateExtent, ultimateExtent);
                float lane = Mathf.Clamp((offset.y * direction.x - offset.x * direction.y) / ultimateExtent, -1f, 1f);
                if (1 == _wave % 2) lane = -lane;
                nearest = Mathf.Clamp((int)((lane + 1f) * 0.5f * axes.Count), 0, axes.Count - 1);
            }
            ultimateHits.Add(new Hit { tree = tree, reuse = tree.ReuseCount, along = along, axe = nearest });
        }
        query.Clear();
    }

    private void ApplyUltimateHits()
    {
        for (int i = ultimateHits.Count - 1; 0 <= i; i--)
        {
            // 벤 나무를 처리하는 도중 던전이 정리되면 목록이 비워진다
            if (ultimateHits.Count <= i) continue;

            Hit hit = ultimateHits[i];
            float passed = SweepCount == ultimateWave
                ? UltimateSlamFront * (ultimateTime - SlamTime)
                : SweepAlong(ultimateTime - axes[hit.axe].delay - WaveStart(ultimateWave));
            if (passed < hit.along) continue;

            int last = ultimateHits.Count - 1;
            ultimateHits[i] = ultimateHits[last];
            ultimateHits.RemoveAt(last);
            // 한 차례에 타격음은 한 번만 낸다
            Damage(hit, false == bUltimateSounded);
            bUltimateSounded = true;
        }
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

    private void Draw(Axe _axe)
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
        if (frame == _axe.frame) return;

        _axe.frame = frame;
        _axe.renderer.sprite = frames[frame];
        if (null != _axe.shadow) _axe.shadow.sprite = shadowFrames[frame];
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
