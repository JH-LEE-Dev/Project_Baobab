using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 새 게임+ "벌목 로봇+" 관통 투사체와 "감전 파동".
///
/// [규칙] (기획 시트 ★ NewGame+)
/// - 드론이 주 타겟을 향해 쏜 투사체는 화면 끝까지 곧게 날아가며 경로의 나무를 모두 꿰뚫는다(관통 100%).
///   화면 끝은 해상도와 무관한 기준 화면(1920×1080) 끝이다(GetScreenExitDistance).
///   감지 범위(주 타겟 고르기)는 일반 드론과 같다. 피해는 드론 피해 x 이번 발사 치명타 배율.
/// - 감전 파동(특성): 투사체에 맞은 나무 둘레 바닥에 타원 파동이 터져, 반지름 안 나무에 드론 피해를 준다.
///   한 발에 나무당 한 번만 맞는다: 투사체(관통)에 맞는 나무는 파동에서 빠지고, 여러 파동에 걸린 나무도 한 번만 맞는다. 반지름 = NGPlusTuning.RobotPulseIsoRadius x 범위 특성 배율(과열이면 x (1 + 과열 x 0.01)).
/// - 과열 드론이면 투사체·파동 모두 화상을 건다(일반 드론과 같은 화상).
///
/// [포탄] 투사체는 이어진 광선이 아니라 날아가는 포탄 한 발이다(NGPlusRobotShell 재질). 포구 화염 → 탄과 불꼬리 → 뒤에 남아 흩어지는 연기.
/// 나무를 꿰뚫을 때마다 섬광·충격 고리·뚫고 나가는 불길(NGPlusRobotShellImpact 재질)이 터지고, 불똥과 나뭇조각(NGPlusRobotShellDebris 파티클)이
/// 진행 방향으로 튀어 땅에 떨어진다. 감전 파동에만 맞은 나무에서는 밑동에서 조각 몇 개만 튄다.
/// 이 시스템이 때린 나무는 본편 톱질용 밑동 이펙트(고리·흰 별)를 내지 않고(HidesHitVfx), 1스테이지 나무가 쓰러지면
/// 밑동의 흰 원·고리 대신 도트 연기 먼지(NGPlusRobotShellDust 재질)가 인다(TryReplaceStumpVfx).
///
/// [포구] 본편 레이저용 충전 소용돌이 대신 NGPlusRobotMuzzle이 장전·발사 뒤 식는 포구를 그린다(DriveMuzzle).
///
/// [땅] 포탄 바로 아래 땅(경로 평균 높이만큼 아래)을 바닥 층에서 밝힌다(NGPlusRobotShellGround 재질). 양옆으로 갈라지는 먼지 물결, 포구 아래 먼지 고리.
/// 나무 밑에 깔려 포탄이 떠 있는 높이가 보인다.
///
/// [그림자] 포탄 아래 땅에 탄 모양으로 길게 빠지는 그림자(NGPlusRobotShellShadow 재질)가 진다. 높이는 총구 높이(드론 그림자 위)에서
/// 주 타겟 윗점 높이(밑동 위)로 겨눈 거리 비율만큼 바뀌고, 그 뒤로는 윗점 높이로 곧게 난다. 드론 그림자가 보일 때만 그 정렬 층에 그린다.
///
/// [성능] 맞을 나무 목록은 발사 순간 한 번만 만든다(선분이 지나가는 충돌 칸만 훑음). 투사체가 날아가는 동안에는 지나간 나무만 차례로 친다.
/// 발사·연출 오브젝트는 풀로 돌려 써서 매 프레임 할당이 없고, 연출은 이 한 곳의 Update가 전부 돌린다.
/// 연출 재질은 렌더러 색으로 진행 값을 받아 SRP Batcher 묶음을 깨지 않는다. 일반 모드에서는 만들어지지 않는다.
/// </summary>
public class RobotPierceSystem : MonoBehaviour
{
    public struct ShotParams
    {
        public float damage;        // 드론 피해 x 치명타 배율(이미 곱한 값)
        public float damageMul;     // 이번 발사 치명타 배율(마무리 벌목용)
        public bool bCritical;
        public float finalAttackHealthRatio;
        public bool bOverheat;
        public float burnRatio;
        public int burnTickCount;
        public float burnTickInterval;
        public bool bPulse;
        public float pulseIsoRadius;
        public int treeLayerMask;
    }

    private struct HitEntry
    {
        public TreeObj tree;
        public int reuseCount;
        public float along;      // 발사 지점에서 이 나무까지 투사체 진행 거리
        public Vector2 basePos;  // 감전 파동 중심(나무 밑동)
    }

    private sealed class Shot
    {
        public Drone drone;
        public Vector2 origin;
        public Vector2 dir;
        public float length;
        public float head;
        public float fade;
        public bool bArrived;
        public int nextHit;
        public float seed;
        public ShotParams p;
        public SpriteRenderer shell;
        public SpriteRenderer ground;   // 아래 땅의 빛과 먼지(재질이 없으면 null)
        // 포탄 그림자(그림자 재질이 없거나 드론 그림자가 안 보이면 null)
        public SpriteRenderer shadow;
        public float launchAltitude;    // 총구의 땅 위 높이(월드)
        public float aimAltitude;       // 주 타겟 윗점의 땅 위 높이(월드)
        public float aimAlong;          // 발사 지점에서 주 타겟 윗점까지 진행 거리
        public readonly List<HitEntry> hits = new List<HitEntry>(16);
        public readonly HashSet<TreeObj> pulseHit = new HashSet<TreeObj>();
    }

    private struct PulseFx
    {
        public SpriteRenderer renderer;
        public float startTime;
        public float seed;
    }

    private struct ImpactFx
    {
        public SpriteRenderer renderer;
        public float startTime;
        public float seed;
    }

    private const float ShellWidth = 4.6f;          // 포탄 그림 폭(월드) - 옆으로 새는 포구 화염과 연기까지 덮는다
    private const float ShellPad = 2f;              // 포탄 쿼드를 양 끝에서 더 늘리는 길이(월드, 셰이더 _PadPx = 이 값 x 32)
    private const float ShellGroundPad = 3f;        // 땅 쿼드는 포구 먼지 고리(반지름 약 86픽셀)가 잘리지 않게 더 늘린다(땅 셰이더 _PadPx = 이 값 x 32)
    private const float ShellFadeDuration = 0.6f;   // 화면 끝에 닿은 뒤 연기가 다 흩어지는 시간(셰이더 _FadeTime과 같게)
    private const float ShellGroundWidth = 5.4f;    // 땅 쿼드 폭(월드) - 포구 먼지 고리를 덮는다
    private const float ImpactLength = 4.4f;        // 관통 그림 크기(월드, 진행 방향 x 옆)
    private const float ImpactWidth = 3f;
    private const float ImpactPivotU = 0.3f;        // 뚫린 자리가 관통 그림 길이에서 놓이는 비율(셰이더 _PivotU와 같게)
    private const float ImpactDuration = 0.42f;     // 셰이더 _Duration과 같게
    private const float DustSize = 3f;              // 쓰러진 나무 밑동 먼지 크기(월드)
    private const int MaxImpactFx = 48;             // 넘치면 연출만 건너뛴다(피해는 그대로)
    private const int GroundSortingOrder = -1;      // 바닥 층에서 감전 파동 밑
    private const int ShellSortingOrder = 30000;    // FlyingItem 층 맨 위(나무 위로 날아간다)
    private const int DebrisSortingOrder = 30002;   // 불똥·나뭇조각은 맨 위(연기에 덮여 흐려지지 않게)
    private const int DustSortingOrder = 29999;     // 밑동 먼지는 포탄 밑
    private const int ImpactSortingOrder = 30001;   // 뚫리는 섬광·연기는 포탄 위
    private const float TreeTopFallback = 0.75f;    // 나무 윗점(topRoot)이 없을 때 밑동에서 위로
    private const float KnockHeight = 0.25f;        // 감전 파동에만 맞은 나무에서 조각이 튀는 높이(밑동 위)
    private const float TreeQueryHeight = 1.25f;    // 후보 찾기 여유: 윗점(밑동 위 0.75)까지 닿는 나무가 빠지지 않게 나무 높이 + 여유
    private const float PulseDuration = 0.36f;      // 셰이더 _Duration과 같게
    private const float PulseQuadPad = 1.25f;       // 셰이더 _QuadPad와 같게(쿼드 가로 = 반지름 x 2 x 값)
    private const float PulseQuadExtraHeight = 0.6f; // 위로 튀는 불꽃·방전 기둥 여유(월드)
    private const float PixelsPerUnit = 32f;
    private const int MaxPulseFx = 48;              // 넘치면 연출만 건너뛴다(피해는 그대로)
    private const float MinPulseSoundInterval = 0.05f;
    private const float PulseSoundVolume = 0.45f;
    private const float ShellShadowLength = 2.6f;   // 포탄 그림자 길이(월드, 탄 앞 끝 → 가늘게 빠지는 꼬리 끝)
    private const float ShellShadowWidth = 0.75f;   // 포탄 그림자 쿼드 폭(월드) - 셰이더 _HalfWidth(세로로 날 때 한쪽 9픽셀)를 덮는다
    private const string ShellSortingLayer = "FlyingItem";
    private const string DungeonSceneName = "DungeonScene";
    private const string PulseSortingLayer = "ShockWave"; // 충격파와 같은 바닥 층(나무 밑)

    private static RobotPierceSystem instance;

    private NGPlusVfxSet vfx;
    private int shellLayerId;
    private int pulseLayerId;
    private readonly List<Shot> shots = new List<Shot>(8);
    private readonly Stack<Shot> freeShots = new Stack<Shot>(8);
    private readonly Stack<SpriteRenderer> freeShells = new Stack<SpriteRenderer>(8);
    private readonly Stack<SpriteRenderer> freeGrounds = new Stack<SpriteRenderer>(8);
    private readonly Stack<SpriteRenderer> freeShellShadows = new Stack<SpriteRenderer>(8);
    private NGPlusRobotShellDebris debris;
    private NGPlusRobotShellDebris debrisOverheat;
    private NGPlusRobotMuzzle muzzle;
    private int stageIndex;                        // 이번 숲(0 ~ 3). 나뭇조각 색을 고른다
    private TreeVisualComponent strikingVisual;    // 지금 때리는 나무(때리는 동안만)
    private bool bStrikingOverheat;
    private Material groundMaterial;                // 이번 숲의 땅 연출 재질(Prepare). 없으면 땅 연출 없이 그린다
    private readonly List<ImpactFx> impacts = new List<ImpactFx>(16);
    private readonly Stack<SpriteRenderer> freeImpacts = new Stack<SpriteRenderer>(16);
    private readonly List<PulseFx> pulses = new List<PulseFx>(16);
    private readonly Stack<SpriteRenderer> freePulses = new Stack<SpriteRenderer>(16);
    private readonly List<IStaticCollidable> query = new List<IStaticCollidable>(64);
    private uint rng = 0x6C8E9CF5u;
    private float lastPulseSoundTime = float.NegativeInfinity;

    public static RobotPierceSystem GetOrCreate(NGPlusVfxSet _vfx)
    {
        if (null != instance) return instance;

        GameObject go = new GameObject("[NGPlus] RobotPierce");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<RobotPierceSystem>();
        instance.vfx = _vfx;
        instance.muzzle = new NGPlusRobotMuzzle(_vfx, go.transform);
        instance.shellLayerId = SortingLayer.NameToID(ShellSortingLayer);
        instance.pulseLayerId = SortingLayer.NameToID(PulseSortingLayer);
        return instance;
    }

    /// <summary>숲에 들어갈 때 부른다(새 게임+에서만). 땅 밝기가 스테이지마다 달라 땅 연출 재질을 이번 숲 것으로 고른다.</summary>
    public static void Prepare(NGPlusVfxSet _vfx, MapType _mapType)
    {
        if (null == _vfx) return;
        int index = MapType.FluffySporeForest == _mapType ? 1 : MapType.StarrootForest == _mapType ? 2 : MapType.MagmaForest == _mapType ? 3 : 0;
        Material[] materials = _vfx.shellGroundMaterials;
        RobotPierceSystem system = GetOrCreate(_vfx);
        system.groundMaterial = null != materials && index < materials.Length ? materials[index] : null;
        system.stageIndex = index;
        if (null != system.debris) system.debris.SetStage(index);
        if (null != system.debrisOverheat) system.debrisOverheat.SetStage(index);
    }

    /// <summary>지금 이 시스템이 때리는 나무면 본편 밑동 피격 이펙트(고리·흰 별)를 내지 않는다.</summary>
    public static bool HidesHitVfx(TreeVisualComponent _visual)
    {
        return null != instance && null != _visual && _visual == instance.strikingVisual;
    }

    /// <summary>
    /// 지금 이 시스템이 때려 쓰러지는 나무(_stump = 밑동 자리)면 본편 밑동 쓰러짐 이펙트 대신 먼지를 내고 true를 돌려준다.
    /// 같은 순간 이어서 쓰러지는 다른 나무는 해당하지 않는다.
    /// </summary>
    public static bool TryReplaceStumpVfx(Vector3 _stump)
    {
        if (null == instance || null == instance.strikingVisual || null == instance.vfx.shellDustMaterial) return false;
        if (instance.strikingVisual.GetBottomRootPosition() != _stump) return false;
        instance.SpawnDust(_stump, instance.bStrikingOverheat);
        return true;
    }

    /// <summary>벌목 로봇+ 드론이 매 프레임 부른다. 포구 연출을 드론에 맞춘다(NGPlusRobotMuzzle.Drive).</summary>
    public static void DriveMuzzle(Drone _drone, CustomSortable _sortable, Vector3 _muzzle, int _dirIndex, bool _bCharging, float _timeUntilImpact, bool _bBlue)
    {
        if (null != instance) instance.muzzle.Drive(_drone, _sortable, _muzzle, _dirIndex, _bCharging, _timeUntilImpact, _bBlue);
    }

    private float NextRandom01()
    {
        rng ^= rng << 13;
        rng ^= rng >> 17;
        rng ^= rng << 5;
        return (rng & 0xFFFFFF) / 16777216f;
    }

    /// <summary>드론이 발사하는 순간 부른다. _muzzle에서 _aimPoint(주 타겟 윗점) 방향으로 화면 끝까지 쏜다.</summary>
    public void Fire(Drone _drone, ITreeObj _primary, Vector3 _muzzle, Vector3 _aimPoint, in ShotParams _p)
    {
        CollisionSystem collision = CollisionSystem.Instance;
        if (null == collision) return;

        Vector2 origin = _muzzle;
        Vector2 toAim = (Vector2)_aimPoint - origin;
        float aimDist = toAim.magnitude;
        Vector2 dir = aimDist > 0.0001f ? toAim / aimDist : Vector2.right;

        float length = GetScreenExitDistance(origin, dir);
        length = Mathf.Max(length, aimDist + 0.5f);
        Vector2 end = origin + dir * length;

        Shot shot = freeShots.Count > 0 ? freeShots.Pop() : new Shot();
        shot.drone = _drone;
        shot.origin = origin;
        shot.dir = dir;
        shot.length = length;
        shot.head = 0f;
        shot.fade = 0f;
        shot.bArrived = false;
        shot.nextHit = 0;
        shot.seed = NextRandom01();
        shot.p = _p;
        shot.hits.Clear();
        shot.pulseHit.Clear();

        CollectHits(collision, shot, end, _primary as TreeObj);
        SetAltitudes(shot, _drone, _primary as TreeObj, _aimPoint, aimDist);
        shot.shell = SpawnShell(shot);
        shot.ground = SpawnGround(shot);
        shot.shadow = SpawnShellShadow(shot, _drone);
        NGPlusRobotShellDebris fx = GetDebris(_p.bOverheat);
        if (null != fx) fx.EmitMuzzle(shot.origin, shot.dir, shot.launchAltitude);
        muzzle.Fired(_drone);
        shots.Add(shot);
    }

    // 투사체 선분과 나무(밑동 → 윗점 선분) 사이 거리가 반폭 이하면 맞는다. 진행 거리 순으로 정렬해 둔다.
    private void CollectHits(CollisionSystem _collision, Shot _shot, Vector2 _end, TreeObj _primary)
    {
        float halfWidth = NGPlusTuning.RobotBoltHalfWidth;
        _collision.GetCollidablesNearSegment(_shot.origin, _end, halfWidth + TreeQueryHeight, 0.75f, _shot.p.treeLayerMask, query);

        bool bPrimaryFound = false;
        for (int i = 0; i < query.Count; i++)
        {
            if (!(query[i] is TreeObj tree)) continue;
            if (!tree.bCanApplyDamage || tree.IsPooled || tree.bDead) continue;

            if (!tree.gameObject.activeInHierarchy) continue;

            // 밑동(Bottom)과 윗점(Top) 둘 중 하나만 닿아도 맞는다. 둘 사이 줄기를 지나가도 맞는다
            // (밑동·윗점 간격 0.75가 반폭 x 2보다 커서, 점 두 개만 보면 줄기 한가운데를 가로지르는 발이 빠진다).
            // 윗점은 추정하지 않고 실제 topRoot를 읽는다(나무마다 키가 달라도 윗점에 닿으면 맞게).
            Vector2 basePos = tree.Position + tree.Offset;
            Vector3 top = null != tree.treeVisualComponent ? tree.treeVisualComponent.GetTopRootPosition() : (Vector3)(basePos + new Vector2(0f, TreeTopFallback));
            bool bPrimary = tree == _primary;
            if (!bPrimary && !IsTreeTouched(_shot.origin, _end, basePos, top, halfWidth)) continue;

            if (bPrimary) bPrimaryFound = true;
            AddHit(_shot, tree, basePos, top);
        }
        query.Clear();

        // 주 타겟은 투사체가 겨눈 나무라 판정 오차와 무관하게 늘 맞는다.
        if (!bPrimaryFound && null != _primary && _primary.bCanApplyDamage && !_primary.IsPooled && !_primary.bDead)
        {
            Vector2 basePos = _primary.Position + _primary.Offset;
            Vector3 top = null != _primary.treeVisualComponent ? _primary.treeVisualComponent.GetTopRootPosition() : (Vector3)(basePos + new Vector2(0f, TreeTopFallback));
            AddHit(_shot, _primary, basePos, top);
        }
    }

    private static void AddHit(Shot _shot, TreeObj _tree, Vector2 _basePos, Vector3 _top)
    {
        Vector2 mid = (_basePos + (Vector2)_top) * 0.5f;
        // 선분 끝 근처에서 윗점·밑동만 닿은 나무는 중간점이 끝보다 멀 수 있다. 머리는 length에서 멈추므로 잘라 두어야 도착할 때 맞는다.
        float along = Mathf.Clamp(Vector2.Dot(mid - _shot.origin, _shot.dir), 0f, _shot.length);
        HitEntry e = new HitEntry { tree = _tree, reuseCount = _tree.ReuseCount, along = along, basePos = _basePos };
        // 관통에 맞을 나무는 이 발의 감전 파동에서 뺀다(한 발에 나무당 한 번). 안 그러면 선 위에 붙어 선 나무는 관통 + 이웃 파동으로 두 번 맞는다.
        _shot.pulseHit.Add(_tree);

        // 삽입 정렬(한 발에 맞는 나무는 많아야 수십 그루).
        List<HitEntry> hits = _shot.hits;
        hits.Add(e);
        int k = hits.Count - 1;
        while (k > 0 && hits[k - 1].along > along)
        {
            hits[k] = hits[k - 1];
            k--;
        }
        hits[k] = e;
    }

    private void OnEnable()
    {
        UnityEngine.SceneManagement.SceneManager.activeSceneChanged += OnActiveSceneChanged;
    }

    private void OnDisable()
    {
        UnityEngine.SceneManagement.SceneManager.activeSceneChanged -= OnActiveSceneChanged;
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private void OnActiveSceneChanged(Scene _from, Scene _to)
    {
        for (int i = shots.Count - 1; i >= 0; i--) ReleaseShot(i);
        for (int i = pulses.Count - 1; i >= 0; i--) ReleasePulse(i);
        for (int i = impacts.Count - 1; i >= 0; i--) ReleaseImpact(i);
        muzzle.Clear();
        if (null != debris) debris.Clear();
        if (null != debrisOverheat) debrisOverheat.Clear();
        if (DungeonSceneName != _to.name) groundMaterial = null; // 숲을 떠나면 초기 값으로(숲에서 숲으로 바로 가면 Prepare가 다시 정한다)
    }

    private void Update()
    {
        float dt = Time.deltaTime;

        if (shots.Count > 0)
        {
            TreeTileWriteBatch.Begin();
            try
            {
                using var _playerAttackScope = PlayerAttackDamageScope.Enter();
                for (int i = shots.Count - 1; i >= 0; i--)
                {
                    Shot shot = shots[i];
                    if (!shot.bArrived)
                    {
                        shot.head += NGPlusTuning.RobotBoltSpeed * dt;
                        if (shot.head >= shot.length)
                        {
                            shot.head = shot.length;
                            shot.bArrived = true;
                        }
                    }
                    else
                    {
                        shot.fade += dt / ShellFadeDuration;
                    }

                    while (shot.nextHit < shot.hits.Count && shot.hits[shot.nextHit].along <= shot.head)
                    {
                        ApplyHit(shot, shot.hits[shot.nextHit]);
                        shot.nextHit++;
                    }

                    if (shot.fade >= 1f)
                    {
                        ReleaseShot(i);
                        continue;
                    }

                    Color progress = new Color(shot.head / shot.length, Mathf.Clamp01(shot.fade), shot.seed, 1f);
                    if (null != shot.shell) shot.shell.color = progress;
                    if (null != shot.ground) shot.ground.color = progress;
                    if (null != shot.shadow) UpdateShellShadow(shot);
                }
            }
            finally
            {
                TreeTileWriteBatch.End();
            }
        }

        UpdatePulses();
        UpdateImpacts();
        muzzle.Tick();
    }

    private void ApplyHit(Shot _shot, HitEntry _e)
    {
        TreeObj tree = _e.tree;
        // 날아오는 사이 쓰러졌거나(파동 등) 풀로 돌아가 다른 자리에 다시 나온 나무는 치지 않는다.
        if (null == tree || tree.IsPooled || tree.bDead || tree.ReuseCount != _e.reuseCount || !tree.bCanApplyDamage) return;

        DamageTree(tree, _shot.p);

        Vector2 piercePos = _shot.origin + _shot.dir * _e.along;
        SpawnImpact(piercePos, _shot.dir, _shot.p.bOverheat);
        NGPlusRobotShellDebris fx = GetDebris(_shot.p.bOverheat);
        if (null != fx) fx.EmitPierce(piercePos, _shot.dir, GetAltitude(_shot, _e.along));

        if (_shot.p.bPulse) Pulse(_shot, tree, _e.basePos);
    }

    private void DamageTree(TreeObj _tree, in ShotParams _p)
    {
        float damage = FinalAttackRule.ApplyToSkillDamage(_tree, _p.damage, _p.finalAttackHealthRatio, _p.damageMul);
        strikingVisual = _tree.treeVisualComponent;
        bStrikingOverheat = _p.bOverheat;
        try
        {
            _tree.TakeNGPlusSplashDamage(damage, _p.bCritical);
        }
        finally
        {
            strikingVisual = null;
        }
        if (_p.bOverheat)
        {
            _tree.ApplyOverheatBurn(_p.burnRatio, _p.burnTickCount, _p.burnTickInterval, false);
        }
    }

    private void Pulse(Shot _shot, TreeObj _center, Vector2 _centerPos)
    {
        float radius = _shot.p.pulseIsoRadius;
        if (radius <= 0f) return;

        SpawnPulse(_centerPos, radius, _shot.p.bOverheat);

        float now = Time.time;
        if (now - lastPulseSoundTime >= MinPulseSoundInterval)
        {
            lastPulseSoundTime = now;
            Sound.Play(SoundID.SFXVoltageImpact, _centerPos, PulseSoundVolume);
        }

        CollisionSystem collision = CollisionSystem.Instance;
        if (null == collision) return;

        float radiusSq = radius * radius;
        collision.GetCollidablesInRadius(_centerPos, radius, _shot.p.treeLayerMask, query);
        for (int i = 0; i < query.Count; i++)
        {
            if (!(query[i] is TreeObj tree) || tree == _center) continue;
            if (!tree.bCanApplyDamage || tree.IsPooled || tree.bDead) continue;

            Vector2 tp = tree.Position + tree.Offset;
            float dx = tp.x - _centerPos.x;
            float dy = (tp.y - _centerPos.y) * 2f;
            if (dx * dx + dy * dy > radiusSq) continue;
            if (!tree.gameObject.activeInHierarchy) continue;
            if (!_shot.pulseHit.Add(tree)) continue; // 이 발에서 이미 파동에 맞았다

            DamageTree(tree, _shot.p);

            NGPlusRobotShellDebris fx = GetDebris(_shot.p.bOverheat);
            Vector2 away = tp - _centerPos;
            if (null != fx) fx.EmitKnock(tp + new Vector2(0f, KnockHeight), away.sqrMagnitude > 0.0001f ? away.normalized : _shot.dir, KnockHeight);
        }
        query.Clear();
    }

    // ── 연출 ──

    // 발사 지점에서 화면 끝까지의 거리(+여유). 사거리이자 판정 길이다(맞을 나무 목록·감전 파동 자리가 여기서 정해진다).
    // "화면"은 실제 카메라 시야가 아니라 카메라 중심에 놓은 기준 화면(1920×1080 = 640×360) 직사각형이다.
    // 실제 시야는 세로가 해상도마다 350~450, 4:3·5:4는 가로도 좁아서, 그대로 쓰면 해상도에 따라 사거리가 달라졌다
    // (스팀덱 1280×800 세로 +11%, 1600×900 세로 +25%, 1280×1024 가로 -33%). 그림도 같은 길이를 써서 보이는 것과 맞는 것이 같다.
    private static float GetScreenExitDistance(Vector2 _origin, Vector2 _dir)
    {
        Camera cam = null != CameraFinder.Instance ? CameraFinder.Instance.PPMainCamera : null;
        if (null == cam || !cam.orthographic) return 0f;

        Vector2 refHalf = CameraBoundsUtil.GetReferenceViewHalfExtents();
        float halfH = refHalf.y;
        float halfW = refHalf.x;
        Vector2 c = cam.transform.position;
        float tx = float.PositiveInfinity;
        float ty = float.PositiveInfinity;
        if (_dir.x > 0.0001f) tx = (c.x + halfW - _origin.x) / _dir.x;
        else if (_dir.x < -0.0001f) tx = (c.x - halfW - _origin.x) / _dir.x;
        if (_dir.y > 0.0001f) ty = (c.y + halfH - _origin.y) / _dir.y;
        else if (_dir.y < -0.0001f) ty = (c.y - halfH - _origin.y) / _dir.y;
        float t = Mathf.Min(tx, ty);
        if (float.IsInfinity(t) || t < 0f) return 0f;
        return t + NGPlusTuning.RobotBoltEdgePadding;
    }

    private SpriteRenderer SpawnShell(Shot _shot)
    {
        if (null == vfx || null == vfx.quadSprite || null == vfx.shellMaterial) return null;

        SpriteRenderer sr = freeShells.Count > 0 ? freeShells.Pop() : CreateRenderer("Shell", shellLayerId);
        Material mat = _shot.p.bOverheat && null != vfx.shellOverheatMaterial ? vfx.shellOverheatMaterial : vfx.shellMaterial;
        PlaceAlongShot(sr, mat, ShellSortingOrder, _shot, 0f, ShellWidth, ShellPad);
        return sr;
    }

    // 포탄 바로 아래 땅의 빛과 먼지. 포탄과 방향·길이가 같은 쿼드를 평균 높이만큼 내려 깐다.
    private SpriteRenderer SpawnGround(Shot _shot)
    {
        if (null == vfx || null == vfx.quadSprite || null == groundMaterial) return null;

        SpriteRenderer sr = freeGrounds.Count > 0 ? freeGrounds.Pop() : CreateRenderer("ShellGround", pulseLayerId);
        PlaceAlongShot(sr, groundMaterial, GroundSortingOrder, _shot, GetMeanAltitude(_shot), ShellGroundWidth, ShellGroundPad);
        return sr;
    }

    // 총구 → 화면 끝을 덮는 쿼드를 놓는다. 양 끝은 _pad만큼 더 늘린다.
    private void PlaceAlongShot(SpriteRenderer _sr, Material _material, int _sortingOrder, Shot _shot, float _drop, float _width, float _pad)
    {
        if (_sr.sharedMaterial != _material) _sr.sharedMaterial = _material;
        _sr.sprite = vfx.quadSprite;
        _sr.sortingOrder = _sortingOrder;

        Vector2 size = vfx.quadSprite.bounds.size;
        Vector2 mid = _shot.origin + _shot.dir * (_shot.length * 0.5f);
        Transform tr = _sr.transform;
        tr.position = new Vector3(mid.x, mid.y - _drop, 0f);
        tr.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(_shot.dir.y, _shot.dir.x) * Mathf.Rad2Deg);
        tr.localScale = new Vector3((_shot.length + _pad * 2f) / Mathf.Max(size.x, 0.0001f), _width / Mathf.Max(size.y, 0.0001f), 1f);
        _sr.color = new Color(0f, 0f, _shot.seed, 1f);
        _sr.enabled = true;
    }

    // 투사체의 땅 위 높이: 총구(드론 그림자 위) → 주 타겟 윗점(밑동 위). 포탄 그림자와 땅 연출이 같이 쓴다.
    private static void SetAltitudes(Shot _shot, Drone _drone, TreeObj _primary, Vector3 _aimPoint, float _aimDist)
    {
        SpriteRenderer droneShadow = null != _drone ? _drone.ShadowRenderer : null;
        _shot.launchAltitude = null != droneShadow ? Mathf.Max(_shot.origin.y - droneShadow.transform.position.y, 0f) : TreeTopFallback;
        _shot.aimAltitude = null != _primary ? Mathf.Max(_aimPoint.y - (_primary.Position.y + _primary.Offset.y), 0f) : _shot.launchAltitude;
        _shot.aimAlong = Mathf.Max(_aimDist, 0.0001f);
    }

    // 진행 거리 _along에서 투사체의 땅 위 높이.
    private static float GetAltitude(Shot _shot, float _along)
    {
        return Mathf.LerpUnclamped(_shot.launchAltitude, _shot.aimAltitude, Mathf.Min(_along / _shot.aimAlong, 1f));
    }

    // 이 발의 경로 전체에서 평균 낸 땅 위 높이.
    private static float GetMeanAltitude(Shot _shot)
    {
        float climb = Mathf.Clamp01(_shot.aimAlong / Mathf.Max(_shot.length, 0.0001f)) * 0.5f;
        return Mathf.Lerp(_shot.aimAltitude, _shot.launchAltitude, climb);
    }

    // 불똥·나뭇조각 파티클. 색(평소·과열)마다 하나를 만들어 모든 발이 같이 쓴다.
    private NGPlusRobotShellDebris GetDebris(bool _bOverheat)
    {
        if (null == vfx || null == vfx.shellDebrisPrefab) return null;
        bool bHot = _bOverheat && null != vfx.shellSparkOverheatMaterial && null != vfx.shellChipOverheatMaterial;
        NGPlusRobotShellDebris fx = bHot ? debrisOverheat : debris;
        if (null != fx) return fx;

        Material spark = bHot ? vfx.shellSparkOverheatMaterial : vfx.shellSparkMaterial;
        Material chip = bHot ? vfx.shellChipOverheatMaterial : vfx.shellChipMaterial;
        Material ember = bHot && null != vfx.shellEmberOverheatMaterial ? vfx.shellEmberOverheatMaterial : vfx.shellEmberMaterial;
        if (null == spark || null == chip || null == ember) return null;
        fx = Instantiate(vfx.shellDebrisPrefab, transform);
        fx.Setup(spark, chip, ember, shellLayerId, DebrisSortingOrder);
        fx.SetStage(stageIndex);
        if (bHot) debrisOverheat = fx;
        else debris = fx;
        return fx;
    }

    // 나무를 꿰뚫는 순간의 섬광·충격 고리·불길. _pos = 뚫린 자리.
    private void SpawnImpact(Vector2 _pos, Vector2 _dir, bool _bOverheat)
    {
        if (impacts.Count >= MaxImpactFx || null == vfx || null == vfx.quadSprite || null == vfx.shellImpactMaterial) return;

        SpriteRenderer sr = freeImpacts.Count > 0 ? freeImpacts.Pop() : CreateRenderer("ShellImpact", shellLayerId);
        Material mat = _bOverheat && null != vfx.shellImpactOverheatMaterial ? vfx.shellImpactOverheatMaterial : vfx.shellImpactMaterial;
        if (sr.sharedMaterial != mat) sr.sharedMaterial = mat;
        sr.sprite = vfx.quadSprite;
        sr.sortingOrder = ImpactSortingOrder;

        Vector2 size = vfx.quadSprite.bounds.size;
        Vector2 mid = _pos + _dir * ((0.5f - ImpactPivotU) * ImpactLength);
        Transform tr = sr.transform;
        tr.position = new Vector3(mid.x, mid.y, 0f);
        tr.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(_dir.y, _dir.x) * Mathf.Rad2Deg);
        tr.localScale = new Vector3(ImpactLength / Mathf.Max(size.x, 0.0001f), ImpactWidth / Mathf.Max(size.y, 0.0001f), 1f);
        float seed = NextRandom01();
        sr.color = new Color(0f, seed, 0f, 1f);
        sr.enabled = true;

        impacts.Add(new ImpactFx { renderer = sr, startTime = Time.time, seed = seed });
    }

    // 쓰러진 나무 밑동의 먼지. 관통 그림과 수명·진행 값이 같아 같은 목록에서 돌린다.
    private void SpawnDust(Vector2 _pos, bool _bOverheat)
    {
        if (impacts.Count >= MaxImpactFx || null == vfx.quadSprite) return;

        SpriteRenderer sr = freeImpacts.Count > 0 ? freeImpacts.Pop() : CreateRenderer("ShellImpact", shellLayerId);
        Material mat = _bOverheat && null != vfx.shellDustOverheatMaterial ? vfx.shellDustOverheatMaterial : vfx.shellDustMaterial;
        if (sr.sharedMaterial != mat) sr.sharedMaterial = mat;
        sr.sprite = vfx.quadSprite;
        sr.sortingOrder = DustSortingOrder;

        Vector2 size = vfx.quadSprite.bounds.size;
        Transform tr = sr.transform;
        tr.position = new Vector3(Mathf.Round(_pos.x * PixelsPerUnit) / PixelsPerUnit, Mathf.Round(_pos.y * PixelsPerUnit) / PixelsPerUnit, 0f);
        tr.rotation = Quaternion.identity;
        tr.localScale = new Vector3(DustSize / Mathf.Max(size.x, 0.0001f), DustSize / Mathf.Max(size.y, 0.0001f), 1f);
        float seed = NextRandom01();
        sr.color = new Color(0f, seed, 0f, 1f);
        sr.enabled = true;

        impacts.Add(new ImpactFx { renderer = sr, startTime = Time.time, seed = seed });
    }

    private void UpdateImpacts()
    {
        if (0 == impacts.Count) return;
        float now = Time.time;
        for (int i = impacts.Count - 1; i >= 0; i--)
        {
            ImpactFx fx = impacts[i];
            float prog = (now - fx.startTime) / ImpactDuration;
            if (prog >= 1f)
            {
                ReleaseImpact(i);
                continue;
            }
            fx.renderer.color = new Color(prog, fx.seed, 0f, 1f);
        }
    }

    // 드론 그림자가 보일 때만 포탄 그림자를 낸다.
    private SpriteRenderer SpawnShellShadow(Shot _shot, Drone _drone)
    {
        if (null == vfx || null == vfx.quadSprite || null == vfx.shellShadowMaterial || null == _drone) return null;
        SpriteRenderer droneShadow = _drone.ShadowRenderer;
        if (null == droneShadow || !droneShadow.enabled || !droneShadow.gameObject.activeInHierarchy) return null;

        SpriteRenderer sr = freeShellShadows.Count > 0 ? freeShellShadows.Pop() : CreateShellShadow(droneShadow.sortingLayerID);
        if (sr.sortingLayerID != droneShadow.sortingLayerID) sr.sortingLayerID = droneShadow.sortingLayerID;
        if (sr.sortingOrder != droneShadow.sortingOrder) sr.sortingOrder = droneShadow.sortingOrder;

        _shot.shadow = sr;
        UpdateShellShadow(_shot);
        sr.enabled = true;
        return sr;
    }

    private SpriteRenderer CreateShellShadow(int _layerId)
    {
        SpriteRenderer sr = CreateRenderer("ShellShadow", _layerId);
        sr.sprite = vfx.quadSprite;
        sr.sharedMaterial = vfx.shellShadowMaterial;
        return sr;
    }

    // 포탄 바로 아래 땅에 그림자를 둔다. 탄이 화면 끝을 지난 뒤에도 꼬리가 다 빠져나갈 때까지 같은 속도로 흘려보낸다.
    private void UpdateShellShadow(Shot _shot)
    {
        SpriteRenderer sr = _shot.shadow;
        float front = _shot.head;
        if (_shot.bArrived) front += _shot.fade * ShellFadeDuration * NGPlusTuning.RobotBoltSpeed;
        float back = Mathf.Max(front - ShellShadowLength, 0f);
        if (back >= _shot.length)
        {
            if (sr.enabled) sr.enabled = false;
            return;
        }

        // 앞 끝과 꼬리 끝을 각자의 높이만큼 내려 잇는다(높이가 바뀌는 구간에서는 그림자도 그만큼 기울어진다).
        Vector2 tip = _shot.origin + _shot.dir * front;
        tip.y -= GetAltitude(_shot, front);
        Vector2 tail = _shot.origin + _shot.dir * back;
        tail.y -= GetAltitude(_shot, back);

        Vector2 along = tip - tail;
        Vector2 size = vfx.quadSprite.bounds.size;
        Transform tr = sr.transform;
        tr.position = (tip + tail) * 0.5f;
        tr.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(along.y, along.x) * Mathf.Rad2Deg);
        tr.localScale = new Vector3(Mathf.Max(along.magnitude, 0.03f) / Mathf.Max(size.x, 0.0001f), ShellShadowWidth / Mathf.Max(size.y, 0.0001f), 1f);
    }

    private void SpawnPulse(Vector2 _center, float _isoRadius, bool _bOverheat)
    {
        if (pulses.Count >= MaxPulseFx || null == vfx || null == vfx.quadSprite || null == vfx.pulseMaterial) return;

        SpriteRenderer sr = freePulses.Count > 0 ? freePulses.Pop() : CreateRenderer("Pulse", pulseLayerId);
        Material mat = _bOverheat && null != vfx.pulseOverheatMaterial ? vfx.pulseOverheatMaterial : vfx.pulseMaterial;
        if (sr.sharedMaterial != mat) sr.sharedMaterial = mat;
        sr.sprite = vfx.quadSprite;
        sr.sortingOrder = 0;

        // 등각 반지름 R = 월드 가로 반지름 R, 세로 반지름 R/2. 셰이더는 쿼드 가로 / (2 x PulseQuadPad)를 판정 반지름으로 읽는다(고리 = 판정 반지름).
        // 세로는 위로 튀는 불꽃·방전 기둥이 잘리지 않게 여유를 더한다. 중심은 픽셀 격자(1/32)에 맞춰 셰이더가 같은 격자에 찍게 한다.
        Vector2 size = vfx.quadSprite.bounds.size;
        float width = _isoRadius * 2f * PulseQuadPad;
        float height = _isoRadius * PulseQuadPad + PulseQuadExtraHeight;
        Transform tr = sr.transform;
        tr.position = new Vector3(Mathf.Round(_center.x * PixelsPerUnit) / PixelsPerUnit, Mathf.Round(_center.y * PixelsPerUnit) / PixelsPerUnit, 0f);
        tr.rotation = Quaternion.identity;
        tr.localScale = new Vector3(width / Mathf.Max(size.x, 0.0001f), height / Mathf.Max(size.y, 0.0001f), 1f);
        float seed = NextRandom01();
        sr.color = new Color(0f, seed, 0f, 1f);
        sr.enabled = true;

        pulses.Add(new PulseFx { renderer = sr, startTime = Time.time, seed = seed });
    }

    private void UpdatePulses()
    {
        if (0 == pulses.Count) return;
        float now = Time.time;
        for (int i = pulses.Count - 1; i >= 0; i--)
        {
            PulseFx fx = pulses[i];
            float prog = (now - fx.startTime) / PulseDuration;
            if (prog >= 1f)
            {
                ReleasePulse(i);
                continue;
            }
            fx.renderer.color = new Color(prog, fx.seed, 0f, 1f);
        }
    }

    private SpriteRenderer CreateRenderer(string _name, int _layerId)
    {
        GameObject go = new GameObject(_name);
        go.transform.SetParent(transform, false);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sortingLayerID = _layerId;
        sr.enabled = false;
        return sr;
    }

    private void ReleaseShot(int _index)
    {
        Shot shot = shots[_index];
        int last = shots.Count - 1;
        shots[_index] = shots[last];
        shots.RemoveAt(last);

        if (null != shot.shell)
        {
            shot.shell.enabled = false;
            freeShells.Push(shot.shell);
            shot.shell = null;
        }
        if (null != shot.ground)
        {
            shot.ground.enabled = false;
            freeGrounds.Push(shot.ground);
            shot.ground = null;
        }
        if (null != shot.shadow)
        {
            shot.shadow.enabled = false;
            freeShellShadows.Push(shot.shadow);
            shot.shadow = null;
        }
        shot.drone = null;
        shot.hits.Clear();
        shot.pulseHit.Clear();
        freeShots.Push(shot);
    }

    private void ReleasePulse(int _index)
    {
        PulseFx fx = pulses[_index];
        int last = pulses.Count - 1;
        pulses[_index] = pulses[last];
        pulses.RemoveAt(last);
        if (null == fx.renderer) return;
        fx.renderer.enabled = false;
        freePulses.Push(fx.renderer);
    }

    private void ReleaseImpact(int _index)
    {
        ImpactFx fx = impacts[_index];
        int last = impacts.Count - 1;
        impacts[_index] = impacts[last];
        impacts.RemoveAt(last);
        if (null == fx.renderer) return;
        fx.renderer.enabled = false;
        freeImpacts.Push(fx.renderer);
    }

    // 투사체 선분(_s0 → _s1)이 나무에 닿았나: 밑동 점·윗점 각각 반폭 안이거나, 둘을 잇는 줄기 선분과 반폭 안.
    private static bool IsTreeTouched(Vector2 _s0, Vector2 _s1, Vector2 _bottom, Vector2 _top, float _halfWidth)
    {
        float r2 = _halfWidth * _halfWidth;
        Vector2 ds = _s1 - _s0;
        if (PointSegmentSq(_bottom, _s0, ds) <= r2) return true; // 밑동
        if (PointSegmentSq(_top, _s0, ds) <= r2) return true;    // 윗점
        return SegmentDistanceSq(_s0, _s1, _bottom, _top) <= r2; // 둘 사이 줄기
    }

    // 두 선분(a0-a1, b0-b1) 사이 최단 거리의 제곱. 교차하면 0.
    private static float SegmentDistanceSq(Vector2 _a0, Vector2 _a1, Vector2 _b0, Vector2 _b1)
    {
        Vector2 da = _a1 - _a0;
        Vector2 db = _b1 - _b0;
        float denom = da.x * db.y - da.y * db.x;
        if (Mathf.Abs(denom) > 1e-6f)
        {
            Vector2 w = _b0 - _a0;
            float s = (w.x * db.y - w.y * db.x) / denom;
            float t = (w.x * da.y - w.y * da.x) / denom;
            if (s >= 0f && s <= 1f && t >= 0f && t <= 1f) return 0f;
        }

        float d = PointSegmentSq(_b0, _a0, da);
        d = Mathf.Min(d, PointSegmentSq(_b1, _a0, da));
        d = Mathf.Min(d, PointSegmentSq(_a0, _b0, db));
        d = Mathf.Min(d, PointSegmentSq(_a1, _b0, db));
        return d;
    }

    private static float PointSegmentSq(Vector2 _p, Vector2 _a, Vector2 _ab)
    {
        float ab2 = _ab.x * _ab.x + _ab.y * _ab.y;
        float t = ab2 > 0f ? Mathf.Clamp01(Vector2.Dot(_p - _a, _ab) / ab2) : 0f;
        Vector2 q = _a + _ab * t - _p;
        return q.x * q.x + q.y * q.y;
    }
}
