using System;
using System.Collections.Generic;
using UnityEngine;

public class ShockWave : MonoBehaviour
{
    public event Action<ShockWave> ReturnToPoolEvent;

    [Header("Basic Settings")]
    [SerializeField] private float lifeTime = 0.5f;
    [SerializeField] private LayerMask targetLayer;
    [SerializeField] private float moveSpeed = 2f;
    [SerializeField] private float scaleFactor = 2f; // 스피드 보정을 위해 유지

    private float timer;
    private Vector3 startPosition;
    private float damage;
    private Vector3 moveDirection = Vector3.right;
    private bool bIsEnforced = false;
    private bool bIsOverheat = false;
    // 과열 충격파가 맞은 나무에게 거는 화상 (실제 들어간 피해 대비 틱 비율, StatComponent의 overheatBurn* 값)
    private float overheatBurnRatio;
    private int overheatBurnTickCount;
    private float overheatBurnTickInterval;
    private bool bIsCritical = false;
    // 마무리 벌목 특성: 남은 체력이 이 비율 이하인 나무는 남은 체력 전부에 이 배율(치명타면 치명타 배율)을 곱해 받는다(비율 0이면 꺼짐).
    private float finalAttackHealthRatio = 0f;
    private float finalAttackDamageMul = 1f;
    private float maxEffectiveDistance = 0f;

    // 이 충격파가 처음으로 나무를 맞췄을 때 한 번만 호출된다. 풀에서 재사용되므로 Reset에서 비운다.
    // (ShockWaveMastery로 도끼는 헛치고 충격파만 나간 경우, 충격파가 실제로 나무를 맞췄을 때만 도끼 내구도를 깎기 위해 사용)
    private Action firstTreeHitCallback;

    // 새 게임+ "충격파+ 소형 폭발": 지나온 자리에 작은 폭발을 남긴다. 시스템이 null이면 꺼짐(일반 모드는 항상 null - Reset에서 비운다).
    private ShockWavePlusExplosionSystem plusExplosionSystem;
    private ShockWavePlusExplosionSystem.HitParams plusExplosionHit;
    private float plusExplosionDensity;      // 밀도 배율(1 = 타일당 NGPlusTuning.ExplosionsPerTile)
    private float plusExplosionCarry;        // 소수점 이하로 남은 기대 개수(다음 판정으로 넘겨 밀도를 정확히 지킨다)
    private float plusExplosionSweptOuter;   // 폭발을 이미 뿌린 바깥 반지름
    private float plusExplosionAnglePhase;   // 폭 방향 자리 고르기(황금비 수열)

    [Header("Sector Ring Settings")]
    public float minDist = 0f;
    public float maxDist = 2f;
    public float angle = 55f;
    public float findRange = 2.5f;

    // 초기 설정값 캐싱용
    private Vector3 initialScale;
    private float initialMinDist;
    private float initialMaxDist;
    private float initialFindRange;
    public Quaternion InitialRotation { get; private set; }

    // 최적화: 판정 주기 및 수학 연산용
    private float lastDamageCheckTime;
    private const float DAMAGE_CHECK_INTERVAL = 0.04f; // 약 25FPS 판정 (나무는 정적이므로 충분)
    private List<IStaticCollidable> targetsInRange = new List<IStaticCollidable>(128);
    private HashSet<IStaticCollidable> hitTargets = new HashSet<IStaticCollidable>();
    
    // 빠른 확장 시 충돌 누락(터널링) 방지용 (Sweep 처리)
    private float lastMinDist;

    // 비주얼 프로퍼티
    private Transform visualOrigin;
    public Transform VisualOrigin => visualOrigin;
    public float EffectiveExpandSpeed => moveSpeed * (1f + initialMaxDist * scaleFactor);
    // 과열 등으로 늘어난 값까지 반영된 실제 타격 지속 시간. 비주얼도 이 시간에 맞춰 재생한다.
    public float LifeTime => lifeTime;

    // 공격마다 GetComponent를 반복 호출하지 않도록 생성 시 1회 캐싱한다.
    private ShockWaveVisualComponent visualComponent;
    public ShockWaveVisualComponent VisualComponent => visualComponent;

    public void Initialize()
    {
        angle = 45f; // 각도를 45도로 고정
        // 인스펙터에서 설정된 초기값들을 저장
        initialScale = transform.localScale;
        initialMinDist = minDist;
        initialMaxDist = maxDist;
        initialFindRange = findRange;
        InitialRotation = transform.rotation;

        visualComponent = GetComponent<ShockWaveVisualComponent>();
    }

    public void SetValue(float _damage, float _speed, float _duration)
    {
        damage = _damage;
        moveSpeed = _speed;
        lifeTime = _duration;

        float effectiveExpandSpeed = EffectiveExpandSpeed;
        maxEffectiveDistance = initialMaxDist + (effectiveExpandSpeed * lifeTime);
    }

    public void SetEnforced(bool _isEnforced)
    {
        bIsEnforced = _isEnforced;
    }

    public void SetOverheat(bool _bIsOverheat, float _burnRatio, int _burnTickCount, float _burnTickInterval)
    {
        bIsOverheat = _bIsOverheat;
        overheatBurnRatio = _burnRatio;
        overheatBurnTickCount = _burnTickCount;
        overheatBurnTickInterval = _burnTickInterval;
    }

    public void SetCritical(bool _bIsCritical)
    {
        bIsCritical = _bIsCritical;
    }

    /// <summary>마무리 벌목 특성 비율(StatComponent.finalAttackHealthPercent, 0~1)과 이번 충격파의 치명타 배율(치명타가 아니면 1).</summary>
    public void SetFinalAttack(float _healthRatio, float _damageMul)
    {
        finalAttackHealthRatio = _healthRatio;
        finalAttackDamageMul = _damageMul;
    }

    public void SetDirection(Vector3 _dir)
    {
        moveDirection = _dir.normalized;
        transform.rotation = Quaternion.FromToRotation(Vector3.right, moveDirection) * InitialRotation;
    }

    public void SetFirstTreeHitCallback(Action _callback)
    {
        firstTreeHitCallback = _callback;
    }

    /// <summary>
    /// 새 게임+ 충격파+ 소형 폭발을 켠다. 피해·치명타·과열 값을 모두 넣은 뒤(AxeExtraAttackCreator.ApplyShockWaveValues 끝) 부른다.
    /// 폭발 피해는 이 충격파의 기본 피해(치명타 포함, 파동 강화 제외)다.
    /// </summary>
    public void SetPlusExplosion(ShockWavePlusExplosionSystem _system, float _density)
    {
        plusExplosionSystem = _system;
        if (null == _system) return;

        plusExplosionDensity = Mathf.Max(0f, _density);
        plusExplosionCarry = 0f;
        plusExplosionSweptOuter = initialMinDist;
        plusExplosionAnglePhase = _system.NextRandom01();
        plusExplosionHit = new ShockWavePlusExplosionSystem.HitParams
        {
            damage = damage,
            bCritical = bIsCritical,
            finalAttackHealthRatio = finalAttackHealthRatio,
            finalAttackDamageMul = finalAttackDamageMul,
            bOverheat = bIsOverheat,
            burnRatio = overheatBurnRatio,
            burnTickCount = overheatBurnTickCount,
            burnTickInterval = overheatBurnTickInterval,
            treeLayerMask = targetLayer.value,
        };
    }

    // 이번 판정 사이 충격파 바깥 반지름이 _r1 → _r2로 늘며 새로 쓸고 간 부채꼴 띠에 폭발을 뿌린다.
    // 개수 = 띠 넓이(등각 공간) / 타일 넓이 x 타일당 개수 x 밀도. 범위 특성으로 충격파가 커지면 면적만큼 개수도 는다.
    // 반지름은 띠 안을 고르게 나눠(층화), 폭 방향은 황금비 수열로 흩어 한쪽으로 몰리지 않게 한다.
    private void EmitPlusExplosions(float _r1, float _r2, float _elapsed, float _expandSpeed)
    {
        if (_r2 <= _r1) return;

        float r1Sq = _r1 * _r1;
        float r2Sq = _r2 * _r2;
        float halfAngleRad = angle * Mathf.Deg2Rad;
        float area = halfAngleRad * (r2Sq - r1Sq); // 부채꼴 넓이 = (전체각/2) x (r2² - r1²), 전체각 = 반각 x 2
        float expected = area / NGPlusTuning.TileIsoArea * NGPlusTuning.ExplosionsPerTile * plusExplosionDensity + plusExplosionCarry;
        int count = (int)expected;
        plusExplosionCarry = expected - count;
        if (count <= 0) return;

        Vector3 center = transform.position;
        Vector2 forward = Vector2.right;
        if (moveDirection.sqrMagnitude > 0.0001f)
        {
            forward = new Vector2(moveDirection.x, moveDirection.y * 2f).normalized;
        }
        Vector2 side = new Vector2(-forward.y, forward.x);
        float spread = halfAngleRad * 0.92f; // 가장자리에 딱 붙지 않게 살짝 안쪽

        ShockWavePlusExplosionSystem system = plusExplosionSystem;
        for (int k = 0; k < count; k++)
        {
            float u = (k + system.NextRandom01()) / count;
            float r = Mathf.Sqrt(Mathf.Lerp(r1Sq, r2Sq, u));

            plusExplosionAnglePhase += 0.6180340f;
            plusExplosionAnglePhase -= Mathf.Floor(plusExplosionAnglePhase);
            float a = (plusExplosionAnglePhase * 2f - 1f) * spread;

            Vector2 iso = (forward * Mathf.Cos(a) + side * Mathf.Sin(a)) * r;
            Vector2 world = new Vector2(center.x + iso.x, center.y + iso.y * 0.5f);
            // 판정 프레임보다 먼저 지나간 자리도 실제로 충격파가 도달한 시점부터 잰다.
            float passedAt = r > initialMaxDist ? (r - initialMaxDist) / _expandSpeed : 0f;
            float delay = Mathf.Lerp(NGPlusTuning.ExplosionDelayMin, NGPlusTuning.ExplosionDelayMax, system.NextRandom01());
            system.Enqueue(world, delay - (_elapsed - passedAt), plusExplosionHit);
        }
    }

    public void Reset()
    {
        angle = 45f; // 각도 고정 유지
        timer = 0f;
        lastDamageCheckTime = 0f;
        startPosition = transform.position;
        targetsInRange.Clear();
        hitTargets.Clear();
        moveDirection = Vector3.right;
        bIsEnforced = false;
        bIsOverheat = false;
        bIsCritical = false;
        finalAttackHealthRatio = 0f;
        finalAttackDamageMul = 1f;
        firstTreeHitCallback = null;
        plusExplosionSystem = null;
        plusExplosionCarry = 0f;

        // 리셋 시 스케일과 범위를 초기 상태로 복구
        transform.localScale = initialScale;
        transform.rotation = InitialRotation;
        minDist = initialMinDist;
        maxDist = initialMaxDist;
        findRange = initialFindRange;
        lastMinDist = initialMinDist;

        Sound.Play(SoundID.ShockWaveAppear, transform.position);
    }

    private void ApplyShockWaveDamage()
    {
        if (CollisionSystem.Instance == null) return;

        using var _profile = ChopProfilerMarkers.ShockWaveCheck.Auto();

        // 현재 확장된 findRange를 사용하여 검색
        CollisionSystem.Instance.GetCollidablesInRadius(transform.position, findRange, targetLayer.value, targetsInRange);

        Vector3 centerPos = transform.position;
        Vector3 isoForward = Vector3.right;
        if (moveDirection.sqrMagnitude > 0.0001f)
        {
            isoForward = new Vector3(moveDirection.x, moveDirection.y * 2f, 0f).normalized;
        }

        // AttackComponent.cs와 완전히 동일한 코사인 임계값 계산
        float cosThreshold = Mathf.Cos(angle * Mathf.Deg2Rad);

        // 스윕(Sweep) 로직: 이전 주기의 안쪽 반지름(lastMinDist)부터 현재 주기의 바깥쪽 반지름(maxDist)까지 한 번에 검사하여 터널링 방지
        float sweepMinDistSqr = lastMinDist * lastMinDist;
        float maxDistSqr = maxDist * maxDist;

        // 이 판정에서 쓰러지는 나무들의 타일맵 쓰기를 루프가 끝날 때 한 번에 반영한다(결과는 같다 - TreeTileWriteBatch 참고).
        TreeTileWriteBatch.Begin();
        try
        {
            ApplyShockWaveDamageToTargets(centerPos, isoForward, cosThreshold, sweepMinDistSqr, maxDistSqr);
        }
        finally
        {
            TreeTileWriteBatch.End();
        }
    }

    private void ApplyShockWaveDamageToTargets(Vector3 centerPos, Vector3 isoForward, float cosThreshold, float sweepMinDistSqr, float maxDistSqr)
    {
        // 충격파로 쓰러지는 나무는 플레이어 공격으로 벌목된 것이다(PlayerAttackDamageScope 참고).
        using var _playerAttackScope = PlayerAttackDamageScope.Enter();

        for (int i = 0; i < targetsInRange.Count; i++)
        {
            var target = targetsInRange[i];

            // 1. 이미 맞은 대상인지 먼저 체크 (O(1))
            if (hitTargets.Contains(target)) continue;
            
            // 2. 타입 체크 (레이어 필터링이 잘 되어 있다면 무시 가능하지만 안전을 위해 유지)
            if (!(target is TreeObj treeObj)) continue;

            // 묘목은 어떤 상호작용도 받지 않는다(피해, 화상, 첫 타격 콜백 모두).
            if (!treeObj.bCanApplyDamage) continue;

            // targetsInRange는 루프 시작 전에 뽑아 둔 목록이라, 앞 대상이 쓰러지며 일어난 연쇄 피해(포자막 폭발 등)로 같은 프레임에
            // 이미 죽어 풀로 반환된 나무가 섞여 있을 수 있다. 풀 반환 시 ResetTree가 bDead/HP를 되돌려
            // 산 나무처럼 보이므로 풀 상태와 활성 여부로 거른다.
            // 활성 여부(activeInHierarchy, 엔진 호출)는 아래 거리·각도 판정을 통과한 나무에만 묻는다.
            // 탐색 원은 부채꼴 고리보다 훨씬 넓어 후보 대부분이 거리·각도에서 걸러지기 때문이다. 판정들은 모두
            // 상태를 바꾸지 않는 읽기라 순서를 바꿔도 맞는 나무는 같다.
            if (treeObj.IsPooled) continue;

            Vector3 targetPos = treeObj.Position + treeObj.Offset;
            float isoDistSq = GetIsometricDistSq(targetPos, centerPos);

            // 3. 거리 범위 체크 (타원 적용 및 스윕)
            if (isoDistSq >= sweepMinDistSqr && isoDistSq <= maxDistSqr)
            {
                // AttackComponent.cs와 완전히 동일한 타원 판정 로직
                Vector3 targetOffset = targetPos - centerPos;
                Vector3 targetDir = Vector3.right;
                if (targetOffset.sqrMagnitude > 0.0001f)
                {
                    targetDir = new Vector3(targetOffset.x, targetOffset.y * 2f, 0f).normalized;
                }

                float dot = Vector3.Dot(isoForward, targetDir);

                if (dot >= cosThreshold && treeObj.gameObject.activeInHierarchy)
                {
                    float finalDamage = damage;
                    if (bIsEnforced && maxEffectiveDistance > 0f)
                    {
                        float isoDistFromStartSq = GetIsometricDistSq(targetPos, startPosition);
                        float isoDistFromStart = Mathf.Sqrt(isoDistFromStartSq);
                        float t = Mathf.Clamp01(isoDistFromStart / maxEffectiveDistance);
                        float damageMultiplier = Mathf.Lerp(1.5f, 1.0f, t);
                        finalDamage *= damageMultiplier;
                    }

                    // 마무리 벌목: 체력이 기준 이하인 나무는 남은 체력 전부(치명타 배율 포함)를 받는다.
                    finalDamage = FinalAttackRule.ApplyToSkillDamage(treeObj, finalDamage, finalAttackHealthRatio, finalAttackDamageMul);

                    treeObj.TakeDamage(finalDamage, true, bIsCritical);
                    hitTargets.Add(target);

                    // 루미(새 게임+ 특성): 충격파가 나무에 준 피해의 일정 비율로 추가 타격한다. 루미가 없으면 아무 일도 없다.
                    LumiCompanion.ReportHit(treeObj, finalDamage);

                    // 과열 충격파에 맞은 나무에는 방금 들어간 피해의 비율로 화상을 건다(부메랑·드론과 같은 화상 하나를 공유).
                    // 이 타격으로 죽어 풀로 반환됐으면 ApplyOverheatBurn이 IsPooled/활성 여부 가드로 알아서 무시한다.
                    if (bIsOverheat)
                    {
                        treeObj.ApplyOverheatBurn(overheatBurnRatio, overheatBurnTickCount, overheatBurnTickInterval, true);
                    }

                    if (firstTreeHitCallback != null)
                    {
                        Action callback = firstTreeHitCallback;
                        firstTreeHitCallback = null;
                        callback.Invoke();
                    }
                }
            }
        }
    }

    private float GetIsometricDistSq(Vector3 _p1, Vector3 _p2)
    {
        float _dx = _p1.x - _p2.x;
        float _dy = (_p1.y - _p2.y) * 2f;
        return _dx * _dx + _dy * _dy;
    }

    private void Update()
    {
        bool bIsFinished = false;
        float elapsed = timer + Time.deltaTime;
        timer = elapsed;

        if (timer >= lifeTime)
        {
            timer = lifeTime; // 최대 사거리 초과 방지
            bIsFinished = true;
        }

        // 1. 이동 거리에 따른 충돌 범위 확장
        // 기존에 날아가던 총합 속도(중심 이동 속도 + 스케일로 인한 범위 증가 속도)를 계산
        float effectiveExpandSpeed = EffectiveExpandSpeed;
        float expandDistance = effectiveExpandSpeed * timer;

        // 판정 수치들은 차이를 유지하기 위해 곱연산 대신 합연산 적용
        minDist = initialMinDist + expandDistance;
        maxDist = initialMaxDist + expandDistance;
        findRange = initialFindRange + expandDistance;

        // 2. 판정 주기 조절 (끝부분 누락을 방지하기 위해 종료 시에도 강제 판정)
        if (bIsFinished || timer >= lastDamageCheckTime + DAMAGE_CHECK_INTERVAL)
        {
            lastDamageCheckTime = timer;
            ApplyShockWaveDamage();
            lastMinDist = minDist; // 스윕 시작점 갱신

            // 새 게임+ 충격파+ 소형 폭발(일반 모드는 항상 null이라 건너뛴다).
            if (null != plusExplosionSystem)
            {
                EmitPlusExplosions(plusExplosionSweptOuter, maxDist, elapsed, effectiveExpandSpeed);
                plusExplosionSweptOuter = maxDist;
            }
        }

        if (bIsFinished)
        {
            ReturnToPoolEvent?.Invoke(this);
        }
    }

    private void OnDrawGizmos()
    {
        Vector3 centerPos = transform.position;
        Vector3 dir = moveDirection.normalized;

        // 에디터가 실행 중이 아닐 때는 moveDirection이 기본값일 수 있으므로 transform.right 사용
        if (dir.sqrMagnitude < 0.0001f)
        {
            dir = transform.right;
        }

        Vector3 isoDir = new Vector3(dir.x, dir.y * 2f, 0f).normalized;

        // AttackComponent와 동일하게 angle 자체가 반각을 의미함
        Vector3 leftDir = Quaternion.Euler(0, 0, angle) * isoDir;
        Vector3 rightDir = Quaternion.Euler(0, 0, -angle) * isoDir;

        Vector3 ApplyIsometricScale(Vector3 v) => new Vector3(v.x, v.y * 0.5f, v.z);

        // 1. 전체 탐색 범위 (findRange) - 하늘색 타원
        Gizmos.color = new Color(0f, 0.8f, 1f, 0.15f);
        DrawWireEllipse(centerPos, findRange, findRange * 0.5f);

        // 2. 실제 타격 판정 부채꼴 범위 (Sector Ring) - 빨간색
        Gizmos.color = Color.red;

        Vector3 leftMin = ApplyIsometricScale(leftDir * minDist);
        Vector3 leftMax = ApplyIsometricScale(leftDir * maxDist);
        Vector3 rightMin = ApplyIsometricScale(rightDir * minDist);
        Vector3 rightMax = ApplyIsometricScale(rightDir * maxDist);

        // 좌우 경계선
        Gizmos.DrawLine(centerPos + leftMin, centerPos + leftMax);
        Gizmos.DrawLine(centerPos + rightMin, centerPos + rightMax);

        // 최소/최대 거리 원호(Arc) 그리기
        int segments = 16;
        Vector3 prevMinPoint = centerPos + leftMin;
        Vector3 prevMaxPoint = centerPos + leftMax;

        for (int i = 1; i <= segments; i++)
        {
            float t = (float)i / segments;
            float currAngle = Mathf.Lerp(angle, -angle, t);
            Vector3 currDir = Quaternion.Euler(0, 0, currAngle) * isoDir;

            Vector3 currMinPoint = centerPos + ApplyIsometricScale(currDir * minDist);
            Vector3 currMaxPoint = centerPos + ApplyIsometricScale(currDir * maxDist);

            Gizmos.DrawLine(prevMinPoint, currMinPoint);
            Gizmos.DrawLine(prevMaxPoint, currMaxPoint);

            prevMinPoint = currMinPoint;
            prevMaxPoint = currMaxPoint;
        }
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

    public void SetVisualOrigin(Transform _transform)
    {
        visualOrigin = _transform;
    }
}
