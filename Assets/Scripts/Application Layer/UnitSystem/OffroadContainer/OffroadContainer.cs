using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class OffroadContainer : MonoBehaviour, IInventory, IOffroadContainerCH, IStoragePopupAlphaSource
{
    public event Action ItemTransferToContainerEvent;

    // 플레이어가 넣은 아이템이 실제로 컨테이너 슬롯에 적재된 순간, 아이템 하나마다 발행된다.
    // (ItemType, 적재 수량) - 커밋은 착지 시점(UpdateFlyingItems)에 일어나므로 여기서만 정확히 알 수 있다.
    public event Action<ItemType, int> ItemStoredFromCharacterEvent;
    public event Action ContainerOpenedEvent;
    public event Action ContainerClosedEvent;
    public event Action<bool> InteractStateEvent;
    public event Action ContainerUpdatedEvent;
    public event Action SpecChangedEvent;
    public event Action InventoryIsFullEvent { add { } remove { } }

    // 외부 의존성
    private IInventory characterInventory;
    private InventoryManager characterInventoryManager;
    private Transform charTransform;
    private Character character;
    private LogItemPoolingManager logItemPoolManager;
    [SerializeField] private LogItemTypeDataBase logItemTypeDataBase;

    // 내부 의존성
    [SerializeField] private int currentSlotCount = 2; // 기본 슬롯 2개
    [SerializeField] private int maxItemsPerSlot = 5; // 슬롯당 최대 보관 개수
    [SerializeField] private List<InventorySlot> inventorySlots = new List<InventorySlot>(SYSTEM_VAR.MAX_INVENTORY_CNT);
    [SerializeField] private float transferInterval = 0.5f;

    // 타입별 아이템 데이터 풀링 (GC 최적화)
    private ItemDataPool itemDataPool;

    IReadOnlyList<IInventorySlot> IInventory.inventorySlots => inventorySlots;
    long IInventory.money => 0;
    long IInventory.carrot => 0;
    public int maxCapacity => currentSlotCount * maxItemsPerSlot;
    public int currentItemCount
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

    public int maxItemCntPerSlot => maxItemsPerSlot;

    private const string PLAYER_TAG = "Player";

    // 시각적 연출을 위한 변수
    private Coroutine transferCoroutine;
    // CancelPlayerTransfer()가 올리는 값. 진행 중인 슬롯 전송이 시작 때 값과 달라지면 발사를 멈춘다.
    private int playerTransferGeneration = 0;
    private const float FLY_INTERVAL = 0.075f;
    // 플레이어 전송에서 밀린 발사를 한 번에 따라잡는 최대 시간. 프레임 하나가 이보다 길게 멈추면(로딩 렉 등)
    // 초과분은 버린다 - 그렇지 않으면 한 프레임에 원목 수십 개가 같은 자리에서 한꺼번에 튀어나간다.
    private const float MAX_FLY_CATCHUP = 0.1f;
    // 전송 연출 간격 대기 객체 - itemTransferSpeedMul이 바뀔 때만 재생성한다(아이템마다 new WaitForSeconds를 피한다).
    private WaitForSeconds flyIntervalWait;
    private float flyIntervalWaitSeconds = -1f;

    private struct FlyingTransferItem
    {
        public LogItem item;
        public bool toCharacter;
        public bool fromCharacter;
        // null이 아니면 toCharacter 경로 대신 이 운반 NPC(예: OffroadPorterNPC)의 인벤토리로 도착 처리한다.
        public LumberjackInventoryComponent toCarrier;
        // 이 아이템이 flyingItems에 들어온 뒤 경과한 시간. 정상적인 비행은 길어도 1~2초 안에 끝나므로,
        // FLYING_TIMEOUT을 넘기면 연출 버그 등으로 영영 도착하지 않는 것으로 보고 강제로 도착 처리한다.
        public float elapsedTime;
        // 묶음 발사(TransferBurstPacer)에서 첫 원목이 아닌 것. 같은 묶음은 같은 프레임에 착지하므로 착지 피드백
        // (효과음·진동·흔들림·바운스)은 첫 원목만 내고 이 원목은 데이터만 커밋한다.
        public bool bMuteFeedback;
        // 자동 적재 2로 휴식 범위·상자 사정권 밖에서, 상자가 화면 밖에 있을 때 보낸 것(IsFarAutoLoading).
        // 착지 때 카메라 흔들림·진동은 내지 않는다. 바운스와 위치 기준 효과음은 그대로다.
        public bool bFarAutoLoad;
    }
    private const float FLYING_TIMEOUT = 5f;
    private List<FlyingTransferItem> flyingItems = new List<FlyingTransferItem>(32);
    private List<FlyingTransferItem> dismissingItems = new List<FlyingTransferItem>(16);
    // 데이터는 이미 목적지에 커밋됐고 비행/착지 연출만 남은 아이템(CommitAllFlyingItemsNow 참고).
    // flyingItems와 분리해 두어야 여유공간 계산이나 저장 정산에서 중복으로 세어지지 않는다.
    private List<FlyingTransferItem> committedFlyingItems = new List<FlyingTransferItem>(16);
    private bool bFlyingPaused = false;

    [Header("Get/Out 아이템 사운드")]
    [SerializeField] private float depositPitchStep = 0.05f; // 상자에 연속으로 넣을 때마다 GetItem 피치가 오르는 정도
    [SerializeField] private float depositVolumeBoostMax = 1.3f; // 피치가 최대(1.5)에 도달했을 때의 볼륨 배율
    // 마지막 전송(납품/인출) 이후 이 시간(초) 동안 추가 전송이 없으면 다음 전송 시점에 피치를 초기화한다.
    // 플레이어의 물리적 콜라이더 Exit(트리거 경계에서의 미세한 흔들림 등)에 의존하지 않도록,
    // "흐름이 끊겼다"는 판정을 실제 전송 간격 기준으로 바꾼 것이다.
    [SerializeField] private float depositPitchResetTimeout = 1f;
    private const float DEPOSIT_PITCH_MIN = 1.0f;
    private const float DEPOSIT_PITCH_MAX = 1.5f;

    // 납품(컨테이너로 들어오는 방향, toCharacter=false)은 캐릭터가 넣든 NPC가 넣든 "컨테이너가
    // 채워지는 흐름" 하나로 취급해 피치를 공유한다 - 누가 넣었는지는 중요하지 않다.
    private float currentDepositPitch = DEPOSIT_PITCH_MIN;
    private float lastDepositPitchTime = -999f;

    // 인출(캐릭터/운반 NPC 쪽으로 나가는 방향, toCharacter=true)은 "누가 가져가는가"에 따라 서로
    // 독립된 흐름으로 취급해야 한다. 캐릭터는 아래 전용 필드를, 운반 NPC는 carrier별 항목
    // (carrierWithdrawPitches)을 각각 사용하므로, 캐릭터와 포터가 동시에 인출하거나 포터 여러 명이
    // 동시에 인출해도 서로의 피치 진행을 방해하지 않는다.
    private float currentWithdrawPitchCharacter = DEPOSIT_PITCH_MIN;
    private float lastWithdrawPitchTimeCharacter = -999f;

    // 운반 NPC 1명당 하나씩 갖는 인출 피치 상태. PlayDepositPitchSound에 필드를 ref로 넘기기 위해
    // (List<struct>는 인덱스 되쓰기가 필요해 ref를 못 넘긴다) 참조 타입으로 둔다.
    private class WithdrawPitchState
    {
        public LumberjackInventoryComponent carrier;
        public float pitch;
        public float lastTime;
    }
    // 포터는 많아야 수 명 수준(TownUnitSpawner.npcCount 기본 3, 스킬로 증가)이라 선형 탐색으로 충분하고,
    // 매 프레임이 아니라 아이템 착지 시점에만 조회되므로 비용이 무시할 수준이다.
    private readonly List<WithdrawPitchState> carrierWithdrawPitches = new List<WithdrawPitchState>(8);

    private HashSet<InventorySlot> transferringSlots = new HashSet<InventorySlot>();
    private LogItemData arrivalDataBuffer = new LogItemData();
    private SpriteRenderer sr;
    private Transform visualTransform;
    private float bounceTime = 1f;
    private const float BOUNCE_DURATION = 0.2f;

    private bool bCollisionEnabled = true;

    private bool bInTown = true;

    private InputManager inputManager;
    public bool bCanInteract = false;
    private bool bPhysicalOverlapped = false;
    private bool bLastInteractState = false;
    private float lastTransferTime = -1.0f;
    private bool bCanReach = true;

    // 컨테이너 연출 이벤트 제어 변수
    private bool bContainerOpen = false;
    private float closeTimer = -1f;

    private bool bContainerVisualOpened = false;
    private bool bIsInteracting = false;
    // 지금 진행 중인 "닫힘->열림" 연출이 플레이어의 상호작용 키 입력으로 시작된 것인지 표시하는 1회성
    // 플래그. bIsInteracting(키를 누르고 있는 동안만 true)을 대신 쓰면, 연출이 끝나기 전에 키를 놓아도
    // (짧게 탭만 해도) SetContainerVisualOpened(true) 시점엔 이미 false가 되어 전송이 시작되지 않는
    // 문제가 있었다. 이 플래그는 SetContainerVisualOpened(true)에서 한 번 소비되면 즉시 false로 리셋된다.
    private bool bPlayerOpenRequested = false;

    public Collider2D col;

    public float itemTransferSpeedMul = 1f;
    private PercentAccumulator itemTransferSpeedAccum;
    public float colliderRangeMul =1f;
    private PercentAccumulator colliderRangeAccum;

    public void Initialize(IInventory _characterInventory, InputManager _inputManager)
    {
        if (itemDataPool == null) itemDataPool = new ItemDataPool(CreateItemData);

        characterInventory = _characterInventory;
        characterInventoryManager = _characterInventory as InventoryManager;

        // 인벤토리 교체가 "지금 상자로 꺼내 옮기는 중인 가방 슬롯"을 버리지 않도록 같은 집합을 보게 한다.
        characterInventoryManager?.RegisterExternallyLockedSlots(transferringSlots);

        // 자동 적재 2로 보내는 중 가방이 막혔을 때, 상자에 자리가 있는 원목은 가방을 거치지 않고 받는다(직행 줍기).
        characterInventoryManager?.RegisterDirectPickupReserver(TryReserveDirectPickup);
        inputManager = _inputManager;

        logItemPoolManager = GetComponent<LogItemPoolingManager>();
        logItemPoolManager.Initialize(false);

        col = GetComponent<Collider2D>();

        sr = GetComponent<SpriteRenderer>();

        lastTransferTime = -transferInterval;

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

        BindEvents();
    }

    public void SetVisualTransform(Transform _transform)
    {
        visualTransform = _transform;
    }

    public void SetCharacterTransform(Transform _transform)
    {
        charTransform = _transform;
    }

    public void SetCharacter(Character _character)
    {
        character = _character;
    }

    private void Update()
    {
        UpdateFlyingItems(Time.deltaTime);
        UpdateBounce(Time.deltaTime);
        UpdateContainerState(Time.deltaTime);
        UpdateLogSwapState(Time.deltaTime);
        UpdateAutoLoad(Time.deltaTime);
        PruneDirectPickups();
        UpdateRemoteLogTransport(Time.deltaTime);
    }

    private void UpdateFlyingItems(float _deltaTime)
    {
        UpdateDismissingItems(_deltaTime);

        // 데이터는 이미 커밋됐고 연출만 남은 아이템은 일시정지와 무관하게 끝까지 날아가 착지한다.
        UpdateCommittedFlyingItems(_deltaTime);

        if (bFlyingPaused) return;

        for (int i = flyingItems.Count - 1; i >= 0; i--)
        {
            var flyingData = flyingItems[i];

            if (AdvanceFlight(ref flyingData, _deltaTime))
            {
                flyingItems[i] = flyingData;
                continue;
            }

            // 도착 연출 완료(정상 도착 또는 타임아웃 강제 처리) - 실제 데이터 추가
            // 커밋보다 먼저 flyingItems에서 빼야 한다 - 커밋 중 발행되는 이벤트를 받은 쪽이 여유공간
            // 계산(pendingCount)을 다시 하더라도 이미 커밋된 이 아이템이 중복으로 잡히지 않게 하기 위해서다.
            flyingItems.RemoveAt(i);
            CommitFlyingItemData(flyingData);
            PlayArrivalFeedback(flyingData);
            logItemPoolManager.ReturnLogItem(flyingData.item);
        }
    }

    /// <summary>
    /// 데이터 커밋이 끝난 아이템(committedFlyingItems)의 남은 비행 연출을 진행하고, 착지하면 피드백만
    /// 재생한 뒤 풀로 돌려보낸다. 데이터는 CommitAllFlyingItemsNow에서 이미 들어갔으므로 여기서 다시
    /// 커밋하지 않는다.
    /// </summary>
    private void UpdateCommittedFlyingItems(float _deltaTime)
    {
        for (int i = committedFlyingItems.Count - 1; i >= 0; i--)
        {
            var flyingData = committedFlyingItems[i];

            if (AdvanceFlight(ref flyingData, _deltaTime))
            {
                committedFlyingItems[i] = flyingData;
                continue;
            }

            committedFlyingItems.RemoveAt(i);

            // 이 목록은 결과창 직전(CommitAllFlyingItemsNow)에만 채워지므로, 여기서 착지하는 원목은
            // 결과창이 떠 있는 동안 떨어지는 것이다. 결과창 위에서 화면이 흔들리지 않도록 셰이크만 끈다.
            PlayArrivalFeedback(flyingData, false);
            logItemPoolManager.ReturnLogItem(flyingData.item);
        }
    }

    /// <summary>
    /// 비행 연출을 한 프레임 진행한다. 아직 날아가는 중이면 true, 도착했으면(또는 타임아웃) false.
    /// </summary>
    private bool AdvanceFlight(ref FlyingTransferItem _flyingData, float _deltaTime)
    {
        LogItem item = _flyingData.item;
        item.ManualUpdate(_deltaTime);
        _flyingData.elapsedTime += _deltaTime;

        // ContainerTransferring 및 DynamicTransferring 상태도 비행 중인 상태로 간주
        bool bStillFlying = item.MoveState == ItemMoveState.Transferring ||
            item.MoveState == ItemMoveState.ContainerTransferring ||
            item.MoveState == ItemMoveState.DynamicTransferring;

        if (bStillFlying && _flyingData.elapsedTime < FLYING_TIMEOUT)
        {
            return true;
        }

        if (bStillFlying)
        {
            // 방어 코드: 정상적인 비행은 몇 초 안에 끝나야 한다. 어떤 이유로든 비행 상태가
            // 비정상적으로 오래 지속되면, 던전이 끝날 때까지 flyingItems에 남아 같은 조합의
            // 납품/인출 여유공간 계산(예: CanAddToCharacterInventory의 pendingCount)을 영구히
            // 막는 것을 방지하기 위해 여기서 강제로 도착 처리한다.
            Debug.LogWarning($"[OffroadContainer] 비행 아이템이 {FLYING_TIMEOUT}초 넘게 도착하지 않아 강제로 도착 처리합니다. state={item.MoveState}");
        }

        return false;
    }

    /// <summary>
    /// 비행 중이던 아이템 하나를 목적지 인벤토리에 실제로 커밋한다(피드백/풀 반환은 하지 않는다).
    /// 호출 전에 flyingItems에서 먼저 빼 두어야 한다.
    /// </summary>
    private void CommitFlyingItemData(FlyingTransferItem _flyingData)
    {
        LogItem item = _flyingData.item;

        arrivalDataBuffer.itemType = item.itemType;
        arrivalDataBuffer.sprite = item.sprite;
        arrivalDataBuffer.color = item.color;
        arrivalDataBuffer.treeType = item.treeType;
        arrivalDataBuffer.logState = item.logState;

        if (_flyingData.toCharacter)
        {
            // 착지 시점에 실제로 커밋한다(발사 시점엔 여유공간 계산에서 pendingCount로만
            // 반영됨 - CanAcquireData/CanAddToCharacterInventory 호출부 참고).
            if (_flyingData.toCarrier != null)
            {
                _flyingData.toCarrier.AddItemByData(arrivalDataBuffer, item.logState);
            }
            else
            {
                AddToCharacterInventory(arrivalDataBuffer, item.logState);
            }
        }
        else
        {
            // 컨테이너로 들어오는 납품도 착지 시점에 커밋한다(발사 시점엔 CanAddItemByData의
            // pendingCount로만 반영됨).
            bool _bStored = AddItemByData(arrivalDataBuffer, item.logState);

            // "플레이어가 넣은 아이템 하나가 실제로 적재됨"이 확정되는 유일한 지점.
            // 슬롯이 가득 차 커밋에 실패했다면(_bStored == false) 세지 않는다.
            if (_flyingData.fromCharacter && _bStored)
            {
                ItemStoredFromCharacterEvent?.Invoke(arrivalDataBuffer.itemType, 1);
            }
        }
    }

    /// <summary>
    /// 아이템이 목적지에 닿는 순간의 피드백(사운드/카메라 셰이크/진동/바운스)을 재생한다.
    /// _bAllowCameraShake가 false면 카메라 셰이크만 생략한다(결과창이 떠 있는 동안의 착지).
    /// </summary>
    private void PlayArrivalFeedback(FlyingTransferItem _flyingData, bool _bAllowCameraShake = true)
    {
        // 묶음의 첫 원목이 같은 프레임에 이미 냈다.
        if (_flyingData.bMuteFeedback) return;

        if (_flyingData.toCharacter)
        {
            if (_flyingData.toCarrier != null)
            {
                // 인출은 가져가는 주체별로 독립된 흐름이므로, 이 운반 NPC 전용 카운터를 쓴다.
                WithdrawPitchState carrierPitch = GetCarrierWithdrawPitch(_flyingData.toCarrier);
                PlayDepositPitchSound(ref carrierPitch.pitch, ref carrierPitch.lastTime);
            }
            else
            {
                character?.PlayItemAcquireBounce();
                character?.PlayItemAcquireFlash();

                // 원목이 상자에서 나와 캐릭터에 박히는 순간. 위쪽 toCarrier 분기(운반 NPC가
                // 가져가는 경로)와 갈라진 뒤라, 여기는 항상 캐릭터가 받는 흐름이다.
                // 0.075초 간격으로 연달아 들어오므로 연속 전용(약한) 파형을 쓴다.
                Rumble.Play(EHapticEvent.ItemStream);

                PlayDepositPitchSound(ref currentWithdrawPitchCharacter, ref lastWithdrawPitchTimeCharacter);
            }
        }
        else
        {
            TriggerBounce();

            // 자동 적재 2로 화면 밖 상자에 들어가는 원목은 흔들림·진동을 내지 않는다.
            if (_flyingData.fromCharacter && !_flyingData.bFarAutoLoad)
            {
                if (_bAllowCameraShake)
                {
                    CameraMoveController.Instance?.ShakeCamera(1f, 0.08f);
                }

                // 원목이 상자에 박히는 순간. fromCharacter 가드가 곧 "캐릭터가 넣은 것"이라,
                // 벌목 NPC가 납품하는 동안에는 울리지 않는다.
                // 0.075초 간격으로 연달아 들어오므로 연속 전용(약한) 파형을 쓴다.
                Rumble.Play(EHapticEvent.ItemStream);
            }

            // 납품은 캐릭터/NPC 구분 없이 하나의 흐름(currentDepositPitch)을 공유한다.
            PlayDepositPitchSound(ref currentDepositPitch, ref lastDepositPitchTime);
        }
    }

    /// <summary>
    /// 아직 착지하지 않아 개수에 잡히지 않은 원목 중, 캐릭터 인벤토리나 이 상자로 들어갈 것이 있는지.
    /// 꺼내기는 상자 개수가 발사 때 줄고 인벤토리 개수는 착지 때 늘며, 넣기는 그 반대라서
    /// 마지막 원목이 날아가는 동안에는 양쪽 개수가 모두 0으로 읽힌다(마을 차량 출발 경고 판정용).
    /// 운반 NPC(toCarrier)로 가는 원목은 세지 않는다.
    /// </summary>
    public bool HasLogFlyingToCharacterOrContainer()
    {
        for (int i = 0; i < flyingItems.Count; i++)
        {
            FlyingTransferItem flyingData = flyingItems[i];
            if (flyingData.item == null || flyingData.item.itemType != ItemType.Log) continue;
            if (flyingData.toCharacter == false || flyingData.toCarrier == null) return true;
        }

        return false;
    }

    /// <summary>
    /// 아직 착지하지 않은 비행 아이템의 데이터를 지금 전부 목적지에 커밋한다. 비행 연출은 멈추지 않고
    /// 그대로 이어지며(committedFlyingItems), 착지하는 순간 피드백만 재생된다.
    ///
    /// 결과창(InDungeonSystem.GameEnd)은 상자 내용을 읽어 표시하므로, 그 직전에 공중의 원목까지
    /// 전부 들어간 상태를 확정하되 화면에서는 원목이 끝까지 날아가 착지하는 모습을 보여주기 위함이다.
    /// 커밋된 아이템은 flyingItems에서 빠지므로 여유공간 계산(pendingCount)이나 저장 정산
    /// (AppendTransitToSaveData)에서 다시 세어지지 않는다.
    /// </summary>
    public void CommitAllFlyingItemsNow()
    {
        bFlyingPaused = false;

        // 커밋 중 발행되는 이벤트가 flyingItems를 건드릴 수 있으므로, 인덱스를 들고 순회하지 않고
        // 발사된 순서대로 하나씩 빼내며 처리한다.
        while (flyingItems.Count > 0)
        {
            FlyingTransferItem flyingData = flyingItems[0];
            flyingItems.RemoveAt(0);
            CommitFlyingItemData(flyingData);
            committedFlyingItems.Add(flyingData);
        }

        // 직행 줍기로 손에 들고 아직 쏘지 못한 원목도 같은 이유로 데이터만 먼저 넣는다(연출은 간격대로 이어진다).
        CommitDirectHandNow();
    }

    /// <summary>
    /// 주어진 운반 NPC 전용 인출 피치 상태를 가져온다(없으면 새로 만든다).
    /// </summary>
    private WithdrawPitchState GetCarrierWithdrawPitch(LumberjackInventoryComponent _carrier)
    {
        for (int i = 0; i < carrierWithdrawPitches.Count; i++)
        {
            if (carrierWithdrawPitches[i].carrier == _carrier) return carrierWithdrawPitches[i];
        }

        // 새 항목을 만들기 전에, 이미 파괴된 NPC가 남긴 항목을 정리해 리스트가 무한정 늘어나지 않게 한다.
        for (int i = carrierWithdrawPitches.Count - 1; i >= 0; i--)
        {
            if (carrierWithdrawPitches[i].carrier == null) carrierWithdrawPitches.RemoveAt(i);
        }

        WithdrawPitchState newState = new WithdrawPitchState
        {
            carrier = _carrier,
            pitch = DEPOSIT_PITCH_MIN,
            lastTime = -999f
        };
        carrierWithdrawPitches.Add(newState);
        return newState;
    }

    // 마지막 재생 이후 depositPitchResetTimeout(초)가 넘게 흘렀다면 그 사이 흐름이 실제로 끊긴
    // 것으로 보고 피치를 초기화한다(콜라이더 Exit 이벤트에 의존하지 않음). 호출부에서 넘기는
    // (_currentPitch, _lastTime) 쌍에 따라 납품/캐릭터 인출/NPC 인출 흐름이 서로 독립적으로 진행된다.
    private void PlayDepositPitchSound(ref float _currentPitch, ref float _lastTime)
    {
        if (Time.time - _lastTime > depositPitchResetTimeout)
        {
            _currentPitch = DEPOSIT_PITCH_MIN;
        }
        _lastTime = Time.time;

        // 연속으로 넣거나 꺼낼수록 피치/볼륨이 1.0~1.5 범위에서 선형으로 올라간다.
        float depositT = (_currentPitch - DEPOSIT_PITCH_MIN) / (DEPOSIT_PITCH_MAX - DEPOSIT_PITCH_MIN);
        float depositVolumeMul = Mathf.Lerp(1f, depositVolumeBoostMax, depositT);
        Sound.Play(SoundID.GetItem, transform.position, depositVolumeMul, true, _currentPitch);
        _currentPitch = Mathf.Clamp(_currentPitch + depositPitchStep, DEPOSIT_PITCH_MIN, DEPOSIT_PITCH_MAX);
    }

    private void UpdateDismissingItems(float _deltaTime)
    {
        for (int i = dismissingItems.Count - 1; i >= 0; i--)
        {
            var flyingData = dismissingItems[i];
            LogItem item = flyingData.item;

            Vector3 scale = item.transform.localScale;
            scale -= Vector3.one * _deltaTime * 3f;

            if (scale.x <= 0.01f)
            {
                item.transform.localScale = Vector3.zero;
                item.ResetItem();
                logItemPoolManager.ReturnLogItem(item);
                dismissingItems.RemoveAt(i);
            }
            else
            {
                item.transform.localScale = scale;
            }
        }
    }

    /// <summary>
    /// 현재 날아가고 있는 모든 LogItem의 이동을 일시정지합니다.
    /// </summary>
    public void PauseAllFlyingItems()
    {
        bFlyingPaused = true;
    }

    /// <summary>
    /// 일시정지된 모든 LogItem의 이동을 재개합니다.
    /// </summary>
    public void ResumeAllFlyingItems()
    {
        bFlyingPaused = false;
    }

    /// <summary>
    /// 아직 도착하지 않은(공중에 떠 있는) 아이템을 커밋 없이 전부 소멸 연출로 넘긴다.
    ///
    /// 비행 중인 원목은 발사 시점에 출발지에서 이미 빠졌고 목적지에는 착지 시점에야 커밋되므로,
    /// 여기서 소멸시키면 데이터가 그대로 사라진다. 그래서 던전 귀환 경로에서는 쓰지 않고
    /// (CommitAllFlyingItemsNow로 데이터를 확정한다), 결과가 이미 확정된 뒤의 강제 초기화(ResetState)
    /// 에서만 쓴다. 데이터 커밋이 끝나 연출만 남은 아이템(committedFlyingItems)도 함께 치운다.
    /// </summary>
    public void DismissAllFlyingItems()
    {
        bFlyingPaused = false;

        for (int i = flyingItems.Count - 1; i >= 0; i--)
        {
            dismissingItems.Add(flyingItems[i]);
        }
        flyingItems.Clear();

        for (int i = committedFlyingItems.Count - 1; i >= 0; i--)
        {
            dismissingItems.Add(committedFlyingItems[i]);
        }
        committedFlyingItems.Clear();
    }

    /// <summary>
    /// 던전/마을 재진입 시 오프로드 컨테이너의 논리적 상태(열림 여부 등)를 강제 초기화합니다.
    /// </summary>
    public void ResetState()
    {
        bContainerOpen = false;
        bContainerVisualOpened = false;
        closeTimer = -1f;

        // 던전 재진입 시점의 강제 초기화라 결과 집계와 무관하다(이번 원정의 결과는 이미 확정됐고,
        // 진입 시 인벤토리 이관은 연출 없는 즉시 커밋 경로라 애초에 비행 중인 항목이 없다).
        DismissAllFlyingItems();

        if (transferCoroutine != null)
        {
            StopCoroutine(transferCoroutine);
            transferCoroutine = null;
        }

        if (insuredLogVisualCoroutine != null)
        {
            StopCoroutine(insuredLogVisualCoroutine);
            insuredLogVisualCoroutine = null;
        }

        transferringSlots.Clear();
        bIsInteracting = false;
        autoLoadCheckTimer = 0f;
        directPickups.Clear();
        ClearDirectHand();
        SetAutoLoadAreaActive(false);
        StopRemoteTransfer();
        remoteTransportCheckTimer = 0f;
        remoteTransportLastActiveTime = -999f;
        SetRemoteTransporting(false);
        ClearLogSwapRequest();
        swapForcedSlot = null;
        bSwapDropPending = false;
        lastTransferTime = -transferInterval;
        currentDepositPitch = DEPOSIT_PITCH_MIN;
        lastDepositPitchTime = -999f;
        currentWithdrawPitchCharacter = DEPOSIT_PITCH_MIN;
        lastWithdrawPitchTimeCharacter = -999f;
        carrierWithdrawPitches.Clear();

        // 교체 후보가 잡힌 채로 맵을 옮기는 경우가 있으므로, 사라졌다는 사실을 반드시 알리고 끝낸다.
        // lastNotifiedSwapInfo를 여기서 직접 None으로 덮어쓰면 안 된다 - 그러면 다음 Update가
        // "바뀐 게 없다"고 보고 조용히 넘어가, UI와 UnitSystem의 캐시에 지워진 슬롯 표시가 남는다.
        UpdateLogSwapState(0f);
    }

    private void TriggerBounce()
    {
        bounceTime = 0f;
    }

    private void UpdateBounce(float _deltaTime)
    {
        if (bounceTime >= BOUNCE_DURATION)
        {
            if (visualTransform != null && visualTransform.localScale != Vector3.one)
                visualTransform.localScale = Vector3.one;
            return;
        }

        bounceTime += _deltaTime;
        float t = bounceTime / BOUNCE_DURATION;

        // 쫀득함(Squash & Stretch) 연출: 감쇠 진동 곡선(Damped Sine Wave) 사용
        // t가 0~1로 흐를 때 1.5회(3번의 방향 전환) 진동하며 진폭이 점차 줄어듦
        float curve = Mathf.Sin(t * Mathf.PI * 3f) * (1f - t) * 0.3f;

        if (visualTransform != null)
        {
            // X축 확대 시 Y축 축소 (Squash & Stretch)
            visualTransform.localScale = new Vector3(1f + curve, 1f - curve, 1f);
        }
    }

    /// <summary>
    /// 슬롯 단위로 전송을 이어간다. 상호작용 키를 누르고 있는 동안 계속하고, 키를 뗀 상태에서 한 슬롯이
    /// 끝나면 멈춘다. 교체(Tab)로 시작된 전송도 같은 규칙을 탄다 - 그래서 Tab만 눌렀으면 정확히 한 슬롯
    /// (교체 안내에 "넘어감"으로 표시된 것)이 넘어가고 멈춘다. "슬롯 하나가 빠지고 슬롯 하나가 들어온다"가
    /// 교체 한 번의 정의다.
    /// </summary>
    private IEnumerator TransferAllItemsRoutine()
    {
        if (characterInventory == null) yield break;

        while (true)
        {
            // 이전 전송으로부터 인터벌이 지날 때까지 대기
            while (Time.time - lastTransferTime < (transferInterval / Mathf.Max(0.01f, itemTransferSpeedMul)))
            {
                yield return null;
            }

            // 현재 전송 중인 슬롯이 있다면 완료될 때까지 대기
            while (transferringSlots.Count > 0)
            {
                yield return null;
            }

            if (!TryTransferOneSlot())
            {
                break;
            }

            // 방금 시작한 슬롯의 전송이 끝날 때까지 대기
            while (transferringSlots.Count > 0)
            {
                yield return null;
            }

            // 한 슬롯이 비워진 시점에 키 입력을 뗀 상태라면 중단(자동 적재 중이면 계속 담는다).
            // 직행 줍기로 손에 든 원목이 남아 있으면 자동 적재가 꺼진 뒤(쓰러짐·귀환 확정)에도 그것은 마저 보낸다.
            if (!bIsInteracting && !IsAutoLoading() && !HasDirectHandSlotToSend())
            {
                break;
            }
        }
        transferCoroutine = null;
    }

    private bool TryTransferOneSlot()
    {
        // 직행 줍기로 손에 든 원목(directHandSlots)을 가방 칸과 같은 루틴으로 먼저 보낸다. 상자 자리를 약속받고 주운 것이라
        // 가방 칸보다 앞서고, 캐릭터가 쓰러진 뒤에도 보낸다(아래 CanTransferWithCharacter를 거치지 않는다). 손이 비어 있으면 예전과 같다.
        if (TryFindDirectHandSlotToSend(out InventorySlot handSlot))
        {
            StartCoroutine(TransferOneSlotVisualRoutine(handSlot, false));
            lastTransferTime = Time.time;
            return true;
        }

        if (!CanTransferWithCharacter() || characterInventory == null) return false;

        if (bInTown)
        {
            // 운반 상자 -> 인벤토리 방향도 아래 인벤토리 -> 운반 상자 방향과 완전히 같은 기준으로 고른다
            // (FindBestSlotToCharacter 참고). 예전엔 슬롯 순서대로 꺼내서, 가방이 도중에 가득 차면
            // 어떤 원목이 넘어오는지가 "상자에 먼저 들어간 순서"에 달려 있었다.
            InventorySlot bestSlot = FindBestSlotToCharacter(out LogItemData blockedData);

            if (bestSlot != null)
            {
                StartCoroutine(TransferOneSlotVisualRoutine(bestSlot, true));
                lastTransferTime = Time.time;
                return true;
            }

            // 넘길 수 있는 슬롯이 하나도 없을 때만 "가방 가득 참/습득 불가" 이벤트를 발행한다(기존 동작 유지).
            if (blockedData != null)
            {
                CanAddToCharacterInventory(blockedData);
            }
        }
        else
        {
            // 교체(Tab)가 방금 상자 슬롯을 비웠다면, 안내한 가방 슬롯을 다른 무엇보다 먼저 넘긴다. 교체의 들어올 원목은
            // 전송 순서 1위가 아니라 이득이 가장 큰 거래의 것이라(TryFindLogSwapVictimSlot), 아래의 평소 순서에 맡기면
            // 비운 칸을 다른 종류(막혀 있던 보석 등)가 먼저 차지해 안내한 슬롯이 넘어가지 못한다.
            if (TryTakeSwapForcedSlot(out InventorySlot forcedSlot))
            {
                ClearLogSwapRequest();
                StartCoroutine(TransferOneSlotVisualRoutine(forcedSlot, false));
                lastTransferTime = Time.time;
                return true;
            }

            // 인벤토리 -> 운반 상자 방향은 IsTransferredBefore 순서로 옮긴다: 보석 먼저, 그 다음 개당 가치 높은 순, 같으면
            // 많이 쌓인 순. 상자가 도중에 가득 차더라도 보석은 반드시 들어가고 일반은 값싼 것만 가방에 남게 하기 위해서다.
            // 슬롯 순서대로 옮기면 어느 원목이 살아남는지가 "가방에 먼저 들어온 순서"에 달리게 된다.
            InventorySlot bestSlot = null;
            LogItemData bestData = null;
            long bestUnitValue = LogValue.NONE;
            int bestCount = 0;

            // 자리가 없어 거절당한 슬롯이 하나라도 있는지. 있으면 교체 발동 조건 1이 성립한다. 어느 슬롯으로 교체를
            // 제안할지는 여기서 정하지 않는다 - TryFindLogSwapVictimSlot이 가방 슬롯 전부를 따져 이득이 가장 큰 거래를 고른다.
            bool bAnyBlocked = false;

            var charSlots = characterInventory.inventorySlots;
            for (int i = 0; i < characterInventory.currentSlotCnt; i++)
            {
                if (charSlots[i] is InventorySlot charSlot && charSlot.itemData != null && charSlot.count > 0)
                {
                    if (transferringSlots.Contains(charSlot)) continue;
                    if (!(charSlot.itemData is LogItemData logSourceData)) continue;

                    if (!CanAddItemByData(logSourceData))
                    {
                        bAnyBlocked = true;
                        continue;
                    }

                    long unitValue = LogValue.GetUnitValue(logSourceData.treeType, logSourceData.logState);

                    if (IsTransferredBefore(logSourceData, unitValue, charSlot.count, bestData, bestUnitValue, bestCount))
                    {
                        bestSlot = charSlot;
                        bestData = logSourceData;
                        bestUnitValue = unitValue;
                        bestCount = charSlot.count;
                    }
                }
            }

            // 교체 발동 조건 1은 "더 이상 넣을 수 없는 상황"이다. 한 종류라도 아직 들어갈 자리가
            // 있으면(bestSlot != null) 전송이 계속되는 중이므로 교체를 켜지 않는다 - 비행 중인
            // 물량 때문에 잠깐 거절되는 경우까지 교체로 오해하지 않도록 한다.
            if (bestSlot != null || !bAnyBlocked)
            {
                ClearLogSwapRequest();
            }
            else
            {
                SetLogSwapBlocked();
            }

            if (bestSlot != null)
            {
                StartCoroutine(TransferOneSlotVisualRoutine(bestSlot, false));
                lastTransferTime = Time.time;
                return true;
            }
        }

        return false;
    }

    // 캐릭터 -> 상자 비행의 기준. E 전송은 상자 반경(1.25칸) 안에서 높이 0.8~1.2, 0.5초로 난다.
    private const float BOX_FLIGHT_BASE_DISTANCE = 1.25f;
    private const float BOX_FLIGHT_BASE_DURATION = 0.5f;
    private const float BOX_FLIGHT_MAX_DURATION = 1.4f;
    private const float BOX_FLIGHT_MAX_HEIGHT = 3.0f;
    // 기본 비행이 줄어들기 시작하는 진행도(LogItem 기본값과 같다).
    private const float BOX_FLIGHT_BASE_SHRINK_START = 0.7f;

    /// <summary>
    /// 상자 사정권보다 먼 곳(자동 적재의 휴식 범위, 보험 증서의 탈진 위치)에서 상자로 날아오는 비행 값.
    /// 기준 거리 안이면 E 전송과 똑같고, 멀수록 체공 시간과 높이를 거리의 제곱근에 비례해 늘린다(거리에 정비례하면
    /// 먼 거리가 늘어지고, 고정이면 너무 빠르다). 줄어드는 구간은 실제 길이가 기본 비행과 같도록 뒤로 미뤄,
    /// 어느 거리에서든 상자 바로 앞에서 흡수된다.
    /// </summary>
    /// <param name="_burstIndex">묶음 발사 안에서 몇 번째 원목인지(높이를 칸으로 나눠 뽑는다 - TransferBurstPacer.Range).</param>
    /// <param name="_burstCount">묶음 개수. 1이면 예전과 같은 무작위 값이다.</param>
    private void GetCharacterToBoxFlight(Vector3 _start, Vector3 _end, out float _height, out float _duration, out float _shrinkStartT,
        int _burstIndex = 0, int _burstCount = 1)
    {
        float distance = Vector2.Distance(_start, _end);
        float scale = Mathf.Max(1f, Mathf.Sqrt(distance / BOX_FLIGHT_BASE_DISTANCE));

        _duration = Mathf.Min(BOX_FLIGHT_BASE_DURATION * scale, BOX_FLIGHT_MAX_DURATION);
        _height = Mathf.Min(TransferBurstPacer.Range(0.8f, 1.2f, _burstIndex, _burstCount) * scale, BOX_FLIGHT_MAX_HEIGHT);

        float baseShrinkLength = (1f - BOX_FLIGHT_BASE_SHRINK_START) * BOX_FLIGHT_BASE_DISTANCE;
        _shrinkStartT = distance > BOX_FLIGHT_BASE_DISTANCE
            ? Mathf.Clamp(1f - baseShrinkLength / distance, BOX_FLIGHT_BASE_SHRINK_START, 0.95f)
            : BOX_FLIGHT_BASE_SHRINK_START;
    }

    private float GetFlyInterval()
    {
        return FLY_INTERVAL / Mathf.Max(0.01f, itemTransferSpeedMul);
    }

    /// <summary>
    /// 플레이어 넣기·빼기, 원격 운반, 보험 연출의 묶음 사이 간격. 배율 200%에서 더 줄지 않고, 그 위는 묶음 개수로 낸다
    /// (TransferBurstPacer). 배율이 200% 이하면 GetFlyInterval()과 같은 값이다.
    /// </summary>
    private float GetBurstFlyInterval()
    {
        return TransferBurstPacer.GetInterval(FLY_INTERVAL, itemTransferSpeedMul);
    }

    private WaitForSeconds GetFlyIntervalWait()
    {
        return GetIntervalWait(GetFlyInterval());
    }

    private WaitForSeconds GetIntervalWait(float seconds)
    {
        if (flyIntervalWait == null || flyIntervalWaitSeconds != seconds)
        {
            flyIntervalWait = new WaitForSeconds(seconds);
            flyIntervalWaitSeconds = seconds;
        }
        return flyIntervalWait;
    }

    /// <param name="_toRemoteTarget">null이 아니면 원격 운반 서비스(이 상자 -> 제재소 원목 보관함)다. 발사 타이밍·간격·
    /// 소리·슬롯 정리는 상자 -> 캐릭터 꺼내기와 같고, 비행과 착지 커밋만 보관함이 맡는다. _toCharacter는 false로 넘긴다.</param>
    private IEnumerator TransferOneSlotVisualRoutine(InventorySlot _sourceSlot, bool _toCharacter, LogContainer _toRemoteTarget = null)
    {
        transferringSlots.Add(_sourceSlot);
        int transferGeneration = playerTransferGeneration;

        // 이 상자의 슬롯을 비우는 방향인지(꺼내기·원격 운반). 아니면 가방 -> 상자 넣기다.
        bool bFromContainer = _toCharacter || null != _toRemoteTarget;

        // 직행 줍기로 주워 손에 든 칸(directHandSlots)인지. 가방 칸과 같은 간격·묶음·비행으로 나가고, 가방 UI에 얽힌 알림만 뺀다.
        bool bDirectHand = !bFromContainer && IsDirectHandSlot(_sourceSlot);

        try
        {
            LogItemData sourceData = _sourceSlot.itemData as LogItemData;
            int countToTransfer = _sourceSlot.count;

            if (!bFromContainer && !bDirectHand && countToTransfer > 0)
            {
                ItemTransferToContainerEvent?.Invoke();
            }

            // countToTransfer는 시작 시점의 스냅샷일 뿐이라 루프 조건으로 쓰지 않는다 - 이 슬롯을
            // WithdrawToCarrierRoutine(운반 NPC 인출)이 동시에 비우고 있을 수 있어서, 매 반복마다
            // _sourceSlot.count를 직접 다시 확인해야 한다. 그렇지 않으면 실제로는 이미 빈 슬롯인데도
            // 정해진 횟수만큼 TakeOneItem()을 계속 호출하게 되고, TakeOneItem()은 안전하게 기본값을
            // 반환하므로 존재하지 않는 아이템이 날아가는(복제되는) 결과가 된다.
            //
            // 발사 간격은 WaitForSeconds로 기다리지 않고 "다음 발사 예정 시각"을 누적해서 맞춘다.
            // WaitForSeconds는 시간이 지난 뒤 첫 프레임에 풀리면서 초과분을 버리고 한 프레임에 하나만
            // 내보내므로, 간격이 프레임 시간의 배수로 올림되어 FPS에 따라 전송 속도가 달라졌다
            // (60fps에서 스킬 최대치 기준 이론값의 75%). 예정 시각 방식은 초과분이 다음 간격으로 넘어가고,
            // 프레임이 간격보다 길면 같은 프레임에 여러 개를 쏴서 평균 속도를 FPS와 무관하게 유지한다.
            // 마지막 발사 뒤에도 한 간격을 기다린 다음 끝내는 것은 예전과 같다(슬롯 사이 간격 유지).
            // 짧은 간격을 계속 더해 가므로 double 시계(timeAsDouble)를 쓴다 - float인 Time.time은 몇 시간만
            // 지나도 단위가 ms 수준으로 굵어져 더할 때마다 같은 쪽으로 반올림되고, 전송 속도가 몇 % 어긋난다.
            //
            // 배율 200% 위에서는 간격을 더 줄이지 않고 한 번에 여러 개(묶음)를 같이 내보낸다(TransferBurstPacer).
            // 묶음의 첫 원목은 예전 한 개 발사와 똑같이 판정하고, 첫 원목이 막히면 여기서 끝낸다. 둘째부터 막히면 묶음만
            // 끝내고 한 간격 뒤 다음 묶음의 첫 원목에서 다시 판정한다 - 그래서 "막히면 한 간격 기다린 뒤 끝난다"는 흐름과
            // 경고 이벤트가 한 번만 나가는 것이 예전과 같다. 발사 효과음은 묶음당 한 번, 착지 피드백은 첫 원목만 낸다.
            double nextFireTime = Time.timeAsDouble;
            TransferBurstPacer burstPacer = default;
            bool bStopTransfer = false;
            while (true)
            {
                while (Time.timeAsDouble < nextFireTime)
                {
                    yield return null;
                }

                int burstCount = burstPacer.NextCount(itemTransferSpeedMul);
                for (int burstIndex = 0; burstIndex < burstCount; burstIndex++)
                {
                    // 묶음의 첫 원목이 막히면 전송을 끝내고, 둘째부터 막히면 이번 묶음만 끝낸다.
                    bool bLead = burstIndex == 0;

                    if (_sourceSlot.count <= 0) { bStopTransfer = bLead; break; }

                    // CancelPlayerTransfer()로 끊긴 슬롯은 남은 개수를 더 발사하지 않는다(이미 발사된 것은 그대로 착지).
                    // 원격 운반은 플레이어 전송이 아니라 탑승(CancelPlayerTransfer)과 무관하게 이어지고, 멈춤은 아래 게이트가 정한다.
                    if (null == _toRemoteTarget && transferGeneration != playerTransferGeneration) { bStopTransfer = bLead; break; }

                    // 자동 적재 모드에서 캐릭터가 휴식 범위를 벗어났으면 이 원목부터는 보내지 않는다. 남은 원목은 가방에 그대로
                    // 남고, 이미 발사된 것은 그대로 착지한다. (E 전송은 이 모드에서 없으므로 일반 E 전송 동작은 바뀌지 않는다)
                    // 자동 적재 2는 휴식 범위가 없어도(IsInteractionDisabled가 false) 상자 사정권 밖에서 돌므로, 사정권 밖이면 같은 판정으로
                    // 멈춘다(사망·탈진·귀환 경고). 상자 사정권 안이면 E 전송과 같이 둔다.
                    if (!bFromContainer && !bDirectHand && !IsAutoLoading() && (IsInteractionDisabled || (bAutoLoadAnywhere && !bCanInteract))) { bStopTransfer = bLead; break; }

                    // 손에 든 칸은 이미 주워 상자 자리까지 약속받은 원목이라, 캐릭터가 쓰러지거나 귀환이 확정돼도 끝까지 보낸다.
                    // 귀환 경고창이 떠 있는 동안만 쉰다(날아가던 원목도 멈춰 있다 - PauseAllFlyingItems).
                    if (bDirectHand && bFlyingPaused) { bStopTransfer = bLead; break; }

                    if (null != _toRemoteTarget)
                    {
                        // 마을을 떠나는 카메라 상승이 시작되는 등 원격 운반이 멈춰야 하는 상태가 되면 이 원목부터는 보내지 않는다.
                        if (!UpdateRemoteTransportGate()) { bStopTransfer = bLead; break; }

                        // 보관함 여유 판정(비행 중인 물량 포함)과 발사를 함께 한다. 자리가 없으면 아무 일도 없이 false다.
                        // 상자가 보관함에서 멀어 포물선을 높이 띄운다(캐릭터 -> 보관함은 0.8~1.2).
                        // 같은 묶음끼리는 높이 범위를 거꾸로 나눠(가로 흔들림은 보관함이 바로 나눈다) 궤적이 엇갈리게 한다.
                        Vector3 remoteStart = GetRemoteLaunchPosition();
                        float remoteHeight = TransferBurstPacer.Range(REMOTE_TRANSPORT_HEIGHT_MIN, REMOTE_TRANSPORT_HEIGHT_MAX,
                            burstCount - 1 - burstIndex, burstCount);
                        if (!_toRemoteTarget.TryRemoteDepositLogItemVisual(sourceData, remoteStart, remoteHeight, burstIndex, burstCount))
                        {
                            bStopTransfer = bLead;
                            break;
                        }

                        _sourceSlot.TakeOneItem();
                        if (bLead)
                        {
                            Sound.PlayUI(SoundID.OutItem);
                        }
                        continue;
                    }

                    if (_toCharacter)
                    {
                        // 둘째부터는 경고를 내지 않는다 - 다음 묶음의 첫 원목이 다시 판정하며 한 번만 낸다.
                        if (!CanAddToCharacterInventory(sourceData, bLead)) { bStopTransfer = bLead; break; }
                    }
                    else
                    {
                        // 손에 든 칸의 데이터를 이미 상자에 넣었으면(결과창 직전 - CommitDirectHandNow) 남은 것은 연출뿐이라 자리를 묻지 않는다.
                        bool bVisualOnly = bDirectHand && bDirectHandCommitted;
                        if (!bVisualOnly && !CanAddItemByData(sourceData)) { bStopTransfer = bLead; break; }
                    }

                    LaunchSlotItem(_sourceSlot, sourceData, _toCharacter, burstIndex, burstCount, bDirectHand);
                }

                if (bStopTransfer) break;

                nextFireTime = System.Math.Max(nextFireTime, Time.timeAsDouble - MAX_FLY_CATCHUP) + GetBurstFlyInterval();
            }

            if (_sourceSlot.count == 0)
            {
                if (bFromContainer)
                {
                    ItemDeleted(_sourceSlot);
                    ContainerUpdatedEvent?.Invoke();
                }
                else if (bDirectHand)
                {
                    // 손에 든 칸은 가방 칸이 아니다 - 가방 쪽 정리(ItemDeleted) 없이 칸만 비운다.
                    _sourceSlot.Setup(null, 0);
                }
                else
                {
                    if (characterInventoryManager != null)
                    {
                        characterInventoryManager.ItemDeleted(_sourceSlot);
                    }
                }
            }
            else if (bFromContainer)
            {
                ContainerUpdatedEvent?.Invoke();
            }
        }
        finally
        {
            transferringSlots.Remove(_sourceSlot);
        }
    }

    /// <summary>
    /// TransferOneSlotVisualRoutine의 원목 한 개 발사(가방 -> 상자 넣기, 상자 -> 캐릭터 꺼내기). 자리 판정은 부른 쪽이 끝낸 상태다.
    /// _burstIndex/_burstCount는 묶음 발사(TransferBurstPacer) 안의 순서다: 발사 효과음과 착지 피드백은 첫 원목만 내고,
    /// 궤적 무작위 값(옆으로 휘는 정도, 높이)은 범위를 묶음 개수만큼 나눠 원목끼리 겹쳐 보이지 않게 한다.
    /// 묶음이 1개면 예전 한 개 발사와 같은 순서로 같은 무작위 함수를 부른다.
    /// </summary>
    /// <param name="_bDirectHand">직행 줍기로 손에 든 칸(directHandSlots)에서 나가는 원목인지. 가방 칸이 아니라 가방 UI 알림을 내지 않는다.</param>
    private void LaunchSlotItem(InventorySlot _sourceSlot, LogItemData _sourceData, bool _toCharacter, int _burstIndex, int _burstCount,
        bool _bDirectHand = false)
    {
        bool bLead = _burstIndex == 0;
        // 자동 적재 2로 휴식 범위·상자 사정권 밖에서, 화면 밖 상자로 보내는 원목. 줍는 소리 바로 뒤에 발사 소리가 겹치지 않게 발사 효과음을 내지 않고,
        // 착지 때 흔들림·진동도 내지 않는다(PlayArrivalFeedback).
        // 손에 든 칸은 캐릭터가 쓰러진 뒤에도 나가는데, 그때는 자동 적재가 꺼져 IsFarAutoLoading이 false다 - 같은 기준을 따로 본다.
        bool bFarAutoLoad = !_toCharacter && (IsFarAutoLoading() || (_bDirectHand && IsFarDirectHandLaunch()));

        if (_bDirectHand && !IsAutoLoading())
        {
            bDirectHandSentAfterRunEnd = true;
        }

        LogState takenState = _sourceSlot.TakeOneItem();
        if (bLead && !bFarAutoLoad)
        {
            Sound.PlayUI(SoundID.OutItem);
        }

        if (!_toCharacter)
        {
            if (!_bDirectHand && characterInventoryManager != null)
            {
                characterInventoryManager.ItemRemoved();
            }

            // 컨테이너로의 실제 데이터 커밋은 착지 시점(UpdateFlyingItems)에 한다. 발사 시점엔
            // CanAddItemByData의 pendingCount 계산에 이 날아가는 아이템이 반영되어, 다른 조합이
            // 같은 빈 슬롯을 이중으로 예약하는 것을 막아준다.
        }

        // 손에 든 칸의 데이터를 이미 상자에 넣었으면(결과창 직전 - CommitDirectHandNow) 이 원목은 연출만 한다.
        LaunchLogFlight(_sourceData.treeType, takenState, _toCharacter, _burstIndex, _burstCount, !bLead, bFarAutoLoad,
            _bDirectHand && bDirectHandCommitted);
    }

    /// <summary>
    /// 원목 한 개를 캐릭터와 상자 사이로 날려 보낸다(비행 연출 + flyingItems 등록). 슬롯에서 꺼내는 일과 발사 효과음은 부른 쪽이 한다.
    /// _burstIndex/_burstCount는 궤적 무작위 값을 묶음 안에서 나누는 데만 쓴다(1개면 예전 한 개 발사와 같은 무작위 값이다).
    /// _bAlreadyCommitted면 데이터는 이미 목적지에 들어간 것이라 착지 때 피드백만 낸다(committedFlyingItems).
    /// </summary>
    private void LaunchLogFlight(TreeType _treeType, LogState _logState, bool _toCharacter, int _burstIndex, int _burstCount,
        bool _bMuteFeedback, bool _bFarAutoLoad, bool _bAlreadyCommitted = false)
    {
        // GetLogItem(LogItemData)는 treeType/logState만 읽으므로 임시 LogItemData를 만들지 않고 값 오버로드를 쓴다.
        LogItem flyingItem = logItemPoolManager.GetLogItem(_treeType, _logState);
        flyingItem.SetFlyingItemSortingLayer();
        flyingItem.IsDropItem(false);
        flyingItem.spriteRenderer.sortingOrder = 100;

        Vector3 containerPos = transform.position + new Vector3(0f, 0.2f, 0f);
        Vector3 charPos = charTransform != null ? charTransform.position : transform.position;

        Vector3 start = _toCharacter ? containerPos : charPos;
        Vector3 end = _toCharacter ? charPos : containerPos;

        Vector3 dir = (end - start).normalized;
        if (dir == Vector3.zero) dir = Vector3.up;
        Vector3 normal = new Vector3(-dir.y, dir.x, 0f);
        float arcPower = TransferBurstPacer.Range(-0.3f, 0.3f, _burstIndex, _burstCount);
        Vector3 trajectoryJitter = normal * arcPower;

        float rotationSpeed = UnityEngine.Random.Range(90f, 270f) * (UnityEngine.Random.value > 0.5f ? 1f : -1f);

        flyingItem.transform.position = start;

        // 높이는 옆으로 휘는 정도와 반대 순서로 나눠, 많이 휘는 원목이 낮게 날도록 엇갈리게 한다.
        int heightIndex = _burstCount - 1 - _burstIndex;

        if (_toCharacter)
        {
            flyingItem.DynamicTransferLaunch(start, charTransform, TransferBurstPacer.Range(0.8f, 1.2f, heightIndex, _burstCount), UnityEngine.Random.Range(0.5f, 0.5f), trajectoryJitter, rotationSpeed);
        }
        else if (IsInteractionDisabled || bAutoLoadAnywhere)
        {
            // 자동 적재: 휴식 범위 어디서든(자동 적재 2는 던전 어디서든) 담기므로 상자 사정권보다 멀리서 날아온다.
            // 거리에 맞춰 체공·높이·흡수 지점을 늘린다(기준 거리 안이면 E 전송과 같은 비행이다).
            GetCharacterToBoxFlight(start, end, out float flightHeight, out float flightDuration, out float shrinkStartT, heightIndex, _burstCount);
            flyingItem.ContainerTransferLaunch(start, end, flightHeight, flightDuration, trajectoryJitter, rotationSpeed, shrinkStartT);
        }
        else
        {
            flyingItem.ContainerTransferLaunch(start, end, TransferBurstPacer.Range(0.8f, 1.2f, heightIndex, _burstCount), UnityEngine.Random.Range(0.5f, 0.5f), trajectoryJitter, rotationSpeed);
        }

        FlyingTransferItem flyingData = new FlyingTransferItem { item = flyingItem, toCharacter = _toCharacter, fromCharacter = !_toCharacter, bMuteFeedback = _bMuteFeedback, bFarAutoLoad = _bFarAutoLoad };

        if (_bAlreadyCommitted)
        {
            committedFlyingItems.Add(flyingData);
        }
        else
        {
            flyingItems.Add(flyingData);
        }
    }

    // 컨테이너/캐릭터 슬롯과 마찬가지로, 캐릭터의 인벤토리도 착지 시점 커밋이라 "빈 슬롯 쟁탈전"
    // 문제에서 자유롭지 않다. TransferAllItemsRoutine은 한 슬롯의 발사가 끝나면(아직 착지 전이어도)
    // 곧바로 다음 슬롯(다른 나무종류일 수 있음)으로 넘어가므로, 서로 다른 두 종류가 거의 동시에
    // 캐릭터의 같은 빈 슬롯을 향해 날아오는 상황이 실제로 발생할 수 있다. 그래서 이미 확보된(같은
    // 종류) 슬롯 여유로 충분한지 먼저 보고, 부족하면 "물리적으로 남은 빈 슬롯 수"와 "이미 다른
    // 종류가 빈 슬롯을 예약 중인 개수"를 정확히 비교한다(OffroadContainer/LogContainer의
    // CanAddItemByData와 동일한 방식).
    //
    // _bNotifyOnFail: 넣을 수 없을 때 "가방 가득 참/습득 불가" UI 이벤트를 발행할지. 여러 슬롯을 훑어
    // 최적 슬롯을 고르는 TryTransferOneSlot의 선별 단계에서는 false로 호출해야 한다 - 거절된 슬롯마다
    // 이벤트를 쏘면 다른 슬롯이 멀쩡히 넘어가는 중에도 매 틱 경고가 뜬다.
    private bool CanAddToCharacterInventory(ItemData _sourceData, bool _bNotifyOnFail = true)
    {
        if (!(_sourceData is LogItemData logSource) || characterInventoryManager == null) return false;

        var slots = characterInventoryManager.GetInventorySlots();
        int maxItems = characterInventoryManager.GetMaxItemsPerSlot();

        int matchingExistingSpace = 0;
        int emptySlotCount = 0;
        for (int i = 0; i < characterInventoryManager.currentSlotCnt; i++)
        {
            if (slots[i].itemData == null)
            {
                emptySlotCount++;
            }
            else if (IsSameItemByData(_sourceData, slots[i].itemData))
            {
                matchingExistingSpace += Mathf.Max(0, maxItems - slots[i].totalCount);
            }
        }

        int pendingSameType = 0;
        int emptySlotsReservedByOthers = 0;
        for (int i = 0; i < flyingItems.Count; i++)
        {
            // toCarrier != null이면 운반 NPC(WithdrawToCarrierRoutine)로 향하는 아이템이라 캐릭터의
            // 자리를 전혀 차지하지 않는다. 이걸 걸러내지 않으면 NPC가 동시에 인출 중일 때 캐릭터
            // 몫으로 잘못 카운트되어, 실제로는 자리가 있는데도 없다고 오판할 수 있다.
            if (!flyingItems[i].toCharacter || flyingItems[i].toCarrier != null || flyingItems[i].item.itemType != ItemType.Log)
                continue;

            if (flyingItems[i].item.logState == logSource.logState && flyingItems[i].item.treeType == logSource.treeType)
            {
                pendingSameType++;
                continue;
            }

            // 다른 조합은 첫 등장에서 한 번만 처리한다.
            bool alreadyCounted = false;
            for (int j = 0; j < i; j++)
            {
                if (flyingItems[j].toCharacter && flyingItems[j].toCarrier == null && flyingItems[j].item.itemType == ItemType.Log &&
                    flyingItems[j].item.logState == flyingItems[i].item.logState &&
                    flyingItems[j].item.treeType == flyingItems[i].item.treeType)
                {
                    alreadyCounted = true;
                    break;
                }
            }
            if (alreadyCounted) continue;

            // 이 다른 조합이 실제로 몇 칸의 캐릭터 빈 슬롯을 필요로 하는지 계산한다. 대기 물량 중
            // "이미 확보된(같은 조합) 슬롯 여유"로 흡수되고 남은 초과분만 빈 슬롯으로 넘어가며, 그
            // 초과분을 슬롯당 최대 용량으로 나눠 올림한 값이 필요한 빈 슬롯 수다. (조합당 무조건 1칸으로만
            // 세면, 한 조합이 대량이라 빈 슬롯을 여러 칸 점유하는 경우를 놓쳐 초과 발사/증발이 생긴다.)
            int otherPending = 0;
            for (int k = i; k < flyingItems.Count; k++)
            {
                if (flyingItems[k].toCharacter && flyingItems[k].toCarrier == null && flyingItems[k].item.itemType == ItemType.Log &&
                    flyingItems[k].item.logState == flyingItems[i].item.logState &&
                    flyingItems[k].item.treeType == flyingItems[i].item.treeType)
                {
                    otherPending++;
                }
            }

            int otherExistingSpace = 0;
            for (int s = 0; s < characterInventoryManager.currentSlotCnt; s++)
            {
                if (slots[s].itemData is LogItemData otherSlotData &&
                    otherSlotData.logState == flyingItems[i].item.logState &&
                    otherSlotData.treeType == flyingItems[i].item.treeType)
                {
                    int remaining = maxItems - slots[s].totalCount;
                    if (remaining > 0) otherExistingSpace += remaining;
                }
            }

            int overflow = otherPending - otherExistingSpace;
            if (overflow > 0)
            {
                emptySlotsReservedByOthers += (overflow + maxItems - 1) / maxItems;
            }
        }

        // 총 여유 용량 = 기존에 확보된(같은 종류) 슬롯 여유 + (나에게 배정 가능한 빈 슬롯 수) * 슬롯당
        // 최대 용량. 배정 가능한 빈 슬롯 수는 다른 조합들이 실제로 필요로 하는 칸수를 뺀 값이다.
        int emptySlotsAvailableToMe = emptySlotCount - emptySlotsReservedByOthers;
        int totalCapacity = matchingExistingSpace;
        if (emptySlotsAvailableToMe > 0)
        {
            totalCapacity += maxItems * emptySlotsAvailableToMe;
        }

        bool isSuccess = pendingSameType < totalCapacity;

        if (!isSuccess && _bNotifyOnFail)
        {
            bool isFull = true;
            bool hasSpaceRemaining = false;

            for (int i = 0; i < characterInventoryManager.currentSlotCnt; i++)
            {
                if (slots[i].itemData == null)
                {
                    isFull = false;
                }
                else
                {
                    int slotPendingCount = 0;
                    for (int j = 0; j < flyingItems.Count; j++)
                    {
                        // 위 계산과 동일한 이유로, 운반 NPC로 향하는 아이템(toCarrier != null)은
                        // 캐릭터 슬롯을 차지하지 않으므로 여기서도 제외해야 한다.
                        if (flyingItems[j].toCharacter && flyingItems[j].toCarrier == null && IsSameItem(flyingItems[j].item, slots[i].itemData))
                        {
                            slotPendingCount++;
                        }
                    }

                    if (slots[i].totalCount + slotPendingCount < maxItems)
                    {
                        isFull = false;
                        hasSpaceRemaining = true;
                    }
                }
            }

            if (isFull)
            {
                characterInventoryManager.TriggerInventoryIsFull();
            }
            else if (hasSpaceRemaining)
            {
                characterInventoryManager.TriggerItemCantAcquied();
            }
        }

        return isSuccess;
    }

    private void AddToCharacterInventory(ItemData _sourceData, LogState _state)
    {
        if (_sourceData == null || characterInventoryManager == null) return;

        var slots = characterInventoryManager.GetInventorySlots();
        int maxItems = characterInventoryManager.GetMaxItemsPerSlot();

        for (int i = 0; i < characterInventoryManager.currentSlotCnt; i++)
        {
            if (slots[i].itemData != null &&
                slots[i].totalCount < maxItems &&
                IsSameItemByData(_sourceData, slots[i].itemData))
            {
                slots[i].AddCountByState(_state, (_sourceData as LogItemData)?.treeType ?? TreeType.None);
                characterInventoryManager.ItemAdded();
                return;
            }
        }

        for (int i = 0; i < characterInventoryManager.currentSlotCnt; i++)
        {
            if (slots[i].itemData == null)
            {
                ItemData newData = itemDataPool.Get(_sourceData.itemType);
                if (newData != null)
                {
                    newData.itemType = _sourceData.itemType;
                    newData.sprite = _sourceData.sprite;
                    newData.color = _sourceData.color;

                    if (newData is LogItemData newLogData && _sourceData is LogItemData sourceLogData)
                    {
                        newLogData.treeType = sourceLogData.treeType;
                        newLogData.logState = _state;
                    }

                    slots[i].Setup(newData, 0);
                    slots[i].AddCountByState(_state, (_sourceData as LogItemData)?.treeType ?? TreeType.None);
                    characterInventoryManager.ItemAdded();
                }

                return;
            }
        }
    }

    private bool IsSameItemByData(ItemData _data1, ItemData _data2)
    {
        if (_data1.itemType != _data2.itemType) return false;

        if (_data1 is LogItemData log1 && _data2 is LogItemData log2)
        {
            // 같은 로그 상태와 나무 종류인 경우에만 같은 슬롯에 보관
            return log1.logState == log2.logState && log1.treeType == log2.treeType;
        }

        return true;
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

    /// <summary>
    /// 실제 상자 스프라이트(OffroadContainerVComponent)가 붙어 있는 비주얼 트랜스폼. OffroadContainer
    /// 자신의 transform(GetTransform)은 위치 동기화용 로직 트랜스폼일 뿐 하위에 SpriteRenderer가 없으므로,
    /// 셰이더 효과 등 실제 렌더러가 필요한 용도는 반드시 이쪽을 써야 한다. OffroadVehicleObj.ResetObject()가
    /// 마을/던전 진입 시마다 현재 활성화된 차량의 컨테이너 오브젝트로 갱신한다.
    /// </summary>
    public Transform GetVisualTransform()
    {
        return visualTransform;
    }

    private void InteractionKeyPressed()
    {
        if (!bCanInteract || characterInventory == null) return;

        bIsInteracting = true;

        if (transferCoroutine == null)
        {
            // 상자가 가득 차서 아무것도 못 옮기는 경우, 전송 코루틴이 아예 시작되지 않아
            // TryTransferOneSlot이 돌지 못한다. 유저 입장에서는 "키를 눌렀는데 아무 일도 없는" 바로
            // 그 순간이므로, 교체가 가능한 상황인지 여기서 직접 따져 안내를 띄운다.
            if (!bInTown)
            {
                RevalidateLogSwapBlockedOrder();
            }

            if (HasAnyItemToTransfer())
            {
                if (bInTown)
                {
                    bPlayerOpenRequested = true;
                    OpenContainerImmediately();
                    if (bContainerVisualOpened)
                    {
                        bPlayerOpenRequested = false;
                        transferCoroutine = StartCoroutine(TransferAllItemsRoutine());
                    }
                }
                else
                {
                    transferCoroutine = StartCoroutine(TransferAllItemsRoutine());
                }
            }
        }
    }

    private void InteractionKeyCanceled()
    {
        bIsInteracting = false;
    }

    private void BindEvents()
    {
        if (inputManager == null) return;
        inputManager.inputReader.InteractionKeyPressedEvent -= InteractionKeyPressed;
        inputManager.inputReader.InteractionKeyPressedEvent += InteractionKeyPressed;

        inputManager.inputReader.InteractionKeyCanceledEvent -= InteractionKeyCanceled;
        inputManager.inputReader.InteractionKeyCanceledEvent += InteractionKeyCanceled;
    }

    private void ReleaseEvents()
    {
        if (inputManager == null) return;
        inputManager.inputReader.InteractionKeyPressedEvent -= InteractionKeyPressed;
        inputManager.inputReader.InteractionKeyCanceledEvent -= InteractionKeyCanceled;
    }

    private void OnDestroy()
    {
        ReleaseEvents();
    }

    private void UpdateInteractState()
    {
        // 자동 적재 모드에서는 상자와의 E 상호작용 자체가 없다(휴식 범위가 그 역할을 한다 - IsAutoLoading 참고).
        bool currentState = !IsInteractionDisabled && bCollisionEnabled && bCanReach && bPhysicalOverlapped;

        if (currentState != bLastInteractState)
        {
            bLastInteractState = currentState;
            bCanInteract = currentState;
            InteractStateEvent?.Invoke(currentState);
        }
    }

    private void OnTriggerEnter2D(Collider2D _other)
    {
        if (bCollisionEnabled == false)
            return;

        if (_other.CompareTag(PLAYER_TAG))
        {
            bPhysicalOverlapped = true;
            UpdateInteractState();
        }
    }

    private void OnTriggerStay2D(Collider2D _other)
    {
        if (bCollisionEnabled == false)
            return;

        if (_other.CompareTag(PLAYER_TAG))
        {
            if (bPhysicalOverlapped == false)
            {
                bPhysicalOverlapped = true;
                UpdateInteractState();
            }
        }
    }

    private void OnTriggerExit2D(Collider2D _other)
    {
        if (_other.CompareTag(PLAYER_TAG))
        {
            bPhysicalOverlapped = false;
            bIsInteracting = false;
            bPlayerOpenRequested = false;
            UpdateInteractState();

            // 자동 적재 중이면 상자 콜라이더와 무관하게 휴식 범위가 사정권이므로, 상자 옆을 지나쳤다고 전송을 끊지 않는다.
            if (transferCoroutine != null && !IsAutoLoading())
            {
                StopCoroutine(transferCoroutine);
                transferCoroutine = null;
            }
        }
    }

    public void ExpandInventorySlotCnt(float _amount)
    {
        currentSlotCount = Mathf.Min(currentSlotCount + (int)_amount, SYSTEM_VAR.MAX_INVENTORY_CNT);
        SpecChangedEvent?.Invoke();
    }

    public void LogCapacityIncrease(float _amount)
    {
        maxItemsPerSlot += (int)_amount;
    }

    public void PopulateSaveData(ref InventorySaveData _saveData)
    {
        _saveData.money = 0;
        _saveData.carrot = 0;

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
                itemSaveData.color = slot.itemData.color;

                if (slot.itemData is LogItemData logData)
                {
                    itemSaveData.treeType = logData.treeType;
                    itemSaveData.logState = logData.logState;
                    slotData.treeTypeCounts = slot.GetTreeTypeCounts();
                }

                slotData.itemSaveData = itemSaveData;
            }

            _saveData.slots.Add(slotData);
        }
    }

    /// <summary>
    /// 저장 시점에 아직 어느 컨테이너 슬롯에도 커밋되지 않은 "운반 중" 로그를 세이브 데이터에만
    /// 가상으로 정산한다(라이브 상태는 건드리지 않음). 방향 규칙:
    ///  - 이 컨테이너 -> 캐릭터로 날아가던 것: 캐릭터 세이브로 착지시킨다.
    ///  - 이 컨테이너 -> 포터로 날아가던 것 / 포터가 인벤토리에 들고 있던 것: 저장되지 않는 포터
    ///    대신 소스인 이 컨테이너 세이브로 되돌린다(인출 되돌리기).
    ///  - 이 컨테이너로 납품되던 것: 목적지인 이 컨테이너 세이브로 착지시킨다.
    ///
    /// 되돌릴 대상(_offroadSave)이 가득 찬 경우(던전을 왕복하며 포터가 이월 로그를 든 채 컨테이너가
    /// 다시 채워진 상황 등)에는, 포터가 원래 향하던 목적지인 LogContainer 세이브로 전진 납품해
    /// 유실을 막는다(fallback). 이 fallback이 정확하려면 반드시 LogContainer의 운반분이 먼저
    /// 정산된 뒤(_logContainerSave가 최신 상태)에 이 메서드를 호출해야 한다.
    /// </summary>
    public void AppendTransitToSaveData(ref InventorySaveData _offroadSave, ref InventorySaveData _characterSave,
        ref InventorySaveData _logContainerSave, int _characterMaxPerSlot, int _logContainerMaxPerSlot,
        IReadOnlyList<OffroadPorterNPC> _porters)
    {
        // 1. 이 컨테이너와 얽힌 비행 중 로그 정산
        for (int i = 0; i < flyingItems.Count; i++)
        {
            LogItem item = flyingItems[i].item;
            if (item == null || item.itemType != ItemType.Log) continue;

            if (flyingItems[i].toCarrier != null)
            {
                // 포터로 향하던 것 -> 소스인 이 컨테이너로 되돌린다(가득이면 LogContainer로 전진).
                MergeRollback(ref _offroadSave, maxItemsPerSlot, ref _logContainerSave, _logContainerMaxPerSlot,
                    item.treeType, item.logState, item.color);
            }
            else if (flyingItems[i].toCharacter)
            {
                // 캐릭터로 향하던 것 -> 캐릭터 인벤토리로 착지(발사 시점 용량 검사로 자리 보장).
                if (!SaveDataMerge.AddLog(ref _characterSave, item.treeType, item.logState, item.color, _characterMaxPerSlot))
                    Debug.LogWarning("[OffroadContainer] 저장 정산: 캐릭터행 비행 로그를 넣을 자리가 없습니다.");
            }
            else
            {
                // 이 컨테이너로 납품되던 것 -> 목적지인 이 컨테이너로 착지(가득이면 LogContainer로 전진).
                MergeRollback(ref _offroadSave, maxItemsPerSlot, ref _logContainerSave, _logContainerMaxPerSlot,
                    item.treeType, item.logState, item.color);
            }
        }

        // 2. 포터가 인벤토리에 들고 있던 로그 정산 -> 소스인 이 컨테이너로 되돌린다(가득이면 LogContainer로 전진).
        if (_porters == null) return;
        for (int p = 0; p < _porters.Count; p++)
        {
            OffroadPorterNPC porter = _porters[p];
            if (porter == null || porter.inventory == null) continue;

            List<InventorySlot> porterSlots = porter.inventory.GetInventorySlots();
            int slotCnt = porter.inventory.currentSlotCnt;
            for (int s = 0; s < slotCnt; s++)
            {
                InventorySlot slot = porterSlots[s];
                if (!(slot.itemData is LogItemData logData) || slot.totalCount <= 0) continue;

                // 슬롯은 단일 (나무종류/등급) 조합이라 totalCount만큼 같은 로그를 되돌리면 된다.
                for (int c = 0; c < slot.totalCount; c++)
                {
                    MergeRollback(ref _offroadSave, maxItemsPerSlot, ref _logContainerSave, _logContainerMaxPerSlot,
                        logData.treeType, logData.logState, logData.color);
                }
            }
        }
    }

    /// <summary>
    /// 저장 정산용: 로그 1개를 우선 _primary(OffroadContainer) 세이브로 되돌리고, 자리가 없으면
    /// _fallback(LogContainer) 세이브로 전진 납품한다. 둘 다 가득이면(모든 컨테이너가 꽉 찬 극단
    /// 상황) 경고만 남긴다.
    /// </summary>
    private static void MergeRollback(ref InventorySaveData _primary, int _primaryMax,
        ref InventorySaveData _fallback, int _fallbackMax, TreeType _treeType, LogState _logState, Color _color)
    {
        if (SaveDataMerge.AddLog(ref _primary, _treeType, _logState, _color, _primaryMax)) return;
        if (SaveDataMerge.AddLog(ref _fallback, _treeType, _logState, _color, _fallbackMax)) return;
        Debug.LogWarning("[OffroadContainer] 저장 정산: 운반 로그를 넣을 자리가 없습니다(모든 컨테이너 가득 참).");
    }

    public void LoadSaveData(InventorySaveData _data)
    {
        // 기존 슬롯 초기화
        for (int i = 0; i < inventorySlots.Count; i++)
        {
            if (inventorySlots[i].itemData is ItemData itemData)
            {
                itemDataPool.Release(itemData);
            }
            inventorySlots[i].Setup(null, 0);
        }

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
                        newData.color = slotData.itemSaveData.color;

                        if (newData is LogItemData logData)
                        {
                            logData.treeType = slotData.itemSaveData.treeType;
                            logData.logState = slotData.itemSaveData.logState;

                            if (logItemTypeDataBase != null)
                            {
                                var typeData = logItemTypeDataBase.Get(logData.treeType);
                                if (typeData != null)
                                {
                                    // 황금/다이아/무지개 원목은 상태별 스프라이트를 써야 한다.
                                    logData.sprite = typeData.GetSprite(logData.logState);
                                }
                            }
                        }

                        inventorySlots[i].Setup(newData, slotData.totalCount);

                        if (slotData.treeTypeCounts != null && slotData.treeTypeCounts.Length > 0)
                        {
                            inventorySlots[i].LoadTreeTypeCounts(slotData.treeTypeCounts);
                        }
                    }
                }
            }
        }

        ContainerUpdatedEvent?.Invoke();
        SpecChangedEvent?.Invoke();
    }

    public void DisableCollision()
    {
        bCollisionEnabled = false;
        bIsInteracting = false;
        UpdateInteractState();

        if (transferCoroutine != null)
            StopCoroutine(transferCoroutine);

        transferCoroutine = null;
    }

    public void EnableCollision()
    {
        bCollisionEnabled = true;
        UpdateInteractState();
    }

    /// <summary>
    /// 플레이어 전송을 그 자리에서 끊는다(마을에서 차량 탑승 시).
    /// transferCoroutine만 멈추면 이미 시작된 TransferOneSlotVisualRoutine은 슬롯이 빌 때까지 계속 발사하므로,
    /// 세대 값을 올려 그 루프도 다음 발사 전에 빠져나오게 한다. 이미 발사된 원목은 flyingItems에서 정상 착지한다.
    /// (던전은 탑승 전에 DropAllItem이 캐릭터 슬롯을 비워 같은 결과가 된다)
    /// </summary>
    public void CancelPlayerTransfer()
    {
        playerTransferGeneration++;
        bIsInteracting = false;
        bPlayerOpenRequested = false;

        if (transferCoroutine != null)
        {
            StopCoroutine(transferCoroutine);
            transferCoroutine = null;
        }
    }

    public void SetInTown(bool _boolean)
    {
        bInTown = _boolean;

        // 원격 운반 서비스·자동 적재는 맵에 새로 도착할 때마다 캐릭터가 움직일 수 있게 된 뒤 다시 시작한다.
        bRemoteTransportStarted = false;
        bRemoteTransportDeparted = false;
        bRemoteDeparting = false;
        bRemoteWasParked = false;
        bAutoLoadStarted = false;

        // 맵이 바뀌면 이전 맵에서 빨려오던 원목은 사라진다 - 직행 줍기 예약이 남아 상자 여유를 잡아먹지 않게 비운다.
        // 손에 든 원목은 결과창 직전에 이미 상자에 들어갔다(CommitDirectHandNow) - 남은 연출분만 치운다.
        directPickups.Clear();
        ClearDirectHand();

        // 자동 적재 모드(던전 전용) 여부가 바뀌었을 수 있다 - E 상호작용 가능 여부를 다시 맞춘다.
        UpdateInteractState();
    }

    /// <summary>
    /// 주어진 월드 좌표가 컨테이너의 실제 충돌 반경(collider) 안에 들어와 있는지 확인합니다.
    /// NPC가 길찾기로 컨테이너를 향해 이동하다가 이 반경에 들어오는 순간 납품을 시작한다.
    /// </summary>
    public bool IsWithinInteractRadius(Vector3 _worldPos)
    {
        if (col == null) return false;
        return col.OverlapPoint(_worldPos);
    }

    /// <summary>
    /// 날아가는 연출 없이, 여유 슬롯이 있으면 즉시 데이터를 커밋한다(캐릭터 사망 등 연출이 무의미한 상황용).
    /// 던전 입장 등 여러 아이템을 한 프레임에 연속으로 강제 이전할 때는 _playSound를 false로 넘겨
    /// SFX가 아이템 개수만큼 중첩 재생되는 것을 막는다.
    /// </summary>
    public bool TryAddLogItemDataDirect(LogItemData _sourceData, LogState _state, bool _playSound = true)
    {
        if (!CanAddItemByData(_sourceData)) return false;

        AddItemByData(_sourceData, _state);
        if (_playSound)
        {
            Sound.PlayUI(SoundID.GetItem);
        }
        return true;
    }

    /// <summary>
    /// 럼버잭 NPC 등 플레이어가 아닌 소비자가 로그를 컨테이너에 직접 납품할 때 사용하는 공개 API.
    /// 플레이어가 TransferOneSlotVisualRoutine으로 넣을 때와 동일하게 로그가 날아가는 연출(flyingItems)을
    /// 거치며, 슬롯 데이터는 착지 시점(UpdateFlyingItems)에 실제로 커밋된다.
    ///
    /// (서로 다른 나무종류/등급을 가진 두 NPC가 거의 동시에 같은 빈 슬롯을 향해 발사되면, 착지
    /// 전까지는 CanAddItemByData의 pendingCount 계산이 이미 발사된 물량을 반영해 여유 공간을
    /// 정확히 판단한다. 그래서 착지 시점 커밋이어도 슬롯 초과로 인한 증발이 발생하지 않는다.)
    ///
    /// 플레이어 전용 상호작용 상태(bIsInteracting/transferCoroutine/물리 오버랩)는 전혀 건드리지 않으므로
    /// 플레이어의 컨테이너 상호작용이나 다른 NPC의 납품 호출과 서로 간섭하지 않는다.
    /// </summary>
    public bool TryDepositLogItemVisual(LogItemData _sourceData, Vector3 _fromWorldPos, LogState _state)
    {
        if (!CanAddItemByData(_sourceData)) return false;

        LogItemData visualData = new LogItemData
        {
            treeType = _sourceData.treeType,
            logState = _state,
            color = _sourceData.color
        };

        LogItem flyingItem = logItemPoolManager.GetLogItem(visualData);
        flyingItem.SetFlyingItemSortingLayer();
        flyingItem.IsDropItem(false);
        flyingItem.spriteRenderer.sortingOrder = 100;

        Vector3 containerPos = transform.position + new Vector3(0f, 0.2f, 0f);

        Vector3 dir = (containerPos - _fromWorldPos).normalized;
        if (dir == Vector3.zero) dir = Vector3.up;
        Vector3 normal = new Vector3(-dir.y, dir.x, 0f);
        float arcPower = UnityEngine.Random.Range(-0.3f, 0.3f);
        Vector3 trajectoryJitter = normal * arcPower;

        float rotationSpeed = UnityEngine.Random.Range(90f, 270f) * (UnityEngine.Random.value > 0.5f ? 1f : -1f);

        flyingItem.transform.position = _fromWorldPos;
        flyingItem.ContainerTransferLaunch(_fromWorldPos, containerPos, UnityEngine.Random.Range(0.8f, 1.2f), UnityEngine.Random.Range(0.5f, 0.5f), trajectoryJitter, rotationSpeed);

        flyingItems.Add(new FlyingTransferItem { item = flyingItem, toCharacter = false, fromCharacter = false });

        return true;
    }

    /// <summary>
    /// NPC 인벤토리의 로그 아이템들을 캐릭터의 컨테이너 전송과 동일한 시간 간격(인터벌)을 적용하여 천천히 납품합니다.
    /// 납품 연출이 모두 끝나면 _onComplete 콜백을 호출합니다. 인자는 "이번 시도에서 실제로 하나라도
    /// 넣었는지"이며, 납품 도중/직후에 흡입 중이던 다른 로그가 뒤늦게 착지해 인벤토리 총량이 달라져도
    /// 영향받지 않도록 넣은 개수를 여기서 직접 셉니다(호출부가 전/후 총량을 비교하지 않게 하기 위함).
    /// </summary>
    public void TransferFromNPC(LumberjackInventoryComponent _npcInventory, Vector3 _fromWorldPos, Action<bool> _onComplete)
    {
        StartCoroutine(NPCTransferRoutine(_npcInventory, _fromWorldPos, _onComplete));
    }

    private IEnumerator NPCTransferRoutine(LumberjackInventoryComponent _npcInventory, Vector3 _fromWorldPos, Action<bool> _onComplete)
    {
        // TEMP DEBUG
        LJDebugLog.Log($"[LJDebug] t={Time.time:F2} NPCTransferRoutine 시작. npc={_npcInventory.name}({_npcInventory.GetEntityId()}), 슬롯수={_npcInventory.currentSlotCnt}");

        bool anyDelivered = false;
        var slots = _npcInventory.GetInventorySlots();
        for (int i = 0; i < _npcInventory.currentSlotCnt; i++)
        {
            var slot = slots[i];
            if (!(slot.itemData is LogItemData logData) || slot.totalCount <= 0) continue;

            bool slotTransferredAny = false;
            while (slot.totalCount > 0)
            {
                if (!TryDepositLogItemVisual(logData, _fromWorldPos, logData.logState))
                {
                    // TEMP DEBUG
                    LJDebugLog.Log($"[LJDebug] t={Time.time:F2} NPCTransferRoutine 슬롯{i} 납품 중단. npc={_npcInventory.name}({_npcInventory.GetEntityId()}), 조합=({logData.treeType}/{logData.logState}), 남은수량={slot.totalCount}");
                    break;
                }

                slot.TakeOneItem();
                Sound.PlayUI(SoundID.OutItem);
                slotTransferredAny = true;
                anyDelivered = true;

                // 이 코루틴을 미래에 외부에서 취소하는 경로가 생기더라도(현재는 없음), 슬롯이 이번
                // 아이템으로 완전히 비었으면 즉시 정리해서 totalCount==0인데 itemData가 남아있는
                // "유령 점유" 슬롯이 생기지 않도록 방어한다(WithdrawToCarrierRoutine과 동일한 패턴).
                if (slot.totalCount == 0)
                {
                    _npcInventory.ItemDeleted(slot);
                }

                yield return GetFlyIntervalWait();
            }

            if (slotTransferredAny)
            {
                yield return new WaitForSeconds(transferInterval / Mathf.Max(0.01f, itemTransferSpeedMul));
            }
        }

        // TEMP DEBUG
        LJDebugLog.Log($"[LJDebug] t={Time.time:F2} NPCTransferRoutine 완료, 콜백 호출 직전. npc={_npcInventory.name}({_npcInventory.GetEntityId()}), anyDelivered={anyDelivered}");

        _onComplete?.Invoke(anyDelivered);
    }

    /// <summary>
    /// 운반 NPC(OffroadPorterNPC 등)가 이 컨테이너의 로그를 자신의 인벤토리로 꺼내갈 때 사용하는 공개 API.
    /// TransferFromNPC(납품)와 반대 방향으로, 컨테이너 -> 운반 NPC 인벤토리로 로그가 하나씩 날아가는 연출을 거친다.
    /// 반환하는 Coroutine 핸들은 CancelWithdraw로 도중에 취소할 때 쓴다.
    /// </summary>
    public Coroutine WithdrawToCarrier(LumberjackInventoryComponent _carrierInventory, Action<bool> _onComplete)
    {
        return StartCoroutine(WithdrawToCarrierRoutine(_carrierInventory, _onComplete));
    }

    /// <summary>
    /// 진행 중인 인출 코루틴을 중단한다. 이미 발사되어 flyingItems에 들어간 아이템은(발사 시점에
    /// 데이터가 이미 커밋되므로) 이 컨테이너의 UpdateFlyingItems에 의해 그대로 착지/습득되고,
    /// 아직 발사되지 않은(더 가져오려던) 나머지만 취소된다. _onComplete는 호출되지 않는다.
    /// </summary>
    public void CancelWithdraw(Coroutine _coroutine)
    {
        if (_coroutine != null)
        {
            StopCoroutine(_coroutine);
        }
    }

    private IEnumerator WithdrawToCarrierRoutine(LumberjackInventoryComponent _carrierInventory, Action<bool> _onComplete)
    {
        if (_carrierInventory == null)
        {
            _onComplete?.Invoke(false);
            yield break;
        }

        // 착지 시점 커밋이라 코루틴이 끝나는 시점엔 방금 발사한 아이템들이 아직 캐리어 인벤토리에
        // 반영되지 않았을 수 있다. bInventoryIsEmpty만으로 완료를 판단하면 "분명히 인출했는데
        // 아직 착지 전이라 비어있다고 착각해서" 바로 Idle로 돌아가 버리는 문제가 생기므로, 이번
        // 세션에서 실제로 하나라도 발사했는지를 별도로 반환한다.
        bool anyWithdrawn = false;

        for (int i = 0; i < currentSlotCount; i++)
        {
            InventorySlot slot = inventorySlots[i];
            if (!(slot.itemData is LogItemData sourceData) || slot.totalCount <= 0) continue;

            bool transferredAny = false;
            while (slot.totalCount > 0)
            {
                // 착지 시점(UpdateFlyingItems)에 실제로 커밋되므로, 아직 도착하지 않고 날아오는 중인
                // 물량까지 캐리어의 여유 공간과 비교해야 한다. FLY_INTERVAL(0.075초)이 실제 비행
                // 시간(0.8~1.2초)보다 훨씬 짧아 앞서 발사된 아이템들이 아직 반영 안 된 상태로 계속
                // 승인되면, 실제 용량보다 훨씬 많이 발사되어 나중에 도착한 아이템이 갈 곳을 잃는다.
                int pendingSameTypeForCarrier = 0;
                int emptySlotsReservedByOthers = 0;
                int carrierMaxPerSlot = _carrierInventory.maxItemCntPerSlot;
                for (int j = 0; j < flyingItems.Count; j++)
                {
                    if (!flyingItems[j].toCharacter || flyingItems[j].toCarrier != _carrierInventory ||
                        flyingItems[j].item.itemType != ItemType.Log)
                        continue;

                    if (flyingItems[j].item.logState == sourceData.logState && flyingItems[j].item.treeType == sourceData.treeType)
                    {
                        pendingSameTypeForCarrier++;
                        continue;
                    }

                    // 다른 조합은 첫 등장에서 한 번만 처리한다.
                    bool alreadyCounted = false;
                    for (int k = 0; k < j; k++)
                    {
                        if (flyingItems[k].toCharacter && flyingItems[k].toCarrier == _carrierInventory &&
                            flyingItems[k].item.itemType == ItemType.Log &&
                            flyingItems[k].item.logState == flyingItems[j].item.logState &&
                            flyingItems[k].item.treeType == flyingItems[j].item.treeType)
                        {
                            alreadyCounted = true;
                            break;
                        }
                    }
                    if (alreadyCounted) continue;

                    // 이 다른 조합이 실제로 몇 칸의 캐리어 빈 슬롯을 필요로 하는지 계산한다. 대기 물량 중
                    // "이미 확보된(같은 조합) 슬롯 여유"로 흡수되고 남은 초과분만 빈 슬롯으로 넘어가며, 그
                    // 초과분을 슬롯당 최대 용량으로 나눠 올림한 값이 필요한 빈 슬롯 수다. (조합당 무조건 1칸으로만
                    // 세면, 캐리어가 다중 슬롯일 때 한 조합이 빈 슬롯을 여러 칸 점유하는 경우를 놓쳐,
                    // 내가 초과 발사되고 나중에 착지하는 쪽이 갈 곳을 잃는 증발 버그가 생긴다.)
                    int otherPending = 0;
                    for (int k = j; k < flyingItems.Count; k++)
                    {
                        if (flyingItems[k].toCharacter && flyingItems[k].toCarrier == _carrierInventory &&
                            flyingItems[k].item.itemType == ItemType.Log &&
                            flyingItems[k].item.logState == flyingItems[j].item.logState &&
                            flyingItems[k].item.treeType == flyingItems[j].item.treeType)
                        {
                            otherPending++;
                        }
                    }

                    int otherExistingSpace = _carrierInventory.GetMatchingSlotSpaceFor(flyingItems[j].item.logState, flyingItems[j].item.treeType);

                    int overflow = otherPending - otherExistingSpace;
                    if (overflow > 0)
                    {
                        emptySlotsReservedByOthers += (overflow + carrierMaxPerSlot - 1) / carrierMaxPerSlot;
                    }
                }

                // 총 여유 용량 = 기존에 확보된(같은 종류) 슬롯 여유 + (나에게 배정 가능한 빈 슬롯 수) *
                // 슬롯당 최대 용량. 배정 가능한 빈 슬롯 수는 다른 조합들이 실제로 필요로 하는 칸수를 뺀 값이다.
                int matchingExistingSpace = _carrierInventory.GetMatchingSlotSpaceFor(sourceData);
                int emptySlotsAvailableToMe = _carrierInventory.GetEmptySlotCount() - emptySlotsReservedByOthers;
                int totalCapacityForCarrier = matchingExistingSpace;
                if (emptySlotsAvailableToMe > 0)
                {
                    totalCapacityForCarrier += carrierMaxPerSlot * emptySlotsAvailableToMe;
                }

                if (pendingSameTypeForCarrier >= totalCapacityForCarrier) break;

                LogState takenState = slot.TakeOneItem();
                Sound.PlayUI(SoundID.OutItem);

                // GetLogItem(LogItemData)는 treeType/logState만 읽으므로 임시 LogItemData를 만들지 않고 값 오버로드를 쓴다.
                LogItem flyingItem = logItemPoolManager.GetLogItem(sourceData.treeType, takenState);
                flyingItem.SetFlyingItemSortingLayer();
                flyingItem.IsDropItem(false);
                flyingItem.spriteRenderer.sortingOrder = 100;

                Vector3 containerPos = transform.position + new Vector3(0f, 0.2f, 0f);
                Vector3 carrierPos = _carrierInventory.transform.position;

                Vector3 dir = (carrierPos - containerPos).normalized;
                if (dir == Vector3.zero) dir = Vector3.up;
                Vector3 normal = new Vector3(-dir.y, dir.x, 0f);
                float arcPower = UnityEngine.Random.Range(-0.3f, 0.3f);
                Vector3 trajectoryJitter = normal * arcPower;

                float rotationSpeed = UnityEngine.Random.Range(90f, 270f) * (UnityEngine.Random.value > 0.5f ? 1f : -1f);

                flyingItem.transform.position = containerPos;
                flyingItem.DynamicTransferLaunch(containerPos, _carrierInventory.transform, UnityEngine.Random.Range(0.8f, 1.2f), UnityEngine.Random.Range(0.5f, 0.5f), trajectoryJitter, rotationSpeed);

                flyingItems.Add(new FlyingTransferItem { item = flyingItem, toCharacter = true, fromCharacter = false, toCarrier = _carrierInventory });

                transferredAny = true;
                anyWithdrawn = true;

                // 슬롯이 이번 아이템으로 완전히 비었다면 바로 정리한다. 아래 yield 도중
                // CancelWithdraw(StopCoroutine)로 이 코루틴이 외부에서 즉시 중단되면(예: 텔레포트
                // 취소) 루프 밖의 정리 코드에 도달하지 못해, totalCount는 0인데 itemData는 남아있는
                // "유령 점유" 슬롯이 생겨 이후 같은 나무종류만 받을 수 있게 굳어버리는 문제가 있었다.
                if (slot.totalCount == 0)
                {
                    ItemDeleted(slot);
                    ContainerUpdatedEvent?.Invoke();
                }

                yield return GetFlyIntervalWait();
            }

            if (transferredAny)
            {
                yield return new WaitForSeconds(transferInterval / Mathf.Max(0.01f, itemTransferSpeedMul));
            }
        }

        _onComplete?.Invoke(anyWithdrawn);
    }

    // 로그를 실제로 슬롯에 커밋하는 시점이 착지 시점(UpdateFlyingItems)이므로, 아직 도착하지 않고
    // 날아오는 중인 물량까지 감안해야 한다. 단순히 "빈 슬롯 용량을 전부 더한 합"과 비교하면, 서로
    // 다른 조합이 같은 빈 슬롯 하나를 향해 거의 동시에 발사됐을 때 둘 다 "빈 슬롯 있음"으로 통과해
    // 버려 나중에 착지하는 쪽이 갈 곳을 잃는다(증발). 그래서 이미 확보된(같은 종류) 슬롯 여유로
    // 충분한지 먼저 보고, 부족하면 "물리적으로 남은 빈 슬롯 수"와 "이미 빈 슬롯을 예약 중인 서로
    // 다른 종류의 개수"를 정확히 비교한다. 단순 불리언(다른 종류가 하나라도 있으면 무조건 거절)으로
    // 하면 빈 슬롯이 2개 있는데 서로 다른 종류 2개가 동시에 들어와도 하나가 불필요하게 거절당해,
    // 럼버잭 NPC가 그 세션에 하나도 못 넣어서 재시도 없이 영구 정지(bPermanentlyStuck)하는 상황을
    // 실제보다 더 자주 유발할 수 있었다.
    public bool CanAddItemByData(ItemData _sourceData)
    {
        if (!(_sourceData is LogItemData logSource)) return false;

        // 직행 줍기로 캐릭터에게 빨려오는 중이거나 주워서 손에 든 원목이 있으면 그 몫까지 센다. 없으면(특성이 없거나
        // 가방이 막히지 않은 평소) 아래 계산 그대로다.
        if (directPickups.Count > 0 || HasUncommittedDirectHand()) return CanAddItemByDataWithDirectPickups(logSource);

        int matchingExistingSpace = 0;
        int emptySlotCount = 0;
        for (int i = 0; i < currentSlotCount; i++)
        {
            if (inventorySlots[i].itemData == null)
            {
                emptySlotCount++;
            }
            else if (IsSameItemByData(_sourceData, inventorySlots[i].itemData))
            {
                int remaining = maxItemsPerSlot - inventorySlots[i].totalCount;
                if (remaining > 0) matchingExistingSpace += remaining;
            }
        }

        int pendingSameType = 0;
        int emptySlotsReservedByOthers = 0;
        for (int i = 0; i < flyingItems.Count; i++)
        {
            // !toCharacter인 항목은 캐릭터/NPC가 이 컨테이너로 납품 중인(아직 착지 안 한) 물량이다.
            if (flyingItems[i].toCharacter || flyingItems[i].item.itemType != ItemType.Log) continue;

            if (flyingItems[i].item.logState == logSource.logState && flyingItems[i].item.treeType == logSource.treeType)
            {
                pendingSameType++;
                continue;
            }

            // 다른 조합은 첫 등장에서 한 번만 처리한다.
            bool alreadyCounted = false;
            for (int j = 0; j < i; j++)
            {
                // flyingItems[j]가 flyingItems[i]와 같은 (다른) 조합이면 이미 처리된 것이다.
                if (!flyingItems[j].toCharacter && flyingItems[j].item.itemType == ItemType.Log &&
                    flyingItems[j].item.logState == flyingItems[i].item.logState &&
                    flyingItems[j].item.treeType == flyingItems[i].item.treeType)
                {
                    alreadyCounted = true;
                    break;
                }
            }
            if (alreadyCounted) continue;

            // 이 다른 조합이 실제로 몇 칸의 빈 슬롯을 필요로 하는지 계산한다. 대기 물량 중 "이미
            // 확보된(같은 조합) 슬롯 여유"로 흡수되고 남은 초과분만 빈 슬롯으로 넘어가며, 그 초과분을
            // 슬롯당 최대 용량으로 나눠 올림한 값이 필요한 빈 슬롯 수다. (조합당 무조건 1칸으로만 세면,
            // 한 조합이 대량이라 빈 슬롯을 여러 칸 점유하는 경우를 놓쳐 초과 발사/증발이 생긴다.)
            int otherPending = 0;
            for (int k = i; k < flyingItems.Count; k++)
            {
                if (!flyingItems[k].toCharacter && flyingItems[k].item.itemType == ItemType.Log &&
                    flyingItems[k].item.logState == flyingItems[i].item.logState &&
                    flyingItems[k].item.treeType == flyingItems[i].item.treeType)
                {
                    otherPending++;
                }
            }

            int otherExistingSpace = 0;
            for (int s = 0; s < currentSlotCount; s++)
            {
                if (inventorySlots[s].itemData is LogItemData otherSlotData &&
                    otherSlotData.logState == flyingItems[i].item.logState &&
                    otherSlotData.treeType == flyingItems[i].item.treeType)
                {
                    int remaining = maxItemsPerSlot - inventorySlots[s].totalCount;
                    if (remaining > 0) otherExistingSpace += remaining;
                }
            }

            int overflow = otherPending - otherExistingSpace;
            if (overflow > 0)
            {
                emptySlotsReservedByOthers += (overflow + maxItemsPerSlot - 1) / maxItemsPerSlot;
            }
        }

        // 총 여유 용량 = 기존에 확보된(같은 종류) 슬롯 여유 + (나에게 배정 가능한 빈 슬롯 수) * 슬롯당
        // 최대 용량. 배정 가능한 빈 슬롯 수는 다른 조합들이 실제로 필요로 하는 칸수를 뺀 값이다.
        int emptySlotsAvailableToMe = emptySlotCount - emptySlotsReservedByOthers;
        int totalCapacity = matchingExistingSpace;
        if (emptySlotsAvailableToMe > 0)
        {
            totalCapacity += maxItemsPerSlot * emptySlotsAvailableToMe;
        }

        return pendingSameType < totalCapacity;
    }

    /// <returns>실제로 슬롯에 적재됐는지. 여유 슬롯이 없으면 아무것도 하지 않고 false를 반환한다.</returns>
    private bool AddItemByData(ItemData _sourceData, LogState _state)
    {
        if (_sourceData == null) return false;

        // 1. 현재 활성화된 슬롯 범위 내에서 기존 슬롯 확인 (중첩 가능하고 공간이 있는지)
        for (int i = 0; i < currentSlotCount; i++)
        {
            if (inventorySlots[i].itemData != null &&
                inventorySlots[i].totalCount < maxItemsPerSlot &&
                IsSameItemByData(_sourceData, inventorySlots[i].itemData))
            {
                inventorySlots[i].AddCountByState(_state, (_sourceData as LogItemData)?.treeType ?? TreeType.None);
                ContainerUpdatedEvent?.Invoke();
                return true;
            }
        }

        // 2. 현재 활성화된 슬롯 범위 내에서 빈 슬롯을 찾아 추가
        for (int i = 0; i < currentSlotCount; i++)
        {
            if (inventorySlots[i].itemData == null)
            {
                ItemData newData = itemDataPool.Get(_sourceData.itemType);
                if (newData == null)
                    return false;

                // 데이터 복사
                newData.itemType = _sourceData.itemType;
                newData.sprite = _sourceData.sprite;
                newData.color = _sourceData.color;

                if (newData is LogItemData newLogData && _sourceData is LogItemData sourceLogData)
                {
                    newLogData.treeType = sourceLogData.treeType;
                    newLogData.logState = _state;
                }

                inventorySlots[i].Setup(newData, 0);
                inventorySlots[i].AddCountByState(_state, (_sourceData as LogItemData)?.treeType ?? TreeType.None);
                ContainerUpdatedEvent?.Invoke();

                return true;
            }
        }

        return false;
    }

    // ── 교체 시스템(이동식 운반 상자) ───────────────────────────────────────────────
    //
    // 인벤토리의 원목을 상자에 넣으려는데 상자에 자리가 없을 때, 상자 안의 값싼 슬롯 하나를 내려놓아
    // 자리를 만드는 기능이다. 규칙은 인벤토리 쪽(InventoryManager의 교체 시스템 주석)과 같다 -
    // 자격(개당 더 싸야 함, 보석 보호) / 상한(총 가치 ≤ 들어올 원목 개당 가치 × min(개수, 최대 중첩)) /
    // 선정(총 가치 최소, 같으면 더 싼 수종) / sticky / 교체 후 쿨다운.
    //
    // 다른 점은 "들어올 원목이 몇 개인가"다. 인벤토리 교체에서는 바닥에 보이는 개수를 추정치로 쓰지만,
    // 여기서는 <b>가방에 든 개수</b>라 정확한 값이다.
    //
    // 들어올 원목은 <b>가방 슬롯 전부</b>가 후보다. 슬롯마다 버릴 상자 슬롯을 찾고, 이득(들어올 원목 개당 가치 ×
    // 개수 − 버릴 슬롯 총 가치)이 가장 큰 거래 하나를 제안한다(TryFindLogSwapVictimSlot). 예전엔 전송 순서 1위
    // (보석 → 개당 가치 → 개수)인 한 종류만 따져서, 그 종류로 버릴 슬롯이 없으면 다른 슬롯으로 성립하는 거래가
    // 있어도 제안이 없었다 - 가방의 황금 잿불 5개(300만 × 5)가 막혀 있으면 상자의 잿불 30개(3,000만)는 상한을
    // 넘어 탈락하고, 가방의 용암수액 30개(3억)로 바꾸는 거래는 따져 보지도 않았다. 그때는 교체 뒤의 전송을 평소
    // 순서에 맡겼기 때문에 1위 종류만 안내할 수 있었는데, 지금은 안내한 가방 슬롯을 직접 먼저 넘긴다(swapForcedSlot).
    //
    // 방향은 인벤토리 -> 상자일 때만이다. 마을에서는 상자 -> 인벤토리로 흐르므로(bInTown) 교체가
    // 성립하지 않는다.

    /// <summary>
    /// 버려질 슬롯이나 들어올 원목이 바뀌었을 때(생김 / 사라짐 / 다른 슬롯으로 옮겨감 / 개수 변화)
    /// 발생한다. 최신 내용은 GetLogSwapInfo()로 읽는다.
    /// </summary>
    public event Action SwapStateChangedEvent;

    // 상자가 가방의 원목을 하나도 받아주지 못하는 상태인지(교체 발동 조건 1). TryTransferOneSlot과
    // RevalidateLogSwapBlockedOrder가 기록한다.
    private bool bSwapBlocked = false;

    // 현재 띄워 둔 거래의 들어올 원목 - 어느 가방 슬롯이(swapIncomingSlotIndex) 무슨 종류로 몇 개 넘어가는지.
    // TryFindLogSwapVictimSlot이 고르고 GetLogSwapInfo가 읽는다. 없으면 슬롯 인덱스가 -1이다.
    private TreeType swapIncomingTreeType = TreeType.None;
    private LogState swapIncomingLogState = LogState.Normal;
    private long swapIncomingUnitValue = LogValue.NONE;
    private int swapIncomingCount = 0;
    private int swapIncomingSlotIndex = -1;

    // 교체(Tab)가 상자 슬롯을 비운 직후, 전송 루프가 가장 먼저 넘겨야 하는 가방 슬롯(안내한 그 슬롯)과 그때의 종류.
    // TryTransferOneSlot이 한 번 쓰고 지운다. 전송 루프는 교체와 같은 프레임에 시작되므로 보통 그 자리에서 쓰이고,
    // 루프가 시작되지 못한 채 남은 예약이 한참 뒤의 E 전송 순서를 바꾸지 않도록 유효 시간을 둔다.
    private InventorySlot swapForcedSlot = null;
    private TreeType swapForcedTreeType = TreeType.None;
    private LogState swapForcedLogState = LogState.Normal;
    private float swapForcedUntil = -999f;
    private const float SWAP_FORCED_LIFETIME = 1.0f;

    private float swapValidateTimer = 0f;

    // 직전 프레임에 "던전에서 상자 사정권 안"이었는지. 들어오는 순간(false -> true) 즉시 판정을 돌린다 -
    // 상자 UI와 가방이 이 순간 자동으로 열리므로, 교체 안내도 같은 순간에 떠야 한다. E를 눌러야만
    // 판정이 돌면 유저는 "신호를 받고서야 어느 원목이 교체되는지 표기된다"고 느낀다.
    private bool bSwapRangeActive = false;

    // 교체로 버린 원목을 아직 흘리지 않은 상태. 흘리는 연출과 가방 원목의 출발은 상자가 입을 벌린 순간
    // (SetContainerVisualOpened(true))에 맞춘다 - 마을에서 상자에서 원목을 꺼낼 때와 같은 시점이다.
    // 데이터는 ExecuteLogSwap에서 이미 지웠으므로 여기 남는 것은 연출용 사본뿐이다.
    private bool bSwapDropPending = false;
    private LogSwapSlotInfo pendingSwapDrop = LogSwapSlotInfo.None;
    private float swapDropPendingSince = -999f;

    /// <summary>
    /// 뚜껑 콜백(SetContainerVisualOpened)이 오지 않을 때의 안전망. VComponent.Open()은 비활성 상태면
    /// 아무것도 하지 않고 돌아가므로, 그 경우 pending이 영영 남아 흘리기도 전송도 시작되지 않는다
    /// (데이터는 이미 지워진 뒤라 유저는 슬롯만 잃는다). 뚜껑 연출은 0.15초면 입을 벌리니 이보다 훨씬 긴
    /// 시간이 지나도 소식이 없으면 그냥 진행한다.
    /// </summary>
    private const float SWAP_DROP_PENDING_TIMEOUT = 0.6f;

    /// <summary>
    /// 막힌 기록을 다시 확인하는 주기. 전송 코루틴은 더 옮길 것이 없으면 멈춰버리므로, 그 뒤에
    /// 상황이 바뀌어도 알려줄 사람이 없다. 그래서 기록이 살아 있는 동안만 이 주기로 직접 다시
    /// 따져본다.
    ///
    /// 상자 앞에 선 채로도 가방 사정은 계속 바뀐다. 예를 들어 빈 슬롯에 흑요목을 주우면 "못 넣는
    /// 원목 중 가장 비싼 것"이 참나무에서 흑요목으로 올라가고, 그제서야 상자의 소나무 슬롯이
    /// 버릴 후보가 된다. 다시 따져보지 않으면 그 순간을 영영 놓친다.
    /// </summary>
    private const float SWAP_VALIDATE_INTERVAL = 0.25f;

    /// <summary>교체 직후 다음 제안을 띄우지 않는 시간. 결과를 눈으로 확인할 여유다.</summary>
    private const float SWAP_COOLDOWN = 1.0f;

    /// <summary>
    /// 현재 띄워 둔 제안의 상자 슬롯. 들어올 가방 슬롯(swapIncomingSlotIndex)과 한 쌍이다. 이 쌍이 무효가 되기
    /// 전까지는 이득이 더 큰 거래가 생겨도 바꾸지 않는다.
    /// </summary>
    private int stickyVictimSlotIndex = -1;

    private float swapCooldownUntil = -999f;

    /// <summary>마지막으로 알린 내용. 같은 내용을 거듭 알리지 않기 위한 것이다.</summary>
    private LogSwapSlotInfo lastNotifiedSwapInfo = LogSwapSlotInfo.None;

    /// <summary>
    /// 지금 교체하면 버려질 운반 상자 슬롯과 그 자리에 들어올 원목. 없으면 LogSwapSlotInfo.None.
    ///
    /// UI는 slotIndex로 자기 슬롯 뷰를 찾으면 된다(UI_Storage가 바인딩한 IInventory.inventorySlots와
    /// 같은 인덱스).
    /// </summary>
    public LogSwapSlotInfo GetLogSwapInfo()
    {
        if (!TryFindLogSwapVictimSlot(out int slotIndex)) return LogSwapSlotInfo.None;

        LogItemData logData = (LogItemData)inventorySlots[slotIndex].itemData;

        return new LogSwapSlotInfo
        {
            target = ELogSwapTarget.OffroadContainer,
            slotIndex = slotIndex,
            treeType = logData.treeType,
            logState = logData.logState,
            count = inventorySlots[slotIndex].totalCount,
            unitValue = LogValue.GetUnitValue(logData.treeType, logData.logState),
            incomingTreeType = swapIncomingTreeType,
            incomingLogState = swapIncomingLogState,
            incomingCount = Mathf.Min(swapIncomingCount, maxItemsPerSlot),
            incomingUnitValue = swapIncomingUnitValue,
            incomingSlotIndex = swapIncomingSlotIndex,
        };
    }

    /// <summary>
    /// "상자가 가방의 원목을 하나도 받아주지 못한다"를 기록한다. 띄워 둔 거래(들어올 슬롯·sticky)는 건드리지 않는다 -
    /// 주기 재검증이 같은 상태를 다시 기록할 때마다 제안이 흔들리면 안 된다.
    /// </summary>
    private void SetLogSwapBlocked()
    {
        bSwapBlocked = true;
        swapValidateTimer = 0f;
    }

    /// <summary>기록을 지운다. lastNotifiedSwapInfo는 건드리지 않는다 - 그래야 "사라졌다"는 전이가 알려진다.</summary>
    private void ClearLogSwapRequest()
    {
        bSwapBlocked = false;
        ClearSwapSelection();
        swapValidateTimer = 0f;
    }

    /// <summary>띄워 둔 거래(들어올 가방 슬롯 + 버릴 상자 슬롯)만 지운다. 막힘 기록은 그대로다.</summary>
    private void ClearSwapSelection()
    {
        swapIncomingTreeType = TreeType.None;
        swapIncomingLogState = LogState.Normal;
        swapIncomingUnitValue = LogValue.NONE;
        swapIncomingCount = 0;
        swapIncomingSlotIndex = -1;
        stickyVictimSlotIndex = -1;
    }

    /// <summary>
    /// 이 가방 슬롯이 교체의 "들어올 원목"이 될 수 있는지 - 원목이 들어 있고 지금 옮기는 중이 아니어야 한다.
    /// 개수는 그 종류의 가방 총합이 아니라 <b>그 슬롯 하나</b>의 개수다 - Tab 한 번에 넘어가는 건 슬롯 하나이고,
    /// 상한("들어올 만큼")과 UI의 "×N → 상자" 표기도 실제로 넘어갈 양이어야 한다.
    /// </summary>
    private bool TryGetSwapIncoming(IInventorySlot _slot, out LogItemData _logData, out int _count)
    {
        _logData = null;
        _count = 0;

        if (!(_slot is InventorySlot charSlot) || charSlot.count <= 0) return false;
        if (transferringSlots.Contains(charSlot)) return false;
        if (!(charSlot.itemData is LogItemData logData)) return false;

        _logData = logData;
        _count = charSlot.count;
        return true;
    }

    /// <summary>교체가 상자 슬롯을 비운 뒤 전송 루프가 가장 먼저 넘길 가방 슬롯을 예약한다(ExecuteLogSwap).</summary>
    private void SetSwapForcedSlot(InventorySlot _slot, TreeType _treeType, LogState _logState)
    {
        swapForcedSlot = _slot;
        swapForcedTreeType = _treeType;
        swapForcedLogState = _logState;
        swapForcedUntil = Time.time + SWAP_FORCED_LIFETIME;
    }

    /// <summary>
    /// 예약해 둔 가방 슬롯을 꺼낸다(한 번 꺼내면 지워진다). 그 슬롯에 아직 안내한 종류가 들어 있고 상자가 받아줄 수
    /// 있을 때만 true다 - 아니면 false를 돌려 평소 전송 순서로 넘어가게 한다.
    /// </summary>
    private bool TryTakeSwapForcedSlot(out InventorySlot _slot)
    {
        _slot = swapForcedSlot;
        if (_slot == null) return false;

        swapForcedSlot = null;

        if (Time.time > swapForcedUntil) return false;
        if (_slot.count <= 0 || transferringSlots.Contains(_slot)) return false;
        if (!(_slot.itemData is LogItemData logData)) return false;
        if (logData.treeType != swapForcedTreeType || logData.logState != swapForcedLogState) return false;

        return CanAddItemByData(logData);
    }

    /// <summary>
    /// 가방 → 상자 전송 순서. <b>보석 등급 → 개당 가치 → 많이 쌓인 순</b>. 같으면 false(먼저 만난 슬롯 유지).
    /// 실제 전송 선정(TryTransferOneSlot)이 이 순서로 고르고, 교체는 이득이 같은 거래를 가를 때만 쓴다
    /// (TryFindLogSwapVictimSlot). 보석을 앞세우는 것은 인벤토리 선점(LogPickupOrder)과 같은 이유다.
    /// 가방 → 제재소 보관함 전송(LogContainer.TryTransferOneItem)도 같은 순서를 쓰도록 이 함수를 부른다.
    /// </summary>
    public static bool IsTransferredBefore(LogItemData _a, long _unitA, int _countA, LogItemData _b, long _unitB, int _countB)
    {
        if (_b == null) return true;

        bool gemA = LogValue.IsGemGrade(_a.logState);
        bool gemB = LogValue.IsGemGrade(_b.logState);
        if (gemA != gemB) return gemA;

        if (_unitA != _unitB) return _unitA > _unitB;
        return _countA > _countB;
    }

    /// <summary>
    /// 상자에 아직 못 넣는 원목이 남아있는지 인벤토리를 다시 훑어 막힘 기록을 갱신한다.
    /// 상자에 자리가 생겼으면 기록이 지워지고 안내도 따라 내려간다.
    /// </summary>
    private void RevalidateLogSwapBlockedOrder()
    {
        bool bAnyBlocked = false;

        if (characterInventory != null)
        {
            var charSlots = characterInventory.inventorySlots;
            for (int i = 0; i < characterInventory.currentSlotCnt; i++)
            {
                if (!(charSlots[i] is InventorySlot charSlot) || charSlot.itemData == null || charSlot.count <= 0) continue;
                if (transferringSlots.Contains(charSlot)) continue;
                if (!(charSlot.itemData is LogItemData logSourceData)) continue;

                // 한 종류라도 들어갈 자리가 있으면 상자가 가득 찬 것이 아니다(TryTransferOneSlot과 같은 판정).
                if (CanAddItemByData(logSourceData))
                {
                    ClearLogSwapRequest();
                    return;
                }

                bAnyBlocked = true;
            }
        }

        if (!bAnyBlocked)
        {
            ClearLogSwapRequest();
        }
        else
        {
            SetLogSwapBlocked();
        }
    }

    private void UpdateLogSwapState(float _deltaTime)
    {
        // 상자에 손이 닿지 않거나(멀어짐) 마을이면 넣는 상황 자체가 아니다. 자동 적재 모드에서는 휴식 범위가 사정권이다
        // (자동 적재 2로 전송이 어디서든 돌아도 교체는 휴식 범위 안에서만 - CanSwapWithCharacter).
        bool bInRange = !bInTown && CanSwapWithCharacter() && characterInventory != null;

        if (!bInRange)
        {
            // 마을이나 사정권 밖에서는 매 프레임 여기로 오므로, 지울 것이 있을 때만 쓴다.
            if (bSwapBlocked) ClearLogSwapRequest();
            bSwapRangeActive = false;
        }
        else if (!bSwapRangeActive)
        {
            // 사정권에 들어온 순간 - E를 기다리지 않고 바로 판정한다. 상자 UI와 가방이 이 순간 자동으로
            // 열리므로 교체 안내도 함께 떠야 "무엇이 무엇과 바뀌는지"를 키를 누르기 전에 볼 수 있다.
            bSwapRangeActive = true;
            swapValidateTimer = 0f;
            RevalidateLogSwapBlockedOrder();
        }
        else if (transferCoroutine == null)
        {
            // 사정권 안에 있는 동안은 기록 유무와 관계없이 주기적으로 다시 따진다 - 가방 사정(원목을
            // 더 주움, 인벤토리 교체로 슬롯이 비워짐)은 상자 앞에 서 있어도 계속 바뀐다.
            // 전송 중에는 TryTransferOneSlot이 매 단계 기록을 스스로 갱신하므로 여기서 끼어들지 않는다
            // (비행 중인 물량 때문에 잠깐 거절되는 걸 교체로 오해할 수 있다).
            swapValidateTimer += _deltaTime;
            if (swapValidateTimer >= SWAP_VALIDATE_INTERVAL)
            {
                swapValidateTimer = 0f;
                RevalidateLogSwapBlockedOrder();
            }
        }

        // 뚜껑 콜백이 끝내 오지 않으면 안전망으로 진행한다(SWAP_DROP_PENDING_TIMEOUT 주석 참고).
        if (bSwapDropPending && Time.time - swapDropPendingSince > SWAP_DROP_PENDING_TIMEOUT)
        {
            PlayPendingSwapDrop();
        }

        LogSwapSlotInfo info = GetLogSwapInfo();
        if (LogSwapSlotInfo.IsSame(in info, in lastNotifiedSwapInfo)) return;

        lastNotifiedSwapInfo = info;
        SwapStateChangedEvent?.Invoke();
    }

    /// <summary>상자로 날아오는 중인(아직 착지하지 않은) 원목이 있는지. 캐릭터/NPC 납품 모두 포함한다.</summary>
    private bool HasItemsFlyingIntoContainer()
    {
        for (int i = 0; i < flyingItems.Count; i++)
        {
            if (!flyingItems[i].toCharacter) return true;
        }

        return false;
    }

    /// <summary>
    /// 제안할 거래(들어올 가방 슬롯 + 버릴 상자 슬롯)를 고른다. 슬롯 하나에 대한 규칙(자격·상한·선정)은 LogSwapRule
    /// 한 곳에 있고, 여기서는 가방 슬롯 전부를 따져 이득이 가장 큰 거래를 고른다. 지금 꺼내 옮기는 중인 것
    /// (transferringSlots)은 양쪽 다 건드리지 않는다. 없으면 false.
    ///
    /// 한 번 띄운 거래는 그것이 무효가 될 때까지 유지한다 - 그 가방 슬롯에서 안내한 종류가 사라지거나(전송 중이거나
    /// 다 넘어감) 그 상자 슬롯이 더는 후보가 아니게 되면 그때 전체를 다시 고른다. 가방 슬롯과 그 개수는 매 판정마다
    /// "지금 가방"에서 다시 읽는다 - 묵은 기록으로 비교하면 표시한 슬롯과 실제로 넘어가는 슬롯이 어긋나고, 실행 직전
    /// 대조도 잡지 못한다. 양쪽 슬롯이 10개 이하라 매 판정에 다시 따져도 비용이 없다.
    /// </summary>
    private bool TryFindLogSwapVictimSlot(out int _slotIndex)
    {
        _slotIndex = -1;

        if (!bSwapBlocked) return false;
        if (Time.time < swapCooldownUntil) return false;

        if (characterInventory == null)
        {
            ClearLogSwapRequest();
            return false;
        }

        // 날아오는 원목이 다 착지할 때까지는 제안하지 않는다. 전송 루프는 마지막 슬롯의 발사가 끝나는
        // 순간 종료되고 그때 막힘 기록이 잡히는데, 발사된 원목은 ~1초 더 날아간다. 그 사이 버릴 슬롯을
        // 비우면 날아오던 (싼) 원목이 착지하면서 그 빈 칸을 먼저 차지해, 약속한 가방 슬롯은 자리가 없어
        // 넘어가지 못하고 유저는 버린 슬롯만 잃는다. 착지 뒤에는 주기 재검증이 기록을 그대로 두므로
        // 제안은 최대 1초쯤 늦게 뜰 뿐 사라지지 않는다.
        if (HasItemsFlyingIntoContainer()) return false;

        // 직행 줍기로 캐릭터에게 빨려오는 중이거나 주워서 손에 든 원목도 곧 상자로 날아온다 - 위와 같은 이유로 그동안은
        // 제안하지 않는다. (발사된 뒤로는 flyingItems에 들어가 위 판정이 맡는다. 직행 원목이 없으면 이전과 같다)
        if (HasLiveDirectPickup() || HasUncommittedDirectHand()) return false;

        var charSlots = characterInventory.inventorySlots;
        int charSlotCount = Mathf.Min(characterInventory.currentSlotCnt, charSlots.Count);

        // 막힘 기록은 최대 0.25초(재검증 주기) 묵은 것이다. 그 사이 상자가 그냥 받아줄 수 있는 원목이 가방에 생겼으면
        // (상자에 덜 찬 같은 종류 슬롯이 있는 원목을 주움) 더는 "넣을 수 없는 상황"이 아니다. 가방 슬롯 전부가 들어올
        // 후보라서, 이걸 거르지 않으면 E로 그냥 들어갈 원목을 위해 상자 슬롯을 버리라는 제안이 잠깐 뜰 수 있다.
        for (int i = 0; i < charSlotCount; i++)
        {
            if (!TryGetSwapIncoming(charSlots[i], out LogItemData addableData, out _)) continue;

            if (CanAddItemByData(addableData))
            {
                ClearLogSwapRequest();
                return false;
            }
        }

        // 1. 띄워 둔 거래가 아직 유효하면 그대로 둔다.
        if (swapIncomingSlotIndex >= 0 && swapIncomingSlotIndex < charSlotCount && stickyVictimSlotIndex >= 0
            && TryGetSwapIncoming(charSlots[swapIncomingSlotIndex], out LogItemData stickyData, out int stickyCount)
            && stickyData.treeType == swapIncomingTreeType && stickyData.logState == swapIncomingLogState)
        {
            int kept = LogSwapRule.SelectVictim(inventorySlots, currentSlotCount, swapIncomingUnitValue,
                stickyCount, maxItemsPerSlot, transferringSlots, stickyVictimSlotIndex, out _);

            if (kept == stickyVictimSlotIndex)
            {
                swapIncomingCount = stickyCount;
                _slotIndex = kept;
                return true;
            }
        }

        // 2. 가방 슬롯 전부를 따져 이득이 가장 큰 거래를 고른다. 이득이 같으면 전송 순서(IsTransferredBefore:
        //    보석 등급 → 개당 가치 → 많이 쌓인 순)가 앞선 슬롯, 그것도 같으면 앞쪽 인덱스다. 같은 종류가 여러 슬롯에
        //    나뉘어 있으면 많이 쌓인 슬롯의 이득이 같거나 더 크므로 그쪽이 고른다.
        int bestCharSlotIndex = -1;
        int bestVictimIndex = -1;
        long bestGain = 0;
        LogItemData bestData = null;
        long bestUnitValue = LogValue.NONE;
        int bestCount = 0;

        for (int i = 0; i < charSlotCount; i++)
        {
            if (!TryGetSwapIncoming(charSlots[i], out LogItemData logData, out int count)) continue;

            long unitValue = LogValue.GetUnitValue(logData.treeType, logData.logState);

            int victimIndex = LogSwapRule.SelectVictim(inventorySlots, currentSlotCount, unitValue,
                count, maxItemsPerSlot, transferringSlots, -1, out long victimTotalValue);
            if (victimIndex < 0) continue;

            long gain = LogSwapRule.GetGain(unitValue, count, maxItemsPerSlot, victimTotalValue);

            if (bestCharSlotIndex < 0 || gain > bestGain
                || (gain == bestGain && IsTransferredBefore(logData, unitValue, count, bestData, bestUnitValue, bestCount)))
            {
                bestCharSlotIndex = i;
                bestVictimIndex = victimIndex;
                bestGain = gain;
                bestData = logData;
                bestUnitValue = unitValue;
                bestCount = count;
            }
        }

        if (bestCharSlotIndex < 0)
        {
            ClearSwapSelection();
            return false;
        }

        swapIncomingTreeType = bestData.treeType;
        swapIncomingLogState = bestData.logState;
        swapIncomingUnitValue = bestUnitValue;
        swapIncomingCount = bestCount;
        swapIncomingSlotIndex = bestCharSlotIndex;
        stickyVictimSlotIndex = bestVictimIndex;

        _slotIndex = bestVictimIndex;
        return true;
    }

    /// <summary>
    /// 교체를 실행한다. 고른 상자 슬롯의 <b>데이터는 즉시 사라지고</b>(ContainerUpdatedEvent로 UI도
    /// 곧바로 갱신된다), 흘리는 연출만 뒤따라 재생된다. 연출은 인벤토리 쪽(DropAllItem)과 같은
    /// 구현을 쓰고 시작 위치만 상자로 준다.
    /// </summary>
    /// <returns>실제로 버린 슬롯의 내용. 교체할 것이 없었으면 LogSwapSlotInfo.None.</returns>
    public LogSwapSlotInfo ExecuteLogSwap()
    {
        // 사정권 밖(또는 마을)이면 실행하지 않는다. 아래 전송 시작이 bCanInteract를 보고 조용히 건너뛰는데, 슬롯 삭제는
        // 그 전에 일어나므로 트리거를 벗어나는 프레임에 Tab이 들어오면 상자 슬롯만 사라지고 가방 슬롯은 안 넘어갔다.
        // 요청 삭제는 Update(UpdateLogSwapState)에서 하므로 그 한 프레임은 GetLogSwapInfo가 아직 슬롯을 돌려준다.
        if (bInTown || !CanSwapWithCharacter() || characterInventory == null) return LogSwapSlotInfo.None;

        LogSwapSlotInfo info = GetLogSwapInfo();
        if (!info.bHasSlot) return LogSwapSlotInfo.None;

        // 유저가 본 것과 지금 계산한 것이 다른 거래면 실행하지 않는다(인벤토리 쪽과 같은 이유 - 보장 3).
        if (!LogSwapSlotInfo.IsSameTrade(in info, in lastNotifiedSwapInfo))
        {
            UpdateLogSwapState(0f);
            return LogSwapSlotInfo.None;
        }

        // 안내한 가방 슬롯. 상자 슬롯을 비운 뒤 전송 루프가 이 슬롯을 가장 먼저 넘긴다(TryTransferOneSlot).
        InventorySlot incomingSlot = characterInventory.inventorySlots[info.incomingSlotIndex] as InventorySlot;

        ItemDeleted(inventorySlots[info.slotIndex]);
        ContainerUpdatedEvent?.Invoke();

        swapCooldownUntil = Time.time + SWAP_COOLDOWN;
        ClearLogSwapRequest();
        SetSwapForcedSlot(incomingSlot, info.incomingTreeType, info.incomingLogState);
        UpdateLogSwapState(0f);

        // 가방 원목의 출발은 E로 그냥 넣을 때와 똑같이 지금 당장이다 - 던전의 E 전송은 뚜껑을 기다리지 않고
        // 시작하고, 뚜껑은 그 사이에 열린다(UpdateContainerState). 교체도 "상자 슬롯 하나가 빠지고 가방 슬롯
        // 하나가 들어오는" 것 말고는 그 흐름과 같아야 한다. E를 다시 누르라고 요구하지 않는다.
        // TransferAllItemsRoutine은 키를 뗀 상태면 한 슬롯 뒤 스스로 멈추므로 정확히 그 슬롯 하나만 넘어간다
        // (TryTransferOneSlot이 위에서 예약한 가방 슬롯 = 안내한 그 슬롯을 가장 먼저 고른다). E를 누른 채였다면
        // 그건 E의 동작이라 평소처럼 이어진다.
        if (CanTransferWithCharacter() && transferCoroutine == null && HasAnyItemToTransfer())
        {
            // 전송 루프의 첫 대기(transferInterval, E 연타 완충용)는 여기선 뜻이 없으므로 직전 전송 시각을 밀어
            // 첫 스텝이 즉시 나가게 한다 - 안 하면 E로 상자를 채우다 막힌 직후 Tab을 눌렀을 때 가방 쪽이
            // 최대 0.5초 멈춘 것처럼 보인다.
            lastTransferTime = -transferInterval;
            transferCoroutine = StartCoroutine(TransferAllItemsRoutine());
        }

        // 버린 원목을 흘리는 연출만 상자가 입을 벌린 순간에 맞춘다 - 마을에서 상자에서 원목을 꺼낼 때
        // (InteractionKeyPressed의 bInTown 분기)와 같은 시점이다. 이미 열려 있으면 바로, 아니면 뚜껑 연출이
        // SetContainerVisualOpened(true)를 부를 때 PlayPendingSwapDrop이 이어받는다.
        pendingSwapDrop = info;
        bSwapDropPending = true;
        swapDropPendingSince = Time.time;
        OpenContainerImmediately();

        if (bContainerVisualOpened)
        {
            PlayPendingSwapDrop();
        }

        return info;
    }

    /// <summary>
    /// 상자가 입을 벌린 순간에 교체로 버린 원목을 흘린다. 흘리기<b>만</b> 담당한다 - 가방 원목의 전송은
    /// ExecuteLogSwap이 Tab 프레임에 이미 시작했다(E로 그냥 넣을 때와 같은 흐름).
    /// </summary>
    private void PlayPendingSwapDrop()
    {
        if (!bSwapDropPending) return;
        bSwapDropPending = false;

        if (characterInventoryManager != null)
        {
            characterInventoryManager.PlayLogDropVisuals(pendingSwapDrop.treeType, pendingSwapDrop.logState,
                pendingSwapDrop.count, transform.position + new Vector3(0f, 0.2f, 0f), _bFlyingSortingLayer: true);
        }
    }

    public void SetCanReach(bool _bCanReach)
    {
        bCanReach = _bCanReach;
        UpdateInteractState();
    }

    private void UpdateContainerState(float _deltaTime)
    {
        // 원격 운반 서비스가 있는 마을에서 출발 연출이 시작되면(상자가 차로 점프·이동) 뚜껑을 그대로 둔다. 출발 직전까지
        // 원격 운반으로 열려 있던 뚜껑이 연출 도중 닫히거나 새로 열리면, 그 크기·회전 연출이 점프하는 상자에 그대로 걸린다
        // (RequestRemoteTransfer 주석 참고). 다음 도착 때 ResetObject가 상자 상태를 초기화한다. 특성이 없으면 이전과 같다.
        if (bRemoteLogTransport && bInTown && bRemoteDeparting)
            return;

        // 데이터만 먼저 커밋되고 아직 날아오는 중인 원목(committedFlyingItems)도 착지 전까지는 전송 중으로 본다.
        // 빼면 착지 연출이 끝나기 전에 닫힘 타이머가 돌기 시작한다.
        // 원격 운반 서비스로 원목을 내보내는 동안도 열어 둔다(원목이 이 상자에서 출발한다).
        bool _isTransferring = (transferCoroutine != null) || (flyingItems.Count > 0) || (committedFlyingItems.Count > 0) ||
            (remoteTransferCoroutine != null);

        if (_isTransferring)
        {
            closeTimer = -1f;

            if (!bContainerOpen)
            {
                bContainerOpen = true;
                ContainerOpenedEvent?.Invoke();
            }
        }
        else
        {
            if (bContainerOpen)
            {
                if (closeTimer < 0f)
                {
                    closeTimer = 2f;
                }
                else
                {
                    closeTimer -= _deltaTime;
                    if (closeTimer <= 0f)
                    {
                        bContainerOpen = false;
                        closeTimer = -1f;
                        ContainerClosedEvent?.Invoke();
                    }
                }
            }
        }
    }

    private void OpenContainerImmediately()
    {
        closeTimer = -1f;
        if (!bContainerOpen)
        {
            bContainerOpen = true;
            ContainerOpenedEvent?.Invoke();
        }
    }

    /// <summary>
    /// 운반 상자 -> 캐릭터 방향으로 다음에 넘길 슬롯을 고른다. 기준은 개당 가치(LogValue.GetUnitValue = 수종 + 등급)
    /// 높은 슬롯부터, 같으면 많이 쌓인 슬롯부터. 인벤토리 -> 운반 상자 방향(TryTransferOneSlot의 던전 분기)은 여기에
    /// 보석 우선을 앞세우지만(IsTransferredBefore - 교체 안내와 전송을 맞추기 위해), 마을에서 상자를 비우는 순서는
    /// 교체와 무관해 그대로 둔다. 전송 중인 슬롯·원목이 아닌 슬롯·가방에 넣을 수 없는 슬롯은 제외한다.
    ///
    /// 선별 중에는 CanAddToCharacterInventory의 "가방 가득 참/습득 불가" UI 이벤트를 발행하지 않는다.
    /// 거절당한 슬롯 중 가장 비싼 것을 _blockedData로 돌려주므로, 호출자는 넘길 슬롯이 하나도 없을 때만
    /// 그 데이터로 CanAddToCharacterInventory(_blockedData)를 한 번 더 불러 경고를 띄우면 된다.
    /// </summary>
    private InventorySlot FindBestSlotToCharacter(out LogItemData _blockedData)
    {
        InventorySlot bestSlot = null;
        long bestUnitValue = LogValue.NONE;
        int bestCount = 0;

        _blockedData = null;
        long blockedUnitValue = LogValue.NONE;

        for (int i = 0; i < currentSlotCount; i++)
        {
            InventorySlot slot = inventorySlots[i];
            if (slot.itemData == null || slot.count <= 0) continue;
            if (transferringSlots.Contains(slot)) continue;
            if (!(slot.itemData is LogItemData logSourceData)) continue;

            long unitValue = LogValue.GetUnitValue(logSourceData.treeType, logSourceData.logState);

            if (!CanAddToCharacterInventory(logSourceData, false))
            {
                if (unitValue > blockedUnitValue)
                {
                    blockedUnitValue = unitValue;
                    _blockedData = logSourceData;
                }
                continue;
            }

            if (unitValue > bestUnitValue || (unitValue == bestUnitValue && slot.count > bestCount))
            {
                bestSlot = slot;
                bestUnitValue = unitValue;
                bestCount = slot.count;
            }
        }

        return bestSlot;
    }

    private bool HasAnyItemToTransfer()
    {
        // TryTransferOneSlot과 같은 순서: 직행 줍기로 손에 든 원목이 먼저다.
        if (HasDirectHandSlotToSend()) return true;

        if (!CanTransferWithCharacter() || characterInventory == null) return false;

        if (bInTown)
        {
            // TryTransferOneSlot의 마을 분기와 같은 선별을 거쳐, 넘길 슬롯이 있을 때만 true.
            // 예전엔 슬롯 순서대로 훑으며 거절된 슬롯마다 경고 UI를 쏴서, 넘길 수 있는 슬롯이 뒤에 있어도
            // 키를 누르는 순간 "습득 불가"가 떴다. 이제 하나도 못 넘길 때만 가장 비싼 거절 슬롯 기준으로 한 번 띄운다.
            InventorySlot bestSlot = FindBestSlotToCharacter(out LogItemData blockedData);
            if (bestSlot != null)
            {
                return true;
            }

            if (blockedData != null)
            {
                CanAddToCharacterInventory(blockedData);
            }
        }
        else
        {
            var _charSlots = characterInventory.inventorySlots;
            for (int _i = 0; _i < characterInventory.currentSlotCnt; _i++)
            {
                if (_charSlots[_i] is InventorySlot _charSlot && _charSlot.itemData != null && _charSlot.count > 0)
                {
                    if (transferringSlots.Contains(_charSlot)) continue;
                    if (!(_charSlot.itemData is LogItemData _logSourceData)) continue;

                    if (CanAddItemByData(_logSourceData))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    public void SetContainerVisualOpened(bool _boolean)
    {
        bContainerVisualOpened = _boolean;

        // 교체로 버린 원목은 상자가 입을 벌린 이 순간에 흘린다(마을 인출과 같은 시점). 던전/마을과 무관하다.
        if (bContainerVisualOpened && bSwapDropPending)
        {
            PlayPendingSwapDrop();
        }

        // flyingItems(운반 NPC 인출 등)만으로도 bContainerOpen -> ContainerOpenedEvent -> 뚜껑 열림
        // 연출 -> 이 메서드까지 이어질 수 있다. bPlayerOpenRequested(이번 열림이 플레이어의 상호작용
        // 키 입력으로 시작됐는지)를 확인하지 않으면, 캐릭터가 우연히 근처에 서 있기만 해도 NPC 활동으로
        // 열린 뚜껑에 반응해 캐릭터 전송이 자동으로 시작되어 버린다(운반 NPC가 가져가려던 로그를
        // 가로채는 문제). bIsInteracting(키를 누르고 있는 동안만 true) 대신 이 플래그를 쓰는 이유는,
        // 연출이 끝나기 전에 키를 놓아도(짧게 탭만 해도) 정상적으로 전송이 시작되어야 하기 때문이다.
        if (bInTown && bContainerVisualOpened && bPlayerOpenRequested && transferCoroutine == null)
        {
            bPlayerOpenRequested = false;

            if (HasAnyItemToTransfer())
            {
                transferCoroutine = StartCoroutine(TransferAllItemsRoutine());
            }
        }

        // 원격 운반 서비스도 위 꺼내기와 같은 자리, 같은 조건(이번 열림을 원격 운반이 요청함)에서 시작한다.
        if (bInTown && bContainerVisualOpened && bRemoteOpenRequested && remoteTransferCoroutine == null)
        {
            bRemoteOpenRequested = false;
            remoteTransferCoroutine = StartCoroutine(RemoteTransferRoutine());
        }
    }

    public void ItemTransferSpeedUP(float _amount)
    {
        itemTransferSpeedMul = itemTransferSpeedAccum.Add(itemTransferSpeedMul, _amount);
    }

    public void ColliderRangeIncrease(float _amount)
    {
        float previousMul = colliderRangeMul;
        colliderRangeMul = colliderRangeAccum.Add(colliderRangeMul, _amount);
        
        if (col == null || previousMul <= 0f) return;

        float scaleRatio = colliderRangeMul / previousMul;

        if (col is BoxCollider2D box)
        {
            box.size *= scaleRatio;
        }
        else if (col is CircleCollider2D circle)
        {
            circle.radius *= scaleRatio;
        }
        else if (col is CapsuleCollider2D capsule)
        {
            capsule.size *= scaleRatio;
        }
    }

    // ── 운반 상자 특성(자동 적재 / 원격 운반 서비스 / 원목 보험 증서) ─────────────────────
    //
    // 셋 다 특성(SkillCommand)으로만 켜지고, 특성이 없으면 이 아래 코드는 아무 일도 하지 않는다.

    // ── 자동 적재 ──
    //
    // 특성을 찍으면 던전에서 상자와의 E 상호작용이 사라지고(IsInteractionDisabled), 휴식 범위가 상자 사정권을 대신한다.
    // 휴식 범위에 들어오면 상자 슬롯 UI와 가방이 열리고(AutoLoadAreaStateChangedEvent), 상호작용 키를 누르고 있는 것처럼
    // 가방 -> 상자 전송이 계속 돈다. 전송 자체(순서·비행·착지 커밋·교체 막힘 기록)는 E 전송과 같은
    // TransferAllItemsRoutine을 그대로 쓴다. 교체는 수동 그대로다 - 휴식 범위 안에서 교체 키로 일어난다.
    //
    // 자동 적재 2는 전송 범위만 던전 전체로 넓힌다(bAutoLoadAnywhere). 가방 -> 상자 전송은 어디서든 돌고, 상자 슬롯 UI·가방
    // 자동 열림과 교체는 그대로 휴식 범위 안에서만이다(IsInAutoLoadRestArea). 상자에 자리가 없으면 원목은 가방에 남는다.

    private bool bAutoLoadInRestArea = false;
    private bool bAutoLoadAnywhere = false;
    private float autoLoadCheckTimer = 0f;
    // 이번 던전 방문에서 자동 적재를 시작해도 되는지. 스폰 지점이 휴식 범위 한가운데라, 이게 없으면 입장 연출 도중
    // (조작 불가)에 상자 UI와 가방이 열린다. 캐릭터가 처음 움직일 수 있게 된 순간 켜지고, 맵이 바뀔 때(SetInTown) 꺼진다.
    // 한 번 켜지면 그 뒤 넉백 등으로 이동이 잠깐 잠겨도 유지된다(UI가 깜빡이지 않게).
    private bool bAutoLoadStarted = false;
    // 마지막으로 알린 휴식 범위(=자동 적재 사정권) 안 여부.
    private bool bAutoLoadAreaActive = false;

    // 상자가 가득 차 넣을 것이 없을 때 매 프레임 가방을 다시 훑지 않도록 재시작 판정을 이 간격으로만 한다.
    private const float AUTO_LOAD_CHECK_INTERVAL = 0.2f;

    /// <summary>휴식 범위(자동 적재 사정권)에 들어왔을 때(true) / 나갔을 때(false). 상자 슬롯 UI와 가방을 열고 닫는 데 쓴다.</summary>
    public event Action<bool> AutoLoadAreaStateChangedEvent;

    /// <summary>
    /// 자동 적재 모드(던전 + 자동 적재 특성)라 상자와의 E 상호작용이 없는지. 이때는 차량·모루의 E 대상 경합에서도 빠진다
    /// (OffroadVehicleObj.CalcDistForCanReach).
    /// 휴식 특성이 아직 없어 휴식 범위가 없으면 자동 적재가 돌 수 없으므로 E 상호작용을 그대로 둔다(상자를 못 쓰게 되지 않게).
    /// 자동 적재 2도 같다 - 휴식 범위가 없으면 상자 UI·교체를 열 곳이 없으므로 E 사정권을 남겨 둔다(전송은 그래도 어디서든 돈다).
    /// </summary>
    public bool IsInteractionDisabled => (bAutoLoadInRestArea || bAutoLoadAnywhere) && !bInTown && IsRestAreaOpened();

    // 휴식 범위가 열려 있는지. StaminaRecoverCircle의 개방 게이트와 같은 판정이다(staminaRecoverAmount는 특성으로만 0보다 커진다).
    private bool IsRestAreaOpened()
    {
        return character != null && character.statComponent != null && character.statComponent.staminaRecoverAmount > 0f;
    }

    // ── 슬롯 UI 거리 투명도 ──
    //
    // 휴식 특성을 찍으면 던전에서 상자 슬롯 UI가 휴식 범위 어디서든 열려(자동 적재) 칸이 많을수록 반대쪽 나무를 가린다.
    // 상자 사정권 안에서는 선명하게 보여 주고, 사정권을 벗어나면 나무를 가리지 않도록 빠르게 흐리게 한다.
    // 마을이거나 휴식 특성이 없으면 항상 1이라 기존 표시와 같다.

    [Header("Slot UI Distance Fade")]
    [Tooltip("상자 사정권 가장자리에서 최저 알파에 도달하는 거리. 휴식 범위 타원의 반지름을 1로 본다.")]
    [SerializeField, Min(0.01f)] private float popupFadeDistance = 0.5f;
    [Tooltip("거리 페이드가 끝났을 때의 슬롯 UI 알파.")]
    [SerializeField, Range(0f, 1f)] private float popupMinAlpha = 0.5f;

    // 지금 상자가 놓인 차량의 휴식 범위. 차량이 상자를 제자리에 놓을 때(OffroadVehicleObj.ResetObject) 알려 준다.
    private StaminaRecoverCircle restAreaCircle;

    public void SetRestAreaCircle(StaminaRecoverCircle _restAreaCircle)
    {
        restAreaCircle = _restAreaCircle;
    }

    /// <summary>
    /// 상자 슬롯 UI에 곱할 알파. 상자 사정권 안에서는 1이고, 가장자리에서 멀어질수록 최저 알파에 가까워진다.
    /// </summary>
    public float PopupAlpha
    {
        get
        {
            if (bInTown || restAreaCircle == null || !IsRestAreaOpened()) return 1f;

            if (popupFadeDistance <= 0f) return 1f;

            float fadeProgress = Mathf.Clamp01(GetBoxRangeNormalizedDistance() / popupFadeDistance);
            float remaining = 1f - fadeProgress;

            // 3차 곡선이라 사정권을 벗어나는 초반에 알파가 가장 빠르게 내려간다.
            return Mathf.Lerp(popupMinAlpha, 1f, remaining * remaining * remaining);
        }
    }

    // 캐릭터와 상자 사정권 가장자리 사이의 거리를 휴식 범위 타원 크기로 나눈 값. 겹치면 0이다.
    private float GetBoxRangeNormalizedDistance()
    {
        CircleCollider2D characterCircle = character.col;
        if (col == null || characterCircle == null) return float.MaxValue;

        float radiusX = restAreaCircle.radiusX;
        float radiusY = restAreaCircle.radiusY;
        if (radiusX <= 0f || radiusY <= 0f) return float.MaxValue;

        Vector2 gap;
        if (col is CircleCollider2D boxCircle)
        {
            // 입장 직후에는 슬롯이 상호작용 콜라이더보다 먼저 켜진다. 원의 설정값으로 거리를 구해 그 전후에 같은 알파를 적용한다.
            Vector2 boxCenter = boxCircle.transform.TransformPoint(boxCircle.offset);
            Vector2 characterCenter = characterCircle.transform.TransformPoint(characterCircle.offset);
            Vector2 centerDelta = characterCenter - boxCenter;
            float centerDistance = centerDelta.magnitude;
            float edgeDistance = centerDistance - (GetWorldCircleRadius(boxCircle) + GetWorldCircleRadius(characterCircle));
            if (edgeDistance <= 0f) return 0f;

            gap = centerDelta * (edgeDistance / centerDistance);
        }
        else
        {
            if (!col.enabled || !col.gameObject.activeInHierarchy) return float.MaxValue;

            ColliderDistance2D distance = col.Distance(characterCircle);
            if (!distance.isValid) return float.MaxValue;
            if (distance.isOverlapped || distance.distance <= 0f) return 0f;

            gap = distance.pointB - distance.pointA;
        }

        float x = gap.x / radiusX;
        float y = gap.y / radiusY;
        return Mathf.Sqrt((x * x) + (y * y));
    }

    private static float GetWorldCircleRadius(CircleCollider2D _circle)
    {
        Vector3 scale = _circle.transform.lossyScale;
        return _circle.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
    }

    public void SetAutoLoadInRestArea(bool _bActive)
    {
        bAutoLoadInRestArea = _bActive;
        UpdateInteractState();
    }

    public void SetAutoLoadAnywhere(bool _bActive)
    {
        bAutoLoadAnywhere = _bActive;
        UpdateInteractState();
    }

    /// <summary>
    /// 자동 적재 특성(1 또는 2)이 있고 원목을 다룰 수 있는 상태(던전, 입장 연출 뒤, 사망·귀환 중 아님)인지. 범위는 보지 않는다.
    /// </summary>
    private bool CanAutoLoadNow()
    {
        if (!(bAutoLoadInRestArea || bAutoLoadAnywhere) || bInTown || !bCollisionEnabled || !bAutoLoadStarted) return false;

        // 귀환 경고창이 떠 있는 동안은 던전 전체와 함께 상자로 날아가던 원목도 멈춰 있다(PauseAllFlyingItems).
        // 그동안 새로 쏘면 캐릭터 옆 공중에 멈춘 채 쌓이므로 자동 적재도 쉰다. 취소하거나 귀환을 확정하면 풀린다.
        if (bFlyingPaused) return false;
        if (character == null || character.bDead || !character.CanAcquireItems) return false;

        return true;
    }

    /// <summary>
    /// 자동 적재 중 휴식 범위 안인지. 상자 슬롯 UI·가방을 열고(AutoLoadAreaStateChangedEvent) 교체를 허락하는 범위다 -
    /// 자동 적재 2도 이 범위는 넓히지 않는다. 휴식 범위 판정은 휴식 특성이 열려 있을 때만 켜진다(StaminaRecoverCircle).
    /// </summary>
    private bool IsInAutoLoadRestArea()
    {
        return CanAutoLoadNow() && character.pHealthComponent != null && character.pHealthComponent.IsInRestArea;
    }

    /// <summary>
    /// 지금 자동 적재(가방 -> 상자 전송)가 동작해야 하는지. 자동 적재는 휴식 범위 안에서만, 자동 적재 2는 던전 어디서든이다.
    /// </summary>
    private bool IsAutoLoading()
    {
        if (!CanAutoLoadNow()) return false;
        if (bAutoLoadAnywhere) return true;

        return character.pHealthComponent != null && character.pHealthComponent.IsInRestArea;
    }

    /// <summary>
    /// 자동 적재 2로 휴식 범위와 상자 사정권 밖에서 보내고 있고, 상자가 화면 밖에 있는지. 상자 바로 옆인데 E 대상이 차량으로
    /// 잡혀 사정권이 꺼진 경우(휴식 범위가 없을 때)도 있으므로 거리가 아니라 상자가 화면에 보이는지로 가른다.
    /// 자동 적재 2가 없거나 휴식 범위 안이면 항상 false라 자동 적재 1·E 전송의 연출은 바뀌지 않는다.
    /// </summary>
    private bool IsFarAutoLoading()
    {
        if (!bAutoLoadAnywhere || bCanInteract || IsInAutoLoadRestArea() || !IsAutoLoading()) return false;

        return IsContainerOffScreen();
    }

    /// <summary>상자가 화면 밖에 있는지(IsFarAutoLoading의 화면 판정).</summary>
    private bool IsContainerOffScreen()
    {
        if (cachedViewCamera == null || !cachedViewCamera.isActiveAndEnabled) cachedViewCamera = Camera.main;
        if (cachedViewCamera == null) return false;

        Vector3 viewport = cachedViewCamera.WorldToViewportPoint(transform.position);
        return viewport.x < 0f || viewport.x > 1f || viewport.y < 0f || viewport.y > 1f;
    }
    private Camera cachedViewCamera;

    /// <summary>가방과 상자 사이에 전송을 할 수 있는지. 상자 사정권이거나 자동 적재 중이면 된다.</summary>
    private bool CanTransferWithCharacter()
    {
        // 쓰러진 순간부터는 E 전송도 멈춘다(자동 적재는 CanAutoLoadNow가 이미 막음). 안 막으면 사망 신호가 오는 0.5초 동안
        // E를 누른 채였던 전송이 이어져 유실될 원목이 상자로 넘어갔다. 이미 날아가는 슬롯은 그대로 착지한다.
        if (character != null && character.bDead) return false;
        return bCanInteract || IsAutoLoading();
    }

    /// <summary>
    /// 상자 교체를 제안·실행할 수 있는 범위인지. 상자 사정권이거나 자동 적재의 휴식 범위 안이다.
    /// 자동 적재 2로 전송이 던전 어디서든 돌아도 교체는 휴식 범위 안에서만 한다. 자동 적재 2가 없으면 CanTransferWithCharacter와 같다.
    /// </summary>
    private bool CanSwapWithCharacter()
    {
        return bCanInteract || IsInAutoLoadRestArea();
    }

    private void SetAutoLoadAreaActive(bool _bActive)
    {
        if (bAutoLoadAreaActive == _bActive) return;

        bAutoLoadAreaActive = _bActive;
        AutoLoadAreaStateChangedEvent?.Invoke(_bActive);
    }

    private void UpdateAutoLoad(float _deltaTime)
    {
        // 던전에 들어와 캐릭터가 차에서 내려 처음 움직일 수 있게 된 뒤부터 자동 적재를 연다(입장 연출 중에는 열지 않는다).
        if (!bAutoLoadStarted && (bAutoLoadInRestArea || bAutoLoadAnywhere) && !bInTown && inputManager != null && !inputManager.IsMovePaused &&
            character != null && character.gameObject.activeInHierarchy && !character.bRide)
        {
            bAutoLoadStarted = true;
        }

        // 상자 UI·가방은 휴식 범위에서만 연다(자동 적재 2로 전송이 어디서든 돌아도 같다).
        SetAutoLoadAreaActive(IsInAutoLoadRestArea());

        // 직행 줍기로 손에 든 원목이 남아 있으면 자동 적재가 꺼진 뒤(쓰러짐·귀환 확정)에도 그것을 마저 보내도록 전송을 다시 건다.
        if (transferCoroutine != null || !(IsAutoLoading() || HasDirectHandSlotToSend()))
        {
            autoLoadCheckTimer = 0f;
            return;
        }

        autoLoadCheckTimer -= _deltaTime;
        if (autoLoadCheckTimer > 0f) return;
        autoLoadCheckTimer = AUTO_LOAD_CHECK_INTERVAL;

        if (HasAnyItemToTransfer())
        {
            transferCoroutine = StartCoroutine(TransferAllItemsRoutine());
        }
    }

    // ── 자동 적재 2: 가방을 거치지 않는 직행 줍기 ──
    //
    // 자동 적재는 바닥 -> 가방 -> 상자로만 흐른다. 가방의 모든 칸이 상자가 더 받지 못하는 원목으로 차면 그 통로가 막혀,
    // 상자에 자리가 있는 원목도 줍지 못한다(상자의 황금 칸은 덜 찼는데 가방은 일반 원목으로 가득 찬 경우). 손해인 교체는
    // 제안되지 않고 가방의 원목은 상자에 갈 곳이 없어, 유저가 풀 방법이 없다.
    //
    // 그때만 가방이 거절한 원목을 대신 받아 준다(TryReserveDirectPickup - InventoryManager.CanAcquired의 거절 갈래에서 묻는다).
    // 원목은 평소와 똑같이 캐릭터에게 빨려오고, 닿는 순간 가방 칸 대신 "손에 든 칸"(directHandSlots)에 담긴다
    // (TryHoldDirectPickup - UnitSystem.ItemAcquired가 부른다). 손에 든 칸은 가방 칸과 같은 전송 루틴이 비운다
    // (TryTransferOneSlot -> TransferOneSlotVisualRoutine) - 그래서 발사 간격·묶음·효과음·비행이 가방 -> 상자 전송과 같다.
    // 가방 UI에는 보이지 않고, 상자 자리를 약속받고 주운 것이라 캐릭터가 쓰러지거나 귀환이 확정돼도 유실되지 않고 끝까지 간다.
    //
    // 조건이 "가방에 상자로 넘길 수 있는 칸이 하나도 없다"라서, 가방이 차례로 비워지는 평소 흐름에서는 열리지 않는다
    // (전송 간격·가방 칸 수가 뜻을 잃지 않는다). 자동 적재 2(bAutoLoadAnywhere)가 있을 때만 연다 - 특성이 없거나
    // 자동 적재 1만 있으면 아무 일도 하지 않는다.

    // 직행 줍기를 약속받고 캐릭터에게 빨려오는 중인 원목. 이 원목들의 자리는 상자 여유 계산에서 미리 뺀다
    // (CanAddItemByDataWithDirectPickups) - 안 빼면 68자리에 100개가 달려들고, 가방 전송이 같은 자리를 또 약속받는다.
    private readonly List<LogItem> directPickups = new List<LogItem>(32);

    // 직행 줍기로 주워 상자로 쏘기를 기다리는 원목(종류마다 한 칸, 개수 제한 없음). 가방 칸이 아니며 빈 칸은 다시 쓴다.
    // 이 원목들의 자리도 상자 여유 계산에서 미리 뺀다.
    private readonly List<InventorySlot> directHandSlots = new List<InventorySlot>(4);

    // 손에 든 원목의 데이터를 이미 상자에 넣었는지(결과창 직전 - CommitDirectHandNow). 그 뒤로 손에 남은 것은 연출분이다.
    private bool bDirectHandCommitted = false;

    // 자동 적재가 꺼진 뒤(쓰러짐·귀환 확정)에 손에 든 원목을 쏜 적이 있는지. 그 원목은 결과창이 뜰 때 아직 날고 있을 수 있다.
    private bool bDirectHandSentAfterRunEnd = false;

    // 감지 틱 묶음(LogAcquireBatch) 하나가 도는 동안은 가방·상자 슬롯과 전송 상태가 바뀌지 않으므로, 가방이 막혔는지는
    // 묶음마다 한 번만 따진다. 흡입 반경이 화면 전체면 한 틱에 거절된 원목 수백 개가 차례로 묻는다.
    private int directGateBatchId = -1;
    private bool bDirectGateOpen = false;

    // 이 묶음에서 "상자에 자리 없음"으로 답한 종류(LogKind 인덱스 -> 묶음 번호). 묶음 안에서 상자 여유는 예약이 늘어
    // 줄기만 하므로, 한 번 거절한 종류는 그 묶음이 끝날 때까지 다시 계산하지 않는다.
    private readonly int[] directRefusedBatchId = new int[LogKind.COUNT];

    // CanAddItemByData에 종류를 넘기기 위한 재사용 버퍼.
    private readonly LogItemData directPickupProbe = new LogItemData();

    // CanAddItemByDataWithDirectPickups의 재사용 버퍼(LogKind 인덱스 기준).
    private readonly int[] pendingDepositByKind = new int[LogKind.COUNT];
    private readonly int[] slotSpaceByKind = new int[LogKind.COUNT];

    /// <summary>
    /// 가방이 받지 못한 이 원목을 가방을 거치지 않고 상자로 받아 줄 수 있는지. true면 자리를 예약하고, 원목이 캐릭터에
    /// 닿을 때 TryHoldDirectPickup이 손에 든 칸에 담아 상자로 보낸다.
    /// </summary>
    private bool TryReserveDirectPickup(LogItem _item)
    {
        if (_item == null || _item.itemType != ItemType.Log) return false;
        // 자동 적재 2(던전 어디서든)에서만 연다. 자동 적재 1만 있으면 휴식 범위 안에서도 열지 않는다.
        if (bInTown || characterInventory == null || !bAutoLoadAnywhere || !IsAutoLoading()) return false;

        int kind = LogKind.Index(_item.treeType, _item.logState);
        if (kind < 0) return false;

        bool bInBatch = LogAcquireBatch.IsActive;
        int batchId = LogAcquireBatch.Id;

        if (!bInBatch || directGateBatchId != batchId)
        {
            directGateBatchId = bInBatch ? batchId : -1;
            bDirectGateOpen = IsCharacterInventoryJammed();
        }

        if (!bDirectGateOpen) return false;
        if (bInBatch && directRefusedBatchId[kind] == batchId) return false;

        directPickupProbe.itemType = ItemType.Log;
        directPickupProbe.treeType = _item.treeType;
        directPickupProbe.logState = _item.logState;

        if (!CanAddItemByData(directPickupProbe))
        {
            if (bInBatch) directRefusedBatchId[kind] = batchId;
            return false;
        }

        directPickups.Add(_item);
        return true;
    }

    /// <summary>
    /// 가방이 상자로 가는 통로를 막고 있는지 - 빈 칸이 없고, 옮기는 중인 칸도 없고, 든 원목 중 상자가 받아 줄 것이 하나도 없다.
    /// 하나라도 넘어갈 수 있으면 그 칸이 곧 비워져 평소 줍기가 이어지므로 막힌 것이 아니다.
    /// 옮기는 중인지는 가방 칸만 본다 - 손에 든 칸(직행 원목)을 보내는 중인 것은 가방이 풀리는 것이 아니다.
    /// </summary>
    private bool IsCharacterInventoryJammed()
    {
        var charSlots = characterInventory.inventorySlots;
        int slotCount = characterInventory.currentSlotCnt;
        if (slotCount <= 0) return false;

        for (int i = 0; i < slotCount; i++)
        {
            if (!(charSlots[i] is InventorySlot charSlot)) return false;
            if (charSlot.itemData == null || charSlot.count <= 0) return false;
            if (transferringSlots.Contains(charSlot)) return false;

            // 원목이 아닌 것은 상자로 넘어가지 않는다 - 계속 칸을 차지한다.
            if (!(charSlot.itemData is LogItemData logData)) continue;

            if (CanAddItemByData(logData)) return false;
        }

        return true;
    }

    /// <summary>
    /// 캐릭터에 닿은 이 원목이 직행 줍기로 약속받은 것이면 가방에 넣지 않고 손에 든 칸에 담는다. 아니면 false(평소 줍기).
    /// 담긴 원목은 가방 -> 상자 전송 루틴이 같은 간격으로 하나씩 쏜다. 줍는 순간의 소리·튕김·번쩍임은 부른 쪽이 평소대로 낸다.
    /// </summary>
    public bool TryHoldDirectPickup(LogItem _item)
    {
        if (directPickups.Count == 0 || _item == null) return false;

        int index = -1;
        for (int i = 0; i < directPickups.Count; i++)
        {
            if (ReferenceEquals(directPickups[i], _item))
            {
                index = i;
                break;
            }
        }

        if (index < 0) return false;

        // 예약을 먼저 푼다 - 아래 여유 판정에서 이 원목 자신의 몫이 빠져야 한다.
        directPickups.RemoveAt(index);

        directPickupProbe.itemType = ItemType.Log;
        directPickupProbe.treeType = _item.treeType;
        directPickupProbe.logState = _item.logState;

        // 예약해 둔 자리는 여유 계산에서 빠져 있었으므로 여기서 막히는 일은 없어야 한다. 그래도 막히면 평소 줍기로 돌려보낸다.
        if (!bDirectHandCommitted && !CanAddItemByData(directPickupProbe)) return false;

        InventorySlot handSlot = null;
        for (int i = 0; i < directHandSlots.Count; i++)
        {
            if (directHandSlots[i].itemData is LogItemData heldData && heldData.treeType == _item.treeType && heldData.logState == _item.logState)
            {
                handSlot = directHandSlots[i];
                break;
            }
        }

        if (handSlot == null)
        {
            // 비어 있고 전송 루틴도 끝난 칸을 다시 쓴다(끝나는 중인 루틴이 붙든 칸에 다른 종류를 넣지 않는다).
            for (int i = 0; i < directHandSlots.Count; i++)
            {
                if (directHandSlots[i].itemData == null && !transferringSlots.Contains(directHandSlots[i]))
                {
                    handSlot = directHandSlots[i];
                    break;
                }
            }

            if (handSlot == null)
            {
                handSlot = new InventorySlot();
                directHandSlots.Add(handSlot);
            }

            LogItemData newData = new LogItemData();
            newData.CopyFrom(_item);
            handSlot.Setup(newData, 0);
        }

        handSlot.AddCountByState(_item.logState, _item.treeType);

        // 결과창 직전 확정(CommitDirectHandNow)이 지난 뒤에 닿은 원목은 데이터를 바로 넣고 연출만 줄에 세운다.
        if (bDirectHandCommitted)
        {
            CommitDirectHandLog(handSlot.itemData as LogItemData);
        }

        return true;
    }

    private bool IsDirectHandSlot(InventorySlot _slot)
    {
        return directHandSlots.Count > 0 && directHandSlots.Contains(_slot);
    }

    /// <summary>손에 든 원목 중 아직 상자에 데이터가 들어가지 않은 것이 있는지(상자 여유 계산·교체 제안이 그 자리를 비워 둔다).</summary>
    private bool HasUncommittedDirectHand()
    {
        if (bDirectHandCommitted) return false;

        for (int i = 0; i < directHandSlots.Count; i++)
        {
            if (directHandSlots[i].totalCount > 0) return true;
        }

        return false;
    }

    /// <summary>
    /// 지금 쏠 수 있는 손에 든 칸을 고른다. 순서는 가방 칸과 같다(IsTransferredBefore: 보석 -> 개당 가치 -> 많이 쌓인 순).
    /// 자동 적재가 꺼진 뒤(쓰러짐·귀환 확정)에도 고른다 - 귀환 경고창이 떠 있는 동안과 마을에서만 쉰다.
    /// </summary>
    private bool TryFindDirectHandSlotToSend(out InventorySlot _slot)
    {
        _slot = null;

        if (directHandSlots.Count == 0 || bInTown || bFlyingPaused) return false;

        LogItemData bestData = null;
        long bestUnitValue = LogValue.NONE;
        int bestCount = 0;

        for (int i = 0; i < directHandSlots.Count; i++)
        {
            InventorySlot handSlot = directHandSlots[i];
            if (!(handSlot.itemData is LogItemData handData) || handSlot.count <= 0) continue;
            if (transferringSlots.Contains(handSlot)) continue;
            if (!bDirectHandCommitted && !CanAddItemByData(handData)) continue;

            long unitValue = LogValue.GetUnitValue(handData.treeType, handData.logState);

            if (IsTransferredBefore(handData, unitValue, handSlot.count, bestData, bestUnitValue, bestCount))
            {
                _slot = handSlot;
                bestData = handData;
                bestUnitValue = unitValue;
                bestCount = handSlot.count;
            }
        }

        return _slot != null;
    }

    private bool HasDirectHandSlotToSend()
    {
        return TryFindDirectHandSlotToSend(out _);
    }

    /// <summary>
    /// 손에 든 칸에서 나가는 원목이 "화면 밖 상자로 가는 먼 전송"인지. IsFarAutoLoading과 같은 기준인데 자동 적재가 켜져 있는지는
    /// 보지 않는다 - 캐릭터가 쓰러진 뒤에 나가는 원목도 같은 연출(발사 효과음·착지 흔들림 없음)을 따르게 한다.
    /// </summary>
    private bool IsFarDirectHandLaunch()
    {
        if (bCanInteract) return false;
        if (character != null && character.pHealthComponent != null && character.pHealthComponent.IsInRestArea) return false;

        return IsContainerOffScreen();
    }

    /// <summary>
    /// 손에 든 원목의 데이터를 지금 전부 상자에 넣는다(결과창이 상자 내용을 읽기 직전 - CommitAllFlyingItemsNow).
    /// 원목은 손에 그대로 남아 같은 간격으로 날아가지만, 그 뒤로는 연출만 한다(committedFlyingItems).
    /// </summary>
    private void CommitDirectHandNow()
    {
        if (bDirectHandCommitted) return;

        bool bAny = false;
        for (int i = 0; i < directHandSlots.Count; i++)
        {
            InventorySlot handSlot = directHandSlots[i];
            if (!(handSlot.itemData is LogItemData handData) || handSlot.totalCount <= 0) continue;

            bAny = true;
            int count = handSlot.totalCount;
            for (int c = 0; c < count; c++)
            {
                CommitDirectHandLog(handData);
            }
        }

        if (bAny) bDirectHandCommitted = true;
    }

    /// <summary>
    /// 쓰러져서 뜨는 결과창 직전에 부른다. 귀환과 달리 이 경로는 날아가는 원목을 미리 확정하지 않는데(보통 다 착지해 있다),
    /// 손에 든 원목은 쓰러진 뒤에도 간격대로 나가므로 결과창이 뜰 때 손이나 공중에 남아 있을 수 있다. 그때만 귀환과 같은
    /// 확정(CommitAllFlyingItemsNow)을 해 결과창이 상자 내용을 빠짐없이 읽게 한다. 직행 원목이 없었으면 아무 일도 하지 않는다.
    /// </summary>
    public void CommitDirectPickupsForResult()
    {
        if (!HasUncommittedDirectHand() && !bDirectHandSentAfterRunEnd) return;

        CommitAllFlyingItemsNow();
    }

    /// <summary>손에 든 원목 한 개의 데이터를 상자에 넣는다. 착지 커밋(CommitFlyingItemData의 납품 갈래)과 같은 처리다.</summary>
    private void CommitDirectHandLog(LogItemData _data)
    {
        if (_data == null) return;

        if (AddItemByData(_data, _data.logState))
        {
            ItemStoredFromCharacterEvent?.Invoke(_data.itemType, 1);
        }
    }

    /// <summary>손에 든 칸을 전부 비운다(던전 재진입·맵 전환). 데이터는 결과창 직전에 이미 상자에 들어가 있다.</summary>
    private void ClearDirectHand()
    {
        for (int i = 0; i < directHandSlots.Count; i++)
        {
            directHandSlots[i].Setup(null, 0);
        }

        // 칸 객체도 버린다. ResetState는 transferringSlots를 비우므로, 아직 한 간격을 기다리며 끝나는 중인 전송 루틴이 붙든 칸을
        // 다음 원정의 직행 원목이 다시 쓰면 그 루틴이 이전 종류로 쏠 수 있다. 버려 두면 그 루틴은 빈 칸을 보고 끝난다.
        directHandSlots.Clear();

        bDirectHandCommitted = false;
        bDirectHandSentAfterRunEnd = false;
    }

    /// <summary>
    /// 직행 줍기 예약을 목록에 남겨 둘지 - 캐릭터에게 빨려오는 상태이고 풀로 돌아가지 않았어야 한다. 풀로 돌아간 원목은
    /// 다시 꺼내질 때까지 빨려오는 상태 값을 그대로 들고 있으므로(귀환 확정의 CancelActiveSucking, 맵 정리) 따로 거른다.
    /// </summary>
    private static bool IsLiveDirectPickup(LogItem _item)
    {
        return _item != null && !_item.IsPooled && _item.MoveState == ItemMoveState.Sucking;
    }

    /// <summary>직행 줍기를 약속받고 아직 캐릭터에게 빨려오는 중인 원목이 있는지.</summary>
    private bool HasLiveDirectPickup()
    {
        for (int i = 0; i < directPickups.Count; i++)
        {
            if (IsLiveDirectPickup(directPickups[i])) return true;
        }

        return false;
    }

    /// <summary>빨려오다 멈춘(캐릭터 사망 등) 원목이나 풀로 돌아간 원목의 예약을 치운다. 예약이 없으면 아무 일도 하지 않는다.</summary>
    private void PruneDirectPickups()
    {
        for (int i = directPickups.Count - 1; i >= 0; i--)
        {
            if (!IsLiveDirectPickup(directPickups[i]))
            {
                directPickups.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// CanAddItemByData와 같은 판정이되, 상자로 날아오는 중인 원목(flyingItems)에 더해 직행 줍기로 빨려오는 중인 원목
    /// (directPickups)과 주워서 손에 든 원목(directHandSlots)도 "곧 들어올 물량"으로 센다. 규칙은 같다: 같은 종류는 내 대기
    /// 물량이고, 다른 종류는 자기 종류 칸의 여유를 넘치는 만큼 빈 칸을 미리 차지한다. 직행 원목이 있을 때만 이 경로를 탄다.
    /// </summary>
    private bool CanAddItemByDataWithDirectPickups(LogItemData _logSource)
    {
        int sourceKind = LogKind.Index(_logSource.treeType, _logSource.logState);
        if (sourceKind < 0) return false;

        Array.Clear(pendingDepositByKind, 0, pendingDepositByKind.Length);
        Array.Clear(slotSpaceByKind, 0, slotSpaceByKind.Length);

        for (int i = 0; i < flyingItems.Count; i++)
        {
            if (flyingItems[i].toCharacter || flyingItems[i].item.itemType != ItemType.Log) continue;

            int kind = LogKind.Index(flyingItems[i].item.treeType, flyingItems[i].item.logState);
            if (kind >= 0) pendingDepositByKind[kind]++;
        }

        for (int i = 0; i < directPickups.Count; i++)
        {
            LogItem pickup = directPickups[i];
            if (!IsLiveDirectPickup(pickup)) continue;

            int kind = LogKind.Index(pickup.treeType, pickup.logState);
            if (kind >= 0) pendingDepositByKind[kind]++;
        }

        // 주워서 손에 든 원목도 곧 들어올 물량이다. 손에 든 칸 자신이 "하나 쏴도 되는가"를 물을 때는(전송 루틴이 그 칸의
        // itemData를 그대로 넘긴다) 지금 쏘려는 한 개를 빼고 센다 - 안 빼면 마지막 한 자리에 자기 자신이 막힌다.
        if (!bDirectHandCommitted)
        {
            for (int i = 0; i < directHandSlots.Count; i++)
            {
                InventorySlot handSlot = directHandSlots[i];
                if (!(handSlot.itemData is LogItemData handData) || handSlot.totalCount <= 0) continue;

                int kind = LogKind.Index(handData.treeType, handData.logState);
                if (kind < 0) continue;

                pendingDepositByKind[kind] += handSlot.totalCount;
                if (ReferenceEquals(handData, _logSource)) pendingDepositByKind[kind]--;
            }
        }

        // 내 종류 칸의 여유(matchingExistingSpace)는 CanAddItemByData와 같은 판정(IsSameItemByData)으로 따로 센다.
        int matchingExistingSpace = 0;
        int emptySlotCount = 0;
        for (int i = 0; i < currentSlotCount; i++)
        {
            if (inventorySlots[i].itemData == null)
            {
                emptySlotCount++;
                continue;
            }

            int remaining = maxItemsPerSlot - inventorySlots[i].totalCount;
            if (remaining <= 0) continue;

            if (IsSameItemByData(_logSource, inventorySlots[i].itemData))
            {
                matchingExistingSpace += remaining;
            }

            if (inventorySlots[i].itemData is LogItemData slotData)
            {
                int kind = LogKind.Index(slotData.treeType, slotData.logState);
                if (kind >= 0) slotSpaceByKind[kind] += remaining;
            }
        }

        int emptySlotsReservedByOthers = 0;
        for (int kind = 0; kind < pendingDepositByKind.Length; kind++)
        {
            if (kind == sourceKind || pendingDepositByKind[kind] <= 0) continue;

            int overflow = pendingDepositByKind[kind] - slotSpaceByKind[kind];
            if (overflow > 0)
            {
                emptySlotsReservedByOthers += (overflow + maxItemsPerSlot - 1) / maxItemsPerSlot;
            }
        }

        int emptySlotsAvailableToMe = emptySlotCount - emptySlotsReservedByOthers;
        int totalCapacity = matchingExistingSpace;
        if (emptySlotsAvailableToMe > 0)
        {
            totalCapacity += maxItemsPerSlot * emptySlotsAvailableToMe;
        }

        return pendingDepositByKind[sourceKind] < totalCapacity;
    }

    // ── 원격 운반 서비스 ──
    //
    // 마을에서 이 상자에 든 원목을 제재소 원목 보관함(LogContainer)으로 보낸다. 가치가 높은 원목 슬롯부터
    // 보내고, 보관함이 그 원목을 받을 자리가 없으면 다음으로 비싼 슬롯을 본다(칸이 되는대로).
    //
    // 시작과 발사는 마을에서 E로 상자에서 꺼낼 때와 같은 코드를 탄다: 뚜껑을 열고(OpenContainerImmediately),
    // 이미 열려 있으면 바로, 아니면 뚜껑이 입을 벌린 순간(SetContainerVisualOpened) 전송 루틴을 시작한다.
    // 슬롯 하나는 TransferOneSlotVisualRoutine이 같은 발사 간격으로 쏜다 - 도착지만 캐릭터 대신 보관함이다.
    // 비행은 캐릭터가 보관함에 넣을 때와 같은 포물선이고, 착지 커밋·여유 계산·저장 정산은 보관함의 기존
    // 납품 경로(flyingItems)가 그대로 처리한다(LogContainer.TryRemoteDepositLogItemVisual).
    // 데이터는 발사 순간 이 상자에서 빠지고 보관함의 비행 목록으로 넘어가므로 중간에 저장해도 사라지거나 늘지 않는다.

    private bool bRemoteLogTransport = false;
    private LogContainer remoteTransportTarget;
    private Coroutine remoteTransferCoroutine;
    // 이번 뚜껑 열림을 원격 운반이 요청했는지(꺼내기의 bPlayerOpenRequested와 같은 역할).
    private bool bRemoteOpenRequested = false;
    private float remoteLastTransferTime = -999f;
    private float remoteTransportCheckTimer = 0f;
    // 지금 원격 운반 중인지(UI 표시용). 전송이 시작되면 켜지고, 전송이 끝난 뒤
    // REMOTE_TRANSPORT_ACTIVE_HOLD 동안 다시 시작되지 않으면 꺼진다(보관함이 잠깐 차서 한두 개씩 이어 보낼 때 깜빡이지 않게).
    private bool bRemoteTransporting = false;
    private float remoteTransportLastActiveTime = -999f;
    private const float REMOTE_TRANSPORT_ACTIVE_HOLD = 2f;

    /// <summary>원격 운반이 시작됐을 때(true) / 끝났을 때(false). 운반 상자 UI를 띄우고 내리는 데 쓴다.</summary>
    public event Action<bool> RemoteTransportStateChangedEvent;

    // 이번 마을 방문에서 운반을 시작해도 되는지. 마을에 도착해 캐릭터가 처음 움직일 수 있게 된 순간 켜지고,
    // 마을/던전이 바뀔 때(SetInTown) 꺼진다. 한 번 켜지면 그 뒤 UI 때문에 이동이 잠겨도 운반은 이어진다.
    private bool bRemoteTransportStarted = false;
    // 이번 마을 방문에서 떠나는 카메라 상승이 시작됐는지(숲 출발·메인메뉴 이탈). 켜지면 마을에 다시 도착할 때까지 보내지 않는다.
    private bool bRemoteTransportDeparted = false;
    private readonly List<InventorySlot> remoteTransportCandidates = new List<InventorySlot>(SYSTEM_VAR.MAX_INVENTORY_CNT);

    // 전송이 쉬는 동안 보낼 원목이 생겼는지 다시 볼 간격.
    private const float REMOTE_TRANSPORT_CHECK_INTERVAL = 0.25f;
    // 상자 -> 보관함 포물선 높이. 캐릭터 -> 보관함(0.8~1.2)보다 거리가 멀어 높게 띄운다.
    private const float REMOTE_TRANSPORT_HEIGHT_MIN = 2.0f;
    private const float REMOTE_TRANSPORT_HEIGHT_MAX = 2.5f;

    public void SetRemoteLogTransport(bool _bActive)
    {
        bRemoteLogTransport = _bActive;
    }

    /// <summary>원격 운반 서비스가 원목을 보낼 제재소 원목 보관함. TownSystem이 초기화 때 넣어준다.</summary>
    public void SetRemoteTransportTarget(LogContainer _logContainer)
    {
        remoteTransportTarget = _logContainer;
    }

    /// <summary>
    /// 마을을 떠나는 카메라 상승이 시작됐다(숲 출발 확정 뒤 상자가 차에 안착하고 하늘 연출이 시작된 순간, 또는 메인메뉴 이탈).
    /// 원격 운반을 멈추고, 이번 방문에서는 다시 시작하지 않는다. 진행 중인 슬롯도 다음 원목부터 멈추고, 이미 날아간 원목은
    /// 그대로 보관함에 착지한다. TownSystem이 부른다.
    /// </summary>
    public void StopRemoteTransportForDeparture()
    {
        bRemoteTransportDeparted = true;
        StopRemoteTransfer();
    }

    /// <summary>
    /// 상자가 마을에 세워져 있는지. 숲 출발이 확정되면(DungeonSelected의 콜라이더 끔 / StartDrive의 DisableCollision)
    /// 상자는 차에 실려 떠나는 중이다. 마을에 막 도착했을 때도 잠깐(콜라이더가 켜지기 전) false이므로, 출발 여부는
    /// 이 값이 아니라 bRemoteDeparting으로 판단한다.
    /// </summary>
    private bool IsParked()
    {
        return col != null && col.enabled && bCollisionEnabled;
    }

    // 이번 마을 방문에서 상자가 세워져 있다가 출발 연출로 들어갔는지(세워짐 -> 아님 전환을 본 뒤 켜진다). 켜져 있는 동안
    // 상자는 차로 점프·이동 중이라 원격 운반이 뚜껑을 건드리지 않고, 원목은 상자 그림 위치에서 쏘며, 상자 UI는 내린다.
    private bool bRemoteDeparting = false;
    private bool bRemoteWasParked = false;

    private void UpdateRemoteDepartingState()
    {
        if (!bInTown) return;

        bool bParked = IsParked();
        if (bRemoteWasParked && !bParked)
            bRemoteDeparting = true;

        bRemoteWasParked = bParked;
    }

    // ResetObject가 로직 위치를 상자 그림(ContainerPivot)보다 0.25 위에 둔다. 출발 뒤 그림 기준으로 쏠 때 세워져 있을 때와
    // 같은 높이가 되도록 맞춘다.
    private static readonly Vector3 REMOTE_LAUNCH_OFFSET_FROM_VISUAL = new Vector3(0f, 0.45f, 0f);

    // 원격 운반 원목이 출발하는 위치. 세워져 있을 때는 E로 꺼낼 때와 같은 자리(로직 위치 + 0.2)다. 출발 연출 중에는
    // 상자 그림이 차와 함께 떠나고 로직 위치는 땅에 남으므로, 차와 함께 움직이는 그림 위치에서 쏜다.
    private Vector3 GetRemoteLaunchPosition()
    {
        if (!bRemoteDeparting || visualTransform == null)
            return transform.position + new Vector3(0f, 0.2f, 0f);

        return visualTransform.position + REMOTE_LAUNCH_OFFSET_FROM_VISUAL;
    }

    private void UpdateRemoteLogTransport(float _deltaTime)
    {
        UpdateRemoteDepartingState();

        if (!UpdateRemoteTransportGate())
        {
            StopRemoteTransfer();
            SetRemoteTransporting(false);
            return;
        }

        if (remoteTransferCoroutine != null || bRemoteOpenRequested)
        {
            remoteTransportLastActiveTime = Time.time;
        }
        else
        {
            remoteTransportCheckTimer -= _deltaTime;
            if (remoteTransportCheckTimer <= 0f)
            {
                remoteTransportCheckTimer = REMOTE_TRANSPORT_CHECK_INTERVAL;

                // 보관함이 가득 차 있어도 한 슬롯 분량의 자리를 기다리지 않는다 - 가공 라인이 빼 가서 자리가 하나라도
                // 나면 그 자리만큼 바로 한 개씩 보낸다.
                if (FindRemoteTransportSlot() != null)
                {
                    remoteTransportLastActiveTime = Time.time;
                    RequestRemoteTransfer();
                }
            }
        }

        // 상자 UI는 상자가 마을에 세워져 있는 동안만 띄운다. 숲 출발이 확정되면(상자 콜라이더가 꺼짐) 상자는 차에 실려
        // 떠나므로 UI는 내리고, 운반은 카메라가 올라갈 때까지 이어진다.
        SetRemoteTransporting(!bRemoteDeparting && Time.time - remoteTransportLastActiveTime < REMOTE_TRANSPORT_ACTIVE_HOLD);
    }

    /// <summary>
    /// 마을에서 E로 상자에서 꺼낼 때(InteractionKeyPressed의 bInTown 분기)와 같은 순서로 시작한다 - 뚜껑을 열고,
    /// 이미 열려 있으면 바로 전송 루틴을 시작하고, 아니면 뚜껑이 입을 벌릴 때 SetContainerVisualOpened가 시작한다.
    /// </summary>
    private void RequestRemoteTransfer()
    {
        // 출발 연출 중(상자가 차로 점프·이동)에는 뚜껑을 건드리지 않고 바로 보낸다. 뚜껑 연출이 크기·회전을 바꾸는
        // ContainerPivot이 점프하는 상자의 부모라, 그 사이 열고 닫으면 날아가는 상자가 찌그러지고 돈다.
        if (bRemoteDeparting)
        {
            remoteTransferCoroutine = StartCoroutine(RemoteTransferRoutine());
            return;
        }

        bRemoteOpenRequested = true;
        OpenContainerImmediately();
        if (bContainerVisualOpened)
        {
            bRemoteOpenRequested = false;
            remoteTransferCoroutine = StartCoroutine(RemoteTransferRoutine());
        }
    }

    private void StopRemoteTransfer()
    {
        bRemoteOpenRequested = false;

        if (remoteTransferCoroutine != null)
        {
            StopCoroutine(remoteTransferCoroutine);
            remoteTransferCoroutine = null;
        }
    }

    /// <summary>
    /// TransferAllItemsRoutine과 같은 흐름으로 슬롯 단위 전송을 이어간다. 키 대신 "보낼 원목이 남았는지"로 계속 여부를
    /// 정하고, 슬롯은 FindRemoteTransportSlot이 고른다. 슬롯 하나의 발사는 꺼내기와 같은 TransferOneSlotVisualRoutine이다.
    /// </summary>
    private IEnumerator RemoteTransferRoutine()
    {
        while (true)
        {
            // 이전 전송으로부터 인터벌이 지날 때까지 대기
            while (Time.time - remoteLastTransferTime < (transferInterval / Mathf.Max(0.01f, itemTransferSpeedMul)))
            {
                yield return null;
            }

            // 플레이어가 E로 꺼내는 중이면 그 전송이 끝날 때까지 새 슬롯을 시작하지 않는다. 꺼내기 루틴은 전송 중인
            // 슬롯이 모두 끝나야 다음 슬롯을 잡으므로, 여기서 이어 잡으면 E가 운반이 끝날 때까지 먹히지 않는다.
            while (transferCoroutine != null)
            {
                yield return null;
            }

            if (!UpdateRemoteTransportGate()) break;

            InventorySlot slot = FindRemoteTransportSlot();
            if (slot == null) break;

            StartCoroutine(TransferOneSlotVisualRoutine(slot, false, remoteTransportTarget));
            remoteLastTransferTime = Time.time;

            // 방금 시작한 슬롯의 전송이 끝날 때까지 대기
            while (transferringSlots.Contains(slot))
            {
                yield return null;
            }
        }

        remoteTransferCoroutine = null;
    }

    private void SetRemoteTransporting(bool _bTransporting)
    {
        if (bRemoteTransporting == _bTransporting) return;

        bRemoteTransporting = _bTransporting;
        RemoteTransportStateChangedEvent?.Invoke(_bTransporting);
    }

    /// <returns>지금 원격 운반이 돌 수 있는 상태인지(특성 보유 + 마을 + 캐릭터가 움직일 수 있게 된 뒤).</returns>
    private bool UpdateRemoteTransportGate()
    {
        // 마을에 있는 동안 보낸다. 차에 타고 숲을 골라 출발하는 동안에도 이어지고, 카메라가 하늘로 올라가기 시작하면
        // (StopRemoteTransportForDeparture) 이번 마을 방문에서는 더 보내지 않는다.
        if (!bRemoteLogTransport || !bInTown || bRemoteTransportDeparted || remoteTransportTarget == null ||
            !remoteTransportTarget.isActiveAndEnabled)
        {
            return false;
        }

        // 마을에 도착해 캐릭터가 차에서 내려 움직일 수 있게 된 뒤부터 보낸다(도착 연출 중에는 보내지 않는다).
        if (!bRemoteTransportStarted)
        {
            if (inputManager == null || inputManager.IsMovePaused) return false;
            if (character == null || !character.gameObject.activeInHierarchy || character.bRide) return false;

            bRemoteTransportStarted = true;
        }

        return true;
    }

    /// <summary>
    /// 보관함으로 지금 보낼 슬롯. 개당 가치가 높은 슬롯부터 보면서, 보관함에 그 원목을 받을 자리가 있는 첫 슬롯을
    /// 고른다(칸이 되는대로). 없으면 null.
    /// </summary>
    private InventorySlot FindRemoteTransportSlot()
    {
        remoteTransportCandidates.Clear();
        for (int i = 0; i < currentSlotCount; i++)
        {
            InventorySlot slot = inventorySlots[i];
            if (!(slot.itemData is LogItemData) || slot.count <= 0) continue;

            // 플레이어가 꺼내 가는 중인 슬롯은 건드리지 않는다.
            if (transferringSlots.Contains(slot)) continue;

            remoteTransportCandidates.Add(slot);
        }

        if (remoteTransportCandidates.Count == 0) return null;

        // 개당 가치가 높은 순, 같으면 많이 쌓인 순(마을에서 상자를 비우는 FindBestSlotToCharacter와 같은 기준).
        remoteTransportCandidates.Sort(CompareRemoteTransportOrder);

        for (int i = 0; i < remoteTransportCandidates.Count; i++)
        {
            // 보관함 여유 판정은 비행 중인 물량까지 센다.
            if (remoteTransportTarget.CanAcceptLogItemData((LogItemData)remoteTransportCandidates[i].itemData))
            {
                return remoteTransportCandidates[i];
            }
        }

        return null;
    }

    private static int CompareRemoteTransportOrder(InventorySlot _a, InventorySlot _b)
    {
        LogItemData a = (LogItemData)_a.itemData;
        LogItemData b = (LogItemData)_b.itemData;

        long unitA = LogValue.GetUnitValue(a.treeType, a.logState);
        long unitB = LogValue.GetUnitValue(b.treeType, b.logState);
        if (unitA != unitB) return unitB.CompareTo(unitA);

        return _b.count.CompareTo(_a.count);
    }

    // ── 원목 보험 증서 ──
    //
    // 탈진으로 유실될 원목 중 일부를 이 상자로 옮긴다. 데이터 선별·커밋은 InventoryManager.RescueInsuredLogs가
    // 유실 처리(DropAllItem) 직전에 즉시 끝내고, 여기서는 연출만 재생한다. 유실 원목이 몸 위로 분출되는 연출이
    // 먼저 끝난 뒤, 보호된 원목이 E로 넣을 때와 같은 비행으로 캐릭터에게서 상자로 날아가 박힌다.
    // 데이터가 먼저 들어가 있으므로 연출은 committedFlyingItems(착지 때 피드백만)에 싣는다 -
    // 결과창 집계와 저장이 연출 진행과 무관하게 맞는다.

    // 누적 비율(%). 레벨마다 더해지고 실제 적용은 0~100으로 막는다.
    private float logInsurancePercent = 0f;

    private Coroutine insuredLogVisualCoroutine;
    // 보험 연출로 날리는 원목 개수 상한(상자에 담기는 데이터는 상한과 무관하게 전량이다). 보험 연출 뒤에 나오는
    // 유실 원목 분출까지 탈진 결과창(쓰러지고 1.5초)이 뜨기 전에 다 발사되도록 잡은 값이다.
    private const int MaxInsuredLogVisualCount = 10;
    private readonly List<(TreeType treeType, LogState logState)> insuredLogVisualPlan = new List<(TreeType, LogState)>(MaxInsuredLogVisualCount);

    /// <summary>탈진 시 운반 상자로 옮길 비율(0~1). 0이면 원목 보험 증서가 없다.</summary>
    public float LogInsuranceRatio => Mathf.Clamp01(logInsurancePercent * 0.01f);

    public void IncreaseLogInsurancePercent(float _amount)
    {
        logInsurancePercent = Mathf.Max(0f, logInsurancePercent + _amount);
    }

    /// <summary>
    /// 보험으로 상자에 담긴 원목이 캐릭터에게서 상자로 날아가는 연출을 _delay 뒤부터 재생한다. 데이터는 이미 커밋된
    /// 상태여야 한다. 유실 원목 분출 연출(DropAllItem)은 이 연출이 다 발사된 뒤에 나오도록 반환값만큼 늦춘다.
    /// 비행 모양과 발사 간격은 E로 넣을 때(TransferOneSlotVisualRoutine)와 같다.
    /// </summary>
    /// <returns>마지막 원목이 발사되고 한 간격이 지나는 시점까지의 시간(재생할 게 없으면 0)</returns>
    public float PlayInsuredLogVisuals(List<(TreeType treeType, LogState logState)> _plan, Vector3 _startPos, float _delay)
    {
        if (_plan == null || _plan.Count == 0) return 0f;

        if (insuredLogVisualCoroutine != null)
        {
            StopCoroutine(insuredLogVisualCoroutine);
        }

        // _plan은 가치가 높은 원목부터 들어 있으므로 앞에서부터 상한만큼만 보여준다.
        insuredLogVisualPlan.Clear();
        int visualCount = Mathf.Min(MaxInsuredLogVisualCount, _plan.Count);
        for (int i = 0; i < visualCount; i++)
        {
            insuredLogVisualPlan.Add(_plan[i]);
        }
        insuredLogVisualCoroutine = StartCoroutine(InsuredLogVisualRoutine(_startPos, _delay));

        // E로 넣을 때처럼 묶음으로 나간다(TransferBurstPacer) - 묶음 수 x 간격이 마지막 묶음 뒤 한 간격까지의 시간이다.
        // 배율 200% 이하면 묶음 수가 원목 수와 같고 간격도 예전 값이라 예전과 같은 시간이다.
        return _delay + TransferBurstPacer.CountBursts(insuredLogVisualPlan.Count, itemTransferSpeedMul) * GetBurstFlyInterval();
    }

    private IEnumerator InsuredLogVisualRoutine(Vector3 _startPos, float _delay)
    {
        if (_delay > 0f)
        {
            yield return new WaitForSeconds(_delay);
        }

        TransferBurstPacer burstPacer = default;
        int i = 0;
        while (i < insuredLogVisualPlan.Count)
        {
            // 쓰러진 캐릭터는 움직이지 않지만, E 전송처럼 발사 순간의 캐릭터 위치에서 출발시킨다.
            Vector3 start = charTransform != null ? charTransform.position : _startPos;

            int burstCount = burstPacer.NextCount(itemTransferSpeedMul);
            for (int burstIndex = 0; burstIndex < burstCount && i < insuredLogVisualPlan.Count; burstIndex++, i++)
            {
                LaunchInsuredLogVisual(insuredLogVisualPlan[i].treeType, insuredLogVisualPlan[i].logState, start, burstIndex, burstCount);
            }

            if (i < insuredLogVisualPlan.Count)
            {
                yield return GetIntervalWait(GetBurstFlyInterval());
            }
        }

        insuredLogVisualCoroutine = null;
    }

    /// <param name="_burstIndex">묶음 발사 안 순서. 첫 원목만 발사 효과음·착지 피드백을 내고, 궤적은 칸으로 나눠 뽑는다.</param>
    private void LaunchInsuredLogVisual(TreeType _treeType, LogState _logState, Vector3 _startPos, int _burstIndex, int _burstCount)
    {
        bool bLead = _burstIndex == 0;

        // 아래 발사 설정은 TransferOneSlotVisualRoutine의 가방 -> 상자 방향과 같고, 비행 값만 거리에 맞춘다(GetCharacterToBoxFlight).
        LogItem flyingItem = logItemPoolManager.GetLogItem(_treeType, _logState);
        if (flyingItem == null) return;

        flyingItem.SetFlyingItemSortingLayer();
        flyingItem.IsDropItem(false);
        flyingItem.spriteRenderer.sortingOrder = 100;

        Vector3 containerPos = transform.position + new Vector3(0f, 0.2f, 0f);

        Vector3 dir = (containerPos - _startPos).normalized;
        if (dir == Vector3.zero) dir = Vector3.up;
        Vector3 normal = new Vector3(-dir.y, dir.x, 0f);
        float arcPower = TransferBurstPacer.Range(-0.3f, 0.3f, _burstIndex, _burstCount);
        Vector3 trajectoryJitter = normal * arcPower;

        float rotationSpeed = UnityEngine.Random.Range(90f, 270f) * (UnityEngine.Random.value > 0.5f ? 1f : -1f);

        // 탈진한 자리에서 상자까지는 숲 어디든 될 수 있어 거리에 맞춰 체공·높이·흡수 지점을 늘린다.
        // 높이는 옆으로 휘는 정도와 반대 순서로 나눈다(LaunchSlotItem과 같음).
        GetCharacterToBoxFlight(_startPos, containerPos, out float flightHeight, out float flightDuration, out float shrinkStartT,
            _burstCount - 1 - _burstIndex, _burstCount);

        flyingItem.transform.position = _startPos;
        flyingItem.ContainerTransferLaunch(_startPos, containerPos, flightHeight, flightDuration, trajectoryJitter, rotationSpeed, shrinkStartT);

        committedFlyingItems.Add(new FlyingTransferItem { item = flyingItem, toCharacter = false, fromCharacter = false, bMuteFeedback = !bLead });
        if (bLead)
        {
            Sound.PlayUI(SoundID.OutItem);
        }
    }
}
