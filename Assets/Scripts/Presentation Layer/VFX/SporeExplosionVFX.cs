using UnityEngine;
using UnityEngine.Pool;

/// <summary>
/// SporeExplosion 스프라이트 시트를 프레임 단위로 재생하는 1회성 VFX 오브젝트.
/// 프리팹(TreeStarMarkGroundAnimator와 동일한 패턴)으로 존재하며, InDungeonVFXManager가
/// ObjectPool로 관리한다. 프레임은 인스펙터에서 직접 연결한다 (Resources.LoadAll 사용 안 함).
/// 연막 바로 뒤에 같은 프레임 실루엣을 조금 아래로 내린 디더링 그림자(SporePuffShadow 셰이더)를 함께 그려 입체감을 준다.
/// 그림자는 난수를 쓰지 않는다(재생마다 뽑는 난수 개수는 그대로다).
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
public class SporeExplosionVFX : MonoBehaviour
{
    [SerializeField] private Sprite[] frames;
    [SerializeField, Tooltip("디더링 그림자 재질(SporePuffShadow 셰이더). 비우면 그림자를 그리지 않는다.")]
    private Material shadowMaterial;
    [SerializeField, Tooltip("그림자가 연막보다 내려가는 거리(픽셀)")]
    private float shadowDropPixels = 4f;

    private const float FrameRate = 24f;
    private const int SortingPrecision = 100;
    private const float MinStartScale = 0.5f;
    private const float MaxStartScale = 0.8f;
    private const float MinDriftPixels = 3f;
    private const float MaxDriftPixels = 4f;

    // 새로 생성되는 GameObject는 기본적으로 "Default" 정렬 레이어를 쓰는데, 이 프로젝트는
    // Default를 정렬 레이어 목록 맨 뒤(가장 안쪽)에만 두고 있어 다른 오브젝트에 전부 가려진다.
    // 나무 본체와 동일한 레이어를 써야 화면에 정상적으로 보인다.
    private const string SortingLayerName = "Objects";

    private SpriteRenderer spriteRenderer;
    // 연막 뒤 디더링 그림자(같은 프레임을 그대로 따라간다)
    private SpriteRenderer shadowRenderer;
    private Transform shadowTransform;
    private IObjectPool<SporeExplosionVFX> pool;
    private float frameTimer;
    private float elapsedTime;
    private float animationDuration;
    private int currentFrame;
    private Vector3 startPosition;
    private Vector3 endPosition;

    private void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();

        if (null != shadowMaterial)
        {
            GameObject shadow = new GameObject("Shadow");
            shadowTransform = shadow.transform;
            shadowTransform.SetParent(transform, false);
            shadowRenderer = shadow.AddComponent<SpriteRenderer>();
            shadowRenderer.sharedMaterial = shadowMaterial;
        }
    }

    public void SetPool(IObjectPool<SporeExplosionVFX> _pool)
    {
        pool = _pool;
    }

    public void Play(int _sortingOrderOffset, Vector2 _outwardDirection)
    {
        if (frames == null || frames.Length == 0)
        {
            ReturnToPool();
            return;
        }

        currentFrame = 0;
        frameTimer = 0f;
        elapsedTime = 0f;
        animationDuration = frames.Length / FrameRate;

        float randomScale = Random.Range(MinStartScale, MaxStartScale);
        transform.localScale = Vector3.one * randomScale;
        transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));

        Vector2 driftDirection = _outwardDirection.sqrMagnitude > 0f
            ? _outwardDirection.normalized
            : Random.insideUnitCircle.normalized;
        float pixelsPerUnit = Mathf.Max(1f, frames[0].pixelsPerUnit);
        float driftDistance = Random.Range(MinDriftPixels, MaxDriftPixels) / pixelsPerUnit;
        startPosition = transform.position;
        endPosition = startPosition + (Vector3)(driftDirection * driftDistance);

        spriteRenderer.sprite = frames[0];
        spriteRenderer.sortingLayerName = SortingLayerName;

        // CustomSortable과 동일한 공식으로 1회성 정렬 순서를 계산한다 (매 프레임 갱신할 필요는 없음).
        spriteRenderer.sortingOrder = -Mathf.RoundToInt(transform.position.y * SortingPrecision) + _sortingOrderOffset;

        if (null != shadowRenderer)
        {
            shadowRenderer.sprite = frames[0];
            shadowRenderer.sortingLayerName = SortingLayerName;
            shadowRenderer.sortingOrder = spriteRenderer.sortingOrder - 1;
            PlaceShadow();
        }
    }

    // 그림자는 연막이 돌아가 있어도 화면 아래쪽으로 내려간다(월드 기준).
    private void PlaceShadow()
    {
        float pixelsPerUnit = null != spriteRenderer.sprite ? Mathf.Max(1f, spriteRenderer.sprite.pixelsPerUnit) : 32f;
        shadowTransform.position = transform.position + new Vector3(0f, -shadowDropPixels / pixelsPerUnit, 0f);
    }

    private void Update()
    {
        if (frames == null || frames.Length == 0) return;

        float deltaTime = Time.deltaTime;
        frameTimer += deltaTime;
        elapsedTime += deltaTime;

        float normalizedTime = animationDuration > 0f
            ? Mathf.Clamp01(elapsedTime / animationDuration)
            : 1f;
        float easedTime = 1f - Mathf.Pow(1f - normalizedTime, 3f);
        transform.position = Vector3.LerpUnclamped(startPosition, endPosition, easedTime);
        if (null != shadowRenderer) PlaceShadow();

        float frameDuration = 1f / FrameRate;

        while (frameTimer >= frameDuration)
        {
            frameTimer -= frameDuration;
            currentFrame++;

            if (currentFrame >= frames.Length)
            {
                ReturnToPool();
                return;
            }

            spriteRenderer.sprite = frames[currentFrame];
            if (null != shadowRenderer) shadowRenderer.sprite = frames[currentFrame];
        }
    }

    private void ReturnToPool()
    {
        pool?.Release(this);
    }
}
