using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 새 게임+ 부메랑+ 궤도 값 계산. 일반 모드는 부르지 않는다(Character.LaunchOrbitBoomerangs, Boomerang.UpdateOrbit에서만 쓴다).
///
/// 지속 시간(궤도 위에 나타나기 시작해 다 사라지기까지의 시간)과 회전 속도는 서로 따로 논다.
/// 회전 속도가 오르면 한 바퀴가 빨라지고, 지속 시간은 그대로라 그 시간 동안 더 많이 돈다.
/// 상시 회전이면 바퀴 수가 무한이라 처음 한 번 나타난 뒤 사라지지 않는다.
/// </summary>
public static class NGPlusBoomerangOrbit
{
    public static float GetSecondsPerTurn(StatComponent _stat)
    {
        // 하한은 Boomerang.LaunchOrbit의 하한(0.05초)과 맞춘다. 다르면 바퀴 수(GetTurns)를 잘린 값과 다른 값으로 셈해 지속 시간이 어긋난다.
        return Mathf.Max(NGPlusTuning.BoomerangOrbitSecondsPerTurn / Mathf.Max(_stat.boomerangPlusOrbitSpeed, 0.01f), 0.05f);
    }

    public static float GetTurns(StatComponent _stat, float _secondsPerTurn)
    {
        if (_stat.bBoomerangPlusPermanentOrbit) return float.PositiveInfinity;

        float duration = NGPlusTuning.BoomerangOrbitTurns * NGPlusTuning.BoomerangOrbitSecondsPerTurn * Mathf.Max(_stat.boomerangPlusOrbitDuration, 0.01f);
        return duration / Mathf.Max(_secondsPerTurn, 0.01f);
    }

    /// <summary>
    /// 상시 회전(바퀴 수 무한)은 커지는 구간이 끝난 뒤 한 바퀴씩 시간을 되감아 값이 끝없이 커지지 않게 한다(위치는 같다).
    /// 바퀴 수가 유한하면 그대로 돌려준다.
    /// </summary>
    public static float WrapInfiniteTimer(float _orbitTimer, float _orbitTurns, float _secondsPerTurn)
    {
        if (false == float.IsPositiveInfinity(_orbitTurns) || _secondsPerTurn <= 0f) return _orbitTimer;

        float wrapAt = NGPlusTuning.BoomerangOrbitAppearTime + _secondsPerTurn;
        while (_orbitTimer >= wrapAt)
        {
            _orbitTimer -= _secondsPerTurn;
        }
        return _orbitTimer;
    }

    /// <summary>그림 크기 배율. 나타날 때 0 → 1, 사라질 때 1 → 0. 지속 시간이 아주 짧으면 절반씩 나눠 쓴다.</summary>
    public static float GetScale(float _orbitTimer, float _duration)
    {
        float appearTime = Mathf.Min(NGPlusTuning.BoomerangOrbitAppearTime, _duration * 0.5f);
        float vanishTime = Mathf.Min(NGPlusTuning.BoomerangOrbitVanishTime, _duration * 0.5f);
        return SmoothStep01(_orbitTimer / appearTime) * SmoothStep01((_duration - _orbitTimer) / vanishTime);
    }

    /// <summary>작아지기 시작하는 시각. 상시 회전이면 무한이다.</summary>
    public static float GetVanishStartTime(float _duration)
    {
        return _duration - Mathf.Min(NGPlusTuning.BoomerangOrbitVanishTime, _duration * 0.5f);
    }

    private static float SmoothStep01(float _t)
    {
        _t = Mathf.Clamp01(_t);
        return _t * _t * (3f - 2f * _t);
    }
}

/// <summary>
/// 부메랑+ 타격 판정. 부메랑 하나에 하나씩 붙고(Boomerang.LaunchOrbit에서 처음 만들어 재사용), 궤도 단계에서만 매 프레임 불린다.
///
/// 일반 부메랑처럼 공격 주기(damageInterval)마다 범위 안을 다시 때리지 않고, 부메랑 판정이 나무에 닿는 순간 한 번만 때린다.
/// 그 나무에서 판정이 벗어나기 전까지는 다시 때리지 않는다(벗어났다가 다시 닿으면 또 한 번). 그래서 공격 속도 스탯은 쓰지 않는다.
/// 닿음 여부는 일반 부메랑(Boomerang.ApplyDamageInRange)과 같은 모양으로 잰다 - 직전 판정 위치~지금 위치 선분에서
/// 나무 윗부분(topRoot)이나 밑동까지 거리가 hitRadius 이하. 피해·치명타·마무리 벌목·화상 값은 발사 시점 값을 받아 둔다(일반 부메랑과 같다).
/// </summary>
public sealed class NGPlusBoomerangContact
{
    // Boomerang.TopRootScanMargin과 같은 값(topRoot는 밑동보다 0.75 위).
    private const float TopRootScanMargin = 0.75f;

    private readonly List<IStaticCollidable> scanResults = new List<IStaticCollidable>(16);
    private List<TreeObj> touching = new List<TreeObj>(8);
    private List<TreeObj> touchingNext = new List<TreeObj>(8);
    private uint rng; // 치명타용 자체 난수(전역 Random을 건드리지 않는다)

    private Vector2 lastPosition;
    private float hitRadius;
    private int targetLayerMask;
    private float damage;
    private bool bCriticalEnabled;
    private float criticalChance;
    private float criticalDamageMul;
    private float finalAttackHealthRatio;
    private StatComponent burnStat;
    private IOverheatComponent overheatSource;
    private bool bPlayHaptic;

    /// <summary>발사 시점 값을 받아 판정을 새로 시작한다. _reuse가 있으면 그것을 다시 쓴다(할당은 부메랑마다 처음 한 번).</summary>
    public static NGPlusBoomerangContact Begin(NGPlusBoomerangContact _reuse, Vector2 _startPosition, float _hitRadius, int _targetLayerMask,
        float _damage, bool _bCriticalEnabled, float _criticalChance, float _criticalDamageMul, float _finalAttackHealthRatio,
        StatComponent _burnStat, IOverheatComponent _overheatSource, bool _bPlayHaptic, int _seed)
    {
        NGPlusBoomerangContact c = _reuse ?? new NGPlusBoomerangContact();
        c.touching.Clear();
        c.touchingNext.Clear();
        if (0u == c.rng) c.rng = ((uint)_seed * 2654435761u) | 1u;

        c.lastPosition = _startPosition;
        c.hitRadius = Mathf.Max(_hitRadius, 0f);
        c.targetLayerMask = _targetLayerMask;
        c.damage = _damage;
        c.bCriticalEnabled = _bCriticalEnabled;
        c.criticalChance = _criticalChance;
        c.criticalDamageMul = _criticalDamageMul;
        c.finalAttackHealthRatio = _finalAttackHealthRatio;
        c.burnStat = _burnStat;
        c.overheatSource = _overheatSource;
        c.bPlayHaptic = _bPlayHaptic;
        return c;
    }

    /// <summary>부메랑을 이번 프레임 위치로 옮긴 뒤 부른다.</summary>
    public void Tick(Vector2 _position)
    {
        Vector2 segStart = lastPosition;
        Vector2 segEnd = _position;
        lastPosition = segEnd;

        touchingNext.Clear();

        if (null != CollisionSystem.Instance)
        {
            Vector2 scanCenter = (segStart + segEnd) * 0.5f;
            float scanRadius = Vector2.Distance(segStart, segEnd) * 0.5f + hitRadius + TopRootScanMargin;
            CollisionSystem.Instance.GetCollidablesInRadius(scanCenter, scanRadius, targetLayerMask, scanResults);

            float hitRadiusSqr = hitRadius * hitRadius;
            for (int i = 0; i < scanResults.Count; i++)
            {
                // 묘목(bCanApplyDamage false)은 닿은 것으로 치지 않는다 - 자라서 때릴 수 있게 된 순간 닿아 있으면 그때 한 번 맞는다.
                if (scanResults[i] is TreeObj treeObj && !treeObj.bDead && !treeObj.IsPooled && treeObj.bCanApplyDamage)
                {
                    bool isHit = DistancePointToSegmentSqr(GetTreeTopPosition(treeObj), segStart, segEnd) <= hitRadiusSqr
                        || DistancePointToSegmentSqr(treeObj.Position, segStart, segEnd) <= hitRadiusSqr;
                    if (isHit) touchingNext.Add(treeObj);
                }
            }
        }

        // 이번 프레임 목록을 "닿아 있음"으로 바꾸고, 직전 프레임에 없던 나무만 때린다.
        List<TreeObj> prev = touching;
        touching = touchingNext;
        touchingNext = prev;

        bool bAnyEnter = false;
        for (int i = 0; i < touching.Count; i++)
        {
            if (false == prev.Contains(touching[i]))
            {
                bAnyEnter = true;
                break;
            }
        }
        if (false == bAnyEnter) return;

        // 치명타는 이 프레임에 한 번만 굴리고, 이번에 새로 닿은 나무 전체에 같은 결과를 쓴다(일반 부메랑 틱과 같은 규칙).
        float tickDamage = damage;
        bool bCritical = bCriticalEnabled && NextRandom01() < criticalChance;
        if (bCritical) tickDamage *= criticalDamageMul;

        bool bHitAny = false;
        // 부메랑으로 쓰러지는 나무는 플레이어 공격으로 벌목된 것이다(PlayerAttackDamageScope 참고).
        using (PlayerAttackDamageScope.Enter())
        {
            TreeTileWriteBatch.Begin();
            try
            {
                for (int i = 0; i < touching.Count; i++)
                {
                    TreeObj treeObj = touching[i];
                    if (prev.Contains(treeObj)) continue;
                    // 앞 나무가 쓰러지며 연쇄 피해로 뒤 나무가 먼저 쓰러져 풀로 돌아갔을 수 있다.
                    if (treeObj.bDead || treeObj.IsPooled || false == treeObj.bCanApplyDamage) continue;

                    float hitDamage = FinalAttackRule.ApplyToSkillDamage(treeObj, tickDamage, finalAttackHealthRatio, bCritical ? criticalDamageMul : 1f);
                    treeObj.TakeDamage(hitDamage, false, bCritical);
                    bHitAny = true;
                    NGPlusLumiTrigger.ReportBoomerangPlusHit(treeObj, hitDamage);

                    if (null != burnStat)
                    {
                        int overheatLevel = null != overheatSource ? overheatSource.OverheatLevel : 0;
                        treeObj.ApplyOverheatBurn(burnStat.GetOverheatBurnRatio(overheatLevel), burnStat.overheatBurnTickCount, burnStat.overheatBurnTickInterval, false);
                    }
                }
            }
            finally
            {
                TreeTileWriteBatch.End();
            }
        }

        if (bHitAny && bPlayHaptic)
        {
            Rumble.Play(EHapticEvent.BoomerangImpact);
        }
    }

    private float NextRandom01()
    {
        rng ^= rng << 13;
        rng ^= rng >> 17;
        rng ^= rng << 5;
        return (rng & 0xFFFFFF) / 16777216f;
    }

    private static Vector2 GetTreeTopPosition(TreeObj _treeObj)
    {
        return _treeObj.treeVisualComponent != null ? (Vector2)_treeObj.treeVisualComponent.GetTopRootPosition() : _treeObj.Position;
    }

    private static float DistancePointToSegmentSqr(Vector2 _p, Vector2 _a, Vector2 _b)
    {
        Vector2 ab = _b - _a;
        float ab2 = Vector2.Dot(ab, ab);
        if (ab2 < 0.0001f) return (_p - _a).sqrMagnitude;

        float t = Mathf.Clamp01(Vector2.Dot(_p - _a, ab) / ab2);
        Vector2 closest = _a + ab * t;
        return (_p - closest).sqrMagnitude;
    }
}
