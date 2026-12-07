using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 엔딩 숲길의 새 떼 그림자. 1스테이지 던전에 나오는 새 그림자(BirdShadow.prefab, StageEnvironmentData_1)를 그림·정렬·대형 그대로 쓰고,
/// 차가 달리는 방향(우하단)으로 차를 따라 날아가게만 바꿨다.
///   대형: 본편 EnvironmentObjManager.SpawnBirdShadows와 같다 - 무리당 3 또는 5마리, 쐐기(뒤로 0.6, 옆으로 0.5씩).
///   그림: 본편 우하단 비행 그림(rDSprite)을 쓴다.
///   속도: 차 속도에 relativeSpeed만큼 더한 값이라, 화면 뒤쪽(좌상단 밖)에서 들어와 차와 나란히 천천히 앞질러 우하단 밖으로 빠진다.
///         소풍 장면처럼 차가 서 있으면(기준 속도 0) 본편 새 속도 범위(2~4)로 지나간다.
///   간격: 첫 무리는 Begin 뒤 firstDelay, 그 뒤로는 intervalMin~Max마다 한 무리.
/// 게임플레이 로직은 없고 그림만 옮긴다. 본편 BirdShadow 컴포넌트는 매니저가 ManualUpdate를 불러야 움직이므로, 여기서는 꺼 둔 채 그림만 쓴다.
/// </summary>
public class EndingBirdShadows : MonoBehaviour
{
    [SerializeField] private GameObject birdShadowPrefab;
    [Tooltip("본편 BirdShadow.prefab의 우하단 비행 그림(rDSprite).")]
    [SerializeField] private Sprite flightSprite;
    [SerializeField] private Camera viewCamera;

    [Header("무리")]
    [SerializeField] private float firstDelay = 2f;
    [SerializeField] private float intervalMin = 11f;
    [SerializeField] private float intervalMax = 17f;
    [Tooltip("차 속도에 더하는 새 떼 속도(월드/초). 이만큼 차를 천천히 앞지른다.")]
    [SerializeField] private Vector2 relativeSpeed = new Vector2(0.7f, 1.3f);
    [Tooltip("차가 서 있을 때의 새 속도(본편 EnvironmentObjManager.birdMinSpeed~birdMaxSpeed).")]
    [SerializeField] private Vector2 idleSpeed = new Vector2(2f, 4f);
    [Tooltip("진행 방향에 수직으로 비켜 나는 거리(월드). 차 위·아래 어느 쪽으로도 지나간다.")]
    [SerializeField] private float sideOffsetRange = 2.6f;
    [Tooltip("화면 밖 여유(월드). 대형 전체가 화면 밖에서 들어오고 나가게 한다.")]
    [SerializeField] private float viewMargin = 3f;
    [SerializeField] private float maxFlockSeconds = 60f;

    // 본편 BirdShadow의 쐐기 대형 값.
    private const float StepSide = 0.5f;
    private const float StepBack = 0.6f;
    // 본편 isoDirections[3](우하단) - 엔딩 오솔길 진행 방향(EndingForest.RowStep)과 같다.
    private static readonly Vector3 FlightDirection = new Vector3(1f, -0.5f, 0f).normalized;

    private class Flock
    {
        public Transform root;
        public readonly List<SpriteRenderer> birds = new List<SpriteRenderer>(5);
        public Vector3 position;
        public float speedOffset;
        public float age;
    }

    private readonly List<Flock> flocks = new List<Flock>(4);
    private readonly Stack<SpriteRenderer> pool = new Stack<SpriteRenderer>(10);
    private bool bRunning;
    private float nextFlockTime;
    private float referenceSpeed;

    /// <summary>새 떼를 띄우기 시작한다.</summary>
    public void Begin()
    {
        bRunning = true;
        nextFlockTime = Time.time + firstDelay;
    }

    /// <summary>새 떼가 따라갈 차 속도(월드/초). 차가 서 있으면 0.</summary>
    public void SetReferenceSpeed(float _speed)
    {
        referenceSpeed = Mathf.Max(0f, _speed);
    }

    /// <summary>날고 있는 새 떼를 모두 걷는다(장면이 바뀔 때).</summary>
    public void ClearFlocks()
    {
        for (int i = flocks.Count - 1; i >= 0; i--) ReleaseFlock(i);
    }

    private void Update()
    {
        if (null == viewCamera) viewCamera = Camera.main;

        float dt = Time.deltaTime;
        for (int i = flocks.Count - 1; i >= 0; i--)
        {
            Flock flock = flocks[i];
            float speed = referenceSpeed > 0.01f ? referenceSpeed + flock.speedOffset : Mathf.Lerp(idleSpeed.x, idleSpeed.y, flock.speedOffset);
            flock.position += FlightDirection * (speed * dt);
            flock.age += dt;
            flock.root.position = flock.position;

            if (flock.age > maxFlockSeconds || IsPastView(flock.position)) ReleaseFlock(i);
        }

        if (bRunning && Time.time >= nextFlockTime)
        {
            nextFlockTime = Time.time + Random.Range(intervalMin, intervalMax);
            SpawnFlock();
        }
    }

    private void SpawnFlock()
    {
        if (null == viewCamera || null == birdShadowPrefab) return;

        GetView(out Vector3 center, out float halfWidth, out float halfHeight);
        Vector3 perp = new Vector3(-FlightDirection.y, FlightDirection.x, 0f);
        float back = GetExitDistance(halfWidth, halfHeight) + viewMargin;

        Flock flock = new Flock();
        flock.root = new GameObject("BirdFlock").transform;
        flock.root.SetParent(transform, false);
        flock.position = center - FlightDirection * back + perp * Random.Range(-sideOffsetRange, sideOffsetRange);
        flock.root.position = flock.position;
        // 차를 따라갈 때는 상대 속도, 서 있을 때는 본편 속도 범위 안의 비율로 쓴다.
        flock.speedOffset = referenceSpeed > 0.01f ? Random.Range(relativeSpeed.x, relativeSpeed.y) : Random.value;

        // 본편처럼 무조건 홀수(3 또는 5마리)로 쐐기 대형을 만든다.
        int count = Random.Range(1, 3) * 2 + 1;
        for (int j = 0; j < count; j++)
        {
            SpriteRenderer bird = GetBird();
            if (null == bird) break;

            Transform t = bird.transform;
            t.SetParent(flock.root, false);
            float side = (1 == j % 2) ? -1f : 1f;
            int depth = (j + 1) / 2;
            t.localPosition = -FlightDirection * (depth * StepBack) + perp * (side * depth * StepSide);
            t.localRotation = Quaternion.identity;
            bird.sprite = flightSprite;
            bird.enabled = true;
            bird.gameObject.SetActive(true);
            flock.birds.Add(bird);
        }

        flocks.Add(flock);
    }

    private SpriteRenderer GetBird()
    {
        if (pool.Count > 0) return pool.Pop();

        GameObject go = Instantiate(birdShadowPrefab, transform);
        // 본편 BirdShadow는 매니저 없이 움직이지 않으므로 꺼 두고 그림만 쓴다.
        BirdShadow logic = go.GetComponent<BirdShadow>();
        if (null != logic) logic.enabled = false;
        return go.GetComponentInChildren<SpriteRenderer>(true);
    }

    private void ReleaseFlock(int _index)
    {
        Flock flock = flocks[_index];
        for (int i = 0; i < flock.birds.Count; i++)
        {
            SpriteRenderer bird = flock.birds[i];
            if (null == bird) continue;
            bird.gameObject.SetActive(false);
            bird.transform.SetParent(transform, false);
            pool.Push(bird);
        }
        if (null != flock.root) Destroy(flock.root.gameObject);
        flocks.RemoveAt(_index);
    }

    private bool IsPastView(Vector3 _position)
    {
        if (null == viewCamera) return false;

        GetView(out Vector3 center, out float halfWidth, out float halfHeight);
        float ahead = Vector3.Dot(_position - center, FlightDirection);
        return ahead > GetExitDistance(halfWidth, halfHeight) + viewMargin;
    }

    private void GetView(out Vector3 _center, out float _halfWidth, out float _halfHeight)
    {
        _center = viewCamera.transform.position;
        _center.z = 0f;
        _halfHeight = viewCamera.orthographicSize;
        _halfWidth = _halfHeight * viewCamera.aspect;
    }

    // 화면 가운데에서 진행 방향으로 화면 가장자리까지의 거리.
    private static float GetExitDistance(float _halfWidth, float _halfHeight)
    {
        float tx = Mathf.Abs(FlightDirection.x) > 0.0001f ? _halfWidth / Mathf.Abs(FlightDirection.x) : float.MaxValue;
        float ty = Mathf.Abs(FlightDirection.y) > 0.0001f ? _halfHeight / Mathf.Abs(FlightDirection.y) : float.MaxValue;
        return Mathf.Min(tx, ty);
    }
}
