using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace LocalizationQA
{
    /// <summary>
    /// 게임이 제공하는 해상도와, 그 해상도에서 UI 캔버스가 실제로 갖는 크기.
    ///
    /// UI 캔버스는 PixelPerfectCanvasScaleApplier가 "화면 세로 / 360을 반올림한 정수 배율"로 그린다.
    /// 그래서 16:9 해상도는 모두 640×360, 16:10은 640×400 캔버스가 되고, 전체화면은 모니터에 따라
    /// 683×384(1366×768), 853×360(2560×1080)처럼 달라진다. 툴은 이 캔버스 크기로 UI를 띄워야 게임과 같다.
    /// </summary>
    internal static class LocQAResolution
    {
        internal struct Preset
        {
            public string label;
            public int width;
            public int height;

            public Vector2 CanvasSize
            {
                get
                {
                    int _scale = SettingsData.GetPixelScale(width, height);

                    // 좁은 화면을 Windowbox로 자르면 UI는 잘린 안쪽(카메라 영역)에만 놓인다. (CroppedAreaFitter)
                    if (true == SettingsData.IsWindowboxRequired(width, height))
                    {
                        RectInt _view = SettingsData.GetCameraViewPixelRect(width, height);
                        return new Vector2((float)_view.width / _scale, (float)_view.height / _scale);
                    }

                    return new Vector2((float)width / _scale, (float)height / _scale);
                }
            }
        }

        // 전체화면은 옵션의 해상도 목록을 쓰지 않고 모니터 해상도를 그대로 쓰므로, 흔한 모니터 해상도를 따로 둔다.
        private static readonly Vector2Int[] FullscreenMonitors =
        {
            new Vector2Int(1366, 768),
            new Vector2Int(1440, 900),
            new Vector2Int(1600, 900),
            new Vector2Int(1680, 1050),
            new Vector2Int(2880, 1800),   // 16:10 고해상도 노트북. 세로 배율로는 보이는 폭 576이라 4배로 낮춰 640×400만 그린다.
            new Vector2Int(2256, 1504),   // 3:2 노트북. 3배로 낮춰 640×400
            new Vector2Int(1024, 768),    // 4:3. 1배로 낮춰 640×400
            new Vector2Int(1280, 1024),
            new Vector2Int(2560, 1080),
            new Vector2Int(3440, 1440),
            new Vector2Int(3840, 1600),
            new Vector2Int(3840, 2160)
        };

        private static List<Preset> presets;
        private static GUIContent[] labels;

        public static List<Preset> All
        {
            get
            {
                if (null == presets) Build();
                return presets;
            }
        }

        public static GUIContent[] Labels
        {
            get
            {
                if (null == labels)
                {
                    labels = new GUIContent[All.Count];
                    for (int i = 0; i < labels.Length; i++)
                    {
                        Vector2 _canvas = All[i].CanvasSize;
                        labels[i] = new GUIContent($"{All[i].label}  (캔버스 {_canvas.x:0.#}×{_canvas.y:0.#})");
                    }
                }
                return labels;
            }
        }

        public static Preset Get(int _index)
        {
            List<Preset> _all = All;
            return _all[Mathf.Clamp(_index, 0, _all.Count - 1)];
        }

        /// <summary>기본값: 1920×1080 창모드 (가장 흔한 환경)</summary>
        public static int DefaultIndex
        {
            get
            {
                List<Preset> _all = All;
                for (int i = 0; i < _all.Count; i++)
                {
                    if (1920 == _all[i].width && 1080 == _all[i].height) return i;
                }
                return 0;
            }
        }

        private static void Build()
        {
            presets = new List<Preset>(24);

            Array _values = Enum.GetValues(typeof(EResolution));
            for (int i = 0; i < _values.Length; i++)
            {
                EResolution _res = (EResolution)_values.GetValue(i);
                SettingsData.GetResolutionSize(_res, out int _w, out int _h);
                presets.Add(new Preset { label = $"창모드 {_w}×{_h}", width = _w, height = _h });
            }

            for (int i = 0; i < FullscreenMonitors.Length; i++)
            {
                Vector2Int _m = FullscreenMonitors[i];
                presets.Add(new Preset { label = $"전체화면 · 모니터 {_m.x}×{_m.y}", width = _m.x, height = _m.y });
            }
        }
    }

    /// <summary>
    /// 문구에 따라 크기를 코드로 직접 맞추는 UI는, 툴에서도 게임 코드의 바로 그 메서드를 불러 똑같이 맞춘다.
    /// 레이아웃 그룹·ContentSizeFitter로 맞추는 UI는 레이아웃 재계산만으로 같아지므로 여기 없다.
    /// (새로 그런 UI가 생기면 여기에 한 줄 추가하면 된다. 메서드는 런타임 서비스에 의존하지 않아야 한다)
    /// </summary>
    internal static class LocQALayoutHooks
    {
        private static readonly (string type, string method)[] Hooks =
        {
            // 좁은 화면(가로 640 미만)에서 동의 패널 제목·본문 칸 폭을 화면에 맞춘다. (토글 맞춤보다 먼저)
            ("UI_InitialSetupPopup", "FitConsentPanelToVisibleWidth"),
            // 동의 토글 두 개의 폭·높이를 레이블 문구의 preferred 크기로 맞춘다.
            ("UI_InitialSetupPopup", "SnapConsentTogglesPixelPerfect"),
            // 좁은 화면 맞춤: 지역 배너를 화면 왼쪽 끝을 따라 옮긴다.
            ("HUD_Message", "FitToVisibleWidth"),
            // 좁은 화면 맞춤: 오프닝 대사 칸 왼쪽을 화면 끝을 따라 들인다.
            ("UI_OpeningProduction", "FitToVisibleWidth"),
            // 좁은 화면 맞춤: 전리품 공개의 기둥·글 묶음을 옮기고 모자라면 글 칸 폭을 줄인다.
            ("HUD_LootReveal", "FitToVisibleWidth"),
            // 좁은 화면 맞춤: 지역 이동 팝업 폭을 8px 단위로 줄이고 하위 지역 칸을 같이 줄인다.
            ("HUD_PopupNav_Main", "FitToVisibleWidth"),
            // 좁은 화면 맞춤: 저장 확인 중 문구가 한 줄로 잘릴 때만 칸 폭을 보이는 폭으로 줄여 줄바꿈한다.
            ("UIView_SaveCheck", "FitCheckingTextToVisibleWidth"),
            // 좁은 화면 맞춤: 옵션 창이 실제로 잘릴 때만(640×400도 못 그리는 아주 작은 화면) 탭·행 폭을 줄이고 창을 화면 가운데로 옮긴다.
            ("UI_Option", "FitToVisibleWidth"),
        };

        // 문구를 인자로 받아 크기를 맞추는 메서드. 게임은 문구를 넣는 순간 그 문구로 부르므로, 툴은 칸에 들어간 문구로 부른다.
        // (컴포넌트, 메서드(string 하나), 문구를 꺼낼 TMP_Text 필드)
        private static readonly (string type, string method, string textField)[] TextHooks =
        {
            // 경고 팝업: 메시지 칸 폭을 "한 줄 폭"과 maxMessageWidth(280) 중 작은 값으로 묶어, 넘으면 280에서 줄을 바꾼다. (UI_WarningPopup.ShowWarning)
            ("UI_WarningPopup", "ApplyMessageWidth", "messageText"),
        };

        // 화면을 띄운 직후 한 번만 실행해, 등장 연출이 끝난 상태로 맞춘다. (순서대로 실행)
        // 프리팹에는 연출용 가림막이 켜진 채로 저장되어 있어서, 그대로 그리면 실제 화면과 다르다.
        private static readonly (string type, string method)[] SetupHooks =
        {
            // 특성 화면(TentUI): 원형으로 열리는 연출의 검은 가림막(CircleMask·CircleRevealDim)을 연출 종료 상태로.
            ("UI_TentAbilityComponent", "BeginCircleReveal"),
            ("UI_TentAbilityComponent", "EndCircleRevealImmediately"),
        };

        // 앞 창이 열려 있으면 게임이 감추는 뒤 창. 칸이 앞 창 안에 있을 때만 뒤 창을 감춘다.
        // 프리팹에는 둘 다 켜진 채 저장되어 있어서, 그대로 그리면 뒤 창이 비쳐 보인다.
        private static readonly (string front, string hidden)[] CoverRules =
        {
            // ESC 화면: 옵션 창을 열면 ESC 메뉴는 닫힘 연출로 사라진다. (UIView_ESC.OnOptionButtonClicked → UI_EscapeMenu.PlayCloseProduction)
            ("UI_Option", "UI_EscapeMenu"),
        };

        // 한 화면 안에서 단계별로 한 패널만 보이는 UI. (컴포넌트, 칸이 들어 있는 패널 필드, 그때 감춰지는 필드들)
        // 프리팹에는 모든 단계의 패널이 켜진 채 저장되어 있어 겹쳐 보인다.
        private static readonly (string type, string front, string[] hidden)[] PhaseRules =
        {
            // 첫 실행 팝업: 1단계 언어 선택 동안 동의 패널·동의 확인 버튼은 꺼져 있다. (UI_InitialSetupPopup.Show)
            ("UI_InitialSetupPopup", "languagePanel", new[] { "consentPanel", "confirmButton" }),
            // 2단계 동의로 넘어가면 언어 패널을 끈다. (UI_InitialSetupPopup.SetupConsentPanelOnTransition)
            ("UI_InitialSetupPopup", "consentPanel", new[] { "languagePanel", "languageConfirmButton" }),
            // 옵션 컨트롤 탭: 입력 장치에 따라 키보드 목록과 패드 목록 중 하나만 켜진다. (UI_Option.RefreshControlTabVisibility)
            ("UI_Option", "keyBindRowContainer", new[] { "gamepadKeyBindRowContainer" }),
            ("UI_Option", "gamepadKeyBindRowContainer", new[] { "keyBindRowContainer" }),
        };

        private const BindingFlags FLAGS = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>
        /// 그릴 언어로 바뀐 게임 화면처럼 맞춘다. 언어를 넘길 때마다 앱 언어가 바로 바뀌고 그 언어의 이름 라벨만 켜지는 UI가 대상이다.
        ///  - 첫 실행 팝업: 선택 위치를 그 언어로 옮기고 게임의 UpdateLanguageDisplay를 실행 (그 언어 이름 라벨만 켜고 영어 부제를 바꿈)
        /// </summary>
        public static void RunLanguage(GameObject _root, Language _lang)
        {
            MonoBehaviour[] _behaviours = _root.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < _behaviours.Length; i++)
            {
                MonoBehaviour _b = _behaviours[i];
                if (null == _b || "UI_InitialSetupPopup" != _b.GetType().Name) continue;

                try
                {
                    Type _type = _b.GetType();
                    Array _bindings = _type.GetField("languageBindings", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(null) as Array;
                    FieldInfo _index = _type.GetField("languageIndex", FLAGS);
                    MethodInfo _update = _type.GetMethod("UpdateLanguageDisplay", FLAGS, null, Type.EmptyTypes, null);
                    if (null == _bindings || null == _index || null == _update) continue;

                    EOptionLanguage _option = LocQALanguages.ToOption(_lang);
                    for (int k = 0; k < _bindings.Length; k++)
                    {
                        object _binding = _bindings.GetValue(k);
                        if (false == Equals(_binding.GetType().GetField("Language").GetValue(_binding), _option)) continue;
                        _index.SetValue(_b, k);
                        _update.Invoke(_b, null);

                        // 점 커서도 현재 점 위로. (게임의 SnapLanguageDotCursor와 같다. 그 메서드는 DOTween을 건드려
                        // 에디터에서 DOTween 오브젝트가 생길 수 있으므로 위치 맞추기만 따라 한다)
                        RectTransform _cursor = _type.GetField("languageDotCursor", FLAGS)?.GetValue(_b) as RectTransform;
                        Array _dots = _type.GetField("languageDots", FLAGS)?.GetValue(_b) as Array;
                        if (null != _cursor && null != _dots && k < _dots.Length && _dots.GetValue(k) is Graphic _dot && null != _dot)
                        {
                            _cursor.SetParent(_dot.rectTransform, false);
                            _cursor.anchoredPosition = Vector2.zero;
                        }
                        break;
                    }
                }
                catch (Exception _e)
                {
                    Debug.LogWarning($"[LocalizationQA] UI_InitialSetupPopup 언어 표시 맞추기 실패: {_e.InnerException?.Message ?? _e.Message}");
                }
            }
        }

        /// <summary>칸(_target)이 들어 있는 창 때문에 게임에서 감춰지는 다른 창들.</summary>
        public static List<GameObject> CoveredWindows(Transform _target, Transform _root)
        {
            List<GameObject> _result = new List<GameObject>(2);
            for (int r = 0; r < CoverRules.Length; r++)
            {
                if (false == HasAncestorOfType(_target, _root, CoverRules[r].front)) continue;

                MonoBehaviour[] _behaviours = _root.GetComponentsInChildren<MonoBehaviour>(true);
                for (int i = 0; i < _behaviours.Length; i++)
                {
                    MonoBehaviour _b = _behaviours[i];
                    if (null == _b || _b.GetType().Name != CoverRules[r].hidden) continue;
                    if (true == _target.IsChildOf(_b.transform)) continue; // 칸을 품은 창은 감추지 않는다
                    _result.Add(_b.gameObject);
                }
            }

            for (int r = 0; r < PhaseRules.Length; r++)
            {
                MonoBehaviour[] _behaviours = _root.GetComponentsInChildren<MonoBehaviour>(true);
                for (int i = 0; i < _behaviours.Length; i++)
                {
                    MonoBehaviour _b = _behaviours[i];
                    if (null == _b || _b.GetType().Name != PhaseRules[r].type) continue;

                    GameObject _front = FieldObject(_b, PhaseRules[r].front);
                    if (null == _front || false == _target.IsChildOf(_front.transform)) continue;

                    for (int h = 0; h < PhaseRules[r].hidden.Length; h++)
                    {
                        GameObject _hidden = FieldObject(_b, PhaseRules[r].hidden[h]);
                        if (null != _hidden && false == _target.IsChildOf(_hidden.transform)) _result.Add(_hidden);
                    }
                }
            }
            return _result;
        }

        private static GameObject FieldObject(MonoBehaviour _owner, string _field)
        {
            object _value = _owner.GetType().GetField(_field, FLAGS)?.GetValue(_owner);
            if (_value is Component _component && null != _component) return _component.gameObject;
            if (_value is GameObject _go && null != _go) return _go;
            return null;
        }

        private static bool HasAncestorOfType(Transform _target, Transform _root, string _typeName)
        {
            for (Transform _t = _target; null != _t; _t = _t.parent)
            {
                MonoBehaviour[] _behaviours = _t.GetComponents<MonoBehaviour>();
                for (int i = 0; i < _behaviours.Length; i++)
                {
                    if (null != _behaviours[i] && _behaviours[i].GetType().Name == _typeName) return true;
                }
                if (_t == _root) break;
            }
            return false;
        }

        /// <summary>화면을 띄운 직후 한 번 실행한다. (등장 연출 종료 상태)</summary>
        public static void RunSetup(GameObject _root)
        {
            RunList(_root, SetupHooks);
        }

        /// <returns>훅을 하나라도 실행했으면 true (레이아웃을 한 번 더 계산해야 한다)</returns>
        public static bool Run(GameObject _root)
        {
            bool _ran = RunList(_root, Hooks);
            if (true == RunTextHooks(_root)) _ran = true;
            return _ran;
        }

        private static bool RunTextHooks(GameObject _root)
        {
            bool _ran = false;
            MonoBehaviour[] _behaviours = _root.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < _behaviours.Length; i++)
            {
                MonoBehaviour _b = _behaviours[i];
                if (null == _b) continue;

                string _typeName = _b.GetType().Name;
                for (int h = 0; h < TextHooks.Length; h++)
                {
                    if (TextHooks[h].type != _typeName) continue;

                    FieldInfo _field = _b.GetType().GetField(TextHooks[h].textField, FLAGS);
                    MethodInfo _method = _b.GetType().GetMethod(TextHooks[h].method, FLAGS, null, new[] { typeof(string) }, null);
                    if (null == _field || null == _method) continue;

                    TMPro.TMP_Text _text = _field.GetValue(_b) as TMPro.TMP_Text;
                    if (null == _text || true == string.IsNullOrEmpty(_text.text)) continue;

                    try
                    {
                        _method.Invoke(_b, new object[] { _text.text });
                        _ran = true;
                    }
                    catch (Exception _e)
                    {
                        Debug.LogWarning($"[LocalizationQA] {_typeName}.{TextHooks[h].method} 실행 실패: {_e.InnerException?.Message ?? _e.Message}");
                    }
                }
            }
            return _ran;
        }

        private static bool RunList(GameObject _root, (string type, string method)[] _hooks)
        {
            bool _ran = false;
            MonoBehaviour[] _behaviours = _root.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < _behaviours.Length; i++)
            {
                MonoBehaviour _b = _behaviours[i];
                if (null == _b) continue;

                string _typeName = _b.GetType().Name;
                for (int h = 0; h < _hooks.Length; h++)
                {
                    if (_hooks[h].type != _typeName) continue;

                    MethodInfo _method = _b.GetType().GetMethod(_hooks[h].method, FLAGS, null, Type.EmptyTypes, null);
                    if (null == _method) continue;

                    try
                    {
                        _method.Invoke(_b, null);
                        _ran = true;
                    }
                    catch (Exception _e)
                    {
                        Debug.LogWarning($"[LocalizationQA] {_typeName}.{_hooks[h].method} 실행 실패: {_e.InnerException?.Message ?? _e.Message}");
                    }
                }
            }
            return _ran;
        }
    }
}
