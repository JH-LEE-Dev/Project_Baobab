using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using PresentationLayer.DOTweenAnimationSystem;
using DG.Tweening;

public class UI_Storage : MonoBehaviour
{
    // //외부 의존성
    [SerializeField] private GameObject uiSlotPrefab;
    [SerializeField] private GameObject slotBackground;
    [SerializeField] private ObjectMotionPlayer omp;
    [SerializeField] private Vector2 offset;

    [Header("Dynamic Positioning")]
    [SerializeField] private bool useDynamicPositioning = true;
    [SerializeField] private float tweenDuration = 0.3f;
    [SerializeField] private Ease easeType = Ease.OutQuad;

    [Header("8 Slot Layout")]
    [SerializeField] private bool useFourByTwoAtEightSlots = false;
    [SerializeField] private Vector2 fourByTwoOffset = Vector2.zero;

    [Header("Smart Swap Settings")]
    [Tooltip("스마트 스왑 단일 인디케이터 프리팹 (Visuals 하위에 1회 인스턴스화)")]
    [SerializeField] private GameObject swapIndicatorPrefab;
    [Tooltip("인디케이터가 대상 슬롯 머리 위를 가리키는 로컬 오프셋")]
    [SerializeField] private Vector2 indicatorOffset = new Vector2(0f, 24f);

    private UI_SwapIndicator sharedSwapIndicator;
    private int currentSwapSlotIndex = -1;

    // //내부 의존성

    // 캐릭터가 보관함과 X축상 거의 같은 위치(예: 바로 위/아래)에 있을 때, 여유(deadzone) 없이 딱 붙은
    // 부등호로만 좌/우를 판정하면 아주 미세한 위치 변화만으로도 판정이 계속 뒤바뀌어 UI가 좌우로
    // 떨리듯 튀는 문제가 있었다. 이 임계값을 넘어 확실히 한쪽으로 벗어났을 때만 좌/우 상태를 갱신한다.
    private const float POSITION_DEADZONE = 0.15f;

    private IInventory storage;
    private List<UI_InventorySlot> storageSlots;
    public bool IsOpening { get; private set; } = false;
    public bool IsOpen => isOnShow;

    [SerializeField] private string popupTag = "Popup";
    [SerializeField] private string popdownTag = "Popdown";
    [SerializeField] private string popdownLeftTag = "PopdownLeft";
    [SerializeField] private string popdownRightTag = "PopdownRight";

    private MotionEntry popup;
    private MotionEntry popdown;
    private RectTransform rect;
    private RectTransform slotBackgroundRect;
    private Transform playerTransform;
    private Tween positioningTween;
    private bool isPlayerOnLeft = true;
    private bool isPendingHide = false;

    private bool isOnShow = false;
    private bool isOpenAnimated = false;

    private GridLayoutGroup slotGrid;
    private GridLayoutGroup.Constraint defaultGridConstraint;
    private int defaultGridConstraintCount;
    private bool isFourColumns = false; // 가로 4칸 고정 배치(8칸 4x2, 12칸 4x3) 중인지

    // 거리 투명도. 운반 상자처럼 보관함이 투명도를 정해 주면(IStoragePopupAlphaSource) 배경 판 그림과 각 슬롯에 곱한다.
    // 교체 대상 슬롯(테두리가 깜빡이는 칸)과 교체 인디케이터는 흐리게 하지 않아 뚜렷하게 남는다. 테두리는 슬롯 그림(SlotImg)의
    // 그림자 효과라 테두리만 따로 뺄 수 없어서 대상 칸 전체를 그대로 둔다.
    // 배경의 CanvasGroup은 슬롯까지 함께 흐려지므로 쓰지 않고, 배경 판은 자기 CanvasRenderer 알파, 슬롯은 슬롯마다 붙인
    // CanvasGroup으로 흐린다. 팝다운 모션은 Visuals의 CanvasGroup을 움직이므로 이 값들과 섞이지 않고 곱해진다.
    private IStoragePopupAlphaSource popupAlphaSource;
    private bool bDistanceAlphaTouched = false; // 한 번이라도 흐렸는지(그 전에는 아무것도 붙이거나 바꾸지 않는다)
    private CanvasRenderer slotBackgroundRenderer;
    private readonly List<CanvasGroup> slotAlphaGroups = new List<CanvasGroup>();

    // 떠 있는 동안 WorldPopupOccluders에 올려 둔 도착 위치(월드 그림이 이 영역을 피한다). 꺼졌다 다시 켜질 때 다시 올린다.
    private Vector3 occluderTargetPos;
    private bool bHasOccluderTarget = false;
    // 좌우를 바꾸며 미끄러지는 중인지와 그 출발 위치(지나가는 영역 = 출발 자리 ∪ 도착 자리).
    private Vector3 occluderSweepFromPos;
    private bool bOccluderSweeping = false;


    // //퍼블릭 초기화 및 제어 메서드

    public void Initialize(Vector2 _offset, InputManager _inputManager = null)
    {
        storageSlots = new List<UI_InventorySlot>(SYSTEM_VAR.MAX_STORAGE_CNT);
        gameObject.SetActive(false);
        offset = _offset;

        if (null != omp)
            omp.Initialize();

        rect = GetComponent<RectTransform>();

        if (null != slotBackground && null == slotGrid)
        {
            slotGrid = slotBackground.GetComponent<GridLayoutGroup>();
            if (null != slotGrid)
            {
                defaultGridConstraint = slotGrid.constraint;
                defaultGridConstraintCount = slotGrid.constraintCount;
            }
        }

        SnapToPerfectPixel();

        InitSwapIndicator(_inputManager);

        LogSwapInfoChangedEvent -= HandleLogSwapInfoChanged;
        LogSwapInfoChangedEvent += HandleLogSwapInfoChanged;

        LogSwapExecutedEvent -= HandleLogSwapExecuted;
        LogSwapExecutedEvent += HandleLogSwapExecuted;
    }

    private void InitSwapIndicator(InputManager _inputManager)
    {
        if (null == sharedSwapIndicator && null != swapIndicatorPrefab)
        {
            Transform _parent = transform.Find("Visuals");
            if (null == _parent)
            {
                _parent = transform;
            }

            GameObject _inst = Instantiate(swapIndicatorPrefab, _parent);
            if (null != _inst)
            {
                sharedSwapIndicator = _inst.GetComponent<UI_SwapIndicator>();
                if (null != sharedSwapIndicator)
                {
                    sharedSwapIndicator.Initialize(_inputManager);
                    sharedSwapIndicator.transform.SetAsLastSibling();
                    sharedSwapIndicator.HideImmediate();
                }
            }
        }
        else if (null != sharedSwapIndicator)
        {
            sharedSwapIndicator.Initialize(_inputManager);
            sharedSwapIndicator.transform.SetAsLastSibling();
            sharedSwapIndicator.HideImmediate();
        }
    }

    public void BindStorage(IInventory _storage)
    {
        storage = _storage;
        popupAlphaSource = _storage as IStoragePopupAlphaSource;
        if (null != storage)
            UpdateMaxSlotCount(storage.inventorySlots.Count);
    }

    public void BindPlayer(Transform _playerTrans)
    {
        playerTransform = _playerTrans;
    }

    // //원목 교체(교체 시스템)
    //
    // 이동식 운반 상자(ui_CarStorage)에만 내려온다. 마을의 나무 보관함은 교체 대상이 아니라
    // 이 값들이 계속 None이다. 표시는 하지 않고 데이터만 들고 있으니, 실제 연출/강조는 아래 이벤트를
    // 구독해서 값을 읽어 그리면 된다. 자세한 사용법은 Docs/LogSwapUI.md 참고.

    /// <summary>
    /// 교체 대상 슬롯 정보가 달라졌을 때 발생합니다(생김 / 사라짐 / 다른 슬롯으로 이동 / 개수 변화).
    /// LogSwapInfo와 ActiveLogSwapTarget을 다시 읽어 표시를 맞추세요.
    /// </summary>
    public event Action LogSwapInfoChangedEvent;

    /// <summary>
    /// 교체가 실제로 일어나 상자 슬롯 하나가 비워졌을 때 발생합니다. 인자는 방금 버려진 슬롯의
    /// 내용(slotIndex / treeType / logState / count)입니다 - 데이터는 이미 지워진 뒤입니다.
    /// </summary>
    public event Action<LogSwapSlotInfo> LogSwapExecutedEvent;

    private LogSwapSlotInfo logSwapInfo = LogSwapSlotInfo.None;
    private ELogSwapTarget activeLogSwapTarget = ELogSwapTarget.None;

    /// <summary>
    /// 지금 교체하면 버려질 상자 슬롯입니다. bHasSlot이 false면 교체 대상이 없습니다.
    /// slotIndex는 storage.inventorySlots(= 이 UI가 그리는 슬롯 목록)와 같은 인덱스입니다.
    /// </summary>
    public LogSwapSlotInfo LogSwapInfo => logSwapInfo;

    /// <summary>교체 키를 누르면 실제로 버려지는 쪽입니다.</summary>
    public ELogSwapTarget ActiveLogSwapTarget => activeLogSwapTarget;

    /// <summary>교체 키가 이 상자의 슬롯을 버리게 되는 상태인지입니다(안내를 켜는 기본 조건).</summary>
    public bool IsLogSwapReady => logSwapInfo.bHasSlot && ELogSwapTarget.OffroadContainer == activeLogSwapTarget;

    /// <summary>
    /// 교체 대상 슬롯 정보를 갱신합니다(UIView_WorldPopup이 호출). 내용이 실제로 달라졌을 때만
    /// LogSwapInfoChangedEvent를 발생시킵니다.
    /// </summary>
    public void SetLogSwapInfo(in LogSwapSlotInfo _info, ELogSwapTarget _activeTarget)
    {
        bool _bChanged = false == LogSwapSlotInfo.IsSame(in _info, in logSwapInfo)
            || _activeTarget != activeLogSwapTarget;

        logSwapInfo = _info;
        activeLogSwapTarget = _activeTarget;

        if (true == _bChanged)
            LogSwapInfoChangedEvent?.Invoke();
    }

    /// <summary>교체로 슬롯 하나가 버려졌습니다(UIView_WorldPopup이 호출).</summary>
    public void LogSwapExecuted(in LogSwapSlotInfo _info)
    {
        LogSwapExecutedEvent?.Invoke(_info);
    }

    private void HandleLogSwapInfoChanged()
    {
        // IsOpening은 퇴장 모션이 끝나야 false가 되므로, 닫히는 도중에 도착한 갱신이 인디케이터를
        // 다시 띄우는 일이 있었다(상자 제안은 사정권 안에서 0.25초마다 갱신된다). isOnShow는 OnHide에서
        // 즉시 내려가므로 "지금 그려도 되는 창인지"는 이쪽을 봐야 한다.
        if (false == IsOpening || false == isOnShow || false == IsLogSwapReady)
        {
            ClearAllSwapIndicators(false);
            return;
        }

        if (true == isOpenAnimated)
            return;

        int _slotIndex = logSwapInfo.slotIndex;
        if (0 <= _slotIndex && storageSlots.Count > _slotIndex)
        {
            SetSwapCandidateSlot(_slotIndex, true);
        }
        else
        {
            ClearAllSwapIndicators(false);
        }
    }

    private void HandleLogSwapExecuted(LogSwapSlotInfo _info)
    {
        HandleLogSwapInfoChanged();
    }

    public void UpdateMaxSlotCount(int _cnt)
    {
        if (null == uiSlotPrefab)
            return;

        int _needCount = _cnt - storageSlots.Count;

        while (0 < _needCount--)
        {
            UI_InventorySlot slot = Instantiate(uiSlotPrefab, slotBackground.transform).GetComponent<UI_InventorySlot>();

            if (null == slot)
                return;

            slot.Initialize();
            slot.DisableRayCast();

            storageSlots.Add(slot);
        }

        SnapToPerfectPixel();
    }

    public void Refresh()
    {
        if (null == storage)
            return;

        UpdateMaxSlotCount(storage.inventorySlots.Count);
        UpdateSlots(storage.inventorySlots);

        // 슬롯 구성이 바뀌면서 가로폭이 변경되었을 수 있으므로, 현재 노출 중이면 위치를 재계산한다.
        if (true == isOnShow && true == useDynamicPositioning && null != rect)
        {
            rect.position = GetTargetWorldPosition();
            UpdateOccluder(rect.position);
        }

        SnapToPerfectPixel();
    }

    public void UpdateSlots(IReadOnlyList<IInventorySlot> _items = null)
    {
        if (null == _items && null == storage)
            return;

        if (null == _items)
            _items = storage.inventorySlots;

        int _itemCount = storage.currentSlotCnt;

        // 슬롯 뷰는 늘어나기만 하므로(UpdateMaxSlotCount), 더 작은 보관함으로 다시 바인드되면
        // 뷰가 데이터보다 많아진다. 범위를 넘는 칸은 빈 칸으로 그려 예외를 막되, 조용히 넘어가면
        // 나중에 원인을 찾기 어려우므로 흔적은 남긴다. (슬롯마다 찍으면 도배되니 루프 밖에서 한 번)
        if (storageSlots.Count > _items.Count)
        {
            Debug.LogWarning($"[UI_Storage] 슬롯 뷰({storageSlots.Count})가 데이터({_items.Count})보다 많습니다. 범위를 넘는 칸은 빈 칸으로 그립니다.");
        }

        for (int _i = 0; _i < storageSlots.Count; ++_i)
        {
            UI_InventorySlot slot = storageSlots[_i];
            if (null == slot)
                continue;

            IInventorySlot item = _items.Count > _i ? _items[_i] : null;

            slot.gameObject.SetActive(_i < _itemCount);
            slot.UpdateBindSlotData(item, storage.maxItemCntPerSlot);
        }

        // 배치가 바뀌면 높이·가로폭이 달라지므로, 노출 중이면 위치를 다시 잡는다.
        if (true == ApplySlotLayout(_itemCount) && true == isOnShow && null != rect)
        {
            rect.position = GetTargetWorldPosition();
            UpdateOccluder(rect.position);
            SnapToPerfectPixel();
        }

        if (true == IsOpening)
        {
            HandleLogSwapInfoChanged();
        }
    }

    /// <summary>
    /// 특정 저장소 슬롯의 스마트 스왑 아웃라인을 켜고, 공유 인디케이터를 대상 슬롯 위치로 이동시켜 활성화합니다.
    /// </summary>
    public void SetSwapCandidateSlot(int _slotIndex, bool _active, bool _immediate = false)
    {
        if (null == storageSlots || 0 > _slotIndex || storageSlots.Count <= _slotIndex)
            return;

        UI_InventorySlot _slot = storageSlots[_slotIndex];
        if (null == _slot)
            return;

        // 꺼져 있는 슬롯은 레이아웃이 잡히지 않아 좌표가 낡아 있다. 그 위에 인디케이터를 붙이면
        // 허공을 가리키게 되므로, 켜 달라는 요청이어도 받지 않고 전부 끈다. 지금 배선으로는
        // 여기에 걸릴 일이 없으니(SelectVictim이 currentSlotCnt 안에서만 고른다), 걸렸다면
        // 교체 판정과 슬롯 뷰가 어긋났다는 뜻이라 흔적을 남긴다.
        if (true == _active && false == _slot.gameObject.activeInHierarchy)
        {
            Debug.LogWarning($"[UI_Storage] 교체 대상 슬롯({_slotIndex})이 꺼져 있어 인디케이터를 띄우지 않습니다. 교체 판정과 슬롯 뷰가 어긋났습니다.");
            ClearAllSwapIndicators(_immediate);
            return;
        }

        if (true == _active)
        {
            // 이전에 켜져 있던 슬롯이 있다면 아웃라인 해제
            if (-1 != currentSwapSlotIndex && _slotIndex != currentSwapSlotIndex && storageSlots.Count > currentSwapSlotIndex)
            {
                UI_InventorySlot _prevSlot = storageSlots[currentSwapSlotIndex];
                if (null != _prevSlot)
                {
                    _prevSlot.SetSwapIndicator(false, _immediate);
                }
            }

            bool _isSameSlot = (currentSwapSlotIndex == _slotIndex);
            currentSwapSlotIndex = _slotIndex;
            _slot.SetSwapIndicator(true, _immediate);

            if (null != sharedSwapIndicator)
            {
                Vector3 _targetWorldPos = _slot.transform.TransformPoint(indicatorOffset);
                if (true == _isSameSlot && true == sharedSwapIndicator.IsActiveAndShowing)
                {
                    // 같은 슬롯을 계속 가리키는 중이면 위치만 맞춘다. 여기서 SetAsLastSibling까지
                    // 부르면 제안이 갱신될 때마다 캔버스 계층이 더럽혀져 매번 리빌드가 걸린다.
                    sharedSwapIndicator.UpdateTargetPosition(_targetWorldPos);
                }
                else
                {
                    sharedSwapIndicator.transform.SetAsLastSibling();
                    sharedSwapIndicator.Show(_targetWorldPos);
                }
            }
        }
        else
        {
            if (_slotIndex == currentSwapSlotIndex)
            {
                currentSwapSlotIndex = -1;
            }

            _slot.SetSwapIndicator(false, _immediate);

            if (null != sharedSwapIndicator)
            {
                if (true == _immediate)
                {
                    sharedSwapIndicator.HideImmediate();
                }
                else
                {
                    sharedSwapIndicator.Hide();
                }
            }
        }

        // 교체 대상 칸이 바뀌었으니 거리 투명도(대상 칸만 뚜렷하게)를 바로 맞춘다.
        ApplyDistanceAlpha();
    }

    /// <summary>
    /// 모든 저장소 슬롯의 스마트 스왑 아웃라인 및 공유 인디케이터를 해제합니다.
    /// </summary>
    public void ClearAllSwapIndicators(bool _immediate = false)
    {
        currentSwapSlotIndex = -1;

        if (null == storageSlots)
            return;

        int _count = storageSlots.Count;
        for (int _i = 0; _i < _count; ++_i)
        {
            UI_InventorySlot _slot = storageSlots[_i];
            if (null != _slot)
            {
                _slot.SetSwapIndicator(false, _immediate);
            }
        }

        if (null != sharedSwapIndicator)
        {
            if (true == _immediate)
            {
                sharedSwapIndicator.HideImmediate();
            }
            else
            {
                sharedSwapIndicator.Hide();
            }
        }

        // 교체 대상 칸이 없어졌으니 그 칸도 다른 칸과 같은 거리 투명도로 돌린다.
        ApplyDistanceAlpha();
    }

    public void OnShow()
    {
        if (true == isOnShow)
            return;

        gameObject.SetActive(IsOpening = true);
        isPendingHide = false;
        isOnShow = true;
        Sound.PlayUI(SoundID.HUDEverySlotOpen);

        if (null != positioningTween && true == positioningTween.IsActive())
            positioningTween.Kill();

        if (null != rect && null != storage)
        {
            Vector3 _storagePos = storage.GetTransform().position;
            if (null != playerTransform)
                isPlayerOnLeft = (_storagePos.x > playerTransform.position.x);

            rect.position = GetTargetWorldPosition();
            UpdateOccluder(rect.position);
        }

        SnapToPerfectPixel();
        ApplyDistanceAlpha();

        if (null != omp)
        {
            isOpenAnimated = true;
            omp.SettingEntryMotion(popdown, true, true);
            popup = omp.Play(popupTag, _onComplete: OnShowCompletedAnimation, bReset: true);
        }
        else
        {
            OnShowCompletedAnimation();
        }
    }

    private void OnShowCompletedAnimation()
    {
        isOpenAnimated = false;
        Canvas.ForceUpdateCanvases();
        HandleLogSwapInfoChanged();
    }

    public void OnHide()
    {
        isOpenAnimated = false;
        ClearAllSwapIndicators(false);
        isOnShow = false;

        if (true == useDynamicPositioning && null != positioningTween && true == positioningTween.IsActive() && true == positioningTween.IsPlaying())
        {
            isPendingHide = true;
            return;
        }

        StartHideMotion();
    }

    // //내부 로직

    private void OnCompleteAnim()
    {
        ClearAllSwapIndicators(true);
        gameObject.SetActive(IsOpening = false);
    }

    private void OnPositioningTweenComplete()
    {
        SnapToPerfectPixel();

        // 다 지나갔으니 가리는 영역을 도착 자리만으로 줄인다.
        bOccluderSweeping = false;
        if (true == bHasOccluderTarget)
            UpdateOccluder(occluderTargetPos);

        if (true == isPendingHide)
            StartHideMotion();
    }

    private void StartHideMotion()
    {
        isPendingHide = false;

        // 닫히기 시작하면 가리는 영역을 내린다(피했던 그림이 닫히는 모션과 함께 돌아온다).
        // 위치를 옮기는 도중에 닫히면 다 옮긴 뒤 여기로 오므로, 지나가는 동안은 영역이 남아 있다.
        RemoveOccluder();

        if (null != positioningTween && true == positioningTween.IsActive())
            positioningTween.Kill();

        if (null == omp)
        {
            gameObject.SetActive(IsOpening = false);
            return;
        }

        string _targetPopdownTag = popdownTag;

        if (true == useDynamicPositioning)
            _targetPopdownTag = (true == isPlayerOnLeft) ? popdownLeftTag : popdownRightTag;

        omp.SettingEntryMotion(popup, true, true);
        popdown = omp.Play(_targetPopdownTag, bReset: true, _onComplete: OnCompleteAnim);
    }

    /// <summary>
    /// 12칸이면 4x3, 8칸이면(useFourByTwoAtEightSlots일 때) 4x2로 가로 4칸 고정하고,
    /// 그 외에는 프리팹 원래 배치로 되돌립니다. 배치가 바뀌었으면 true.
    /// </summary>
    private bool ApplySlotLayout(int _activeCount)
    {
        if (null == slotGrid)
            return false;

        bool _bFourColumns = 12 == _activeCount
            || (true == useFourByTwoAtEightSlots && 8 == _activeCount);
        if (_bFourColumns == isFourColumns)
            return false;

        isFourColumns = _bFourColumns;

        if (true == isFourColumns)
        {
            slotGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            slotGrid.constraintCount = 4;
        }
        else
        {
            slotGrid.constraint = defaultGridConstraint;
            slotGrid.constraintCount = defaultGridConstraintCount;
        }

        return true;
    }

    // slotBackground의 RectTransform을 한 번만 가져와 재사용한다(SnapToPerfectPixel은 위치 트윈 도중 매 프레임 불린다).
    private RectTransform GetSlotBackgroundRect()
    {
        if (null == slotBackground)
            return null;

        if (null == slotBackgroundRect)
            slotBackgroundRect = slotBackground.GetComponent<RectTransform>();

        return slotBackgroundRect;
    }

    /// <summary>
    /// 캐릭터의 실시간 X축 위치를 분석하여, 보관함의 좌우 반대편에 대응하는 UI 타겟 월드 좌표를 산출합니다.
    /// 슬롯이 가변적으로 늘어나도 UI의 끝점(edge) 기준으로 밀려나도록 반폭을 반영합니다.
    /// </summary>
    private Vector3 GetTargetWorldPosition()
    {
        if (null == storage)
            return Vector3.zero;

        Vector3 _storagePos = storage.GetTransform().position;
        float _targetOffsetX = offset.x;

        // 가로 4칸 배치(4x2·4x3) 보정. 가로 보정은 고정 위치일 때만 쓰인다(동적 배치는 아래에서 X를 새로 계산).
        if (true == isFourColumns)
            _targetOffsetX += fourByTwoOffset.x;

        if (true == useDynamicPositioning && null != playerTransform)
        {
            // 슬롯 변경 직후에도 정확한 가로폭을 얻기 위해 레이아웃을 강제 갱신한다.
            Canvas.ForceUpdateCanvases();

            float _absX = Mathf.Abs(offset.x);

            // UI의 실제 가로 반폭(월드 단위)을 계산하여 끝점(edge) 기준으로 오프셋 적용
            float _halfWorldWidth = 0f;
            if (null != slotBackground)
            {
                RectTransform _bgRect = GetSlotBackgroundRect();
                if (null != _bgRect)
                    _halfWorldWidth = _bgRect.rect.width * _bgRect.lossyScale.x * 0.5f;
            }

            float _totalOffset = _absX + _halfWorldWidth;
            _targetOffsetX = (_storagePos.x > playerTransform.position.x) ? _totalOffset : -_totalOffset;
        }

        Vector3 _targetPos = _storagePos;
        _targetPos.x += _targetOffsetX;
        _targetPos.y += offset.y;

        if (true == isFourColumns)
            _targetPos.y += fourByTwoOffset.y;

        return _targetPos;
    }

    /// <summary>
    /// 떠 있는 동안 이 UI가 _targetPos(UI 뿌리의 도착 위치)에서 차지할 슬롯 배경 판 영역을 WorldPopupOccluders에 올립니다.
    /// 좌우를 바꾸며 미끄러지는 동안은 출발 자리부터 도착 자리까지 지나가는 영역 전체를 올리고, 다 옮긴 뒤(OnPositioningTweenComplete)
    /// 도착 자리만으로 줄입니다. 그래서 피했던 그림은 판이 다 지나간 뒤에 돌아옵니다.
    /// </summary>
    private void UpdateOccluder(Vector3 _targetPos)
    {
        if (false == isOnShow || null == rect)
            return;

        if (false == TryGetOccluderRectAt(_targetPos, out Rect _rest))
            return;

        Rect _area = _rest;
        bool _bSweeping = true == bOccluderSweeping && null != positioningTween && true == positioningTween.IsActive();
        if (true == _bSweeping && true == TryGetOccluderRectAt(occluderSweepFromPos, out Rect _from))
        {
            _area = Rect.MinMaxRect(
                Mathf.Min(_rest.xMin, _from.xMin), Mathf.Min(_rest.yMin, _from.yMin),
                Mathf.Max(_rest.xMax, _from.xMax), Mathf.Max(_rest.yMax, _from.yMax));
        }

        occluderTargetPos = _targetPos;
        bHasOccluderTarget = true;
        WorldPopupOccluders.Set(this, _area, _rest);
    }

    /// <summary>
    /// UI 뿌리가 _rootPos에 있을 때 슬롯 배경 판이 차지하는 월드 영역. 배경 판은 프리팹에서 UI 뿌리 자리에 놓여 있습니다
    /// (Visuals·Background 로컬 위치 0). 열고 닫는 모션이 움직이는 Visuals의 크기는 빼고 뿌리의 크기만 씁니다.
    /// </summary>
    private bool TryGetOccluderRectAt(Vector3 _rootPos, out Rect _area)
    {
        _area = default;

        RectTransform _bgRect = GetSlotBackgroundRect();
        if (null == _bgRect)
            return false;

        Vector3 _scale = rect.lossyScale;
        Vector2 _size = new Vector2(_bgRect.rect.width * _scale.x, _bgRect.rect.height * _scale.y);
        if (0f >= _size.x || 0f >= _size.y)
            return false;

        Vector2 _center = new Vector2(
            _rootPos.x + (0.5f - _bgRect.pivot.x) * _size.x,
            _rootPos.y + (0.5f - _bgRect.pivot.y) * _size.y);

        _area = new Rect(_center - _size * 0.5f, _size);
        return true;
    }

    private void RemoveOccluder()
    {
        bHasOccluderTarget = false;
        bOccluderSweeping = false;
        WorldPopupOccluders.Remove(this);
    }

    /// <summary>
    /// 캐릭터의 좌우 상태 변경이 일어난 정확한 트리거 프레임 시점에 Ease 곡선 트윈을 기동합니다.
    /// </summary>
    private void TriggerPositioningTween()
    {
        if (null == rect)
            return;

        if (null != positioningTween && true == positioningTween.IsActive())
            positioningTween.Kill();

        Vector3 _targetPos = GetTargetWorldPosition();

        positioningTween = rect.DOMove(_targetPos, tweenDuration)
            .SetEase(easeType)
            .SetAutoKill(true)
            .OnUpdate(SnapToPerfectPixel)
            .OnComplete(OnPositioningTweenComplete);

        // 지금 자리부터 도착 자리까지 지나가는 영역을 올린다(피하는 그림은 판이 오기 전에 비키고, 다 지나간 뒤에 돌아온다).
        occluderSweepFromPos = rect.position;
        bOccluderSweeping = true;
        UpdateOccluder(_targetPos);
    }

    /// <summary>
    /// slotBackground RectTransform의 가로/세로 크기(홀수/짝수)와 피봇(0.5, 0, 1) 설정에 맞추어
    /// UI 렌더링 시 픽셀 경계가 뭉개지지 않고 선명하게 출력(Pixel-perfect)되도록 anchoredPosition을 스냅 정렬합니다.
    /// </summary>
    private void SnapToPerfectPixel()
    {
        if (null == slotBackground)
            return;

        // 캔버스를 즉각 강제 갱신하여 비활성화 ➡️ 활성화 전환 직후 프레임 지연으로 크기(Width/Height)가 0으로 잡히는 버그를 완벽히 해결합니다.
        Canvas.ForceUpdateCanvases();

        RectTransform _bgRect = GetSlotBackgroundRect();
        if (null == _bgRect)
            return;

        if (null == rect)
            rect = GetComponent<RectTransform>();

        if (null == rect)
            return;

        Vector2 _pos = rect.anchoredPosition;
        float _width = _bgRect.rect.width;
        float _height = _bgRect.rect.height;
        float _pivotX = _bgRect.pivot.x;
        float _pivotY = _bgRect.pivot.y;

        // 1. X축 스냅 (가로 크기 홀짝 분석 및 피봇 0.5 / 0 / 1 정밀 매칭)
        int _roundedWidth = Mathf.RoundToInt(_width);
        bool _isWidthOdd = (0 != _roundedWidth % 2);

        if (true == _isWidthOdd)
        {
            if (0.01f > Mathf.Abs(_pivotX - 0.5f))
                _pos.x = Mathf.Round(_pos.x - 0.5f) + 0.5f;
            else if (false == (0.01f > Mathf.Abs(_pivotX - 0.5f)) && (0.01f > Mathf.Abs(_pivotX - 0f) || 0.01f > Mathf.Abs(_pivotX - 1f)))
                _pos.x = Mathf.Round(_pos.x);
        }
        else
        {
            if (0.01f > Mathf.Abs(_pivotX - 0.5f) || 0.01f > Mathf.Abs(_pivotX - 0f) || 0.01f > Mathf.Abs(_pivotX - 1f))
                _pos.x = Mathf.Round(_pos.x);
        }

        // 2. Y축 스냅 (세로 크기 홀짝 분석 및 피봇 0.5 / 0 / 1 정밀 매칭)
        int _roundedHeight = Mathf.RoundToInt(_height);
        bool _isHeightOdd = (0 != _roundedHeight % 2);

        if (true == _isHeightOdd)
        {
            if (0.01f > Mathf.Abs(_pivotY - 0.5f))
                _pos.y = Mathf.Round(_pos.y - 0.5f) + 0.5f;
            else if (false == (0.01f > Mathf.Abs(_pivotY - 0.5f)) && (0.01f > Mathf.Abs(_pivotY - 0f) || 0.01f > Mathf.Abs(_pivotY - 1f)))
                _pos.y = Mathf.Round(_pos.y);
        }
        else
        {
            if (0.01f > Mathf.Abs(_pivotY - 0.5f) || 0.01f > Mathf.Abs(_pivotY - 0f) || 0.01f > Mathf.Abs(_pivotY - 1f))
                _pos.y = Mathf.Round(_pos.y);
        }

        rect.anchoredPosition = _pos;
    }


    // //유니티 이벤트 함수 (Awake, Start, OnDestroy 등 최하단 배치)

    /// <summary>
    /// 보관함이 정해 주는 거리 투명도를 배경 판과 슬롯에 반영합니다. 교체 대상 슬롯과 교체 인디케이터는 1로 둡니다.
    /// 보관함이 정하지 않으면 아무것도 하지 않습니다.
    /// </summary>
    private void ApplyDistanceAlpha()
    {
        if (null == popupAlphaSource || null == slotBackground)
            return;

        float _alpha = popupAlphaSource.PopupAlpha;

        // 한 번도 흐려진 적이 없으면 건드리지 않는다(1이면 손대지 않은 것과 같다).
        if (false == bDistanceAlphaTouched)
        {
            if (1f <= _alpha)
                return;

            bDistanceAlphaTouched = true;
        }

        if (null == slotBackgroundRenderer)
            slotBackgroundRenderer = slotBackground.GetComponent<CanvasRenderer>();
        if (null != slotBackgroundRenderer && slotBackgroundRenderer.GetAlpha() != _alpha)
            slotBackgroundRenderer.SetAlpha(_alpha);

        if (null == storageSlots)
            return;

        int _count = storageSlots.Count;
        for (int _i = 0; _i < _count; ++_i)
        {
            UI_InventorySlot _slot = storageSlots[_i];
            if (null == _slot)
                continue;

            while (slotAlphaGroups.Count <= _i)
                slotAlphaGroups.Add(null);

            CanvasGroup _group = slotAlphaGroups[_i];
            if (null == _group)
            {
                _group = _slot.GetComponent<CanvasGroup>();
                if (null == _group)
                    _group = _slot.gameObject.AddComponent<CanvasGroup>();
                slotAlphaGroups[_i] = _group;
            }

            // 교체 대상 칸은 테두리와 함께 뚜렷하게 둔다.
            float _slotAlpha = (_i == currentSwapSlotIndex) ? 1f : _alpha;
            if (_group.alpha != _slotAlpha)
                _group.alpha = _slotAlpha;
        }
    }

    private void Update()
    {
        if (true == IsOpening)
            ApplyDistanceAlpha();

        if (true == IsOpening && null != rect && null != storage && null != playerTransform && true == useDynamicPositioning)
        {
            Vector3 _storagePos = storage.GetTransform().position;
            float _deltaX = playerTransform.position.x - _storagePos.x;

            // 임계값 안에 있으면(거의 같은 X좌표) 좌/우 판정을 갱신하지 않고 이전 상태를 그대로 유지한다.
            if (Mathf.Abs(_deltaX) < POSITION_DEADZONE)
                return;

            bool _currentLeft = 0f > _deltaX;

            if (isPlayerOnLeft != _currentLeft)
            {
                isPlayerOnLeft = _currentLeft;
                TriggerPositioningTween();
            }
        }
    }

    // 떠 있는 채로 부모가 꺼졌다 켜지면(화면 전환 등) 가리는 영역을 함께 내렸다 다시 올린다.
    private void OnEnable()
    {
        if (true == isOnShow && true == bHasOccluderTarget)
            UpdateOccluder(occluderTargetPos);
    }

    private void OnDisable()
    {
        WorldPopupOccluders.Remove(this);
    }

    private void OnDestroy()
    {
        WorldPopupOccluders.Remove(this);
        LogSwapInfoChangedEvent -= HandleLogSwapInfoChanged;
        LogSwapExecutedEvent -= HandleLogSwapExecuted;
        ClearAllSwapIndicators(true);

        if (null != positioningTween && true == positioningTween.IsActive())
            positioningTween.Kill();

        storageSlots?.Clear();
    }
}
