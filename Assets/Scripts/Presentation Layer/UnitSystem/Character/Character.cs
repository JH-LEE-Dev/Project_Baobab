using System;
using System.Collections.Generic;
using UnityEngine;

public class Character : MonoBehaviour, ITeleportable, ICharacter, IStaticCollidable, IDamageable
{
    public event Action StaminaIsEmptyEvent;
    // 쓰러지는 바로 그 순간(StaminaIsEmpty). StaminaIsEmptyEvent는 0.5초 뒤에 온다.
    public event Action DeathStartedEvent;
    public event Action<WeaponMode> WeaponModeChangedEvent;
    public event Action TreeDetectedEvent;
    public event Action TreeDetectionClearedEvent;
    public event Action<bool> RestAreaStateChangedEvent;
    // 벌목 리듬 콤보(현재 중첩, 최대 중첩, 강제 초기화 여부). 특성이 없으면 쌓이는 쪽은 알리지 않는다.
    public event Action<int, int, bool> AttackRythmStackChangedEvent;
    // 속도의 원천이 걸림(지속 시간) / 강제로 풀림
    public event Action<float> SourceOfSpeedActivatedEvent;
    public event Action SourceOfSpeedForceEndedEvent;
    // 별길 걸음이 걸림(지속 시간) / 강제로 풀림
    public event Action<float> StarPathSpeedBoostActivatedEvent;
    public event Action StarPathSpeedBoostForceEndedEvent;

    // 외부 의존성
    public InputManager inputManager { get; private set; }
    private IEnvironmentProvider environmentProvider;
    private ComponentCtx ctx;

    // 내부 의존성 (컴포넌트 및 오브젝트)
    [Header("Internal Components")]
    [SerializeField] private Shadow shadowObject;
    [SerializeField] private GameObject animatorObject;
    [SerializeField] private GameObject onWaterAnimatorObject;

    [Header("Collision Settings")]
    [SerializeField] private float collisionRadius = 0.15f;
    [SerializeField] private Vector2 collisionOffset = new Vector2(0f, 0.12f);

    private AttackComponent attackComponent;
    private PHealthComponent healthComponent;
    private ArmComponent armComponent;
    public StatComponent statComponent { get; private set; }

    public StateMachine stateMachine { get; private set; }
    public Rigidbody2D rb { get; private set; }
    public CircleCollider2D col { get; private set; }

    // 상태 및 데이터
    [Header("Character Stats & States")]
    public GroundPhysicsData currentGroundData { get; private set; }
    public bool bInDungeon { get; private set; } = true;
    public bool bWhileSwing { get; private set; } = false;
    public bool bCanRotate { get; private set; } = true;

    private float staminaDecAmount = 0f;
    private float staminaIncAmount = 0f;
    private bool bStaminaUpDown = false;

    // IStaticCollidable 구현
    public Vector2 Position => transform.position;
    public Vector2 Offset => collisionOffset;
    public float Radius => collisionRadius;
    public int Layer => gameObject.layer;
    public int EntityIndex { get; set; } = -1;
    public void TakeDamage(float _damage) => healthComponent.DecreaseHealth(_damage);
    public void KnockBack(Vector2 _knockBackDir, float _knockBackForce) { }

    // 캐싱된 해시 및 프로퍼티 (성능 최적화)
    public IPHealthComponent pHealthComponent => healthComponent;
    IBaseHealthComponent IDamageable.health => healthComponent;

    // 매 프레임 갱신되는 현재 셀 좌표 (외부 시스템이 재계산 없이 재사용)
    public Vector3Int CurrentCell { get; private set; }

    // Town/Dungeon 전환 시 TownSystem/InDungeonSystem이 발소리 등에 쓰일 실제 타일맵 조회 대상을 직접 갈아끼운다.
    public void SetTilemapDataProvider(ITilemapDataProvider _tilemapDataProvider)
    {
        sceneTilemapDataProvider = _tilemapDataProvider;
        characterVisualComponent?.SetTilemapDataProvider(_tilemapDataProvider);
    }

    // SetTilemapDataProvider로 받은 지금 씬의 실제 타일맵. ctx.tilemapDataProvider는 던전 TileMapGenerator로 고정이라,
    // 그 Grid가 없는 마을에서 대시 칸 거리를 잴 때 대신 쓴다(GetDashCellStep).
    private ITilemapDataProvider sceneTilemapDataProvider;

    public void TakeEnvironmentalStaminaDamage(float _amount) => healthComponent.DecreaseStaminaFlat(_amount);
    // 불씨를 주워 과열 수치를 올린다. 이미 최대면 효과가 없고 false.
    public bool AddOverheat(float _amount) => overheatComponent != null && overheatComponent.AddOverheat(_amount);
    public bool IsOverheatMax => overheatComponent != null && overheatComponent.IsMax;
    // 내림하지 않은 과열 수치(0.01 단위). 불씨 효율 계산에 쓴다.
    public float OverheatValue => overheatComponent != null ? overheatComponent.OverheatValue : 0f;
    // 불씨·과열 특성 값(InDungeonObjectManager가 불씨 생성·획득·예열에 쓴다). 특성이 없으면 본편 기본값이다.
    public float OverheatGainMultiplier => statComponent.overheatGainMultiplier;
    public float EmberDropMultiplier => statComponent.emberDropMultiplier;
    public bool bEmberEverywhere => statComponent.bEmberEverywhere;
    public float PreheatAmount => statComponent.preheatAmount;
    // 나무 열기의 피해량·넉백 거리·기절 시간 배율("열기 내성 강화", 특성이 없으면 1). 무적 시간에는 곱하지 않는다.
    public float TreeHeatMultiplier => statComponent.TreeHeatMultiplier;
    // 화상을 뺀 모든 공격의 피해 마지막에 곱하는 과열 배율(TreeObj가 InDungeonObjectManager를 통해 읽는다).
    public float OverheatDamageMultiplier => overheatComponent != null ? overheatComponent.DamageMultiplier : 1f;
    private int OverheatLevel => overheatComponent != null ? overheatComponent.OverheatLevel : 0;

    // 넉백/기절 중이거나 무적 시간 동안에는 나무 열기 발산의 영향(피해+넉백)을 받지 않는다.
    public bool bTreeHeatImmune => bTreeHeatKnockbackImmune || 0f < treeHeatInvulnerableTimer;
    // 넉백/기절 구간의 면역(KnockBackState가 켜고 끈다).
    private bool bTreeHeatKnockbackImmune;
    public void SetTreeHeatImmune(bool _immune) => bTreeHeatKnockbackImmune = _immune;

    // 나무 열기 피로도 피해 = 최대 피로도 x 이 비율 x "열기 내성 강화" 배율.
    private const float TreeHeatDamageMaxStaminaRatio = 0.15f;
    // 나무 열기에 맞은 순간부터의 무적 시간(초). 이 동안 다른 나무의 열기에 맞지 않고 캐릭터가 깜빡인다.
    // "열기 내성 강화"로 줄어들지 않는다(넉백·기절만 줄어든다).
    private const float TreeHeatInvulnerableDuration = 3f;
    private float treeHeatInvulnerableTimer;

    public void SetArmRotationLocked(bool _locked) => armComponent.SetRotationLocked(_locked);
    public void SetAttackIndicatorLocked(bool _locked) => attackComponent.SetRotationLocked(_locked);
    // 스턴(넉백 경직) 중에는 도끼를 휘두르지 못한다(AxeComponent.SetBlockedByStun 참고).
    public void SetSwingBlockedByStun(bool _blocked) => armComponent.axeComponent.SetBlockedByStun(_blocked);

    // 넉백 중에는 캐릭터 스프라이트가 조준 방향을 따라 좌우로 도는 것도 막아야 한다.
    private bool bFacingLocked = false;
    public void SetFacingLocked(bool _locked)
    {
        bFacingLocked = _locked;

        // 넉백 도중 귀환을 시작하면 잠금이 풀리는 시점엔 조준이 이미 꺼져 있다(SyncFacingWhileAimDisabled 참고).
        if (false == _locked)
        {
            SyncFacingWhileAimDisabled();
        }
    }

    // 회전 베기(Whirlwind) 발동 시 스프라이트를 바라보던 방향 기준으로 한 바퀴 돌리는 연출.
    // 도는 동안은 스프라이트/팔 모두 마우스를 따라가지 않고, 끝나면 스프라이트는 즉시 마우스 방향을,
    // 팔(ArmComponent)은 기존 회전 보간으로 마우스 방향을 따라간다.
    // SerializeField로 두면 처음 저장된 값(인스펙터)이 코드 기본값을 덮어써서 수정이 반영되지 않으므로 상수로 둔다.
    private const float WhirlwindSpinDuration = 0.25f;
    [SerializeField, Tooltip("1이면 반시계, -1이면 시계 방향으로 돈다.")]
    private float whirlwindSpinDirection = 1f;
    private bool bWhirlwindSpinning = false;
    private float whirlwindSpinElapsed = 0f;
    private float whirlwindSpinStartAngle = 0f;

    public void PlayStunVisual() => stunVisualComponent?.Play();
    public void StopStunVisual() => stunVisualComponent?.Stop();

    /// <summary>
    /// 나무 열기에 맞았다. 피로도 피해(최대 피로도의 15%) → 넉백·기절(2초) → 무적(3초, 깜빡임) 순으로 건다.
    /// "열기 내성 강화" 배율은 피해·넉백 거리·기절 시간에 곱하고 무적 시간에는 곱하지 않는다.
    /// 배율이 0(면역 100%)이면 피해·넉백·기절이 모두 0이라 넉백 상태에 들어가지 않고, 무적 깜빡임도 내지 않는다.
    /// 반환값: 맞는 연출(화면 흔들림·효과음·진동·그을림·HUD 붉은 화면)을 낼지. 면역 100%이거나 이 피해로 쓰러졌으면 false.
    /// </summary>
    public bool ApplyTreeHeatHit(Vector3Int _cellOffset)
    {
        if (bDead) return false;

        float multiplier = statComponent.TreeHeatMultiplier;
        healthComponent.DecreaseStaminaFlat(healthComponent.GetMaxStamina() * TreeHeatDamageMaxStaminaRatio * multiplier);

        // 이 피해로 쓰러졌으면 사망 연출에 맡긴다.
        if (bDead) return false;

        bool bShowFeedback = 0f < multiplier;
        StartTreeHeatInvulnerable(bShowFeedback);

        if (false == bShowFeedback) return false;

        KnockBackState knockBackState = stateMachine.GetState<KnockBackState>();
        knockBackState.SetKnockbackDirection(_cellOffset, multiplier);
        knockBackState.SetLockDurationScale(multiplier);
        stateMachine.ChangeState<KnockBackState>();
        return true;
    }

    private void StartTreeHeatInvulnerable(bool _bBlink)
    {
        treeHeatInvulnerableTimer = TreeHeatInvulnerableDuration;

        if (_bBlink) characterVisualComponent.StartInvulnerableBlink(GetArmFlashRenderer());
        else characterVisualComponent.StopInvulnerableBlink();
    }

    private void UpdateTreeHeatInvulnerable(float _deltaTime)
    {
        if (0f >= treeHeatInvulnerableTimer) return;

        treeHeatInvulnerableTimer -= _deltaTime;
        if (0f >= treeHeatInvulnerableTimer) ClearTreeHeatInvulnerable();
    }

    // 무적을 끝내고 깜빡임을 원래 모습으로 되돌린다(시간 만료, 사망, 리셋, 씬 전환, 캐릭터가 꺼질 때).
    private void ClearTreeHeatInvulnerable()
    {
        treeHeatInvulnerableTimer = 0f;
        characterVisualComponent?.StopInvulnerableBlink();
    }

    IStatComponent ICharacter.statComponent => statComponent;

    IArmComponent ICharacter.armComponent => armComponent;
    IOverheatComponent ICharacter.overheatState => overheatComponent;
    IDashState ICharacter.dashState => dashCharge;

    public void RepairWeapon(float _amount)
    {
        if (armComponent != null && armComponent.axeComponent != null)
        {
            armComponent.axeComponent.RepairDurability(_amount);
        }
    }

    // ===== 모루에 도끼 맡기기 =====
    // 맡긴 동안은 마을 모습(무기 없음, 걷는 방향을 바라봄)으로 바뀌고 공격·조준·공격 범위 표시가 꺼진다. 부메랑·드론·대시는 그대로다.
    // 조작을 켜고 끄는 다른 경로(경고창 PauseCharacter, ActivateCharacter, EnableAim 등)는 맡긴 동안 공격을 다시 켜지 않고
    // "돌려받으면 조작을 켤지"(bAxeReturnRestoresControl)만 기록한다.
    public bool bAxeDeposited { get; private set; } = false;
    private bool bAxeReturnRestoresControl = false;
    public event Action<bool> AxeDepositStateChangedEvent;

    // 마을이거나 도끼를 맡긴 동안은 조준 대신 걷는 방향을 바라본다(IdleState/RunState).
    public bool bFacesMoveDirection => false == bInDungeon || bAxeDeposited;

    public float AxeDurabilityRatio => armComponent != null && armComponent.axeComponent != null ? armComponent.axeComponent.DurabilityRatio : 0f;
    public bool IsAxeDurabilityFull => 1f <= AxeDurabilityRatio;
    public float AxeMaxDurability => statComponent != null ? statComponent.axeDurability : 0f;

    // 손에 든 도끼 그림의 월드 위치(모루로 던지는 연출의 출발점·돌려받을 때 도착점). 맡긴 동안 도끼가 꺼져 있어도 팔 자리는 캐릭터를 따라간다.
    public Vector3 AxeWorldPosition
    {
        get
        {
            SpriteRenderer weaponRenderer = armComponent != null ? armComponent.currentWeapon?.spriteRenderer : null;
            return weaponRenderer != null ? weaponRenderer.transform.position : transform.position;
        }
    }

    /// <summary>도끼를 모루에 맡긴다. 던전에서 조작 중일 때만 성공한다.</summary>
    public bool DepositAxe()
    {
        if (bAxeDeposited || false == bInDungeon || bDead || bRide) return false;

        bAxeDeposited = true;
        bAxeReturnRestoresControl = attackComponent.IsCursorEnabled;

        StopWhirlwindSpin();
        bWhileSwing = false;
        attackComponent.SetbAttack(false);
        armComponent.axeComponent.SetbAttack(false);
        ApplyAxeDepositedBlock();

        characterVisualComponent.SetHubState(true);
        armComponent.SetActivate(false);

        // 맡긴 동안은 부메랑만 공격한다. 스윙으로 켜져 지속 시간이 남은 드론 공격도 여기서 끝낸다(따라다니기는 유지).
        DeactivateDrones();

        AxeDepositStateChangedEvent?.Invoke(true);
        return true;
    }

    /// <summary>모루에서 도끼를 돌려받는다. 맡기기 전에 조작 중이었다면(그 사이 경고창 등이 풀린 경우 포함) 공격을 다시 켠다.</summary>
    public void RetrieveAxe()
    {
        if (false == bAxeDeposited) return;

        bool bRestoreControl = bAxeReturnRestoresControl && false == bDead && false == bRide && false == bWhileReset;
        EndAxeDeposit();

        if (bRestoreControl)
        {
            attackComponent.SetCursorEnable(true);
            attackComponent.SetEnable(true);
            attackComponent.SetbCanAttack(true);
            armComponent.SetbCanAttack(true);
            UpdateFacingByAttackPoint();
        }
    }

    /// <summary>모루가 한 번 두드릴 때 HUD 도끼 내구도를 갱신한다(수리 연출 포함).</summary>
    public void NotifyAxeRepairTick(bool _bPlayRepairEffect)
    {
        armComponent?.axeComponent?.NotifyRepairTick(_bPlayRepairEffect);
    }

    // 도끼 내구도를 _amount(내구도 수치)만큼 채운다. 최대치를 넘지 않는다.
    public void RestoreAxeDurabilityGradually(float _amount)
    {
        armComponent?.axeComponent?.RestoreDurabilityGradually(_amount);
    }

    // 맡긴 상태만 풀고 모습을 되돌린다. 공격을 다시 켤지는 부르는 쪽이 정한다.
    private void EndAxeDeposit()
    {
        if (false == bAxeDeposited) return;

        bAxeDeposited = false;
        bAxeReturnRestoresControl = false;
        attackComponent.SetTargetDetectionSuppressed(false);
        characterVisualComponent.SetHubState(!bInDungeon);
        armComponent.SetActivate(bInDungeon && false == bDead);

        AxeDepositStateChangedEvent?.Invoke(false);
    }

    private void ApplyAxeDepositedBlock()
    {
        attackComponent.SetCursorEnable(false);
        attackComponent.SetEnable(false);
        attackComponent.SetbCanAttack(false);
        armComponent.SetbCanAttack(false);
        attackComponent.SetTargetDetectionSuppressed(true);
    }

    public bool bCanApplyDamage => true;

    public bool bMoving = false;
    [SerializeField] private float itemSensorRadius = 0.35f;
    private float itemDetectionInterval = 0.2f; // 최적화: 0.2초 간격 (5Hz)
    private ItemDetector itemDetector;
    // ItemDetector.Tick에 메서드 그룹을 그대로 넘기면 FixedUpdate마다 델리게이트가 새로 할당되므로 한 번만 만들어 둔다.
    private Action<List<IStaticCollidable>> onItemsDetectedHandler;

    [SerializeField] private LayerMask itemLayer; // 아이템 레이어

    [Header("Boomerang Settings")]
    [SerializeField] private BoomerangCreator boomerangCreator;
    [SerializeField] private LayerMask treeLayer;
    [SerializeField] private float treeSensorRadius = 4f;
    [SerializeField] private float treeDetectionInterval = 0.5f; // 나무는 정적이라 아이템보다 낮은 주기로 충분함
    [SerializeField] private float boomerangEdgePadding = 0.5f; // 화면 경계에서 안쪽으로 두는 여유

    private readonly List<IStaticCollidable> treeScanResults = new List<IStaticCollidable>(16);
    private readonly List<ITreeObj> activeBoomerangTargets = new List<ITreeObj>(4); // 동시에 날아가는 부메랑들이 각자 다른 나무를 노리도록 이미 타겟팅된 나무를 추적
    private readonly List<Boomerang> activeBoomerangs = new List<Boomerang>(4);
    // 부메랑 완료 콜백. 발사마다 클로저를 만들지 않도록 하나만 캐싱한다(타겟 나무/발사 시점 과열 여부는 Boomerang이 들고 있다).
    private Action<Boomerang> onBoomerangFinishedHandler;
    private float treeScanTimer = 0f;
    private float boomerangCooldownTimer = 0f;
    private bool bBoomerangSystemPaused = false; // WarningUI가 떠 있거나 마을로 돌아가는 동안 새로 발사되지 않도록 막는다
    // [로그라이크] 부메랑 나무 조준(RunCombatOverrides.bBoomerangAimAtTrees)에서 나무가 없을 때 던질 마지막 이동 방향(월드, 정규화).
    // 아직 움직인 적이 없으면 zero이고 그때는 바라보는 방향을 쓴다. 본편에서는 기록도 사용도 하지 않는다.
    private Vector2 lastBoomerangMoveDirection = Vector2.zero;

    [Header("Drone Settings")]
    [SerializeField] private DroneCreator droneCreator;
    [SerializeField] private float droneFollowRadius = 0.8f; // 타원 궤도의 장축 반지름(드론이 배치되는 타원의 크기)
    [SerializeField] private float droneWingAngleStep = 30f; // 양옆 드론이 중심(0번) 드론으로부터 벌어지는 각도(도). 캐릭터가 아래를 볼 때 0번=0°, 1번=-30°, 2번=+30°
    [SerializeField] private float droneRowDistanceStep = 0.32f; // 첫 3대(row 0~1)는 같은 타원, 4대째(row 2)부터 타원 반지름이 이 값씩 늘어난다
    [SerializeField] private float droneArrivalTolerance = 0.15f; // 슬롯과 이 거리 이내면 도착한 것으로 본다
    [SerializeField] private float droneCenterHoverHeight = 0.3f; // 대형 꼭짓점(0번, 캐릭터 바로 뒤) 드론만 이만큼 더 높이 띄운다
    [SerializeField] private float droneSeparationDistance = 0.18f; // 드론끼리 이 거리보다 가까워지면 서로 밀어낸다(안전망). 타원 대형(세로 0.5배 압축)에서 조준이 좌우일 때 인접 슬롯 간격이 약 0.21까지 줄어들므로, 그보다 작아야 슬롯 추종과 싸우지 않는다
    [SerializeField] private float droneSeparationSpeed = 3f; // 밀어내는 속도
    [SerializeField] private float droneAttackStaggerStep = 0.08f; // 드론 사격 위상 계단 간격(초). i번째 드론의 첫 발이 i×이 값만큼 늦게 나가 여러 대가 같은 프레임에 쏘지 않는다(주기는 동일하므로 이 간격이 계속 유지된다)
    [SerializeField] private float droneFormationTurnSpeed = 360f; // 대형 기준 방향("뒤")이 조준 방향을 따라 도는 각속도(도/초). 조준이 반대편으로 튀어도 대형이 한 번에 점프하지 않고 타원 위를 미끄러지듯 회전한다
    private const float DroneFormationMinorAxisRatio = 0.5f; // 타원 궤도의 단축/장축 비율(아이소메트릭 2:1 압축). 1.0이면 원, 0.5면 위아래가 절반으로 눌린 타원

    private Vector2 droneBehindDir = Vector2.down; // 조준 방향의 반대("뒤"). droneBehindAngleDeg에서 매 프레임 파생된다.
    private float droneBehindAngleDeg = 270f; // 대형 기준 방향의 현재 각도(도). 목표(조준 반대 방향) 각도로 MoveTowardsAngle 보간된다. 270 = Down

    private readonly List<Drone> activeDrones = new List<Drone>(4);
    // [로그라이크 전용] 드론 레이저 조합 색(스텔라 + 드론). 소환 초기화가 Default로 되돌리므로 소환 · 재소환 직후 다시 칠한다. 본편은 늘 Default다.
    private PresentationLayer.VFX.EDroneLaserTint droneLaserTintForRun = PresentationLayer.VFX.EDroneLaserTint.Default;
    private readonly List<IStaticCollidable> droneScanResults = new List<IStaticCollidable>(16);
    private readonly List<ITreeObj> droneClaimedTargets = new List<ITreeObj>(4); // 한 번의 Activate/재타겟팅 호출 안에서 드론끼리 서로 다른 나무를 고르도록
    private readonly List<ITreeObj> droneChainHitTrees = new List<ITreeObj>(8); // 한 번의 연쇄공격 전이 동안 이미 맞은 나무(중복 전이 방지)
    private readonly List<Vector3> droneChainZapPoints = new List<Vector3>(8); // muzzle -> 각 나무 top 위치. 연쇄공격 VFX(LightningZap) 재생용
    private readonly List<Vector3> droneChainHitGroundPoints = new List<Vector3>(8); // [로그라이크] 주 대상 -> 연쇄 대상의 바닥 위치. RunCombatHooks 알림용
    private float droneRetargetTimer = 0f;
    private bool bDronesPaused = false; // WarningUI로 드론을 멈춘 동안 Character 쪽 대형 갱신/분리 밀어내기/재타겟팅도 함께 건너뛴다
    private const float DroneRetargetInterval = 0.15f; // 타겟을 잃은 드론에게 새 나무를 물 흐르듯 이어서 배정하는 주기

    [Header("Dash Settings")]
    [SerializeField, Tooltip("대시 거리(타일 칸 수). 아이소메트릭 대각선(그리드 축) 방향 기준 칸 수이고, 다른 방향도 같은 등각 거리만큼 간다.")]
    private float dashDistanceTiles = 3f;
    [SerializeField, Tooltip("대시 이동에 걸리는 시간(초)")]
    private float dashDuration = 0.18f;

    // 대시 잔상 - 대시하는 동안 일정 간격마다 캐릭터(몸통·팔·얼굴)의 모습을 고스트 색 실루엣으로 남긴다(CharacterVisualComponent.StartDashAfterimages).
    [SerializeField, Tooltip("대시 잔상 머티리얼(고스트 실루엣 셰이더 Custom/VFX/SpriteGhost, M_DashAfterimage). 비우면 잔상이 나오지 않는다")]
    private Material dashAfterimageMaterial;
    [SerializeField, Tooltip("대시 잔상 색(유령 같은 고스트 색). 알파는 처음 불투명도에 곱해진다")]
    private Color dashAfterimageColor = new Color(0.62f, 0.86f, 1f, 1f);
    [SerializeField, Tooltip("대시 잔상을 남기는 간격(초)")]
    private float dashAfterimageInterval = 0.03f;
    [SerializeField, Tooltip("대시 잔상이 사라지는 데 걸리는 시간(초)")]
    private float dashAfterimageFadeDuration = 0.25f;
    [SerializeField, Range(0f, 1f), Tooltip("대시 잔상의 처음 불투명도")]
    private float dashAfterimageStartAlpha = 0.55f;

    // "원목 보험 증서" 성장 단계별 효과. 단계는 프레스티지 레벨로 정해진다(InDungeonObjectManager.GetLootGrowthTier).
    [SerializeField, Tooltip("I단계 저장 횟수")]
    private int dashTier1MaxCharges = 1;
    [SerializeField, Tooltip("I단계 충전 쿨타임(초) - 1회가 차는 데 걸리는 시간")]
    private float dashTier1RechargeSeconds = 4f;
    [SerializeField, Tooltip("II단계 저장 횟수")]
    private int dashTier2MaxCharges = 1;
    [SerializeField, Tooltip("II단계 충전 쿨타임(초)")]
    private float dashTier2RechargeSeconds = 3f;
    [SerializeField, Tooltip("III단계 저장 횟수")]
    private int dashTier3MaxCharges = 2;
    [SerializeField, Tooltip("III단계 충전 쿨타임(초)")]
    private float dashTier3RechargeSeconds = 2.5f;

    // 대시 충전 횟수와 해금 여부. HUD는 IDashState(ICharacter.dashState)로 읽는다.
    // 최대 횟수·충전 속도 = 성장 단계 값(dashTier*) + StatComponent 보너스(dashMaxChargesBonus / dashRechargePerSecondBonus).
    // "원목 보험 증서" 전리품을 얻어야 대시를 쓸 수 있다. 해금은 씬마다 GameInstaller가 정한다(본편 던전만
    // 영구 획득 여부로 켜고, 로그라이크·마을은 끈다). 원정 도중 획득하면 다음 숲 방문부터 켜진다.
    private DashCharge dashCharge;
    // [로그라이크] 카드 선택처럼 timeScale은 그대로인데 시간이 흐르지 않는 단계 동안 대시 충전을 멈춘다(SetDashRechargePaused).
    // ESC 메뉴·보유 카드 창은 timeScale 0이라 FixedUpdate가 돌지 않아 자연히 멈춘다.
    private bool bDashRechargePaused = false;

    // [로그라이크] 이동속도 증가 패시브의 대쉬(III 1개, V 2개, 충전식). 0이면 덮어쓰지 않는다 - 본편은 늘 0이라 전리품 단계 그대로다.
    private int runDashMaxCharges;
    private float runDashRechargeSeconds;
    // 원목 보험 증서 성장 단계(1~3). 0이면 미보유라 대시를 쓸 수 없다.
    private int dashTier = 0;
    private bool bDashing = false;

    // 대시 키가 눌린 실제 시각(realtimeSinceStartup). 실제 시작은 다음 물리 틱(FixedUpdate)에서 한다 - OnDashKeyPressed 참고.
    // unscaledTime을 쓰면 안 된다 - FixedUpdate 안에서는 fixedUnscaledTime(물리 시계)을 돌려줘서, 기록할 때(일반 업데이트)와
    // 비교할 때(물리 틱)의 기준이 달라진다.
    private bool bDashRequested = false;
    private float dashRequestTime = 0f;
    // 이보다 오래 처리되지 못한 요청은 버린다(일시정지 등으로 물리 틱이 멈췄다가 풀리는 순간 뒤늦게 나가지 않게).
    private const float DashRequestLifetime = 0.1f;

    private CharacterVisualComponent characterVisualComponent;
    private StunVisualComponent stunVisualComponent;
    private OverheatComponent overheatComponent;

    public Transform centerTransform;

    private CustomSortable customSortable;

    public bool bDead { get; private set; } = false;

    /// <summary>
    /// 지금 원목을 주울 수 있는 상태인지(사망·차량 귀환·던전 밖이면 false). 교체 키는 이 상태에서만 뜻이 있다 -
    /// 쓰러진 뒤 HUD가 내려가기까지 0.5초 동안 운반 상자 교체가 실행되면 "사망 = 전량 유실" 규칙에 구멍이 난다.
    /// </summary>
    public bool CanAcquireItems => bCanAcquiredItem;

    bool ICharacter.bRide => bRide;

    public bool bRide = false;

    private float visualHeight = 0f;

    private bool bWhileReset = false;

    private bool bCanAcquiredItem = false;

    // 귀환 확정(DisableAttackComponent) 이후 저피로도 경고 연출(오디오 먹먹함·색수차)을 끄기 위한 플래그.
    // HandleGameEnd는 스태미나 감소만 멈추고 값은 낮은 채로 두므로, bInDungeon/bDead만으로는
    // "아직 위험한 상태"와 "귀환이 확정돼 더는 위험하지 않은 상태"를 구분할 수 없다.
    // SetWhereIsCharacter(다음 씬 진입)와 ActivateCharacter(실제 플레이 시작)에서 해제된다.
    private bool bLowStaminaWarningSuppressed = false;

    [SerializeField] private GameObject characterVisualObjects;
    /// <summary>캐릭터 그림 묶음(발밑 기준). 지진 연출이 그리는 동안에만 크기를 바꿨다 되돌린다(QuakeObjectRide).</summary>
    public Transform VisualRoot => characterVisualObjects != null ? characterVisualObjects.transform : null;
    private Vector3 characterVisualObjectsOriginalScale = Vector3.one;
    private float itemAcquireBounceTime = 1f;
    private const float ITEM_ACQUIRE_BOUNCE_DURATION = 0.2f;

    #region Public Methods (Initialization & Control)

    public void Initialize(InputManager _inputManager, IEnvironmentProvider _environmentProvider)
    {
        inputManager = _inputManager;
        environmentProvider = _environmentProvider;

        if (characterVisualObjects != null)
        {
            characterVisualObjectsOriginalScale = characterVisualObjects.transform.localScale;
        }

        // 플레이어의 감지기만 "화면에 보이는 만큼"(LogVisibleCounts)을 센다 - 교체 상한과 흡입 선점이 읽는다.
        itemDetector = new ItemDetector(transform, itemLayer, true);
        onItemsDetectedHandler = OnItemsDetected;

        // 컴포넌트 할당
        characterVisualComponent = animatorObject.GetComponent<CharacterVisualComponent>();
        // StunVisual은 animatorObject(Animator)의 형제(Visuals의 자식)라 그 아래에서는 못 찾으므로,
        // 계층 전체를 아우르는 Character 루트에서 직접 찾는다. 평소 꺼져있으므로 비활성 자식도 포함.
        stunVisualComponent = GetComponentInChildren<StunVisualComponent>(true);
        rb = GetComponent<Rigidbody2D>();
        col = GetComponent<CircleCollider2D>();
        attackComponent = GetComponentInChildren<AttackComponent>();
        healthComponent = GetComponentInChildren<PHealthComponent>();
        armComponent = GetComponentInChildren<ArmComponent>();
        statComponent = GetComponentInChildren<StatComponent>();
        overheatComponent = GetComponentInChildren<OverheatComponent>();
        customSortable = GetComponent<CustomSortable>();

        boomerangCreator?.Initialize(statComponent);
        droneCreator?.Initialize(statComponent);

        if (customSortable != null)
        {
            customSortable.Initialize(transform);
        }

        stateMachine = new StateMachine();
        ctx = new ComponentCtx();
        ctx.Initialize(inputManager, statComponent, environmentProvider.pathfindGridProvider, environmentProvider.tilemapDataProvider);
        ctx.overheatComponent = overheatComponent;

        // 컴포넌트 초기화
        characterVisualComponent.Initialize(environmentProvider, onWaterAnimatorObject, shadowObject, customSortable);
        attackComponent.Initialize(ctx);
        healthComponent.Initialize(ctx);
        armComponent.Initialize(ctx);
        // 무기(도끼)도 용암 빛을 받는다. 무기 기준점은 팔 높이라 발밑까지의 높이를 같이 넘긴다.
        SpriteRenderer weaponRenderer = armComponent.currentWeapon?.spriteRenderer;
        if (weaponRenderer != null)
        {
            characterVisualComponent.SetLavaGlowReceiver(weaponRenderer, weaponRenderer.transform.position.y - transform.position.y);
        }
        statComponent.Initialize(ctx);
        overheatComponent?.Initialize(ctx);

        attackComponent.SetCursorEnable(false);

        dashCharge = new DashCharge(GetDashMaxCharges(), GetDashRechargePerSecond());

        SetupStateMachine();
        BindEvents();
    }

    public void SetFacingDirection(Vector2 _input)
    {
        if (bDead == false)
            characterVisualComponent.SetFacingDirection(_input);
    }

    public void StaminaReset()
    {
        healthComponent.StaminaReset();
    }

    public void SetStaminaUpDownState(bool _bStaminaUpDown, float _staminaDecAmount, float _staminaIncAmount)
    {
        bStaminaUpDown = _bStaminaUpDown;
        staminaDecAmount = _staminaDecAmount;
        staminaIncAmount = _staminaIncAmount;

        UpdateStaminaAmounts();
    }

    /// <summary>
    /// [로그라이크] 스탯의 최대 스태미너를 체력 컴포넌트에 바로 반영한다. 본편은 던전 입장(SetStaminaUpDownState) 때만 맞추면 되지만
    /// 로그라이크는 런 도중 카드로 최대치가 바뀐다. 늘어난 만큼 현재치도 함께 늘어난다(PHealthComponent.SetMaxStamina).
    /// </summary>
    public void SyncMaxStaminaForRun()
    {
        healthComponent.SetMaxStamina(statComponent.maxStamina);
    }

    private void UpdateStaminaAmounts()
    {
        // 최대 스태미나 동기화
        healthComponent.SetMaxStamina(statComponent.maxStamina);

        // staminaDecreaseAlpha는 소모량 감소 비율 (예: 10.0f면 10% 감소)
        float reductionMultiplier = 1.0f - (statComponent.staminaDecreaseAlpha / 100.0f);
        float finalDecAmount = staminaDecAmount * Mathf.Max(0, reductionMultiplier);

        // staminaIncreaseAlpha는 회복량 증가 비율 (예: 10.0f면 10% 증가)
        float boostMultiplier = 1.0f + (statComponent.staminaIncreaseAlpha / 100.0f);
        float finalIncAmount = staminaIncAmount * boostMultiplier;

        healthComponent.SetStaminaDecreaseAmount(finalDecAmount);
        healthComponent.SetStaminaIncreaseAmount(finalIncAmount);
    }

    public void SetWhereIsCharacter(bool _bInDungeon)
    {
        CollisionSystem.Instance?.Register(this, false);

        // 모루에 맡긴 도끼는 씬이 바뀌면 돌려받은 것으로 친다(모습은 아래 SetHubState/SetActivate가 맞춘다).
        bool bWasAxeDeposited = bAxeDeposited;
        bAxeDeposited = false;
        bAxeReturnRestoresControl = false;
        attackComponent.SetTargetDetectionSuppressed(false);
        if (bWasAxeDeposited) AxeDepositStateChangedEvent?.Invoke(false);

        ClearActiveBoomerangs();
        treeScanTimer = 0f;
        boomerangCooldownTimer = 0f;
        bBoomerangSystemPaused = false; // 다음 던전 입장 때는 다시 발사 가능해야 하므로 여기서 해제

        // 새 판에서는 대시를 가득 채우고 남은 요청을 비운다. (해금 여부는 GameInstaller가 씬마다 정한다 - dashCharge 참고)
        dashCharge.Refill();
        bDashRequested = false;
        bDashRechargePaused = false;

        bDronesPaused = false;
        ClearActiveDrones();

        // 씬 전환마다 과열 수치를 0으로 되돌린다. 던전을 나갈 때(MagmaForest 전용 효과가 다른 곳까지 이어지지 않도록)뿐 아니라,
        // 재도전(결과창 → 재도전)은 타운을 거치지 않고 던전 → 던전으로 직행하므로 여기서 끊지 않으면 이전 판에 쌓은
        // 과열이 새 판까지 그대로 이어진다.
        overheatComponent?.ResetOverheat();

        if (_bInDungeon == false)
        {
            armComponent.ResetWeaponStatus();
            bWhileSwing = false;
            healthComponent.StaminaReset();
            statComponent.ResetSpeed();
            bCanRotate = true;
            attackComponent.ResetAttackComponent();
            stateMachine.ChangeState<IdleState>();
            attackComponent.SetEnable(false);
            attackComponent.SetCursorEnable(false);
        }
        else
        {
            bCanAcquiredItem = true;
            armComponent.ResetWeaponStatus();

            // 튜토리얼이 걸어둔 스태미나 바닥값이 다음 원정까지 남지 않도록 던전에 들어설 때마다 해제한다.
            // 타운 분기는 위의 StaminaReset()이 이미 해제하지만, 재도전(결과창 → 재도전)은 타운을 거치지
            // 않고 던전 → 던전으로 직행하므로 여기서 풀어주지 않으면 바닥값이 그대로 이어져 탈진이 막힌다.
            // 튜토리얼은 이 시점보다 한참 뒤(퀘스트 시작)에 바닥값을 걸므로 서로 간섭하지 않는다.
            healthComponent.SetMinStaminaPercent(0f);
        }

        bDead = false;
        bLowStaminaWarningSuppressed = false;
        ClearTreeHeatInvulnerable();

        bInDungeon = _bInDungeon;
        characterVisualComponent.SetHubState(!bInDungeon);
        characterVisualComponent.CharacterIsDead(false);
        armComponent.SetActivate(bInDungeon);
        StopWhirlwindSpin();
        SetFacingDirection(Vector2.down);

        statComponent.Reset();

        if (bInDungeon)
        {
            SpawnDrones();
        }
    }

    public Transform GetTransform() => transform;

    public void SetInShadow(bool _isInShadow, float _duration)
    {
        characterVisualComponent.SetInShadow(_isInShadow, _duration);
    }

    public void SetHeight(float _height)
    {
        visualHeight = _height;
    }

    // OffroadContainer에서 아이템이 캐릭터에게 도착했을 때(OffroadContainerVComponent의 뽀잉 연출과
    // 동일한 감쇠 진동 곡선) characterVisualObjects에도 같은 연출을 재생한다.
    public void PlayItemAcquireBounce()
    {
        itemAcquireBounceTime = 0f;
    }

    // 흡입(Suck)/포물선(OffroadContainer) 두 아이템 획득 경로 모두에서 도착 시점에 호출한다.
    // 사망 연출(PlayDeathFlash/ShakeCamera)보다 훨씬 옅고 약하게 잡아 긍정적인 획득 피드백으로 느껴지게 한다.
    public void PlayItemAcquireFlash()
    {
        CameraMoveController.Instance?.ShakeCamera(1f, 0.08f);
    }

    // 아이템 획득 시의 옅은 하얀 스프라이트 플래시(셰이더의 _FlashAmount 연출, CharacterVisualComponent.PlayItemAcquireFlash)만
    // 필요한 곳(카메라 흔들림 없이)에서 사용한다. PlayDeathFlash가 characterVisualComponent에 직접 위임하는 것과 동일한 방식.
    public void PlayItemAcquireSpriteFlash()
    {
        characterVisualComponent.PlayItemAcquireFlash(GetArmFlashRenderer());
    }

    // 나무 열기에 맞았을 때 잠깐 그을린 색으로 깜빡인다(무기 포함).
    public void PlayScorchFlash()
    {
        characterVisualComponent.PlayScorchFlash(GetArmFlashRenderer());
    }

    // 무기(Arm) 스프라이트는 던전에 있을 때만 반짝인다 - 마을에서는 무기가 꺼져 있어 의미가 없다.
    private SpriteRenderer GetArmFlashRenderer()
    {
        return bInDungeon && false == bAxeDeposited ? armComponent?.currentWeapon?.spriteRenderer : null;
    }

    #endregion

    #region Private Methods

    private void SetupStateMachine()
    {
        AddState(new IdleState());
        AddState(new RunState());
        AddState(new DeadState());
        AddState(new KnockBackState());
        AddState(new DashState());
        stateMachine.ChangeState<IdleState>();
    }

    private void AddState(CharacterState _state)
    {
        _state.Initialize(stateMachine, this, ctx);
        stateMachine.AddState(_state);
    }

    private void BindEvents()
    {
        attackComponent.TreeDetectedEvent -= TreeDetected;
        attackComponent.TreeDetectedEvent += TreeDetected;

        attackComponent.TreeDetectionClearedEvent -= TreeDetectionCleared;
        attackComponent.TreeDetectionClearedEvent += TreeDetectionCleared;

        attackComponent.WhirlwindStrikeEvent -= StartWhirlwindSpin;
        attackComponent.WhirlwindStrikeEvent += StartWhirlwindSpin;

        healthComponent.RestAreaStateChangedEvent -= RestAreaStateChanged;
        healthComponent.RestAreaStateChangedEvent += RestAreaStateChanged;

        inputManager.inputReader.DashKeyPressedEvent -= OnDashKeyPressed;
        inputManager.inputReader.DashKeyPressedEvent += OnDashKeyPressed;

        statComponent.HasteStartedEvent -= HasteStarted;
        statComponent.HasteStartedEvent += HasteStarted;

        statComponent.HasteEndedEvent -= HasteEnded;
        statComponent.HasteEndedEvent += HasteEnded;

        statComponent.SourceOfSpeedActivatedEvent -= SourceOfSpeedActivated;
        statComponent.SourceOfSpeedActivatedEvent += SourceOfSpeedActivated;

        statComponent.SourceOfSpeedForceEndedEvent -= SourceOfSpeedForceEnded;
        statComponent.SourceOfSpeedForceEndedEvent += SourceOfSpeedForceEnded;

        statComponent.StarPathSpeedBoostActivatedEvent -= StarPathSpeedBoostActivated;
        statComponent.StarPathSpeedBoostActivatedEvent += StarPathSpeedBoostActivated;

        statComponent.StarPathSpeedBoostForceEndedEvent -= StarPathSpeedBoostForceEnded;
        statComponent.StarPathSpeedBoostForceEndedEvent += StarPathSpeedBoostForceEnded;

        if (armComponent.axeComponent != null)
        {
            armComponent.axeComponent.AttackComboChangedEvent -= AttackComboChanged;
            armComponent.axeComponent.AttackComboChangedEvent += AttackComboChanged;

            armComponent.axeComponent.DeclareAttackStateEvent -= SetbCanAction;
            armComponent.axeComponent.DeclareAttackStateEvent += SetbCanAction;

            armComponent.axeComponent.AttackEvent -= attackComponent.Attack;
            armComponent.axeComponent.AttackEvent += attackComponent.Attack;

            armComponent.axeComponent.SwingStartedEvent -= attackComponent.PlaySwingPunch;
            armComponent.axeComponent.SwingStartedEvent += attackComponent.PlaySwingPunch;

            attackComponent.AttackSuccessEvent -= armComponent.axeComponent.DecreaseDurability;
            attackComponent.AttackSuccessEvent += armComponent.axeComponent.DecreaseDurability;

            attackComponent.ShockWaveOnlyHitEvent -= armComponent.axeComponent.DecreaseDurabilityWithoutCombo;
            attackComponent.ShockWaveOnlyHitEvent += armComponent.axeComponent.DecreaseDurabilityWithoutCombo;

            healthComponent.StaminaIsEmptyEvent -= StaminaIsEmpty;
            healthComponent.StaminaIsEmptyEvent += StaminaIsEmpty;

            armComponent.axeComponent.DeclareCanSwapEvent -= SetbCanRotate;
            armComponent.axeComponent.DeclareCanSwapEvent += SetbCanRotate;
        }
    }

    private void ReleaseEvents()
    {
        if (attackComponent != null)
        {
            attackComponent.TreeDetectedEvent -= TreeDetected;
            attackComponent.TreeDetectionClearedEvent -= TreeDetectionCleared;
            attackComponent.WhirlwindStrikeEvent -= StartWhirlwindSpin;
        }

        if (healthComponent != null)
            healthComponent.RestAreaStateChangedEvent -= RestAreaStateChanged;

        if (inputManager != null && inputManager.inputReader != null)
            inputManager.inputReader.DashKeyPressedEvent -= OnDashKeyPressed;

        if (statComponent != null)
        {
            statComponent.HasteStartedEvent -= HasteStarted;
            statComponent.HasteEndedEvent -= HasteEnded;
            statComponent.SourceOfSpeedActivatedEvent -= SourceOfSpeedActivated;
            statComponent.SourceOfSpeedForceEndedEvent -= SourceOfSpeedForceEnded;
            statComponent.StarPathSpeedBoostActivatedEvent -= StarPathSpeedBoostActivated;
            statComponent.StarPathSpeedBoostForceEndedEvent -= StarPathSpeedBoostForceEnded;
        }

        if (armComponent != null && armComponent.axeComponent != null)
        {
            armComponent.axeComponent.AttackComboChangedEvent -= AttackComboChanged;
            armComponent.axeComponent.DeclareAttackStateEvent -= SetbCanAction;
            attackComponent.AttackSuccessEvent -= armComponent.axeComponent.DecreaseDurability;
            attackComponent.ShockWaveOnlyHitEvent -= armComponent.axeComponent.DecreaseDurabilityWithoutCombo;
            armComponent.axeComponent.AttackEvent -= attackComponent.Attack;
            armComponent.axeComponent.SwingStartedEvent -= attackComponent.PlaySwingPunch;
            healthComponent.StaminaIsEmptyEvent -= StaminaIsEmpty;
        }
    }

    private void TreeDetected()
    {
        TreeDetectedEvent?.Invoke();
    }

    private void TreeDetectionCleared()
    {
        TreeDetectionClearedEvent?.Invoke();
    }

    private void RestAreaStateChanged(bool _bInRestArea)
    {
        RestAreaStateChangedEvent?.Invoke(_bInRestArea);
    }

    private void UpdateFacingByAttackPoint()
    {
        // 대시 중에는 시작할 때 맞춘 대시 방향을 유지한다(TryStartDash).
        if (true == bFacingLocked || true == bWhirlwindSpinning || true == bDashing || 0f == Time.timeScale) return;
        if (null == attackComponent || false == bInDungeon || false == attackComponent.IsCursorEnabled) return;

        FaceAttackPoint();
    }

    /// <summary>
    /// 조준이 꺼진 상태에서 스프라이트 방향 잠금(넉백)이나 회전 베기가 끝났을 때, 스프라이트를 조준점 쪽으로 한 번 맞춘다.
    ///
    /// 팔(ArmComponent)은 조준이 꺼져 있어도 항상 조준점을 따라가지만, 스프라이트는 조준이 켜져 있을 때만
    /// UpdateFacingByAttackPoint로 따라간다. 넉백/회전 베기로 스프라이트가 멈춰 있는 동안 조준점이 움직였고
    /// (그동안 조준은 켜져 있다), 잠금이 풀리기 전에 귀환으로 조준이 꺼지면 스프라이트는 잠기기 전 방향에 남고
    /// 팔만 조준점으로 돌아가 목이 꺾인 것처럼 보였다. 조준이 꺼진 뒤엔 조준점이 더 움직이지 않으므로 한 번이면 된다.
    /// 조준이 켜져 있으면 다음 UpdateFacingByAttackPoint가 맞춰 주므로 여기서는 하지 않는다.
    /// </summary>
    private void SyncFacingWhileAimDisabled()
    {
        if (true == bFacingLocked || true == bWhirlwindSpinning || true == bDead) return;
        if (null == attackComponent || false == bInDungeon || true == bAxeDeposited || true == attackComponent.IsCursorEnabled) return;

        FaceAttackPoint();
    }

    private void FaceAttackPoint()
    {
        Transform attackTarget = attackComponent.GetAttackPointTransform();
        if (null == attackTarget) return;

        // 왼쪽 스틱만으로 플레이하는 동안에는 조준(아날로그 360°)과 스프라이트(8방향)가 갈라진다.
        // 그때만 AttackComponent가 스프라이트용 방향을 따로 넘겨준다. 0이면 예전처럼 조준 방향을 쓴다.
        // (자세한 이유는 AttackComponent.facingOverrideDirection 주석 참고)
        Vector2 dir = attackComponent.facingOverrideDirection;
        if (Vector2.zero == dir)
        {
            dir = (Vector2)attackTarget.position - (Vector2)transform.position;
        }

        SetFacingDirection(dir);
    }

    private void StartWhirlwindSpin()
    {
        // 넉백 중(bFacingLocked)에는 시작하지 않는다. 스윙 도중 넉백되면 타격 판정이 넉백 이후에 도착할 수 있다.
        if (true == bDead || true == bFacingLocked || null == characterVisualComponent || WhirlwindSpinDuration <= 0f) return;

        // 연출 도중 다시 발동되면 지금 보이는 각도에서 새로 한 바퀴를 시작한다.
        whirlwindSpinStartAngle = characterVisualComponent.CurrentFacingAngle;
        whirlwindSpinElapsed = 0f;
        bWhirlwindSpinning = true;
        armComponent.BeginWhirlwindSpin();
    }

    private void UpdateWhirlwindSpin()
    {
        if (false == bWhirlwindSpinning || 0f == Time.timeScale) return;

        whirlwindSpinElapsed += Time.deltaTime;
        float t = Mathf.Clamp01(whirlwindSpinElapsed / WhirlwindSpinDuration);
        float spinDegrees = 360f * t * Mathf.Sign(whirlwindSpinDirection);
        characterVisualComponent.SetFacingAngle(whirlwindSpinStartAngle + spinDegrees);
        armComponent.ApplyWhirlwindSpin(spinDegrees);

        if (t >= 1f)
        {
            StopWhirlwindSpin();

            // 회전 도중 귀환으로 조준이 꺼졌다면 스프라이트가 회전 시작 방향에 남는다(SyncFacingWhileAimDisabled 참고).
            SyncFacingWhileAimDisabled();
        }
    }

    private void StopWhirlwindSpin()
    {
        if (false == bWhirlwindSpinning) return;

        bWhirlwindSpinning = false;
        armComponent.EndWhirlwindSpin();
    }

    // 넉백 시 회전 베기 연출을 즉시 취소하고 스프라이트/팔을 회전 시작 전 방향으로 되돌린다.
    public void CancelWhirlwindSpin()
    {
        if (false == bWhirlwindSpinning) return;

        bWhirlwindSpinning = false;
        characterVisualComponent.SetFacingAngle(whirlwindSpinStartAngle);
        armComponent.CancelWhirlwindSpin();
    }

    private void ConnectAttackToArm()
    {
        armComponent.SetAttackTransform(attackComponent.GetAttackPointTransform());
        armComponent.SetMouseTransform(attackComponent.mouseTransform);
    }

    private void WeaponModeChanged(WeaponMode _currentMode)
    {
        WeaponModeChangedEvent?.Invoke(_currentMode);
        armComponent.WeaponModeChanged(_currentMode);
        bWhileSwing = false;
        attackComponent.SetbAttack(false);
        armComponent.axeComponent.SetbAttack(false);
        armComponent.rifleComponent.SetbAttack(false);
    }

    private void SetbCanAction(bool _isAttacking)
    {
        bWhileSwing = _isAttacking; // 도끼질 등 액션 중일 때 true
        attackComponent.SetbAttack(_isAttacking);
        UpdateFacingByAttackPoint();

        // 공격 키(도끼 스윙 시작)를 감지한 시점에 드론을 활성화한다. 스윙이 연속되면 그때마다
        // 지속시간이 다시 갱신된다.
        if (_isAttacking)
        {
            ActivateDrones();
        }
    }

    private void SetbCanRotate(bool _bCanRotate)
    {
        bCanRotate = _bCanRotate;
        attackComponent.SetbCanRotate(_bCanRotate);
    }

    private void StaminaIsEmpty()
    {
        if (bDead) return; // MagmaForest 용암 지형에서 DecreaseStamina/ApplyEnvironmentalStaminaDrain가 같은 프레임에 중복 발화하는 것을 방지

        // 도끼를 맡긴 채 쓰러지면 던전 모습으로 되돌린 뒤 사망 연출을 낸다(무기는 바로 아래에서 꺼진다).
        EndAxeDeposit();

        stateMachine.ChangeState<DeadState>();
        armComponent.SetActivate(false);
        attackComponent.SetEnable(false);
        DeactivateDrones(); // 쓰러진 뒤에도 지속시간이 남은 드론이 계속 레이저를 쏘지 않도록 공격만 끝낸다(따라다니기는 유지)
        SetDronesPoweredDown(true); // 호버를 낮추고 흔들림을 줄여 사망 연출과 톤을 맞춘다(ResetStatus에서 되살린다)
        // 날던 부메랑은 귀환 확정 때처럼 그 자리에서 줄어들며 사라지게 한다. 예전엔 쓰러진 뒤에도 끝까지 날며 나무를 베어
        // 결과 창 벌목 수가 늘었다. 새 발사는 bDead가 막고, 다시 하기(ResetStatus) · 다음 입장(SetWhereIsCharacter)이 잠금을 푼다.
        DismissBoomerangsWithShrink();
        // 사망 애니메이션은 방향이 바뀌면 처음 프레임부터 다시 재생되므로(CharacterAnimator), 회전 베기 도중
        // 쓰러지면 회전이 방향을 계속 바꿔 쓰러지는 연출이 여러 번 재시작된다. 여기서 회전을 끊는다.
        StopWhirlwindSpin();
        ClearTreeHeatInvulnerable(); // 쓰러진 캐릭터가 깜빡이지 않게
        characterVisualComponent.CharacterIsDead(true);
        // 이동속도 버프 타이머는 계속 돌지만 쓰러진 캐릭터 주변에 바람 연출이 남지 않게 바로 끈다.
        characterVisualComponent.StopHaste(true);
        characterVisualComponent.PlayDeathFlash(GetArmFlashRenderer());
        CameraMoveController.Instance?.ShakeCamera(5f, 0.3f);
        CameraMoveController.Instance?.ZoomCamera(1.05f, 0.08f, 0.05f, 0.15f);
        PostProcessSettingsApplier.Instance?.PlayDeathChromaticAberrationPulse();

        // 스태미너가 다 닳아 쓰러지는 순간
        Rumble.Play(EHapticEvent.StaminaDeath);

        bDead = true;
        healthComponent.SetStaminaDecrease(false);
        // 숲의 남은 공격이 쓰러진 뒤에 나무를 쓰러뜨리지 않게 막는다(InDungeonObjectManager.FreezeTreesForRunEnd).
        DeathStartedEvent?.Invoke();

        // 아이템 감지(UpdateItemDetection)를 여기서 꺼야 한다. 이 루프는 bDead를 보지 않고
        // bCanAcquiredItem만 확인하는데, 차량 귀환 경로는 HandleGameEnd()가 DisableAttackComponent()로
        // 이 값을 꺼주는 반면 사망 경로에는 그 처리가 없었다.
        //
        // 그대로 두면 사망 후에도 0.2초(itemDetectionInterval)마다 주변 원목에 SetSuckTarget이 걸리고,
        // LogItem.UpdateSucking이 character.bDead를 보고 곧바로 Dropped로 되돌리면서 Shiny/보석 아우라
        // 연출을 매번 다시 재생한다(초당 5회). 결과창이 뜰 때까지 시체 주변 원목이 계속 깜빡인다.
        //
        // 다음 던전 진입 시 SetWhereIsCharacter(true)가 다시 true로 되돌리므로 복구 경로는 기존과 같다.
        bCanAcquiredItem = false;

        inputManager.PauseMove(true);

        // 여기서부터 결과창까지는 되돌릴 수 없는 구간이므로 ESC를 막는다.
        //
        // 차량을 타고 귀환하는 경로는 InDungeonProductionManager.CharacterRideRoutine()이 ESC를
        // 잠근 채 결과창까지 이어지는데, 사망 경로는 그 코루틴을 타지 않아 잠금이 아예 없었다.
        // 그래서 사망 결과창(UIView_Result는 bCloseableByESC = false라 뎁스 스택에도 없다) 위로
        // 일시정지 메뉴가 그대로 열렸고, 그 메뉴가 닫히면서 SetInputMode(Gameplay)/PauseMove(false)가
        // 결과창이 걸어둔 UI 모드와 이동 잠금을 덮어썼다.
        //
        // 해제 시점은 차량 경로와 동일하다. 결과창의 귀가/재도전 어느 쪽을 눌러도
        // InDungeonProductionManager.CameraDownIsEnd()가 풀어준다.
        inputManager.PauseESCKey(true);

        // 상호작용 키도 같이 잠근다. 예전엔 이동/ESC만 잠가서, 차량 트리거 안에서 쓰러진 시체가
        // 결과창이 뜨기 전 1.5초 동안 차량과 상호작용해 귀환 경고창을 띄울 수 있었다.
        //
        // PauseInteractKey는 카운터이므로 해제와 짝이 맞아야 한다. 해제 지점은 차량 귀환 잠금
        // (InDungeonObjectManager.HandleGameEnd)과 동일하다 - 다음 원정 진입의 StaminaDecreaseCoroutine 끝,
        // 또는 마을 도착 시 InDungeonSystem.PopupUIGoUPCoroutine의 귀환 분기. 그쪽은 원정당 한 번의
        // 잠금만 상쇄하므로, "사망과 귀환 확정 중 하나만 일어난다"는 전제가 필요하고 그 전제는
        // InDungeonObjectManager.RunEndState가 보장한다.
        inputManager.PauseInteractKey(true);

        StartCoroutine(StaminaIsEmptyRoutine());
    }

    private System.Collections.IEnumerator StaminaIsEmptyRoutine()
    {
        yield return new WaitForSeconds(0.5f);
        StaminaIsEmptyEvent?.Invoke();
    }

    private void UpdateItemAcquireBounce(float _deltaTime)
    {
        bool bHandoffBouncing = axeHandoffBounceTime < axeHandoffBounceDuration;
        if (bHandoffBouncing) axeHandoffBounceTime += _deltaTime;
        UpdateHeldAxeHandoffBounce();

        if (characterVisualObjects == null) return;

        bool bItemBouncing = itemAcquireBounceTime < ITEM_ACQUIRE_BOUNCE_DURATION;

        if (false == bItemBouncing && false == bHandoffBouncing)
        {
            if (characterVisualObjects.transform.localScale != characterVisualObjectsOriginalScale)
                characterVisualObjects.transform.localScale = characterVisualObjectsOriginalScale;
            return;
        }

        float stretchX = 1f;
        float stretchY = 1f;

        if (bItemBouncing)
        {
            itemAcquireBounceTime += _deltaTime;
            float t = itemAcquireBounceTime / ITEM_ACQUIRE_BOUNCE_DURATION;

            // 쫀득함(Squash & Stretch) 연출: 감쇠 진동 곡선(Damped Sine Wave). OffroadContainer.UpdateBounce와 동일한 방식.
            float curve = Mathf.Sin(t * Mathf.PI * 3f) * (1f - t) * 0.3f;
            stretchX += curve;
            stretchY -= curve;
        }

        // 모루에 도끼를 던지거나 돌려받을 때의 뽀잉. 아이템 뽀잉과 겹치면 더한다.
        if (bHandoffBouncing)
        {
            float spring = AxeHandoffSpring(axeHandoffBounceTime, axeHandoffBounceDuration) * axeHandoffBounceAmplitude;
            stretchX += spring;
            stretchY -= spring;
        }

        characterVisualObjects.transform.localScale = new Vector3(
            characterVisualObjectsOriginalScale.x * stretchX,
            characterVisualObjectsOriginalScale.y * stretchY,
            characterVisualObjectsOriginalScale.z);
    }

    // ===== 모루 도끼 주고받기 뽀잉 =====
    // 수치는 모루(RepairBox) 인스펙터에서 넘어온다. 모루의 뽀잉과 같은 감쇠 스프링(처음엔 옆으로 눌리고 이어서 위로 늘어난다).
    private float axeHandoffBounceTime = float.MaxValue;
    private float axeHandoffBounceDuration = 0f;
    private float axeHandoffBounceAmplitude = 0f;
    private float axeHandoffBounceFrequency = 22f;
    private float axeHandoffBounceDamping = 6f;
    private float heldAxeBounceAmplitude = 0f;
    private Transform heldAxeBounceTransform;
    private Vector3 heldAxeBounceBaseScale = Vector3.one;

    /// <summary>
    /// 모루에 도끼를 던질 때·돌려받을 때 캐릭터 그림(발밑 기준)을 뽀잉시킨다.
    /// _heldAxeAmplitude가 0보다 크면 손에 든 도끼 그림도 따로 뽀잉한다(돌려받는 순간).
    /// </summary>
    public void PlayAxeHandoffBounce(float _duration, float _amplitude, float _frequency, float _damping, float _heldAxeAmplitude)
    {
        if (_duration <= 0f) return;

        axeHandoffBounceTime = 0f;
        axeHandoffBounceDuration = _duration;
        axeHandoffBounceAmplitude = _amplitude;
        axeHandoffBounceFrequency = _frequency;
        axeHandoffBounceDamping = _damping;

        RestoreHeldAxeBounceScale();
        heldAxeBounceAmplitude = _heldAxeAmplitude;
        if (_heldAxeAmplitude > 0f)
        {
            SpriteRenderer weaponRenderer = armComponent != null ? armComponent.currentWeapon?.spriteRenderer : null;
            if (weaponRenderer != null)
            {
                heldAxeBounceTransform = weaponRenderer.transform;
                heldAxeBounceBaseScale = heldAxeBounceTransform.localScale;
            }
        }
    }

    private float AxeHandoffSpring(float _elapsed, float _duration)
    {
        float t = _duration > 0f ? Mathf.Clamp01(_elapsed / _duration) : 1f;
        return t < 1f ? Mathf.Exp(-axeHandoffBounceDamping * t) * Mathf.Sin(axeHandoffBounceFrequency * t) : 0f;
    }

    // 손에 든 도끼 그림의 뽀잉. 캐릭터 그림 뽀잉과 같은 시간축을 쓰고, 끝나면 원래 크기로 돌린다.
    private void UpdateHeldAxeHandoffBounce()
    {
        if (heldAxeBounceTransform == null) return;

        if (axeHandoffBounceTime >= axeHandoffBounceDuration)
        {
            RestoreHeldAxeBounceScale();
            return;
        }

        float spring = AxeHandoffSpring(axeHandoffBounceTime, axeHandoffBounceDuration) * heldAxeBounceAmplitude;
        heldAxeBounceTransform.localScale = new Vector3(
            heldAxeBounceBaseScale.x * (1f + spring),
            heldAxeBounceBaseScale.y * (1f - spring),
            heldAxeBounceBaseScale.z);
    }

    private void RestoreHeldAxeBounceScale()
    {
        if (heldAxeBounceTransform == null) return;

        heldAxeBounceTransform.localScale = heldAxeBounceBaseScale;
        heldAxeBounceTransform = null;
    }

    private void UpdateItemDetection()
    {
        if (bCanAcquiredItem == false) return;

        float finalRadius = itemSensorRadius * statComponent.pickupRangeMultiplier;
        itemDetector.Tick(Time.fixedDeltaTime, itemDetectionInterval, finalRadius, onItemsDetectedHandler);
    }

    /// <summary>
    /// 화면 안에서 해당 종류의 먹을 수 있는 원목 중 가장 가까운 것. 인벤토리 교체(Tab)가 실행 직전에 묻는다 -
    /// 하나도 없으면 슬롯만 버리는 꼴이라 교체를 실행하지 않는다. 걷다가 흡입 반경을 벗어난 정도는 여기 걸리지 않는다
    /// (화면 크기까지 본다). 없으면 null.
    /// </summary>
    public LogItem FindNearestAcquirableLog(TreeType _treeType, LogState _logState)
    {
        if (bCanAcquiredItem == false || itemDetector == null) return null;

        float pickupRadius = itemSensorRadius * (statComponent != null ? statComponent.pickupRangeMultiplier : 1f);
        float searchRadius = Mathf.Max(CameraBoundsUtil.GetReferenceHalfDiagonal(), pickupRadius);

        return itemDetector.FindNearestAcquirableLog(searchRadius, _treeType, _logState);
    }

    /// <summary>
    /// 지정한 원목을 지금 당장 끌어온다. 인벤토리 교체(Tab)가 슬롯을 비운 직후 부른다.
    ///
    /// 교체 제안은 마지막으로 거절된 뒤 0.5초까지 떠 있어서, 걷는 중에 누르면 제안을 띄운 원목이 이미 흡입 반경 밖일
    /// 수 있다. 그때 다음 감지 틱을 기다리면 비운 칸을 반경 안의 다른 원목이 가져간다("자작을 띄웠는데 소나무가
    /// 들어옴"). 그래서 반경과 무관하게 <b>같은 프레임에</b> 흡입을 건다. 흡입이 시작되는 순간 그 원목이 빈 칸을
    /// 예약하므로(CanAcquired → reservedItems) 다른 원목이 끼어들 수 없다. 평소 흡입 규칙(수종 개량, 공간 판정)을
    /// 그대로 탄다.
    /// </summary>
    public bool SuckLogNow(LogItem _logItem)
    {
        if (bCanAcquiredItem == false || _logItem == null) return false;

        _logItem.SetSuckTarget(transform);
        return _logItem.MoveState == ItemMoveState.Sucking;
    }

    /// <summary>
    /// 이번 감지 틱에 걸린 아이템 전부를 한 번에 받아, <b>비싼 원목부터</b> 흡입을 건다.
    ///
    /// SetSuckTarget은 그 자리에서 인벤토리 공간을 묻고(CanAcquired) 통과하면 슬롯을 예약해버리는
    /// 선착순이다. 감지된 순서대로 그냥 돌리면 빈 슬롯이 하나 남았을 때 그 칸을 누가 가져갈지가
    /// CollisionSystem이 훑은 순서에 달리게 되므로, 흡입을 걸기 전에 가치 순으로 줄을 세운다.
    ///
    /// "수종 개량" 특성이 흡입 직전에 수종을 올려주므로, 줄을 세우는 기준은 바닥에 보이는 수종이
    /// 아니라 <b>개량까지 끝난 뒤 실제로 담길 수종</b>이다(ItemDetector.SortByPickupPriority가
    /// 같은 판정을 미리 물어본다). 수종을 실제로 바꾸는 건 여전히 흡입이 확정된 원목 하나뿐이다.
    /// </summary>
    private void OnItemsDetected(List<IStaticCollidable> _detectedItems)
    {
        using var _profile = PickupProfilerMarkers.DetectTick.Auto();

        ItemDetector.SortByPickupPriority(_detectedItems);

        // 이 루프 전체를 한 묶음으로 표시한다. 인벤토리가 공간 판정용 스냅샷을 원목마다 새로 만들지 않고
        // 이어 쓰게 해, 흡입 반경이 화면 전체일 때 수백 개를 판정하는 비용을 줄인다(결과는 같다 - LogAcquireBatch 참고).
        LogAcquireBatch.Begin();
        try
        {
            for (int i = 0; i < _detectedItems.Count; i++)
            {
                if (_detectedItems[i] is Item item)
                {
                    item.SetSuckTarget(transform);
                }
            }
        }
        finally
        {
            LogAcquireBatch.End();
        }
    }

    /// <summary>
    /// "원목 보험 증서" 성장 단계(1~3, 0이면 미보유). 씬 진입 때와, 마을에서 프레스티지로 단계가 바뀔 때 GameInstaller가 부른다.
    /// 단계에 맞춰 저장 횟수·충전 쿨타임을 바꾸고 가득 채운다 - 새 판은 가득 찬 상태로 시작하는데,
    /// SetWhereIsCharacter의 Refill은 이전 단계 기준이라 III단계로 처음 들어오면 2칸 중 1칸만 찬 채로 시작한다.
    /// </summary>
    public void SetDashTier(int _tier)
    {
        dashTier = Mathf.Clamp(_tier, 0, 3);

        dashCharge.Configure(GetDashMaxCharges(), GetDashRechargePerSecond());
        dashCharge.Refill();
        dashCharge.SetUnlocked(dashTier > 0 || 0 < runDashMaxCharges);
    }

    /// <summary>
    /// [로그라이크] 이동속도 증가 패시브가 주는 대쉬(기획서 v2.7 6-3: III 1개, V 2개, 개당 쿨타임). _maxCharges가 0이면 덮어쓰기를 풀고
    /// 전리품 단계(SetDashTier) 값으로 돌아간다. 개수가 늘면 늘어난 칸은 쿨타임만큼 이어서 차오른다(DashCharge.Configure).
    /// </summary>
    public void SetDashForRun(int _maxCharges, float _rechargeSeconds)
    {
        int maxCharges = Mathf.Max(0, _maxCharges);
        if (maxCharges == runDashMaxCharges && Mathf.Approximately(_rechargeSeconds, runDashRechargeSeconds)) return;

        runDashMaxCharges = maxCharges;
        runDashRechargeSeconds = _rechargeSeconds;

        dashCharge.Configure(GetDashMaxCharges(), GetDashRechargePerSecond());
        dashCharge.SetUnlocked(0 < runDashMaxCharges || 0 < dashTier);
    }

    /// <summary>
    /// [로그라이크] 시간이 흐르지 않는 단계(카드 선택) 동안 대시 충전을 멈춘다. 본편은 부르지 않는다.
    /// </summary>
    public void SetDashRechargePaused(bool _bPaused)
    {
        bDashRechargePaused = _bPaused;
    }

    // 성장 단계 값 + 특성 보너스. 미보유(0단계)일 때는 I단계 값을 쓴다(쓸 수는 없지만 HUD가 읽을 값은 있어야 한다).
    // 로그라이크에서 패시브 대쉬를 받았으면 그 값을 쓴다(SetDashForRun).
    private int GetDashMaxCharges()
    {
        if (0 < runDashMaxCharges) return runDashMaxCharges;

        int tierMaxCharges = (3 == dashTier) ? dashTier3MaxCharges : (2 == dashTier) ? dashTier2MaxCharges : dashTier1MaxCharges;
        return tierMaxCharges + statComponent.dashMaxChargesBonus;
    }

    private float GetDashRechargePerSecond()
    {
        if (0 < runDashMaxCharges) return 0f < runDashRechargeSeconds ? 1f / runDashRechargeSeconds : 0f;

        float tierRechargeSeconds = (3 == dashTier) ? dashTier3RechargeSeconds : (2 == dashTier) ? dashTier2RechargeSeconds : dashTier1RechargeSeconds;
        float tierPerSecond = (0f < tierRechargeSeconds) ? 1f / tierRechargeSeconds : 0f;
        return tierPerSecond + statComponent.dashRechargePerSecondBonus;
    }

    /// <summary>
    /// 대시 키 입력. 여기서 바로 시작하지 않고 다음 물리 틱(FixedUpdate)으로 미룬다.
    ///
    /// 대시 방향은 이동 입력(ctx.moveInput)을 보는데, 패드 이동은 InputManager.Update의 폴링으로 들어오고
    /// 대시 키는 그보다 먼저 Input System 콜백으로 들어온다. 그 자리에서 시작하면 같은 프레임에 함께 누른
    /// 이동이 아직 반영되지 않아, 스틱을 밀면서 눌러도 바라보던 방향으로 나간다. 물리 틱은 다음 프레임의 Update보다
    /// 앞이자 이번 프레임의 Update보다 뒤라, 미루면 이번 프레임의 이동 입력이 모두 반영된 뒤에 방향을 정한다.
    /// </summary>
    private void OnDashKeyPressed()
    {
        bDashRequested = true;
        dashRequestTime = Time.realtimeSinceStartup;
    }

    private void ProcessDashRequest()
    {
        if (false == bDashRequested) return;
        bDashRequested = false;

        if (DashRequestLifetime < Time.realtimeSinceStartup - dashRequestTime) return;

        TryStartDash();
    }

    /// <summary>
    /// 대시를 시작한다. 쓸 수 없는 상황이면 아무 일도 하지 않는다(충전 횟수도 소모하지 않는다).
    ///
    /// 방향: 이동 입력이 있으면 이동하는 방향(바라보는 방향과 무관), 없으면 바라보는 방향.
    /// 거리: dashDistanceTiles칸. 아이소메트릭 대각선(그리드 축) 방향으로 정확히 그 칸 수이고, 공격 범위와 같은
    ///       등각 거리(세로 2배)로 재므로 다른 방향도 같은 거리만큼 간다.
    /// 횟수: 한 번에 1회를 소모한다. 성장 단계의 충전 쿨타임마다 1회씩 다시 차고, 단계의 저장 횟수까지 모아 둔다.
    /// 대시는 이동만 한다(공격 판정 없음).
    /// </summary>
    private void TryStartDash()
    {
        if (false == dashCharge.bUnlocked || bDead || bRide) return;
        if (false == gameObject.activeInHierarchy) return;

        // 던전: 귀환 확정·경고창·입장 연출처럼 조작을 넘겨받지 않은 구간은 리셋 중이거나 조준이 꺼져 있다.
        // 마을은 조준을 쓰지 않고(커서가 늘 꺼져 있다) bWhileReset은 ResetStatus 뒤 다음 던전의 ActivateCharacter에서야 풀려 마을에서는 켜진 채 남을 수 있으므로 보지 않는다.
        // 마을의 출발·도착·메인 메뉴 연출은 이동 잠금(IsMovePaused)과 탑승(bRide)으로 막힌다.
        // 도끼를 맡긴 동안은 조준이 꺼져 있으므로, 맡기기 전에 조작 중이었는지(경고창 등이 끼어들면 그대로 기록된다)로 대신 본다.
        if (bInDungeon && (bWhileReset || null == attackComponent
            || (bAxeDeposited ? false == bAxeReturnRestoresControl : false == attackComponent.IsCursorEnabled))) return;
        if (inputManager.IsMovePaused) return;

        // 키를 누른 순간에는 게임플레이였어도, 시작은 다음 물리 틱이라 그 사이 UI 화면이 열렸을 수 있다.
        if (EInputMode.Gameplay != inputManager.CurrentInputMode) return;

        if (false == dashCharge.HasCharge) return;
        if (false == stateMachine.IsState<IdleState>() && false == stateMachine.IsState<RunState>()) return;

        Vector2 dashDirection = GetDashDirection();
        float dashWorldDistance = GetDashWorldDistance(dashDirection);

        dashCharge.TryConsume();

        // 대시하는 동안은 조준점이 아니라 대시 방향을 바라본다(UpdateFacingByAttackPoint 참고). 팔(도끼)도 같은 쪽을 본다.
        bDashing = true;
        SetFacingDirection(dashDirection);
        armComponent.SetAimOverride(dashDirection);
        // 대시 중에는 도끼를 새로 휘두르지 않는다(AxeComponent.SetBlockedByDash 참고).
        armComponent.axeComponent.SetBlockedByDash(true);

        stateMachine.GetState<DashState>().Setup(dashDirection, dashWorldDistance, dashDuration);
        // 박차기 먼지는 움직이기 전 발밑(대시 시작 위치)에서 재생한다.
        characterVisualComponent.PlayDashKickoff(dashDirection, dashWorldDistance, dashDuration);
        // 음원은 앞의 무음/빌드업을 잘라 두어(Dash_Clip) 대시가 끝날 무렵 휙 소리가 가장 커진다.
        Sound.Play(SoundID.SFXDashWoosh, transform.position);
        // 잔상은 시작 위치에서 한 장, 이후 대시가 끝날 때까지 일정 간격마다 한 장씩 남긴다.
        characterVisualComponent.StartDashAfterimages(dashAfterimageMaterial, dashAfterimageColor, dashAfterimageInterval,
            dashAfterimageFadeDuration, dashAfterimageStartAlpha, dashDuration);
        stateMachine.ChangeState<DashState>();
    }

    private Vector2 GetDashDirection()
    {
        Vector2 moveInput = ctx.moveInput;
        if (0.0001f < moveInput.sqrMagnitude)
        {
            // RunState.ApplyMovement와 같은 등각 변환 - 실제로 걸어가던 방향 그대로 나간다.
            Vector2 moveDir = RunState.GetIsometricVector(moveInput);
            if (0.0001f < moveDir.sqrMagnitude) return moveDir.normalized;
        }

        // 회전 베기 연출 중에는 스프라이트 각도가 한 바퀴 도는 도중의 값이다. 연출이 끝나면 돌아갈
        // 원래 방향(회전 시작 각도)을 바라보는 방향으로 본다.
        float facingAngle = bWhirlwindSpinning ? whirlwindSpinStartAngle : characterVisualComponent.CurrentFacingAngle;
        float facingRad = facingAngle * Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(facingRad), Mathf.Sin(facingRad));
    }

    /// <summary>
    /// 대시 칸 수를 이 방향의 월드 거리로 바꾼다. 1칸은 그리드 축으로 한 칸(화면상 아이소메트릭 대각선) 옮긴
    /// 등각 거리다. 그래서 대각선으로는 정확히 그 칸 수만큼 가고, 다른 방향도 같은 등각 거리만큼 간다.
    /// (타일 가로폭을 1칸으로 잡으면 대각선 한 칸이 약 0.71칸이라, 3칸 설정으로 대각선 4칸 넘게 갔다)
    /// </summary>
    private float GetDashWorldDistance(Vector2 _direction)
    {
        float cellStep = GetDashCellStep();

        float isoLength = Mathf.Sqrt(GetIsometricDistSq(_direction, Vector2.zero));
        if (0.0001f >= isoLength) return 0f;

        return dashDistanceTiles * cellStep / isoLength;
    }

    /// <summary>
    /// 그리드 축으로 한 칸의 등각 거리. 던전은 TileMapGenerator(ctx.tilemapDataProvider)로 잰다.
    /// 마을에서는 그 Grid가 던전 씬과 함께 사라져(또는 아직 만들어지지 않아) 잴 수 없으므로, 마을의 실제 타일맵
    /// (sceneTilemapDataProvider, 칸 크기가 던전과 같다)으로 잰다. 그래야 마을에서도 던전과 같은 칸 수만큼 간다.
    /// </summary>
    private float GetDashCellStep()
    {
        float cellStep = GetCellStep(ctx.tilemapDataProvider);
        if (0.0001f >= cellStep) cellStep = GetCellStep(sceneTilemapDataProvider);
        if (0.0001f >= cellStep) cellStep = 1f;
        return cellStep;
    }

    private static float GetCellStep(ITilemapDataProvider _tilemap)
    {
        if (null == _tilemap) return 0f;
        return Mathf.Sqrt(GetIsometricDistSq(_tilemap.CellToWorld(new Vector3Int(1, 0, 0)), _tilemap.CellToWorld(Vector3Int.zero)));
    }

    /// <summary>DashState.Exit가 부른다. 어떤 이유로 끝나든 한 번만 불린다.</summary>
    public void OnDashFinished()
    {
        bDashing = false;

        // 팔은 다시 조준점을 따라간다(보간으로 부드럽게 돌아간다). 버튼을 누르고 있었다면 다음 프레임에 이어서 휘두른다.
        armComponent.ClearAimOverride();
        armComponent.axeComponent.SetBlockedByDash(false);

        // 멈춘 자리를 알려 이동 중 잔먼지 생성을 멈춘다(벽에 막혀 일찍 끝난 경우 포함).
        characterVisualComponent.FinishDashKickoff();
        // 잔상도 더 찍지 않는다. 이미 남긴 잔상은 끝까지 사라진다.
        characterVisualComponent.StopDashAfterimages();
    }

    private void UpdateTreeBoomerang()
    {
        // bWhileReset은 던전 입장 직후(ResetStatus)부터 카메라 연출이 끝나 실제로 조작 가능해지는
        // 시점(ActivateCharacter)까지 true로 유지된다. 이 동안엔 아직 캐릭터를 움직일 수 없는데도
        // 부메랑이 먼저 발사되고 있었으므로, 같은 조건으로 막는다.
        // bBoomerangSystemPaused는 WarningUI가 떠 있는 동안이나 마을로 돌아가는 도중에 새로 발사되지
        // 않도록 막는다(PauseBoomerangs/DismissBoomerangsWithShrink에서 켜짐).
        if (bInDungeon == false || bDead || bWhileReset || bBoomerangSystemPaused || boomerangCreator == null) return;

        // "부메랑" 스킬을 찍어 boomerangCount(동시에 존재 가능한 부메랑 개수)가 1 이상이 되기 전에는
        // 아예 발사되지 않는다.
        if (statComponent.boomerangCount <= 0) return;

        // [로그라이크] 나무가 없을 때 쓸 마지막 이동 방향은 스캔 주기와 무관하게 매 틱 기록한다. 본편(false)은 기록하지 않는다.
        if (RunCombatOverrides.bBoomerangAimAtTrees) RecordBoomerangMoveDirection();

        boomerangCooldownTimer -= Time.fixedDeltaTime;

        treeScanTimer += Time.fixedDeltaTime;
        if (treeScanTimer < treeDetectionInterval) return;
        treeScanTimer = 0f;

        if (boomerangCooldownTimer > 0f) return;
        if (activeBoomerangTargets.Count >= statComponent.boomerangCount) return;

        // [로그라이크] 기획서 v2.7 6-1 - 나무가 다 노려졌거나 없어도 던진다(ThrowBoomerangForRun 참고).
        if (RunCombatOverrides.bBoomerangAimAtTrees)
        {
            ThrowBoomerangForRun();
            return;
        }

        ITreeObj nearestTree = FindNearestTree();
        if (nearestTree == null) return;

        ThrowBoomerangAt(nearestTree);
    }

    private ITreeObj FindNearestTree()
    {
        if (CollisionSystem.Instance == null) return null;

        CollisionSystem.Instance.GetCollidablesInRadius(transform.position, treeSensorRadius, treeLayer.value, treeScanResults);

        ITreeObj nearest = null;
        float nearestIsoSqr = float.MaxValue;
        Vector2 myPos = transform.position;

        for (int i = 0; i < treeScanResults.Count; i++)
        {
            // 이미 다른 부메랑이 향하고 있는 나무는 제외해서, 동시에 여러 개가 날아갈 때 서로
            // 다른 나무를 노리도록 한다.
            // 묘목(bCanApplyDamage == false)은 어떤 상호작용도 받지 않으므로 부메랑 조준 대상에서도 뺀다.
            if (treeScanResults[i] is ITreeObj treeObj && !treeObj.bDead && !activeBoomerangTargets.Contains(treeObj)
                && ((treeObj as IDamageable)?.bCanApplyDamage ?? true))
            {
                // 순수 유클리드 거리로 고르면, 아이소메트릭 시점에서는 세로로 떨어진 나무가
                // 실제로 화면상 더 가까운 나무보다 먼저 뽑히는 경우가 있었다(세로 이동이 화면에서
                // 절반만큼만 보이므로). ShockWave.GetIsometricDistSq와 동일하게 세로 차이를
                // 2배로 가중해서 "실제로 가장 가까워 보이는" 나무를 고르도록 맞춘다.
                float isoSqr = GetIsometricDistSq(treeScanResults[i].Position, myPos);
                if (isoSqr < nearestIsoSqr)
                {
                    nearestIsoSqr = isoSqr;
                    nearest = treeObj;
                }
            }
        }

        return nearest;
    }

    private static float GetIsometricDistSq(Vector2 _a, Vector2 _b)
    {
        float dx = _a.x - _b.x;
        float dy = (_a.y - _b.y) * 2f;
        return dx * dx + dy * dy;
    }

    private void ThrowBoomerangAt(ITreeObj _tree)
    {
        Vector3 origin = transform.position;
        Vector3 dir = GetTreeTopPosition(_tree) - origin;
        if (dir.sqrMagnitude < 0.0001f) return;
        dir.Normalize();

        LaunchBoomerang(origin, dir, _tree);
    }

    // 정규화된 방향으로 부메랑 하나를 던진다. 본편(ThrowBoomerangAt)과 로그라이크 조준(ThrowBoomerangForRun)이 같이 쓴다.
    // _tree는 이 부메랑이 노리는 나무로 동시 발사 분배(activeBoomerangTargets)에 쓰이고, 로그라이크에서 나무 없이 던질 때만 null이다.
    private void LaunchBoomerang(Vector3 _origin, Vector3 _dir, ITreeObj _tree)
    {
        // "부메랑 사정거리" 스킬(boomerangMajorAxisRatio)을 타원 장축 비율로 그대로 전달한다.
        float maxDistance = CameraBoundsUtil.GetMaxDistanceToEdge(_dir, boomerangEdgePadding, statComponent.boomerangMajorAxisRatio);
        if (maxDistance <= 0.1f) return;

        activeBoomerangTargets.Add(_tree);

        // "과열 부메랑" 특성을 찍으면 과열 수치가 0이어도 항상 과열 부메랑으로 나간다.
        bool bIsOverheat = statComponent.bBoomerangOverheatBoost;

        if (onBoomerangFinishedHandler == null) onBoomerangFinishedHandler = OnBoomerangFinished;

        Boomerang thrownBoomerang = boomerangCreator.ThrowBoomerang(_origin, _dir, maxDistance, transform, onBoomerangFinishedHandler, bIsOverheat, true, overheatComponent);

        if (thrownBoomerang == null)
        {
            // Initialize가 아직 안 됐거나 풀 생성에 실패한 경우: 예약해둔 타겟팅을 되돌린다.
            activeBoomerangTargets.Remove(_tree);
            return;
        }

        // 완료 콜백이 읽을 문맥. 왕복은 Update에서 진행되므로 여기서 기록해도 콜백보다 항상 먼저다.
        thrownBoomerang.TargetTree = _tree;
        thrownBoomerang.LaunchedOverheat = bIsOverheat;
        activeBoomerangs.Add(thrownBoomerang);
    }

    // [로그라이크] 기획서 v2.7 6-1 부메랑 발사 방향. RunCombatOverrides.bBoomerangAimAtTrees일 때만 UpdateTreeBoomerang이 부른다.
    // 발사 주기·사거리·복귀는 본편과 같고 방향만 다르게 고른다.
    // - 나무가 있으면 가장 가까운 나무. 이미 다른 부메랑이 노리는 나무는 뒤로 미뤄 동시에 날아가는 부메랑끼리 서로 다른 나무로 나눈다.
    // - 나무보다 부메랑이 많으면 노리는 부메랑이 가장 적은 나무를 가까운 순으로 다시 노린다(가까운 나무부터 한 바퀴씩 돌려 나눔).
    //   본편은 이때 던지지 않는다.
    // - 나무가 하나도 없으면 마지막 이동 방향으로 던진다(조작 가능할 때만). 본편은 이때도 던지지 않는다.
    private void ThrowBoomerangForRun()
    {
        Vector3 origin = transform.position;
        ITreeObj tree = FindBoomerangTreeForRun();

        if (null != tree)
        {
            Vector3 treeDir = GetTreeTopPosition(tree) - origin;
            // 나무 꼭대기가 캐릭터와 겹칠 만큼 붙어 있으면 방향을 정할 수 없으므로 아래 이동 방향으로 던지되, 그 나무를 노린 것으로 센다.
            if (treeDir.sqrMagnitude >= 0.0001f)
            {
                LaunchBoomerang(origin, treeDir.normalized, tree);
                return;
            }
        }

        // 나무 없이 빈 방향으로 던지는 것은 조작할 수 있을 때(전투 중)만 한다. 카드 선택 · 웨이브 클리어 · 티어 전환 연출처럼
        // 조작이 잠긴 동안은 커서가 꺼져 있다(PauseCharacter, 대쉬와 같은 조건) - 그때는 본편처럼 던지지 않는다.
        if (null == tree && (null == attackComponent || false == attackComponent.IsCursorEnabled)) return;

        LaunchBoomerang(origin, GetBoomerangFallbackDirection(), tree);
    }

    // [로그라이크] 부메랑이 노릴 나무. 본편 FindNearestTree와 같은 반경(treeSensorRadius)·등각 거리(세로 2배)를 쓰고,
    // 유효성은 FindNearestTreeForDrone과 같은 기준(살아 있음, bCanApplyDamage, 풀로 돌아가 비활성화된 나무 제외)으로 거른다.
    // 노리는 부메랑 수가 적은 나무를 먼저, 같으면 가까운 나무를 고른다. 이미 노려진 나무만 남아도 null이 아니다.
    private ITreeObj FindBoomerangTreeForRun()
    {
        if (null == CollisionSystem.Instance) return null;

        CollisionSystem.Instance.GetCollidablesInRadius(transform.position, treeSensorRadius, treeLayer.value, treeScanResults);

        ITreeObj best = null;
        int bestClaimCount = int.MaxValue;
        float bestIsoSqr = float.MaxValue;
        Vector2 myPos = transform.position;

        for (int i = 0; i < treeScanResults.Count; i++)
        {
            if (treeScanResults[i] is not ITreeObj treeObj || treeObj.bDead) continue;

            // 묘목(그루터기에서 리셋된 나무 포함)은 공격할 수 없으므로 뺀다.
            if (false == ((treeObj as IDamageable)?.bCanApplyDamage ?? true)) continue;

            // 풀로 돌아간 나무는 CollisionSystem에 남아 검색되므로 비활성 오브젝트를 거른다(FindNearestTreeForDrone 참고).
            Transform treeTransform = treeObj.GetTransform();
            if (null == treeTransform || false == treeTransform.gameObject.activeInHierarchy) continue;

            int claimCount = CountBoomerangClaims(treeObj);
            float isoSqr = GetIsometricDistSq(treeScanResults[i].Position, myPos);

            if (claimCount < bestClaimCount || (claimCount == bestClaimCount && isoSqr < bestIsoSqr))
            {
                bestClaimCount = claimCount;
                bestIsoSqr = isoSqr;
                best = treeObj;
            }
        }

        return best;
    }

    // [로그라이크] 지금 날아가는 부메랑 중 이 나무를 노리는 수.
    private int CountBoomerangClaims(ITreeObj _tree)
    {
        int count = 0;
        for (int i = 0; i < activeBoomerangTargets.Count; i++)
        {
            if (activeBoomerangTargets[i] == _tree) count++;
        }
        return count;
    }

    // [로그라이크] 이동 입력이 있으면 RunState.ApplyMovement와 같은 등각 변환으로 실제 걷는 방향을 기록한다(GetDashDirection과 같은 기준).
    private void RecordBoomerangMoveDirection()
    {
        Vector2 moveInput = ctx.moveInput;
        if (0.0001f >= moveInput.sqrMagnitude) return;

        Vector2 moveDir = RunState.GetIsometricVector(moveInput);
        if (0.0001f < moveDir.sqrMagnitude) lastBoomerangMoveDirection = moveDir.normalized;
    }

    // [로그라이크] 나무가 없을 때의 발사 방향. 마지막 이동 방향, 아직 움직인 적이 없으면 바라보는 방향(GetDashDirection의 폴백과 같다).
    private Vector3 GetBoomerangFallbackDirection()
    {
        if (0.0001f < lastBoomerangMoveDirection.sqrMagnitude) return lastBoomerangMoveDirection;

        float facingAngle = bWhirlwindSpinning ? whirlwindSpinStartAngle : characterVisualComponent.CurrentFacingAngle;
        float facingRad = facingAngle * Mathf.Deg2Rad;
        return new Vector3(Mathf.Cos(facingRad), Mathf.Sin(facingRad), 0f);
    }

    // 부메랑 왕복이 끝나 풀로 돌아가기 직전에 1회 호출된다(예전의 발사별 클로저와 같은 처리).
    private void OnBoomerangFinished(Boomerang _boomerang)
    {
        activeBoomerangTargets.Remove(_boomerang.TargetTree);
        activeBoomerangs.Remove(_boomerang);
        // 과열 부메랑으로 발사되었다면 최종 쿨타임 감소(기본 50%)
        boomerangCooldownTimer = _boomerang.LaunchedOverheat ? statComponent.boomerangCooldown * statComponent.boomerangOverheatCooldownMul : statComponent.boomerangCooldown;
    }

    // 캐릭터가 죽거나 던전을 나가는 등 왕복이 끝나기 전에 상태를 리셋해야 할 때, 날아가고 있던
    // 부메랑을 전부 강제로 회수하고 추적 목록을 비운다.
    private void ClearActiveBoomerangs()
    {
        if (activeBoomerangs.Count > 0)
        {
            foreach (Boomerang boomerang in activeBoomerangs.ToArray())
            {
                boomerang?.ForceStop();
            }
        }

        activeBoomerangs.Clear();
        activeBoomerangTargets.Clear();
    }

    // WarningUI가 뜨는 동안 NPC/FlyingItem과 동일하게 부메랑도 그 자리에서 멈춘다. 새로 발사되는 것도
    // bBoomerangSystemPaused로 함께 막는다(InDungeonObjectManager.GameEnd에서 호출).
    public void PauseBoomerangs()
    {
        bBoomerangSystemPaused = true;

        for (int i = 0; i < activeBoomerangs.Count; i++)
        {
            activeBoomerangs[i]?.Pause();
        }
    }

    // WarningUI를 취소했을 때(계속 진행) 멈춰있던 부메랑을 그 자리에서 다시 이어서 움직이게 한다
    // (InDungeonObjectManager.AbortGameEnd에서 _bAbort == true일 때 호출).
    public void ResumeBoomerangs()
    {
        bBoomerangSystemPaused = false;

        for (int i = 0; i < activeBoomerangs.Count; i++)
        {
            activeBoomerangs[i]?.Resume();
        }
    }

    // 마을로 돌아가기가 확정됐을 때(InDungeonObjectManager.HandleGameEnd) 호출된다. 날아가던 부메랑들을
    // 즉시 없애는 대신 허공에서 스케일을 줄이며 사라지게 한다. bBoomerangSystemPaused는 계속 true로
    // 남겨서, 씬이 바뀌기 전까지 다시 발사되지 않게 막는다(다음 던전 입장 시 SetWhereIsCharacter(true)에서 해제).
    public void DismissBoomerangsWithShrink()
    {
        bBoomerangSystemPaused = true;

        for (int i = 0; i < activeBoomerangs.Count; i++)
        {
            activeBoomerangs[i]?.DismissWithShrink();
        }
    }

    // 나무 밑동(GetTransform)이 아니라 TreeVisualComponent의 topRoot(나무 윗부분, 잎이 있는 쪽) 방향의
    // 좌표를 구한다. 부메랑 조준과 드론 연쇄공격 LightningZap 경유점 계산이 함께 사용한다. topRoot가
    // 없는 나무(비주얼 컴포넌트 누락 등)는 기존처럼 트리 오브젝트 위치로 폴백한다.
    private Vector3 GetTreeTopPosition(ITreeObj _tree)
    {
        if (_tree is TreeObj treeObj && treeObj.treeVisualComponent != null)
        {
            return treeObj.treeVisualComponent.GetTopRootPosition();
        }

        return _tree.GetTransform().position;
    }

    // 던전에 입장할 때(또는 던전 내 리셋 시) statComponent.droneCount만큼 드론을 소환해 캐릭터 뒤에
    // 타원 대형으로 배치한다. "드론" 스킬을 찍지 않아 droneCount가 0이면 아무것도 소환되지 않는다.
    private void SpawnDrones()
    {
        if (droneCreator == null || statComponent == null) return;

        droneBehindDir = Vector2.down;
        droneBehindAngleDeg = 270f;

        for (int i = 0; i < statComponent.droneCount; i++)
        {
            Vector3 spawnOffset = GetDroneWedgeOffset(i, droneBehindDir);
            Transform droneCenter = centerTransform != null ? centerTransform : transform;
            Drone drone = droneCreator.SpawnDrone(droneCenter.position + spawnOffset, droneCenter);
            if (drone == null) continue;

            drone.SetFollowOffset(spawnOffset);
            drone.SetArrivalTolerance(droneArrivalTolerance);
            drone.SetHoverHeight(i == 0 ? droneCenterHoverHeight : 0f); // 꼭짓점(캐릭터 바로 뒤) 슬롯만 더 높이 띄운다
            drone.SetAttackPhaseOffset(i * droneAttackStaggerStep); // 꼭짓점 드론이 먼저, 양옆이 차례로 쏘는 계단식 사격 위상
            drone.SetRetargetCallback(RequestDroneRetarget);
            drone.SetChainAttackCallback(OnDroneChainAttack);
            drone.SetPriorityShotCallback(OnDronePriorityShot);
            if (PresentationLayer.VFX.EDroneLaserTint.Default != droneLaserTintForRun) drone.SetLaserTint(droneLaserTintForRun);
            activeDrones.Add(drone);

            // Town → Dungeon 진입은 캐릭터가 차량 탑승으로 비활성화된 채 SetupGameInstaller까지 오므로, 이 시점에 소환되는
            // 드론은 캐릭터와 함께 숨겨둔다. 캐릭터가 다시 켜질 때(OnEnable) 슬롯 스냅 + 스케일 인으로 함께 등장한다.
            if (!gameObject.activeInHierarchy)
            {
                drone.SetVisible(false);
            }
        }
    }

    // 캐릭터의 조준 방향(attackComponent의 공격 지점 - UpdateFacingByAttackPoint가 스프라이트 방향을
    // 갱신할 때 쓰는 것과 동일한 기준)을 추적해서 그 반대쪽("뒤")을 기준으로, 각 드론에게 배정된
    // 쐐기형 대형 슬롯을 매 프레임 다시 계산해 넘겨준다 - 그래서 캐릭터가 조준 방향을 바꾸면(이동
    // 여부와 무관하게) 대형 전체가 그 방향에 맞춰 자연스럽게 회전한다(Drone 쪽 SmoothDamp 가감속은
    // 그대로 유지). 조준 지점을 구할 수 없는 순간에는 마지막으로 유효했던 방향을 그대로 유지한다.
    private void UpdateDroneFormation()
    {
        if (activeDrones.Count == 0) return;

        // 목표 각도(조준 반대 방향)는 즉시 읽되, 실제 대형 각도는 MoveTowardsAngle로 서서히 돌린다.
        // 마우스 조준이 한 프레임에 반대편으로 넘어가도 슬롯이 캐릭터 반대쪽으로 점프하지 않고 타원 곡선을
        // 따라 회전하므로, 드론들이 캐릭터를 가로질러 긴 추격을 하거나 서로 뒤엉키는 일이 없다.
        Transform aimTarget = attackComponent != null ? attackComponent.GetAttackPointTransform() : null;
        float targetBehindAngleDeg = droneBehindAngleDeg;
        if (aimTarget != null)
        {
            Vector2 centerPos = centerTransform != null ? (Vector2)centerTransform.position : (Vector2)transform.position;
            Vector2 rawAimDir = (Vector2)aimTarget.position - centerPos;
            if (rawAimDir.sqrMagnitude > 0.0001f)
            {
                Vector2 targetBehindDir = -rawAimDir.normalized;
                targetBehindAngleDeg = Mathf.Atan2(targetBehindDir.y, targetBehindDir.x) * Mathf.Rad2Deg;
            }
        }

        droneBehindAngleDeg = Mathf.Repeat(Mathf.MoveTowardsAngle(droneBehindAngleDeg, targetBehindAngleDeg, droneFormationTurnSpeed * Time.deltaTime), 360f);
        float behindRad = droneBehindAngleDeg * Mathf.Deg2Rad;
        droneBehindDir = new Vector2(Mathf.Cos(behindRad), Mathf.Sin(behindRad));

        Vector2 aimDir = -droneBehindDir; // 대형은 "뒤" 기준, 드론 개별 Idle 방향은 "조준" 기준이라 부호가 반대다

        // OnDroneChainAttack의 bIsOverheat 판정과 동일한 조건: "과열 드론" 특성이 있으면 과열 수치와 무관하게
        // 스프라이트가 6~10행(Overheat 세트)으로 바뀐다.
        bool bIsOverheat = statComponent.bDroneOverheatBoost;

        for (int i = 0; i < activeDrones.Count; i++)
        {
            activeDrones[i].SetFollowOffset(GetDroneWedgeOffset(i, droneBehindDir));
            activeDrones[i].SetCharacterAimDir(aimDir);
            activeDrones[i].SetOverheatState(bIsOverheat);
        }
    }

    // N번째 드론의 타원 대형 슬롯을 계산한다. 캐릭터를 중심으로 축 정렬된 타원(가로=장축,
    // 세로=단축=장축×MinorAxisRatio)이 고정되어 있고, 각 드론은 이 타원 곡선 위에 놓인다.
    // behindDir(조준 반대 방향)의 월드 각도에 드론별 고정 오프셋(0°, ±30°...)을 더한 각도로
    // 타원을 평가해서 좌표를 구한다 - 조준 방향이 바뀌면 드론들이 타원 곡선 위를 따라
    // 미끄러지듯 이동하므로 항상 타원 위에 머문다.
    private Vector3 GetDroneWedgeOffset(int _index, Vector2 _behindDir)
    {
        int row = (_index + 1) / 2;
        int side = _index == 0 ? 0 : (_index % 2 == 1 ? -1 : 1);

        float angleOffsetDeg = side * row * droneWingAngleStep;
        float ellipseRadius = droneFollowRadius + Mathf.Max(0, row - 1) * droneRowDistanceStep;

        // behindDir의 월드 각도 + 드론별 오프셋 = 타원 위에서의 최종 각도
        float behindAngleDeg = Mathf.Atan2(_behindDir.y, _behindDir.x) * Mathf.Rad2Deg;
        float finalAngleRad = (behindAngleDeg + angleOffsetDeg) * Mathf.Deg2Rad;

        // 축 정렬 타원 위의 좌표를 직접 평가한다 (타원은 회전하지 않는다)
        float x = Mathf.Cos(finalAngleRad) * ellipseRadius;
        float y = Mathf.Sin(finalAngleRad) * ellipseRadius * DroneFormationMinorAxisRatio;

        return new Vector3(x, y, 0f);
    }

    private static Vector2 RotateVector(Vector2 _v, float _degrees)
    {
        float rad = _degrees * Mathf.Deg2Rad;
        float cos = Mathf.Cos(rad);
        float sin = Mathf.Sin(rad);
        return new Vector2(_v.x * cos - _v.y * sin, _v.x * sin + _v.y * cos);
    }

    // 대형 슬롯이 있어도, 캐릭터가 급하게 방향을 바꾸는 전환 구간 등에서 드론끼리 일시적으로 너무
    // 가까워질 수 있다. leash 로직과는 별개로, 드론끼리 너무 가까워지면 살짝 밀어내는 보정을
    // 안전망으로 매 프레임 추가 적용한다.
    private void UpdateDroneSeparation(float _deltaTime)
    {
        if (activeDrones.Count < 2) return;

        for (int i = 0; i < activeDrones.Count; i++)
        {
            for (int j = i + 1; j < activeDrones.Count; j++)
            {
                Transform a = activeDrones[i].transform;
                Transform b = activeDrones[j].transform;

                Vector2 diff = (Vector2)a.position - (Vector2)b.position;
                float dist = diff.magnitude;
                if (dist >= droneSeparationDistance) continue;

                Vector2 pushDir = dist > 0.0001f ? diff / dist : Vector2.right;
                float overlap = droneSeparationDistance - dist;
                Vector2 push = pushDir * overlap * 0.5f * droneSeparationSpeed * _deltaTime;

                a.position += (Vector3)push;
                b.position -= (Vector3)push;
            }
        }
    }

    // 캐릭터가 쓰러졌거나 귀환이 확정되어 더는 공격하면 안 될 때, 활성 상태(타겟/스윙/충전 VFX)만 끝낸다.
    // 드론 자체는 계속 캐릭터 옆에 남아 따라다닌다. 새 활성화는 ActivateDrones의 bDead/공격 불가 조건이 막는다.
    private void DeactivateDrones()
    {
        for (int i = 0; i < activeDrones.Count; i++)
        {
            if (activeDrones[i] == null) continue; // Unity null 비교 - 종료/씬 해제 순서에 따라 이미 파괴된 드론일 수 있다
            activeDrones[i].Deactivate();
        }
    }

    // 캐릭터 GameObject가 꺼지고 켜질 때(차량 탑승/하차) 드론도 함께 숨기고 보인다(OnDisable/OnEnable).
    private void SetDronesVisible(bool _visible)
    {
        for (int i = 0; i < activeDrones.Count; i++)
        {
            if (activeDrones[i] == null) continue; // Unity null 비교 - 종료/씬 해제 순서에 따라 이미 파괴된 드론일 수 있다
            activeDrones[i].SetVisible(_visible);
        }
    }

    // 대형 기준 방향을 기본(아래 = 캐릭터 뒤)으로 되돌리고, 각 드론의 슬롯을 그 기준으로 다시 배정한 뒤 시선도 아래로
    // 초기화한다(다음 Update에서 슬롯으로 즉시 스냅). 드론을 재소환하지 않는 리셋 경로에서 SpawnDrones 초기화를 대신한다.
    private void ResetDroneFormationToDefault()
    {
        droneBehindDir = Vector2.down;
        droneBehindAngleDeg = 270f;

        for (int i = 0; i < activeDrones.Count; i++)
        {
            if (activeDrones[i] == null) continue;
            activeDrones[i].SetFollowOffset(GetDroneWedgeOffset(i, droneBehindDir));
            activeDrones[i].ResetFacingToDefault(); // 시선 기본값(아래)은 Spawn과 동일. 실제 조준 방향은 다음 UpdateDroneFormation이 갱신한다
        }
    }

    // 캐릭터 사망 시 true - 드론 호버가 낮아지고 흔들림이 줄어 "전원이 약해진" 상태가 된다. 재시작 시 false.
    private void SetDronesPoweredDown(bool _poweredDown)
    {
        for (int i = 0; i < activeDrones.Count; i++)
        {
            if (activeDrones[i] == null) continue; // Unity null 비교 - 종료/씬 해제 순서에 따라 이미 파괴된 드론일 수 있다
            activeDrones[i].SetPoweredDown(_poweredDown);
        }
    }

    // WarningUI가 뜨는 동안 NPC/FlyingItem/부메랑과 동일하게 드론도 그 자리에서 멈춘다
    // (InDungeonObjectManager.GameEnd에서 PauseBoomerangs와 함께 호출).
    public void PauseDrones()
    {
        bDronesPaused = true;

        for (int i = 0; i < activeDrones.Count; i++)
        {
            if (activeDrones[i] == null) continue; // Unity null 비교 - 종료/씬 해제 순서에 따라 이미 파괴된 드론일 수 있다
            activeDrones[i].Pause();
        }
    }

    // WarningUI를 취소했을 때(계속 진행) 멈춰있던 드론을 그 자리에서 다시 이어서 움직이게 한다
    // (InDungeonObjectManager.AbortGameEnd에서 _bAbort == true일 때 ResumeBoomerangs와 함께 호출).
    public void ResumeDrones()
    {
        bDronesPaused = false;

        for (int i = 0; i < activeDrones.Count; i++)
        {
            if (activeDrones[i] == null) continue; // Unity null 비교 - 종료/씬 해제 순서에 따라 이미 파괴된 드론일 수 있다
            activeDrones[i].Resume();
        }
    }

    // 던전을 나가거나 리셋할 때 소환되어 있던 드론을 전부 풀로 되돌린다.
    private void ClearActiveDrones()
    {
        for (int i = 0; i < activeDrones.Count; i++)
        {
            if (activeDrones[i] == null) continue; // Unity null 비교 - 이미 파괴된 드론은 건너뛴다
            activeDrones[i].Despawn();
            droneCreator?.DespawnDrone(activeDrones[i]);
        }

        activeDrones.Clear();
    }

    // 공격 키를 누른 순간(SetbCanAction에서 호출) 현재 소환된 드론을 전부 지속시간만큼 활성화한다.
    // 이미 살아있는 나무를 물고 있는 드론은 그 나무를 그대로 유지한다(스윙 도중 더 가까운 나무가
    // 나타나도 타겟을 바꾸지 않는다) - 첫 타겟이 죽어야 비로소 다음 활성화 때 새 나무를 고른다.
    // 아직 타겟이 없는 드론끼리만 서로 다른 나무를 새로 나눠 갖도록, 이번 호출 안에서 이미
    // 배정(또는 유지)된 나무는 다른 드론이 고르지 못하게 막는다.
    private void ActivateDrones()
    {
        if (bInDungeon == false || bDead || bWhileReset || activeDrones.Count == 0) return;

        droneClaimedTargets.Clear();

        // Drone.CurrentTarget은 조회 시점에 즉시 유효성(죽음/묘목 리셋 여부)을 다시 확인하므로,
        // 여기서 별도로 bDead를 다시 검사할 필요가 없다 - 킬 직후 바로 공격 버튼을 다시 눌러도
        // 이미 무효해진 타겟을 "아직 살아있다"고 넘겨받는 일이 없다.
        for (int i = 0; i < activeDrones.Count; i++)
        {
            ITreeObj existingTarget = activeDrones[i].CurrentTarget;
            if (existingTarget != null)
            {
                droneClaimedTargets.Add(existingTarget);
            }
        }

        for (int i = 0; i < activeDrones.Count; i++)
        {
            ITreeObj existingTarget = activeDrones[i].CurrentTarget;
            ITreeObj target = existingTarget ?? FindNearestTreeForDrone(activeDrones[i].transform.position);

            if (target != null && target != existingTarget)
            {
                droneClaimedTargets.Add(target);
            }

            // "드론 치명타 적용" 특성: 도끼 치명타 확률·배율을 계승한다(꺼져 있으면 굴리지 않는다). 실제 판정은 Drone이 발사마다 한다.
            activeDrones[i].SetCritical(statComponent.bDroneCritical, statComponent.criticalChance, statComponent.ciriticalDamageMul);
            activeDrones[i].SetFinalAttack(statComponent.finalAttackHealthPercent);
            activeDrones[i].Activate(statComponent.droneDamage, statComponent.droneDamageInterval, statComponent.droneActiveDuration, statComponent.droneAttackRange, target);
        }
    }

    // Drone이 스윙 도중 타겟을 잃는 그 프레임에 Drone.SetRetargetCallback으로 등록해둔 콜백을 통해
    // 동기적으로 호출된다. 다른 활성 드론이 이미 물고 있는 나무는 제외하고 가장 가까운 나무를 그
    // 자리에서 즉시 돌려준다 - 응답이 같은 프레임에 오므로 Drone은 애니메이션을 끊지 않고 방향만
    // 새 나무 쪽으로 돌려 공격을 이어간다. 대체할 나무가 없으면 null을 반환하고, 그때만 Drone이
    // Idle로 취소한다.
    private ITreeObj RequestDroneRetarget(Drone _drone)
    {
        droneClaimedTargets.Clear();
        for (int i = 0; i < activeDrones.Count; i++)
        {
            if (activeDrones[i] == _drone) continue;

            ITreeObj existingTarget = activeDrones[i].CurrentTarget;
            if (existingTarget != null)
            {
                droneClaimedTargets.Add(existingTarget);
            }
        }

        return FindNearestTreeForDrone(_drone.transform.position);
    }

    // 스윙 도중 타겟이 범위를 벗어나거나 죽어서 Drone이 스스로 타겟을 비웠을 때, 공격 키를 다시
    // 누르지 않아도 짧은 주기로 주변에 다른 나무가 있는지 확인해 있으면 바로 이어서 공격하게 한다
    // (공격이 물 흐르듯 끊기지 않도록). RequestDroneRetarget(즉시 콜백)이 대체 타겟을 못 찾았을 때를
    // 대비한 안전망으로, 이후에 주변에 새 나무가 생기면(캐릭터/드론 이동 등) 여기서 뒤늦게라도
    // 이어 붙여준다. Activate가 아니라 AssignTarget을 쓰므로 지속시간(activeDuration)은 갱신되지
    // 않는다 - 원래 정해진 지속시간이 끝나면 여전히 다음 공격 키 입력을 기다려야 한다. 원래 타겟이
    // 아직 범위 안에 살아있는 드론은 CurrentTarget이 비어있지 않으므로 여기서 건드릴 일이 없다.
    private void UpdateDroneRetargeting()
    {
        if (bInDungeon == false || bDead || bWhileReset || activeDrones.Count == 0) return;

        droneRetargetTimer += Time.fixedDeltaTime;
        if (droneRetargetTimer < DroneRetargetInterval) return;
        droneRetargetTimer = 0f;

        bool anyDroneNeedsTarget = false;
        for (int i = 0; i < activeDrones.Count; i++)
        {
            if (activeDrones[i].IsActive && activeDrones[i].CurrentTarget == null)
            {
                anyDroneNeedsTarget = true;
                break;
            }
        }
        if (!anyDroneNeedsTarget) return;

        droneClaimedTargets.Clear();
        for (int i = 0; i < activeDrones.Count; i++)
        {
            ITreeObj existingTarget = activeDrones[i].CurrentTarget;
            if (existingTarget != null)
            {
                droneClaimedTargets.Add(existingTarget);
            }
        }

        for (int i = 0; i < activeDrones.Count; i++)
        {
            if (activeDrones[i].IsActive == false || activeDrones[i].CurrentTarget != null) continue;

            ITreeObj target = FindNearestTreeForDrone(activeDrones[i].transform.position);
            if (target == null) continue;

            droneClaimedTargets.Add(target);
            activeDrones[i].AssignTarget(target);
        }
    }

    private ITreeObj FindNearestTreeForDrone(Vector3 _origin)
    {
        if (CollisionSystem.Instance == null) return null;

        CollisionSystem.Instance.GetCollidablesInRadius(_origin, statComponent.droneAttackRange, treeLayer.value, droneScanResults);

        ITreeObj nearest = null;
        float nearestIsoSqr = float.MaxValue;
        Vector2 originPos = _origin;

        for (int i = 0; i < droneScanResults.Count; i++)
        {
            if (droneScanResults[i] is not ITreeObj treeObj || treeObj.bDead || droneClaimedTargets.Contains(treeObj))
            {
                continue;
            }

            // 죽었다가 그루터기->묘목으로 리셋된 나무(TreeObj.ResetTree/SetIsSapling)는 bDead가 다시
            // false로 돌아가지만 아직 공격할 수 없으므로, IDamageable.bCanApplyDamage로 한 번 더 거른다.
            bool canApplyDamage = (treeObj as IDamageable)?.bCanApplyDamage ?? true;

            // 방금 죽어서 오브젝트 풀로 반환된 나무(InDungeonObjectManager.OnTreeDead -> OnReleaseTree)는
            // bDead/bIsSapling이 둘 다 다시 false로 리셋되지만 GameObject는 비활성화된다. CollisionSystem은
            // 이때 Unregister되지 않아 여전히 검색에 걸리므로, 비활성 오브젝트는 여기서 반드시 걸러야 한다.
            Transform treeTransform = treeObj.GetTransform();
            if (false == canApplyDamage || treeTransform == null) continue;

            // 거리부터 본다. 지금까지의 가장 가까운 후보보다 가깝지 않으면 어차피 뽑히지 않으므로, 활성 여부(엔진 호출 두 번)는
            // 더 가까운 후보에게만 묻는다. 판정들은 모두 상태를 바꾸지 않는 읽기라 순서를 바꿔도 뽑히는 나무는 같다
            // (ShockWave.ApplyShockWaveDamageToTargets와 같은 방식).
            float isoSqr = GetIsometricDistSq(droneScanResults[i].Position, originPos);
            if (false == (isoSqr < nearestIsoSqr)) continue;

            if (treeTransform.gameObject.activeInHierarchy)
            {
                nearestIsoSqr = isoSqr;
                nearest = treeObj;
            }
        }

        return nearest;
    }

    // Drone이 주 타겟에 데미지를 입히는 순간마다(Drone.SetChainAttackCallback으로 등록) 호출된다.
    // 레이저 이펙트(muzzle -> 주 타겟 top)는 연쇄공격 스킬 해금 여부와 무관하게 항상 나간다.
    // droneChainCount가 0(스킬 미해금)이면 그 뒤의 실제 "전이"(추가 대상 탐색/데미지)만 일어나지 않는다.
    // 해금된 경우 방금 맞은 나무를 기점으로 droneChainRange 반경 안에서 아직 맞지 않은 가장 가까운
    // 나무를 찾아 데미지를 입히고, 그 나무를 다시 기점 삼아 최대 droneChainCount번까지 반복한다
    // (중간에 대상을 못 찾으면 중단).
    private void OnDroneChainAttack(Drone _drone, ITreeObj _primaryTarget)
    {
        // 드론 연쇄 공격으로 쓰러지는 나무도 플레이어 공격으로 벌목된 것이다(PlayerAttackDamageScope 참고).
        using var _playerAttackScope = PlayerAttackDamageScope.Enter();

        if (statComponent == null || _primaryTarget == null) return;

        Transform primaryTransform = _primaryTarget.GetTransform();
        if (primaryTransform == null) return;

        // "과열 드론" 특성을 찍으면 과열 수치가 0이어도 항상 과열 드론 효과가 적용된다.
        bool bIsOverheat = statComponent.bDroneOverheatBoost;

        // 주 타겟은 Drone이 바로 앞에서 피해를 줬다. 그 피해의 비율로 화상을 건다(충격파·부메랑과 공유).
        if (bIsOverheat && _primaryTarget is TreeObj primaryTree)
        {
            ApplyOverheatBurn(primaryTree);
        }

        Vector3 primaryTopPos = GetTreeTopPosition(_primaryTarget);

        droneChainZapPoints.Clear();
        droneChainZapPoints.Add(_drone.GetMuzzlePosition());
        droneChainZapPoints.Add(primaryTopPos);
        _drone.PlayAtkHitVfx(primaryTopPos);

        // [로그라이크] 레이저가 맞힌 나무의 바닥 위치(포자 레이저의 대폭발 자리). 본편은 듣는 쪽이 없어 모으지 않는다.
        bool bCollectHitGround = RunCombatHooks.HasDroneLaserListener;
        droneChainHitGroundPoints.Clear();
        if (bCollectHitGround) droneChainHitGroundPoints.Add(primaryTransform.position);

        ChainDroneLaser(_drone, _primaryTarget, primaryTransform.position, bIsOverheat, bCollectHitGround);
    }

    // [로그라이크] 드론이 임팩트 프레임에 묻는다(Drone.SetPriorityShotCallback). 스텔라 III에서 사거리 안에 별이 있으면 이번 레이저의
    // 1차 타겟은 노리던 나무가 아니라 그 별이다(기획서 v2.8 6-1): 레이저는 총구 → 별로 나가고, 체인(5레벨부터)은 별 자리에서 나무로 이어진다.
    // 본편은 창구(RunCombatOverrides.DronePriorityTarget)가 비어 있어 false로 끝나고 드론은 예전처럼 나무를 친다.
    private bool OnDronePriorityShot(Drone _drone)
    {
        RunCombatOverrides.DronePriorityTargetFinder finder = RunCombatOverrides.DronePriorityTarget;
        if (finder == null || statComponent == null || _drone == null) return false;
        if (false == finder(_drone.transform.position, statComponent.droneAttackRange, out Vector3 groundPos, out Vector3 aimPos)) return false;

        using var _playerAttackScope = PlayerAttackDamageScope.Enter();

        bool bIsOverheat = statComponent.bDroneOverheatBoost;

        droneChainZapPoints.Clear();
        droneChainZapPoints.Add(_drone.GetMuzzlePosition());
        droneChainZapPoints.Add(aimPos);
        _drone.PlayAtkHitVfx(aimPos);

        // 별은 나무가 아니라 바닥 위치 목록(포자 레이저의 대폭발 자리)에 넣지 않는다.
        bool bCollectHitGround = RunCombatHooks.HasDroneLaserListener;
        droneChainHitGroundPoints.Clear();

        ChainDroneLaser(_drone, null, groundPos, bIsOverheat, bCollectHitGround);
        return true;
    }

    // 1차 타겟(_primaryTarget, 별이면 null) 자리 _origin에서 체인을 이어 피해를 주고, 레이저 그림을 재생한다.
    private void ChainDroneLaser(Drone _drone, ITreeObj _primaryTarget, Vector3 _origin, bool _bIsOverheat, bool _bCollectHitGround)
    {
        int finalChainCount = statComponent.droneChainCount;
        float finalChainRange = statComponent.droneChainRange;

        // 과열 드론: 연쇄 횟수는 구간별로 더하고(연쇄공격 특성이 없어도 붙는다), 탐색 범위는 배율로 늘린다.
        if (_bIsOverheat)
        {
            finalChainCount += statComponent.GetDroneOverheatChainBonus(OverheatLevel);
            finalChainRange *= statComponent.droneOverheatChainRangeMul;
        }

        if (finalChainCount > 0)
        {
            // 연쇄 전이도 이번 발사의 치명타 결과를 그대로 쓴다(드론 치명타 적용 특성이 없으면 항상 배율 1·치명타 아님).
            bool bChainCritical = _drone.bLastShotCritical;
            float chainDamage = statComponent.droneDamage * _drone.LastShotDamageMul;

            droneChainHitTrees.Clear();
            if (_primaryTarget != null) droneChainHitTrees.Add(_primaryTarget);

            Vector3 origin = _origin;

            // 연쇄로 쓰러지는 나무들의 타일맵 쓰기를 연쇄가 끝날 때 한 번에 반영한다(결과는 같다 - TreeTileWriteBatch 참고).
            TreeTileWriteBatch.Begin();
            try
            {
                for (int i = 0; i < finalChainCount; i++)
                {
                    ITreeObj next = FindNearestChainTarget(origin, finalChainRange);
                    if (next == null) break;

                    // 피해로 쓰러져 풀에 돌아가기 전의 자리를 잡아 둔다.
                    if (_bCollectHitGround) droneChainHitGroundPoints.Add(next.GetTransform().position);

                    if (next is TreeObj nextTree)
                    {
                        // 마무리 벌목: 체력이 기준 이하인 나무는 남은 체력 전부(이번 발사 치명타 배율 포함)를 받는다.
                        float nextDamage = FinalAttackRule.ApplyToSkillDamage(nextTree, chainDamage, statComponent.finalAttackHealthPercent, _drone.LastShotDamageMul);
                        nextTree.TakeDamageWithoutHitSound(nextDamage, bChainCritical); // 레이저 전이 - 도끼 타격음 없이 드론 발사음만

                        if (_bIsOverheat)
                        {
                            ApplyOverheatBurn(nextTree);
                        }
                    }
                    else
                    {
                        (next as IDamageable)?.TakeDamage(chainDamage);
                    }

                    Vector3 nextTopPos = GetTreeTopPosition(next);
                    droneChainHitTrees.Add(next);
                    droneChainZapPoints.Add(nextTopPos);
                    _drone.PlayAtkHitVfx(nextTopPos);
                    origin = next.GetTransform().position;
                }
            }
            finally
            {
                TreeTileWriteBatch.End();
            }
        }

        // 로그라이크 스텔라 III · 포자 레이저용 알림(레이저가 지나간 경로, 맞힌 나무의 바닥 위치). 본편에서는 구독자가 없어 아무 일도 일어나지 않는다(RunCombatHooks 참고).
        if (_bCollectHitGround) RunCombatHooks.NotifyDroneLaser(droneChainZapPoints, droneChainHitGroundPoints);

        _drone.PlayChainZap(droneChainZapPoints, droneChainZapPoints.Count);
    }

    // 과열 드론 화상. 방금 그 나무에 들어간 피해의 비율로 건다(비율은 지금 과열 구간). 레이저라 도끼 타격음은 내지 않는다.
    private void ApplyOverheatBurn(TreeObj _tree)
    {
        _tree.ApplyOverheatBurn(statComponent.GetOverheatBurnRatio(OverheatLevel), statComponent.overheatBurnTickCount, statComponent.overheatBurnTickInterval, false);
    }

    // droneChainHitTrees(이번 전이 동안 이미 맞은 나무)를 제외하고, origin 기준 지정된 반경(_chainRange)
    // 안에서 가장 가까운 살아있는 나무를 찾는다. FindNearestTreeForDrone과 동일한 유효성
    // 판정(bCanApplyDamage, activeInHierarchy)을 사용한다.
    private ITreeObj FindNearestChainTarget(Vector3 _origin, float _chainRange)
    {
        if (CollisionSystem.Instance == null) return null;

        CollisionSystem.Instance.GetCollidablesInRadius(_origin, _chainRange, treeLayer.value, droneScanResults);

        ITreeObj nearest = null;
        float nearestIsoSqr = float.MaxValue;
        Vector2 originPos = _origin;

        for (int i = 0; i < droneScanResults.Count; i++)
        {
            if (droneScanResults[i] is not ITreeObj treeObj || treeObj.bDead || droneChainHitTrees.Contains(treeObj))
            {
                continue;
            }

            bool canApplyDamage = (treeObj as IDamageable)?.bCanApplyDamage ?? true;

            Transform treeTransform = treeObj.GetTransform();
            if (false == canApplyDamage || treeTransform == null) continue;

            // 거리부터 본다. 지금까지의 가장 가까운 후보보다 가깝지 않으면 어차피 뽑히지 않으므로, 활성 여부(엔진 호출 두 번)는
            // 더 가까운 후보에게만 묻는다. 판정들은 모두 상태를 바꾸지 않는 읽기라 순서를 바꿔도 뽑히는 나무는 같다
            // (ShockWave.ApplyShockWaveDamageToTargets와 같은 방식).
            float isoSqr = GetIsometricDistSq(droneScanResults[i].Position, originPos);
            if (false == (isoSqr < nearestIsoSqr)) continue;

            if (treeTransform.gameObject.activeInHierarchy)
            {
                nearestIsoSqr = isoSqr;
                nearest = treeObj;
            }
        }

        return nearest;
    }

    #endregion

    #region Unity Event Functions

    private void Update()
    {
        stateMachine?.Update();
        UpdateTreeHeatInvulnerable(Time.deltaTime);

        if (!bDronesPaused)
        {
            UpdateDroneFormation(); // 캐릭터 이동 방향에 맞춰 드론 대형 슬롯을 매 프레임 회전/갱신
            UpdateDroneSeparation(Time.deltaTime); // 드론끼리 겹치지 않도록 매 프레임 살짝 밀어냄(안전망)
        }

        // 조준점 및 무기 방향을 먼저 갱신한 뒤 비주얼을 렌더링하여 1프레임 지연을 제거
        // 회전 베기가 끝나는 프레임에는 곧바로 마우스 방향을 보도록 회전 갱신을 먼저 한다.
        UpdateWhirlwindSpin();
        UpdateFacingByAttackPoint();
        ConnectAttackToArm();

        // 비주얼 업데이트
        characterVisualComponent.UpdateVisuals(bMoving, !bInDungeon || bAxeDeposited, bDead);
        UpdateItemAcquireBounce(Time.deltaTime);

        // 스태미나 로직
        UpdateStaminaAmounts(); // 실시간 소모량 갱신 반영
        if (true == bStaminaUpDown) healthComponent.IncreaseStamina();
        else healthComponent.DecreaseStamina();

        float staminaRatio = healthComponent.GetCurrentStamina() / Mathf.Max(1f, healthComponent.GetMaxStamina());

        // 던전에서 피로도(스태미나)가 낮아질수록 BGM/SFX가 서서히 먹먹해지는 긴박감 연출.
        // 타운에서는 적용하지 않으므로 던전을 벗어나면 매 프레임 1f(먹먹함 없음)로 되돌린다.
        // 스태미나 고갈로 사망한 뒤에도 꺼준다 - 그대로 두면 사망/결과창이 거는 별도의 덕킹과
        // 겹쳐 지나치게 먹먹해진다(ApplyCombinedCutoff가 둘 중 더 낮은 값을 취하기 때문).
        //
        // 귀환이 확정된 뒤(bLowStaminaWarningSuppressed)와 차량 탑승 중(bRide)에도 꺼준다. 귀환 경로는
        // 탑승 시 캐릭터가 꺼졌다가 카메라 상승 완료(InDungeonProductionManager.CameraUpIsEnd)에 다시
        // 켜지는데, 그 시점에도 bInDungeon은 true이고 스태미나는 낮은 값 그대로라(HandleGameEnd가
        // 감소만 멈춤) 여기서 경고 연출이 다시 켜졌다. 그 상태로 타운 씬이 로드되면 새 타운 카메라의
        // Volume에까지 색수차가 쓰이고, 타운 도착 탑승으로 캐릭터가 다시 꺼지면 갱신이 끊겨 그대로 남는다.
        float _fatigueRatio = (bInDungeon && !bDead && !bRide && !bLowStaminaWarningSuppressed) ? staminaRatio : 1f;
        Sound.SetFatigueRatio(_fatigueRatio);

        // 피로도가 낮을수록(임계 비율 이하 구간에서) 색수차가 연속적으로 짙어진다. Sound.SetFatigueRatio와
        // 같은 이유로 던전 밖/사망 후/귀환 확정 후에는 1f(임계 비율보다 항상 커서 목표 세기가 0)를 넘겨 꺼둔다.
        // 사망 순간의 강한 펄스는 여기가 아니라 StaminaIsEmpty()의 PlayDeathChromaticAberrationPulse가 담당한다.
        PostProcessSettingsApplier.Instance?.UpdateLowStaminaChromaticAberration(_fatigueRatio);

        // 나무 열기 판정(InDungeonObjectManager)이 쓰는 캐릭터 칸 위치.
        // 용암 등 위험 지형은 그림만 있고 효과가 없다(스태미나 소모 · 열기 적립 모두 없앴다, 본편 · 로그라이크 공통).
        CurrentCell = environmentProvider.tilemapDataProvider.WorldToCell(transform.position);
    }

    private void LateUpdate()
    {
        characterVisualComponent.SetOnWaterSROrder(transform.position);

        customSortable.ManualLateUpdate();
        armComponent.SortArmCompOrder();
    }

    private void FixedUpdate()
    {
        UpdateItemDetection(); // 내부적으로 itemDetectionInterval마다만 실제 스캔을 수행함
        UpdateTreeBoomerang(); // 내부적으로 treeDetectionInterval마다만 실제 스캔을 수행함
        if (null != dashCharge)
        {
            // 단계 값·보너스를 매 틱 반영한다 - 특성으로 늘어난 값과 플레이 중 튜닝이 바로 먹고, 값이 같으면 아무 일도 하지 않는다.
            dashCharge.Configure(GetDashMaxCharges(), GetDashRechargePerSecond());

            // 일시정지 동안은 차오르지 않는다 - WarningUI(bDronesPaused, 피로도 감소도 멈춘다)·로그라이크 카드 선택(bDashRechargePaused).
            if (!bDronesPaused && !bDashRechargePaused)
                dashCharge.Tick(Time.fixedDeltaTime);
        }
        if (!bDronesPaused)
        {
            UpdateDroneRetargeting(); // 내부적으로 DroneRetargetInterval마다만 실제 재타겟팅을 수행함
        }

        // 커스텀 충돌 시스템 격자 정보 갱신
        CollisionSystem.Instance?.UpdatePosition(this, transform.position);

        currentGroundData = environmentProvider.groundDataProvider.GetGroundPhysicsData(transform.position);

        // 대시 상태로 바뀌면 바로 아래 stateMachine.FixedUpdate에서 첫 이동까지 같은 틱에 한다.
        ProcessDashRequest();
        stateMachine?.FixedUpdate();

        customSortable.SetHeight(visualHeight);
    }

    private void OnEnable()
    {
        // 차량에서 내려 캐릭터가 다시 나타나는 순간 드론도 함께 나타난다(슬롯 스냅 + 스케일 인).
        SetDronesVisible(true);
    }

    private void OnDisable()
    {
        // 차량 탑승 등으로 캐릭터가 숨겨지면 드론도 함께 숨긴다. 캐릭터 없이 차량 옆에 드론만 떠 있지 않게 한다.
        SetDronesVisible(false);

        // 꺼진 동안은 Update가 돌지 않아 무적 시간이 멈추므로, 깜빡이는 채로 남지 않게 여기서 끝낸다.
        ClearTreeHeatInvulnerable();

        // 저피로도 경고 연출(오디오 먹먹함·색수차)은 Update에서 매 프레임 갱신되는 값이라, 이 오브젝트가
        // 꺼지면(차량 탑승 등) 그 순간의 세기로 얼어붙는다. 색수차는 완충(MoveTowards) 때문에 1f를 한 번
        // 넘기는 것으로는 풀리지 않으므로 즉시 0으로 원복한다. 씬 전환·파괴 시에는 Instance가 없을 수 있다.
        Sound.SetFatigueRatio(1f);
        PostProcessSettingsApplier.Instance?.ClearLowStaminaChromaticAberration();
    }

    private void OnDestroy()
    {
        stateMachine?.ReleaseAllState();

        ReleaseEvents();
        CollisionSystem.Instance?.Unregister(this);
    }

    #endregion

    public void RefreshCharacterStat()
    {
        armComponent.Refresh();
    }

    public void DisableShadow()
    {
        shadowObject.gameObject.SetActive(false);
    }

    public void EnableShadow()
    {
        shadowObject.gameObject.SetActive(true);
    }

    /// <summary>
    /// [로그라이크 전용] 공격 인디케이터만 캐릭터 정면(아래)을 향하게 띄운다. 조준(마우스 추적)과 공격은 켜지 않는다 -
    /// 낙하 착지부터 조작이 풀릴 때(EnableAim·ActivateCharacter)까지 아래를 보고 있게 한다. 본편에서는 호출되지 않는다.
    /// </summary>
    public void ShowAttackIndicatorFacingDownForRun()
    {
        if (bAxeDeposited) return;

        attackComponent.SetCursorEnable(false);
        armComponent.ResetRotation();
        attackComponent.ResetAttackTransform();
        UpdateFacingByAttackPoint();
        attackComponent.SetEnable(true);
    }

    public void DisableAttackComponent()
    {
        // 귀환 확정(HandleGameEnd) 또는 플레이 시작 전 대기 상태. 스태미나는 낮은 값 그대로 남을 수
        // 있으므로 Update의 저피로도 경고 연출은 여기서부터 끈다(자세한 이유는 Update 참고).
        bLowStaminaWarningSuppressed = true;

        // 귀환 확정 등으로 조작을 거둘 때 모루에 맡긴 도끼는 돌려받은 것으로 친다(공격은 아래에서 꺼진다).
        EndAxeDeposit();

        healthComponent.SetStaminaDecrease(false);
        attackComponent.SetCursorEnable(false);
        attackComponent.SetEnable(false);
        attackComponent.SetbCanAttack(false);
        armComponent.SetbCanAttack(false);
        bCanAcquiredItem = false;
        DeactivateDrones(); // 귀환 확정 뒤에는 캐릭터도 공격할 수 없으므로 드론 공격도 함께 끝낸다
    }

    public void SetStaminaDecrease(bool _boolean)
    {
        healthComponent.SetStaminaDecrease(_boolean);
    }

    /// <summary>
    /// 조준(마우스 추적)만 먼저 켠다. AttackIndicator 노출과 공격 허용은 포함하지 않으므로,
    /// 연출상 인디케이터를 나중에 띄우면서도 조작이 풀리는 즉시 캐릭터가 마우스를 바라보게 할 수 있다.
    /// </summary>
    public void EnableAim()
    {
        if (bAxeDeposited)
        {
            bAxeReturnRestoresControl = true;
            return;
        }

        attackComponent.SetCursorEnable(true);
        // 패드로 들어오면 마을에서 마지막으로 걷던 방향이 스프라이트 방향으로 남아 있어, 조준점(정면 아래)과
        // 캐릭터가 서로 다른 곳을 보게 된다. 조준을 켜는 이 시점에 둘 다 정면 아래로 맞춰 준다.
        attackComponent.ResetAimToDefaultPose();
        UpdateFacingByAttackPoint();
    }

    /// <param name="_bKeepVisibleIndicator">
    /// [로그라이크] true면 이미 떠 있는 공격 인디케이터를 다시 페이드하지 않는다(착지 때 먼저 띄워 둔 경우).
    /// 본편 호출은 전부 기본값(false)이라 예전과 같다.
    /// </param>
    public void ActivateCharacter(bool _bKeepVisibleIndicator = false)
    {
        // 지연 발행되는 ActivateCharacterSignal(입장 연출 0.7초 뒤)이 도착했을 때 이미 차량에 타 있거나
        // 꺼져 있다면 활성화하지 않는다. 원정 종료 상태(InDungeonObjectManager.RunEndState)가 정상적으로는
        // 이 상황을 만들지 않지만, 꺼진 오브젝트에서 AttackComponent가 코루틴을 시작하려다 에러를
        // 남기는 일만은 마지막 방어선으로 막는다.
        if (bRide == true || gameObject.activeInHierarchy == false) return;

        // 도끼를 맡긴 동안은 공격을 켜지 않고, 돌려받을 때 켜지도록 기록만 한다.
        if (bAxeDeposited)
        {
            bAxeReturnRestoresControl = true;
            bWhileReset = false;
            bLowStaminaWarningSuppressed = false;
            return;
        }

        // 조준이 아직 꺼져 있을 때만 초기 자세로 리셋한다. EnableAim()으로 이미 조준이 켜져
        // 마우스를 따라가는 중인데 리셋하면, 팔이 정면 아래로 튕겼다가 다시 마우스 쪽으로
        // 돌아가는 움직임이 눈에 보인다.
        if (attackComponent.IsCursorEnabled == false)
        {
            armComponent.ResetRotation();
            attackComponent.ResetAttackTransform();
            attackComponent.SetCursorEnable(true);
            // EnableAim()을 거치지 않는 경로(튜토리얼 첫 진입, 사망 후 재시작)도 같은 어긋남이 생기므로 여기서도 맞춘다.
            attackComponent.ResetAimToDefaultPose();
        }

        if (false == _bKeepVisibleIndicator || false == attackComponent.IsIndicatorActive) attackComponent.SetEnable(true);
        attackComponent.SetbCanAttack(true);
        armComponent.SetbCanAttack(true);
        bWhileReset = false;
        bLowStaminaWarningSuppressed = false; // 실제 플레이 시작 - 저피로도 경고 연출을 다시 허용한다
    }

    public void StartDecreaseStamina()
    {
        healthComponent.SetStaminaDecrease(true);
    }

    public void SetMinStaminaPercent(float _percent)
    {
        healthComponent.SetMinStaminaPercent(_percent);
    }

    public void ResetStatus()
    {
        // 던전 안 리셋(사망 등)에서는 맡긴 도끼를 돌려받은 것으로 친다. 공격은 다음 ActivateCharacter가 켠다.
        EndAxeDeposit();

        ClearActiveBoomerangs();
        treeScanTimer = 0f;
        boomerangCooldownTimer = 0f;
        dashCharge.Refill();
        bDashRequested = false;
        bDashRechargePaused = false;
        bBoomerangSystemPaused = false;
        bDronesPaused = false;

        // 던전 안에서의 리셋(사망 등). 이미 떠 있는 드론을 풀로 보냈다가 다시 소환하면 한 프레임 깜빡이므로,
        // 개수가 그대로면 공격 상태만 정리하고 전원을 되살려 그 자리에 그대로 둔다. 개수가 달라졌을 때만 다시 소환한다.
        if (activeDrones.Count > 0 && activeDrones.Count == statComponent.droneCount)
        {
            DeactivateDrones();
            SetDronesPoweredDown(false);
            ResetDroneFormationToDefault(); // 예전 재소환이 해주던 초기화 - 캐릭터가 아래를 보고 서는 것과 대형/시선을 맞춘다
        }
        else
        {
            ClearActiveDrones();
            SpawnDrones();
        }

        attackComponent.ResetAttackTransform();
        armComponent.ResetRotation();
        bWhileReset = true;
        armComponent.ResetWeaponStatus();
        bWhileSwing = false;
        healthComponent.StaminaReset();
        statComponent.ResetSpeed();
        bCanRotate = true;
        attackComponent.ResetAttackComponent();
        characterVisualComponent?.ResetFlash();
        ClearTreeHeatInvulnerable();
        stateMachine.ChangeState<IdleState>();
        attackComponent.SetEnable(false);
        attackComponent.SetCursorEnable(false);
    }

    public bool IsAxeDurabilityZero()
    {
        return armComponent.axeComponent.IsDurabilityZero();
    }

    public void PauseCharacter(bool _boolean)
    {
        // 도끼를 맡긴 동안은 공격을 켜지 않는다. 풀릴 때 돌려받으면 조작을 켤지만 기록한다.
        if (bAxeDeposited)
        {
            bAxeReturnRestoresControl = false == _boolean;
            ApplyAxeDepositedBlock();
            return;
        }

        if (_boolean == true)
        {
            attackComponent.SetCursorEnable(false);
            attackComponent.SetbCanAttack(false);
            armComponent.SetbCanAttack(false);
        }
        else
        {
            attackComponent.SetCursorEnable(true);
            attackComponent.SetbCanAttack(true);
            armComponent.SetbCanAttack(true);
        }
    }

    /// <summary>
    /// [로그라이크 전용] 드론 수 스탯이 판 도중에 바뀌었을 때 떠 있는 드론을 다시 맞춘다.
    /// 본편은 던전 입장(SetWhereIsCharacter)·재시작(ResetStatus)에서만 드론을 소환하므로 이 메서드를 부르지 않는다.
    /// </summary>
    public void RefreshDronesForRun()
    {
        if (bInDungeon == false || bDead) return;
        if (activeDrones.Count == statComponent.droneCount) return;

        ClearActiveDrones();
        SpawnDrones();
    }

    /// <summary>
    /// [로그라이크 전용] 도끼질과 무관하게 드론이 발사 주기마다 쏘도록 활성 상태를 이어 붙인다(기획서 v2.5 6-1 드론 "자동 발사").
    /// 지속시간이 끝난 드론이 있을 때만 공격 키를 누른 것과 같은 활성화를 다시 건다 - 물고 있는 타겟과 발사 주기는 그대로다(Drone.Activate).
    /// 본편은 공격 키(SetbCanAction)에서만 활성화하고 이 메서드를 부르지 않는다.
    /// </summary>
    public void KeepDronesActiveForRun()
    {
        for (int i = 0; i < activeDrones.Count; i++)
        {
            if (activeDrones[i].IsActive) continue;

            ActivateDrones();
            return;
        }
    }

    /// <summary>
    /// [로그라이크 전용] 떠 있는 드론과 앞으로 소환할 드론의 레이저 색(스텔라 + 드론 조합 푸른색 / 기본). 본편은 부르지 않는다.
    /// </summary>
    public void SetDroneLaserTintForRun(PresentationLayer.VFX.EDroneLaserTint _tint)
    {
        droneLaserTintForRun = _tint;
        for (int i = 0; i < activeDrones.Count; i++)
        {
            if (activeDrones[i] == null) continue; // Unity null 비교 - 종료/씬 해제 순서에 따라 이미 파괴된 드론일 수 있다
            activeDrones[i].SetLaserTint(_tint);
        }
    }

    /// <summary>[로그라이크 전용] 웨이브 클리어 회복 같은 단발 회복. "체력의 원천"과 같은 회복 경로(HUD 연출 포함)를 탄다.</summary>
    public void RecoverStaminaForRun(float _amount)
    {
        if (_amount <= 0f || bDead) return;
        healthComponent.StaminaRecover(_amount);
    }

    public void StaminaRecover()
    {
        // 쓰러진 뒤에도 날던 부메랑 등이 나무를 베면 여기로 온다. 쓰러진 캐릭터는 회복 · 속도의 원천을 받지 않는다
        // (안 막으면 결과창 전 HUD 스태미나 바가 다시 차올랐다).
        if (bDead) return;
        healthComponent.StaminaRecover(statComponent.sourceOfStaminaRecoverAmount);
        statComponent.ActivateSourceOfSpeed();
    }

    // 시간제 이동속도 버프(속도의 원천 · 별길 걸음)가 걸려 있는 동안 헤이스트 연출을 따라다니게 한다.
    private void HasteStarted()
    {
        if (bDead) return;
        characterVisualComponent.PlayHaste();
    }

    private void HasteEnded(bool _bImmediate)
    {
        characterVisualComponent.StopHaste(_bImmediate);
    }

    private void SourceOfSpeedActivated(float _duration)
    {
        SourceOfSpeedActivatedEvent?.Invoke(_duration);
    }

    private void SourceOfSpeedForceEnded()
    {
        SourceOfSpeedForceEndedEvent?.Invoke();
    }

    private void StarPathSpeedBoostActivated(float _duration)
    {
        StarPathSpeedBoostActivatedEvent?.Invoke(_duration);
    }

    private void StarPathSpeedBoostForceEnded()
    {
        StarPathSpeedBoostForceEndedEvent?.Invoke();
    }

    private void AttackComboChanged(int _stack, bool _bForcedReset)
    {
        // 콤보 자체는 특성과 무관하게 쌓이므로, 벌목 리듬이 없으면 쌓이는 쪽은 알리지 않는다. 0으로 돌아가는 건 늘 알린다.
        if (_stack > 0 && statComponent.attackRythmSpeedMul <= 0f) return;

        AttackRythmStackChangedEvent?.Invoke(_stack, AxeComponent.MAX_ATTACK_COMBO_STACK, _bForcedReset);
    }
}
