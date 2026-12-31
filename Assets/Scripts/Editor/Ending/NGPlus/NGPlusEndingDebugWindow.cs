using UnityEditor;
using UnityEngine;

/// <summary>
/// 새 게임+ 엔딩 디버그 창(Tools/Ending/NG+ Debug Window). 특성 트리에 감사 티켓이 연결되기 전에도 볼 수 있게 플레이 중 마을에서 티켓만 켠다.
/// 티켓은 이번 실행에만 켜지고 세이브에 남지 않는다. 엔딩을 끝까지 보면 세이브에 '엔딩 봄'이 기록된다.
/// </summary>
public class NGPlusEndingDebugWindow : EditorWindow
{
    [MenuItem("Tools/Ending/NG+ Debug Window")]
    public static void Open()
    {
        GetWindow<NGPlusEndingDebugWindow>("NG+ Ending Debug");
    }

    private void OnInspectorUpdate()
    {
        if (EditorApplication.isPlaying) Repaint();
    }

    private void OnGUI()
    {
        if (false == EditorApplication.isPlaying)
        {
            EditorGUILayout.HelpBox("플레이 모드에서 새 게임+로 마을까지 들어간 뒤 사용하세요.", MessageType.Info);
            return;
        }

        TownObjectManager townObjectManager = FindAnyObjectByType<TownObjectManager>();
        TownSystem townSystem = FindAnyObjectByType<TownSystem>();
        bool bReady = NewGamePlusMode.IsActive && null != townObjectManager && null != townSystem;
        EditorGUILayout.LabelField("새 게임+", NewGamePlusMode.IsActive ? "예" : "아니오");
        EditorGUILayout.LabelField("감사 티켓", bReady && NGPlusTownAirplane.Of(townObjectManager).HasTicket ? "켜짐" : "꺼짐");

        using (new EditorGUI.DisabledScope(false == bReady))
        {
            if (GUILayout.Button("감사 티켓 바로 켜기 (이번 실행만)")) townObjectManager.SetAppreciationTicket(true);
            if (GUILayout.Button("감사 티켓 끄기")) townObjectManager.SetAppreciationTicket(false);
            if (GUILayout.Button("특성 창에서 찍고 닫은 것처럼 켜기 (변신 연출)"))
            {
                townObjectManager.SetAppreciationTicket(false);
                townObjectManager.SetTentUIOpen(true);
                townObjectManager.SetAppreciationTicket(true);
                townObjectManager.SetTentUIOpen(false);
            }
            if (GUILayout.Button("엔딩 다시 보기 허용 (이번 실행만)")) townSystem.SetEndingSeen(false);
        }
    }
}
