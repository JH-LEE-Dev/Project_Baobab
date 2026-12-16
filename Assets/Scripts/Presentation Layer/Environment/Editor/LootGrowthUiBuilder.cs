#if UNITY_EDITOR
using System.Collections.Generic;
using PresentationLayer.Environment;
using PresentationLayer.UISystem;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 전리품 성장 UI 에셋 구성기. 여러 번 실행해도 같은 결과로 맞춘다.
///  1) LootGrowthVisualData.asset 생성/갱신(단계별 아우라 색 + 증가량 표 + 마법 씨앗 스프라이트 - MagicalSeedVisualBuilder)
///  2) HUD_LootReveal.prefab에 성장 줄(TMP_Growth)과 증가량 묶음(GrowthChange: 머리표 + 최대 2줄) 추가 + 참조 연결
///  3) LootPillar.prefab에 LootGrowthVisualData 연결
/// </summary>
public static class LootGrowthUiBuilder
{
    private const string DataPath = "Assets/Scriptable Obj/LootData/LootGrowthVisualData.asset";
    private const string RevealPrefabPath = "Assets/Prefabs/UI/LootInfo/HUD_LootReveal.prefab";
    private const string PillarPrefabPath = "Assets/Prefabs/Objects/LootPillar/LootPillar.prefab";
    private const string SpriteAssetPath = "Assets/TextMesh Pro/Resources/Sprite Assets/LootGrowthIcons.asset";

    // 1단계 초록 5BE070, 2단계 연보라 B79CEB, 3단계 금 FFC94A (HDR 강도 2.0)
    private static readonly Color[] TierColorsSrgb =
    {
        new Color(0x5B / 255f, 0xE0 / 255f, 0x70 / 255f),
        new Color(0xB7 / 255f, 0x9C / 255f, 0xEB / 255f),
        new Color(0xFF / 255f, 0xC9 / 255f, 0x4A / 255f),
    };

    private const float AuraIntensity = 2f;

    [MenuItem("LumberBoy/UI/Build Loot Growth UI")]
    public static void Build()
    {
        LootGrowthVisualData _data = BuildVisualData();
        BuildRevealPrefab(_data);
        BuildPillarPrefab(_data);

        AssetDatabase.SaveAssets();
        Debug.Log("[LootGrowthUiBuilder] 완료: LootGrowthVisualData / HUD_LootReveal(성장 줄) / LootPillar 연결. 임시 스프라이트 "
            + _data.PlaceholderCount + "개");
    }

    // 증가량 표(데이터 에셋)와 전리품 화면 프리팹의 성장 줄·증가량 묶음만 다시 맞춘다. 마법 씨앗 스프라이트 등 나머지는 건드리지 않는다.
    [MenuItem("LumberBoy/UI/Build Loot Growth Change Only")]
    public static void BuildGrowthChangeOnly()
    {
        LootGrowthVisualData _data = AssetDatabase.LoadAssetAtPath<LootGrowthVisualData>(DataPath);

        if (null == _data)
        {
            Debug.LogError("[LootGrowthUiBuilder] LootGrowthVisualData.asset을 찾지 못했습니다. 먼저 'Build Loot Growth UI'를 실행하세요.");
            return;
        }

        _data.SetEditorChangeRows(BuildChangeRows());
        EditorUtility.SetDirty(_data);
        AssetDatabase.SaveAssetIfDirty(_data);

        BuildRevealPrefab(_data);

        AssetDatabase.SaveAssets();
        Debug.Log("[LootGrowthUiBuilder] 완료: 증가량 표 / HUD_LootReveal(성장 줄 + 증가량 묶음)");
    }

    private static LootGrowthVisualData BuildVisualData()
    {
        LootGrowthVisualData _data = AssetDatabase.LoadAssetAtPath<LootGrowthVisualData>(DataPath);

        if (null == _data)
        {
            _data = ScriptableObject.CreateInstance<LootGrowthVisualData>();
            AssetDatabase.CreateAsset(_data, DataPath);
        }

        Color[] _colors = new Color[LootGrowthVisualData.MaxTier];

        for (int i = 0; i < _colors.Length; i++)
        {
            Color _c = TierColorsSrgb[i] * AuraIntensity;
            _c.a = 1f;
            _colors[i] = _c;
        }

        // 스프라이트는 마법 씨앗 리소스(Assets/Graphics/Magical Seed)에서 채운다
        List<LootGrowthVisualData.TierSprite> _sprites = null != _data.EditorTierSprites
            ? _data.EditorTierSprites : new List<LootGrowthVisualData.TierSprite>();

        _data.SetEditorData(_colors, _sprites);
        _data.SetEditorChangeRows(BuildChangeRows());
        EditorUtility.SetDirty(_data);
        AssetDatabase.SaveAssetIfDirty(_data);
        MagicalSeedVisualBuilder.Build();
        return _data;
    }

    // 성장 한 칸 전환(1 → 2, 2 → 3)의 증가량 표. 용암은 꽃이 없어 씨앗 → 나무(1 → 3)를 한 칸으로 둔다.
    // 1 → 3은 코드가 두 전환을 합쳐 계산한다(LootGrowthVisualData.GetChangeRows). 기획 수치를 바꾸면 이 표도 함께 고친다.
    private static List<LootGrowthVisualData.GrowthChangeRow> BuildChangeRows()
    {
        List<LootGrowthVisualData.GrowthChangeRow> _rows = new List<LootGrowthVisualData.GrowthChangeRow>(16);

        // 바람개비: 쿨타임 4초 → 3초 → 2.5초, 나무에서 대시 횟수 1회 증가
        _rows.Add(NumberRow(LootType.LostAndFoundBox, 1, 2, "growth_change_dash_cooldown", 4f, 3f));
        _rows.Add(PhraseRow(LootType.LostAndFoundBox, 2, 3, "growth_change_dash_charges"));
        _rows.Add(NumberRow(LootType.LostAndFoundBox, 2, 3, "growth_change_dash_cooldown", 3f, 2.5f));

        // 몽글: 증폭 수치 20% → 30% → 50%, 데미지 증가
        _rows.Add(NumberRow(LootType.SporePotion, 1, 2, "growth_change_spore_amplify", 20f, 30f));
        _rows.Add(PhraseRow(LootType.SporePotion, 1, 2, "growth_change_damage_up"));
        _rows.Add(NumberRow(LootType.SporePotion, 2, 3, "growth_change_spore_amplify", 30f, 50f));
        _rows.Add(PhraseRow(LootType.SporePotion, 2, 3, "growth_change_damage_up"));

        // 별비: 유성 15개 → 20개 → 25개, 지속 시간 3초 → 4초 → 5초
        _rows.Add(NumberRow(LootType.StarCompass, 1, 2, "growth_change_meteor_count", 15f, 20f));
        _rows.Add(NumberRow(LootType.StarCompass, 1, 2, "growth_change_meteor_duration", 3f, 4f));
        _rows.Add(NumberRow(LootType.StarCompass, 2, 3, "growth_change_meteor_count", 20f, 25f));
        _rows.Add(NumberRow(LootType.StarCompass, 2, 3, "growth_change_meteor_duration", 4f, 5f));

        // 용암: 씨앗 → 나무 한 번에 범위(주변 → 화면 전체)·데미지(나무 최대 체력 10% → 15%, InDungeonObjectManager quakeTier1/3MaxHpRatio 임시값과 맞춰야 함)
        _rows.Add(PhraseRow(LootType.ObsidianCharm, 1, 3, "growth_change_quake_range"));
        _rows.Add(NumberRow(LootType.ObsidianCharm, 1, 3, "growth_change_quake_damage", 10f, 15f));

        return _rows;
    }

    private static LootGrowthVisualData.GrowthChangeRow NumberRow(LootType _lootType, int _fromTier, int _toTier, string _locKey, float _fromValue, float _toValue)
    {
        return new LootGrowthVisualData.GrowthChangeRow
        {
            lootType = _lootType,
            fromTier = _fromTier,
            toTier = _toTier,
            locKey = _locKey,
            hasValues = true,
            fromValue = _fromValue,
            toValue = _toValue,
        };
    }

    private static LootGrowthVisualData.GrowthChangeRow PhraseRow(LootType _lootType, int _fromTier, int _toTier, string _locKey)
    {
        return new LootGrowthVisualData.GrowthChangeRow
        {
            lootType = _lootType,
            fromTier = _fromTier,
            toTier = _toTier,
            locKey = _locKey,
            hasValues = false,
        };
    }

    // 이름/설명(TextField)은 기존 값 그대로 두고, 성장 줄만 DimBG 아래쪽에 별도 마스크(GrowthMask)로 둔다.
    // TextField의 위치/크기/이름/설명 위치는 원래 값(80,-5 / 360x100 / 35 / -15)이며, 여기서도 그 값으로 맞춘다.
    private static readonly Vector2 TextFieldPos = new Vector2(80f, -5f + TextShiftUp);
    private static readonly Vector2 TextFieldSize = new Vector2(360f, 100f);
    private const float NameY = 35f;
    private const float DescY = -15f;

    // 띠(DimBG/DissolveBG)는 120 -> 144(중심 0, 72 ~ -72)로 두고, 이름/설명/성장 줄 묶음(TextField, GrowthMask)을
    // TextShiftUp만큼 위로 올려 위 여백을 줄이고 성장 줄 아래 여백을 확보한다. 기둥(IMG_Pillar)과 코드가 쓰는
    // 절대 좌표(pillarStartY/pillarTargetY)는 원래 값 그대로다.
    private const float BandHeight = 144f;
    private const float TextShiftUp = 20f;
    private const float GrowthLineHeight = 16f;

    // 성장 줄 마스크: 높이 34, 중심은 화면 y 230(띠 중심 180 기준 -50). 증가량 2줄(기준선 227 / 244)과 1줄·평소 줄(위 줄과 같은 기준선)이 이 안에 들어간다.
    // 글자 칸 4개는 세로 정렬을 Baseline으로 고정해 칸 세로 중심이 곧 글자 기준선이다(언어·줄 내용에 따라 기준선이 흔들리지 않는다).
    // 마스크 중심 기준 기준선 Y: 위 줄 +3, 아래 줄 -14(Lorem 폰트 12개 언어의 종전 Middle 정렬 화면 위치 유지, 종전 Y 9 / -5에 Lorem 기준선 오프셋 -6을 더한 값). 아래 줄은 2026-12-16 -11 → -14: 간격 17이라야 윗줄 아래 꼬리(g p y ç ş)와 아랫줄 위 부호(ż š ě â)·숫자 머리 사이에 1px이 남는다.
    // 평소 줄·1줄 미리보기·2줄 미리보기 첫 줄을 같은 높이 3으로 맞춰 교차 페이드 때 꽃+숫자 머리표가 위아래로 움직이지 않게 한다.
    private const float GrowthMaskHeight = 34f;
    private const float GrowthMaskY = -50f;
    private const float GrowthNormalLineY = 3f;
    private const float GrowthChangeTopRowY = 3f;
    private const float GrowthChangeBottomRowY = -14f;
    private const float GrowthChangeSingleRowY = 3f;
    private const float GrowthHeadWidthPreview = 36f;
    private const float GrowthHeadWidthJustGrown = 20f;

    // 평소 ↔ 미리보기 전환(F7 안 B): 새 줄은 알파 1 + 글자별 등장(TMPInlineStyleAnimator.PlayRevealBounce), 이전 줄만 0.1초에 사라진다.
    // 등장 속도(애니메이터 직렬화 값): 평소 줄·증가량 줄은 0.24 / 0.1(마지막 글자까지 약 0.34초), 머리표(꽃+숫자)는 0.05 / 0.1(거의 바로). 크기 변화 없이 알파만(시작 배율 1,1).
    private const float GrowthFadeOutDuration = 0.1f;
    private const float GrowthRevealTotalLine = 0.24f;
    private const float GrowthRevealTotalHead = 0.05f;
    private const float GrowthRevealCharacter = 0.1f;
    private static readonly Vector2 GrowthRevealStartScale = new Vector2(1f, 1f);
    private const float PillarRestY = -14f;
    private const float PillarStartY = -110f;
    private const float PillarTargetY = -14f;

    private static void BuildRevealPrefab(LootGrowthVisualData _data)
    {
        GameObject _root = PrefabUtility.LoadPrefabContents(RevealPrefabPath);

        try
        {
            Transform _dim = _root.transform.Find("DimBG");
            Transform _field = null != _dim ? _dim.Find("TextField") : null;
            Transform _desc = null != _field ? _field.Find("TMP_Description") : null;
            Transform _name = null != _field ? _field.Find("TMP_Name") : null;

            if (null == _dim || null == _field || null == _desc || null == _name)
            {
                Debug.LogError("[LootGrowthUiBuilder] HUD_LootReveal 계층(DimBG/TextField/TMP_Name, TMP_Description)을 찾지 못했습니다.");
                return;
            }

            // 0) 띠 두께: DimBG(마스크)와 DissolveBG를 같은 높이로 맞춘다(중심은 그대로)
            RectTransform _dimRt = (RectTransform)_dim;
            _dimRt.sizeDelta = new Vector2(_dimRt.sizeDelta.x, BandHeight);
            _dimRt.anchoredPosition = new Vector2(_dimRt.anchoredPosition.x, 0f);

            Transform _pillar = _dim.Find("IMG_Pillar");

            if (null != _pillar)
            {
                RectTransform _pillarRt = (RectTransform)_pillar;
                _pillarRt.anchoredPosition = new Vector2(_pillarRt.anchoredPosition.x, PillarRestY);
            }

            Transform _dissolve = _root.transform.Find("DissolveBG");

            if (null != _dissolve)
            {
                RectTransform _dissolveRt = (RectTransform)_dissolve;
                _dissolveRt.sizeDelta = new Vector2(_dissolveRt.sizeDelta.x, BandHeight);
                _dissolveRt.anchoredPosition = new Vector2(_dissolveRt.anchoredPosition.x, 0f);
            }

            Transform _sliceBg = _root.transform.Find("SliceBG");

            if (null != _sliceBg)
            {
                RectTransform _sliceRt = (RectTransform)_sliceBg;
                _sliceRt.sizeDelta = new Vector2(_sliceRt.sizeDelta.x, BandHeight);
                _sliceRt.anchoredPosition = new Vector2(_sliceRt.anchoredPosition.x, 0f);

                // 조각(BG_k): 높이 = 띠 높이 / 조각 수, 중심 Y = (k - (조각 수 - 1) * 0.5) * 조각 높이 (BG_0이 맨 아래)
                int _sliceCount = 0;

                for (int i = 0; i < _sliceBg.childCount; i++)
                {
                    if (true == _sliceBg.GetChild(i).name.StartsWith("BG_"))
                    {
                        _sliceCount++;
                    }
                }

                if (0 < _sliceCount)
                {
                    float _pieceHeight = BandHeight / _sliceCount;

                    for (int i = 0; i < _sliceBg.childCount; i++)
                    {
                        Transform _piece = _sliceBg.GetChild(i);

                        if (false == _piece.name.StartsWith("BG_"))
                        {
                            continue;
                        }

                        int _pieceIndex;

                        if (false == int.TryParse(_piece.name.Substring(3), out _pieceIndex))
                        {
                            continue;
                        }

                        RectTransform _pieceRt = (RectTransform)_piece;
                        _pieceRt.sizeDelta = new Vector2(_pieceRt.sizeDelta.x, _pieceHeight);
                        _pieceRt.anchoredPosition = new Vector2(_pieceRt.anchoredPosition.x, (_pieceIndex - (_sliceCount - 1) * 0.5f) * _pieceHeight);
                    }
                }
            }

            // 1) 이름/설명 영역을 원래 값으로 복원
            RectTransform _fieldRt = (RectTransform)_field;
            _fieldRt.anchoredPosition = TextFieldPos;
            _fieldRt.sizeDelta = TextFieldSize;
            ((RectTransform)_name).anchoredPosition = new Vector2(0f, NameY);
            ((RectTransform)_desc).anchoredPosition = new Vector2(0f, DescY);

            // 2) 성장 줄 마스크(TextField와 같은 가로 위치/폭, DimBG 아래쪽)
            Transform _maskTf = _dim.Find("GrowthMask");

            if (null == _maskTf)
            {
                GameObject _maskGo = new GameObject("GrowthMask", typeof(RectTransform), typeof(UnityEngine.UI.RectMask2D));
                _maskGo.layer = _dim.gameObject.layer;
                _maskTf = _maskGo.transform;
                _maskTf.SetParent(_dim, false);
                _maskTf.SetSiblingIndex(_field.GetSiblingIndex() + 1);
            }

            RectTransform _maskRt = (RectTransform)_maskTf;
            _maskRt.anchorMin = new Vector2(0.5f, 0.5f);
            _maskRt.anchorMax = new Vector2(0.5f, 0.5f);
            _maskRt.pivot = new Vector2(0.5f, 0.5f);
            _maskRt.sizeDelta = new Vector2(TextFieldSize.x, GrowthMaskHeight);
            _maskRt.anchoredPosition = new Vector2(TextFieldPos.x, GrowthMaskY);

            // 3) 성장 텍스트: 예전에 TextField 아래에 만들어 둔 것이 있으면 옮기고, 없으면 설명 복제
            Transform _growth = _maskTf.Find("TMP_Growth");

            if (null == _growth)
            {
                Transform _old = _field.Find("TMP_Growth");

                if (null != _old)
                {
                    _old.SetParent(_maskTf, false);
                    _growth = _old;
                }
                else
                {
                    GameObject _go = Object.Instantiate(_desc.gameObject, _maskTf);
                    _go.name = "TMP_Growth";
                    _growth = _go.transform;
                }
            }

            RectTransform _growthRt = (RectTransform)_growth;
            _growthRt.anchorMin = new Vector2(0f, 0.5f);
            _growthRt.anchorMax = new Vector2(0f, 0.5f);
            _growthRt.pivot = new Vector2(0f, 0.5f);
            _growthRt.anchoredPosition = new Vector2(0f, GrowthNormalLineY);
            _growthRt.sizeDelta = new Vector2(TextFieldSize.x, GrowthLineHeight);

            TMP_Text _text = _growth.GetComponent<TMP_Text>();
            _text.text = string.Empty;
            _text.verticalAlignment = VerticalAlignmentOptions.Baseline;
            _text.spriteAsset = AssetDatabase.LoadAssetAtPath<TMP_SpriteAsset>(SpriteAssetPath);
            RebindInlineAnimator(_growth, _text, GrowthRevealTotalLine);

            // 평소/최대 줄과 증가량 묶음이 교차 페이드하므로 각자 알파 그룹을 둔다.
            CanvasGroup _growthGroup = GetOrAddCanvasGroup(_growth.gameObject);

            // 4) 증가량 묶음(GrowthChange): 머리표 1칸 + 줄 2칸. 모두 평소 줄(TMP_Growth)과 같은 폰트·머티리얼·애니메이터 설정을 복제하고,
            //    줄바꿈 없이 한 줄로 둔다. 위치(머리표 칸 폭, 줄 기준선)는 HUD_LootReveal이 상태에 맞춰 정한다.
            Transform _changeTf = _maskTf.Find("GrowthChange");

            if (null == _changeTf)
            {
                GameObject _changeGo = new GameObject("GrowthChange", typeof(RectTransform), typeof(CanvasGroup));
                _changeGo.layer = _maskTf.gameObject.layer;
                _changeTf = _changeGo.transform;
                _changeTf.SetParent(_maskTf, false);
            }

            RectTransform _changeRt = (RectTransform)_changeTf;
            _changeRt.anchorMin = new Vector2(0f, 0.5f);
            _changeRt.anchorMax = new Vector2(0f, 0.5f);
            _changeRt.pivot = new Vector2(0f, 0.5f);
            _changeRt.anchoredPosition = Vector2.zero;
            _changeRt.sizeDelta = new Vector2(TextFieldSize.x, GrowthMaskHeight);
            CanvasGroup _changeGroup = GetOrAddCanvasGroup(_changeTf.gameObject);

            TMP_Text _head = EnsureChangeText(_changeTf, "TMP_GrowthHead", _growth.gameObject, GrowthHeadWidthPreview, new Vector2(0f, GrowthChangeTopRowY), GrowthRevealTotalHead);
            float _rowWidth = TextFieldSize.x - GrowthHeadWidthPreview;
            TMP_Text _row0 = EnsureChangeText(_changeTf, "TMP_GrowthRow0", _growth.gameObject, _rowWidth, new Vector2(GrowthHeadWidthPreview, GrowthChangeTopRowY), GrowthRevealTotalLine);
            TMP_Text _row1 = EnsureChangeText(_changeTf, "TMP_GrowthRow1", _growth.gameObject, _rowWidth, new Vector2(GrowthHeadWidthPreview, GrowthChangeBottomRowY), GrowthRevealTotalLine);

            _head.transform.SetSiblingIndex(0);
            _row0.transform.SetSiblingIndex(1);
            _row1.transform.SetSiblingIndex(2);

            HUD_LootReveal _reveal = _root.GetComponent<HUD_LootReveal>();
            SerializedObject _so = new SerializedObject(_reveal);
            _so.FindProperty("lootGrowthText").objectReferenceValue = _text;
            _so.FindProperty("growthVisualData").objectReferenceValue = _data;
            _so.FindProperty("lootGrowthCanvasGroup").objectReferenceValue = _growthGroup;
            _so.FindProperty("lootGrowthChangeRoot").objectReferenceValue = _changeRt;
            _so.FindProperty("lootGrowthChangeCanvasGroup").objectReferenceValue = _changeGroup;
            _so.FindProperty("lootGrowthChangeHeadText").objectReferenceValue = _head;
            SerializedProperty _rowsProp = _so.FindProperty("lootGrowthChangeRowTexts");
            _rowsProp.arraySize = 2;
            _rowsProp.GetArrayElementAtIndex(0).objectReferenceValue = _row0;
            _rowsProp.GetArrayElementAtIndex(1).objectReferenceValue = _row1;
            _so.FindProperty("growthHeadWidthPreview").floatValue = GrowthHeadWidthPreview;
            _so.FindProperty("growthHeadWidthJustGrown").floatValue = GrowthHeadWidthJustGrown;
            _so.FindProperty("growthChangeTopRowY").floatValue = GrowthChangeTopRowY;
            _so.FindProperty("growthChangeBottomRowY").floatValue = GrowthChangeBottomRowY;
            _so.FindProperty("growthChangeSingleRowY").floatValue = GrowthChangeSingleRowY;
            _so.FindProperty("growthFadeOutDuration").floatValue = GrowthFadeOutDuration;
            _so.FindProperty("pillarStartY").floatValue = PillarStartY;
            _so.FindProperty("pillarTargetY").floatValue = PillarTargetY;
            _so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(_root, RevealPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(_root);
        }
    }

    // 복제된 애니메이터의 tmpText 참조가 원본을 가리키지 않게 자기 자신으로 다시 건다.
    private static void RebindInlineAnimator(Transform _target, TMP_Text _text, float _revealTotalDuration)
    {
        TMPInlineStyleAnimator _anim = _target.GetComponent<TMPInlineStyleAnimator>();

        if (null == _anim)
        {
            return;
        }

        SerializedObject _aso = new SerializedObject(_anim);
        _aso.FindProperty("tmpText").objectReferenceValue = _text;
        _aso.FindProperty("revealTotalDuration").floatValue = _revealTotalDuration;
        _aso.FindProperty("revealCharacterDuration").floatValue = GrowthRevealCharacter;
        _aso.FindProperty("revealStartScale").vector2Value = GrowthRevealStartScale;
        _aso.ApplyModifiedPropertiesWithoutUndo();
    }

    private static CanvasGroup GetOrAddCanvasGroup(GameObject _go)
    {
        CanvasGroup _group = _go.GetComponent<CanvasGroup>();

        if (null == _group)
        {
            _group = _go.AddComponent<CanvasGroup>();
        }

        return _group;
    }

    // 증가량 묶음 안의 글자 칸(머리표/줄)을 이름으로 찾고, 없으면 평소 줄(_template)을 복제해 만든다. 왼쪽 정렬 한 줄(줄바꿈 없음).
    private static TMP_Text EnsureChangeText(Transform _parent, string _name, GameObject _template, float _width, Vector2 _pos, float _revealTotalDuration)
    {
        Transform _tf = _parent.Find(_name);

        if (null == _tf)
        {
            GameObject _go = Object.Instantiate(_template, _parent);
            _go.name = _name;
            _tf = _go.transform;
        }

        RectTransform _rt = (RectTransform)_tf;
        _rt.anchorMin = new Vector2(0f, 0.5f);
        _rt.anchorMax = new Vector2(0f, 0.5f);
        _rt.pivot = new Vector2(0f, 0.5f);
        _rt.anchoredPosition = _pos;
        _rt.sizeDelta = new Vector2(_width, GrowthLineHeight);

        // 복제 원본에 붙은 알파 그룹은 묶음 쪽 그룹과 겹치므로 복제본에서는 지운다.
        CanvasGroup _copiedGroup = _tf.GetComponent<CanvasGroup>();

        if (null != _copiedGroup)
        {
            Object.DestroyImmediate(_copiedGroup);
        }

        TMP_Text _text = _tf.GetComponent<TMP_Text>();
        _text.text = string.Empty;
        _text.textWrappingMode = TextWrappingModes.NoWrap;
        _text.verticalAlignment = VerticalAlignmentOptions.Baseline;
        _text.spriteAsset = AssetDatabase.LoadAssetAtPath<TMP_SpriteAsset>(SpriteAssetPath);
        RebindInlineAnimator(_tf, _text, _revealTotalDuration);
        return _text;
    }

    private static void BuildPillarPrefab(LootGrowthVisualData _data)
    {
        GameObject _root = PrefabUtility.LoadPrefabContents(PillarPrefabPath);

        try
        {
            LootDisplayObject _display = _root.GetComponentInChildren<LootDisplayObject>(true);

            if (null == _display)
            {
                Debug.LogError("[LootGrowthUiBuilder] LootPillar.prefab에서 LootDisplayObject를 찾지 못했습니다.");
                return;
            }

            SerializedObject _so = new SerializedObject(_display);
            SerializedProperty _prop = _so.FindProperty("growthVisualData");

            // 이미 연결돼 있으면 다시 저장하지 않는다. 프리팹을 다시 저장하면 정렬 레이어 인덱스(m_SortingLayer)가
            // 정규화되어 이번 작업과 무관한 diff가 생긴다.
            if (_data == _prop.objectReferenceValue)
            {
                return;
            }

            _prop.objectReferenceValue = _data;
            _so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(_root, PillarPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(_root);
        }
    }
}
#endif
