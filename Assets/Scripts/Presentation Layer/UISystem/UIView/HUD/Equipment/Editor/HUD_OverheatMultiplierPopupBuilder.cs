#if UNITY_EDITOR
using PresentationLayer.UISystem.UIView.HUD.Equipment;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 불씨 획득 배율 표시(HUD_OverheatMultiplierPopup) 구성기. 여러 번 실행해도 같은 결과로 맞춘다.
///  1) HUD_OverheatMultiplierPopup.prefab: 월드 캔버스(1/32 배율, 정렬 -1) + 공격력 줄 · 공격속도 줄(과열 게이지와 같은 아이콘 · 숫자 · 간격)
///  2) GameInstaller.prefab의 EmberItemController.multiplierPopupPrefab에 연결
///
///  HUD_OverheatMultiplierPopup (월드 캔버스, CanvasGroup)
///   └ Visual                떠오름 대상
///      ├ DamageRow (36x16)  아이콘 + x배율, 위 줄
///      └ SpeedRow  (36x16)  아이콘 + x배율, 아래 줄(14px 아래, 게이지와 같은 간격)
/// </summary>
public static class HUD_OverheatMultiplierPopupBuilder
{
    private const string SpriteDir = "Assets/Graphics/HUD/Bar/HeatBar/";
    private const string NumberSheetPath = "Assets/Graphics/Font/SmallCurrencyNum.png";
    private const string PrefabDir = "Assets/Prefabs/UI/HUD/Equipment";
    private const string PrefabPath = PrefabDir + "/HUD_OverheatMultiplierPopup.prefab";
    private const string InstallerPrefabPath = "Assets/Prefabs/Installer/Installer/GameInstaller.prefab";

    private const float PixelsPerUnit = 32f;
    // 같은 WorldUI 레이어의 WorldCanvas(말풍선 등, 정렬 0)보다 뒤에 그린다. WorldCanvasEnabler는 레이어만 바꾸고 정렬은 건드리지 않는다.
    private const int SortingOrder = -1;

    // 과열 게이지(HUD_HeatGaugeBuilder)와 같은 줄 규격
    private static readonly Vector2 RowSize = new Vector2(36f, 16f);
    private const float RowGap = 14f;     // 게이지의 공격력 줄 · 공격속도 줄 간격
    private const float ValueLeftX = -2f; // 줄 가운데 기준 배율 왼쪽 끝
    // 줄 가운데 x. 아이콘 칠해진 영역(-16 ~ -5)부터 배율 오른쪽 끝(x1.00 15 ~ x2.00 이상 17)까지라 그대로 두면 캐릭터 가운데에 온다.
    private const float RowCenterX = 0f;

    [MenuItem("LumberBoy/HUD/Build Overheat Multiplier Popup")]
    public static void Build()
    {
        Sprite _damageIcon = AssetDatabase.LoadAssetAtPath<Sprite>(SpriteDir + "HeatBar_DamageIcon.png");
        Sprite _speedIcon = AssetDatabase.LoadAssetAtPath<Sprite>(SpriteDir + "HeatBar_AttackSpeedIcon.png");
        Sprite[] _glyphs = LoadGlyphSprites();

        if (null == _damageIcon || null == _speedIcon || null == _glyphs)
        {
            Debug.LogError("[HUD_OverheatMultiplierPopupBuilder] 스프라이트를 찾지 못했습니다.");
            return;
        }

        HUD_OverheatMultiplierPopup _prefab = BuildPrefab(_damageIcon, _speedIcon, _glyphs);
        WireInstaller(_prefab);
        Debug.Log("[HUD_OverheatMultiplierPopupBuilder] 완료: " + PrefabPath + " / " + InstallerPrefabPath);
    }

    private static HUD_OverheatMultiplierPopup BuildPrefab(Sprite _damageIcon, Sprite _speedIcon, Sprite[] _glyphs)
    {
        if (false == AssetDatabase.IsValidFolder(PrefabDir))
            AssetDatabase.CreateFolder("Assets/Prefabs/UI/HUD", "Equipment");

        GameObject _root = new GameObject("HUD_OverheatMultiplierPopup", typeof(RectTransform));

        try
        {
            RectTransform _rootRt = (RectTransform)_root.transform;
            _rootRt.sizeDelta = new Vector2(RowSize.x, RowSize.y + RowGap);
            _rootRt.pivot = new Vector2(0.5f, 0.5f);
            _rootRt.localScale = new Vector3(1f / PixelsPerUnit, 1f / PixelsPerUnit, 1f);

            Canvas _canvas = _root.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvas.sortingOrder = SortingOrder;
            WorldCanvasEnabler _enabler = _root.AddComponent<WorldCanvasEnabler>();
            CanvasGroup _group = _root.AddComponent<CanvasGroup>();
            _group.interactable = false;
            _group.blocksRaycasts = false;
            _group.alpha = 0f;
            HUD_OverheatMultiplierPopup _popup = _root.AddComponent<HUD_OverheatMultiplierPopup>();

            RectTransform _visual = NewRect("Visual", _rootRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, _rootRt.sizeDelta);

            HUD_HeatNumber _damage;
            HUD_HeatNumber _speed;
            RectTransform _damageRow = NewRow("DamageRow", _visual, new Vector2(RowCenterX, RowGap * 0.5f), _damageIcon, _glyphs, out _damage);
            RectTransform _speedRow = NewRow("SpeedRow", _visual, new Vector2(RowCenterX, -RowGap * 0.5f), _speedIcon, _glyphs, out _speed);

            SerializedObject _eso = new SerializedObject(_enabler);
            _eso.FindProperty("canvas").objectReferenceValue = _canvas;
            _eso.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject _so = new SerializedObject(_popup);
            _so.FindProperty("canvasEnabler").objectReferenceValue = _enabler;
            _so.FindProperty("canvasGroup").objectReferenceValue = _group;
            _so.FindProperty("visualRoot").objectReferenceValue = _visual;
            _so.FindProperty("damageRow").objectReferenceValue = _damageRow;
            _so.FindProperty("speedRow").objectReferenceValue = _speedRow;
            _so.FindProperty("damageNumber").objectReferenceValue = _damage;
            _so.FindProperty("speedNumber").objectReferenceValue = _speed;
            _so.ApplyModifiedPropertiesWithoutUndo();

            GameObject _saved = PrefabUtility.SaveAsPrefabAsset(_root, PrefabPath);
            return _saved.GetComponent<HUD_OverheatMultiplierPopup>();
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(_root);
        }
    }

    private static void WireInstaller(HUD_OverheatMultiplierPopup _prefab)
    {
        GameObject _installer = AssetDatabase.LoadAssetAtPath<GameObject>(InstallerPrefabPath);
        EmberItemController _controller = null != _installer ? _installer.GetComponentInChildren<EmberItemController>(true) : null;

        if (null == _controller)
        {
            Debug.LogError("[HUD_OverheatMultiplierPopupBuilder] GameInstaller에서 EmberItemController를 찾지 못했습니다.");
            return;
        }

        SerializedObject _so = new SerializedObject(_controller);
        _so.FindProperty("multiplierPopupPrefab").objectReferenceValue = _prefab;

        if (true == _so.ApplyModifiedPropertiesWithoutUndo())
        {
            EditorUtility.SetDirty(_installer);
            AssetDatabase.SaveAssetIfDirty(_installer);
        }
    }

    // 시트 순서가 1~9, 0, '.', 'x' 이므로 _0~_8이 1~9, _9가 0, _10이 점, _11이 x (HUD_HeatGaugeBuilder와 같은 규칙)
    private static Sprite[] LoadGlyphSprites()
    {
        UnityEngine.Object[] _all = AssetDatabase.LoadAllAssetsAtPath(NumberSheetPath);
        Sprite[] _glyphs = new Sprite[HUD_HeatNumber.GlyphCount];

        for (int i = 0; i < _all.Length; i++)
        {
            Sprite _sp = _all[i] as Sprite;

            if (null == _sp)
                continue;

            string _n = _sp.name;
            int _k = int.Parse(_n.Substring(_n.LastIndexOf('_') + 1));

            if (_k <= 8)
                _glyphs[_k + 1] = _sp;
            else if (9 == _k)
                _glyphs[0] = _sp;
            else if (10 == _k)
                _glyphs[HUD_HeatNumber.GlyphDot] = _sp;
            else if (11 == _k)
                _glyphs[HUD_HeatNumber.GlyphX] = _sp;
        }

        for (int i = 0; i < _glyphs.Length; i++)
        {
            if (null == _glyphs[i])
                return null;
        }

        return _glyphs;
    }

    private static RectTransform NewRow(string _name, Transform _parent, Vector2 _pos, Sprite _icon, Sprite[] _glyphs, out HUD_HeatNumber _number)
    {
        RectTransform _row = NewRect(_name, _parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), _pos, RowSize);

        float _half = RowSize.x * 0.5f;
        RectTransform _iconRt = NewRect("Icon", _row, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-_half, 0f), new Vector2(16f, 16f));
        Image _iconImage = _iconRt.gameObject.AddComponent<Image>();
        _iconImage.sprite = _icon;
        _iconImage.raycastTarget = false;

        _number = NewNumber("Value", _row, new Vector2(ValueLeftX, 0f), _glyphs);
        return _row;
    }

    private static HUD_HeatNumber NewNumber(string _name, Transform _parent, Vector2 _pos, Sprite[] _glyphs)
    {
        RectTransform _rt = NewRect(_name, _parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), _pos, Vector2.zero);
        HUD_HeatNumber _number = _rt.gameObject.AddComponent<HUD_HeatNumber>();

        RectTransform _glyphRt = NewRect("Glyphs", _rt, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1f, 8f));
        RawImage _raw = _glyphRt.gameObject.AddComponent<RawImage>();
        _raw.raycastTarget = false;
        _raw.enabled = false;

        SerializedObject _so = new SerializedObject(_number);
        _so.FindProperty("image").objectReferenceValue = _raw;
        _so.FindProperty("align").enumValueIndex = (int)HUD_HeatNumber.EAlign.Left;
        SerializedProperty _gp = _so.FindProperty("glyphSprites");
        _gp.arraySize = _glyphs.Length;

        for (int i = 0; i < _glyphs.Length; i++)
        {
            _gp.GetArrayElementAtIndex(i).objectReferenceValue = _glyphs[i];
        }

        _so.ApplyModifiedPropertiesWithoutUndo();
        return _number;
    }

    private static RectTransform NewRect(string _name, Transform _parent, Vector2 _pivot, Vector2 _anchor, Vector2 _pos, Vector2 _size)
    {
        GameObject _go = new GameObject(_name, typeof(RectTransform));
        RectTransform _rt = (RectTransform)_go.transform;
        _rt.SetParent(_parent, false);
        _rt.anchorMin = _anchor;
        _rt.anchorMax = _anchor;
        _rt.pivot = _pivot;
        _rt.sizeDelta = _size;
        _rt.anchoredPosition = _pos;
        return _rt;
    }
}
#endif
