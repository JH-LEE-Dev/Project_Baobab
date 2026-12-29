using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// [새 게임+ 전용] 도끼군무에 맞은 나무와 블랙홀 아래에서 떨리는 나무를 띄우고 휘고 튕기게 보인다. 튀어 오름(중력), 휨(용수철), 튕김만 계산하고, 그리는 동안에만 그림을 옮긴다.
///
/// 원리는 본편 지진의 QuakeObjectRide와 같다. 화면을 그리기 직전(beginContextRendering)에 나무의 Visual을 정수 픽셀만큼 올리고
/// 밑동(Visual 원점) 기준으로 기울이고 눌렀다가, 다 그린 직후(endContextRendering)에 원래 값으로 되돌린다. 게임 코드는 늘 원래 자리만 본다.
/// 그림자(Shadow)는 Visual 밖에 있어 땅에 남는다.
///
/// [셰이더에 옮긴 높이를 알린다] 나무 셰이더(TreeWindSway.hlsl)는 피봇 자리로 바람 위상을 정한다. 옮긴 픽셀을 z에 (픽셀 × 16) / 4096으로 담고
/// 전역값 _QuakeShakeD.x를 그리는 동안만 켜면 셰이더가 원래 자리를 되찾는다. 새 게임+에서는 지진이 돌지 않아 이 값을 같이 쓰는 곳이 없다.
/// 회전과 눌림은 Visual 원점(모든 렌더러의 피봇)을 중심으로 하므로 피봇이 옮겨지지 않아 따로 알릴 것이 없다.
/// </summary>
public sealed class NGPlusTreeRide
{
    private const float PixelsPerUnit = 32f;
    private const float Gravity = 1050f;       // px/초²
    private const float LeanStiffness = 190f;  // 휨 복원
    private const float LeanDamping = 9f;      // 휨 감쇠
    private const float LeanMaxStep = 1f / 30f; // 휨을 한 번에 계산하는 가장 긴 시간(초)
    private const float LeanSlope = 50f;       // 휨 값 LeanSlope당 높이 1에 가로 1만큼 기운다
    private const float BounceSpeed = 70f;     // 이보다 빠르게 떨어지면 한 번 더 작게 튄다(px/초)
    private const float BounceRatio = 0.3f;
    private const float SquashSpeed = 90f;     // 이보다 빠르게 땅에 닿으면 눌린다(px/초)
    private const float SquashTime = 0.16f;
    private const float SquashAmount = 0.2f;
    private const float JoltTime = 0.4f;       // 튕김: 밀렸다가 떨며 돌아오는 시간
    private const float JoltDecay = 11f;
    private const float JoltRate = 38f;
    private const float RideZStep = 1f / 4096f; // TreeWindSway.hlsl QUAKE_RIDE_Z_STEP과 같다
    private const int RideCodeBase = 16;        // TreeWindSway.hlsl QUAKE_RIDE_CODE_BASE와 같다
    private const int Capacity = 512;

    private struct Rider
    {
        public TreeObj tree;
        public int reuse;
        public Transform visual;
        public float height;    // 떠 있는 높이(px)
        public float speed;     // 오르내리는 속도(px/초, 위가 +)
        public float lean;      // 휨(오른쪽이 +)
        public float leanSpeed;
        public float squash;    // 눌림이 남은 시간(초)
        public Vector2 jolt;    // 튕김으로 밀리는 거리(px)
        public float joltLeft;  // 튕김이 남은 시간(초)
    }

    private static readonly int RideGlobalId = Shader.PropertyToID("_QuakeShakeD");
    private static readonly Vector4 RideOn = new Vector4(1f, 0f, 0f, 0f);

    //내부 의존성
    private readonly List<Rider> riders = new List<Rider>(Capacity);
    private readonly Dictionary<TreeObj, int> indices = new Dictionary<TreeObj, int>(Capacity);
    // 지금 옮겨 둔 트랜스폼과 옮기기 전 값(되돌릴 때 그대로 쓴다)
    private readonly List<Transform> shifted = new List<Transform>(Capacity);
    private readonly List<Vector3> savedPosition = new List<Vector3>(Capacity);
    private readonly List<Quaternion> savedRotation = new List<Quaternion>(Capacity);
    private readonly List<Vector3> savedScale = new List<Vector3>(Capacity);

    //상태 변수
    private bool bSubscribed;
    private bool bApplied;

    // 지금 나무를 옮기는 것들. 도끼군무와 블랙홀이 같은 나무를 함께 들 수 있어, 옮긴 차례의 거꾸로 되돌린다(차례가 같으면 옮긴 자리가 원래 자리로 남는다).
    private static readonly List<NGPlusTreeRide> riding = new List<NGPlusTreeRide>(2);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        riding.Clear();
        RenderPipelineManager.beginContextRendering -= OnBeginRendering;
        RenderPipelineManager.endContextRendering -= OnEndRendering;
    }

    public int Count => riders.Count;

    /// <summary>위로 _speed(px/초)만큼 튀어 오르게 한다. 이미 더 빠르게 오르는 중이면 그대로 둔다.</summary>
    public void Hop(TreeObj _tree, float _speed)
    {
        int index = Find(_tree);
        if (0 > index) return;
        Rider rider = riders[index];
        rider.speed = Mathf.Max(rider.speed, _speed);
        riders[index] = rider;
    }

    /// <summary>오르내리는 속도를 _speed(px/초, 음수면 내리찍기)로 정한다.</summary>
    public void SetSpeed(TreeObj _tree, float _speed)
    {
        int index = Find(_tree);
        if (0 > index) return;
        Rider rider = riders[index];
        rider.speed = _speed;
        riders[index] = rider;
    }

    /// <summary>_height(px) 위에 떠 있게 붙든다. 매 프레임 불러야 유지된다.</summary>
    public void Hold(TreeObj _tree, float _height)
    {
        int index = Find(_tree);
        if (0 > index) return;
        Rider rider = riders[index];
        rider.height = Mathf.Max(rider.height, _height);
        rider.speed = Mathf.Max(0f, rider.speed) * 0.8f;
        rider.squash = 0f;
        riders[index] = rider;
    }

    /// <summary>떠 있는 높이에 _pixels를 더한다(떠 있는 나무가 베일 때 조금 더 들린다).</summary>
    public void Raise(TreeObj _tree, float _pixels)
    {
        int index = Find(_tree);
        if (0 > index) return;
        Rider rider = riders[index];
        rider.height += _pixels;
        riders[index] = rider;
    }

    /// <summary>_pixels(px)만큼 밀렸다가 떨며 제자리로 돌아오게 한다. 부를 때마다 처음부터 다시 튕긴다.</summary>
    public void Jolt(TreeObj _tree, Vector2 _pixels)
    {
        int index = Find(_tree);
        if (0 > index) return;
        Rider rider = riders[index];
        rider.jolt = _pixels;
        rider.joltLeft = JoltTime;
        riders[index] = rider;
    }

    /// <summary>휘는 속도를 더한다.</summary>
    public void Push(TreeObj _tree, float _leanSpeed)
    {
        int index = Find(_tree);
        if (0 > index) return;
        Rider rider = riders[index];
        rider.leanSpeed += _leanSpeed;
        riders[index] = rider;
    }

    /// <summary>휘는 속도를 _leanSpeed로 정한다.</summary>
    public void SetPush(TreeObj _tree, float _leanSpeed)
    {
        int index = Find(_tree);
        if (0 > index) return;
        Rider rider = riders[index];
        rider.leanSpeed = _leanSpeed;
        riders[index] = rider;
    }

    /// <summary>지금 그림이 떠 있는 높이(px).</summary>
    public float HeightOf(TreeObj _tree) => null != _tree && indices.TryGetValue(_tree, out int index) && _tree.ReuseCount == riders[index].reuse ? riders[index].height : 0f;

    /// <summary>지금 그림이 높이 _up(px)에서 옆으로 밀린 거리(px, 오른쪽이 +).</summary>
    public float ShiftOf(TreeObj _tree, float _up) => null != _tree && indices.TryGetValue(_tree, out int index) && _tree.ReuseCount == riders[index].reuse ? riders[index].lean / LeanSlope * _up : 0f;

    /// <summary>이 나무의 그림이 지금 원래 자리보다 위에 그려지는 높이(px). 도끼군무와 블랙홀이 함께 들고 있으면 더한 값이다.</summary>
    public static int LiftOf(TreeObj _tree)
    {
        int pixels = 0;
        if (null == _tree) return pixels;

        for (int i = 0; i < riding.Count; i++)
        {
            NGPlusTreeRide ride = riding[i];
            if (true == ride.indices.TryGetValue(_tree, out int index) && true == IsPresent(ride.riders[index])) pixels += Mathf.RoundToInt(ride.riders[index].height + JoltOf(ride.riders[index]).y);
        }
        return pixels;
    }

    /// <summary>_dt만큼 튀어 오름과 휨을 진행한다. 제자리로 돌아왔거나 사라진 나무는 뺀다.</summary>
    public void Tick(float _dt)
    {
        // 그리던 중 예외로 되돌리지 못했으면 게임 코드가 돌기 전에 되돌린다
        RestoreAll();

        // 화면이 잠깐 멈춰 한 프레임이 길어지면 휨 계산이 발산해 나무가 크게 눕는다. 긴 프레임은 나눠서 계산한다(짧은 프레임은 한 번 그대로)
        int leanSteps = Mathf.Max(1, Mathf.CeilToInt(_dt / LeanMaxStep));
        float leanStep = _dt / leanSteps;

        for (int i = riders.Count - 1; 0 <= i; i--)
        {
            Rider rider = riders[i];
            if (false == IsPresent(rider)) { RemoveAt(i); continue; }

            if (0f != rider.speed || 0f < rider.height)
            {
                rider.speed -= Gravity * _dt;
                rider.height += rider.speed * _dt;
                if (0f >= rider.height)
                {
                    rider.height = 0f;
                    if (-SquashSpeed > rider.speed) rider.squash = SquashTime;
                    rider.speed = rider.speed < -BounceSpeed ? -rider.speed * BounceRatio : 0f;
                }
            }
            if (0f < rider.joltLeft) rider.joltLeft = Mathf.Max(0f, rider.joltLeft - _dt);
            if (0f < rider.squash) rider.squash = Mathf.Max(0f, rider.squash - _dt);
            if (0f != rider.leanSpeed || 0f != rider.lean)
            {
                for (int k = 0; k < leanSteps; k++)
                {
                    rider.leanSpeed += (-rider.lean * LeanStiffness - rider.leanSpeed * LeanDamping) * leanStep;
                    rider.lean += rider.leanSpeed * leanStep;
                }
                if (1f > Mathf.Abs(rider.leanSpeed) && 0.1f > Mathf.Abs(rider.lean)) rider.leanSpeed = rider.lean = 0f;
            }

            if (0f == rider.height && 0f == rider.speed && 0f == rider.lean && 0f == rider.leanSpeed && 0f == rider.squash && 0f == rider.joltLeft) { RemoveAt(i); continue; }
            riders[i] = rider;
        }
    }

    /// <summary>옮겨 둔 것을 되돌리고 모두 잊는다. 전역값은 조건 없이 끈다.</summary>
    public void Clear()
    {
        RestoreAll();
        Subscribe(false);
        riders.Clear();
        indices.Clear();
        Shader.SetGlobalVector(RideGlobalId, Vector4.zero);
    }

    // // 내부

    // 나무의 자리 번호. 없으면 더한다. 맞힐 수 없는 모습이거나 자리가 없으면 -1.
    private int Find(TreeObj _tree)
    {
        if (null == _tree) return -1;
        if (indices.TryGetValue(_tree, out int index))
        {
            if (_tree.ReuseCount == riders[index].reuse) return index;
            RemoveAt(index);
        }

        if (Capacity <= riders.Count || true == _tree.IsPooled || false == _tree.gameObject.activeInHierarchy) return -1;
        TreeVisualComponent visualComponent = _tree.treeVisualComponent;
        if (null == visualComponent || null == visualComponent.baseVisualObj) return -1;
        Transform visual = visualComponent.baseVisualObj.transform.parent;
        if (null == visual || visual == _tree.transform) return -1;

        indices.Add(_tree, riders.Count);
        riders.Add(new Rider { tree = _tree, reuse = _tree.ReuseCount, visual = visual });
        Subscribe(true);
        return riders.Count - 1;
    }

    private void RemoveAt(int _index)
    {
        indices.Remove(riders[_index].tree);
        int last = riders.Count - 1;
        if (_index != last)
        {
            riders[_index] = riders[last];
            indices[riders[_index].tree] = _index;
        }
        riders.RemoveAt(last);
    }

    private static bool IsPresent(in Rider _rider)
    {
        return null != _rider.tree && null != _rider.visual && _rider.reuse == _rider.tree.ReuseCount && false == _rider.tree.IsPooled && true == _rider.tree.gameObject.activeInHierarchy;
    }

    // 튕김으로 지금 밀려 있는 거리(px)
    private static Vector2 JoltOf(in Rider _rider)
    {
        if (0f >= _rider.joltLeft) return Vector2.zero;

        float t = JoltTime - _rider.joltLeft;
        return _rider.jolt * (Mathf.Exp(-t * JoltDecay) * Mathf.Cos(t * JoltRate));
    }

    // 구독·해제는 할당이 생기므로, 처음 옮길 나무가 생길 때 구독해 던전이 정리될 때(Clear)까지 둔다. 옮길 나무가 없으면 바로 돌아간다.
    private void Subscribe(bool _bOn)
    {
        if (_bOn == bSubscribed) return;
        bSubscribed = _bOn;
        if (true == _bOn)
        {
            riding.Add(this);
            if (1 != riding.Count) return;
            RenderPipelineManager.beginContextRendering += OnBeginRendering;
            RenderPipelineManager.endContextRendering += OnEndRendering;
        }
        else
        {
            riding.Remove(this);
            if (0 != riding.Count) return;
            RenderPipelineManager.beginContextRendering -= OnBeginRendering;
            RenderPipelineManager.endContextRendering -= OnEndRendering;
        }
    }

    private static void OnBeginRendering(ScriptableRenderContext _context, List<Camera> _cameras)
    {
        for (int i = 0; i < riding.Count; i++) riding[i].Apply();
    }

    private static void OnEndRendering(ScriptableRenderContext _context, List<Camera> _cameras) => RestoreAll();

    private static void RestoreAll()
    {
        for (int i = riding.Count - 1; 0 <= i; i--) riding[i].Restore();
    }

    private void Apply()
    {
        if (true == bApplied || 0 == riders.Count) return;
        bApplied = true;

        for (int i = 0; i < riders.Count; i++)
        {
            Rider rider = riders[i];
            if (false == IsPresent(rider)) continue;

            Vector2 jolt = JoltOf(rider);
            int side = Mathf.RoundToInt(jolt.x);
            int pixels = Mathf.RoundToInt(rider.height + jolt.y);
            float angle = -Mathf.Atan(rider.lean / LeanSlope) * Mathf.Rad2Deg;
            float squash = 0f < rider.squash ? Mathf.Sin(Mathf.PI * rider.squash / SquashTime) * SquashAmount : 0f;
            if (0 == pixels && 0 == side && 0.05f > Mathf.Abs(angle) && 0.005f > squash) continue;

            Transform visual = rider.visual;
            shifted.Add(visual);
            savedPosition.Add(visual.localPosition);
            savedRotation.Add(visual.localRotation);
            savedScale.Add(visual.localScale);

            Vector3 position = visual.position;
            position.x += side / PixelsPerUnit;
            position.y += pixels / PixelsPerUnit;
            position.z += pixels * RideCodeBase * RideZStep;
            visual.position = position;
            visual.localRotation = savedRotation[savedRotation.Count - 1] * Quaternion.Euler(0f, 0f, angle);
            if (0f < squash)
            {
                Vector3 scale = savedScale[savedScale.Count - 1];
                visual.localScale = new Vector3(scale.x * (1f + squash), scale.y * (1f - squash), scale.z);
            }
        }

        if (0 < shifted.Count) Shader.SetGlobalVector(RideGlobalId, RideOn);
    }

    private void Restore()
    {
        if (false == bApplied) return;
        bApplied = false;
        if (0 == shifted.Count) return;

        for (int i = shifted.Count - 1; 0 <= i; i--)
        {
            if (null == shifted[i]) continue;
            shifted[i].localPosition = savedPosition[i];
            shifted[i].localRotation = savedRotation[i];
            shifted[i].localScale = savedScale[i];
        }
        shifted.Clear();
        savedPosition.Clear();
        savedRotation.Clear();
        savedScale.Clear();
        Shader.SetGlobalVector(RideGlobalId, Vector4.zero);
    }
}
