/// <summary>
/// 새 게임+ 전용 무기(충격파+ 소형 폭발, 부메랑+, 벌목 로봇+)의 고정 수치.
/// 특성으로 바뀌지 않는 규칙 값만 모아 둔다(특성으로 바뀌는 값은 StatComponent). 일반 모드는 이 값을 읽지 않는다.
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
    public const float DroneBaseDamage = 10f; // 벌목 로봇+의 관통과 감전 파동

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

    // ── 부메랑+ (나선 궤도) ──
    // 캐릭터 몸에서 나와 나선으로 반지름까지 퍼지고, 돌다가, 다시 몸으로 들어온다(합계 바퀴 수).
    public const float BoomerangOrbitRadius = 2f; // 가로 반지름(세로는 등각 0.5배). 임시 값
    public const float BoomerangOrbitTurns = 1.5f;
    public const float BoomerangOrbitSecondsPerTurn = 3f;
    // 바퀴 진행(0~turns) 중 나갈 때·들어올 때 반지름이 변하는 구간.
    public const float BoomerangOrbitOutTurns = 0.5f;
    public const float BoomerangOrbitInTurns = 0.25f;
    // 텔레포트하면 부메랑은 있던 자리에 남았다가 궤도로 날아온다. 그때 따라잡는 데 드는 시간(SmoothDamp 기준, 실제로는 약 3배에 거의 다 온다).
    public const float BoomerangOrbitCatchUpTime = 0.2f;

    // ── 벌목 로봇+ (관통 투사체 · 감전 파동) ──
    public const float RobotBoltSpeed = 48f; // 투사체 속도(월드/초) - 화면 끝까지 0.3초 안팎
    public const float RobotBoltHalfWidth = 0.32f; // 투사체 판정 반폭(나무 줄기·잎 선분까지 거리)
    public const float RobotBoltEdgePadding = 0.25f; // 화면 끝까지 거리에서 뺄 여유
    public const float RobotPulseIsoRadius = 1.1f; // 감전 파동 기본 반지름(등각 거리)
    public const float RobotPulseOverheatPerLevel = 0.01f; // 과열: 파동 범위 x (1 + 과열 x 값)

    // ── 텔레포트 (바람개비 전리품 - 숲과 마을에서 대시를 대신한다) ──
    // 횟수·충전 시간은 본편 대시 값(Character 프리팹)을 그대로 쓴다. 거리는 대시와 같은 칸 기준(그리드 축 한 칸).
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
    // 발동 확률(5/7.5/10%)과 성장 시점(프레스티지 8/10)은 본편 포자 대폭발 값(InDungeonObjectManager)을 그대로 쓴다.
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
    // 발동 게이지(100)와 성장 시점(프레스티지 9/11)은 본편 유성우 값(InDungeonObjectManager)을 그대로 쓴다.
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
    // 범위 타원의 가로 반지름(월드, 1 = 32px → 128 / 160 / 224px)
    public static float BlackHoleRadius(int _tier) => (3 == _tier) ? 7f : (2 == _tier) ? 5f : 4f;

    // ── 용암 씨앗+/나무+ (4스테이지 전리품 - 도끼군무, 꽃 단계 없음) ──
    // 불씨 충전(불씨당 1 ~ 2, 100에 발동)·발동 쿨타임·성장 시점(프레스티지 11)은 본편 지진 값(InDungeonObjectManager)을 그대로 쓴다.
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
    public const int AxeDanceUltimateHits = 5;
    public const float AxeDanceUltimateRadius = 6f;
}
