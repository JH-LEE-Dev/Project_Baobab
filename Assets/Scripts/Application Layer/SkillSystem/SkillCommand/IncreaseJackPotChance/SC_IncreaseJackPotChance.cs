using UnityEngine;

[CreateAssetMenu(fileName = "Increase JackPot Chance", menuName = "Game/Skill Command/Increase JackPot Chance")]
public class SC_IncreaseJackPotChance: SkillCommand
{
    // 잭팟 확률 II(40%)는 I(10%)을 대체한다(합 50%가 아님). 예전엔 마지막에 적용된 값으로 덮어써서
    // 이어하기 불러오기 순서(II → I, 특성 데이터 목록 순서) 때문에 둘 다 가져도 10%로 내려갔다.
    public override bool bTakesHighestAmount => true;

    public override void Execute(ICommandHandleSystem _system)
    {
        PrintDebug();
        _system.logItemControllerCH.IncreaseJackPotChance(amount);
    }

    public override void Undo(ICommandHandleSystem _system)
    {
        _system.logItemControllerCH.IncreaseJackPotChance(-amount);
    }
}
