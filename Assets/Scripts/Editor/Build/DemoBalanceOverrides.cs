using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 데모 빌드에만 공용 밸런스 값 일부를 1.0.4 데모 때 값으로 되돌려 넣습니다.
///
/// [왜 필요한가]
/// 2026-12-14, 데모를 본편 브랜치에서 빌드하기로 했습니다(비주얼·전리품·최적화를 함께 싣기 위해).
/// 그런데 원목 가치 배율·가공 배율·보석 나무 체력 배율·대지역 경험치처럼 데모와 정식이 같이 쓰는 값이
/// 그 사이 정식 밸런싱으로 바뀌었습니다. 데모 특성 가격(SkillDataBase_Demo)은 그대로라 이 값만 바뀌면 데모 경제가 달라집니다.
/// 값을 데이터 쪽에 둘로 나누면 정식 작업자가 고칠 곳이 늘어나므로, 빌드 때만 바꿔 넣습니다.
///
/// [어떻게]
/// DemoBalanceOverrides.txt 에 GameStatBuildGuard 기준값 파일과 같은 키("출처|오브젝트|필드 경로 = 값")로 적습니다.
/// - 실제 쓰기: DemoContentStripper 가 데모 빌드 직전에 Apply 로 쓰고, 자기 백업으로 빌드 뒤 원본을 되돌립니다.
/// - 검사·승인: GameStatBuildGuard 가 데모 값을 읽을 때 OverlayForGuard 로 같은 값을 덮어 읽습니다.
///   그래서 데모 기준값 파일에는 "데모에 실릴 값"이 남고, 스탯 검사 메뉴도 빌드와 같은 결과를 냅니다.
/// 키가 가리키는 필드를 못 찾으면(이름·구조 변경) 검사와 빌드가 모두 멈춥니다. 조용히 빠지지 않게 하기 위해서입니다.
/// </summary>
public static class DemoBalanceOverrides
{
    public const string FILE_PATH = "Assets/Scripts/Editor/Build/DemoBalanceOverrides.txt";
    private const string TAG = "[DemoBalance]";

    /// <summary>파일의 항목을 적힌 순서대로 읽습니다. 형식이 틀린 줄과 중복 키는 _errors 에 남깁니다.</summary>
    public static List<KeyValuePair<string, string>> Read(List<string> _errors)
    {
        List<KeyValuePair<string, string>> _entries = new List<KeyValuePair<string, string>>();
        string _path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", FILE_PATH));

        if (false == File.Exists(_path))
        {
            _errors.Add($"{TAG} 데모 밸런스 파일이 없습니다: {FILE_PATH}");
            return _entries;
        }

        HashSet<string> _seen = new HashSet<string>(StringComparer.Ordinal);
        string[] _lines = File.ReadAllLines(_path, Encoding.UTF8);

        for (int i = 0; i < _lines.Length; i++)
        {
            string _line = _lines[i].Trim();
            if (0 == _line.Length || '#' == _line[0]) continue;

            // 키에 '=' 가 들어가므로(treeType=BirchTree) 기준값 파일처럼 마지막 " = " 로 나눈다.
            int _eq = _line.LastIndexOf(" = ", StringComparison.Ordinal);

            if (0 >= _eq)
            {
                _errors.Add($"{TAG} {FILE_PATH} {i + 1}번째 줄의 형식이 틀렸습니다: {_line}");
                continue;
            }

            string _key = _line.Substring(0, _eq);

            if (false == _seen.Add(_key))
            {
                _errors.Add($"{TAG} {FILE_PATH} 에 같은 키가 두 번 있습니다: {_key}");
                continue;
            }

            _entries.Add(new KeyValuePair<string, string>(_key, _line.Substring(_eq + 3)));
        }

        return _entries;
    }

    /// <summary>GameStatBuildGuard 가 읽은 현재 값에 데모 값을 덮어씁니다. 키가 없으면 오류입니다.</summary>
    public static void OverlayForGuard(Dictionary<string, string> _current, List<string> _errors)
    {
        List<KeyValuePair<string, string>> _entries = Read(_errors);

        for (int i = 0; i < _entries.Count; i++)
        {
            if (false == _current.ContainsKey(_entries[i].Key))
            {
                _errors.Add($"{TAG} 데모 밸런스 대상 필드를 찾지 못했습니다: {_entries[i].Key} (이름·구조가 바뀌었다면 {FILE_PATH} 를 고치십시오)");
                continue;
            }

            _current[_entries[i].Key] = _entries[i].Value;
        }
    }

    /// <summary>
    /// 데모 값을 에셋에 씁니다(저장은 부르는 쪽이 합니다). 바꿀 에셋은 처음 고치기 전에 _backup 을 부르고,
    /// _backup 이 false 를 돌려주면(복원 추적 대상이 아님) 고치지 않습니다. 바꾼 항목 수를 돌려줍니다.
    /// </summary>
    public static int Apply(Func<string, bool> _backup, Action<string> _fail)
    {
        List<string> _errors = new List<string>();
        List<KeyValuePair<string, string>> _entries = Read(_errors);
        for (int i = 0; i < _errors.Count; i++) _fail(_errors[i]);

        int _changed = 0;

        for (int i = 0; i < _entries.Count; i++)
        {
            string _key = _entries[i].Key;
            string _value = _entries[i].Value;

            if (false == TryResolve(_key, out SerializedObject _so, out SerializedProperty _p, out string _assetPath, out string _error))
            {
                _fail(_error);
                continue;
            }

            if (true == GameStatBuildGuard.SameValue(Format(_p), _value)) continue;

            if (false == _backup(_assetPath))
            {
                _fail($"{TAG} {_assetPath} 는 빌드 뒤 복원 대상이 아니라 고치지 않았습니다. DemoContentStripper.TRACKED_ASSET_PATHS 에 넣으십시오. ({_key})");
                continue;
            }

            if (false == TrySet(_p, _value, out _error))
            {
                _fail($"{TAG} {_key}: {_error}");
                continue;
            }

            _so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(_so.targetObject);
            _changed++;
        }

        return _changed;
    }

    /// <summary>에셋의 현재 값이 데모 값과 다른 항목을 돌려줍니다. Apply 뒤 실제로 들어갔는지 확인할 때 씁니다.</summary>
    public static List<string> FindMismatches()
    {
        List<string> _result = new List<string>();
        List<KeyValuePair<string, string>> _entries = Read(_result);

        for (int i = 0; i < _entries.Count; i++)
        {
            if (false == TryResolve(_entries[i].Key, out _, out SerializedProperty _p, out _, out string _error))
            {
                _result.Add(_error);
                continue;
            }

            string _actual = Format(_p);

            if (false == GameStatBuildGuard.SameValue(_actual, _entries[i].Value))
            {
                _result.Add($"{TAG} {_entries[i].Key} = {_actual} (데모 값 {_entries[i].Value} 이 들어가지 않았습니다)");
            }
        }

        return _result;
    }

#region 키 풀기

    /// <summary>GameStatBuildGuard 키를 에셋·컴포넌트·SerializedProperty 로 풉니다. 이름 붙이는 규칙은 가드와 같습니다.</summary>
    private static bool TryResolve(string _key, out SerializedObject _so, out SerializedProperty _p, out string _assetPath, out string _error)
    {
        _so = null;
        _p = null;
        _assetPath = null;

        int _a = _key.IndexOf('|');
        int _b = 0 > _a ? -1 : _key.IndexOf('|', _a + 1);

        if (0 > _b)
        {
            _error = $"{TAG} 키 형식이 틀렸습니다: {_key}";
            return false;
        }

        string _label = _key.Substring(0, _a);
        string _object = _key.Substring(_a + 1, _b - _a - 1);
        string _field = _key.Substring(_b + 1);

        _assetPath = FindAssetPath(_label);

        if (null == _assetPath)
        {
            _error = $"{TAG} 에셋을 찾지 못했습니다: {_label} ({_key})";
            return false;
        }

        UnityEngine.Object _target = _assetPath.EndsWith(".prefab", StringComparison.Ordinal)
            ? FindPrefabComponent(_assetPath, _object)
            : FindDataObject(_assetPath, _object);

        if (null == _target)
        {
            _error = $"{TAG} {_assetPath} 에서 {_object} 를 찾지 못했습니다 ({_key})";
            return false;
        }

        _so = new SerializedObject(_target);
        _p = FindProperty(_so, _field);

        if (null == _p)
        {
            _error = $"{TAG} {_assetPath} {_object} 에서 필드 {_field} 를 찾지 못했습니다 ({_key})";
            return false;
        }

        _error = null;
        return true;
    }

    private static string FindAssetPath(string _label)
    {
        string[] _extensions = { ".prefab", ".asset" };

        for (int i = 0; i < _extensions.Length; i++)
        {
            string _path = "Assets/" + _label + _extensions[i];
            if (null != AssetDatabase.GetMainAssetTypeAtPath(_path)) return _path;
        }

        return null;
    }

    private static UnityEngine.Object FindPrefabComponent(string _assetPath, string _object)
    {
        GameObject _root = AssetDatabase.LoadAssetAtPath<GameObject>(_assetPath);
        if (null == _root) return null;

        MonoBehaviour[] _components = _root.GetComponentsInChildren<MonoBehaviour>(true);
        Dictionary<string, int> _seen = new Dictionary<string, int>(StringComparer.Ordinal);

        for (int i = 0; i < _components.Length; i++)
        {
            MonoBehaviour _component = _components[i];

            if (null == _component) continue;
            if (false == GameStatBuildGuard.IsGameScript(_component)) continue;

            string _name = GameStatBuildGuard.HierarchyPath(_component.transform, _root.transform) + ":" + _component.GetType().Name;
            _seen.TryGetValue(_name, out int _count);
            _seen[_name] = _count + 1;

            if (0 < _count) _name += "#" + _count;
            if (_name == _object) return _component;
        }

        return null;
    }

    private static UnityEngine.Object FindDataObject(string _assetPath, string _object)
    {
        UnityEngine.Object[] _assets = AssetDatabase.LoadAllAssetsAtPath(_assetPath);

        for (int i = 0; i < _assets.Length; i++)
        {
            ScriptableObject _data = _assets[i] as ScriptableObject;

            if (null == _data) continue;
            if (false == GameStatBuildGuard.IsGameScript(_data)) continue;

            string _name = AssetDatabase.IsMainAsset(_data) ? _data.GetType().Name : _data.GetType().Name + "(" + _data.name + ")";
            if (_name == _object) return _data;
        }

        return null;
    }

    /// <summary>"a[x=Y].b[3].c" 꼴의 필드 경로를 따라갑니다. 대괄호 안은 가드의 배열 원소 이름(ElementLabel, 겹치면 #순번)입니다.</summary>
    private static SerializedProperty FindProperty(SerializedObject _so, string _path)
    {
        SerializedProperty _p = null;
        int _i = 0;

        while (_i < _path.Length)
        {
            if ('[' == _path[_i])
            {
                int _close = _path.IndexOf(']', _i);
                if (0 > _close || null == _p || false == _p.isArray) return null;

                _p = FindElement(_p, _path.Substring(_i + 1, _close - _i - 1));
                if (null == _p) return null;

                _i = _close + 1;
                continue;
            }

            if ('.' == _path[_i])
            {
                _i++;
                continue;
            }

            int _end = _i;
            while (_end < _path.Length && '.' != _path[_end] && '[' != _path[_end]) _end++;

            string _name = _path.Substring(_i, _end - _i);
            _p = null == _p ? _so.FindProperty(_name) : _p.FindPropertyRelative(_name);
            if (null == _p) return null;

            _i = _end;
        }

        return _p;
    }

    private static SerializedProperty FindElement(SerializedProperty _array, string _label)
    {
        HashSet<string> _labels = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < _array.arraySize; i++)
        {
            SerializedProperty _element = _array.GetArrayElementAtIndex(i);
            string _name = GameStatBuildGuard.ElementLabel(_element, i);

            if (false == _labels.Add(_name)) _name += "#" + i;
            if (_name == _label) return _element;
        }

        return null;
    }

#endregion

#region 값 읽기·쓰기

    /// <summary>가드와 같은 글자로 값을 읽습니다. 끝 값(숫자·불·열거형·벡터)이 아니면 null 입니다.</summary>
    private static string Format(SerializedProperty _p)
    {
        Dictionary<string, string> _one = new Dictionary<string, string>(StringComparer.Ordinal);
        GameStatBuildGuard.ReadProperty(_p.Copy(), "v", _one);
        return _one.TryGetValue("v", out string _value) ? _value : null;
    }

    private static bool TrySet(SerializedProperty _p, string _value, out string _error)
    {
        _error = null;
        CultureInfo _inv = CultureInfo.InvariantCulture;

        switch (_p.propertyType)
        {
            case SerializedPropertyType.Integer:
                if (false == long.TryParse(_value, NumberStyles.Integer, _inv, out long _l)) break;
                _p.longValue = _l;
                return true;

            case SerializedPropertyType.Float:
                if (false == float.TryParse(_value, NumberStyles.Float, _inv, out float _f)) break;
                _p.floatValue = _f;
                return true;

            case SerializedPropertyType.Boolean:
                if ("1" != _value && "0" != _value) break;
                _p.boolValue = "1" == _value;
                return true;

            case SerializedPropertyType.Enum:
                int _index = Array.IndexOf(_p.enumNames, _value);
                if (0 > _index) break;
                _p.enumValueIndex = _index;
                return true;

            case SerializedPropertyType.Vector2:
            case SerializedPropertyType.Vector2Int:
            case SerializedPropertyType.Vector3:
                float[] _v = ParseVector(_value);
                if (null == _v) break;

                if (SerializedPropertyType.Vector2 == _p.propertyType && 2 == _v.Length) { _p.vector2Value = new Vector2(_v[0], _v[1]); return true; }
                if (SerializedPropertyType.Vector2Int == _p.propertyType && 2 == _v.Length) { _p.vector2IntValue = new Vector2Int((int)_v[0], (int)_v[1]); return true; }
                if (SerializedPropertyType.Vector3 == _p.propertyType && 3 == _v.Length) { _p.vector3Value = new Vector3(_v[0], _v[1], _v[2]); return true; }
                break;

            default:
                _error = $"이 형식({_p.propertyType})은 데모 밸런스로 바꿀 수 없습니다";
                return false;
        }

        _error = $"값 '{_value}' 를 {_p.propertyType} 로 읽지 못했습니다";
        return false;
    }

    /// <summary>"(a, b)" / "(a, b, c)" 를 읽습니다. 가드가 벡터를 적는 형식과 같습니다.</summary>
    private static float[] ParseVector(string _value)
    {
        string _s = _value.Trim();
        if (2 > _s.Length || '(' != _s[0] || ')' != _s[_s.Length - 1]) return null;

        string[] _parts = _s.Substring(1, _s.Length - 2).Split(',');
        float[] _v = new float[_parts.Length];

        for (int i = 0; i < _parts.Length; i++)
        {
            if (false == float.TryParse(_parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out _v[i])) return null;
        }

        return _v;
    }

#endregion
}
