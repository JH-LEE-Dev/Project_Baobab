
public interface ISporeShieldStatProvider
{
    public float ShieldDamageMultiplier { get; }
    public float ShieldPenetrationPercent { get; }
    public float ShieldRegenReductionMul { get; }
    public float StarMarkDamageMultiplier { get; }
    // 3스테이지 배리어 데미지 감소율(1 = 100% 막음). 배리어 관통력 특성이 낮추며, 관통력이 100%를 넘으면 음수(넘은 만큼 추가 피해)가 된다.
    public float BarrierDamageReduction { get; }
}
