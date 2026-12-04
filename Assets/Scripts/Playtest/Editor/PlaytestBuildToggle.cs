using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// 지인 플레이 테스트용 기록(PlaytestRecorder)을 빌드에 넣을지 정하는 스위치입니다.
/// BenchmarkBuildToggle과 같은 방식입니다.
///
/// [무엇을 하는가]
/// BAOBAB_PLAYTEST 디파인 하나를 넣고 뺍니다. 기록 본체는 그 디파인으로 통째로 감싸여 있고,
/// 게임 코드 곳곳의 PlaytestLog.X(...) 호출은 [Conditional]이라 디파인이 없으면 인자 계산까지
/// 컴파일에서 빠집니다. 즉 꺼져 있으면 빌드에 기록 코드·파일 이름 문자열이 존재하지 않습니다.
///
/// [에디터]
/// 켜면 에디터 플레이에서도 기록합니다(폴더는 Playtest_Editor로 갈라 테스터 기록과 섞이지 않음).
/// 끄면 에디터에서도 기록하지 않습니다.
///
/// [스토어 빌드에서는 반드시 꺼야 합니다]
/// 켜진 채 스토어 출력 폴더(&lt;스토어&gt;_&lt;배포&gt;)로 가는 배포 빌드는 실패시킵니다. 플레이 테스트 빌드는
/// Build Profile 창에서 다른 폴더로 만드십시오. 빠져나가더라도 UploadPreflightCheck가 스탬프의
/// DEFINES를 보고 한 번 더 막고, leak_scan.py가 기록 클래스 이름을 찾아 실패시킵니다.
///
/// [걷어내기]
/// Assets/Scripts/Playtest 폴더의 README.md 참고.
/// </summary>
public class PlaytestBuildToggle : IPreprocessBuildWithReport
{
    /// <summary>
    /// 이 문자열은 PlaytestLog.cs·PlaytestRecorder.cs의 #if / [Conditional] 조건,
    /// UploadPreflightCheck·leak_scan.py의 검사 문자열과 반드시 같아야 합니다.
    /// </summary>
    public const string PLAYTEST_DEFINE = "BAOBAB_PLAYTEST";

    private const string MENU_TOGGLE = "Tools/빌드/플레이 테스트 기록 빌드에 포함";

    /// <summary>BenchmarkBuildToggle(-800)과 같은 이유로 정합성 검사(-900) 뒤에 돌립니다.</summary>
    public int callbackOrder => -790;

    public static bool IsEnabled => HasDefine(PLAYTEST_DEFINE);

    [MenuItem(MENU_TOGGLE, false, 82)]
    private static void Toggle()
    {
        bool _next = false == IsEnabled;

        SetDefine(PLAYTEST_DEFINE, _next);

        if (true == _next)
        {
            Debug.LogWarning(
                $"[Playtest] 플레이 테스트 기록을 빌드에 포함하도록 켰습니다 ({PLAYTEST_DEFINE}).\n" +
                "  플레이 테스트 빌드를 만든 뒤 반드시 다시 끄십시오. 스토어에 올릴 빌드에는 들어가면 안 됩니다.\n" +
                "  켜져 있는 동안은 에디터 플레이도 %LOCALAPPDATA%\\<세이브 폴더>\\Playtest_Editor 에 기록합니다.");
        }
        else
        {
            Debug.Log($"[Playtest] 플레이 테스트 기록을 빌드에서 제외했습니다 ({PLAYTEST_DEFINE} 제거).");
        }
    }

    [MenuItem(MENU_TOGGLE, true)]
    private static bool ValidateToggle()
    {
        Menu.SetChecked(MENU_TOGGLE, IsEnabled);
        return true;
    }

    public void OnPreprocessBuild(BuildReport _report)
    {
        if (false == IsEnabled) return;

        bool _isDevelopmentBuild = 0 != (_report.summary.options & BuildOptions.Development);

        if (false == _isDevelopmentBuild && true == IsStoreOutput(_report.summary.outputPath))
        {
            throw new BuildFailedException(
                $"[Playtest] 빌드를 중단했습니다. 플레이 테스트 기록({PLAYTEST_DEFINE})이 켜진 채 스토어 출력 폴더로 배포 빌드를 하려 했습니다.\n" +
                "  스토어 빌드라면 Tools > 빌드 > \"플레이 테스트 기록 빌드에 포함\"을 끄십시오.\n" +
                "  플레이 테스트 빌드라면 Build Profile 창에서 다른 폴더로 빌드하십시오.");
        }

        Debug.LogWarning(
            $"[Playtest] 이 빌드에는 플레이 테스트 기록이 포함됩니다 ({PLAYTEST_DEFINE} 켜짐).\n" +
            "  스토어에 올릴 빌드라면 지금 중단하고 Tools > 빌드 > \"플레이 테스트 기록 빌드에 포함\"을 끄십시오.");
    }

    private static bool IsStoreOutput(string _outputPath)
    {
        if (true == string.IsNullOrEmpty(_outputPath)) return false;

        string _folder = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(_outputPath)));

        foreach (BuildStore _store in System.Enum.GetValues(typeof(BuildStore)))
        {
            foreach (BuildRelease _release in System.Enum.GetValues(typeof(BuildRelease)))
            {
                if (true == string.Equals(_folder, PlatformBuildModeSwitcher.BuildFolderName(_store, _release), System.StringComparison.OrdinalIgnoreCase)) return true;
            }
        }

        return false;
    }

    private static NamedBuildTarget ActiveTarget =>
        NamedBuildTarget.FromBuildTargetGroup(BuildPipeline.GetBuildTargetGroup(EditorUserBuildSettings.activeBuildTarget));

    private static bool HasDefine(string _define)
    {
        PlayerSettings.GetScriptingDefineSymbols(ActiveTarget, out string[] _defines);

        for (int i = 0; i < _defines.Length; i++)
        {
            if (_defines[i] == _define) return true;
        }

        return false;
    }

    /// <summary>디파인 하나만 넣거나 뺍니다. 다른 디파인은 손대지 않습니다.</summary>
    private static void SetDefine(string _define, bool _enabled)
    {
        NamedBuildTarget _target = ActiveTarget;

        PlayerSettings.GetScriptingDefineSymbols(_target, out string[] _defines);

        List<string> _list = new List<string>(_defines.Length + 1);

        for (int i = 0; i < _defines.Length; i++)
        {
            if (_defines[i] == _define) continue;

            _list.Add(_defines[i]);
        }

        if (true == _enabled) _list.Add(_define);

        PlayerSettings.SetScriptingDefineSymbols(_target, _list.ToArray());
    }
}
