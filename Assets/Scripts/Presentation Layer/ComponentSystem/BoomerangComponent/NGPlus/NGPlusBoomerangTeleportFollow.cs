using UnityEngine;

/// <summary>
/// 텔레포트한 캐릭터를 부메랑+가 있던 자리에서 날아와 다시 돌게 한다. 궤도 계산은 그대로 두고 뒤처진 거리만 더한다.
/// Boomerang의 부메랑+ 궤도 단계에서만 쓴다(일반 모드는 부르지 않는다).
/// </summary>
public struct NGPlusBoomerangTeleportFollow
{
    private NGPlusTeleportLag lag;

    /// <summary>궤도를 돌기 시작할 때 부른다.</summary>
    public void Reset(Transform _center)
    {
        lag.Reset(_center);
    }

    /// <summary>
    /// 궤도 시간을 _deltaTime만큼 늘린 바로 뒤에 부르고, 쓸 궤도 시간을 돌려받는다.
    /// 다 따라잡기 전에는 회수가 시작되는 시각(_catchStartTime)에서 기다려, 캐릭터와 떨어진 곳에서 사라지지 않는다.
    /// </summary>
    public float Step(float _orbitTimer, float _catchStartTime, float _deltaTime)
    {
        lag.TryBegin(out _);
        lag.Step(NGPlusTuning.BoomerangOrbitCatchUpTime, _deltaTime);
        if (false == lag.IsCatchingUp) return _orbitTimer;

        return Mathf.Min(_orbitTimer, Mathf.Max(_orbitTimer - _deltaTime, _catchStartTime));
    }

    /// <summary>궤도 위치에 놓은 바로 뒤에 부른다.</summary>
    public void Apply(Transform _boomerang)
    {
        if (lag.Value == Vector2.zero) return;

        _boomerang.position += (Vector3)lag.Value;
    }
}
