/// <summary>
/// 새 게임+ 특성 "루미 : 부메랑+" / "루미 : 벌목 로봇+" - 그 무기가 나무에 준 피해도 루미(LumiCompanion)에게 알려 추가 타격을 부른다.
///
/// 특성이 없거나 루미가 없으면 아무 일도 없다. 비율·쿨타임은 도끼·충격파로 발동할 때와 같다.
/// 예약 40개도 함께 쓰지만 도끼·충격파 몫을 먼저 쏘고, 꽉 차면 이쪽 예약부터 버린다(LumiCompanion.ReportWeaponHit).
/// 화상 틱에는 발동하지 않는다(도끼·충격파와 같은 규칙).
/// 일반 모드는 부르지 않는다(NGPlusBoomerangContact, RobotPierceSystem에서만 쓴다). 특성은 마을에서 바뀔 수 있어 맞을 때마다 읽는다.
/// </summary>
public static class NGPlusLumiTrigger
{
    /// <summary>부메랑+가 나무에 피해를 준 직후 부른다.</summary>
    public static void ReportBoomerangPlusHit(TreeObj _tree, float _damage)
    {
        StatComponent stat = LumiCompanion.ActiveStat;
        if (null != stat && stat.bLumiBoomerangPlus) LumiCompanion.ReportWeaponHit(_tree, _damage);
    }

    /// <summary>벌목 로봇+의 관통 투사체나 감전 파동이 나무에 피해를 준 직후 부른다.</summary>
    public static void ReportDronePlusHit(TreeObj _tree, float _damage)
    {
        StatComponent stat = LumiCompanion.ActiveStat;
        if (null != stat && stat.bLumiDronePlus) LumiCompanion.ReportWeaponHit(_tree, _damage);
    }
}
