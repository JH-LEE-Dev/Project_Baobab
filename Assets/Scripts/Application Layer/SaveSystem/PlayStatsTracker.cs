using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 본편 누적 플레이 기록(엔딩 마지막 기록 화면에 띄운다). 게임 동작에는 쓰지 않고 세기만 한다.
///   플레이 시간: 마을·던전 씬에 있는 동안의 실제 시간(SaveManager.Update, 일시정지 포함). 메인메뉴·엔딩·로그라이크는 세지 않는다.
///   탈진 횟수: 던전에서 스태미나가 다해 쓰러진 원정 수(InDungeonObjectManager.MarkRunEndedByDeath).
///   벌목한 나무: 던전에서 완전히 쓰러진 나무 수(InDungeonObjectManager.OnTreeDead, 원정 결과창 벌목 수와 같은 기준).
///   발견한 보석 나무: 나무가 황금·다이아·프리즘으로 변한 순간 센다. 한 나무가 황금 → 다이아로 이어 변하면 황금에서 빼고 다이아로 옮겨,
///         나무 하나는 지금까지 드러난 가장 높은 단계로 한 번만 센다(InDungeonObjectManager.OnTreeGemTransformed).
///   숲 방문: 원정 시작마다 그 숲(ForestType, 예: 풀빛너른숲 3)에 1(InDungeonSystem.StartDungeonSystem, 다시 하기 포함, 튜토리얼 원정 제외).
/// 로그라이크는 모두 세지 않는다. 값은 세이브(GameSaveData.playStats)에 함께 저장되고, 이 키가 없는 예전 세이브는 0부터 센다.
/// 새로하기·불러오기 때 SaveManager가 초기화·복원한다.
/// </summary>
public static class PlayStatsTracker
{
    private static PlayStatsSaveData data = CreateEmpty();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        data = CreateEmpty();
    }

    private static PlayStatsSaveData CreateEmpty()
    {
        return new PlayStatsSaveData { forestVisits = new List<ForestVisitSaveData>() };
    }

    private static bool IsCounting => false == GameModeContext.IsRoguelike;

    public static void Reset()
    {
        data = CreateEmpty();
    }

    public static void Load(PlayStatsSaveData _saved)
    {
        data = _saved;
        if (null == data.forestVisits) data.forestVisits = new List<ForestVisitSaveData>();
    }

    /// <summary>저장용 복사본(목록은 새로 만든다).</summary>
    public static PlayStatsSaveData ToSaveData()
    {
        PlayStatsSaveData copy = data;
        copy.forestVisits = new List<ForestVisitSaveData>(data.forestVisits ?? new List<ForestVisitSaveData>());
        return copy;
    }

    public static void AddPlaySeconds(float _seconds)
    {
        if (false == IsCounting || _seconds <= 0f) return;
        data.playSeconds += _seconds;
    }

    public static void AddExhaustion()
    {
        if (false == IsCounting) return;
        data.exhaustCount++;
    }

    public static void AddTreeKill()
    {
        if (false == IsCounting) return;
        data.treeKillCount++;
    }

    /// <summary>나무가 _gemStage(1 황금, 2 다이아, 3 프리즘)로 변했다. 바로 아래 단계로 세어 둔 것은 이 단계로 옮긴다.</summary>
    public static void AddGemTreeStage(int _gemStage)
    {
        if (false == IsCounting) return;

        switch (_gemStage)
        {
            case 1:
                data.goldTreeCount++;
                break;
            case 2:
                data.diamondTreeCount++;
                if (data.goldTreeCount > 0) data.goldTreeCount--;
                break;
            case 3:
                data.prismTreeCount++;
                if (data.diamondTreeCount > 0) data.diamondTreeCount--;
                break;
        }
    }

    public static void AddForestVisit(ForestType _forestType)
    {
        if (false == IsCounting || ForestType.None == _forestType || ForestType.InTown == _forestType) return;

        if (null == data.forestVisits) data.forestVisits = new List<ForestVisitSaveData>();
        for (int i = 0; i < data.forestVisits.Count; i++)
        {
            if (data.forestVisits[i].forestType != _forestType) continue;

            ForestVisitSaveData visit = data.forestVisits[i];
            visit.count++;
            data.forestVisits[i] = visit;
            return;
        }

        data.forestVisits.Add(new ForestVisitSaveData { forestType = _forestType, count = 1 });
    }

    /// <summary>엔딩에 넘길 지금 기록.</summary>
    public static EndingPlayStats Snapshot()
    {
        EndingPlayStats stats = new EndingPlayStats
        {
            playSeconds = data.playSeconds,
            exhaustCount = data.exhaustCount,
            treeKillCount = data.treeKillCount,
            goldTreeCount = data.goldTreeCount,
            diamondTreeCount = data.diamondTreeCount,
            prismTreeCount = data.prismTreeCount,
            mostVisitedForest = ForestType.None,
            mostVisitedCount = 0,
        };

        // 가장 많이 간 숲. 같으면 더 깊은 숲(열거 순서가 뒤)을 고른다.
        if (null != data.forestVisits)
        {
            for (int i = 0; i < data.forestVisits.Count; i++)
            {
                ForestVisitSaveData visit = data.forestVisits[i];
                if (visit.count > stats.mostVisitedCount
                    || (visit.count == stats.mostVisitedCount && visit.count > 0 && (int)visit.forestType > (int)stats.mostVisitedForest))
                {
                    stats.mostVisitedForest = visit.forestType;
                    stats.mostVisitedCount = visit.count;
                }
            }
        }

        return stats;
    }
}

/// <summary>엔딩 기록 화면에 띄울 값(마을에서 엔딩으로 떠날 때 PlayStatsTracker.Snapshot으로 만든다).</summary>
public struct EndingPlayStats
{
    public double playSeconds;
    public int exhaustCount;
    public long treeKillCount;
    public int goldTreeCount;
    public int diamondTreeCount;
    public int prismTreeCount;
    public ForestType mostVisitedForest;
    public int mostVisitedCount;
}
