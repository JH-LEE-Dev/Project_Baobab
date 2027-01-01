using System;
using UnityEngine;

public class StatComponent : PComponent, IStatComponent, ICharacterStatCH, ICharacterStatForNPC
{
    public event Action CanHuntEvent;
    // 시간제 이동속도 버프(속도의 원천 · 별길 걸음) 중 하나가 걸릴 때 / 모두 풀릴 때. 헤이스트 VFX를 켜고 끈다.
    // 끝 이벤트의 인자가 참이면 씬 전환 등으로 강제 해제된 것이라 연출 없이 바로 끈다.
    public event Action HasteStartedEvent;
    public event Action<bool> HasteEndedEvent;
    // 속도의 원천이 걸릴 때마다(다시 걸려 시간이 처음부터일 때 포함, 인자는 지속 시간) / 씬 전환 등으로 강제로 풀릴 때.
    // 시간이 다 돼 풀리는 경우는 따로 알리지 않는다(같은 지속 시간을 받은 쪽이 스스로 끝낸다).
    public event Action<float> SourceOfSpeedActivatedEvent;
    public event Action SourceOfSpeedForceEndedEvent;
    // 별길 걸음도 같은 방식(걸릴 때마다 지속 시간 / 강제로 풀릴 때만 알림).
    public event Action<float> StarPathSpeedBoostActivatedEvent;
    public event Action StarPathSpeedBoostForceEndedEvent;
    // 과열 수치 최대치(overheatMaxValue)가 IncreaseOverheatMaxValue로 바뀔 때. 인자는 새 최대치.
    public event Action<float> OverheatMaxValueChangedEvent;
    // 루미(새 게임+) 비율이 바뀌었다(특성을 찍거나 되돌림). 마을에서 곧바로 루미를 켜고 끄는 데 쓴다.
    public event Action LumiDamageRatioChangedEvent;

    [Header("For Debugging")]
    // 에디터에서 플레이를 누르기 전에 캐릭터 소지금을 원하는 값으로 맞춰두기 위한 치트 값이다.
    // bOverrideStartMoney를 켰을 때만 적용되며, UnitSystem이 에디터에서만 반영하므로 빌드에는 영향이 없다.
    [Tooltip("체크하면 게임 시작 시 캐릭터 소지금을 아래 값으로 강제한다. (에디터 전용)")]
    public bool bOverrideStartMoney = false;
    [Tooltip("bOverrideStartMoney가 켜져 있을 때 적용할 소지금. 이어하기로 들어가도 세이브 값 대신 이 값이 들어간다.")]
    public long startMoney = 0;

    [Header("Character Stat")]
    public float pickupRangeMultiplier = 1f;
    private PercentAccumulator pickupRangeAccum;

    [Header("Movement")]
    public float originalSpeed = 1f;
    // 행동 중에는 speedDecreaseWhileAction배로 줄어든다.
    public float speed => (activeActionCount > 0) ? originalSpeed * speedDecreaseWhileAction : originalSpeed;

    private int activeActionCount = 0;

    public void AddActionState()
    {
        activeActionCount++;
    }

    public void RemoveActionState()
    {
        activeActionCount--;
        if (activeActionCount < 0) activeActionCount = 0;
    }
    public float baseSpeed { get; private set; }
    public float speedMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator speedAccum;
    public float sourceOfSpeedAmount = 0f;
    private PercentAccumulator sourceOfSpeedAmountAccum;

    [Header("Stamina")]
    public float maxStamina = 100f;
    public float staminaIncreaseAlpha = 0f;
    public float staminaDecreaseAlpha = 0f;
    public float baseMaxStamina { get; private set; }
    public float maxStaminaBonus { get; private set; } = 0f;
    public float sourceOfStaminaRecoverAmount = 0f;
    private float currentSourceOfSpeedBonus = 0f;
    private Coroutine sourceOfSpeedCoroutine;
    public float staminaRecoverAmount = 0f;

    [Header("General Weapon Settings")]
    public float weaponChangeCoolTime = 0.5f;
    public bool bCanHunting = false;
    public float baseWeaponChangeCoolTime { get; private set; }
    public float switchSpeedMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator switchSpeedAccum;

    [Header("Axe Settings")]
    public float axeDamage = 1f;
    public float speedDecreaseWhileAction = 0.5f;
    private PercentAccumulator speedDecreaseWhileActionAccum;
    public float axeDurability = 30f;
    public float axeDurabilityDecAmount = 1f;
    public float axeAttackCoolTime = 1.2f;
    public float axeAttackRangeMultiplier = 1f;
    private PercentAccumulator axeAttackRangeAccum;
    public float axeDurabilityDecIgnoreChance = 0f;
    public float baseAxeDamage { get; private set; }
    public float axeDamageMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator axeDamageAccum;
    public float baseAxeAttackCoolTime { get; private set; }
    public float axeAttackSpeedMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator axeAttackSpeedAccum;

    [Header("Axe - Shockwave")]
    public float shockWaveChance = 0f;
    public float shockWaveDamage = 1f;
    public float shockWaveSpeed = 2f;
    public float shockWaveDuration = 0.2f;
    public float shockWaveCreateDelay = 0f;
    public float baseShockWaveDamage { get; private set; }
    public float shockWaveDamageMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator shockWaveDamageAccum;
    public float baseShockWaveSpeed { get; private set; }
    public float shockWaveSpeedMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator shockWaveSpeedAccum;
    public bool bShockWaveCritical = false;
    public bool bShockWaveEnforcement = false;
    public bool bShockWaveMastery = false;
    public bool bOverheat = false; // [미사용] 과열은 이제 4스테이지 맵 규칙이라 특성 없이 작동한다. 특성 재구성 때 정리
    public bool bShockWaveOverheatBoost = false; // "과열 충격파" 특성 - 충격파가 과열 수치에 영향을 받는다(과열 0이어도 적용)

    [Header("Dash")]
    // 대시의 기본 저장 횟수·충전 쿨타임은 "원목 보험 증서" 성장 단계가 정한다(Character의 Dash Settings).
    // 여기는 그 위에 특성 등으로 더하는 보너스다.
    public int dashMaxChargesBonus = 0;
    public float dashRechargePerSecondBonus = 0f; // 초당 충전량에 더한다 (쿨타임 4초 = 초당 0.25)

    [Header("Axe - Boomerang")]
    public int boomerangCount = 0; // "부메랑" 스킬 레벨 = 동시에 존재 가능한 부메랑 개수 (0이면 미해금 상태로 발사되지 않음)
    public float boomerangDamage = 1f;
    public float boomerangHitRadius = 0.5f; // "범위"
    public float boomerangMajorAxisRatio = 1f; // "사정거리" (CameraBoundsUtil 타원 장축 비율)
    public float boomerangCooldown = 2.5f; // "쿨타임"
    public float boomerangDamageInterval = 0.3f; // "공격 속도"가 반영되는 판정 주기
    public bool bBoomerangCritical = false;
    public bool bBoomerangOverheatBoost = false; // "과열 부메랑" 특성 - 부메랑이 과열 수치에 영향을 받는다(과열 0이어도 적용)
    public float baseBoomerangDamage { get; private set; }
    public float boomerangDamageMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator boomerangDamageAccum;
    public float baseBoomerangHitRadius { get; private set; }
    public float boomerangRangeMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator boomerangRangeAccum;
    public float baseBoomerangMajorAxisRatio { get; private set; }
    public float boomerangDistanceMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator boomerangDistanceAccum;
    public float baseBoomerangCooldown { get; private set; }
    public float boomerangCooldownReductionAlpha = 0f;
    public float baseBoomerangDamageInterval { get; private set; }
    public float boomerangAttackSpeedMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator boomerangAttackSpeedAccum;

    // ── 기본 공격력 증가 (새 게임+) ──
    // 도끼·충격파·부메랑·드론의 기본 공격력 상수에 곱하는 배율. 특성 수치는 다른 데미지 특성처럼 % 단위로 누적된다
    // (100 = 2배). 각 무기의 데미지 특성 배율과는 곱해진다. 특성이 없으면 1이라 결과가 예전과 같다.
    public float baseAttackMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator baseAttackAccum;

    // ── 루미 (새 게임+) ──
    // 루미 추가 타격 비율. 도끼 평타·회전베기·충격파가 나무에 준 피해의 이 비율만큼 루미가 한 번 더 때린다(20 = 20%). 0이면 루미 없음.
    public float lumiDamageRatio { get; private set; } = 0f;
    private PercentAccumulator lumiDamageRatioAccum;

    // ── 새 게임+ 전용 무기 (SkillCommandType 135~141) ──
    // NG+ 특성 데이터에만 연결되는 명령으로만 바뀐다. 일반 모드에서는 늘 기본값(0/false/1)이라 아무 경로도 열리지 않는다.
    // 쓰는 쪽은 여기에 더해 NewGamePlusMode.IsActive도 확인한다(NGPlusWeapons). 고정 규칙 값은 NGPlusTuning.
    // 충격파+: 공격할 때마다 확정 발동(허공 포함).
    public bool bShockWavePlus { get; private set; } = false;
    // 충격파+ 소형 폭발: 충격파가 지나온 자리에 소형 폭발을 남긴다.
    public bool bShockWavePlusExplosion { get; private set; } = false;
    // 충격파+ 소형 폭발 증가: 폭발 밀도 배율(% 누적, 100 = 2배).
    public float shockWavePlusExplosionDensity { get; private set; } = 1.0f;
    private PercentAccumulator shockWavePlusExplosionDensityAccum;
    // 부메랑+: 캐릭터 둘레를 나선으로 도는 부메랑 개수(0이면 없음).
    public int boomerangPlusCount { get; private set; } = 0;
    // 벌목 로봇+: 관통 투사체를 쏘는 드론 개수(0이면 없음). 일반 드론(droneCount)과 따로 센다.
    public int dronePlusCount { get; private set; } = 0;
    // 벌목 로봇+ 감전 파동과 그 범위 배율(% 누적).
    public bool bDronePlusShockPulse { get; private set; } = false;
    public float dronePlusShockPulseRange { get; private set; } = 1.0f;
    private PercentAccumulator dronePlusShockPulseRangeAccum;
    // 부메랑+ 궤도(SkillCommandType 142~144). 지속 시간·회전 속도는 배율(% 누적, 100 = 2배), 상시 회전은 켜짐 여부.
    // 계산은 NGPlusBoomerangOrbit.
    public float boomerangPlusOrbitDuration { get; private set; } = 1.0f;
    private PercentAccumulator boomerangPlusOrbitDurationAccum;
    public float boomerangPlusOrbitSpeed { get; private set; } = 1.0f;
    private PercentAccumulator boomerangPlusOrbitSpeedAccum;
    public bool bBoomerangPlusPermanentOrbit { get; private set; } = false;
    // 루미 발동 대상 확장(SkillCommandType 146~147). 부메랑+ / 벌목 로봇+(관통·감전 파동)의 타격에도 루미가 발동한다. 판단은 NGPlusLumiTrigger.
    public bool bLumiBoomerangPlus { get; private set; } = false;
    public bool bLumiDronePlus { get; private set; } = false;

    [Header("Axe - Drone")]
    public int droneCount = 0; // "드론" 스킬 레벨 = 던전 입장 시 캐릭터를 따라다니는 드론 개수 (0이면 미해금 상태로 소환되지 않음)
    public float droneDamage = 10f;
    public float droneAttackRange = 3f; // "범위" - 드론이 나무를 탐지/공격하는 반경
    public float droneActiveDuration = 3f; // "지속시간" - 공격 키를 누르면 활성화되는 시간
    public float droneDamageInterval = 1f; // "공격 속도"가 반영되는 판정 주기
    public float baseDroneDamage { get; private set; }
    public float droneDamageMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator droneDamageAccum;
    public float baseDroneAttackRange { get; private set; }
    public float droneRangeMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator droneRangeAccum;
    public float baseDroneActiveDuration { get; private set; }
    public float droneDurationMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator droneDurationAccum;
    public float baseDroneDamageInterval { get; private set; }
    public float droneAttackSpeedMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator droneAttackSpeedAccum;
    public int droneChainCount = 0; // "연쇄공격" - 드론의 공격이 주변 나무로 전이되는 횟수 (0이면 전이 없음)
    public float droneChainRange = 1.5f; // "연쇄공격 범위" - 전이 대상을 찾는 반경
    public float baseDroneChainRange { get; private set; }
    public float droneChainRangeMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator droneChainRangeAccum;
    public bool bDroneOverheatBoost = false; // "과열 드론" 특성 - 드론이 과열 수치에 영향을 받는다(과열 0이어도 적용)
    public bool bDroneCritical = false; // "드론 치명타 적용" 특성 - 드론 레이저(연쇄 포함)가 도끼 치명타 확률·배율을 계승한다

    // [미사용] 지속시간제 과열의 특성 값. 과열이 0~100 스택으로 바뀌면서 효과가 없다. 특성 재구성 때 정리
    [Header("Overheat - 미사용 (옛 지속시간제 특성)")]
    public float overheatConsumptionReductionAlpha = 0f;
    public float heatRecoveryAmount = 0f;
    public bool bOverheatPermanent = false;

    // 불씨·과열 특성. 전부 특성으로만 바뀌고 기본값이면 특성이 없는 본편과 같다.
    // "불씨 획득량 증가" - 불씨 1개로 오르는 과열 수치 배율
    public float overheatGainMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator overheatGainAccum;
    // "과열 효율 증가" - 과열로 오르는 피해·도끼 공격속도(1당 효과)에 곱하는 배율
    public float overheatEfficiencyMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator overheatEfficiencyAccum;
    // "불씨 드랍량 증가" - 벌목으로 떨어지는 불씨 개수 배율
    public float emberDropMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator emberDropAccum;
    public float preheatAmount = 0f; // "예열" - 숲에 들어와 움직일 수 있게 된 순간 오르는 과열 수치(불씨가 나오는 숲에서만)
    public bool bEmberEverywhere = false; // "산불 조심" - 4스테이지가 아닌 숲에서도 불씨가 나온다
    // "열기 내성 강화" - 나무 열기의 피해량·기절 시간 감소율(0~1). 100%를 넘게 쌓여도 1에서 막힌다
    public float treeHeatResistance { get; private set; } = 0f;
    private PercentAccumulator treeHeatResistanceAccum;

    // 과열 수치(4스테이지 불씨)는 OverheatComponent가 들고 있고, 수치 1당 효과는 여기서 조정한다.
    // 공식에 쓰는 과열 수치는 항상 내림한 정수(HUD에 보이는 값)다.
    [Header("Overheat - 과열 수치 1당 효과")]
    public float overheatMaxValue = 100f; // 기본 최대치. 특성이 IncreaseOverheatMaxValue로 N씩 올린다
    public float overheatDamagePerLevel = 0.02f; // 화상을 뺀 모든 공격의 피해 마지막에 곱한다 (1 + 과열 * 값)
    public float overheatAxeAttackSpeedPerLevel = 0.002f; // 도끼 공격속도 마지막에 곱한다 (1 + 과열 * 값)

    [Header("Overheat - 구간 (화상 비율 · 드론 연쇄 공통)")]
    // 과열 수치가 이 값 이상이면 다음 구간. 기본값이면 0~33 / 34~66 / 67~99 / 100의 4구간이다.
    public int[] overheatTierThresholds = { 34, 67, 100 };

    [Header("Overheat - 화상 (과열 충격파 · 부메랑 · 드론 공통)")]
    public float[] overheatBurnRatios = { 0.02f, 0.03f, 0.04f, 0.05f }; // 구간별 틱 피해(실제 들어간 피해 대비)
    public int overheatBurnTickCount = 6; // 틱 횟수
    public float overheatBurnTickInterval = 0.5f; // 틱 간격(초)

    [Header("Overheat - 과열 충격파")]
    public float shockWaveOverheatDurationBase = 1f; // 유지시간 배율 = 기본값 + 과열 * 1당 값 (과열 100이면 1 + 100 * 0.008 = 1.8배)
    public float shockWaveOverheatDurationPerLevel = 0.008f;

    [Header("Overheat - 과열 부메랑")]
    public float boomerangOverheatHitRadiusPerLevel = 0.008f; // 판정 범위 배율 = 1 + 과열 * 값
    public float boomerangOverheatCooldownMul = 0.5f; // 최종 쿨타임 배율

    [Header("Overheat - 과열 드론")]
    public int[] droneOverheatChainBonus = { 1, 2, 3, 4 }; // 구간별 연쇄 횟수 추가(합연산)
    public float droneOverheatChainRangeMul = 3f; // 연쇄 탐색 범위 배율

    [Header("Stamina Recovery")]
    public float recoveryPowerBonus = 0f; // "회복력" - 모든 피로도 회복 효과(전리품 포션, 체력의 원천, 휴식) 증가율(%)

    [Header("Rifle Settings")]
    public float rifleDamage = 10f;
    public float rifleReadyTime = 0;
    public float shotDelay = 1f;
    public int magCap = 2;
    public int ammoCap = 6;
    public float reloadDuration = 3f;
    public float gunPenetrationChance = 0f;
    public float baseRifleDamage { get; private set; }
    public float rifleDamageMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator rifleDamageAccum;
    public float baseShotDelay { get; private set; }
    public float rifleAttackSpeedMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator rifleAttackSpeedAccum;
    public float baseReloadDuration { get; private set; }
    public float reloadSpeedMultiplier { get; private set; } = 1.0f;
    private PercentAccumulator reloadSpeedAccum;

    [Header("Rifle - Ricochet")]
    public int ricochetCnt = 0;
    public float ricochetAngle = 90f;
    public float ricochetDist = 0.5f;
    public float ricochetDamage = 1f;
    private ValueAccumulator ricochetDamageAccum;

    [Header("Attack")]
    public float weakPointDamageMul = 0f;
    private ValueAccumulator weakPointDamageAccum;
    public float helloDamageMul = 0f;
    private ValueAccumulator helloDamageAccum;
    public bool bMultiAttack = false;
    public float finalAttackHealthPercent = 0f;
    public float attackRythmSpeedMul = 0f;
    public bool bWhirlWind = false;

    [Header("Critical")]
    public float criticalChance = 0f;
    private PercentAccumulator criticalChanceAccum;
    public float ciriticalDamageMul = 2f;
    private PercentAccumulator ciriticalDamageMulAccum;

    // 인터페이스 구현 프로퍼티들
    float IStatComponent.speed => speed;
    float IStatComponent.weaponChangeCoolTime => weaponChangeCoolTime;

    float IStatComponent.axeDamage => axeDamage;
    float IStatComponent.axeDurability => axeDurability;
    float IStatComponent.axeDurabilityDecAmount => axeDurabilityDecAmount;
    float IStatComponent.axeAttackCoolTime => axeAttackCoolTime;

    float IStatComponent.rifleDamage => rifleDamage;
    float IStatComponent.rifleReadyTime => rifleReadyTime;
    float IStatComponent.afterShotTime => shotDelay;
    int IStatComponent.magCap => magCap;
    int IStatComponent.ammoCap => ammoCap;
    float IStatComponent.reloadDuration => reloadDuration;

    bool IStatComponent.bCanHunting => bCanHunting;

    // ICharacterStatForNPC 구현 - NPC(럼버잭 등)가 캐릭터와 동일한 셰이크웨이브 스탯을 그대로 참조할 때 사용
    float ICharacterStatForNPC.shockWaveChance => shockWaveChance;
    float ICharacterStatForNPC.shockWaveDamage => shockWaveDamage;
    float ICharacterStatForNPC.shockWaveSpeed => shockWaveSpeed;
    float ICharacterStatForNPC.shockWaveDuration => shockWaveDuration;
    float ICharacterStatForNPC.shockWaveCreateDelay => shockWaveCreateDelay;
    bool ICharacterStatForNPC.bShockWaveMastery => bShockWaveMastery;
    bool ICharacterStatForNPC.bShockWaveCritical => bShockWaveCritical;
    bool ICharacterStatForNPC.bShockWaveEnforcement => bShockWaveEnforcement;
    bool ICharacterStatForNPC.bShockWaveOverheatBoost => bShockWaveOverheatBoost;
    float ICharacterStatForNPC.shockWaveOverheatDurationBase => shockWaveOverheatDurationBase;
    float ICharacterStatForNPC.shockWaveOverheatDurationPerLevel => shockWaveOverheatDurationPerLevel;
    int ICharacterStatForNPC.overheatBurnTickCount => overheatBurnTickCount;
    float ICharacterStatForNPC.overheatBurnTickInterval => overheatBurnTickInterval;
    float ICharacterStatForNPC.criticalChance => criticalChance;
    float ICharacterStatForNPC.ciriticalDamageMul => ciriticalDamageMul;
    float ICharacterStatForNPC.finalAttackHealthPercent => finalAttackHealthPercent;

    public override void Initialize(ComponentCtx _ctx)
    {
        base.Initialize(_ctx);
        // 새 게임+는 무기·과열의 시작 값도 전용 값을 쓴다. 아래에서 기준값을 잡기 전에 넣는다.
        if (NewGamePlusMode.IsActive) NGPlusSharedValues.ApplyWeaponStats(this);
        baseMaxStamina = maxStamina;
        baseSpeed = originalSpeed;
        baseAxeDamage = axeDamage;
        baseAxeAttackCoolTime = axeAttackCoolTime;
        baseRifleDamage = rifleDamage;
        baseShotDelay = shotDelay;
        baseWeaponChangeCoolTime = weaponChangeCoolTime;
        baseReloadDuration = reloadDuration;
        baseShockWaveDamage = shockWaveDamage;
        baseShockWaveSpeed = shockWaveSpeed;
        baseBoomerangDamage = boomerangDamage;
        baseBoomerangHitRadius = boomerangHitRadius;
        baseBoomerangMajorAxisRatio = boomerangMajorAxisRatio;
        baseBoomerangCooldown = boomerangCooldown;
        baseBoomerangDamageInterval = boomerangDamageInterval;
        baseDroneDamage = droneDamage;
        baseDroneAttackRange = droneAttackRange;
        baseDroneActiveDuration = droneActiveDuration;
        baseDroneDamageInterval = droneDamageInterval;
        baseDroneChainRange = droneChainRange;

        // 새 게임+는 무기 기본 공격력을 프리팹 대신 전용 값으로 시작한다. 일반 모드는 위에서 잡은 프리팹 값 그대로다.
        if (NewGamePlusMode.IsActive) SetNGPlusWeaponBaseDamage(NGPlusTuning.AxeBaseDamage, NGPlusTuning.ShockWaveBaseDamage, NGPlusTuning.BoomerangBaseDamage, NGPlusTuning.DroneBaseDamage);
    }

    public void IncreaseAxeDamage(float _amount)
    {
        axeDamageMultiplier = axeDamageAccum.Add(axeDamageMultiplier, _amount);
        axeDamage = baseAxeDamage * baseAttackMultiplier * axeDamageMultiplier;
    }

    public void CanHunting()
    {
        bCanHunting = true;
        CanHuntEvent?.Invoke();
    }

    public void IncreaseSwitchSpeed(float _amount)
    {
        switchSpeedMultiplier = switchSpeedAccum.Add(switchSpeedMultiplier, _amount);
        weaponChangeCoolTime = baseWeaponChangeCoolTime / switchSpeedMultiplier;
    }

    public void IncreaseGunDamage(float _amount)
    {
        rifleDamageMultiplier = rifleDamageAccum.Add(rifleDamageMultiplier, _amount);
        rifleDamage = baseRifleDamage * rifleDamageMultiplier;
    }

    public void StaminaDecreaseAlpha(float _amount)
    {
        staminaDecreaseAlpha += _amount;
    }

    public void StaminaIncreaseAlpha(float _amount)
    {
        staminaIncreaseAlpha += _amount;
    }

    public void IncreaseMaxStamina(float _amount)
    {
        maxStaminaBonus += _amount;
        maxStamina = baseMaxStamina + maxStaminaBonus;
    }

    public void ResetSpeed()
    {
        activeActionCount = 0;
    }

    public void IncreaseAmmoCap(int _amount)
    {
        ammoCap += _amount;
    }

    public void IncreaseMagCap(int _amount)
    {
        magCap += _amount;
    }

    public void IncreaseGunPenetration(float _amount)
    {
        gunPenetrationChance += _amount;
    }

    public void IncreaseRicochetCnt(int _amount)
    {
        ricochetCnt += _amount;
    }

    public void IncreaseSpeedWhileAction(float _amount)
    {
        speedDecreaseWhileAction = speedDecreaseWhileActionAccum.Add(speedDecreaseWhileAction, _amount);
    }

    public void IncreaseShockWaveChance(float _amount)
    {
        shockWaveChance += _amount;
    }

    public void IncreaseShockWaveDamage(float _amount)
    {
        shockWaveDamageMultiplier = shockWaveDamageAccum.Add(shockWaveDamageMultiplier, _amount);
        shockWaveDamage = baseShockWaveDamage * baseAttackMultiplier * shockWaveDamageMultiplier;
    }

    public void IncreaseShockWaveSpeed(float _amount)
    {
        shockWaveSpeedMultiplier = shockWaveSpeedAccum.Add(shockWaveSpeedMultiplier, _amount);
        shockWaveSpeed = baseShockWaveSpeed * shockWaveSpeedMultiplier;
    }

    public void IncreaseAxeRangeMultiplier(float _amount)
    {
        axeAttackRangeMultiplier = axeAttackRangeAccum.Add(axeAttackRangeMultiplier, _amount);
    }

    public void IncreaseAxeDurability(float _amount)
    {
        axeDurability += _amount;
    }

    public void IncreaseAxeDurabilityDecIgnoreChance(float _amount)
    {
        axeDurabilityDecIgnoreChance += _amount;
    }

    public void IncreasePickupRange(float _amount)
    {
        pickupRangeMultiplier = pickupRangeAccum.Add(pickupRangeMultiplier, _amount);
    }

    public void IncreaseRicochetRange(float _amount)
    {
        ricochetAngle += ricochetAngle * (_amount / 100.0f);
        ricochetDist += ricochetDist * (_amount / 100.0f);
    }

    public void IncreaseRicochetDamage(float _amount)
    {
        ricochetDamage = ricochetDamageAccum.Add(ricochetDamage, _amount);
    }

    public void IncreaseReloadSpeed(float _amount)
    {
        reloadSpeedMultiplier = reloadSpeedAccum.Add(reloadSpeedMultiplier, _amount);
        reloadDuration = baseReloadDuration / reloadSpeedMultiplier;
    }

    public void IncreaseRifleAttackSpeed(float _amount)
    {
        rifleAttackSpeedMultiplier = rifleAttackSpeedAccum.Add(rifleAttackSpeedMultiplier, _amount);
        shotDelay = baseShotDelay / rifleAttackSpeedMultiplier;
    }

    public void IncreaseMovementSpeed(float _amount)
    {
        speedMultiplier = speedAccum.Add(speedMultiplier, _amount);
        originalSpeed = baseSpeed * speedMultiplier;
    }

    public void IncreaseAxeAttackSpeed(float _amount)
    {
        axeAttackSpeedMultiplier = axeAttackSpeedAccum.Add(axeAttackSpeedMultiplier, _amount);
        RecalculateAxeAttackCoolTime();
    }

    /// <summary>
    /// 과열 수치로 오르는 도끼 공격속도 배율. 특성 배율(axeAttackSpeedMultiplier)과 따로 들고 있다가 마지막에 곱한다.
    /// OverheatComponent만 넣는다. 과열이 0이면 1이라 다른 스테이지는 값이 그대로다.
    /// </summary>
    public float overheatAxeAttackSpeedMultiplier { get; private set; } = 1.0f;

    public void SetOverheatAxeAttackSpeedMultiplier(float _multiplier)
    {
        overheatAxeAttackSpeedMultiplier = _multiplier;
        RecalculateAxeAttackCoolTime();
    }

    private void RecalculateAxeAttackCoolTime()
    {
        axeAttackCoolTime = baseAxeAttackCoolTime / (axeAttackSpeedMultiplier * overheatAxeAttackSpeedMultiplier);
    }

    /// <summary>과열 수치(내림한 정수)가 속한 구간. 기본값이면 0~33 = 0, 34~66 = 1, 67~99 = 2, 100 = 3.</summary>
    public int GetOverheatTier(int _overheatLevel)
    {
        int tier = 0;
        if (overheatTierThresholds == null) return tier;

        for (int i = 0; i < overheatTierThresholds.Length; i++)
        {
            if (_overheatLevel >= overheatTierThresholds[i]) tier++;
        }
        return tier;
    }

    /// <summary>화상 틱 피해 비율(실제 들어간 피해 대비). 과열 충격파·부메랑·드론이 같이 쓴다.</summary>
    public float GetOverheatBurnRatio(int _overheatLevel)
    {
        return GetTierValue(overheatBurnRatios, GetOverheatTier(_overheatLevel));
    }

    /// <summary>과열 드론의 연쇄 횟수 추가분.</summary>
    public int GetDroneOverheatChainBonus(int _overheatLevel)
    {
        if (droneOverheatChainBonus == null || droneOverheatChainBonus.Length == 0) return 0;
        return droneOverheatChainBonus[Mathf.Clamp(GetOverheatTier(_overheatLevel), 0, droneOverheatChainBonus.Length - 1)];
    }

    private static float GetTierValue(float[] _values, int _tier)
    {
        if (_values == null || _values.Length == 0) return 0f;
        return _values[Mathf.Clamp(_tier, 0, _values.Length - 1)];
    }

    public void IncreaseWeakPointDamageMul(float _amount)
    {
        weakPointDamageMul = weakPointDamageAccum.Add(weakPointDamageMul, _amount);
    }

    public void IncreaseHelloDamage(float _amount)
    {
        helloDamageMul = helloDamageAccum.Add(helloDamageMul, _amount);
    }

    public void SetMultiAttack(bool _boolean)
    {
        bMultiAttack = _boolean;
    }

    public void SetFinalAttackHealthPercent(float _percent)
    {
        finalAttackHealthPercent = (_percent / 100.0f);
    }

    public void SetAttackRythmSpeedAmount(float _percent)
    {
        attackRythmSpeedMul = _percent;
    }

    public void ActivateWhirlWind(bool _boolean)
    {
        bWhirlWind = _boolean;
    }

    public void IncreaseCriticalChance(float _amount)
    {
        criticalChance = criticalChanceAccum.Add(criticalChance, _amount);
    }

    public void IncreaseCriticalDamage(float _amount)
    {
        ciriticalDamageMul = ciriticalDamageMulAccum.Add(ciriticalDamageMul, _amount);
    }

    public void ActivateShockWaveCritical(bool _boolean)
    {
        bShockWaveCritical = _boolean;
    }

    public void ActivateShockWaveEnforcement(bool _boolean)
    {
        bShockWaveEnforcement = _boolean;
    }

    public void ShockWaveMastery(bool _boolean)
    {
        bShockWaveMastery = _boolean;
    }

    public void ActivateOverheat(bool _boolean)
    {
        bOverheat = _boolean;
    }

    public void ActivateShockWaveOverheatBoost(bool _boolean)
    {
        bShockWaveOverheatBoost = _boolean;
    }

    public void IncreaseOverheatEfficiency(float _amount)
    {
        overheatEfficiencyMultiplier = overheatEfficiencyAccum.Add(overheatEfficiencyMultiplier, _amount);
    }

    public void IncreaseOverheatConsumptionReduction(float _amount)
    {
        overheatConsumptionReductionAlpha += _amount;
    }

    public void IncreaseOverheatGainBonus(float _amount)
    {
        overheatGainMultiplier = overheatGainAccum.Add(overheatGainMultiplier, _amount);
    }

    public void IncreaseEmberDrop(float _amount)
    {
        emberDropMultiplier = emberDropAccum.Add(emberDropMultiplier, _amount);
    }

    public void IncreasePreheat(float _amount)
    {
        preheatAmount += _amount;
    }

    public void ActivateEmberEverywhere(bool _boolean)
    {
        bEmberEverywhere = _boolean;
    }

    public void IncreaseTreeHeatResistance(float _amount)
    {
        treeHeatResistance = treeHeatResistanceAccum.Add(treeHeatResistance, _amount);
    }

    /// <summary>나무 열기의 피해량·넉백 거리·기절 시간에 곱하는 배율("열기 내성 강화"가 없으면 1). 무적 시간에는 곱하지 않는다.</summary>
    public float TreeHeatMultiplier => 1f - Mathf.Clamp01(treeHeatResistance);

    public void IncreaseHeatRecoveryAmount(float _amount)
    {
        heatRecoveryAmount += _amount;
    }

    public void ActivateOverheatPermanent(bool _boolean)
    {
        bOverheatPermanent = _boolean;
    }

    /// <summary>
    /// 과열 수치 최대치를 _amount만큼 올린다(특성 Execute는 +N, Undo는 -N). 0 밑으로는 내려가지 않는다.
    /// 값이 바뀌면 OverheatMaxValueChangedEvent로 알려 OverheatComponent가 넘친 수치를 잘라내고 HUD가 바를 다시 그린다.
    /// </summary>
    public void IncreaseOverheatMaxValue(float _amount)
    {
        float _newValue = Mathf.Max(0f, overheatMaxValue + _amount);

        if (Mathf.Approximately(_newValue, overheatMaxValue))
            return;

        overheatMaxValue = _newValue;
        OverheatMaxValueChangedEvent?.Invoke(overheatMaxValue);
    }

    public void IncreaseRecoveryPower(float _amount)
    {
        recoveryPowerBonus += _amount;
    }

    public void IncreaseSourceOfStaminaRecoverAmount(float _amount)
    {
        sourceOfStaminaRecoverAmount += _amount;
    }

    public void IncreaseSourceOfSpeedAmount(float _amount)
    {
        sourceOfSpeedAmount = sourceOfSpeedAmountAccum.Add(sourceOfSpeedAmount, _amount);
    }

    private float sourceOfSpeedTimer = 0f;
    private const float SourceOfSpeedDuration = 3f;

    public void ActivateSourceOfSpeed()
    {
        if (sourceOfSpeedAmount <= 0) return;

        sourceOfSpeedTimer = SourceOfSpeedDuration;

        if (sourceOfSpeedCoroutine == null)
        {
            sourceOfSpeedCoroutine = StartCoroutine(SourceOfSpeedRoutine());
            HasteStartedEvent?.Invoke();
        }

        SourceOfSpeedActivatedEvent?.Invoke(SourceOfSpeedDuration);
    }

    private System.Collections.IEnumerator SourceOfSpeedRoutine()
    {
        currentSourceOfSpeedBonus = sourceOfSpeedAmount;
        IncreaseMovementSpeed(currentSourceOfSpeedBonus * 100.0f);

        while (sourceOfSpeedTimer > 0f)
        {
            sourceOfSpeedTimer -= Time.deltaTime;
            yield return null;
        }

        IncreaseMovementSpeed(-currentSourceOfSpeedBonus * 100.0f);
        currentSourceOfSpeedBonus = 0f;
        sourceOfSpeedCoroutine = null;

        if (starPathSpeedCoroutine == null) HasteEndedEvent?.Invoke(false);
    }

    public void Reset()
    {
        bool bHasteActive = sourceOfSpeedCoroutine != null || starPathSpeedCoroutine != null;
        bool bSourceOfSpeedForceEnded = false;
        bool bStarPathSpeedForceEnded = false;

        if (sourceOfSpeedCoroutine != null)
        {
            StopCoroutine(sourceOfSpeedCoroutine);
            IncreaseMovementSpeed(-currentSourceOfSpeedBonus * 100.0f);
            currentSourceOfSpeedBonus = 0f;
            sourceOfSpeedCoroutine = null;
            bSourceOfSpeedForceEnded = true;
        }

        if (starPathSpeedCoroutine != null)
        {
            StopCoroutine(starPathSpeedCoroutine);
            IncreaseMovementSpeed(-currentStarPathSpeedBonus * 100.0f);
            currentStarPathSpeedBonus = 0f;
            starPathSpeedCoroutine = null;
            bStarPathSpeedForceEnded = true;
        }

        if (bHasteActive) HasteEndedEvent?.Invoke(true);
        if (bSourceOfSpeedForceEnded) SourceOfSpeedForceEndedEvent?.Invoke();
        if (bStarPathSpeedForceEnded) StarPathSpeedBoostForceEndedEvent?.Invoke();
    }

    // 별길 걸음 - 별 표식 나무 벌목 시 일정 시간 이동속도 증가 (SourceOfSpeed와 별개의 타이머로 관리)
    public float starPathSpeedBoostAmount = 0f;
    private PercentAccumulator starPathSpeedBoostAmountAccum;
    private float starPathSpeedTimer = 0f;
    private float currentStarPathSpeedBonus = 0f;
    private Coroutine starPathSpeedCoroutine;
    private const float StarPathSpeedDuration = 5f;

    public void IncreaseStarPathSpeedBoost(float _amount)
    {
        starPathSpeedBoostAmount = starPathSpeedBoostAmountAccum.Add(starPathSpeedBoostAmount, _amount);
    }

    public void ActivateStarPathSpeedBoost()
    {
        if (starPathSpeedBoostAmount <= 0f) return;

        starPathSpeedTimer = StarPathSpeedDuration;

        if (starPathSpeedCoroutine == null)
        {
            starPathSpeedCoroutine = StartCoroutine(StarPathSpeedRoutine());
            HasteStartedEvent?.Invoke();
        }

        StarPathSpeedBoostActivatedEvent?.Invoke(StarPathSpeedDuration);
    }

    private System.Collections.IEnumerator StarPathSpeedRoutine()
    {
        // 버프가 지속되는 동안 스킬 레벨업으로 amount가 바뀌어도 더한 만큼만 정확히 되돌리도록 스냅샷을 사용한다.
        currentStarPathSpeedBonus = starPathSpeedBoostAmount;
        IncreaseMovementSpeed(currentStarPathSpeedBonus * 100.0f);

        while (starPathSpeedTimer > 0f)
        {
            starPathSpeedTimer -= Time.deltaTime;
            yield return null;
        }

        IncreaseMovementSpeed(-currentStarPathSpeedBonus * 100.0f);
        currentStarPathSpeedBonus = 0f;
        starPathSpeedCoroutine = null;

        if (sourceOfSpeedCoroutine == null) HasteEndedEvent?.Invoke(false);
    }

    public void IncreaseStaminaRecoverAmount(float _amount)
    {
        staminaRecoverAmount = _amount;
    }

    public void IncreaseBoomerangCount(int _amount)
    {
        boomerangCount += _amount;
    }

    public void IncreaseDashMaxCharges(int _amount)
    {
        dashMaxChargesBonus += _amount;
    }

    public void IncreaseDashRechargePerSecond(float _amount)
    {
        dashRechargePerSecondBonus += _amount;
    }

    public void IncreaseBoomerangDamage(float _amount)
    {
        boomerangDamageMultiplier = boomerangDamageAccum.Add(boomerangDamageMultiplier, _amount);
        boomerangDamage = baseBoomerangDamage * baseAttackMultiplier * boomerangDamageMultiplier;
    }

    public void IncreaseBoomerangRange(float _amount)
    {
        boomerangRangeMultiplier = boomerangRangeAccum.Add(boomerangRangeMultiplier, _amount);
        boomerangHitRadius = baseBoomerangHitRadius * boomerangRangeMultiplier;
    }

    public void IncreaseBoomerangDistance(float _amount)
    {
        boomerangDistanceMultiplier = boomerangDistanceAccum.Add(boomerangDistanceMultiplier, _amount);
        boomerangMajorAxisRatio = baseBoomerangMajorAxisRatio * boomerangDistanceMultiplier;
    }

    public void IncreaseBoomerangCooldownReduction(float _amount)
    {
        boomerangCooldownReductionAlpha += _amount;
        boomerangCooldown = baseBoomerangCooldown * Mathf.Max(0f, 1f - (boomerangCooldownReductionAlpha / 100.0f));
    }

    public void IncreaseBoomerangAttackSpeed(float _amount)
    {
        boomerangAttackSpeedMultiplier = boomerangAttackSpeedAccum.Add(boomerangAttackSpeedMultiplier, _amount);
        boomerangDamageInterval = baseBoomerangDamageInterval / boomerangAttackSpeedMultiplier;
    }

    public void ActivateBoomerangCritical(bool _boolean)
    {
        bBoomerangCritical = _boolean;
    }

    public void ActivateBoomerangOverheatBoost(bool _boolean)
    {
        bBoomerangOverheatBoost = _boolean;
    }

    public void IncreaseDroneCount(int _amount)
    {
        droneCount += _amount;
    }

    public void IncreaseDroneDamage(float _amount)
    {
        droneDamageMultiplier = droneDamageAccum.Add(droneDamageMultiplier, _amount);
        droneDamage = baseDroneDamage * baseAttackMultiplier * droneDamageMultiplier;
    }

    /// <summary>
    /// 기본 공격력 증가(새 게임+). 도끼·충격파·부메랑·드론의 기본 공격력 상수를 함께 키운다(% 누적, 100 = 2배).
    /// 각 무기의 데미지 특성 배율은 그대로 두고 그 위에 곱한다.
    /// </summary>
    public void IncreaseBaseAttack(float _amount)
    {
        baseAttackMultiplier = baseAttackAccum.Add(baseAttackMultiplier, _amount);
        axeDamage = baseAxeDamage * baseAttackMultiplier * axeDamageMultiplier;
        shockWaveDamage = baseShockWaveDamage * baseAttackMultiplier * shockWaveDamageMultiplier;
        boomerangDamage = baseBoomerangDamage * baseAttackMultiplier * boomerangDamageMultiplier;
        droneDamage = baseDroneDamage * baseAttackMultiplier * droneDamageMultiplier;
    }

    /// <summary>루미(새 게임+). 루미 추가 타격 비율을 % 단위로 누적한다(20 = 나무에 준 피해의 20%).</summary>
    public void IncreaseLumiDamageRatio(float _amount)
    {
        lumiDamageRatio = lumiDamageRatioAccum.Add(lumiDamageRatio, _amount);
        LumiDamageRatioChangedEvent?.Invoke();
    }

    // ── 새 게임+ 전용 무기 ──
    // 무기 기본 공격력을 새 게임+ 값으로 바꾼다. 특성이 적용되기 전인 Initialize 끝에서 한 번만 부른다.
    private void SetNGPlusWeaponBaseDamage(float _axe, float _shockWave, float _boomerang, float _drone)
    {
        baseAxeDamage = axeDamage = _axe;
        baseShockWaveDamage = shockWaveDamage = _shockWave;
        baseBoomerangDamage = boomerangDamage = _boomerang;
        baseDroneDamage = droneDamage = _drone;
    }

    public void ActivateShockWavePlus(bool _boolean) { bShockWavePlus = _boolean; }
    public void ActivateShockWavePlusExplosion(bool _boolean) { bShockWavePlusExplosion = _boolean; }

    public void IncreaseShockWavePlusExplosionDensity(float _amount)
    {
        shockWavePlusExplosionDensity = shockWavePlusExplosionDensityAccum.Add(shockWavePlusExplosionDensity, _amount);
    }

    public void IncreaseBoomerangPlusCount(int _amount) { boomerangPlusCount = Mathf.Max(0, boomerangPlusCount + _amount); }
    public void IncreaseDronePlusCount(int _amount) { dronePlusCount = Mathf.Max(0, dronePlusCount + _amount); }
    public void ActivateDronePlusShockPulse(bool _boolean) { bDronePlusShockPulse = _boolean; }

    public void IncreaseDronePlusShockPulseRange(float _amount)
    {
        dronePlusShockPulseRange = dronePlusShockPulseRangeAccum.Add(dronePlusShockPulseRange, _amount);
    }

    public void IncreaseBoomerangPlusOrbitDuration(float _amount)
    {
        boomerangPlusOrbitDuration = boomerangPlusOrbitDurationAccum.Add(boomerangPlusOrbitDuration, _amount);
    }

    public void IncreaseBoomerangPlusOrbitSpeed(float _amount)
    {
        boomerangPlusOrbitSpeed = boomerangPlusOrbitSpeedAccum.Add(boomerangPlusOrbitSpeed, _amount);
    }

    public void ActivateBoomerangPlusPermanentOrbit(bool _boolean) { bBoomerangPlusPermanentOrbit = _boolean; }
    public void ActivateLumiBoomerangPlus(bool _boolean) { bLumiBoomerangPlus = _boolean; }
    public void ActivateLumiDronePlus(bool _boolean) { bLumiDronePlus = _boolean; }

    public void IncreaseDroneRange(float _amount)
    {
        droneRangeMultiplier = droneRangeAccum.Add(droneRangeMultiplier, _amount);
        droneAttackRange = baseDroneAttackRange * droneRangeMultiplier;
    }

    public void IncreaseDroneDuration(float _amount)
    {
        droneDurationMultiplier = droneDurationAccum.Add(droneDurationMultiplier, _amount);
        droneActiveDuration = baseDroneActiveDuration * droneDurationMultiplier;
    }

    public void IncreaseDroneAttackSpeed(float _amount)
    {
        droneAttackSpeedMultiplier = droneAttackSpeedAccum.Add(droneAttackSpeedMultiplier, _amount);
        droneDamageInterval = baseDroneDamageInterval / droneAttackSpeedMultiplier;
    }

    public void IncreaseDroneChainCount(int _amount)
    {
        droneChainCount += _amount;
    }

    public void IncreaseDroneChainRange(float _amount)
    {
        droneChainRangeMultiplier = droneChainRangeAccum.Add(droneChainRangeMultiplier, _amount);
        droneChainRange = baseDroneChainRange * droneChainRangeMultiplier;
    }

    public void ActivateDroneOverheatBoost(bool _boolean)
    {
        bDroneOverheatBoost = _boolean;
    }

    public void ActivateDroneCritical(bool _boolean)
    {
        bDroneCritical = _boolean;
    }
}
