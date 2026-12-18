/// <summary>
/// 새 게임+ 전용 무기(충격파+ 소형 폭발, 부메랑+, 벌목 로봇+)의 고정 수치.
/// 특성으로 바뀌지 않는 규칙 값만 모아 둔다(특성으로 바뀌는 값은 StatComponent). 일반 모드는 이 값을 읽지 않는다.
/// 프리팹에 직렬화하지 않아 정식 스탯 기준값(GameStatBuildGuard)과 무관하다.
/// </summary>
public static class NGPlusTuning
{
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

    // ── 벌목 로봇+ (관통 투사체 · 감전 파동) ──
    public const float RobotBoltSpeed = 48f; // 투사체 속도(월드/초) - 화면 끝까지 0.3초 안팎
    public const float RobotBoltHalfWidth = 0.32f; // 투사체 판정 반폭(나무 줄기·잎 선분까지 거리)
    public const float RobotBoltEdgePadding = 0.25f; // 화면 끝까지 거리에서 뺄 여유
    public const float RobotPulseIsoRadius = 1.1f; // 감전 파동 기본 반지름(등각 거리)
    public const float RobotPulseOverheatPerLevel = 0.01f; // 과열: 파동 범위 x (1 + 과열 x 값)
}
