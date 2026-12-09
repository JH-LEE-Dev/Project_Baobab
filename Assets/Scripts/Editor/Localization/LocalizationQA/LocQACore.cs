using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace LocalizationQA
{
    // //문제 분류
    internal enum LocQAKind
    {
        Overflow = 0,
        SlightOverflow = 1,
        Truncated = 2,
        MissingGlyph = 3,
        WordBreak = 4,
        ParentOverflow = 5,
        OffScreen = 6,
        AutoWrap = 7,
        Untranslated = 8,
        EmptyText = 9
    }

    internal enum LocQASeverity
    {
        Error,
        Warning,
        Info
    }

    internal enum LocQASource
    {
        Play,
        Prefab,
        String
    }

    internal static class LocQAKinds
    {
        // LocQAKind 순서와 반드시 같아야 한다. (MaskField 비트 위치로도 쓰인다)
        public static readonly string[] Names =
        {
            "칸 초과",
            "글자 살짝 넘침",
            "잘림·말줄임",
            "글리프 없음(□)",
            "단어 중간 끊김",
            "배경 영역 초과",
            "화면 밖",
            "자동 줄바꿈",
            "번역 없음(폴백)",
            "빈 문구"
        };

        public static readonly string[] SourceNames = { "플레이", "프리팹", "문구" };

        public static int Count => Names.Length;

        /// <summary>번역 누락은 수천 건이 나올 수 있어 기본으로는 숨긴다.</summary>
        public static int DefaultMask => ((1 << Count) - 1) & ~(1 << (int)LocQAKind.Untranslated);

        public static string Name(LocQAKind _kind) => Names[(int)_kind];

        public static LocQASeverity Severity(LocQAKind _kind)
        {
            switch (_kind)
            {
                case LocQAKind.Overflow:
                case LocQAKind.Truncated:
                case LocQAKind.MissingGlyph:
                case LocQAKind.EmptyText:
                    return LocQASeverity.Error;
                case LocQAKind.AutoWrap:
                case LocQAKind.Untranslated:
                    return LocQASeverity.Info;
                default:
                    return LocQASeverity.Warning;
            }
        }

        public static Color SeverityColor(LocQASeverity _severity)
        {
            switch (_severity)
            {
                case LocQASeverity.Error: return new Color(0.93f, 0.26f, 0.22f);
                case LocQASeverity.Warning: return new Color(0.98f, 0.62f, 0.12f);
                default: return new Color(0.35f, 0.62f, 0.95f);
            }
        }
    }

    // //언어 (LocalizationManager.ResolveText와 같은 규칙)
    internal static class LocQALanguages
    {
        public static readonly Language[] All = (Language[])Enum.GetValues(typeof(Language));

        /// <summary>원문 언어. "원본에서도 생기는 문제"를 가릴 때 기준이 된다.</summary>
        public const Language SOURCE = Language.KR;

        public static string Name(Language _lang)
        {
            switch (_lang)
            {
                case Language.KR: return "한국어";
                case Language.EN: return "영어";
                case Language.ZH_HANS: return "중국어 간체";
                case Language.ZH_HANT: return "중국어 번체";
                case Language.JA: return "일본어";
                case Language.DE: return "독일어";
                case Language.FR: return "프랑스어";
                case Language.PT: return "포르투갈어";
                case Language.ES: return "스페인어";
                case Language.RU: return "러시아어";
                case Language.PL: return "폴란드어";
                case Language.TR: return "튀르키예어";
                case Language.ES_LATAM: return "중남미 스페인어";
                case Language.IT: return "이탈리아어";
                case Language.UK: return "우크라이나어";
                case Language.CS: return "체코어";
                case Language.ID: return "인도네시아어";
                case Language.VI: return "베트남어";
                default: return _lang.ToString();
            }
        }

        /// <summary>폴백 없이 해당 언어 열의 값을 그대로 돌려준다.</summary>
        public static string Raw(in LocalizationEntry _entry, Language _lang)
        {
            switch (_lang)
            {
                case Language.KR: return _entry.kr;
                case Language.EN: return _entry.en;
                case Language.ZH_HANS: return _entry.zhHans;
                case Language.ZH_HANT: return _entry.zhHant;
                case Language.JA: return _entry.ja;
                case Language.DE: return _entry.de;
                case Language.FR: return _entry.fr;
                case Language.PT: return _entry.pt;
                case Language.ES: return _entry.es;
                case Language.RU: return _entry.ru;
                case Language.PL: return _entry.pl;
                case Language.TR: return _entry.tr;
                case Language.ES_LATAM: return _entry.esLatam;
                case Language.IT: return _entry.it;
                case Language.UK: return _entry.uk;
                case Language.CS: return _entry.cs;
                case Language.ID: return _entry.ind;
                case Language.VI: return _entry.vi;
                default: return _entry.en;
            }
        }

        /// <summary>
        /// 게임이 실제로 띄우는 문자열. LocalizationManager.ResolveText와 같은 폴백 규칙을 따른다.
        /// (KR은 폴백 없음, ES_LATAM은 es → en, 나머지는 en)
        /// </summary>
        public static string Resolve(in LocalizationEntry _entry, Language _lang)
        {
            switch (_lang)
            {
                case Language.KR: return _entry.kr;
                case Language.EN: return _entry.en;
                case Language.ES_LATAM:
                    if (false == string.IsNullOrEmpty(_entry.esLatam)) return _entry.esLatam;
                    return string.IsNullOrEmpty(_entry.es) ? _entry.en : _entry.es;
                default:
                    string _raw = Raw(_entry, _lang);
                    return string.IsNullOrEmpty(_raw) ? _entry.en : _raw;
            }
        }

        // 언어 이름 문구는 그 언어로 바뀐 화면에서만 나온다. 옵션의 언어 행과 첫 실행 언어 팝업 모두 넘길 때마다
        // 앱 언어를 바로 바꾸고 현재 언어의 이름만 보여주기 때문이다. (UI_Option.GetLanguageText(_data.language),
        // UI_InitialSetupPopup.CycleLanguage → SetLanguage) 그래서 "중국어 화면에 English" 같은 조합은 게임에 없으므로
        // 이 문구들은 그 언어 하나로만 검수·검사한다.
        private static readonly Dictionary<string, Language> OwnLanguageEntries = new Dictionary<string, Language>(StringComparer.Ordinal)
        {
            { "OptionUI/LanguageKorean", Language.KR },
            { "OptionUI/LanguageEnglish", Language.EN },
            { "OptionUI/LanguageChineseSimplified", Language.ZH_HANS },
            { "OptionUI/LanguageChineseTraditional", Language.ZH_HANT },
            { "OptionUI/LanguageJapanese", Language.JA },
            { "OptionUI/LanguageGerman", Language.DE },
            { "OptionUI/LanguageFrench", Language.FR },
            { "OptionUI/LanguagePortuguese", Language.PT },
            { "OptionUI/LanguageSpanish", Language.ES },
            { "OptionUI/LanguageSpanishShort", Language.ES },
            { "OptionUI/LanguageRussian", Language.RU },
            { "OptionUI/LanguagePolish", Language.PL },
            { "OptionUI/LanguageTurkish", Language.TR },
            { "OptionUI/LanguageSpanishLatAm", Language.ES_LATAM },
            { "OptionUI/LanguageSpanishLatAmShort", Language.ES_LATAM },
            { "OptionUI/LanguageItalian", Language.IT },
            { "OptionUI/LanguageUkrainian", Language.UK },
            { "OptionUI/LanguageCzech", Language.CS },
            { "OptionUI/LanguageIndonesian", Language.ID },
            { "OptionUI/LanguageIndonesianShort", Language.ID },
            { "OptionUI/LanguageVietnamese", Language.VI },
        };

        /// <summary>
        /// 언어마다 하나씩, 언어 이름 문구 키들. 짧은 이름(...Short)이 있는 언어는 _preferShort에 따라 짧은 쪽/긴 쪽을 고른다.
        /// (옵션 언어 행은 폭이 좁아 짧은 이름, 첫 실행 팝업은 긴 이름을 쓴다)
        /// </summary>
        public static List<string> OwnLanguageEntryIds(bool _preferShort)
        {
            Dictionary<Language, string> _pick = new Dictionary<Language, string>();
            foreach (KeyValuePair<string, Language> _pair in OwnLanguageEntries)
            {
                bool _isShort = _pair.Key.EndsWith("Short", StringComparison.Ordinal);
                if (false == _pick.ContainsKey(_pair.Value) || _isShort == _preferShort) _pick[_pair.Value] = _pair.Key;
            }
            return new List<string>(_pick.Values);
        }

        /// <summary>그 언어 화면에서만 나오는 문구면 그 언어. (언어 이름 문구)</summary>
        public static bool TryGetOwnLanguage(string _entryId, out Language _lang)
        {
            _lang = Language.KR;
            return null != _entryId && true == OwnLanguageEntries.TryGetValue(_entryId, out _lang);
        }

        /// <summary>이 문구가 게임에서 그 언어 화면에 나올 수 있는지.</summary>
        public static bool ShownIn(string _entryId, Language _lang)
        {
            return false == TryGetOwnLanguage(_entryId, out Language _own) || _own == _lang;
        }

        /// <summary>_langs 중 이 문구가 실제로 나오는 언어만. 제한이 없으면 _langs 그대로.</summary>
        public static List<Language> ShownLanguages(string _entryId, List<Language> _langs)
        {
            if (false == TryGetOwnLanguage(_entryId, out Language _own)) return _langs;
            List<Language> _result = new List<Language>(1);
            if (true == _langs.Contains(_own)) _result.Add(_own);
            return _result;
        }

        public static bool IsFallback(in LocalizationEntry _entry, Language _lang)
        {
            if (Language.KR == _lang || Language.EN == _lang) return false;
            return string.IsNullOrEmpty(Raw(_entry, _lang));
        }

        public static EOptionLanguage ToOption(Language _lang)
        {
            switch (_lang)
            {
                case Language.KR: return EOptionLanguage.Korean;
                case Language.EN: return EOptionLanguage.English;
                case Language.ZH_HANS: return EOptionLanguage.ChineseSimplified;
                case Language.ZH_HANT: return EOptionLanguage.ChineseTraditional;
                case Language.JA: return EOptionLanguage.Japanese;
                case Language.DE: return EOptionLanguage.German;
                case Language.FR: return EOptionLanguage.French;
                case Language.PT: return EOptionLanguage.Portuguese;
                case Language.ES: return EOptionLanguage.Spanish;
                case Language.RU: return EOptionLanguage.Russian;
                case Language.PL: return EOptionLanguage.Polish;
                case Language.TR: return EOptionLanguage.Turkish;
                case Language.ES_LATAM: return EOptionLanguage.SpanishLatAm;
                case Language.IT: return EOptionLanguage.Italian;
                case Language.UK: return EOptionLanguage.Ukrainian;
                case Language.CS: return EOptionLanguage.Czech;
                case Language.ID: return EOptionLanguage.Indonesian;
                case Language.VI: return EOptionLanguage.Vietnamese;
                default: return EOptionLanguage.English;
            }
        }
    }

    // //문자열 테이블
    internal sealed class LocQAEntry
    {
        public string file;
        public int jsonId;
        public LocalizationEntry data;
        public string id;          // "파일명/키". 키가 비어 있으면 "파일명/#항목id"
        public bool hasFormat;
    }

    internal sealed class LocQAStringTable
    {
        public const string JSON_FOLDER = "Assets/Resources/Localization";

        private static readonly Regex FormatRegex = new Regex(@"\{\d+(?::[^{}]*)?\}", RegexOptions.Compiled);
        private static readonly Regex TagRegex = new Regex(@"<[^>]+>", RegexOptions.Compiled);
        private static readonly Regex KeyTokenRegex = new Regex(@"\{key:[^{}]*\}", RegexOptions.Compiled);

        public readonly List<LocQAEntry> Entries = new List<LocQAEntry>(512);

        private readonly Dictionary<string, LocQAEntry> byId = new Dictionary<string, LocQAEntry>(512, StringComparer.Ordinal);
        private readonly Dictionary<string, List<LocQAEntry>> byAnyText = new Dictionary<string, List<LocQAEntry>>(2048, StringComparer.Ordinal);
        // 같은 문구가 여러 항목에 있을 수 있어(예: EscapeMenuUI/Option과 MainMenuUI/Options의 "옵션") 문구마다 후보를 모두 둔다.
        private readonly Dictionary<Language, Dictionary<string, List<LocQAEntry>>> byLangText = new Dictionary<Language, Dictionary<string, List<LocQAEntry>>>();
        private readonly Dictionary<Language, List<KeyValuePair<Regex, List<LocQAEntry>>>> byLangFormat = new Dictionary<Language, List<KeyValuePair<Regex, List<LocQAEntry>>>>();

        private static readonly List<LocQAEntry> EmptyList = new List<LocQAEntry>(0);

        public static LocQAStringTable Load()
        {
            LocQAStringTable _table = new LocQAStringTable();

            string[] _guids = AssetDatabase.FindAssets("t:TextAsset", new[] { JSON_FOLDER });
            List<string> _paths = new List<string>(_guids.Length);
            for (int i = 0; i < _guids.Length; i++)
            {
                string _path = AssetDatabase.GUIDToAssetPath(_guids[i]);
                if (_path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) _paths.Add(_path);
            }
            _paths.Sort(StringComparer.Ordinal);

            for (int i = 0; i < _paths.Count; i++)
            {
                TextAsset _asset = AssetDatabase.LoadAssetAtPath<TextAsset>(_paths[i]);
                if (null == _asset) continue;

                LocalizationDataJson _data;
                try
                {
                    _data = JsonUtility.FromJson<LocalizationDataJson>(_asset.text);
                }
                catch (Exception _e)
                {
                    Debug.LogWarning($"[LocalizationQA] {_paths[i]} 파싱 실패: {_e.Message}");
                    continue;
                }
                if (null == _data || null == _data.entries) continue;

                for (int j = 0; j < _data.entries.Length; j++)
                {
                    LocalizationEntry _e = _data.entries[j];
                    if (0 == _e.id) continue;   // 런타임도 id 0은 건너뛴다.

                    LocQAEntry _entry = new LocQAEntry
                    {
                        file = _asset.name,
                        jsonId = _data.jsonId,
                        data = _e,
                        id = _asset.name + "/" + (string.IsNullOrEmpty(_e.key) ? "#" + _e.id : _e.key),
                    };
                    _entry.hasFormat = FormatRegex.IsMatch(_e.kr ?? string.Empty) || FormatRegex.IsMatch(_e.en ?? string.Empty);

                    if (true == _table.byId.ContainsKey(_entry.id)) continue;
                    _table.byId.Add(_entry.id, _entry);
                    _table.Entries.Add(_entry);

                    for (int k = 0; k < LocQALanguages.All.Length; k++)
                    {
                        string _text = Normalize(LocQALanguages.Raw(_e, LocQALanguages.All[k]));
                        if (0 == _text.Length) continue;

                        if (false == _table.byAnyText.TryGetValue(_text, out List<LocQAEntry> _list))
                        {
                            _list = new List<LocQAEntry>(2);
                            _table.byAnyText.Add(_text, _list);
                        }
                        if (false == _list.Contains(_entry)) _list.Add(_entry);
                    }
                }
            }

            return _table;
        }

        public LocQAEntry Find(string _id)
        {
            if (string.IsNullOrEmpty(_id)) return null;
            byId.TryGetValue(_id, out LocQAEntry _entry);
            return _entry;
        }

        /// <summary>어느 언어로든 이 문구와 정확히 같은 항목들. (프리팹에 적힌 기본 문구로 키를 추론할 때 쓴다)</summary>
        public List<LocQAEntry> MatchAnyLanguage(string _text)
        {
            string _key = Normalize(_text);
            if (0 == _key.Length) return EmptyList;
            return byAnyText.TryGetValue(_key, out List<LocQAEntry> _list) ? _list : EmptyList;
        }

        /// <summary>
        /// 화면에 표시된 문구가 어떤 항목인지 역추적한다. 정확히 같은 문구를 먼저 찾고,
        /// 없으면 {0} 같은 자리표시자가 있는 항목을 패턴으로 대조한다.
        /// </summary>
        public LocQAEntry MatchDisplayed(string _text, Language _lang)
        {
            List<LocQAEntry> _candidates = MatchDisplayedAll(_text, _lang);
            return _candidates.Count > 0 ? _candidates[0] : null;
        }

        /// <summary>
        /// MatchDisplayed의 후보 전부. 같은 문구를 가진 항목이 여럿이면 모두 돌려준다. (하나뿐이면 1개, 없으면 빈 목록)
        /// 돌려준 목록은 내부 색인이므로 고치지 않는다.
        /// </summary>
        public List<LocQAEntry> MatchDisplayedAll(string _text, Language _lang)
        {
            string _key = Normalize(_text);
            if (0 == _key.Length) return EmptyList;

            EnsureLanguageIndex(_lang);

            if (true == byLangText[_lang].TryGetValue(_key, out List<LocQAEntry> _entries)) return _entries;

            List<KeyValuePair<Regex, List<LocQAEntry>>> _patterns = byLangFormat[_lang];
            for (int i = 0; i < _patterns.Count; i++)
            {
                if (true == _patterns[i].Key.IsMatch(_key)) return _patterns[i].Value;
            }
            return EmptyList;
        }

        /// <summary>
        /// 코드가 문구 앞뒤에 숫자·기호·태그만 붙여 표시한 경우(예: "레벨 : 1 / 5", 색 태그로 감싼 "무료")의 원래 항목.
        /// 붙은 부분에 글자가 하나라도 있으면 다른 문구와 섞인 것이라 보고 맞추지 않는다.
        /// 찾으면 그 모양을 "{text}" 자리표시자로 돌려준다.
        /// </summary>
        public LocQAEntry MatchContained(string _text, Language _lang, out string _template)
        {
            List<LocQAEntry> _candidates = MatchContainedAll(_text, _lang, out _template);
            return _candidates.Count > 0 ? _candidates[0] : null;
        }

        /// <summary>MatchContained의 후보 전부. 들어 있는 문구가 여러 항목에 있으면 모두 돌려준다. 돌려준 목록은 고치지 않는다.</summary>
        public List<LocQAEntry> MatchContainedAll(string _text, Language _lang, out string _template)
        {
            _template = null;
            string _key = Normalize(_text);
            if (_key.Length < 2) return EmptyList;

            EnsureLanguageIndex(_lang);

            List<LocQAEntry> _best = null;
            string _bestText = null;
            int _bestIndex = -1;
            foreach (KeyValuePair<string, List<LocQAEntry>> _pair in byLangText[_lang])
            {
                string _candidate = _pair.Key;
                if (_candidate.Length < 2 || _candidate.Length >= _key.Length) continue;
                if (null != _bestText && _candidate.Length <= _bestText.Length) continue;

                int _index = _key.IndexOf(_candidate, StringComparison.Ordinal);
                if (_index < 0) continue;

                string _rest = TagRegex.Replace(_key.Remove(_index, _candidate.Length), string.Empty);
                bool _hasLetter = false;
                for (int i = 0; i < _rest.Length && false == _hasLetter; i++) _hasLetter = char.IsLetter(_rest[i]);
                if (true == _hasLetter) continue;

                _best = _pair.Value;
                _bestText = _candidate;
                _bestIndex = _index;
            }

            if (null == _best) return EmptyList;
            _template = _key.Substring(0, _bestIndex) + "{text}" + _key.Substring(_bestIndex + _bestText.Length);
            return _best;
        }

        private void EnsureLanguageIndex(Language _lang)
        {
            if (true == byLangText.ContainsKey(_lang)) return;

            Dictionary<string, List<LocQAEntry>> _texts = new Dictionary<string, List<LocQAEntry>>(Entries.Count, StringComparer.Ordinal);
            List<KeyValuePair<Regex, List<LocQAEntry>>> _patterns = new List<KeyValuePair<Regex, List<LocQAEntry>>>(32);
            Dictionary<string, List<LocQAEntry>> _patternsByText = new Dictionary<string, List<LocQAEntry>>(32, StringComparer.Ordinal);

            for (int i = 0; i < Entries.Count; i++)
            {
                LocQAEntry _entry = Entries[i];
                string _text = Normalize(LocQALanguages.Resolve(_entry.data, _lang));
                if (0 == _text.Length) continue;

                if (true == FormatRegex.IsMatch(_text))
                {
                    // 자리표시자 모양까지 똑같은 항목은 한 패턴의 후보로 묶는다. (패턴 순서는 처음 나온 항목 순서 그대로)
                    if (true == _patternsByText.TryGetValue(_text, out List<LocQAEntry> _same))
                    {
                        _same.Add(_entry);
                        continue;
                    }
                    string[] _parts = FormatRegex.Split(_text);
                    for (int p = 0; p < _parts.Length; p++) _parts[p] = Regex.Escape(_parts[p]);
                    Regex _regex = new Regex("^" + string.Join("(.*?)", _parts) + "$", RegexOptions.Singleline);
                    List<LocQAEntry> _list = new List<LocQAEntry>(1) { _entry };
                    _patternsByText.Add(_text, _list);
                    _patterns.Add(new KeyValuePair<Regex, List<LocQAEntry>>(_regex, _list));
                }
                else
                {
                    if (false == _texts.TryGetValue(_text, out List<LocQAEntry> _list))
                    {
                        _list = new List<LocQAEntry>(1);
                        _texts.Add(_text, _list);
                    }
                    _list.Add(_entry);
                }
            }

            byLangText[_lang] = _texts;
            byLangFormat[_lang] = _patterns;
        }

        /// <summary>줄바꿈 표기 차이(\r\n, 문자 그대로의 \n)와 앞뒤 공백을 없앤 비교용 문자열.</summary>
        public static string Normalize(string _text)
        {
            if (string.IsNullOrEmpty(_text)) return string.Empty;
            return _text.Replace("\r\n", "\n").Replace("\\n", "\n").Trim();
        }

        /// <summary>{0}, {1:N0} 같은 자리표시자를 견본 값으로 채운다. 실제 수치가 들어간 길이로 재기 위해서다.</summary>
        public static string FillFormat(string _text, string _sample)
        {
            if (string.IsNullOrEmpty(_text)) return _text ?? string.Empty;
            // 문자열 대체를 쓰면 견본의 "$1", "$$" 같은 글자를 치환 문법으로 읽는다. 견본을 글자 그대로 넣는다.
            string _literal = _sample ?? string.Empty;
            return FormatRegex.Replace(_text, _m => _literal);
        }

        /// <summary>{0}, {1} … 자리에 문구별 견본 값("|" 구분)을 넣는다. 값이 모자란 자리는 기본 견본 값으로 채운다.</summary>
        public static string FillFormat(string _text, string _samples, string _fallback)
        {
            if (string.IsNullOrEmpty(_samples)) return FillFormat(_text, _fallback);
            if (string.IsNullOrEmpty(_text)) return _text ?? string.Empty;

            List<string> _values = SplitSamples(_samples);
            return FormatRegex.Replace(_text, _m =>
            {
                string _token = _m.Value;
                int _end = _token.IndexOf(':');
                if (_end < 0) _end = _token.Length - 1;
                if (true == int.TryParse(_token.Substring(1, _end - 1), out int _index) && _index >= 0 && _index < _values.Count)
                {
                    return _values[_index];
                }
                return _fallback ?? string.Empty;
            });
        }

        /// <summary>
        /// 견본 값들을 "|"로 나눈다. 중괄호 안의 "|"는 나누지 않는다. ({key:File/Key|arg} 같은 토큰이 한 값에 통째로 들어가야 한다)
        /// </summary>
        public static List<string> SplitSamples(string _samples)
        {
            List<string> _values = new List<string>(4);
            if (null == _samples) return _values;

            int _depth = 0;
            int _start = 0;
            for (int i = 0; i < _samples.Length; i++)
            {
                char _c = _samples[i];
                if ('{' == _c)
                {
                    _depth++;
                }
                else if ('}' == _c)
                {
                    if (_depth > 0) _depth--;
                }
                else if ('|' == _c && 0 == _depth)
                {
                    _values.Add(_samples.Substring(_start, i - _start));
                    _start = i + 1;
                }
            }
            _values.Add(_samples.Substring(_start));
            return _values;
        }

        /// <summary>글리프 검사용. 리치 텍스트 태그와 자리표시자를 걷어낸다.</summary>
        public static string StripForGlyphCheck(string _text)
        {
            if (string.IsNullOrEmpty(_text)) return string.Empty;
            string _stripped = TagRegex.Replace(_text.Replace("\\n", "\n").Replace("\\t", "\t"), string.Empty);
            _stripped = KeyTokenRegex.Replace(_stripped, string.Empty);   // {key:액션명}은 키 아이콘으로 바뀐다
            return FormatRegex.Replace(_stripped, string.Empty);
        }
    }

    // //폰트 (FontLocalizer와 같은 규칙으로 언어별 폰트를 고른다)
    internal sealed class LocQAFontResolver : IDisposable
    {
        private static readonly int ID_MainTex = Shader.PropertyToID("_MainTex");
        private static readonly int ID_GradientScale = Shader.PropertyToID("_GradientScale");

        private readonly LocalizationFontTable table;
        private readonly Dictionary<(Material, TMP_FontAsset), Material> derivedMaterials = new Dictionary<(Material, TMP_FontAsset), Material>();

        private LocQAFontResolver(LocalizationFontTable _table)
        {
            table = _table;
        }

        public LocalizationFontTable Table => table;

        public static LocQAFontResolver Load()
        {
            LocalizationFontTable _table = null;
            string[] _guids = AssetDatabase.FindAssets("t:LocalizationFontTable");
            if (_guids.Length > 0)
            {
                _table = AssetDatabase.LoadAssetAtPath<LocalizationFontTable>(AssetDatabase.GUIDToAssetPath(_guids[0]));
            }
            if (null == _table)
            {
                Debug.LogWarning("[LocalizationQA] LocalizationFontTable 에셋을 찾지 못해 언어별 폰트 교체 없이 검사합니다.");
            }
            return new LocQAFontResolver(_table);
        }

        /// <summary>해당 언어에서 이 텍스트가 실제로 쓰게 될 폰트. (FontLocalizer.Apply와 같은 판단)</summary>
        public TMP_FontAsset Resolve(TMP_FontAsset _original, Material _originalMaterial, Language _lang)
        {
            if (null == _original || null == table) return _original;
            if (true == table.IsExcluded(_original)) return _original;

            TMP_FontAsset _target = table.GetFont(_lang);
            if (null == _target) return _original;

            // 렌더 모드가 다르면 런타임도 교체를 포기하고 원본을 유지한다.
            if (null != _originalMaterial && null != _target.material
                && _originalMaterial.HasProperty(ID_GradientScale) != _target.material.HasProperty(ID_GradientScale))
            {
                return _original;
            }
            return _target;
        }

        /// <summary>미리보기 렌더링용. 원본 머티리얼 설정은 두고 아틀라스만 바꾼 머티리얼.</summary>
        public Material ResolveMaterial(Material _source, TMP_FontAsset _target, TMP_FontAsset _original)
        {
            if (_target == _original) return _source;
            if (null == _target) return _source;
            if (null == _source || null == _target.atlasTexture) return _target.material;

            if (true == derivedMaterials.TryGetValue((_source, _target), out Material _cached) && null != _cached) return _cached;

            Material _derived = new Material(_source);
            _derived.hideFlags = HideFlags.HideAndDontSave;
            _derived.SetTexture(ID_MainTex, _target.atlasTexture);
            derivedMaterials[(_source, _target)] = _derived;
            return _derived;
        }

        public void Dispose()
        {
            foreach (KeyValuePair<(Material, TMP_FontAsset), Material> _pair in derivedMaterials)
            {
                if (null != _pair.Value) UnityEngine.Object.DestroyImmediate(_pair.Value);
            }
            derivedMaterials.Clear();
        }

        /// <summary>
        /// 이 폰트(폴백 포함)로 그릴 수 없는 글자들을 모은다.
        /// 동적 아틀라스는 아직 굽지 않은 글자도 원본 TTF에 있으면 런타임에 채워지므로 있는 것으로 본다.
        /// </summary>
        public static void CollectMissing(TMP_FontAsset _font, string _text, List<string> _missing)
        {
            if (null == _font || string.IsNullOrEmpty(_text)) return;

            HashSet<TMP_FontAsset> _visited = new HashSet<TMP_FontAsset>();

            for (int i = 0; i < _text.Length; i++)
            {
                char _c = _text[i];
                uint _codePoint = _c;

                if (true == char.IsHighSurrogate(_c) && i + 1 < _text.Length && true == char.IsLowSurrogate(_text[i + 1]))
                {
                    _codePoint = (uint)char.ConvertToUtf32(_c, _text[i + 1]);
                    i++;
                }
                else if (true == char.IsWhiteSpace(_c) || true == char.IsControl(_c) || 0x200B == _c || 0xFEFF == _c || 0xAD == _c)
                {
                    continue;
                }

                _visited.Clear();
                if (true == HasGlyph(_font, _codePoint, _visited)) continue;

                bool _foundInGlobal = false;
                List<TMP_FontAsset> _global = TMP_Settings.fallbackFontAssets;
                if (null != _global)
                {
                    for (int g = 0; g < _global.Count && false == _foundInGlobal; g++)
                    {
                        _foundInGlobal = HasGlyph(_global[g], _codePoint, _visited);
                    }
                }
                if (true == _foundInGlobal) continue;

                string _str = char.ConvertFromUtf32((int)_codePoint);
                if (false == _missing.Contains(_str)) _missing.Add(_str);
            }
        }

        private static bool HasGlyph(TMP_FontAsset _font, uint _codePoint, HashSet<TMP_FontAsset> _visited)
        {
            if (null == _font || false == _visited.Add(_font)) return false;

            Dictionary<uint, TMP_Character> _lookup = _font.characterLookupTable;
            if (null != _lookup && true == _lookup.ContainsKey(_codePoint)) return true;

            if (AtlasPopulationMode.Static != _font.atlasPopulationMode && null != _font.sourceFontFile
                && _codePoint <= 0xFFFF && true == _font.sourceFontFile.HasCharacter((char)_codePoint))
            {
                return true;
            }

            List<TMP_FontAsset> _fallbacks = _font.fallbackFontAssetTable;
            if (null != _fallbacks)
            {
                for (int i = 0; i < _fallbacks.Count; i++)
                {
                    if (true == HasGlyph(_fallbacks[i], _codePoint, _visited)) return true;
                }
            }
            return false;
        }

        /// <summary>문구 검사에서 "원본 폰트"로 쓸 UI 기본 폰트. 프로젝트의 모든 UI가 Galmuri11_Optimum으로 제작되어 있다.</summary>
        public static TMP_FontAsset FindDefaultUiFont()
        {
            string[] _guids = AssetDatabase.FindAssets("Galmuri11_Optimum t:TMP_FontAsset");
            for (int i = 0; i < _guids.Length; i++)
            {
                TMP_FontAsset _font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(_guids[i]));
                if (null != _font && "Galmuri11_Optimum" == _font.name) return _font;
            }
            return TMP_Settings.defaultFontAsset;
        }
    }

    // //설정
    [Serializable]
    internal sealed class LocQASettings
    {
        private const string PREF_KEY = "LumberBoy.LocalizationQA.Settings";

        public int languageMask = -1;
        public float tolerance = 1f;
        public string formatSample = "999";
        public bool checkParent = true;
        public bool checkScreen = true;
        public bool checkAutoWrap = true;
        public bool checkWordBreak = true;
        public bool checkGlyph = true;
        public bool onlyVisible = true;
        public bool showOverlay = true;
        public bool captureScreenshots = true;
        public float captureDelay = 0.25f;
        public float autoScanInterval = 0.5f;
        public string prefabFolder = "Assets/Prefabs/UI";
        public string defaultUiFontGuid = "";
        public int resolutionIndex = -1;   // LocQAResolution.All의 인덱스. -1이면 기본(1920×1080)

        // 사람 검수 창의 보기 방식
        //  인게임: 게임이 실행 중에 붙이는 부품(툴팁·키 설정 행 등)을 실제 화면의 그 자리에, 게임과 같은 내용·탭 상태로 그린다.
        //          화면에 걸친 UI는 옮기지 않아 화면 가장자리에서 잘리는 것도 게임처럼 보인다.
        //  UI 집중: 부품을 단독으로 그리고, 화면 밖으로 조금이라도 나간 UI는 가운데로 옮겨 전체가 보이게 한다.
        public int viewMode = 0;
        public bool InGameView => 0 == viewMode;

        public int ResolutionIndex => resolutionIndex < 0 ? LocQAResolution.DefaultIndex : Mathf.Clamp(resolutionIndex, 0, LocQAResolution.All.Count - 1);
        public LocQAResolution.Preset Resolution => LocQAResolution.Get(ResolutionIndex);
        public Vector2 CanvasSize => Resolution.CanvasSize;

        public bool IsOn(Language _lang) => 0 != (languageMask & (1 << (int)_lang));

        public void SetOn(Language _lang, bool _on)
        {
            if (true == _on) languageMask |= 1 << (int)_lang;
            else languageMask &= ~(1 << (int)_lang);
        }

        public List<Language> SelectedLanguages()
        {
            List<Language> _list = new List<Language>(LocQALanguages.All.Length);
            for (int i = 0; i < LocQALanguages.All.Length; i++)
            {
                if (true == IsOn(LocQALanguages.All[i])) _list.Add(LocQALanguages.All[i]);
            }
            return _list;
        }

        public static LocQASettings Load()
        {
            LocQASettings _settings = new LocQASettings();
            string _json = EditorPrefs.GetString(PREF_KEY, string.Empty);
            if (false == string.IsNullOrEmpty(_json))
            {
                try { JsonUtility.FromJsonOverwrite(_json, _settings); }
                catch (Exception) { /* 손상된 값이면 기본값으로 시작한다 */ }
            }
            return _settings;
        }

        public void Save()
        {
            EditorPrefs.SetString(PREF_KEY, JsonUtility.ToJson(this));
        }
    }

    /// <summary>
    /// 검사할 프리팹 폴더들. 설정한 폴더(비어 있으면 기본 폴더)가 있으면 그 폴더 하나를 본다.
    /// </summary>
    internal static class LocQAFolders
    {
        public static string[] Get(string _prefabFolder, string _default)
        {
            string _main = string.IsNullOrEmpty(_prefabFolder) ? _default : _prefabFolder.TrimEnd('/');
            return true == AssetDatabase.IsValidFolder(_main) ? new[] { _main } : new string[0];
        }

        /// <summary>설정한 폴더가 없을 때 띄울 이름</summary>
        public static string Main(string _prefabFolder, string _default) => string.IsNullOrEmpty(_prefabFolder) ? _default : _prefabFolder.TrimEnd('/');
    }

    // //결과
    [Serializable]
    internal sealed class LocQAIssue
    {
        public LocQASource source;
        public Language language;
        public LocQAKind kind;
        public string location;     // 씬 이름 / 프리팹 경로 / JSON 파일
        public string objectPath;   // 계층 경로 (문구 검사는 키)
        public string text;
        public string key;
        public string detail;
        public int lineCount;
        public UnityEngine.Object target;   // 플레이 검사에서만. 플레이가 끝나면 null이 된다.
        public string capturePath;
        public bool hasUv;
        public Rect boxUv;          // 0~1, 좌하단 원점
        public Rect glyphUv;

        [NonSerialized] private string knownKey;

        public LocQASeverity Severity => LocQAKinds.Severity(kind);
        public string ObjectKey => location + "|" + objectPath;

        /// <summary>
        /// "알고 있음" 표시에 쓰는 키. 다시 검사해도 같은 문제면 같은 값이 나오도록 바뀌지 않는 필드만 쓴다.
        /// (출처·종류·언어는 이름으로 적어 enum 순서가 바뀌어도 유지된다. 문구는 숫자가 바뀌므로 넣지 않는다)
        /// </summary>
        public string KnownKey
        {
            get
            {
                if (null == knownKey) knownKey = $"{source}|{kind}|{language}|{location}|{objectPath}|{key}";
                return knownKey;
            }
        }
    }

    /// <summary>같은 문구가 여러 키에 있어 어느 키인지 정하지 못한 플레이 검사 텍스트. (검수 목록 연결·확인 범위에서 뺐다)</summary>
    [Serializable]
    internal sealed class LocQAAmbiguous
    {
        public string text;
        public string candidates;   // "파일/키, 파일/키"
        public string location;     // 처음 본 곳 "씬 @해상도 › 경로"
    }

    [Serializable]
    internal sealed class LocQAUnbound
    {
        public string prefabPath;
        public string prefabGuid;
        public string objectPath;
        public string text;
        public bool ignored;
    }

    [Serializable]
    internal sealed class LocQACapture
    {
        public string folder;
        public string label;
        public List<int> languages = new List<int>();
        public List<string> files = new List<string>();

        public string FileFor(Language _lang)
        {
            int _index = languages.IndexOf((int)_lang);
            return _index >= 0 ? files[_index] : null;
        }
    }

    /// <summary>LastResults.json 내용. (LocQAStore를 디스크에 남길 때)</summary>
    [Serializable]
    internal sealed class LocQAStoreFile
    {
        public int format = 1;
        public string savedAt;
        public int droppedIssues;   // 개수 상한을 넘어 저장하지 못한 결과 수
        public List<LocQAIssue> issues = new List<LocQAIssue>();
        public List<LocQAUnbound> unbound = new List<LocQAUnbound>();
        public List<string> coveredKeys = new List<string>();
        public List<LocQACapture> captures = new List<LocQACapture>();
        public List<LocQAAmbiguous> ambiguous = new List<LocQAAmbiguous>();
        public string prefabSummary = string.Empty;
        public string stringSummary = string.Empty;
        public string playSummary = string.Empty;
        public int playLanguageMask;
        public int prefabLanguageMask;
        public int stringLanguageMask;
    }

    /// <summary>
    /// 검사 결과 저장소. 플레이 모드 진입 시의 도메인 리로드에도 살아남아야 해서
    /// ScriptableSingleton으로 둔다.
    /// 모든 해상도 순회처럼 오래 걸린 결과가 에디터를 껐다 켜도 남도록 Library/LocalizationQA/LastResults.json에도 쓴다.
    /// (결과가 바뀌면 잠시 뒤에, 도메인 리로드·에디터 종료 직전에. 검사 창을 열 때 메모리에 결과가 없으면 읽어 온다)
    /// 스크린샷 자체는 Captures 폴더의 파일이라 따로 저장하지 않는다. 파일이 지워졌으면 미리보기에서 알려 준다.
    /// </summary>
    internal sealed class LocQAStore : ScriptableSingleton<LocQAStore>
    {
        public const string SAVE_FOLDER = "Library/LocalizationQA";
        public const string SAVE_FILE = SAVE_FOLDER + "/LastResults.json";

        // 파일이 끝없이 커지지 않게 묶는다. (결과는 그 수까지만, 스크린샷 묶음은 최근 것만, 모호한 문구 기록도 상한까지만)
        private const int MAX_SAVED_ISSUES = 20000;
        private const int MAX_SAVED_CAPTURES = 100;
        public const int MAX_AMBIGUOUS = 200;

        // 플레이 자동 수집은 0.5초마다 결과를 바꾸므로, 1초 조용해지면 쓰고 계속 바뀌어도 10초마다는 쓴다.
        private const double SAVE_IDLE = 1.0;
        private const double SAVE_MAX_WAIT = 10.0;

        public List<LocQAIssue> issues = new List<LocQAIssue>(1024);
        public List<LocQAUnbound> unbound = new List<LocQAUnbound>(256);
        public List<string> coveredKeys = new List<string>(512);
        public List<LocQACapture> captures = new List<LocQACapture>();
        public List<LocQAAmbiguous> ambiguous = new List<LocQAAmbiguous>();
        public string prefabSummary = string.Empty;
        public string stringSummary = string.Empty;
        public string playSummary = string.Empty;

        // 출처별로 검사한 언어 (Language 값의 비트). 문제 0건인 언어가 "통과"인지 "검사 안 함"인지 가르는 데 쓴다.
        public int playLanguageMask;
        public int prefabLanguageMask;
        public int stringLanguageMask;

        // 이번 에디터 실행에서 디스크 결과를 읽어 보았는지. 도메인 리로드에도 유지되어야 메모리 결과를 디스크 것으로 덮지 않는다.
        [SerializeField] private bool diskLoaded;

        [NonSerialized] private HashSet<string> coveredSet;
        [NonSerialized] private Dictionary<string, int> sourceIssueLines;
        [NonSerialized] private int version;

        private static bool saveDirty;
        private static double firstDirtyTime;
        private static double lastDirtyTime;

        public static event Action Changed;

        public int Version => version;
        public int CoveredCount => CoveredSet.Count;

        // //디스크 저장
        [InitializeOnLoadMethod]
        private static void RegisterAutoSave()
        {
            EditorApplication.update -= AutoSave;
            EditorApplication.update += AutoSave;
            AssemblyReloadEvents.beforeAssemblyReload -= SaveIfDirty;
            AssemblyReloadEvents.beforeAssemblyReload += SaveIfDirty;
            EditorApplication.quitting -= SaveIfDirty;
            EditorApplication.quitting += SaveIfDirty;
        }

        private static void AutoSave()
        {
            if (false == saveDirty) return;
            double _now = EditorApplication.timeSinceStartup;
            if (_now - lastDirtyTime < SAVE_IDLE && _now - firstDirtyTime < SAVE_MAX_WAIT) return;
            instance.SaveNow();
        }

        private static void SaveIfDirty()
        {
            if (true == saveDirty) instance.SaveNow();
        }

        private static void MarkDirty()
        {
            double _now = EditorApplication.timeSinceStartup;
            if (false == saveDirty) firstDirtyTime = _now;
            lastDirtyTime = _now;
            saveDirty = true;
        }

        /// <summary>지금 결과를 LastResults.json에 쓴다.</summary>
        public void SaveNow()
        {
            saveDirty = false;

            int _issueCount = Mathf.Min(issues.Count, MAX_SAVED_ISSUES);
            int _captureStart = Mathf.Max(0, captures.Count - MAX_SAVED_CAPTURES);
            LocQAStoreFile _file = new LocQAStoreFile
            {
                savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                droppedIssues = issues.Count - _issueCount,
                issues = issues.GetRange(0, _issueCount),
                unbound = unbound,
                coveredKeys = coveredKeys,
                captures = captures.GetRange(_captureStart, captures.Count - _captureStart),
                ambiguous = ambiguous,
                prefabSummary = prefabSummary,
                stringSummary = stringSummary,
                playSummary = playSummary,
                playLanguageMask = playLanguageMask,
                prefabLanguageMask = prefabLanguageMask,
                stringLanguageMask = stringLanguageMask
            };

            // 플레이 중 오브젝트 참조는 이번 실행에서만 맞는 값(instanceID)으로 적히므로, 쓰는 동안 비워 둔다.
            UnityEngine.Object[] _targets = new UnityEngine.Object[_issueCount];
            string _json;
            try
            {
                for (int i = 0; i < _issueCount; i++)
                {
                    _targets[i] = issues[i].target;
                    issues[i].target = null;
                }
                _json = JsonUtility.ToJson(_file);
            }
            finally
            {
                for (int i = 0; i < _issueCount; i++) issues[i].target = _targets[i];
            }

            try
            {
                Directory.CreateDirectory(SAVE_FOLDER);
                string _temp = SAVE_FILE + ".tmp";
                File.WriteAllText(_temp, _json, new UTF8Encoding(false));
                if (true == File.Exists(SAVE_FILE)) File.Delete(SAVE_FILE);
                File.Move(_temp, SAVE_FILE);
            }
            catch (Exception _e)
            {
                Debug.LogWarning($"[LocalizationQA] 검사 결과 저장 실패 ({SAVE_FILE}): {_e.Message}");
            }
        }

        /// <summary>
        /// 이번 에디터 실행에서 처음 부르면, 메모리에 결과가 없을 때 마지막으로 저장한 결과를 읽어 온다.
        /// (검사 창을 열 때 부른다. 도메인 리로드 뒤에는 메모리 결과가 그대로 있으므로 읽지 않는다)
        /// </summary>
        public void EnsureLoaded()
        {
            if (true == diskLoaded) return;
            diskLoaded = true;

            if (issues.Count > 0 || unbound.Count > 0 || coveredKeys.Count > 0 || captures.Count > 0) return;
            if (false == File.Exists(SAVE_FILE)) return;

            LocQAStoreFile _file = null;
            try
            {
                _file = JsonUtility.FromJson<LocQAStoreFile>(File.ReadAllText(SAVE_FILE, Encoding.UTF8));
            }
            catch (Exception _e)
            {
                Debug.LogWarning($"[LocalizationQA] 지난 검사 결과를 읽지 못했습니다 ({SAVE_FILE}): {_e.Message}");
            }
            if (null == _file) return;

            issues = null != _file.issues ? _file.issues : new List<LocQAIssue>();
            issues.RemoveAll(i => null == i);
            for (int i = 0; i < issues.Count; i++) issues[i].target = null;
            unbound = null != _file.unbound ? _file.unbound : new List<LocQAUnbound>();
            coveredKeys = null != _file.coveredKeys ? _file.coveredKeys : new List<string>();
            captures = null != _file.captures ? _file.captures : new List<LocQACapture>();
            ambiguous = null != _file.ambiguous ? _file.ambiguous : new List<LocQAAmbiguous>();
            prefabSummary = _file.prefabSummary ?? string.Empty;
            stringSummary = _file.stringSummary ?? string.Empty;
            playSummary = _file.playSummary ?? string.Empty;
            playLanguageMask = _file.playLanguageMask;
            prefabLanguageMask = _file.prefabLanguageMask;
            stringLanguageMask = _file.stringLanguageMask;

            if (_file.droppedIssues > 0)
            {
                Debug.LogWarning($"[LocalizationQA] 지난 검사 결과가 상한({MAX_SAVED_ISSUES}건)을 넘어 {_file.droppedIssues}건은 저장되지 않았습니다.");
            }

            coveredSet = null;
            sourceIssueLines = null;
            version++;
            Changed?.Invoke();
        }

        // //검사한 언어
        public void MarkChecked(LocQASource _source, Language _lang)
        {
            SetCheckedMask(_source, CheckedMaskOf(_source) | (1 << (int)_lang));
        }

        public void SetCheckedMask(LocQASource _source, int _mask)
        {
            switch (_source)
            {
                case LocQASource.Play: playLanguageMask = _mask; break;
                case LocQASource.Prefab: prefabLanguageMask = _mask; break;
                default: stringLanguageMask = _mask; break;
            }
        }

        public int CheckedMaskOf(LocQASource _source)
        {
            switch (_source)
            {
                case LocQASource.Play: return playLanguageMask;
                case LocQASource.Prefab: return prefabLanguageMask;
                default: return stringLanguageMask;
            }
        }

        /// <summary>출처 필터(-1이면 전부)에 해당하는 출처들에서 한 번이라도 검사한 언어</summary>
        public int CheckedMask(int _sourceFilter)
        {
            if (_sourceFilter >= 0) return CheckedMaskOf((LocQASource)_sourceFilter);
            return playLanguageMask | prefabLanguageMask | stringLanguageMask;
        }

        // //모호한 문구
        /// <summary>같은 문구가 여러 키에 있어 연결하지 못한 텍스트를 한 번만 기록한다. 새로 기록했으면 true.</summary>
        public bool AddAmbiguous(string _text, List<LocQAEntry> _candidates, string _location)
        {
            for (int i = 0; i < ambiguous.Count; i++)
            {
                if (ambiguous[i].text == _text) return false;
            }
            if (ambiguous.Count >= MAX_AMBIGUOUS) return false;

            List<string> _ids = new List<string>(_candidates.Count);
            for (int i = 0; i < _candidates.Count; i++) _ids.Add(_candidates[i].id);
            ambiguous.Add(new LocQAAmbiguous { text = _text, candidates = string.Join(", ", _ids), location = _location });
            return true;
        }

        private HashSet<string> CoveredSet
        {
            get
            {
                if (null == coveredSet) coveredSet = new HashSet<string>(coveredKeys, StringComparer.Ordinal);
                return coveredSet;
            }
        }

        public void NotifyChanged()
        {
            version++;
            sourceIssueLines = null;
            MarkDirty();
            Changed?.Invoke();
        }

        public void Cover(string _id)
        {
            if (string.IsNullOrEmpty(_id)) return;
            if (true == CoveredSet.Add(_id)) coveredKeys.Add(_id);
        }

        public bool IsCovered(string _id) => CoveredSet.Contains(_id);

        public void ClearCoverage()
        {
            coveredKeys.Clear();
            coveredSet = null;
        }

        /// <summary>
        /// 같은 오브젝트가 원문(한국어)에서도 같은 종류의 문제를 갖는지.
        /// 자동 줄바꿈은 원문보다 줄 수가 늘어난 경우만 로컬라이징 문제로 본다.
        /// </summary>
        public bool IsAlsoInSource(LocQAIssue _issue)
        {
            if (LocQALanguages.SOURCE == _issue.language || LocQASource.String == _issue.source) return false;

            if (null == sourceIssueLines)
            {
                sourceIssueLines = new Dictionary<string, int>(256, StringComparer.Ordinal);
                for (int i = 0; i < issues.Count; i++)
                {
                    LocQAIssue _src = issues[i];
                    if (LocQALanguages.SOURCE != _src.language) continue;

                    string _key = SourceKey(_src);
                    sourceIssueLines.TryGetValue(_key, out int _lines);
                    sourceIssueLines[_key] = Mathf.Max(_lines, _src.lineCount);
                }
            }

            if (false == sourceIssueLines.TryGetValue(SourceKey(_issue), out int _sourceLines)) return false;
            if (LocQAKind.AutoWrap == _issue.kind) return _issue.lineCount <= _sourceLines;
            return true;
        }

        private static string SourceKey(LocQAIssue _issue) => (int)_issue.source + "|" + (int)_issue.kind + "|" + _issue.ObjectKey;

        public void ClearAll()
        {
            issues.Clear();
            unbound.Clear();
            captures.Clear();
            ambiguous.Clear();
            ClearCoverage();
            prefabSummary = stringSummary = playSummary = string.Empty;
            playLanguageMask = prefabLanguageMask = stringLanguageMask = 0;
            NotifyChanged();
        }

        public void Clear(LocQASource _source)
        {
            issues.RemoveAll(i => i.source == _source);
            SetCheckedMask(_source, 0);
            if (LocQASource.Prefab == _source)
            {
                unbound.Clear();
                prefabSummary = string.Empty;
            }
            else if (LocQASource.Play == _source)
            {
                captures.Clear();
                ambiguous.Clear();
                playSummary = string.Empty;
            }
            else
            {
                stringSummary = string.Empty;
            }
            NotifyChanged();
        }
    }

    // //알고 있는 문제
    [Serializable]
    internal sealed class LocQAKnownIssuesFile
    {
        public List<string> keys = new List<string>();
    }

    /// <summary>
    /// 사람이 "알고 있음"(오탐이거나 일부러 그렇게 둔 것)으로 표시한 자동 검사 결과. 팀이 함께 쓰도록 저장소의 JSON에 둔다.
    /// 키는 LocQAIssue.KnownKey라 다시 검사해도 같은 문제는 같은 키로 나와 표시가 유지된다.
    /// </summary>
    internal static class LocQAKnownIssues
    {
        public const string FILE = "Assets/Scripts/Editor/Localization/LocalizationQA/Review/KnownIssues.json";

        private static HashSet<string> keys;
        private static DateTime loadedStamp;

        /// <summary>표시가 바뀔 때마다 오른다. (목록 필터를 다시 만들 때 비교)</summary>
        public static int Version { get; private set; }

        public static int Count => Keys.Count;

        private static HashSet<string> Keys
        {
            get
            {
                if (null == keys) Load();
                return keys;
            }
        }

        public static bool IsKnown(LocQAIssue _issue) => null != _issue && Keys.Contains(_issue.KnownKey);

        public static void SetKnown(LocQAIssue _issue, bool _known)
        {
            if (null == _issue) return;
            bool _changed = true == _known ? Keys.Add(_issue.KnownKey) : Keys.Remove(_issue.KnownKey);
            if (false == _changed) return;
            Save();
            Version++;
        }

        /// <summary>디스크의 파일이 바뀌었으면(git pull 등) 다시 읽는다.</summary>
        public static void Refresh()
        {
            if (null == keys) return;
            if (Stamp() == loadedStamp) return;
            Load();
            Version++;
        }

        private static DateTime Stamp() => true == File.Exists(FILE) ? File.GetLastWriteTimeUtc(FILE) : DateTime.MinValue;

        private static void Load()
        {
            keys = new HashSet<string>(StringComparer.Ordinal);
            loadedStamp = Stamp();
            if (false == File.Exists(FILE)) return;

            try
            {
                LocQAKnownIssuesFile _file = JsonUtility.FromJson<LocQAKnownIssuesFile>(File.ReadAllText(FILE, Encoding.UTF8));
                if (null != _file && null != _file.keys)
                {
                    for (int i = 0; i < _file.keys.Count; i++)
                    {
                        if (false == string.IsNullOrEmpty(_file.keys[i])) keys.Add(_file.keys[i]);
                    }
                }
            }
            catch (Exception _e)
            {
                Debug.LogError($"[LocalizationQA] {FILE} 읽기 실패: {_e.Message}");
            }
        }

        private static void Save()
        {
            LocQAKnownIssuesFile _file = new LocQAKnownIssuesFile { keys = new List<string>(keys) };
            _file.keys.Sort(StringComparer.Ordinal);   // 병합 충돌이 덜 나도록 순서를 고정한다.
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FILE));
                File.WriteAllText(FILE, JsonUtility.ToJson(_file, true), new UTF8Encoding(false));
                loadedStamp = Stamp();
            }
            catch (Exception _e)
            {
                Debug.LogError($"[LocalizationQA] {FILE} 저장 실패: {_e.Message}");
            }
        }
    }

    // //계층 경로
    internal static class LocQAPaths
    {
        private static readonly Regex IndexedSegment = new Regex(@"^(.*)\[(\d+)\]$", RegexOptions.Compiled);

        /// <summary>root 아래 경로. root가 null이면 씬 최상위부터. 같은 이름의 형제가 있으면 "이름[n]"으로 구분한다.</summary>
        public static string GetPath(Transform _target, Transform _root)
        {
            List<string> _parts = new List<string>(8);
            for (Transform _cur = _target; null != _cur && _cur != _root; _cur = _cur.parent)
            {
                _parts.Add(Segment(_cur));
            }
            _parts.Reverse();
            return string.Join("/", _parts);
        }

        private static string Segment(Transform _t)
        {
            Transform _parent = _t.parent;
            if (null == _parent) return _t.name;

            int _same = 0;
            int _index = 0;
            for (int i = 0; i < _parent.childCount; i++)
            {
                Transform _child = _parent.GetChild(i);
                if (_child.name != _t.name) continue;
                if (_child == _t) _index = _same;
                _same++;
            }
            return _same > 1 ? _t.name + "[" + _index + "]" : _t.name;
        }

        public static Transform Find(Transform _root, string _path)
        {
            if (null == _root) return null;
            if (string.IsNullOrEmpty(_path)) return _root;

            Transform _cur = _root;
            string[] _parts = _path.Split('/');
            for (int p = 0; p < _parts.Length && null != _cur; p++)
            {
                string _name = _parts[p];
                int _wanted = 0;
                Match _match = IndexedSegment.Match(_name);
                if (true == _match.Success)
                {
                    _name = _match.Groups[1].Value;
                    _wanted = int.Parse(_match.Groups[2].Value);
                }

                Transform _next = null;
                int _seen = 0;
                for (int i = 0; i < _cur.childCount; i++)
                {
                    Transform _child = _cur.GetChild(i);
                    if (_child.name != _name) continue;
                    if (_seen == _wanted) { _next = _child; break; }
                    _seen++;
                }

                // "[n]"이 실제 이름의 일부였던 경우를 위해 원래 이름으로 한 번 더 찾는다.
                if (null == _next && true == _match.Success) _next = _cur.Find(_parts[p]);
                _cur = _next;
            }
            return _cur;
        }

        public static string ShortLocation(string _location)
        {
            if (string.IsNullOrEmpty(_location)) return string.Empty;
            int _slash = _location.LastIndexOf('/');
            string _name = _slash >= 0 ? _location.Substring(_slash + 1) : _location;
            if (_name.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) _name = _name.Substring(0, _name.Length - 7);
            return _name;
        }
    }
}
