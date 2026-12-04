using UnityEngine;

/// <summary>
/// 루미(새 게임+) - 루미가 원정에 함께 간다. 도끼 평타·충격파가 나무에 피해를 주면 루미가 그 피해의 amount%로
/// 한 번 더 때린다(20 = 20%). 그 밖의 공격(회전베기·부메랑·드론 등)에는 발동하지 않는다. 동작은 LumiCompanion.
/// </summary>
[CreateAssetMenu(fileName = "Lumi", menuName = "Game/Skill Command/Lumi")]
public class SC_Lumi : SkillCommand
{
    public override void Execute(ICommandHandleSystem _system)
    {
        PrintDebug();
        _system.characterStatCH.IncreaseLumiDamageRatio(amount);
    }

    public override void Undo(ICommandHandleSystem _system)
    {
        _system.characterStatCH.IncreaseLumiDamageRatio(-amount);
    }
}
