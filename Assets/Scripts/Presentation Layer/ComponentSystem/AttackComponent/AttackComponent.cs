using System;
using System.Collections.Generic;
using UnityEngine;

public class AttackComponent : PComponent
{
    [SerializeField] private GameObject componentCenterPoint;

    public event Action AttackSuccessEvent;
    // ShockWaveMastery로 도끼는 헛치고 충격파만 나무를 맞췄을 때 - 내구도만 감소시키고 콤보는 쌓지 않기 위해 별도 이벤트로 분리
    public event Action ShockWaveOnlyHitEvent;
    public event Action<WeaponMode> WeaponModeChangedEvent;
    // 공격 범위 안에 나무가 하나도 없다가 처음 감지되었을 때/감지되어 있다가 전부 사라졌을 때만 발생(매 프레임, 감지 대상 교체 시엔 발생하지 않음)
    public event Action TreeDetectedEvent;
    public event Action TreeDetectionClearedEvent;
    // 회전 베기(Whirlwind)가 발동된 순간 - 캐릭터 스프라이트 360도 회전 연출용
    public event Action WhirlwindStrikeEvent;
    //외부 의존성
    private Camera mainCamera;

    //내부 의존성
    [Header("Attack Settings")]
    [SerializeField] private float maxAttackDistance = 0.15f; // 캐릭터로부터 공격 포인트가 떨어질 수 있는 최대 거리
    [SerializeField] private float attackRadius = 0.5f; // 충돌 탐지 판정 반경
    [SerializeField] private float ellipseAttackRadius = 1.5f; // 타원 공격 판정 반경
    [SerializeField] private float attackAngle = 55f; // 공격 범위 반각 (중심선으로부터 좌우 각도)
    // 평타 판정 여유. 표시기(셰이더)는 위의 반경·각도 그대로 그리고, 실제 판정·대상 외곽선만 이만큼 넉넉하게 본다.
    // 나무 중심이 표시선을 살짝 벗어나도 맞도록 해 "보이는데 안 맞는" 느낌을 줄인다. 회전 베기(360도, 이펙트 반경)에는 적용하지 않는다.
    [SerializeField] private float hitRadiusLeniency = 1.1f; // 판정 반경 배율
    [SerializeField] private float hitAngleLeniency = 8f; // 판정 반각에 더하는 각도(도)
    [SerializeField] private LayerMask targetLayer; // 공격 대상 레이어 (도끼용)
    [SerializeField] private float shockWaveSpawnOffset = 0.35f; // 충격파 생성 시 공격 지점으로부터의 오프셋

    [SerializeField] private Transform attackPointTransform;
    private Transform componentCenterTransform;

    //최적화를 위한 재사용 컬렉션
    private List<IStaticCollidable> collisionResults = new List<IStaticCollidable>(16);
    private List<IStaticCollidable> multiAttackResults = new List<IStaticCollidable>(16);
    // 회전베기 순차 타격 대상.
    // 대상 객체는 풀에서 재사용될 수 있으므로(나무) 맞힌 순간의 재사용 번호(나무)와 위치(모든 정적 대상)를 함께 기억해,
    // 사이에 사라졌다가 다른 자리에 새로 놓인 객체는 치지 않는다.
    private struct ExtraStrikeTarget
    {
        public IDamageable target;
        public TreeObj tree;
        public int reuseCount;
        public IStaticCollidable collidable;
        public Vector2 position;
    }

    private List<TreeObj> currentlyDetectedTrees = new List<TreeObj>(16);
    private List<TreeObj> previouslyDetectedTrees = new List<TreeObj>(16);

    private WeaponMode currentWeaponMode = WeaponMode.Axe;

    [Header("Gamepad Aim")]
    [SerializeField, Tooltip("패드 조준 시 캐릭터로부터 조준점을 띄울 거리. 게임플레이에는 영향이 없고 " +
        "기즈모·디버깅에서만 보인다. 조준점을 읽는 코드가 전부 '방향'만 쓰기 때문이다.")]
    private float gamepadAimRadius = 1.25f;

    // 스틱 중립 근처의 노이즈를 조준으로 치지 않기 위한 하한. 장치 전환 문턱값(0.5)보다 낮은데,
    // 여기서는 "패드를 쓰는 중"이 이미 확정된 상태라 더 미세한 조준까지 받아야 하기 때문이다.
    private const float GamepadAimDeadzoneSqr = 0.04f; // 0.2^2

    // 조준 스틱에서 손을 뗀 뒤 이 시간이 지나면 조준 오버라이드를 풀고 기본 동작(이동방향 조준)으로 돌아간다.
    // 실시간 기준(unscaled)인 이유는 슬로우모션·히트스톱 때문에 체감 대기 시간이 늘어나면 안 되기 때문이다.
    private const float GamepadAimHoldDuration = 1f;

    private Vector2 aimStickDirection = Vector2.zero;

    // 조준 방향이 한 프레임에 확 꺾일 때(스틱을 중립에 뒀다가 정반대로 미는 경우) 조준점이 순간이동하면
    // 인디케이터가 뚝뚝 끊겨 보인다. ArmComponent는 회전을 보간하므로 팔만 부드럽게 돌아오고
    // 인디케이터는 튀어서, 둘이 따로 노는 것처럼 어색해진다.
    //
    // 인디케이터만 따로 보간하면 그림과 실제 공격 판정 방향이 어긋나므로, 원본인 조준 방향 자체에
    // 각속도 제한을 건다. 조금씩 조준을 옮기는 평소 입력은 프레임당 변화가 이 한도보다 작아 그대로
    // 즉각 반응하고, 180도 급반전 같은 큰 점프에서만 제한이 걸린다.
    [SerializeField, Tooltip("패드 조준 방향이 1초에 돌 수 있는 최대 각도. 크면 즉각적이고 작으면 부드럽다. " +
        "900이면 180도 반전에 0.2초가 걸린다.")]
    private float gamepadAimTurnSpeed = 900f;

    // 실제로 적용 중인(각속도 제한을 거친) 패드 조준 방향. Vector2.zero는 "아직 기준 방향이 없다"는
    // 뜻이라, 다음 입력에서 보간 없이 곧바로 맞춘다.
    private Vector2 gamepadAimAppliedDir = Vector2.zero;

    /// <summary>
    /// 스프라이트가 바라볼 방향입니다. 0이면 "조준 방향을 그대로 쓰라"는 뜻입니다.
    ///
    /// 왼쪽 스틱만으로 플레이할 때는 조준과 스프라이트가 갈라집니다. 조준은 스틱이 가리키는 각도를
    /// 그대로 따라가지만(360°), 스프라이트는 8방향이라 그 각도를 그대로 쓰면 45° 경계에서 다시
    /// 떨리고 실제 이동 방향과도 어긋납니다. 그래서 스프라이트만 이동 입력의 8방향 값을 씁니다.
    ///
    /// 마우스나 오른쪽 스틱으로 조준하는 동안에는 0으로 비워, 예전처럼 조준 방향을 그대로 따라갑니다.
    /// </summary>
    public Vector2 facingOverrideDirection { get; private set; }

    // 조준 스틱 입력이 끊긴 뒤로 흐른 시간(실시간). 만료 판정에만 쓴다.
    // 시각(timestamp)이 아니라 누적값인 이유는, 조준 입력이 막혀 있는 동안 카운트를 멈춰야 하기 때문이다.
    private float aimStickIdleTime = 0f;

    private bool bAttack = false;
    private bool bCanRotate = true;
    private Vector2 lastMouseScreenPos;
    public Vector3 mouseTransform { get; private set; }

    private bool bCanSwap = false;

    private float detectionTimer = 0f;
    private const float detectionInterval = 0.2f;
    private List<IStaticCollidable> detectionResults = new List<IStaticCollidable>(16);
    private bool bTreesDetected = false;

    // 이중 버퍼용 리스트
    private List<IStaticCollidable> detectionResultsA = new List<IStaticCollidable>(16);
    public IStaticCollidable nearestTarget { get; private set; }

    private AxeExtraAttackCreator axeExtraAttackCreator;
    // 충격파 생성 지연 대기 객체(값이 바뀔 때만 재생성)와 마스터리 "충격파만 적중" 콜백 - 공격마다 재할당하지 않는다.
    private WaitForSeconds shockWaveCreateDelayWait;
    private float shockWaveCreateDelayWaitSeconds = -1f;
    private Action raiseShockWaveOnlyHitHandler;

    [SerializeField] private GameObject ellipseRadiusIndicator;
    private Material ellipseIndicatorMat;
    private static readonly int EllipseRadiusID = Shader.PropertyToID("_EllipseRadius");
    private static readonly int AttackDirID = Shader.PropertyToID("_AttackDir");
    // 인디케이터에 마지막으로 적용한 값. 같으면 머티리얼/Transform 세터를 건너뛴다(이 메서드만 인디케이터를 갱신한다).
    private float appliedIndicatorRadius = float.NaN;
    private Vector2 appliedIndicatorDir = new Vector2(float.NaN, float.NaN);
    private Vector3 appliedIndicatorPos = new Vector3(float.NaN, float.NaN, float.NaN);
    private static readonly int BaseColorID = Shader.PropertyToID("_BaseColor");

    // 휘두르기 튕김: 도끼를 휘두를 때(허공 포함) 공격 범위 표시기 전체가 바깥으로 튕겼다가 제자리로 돌아오며 잠깐 진하고 하얘진다.
    // 그림 전용이라 판정과 무관하다(셰이더가 그림만 키운다). _SwingPunch = 진행도 0~1, 음수면 평소 그림.
    private static readonly int SwingPunchID = Shader.PropertyToID("_SwingPunch");
    private const float SwingPunchDuration = 0.11f; // 진행도 0.25(약 0.03초)에 가장 크고, 도끼날이 조준 방향에 닿는 0.05초 무렵부터 돌아온다
    private float swingPunchElapsed = -1f;          // 음수면 튕김 중이 아니다

    private const float IndicatorFadeInDuration = 1f; // 인디케이터 활성화 시 알파가 0에서 복원되는 데 걸리는 시간
    private Coroutine indicatorFadeCoroutine;
    private float indicatorFullAlpha = 1f; // Initialize에서 1회만 캐싱되는 인디케이터의 원래 알파값(페이드인의 목표값)

    // 옵션 "캐릭터 조준 인디케이터 밝기"의 배율(0~1). 설정 적용 이벤트가 올 때만 갱신한다.
    // 값이 필요할 때마다 SettingsManager.Instance를 타지 않는 이유가 두 가지다.
    //  - SetEnable(false)는 씬 정리 경로에서도 불리는데, 그 시점의 Instance 게터는 이미 파괴된
    //    싱글턴을 되살려 정리되지 못한 오브젝트를 남긴다. (SettingsManager.HasInstance 주석 참고)
    //  - 페이드인 루틴이 매 프레임 목표값을 다시 계산하므로, 그때마다 SettingsData 구조체를
    //    통째로 복사해 오는 것을 피한다.
    private float crosshairBrightnessScale = 1f;

    private bool bCursorEnable = false;
    private bool bCanAttack = false;
    // 회전 베기(Whirlwind) 판정용 도끼 스윙 횟수. 나무를 실제로 맞췄는지와 무관하게
    // 스킬을 얻은 뒤 Attack()이 호출될 때마다 1씩 오르고, 3번째 스윙마다 회전 베기가 나간다.
    // 스킬을 얻기 전에는 세지 않으므로 획득 시점부터 정확히 3번째 스윙에 첫 회전 베기가 나온다.
    // (스킬은 한 번 얻으면 해제되지 않는다 - SkillCommand.Undo는 이 게임에서 쓰지 않는다.)
    // (예전에는 타격 성공 횟수 기준이라 회전 베기 스윙이 헛치면 카운터가 소비되지 않아
    //  다음 스윙에도 회전 베기가 연속으로 나가는 문제가 있었다.)
    private int whirlwindSwingCount = 0;
    private const int WhirlwindSwingInterval = 3;
    // 회전 베기의 기본 범위(평타 사거리 대비)·피해(도끼 피해 대비) 배율.
    private const float WhirlwindBaseRangeMultiplier = 2f;
    private const float WhirlwindBaseDamageMultiplier = 1.5f;

    // 회전베기 순차 타격: 범위 안 나무를 한 프레임에 다 치지 않고, 이펙트 칼날 머리가 지나가는 순서대로 친다.
    // 나무마다 맞는 시각은 칼날을 그리는 WhirlwindVFX와 같은 표로 구한다(WhirlwindVFX.GetSweepTime).

    private struct WhirlwindHit
    {
        public ExtraStrikeTarget target;
        public float time;
        public Vector2 direction;    // 회전베기 중심에서 나무 쪽(월드). 카메라 찍기 방향.
    }

    private Stack<List<WhirlwindHit>> whirlwindHitListPool;

    // 넉백 등으로 공격 범위 인디케이터가 조준 방향을 따라 도는 것을 일시적으로 막아야 할 때 사용
    private bool bIndicatorRotationLocked = false;
    public void SetRotationLocked(bool _locked)
    {
        bIndicatorRotationLocked = _locked;
    }

    public override void Initialize(ComponentCtx _ctx)
    {
        base.Initialize(_ctx);

        if (componentCenterPoint != null) componentCenterTransform = componentCenterPoint.transform;
        mainCamera = CameraFinder.Instance.PPMainCamera;

        axeExtraAttackCreator = GetComponent<AxeExtraAttackCreator>();
        if (axeExtraAttackCreator != null) axeExtraAttackCreator.Initialize(ctx);

        if (ellipseRadiusIndicator != null)
        {
            var renderer = ellipseRadiusIndicator.GetComponent<Renderer>();
            if (renderer != null)
            {
                ellipseIndicatorMat = renderer.material;
                // 이후 페이드인의 목표값으로 쓸 "원래" 알파값. 페이드 도중 SetEnable(false)로 끊기면
                // 머티리얼에 중간값(예: 0.4)이 남는데, 이걸 그대로 목표로 삼으면 재입장할 때마다
                // 인디케이터가 갈수록 흐려지므로 반드시 최초 1회 값을 고정해 둬야 한다.
                indicatorFullAlpha = ellipseIndicatorMat.GetColor(BaseColorID).a;
            }
        }

        // 옵션의 "캐릭터 조준 인디케이터 밝기"를 따라간다. 값을 매 프레임 읽는 것이 아니라
        // 적용 시점에만 머티리얼에 반영하면 되므로 이벤트를 구독한다.
        SettingsManager.Instance.OnGraphicsSettingsAppliedEvent -= HandleGraphicsSettingsApplied;
        SettingsManager.Instance.OnGraphicsSettingsAppliedEvent += HandleGraphicsSettingsApplied;
        HandleGraphicsSettingsApplied(SettingsManager.Instance.Current);

        BindEvents();

        if (NewGamePlusMode.IsActive) NGPlusSharedValues.ApplyAxeHitArea(ref ellipseAttackRadius, ref attackAngle, ref hitRadiusLeniency, ref hitAngleLeniency);
    }

    private void BindEvents()
    {
        if (ctx == null || ctx.inputManager == null)
            return;

        ctx.inputManager.inputReader.MouseMoveEvent -= MouseMove;
        ctx.inputManager.inputReader.MouseMoveEvent += MouseMove;

        ctx.inputManager.inputReader.AimEvent -= AimStickMoved;
        ctx.inputManager.inputReader.AimEvent += AimStickMoved;
    }

    private void ReleaseEvents()
    {
        if (ctx == null || ctx.inputManager == null)
            return;

        ctx.inputManager.inputReader.MouseMoveEvent -= MouseMove;
        ctx.inputManager.inputReader.AimEvent -= AimStickMoved;
    }

    /// <summary>
    /// 패드 조준 스틱 입력입니다. 방향만 기억하고, 실제 적용은 매 프레임 UpdateGamepadAim에서 합니다.
    /// </summary>
    private void AimStickMoved(Vector2 _stick)
    {
        AccumulateAimStickInput(_stick);
    }

    /// <summary>
    /// 조준 스틱 값을 받아 "조준 오버라이드" 상태를 갱신합니다. 이벤트(AimStickMoved)와
    /// 매 프레임 폴링(UpdateGamepadAim) 양쪽에서 같은 판정을 쓰기 위한 공용 진입점입니다.
    ///
    /// 스틱을 중립으로 놓아도 방향을 즉시 지우지 않는 것이 중요합니다. 지우면 손을 떼는 순간
    /// 캐릭터가 조준을 잃고 엉뚱한 방향으로 홱 돌아가 버립니다. 대신 마지막으로 겨눈 방향을
    /// 유지해 두고, GamepadAimHoldDuration이 지난 뒤에 UpdateGamepadAim에서 풀어 줍니다.
    /// </summary>
    private void AccumulateAimStickInput(Vector2 _stick)
    {
        if (_stick.sqrMagnitude < GamepadAimDeadzoneSqr)
            return;

        aimStickDirection = _stick.normalized;
        aimStickIdleTime = 0f;
    }

    /// <summary>
    /// 패드 조준을 매 프레임 다시 계산합니다.
    ///
    /// 매 프레임이어야 하는 이유가 마우스와 다릅니다. 마우스 조준점은 월드에 고정이지만,
    /// 패드 조준점은 "캐릭터로부터 일정 거리"라는 상대 좌표라서 캐릭터가 움직이면 같이 따라와야
    /// 합니다. 게다가 스틱을 기울인 채 가만히 있으면 입력 이벤트가 오지 않으므로,
    /// 이벤트에만 의존하면 조준점이 뒤처집니다.
    /// </summary>
    private void UpdateGamepadAim()
    {
        if (null == ctx || null == ctx.inputManager || null == ctx.inputManager.inputReader) return;

        // 마우스를 쓰는 동안에는 패드 조준이 끼어들지 않아야 한다.
        if (EInputDeviceType.Gamepad != ctx.inputManager.CurrentDevice)
        {
            facingOverrideDirection = Vector2.zero;
            // 마우스로 조준하던 위치는 스틱 방향과 아무 관계가 없다. 기준 방향을 비워 두어, 패드로
            // 돌아왔을 때 마우스가 있던 쪽에서 빙 돌지 않고 스틱이 가리키는 방향으로 바로 붙게 한다.
            gamepadAimAppliedDir = Vector2.zero;
            return;
        }

        // 스틱을 기울인 채 가만히 있으면 입력 이벤트가 오지 않으므로, 지금 기울어져 있는지는
        // 직접 읽어서 확인한다. 이게 없으면 "조준을 유지하는 중"이 입력 없음으로 오해되어
        // 1초 뒤에 조준이 이동방향으로 풀려 버린다.
        AccumulateAimStickInput(ctx.inputManager.inputReader.ReadAimStick());

        // UI가 열려 있거나 일시정지 중이면 조준 입력 자체가 막혀 있으므로, 그 시간은 "입력이 없었다"로
        // 세지 않는다. 인벤토리를 잠깐 열었다 닫았다는 이유로 조준이 풀리면 안 되기 때문이다.
        // 멈추기만 하고 초기화하지는 않으므로, 화면을 닫으면 열기 직전까지 세던 시간에서 이어 센다.
        bool bAimInputBlocked = EInputMode.Gameplay != ctx.inputManager.CurrentInputMode || 0f == Time.timeScale;

        if (false == bAimInputBlocked)
        {
            aimStickIdleTime += Time.unscaledDeltaTime;
        }

        // 조준 스틱 입력이 끊긴 지 일정 시간이 지나면 오버라이드를 풀고 기본 패드 조작으로 되돌린다.
        if (Vector2.zero != aimStickDirection && GamepadAimHoldDuration <= aimStickIdleTime)
        {
            aimStickDirection = Vector2.zero;
        }

        Vector2 targetAimDir = aimStickDirection;

        // 우측 조준 스틱을 쓰는 동안에는 스프라이트도 그 조준 방향을 따라간다. (예전 그대로)
        if (Vector2.zero != targetAimDir)
        {
            facingOverrideDirection = Vector2.zero;
        }
        // 왼쪽 스틱만 쓰는 동안에는 조준과 스프라이트가 갈라진다.
        //
        // 캐릭터가 실제로 이동 중일 때만 갱신하는 것이 중요하다. 조준에만 더 낮은 문턱값을 쓰면,
        // 스틱을 살짝 기울였을 때 캐릭터와 스프라이트는 가만히 있는데 팔만 따라 도는 상태가 된다.
        // (이동은 축 0.5 = 원시 기울기 약 0.525에서 시작한다 - GamepadMoveAxisPressPoint 주석 참고)
        // 멈춰 있으면 조준·스프라이트 모두 마지막으로 보던 방향을 유지한다.
        else if (Vector2.zero != ctx.moveInput)
        {
            // 조준은 스틱이 가리키는 각도를 그대로 따라간다. 8방향으로 끊으면 조준선과 팔이 툭툭 튄다.
            Vector2 _moveStick = ctx.inputManager.inputReader.ReadMoveStick();
            if (GamepadAimDeadzoneSqr <= _moveStick.sqrMagnitude)
            {
                targetAimDir = _moveStick.normalized;
            }

            // 스프라이트만은 이동 입력의 8방향 값을 그대로 쓴다. 실제로 이동하는 방향과 어긋나지 않게
            // 하려면 이동과 같은 값에서 나와야 한다. (경계 떨림은 InputReader가 이동 입력 단계에서
            // 이미 히스테리시스로 잡아 두었다)
            facingOverrideDirection = ctx.moveInput.normalized;
        }

        if (Vector2.zero == targetAimDir) return;

        Vector2 _appliedAimDir = RotateAimTowards(targetAimDir);

        Vector3 _aimWorldPos = transform.position + (Vector3)(_appliedAimDir * gamepadAimRadius);
        ApplyAimWorldPosition(_aimWorldPos);
    }

    /// <summary>
    /// 조준 방향을 목표 방향 쪽으로 gamepadAimTurnSpeed만큼만 돌립니다.
    ///
    /// Vector3.RotateTowards가 아니라 각도로 직접 도는 이유는, 두 방향이 정확히 반대일 때
    /// RotateTowards는 회전축이 정해지지 않아 XY 평면을 벗어날 수 있기 때문입니다. 하필 여기서
    /// 문제가 되는 입력이 바로 그 "정반대로 밀기"입니다.
    ///
    /// 조준 유지 시간(aimStickIdleTime)과 달리 여기서는 unscaled가 아닌 Time.deltaTime을 씁니다.
    /// ArmComponent의 회전 보간이 같은 기준이라, 슬로우모션·히트스톱에서 팔과 조준이 함께 느려져야
    /// 둘이 어긋나 보이지 않기 때문입니다.
    /// </summary>
    private Vector2 RotateAimTowards(Vector2 _targetDir)
    {
        if (Vector2.zero == gamepadAimAppliedDir || gamepadAimTurnSpeed <= 0f)
        {
            gamepadAimAppliedDir = _targetDir;
            return gamepadAimAppliedDir;
        }

        float _currentAngle = Mathf.Atan2(gamepadAimAppliedDir.y, gamepadAimAppliedDir.x) * Mathf.Rad2Deg;
        float _targetAngle = Mathf.Atan2(_targetDir.y, _targetDir.x) * Mathf.Rad2Deg;
        float _angle = Mathf.MoveTowardsAngle(_currentAngle, _targetAngle, gamepadAimTurnSpeed * Time.deltaTime);

        float _rad = _angle * Mathf.Deg2Rad;
        gamepadAimAppliedDir = new Vector2(Mathf.Cos(_rad), Mathf.Sin(_rad));
        return gamepadAimAppliedDir;
    }

    private void MouseMove(Vector2 _mouseScreenPos)
    {
        lastMouseScreenPos = _mouseScreenPos;

        if (/*bAttack ||*/ componentCenterTransform == null)
            return;

        UpdateAttackColliderPosition(_mouseScreenPos);
    }

    private void UpdateAttackColliderPosition(Vector2 _mouseScreenPos)
    {
        if (bCursorEnable == false || Time.timeScale == 0f)
            return;

        if (mainCamera == null)
            mainCamera = CameraFinder.Instance.PPMainCamera;

        if (mainCamera == null)
            return;

        // 마우스 화면 좌표를 그대로 넘긴다. ScreenToWorldPoint가 카메라의 pixelRect를 이미
        // 반영하므로, 화면 크기로 정규화한 뒤 pixelWidth를 다시 곱하는 리매핑을 하면 안 된다.
        //
        // 예전에는 그 리매핑을 했는데, 카메라가 화면 일부만 그리는 경우(UltraWideCropApplier가
        // Pillarbox를 켠 상태)에 pixelRect의 시작점을 두 번 빼게 되어 조준이 어긋났다.
        // 3440x1440이면 화면 오른쪽 끝을 가리켜도 시야의 83% 지점으로 계산된다.
        //
        // 크롭이 없는 해상도(Screen.width == pixelWidth)에서는 예전 계산과 결과가 같다.
        Vector3 _convertedMousePos = new Vector3(
            _mouseScreenPos.x,
            _mouseScreenPos.y,
            -mainCamera.transform.position.z
        );

        // 타격마다 카메라가 흔들리므로(ShakeCamera) 흔들림을 뺀 카메라 기준으로 바꾼다.
        // 그냥 변환하면 흔들리는 동안의 오프셋이 조준점에 섞여, 커서가 캐릭터 가까이 있을 때 충격파·타격 방향이 뒤집힌다.
        Vector3 mouseWorldPos = CameraMoveController.ScreenToWorldWithoutShake(mainCamera, _convertedMousePos);
        mouseWorldPos.z = 0;

        ApplyAimWorldPosition(mouseWorldPos);
    }

    /// <summary>
    /// 조준 지점을 캐릭터 기준의 방향으로 바꿔 실제로 적용합니다.
    /// 마우스(화면 좌표 → 월드 좌표)와 패드(스틱 방향 → 월드 좌표)가 이 지점에서 합류합니다.
    ///
    /// 조준 보정(에임 어시스트)은 쓰지 않기로 확정되어 제거했습니다. 마우스든 패드든
    /// 유저가 가리킨 방향을 그대로 따릅니다.
    /// </summary>
    private void ApplyAimWorldPosition(Vector3 _aimWorldPos)
    {
        // 각 진입점이 스스로를 지키도록 여기서도 검사한다. (패드 경로는 카메라를 거치지 않고 바로 들어온다)
        if (bCursorEnable == false || Time.timeScale == 0f)
            return;

        Vector3 mouseWorldPos = _aimWorldPos;
        Vector3 centerPos = transform.position;
        Vector3 direction = mouseWorldPos - centerPos;

        // 최소 거리 제한 (0.1 이하로 떨어지지 않도록 설정)
        float distance = direction.magnitude;
        if (distance < 0.1f)
        {
            if (direction.sqrMagnitude > 0.0001f)
            {
                mouseWorldPos = centerPos + direction.normalized * 0.1f;
            }
            else
            {
                mouseWorldPos = centerPos + Vector3.right * 0.1f;
            }
        }

        mouseTransform = mouseWorldPos;

        // 6. 위치 업데이트
        //
        // 예전에는 여기에 "캐릭터로부터 maxAttackDistance만큼 떨어진 지점으로 고정"하는 계산이
        // 있었지만, 그 결과가 담긴 지역 변수를 한 번도 쓰지 않고 아래 줄이 mouseWorldPos를 그대로
        // 대입해 버려서 실제로는 아무 효과가 없었다. 혼동을 없애려고 그 계산을 걷어냈다.
        //
        // 지워도 안전한 이유: attackPointTransform의 위치를 읽는 살아있는 코드(Attack,
        // UpdateIndicator, DetectNearestTarget, Character.UpdateFacingByAttackPoint,
        // Character.UpdateDroneFormation, ArmComponent.UpdateRotation/UpdatePositionOffset,
        // AxeComponent.SetFacingDir)는 전부 centerPos로부터의 "방향"만 정규화해서 쓰고
        // 거리는 읽지 않는다. 즉 그 계산을 되살리든 말든 게임 동작은 동일하다.
        attackPointTransform.position = mouseWorldPos;
    }

    public void Attack()
    {
        if (CollisionSystem.Instance == null || bCanAttack == false) return;

        // 회전 베기: 타격 성공 여부와 상관없이 도끼 스윙 3회마다 한 번. 헛스윙도 카운트에 포함된다.
        bool bIsWhirlwindStrike = false;
        if (ctx.characterStat.bWhirlWind)
        {
            whirlwindSwingCount = (whirlwindSwingCount + 1) % WhirlwindSwingInterval;
            bIsWhirlwindStrike = (whirlwindSwingCount == 0);
            if (NewGamePlusMode.IsActive) bIsWhirlwindStrike = NGPlusAxeRules.CountWhirlwind(gameObject);
        }

        Vector3 centerPos = transform.position;

        // 마스터리 충격파는 나무를 맞추지 않아도 스윙당 1회 굴린다. 실제 생성은 도끼 타격 여부가
        // 정해진 뒤(FireMasteryShockWave)에 한다 - 도끼가 헛쳤을 때만 "충격파가 나무를 맞추면 내구도 감소"를 걸어야 하기 때문.
        // 충격파+(새 게임+ 특성)는 확률 없이 스윙마다 확정으로, 마스터리와 같은 경로(허공 포함)로 나간다.
        // 일반 모드에서는 false라 아래 굴림 식이 예전과 똑같이(난수 소비 순서까지) 계산된다.
        bool bShockWavePlus = NewGamePlusMode.IsActive && ctx.characterStat.bShockWavePlus && axeExtraAttackCreator != null;
        bool bShockWaveTriggered = bShockWavePlus || (ctx.characterStat.bShockWaveMastery && axeExtraAttackCreator != null
            && UnityEngine.Random.Range(0f, 100f) < ctx.characterStat.shockWaveChance);

        float effectiveEllipseRadius = ellipseAttackRadius * ctx.characterStat.axeAttackRangeMultiplier;

        // 회전 베기 범위·피해 배율.
        float whirlwindRangeMultiplier = WhirlwindBaseRangeMultiplier;
        float whirlwindDamageMultiplier = WhirlwindBaseDamageMultiplier;
        if (NewGamePlusMode.IsActive) { whirlwindRangeMultiplier = NGPlusTuning.WhirlwindRangeMultiplier; whirlwindDamageMultiplier = NGPlusTuning.WhirlwindDamageMultiplier; }
        if (bIsWhirlwindStrike) effectiveEllipseRadius *= whirlwindRangeMultiplier;

        // 회전 베기 연출(VFX·360도 회전·카메라 흔들림)은 범위 안에 아무것도 없어도(헛스윙) 나가야 하므로
        // 탐색보다 먼저 발동한다. 타격 분기의 흔들림은 회전 베기일 때 건너뛰어 중복되지 않게 한다.
        WhirlwindVFX whirlwindVfx = null;
        if (bIsWhirlwindStrike)
        {
            whirlwindVfx = WhirlwindVFX.Spawn(centerPos, effectiveEllipseRadius);
            // 회전 베기는 360도라 부채꼴 튕김과 맞지 않으므로 끊는다(회전 베기 VFX가 대신 나온다).
            StopSwingPunch();
            WhirlwindStrikeEvent?.Invoke();
            CameraMoveController.Instance?.ShakeCamera(2f, 0.15f);
        }

        // 평타는 표시 반경보다 살짝 넉넉하게 판정한다(hitRadiusLeniency). 회전 베기는 이펙트 반경 그대로.
        float hitEllipseRadius = bIsWhirlwindStrike ? effectiveEllipseRadius : effectiveEllipseRadius * hitRadiusLeniency;

        // 1단계: 타원 판정 범위를 모두 포함할 수 있도록 타원의 장반경(hitEllipseRadius)으로 1차 탐색
        CollisionSystem.Instance.GetCollidablesInRadius(transform.position, hitEllipseRadius, targetLayer, collisionResults);

        int hitCount = collisionResults.Count;
        if (hitCount <= 0)
        {
            if (bShockWaveTriggered) FireMasteryShockWave(centerPos, false);
            return;
        }

        Vector3 attackDirVec = attackPointTransform.position - centerPos;
        Vector3 isoAttackDir = Vector3.right;
        if (attackDirVec.sqrMagnitude > 0.0001f)
        {
            isoAttackDir = new Vector3(attackDirVec.x, attackDirVec.y * 2f, 0f).normalized;
        }

        float cosThreshold = Mathf.Cos((attackAngle + hitAngleLeniency) * Mathf.Deg2Rad);
        float radiusSq = hitEllipseRadius * hitEllipseRadius;

        bool bMultiAttack = ctx.characterStat.bMultiAttack;
        multiAttackResults.Clear();

        IStaticCollidable nearestDamageable = null;
        float minDistanceSqr = float.MaxValue;

        // 이번 공격에서 실제로 타격한 나무 중 가장 가까운 것. 충격파는 공격당 한 번만 나가야 하므로
        // (아래 "공격당 1회 충격파" 주석 참고) 판정 기준이 될 나무 하나를 여기에 모은다.
        TreeObj shockWaveSourceTree = null;
        float shockWaveSourceDistSq = float.MaxValue;

        bool bAxeHit = false;

        for (int i = 0; i < hitCount; i++)
        {
            var target = collisionResults[i];

            // 묘목은 어떤 상호작용도 받지 않는다. 대상 후보에서 아예 빼야 가장 가까운 대상으로 묘목이 뽑혀
            // 그 뒤의 나무가 가려지거나, 묘목만 맞았는데 카메라가 흔들리는 일이 없다.
            if (target is IDamageable targetDamageable && !targetDamageable.bCanApplyDamage) continue;

            Vector3 targetPos = target.Position + target.Offset;

            // 2단계: 타원형 반지름(ellipseAttackRadius)으로 2차 필터링
            float isoDistSq = GetIsometricDistSq(targetPos, centerPos);
            if (isoDistSq > radiusSq) continue;

            Vector3 targetOffset = targetPos - centerPos;
            Vector3 targetDir = Vector3.right;
            if (targetOffset.sqrMagnitude > 0.0001f)
            {
                targetDir = new Vector3(targetOffset.x, targetOffset.y * 2f, 0f).normalized;
            }

            float dot = Vector2.Dot(isoAttackDir, targetDir);

            // 회전베기는 360도 전체를 친다.
            bool bHitByAngle = bIsWhirlwindStrike || (dot >= cosThreshold);

            if (bHitByAngle)
            {
                if (bIsWhirlwindStrike)
                {
                    multiAttackResults.Add(target);
                }
                else if (bMultiAttack && target is TreeObj)
                {
                    multiAttackResults.Add(target);
                }
                else
                {
                    if (isoDistSq < minDistanceSqr)
                    {
                        minDistanceSqr = isoDistSq;
                        nearestDamageable = target;
                    }
                }
            }
        }

        if (bIsWhirlwindStrike && multiAttackResults.Count > 0)
        {
            // 회전베기는 이펙트 칼날이 지나가는 순서대로 친다(QueueWhirlwindSweep). 내구도·콤보(AttackSuccessEvent)는
            // 예전처럼 휘두른 순간 한 번만 처리하고, 공격당 1회 충격파 판정 기준 나무도 여기서 정한다.
            shockWaveSourceTree = QueueWhirlwindSweep(centerPos, whirlwindDamageMultiplier, whirlwindVfx, out bool bAnyQueued);
            if (bAnyQueued)
            {
                AttackSuccessEvent?.Invoke();
                bAxeHit = true;
            }
        }
        else if (bMultiAttack && multiAttackResults.Count > 0)
        {
            CameraMoveController.Instance?.ShakeCamera(2f, 0.15f);
            bool bAnyHit = false;

            // 다중 공격으로 쓰러지는 나무들의 타일맵 쓰기를 루프가 끝날 때 한 번에 반영한다(결과는 같다 - TreeTileWriteBatch 참고).
            TreeTileWriteBatch.Begin();
            try
            {
                for (int i = 0; i < multiAttackResults.Count; i++)
                {
                    var target = multiAttackResults[i];
                    if (target is IDamageable damageable && damageable.bCanApplyDamage)
                    {
                        ProcessAxeHit(damageable, centerPos);
                        bAnyHit = true;

                        if (target is TreeObj hitTree)
                        {
                            float hitTreeDistSq = GetIsometricDistSq(target.Position + target.Offset, centerPos);
                            if (hitTreeDistSq < shockWaveSourceDistSq)
                            {
                                shockWaveSourceDistSq = hitTreeDistSq;
                                shockWaveSourceTree = hitTree;
                            }
                        }
                    }
                }
            }
            finally
            {
                TreeTileWriteBatch.End();
            }

            if (bAnyHit)
            {
                AttackSuccessEvent?.Invoke();
                bAxeHit = true;
            }
        }
        else if (nearestDamageable != null && nearestDamageable is IDamageable damageable && damageable.bCanApplyDamage)
        {
            CameraMoveController.Instance?.ShakeCamera(2f, 0.15f);
            ProcessAxeHit(damageable, centerPos);
            AttackSuccessEvent?.Invoke();
            bAxeHit = true;

            if (nearestDamageable is TreeObj singleHitTree)
            {
                shockWaveSourceTree = singleHitTree;
            }
        }

        if (bShockWaveTriggered) FireMasteryShockWave(centerPos, bAxeHit);

        // [새 게임+ 전용] 도끼군무가 평타에 맞은 가장 가까운 나무로 타겟을 바꾼다. 전리품이 없으면 아무 일도 없다.
        if (NewGamePlusMode.IsActive) NGPlusAxeDanceSystem.NotifySwingHit(shockWaveSourceTree);

        // [공격당 1회 충격파]
        // 마스터리가 없을 때의 충격파 판정이다. 원래 설계도 "가장 가까운 나무 하나를 기준으로
        // 공격당 한 번"이었다 - 다중 공격이 들어오기 전에는 이 판정이 nearestDamageable 블록 안에
        // 있었다. 다중 공격을 넣으면서 타격 처리가 ProcessAxeHit으로 묶여 대상마다 호출되자,
        // 이 판정도 함께 딸려 들어가 N그루를 때리면 충격파가 N번 굴러갔다. 생성 위치와 방향이
        // centerPos/마우스 방향으로 모두 같아서 같은 자리에 겹친 충격파 N개가 나가고 피해도
        // N배로 들어갔다. 판정을 여기로 올려 원래 의도대로 되돌린다.
        //
        // 마스터리 쪽(FireMasteryShockWave)은 "스윙당 1회"라 원래부터 중복이 없었고, 그대로 둔다.
        if (false == bShockWavePlus && false == ctx.characterStat.bShockWaveMastery && shockWaveSourceTree != null && axeExtraAttackCreator != null)
        {
            if (UnityEngine.Random.Range(0f, 100f) < ctx.characterStat.shockWaveChance)
            {
                Vector3 direction = (mouseTransform - centerPos).normalized;
                StartCoroutine(CreateShockWaveRoutine(centerPos, direction));
            }
        }
    }

    // 판정은 부메랑·드론·충격파의 마무리 벌목과 같은 함수를 쓴다(FinalAttackRule).
    private static bool IsHealthRatioAtOrBelow(IBaseHealthComponent _health, float _currentHp, float _maxHp, float _ratio)
    {
        return FinalAttackRule.IsHealthRatioAtOrBelow(_health, _currentHp, _maxHp, _ratio);
    }

    private void ProcessAxeHit(IDamageable damageable, Vector3 centerPos, float _damageScale = 1f, bool _bLumiTrigger = true)
    {
        // 이 타격으로 쓰러지는 나무는 플레이어 공격으로 벌목된 것이다(PlayerAttackDamageScope 참고).
        using var _playerAttackScope = PlayerAttackDamageScope.Enter();

        float damage = ctx.characterStat.axeDamage * _damageScale;
        int axeAccent = 0; // 이 타격에 붙은 보너스 연출 표시(TreeObj.AxeAccent*, 연출 전용)
        if (damageable.health != null)
        {
            float currentHp = damageable.health.GetCurrentHealth();
            float maxHp = damageable.health.GetMaxHealth();

            if (damageable is TreeObj && maxHp > 0f && IsHealthRatioAtOrBelow(damageable.health, currentHp, maxHp, ctx.characterStat.finalAttackHealthPercent))
            {
                damage = currentHp;
            }
            else
            {
                // N배 추가 데미지 효과는 서로 곱연산되지 않고, 원본 데미지 기준으로 각각 가산된다.
                float extraDamage = 0f;

                if (!damageable.health.bIsFirstDamage)
                {
                    extraDamage += damage * ctx.characterStat.helloDamageMul;
                    if (ctx.characterStat.helloDamageMul > 0f) axeAccent |= TreeObj.AxeAccentHello;
                }

                if (maxHp > 0f && IsHealthRatioAtOrBelow(damageable.health, currentHp, maxHp, 0.5f))
                {
                    extraDamage += damage * ctx.characterStat.weakPointDamageMul;
                    if (ctx.characterStat.weakPointDamageMul > 0f) axeAccent |= TreeObj.AxeAccentWeakPoint;
                }
                if (NewGamePlusMode.IsActive) extraDamage = NGPlusAxeRules.GetBonusDamage(ctx.characterStat, damageable.health, currentHp, maxHp, damage, out axeAccent);

                damage += extraDamage;
            }
        }

        bool bCritical = UnityEngine.Random.value < ctx.characterStat.criticalChance;
        if (bCritical)
        {
            damage *= ctx.characterStat.ciriticalDamageMul;
        }

        if (damageable is TreeObj hitTree)
        {
            if (0 != axeAccent)
            {
                if (centerPos.x > hitTree.transform.position.x) axeAccent |= TreeObj.AxeAccentFromRight;
                hitTree.SetPendingAxeAccent(axeAccent);
            }
            hitTree.TakeDamage(damage, true, bCritical);

            // 루미(새 게임+ 특성): 평타가 나무에 준 피해의 일정 비율로 추가 타격한다. 루미가 없으면 아무 일도 없다.
            if (true == _bLumiTrigger) LumiCompanion.ReportHit(hitTree, damage);
        }
        else
        {
            damageable.TakeDamage(damage);
        }

        // 충격파 판정은 여기에 두지 않는다. 이 메서드는 타격 대상마다 호출되므로 여기서 굴리면
        // 다중 공격 때 충격파가 대상 수만큼 생긴다. Attack()의 "[공격당 1회 충격파]"를 참고.
    }

    // 도끼 내구도는 "나무를 실제로 맞췄을 때"만 깎인다. 도끼가 맞췄다면 AttackSuccessEvent에서 이미 깎였으므로
    // 충격파는 추가로 깎지 않고, 도끼가 헛쳤다면 충격파가 나무를 처음 맞추는 순간 한 번 깎는다(콤보는 미적용).
    private void FireMasteryShockWave(Vector3 _centerPos, bool _bAxeHit)
    {
        Vector3 direction = (mouseTransform - _centerPos).normalized;
        if (raiseShockWaveOnlyHitHandler == null) raiseShockWaveOnlyHitHandler = RaiseShockWaveOnlyHit;
        StartCoroutine(CreateShockWaveRoutine(_centerPos, direction, _bAxeHit ? null : raiseShockWaveOnlyHitHandler));
    }

    private void RaiseShockWaveOnlyHit()
    {
        ShockWaveOnlyHitEvent?.Invoke();
    }

    private System.Collections.IEnumerator CreateShockWaveRoutine(Vector3 _position, Vector3 _direction, Action _onFirstTreeHit = null)
    {
        float createDelay = ctx.characterStat.shockWaveCreateDelay;
        if (shockWaveCreateDelayWait == null || shockWaveCreateDelayWaitSeconds != createDelay)
        {
            shockWaveCreateDelayWait = new WaitForSeconds(createDelay);
            shockWaveCreateDelayWaitSeconds = createDelay;
        }
        yield return shockWaveCreateDelayWait;

        SpawnShockWave(_position, _direction, _onFirstTreeHit);
    }

    private void SpawnShockWave(Vector3 _position, Vector3 _direction, Action _onFirstTreeHit)
    {
        if (axeExtraAttackCreator == null) return;

        Vector3 spawnPos = _position + (_direction * shockWaveSpawnOffset);
        ShockWave sw = axeExtraAttackCreator.CreateShockWave(spawnPos);
        if (sw != null)
        {
            sw.SetDirection(_direction);
            sw.SetFirstTreeHitCallback(_onFirstTreeHit);
            axeExtraAttackCreator.PlayShockWaveVisual(sw);
        }
    }

    private static ExtraStrikeTarget MakeStrikeTarget(IDamageable _target)
    {
        TreeObj tree = _target as TreeObj;
        IStaticCollidable collidable = _target as IStaticCollidable;
        return new ExtraStrikeTarget
        {
            target = _target,
            tree = tree,
            reuseCount = null != tree ? tree.ReuseCount : 0,
            collidable = collidable,
            position = null != collidable ? collidable.Position : Vector2.zero,
        };
    }

    /// <summary>미리 골라 둔 대상을 나중에 칠 때, 그 사이 쓰러졌거나 풀에서 다른 대상으로 다시 쓰인 객체는 거른다.</summary>
    private static bool IsStrikeTargetValid(in ExtraStrikeTarget _entry)
    {
        if (null == _entry.target || false == _entry.target.bCanApplyDamage) return false;

        // 맞힌 뒤 쓰러져 풀로 돌아갔거나, 그 사이 다른 자리의 새 나무로 다시 쓰인 객체는 건너뛴다.
        if (null != _entry.tree && (_entry.tree.IsPooled || _entry.tree.bDead || _entry.tree.ReuseCount != _entry.reuseCount)) return false;

        // 나무가 아닌 정적 대상은 재사용 번호가 없다. 맞힌 자리에서 옮겨졌으면 다른 대상으로 다시 놓인 것이다.
        if (null != _entry.collidable && (_entry.collidable.Position - _entry.position).sqrMagnitude > 0.0001f) return false;

        return true;
    }

    /// <summary>
    /// 회전베기 순차 타격을 건다. multiAttackResults의 대상마다 이펙트 칼날이 그 방향을 지나는 시각을 구해 그 순서대로 친다.
    /// 한 회전에 대상마다 한 번만 친다.
    /// 실제로 걸린 타격이 있으면 _bAnyQueued가 true이고, 걸린 나무 중 가장 가까운 것을 돌려준다(공격당 1회 충격파 판정용).
    /// _vfx(없으면 null)에는 칼날이 나무를 벨 때마다 그 자리를 알려 베인 자국과 불꽃을 낸다.
    /// </summary>
    private TreeObj QueueWhirlwindSweep(Vector3 _center, float _damageScale, WhirlwindVFX _vfx, out bool _bAnyQueued)
    {
        _bAnyQueued = false;

        if (null == whirlwindHitListPool) whirlwindHitListPool = new Stack<List<WhirlwindHit>>(2);
        List<WhirlwindHit> hits = 0 < whirlwindHitListPool.Count ? whirlwindHitListPool.Pop() : new List<WhirlwindHit>(32);
        hits.Clear();

        TreeObj nearestTree = null;
        float nearestDistSq = float.MaxValue;

        for (int i = 0; i < multiAttackResults.Count; i++)
        {
            IStaticCollidable target = multiAttackResults[i];
            if (false == (target is IDamageable damageable) || false == damageable.bCanApplyDamage) continue;

            Vector3 targetPos = target.Position + target.Offset;
            Vector3 offset = targetPos - _center;
            float time = WhirlwindVFX.GetSweepTime(offset);
            ExtraStrikeTarget strikeTarget = MakeStrikeTarget(damageable);
            Vector2 direction = (Vector2)offset;

            InsertWhirlwindHit(hits, new WhirlwindHit { target = strikeTarget, time = time, direction = direction });

            if (target is TreeObj tree)
            {
                float distSq = GetIsometricDistSq(targetPos, _center);
                if (distSq < nearestDistSq)
                {
                    nearestDistSq = distSq;
                    nearestTree = tree;
                }
            }
        }

        if (0 == hits.Count)
        {
            whirlwindHitListPool.Push(hits);
            return null;
        }

        _bAnyQueued = true;
        StartCoroutine(WhirlwindSweepRoutine(hits, _center, _damageScale, _vfx, null != _vfx ? _vfx.PlayId : 0));
        return nearestTree;
    }

    // 시각 순으로 끼워 넣는다(같은 시각이면 먼저 넣은 것이 앞). 한 번에 수십 그루라 삽입 정렬로 충분하다.
    private static void InsertWhirlwindHit(List<WhirlwindHit> _hits, WhirlwindHit _hit)
    {
        int index = _hits.Count;
        while (index > 0 && _hits[index - 1].time > _hit.time) index--;
        _hits.Insert(index, _hit);
    }

    private System.Collections.IEnumerator WhirlwindSweepRoutine(List<WhirlwindHit> _hits, Vector3 _center, float _damageScale, WhirlwindVFX _vfx, int _vfxPlayId)
    {
        try
        {
            float elapsed = 0f;
            int next = 0;

            while (next < _hits.Count)
            {
                // 귀환 확정·조작 잠금 등으로 공격할 수 없게 되면 남은 타격은 버린다.
                if (false == bCanAttack) yield break;

                if (_hits[next].time <= elapsed)
                {
                    // 같은 프레임에 칼날이 지난 나무들의 타일맵 쓰기는 한 번에 반영한다(TreeTileWriteBatch 참고).
                    TreeTileWriteBatch.Begin();
                    try
                    {
                        while (next < _hits.Count && _hits[next].time <= elapsed)
                        {
                            WhirlwindHit hit = _hits[next++];
                            if (false == IsStrikeTargetValid(hit.target)) continue;

                            // 새 게임+에서는 회전베기도 루미를 부른다. 일반 모드에서는 false라 루미 코드를 타지 않는다.
                            ProcessAxeHit(hit.target.target, _center, _damageScale, NewGamePlusMode.IsActive);

                            // 베인 자리(나무 판정점)에 베인 자국과 불꽃. 풀에서 다른 회전베기로 다시 쓰였으면 VFX가 번호로 거른다.
                            if (null != _vfx) _vfx.AddHit(_vfxPlayId, _center + (Vector3)hit.direction, hit.direction);
                        }
                    }
                    finally
                    {
                        TreeTileWriteBatch.End();
                    }
                }

                if (next >= _hits.Count) break;

                yield return null;
                elapsed += Time.deltaTime;
            }
        }
        finally
        {
            _hits.Clear();
            whirlwindHitListPool.Push(_hits);
        }
    }

    private void UpdateIndicator()
    {
        if (bIndicatorRotationLocked) return;
        if (ellipseRadiusIndicator == null || ellipseIndicatorMat == null) return;

        // 도끼 모드일 때 항상 표시
        bool bShow = (currentWeaponMode == WeaponMode.Axe);

        if (bShow)
        {
            Vector3 centerPos = transform.position;

            Vector3 attackDirVec = attackPointTransform.position - centerPos;
            Vector3 isoAttackDir = Vector3.right;
            if (attackDirVec.sqrMagnitude > 0.0001f)
            {
                isoAttackDir = new Vector3(attackDirVec.x, attackDirVec.y * 2f, 0f).normalized;
            }

            float effectiveEllipseRadius = ellipseAttackRadius * ctx.characterStat.axeAttackRangeMultiplier;
            Vector2 attackDir2D = (Vector2)isoAttackDir;

            // 셰이더 프로퍼티 업데이트(값이 바뀐 프레임에만)
            if (effectiveEllipseRadius != appliedIndicatorRadius)
            {
                appliedIndicatorRadius = effectiveEllipseRadius;
                ellipseIndicatorMat.SetFloat(EllipseRadiusID, effectiveEllipseRadius);
                ellipseRadiusIndicator.transform.localScale = new Vector3((effectiveEllipseRadius + 0.5f) * 2f, effectiveEllipseRadius + 0.5f, 1f);
            }

            if (attackDir2D.x != appliedIndicatorDir.x || attackDir2D.y != appliedIndicatorDir.y)
            {
                appliedIndicatorDir = attackDir2D;
                ellipseIndicatorMat.SetVector(AttackDirID, attackDir2D);
            }

            // 인디케이터 위치 업데이트(값이 바뀐 프레임에만)
            if (centerPos.x != appliedIndicatorPos.x || centerPos.y != appliedIndicatorPos.y || centerPos.z != appliedIndicatorPos.z)
            {
                appliedIndicatorPos = centerPos;
                ellipseRadiusIndicator.transform.position = centerPos;
            }
        }
    }

    /// <summary>
    /// 마우스 조준점을 마지막 커서 화면 좌표로 매 프레임 다시 계산합니다.
    ///
    /// 조준점은 월드 좌표로 저장되는데, 예전에는 마우스가 움직일 때(MouseMove)와 스윙이 끝날 때만 갱신했습니다.
    /// 그래서 마우스를 가만히 두고 캐릭터가 걷거나 넉백·대시로 밀리면, 화면상 커서는 같은 방향인데도 조준은
    /// 맵에 남겨진 예전 지점을 계속 가리켰습니다. 그 지점을 지나치면 충격파·타격이 갑자기 반대쪽으로 나갔습니다.
    /// 패드 조준(UpdateGamepadAim)이 매 프레임 캐릭터 기준으로 다시 계산하는 것과 같은 이유입니다.
    /// </summary>
    private void UpdateMouseAim()
    {
        // 아직 마우스 입력이 한 번도 없었거나 패드로 조준 중이면 마우스 좌표로 덮어쓰지 않는다.
        if (Vector2.zero == lastMouseScreenPos || componentCenterTransform == null) return;
        if (null == ctx || null == ctx.inputManager || EInputDeviceType.Gamepad == ctx.inputManager.CurrentDevice) return;

        UpdateAttackColliderPosition(lastMouseScreenPos);
    }

    private void Update()
    {
        UpdateGamepadAim();
        UpdateMouseAim();
        UpdateIndicator();
        UpdateSwingPunch();

        detectionTimer += Time.deltaTime;
        if (detectionTimer >= detectionInterval)
        {
            detectionTimer = 0f;
            DetectNearestTarget();
        }
    }

    // 도끼를 모루에 맡긴 동안(Character.DepositAxe) 공격 대상 탐지·나무 외곽선을 멈춘다. 기본값 false면 예전과 같다.
    private bool bTargetDetectionSuppressed = false;

    public void SetTargetDetectionSuppressed(bool _bSuppressed)
    {
        if (bTargetDetectionSuppressed == _bSuppressed) return;

        bTargetDetectionSuppressed = _bSuppressed;
        if (_bSuppressed)
        {
            nearestTarget = null;
            ClearDetectedTreeOutlines();
        }
    }

    private void DetectNearestTarget()
    {
        if (CollisionSystem.Instance == null) return;
        if (currentWeaponMode != WeaponMode.Axe || bTargetDetectionSuppressed)
        {
            nearestTarget = null;
            ClearDetectedTreeOutlines();
            return;
        }

        // 외곽선 대상은 실제 평타 판정(Attack)과 같은 넉넉한 범위로 고른다 - 외곽선이 켜진 나무 = 맞는 나무.
        float effectiveEllipseRadius = ellipseAttackRadius * ctx.characterStat.axeAttackRangeMultiplier * hitRadiusLeniency;

        // 1단계: 타원 판정 범위를 모두 포함할 수 있도록 타원의 장반경(effectiveEllipseRadius)으로 1차 탐색
        CollisionSystem.Instance.GetCollidablesInRadius(transform.position, effectiveEllipseRadius, targetLayer, detectionResults);

        int hitCount = detectionResults.Count;
        if (hitCount <= 0)
        {
            nearestTarget = null;
            ClearDetectedTreeOutlines();
            return;
        }

        Vector3 centerPos = transform.position;

        Vector3 attackDirVec = attackPointTransform.position - centerPos;
        Vector3 isoAttackDir = Vector3.right;
        if (attackDirVec.sqrMagnitude > 0.0001f)
        {
            isoAttackDir = new Vector3(attackDirVec.x, attackDirVec.y * 2f, 0f).normalized;
        }

        float cosThreshold = Mathf.Cos((attackAngle + hitAngleLeniency) * Mathf.Deg2Rad);
        float radiusSq = effectiveEllipseRadius * effectiveEllipseRadius;

        bool bMultiAttack = ctx.characterStat.bMultiAttack;
        currentlyDetectedTrees.Clear();

        IStaticCollidable nearest = null;
        float minDistanceSqr = float.MaxValue;

        for (int i = 0; i < hitCount; i++)
        {
            var target = detectionResults[i];

            // 묘목은 감지(아웃라인) 대상도 아니다. Attack()의 대상 선택과 같은 기준.
            if (target is IDamageable targetDamageable && !targetDamageable.bCanApplyDamage) continue;

            Vector3 targetPos = target.Position + target.Offset;

            // 2단계: 타원형 반지름(ellipseAttackRadius)으로 2차 필터링
            float isoDistSq = GetIsometricDistSq(targetPos, centerPos);

            if (isoDistSq > radiusSq) continue;

            Vector3 targetOffset = targetPos - centerPos;
            Vector3 targetDir = Vector3.right;
            if (targetOffset.sqrMagnitude > 0.0001f)
            {
                targetDir = new Vector3(targetOffset.x, targetOffset.y * 2f, 0f).normalized;
            }

            float dot = Vector2.Dot(isoAttackDir, targetDir);

            if (dot >= cosThreshold)
            {
                if (bMultiAttack && target is TreeObj tree)
                {
                    currentlyDetectedTrees.Add(tree);
                }
                else
                {
                    if (isoDistSq < minDistanceSqr)
                    {
                        minDistanceSqr = isoDistSq;
                        nearest = target;
                    }
                }
            }
        }

        nearestTarget = nearest;

        // 광역 공격 모드가 아니고 가장 가까운 대상이 나무라면 감지 목록에 추가
        if (!bMultiAttack && nearest is TreeObj nearestTree)
        {
            currentlyDetectedTrees.Add(nearestTree);
        }

        // 기존 감지 대상 중 제외된 대상들의 아웃라인 끄기
        for (int i = 0; i < previouslyDetectedTrees.Count; i++)
        {
            var oldTree = previouslyDetectedTrees[i];
            if (!currentlyDetectedTrees.Contains(oldTree))
            {
                oldTree.SetOutline(false);
            }
        }

        // 새로 감지된 대상들의 아웃라인 켜기
        for (int i = 0; i < currentlyDetectedTrees.Count; i++)
        {
            var newTree = currentlyDetectedTrees[i];
            if (!previouslyDetectedTrees.Contains(newTree))
            {
                newTree.SetOutline(true);
            }
        }

        // 리스트 스왑 (GC 할당 방지)
        var temp = previouslyDetectedTrees;
        previouslyDetectedTrees = currentlyDetectedTrees;
        currentlyDetectedTrees = temp;
        currentlyDetectedTrees.Clear();

        SetTreesDetected(previouslyDetectedTrees.Count > 0);
    }

    private void ClearDetectedTreeOutlines()
    {
        for (int i = 0; i < previouslyDetectedTrees.Count; i++)
        {
            previouslyDetectedTrees[i].SetOutline(false);
        }
        previouslyDetectedTrees.Clear();
        currentlyDetectedTrees.Clear();

        SetTreesDetected(false);
    }

    // 감지 상태가 실제로 바뀔 때(없음→있음, 있음→없음)만 이벤트를 발생시킨다. 감지된 나무가
    // 다른 나무로 바뀌거나 매 탐지 주기마다 호출되는 것은 상태 전환이 아니므로 무시한다.
    private void SetTreesDetected(bool _detected)
    {
        if (bTreesDetected == _detected)
            return;

        bTreesDetected = _detected;

        if (_detected)
            TreeDetectedEvent?.Invoke();
        else
            TreeDetectionClearedEvent?.Invoke();
    }

    private void OnDisable()
    {
        // GameObject가 꺼지면 Unity가 코루틴을 강제로 끝내지만 핸들은 그대로 남는다. 그대로 두면
        // 아직 페이드 중인 것으로 오인되어(HandleGraphicsSettingsApplied) 밝기 설정이 먹지 않고,
        // 머티리얼에도 중간 알파가 남은 채로 다시 켜진다.
        if (null == indicatorFadeCoroutine) return;

        indicatorFadeCoroutine = null;

        if (null == ellipseIndicatorMat) return;

        Color color = ellipseIndicatorMat.GetColor(BaseColorID);
        color.a = GetIndicatorTargetAlpha();
        ellipseIndicatorMat.SetColor(BaseColorID, color);
    }

    private void OnDestroy()
    {
        // ReleaseEvents는 ctx가 없으면 조기 반환하므로 설정 구독은 따로 끊는다.
        // 종료 중에 Instance 게터를 쓰면 싱글턴이 되살아나므로 HasInstance로 확인한다.
        if (true == SettingsManager.HasInstance)
        {
            SettingsManager.Instance.OnGraphicsSettingsAppliedEvent -= HandleGraphicsSettingsApplied;
        }

        ReleaseEvents();
    }

    private void OnDrawGizmos()
    {
        Vector3 centerPos = transform.position;
        float effectiveSearchRadius = attackRadius * (ctx != null ? ctx.characterStat.axeAttackRangeMultiplier : 1f);
        float effectiveEllipseRadius = ellipseAttackRadius * (ctx != null ? ctx.characterStat.axeAttackRangeMultiplier : 1f);

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(centerPos, maxAttackDistance);

        if (attackPointTransform != null)
        {
            Vector3 attackDirVec = attackPointTransform.position - centerPos;
            Vector3 isoAttackDir = Vector3.right;
            if (attackDirVec.sqrMagnitude > 0.0001f)
            {
                isoAttackDir = new Vector3(attackDirVec.x, attackDirVec.y * 2f, 0f).normalized;
            }

            // 1차 탐색 범위 (노란색 원 - 디버그용으로 연하게 표시 가능)
            Gizmos.color = new Color(1, 1, 0, 0.3f);
            Gizmos.DrawWireSphere(centerPos, effectiveSearchRadius);

            // 2차 타원 판정 범위 (빨간색 타원)
            Gizmos.color = Color.red;
            DrawWireEllipse(centerPos, effectiveEllipseRadius, effectiveEllipseRadius * 0.5f);

            // 설정된 각도 경계선 시각화 (아이소매트릭 비율 적용)
            Vector3 leftDir = Quaternion.Euler(0, 0, attackAngle) * isoAttackDir;
            Vector3 rightDir = Quaternion.Euler(0, 0, -attackAngle) * isoAttackDir;

            Vector3 leftBoundary = new Vector3(leftDir.x * effectiveEllipseRadius, leftDir.y * 0.5f * effectiveEllipseRadius, 0);
            Vector3 rightBoundary = new Vector3(rightDir.x * effectiveEllipseRadius, rightDir.y * 0.5f * effectiveEllipseRadius, 0);

            Gizmos.DrawLine(centerPos, centerPos + leftBoundary);
            Gizmos.DrawLine(centerPos, centerPos + rightBoundary);
        }
    }

    public Transform GetAttackPointTransform()
    {
        return attackPointTransform;
    }

    public void SetWeaponMode(WeaponMode _weaponMode)
    {
        currentWeaponMode = _weaponMode;
    }

    public void SwitchWeaponMode()
    {
        if (ctx == null || ctx.characterStat.bCanHunting == false || bCanRotate == false || bCanSwap == false) return;

        WeaponMode targetMode = (currentWeaponMode == WeaponMode.Axe) ? WeaponMode.Rifle : WeaponMode.Axe;

        currentWeaponMode = targetMode;
        WeaponModeChangedEvent?.Invoke(currentWeaponMode);

        ApplyWeaponChangeSpeedModifier();
    }

    private System.Collections.IEnumerator WeaponChangeSpeedModifierRoutine()
    {
        if (!ctx.bWhileChangingWeapon)
        {
            ctx.characterStat.AddActionState();
            ctx.bWhileChangingWeapon = true;
        }

        yield return new WaitForSeconds(ctx.characterStat.weaponChangeCoolTime);

        ctx.bWhileChangingWeapon = false;
        ctx.characterStat.RemoveActionState();
    }

    public void SetbAttack(bool _bAttack)
    {
        bAttack = _bAttack;

        if (false == bAttack)
        {
            // 키보드/마우스 모드일 때만 마우스 위치로 조준점을 갱신하고, 패드 모드일 때는 마우스 좌표로 덮어쓰지 않는다.
            if (null != ctx && null != ctx.inputManager && EInputDeviceType.Gamepad != ctx.inputManager.CurrentDevice)
            {
                UpdateAttackColliderPosition(lastMouseScreenPos);
            }
        }
    }

    public void SetbCanRotate(bool _bCanRotate)
    {
        bCanRotate = _bCanRotate;
    }

    public void GoToAxeMode()
    {
        if (null == ctx || false == bCanRotate || false == bCanSwap) return;
        if (WeaponMode.Axe == currentWeaponMode) return;

        currentWeaponMode = WeaponMode.Axe;
        WeaponModeChangedEvent?.Invoke(currentWeaponMode);

        ApplyWeaponChangeSpeedModifier();
    }

    public void GoToRifleMode()
    {
        if (null == ctx || false == ctx.characterStat.bCanHunting || false == bCanRotate || false == bCanSwap) return;
        if (WeaponMode.Rifle == currentWeaponMode) return;

        currentWeaponMode = WeaponMode.Rifle;
        WeaponModeChangedEvent?.Invoke(currentWeaponMode);

        ApplyWeaponChangeSpeedModifier();
    }

    private void ApplyWeaponChangeSpeedModifier()
    {
        if (null != ctx && null != ctx.characterStat)
        {
            StopCoroutine(nameof(WeaponChangeSpeedModifierRoutine));
            StartCoroutine(nameof(WeaponChangeSpeedModifierRoutine));
        }
    }

    public void SetbCanSwap(bool _boolean)
    {
        bCanSwap = _boolean;
    }

    public void ResetAttackComponent()
    {
        currentWeaponMode = WeaponMode.Axe;

        SetbCanSwap(false);
        SetbAttack(false);

        ClearDetectedTreeOutlines();
        nearestTarget = null;

        // 캐릭터는 DontDestroyOnLoad로 Town/Dungeon을 오가며 살아남으므로, 던전을 나가거나
        // 재시작할 때 회전 베기 스윙 카운터를 여기서 되돌려야 다음 던전이 항상 1번째 스윙부터 시작한다.
        whirlwindSwingCount = 0;
        if (NewGamePlusMode.IsActive) NGPlusAxeRules.ResetWhirlwind(gameObject);
    }

    public void Refresh()
    {

    }

    private float GetIsometricDistSq(Vector3 _p1, Vector3 _p2)
    {
        float _dx = _p1.x - _p2.x;
        float _dy = (_p1.y - _p2.y) * 2f;
        return _dx * _dx + _dy * _dy;
    }

    private void DrawWireEllipse(Vector3 _center, float _radiusX, float _radiusY)
    {
        int _segments = 32;
        float _angle = 0f;
        Vector3 _lastPoint = _center + new Vector3(Mathf.Cos(0) * _radiusX, Mathf.Sin(0) * _radiusY, 0);
        for (int i = 1; i <= _segments; i++)
        {
            _angle = i * 2 * Mathf.PI / _segments;
            Vector3 _nextPoint = _center + new Vector3(Mathf.Cos(_angle) * _radiusX, Mathf.Sin(_angle) * _radiusY, 0);
            Gizmos.DrawLine(_lastPoint, _nextPoint);
            _lastPoint = _nextPoint;
        }
    }

    /// <summary>
    /// 인디케이터가 도달해야 할 알파값입니다.
    /// 머티리얼에 작성된 원래 알파(indicatorFullAlpha)에 옵션의 밝기 설정을 곱한 값이며,
    /// 설정이 0이면 완전히 보이지 않습니다.
    ///
    /// 페이드인의 목표값과 페이드가 끊겼을 때 되돌릴 값이 모두 이 값이어야 하므로,
    /// indicatorFullAlpha를 직접 쓰지 말고 반드시 이 메서드를 거쳐야 합니다.
    /// </summary>
    private float GetIndicatorTargetAlpha()
    {
        return indicatorFullAlpha * crosshairBrightnessScale;
    }

    /// <summary>
    /// 밝기 설정이 적용되면 지금 떠 있는 인디케이터에도 곧바로 반영합니다.
    /// (옵션 창에서 슬라이더를 움직이는 동안의 실시간 미리보기 포함)
    /// </summary>
    private void HandleGraphicsSettingsApplied(SettingsData _data)
    {
        crosshairBrightnessScale = Mathf.Clamp01(_data.crosshairBrightness / SettingsData.SLIDER_MAX);

        if (null == ellipseIndicatorMat) return;

        // 페이드 중이면 코루틴이 매 프레임 목표값을 다시 읽으므로 여기서 건드리면 연출이 튄다.
        if (null != indicatorFadeCoroutine) return;

        Color _color = ellipseIndicatorMat.GetColor(BaseColorID);
        _color.a = GetIndicatorTargetAlpha();
        ellipseIndicatorMat.SetColor(BaseColorID, _color);
    }

    /// <summary>도끼 스윙 시작(AxeComponent.SwingStartedEvent). 공격 범위 표시기를 한 번 튕긴다. 튕기는 중에 다시 휘두르면 처음부터.</summary>
    public void PlaySwingPunch()
    {
        if (null == ellipseIndicatorMat) return;

        swingPunchElapsed = 0f;
        ellipseIndicatorMat.SetFloat(SwingPunchID, 0f);
    }

    private void UpdateSwingPunch()
    {
        if (swingPunchElapsed < 0f) return;

        swingPunchElapsed += Time.deltaTime;
        if (swingPunchElapsed >= SwingPunchDuration)
        {
            StopSwingPunch();
            return;
        }

        ellipseIndicatorMat.SetFloat(SwingPunchID, swingPunchElapsed / SwingPunchDuration);
    }

    private void StopSwingPunch()
    {
        if (swingPunchElapsed < 0f) return;

        swingPunchElapsed = -1f;
        if (null != ellipseIndicatorMat) ellipseIndicatorMat.SetFloat(SwingPunchID, -1f);
    }

    public void SetEnable(bool _boolean)
    {
        ellipseRadiusIndicator.gameObject.SetActive(_boolean);
        StopSwingPunch();

        if (null != indicatorFadeCoroutine)
        {
            StopCoroutine(indicatorFadeCoroutine);
            indicatorFadeCoroutine = null;
        }

        if (null == ellipseIndicatorMat) return;

        // 꺼진 오브젝트에서는 StartCoroutine이 시작되지 못하고 에러만 남으므로(원정 종료 상태의 방어가
        // 뚫렸을 때의 마지막 안전망), 어차피 보이지도 않는 페이드는 건너뛰고 목표 알파를 바로 써 둔다.
        if (_boolean && true == gameObject.activeInHierarchy)
        {
            indicatorFadeCoroutine = StartCoroutine(IndicatorFadeInRoutine());
        }
        else
        {
            // 페이드 도중 꺼졌다면(예: 던전→마을 이동) 머티리얼에 중간 알파값이 남아있을 수 있으므로,
            // 다음 SetEnable(true)이 항상 0에서 시작할 수 있도록 즉시 원래 알파로 되돌려 둔다.
            Color color = ellipseIndicatorMat.GetColor(BaseColorID);
            color.a = GetIndicatorTargetAlpha();
            ellipseIndicatorMat.SetColor(BaseColorID, color);
        }
    }

    private System.Collections.IEnumerator IndicatorFadeInRoutine()
    {
        Color color = ellipseIndicatorMat.GetColor(BaseColorID);
        color.a = 0f;
        ellipseIndicatorMat.SetColor(BaseColorID, color);

        float elapsed = 0f;
        while (elapsed < IndicatorFadeInDuration)
        {
            elapsed += Time.deltaTime;
            color.a = Mathf.Lerp(0f, GetIndicatorTargetAlpha(), elapsed / IndicatorFadeInDuration);
            ellipseIndicatorMat.SetColor(BaseColorID, color);
            yield return null;
        }

        color.a = GetIndicatorTargetAlpha();
        ellipseIndicatorMat.SetColor(BaseColorID, color);
        indicatorFadeCoroutine = null;
    }

    public bool IsCursorEnabled => bCursorEnable;

    public void SetCursorEnable(bool _boolean)
    {
        bool _wasEnabled = bCursorEnable;
        bCursorEnable = _boolean;

        // 조준은 MouseMove와 매 프레임(UpdateMouseAim) 갱신되지만, 켜는 순간 한 번 직접 계산해주지 않으면
        // 같은 프레임에 이 뒤로 이어지는 처리(UpdateFacingByAttackPoint 등)가 이전 방향을 그대로 보게 된다.
        // lastMouseScreenPos는 bCursorEnable이 false인 동안에도 계속 캐싱되므로(MouseMove 참고)
        // 여기서 곧바로 현재 커서 위치 기준으로 맞출 수 있다. 단, 패드 모드일 때는 마우스 위치로 덮어쓰지 않는다.
        if (_boolean && false == _wasEnabled && Vector2.zero != lastMouseScreenPos)
        {
            if (null != ctx && null != ctx.inputManager && EInputDeviceType.Gamepad != ctx.inputManager.CurrentDevice)
            {
                UpdateAttackColliderPosition(lastMouseScreenPos);
            }
        }
    }

    public void SetbCanAttack(bool _boolean)
    {
        bCanAttack = _boolean;
    }

    public void ResetAttackTransform()
    {
        if (componentCenterTransform != null && attackPointTransform != null)
        {
            Vector3 targetPos = componentCenterTransform.position;
            targetPos.y -= 2f;
            attackPointTransform.position = targetPos;
        }
    }

    /// <summary>
    /// 던전 입장처럼 "조준을 새로 시작하는" 시점에 패드 조준 상태를 기본 자세(정면 아래)로 되돌립니다.
    ///
    /// facingOverrideDirection은 마을에서 걸어다닐 때도 갱신되는데(UpdateGamepadAim은 던전 여부를
    /// 가리지 않는다), 스틱에서 손을 떼도 마지막 값이 그대로 남습니다. 그 상태로 던전에 들어서면
    /// 조준점은 정면 아래(ResetAttackTransform)인데 스프라이트만 마을에서 마지막으로 걷던 방향을
    /// 보게 되어, 캐릭터는 옆을 보고 도끼는 아래를 보는 어긋난 자세가 됩니다.
    /// </summary>
    public void ResetAimToDefaultPose()
    {
        aimStickDirection = Vector2.zero;
        aimStickIdleTime = 0f;
        facingOverrideDirection = Vector2.zero;
        gamepadAimAppliedDir = Vector2.zero; // 던전에 들어서며 정면 아래로 맞추는 자리라, 이전 방향에서 빙 돌면 안 된다

        // 마우스 조준은 SetCursorEnable이 이미 실제 커서 위치로 맞춰 두므로 정면 아래로 덮어쓰면 안 된다.
        if (null == ctx || null == ctx.inputManager || EInputDeviceType.Gamepad != ctx.inputManager.CurrentDevice)
            return;

        ResetAttackTransform();
    }
}
