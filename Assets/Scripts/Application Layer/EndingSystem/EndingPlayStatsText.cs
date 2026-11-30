using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 엔딩 기록 화면(EndingResultPanel)의 줄 글. 숫자는 진행도(0~1)만큼 0에서 차오른다.
/// 숲 이름은 본편 숲 선택 화면과 같은 현지화(LocalizationManager.GetText(MapType))를 쓰고, 그 밖의 문구는 엔딩 감사 문구처럼
/// 임시로 한국어·영어만 둔다(나머지 언어는 영어). 강조 색은 원정 결과창과 같은 주황(FF833D)이다.
/// </summary>
public static class EndingPlayStatsText
{
    private const string ValueColor = "FF833D";
    // 원정 결과창 제목(Text_Title)과 같은 색·물결.
    private const string TitleFormat = "<COLOR=7EEDBE,EDD87E><Wave>{0}</Wave></COLOR>";
    private const string UnlockFormat = "<COLOR=FF833D><Wave>{0}</Wave></COLOR>";

    public static string FormatTitle(string _text)
    {
        return string.IsNullOrEmpty(_text) ? _text : string.Format(TitleFormat, _text);
    }

    public static string FormatUnlock(string _text)
    {
        return string.IsNullOrEmpty(_text) ? _text : string.Format(UnlockFormat, _text);
    }

    public static List<EndingResultPanel.RowFormatter> BuildRows(EndingPlayStats _stats)
    {
        bool bKorean = Language.KR == FontLocalizer.CurrentLanguage;
        List<EndingResultPanel.RowFormatter> rows = new List<EndingResultPanel.RowFormatter>(5);

        string playTimeLabel = bKorean ? "플레이 시간" : "Play Time";
        double playSeconds = System.Math.Max(0d, _stats.playSeconds);
        rows.Add(_p => Line(playTimeLabel, FormatTime(playSeconds * _p)));

        string exhaustLabel = bKorean ? "탈진 횟수" : "Times Exhausted";
        int exhaust = Mathf.Max(0, _stats.exhaustCount);
        rows.Add(_p => Line(exhaustLabel, Count(exhaust, _p).ToString()));

        string treeLabel = bKorean ? "벌목한 나무 개수" : "Trees Felled";
        long trees = System.Math.Max(0L, _stats.treeKillCount);
        rows.Add(_p => Line(treeLabel, CountLong(trees, _p).ToString()));

        string gemLabel = bKorean ? "발견한 황금 / 다이아 / 프리즘 나무 개수" : "Gold / Diamond / Prism Trees Found";
        int gold = Mathf.Max(0, _stats.goldTreeCount);
        int diamond = Mathf.Max(0, _stats.diamondTreeCount);
        int prism = Mathf.Max(0, _stats.prismTreeCount);
        rows.Add(_p => Line(gemLabel, $"{Count(gold, _p)} / {Count(diamond, _p)} / {Count(prism, _p)}"));

        string visitLabel = bKorean ? "가장 많이 방문한 지역" : "Most Visited Area";
        string forestName = GetForestLabel(_stats.mostVisitedForest, bKorean);
        int visits = Mathf.Max(0, _stats.mostVisitedCount);
        if (string.IsNullOrEmpty(forestName) || visits <= 0)
        {
            rows.Add(_p => Line(visitLabel, "-"));
        }
        else
        {
            rows.Add(_p => Line(visitLabel, bKorean ? $"{forestName} ({Count(visits, _p)}회)" : $"{forestName} ({Count(visits, _p)} times)"));
        }

        return rows;
    }

    private static string Line(string _label, string _value)
    {
        return $"{_label} : <COLOR={ValueColor}>{_value}</COLOR>";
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

    // "풀빛너른숲 1-3" 처럼 대지역 이름(본편 현지화) + 스테이지-숲 번호.
    private static string GetForestLabel(ForestType _forest, bool _bKorean)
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

        string mapName = null;
        LocalizationManager localization = Object.FindAnyObjectByType<LocalizationManager>();
        if (null != localization) mapName = localization.GetText(mapType);
        if (string.IsNullOrEmpty(mapName)) mapName = GetFallbackMapName(mapType, _bKorean);

        return $"{mapName} {stage}-{level}";
    }

    private static string GetFallbackMapName(MapType _mapType, bool _bKorean)
    {
        switch (_mapType)
        {
            case MapType.FluffySporeForest: return _bKorean ? "몽글포자숲" : "Fluffy Spore Forest";
            case MapType.StarrootForest: return _bKorean ? "별뿌리숲" : "Starroot Forest";
            case MapType.MagmaForest: return _bKorean ? "용암숲" : "Magma Forest";
            default: return _bKorean ? "풀빛너른숲" : "Greenreach Forest";
        }
    }
}
