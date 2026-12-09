using System;
using System.IO;
using UnityEngine;

/// <summary>
/// 키 바인딩 오버라이드의 파일 영속성만 담당합니다.
/// SettingsRepository와 동일하게 평문 JSON, 임시 파일 교체 저장 방식을 씁니다.
/// </summary>
public static class KeyBindingRepository
{
    private const int CURRENT_VERSION = 1;
    private const string TEMP_SUFFIX = ".tmp";

    [Serializable]
    private class KeyBindingFileModel
    {
        public int version;
        public string overridesJson;
    }

    /// <summary>
    /// 저장된 바인딩 오버라이드 JSON(InputActionAsset.SaveBindingOverridesAsJson 결과)을 읽습니다.
    /// Loaded가 아니면 호출부는 기본 바인딩을 그대로 쓰면 됩니다.
    /// Unreadable은 파일이 있는데 지금 읽지 못한 것(잠금 등)이라 내용은 멀쩡할 수 있습니다. 이 상태에서
    /// 기본 바인딩으로 저장하면 유저가 바꿔 둔 키를 지워 버리므로, 호출부는 저장 전에 다시 읽어 봐야 합니다.
    /// </summary>
    public static EKeyBindingLoadResult TryLoad(out string _overridesJson)
    {
        _overridesJson = null;

        try
        {
            string _path = GamePaths.KeyBindingsFile;
            if (false == File.Exists(_path)) return EKeyBindingLoadResult.NotLoaded;

            if (false == SafeFileIO.TryReadAllText(_path, out string _json, out Exception _readError))
            {
                // 못 읽었을 뿐이므로 파일은 그대로 둔다. 이번 실행은 기본 바인딩으로 진행하고, 저장할 때 다시 읽어
                // 파일 위에 이번 실행에서 바꾼 키만 얹는다(InputReader.RecoverUnreadableKeyBindingFile).
                Debug.LogWarning(GamePaths.Redact($"[KeyBindingRepository] Could not read the key binding file; using defaults for this run: {_readError.Message}"));
                return EKeyBindingLoadResult.Unreadable;
            }

            if (string.IsNullOrEmpty(_json)) return EKeyBindingLoadResult.NotLoaded;

            KeyBindingFileModel _model = JsonUtility.FromJson<KeyBindingFileModel>(_json);
            if (null == _model || string.IsNullOrEmpty(_model.overridesJson)) return EKeyBindingLoadResult.NotLoaded;

            if (CURRENT_VERSION != _model.version)
            {
                Debug.LogWarning($"[KeyBindingRepository] Version mismatch (file={_model.version}, current={CURRENT_VERSION}). Using defaults.");
                return EKeyBindingLoadResult.NotLoaded;
            }

            _overridesJson = _model.overridesJson;
            return EKeyBindingLoadResult.Loaded;
        }
        catch (Exception _e)
        {
            // 키 바인딩 파일 하나 때문에 게임이 부팅되지 않는 상황을 만들지 않는다.
            Debug.LogWarning(GamePaths.Redact($"[KeyBindingRepository] Load failed, using defaults: {_e.Message}"));
            _overridesJson = null;
            return EKeyBindingLoadResult.NotLoaded;
        }
    }

    /// <summary>
    /// 바인딩 오버라이드 JSON을 저장합니다.
    /// 임시 파일에 먼저 쓰고 교체하므로, 저장 도중 강제 종료되어도 기존 파일이 손상되지 않습니다.
    /// 파일에 실제로 기록했으면 true, 쓰기·교체에 실패했으면 false를 돌려줍니다.
    /// </summary>
    public static bool Save(string _overridesJson)
    {
        string _path = GamePaths.KeyBindingsFile;
        string _tempPath = _path + TEMP_SUFFIX;

        KeyBindingFileModel _model = new KeyBindingFileModel
        {
            version = CURRENT_VERSION,
            overridesJson = _overridesJson
        };

        if (SafeFileIO.TryWriteAllText(_tempPath, JsonUtility.ToJson(_model, true), out Exception _error)
         && SafeFileIO.TryReplaceOrMove(_tempPath, _path, null, out _error))
        {
            return true;
        }

        Debug.LogError(GamePaths.Redact($"[KeyBindingRepository] Save failed: {_error.Message}"));

        SafeFileIO.CleanUpTempFile(_tempPath);
        return false;
    }
}

public enum EKeyBindingLoadResult
{
    /// <summary>읽어서 쓸 수 있는 오버라이드를 얻었습니다.</summary>
    Loaded,

    /// <summary>파일이 없거나, 비었거나, 버전이 다르거나, 깨졌습니다. 기본 바인딩으로 진행하고 덮어써도 됩니다.</summary>
    NotLoaded,

    /// <summary>파일은 있는데 지금 읽지 못했습니다(잠금 · 권한 등). 내용은 멀쩡할 수 있어 덮어쓰면 안 됩니다.</summary>
    Unreadable
}
