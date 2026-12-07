using UnityEngine;

/// <summary>
/// StarrootForest에서 별자리를 구성하는(별 표식) 나무에 붙어, TreeStarMark 스프라이트 시트를
/// 반복 재생하는 마커 애니메이션. 나무가 별 표식일 때만 활성화된다 (TreeVisualComponent.SetConstellationMarkActive).
/// 프레임은 인스펙터에서 직접 연결한다 (Resources.LoadAll 사용 안 함).
/// 표식이 수백 개라 각자 Update를 받지 않고 TreeStarMarkAnimatorDriver가 한 번의 Update에서 차례로 진행시킨다.
/// 프레임 타이머는 드라이버가 같은 때 켜진 같은 frameRate의 표식들끼리 묶어 한 번만 계산하고, 넘길 프레임 수만 Advance로 준다.
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
public class TreeStarMarkAnimator : MonoBehaviour
{
    [SerializeField] private Sprite[] frames;
    [SerializeField] private float frameRate = 12f;

    private SpriteRenderer spriteRenderer;
    private int currentFrame;

    // 드라이버 목록 안의 위치(-1: 등록 안 됨). 드라이버만 쓴다.
    internal int driverIndex = -1;
    internal bool bDriverPending;
    internal TreeStarMarkAnimatorDriver.Bucket driverBucket;

    // 프레임 번호(currentFrame)는 넘어갔는데 렌더러의 그림은 아직 예전 것인지. 드라이버가 그리기 직전에 카메라 시야 안의 표식만 맞춘다.
    internal bool bSpriteStale;
    // 드라이버가 시야 판정에 쓰는 표식의 월드 위치. 나무는 켜져 있는 동안 자리를 옮기지 않으므로 드라이버 목록에 들어갈 때 한 번만 읽는다.
    internal Vector2 cachedPosition;

    internal float FrameRate => frameRate;

    private void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
    }

    private void OnEnable()
    {
        // 프레임 타이머는 드라이버의 새 묶음이 0에서 시작한다.
        currentFrame = 0;

        if (frames != null && frames.Length > 0 && spriteRenderer != null)
        {
            currentFrame = Random.Range(0, frames.Length);
            spriteRenderer.sprite = frames[currentFrame];
        }

        TreeStarMarkAnimatorDriver.Register(this);
    }

    private void OnDisable()
    {
        TreeStarMarkAnimatorDriver.Unregister(this);
    }

    // 원래 Update 본문의 프레임 넘김. _count는 이번 프레임에 넘길 프레임 수(드라이버가 묶음 타이머로 정한다, 1 이상).
    // 프레임 번호만 넘기고 그림은 바꾸지 않는다. 표식이 수백 개인데 화면에 걸리는 것은 일부라, 그림은 드라이버가 그리기 직전에
    // 카메라 시야 안의 표식만 ApplySprite로 맞춘다(화면에 보이는 그림은 매번 바로 바꿀 때와 같다). 넘겼으면 true.
    internal bool Advance(int _count)
    {
        if (frames == null || frames.Length == 0) return false;

        for (int i = 0; i < _count; i++)
        {
            currentFrame = (currentFrame + 1) % frames.Length; // 별 표식이 유지되는 동안 계속 루프
        }

        return true;
    }

    // 렌더러의 그림을 지금 프레임 번호에 맞춘다(드라이버가 bSpriteStale인 표식에만 부른다).
    internal void ApplySprite()
    {
        spriteRenderer.sprite = frames[currentFrame];
    }
}
