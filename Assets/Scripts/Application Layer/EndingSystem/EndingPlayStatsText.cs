using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 엔딩 기록 화면(EndingResultPanel)의 줄 글. 숫자는 진행도(0~1)만큼 0에서 차오른다.
/// 항목 문구는 EndingUI, 숲 이름은 본편의 MapType 현지화 데이터를 쓴다.
/// </summary>
public static class EndingPlayStatsText
{
    private const string ValueColor = "FF833D";
    // 원정 결과창 제목(Text_Title)과 같은 색·물결.
    private const string TitleFormat = "<COLOR=7EEDBE,EDD87E><Wave>{0}</Wave></COLOR>";

    public static string FormatTitle(string _text)
    {
        return string.IsNullOrEmpty(_text) ? _text : string.Format(TitleFormat, _text);
    }

    public static string NewGamePlusUnlockedMessage(LocalizationManager _localization)
    {
        string modeName = _localization?.GetText(LocKeys.MainMenuUI.newGamePlus);
        return string.IsNullOrEmpty(modeName) ? string.Empty
            : _localization.GetFormatText(LocKeys.EndingUI.endingNewGamePlusAvailable, FormatTitle(modeName));
    }

    public static List<EndingResultPanel.RowFormatter> BuildRows(EndingPlayStats _stats, LocalizationManager _localization)
    {
        List<EndingResultPanel.RowFormatter> rows = new List<EndingResultPanel.RowFormatter>(5);

        double playSeconds = System.Math.Max(0d, _stats.playSeconds);
        rows.Add(_p => Line(_localization, LocKeys.EndingUI.endingPlayTime, FormatTime(playSeconds * _p)));

        int exhaust = Mathf.Max(0, _stats.exhaustCount);
        rows.Add(_p => Line(_localization, LocKeys.EndingUI.endingExhaustCount, Count(exhaust, _p).ToString()));

        long trees = System.Math.Max(0L, _stats.treeKillCount);
        rows.Add(_p => Line(_localization, LocKeys.EndingUI.endingTreesFelled, CountLong(trees, _p).ToString()));

        int gold = Mathf.Max(0, _stats.goldTreeCount);
        int diamond = Mathf.Max(0, _stats.diamondTreeCount);
        int prism = Mathf.Max(0, _stats.prismTreeCount);
        rows.Add(_p => Line(_localization, LocKeys.EndingUI.endingGemTrees, $"{Count(gold, _p)} / {Count(diamond, _p)} / {Count(prism, _p)}"));

        string forestName = GetForestLabel(_stats.mostVisitedForest, _localization);
        int visits = Mathf.Max(0, _stats.mostVisitedCount);
        if (string.IsNullOrEmpty(forestName) || visits <= 0)
        {
            rows.Add(_p => Line(_localization, LocKeys.EndingUI.endingMostVisited, "-"));
        }
        else
        {
            rows.Add(_p => Line(_localization, LocKeys.EndingUI.endingMostVisited,
                _localization.GetFormatText(LocKeys.EndingUI.endingVisitDetail, forestName, Count(visits, _p))));
        }

        return rows;
    }

    private static string Line(LocalizationManager _localization, int _key, string _value)
    {
        string coloredValue = $"<COLOR={ValueColor}>{_value}</COLOR>";
        return _localization?.GetFormatText(_key, coloredValue) ?? coloredValue;
    }

    private static int Count(int _target, float _progress)
    {
        return Mathf.Clamp(Mathf.RoundToInt(_target * Mathf.Clamp01(_progress)), 0, _target);
    }

    private static long CountLong(long _target, float _progress)
    {
        return (long)System.Math.Min(_target, System.Math.Round(_target * (double)Mathf.Clamp01(_progress)));
    }

    private static string FormatTime(double _seconds)
    {
        long total = (long)System.Math.Floor(System.Math.Max(0d, _seconds));
        long hours = total / 3600;
        long minutes = (total / 60) % 60;
        long seconds = total % 60;
        return $"{hours:00} : {minutes:00} : {seconds:00}";
    }

    // 대지역 이름과 그 안에서의 숲 번호를 표시한다.
    private static string GetForestLabel(ForestType _forest, LocalizationManager _localization)
    {
        int index = (int)_forest - (int)ForestType.WideGreenForest_1;
        if (index < 0 || index >= 12) return null;

        int stage = index / 3 + 1;
        int level = index % 3 + 1;
        MapType mapType = MapType.WideGreenForest;
        switch (stage)
        {
            case 2: mapType = MapType.FluffySporeForest; break;
            case 3: mapType = MapType.StarrootForest; break;
            case 4: mapType = MapType.MagmaForest; break;
        }

        string mapName = _localization?.GetText(mapType);
        return string.IsNullOrEmpty(mapName) ? null : $"{mapName} {level}";
    }
}
