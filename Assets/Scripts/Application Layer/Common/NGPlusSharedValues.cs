/// <summary>
/// [새 게임+ 전용] 본편 프리팹에서 읽은 시작 값을 NGPlusTuning 값으로 바꿔 넣는다.
/// 본편 클래스는 초기화할 때 모드를 확인하고 이 함수를 한 번 부르기만 한다. 실행 중인 인스턴스의 값만 바뀌고 프리팹은 그대로다.
/// 인스턴스는 메인 메뉴로 나갈 때 GameInstaller와 함께 사라지므로 값이 본편으로 넘어가지 않는다.
/// </summary>
public static class NGPlusSharedValues
{
    // 무기·과열 시작 값. StatComponent.Initialize가 기준값(base…)을 잡기 전에 불러, 기준값도 이 값으로 잡히게 한다.
    public static void ApplyWeaponStats(StatComponent _stat)
    {
        _stat.axeAttackCoolTime = NGPlusTuning.AxeCoolTime;
        _stat.axeAttackRangeMultiplier = NGPlusTuning.AxeRangeMultiplier;
        _stat.axeDurability = NGPlusTuning.AxeDurability;
        _stat.axeDurabilityDecAmount = NGPlusTuning.AxeDurabilityDecAmount;
        _stat.criticalChance = NGPlusTuning.CriticalChance;
        _stat.ciriticalDamageMul = NGPlusTuning.CriticalDamageMul;
        _stat.shockWaveSpeed = NGPlusTuning.ShockWaveSpeed;
        _stat.shockWaveDuration = NGPlusTuning.ShockWaveDuration;
        _stat.shockWaveCreateDelay = NGPlusTuning.ShockWaveCreateDelay;
        _stat.boomerangHitRadius = NGPlusTuning.BoomerangHitRadius;
        _stat.boomerangCooldown = NGPlusTuning.BoomerangCooldown;
        _stat.droneAttackRange = NGPlusTuning.DroneAttackRange;
        _stat.droneActiveDuration = NGPlusTuning.DroneActiveDuration;
        _stat.droneDamageInterval = NGPlusTuning.DroneDamageInterval;

        _stat.overheatMaxValue = NGPlusTuning.OverheatMaxValue;
        _stat.overheatDamagePerLevel = NGPlusTuning.OverheatDamagePerLevel;
        _stat.overheatAxeAttackSpeedPerLevel = NGPlusTuning.OverheatAxeAttackSpeedPerLevel;
        _stat.overheatTierThresholds = NGPlusTuning.CreateOverheatTierThresholds();
        _stat.overheatBurnRatios = NGPlusTuning.CreateOverheatBurnRatios();
        _stat.overheatBurnTickCount = NGPlusTuning.OverheatBurnTickCount;
        _stat.overheatBurnTickInterval = NGPlusTuning.OverheatBurnTickInterval;
        _stat.shockWaveOverheatDurationBase = NGPlusTuning.ShockWaveOverheatDurationBase;
        _stat.shockWaveOverheatDurationPerLevel = NGPlusTuning.ShockWaveOverheatDurationPerLevel;
        _stat.boomerangOverheatHitRadiusPerLevel = NGPlusTuning.BoomerangOverheatHitRadiusPerLevel;
        _stat.boomerangOverheatCooldownMul = NGPlusTuning.BoomerangOverheatCooldownMul;
    }

    // 도끼 평타 판정(AttackComponent)
    public static void ApplyAxeHitArea(ref float _radius, ref float _halfAngle, ref float _radiusLeniency, ref float _angleLeniency)
    {
        _radius = NGPlusTuning.AxeEllipseRadius;
        _halfAngle = NGPlusTuning.AxeHalfAngle;
        _radiusLeniency = NGPlusTuning.AxeHitRadiusLeniency;
        _angleLeniency = NGPlusTuning.AxeHitAngleLeniency;
    }

    // 대시 대신 쓰는 텔레포트의 저장 횟수·충전 시간(Character)
    public static void ApplyTeleportCharges(ref int _charges1, ref int _charges2, ref int _charges3, ref float _seconds1, ref float _seconds2, ref float _seconds3)
    {
        _charges1 = NGPlusTuning.TeleportMaxCharges(1);
        _charges2 = NGPlusTuning.TeleportMaxCharges(2);
        _charges3 = NGPlusTuning.TeleportMaxCharges(3);
        _seconds1 = NGPlusTuning.TeleportRechargeSeconds(1);
        _seconds2 = NGPlusTuning.TeleportRechargeSeconds(2);
        _seconds3 = NGPlusTuning.TeleportRechargeSeconds(3);
    }

    // 불씨(EmberItemController). 효율 감소는 NGPlusTuning.EmberGainEfficiency가 따로 계산한다.
    public static void ApplyEmber(ref float _overheatGain, ref float _initialPerTree, ref float _spawnInterval, ref int _dropMin, ref int _dropMax, ref float _lifetime)
    {
        _overheatGain = NGPlusTuning.EmberOverheatGain;
        _initialPerTree = NGPlusTuning.EmberInitialPerTree;
        _spawnInterval = NGPlusTuning.EmberNaturalSpawnInterval;
        _dropMin = NGPlusTuning.EmberDropCountMin;
        _dropMax = NGPlusTuning.EmberDropCountMax;
        _lifetime = NGPlusTuning.EmberDroppedLifetime;
    }

    // 나무 열기의 범위(판정·예고 타원 공용)와 예고 시간(InDungeonVFXManager)
    public static void ApplyTreeHeatArea(ref float _radius, ref float _leadTime)
    {
        _radius = NGPlusTuning.TreeHeatRadius;
        _leadTime = NGPlusTuning.TreeHeatIndicatorLeadTime;
    }

    // ── 전리품 획득·성장·발동 (InDungeonObjectManager) ──
    public static void ApplyPinwheel(ref float _drop, ref float _dropPerKill, ref int _pityMin, ref int _pityMax, ref int _tier2, ref int _tier3)
    {
        _drop = NGPlusTuning.PinwheelDropChance;
        _dropPerKill = NGPlusTuning.PinwheelDropChancePerKill;
        _pityMin = NGPlusTuning.PinwheelPityMinKills;
        _pityMax = NGPlusTuning.PinwheelPityMaxKills;
        _tier2 = NGPlusTuning.PinwheelTier2Prestige;
        _tier3 = NGPlusTuning.PinwheelTier3Prestige;
    }

    public static void ApplySpore(ref float _drop, ref float _dropPerKill, ref int _pityMin, ref int _pityMax, ref int _tier2, ref int _tier3)
    {
        _drop = NGPlusTuning.SporeDropChance;
        _dropPerKill = NGPlusTuning.SporeDropChancePerKill;
        _pityMin = NGPlusTuning.SporePityMinKills;
        _pityMax = NGPlusTuning.SporePityMaxKills;
        _tier2 = NGPlusTuning.SporeTier2Prestige;
        _tier3 = NGPlusTuning.SporeTier3Prestige;
    }

    // 증폭 비율은 디버프 이펙트를 미리 준비할 때(PrewarmSporeDebuffVfx) 읽는다.
    public static void ApplySporeBurst(ref float _chance1, ref float _chance2, ref float _chance3, ref float _amplify1, ref float _amplify2, ref float _amplify3)
    {
        _chance1 = NGPlusTuning.SporeBurstChance(1);
        _chance2 = NGPlusTuning.SporeBurstChance(2);
        _chance3 = NGPlusTuning.SporeBurstChance(3);
        _amplify1 = NGPlusTuning.SporeDamageAmplify(1);
        _amplify2 = NGPlusTuning.SporeDamageAmplify(2);
        _amplify3 = NGPlusTuning.SporeDamageAmplify(3);
    }

    public static void ApplyBlackHole(ref float _drop, ref float _dropPerKill, ref int _pityMin, ref int _pityMax, ref int _tier2, ref int _tier3, ref int _gaugeMax)
    {
        _drop = NGPlusTuning.BlackHoleDropChance;
        _dropPerKill = NGPlusTuning.BlackHoleDropChancePerKill;
        _pityMin = NGPlusTuning.BlackHolePityMinKills;
        _pityMax = NGPlusTuning.BlackHolePityMaxKills;
        _tier2 = NGPlusTuning.BlackHoleTier2Prestige;
        _tier3 = NGPlusTuning.BlackHoleTier3Prestige;
        _gaugeMax = NGPlusTuning.BlackHoleGaugeMax;
    }

    public static void ApplyAxeDance(ref float _drop, ref float _dropPerKill, ref int _pityMin, ref int _pityMax, ref int _tier3)
    {
        _drop = NGPlusTuning.AxeDanceDropChance;
        _dropPerKill = NGPlusTuning.AxeDanceDropChancePerKill;
        _pityMin = NGPlusTuning.AxeDancePityMinKills;
        _pityMax = NGPlusTuning.AxeDancePityMaxKills;
        _tier3 = NGPlusTuning.AxeDanceTier3Prestige;
    }

    public static void ApplyAxeDanceGauge(ref int _gaugeMax, ref int _perEmberMin, ref int _perEmberMax, ref float _cooldown)
    {
        _gaugeMax = NGPlusTuning.AxeDanceGaugeMax;
        _perEmberMin = NGPlusTuning.AxeDanceChargePerEmberMin;
        _perEmberMax = NGPlusTuning.AxeDanceChargePerEmberMax;
        _cooldown = NGPlusTuning.AxeDanceUltimateCooldown;
    }

    // ── 기믹 (InDungeonObjectManager) ──
    // 배리어 감소율은 "본편 기본값 - 관통력"으로 계산되므로, 새 게임+ 감소율과의 차이를 관통력의 시작 값으로 넣는다(특성은 그 위에 쌓인다).
    public static void ApplyGimmick(ref float _shieldExplosionDamage, ref float _barrierPenetration, float _mainBarrierReduction)
    {
        _shieldExplosionDamage = NGPlusTuning.ShieldExplosionBaseDamage;
        _barrierPenetration = _mainBarrierReduction - NGPlusTuning.BarrierDamageReduction;
    }
}
