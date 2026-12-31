using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 화면 안에서 캐릭터에게 가장 가까운 밀집한 나무들의 가운데를 찾는다. 블랙홀(3스테이지 전리품)과 운석(4스테이지 전리품)이 함께 쓴다.
/// 둘레에 나무가 가장 많은 곳의 BlackHoleDenseRatio 이상이면 밀집했다고 본다. 화면 안에 나무가 없으면 캐릭터 자리다.
/// </summary>
public static class NGPlusDenseSpot
{
    private static readonly List<Vector2> positions = new List<Vector2>(256);
    private static readonly List<Vector3Int> cells = new List<Vector3Int>(256);

    public static Vector3 Find(InDungeonObjectManager _manager, Vector3 _characterPosition)
    {
        positions.Clear();
        Camera camera = null != CameraFinder.Instance ? CameraFinder.Instance.PPMainCamera : null;
        IReadOnlyList<TreeObj> trees = null != _manager ? _manager.ActiveTrees : null;
        if (null == camera || null == trees) return _characterPosition;

        for (int i = 0; i < trees.Count; i++)
        {
            TreeObj tree = trees[i];
            if (null == tree || false == tree.bCanApplyDamage) continue;

            Vector3 position = tree.transform.position;
            Vector3 view = camera.WorldToViewportPoint(position);
            // 떠 있는 본체까지 화면에 들어오게 위쪽을 조금 더 비운다
            if (view.x < 0.06f || 0.94f < view.x || view.y < 0.06f || 0.8f < view.y) continue;

            positions.Add(position);
        }
        if (0 == positions.Count) return _characterPosition;

        int most = 0;
        for (int i = 0; i < positions.Count; i++) most = Mathf.Max(most, CountAround(positions[i], out _));

        float need = most * NGPlusTuning.BlackHoleDenseRatio;
        Vector2 best = _characterPosition;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < positions.Count; i++)
        {
            float distance = IsoDistance(positions[i], _characterPosition);
            if (bestDistance <= distance || CountAround(positions[i], out Vector2 middle) < need) continue;

            bestDistance = distance;
            best = middle;
        }
        return new Vector3(best.x, best.y, 0f);
    }

    /// <summary>
    /// Find와 같은 무리에서, 그 나무의 칸을 가운데로 한 정사각형(가로세로 _reach칸까지)에 나무가 가장 많이 들어오는 나무의 자리.
    /// 같으면 무리 한가운데에 가까운 쪽이다. 화면 안에 나무가 없으면 캐릭터 자리다.
    /// </summary>
    public static Vector3 FindTree(InDungeonObjectManager _manager, Vector3 _characterPosition, ITilemapDataProvider _map, int _reach)
    {
        Vector3 middle = Find(_manager, _characterPosition);
        if (null == _map || 0 == positions.Count) return middle;

        cells.Clear();
        for (int i = 0; i < positions.Count; i++) cells.Add(_map.WorldToCell(positions[i]));

        int best = -1;
        int most = 0;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < positions.Count; i++)
        {
            float distance = IsoDistance(positions[i], middle);
            if (NGPlusTuning.BlackHoleDenseRadius < distance) continue;

            int count = 0;
            for (int k = 0; k < cells.Count; k++)
            {
                if (true == IsInTiles(cells[k], cells[i], _reach)) count++;
            }
            if (count < most || (count == most && bestDistance <= distance)) continue;

            best = i;
            most = count;
            bestDistance = distance;
        }
        return best < 0 ? middle : new Vector3(positions[best].x, positions[best].y, 0f);
    }

    /// <summary>_cell이 _center를 가운데로 한 정사각형(가로세로 _reach칸까지) 안인지.</summary>
    public static bool IsInTiles(Vector3Int _cell, Vector3Int _center, int _reach)
    {
        return Mathf.Abs(_cell.x - _center.x) <= _reach && Mathf.Abs(_cell.y - _center.y) <= _reach;
    }

    private static int CountAround(Vector2 _position, out Vector2 _middle)
    {
        int count = 0;
        Vector2 sum = Vector2.zero;
        for (int i = 0; i < positions.Count; i++)
        {
            if (NGPlusTuning.BlackHoleDenseRadius < IsoDistance(positions[i], _position)) continue;

            count++;
            sum += positions[i];
        }
        _middle = 0 < count ? sum / count : _position;
        return count;
    }

    private static float IsoDistance(Vector2 _a, Vector2 _b)
    {
        float dx = _a.x - _b.x;
        float dy = (_a.y - _b.y) * 2f;
        return Mathf.Sqrt(dx * dx + dy * dy);
    }
}
