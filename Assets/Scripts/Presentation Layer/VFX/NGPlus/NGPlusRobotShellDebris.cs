using UnityEngine;

/// <summary>
/// 새 게임+ 벌목 로봇+ 포탄에서 튀는 파티클. RobotPierceSystem이 색(평소·과열)마다 하나씩 만들어 모든 발이 같이 쓴다.
/// - 불똥(sparks): 포구와 뚫린 나무에서 앞으로 튀어 포물선으로 땅에 떨어지고, 몇 알은 한 번 더 작게 튄다(하위 방출기 hops).
/// - 나뭇조각(chips): 뚫린 나무에서 진행 방향으로 튀어 나가 돌면서 땅에 떨어진다. 색은 스테이지 나무를 따른다.
/// - 불붙은 조각(embers): 뚫린 나무에서 도트 연기 꼬리를 그리며 떨어진다.
/// 속도는 땅 위(가로 : 세로 = 2 : 1로 눌린 바닥) + 높이로 잡고, 수명이 끝나는 자리가 곧 땅이다.
/// 시각 전용이라 피해·판정과 무관하다.
/// </summary>
public class NGPlusRobotShellDebris : MonoBehaviour
{
    [SerializeField] private ParticleSystem sparks;
    [SerializeField] private ParticleSystem hops;
    [SerializeField] private ParticleSystem chips;
    [SerializeField] private ParticleSystem embers;

    [SerializeField, Tooltip("떨어지는 가속도(프리팹 파티클의 Force over Lifetime y와 같은 크기로)")] private float gravity = 14f;

    [Header("포구")]
    [SerializeField, Tooltip("한 발에 튀는 불똥 수")] private int muzzleSparks = 7;

    [Header("뚫린 나무 한 그루")]
    [SerializeField, Tooltip("불똥 수")] private int pierceSparks = 5;
    [SerializeField, Tooltip("나뭇조각 수")] private int pierceChips = 6;
    [SerializeField, Tooltip("불붙은 조각 수")] private int pierceEmbers = 3;
    [SerializeField, Tooltip("나뭇조각 길이(픽셀) 최소, 최대")] private Vector2 chipLength = new Vector2(4f, 8f);

    [Header("감전 파동에만 맞은 나무 한 그루")]
    [SerializeField, Tooltip("나뭇조각 수")] private int knockChips = 3;
    [SerializeField, Tooltip("불똥 수")] private int knockSparks = 2;

    private uint rng = 0x51F15E3Bu;
    private float stageInfo;

    private float Next01()
    {
        rng ^= rng << 13;
        rng ^= rng >> 17;
        rng ^= rng << 5;
        return (rng & 0xFFFFFF) / 16777216f;
    }

    /// <summary>재질과 정렬 층을 정한다(만든 직후 한 번).</summary>
    public void Setup(Material _spark, Material _chip, Material _ember, int _sortingLayerId, int _sortingOrder)
    {
        SetupOne(sparks, _spark, _sortingLayerId, _sortingOrder);
        SetupOne(hops, _spark, _sortingLayerId, _sortingOrder);
        SetupOne(chips, _chip, _sortingLayerId, _sortingOrder);
        SetupOne(embers, _ember, _sortingLayerId, _sortingOrder);
    }

    /// <summary>나뭇조각 색을 고를 스테이지(0 ~ 3).</summary>
    public void SetStage(int _index)
    {
        stageInfo = Mathf.Clamp(_index, 0, 3) / 3f;
    }

    private static void SetupOne(ParticleSystem _ps, Material _material, int _layerId, int _order)
    {
        ParticleSystemRenderer r = _ps.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = _material;
        r.sortingLayerID = _layerId;
        r.sortingOrder = _order;
    }

    /// <summary>포구에서 앞으로 부채꼴로 튀는 불똥.</summary>
    public void EmitMuzzle(Vector2 _origin, Vector2 _dir, float _altitude)
    {
        for (int i = 0; i < muzzleSparks; i++)
        {
            Throw(sparks, _origin + _dir * 0.3f, _dir, 0.6f, new Vector2(3f, 11f), new Vector2(0f, 3f), _altitude, new Color(0f, 0f, 0f, 1f));
        }
    }

    /// <summary>_pos = 포탄이 나무를 지나는 자리, _dir = 진행 방향(단위 벡터), _altitude = 그 자리의 땅 위 높이(월드).</summary>
    public void EmitPierce(Vector2 _pos, Vector2 _dir, float _altitude)
    {
        for (int i = 0; i < pierceSparks; i++)
        {
            Throw(sparks, _pos + _dir * 0.25f, _dir, 0.55f, new Vector2(3f, 12f), new Vector2(0f, 3.5f), _altitude, new Color(0f, 0f, 0f, 1f));
        }
        for (int i = 0; i < pierceChips; i++)
        {
            Throw(chips, _pos + _dir * 0.15f, _dir, 0.8f, new Vector2(1.6f, 7f), new Vector2(1.2f, 5f), _altitude, ChipInfo(i));
        }
        for (int i = 0; i < pierceEmbers; i++)
        {
            Throw(embers, _pos + _dir * 0.2f, _dir, 0.7f, new Vector2(2.5f, 8f), new Vector2(2.2f, 5.2f), _altitude, new Color(0f, 0f, 0f, 1f), true);
        }
    }

    /// <summary>감전 파동에만 맞은 나무의 밑동에서 튀는 조각 몇 개. _dir = 파동 한가운데에서 바깥쪽.</summary>
    public void EmitKnock(Vector2 _pos, Vector2 _dir, float _altitude)
    {
        for (int i = 0; i < knockChips; i++)
        {
            Throw(chips, _pos, _dir, 1.3f, new Vector2(0.8f, 3f), new Vector2(1.8f, 3.6f), _altitude, ChipInfo(i));
        }
        for (int i = 0; i < knockSparks; i++)
        {
            Throw(sparks, _pos, _dir, 1.3f, new Vector2(1.5f, 5f), new Vector2(1.5f, 3.5f), _altitude, new Color(0f, 0f, 0f, 1f));
        }
    }

    private Color ChipInfo(int _i)
    {
        return new Color(Mathf.Lerp(chipLength.x, chipLength.y, Next01()) / 8f, 0 == _i % 2 ? 1f : 0f, Next01(), stageInfo);
    }

    public void Clear()
    {
        sparks.Clear(true);
        chips.Clear(true);
        embers.Clear(true);
    }

    // _spread = 진행 방향에서 벌어지는 최대 각(라디안), 땅 위에서 잰다.
    private void Throw(ParticleSystem _ps, Vector2 _pos, Vector2 _dir, float _spread, Vector2 _speed, Vector2 _rise, float _altitude, Color _info, bool _bLifeInfo = false)
    {
        float angle = Mathf.Atan2(_dir.y * 2f, _dir.x) + (Next01() * 2f - 1f) * _spread;
        float speed = Mathf.Lerp(_speed.x, _speed.y, Next01() * Next01());
        float rise = Mathf.Lerp(_rise.x, _rise.y, Next01());
        float fallTime = (rise + Mathf.Sqrt(rise * rise + 2f * gravity * Mathf.Max(_altitude, 0.05f))) / gravity;

        ParticleSystem.EmitParams e = new ParticleSystem.EmitParams();
        e.position = _pos;
        e.velocity = new Vector3(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed * 0.5f + rise, 0f);
        e.startLifetime = fallTime;
        e.startColor = _bLifeInfo ? new Color(fallTime, 0f, 0f, 1f) : _info;
        _ps.Emit(e, 1);
    }
}
