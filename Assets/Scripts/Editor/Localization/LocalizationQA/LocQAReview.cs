using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LocalizationQA
{
    // //검수 데이터
    internal enum LocQAReviewState
    {
        None = 0,
        Ok = 1,
        Ng = 2
    }

    /// <summary>
    /// 검수 항목 하나 = "UI 텍스트 칸(슬롯)" × "그 칸에 들어가는 문구(키)".
    ///
    /// 슬롯은 텍스트가 원래 정의된 프리팹 기준으로 잡는다. 옵션 행(OPT_Selector)처럼 여러 화면에
    /// 중첩되어 쓰이는 프리팹의 텍스트를 화면마다 따로 검수하지 않게 하기 위해서다.
    /// 그리는 화면(컨텍스트)은 그 문구가 실제로 쓰이는 화면으로 둔다.
    /// (같은 "FPS" 제목이라도 옵션 창 안에 넣어 그려야 실제와 같은 폭으로 보인다)
    /// contextDepth는 그 화면의 적합도 점수로, 낮을수록 좋다. UIView가 붙은 화면 프리팹이면 0점부터,
    /// 부품 프리팹이면 1000점부터 시작하고 중첩이 한 단계 깊을 때마다 1점씩 더한다.
    /// </summary>
    [Serializable]
    internal sealed class LocQAReviewItem
    {
        public string slotGuid;
        public string slotPath;
        public string contextGuid;
        public string contextPath;
        public int contextDepth;
        public string entryId;
        public string source;   // 자동 / 플레이 / 수동 / 코드분석

        // 코드가 문구에 숫자·태그를 붙여 표시하는 칸의 모양. "{text}" 자리에 문구가 들어간다.
        // 예) "{text} : 1 / 5" (툴팁 레벨), "<COLOR=FFD800><WAVE>{text}</WAVE></COLOR>" (최대 레벨 비용)
        // 비어 있으면 문구만 그대로 넣는다.
        public string template;

        // 문구의 {0}, {1} … 자리에 넣을 견본 값. "|"로 구분한다. 예) "5" (처치 수 1~10 구간), "12|30|42"
        // 비어 있으면 설정의 기본 견본 값(999)을 넣는다.
        public string samples;

        // 그리던 화면이 잠시 없어져 원래 부품에서 그리도록 옮겼을 때의 원래 화면. 화면이 돌아오면 되돌린다.
        public string homeGuid;
        public string homePath;
        public int homeDepth;

        public string Key => slotGuid + "|" + slotPath + "|" + entryId;
        public string SlotKey => slotGuid + "|" + slotPath;
    }

    /// <summary>문구가 하나도 연결되지 않은 텍스트 칸. 사람이 문구를 연결하거나 "번역 대상 아님"으로 표시해야 한다.</summary>
    [Serializable]
    internal sealed class LocQAReviewSlot
    {
        public string slotGuid;
        public string slotPath;
        public string contextGuid;
        public string contextPath;
        public int contextDepth;
        public string defaultText;
        public bool ignored;

        // 그리던 화면이 잠시 없어져 원래 부품에서 그리도록 옮겼을 때의 원래 화면. 화면이 돌아오면 되돌린다.
        public string homeGuid;
        public string homePath;
        public int homeDepth;

        public string SlotKey => slotGuid + "|" + slotPath;
    }

    /// <summary>게임에서 실제로 쓰이지 않는 문구. 검수할 칸이 없으므로 "연결 안 된 문구" 집계에서 뺀다.</summary>
    [Serializable]
    internal sealed class LocQAUnusedEntry
    {
        public string entryId;
        public string reason;
    }

    [Serializable]
    internal sealed class LocQAReviewItemsFile
    {
        public List<LocQAReviewItem> items = new List<LocQAReviewItem>();
        public List<LocQAReviewSlot> slots = new List<LocQAReviewSlot>();
        // 사람이나 코드 분석이 "이 칸에는 이 문구가 안 나온다"고 뺀 항목. 자동 추론이 같은 연결을 되살리지 않게 기억한다.
        public List<string> rejected = new List<string>();
        public List<LocQAUnusedEntry> unused = new List<LocQAUnusedEntry>();
    }

    /// <summary>없어진 프리팹·칸 정리 결과. (LocQAReviewData.PruneMissing)</summary>
    internal sealed class LocQAPruneReport
    {
        public readonly List<string> removedItems = new List<string>(); // "프리팹 / 칸 경로 · 키"
        public int removedSlots;    // 문구가 연결되지 않은 칸 기록
        public int removedMarks;    // 지워지는 연결에 걸려 있던 판정(언어별) 수
        public int moved;           // 그리던 화면에서 빠져 원본 프리팹에서 그리게 된 칸
        public int restored;        // 원래 그리던 화면이 돌아와 되돌린 칸
        public int homeCleared;     // 다른 화면으로 바뀌어 원래 화면 기억만 지운 칸 (알림에는 안 띄움)

        public bool HasRemovals => removedItems.Count > 0 || removedSlots > 0;
    }

    [Serializable]
    internal sealed class LocQAReviewMark
    {
        public string item;
        public int state;
        public string hash;     // 판정할 때의 문구(와 표시 형식·견본 값). 바뀌면 다시 검수해야 한다.
        public string memo;
        public string by;
        public string at;
        public string text;     // 판정할 때의 문구. "번역 바뀜"일 때 지금 문구와 견주어 보여 준다.
        public string res;      // 판정할 때 보던 해상도 (예: 1920×1080)
    }

    [Serializable]
    internal sealed class LocQAReviewMarksFile
    {
        public string language;
        public List<LocQAReviewMark> marks = new List<LocQAReviewMark>();
    }

    /// <summary>
    /// 검수 목록과 판정 기록. 저장소에 커밋되는 JSON이다.
    /// 판정은 언어별 파일로 나눈다. 언어마다 검수자가 다른 경우가 많아, 한 파일에 모으면 병합 충돌이 잦기 때문이다.
    /// </summary>
    internal sealed class LocQAReviewData
    {
        public const string FOLDER = "Assets/Scripts/Editor/Localization/LocalizationQA/Review";
        private const string ITEMS_FILE = "Items.json";
        private const string REVIEWER_PREF = "LumberBoy.LocalizationQA.Reviewer";
        private const double AUTOSAVE_DELAY = 1.0;

        private static LocQAReviewData shared;

        public static LocQAReviewData Shared
        {
            get
            {
                if (null == shared) shared = Load();
                return shared;
            }
        }

        public static event Action Changed;

        private LocQAReviewItemsFile itemsFile = new LocQAReviewItemsFile();
        private readonly Dictionary<string, LocQAReviewItem> itemsByKey = new Dictionary<string, LocQAReviewItem>(1024, StringComparer.Ordinal);
        private readonly Dictionary<string, LocQAReviewSlot> slotsByKey = new Dictionary<string, LocQAReviewSlot>(256, StringComparer.Ordinal);
        private readonly HashSet<string> filledSlots = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> rejected = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> unusedReasons = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<Language, LocQAReviewMarksFile> markFiles = new Dictionary<Language, LocQAReviewMarksFile>();
        private readonly Dictionary<Language, Dictionary<string, LocQAReviewMark>> marks = new Dictionary<Language, Dictionary<string, LocQAReviewMark>>();
        private readonly HashSet<Language> dirtyLanguages = new HashSet<Language>();
        private bool itemsDirty;
        private double lastChange;

        public int Version { get; private set; }        // 판정까지 포함해 무엇이든 바뀌면 오른다
        public int ItemsVersion { get; private set; }   // 항목·칸 목록이 바뀔 때만 오른다
        public List<LocQAReviewItem> Items => itemsFile.items;
        public List<LocQAReviewSlot> Slots => itemsFile.slots;

        public static string Reviewer
        {
            get
            {
                string _name = EditorPrefs.GetString(REVIEWER_PREF, string.Empty);
                if (false == string.IsNullOrEmpty(_name)) return _name;
                _name = CloudProjectSettings.userName;
                if (string.IsNullOrEmpty(_name) || "anonymous" == _name) _name = Environment.UserName;
                return _name;
            }
            set => EditorPrefs.SetString(REVIEWER_PREF, value ?? string.Empty);
        }

        // //읽기·쓰기
        // 파일마다 마지막으로 읽거나 쓴 내용을 기억해 둔다(base). 저장할 때 디스크가 그 뒤 바뀌었으면(git pull 등)
        // 디스크 내용을 받아들이고, 이 편집기에서 base 이후 바꾼 것만 그 위에 다시 얹는다. (3자 병합)
        // 읽다가 실패한 파일(병합 충돌 표시 등)은 저장을 막는다. 빈 데이터로 원본을 덮어쓰지 않게 하기 위해서다.
        private string itemsBase;
        private readonly Dictionary<Language, string> marksBase = new Dictionary<Language, string>();
        private bool itemsBlocked;
        private readonly HashSet<Language> blockedLanguages = new HashSet<Language>();

        /// <summary>읽지 못해 저장을 멈춘 파일이 있으면 그 안내, 없으면 null</summary>
        public string BlockedMessage
        {
            get
            {
                if (false == itemsBlocked && 0 == blockedLanguages.Count) return null;
                List<string> _files = new List<string>(1 + blockedLanguages.Count);
                if (true == itemsBlocked) _files.Add(ITEMS_FILE);
                foreach (Language _lang in blockedLanguages) _files.Add(Path.GetFileName(MarksPath(_lang)));
                return $"{string.Join(", ", _files)} 파일을 읽지 못해 이 파일들의 저장을 멈췄습니다. (병합 충돌 표시 <<<<<<< 등)\n"
                    + "파일을 고치면 자동으로 다시 읽습니다. 그동안 이 파일들에 한 변경은 저장되지 않습니다.";
            }
        }

        private static LocQAReviewData Load()
        {
            LocQAReviewData _data = new LocQAReviewData();

            string _itemsText = ReadOrNull(ItemsPath);
            if (true == TryParseItems(_itemsText, out LocQAReviewItemsFile _items)) _data.itemsFile = _items;
            else
            {
                _data.itemsBlocked = true;
                Debug.LogError($"[LocalizationQA] {ItemsPath} 읽기 실패 — 파일을 고칠 때까지 저장하지 않습니다.");
            }
            _data.itemsBase = _itemsText;
            _data.RebuildIndex();

            for (int i = 0; i < LocQALanguages.All.Length; i++)
            {
                Language _lang = LocQALanguages.All[i];
                string _text = ReadOrNull(MarksPath(_lang));
                if (false == TryParseMarks(_text, _lang, out LocQAReviewMarksFile _marks))
                {
                    _data.blockedLanguages.Add(_lang);
                    Debug.LogError($"[LocalizationQA] {MarksPath(_lang)} 읽기 실패 — 파일을 고칠 때까지 저장하지 않습니다.");
                }
                _data.marksBase[_lang] = _text;
                _data.SetMarksFile(_lang, _marks);
            }

            EditorApplication.update -= AutoSave;
            EditorApplication.update += AutoSave;
            AssemblyReloadEvents.beforeAssemblyReload -= SaveShared;
            AssemblyReloadEvents.beforeAssemblyReload += SaveShared;
            EditorApplication.quitting -= SaveShared;
            EditorApplication.quitting += SaveShared;
            return _data;
        }

        private static string ItemsPath => Path.Combine(FOLDER, ITEMS_FILE);
        private static string MarksPath(Language _lang) => Path.Combine(FOLDER, "Marks_" + _lang + ".json");

        private static string ReadOrNull(string _path)
        {
            if (false == File.Exists(_path)) return null;
            try { return File.ReadAllText(_path, Encoding.UTF8); }
            catch (Exception _e)
            {
                Debug.LogWarning($"[LocalizationQA] {_path} 읽기 실패: {_e.Message}");
                return null;
            }
        }

        // git이 줄바꿈을 CRLF로 바꿔 받아도 같은 내용으로 본다.
        private static bool SameText(string _a, string _b)
        {
            if (null == _a || null == _b) return null == _a && null == _b;
            return string.Equals(_a.Replace("\r\n", "\n"), _b.Replace("\r\n", "\n"), StringComparison.Ordinal);
        }

        /// <summary>파일이 없거나 비었으면 빈 데이터로 성공, 내용이 깨졌으면 실패.</summary>
        private static bool TryParseItems(string _text, out LocQAReviewItemsFile _file)
        {
            _file = new LocQAReviewItemsFile();
            if (false == string.IsNullOrWhiteSpace(_text))
            {
                try
                {
                    LocQAReviewItemsFile _parsed = JsonUtility.FromJson<LocQAReviewItemsFile>(_text);
                    if (null == _parsed) return false;
                    _file = _parsed;
                }
                catch (Exception)
                {
                    return false;
                }
            }
            if (null == _file.items) _file.items = new List<LocQAReviewItem>();
            if (null == _file.slots) _file.slots = new List<LocQAReviewSlot>();
            if (null == _file.rejected) _file.rejected = new List<string>();
            if (null == _file.unused) _file.unused = new List<LocQAUnusedEntry>();
            return true;
        }

        private static bool TryParseMarks(string _text, Language _lang, out LocQAReviewMarksFile _file)
        {
            _file = new LocQAReviewMarksFile();
            bool _ok = true;
            if (false == string.IsNullOrWhiteSpace(_text))
            {
                try
                {
                    LocQAReviewMarksFile _parsed = JsonUtility.FromJson<LocQAReviewMarksFile>(_text);
                    if (null == _parsed) _ok = false;
                    else _file = _parsed;
                }
                catch (Exception)
                {
                    _ok = false;
                }
            }
            if (null == _file.marks) _file.marks = new List<LocQAReviewMark>();
            _file.language = _lang.ToString();
            return _ok;
        }

        private void SetMarksFile(Language _lang, LocQAReviewMarksFile _file)
        {
            Dictionary<string, LocQAReviewMark> _map = new Dictionary<string, LocQAReviewMark>(_file.marks.Count, StringComparer.Ordinal);
            for (int m = 0; m < _file.marks.Count; m++) _map[_file.marks[m].item] = _file.marks[m];
            markFiles[_lang] = _file;
            marks[_lang] = _map;
        }

        private static void AutoSave()
        {
            if (null == shared) return;
            if (false == shared.itemsDirty && 0 == shared.dirtyLanguages.Count) return;
            if (EditorApplication.timeSinceStartup - shared.lastChange < AUTOSAVE_DELAY) return;
            shared.SaveNow();
        }

        private static void SaveShared()
        {
            shared?.SaveNow();
        }

        /// <summary>바꾼 것을 저장한다. 디스크가 그 사이 바뀌었으면 합친 뒤 저장한다.</summary>
        public void SaveNow()
        {
            if (false == itemsDirty && 0 == dirtyLanguages.Count) return;
            Sync();
        }

        /// <summary>
        /// 디스크와 맞춘다. 디스크가 바뀐 파일은 받아들이고(바꾼 게 있으면 그 위에 얹어 저장), 바꾼 것만 있는 파일은 저장한다.
        /// 검수 폴더의 JSON이 다시 가져와질 때(git pull) 자동으로 불린다.
        /// </summary>
        public void Sync()
        {
            Directory.CreateDirectory(FOLDER);
            UTF8Encoding _utf8 = new UTF8Encoding(false);
            bool _fromDisk = false;
            int _conflicts = 0;

            // 항목
            string _disk = ReadOrNull(ItemsPath);
            if (true == itemsBlocked)
            {
                // 파일이 고쳐졌으면 디스크 내용으로 다시 시작한다. (막혀 있는 동안 메모리는 빈 데이터에서 시작했으므로 얹지 않는다)
                if (false == SameText(_disk, itemsBase) && true == TryParseItems(_disk, out LocQAReviewItemsFile _fixed))
                {
                    itemsFile = _fixed;
                    itemsBase = _disk;
                    itemsBlocked = false;
                    _fromDisk = true;
                    RebuildIndex();
                }
                else
                {
                    itemsBase = _disk;
                }
                itemsDirty = false;
            }
            else if (false == SameText(_disk, itemsBase))
            {
                if (false == TryParseItems(_disk, out LocQAReviewItemsFile _theirs))
                {
                    itemsBlocked = true;
                    itemsBase = _disk;
                    itemsDirty = false;
                    Debug.LogError($"[LocalizationQA] {ItemsPath}가 밖에서 바뀌었는데 읽을 수 없습니다 — 파일을 고칠 때까지 저장하지 않습니다.");
                }
                else
                {
                    if (true == itemsDirty)
                    {
                        TryParseItems(itemsBase, out LocQAReviewItemsFile _base);
                        itemsFile = MergeItems(_base, _theirs, itemsFile, ref _conflicts);
                    }
                    else
                    {
                        itemsFile = _theirs;
                    }
                    itemsBase = _disk;
                    _fromDisk = true;
                    RebuildIndex();
                }
            }
            if (true == itemsDirty && false == itemsBlocked)
            {
                itemsFile.items.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
                itemsFile.slots.Sort((a, b) => string.CompareOrdinal(a.SlotKey, b.SlotKey));
                string _text = EmptyHomeFields.Replace(JsonUtility.ToJson(itemsFile, true), string.Empty);   // 옮긴 적 없는 칸은 원래 화면 기억을 적지 않는다
                File.WriteAllText(ItemsPath, _text, _utf8);
                itemsBase = _text;
                itemsDirty = false;
            }

            // 판정 (언어별)
            for (int i = 0; i < LocQALanguages.All.Length; i++)
            {
                Language _lang = LocQALanguages.All[i];
                bool _dirty = dirtyLanguages.Contains(_lang);
                string _marksDisk = ReadOrNull(MarksPath(_lang));
                marksBase.TryGetValue(_lang, out string _marksBase);

                if (true == blockedLanguages.Contains(_lang))
                {
                    if (false == SameText(_marksDisk, _marksBase) && true == TryParseMarks(_marksDisk, _lang, out LocQAReviewMarksFile _fixed))
                    {
                        SetMarksFile(_lang, _fixed);
                        blockedLanguages.Remove(_lang);
                        _fromDisk = true;
                    }
                    marksBase[_lang] = _marksDisk;
                    dirtyLanguages.Remove(_lang);
                    continue;
                }

                if (false == SameText(_marksDisk, _marksBase))
                {
                    if (false == TryParseMarks(_marksDisk, _lang, out LocQAReviewMarksFile _theirs))
                    {
                        blockedLanguages.Add(_lang);
                        marksBase[_lang] = _marksDisk;
                        dirtyLanguages.Remove(_lang);
                        Debug.LogError($"[LocalizationQA] {MarksPath(_lang)}가 밖에서 바뀌었는데 읽을 수 없습니다 — 파일을 고칠 때까지 저장하지 않습니다.");
                        continue;
                    }
                    if (true == _dirty)
                    {
                        TryParseMarks(_marksBase, _lang, out LocQAReviewMarksFile _base);
                        _theirs.marks = MergeList(_base.marks, _theirs.marks, markFiles[_lang].marks, m => m.item, ref _conflicts);
                    }
                    SetMarksFile(_lang, _theirs);
                    marksBase[_lang] = _marksDisk;
                    _fromDisk = true;
                }

                if (true == _dirty)
                {
                    LocQAReviewMarksFile _file = markFiles[_lang];
                    _file.marks.Sort((a, b) => string.CompareOrdinal(a.item, b.item));
                    // 판정 당시 문구·해상도가 없는 판정(예전 판정)은 빈 칸을 적지 않는다. (판정 하나 바꿀 때 파일 전체가 바뀌지 않게)
                    string _text = EmptyMarkFields.Replace(JsonUtility.ToJson(_file, true), string.Empty);
                    File.WriteAllText(MarksPath(_lang), _text, _utf8);
                    marksBase[_lang] = _text;
                }
            }
            dirtyLanguages.Clear();

            if (_conflicts > 0) Debug.LogWarning($"[LocalizationQA] 다른 사람의 변경과 같은 항목을 바꾼 곳 {_conflicts}개는 이 편집기의 변경을 남겼습니다.");
            if (true == _fromDisk)
            {
                Version++;
                ItemsVersion++;
                Changed?.Invoke();
            }
        }

        private static readonly Regex EmptyHomeFields = new Regex(@",\r?\n[ \t]*""(?:homeGuid|homePath)"": """"|,\r?\n[ \t]*""homeDepth"": 0(?=\r?\n)", RegexOptions.Compiled);
        private static readonly Regex EmptyMarkFields = new Regex(@",\r?\n[ \t]*""(?:text|res)"": """"", RegexOptions.Compiled);

        private static LocQAReviewItemsFile MergeItems(LocQAReviewItemsFile _base, LocQAReviewItemsFile _theirs, LocQAReviewItemsFile _mine, ref int _conflicts)
        {
            LocQAReviewItemsFile _result = new LocQAReviewItemsFile
            {
                items = MergeList(_base.items, _theirs.items, _mine.items, i => i.Key, ref _conflicts),
                slots = MergeList(_base.slots, _theirs.slots, _mine.slots, s => s.SlotKey, ref _conflicts),
                unused = MergeList(_base.unused, _theirs.unused, _mine.unused, u => u.entryId, ref _conflicts)
            };

            // 문자열 목록: 디스크 + (내가 더한 것) − (내가 뺀 것)
            HashSet<string> _baseSet = new HashSet<string>(_base.rejected, StringComparer.Ordinal);
            HashSet<string> _mineSet = new HashSet<string>(_mine.rejected, StringComparer.Ordinal);
            HashSet<string> _rejected = new HashSet<string>(_theirs.rejected, StringComparer.Ordinal);
            foreach (string _key in _mineSet) if (false == _baseSet.Contains(_key)) _rejected.Add(_key);
            foreach (string _key in _baseSet) if (false == _mineSet.Contains(_key)) _rejected.Remove(_key);
            _result.rejected = new List<string>(_rejected);
            _result.rejected.Sort(StringComparer.Ordinal);
            return _result;
        }

        /// <summary>
        /// 키별 3자 병합. 디스크(theirs)를 바탕으로, base에서 내(mine)가 바꾸거나 더하거나 뺀 키만 내 것으로 바꾼다.
        /// 같은 키를 양쪽이 다르게 바꿨으면 내 것을 남기고 충돌로 센다. 결과에는 가능한 한 내 인스턴스를 그대로 쓴다. (창이 쥔 참조 유지)
        /// </summary>
        private static List<T> MergeList<T>(List<T> _base, List<T> _theirs, List<T> _mine, Func<T, string> _keyOf, ref int _conflicts) where T : class
        {
            Dictionary<string, T> _b = ToMap(_base, _keyOf);
            Dictionary<string, T> _t = ToMap(_theirs, _keyOf);
            Dictionary<string, T> _m = ToMap(_mine, _keyOf);
            Dictionary<string, T> _result = new Dictionary<string, T>(_t, StringComparer.Ordinal);

            HashSet<string> _keys = new HashSet<string>(_b.Keys, StringComparer.Ordinal);
            _keys.UnionWith(_m.Keys);
            foreach (string _key in _keys)
            {
                _b.TryGetValue(_key, out T _bv);
                _m.TryGetValue(_key, out T _mv);
                if (true == SameValue(_bv, _mv)) continue;   // 내가 건드리지 않은 키

                _t.TryGetValue(_key, out T _tv);
                if (false == SameValue(_tv, _bv) && false == SameValue(_tv, _mv)) _conflicts++;
                if (null == _mv) _result.Remove(_key);
                else _result[_key] = _mv;
            }

            List<T> _list = new List<T>(_result.Count);
            foreach (KeyValuePair<string, T> _pair in _result)
            {
                _list.Add(true == _m.TryGetValue(_pair.Key, out T _mine2) && true == SameValue(_mine2, _pair.Value) ? _mine2 : _pair.Value);
            }
            return _list;
        }

        private static Dictionary<string, T> ToMap<T>(List<T> _list, Func<T, string> _keyOf) where T : class
        {
            Dictionary<string, T> _map = new Dictionary<string, T>(null != _list ? _list.Count : 0, StringComparer.Ordinal);
            if (null == _list) return _map;
            for (int i = 0; i < _list.Count; i++)
            {
                if (null != _list[i]) _map[_keyOf(_list[i]) ?? string.Empty] = _list[i];
            }
            return _map;
        }

        private static bool SameValue<T>(T _a, T _b) where T : class
        {
            if (null == _a || null == _b) return null == _a && null == _b;
            return ReferenceEquals(_a, _b) || JsonUtility.ToJson(_a) == JsonUtility.ToJson(_b);
        }

        /// <summary>검수 폴더 JSON이 다시 가져와졌을 때(git pull 등). 이미 불러온 데이터가 있을 때만 맞춘다.</summary>
        public static void OnReviewFilesImported()
        {
            shared?.Sync();
        }

        /// <summary>디스크에서 다시 읽는다. (git pull로 다른 사람의 판정을 받은 뒤)</summary>
        public static void Reload()
        {
            shared?.SaveNow();
            shared = null;
            Changed?.Invoke();
        }

        private void RebuildIndex()
        {
            itemsByKey.Clear();
            filledSlots.Clear();
            for (int i = 0; i < itemsFile.items.Count; i++)
            {
                itemsByKey[itemsFile.items[i].Key] = itemsFile.items[i];
                filledSlots.Add(itemsFile.items[i].SlotKey);
            }
            slotsByKey.Clear();
            for (int i = 0; i < itemsFile.slots.Count; i++) slotsByKey[itemsFile.slots[i].SlotKey] = itemsFile.slots[i];

            rejected.Clear();
            for (int i = 0; i < itemsFile.rejected.Count; i++) rejected.Add(itemsFile.rejected[i]);

            unusedReasons.Clear();
            for (int i = 0; i < itemsFile.unused.Count; i++) unusedReasons[itemsFile.unused[i].entryId] = itemsFile.unused[i].reason;
        }

        /// <summary>게임에서 쓰이지 않는 문구면 그 사유, 아니면 null</summary>
        public string UnusedReason(string _entryId)
        {
            if (string.IsNullOrEmpty(_entryId)) return null;
            unusedReasons.TryGetValue(_entryId, out string _reason);
            return _reason;
        }

        public void SetUnused(string _entryId, string _reason)
        {
            itemsFile.unused.RemoveAll(u => u.entryId == _entryId);
            unusedReasons.Remove(_entryId);
            if (null != _reason)
            {
                itemsFile.unused.Add(new LocQAUnusedEntry { entryId = _entryId, reason = _reason });
                unusedReasons[_entryId] = _reason;
            }
            Touch(true);
        }

        private void Touch(bool _items)
        {
            if (true == _items)
            {
                itemsDirty = true;
                ItemsVersion++;
            }
            lastChange = EditorApplication.timeSinceStartup;
            Version++;
            Changed?.Invoke();
        }

        // //항목
        public LocQAReviewItem Find(string _key)
        {
            if (string.IsNullOrEmpty(_key)) return null;
            itemsByKey.TryGetValue(_key, out LocQAReviewItem _item);
            return _item;
        }

        public bool IsSlotFilled(string _slotKey) => filledSlots.Contains(_slotKey);

        /// <summary>
        /// 항목을 추가한다. 이미 있으면 더 가까운 화면(중첩이 얕은 프리팹)에서 발견된 경우에만 그릴 화면을 바꾼다.
        /// 사람이 직접 추가한 항목의 화면은 건드리지 않는다.
        /// </summary>
        public bool AddOrImprove(string _slotGuid, string _slotPath, string _contextGuid, string _contextPath, int _depth, string _entryId, string _source, string _template = null)
        {
            if (string.IsNullOrEmpty(_entryId)) return false;

            string _key = _slotGuid + "|" + _slotPath + "|" + _entryId;
            bool _isGuess = "자동" == _source || "플레이" == _source;

            // 추론(자동·플레이)은 사람이나 코드 분석이 뺀 연결, 번역 대상 아님으로 표시한 칸을 되살리지 않는다.
            if (true == _isGuess && false == itemsByKey.ContainsKey(_key))
            {
                if (true == rejected.Contains(_key)) return false;
                if (true == slotsByKey.TryGetValue(_slotGuid + "|" + _slotPath, out LocQAReviewSlot _ignoredSlot) && true == _ignoredSlot.ignored) return false;
            }
            if (false == _isGuess && true == rejected.Remove(_key)) itemsFile.rejected.Remove(_key);

            if (true == itemsByKey.TryGetValue(_key, out LocQAReviewItem _existing))
            {
                bool _changed = false;

                // 플레이에서 실제로 본 위치는 점수가 같아도 우선한다. (같은 부품이 화면에 여러 개 있을 때 실제 자리)
                bool _better = _depth < _existing.contextDepth
                    || ("플레이" == _source && "플레이" != _existing.source && _depth <= _existing.contextDepth);
                if ("수동" != _existing.source && true == _better)
                {
                    _existing.contextGuid = _contextGuid;
                    _existing.contextPath = _contextPath;
                    _existing.contextDepth = _depth;
                    _changed = true;
                }
                if (false == string.IsNullOrEmpty(_template) && string.IsNullOrEmpty(_existing.template))
                {
                    _existing.template = _template;
                    _changed = true;
                }

                if (true == _changed) Touch(true);
                return _changed;
            }

            // 같은 칸이 더 알맞은 화면 안에서 발견된 적이 있으면 그 화면에서 그린다. (부품 단독보다 실제 화면 안)
            if (true == slotsByKey.TryGetValue(_slotGuid + "|" + _slotPath, out LocQAReviewSlot _slotRecord) && _slotRecord.contextDepth < _depth)
            {
                _contextGuid = _slotRecord.contextGuid;
                _contextPath = _slotRecord.contextPath;
                _depth = _slotRecord.contextDepth;
            }

            LocQAReviewItem _item = new LocQAReviewItem
            {
                slotGuid = _slotGuid,
                slotPath = _slotPath,
                contextGuid = _contextGuid,
                contextPath = _contextPath,
                contextDepth = _depth,
                entryId = _entryId,
                source = _source,
                template = _template ?? string.Empty
            };
            itemsFile.items.Add(_item);
            itemsByKey[_key] = _item;
            filledSlots.Add(_item.SlotKey);
            Touch(true);
            return true;
        }

        /// <summary>사람이 목록에서 뺀 연결. 자동 추론이 되살리지 않도록 기억해 둔다.</summary>
        public void Remove(LocQAReviewItem _item)
        {
            RemoveInternal(_item, true);
        }

        // //없어진 키 (번역 파일에서 지웠거나 이름을 바꾼 키)

        /// <summary>번역 파일에 없는 키를 가리키는 연결</summary>
        public List<LocQAReviewItem> StaleItems(LocQAStringTable _table)
        {
            List<LocQAReviewItem> _stale = new List<LocQAReviewItem>();
            for (int i = 0; i < itemsFile.items.Count; i++)
            {
                if (null == _table.Find(itemsFile.items[i].entryId)) _stale.Add(itemsFile.items[i]);
            }
            return _stale;
        }

        /// <summary>미사용 표시 · 뺀 연결 기록 중 번역 파일에 없는 키를 가리키는 것의 수. _apply면 지운다.</summary>
        public int StaleNotes(LocQAStringTable _table, bool _apply)
        {
            int _count = 0;
            for (int i = itemsFile.unused.Count - 1; i >= 0; i--)
            {
                if (null != _table.Find(itemsFile.unused[i].entryId)) continue;
                _count++;
                if (false == _apply) continue;
                unusedReasons.Remove(itemsFile.unused[i].entryId);
                itemsFile.unused.RemoveAt(i);
            }
            for (int i = itemsFile.rejected.Count - 1; i >= 0; i--)
            {
                string _key = itemsFile.rejected[i];
                if (null != _table.Find(_key.Substring(_key.LastIndexOf('|') + 1))) continue;
                _count++;
                if (false == _apply) continue;
                rejected.Remove(_key);
                itemsFile.rejected.RemoveAt(i);
            }
            if (true == _apply && _count > 0) Touch(true);
            return _count;
        }

        /// <summary>그 연결의 언어별 판정</summary>
        public List<KeyValuePair<Language, LocQAReviewMark>> MarksOf(LocQAReviewItem _item)
        {
            List<KeyValuePair<Language, LocQAReviewMark>> _list = new List<KeyValuePair<Language, LocQAReviewMark>>();
            if (null == _item) return _list;
            foreach (KeyValuePair<Language, Dictionary<string, LocQAReviewMark>> _pair in marks)
            {
                if (true == _pair.Value.TryGetValue(_item.Key, out LocQAReviewMark _mark)) _list.Add(new KeyValuePair<Language, LocQAReviewMark>(_pair.Key, _mark));
            }
            return _list;
        }

        /// <summary>
        /// 연결을 새 키(들)로 옮긴다. 화면 · 표시 형식 · 견본 값 · 판정을 그대로 가져간다. (키 하나가 단계별 여러 키로 나뉜 경우 각각에)
        /// 판정은 판정할 때의 문구를 함께 기억하므로, 새 키의 번역이 다르면 '변경됨'으로 다시 검수하게 된다.
        /// </summary>
        public void Retarget(LocQAReviewItem _item, IList<string> _entryIds)
        {
            if (null == _item || null == _entryIds || 0 == _entryIds.Count) return;
            List<KeyValuePair<Language, LocQAReviewMark>> _marks = MarksOf(_item);

            for (int i = 0; i < _entryIds.Count; i++)
            {
                string _key = _item.slotGuid + "|" + _item.slotPath + "|" + _entryIds[i];
                if (_key == _item.Key) continue;
                if (false == itemsByKey.ContainsKey(_key))
                {
                    LocQAReviewItem _moved = new LocQAReviewItem
                    {
                        slotGuid = _item.slotGuid,
                        slotPath = _item.slotPath,
                        contextGuid = _item.contextGuid,
                        contextPath = _item.contextPath,
                        contextDepth = _item.contextDepth,
                        entryId = _entryIds[i],
                        source = _item.source,
                        template = _item.template ?? string.Empty,
                        samples = _item.samples ?? string.Empty,
                        homeGuid = _item.homeGuid,
                        homePath = _item.homePath,
                        homeDepth = _item.homeDepth,
                    };
                    itemsFile.items.Add(_moved);
                    itemsByKey[_key] = _moved;
                    filledSlots.Add(_moved.SlotKey);
                }
                if (true == rejected.Remove(_key)) itemsFile.rejected.Remove(_key);

                for (int m = 0; m < _marks.Count; m++)
                {
                    Dictionary<string, LocQAReviewMark> _map = marks[_marks[m].Key];
                    if (true == _map.ContainsKey(_key)) continue;
                    LocQAReviewMark _old = _marks[m].Value;
                    LocQAReviewMark _copy = new LocQAReviewMark { item = _key, state = _old.state, hash = _old.hash, memo = _old.memo, by = _old.by, at = _old.at, text = _old.text, res = _old.res };
                    _map[_key] = _copy;
                    markFiles[_marks[m].Key].marks.Add(_copy);
                    dirtyLanguages.Add(_marks[m].Key);
                }
            }
            RemoveInternal(_item, false);
        }

        /// <summary>없어진 키의 연결을 판정과 함께 지운다. (뺀 연결로 기억하지 않는다)</summary>
        public void Forget(LocQAReviewItem _item)
        {
            RemoveInternal(_item, false);
        }

        private void RemoveInternal(LocQAReviewItem _item, bool _reject)
        {
            if (null == _item || false == itemsFile.items.Remove(_item)) return;
            itemsByKey.Remove(_item.Key);
            if (true == _reject && true == rejected.Add(_item.Key)) itemsFile.rejected.Add(_item.Key);

            filledSlots.Clear();
            for (int i = 0; i < itemsFile.items.Count; i++) filledSlots.Add(itemsFile.items[i].SlotKey);

            foreach (KeyValuePair<Language, Dictionary<string, LocQAReviewMark>> _pair in marks)
            {
                if (false == _pair.Value.TryGetValue(_item.Key, out LocQAReviewMark _mark)) continue;
                _pair.Value.Remove(_item.Key);
                markFiles[_pair.Key].marks.Remove(_mark);
                dirtyLanguages.Add(_pair.Key);
            }
            Touch(true);
        }

        /// <summary>
        /// 지워졌거나 구조가 바뀐 프리팹을 기록에 반영한다. (목록 갱신·다시 읽기 때)
        ///  - 칸이 원래 정의된 프리팹이나 그 안의 텍스트 오브젝트가 없어졌으면 그 칸의 문구 연결(과 판정)·칸 기록을 지운다.
        ///  - 칸은 그대로인데 그리던 화면에서 빠졌으면 칸의 원본 프리팹에서 그리도록 옮긴다. (목록 갱신이 더 알맞은 화면을 다시 찾는다)
        /// </summary>
        /// <param name="_apply">false면 바꾸지 않고 무엇이 바뀔지만 알려준다.</param>
        /// <param name="_remove">false면 지우기와 화면 옮기기를 모두 미룬다. ('그대로 두기' — 프리팹을 잠시 옮기거나 지운 중) 원래 화면 되돌리기는 한다.</param>
        public LocQAPruneReport PruneMissing(bool _apply, bool _remove = true)
        {
            LocQAPruneReport _report = new LocQAPruneReport();
            Dictionary<string, GameObject> _prefabs = new Dictionary<string, GameObject>(StringComparer.Ordinal);
            bool _changed = false;

            for (int i = itemsFile.items.Count - 1; i >= 0; i--)
            {
                LocQAReviewItem _item = itemsFile.items[i];
                // 게임이 코드로만 만드는 칸(대지역 해금 조건 등)은 프리팹에 없어도 지우지 않는다. 그릴 때 LocQAHosting이 만든다.
                if (true == LocQAHosting.IsRuntimeOnlySlot(_item.slotGuid, _item.slotPath)) continue;
                TMP_Text _slotText = TextAt(_prefabs, _item.slotGuid, _item.slotPath);
                if (null == _slotText)
                {
                    _report.removedItems.Add($"{PrefabName(_item.slotGuid)} / {_item.slotPath} · {_item.entryId}");
                    foreach (Dictionary<string, LocQAReviewMark> _map in marks.Values)
                    {
                        if (true == _map.ContainsKey(_item.Key)) _report.removedMarks++;
                    }
                    if (true == _apply && true == _remove)
                    {
                        RemoveInternal(_item, false);
                        _changed = true;
                    }
                    continue;
                }

                if (true == RestoreHome(_prefabs, _item.slotGuid, _item.slotPath, ref _item.contextGuid, ref _item.contextPath, ref _item.contextDepth, ref _item.homeGuid, ref _item.homePath, ref _item.homeDepth, _apply, _report))
                {
                    _changed |= _apply;
                    continue;
                }
                if (null != TextAt(_prefabs, _item.contextGuid, _item.contextPath)) continue;
                _report.moved++;
                // '그대로 두기'(프리팹을 잠시 옮기거나 지운 중)면 화면 옮기기도 미룬다.
                if (false == _apply || false == _remove) continue;
                MoveToSlot(_slotText, _item.slotGuid, _item.slotPath, ref _item.contextGuid, ref _item.contextPath, ref _item.contextDepth, ref _item.homeGuid, ref _item.homePath, ref _item.homeDepth);
                _changed = true;
            }

            for (int i = itemsFile.slots.Count - 1; i >= 0; i--)
            {
                LocQAReviewSlot _slot = itemsFile.slots[i];
                if (true == LocQAHosting.IsRuntimeOnlySlot(_slot.slotGuid, _slot.slotPath)) continue;
                TMP_Text _slotText = TextAt(_prefabs, _slot.slotGuid, _slot.slotPath);
                if (null == _slotText)
                {
                    _report.removedSlots++;
                    if (true == _apply && true == _remove)
                    {
                        itemsFile.slots.RemoveAt(i);
                        slotsByKey.Remove(_slot.SlotKey);
                        _changed = true;
                    }
                    continue;
                }

                if (true == RestoreHome(_prefabs, _slot.slotGuid, _slot.slotPath, ref _slot.contextGuid, ref _slot.contextPath, ref _slot.contextDepth, ref _slot.homeGuid, ref _slot.homePath, ref _slot.homeDepth, _apply, _report))
                {
                    _changed |= _apply;
                    continue;
                }
                if (null != TextAt(_prefabs, _slot.contextGuid, _slot.contextPath)) continue;
                _report.moved++;
                if (false == _apply || false == _remove) continue;
                MoveToSlot(_slotText, _slot.slotGuid, _slot.slotPath, ref _slot.contextGuid, ref _slot.contextPath, ref _slot.contextDepth, ref _slot.homeGuid, ref _slot.homePath, ref _slot.homeDepth);
                _changed = true;
            }

            if (true == _changed || _report.homeCleared > 0) Touch(true);
            return _report;
        }

        // 그리던 화면에서 빠진 칸을 칸의 원본 프리팹에서 그리게 옮긴다. 원래 화면은 기억해 두었다가 돌아오면 되돌린다.
        // (사람이 지정한 화면·플레이에서 찾은 화면이 잠깐 깨진 프리팹 때문에 영영 바뀌지 않게)
        private static void MoveToSlot(TMP_Text _slotText, string _slotGuid, string _slotPath, ref string _contextGuid, ref string _contextPath, ref int _contextDepth, ref string _homeGuid, ref string _homePath, ref int _homeDepth)
        {
            if (string.IsNullOrEmpty(_homeGuid))
            {
                _homeGuid = _contextGuid;
                _homePath = _contextPath;
                _homeDepth = _contextDepth;
            }
            _contextGuid = _slotGuid;
            _contextPath = _slotPath;
            _contextDepth = LocQAReviewCollector.ContextScore(_slotText.transform.root.gameObject, _slotText.transform);
        }

        // 옮겨 둔 칸의 원래 화면이 돌아왔으면 되돌린다. 그 사이 다른 화면으로 바뀌었으면(목록 갱신이 더 알맞은 화면을 찾음) 기억만 지운다.
        private static bool RestoreHome(Dictionary<string, GameObject> _prefabs, string _slotGuid, string _slotPath, ref string _contextGuid, ref string _contextPath, ref int _contextDepth, ref string _homeGuid, ref string _homePath, ref int _homeDepth, bool _apply, LocQAPruneReport _report)
        {
            if (string.IsNullOrEmpty(_homeGuid)) return false;
            bool _stillMoved = _contextGuid == _slotGuid && _contextPath == _slotPath;
            if (false == _stillMoved)
            {
                if (true == _apply)
                {
                    _homeGuid = string.Empty;
                    _homePath = string.Empty;
                    _homeDepth = 0;
                    _report.homeCleared++;
                }
                return false;
            }
            if (null == TextAt(_prefabs, _homeGuid, _homePath)) return false;

            _report.restored++;
            if (false == _apply) return true;
            _contextGuid = _homeGuid;
            _contextPath = _homePath;
            _contextDepth = _homeDepth;
            _homeGuid = string.Empty;
            _homePath = string.Empty;
            _homeDepth = 0;
            return true;
        }

        private static TMP_Text TextAt(Dictionary<string, GameObject> _cache, string _guid, string _path)
        {
            if (string.IsNullOrEmpty(_guid)) return null;
            if (false == _cache.TryGetValue(_guid, out GameObject _prefab))
            {
                string _assetPath = AssetDatabase.GUIDToAssetPath(_guid);
                _prefab = string.IsNullOrEmpty(_assetPath) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(_assetPath);
                _cache.Add(_guid, _prefab);
            }
            if (null == _prefab) return null;

            Transform _target = LocQAPaths.Find(_prefab.transform, _path);
            return null != _target ? _target.GetComponent<TMP_Text>() : null;
        }

        private static string PrefabName(string _guid)
        {
            string _assetPath = AssetDatabase.GUIDToAssetPath(_guid);
            return string.IsNullOrEmpty(_assetPath) || false == File.Exists(_assetPath) ? "(지워진 프리팹)" : Path.GetFileNameWithoutExtension(_assetPath);
        }

        public void AddOrUpdateSlot(string _slotGuid, string _slotPath, string _contextGuid, string _contextPath, int _depth, string _defaultText)
        {
            string _key = _slotGuid + "|" + _slotPath;
            if (true == slotsByKey.TryGetValue(_key, out LocQAReviewSlot _existing))
            {
                if (_depth >= _existing.contextDepth) return;
                _existing.contextGuid = _contextGuid;
                _existing.contextPath = _contextPath;
                _existing.contextDepth = _depth;
                _existing.defaultText = _defaultText;
                PropagateSlotContext(_existing);
                Touch(true);
                return;
            }

            LocQAReviewSlot _slot = new LocQAReviewSlot
            {
                slotGuid = _slotGuid,
                slotPath = _slotPath,
                contextGuid = _contextGuid,
                contextPath = _contextPath,
                contextDepth = _depth,
                defaultText = _defaultText
            };
            itemsFile.slots.Add(_slot);
            slotsByKey[_key] = _slot;
            PropagateSlotContext(_slot);
            Touch(true);
        }

        /// <summary>칸이 더 알맞은 화면에서 발견되면, 이미 있는 그 칸의 문구들도 그 화면에서 그리도록 옮긴다. (사람이 정한 것은 제외)</summary>
        private void PropagateSlotContext(LocQAReviewSlot _slot)
        {
            for (int i = 0; i < itemsFile.items.Count; i++)
            {
                LocQAReviewItem _item = itemsFile.items[i];
                if (_item.SlotKey != _slot.SlotKey || "수동" == _item.source || _item.contextDepth <= _slot.contextDepth) continue;
                _item.contextGuid = _slot.contextGuid;
                _item.contextPath = _slot.contextPath;
                _item.contextDepth = _slot.contextDepth;
            }
        }

        public LocQAReviewSlot FindSlot(string _slotKey)
        {
            slotsByKey.TryGetValue(_slotKey, out LocQAReviewSlot _slot);
            return _slot;
        }

        public void SetSamples(LocQAReviewItem _item, string _samples)
        {
            if (null == _item) return;
            string _value = _samples ?? string.Empty;
            if (_item.samples == _value) return;
            _item.samples = _value;
            Touch(true);
        }

        public void SetTemplate(LocQAReviewItem _item, string _template)
        {
            if (null == _item) return;
            string _value = _template ?? string.Empty;
            if (_item.template == _value) return;
            _item.template = _value;
            Touch(true);
        }

        public void SetSlotIgnored(LocQAReviewSlot _slot, bool _ignored)
        {
            if (null == _slot || _slot.ignored == _ignored) return;
            _slot.ignored = _ignored;
            Touch(true);
        }

        // //판정
        public LocQAReviewMark GetMark(LocQAReviewItem _item, Language _lang)
        {
            if (null == _item) return null;
            marks[_lang].TryGetValue(_item.Key, out LocQAReviewMark _mark);
            return _mark;
        }

        /// <param name="_text">판정할 때 본 문구 (번역 바뀜 비교용). null이면 예전 값을 둔다.</param>
        /// <param name="_res">판정할 때 보던 해상도. null이면 예전 값을 둔다.</param>
        public void SetMark(LocQAReviewItem _item, Language _lang, LocQAReviewState _state, string _hash, string _memo, string _text = null, string _res = null)
        {
            if (null == _item) return;

            Dictionary<string, LocQAReviewMark> _map = marks[_lang];
            _map.TryGetValue(_item.Key, out LocQAReviewMark _mark);

            if (LocQAReviewState.None == _state && string.IsNullOrEmpty(_memo))
            {
                if (null == _mark) return;
                _map.Remove(_item.Key);
                markFiles[_lang].marks.Remove(_mark);
            }
            else
            {
                if (null == _mark)
                {
                    _mark = new LocQAReviewMark { item = _item.Key };
                    _map[_item.Key] = _mark;
                    markFiles[_lang].marks.Add(_mark);
                }
                _mark.state = (int)_state;
                _mark.hash = _hash;
                _mark.memo = _memo ?? string.Empty;
                _mark.by = Reviewer;
                _mark.at = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                if (null != _text) _mark.text = _text;
                if (null != _res) _mark.res = _res;
            }

            dirtyLanguages.Add(_lang);
            Touch(false);
        }

        /// <summary>판정을 그 전 모습 그대로 되돌린다. (되돌리기) _snapshot이 null이면 판정이 없던 것으로.</summary>
        public void RestoreMark(string _itemKey, Language _lang, LocQAReviewMark _snapshot)
        {
            if (string.IsNullOrEmpty(_itemKey) || false == marks.TryGetValue(_lang, out Dictionary<string, LocQAReviewMark> _map)) return;
            if (true == _map.TryGetValue(_itemKey, out LocQAReviewMark _current))
            {
                _map.Remove(_itemKey);
                markFiles[_lang].marks.Remove(_current);
            }
            if (null != _snapshot)
            {
                LocQAReviewMark _copy = CloneMark(_snapshot);
                _copy.item = _itemKey;
                _map[_itemKey] = _copy;
                markFiles[_lang].marks.Add(_copy);
            }
            dirtyLanguages.Add(_lang);
            Touch(false);
        }

        public static LocQAReviewMark CloneMark(LocQAReviewMark _mark)
        {
            if (null == _mark) return null;
            return new LocQAReviewMark { item = _mark.item, state = _mark.state, hash = _mark.hash, memo = _mark.memo, by = _mark.by, at = _mark.at, text = _mark.text, res = _mark.res };
        }

        /// <summary>판정이 지금 문구에 대해 유효한지까지 따진 상태. 번역(이나 표시 형식·견본 값)이 바뀌었으면 "변경됨"으로 본다.</summary>
        public EffectiveState GetEffective(LocQAReviewItem _item, Language _lang, string _currentHash)
        {
            LocQAReviewMark _mark = GetMark(_item, _lang);
            if (null == _mark || LocQAReviewState.None == (LocQAReviewState)_mark.state) return EffectiveState.Todo;
            if (_mark.hash != _currentHash)
            {
                // 문구만 보던 예전 해시로 남은 판정은 문구가 같으면 유효로 본다. (도입 때 기존 판정이 모두 "바뀜"이 되지 않게)
                // 판정을 고쳐 쓰지는 않는다. 창을 열기만 해도 판정 파일이 바뀌거나, 병합 때 다른 사람의 판정을 덮지 않게 하기 위해서다.
                // 다시 판정하면 그때 새 해시로 남는다.
                if (null == _currentHash || null == _mark.hash || _mark.hash.IndexOf('~') >= 0 || false == _currentHash.StartsWith(_mark.hash + "~", StringComparison.Ordinal))
                {
                    return EffectiveState.Changed;
                }
            }
            return LocQAReviewState.Ok == (LocQAReviewState)_mark.state ? EffectiveState.Ok : EffectiveState.Ng;
        }

        private static readonly Regex KeyRef = new Regex(@"\{key:([^}|]+)", RegexOptions.Compiled);

        /// <summary>
        /// 판정 해시. 문구 해시에, 표시 형식·견본 값이 있으면 그것과 그 안에서 끌어온 다른 문구까지 묶어 "문구~모양" 꼴로 붙인다.
        /// 표시 형식·견본 값이 없는 항목은 예전처럼 문구 해시만이다.
        /// </summary>
        public static string ItemHash(LocQAReviewItem _item, LocQAEntry _entry, Language _lang, LocQAStringTable _table)
        {
            string _hash = null != _entry ? Hash(LocQALanguages.Resolve(_entry.data, _lang)) : string.Empty;
            if (null == _item || (string.IsNullOrEmpty(_item.template) && string.IsNullOrEmpty(_item.samples))) return _hash;

            StringBuilder _sb = new StringBuilder();
            _sb.Append(_item.template).Append('\u0001').Append(_item.samples);
            string _all = (_item.template ?? string.Empty) + "\u0001" + (_item.samples ?? string.Empty);
            foreach (Match _m in KeyRef.Matches(_all))
            {
                LocQAEntry _ref = null != _table ? _table.Find(_m.Groups[1].Value.Trim()) : null;
                if (null != _ref) _sb.Append('\u0001').Append(LocQALanguages.Resolve(_ref.data, _lang));
            }
            return _hash + "~" + Hash(_sb.ToString());
        }

        /// <summary>판정 해시에서 문구 부분만 (표시 형식·견본 값 부분을 뗀 것)</summary>
        public static string TextHashPart(string _hash)
        {
            if (string.IsNullOrEmpty(_hash)) return _hash;
            int _at = _hash.IndexOf('~');
            return _at < 0 ? _hash : _hash.Substring(0, _at);
        }

        public enum EffectiveState
        {
            Todo,
            Ok,
            Ng,
            Changed
        }

        public static string Hash(string _text)
        {
            string _s = LocQAStringTable.Normalize(_text);
            uint _h = 2166136261;
            for (int i = 0; i < _s.Length; i++)
            {
                _h ^= _s[i];
                _h *= 16777619;
            }
            return _h.ToString("x8");
        }
    }

    // //검수 목록 수집
    internal static class LocQAReviewCollector
    {
        private static Dictionary<string, List<string>> prefabIndex;
        private sealed class RuntimeSlot
        {
            public string contextGuid;
            public string contextPath;
            public int depth;
            public string slotGuid;
            public string slotPath;
            public readonly HashSet<string> recorded = new HashSet<string>(StringComparer.Ordinal);
        }

        // 자동 수집은 0.5초마다 화면 전체를 훑으므로, 텍스트별 원본 위치 찾기 결과를 기억해 둔다. (못 찾은 것도 null로)
        private static readonly Dictionary<TMP_Text, RuntimeSlot> runtimeCache = new Dictionary<TMP_Text, RuntimeSlot>();

        /// <summary>
        /// UI 프리팹을 훑어 텍스트 칸과 거기 들어갈 문구를 모은다. (프리팹 기본 문구로 추론되는 것 + 사람이 지정한 것)
        /// 프리팹을 수정하지 않고 에셋을 읽기만 한다.
        /// </summary>
        /// <returns>알림에 띄울 결과 (특성 DB 동기화). 바뀐 것이 없으면 null</returns>
        public static string CollectFromPrefabs(LocQASettings _settings)
        {
            string _folder = LocQAFolders.Main(_settings.prefabFolder, "Assets/Prefabs/UI");
            if (false == AssetDatabase.IsValidFolder(_folder))
            {
                EditorUtility.DisplayDialog("Localization QA", $"폴더를 찾을 수 없습니다: {_folder}", "확인");
                return null;
            }
            GameObject _abilityTooltip = null;
            string _abilityTooltipGuid = null;

            LocQAReviewData _data = LocQAReviewData.Shared;
            LocQAStringTable _table = LocQAStringTable.Load();
            LocQABindingSet _bindings = LocQABindingSet.Load();
            string[] _guids = AssetDatabase.FindAssets("t:Prefab", LocQAFolders.Get(_settings.prefabFolder, "Assets/Prefabs/UI"));

            try
            {
                for (int p = 0; p < _guids.Length; p++)
                {
                    string _path = AssetDatabase.GUIDToAssetPath(_guids[p]);
                    if (true == EditorUtility.DisplayCancelableProgressBar("Localization QA · 검수 목록 갱신", _path, (float)p / _guids.Length)) break;

                    GameObject _prefab = AssetDatabase.LoadAssetAtPath<GameObject>(_path);
                    if (null == _prefab || null == _prefab.GetComponentInChildren<TMP_Text>(true)) continue;
                    if (null == _abilityTooltip && null != _prefab.GetComponent<AbilityToolTip>())
                    {
                        _abilityTooltip = _prefab;
                        _abilityTooltipGuid = _guids[p];
                    }

                    // 에셋을 읽기만 하므로 인스턴스를 만들지 않는다.
                    List<LocQATextRecord> _records = LocQAPrefabScanner.BuildRecords(_prefab, _guids[p], _prefab.name, _table, _bindings);
                    for (int r = 0; r < _records.Count; r++)
                    {
                        LocQATextRecord _rec = _records[r];
                        if (false == GetSlot(_rec.text, out string _slotGuid, out string _slotPath)) continue;
                        int _depth = ContextScore(_prefab, _rec.text.transform);

                        if (true == _rec.ignored) continue;

                        // 모든 칸을 기록해 둔다. (문구가 연결된 칸은 목록에서 숨겨지고, 연결이 모두 빠지면 다시 "연결 필요"로 드러난다)
                        _data.AddOrUpdateSlot(_slotGuid, _slotPath, _guids[p], _rec.path, _depth, _rec.text.text);
                        if (null != _rec.entry)
                        {
                            _data.AddOrImprove(_slotGuid, _slotPath, _guids[p], _rec.path, _depth, _rec.entry.id, "자동");
                        }
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            // 특성 툴팁 칸은 데모 · 정식 노드 데이터를 따라 연결한다.
            string _note = null;
            if (null != _abilityTooltip)
            {
                LocQAAbilityTooltip.SyncReport _sync = LocQAAbilityTooltip.Sync(_data, _table, _abilityTooltip, _abilityTooltipGuid);
                List<string> _parts = new List<string>(4);
                if (_sync.added > 0) _parts.Add($"특성 문구 {_sync.added}개 연결");
                if (_sync.markedUnused > 0) _parts.Add($"노드가 안 쓰는 특성 문구 {_sync.markedUnused}개 미사용 표시");
                if (_sync.revived > 0) _parts.Add($"다시 쓰이는 특성 문구 {_sync.revived}개 미사용 해제");
                if (_sync.missingNames.Count > 0)
                {
                    _parts.Add($"이름 문구가 없는 특성 노드 {_sync.missingNames.Count}개");
                    Debug.LogWarning($"[LocalizationQA] 이름 문구(nameLocId)가 AbilityUI에 없는 특성 노드: {string.Join(", ", _sync.missingNames)}");
                }
                if (_parts.Count > 0) _note = string.Join(" · ", _parts);
            }
            _data.SaveNow();
            return _note;
        }

        /// <summary>텍스트가 원래 정의된 프리팹과 그 안의 경로. (중첩 프리팹이면 가장 안쪽 원본)</summary>
        public static bool GetSlot(TMP_Text _text, out string _guid, out string _path)
        {
            _guid = null;
            _path = null;
            if (null == _text) return false;

            TMP_Text _source = null;
            if (true == PrefabUtility.IsPartOfPrefabInstance(_text)) _source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(_text);
            if (null == _source) _source = _text;

            string _assetPath = AssetDatabase.GetAssetPath(_source);
            if (string.IsNullOrEmpty(_assetPath)) return false;

            _guid = AssetDatabase.AssetPathToGUID(_assetPath);
            _path = LocQAPaths.GetPath(_source.transform, _source.transform.root);
            return true;
        }

        /// <summary>그 화면에서 그리기에 얼마나 알맞은지. 낮을수록 좋다. (UIView 화면 우선, 그다음 중첩이 얕은 순)</summary>
        public static int ContextScore(GameObject _contextRoot, Transform _text)
        {
            int _score = null != _contextRoot.GetComponent<UIView>() ? 0 : 1000;
            return _score + NestingDepth(_text, _contextRoot.transform);
        }

        private static int NestingDepth(Transform _from, Transform _root)
        {
            int _depth = 0;
            for (Transform _t = _from; null != _t && _t != _root; _t = _t.parent)
            {
                if (true == PrefabUtility.IsAnyPrefabInstanceRoot(_t.gameObject)) _depth++;
            }
            return _depth;
        }

        /// <summary>
        /// 플레이 중 화면에 나온 문구를 그 텍스트 칸의 검수 항목으로 기록한다.
        /// 런타임에 생성된 오브젝트는 프리팹 연결이 없으므로, 조상 오브젝트 이름으로 원본 프리팹을 찾아 경로를 맞춘다.
        /// </summary>
        public static void Observe(TMP_Text _text, LocQAEntry _entry, string _prefabFolder, string _template = null)
        {
            if (null == _text || null == _entry) return;

            if (false == runtimeCache.TryGetValue(_text, out RuntimeSlot _slot))
            {
                _slot = null;
                if (true == ResolveRuntime(_text, _prefabFolder, out string _contextGuid, out string _contextPath, out TMP_Text _assetText)
                    && true == GetSlot(_assetText, out string _slotGuid, out string _slotPath))
                {
                    _slot = new RuntimeSlot
                    {
                        contextGuid = _contextGuid,
                        contextPath = _contextPath,
                        depth = ContextScore(_assetText.transform.root.gameObject, _assetText.transform),
                        slotGuid = _slotGuid,
                        slotPath = _slotPath
                    };
                }
                runtimeCache[_text] = _slot;
            }

            if (null == _slot || false == _slot.recorded.Add(_entry.id)) return;
            LocQAReviewData.Shared.AddOrImprove(_slot.slotGuid, _slot.slotPath, _slot.contextGuid, _slot.contextPath, _slot.depth, _entry.id, "플레이", _template);
        }

        private static bool ResolveRuntime(TMP_Text _text, string _prefabFolder, out string _contextGuid, out string _contextPath, out TMP_Text _assetText)
        {
            _contextGuid = null;
            _contextPath = null;
            _assetText = null;

            if (null == prefabIndex) BuildPrefabIndex(_prefabFolder);

            // 조상 중 이름이 프리팹과 같은 곳을 모두 따져, 가장 알맞은 화면(UIView 화면 우선)을 고른다.
            // 키 가이드 줄이면 KeyGuideRow 단독보다 그것이 들어 있는 TentUI 화면이 낫다.
            int _bestScore = int.MaxValue;
            for (Transform _ancestor = _text.transform; null != _ancestor; _ancestor = _ancestor.parent)
            {
                string _name = CleanName(_ancestor.name);
                if (false == prefabIndex.TryGetValue(_name, out List<string> _candidates)) continue;

                string _relative = LocQAPaths.GetPath(_text.transform, _ancestor);
                for (int i = 0; i < _candidates.Count; i++)
                {
                    GameObject _prefab = AssetDatabase.LoadAssetAtPath<GameObject>(_candidates[i]);
                    if (null == _prefab) continue;

                    Transform _found = LocQAPaths.Find(_prefab.transform, _relative);
                    if (null == _found || false == _found.TryGetComponent(out TMP_Text _foundText)) continue;

                    int _score = ContextScore(_prefab, _found);
                    if (_score >= _bestScore) continue;

                    _bestScore = _score;
                    _contextGuid = AssetDatabase.AssetPathToGUID(_candidates[i]);
                    _contextPath = _relative;
                    _assetText = _foundText;
                }
            }
            return null != _assetText;
        }

        private static string CleanName(string _name)
        {
            string _clean = _name.Replace("(Clone)", string.Empty).Trim();
            if (_clean.EndsWith("_Instance", StringComparison.Ordinal)) _clean = _clean.Substring(0, _clean.Length - 9);
            return _clean;
        }

        private static void BuildPrefabIndex(string _prefabFolder)
        {
            prefabIndex = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            string[] _folders = LocQAFolders.Get(_prefabFolder, "Assets/Prefabs");
            if (0 == _folders.Length) return;

            string[] _guids = AssetDatabase.FindAssets("t:Prefab", _folders);
            for (int i = 0; i < _guids.Length; i++)
            {
                string _path = AssetDatabase.GUIDToAssetPath(_guids[i]);
                string _name = Path.GetFileNameWithoutExtension(_path);
                if (false == prefabIndex.TryGetValue(_name, out List<string> _list))
                {
                    _list = new List<string>(1);
                    prefabIndex.Add(_name, _list);
                }
                _list.Add(_path);
            }
        }

        [InitializeOnLoadMethod]
        private static void ResetOnPlayModeChange()
        {
            EditorApplication.playModeStateChanged += _ =>
            {
                prefabIndex = null;
                runtimeCache.Clear();
            };
        }
    }

    // //화면(UIView) 묶음
    /// <summary>
    /// 부품 프리팹이 어느 화면(UIView가 붙은 프리팹)에 속하는지. 화면 프리팹이 참조하는 프리팹(중첩·직렬화 필드 모두)을
    /// 그 화면의 부품으로 본다. 예) TentUI 화면 → ToolTip, KeyGuideRow, MoneyPanel
    /// </summary>
    internal static class LocQAScreenIndex
    {
        public const string UNKNOWN_SCREEN = "";

        private static Dictionary<string, List<string>> screensOf;
        private static readonly List<string> Unknown = new List<string> { UNKNOWN_SCREEN };

        public static void Invalidate()
        {
            screensOf = null;
            itemScreensCache.Clear();
        }

        private static readonly Dictionary<string, List<string>> itemScreensCache = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        /// <summary>
        /// 칸이 보이는 모든 화면. 그리는 화면뿐 아니라 칸이 원래 정의된 프리팹을 쓰는 화면도 합친다.
        /// (옵션 창은 ESC 메뉴와 메인 메뉴 양쪽에 들어 있으므로 두 화면 모두에서 보여야 한다)
        /// </summary>
        public static List<string> ScreensOfSlot(string _contextGuid, string _slotGuid, string _prefabFolder)
        {
            if (null == screensOf) itemScreensCache.Clear();
            string _key = _contextGuid + "|" + _slotGuid;
            if (true == itemScreensCache.TryGetValue(_key, out List<string> _cached) && null != screensOf) return _cached;

            List<string> _result = new List<string>(ScreensOf(_contextGuid, _prefabFolder));
            List<string> _fromSlot = ScreensOf(_slotGuid, _prefabFolder);
            for (int i = 0; i < _fromSlot.Count; i++)
            {
                if (false == _result.Contains(_fromSlot[i])) _result.Add(_fromSlot[i]);
            }
            // 어느 화면인지 알 수 있으면 "미확인" 묶음에는 넣지 않는다.
            if (_result.Count > 1) _result.Remove(UNKNOWN_SCREEN);

            itemScreensCache[_key] = _result;
            return _result;
        }

        public static List<string> ScreensOf(string _contextGuid, string _prefabFolder)
        {
            if (null == screensOf) Build(_prefabFolder);
            return true == screensOf.TryGetValue(_contextGuid, out List<string> _list) && _list.Count > 0 ? _list : Unknown;
        }

        private static void Build(string _prefabFolder)
        {
            screensOf = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            string[] _folders = LocQAFolders.Get(_prefabFolder, "Assets/Prefabs/UI");
            if (0 == _folders.Length) return;

            string[] _guids = AssetDatabase.FindAssets("t:Prefab", _folders);
            for (int i = 0; i < _guids.Length; i++)
            {
                string _path = AssetDatabase.GUIDToAssetPath(_guids[i]);
                GameObject _prefab = AssetDatabase.LoadAssetAtPath<GameObject>(_path);
                if (null == _prefab || null == _prefab.GetComponent<UIView>()) continue;

                Add(_guids[i], _guids[i]);
                string[] _deps = AssetDatabase.GetDependencies(_path, true);
                for (int d = 0; d < _deps.Length; d++)
                {
                    if (false == _deps[d].EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) || _deps[d] == _path) continue;
                    Add(AssetDatabase.AssetPathToGUID(_deps[d]), _guids[i]);
                }
            }
        }

        private static void Add(string _component, string _screen)
        {
            if (false == screensOf.TryGetValue(_component, out List<string> _list))
            {
                _list = new List<string>(2);
                screensOf.Add(_component, _list);
            }
            if (false == _list.Contains(_screen)) _list.Add(_screen);
        }
    }

    // //언어별 화면 렌더링
    internal sealed class LocQAReviewCell
    {
        public Language language;
        public string text;
        public string hash;
        public bool fallback;       // 번역이 없어 다른 언어(영어·스페인어) 문구가 대신 나오는 칸
        public bool invisible;      // 그렸지만 글자가 화면에 나타나지 않은 칸 (가려짐·잘림 등). 검수할 수 없으므로 표시한다.
        public Texture2D full;
        public Texture2D crop;
        public Rect fullBoxUv;
        public Rect fullGlyphUv;
        public Rect cropBoxUv;
        public Rect cropGlyphUv;
        public readonly List<KeyValuePair<LocQAKind, string>> findings = new List<KeyValuePair<LocQAKind, string>>(2);

        public void Release()
        {
            if (null != full) UnityEngine.Object.DestroyImmediate(full);
            if (null != crop) UnityEngine.Object.DestroyImmediate(crop);
            full = null;
            crop = null;
        }
    }

    /// <summary>검수 화면 하나를 그려 달라는 요청. (어느 화면의 어느 칸에 어떤 문구를 어떤 모양으로)</summary>
    internal struct LocQARenderRequest
    {
        public string contextGuid;
        public string contextPath;
        public LocQAEntry entry;        // null이면 프리팹 기본 문구 그대로(폰트만 언어별로)
        public string template;
        public string samples;

        public static LocQARenderRequest From(LocQAReviewItem _item, LocQAEntry _entry)
        {
            return new LocQARenderRequest
            {
                contextGuid = _item.contextGuid,
                contextPath = _item.contextPath,
                entry = _entry,
                template = _item.template,
                samples = _item.samples
            };
        }

        public static LocQARenderRequest From(LocQAReviewSlot _slot)
        {
            return new LocQARenderRequest { contextGuid = _slot.contextGuid, contextPath = _slot.contextPath };
        }
    }

    /// <summary>
    /// 검수 화면을 그리는 작업 단위. 화면 프리팹을 프리뷰 씬에 한 번 띄워 두고, 칸·문구·언어만 바꿔 가며 계속 찍는다.
    /// 언어별 검수에서 같은 화면(툴팁 등)의 문구 수백 개를 차례로 그릴 때, 매번 프리팹을 새로 띄우지 않기 위해서다.
    /// 한 번 그릴 때 바꾼 상태(켠 오브젝트, 투명도, 위치)는 다음 그리기 전에 모두 되돌린다.
    /// </summary>
    internal sealed class LocQARenderSession : IDisposable
    {
        private const float CROP_PAD = 24f;
        private const float MIN_CROP_W = 200f;
        private const float MIN_CROP_H = 80f;

        private readonly LocQASettings settings;
        private readonly LocQAStringTable table;
        private readonly LocQABindingSet bindings;
        private readonly LocQAFontResolver fonts;
        private readonly LocQAStage stage;
        // 검수 대상이 아닌 주변 칸을 채울 문구 후보
        private readonly Dictionary<string, List<string>> entriesAtPath = new Dictionary<string, List<string>>(StringComparer.Ordinal); // 화면|경로 → 그 자리에 기록된 문구들
        private readonly Dictionary<string, List<string>> entriesOfSlot = new Dictionary<string, List<string>>(StringComparer.Ordinal); // 칸 → 연결된 문구들

        private string contextGuid;
        private GameObject instance;
        // 등장 연출 훅이 오브젝트를 옮기기 전의 경로 → 오브젝트. 칸 경로는 프리팹 기준이므로 이것으로 찾는다.
        private readonly Dictionary<string, Transform> pathMap = new Dictionary<string, Transform>(StringComparer.Ordinal);
        private Vector3 instanceOrigin;
        private List<LocQATextRecord> records;
        private LocQAEntry[] baseEntries;
        private string[] baseTexts;     // 화면을 띄운 직후 칸마다의 글자 (넣을 문구가 없는 칸을 되돌릴 때)
        private int builtItemsVersion = -1;

        // 게임이 실행 중에 붙이는 부품(툴팁·키 설정 행 등)의 칸에 넣을 문구 (경로 → 키). LocQAHosting.Attach가 채운다.
        private readonly Dictionary<string, string> hostFills = new Dictionary<string, string>(StringComparer.Ordinal);
        // 지금 그리는 칸의 부품 내용·위치 맞추기 (툴팁 내용, 말풍선 꼬리 등). 없으면 null
        private LocQAHostPlan hostPlan;

        // 언어 이름이 들어가는 주변 칸(옵션의 언어 행 값 등) → 언어별로 넣을 문구.
        // 게임은 그 칸에 항상 "현재 언어의 이름"을 보여주므로, 중국어로 그릴 때는 简体中文을 넣는다. (English로 고정하면 게임과 다르다)
        private readonly Dictionary<int, Dictionary<Language, LocQAEntry>> ownLanguageFill = new Dictionary<int, Dictionary<Language, LocQAEntry>>();

        // 되돌리기 기록
        private readonly List<GameObject> activated = new List<GameObject>(8);
        private readonly List<KeyValuePair<CanvasGroup, float>> alphas = new List<KeyValuePair<CanvasGroup, float>>(4);
        private readonly List<KeyValuePair<Transform, Vector3>> scales = new List<KeyValuePair<Transform, Vector3>>(4);
        private readonly List<KeyValuePair<RectTransform, Vector2>> scrolled = new List<KeyValuePair<RectTransform, Vector2>>(2);
        private readonly List<GameObject> hiddenOccluders = new List<GameObject>(4);

        public Vector2 CanvasSize { get; }

        public LocQARenderSession(LocQASettings _settings)
        {
            settings = _settings;
            table = LocQAStringTable.Load();
            bindings = LocQABindingSet.Load();
            fonts = LocQAFontResolver.Load();
            CanvasSize = _settings.CanvasSize;
            stage = new LocQAStage(true, CanvasSize, 1);
            BuildEntryIndex();
        }

        // 검수 대상이 아닌 주변 칸도 실제 화면에 가깝게 채우기 위한 후보를 모아 둔다. (FillEntry 참고)
        // 연결이 더해지거나 빠지면(항목 판 번호가 바뀌면) 다시 모으고 화면도 다시 띄운다.
        private void BuildEntryIndex()
        {
            entriesAtPath.Clear();
            entriesOfSlot.Clear();
            builtItemsVersion = LocQAReviewData.Shared.ItemsVersion;
            List<LocQAReviewItem> _items = LocQAReviewData.Shared.Items;
            for (int i = 0; i < _items.Count; i++)
            {
                LocQAReviewItem _item = _items[i];
                string _pathKey = _item.contextGuid + "|" + _item.contextPath;
                if (false == entriesAtPath.TryGetValue(_pathKey, out List<string> _atPath))
                {
                    _atPath = new List<string>(2);
                    entriesAtPath.Add(_pathKey, _atPath);
                }
                _atPath.Add(_item.entryId);

                if (false == entriesOfSlot.TryGetValue(_item.SlotKey, out List<string> _list))
                {
                    _list = new List<string>(4);
                    entriesOfSlot.Add(_item.SlotKey, _list);
                }
                _list.Add(_item.entryId);
            }
        }

        public void Dispose()
        {
            hostPlan?.Restore();
            hostPlan = null;
            fonts.Dispose();
            stage.Dispose();
        }

        /// <summary>
        /// 요청한 칸에 문구를 넣고 언어마다 찍는다.
        /// _sharedCrop이면 모든 언어를 같은 영역으로 잘라 나란히 비교할 수 있게 하고, 아니면 칸마다 따로 자른다.
        /// _keepFull이 false면 잘라낸 그림만 남기고 전체 화면 그림은 버린다. (언어별 검수에서 메모리를 아끼려고)
        /// </summary>
        public List<LocQAReviewCell> Render(LocQARenderRequest _request, List<Language> _langs, bool _sharedCrop, bool _keepFull, out string _error, out string _note)
        {
            _error = null;
            _note = null;
            List<LocQAReviewCell> _cells = new List<LocQAReviewCell>(_langs.Count);

            // 게임이 다른 화면에 붙이는 부품이면 그 화면 안의 그 자리에서 그린다. (LocQAHosting)
            string _contextGuid = _request.contextGuid;
            string _contextPath = _request.contextPath;
            if (true == settings.InGameView && true == LocQAHosting.TryRedirect(_contextGuid, _contextPath, null != _request.entry ? _request.entry.id : null, out string _hostGuid, out string _hostPath))
            {
                _contextGuid = _hostGuid;
                _contextPath = _hostPath;
            }

            // 앞 칸을 그릴 때 계획이 바꾼 화면 상태를 되돌린다. (화면을 다시 띄우기 전에)
            hostPlan?.Restore();
            hostPlan = null;

            if (builtItemsVersion != LocQAReviewData.Shared.ItemsVersion)
            {
                BuildEntryIndex();
                contextGuid = null;     // 주변 칸 문구를 새 연결로 다시 고르도록 화면을 다시 띄운다.
            }

            if (false == Prepare(_contextGuid, out _error)) return _cells;
            Restore();

            pathMap.TryGetValue(_contextPath ?? string.Empty, out Transform _target);
            if (null == _target) _target = LocQAPaths.Find(instance.transform, _contextPath);
            TMP_Text _text = null != _target ? _target.GetComponent<TMP_Text>() : null;
            if (null == _text)
            {
                _error = "화면 프리팹에서 텍스트 칸을 찾지 못했습니다. (프리팹이 지워졌거나 구조가 바뀌었습니다. '다시 읽기'를 누르면 정리됩니다)";
                return _cells;
            }

            for (int i = 0; i < records.Count; i++)
            {
                records[i].entry = records[i].text == _text ? _request.entry : baseEntries[i];
                // 앞 요청의 대상이었던 칸이 이번에는 이웃 칸이면, 넣을 문구가 없는 칸은 그 문구가 남지 않게 처음 모습으로 되돌린다.
                if (null == records[i].entry && records[i].text != _text && null != records[i].text && null != baseTexts && i < baseTexts.Length)
                {
                    records[i].text.text = baseTexts[i];
                }
            }

            // 그 칸이 보일 때의 화면 상태(고른 탭, 툴팁 내용 등)로 맞춘다.
            hostPlan = true == settings.InGameView ? LocQAHosting.Begin(instance, _target, _request.entry, table) : null;
            if (null != hostPlan && null != hostPlan.retarget && _langs.Count > 0)
            {
                TMP_Text _moved = null;
                try { _moved = hostPlan.retarget(_langs[0]); }
                catch (Exception _e) { Debug.LogWarning($"[LocalizationQA] 템플릿 칸의 실제 칸 찾기 실패: {LocQAHosting.Unwrap(_e).Message}"); }
                if (null != _moved)
                {
                    _text = _moved;
                    _target = _moved.transform;
                }
            }

            Reveal(_target);

            // 칸이 있는 창이 열려 있을 때 게임이 감추는 다른 창을 감춘다. (ESC 메뉴 위에 옵션 창을 연 경우 등)
            List<GameObject> _covered = LocQALayoutHooks.CoveredWindows(_target, instance.transform);
            for (int i = 0; i < _covered.Count; i++)
            {
                if (false == _covered[i].activeSelf) continue;
                _covered[i].SetActive(false);
                hiddenOccluders.Add(_covered[i]);
            }

            // 연출로 화면 밖에서 들어오는 UI(던전 상태 배너 등)는 프리팹 배치 그대로면 캔버스 밖에 있다.
            // 첫 언어로 배치를 잡은 뒤, 칸이 화면 밖이면 UI 전체를 옮겨 칸이 가운데 오게 한다.
            if (_langs.Count > 0)
            {
                Apply(_request, _text, _langs[0]);

                // 스크롤 목록 안의 칸이면, 게임에서 그 항목으로 이동했을 때처럼 스크롤해서 보이게 한다.
                ScrollIntoView(_text);
                if (true == BringIntoView(_text)) _note = "원래 화면 밖에 배치된 UI라(연출로 들어오는 UI 등) 칸이 가운데 오도록 옮겨서 그렸습니다.";

                // 그래도 글자가 안 보이면, 그 위에 덮여 그려지는 다른 패널(겹쳐 있는 다른 탭 등)을 숨긴다.
                // 게임에서는 한 번에 한 패널만 보이지만 프리팹에는 여러 패널이 켜진 채 겹쳐 저장된 경우다.
                if (false == ProbeVisible(_text))
                {
                    if (true == HideOccluders(_text)) _note = (null == _note ? string.Empty : _note + " ") + "칸을 가리는 다른 패널을 숨기고 그렸습니다.";
                }
            }

            Rect _union = default;
            bool _hasUnion = false;
            List<Rect> _regions = new List<Rect>(_langs.Count);

            // 도중에 예외가 나면 호출한 쪽은 목록을 받지 못하므로, 이미 만든 그림은 여기서 지운다.
            try
            {
            for (int l = 0; l < _langs.Count; l++)
            {
                Language _lang = _langs[l];
                Apply(_request, _text, _lang);

                LocQAMeasurement _m = LocQATextAnalyzer.Measure(_text, settings, true, false);

                LocQAReviewCell _cell = new LocQAReviewCell
                {
                    language = _lang,
                    text = null != _request.entry ? LocQALanguages.Resolve(_request.entry.data, _lang) : _text.text,
                    full = stage.Render(),
                    fullBoxUv = stage.WorldToUv(_m.boxWorld),
                    fullGlyphUv = true == _m.hasGlyphs ? stage.WorldToUv(_m.glyphWorld) : stage.WorldToUv(_m.boxWorld)
                };
                _cell.hash = LocQAReviewData.Hash(_cell.text);
                _cell.fallback = null != _request.entry && true == LocQALanguages.IsFallback(_request.entry.data, _lang);
                _cell.findings.AddRange(_m.findings);
                _cell.invisible = false == string.IsNullOrWhiteSpace(_text.text) && false == IsDrawn(_text, _cell.full, _cell.fullGlyphUv);
                _cells.Add(_cell);

                Rect _region = Union(_cell.fullBoxUv, _cell.fullGlyphUv);
                RectTransform _background = LocQATextAnalyzer.FindBackground(_text.rectTransform);
                if (null != _background)
                {
                    Vector3[] _corners = new Vector3[4];
                    _background.GetWorldCorners(_corners);
                    Rect _bg = stage.WorldToUv(_corners);
                    // 화면 전체를 덮는 배경이면 잘라낼 의미가 없으므로 넣지 않는다.
                    if (_bg.width < 0.9f || _bg.height < 0.9f) _region = Union(_region, _bg);
                }
                _regions.Add(_region);
                _union = true == _hasUnion ? Union(_union, _region) : _region;
                _hasUnion = true;
            }

            for (int i = 0; i < _cells.Count; i++)
            {
                LocQAReviewCell _cell = _cells[i];
                Rect _crop = ExpandCrop(true == _sharedCrop ? _union : _regions[i]);
                _cell.crop = Crop(_cell.full, _crop);
                _cell.cropBoxUv = ToCropSpace(_cell.fullBoxUv, _crop);
                _cell.cropGlyphUv = ToCropSpace(_cell.fullGlyphUv, _crop);
                if (false == _keepFull)
                {
                    UnityEngine.Object.DestroyImmediate(_cell.full);
                    _cell.full = null;
                }
            }
            }
            catch
            {
                for (int i = 0; i < _cells.Count; i++) _cells[i].Release();
                throw;
            }
            return _cells;
        }

        // //내부 로직
        /// <summary>
        /// 검수 대상이 아닌 주변 칸 중, 그 자리에 기록된 문구도 프리팹 문구로 찾은 키도 없는 칸에 넣을 문구.
        /// 실제 화면과 다른 문구로 채우지 않도록 확실한 것만 고른다.
        ///  1) 그 칸에 연결된 문구가 하나뿐이면 그것
        ///  2) 그 칸에 연결된 문구 중 행 이름과 맞는 것 (옵션 행 OPT_WindowMode ↔ WindowMode)
        ///  3) 없으면 null — 프리팹에 적힌 원래 문구를 그대로 둔다.
        /// (같은 행 프리팹을 여러 번 재사용하는 칸에서 아무 문구나 채우면 "창모드" 행에 다른 제목이 나오는 식으로 틀린다)
        /// </summary>
        private LocQAEntry FillEntry(GameObject _prefab, LocQATextRecord _rec)
        {
            // 띄운 화면은 프리팹 연결이 없는 복사본이라, 같은 경로의 원본 에셋 텍스트로 칸을 찾는다.
            Transform _source = LocQAPaths.Find(_prefab.transform, _rec.path);
            TMP_Text _sourceText = null != _source ? _source.GetComponent<TMP_Text>() : null;
            if (false == LocQAReviewCollector.GetSlot(_sourceText, out string _g, out string _p)) return null;
            if (false == entriesOfSlot.TryGetValue(_g + "|" + _p, out List<string> _candidates)) return null;
            if (1 == _candidates.Count) return table.Find(_candidates[0]);

            // 행 이름(조상 오브젝트 이름)과 키가 맞는 문구
            string _best = null;
            int _bestLength = 0;
            int _depth = 0;
            for (Transform _t = _rec.text.transform; null != _t && _depth < 4; _t = _t.parent, _depth++)
            {
                string _name = SimplifyName(_t.name);
                if (_name.Length < 3) continue;
                for (int i = 0; i < _candidates.Count; i++)
                {
                    int _slash = _candidates[i].LastIndexOf('/');
                    string _key = SimplifyName(_slash >= 0 ? _candidates[i].Substring(_slash + 1) : _candidates[i]);
                    if (_key.Length < 3 || _key.Length <= _bestLength) continue;
                    if (true == _name.Contains(_key) || true == _key.Contains(_name))
                    {
                        _best = _candidates[i];
                        _bestLength = _key.Length;
                    }
                }
                if (null != _best) break;
            }
            return null != _best ? table.Find(_best) : null;
        }

        /// <summary>
        /// 주변 칸 중 언어 이름이 들어가는 칸을 찾아, 그릴 언어마다 넣을 "그 언어의 이름" 문구를 정해 둔다.
        /// 그 자리에 연결된 언어 이름 문구가 있으면 그중에서(옵션 행은 짧은 이름 ...Short), 없으면 같은 종류(짧은/긴 이름)에서 고른다.
        /// </summary>
        private void BuildOwnLanguageFill(string _contextGuid)
        {
            ownLanguageFill.Clear();
            for (int i = 0; i < records.Count; i++)
            {
                LocQAEntry _base = baseEntries[i];
                if (null == _base || false == LocQALanguages.TryGetOwnLanguage(_base.id, out _)) continue;

                List<string> _candidates = new List<string>(20);
                if (true == entriesAtPath.TryGetValue(_contextGuid + "|" + records[i].path, out List<string> _atPath))
                {
                    for (int c = 0; c < _atPath.Count; c++)
                    {
                        if (true == LocQALanguages.TryGetOwnLanguage(_atPath[c], out _)) _candidates.Add(_atPath[c]);
                    }
                }
                if (_candidates.Count < 2) _candidates = LocQALanguages.OwnLanguageEntryIds(_base.id.EndsWith("Short", StringComparison.Ordinal));

                Dictionary<Language, LocQAEntry> _map = new Dictionary<Language, LocQAEntry>();
                for (int c = 0; c < _candidates.Count; c++)
                {
                    if (false == LocQALanguages.TryGetOwnLanguage(_candidates[c], out Language _lang) || true == _map.ContainsKey(_lang)) continue;
                    LocQAEntry _entry = table.Find(_candidates[c]);
                    if (null != _entry) _map.Add(_lang, _entry);
                }
                if (_map.Count > 0) ownLanguageFill.Add(i, _map);
            }
        }

        // {key:파일/키} 또는 {key:파일/키|인자}. 인자에는 중괄호를 못 쓰고 {text}만 쓸 수 있다.
        private static readonly Regex TemplateKey = new Regex(@"\{key:([^}|]+)(?:\|((?:[^{}]|\{text\})*))?\}", RegexOptions.Compiled);

        /// <summary>
        /// 표시 형식 안의 "{key:파일/키}"를 그 언어의 문구로 바꾼다. 코드가 다른 로컬라이징 문구를 덧붙이는 칸용.
        /// 예) 게임패드 자동: "{text} ({key:OptionUI/GamepadIconGeneric})" → 독일어면 "Automatisch (Standard)"
        /// "{key:파일/키|인자}"면 끼운 문구의 {0} 자리에 인자를 넣는다. 코드가 이 칸 문구를 다른 문구의 {0}에 넣는 칸용.
        /// 예) 엔딩 기록: "{key:EndingUI/EndingMostVisited|&lt;COLOR=FF833D&gt;{text}&lt;/COLOR&gt;}" → "가장 많이 간 숲: (이 칸 문구)"
        /// 견본 값에 쓴 {key:…}도 같은 규칙으로 바꾼다. (견본 값이 언어마다 다른 숲 이름·모드 이름일 때)
        /// 표에 없는 키는 그대로 둔다. (문구 속 {key:액션명}은 뒤에서 키 아이콘이 된다)
        /// </summary>
        private string FillTemplateKeys(string _template, Language _lang)
        {
            if (_template.IndexOf("{key:", StringComparison.Ordinal) < 0) return _template;
            return TemplateKey.Replace(_template, _m =>
            {
                LocQAEntry _entry = table.Find(_m.Groups[1].Value.Trim());
                if (null == _entry) return _m.Value;
                string _resolved = LocQALanguages.Resolve(_entry.data, _lang);
                return true == _m.Groups[2].Success ? _resolved.Replace("{0}", _m.Groups[2].Value) : _resolved;
            });
        }

        private static readonly string[] NameNoise = { "opt", "row", "tmp", "txt", "text", "visuals", "title", "value", "btn", "label" };

        private static string SimplifyName(string _name)
        {
            StringBuilder _sb = new StringBuilder(_name.Length);
            string _lower = _name.ToLowerInvariant();
            for (int i = 0; i < _lower.Length; i++)
            {
                if (true == char.IsLetterOrDigit(_lower[i])) _sb.Append(_lower[i]);
            }
            string _result = _sb.ToString();
            for (int i = 0; i < NameNoise.Length; i++) _result = _result.Replace(NameNoise[i], string.Empty);
            return _result;
        }

        private bool Prepare(string _contextGuid, out string _error)
        {
            _error = null;
            if (null != instance && _contextGuid == contextGuid) return true;

            if (null != instance) UnityEngine.Object.DestroyImmediate(instance);
            instance = null;
            activated.Clear();
            alphas.Clear();
            scales.Clear();

            GameObject _prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(_contextGuid));
            if (null == _prefab)
            {
                _error = "화면 프리팹을 찾을 수 없습니다. (지워졌다면 '다시 읽기'를 누르면 정리됩니다)";
                return false;
            }

            contextGuid = _contextGuid;
            instance = stage.Spawn(_prefab);
            instanceOrigin = instance.transform.position;

            // 게임이 실행 중에 이 화면에 붙이는 부품을 먼저 붙인다. (그 텍스트도 함께 모으도록)
            hostFills.Clear();
            if (true == settings.InGameView) LocQAHosting.Attach(instance, _contextGuid, hostFills);
            records = LocQAPrefabScanner.BuildRecords(instance, _contextGuid, _prefab.name, table, bindings);

            baseEntries = new LocQAEntry[records.Count];
            for (int i = 0; i < records.Count; i++)
            {
                LocQATextRecord _rec = records[i];

                // 붙인 부품의 칸은 게임 코드가 넣는 그 문구 (키 설정 행 제목 = 그 행의 동작 이름)
                if (true == hostFills.TryGetValue(_rec.path, out string _hostFill))
                {
                    baseEntries[i] = table.Find(_hostFill);
                    if (null != baseEntries[i]) continue;
                }

                // 이 자리에 연결된 문구가 있으면 그것이 우선이다. 스캐너가 프리팹 임시 문구로 찾은 키는 추측이라
                // 틀릴 수 있다. (옵션 행들은 프리팹에 다른 행의 문구 "FPS", "Master Volume"이 적힌 채 저장되어 있다)
                // 여러 개면 프리팹 문구와 같은 것을 고른다. (언어 행 값이 항상 "简体中文"로 나와 □로 보이는 일이 없게, "English"를 쓴다)
                if (true == entriesAtPath.TryGetValue(_contextGuid + "|" + _rec.path, out List<string> _atPath))
                {
                    string _pick = (null != _rec.entry && true == _atPath.Contains(_rec.entry.id)) ? _rec.entry.id : _atPath[0];
                    baseEntries[i] = table.Find(_pick);
                    if (null != baseEntries[i]) continue;
                }

                baseEntries[i] = _rec.entry;
                if (null != _rec.entry) continue;

                baseEntries[i] = FillEntry(_prefab, _rec);
            }
            BuildOwnLanguageFill(_contextGuid);

            pathMap.Clear();
            Transform[] _all = instance.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < _all.Length; i++) pathMap[LocQAPaths.GetPath(_all[i], instance.transform)] = _all[i];

            // 경로를 다 기록한 뒤 등장 연출(가림막 등)을 끝난 상태로 맞춘다. 게임 코드의 그 메서드를 그대로 실행한다.
            LocQALayoutHooks.RunSetup(instance);
            instanceOrigin = instance.transform.position;

            baseTexts = new string[records.Count];
            for (int i = 0; i < records.Count; i++) baseTexts[i] = null != records[i].text ? records[i].text.text : null;
            return true;
        }

        private void Apply(LocQARenderRequest _request, TMP_Text _text, Language _lang)
        {
            foreach (KeyValuePair<int, Dictionary<Language, LocQAEntry>> _pair in ownLanguageFill)
            {
                if (records[_pair.Key].text == _text) continue;
                records[_pair.Key].entry = true == _pair.Value.TryGetValue(_lang, out LocQAEntry _own) ? _own : baseEntries[_pair.Key];
            }
            LocQAPrefabScanner.ApplyLanguage(records, _lang, fonts, settings);
            LocQALayoutHooks.RunLanguage(instance, _lang);

            // 게임 코드가 칸 문구를 넣는 화면이면, 게임이 넣었는지 알 수 있게 비워 둔다.
            bool _owned = null != hostPlan && true == hostPlan.ownsText;
            if (true == _owned) _text.text = string.Empty;
            // 앞 언어 때 복제된 칸도 이 언어 폰트로 맞춘 뒤 게임 코드가 배치하게 한다. (글자 폭으로 칸 크기를 정하는 화면 — 도전과제 행 등)
            if (null != hostPlan) SyncCloneFonts();
            hostPlan?.ApplyLanguage(_lang);
            if (null != hostPlan) SyncCloneFonts();

            if (null != _request.entry && (false == _owned || true == string.IsNullOrEmpty(_text.text)))
            {
                // 문구별 견본 값과, 코드가 붙이는 숫자·태그(표시 형식)까지 실제 화면과 같은 모양으로 넣는다.
                string _filled = LocQAStringTable.FillFormat(LocQALanguages.Resolve(_request.entry.data, _lang), _request.samples, settings.formatSample);
                bool _hasTemplate = false == string.IsNullOrEmpty(_request.template) && _request.template.Contains("{text}");
                string _composed = true == _hasTemplate ? FillTemplateKeys(_request.template, _lang).Replace("{text}", _filled) : _filled;
                // 견본 값 속 {key:파일/키}도 이 언어 문구로
                _text.text = false == string.IsNullOrEmpty(_request.samples) ? FillTemplateKeys(_composed, _lang) : _composed;
            }
            // 문구 속 {key:액션명}은 게임처럼 키 아이콘으로 (TMPKeyIconFormatter)
            LocQAKeyIcons.Apply(_text);
            LocQAPrefabScanner.RebuildLayout(instance);

            // 크기에 따라 정해지는 위치 (툴팁은 폭에 따라 노드 옆 위치가 달라진다)
            if (null != hostPlan)
            {
                hostPlan.AfterLayout();
                Canvas.ForceUpdateCanvases();
            }
        }

        private static readonly Regex CloneSuffix = new Regex(@"\(Clone\)", RegexOptions.Compiled);

        /// <summary>
        /// 게임 코드가 템플릿을 복제해 만든 칸(도전과제 · 기록 행 등)에 템플릿과 같은 언어 폰트를 넣는다.
        /// 복제본은 복제한 순간의 폰트(앞서 그린 언어)를 그대로 갖고 있기 때문이다. 경로가 같은 칸(이름의 "(Clone)"을 뺀), 없으면 끝 두 단계가 같은 칸을 원본으로 본다.
        /// </summary>
        private void SyncCloneFonts()
        {
            Dictionary<string, TMP_Text> _byPath = new Dictionary<string, TMP_Text>(records.Count, StringComparer.Ordinal);
            Dictionary<string, TMP_Text> _byTail = new Dictionary<string, TMP_Text>(records.Count, StringComparer.Ordinal);
            HashSet<TMP_Text> _known = new HashSet<TMP_Text>();
            for (int i = 0; i < records.Count; i++)
            {
                if (null == records[i].text) continue;
                _known.Add(records[i].text);
                _byPath[records[i].path] = records[i].text;
                string _tail = Tail(records[i].path);
                if (false == _byTail.ContainsKey(_tail)) _byTail.Add(_tail, records[i].text);
            }

            TMP_Text[] _all = instance.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < _all.Length; i++)
            {
                TMP_Text _clone = _all[i];
                if (true == _known.Contains(_clone)) continue;
                string _path = CloneSuffix.Replace(LocQAPaths.GetPath(_clone.transform, instance.transform), string.Empty);
                if (false == _byPath.TryGetValue(_path, out TMP_Text _source) && false == _byTail.TryGetValue(Tail(_path), out _source)) continue;
                if (_clone.font == _source.font) continue;
                _clone.font = _source.font;
                _clone.fontSharedMaterial = _source.fontSharedMaterial;
            }
        }

        private static string Tail(string _path)
        {
            int _last = _path.LastIndexOf('/');
            if (_last <= 0) return _path;
            int _prev = _path.LastIndexOf('/', _last - 1);
            return _prev < 0 ? _path : _path.Substring(_prev + 1);
        }

        /// <summary>
        /// 칸이 화면에 보이도록 경로를 연다. 꺼진 조상은 켜고, 팝업이 나타나는 연출의 시작 상태
        /// (CanvasGroup 투명도 0, 크기 0)는 연출이 끝난 상태로 맞춘다. 바꾼 것은 기록해 두었다가 Restore에서 되돌린다.
        /// </summary>
        private void Reveal(Transform _target)
        {
            for (Transform _t = _target; null != _t; _t = _t.parent)
            {
                if (false == _t.gameObject.activeSelf)
                {
                    _t.gameObject.SetActive(true);
                    activated.Add(_t.gameObject);
                }
                if (true == _t.TryGetComponent(out CanvasGroup _group) && _group.alpha < 0.99f)
                {
                    alphas.Add(new KeyValuePair<CanvasGroup, float>(_group, _group.alpha));
                    _group.alpha = 1f;
                }
                if (_t.localScale.sqrMagnitude < 0.0001f)
                {
                    scales.Add(new KeyValuePair<Transform, Vector3>(_t, _t.localScale));
                    _t.localScale = Vector3.one;
                }
                if (_t == instance.transform) break;
            }
        }

        private void Restore()
        {
            for (int i = activated.Count - 1; i >= 0; i--)
            {
                if (null != activated[i]) activated[i].SetActive(false);
            }
            for (int i = 0; i < alphas.Count; i++)
            {
                if (null != alphas[i].Key) alphas[i].Key.alpha = alphas[i].Value;
            }
            for (int i = 0; i < scales.Count; i++)
            {
                if (null != scales[i].Key) scales[i].Key.localScale = scales[i].Value;
            }
            activated.Clear();
            alphas.Clear();
            scales.Clear();
            for (int i = 0; i < scrolled.Count; i++)
            {
                if (null != scrolled[i].Key) scrolled[i].Key.anchoredPosition = scrolled[i].Value;
            }
            for (int i = 0; i < hiddenOccluders.Count; i++)
            {
                if (null != hiddenOccluders[i]) hiddenOccluders[i].SetActive(true);
            }
            scrolled.Clear();
            hiddenOccluders.Clear();
            if (null != instance) instance.transform.position = instanceOrigin;
        }

        private static readonly Vector3[] cornerBuffer = new Vector3[4];

        /// <summary>
        /// 칸이 스크롤 목록의 보이는 영역 밖이면 목록을 스크롤해 보이게 한다. 안쪽 스크롤부터 차례로 맞춘다.
        /// (옵션 창 아래쪽 항목처럼 프리팹 상태로는 스크롤 아래에 숨어 있는 칸)
        ///
        /// Unity ScrollRect뿐 아니라 마스크(Mask·RectMask2D)로 잘라 보여주는 모든 영역을 스크롤로 본다.
        /// 게임의 옵션 창은 자체 스크롤(UI_CustomScroll)이 마스크 안의 내용 위치를 옮기는 방식이라서다.
        /// 마스크 바로 아래에서 칸으로 이어지는 자식을 "내용"으로 보고 그 위치를 옮긴다.
        /// </summary>
        private void ScrollIntoView(TMP_Text _text)
        {
            bool _moved = false;
            Transform _child = _text.transform;
            for (Transform _t = _text.transform.parent; null != _t && _t != instance.transform; _child = _t, _t = _t.parent)
            {
                RectTransform _viewport = null;
                RectTransform _content = null;
                bool _vertical = true;
                bool _horizontal = true;

                if (true == _t.TryGetComponent(out ScrollRect _scroll) && null != _scroll.content)
                {
                    _viewport = null != _scroll.viewport ? _scroll.viewport : (RectTransform)_scroll.transform;
                    _content = _scroll.content;
                    _vertical = _scroll.vertical;
                    _horizontal = _scroll.horizontal;
                }
                else if ((true == _t.TryGetComponent(out Mask _mask) && true == _mask.enabled)
                    || (true == _t.TryGetComponent(out RectMask2D _rectMask) && true == _rectMask.enabled))
                {
                    _viewport = _t as RectTransform;
                    _content = _child as RectTransform;
                }
                if (null == _viewport || null == _content) continue;

                Rect _target = LocalRect(_viewport, _text.rectTransform);
                Rect _view = _viewport.rect;

                Vector2 _delta = Vector2.zero;
                if (true == _vertical)
                {
                    if (_target.yMin < _view.yMin) _delta.y = _view.yMin - _target.yMin + 4f;
                    else if (_target.yMax > _view.yMax) _delta.y = _view.yMax - _target.yMax - 4f;
                }
                if (true == _horizontal)
                {
                    if (_target.xMin < _view.xMin) _delta.x = _view.xMin - _target.xMin + 4f;
                    else if (_target.xMax > _view.xMax) _delta.x = _view.xMax - _target.xMax - 4f;
                }
                if (Vector2.zero == _delta) continue;

                // 뷰포트 기준 이동량을 내용 부모 기준으로 바꿔 적용한다.
                Vector3 _world = _viewport.TransformVector(_delta);
                Vector3 _local = null != _content.parent ? _content.parent.InverseTransformVector(_world) : _world;
                scrolled.Add(new KeyValuePair<RectTransform, Vector2>(_content, _content.anchoredPosition));
                _content.anchoredPosition += new Vector2(_local.x, _local.y);
                _moved = true;
            }
            if (true == _moved) Canvas.ForceUpdateCanvases();
        }

        /// <summary>지금 상태로 그렸을 때 글자가 보이는지. (가림 처리 전에 한 번 확인하는 용도)</summary>
        private bool ProbeVisible(TMP_Text _text)
        {
            LocQAMeasurement _m = LocQATextAnalyzer.Measure(_text, settings, true, false);
            if (false == _m.hasGlyphs) return true;
            Texture2D _with = stage.Render();
            bool _drawn = IsDrawn(_text, _with, stage.WorldToUv(_m.glyphWorld));
            UnityEngine.Object.DestroyImmediate(_with);
            return _drawn;
        }

        /// <summary>
        /// 글자가 실제로 그려졌는지 픽셀로 확인한다. 글자만 투명하게 한 그림과 비교해, 글자 영역에서 바뀐 픽셀이
        /// 거의 없으면 다른 것에 가려졌거나 마스크 밖이라 안 보이는 것이다.
        /// </summary>
        private bool IsDrawn(TMP_Text _text, Texture2D _with, Rect _glyphUv)
        {
            if (null == _with) return true;
            int _w = _with.width;
            int _h = _with.height;
            int _x0 = Mathf.Clamp(Mathf.FloorToInt(_glyphUv.xMin * _w) - 1, 0, _w);
            int _x1 = Mathf.Clamp(Mathf.CeilToInt(_glyphUv.xMax * _w) + 1, 0, _w);
            int _y0 = Mathf.Clamp(Mathf.FloorToInt(_glyphUv.yMin * _h) - 1, 0, _h);
            int _y1 = Mathf.Clamp(Mathf.CeilToInt(_glyphUv.yMax * _h) + 1, 0, _h);
            if (_x1 <= _x0 || _y1 <= _y0) return false;   // 화면 밖

            // 글자(와 폴백 폰트용 하위 메시)만 투명하게 해서 한 번 더 찍는다.
            CanvasRenderer[] _renderers = _text.GetComponentsInChildren<CanvasRenderer>(true);
            float[] _alphas = new float[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++)
            {
                _alphas[i] = _renderers[i].GetAlpha();
                _renderers[i].SetAlpha(0f);
            }
            Texture2D _without = stage.Render();
            for (int i = 0; i < _renderers.Length; i++) _renderers[i].SetAlpha(_alphas[i]);

            Color[] _a = _with.GetPixels(_x0, _y0, _x1 - _x0, _y1 - _y0);
            Color[] _b = _without.GetPixels(_x0, _y0, _x1 - _x0, _y1 - _y0);
            UnityEngine.Object.DestroyImmediate(_without);

            int _changed = 0;
            for (int i = 0; i < _a.Length; i++)
            {
                if (Mathf.Abs(_a[i].r - _b[i].r) + Mathf.Abs(_a[i].g - _b[i].g) + Mathf.Abs(_a[i].b - _b[i].b) > 0.08f) _changed++;
            }
            return _changed >= Mathf.Max(3, (int)(_a.Length * 0.005f));
        }

        /// <summary>
        /// 칸보다 나중에 그려지면서 글자 위를 덮는 그래픽이 속한 갈래(칸과 공통 조상 바로 아래의 자식)를 숨긴다.
        /// 겹쳐 저장된 다른 탭 패널 같은 것이다. 칸의 조상·자손은 건드리지 않는다. 숨겼으면 true.
        /// </summary>
        private bool HideOccluders(TMP_Text _text)
        {
            LocQAMeasurement _m = LocQATextAnalyzer.Measure(_text, settings, true, false);
            if (false == _m.hasGlyphs) return false;
            Rect _glyph = WorldRect(_m.glyphWorld);

            Graphic[] _all = instance.GetComponentsInChildren<Graphic>(false);
            int _textIndex = Array.IndexOf(_all, _text);
            if (_textIndex < 0) return false;

            bool _hidAny = false;
            for (int i = _textIndex + 1; i < _all.Length; i++)
            {
                Graphic _g = _all[i];
                if (null == _g || false == _g.isActiveAndEnabled || _g.color.a < 0.3f) continue;
                if (true == _g.transform.IsChildOf(_text.transform)) continue;
                if (_g.canvasRenderer.GetInheritedAlpha() < 0.3f) continue;

                _g.rectTransform.GetWorldCorners(cornerBuffer);
                if (false == WorldRect(cornerBuffer).Overlaps(_glyph)) continue;

                // 칸과 갈라지는 지점의 갈래를 찾는다.
                Transform _branch = _g.transform;
                while (null != _branch.parent && false == _text.transform.IsChildOf(_branch.parent)) _branch = _branch.parent;
                if (null == _branch.parent || false == _branch.gameObject.activeSelf) continue;

                _branch.gameObject.SetActive(false);
                hiddenOccluders.Add(_branch.gameObject);
                _hidAny = true;
            }

            if (true == _hidAny)
            {
                LocQAPrefabScanner.RebuildLayout(instance);
                Canvas.ForceUpdateCanvases();
            }
            return _hidAny;
        }

        private static Rect WorldRect(Vector3[] _corners)
        {
            float _xMin = float.MaxValue, _yMin = float.MaxValue, _xMax = float.MinValue, _yMax = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                _xMin = Mathf.Min(_xMin, _corners[i].x);
                _yMin = Mathf.Min(_yMin, _corners[i].y);
                _xMax = Mathf.Max(_xMax, _corners[i].x);
                _yMax = Mathf.Max(_yMax, _corners[i].y);
            }
            return Rect.MinMaxRect(_xMin, _yMin, _xMax, _yMax);
        }

        /// <summary>칸(과 그 배경)이 캔버스 밖에 있으면 UI 전체를 옮겨 칸을 가운데 둔다. 옮겼으면 true.</summary>
        private bool BringIntoView(TMP_Text _text)
        {
            Rect _region = LocalRect(stage.canvasRoot, _text.rectTransform);
            RectTransform _background = LocQATextAnalyzer.FindBackground(_text.rectTransform);
            if (null != _background)
            {
                Rect _bg = LocalRect(stage.canvasRoot, _background);
                if (_bg.width < stage.width * 0.9f || _bg.height < stage.height * 0.9f) _region = Union(_region, _bg);
            }

            // 화면에 조금이라도 걸쳐 있으면 옮기지 않는다. 게임에서도 그 자리라 화면 밖으로 잘리는 것까지 그대로 보여야 한다.
            // (넓은 툴팁이 화면 오른쪽에서 잘리는 것 등) 완전히 밖에 있는 것은 등장 연출로 들어오는 UI다.
            // (UI 집중 보기에서는 조금이라도 나가면 옮겨 전체가 보이게 한다)
            Rect _canvas = stage.canvasRoot.rect;
            bool _inside = _region.xMin >= _canvas.xMin && _region.xMax <= _canvas.xMax && _region.yMin >= _canvas.yMin && _region.yMax <= _canvas.yMax;
            if (true == _inside || (true == settings.InGameView && true == _region.Overlaps(_canvas))) return false;

            Vector3 _delta = stage.canvasRoot.TransformVector(new Vector3(_canvas.center.x - _region.center.x, _canvas.center.y - _region.center.y, 0f));
            instance.transform.position += _delta;
            Canvas.ForceUpdateCanvases();
            return true;
        }

        private static Rect LocalRect(RectTransform _space, RectTransform _target)
        {
            _target.GetWorldCorners(cornerBuffer);
            float _xMin = float.MaxValue, _yMin = float.MaxValue, _xMax = float.MinValue, _yMax = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                Vector3 _p = _space.InverseTransformPoint(cornerBuffer[i]);
                _xMin = Mathf.Min(_xMin, _p.x);
                _yMin = Mathf.Min(_yMin, _p.y);
                _xMax = Mathf.Max(_xMax, _p.x);
                _yMax = Mathf.Max(_yMax, _p.y);
            }
            return Rect.MinMaxRect(_xMin, _yMin, _xMax, _yMax);
        }

        private static Rect Union(Rect _a, Rect _b)
        {
            return Rect.MinMaxRect(Mathf.Min(_a.xMin, _b.xMin), Mathf.Min(_a.yMin, _b.yMin), Mathf.Max(_a.xMax, _b.xMax), Mathf.Max(_a.yMax, _b.yMax));
        }

        private Rect ExpandCrop(Rect _uv)
        {
            float _padU = CROP_PAD / stage.width;
            float _padV = CROP_PAD / stage.height;
            Rect _r = Rect.MinMaxRect(_uv.xMin - _padU, _uv.yMin - _padV, _uv.xMax + _padU, _uv.yMax + _padV);

            float _minW = MIN_CROP_W / stage.width;
            float _minH = MIN_CROP_H / stage.height;
            if (_r.width < _minW) _r = new Rect(_r.center.x - _minW * 0.5f, _r.y, _minW, _r.height);
            if (_r.height < _minH) _r = new Rect(_r.x, _r.center.y - _minH * 0.5f, _r.width, _minH);

            return Rect.MinMaxRect(Mathf.Clamp01(_r.xMin), Mathf.Clamp01(_r.yMin), Mathf.Clamp01(_r.xMax), Mathf.Clamp01(_r.yMax));
        }

        private static Rect ToCropSpace(Rect _uv, Rect _crop)
        {
            float _w = Mathf.Max(0.0001f, _crop.width);
            float _h = Mathf.Max(0.0001f, _crop.height);
            return new Rect((_uv.x - _crop.x) / _w, (_uv.y - _crop.y) / _h, _uv.width / _w, _uv.height / _h);
        }

        private static Texture2D Crop(Texture2D _source, Rect _uv)
        {
            if (null == _source) return null;
            int _x = Mathf.Clamp(Mathf.FloorToInt(_uv.xMin * _source.width), 0, _source.width - 1);
            int _y = Mathf.Clamp(Mathf.FloorToInt(_uv.yMin * _source.height), 0, _source.height - 1);
            int _w = Mathf.Clamp(Mathf.CeilToInt(_uv.width * _source.width), 1, _source.width - _x);
            int _h = Mathf.Clamp(Mathf.CeilToInt(_uv.height * _source.height), 1, _source.height - _y);

            Texture2D _crop = new Texture2D(_w, _h, TextureFormat.RGBA32, false);
            _crop.hideFlags = HideFlags.HideAndDontSave;
            _crop.filterMode = FilterMode.Point;
            _crop.SetPixels(_source.GetPixels(_x, _y, _w, _h));
            _crop.Apply();
            return _crop;
        }
    }

    internal static class LocQAReviewRenderer
    {
        /// <summary>문구 하나를 여러 언어로 한 번에 그린다. (모든 언어를 같은 영역으로 잘라 나란히 비교)</summary>
        public static List<LocQAReviewCell> Render(LocQARenderRequest _request, List<Language> _langs, LocQASettings _settings, out string _error, out string _note)
        {
            using (LocQARenderSession _session = new LocQARenderSession(_settings))
            {
                return _session.Render(_request, _langs, true, true, out _error, out _note);
            }
        }
    }
}
