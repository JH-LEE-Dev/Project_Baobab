using System;
using System.Collections.Generic;
using PresentationLayer.VFX;
using UnityEngine;

/// <summary>
/// 목표 방향으로 날아가다가 사거리(화면 경계 부근)에서 완전히 멈추고, 잠깐 멈춰있다가
/// 다시 가속하며 소유자에게 돌아오는 투사체. ShockWave.cs와 동일하게 오브젝트 풀에서
/// 재사용된다(BoomerangCreator). 회전 스프라이트는 Animator/애니메이션 클립이 아니라
/// CharacterAnimator처럼 스크립트에서 프레임 리스트를 직접 재생하는 방식으로 처리한다
/// (Boomerang_Base 본체 + Boomerang_Effect 덧그림을 같은 인덱스로 24fps 동시 반복).
/// 비행 중에는 afterimageInterval마다 그 순간의 Base 프레임을 그 자리에 잔상으로 남기고
/// 알파를 서서히 줄인다(BoomerangAfterimage).
///
/// Outbound(감속)와 Returning(가속)은 완전히 대칭이다: 같은 시간(outboundDuration) 동안
/// 같은 최고 속도(throwSpeed)를 기준으로 선형으로 감속/가속한다. Returning은 최고 속도에
/// 도달한 뒤에는 캐릭터까지 거리와 무관하게 그 속도를 그대로 유지하며 쫓아가고,
/// catchRadius 안에 들어오는 순간에만 즉시 흡수(Finish)된다 — 근접 시 별도로 감속하지
/// 않으므로 "캐릭터 코앞에서 속도가 줄어 계속 따라다니는" 현상이 없다.
/// </summary>
public class Boomerang : MonoBehaviour
{
    // BoomerangCreator가 구독해서 풀로 되돌리는 용도로만 사용한다 (ShockWave.ReturnToPoolEvent와 동일한 역할).
    public event Action<Boomerang> ReturnToPoolEvent;

    // Orbit: 새 게임+ 부메랑+ 나선 궤도(LaunchOrbit). 일반 부메랑은 이 단계를 쓰지 않는다.
    private enum Phase { Outbound, Holding, Returning, Orbit }

    [Header("Movement Settings")]
    [SerializeField] private float throwSpeed = 7f; // 던지는 순간의 최고 속도이자, 복귀 시 도달하는 최고 속도(대칭)
    [SerializeField] private float holdAtPeakDuration = 0.12f; // 사거리 끝에서 완전히 멈춰있는 시간
    [SerializeField] private float catchRadius = 0.25f;

    [Header("Sprite Animation (CharacterAnimator와 동일한 프레임 리스트 재생 방식)")]
    [SerializeField] private SpriteRenderer spriteRenderer; // Boomerang_Base
    [SerializeField] private SpriteRenderer effectSpriteRenderer; // Boomerang_Effect. 본체 바로 위에 덧그린다.
    [SerializeField] private List<Sprite> baseSprites;   // 비행 내내(왕복 전 구간) 반복 재생
    [SerializeField] private List<Sprite> effectSprites; // baseSprites와 같은 인덱스로 동시에 재생
    // 과열 상태로 던진 부메랑 전용(OverHeatBoomerang_Base/Effect). 비어 있으면 일반 리스트로 대체한다.
    [SerializeField] private List<Sprite> overheatBaseSprites;
    [SerializeField] private List<Sprite> overheatEffectSprites;
    [SerializeField] private float sampleRate = 24f;

    [Header("Effect 블룸 (HDR)")]
    // Effect 렌더러의 머티리얼(_HDRIntensity)에 곱하는 밝기. 1이면 원본 그대로, 1보다 크면 블룸이 은은하게 번진다.
    // 본체(Base)·잔상·그림자에는 적용하지 않는다. 플레이 중 인스펙터에서 바꾸면 바로 반영된다.
    [SerializeField, Min(0f)] private float effectHDRIntensity = 1.15f;
    [SerializeField, Min(0f)] private float overheatEffectHDRIntensity = 1.25f;

    [Header("Visual Size (공격 범위에 맞춤)")]
    // 스케일 1일 때 Boomerang_Base의 실제로 보이는(불투명) 가로폭(월드 유닛). 128x64 칸 안에서 그림이
    // 차지하는 폭은 프레임마다 89~96px인데, 가장 넓은 96px / 32PPU = 3.0. 리소스가 바뀌면 이 값만 다시 잰다.
    // 발사할 때 이 폭이 판정 지름(hitRadius * 2)과 같아지도록 스케일을 맞춰서, 눈에 보이는 부메랑 끝이
    // 곧 나무가 맞는 경계가 되게 한다("부메랑 범위" 스킬/과열로 hitRadius가 커지면 부메랑도 같이 커진다).
    [SerializeField] private float visualWidthAtUnitScale = 3f;

    [Header("Juice (몸에서 나올 때·들어올 때 스케일 연출 - 그림만 바뀌고 판정 범위 hitRadius는 그대로)")]
    // 나올 때: 작게 튀어나와 기준 크기를 살짝 넘겼다가(오버슈트) 제자리로 돌아온다.
    [SerializeField, Min(0.01f)] private float launchPopDuration = 0.3f;
    [SerializeField, Range(0f, 1f)] private float launchStartScale = 0.3f;
    [SerializeField, Min(0f)] private float launchOvershoot = 3f; // easeOutBack 계수. 3이면 최대 약 1.18배까지 부풀었다 돌아온다
    // 들어올 때: 몸에 닿기 catchJuiceDuration초 전부터 한 번 부풀었다가(catchSwellScale) 몸 안으로 빨려 들어가듯 줄어든다.
    // 남은 시간은 최고 속도 기준 거리로 잰다(복귀 막바지는 항상 최고 속도라 실제 시간과 거의 같다).
    [SerializeField, Min(0.01f)] private float catchJuiceDuration = 0.25f;
    [SerializeField, Min(0f)] private float catchSwellScale = 1.2f;
    [SerializeField, Range(0f, 1f)] private float catchSwellPortion = 0.4f; // 구간 중 부푸는 데 쓰는 비율. 나머지는 줄어드는 시간
    [SerializeField, Range(0f, 1f)] private float catchEndScale = 0.25f;

    [Header("Afterimage (잔상)")]
    [SerializeField] private float afterimageInterval = 0.15f; // 초당 약 6.7회. 기본 속도(7)에서 잔상 간격이 부메랑 폭(약 1유닛)과 비슷해 끊김 없이 이어져 보인다
    [SerializeField] private float afterimageFadeDuration = 0.45f;
    [SerializeField, Range(0f, 1f)] private float afterimageStartAlpha = 0.5f;

    [Header("Overheat Heat Trail (과열 전용 푸른 열기 꼬리)")]
    // BrandWrapGlow 머티리얼(M_BoomerangHeatTrail). 비어 있으면 이펙트를 만들지 않는다.
    // 꼬리·불씨와 칼날 끝 두 곳에서 회전 반대 방향으로 끌리는 불꽃 꼬리를 함께 그린다(VFX_BoomerangHeatTrail).
    [SerializeField] private Material heatTrailMaterial;

    [Header("Shadow (LogItem과 동일한 방식)")]
    [SerializeField] private SpriteRenderer shadowSpriteRenderer; // Shadow Material을 쓰는 별도 렌더러. 본체와 동일한 프레임을 매 프레임 그대로 따라간다.

    [Header("Damage Settings")]
    [SerializeField] private LayerMask targetLayer; // 나무(Tree) 레이어
    [SerializeField] private float hitRadius = 0.5f; // 현재 위치 기준 판정 반경. 타일 1칸(Grid CellSize x=1)의 지름과 맞도록 반지름 0.5로 설정.
    [SerializeField] private float damageInterval = 0.3f; // 왕복 전 구간(가는 길/오는 길 모두) 동안 이 주기로 판정

    private Phase phase;
    private Vector3 originPosition;
    private Vector3 moveDirection;
    private float maxDistance;
    private float outboundDuration; // 등감속 총 소요 시간(2*maxDistance/throwSpeed). Returning의 가속 시간도 동일하게 재사용해서 대칭을 맞춘다.
    private float outboundTimer;
    private float holdTimer;
    private float returnTimer;
    private Transform returnTarget;
    private Action onFinished;
    private Action<Boomerang> onFinishedWithSelf;

    // 새 게임+ 부메랑+ 나선 궤도 값(LaunchOrbit에서만 쓴다).
    private Transform orbitCenter;
    private float orbitStartAngle;
    private float orbitRadius;
    private float orbitTurns;
    private float orbitSecondsPerTurn;
    private float orbitTimer;
    private NGPlusBoomerangTeleportFollow ngPlusTeleportFollow; // 텔레포트 뒤 있던 자리에서 날아와 궤도를 되찾기. 부메랑+에서만 쓴다
    private NGPlusBoomerangContact ngPlusContact; // 닿는 순간 1회 타격 판정. LaunchOrbit에서만 만든다(일반 모드는 늘 null)
    private bool bNGPlusSilentLaunch; // 이번 발사에서 소리를 내지 않는다. LaunchOrbit이 Launch를 부르는 동안에만 켜진다(일반 모드는 늘 false)

    // 발사자(Character)가 기록해 두는 추적 문맥. 완료 콜백(Action<Boomerang>)에서 클로저 없이 읽는다.
    public ITreeObj TargetTree { get; set; }
    public bool LaunchedOverheat { get; set; }

    private float frameTimer;
    private int currentFrameIndex;
    // 이번 비행에서 넘긴 프레임 수(되감지 않음). 칼날 끝 불꽃 꼬리가 본체 회전 각도를 따라 도는 데 쓴다.
    private int spinFrameCount;
    // 본체 스프라이트(16프레임)는 4프레임마다 한 바퀴 돈다(꺾인 끝이 아래 → 오른쪽 → 위 → 왼쪽).
    private const float SpinFramesPerTurn = 4f;

    // 이번 비행에서 재생할 프레임 리스트. SetOverheat로 일반/과열 중 하나를 고른다.
    private List<Sprite> activeBaseSprites;
    private List<Sprite> activeEffectSprites;
    private bool bOverheatVisual;

    private static readonly int HDRIntensityID = Shader.PropertyToID("_HDRIntensity");
    private MaterialPropertyBlock effectMpb;

    private BoomerangAfterimage[] afterimages; // 링 버퍼. 페이드 시간 동안 동시에 보일 수 있는 최대 장수만큼 미리 만든다.
    private int nextAfterimageIndex;
    private float afterimageTimer;

    // 잔상과 같은 이유로 자식이 아닌 독립 루트 오브젝트다(부메랑이 회수돼도 꼬리가 끝까지 소멸). 과열로 던진 비행에서만 쓴다.
    private VFX_BoomerangHeatTrail heatTrail;
    private bool bHeatTrailActive;

    private float damage;

    // 과열 부메랑의 화상. 비율은 맞히는 순간의 과열 구간으로 정한다(충격파·드론과 같은 규칙). burnStat이 null이면 화상 없음.
    private StatComponent burnStat;
    private IOverheatComponent overheatSource;

    // 치명타는 발사 시점이 아니라 판정 틱마다 새로 굴린다. 확률과 배율은 발사 시점의 값을 스냅샷으로
    // 들고 있는데(피해·판정 범위와 같은 이유), 비행 중 스킬 레벨이 올라도 이미 날아간 부메랑의 기대값이
    // 도중에 바뀌지 않게 하기 위해서다. 과열 화상 비율만은 맞히는 순간의 과열 구간을 쓴다(위 burnStat 참고).
    private bool bCriticalEnabled;
    private float criticalChance;
    private float criticalDamageMul;
    // 마무리 벌목 특성: 남은 체력이 이 비율 이하인 나무는 남은 체력 전부를 받는다(0이면 꺼짐). BoomerangCreator가 발사마다 넘긴다.
    private float finalAttackHealthRatio;

    private float damageCheckTimer;
    private Vector2 lastDamageCheckPosition; // 터널링 방지: 직전 판정 시점의 위치. 이 위치~현재 위치 사이 선분 전체를 검사한다.
    private readonly List<IStaticCollidable> hitScanResults = new List<IStaticCollidable>(16);

    // 캐릭터가 던진 부메랑만 true(BoomerangCreator가 발사마다 덮어씀). 나무의 도끼용 진동(TreeImpact/TreeDestroy)은
    // 항상 끄고, 대신 가벼운 BoomerangImpact를 울린다 - 판정 한 번에 여러 그루가 맞아도
    // HapticPresets의 묶음 간격이 한 번으로 묶어준다.
    private bool bPlayHaptic;

    // 날아가는 동안 부메랑 위치를 따라다니는 3D 루프 사운드(SpinLoop). 볼륨은 AudioDatabase에서 작게 잡아 둔다.
    private AudioHandle spinLoopHandle = AudioHandle.Invalid;

    private CustomSortable customSortable;

    // 그림자는 본체 자식이라 본체 스케일에 오프셋까지 같이 줄어든다. 오프셋은 "공중에 떠 있는 높이"라
    // 크기와 무관하게 월드 기준으로 유지해야 하므로, 프리팹의 원래 위치를 기억해 두고 스케일로 나눠 보정한다.
    private Vector3 shadowBaseLocalPosition;

    // hitRadius에 맞춘 기준 스케일. 발사·회수 연출 배율은 이 값에 곱해 그림에만 적용한다.
    private float baseVisualScale = 1f;
    private float launchJuiceTimer;
    private float appliedJuiceMul = -1f;

    private bool isPaused; // WarningUI가 떠 있는 동안 그 자리에서 완전히 멈춘다 (이동/애니메이션/데미지 판정 전부 정지)
    private bool isDismissing; // 마을로 돌아가기 확정 시 축소 애니메이션 재생 중 (Update의 나머지 로직과 무관하게 별도 코루틴으로 처리)
    private Coroutine dismissRoutine;

    private float currentThrowSpeed;

    public bool IsActive { get; private set; }

    /// <summary>
    /// 속도 배율을 설정한다.
    /// </summary>
    public void SetSpeedMultiplier(float _multiplier)
    {
        currentThrowSpeed = throwSpeed * _multiplier;
    }

    /// <summary>
    /// 과열 부메랑으로 던졌는지에 따라 재생할 스프라이트(일반/과열 전용)를 고르고, 맞힌 나무에 걸 화상의 출처를 정한다.
    /// 화상 비율은 맞히는 순간 _overheatSource의 과열 수치로 _burnStat에서 읽는다(_overheatSource가 없으면 과열 0으로 본다).
    /// 풀에서 재사용되므로 BoomerangCreator가 발사마다 덮어쓴다. 과열 리스트가 비어 있으면 일반 리스트를 쓴다.
    /// </summary>
    public void SetOverheat(bool _bIsOverheat, StatComponent _burnStat, IOverheatComponent _overheatSource)
    {
        burnStat = _bIsOverheat ? _burnStat : null;
        overheatSource = _bIsOverheat ? _overheatSource : null;

        bool bUseOverheat = _bIsOverheat && overheatBaseSprites != null && overheatBaseSprites.Count > 0;
        activeBaseSprites = bUseOverheat ? overheatBaseSprites : baseSprites;
        activeEffectSprites = bUseOverheat && overheatEffectSprites != null && overheatEffectSprites.Count > 0
            ? overheatEffectSprites
            : effectSprites;

        bOverheatVisual = bUseOverheat;
        bHeatTrailActive = _bIsOverheat; // 스프라이트 리스트 유무와 무관하게 과열로 던졌으면 열기 꼬리를 쓴다
        ApplyEffectHDR();
    }

    // TreeVisualComponent.ApplyHDRToRenderer와 같은 방식: 공유 머티리얼은 건드리지 않고 Effect 렌더러에만 덮어쓴다.
    private void ApplyEffectHDR()
    {
        if (effectSpriteRenderer == null) return;

        effectMpb ??= new MaterialPropertyBlock();
        effectSpriteRenderer.GetPropertyBlock(effectMpb);
        effectMpb.SetFloat(HDRIntensityID, bOverheatVisual ? overheatEffectHDRIntensity : effectHDRIntensity);
        effectSpriteRenderer.SetPropertyBlock(effectMpb);
    }

#if UNITY_EDITOR
    // 플레이 중 인스펙터에서 HDR 값을 조절하면 날아가는 중인 부메랑에도 바로 보이게 한다.
    private void OnValidate()
    {
        // 프리팹 에셋 자체(scene 무효)에는 쓰지 않고, 씬에 떠 있는 인스턴스만 갱신한다.
        if (Application.isPlaying && gameObject.scene.IsValid())
        {
            ApplyEffectHDR();
        }
    }
#endif

    /// <summary>
    /// BoomerangCreator가 풀에서 꺼낼 때(OnGet) 설정하는 공격력. 도끼 스탯과 무관한 부메랑 전용 값이다.
    /// </summary>
    public void SetDamage(float _damage)
    {
        damage = _damage;
    }

    /// <summary>
    /// 치명타 설정을 넘긴다. 예전에는 BoomerangCreator가 발사 시점에 한 번만 굴려 damage에 곱해
    /// 넣었는데, 판정은 왕복 내내 damageInterval마다 계속 일어나므로 <b>한 부메랑이 왕복 전체를
    /// 통째로 치명타이거나 통째로 아니거나</b>가 되어 편차가 지나치게 컸다. 이제 판정 틱마다
    /// 새로 굴린다(ApplyDamageInRange 참고).
    /// </summary>
    public void SetCritical(bool _enabled, float _chance, float _damageMul)
    {
        bCriticalEnabled = _enabled;
        criticalChance = _chance;
        criticalDamageMul = _damageMul;
    }

    /// <summary>마무리 벌목 특성 비율(StatComponent.finalAttackHealthPercent, 0~1). 풀에서 재사용되므로 발사마다 덮어쓴다.</summary>
    public void SetFinalAttack(float _healthRatio)
    {
        finalAttackHealthRatio = _healthRatio;
    }

    /// <summary>
    /// "부메랑 범위" 스킬 값을 반영하기 위해 BoomerangCreator가 풀에서 꺼낼 때(OnGet) 판정 반경을 덮어쓴다.
    /// </summary>
    public void SetHitRadius(float _hitRadius)
    {
        hitRadius = Mathf.Max(_hitRadius, 0f);
    }

    /// <summary>
    /// "부메랑 공격 속도" 스킬 값을 반영하기 위해 BoomerangCreator가 풀에서 꺼낼 때(OnGet) 판정 주기를 덮어쓴다.
    /// </summary>
    public void SetDamageInterval(float _damageInterval)
    {
        damageInterval = Mathf.Max(_damageInterval, 0.01f);
    }

    /// <summary>
    /// 타격 진동을 울릴지. 플레이어(캐릭터)가 던진 부메랑만 true다.
    /// </summary>
    public void SetPlayHaptic(bool _bPlayHaptic)
    {
        bPlayHaptic = _bPlayHaptic;
    }

    /// <summary>
    /// 완료 콜백으로 부메랑 자신을 넘기는 오버로드. 호출자가 발사마다 클로저를 만들지 않고 캐싱된 핸들러 하나를 재사용할 수 있다.
    /// </summary>
    public void Launch(Vector3 _origin, Vector3 _direction, float _maxDistance, Transform _returnTarget, Action<Boomerang> _onFinished)
    {
        Launch(_origin, _direction, _maxDistance, _returnTarget, (Action)null);
        onFinishedWithSelf = _onFinished;
    }

    /// <summary>
    /// 부메랑을 발사한다. _returnTarget은 매 프레임 위치를 다시 읽으므로, 캐릭터가 이동 중이어도
    /// 그 방향으로 자연스럽게 돌아온다. _onFinished는 왕복이 끝나 풀로 돌아가기 직전에 1회 호출된다.
    /// </summary>
    public void Launch(Vector3 _origin, Vector3 _direction, float _maxDistance, Transform _returnTarget, Action _onFinished)
    {
        transform.position = _origin;
        originPosition = _origin;
        moveDirection = _direction.sqrMagnitude > 0.0001f ? _direction.normalized : Vector3.right;
        maxDistance = Mathf.Max(_maxDistance, 0.1f);
        returnTarget = _returnTarget;
        onFinished = _onFinished;
        onFinishedWithSelf = null;

        if (currentThrowSpeed <= 0f) currentThrowSpeed = throwSpeed;

        // 등감속 운동 공식(d = v0*t - 0.5*a*t^2, v = v0 - a*t)에서 유도되는 총 소요 시간(t = 2d/v0).
        // ease-out 곡선 1-(1-t)^2 의 t=0 기울기가 throwSpeed와 정확히 일치하도록 이 값으로 정규화한다.
        outboundDuration = Mathf.Max(2f * maxDistance / Mathf.Max(currentThrowSpeed, 0.01f), 0.01f);
        outboundTimer = 0f;
        holdTimer = 0f;
        returnTimer = 0f;
        phase = Phase.Outbound;
        IsActive = true;

        frameTimer = 0f;
        currentFrameIndex = 0;
        spinFrameCount = 0;
        ApplyCurrentFrame();

        afterimageTimer = 0f;

        damageCheckTimer = 0f;
        lastDamageCheckPosition = _origin;

        isPaused = false;
        isDismissing = false;
        dismissRoutine = null;
        ApplyVisualScale();

        if (true == bHeatTrailActive && null != heatTrail)
        {
            heatTrail.Begin();
        }

        // 새 게임+ 부메랑+는 여러 개가 함께 떠도 소리는 첫 번째 하나만 낸다(LaunchOrbit). 이 아래에는 소리 재생만 둔다.
        if (NewGamePlusMode.IsActive && bNGPlusSilentLaunch) return;

        Sound.Play(SoundID.SpinStart, _origin);
        StopSpinLoop(); // 풀 재사용 시 이전 비행의 루프가 남아 있지 않도록
        spinLoopHandle = Sound.PlayTracked(SoundID.SpinLoop, _origin);
    }

    /// <summary>
    /// 새 게임+ 부메랑+. 캐릭터(_center) 몸에서 나와 나선으로 반지름까지 퍼진 뒤 둘레를 돌고, 다시 몸으로 들어온다.
    /// 감지 없이 늘 돈다. 중심은 매 프레임 다시 읽어 캐릭터에 지연 없이 붙어 다닌다.
    /// 기존 Launch를 그대로 거쳐 발사 처리(소리·그림·판정 초기화)를 같게 한 뒤 단계만 Orbit으로 바꾼다.
    /// _bPlaySound가 false면 시작음·회전음을 내지 않는다(함께 뜬 부메랑 중 하나만 소리를 낸다).
    /// </summary>
    public void LaunchOrbit(Transform _center, float _startAngle, float _radius, float _turns, float _secondsPerTurn, Action<Boomerang> _onFinished, bool _bPlaySound)
    {
        bNGPlusSilentLaunch = false == _bPlaySound;
        Launch(_center.position, Vector3.right, 0.1f, _center, (Action)null);
        bNGPlusSilentLaunch = false;
        onFinishedWithSelf = _onFinished;

        orbitCenter = _center;
        orbitStartAngle = _startAngle;
        orbitRadius = Mathf.Max(0f, _radius);
        orbitTurns = Mathf.Max(0.01f, _turns);
        orbitSecondsPerTurn = Mathf.Max(0.05f, _secondsPerTurn);
        orbitTimer = 0f;
        phase = Phase.Orbit;
        ngPlusTeleportFollow.Reset(_center);
        ngPlusContact = NGPlusBoomerangContact.Begin(ngPlusContact, _center.position, hitRadius, targetLayer.value, damage,
            bCriticalEnabled, criticalChance, criticalDamageMul, finalAttackHealthRatio, burnStat, overheatSource, bPlayHaptic, GetHashCode());
    }

    // 나선 궤도: 바퀴 진행 0 → orbitTurns. 처음 OutTurns 동안 반지름 0 → R(작은 고리를 그리며 퍼짐), 마지막 InTurns 동안 R → 0(몸으로 들어옴).
    // 등각이라 세로는 가로의 0.5배 타원.
    private void UpdateOrbit()
    {
        if (null == orbitCenter)
        {
            Finish();
            return;
        }

        orbitTimer += Time.deltaTime;
        orbitTimer = ngPlusTeleportFollow.Step(orbitTimer, orbitTurns * orbitSecondsPerTurn - catchJuiceDuration, Time.deltaTime);
        orbitTimer = NGPlusBoomerangOrbit.WrapInfiniteTimer(orbitTimer, orbitTurns, orbitSecondsPerTurn);
        float turnPos = orbitTimer / orbitSecondsPerTurn;
        if (turnPos >= orbitTurns)
        {
            Finish();
            return;
        }

        transform.position = orbitCenter.position + GetOrbitOffset(turnPos);
        ngPlusTeleportFollow.Apply(transform);
        ngPlusContact.Tick(transform.position);
    }

    private Vector3 GetOrbitOffset(float _turnPos)
    {
        float outTurns = Mathf.Min(NGPlusTuning.BoomerangOrbitOutTurns, orbitTurns * 0.5f);
        float inTurns = Mathf.Min(NGPlusTuning.BoomerangOrbitInTurns, orbitTurns * 0.5f);
        float f = 1f;
        if (_turnPos < outTurns) f = SmoothStep01(_turnPos / outTurns);
        else if (_turnPos > orbitTurns - inTurns) f = SmoothStep01((orbitTurns - _turnPos) / inTurns);

        float a = orbitStartAngle + _turnPos * (Mathf.PI * 2f);
        float r = orbitRadius * f;
        return new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r * 0.5f, 0f);
    }

    private static float SmoothStep01(float _t)
    {
        _t = Mathf.Clamp01(_t);
        return _t * _t * (3f - 2f * _t);
    }

    private void StopSpinLoop()
    {
        if (!spinLoopHandle.IsValid) return;

        Sound.StopTracked(spinLoopHandle);
        spinLoopHandle = AudioHandle.Invalid;
    }

    // hitRadius는 BoomerangCreator가 Launch 직전에 SetHitRadius로 넣어주므로(스킬/과열 반영), 여기서 매 발사마다
    // 다시 계산한다. DismissRoutine은 이 스케일에서 0으로 줄이고, 잔상은 lossyScale을 그대로 복사한다.
    private void ApplyVisualScale()
    {
        float scale = visualWidthAtUnitScale > 0f ? (hitRadius * 2f) / visualWidthAtUnitScale : 1f;
        baseVisualScale = Mathf.Max(scale, 0.01f);

        // 몸에서 막 나온 순간의 작은 크기부터 시작한다(UpdateJuiceScale이 이어서 키운다).
        launchJuiceTimer = 0f;
        appliedJuiceMul = -1f;
        SetJuiceScale(launchStartScale);
    }

    // 기준 스케일에 연출 배율을 곱해 그림에만 반영한다. 판정(hitRadius)·열기 꼬리 폭은 건드리지 않는다.
    private void SetJuiceScale(float _mul)
    {
        if (Mathf.Approximately(_mul, appliedJuiceMul)) return;
        appliedJuiceMul = _mul;

        float scale = Mathf.Max(baseVisualScale * _mul, 0.001f);
        transform.localScale = new Vector3(scale, scale, 1f);

        // 그림자 오프셋은 공중 높이라 크기와 무관하게 월드 기준을 유지한다(연출로 작아질 때도 같다).
        if (shadowSpriteRenderer != null)
        {
            shadowSpriteRenderer.transform.localPosition = shadowBaseLocalPosition / scale;
        }
    }

    // 발사 직후 팝(easeOutBack)과 회수 직전 부풀었다 빨려 드는 연출. 두 구간이 겹치면(아주 짧은 왕복) 배율을 곱한다.
    private void UpdateJuiceScale(float _deltaTime)
    {
        float mul = 1f;

        if (launchJuiceTimer < launchPopDuration)
        {
            launchJuiceTimer += _deltaTime;
            float t = Mathf.Clamp01(launchJuiceTimer / launchPopDuration);
            mul *= Mathf.LerpUnclamped(launchStartScale, 1f, EaseOutBack(t, launchOvershoot));
        }

        if (phase == Phase.Returning && returnTarget != null)
        {
            float distToCatch = Vector3.Distance(returnTarget.position, transform.position) - catchRadius;
            float remainingTime = Mathf.Max(distToCatch, 0f) / Mathf.Max(currentThrowSpeed, 0.01f);
            if (remainingTime < catchJuiceDuration)
            {
                mul *= EvaluateCatchCurve(1f - remainingTime / catchJuiceDuration);
            }
        }
        else if (phase == Phase.Orbit)
        {
            // 부메랑+: 궤도가 끝나 몸에 닿기까지 남은 시간으로 같은 회수 연출을 건다.
            float remainingTime = orbitTurns * orbitSecondsPerTurn - orbitTimer;
            if (remainingTime < catchJuiceDuration)
            {
                mul *= EvaluateCatchCurve(1f - Mathf.Max(remainingTime, 0f) / catchJuiceDuration);
            }
        }

        SetJuiceScale(mul);
    }

    // _p: 0(연출 시작) → 1(몸에 닿는 순간). 앞부분은 1 → catchSwellScale로 부풀고, 뒷부분은 catchEndScale까지 가속하며 줄어든다.
    private float EvaluateCatchCurve(float _p)
    {
        float swellPortion = Mathf.Clamp(catchSwellPortion, 0.01f, 0.99f);
        if (_p < swellPortion)
        {
            float u = _p / swellPortion;
            return Mathf.Lerp(1f, catchSwellScale, 1f - (1f - u) * (1f - u)); // ease-out
        }

        float v = (_p - swellPortion) / (1f - swellPortion);
        return Mathf.Lerp(catchSwellScale, catchEndScale, v * v); // ease-in
    }

    private static float EaseOutBack(float _t, float _c1)
    {
        float u = _t - 1f;
        return 1f + (_c1 + 1f) * u * u * u + _c1 * u * u;
    }

    /// <summary>
    /// 캐릭터가 죽거나 던전을 나가는 등, 왕복이 끝나기 전에 강제로 회수해야 할 때 사용한다.
    /// </summary>
    public void ForceStop()
    {
        if (!IsActive) return;

        if (dismissRoutine != null)
        {
            StopCoroutine(dismissRoutine);
            dismissRoutine = null;
        }

        // 정상 회수(Finish)와 달리 강제 회수는 캐릭터 사망/던전 이탈 등이라 남은 잔상도 바로 지운다.
        HideAllAfterimages();
        if (null != heatTrail) heatTrail.Clear();
        Finish();
    }

    /// <summary>
    /// WarningUI가 뜨는 동안 그 자리에서 완전히 멈춘다. 이동/애니메이션/데미지 판정이 모두 정지된다.
    /// </summary>
    public void Pause()
    {
        if (!IsActive || isDismissing) return;
        isPaused = true;
        SetAfterimagesPaused(true);
        if (null != heatTrail) heatTrail.SetPaused(true);
        Sound.SetTrackedVolume(spinLoopHandle, 0f); // 제자리에 멈춰 있는 동안 회전음이 계속 나면 어색하므로 잠시 끈다
    }

    /// <summary>
    /// Pause() 이전 상태 그대로 이어서 다시 움직인다.
    /// </summary>
    public void Resume()
    {
        if (!IsActive || isDismissing) return;
        isPaused = false;
        SetAfterimagesPaused(false);
        if (null != heatTrail) heatTrail.SetPaused(false);
        Sound.SetTrackedVolume(spinLoopHandle, 1f);
    }

    /// <summary>
    /// 마을로 돌아가기가 확정됐을 때 호출한다. 그 자리에서 스케일을 0으로 줄이며 사라진 뒤 풀로 돌아간다.
    /// </summary>
    public void DismissWithShrink(float _duration = 0.25f)
    {
        if (!IsActive || isDismissing) return;

        isDismissing = true;
        isPaused = true; // 축소되는 동안 이동/판정/애니메이션은 멈춘 상태를 유지
        SetAfterimagesPaused(false); // Pause()로 멈춰있던 잔상은 본체가 줄어드는 동안 마저 사라지게 둔다
        if (null != heatTrail)
        {
            heatTrail.SetPaused(false); // 방출만 멈추고 남은 꼬리는 마저 소멸시킨다
            heatTrail.End();
        }
        Sound.RampTrackedVolume(spinLoopHandle, 0f, _duration); // 본체가 줄어드는 만큼 회전음도 잦아들고, Finish에서 정지한다
        dismissRoutine = StartCoroutine(DismissRoutine(_duration));
    }

    private System.Collections.IEnumerator DismissRoutine(float _duration)
    {
        Vector3 startScale = transform.localScale;
        float duration = Mathf.Max(_duration, 0.01f);
        float t = 0f;

        while (t < duration)
        {
            t += Time.deltaTime;
            transform.localScale = Vector3.Lerp(startScale, Vector3.zero, Mathf.Clamp01(t / duration));
            yield return null;
        }

        transform.localScale = Vector3.zero;
        dismissRoutine = null;
        Finish();
    }

    private void Awake()
    {
        SetOverheat(false, null, null); // SetOverheat 없이 Launch돼도 일반 스프라이트로 재생되도록 기본값

        customSortable = GetComponent<CustomSortable>();
        if (customSortable != null)
        {
            // Effect 렌더러는 본체와 같은 order면 그리는 순서가 보장되지 않으므로 여기서 빼고,
            // LateUpdate에서 본체 order + 1로 따로 맞춘다.
            customSortable.Initialize(transform, new[] { spriteRenderer, shadowSpriteRenderer });
        }

        if (shadowSpriteRenderer != null)
        {
            shadowBaseLocalPosition = shadowSpriteRenderer.transform.localPosition;
        }

        CreateAfterimages();
        CreateHeatTrail();
    }

    private void OnDestroy()
    {
        StopSpinLoop();

        if (null != heatTrail)
        {
            Destroy(heatTrail.gameObject);
        }

        if (afterimages == null) return;

        for (int i = 0; i < afterimages.Length; i++)
        {
            if (afterimages[i] != null)
            {
                Destroy(afterimages[i].gameObject);
            }
        }
    }

    private void Update()
    {
        if (!IsActive || isPaused) return;

        UpdateAnimationFrame(Time.deltaTime);
        UpdateDamageTick(Time.deltaTime); // 가는 길/오는 길 구분 없이 왕복 내내 동일하게 판정

        switch (phase)
        {
            case Phase.Outbound: UpdateOutbound(); break;
            case Phase.Holding: UpdateHolding(); break;
            case Phase.Returning: UpdateReturning(); break;
            case Phase.Orbit: UpdateOrbit(); break;
        }

        // Finish()로 이번 프레임에 회수됐으면 잔상을 찍지 않는다.
        if (IsActive)
        {
            UpdateJuiceScale(Time.deltaTime); // 잔상이 이번 프레임 크기를 그대로 복사하도록 먼저 갱신
            UpdateAfterimage(Time.deltaTime);
        }
    }

    // Character/TreeObj 등 다른 월드 오브젝트와 동일하게, 실제 정렬 순서 갱신은 LateUpdate에서
    // 수행한다(그 프레임의 최종 이동이 끝난 뒤 정렬해야 한 프레임 밀리는 현상이 없다).
    private void LateUpdate()
    {
        // 이번 프레임 이동이 끝난 위치로 3D 회전음을 옮긴다.
        if (IsActive)
        {
            Sound.UpdateTrackedPosition(spinLoopHandle, transform.position);
        }

        if (customSortable != null)
        {
            customSortable.ManualLateUpdate();

            if (effectSpriteRenderer != null)
            {
                effectSpriteRenderer.sortingOrder = customSortable.CurrentSortingOrder + 1;
            }
        }

        // 정렬까지 끝난 이번 프레임의 최종 위치/소팅을 열기 꼬리에 넘긴다.
        // 그림 반지름(지금 스케일 x 스케일 1일 때 폭의 절반)은 나올 때·들어올 때 연출까지 반영돼 불꽃 꼬리가 본체 크기를 따라간다.
        // 회전 바퀴 수는 넘긴 프레임 수 + 다음 프레임까지 지난 비율이라 불꽃 꼬리가 본체와 같은 속도로 매 프레임 이어서 돈다
        // (본체가 멈추면 함께 멈춘다).
        if (true == IsActive && true == bHeatTrailActive && null != heatTrail && null != spriteRenderer)
        {
            float visualRadius = transform.localScale.x * visualWidthAtUnitScale * 0.5f;
            float spinTurns = (spinFrameCount + Mathf.Clamp01(frameTimer * sampleRate)) / SpinFramesPerTurn;
            heatTrail.Feed(transform.position, spriteRenderer.sortingLayerID, spriteRenderer.sortingOrder, hitRadius, visualRadius, spinTurns);
        }
    }

    // 열기 꼬리는 잔상과 같은 이유로 본체와 별개의 루트 오브젝트로 만든다. 머티리얼이 비어 있으면 만들지 않는다.
    private void CreateHeatTrail()
    {
        if (null == heatTrailMaterial) return;

        heatTrail = VFX_BoomerangHeatTrail.Create(heatTrailMaterial);
        DontDestroyOnLoad(heatTrail.gameObject);
    }

    // 잔상은 본체가 풀로 돌아가 비활성화돼도 끝까지 페이드돼야 하므로 자식이 아닌 루트 오브젝트로 만든다.
    // 본체(BoomerangCreator)와 같은 이유로 DontDestroyOnLoad, 수명은 OnDestroy에서 본체와 함께 정리한다.
    private void CreateAfterimages()
    {
        int count = Mathf.CeilToInt(afterimageFadeDuration / Mathf.Max(afterimageInterval, 0.01f)) + 1;
        afterimages = new BoomerangAfterimage[count];

        for (int i = 0; i < count; i++)
        {
            afterimages[i] = CreateAfterimage();
        }

        nextAfterimageIndex = 0;
    }

    private BoomerangAfterimage CreateAfterimage()
    {
        BoomerangAfterimage afterimage = BoomerangAfterimage.Create(spriteRenderer, "BoomerangAfterimage");
        DontDestroyOnLoad(afterimage.gameObject);
        return afterimage;
    }

    private void UpdateAfterimage(float _deltaTime)
    {
        if (afterimages == null || afterimages.Length == 0 || spriteRenderer == null) return;

        afterimageTimer += _deltaTime;
        if (afterimageTimer < afterimageInterval) return;
        afterimageTimer -= afterimageInterval;

        // 찍히는 순간 본체 바로 뒤에 깔리도록 현재 위치 기준 정렬값 - 1. 잔상은 제자리에 머무므로 이후 갱신하지 않는다.
        int sortingOrder = customSortable != null
            ? customSortable.ComputeSortingOrder(transform.position.y) - 1
            : spriteRenderer.sortingOrder - 1;

        BoomerangAfterimage afterimage = afterimages[nextAfterimageIndex];
        // 꽉 차면 아직 사라지는 중인 잔상을 덮어쓰지 않고 링 버퍼를 두 배로 늘린다.
        // 늘어난 칸의 잔상은 처음 만들 때와 같은 방식으로 쓸 때 하나씩 만든다.
        if (afterimage != null && afterimage.gameObject.activeSelf)
        {
            int oldLength = afterimages.Length;
            System.Array.Resize(ref afterimages, oldLength * 2);
            nextAfterimageIndex = oldLength;
            afterimage = null;
        }

        if (afterimage == null)
        {
            afterimage = CreateAfterimage();
            afterimages[nextAfterimageIndex] = afterimage;
        }

        nextAfterimageIndex = (nextAfterimageIndex + 1) % afterimages.Length;

        afterimage.Show(
            spriteRenderer.sprite,
            spriteRenderer.color,
            spriteRenderer.transform.position,
            spriteRenderer.transform.lossyScale,
            sortingOrder,
            afterimageStartAlpha,
            afterimageFadeDuration);
    }

    private void SetAfterimagesPaused(bool _paused)
    {
        if (afterimages == null) return;

        for (int i = 0; i < afterimages.Length; i++)
        {
            // 링 버퍼를 늘린 뒤 아직 만들지 않은 칸은 건너뛴다
            if (afterimages[i] == null) continue;
            afterimages[i].SetPaused(_paused);
        }
    }

    private void HideAllAfterimages()
    {
        if (afterimages == null) return;

        for (int i = 0; i < afterimages.Length; i++)
        {
            // 링 버퍼를 늘린 뒤 아직 만들지 않은 칸은 건너뛴다
            if (afterimages[i] == null) continue;
            afterimages[i].Hide();
        }
    }

    // ShockWave.ApplyShockWaveDamage와 달리 hitTargets로 1회 제한을 두지 않는다: damageInterval마다
    // 판정 반경 안의 나무를 전부 다시 때려서, 부메랑이 나무 근처에 오래 머물수록 여러 번 맞을 수 있다.
    private void UpdateDamageTick(float _deltaTime)
    {
        damageCheckTimer += _deltaTime;
        if (damageCheckTimer < damageInterval) return;
        damageCheckTimer -= damageInterval;

        ApplyDamageInRange();
    }

    // CollisionSystem은 나무의 밑동(콜라이더 Position) 기준으로만 거리를 재기 때문에, topRoot(나뭇잎 쪽,
    // Character가 조준할 때 쓰는 그 지점)까지 고려하지 못한다. 그래서 일단 넉넉한 반경(TopRootScanMargin
    // 만큼 확장)으로 후보만 넓게 걸러내고, 실제 판정은 각 나무의 topRoot 위치와의 거리로 다시 확인한다.
    // topRoot는 밑동보다 정확히 0.75 위에 있으므로(삼각부등식상 밑동-거리와 topRoot-거리의 차이는
    // 최대 0.75), 그 값과 정확히 맞춰서 후보를 놓치지 않는 최소한의 여유만 둔다.
    private const float TopRootScanMargin = 0.75f;

    // damageInterval(예: 0.3초)마다 "현재 위치 한 점"만 검사하면, throwSpeed가 빠를 때 그 간격 동안
    // 이동한 거리가 hitRadius보다 커져서 나무를 그냥 통과(터널링)해버릴 수 있다. 그래서 직전 판정
    // 위치(lastDamageCheckPosition)부터 현재 위치까지의 선분 전체를 훑어서, 그 사이 어느 순간이든
    // 나무가 hitRadius 안에 들어왔으면 놓치지 않고 맞은 것으로 처리한다.
    private void ApplyDamageInRange()
    {
        // 부메랑으로 쓰러지는 나무는 플레이어 공격으로 벌목된 것이다(PlayerAttackDamageScope 참고).
        using var _playerAttackScope = PlayerAttackDamageScope.Enter();

        if (CollisionSystem.Instance == null) return;

        Vector2 segStart = lastDamageCheckPosition;
        Vector2 segEnd = transform.position;

        Vector2 scanCenter = (segStart + segEnd) * 0.5f;
        float scanRadius = Vector2.Distance(segStart, segEnd) * 0.5f + hitRadius + TopRootScanMargin;

        CollisionSystem.Instance.GetCollidablesInRadius(scanCenter, scanRadius, targetLayer.value, hitScanResults);

        float hitRadiusSqr = hitRadius * hitRadius;

        // 치명타는 이 틱에 대해 한 번만 굴리고, 이번 틱에 맞은 나무 전체에 같은 결과를 적용한다.
        // (나무 하나하나에 따로 굴리고 싶다면 이 두 줄을 아래 루프 안으로 옮기면 된다)
        float tickDamage = damage;
        bool bCritical = bCriticalEnabled && UnityEngine.Random.value < criticalChance;
        if (bCritical)
        {
            tickDamage *= criticalDamageMul;
        }

        bool bHitAny = false;

        // 이 판정에서 쓰러지는 나무들의 타일맵 쓰기를 루프가 끝날 때 한 번에 반영한다(결과는 같다 - TreeTileWriteBatch 참고).
        TreeTileWriteBatch.Begin();
        try
        {
            for (int i = 0; i < hitScanResults.Count; i++)
            {
                // 이 루프 안에서 앞의 나무가 죽으며 연쇄 피해(포자막 폭발 등)로 뒤쪽 후보가 먼저 죽어 풀로 반납될 수 있다.
                // 반납 시 ResetTree가 bDead를 false로 되돌리므로 IsPooled로 함께 거른다.
                if (hitScanResults[i] is TreeObj treeObj && !treeObj.bDead && !treeObj.IsPooled)
                {
                    // topRoot/밑둥 둘 중 하나라도 이동 경로(선분)에 판정 반경만큼 가까웠으면 맞은 것으로
                    // 처리한다. ||는 short-circuit이라 topRoot에서 이미 맞았으면 밑동 거리는 계산하지
                    // 않고, 두 지점이 동시에 맞아도 TakeDamage는 이 한 번만 호출되어 중복 데미지가 없다.
                    bool isHit = DistancePointToSegmentSqr(GetTreeTopPosition(treeObj), segStart, segEnd) <= hitRadiusSqr
                        || DistancePointToSegmentSqr(treeObj.Position, segStart, segEnd) <= hitRadiusSqr;

                    if (isHit && treeObj.bCanApplyDamage) // 묘목은 TakeDamage가 무시하므로 진동도 울리지 않게 미리 거른다
                    {
                        // 마무리 벌목: 체력이 기준 이하인 나무는 남은 체력 전부(이번 틱 치명타 배율 포함)를 받는다.
                        float hitDamage = FinalAttackRule.ApplyToSkillDamage(treeObj, tickDamage, finalAttackHealthRatio, bCritical ? criticalDamageMul : 1f);
                        treeObj.TakeDamage(hitDamage, false, bCritical);
                        bHitAny = true;

                        // 과열 부메랑: 방금 들어간 피해의 비율로 화상(충격파·드론과 공유). 막타였으면 가드가 무시한다.
                        if (null != burnStat)
                        {
                            int overheatLevel = null != overheatSource ? overheatSource.OverheatLevel : 0;
                            treeObj.ApplyOverheatBurn(burnStat.GetOverheatBurnRatio(overheatLevel), burnStat.overheatBurnTickCount, burnStat.overheatBurnTickInterval, false);
                        }
                    }
                }
            }
        }
        finally
        {
            TreeTileWriteBatch.End();
        }

        // 여러 그루가 맞아도 판정 한 번에 진동 한 번.
        if (bHitAny && bPlayHaptic)
        {
            Rumble.Play(EHapticEvent.BoomerangImpact);
        }

        lastDamageCheckPosition = segEnd;
    }

    private static Vector2 GetTreeTopPosition(TreeObj _treeObj)
    {
        return _treeObj.treeVisualComponent != null ? (Vector2)_treeObj.treeVisualComponent.GetTopRootPosition() : _treeObj.Position;
    }

    private static float DistancePointToSegmentSqr(Vector2 _p, Vector2 _a, Vector2 _b)
    {
        Vector2 ab = _b - _a;
        float ab2 = Vector2.Dot(ab, ab);
        if (ab2 < 0.0001f) return (_p - _a).sqrMagnitude; // 선분 길이가 거의 0이면 점 판정과 동일

        float t = Mathf.Clamp01(Vector2.Dot(_p - _a, ab) / ab2);
        Vector2 closest = _a + ab * t;
        return (_p - closest).sqrMagnitude;
    }

    // ease-out 곡선(1-(1-t)^2)으로 위치를 직접 계산한다. t=0에서 속도 throwSpeed로 출발해
    // t=1(= maxDistance 도달)에서 속도가 정확히 0이 되고, 매 프레임 "절대 위치"를 다시 계산하는
    // 방식이라 이전처럼 누적 이동 오차를 끝에서 한번에 보정("점프")할 필요가 없다.
    private void UpdateOutbound()
    {
        outboundTimer += Time.deltaTime;
        float t = Mathf.Clamp01(outboundTimer / outboundDuration);
        float eased = 1f - (1f - t) * (1f - t);

        transform.position = originPosition + moveDirection * (maxDistance * eased);

        if (t >= 1f)
        {
            phase = Phase.Holding;
            holdTimer = 0f;
        }
    }

    private void UpdateHolding()
    {
        holdTimer += Time.deltaTime;
        if (holdTimer >= holdAtPeakDuration)
        {
            phase = Phase.Returning;
            returnTimer = 0f; // Holding의 속도 0과 정확히 이어지도록 가속 타이머를 0부터 다시 시작
        }
    }

    // Outbound의 등감속(throwSpeed → 0, outboundDuration초)과 완전히 대칭이 되도록, 같은 시간 동안
    // 0 → throwSpeed로 선형 가속한다. 최고 속도 도달 후에는 거리와 무관하게 그 속도를 유지한 채
    // 캐릭터의 현재 위치를 계속 쫓아가며(매 프레임 방향 재계산), catchRadius 안에 들어오는 순간에만
    // 즉시 흡수한다. 근접 감속을 두지 않아 "캐릭터 코앞에서 느려져 계속 따라다니는" 현상이 없다.
    private void UpdateReturning()
    {
        if (returnTarget == null)
        {
            Finish();
            return;
        }

        Vector3 toTarget = returnTarget.position - transform.position;
        float dist = toTarget.magnitude;

        if (dist <= catchRadius)
        {
            Finish();
            return;
        }

        returnTimer += Time.deltaTime;

        float t = outboundDuration > 0f ? Mathf.Clamp01(returnTimer / outboundDuration) : 1f;
        float velocity = currentThrowSpeed * t;

        float step = Mathf.Min(velocity * Time.deltaTime, dist);
        transform.position += (toTarget / Mathf.Max(dist, 0.0001f)) * step;
    }

    // CharacterAnimator.UpdateAnimation()과 같은 프레임 리스트 재생. Base/Effect는 같은 인덱스로
    // 묶여 있어서(둘 다 16프레임) 한 타이머로 동시에 넘긴다. 왕복이 끝날 때까지 계속 반복한다.
    private void UpdateAnimationFrame(float _deltaTime)
    {
        if (activeBaseSprites == null || activeBaseSprites.Count == 0) return;

        float frameTime = sampleRate > 0f ? 1f / sampleRate : 0.1f;

        frameTimer += _deltaTime;
        if (frameTimer < frameTime) return;

        while (frameTimer >= frameTime)
        {
            frameTimer -= frameTime;
            currentFrameIndex = (currentFrameIndex + 1) % activeBaseSprites.Count;
            spinFrameCount++;
        }

        ApplyCurrentFrame();
    }

    private void ApplyCurrentFrame()
    {
        if (spriteRenderer != null && activeBaseSprites != null && activeBaseSprites.Count > 0)
        {
            Sprite baseSprite = activeBaseSprites[currentFrameIndex % activeBaseSprites.Count];
            spriteRenderer.sprite = baseSprite;

            // TreeVisualComponent.SyncShadowSprite와 동일한 방식: 그림자는 본체와 항상 같은 프레임을 보여준다.
            if (shadowSpriteRenderer != null)
            {
                shadowSpriteRenderer.sprite = baseSprite;
            }
        }

        if (effectSpriteRenderer != null && activeEffectSprites != null && activeEffectSprites.Count > 0)
        {
            effectSpriteRenderer.sprite = activeEffectSprites[currentFrameIndex % activeEffectSprites.Count];
        }
    }

    private void Finish()
    {
        StopSpinLoop();
        IsActive = false;
        if (null != heatTrail) heatTrail.End(); // 방출만 멈춘다. 남은 꼬리는 스스로 소멸한다
        returnTarget = null;
        orbitCenter = null;

        Action callback = onFinished;
        Action<Boomerang> callbackWithSelf = onFinishedWithSelf;
        onFinished = null;
        onFinishedWithSelf = null;
        callback?.Invoke();
        callbackWithSelf?.Invoke(this);
        TargetTree = null;

        ReturnToPoolEvent?.Invoke(this);
    }
}
