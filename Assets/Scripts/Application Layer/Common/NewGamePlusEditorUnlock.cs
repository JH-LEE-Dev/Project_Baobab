#if UNITY_EDITOR
/// <summary>
/// 에디터 전용 새 게임+ 해금 토글입니다(빌드에서는 코드째 빠집니다).
/// 에디터에서는 이 PC의 해금 기록(표식 파일·엔딩 본 세이브)과 상관없이 새 게임+ 버튼이 숨어 있고,
/// Tools/새 게임+/에디터에서 해금 을 켰을 때만 메인 메뉴에 풀린 채로 보입니다(SaveManager.IsNewGamePlusUnlocked).
/// 토글 값은 EditorPrefs에 남아 에디터를 다시 켜도 유지됩니다.
/// 토글이 꺼져 있어도 이번 플레이에서 엔딩을 보면 실제 게임처럼 메인 메뉴에서 해금 연출과 함께 풀립니다.
/// </summary>
public static class NewGamePlusEditorUnlock
{
    private const string PREF_KEY = "HiddenStageGames.LumberBoy.NewGamePlusEditorUnlock";

    public static bool IsOn
    {
        get => UnityEditor.EditorPrefs.GetBool(PREF_KEY, false);
        set => UnityEditor.EditorPrefs.SetBool(PREF_KEY, value);
    }

    // 이번 플레이에서 엔딩을 봤는지(SaveManager.MarkEndingSeen). 저장하지 않고 플레이를 새로 시작하면 꺼진다.
    public static bool bEndingSeenThisPlay;

    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForPlay() => bEndingSeenThisPlay = false;
}
#endif
