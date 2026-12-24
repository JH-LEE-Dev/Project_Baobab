using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 도끼 특성 중 본편에 상수로 박힌 규칙(회전 베기 간격, 벌목 리듬 최대 중첩, 약점 타격 기준)을 NGPlusTuning 값으로 다시 센다.
/// 횟수는 세는 물체에 붙는 이 컴포넌트가 들고 있어, 캐릭터가 사라지면 함께 사라진다. 새 게임+에서 처음 셀 때 붙고 Update는 없다.
/// </summary>
public class NGPlusAxeRules : MonoBehaviour
{
    private int whirlwindSwings;
    private int rhythmStack;

    private static NGPlusAxeRules Get(GameObject _owner)
    {
        return _owner.TryGetComponent(out NGPlusAxeRules rules) ? rules : _owner.AddComponent<NGPlusAxeRules>();
    }

    /// <summary>도끼를 한 번 휘둘렀다. 이번 스윙이 회전 베기면 true.</summary>
    public static bool CountWhirlwind(GameObject _owner)
    {
        NGPlusAxeRules rules = Get(_owner);
        rules.whirlwindSwings = (rules.whirlwindSwings + 1) % NGPlusTuning.WhirlwindSwingInterval;
        return 0 == rules.whirlwindSwings;
    }

    public static void ResetWhirlwind(GameObject _owner)
    {
        // 정리·파괴 중에도 불릴 수 있으므로 없으면 새로 붙이지 않는다(없으면 센 것도 없다).
        if (_owner.TryGetComponent(out NGPlusAxeRules rules)) rules.whirlwindSwings = 0;
    }

    /// <summary>
    /// 벌목 리듬 중첩. _mainStack은 본편이 방금 1을 더한(본편 상한까지만) 값이다. 1이면 끊겼다가 새로 시작한 것이라 1부터 다시 센다.
    /// </summary>
    public static int CountRhythm(GameObject _owner, int _mainStack)
    {
        NGPlusAxeRules rules = Get(_owner);
        rules.rhythmStack = (1 >= _mainStack) ? 1 : Mathf.Min(rules.rhythmStack + 1, NGPlusTuning.AttackRhythmMaxStack);
        return rules.rhythmStack;
    }

    /// <summary>
    /// 첫 인사·약점 타격의 추가 피해와 연출 표시를 처음부터 다시 계산한다. 약점 기준 체력만 새 게임+ 값이고 식은 AttackComponent.ProcessAxeHit와 같다.
    /// </summary>
    public static float GetBonusDamage(StatComponent _stat, IBaseHealthComponent _health, float _currentHp, float _maxHp, float _damage, out int _accent)
    {
        float extraDamage = 0f;
        _accent = 0;

        if (!_health.bIsFirstDamage)
        {
            extraDamage += _damage * _stat.helloDamageMul;
            if (_stat.helloDamageMul > 0f) _accent |= TreeObj.AxeAccentHello;
        }

        if (_maxHp > 0f && FinalAttackRule.IsHealthRatioAtOrBelow(_health, _currentHp, _maxHp, NGPlusTuning.WeakPointHealthRatio))
        {
            extraDamage += _damage * _stat.weakPointDamageMul;
            if (_stat.weakPointDamageMul > 0f) _accent |= TreeObj.AxeAccentWeakPoint;
        }

        return extraDamage;
    }
}
