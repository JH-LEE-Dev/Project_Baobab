using UnityEngine;

/// <summary>
/// 새 게임+ 벌목 로봇+ 발사 반동. 본체 그림(Visual)만 쏜 반대쪽으로 6칸 밀었다가 0.3초에 걸쳐 되돌린다.
/// 칸 단위로만 움직이고, 그림자·총구·판정 위치는 그대로다.
/// </summary>
public struct NGPlusDroneRecoil
{
    private const float Duration = 0.3f;
    private const float Pixels = 6f;
    private const float PixelsPerUnit = 32f;

    private bool bBaseKnown;
    private float baseX;   // 반동이 없을 때 본체 그림의 로컬 x
    private bool bActive;
    private float elapsed; // 발사 뒤 지난 시간
    private Vector2 dir;

    /// <summary>지금 본체 그림에 더해 둔 값. 총구 위치를 잴 때는 뺀다.</summary>
    public Vector2 Offset { get; private set; }

    /// <summary>소환될 때 부른다.</summary>
    public void Reset(SpriteRenderer _visual)
    {
        bActive = false;
        Offset = Vector2.zero;
        if (null == _visual) return;

        Transform tr = _visual.transform;
        Vector3 localPos = tr.localPosition;
        if (false == bBaseKnown)
        {
            baseX = localPos.x;
            bBaseKnown = true;
        }
        localPos.x = baseX;
        tr.localPosition = localPos;
    }

    /// <summary>쏜 순간 부른다. _dir = 발사 방향(월드 단위 벡터).</summary>
    public void Fire(Vector2 _dir)
    {
        dir = _dir;
        elapsed = 0f;
        bActive = true;
    }

    /// <summary>드론 Update에서 둥둥 뜨는 높이(y)를 새로 쓴 뒤에 매 프레임 부른다. 반동이 없으면 아무것도 하지 않는다.</summary>
    public void Tick(SpriteRenderer _visual, float _deltaTime)
    {
        if (false == bActive || null == _visual) return;

        elapsed += _deltaTime;
        if (elapsed >= Duration) bActive = false;
        float left = Mathf.Max(1f - elapsed / Duration, 0f);
        float cells = Mathf.Floor(Pixels * left * left + 0.5f);
        Offset = new Vector2(Mathf.Floor(-dir.x * cells + 0.5f), Mathf.Floor(-dir.y * cells + 0.5f)) / PixelsPerUnit;

        Transform tr = _visual.transform;
        Vector3 localPos = tr.localPosition;
        localPos.x = baseX + Offset.x;
        localPos.y += Offset.y;
        tr.localPosition = localPos;
    }
}
