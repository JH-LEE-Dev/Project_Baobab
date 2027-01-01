using UnityEngine;

/// <summary>
/// 루미 : 벌목 로봇+(새 게임+) - 벌목 로봇+의 관통 투사체와 감전 파동이 나무에 피해를 줘도 루미가 발동한다.
/// 새 게임+ 특성 데이터에만 연결한다(일반 모드 데이터에는 넣지 않는다). 동작은 NGPlusLumiTrigger.
/// </summary>
[CreateAssetMenu(fileName = "Lumi Drone Plus", menuName = "Game/Skill Command/Lumi Drone Plus")]
public class SC_LumiDronePlus : SkillCommand
{
    public override void Execute(ICommandHandleSystem _system)
    {
        PrintDebug();
        _system.characterStatCH.ActivateLumiDronePlus(true);
    }

    public override void Undo(ICommandHandleSystem _system)
    {
        _system.characterStatCH.ActivateLumiDronePlus(false);
    }
}
