using UnityEngine;

/// <summary>
/// 벌목 로봇+ 감전 파동 범위(새 게임+) - 감전 파동 범위를 amount% 올린다.
/// 새 게임+ 특성 데이터에만 연결한다(일반 모드 데이터에는 넣지 않는다).
/// </summary>
[CreateAssetMenu(fileName = "Drone Plus Shock Pulse Range", menuName = "Game/Skill Command/Drone Plus Shock Pulse Range")]
public class SC_DronePlusShockPulseRange : SkillCommand
{
    public override void Execute(ICommandHandleSystem _system)
    {
        PrintDebug();
        _system.characterStatCH.IncreaseDronePlusShockPulseRange(amount);
    }

    public override void Undo(ICommandHandleSystem _system)
    {
        _system.characterStatCH.IncreaseDronePlusShockPulseRange(-amount);
    }
}
