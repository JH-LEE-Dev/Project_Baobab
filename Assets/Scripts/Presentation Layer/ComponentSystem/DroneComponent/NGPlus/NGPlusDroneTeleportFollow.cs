using UnityEngine;

/// <summary>
/// 텔레포트한 캐릭터를 드론이 있던 자리에서 날아와 따라붙게 한다. 드론의 평소 따라가기는 캐릭터와 함께 옮겨진 것처럼 그대로 돌리고
/// 그 앞뒤에서 뒤처진 거리만 뺐다가 더한다. 그래서 걷던 흐름과 대형이 끊기지 않고, 텔레포트하지 않으면 아무 일도 하지 않는다.
/// </summary>
public struct NGPlusDroneTeleportFollow
{
    // 드론끼리, 그리고 텔레포트할 때마다 출발 시각이 고르게 흩어지게 하는 간격(황금비).
    private const float StaggerPhaseStep = 0.618034f;
    // 출발이 늦어지는 시간 가운데 대형 안의 앞뒤 순서로 정하는 몫. 나머지는 위의 흩어짐이다.
    private const float StaggerRankShare = 0.75f;
    // 앞뒤 순서를 재는 대형 반지름(본편 드론 대형의 장축과 비슷한 값).
    private const float FormationRadius = 0.8f;
    // 본편의 드론별 완화 시간 차이를 날아올 때는 이만큼만 쓴다. 다 쓰면 뒤 드론이 앞 드론을 뚫고 지나간다.
    private const float SmoothVariationShare = 0.5f;

    private NGPlusTeleportLag lag;
    private float staggerPhase;

    /// <summary>소환될 때 부른다. 드론은 씬 맨 위에 차례로 만들어지므로 순번으로 출발 시각을 고르게 흩는다.</summary>
    public void Reset(Transform _drone, Transform _followTarget)
    {
        lag.Reset(_followTarget);
        staggerPhase = Mathf.Repeat(_drone.GetSiblingIndex() * StaggerPhaseStep, 1f);
    }

    /// <summary>
    /// 평소 따라가기 바로 앞에서 부른다. 텔레포트를 드론의 순간이동 판정에서 빼고, 드론을 뒤처지지 않았을 때의 자리로 잠시 옮긴다.
    /// 던전 시작·승하차처럼 드론도 함께 옮겨야 하는 프레임이면 날아오던 것을 그만둔다.
    /// </summary>
    public void BeforeFollow(Transform _drone, Vector3 _followTargetPos, ref Vector3 _lastFollowTargetPos, bool _bSnapPending, float _snapDistance)
    {
        if (lag.PendingDelta == Vector2.zero && lag.Value == Vector2.zero) return;

        if (lag.TryBegin(out Vector2 delta, GetHoldTime((Vector2)(_drone.position - _lastFollowTargetPos))))
        {
            _lastFollowTargetPos += (Vector3)delta;
            staggerPhase = Mathf.Repeat(staggerPhase + StaggerPhaseStep * StaggerPhaseStep, 1f);
        }

        if (_bSnapPending || (_followTargetPos - _lastFollowTargetPos).sqrMagnitude > _snapDistance * _snapDistance)
        {
            lag.Clear();
            return;
        }

        _drone.position -= (Vector3)lag.Value;
    }

    /// <summary>
    /// 평소 따라가기 바로 뒤에서 부른다. 날아오는 중이면 쏠 나무가 없을 때 바라보는 두 방향(이동 방향, 조준 방향)을 날아가는 쪽으로 바꿔 둔다.
    /// 둘 다 본편이 매 프레임 다시 넣는 값이라 되돌릴 필요가 없다.
    /// </summary>
    public void AfterFollow(Transform _drone, float _smoothMul, float _deltaTime, float _minFaceSpeed, ref Vector2 _moveDir, ref Vector2 _aimDir)
    {
        if (lag.Value == Vector2.zero) return;

        lag.Step(NGPlusTuning.DroneTeleportCatchUpTime * Mathf.Lerp(1f, _smoothMul, SmoothVariationShare), _deltaTime);
        _drone.position += (Vector3)lag.Value;

        Vector2 velocity = lag.Velocity;
        if (velocity == Vector2.zero || velocity.sqrMagnitude < _minFaceSpeed * _minFaceSpeed) return;
        _moveDir = velocity.normalized;
        _aimDir = _moveDir;
    }

    // 날아갈 방향의 앞쪽에 있던 드론부터 차례로 출발시켜 서로 뚫고 지나가지 않게 한다.
    private float GetHoldTime(Vector2 _formationOffset)
    {
        float ahead = Vector2.Dot(_formationOffset, lag.PendingDelta.normalized) / FormationRadius;
        float rank = Mathf.Clamp01(0.5f - ahead * 0.5f);
        return NGPlusTuning.DroneTeleportStaggerMax * Mathf.Lerp(staggerPhase, rank, StaggerRankShare);
    }
}
