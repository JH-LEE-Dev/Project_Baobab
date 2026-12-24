using System;
using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 나무 열기에 맞았을 때의 처리. 순서와 식은 본편 Character.ApplyTreeHeatHit와 같고 피해 비율만 NGPlusTuning 값이다.
/// 무적 시간과 기절 시간은 Character·KnockBackState가 모드를 확인해 새 게임+ 값을 쓴다.
/// </summary>
public static class NGPlusTreeHeat
{
    private static uint rng = 0x9E3779B9u;

    /// <summary>맞은 나무가 열기를 뿜기까지의 시간(초). 본편과 같은 전역 난수 대신 자체 난수로 고른다.</summary>
    public static float RollEmitDelay()
    {
        rng ^= rng << 13;
        rng ^= rng >> 17;
        rng ^= rng << 5;
        return Mathf.Lerp(NGPlusTuning.TreeHeatDelayMin, NGPlusTuning.TreeHeatDelayMax, (rng & 0xFFFFFFu) / 16777215f);
    }

    /// <summary>반환값은 본편과 같다: 맞는 연출을 낼지(면역 100%이거나 이 피해로 쓰러졌으면 false).</summary>
    public static bool Apply(Character _character, PHealthComponent _health, Action<bool> _startInvulnerable, Vector3Int _cellOffset)
    {
        if (_character.bDead) return false;

        float multiplier = _character.statComponent.TreeHeatMultiplier;
        _health.DecreaseStaminaFlat(_health.GetMaxStamina() * NGPlusTuning.TreeHeatDamageMaxStaminaRatio * multiplier);

        // 이 피해로 쓰러졌으면 사망 연출에 맡긴다.
        if (_character.bDead) return false;

        bool bShowFeedback = 0f < multiplier;
        _startInvulnerable(bShowFeedback);

        if (false == bShowFeedback) return false;

        KnockBackState knockBackState = _character.stateMachine.GetState<KnockBackState>();
        knockBackState.SetKnockbackDirection(_cellOffset, multiplier);
        knockBackState.SetLockDurationScale(multiplier);
        _character.stateMachine.ChangeState<KnockBackState>();
        return true;
    }
}
