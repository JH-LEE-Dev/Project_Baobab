using UnityEngine;

/// <summary>
/// 충격파+(새 게임+) - 공격할 때마다 충격파가 확정으로 나간다(허공에 휘둘러도 발동). 동작은 AttackComponent.
/// 새 게임+ 특성 데이터에만 연결한다(일반 모드 데이터에는 넣지 않는다).
/// </summary>
[CreateAssetMenu(fileName = "ShockWave Plus", menuName = "Game/Skill Command/ShockWave Plus")]
public class SC_ShockWavePlus : SkillCommand
{
    public override void Execute(ICommandHandleSystem _system)
    {
        PrintDebug();
        _system.characterStatCH.ActivateShockWavePlus(true);
    }

    public override void Undo(ICommandHandleSystem _system)
    {
        _system.characterStatCH.ActivateShockWavePlus(false);
    }
}
