using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 월드 위에 떠서 월드 그림(모루 위 원판 게이지 등)을 가릴 수 있는 월드 팝업들이 차지하는 월드 영역.
/// 팝업은 떠 있는 동안 영역 두 개를 올려 두고, 닫히기 시작하면 내린다.
///  - 가리는 영역: 지금부터 가릴 수 있는 곳. 자리를 옮기며 미끄러지는 동안은 출발 자리부터 도착 자리까지 지나가는 곳 전체.
///  - 머무는 영역: 옮긴 뒤 머물 자리(도착 자리). 그림이 어느 쪽으로 피할지 정할 때 쓴다.
/// 그림 쪽은 이 영역과 겹치는지만 읽어 자리를 피한다. 표시 전용이며 게임 판정과는 무관하다.
/// </summary>
public static class WorldPopupOccluders
{
    private static readonly List<UnityEngine.Object> owners = new List<UnityEngine.Object>(4);
    private static readonly List<Rect> areas = new List<Rect>(4);
    private static readonly List<Rect> restAreas = new List<Rect>(4);

    /// <summary>_owner가 가리는 영역과 머무는 영역을 올리거나 바꾼다.</summary>
    public static void Set(UnityEngine.Object _owner, Rect _area, Rect _restArea)
    {
        int index = owners.IndexOf(_owner);
        if (index >= 0)
        {
            areas[index] = _area;
            restAreas[index] = _restArea;
            return;
        }

        owners.Add(_owner);
        areas.Add(_area);
        restAreas.Add(_restArea);
    }

    public static void Remove(UnityEngine.Object _owner)
    {
        int index = owners.IndexOf(_owner);
        if (index < 0) return;

        owners.RemoveAt(index);
        areas.RemoveAt(index);
        restAreas.RemoveAt(index);
    }

    /// <summary>_worldRect와 겹치는 가리는 영역이 있으면 그중 처음 것의 머무는 영역을 돌려준다.</summary>
    public static bool TryGetOverlap(Rect _worldRect, out Rect _restArea)
    {
        for (int i = owners.Count - 1; i >= 0; --i)
        {
            // 내리지 못하고 파괴된 주인은 여기서 치운다.
            if (null == owners[i])
            {
                owners.RemoveAt(i);
                areas.RemoveAt(i);
                restAreas.RemoveAt(i);
                continue;
            }

            if (areas[i].Overlaps(_worldRect))
            {
                _restArea = restAreas[i];
                return true;
            }
        }

        _restArea = default;
        return false;
    }

    // 도메인 리로드 없이 플레이에 들어갈 때 지난 판의 영역이 남지 않게 한다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        owners.Clear();
        areas.Clear();
        restAreas.Clear();
    }
}
