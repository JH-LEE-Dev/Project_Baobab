using System;
using System.Collections.Generic;
using UnityEngine;

public enum ProgressionType
{
    Manual,            // 1. 공식 없이 직접 값을 리스트로 책정
    BasePlusLevelBase, // 2. 값 + (레벨 * 값)
    BaseTimesLevel,    // 3. 값 * 레벨
    Constant           // 4. 레벨에 상관없이 고정된 값 (baseValue 사용)
}

[Serializable]
public struct ProgressionCurve
{
    public ProgressionType type;
    // double로 저장: float는 1천만 단위를 넘으면 정확히 못 담아 1e+12가 999,999,995,904로 바뀜(비용 표기 1000B)
    public double baseValue;
    public List<double> manualValues; // Manual 타입일 때 사용 (인덱스 0이 1레벨)

    // 스킬 수치용. 예전 float 필드일 때와 같은 결과가 나오도록 float로 내려서 같은 식으로 계산
    public float Evaluate(int _targetLevel)
    {
        if (_targetLevel <= 0) return 0;

        float floatBase = (float)baseValue;
        switch (type)
        {
            case ProgressionType.Manual:
                if (manualValues != null && manualValues.Count >= _targetLevel)
                    return (float)manualValues[_targetLevel - 1];
                return 0;
            case ProgressionType.BasePlusLevelBase:
                // 값 + (레벨 * 값)
                return floatBase + (_targetLevel * floatBase);
            case ProgressionType.BaseTimesLevel:
                // 값 * 레벨
                return floatBase * _targetLevel;
            case ProgressionType.Constant:
                // 레벨에 관계없이 고정 값
                return floatBase;
            default:
                return 0;
        }
    }

    // 재화 비용용. 입력값(유효숫자 15자리)을 그대로 살려 decimal로 계산해 큰 금액도 1원까지 정확
    public decimal EvaluateDecimal(int _targetLevel)
    {
        if (_targetLevel <= 0) return 0m;

        switch (type)
        {
            case ProgressionType.Manual:
                if (manualValues != null && manualValues.Count >= _targetLevel)
                    return MoneyMath.ToDecimal(manualValues[_targetLevel - 1]);
                return 0m;
            case ProgressionType.BasePlusLevelBase:
            {
                decimal decimalBase = MoneyMath.ToDecimal(baseValue);
                return decimalBase + (_targetLevel * decimalBase);
            }
            case ProgressionType.BaseTimesLevel:
                return MoneyMath.ToDecimal(baseValue) * _targetLevel;
            case ProgressionType.Constant:
                return MoneyMath.ToDecimal(baseValue);
            default:
                return 0m;
        }
    }
}

[Serializable]
public struct SkillCost
{
    public ProgressionCurve moneyCurve;
    public ProgressionCurve carrotCurve;
}


[Serializable]
public struct SkillCommandInfo
{
    public SkillCommandType skillCommandType;
    public ProgressionCurve amountCurve;
}

[Serializable]
public struct Skill
{
    public SkillType skillType;
    public int maxLevel;
    public SkillCost cost;
    public List<SkillCommandInfo> skillTypes;
    public List<SkillType> prerequisiteSkills;
}

public struct SkillInfo
{
    public SkillType skillType;
    public int currentLevel;
    public int maxLevel;
    public MoneyType moneyType;
    public long nextCost;
    public List<SkillType> prerequisiteSkills;
}

public enum SkillType
{
    None,
    InventoryExpansion1,//인벤토리확장I


    LogCapacityIncrease1, //원목 수납력 증가I
    LogCapacityIncrease2, //원목 수납력 증가II


    SawmillLogStorageExpansion1,//제재소 원목 보관함 확장 I
    SawmillLogStorageExpansion2,//제재소 원목 보관함 확장 II


    ConveyorSpeed1, //컨베이어 속도 I
    PowerSupply, // 전력공급
    LogProcessingSpeed1,//원목가공속도I
    LogProcessingSpeed2, //원목가공속도II





    LogValue1, //원목 가치1
    WideGreenForestOvergrowth, // 풀빛너른숲 과성장 

    BountifulTree1, // 아낌없이주는나무1
    BountifulTree2, // 아낌없이주는나무2

    FascinatingLogChance1, // 희귀원목확률I








    AxeDamage1,//도끼데미지I
    AxeDamage2,//도끼데미지II
    AxeDamage3,//도끼데미지3


    AxeDurability1, //도끼 내구도I

    SteelAxe1, // 강철도끼 I

    AxeRange1, // 도끼 범위 I
    Shockwave1, //충격파I
    ShockwaveDamage1, //충격파데미지I
    ShockwaveRange1, // 충격파 범위 I


    AxeAttackSpeed1, // 도끼 공격 속도 I

    AxeCriticalChance1, // 도끼 치명타 확률1
    AxeCriticalDamage1, // 도끼 치명타 데미지1



    EfficientMovement1, // 효율적인 이동I
    MovementSpeed, //이동속도I

    SporeShieldRegenBlock1, // 포자막 회복 억제1




    PickupRange1, //획득범위 I


    Stamina1, // 지구력1
    Stamina2, // 지구력2

    FatigueMaxIncrease1, // 피로도 최대치 증가1
    FatigueMaxIncrease2, // 피로도 최대치 증가 II
    FatigueMaxIncrease3, // 피로도 최대치 증가3

    SourceOfSpeed1, // 속도의 원천

    WoodenTransportBoxExpansion1,  // 운반상자확장1
    WoodenTransportBoxExpansion2,   //  운반상자확장2
    LogValue2, // 원목가치2

    Shockwave2, //충격파2
    ShockwaveDamage2, //충격파데미지2
    ShockwaveRange2, // 충격파 범위2

    ShockWaveEnforcement,  // 충격파 파동 강화 M
    ShockWaveCritical,  // 충격파 치명타 적용 M
    ShockwaveDamage3, // 충격파데미지3
    Shockwave3, //충격파 M
    ShockWaveMastery, // 충격파 경지
    ShockwaveRange3, // 충격파 범위3

    SteelAxe2, // 강철도끼2
    AxeDurability2, // 도끼내구도2
    MultiAttack, //도끼 다중 공격
    AxeDamage4, // 도끼 공격력 4
    AxeCriticalChance2, // 도끼 치명타 확률2
    AxeCriticalDamage2, // 도끼 치명타 데미지2


    Boomerang1, //부메랑1
    BoomerangDamage1, //부메랑데미지1
    BoomerangRange1, //부메랑 범위1

    LogValue3, // 원목가치 3
    BountifulTree3, // 아낌없나무 3
    FluffySporeForestOverGrowth, // 몽글포자과성장
    FascinatingLogChance2, // 희귀 원목 확률2
    TreeVitamin1, //나무 영양제1
    LogProcessingSpeed3, // 원목 가공 속도 3
    ProcessLineExpand1, // 제재소 증설 1
    ItemTransferSpeedUP1, // 상자 넣기 속도 1
    FatigueMaxIncrease4, //피로도 최대치 증가4
    SourceOfStamina1, // 체력의 원천

    SporeShieldRegenBlock2, // 포자막 회복 억제2
    SporeShieldCut1, // 포자 절단
    SporeShieldPenetration1, // 포자 관통력
    SporeShieldCut2, // 포자 절단2
    SporeShieldPenetration2, // 포자 관통력2

    ShieldExplosionUnlock, // 포자막 폭발

    ShieldExplosionDamage1, // 포자막 폭발 데미지1
    ShieldExplosionRange1, // 포자막 폭발 범위1

    LogProcessingSpeed4, // 원목 가공속도 4
    SporeShieldCut3, // 포자절단 M
    SporeShieldPenetration3, // 포자 관통력 M
    SporeShieldRegenBlock3, //포자막 회복 억제 M

    Boomerang2, //부메랑2
    Boomerang3, // 부메랑3
    BoomerangDamage2, //부메랑데미지2
    BoomerangDamage3, //부메랑데미지3
    BoomerangRange2, //부메랑 범위2
    BoomerangRange3, //부메랑 범위3
    BoomerangDistance, // 부메랑 사정거리 M
    BoomerangCooldownReduction, // 부메랑 쿨타임 감소 M
    BoomerangAttackSpeed1,
    BoomerangAttackSpeed2, // 부메랑 공속 M
    BoomerangCritical, // 부메랑 지명타 적용


    FatigueMaxIncrease5, // 피로도 최대치 증가 5
    Stamina3, // 지구력 M
    StaminaRecover, // 휴식
    WeakPointHit1, // 약점타격1
    ShieldExplosionResearch, // 폭발 연구

    LogValue4, // 원목 가치4
    BountifulTree4, // 아낌없이 주는 나무4
    StarrootForestOverGrowth, // 별뿌리숲 과성장

    AxeDamage5, // 도끼뎀5
    AxeAttackSpeed2, // 도끼 공격속도2
    AttackRythm1, // 벌목 리듬
    AxeDurability3, // 도끼내구도3
    SteelAxe3, // 강철도끼3
    MovementSpeed2, // 이동속도2
    EfficientMovement2, // 효율적인 이동2
    PickupRange2, // 획득 범위 2

    ConstellationManifestUnlock, // 별자리 발현
    StarPathSpeedBoost1, // 별길 걸음
    StarMarkDamage1, // 별표식 베기
    ConstellationDamage1, // 별자리 데미지
    ConstellationAfterimage1, // 별자리 잔상
    ManifestationBrand1, // 발현 낙인

    GoldTreeChance, // 황금 나무 확률
    DiamondTreeChance,  // 다이아 나무 확률
    RainbowTreeChance,  // 무지개 나무 확률


    ConveyorSpeed2,
    AutoLoadInRestArea,
    LogInsurance1,
    LogInsurance2,
    LogInsurance3,
    WhirlWind,
    RecoveryPower1,
    SourceOfSpeed2,
    Drone1,
    DroneDamage1,
    DroneAttackRange1,
    DroneAttackSpeed1,
    ProcessLineExpand2,
    TopgradeAssessment1,
    StarMarkDamage2,
    ConstellationDamage2,
    BarrierPenetration1,
    StarPathSpeedBoost2,
    Drone2,
    DroneDamage2,
    DroneCritical,
    DroneAttackSpeed2,
    DroneChainAttack1,
    Hello,
    IncreaseJackPotChance1,
    LogProcessorSpeedUp,
    LogProcessingSpeed5,
    Repair1,
    RemoteLogTransport,
    StarMarkDamage3,
    BarrierPenetration2,
    ManifestationBrand2,
    LogCapacityIncrease3,
    WoodenTransportBoxExpansion3,
    SawmillLogStorageExpansion3,
    AxeDamage6,
    AttackRythm2,
    AxeCriticalChance3,
    AxeCriticalDamage3,
    AxeRange2,
    DroneAttackRange2,
    DroneDamage3,
    DroneAttackSpeed3,
    LogValue5,
    MagmaForestOverGrowth,
    FatigueMaxIncrease6,
    SourceOfSpeed3,
    OverheatGainBonus1,
    EmberDropBonus1,
    BoomerangCooldownReduction2,
    DroneChainAttack2,
    DroneChainAttackRange1,
    Drone3,
    ShockWaveOverheatBoost,
    AxeDurability4,
    SteelAxe4,
    WeakPointHit2,
    FinalAttack,
    RemoteDeposit,
    IncreaseRepairEfficiency1,
    MovementSpeed3,
    PickupRange3,
    ItemTransferSpeedUP2,
    SourceOfStamina2,
    RecoveryPower2,
    OverheatGainBonus2,
    EmberDropBonus2,
    Preheat1,
    TreeHeatResistance1,
    BountifulTree5,
    IncreaseJackPotAmount,
    LogProcessingSpeed6,
    AxeDamage7,
    AxeAttackSpeed3,
    SteelAxe5,
    ShockwaveDamage4,
    BoomerangOverheatBoost,
    BoomerangDamage4,
    DroneOverheatBoost,
    DroneDamage4,
    IncreaseJackPotChance2,
    LogValue6,
    BountifulTree6,
    SpeciesImprovement,
    InventoryExpansion2,
    SawmillLogStorageExpansion4,
    WoodenTransportBoxExpansion4,
    LogCapacityIncrease4,
    ConveyorSpeed3,
    LogProcessingSpeed7,
    TopgradeAssessment2,
    FatigueMaxIncrease7,
    PickupRange4,
    EmberEverywhere,
    Preheat2,
    OverheatMaxIncrease,
    OverheatGainBonus3,
    OverheatEfficiency,
    TreeHeatResistance2,
    PicnicBasket,
    AutoLoadAnywhere,
    SimultaneousProcessing,
    BaseAttackIncrease, // 기본 공격력 증가 (새 게임+)
    Lumi, // 루미 (새 게임+)
    ShockWavePlusDamage4,
    BoomerangPlusOverheatBoost,
    BoomerangPlusDamage4,
    DronePlusOverheatBoost,
    DronePlusDamage4,
    BoomerangPlus3,
    BoomerangPlusAttackSpeed2,
    BoomerangPlusCooldownReduction2,
    DronePlusShockPulse2,
    DronePlusShockPulseRange1,
    DronePlus3,
    ShockWavePlusOverheatBoost,
    BoomerangPlusDamage3,
    BoomerangPlusRange3,
    DronePlusDetectionRange2,
    DronePlusDamage3,
    DronePlusAttackSpeed3,
    DronePlus2,
    DronePlusDamage2,
    DronePlusCritical,
    DronePlusAttackSpeed2,
    DronePlusShockPulse1,
    ShockWavePlusDamage3,
    BoomerangPlus2,
    DronePlus1,
    DronePlusDamage1,
    DronePlusDetectionRange1,
    DronePlusAttackSpeed1,
    BoomerangPlusDamage2,
    BoomerangPlusCooldownReduction,
    BoomerangPlusAttackSpeed1,
    BoomerangPlusCritical,
    ShockWavePlus1,
    ShockWavePlusDamage1,
    ShockWavePlusRange1,
    ShockWavePlus2,
    ShockWavePlusDamage2,
    ShockWavePlusRange2,
    ShockWavePlusEnforcement,
    ShockWavePlusCritical,
    ShockWavePlus3,
    BoomerangPlus1,
    BoomerangPlusDamage1,
    BoomerangPlusRange1,
    ShockWavePlusExplosion,
    ShockWavePlusExplosionDensity,
    MAX
}

public enum SkillCommandType
{
    None,
    InventoryExpansion,
    LogCapacityIncrease,
    SawmillLogStorageExpansion,
    LogProcessingSpeed,
    AxeDamage,
    hunting,   // 불필요
    EquipmentSwitchSpeed, // 불필요
    GunDamage, // 불필요
    LogValue,
    WideGreenForestOvergrowth, // 풀빛너른숲 과성장 
    CarrotBundle,   // 불필요
    RabbitBoom,  // 불필요
    Stamina,
    StaminaRecoveryBoost,   // 불필요
    StaminaMaxIncrease,
    OffRoadVehicle,  // 불필요
    ConveyorSpeed,
    ReserveAmmoIncrease, // 불필요
    GunMagazineCapacity, // 불필요
    Ricochet, // 불필요
    GunPenetration, // 불필요
    EfficientMovement,
    Shockwave,
    AxeRange,
    AxeDurability,
    SteelAxe,
    PowerSupply,
    PickupRange,
    FascinatingLogChance,
    RicochetRange, // 불필요
    RicochetDamage, // 불필요
    GunReloadSpeed, // 불필요
    GunAttackSpeed, // 불필요
    MovementSpeed,
    ShockwaveDamage,
    ShockwaveRange,
    AxeAttackSpeed,
    WoodenTransportBox,
    WeakPointHit,
    Hello,
    MultiAttack,
    FinalAttack,
    AttackRythm,
    WhirlWind,
    AxeCriticalChance,
    AxeCriticalDamage,
    ShockWaveCritical,
    ShockWaveEnforcement,
    ShockWaveMastery,
    IncreaseJackPotChance,
    IncreaseJackPotAmount,
    TreeVitamin,
    FluffySporeForestOverGrowth,
    StarrootForestOverGrowth,
    MagmaForestOverGrowth,
    ItemTransferSpeedUP,
    OffroadContainerRangeIncrease,
    LogProcessorSpeedUp,
    TopgradeAssessment,
    SourceOfStamina,
    SourceOfSpeed,
    StaminaRecover,
    Repair,
    IncreaseRepairEfficiency,
    LumberjackNPC,
    LumberjackNPCAttackSpeed,
    LumberjackNPCDamage,
    LumberjackNPCShockWave,
    OffroadPorterNPC,
    OffroadPorterNPCSpeed,
    OffroadPorterNPCSlotCapacity,
    OffroadPorterNPCJackpot,
    Boomerang,
    BoomerangDamage,
    BoomerangRange,
    BoomerangDistance,
    BoomerangCooldownReduction,
    BoomerangAttackSpeed,
    BoomerangCritical,
    Drone,
    DroneDamage,
    DroneAttackSpeed,
    DroneRange,
    DroneChainAttack,
    DroneChainAttackRange,
    LumberjackNPCBoomerang,
    ProcessLineExpand,
    SporeShieldRegenBlock,
    SporeShieldCut,
    SporeShieldPenetration,
    ShieldExplosionUnlock,
    ShieldExplosionDamage,
    ShieldExplosionRange,
    ShieldExplosionResearch,
    ConstellationManifestUnlock,
    StarMarkDamage,
    StarPathSpeedBoost,
    ConstellationDamage,
    ConstellationAfterimage,
    ManifestationBrand,
    StarGazeUnlock,
    AdvancedLogChance,
    PerfectLogChance,
    LumberjackNPCSpeed,
    Overheat,
    ShockWaveOverheatBoost,
    BoomerangOverheatBoost,
    DroneOverheatBoost,
    OverheatEfficiency,
    OverheatConsumptionReduction,
    OverheatGainBonus,
    HeatRecovery,
    OverheatPermanent,
    RecoveryPower,
    RemoteDeposit,
    // 용광로 계열. 기존 값이 밀리지 않도록 반드시 맨 뒤에 붙인다
    // (저장된 특성 데이터가 열거형 정수값으로 남아 있기 때문).
    BlastFurnace,
    BlastFurnaceSpeed,
    SpeciesImprovement, // 수종 개량
    GemOrePouchExpansion, // 원석 주머니 확장
    RemoteLogTransport, // 원격 운반 서비스
    AutoLoadInRestArea, // 자동 적재
    LogInsurance, // 원목 보험 증서
    Preheat, // 예열
    EmberDropBonus, // 불씨 드랍량 증가
    EmberEverywhere, // 산불 조심
    OverheatMaxIncrease, // 과열 최대치 증가
    TreeHeatResistance, // 열기 내성 강화
    PicnicBasket, // 소풍 바구니 (엔딩 특성)
    BarrierPenetration, // 배리어 관통력
    DroneCritical, // 드론 치명타 적용 (도끼 치명타 확률·배율 계승)
    AutoLoadAnywhere, // 자동 적재 2 (자동 적재 전송 범위를 던전 전체로)
    SimultaneousProcessing, // 동시 가공 (제재소가 한 번에 가공하는 원목 수 +N, 같은 종류·등급만)
    BaseAttackIncrease, // 기본 공격력 증가 (새 게임+, 도끼·충격파·부메랑·드론 기본 공격력 상수 % 증가, 100 = 2배)
    Lumi, // 루미 (새 게임+, 도끼 평타·충격파가 나무에 준 피해의 N%로 루미가 추가 타격)
    ShockWavePlus, // 충격파+ (새 게임+, 공격할 때마다 확정 발동 - 허공에 휘둘러도 나간다)
    ShockWavePlusExplosion, // 충격파+ 소형 폭발 (새 게임+, 충격파가 지나온 자리에 타일 칸당 0.5개 밀도로 소형 폭발)
    ShockWavePlusExplosionDensity, // 충격파+ 소형 폭발 증가 (새 게임+, 소형 폭발 밀도 N% 증가)
    BoomerangPlus, // 부메랑+ (새 게임+, 캐릭터 둘레를 나선으로 1.5바퀴 도는 부메랑 N개)
    DronePlus, // 벌목 로봇+ (새 게임+, 화면 끝까지 관통하는 투사체를 쏘는 드론 N기)
    DronePlusShockPulse, // 벌목 로봇+ 감전 파동 (새 게임+, 관통으로 맞은 나무 주변에 감전 파동)
    DronePlusShockPulseRange, // 벌목 로봇+ 감전 파동 범위 (새 게임+, 감전 파동 범위 N% 증가)
    BoomerangPlusOrbitDuration, // 부메랑+ 지속 시간 증가 (새 게임+, 몸에서 나와 다시 몸으로 들어가기까지 시간 N% 증가)
    BoomerangPlusOrbitSpeed, // 부메랑+ 회전 속도 증가 (새 게임+, 회전 속도 N% 증가)
    BoomerangPlusPermanentOrbit, // 부메랑+ 상시 회전 (새 게임+, 처음 한 번 나와 몸으로 들어가지 않고 계속 돈다)
}

public enum AbilityLevelUpRejectReason
{
    None,
    Pass,
    NotEnoughMoney,
    NotEnoughCarrot,
    MaxLevel,
}

public struct SkillAccumulatedValueData
{
    public SkillCommandType type;
    public float amount;
}

public struct SkillAccumulatedValueChangeData
{
    public SkillCommandType type;
    public float currentValueX;
    public float addedValueY;
    public float totalValueZ;
}


public static class NewGamePlusSkillTypes
{
    public static bool ShowsPlus(SkillType type)
    {
        // Keep the range bounded to the NG+ node declarations.
        return type == SkillType.BaseAttackIncrease || type == SkillType.Lumi ||
            ((int)type >= (int)SkillType.ShockWavePlusDamage4 && (int)type <= (int)SkillType.ShockWavePlusExplosionDensity);
    }

    public static SkillType UpgradeLegacyNode(SkillType type)
    {
        switch (type)
        {
            case SkillType.ShockwaveDamage4: return SkillType.ShockWavePlusDamage4;
            case SkillType.BoomerangOverheatBoost: return SkillType.BoomerangPlusOverheatBoost;
            case SkillType.BoomerangDamage4: return SkillType.BoomerangPlusDamage4;
            case SkillType.DroneOverheatBoost: return SkillType.DronePlusOverheatBoost;
            case SkillType.DroneDamage4: return SkillType.DronePlusDamage4;
            case SkillType.Boomerang3: return SkillType.BoomerangPlus3;
            case SkillType.BoomerangAttackSpeed2: return SkillType.BoomerangPlusAttackSpeed2;
            case SkillType.BoomerangCooldownReduction2: return SkillType.BoomerangPlusCooldownReduction2;
            case SkillType.DroneChainAttack2: return SkillType.DronePlusShockPulse2;
            case SkillType.DroneChainAttackRange1: return SkillType.DronePlusShockPulseRange1;
            case SkillType.Drone3: return SkillType.DronePlus3;
            case SkillType.ShockWaveOverheatBoost: return SkillType.ShockWavePlusOverheatBoost;
            case SkillType.BoomerangDamage3: return SkillType.BoomerangPlusDamage3;
            case SkillType.BoomerangRange3: return SkillType.BoomerangPlusRange3;
            case SkillType.DroneAttackRange2: return SkillType.DronePlusDetectionRange2;
            case SkillType.DroneDamage3: return SkillType.DronePlusDamage3;
            case SkillType.DroneAttackSpeed3: return SkillType.DronePlusAttackSpeed3;
            case SkillType.Drone2: return SkillType.DronePlus2;
            case SkillType.DroneDamage2: return SkillType.DronePlusDamage2;
            case SkillType.DroneCritical: return SkillType.DronePlusCritical;
            case SkillType.DroneAttackSpeed2: return SkillType.DronePlusAttackSpeed2;
            case SkillType.DroneChainAttack1: return SkillType.DronePlusShockPulse1;
            case SkillType.ShockwaveDamage3: return SkillType.ShockWavePlusDamage3;
            case SkillType.Boomerang2: return SkillType.BoomerangPlus2;
            case SkillType.Drone1: return SkillType.DronePlus1;
            case SkillType.DroneDamage1: return SkillType.DronePlusDamage1;
            case SkillType.DroneAttackRange1: return SkillType.DronePlusDetectionRange1;
            case SkillType.DroneAttackSpeed1: return SkillType.DronePlusAttackSpeed1;
            case SkillType.BoomerangDamage2: return SkillType.BoomerangPlusDamage2;
            case SkillType.BoomerangCooldownReduction: return SkillType.BoomerangPlusCooldownReduction;
            case SkillType.BoomerangAttackSpeed1: return SkillType.BoomerangPlusAttackSpeed1;
            case SkillType.BoomerangCritical: return SkillType.BoomerangPlusCritical;
            case SkillType.Shockwave1: return SkillType.ShockWavePlus1;
            case SkillType.ShockwaveDamage1: return SkillType.ShockWavePlusDamage1;
            case SkillType.ShockwaveRange1: return SkillType.ShockWavePlusRange1;
            case SkillType.Shockwave2: return SkillType.ShockWavePlus2;
            case SkillType.ShockwaveDamage2: return SkillType.ShockWavePlusDamage2;
            case SkillType.ShockwaveRange2: return SkillType.ShockWavePlusRange2;
            case SkillType.ShockWaveEnforcement: return SkillType.ShockWavePlusEnforcement;
            case SkillType.ShockWaveCritical: return SkillType.ShockWavePlusCritical;
            case SkillType.Shockwave3: return SkillType.ShockWavePlus3;
            case SkillType.Boomerang1: return SkillType.BoomerangPlus1;
            case SkillType.BoomerangDamage1: return SkillType.BoomerangPlusDamage1;
            case SkillType.BoomerangRange1: return SkillType.BoomerangPlusRange1;
            default: return type;
        }
    }
}
