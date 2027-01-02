using System.Collections.Generic;
using PresentationLayer.VFX;
using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 3스테이지 전리품(별비 씨앗+/꽃+/나무+) 효과. 나무를 벌목해 게이지를 채우면, 화면 안에서 캐릭터에게 가장 가까운 밀집한 나무들
/// 가운데에 블랙홀이 열려 체력이 처형 기준 이하인 나무를 빨아들이고, 닫힐 때 그 나무들의 원목을 한꺼번에 쏟아 낸다.
/// 게이지와 발동 조건은 본편 유성우 자리(InDungeonObjectManager.ChargeMeteorShower)를 그대로 쓰고, 발동한 뒤의 판정·원목은 모두 여기서 맡는다.
///
///  - 충전: 플레이어 공격으로 벤 나무만 센다. 블랙홀이 삼킨 나무는 세지 않고, 블랙홀이 떠 있는 동안에도 차지 않는다.
///  - 삼키기: 피해는 없다. 처음 1.5초 동안 범위와 처형 기준이 함께 자라, 체력이 적은 나무부터 차례로 빨려 든다. 포자막·배리어는 막지 못한다.
///  - 닿은 나무: 블랙홀에 직접 닿은 나무(BlackHoleTouchRadius)는 체력과 상관없이 바로 빨려 든다. 생긴 자리에 선 나무는 열리는 순간 뽑히고, 본체가 자라며 고리가 닿는
///    나무가 차례로 뒤따른다. 떠 있는 동안 그 자리에 새로 다 자란 나무도 같다.
///  - 땅: 범위 안의 바닥 타일이 칸마다 덜덜 떨린다(NGPlusTileTremble). 보이는 것만 움직이고 판정은 그대로다.
///  - 희귀나무: 회생하지 않고 지금 모습 그대로 빨려 들고, 남은 단계의 원목과 4스테이지 불씨까지 전부 나온다.
///    보석으로 변할 나무는 마지막 단계로 바로 변하고, 그 단계의 변신 이펙트·소리·진동을 본편과 똑같이 한 번만 낸다(중간 단계는 건너뛴다).
///  - 불씨: 원목과 달리 블랙홀이 닫힐 때까지 기다리지 않고, 그 나무가 뽑혀 빨려 들기 시작하는 순간 서 있던 자리에서 튀어나온다.
///  - 삼켜진 나무는 쓰러진 나무와 똑같이 처리된다(벌목 수·성장·별자리 등). 쓰러지는 이펙트와 원목 드랍만 여기로 돌린다.
///
/// 숲에 들어올 때 새 게임+이고 전리품이 있을 때만 만들어지고(Prepare), 씬이 내려가면 함께 사라진다. 할 일이 없으면 Update가 바로 끝난다.
/// 연출 재질이 없어도 판정은 같은 시계로 돈다.
/// </summary>
[DefaultExecutionOrder(100)]
public sealed class NGPlusBlackHoleSystem : MonoBehaviour
{
    // 범위 안 나무를 다시 훑는 간격과 체력바를 띄워 두는 간격(초)
    private const float ScanPeriod = 0.1f;
    private const float BarPeriod = 0.4f;
    // 생긴 자리의 나무를 붙잡는 때(열린 뒤 초). 잠깐 버티다 검은 별이 튀어나오는 순간(PopTime) 뽑힌다.
    private const float SpawnSwallowAt = 0.1f;
    // 생긴 자리로 보는 크기(닿는 반지름의 비율). 그 바깥은 본체가 자라 닿을 때 삼킨다.
    private const float SpawnShare = 0.7f;
    // 블랙홀보다 앞에 선 나무와 캐릭터가 블랙홀을 가리는 동안(열린 뒤 초 / 닫히기 전 초).
    // 화면이 휘거나 끌리는 동안에는 비켜 간 자리만 제자리에 남아 두 겹으로 보이므로, 열릴 때의 출렁임이 지나간 뒤부터 닫히기 직전 끌림이 시작될 때까지만 한다.
    private const float FrontFrom = VFX_NGPlusBlackHole.PopTime + 0.15f;
    private const float FrontUntil = VFX_NGPlusBlackHole.WindTime * 0.8f;
    // 그렇게 가릴 수 있는 거리(월드, 가운데에서 옆으로 / 앞으로)
    private const float FrontWidth = 3.4f;
    private const float FrontDepth = 2f;
    // 가장자리 나무의 흔들림 세기(가운데 1)
    private const float EdgeSway = 0.45f;

    // 원목 배출. 일반 원목이 먼저 앞쪽에 몰려 쏟아지고, 뒤이어 희귀 원목이 하나씩 더 높이 솟는다.
    private const float PourTimePerLog = 0.022f;
    private const float PourTimeMin = 0.35f;
    private const float PourTimeMax = 1.3f;
    private const float RareDelay = 0.2f;
    private const float RareGap = 0.08f;
    private const float RareTimeMax = 1.6f;
    private const float RareHeight = 2.4f;
    private const int LandingTries = 8;

    // 보석으로 변하는 이펙트를 그리는 순서(FlyingItem 레이어). 본편은 나무가 선 높이로 정해 지도 위쪽일수록 뒤로 가는데, 그러면 숲을 휘어 다시 그리는
    // 블랙홀 본체에 덮이고 뽑힌 나무 뒤로 숨는다. 빨려 드는 나무(-50)보다 앞, 별가루(-40)와 체력바(-36)보다 뒤에 둔다.
    private const int GemBurstSortingOrder = -42;
    // PlayTreeTransformVFX가 더하는 값. 그 이펙트는 나무 꼭대기보다 0.25 낮은 자리의 높이로 순서를 정하므로(InDungeonVFXManager.treeTransformVfxYOffset) 결과가 -45가 된다.
    private const int GemFlashSortingOffset = -70;
    private const int SortingPerUnit = 100;
    private const int GemBurstPrewarm = 4;

    private enum Phase
    {
        Idle,
        Open,
        Closing, // 오그라들고 터지기 직전까지
        Pouring,
    }

    // 범위 안에서 끌려가는 나무 한 그루
    private sealed class Pulled
    {
        public TreeObj tree;
        public int reuse;
        public float distance; // 가운데 0 ~ 가장자리 1
        public float nextBarAt;
        public bool bInside;
        public readonly NGPlusTreePullSway sway = new NGPlusTreePullSway();
    }

    private struct Drop
    {
        public TreeType type;
        public int stage; // 0 일반, 1 황금, 2 다이아, 3 무지개
    }

    // 나무가 뽑히기를 기다리는 불씨(벌목 한 번 몫)
    private struct EmberDrop
    {
        public Vector3 position;
        public float releaseAt;
    }

    private static NGPlusBlackHoleSystem instance;
    private static bool bSwallowing;

    private readonly List<Pulled> pulled = new List<Pulled>(64);
    private readonly Stack<Pulled> pulledPool = new Stack<Pulled>(64);
    private readonly HashSet<TreeObj> tracked = new HashSet<TreeObj>();
    private readonly List<IStaticCollidable> scanResults = new List<IStaticCollidable>(128);
    private readonly List<Drop> commonDrops = new List<Drop>(256);
    private readonly List<Drop> rareDrops = new List<Drop>(64);
    private readonly List<EmberDrop> emberDrops = new List<EmberDrop>(64);
    private readonly List<VFX_GemTierBurst> gemBursts = new List<VFX_GemTierBurst>(GemBurstPrewarm);
    private readonly List<Vector3> eatenPositions = new List<Vector3>(64);
    private readonly List<LogItem> flying = new List<LogItem>(64);
    private readonly List<LogItem> trailBuffer = new List<LogItem>(1);
    private readonly NGPlusTileTremble tremble = new NGPlusTileTremble();
    private readonly NGPlusFrontMask front = new NGPlusFrontMask(VFX_NGPlusBlackHole.FrontMaskSortingOrder, VFX_NGPlusBlackHole.FrontMaskClearSortingOrder);
    private readonly List<SpriteRenderer> characterRenderers = new List<SpriteRenderer>(8);
    private readonly List<SpriteRenderer> frontBuffer = new List<SpriteRenderer>(6);
    private readonly List<SpriteRenderer> shadowBuffer = new List<SpriteRenderer>(2);

    private InDungeonObjectManager manager;
    private InDungeonVFXManager vfxManager;
    private Character character;
    private LogItemController logs;
    private ITilemapDataProvider map;
    private int treeLayerMask;
    private System.Random random;

    private Phase phase;
    private int tier;
    private Vector3 center;
    private float radius;

    private AudioHandle loopSound = AudioHandle.Invalid;
    private TreeObj swallowingTree;
    private float uprootTime; // 지금 삼키는 나무가 버티다 뽑힐 때까지 걸리는 시간(초)
    private bool bSwallowedOrdinaryTree;
    private readonly NGPlusBarPicture barPicture = new NGPlusBarPicture();
    private float duration;
    private float startTime;
    private float nextScanAt;
    private float pourStart;
    private float pourTime;
    private float rareGap;
    private int commonSent;
    private int rareSent;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        bSwallowing = false;
    }

    /// <summary>지금 처리 중인 벌목이 블랙홀이 삼킨 나무인지. 쓰러지는 이펙트를 내지 않게 할 때 본다.</summary>
    public static bool IsSwallowing => bSwallowing;

    public static bool IsSwallowingTree(TreeObj _tree)
        => bSwallowing && null != instance && ReferenceEquals(instance.swallowingTree, _tree);

    /// <summary>게이지가 차지 않아야 하는 순간인지. 블랙홀이 떠 있는 동안과, 블랙홀이 삼킨 나무를 처리하는 중이다.</summary>
    public static bool BlocksCharge => true == bSwallowing || (null != instance && (Phase.Open == instance.phase || Phase.Closing == instance.phase));

    /// <summary>앞 블랙홀이 아직 끝나지 않아 새로 열 수 없는지. 그동안 가득 찬 게이지는 다음 벌목을 기다린다.</summary>
    public static bool IsBusy => null != instance && (Phase.Idle != instance.phase || VFX_NGPlusBlackHole.IsPlaying);

    /// <summary>벌목 한 번의 충전량을 더한 게이지.</summary>
    public static int AddCharge(int _stack, int _max)
    {
        return Mathf.Min(_max, _stack + GetOrCreate().random.Next(NGPlusTuning.BlackHoleChargeMin, NGPlusTuning.BlackHoleChargeMax + 1));
    }

    /// <summary>첫 발동 프레임에 메쉬와 체력바 표시를 만들지 않게 숲 입장 때 미리 만들어 둔다.</summary>
    public static void Prepare(InDungeonObjectManager _manager, InDungeonVFXManager _vfxManager, ITilemapDataProvider _map, int _treeLayerMask, NGPlusVfxSet _vfx)
    {
        NGPlusBlackHoleSystem system = GetOrCreate();
        system.manager = _manager;
        system.vfxManager = _vfxManager;
        system.logs = null != _manager.itemManager ? _manager.itemManager.logItemController : null;
        system.map = _map;
        system.tremble.SetMap(_map, null != _vfx ? _vfx.tileTrembleDecoMaterial : null);
        system.front.SetMaterial(null != _vfx ? _vfx.blackHoleFrontMaskMaterial : null, null != _vfx ? _vfx.quadSprite : null);
        system.treeLayerMask = _treeLayerMask;

        if (null != _vfx) VFX_NGPlusBlackHole.Prepare(_vfx.blackHoleMaterial, _vfx.blackHoleTreeMaterial, _vfx.blackHoleDustMaterial, _vfx.blackHolePoolMaterial, _vfx.blackHoleShadowMaterial, _vfx.blackHoleBarMaterial);
        NGPlusExecuteMark.Prepare();
        for (int i = system.gemBursts.Count; i < GemBurstPrewarm; i++) system.AddGemBurst();
    }

    /// <summary>블랙홀을 연다. 떠 있는 시간(초)을 돌려준다. 판정은 벌목 판정 루프 밖(다음 Update부터)에서 일어난다.</summary>
    public static float Begin(int _tier, Vector3 _characterPosition)
    {
        return GetOrCreate().Open(Mathf.Clamp(_tier, 1, 3), _characterPosition);
    }

    /// <summary>
    /// 블랙홀이 삼킨 나무의 원목이면 그 자리에 떨어뜨리지 않고 모아 두고 true. 지금 단계부터 그 나무가 오를 수 있는 마지막 단계의 원목까지 센다.
    /// </summary>
    public static bool TryKeepLogs(TreeObj _tree, int _gemStage, TreeGrade _grade)
    {
        if (false == bSwallowing || null == instance) return false;

        instance.KeepLogs(_tree, _gemStage, Mathf.Max(_gemStage, (int)_grade - (int)TreeGrade.Normal));
        return true;
    }

    /// <summary>지금 블랙홀이 삼키는 나무의 4스테이지 불씨면 바로 떨어뜨리지 않고, 그 나무가 뽑혀 빨려 들기 시작하는 순간으로 미루고 true.</summary>
    public static bool TryKeepEmbers(Vector3 _treePosition)
    {
        if (false == bSwallowing || null == instance || null == instance.swallowingTree || instance.swallowingTree.transform.position != _treePosition) return false;

        instance.emberDrops.Add(new EmberDrop { position = _treePosition, releaseAt = Time.time + instance.uprootTime });
        return true;
    }

    /// <summary>떠 있는 블랙홀과 아직 쏟지 않은 원목·불씨를 모두 지운다(던전 정리).</summary>
    public static void StopAll()
    {
        if (null != instance)
        {
            instance.Clear();
            instance.emberDrops.Clear();
            for (int i = 0; i < instance.gemBursts.Count; i++) instance.gemBursts[i].StopImmediate();
        }
        VFX_NGPlusBlackHole.StopAll();
    }

    private static NGPlusBlackHoleSystem GetOrCreate()
    {
        if (null == instance)
        {
            instance = new GameObject("[NGPlus] BlackHoleSystem").AddComponent<NGPlusBlackHoleSystem>();
            instance.random = new System.Random();
        }
        return instance;
    }

    private void OnDisable()
    {
        StopLoopSound();
    }

    private void OnDestroy()
    {
        Clear();
        tremble.Dispose();
        front.Dispose();
    }

    private void Clear()
    {
        StopLoopSound();
        bSwallowedOrdinaryTree = false;
        ReleasePulled();
        tremble.Stop();
        HideFront();
        phase = Phase.Idle;
        commonDrops.Clear();
        rareDrops.Clear();
        eatenPositions.Clear();
        flying.Clear();
    }

    private float Open(int _tier, Vector3 _characterPosition)
    {
        Clear();

        tier = _tier;
        radius = NGPlusTuning.BlackHoleRadius(_tier);
        duration = NGPlusTuning.BlackHoleDuration(_tier);
        center = NGPlusDenseSpot.Find(manager, _characterPosition);
        startTime = Time.time;
        nextScanAt = 0f;
        phase = Phase.Open;

        NGPlusExecuteMark.Prepare();
        FindCharacter();
        VFX_NGPlusBlackHole.Play(center, duration, _tier, null);
        tremble.Begin(center, radius, duration, _tier, startTime);
        Sound.Play(SoundID.BlackHoleStart, center);
        loopSound = Sound.PlayTracked(SoundID.BlackHoleLoop, center);
        Sound.SetTrackedVolume(loopSound, 0f);
        Sound.RampTrackedVolume(loopSound, 1f, NGPlusTuning.BlackHoleLoopFadeIn);
        return duration;
    }

    private static float IsoDistance(Vector2 _a, Vector2 _b)
    {
        float dx = _a.x - _b.x;
        float dy = (_a.y - _b.y) * 2f;
        return Mathf.Sqrt(dx * dx + dy * dy);
    }

    // // 삼키기

    private void Update()
    {
        if (Phase.Open != phase) return;

        float now = Time.time;
        float age = now - startTime;
        if (duration <= age)
        {
            ReleasePulled();
            HideFront();
            phase = Phase.Closing;
            return;
        }

        if (nextScanAt <= now)
        {
            nextScanAt = now + ScanPeriod;
            Scan(now);
        }

        float growth = VFX_NGPlusBlackHole.GrowthAt(age);
        float limit = NGPlusTuning.BlackHoleExecuteRatio(tier) * growth;
        NGPlusExecuteMark.SetRatio(limit);
        // 블랙홀에 닿는 거리(가운데 0 ~ 가장자리 1). 보이는 본체와 함께 자란다.
        float touch = age < SpawnSwallowAt ? -1f : NGPlusTuning.BlackHoleTouchRadius(tier) * Mathf.Max(SpawnShare, VFX_NGPlusBlackHole.BodyScaleAt(age)) / radius;
        // 귀환 경고창이 떠 있거나 귀환 중이면 삼키지 않는다(별똥별·유성우와 같은 규칙). 원정이 끝난 뒤의 나무는 bCanApplyDamage가 막는다.
        bool bCanSwallow = null != manager && false == manager.bStarGazeSuspendedByGameEnd;

        // 이번에 쓰러지는 나무들의 타일맵 쓰기를 한 번에 반영한다(TreeTileWriteBatch 참고).
        TreeTileWriteBatch.Begin();
        try
        {
            for (int i = pulled.Count - 1; 0 <= i; i--)
            {
                // 삼킨 나무를 처리하는 도중 던전이 정리되면 목록이 비워진다
                if (pulled.Count <= i) continue;

                Pulled entry = pulled[i];
                TreeObj tree = entry.tree;
                if (false == IsAlive(entry))
                {
                    ReleaseAt(i);
                    continue;
                }
                bool bCanEat = true == bCanSwallow && true == tree.bCanApplyDamage;
                if (entry.distance <= touch && true == bCanEat && true == TrySwallow(i)) continue;
                if (growth < entry.distance) continue;

                if (false == entry.bInside)
                {
                    entry.bInside = true;
                    entry.sway.Begin(tree.treeVisualComponent, now);
                    NGPlusExecuteMark.Enter(tree);
                }

                if (true == bCanEat && tree.health.GetCurrentHealth() <= tree.health.GetMaxHealth() * limit && true == TrySwallow(i))
                {
                    continue;
                }

                if (entry.nextBarAt <= now)
                {
                    entry.nextBarAt = now + BarPeriod;
                    NGPlusExecuteMark.ShowBar(tree);
                }
            }
        }
        finally
        {
            TreeTileWriteBatch.End();
        }
    }

    private static bool IsAlive(Pulled _entry)
    {
        TreeObj tree = _entry.tree;
        return null != tree && false == tree.IsPooled && _entry.reuse == tree.ReuseCount && true == tree.gameObject.activeInHierarchy;
    }

    // 범위 안에 새로 들어온 나무(다 자란 묘목 포함)를 목록에 올린다
    private void Scan(float _now)
    {
        if (null == CollisionSystem.Instance) return;

        CollisionSystem.Instance.GetCollidablesInRadius(center, radius, treeLayerMask, scanResults);
        for (int i = 0; i < scanResults.Count; i++)
        {
            if (false == (scanResults[i] is TreeObj tree) || true == tree.bIsSapling || true == tracked.Contains(tree)) continue;

            float distance = IsoDistance(tree.transform.position, center) / radius;
            if (1f < distance) continue;

            Pulled entry = 0 < pulledPool.Count ? pulledPool.Pop() : new Pulled();
            entry.tree = tree;
            entry.reuse = tree.ReuseCount;
            entry.distance = distance;
            entry.nextBarAt = _now;
            entry.bInside = false;
            pulled.Add(entry);
            tracked.Add(tree);
            tremble.Carry(tree);
        }
        scanResults.Clear();
    }

    private bool TrySwallow(int _index)
    {
        TreeObj tree = pulled[_index].tree;
        Vector3 position = tree.transform.position;

        // 닫히기 직전이라 다 빨려 들 틈이 없으면 두고 간다
        // 보석으로 변할 나무는 중간 단계를 거치지 않고 마지막 단계의 보석으로 바로 변한 뒤 빨려 든다(원목도 그 단계까지 나온다, KeepLogs)
        int lastStage = Mathf.Max(tree.gemStage, Mathf.Clamp((int)tree.treeData.grade - (int)TreeGrade.Normal, 0, 3));
        TreeGrade turnTo = lastStage > tree.gemStage ? (TreeGrade)((int)TreeGrade.Normal + lastStage) : TreeGrade.None;
        float swallowTime = VFX_NGPlusBlackHole.Swallow(tree.treeVisualComponent, position, NGPlusTreeRide.LiftOf(tree), IsInFront(position), turnTo);
        if (swallowTime <= 0f && true == VFX_NGPlusBlackHole.IsOpen) return false;
        uprootTime = 0f < swallowTime ? VFX_NGPlusBlackHole.HoldTimeOfLast : 0f;
        if (TreeGrade.None != turnTo && 0f < swallowTime) PlayGemTransform(tree, lastStage, position);

        if (true == NGPlusExecuteMark.HideBar(tree, lastStage, VFX_NGPlusBlackHole.CanSwallowBar ? barPicture : null)) VFX_NGPlusBlackHole.SwallowBar(barPicture);
        ReleaseAt(_index);
        eatenPositions.Add(position);
        bSwallowedOrdinaryTree |= false == tree.bIsGemStage;
        Sound.Play(SoundID.BlackHoleInhale, position);

        swallowingTree = tree;
        bSwallowing = true;
        try
        {
            tree.DieByNGPlusBlackHole();
        }
        finally
        {
            bSwallowing = false;
            swallowingTree = null;
        }
        return true;
    }

    // 본편에서 보석 나무로 변하는 순간(TreeObj.TreeIsDead → InDungeonObjectManager.OnTreeGemTransformed)의 이펙트·소리·진동.
    // 그 신호를 그대로 쏘면 직전 단계 원목과 불씨가 또 나오므로 연출만 부른다.
    private void PlayGemTransform(TreeObj _tree, int _stage, Vector3 _position)
    {
        TreeVisualComponent visual = _tree.treeVisualComponent;
        Vector3 top = visual.GetTopRootPosition();
        VFX_GemTierBurst burst = TakeGemBurst();
        if (null != burst)
        {
            burst.Play(VFX_GemTierBurst.ModeTransform, _stage, top, visual.GetBottomRootPosition());
            burst.GetComponent<MeshRenderer>().sortingOrder = GemBurstSortingOrder;
        }
        if (null != vfxManager) vfxManager.PlayTreeTransformVFX(visual, _stage, Mathf.RoundToInt(top.y * SortingPerUnit) + GemFlashSortingOffset);
        Sound.Play(SoundID.TreeTransformation, _position);
        Rumble.Play(3 <= _stage ? EHapticEvent.GemTransformRainbow : 2 == _stage ? EHapticEvent.GemTransformDiamond : EHapticEvent.GemTransformGold);
    }

    private VFX_GemTierBurst TakeGemBurst()
    {
        for (int i = 0; i < gemBursts.Count; i++)
        {
            if (false == gemBursts[i].IsPlaying) return gemBursts[i];
        }
        return AddGemBurst();
    }

    private VFX_GemTierBurst AddGemBurst()
    {
        VFX_GemTierBurst burst = VFX_GemTierBurst.Create(transform);
        if (null != burst) gemBursts.Add(burst);
        return burst;
    }

    private void ReleaseAt(int _index)
    {
        Pulled entry = pulled[_index];
        int last = pulled.Count - 1;
        pulled[_index] = pulled[last];
        pulled.RemoveAt(last);
        Release(entry);
    }

    private void Release(Pulled _entry)
    {
        _entry.sway.End();
        tracked.Remove(_entry.tree);
        NGPlusExecuteMark.Leave(_entry.tree);
        _entry.tree = null;
        pulledPool.Push(_entry);
    }

    private void ReleasePulled()
    {
        for (int i = 0; i < pulled.Count; i++) Release(pulled[i]);
        pulled.Clear();
        tracked.Clear();
        NGPlusExecuteMark.Clear();
    }

    // // 원목

    // 단계마다 본편이 그 단계 나무에서 떨어뜨리는 수(LogItemController.SpawnLogItem)와 같은 식으로 센다
    private void KeepLogs(TreeObj _tree, int _fromStage, int _toStage)
    {
        // 4스테이지 불씨는 단계가 바뀔 때마다 한 번, 쓰러질 때 한 번 떨어진다. 마지막 몫은 본편(OnTreeDead)이 내므로 건너뛴 단계 몫만 낸다(둘 다 TryKeepEmbers가 받아 둔다).
        for (int stage = _fromStage; stage < _toStage; stage++) manager.itemManager?.SpawnEmberDrop(_tree.transform.position);

        if (null == logs) return;

        TreeType type = _tree.treeData.type;
        for (int stage = _fromStage; stage <= _toStage; stage++)
        {
            TreeGrade grade = (TreeGrade)((int)TreeGrade.Normal + stage);
            int min = logs.highGradeDropCntMin;
            int max = logs.highGradeDropCntMax;
            if (grade < TreeGrade.Fascinating)
            {
                LogDropCntData data = logs.GetDropCntData(type);
                min = data.minCnt;
                max = data.maxCnt;
            }

            int count = Mathf.RoundToInt(random.Next(min, max + 1) * manager.GetTreeGradeDropMultiplier(grade));
            if (random.NextDouble() < logs.JackPotChance) count = Mathf.RoundToInt(count * logs.JackPotAmount);

            List<Drop> drops = 0 < stage ? rareDrops : commonDrops;
            for (int i = 0; i < count; i++) drops.Add(new Drop { type = type, stage = stage });
        }
    }

    // 뽑혀 빨려 들기 시작한 나무의 불씨를 그 나무가 서 있던 자리에서 튀긴다
    private void ReleaseEmbers()
    {
        // 귀환 경고창이 떠 있는 동안에는 불씨가 나오지 못하고 버려지므로(InDungeonObjectManager.CanSpawnMoreEmbers), 닫힐 때까지 들고 있는다
        if (null == manager || true == manager.bStarGazeSuspendedByGameEnd) return;

        float now = Time.time;
        int waiting = 0;
        for (int i = 0; i < emberDrops.Count; i++)
        {
            EmberDrop drop = emberDrops[i];
            if (now < drop.releaseAt) emberDrops[waiting++] = drop;
            else manager.itemManager?.SpawnEmberDrop(drop.position);
        }
        emberDrops.RemoveRange(waiting, emberDrops.Count - waiting);
    }

    // 이펙트(LateUpdate)가 같은 프레임에 터진 다음에 쏟는다(실행 순서 100)
    private void LateUpdate()
    {
        tremble.Tick(Time.time, Time.deltaTime);
        if (0 < emberDrops.Count) ReleaseEmbers();
        if (Phase.Idle == phase) return;

        if (Phase.Open == phase)
        {
            float growth = VFX_NGPlusBlackHole.GrowthAt(Time.time - startTime);
            for (int i = 0; i < pulled.Count; i++)
            {
                Pulled entry = pulled[i];
                if (true == entry.bInside && true == IsAlive(entry)) entry.sway.Apply(growth * Mathf.Lerp(1f, EdgeSway, entry.distance));
            }
            ShowFront();
            return;
        }

        if (Phase.Closing == phase)
        {
            if (Time.time - startTime < duration + VFX_NGPlusBlackHole.CollapseTime + VFX_NGPlusBlackHole.HushTime) return;
            BeginPour();
        }

        Pour();
    }

    // // 앞뒤

    private void FindCharacter()
    {
        if (null != character) return;

        character = FindAnyObjectByType<Character>();
        characterRenderers.Clear();
        if (null == character) return;

        character.GetComponentsInChildren(true, characterRenderers);
        int objects = SortingLayer.NameToID("Objects");
        for (int i = characterRenderers.Count - 1; 0 <= i; i--)
        {
            if (objects != characterRenderers[i].sortingLayerID) characterRenderers.RemoveAt(i);
        }
    }

    // 블랙홀보다 앞에 선 나무와 캐릭터의 윤곽을 찍어 블랙홀이 비켜 그려지게 한다
    private void ShowFront()
    {
        float age = Time.time - startTime;
        if (age < FrontFrom) return;
        if (duration - FrontUntil <= age)
        {
            HideFront();
            return;
        }
        if (false == front.IsReady) return;

        front.Begin();
        for (int i = 0; i < pulled.Count; i++)
        {
            if (false == IsAlive(pulled[i]) || false == IsInFront(pulled[i].tree.transform.position)) continue;

            frontBuffer.Clear();
            shadowBuffer.Clear();
            pulled[i].tree.treeVisualComponent.CollectLaunchRenderers(frontBuffer, shadowBuffer);
            front.Add(frontBuffer);
        }
        if (null != character && true == IsInFront(character.transform.position)) front.Add(characterRenderers);
        frontBuffer.Clear();
        shadowBuffer.Clear();
        // 방금 삼켜져 뽑히기 전 버티는 나무는 목록에 없으므로 그 그림의 윤곽을 따로 찍는다
        front.Show(VFX_NGPlusBlackHole.MaskHeld(true));
    }

    private void HideFront()
    {
        VFX_NGPlusBlackHole.MaskHeld(false);
        front.Hide();
    }

    private bool IsInFront(Vector3 _position)
    {
        return _position.y <= center.y && center.y - FrontDepth <= _position.y && Mathf.Abs(_position.x - center.x) <= FrontWidth;
    }

    private void StopLoopSound()
    {
        Sound.StopTracked(loopSound);
        loopSound = AudioHandle.Invalid;
    }

    private void BeginPour()
    {
        phase = Phase.Pouring;
        StopLoopSound();
        Sound.Play(SoundID.BlackHoleEnd, center);
        if (0 < eatenPositions.Count)
        {
            Sound.Play(bSwallowedOrdinaryTree ? SoundID.TreeDead : SoundID.TreeDeadMine, center);
            Sound.Play(SoundID.Prize2, center);
        }

        // 등급이 낮은 것부터 나와 가장 귀한 원목이 마지막에 솟는다
        rareDrops.Sort((_a, _b) => _a.stage.CompareTo(_b.stage));

        pourStart = Time.time;
        pourTime = Mathf.Clamp(commonDrops.Count * PourTimePerLog, PourTimeMin, PourTimeMax);
        rareGap = 0 < rareDrops.Count ? Mathf.Min(RareGap, RareTimeMax / rareDrops.Count) : 0f;
        commonSent = 0;
        rareSent = 0;

        if (0 < commonDrops.Count + rareDrops.Count) VFX_NGPlusBlackHole.KeepPouring(pourTime + RareDelay + rareDrops.Count * rareGap);
    }

    private void Pour()
    {
        float age = Time.time - pourStart;
        Vector3 mouth = center + new Vector3(0f, VFX_NGPlusBlackHole.HoverHeight, 0f);

        int due = Mathf.Max(1, Mathf.CeilToInt(commonDrops.Count * (1f - Mathf.Pow(1f - Mathf.Clamp01(age / pourTime), 1.6f))));
        for (; commonSent < Mathf.Min(due, commonDrops.Count); commonSent++)
        {
            Toss(commonDrops[commonSent], mouth, FindLanding(0.12f, 0.92f), Mathf.Lerp(0.7f, 1.5f, Next()));
        }

        float rareAge = commonDrops.Count > 0 ? age - pourTime - RareDelay : age;
        while (rareSent < rareDrops.Count && rareSent * rareGap <= rareAge)
        {
            // 보석 원목이 나올 때 본편과 같이 묶음당 한 번만 울린다
            if (0 == rareSent)
            {
                Sound.Play(SoundID.NiceItem, mouth);
                Rumble.Play(EHapticEvent.RareLogSpawn);
            }

            Drop drop = rareDrops[rareSent++];
            LogItem log = Toss(drop, mouth, FindLanding(0.15f, 0.55f), RareHeight);
            if (null == log || null == vfxManager) continue;

            trailBuffer.Clear();
            trailBuffer.Add(log);
            vfxManager.PlayGemLogTrails(trailBuffer, drop.stage);
            trailBuffer.Clear();
        }

        // 높은 곳에서 출발하므로 나는 동안은 바닥 그림자를 끈다
        for (int i = flying.Count - 1; 0 <= i; i--)
        {
            if (null != flying[i] && true == flying[i].IsLaunching) continue;

            if (null != flying[i]) flying[i].SetShadowVisible(true);
            flying.RemoveAt(i);
        }

        if (commonSent < commonDrops.Count || rareSent < rareDrops.Count || 0 < flying.Count) return;

        phase = Phase.Idle;
        commonDrops.Clear();
        rareDrops.Clear();
        eatenPositions.Clear();
    }

    private LogItem Toss(Drop _drop, Vector3 _from, Vector3 _to, float _height)
    {
        LogItemTypeData typeData = null != logs ? logs.logItemTypeDataBase.Get(_drop.type) : null;
        if (null == typeData) return null;

        float spin = 360f * random.Next(1, 3) * (random.Next(2) == 0 ? 1f : -1f);
        LogItem log = logs.LaunchLog(typeData, (LogState)((int)LogState.Normal + _drop.stage), _from, _to, _height, spin, 1f);
        log.SetShadowVisible(false);
        flying.Add(log);
        return log;
    }

    // 범위 타원 안의 걸을 수 있는 땅. 못 찾으면 삼킨 나무가 서 있던 자리다(그 칸은 비어 있다).
    private Vector3 FindLanding(float _near, float _far)
    {
        for (int i = 0; i < LandingTries; i++)
        {
            float angle = Next() * Mathf.PI * 2f;
            float distance = radius * Mathf.Lerp(_near, _far, Mathf.Pow(Next(), 0.7f));
            Vector3 position = center + new Vector3(Mathf.Cos(angle) * distance, Mathf.Sin(angle) * distance * 0.5f, 0f);
            if (null == map) return position;

            Vector3Int cell = map.WorldToCell(position);
            if (true == map.IsWalkable(cell) && false == map.IsWaterTile(cell) && false == map.HasRockDeco(cell)) return position;
        }
        return 0 < eatenPositions.Count ? eatenPositions[random.Next(eatenPositions.Count)] : center;
    }

    private float Next()
    {
        return (float)random.NextDouble();
    }
}
