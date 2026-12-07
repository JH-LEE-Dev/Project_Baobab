using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 제재소 원목 가공량(내구도) 표. 가공 시간 = 내구도 x 등급 배율 / 절단 속도(특성·콤보, LogCutter.GetCuttingSpeed).
///
/// 일반 모드는 이 표를 쓰지 않는다 - 수종별 내구도는 LogItemTypeDataBase(그림과 같은 에셋)의 durability,
/// 등급 배율은 Cutter 프리팹의 logItemDurabilityDatas를 그대로 쓴다.
/// 새 게임+에서만 LogProcessingManager가 이 표(LogDurabilityDataBase_NGPlus)를 모든 커터에 넘긴다.
/// 표에 없는 수종·등급은 일반 값으로 돌아간다.
/// </summary>
[CreateAssetMenu(fileName = "LogDurabilityDataBase", menuName = "Game/Log Durability Database")]
public class LogDurabilityDataBase : ScriptableObject
{
    public List<LogDurabilityData> datas;
    public List<LogItemDurabilityData> stateDurabilityDatas;

    public bool TryGetDurability(TreeType _type, out float _durability)
    {
        _durability = 0f;
        if (datas == null) return false;

        for (int i = 0; i < datas.Count; i++)
        {
            if (datas[i].treeType == _type)
            {
                _durability = datas[i].durability;
                return true;
            }
        }

        return false;
    }

    public bool TryGetStateMultiplier(LogState _logState, out float _multiplier)
    {
        _multiplier = 1f;
        if (stateDurabilityDatas == null) return false;

        for (int i = 0; i < stateDurabilityDatas.Count; i++)
        {
            if (stateDurabilityDatas[i].logState == _logState)
            {
                _multiplier = stateDurabilityDatas[i].durabilityMultiplier;
                return true;
            }
        }

        return false;
    }
}

[Serializable]
public struct LogDurabilityData
{
    public TreeType treeType;
    public float durability;
}
