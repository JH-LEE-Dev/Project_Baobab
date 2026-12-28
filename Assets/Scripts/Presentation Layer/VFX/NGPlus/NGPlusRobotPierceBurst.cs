using UnityEngine;

/// <summary>
/// 새 게임+ 벌목 로봇+ 번개가 나무를 꿰뚫는 순간, 뚫고 나간 쪽(맞은 쪽의 반대편)으로 고르게 퍼지는 동그란 빛알 몇 개.
/// RobotPierceSystem이 색(평소·과열)마다 하나씩 만들어 모든 발이 같이 쓴다.
/// 나무에는 이미 맞는 섬광과 감전 파동이 있으므로 개수를 적게 두고 깜박임이나 잔가루를 넣지 않는다.
/// 방향은 땅 위(가로 : 세로 = 2 : 1로 눌린 바닥)에서 벌리고 높이 몫을 조금 더해, 어느 쪽으로 쏴도 아이소메트릭 공간으로 흩어진다.
/// 빠르게 나와 곧 멈추며 작아져 꺼진다(프리팹의 Speed Modifier 곡선 = (1 - t)^2). 땅으로 떨어지지 않는다.
/// 모양과 색은 NGPlusRobotPierceDust 셰이더가 맡는다. 시각 전용이라 피해·판정과 무관하다.
/// </summary>
public class NGPlusRobotPierceBurst : MonoBehaviour
{
    [SerializeField] private ParticleSystem dust;
    [SerializeField, Tooltip("한 그루에서 나오는 빛알 수(진행 방향 양옆으로 반씩)")] private int count = 8;
    [SerializeField, Tooltip("처음 지름(픽셀) 최소, 최대")] private Vector2 diameter = new Vector2(3.6f, 5f);
    [SerializeField, Tooltip("맞은 자리에서 진행 방향으로 이만큼 앞(나무를 빠져나오는 자리, 월드)")] private float exitOffset = 0.4f;
    [SerializeField, Tooltip("진행 방향에서 벌어지는 각(도, 땅 위) 최소, 최대. 최소를 두어 번개 줄기에 가려지지 않게 한다")] private Vector2 spread = new Vector2(16f, 58f);
    [SerializeField, Tooltip("날아가는 거리(월드) 바깥쪽, 진행 방향 쪽")] private Vector2 travel = new Vector2(0.9f, 1.9f);
    [SerializeField, Tooltip("수명(초) 최소, 최대")] private Vector2 life = new Vector2(0.34f, 0.46f);

    private const float SpeedCurveArea = 1f / 3f; // Speed Modifier 곡선 (1 - t)^2의 넓이 = 처음 속도로 갔을 거리 대비 실제 거리

    private uint rng = 0x9E3779B9u;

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
        ParticleSystemRenderer r = dust.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = _material;
        r.sortingLayerID = _sortingLayerId;
        r.sortingOrder = _sortingOrder;
    }

    /// <summary>_pos = 번개가 나무를 지나는 자리, _dir = 번개 진행 방향(단위 벡터).</summary>
    public void Emit(Vector2 _pos, Vector2 _dir)
    {
        Vector2 exit = _pos + _dir * exitOffset;
        Vector2 across = new Vector2(-_dir.y, _dir.x);
        float forward = Mathf.Atan2(_dir.y * 2f, _dir.x);
        int half = Mathf.Max(count / 2, 1);
        for (int i = 0; i < count; i++)
        {
            // 양옆을 똑같이 나눈 칸마다 하나씩. 진행 방향에 가까울수록 멀리 가서 고른 부채꼴이 된다.
            float t = (i / 2 + 0.25f + 0.5f * Next01()) / half;
            float side = 0 == (i & 1) ? 1f : -1f;
            float angle = forward + side * Mathf.Lerp(spread.x, spread.y, t) * Mathf.Deg2Rad;
            Vector2 way = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.5f + Mathf.Lerp(0f, 0.25f, Next01())).normalized;
            float time = Mathf.Lerp(life.x, life.y, Next01());
            float distance = Mathf.Lerp(travel.y, travel.x, t) * Mathf.Lerp(0.85f, 1.1f, Next01());

            ParticleSystem.EmitParams e = new ParticleSystem.EmitParams();
            e.position = exit + across * (side * 0.12f);
            e.velocity = way * (distance / (time * SpeedCurveArea));
            e.startLifetime = time;
            e.startColor = new Color(Mathf.Round(Mathf.Lerp(diameter.x, diameter.y, Next01())) / 8f, 0f, 0f, 1f);
            dust.Emit(e, 1);
        }
    }

    public void Clear()
    {
        dust.Clear(true);
    }
}
