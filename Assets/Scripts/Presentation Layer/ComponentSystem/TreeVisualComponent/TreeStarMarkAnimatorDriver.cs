using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 켜져 있는 TreeStarMarkAnimator 전부를 한 번의 Update에서 진행시킨다(표식마다 Update를 받는 호출 비용을 없앤다).
/// 각자 Update를 받던 때와 같은 프레임에 같은 값으로 진행되도록 유니티의 Update 등록 규칙을 그대로 따른다.
/// - 유니티는 Update 단계를 시작할 때만 새로 켜진 컴포넌트를 목록에 넣는다. 그래서 Update 단계 전에 켜지면 그 프레임부터,
///   Update 단계 중이나 그 뒤(코루틴, LateUpdate)에 켜지면 다음 프레임부터 Update를 받는다.
/// - 드라이버는 모든 스크립트보다 먼저(실행 순서 최하위) Update를 돌고, 그 시작에서만 대기 목록을 합친다. 따라서 위 규칙과 같다.
/// - 꺼지면 바로 목록에서 빠진다(유니티도 꺼진 컴포넌트의 Update는 부르지 않는다).
/// - 표식끼리는 서로 영향이 없어 도는 순서는 결과와 무관하다. Time.deltaTime은 한 프레임 안에서 같다.
///
/// 표식의 프레임 타이머는 켜질 때 0에서 시작해 매 프레임 같은 deltaTime을 더하고 frameRate로만 넘긴다. 그래서 같은 Update에서
/// 합쳐진 같은 frameRate의 표식들은 타이머가 늘 같은 값이고 넘기는 프레임 수도 같다. 이런 표식들을 한 묶음(Bucket)으로 두고
/// 타이머를 묶음에서 한 번만 같은 식으로 계산한 뒤, 넘길 프레임이 있을 때만 각 표식의 프레임 번호를 넘긴다.
///
/// 그림(SpriteRenderer.sprite)은 그 자리에서 바꾸지 않는다. 표식은 숲 전체에 수백 개인데 화면에 걸리는 것은 일부라, 넘긴 표식에
/// 표시(bSpriteStale)만 해 두고 카메라가 그리기 직전(beginCameraRendering)에 그 카메라 시야 안의 표식만 그림을 맞춘다.
/// 시야 밖 표식의 그림은 화면에 나오지 않고 이 그림을 읽는 다른 코드도 없으므로, 화면에 보이는 결과는 매번 바로 바꿀 때와 같다.
/// 전제: 표식(나무)은 드라이버 목록에 들어 있는 동안 자리를 옮기지 않는다(풀에서 꺼낼 때 놓이고, 치울 때는 꺼진다).
/// 시야 판정에는 ViewMarginUnits만큼 여유를 둔다(표식 그림의 크기와 지진 출렁임 같은 작은 움직임을 덮는다).
/// </summary>
[DefaultExecutionOrder(-32100)]
public sealed class TreeStarMarkAnimatorDriver : MonoBehaviour
{
    /// <summary>같은 Update에서 합쳐진 같은 frameRate의 표식들. 타이머는 각 표식이 따로 셀 때의 frameTimer와 같은 값이다.</summary>
    internal sealed class Bucket
    {
        public float frameTimer;
        public float frameRate;
        public int index = -1;
        public readonly List<TreeStarMarkAnimator> members = new List<TreeStarMarkAnimator>(64);
    }

    private static TreeStarMarkAnimatorDriver instance;
    private static readonly List<Bucket> buckets = new List<Bucket>(16);
    private static readonly Stack<Bucket> freeBuckets = new Stack<Bucket>();
    private static readonly List<TreeStarMarkAnimator> pending = new List<TreeStarMarkAnimator>(256);
    // 이번 Update에서 만든 묶음(합치는 동안만 쓴다).
    private static readonly List<Bucket> mergeBuckets = new List<Bucket>(4);

    // 프레임 번호는 넘어갔는데 그림을 아직 안 맞춘 표식 수. 0이면 그리기 직전 처리가 목록을 훑지 않는다.
    private static int staleCount;
    // 시야 판정 여유(월드 유닛). 표식 그림의 반 크기(1유닛 미만)와 지진 출렁임(몇 픽셀)보다 넉넉히 크게 둔다.
    private const float ViewMarginUnits = 3f;

    internal static void Register(TreeStarMarkAnimator _animator)
    {
        if (0 <= _animator.driverIndex) return;

        EnsureInstance();
        _animator.bDriverPending = true;
        _animator.driverIndex = pending.Count;
        pending.Add(_animator);
    }

    internal static void Unregister(TreeStarMarkAnimator _animator)
    {
        int index = _animator.driverIndex;
        if (0 > index) return;

        Bucket bucket = _animator.driverBucket;
        List<TreeStarMarkAnimator> list = true == _animator.bDriverPending ? pending : bucket.members;
        int last = list.Count - 1;
        TreeStarMarkAnimator moved = list[last];
        list[index] = moved;
        moved.driverIndex = index;
        list.RemoveAt(last);

        if (false == _animator.bDriverPending && 0 == bucket.members.Count) ReleaseBucket(bucket);

        if (true == _animator.bSpriteStale)
        {
            _animator.bSpriteStale = false;
            staleCount--;
        }

        _animator.driverIndex = -1;
        _animator.bDriverPending = false;
        _animator.driverBucket = null;
    }

    private static void ReleaseBucket(Bucket _bucket)
    {
        int last = buckets.Count - 1;
        Bucket moved = buckets[last];
        buckets[_bucket.index] = moved;
        moved.index = _bucket.index;
        buckets.RemoveAt(last);

        _bucket.index = -1;
        freeBuckets.Push(_bucket);
    }

    private static void EnsureInstance()
    {
        if (null != instance) return;

        GameObject go = new GameObject("[TreeStarMarkAnimatorDriver]");
        go.hideFlags = HideFlags.HideInHierarchy;
        DontDestroyOnLoad(go);
        instance = go.AddComponent<TreeStarMarkAnimatorDriver>();

        RenderPipelineManager.beginCameraRendering -= ApplyStaleSpritesInView;
        RenderPipelineManager.beginCameraRendering += ApplyStaleSpritesInView;
    }

    // 카메라가 그리기 직전: 프레임 번호만 넘겨 둔 표식 가운데 이 카메라 시야(여유 포함) 안의 것만 그림을 맞춘다.
    // 기울어지지 않은 직교 카메라가 아니면(에디터 씬 뷰의 원근 카메라 등) 시야를 따지지 않고 전부 맞춘다.
    private static void ApplyStaleSpritesInView(ScriptableRenderContext _context, Camera _camera)
    {
        if (0 >= staleCount || null == _camera) return;

        Transform cameraTransform = _camera.transform;
        bool bWholeWorld = false == _camera.orthographic || cameraTransform.rotation != Quaternion.identity;
        float minX = 0f, maxX = 0f, minY = 0f, maxY = 0f;
        if (false == bWholeWorld)
        {
            Vector3 center = cameraTransform.position;
            float halfHeight = _camera.orthographicSize + ViewMarginUnits;
            float halfWidth = _camera.orthographicSize * _camera.aspect + ViewMarginUnits;
            minX = center.x - halfWidth; maxX = center.x + halfWidth;
            minY = center.y - halfHeight; maxY = center.y + halfHeight;
        }

        for (int b = 0; b < buckets.Count; b++)
        {
            List<TreeStarMarkAnimator> members = buckets[b].members;
            for (int i = 0; i < members.Count; i++)
            {
                TreeStarMarkAnimator animator = members[i];
                if (false == animator.bSpriteStale) continue;

                if (false == bWholeWorld)
                {
                    Vector2 position = animator.cachedPosition;
                    if (position.x < minX || position.x > maxX || position.y < minY || position.y > maxY) continue;
                }

                animator.ApplySprite();
                animator.bSpriteStale = false;
                staleCount--;
            }
        }
    }

    private void Update()
    {
        // Update 단계 시작: 지난 Update 이후 켜진 표식을 합친다. 켜질 때 타이머가 0이 되므로 새 묶음도 0에서 시작한다.
        if (0 < pending.Count)
        {
            for (int i = 0; i < pending.Count; i++)
            {
                TreeStarMarkAnimator animator = pending[i];
                Bucket bucket = FindMergeBucket(animator.FrameRate);
                animator.bDriverPending = false;
                animator.driverBucket = bucket;
                animator.driverIndex = bucket.members.Count;
                // 켜진 뒤 첫 Update 시작이라 나무가 제자리에 놓인 뒤다. 그림은 켜질 때 이미 맞춰져 있다.
                animator.cachedPosition = animator.transform.position;
                bucket.members.Add(animator);
            }
            pending.Clear();
            mergeBuckets.Clear();
        }

        float deltaTime = Time.deltaTime;
        for (int b = 0; b < buckets.Count; b++)
        {
            Bucket bucket = buckets[b];

            // 원래 TreeStarMarkAnimator의 Update 본문과 같은 식의 타이머 계산
            bucket.frameTimer += deltaTime;
            float frameDuration = 1f / Mathf.Max(0.01f, bucket.frameRate);

            int advance = 0;
            while (bucket.frameTimer >= frameDuration)
            {
                bucket.frameTimer -= frameDuration;
                advance++;
            }

            if (0 == advance) continue;

            List<TreeStarMarkAnimator> members = bucket.members;
            for (int i = 0; i < members.Count; i++)
            {
                TreeStarMarkAnimator animator = members[i];
                if (true == animator.Advance(advance) && false == animator.bSpriteStale)
                {
                    animator.bSpriteStale = true;
                    staleCount++;
                }
            }
        }
    }

    private static Bucket FindMergeBucket(float _frameRate)
    {
        for (int i = 0; i < mergeBuckets.Count; i++)
        {
            if (mergeBuckets[i].frameRate == _frameRate) return mergeBuckets[i];
        }

        Bucket bucket = 0 < freeBuckets.Count ? freeBuckets.Pop() : new Bucket();
        bucket.frameTimer = 0f;
        bucket.frameRate = _frameRate;
        bucket.index = buckets.Count;
        buckets.Add(bucket);
        mergeBuckets.Add(bucket);
        return bucket;
    }

    private void OnDestroy()
    {
        if (this != instance) return;

        RenderPipelineManager.beginCameraRendering -= ApplyStaleSpritesInView;
        instance = null;
        ResetLists();
    }

    private static void ResetLists()
    {
        for (int b = 0; b < buckets.Count; b++)
        {
            List<TreeStarMarkAnimator> members = buckets[b].members;
            for (int i = 0; i < members.Count; i++)
            {
                if (null == members[i]) continue;
                ResetAnimator(members[i]);
            }
        }

        for (int i = 0; i < pending.Count; i++)
        {
            if (null == pending[i]) continue;
            ResetAnimator(pending[i]);
        }

        ClearAll();
    }

    private static void ResetAnimator(TreeStarMarkAnimator _animator)
    {
        _animator.driverIndex = -1;
        _animator.bDriverPending = false;
        _animator.driverBucket = null;
        _animator.bSpriteStale = false;
    }

    private static void ClearAll()
    {
        staleCount = 0;
        for (int b = 0; b < buckets.Count; b++)
        {
            buckets[b].members.Clear();
            buckets[b].index = -1;
        }
        buckets.Clear();
        freeBuckets.Clear();
        pending.Clear();
        mergeBuckets.Clear();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        RenderPipelineManager.beginCameraRendering -= ApplyStaleSpritesInView;
        instance = null;
        ClearAll();
    }
}
