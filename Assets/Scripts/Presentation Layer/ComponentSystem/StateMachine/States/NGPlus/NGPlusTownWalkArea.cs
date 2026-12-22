using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 마을에서 지금 자리부터 걸어서 닿는 땅. 텔레포트가 내릴 자리를 거르는 데 쓴다.
///
/// 마을의 충돌은 윤곽선이라 건물 한가운데나 울타리 밖은 겹침 검사로 걸러지지 않는다. 그래서 캐릭터 몸을 촘촘한 격자로 옮겨 보며
/// 충돌에 막히지 않고 이어진 점만 모은다. 제재소 증설·전리품 기둥·차량처럼 마을에서 충돌이 바뀌는 것이 있어
/// 저장해 두지 않고 텔레포트할 때마다 다시 훑는다. 물어본 자리에 닿으면 거기서 멈추고, 다음에 물을 때 이어서 훑는다.
/// </summary>
public class NGPlusTownWalkArea
{
    // 격자 간격. 몸 지름(0.3)보다 촘촘해야 얇은 윤곽선을 건너뛰지 않는다. 0.2로 두면 숲 뒤 좁은 둘레길을 놓친다(걸을 수 있는 땅의 약 15%).
    private const float Step = 0.1f;
    // 격자 한 변의 점 수. 시작 자리가 한가운데다(±25유닛, 마을 전체가 들어간다).
    private const int Size = 512;
    private const int Half = Size / 2;

    // 이번에 훑은 번호와 같으면 닿는 점이다(매번 배열을 비우지 않으려고 번호로 구분한다).
    private readonly int[] visitedStamp = new int[Size * Size];
    private readonly int[] checkedStamp = new int[Size * Size];
    private readonly int[] queue = new int[Size * Size];
    private int stamp = 0;
    private int head = 0;
    private int tail = 0;
    private Vector2 origin;
    private NGPlusTeleportLanding landing;

    /// <summary>_start에서 새로 훑기 시작한다.</summary>
    public void Begin(NGPlusTeleportLanding _landing, Vector2 _start)
    {
        stamp++;
        origin = _start;
        landing = _landing;

        head = 0;
        tail = 0;
        int startIndex = Half + Half * Size;
        checkedStamp[startIndex] = stamp;
        visitedStamp[startIndex] = stamp;
        queue[tail++] = startIndex;
    }

    /// <summary>
    /// _point가 닿는 땅인지. _point에 몸이 들어간다는 것은 먼저 확인해야 한다.
    /// 둘러싼 격자점과의 거리는 몸 지름보다 짧아, 그 사이에 벽이 있으면 둘 중 하나는 이미 벽에 겹친다.
    /// </summary>
    public bool Contains(Vector2 _point)
    {
        int x = Mathf.FloorToInt((_point.x - origin.x) / Step) + Half;
        int y = Mathf.FloorToInt((_point.y - origin.y) / Step) + Half;

        while (false == IsAnyCornerVisited(x, y))
        {
            if (head >= tail) return false;

            int current = queue[head++];
            int currentX = current % Size;
            int currentY = current / Size;
            TryVisit(currentX + 1, currentY);
            TryVisit(currentX - 1, currentY);
            TryVisit(currentX, currentY + 1);
            TryVisit(currentX, currentY - 1);
        }
        return true;
    }

    private bool IsAnyCornerVisited(int _x, int _y)
    {
        return IsVisited(_x, _y) || IsVisited(_x + 1, _y) || IsVisited(_x, _y + 1) || IsVisited(_x + 1, _y + 1);
    }

    private bool IsVisited(int _x, int _y)
    {
        return 0 <= _x && _x < Size && 0 <= _y && _y < Size && stamp == visitedStamp[_x + _y * Size];
    }

    private void TryVisit(int _x, int _y)
    {
        if (0 > _x || _x >= Size || 0 > _y || _y >= Size) return;

        int index = _x + _y * Size;
        if (stamp == checkedStamp[index]) return;
        checkedStamp[index] = stamp;

        if (true == landing.IsBodyBlockedAt(new Vector2(origin.x + (_x - Half) * Step, origin.y + (_y - Half) * Step))) return;

        visitedStamp[index] = stamp;
        queue[tail++] = index;
    }
}
