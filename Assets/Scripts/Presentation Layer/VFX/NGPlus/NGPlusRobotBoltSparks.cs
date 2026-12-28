using UnityEngine;

/// <summary>
/// 새 게임+ 벌목 로봇+ "번개 창"에서 튀는 파티클. RobotPierceSystem이 색(평소·과열)마다 하나씩 만들어 모든 발이 같이 쓴다.
/// - 불꽃(sparks): 탄두가 지나는 자리에서 땅 위 방향으로 튀어, 포물선으로 아래 땅에 떨어진다. 땅에 닿으면 몇 알은 한 번 더 작게 튄다(하위 방출기 hops).
/// - 전기 알갱이(motes): 지나간 길에 잠깐 남아 깜박이며 떠오른다.
/// 속도는 땅 위(가로 : 세로 = 2 : 1로 눌린 바닥) + 높이로 잡는다. 그래서 어느 쪽으로 쏴도 불꽃이 아이소메트릭 바닥 위로 흩어진다.
/// 그림(픽셀 격자·색)은 NGPlusRobotBoltSpark 셰이더가 맡는다. 시각 전용이라 피해·판정과 무관하다.
/// </summary>
public class NGPlusRobotBoltSparks : MonoBehaviour
{
    [SerializeField] private ParticleSystem sparks;
    [SerializeField] private ParticleSystem hops;
    [SerializeField] private ParticleSystem motes;

    [Header("불꽃")]
    [SerializeField, Tooltip("불꽃 한 알이 나오는 평균 간격(월드)")] private float sparkSpacing = 0.36f;
    [SerializeField, Tooltip("땅 위로 튀는 속도(월드/초) 최소, 최대")] private Vector2 groundSpeed = new Vector2(1.0f, 4.2f);
    [SerializeField, Tooltip("위로 솟는 속도(월드/초) 최소, 최대")] private Vector2 riseSpeed = new Vector2(-0.2f, 2.8f);
    [SerializeField, Tooltip("떨어지는 가속도(프리팹 불꽃의 Force over Lifetime y와 같은 크기로)")] private float gravity = 9f;
    [SerializeField, Tooltip("총구에서 한 번에 튀는 불꽃 수")] private int muzzleCount = 9;

    [Header("전기 알갱이")]
    [SerializeField, Tooltip("알갱이 한 알이 남는 평균 간격(월드)")] private float moteSpacing = 0.6f;

    private uint rng = 0x2545F491u;

    private float Next01()
    {
        rng ^= rng << 13;
        rng ^= rng >> 17;
        rng ^= rng << 5;
        return (rng & 0xFFFFFF) / 16777216f;
    }

    /// <summary>재질과 정렬 층을 정한다(만든 직후 한 번).</summary>
    public void Setup(Material _material, int _sortingLayerId, int _sortingOrder)
    {
        SetupOne(sparks, _material, _sortingLayerId, _sortingOrder);
        SetupOne(hops, _material, _sortingLayerId, _sortingOrder);
        SetupOne(motes, _material, _sortingLayerId, _sortingOrder);
    }

    private static void SetupOne(ParticleSystem _ps, Material _material, int _layerId, int _order)
    {
        if (null == _ps) return;
        ParticleSystemRenderer r = _ps.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = _material;
        r.sortingLayerID = _layerId;
        r.sortingOrder = _order;
    }

    /// <summary>총구에서 앞으로 부채꼴로 튀는 불꽃.</summary>
    public void EmitMuzzle(Vector2 _origin, Vector2 _dir, float _altitude)
    {
        for (int i = 0; i < muzzleCount; i++) EmitSpark(_origin + _dir * 0.15f, _dir, 0.55f, 1.35f, _altitude);
    }

    /// <summary>탄두가 이번 프레임에 지나간 구간(_from ~ _to, 월드 거리)에 불꽃과 알갱이를 흩뿌린다.</summary>
    public void EmitAlong(Vector2 _origin, Vector2 _dir, float _from, float _to, float _altitude)
    {
        float span = _to - _from;
        if (span <= 0f) return;

        for (int i = Count(span / Mathf.Max(sparkSpacing, 0.05f)); i > 0; i--)
        {
            EmitSpark(_origin + _dir * (_from + span * Next01()), _dir, 1.25f, 1f, _altitude);
        }

        Vector2 nrm = new Vector2(-_dir.y, _dir.x);
        for (int i = Count(span / Mathf.Max(moteSpacing, 0.05f)); i > 0; i--)
        {
            ParticleSystem.EmitParams e = new ParticleSystem.EmitParams();
            e.position = _origin + _dir * (_from + span * Next01()) + nrm * ((Next01() - 0.5f) * 0.36f);
            e.velocity = new Vector3((Next01() - 0.5f) * 0.5f, 0.1f + 0.35f * Next01(), 0f);
            motes.Emit(e, 1);
        }
    }

    public void Clear()
    {
        sparks.Clear(true);
        motes.Clear(true);
    }

    // 평균 개수를 정수로(소수 부분은 확률로 한 알).
    private int Count(float _average)
    {
        int n = (int)_average;
        return Next01() < _average - n ? n + 1 : n;
    }

    // _spread = 진행 방향에서 벌어지는 최대 각(라디안), 땅 위에서 잰다.
    private void EmitSpark(Vector2 _pos, Vector2 _dir, float _spread, float _speedMul, float _altitude)
    {
        float angle = Mathf.Atan2(_dir.y * 2f, _dir.x) + (Next01() * 2f - 1f) * _spread;
        float r = Next01();
        float speed = Mathf.Lerp(groundSpeed.x, groundSpeed.y, r * r) * _speedMul; // 대부분은 가까이, 몇 알만 멀리
        float rise = Mathf.Lerp(riseSpeed.x, riseSpeed.y, Next01());
        float fallTime = (rise + Mathf.Sqrt(Mathf.Max(rise * rise + 2f * gravity * Mathf.Max(_altitude, 0.05f), 0f))) / gravity;

        ParticleSystem.EmitParams e = new ParticleSystem.EmitParams();
        e.position = _pos;
        e.velocity = new Vector3(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed * 0.5f + rise, 0f);
        e.startLifetime = fallTime; // 수명이 끝나는 자리가 곧 아래 땅이다
        sparks.Emit(e, 1);
    }
}
