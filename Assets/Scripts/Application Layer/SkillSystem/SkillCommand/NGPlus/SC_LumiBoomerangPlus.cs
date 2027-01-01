using UnityEngine;

/// <summary>
/// 루미 : 부메랑+(새 게임+) - 부메랑+가 나무에 피해를 줘도 루미가 발동한다.
/// 새 게임+ 특성 데이터에만 연결한다(일반 모드 데이터에는 넣지 않는다). 동작은 NGPlusLumiTrigger.
/// </summary>
[CreateAssetMenu(fileName = "Lumi Boomerang Plus", menuName = "Game/Skill Command/Lumi Boomerang Plus")]
public class SC_LumiBoomerangPlus : SkillCommand
{
    public override void Execute(ICommandHandleSystem _system)
    {
        PrintDebug();
        _system.characterStatCH.ActivateLumiBoomerangPlus(true);
    }

    public override void Undo(ICommandHandleSystem _system)
    {
        _system.characterStatCH.ActivateLumiBoomerangPlus(false);
    }
}
