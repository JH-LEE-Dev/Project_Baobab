using UnityEngine;

/// <summary>
/// 부메랑+ 회전 속도 증가(새 게임+) - 부메랑+가 도는 속도를 amount% 올린다.
/// 새 게임+ 특성 데이터에만 연결한다(일반 모드 데이터에는 넣지 않는다). 동작은 NGPlusBoomerangOrbit.
/// </summary>
[CreateAssetMenu(fileName = "Boomerang Plus Orbit Speed", menuName = "Game/Skill Command/Boomerang Plus Orbit Speed")]
public class SC_BoomerangPlusOrbitSpeed : SkillCommand
{
    public override void Execute(ICommandHandleSystem _system)
    {
        PrintDebug();
        _system.characterStatCH.IncreaseBoomerangPlusOrbitSpeed(amount);
    }

    public override void Undo(ICommandHandleSystem _system)
    {
        _system.characterStatCH.IncreaseBoomerangPlusOrbitSpeed(-amount);
    }
}
