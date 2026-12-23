using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools/새 게임+/에디터에서 해금 - 에디터에서 숨어 있는 새 게임+ 버튼을 켜고 끄는 토글입니다(NewGamePlusEditorUnlock).
/// 켜면 메인 메뉴에 새 게임+ 버튼이 풀린 채로 보여 평소처럼 눌러 들어갈 수 있습니다. 빌드 동작과는 무관합니다.
/// 플레이 중에 바꾸면 떠 있는 메인 메뉴 버튼에 바로 반영합니다.
/// </summary>
public static class NewGamePlusEditorUnlockMenu
{
    private const string MENU = "Tools/새 게임+/에디터에서 해금";

    [MenuItem(MENU, false, 0)]
    private static void Toggle()
    {
        bool _on = false == NewGamePlusEditorUnlock.IsOn;
        NewGamePlusEditorUnlock.IsOn = _on;
        Menu.SetChecked(MENU, _on);

        string _note = true == BuildInfo.IsNewGamePlusAvailable ? "" : " (지금 디파인으로는 새 게임+가 없는 빌드라 버튼이 숨어 있습니다)";
        Debug.Log($"[NewGamePlus] 에디터 새 게임+ 해금: {(_on ? "켜짐" : "꺼짐")}{_note}");

        if (true == EditorApplication.isPlaying)
        {
            UI_MainMenu _mainMenu = Object.FindAnyObjectByType<UI_MainMenu>();
            if (null != _mainMenu) _mainMenu.UpdateLoadGameButtonState();
        }
    }

    [MenuItem(MENU, true)]
    private static bool ToggleValidate()
    {
        Menu.SetChecked(MENU, NewGamePlusEditorUnlock.IsOn);
        return true;
    }
}
