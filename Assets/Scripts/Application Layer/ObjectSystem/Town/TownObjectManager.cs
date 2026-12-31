using System;
using System.Collections.Generic;
using UnityEngine;

public class TownObjectManager : MonoBehaviour, ITownObjSystemCH
{
    //이벤트
    public event Action<bool> OffroadInteractStateChangedEvent;
    public event Action PortalActivatedEvent;
    public event Action PortalDeActivatedEvent;

    //외부 의존성
    private IEnvironmentProvider environmentProvider;
    private InputManager inputManager;

    //내부 의존성
    [Header("Portal")]
    [SerializeField] private OffroadVehicleObj offroadVehiclePrefab;
    [SerializeField] private Transform portalSpawnPoint;

    [Header("Optimization")]
    [SerializeField] private bool enableCulling = false;
    [SerializeField] private float cullingDistance = 25; // 거리 컬링 기준
    private CullingGroup cullingGroup;
    private BoundingSphere[] spheres;
    private float[] cullingDistances;
    private CullingGroup.StateChanged onCullingStateChangedDelegate;
    private Camera mainCam; // 최적화: 카메라 캐싱

    //내부 상태
    public OffroadVehicleObj offroadVehicle { get; private set; }
    private TreeObj[] trees;
    public IReadOnlyList<TreeObj> Trees => trees;

    // Town 소유 나무 루트. 씬 전체를 뒤지면 InDungeonObjectManager가 풀링 중인 나무(비활성/죽은 나무 포함)까지
    // 함께 잡혀서 Town 진입 시 되살아나 보이는 문제가 있어, 이 루트 하위만 탐색하도록 범위를 제한한다.
    private const string TreeRootName = "Trees";
    private Transform treeRoot;

    // 최적화: 인덱스 기반 관리로 HashSet 제거 및 O(1) 처리
    private List<TreeObj> activeTreesForUpdate = new List<TreeObj>(200);
    public IReadOnlyList<TreeObj> ActiveTrees => activeTreesForUpdate;

    // 나무 외에 그림자 판정에 참여하는 건물(Tent, ShopNPC 등). 마을에 고정 배치되어 씬 시작 시 한 번만 등록된다.
    private readonly List<IShadowCaster> buildingShadowCasters = new List<IShadowCaster>(4);
    public IReadOnlyList<IShadowCaster> BuildingShadowCasters => buildingShadowCasters;

    public void RegisterBuildingShadowCaster(IShadowCaster _caster)
    {
        if (_caster == null || buildingShadowCasters.Contains(_caster)) return;
        buildingShadowCasters.Add(_caster);
    }

    private bool bCanTravel = true;

    // 제재소 활성 가공 라인 수. 증설 자리에 있던 나무(TownTreeRemovedByLineExpansion)를 치울지 정한다.
    // 던전에 있는 동안(trees == null) 바뀌어도 값만 기억했다가 다음 ReadyObj에서 반영한다.
    private int processLineCount = 1;

    // 엔딩 특성(소풍 바구니) 보유 여부. 이 상태로 오프로드에 타면 엔딩이 시작된다.
    private bool bHasPicnicBasket;
    public bool HasPicnicBasket => bHasPicnicBasket;

    // 특성 창(TentUI)이 열려 있는지. 열린 채 소풍 바구니를 찍으면 상자 모습은 그대로 두었다가(bPicnicBasketRevealPending)
    // 창이 닫힐 때 전리품 진화 연출과 함께 바구니로 바꾼다. 세이브 불러오기·디버그 창 등 창 밖에서 켜면 바로 바뀐다.
    private bool bTentUIOpen;
    private bool bPicnicBasketRevealPending;

    [SerializeField] private TreeVisualDataBase treeVisualDataBase;

    private IInventory characterInventory;
    private OffroadContainer offroadContainer;

    [SerializeField] private Transform townReturnPoint;

    private Character character;

    public float treeGrowTime = 10f;

    public void Initialize(IEnvironmentProvider _environmentProvider, InputManager _inputManager,
    IInventory _characterInventory, OffroadContainer _offroadContainer)
    {
        environmentProvider = _environmentProvider;
        inputManager = _inputManager;
        mainCam = Camera.main;
        characterInventory = _characterInventory;
        offroadContainer = _offroadContainer;

        // CullingGroup 및 거리 배열 미리 생성하여 재사용
        if (enableCulling)
        {
            if (cullingGroup == null)
            {
                cullingGroup = new CullingGroup();
                onCullingStateChangedDelegate = OnCullingStateChanged;
                cullingGroup.onStateChanged = onCullingStateChangedDelegate;
            }

            cullingDistances = new float[] { cullingDistance };
        }
    }

    public void Release()
    {
        ReleaseEvents();
    }

    public void SetCharacter(Character _character)
    {
        character = _character;
    }

    public void ReadyObj()
    {
        if (offroadVehicle == null)
        {
            offroadVehicle = Instantiate(offroadVehiclePrefab);
            offroadVehicle.transform.position = portalSpawnPoint.position;
            offroadVehicle.Initialize(PortalType.ToDungeonPortal, environmentProvider, inputManager, characterInventory, offroadContainer,
            character.centerTransform);
            offroadVehicle.ResetObject();
            offroadVehicle.SetCanTravel(bCanTravel);
        }
        else
        {
            offroadVehicle.ResetObject();
            offroadVehicle.SetCanTravel(bCanTravel);
        }

        offroadVehicle.SetVisualActive(true);
        offroadVehicle.DeActivateRepairBox();
        bTentUIOpen = false;
        bPicnicBasketRevealPending = false;
        offroadVehicle.SetPicnicBasket(bHasPicnicBasket);
        if (NewGamePlusMode.IsActive) NGPlusTownAirplane.Of(this).TownReady();
        
        if (treeRoot == null)
        {
            GameObject treeRootObj = GameObject.Find(TreeRootName);
            if (treeRootObj != null)
            {
                treeRoot = treeRootObj.transform;
            }
        }

        trees = treeRoot != null
            ? treeRoot.GetComponentsInChildren<TreeObj>(true)
            : Array.Empty<TreeObj>();

        if (trees != null && trees.Length > 0)
        {
            for (int i = 0; i < trees.Length; i++)
            {
                if (trees[i] != null)
                {
                    trees[i].Initialize(environmentProvider);
                    trees[i].BTreeShadowSet = false;

                    TreeType type = trees[i].GetCustomTreeType();
                    TreeGrade grade = TreeGrade.Normal;

                    trees[i].ApplyData(new TreeData(type, grade, treeVisualDataBase.Get(type), default));
                    trees[i].SetSortOrder();
                    trees[i].DisableOutline();
                }
            }

            if (enableCulling)
            {
                // BoundingSphere 배열 크기 최적화 및 캐싱
                if (spheres == null || spheres.Length < trees.Length)
                {
                    spheres = new BoundingSphere[trees.Length];
                }

                SetupCullingGroup();
            }
            else
            {
                activeTreesForUpdate.Clear();
                for (int i = 0; i < trees.Length; i++)
                {
                    if (trees[i] != null)
                    {
                        if (IsRemovedByLineExpansion(trees[i]))
                        {
                            trees[i].gameObject.SetActive(false);
                            trees[i].UpdateIndex = -1;
                            continue;
                        }

                        trees[i].gameObject.SetActive(true);
                        trees[i].UpdateIndex = activeTreesForUpdate.Count;
                        activeTreesForUpdate.Add(trees[i]);
                    }
                }
            }
        }

        BindEvents();
    }

    public Transform GetPortalTransform()
    {
        return offroadVehicle.transform;
    }

    public Transform GetTownReturnPoint()
    {
        return townReturnPoint;
    }

    private void SetupCullingGroup()
    {
        if (!enableCulling) return;

        if (mainCam == null) mainCam = Camera.main;

        // CullingGroup을 새로 생성하지 않고 기존 객체 설정만 갱신
        cullingGroup.targetCamera = mainCam;

        for (int i = 0; i < trees.Length; i++)
        {
            spheres[i].position = trees[i].transform.position;
            spheres[i].radius = 3f;
        }

        cullingGroup.SetBoundingSpheres(spheres);
        cullingGroup.SetBoundingSphereCount(trees.Length);

        // 캐싱된 배열 사용 (할당 방지)
        cullingDistances[0] = cullingDistance;
        cullingGroup.SetBoundingDistances(cullingDistances);
        cullingGroup.SetDistanceReferencePoint(mainCam.transform);

        // 초기 상태 갱신
        activeTreesForUpdate.Clear();
        for (int i = 0; i < trees.Length; i++)
        {
            bool isVisible = cullingGroup.IsVisible(i);
            bool isNear = cullingGroup.GetDistance(i) == 0;
            bool shouldBeActive = isVisible && isNear && false == IsRemovedByLineExpansion(trees[i]);

            if (trees[i].gameObject.activeSelf != shouldBeActive)
                trees[i].gameObject.SetActive(shouldBeActive);

            if (shouldBeActive)
            {
                trees[i].UpdateIndex = activeTreesForUpdate.Count;
                activeTreesForUpdate.Add(trees[i]);
            }
            else
            {
                trees[i].UpdateIndex = -1;
            }
        }
    }

    private void OnCullingStateChanged(CullingGroupEvent ev)
    {
        if (!enableCulling) return;

        if (trees == null)
            return;

        if (ev.index >= trees.Length) return;

        bool shouldBeActive = ev.isVisible && (ev.currentDistance == 0);
        TreeObj tree = trees[ev.index];

        if (tree == null)
            return;

        if (shouldBeActive && IsRemovedByLineExpansion(tree))
            shouldBeActive = false;

        if (tree.gameObject.activeSelf != shouldBeActive)
        {
            tree.gameObject.SetActive(shouldBeActive);
        }

        if (shouldBeActive)
        {
            // 최적화: 인덱스 기반 O(1) 추가
            if (tree.UpdateIndex == -1)
            {
                tree.UpdateIndex = activeTreesForUpdate.Count;
                activeTreesForUpdate.Add(tree);
            }
        }
        else
        {
            // 최적화: Swap-with-last 기반 O(1) 삭제
            int idx = tree.UpdateIndex;
            if (idx != -1 && idx < activeTreesForUpdate.Count)
            {
                int lastIdx = activeTreesForUpdate.Count - 1;
                if (idx != lastIdx)
                {
                    TreeObj lastTree = activeTreesForUpdate[lastIdx];
                    activeTreesForUpdate[idx] = lastTree;
                    lastTree.UpdateIndex = idx;
                }
                activeTreesForUpdate.RemoveAt(lastIdx);
                tree.UpdateIndex = -1;
            }
        }
    }

    private void Update()
    {
        if (trees == null || trees.Length == 0)
            return;

        // 버그 수정: ManualUpdate 중 리스트 변형에 대비하여 역순 순회
        for (int i = activeTreesForUpdate.Count - 1; i >= 0; i--)
        {
            activeTreesForUpdate[i].ManualUpdate();
        }
    }

    private void OnDestroy()
    {
        if (cullingGroup != null)
        {
            cullingGroup.onStateChanged = null;
            cullingGroup.Dispose();
            cullingGroup = null;
        }
        ReleaseEvents();
    }

    private void BindEvents()
    {
        if (offroadVehicle == null) return;

        offroadVehicle.PortalActivated -= PortalActivated;
        offroadVehicle.PortalActivated += PortalActivated;

        offroadVehicle.PortalDeActivatedEvent -= PortalDeActivated;
        offroadVehicle.PortalDeActivatedEvent += PortalDeActivated;

        offroadVehicle.OffroadInteractStateChangedEvent -= OffroadInteractStateChanged;
        offroadVehicle.OffroadInteractStateChangedEvent += OffroadInteractStateChanged;
    }

    private void ReleaseEvents()
    {
        if (offroadVehicle != null)
        {
            offroadVehicle.PortalActivated -= PortalActivated;
            offroadVehicle.PortalDeActivatedEvent -= PortalDeActivated;
            offroadVehicle.OffroadInteractStateChangedEvent -= OffroadInteractStateChanged;
        }
    }

    private void PortalActivated()
    {
        PortalActivatedEvent?.Invoke();
    }

    public void ClearObjManager()
    {
        offroadVehicle.SetVisualActive(false);
        offroadVehicle.gameObject.SetActive(false);
        // 참조를 해제하지 않고 개수만 0으로 설정하여 재할당 방지
        if (cullingGroup != null)
        {
            cullingGroup.SetBoundingSphereCount(0);
        }

        for (int i = 0; i < activeTreesForUpdate.Count; i++)
        {
            activeTreesForUpdate[i].UpdateIndex = -1;
        }

        activeTreesForUpdate.Clear();

        trees = null;
    }

    /// <summary>
    /// 제재소 활성 가공 라인 수가 바뀌었을 때(증설/철거, 세이브 로드, 마을 진입) 호출된다.
    /// 증설 자리에 있던 나무를 치우거나(라인 수 도달) 되살린다. 마을 밖이면 값만 기억한다.
    /// </summary>
    public void SetProcessLineCount(int _activeLineCount)
    {
        processLineCount = _activeLineCount;

        if (trees == null) return;

        for (int i = 0; i < trees.Length; i++)
        {
            TreeObj tree = trees[i];
            if (tree == null) continue;
            if (false == tree.TryGetComponent(out TownTreeRemovedByLineExpansion _)) continue;

            if (IsRemovedByLineExpansion(tree))
            {
                if (tree.gameObject.activeSelf) tree.gameObject.SetActive(false);
                RemoveFromActiveTrees(tree);
            }
            else if (false == enableCulling && false == tree.gameObject.activeSelf)
            {
                // 컬링을 쓰면 다음 컬링 갱신이 알아서 다시 켠다.
                tree.gameObject.SetActive(true);
                if (tree.UpdateIndex == -1)
                {
                    tree.UpdateIndex = activeTreesForUpdate.Count;
                    activeTreesForUpdate.Add(tree);
                }
            }
        }
    }

    private bool IsRemovedByLineExpansion(TreeObj _tree)
    {
        return _tree.TryGetComponent(out TownTreeRemovedByLineExpansion marker) && marker.ShouldBeRemoved(processLineCount);
    }

    // Swap-with-last 기반 O(1) 삭제 (OnCullingStateChanged와 같은 방식)
    private void RemoveFromActiveTrees(TreeObj _tree)
    {
        int idx = _tree.UpdateIndex;
        if (idx != -1 && idx < activeTreesForUpdate.Count)
        {
            int lastIdx = activeTreesForUpdate.Count - 1;
            if (idx != lastIdx)
            {
                TreeObj lastTree = activeTreesForUpdate[lastIdx];
                activeTreesForUpdate[idx] = lastTree;
                lastTree.UpdateIndex = idx;
            }
            activeTreesForUpdate.RemoveAt(lastIdx);
        }
        _tree.UpdateIndex = -1;
    }

    public void CanTravel()
    {
        SetCanTravel(true);
    }

    /// <summary>
    /// 마을에 있는 OffroadVehicle의 상호작용 가능 여부를 직접 지정한다. 다음에 ReadyObj()가 호출될
    /// 때(재입장 등)도 이 값이 유지되도록 내부 필드도 함께 갱신한다.
    /// </summary>
    public void SetCanTravel(bool _bCanTravel)
    {
        bCanTravel = _bCanTravel;

        if (offroadVehicle != null)
            offroadVehicle.SetCanTravel(bCanTravel);
    }

    /// <summary>[새 게임+ 전용] 감사 티켓(엔딩 특성). 오프로드가 프로펠러기로 바뀐다.</summary>
    public void SetAppreciationTicket(bool _bTicket)
    {
        if (NewGamePlusMode.IsActive) NGPlusTownAirplane.Of(this).SetTicket(_bTicket);
    }

    public void SetPicnicBasket(bool _bPicnicBasket)
    {
        bool bNewlyAcquired = _bPicnicBasket && false == bHasPicnicBasket;
        bHasPicnicBasket = _bPicnicBasket;

        // 특성 창에서 새로 찍었으면 창이 닫힐 때(SetTentUIOpen(false)) 연출과 함께 바꾼다. 엔딩 조건(HasPicnicBasket)은 지금 바로 켜진다.
        if (bNewlyAcquired && bTentUIOpen && offroadVehicle != null)
        {
            bPicnicBasketRevealPending = true;
            return;
        }

        bPicnicBasketRevealPending = false;
        if (offroadVehicle != null)
            offroadVehicle.SetPicnicBasket(bHasPicnicBasket);
    }

    /// <summary>특성 창이 열리고 닫힐 때 TownSystem이 알린다. 닫힐 때 보류해 둔 소풍 바구니 전환 연출을 재생한다.</summary>
    public void SetTentUIOpen(bool _bOpen)
    {
        bTentUIOpen = _bOpen;
        if (NewGamePlusMode.IsActive) NGPlusTownAirplane.Of(this).SetTentUIOpen(_bOpen);
        if (true == _bOpen || false == bPicnicBasketRevealPending) return;

        bPicnicBasketRevealPending = false;
        if (bHasPicnicBasket && offroadVehicle != null)
            offroadVehicle.PlayPicnicBasketReveal();
    }

    public void TeleportUIClosed()
    {
        if (offroadVehicle != null)
        {
            offroadVehicle.SetUIActivated(false);
        }
    }

    private void PortalDeActivated()
    {
        PortalDeActivatedEvent?.Invoke();
    }

    private void OffroadInteractStateChanged(bool _boolean)
    {
        OffroadInteractStateChangedEvent?.Invoke(_boolean);
    }
}
