using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 루미(새 게임+ 특성 "루미", SkillCommandType.Lumi) - 원정에 함께 가는 작은 요정.
///
/// [동작]
/// 도끼 평타(AttackComponent.ProcessAxeHit, 회전베기 제외)나 충격파(ShockWave)가 나무에 피해를 주면 ReportHit으로 알려 온다.
/// 루미는 그 피해의 statComponent.lumiDamageRatio(20 = 20%)만큼 짧은 지연(strikeDelay) 뒤 같은 나무를 한 번 더 때린다.
/// 그 사이 나무가 쓰러졌거나 풀로 돌아갔으면 때리지 않는다. 다른 공격(회전베기·부메랑·드론·화상 등)에는 발동하지 않는다.
/// 루미의 타격은 타격음·진동 없이 피해만 준다(TreeObj.TakeLumiDamage) - 주 타격 소리와 겹치지 않게.
///
/// [모습] 정식 그림이 들어오기 전 임시 모습. 기획서대로 2x2 도트가 캐릭터 주변을 팅커벨처럼 맴돈다.
/// 그림은 새로 그리지 않고 본편 VFX가 쓰는 Dot 스프라이트(전리품 위성과 같은 것, 가운데 2x2 흰 픽셀)를 원래 크기 그대로 HDR 색으로 띄운다.
/// 타격이 예약되면 대상 나무로 쏜살같이 날아갔다가 다시 캐릭터 곁으로 돌아온다.
///
/// 캐릭터(Character)가 던전에 들어설 때(SetWhereIsCharacter) 루미 비율이 0보다 크면 켜고, 마을에서는 끈다.
/// 캐릭터의 자식이라 차량 탑승으로 캐릭터가 꺼지면 함께 숨는다.
/// </summary>
public class LumiCompanion : MonoBehaviour
{
    private struct PendingStrike
    {
        public TreeObj tree;
        // 예약할 때의 나무 재사용 횟수. 그 사이 나무가 쓰러져 풀로 돌아갔다가 다른 자리에 다시 나왔으면 값이 달라져 치지 않는다.
        public int reuseCount;
        public float damage;
        public float dueTime;
    }

    // 지금 원정에서 활동 중인 루미. 평타·충격파 쪽이 ReportHit으로 부른다(없으면 아무 일도 없다).
    private static LumiCompanion active;

    [Header("Strike")]
    [SerializeField, Tooltip("주 타격 뒤 루미 타격까지의 지연(초)")]
    private float strikeDelay = 0.15f;
    [SerializeField, Tooltip("한 번에 기다릴 수 있는 루미 타격 수. 넘치면 가장 오래된 것부터 바로 친다.")]
    private int maxPending = 32;

    [Header("Visual")]
    [SerializeField, ColorUsage(true, true)]
    private Color dotColor = new Color(1.6f, 1.5f, 1.05f, 1f);
    [SerializeField] private float orbitRadiusX = 0.42f;
    [SerializeField] private float orbitRadiusY = 0.2f;
    [SerializeField] private float orbitHeight = 0.55f;
    [SerializeField] private float orbitSpeed = 2.4f; // rad/s
    [SerializeField] private float wobbleAmount = 0.08f;
    [SerializeField] private float followSmoothTime = 0.12f;
    [SerializeField] private float dashSpeed = 14f;
    [SerializeField] private float strikeHeight = 0.35f;

    private Transform followTarget;
    // 정렬 기준이 되는 캐릭터 발밑(캐릭터 루트). followTarget(몸 중심)은 발보다 위라 그걸로 정렬하면 늘 캐릭터 뒤로 간다.
    private Transform groundTarget;
    private Transform cachedTransform;
    private SpriteRenderer dotRenderer;
    private StatComponent stat;
    private readonly List<PendingStrike> pending = new List<PendingStrike>(32);
    private Vector3 velocity;
    private float orbitAngle;
    private float time;
    private bool bRunning;

    /// <summary>평타·충격파가 나무에 피해를 준 직후 부른다. 루미가 없거나 비율이 0이면 아무 일도 없다.</summary>
    public static void ReportHit(TreeObj _tree, float _damage)
    {
        if (null == active || null == _tree || _damage <= 0f) return;
        active.Enqueue(_tree, _damage);
    }

    /// <summary>Character가 처음 한 번 만든다. _dotSprite는 본편 VFX의 Dot 스프라이트.</summary>
    public static LumiCompanion Create(Transform _owner, Transform _followTarget, StatComponent _stat, Sprite _dotSprite, int _sortingLayerID)
    {
        GameObject go = new GameObject("Lumi");
        go.transform.SetParent(_owner, false);
        LumiCompanion lumi = go.AddComponent<LumiCompanion>();
        lumi.cachedTransform = go.transform;
        lumi.followTarget = _followTarget;
        lumi.groundTarget = _owner;
        lumi.stat = _stat;

        GameObject dot = new GameObject("LumiDot");
        dot.transform.SetParent(go.transform, false);
        lumi.dotRenderer = dot.AddComponent<SpriteRenderer>();
        lumi.dotRenderer.sprite = _dotSprite;
        lumi.dotRenderer.color = lumi.dotColor;
        lumi.dotRenderer.sortingLayerID = _sortingLayerID;
        // Dot 스프라이트는 32x32 캔버스(32 PPU) 한가운데에 흰 2x2 픽셀만 있는 그림이라, 원래 크기 그대로 두면 화면에 2x2 도트로 찍힌다.
        // (줄이면 안 보일 만큼 작아진다.) 재질도 바꾸지 않는다 - 숲에 떨어지는 전리품의 위성(ItemAuraOrbitController)과 같은 방식.
        dot.transform.localScale = Vector3.one;

        lumi.bRunning = false;
        go.SetActive(false);
        return lumi;
    }

    /// <summary>던전에 들어설 때(true) / 마을로 갈 때(false). 켤 때는 캐릭터 곁에서 바로 시작한다.</summary>
    public void SetRunning(bool _bRunning)
    {
        pending.Clear();
        bRunning = _bRunning;
        gameObject.SetActive(_bRunning);

        if (true == _bRunning)
        {
            velocity = Vector3.zero;
            orbitAngle = Random.Range(0f, Mathf.PI * 2f);
            cachedTransform.position = GetOrbitPosition();
        }
    }

    private void OnEnable()
    {
        if (true == bRunning) active = this;
    }

    private void OnDisable()
    {
        if (active == this) active = null;
        // 캐릭터가 꺼지는 동안(차량 탑승·씬 전환)에는 예약된 타격을 버린다.
        pending.Clear();
    }

    private void Enqueue(TreeObj _tree, float _damage)
    {
        float ratio = null != stat ? stat.lumiDamageRatio : 0f;
        if (ratio <= 0f) return;

        if (pending.Count >= maxPending)
        {
            ApplyStrike(pending[0]);
            pending.RemoveAt(0);
        }

        pending.Add(new PendingStrike { tree = _tree, reuseCount = _tree.ReuseCount, damage = _damage * ratio, dueTime = Time.time + strikeDelay });
    }

    private void Update()
    {
        // 예약된 루미 타격을 시간 순서대로 처리한다.
        float now = Time.time;
        int done = 0;
        while (done < pending.Count && pending[done].dueTime <= now)
        {
            ApplyStrike(pending[done]);
            done++;
        }
        if (done > 0) pending.RemoveRange(0, done);
    }

    private static void ApplyStrike(PendingStrike _strike)
    {
        TreeObj tree = _strike.tree;
        if (false == IsSameLiveTree(_strike)) return;
        if (tree.bDead || false == tree.bCanApplyDamage) return;

        // 루미 타격으로 쓰러지는 나무도 플레이어 공격으로 벌목된 것이다(PlayerAttackDamageScope 참고).
        using var _playerAttackScope = PlayerAttackDamageScope.Enter();
        tree.TakeLumiDamage(_strike.damage);
    }

    // 예약 때의 그 나무가 아직 그 자리에 살아 있는지(풀로 돌아갔거나, 돌아갔다가 다른 나무로 다시 나오지 않았는지).
    private static bool IsSameLiveTree(PendingStrike _strike)
    {
        TreeObj tree = _strike.tree;
        return null != tree && false == tree.IsPooled && tree.ReuseCount == _strike.reuseCount && tree.gameObject.activeInHierarchy;
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        time += dt;
        orbitAngle += orbitSpeed * dt;

        Vector3 pos = cachedTransform.position;
        TreeObj target = 0 < pending.Count && IsSameLiveTree(pending[0]) ? pending[0].tree : null;
        float heightAboveGround;

        if (null != target)
        {
            // 타격 예약 중: 나무 줄기로 곧장 날아간다.
            Vector3 hitPoint = (Vector3)(target.Position + target.Offset) + new Vector3(0f, strikeHeight, 0f);
            hitPoint.z = pos.z;
            pos = Vector3.MoveTowards(pos, hitPoint, dashSpeed * dt);
            velocity = Vector3.zero;
            heightAboveGround = strikeHeight;
        }
        else
        {
            Vector3 desired = GetOrbitPosition();
            desired.z = pos.z;
            pos = Vector3.SmoothDamp(pos, desired, ref velocity, followSmoothTime);
            // 궤도 중심(몸 중심)은 발밑보다 위에 있다. 그만큼과 궤도 높이를 빼야 발밑 기준 앞뒤가 맞는다.
            float centerLift = null != followTarget && null != groundTarget ? followTarget.position.y - groundTarget.position.y : 0f;
            heightAboveGround = centerLift + orbitHeight;
        }

        cachedTransform.position = pos;

        // 아이소메트릭 정렬: 캐릭터와 같은 규칙(order = -지면Y×100, 지면 Y가 낮을수록 앞)으로, 공중 높이를 뺀 자리를 지면으로 본다.
        // 궤도 앞쪽 반(캐릭터 발보다 아래)에서는 캐릭터 앞에, 뒤쪽 반에서는 캐릭터 뒤에 그려진다.
        if (null != dotRenderer)
        {
            float groundY = pos.y - heightAboveGround;
            dotRenderer.sortingOrder = -Mathf.RoundToInt(groundY * 100f);
        }
    }

    // 캐릭터 둘레 타원 궤도 + 살짝 흔들림(팅커벨처럼 맴돌기).
    private Vector3 GetOrbitPosition()
    {
        Vector3 center = null != followTarget ? followTarget.position : cachedTransform.position;
        float wobbleX = Mathf.Sin(time * 3.1f) * wobbleAmount;
        float wobbleY = Mathf.Sin(time * 4.7f + 1.3f) * wobbleAmount;
        return center + new Vector3(
            Mathf.Cos(orbitAngle) * orbitRadiusX + wobbleX,
            orbitHeight + Mathf.Sin(orbitAngle) * orbitRadiusY + wobbleY,
            0f);
    }
}
