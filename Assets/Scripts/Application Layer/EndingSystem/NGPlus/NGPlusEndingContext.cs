/// <summary>
/// 마을(새 게임+ 엔딩 출발) → 엔딩 씬으로 넘겨주는 값. 마을에서 떠날 때 채우고, 엔딩 씬이 내려갈 때 비운다(EndingDirector.NGPlusRun).
/// </summary>
public static class NGPlusEndingContext
{
    public static NGPlusEndingSet Set { get; private set; }

    public static void Begin(NGPlusEndingSet _set)
    {
        Set = _set;
    }

    public static void Clear()
    {
        Set = null;
    }

    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Clear();
}
