using UnityEngine;

/// <summary>
/// 부메랑+ 상시 회전(새 게임+) - 처음 한 번 몸에서 나온 뒤 들어가지 않고 계속 돈다.
/// 새 게임+ 특성 데이터에만 연결한다(일반 모드 데이터에는 넣지 않는다). 동작은 NGPlusBoomerangOrbit.
/// </summary>
[CreateAssetMenu(fileName = "Boomerang Plus Permanent Orbit", menuName = "Game/Skill Command/Boomerang Plus Permanent Orbit")]
public class SC_BoomerangPlusPermanentOrbit : SkillCommand
{
    public override void Execute(ICommandHandleSystem _system)
    {
        PrintDebug();
        _system.characterStatCH.ActivateBoomerangPlusPermanentOrbit(true);
    }

    public override void Undo(ICommandHandleSystem _system)
    {
        _system.characterStatCH.ActivateBoomerangPlusPermanentOrbit(false);
    }
}
