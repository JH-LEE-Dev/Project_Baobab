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
/// [그림자] 날아가는 탄두 아래 땅에 탄두 방향으로 길쭉한 작은 타원 그림자(NGPlusLumiShadow 재질)가 진다.
/// 높이는 총구 높이(드론 그림자 위)에서 주 타겟 윗점 높이(밑동 위)로 겨눈 거리 비율만큼 바뀌고, 그 뒤로는 윗점 높이로 곧게 난다.
/// 드론 그림자가 보일 때만 그 정렬 층에 그리고, 탄두가 화면 끝에 닿으면 사라진다. 빛인 번개 줄기에는 그림자가 없다.
///
/// [땅을 비추는 빛] 번개가 지나는 바로 아래 땅(경로 평균 높이만큼 아래)을 바닥 층에서 밝힌다(NGPlusRobotBoltLight 재질). 나무 밑에 깔려 번개가 떠 있는 높이가 보인다.
///
/// [불꽃] 탄두가 지나는 자리에서 불꽃이 튀어 아래 땅으로 떨어지고 전기 알갱이가 잠깐 남는다(NGPlusRobotBoltSparks 파티클).
///
/// [관통 빛알] 번개가 나무를 꿰뚫을 때마다 뚫고 나간 쪽으로 동그란 빛알 몇 개가 퍼진다(NGPlusRobotPierceBurst 파티클). 파동에만 맞은 나무에서는 나오지 않는다.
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
        public Vector3 topPos;   // 맞는 연출 자리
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
        public SpriteRenderer bolt;
        public SpriteRenderer light;    // 아래 땅을 비추는 빛(재질이 없으면 null)
        public NGPlusRobotBoltSparks sparks; // 이 발의 색에 맞는 파티클(프리팹이 없으면 null)
        public float sparkHead;         // 파티클을 흩뿌린 데까지의 진행 거리
        // 탄두 그림자(그림자 재질이 없거나 드론 그림자가 안 보이면 null)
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

    private const float BoltWidth = 2.2f;           // 투사체 그림 폭(월드) - 땅으로 내리꽂히는 전기(한쪽 최대 약 34픽셀)까지 덮는다
    private const float BoltFadeDuration = 0.52f;   // 화면 끝에 닿은 뒤 번개 줄기가 사라지는 시간(셰이더 _FadeTime과 같게)
    private const float BoltLightWidth = 3.4f;      // 땅 빛 쿼드 폭(월드) - 가장 큰 웅덩이(반지름 52픽셀)를 덮는다
    private const float BoltLightPad = 1.5f;        // 땅 빛 쿼드를 양 끝에서 더 늘리는 길이(월드, 셰이더 _PadPx = 이 값 x 32)
    private const int BoltLightSortingOrder = -1;   // 바닥 층에서 감전 파동 밑
    private const int BoltSortingOrder = 30000;     // FlyingItem 층 맨 위(나무 위로 날아간다)
    private const int BoltSparkSortingOrder = 30001; // 불꽃은 번개 위에 튄다
    private const int PierceBurstSortingOrder = 30002; // 관통 빛알은 번개와 불꽃 위
    private const float TreeTopFallback = 0.75f;    // 나무 윗점(topRoot)이 없을 때 밑동에서 위로
    private const float TreeQueryHeight = 1.25f;    // 후보 찾기 여유: 윗점(밑동 위 0.75)까지 닿는 나무가 빠지지 않게 나무 높이 + 여유
    private const float PulseDuration = 0.36f;      // 셰이더 _Duration과 같게
    private const float PulseQuadPad = 1.25f;       // 셰이더 _QuadPad와 같게(쿼드 가로 = 반지름 x 2 x 값)
    private const float PulseQuadExtraHeight = 0.6f; // 위로 튀는 불꽃·방전 기둥 여유(월드)
    private const float PixelsPerUnit = 32f;
    private const int MaxPulseFx = 48;              // 넘치면 연출만 건너뛴다(피해는 그대로)
    private const float MinPulseSoundInterval = 0.05f;
    private const float PulseSoundVolume = 0.45f;
    // 탄두 그림자 타원 반지름(픽셀). 진행 방향 4.4, 옆 1.25 - 가로로 날 때 9 x 3(..XXXXX.. / XXXXXXXXX / ..XXXXX..)이 된다.
    // 탄두처럼 길쭉한 꼴. 중심은 탄두 앞 끝에서 BoltShadowBehindPx 뒤.
    private const float BoltShadowRadiusAlong = 4.4f;
    private const float BoltShadowRadiusAcross = 1.25f;
    private const float BoltShadowBehindPx = 4f;
    private const string BoltSortingLayer = "FlyingItem";
    private const string DungeonSceneName = "DungeonScene";
    private const string PulseSortingLayer = "ShockWave"; // 충격파와 같은 바닥 층(나무 밑)

    private static RobotPierceSystem instance;

    private NGPlusVfxSet vfx;
    private int boltLayerId;
    private int pulseLayerId;
    private readonly List<Shot> shots = new List<Shot>(8);
    private readonly Stack<Shot> freeShots = new Stack<Shot>(8);
    private readonly Stack<SpriteRenderer> freeBolts = new Stack<SpriteRenderer>(8);
    private readonly Stack<SpriteRenderer> freeBoltLights = new Stack<SpriteRenderer>(8);
    private readonly Stack<SpriteRenderer> freeBoltShadows = new Stack<SpriteRenderer>(8);
    private NGPlusRobotBoltSparks boltSparks;
    private NGPlusRobotBoltSparks boltSparksOverheat;
    private NGPlusRobotPierceBurst pierceBurst;
    private NGPlusRobotPierceBurst pierceBurstOverheat;
    private bool bZigzagBolt;                       // 이번 숲에서 번개를 본편 드론 레이저처럼 그리는가(Prepare)
    private Material zigzagLight;                   // 이번 숲에서 그 번개 아래 땅 빛의 재질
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
        instance.boltLayerId = SortingLayer.NameToID(BoltSortingLayer);
        instance.pulseLayerId = SortingLayer.NameToID(PulseSortingLayer);
        return instance;
    }

    /// <summary>
    /// 숲에 들어갈 때 부른다(새 게임+에서만). 완만하게 휘어 오래 남는 노란 번개는 초록 땅인 1스테이지에서만 어울린다.
    /// 2~4스테이지에서는 본편 드론 레이저처럼 각지게 꺾이고 짧게 끝나는 번개를 쓰고, 떨어지는 불꽃을 내지 않는다.
    /// </summary>
    public static void Prepare(NGPlusVfxSet _vfx, MapType _mapType)
    {
        if (null == _vfx) return;
        int index = MapType.FluffySporeForest == _mapType ? 0 : MapType.StarrootForest == _mapType ? 1 : MapType.MagmaForest == _mapType ? 2 : -1;
        RobotPierceSystem system = GetOrCreate(_vfx);
        system.bZigzagBolt = 0 <= index && null != _vfx.boltZigzagMaterial;
        system.zigzagLight = 0 <= index && null != _vfx.boltZigzagLightMaterials && index < _vfx.boltZigzagLightMaterials.Length ? _vfx.boltZigzagLightMaterials[index] : null;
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
        shot.bolt = SpawnBolt(shot);
        shot.light = SpawnBoltLight(shot);
        shot.shadow = SpawnBoltShadow(shot, _drone);
        shot.sparks = GetBoltSparks(_p.bOverheat);
        shot.sparkHead = 0f;
        if (null != shot.sparks) shot.sparks.EmitMuzzle(shot.origin, shot.dir, shot.launchAltitude);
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
        HitEntry e = new HitEntry { tree = _tree, reuseCount = _tree.ReuseCount, along = along, topPos = _top, basePos = _basePos };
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
        if (null != boltSparks) boltSparks.Clear();
        if (null != boltSparksOverheat) boltSparksOverheat.Clear();
        if (null != pierceBurst) pierceBurst.Clear();
        if (null != pierceBurstOverheat) pierceBurstOverheat.Clear();
        if (DungeonSceneName != _to.name) // 숲을 떠나면 초기 값으로(숲에서 숲으로 바로 가면 Prepare가 다시 정한다)
        {
            bZigzagBolt = false;
            zigzagLight = null;
        }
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
                        shot.fade += dt / BoltFadeDuration;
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

                    if (null != shot.bolt)
                    {
                        shot.bolt.color = new Color(shot.head / shot.length, Mathf.Clamp01(shot.fade), shot.seed, GetAltitudeParam(shot));
                    }
                    if (null != shot.light)
                    {
                        shot.light.color = new Color(shot.head / shot.length, Mathf.Clamp01(shot.fade), shot.seed, 1f);
                    }
                    if (null != shot.shadow) UpdateBoltShadow(shot);
                    if (null != shot.sparks && shot.sparkHead < shot.head)
                    {
                        shot.sparks.EmitAlong(shot.origin, shot.dir, shot.sparkHead, shot.head, GetAltitude(shot, shot.head));
                        shot.sparkHead = shot.head;
                    }
                }
            }
            finally
            {
                TreeTileWriteBatch.End();
            }
        }

        UpdatePulses();
    }

    private void ApplyHit(Shot _shot, HitEntry _e)
    {
        TreeObj tree = _e.tree;
        // 날아오는 사이 쓰러졌거나(파동 등) 풀로 돌아가 다른 자리에 다시 나온 나무는 치지 않는다.
        if (null == tree || tree.IsPooled || tree.bDead || tree.ReuseCount != _e.reuseCount || !tree.bCanApplyDamage) return;

        DamageTree(tree, _shot.p);

        Drone drone = _shot.drone;
        if (null != drone && drone.isActiveAndEnabled) drone.PlayAtkHitVfx(_e.topPos);
        NGPlusRobotPierceBurst burst = GetPierceBurst(_shot.p.bOverheat);
        if (null != burst) burst.Emit(_shot.origin + _shot.dir * _e.along, _shot.dir);

        if (_shot.p.bPulse) Pulse(_shot, tree, _e.basePos);
    }

    private static void DamageTree(TreeObj _tree, in ShotParams _p)
    {
        float damage = FinalAttackRule.ApplyToSkillDamage(_tree, _p.damage, _p.finalAttackHealthRatio, _p.damageMul);
        _tree.TakeNGPlusSplashDamage(damage, _p.bCritical);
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

    private SpriteRenderer SpawnBolt(Shot _shot)
    {
        if (null == vfx || null == vfx.quadSprite || null == vfx.boltMaterial) return null;

        SpriteRenderer sr = freeBolts.Count > 0 ? freeBolts.Pop() : CreateRenderer("Bolt", boltLayerId);
        Material mat = _shot.p.bOverheat && null != vfx.boltOverheatMaterial ? vfx.boltOverheatMaterial : vfx.boltMaterial;
        if (bZigzagBolt) mat = _shot.p.bOverheat && null != vfx.boltZigzagOverheatMaterial ? vfx.boltZigzagOverheatMaterial : vfx.boltZigzagMaterial;
        if (sr.sharedMaterial != mat) sr.sharedMaterial = mat;
        sr.sprite = vfx.quadSprite;
        sr.sortingOrder = BoltSortingOrder;

        Vector2 size = vfx.quadSprite.bounds.size;
        Transform tr = sr.transform;
        Vector2 mid = _shot.origin + _shot.dir * (_shot.length * 0.5f);
        tr.position = new Vector3(mid.x, mid.y, 0f);
        tr.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(_shot.dir.y, _shot.dir.x) * Mathf.Rad2Deg);
        tr.localScale = new Vector3(_shot.length / Mathf.Max(size.x, 0.0001f), BoltWidth / Mathf.Max(size.y, 0.0001f), 1f);
        sr.color = new Color(0f, 0f, _shot.seed, GetAltitudeParam(_shot));
        sr.enabled = true;
        return sr;
    }

    // 투사체의 땅 위 높이: 총구(드론 그림자 위) → 주 타겟 윗점(밑동 위). 탄두 그림자와 땅 빛이 같이 쓴다.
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

    // 이 발의 경로 전체에서 평균 낸 땅 위 높이. 땅 빛과 땅으로 내리꽂히는 전기가 같은 값을 써야 착지점이 맞는다.
    private static float GetMeanAltitude(Shot _shot)
    {
        float climb = Mathf.Clamp01(_shot.aimAlong / Mathf.Max(_shot.length, 0.0001f)) * 0.5f;
        return Mathf.Lerp(_shot.aimAltitude, _shot.launchAltitude, climb);
    }

    // 번개 셰이더에 색 a로 넘기는 높이(월드 / 4).
    private static float GetAltitudeParam(Shot _shot)
    {
        return Mathf.Clamp01(GetMeanAltitude(_shot) / 4f);
    }

    // 번개에서 튀는 파티클. 색(평소·과열)마다 하나를 만들어 모든 발이 같이 쓴다.
    private NGPlusRobotBoltSparks GetBoltSparks(bool _bOverheat)
    {
        if (bZigzagBolt || null == vfx || null == vfx.boltSparksPrefab) return null; // 본편 드론 레이저처럼 그릴 때는 떨어지는 불꽃이 없다
        bool bHot = _bOverheat && null != vfx.boltSparkOverheatMaterial;
        NGPlusRobotBoltSparks fx = bHot ? boltSparksOverheat : boltSparks;
        if (null != fx) return fx;

        Material mat = bHot ? vfx.boltSparkOverheatMaterial : vfx.boltSparkMaterial;
        if (null == mat) return null;
        fx = Instantiate(vfx.boltSparksPrefab, transform);
        fx.Setup(mat, boltLayerId, BoltSparkSortingOrder);
        if (bHot) boltSparksOverheat = fx;
        else boltSparks = fx;
        return fx;
    }

    // 나무를 뚫고 나간 쪽으로 퍼지는 빛알. 색(평소·과열)마다 하나를 만들어 모든 발이 같이 쓴다.
    private NGPlusRobotPierceBurst GetPierceBurst(bool _bOverheat)
    {
        if (null == vfx || null == vfx.pierceBurstPrefab) return null;
        bool bHot = _bOverheat && null != vfx.pierceDustOverheatMaterial;
        NGPlusRobotPierceBurst fx = bHot ? pierceBurstOverheat : pierceBurst;
        if (null != fx) return fx;

        Material mat = bHot ? vfx.pierceDustOverheatMaterial : vfx.pierceDustMaterial;
        if (null == mat) return null;
        fx = Instantiate(vfx.pierceBurstPrefab, transform);
        fx.Setup(mat, boltLayerId, PierceBurstSortingOrder);
        if (bHot) pierceBurstOverheat = fx;
        else pierceBurst = fx;
        return fx;
    }

    // 번개 바로 아래 땅을 따라 까는 빛. 번개와 방향·길이가 같은 쿼드를 평균 높이만큼 내려 깐다(셰이더가 같은 경로 식을 쓰므로 어긋나면 안 된다).
    private SpriteRenderer SpawnBoltLight(Shot _shot)
    {
        if (null == vfx || null == vfx.quadSprite || null == vfx.boltLightMaterial) return null;

        SpriteRenderer sr = freeBoltLights.Count > 0 ? freeBoltLights.Pop() : CreateRenderer("BoltLight", pulseLayerId);
        Material mat = _shot.p.bOverheat && null != vfx.boltLightOverheatMaterial ? vfx.boltLightOverheatMaterial : vfx.boltLightMaterial;
        if (bZigzagBolt && null != zigzagLight) mat = zigzagLight;
        if (sr.sharedMaterial != mat) sr.sharedMaterial = mat;
        sr.sprite = vfx.quadSprite;
        sr.sortingOrder = BoltLightSortingOrder;

        Vector2 along = _shot.dir * _shot.length;
        Vector2 mid = _shot.origin + along * 0.5f + new Vector2(0f, -GetMeanAltitude(_shot));
        Vector2 size = vfx.quadSprite.bounds.size;
        Transform tr = sr.transform;
        tr.position = new Vector3(mid.x, mid.y, 0f);
        tr.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(along.y, along.x) * Mathf.Rad2Deg);
        tr.localScale = new Vector3((along.magnitude + BoltLightPad * 2f) / Mathf.Max(size.x, 0.0001f), BoltLightWidth / Mathf.Max(size.y, 0.0001f), 1f);
        sr.color = new Color(0f, 0f, _shot.seed, 1f);
        sr.enabled = true;
        return sr;
    }

    // 드론 그림자가 보일 때만 탄두 그림자를 낸다.
    private SpriteRenderer SpawnBoltShadow(Shot _shot, Drone _drone)
    {
        if (null == vfx || null == vfx.quadSprite || null == vfx.lumiShadowMaterial || null == _drone) return null;
        SpriteRenderer droneShadow = _drone.ShadowRenderer;
        if (null == droneShadow || !droneShadow.enabled || !droneShadow.gameObject.activeInHierarchy) return null;

        SpriteRenderer sr = freeBoltShadows.Count > 0 ? freeBoltShadows.Pop() : CreateBoltShadow(droneShadow.sortingLayerID);
        if (sr.sortingLayerID != droneShadow.sortingLayerID) sr.sortingLayerID = droneShadow.sortingLayerID;
        if (sr.sortingOrder != droneShadow.sortingOrder) sr.sortingOrder = droneShadow.sortingOrder;

        _shot.shadow = sr;
        UpdateBoltShadow(_shot);
        sr.enabled = true;
        return sr;
    }

    private SpriteRenderer CreateBoltShadow(int _layerId)
    {
        SpriteRenderer sr = CreateRenderer("BoltShadow", _layerId);
        sr.sprite = vfx.quadSprite;
        sr.sharedMaterial = vfx.lumiShadowMaterial;
        // 쿼드는 돌리지 않고 어느 방향으로 돌린 타원이든 덮는 정사각으로 둔다(회전은 셰이더가 색 b로 받는다).
        float side = (Mathf.Ceil(BoltShadowRadiusAlong) + 1f) * 2f / PixelsPerUnit;
        Vector2 size = vfx.quadSprite.bounds.size;
        sr.transform.localScale = new Vector3(side / Mathf.Max(size.x, 0.0001f), side / Mathf.Max(size.y, 0.0001f), 1f);
        return sr;
    }

    // 탄두 바로 아래 땅에 그림자를 둔다. 날아가는 동안만 보이고 화면 끝에 닿으면(사라짐 단계) 숨긴다.
    private void UpdateBoltShadow(Shot _shot)
    {
        SpriteRenderer sr = _shot.shadow;
        if (_shot.bArrived)
        {
            if (sr.enabled) sr.enabled = false;
            return;
        }

        float along = Mathf.Max(_shot.head - BoltShadowBehindPx / PixelsPerUnit, 0f);
        float k = along / _shot.aimAlong;
        float altitude = GetAltitude(_shot, along);
        Vector2 ground = _shot.origin + _shot.dir * along;
        ground.y -= altitude;

        // 땅 위 진행 방향(높이가 바뀌는 구간은 그만큼 기울어진다)으로 타원을 돌린다. 타원은 180도 대칭이라 0 ~ 1(0 ~ 180도)로 접는다.
        Vector2 groundDir = _shot.dir;
        if (k < 1f) groundDir.y -= (_shot.aimAltitude - _shot.launchAltitude) / _shot.aimAlong;
        float turn = Mathf.Atan2(groundDir.y, groundDir.x) / Mathf.PI;
        if (turn < 0f) turn += 1f;
        if (turn >= 1f) turn -= 1f;
        sr.color = new Color(BoltShadowRadiusAlong / 4f, BoltShadowRadiusAcross / 4f, turn, 1f);

        // 모양이 깜박이지 않게 중심을 픽셀 중심에 고정한다(홀수 폭·홀수 높이).
        float x = (Mathf.Floor(ground.x * PixelsPerUnit) + 0.5f) / PixelsPerUnit;
        float y = (Mathf.Floor(ground.y * PixelsPerUnit) + 0.5f) / PixelsPerUnit;
        sr.transform.position = new Vector3(x, y, 0f);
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

        if (null != shot.bolt)
        {
            shot.bolt.enabled = false;
            freeBolts.Push(shot.bolt);
            shot.bolt = null;
        }
        if (null != shot.light)
        {
            shot.light.enabled = false;
            freeBoltLights.Push(shot.light);
            shot.light = null;
        }
        if (null != shot.shadow)
        {
            shot.shadow.enabled = false;
            freeBoltShadows.Push(shot.shadow);
            shot.shadow = null;
        }
        shot.sparks = null;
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
