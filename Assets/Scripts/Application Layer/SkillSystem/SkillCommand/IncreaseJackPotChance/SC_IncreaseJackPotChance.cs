using UnityEngine;

[CreateAssetMenu(fileName = "Increase JackPot Chance", menuName = "Game/Skill Command/Increase JackPot Chance")]
public class SC_IncreaseJackPotChance: SkillCommand
{
    // 잭팟 확률 I(10%) · II(40%)는 누적된다(둘 다 가지면 50%). 디스패처도 누적형으로 셈하고,
    // LogItemController.IncreaseJackPotChance가 더하므로 이어하기 불러오기 순서와 상관없이 같은 값이 된다.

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
