using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 새 게임+ 엔딩에서 메인메뉴로 돌아갈 때 시점이 하늘에서 아래로 내려온다.
/// 본편은 메뉴 패널이 위에서 내려오지만(시점이 올라감), 이번에는 패널을 화면 아래에 두고 시작해 구름이 위로 걷히는 동안 올라오게 한다.
/// 표시는 한 번 쓰면 꺼진다.
/// </summary>
public static class NGPlusMainMenuDescent
{
    private static bool bPending;

    public static void Request() => bPending = true;

    /// <summary>메뉴 패널이 들어오기 직전(UIView_MainMenu.PlayEnterAnimation)에 부른다.</summary>
    public static void Apply(RectTransform _panel, Vector2 _restPosition, float _distance)
    {
        if (false == bPending) return;

        bPending = false;
        if (null != _panel) _panel.anchoredPosition = _restPosition + Vector2.down * _distance;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void Clear() => bPending = false;
}
