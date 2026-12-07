using UnityEngine;

/// <summary>
/// 기본 공격력 증가(새 게임+) - 도끼·충격파·드론·부메랑의 기본 공격력 상수를 amount% 키운다(100 = 2배).
/// 각 무기의 데미지 특성 배율과는 곱해진다.
/// </summary>
[CreateAssetMenu(fileName = "Base Attack Increase", menuName = "Game/Skill Command/Base Attack Increase")]
public class SC_BaseAttackIncrease : SkillCommand
{
    public override void Execute(ICommandHandleSystem _system)
    {
        PrintDebug();
        _system.characterStatCH.IncreaseBaseAttack(amount);
    }

    public override void Undo(ICommandHandleSystem _system)
    {
        _system.characterStatCH.IncreaseBaseAttack(-amount);
    }
}
