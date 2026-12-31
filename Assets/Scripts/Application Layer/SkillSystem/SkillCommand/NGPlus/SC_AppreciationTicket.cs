using UnityEngine;

/// <summary>
/// 감사 티켓(새 게임+ 엔딩 특성) - 마을 오프로드가 프로펠러기로 바뀌고, 이 상태로 타면 새 게임+ 엔딩이 시작된다.
/// 특성 창에서 찍으면 창을 닫을 때 전리품 진화 연출과 함께 바뀐다(NGPlusTownAirplane).
/// 새 게임+ 특성 데이터에만 연결한다(일반 모드 데이터에는 넣지 않는다).
/// </summary>
[CreateAssetMenu(fileName = "Appreciation Ticket", menuName = "Game/Skill Command/Appreciation Ticket")]
public class SC_AppreciationTicket : SkillCommand
{
    public override void Execute(ICommandHandleSystem _system)
    {
        PrintDebug();
        _system.townObjSystemCH.SetAppreciationTicket(true);
    }

    public override void Undo(ICommandHandleSystem _system)
    {
        _system.townObjSystemCH.SetAppreciationTicket(false);
    }
}
