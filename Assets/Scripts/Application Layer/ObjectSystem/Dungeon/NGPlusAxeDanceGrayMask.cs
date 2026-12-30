using System.Collections.Generic;
using PresentationLayer.VFX;
using Project_Baobab.Presentation.EnvironmentSystem;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// [새 게임+ 전용] 도끼군무 흑백(NGPlusAxeDanceGrayPass)에서, 스킬과 같은 정렬 층에 있어 층만으로 가를 수 없는 렌더러를
/// 렌더링 레이어로 표시한다: 나무 타격·쓰러짐 이펙트, 숲의 떠다니는 입자, 꽃·장식, 제재소, 통나무 반짝임, 보석 나무 연출, 별자리 점선,
/// 바닥에 떨어진 통나무의 반짝임, 숲의 일렁임. 정렬 층·순서·켜짐 여부는 바꾸지 않는다.
/// 색을 남기지 않는 물체 층(NGPlusAxeDanceGrayPass.GrayObjectLayers)은 표시하지 않아도 흑백이다. 표시를 빠뜨린 것은 색이 남을 뿐이다.
///
/// 관리자는 숲을 준비할 때 한 번 찾아 둔다(Find). 원정이 시작되면 그 아래만 몇 프레임에 나눠 훑고(Begin → Tick),
/// 발동할 때 풀에 새로 생긴 것을 다시 훑는다(Rescan). 원정이 끝나면 원래 값으로 되돌린다(Restore).
/// </summary>
public static class NGPlusAxeDanceGrayMask
{
    public const uint GrayRenderingLayer = 1u << 30;

    private const uint DefaultRenderingLayer = 1u << 0;
    private const int ChildrenPerFrame = 96;     // 한 프레임에 살펴볼 루트의 자식 수
    private const int MarkCapacity = 8192;

    // 루트 아래에서 무엇을 흑백으로 둘지
    private enum Pick
    {
        All,          // 모두
        DungeonVfx,   // 원정 이펙트 관리자: 나무 변신, 보석 나무·원목 연출, 별자리 점선
        Pool,         // 이펙트 풀: 나무 타격·쓰러짐, 희귀 나무 등장
    }

    private struct Source
    {
        public Transform root;
        public Pick pick;
    }

    private struct Marked
    {
        public Renderer renderer;
        public uint original;
    }

    private static readonly string[] PoolTags =
    {
        "TreeHitEffect_Top", "TreeHitEffect_Bottom", "TreeDeadEffect_Top", "TreeDeadEffect_Bottom",
        "TreeDeadEffect_SporeTop", "TreeDeadEffect_SporeBottom", "TreeDeadEffect_StarTop", "TreeDeadEffect_StarBottom",
        "TreeDeadEffect_MagmaTop", "TreeDeadEffect_MagmaBottom", "TreeDeadEffect_LeafTop",
        "TreeDeadEffect_MagmaBlastTop", "TreeDeadEffect_MagmaBlastBottom", "TreeDeadEffect_GemGoldTop", "TreeDeadEffect_GemGoldBottom",
        "TreeDeadEffect_GemDiamondTop", "TreeDeadEffect_GemDiamondBottom", "TreeDeadEffect_GemRainbowTop", "TreeDeadEffect_GemRainbowBottom",
        "RareImpact_Gold", "RareImpact_Diamond", "RareImpact_Rainbow",
    };

    private static List<Marked> marks;
    private static List<Source> sources;
    private static List<Renderer> emitterParts;   // 본편이 만든 나무 이펙트 공유 이미터. 원정을 넘어 남는다
    private static List<Renderer> found;
    private static List<GameObject> sceneRoots;
    private static List<VFXComponent> pools;
    private static InDungeonVFXManager dungeonVfx;
    private static EnvironmentParticleSystem particles;
    private static EnvironmentObjManager environmentObjects;
    private static LogProcessingManager sawmill;
    private static LogItemController logItems;     // 떨어진 통나무(반짝임·희귀 빛)가 바로 아래에 생긴다
    private static TileMapGenerator tiles;
    private static HashSet<string> poolNames;
    private static Dictionary<Transform, bool> poolPicks;
    private static int sourceIndex;
    private static int childIndex;
    private static bool bMarking;
    private static bool bSourcesReady;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        marks = null;
        sources = null;
        emitterParts = null;
        found = null;
        sceneRoots = null;
        pools = null;
        poolNames = null;
        poolPicks = null;
        dungeonVfx = null;
        particles = null;
        environmentObjects = null;
        sawmill = null;
        logItems = null;
        tiles = null;
        bMarking = false;
        bSourcesReady = false;
    }

    /// <summary>본편의 나무 이펙트 공유 이미터를 만들고 흑백으로 둘 것으로 기억한다. 이미터는 씬 밖에 있어 만드는 자리에서만 잡을 수 있다.</summary>
    public static SharedBurstEmitter CreateEmitter(ParticleSystem _prefab, int _capacity, string _name)
    {
        SharedBurstEmitter emitter = new SharedBurstEmitter(_prefab, _capacity, _name);
        EnsureLists();
        emitter.RootObject.GetComponentsInChildren(true, found);
        for (int i = 0; i < found.Count; i++)
        {
            emitterParts.Add(found[i]);
            if (true == bMarking) Mark(found[i]);
        }
        found.Clear();
        return emitter;
    }

    /// <summary>
    /// 숲을 준비할 때 _manager가 속한 최상위 오브젝트 아래의 관리자와 풀을 찾아 둔다. 나무 수만큼 훑게 되므로 원정 도중에 부르지 않는다.
    /// 찾은 것은 살아 있는 동안 다시 찾지 않는다.
    /// </summary>
    public static void Find(InDungeonObjectManager _manager)
    {
        if (null == _manager) return;

        EnsureLists();
        Transform installer = _manager.transform.root;
        if (null == dungeonVfx) dungeonVfx = installer.GetComponentInChildren<InDungeonVFXManager>(true);
        if (null == particles) particles = installer.GetComponentInChildren<EnvironmentParticleSystem>(true);
        if (null == environmentObjects) environmentObjects = installer.GetComponentInChildren<EnvironmentObjManager>(true);
        if (null == sawmill) sawmill = installer.GetComponentInChildren<LogProcessingManager>(true);
        if (null == logItems) logItems = installer.GetComponentInChildren<LogItemController>(true);
        if (null == tiles) tiles = installer.GetComponentInChildren<TileMapGenerator>(true);
        // 흑백 대상 태그를 가진 풀은 설치 프리팹에만 있어 준비 뒤에 생기는 풀은 보지 않아도 된다
        if (0 == pools.Count || null == pools[0]) installer.GetComponentsInChildren(true, pools);
    }

    /// <summary>
    /// _manager가 속한 원정의 표시를 시작한다. 관리자는 Find가 찾아 둔 것을 쓰고, 훑을 루트는 첫 Tick에서 모은다(숲의 연출이 모두 만들어진 뒤).
    /// </summary>
    public static void Begin(InDungeonObjectManager _manager)
    {
        Restore();
        if (null == _manager) return;

        Find(_manager); // 준비 때 찾아 두었으면 아무것도 찾지 않는다
        sourceIndex = 0;
        childIndex = -1;
        bSourcesReady = false;
        bMarking = true;
    }

    /// <summary>훑기를 한 프레임만큼 잇는다.</summary>
    public static void Tick()
    {
        if (false == bMarking) return;
        if (false == bSourcesReady)
        {
            CollectSources();
            bSourcesReady = true;
            return;
        }

        int budget = ChildrenPerFrame;
        while (0 < budget && sourceIndex < sources.Count)
        {
            Source source = sources[sourceIndex];
            if (null == source.root || source.root.childCount <= childIndex)
            {
                sourceIndex++;
                childIndex = -1;
                continue;
            }

            if (0 <= childIndex) VisitChild(source.root.GetChild(childIndex), source.pick);
            else if (Pick.All == source.pick) VisitSelf(source.root);
            childIndex++;
            budget--;
        }
    }

    /// <summary>찾아 둔 루트를 처음부터 다시 훑는다. 원정 도중 풀에 새로 생긴 것을 표시한다.</summary>
    public static void Rescan()
    {
        if (false == bMarking) return;
        if (true == bSourcesReady) AddPools(); // 시작할 때 비어 있던 풀이 그동안 채워졌을 수 있다
        sourceIndex = 0;
        childIndex = -1;
    }

    /// <summary>표시한 렌더러를 원래 값으로 되돌리고 훑기를 멈춘다.</summary>
    public static void Restore()
    {
        bMarking = false;
        if (null == marks) return;

        for (int i = 0; i < marks.Count; i++)
        {
            if (null != marks[i].renderer) marks[i].renderer.renderingLayerMask = marks[i].original;
        }
        marks.Clear();
        sources.Clear();
        poolNames.Clear();
        poolPicks.Clear();
    }

    private static void EnsureLists()
    {
        if (null != marks) return;

        marks = new List<Marked>(MarkCapacity);
        sources = new List<Source>(64);
        emitterParts = new List<Renderer>(256);
        found = new List<Renderer>(1024);
        sceneRoots = new List<GameObject>(64);
        pools = new List<VFXComponent>(8);
        poolNames = new HashSet<string>();
        poolPicks = new Dictionary<Transform, bool>(1024);
    }

    private static void CollectSources()
    {
        for (int i = emitterParts.Count - 1; 0 <= i; i--)
        {
            if (null == emitterParts[i]) emitterParts.RemoveAt(i);
            else Mark(emitterParts[i]);
        }

        // 앞의 것부터 훑으므로 큰 타일맵 생성기가 마지막이다
        AddSource(dungeonVfx, Pick.DungeonVfx);
        AddPools();
        AddSource(particles, Pick.All);
        AddSource(environmentObjects, Pick.All);
        AddSource(sawmill, Pick.All);
        AddSource(logItems, Pick.All);
        AddStageRoots();
        AddSource(tiles, Pick.All);
    }

    private static void AddSource(Component _owner, Pick _pick)
    {
        if (null != _owner) sources.Add(new Source { root = _owner.transform, pick = _pick });
    }

    // 만들어 둔 것이 없는 풀은 건드리지 않는다(설정을 물으면 풀이 만들어진다)
    private static void AddPools()
    {
        for (int i = 0; i < pools.Count; i++)
        {
            VFXComponent pool = pools[i];
            if (null == pool || 0 == pool.transform.childCount || true == HasSource(pool.transform)) continue;

            sources.Add(new Source { root = pool.transform, pick = Pick.Pool });
            poolPicks.Clear();
            for (int t = 0; t < PoolTags.Length; t++)
            {
                if (true == pool.TryGetPoolConfig(PoolTags[t], out ParticleSystem prefab, out _)) poolNames.Add(prefab.name + "(Clone)");
            }
        }
    }

    private static bool HasSource(Transform _root)
    {
        for (int i = 0; i < sources.Count; i++)
        {
            if (_root == sources[i].root) return true;
        }
        return false;
    }

    // 숲의 분위기 연출은 씬 최상위의 [Stage…] 오브젝트다. 과열 폭발은 스킬이라 제외한다
    private static void AddStageRoots()
    {
        for (int s = 0; s < UnityEngine.SceneManagement.SceneManager.sceneCount; s++)
        {
            Scene scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(s);
            if (false == scene.isLoaded) continue;

            scene.GetRootGameObjects(sceneRoots);
            for (int i = 0; i < sceneRoots.Count; i++)
            {
                string rootName = sceneRoots[i].name;
                if (false == rootName.StartsWith("[Stage", System.StringComparison.Ordinal) || "[StageOverheatBurst]" == rootName) continue;

                sources.Add(new Source { root = sceneRoots[i].transform, pick = Pick.All });
            }
            sceneRoots.Clear();
        }
    }

    private static void VisitSelf(Transform _root)
    {
        if (true == _root.TryGetComponent(out Renderer renderer)) Mark(renderer);
    }

    private static void VisitChild(Transform _child, Pick _pick)
    {
        if (Pick.DungeonVfx == _pick && false == IsGrayDungeonVfx(_child)) return;
        if (Pick.Pool == _pick && false == IsGrayPoolItem(_child)) return;

        _child.GetComponentsInChildren(true, found);
        for (int i = 0; i < found.Count; i++) Mark(found[i]);
        found.Clear();
    }

    private static bool IsGrayDungeonVfx(Transform _child)
    {
        return true == _child.TryGetComponent(out TreeTransformVFX _)
            || true == _child.TryGetComponent(out VFX_GemTierBurst _)
            || true == _child.TryGetComponent(out VFX_GemLogTrail _)
            || true == _child.TryGetComponent(out VFX_GemLogPickup _)
            || true == _child.TryGetComponent(out ConstellationDottedLine _);
    }

    // 이름을 읽으면 할당이 생기므로 풀 항목마다 한 번만 읽는다
    private static bool IsGrayPoolItem(Transform _child)
    {
        if (true == poolPicks.TryGetValue(_child, out bool bGray)) return bGray;

        bGray = poolNames.Contains(_child.name);
        poolPicks.Add(_child, bGray);
        return bGray;
    }

    private static void Mark(Renderer _renderer)
    {
        if (0 != (NGPlusAxeDanceGrayPass.GrayObjectLayers & (1 << _renderer.gameObject.layer))) return;

        uint mask = _renderer.renderingLayerMask;
        if (0u != (mask & GrayRenderingLayer)) return;

        marks.Add(new Marked { renderer = _renderer, original = mask });
        _renderer.renderingLayerMask = (mask & ~DefaultRenderingLayer) | GrayRenderingLayer;
    }
}
