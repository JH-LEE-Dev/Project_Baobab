using UnityEngine;

/// <summary>
/// 충격파+ 소형 폭발(새 게임+) - 충격파가 지나온 자리에 타일 칸당 0.5개 밀도로 소형 폭발을 남긴다. 동작은 ShockWavePlusExplosionSystem.
/// 새 게임+ 특성 데이터에만 연결한다(일반 모드 데이터에는 넣지 않는다).
/// </summary>
[CreateAssetMenu(fileName = "ShockWave Plus Explosion", menuName = "Game/Skill Command/ShockWave Plus Explosion")]
public class SC_ShockWavePlusExplosion : SkillCommand
{
    public override void Execute(ICommandHandleSystem _system)
    {
        PrintDebug();
        _system.characterStatCH.ActivateShockWavePlusExplosion(true);
    }

    public override void Undo(ICommandHandleSystem _system)
    {
        _system.characterStatCH.ActivateShockWavePlusExplosion(false);
    }
}
