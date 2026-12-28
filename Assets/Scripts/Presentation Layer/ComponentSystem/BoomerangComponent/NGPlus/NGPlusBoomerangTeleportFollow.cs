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
    /// 다 따라잡기 전에는 작아지기 시작하는 시각(_vanishStartTime)에서 기다려, 캐릭터와 떨어진 곳에서 사라지지 않는다.
    /// 이미 작아지는 중에 텔레포트했으면 기다리지 않고 날아오면서 마저 작아진다(작은 채로 멈춰 있지 않게).
    /// </summary>
    public float Step(float _orbitTimer, float _vanishStartTime, float _deltaTime)
    {
        lag.TryBegin(out _);
        lag.Step(NGPlusTuning.BoomerangOrbitCatchUpTime, _deltaTime);
        if (false == lag.IsCatchingUp) return _orbitTimer;

        // 여유 0.001초는 기다리는 동안 생기는 float 오차를 작아지는 중으로 잘못 보지 않기 위한 것이다.
        if (_orbitTimer - _deltaTime > _vanishStartTime + 0.001f) return _orbitTimer;

        return Mathf.Min(_orbitTimer, _vanishStartTime);
    }

    /// <summary>궤도 위치에 놓은 바로 뒤에 부른다.</summary>
    public void Apply(Transform _boomerang)
    {
        if (lag.Value == Vector2.zero) return;

        _boomerang.position += (Vector3)lag.Value;
    }
}
