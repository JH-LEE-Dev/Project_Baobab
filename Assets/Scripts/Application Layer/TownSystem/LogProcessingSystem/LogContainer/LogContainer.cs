using System.Collections.Generic;
using UnityEngine;
using System;
using System.Text;
using System.Collections;
using UnityEngine.Rendering;

public class LogContainer : MonoBehaviour, IInventory, IContainerCH
{
    public event Action ItemAddedEvent;
    public event Action ContainerSpecChangedEvent;
    // (꺼낸 원목 데이터, 함께 꺼낸 원목 수). 수는 "동시 가공" 특성으로 묶였을 때 2 이상이다.
    public event Action<LogItemData, int> LogOutEvent;
    public event Action<bool> InteractStateEvent;
    public event Action ContainerUpdatedEvent;
    public event Action InventoryIsFullEvent { add { } remove { } }

    private InputManager inputManager;
    private IInventory characterInventory;
    private InventoryManager characterInventoryManager;
    private Transform charTransform;
    private LogItemPoolingManager logItemPoolManager;
    [SerializeField] private Transform inputTransform;

    [SerializeField] private GameObject outLineObject;

    // 적재량에 따라 스프라이트를 바꾸는 상자 그림. 비워 두면 예전처럼 이 오브젝트의 SpriteRenderer를 쓴다.
    //
    // 짜부 연출(visualTransform)은 상자 그림만 담은 자식에 걸어야 한다. 이 오브젝트(상호작용 트리거 콜라이더가
    // 붙어 있다)나 그 부모를 짜부시키면 원목이 박힐 때마다 상호작용 범위도 같이 늘었다 줄었다 해서, 경계에 선
    // 캐릭터가 범위를 들락날락하며 가방이 열렸다 닫혔다 하고 전송이 끊긴다. 그래서 그림을 자식으로 분리하고
    // 그 SpriteRenderer를 여기에 지정한다.
    [SerializeField] private SpriteRenderer boxSpriteRenderer;

    private SpriteRenderer sr;
    private SpriteRenderer outlineSr;
    private Collider2D col;

    //외부 의존성

    // 내부 의존성
    [SerializeField] private int currentSlotCount = 2; // 기본 슬롯 2개
    [SerializeField] private int maxItemsPerSlot = 5; // 슬롯당 최대 보관 개수
    [SerializeField] private List<InventorySlot> containerSlots = new List<InventorySlot>(SYSTEM_VAR.MAX_INVENTORY_CNT);
    [SerializeField] private float transferInterval = 2f;
    // 캐릭터가 자기 인벤토리를 이 컨테이너로 납품할 때 슬롯 하나를 다 발사한 뒤 다음 슬롯을
    // 시작하기까지의 대기(TransferRoutine 전용). transferInterval은 자동 출고(TakeFirstItem)
    // 주기 및 NPC 납품(NPCTransferRoutine)의 슬롯 간 대기와 공유되므로, 플레이어 전송 간격만
    // OffroadContainer와 맞추기 위해 별도 필드로 분리한다. 현재 OffroadContainer가 슬롯 간
    // 대기 없이(transferInterval=0) 연속 전송하므로 여기도 0으로 맞춰 두었다. 이 값을 0이 아닌
    // 값으로 되돌려도 NPC 납품 간격은 영향받지 않는다.
    [SerializeField] private float transferSlotInterval = 0f;
    // 타입별 아이템 데이터 풀링 (GC 최적화)
    private ItemDataPool itemDataPool;

    public Transform visualTransform;
    // visualTransform과 같이 짜부시킬 그림. 상자와 정렬 그룹이 달라 같은 자식에 넣을 수 없는 그림자 같은 것을 둔다.
    // 비워 두면 visualTransform만 짜부된다. 여기 넣는 트랜스폼도 이 오브젝트(상호작용 콜라이더)를 품으면 안 된다.
    [SerializeField] private Transform[] extraVisualTransforms;
    private float bounceTime = 1f;
    private const float BOUNCE_DURATION = 0.4f;

    IReadOnlyList<IInventorySlot> IInventory.inventorySlots => containerSlots;
    public long money => 0;
    public long carrot => 0;
    int IInventory.maxCapacity => currentSlotCount * maxItemsPerSlot;
    int IInventory.currentItemCount
    {
        get
        {
            int total = 0;
            for (int i = 0; i < currentSlotCount; i++)
            {
                if (containerSlots[i].itemData != null)
                {
                    total += containerSlots[i].totalCount;
                }
            }
            return total;
        }
    }

    public int currentSlotCnt => currentSlotCount;

    public int maxItemCntPerSlot => maxItemsPerSlot;

    private bool bCanInteract = false;
    private bool bPhysicalOverlapped = false;
    private bool bCanReach = true;
    private bool bLastInteractState = false;

    public bool isPhysicalOverlapped => bPhysicalOverlapped;
    private Coroutine transferCoroutine;
    // CancelPlayerTransfer()가 올리는 값. 진행 중인 슬롯 전송이 시작 때 값과 달라지면 발사를 멈춘다.
    private int playerTransferGeneration = 0;
    private WaitForSeconds transferWait;
    private float lastTransferTime = -1.0f;
    private float lastOutputTime = -1.0f;
    private float lastInterval = 0f;


    private const string PLAYER_TAG = "Player";

#if UNITY_EDITOR
    // 인벤토리 디버그 로그 스위치. 빌드에는 포함되지 않는다.
    [SerializeField] private bool bDebug = false;
#endif

    private bool bStop = false;

    [SerializeField] private LogItemTypeDataBase logItemTypeDataBase;

    // // 시각적 효과 (비행 중인 아이템 관리)
    private struct FlyingTransferItem
    {
        public LogItem item;
        public bool fromCharacter;
        // 묶음 발사(TransferBurstPacer)에서 첫 원목이 아닌 것. 같은 묶음은 같은 프레임에 착지하므로 착지 피드백
        // (효과음·진동·흔들림·바운스)은 첫 원목만 내고 이 원목은 데이터만 커밋한다.
        public bool bMuteFeedback;
    }
    private List<FlyingTransferItem> flyingItems = new List<FlyingTransferItem>(32);
    private HashSet<InventorySlot> transferringSlots = new HashSet<InventorySlot>();
    private const float FLY_INTERVAL = 0.075f;
    // 원격 운반 서비스(운반 상자 -> 보관함) 비행에서 원목이 줄어들기 시작하는 진행도(LogItem.TransferLaunch 참고).
    private const float REMOTE_DEPOSIT_SHRINK_START = 0.9f;
    // 원격 운반 체공 시간. 캐릭터 납품(보관함 반경 1 안에서 약 1.25칸, 0.5초)을 기준으로 거리의 제곱근에 비례해 늘린다.
    // 거리에 정비례하면 먼 거리가 늘어지고, 고정이면 먼 거리가 너무 빠르다.
    private const float REMOTE_DEPOSIT_BASE_DURATION = 0.5f;
    private const float REMOTE_DEPOSIT_BASE_DISTANCE = 1.25f;
    private const float REMOTE_DEPOSIT_MAX_DURATION = 1.4f;
    // 플레이어 납품에서 밀린 발사를 한 번에 따라잡는 최대 시간(OffroadContainer.MAX_FLY_CATCHUP과 동일).
    private const float MAX_FLY_CATCHUP = 0.1f;
    private LogItemData arrivalDataBuffer = new LogItemData();

    [Header("Get/Out 아이템 사운드")]
    [SerializeField] private float depositPitchStep = 0.05f; // 컨테이너에 연속으로 넣을 때마다 GetItem 피치가 오르는 정도
    [SerializeField] private float depositVolumeBoostMax = 1.3f; // 피치가 최대(1.5)에 도달했을 때의 볼륨 배율
    // 마지막 납품 이후 이 시간(초) 동안 추가 납품이 없으면 다음 납품 시점에 피치를 초기화한다.
    // 플레이어의 물리적 콜라이더 Exit(트리거 경계에서의 미세한 흔들림 등)에 의존하지 않도록,
    // "흐름이 끊겼다"는 판정을 실제 납품 간격 기준으로 바꾼 것이다.
    [SerializeField] private float depositPitchResetTimeout = 1f;
    private const float DEPOSIT_PITCH_MIN = 1.0f;
    private const float DEPOSIT_PITCH_MAX = 1.5f;
    private float currentDepositPitch = DEPOSIT_PITCH_MIN;
    private float lastDepositPitchTime = -999f;

    private CustomSortable customSortable;

    [SerializeField] private Sprite noLogSprite;
    [SerializeField] private Sprite fewLogSprite;
    [SerializeField] private Sprite MiddleLogSprite;
    [SerializeField] private Sprite ManyLogSprite;

    // 캐릭터가 이 컨테이너로 납품하는 속도 배율(ItemTransferSpeedUP 스킬). 적용되는 곳은
    // 납품 경로뿐이며, 제재소가 원목을 꺼내가는 주기에는 곱하지 않는다.
    // 이유는 GetEffectiveTransferInterval()의 주석 참고.
    public float itemTransferSpeedMul = 1f;
    private PercentAccumulator itemTransferSpeedAccum;

    private MapType mapType;

    // LogCutter.GetSoundVolume()과 동일한 규칙: 마을이 아니면(=던전에 있는 동안 배경에서 계속
    // 납품이 진행되는 상태) 납품 사운드도 재생하지 않는다.
    public void SetMapType(MapType _mapType)
    {
        mapType = _mapType;
    }

    private float GetSoundVolume()
    {
        return mapType == MapType.Town ? 1f : 0f;
    }

    public void Initialize(InputManager _inputManager, LogItemPoolingManager logItemPoolingManager)
    {
        if (itemDataPool == null) itemDataPool = new ItemDataPool(CreateItemData);

        inputManager = _inputManager;
        logItemPoolManager = logItemPoolingManager;

        customSortable = GetComponent<CustomSortable>();
        customSortable.Initialize(transform);
        customSortable.SetSortingGroup(GetComponent<SortingGroup>());

        // 시각적 효과를 위한 트랜스폼 캐싱
        sr = boxSpriteRenderer != null ? boxSpriteRenderer : GetComponent<SpriteRenderer>();
        col = GetComponent<Collider2D>();

        // 둘 다 오류 없이 조용히 틀어지는 설정이라 여기서 알린다(boxSpriteRenderer 주석 참고).
        if (sr == null)
        {
            Debug.LogWarning($"[LogContainer] 상자 그림 SpriteRenderer를 찾지 못했습니다. 적재량에 따라 상자 스프라이트가 바뀌지 않습니다. Box Sprite Renderer를 지정하세요. ({name})", this);
        }

        if (visualTransform != null && transform.IsChildOf(visualTransform))
        {
            Debug.LogWarning($"[LogContainer] 짜부 연출 대상(Visual Transform '{visualTransform.name}')이 상호작용 콜라이더를 함께 움직입니다. 원목이 박힐 때마다 상호작용 범위가 출렁여 가방이 열렸다 닫힐 수 있으니, 상자 그림만 담은 자식을 지정하세요. ({name})", this);
        }

        if (extraVisualTransforms != null)
        {
            for (int i = 0; i < extraVisualTransforms.Length; i++)
            {
                if (extraVisualTransforms[i] != null && transform.IsChildOf(extraVisualTransforms[i]))
                {
                    Debug.LogWarning($"[LogContainer] 짜부 연출 대상(Extra Visual Transforms '{extraVisualTransforms[i].name}')이 상호작용 콜라이더를 함께 움직입니다. 그림만 담은 트랜스폼을 지정하세요. ({name})", this);
                }
            }
        }
        if (outLineObject != null)
        {
            outlineSr = outLineObject.GetComponent<SpriteRenderer>();
            if (outlineSr == null)
            {
                outlineSr = outLineObject.GetComponentInChildren<SpriteRenderer>();
            }
        }

        transferWait = new WaitForSeconds(transferInterval);
        lastTransferTime = -transferInterval;
        lastOutputTime = -transferInterval; // 초기화 시 즉시 실행 가능하도록 설정

        // 1. 슬롯 리스트 최대 개수(SYSTEM_VAR.MAX_INVENTORY_CNT)만큼 미리 생성
        if (containerSlots.Count < SYSTEM_VAR.MAX_INVENTORY_CNT)
        {
            int needCount = SYSTEM_VAR.MAX_INVENTORY_CNT - containerSlots.Count;
            for (int i = 0; i < needCount; i++)
            {
                containerSlots.Add(new InventorySlot());
            }
        }

        // 2. 모든 슬롯(최대 개수)의 데이터들을 풀로 반환하고 슬롯 초기화
        for (int i = 0; i < containerSlots.Count; i++)
        {
            if (containerSlots[i].itemData is ItemData data)
            {
                itemDataPool.Release(data);
            }
            containerSlots[i].Setup(null, 0);
        }

        // 3. 모든 아이템 타입에 대해 풀 미리 생성
        itemDataPool.WarmAll();

        BindEvents();
        UpdateSprite();
    }

    public void SetCharTransform(Transform _transform)
    {
        charTransform = _transform;
    }

    public void Release()
    {
        ReleaseEvents();
    }

    private void OnDisable()
    {
        // GameObject 비활성화 시 진행 중이던 슬롯 코루틴(TransferOneSlotVisualRoutine)은 finally
        // 없이 중단되어 transferringSlots에 유령 항목이 남을 수 있다. 재활성화 후 TransferRoutine의
        // 직렬화 대기(while transferringSlots.Count > 0)가 영구 정지하거나, 스테일 transferCoroutine
        // 핸들 때문에 전송이 아예 재시작되지 않는 것을 방지하기 위해 여기서 정리한다.
        // (OffroadContainer.ResetState의 transferringSlots.Clear()와 동일한 방어.)
        transferringSlots.Clear();
        transferCoroutine = null;
        currentDepositPitch = DEPOSIT_PITCH_MIN;
        lastDepositPitchTime = -999f;
    }

    public void DI_Inventory(IInventory _inventory)
    {
        characterInventory = _inventory;
        characterInventoryManager = _inventory as InventoryManager;
    }

    private void Update()
    {
        UpdateFlyingItems(Time.deltaTime);
        UpdateBounce(Time.deltaTime);

        // 자동 출고 타이머는 더 이상 여기서 돌리지 않는다. 각 LogProcessLine이
        // LogProcessingManager를 통해 자기만의 타이머로 독립적으로 TakeFirstItem()을
        // 호출해 원목을 가져간다(라인별 진입 간격이 다른 라인 상태에 영향받지 않도록).
        if (customSortable != null)
            customSortable.SetHeight(0f);
    }

    /// <summary>
    /// 라인이 하나라도 꺼내갈 수 있는 원목이 남아있는지 확인합니다(실제로 꺼내지는 않음).
    /// </summary>
    public bool HasAvailableItem()
    {
        for (int i = 0; i < currentSlotCount; i++)
        {
            if (containerSlots[i].itemData != null && containerSlots[i].count > 0)
                return true;
        }
        return false;
    }

    /// <summary>
    /// 출고 간격(배율 1 기준). 각 라인이 자기 타이머를 이 간격과 비교해
    /// TakeFirstItem() 호출 시점을 판단한다.
    ///
    /// [itemTransferSpeedMul을 여기에 곱하지 않는다 - 되돌리지 마십시오]
    /// 이 값은 <b>제재소가 컨테이너에서 원목을 꺼내오는 주기</b>다. 캐릭터가 컨테이너로 넣는
    /// 속도와는 다른 축이며, ItemTransferSpeedUP 스킬은 <b>넣는 쪽만</b> 빠르게 하는 것이 의도다.
    ///
    /// 예전엔 여기에도 itemTransferSpeedMul이 곱해져 있었다. 그러면 "아이템 전송 속도" 스킬
    /// 하나가 제재소 공급 속도까지 함께 올려서, 5레벨(amount 20 x 5 = +100%)이면 반출 주기가
    /// 1.0초에서 0.5초로 줄었다. 라인을 하나 더 여는 ProcessLineExpand(30만원)와 비슷한 효과를
    /// 10만원에 얻는 셈이라 의도와 달랐다.
    ///
    /// itemTransferSpeedMul이 적용되어야 하는 곳은 <b>캐릭터 납품 경로뿐</b>이다:
    ///   TransferRoutine의 transferSlotInterval 대기 / TransferOneSlotVisualRoutine의 FLY_INTERVAL.
    /// (NPCTransferRoutine에도 남아 있지만 운반 NPC를 쓰지 않기로 해 실행되지 않는다)
    ///
    /// 가공 콤보 배속(LogProcessorSpeedUp)도 여기서 나누지 않는다. LogProcessingManager가 라인
    /// 타이머를 배율만큼 빨리 돌려 반영한다(벨트와 같은 "라인 시간"). 간격을 배율로 나누면 스택이
    /// 오르는 순간 이미 쌓인 경과시간이 줄어든 간격을 넘어 원목이 바로 튀어나와 벨트 위에서 겹쳤다.
    ///
    /// 컨베이어 특성(ConveyorSpeed) 배율은 여기서 곱하지 않고 LogProcessingManager가 라인별로
    /// 나눈다(GetLineSupplyInterval). 벨트 속도에 출고 주기가 반비례해야 벨트 위 원목 간격이
    /// 일정하게 유지되며, 라인 타이머가 절단 중에는 멈추므로 처리량이 절단 시간 아래로는
    /// 내려가지 않아 라인 증설의 가치를 깎지 않는다.
    /// </summary>
    public float GetEffectiveTransferInterval()
    {
        return transferInterval;
    }

    private void LateUpdate()
    {
        if (customSortable != null)
            customSortable.ManualLateUpdate();
    }

    private void UpdateFlyingItems(float _deltaTime)
    {
        for (int i = flyingItems.Count - 1; i >= 0; i--)
        {
            var flyingData = flyingItems[i];
            LogItem item = flyingData.item;
            item.ManualUpdate(_deltaTime);

            if (item.MoveState != ItemMoveState.Transferring)
            {
                // 도착 연출 완료 (Scale 0 시점) - 실제 데이터 커밋은 여기서 한다(발사 시점엔
                // CanAddItemByData의 pendingCount로만 반영됨).
                arrivalDataBuffer.itemType = item.itemType;
                arrivalDataBuffer.sprite = item.sprite;
                arrivalDataBuffer.color = item.color;
                arrivalDataBuffer.treeType = item.treeType;
                arrivalDataBuffer.logState = item.logState;

                AddItemByData(arrivalDataBuffer, item.logState);

                // 묶음의 첫 원목이 같은 프레임에 이미 피드백을 냈다.
                if (!flyingData.bMuteFeedback)
                {
                    TriggerBounce();

                    if (flyingData.fromCharacter)
                    {
                        CameraMoveController.Instance?.ShakeCamera(1f, 0.08f);

                        // 원목이 상자에 박히는 순간. fromCharacter 가드가 곧 "캐릭터가 넣은 것"이라,
                        // 벌목 NPC가 납품하는 동안에는 울리지 않는다.
                        // 0.075초 간격으로 연달아 들어오므로 연속 전용(약한) 파형을 쓴다.
                        Rumble.Play(EHapticEvent.ItemStream);
                    }

                    // 마지막 납품 이후 depositPitchResetTimeout(초)가 넘게 흘렀다면 그 사이 흐름이
                    // 실제로 끊긴 것으로 보고 피치를 초기화한다(콜라이더 Exit 이벤트에 의존하지 않음).
                    if (Time.time - lastDepositPitchTime > depositPitchResetTimeout)
                    {
                        currentDepositPitch = DEPOSIT_PITCH_MIN;
                    }
                    lastDepositPitchTime = Time.time;

                    // 컨테이너에 연속으로 넣을수록 피치/볼륨이 1.0~1.5 범위에서 선형으로 올라간다.
                    float depositT = (currentDepositPitch - DEPOSIT_PITCH_MIN) / (DEPOSIT_PITCH_MAX - DEPOSIT_PITCH_MIN);
                    float depositVolumeMul = Mathf.Lerp(1f, depositVolumeBoostMax, depositT);
                    Sound.Play(SoundID.GetItem, transform.position, depositVolumeMul * GetSoundVolume(), true, currentDepositPitch);
                    currentDepositPitch = Mathf.Clamp(currentDepositPitch + depositPitchStep, DEPOSIT_PITCH_MIN, DEPOSIT_PITCH_MAX);
                }

                logItemPoolManager.ReturnLogItem(item);
                flyingItems.RemoveAt(i);
            }
        }
    }

    private void TriggerBounce()
    {
        bounceTime = 0f;
    }

    private void UpdateBounce(float _deltaTime)
    {
        if (bounceTime >= BOUNCE_DURATION)
        {
            SetBounceScale(Vector3.one);
            return;
        }

        bounceTime += _deltaTime;
        float t = bounceTime / BOUNCE_DURATION;

        // 진폭을 0.4로 키우고 감쇠를 3f로 늦춰 더 찰진 느낌 부여
        float curve = Mathf.Sin(t * Mathf.PI * 3f) * Mathf.Exp(-t * 4f) * 0.25f;

        // X축 확대 시 Y축 축소 (Squash & Stretch)
        SetBounceScale(new Vector3(1f + curve, 1f - curve, 1f));
    }

    private void SetBounceScale(Vector3 _scale)
    {
        if (visualTransform != null && visualTransform.localScale != _scale)
            visualTransform.localScale = _scale;

        if (extraVisualTransforms == null) return;

        for (int i = 0; i < extraVisualTransforms.Length; i++)
        {
            if (extraVisualTransforms[i] != null && extraVisualTransforms[i].localScale != _scale)
                extraVisualTransforms[i].localScale = _scale;
        }
    }

    private ItemData CreateItemData(ItemType _type)
    {
        switch (_type)
        {
            case ItemType.Log:
                var logData = new LogItemData();
                logData.itemType = _type;
                return logData;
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

    public List<InventorySlot> GetContainerSlots()
    {
        return containerSlots;
    }

    private void InteractionKeyPressed()
    {
        if (!bCanInteract || characterInventory == null) return;

        if (transferCoroutine == null)
        {
            transferCoroutine = StartCoroutine(TransferRoutine());
        }
    }

    private IEnumerator TransferRoutine()
    {
        while (true)
        {
            // 이전 전송으로부터 인터벌이 지날 때까지 대기 (연타 대응)
            while (Time.time - lastTransferTime < (transferSlotInterval / Mathf.Max(0.01f, itemTransferSpeedMul)))
            {
                yield return null;
            }

            // 현재 전송 중인 슬롯이 있다면 완료될 때까지 대기 (OffroadContainer.TransferAllItemsRoutine과
            // 동일하게, 슬롯 하나의 전송이 모두 끝나야 다음 슬롯을 시작하도록 직렬화)
            while (transferringSlots.Count > 0)
            {
                yield return null;
            }

            if (!TryTransferOneItem())
            {
                break;
            }

            // 방금 시작한 슬롯의 전송이 끝날 때까지 대기
            while (transferringSlots.Count > 0)
            {
                yield return null;
            }
        }

        transferCoroutine = null;
    }

    private bool TryTransferOneItem()
    {
        if (!bCanInteract || characterInventory == null) return false;

        // 운반 상자 납품(OffroadContainer.TryTransferOneSlot)과 같은 순서로 고른다: 보석 먼저, 그 다음 개당 가치
        // 높은 순, 같으면 많이 쌓인 순. 슬롯 순서대로 넣으면 비운 앞 칸에 나중에 주운 싼 원목이 먼저 들어가
        // 제재소에서도 먼저 가공되고, 보관함이 가득 차면 비싼 원목이 가방에 남는다.
        InventorySlot bestSlot = null;
        LogItemData bestData = null;
        long bestUnitValue = LogValue.NONE;
        int bestCount = 0;

        var charSlots = characterInventory.inventorySlots;
        for (int i = 0; i < characterInventory.currentSlotCnt; i++)
        {
            if (charSlots[i] is InventorySlot charSlot && charSlot.itemData != null && charSlot.count > 0)
            {
                // 이미 전송 중인 슬롯이면 건너뛰기
                if (transferringSlots.Contains(charSlot)) continue;

                if (!(charSlot.itemData is LogItemData logSourceData)) continue;

                // 넣을 자리가 없는 슬롯은 여기서 걸러낸다(OffroadContainer.TryTransferOneSlot과 동일).
                // 이 검사를 빼면 컨테이너가 가득 찼을 때 TransferOneSlotVisualRoutine이 첫 CanAddItemByData
                // 에서 곧바로 break되어 yield 없이 동기적으로 끝나버리는데, TryTransferOneItem은 그래도
                // true를 반환하므로 TransferRoutine의 while(true)가 한 프레임 안에서 무한히 도는 문제가
                // 생긴다(transferSlotInterval=0이라 상단 대기 루프도 yield하지 않음).
                // 또한 가치가 높은 슬롯이 가득 차 못 들어가도 다른 나무종류 슬롯은 계속 전송할 수 있게 된다.
                if (!CanAddItemByData(logSourceData)) continue;

                long unitValue = LogValue.GetUnitValue(logSourceData.treeType, logSourceData.logState);
                if (OffroadContainer.IsTransferredBefore(logSourceData, unitValue, charSlot.count, bestData, bestUnitValue, bestCount))
                {
                    bestSlot = charSlot;
                    bestData = logSourceData;
                    bestUnitValue = unitValue;
                    bestCount = charSlot.count;
                }
            }
        }

        if (bestSlot == null) return false;

        // 해당 슬롯 전송 시작
        StartCoroutine(TransferOneSlotVisualRoutine(bestSlot));
        lastTransferTime = Time.time;
        return true;
    }

    private IEnumerator TransferOneSlotVisualRoutine(InventorySlot _charSlot)
    {
        transferringSlots.Add(_charSlot);
        int transferGeneration = playerTransferGeneration;

        try
        {
            LogItemData sourceData = _charSlot.itemData as LogItemData;
            // 시작 시점의 개수를 스냅샷으로 떠서 루프 조건으로 쓰지 않는다 - 외부에서 이 슬롯을 동시에
            // 비우면(인벤토리 전량 이관/유실 경로) 이미 빈 슬롯에 TakeOneItem()을 계속 부르게 되는데,
            // TakeOneItem()은 실패를 알리지 않고 기본값만 돌려주므로 존재하지 않는 아이템이 날아가
            // 착지 시점에 커밋된다(복제). OffroadContainer.TransferOneSlotVisualRoutine과 동일한 방어.
            //
            // 발사 간격은 WaitForSeconds 대신 "다음 발사 예정 시각" 누적으로 맞춘다 - FPS에 따라 전송
            // 속도가 달라지던 문제. 이유는 OffroadContainer.TransferOneSlotVisualRoutine 주석 참고.
            //
            // 배율 200% 위에서는 간격을 더 줄이지 않고 한 번에 여러 개(묶음)를 같이 내보낸다(TransferBurstPacer).
            // 묶음의 첫 원목이 막히면 여기서 끝내고, 둘째부터 막히면 묶음만 끝낸 뒤 한 간격 뒤 다음 묶음의 첫 원목에서
            // 다시 판정한다(OffroadContainer.TransferOneSlotVisualRoutine과 같음).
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

                    if (_charSlot.count <= 0) { bStopTransfer = bLead; break; }

                    // CancelPlayerTransfer()로 끊긴 슬롯은 남은 개수를 더 발사하지 않는다(이미 발사된 것은 그대로 착지).
                    if (transferGeneration != playerTransferGeneration) { bStopTransfer = bLead; break; }

                    // 컨테이너가 꽉 찼는지 매번 체크 (비행 중인 아이템까지 고려)
                    if (!CanAddItemByData(sourceData)) { bStopTransfer = bLead; break; }

                    LaunchDepositItem(_charSlot, sourceData, burstIndex, burstCount);
                }

                if (bStopTransfer) break;

                // 간격은 TransferBurstPacer.GetInterval과 같은 값이지만 함수로 받지 않고 식 안에서 바로 나눈다 - 에디터 Mono는
                // 식 안의 float 나눗셈을 double 정밀도로 계산해서, float를 돌려받으면 배율 200% 이하에서도 예전과 마지막 자리가 달라진다.
                nextFireTime = System.Math.Max(nextFireTime, Time.timeAsDouble - MAX_FLY_CATCHUP) + FLY_INTERVAL / Mathf.Min(Mathf.Max(0.01f, itemTransferSpeedMul), TransferBurstPacer.MaxVisualSpeedMul);
            }

            // 슬롯이 비었다면 정리
            if (_charSlot.count == 0)
            {
                if (characterInventoryManager != null)
                {
                    characterInventoryManager.ItemDeleted(_charSlot);
                }
                else if (characterInventory is LogContainer container)
                {
                    container.ItemDeleted(_charSlot);
                }
            }
        }
        finally
        {
            transferringSlots.Remove(_charSlot);
        }
    }

    /// <summary>
    /// TransferOneSlotVisualRoutine의 원목 한 개 발사(가방 -> 보관함). 자리 판정은 부른 쪽이 끝낸 상태다.
    /// _burstIndex/_burstCount는 묶음 발사(TransferBurstPacer) 안의 순서다: 발사 효과음과 착지 피드백은 첫 원목만 내고,
    /// 궤적 무작위 값(가로·세로 흔들림, 높이)은 범위를 묶음 개수만큼 나눠 원목끼리 겹쳐 보이지 않게 한다.
    /// 묶음이 1개면 예전 한 개 발사와 같은 순서로 같은 무작위 함수를 부른다.
    /// </summary>
    private void LaunchDepositItem(InventorySlot _charSlot, LogItemData _sourceData, int _burstIndex, int _burstCount)
    {
        bool bLead = _burstIndex == 0;

        LogState takenState = _charSlot.TakeOneItem();
        if (bLead)
        {
            Sound.PlayUI(SoundID.OutItem);
        }

        if (characterInventoryManager != null)
        {
            characterInventoryManager.ItemRemoved();
        }

        // 컨테이너로의 실제 데이터 커밋은 착지 시점(UpdateFlyingItems)에 한다. 발사 시점엔
        // CanAddItemByData의 pendingCount 계산에 이 날아가는 아이템이 반영되어, 다른 조합이
        // 같은 빈 슬롯을 이중으로 예약하는 것을 막아준다.

        // 시각적 비행 아이템 생성
        LogItemData visualData = new LogItemData
        {
            treeType = _sourceData.treeType,
            logState = takenState,
            color = _sourceData.color
        };

        LogItem flyingItem = logItemPoolManager.GetLogItem(visualData);
        flyingItem.SetFlyingItemSortingLayer();
        flyingItem.IsDropItem(false);

        Vector3 start = charTransform != null ? charTransform.position : transform.position;
        Vector3 end = inputTransform != null ? inputTransform.position : transform.position;

        // 궤적 jitter를 대폭 줄여서 포물선 형태가 뭉개지지 않도록 수정
        // 묶음끼리는 가로는 앞에서부터, 세로와 높이는 뒤에서부터 칸을 나눠 서로 엇갈리게 한다.
        int reverseIndex = _burstCount - 1 - _burstIndex;
        Vector3 trajectoryJitter = new Vector3(TransferBurstPacer.Range(-0.3f, 0.0f, _burstIndex, _burstCount), TransferBurstPacer.Range(-0.2f, 0.0f, reverseIndex, _burstCount), 0f);

        // 회전 속도 및 방향 결정 (빠르지 않게: 90~270도/s 정도)
        float rotationSpeed = UnityEngine.Random.Range(90f, 270f) * (UnityEngine.Random.value > 0.5f ? 1f : -1f);

        flyingItem.transform.position = start;

        // 전용 전송 메서드 호출 (시점, 종점, 높이, 시간, 궤적 지터, 회전 속도)
        // 비행 시간은 OffroadContainer와 동일하게 0.5초 고정.
        flyingItem.TransferLaunch(start, end, TransferBurstPacer.Range(0.8f, 1.2f, reverseIndex, _burstCount), UnityEngine.Random.Range(0.5f, 0.5f), trajectoryJitter, rotationSpeed);
        flyingItems.Add(new FlyingTransferItem { item = flyingItem, fromCharacter = true, bMuteFeedback = !bLead });

        ContainerUpdatedEvent?.Invoke();
    }

    // 로그를 실제로 슬롯에 커밋하는 시점이 착지 시점(UpdateFlyingItems)이므로, 아직 도착하지 않고
    // 날아오는 중인 물량까지 감안해야 한다. 단순히 "빈 슬롯 용량을 전부 더한 합"과 비교하면, 서로
    // 다른 조합(캐릭터가 넣는 것 + 운반 NPC가 넣는 것 등)이 같은 빈 슬롯 하나를 향해 거의 동시에
    // 발사됐을 때 둘 다 "빈 슬롯 있음"으로 통과해버려 나중에 착지하는 쪽이 갈 곳을 잃는다(증발).
    // 그래서 이미 확보된(같은 종류) 슬롯 여유로 충분한지 먼저 보고, 부족하면 "물리적으로 남은 빈
    // 슬롯 수"와 "이미 빈 슬롯을 예약 중인 서로 다른 종류의 개수"를 정확히 비교한다. 단순 불리언
    // (다른 종류가 하나라도 있으면 무조건 거절)으로 하면 빈 슬롯이 2개 있어도 하나가 불필요하게
    // 거절당해, 운반 NPC가 그 세션에 하나도 못 넣어서 재시도 없이 멈추는 상황을 실제보다 더 자주
    // 유발할 수 있다.
    private bool CanAddItemByData(ItemData _sourceData)
    {
        return GetAcceptableCountByData(_sourceData) > 0;
    }

    // CanAddItemByData의 계산 본체. 이 조합을 지금 더 받을 수 있는 개수(날아오는 중인 물량 반영)를 돌려준다.
    private int GetAcceptableCountByData(ItemData _sourceData)
    {
        if (!(_sourceData is LogItemData logSource)) return 0;

        int matchingExistingSpace = 0;
        int emptySlotCount = 0;
        for (int i = 0; i < currentSlotCount; i++)
        {
            if (containerSlots[i].itemData == null)
            {
                emptySlotCount++;
            }
            else if (IsSameItemByData(_sourceData, containerSlots[i].itemData))
            {
                int remaining = maxItemsPerSlot - containerSlots[i].totalCount;
                if (remaining > 0) matchingExistingSpace += remaining;
            }
        }

        int pendingSameType = 0;
        int emptySlotsReservedByOthers = 0;
        for (int i = 0; i < flyingItems.Count; i++)
        {
            var flyingData = flyingItems[i];
            LogItem itemI = flyingData.item;
            
            // LogContainer의 flyingItems는 전부 "이 컨테이너로 들어오는 중"인 항목뿐이다
            // (여기서 밖으로 꺼내가는 경로는 없음).
            if (itemI.itemType != ItemType.Log) continue;

            if (itemI.logState == logSource.logState && itemI.treeType == logSource.treeType)
            {
                pendingSameType++;
                continue;
            }

            // 다른 조합은 첫 등장에서 한 번만 처리한다.
            bool alreadyCounted = false;
            for (int j = 0; j < i; j++)
            {
                var itemJ = flyingItems[j].item;
                if (itemJ.itemType == ItemType.Log &&
                    itemJ.logState == itemI.logState &&
                    itemJ.treeType == itemI.treeType)
                {
                    alreadyCounted = true;
                    break;
                }
            }
            if (alreadyCounted) continue;

            // 이 다른 조합이 실제로 몇 칸의 빈 슬롯을 필요로 하는지 계산한다. 대기 물량 중 "이미
            // 확보된(같은 조합) 슬롯 여유"로 흡수되고 남은 초과분만 빈 슬롯으로 넘어가며, 그 초과분을
            // 슬롯당 최대 용량으로 나눠 올림한 값이 필요한 빈 슬롯 수다. (조합당 무조건 1칸으로만 세면,
            // 한 조합이 대량이라 빈 슬롯을 여러 칸 점유하는 경우를 놓쳐, 내가 초과 발사되고 나중에
            // 착지하는 쪽이 갈 곳을 잃는 증발 버그가 생긴다.)
            int otherPending = 0;
            for (int k = i; k < flyingItems.Count; k++)
            {
                var itemK = flyingItems[k].item;
                if (itemK.itemType == ItemType.Log &&
                    itemK.logState == itemI.logState &&
                    itemK.treeType == itemI.treeType)
                {
                    otherPending++;
                }
            }

            int otherExistingSpace = 0;
            for (int s = 0; s < currentSlotCount; s++)
            {
                if (containerSlots[s].itemData is LogItemData otherSlotData &&
                    otherSlotData.logState == itemI.logState &&
                    otherSlotData.treeType == itemI.treeType)
                {
                    int remaining = maxItemsPerSlot - containerSlots[s].totalCount;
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

        return Mathf.Max(0, totalCapacity - pendingSameType);
    }

    private void AddItemByData(ItemData _sourceData, LogState _state)
    {
        if (_sourceData == null) return;

        // 1. 현재 활성화된 슬롯 범위 내에서 기존 슬롯 확인 (중첩 가능하고 공간이 있는지)
        for (int i = 0; i < currentSlotCount; i++)
        {
            if (containerSlots[i].itemData != null &&
                containerSlots[i].totalCount < maxItemsPerSlot &&
                IsSameItemByData(_sourceData, containerSlots[i].itemData))
            {
                containerSlots[i].AddCountByState(_state, (_sourceData as LogItemData)?.treeType ?? TreeType.None);
                ItemAddedEvent?.Invoke();
                ContainerUpdatedEvent?.Invoke();
                return;
            }
        }

        // 2. 현재 활성화된 슬롯 범위 내에서 빈 슬롯을 찾아 추가
        for (int i = 0; i < currentSlotCount; i++)
        {
            if (containerSlots[i].itemData == null)
            {
                ItemData newData = itemDataPool.Get(_sourceData.itemType);
                if (newData != null)
                {
                    // 데이터 복사
                    newData.itemType = _sourceData.itemType;
                    newData.sprite = _sourceData.sprite;
                    newData.color = _sourceData.color;

                    if (newData is LogItemData newLogData && _sourceData is LogItemData sourceLogData)
                    {
                        newLogData.treeType = sourceLogData.treeType;
                        newLogData.logState = _state;
                    }

                    containerSlots[i].Setup(newData, 0);
                    containerSlots[i].AddCountByState(_state, (_sourceData as LogItemData)?.treeType ?? TreeType.None);
                    ItemAddedEvent?.Invoke();
                    ContainerUpdatedEvent?.Invoke();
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

#if UNITY_EDITOR
    private void DebugLogCharacterInventory()
    {
        if (characterInventory == null || bDebug == false) return;

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("<color=cyan>--- Character Inventory Status ---</color>");
        var slots = characterInventory.inventorySlots;
        for (int i = 0; i < characterInventory.currentSlotCnt; i++)
        {
            var slot = slots[i];
            if (slot.itemData != null && slot.count > 0)
            {
                if (slot.itemData is LogItemData logData)
                {
                    sb.AppendFormat("Slot[{0}]: {1} Log (Total: {2})\n", i, logData.logState, slot.count);

                    // 각 나무 종류별 상세 수량 정보 출력
                    var treeCounts = slot.treeTypeCounts;
                    for (int j = 0; j < treeCounts.Length; j++)
                    {
                        if (treeCounts[j].count > 0)
                        {
                            sb.AppendFormat("  - {0}: {1}\n", treeCounts[j].treeType, treeCounts[j].count);
                        }
                    }
                }
                else
                {
                    sb.AppendFormat("Slot[{0}]: {1} x{2}\n", i, slot.itemData.itemType, slot.count);
                }
            }
        }
        Debug.Log(sb.ToString());
    }
#endif

    private void InteractionKeyCanceled()
    {
        if (transferCoroutine != null)
        {
            StopCoroutine(transferCoroutine);
            transferCoroutine = null;
        }
    }

    /// <summary>
    /// 플레이어 납품을 그 자리에서 끊는다(마을에서 차량 탑승 시).
    /// transferCoroutine만 멈추면 이미 시작된 TransferOneSlotVisualRoutine은 슬롯이 빌 때까지 계속 발사하므로,
    /// 세대 값을 올려 그 루프도 다음 발사 전에 빠져나오게 한다. 이미 발사된 원목은 flyingItems에서 정상 착지한다.
    /// </summary>
    public void CancelPlayerTransfer()
    {
        playerTransferGeneration++;

        if (transferCoroutine != null)
        {
            StopCoroutine(transferCoroutine);
            transferCoroutine = null;
        }
    }

    private void BindEvents()
    {
        inputManager.inputReader.InteractionKeyPressedEvent -= InteractionKeyPressed;
        inputManager.inputReader.InteractionKeyPressedEvent += InteractionKeyPressed;

        inputManager.inputReader.InteractionKeyCanceledEvent -= InteractionKeyCanceled;
        inputManager.inputReader.InteractionKeyCanceledEvent += InteractionKeyCanceled;

        ContainerUpdatedEvent -= UpdateSprite;
        ContainerUpdatedEvent += UpdateSprite;
    }

    private void ReleaseEvents()
    {
        inputManager.inputReader.InteractionKeyCanceledEvent -= InteractionKeyCanceled;
        inputManager.inputReader.InteractionKeyPressedEvent -= InteractionKeyPressed;
        ContainerUpdatedEvent -= UpdateSprite;
    }

    private void UpdateSprite()
    {
        if (sr == null) return;

        int totalLogCount = 0;
        for (int i = 0; i < containerSlots.Count; i++)
        {
            if (containerSlots[i] != null)
            {
                totalLogCount += containerSlots[i].count;
            }
        }

        Sprite targetSprite = null;
        if (totalLogCount >= 16)
        {
            targetSprite = ManyLogSprite;
        }
        else if (totalLogCount >= 6)
        {
            targetSprite = MiddleLogSprite;
        }
        else if (totalLogCount >= 1)
        {
            targetSprite = fewLogSprite;
        }
        else
        {
            targetSprite = noLogSprite;
        }

        sr.sprite = targetSprite;
        if (outlineSr != null)
        {
            outlineSr.sprite = targetSprite;
        }
    }

    private void UpdateInteractState()
    {
        bool currentState = bCanReach && bPhysicalOverlapped;
        if (currentState != bLastInteractState)
        {
            bLastInteractState = currentState;
            bCanInteract = currentState;
            InteractStateEvent?.Invoke(currentState);
            outLineObject.SetActive(currentState);

            if (!currentState)
            {
                if (transferCoroutine != null)
                {
                    StopCoroutine(transferCoroutine);
                    transferCoroutine = null;
                }
            }
        }
    }

    public void SetCanReach(bool _bCanReach)
    {
        bCanReach = _bCanReach;
        UpdateInteractState();
    }

    private void OnTriggerEnter2D(Collider2D _other)
    {
        if (_other.CompareTag(PLAYER_TAG))
        {
            bPhysicalOverlapped = true;
            UpdateInteractState();
        }
    }

    private void OnTriggerStay2D(Collider2D _other)
    {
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
            UpdateInteractState();
        }
    }

    public Transform GetTransform()
    {
        return transform;
    }

    /// <summary>
    /// 주어진 월드 좌표가 이 컨테이너의 실제 충돌 반경(collider) 안에 들어와 있는지 확인합니다.
    /// 운반 NPC가 길찾기로 이 컨테이너를 향해 이동하다가 이 반경에 들어오는 순간 납품을 시작한다.
    /// </summary>
    public bool IsWithinInteractRadius(Vector3 _worldPos)
    {
        if (col == null) return false;
        return col.OverlapPoint(_worldPos);
    }

    /// <summary>
    /// 운반 NPC(OffroadPorterNPC 등)가 로그를 이 컨테이너에 직접 납품할 때 사용하는 공개 API.
    /// 슬롯 데이터는 착지 시점(UpdateFlyingItems)에 커밋된다. 발사 시점엔 CanAddItemByData의
    /// pendingCount 계산이 이미 발사된 물량을 반영하므로, 서로 다른 조합이 같은 빈 슬롯을 동시에
    /// 예약해서 나중에 착지하는 쪽 데이터가 사라지는 문제는 생기지 않는다.
    /// </summary>
    public bool TryDepositLogItemVisual(LogItemData _sourceData, Vector3 _fromWorldPos, LogState _state)
    {
        LogItemData visualData = new LogItemData
        {
            // itemType을 반드시 원본과 동일하게(Log) 세팅해야 한다. 빼먹으면 기본값 None이 되어
            // CanAddItemByData 내부 IsSameItemByData의 itemType 비교에서 기존 슬롯과 절대 매칭되지
            // 않아, 실제로는 기존 슬롯에 자리가 있는데도 새 빈 슬롯이 필요하다고 오판한다.
            itemType = _sourceData.itemType,
            treeType = _sourceData.treeType,
            logState = _state,
            color = _sourceData.color
        };

        // 잭팟 등으로 _state가 _sourceData.logState와 달라질 수 있으므로, 공간 체크도 실제로
        // 착지할 상태(visualData) 기준으로 해야 서로 다른 슬롯 조합끼리 용량이 어긋나지 않는다.
        if (!CanAddItemByData(visualData)) return false;

        LogItem flyingItem = logItemPoolManager.GetLogItem(visualData);
        flyingItem.SetFlyingItemSortingLayer();
        flyingItem.IsDropItem(false);

        Vector3 end = inputTransform != null ? inputTransform.position : transform.position;

        Vector3 dir = (end - _fromWorldPos).normalized;
        if (dir == Vector3.zero) dir = Vector3.up;
        Vector3 normal = new Vector3(-dir.y, dir.x, 0f);
        float arcPower = UnityEngine.Random.Range(-0.3f, 0.3f);
        Vector3 trajectoryJitter = normal * arcPower;

        float rotationSpeed = UnityEngine.Random.Range(90f, 270f) * (UnityEngine.Random.value > 0.5f ? 1f : -1f);

        flyingItem.transform.position = _fromWorldPos;
        flyingItem.TransferLaunch(_fromWorldPos, end, UnityEngine.Random.Range(0.8f, 1.2f), UnityEngine.Random.Range(0.5f, 0.7f), trajectoryJitter, rotationSpeed);
        flyingItems.Add(new FlyingTransferItem { item = flyingItem, fromCharacter = false });

        ContainerUpdatedEvent?.Invoke();

        return true;
    }

    /// <summary>
    /// 원격 운반 서비스(운반 상자 -> 이 보관함)용 납품. 캐릭터가 넣을 때(TransferOneSlotVisualRoutine)와 같은
    /// 포물선으로 날아와 착지하고, 착지 시점에 커밋된다. 출발점이 캐릭터 대신 _fromWorldPos(운반 상자)이고,
    /// 상자가 보관함에서 멀리 떨어져 있어 포물선 높이(_height)는 호출하는 쪽이 정한다.
    /// 캐릭터가 넣은 것이 아니므로 착지 때 카메라 흔들림·진동은 없다(운반 NPC 납품과 같음).
    /// </summary>
    /// <param name="_burstIndex">운반 상자의 묶음 발사(TransferBurstPacer) 안 순서. 첫 원목만 착지 피드백을 내고,
    /// 가로·세로 흔들림은 칸으로 나눠 뽑는다(높이는 운반 상자가 나눠 넘긴다).</param>
    /// <param name="_burstCount">묶음 개수. 1이면 예전과 같은 무작위 값이다.</param>
    public bool TryRemoteDepositLogItemVisual(LogItemData _sourceData, Vector3 _fromWorldPos, float _height, int _burstIndex = 0, int _burstCount = 1)
    {
        LogItemData visualData = new LogItemData
        {
            itemType = _sourceData.itemType,
            treeType = _sourceData.treeType,
            logState = _sourceData.logState,
            color = _sourceData.color
        };

        if (!CanAddItemByData(visualData)) return false;

        LogItem flyingItem = logItemPoolManager.GetLogItem(visualData);
        flyingItem.SetFlyingItemSortingLayer();
        flyingItem.IsDropItem(false);

        Vector3 end = inputTransform != null ? inputTransform.position : transform.position;
        Vector3 trajectoryJitter = new Vector3(TransferBurstPacer.Range(-0.3f, 0.0f, _burstIndex, _burstCount),
            TransferBurstPacer.Range(-0.2f, 0.0f, _burstCount - 1 - _burstIndex, _burstCount), 0f);
        float rotationSpeed = UnityEngine.Random.Range(90f, 270f) * (UnityEngine.Random.value > 0.5f ? 1f : -1f);

        flyingItem.transform.position = _fromWorldPos;
        float distance = Vector2.Distance(_fromWorldPos, end);
        float duration = Mathf.Clamp(REMOTE_DEPOSIT_BASE_DURATION * Mathf.Sqrt(distance / REMOTE_DEPOSIT_BASE_DISTANCE),
            REMOTE_DEPOSIT_BASE_DURATION, REMOTE_DEPOSIT_MAX_DURATION);

        // 멀리서 높게 날아오므로 기본값(0.7)대로 줄어들면 보관함에 닿기 한참 전 공중에서 사라진다.
        // 보관함 바로 위에서 줄어들게 한다.
        flyingItem.TransferLaunch(_fromWorldPos, end, _height, duration, trajectoryJitter, rotationSpeed,
            REMOTE_DEPOSIT_SHRINK_START);
        flyingItems.Add(new FlyingTransferItem { item = flyingItem, fromCharacter = false, bMuteFeedback = _burstIndex != 0 });

        ContainerUpdatedEvent?.Invoke();

        return true;
    }

    /// <summary>
    /// 이 원목을 지금 받을 자리가 있는지(비행 중인 물량 포함). 아무것도 발사하지 않는다.
    /// 원격 운반 서비스가 운반 상자 뚜껑을 열기 전에 보낼 것이 있는지 미리 볼 때 쓴다.
    /// </summary>
    public bool CanAcceptLogItemData(LogItemData _sourceData)
    {
        return CanAddItemByData(_sourceData);
    }

    /// <summary>
    /// 이 원목(나무 종류·등급 조합)을 지금 몇 개 더 받을 수 있는지(비행 중인 물량 포함, CanAcceptLogItemData와 같은 판정).
    /// 아무것도 발사하지 않는다. 원격 운반 서비스가 가득 찬 보관함에 자리가 충분히 났는지 볼 때 쓴다.
    /// </summary>
    public int GetAcceptableLogCount(LogItemData _sourceData)
    {
        return GetAcceptableCountByData(_sourceData);
    }

    /// <summary>
    /// 운반 NPC 인벤토리의 로그 아이템들을 캐릭터 납품과 동일한 연출로 천천히 이 컨테이너에 납품합니다.
    /// 납품 연출이 모두 끝나면(상자가 가득 차 일부가 남더라도) _onComplete 콜백을 호출합니다.
    /// _jackpotChance(퍼센트, 0~100)를 넘기면, 납품되는 로그 하나하나에 대해 그 확률로 한 단계 높은
    /// LogState로 승급되어 납품됩니다(OffroadPorterNPCJackpot 스킬용, 이미 최고 등급 Perfect은 제외).
    /// </summary>
    public void TransferFromNPC(LumberjackInventoryComponent _npcInventory, Vector3 _fromWorldPos, Action _onComplete, float _jackpotChance = 0f)
    {
        StartCoroutine(NPCTransferRoutine(_npcInventory, _fromWorldPos, _onComplete, _jackpotChance));
    }

    private IEnumerator NPCTransferRoutine(LumberjackInventoryComponent _npcInventory, Vector3 _fromWorldPos, Action _onComplete, float _jackpotChance)
    {
        var slots = _npcInventory.GetInventorySlots();
        for (int i = 0; i < _npcInventory.currentSlotCnt; i++)
        {
            var slot = slots[i];
            if (!(slot.itemData is LogItemData logData) || slot.totalCount <= 0) continue;

            bool slotTransferredAny = false;
            while (slot.totalCount > 0)
            {
                LogState originalState = logData.logState;
                LogState depositState = originalState;

                // 잭팟이 터지면 현재 등급에서 한 단계 높은 LogState로 승급 시도한다. 이미 최고 등급
                // (Perfect)이면 더 올릴 곳이 없으므로 제외한다.
                if (_jackpotChance > 0f && originalState < LogState.Perfect && UnityEngine.Random.Range(0f, 100f) < _jackpotChance)
                {
                    depositState = originalState + 1;
                }

                // 승급 등급 기준으로 착지 자리가 있는지까지 포함해 발사한다(TryDepositLogItemVisual
                // 내부에서 CanAddItemByData로 확인). 착지 시점(AddItemByData)에 자리가 없으면 로그가
                // 조용히 사라지므로, 이 발사 단계 검사에서 반드시 걸러야 한다.
                bool deposited = TryDepositLogItemVisual(logData, _fromWorldPos, depositState);

                // 승급 등급으로는 들어갈 자리가 아예 없으면(빈 슬롯도 없고 그 등급 슬롯도 없음) 승급
                // (변환)을 취소하고 원래 등급으로 다시 시도한다. 실패한 첫 호출은 CanAddItemByData
                // 단계에서 막혀 부수효과가 없으므로 재시도는 안전하다.
                if (!deposited && depositState != originalState)
                {
                    deposited = TryDepositLogItemVisual(logData, _fromWorldPos, originalState);
                }

                // 승급/원래 등급 어느 쪽으로도 자리가 없으면 컨테이너가 이 종류로 가득 찬 것이므로 이
                // 슬롯 납품을 멈춘다. 남은 로그는 NPC 인벤토리에 그대로 남아 다음 기회에 납품된다(유실 없음).
                if (!deposited)
                {
                    break;
                }

                slot.TakeOneItem();
                Sound.PlayUI(SoundID.OutItem, GetSoundVolume());
                slotTransferredAny = true;

                // 이 코루틴을 미래에 외부에서 취소하는 경로가 생기더라도(현재는 없음), 슬롯이 이번
                // 아이템으로 완전히 비었으면 즉시 정리해서 totalCount==0인데 itemData가 남아있는
                // "유령 점유" 슬롯이 생기지 않도록 방어한다(OffroadContainer.WithdrawToCarrierRoutine과
                // 동일한 패턴).
                if (slot.totalCount == 0)
                {
                    _npcInventory.ItemDeleted(slot);
                }

                yield return new WaitForSeconds(FLY_INTERVAL / Mathf.Max(0.01f, itemTransferSpeedMul));
            }

            if (slotTransferredAny)
            {
                yield return new WaitForSeconds(transferInterval / Mathf.Max(0.01f, itemTransferSpeedMul));
            }
        }

        _onComplete?.Invoke();
    }

    /// <summary>
    /// 보관함의 첫 번째 슬롯에서 아이템을 하나 꺼내어 반환합니다.
    /// 슬롯이 비게 되면 뒤의 아이템들을 앞으로 당깁니다.
    /// </summary>
    public void TakeFirstItem()
    {
        TakeFirstItem(1);
    }

    // 동시 가공으로 함께 꺼낸 뒤 비게 된 슬롯(첫 슬롯 제외). TakeFirstItem 안에서만 잠깐 쓴다.
    private readonly List<InventorySlot> bundleEmptiedSlots = new List<InventorySlot>(4);

    /// <summary>
    /// 첫 번째 슬롯에서 원목을 꺼내 가공 라인으로 보낸다. _maxCount가 2 이상이면("동시 가공" 특성) 같은 종류·등급의 원목을
    /// 최대 그 수까지 함께 꺼내 한 묶음으로 보낸다(첫 슬롯에서 먼저, 모자라면 뒤쪽 같은 조합 슬롯에서). 모자라면 있는 만큼만 묶는다.
    /// 꺼낸 수는 LogOutEvent의 두 번째 인자로 간다. _maxCount가 1이면 예전과 똑같이 한 개만 꺼낸다.
    /// </summary>
    public void TakeFirstItem(int _maxCount)
    {
        if (containerSlots == null)
            return;

        for (int i = 0; i < currentSlotCount; i++)
        {
            var slot = containerSlots[i];

            // 아이템이 있는 첫 번째 슬롯 발견
            if (slot.itemData != null && slot.count > 0)
            {
                // 1. 해당 슬롯에서 상태 하나 추출 (가장 높은 등급 우선)
                LogState takenState = slot.TakeOneItem();
                int takenCount = 1;

                // 1-1. 동시 가공: 같은 나무 종류·같은 등급만 더 꺼낸다(슬롯 하나가 한 조합이다).
                bundleEmptiedSlots.Clear();
                if (_maxCount > 1 && slot.itemData is LogItemData firstLog)
                {
                    for (int k = i; k < currentSlotCount && takenCount < _maxCount; k++)
                    {
                        var other = containerSlots[k];
                        if (!(other.itemData is LogItemData otherLog)) continue;
                        if (otherLog.treeType != firstLog.treeType || otherLog.logState != takenState) continue;

                        while (other.count > 0 && takenCount < _maxCount)
                        {
                            other.TakeOneItem();
                            ++takenCount;
                        }

                        if (k != i && other.count == 0) bundleEmptiedSlots.Add(other);
                    }
                }
                // 보관함 -> 레일(가공 라인) 출고는 인벤토리 인출과 성격이 달라 전용 SFX를 따로 붙일
                // 예정이므로 여기서는 OutItem을 재생하지 않는다.
                // (캐릭터/NPC가 보관함으로 납품하는 경로의 OutItem은 그대로 유지)

                // 2. 외부로 반환할 데이터 생성 (풀링 활용)
                LogItemData resultData = itemDataPool.Get(ItemType.Log) as LogItemData;
                if (resultData != null && slot.itemData is LogItemData sourceLog)
                {
                    // 원본 데이터 복사
                    resultData.itemType = sourceLog.itemType;
                    resultData.sprite = sourceLog.sprite;
                    resultData.color = sourceLog.color;
                    resultData.treeType = sourceLog.treeType;
                    resultData.logState = takenState;
                }

                // 3. 만약 아이템을 뺀 후 슬롯이 완전히 비었다면 리스트 정렬
                if (slot.count == 0)
                {
                    // 데이터 풀 반환 및 슬롯 초기화
                    if (slot.itemData is ItemData data)
                    {
                        itemDataPool.Release(data);
                    }
                    slot.Setup(null, 0);

                    // 빈 슬롯을 리스트의 맨 뒤로 보내서 "앞으로 당기기" 구현
                    // 단, currentSlotCount 범위 내에서만 정렬하는 것이 아니라 
                    // 리스트 전체(MAX_INVENTORY_CNT)를 유지하면서 이동
                    containerSlots.RemoveAt(i);
                    containerSlots.Add(slot);
                }

                // 3-1. 동시 가공으로 함께 꺼내다 빈 뒤쪽 슬롯도 같은 방식으로 맨 뒤로 보낸다.
                for (int k = 0; k < bundleEmptiedSlots.Count; k++)
                {
                    InventorySlot emptied = bundleEmptiedSlots[k];
                    if (emptied.itemData is ItemData emptiedData)
                    {
                        itemDataPool.Release(emptiedData);
                    }
                    emptied.Setup(null, 0);
                    containerSlots.Remove(emptied);
                    containerSlots.Add(emptied);
                }
                bundleEmptiedSlots.Clear();

                // 4. 이벤트 호출 및 결과 반환
                ContainerUpdatedEvent?.Invoke();

                LogOutEvent?.Invoke(resultData, takenCount);

                // LogOutEvent는 동기적으로 처리되고(구독자는 resultData의 필드만 읽어 즉시 LogItem을
                // 생성함) 아무도 참조를 보관하지 않으므로, 디스패치가 끝난 이 시점에 풀로 반납해 재사용한다.
                // 반납하지 않으면 출고 때마다 새 LogItemData가 할당되어 풀링이 무력화된다.
                itemDataPool.Release(resultData);

                return;
            }
        }
    }

    public void PopulateContainerSaveData(ref InventorySaveData _saveData)
    {
        _saveData.money = 0;
        _saveData.carrot = 0;

        _saveData.Initialize(currentSlotCount);

        for (int i = 0; i < currentSlotCount; i++)
        {
            InventorySlot slot = containerSlots[i];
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

                slotData.itemSaveData = itemSaveData;
            }

            _saveData.slots.Add(slotData);
        }
    }

    /// <summary>
    /// 저장 시점에 이 컨테이너로 날아오던(아직 착지=커밋되지 않은) 로그를 세이브 데이터에만 가상으로
    /// 착지시킨다(라이브 상태는 건드리지 않음). LogContainer의 flyingItems는 전부 "이 컨테이너로
    /// 들어오는 중"인 항목뿐이라(포터/캐릭터 납품분) 방향 구분 없이 이 컨테이너 세이브로 합산한다.
    /// </summary>
    public void AppendTransitToSaveData(ref InventorySaveData _saveData)
    {
        for (int i = 0; i < flyingItems.Count; i++)
        {
            LogItem item = flyingItems[i].item;
            if (item == null || item.itemType != ItemType.Log) continue;

            if (!SaveDataMerge.AddLog(ref _saveData, item.treeType, item.logState, item.color, maxItemsPerSlot))
                Debug.LogWarning("[LogContainer] 저장 정산: 납품 비행 로그를 넣을 자리가 없습니다.");
        }
    }

    public void LoadSaveData(LogProcessingSaveData _data)
    {
        bStop = _data.bStop;
        transferInterval = _data.transferInterval;

        // 타이밍 정보 복구 (상대 시간 -> 현재 Time.time 기준 절대 시간)
        lastTransferTime = Time.time - _data.lastTransferTimeElapsed;
        lastOutputTime = Time.time - _data.lastOutputTimeElapsed;
        lastInterval = _data.lastInterval;

        // 기존 슬롯 초기화 (풀 반환)
        for (int i = 0; i < containerSlots.Count; i++)
        {
            if (containerSlots[i].itemData is ItemData itemData)
            {
                itemDataPool.Release(itemData);
            }
            containerSlots[i].Setup(null, 0);
        }

        // 데이터 복구
        var inventoryData = _data.containerInventoryData;
        if (inventoryData.slots != null)
        {
            for (int i = 0; i < inventoryData.slots.Count; i++)
            {
                if (i >= containerSlots.Count) break;

                var slotData = inventoryData.slots[i];
                if (slotData.itemSaveData.itemType != ItemType.None)
                {
                    ItemData newData = itemDataPool.Get(slotData.itemSaveData.itemType);
                    if (newData != null)
                    {
                        newData.color = slotData.itemSaveData.color; // 컬러 복구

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

                        containerSlots[i].Setup(newData, slotData.totalCount);

                        if (slotData.treeTypeCounts != null && slotData.treeTypeCounts.Length > 0)
                        {
                            containerSlots[i].LoadTreeTypeCounts(slotData.treeTypeCounts);
                        }
                    }
                }
            }
        }

        ContainerUpdatedEvent?.Invoke();
        ContainerSpecChangedEvent?.Invoke();
        UpdateSprite();

        Debug.Log("[LogContainer] Container Save Data Loaded.");
    }

    public bool GetbStop()
    {
        return bStop;
    }

    public float GetTransferInterval()
    {
        return transferInterval;
    }

    public float GetLastTransferTimeElapsed() => Time.time - lastTransferTime;
    public float GetLastOutputTimeElapsed() => Time.time - lastOutputTime;
    public float GetLastInterval() => lastInterval;

    public int GetMaxItemsPerSlot()
    {
        return maxItemsPerSlot;
    }

    public void SetbStop(bool _bStop)
    {
        bStop = _bStop;
    }

    public void ExpandContainerSlotCnt(float _amount)
    {
        currentSlotCount = Mathf.Min(currentSlotCount + (int)_amount, SYSTEM_VAR.MAX_INVENTORY_CNT);
        ContainerUpdatedEvent?.Invoke();
        ContainerSpecChangedEvent?.Invoke();
    }

    public void LogCapacityIncrease(float _amount)
    {
        maxItemsPerSlot += (int)_amount;
        ContainerUpdatedEvent?.Invoke();
    }

    public void ItemTransferSpeedUP(float _amount)
    {
        itemTransferSpeedMul = itemTransferSpeedAccum.Add(itemTransferSpeedMul, _amount);
    }
}
