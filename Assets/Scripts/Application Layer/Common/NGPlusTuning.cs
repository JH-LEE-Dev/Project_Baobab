using UnityEngine;

/// <summary>
/// 새 게임+ 전용 고정 수치(무기·과열·전리품·스테이지 기믹). 새 게임+의 공격 관련 수치는 여기만 고치면 되고 본편에는 영향이 없다.
/// 특성으로 바뀌지 않는 시작 값·규칙 값만 모아 둔다(특성으로 바뀌는 값은 StatComponent). 일반 모드는 이 값을 읽지 않는다.
/// "본편에서 복사"라고 적힌 값은 2026-12-24에 본편 값을 그대로 옮긴 것이다. 그 뒤로 본편 값을 고쳐도 따라오지 않는다.
/// 프리팹에 직렬화하지 않아 정식 스탯 기준값(GameStatBuildGuard)과 무관하다.
/// </summary>
public static class NGPlusTuning
{
    // ── 무기 기본 공격력 (특성을 하나도 찍지 않았을 때의 피해) ──
    // 본편은 Character 프리팹 값을 쓰고 새 게임+는 이 값을 쓴다. 넣는 곳은 StatComponent.Initialize 끝이다.
    // 최종 피해 = 이 값 x 기본 공격력 증가 배율 x 무기별 데미지 특성 배율.
    public const float AxeBaseDamage = 1f;
    public const float ShockWaveBaseDamage = 2f; // 충격파+와 소형 폭발
    public const float BoomerangBaseDamage = 30f; // 부메랑+
    public const float DroneBaseDamage = 100f; // 벌목 로봇+의 관통과 감전 파동

    // ── 무기 공통 시작 값 (본편에서 복사 - Character 프리팹의 StatComponent) ──
    // 특성은 이 값 위에 쌓인다. 넣는 곳은 NGPlusSharedValues.ApplyWeaponStats이다.
    public const float AxeCoolTime = 0.6f; // 도끼 공격 간격(초)
    public const float AxeRangeMultiplier = 1f;
    public const float AxeDurability = 32f;
    public const float AxeDurabilityDecAmount = 1f; // 한 번 휘둘러 맞힐 때 닳는 내구도
    public const float CriticalChance = 0f; // 치명타 확률(0~1, 0.1 = 10%)
    public const float CriticalDamageMul = 2f; // 치명타 피해 배율
    public const float ShockWaveSpeed = 3f;
    public const float ShockWaveDuration = 0.25f;
    public const float ShockWaveCreateDelay = 0f;
    public const float BoomerangHitRadius = 0.5f;
    public const float BoomerangCooldown = 5f; // 부메랑+가 모두 돌아온 뒤 다시 나오기까지(초)
    public const float DroneAttackRange = 3f;
    public const float DroneActiveDuration = 3f;
    public const float DroneDamageInterval = 2f; // 벌목 로봇+ 기본 공격 간격(초)

    // ── 도끼 평타 판정 (본편에서 복사 - Character 프리팹의 AttackComponent) ──
    public const float AxeEllipseRadius = 1.25f; // 타원 판정 반지름
    public const float AxeHalfAngle = 55f; // 부채꼴 반각(도). 바닥 표시기의 각도는 재질 값이라 따라 바뀌지 않는다
    public const float AxeHitRadiusLeniency = 1.1f; // 표시선보다 넉넉하게 보는 반지름 배율
    public const float AxeHitAngleLeniency = 8f; // 표시선보다 넉넉하게 보는 각도(도)

    // ── 도끼 특성의 조건 (본편에서 복사 - AxeComponent · AttackComponent) ──
    public const int AttackRhythmMaxStack = 10; // "벌목 리듬" 최대 중첩
    public const float AttackRhythmHoldSeconds = 3f; // "벌목 리듬"이 풀리기까지(초)
    public const float WeakPointHealthRatio = 0.5f; // "약점 타격"이 붙는 체력 비율(이하)

    // ── 회전 베기 (본편에서 복사 - AttackComponent) ──
    public const int WhirlwindSwingInterval = 3; // 몇 번째 스윙마다 나가는지
    public const float WhirlwindRangeMultiplier = 2f;
    public const float WhirlwindDamageMultiplier = 1.5f;

    // ── 과열 (본편에서 복사 - Character 프리팹의 StatComponent) ──
    public const float OverheatMaxValue = 100f;
    public const float OverheatDamagePerLevel = 0.02f; // 피해 배율 = 1 + 과열 x 값
    public const float OverheatAxeAttackSpeedPerLevel = 0.002f; // 도끼 공격속도 배율 = 1 + 과열 x 값
    // 화상 구간이 바뀌는 과열 수치와 구간별 틱 피해(실제 들어간 피해 대비). 부를 때마다 새 배열을 준다.
    public static int[] CreateOverheatTierThresholds() => new int[] { 34, 67, 100 };
    public static float[] CreateOverheatBurnRatios() => new float[] { 0.02f, 0.03f, 0.04f, 0.05f };
    public const int OverheatBurnTickCount = 6;
    public const float OverheatBurnTickInterval = 0.5f;
    // 과열 충격파: 유지시간 배율 = 기본값 + 과열 x 1당 값
    public const float ShockWaveOverheatDurationBase = 1f;
    public const float ShockWaveOverheatDurationPerLevel = 0.008f;
    // 과열 부메랑: 판정 범위 배율 = 1 + 과열 x 값, 쿨타임 배율
    public const float BoomerangOverheatHitRadiusPerLevel = 0.008f;
    public const float BoomerangOverheatCooldownMul = 0.5f;

    // ── 충격파+ 소형 폭발 ──
    // 충격파가 지나온 자리(등각 공간 부채꼴)에 타일 칸당 이만큼 폭발을 남긴다. 범위가 커지면 면적만큼 개수도 늘어 밀도는 그대로다.
    public const float ExplosionsPerTile = 0.5f;
    // 타일 한 칸의 등각 공간 넓이(월드 1 x 0.5 마름모 → 등각 공간 대각선 1·1 마름모).
    public const float TileIsoArea = 0.5f;
    // 폭발 판정 반지름(등각 거리). 타일 꼭짓점에서 터지면 둘러싼 네 칸(거리 0.5)이 모두 들어오고, 칸 한가운데면 그 칸 하나만 들어온다.
    public const float ExplosionIsoRadius = 0.6f;
    public const int ExplosionMaxTrees = 4;
    // 충격파 앞머리가 지나간 뒤 폭발이 터지기까지의 지연(초). 앞머리 뒤로 폭발이 차례로 남는 모습을 만든다.
    public const float ExplosionDelayMin = 0.15f;
    public const float ExplosionDelayMax = 0.25f;
    public const float ExplosionScaleMin = 0.9f;
    public const float ExplosionScaleMax = 1.1f;
    // 폭발 소리(전용 소형 폭발음 ShockWaveSmallExplosion_00/01을 조금 작게. DB 기본 음량은 예전 포자 폭발음과 같은 0.13).
    public const float ExplosionSoundVolume = 0.55f;

    // ── 부메랑+ (궤도) ──
    // 캐릭터 둘레의 궤도 위에서 커지며 나타나 돌다가, 궤도 위에서 작아지며 사라진다(합계 바퀴 수).
    public const float BoomerangOrbitRadius = 2f; // 가로 반지름(세로는 등각 0.5배). 임시 값
    public const float BoomerangOrbitTurns = 1.5f;
    public const float BoomerangOrbitSecondsPerTurn = 3f;
    // 크기가 0에서 다 커지기까지, 다시 0으로 작아지기까지의 시간(초). 지속 시간 안에 들어간다. 그림만 바뀌고 판정 범위는 그대로다.
    public const float BoomerangOrbitAppearTime = 0.4f;
    public const float BoomerangOrbitVanishTime = 0.4f;
    // 텔레포트하면 부메랑은 있던 자리에 남았다가 궤도로 날아온다. 그때 따라잡는 데 드는 시간(SmoothDamp 기준, 실제로는 약 3배에 거의 다 온다).
    public const float BoomerangOrbitCatchUpTime = 0.2f;

    // ── 벌목 로봇+ (관통 투사체 · 감전 파동) ──
    public const float RobotBoltSpeed = 48f; // 투사체 속도(월드/초) - 화면 끝까지 0.3초 안팎
    public const float RobotBoltHalfWidth = 0.32f; // 투사체 판정 반폭(나무 줄기·잎 선분까지 거리)
    public const float RobotBoltEdgePadding = 0.25f; // 화면 끝까지 거리에서 뺄 여유
    public const float RobotPulseIsoRadius = 1.1f; // 감전 파동 기본 반지름(등각 거리)
    public const float RobotPulseOverheatPerLevel = 0.01f; // 과열: 파동 범위 x (1 + 과열 x 값)

    // ── 텔레포트 (바람개비 전리품 - 숲과 마을에서 대시를 대신한다) ──
    // 거리는 대시와 같은 칸 기준(그리드 축 한 칸).
    // 저장 횟수와 1회 충전 시간(초)은 본편 대시에서 복사했다. 충전 시간·횟수를 바꾸면 전리품 문구(desc_lostandfoundbox_ngplus_t1~3)와
    // 성장 줄(LootGrowthVisualData의 dash_cooldown 수치)도 새 게임+ 몫을 따로 맞춰야 한다.
    public static int TeleportMaxCharges(int _tier) => (3 == _tier) ? 2 : 1;
    public static float TeleportRechargeSeconds(int _tier) => (3 == _tier) ? 2.5f : (2 == _tier) ? 3f : 4f;
    public const float TeleportTilesTier1 = 3f;
    public const float TeleportTilesTier2 = 4f;
    public const float TeleportTilesTier3 = 5f;
    // 도착점이 막혔을 때 장애물 너머로 더 밀어 주는 최대 거리(칸)
    public const float TeleportOverreachTiles = 2f;
    // 너머에도 자리가 없어 물러날 때 이보다 가까우면 발동하지 않는다(칸)
    public const float TeleportMinTiles = 1f;
    public const float TeleportSearchStepTiles = 0.05f;
    // 몸이 꽃잎으로 흩어져 보이지 않는 시간(초)
    public const float TeleportHideDuration = 0.12f;
    // 텔레포트하면 드론은 있던 자리에서 날아온다. 따라잡는 데 드는 시간(SmoothDamp 기준, 약 3배에 거의 다 온다)과 드론마다 늦게 출발하는 최대 시간.
    public const float DroneTeleportCatchUpTime = 0.2f;
    public const float DroneTeleportStaggerMax = 0.1f;

    // ── 몽글 씨앗+/꽃+/나무+ (2스테이지 전리품 - 벌목하면 확률로 폭발하고 몽글포자 장판이 깔린다) ──
    // 벌목할 때 발동 확률(본편 포자 대폭발에서 복사). 성장 시점은 아래 "전리품 획득·성장"에 있다.
    public static float SporeBurstChance(int _tier) => (3 == _tier) ? 0.1f : (2 == _tier) ? 0.075f : 0.05f;
    // 범위는 등각 타원의 가로 반지름(칸 가로폭 단위). 폭발은 본편 포자 대폭발과 같고 장판은 그 1.5배다.
    public const float SporeBurstRange = 2.5f;
    public const float SporeFieldRange = SporeBurstRange * 1.5f;
    // 장판이 피해를 주는 간격(초)
    public const float SporeFieldTickPeriod = 0.5f;

    public static float SporeBurstDamage(int _tier) => (3 == _tier) ? 5000f : (2 == _tier) ? 500f : 50f;
    public static float SporeFieldTickDamage(int _tier) => (3 == _tier) ? 2000f : (2 == _tier) ? 250f : 40f;
    public static float SporeFieldDuration(int _tier) => (3 == _tier) ? 8f : (2 == _tier) ? 6f : 4f;
    public static float SporeDamageAmplify(int _tier) => (3 == _tier) ? 0.5f : (2 == _tier) ? 0.3f : 0.2f;

    // ── 별비 씨앗+/꽃+/나무+ (3스테이지 전리품 - 벌목해 충전하면 블랙홀이 체력이 적은 나무를 빨아들인다) ──
    // 발동에 필요한 게이지(본편 유성우에서 복사). 성장 시점은 아래 "전리품 획득·성장"에 있다.
    public const int BlackHoleGaugeMax = 100;
    // 벌목 한 번의 충전량(둘 다 포함)
    public const int BlackHoleChargeMin = 3;
    public const int BlackHoleChargeMax = 5;
    // 자리 고르기: 이 반지름(등각 거리) 안의 나무 수로 밀집을 재고, 가장 빽빽한 곳의 이 비율 이상이면 밀집했다고 본다.
    public const float BlackHoleDenseRadius = 3f;
    public const float BlackHoleDenseRatio = 0.7f;

    // 이 체력 비율 이하인 나무를 삼킨다
    public static float BlackHoleExecuteRatio(int _tier) => (3 == _tier) ? 0.5f : (2 == _tier) ? 0.3f : 0.2f;
    // 떠 있는 시간(초). 처음 1.5초 동안 자라는 것까지 포함한다.
    public static float BlackHoleDuration(int _tier) => (3 == _tier) ? 10f : (2 == _tier) ? 9f : 8f;

    /// <summary>블랙홀 유지음이 목표 음량에 도달하는 시간(초).</summary>
    public const float BlackHoleLoopFadeIn = 0.85f;
    // 범위 타원의 가로 반지름(월드, 1 = 32px → 128 / 160 / 224px)
    public static float BlackHoleRadius(int _tier) => (3 == _tier) ? 7f : (2 == _tier) ? 5f : 4f;
    // 블랙홀에 직접 닿은 것으로 보는 반지름(등각 거리). 닿은 나무는 체력과 상관없이 바로 삼킨다.
    // 다 자란 블랙홀의 빛 고리 끝까지다(화면에서 잰 고리의 가로 반지름). 자라는 동안에는 보이는 크기에 맞춰 함께 커진다.
    public static float BlackHoleTouchRadius(int _tier) => (3 == _tier) ? 2.1f : (2 == _tier) ? 1.7f : 1.4f;

    // ── 용암 씨앗+/나무+ (4스테이지 전리품 - 운석, 꽃 단계 없음) ──
    // 게이지·불씨 충전량·쿨타임·획득·성장은 아래 도끼군무 때의 값(AxeDanceGauge…, AxeDanceUltimateCooldown, AxeDanceDrop…)을 그대로 쓴다.
    // 피해 범위: 떨어진 칸에서 가로세로로 몇 칸까지 맞는지(1 = 3x3칸, 2 = 5x5칸)와 피해(최대 체력 비율)
    public static int MeteorTileReach(int _tier) => (3 == _tier) ? 2 : 1;
    public static float MeteorDamageRatio(int _tier) => (3 == _tier) ? 1f : 0.5f;
    // 보이는 폭발의 크기(등각 반지름). 그림에만 쓴다
    public static float MeteorBlastRadius(int _tier) => (3 == _tier) ? 5f : 3.5f;
    // 보이는 바위의 반지름(월드)
    public static float MeteorRockRadius(int _tier) => (3 == _tier) ? 1.45f : 1.05f;
    // 지진은 연출뿐이고 피해가 없다. 씨앗+가 퍼지는 거리(등각 반지름). 나무+는 기준 화면 전체로 퍼진다
    public const float MeteorQuakeRadius = 8f;
    // 지진이 터지는 순간의 화면 섬광 세기 배율(폭발 자체가 번쩍이므로 본편 지진 0.5 / 0.35보다 약하게)
    public static float MeteorQuakeFlash(int _tier) => (3 == _tier) ? 0.4f : 0.3f;
    // 부딪칠 때 화면을 찍는 거리(월드)와 흔들림 세기. 본편 지진은 0.45 / 4.5다.
    public static float MeteorKickDistance(int _tier) => (3 == _tier) ? 0.85f : 0.6f;
    public static float MeteorShake(int _tier) => (3 == _tier) ? 7f : 5.5f;
    // 운석 불빛이 둘레를 비추는 세기의 숲별 배율. 바닥이 밝은 숲은 낮춰야 하얗게 날아가지 않는다.
    public static float MeteorLightScale(MapType _mapType) => (MapType.FluffySporeForest == _mapType) ? 0.25f : (MapType.MagmaForest == _mapType) ? 1f : 0.6f;
    // 지진의 색. false면 운석의 불과 같은 용암빛, true면 예전 과열 지진의 푸른 불꽃
    public const bool bMeteorQuakeBlue = false;

    // ── 도끼군무 (운석으로 바뀌기 전의 4스테이지 전리품. 지금은 부르지 않는다) ──
    // 필살 일격의 게이지·불씨 1개당 충전량·발동 쿨타임(본편 지진에서 복사). 성장 시점은 아래 "전리품 획득·성장"에 있다.
    public const int AxeDanceGaugeMax = 100;
    public const int AxeDanceChargePerEmberMin = 1;
    public const int AxeDanceChargePerEmberMax = 2;
    public const float AxeDanceUltimateCooldown = 15f;
    public const int AxeDanceCountTier3 = 10;
    public static int AxeDanceCount(int _tier) => (3 == _tier) ? AxeDanceCountTier3 : 5;
    // 플레이어 평타를 따라 집중 공격하는 도끼 수. 나머지는 늘 자유롭게 벤다.
    public const int AxeDanceFocusCount = 5;
    // 베기 피해(최대 체력 비율). 필살 일격의 한 타도 같은 값이다.
    public static float AxeDanceDamageRatio(int _tier) => (3 == _tier) ? 0.07f : 0.03f;
    // 도끼마다 따로 도는 공격 쿨타임(초)
    public const float AxeDanceCooldownMin = 4f;
    public const float AxeDanceCooldownMax = 5f;
    // 타겟에서 진행 방향으로 뻗는 직선 범위의 길이와 반폭(등각 거리). 임시 값
    public const float AxeDanceStrikeReach = 3.2f;
    public const float AxeDanceStrikeHalfWidth = 0.6f;
    // 마지막 평타 적중 뒤 이 시간(초)까지 집중한다. 그 나무가 쓰러지면 이 거리(등각) 안의 나무로 잇는다. 임시 값
    public const float AxeDanceFocusHold = 2f;
    public const float AxeDanceFocusNextRange = 4f;
    // 같은 나무를 베는 두 도끼 사이의 가장 짧은 간격(초). 한꺼번에 베지 않게 한다. 임시 값
    public const float AxeDanceFocusGap = 0.45f;
    // 자유 공격이 타겟을 고르는 범위(기준 화면 비율)
    public const float AxeDanceTargetArea = 0.95f;
    // 필살 일격: 나무 한 그루가 맞는 타수(난무·회오리·몰아 베기에 나눠 준다)와 씨앗+의 범위(등각 반지름, 나무+는 기준 화면 전체). 임시 값
    // 씨앗+의 범위는 큰 날 반지름 6.26에 줄기 폭을 더한 값
    public const int AxeDanceUltimateHits = 5;
    public const float AxeDanceUltimateRadius = 6.7f;

    // ── 전리품 획득·성장 (본편에서 복사 - GameInstaller 프리팹의 InDungeonObjectManager) ──
    // DropChance: 대상 나무 한 그루의 획득 확률, DropChancePerKill: 못 얻을 때마다 더해지는 확률,
    // PityMin/MaxKills: 구제 획득까지 베는 그루 수, Tier2/3Prestige: II·III단계가 되는 프레스티지 레벨.
    public const float PinwheelDropChance = 0.1f; // 바람개비(텔레포트)
    public const float PinwheelDropChancePerKill = 0.005f;
    public const int PinwheelPityMinKills = 4;
    public const int PinwheelPityMaxKills = 5;
    public const int PinwheelTier2Prestige = 4;
    public const int PinwheelTier3Prestige = 7;
    public const float SporeDropChance = 0.05f; // 몽글
    public const float SporeDropChancePerKill = 0.005f;
    public const int SporePityMinKills = 4;
    public const int SporePityMaxKills = 5;
    public const int SporeTier2Prestige = 8;
    public const int SporeTier3Prestige = 10;
    public const float BlackHoleDropChance = 0.05f; // 별비(블랙홀)
    public const float BlackHoleDropChancePerKill = 0.005f;
    public const int BlackHolePityMinKills = 4;
    public const int BlackHolePityMaxKills = 5;
    public const int BlackHoleTier2Prestige = 9;
    public const int BlackHoleTier3Prestige = 11;
    public const float AxeDanceDropChance = 0.05f; // 용암(도끼군무, II단계 없음)
    public const float AxeDanceDropChancePerKill = 0.005f;
    public const int AxeDancePityMinKills = 4;
    public const int AxeDancePityMaxKills = 5;
    public const int AxeDanceTier3Prestige = 11;

    // ── 프레스티지 레벨업에 필요한 경험치 (2027-01-01 본편에서 복사 - GameInstaller 프리팹의 SkillManager) ──
    // 특성을 한 번 찍을 때마다 경험치가 1 오른다. 줄 순서대로 지금 레벨 0~11에서 다음 레벨로 가는 데 드는 양이다.
    private static readonly int[] prestigeExpToLevelUp =
    {
        40, 40, 60,  // 0→1, 1→2, 2→3
        60, 65, 70,  // 3→4, 4→5, 5→6
        70, 70, 70,  // 6→7, 7→8, 8→9
        80, 80, 140, // 9→10, 10→11, 11→12
    };
    // 최대 레벨(12)에서는 마지막 값을 쓴다(본편과 같음).
    public static int PrestigeExpLimit(int _prestigeLevel) => prestigeExpToLevelUp[Mathf.Clamp(_prestigeLevel, 0, prestigeExpToLevelUp.Length - 1)];

    // ── 스테이지 기믹: 포자막 폭발 (본편에서 복사 - InDungeonObjectManager) ──
    public const float ShieldExplosionBaseDamage = 8f; // 폭발 한 번의 총 피해. 연타 수로 나눠 들어간다
    public const float ShieldExplosionBaseRange = 1.5f;
    public const int ShieldExplosionHits = 4; // 연타 수

    // ── 스테이지 기믹: 별자리 발현·배리어 (본편에서 복사 - InDungeonObjectManager) ──
    public const float ConstellationBaseDamage = 600f;
    public const float ConstellationBlastRadius = 4f; // 바닥 타원의 가로 반지름. 별을 놓는 범위도 이 값을 따른다
    public const float ConstellationHitInterval = 1f; // 별자리 잔상 사이 간격(초)
    public const float BarrierDamageReduction = 1f; // 배리어가 막는 피해 비율(1 = 전부). "배리어 관통력"이 여기서 깎는다

    // ── 스테이지 기믹: 나무 열기 (본편에서 복사 - Character · KnockBackState · TreeObj · InDungeonVFXManager) ──
    public const float TreeHeatDamageMaxStaminaRatio = 0.15f; // 최대 피로도 대비 피해
    public const float TreeHeatInvulnerableDuration = 3f; // 맞은 뒤 무적(초)
    public const float TreeHeatStunDuration = 2f; // 기절(초)
    public const float TreeHeatDelayMin = 3f; // 맞은 나무가 열기를 뿜기까지(초)
    public const float TreeHeatDelayMax = 5f;
    public const float TreeHeatRadius = 1.5f; // 판정과 바닥 예고 타원의 가로 반지름
    public const float TreeHeatIndicatorLeadTime = 1.5f; // 뿜기 몇 초 전부터 예고 타원이 보이는지

    // ── 스테이지 기믹: 불씨 (본편에서 복사 - GameInstaller 프리팹의 EmberItemController) ──
    public const float EmberOverheatGain = 1f; // 불씨 1개로 오르는 과열
    public const float EmberInitialPerTree = 0.1f; // 입장할 때 나무 한 그루당 평균 불씨 수
    public const float EmberNaturalSpawnInterval = 10f; // 자연 생성 간격(초)
    public const int EmberDropCountMin = 0; // 벌목으로 떨어지는 개수
    public const int EmberDropCountMax = 2;
    public const float EmberDroppedLifetime = 20f; // 떨어진 불씨가 사라지기까지(초)
    // 과열이 오를수록 불씨 효율이 줄어든다: FalloffStart까지 1, FloorStart까지 지수 감소, 그 뒤 MinEfficiency, 90부터는 구간별 고정 값.
    public const float EmberGainFalloffStart = 20f;
    public const float EmberGainFloorStart = 75f;
    public const float EmberGainMinEfficiency = 0.005f;

    public static float EmberGainEfficiency(float _overheatValue)
    {
        if (_overheatValue >= 140f) return 0.00025f;
        if (_overheatValue >= 130f) return 0.0005f;
        if (_overheatValue >= 120f) return 0.001f;
        if (_overheatValue >= 110f) return 0.0015f;
        if (_overheatValue >= 100f) return 0.002f;
        if (_overheatValue >= 90f) return 0.0025f;
        if (_overheatValue <= EmberGainFalloffStart) return 1f;

        float range = EmberGainFloorStart - EmberGainFalloffStart;
        if (_overheatValue >= EmberGainFloorStart) return EmberGainMinEfficiency;

        float t = (_overheatValue - EmberGainFalloffStart) / range;
        return Mathf.Max(EmberGainMinEfficiency, Mathf.Pow(EmberGainMinEfficiency, t));
    }

    // ── 보석 나무 (본편에서 복사 - Tree 프리팹) ──
    // 보석 단계(1 황금, 2 다이아, 3 무지개)로 되살아날 때 최대 체력 배율
    public static float GemStageHealthMultiplier(int _stage) => (1 <= _stage && _stage <= 3) ? 1.5f : 1f;
}
