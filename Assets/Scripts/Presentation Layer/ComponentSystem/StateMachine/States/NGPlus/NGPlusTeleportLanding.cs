using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 텔레포트가 내릴 자리를 찾는다.
///
/// 1. 기본 거리의 도착점이 비어 있으면 그대로 내린다(중간의 나무·바위·물은 모두 통과한다).
/// 2. 막혀 있으면 같은 방향으로 TeleportOverreachTiles칸까지 더 밀어, 장애물 너머 첫 빈자리에 내린다.
/// 3. 그래도 없으면 출발점 쪽으로 되짚어 가장 먼 빈자리에 내린다. 최소 거리(TeleportMinTiles) 안에 없으면 실패다.
///
/// 설 수 있는 자리 = 걷기 가능(나무·차량·모닥불·수리 상자 칸 제외) + 바위 아님 + 다른 유닛이 점유하지 않음
///   + 걸어서 갈 수 있는 땅 + 캐릭터 몸(원)이 아무 충돌과도 겹치지 않음.
/// IsWalkable은 바위를 걸러 내지 않으므로(TileMapGenerator가 육지 칸을 먼저 등록한다) HasRockDeco를 따로 본다.
/// 물·바위·차량의 충돌은 윤곽선이라 한가운데에서는 겹침 검사에 걸리지 않는다. 그래서 칸 판정과 겹침 검사를 둘 다 한다.
///
/// 마을은 숲의 칸 정보를 쓸 수 없어 충돌만 본다(NGPlusTownWalkArea). 걸어서 닿는 땅 안에만 내리므로 건물 안이나 울타리 밖으로 나가지 않는다.
/// </summary>
public class NGPlusTeleportLanding
{
    // 걸어서 갈 수 있는 땅 지도의 한 변(칸). 플레이어 시작 칸이 한가운데다(맵 190칸이 다 들어간다).
    private const int MapSize = 256;
    private const int MapHalf = MapSize / 2;

    private readonly bool[] reachable = new bool[MapSize * MapSize];
    private readonly int[] floodQueue = new int[MapSize * MapSize];
    private readonly Collider2D[] overlaps = new Collider2D[8];
    private Vector3Int mapOrigin;
    private bool bMapReady = false;

    private ITilemapDataProvider tilemap;
    private IPathfindGridProvider pathfindGrid;
    private Rigidbody2D body;
    private ContactFilter2D contactFilter;
    private float bodyRadius;
    private Vector2 bodyOffset;

    // 배열이 커서 마을에서 처음 쓸 때 만든다.
    private NGPlusTownWalkArea townWalkArea;
    private bool bInTown = false;

    /// <summary>다음에 쓸 때 걸어서 갈 수 있는 땅을 다시 계산한다(맵이 새로 만들어졌을 때).</summary>
    public void Invalidate()
    {
        bMapReady = false;
    }

    /// <param name="_direction">월드 기준 단위 방향</param>
    /// <param name="_tiles">기본 거리(칸). 대시와 같은 등각 거리 기준이다.</param>
    /// <param name="_townTilemap">마을이면 마을 타일맵(칸 크기를 잰다), 숲이면 null</param>
    public bool TryFind(Character _character, ComponentCtx _ctx, Vector2 _direction, float _tiles, ITilemapDataProvider _townTilemap, out Vector2 _landing)
    {
        _landing = _character.rb.position;

        tilemap = _ctx.tilemapDataProvider;
        pathfindGrid = _ctx.pathfindGridProvider;
        body = _character.rb;
        if (null == tilemap || null == pathfindGrid) return false;

        bInTown = null != _townTilemap;
        ITilemapDataProvider stepTilemap = bInTown ? _townTilemap : tilemap;
        float tileStep = IsoLength(stepTilemap.CellToWorld(new Vector3Int(1, 0, 0)) - stepTilemap.CellToWorld(Vector3Int.zero));
        float directionLength = IsoLength(_direction);
        if (0.0001f >= tileStep || 0.0001f >= directionLength) return false;

        SetupBody(_character);
        Vector2 from = body.position;
        if (bInTown)
        {
            if (null == townWalkArea) townWalkArea = new NGPlusTownWalkArea();
            townWalkArea.Begin(this, from);
        }
        else
        {
            EnsureReachableMap();
        }

        // 이 방향으로 한 칸 갈 때의 월드 이동량
        Vector2 perTile = _direction * (tileStep / directionLength);

        int overreachSteps = Mathf.RoundToInt(NGPlusTuning.TeleportOverreachTiles / NGPlusTuning.TeleportSearchStepTiles);
        for (int i = 0; i <= overreachSteps; i++)
        {
            Vector2 point = from + perTile * (_tiles + i * NGPlusTuning.TeleportSearchStepTiles);
            if (false == CanStand(point)) continue;

            _landing = point;
            return true;
        }

        int backSteps = Mathf.FloorToInt((_tiles - NGPlusTuning.TeleportMinTiles) / NGPlusTuning.TeleportSearchStepTiles + 0.001f);
        for (int i = 1; i <= backSteps; i++)
        {
            Vector2 point = from + perTile * (_tiles - i * NGPlusTuning.TeleportSearchStepTiles);
            if (false == CanStand(point)) continue;

            _landing = point;
            return true;
        }

        return false;
    }

    // 등각 거리(세로 2배). 공격 범위·대시 거리와 같은 기준이다.
    private static float IsoLength(Vector2 _delta)
    {
        float dy = _delta.y * 2f;
        return Mathf.Sqrt(_delta.x * _delta.x + dy * dy);
    }

    private void SetupBody(Character _character)
    {
        // 캐릭터를 막는 것은 전부 막는다(DashState와 같은 기준).
        contactFilter = new ContactFilter2D();
        contactFilter.useTriggers = false;
        contactFilter.SetLayerMask(Physics2D.GetLayerCollisionMask(_character.gameObject.layer));

        Vector2 scale = _character.transform.lossyScale;
        CircleCollider2D col = _character.col;
        bodyRadius = col.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
        bodyOffset = new Vector2(col.offset.x * scale.x, col.offset.y * scale.y);
    }

    private bool CanStand(Vector2 _point)
    {
        if (bInTown) return false == IsBodyBlockedAt(_point) && true == townWalkArea.Contains(_point);

        Vector3Int cell = tilemap.WorldToCell(_point);
        if (false == tilemap.IsWalkable(cell) || true == tilemap.HasRockDeco(cell)) return false;
        if (true == pathfindGrid.IsOccupied(cell) || false == IsReachable(cell)) return false;

        return false == IsBodyBlockedAt(_point);
    }

    /// <summary>캐릭터가 _point에 서면 몸이 무언가와 겹치는지. TryFind가 몸 크기를 정한 뒤에만 쓴다.</summary>
    public bool IsBodyBlockedAt(Vector2 _point)
    {
        return IsBodyBlocked(_point + bodyOffset);
    }

    private bool IsBodyBlocked(Vector2 _center)
    {
        int count = Physics2D.OverlapCircle(_center, bodyRadius, contactFilter, overlaps);

        // 방금 쓰러진 나무의 충돌은 타일이 지워졌어도 모양을 다시 만들기 전까지 남아 있다. 밀린 변경을 반영하고 다시 본다(DashState와 같다).
        bool bRecheck = false;
        for (int i = 0; i < count; i++)
        {
            if (overlaps[i] is UnityEngine.Tilemaps.TilemapCollider2D tilemapCollider && true == tilemapCollider.hasTilemapChanges)
            {
                tilemapCollider.ProcessTilemapChanges();
                bRecheck = true;
            }
        }
        if (bRecheck) count = Physics2D.OverlapCircle(_center, bodyRadius, contactFilter, overlaps);

        for (int i = 0; i < count; i++)
        {
            if (null != overlaps[i] && overlaps[i].attachedRigidbody != body) return true;
        }
        return false;
    }

    private bool IsReachable(Vector3Int _cell)
    {
        int x = _cell.x - mapOrigin.x + MapHalf;
        int y = _cell.y - mapOrigin.y + MapHalf;
        return 0 <= x && x < MapSize && 0 <= y && y < MapSize && reachable[x + y * MapSize];
    }

    // 플레이어 시작 칸에서 물과 바위를 피해 이어진 땅. 걸어서 못 가는 섬에 내려 갇히지 않게 한다.
    // 나무는 베면 길이 열리므로 막힌 것으로 보지 않는다. 맵마다 처음 텔레포트할 때 한 번만 계산한다.
    private void EnsureReachableMap()
    {
        if (bMapReady) return;
        bMapReady = true;

        System.Array.Clear(reachable, 0, reachable.Length);
        mapOrigin = tilemap.WorldToCell(tilemap.GetPlayerSpawnPosition());

        int head = 0;
        int tail = 0;
        TryVisit(MapHalf, MapHalf, ref tail);
        while (head < tail)
        {
            int current = floodQueue[head++];
            int x = current % MapSize;
            int y = current / MapSize;
            TryVisit(x + 1, y, ref tail);
            TryVisit(x - 1, y, ref tail);
            TryVisit(x, y + 1, ref tail);
            TryVisit(x, y - 1, ref tail);
        }
    }

    private void TryVisit(int _x, int _y, ref int _tail)
    {
        if (0 > _x || _x >= MapSize || 0 > _y || _y >= MapSize) return;

        int index = _x + _y * MapSize;
        if (reachable[index]) return;

        Vector3Int cell = new Vector3Int(_x - MapHalf + mapOrigin.x, _y - MapHalf + mapOrigin.y, 0);
        if (true == tilemap.IsWaterTile(cell) || true == tilemap.HasRockDeco(cell)) return;

        reachable[index] = true;
        floodQueue[_tail++] = index;
    }
}
