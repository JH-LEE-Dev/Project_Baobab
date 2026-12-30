using UnityEngine;

/// <summary>
/// 새 게임+ 드론이 새 나무를 물어도 직전 발사의 남은 공격 간격을 지키게 한다. 본편 드론은 새 나무를 물면 첫 발을 곧바로
/// 예약하는데, 새 게임+는 기본 공격 간격이 길어 그대로 두면 쿨타임을 건너뛰고 쏘는 것이 눈에 띈다.
/// 간격이 이미 다 지났거나 아직 쏜 적이 없으면 본편과 똑같이 곧바로 예약한다.
/// </summary>
public struct NGPlusDroneShotCooldown
{
    private bool bFired;
    private float elapsed; // 마지막으로 실제 발사한 스윙이 시작된 뒤 지난 시간(초). 공격 간격은 스윙 시작끼리 잰다.

    /// <summary>소환될 때 부른다.</summary>
    public void Reset()
    {
        bFired = false;
        elapsed = 0f;
    }

    /// <summary>드론 Update 앞쪽에서 매 프레임 부른다. 공격을 쉬는 동안에도 간격은 계속 지나간다.</summary>
    public void Tick(float _deltaTime)
    {
        if (bFired) elapsed += _deltaTime;
    }

    /// <summary>실제로 발사한 순간 부른다(헛스윙은 부르지 않는다). _swingElapsed는 그 스윙이 시작된 뒤 지난 시간.</summary>
    public void OnFired(float _swingElapsed)
    {
        bFired = true;
        elapsed = _swingElapsed;
    }

    /// <summary>새 나무를 물 때 채워 둘 공격 타이머 값이 직전 발사 뒤 실제로 지난 시간을 넘지 않게 한다.</summary>
    public float LimitFirstShotTick(float _tick)
    {
        return bFired ? Mathf.Min(_tick, elapsed) : _tick;
    }
}
