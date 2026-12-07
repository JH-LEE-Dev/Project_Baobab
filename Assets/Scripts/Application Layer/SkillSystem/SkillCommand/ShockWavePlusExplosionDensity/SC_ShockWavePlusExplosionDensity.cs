using UnityEngine;

/// <summary>
/// 충격파+ 소형 폭발 증가(새 게임+) - 소형 폭발 밀도를 amount% 올린다(100 = 2배).
/// 새 게임+ 특성 데이터에만 연결한다(일반 모드 데이터에는 넣지 않는다).
/// </summary>
[CreateAssetMenu(fileName = "ShockWave Plus Explosion Density", menuName = "Game/Skill Command/ShockWave Plus Explosion Density")]
public class SC_ShockWavePlusExplosionDensity : SkillCommand
{
    public override void Execute(ICommandHandleSystem _system)
    {
        PrintDebug();
        _system.characterStatCH.IncreaseShockWavePlusExplosionDensity(amount);
    }

    public override void Undo(ICommandHandleSystem _system)
    {
        _system.characterStatCH.IncreaseShockWavePlusExplosionDensity(-amount);
    }
}
