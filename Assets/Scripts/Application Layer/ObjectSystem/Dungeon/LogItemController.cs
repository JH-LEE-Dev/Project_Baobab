using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

public class LogItemController : MonoBehaviour, ILogItemControllerCH, ILogItemAuraProvider, ILogSpeciesImprovementProvider
{
    public event Action<Item> LogItemAcquiredEvent;

    // 외부 의존성
    [SerializeField] private LogItem logItemPrefab;
    [SerializeField] private LogItemTypeDataBase logItemTypeDataBase;
    [SerializeField] private List<LogDropCntData> logDropCntDatas;

    [Header("Gem Aura")]
    [Tooltip("보석 등급 원목이 드랍될 때 붙는 아우라. LogState별로 프리셋 프리팹을 연결한다.")]
    [SerializeField] private List<LogStateAuraData> logStateAuraDatas;
    [SerializeField] private int auraPoolDefaultCapacity = 8;
    [SerializeField] private int auraPoolMaxSize = 64;

    private Dictionary<LogState, IObjectPool<ItemAuraEffectController>> auraPools;
    // TreeGrade.Fascinating 이상인 나무는 종류(TreeType)와 무관하게 이 범위로 드랍 개수가 고정된다.
    [SerializeField] private int highGradeDropCntMin = 4;
    [SerializeField] private int highGradeDropCntMax = 7;

    // 내부 의존성
    private IObjectPool<LogItem> logPool;
    // 최적화: 인덱스 기반 관리로 HashSet 제거
    private List<LogItem> activeItemsList = new List<LogItem>(256); // 마스터 리스트 (컬링 그룹용)
    private List<LogItem> activeItemsForUpdate = new List<LogItem>(256); // 업데이트 리스트 (가시성 기준)

    [Header("Optimization")]
    [SerializeField] private bool enableCulling = true;
    [SerializeField] private float cullingUpdateInterval = 0.05f;
    private float cullingUpdateTimer = 0f;
    private CullingGroup cullingGroup;
    private BoundingSphere[] spheres;

    private IInventoryChecker inventoryChecker;

    private ICharacter character;

    private ITilemapDataProvider tilemapDataProvider;

    // "수종 개량" 특성이 변환 목표(지역 최고 수종)를 물어볼 곳.
    private IDensityProvider densityProvider;
    // 물 타일 폴백 시 "몇 월드 유닛 = 1타일"인지 알아야 해서, 실제 그리드 셀 크기를 한 번만 계산해 캐싱한다.
    // Initialize() 시점엔 아직 던전 타일맵이 생성되기 전이라 여기서는 측정할 수 없고, 나무가 실제로
    // 존재하는(= 맵 생성이 끝난) SpawnLogItem 최초 호출 시점에 지연 계산한다.
    private float tileWorldSize = 1f;
    private bool tileWorldSizeMeasured = false;

    // 나무가 한 프레임에 여러 그루 쓰러지면(충격파 한 번에 8~11그루 등) 원목 수십 개를 풀에서 꺼내 날리는 일이 그 프레임에 몰린다
    // (그루당 0.14~0.19ms, 쓰러질 때 드는 시간의 절반 가까이). 한 프레임에 MaxLogSpawnsPerFrame개까지만 그 자리에서 날리고,
    // 넘는 분량은 날릴 값을 적어 줄을 세웠다가 다음 프레임들에 순서대로 날린다(SpawnLogItem, FlushPendingLogSpawns).
    // 난수는 줄을 세우든 아니든 쓰러지는 순간에 예전과 같은 순서로 뽑으므로 난수 흐름은 그대로이고, 한도 안인 프레임은 예전과 완전히 같다.
    private struct PendingLogSpawn
    {
        public LogItemTypeData typeData;
        public LogState logState;
        public Vector3 startPos;
        public Vector3 endPos;
        public float height;
        public float rotation;
        public float heightScale;
        public bool bVanish;
    }

    // 나무 네 그루 분량쯤(그루당 4~7개). 이보다 많이 쓰러지는 프레임에만 다음 프레임으로 넘어간다.
    private const int MaxLogSpawnsPerFrame = 24;
    private readonly Queue<PendingLogSpawn> pendingLogSpawns = new Queue<PendingLogSpawn>(128);
    private int logSpawnFrame = -1;
    private int logSpawnsThisFrame = 0;

    private VFXComponent vfxComponent;

    [Header("Skill Attribute")]
    private float jackPotChance = 0f;
    private float jackPotAmount = 2f;

    // "수종 개량" 특성. 켜지면 습득하는 모든 원목이 현재 지역에서 가장 가치가 높은 수종으로 바뀐다.
    private bool bSpeciesImprovement = false;

    // 보석 나무는 원목 대신 원석을 떨어뜨리므로, 같은 잭팟 스킬이 원석에도 그대로 적용되어야 한다.
    // 스킬 커맨드는 이 컨트롤러 하나만 바라보므로(ILogItemCH), 값은 여기에 두고 ItemManager가 읽어 전달한다.
    public float JackPotChance => jackPotChance;
    public float JackPotAmount => jackPotAmount;

    public void Initialize(IInventoryChecker _inventoryChecker, ICharacter _character, IEnvironmentProvider _environmentProvider)
    {
        inventoryChecker = _inventoryChecker;
        character = _character;
        // 핫패스에서 매번 집합체를 거치지 않도록 필요한 프로바이더만 꺼내 들고 있는다.
        tilemapDataProvider = _environmentProvider != null ? _environmentProvider.tilemapDataProvider : null;
        densityProvider = _environmentProvider != null ? _environmentProvider.densityProvider : null;
        tileWorldSizeMeasured = false;

        vfxComponent = GetComponent<VFXComponent>();
        vfxComponent.Initialize();

        BuildAuraPools();

        logPool = new ObjectPool<LogItem>(
            createFunc: TakeOrCreateLogItem,
            actionOnGet: OnGetLogItem,
            actionOnRelease: OnReleaseLogItem,
            actionOnDestroy: OnDestroyLogItem,
            collectionCheck: PoolSettings.CollectionCheck,
            defaultCapacity: 200,
            maxSize: 1000 // 최적화: 나무가 많은 게임 특성상 풀 크기를 넉넉하게 설정
        );
    }

    /// <summary>
    /// Initialize() 시점엔 캐릭터가 아직 스폰되기 전이라 null이 들어온다. 캐릭터 스폰 이후
    /// ItemManager.SetCharacter를 통해 뒤늦게 주입받는다. SpawnLogItem에서 LogItem마다 이 값을
    /// 넘겨주므로, 나무가 죽기 전(= 첫 LogItem 스폰 전)에만 채워지면 충분하다.
    /// </summary>
    public void SetCharacter(ICharacter _character)
    {
        character = _character;
    }

    /// <summary>
    /// 던전 준비 중에 풀에 쉬고 있는 원목이 PrewarmLogItemCount개가 되도록 미리 만들어 둔다.
    ///
    /// ObjectPool은 defaultCapacity만큼 미리 만들지 않고, 비었을 때마다 그 자리에서 Instantiate한다. 이 풀은 게임 내내
    /// 살아 있어서 "바닥 + 날아가는 원목 수"가 지금까지의 최고치를 넘는 순간마다 전투 중에 프리팹을 새로 만들었다.
    /// 충격파·회오리 베기로 수십 그루가 한꺼번에 쓰러지면 그 프레임에 수십~수백 개가 생성된다.
    ///
    /// 여기서 만드는 원목은 전투 중에 새로 만들어졌을 원목과 같다(같은 CreateLogItem). 차이는 만드는 시점뿐이다.
    /// 만든 즉시 풀에 넣으므로 한 프레임도 보이지 않고, Launch 전이라 충돌 시스템에도 등록되지 않는다(LogItem.OnEnable).
    /// 활성 목록(activeItemsList/activeItemsForUpdate)을 거치지 않으므로 다른 원목들의 순서에도 영향이 없다.
    /// </summary>
    public void PrewarmPool()
    {
        if (logPool == null) return;

        using var _profile = ChopProfilerMarkers.LogPoolPrewarm.Auto();

        int need = PrewarmLogItemCount - logPool.CountInactive;
        for (int i = 0; i < need; i++)
        {
            logPool.Release(CreateLogItem());
        }

        // 풀에 넣는 수(위)는 그대로 두고, 그보다 더 필요해질 원목은 여유분 줄에 만들어 둔다(아래 [여유분] 참고).
        bReserveEnabled = true;
        FillReserve(PrewarmReserveLogItemCount, int.MaxValue);

        PrewarmAuraPools();
    }

    /// <summary>
    /// 보석 등급 원목 아우라 풀도 등급마다 auraPoolDefaultCapacity개가 쉬고 있도록 미리 만들어 둔다. 원목 풀과 같은 이유로,
    /// 바닥의 보석 원목 수가 최고치를 넘을 때마다 전투 중에 아우라 프리팹을 새로 만들던 것을 던전 준비로 옮긴다.
    ///
    /// 풀의 Get/Release를 그대로 쓴다(별 등장 아우라의 미리 만들기와 같은 방식). 꺼낸 동안 동시에 들고 있어야 서로 다른
    /// 인스턴스가 생긴다. 꺼낸 아우라는 같은 호출 안에서 반납되므로 한 프레임도 그려지지 않고, 반납은 평소처럼 컨트롤러 아래로
    /// 되돌리고 끈다(OnReleaseAura). 이미 쉬고 있던 아우라가 함께 꺼내졌다 반납되는 것은 평소 재사용과 같은 경로다.
    /// </summary>
    private void PrewarmAuraPools()
    {
        if (auraPools == null) return;

        int target = Mathf.Min(auraPoolDefaultCapacity, auraPoolMaxSize);
        if (target <= 0) return;

        foreach (IObjectPool<ItemAuraEffectController> pool in auraPools.Values)
        {
            if (pool.CountInactive >= target) continue;

            auraPrewarmBuffer.Clear();
            for (int i = 0; i < target; i++)
            {
                auraPrewarmBuffer.Add(pool.Get());
            }

            for (int i = auraPrewarmBuffer.Count - 1; i >= 0; i--)
            {
                pool.Release(auraPrewarmBuffer[i]);
            }

            auraPrewarmBuffer.Clear();
        }
    }

    private readonly List<ItemAuraEffectController> auraPrewarmBuffer = new List<ItemAuraEffectController>(8);

    // 미리 만들어 둘 원목 수. 풀 상한(maxSize 1000)보다 작아야 한다. 넉넉할수록 전투 중 생성이 줄지만 던전 준비 시간과
    // 메모리가 늘어난다. 이미 앞선 원정에서 이만큼 쓰고 돌려받았다면 아무것도 만들지 않는다.
    private const int PrewarmLogItemCount = 300;

    public void SetupCullingGroup()
    {
        if (!enableCulling) return;

        if (cullingGroup == null)
        {
            cullingGroup = new CullingGroup();
            cullingGroup.onStateChanged = OnCullingStateChanged;
        }

        cullingGroup.targetCamera = Camera.main;
        spheres = new BoundingSphere[1000];
        cullingGroup.SetBoundingSpheres(spheres);
    }

    private void OnCullingStateChanged(CullingGroupEvent _ev)
    {
        if (!enableCulling) return;
        if (_ev.index >= activeItemsList.Count) return;

        bool isVisible = _ev.isVisible;
        UpdateItemVisibility(activeItemsList[_ev.index], isVisible);
    }

    private void UpdateItemVisibility(LogItem _item, bool _isVisible)
    {
        if (_item.gameObject.activeSelf != _isVisible)
        {
            _item.gameObject.SetActive(_isVisible);
        }

        if (_isVisible)
        {
            if (_item.UpdateIndex == -1 && _item.IsMoving)
            {
                _item.UpdateIndex = activeItemsForUpdate.Count;
                activeItemsForUpdate.Add(_item);
                _item.bCanGetSortingOrder = true;
            }
        }
        else
        {
            int idx = _item.UpdateIndex;
            if (idx != -1)
            {
                int lastIdx = activeItemsForUpdate.Count - 1;
                if (idx != lastIdx)
                {
                    LogItem lastItem = activeItemsForUpdate[lastIdx];
                    activeItemsForUpdate[idx] = lastItem;
                    lastItem.UpdateIndex = idx;
                }
                activeItemsForUpdate.RemoveAt(lastIdx);
                _item.UpdateIndex = -1;
                _item.bCanGetSortingOrder = false;
            }
        }
    }

    // [여유분] 풀이 비어 새 원목이 필요해지면 예전에는 그 순간에 만들었다(대량 벌목 프레임에 수십 개, 2.4~5.6ms. 실측 2026-11-24~25).
    // 이제는 미리 만들어 둔 여유분에서 먼저 만든 것부터 꺼낸다(TakeOrCreateLogItem). n번째로 만든 원목이 n번째로 처음 쓰이는 것은
    // 예전과 같고 만드는 시점만 앞당겨진다. 여유분은 던전 준비 때 PrewarmReserveLogItemCount개를 만들고, 전투 중에
    // ReserveLogItemCount 아래로 내려가면 프레임마다 TopUpLogItemsPerFrame개씩 다시 채운다(한 프레임에 몰아서 만들지 않는다).
    // 여유분의 원목은 꺼 둔 채로 두며 활성 목록·풀을 거치지 않는다. 풀에서 꺼낼 때 켜지는 것은 미리 만든 원목(PrewarmPool)과 같다.
    private const int PrewarmReserveLogItemCount = 400;
    private const int ReserveLogItemCount = 160;
    private const int TopUpLogItemsPerFrame = 6;
    private readonly Queue<LogItem> reserveItems = new Queue<LogItem>(PrewarmReserveLogItemCount);
    private bool bReserveEnabled;

    // 여유분이 _target개가 될 때까지 최대 _maxCreate개를 만든다.
    private void FillReserve(int _target, int _maxCreate)
    {
        int need = _target - reserveItems.Count;
        if (_maxCreate < need) need = _maxCreate;

        for (int i = 0; i < need; i++)
        {
            LogItem item = CreateLogItem();
            item.gameObject.SetActive(false);
            reserveItems.Enqueue(item);
        }
    }

    // 풀이 비었을 때 불리는 생성 함수. 여유분이 있으면 먼저 만든 것부터 내주고, 없으면 예전처럼 그 자리에서 만든다.
    private LogItem TakeOrCreateLogItem()
    {
        while (0 < reserveItems.Count)
        {
            LogItem item = reserveItems.Dequeue();
            if (item != null) return item;
        }

        return CreateLogItem();
    }

    private void Update()
    {
        if (true == bReserveEnabled && reserveItems.Count < ReserveLogItemCount) FillReserve(ReserveLogItemCount, TopUpLogItemsPerFrame);

        // 앞선 프레임에서 한도를 넘어 줄을 세워 둔 원목을 날린다(아래 갱신 루프가 이번 프레임부터 움직인다).
        if (0 < pendingLogSpawns.Count) FlushPendingLogSpawns();

        float deltaTime = Time.deltaTime;

        // 최적화: 가시 영역 내의 아이템만 업데이트
        if (activeItemsForUpdate.Count > 0)
        {
            using var _profile = PickupProfilerMarkers.LogItemsUpdate.Auto();

            // 이 루프 안에서 원목이 한꺼번에 습득되면 인벤토리 UI가 개수만큼 같은 갱신을 되풀이한다. 루프를 구간으로
            // 표시해 두면 UI가 결과가 같은 갱신을 구간 끝에서 한 번에 처리한다(ItemPickupBatch 참고).
            ItemPickupBatch.Begin();
            // 본편 숲: 이 루프 안에서만 날아가는 원목의 정렬 순서 갱신을 몇 프레임에 한 번으로 늦춘다(LogItem.FlyingSortInterval). 로그라이크는 매 프레임 그대로.
            LogItem.bFlyingSortLagScope = false == GameModeContext.IsRoguelike;

            try
            {
                // ManualUpdate 중 아이템이 해제(Release)되어 리스트가 변형될 수 있으므로 역순 순회
                for (int i = activeItemsForUpdate.Count - 1; i >= 0; i--)
                {
                    activeItemsForUpdate[i].ManualUpdate(deltaTime);
                }
            }
            finally
            {
                LogItem.bFlyingSortLagScope = false;
                ItemPickupBatch.End();
            }
        }

        // 컬링 구체 위치 업데이트 (스로틀링) - 마스터 리스트 기반
        if (enableCulling && cullingGroup != null && activeItemsList.Count > 0)
        {
            cullingUpdateTimer += deltaTime;
            if (cullingUpdateTimer >= cullingUpdateInterval)
            {
                UpdateCullingSpheres();
                cullingUpdateTimer = 0f;
            }
        }
    }

    private void UpdateCullingSpheres()
    {
        int count = activeItemsForUpdate.Count;
        for (int i = 0; i < count; i++)
        {
            var item = activeItemsForUpdate[i];
            if (item.IsMoving && item.PoolIndex != -1)
            {
                spheres[item.PoolIndex].position = item.transform.position;
            }
        }
    }

    private void RefreshCullingGroup()
    {
        if (!enableCulling || cullingGroup == null) return;

        int count = activeItemsList.Count;
        cullingGroup.SetBoundingSpheres(spheres);
        cullingGroup.SetBoundingSphereCount(count);

        for (int i = 0; i < count; i++)
        {
            UpdateItemVisibility(activeItemsList[i], cullingGroup.IsVisible(i));
        }
    }

    private void LogItemAcquired(LogItem _item)
    {
        using var _profile = PickupProfilerMarkers.LogAcquired.Auto();

        if (_item.CustomAcquirer != null)
        {
            // NPC 등 특정 소비자가 지정된 경우, 전역(플레이어) 이벤트 체인을 타지 않고 직접 귀속시킨다
            // (진동도 여기서는 울리지 않는다 - 손에 잡히는 것은 캐릭터가 주울 때뿐이어야 한다)
            _item.CustomAcquirer.ItemAcquired(_item);
        }
        else
        {
            // 캐릭터가 필드 위 원목을 주운 순간 (아주 짧은 톡 하는 진동)
            Rumble.Play(EHapticEvent.ItemPickup);

            LogItemAcquiredEvent?.Invoke(_item);
        }

        TryReleaseLogItem(_item);
    }

    private LogItem CreateLogItem()
    {
        using var _profile = ChopProfilerMarkers.CreateLogItem.Auto();

        LogItem newItem = Instantiate(logItemPrefab, transform);
        newItem.LogItemAcquired -= LogItemAcquired;
        newItem.LogItemAcquired += LogItemAcquired;

        newItem.LogItemActivatedEvent -= LogItemActivated;
        newItem.LogItemActivatedEvent += LogItemActivated;

        newItem.LogItemDeActivatedEvent -= LogItemDeActivated;
        newItem.LogItemDeActivatedEvent += LogItemDeActivated;

        newItem.SetVfxComponent(vfxComponent);
        newItem.SetAuraProvider(this);
        newItem.SetSpeciesImprovementProvider(this);

        return newItem;
    }

    /// <summary>
    /// 이미 풀에 들어가 있는 항목을 다시 반환하지 않도록 막고 반환한다. 반환이 실제로
    /// 일어났으면 true. IsPooled는 풀의 actionOnGet/actionOnRelease에서만 갱신된다.
    /// </summary>
    private bool TryReleaseLogItem(LogItem _item)
    {
        if (_item == null || _item.IsPooled) return false;

        logPool.Release(_item);
        return true;
    }

    private void OnGetLogItem(LogItem _item)
    {
        _item.IsPooled = false;
        // 최적화: 마스터 리스트 추가 및 인덱스 설정 (O(1))
        _item.PoolIndex = activeItemsList.Count;
        activeItemsList.Add(_item);

        // BoundingSphere 즉시 동기화
        if (enableCulling)
        {
            if (spheres == null)
            {
                spheres = new BoundingSphere[1000];
                if (cullingGroup != null) cullingGroup.SetBoundingSpheres(spheres);
            }

            if (spheres.Length <= _item.PoolIndex)
            {
                Array.Resize(ref spheres, Mathf.Max(spheres.Length * 2, _item.PoolIndex + 1));
                if (cullingGroup != null) cullingGroup.SetBoundingSpheres(spheres);
            }
            spheres[_item.PoolIndex] = new BoundingSphere(_item.transform.position, 1f);
        }

        if (enableCulling && cullingGroup != null)
        {
            cullingGroup.SetBoundingSphereCount(activeItemsList.Count);
            // 즉시 가시성 체크하여 활성화 및 업데이트 등록 여부 결정
            UpdateItemVisibility(_item, cullingGroup.IsVisible(_item.PoolIndex));
        }
        else
        {
            _item.gameObject.SetActive(true);
            // 컬링이 꺼져 있거나 컬링 그룹이 없으면 무조건 업데이트 리스트에 추가
            _item.UpdateIndex = activeItemsForUpdate.Count;
            activeItemsForUpdate.Add(_item);
            _item.bCanGetSortingOrder = true;
        }

        _item.ResetItem();

        // 이 풀의 원목은 던전 바닥에 떨어져 플레이어가 주워야 하므로 bDrop이 반드시 true여야 한다
        // (LogItem.SetSuckTarget이 state==Dropped / bDrop / bCanAcquired 세 조건을 모두 본다).
        //
        // 지금까지는 이 풀이 IsDropItem을 한 번도 호출하지 않아 필드 기본값(true)이 유지되는 데
        // 기대고 있었다. 그건 "이 풀에 다른 사용처의 아이템이 절대 섞이지 않는다"는 전제에 기댄
        // 안전성이라(다른 풀들은 전부 IsDropItem(false)로 쓴다), 전제가 깨지면 bDrop이 false인 채로
        // 바닥에 떨어져 영영 주울 수 없는 원목이 된다. 여기서 명시적으로 못 박는다.
        //
        // ResetItem()에 넣지 않은 이유: ResetItem()은 Get 시점에 불리는데, 벨트/재단기 쪽
        // (LogInBelt/LogCutter/LogProcessingManager)은 생성 시 설정된 IsDropItem(false)에 의존하고
        // Get 이후 다시 설정하지 않아, 거기서 되돌리면 마을 가공 동작까지 바뀐다.
        _item.IsDropItem(true);
    }

    private void OnReleaseLogItem(LogItem _item)
    {
        using var _profile = PickupProfilerMarkers.LogPoolRelease.Auto();

        _item.IsPooled = true;
        // 빌려간 아우라를 여기서 바로 회수한다. ResetItem은 다음 획득 때 호출되므로,
        // 그때까지 기다리면 풀에서 쉬고 있는 원목들이 아우라를 붙든 채로 남는다.
        _item.ReleaseGemAura();

        // 반짝임 파티클도 같은 이유로 여기서 회수한다. 자식으로 매달린 채 부모가 꺼지면
        // 파티클의 activeSelf는 true로 남아 VFX 풀이 "사용 중"으로 오인하고, 그 인스턴스는
        // 영영 재사용되지 못한 채 누수된다.
        _item.StopGemShiny();

        // 최적화: 업데이트 리스트에서 제거
        UpdateItemVisibility(_item, false);

        // 최적화: 마스터 리스트에서 Swap-with-last 방식을 이용한 제거 (O(1))
        int idx = _item.PoolIndex;
        if (idx != -1 && idx < activeItemsList.Count)
        {
            int lastIdx = activeItemsList.Count - 1;
            if (idx != lastIdx)
            {
                LogItem lastItem = activeItemsList[lastIdx];
                activeItemsList[idx] = lastItem;
                lastItem.PoolIndex = idx;
                if (enableCulling && spheres != null) spheres[idx] = spheres[lastIdx];
            }
            activeItemsList.RemoveAt(lastIdx);
            _item.PoolIndex = -1;

            if (enableCulling && cullingGroup != null)
            {
                cullingGroup.SetBoundingSphereCount(activeItemsList.Count);
            }
        }

        _item.gameObject.SetActive(false);
    }

    private void OnDestroyLogItem(LogItem _item)
    {
        _item.LogItemAcquired -= LogItemAcquired;
        _item.LogItemActivatedEvent -= LogItemActivated;
        _item.LogItemDeActivatedEvent -= LogItemDeActivated;

        OnReleaseLogItem(_item);
        Destroy(_item.gameObject);
    }

    /// <summary>
    /// 타운 귀환(DropAllItem/Off로드 탑승) 확정 시점에 호출한다. 이미 캐릭터를 향해 흡입(Sucking) 중이던
    /// 아이템은 습득 처리 없이 그대로 풀로 반환해 자연스럽게 사라지게 하고, 아직 흡입을 시작하지 않은
    /// 아이템(흡입 대상으로 예약만 된 상태 포함)은 bCanAcquired를 꺼서 더 이상 습득되지 않도록 막는다.
    /// </summary>
    public void CancelActiveSucking()
    {
        for (int i = activeItemsList.Count - 1; i >= 0; i--)
        {
            LogItem item = activeItemsList[i];

            if (item.MoveState == ItemMoveState.Sucking)
            {
                TryReleaseLogItem(item);
            }
            else
            {
                item.SetbCanAcquired(false);
            }
        }
    }

    public void ClearAll()
    {
        // 아직 날리지 않은 원목은 바닥에 떨어진 채 치워지는 원목과 마찬가지로 버린다.
        pendingLogSpawns.Clear();

        int count = activeItemsList.Count;
        if (count == 0) return;

        for (int i = count - 1; i >= 0; i--)
        {
            TryReleaseLogItem(activeItemsList[i]);
        }

        activeItemsList.Clear();
        activeItemsForUpdate.Clear();

        if (enableCulling && cullingGroup != null)
        {
            cullingGroup.SetBoundingSphereCount(0);
        }
    }

    /// <param name="_heightScale">원목이 튀는 높이 배율. 보석 나무가 쓰러질 때 단계별로 더 높이 튀게 한다(1이면 예전과 같다).
    /// 비행 시간이 높이에 따라 늘지 않도록 시간 배율을 1/√배율로 같이 넘겨, 착지 시각·자리는 그대로이고 포물선만 높아진다.</param>
    /// <param name="_launched">null이 아니면 이번에 튄 원목을 담아 준다(보석 원목 잔광 꼬리가 따라갈 때).</param>
    /// <param name="_gradeOverride">None이 아니면 나무 등급 대신 이 등급으로 원목 종류·개수를 정한다
    /// (보석 나무가 다음 단계로 변할 때 직전 단계의 원목을 떨어뜨리는 용도). 기본 None이면 예전과 같다.</param>
    /// <param name="_bVanish">true면 개수·궤적·난수는 그대로 날리되 아웃라인과 함께 공중에서 흐려져 착지 전에 사라지고 풀로 돌아간다
    /// (줍지 못하는 연출 전용 - 로그라이크 벌목). 기본 false면 예전과 같다.</param>
    public void SpawnLogItem(TreeObj _treeObj, float _multiplier, float _heightScale = 1f, List<LogItem> _launched = null, TreeGrade _gradeOverride = TreeGrade.None, bool _bVanish = false)
    {
        using var _profile = ChopProfilerMarkers.SpawnLogs.Auto();

        if (!tileWorldSizeMeasured)
        {
            MeasureTileWorldSize();
        }

        TreeData treeData = _treeObj.treeData;
        TreeGrade dropGrade = TreeGrade.None != _gradeOverride ? _gradeOverride : treeData.grade;
        LogState logType = GetLogStateFromTreeGrade(dropGrade);

        // 이 수종의 원목 데이터가 없으면 드랍할 수 없다. 가드가 없던 시절에는 아래 루프 한가운데서
        // info.color가 NRE를 내며 드랍이 통째로 끊겼는데, 원인이 "데이터베이스에 행 하나 누락"이라
        // 스택만 보고는 알아채기 어려웠다. 수종을 새로 추가하면서 빠뜨리는 실수를 로그로 잡는다.
        // (수종 개량 쪽 조회도 같은 이유로 반환값 null을 확인한다)
        LogItemTypeData typeData = logItemTypeDataBase.Get(treeData.type);
        if (typeData == null)
        {
            Debug.LogError($"[LogItemController] {treeData.type}의 원목 데이터가 LogItemTypeDataBase에 없습니다. 드랍을 건너뜁니다.");
            return;
        }

        int minCnt, maxCnt;
        if (dropGrade >= TreeGrade.Fascinating)
        {
            minCnt = highGradeDropCntMin;
            maxCnt = highGradeDropCntMax;
        }
        else
        {
            LogDropCntData dropCntData = GetDropCntData(treeData.type);
            minCnt = dropCntData.minCnt;
            maxCnt = dropCntData.maxCnt;
        }

        int spawnCount = Mathf.RoundToInt(UnityEngine.Random.Range(minCnt, maxCnt + 1) * _multiplier);

        if (UnityEngine.Random.value < jackPotChance)
        {
            spawnCount = Mathf.RoundToInt(spawnCount * jackPotAmount);
        }

        Vector3 spawnPos = _treeObj.transform.position;

        // 보석 등급 원목이 생성되는 순간의 전용 효과음.
        // 원목 하나마다 재생하면 4~7개가 겹쳐 뭉개지므로 드랍 묶음당 한 번만 울린다.
        if (logType > LogState.Normal && spawnCount > 0)
        {
            Sound.Play(SoundID.NiceItem, spawnPos);

            // 효과음과 같은 이유로 진동도 드랍 묶음당 한 번만 울린다.
            // (원목 하나마다 울리면 4~7번이 겹쳐 한 덩어리로 뭉개진다)
            Rumble.Play(EHapticEvent.RareLogSpawn);
        }

        for (int i = 0; i < spawnCount; i++)
        {
            // 포물선 운동 설정. 난수는 원목을 지금 날리든 줄을 세우든 여기서 예전과 같은 순서로 뽑는다
            // (풀에서 꺼내기·초기화는 난수를 쓰지 않으므로 그 앞뒤 순서는 결과에 영향이 없다).
            Vector3 startPos = spawnPos;
            Vector2 randomDir = UnityEngine.Random.insideUnitCircle.normalized;
            float randomDist = UnityEngine.Random.Range(1.25f, 1.75f);
            Vector3 endPos = startPos + new Vector3(randomDir.x, randomDir.y * 0.5f, 0) * randomDist;

            // 물 타일에 착지하면 캐릭터가 접근할 수 없다. 나무 위치에 그대로 겹쳐 떨어지면 부자연스러우니,
            // 같은 방향으로 1타일 이내까지만 당겨서 한 번 더 확인하고, 그마저도 물이면 그때만 나무 위치로 대체한다
            if (tilemapDataProvider != null && tilemapDataProvider.IsWaterTile(tilemapDataProvider.WorldToCell(endPos)))
            {
                float pulledDist = Mathf.Min(randomDist, tileWorldSize * 0.9f);
                Vector3 pulledPos = startPos + new Vector3(randomDir.x, randomDir.y * 0.5f, 0) * pulledDist;

                endPos = tilemapDataProvider.IsWaterTile(tilemapDataProvider.WorldToCell(pulledPos)) ? spawnPos : pulledPos;
            }

            float height = UnityEngine.Random.Range(0.75f, 1.25f);

            float randomRotation = UnityEngine.Random.Range(1, 3) * 360f * (UnityEngine.Random.value > 0.5f ? 1f : -1f);

            // 날린 원목을 돌려받아야 하는 호출(보석 원목 잔광 꼬리)은 항상 그 자리에서 날린다.
            if (null == _launched && false == TryTakeLogSpawnSlot())
            {
                pendingLogSpawns.Enqueue(new PendingLogSpawn
                {
                    typeData = typeData,
                    logState = logType,
                    startPos = startPos,
                    endPos = endPos,
                    height = height,
                    rotation = randomRotation,
                    heightScale = _heightScale,
                    bVanish = _bVanish,
                });
                continue;
            }

            if (null != _launched) CountLogSpawn();

            LogItem logItem = LaunchLog(typeData, logType, startPos, endPos, height, randomRotation, _heightScale, _bVanish);
            _launched?.Add(logItem);
        }
    }

    // 원목 하나를 풀에서 꺼내 날린다(예전 SpawnLogItem 루프 안에서 하던 일 그대로).
    private LogItem LaunchLog(LogItemTypeData _typeData, LogState _logState, Vector3 _startPos, Vector3 _endPos, float _height, float _rotation, float _heightScale, bool _bVanish)
    {
        LogItem logItem = logPool.Get();

        logItem.transform.position = _startPos;
        logItem.Initialize(_typeData, _typeData.color, _logState, character);
        logItem.SetInventoryChecker(inventoryChecker);

        if (true == _bVanish)
        {
            // 줍지 못하는 연출 전용 원목: 다른 원목처럼 아웃라인을 켠 채 비행 중에 함께 흐려져 착지 전에 사라진다.
            // 사라진 순간 풀로 돌려준다(구독은 다음 Get의 ResetItem이 비운다).
            logItem.SetbCanAcquired(false);
            logItem.SetFadeAndVanish(true, true);
            logItem.LogItemVanishedEvent += LogItemVanished;
        }

        if (_heightScale > 0f && false == Mathf.Approximately(_heightScale, 1f))
        {
            logItem.Launch(_startPos, _endPos, _height * _heightScale, _rotation, 1f / Mathf.Sqrt(_heightScale));
        }
        else
        {
            logItem.Launch(_startPos, _endPos, _height, _rotation);
        }

        return logItem;
    }

    private void SyncLogSpawnFrame()
    {
        int frame = Time.frameCount;
        if (frame != logSpawnFrame)
        {
            logSpawnFrame = frame;
            logSpawnsThisFrame = 0;
        }
    }

    private void CountLogSpawn()
    {
        SyncLogSpawnFrame();
        ++logSpawnsThisFrame;
    }

    // 이번 프레임 한도 안이고 앞에 줄 선 원목이 없으면 자리를 하나 쓰고 true(그 자리에서 날린다). 아니면 false(줄을 세운다 - 순서 유지).
    private bool TryTakeLogSpawnSlot()
    {
        SyncLogSpawnFrame();

        if (0 < pendingLogSpawns.Count || MaxLogSpawnsPerFrame <= logSpawnsThisFrame) return false;

        ++logSpawnsThisFrame;
        return true;
    }

    private void FlushPendingLogSpawns()
    {
        SyncLogSpawnFrame();

        // 밀린 양이 많으면 한도를 그 절반까지 늘려, 계속 몰리는 구간에서도 두세 프레임 안에 따라잡는다.
        int limit = Mathf.Max(MaxLogSpawnsPerFrame, (pendingLogSpawns.Count + 1) / 2);

        while (0 < pendingLogSpawns.Count && logSpawnsThisFrame < limit)
        {
            PendingLogSpawn pending = pendingLogSpawns.Dequeue();
            ++logSpawnsThisFrame;
            LaunchLog(pending.typeData, pending.logState, pending.startPos, pending.endPos, pending.height, pending.rotation, pending.heightScale, pending.bVanish);
        }
    }

    // Initialize() 시점엔 던전 타일맵이 아직 생성 전이라 측정이 불가능하므로, 나무가 실제로 존재하는
    // (= 맵 생성이 끝난) 첫 SpawnLogItem 호출 시점에 한 번만 측정해 캐싱한다.
    private void MeasureTileWorldSize()
    {
        tileWorldSizeMeasured = true;

        if (tilemapDataProvider == null) return;

        Vector3Int originCell = tilemapDataProvider.WorldToCell(Vector3.zero);
        float measuredSize = Vector3.Distance(tilemapDataProvider.CellToWorld(originCell), tilemapDataProvider.CellToWorld(originCell + Vector3Int.right));
        if (measuredSize > 0f) tileWorldSize = measuredSize;
    }

    private LogDropCntData GetDropCntData(TreeType _type)
    {
        for (int i = 0; i < logDropCntDatas.Count; i++)
        {
            if (logDropCntDatas[i].treeType == _type)
            {
                return logDropCntDatas[i];
            }
        }

        // 기본값 반환 (데이터가 없을 경우)
        return new LogDropCntData { treeType = _type, minCnt = 2, maxCnt = 4 };
    }

    private LogState GetLogStateFromTreeGrade(TreeGrade _grade)
    {
        switch (_grade)
        {
            case TreeGrade.Normal: return LogState.Normal;
            case TreeGrade.Fascinating: return LogState.Fascinating;
            case TreeGrade.Advanced: return LogState.Advanced;
            case TreeGrade.Perfect: return LogState.Perfect;
            default: return LogState.Normal;
        }
    }

    public void ReturnToPool(LogItem _item)
    {
        TryReleaseLogItem(_item);
    }

    // 착지 전에 사라지는 원목(SpawnLogItem _bVanish)이 알파 0이 되어 소멸한 순간 풀로 돌려준다.
    private void LogItemVanished(LogItem _item)
    {
        _item.LogItemVanishedEvent -= LogItemVanished;
        TryReleaseLogItem(_item);
    }

    private void OnDestroy()
    {
        if (cullingGroup != null)
        {
            cullingGroup.onStateChanged = null;
            cullingGroup.Dispose();
            cullingGroup = null;
        }
    }

    private void LogItemActivated(LogItem _logItem)
    {
        if (_logItem.UpdateIndex == -1)
        {
            _logItem.UpdateIndex = activeItemsForUpdate.Count;
            activeItemsForUpdate.Add(_logItem);
            _logItem.bCanGetSortingOrder = true;
        }
    }

    private void LogItemDeActivated(LogItem _logItem)
    {
        int idx = _logItem.UpdateIndex;
        if (idx != -1)
        {
            int lastIdx = activeItemsForUpdate.Count - 1;
            if (idx != lastIdx)
            {
                LogItem lastItem = activeItemsForUpdate[lastIdx];
                activeItemsForUpdate[idx] = lastItem;
                lastItem.UpdateIndex = idx;
            }
            activeItemsForUpdate.RemoveAt(lastIdx);
            _logItem.UpdateIndex = -1;
            _logItem.bCanGetSortingOrder = false;
        }
    }

    public void IncreaseJackPotChance(float _amount)
    {
        //0~1의 값.
        jackPotChance = (_amount / 100f);
    }

    public void IncreaseJackPotAmount(float _amount)
    {
        jackPotAmount = _amount;
    }

    public void SetSpeciesImprovement(bool _boolean)
    {
        bSpeciesImprovement = _boolean;
    }

    // // 수종 개량 (ILogSpeciesImprovementProvider)

    TreeType ILogSpeciesImprovementProvider.GetImprovementFloor()
    {
        if (!bSpeciesImprovement || densityProvider == null) return TreeType.None;

        TreeType bestType = densityProvider.GetMostValuableTreeType();
        if (bestType == TreeType.None) return TreeType.None;

        // 밀도 데이터에만 있고 원목 데이터가 아직 없는 수종이면(데이터 누락) 개량이 일어나지 않으므로
        // 바닥 수종도 없는 것으로 친다. (LogItemTypeDataBase.Get은 인덱스 캐시라 할당 없이 O(1)다)
        if (logItemTypeDataBase == null || logItemTypeDataBase.Get(bestType) == null) return TreeType.None;

        return bestType;
    }

    void ILogSpeciesImprovementProvider.ApplySpeciesImprovement(LogItem _logItem)
    {
        if (_logItem == null) return;

        // 판정은 GetImprovementFloor 한 곳에만 둔다. 흡입 순서를 정하는 쪽도 같은 값을 보고 줄을
        // 세우므로, 두 곳의 규칙이 갈라지면 "비쌀 거라 예상하고 자리를 준 원목"과 "실제로 담기는
        // 원목"이 어긋난다.
        TreeType floor = ((ILogSpeciesImprovementProvider)this).GetImprovementFloor();

        // 가치 순서는 TreeType enum 인덱스와 같다. 이미 그 지역 최고 수종이면(또는 개량이 꺼져 있어
        // floor가 None이면) 그대로 둔다.
        if (floor <= _logItem.treeType) return;

        // floor가 None이 아니라는 것은 GetImprovementFloor가 원목 데이터까지 확인했다는 뜻이다.
        _logItem.ChangeSpecies(logItemTypeDataBase.Get(floor));
    }

    // // 보석 아우라 (ILogItemAuraProvider)

    private void BuildAuraPools()
    {
        if (auraPools != null) return;

        auraPools = new Dictionary<LogState, IObjectPool<ItemAuraEffectController>>();
        if (logStateAuraDatas == null) return;

        for (int i = 0; i < logStateAuraDatas.Count; i++)
        {
            LogStateAuraData data = logStateAuraDatas[i];
            if (data.auraPrefab == null || auraPools.ContainsKey(data.logState)) continue;

            // 루프 변수를 그대로 캡처하면 모든 풀이 마지막 프리팹을 쓰게 되므로 지역 변수로 고정한다.
            ItemAuraEffectController prefab = data.auraPrefab;
            LogState logState = data.logState;

            auraPools.Add(data.logState, new ObjectPool<ItemAuraEffectController>(
                createFunc: () => CreateAura(prefab, logState),
                actionOnGet: OnGetAura,
                actionOnRelease: OnReleaseAura,
                actionOnDestroy: OnDestroyAura,
                collectionCheck: PoolSettings.CollectionCheck,
                defaultCapacity: auraPoolDefaultCapacity,
                maxSize: auraPoolMaxSize
            ));
        }
    }

    // 다이아(Advanced) 원목 아우라의 블룸 배율에 곱하는 값. 프리셋(DiamondPreset)은 별자리 별 등장 아우라도 같이 쓰므로
    // 프리팹은 그대로 두고 원목 풀에서 만든 것만 낮춘다. 0.87이면 블룸 총량이 예전의 약 70%다(버스트 1.2초 전체를 렌더해
    // URP 블룸 프리필터로 합산, 임계 = Mathf.GammaToLinearSpace(1.345) ≈ 1.9195, 바닥색에 따라 0.868~0.877).
    private const float DiamondAuraBloomScale = 0.87f;

    private ItemAuraEffectController CreateAura(ItemAuraEffectController _prefab, LogState _logState)
    {
        ItemAuraEffectController aura = Instantiate(_prefab, transform);
        if (LogState.Advanced == _logState) aura.SetBloomIntensity(aura.BloomIntensity * DiamondAuraBloomScale);
        return aura;
    }

    public ItemAuraEffectController GetAura(LogState _logState)
    {
        if (auraPools != null && auraPools.TryGetValue(_logState, out IObjectPool<ItemAuraEffectController> pool))
        {
            return pool.Get();
        }
        return null;
    }

    public void ReleaseAura(LogState _logState, ItemAuraEffectController _aura)
    {
        if (_aura == null) return;

        if (auraPools != null && auraPools.TryGetValue(_logState, out IObjectPool<ItemAuraEffectController> pool))
        {
            pool.Release(_aura);
            return;
        }

        // 풀을 못 찾으면(설정 변경 등) 고아로 남기지 않도록 파기한다.
        Destroy(_aura.gameObject);
    }

    private void OnGetAura(ItemAuraEffectController _aura)
    {
        _aura.gameObject.SetActive(true);
    }

    private void OnReleaseAura(ItemAuraEffectController _aura)
    {
        // 원목에 붙어 있던 것을 떼어내 컨트롤러 아래로 되돌린다. 원목이 비활성화돼도 아우라가 함께 사라지지 않게 한다.
        _aura.transform.SetParent(transform, false);
        _aura.transform.localPosition = Vector3.zero;
        _aura.gameObject.SetActive(false);
    }

    private void OnDestroyAura(ItemAuraEffectController _aura)
    {
        if (_aura != null) Destroy(_aura.gameObject);
    }
}
