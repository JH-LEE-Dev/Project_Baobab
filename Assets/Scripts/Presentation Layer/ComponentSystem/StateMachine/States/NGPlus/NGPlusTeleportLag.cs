using UnityEngine;

/// <summary>
/// 텔레포트한 캐릭터를 따라다니던 것(부메랑+, 드론)이 뒤처진 만큼. 평소에는 0이라 아무 영향이 없고,
/// 텔레포트하면 옮겨진 만큼 뒤처졌다가 부드럽게 0으로 줄어 있던 자리에서 날아온 것처럼 따라붙는다.
/// </summary>
public struct NGPlusTeleportLag
{
    // 이보다 가까우면 따라잡은 것으로 본다.
    private const float CaughtUpDistance = 0.15f;

    // 따라다니는 캐릭터와 그 텔레포트 상태(처음 텔레포트할 때 생긴다). 이동량은 상태가 들고 있어 캐릭터와 함께 사라진다.
    private Character character;
    private NGPlusTeleportState teleport;
    private Vector2 velocity;
    private Vector2 seenTeleport;
    private float holdTimer;

    /// <summary>캐릭터 쪽 기준 위치에 더할 값.</summary>
    public Vector2 Value { get; private set; }

    /// <summary>뒤처진 거리가 줄어드는 속도 = 따라오며 날아가는 속도.</summary>
    public Vector2 Velocity => velocity;

    /// <summary>지난번 이후 텔레포트로 옮겨진 이동량(TryBegin으로 반영하기 전까지).</summary>
    public Vector2 PendingDelta => GetTeleportedTotal() - seenTeleport;

    /// <summary>아직 캐릭터에게 날아오는 중인지.</summary>
    public bool IsCatchingUp => Value.sqrMagnitude > CaughtUpDistance * CaughtUpDistance;

    /// <summary>따라다닐 대상(캐릭터나 그 자식)을 정하고 처음 상태로 돌린다. 캐릭터가 꺼져 있을 때 불려도 된다.</summary>
    public void Reset(Transform _followTarget)
    {
        character = (null != _followTarget) ? _followTarget.GetComponentInParent<Character>(true) : null;
        teleport = null;
        Clear();
    }

    /// <summary>날아오던 것을 그만두고, 지금까지의 텔레포트는 본 것으로 친다.</summary>
    public void Clear()
    {
        Value = Vector2.zero;
        velocity = Vector2.zero;
        holdTimer = 0f;
        seenTeleport = GetTeleportedTotal();
    }

    private Vector2 GetTeleportedTotal()
    {
        if (null == teleport)
        {
            if (null == character || null == character.stateMachine) return Vector2.zero;
            teleport = character.stateMachine.GetState<NGPlusTeleportState>();
            if (null == teleport) return Vector2.zero;
        }
        return teleport.TeleportedTotal;
    }

    /// <summary>지난번 이후 텔레포트로 옮겨진 이동량을 돌려주고 본 것으로 친다. 이동량으로 속도를 재는 쪽이 텔레포트를 빼는 데 쓴다.</summary>
    public Vector2 TakeDelta()
    {
        Vector2 delta = PendingDelta;
        seenTeleport = GetTeleportedTotal();
        return delta;
    }

    /// <summary>지난번 이후 텔레포트했으면 그만큼 뒤처지게 하고 true. _holdTime은 멈춰 있다가 출발할 때만 쓴다(날아오던 중이면 그대로 이어진다).</summary>
    public bool TryBegin(out Vector2 _delta, float _holdTime = 0f)
    {
        _delta = PendingDelta;
        if (_delta == Vector2.zero) return false;

        seenTeleport = GetTeleportedTotal();
        if (false == IsCatchingUp) holdTimer = _holdTime;
        Value -= _delta;
        return true;
    }

    /// <summary>시간이 흐른 만큼 뒤처진 거리를 줄인다.</summary>
    public void Step(float _smoothTime, float _deltaTime)
    {
        if (Value == Vector2.zero || 0f >= _deltaTime) return;

        if (holdTimer > 0f)
        {
            holdTimer -= _deltaTime;
            return;
        }

        Value = Vector2.SmoothDamp(Value, Vector2.zero, ref velocity, _smoothTime, Mathf.Infinity, _deltaTime);
        if (Value.sqrMagnitude < 0.000001f)
        {
            Value = Vector2.zero;
            velocity = Vector2.zero;
        }
    }
}
