using UnityEngine;

/// <summary>
/// 벌목 로봇+ 감전 파동(새 게임+) - 관통 투사체에 맞은 나무 주변에 로봇 피해만큼의 감전 파동이 퍼진다.
/// 새 게임+ 특성 데이터에만 연결한다(일반 모드 데이터에는 넣지 않는다).
/// </summary>
[CreateAssetMenu(fileName = "Drone Plus Shock Pulse", menuName = "Game/Skill Command/Drone Plus Shock Pulse")]
public class SC_DronePlusShockPulse : SkillCommand
{
    public override void Execute(ICommandHandleSystem _system)
    {
        PrintDebug();
        _system.characterStatCH.ActivateDronePlusShockPulse(true);
    }

    public override void Undo(ICommandHandleSystem _system)
    {
        _system.characterStatCH.ActivateDronePlusShockPulse(false);
    }
}
