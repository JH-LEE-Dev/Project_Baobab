using UnityEngine;

/// <summary>
/// 부메랑+(새 게임+) - 캐릭터 둘레를 나선으로 1.5바퀴 돌고 몸으로 돌아오는 부메랑을 amount개 늘린다. 동작은 Character.UpdateOrbitBoomerang.
/// 새 게임+ 특성 데이터에만 연결한다(일반 모드 데이터에는 넣지 않는다).
/// </summary>
[CreateAssetMenu(fileName = "Boomerang Plus", menuName = "Game/Skill Command/Boomerang Plus")]
public class SC_BoomerangPlus : SkillCommand
{
    public override void Execute(ICommandHandleSystem _system)
    {
        PrintDebug();
        _system.characterStatCH.IncreaseBoomerangPlusCount((int)amount);
    }

    public override void Undo(ICommandHandleSystem _system)
    {
        _system.characterStatCH.IncreaseBoomerangPlusCount(-(int)amount);
    }
}
