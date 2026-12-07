using UnityEngine;

/// <summary>
/// 벌목 로봇+(새 게임+) - 화면 끝까지 관통하는 투사체를 쏘는 드론을 amount기 늘린다. 동작은 RobotPierceSystem.
/// 새 게임+ 특성 데이터에만 연결한다(일반 모드 데이터에는 넣지 않는다).
/// </summary>
[CreateAssetMenu(fileName = "Drone Plus", menuName = "Game/Skill Command/Drone Plus")]
public class SC_DronePlus : SkillCommand
{
    public override void Execute(ICommandHandleSystem _system)
    {
        PrintDebug();
        _system.characterStatCH.IncreaseDronePlusCount((int)amount);
    }

    public override void Undo(ICommandHandleSystem _system)
    {
        _system.characterStatCH.IncreaseDronePlusCount(-(int)amount);
    }
}
