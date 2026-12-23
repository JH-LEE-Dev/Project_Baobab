/// <summary>
/// [새 게임+ 전용] 바람개비 전리품의 이름·설명·성장 문구. 새 게임+에서는 이 전리품이 바람개비 씨앗+/꽃+/나무+가 되고
/// 대시가 순간이동으로 바뀌므로, 전리품 창이 본편 키 대신 여기 키를 쓴다(LootTooltipUI.json).
/// </summary>
public static class NGPlusLootText
{
    private const string DashChargesKey = "growth_change_dash_charges";
    private const string TeleportChargesKey = "growth_change_teleport_charges_ngplus";

    // 인덱스 = 성장 단계 - 1
    private static readonly string[] nameKeys =
    {
        "name_lostandfoundbox_ngplus_t1", "name_lostandfoundbox_ngplus_t2", "name_lostandfoundbox_ngplus_t3",
    };
    private static readonly string[] descKeys =
    {
        "desc_lostandfoundbox_ngplus_t1", "desc_lostandfoundbox_ngplus_t2", "desc_lostandfoundbox_ngplus_t3",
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

    public static bool IsDashChargesRow(string _locKey)
    {
        return string.Equals(DashChargesKey, _locKey, System.StringComparison.Ordinal);
    }

    public static string GetTeleportChargesKey()
    {
        return TeleportChargesKey;
    }
}
