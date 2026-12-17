using System;
using UnityEngine;

public class AxeComponent : WeaponComponent, IAxeComponent
{
    public event Action AxeAttackedEvent;
    // 나무를 맞혀 내구도 감소 처리가 일어난 순간(도끼 타격·충격파 단독 타격 모두). 수리로 부르는 AxeAttackedEvent와 달리
    // 타격 때만 온다. 내구도 감소 무시 확률이 터져 실제 수치가 그대로여도 맞힌 것이므로 똑같이 부른다. 드론 활성화용이다.
    public event Action DurabilityConsumedEvent;
    public event Action<bool> DeclareCanSwapEvent;
    public event Action<bool> DeclareAttackStateEvent;
    public event Action AttackEvent;
    public event Action DurabilityEmptyEvent;
    public event Action DurabilityRestoredEvent;
    // 모루 등으로 수리한 직후. 내구도 갱신(AxeAttackedEvent) 다음에 불리므로 받는 쪽은 이미 새 값을 본다.
    public event Action DurabilityRepairedEvent;
    // 공격 리듬 콤보 수가 바뀔 때(현재 콤보, 강제 초기화 여부). 강제 초기화는 무기가 꺼지며 상태를 정리한 경우다.
    public event Action<int, bool> AttackComboChangedEvent;
    // 스윙을 시작한 순간(휘두르는 소리와 같은 시점, 나무를 맞혔는지와 무관). 공격 범위 표시기의 튕김 연출용이다.
    public event Action SwingStartedEvent;

    // 외부 의존성
    [SerializeField] private Sprite halfDurabilityAxe;
    [SerializeField] private Sprite zeroDurabilityAxe;

    // 내부 의존성
    private AxeAnimation axeAnimation;
    private bool bAttacked = false;
    private bool bLeftButtonClicked = false;
    private readonly int facingDirHash = Animator.StringToHash("facingDir");
    private bool bIsSpeedReduced = false;
    private int sortingOrder = 0;
    private Sprite originalSprite;
    private Sprite targetSprite;
    private Sprite appliedSprite; // LateUpdate가 마지막으로 렌더러에 넣은 스프라이트(이 컴포넌트만 도끼 스프라이트를 쓴다)
    private Transform armRootTransform; // transform.parent.parent(캐릭터 팔 기준점) - 계층은 런타임에 바뀌지 않으므로 1회 캐싱
    private PresentationLayer.VFX.VFX_AxeSwingTrail swingTrail; // 휘두를 때 도끼날 바깥에 남는 반달 궤적(그림 전용)

    // 공격 리듬 콤보
    private int attackComboStack = 0;
    private float comboResetTimer = 0f;
    public const float COMBO_RESET_TIME = 3f;
    public const int MAX_ATTACK_COMBO_STACK = 10;

    float IAxeComponent.durability => durability;

    private bool bCanAttack = false;

    // 쿨다운 코루틴 핸들 - 문자열(nameof) 기반 Start/StopCoroutine은 리플렉션 조회를 하므로 핸들로 다룬다.
    private Coroutine attackCoolDownCoroutine;

    public override void Initialize(ComponentCtx _ctx)
    {
        base.Initialize(_ctx);

        // 내부 컴포넌트 참조 구성
        axeAnimation = GetComponent<AxeAnimation>();

        durability = ctx.characterStat.axeDurability;

        if (null != spriteRenderer)
        {
            originalSprite = spriteRenderer.sprite;
        }

        UpdateSpriteByDurability();

        // 궤적은 캐릭터 SortingGroup(Base Visuals) 바로 아래에 둔다: 회전·스케일이 없어 픽셀 격자에 맞고, 몸·도끼와 같은 그룹 안에서 정렬된다.
        if (null == swingTrail)
        {
            UnityEngine.Rendering.SortingGroup visualGroup = GetComponentInParent<UnityEngine.Rendering.SortingGroup>();
            if (null != visualGroup) swingTrail = PresentationLayer.VFX.VFX_AxeSwingTrail.Create(visualGroup.transform);
        }
    }

    public override void SetFacingDir(Transform _attackTransform)
    {
        // Arm 위치에서 attackTransform까지의 방향 벡터 계산
        if (armRootTransform == null) armRootTransform = transform.parent.parent;
        Vector2 direction = (_attackTransform.position - armRootTransform.position);

        if (direction.sqrMagnitude < 0.01f)
            return;

        // 8방향 인덱스 계산
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        if (angle < 0) angle += 360;

        //int dirIndex = Mathf.RoundToInt(angle / 45f) % 8;

        //if (bAttacked == false)
        //anim.SetFloat(facingDirHash, dirIndex);

        SetSortingByAngle(angle);
    }

    // 정렬 레이어 처리 - 위쪽(0~180도)을 볼 때는 도끼가 몸 뒤로 간다.
    // 회전 베기처럼 조준점 없이 각도만으로 팔을 돌릴 때도 같은 기준을 쓰기 위해 분리했다.
    public void SetSortingByAngle(float _angle)
    {
        _angle = Mathf.Repeat(_angle, 360f);
        sortingOrder = (_angle > 0 && _angle < 180) ? -1 : 1;
    }

    // 대시 중에는 새 스윙을 시작하지 않는다. 팔이 대시 방향을 보는 동안 휘두르면 연출은 대시 방향인데
    // 판정은 조준 방향으로 들어가 어긋난다. 버튼이 눌린 상태는 그대로 기억해 두었다가, 대시가 끝나면 이어서 휘두른다.
    private bool bBlockedByDash = false;

    // 대시가 끝난 뒤 이어 휘두를지 다음 Update에서 확인한다. 대시 종료 순간에 바로 휘두르면, 스태미나 소진으로
    // 대시가 끊길 때(StaminaIsEmpty가 상태를 먼저 바꾸고 그 뒤에 무기를 끈다) 쓰러지는 도중에 스윙이 나간다.
    // 한 박자 미루면 그때는 SetEnable(false)가 끝나 있어 CanStartSwing에서 걸러진다.
    private bool bResumeSwingAfterDash = false;

    public void SetBlockedByDash(bool _bBlocked)
    {
        bBlockedByDash = _bBlocked;
        bResumeSwingAfterDash = false == _bBlocked;
    }

    // 스턴(넉백 경직) 중에는 도끼를 휘두르지 못한다. 대시와 같이 버튼이 눌린 상태는 기억해 두었다가 스턴이 풀리면 이어서 휘두른다.
    private bool bBlockedByStun = false;

    // 스윙을 시작했고 아직 타격 순간(OnAttackImpact)이 오지 않았는지. 스턴이 걸리는 순간 이 구간이면 스윙을 끊는다.
    private bool bSwingBeforeImpact = false;

    public void SetBlockedByStun(bool _bBlocked)
    {
        if (bBlockedByStun == _bBlocked) return;

        bBlockedByStun = _bBlocked;

        if (_bBlocked)
        {
            // 타격 전에 스턴이 걸리면 그 스윙은 판정 없이 끊는다(경직 중에 도끼가 나무를 치지 않게).
            // 타격이 이미 끝난 뒤(복귀·쿨타임 구간)라면 그대로 둔다 - 끊으면 쿨타임을 건너뛰게 된다.
            if (bSwingBeforeImpact) CancelSwingBeforeImpact();
            bResumeSwingAfterDash = false;
        }
        else
        {
            // 대시 종료와 같은 이유로 한 박자 미뤄 이어 휘두른다(스턴 도중 사망하면 그 사이 무기가 꺼져 걸러진다).
            bResumeSwingAfterDash = true;
        }
    }

    // 타격 전의 스윙만 정리한다. 콤보와 버튼 눌림은 유지한다(ResetAttackState와 달리 무기가 꺼지는 게 아니므로).
    private void CancelSwingBeforeImpact()
    {
        bSwingBeforeImpact = false;

        if (null != axeAnimation)
        {
            axeAnimation.ResetPose();
        }

        StopSwingTrail();

        bAttacked = false;

        if (bIsSpeedReduced)
        {
            bIsSpeedReduced = false;
            ctx.characterStat.RemoveActionState();
        }

        DeclareCanSwapEvent?.Invoke(true);
        DeclareAttackStateEvent?.Invoke(false);
    }

    // 대시 동안 눌러 두었거나 연속 공격 중이었다면 대시가 끝난 뒤 이어 휘두른다(LeftButtonClicked와 같은 조건).
    private void ResumeSwingAfterDash()
    {
        bResumeSwingAfterDash = false;

        if (bLeftButtonClicked && CanStartSwing())
        {
            OnAttackStart();
        }
    }

    private bool CanStartSwing()
    {
        return false == bAttacked && null != axeAnimation && bCanAction && durability != 0f && bCanAttack
            && false == ctx.bWhileChangingWeapon && false == bBlockedByDash && false == bBlockedByStun;
    }

    public override void LeftButtonClicked()
    {
        if (ctx.inputManager.IsCursorHoveredOnUI() || bCanAttack == false) return;

        bLeftButtonClicked = true;

        if (false == CanStartSwing()) return;

        OnAttackStart();
    }

    public override void LeftButtonReleased()
    {
        bLeftButtonClicked = false;
    }

    private void OnAttackStart()
    {
        bAttacked = true;
        bSwingBeforeImpact = true;
        Sound.Play(SoundID.Swing, transform.position);
        if (null == cachedOnAttackImpact) cachedOnAttackImpact = OnAttackImpact;
        axeAnimation.PlaySwing(cachedOnAttackImpact);
        PlaySwingFeedback();

        if (!bIsSpeedReduced)
        {
            bIsSpeedReduced = true;
            ctx.characterStat.AddActionState();
        }

        DeclareCanSwapEvent?.Invoke(false);
        DeclareAttackStateEvent?.Invoke(true);
    }

    private void OnAttackImpact()
    {
        bSwingBeforeImpact = false;

        // 스윙 트윈(DOTween)은 GameObject가 꺼져도 계속 돌기 때문에, 차량 탑승/씬 전환 연출로
        // 캐릭터가 SetActive(false) 된 뒤에 이 콜백이 도착할 수 있다. 그 상태에서는 코루틴을 시작할 수
        // 없어(비활성 오브젝트) bAttacked가 true로 굳어버리고, 이후 좌클릭 공격이 영구히 막힌다.
        // 이미 캐릭터가 꺼진 뒤이므로 공격 판정도 내지 않고 상태만 즉시 정리한다.
        if (false == isActiveAndEnabled)
        {
            ResetAttackState();
            return;
        }

        AttackEvent?.Invoke();
        if (null == cachedOnAttackFinish) cachedOnAttackFinish = OnAttackFinish;
        axeAnimation.PlayReturn(cachedOnAttackFinish);
        attackCoolDownCoroutine = StartCoroutine(AttackCoolDownRoutine());
    }

    // 휘두르기 연출(그림 전용, 판정·타이밍 무관): 도끼날 궤적을 그리고, 공격 범위 표시기를 튕기도록 알린다.
    private void PlaySwingFeedback()
    {
        Transform arm = transform.parent;
        if (null != swingTrail && null != arm)
        {
            swingTrail.Play(transform, arm, spriteRenderer, axeAnimation.SwingRotationZ, sortingOrder);
        }

        SwingStartedEvent?.Invoke();
    }

    /// <summary>진행 중인 휘두르기 궤적을 바로 지운다(스윙 취소·회전 베기처럼 도끼가 다른 연출로 넘어갈 때).</summary>
    public void StopSwingTrail()
    {
        if (null != swingTrail && swingTrail.IsPlaying) swingTrail.StopImmediate();
    }

    // 스윙마다 새 Action을 만들지 않도록 한 번만 만든다(AxeAnimation은 받은 콜백을 부르기만 한다).
    private System.Action cachedOnAttackImpact;
    private System.Action cachedOnAttackFinish;

    private void OnAttackFinish()
    {
        DeclareCanSwapEvent?.Invoke(true);
    }

    private System.Collections.IEnumerator AttackCoolDownRoutine()
    {
        // WaitForSeconds를 쓰면 쿨타임 값마다 객체가 필요한데, 4스테이지 과열은 수치 1마다 공격속도를 바꿔 값의 종류가
        // 수백 가지로 늘어난다(콤보 스택과 곱해짐). 그래서 남은 시간을 직접 깎아 할당을 없앤다. WaitForSeconds와 같은
        // 스케일 시간(Time.deltaTime)을 쓰므로 쿨타임 길이와 일시정지(timeScale 0) 동안 멈추는 동작은 그대로다.
        float remainingCoolTime = GetEffectiveAxeAttackCoolTime();
        while (remainingCoolTime > 0f)
        {
            yield return null;
            remainingCoolTime -= Time.deltaTime;
        }

        bAttacked = false;

        if (bIsSpeedReduced)
        {
            bIsSpeedReduced = false;
            ctx.characterStat.RemoveActionState();
        }

        DeclareAttackStateEvent?.Invoke(false);

        if (bLeftButtonClicked && durability > 0f && bCanAttack == true && false == bBlockedByDash && false == bBlockedByStun)
        {
            OnAttackStart();
        }
    }

    public override void DecreaseDurability()
    {
        DecreaseDurabilityInternal(true);
    }

    // ShockWaveMastery로 도끼는 헛치고 충격파만 나무를 맞췄을 때 사용 - 내구도는 나무를 벨 때와 동일하게 깎이지만,
    // 도끼로 맞춘 것은 아니므로 공격 리듬 콤보는 쌓이지 않아야 한다.
    public void DecreaseDurabilityWithoutCombo()
    {
        // 충격파는 생성 딜레이 + 이동 시간 뒤에 맞으므로, 그 사이 다른 스윙으로 내구도가 이미 0이 됐을 수 있다.
        // 이때 다시 깎으면 DurabilityEmptyEvent가 중복 발생하므로 건너뛴다.
        if (durability <= 0f) return;

        DecreaseDurabilityInternal(false);
    }

    private void DecreaseDurabilityInternal(bool _bIncrementCombo)
    {
        if (UnityEngine.Random.Range(0f, 100f) >= ctx.characterStat.axeDurabilityDecIgnoreChance)
            durability -= ctx.characterStat.axeDurabilityDecAmount;

        if (durability < 0f)
        {
            durability = 0f;
        }

        UpdateSpriteByDurability();

        if (durability == 0f)
            DurabilityEmptyEvent?.Invoke();

        AxeAttackedEvent?.Invoke();
        DurabilityConsumedEvent?.Invoke();

        if (_bIncrementCombo)
        {
            // 공격 성공 시 콤보 누적 및 타이머 초기화 (최대 10중첩)
            attackComboStack = Mathf.Min(attackComboStack + 1, MAX_ATTACK_COMBO_STACK);
            comboResetTimer = COMBO_RESET_TIME;

            // 최대 중첩에서 유지 타격으로 시간만 갱신돼도 HUD가 유지 시간을 다시 채울 수 있게 매 타격 알린다
            AttackComboChangedEvent?.Invoke(attackComboStack, false);
        }
    }

    public override void ResetDurability()
    {
        durability = ctx.characterStat.axeDurability;
        UpdateSpriteByDurability();

        if (0f < durability)
        {
            DurabilityRestoredEvent?.Invoke();
        }
    }

    public void RepairDurability(float percentage)
    {
        float healAmount = ctx.characterStat.axeDurability * percentage;
        durability += healAmount;

        if (durability > ctx.characterStat.axeDurability)
        {
            durability = ctx.characterStat.axeDurability;
        }
        AxeAttackedEvent?.Invoke();

        UpdateSpriteByDurability();

        if (0f < durability)
        {
            DurabilityRestoredEvent?.Invoke();
        }

        DurabilityRepairedEvent?.Invoke();
    }

    /// <summary>
    /// 모루에 맡겨 둔 동안 내구도를 조금씩 채운다(내구도 수치 그대로, 최대치까지). 매 프레임 불리므로 HUD 갱신 이벤트는 내지 않는다 -
    /// 화면 갱신은 모루가 두드릴 때마다 NotifyRepairTick으로 한다. 0에서 벗어나는 순간에만 DurabilityRestoredEvent를 낸다.
    /// </summary>
    public void RestoreDurabilityGradually(float _amount)
    {
        float maxDurability = ctx.characterStat.axeDurability;
        if (_amount <= 0f || durability >= maxDurability) return;

        bool bWasEmpty = durability <= 0f;
        durability = Mathf.Min(maxDurability, durability + _amount);
        UpdateSpriteByDurability();

        if (bWasEmpty && 0f < durability)
        {
            DurabilityRestoredEvent?.Invoke();
        }
    }

    /// <summary>
    /// 모루가 한 번 두드릴 때 지금 내구도를 HUD에 반영한다. _bPlayRepairEffect면 RepairDurability와 같은 수리 연출(HUD 도끼 번쩍임)도 낸다.
    /// </summary>
    public void NotifyRepairTick(bool _bPlayRepairEffect)
    {
        AxeAttackedEvent?.Invoke();

        if (_bPlayRepairEffect)
        {
            DurabilityRepairedEvent?.Invoke();
        }
    }

    public float DurabilityRatio
    {
        get
        {
            float maxDurability = ctx != null && ctx.characterStat != null ? ctx.characterStat.axeDurability : 0f;
            return maxDurability > 0f ? Mathf.Clamp01(durability / maxDurability) : 0f;
        }
    }

    private void UpdateSpriteByDurability()
    {
        float maxDurability = ctx.characterStat.axeDurability;
        if (durability <= 0f)
        {
            targetSprite = zeroDurabilityAxe != null ? zeroDurabilityAxe : originalSprite;
        }
        else if (durability <= maxDurability * 0.5f)
        {
            targetSprite = halfDurabilityAxe != null ? halfDurabilityAxe : originalSprite;
        }
        else
        {
            targetSprite = originalSprite;
        }
    }

    public void SetbAttack(bool _boolean)
    {
        bAttacked = _boolean;

        if (!_boolean)
        {
            StopAttackCoolDown();
            if (bIsSpeedReduced)
            {
                bIsSpeedReduced = false;
                ctx.characterStat.RemoveActionState();
            }
        }
    }

    public override void SetEnable(bool _boolean)
    {
        base.SetEnable(_boolean);

        // 도끼가 꺼지는 시점(무기 리셋/사망/마을↔던전 전환)에 진행 중이던 공격 상태를 반드시 정리한다.
        // 유니티는 GameObject가 SetActive(false) 되면 그 위의 코루틴을 영구 중단하고 재활성화해도
        // 되살리지 않기 때문에, 차량 탑승 연출(TownProductionManager/InDungeonProductionManager의
        // CharacterRideRoutine) 중에 AttackCoolDownRoutine이 죽으면 bAttacked가 true로 남아
        // 다음 던전에서 좌클릭 공격이 영구히 막혀버린다. 캐릭터는 씬을 넘어 재사용되므로
        // (GameInstaller에서 1회만 생성) 스스로 풀리지 않는다.
        if (false == _boolean)
        {
            ResetAttackState();
        }
    }

    /// <summary>
    /// 스윙 트윈/쿨다운 코루틴을 정리하고 공격 관련 상태를 초기값으로 되돌립니다.
    /// 공격 중 상태를 전제로 켜 둔 이동속도 감소와 스왑/회전 잠금도 함께 해제합니다.
    /// </summary>
    private void ResetAttackState()
    {
        StopAttackCoolDown();

        if (null != axeAnimation)
        {
            axeAnimation.ResetPose();
        }

        StopSwingTrail();

        bAttacked = false;
        bSwingBeforeImpact = false;
        bLeftButtonClicked = false;
        bResumeSwingAfterDash = false;
        comboResetTimer = 0f;
        bool bComboCleared = attackComboStack > 0;
        attackComboStack = 0;

        if (bIsSpeedReduced)
        {
            bIsSpeedReduced = false;

            if (null != ctx && null != ctx.characterStat)
            {
                ctx.characterStat.RemoveActionState();
            }
        }

        // OnAttackStart에서 false/true로 걸어둔 잠금을 되돌린다. 스윙이 중간에 끊기면
        // OnAttackFinish(트윈 콜백)와 AttackCoolDownRoutine이 실행되지 않아 이 둘이 잠긴 채 남는다.
        DeclareCanSwapEvent?.Invoke(true);
        DeclareAttackStateEvent?.Invoke(false);

        // 정리가 다 끝난 뒤에 알린다(받는 쪽 사정으로 위의 잠금 해제가 건너뛰어지지 않게)
        if (bComboCleared)
            AttackComboChangedEvent?.Invoke(0, true);
    }

    public void Refresh()
    {

    }

    public void SortingOrder()
    {
        spriteRenderer.sortingOrder += sortingOrder;
    }

    private void StopAttackCoolDown()
    {
        if (attackCoolDownCoroutine != null)
        {
            StopCoroutine(attackCoolDownCoroutine);
            attackCoolDownCoroutine = null;
        }
    }

    private float GetEffectiveAxeAttackCoolTime()
    {
        if (ctx == null || ctx.characterStat == null) return 1.2f;

        float baseCoolTime = ctx.characterStat.axeAttackCoolTime; // 오염되지 않은 순수 쿨타임
        float decreaseRatio = (ctx.characterStat.attackRythmSpeedMul / 100f) * attackComboStack;

        // 쿨타임이 음수가 되지 않도록 방어 (최소 0.05초)
        return Mathf.Max(0.05f, baseCoolTime * (1f - decreaseRatio));
    }

    private void Update()
    {
        if (bResumeSwingAfterDash)
        {
            ResumeSwingAfterDash();
        }

        if (attackComboStack > 0)
        {
            comboResetTimer -= Time.deltaTime;
            if (comboResetTimer <= 0f)
            {
                attackComboStack = 0;
                AttackComboChangedEvent?.Invoke(0, false);
            }
        }
    }

    private void LateUpdate()
    {
        // 내구도 구간이 바뀔 때만 스프라이트가 달라지므로 같은 값이면 세터를 건너뛴다(도끼 스프라이트는 이 컴포넌트만 쓴다).
        if (null != spriteRenderer && null != targetSprite && !ReferenceEquals(targetSprite, appliedSprite))
        {
            appliedSprite = targetSprite;
            spriteRenderer.sprite = targetSprite;
        }

        // 스윙 도중 도끼가 몸 앞/뒤로 바뀌면 궤적 정렬도 따라간다(SetFacingDir가 Update에서 sortingOrder를 정한다).
        if (null != swingTrail && swingTrail.IsPlaying) swingTrail.SetSortOffset(sortingOrder);
    }

    public void SetbCanAttack(bool _boolean)
    {
        bCanAttack = _boolean;
    }

    public bool IsDurabilityZero()
    {
        return durability == 0f;
    }
}
