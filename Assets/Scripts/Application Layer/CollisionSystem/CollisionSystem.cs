using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

/// <summary>
/// 충돌 연산에 필요한 최소한의 데이터만 담은 구조체입니다.
/// </summary>
public struct CollisionEntity
{
    public Vector2 center;
    public float radius;
    public int layerBit;
    public IStaticCollidable owner;
    public int gridIndex; // 최적화: 자신이 속한 그리드 인덱스 저장
    public bool isStatic; // 최적화: 스테틱 여부 저장
}

public interface IStaticCollidable
{
    Vector2 Position { get; }
    Vector2 Offset { get; }
    float Radius { get; }
    int Layer { get; }
}

public class CollisionSystem : MonoBehaviour
{
    private static CollisionSystem instance;
    public static CollisionSystem Instance
    {
        get
        {
            if (instance == null) return null;
            return instance;
        }
    }

    [Header("Grid Settings")]
    [SerializeField] private float cellSize = 1.5f;
    [SerializeField] private Vector2Int gridCount = new Vector2Int(200, 200);
    [SerializeField] private Vector2 gridOrigin = new Vector2(-150, -150);
    [SerializeField] private int maxEntities = 10000; // 최대 관리 객체 수

    [Header("Diagnostics")]
    [SerializeField, Tooltip("사용 슬롯이 이 비율을 넘으면 경고를 남긴다(0~1). 풀 고갈 추적용.")]
    private float poolUsageWarnRatio = 0.8f;

    // 로그 폭주 방지용 1회성 플래그. ClearAll()에서 다시 열린다.
    private bool bPoolExhaustedLogged = false;
    private bool bPoolUsageWarned = false;

    /// <summary>현재 등록되어 슬롯을 점유 중인 객체 수.</summary>
    public int UsedEntityCount => ownerToEntityIndex != null ? ownerToEntityIndex.Count : 0;
    public int MaxEntityCount => maxEntities;

    /// <summary>
    /// 씬 전환 등 원하는 시점의 풀 사용량을 남긴다. 씬을 오갈수록 값이 계속 커지면
    /// 어딘가에서 Unregister가 누락되어 슬롯이 새고 있다는 뜻이다.
    /// </summary>
    public void LogPoolUsage(string _context)
    {
        Debug.Log($"[CollisionSystem] {_context} - 사용 슬롯 {UsedEntityCount}/{maxEntities}");
    }

#if UNITY_EDITOR
    // 씬 뷰 기즈모 설정. 기즈모는 에디터에서만 그려지므로 빌드에서 뺀다.
    [Header("Debug (빌드에는 포함되지 않음)")]
    [SerializeField] private bool showDebug = true;
    [SerializeField] private bool showFullGrid = false;
    [SerializeField] private Color objectColor = Color.cyan;
    [SerializeField] private Color activeGridColor = new Color(0, 1, 0, 0.1f);
#endif

    // 1번 최적화: 나눗셈 연산을 피하기 위한 역수 캐싱
    private float invCellSize;

    // Doubly Linked List in Array 구조
    private int[] staticHeads;
    private int[] dynamicHeads;
    private CollisionEntity[] entities;
    private int[] nextPointers;
    private int[] prevPointers; // 최적화: 이전 노드 추적용
    private int freeListHead;

    // 객체별 엔티티 인덱스 직접 추적 (O(1) 접근 핵심)
    private Dictionary<IStaticCollidable, int> ownerToEntityIndex;

    private void Awake()
    {
        if (instance == null) instance = this;
        else if (instance != this) { Destroy(gameObject); return; }

        InitializeGrids();
    }

    private void InitializeGrids()
    {
        invCellSize = 1f / cellSize;
        int _totalCells = gridCount.x * gridCount.y;

        // 그리드 헤드 배열 초기화 (-1은 비어있음을 의미)
        staticHeads = new int[_totalCells];
        dynamicHeads = new int[_totalCells];
        for (int i = 0; i < _totalCells; i++)
        {
            staticHeads[i] = -1;
            dynamicHeads[i] = -1;
        }

        // 엔티티 풀 및 연결 포인터 초기화
        entities = new CollisionEntity[maxEntities];
        nextPointers = new int[maxEntities];
        prevPointers = new int[maxEntities];

        // 프리 리스트(사용 가능한 빈 슬롯) 체인 생성
        for (int i = 0; i < maxEntities - 1; i++)
        {
            nextPointers[i] = i + 1;
            prevPointers[i] = -1;
        }
        nextPointers[maxEntities - 1] = -1;
        prevPointers[maxEntities - 1] = -1;
        freeListHead = 0;

        ownerToEntityIndex = new Dictionary<IStaticCollidable, int>(maxEntities);

        //Debug.Log($"<color=green><b>[CollisionSystem]</b> Doubly Linked Grid Initialized: {gridCount.x}x{gridCount.y} cells, Max Entities: {maxEntities}.</color>");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int WorldToGridIndex(Vector2 _worldPos)
    {
        int _x = Mathf.FloorToInt((_worldPos.x - gridOrigin.x) * invCellSize);
        int _y = Mathf.FloorToInt((_worldPos.y - gridOrigin.y) * invCellSize);

        if (_x < 0 || _x >= gridCount.x || _y < 0 || _y >= gridCount.y) return -1;
        return _x + _y * gridCount.x;
    }

    public void Register(IStaticCollidable _obj, bool _isStatic = true)
    {
        // 이미 등록된 경우 안전하게 제거 후 재등록 (중복/유령 방지)
        if (ownerToEntityIndex.ContainsKey(_obj))
        {
            Unregister(_obj, _isStatic);
        }

        int _gridIndex = WorldToGridIndex(_obj.Position + _obj.Offset);

        // 그리드 밖은 정상적인 상황이라 조용히 넘어간다.
        if (_gridIndex < 0) return;

        // 반면 풀 고갈은 지금까지 아무 흔적도 남기지 않고 실패해 왔다. 이 시점 이후로 등록되는 객체는
        // 충돌 판정에서 통째로 빠지므로 반드시 남긴다.
        // (ClearAll()은 타운 진입 시에만 호출되므로, 던전 재도전을 반복하는 동안에는 초기화되지 않고
        //  계속 누적된다 - 슬롯이 새고 있다면 여기서 먼저 드러난다)
        if (freeListHead == -1)
        {
            if (!bPoolExhaustedLogged)
            {
                bPoolExhaustedLogged = true;
                Debug.LogError($"[CollisionSystem] 엔티티 풀이 고갈되었습니다({maxEntities}개 전부 점유). " +
                    $"이후 Register 요청은 무시되어 충돌 판정에서 제외됩니다.");
            }
            return;
        }

        // 프리 리스트에서 슬롯 하나 할당
        int _newIdx = freeListHead;
        freeListHead = nextPointers[_newIdx];

        // 데이터 채우기
        entities[_newIdx] = CreateEntity(_obj, _gridIndex, _isStatic);

        // 해당 그리드 체인의 맨 앞에 삽입 (LIFO) 및 이중 연결 설정
        int[] _heads = _isStatic ? staticHeads : dynamicHeads;
        int _oldHead = _heads[_gridIndex];

        nextPointers[_newIdx] = _oldHead;
        prevPointers[_newIdx] = -1; // 새 헤드가 됨

        if (_oldHead != -1) prevPointers[_oldHead] = _newIdx;
        _heads[_gridIndex] = _newIdx;

        // 인덱스 기록 (엔티티 인덱스를 저장)
        ownerToEntityIndex[_obj] = _newIdx;

        // 고갈에 닿기 전에 미리 알 수 있도록 고수위 경고를 한 번 남긴다.
        if (!bPoolUsageWarned && ownerToEntityIndex.Count >= maxEntities * poolUsageWarnRatio)
        {
            bPoolUsageWarned = true;
            Debug.LogWarning($"[CollisionSystem] 엔티티 풀 사용량이 {ownerToEntityIndex.Count}/{maxEntities}에 도달했습니다. " +
                $"Unregister 누락으로 슬롯이 새고 있는지 확인이 필요합니다.");
        }
    }

    public void Unregister(IStaticCollidable _obj, bool _isStatic = true)
    {
        // 기록된 엔티티 인덱스가 없으면 이미 제거된 것
        if (!ownerToEntityIndex.TryGetValue(_obj, out int _idx)) return;

        // 방어: 이미 프리 리스트로 반환된 슬롯(owner == null)을 한 번 더 반환하려는 상황.
        // 그대로 진행하면 아래에서 nextPointers[_idx] = freeListHead(= _idx)로 자기 참조가 만들어지고,
        // 이후 이 슬롯을 재사용한 셀 체인을 순회할 때 while(_curr != -1)이 영원히 끝나지 않는다(게임 정지).
        // 링크를 건드리지 않고 매핑만 정리해 손상이 퍼지지 않게 한다.
        if (entities[_idx].owner == null)
        {
            Debug.LogError($"[CollisionSystem] Unregister: 슬롯 {_idx}은(는) 이미 해제된 상태입니다(이중 해제). " +
                $"프리 리스트 손상을 막기 위해 매핑만 제거합니다.");
            ownerToEntityIndex.Remove(_obj);
            return;
        }

        ref var _ent = ref entities[_idx];
        int _prev = prevPointers[_idx];
        int _next = nextPointers[_idx];

        // 1. 링크 연결 끊기 (O(1))
        if (_prev == -1) // 현재 노드가 헤드인 경우
        {
            int[] _heads = _ent.isStatic ? staticHeads : dynamicHeads;
            _heads[_ent.gridIndex] = _next;
        }
        else
        {
            nextPointers[_prev] = _next;
        }

        if (_next != -1) prevPointers[_next] = _prev;

        // 2. 슬롯을 프리 리스트로 반환
        _ent.owner = null;
        nextPointers[_idx] = freeListHead;
        prevPointers[_idx] = -1;
        freeListHead = _idx;

        // 기록 삭제
        ownerToEntityIndex.Remove(_obj);
    }

    public void ClearAll()
    {
        if (staticHeads == null || dynamicHeads == null) return;

        // 초기화 직전 사용량을 남긴다. ClearAll()은 타운 진입 시에만 호출되므로, 이 값이 매번
        // 커진다면 던전 쪽에서 Unregister가 누락되어 슬롯이 새고 있다는 뜻이다.
        LogPoolUsage("ClearAll 직전");

        bPoolExhaustedLogged = false;
        bPoolUsageWarned = false;

        int _totalCells = gridCount.x * gridCount.y;
        for (int i = 0; i < _totalCells; i++)
        {
            staticHeads[i] = -1;
            dynamicHeads[i] = -1;
        }

        for (int i = 0; i < maxEntities; i++)
        {
            entities[i].owner = null;
            nextPointers[i] = i + 1;
            prevPointers[i] = -1;
        }
        nextPointers[maxEntities - 1] = -1;
        freeListHead = 0;

        ownerToEntityIndex.Clear();

        //Debug.Log("<color=yellow><b>[CollisionSystem]</b> All colliders cleared and system reset.</color>");
    }

    public void UpdatePosition(IStaticCollidable _obj, Vector2 _newPos)
    {
        // 기존 엔티티 인덱스 확인
        if (!ownerToEntityIndex.TryGetValue(_obj, out int _idx)) return;

        int _newGridIdx = WorldToGridIndex(_newPos + _obj.Offset);
        ref var _ent = ref entities[_idx];

        if (_ent.gridIndex == _newGridIdx)
        {
            // 같은 셀이면 루프 없이 데이터만 즉시 갱신
            _ent.center = _newPos + _obj.Offset;
            return;
        }

        // 셀이 바뀌었으면 확실하게 제거 후 새 셀에 등록
        bool _wasStatic = _ent.isStatic;
        Unregister(_obj, _wasStatic);
        Register(_obj, _wasStatic);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private CollisionEntity CreateEntity(IStaticCollidable _obj, int _gridIdx, bool _isStatic)
    {
        return new CollisionEntity
        {
            center = _obj.Position + _obj.Offset,
            radius = _obj.Radius,
            layerBit = (1 << _obj.Layer),
            owner = _obj,
            gridIndex = _gridIdx,
            isStatic = _isStatic
        };
    }

    public bool CheckCollision(Vector2 _start, Vector2 _end, float _bulletRadius, int _layerMask, out IStaticCollidable _hitObject)
    {
        _hitObject = null;

        Vector2 _ab = _end - _start;
        float _ab2 = _ab.x * _ab.x + _ab.y * _ab.y;
        float _invAb2 = _ab2 > 0 ? 1f / _ab2 : 0;

        float _minX_val = (_start.x < _end.x ? _start.x : _end.x) - _bulletRadius;
        float _maxX_val = (_start.x > _end.x ? _start.x : _end.x) + _bulletRadius;
        float _minY_val = (_start.y < _end.y ? _start.y : _end.y) - _bulletRadius;
        float _maxY_val = (_start.y > _end.y ? _start.y : _end.y) + _bulletRadius;

        int _minX = Mathf.Clamp(Mathf.FloorToInt((_minX_val - gridOrigin.x) * invCellSize), 0, gridCount.x - 1);
        int _maxX = Mathf.Clamp(Mathf.FloorToInt((_maxX_val - gridOrigin.x) * invCellSize), 0, gridCount.x - 1);
        int _minY = Mathf.Clamp(Mathf.FloorToInt((_minY_val - gridOrigin.y) * invCellSize), 0, gridCount.y - 1);
        int _maxY = Mathf.Clamp(Mathf.FloorToInt((_maxY_val - gridOrigin.y) * invCellSize), 0, gridCount.y - 1);

        for (int x = _minX; x <= _maxX; x++)
        {
            for (int y = _minY; y <= _maxY; y++)
            {
                int _index = x + y * gridCount.x;
                if (InternalCheck(staticHeads[_index], _start, _ab, _invAb2, _bulletRadius, _layerMask, out _hitObject)) return true;
                if (InternalCheck(dynamicHeads[_index], _start, _ab, _invAb2, _bulletRadius, _layerMask, out _hitObject)) return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 셀 체인은 nextPointers를 -1이 나올 때까지 따라가는 구조라, 체인에 순환이 한 번이라도 생기면
    /// 그 자리에서 게임(에디터 포함)이 통째로 멈춘다. 한 체인의 길이가 전체 슬롯 수를 넘을 수 없다는
    /// 점을 이용해 순환을 감지하고, 멈추는 대신 에러를 남기고 빠져나오기 위한 공통 로그.
    /// </summary>
    private void LogChainCycleDetected(string _caller, int _headIdx, int _currIdx)
    {
        Debug.LogError($"[CollisionSystem] {_caller}: 충돌 체인에서 순환이 감지되어 순회를 중단합니다. " +
            $"(head={_headIdx}, curr={_currIdx}, maxEntities={maxEntities})");
    }

    private bool InternalCheck(int _headIdx, Vector2 _start, Vector2 _ab, float _invAb2, float _bulletRadius, int _mask, out IStaticCollidable _hit)
    {
        _hit = null;
        int _curr = _headIdx;
        int _visited = 0;
        while (_curr != -1)
        {
            if (++_visited > maxEntities)
            {
                LogChainCycleDetected(nameof(InternalCheck), _headIdx, _curr);
                break;
            }

            ref var _ent = ref entities[_curr];
            if ((_ent.layerBit & _mask) != 0)
            {
                float _combinedRadius = _bulletRadius + _ent.radius;
                if (SqrDistancePointToSegmentOptimized(_start, _ab, _invAb2, _ent.center) < _combinedRadius * _combinedRadius)
                {
                    _hit = _ent.owner;
                    return true;
                }
            }
            _curr = nextPointers[_curr];
        }
        return false;
    }

    /// <summary>
    /// 선분(_start → _end)까지 거리가 (_radius + 물체 반지름) 이하인 물체를 모은다(새 게임+ 벌목 로봇+ 관통 투사체용).
    /// 선분을 감싸는 사각형의 칸 가운데 선분에서 먼 칸은 건너뛴다(화면을 가로지르는 긴 선분도 지나가는 칸만 훑는다).
    /// _maxEntityRadius는 칸을 건너뛸 때 쓰는 물체 반지름 상한이다. 물체는 한 칸에만 들어 있어 결과에 중복이 없다.
    /// </summary>
    public void GetCollidablesNearSegment(Vector2 _start, Vector2 _end, float _radius, float _maxEntityRadius, int _layerMask, List<IStaticCollidable> _results)
    {
        _results.Clear();

        Vector2 _ab = _end - _start;
        float _ab2 = _ab.x * _ab.x + _ab.y * _ab.y;
        float _invAb2 = _ab2 > 0f ? 1f / _ab2 : 0f;
        float _reach = _radius + _maxEntityRadius;

        int _minX = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(_start.x, _end.x) - _reach - gridOrigin.x) * invCellSize), 0, gridCount.x - 1);
        int _maxX = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(_start.x, _end.x) + _reach - gridOrigin.x) * invCellSize), 0, gridCount.x - 1);
        int _minY = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(_start.y, _end.y) - _reach - gridOrigin.y) * invCellSize), 0, gridCount.y - 1);
        int _maxY = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(_start.y, _end.y) + _reach - gridOrigin.y) * invCellSize), 0, gridCount.y - 1);

        // 칸 안의 어떤 점도 칸 중심에서 반 대각선 이상 떨어지지 않으므로, 중심이 (반 대각선 + _reach)보다 멀면 그 칸엔 맞는 물체가 없다.
        float _cellHalfDiag = cellSize * 0.7072f;
        float _cellReach = _cellHalfDiag + _reach;
        float _cellReachSq = _cellReach * _cellReach;

        for (int x = _minX; x <= _maxX; x++)
        {
            float _cx = gridOrigin.x + (x + 0.5f) * cellSize;
            for (int y = _minY; y <= _maxY; y++)
            {
                float _cy = gridOrigin.y + (y + 0.5f) * cellSize;
                if (SqrDistancePointToSegmentOptimized(_start, _ab, _invAb2, new Vector2(_cx, _cy)) > _cellReachSq) continue;

                int _index = x + y * gridCount.x;
                InternalCollectNearSegment(staticHeads[_index], _start, _ab, _invAb2, _radius, _layerMask, _results);
                InternalCollectNearSegment(dynamicHeads[_index], _start, _ab, _invAb2, _radius, _layerMask, _results);
            }
        }
    }

    private void InternalCollectNearSegment(int _headIdx, Vector2 _start, Vector2 _ab, float _invAb2, float _radius, int _mask, List<IStaticCollidable> _results)
    {
        int _curr = _headIdx;
        int _visited = 0;
        while (_curr != -1)
        {
            if (++_visited > maxEntities)
            {
                LogChainCycleDetected(nameof(InternalCollectNearSegment), _headIdx, _curr);
                break;
            }

            ref var _ent = ref entities[_curr];
            if ((_ent.layerBit & _mask) != 0)
            {
                float _combinedRadius = _radius + _ent.radius;
                if (SqrDistancePointToSegmentOptimized(_start, _ab, _invAb2, _ent.center) <= _combinedRadius * _combinedRadius)
                {
                    _results.Add(_ent.owner);
                }
            }
            _curr = nextPointers[_curr];
        }
    }

    public void GetCollidablesInRadius(Vector2 _center, float _radius, int _layerMask, List<IStaticCollidable> _results)
    {
        _results.Clear();

        GetRadiusCellRange(_center, _radius, out int _minX, out int _maxX, out int _minY, out int _maxY);

        for (int x = _minX; x <= _maxX; x++)
        {
            for (int y = _minY; y <= _maxY; y++)
            {
                int _index = x + y * gridCount.x;

                InternalCollect(staticHeads[_index], _center, _radius, _layerMask, _results);
                InternalCollect(dynamicHeads[_index], _center, _radius, _layerMask, _results);
            }
        }
    }

    /// <summary>
    /// GetCollidablesInRadius(_center, _radius, _layerMask)의 결과 가운데, 호출자가 "위치가 _keepRect 밖이거나
    /// _ellipseCenter 기준 등각 타원 거리(dx, dy × _yScale)가 (_keepInner, _keepOuter] 밖이면 버린다"는 판정으로
    /// 버릴 것이 확실한 셀만 건너뛴 결과를 담는다. 남는 물체의 내용과 순서는 GetCollidablesInRadius 뒤에 그 판정을 한 것과 같다
    /// (셀을 같은 x → y 순으로 돌고, 셀마다 같은 체인을 같은 거리식으로 담는다).
    /// 셀을 건너뛸지는 셀 사각형을 (_positionSlack + 셀 경계 반올림 여유)만큼 넓힌 영역 전체로 판단한다. _positionSlack은 호출자가 판정에 쓰는
    /// 위치와 격자에 등록된 중심(Position + Offset)의 차이보다 커야 한다. _keepInner가 음수면 안쪽은 건너뛰지 않는다.
    /// </summary>
    public void GetCollidablesInRadiusEllipseBand(Vector2 _center, float _radius, int _layerMask, List<IStaticCollidable> _results,
        Rect _keepRect, Vector2 _ellipseCenter, float _yScale, float _keepInner, float _keepOuter, float _positionSlack)
    {
        _results.Clear();

        GetRadiusCellRange(_center, _radius, out int _minX, out int _maxX, out int _minY, out int _maxY);

        // 셀 배정(FloorToInt)이 경계에서 float 오차로 옆 칸이 될 수 있는 만큼의 여유를 더한다.
        double _slack = (double)_positionSlack + cellSize * 0.01;
        double _innerSq = _keepInner < 0f ? -1.0 : (double)_keepInner * _keepInner;
        double _outerSq = (double)_keepOuter * _keepOuter;

        for (int x = _minX; x <= _maxX; x++)
        {
            double _x0 = gridOrigin.x + (double)x * cellSize - _slack;
            double _x1 = gridOrigin.x + (double)(x + 1) * cellSize + _slack;
            if (_x1 < _keepRect.xMin || _x0 > _keepRect.xMax) continue;

            double _dxNear = _ellipseCenter.x < _x0 ? _x0 - _ellipseCenter.x : (_ellipseCenter.x > _x1 ? _ellipseCenter.x - _x1 : 0.0);
            double _dxFar = System.Math.Max(System.Math.Abs(_x0 - _ellipseCenter.x), System.Math.Abs(_x1 - _ellipseCenter.x));

            for (int y = _minY; y <= _maxY; y++)
            {
                double _y0 = gridOrigin.y + (double)y * cellSize - _slack;
                double _y1 = gridOrigin.y + (double)(y + 1) * cellSize + _slack;
                if (_y1 < _keepRect.yMin || _y0 > _keepRect.yMax) continue;

                // 타원 거리는 가로·세로를 따로 늘린 거리라, 사각형 안 최솟값은 중심을 사각형에 붙인 점, 최댓값은 가장 먼 모서리다.
                double _dyNear = (_ellipseCenter.y < _y0 ? _y0 - _ellipseCenter.y : (_ellipseCenter.y > _y1 ? _ellipseCenter.y - _y1 : 0.0)) * _yScale;
                if (_dxNear * _dxNear + _dyNear * _dyNear > _outerSq) continue;

                double _dyFar = System.Math.Max(System.Math.Abs(_y0 - _ellipseCenter.y), System.Math.Abs(_y1 - _ellipseCenter.y)) * _yScale;
                if (_dxFar * _dxFar + _dyFar * _dyFar < _innerSq) continue;

                int _index = x + y * gridCount.x;

                InternalCollect(staticHeads[_index], _center, _radius, _layerMask, _results);
                InternalCollect(dynamicHeads[_index], _center, _radius, _layerMask, _results);
            }
        }
    }

    /// <summary>
    /// GetCollidablesInRadius를 서로 다른 두 원에 대해 각각 부른 것과 같은 결과(내용과 순서 모두)를,
    /// 겹치는 셀의 체인을 한 번만 훑어서 만든다.
    ///
    /// 아이템 감지가 "흡입 반경"과 "화면 전체"를 같은 틱에 따로 질의하는데, 흡입 반경이 화면만큼 커지면 두 질의가
    /// 거의 같은 셀들을 두 번 훑게 된다. 순서가 같은 이유: 단독 질의는 x → y 순으로 셀을 돌며 셀마다 static 체인,
    /// dynamic 체인 순으로 담는다. 여기서는 두 범위를 합친 사각형을 같은 순서로 돌고, 각 셀이 그 원의 원래 범위
    /// 안일 때만 그 원의 결과에 담으므로 각 결과는 단독 질의가 돌았을 셀만, 같은 순서로 담는다. 거리 판정식도 같다.
    /// </summary>
    public void GetCollidablesInTwoRadii(Vector2 _centerA, float _radiusA, List<IStaticCollidable> _resultsA,
        Vector2 _centerB, float _radiusB, List<IStaticCollidable> _resultsB, int _layerMask)
    {
        _resultsA.Clear();
        _resultsB.Clear();

        GetRadiusCellRange(_centerA, _radiusA, out int _aMinX, out int _aMaxX, out int _aMinY, out int _aMaxY);
        GetRadiusCellRange(_centerB, _radiusB, out int _bMinX, out int _bMaxX, out int _bMinY, out int _bMaxY);

        int _minX = Mathf.Min(_aMinX, _bMinX);
        int _maxX = Mathf.Max(_aMaxX, _bMaxX);
        int _minY = Mathf.Min(_aMinY, _bMinY);
        int _maxY = Mathf.Max(_aMaxY, _bMaxY);

        for (int x = _minX; x <= _maxX; x++)
        {
            bool _inAX = x >= _aMinX && x <= _aMaxX;
            bool _inBX = x >= _bMinX && x <= _bMaxX;
            if (!_inAX && !_inBX) continue;

            for (int y = _minY; y <= _maxY; y++)
            {
                bool _inA = _inAX && y >= _aMinY && y <= _aMaxY;
                bool _inB = _inBX && y >= _bMinY && y <= _bMaxY;
                if (!_inA && !_inB) continue;

                int _index = x + y * gridCount.x;

                InternalCollectTwo(staticHeads[_index], _layerMask, _inA, _centerA, _radiusA, _resultsA, _inB, _centerB, _radiusB, _resultsB);
                InternalCollectTwo(dynamicHeads[_index], _layerMask, _inA, _centerA, _radiusA, _resultsA, _inB, _centerB, _radiusB, _resultsB);
            }
        }
    }

    /// <summary>
    /// 반지름 질의가 훑을 셀 범위. GetCollidablesInRadius와 GetCollidablesInTwoRadii가 같은 범위를 쓰도록 한 곳에 둔다.
    /// </summary>
    private void GetRadiusCellRange(Vector2 _center, float _radius, out int _minX, out int _maxX, out int _minY, out int _maxY)
    {
        // 1. 중심점이 위치한 셀 인덱스를 먼저 찾습니다.
        int _centerX = Mathf.FloorToInt((_center.x - gridOrigin.x) * invCellSize);
        int _centerY = Mathf.FloorToInt((_center.y - gridOrigin.y) * invCellSize);

        // 2. 반지름이 커버할 수 있는 셀의 칸 수(Span)를 계산합니다.
        // 경계선에 걸쳐 있을 때를 대비해 CeilToInt + 1로 여유 있게 범위를 잡습니다.
        int _span = Mathf.CeilToInt(_radius * invCellSize) + 1;

        _minX = Mathf.Clamp(_centerX - _span, 0, gridCount.x - 1);
        _maxX = Mathf.Clamp(_centerX + _span, 0, gridCount.x - 1);
        _minY = Mathf.Clamp(_centerY - _span, 0, gridCount.y - 1);
        _maxY = Mathf.Clamp(_centerY + _span, 0, gridCount.y - 1);
    }

    /// <summary>InternalCollect를 두 원에 대해 한 번의 체인 순회로 수행한다. 판정식은 InternalCollect와 같다.</summary>
    private void InternalCollectTwo(int _headIdx, int _mask,
        bool _inA, Vector2 _centerA, float _radiusA, List<IStaticCollidable> _resultsA,
        bool _inB, Vector2 _centerB, float _radiusB, List<IStaticCollidable> _resultsB)
    {
        int _curr = _headIdx;
        int _visited = 0;
        while (_curr != -1)
        {
            if (++_visited > maxEntities)
            {
                LogChainCycleDetected(nameof(InternalCollectTwo), _headIdx, _curr);
                break;
            }

            ref var _ent = ref entities[_curr];
            if ((_ent.layerBit & _mask) != 0)
            {
                if (_inA)
                {
                    float _combinedRadius = _radiusA + _ent.radius;
                    float _dx = _ent.center.x - _centerA.x;
                    float _dy = _ent.center.y - _centerA.y;
                    if ((_dx * _dx + _dy * _dy) <= _combinedRadius * _combinedRadius)
                    {
                        _resultsA.Add(_ent.owner);
                    }
                }

                if (_inB)
                {
                    float _combinedRadius = _radiusB + _ent.radius;
                    float _dx = _ent.center.x - _centerB.x;
                    float _dy = _ent.center.y - _centerB.y;
                    if ((_dx * _dx + _dy * _dy) <= _combinedRadius * _combinedRadius)
                    {
                        _resultsB.Add(_ent.owner);
                    }
                }
            }
            _curr = nextPointers[_curr];
        }
    }

    /// <summary>
    /// 지정된 위치를 포함한 주변 9개 셀의 모든 충돌체를 수집합니다. (거리 체크 없이 레이어만 필터링)
    /// </summary>
    public void GetCollidablesInSurroundingCells(Vector2 _position, int _layerMask, List<IStaticCollidable> _results)
    {
        _results.Clear();

        int _centerX = Mathf.FloorToInt((_position.x - gridOrigin.x) * invCellSize);
        int _centerY = Mathf.FloorToInt((_position.y - gridOrigin.y) * invCellSize);

        int _minX = Mathf.Clamp(_centerX - 1, 0, gridCount.x - 1);
        int _maxX = Mathf.Clamp(_centerX + 1, 0, gridCount.x - 1);
        int _minY = Mathf.Clamp(_centerY - 1, 0, gridCount.y - 1);
        int _maxY = Mathf.Clamp(_centerY + 1, 0, gridCount.y - 1);

        for (int x = _minX; x <= _maxX; x++)
        {
            for (int y = _minY; y <= _maxY; y++)
            {
                int _index = x + y * gridCount.x;
                InternalCollectByLayer(staticHeads[_index], _layerMask, _results);
                InternalCollectByLayer(dynamicHeads[_index], _layerMask, _results);
            }
        }
    }

    private void InternalCollect(int _headIdx, Vector2 _center, float _radius, int _mask, List<IStaticCollidable> _results)
    {
        int _curr = _headIdx;
        int _visited = 0;
        while (_curr != -1)
        {
            if (++_visited > maxEntities)
            {
                LogChainCycleDetected(nameof(InternalCollect), _headIdx, _curr);
                break;
            }

            ref var _ent = ref entities[_curr];
            if ((_ent.layerBit & _mask) != 0)
            {
                float _combinedRadius = _radius + _ent.radius;
                float _dx = _ent.center.x - _center.x;
                float _dy = _ent.center.y - _center.y;
                if ((_dx * _dx + _dy * _dy) <= _combinedRadius * _combinedRadius)
                {
                    _results.Add(_ent.owner);
                }
            }
            _curr = nextPointers[_curr];
        }
    }

    private void InternalCollectByLayer(int _headIdx, int _mask, List<IStaticCollidable> _results)
    {
        int _curr = _headIdx;
        int _visited = 0;
        while (_curr != -1)
        {
            if (++_visited > maxEntities)
            {
                LogChainCycleDetected(nameof(InternalCollectByLayer), _headIdx, _curr);
                break;
            }

            ref var _ent = ref entities[_curr];
            if ((_ent.layerBit & _mask) != 0)
            {
                _results.Add(_ent.owner);
            }
            _curr = nextPointers[_curr];
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float SqrDistancePointToSegmentOptimized(Vector2 _a, Vector2 _ab, float _invAb2, Vector2 _p)
    {
        float _apX = _p.x - _a.x;
        float _apY = _p.y - _a.y;
        float _t = (_apX * _ab.x + _apY * _ab.y) * _invAb2;
        _t = _t < 0 ? 0 : (_t > 1 ? 1 : _t);

        float _dx = _apX - _t * _ab.x;
        float _dy = _apY - _t * _ab.y;
        return _dx * _dx + _dy * _dy;
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (!showDebug || staticHeads == null) return;

        int _totalCells = gridCount.x * gridCount.y;
        for (int i = 0; i < _totalCells; i++)
        {
            int _x = i % gridCount.x;
            int _y = i / gridCount.x;
            Vector3 _cellPos = new Vector3(gridOrigin.x + _x * cellSize + cellSize * 0.5f, gridOrigin.y + _y * cellSize + cellSize * 0.5f, 0);

            if (staticHeads[i] != -1 || dynamicHeads[i] != -1)
            {
                Gizmos.color = activeGridColor;
                Gizmos.DrawWireCube(_cellPos, new Vector3(cellSize, cellSize, 0));
                Gizmos.color = objectColor;
                DrawChain(staticHeads[i]);
                DrawChain(dynamicHeads[i]);
            }
            else if (showFullGrid)
            {
                Gizmos.color = new Color(1, 1, 1, 0.02f);
                Gizmos.DrawWireCube(_cellPos, new Vector3(cellSize, cellSize, 0));
            }
        }
    }

    private void DrawChain(int _headIdx)
    {
        int _curr = _headIdx;
        int _visited = 0;
        while (_curr != -1)
        {
            // 기즈모 그리기는 에디터 렌더 스레드에서 매 프레임 돌기 때문에, 여기서 순환에 빠지면
            // 플레이 중이 아니어도 에디터가 멈춘다. 로그 폭주를 막기 위해 조용히 중단만 한다.
            if (++_visited > maxEntities) break;

            Gizmos.DrawWireSphere(entities[_curr].center, entities[_curr].radius);
            _curr = nextPointers[_curr];
        }
    }
#endif
}
