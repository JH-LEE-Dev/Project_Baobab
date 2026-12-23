using System.Collections.Generic;

/// <summary>
/// [새 게임+ 전용] 새 게임+에서 효과가 바뀌는 전리품의 이름·설명·성장 문구. 전리품 창이 본편 키 대신 여기 키를 쓴다(LootTooltipUI.json).
///  - 바람개비 씨앗+/꽃+/나무+: 대시가 순간이동으로 바뀐다.
///  - 몽글 씨앗+/꽃+/나무+: 포자 대폭발이 폭발 + 몽글포자 장판으로 바뀐다(성장 문구는 본편 그대로 맞다).
///  - 별비 씨앗+/꽃+/나무+: 유성우가 블랙홀로 바뀐다. 성장 줄은 처형 기준과 지속 시간이며 수치는 NGPlusTuning에서 읽는다.
/// </summary>
public static class NGPlusLootText
{
    private const string DashChargesKey = "growth_change_dash_charges";
    private const string TeleportChargesKey = "growth_change_teleport_charges_ngplus";

    private const string ExecuteKey = "growth_change_blackhole_execute_ngplus";
    private const string DurationKey = "growth_change_meteor_duration";

    // 인덱스 = 성장 단계 - 1
    private static readonly string[] nameKeys =
    {
        "name_lostandfoundbox_ngplus_t1", "name_lostandfoundbox_ngplus_t2", "name_lostandfoundbox_ngplus_t3",
    };
    private static readonly string[] descKeys =
    {
        "desc_lostandfoundbox_ngplus_t1", "desc_lostandfoundbox_ngplus_t2", "desc_lostandfoundbox_ngplus_t3",
    };

    private static readonly string[] sporeNameKeys =
    {
        "name_sporepotion_ngplus_t1", "name_sporepotion_ngplus_t2", "name_sporepotion_ngplus_t3",
    };
    private static readonly string[] sporeDescKeys =
    {
        "desc_sporepotion_ngplus_t1", "desc_sporepotion_ngplus_t2", "desc_sporepotion_ngplus_t3",
    };

    private static readonly string[] blackHoleNameKeys =
    {
        "name_starcompass_ngplus_t1", "name_starcompass_ngplus_t2", "name_starcompass_ngplus_t3",
    };
    private static readonly string[] blackHoleDescKeys =
    {
        "desc_starcompass_ngplus_t1", "desc_starcompass_ngplus_t2", "desc_starcompass_ngplus_t3",
    };

    // _tier는 1~3
    public static string GetPinwheelNameKey(int _tier)
    {
        return nameKeys[_tier - 1];
    }

    // _tier는 1~3
    public static string GetPinwheelDescKey(int _tier)
    {
        return descKeys[_tier - 1];
    }

    // _tier는 1~3
    public static string GetSporeNameKey(int _tier)
    {
        return sporeNameKeys[_tier - 1];
    }

    // _tier는 1~3
    public static string GetSporeDescKey(int _tier)
    {
        return sporeDescKeys[_tier - 1];
    }

    // _tier는 1~3
    public static string GetBlackHoleNameKey(int _tier)
    {
        return blackHoleNameKeys[_tier - 1];
    }

    // _tier는 1~3
    public static string GetBlackHoleDescKey(int _tier)
    {
        return blackHoleDescKeys[_tier - 1];
    }

    /// <summary>_from → _to 단계에서 늘어나는 것을 _result에 채운다. 본편 표(LootGrowthVisualData)를 그대로 써도 되는 전리품이면 false.</summary>
    public static bool TryGetChangeRows(LootType _type, int _from, int _to, List<LootGrowthVisualData.GrowthChangeRow> _result)
    {
        if (LootType.StarCompass != _type) return false;

        _result.Add(MakeRow(_type, _from, _to, ExecuteKey, NGPlusTuning.BlackHoleExecuteRatio(_from) * 100f, NGPlusTuning.BlackHoleExecuteRatio(_to) * 100f));
        _result.Add(MakeRow(_type, _from, _to, DurationKey, NGPlusTuning.BlackHoleDuration(_from), NGPlusTuning.BlackHoleDuration(_to)));
        return true;
    }

    private static LootGrowthVisualData.GrowthChangeRow MakeRow(LootType _type, int _from, int _to, string _key, float _fromValue, float _toValue)
    {
        return new LootGrowthVisualData.GrowthChangeRow
        {
            lootType = _type, fromTier = _from, toTier = _to, locKey = _key, hasValues = true, fromValue = _fromValue, toValue = _toValue,
        };
    }

    public static bool IsDashChargesRow(string _locKey)
    {
        return string.Equals(DashChargesKey, _locKey, System.StringComparison.Ordinal);
    }

    public static string GetTeleportChargesKey()
    {
        return TeleportChargesKey;
    }
}
