using UnityEngine;

/// <summary>
/// 부메랑+ 지속 시간 증가(새 게임+) - 몸에서 나와 다시 몸으로 들어가기까지의 회전 시간을 amount% 늘린다.
/// 새 게임+ 특성 데이터에만 연결한다(일반 모드 데이터에는 넣지 않는다). 동작은 NGPlusBoomerangOrbit.
/// </summary>
[CreateAssetMenu(fileName = "Boomerang Plus Orbit Duration", menuName = "Game/Skill Command/Boomerang Plus Orbit Duration")]
public class SC_BoomerangPlusOrbitDuration : SkillCommand
{
    public override void Execute(ICommandHandleSystem _system)
    {
        PrintDebug();
        _system.characterStatCH.IncreaseBoomerangPlusOrbitDuration(amount);
    }

    public override void Undo(ICommandHandleSystem _system)
    {
        _system.characterStatCH.IncreaseBoomerangPlusOrbitDuration(-amount);
    }
}
