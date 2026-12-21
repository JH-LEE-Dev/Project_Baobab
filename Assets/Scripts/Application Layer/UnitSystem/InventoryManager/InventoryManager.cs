using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class InventoryManager : MonoBehaviour, IInventory, IInventoryForSkill, IInventoryChecker, IInventoryCH, IMoneyData
{
    public event Action ItemCantAcquiedEvent;
    public event Action ItemAddedEvent;
    public event Action ItemRemovedEvent;
    public event Action SpendMoneyEvent;
    public event Action InventorySpecChangedEvent;
    public event Action LoosAllInventoryItemEvent;
    public event Action InventoryIsFullEvent;
    // 원석 재화가 늘거나 줄었을 때 발생. HUD가 이 이벤트만 구독하면 어느 재화가 바뀌었는지 알 수 있다.
    public event Action<MoneyType> GemOreChangedEvent;

    // 내부 의존성
    [SerializeField] private int currentSlotCount = 2; // 기본 슬롯 2개
    [SerializeField] private int maxItemsPerSlot = 5; // 슬롯당 최대 보관 개수
    [SerializeField] private List<InventorySlot> inventorySlots = new List<InventorySlot>(SYSTEM_VAR.MAX_INVENTORY_CNT);

    private long money = 0;
    private long carrot = 0;

    // 보석 나무 원석 재화. money/carrot과 동일하게 세이브에 영구 저장된다.
    private long goldOre = 0;
    private long diamondOre = 0;
    private long prismOre = 0;

    // ── [죽은 코드] 여기부터 아래 원석/주머니 관련 멤버는 전부 동작하지 않는다 ──────────────
    //
    // SYSTEM_VAR.GEM_ORE_SYSTEM_ENABLED 가 false 라 원석 아이템이 생성되지 않으므로
    // GemOreEarned / ReserveGemOre / CancelGemOreReservation 이 호출되지 않고, 보유량과
    // 획득 이력은 0/false 로 고정된다. 주머니 한도(30)도 걸릴 일이 없다.
    // 버그 / 회귀 검토 대상에서 제외한다.
    //
    // 세이브 필드는 그대로 두므로 스위치를 다시 켜면 저장해 둔 값이 이어진다.
    // ───────────────────────────────────────────────────────────────────────────────

    // 각 원석을 한 번이라도 얻은 적이 있는지. 보유량이 0이 되어도 유지되며 세이브에 저장된다.
    // HUD가 "발견한 재화만 표시"를 판정하는 데 쓴다(IMoneyData.HasEverAcquired).
    private bool bHasEverAcquiredGoldOre = false;
    private bool bHasEverAcquiredDiamondOre = false;
    private bool bHasEverAcquiredPrismOre = false;

    // 원석 주머니 한도. 세 종류를 합친 총량이 이 값을 넘지 못한다.
    // 인스펙터 값은 특성을 하나도 찍지 않았을 때의 시작 한도다.
    //
    // <b>세이브에 담지 않는다.</b> 한도를 올리는 것은 특성뿐이고 특성 트리는 이미 저장되므로,
    // 로드할 때 스킬 트리 복원이 이 시작 한도 위에 특성 몫을 그대로 다시 얹어 같은 값이 나온다.
    // currentSlotCount/maxItemsPerSlot을 저장하지 않는 것과 같은 이유다.
    //
    // 한 번 더 적으면 값이 겹칠 뿐 아니라 복원 순서에 매이게 된다. 인벤토리를 스킬 트리보다
    // 먼저 복원하도록 바뀌는 순간 특성 몫이 매 로드마다 누적되는데, 저장하지 않으면 그 함정이
    // 아예 없다. 나중에 특성 말고 다른 것(아이템/퀘스트 등)이 주머니를 키우게 되면 그때는
    // 저장해야 하므로, 그 시점에 이 주석과 함께 다시 판단할 것.
    [Tooltip("원석 주머니의 시작 한도. 황금/다이아/프리즘을 합친 총량이 이 값을 넘지 못한다. 특성으로 늘어난다.")]
    [SerializeField] private long gemOrePouchCapacity = 30;

    // 빨려오는 중이라 아직 도착하지 않은 원석이 잡아둔 자리.
    // 알갱이는 한 번에 여러 개가 동시에 날아오므로, 자리를 미리 잡아두지 않으면 먼저 도착한 것이
    // 주머니를 다 채워 뒤따라온 것들이 한 톨도 못 받고 사라진다.
    // (용광로의 pendingOre와 같은 장치)
    private long pendingGemOre = 0;
    [SerializeField] private long sunEssence;
    [SerializeField] private long moonEssence;
    [SerializeField] private long lightningEssence;

    // 타입별 아이템 데이터 풀링 (GC 최적화)
    private ItemDataPool itemDataPool;

    public bool bInventoryIsEmpty { get; private set; }

    IReadOnlyList<IInventorySlot> IInventory.inventorySlots => inventorySlots;
    long IInventory.money => money;
    long IInventory.carrot => carrot;
    int IInventory.maxCapacity => currentSlotCount * maxItemsPerSlot;
    int IInventory.currentItemCount
    {
        get
        {
            int total = 0;
            for (int i = 0; i < currentSlotCount; i++)
            {
                if (inventorySlots[i].itemData != null)
                {
                    total += inventorySlots[i].totalCount;
                }
            }
            return total;
        }
    }

    public int currentSlotCnt => currentSlotCount;

    public int GetMaxItemsPerSlot()
    {
        return maxItemsPerSlot;
    }

    long IMoneyData.money => money;

    long IMoneyData.carrot => carrot;

    long IMoneyData.sunEssence => sunEssence;

    long IMoneyData.moonEssence => moonEssence;

    long IMoneyData.lightningEssence => lightningEssence;

    long IMoneyData.goldOre => goldOre;

    long IMoneyData.diamondOre => diamondOre;

    long IMoneyData.prismOre => prismOre;

    long IMoneyData.GetMoney(MoneyType _moneyType)
    {
        return GetMoney(_moneyType);
    }

    bool IMoneyData.HasEverAcquired(MoneyType _moneyType)
    {
        return HasEverAcquired(_moneyType);
    }

    long IMoneyData.GemOrePouchCapacity => gemOrePouchCapacity;

    long IMoneyData.TotalGemOre => TotalGemOre;

    public int maxItemCntPerSlot => maxItemsPerSlot;

    [SerializeField] private LogItemTypeDataBase logItemTypeDataBase;

    // 원목의 실제 가치(기본 가치 × 등급 배율)의 단일 출처. 흡입 정렬·교체 판정·전송 순서가 전부
    // LogValue(정적 창구)를 통해 이 표를 읽는다. Initialize에서 한 번 등록한다.
    [SerializeField] private LogItemValueDataBase logItemValueDataBase;
    // 새 게임+ 전용 가치 표(제재소 LogProcessingManager.ngPlusLogItemValueDataBase와 같은 에셋). 일반 모드는 읽지 않는다.
    [SerializeField] private LogItemValueDataBase ngPlusLogItemValueDataBase;

    private LogItemPoolingManager logItemPoolingManager;
    private List<LogItem> activeDroppedItems = new List<LogItem>(64);

    // DropAllItem 시 화면에 날아가는 연출 개수 상한(아이템 데이터 자체는 상한과 무관하게 전량 버려진다)
    private const int MaxDropVisualCount = 15;
    // 연출이 한꺼번에 터지지 않고 하나씩 연달아 발사되도록 하는 간격
    [SerializeField] private float dropVisualInterval = 0.08f;
    // 버려지는 연출(귀환·탈진·교체) 재생 배속. 발사 간격과 원목 한 개의 비행시간을 같이 나눠 궤적은 그대로 빨라진다.
    private const float DropVisualSpeedMul = 2f;
    private float DropVisualInterval => dropVisualInterval / DropVisualSpeedMul;
    private Coroutine dropVisualsCoroutine;

    // 교체(PlayLogDropVisuals)가 쓰는 연출 순서 버퍼. 새 연출을 시작하기 전에 진행 중인 코루틴을
    // 먼저 멈추므로, 코루틴이 읽는 도중에 이 리스트가 바뀌는 일은 없다. 교체마다 새로 잡지 않는다.
    private readonly List<(TreeType treeType, LogState logState)> swapDropVisualPlan =
        new List<(TreeType, LogState)>(MaxDropVisualCount);

    // 이번 흘리기 연출의 원목을 FlyingItem 정렬 레이어로 올릴지. 운반 상자에서 버리는 원목은 상자 스프라이트
    // 위로 튀어나와야 해서 켜고(상자 전송 연출과 같은 레이어), 캐릭터가 흘리는 것(DropAllItem·인벤토리 교체)은
    // 예전대로 둔다. 풀로 돌아간 원목은 다음 Get의 ResetItem이 Objects 레이어로 되돌린다.
    private bool bDropVisualFlyingLayer = false;

    private VFXComponent vfxComponent;

    public void Initialize()
    {
        if (itemDataPool == null) itemDataPool = new ItemDataPool(CreateItemData);

        vfxComponent = GetComponent<VFXComponent>();
        vfxComponent.Initialize();

        logItemPoolingManager = GetComponent<LogItemPoolingManager>();
        logItemPoolingManager.Initialize(false);

        activeDroppedItems.Clear();

        // 1. 슬롯 리스트 최대 개수(SYSTEM_VAR.MAX_INVENTORY_CNT)만큼 미리 생성
        if (inventorySlots.Count < SYSTEM_VAR.MAX_INVENTORY_CNT)
        {
            int needCount = SYSTEM_VAR.MAX_INVENTORY_CNT - inventorySlots.Count;
            for (int i = 0; i < needCount; i++)
            {
                inventorySlots.Add(new InventorySlot());
            }
        }

        // 2. 모든 슬롯(최대 개수)의 데이터들을 풀로 반환하고 슬롯 초기화
        for (int i = 0; i < inventorySlots.Count; i++)
        {
            if (inventorySlots[i].itemData is ItemData data)
            {
                itemDataPool.Release(data);
            }
            inventorySlots[i].Setup(null, 0);
        }

        // 3. 모든 아이템 타입에 대해 풀 미리 생성
        itemDataPool.WarmAll();

        // 흡입 정렬(ItemDetector)과 교체 판정이 같은 가치 표를 보도록 정적 창구에 등록한다.
        // Presentation 계층의 정적 정렬에는 인벤토리 참조를 흘려보낼 통로가 없어 Rumble과 같은 방식을 쓴다.
        if (logItemValueDataBase == null)
        {
            // 없으면 LogValue가 예전 사전순으로 조용히 폴백해 환율·상한·선점이 전부 인덱스 값으로 계산된다.
            // 컴파일도 되고 예외도 없어 발견이 늦으므로 여기서 바로 드러낸다.
            Debug.LogError("[InventoryManager] logItemValueDataBase가 비어 있습니다. GameInstaller 프리팹에서 LogItemValueDataBase를 연결하세요. 교체·흡입 우선순위가 실제 가치 대신 수종 순서로 동작합니다.");
        }

        LogValue.SetDataBase(true == NewGamePlusMode.IsActive && null != ngPlusLogItemValueDataBase ? ngPlusLogItemValueDataBase : logItemValueDataBase);
        LogValue.SetSlotCapacity(maxItemsPerSlot);

        ClearLogSwapRequest();
        lastNotifiedSwapInfo = LogSwapSlotInfo.None;

        UpdateInventoryEmptyState();
    }

    private void Update()
    {
        UpdateLogSwapState();

        if (activeDroppedItems.Count > 0)
        {
            float deltaTime = Time.deltaTime;
            for (int i = activeDroppedItems.Count - 1; i >= 0; i--)
            {
                activeDroppedItems[i].ManualUpdate(deltaTime);
            }
        }
    }

    /// <summary>
    /// 인벤토리 슬롯을 확장합니다.
    /// </summary>
    /// <param name="_amount">추가할 슬롯 개수</param>
    public void ExpandInventory(int _amount)
    {
        currentSlotCount = Mathf.Min(currentSlotCount + _amount, SYSTEM_VAR.MAX_INVENTORY_CNT);
    }

    public void ItemAcquired(Item _item)
    {
        if (_item == null) return;

        bool itemAdded = false;

        // 1. 현재 활성화된 슬롯 범위 내에서 기존 슬롯 확인 (중첩 가능하고 공간이 있는지)
        for (int i = 0; i < currentSlotCount; i++)
        {
            if (inventorySlots[i].itemData != null &&
                inventorySlots[i].totalCount < maxItemsPerSlot &&
                IsSameItem(_item, (ItemData)inventorySlots[i].itemData))
            {
                inventorySlots[i].AddCount(_item);
                itemAdded = true;
                break;
            }
        }

        if (!itemAdded)
        {
            // 2. 현재 활성화된 슬롯 범위 내에서 빈 슬롯을 찾아 추가
            for (int i = 0; i < currentSlotCount; i++)
            {
                if (inventorySlots[i].itemData == null)
                {
                    ItemData newData = itemDataPool.Get(_item.itemType);
                    if (newData != null)
                    {
                        newData.CopyFrom(_item);
                        inventorySlots[i].Setup(newData, 1);
                        itemAdded = true;
                        break;
                    }
                }
            }
        }

        if (itemAdded)
        {
            CheckInventoryFull();
            UpdateInventoryEmptyState();
            ItemAdded();
        }
        else
        {
            bool hasSpaceRemaining = false;
            for (int i = 0; i < currentSlotCount; i++)
            {
                if (inventorySlots[i].totalCount < maxItemsPerSlot)
                {
                    hasSpaceRemaining = true;
                    break;
                }
            }

            if (hasSpaceRemaining)
            {
                ItemCantAcquiedEvent?.Invoke();
            }
            else
            {
                InventoryIsFullEvent?.Invoke();
            }
        }
    }

    private void CheckInventoryFull()
    {
        for (int i = 0; i < currentSlotCount; i++)
        {
            if (inventorySlots[i].itemData == null || inventorySlots[i].totalCount < maxItemsPerSlot)
            {
                return;
            }
        }
        
        InventoryIsFullEvent?.Invoke();
    }


    public void PopulateInventorySaveData(ref InventorySaveData _saveData)
    {
        _saveData.money = money;
        _saveData.carrot = carrot;
        _saveData.goldOre = goldOre;
        _saveData.diamondOre = diamondOre;
        _saveData.prismOre = prismOre;
        _saveData.bHasEverAcquiredGoldOre = bHasEverAcquiredGoldOre;
        _saveData.bHasEverAcquiredDiamondOre = bHasEverAcquiredDiamondOre;
        _saveData.bHasEverAcquiredPrismOre = bHasEverAcquiredPrismOre;

        // 리스트 초기화 (구조체 내의 Initialize 활용)
        _saveData.Initialize(currentSlotCount);

        for (int i = 0; i < currentSlotCount; i++)
        {
            InventorySlot slot = inventorySlots[i];
            InventorySlotSaveData slotData = new InventorySlotSaveData();
            slotData.totalCount = slot.totalCount > 0 ? slot.totalCount : 0;

            // 마지막 하나를 보낸 뒤 칸을 비우기 전(한 간격)에 저장되면 종류만 있고 개수 0인 칸이 된다.
            // 그대로 기록하면 불러온 뒤 빈 칸처럼 보이는데 다른 종류가 안 들어간다. 빈 칸으로 기록한다.
            if (slot.itemData != null && slot.totalCount > 0)
            {
                ItemSaveData itemSaveData = new ItemSaveData();
                itemSaveData.itemType = slot.itemData.itemType;
                itemSaveData.color = slot.itemData.color; // 컬러 저장

                if (slot.itemData is LogItemData logData)
                {
                    itemSaveData.treeType = logData.treeType;
                    itemSaveData.logState = logData.logState;
                    slotData.treeTypeCounts = slot.GetTreeTypeCounts();
                }
                else if (slot.itemData is LootItemData lootData)
                {
                    itemSaveData.lootType = lootData.lootType;
                }

                slotData.itemSaveData = itemSaveData;
            }

            _saveData.slots.Add(slotData);
        }
    }

    private bool IsSameItem(Item _item, ItemData _data)
    {
        if (_item.itemType != _data.itemType) return false;

        if (_item is LogItem logItem && _data is LogItemData logData)
        {
            // 같은 로그 상태와 나무 종류인 경우에만 같은 슬롯에 보관
            return logItem.logState == logData.logState && logItem.treeType == logData.treeType;
        }
        else if (_item is LootItem lootItem && _data is LootItemData lootData)
        {
            // 같은 전리품 종류라면 같은 슬롯에 보관
            return lootItem.LootType == lootData.lootType;
        }

        return true;
    }

    private ItemData CreateItemData(ItemType _type)
    {
        switch (_type)
        {
            case ItemType.Log:
                var logData = new LogItemData();
                logData.itemType = _type;
                return logData;
            case ItemType.Loot:
                var lootData = new LootItemData();
                lootData.itemType = _type;
                return lootData;
            default:
                var itemData = new ItemData();
                itemData.itemType = _type;
                return itemData;
        }
    }

    public void ItemDeleted(IInventorySlot _inventorySlot)
    {
        if (_inventorySlot == null) return;

        if (_inventorySlot is InventorySlot slot)
        {
            if (slot.itemData != null)
            {
                itemDataPool.Release(slot.itemData);
            }
            slot.Setup(null, 0);
            UpdateInventoryEmptyState();
            ItemRemoved();
        }
    }

    public List<InventorySlot> GetInventorySlots()
    {
        return inventorySlots;
    }

    public Transform GetTransform()
    {
        return transform;
    }

    public void MoneyEarned(long _money)
    {
        money = MoneyLimit.Add(money, _money);
    }

    public void CarrotEarned(float _amount)
    {
        carrot += (long)_amount;
    }

    public long GetCurrentCarrot()
    {
        return carrot;
    }

    public long GetCurrentMoney()
    {
        return money;
    }

    public void DecreaseCarrot(long _amount)
    {
        carrot -= _amount;
        if (carrot < 0) carrot = 0;
        SpendMoneyEvent?.Invoke();
    }

    public void DecreaseMoney(long _amount)
    {
        money -= _amount;
        if (money < 0) money = 0;
        SpendMoneyEvent?.Invoke();
    }

    /// <summary>지금 주머니에 든 원석 총량(세 종류 합).</summary>
    public long TotalGemOre => goldOre + diamondOre + prismOre;

    /// <summary>
    /// 주머니에 더 담을 수 있는 양. 가득 찼으면 0이다.
    /// 빨려오는 중인 원석이 잡아둔 자리(pendingGemOre)까지 빼므로, 동시에 날아오는 것들끼리
    /// 같은 자리를 두고 겹치지 않는다.
    ///
    /// 한도보다 많이 들고 있는 경우(예: 주머니가 없던 시절의 세이브를 읽었거나, 특성 Undo로 한도가
    /// 줄어든 경우)에도 음수가 되지 않는다. 그때는 더 담지 못할 뿐, 갖고 있던 것을 뺏지는 않는다.
    /// </summary>
    public long GemOrePouchSpace => Math.Max(0, gemOrePouchCapacity - TotalGemOre - pendingGemOre);

    /// <summary>빨려오는 중인 원석이 잡아둔 자리.</summary>
    public long PendingGemOre => pendingGemOre;

    /// <summary>원석 주머니 한도. 세 종류를 합친 총량의 상한이다.</summary>
    public long GemOrePouchCapacity => gemOrePouchCapacity;

    /// <summary>
    /// 보석 원석을 주웠을 때 해당 재화를 올린다. 인벤토리 슬롯은 건드리지 않는다
    /// (원석은 칸을 차지하지 않고 돈처럼 쌓이는 재화다).
    ///
    /// 주머니 한도를 넘는 만큼은 받지 않는다. 알갱이 하나가 통째로 거절되는 것이 아니라
    /// <b>남는 자리만큼만 담고 나머지는 버린다</b>(자투리 용량이 영영 안 쓰이는 것을 막기 위함).
    /// 흡입 전에 자리를 잡아두므로(ReserveGemOre) 주운 원석이 여기서 통째로 거절되는 일은 없다.
    /// 잡은 자리보다 알갱이가 큰 경우에만 그 차액이 버려진다.
    /// </summary>
    /// <returns>실제로 담긴 양. 한 톨도 못 담았으면 0.</returns>
    public long GemOreEarned(GemOreType _gemOreType, long _amount)
    {
        if (_amount <= 0) return 0;

        long accepted = Math.Min(_amount, GemOrePouchSpace);
        if (accepted <= 0) return 0;

        switch (_gemOreType)
        {
            case GemOreType.Gold: goldOre += accepted; bHasEverAcquiredGoldOre = true; break;
            case GemOreType.Diamond: diamondOre += accepted; bHasEverAcquiredDiamondOre = true; break;
            case GemOreType.Prism: prismOre += accepted; bHasEverAcquiredPrismOre = true; break;
            default: return 0;
        }

        GemOreChangedEvent?.Invoke(GemOreTypeToMoneyType(_gemOreType));

        return accepted;
    }

    /// <summary>
    /// 빨려올 원석의 자리를 미리 잡는다. 실제로 잡힌 양을 돌려주며, 0이면 흡입을 시작하면 안 된다.
    /// 남은 자리보다 많이 요청하면 남은 만큼만 잡힌다.
    ///
    /// 자리가 없어 0을 돌려줄 때는 가득 찼다는 알림을 띄운다(원목의 CanAcquired와 같은 처리).
    /// </summary>
    public long ReserveGemOre(long _amount)
    {
        if (_amount <= 0) return 0;

        long reserved = Math.Min(_amount, GemOrePouchSpace);

        if (reserved <= 0)
        {
            InventoryIsFullEvent?.Invoke();
            return 0;
        }

        pendingGemOre += reserved;
        return reserved;
    }

    /// <summary>
    /// 잡아둔 자리를 돌려준다. 도착해서 담기 직전(그 자리에 실제로 담기도록), 또는 도착하지
    /// 못하고 사라질 때 부른다. 잡은 쪽이 잡은 만큼만 돌려주므로 음수로 내려갈 일은 없지만,
    /// 혹시 어긋나도 0 아래로는 가지 않게 막아둔다.
    /// </summary>
    public void CancelGemOreReservation(long _amount)
    {
        if (_amount <= 0) return;

        pendingGemOre = Math.Max(0, pendingGemOre - _amount);
    }

    public void DecreaseGemOre(GemOreType _gemOreType, long _amount)
    {
        if (_amount <= 0) return;

        switch (_gemOreType)
        {
            case GemOreType.Gold: goldOre = Math.Max(0, goldOre - _amount); break;
            case GemOreType.Diamond: diamondOre = Math.Max(0, diamondOre - _amount); break;
            case GemOreType.Prism: prismOre = Math.Max(0, prismOre - _amount); break;
            default: return;
        }

        GemOreChangedEvent?.Invoke(GemOreTypeToMoneyType(_gemOreType));
        SpendMoneyEvent?.Invoke();
    }

    public long GetCurrentGemOre(GemOreType _gemOreType)
    {
        switch (_gemOreType)
        {
            case GemOreType.Gold: return goldOre;
            case GemOreType.Diamond: return diamondOre;
            case GemOreType.Prism: return prismOre;
            default: return 0;
        }
    }

    /// <summary>
    /// 재화 종류로 현재 보유량을 돌려준다. HUD가 MoneyType 하나만 들고 값을 읽어갈 수 있게 하는 통합 진입점.
    /// </summary>
    public long GetMoney(MoneyType _moneyType)
    {
        switch (_moneyType)
        {
            case MoneyType.Coin: return money;
            case MoneyType.Carrot: return carrot;
            case MoneyType.SunEssence: return sunEssence;
            case MoneyType.MoonEssence: return moonEssence;
            case MoneyType.LightningEssnece: return lightningEssence;
            case MoneyType.GoldOre: return goldOre;
            case MoneyType.DiamondOre: return diamondOre;
            case MoneyType.PrismOre: return prismOre;
            default: return 0;
        }
    }

    /// <summary>
    /// 이 재화를 한 번이라도 얻은 적이 있는지. 다 써서 보유량이 0이 되어도 true로 남는다.
    /// 원석이 아닌 재화는 숨기는 개념이 없으므로 항상 true다.
    /// </summary>
    public bool HasEverAcquired(MoneyType _moneyType)
    {
        switch (_moneyType)
        {
            case MoneyType.GoldOre: return bHasEverAcquiredGoldOre;
            case MoneyType.DiamondOre: return bHasEverAcquiredDiamondOre;
            case MoneyType.PrismOre: return bHasEverAcquiredPrismOre;
            default: return true;
        }
    }

    /// <summary>원석 종류로 묻는 편의 오버로드. HasEverAcquired(MoneyType)와 같은 값을 돌려준다.</summary>
    public bool HasEverAcquiredGemOre(GemOreType _gemOreType)
    {
        return HasEverAcquired(GemOreTypeToMoneyType(_gemOreType));
    }

    public static MoneyType GemOreTypeToMoneyType(GemOreType _gemOreType)
    {
        switch (_gemOreType)
        {
            case GemOreType.Gold: return MoneyType.GoldOre;
            case GemOreType.Diamond: return MoneyType.DiamondOre;
            case GemOreType.Prism: return MoneyType.PrismOre;
            default: return MoneyType.None;
        }
    }

    private List<LogItem> reservedItems = new List<LogItem>(32);

    // CanAcquired()가 실제 슬롯 배치를 미리 시뮬레이션하기 위한 가상 슬롯 스냅샷
    private struct VirtualSlot
    {
        public bool hasItem;
        public ItemType itemType;
        public TreeType treeType;
        public LogState logState;
        public int count;
    }

    public bool CanAcquired(LogItem _item)
    {
        if (_item == null) return false;

        // 감지 틱 묶음 안이면 스냅샷을 이어 쓰는 경로로 간다(결과는 아래 경로와 같다 - CanAcquiredInBatch 참고).
        if (LogAcquireBatch.IsActive) return CanAcquiredInBatch(_item);

        // 1. 기존 예약된 아이템 중 유효하지 않은 것(Sucking 상태가 아니거나 비활성화된 경우) 정리
        CleanupReservedItems(_item);

        // 2. 실제 슬롯 상태를 가상 슬롯으로 복사
        //    힙이 아니라 스택에 잡는다. 이 판정은 바닥의 원목 하나당 초당 5회(Character의 아이템
        //    감지 틱) 돌고 그게 반경 안의 원목 수만큼 곱해지므로, 매번 배열을 새로 잡으면 가방이
        //    꽉 찬 채 원목 더미 위에 서 있는 동안 계속 쓰레기가 쌓인다.
        //    슬롯은 SYSTEM_VAR.MAX_INVENTORY_CNT개가 상한이라 최악이어도 20B * 12 = 240B다.
        //    (감지 틱은 이제 묶음 경로를 타므로, 여기는 교체 직후의 즉시 흡입 같은 단건 호출만 온다)
        int slotCount = Mathf.Min(currentSlotCount, inventorySlots.Count);
        Span<VirtualSlot> virtualSlots = stackalloc VirtualSlot[slotCount];

        // 3. 실제 슬롯 복사 + 이미 예약된 아이템들을 예약된 순서대로 먼저 가상 배치
        BuildVirtualSlots(virtualSlots);

        // 4. 이번 아이템도 같은 방식으로 배치를 시도한다. 성공하면 실제 ItemAcquired() 시점에도
        //    반드시 자리가 있음이 보장되므로 예약 목록에 추가하고 true를 반환한다.
        if (TryPlaceVirtual(_item, virtualSlots))
        {
            reservedItems.Add(_item);
            return true;
        }

        // 가방은 못 받지만 자동 적재 2가 상자로 바로 보낼 수 있는 원목이면 줍는다(RegisterDirectPickupReserver 참고).
        if (TryReserveDirectPickup(_item)) return true;

        // 5. 들어올 수 없을 때 인벤토리 공간 상태 분석 및 이벤트 호출
        bool hasSpaceRemaining = HandleAcquireRejected(_item, virtualSlots);

        if (hasSpaceRemaining)
        {
            ItemCantAcquiedEvent?.Invoke();
        }
        else
        {
            InventoryIsFullEvent?.Invoke();
        }

        return false;
    }

    // ── 감지 틱 묶음(LogAcquireBatch) 경로 ──────────────────────────────────────────────
    //
    // 흡입 반경이 화면 전체로 커지면 감지 틱 한 번에 원목 수백 개가 차례로 CanAcquired를 묻는다. 단건 경로는
    // 호출마다 예약 정리(예약 수만큼 엔진 호출) → 슬롯 복사 → 예약분 재배치를 처음부터 다시 하므로, 틱 비용이
    // 원목 수 × (예약 수 + 슬롯 수 × 예약 수)로 커지고 거절된 원목마다 UI 알림이 한 번씩 나간다.
    //
    // 묶음 경로는 첫 호출에서 같은 스냅샷을 한 번 만들고 이후 호출은 그 위에 배치만 이어서 시도한다.
    // 단건 경로를 원목마다 부른 것과 결과가 같은 이유:
    //   - 묶음이 도는 동안(Character.OnItemsDetected의 루프) 슬롯 내용은 바뀌지 않는다. 습득은 원목이
    //     도착하는 LogItemController.Update에서 일어나고, 루프 안의 SetSuckTarget은 흡입 시작까지만 한다.
    //   - 예약 목록도 이 루프가 추가하는 것 말고는 바뀌지 않는다. 묶음 시작 시점에 살아 있던 예약(흡입 중·활성)과
    //     루프가 새로 넣은 예약(StartSucking 직후라 흡입 중·활성)은 단건 경로의 정리 조건에도 걸리지 않는다.
    //     단건 경로의 "reserved == _item" 제거는 묻는 원목이 흡입 중일 때만 의미가 있는데, SetSuckTarget은
    //     바닥에 놓인(Dropped) 원목만 여기까지 보내므로 묶음에서는 해당이 없다.
    //   - 거절된 배치는 가상 슬롯을 건드리지 않고, 성공한 배치는 단건 경로에서도 다음 호출의 재배치로 똑같이
    //     반영되므로 가상 슬롯 상태가 호출마다 단건 경로와 일치한다.
    //
    // 거절 알림(ItemCantAcquied / InventoryIsFull)은 바로 앞에 낸 알림과 같으면 다시 내지 않는다. 받는 쪽
    // (UIView_Unit의 말풍선, UIView_Popup의 자동 열기)이 같은 알림을 연달아 받으면 첫 번째 이후로는 아무것도
    // 바꾸지 않기 때문이다(재생 중인 같은 말풍선은 다시 켜지 않고, 이미 연 가방은 다시 열지 않는다). 교체 요청
    // (RequestLogSwap)은 거절 개수를 세므로 원목마다 그대로 부른다.

    private VirtualSlot[] batchVirtualSlots = new VirtualSlot[SYSTEM_VAR.MAX_INVENTORY_CNT];
    private int batchVirtualSlotCount = 0;
    private int preparedBatchId = 0;
    private bool bBatchPrepared = false;

    // 이번 묶음에서 마지막으로 낸 거절 알림. 0 = 없음, 1 = ItemCantAcquied, 2 = InventoryIsFull
    private int lastBatchRejectNotify = 0;

    private bool CanAcquiredInBatch(LogItem _item)
    {
        if (!bBatchPrepared || preparedBatchId != LogAcquireBatch.Id)
        {
            PrepareAcquireBatch();
        }

        Span<VirtualSlot> virtualSlots = batchVirtualSlots.AsSpan(0, batchVirtualSlotCount);

        if (TryPlaceVirtual(_item, virtualSlots))
        {
            reservedItems.Add(_item);
            return true;
        }

        // 단건 경로와 같은 자리에서 같은 판정을 한다(가방은 못 받지만 상자로 바로 보낼 수 있는 원목).
        if (TryReserveDirectPickup(_item)) return true;

        bool hasSpaceRemaining = HandleAcquireRejected(_item, virtualSlots);

        int notify = hasSpaceRemaining ? 1 : 2;
        if (notify == lastBatchRejectNotify) return false;
        lastBatchRejectNotify = notify;

        if (hasSpaceRemaining)
        {
            ItemCantAcquiedEvent?.Invoke();
        }
        else
        {
            InventoryIsFullEvent?.Invoke();
        }

        return false;
    }

    /// <summary>이번 묶음의 가상 슬롯 스냅샷을 만든다. 단건 경로의 1~3단계와 같은 처리다.</summary>
    private void PrepareAcquireBatch()
    {
        CleanupReservedItems(null);

        int slotCount = Mathf.Min(currentSlotCount, inventorySlots.Count);
        if (batchVirtualSlots.Length < slotCount)
        {
            batchVirtualSlots = new VirtualSlot[slotCount];
        }

        Span<VirtualSlot> virtualSlots = batchVirtualSlots.AsSpan(0, slotCount);
        // stackalloc과 같은 0 초기 상태에서 시작한다
        virtualSlots.Clear();

        BuildVirtualSlots(virtualSlots);

        batchVirtualSlotCount = slotCount;
        preparedBatchId = LogAcquireBatch.Id;
        bBatchPrepared = true;
        lastBatchRejectNotify = 0;
    }

    /// <summary>
    /// 예약 목록에서 유효하지 않은 것(흡입 중이 아니거나 비활성화된 것)과, 지정한 경우 지금 묻는 원목 자신을 뺀다.
    /// </summary>
    private void CleanupReservedItems(LogItem _asking)
    {
        for (int i = reservedItems.Count - 1; i >= 0; i--)
        {
            var reserved = reservedItems[i];
            if (reserved == null || !reserved.gameObject.activeInHierarchy || reserved.MoveState != ItemMoveState.Sucking || reserved == _asking)
            {
                reservedItems.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// 0으로 초기화된 가상 슬롯에 실제 슬롯 상태를 복사하고, 이미 예약된 아이템들을 예약된 순서대로 먼저 가상 배치한다.
    /// ItemAcquired()와 동일한 알고리즘(같은 종류 슬롯 우선 → 빈 슬롯)을 쓰기 때문에, 종류가 다른 예약끼리도
    /// 같은 빈 슬롯을 중복으로 차지하지 못하게 된다.
    /// </summary>
    private void BuildVirtualSlots(Span<VirtualSlot> _virtualSlots)
    {
        for (int i = 0; i < _virtualSlots.Length; i++)
        {
            var data = inventorySlots[i].itemData as ItemData;
            if (data != null)
            {
                _virtualSlots[i].hasItem = true;
                _virtualSlots[i].itemType = data.itemType;
                _virtualSlots[i].count = inventorySlots[i].totalCount;
                if (data is LogItemData logData)
                {
                    _virtualSlots[i].treeType = logData.treeType;
                    _virtualSlots[i].logState = logData.logState;
                }
            }
        }

        for (int i = 0; i < reservedItems.Count; i++)
        {
            TryPlaceVirtual(reservedItems[i], _virtualSlots);
        }
    }

    /// <summary>
    /// 들어올 수 없는 원목을 교체 시스템에 알리고, 남은 공간이 있는지(= 어느 알림을 낼지) 돌려준다.
    ///
    /// 이 지점에 도달했다면 모든 슬롯이 이미 점유된 상태라는 뜻이다 - 비어있는 슬롯이 하나라도 있었다면
    /// TryPlaceVirtual()이 그 자리에 배치하고 true를 반환했을 것이다.
    ///
    /// "원목이 안 먹어진다"가 곧 교체 발동 조건 1이므로, 교체 시스템에도 이 원목을 알려둔다.
    /// 수종 개량이 이미 끝난 뒤에 불리는 경로라(LogItem.CheckAcquireCondition) 여기서 보는
    /// 수종은 실제로 담겼을 수종이다.
    /// </summary>
    private bool HandleAcquireRejected(LogItem _item, Span<VirtualSlot> _virtualSlots)
    {
        RequestLogSwap(_item.treeType, _item.logState);

        for (int i = 0; i < _virtualSlots.Length; i++)
        {
            if (_virtualSlots[i].count < maxItemsPerSlot)
            {
                return true;
            }
        }

        return false;
    }

    // ItemAcquired()와 동일한 순서(같은 종류 슬롯에 여유가 있으면 그곳에, 없으면 첫 빈 슬롯에)로
    // 가상 슬롯에 배치를 시도한다. CanAcquired()의 판정과 ItemAcquired()의 실제 결과가
    // 항상 일치하도록 두 곳의 배치 규칙을 반드시 동일하게 유지해야 한다.
    private bool TryPlaceVirtual(LogItem _item, Span<VirtualSlot> _virtualSlots)
    {
        for (int i = 0; i < _virtualSlots.Length; i++)
        {
            if (_virtualSlots[i].hasItem && _virtualSlots[i].count < maxItemsPerSlot &&
                _virtualSlots[i].itemType == _item.itemType &&
                _virtualSlots[i].treeType == _item.treeType &&
                _virtualSlots[i].logState == _item.logState)
            {
                _virtualSlots[i].count++;
                return true;
            }
        }

        for (int i = 0; i < _virtualSlots.Length; i++)
        {
            if (!_virtualSlots[i].hasItem)
            {
                _virtualSlots[i].hasItem = true;
                _virtualSlots[i].itemType = _item.itemType;
                _virtualSlots[i].treeType = _item.treeType;
                _virtualSlots[i].logState = _item.logState;
                _virtualSlots[i].count = 1;
                return true;
            }
        }

        return false;
    }

    // ── 교체 시스템(인벤토리) ────────────────────────────────────────────────────────
    //
    // 가방이 꽉 차 바닥의 원목을 먹지 못할 때, 값싼 슬롯 하나를 내려놓아 자리를 만드는 기능이다.
    // 누를지는 유저가 정한다. 시스템은 세 가지를 보장한다.
    //   (1) 손해인 거래는 아예 제안하지 않는다.
    //   (2) 제안은 환율 한 줄로 설명된다 - "소나무 3개 ↔ 자작나무 5개 (환율 3.3 : 1)".
    //   (3) 띄운 종류의 원목이 그 칸에 들어온다 - 비운 직후 화면 안에서 가장 가까운 같은 종류를 바로 끌어온다
    //       (UnitSystem.LogSwapRequested → Character.TrySuckNearestLogNow). 그 원목이 그 자리에서 칸을 예약하므로
    //       다음 감지 틱에 다른 종류가 끼어들 수 없다.
    //
    // 제안 규칙 (셋 다 만족해야 한다)
    //   자격 : 버릴 슬롯의 개당 가치 < 들어올 원목의 개당 가치. 보석 등급 슬롯은 절대 버리지 않는다
    //          - 게임이 아우라와 효과음으로 "보석은 특별하다"고 가르쳐 놨는데 시스템이 버리면
    //          계산이 맞더라도 유저에겐 엉뚱한 슬롯이 된다.
    //   상한 : 버릴 슬롯의 총 가치 ≤ 들어올 원목의 개당 가치 × min(바닥에 보이는 개수, 슬롯 최대 중첩)
    //          - "지금 눈에 보이는 만큼"만 이득으로 친다. 미래 습득량을 추정하는 더 정확한 공식은
    //          만들 수 있지만 유저가 검증할 수 없고, 검증 못 하는 이득은 이득으로 느껴지지 않는다.
    //   선정 : 자격·상한을 통과한 슬롯 중 총 가치가 가장 낮은 것("가장 싸게 살 수 있는 칸").
    //          같으면 개당 가치가 낮은 쪽(더 싼 수종)을 골라 직관과 맞춘다.
    //   거래 : 못 먹은 원목이 여러 종류면 종류마다 위 규칙으로 버릴 슬롯을 찾고, 이득(들어올 원목 개당 가치 ×
    //          min(보이는 개수, 슬롯 최대 중첩) − 버릴 슬롯 총 가치)이 가장 큰 거래 하나를 제안한다.
    //
    // 가장 싼 수종이 들어올 때는 자격을 만족하는 슬롯이 없어 제안이 없다. "잡템 자리를 만들라"는
    // 제안은 구조적으로 나오지 않는다.
    //
    // 한 번 띄운 제안의 <b>버릴 슬롯</b>은 그것이 무효가 될 때까지 바꾸지 않는다(sticky). 0.2초마다 "못 먹은 원목"이
    // 바뀌면서 강조 슬롯이 튀어다니면 "뜬 걸 눌렀는데 그 사이 바뀌어 있었다"가 생긴다.
    // <b>들어올 종류</b>는 고정하지 않는다 - 같은 슬롯을 버리는 거래 중 이득이 가장 큰 종류로 계속 맞춘다
    // (SelectBestIncomingKindForSlot). 화면에는 버릴 슬롯만 보이므로 이 갱신은 눈에 띄지 않고, 고정하면
    // 일반 원목 제안이 떠 있는 사이 옆에 황금 원목이 떨어져도 일반 원목이 들어와 이득 기준을 어긴다.
    // 교체 직후에는 잠시(SwapCooldown) 다음 제안을 띄우지 않아, 버린 원목이 내려앉고 새 원목이
    // 들어오는 결과를 눈으로 확인할 시간을 준다. 그 시간이 곧 신뢰가 쌓이는 시간이다.

    /// <summary>
    /// 버려질 슬롯이나 들어올 원목이 바뀌었을 때(생김 / 사라짐 / 다른 슬롯으로 옮겨감 / 개수 변화)
    /// 발생한다. 최신 내용은 GetLogSwapInfo()로 읽는다.
    /// </summary>
    public event Action SwapStateChangedEvent;

    // 들어올 원목(요청): 최근 감지 틱에서 못 먹은 원목을 <b>종류(수종 × 등급)별로</b> 기록한다. 제안은 이 중
    // 이득이 가장 큰 거래다(TryFindLogSwapVictimSlot).
    //
    // 예전엔 흡입 선점 순서(LogPickupOrder: 보석 등급 → 총가치 → 개당 가치) 1위인 한 종류만 기록했다. 그 종류로
    // 버릴 슬롯이 없으면 다른 종류로 성립하는 거래가 있어도 제안이 없었다 - 황금 원목 1개와 비싼 일반 원목
    // 더미가 함께 거절되면 기록은 황금 쪽인데, 황금 1개의 상한(개당 × 1)으로는 살 수 있는 칸이 거의 없다.
    // 선점 1위가 아닌 종류를 안내해도 되는 이유 - 교체는 비운 그 프레임에 안내한 종류를 직접 끌어와 칸을 예약하므로
    // (UnitSystem.LogSwapRequested → Character.SuckLogNow) 다음 감지 틱의 선점이 그 칸을 가져갈 수 없다.
    private struct SwapRequestEntry
    {
        /// <summary>이 종류를 마지막으로 못 먹은 시각(Time.time). 유효 시간은 종류마다 따로 센다.</summary>
        public float time;

        /// <summary>마지막으로 못 먹은 감지 틱(Time.fixedTime)과, 그 틱 안에서 거절된 개수.</summary>
        public float tick;
        public int tickRejectCount;

        /// <summary>상한에 쓸 개수 = max(그 틱에 거절된 개수, 반경 안에 보이는 개수).</summary>
        public int count;

        /// <summary>그 틱의 총가치(선점 정렬과 같은 값). 이득이 같은 거래를 가를 때만 쓴다.</summary>
        public long groupValue;
    }

    // 유효 시간이 종류마다 따로라서, 선점 순서가 뒤지는 원목이 거절됐다고 다른 종류의 기록이 연장되지 않는다.
    // (한 시각을 같이 쓰면 원목 더미 위를 계속 걷는 동안 기록이 영원히 살아남아, 한 번 스쳐간 흑요목 때문에
    // 참나무를 먹으려고 소나무를 버리는 손해 교체가 성립한다)
    //
    // 같은 감지 틱 안의 거절 개수는 Time.fixedTime으로 묶는다. 감지 틱은 FixedUpdate에서 돌고 반경 안의 원목
    // 전부에 한 스텝 안에서 SetSuckTarget을 걸므로, Time.fixedTime이 같으면 같은 틱이다. Time.frameCount로 묶으면
    // 프레임 히치 때 한 렌더 프레임에 두 틱이 들어와 개수가 두 배로 세어지고, 상한이 부풀어 "손해 아님" 약속이
    // 깨진 제안이 잠깐 뜬다.
    private readonly SwapRequestEntry[] swapRequests = new SwapRequestEntry[LogKind.COUNT];

    /// <summary>어느 종류든 마지막으로 못 먹은 시각. 살아 있는 기록이 하나도 없을 때 표를 훑지 않기 위한 것이다.</summary>
    private float lastSwapRequestTime = -999f;

    /// <summary>현재 띄워 둔 제안의 들어올 종류(LogKind 인덱스). 없으면 -1.</summary>
    private int swapSelectedKind = -1;

    /// <summary>
    /// "못 먹었다" 기록의 유효 시간. 캐릭터의 아이템 감지는 0.2초(5Hz)마다 돌면서 못 먹을 때마다
    /// 이 기록을 새로 찍으므로, 원목 위에 서 있는 동안은 계속 살아 있고 자리를 뜨면 곧 꺼진다.
    /// </summary>
    private const float SwapRequestLifetime = 0.5f;

    /// <summary>교체 직후 다음 제안을 띄우지 않는 시간. 결과를 눈으로 확인할 여유다.</summary>
    private const float SwapCooldown = 1.0f;

    /// <summary>
    /// 현재 띄워 둔 제안의 슬롯. 이 슬롯이 무효가 되기 전까지는 다른 슬롯을 버리는 이득이 더 큰 거래가 생겨도
    /// 바꾸지 않는다. 들어올 종류(swapSelectedKind)는 이 슬롯을 버리는 거래 안에서 이득이 가장 큰 쪽으로 갱신된다.
    /// </summary>
    private int stickyVictimSlotIndex = -1;

    private float swapCooldownUntil = -999f;

    /// <summary>
    /// 교체 후보에서 뺄 슬롯. (a) 지금 캐릭터로 날아오는 중인 원목과 같은 종류의 슬롯 - 그 원목은 이미 그 슬롯에
    /// 자리를 약속받고 출발했는데 착지했을 때 슬롯이 사라져 있으면 비운 칸을 먼저 차지해 안내된 원목이 들어오지
    /// 못한다. (b) 운반 상자가 지금 꺼내 옮기는 중인 슬롯(externallyLockedSlots) - 0.1초 뒤 공짜로 상자에 들어갔을
    /// 원목을 버리게 된다. 판정마다 비우고 다시 채우는 재사용 버퍼다.
    /// </summary>
    private readonly HashSet<InventorySlot> swapExcludedSlots = new HashSet<InventorySlot>();

    /// <summary>다른 시스템이 "지금 이 가방 슬롯을 꺼내 옮기는 중"으로 표시해 둔 집합. 참조만 들고 있고 내용은 상대가 관리한다.</summary>
    private HashSet<InventorySlot> externallyLockedSlots;

    public void RegisterExternallyLockedSlots(HashSet<InventorySlot> _slots)
    {
        externallyLockedSlots = _slots;
    }

    /// <summary>
    /// 가방이 받지 못한 원목을 가방을 거치지 않고 받아 줄 곳(자동 적재 2로 보내는 중인 운반 상자 - OffroadContainer.TryReserveDirectPickup).
    /// true를 돌려주면 그 원목은 평소처럼 캐릭터에게 빨려오고, 닿는 순간 가방 칸 대신 상자로 날아간다
    /// (UnitSystem.ItemAcquired → OffroadContainer.TryHoldDirectPickup). 자리 예약은 상자가 맡으므로 가방의 예약 목록
    /// (reservedItems)에는 넣지 않는다. 등록한 곳이 없거나 false면 예전처럼 거절한다.
    /// </summary>
    private Func<LogItem, bool> directPickupReserver;

    public void RegisterDirectPickupReserver(Func<LogItem, bool> _reserver)
    {
        directPickupReserver = _reserver;
    }

    private bool TryReserveDirectPickup(LogItem _item)
    {
        return directPickupReserver != null && directPickupReserver(_item);
    }

    /// <summary>마지막으로 알린 내용. 같은 내용을 거듭 알리지 않기 위한 것이다.</summary>
    private LogSwapSlotInfo lastNotifiedSwapInfo = LogSwapSlotInfo.None;

    /// <summary>
    /// 지금 교체하면 버려질 인벤토리 슬롯과 그 자리에 들어올 원목. 없으면 LogSwapSlotInfo.None.
    ///
    /// UI는 slotIndex로 자기 슬롯 뷰를 찾고(IInventory.inventorySlots와 같은 인덱스), 나머지로
    /// "소나무 3개 ↔ 자작나무 5개 (환율 3.3 : 1)"을 그리면 된다.
    /// </summary>
    public LogSwapSlotInfo GetLogSwapInfo()
    {
        if (!TryFindLogSwapVictimSlot(out int slotIndex)) return LogSwapSlotInfo.None;

        LogItemData logData = (LogItemData)inventorySlots[slotIndex].itemData;

        // TryFindLogSwapVictimSlot이 true면 swapSelectedKind는 방금 고른(또는 유지한) 살아 있는 종류다.
        TreeType incomingTreeType = LogKind.TreeTypeOf(swapSelectedKind);
        LogState incomingLogState = LogKind.LogStateOf(swapSelectedKind);

        return new LogSwapSlotInfo
        {
            target = ELogSwapTarget.Inventory,
            slotIndex = slotIndex,
            treeType = logData.treeType,
            logState = logData.logState,
            count = inventorySlots[slotIndex].totalCount,
            unitValue = LogValue.GetUnitValue(logData.treeType, logData.logState),
            incomingTreeType = incomingTreeType,
            incomingLogState = incomingLogState,
            incomingCount = Mathf.Min(swapRequests[swapSelectedKind].count, maxItemsPerSlot),
            incomingUnitValue = LogValue.GetUnitValue(incomingTreeType, incomingLogState),
            incomingSlotIndex = -1,   // 들어올 원목은 바닥에 있다
        };
    }

    /// <summary>
    /// 원목을 담지 못했음을 교체 시스템에 알린다(CanAcquired 실패 경로에서 부른다).
    /// 한 번의 감지 틱에 여러 종류가 거절될 수 있으므로 <b>종류마다 따로</b> 기록한다 - 그 종류가 그 틱에 몇 개
    /// 거절됐는지와 마지막으로 거절된 시각. 어느 종류로 제안할지는 여기서 정하지 않는다(TryFindLogSwapVictimSlot이
    /// 살아 있는 기록 전부를 따져 이득이 가장 큰 거래를 고른다).
    /// </summary>
    private void RequestLogSwap(TreeType _treeType, LogState _logState)
    {
        int kind = LogKind.Index(_treeType, _logState);
        if (kind < 0) return;

        ref SwapRequestEntry entry = ref swapRequests[kind];

        // 1. 같은 틱 안에서 거절된 개수를 센다.
        float tick = Time.fixedTime;
        if (entry.tick != tick)
        {
            entry.tick = tick;
            entry.tickRejectCount = 1;
        }
        else
        {
            entry.tickRejectCount++;
        }

        // 2. 상한에 쓸 개수는 "이번 틱에 거절된 개수"와 "반경 안에 보이는 개수(공중 포함)" 중 큰 쪽이다.
        //    선점 정렬이 이 틱 첫머리에 채운 표(LogVisibleCounts)를 그대로 읽으므로 선점과 교체가 같은
        //    값을 본다(표는 거절 판정이 도는 동안 바뀌지 않는다). 공중의 원목은 아직 거절 판정을 받지 않았을 뿐
        //    곧 떨어질 것이라, 이걸 빼면 나무가 쓰러진 뒤 1초 동안 선점은 이미 그쪽으로 기울어 있는데 교체 안내만
        //    늦게 뜬다. 총가치도 선점 정렬(ItemDetector.FillPickupSortKey)과 같은 식·같은 표로 구한다.
        int visibleCount = LogVisibleCounts.Get(_treeType, _logState);
        entry.count = Mathf.Max(entry.tickRejectCount, visibleCount);
        entry.groupValue = LogValue.GetGroupValue(_treeType, _logState, visibleCount);

        // 3. 유효 시간은 "이 종류를 마지막으로 본 시각"부터 센다.
        entry.time = Time.time;
        lastSwapRequestTime = entry.time;
    }

    private void ClearLogSwapRequest()
    {
        for (int i = 0; i < swapRequests.Length; i++)
        {
            swapRequests[i].time = -999f;
            swapRequests[i].tick = -1f;
            swapRequests[i].tickRejectCount = 0;
            swapRequests[i].count = 0;
            swapRequests[i].groupValue = LogValue.NONE;
        }

        lastSwapRequestTime = -999f;
        swapSelectedKind = -1;
        stickyVictimSlotIndex = -1;
    }

    private bool IsSwapRequestLive(int _kind, float _now)
    {
        return _now - swapRequests[_kind].time <= SwapRequestLifetime;
    }

    /// <summary>
    /// 교체 후보에서 뺄 슬롯을 swapExcludedSlots에 모은다 - 운반 상자가 옮기는 중인 슬롯과, 지금 캐릭터로 날아오는
    /// 중인 원목(reservedItems)과 같은 종류의 슬롯. 할당 없이 재사용 버퍼만 채운다.
    /// </summary>
    private void CollectSwapExcludedSlots()
    {
        swapExcludedSlots.Clear();

        if (externallyLockedSlots != null && externallyLockedSlots.Count > 0)
        {
            foreach (InventorySlot locked in externallyLockedSlots)
            {
                swapExcludedSlots.Add(locked);
            }
        }

        if (reservedItems.Count == 0) return;

        int slotCount = Mathf.Min(currentSlotCount, inventorySlots.Count);

        for (int r = 0; r < reservedItems.Count; r++)
        {
            LogItem flying = reservedItems[r];
            if (flying == null || !flying.gameObject.activeInHierarchy || flying.MoveState != ItemMoveState.Sucking) continue;

            for (int i = 0; i < slotCount; i++)
            {
                if (inventorySlots[i].itemData is LogItemData logData
                    && logData.treeType == flying.treeType && logData.logState == flying.logState)
                {
                    swapExcludedSlots.Add(inventorySlots[i]);
                }
            }
        }
    }

    /// <summary>
    /// 제안 내용이 달라졌으면 한 번만 알린다. Update에서 매 프레임 호출된다.
    /// (슬롯 수가 10칸 상한이라 매 프레임 훑어도 부담이 없고, 요청이 없으면 곧바로 빠져나온다)
    /// </summary>
    private void UpdateLogSwapState()
    {
        using var _profile = PickupProfilerMarkers.LogSwapState.Auto();

        // 만료는 종류마다 따로 판정한다(TryFindLogSwapVictimSlot이 유효 시간이 지난 기록을 건너뛴다).
        LogSwapSlotInfo info = GetLogSwapInfo();
        if (LogSwapSlotInfo.IsSame(in info, in lastNotifiedSwapInfo)) return;

        lastNotifiedSwapInfo = info;
        SwapStateChangedEvent?.Invoke();
    }

    /// <summary>
    /// 제안할 거래(들어올 종류 + 버릴 슬롯)를 고른다. 종류 하나에 대한 규칙(자격·상한·선정)은 LogSwapRule 한 곳에 있고,
    /// 여기서는 살아 있는 기록 전부를 따져 이득이 가장 큰 거래를 고른다. 없으면 false.
    ///
    /// 한 번 띄운 거래의 버릴 슬롯(stickyVictimSlotIndex)은 그것이 무효가 될 때까지 유지한다 - 살아 있는 어느 종류
    /// 기준으로도 그 슬롯이 더는 후보가 아니게 되면 그때 전체를 다시 고른다. 유지하는 동안에도 들어올 종류
    /// (swapSelectedKind)는 같은 슬롯을 버리는 거래 중 이득이 가장 큰 쪽으로 맞춘다.
    /// (슬롯 수가 10칸 상한이고 종류 표도 78칸이라 매 프레임 훑어도 부담이 없고, 살아 있는 기록이 없으면 곧바로 빠져나온다)
    /// </summary>
    private bool TryFindLogSwapVictimSlot(out int _slotIndex)
    {
        _slotIndex = -1;

        float now = Time.time;

        // 만료 판정은 입력 처리가 같은 프레임에 Update보다 먼저 올 수 있으므로, 실행 경로
        // (ExecuteLogSwap → GetLogSwapInfo)도 항상 여기서 직접 확인한다.
        if (now - lastSwapRequestTime > SwapRequestLifetime)
        {
            swapSelectedKind = -1;
            stickyVictimSlotIndex = -1;
            return false;
        }

        if (now < swapCooldownUntil) return false;

        CollectSwapExcludedSlots();

        // 1. 띄워 둔 버릴 슬롯이 살아 있는 어느 종류 기준으로든 아직 후보면 그 슬롯을 그대로 두고, 들어올 종류만
        //    그 슬롯 기준 최선으로 맞춘다. 지금 들어올 종류의 기록이 살아 있는지를 조건으로 삼으면, 이득이 커서
        //    갈아탄 종류(예: 황금)의 기록만 먼저 만료될 때 처음 종류가 살아 있어도 2단계로 넘어가 슬롯이 옮겨 간다.
        if (stickyVictimSlotIndex >= 0)
        {
            int keptKind = SelectBestIncomingKindForSlot(stickyVictimSlotIndex, swapSelectedKind, now);
            if (keptKind >= 0)
            {
                swapSelectedKind = keptKind;
                _slotIndex = stickyVictimSlotIndex;
                return true;
            }
        }

        // 2. 살아 있는 기록 전부를 따져 이득이 가장 큰 거래를 고른다. 이득이 같으면 흡입 선점 순서
        //    (LogPickupOrder: 보석 등급 → 총가치 → 개당 가치)가 앞선 종류, 그것도 같으면 먼저 만난 종류다.
        int bestKind = -1;
        int bestSlotIndex = -1;
        long bestGain = 0;
        long bestUnitValue = LogValue.NONE;

        for (int kind = 0; kind < swapRequests.Length; kind++)
        {
            if (!IsSwapRequestLive(kind, now)) continue;

            long unitValue = LogValue.GetUnitValue(LogKind.TreeTypeOf(kind), LogKind.LogStateOf(kind));
            int incomingCount = swapRequests[kind].count;

            int victimIndex = LogSwapRule.SelectVictim(inventorySlots, currentSlotCount, unitValue,
                incomingCount, maxItemsPerSlot, swapExcludedSlots, -1, out long victimTotalValue);
            if (victimIndex < 0) continue;

            long gain = LogSwapRule.GetGain(unitValue, incomingCount, maxItemsPerSlot, victimTotalValue);

            if (bestKind < 0 || gain > bestGain
                || (gain == bestGain && LogPickupOrder.Compare(
                    LogKind.LogStateOf(kind), swapRequests[kind].groupValue, unitValue,
                    LogKind.LogStateOf(bestKind), swapRequests[bestKind].groupValue, bestUnitValue) < 0))
            {
                bestKind = kind;
                bestSlotIndex = victimIndex;
                bestGain = gain;
                bestUnitValue = unitValue;
            }
        }

        swapSelectedKind = bestKind;
        stickyVictimSlotIndex = bestSlotIndex;
        _slotIndex = bestSlotIndex;
        return bestSlotIndex >= 0;
    }

    /// <summary>
    /// 버릴 슬롯(_slotIndex)을 고정한 채, 그 슬롯을 버리는 거래 중 이득이 가장 큰 들어올 종류를 고른다. 없으면 -1
    /// (슬롯이 범위 밖이거나 제외 대상이거나, 살아 있는 어느 종류 기준으로도 후보가 아님 - 슬롯이 무효가 됐다는 뜻).
    /// 후보는 살아 있는 기록(= 최근 습득 범위에서 못 먹은 종류)뿐이고, 그 종류의 자격·상한(LogSwapRule.IsCandidate)을
    /// 이 슬롯이 통과해야 한다. 버릴 슬롯이 같으니 이득 차이는 곧 들어올 쪽 가치 차이다.
    /// 이득이 같으면 지금 종류(_currentKind)를 유지한다 - 개수가 오르내릴 때마다 종류가 왔다 갔다 하지 않게.
    /// 슬롯 범위·제외 판정은 LogSwapRule.SelectVictim의 sticky 경로와 같다. swapExcludedSlots는 호출 전에 채워져 있어야 한다.
    /// </summary>
    private int SelectBestIncomingKindForSlot(int _slotIndex, int _currentKind, float _now)
    {
        int slotCount = Mathf.Min(currentSlotCount, inventorySlots.Count);
        if (_slotIndex < 0 || _slotIndex >= slotCount) return -1;

        InventorySlot slot = inventorySlots[_slotIndex];
        if (swapExcludedSlots.Contains(slot)) return -1;

        int bestKind = -1;
        long bestGain = 0;

        for (int kind = 0; kind < swapRequests.Length; kind++)
        {
            if (!IsSwapRequestLive(kind, _now)) continue;

            long unitValue = LogValue.GetUnitValue(LogKind.TreeTypeOf(kind), LogKind.LogStateOf(kind));
            int incomingCount = swapRequests[kind].count;

            if (!LogSwapRule.IsCandidate(slot, unitValue, incomingCount, maxItemsPerSlot, out long victimTotal, out _)) continue;

            long gain = LogSwapRule.GetGain(unitValue, incomingCount, maxItemsPerSlot, victimTotal);
            if (bestKind < 0 || gain > bestGain || (gain == bestGain && kind == _currentKind))
            {
                bestKind = kind;
                bestGain = gain;
            }
        }

        return bestKind;
    }

    /// <summary>
    /// 교체를 실행한다. 고른 슬롯의 <b>데이터는 즉시 사라지고</b>(UI도 ItemRemoved로 곧바로 갱신된다),
    /// 흘리는 연출만 뒤따라 재생된다. 비워진 자리에는 다음 감지 틱에 바닥의 원목이 알아서 들어온다.
    /// </summary>
    /// <returns>실제로 버린 슬롯의 내용. 교체할 것이 없었으면 LogSwapSlotInfo.None.</returns>
    public LogSwapSlotInfo ExecuteLogSwap(Transform _dropOriginTransform)
    {
        LogSwapSlotInfo info = GetLogSwapInfo();
        if (!info.bHasSlot) return LogSwapSlotInfo.None;

        // 유저가 본 것과 지금 계산한 것이 다른 거래면 실행하지 않는다. 입력은 Update보다 먼저 처리되므로, 같은 프레임의
        // 감지 틱(FixedUpdate)에서 버릴 슬롯이 바뀌었어도 UI는 아직 전 프레임의 제안을 그리고 있다. 그때 실행하면 UI가
        // 보여준 적 없는 슬롯이 버려진다. 안내만 갱신하고 다음 입력을 기다린다(한 프레임 창이라 체감되지 않는다).
        if (!LogSwapSlotInfo.IsSameTrade(in info, in lastNotifiedSwapInfo))
        {
            UpdateLogSwapState();
            return LogSwapSlotInfo.None;
        }

        InventorySlot slot = inventorySlots[info.slotIndex];

        // DropAllItem과 같은 순서를 지킨다 - 슬롯을 먼저 비우고 나서 알려야 UI가 이미 비워진 데이터를
        // 읽는다. 알림을 먼저 하면 UI가 아직 남아 있는 데이터를 그린 채로 굳는다.
        itemDataPool.Release((ItemData)slot.itemData);
        slot.Setup(null, 0);

        // 알림은 한 번이면 된다. ItemRemovedFromInventorySignal은 개수를 싣지 않고 구독자도
        // "인벤토리 UI를 다시 읽어라" 하나뿐이라, count번 부르면 같은 프레임에 슬롯 전체 재바인딩과
        // 용량바 연출이 count번 되풀이될 뿐 결과는 같다. 교체는 한 슬롯을 통째로 버리는 기능이라
        // count가 슬롯 최대 중첩까지 커진다.
        ItemRemoved();

        UpdateInventoryEmptyState();

        // 자리가 생겼으니 이번 요청은 끝났다. 잠시 쉬었다가, 여전히 못 먹는 상황이면 감지 틱이 다시 찍는다.
        swapCooldownUntil = Time.time + SwapCooldown;
        ClearLogSwapRequest();
        UpdateLogSwapState();

        Vector3 dropPos = _dropOriginTransform != null ? _dropOriginTransform.position : transform.position;
        PlayLogDropVisuals(info.treeType, info.logState, info.count, dropPos);

        return info;
    }

    public void ExpandInventorySlotCnt(float _amount)
    {
        currentSlotCount = Mathf.Min(currentSlotCount + (int)_amount, SYSTEM_VAR.MAX_INVENTORY_CNT);
        InventorySpecChangedEvent?.Invoke();
    }

    public void LogCapacityIncrease(float _amount)
    {
        maxItemsPerSlot += (int)_amount;

        // "보이는 만큼"의 상한이 슬롯 용량이므로, 특성으로 용량이 바뀌면 흡입 정렬 쪽에도 알린다.
        LogValue.SetSlotCapacity(maxItemsPerSlot);
    }

    /// <summary>
    /// 원석 주머니 한도를 늘린다("원석 주머니 확장" 특성 - SC_GemOrePouchExpansion).
    /// 한도가 줄어도(특성 Undo) 갖고 있던 원석을 깎지는 않는다 - 더 담지 못할 뿐이다.
    /// </summary>
    public void IncreaseGemOrePouchCapacity(float _amount)
    {
        gemOrePouchCapacity = Math.Max(0, gemOrePouchCapacity + (long)_amount);

        // 슬롯 증설(ExpandInventorySlotCnt)과 같은 통로로 알린다. 이 이벤트는
        // InventorySpecChangedSignal -> UIView_Popup.InventorySpecChanged -> UI_Inventory.Refresh로
        // 이어지므로, 특성으로 주머니가 커지는 즉시 HUD가 새 한도를 읽어간다.
        InventorySpecChangedEvent?.Invoke();
    }

    public void LoadSaveData(InventorySaveData _data)
    {
        money = MoneyLimit.Clamp(_data.money);
        carrot = _data.carrot;
        goldOre = _data.goldOre;
        diamondOre = _data.diamondOre;
        prismOre = _data.prismOre;

        // 이 필드가 없던 예전 세이브는 false로 읽힌다. 그때는 보유량으로 되짚어, 이미 캐 둔
        // 원석이 HUD에서 사라지지 않게 한다. 용광로가 없던 시절의 세이브라 "원석이 용광로에
        // 들어가 있어 보유량만 0"인 경우가 존재할 수 없으므로, 보유량만 봐도 판정이 정확하다.
        bHasEverAcquiredGoldOre = _data.bHasEverAcquiredGoldOre || goldOre > 0;
        bHasEverAcquiredDiamondOre = _data.bHasEverAcquiredDiamondOre || diamondOre > 0;
        bHasEverAcquiredPrismOre = _data.bHasEverAcquiredPrismOre || prismOre > 0;

        // 주머니 한도는 복원하지 않는다. 스킬 트리 복원이 시작 한도 위에 특성 몫을 다시 얹어
        // 이미 맞는 값이 들어와 있다(필드 선언부 주석 참고).

        // 기존 슬롯 초기화 (풀 반환)
        for (int i = 0; i < inventorySlots.Count; i++)
        {
            if (inventorySlots[i].itemData is ItemData itemData)
            {
                itemDataPool.Release(itemData);
            }
            inventorySlots[i].Setup(null, 0);
        }

        // 데이터 복구
        if (_data.slots != null)
        {
            for (int i = 0; i < _data.slots.Count; i++)
            {
                if (i >= inventorySlots.Count) break;

                var slotData = _data.slots[i];
                if (slotData.itemSaveData.itemType != ItemType.None)
                {
                    ItemData newData = itemDataPool.Get(slotData.itemSaveData.itemType);
                    if (newData != null)
                    {
                        newData.color = slotData.itemSaveData.color; // 컬러 복구

                        // 타입별 세부 정보 복구
                        if (newData is LogItemData logData)
                        {
                            logData.treeType = slotData.itemSaveData.treeType;
                            logData.logState = slotData.itemSaveData.logState;

                            var typeData = logItemTypeDataBase.Get(logData.treeType);
                            if (typeData != null)
                            {
                                // 황금/다이아/무지개 원목은 상태별 스프라이트를 써야 한다.
                                logData.sprite = typeData.GetSprite(logData.logState);
                            }
                        }
                        else if (newData is LootItemData lootData)
                        {
                            lootData.lootType = slotData.itemSaveData.lootType;
                        }

                        inventorySlots[i].Setup(newData, slotData.totalCount);

                        // 상세 나무 종류 개수 복구 (Log 아이템인 경우)
                        if (slotData.treeTypeCounts != null && slotData.treeTypeCounts.Length > 0)
                        {
                            inventorySlots[i].LoadTreeTypeCounts(slotData.treeTypeCounts);
                        }
                    }
                }
            }
        }

        SpendMoneyEvent?.Invoke();
        InventorySpecChangedEvent?.Invoke();
        UpdateInventoryEmptyState();
        Debug.Log("[InventoryManager] Inventory Save Data Loaded.");
    }

    /// <summary>
    /// 던전 입장 시점(DungeonStartSignal)에 인벤토리에 남아있는 원목을 오프로드 컨테이너로 전량
    /// 이전한다(연출 없이 즉시 커밋 - 이 시점엔 캐릭터가 아직 조작 불가 상태라 날아가는 연출이 의미
    /// 없다). 컨테이너 쪽에 자리가 있는지 먼저 확인 후 성공했을 때만 인벤토리에서 차감해야
    /// 데이터 증발을 막을 수 있다. 컨테이너가 가득 차서
    /// 더 이상 옮길 수 없으면 그 시점에서 중단하고 남은 수량은 인벤토리에 그대로 남긴다.
    /// </summary>
    public int TransferAllLogItemsToOffroadContainer(OffroadContainer _container)
    {
        if (_container == null) return 0;

        int transferredCount = 0;

        for (int i = 0; i < currentSlotCount; i++)
        {
            InventorySlot slot = inventorySlots[i];
            if (!(slot.itemData is LogItemData logData) || slot.totalCount <= 0) continue;

            while (slot.totalCount > 0)
            {
                if (!_container.TryAddLogItemDataDirect(logData, logData.logState, false))
                    break;

                slot.TakeOneItem();
                transferredCount++;
                ItemRemoved();
            }

            if (slot.totalCount <= 0)
            {
                ItemDeleted(slot);
            }
        }

        return transferredCount;
    }

    // 원목 보험 증서 선별 버퍼(탈진마다 새로 할당하지 않도록 재사용한다).
    private readonly List<InventorySlot> insuranceSlotOrder = new List<InventorySlot>(SYSTEM_VAR.MAX_INVENTORY_CNT);
    private readonly List<(TreeType treeType, LogState logState)> insuranceVisualPlan = new List<(TreeType, LogState)>(32);

    /// <summary>
    /// "원목 보험 증서" 효과: 탈진으로 유실되기 직전, 가방 원목 일부를 운반 상자로 옮긴다(데이터는 즉시 커밋).
    /// 반드시 DropAllItem보다 먼저 호출해야 한다 - 여기서 빼낸 만큼 줄어든 슬롯을 DropAllItem이 유실 처리한다.
    ///
    /// 랜덤이 아니라 <b>슬롯마다</b> 그 슬롯 개수의 비율(반올림)만큼이다. 가치가 높은 슬롯부터 옮기고, 상자에
    /// 그 원목을 받을 자리가 없으면 그 슬롯은 거기서 멈추고 다음 슬롯으로 넘어간다(상자의 여유는 나무 종류·등급
    /// 조합별로 판정되므로, 한 조합이 막혀도 다른 조합은 아직 들어갈 수 있다).
    ///
    /// 옮긴 원목은 곧바로 캐릭터에게서 상자로 날아가는 연출로 보여주고, 유실 원목 분출(DropAllItem)은 그 뒤에 나온다.
    /// </summary>
    /// <param name="_dropVisualDelay">보험 연출이 다 나간 뒤 분출을 시작하려면 DropAllItem에 넘길 지연(옮긴 게 없으면 0)</param>
    /// <returns>상자로 옮긴 원목 수</returns>
    public int RescueInsuredLogs(OffroadContainer _container, Transform _charTransform, out float _dropVisualDelay)
    {
        _dropVisualDelay = 0f;
        if (_container == null || _charTransform == null) return 0;

        float ratio = _container.LogInsuranceRatio;
        if (ratio <= 0f) return 0;

        insuranceSlotOrder.Clear();
        for (int i = 0; i < currentSlotCount; i++)
        {
            if (inventorySlots[i].itemData is LogItemData && inventorySlots[i].totalCount > 0)
            {
                insuranceSlotOrder.Add(inventorySlots[i]);
            }
        }

        if (insuranceSlotOrder.Count == 0) return 0;

        // 개당 가치가 높은 순, 같으면 많이 쌓인 순.
        insuranceSlotOrder.Sort(CompareInsuranceOrder);

        insuranceVisualPlan.Clear();
        int rescuedCount = 0;

        for (int i = 0; i < insuranceSlotOrder.Count; i++)
        {
            InventorySlot slot = insuranceSlotOrder[i];
            LogItemData logData = (LogItemData)slot.itemData;

            // 반올림(.5는 올림). 5 x 0.3이 float로 1.4999…가 되어 .5가 내려가지 않도록 아주 작은 값을 더한다.
            int target = Mathf.Min(slot.totalCount, Mathf.FloorToInt(slot.totalCount * ratio + 0.5f + 0.0001f));

            for (int j = 0; j < target && slot.totalCount > 0; j++)
            {
                // 상자에 자리가 있는지 먼저 확인하고, 성공했을 때만 가방에서 뺀다(반대 순서면 실패 시 데이터가 증발한다).
                if (!_container.TryAddLogItemDataDirect(logData, logData.logState, false)) break;

                insuranceVisualPlan.Add((logData.treeType, logData.logState));
                slot.TakeOneItem();
                rescuedCount++;
                ItemRemoved();
            }

            if (slot.totalCount <= 0)
            {
                ItemDeleted(slot);
            }
        }

        if (rescuedCount > 0)
        {
            // 보험 연출을 먼저 바로 날리고, 남은 원목의 분출(DropAllItem)은 보험 원목이 다 발사된 다음부터 나간다.
            _dropVisualDelay = _container.PlayInsuredLogVisuals(insuranceVisualPlan, _charTransform.position, 0f);
        }

        return rescuedCount;
    }

    private static int CompareInsuranceOrder(InventorySlot _a, InventorySlot _b)
    {
        LogItemData a = (LogItemData)_a.itemData;
        LogItemData b = (LogItemData)_b.itemData;

        long unitA = LogValue.GetUnitValue(a.treeType, a.logState);
        long unitB = LogValue.GetUnitValue(b.treeType, b.logState);
        if (unitA != unitB) return unitB.CompareTo(unitA);

        return _b.totalCount.CompareTo(_a.totalCount);
    }

    /// <param name="_visualDelay">분출 연출을 시작하기 전 대기 시간(데이터는 지연 없이 즉시 비운다). 원목 보험 증서 연출 뒤에 나오게 할 때 쓴다.</param>
    public int DropAllItem(Transform _charTransform, float _visualDelay = 0f)
    {
        if (_charTransform == null) return 0;

        int totalDroppedCount = 0;
        Vector3 startPos = _charTransform.position;

        // 실제로 보유한 나무 종류가 골고루 섞이도록 라운드로빈으로 짠, 최대 MaxDropVisualCount개의 연출 순서
        // (TreeType/LogState 값만 미리 복사해둔다 - 아래에서 슬롯이 비워지며 원본 LogItemData가 풀로 반환/리셋되므로
        //  코루틴이 나중에 참조를 그대로 쓰면 안 된다)
        List<(TreeType treeType, LogState logState)> dropVisualPlan = BuildLogDropVisualPlan();

        for (int i = 0; i < currentSlotCount; i++)
        {
            InventorySlot slot = inventorySlots[i];
            if (slot.itemData == null || slot.totalCount <= 0) continue;

            int count = slot.totalCount;
            totalDroppedCount += count;

            // 슬롯 비우기 및 데이터 반환. 반드시 ItemRemoved()보다 먼저 해야 한다 - ItemRemoved()는
            // 인벤토리 UI 전체 갱신(UIView_Popup.ItemRemovedFromInventory → UI_Inventory.UpdateSlots)을
            // 유발하고 UI는 그때그때 슬롯 데이터를 다시 읽으므로, 비우기 전에 알리면 UI가 아직 안 비워진
            // 데이터를 그린다. 그러면 마지막으로 처리한 슬롯은 비워진 뒤 갱신을 유발할 이벤트가 더 없어
            // 화면에 그대로 남는다. 루프 뒤의 LoosAllInventoryItemSignal이 한 번 더 UI를 맞춰주지만
            // (UIView_Popup.LoosAllInventoryItems) 그건 안전망일 뿐이고, 근본 순서는 여기서 지킨다.
            itemDataPool.Release((ItemData)slot.itemData);
            slot.Setup(null, 0);

            for (int j = 0; j < count; j++)
            {
                ItemRemoved();
            }
        }

        UpdateInventoryEmptyState();
        LoosAllInventoryItemEvent?.Invoke();

        // 데이터는 위에서 즉시 전량 제거하고, 화면 연출만 한 번에 몰아서 터지지 않도록 순차적으로 하나씩 발사한다
        if (dropVisualsCoroutine != null)
        {
            StopCoroutine(dropVisualsCoroutine);
            dropVisualsCoroutine = null;
        }

        if (dropVisualPlan.Count > 0)
        {
            bDropVisualFlyingLayer = false;
            dropVisualsCoroutine = StartCoroutine(SpawnDropVisualsRoutine(dropVisualPlan, startPos, _visualDelay));
        }

        return totalDroppedCount;
    }

    /// <summary>
    /// 같은 종류의 원목 여러 개를 "흘리는" 연출만 재생한다(데이터는 건드리지 않는다).
    ///
    /// 교체 시스템이 버린 슬롯을 DropAllItem과 같은 모습으로 흘리기 위해 쓴다. 운반 상자 쪽 교체도
    /// 이 통로를 쓰므로(연출 시작 위치만 상자 위치로 준다) 흘리는 연출의 구현은 한 곳에만 있다.
    ///
    /// 진행 중이던 흘리기 연출이 있으면 DropAllItem과 마찬가지로 끊고 새로 시작한다.
    /// </summary>
    public void PlayLogDropVisuals(TreeType _treeType, LogState _logState, int _count, Vector3 _startPos,
        bool _bFlyingSortingLayer = false)
    {
        if (_count <= 0) return;

        bDropVisualFlyingLayer = _bFlyingSortingLayer;

        // 버퍼를 다시 채우기 전에 진행 중인 연출을 먼저 멈춘다 - 그 코루틴이 같은 버퍼를 읽고 있을 수 있다.
        if (dropVisualsCoroutine != null)
        {
            StopCoroutine(dropVisualsCoroutine);
            dropVisualsCoroutine = null;
        }

        swapDropVisualPlan.Clear();

        int visualCount = Mathf.Min(MaxDropVisualCount, _count);
        for (int i = 0; i < visualCount; i++)
        {
            swapDropVisualPlan.Add((_treeType, _logState));
        }

        dropVisualsCoroutine = StartCoroutine(SpawnDropVisualsRoutine(swapDropVisualPlan, _startPos));
    }

    public float GetDropVisualDuration()
    {
        int totalLogCount = 0;
        for (int i = 0; i < currentSlotCount; i++)
        {
            if (inventorySlots[i].itemData is LogItemData && inventorySlots[i].totalCount > 0)
            {
                totalLogCount += inventorySlots[i].totalCount;
            }
        }
        int count = Mathf.Min(MaxDropVisualCount, totalLogCount);
        if (count <= 0) return 0f;
        return (count - 1) * DropVisualInterval;
    }

    // DropAllItem에서 실제로 보유 중인 나무 종류(로그 슬롯)가 골고루 섞이도록 라운드로빈으로 연출 순서를 짠다.
    // 예) Oak 20개 + Pine 10개를 들고 있을 때 상한이 15라면, 어느 한 종류가 몰리지 않고
    // Oak-Pine-Oak-Pine... 순서로 번갈아 섞여서 최대 15개까지 순서대로 날아가도록 한다.
    private List<(TreeType treeType, LogState logState)> BuildLogDropVisualPlan()
    {
        List<(TreeType treeType, LogState logState)> plan = new List<(TreeType, LogState)>(MaxDropVisualCount);

        List<int> logSlotIndices = new List<int>();
        for (int i = 0; i < currentSlotCount; i++)
        {
            if (inventorySlots[i].itemData is LogItemData && inventorySlots[i].totalCount > 0)
            {
                logSlotIndices.Add(i);
            }
        }

        if (logSlotIndices.Count == 0) return plan;

        int[] remaining = new int[currentSlotCount];
        int totalLogCount = 0;
        for (int i = 0; i < logSlotIndices.Count; i++)
        {
            int slotIndex = logSlotIndices[i];
            remaining[slotIndex] = inventorySlots[slotIndex].totalCount;
            totalLogCount += remaining[slotIndex];
        }

        int visualTarget = Mathf.Min(MaxDropVisualCount, totalLogCount);

        int cursor = 0;
        while (plan.Count < visualTarget)
        {
            int slotIndex = logSlotIndices[cursor % logSlotIndices.Count];
            if (remaining[slotIndex] > 0)
            {
                LogItemData logData = (LogItemData)inventorySlots[slotIndex].itemData;
                plan.Add((logData.treeType, logData.logState));
                remaining[slotIndex]--;
            }
            cursor++;
        }

        return plan;
    }

    // 미리 짜둔 순서(_plan)대로 나무 연출을 하나씩 연달아 발사한다.
    private IEnumerator SpawnDropVisualsRoutine(List<(TreeType treeType, LogState logState)> _plan, Vector3 _startPos,
        float _delay = 0f)
    {
        if (_delay > 0f)
        {
            yield return new WaitForSeconds(_delay);
        }

        for (int i = 0; i < _plan.Count; i++)
        {
            SpawnDropVisual(_plan[i].treeType, _plan[i].logState, _startPos);

            if (i < _plan.Count - 1)
            {
                yield return new WaitForSeconds(DropVisualInterval);
            }
        }

        dropVisualsCoroutine = null;
    }

    private void SpawnDropVisual(TreeType _treeType, LogState _logState, Vector3 _startPos)
    {
        LogItem logItem = logItemPoolingManager.GetLogItem(_treeType, _logState);
        if (logItem == null) return;

        logItem.SetbCanAcquired(false);
        logItem.transform.position = _startPos;
        logItem.SetInventoryChecker(this);
        logItem.IsDropItem(true);

        if (bDropVisualFlyingLayer)
        {
            // 상자 전송 연출(TransferOneSlotVisualRoutine)과 같은 레이어/순서 - 상자 스프라이트 위로 보인다.
            logItem.SetFlyingItemSortingLayer();
            logItem.spriteRenderer.sortingOrder = 100;
        }

        // 포물선 비행 도중 서서히 알파가 0이 되어, 착지하지 않고 공중에서 사라지는 연출
        logItem.SetFadeAndVanish(true);
        logItem.LogItemVanishedEvent -= LogItemVanished;
        logItem.LogItemVanishedEvent += LogItemVanished;

        activeDroppedItems.Add(logItem);

        // 나무를 벨 때(LogItemController.SpawnLogItem)와 같은 방식의 포물선 운동: 캐릭터 머리 위로
        // 높이 솟구쳤다가 무작위 방향으로 퍼지며 빙글빙글 회전하도록 한다.
        Vector2 randomDir = UnityEngine.Random.insideUnitCircle.normalized;
        float randomDist = UnityEngine.Random.Range(1.25f, 1.75f);
        Vector3 endPos = _startPos + new Vector3(randomDir.x, randomDir.y * 0.5f, 0f) * randomDist;

        float height = UnityEngine.Random.Range(1.8f, 2.8f);
        float randomRotation = UnityEngine.Random.Range(1, 3) * 360f * (UnityEngine.Random.value > 0.5f ? 1f : -1f);

        logItem.SetVfxComponent(vfxComponent);
        logItem.Launch(_startPos, endPos, height, randomRotation, 1f / DropVisualSpeedMul);

        Sound.PlayUI(SoundID.OutItem);

        // 원목이 하나씩 순차적으로 튀어나가므로, 흘릴 때마다 1~2틱짜리 진동이 톡톡 이어진다.
        Rumble.Play(EHapticEvent.ItemDropped);
    }

    // 공중에서 페이드아웃되어 사라지는 연출(DropAllItem)이 끝난 LogItem을 즉시 풀로 반환한다.
    private void LogItemVanished(LogItem _item)
    {
        _item.LogItemVanishedEvent -= LogItemVanished;
        activeDroppedItems.Remove(_item);
        logItemPoolingManager.ReturnLogItem(_item);
    }

    public void ReleaseAllDroppedItem()
    {
        reservedItems.Clear();

        // 아직 순차 발사 중이던 나머지 연출은 씬 전환 시점에 더 이상 의미가 없으므로 중단한다
        if (dropVisualsCoroutine != null)
        {
            StopCoroutine(dropVisualsCoroutine);
            dropVisualsCoroutine = null;
        }

        if (activeDroppedItems.Count == 0) return;

        for (int i = 0; i < activeDroppedItems.Count; i++)
        {
            // 페이드아웃이 끝나기 전에 씬이 전환되는 경우를 대비해, 풀로 되돌리기 전에 구독을 먼저 해제한다
            // (해제하지 않으면 ReturnLogItem 이후 이 인스턴스가 재사용될 때 이전 구독이 남아있게 된다)
            activeDroppedItems[i].LogItemVanishedEvent -= LogItemVanished;
            logItemPoolingManager.ReturnLogItem(activeDroppedItems[i]);
        }
        activeDroppedItems.Clear();
    }

    public void ItemAdded()
    {
        ItemAddedEvent?.Invoke();
    }

    public void ItemRemoved()
    {
        ItemRemovedEvent?.Invoke();
    }

    public void TriggerItemCantAcquied()
    {
        ItemCantAcquiedEvent?.Invoke();
    }

    public void TriggerInventoryIsFull()
    {
        InventoryIsFullEvent?.Invoke();
    }

    public void SetMoney(long _money)
    {
        money = MoneyLimit.Clamp(_money);
    }

    private void UpdateInventoryEmptyState()
    {
        bool isEmpty = true;
        for (int i = 0; i < currentSlotCount; i++)
        {
            if (inventorySlots[i].itemData != null && inventorySlots[i].totalCount > 0)
            {
                isEmpty = false;
                break;
            }
        }
        bInventoryIsEmpty = isEmpty;
    }
}
