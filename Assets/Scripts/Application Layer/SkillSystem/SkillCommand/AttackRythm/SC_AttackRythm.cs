using UnityEngine;

[CreateAssetMenu(fileName = "Attack Rythm", menuName = "Game/Skill Command/Attack Rythm")]
public class SC_AttackRythm : SkillCommand
{
    // 벌목 리듬 M(중첩당 1.5%)은 I(1%)를 대체한다(합 2.5%가 아님). 예전엔 마지막에 적용된 값으로 덮어써서
    // 이어하기 불러오기 순서(M → I) 때문에 둘 다 가져도 1%로 내려갔다.
    public override bool bTakesHighestAmount => true;

    public override void Execute(ICommandHandleSystem _system)
    {
        PrintDebug();
        _system.characterStatCH.SetAttackRythmSpeedAmount(amount);
    }

    public override void Undo(ICommandHandleSystem _system)
    {
        _system.characterStatCH.SetAttackRythmSpeedAmount(0f);
    }
}
