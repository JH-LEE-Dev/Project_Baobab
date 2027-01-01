using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// 데모 빌드에서 미공개 스테이지의 콘텐츠를 빼냅니다.
///
/// [왜 필요한가]
/// 데모는 Town과 WideGreenForest까지만 갈 수 있지만(HUD_PopupNav_Main), 던전은 씬 하나를
/// 데이터로 갈아끼우는 구조라 나머지 숲의 에셋까지 전부 빌드에 실립니다. 플레이로는 닿을 수
/// 없어도 파일을 뜯으면 그대로 보이므로, 아직 공개하지 않은 BGM과 나무 그림이 새어 나갑니다.
///
/// [어떻게 빼는가]
/// 이 에셋들은 데이터베이스 ScriptableObject 한 곳에서만 참조됩니다.
///   - Stage2/3/4 BGM  -> AudioDatabase.sounds
///   - 미공개 나무 그림 -> TreeVisualDataBase.treeVisualDatas
///   - 미공개 원석/주괴 그림 -> GameInstaller 프리팹의 GemOreItemController.gemOreTypeDatas
///                              + 같은 프리팹의 BlastFurnaceManager.recipes
///   - 미공개 원석 재화 아이콘 -> UI_BlastFurnaceStatus 프리팹(용광로 HUD)
///                              + CurrencyCounterHUD 프리팹(재화 카운터)의 iconEntries
/// 그래서 빌드 직전에 이 에셋들에서 해당 항목만 지우면, 스프라이트와 오디오 클립이 아무에게도
/// 참조되지 않아 빌드에서 자연히 빠집니다. 빌드가 끝나면 원본으로 되돌립니다.
///
/// 씬을 건드리는 IProcessSceneWithReport 쪽이 더 안전해 보이지만 쓸 수 없습니다. 나무는
/// Tree.prefab이 데이터베이스를 직접 들고 있고, 프리팹은 씬이 아니라 에셋으로 실리기 때문에
/// 씬 콜백에서는 손이 닿지 않습니다. 원본을 고쳤다 되돌리는 방식이 유일한 방법입니다.
///
/// [무엇이 안전한가]
/// 지울 대상은 DensityDataBase에서 "데모에서 갈 수 있는 맵이 쓰는 나무"를 읽어 그 여집합으로
/// 정합니다. 하드코딩이 아니라 실제 배치 데이터를 따르므로, 나무를 옮기거나 추가해도 따라옵니다.
/// 설령 잘못 지워도 그 대상은 데모에서 도달할 수 없는 맵 전용이라 데모 플레이에는 영향이 없습니다.
///
/// 원석도 같은 방식입니다. 어떤 원석이 실제로 떨어질 수 있는지는 GemOreItemController의
/// 드랍 테이블(gemOreDropDatas)이 정하므로, "데모에서 갈 수 있는 맵의 나무"에 대한 줄이 하나도
/// 없는 원석 종류는 데모에서 나올 수 없습니다. 그 종류의 그림만 참조를 끊습니다.
/// 나중에 다이아/프리즘 줄을 채우면 그 그림은 자동으로 다시 남습니다.
///
/// 원석 그림은 용광로 레시피(BlastFurnaceManager.recipes)에도 한 번 더 걸려 있습니다. 한쪽만
/// 끊으면 다른 쪽이 붙잡고 있어 그림이 그대로 빌드에 실리므로 둘을 함께 끊습니다. 주괴 그림은
/// 레시피에만 있어 여기서만 걸러집니다. 용광로 본체 그림은 세 대가 같은 것을 쓰므로(원석 종류와
/// 무관) 제외 대상이 아닙니다.
///
/// [정식판 기능 에셋]
/// 드론·부메랑·과열·회전 베기·별자리처럼 스킬로 여는 기능, 포자·열기처럼 2~4스테이지에만 있는
/// 기능의 프리팹·효과음·VFX도 끊습니다(StripFullOnlyFeatures). 코드는 남지만 데모에서 켜질 수 없는
/// 기능이고, 에셋은 파일을 뜯으면 그대로 보이기 때문입니다. "데모에서 켜질 수 있는가"는
/// 하드코딩하지 않고 데모 스킬 DB(AbilityBuildVariantData.demoSkillDataBase)의 스킬 명령과
/// 데모 최대 맵으로 판정합니다. 데모에 그 기능을 넣으면 자동으로 다시 남습니다.
/// 끊는 필드는 모두 코드가 null을 견디거나(풀 생성 시 null 검사 등) 데모에서 도달하지 않는 경로뿐임을
/// 2026-10-05에 하나씩 확인했습니다. 필드를 새로 추가할 때도 같은 확인을 거치십시오.
///
/// Graphics/VFX/Resources 폴더는 이름이 Resources라 참조와 무관하게 통째로 빌드에 실립니다.
/// 그 안을 Resources.Load로 읽는 코드는 없으므로(전부 인스펙터 참조), 데모 빌드 동안만 폴더 이름을
/// 바꿔 "참조된 것만" 실리게 합니다. 정식판 그림(드론 레이저, 발현 낙인, 별 표식 등)이 이 폴더에 있습니다.
///
/// [빌드가 도중에 죽으면]
/// 원본은 Library 아래에 바이트 그대로 백업해 둡니다. 빌드 후 복구가 원칙이고, 빌드가 비정상
/// 종료돼 백업이 남아 있으면 다음에 에디터가 켜질 때 자동으로 되돌립니다.
/// </summary>
public class DemoContentStripper : IPreprocessBuildWithReport, IPostprocessBuildWithReport
{
    public int callbackOrder => 0;

    private const string AUDIO_DB_PATH = "Assets/Scriptable Obj/Audio/AudioDatabase.asset";
    private const string TREE_VISUAL_DB_PATH = "Assets/Scriptable Obj/TreeVisualData/Tree Visual Data Base.asset";
    private const string DENSITY_DB_PATH = "Assets/Scriptable Obj/DensityData/Density Data Base.asset";
    private const string NAV_PREFAB_PATH = "Assets/Prefabs/UI/MenuPopup/Map/NewNav/HUD_PopupNav_Main.prefab";
    private const string INSTALLER_PREFAB_PATH = "Assets/Prefabs/Installer/Installer/GameInstaller.prefab";
    private const string FURNACE_HUD_PREFAB_PATH = "Assets/Prefabs/UI/WorldPopup/BlastFurnaceUI/UI_BlastFurnaceStatus.prefab";
    private const string CURRENCY_HUD_PREFAB_PATH = "Assets/Prefabs/UI/HUD/Common/CurrencyCounterHUD.prefab";
    private const string CHARACTER_PREFAB_PATH = "Assets/Prefabs/Objects/Character/Character.prefab";
    private const string TREE_PREFAB_PATH = "Assets/Prefabs/Objects/Trees/Tree.prefab";
    private const string OFFROAD_PREFAB_PATH = "Assets/Prefabs/Objects/OffRoadVehicle/OffRoadVehicle.prefab";
    private const string TENT_UI_PREFAB_PATH = "Assets/Prefabs/UI/TentUI/TentUI.prefab";
    private const string LOG_ITEM_DB_PATH = "Assets/Scriptable Obj/ItemData/LogItemData/LogItemTypeDataBase.asset";
    private const string TREE_STAT_DB_PATH = "Assets/Scriptable Obj/TreeStatData/Tree Stat Data Base.asset";
    private const string ABILITY_VARIANT_PATH = "Assets/Scriptable Obj/SkillData/AbilityBuildVariantData.asset";
    private const string RESULT_LOG_ROW_PREFAB_PATH = "Assets/Prefabs/UI/Result/UI_ResultLogRow.prefab";
    private const string INVENTORY_SLOT_PREFAB_PATH = "Assets/Prefabs/UI/Popup/Inventory/Slot.prefab";
    private const string AURA_SETTING_PREFAB_PATH = "Assets/Prefabs/VFX/Item/AuraEffectSetting.prefab";
    private const string TREE_HP_BAR_PREFAB_PATH = "Assets/Prefabs/UI/Unit/OtherHPBar/HPBar_Shield.prefab";

    // 데모 밸런스(DemoBalanceOverrides)가 1.0.4 값으로 바꿔 넣는 에셋 중 위에 없는 것
    private const string LOG_VALUE_DB_PATH = "Assets/Scriptable Obj/ItemData/LogItemData/LogItemValueDataBase.asset";
    private const string CUTTER_PREFAB_PATH = "Assets/Prefabs/Objects/Shop/Cutter.prefab";
    private const string SHOP_PREFAB_PATH = "Assets/Prefabs/Objects/Shop/Shop.prefab";

    // 1.0.4 데모(2026-10-27) 이후 추가된 2~4스테이지·엔딩 그림을 데모·정식 공통 에셋에서 끊는다(2026-12-14 점검으로 발견).
    private const string LOOT_GROWTH_VISUAL_PATH = "Assets/Scriptable Obj/LootData/LootGrowthVisualData.asset";
    private const string LOOT_PILLAR_GLOW_PATH = "Assets/Scriptable Obj/LootData/LootPillarGlowData.asset";
    private const string LOOT_REVEAL_GLOW_PATH = "Assets/Scriptable Obj/LootData/LootRevealGlowData.asset";
    private const string RARE_LOOT_VFX_PATH = "Assets/Scriptable Obj/LootData/RareLootVfxData.asset";
    private const string LOOT_ITEM_DB_PATH = "Assets/Scriptable Obj/LootData/LootItemTypeDataBase.asset";
    private const string SKY_PRODUCTION_PREFAB_PATH = "Assets/Prefabs/UI/SkyProduction/SkyProduction.prefab";
    private const string STAMINA_GROUP_PREFAB_PATH = "Assets/Prefabs/UI/HUD/Buff/HUD_StaminaGroup.prefab";
    private const string BUFF_ICON_TABLE_PATH = "Assets/Prefabs/UI/HUD/Buff/HUD_BuffIconTable.asset";

    // 1.0.5 데모 빌드 추출 검사(2026-12-14)에서 1.0.4 데모에 없던, 데모에서 켜지지 않는 기능의 그림·재질·셰이더가 실린 것을 찾아 끊는다.
    private const string HUD_EQUIPMENT_PREFAB_PATH = "Assets/Prefabs/UI/HUD/Equipment/HUD_Equipment.prefab";
    /// <summary>회전 베기 칼날 셰이더. WhirlwindVFX 가 Shader.Find 로 찾아서 "항상 포함 셰이더"에 등록돼 있다(참조가 없어도 실린다).</summary>
    private const string WHIRLWIND_BLADE_SHADER_PATH = "Assets/Shaders/VFX/WhirlwindBlade.shader";
    /// <summary>빌드 동안 "항상 포함 셰이더"에서 뺀 셰이더 기록(줄마다 "원래 순번\t경로"). 백업 폴더 안에 두어 복구 때 다시 넣는다.</summary>
    private const string ALWAYS_INCLUDED_HOLD_MANIFEST = "_always_included_shaders.txt";
    private const string GRAPHICS_SETTINGS_PATH = "ProjectSettings/GraphicsSettings.asset";
    /// <summary>복구 대상 표(TRACKED_ASSET_PATHS)에 없는 이름이라 일반 파일 복구 루프는 건너뛰고, RestoreAlwaysIncludedShaders 만 씁니다.</summary>
    private const string GRAPHICS_SETTINGS_BACKUP_NAME = "_GraphicsSettings.asset.bak";

    /// <summary>엔딩 문구. Resources 라 참조가 없어도 실리므로 빌드 동안 Resources 밖으로 옮겨 둔다(엔딩 씬은 BuildRunner 가 뺀다).</summary>
    private const string ENDING_LOCALIZATION_PATH = "Assets/Resources/Localization/EndingUI.json";
    private const string ENDING_LOCALIZATION_HOLD_PATH = "Assets/Scripts/Editor/Build/_DemoBuildHold_EndingUI.json";

    /// <summary>
    /// 빌드 후 검사(lockedPathKeywords)의 이름에 걸리지만 데모에 정상으로 실리는 에셋입니다.
    /// 보석 나무 쓰러짐 이펙트(VFX_TreeDead_Gem*_Bottom)가 포자 나무용으로 만든 조각·고리 재질을 같이 씁니다(그림 없는 재질).
    /// </summary>
    private static readonly string[] LOCKED_KEYWORD_EXCEPTIONS =
    {
        "Assets/Graphics/VFX/Materials/TreeDead/M_TreeDead_Spore_BottomChip.mat",
        "Assets/Graphics/VFX/Materials/TreeDead/M_TreeDead_Spore_BottomRing.mat",
    };

    /// <summary>데모 빌드 동안 이름을 바꿔 두는 폴더입니다. 바꾼 이름은 Resources가 아니면 무엇이든 됩니다.</summary>
    private const string VFX_RESOURCES_FOLDER = "Assets/Graphics/VFX/Resources";
    private const string VFX_RESOURCES_HOLD_NAME = "_DemoBuildHold_VFX";
    private const string FOLDER_MOVE_MANIFEST = "_folder_moves.txt";

    private const string BACKUP_FOLDER = "DemoContentStripBackup";

    /// <summary>
    /// 이번 빌드에서 제외를 끝까지 하지 못한 항목입니다. 하나라도 있으면 데모 배포 빌드를 막습니다.
    /// 예전에는 경고만 남기고 넘어가 정식판 콘텐츠가 든 채로 데모가 빌드될 수 있었습니다(fail-open).
    /// 대상 에셋이 옮겨지거나 이름이 바뀌어 못 찾는 경우가 대표적입니다.
    /// </summary>
    private static readonly List<string> failures = new List<string>();

    /// <summary>이번 빌드에서 끊은 미공개 원목 그림 파일 경로입니다. 빌드 후 실제로 빠졌는지 확인합니다(ReportLockedLogSpritesInBuild).</summary>
    private static readonly HashSet<string> lockedLogSpritePaths = new HashSet<string>();

    /// <summary>이번 데모 빌드에서 꺼진 기능·미공개 지역의 이름입니다. 빌드 후 이 이름이 든 에셋이 실렸는지 봅니다(ReportLockedFeatureAssetsInBuild).</summary>
    private static readonly List<string> lockedPathKeywords = new List<string>();

    /// <summary>
    /// 백업/복원이 추적하는 에셋 전부. 새 대상을 추가하면 <b>여기에도 반드시 넣어야</b>
    /// 복원이 걸립니다(안 넣으면 그 에셋은 잘린 채로 남습니다).
    ///
    /// 백업 파일명이 원본의 <b>파일명</b>이라, 이 목록에 같은 파일명이 둘 생기면 백업이 서로
    /// 덮어써지고 복원도 엉뚱한 경로로 갑니다. 경로 전체를 키로 쓰지 않는 이유는, 그렇게 바꾸면
    /// 중단된 빌드가 남긴 <b>기존 백업을 못 찾아 복원이 통째로 건너뛰어지기</b> 때문입니다.
    /// 대신 아래 AssertNoDuplicateFileNames()가 빌드 시작 시 충돌을 잡아 즉시 멈춥니다.
    /// </summary>
    private static readonly string[] TRACKED_ASSET_PATHS =
    {
        AUDIO_DB_PATH,
        TREE_VISUAL_DB_PATH,
        INSTALLER_PREFAB_PATH,
        FURNACE_HUD_PREFAB_PATH,
        CURRENCY_HUD_PREFAB_PATH,
        CHARACTER_PREFAB_PATH,
        TREE_PREFAB_PATH,
        OFFROAD_PREFAB_PATH,
        TENT_UI_PREFAB_PATH,
        LOG_ITEM_DB_PATH,
        TREE_STAT_DB_PATH,
        RESULT_LOG_ROW_PREFAB_PATH,
        INVENTORY_SLOT_PREFAB_PATH,
        AURA_SETTING_PREFAB_PATH,
        TREE_HP_BAR_PREFAB_PATH,
        LOG_VALUE_DB_PATH,
        CUTTER_PREFAB_PATH,
        SHOP_PREFAB_PATH,
        LOOT_GROWTH_VISUAL_PATH,
        LOOT_PILLAR_GLOW_PATH,
        LOOT_REVEAL_GLOW_PATH,
        RARE_LOOT_VFX_PATH,
        LOOT_ITEM_DB_PATH,
        SKY_PRODUCTION_PREFAB_PATH,
        STAMINA_GROUP_PREFAB_PATH,
        BUFF_ICON_TABLE_PATH,
        HUD_EQUIPMENT_PREFAB_PATH,
    };

    public void OnPreprocessBuild(BuildReport _report)
    {
        failures.Clear();
        lockedLogSpritePaths.Clear();
        lockedPathKeywords.Clear();
        // 촬영용 빌드(BuildRunner.RunTrailer)는 배포하지 않지만 화면 표시 때문에 개발 빌드로 만들 수 없다. 개발 빌드처럼 경고만 남긴다.
        bool _isDevelopmentBuild = 0 != (_report.summary.options & BuildOptions.Development) || true == BuildRunner.IsTrailerBuildInProgress;

        // 이전 빌드가 비정상 종료돼 백업이 남아 있을 수 있다. 무엇을 하든 먼저 원본으로 맞춘다.
        RestoreIfNeeded(false);

        if (true == BuildInfo.IsFullRelease) return;

        MapType _maxPlayableMap = ReadMaxPlayableMapTypeInDemo();

        if (MapType.None == _maxPlayableMap)
        {
            ReportFailure($"[DemoStrip] 데모 최대 플레이 맵을 읽지 못했습니다({NAV_PREFAB_PATH}). 미공개 콘텐츠 제외를 할 수 없습니다.");
            FailIfIncomplete(_isDevelopmentBuild);
            return;
        }

        // 백업을 한 장이라도 뜨기 전에 확인한다. 뜬 뒤에 터뜨리면 이미 덮어써진 뒤다.
        AssertNoDuplicateFileNames();

        Directory.CreateDirectory(BackupDirectory);

        // 공용 밸런스 값 일부를 1.0.4 데모 값으로 넣는다. 백업은 이 클래스의 것을 써서 빌드 뒤 함께 되돌린다.
        int _demoBalance = DemoBalanceOverrides.Apply(BackupIfTracked, ReportFailure);

        int _removedBgm = StripAudio(_maxPlayableMap);
        int _removedTree = StripTreeVisuals(_maxPlayableMap);
        int _removedGemOre = StripGemOreSprites(_maxPlayableMap, out int _removedFurnaceRecipe, out HashSet<GemOreType> _keepGemOre);

        // 원석 그림과 같은 판정으로 재화 아이콘도 끊는다. 판정을 못 내린 경우(_keepGemOre == null)는 건너뛴다.
        int _removedIcon = 0;
        if (null != _keepGemOre)
        {
            _removedIcon += StripFurnaceHudIcons(_keepGemOre);
            _removedIcon += StripCurrencyHudIcons(_keepGemOre);
        }

        string _fullOnly = StripFullOnlyFeatures(_maxPlayableMap);

        AssetDatabase.SaveAssets();
        VerifyModifiedAssetsSaved();

        List<string> _balanceMismatches = DemoBalanceOverrides.FindMismatches();
        for (int i = 0; i < _balanceMismatches.Count; i++) ReportFailure(_balanceMismatches[i]);

        // 저장이 끝난 뒤에 옮긴다. 폴더 이동이 저장되지 않은 수정분과 섞이지 않게 하기 위해서다.
        bool _heldVfx = HoldVfxResourcesFolder();
        bool _heldEnding = HoldAssetOutsideResources(ENDING_LOCALIZATION_PATH, ENDING_LOCALIZATION_HOLD_PATH);

        Debug.Log($"[DemoStrip] 데모 빌드 - 미공개 콘텐츠 제외 (최대 플레이 맵: {_maxPlayableMap})\n" +
                  $"  BGM {_removedBgm}곡, 나무 비주얼 {_removedTree}종, 원석 그림 {_removedGemOre}종, 용광로 레시피 {_removedFurnaceRecipe}종, 재화 아이콘 {_removedIcon}개\n" +
                  $"  정식판 기능: {_fullOnly}\n" +
                  $"  데모 밸런스(1.0.4 값): {_demoBalance}개 바꿈 ({DemoBalanceOverrides.FILE_PATH})\n" +
                  $"  VFX Resources 폴더 제외: {(true == _heldVfx ? "적용" : "건너뜀")}\n" +
                  $"  엔딩 문구 제외: {(true == _heldEnding ? "적용" : "건너뜀")}\n" +
                  "  빌드가 끝나면 원본으로 자동 복구됩니다.");

        FailIfIncomplete(_isDevelopmentBuild);
    }

    /// <summary>
    /// 고친 에셋이 실제로 디스크에 저장됐는지 확인합니다. 백업이 있다는 것은 고쳤다는 뜻인데, 저장 뒤에도 파일이 백업과 같으면 저장이 실패한 것입니다.
    ///
    /// 2026-10-07, 인벤토리 칸 프리팹(Slot)에 스크립트가 빠진 실행 잔여물이 있어 Unity가 저장을 거부했고("missing script"),
    /// 오류 한 줄만 남긴 채 빌드가 진행되어 미공개 원목 그림(Wood04)이 데모에 실렸습니다. 이제는 그 경우 빌드를 멈춥니다.
    /// </summary>
    private static void VerifyModifiedAssetsSaved()
    {
        if (false == Directory.Exists(BackupDirectory)) return;

        string[] _backups = Directory.GetFiles(BackupDirectory);

        for (int i = 0; i < _backups.Length; i++)
        {
            string _target = FindAssetPathByFileName(Path.GetFileName(_backups[i]));
            if (null == _target) continue;

            byte[] _before = File.ReadAllBytes(_backups[i]);
            byte[] _after = File.ReadAllBytes(ToAbsolute(_target));

            if (false == SameBytes(_before, _after)) continue;

            ReportFailure($"[DemoStrip] {_target} 를 고쳤지만 저장되지 않았습니다. 콘솔의 저장 오류(예: 스크립트가 빠진 컴포넌트)를 먼저 해결하십시오.");
        }
    }

    private static bool SameBytes(byte[] _a, byte[] _b)
    {
        if (_a.Length != _b.Length) return false;

        for (int i = 0; i < _a.Length; i++)
        {
            if (_a[i] != _b[i]) return false;
        }

        return true;
    }

    private static void ReportFailure(string _message)
    {
        failures.Add(_message);
        Debug.LogWarning(_message);
    }

    /// <summary>
    /// 제외를 하나라도 못 했으면 데모 배포 빌드를 멈춥니다. 멈추면 후처리(복구)가 불리지 않으므로 여기서 먼저 원본으로 되돌립니다.
    /// 개발 빌드는 배포물이 될 수 없으므로 경고만 남기고 진행합니다.
    /// </summary>
    private static void FailIfIncomplete(bool _isDevelopmentBuild)
    {
        if (0 == failures.Count) return;

        string _detail = "  " + string.Join("\n  ", failures);

        if (true == _isDevelopmentBuild)
        {
            Debug.LogWarning($"[DemoStrip] 미공개 콘텐츠 제외를 {failures.Count}건 끝내지 못했습니다. Development Build라 그대로 진행합니다.\n{_detail}");
            return;
        }

        // 앞서 돈 특성 데이터 스트리퍼(-100)도 에셋을 고쳐 두었다. 빌드를 멈추면 둘 다 후처리가 불리지 않으므로 함께 되돌린다.
        RestoreIfNeeded(false);
        AbilityBuildVariantStripper.RestoreIfNeeded(false);

        throw new BuildFailedException(
            $"[DemoStrip] 빌드를 중단했습니다. 미공개(정식판) 콘텐츠 제외를 {failures.Count}건 끝내지 못해, 이대로면 데모에 정식판 콘텐츠가 실립니다.\n" +
            $"{_detail}\n\n" +
            "대상 에셋이 옮겨졌거나 이름이 바뀌었다면 DemoContentStripper 의 경로·타입 이름을 고치십시오. 수정한 에셋은 원본으로 되돌렸습니다.");
    }

    public void OnPostprocessBuild(BuildReport _report)
    {
        RestoreIfNeeded(false);
        ReportLockedLogSpritesInBuild(_report);
        ReportLockedFeatureAssetsInBuild(_report);
    }

    /// <summary>
    /// 데모에서 꺼진 기능·미공개 지역의 이름이 경로에 들어간 에셋(스크립트 제외)이 빌드에 실렸는지 BuildReport 로 확인합니다.
    ///
    /// 2026-10-13, 별자리 노바 이펙트(VFX_ConstellationNova)가 게임 설치기 이펙트 목록에 새로 등록됐는데 제외 대상 태그에 없어서
    /// 정식판 전용 이펙트가 데모에 실릴 뻔했습니다. 제외 목록은 사람이 새 참조를 알아야만 늘어나므로, 결과물을 이름으로 한 번 더 봅니다.
    /// 1.0.3 Steam 데모(9cacc551)에서는 이 이름들이 스크립트 외 에셋 경로에 하나도 없었습니다.
    ///
    /// 증분 빌드에서는 BuildReport 의 포장 목록이 비어 이 검사가 아무것도 보지 못할 수 있습니다.
    /// 그때는 BuildScripts/Verify/extract_check.py 로 빌드를 직접 열어 확인하십시오.
    /// </summary>
    private static void ReportLockedFeatureAssetsInBuild(BuildReport _report)
    {
        if (0 == lockedPathKeywords.Count) return;

        List<string> _leaked = new List<string>();
        HashSet<string> _seen = new HashSet<string>();
        PackedAssets[] _packed = _report.packedAssets;

        for (int i = 0; null != _packed && i < _packed.Length; i++)
        {
            PackedAssetInfo[] _contents = _packed[i].contents;
            for (int j = 0; j < _contents.Length; j++)
            {
                string _path = _contents[j].sourceAssetPath;
                if (true == string.IsNullOrEmpty(_path) || true == _path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) continue;
                if (false == _seen.Add(_path)) continue;
                if (0 <= Array.IndexOf(LOCKED_KEYWORD_EXCEPTIONS, _path)) continue;

                for (int k = 0; k < lockedPathKeywords.Count; k++)
                {
                    if (0 > _path.IndexOf(lockedPathKeywords[k], StringComparison.OrdinalIgnoreCase)) continue;

                    _leaked.Add($"{_path}  ({lockedPathKeywords[k]})");
                    break;
                }
            }
        }

        string _keywords = string.Join(", ", lockedPathKeywords);
        lockedPathKeywords.Clear();

        if (0 == _leaked.Count) return;

        Debug.LogError("[DemoStrip] 데모에서 꺼진 기능·미공개 지역의 에셋이 데모 빌드에 실렸습니다. 이 빌드를 올리지 마십시오. " +
                       "이 에셋을 참조하는 곳을 찾아 DemoContentStripper 에 제외를 추가하십시오.\n" +
                       $"  검사한 이름: {_keywords}\n  " + string.Join("\n  ", _leaked));
    }

    /// <summary>
    /// 이번 데모 빌드에서 끊은 미공개 원목 그림이 그래도 빌드에 실렸는지 BuildReport 로 확인합니다.
    /// 끊은 프리팹 말고 다른 곳(새로 만든 UI 등)이 같은 그림을 참조하면 여기서 드러납니다.
    /// 빌드가 이미 끝난 뒤라 멈출 수는 없으므로 오류로 남깁니다. 업로드 전에 이 오류가 없는지 확인하십시오.
    /// </summary>
    private static void ReportLockedLogSpritesInBuild(BuildReport _report)
    {
        if (0 == lockedLogSpritePaths.Count) return;

        HashSet<string> _leaked = new HashSet<string>();
        PackedAssets[] _packed = _report.packedAssets;

        for (int i = 0; null != _packed && i < _packed.Length; i++)
        {
            PackedAssetInfo[] _contents = _packed[i].contents;
            for (int j = 0; j < _contents.Length; j++)
            {
                if (true == lockedLogSpritePaths.Contains(_contents[j].sourceAssetPath)) _leaked.Add(_contents[j].sourceAssetPath);
            }
        }

        lockedLogSpritePaths.Clear();

        if (0 == _leaked.Count) return;

        Debug.LogError("[DemoStrip] 미공개 원목 그림이 데모 빌드에 실렸습니다. 이 빌드를 올리지 마십시오. " +
                       "다른 에셋이 아직 이 그림을 참조합니다. 참조하는 곳을 DemoContentStripper 에 추가하십시오.\n  " +
                       string.Join("\n  ", _leaked));
    }

#region 제외 대상 판정

    /// <summary>
    /// 데모에서 갈 수 있는 맵들이 실제로 쓰는 나무 종류를 DensityDataBase에서 모읍니다.
    /// 여기 없는 나무가 제외 대상입니다.
    /// </summary>
    private static HashSet<TreeType> CollectDemoTreeTypes(MapType _maxPlayableMap)
    {
        HashSet<TreeType> _used = new HashSet<TreeType>();

        MapDensityDataBase _density = AssetDatabase.LoadAssetAtPath<MapDensityDataBase>(DENSITY_DB_PATH);

        if (null == _density || null == _density.densityDatas) return _used;

        for (int m = 0; m < _density.densityDatas.Count; m++)
        {
            MapDensityData _map = _density.densityDatas[m];

            if (_map.mapType > _maxPlayableMap) continue;
            if (null == _map.densityData) continue;

            for (int f = 0; f < _map.densityData.Count; f++)
            {
                List<TreeDensityData> _trees = _map.densityData[f].spawnTreeTypes;
                if (null == _trees) continue;

                for (int t = 0; t < _trees.Count; t++)
                {
                    _used.Add(_trees[t].treeType);
                }
            }
        }

        return _used;
    }

    /// <summary>맵에 딸린 스테이지 BGM입니다. 맵과 곡이 1:1이라 표로 둡니다.</summary>
    private static SoundID GetStageBgm(MapType _mapType)
    {
        switch (_mapType)
        {
            case MapType.WideGreenForest: return SoundID.Stage1BGM;
            case MapType.FluffySporeForest: return SoundID.Stage2BGM;
            case MapType.StarrootForest: return SoundID.Stage3BGM;
            case MapType.MagmaForest: return SoundID.Stage4BGM;
            default: return SoundID.None;
        }
    }

    /// <summary>
    /// 데모 제한 기준값은 HUD_PopupNav_Main 프리팹이 들고 있습니다. 여기서 상수로 따로 두면
    /// 둘이 어긋날 수 있으므로, 런타임이 보는 그 값을 그대로 읽습니다.
    /// </summary>
    private static MapType ReadMaxPlayableMapTypeInDemo()
    {
        GameObject _prefab = AssetDatabase.LoadAssetAtPath<GameObject>(NAV_PREFAB_PATH);
        if (null == _prefab) return MapType.None;

        HUD_PopupNav_Main _nav = _prefab.GetComponentInChildren<HUD_PopupNav_Main>(true);
        if (null == _nav) return MapType.None;

        return _nav.MaxPlayableMapTypeInDemo;
    }

#endregion

#region 제외 실행

    private static int StripAudio(MapType _maxPlayableMap)
    {
        AudioDatabase _db = AssetDatabase.LoadAssetAtPath<AudioDatabase>(AUDIO_DB_PATH);

        if (null == _db || null == _db.sounds)
        {
            ReportFailure($"[DemoStrip] AudioDatabase를 읽지 못했습니다: {AUDIO_DB_PATH}");
            return 0;
        }

        HashSet<SoundID> _drop = new HashSet<SoundID>();

        for (MapType _map = MapType.Town; _map <= MapType.MagmaForest; _map++)
        {
            if (_map <= _maxPlayableMap) continue;

            SoundID _bgm = GetStageBgm(_map);
            if (SoundID.None != _bgm) _drop.Add(_bgm);
        }

        if (0 == _drop.Count) return 0;

        Backup(AUDIO_DB_PATH);

        int _removed = _db.sounds.RemoveAll(_sound => null != _sound && _drop.Contains(_sound.id));

        if (_removed > 0) EditorUtility.SetDirty(_db);

        return _removed;
    }

    private static int StripTreeVisuals(MapType _maxPlayableMap)
    {
        TreeVisualDataBase _db = AssetDatabase.LoadAssetAtPath<TreeVisualDataBase>(TREE_VISUAL_DB_PATH);

        if (null == _db || null == _db.treeVisualDatas)
        {
            ReportFailure($"[DemoStrip] TreeVisualDataBase를 읽지 못했습니다: {TREE_VISUAL_DB_PATH}");
            return 0;
        }

        HashSet<TreeType> _keep = CollectDemoTreeTypes(_maxPlayableMap);

        if (0 == _keep.Count)
        {
            // 배치 데이터를 못 읽은 상황이다. 여기서 그냥 지우면 데모에 쓰이는 나무까지 날아간다.
            ReportFailure("[DemoStrip] 데모에서 쓰이는 나무 종류를 찾지 못해 나무 비주얼 제외를 건너뜁니다.");
            return 0;
        }

        Backup(TREE_VISUAL_DB_PATH);

        int _removed = _db.treeVisualDatas.RemoveAll(
            _data => TreeType.None != _data.treeType && false == _keep.Contains(_data.treeType));

        if (_removed > 0) EditorUtility.SetDirty(_db);

        return _removed;
    }

    /// <summary>
    /// 데모에서 나올 수 없는 원석 종류의 그림 참조를 끊습니다.
    ///
    /// 나올 수 있는 종류는 드랍 테이블에서 역산합니다 - "데모에서 갈 수 있는 맵의 나무"에 대한
    /// 줄이 하나라도 있으면 그 원석은 데모에서 떨어질 수 있습니다. 값이 비어 있는 줄(IsEmpty)은
    /// 드랍 자체가 일어나지 않으므로 세지 않습니다.
    ///
    /// 같은 그림을 참조하는 곳이 둘이라 두 군데를 함께 끊습니다 - 원석이 떨어질 때 쓰는
    /// GemOreItemController.gemOreTypeDatas와, 용광로가 원석/주괴를 날릴 때 쓰는
    /// BlastFurnaceManager.recipes입니다. 한쪽만 끊으면 다른 쪽이 붙잡고 있어 그림이 빌드에
    /// 그대로 실립니다. 반환값은 앞쪽 개수이고, 뒤쪽은 _removedFurnaceRecipes로 나갑니다.
    ///
    /// 원석 프리팹(GemOreItem.prefab) 자체는 건드리지 않습니다. 그림자/머티리얼을 원목과 공유할 뿐
    /// 자기 그림은 런타임에 이 테이블에서 받아 쓰므로, 참조를 끊으면 그림만 빌드에서 빠집니다.
    /// </summary>
    private static int StripGemOreSprites(MapType _maxPlayableMap, out int _removedFurnaceRecipes, out HashSet<GemOreType> _keepOut)
    {
        _removedFurnaceRecipes = 0;
        _keepOut = null;

        GameObject _installer = AssetDatabase.LoadAssetAtPath<GameObject>(INSTALLER_PREFAB_PATH);

        if (null == _installer)
        {
            ReportFailure($"[DemoStrip] GameInstaller 프리팹을 읽지 못했습니다: {INSTALLER_PREFAB_PATH}");
            return 0;
        }

        GemOreItemController _controller = _installer.GetComponentInChildren<GemOreItemController>(true);

        if (null == _controller)
        {
            // 드랍 테이블이 여기 있으므로, 없으면 원석·용광로 쪽 모두 무엇을 남길지 정할 수 없다.
            ReportFailure($"[DemoStrip] {INSTALLER_PREFAB_PATH} 에서 GemOreItemController 를 찾지 못해 원석 그림 제외를 할 수 없습니다.");
            return 0;
        }

        HashSet<TreeType> _demoTrees = CollectDemoTreeTypes(_maxPlayableMap);

        if (0 == _demoTrees.Count)
        {
            // 배치 데이터를 못 읽은 상황이다. 여기서 그냥 지우면 데모에 쓰이는 원석까지 날아간다.
            ReportFailure("[DemoStrip] 데모에서 쓰이는 나무 종류를 찾지 못해 원석 그림 제외를 건너뜁니다.");
            return 0;
        }

        SerializedObject _controllerSo = new SerializedObject(_controller);

        HashSet<GemOreType> _keep = CollectDemoGemOreTypes(_controllerSo, _demoTrees);
        _keepOut = _keep;

        // SerializedProperty에 값을 넣는 것만으로는 에셋이 바뀌지 않는다(Apply를 해야 반영된다).
        // 그래서 두 곳을 먼저 다 훑어 끊을 것을 정해두고, 백업을 뜬 뒤에 한꺼번에 적용한다.
        int _removed = ClearGemOreTypeDataSprites(_controllerSo, _keep);

        SerializedObject _furnaceSo = PrepareBlastFurnaceRecipeStrip(_installer, _keep, out _removedFurnaceRecipes);

        if (0 == _removed && 0 == _removedFurnaceRecipes) return 0;

        Backup(INSTALLER_PREFAB_PATH);

        if (_removed > 0)
        {
            _controllerSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(_controller);
        }

        if (null != _furnaceSo)
        {
            _furnaceSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(_furnaceSo.targetObject);
        }

        return _removed;
    }

    /// <summary>
    /// 원석이 떨어질 때 쓰는 그림(GemOreItemController.gemOreTypeDatas)에서 제외 대상의 참조를 끊습니다.
    /// 아직 Apply하지 않으므로 이 호출만으로는 에셋이 바뀌지 않습니다.
    /// </summary>
    private static int ClearGemOreTypeDataSprites(SerializedObject _controllerSo, HashSet<GemOreType> _keep)
    {
        SerializedProperty _typeDatas = _controllerSo.FindProperty("gemOreTypeDatas");
        if (null == _typeDatas) return 0;

        int _removed = 0;

        for (int i = 0; i < _typeDatas.arraySize; i++)
        {
            SerializedProperty _entry = _typeDatas.GetArrayElementAtIndex(i);
            GemOreType _type = (GemOreType)_entry.FindPropertyRelative("gemOreType").enumValueIndex;

            if (true == _keep.Contains(_type)) continue;

            bool _hadAny = false;
            _hadAny |= ClearSpriteRef(_entry, "smallSprite");
            _hadAny |= ClearSpriteRef(_entry, "mediumSprite");
            _hadAny |= ClearSpriteRef(_entry, "largeSprite");

            if (true == _hadAny) _removed++;
        }

        return _removed;
    }

    /// <summary>
    /// 용광로 레시피(BlastFurnaceManager.recipes)에서 제외 대상 원석의 원석/주괴 그림 참조를 끊습니다.
    ///
    /// 여기를 끊지 않으면 gemOreTypeDatas에서 끊어도 레시피가 같은 그림을 붙잡고 있어 빌드에 그대로
    /// 실립니다. 주괴 그림(ingotSprite)은 레시피에만 있어 이 함수가 유일한 통로입니다.
    ///
    /// 용광로 프리팹 자체(본체 그림)는 건드리지 않습니다. 세 대가 같은 그림을 쓰므로 원석 종류를
    /// 가릴 수 있는 정보가 아니고, 레시피는 런타임에 여기서 그림을 받아 쓰기 때문에 참조만 끊으면
    /// 그림 파일만 빌드에서 빠집니다.
    ///
    /// <b>아직 Apply하지 않은</b> SerializedObject를 돌려줍니다. 백업(Backup)을 뜨기 전에 에셋이
    /// 바뀌면 안 되므로 적용 시점은 호출부가 정합니다. 끊을 것이 없으면 null입니다.
    /// </summary>
    private static SerializedObject PrepareBlastFurnaceRecipeStrip(GameObject _installer, HashSet<GemOreType> _keep, out int _removed)
    {
        _removed = 0;

        BlastFurnaceManager _manager = _installer.GetComponentInChildren<BlastFurnaceManager>(true);

        // 용광로가 아직 없는 브랜치일 수 있다. 빠뜨렸다고 빌드를 막을 일은 아니다.
        if (null == _manager) return null;

        SerializedObject _so = new SerializedObject(_manager);

        SerializedProperty _recipes = _so.FindProperty("recipes");
        if (null == _recipes) return null;

        for (int i = 0; i < _recipes.arraySize; i++)
        {
            SerializedProperty _entry = _recipes.GetArrayElementAtIndex(i);
            GemOreType _type = (GemOreType)_entry.FindPropertyRelative("gemOreType").enumValueIndex;

            if (true == _keep.Contains(_type)) continue;

            bool _hadAny = false;
            _hadAny |= ClearSpriteRef(_entry, "oreSprite");
            _hadAny |= ClearSpriteRef(_entry, "ingotSprite");

            if (true == _hadAny) _removed++;
        }

        return 0 == _removed ? null : _so;
    }

    /// <summary>
    /// 용광로 HUD(UI_BlastFurnaceStatus)의 등급별 재화 아이콘에서 제외 대상 원석의 참조를 끊습니다.
    /// 필드가 배열이 아니라 등급마다 하나씩(goldIcon/diamondIcon/prismIcon)이라 짝을 직접 적어둡니다.
    /// 이 프리팹은 자기 파일이므로 백업도 따로 뜨고, 끊을 것이 있을 때만 백업하고 적용합니다.
    /// </summary>
    private static int StripFurnaceHudIcons(HashSet<GemOreType> _keep)
    {
        GameObject _prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FURNACE_HUD_PREFAB_PATH);
        if (null == _prefab) return MissingAsset(FURNACE_HUD_PREFAB_PATH);

        UI_BlastFurnaceStatus _hud = _prefab.GetComponentInChildren<UI_BlastFurnaceStatus>(true);

        if (null == _hud) return MissingComponent(FURNACE_HUD_PREFAB_PATH, "UI_BlastFurnaceStatus");

        SerializedObject _so = new SerializedObject(_hud);
        int _removed = 0;

        if (false == _keep.Contains(GemOreType.Gold) && ClearSpriteRef(_so, "goldIcon")) _removed++;
        if (false == _keep.Contains(GemOreType.Diamond) && ClearSpriteRef(_so, "diamondIcon")) _removed++;
        if (false == _keep.Contains(GemOreType.Prism) && ClearSpriteRef(_so, "prismIcon")) _removed++;

        if (0 == _removed) return 0;

        Backup(FURNACE_HUD_PREFAB_PATH);

        _so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(_hud);

        return _removed;
    }

    /// <summary>
    /// 재화 카운터(CurrencyCounterHUD)의 iconEntries에서 제외 대상 원석 재화의 아이콘 참조를 끊습니다.
    /// 항목은 MoneyType으로 적혀 있으므로 GemOreType으로 되짚어 판정합니다. 원석이 아닌 재화(코인/당근 등)는 건드리지 않습니다.
    /// </summary>
    private static int StripCurrencyHudIcons(HashSet<GemOreType> _keep)
    {
        GameObject _prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CURRENCY_HUD_PREFAB_PATH);
        if (null == _prefab) return MissingAsset(CURRENCY_HUD_PREFAB_PATH);

        PresentationLayer.UISystem.CustomNumber.CurrencyCounterHUD _hud =
            _prefab.GetComponentInChildren<PresentationLayer.UISystem.CustomNumber.CurrencyCounterHUD>(true);
        if (null == _hud) return MissingComponent(CURRENCY_HUD_PREFAB_PATH, "CurrencyCounterHUD");

        SerializedObject _so = new SerializedObject(_hud);

        SerializedProperty _entries = _so.FindProperty("iconEntries");
        if (null == _entries) return 0;

        int _removed = 0;

        for (int i = 0; i < _entries.arraySize; i++)
        {
            SerializedProperty _entry = _entries.GetArrayElementAtIndex(i);

            GemOreType _ore = MoneyTypeToGemOreType((MoneyType)_entry.FindPropertyRelative("moneyType").enumValueIndex);
            if (GemOreType.None == _ore) continue;          // 원석 재화가 아니다
            if (true == _keep.Contains(_ore)) continue;

            if (true == ClearSpriteRef(_entry, "icon")) _removed++;
        }

        if (0 == _removed) return 0;

        Backup(CURRENCY_HUD_PREFAB_PATH);

        _so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(_hud);

        return _removed;
    }

    /// <summary>InventoryManager.GemOreTypeToMoneyType의 역방향. 원석 재화가 아니면 None.</summary>
    private static GemOreType MoneyTypeToGemOreType(MoneyType _moneyType)
    {
        switch (_moneyType)
        {
            case MoneyType.GoldOre: return GemOreType.Gold;
            case MoneyType.DiamondOre: return GemOreType.Diamond;
            case MoneyType.PrismOre: return GemOreType.Prism;
            default: return GemOreType.None;
        }
    }

    /// <summary>SerializedObject 최상위 필드용 오버로드. 참조가 있었으면 끊고 true를 돌려줍니다.</summary>
    private static bool ClearSpriteRef(SerializedObject _so, string _fieldName)
    {
        SerializedProperty _sprite = _so.FindProperty(_fieldName);
        if (null == _sprite || null == _sprite.objectReferenceValue) return false;

        _sprite.objectReferenceValue = null;
        return true;
    }

    /// <summary>드랍 테이블을 읽어 데모에서 실제로 떨어질 수 있는 원석 종류를 모읍니다.</summary>
    private static HashSet<GemOreType> CollectDemoGemOreTypes(SerializedObject _controllerSo, HashSet<TreeType> _demoTrees)
    {
        HashSet<GemOreType> _reachable = new HashSet<GemOreType>();

        SerializedProperty _drops = _controllerSo.FindProperty("gemOreDropDatas");
        if (null == _drops) return _reachable;

        for (int i = 0; i < _drops.arraySize; i++)
        {
            SerializedProperty _row = _drops.GetArrayElementAtIndex(i);

            TreeType _tree = (TreeType)_row.FindPropertyRelative("treeType").enumValueIndex;
            if (false == _demoTrees.Contains(_tree)) continue;

            // 값이 하나도 없는 줄은 드랍이 일어나지 않으므로 "나올 수 있다"고 보지 않는다.
            if (true == IsEmptyDropRow(_row)) continue;

            _reachable.Add((GemOreType)_row.FindPropertyRelative("gemOreType").enumValueIndex);
        }

        return _reachable;
    }

    /// <summary>GemOreDropData.IsEmpty와 같은 판정입니다(직렬화 접근이라 여기서 다시 계산합니다).</summary>
    private static bool IsEmptyDropRow(SerializedProperty _row)
    {
        return _row.FindPropertyRelative("maxTotalCurrency").intValue <= 0
            && _row.FindPropertyRelative("maxSmallCnt").intValue <= 0
            && _row.FindPropertyRelative("maxMediumCnt").intValue <= 0
            && _row.FindPropertyRelative("maxLargeCnt").intValue <= 0;
    }

    /// <summary>참조가 있었으면 끊고 true를 돌려줍니다.</summary>
    private static bool ClearSpriteRef(SerializedProperty _entry, string _fieldName)
    {
        SerializedProperty _sprite = _entry.FindPropertyRelative(_fieldName);
        if (null == _sprite || null == _sprite.objectReferenceValue) return false;

        _sprite.objectReferenceValue = null;
        return true;
    }

#endregion

#region 정식판 기능 에셋 제외

    /// <summary>
    /// 정식판 기능 중 데모에서 켜질 수 있는 것을 판정한 결과입니다.
    /// true 인 기능은 건드리지 않습니다.
    /// </summary>
    private sealed class DemoFeatureScope
    {
        public MapType maxMap;
        public HashSet<SkillType> skills = new HashSet<SkillType>();
        public HashSet<SkillCommandType> commands = new HashSet<SkillCommandType>();
        public HashSet<TreeType> trees = new HashSet<TreeType>();

        public bool boomerang;
        public bool drone;
        /// <summary>과열 관련 에셋(이름에 Overheat)이 하나라도 쓰이는지. 불씨(ember) 또는 과열 충격파·부메랑·드론 특성.</summary>
        public bool overheat;
        /// <summary>과열 충격파 특성(전용 충격파 프리팹).</summary>
        public bool overheatShockWave;
        public bool whirlwind;
        public bool constellation;

        /// <summary>포자막 나무는 2스테이지(FluffySporeForest)부터 나옵니다.</summary>
        public bool spore;

        /// <summary>나무 열기 분출은 4스테이지(MagmaForest)에만 있습니다.</summary>
        public bool heat;

        /// <summary>불씨(과열 수치·캐릭터 과열 오라)는 4스테이지와, "산불 조심" 특성이 있으면 모든 숲에서 나옵니다.</summary>
        public bool ember;

        /// <summary>나무 화상은 과열 충격파·부메랑·드론 특성에서만 생깁니다. 4스테이지는 안전하게 함께 남깁니다.</summary>
        public bool burn;

        /// <summary>과열 게이지(HUD_HeatGauge)는 4스테이지이거나 "산불 조심"·"예열" 특성이 있을 때만 뜬다(UIView_HUD.IsHeatGaugeRequired, InDungeonSystem).</summary>
        public bool heatGauge;
        /// <summary>속도의 원천(이동속도 버프·헤이스트 연출).</summary>
        public bool sourceOfSpeed;
        /// <summary>벌목 리듬(attackRythmSpeedMul 이 특성으로만 0보다 커진다).</summary>
        public bool attackRythm;
        /// <summary>차량 휴식 구역(모닥불·회복 타원·+ 연출). staminaRecoverAmount 가 특성으로만 0보다 커진다(StaminaRecoverCircle).</summary>
        public bool restArea;
        /// <summary>차량 모루(수리). bRepairBoxUnlocked 가 특성으로만 켜진다(OffroadVehicleObj.ResetRepairBox).</summary>
        public bool repair;
        /// <summary>소풍 바구니(엔딩 특성). 없으면 원래 짐칸 그림을 쓴다(OffroadContainerVComponent).</summary>
        public bool picnicBasket;
        /// <summary>헤이스트 연출(캐릭터 VFX "Haste")은 속도의 원천·별길 걸음 버프 동안만 나온다(Character.HasteStarted).</summary>
        public bool haste;

        public bool MapReachable(int _mapType) => _mapType <= (int)maxMap;
    }

    /// <summary>
    /// 정식판 기능의 에셋 참조를 끊고, 무엇을 끊었는지 한 줄로 돌려줍니다.
    /// 판정 근거(데모 스킬 DB)를 못 읽으면 아무것도 끊지 않습니다. 잘못 끊으면 데모가 깨지지만,
    /// 덜 끊으면 용량과 유출만 늘기 때문입니다.
    /// </summary>
    private static string StripFullOnlyFeatures(MapType _maxPlayableMap)
    {
        DemoFeatureScope _scope = ReadDemoFeatureScope(_maxPlayableMap);

        if (null == _scope)
        {
            ReportFailure($"[DemoStrip] 데모 스킬 DB를 읽지 못해 정식판 기능 에셋 제외를 건너뜁니다({ABILITY_VARIANT_PATH}).");
            return "건너뜀 (데모 스킬 DB 없음)";
        }

        int _sfx = StripFullOnlySfx(_scope);
        int _installer = StripInstallerFullOnly(_scope);
        int _character = StripCharacterFullOnly(_scope);
        int _tree = StripTreePrefabFullOnly(_scope);
        int _offroad = StripOffroadFullOnly(_scope);
        int _hpBar = StripTreeHpBarFullOnly(_scope);
        int _icons = StripTentAbilityIcons(_scope);
        // 원목 데이터에서 미공개 원목 그림을 모은 뒤 끊고, 같은 그림을 쓰는 UI·VFX 프리팹에서도 끊는다.
        int _logIcons = StripLogItemIcons(_scope, out HashSet<UnityEngine.Object> _lockedLogSprites, out Sprite _demoLogSprite);
        _logIcons += StripLockedLogSpriteRefs(RESULT_LOG_ROW_PREFAB_PATH, _lockedLogSprites, _demoLogSprite);
        _logIcons += StripLockedLogSpriteRefs(INVENTORY_SLOT_PREFAB_PATH, _lockedLogSprites, _demoLogSprite);
        _logIcons += StripLockedLogSpriteRefs(AURA_SETTING_PREFAB_PATH, _lockedLogSprites, _demoLogSprite);
        int _regen = StripTreeRegenStrategies(_scope);
        int _loot = StripLootVisuals(_scope);
        int _sky = StripSkyProductionThemes(_scope);
        int _gauge = StripRelicGauges(_scope);
        int _buff = StripBuffIcons(_scope);
        int _offroadTrait = StripOffroadTraitParts(_scope);
        int _heatGauge = StripHeatGauge(_scope);
        int _areaIcons = StripTentAreaIcons(_scope);
        int _alwaysShaders = HoldAlwaysIncludedShaders(_scope);

        CollectLockedPathKeywords(_scope);

        return $"효과음 {_sfx}개, 설치 프리팹 {_installer}곳, 캐릭터 {_character}곳, 나무 {_tree}곳, 차량 {_offroad}곳, 나무 HP 바 {_hpBar}곳, " +
               $"스킬트리 아이콘 {_icons}개, 원목 아이콘 {_logIcons}개, 실드 회복 {_regen}개, " +
               $"전리품 그림 {_loot}곳, 이동 연출 하늘 {_sky}곳, 전리품 게이지 {_gauge}곳, 버프 아이콘 {_buff}개, " +
               $"차량 특성 부분 {_offroadTrait}곳, 과열 게이지 {_heatGauge}곳, 지역 아이콘 {_areaIcons}개, 항상 포함 셰이더 {_alwaysShaders}개";
    }

    /// <summary>
    /// 데모에서 꺼진 기능과 미공개 지역·나무의 이름을 모읍니다. 빌드 후 이 이름이 경로에 든 에셋(스크립트 제외)이 있으면 오류로 남깁니다.
    /// 데모 범위(DemoFeatureScope)에서 자동으로 만들어서, 데모 공개 범위가 넓어지면 따라서 줄어듭니다.
    /// </summary>
    private static void CollectLockedPathKeywords(DemoFeatureScope _s)
    {
        lockedPathKeywords.Clear();

        if (false == _s.constellation) lockedPathKeywords.Add("Constellation");
        if (false == _s.boomerang) lockedPathKeywords.Add("Boomerang");
        if (false == _s.drone) lockedPathKeywords.Add("Drone");
        if (false == _s.whirlwind) lockedPathKeywords.Add("Whirlwind");
        if (false == _s.overheat) lockedPathKeywords.Add("Overheat");
        if (false == _s.spore) lockedPathKeywords.Add("Spore");
        if (false == _s.heat) lockedPathKeywords.Add("TreeHeat");
        lockedPathKeywords.Add("NGPlus"); // 새 게임+ 전용 에셋(재질·셰이더·연출 묶음·나무 스펙) - 체험판에는 늘 없다
        // 엔딩(씬·그림·문구) - 체험판에는 늘 없다. "Ending" 만으로는 Pending·Blending 같은 이름에 걸리므로 폴더·파일 이름으로 본다.
        lockedPathKeywords.Add("/Ending/");
        lockedPathKeywords.Add("EndingScene");
        lockedPathKeywords.Add("EndingUI");

        // 미공개 지역: 맵 이름과 스테이지 번호(WideGreenForest = Stage01)
        foreach (MapType _map in Enum.GetValues(typeof(MapType)))
        {
            if ((int)_map <= (int)MapType.WideGreenForest || true == _s.MapReachable((int)_map)) continue;

            lockedPathKeywords.Add(_map.ToString().Replace("Forest", string.Empty));
            lockedPathKeywords.Add("Stage" + ((int)_map - 1).ToString("00"));
        }

        // 미공개 나무: SporepuffTree → Sporepuff
        foreach (TreeType _tree in Enum.GetValues(typeof(TreeType)))
        {
            if (TreeType.None == _tree || TreeType.Max == _tree || true == _s.trees.Contains(_tree)) continue;

            lockedPathKeywords.Add(_tree.ToString().Replace("Tree", string.Empty));
        }
    }

    private static DemoFeatureScope ReadDemoFeatureScope(MapType _maxPlayableMap)
    {
        ScriptableObject _variant = AssetDatabase.LoadAssetAtPath<ScriptableObject>(ABILITY_VARIANT_PATH);
        if (null == _variant) return null;

        SerializedProperty _dbRef = new SerializedObject(_variant).FindProperty("demoSkillDataBase");
        if (null == _dbRef || null == _dbRef.objectReferenceValue) return null;

        SerializedProperty _skills = new SerializedObject(_dbRef.objectReferenceValue).FindProperty("skills");
        if (null == _skills || false == _skills.isArray || 0 == _skills.arraySize) return null;

        DemoFeatureScope _scope = new DemoFeatureScope { maxMap = _maxPlayableMap };

        for (int i = 0; i < _skills.arraySize; i++)
        {
            SerializedProperty _skill = _skills.GetArrayElementAtIndex(i);
            _scope.skills.Add((SkillType)_skill.FindPropertyRelative("skillType").intValue);

            SerializedProperty _effects = _skill.FindPropertyRelative("skillTypes");
            for (int j = 0; null != _effects && j < _effects.arraySize; j++)
            {
                _scope.commands.Add((SkillCommandType)_effects.GetArrayElementAtIndex(j).FindPropertyRelative("skillCommandType").intValue);
            }
        }

        foreach (TreeType _tree in CollectDemoTreeTypes(_maxPlayableMap)) _scope.trees.Add(_tree);

        HashSet<SkillCommandType> _c = _scope.commands;
        _scope.boomerang = _c.Contains(SkillCommandType.Boomerang) || _c.Contains(SkillCommandType.LumberjackNPCBoomerang);
        _scope.drone = _c.Contains(SkillCommandType.Drone);
        _scope.overheatShockWave = _c.Contains(SkillCommandType.ShockWaveOverheatBoost);
        bool _overheatTraits = _scope.overheatShockWave || _c.Contains(SkillCommandType.BoomerangOverheatBoost) || _c.Contains(SkillCommandType.DroneOverheatBoost);
        _scope.whirlwind = _c.Contains(SkillCommandType.WhirlWind);
        // 별자리 발현은 별뿌리 숲(3스테이지) 맵 기본 기믹이라, 그 숲이 데모에서 열려 있으면 특성이 없어도 쓴다.
        _scope.constellation = _scope.MapReachable((int)MapType.StarrootForest) ||
                               _c.Contains(SkillCommandType.ConstellationManifestUnlock) || _c.Contains(SkillCommandType.StarGazeUnlock) ||
                               _c.Contains(SkillCommandType.StarMarkDamage) || _c.Contains(SkillCommandType.StarPathSpeedBoost) ||
                               _c.Contains(SkillCommandType.ConstellationDamage) || _c.Contains(SkillCommandType.ManifestationBrand);
        _scope.spore = _scope.MapReachable((int)MapType.FluffySporeForest);
        _scope.heat = _scope.MapReachable((int)MapType.MagmaForest);
        _scope.ember = _scope.heat || _c.Contains(SkillCommandType.EmberEverywhere);
        _scope.overheat = _overheatTraits || _scope.ember;
        _scope.burn = _overheatTraits || _scope.heat;
        _scope.heatGauge = _scope.heat || _c.Contains(SkillCommandType.EmberEverywhere) || _c.Contains(SkillCommandType.Preheat);
        _scope.sourceOfSpeed = _c.Contains(SkillCommandType.SourceOfSpeed);
        _scope.attackRythm = _c.Contains(SkillCommandType.AttackRythm);
        _scope.restArea = _c.Contains(SkillCommandType.StaminaRecover);
        _scope.repair = _c.Contains(SkillCommandType.Repair);
        _scope.picnicBasket = _c.Contains(SkillCommandType.PicnicBasket);
        _scope.haste = _scope.sourceOfSpeed || _scope.constellation || _c.Contains(SkillCommandType.StarPathSpeedBoost);

        return _scope;
    }

    /// <summary>
    /// 기능별 효과음입니다. AudioManager는 없는 ID를 경고만 남기고 넘어가며(PlayInternal),
    /// 아래 소리는 모두 해당 기능 코드(Boomerang/Drone/TreeObj 실드·화상/별자리)에서만 울립니다.
    /// 데모 나무는 실드(sp)가 0이라 포자막 소리도 울리지 않습니다(2026-10-05 Tree Stat Data Base 확인).
    /// </summary>
    private static int StripFullOnlySfx(DemoFeatureScope _s)
    {
        HashSet<SoundID> _drop = new HashSet<SoundID>();

        if (false == _s.boomerang) { _drop.Add(SoundID.SpinStart); _drop.Add(SoundID.SpinLoop); }
        if (false == _s.drone) { _drop.Add(SoundID.SFXBeamFire); _drop.Add(SoundID.SFXChargeUp); _drop.Add(SoundID.SFXPunchImpact); _drop.Add(SoundID.SFXVoltageImpact); }
        if (false == _s.spore) { _drop.Add(SoundID.SporeHit); _drop.Add(SoundID.SporeExplosion); _drop.Add(SoundID.SporeShieldBreak); _drop.Add(SoundID.SporeBigExplosion); }
        if (false == _s.constellation) { _drop.Add(SoundID.Starappear); _drop.Add(SoundID.Stardisappear); _drop.Add(SoundID.StarExplosion); }
        if (false == _s.burn) { _drop.Add(SoundID.FireStart); _drop.Add(SoundID.FireLoop); }
        if (false == _s.heat) { _drop.Add(SoundID.TreeFireExplosion); _drop.Add(SoundID.Earthquake); }
        // 별빛 나침반 유성우 발동음(StarRainEffect와 같은 조건)
        if (false == _s.MapReachable((int)MapType.StarrootForest)) { _drop.Add(SoundID.SFXShootingStar1); _drop.Add(SoundID.SFXShootingStar2); _drop.Add(SoundID.SFXShootingStarChime); }

        // 새 게임+ 전용 효과음(루미 발사·적중, 충격파+ 소형 폭발, 도끼군무 불 소리) - 체험판에는 새 게임+가 없다(lockedPathKeywords의 NGPlus와 같은 이유)
        _drop.Add(SoundID.BlackHoleStart); _drop.Add(SoundID.BlackHoleLoop); _drop.Add(SoundID.BlackHoleInhale); _drop.Add(SoundID.BlackHoleEnd);
        _drop.Add(SoundID.LumiHit); _drop.Add(SoundID.LumiShot); _drop.Add(SoundID.ShockWaveSmallExplosion00); _drop.Add(SoundID.ShockWaveSmallExplosion01);
        _drop.Add(SoundID.FireWoosh); _drop.Add(SoundID.FireWoosh2); _drop.Add(SoundID.FireSteam); _drop.Add(SoundID.FireImpact); _drop.Add(SoundID.FireImpact2);
        _drop.Add(SoundID.AirplaneStartup); _drop.Add(SoundID.AirplanePropellerLoop);

        if (0 == _drop.Count) return 0;

        AudioDatabase _db = AssetDatabase.LoadAssetAtPath<AudioDatabase>(AUDIO_DB_PATH);
        if (null == _db || null == _db.sounds) return 0;

        Backup(AUDIO_DB_PATH);

        int _removed = _db.sounds.RemoveAll(_sound => null != _sound && _drop.Contains(_sound.id));
        if (_removed > 0) EditorUtility.SetDirty(_db);

        return _removed;
    }

    /// <summary>
    /// GameInstaller에 걸린 정식판 기능의 프리팹·데이터입니다.
    /// - VFX 풀: InDungeonVFXManager·ConstellationPixelLaserCreator는 프리팹이 null이면 풀을 만들지 않습니다.
    /// - VFXComponent: 프리팹이 null인 항목은 초기화에서 건너뛰고, 없는 태그는 Play가 null을 돌려줍니다.
    /// - 맵별 목록: 데모 최대 맵보다 뒤의 맵 항목만 비웁니다. 그 맵으로는 데모에서 이동할 수 없습니다.
    /// - 스킬 명령: SkillDispatcher는 null 항목을 건너뛰고 없는 명령을 TryGetValue로 찾습니다.
    ///   데모 스킬이 쓰는 명령은 남기고, 나머지만 끊습니다.
    /// </summary>
    private static int StripInstallerFullOnly(DemoFeatureScope _s)
    {
        GameObject _root = AssetDatabase.LoadAssetAtPath<GameObject>(INSTALLER_PREFAB_PATH);
        if (null == _root) return MissingAsset(INSTALLER_PREFAB_PATH);

        int _n = 0;

        _n += EditComponents(_root, "InDungeonVFXManager", INSTALLER_PREFAB_PATH, _so =>
        {
            int _c = 0;
            if (false == _s.constellation)
            {
                _c += ClearRef(_so, "constellationDottedLinePrefab");
                _c += ClearRef(_so, "treeStarMarkGroundPrefab");
                _c += ClearRef(_so, "brandStarWrapPrefab");
                _c += ClearRef(_so, "shootingStarVfxPrefab");
                _c += ClearRef(_so, "starAppearAuraPrefab");
            }
            if (false == _s.spore) _c += ClearRef(_so, "sporeExplosionVfxPrefab");
            if (false == _s.heat) _c += ClearRef(_so, "treeHeatIndicatorMaterial");
            return _c;
        });

        if (false == _s.constellation) _n += EditComponents(_root, "ConstellationPixelLaserCreator", INSTALLER_PREFAB_PATH, _so => ClearRef(_so, "laserPrefab"));
        if (false == _s.boomerang) _n += EditComponents(_root, "BoomerangCreator", INSTALLER_PREFAB_PATH, _so => ClearRef(_so, "boomerangPrefab"));
        // 4스테이지 불씨(OverheatEmber, 2026-10-28 추가). 프리팹이 비면 EmberItemController가 불씨를 만들지 않는다.
        // "산불 조심" 특성이 데모에 있으면 4스테이지 없이도 불씨가 나오므로 남긴다.
        // 과열 배율 팝업(HUD_OverheatMultiplierPopup)도 불씨를 주울 때만 만든다(EmberItemController, null 이면 만들지 않음).
        if (false == _s.ember) _n += EditComponents(_root, "EmberItemController", INSTALLER_PREFAB_PATH, _so => ClearRef(_so, "emberItemPrefab") + ClearRef(_so, "multiplierPopupPrefab"));

        // 엔딩 출발 때 하늘을 덮는 구름(EndingSkyCover). 데모에는 엔딩이 없다(소풍 바구니 특성·4스테이지가 없음).
        _n += EditComponents(_root, "TownProductionManager", INSTALLER_PREFAB_PATH, _so => ClearRef(_so, "endingSkyCoverPrefab"));

        // 지진(4스테이지 기믹·흑요석 부적)의 충격파·파편 재질과 과열 균열 셰이더. 셋 다 null 이면 그 연출을 건너뛴다(QuakeImpactFeedback·QuakeDebrisEffect·QuakeTileRipple).
        if (false == _s.heat)
        {
            _n += EditComponents(_root, "EnvironmentSystem", INSTALLER_PREFAB_PATH, _so =>
                ClearRef(_so, "quakeRippleSettings.shockwaveMaterial") + ClearRef(_so, "quakeRippleSettings.debrisMaterial") + ClearRef(_so, "quakeRippleSettings.overheatCrackGlowShader"));
        }

        HashSet<string> _dropTags = new HashSet<string>();
        // SporeBigExplosionEffect: 포자 포션 효과인 포자 대폭발 이펙트(VFX_SporeBigExplosion, 2026-10-15 추가)
        if (false == _s.spore) { _dropTags.Add("SporeShieldBrokenEffect"); _dropTags.Add("SporeShieldBrokenEffect_Bellpine"); _dropTags.Add("SporeBigExplosionEffect"); }
        // ConstellationNovaEffect: 별자리 발현 중심 마법진·은하 별 폭발 이펙트(VFX_ConstellationNova, 2026-10-13 추가)
        if (false == _s.constellation) { _dropTags.Add("ManifestationBrandStampEffect"); _dropTags.Add("ConstellationNovaEffect"); }
        if (false == _s.heat) _dropTags.Add("TreeHeatEmitEffect");
        // StarRainEffect: 별빛 나침반(3스테이지 전리품) 효과인 유성우 이펙트(VFX_StarRain, 2026-10-16 추가)
        if (false == _s.MapReachable((int)MapType.StarrootForest)) _dropTags.Add("StarRainEffect");
        // TreeBarrierSparkEffect / TreeBarrierShatterEffect: 3스테이지 배리어 피격 스파크·파괴 파편(VFX_BarrierSpark/Shatter, 2026-11-09 추가)
        if (false == _s.MapReachable((int)MapType.StarrootForest)) { _dropTags.Add("TreeBarrierSparkEffect"); _dropTags.Add("TreeBarrierShatterEffect"); }
        // 포자·용암 나무 쓰러짐 이펙트(VFX_TreeDead_Spore/Magma/MagmaBlast, 1.0.4 이후 추가). 그 나무가 데모에 없다.
        if (false == _s.spore) { _dropTags.Add("TreeDeadEffect_SporeTop"); _dropTags.Add("TreeDeadEffect_SporeBottom"); }
        // 별 계열(별뿌리·달무리·은하알 나무) 쓰러짐 이펙트(VFX_TreeDead_Star, 2026-11-11 추가). 1.0.5 데모 빌드 추출 검사에서 빠진 것을 찾음.
        if (false == _s.MapReachable((int)MapType.StarrootForest)) { _dropTags.Add("TreeDeadEffect_StarTop"); _dropTags.Add("TreeDeadEffect_StarBottom"); }
        if (false == _s.heat)
        {
            _dropTags.Add("TreeDeadEffect_MagmaTop"); _dropTags.Add("TreeDeadEffect_MagmaBottom");
            _dropTags.Add("TreeDeadEffect_MagmaBlastTop"); _dropTags.Add("TreeDeadEffect_MagmaBlastBottom");
        }
        // 불씨 획득·소멸 이펙트(EmberItemController 의 VFXComponent). 불씨가 없으면 쓰지 않는다.
        if (false == _s.ember) { _dropTags.Add("OverheatEmberAcquire"); _dropTags.Add("OverheatEmberExpire"); }
        _n += EditComponents(_root, "VFXComponent", INSTALLER_PREFAB_PATH, _so => ClearVfxPoolEntries(_so, _dropTags));

        _n += EditComponents(_root, "TileMapGenerator", INSTALLER_PREFAB_PATH, _so => ClearUnreachableMapEntries(_so, "mapTypeTileDatas", "tileData", _s));
        _n += EditComponents(_root, "InDungeonObjectManager", INSTALLER_PREFAB_PATH, _so => ClearUnreachableMapEntries(_so, "mapTypeTreeGenerationDatas", "strategy", _s));
        _n += EditComponents(_root, "EnvironmentParticleSystem", INSTALLER_PREFAB_PATH, _so => ClearUnreachableMapEntries(_so, "mapParticleMappings", "particlePrefab", _s));

        // 새 게임+ 나무 스펙 데이터. 체험판에는 새 게임+가 없어 항상 끊는다(비면 일반 데이터를 쓴다).
        _n += EditComponents(_root, "InDungeonObjectManager", INSTALLER_PREFAB_PATH, _so => ClearRef(_so, "ngPlusTreeStatDataBase"));
        // 새 게임+ 몽글포자 장판 재질(M_NGPlusSporeField). 데모는 드라이버를 만들지 않는다.
        _n += EditComponents(_root, "InDungeonObjectManager", INSTALLER_PREFAB_PATH, _so => ClearRef(_so, "ngPlusSporeFieldMaterial"));
        // 새 게임+ 연출 묶음(블랙홀 재질). 데모는 드라이버를 만들지 않는다.
        _n += EditComponents(_root, "InDungeonObjectManager", INSTALLER_PREFAB_PATH, _so => ClearRef(_so, "ngPlusVfx"));
        // 새 게임+ 원목 가치·가공량 표도 같은 이유로 끊는다.
        _n += EditComponents(_root, "LogProcessingManager", INSTALLER_PREFAB_PATH, _so => ClearRef(_so, "ngPlusLogItemValueDataBase") + ClearRef(_so, "ngPlusLogDurabilityDataBase"));
        _n += EditComponents(_root, "InventoryManager", INSTALLER_PREFAB_PATH, _so => ClearRef(_so, "ngPlusLogItemValueDataBase"));
        // 새 게임+ 나무 등급 확률·등급 배율·원목 드랍 수.
        _n += EditComponents(_root, "InDungeonObjectManager", INSTALLER_PREFAB_PATH, _so => ClearRef(_so, "ngPlusTreeBalanceData"));
        _n += EditComponents(_root, "LogItemController", INSTALLER_PREFAB_PATH, _so => ClearRef(_so, "ngPlusTreeBalanceData"));
        // 새 게임+ 프레스티지 필요 경험치.
        _n += EditComponents(_root, "SkillManager", INSTALLER_PREFAB_PATH, _so => ClearRef(_so, "ngPlusPrestigeExpData"));

        _n += EditComponents(_root, "SkillDispatcher", INSTALLER_PREFAB_PATH, _so =>
        {
            SerializedProperty _list = _so.FindProperty("skillCommands");
            int _c = 0;
            for (int i = 0; null != _list && i < _list.arraySize; i++)
            {
                SerializedProperty _e = _list.GetArrayElementAtIndex(i);
                SkillCommand _cmd = _e.objectReferenceValue as SkillCommand;
                if (null == _cmd || true == _s.commands.Contains(_cmd.skillCommandType)) continue;

                _e.objectReferenceValue = null;
                _c++;
            }
            return _c;
        });

        return _n;
    }

    /// <summary>
    /// 캐릭터에 걸린 정식판 무기·과열입니다.
    /// 부메랑·드론 풀은 생성자에서 미리 만들지 않고, 개수가 0이면 Get을 부르지 않습니다
    /// (기본 개수 0은 GameStatBuildGuard가 보장). 과열 충격파는 null이면 풀을 만들지 않습니다.
    /// 회전 베기 프레임은 회전 베기 발동 때만 읽힙니다.
    /// </summary>
    private static int StripCharacterFullOnly(DemoFeatureScope _s)
    {
        GameObject _root = AssetDatabase.LoadAssetAtPath<GameObject>(CHARACTER_PREFAB_PATH);
        if (null == _root) return MissingAsset(CHARACTER_PREFAB_PATH);

        int _n = 0;

        if (false == _s.boomerang) _n += EditComponents(_root, "BoomerangCreator", CHARACTER_PREFAB_PATH, _so => ClearRef(_so, "boomerangPrefab"));
        if (false == _s.drone) _n += EditComponents(_root, "DroneCreator", CHARACTER_PREFAB_PATH, _so => ClearRef(_so, "dronePrefab"));

        if (false == _s.overheatShockWave)
        {
            _n += EditComponents(_root, "AxeExtraAttackCreator", CHARACTER_PREFAB_PATH, _so => ClearRef(_so, "overheatShockWavePrefab"));
        }

        // 새 게임+ 전용 연출(충격파+ 소형 폭발·벌목 로봇+). 체험판에는 새 게임+가 없어(NewGamePlusMode.IsActive가 늘 false) 항상 끊는다.
        _n += EditComponents(_root, "AxeExtraAttackCreator", CHARACTER_PREFAB_PATH, _so => ClearRef(_so, "ngPlusVfx"));
        _n += EditComponents(_root, "Character", CHARACTER_PREFAB_PATH, _so => ClearRef(_so, "ngPlusVfx"));

        // 캐릭터 과열 오라는 불씨로 과열 수치가 오를 때만 나온다(4스테이지 또는 "산불 조심" 특성).
        if (false == _s.ember)
        {
            // _Stage1/_Stage2: 과열 단계별 오라(1.0.4 이후 추가)
            _n += EditComponents(_root, "VFXComponent", CHARACTER_PREFAB_PATH, _so => ClearVfxPoolEntries(_so, new HashSet<string> { "OverheatLoopEffect", "OverheatLoopEffect_Stage1", "OverheatLoopEffect_Stage2" }));
        }

        // 헤이스트 연출(VFX_Haste, 별자리 낙인 재질을 같이 씀). 이동속도 버프 특성이 없으면 나오지 않는다.
        if (false == _s.haste)
        {
            _n += EditComponents(_root, "VFXComponent", CHARACTER_PREFAB_PATH, _so => ClearVfxPoolEntries(_so, new HashSet<string> { "Haste" }));
        }

        return _n;
    }

    /// <summary>
    /// 모든 나무에 붙은 별 표식(별자리)과 화상 이펙트입니다.
    /// TreeStarMarkAnimator는 프레임이 비면 아무것도 하지 않고, 화상 머티리얼은 화상 때만 씁니다.
    /// </summary>
    private static int StripTreePrefabFullOnly(DemoFeatureScope _s)
    {
        GameObject _root = AssetDatabase.LoadAssetAtPath<GameObject>(TREE_PREFAB_PATH);
        if (null == _root) return MissingAsset(TREE_PREFAB_PATH);

        int _n = 0;

        if (false == _s.constellation)
        {
            _n += EditComponents(_root, "TreeStarMarkAnimator", TREE_PREFAB_PATH, _so => ClearArray(_so, "frames"));

            // 별 표식 오브젝트의 기본 스프라이트도 같은 그림이다.
            Component[] _all = _root.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < _all.Length; i++)
            {
                if (null == _all[i] || "TreeStarMarkAnimator" != _all[i].GetType().Name) continue;

                SpriteRenderer _sr = _all[i].GetComponent<SpriteRenderer>();
                if (null == _sr || null == _sr.sprite) continue;

                Backup(TREE_PREFAB_PATH);
                SerializedObject _so = new SerializedObject(_sr);
                _n += ClearRef(_so, "m_Sprite");
                _so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(_sr);
            }
        }

        if (false == _s.burn) _n += EditComponents(_root, "VFX_TreeBurn", TREE_PREFAB_PATH, _so => ClearRef(_so, "burnMaterial"));

        // 3스테이지 배리어 막(VFX_TreeBarrier, 꺼진 채로 있다가 배리어 나무에서만 켜짐)의 재질.
        if (false == _s.MapReachable((int)MapType.StarrootForest))
        {
            _n += ClearAssetRefsUnder(_root, "VFX_TreeBarrier", TREE_PREFAB_PATH);
        }

        return _n;
    }

    /// <summary>원정 차량의 3·4스테이지 외형입니다. 해당 맵에서만 쓰고 null이면 기본 외형을 유지합니다.</summary>
    private static int StripOffroadFullOnly(DemoFeatureScope _s)
    {
        GameObject _root = AssetDatabase.LoadAssetAtPath<GameObject>(OFFROAD_PREFAB_PATH);
        if (null == _root) return MissingAsset(OFFROAD_PREFAB_PATH);

        return EditComponents(_root, "OffroadVehicleObj", OFFROAD_PREFAB_PATH, _so =>
        {
            int _c = 0;
            if (false == _s.MapReachable((int)MapType.StarrootForest)) { _c += ClearRef(_so, "darkBaseSprite"); _c += ClearRef(_so, "darkWheelSprite"); }
            if (false == _s.MapReachable((int)MapType.MagmaForest)) { _c += ClearRef(_so, "cinderBaseSprite"); _c += ClearRef(_so, "cinderWheelSprite"); }
            return _c;
        });
    }

    /// <summary>
    /// 원정 차량의 특성 전용 부분입니다. 모두 특성이 없으면 켜지지 않습니다.
    /// - 휴식 구역(RestAreaVisual: 모닥불·회복 타원·+ 연출). Awake 에서 닫힌 상태(렌더러 끔·모닥불 꺼짐)로 시작합니다.
    /// - 모루(RepairBox: 모루·도끼 던지기·수리 게이지·불꽃·수리 키트 HUD). 잠겨 있으면 오브젝트째 꺼집니다.
    /// - 소풍 바구니 그림(OffroadContainerVComponent). 그림이 없으면 원래 짐칸 그림을 씁니다.
    /// </summary>
    private static int StripOffroadTraitParts(DemoFeatureScope _s)
    {
        GameObject _root = AssetDatabase.LoadAssetAtPath<GameObject>(OFFROAD_PREFAB_PATH);
        if (null == _root) return MissingAsset(OFFROAD_PREFAB_PATH);

        int _n = 0;
        if (false == _s.restArea) _n += ClearAssetRefsUnder(_root, "RestAreaVisual", OFFROAD_PREFAB_PATH);
        if (false == _s.repair) _n += ClearAssetRefsUnder(_root, "RepairBox", OFFROAD_PREFAB_PATH);
        if (false == _s.picnicBasket)
        {
            _n += EditComponents(_root, "OffroadContainerVComponent", OFFROAD_PREFAB_PATH, _so =>
                ClearRef(_so, "picnicBasketJumpSprite") + ClearRef(_so, "picnicBasketOpenSprite") + ClearRef(_so, "picnicBasketCarriedSprite") +
                ClearRef(_so, "picnicBasketAnimator")); // 열고 닫는 애니메이션도 바구니 그림을 쓴다. 없으면 원래 상자 애니메이터를 쓴다.
        }

        return _n;
    }

    /// <summary>
    /// 장비 HUD 의 과열 게이지 그림입니다. 데모에서는 뜨지 않으므로(DemoFeatureScope.heatGauge) 그림·재질을 끊고,
    /// 첫 초기화 전에 빈 이미지가 한 번이라도 그려지지 않게 표시 루트를 꺼 둡니다(SetVisible 이 다시 켤 일은 없음).
    /// </summary>
    private static int StripHeatGauge(DemoFeatureScope _s)
    {
        if (true == _s.heatGauge) return 0;

        GameObject _root = AssetDatabase.LoadAssetAtPath<GameObject>(HUD_EQUIPMENT_PREFAB_PATH);
        if (null == _root) return MissingAsset(HUD_EQUIPMENT_PREFAB_PATH);

        int _n = ClearAssetRefsUnder(_root, "HUD_HeatGauge", HUD_EQUIPMENT_PREFAB_PATH);

        Component[] _all = _root.GetComponentsInChildren<Component>(true);
        for (int i = 0; i < _all.Length; i++)
        {
            if (null == _all[i] || "HUD_HeatGauge" != _all[i].GetType().Name) continue;

            GameObject _visual = new SerializedObject(_all[i]).FindProperty("visualRoot")?.objectReferenceValue as GameObject;
            if (null == _visual || false == _visual.activeSelf) continue;

            Backup(HUD_EQUIPMENT_PREFAB_PATH);
            _visual.SetActive(false);
            EditorUtility.SetDirty(_visual);
            _n++;
        }

        return _n;
    }

    /// <summary>
    /// 특성 화면 노드의 2~4지역 아이콘입니다. 그 지역 기믹 특성 노드에만 붙고(SkillManager.GetGimmickRegion), 데모 특성 트리에는 그 노드가 없습니다.
    /// 칸 수는 그대로 두고(순번이 지역 번호) 그림만 끊습니다.
    /// </summary>
    private static int StripTentAreaIcons(DemoFeatureScope _s)
    {
        GameObject _root = AssetDatabase.LoadAssetAtPath<GameObject>(TENT_UI_PREFAB_PATH);
        if (null == _root) return MissingAsset(TENT_UI_PREFAB_PATH);

        MapType[] _regionMaps = { MapType.FluffySporeForest, MapType.StarrootForest, MapType.MagmaForest };

        return EditComponents(_root, "UI_TentAbilityComponent", TENT_UI_PREFAB_PATH, _so =>
        {
            SerializedProperty _list = _so.FindProperty("outlineAreaIcons");
            int _c = 0;
            for (int i = 0; null != _list && i < _list.arraySize && i < _regionMaps.Length; i++)
            {
                if (true == _s.MapReachable((int)_regionMaps[i])) continue;

                SerializedProperty _e = _list.GetArrayElementAtIndex(i);
                if (null == _e.objectReferenceValue) continue;

                _e.objectReferenceValue = null;
                _c++;
            }
            return _c;
        });
    }

    /// <summary>
    /// 나무 HP 바(모든 던전 공용 프리팹)의 3스테이지 배리어 테두리 그림입니다. 배리어 나무에서만 켜지고,
    /// 그림이 없으면 HUD_ShieldHPBar가 테두리를 켜지 않습니다.
    /// </summary>
    private static int StripTreeHpBarFullOnly(DemoFeatureScope _s)
    {
        if (true == _s.MapReachable((int)MapType.StarrootForest)) return 0;

        GameObject _root = AssetDatabase.LoadAssetAtPath<GameObject>(TREE_HP_BAR_PREFAB_PATH);
        if (null == _root) return MissingAsset(TREE_HP_BAR_PREFAB_PATH);

        int _n = 0;
        int _found = 0;
        Component[] _all = _root.GetComponentsInChildren<Component>(true);
        for (int i = 0; i < _all.Length; i++)
        {
            if (null == _all[i] || "HUD_ShieldHPBar" != _all[i].GetType().Name) continue;

            _found++;
            UnityEngine.Object _cover = new SerializedObject(_all[i]).FindProperty("barrierCoverImage")?.objectReferenceValue;
            if (null == _cover) continue;

            SerializedObject _so = new SerializedObject(_cover);
            if (0 == ClearRef(_so, "m_Sprite")) continue;

            Backup(TREE_HP_BAR_PREFAB_PATH);
            _so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(_cover);
            _n++;
        }

        // 타입 이름으로 찾으므로, 클래스 이름이 바뀌면 조용히 0이 된다. 그러면 테두리 그림이 그대로 실린다.
        if (0 == _found) MissingComponent(TREE_HP_BAR_PREFAB_PATH, "HUD_ShieldHPBar");

        return _n;
    }

    /// <summary>전리품이 나오는 숲. 데모에서 갈 수 없는 숲의 전리품은 얻을 수 없고, 전리품 그림은 얻은 것만 그립니다(LootPillarManager.IsAcquired).</summary>
    private static bool TryGetLootMap(LootType _loot, out MapType _map)
    {
        switch (_loot)
        {
            case LootType.LostAndFoundBox: _map = MapType.WideGreenForest; return true;
            case LootType.SporePotion: _map = MapType.FluffySporeForest; return true;
            case LootType.StarCompass: _map = MapType.StarrootForest; return true;
            case LootType.ObsidianCharm: _map = MapType.MagmaForest; return true;
            default: _map = MapType.None; return false;
        }
    }

    /// <summary>데모에서 얻을 수 없는 전리품이면 true. 숲을 모르는 새 전리품은 실패로 올립니다(그림이 조용히 실리지 않게).</summary>
    private static bool IsLockedLoot(int _lootValue, DemoFeatureScope _s)
    {
        LootType _loot = (LootType)_lootValue;
        if (LootType.None == _loot || LootType.Max == _loot || LootType.WelcomeNoob == _loot) return false;

        if (false == TryGetLootMap(_loot, out MapType _map))
        {
            ReportFailure($"[DemoStrip] 전리품 {_loot} 이 어느 숲에서 나오는지 DemoContentStripper.TryGetLootMap 에 없습니다. 추가하십시오.");
            return false;
        }

        return false == _s.MapReachable((int)_map);
    }

    /// <summary>원소 안의 오브젝트 참조를 모두 _collect 에 모으고(_clear 면 끊고) 끊은 개수를 돌려줍니다.</summary>
    private static int CollectElementRefs(SerializedProperty _element, HashSet<UnityEngine.Object> _collect, bool _clear)
    {
        int _c = 0;
        SerializedProperty _it = _element.Copy();
        SerializedProperty _end = _element.GetEndProperty();

        while (_it.Next(true) && false == SerializedProperty.EqualContents(_it, _end))
        {
            if (SerializedPropertyType.ObjectReference != _it.propertyType || null == _it.objectReferenceValue) continue;

            _collect.Add(_it.objectReferenceValue);
            if (false == _clear) continue;

            _it.objectReferenceValue = null;
            _c++;
        }

        return _c;
    }

    /// <summary>
    /// 2~4스테이지 전리품(씨앗·꽃·나무) 그림입니다. 1.0.4 데모 이후 전리품 성장·기둥 발광·획득 연출 데이터가 생기면서
    /// 모든 전리품 그림이 데모·정식 공통 에셋에 걸렸습니다. 전리품 종류가 적힌 목록에서 잠긴 전리품의 그림을 모아 끊고,
    /// 종류 없이 그림으로 찾는 목록(기둥 발광·획득 발광·희귀 전리품 테두리)에서는 그 그림의 항목을 끊습니다.
    /// 데모 전리품과 같이 쓰는 그림은 남깁니다.
    /// </summary>
    private static int StripLootVisuals(DemoFeatureScope _s)
    {
        HashSet<UnityEngine.Object> _locked = new HashSet<UnityEngine.Object>();
        HashSet<UnityEngine.Object> _keep = new HashSet<UnityEngine.Object>();
        int _n = 0;

        // 1) 전리품 종류가 적힌 목록. 먼저 데모 전리품 그림을 모두 모은 뒤 잠긴 것을 끊는다(공용 그림 보호).
        _n += EditLootTypedList(LOOT_ITEM_DB_PATH, "datas", _s, _locked, _keep);
        _n += EditLootTypedList(LOOT_GROWTH_VISUAL_PATH, "tierSprites", _s, _locked, _keep);

        GameObject _row = AssetDatabase.LoadAssetAtPath<GameObject>(RESULT_LOG_ROW_PREFAB_PATH);
        if (null == _row) _n += MissingAsset(RESULT_LOG_ROW_PREFAB_PATH);
        else _n += EditComponents(_row, "UI_ResultLogRow", RESULT_LOG_ROW_PREFAB_PATH, _so => ClearLootTypedElements(_so.FindProperty("lootSpriteMappings"), _s, _locked, _keep));

        _locked.ExceptWith(_keep);

        // 2) 그림으로 찾는 목록
        _n += EditSpriteKeyedList(LOOT_PILLAR_GLOW_PATH, _locked);
        _n += EditSpriteKeyedList(LOOT_REVEAL_GLOW_PATH, _locked);
        _n += EditSpriteKeyedList(RARE_LOOT_VFX_PATH, _locked);

        return _n;
    }

    private static int EditLootTypedList(string _assetPath, string _listField, DemoFeatureScope _s, HashSet<UnityEngine.Object> _locked, HashSet<UnityEngine.Object> _keep)
    {
        ScriptableObject _db = AssetDatabase.LoadAssetAtPath<ScriptableObject>(_assetPath);
        if (null == _db) return MissingAsset(_assetPath);

        SerializedObject _so = new SerializedObject(_db);
        SerializedProperty _list = _so.FindProperty(_listField);

        if (null == _list || false == _list.isArray)
        {
            ReportFailure($"[DemoStrip] {_assetPath} 에서 {_listField} 목록을 찾지 못했습니다. 이름이 바뀌었다면 DemoContentStripper 도 고치십시오.");
            return 0;
        }

        return ApplyIfChanged(_so, _db, _assetPath, ClearLootTypedElements(_list, _s, _locked, _keep));
    }

    private static int ClearLootTypedElements(SerializedProperty _list, DemoFeatureScope _s, HashSet<UnityEngine.Object> _locked, HashSet<UnityEngine.Object> _keep)
    {
        if (null == _list || false == _list.isArray) return 0;

        // 데모 전리품 그림을 먼저 모두 모은다(뒤의 잠긴 항목이 같은 그림을 써도 남기기 위해).
        for (int i = 0; i < _list.arraySize; i++)
        {
            SerializedProperty _e = _list.GetArrayElementAtIndex(i);
            SerializedProperty _type = _e.FindPropertyRelative("lootType");
            if (null != _type && false == IsLockedLoot(_type.intValue, _s)) CollectElementRefs(_e, _keep, false);
        }

        int _c = 0;
        for (int i = 0; i < _list.arraySize; i++)
        {
            SerializedProperty _e = _list.GetArrayElementAtIndex(i);
            SerializedProperty _type = _e.FindPropertyRelative("lootType");
            if (null == _type || false == IsLockedLoot(_type.intValue, _s)) continue;

            _c += CollectElementRefs(_e, _locked, true);
        }

        return _c;
    }

    /// <summary>entries[].sprite 로 찾는 목록에서 잠긴 그림의 항목 참조(그림·후광·테두리)와 실루엣을 끊습니다.</summary>
    private static int EditSpriteKeyedList(string _assetPath, HashSet<UnityEngine.Object> _locked)
    {
        ScriptableObject _db = AssetDatabase.LoadAssetAtPath<ScriptableObject>(_assetPath);
        if (null == _db) return MissingAsset(_assetPath);

        SerializedObject _so = new SerializedObject(_db);
        SerializedProperty _list = _so.FindProperty("entries");

        if (null == _list || false == _list.isArray)
        {
            ReportFailure($"[DemoStrip] {_assetPath} 에서 entries 목록을 찾지 못했습니다. 이름이 바뀌었다면 DemoContentStripper 도 고치십시오.");
            return 0;
        }

        int _c = 0;
        HashSet<UnityEngine.Object> _unused = new HashSet<UnityEngine.Object>();

        for (int i = 0; i < _list.arraySize; i++)
        {
            SerializedProperty _e = _list.GetArrayElementAtIndex(i);
            SerializedProperty _sprite = _e.FindPropertyRelative("sprite");
            if (null == _sprite || null == _sprite.objectReferenceValue || false == _locked.Contains(_sprite.objectReferenceValue)) continue;

            _c += CollectElementRefs(_e, _unused, true);

            // 희귀 전리품 테두리의 실루엣 좌표(그림 모양 그 자체)
            SerializedProperty _silhouette = _e.FindPropertyRelative("silhouette");
            if (null != _silhouette && true == _silhouette.isArray) _silhouette.arraySize = 0;
        }

        return ApplyIfChanged(_so, _db, _assetPath, _c);
    }

    /// <summary>
    /// 마을↔숲 이동 연출(하늘·구름)의 2~4스테이지 그림입니다. 테마 그림이 비면 기본 그림을 씁니다(UIView_SkyProduction.GetThemeSprites).
    /// </summary>
    private static int StripSkyProductionThemes(DemoFeatureScope _s)
    {
        GameObject _root = AssetDatabase.LoadAssetAtPath<GameObject>(SKY_PRODUCTION_PREFAB_PATH);
        if (null == _root) return MissingAsset(SKY_PRODUCTION_PREFAB_PATH);

        return EditComponents(_root, "UIView_SkyProduction", SKY_PRODUCTION_PREFAB_PATH, _so =>
            ClearUnreachableMapEntries(_so, "mapThemes", "sky", _s) +
            ClearUnreachableMapEntries(_so, "mapThemes", "skyCloud", _s) +
            ClearUnreachableMapEntries(_so, "mapThemes", "cloud", _s));
    }

    /// <summary>
    /// 3·4스테이지 전리품 게이지(유성우·지진, HUD_RelicSkillGauge)의 그림과 채움 재질입니다.
    /// 게이지는 그 전리품을 얻었을 때만 보이고(SetUnlocked), 재질이 비면 채움 연출 없이 돕니다.
    /// 어느 게이지인지는 채움 재질 필드로 가립니다(유성우 = 별뿌리 숲, 지진 = 용암 숲).
    /// </summary>
    private static int StripRelicGauges(DemoFeatureScope _s)
    {
        GameObject _root = AssetDatabase.LoadAssetAtPath<GameObject>(STAMINA_GROUP_PREFAB_PATH);
        if (null == _root) return MissingAsset(STAMINA_GROUP_PREFAB_PATH);

        int _n = 0;
        int _found = 0;
        Component[] _all = _root.GetComponentsInChildren<Component>(true);

        for (int i = 0; i < _all.Length; i++)
        {
            if (null == _all[i] || "HUD_RelicSkillGauge" != _all[i].GetType().Name) continue;

            _found++;
            SerializedObject _so = new SerializedObject(_all[i]);
            bool _meteor = null != _so.FindProperty("meteorFillMaterial")?.objectReferenceValue;
            bool _quake = null != _so.FindProperty("earthquakeFillMaterial")?.objectReferenceValue;

            bool _strip = (true == _meteor && false == _s.MapReachable((int)MapType.StarrootForest)) ||
                          (true == _quake && false == _s.MapReachable((int)MapType.MagmaForest));
            if (false == _strip) continue;

            Backup(STAMINA_GROUP_PREFAB_PATH);

            int _c = ClearRef(_so, "meteorFillMaterial") + ClearRef(_so, "earthquakeFillMaterial");
            _so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(_all[i]);
            _n += _c;

            UnityEngine.UI.Image[] _images = _all[i].GetComponentsInChildren<UnityEngine.UI.Image>(true);
            for (int j = 0; j < _images.Length; j++)
            {
                SerializedObject _img = new SerializedObject(_images[j]);
                if (0 == ClearRef(_img, "m_Sprite")) continue;

                _img.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(_images[j]);
                _n++;
            }
        }

        if (0 == _found) MissingComponent(STAMINA_GROUP_PREFAB_PATH, "HUD_RelicSkillGauge");

        return _n;
    }

    /// <summary>버프 아이콘 표의 과열(불씨)·별길 걸음(별자리 특성) 아이콘입니다. 없는 아이콘은 표가 null 로 돌려주고 버프 HUD 는 그리지 않습니다.</summary>
    private static int StripBuffIcons(DemoFeatureScope _s)
    {
        ScriptableObject _table = AssetDatabase.LoadAssetAtPath<ScriptableObject>(BUFF_ICON_TABLE_PATH);
        if (null == _table) return MissingAsset(BUFF_ICON_TABLE_PATH);

        HashSet<int> _drop = new HashSet<int>();
        if (false == _s.ember) _drop.Add((int)EBuffHudId.OverHeat);
        if (false == _s.constellation) _drop.Add((int)EBuffHudId.StarPathSpeedBoost);
        if (false == _s.sourceOfSpeed) _drop.Add((int)EBuffHudId.SourceOfSpeed);
        if (false == _s.attackRythm) _drop.Add((int)EBuffHudId.AttackRythm);
        if (false == _s.restArea) _drop.Add((int)EBuffHudId.StaminaRecover);
        if (0 == _drop.Count) return 0;

        SerializedObject _so = new SerializedObject(_table);
        SerializedProperty _list = _so.FindProperty("entries");
        int _c = 0;

        for (int i = 0; null != _list && i < _list.arraySize; i++)
        {
            SerializedProperty _e = _list.GetArrayElementAtIndex(i);
            SerializedProperty _id = _e.FindPropertyRelative("id");
            if (null == _id || false == _drop.Contains(_id.intValue)) continue;

            _c += ClearRelativeRef(_e, "icon");
        }

        return ApplyIfChanged(_so, _table, BUFF_ICON_TABLE_PATH, _c);
    }

    /// <summary>
    /// 스킬 트리의 스킬별 아이콘입니다. 데모 트리는 데모 스킬만 그리고, 아이콘 캐시는 null을 건너뜁니다.
    /// </summary>
    private static int StripTentAbilityIcons(DemoFeatureScope _s)
    {
        GameObject _root = AssetDatabase.LoadAssetAtPath<GameObject>(TENT_UI_PREFAB_PATH);
        if (null == _root) return MissingAsset(TENT_UI_PREFAB_PATH);

        return EditComponents(_root, "UI_TentAbilityComponent", TENT_UI_PREFAB_PATH, _so =>
        {
            SerializedProperty _list = _so.FindProperty("pictureBindings");
            int _c = 0;
            for (int i = 0; null != _list && i < _list.arraySize; i++)
            {
                SerializedProperty _e = _list.GetArrayElementAtIndex(i);
                SkillType _type = (SkillType)_e.FindPropertyRelative("skillType").intValue;
                if (SkillType.None == _type || true == _s.skills.Contains(_type)) continue;

                _c += ClearRelativeRef(_e, "sprite");
            }
            return _c;
        });
    }

    /// <summary>
    /// 미공개 나무의 원목 그림입니다(기본 아이콘, 통나무 그림, 황금·다이아·무지개 상태 그림).
    /// 그 나무가 데모에 나오지 않으므로 그 원목도 얻을 수 없고, 원목 데이터는 실제로 얻은 수종으로만 조회됩니다(LogItemTypeDataBase.Get).
    ///
    /// 1.0.3 데모까지는 통나무 그림만 끊어서, 기본 아이콘 Wood04~12가 데모에 실렸습니다(2026-10-07 빌드 추출로 확인).
    /// 끊은 그림 목록과 데모 원목 그림 하나를 돌려줍니다. 같은 그림을 쓰는 다른 프리팹을 정리할 때 씁니다.
    ///
    /// 데모 나무도 쓰는 그림(예: 1~3스테이지가 함께 쓰는 Stage01 보석 제재목)은 미공개 나무에서 참조만 끊고 끊은 목록에는 넣지 않습니다.
    /// 데모에 정상으로 실리는 그림이라, 목록에 넣으면 빌드 후 유출로 잘못 보고되고 프리팹의 데모 참조까지 바뀝니다.
    /// </summary>
    private static int StripLogItemIcons(DemoFeatureScope _s, out HashSet<UnityEngine.Object> _locked, out Sprite _demoSprite)
    {
        _locked = new HashSet<UnityEngine.Object>();
        _demoSprite = null;

        ScriptableObject _db = AssetDatabase.LoadAssetAtPath<ScriptableObject>(LOG_ITEM_DB_PATH);
        if (null == _db) return MissingAsset(LOG_ITEM_DB_PATH);

        SerializedObject _so = new SerializedObject(_db);
        SerializedProperty _list = _so.FindProperty("datas");
        int _c = 0;
        HashSet<string> _demoPaths = new HashSet<string>();

        for (int i = 0; null != _list && i < _list.arraySize; i++)
        {
            SerializedProperty _e = _list.GetArrayElementAtIndex(i);

            if (true == _s.trees.Contains((TreeType)_e.FindPropertyRelative("treeType").intValue))
            {
                if (null == _demoSprite) _demoSprite = _e.FindPropertyRelative("sprite").objectReferenceValue as Sprite;
                CollectLogSpritePaths(_e, _demoPaths);
                continue;
            }

            _c += ClearLockedRef(_e, "sprite", _locked);
            _c += ClearLockedRef(_e, "timberSprite", _locked);

            SerializedProperty _states = _e.FindPropertyRelative("stateSprites");
            for (int j = 0; null != _states && j < _states.arraySize; j++)
            {
                SerializedProperty _state = _states.GetArrayElementAtIndex(j);
                _c += ClearLockedRef(_state, "sprite", _locked);
                _c += ClearLockedRef(_state, "timberSprite", _locked);
            }
        }

        // 시트 그림은 파일 하나를 여러 칸이 나눠 쓰므로 파일 경로로 견줍니다.
        _locked.RemoveWhere(_o => _demoPaths.Contains(AssetDatabase.GetAssetPath(_o)));
        lockedLogSpritePaths.ExceptWith(_demoPaths);

        return ApplyIfChanged(_so, _db, LOG_ITEM_DB_PATH, _c);
    }

    /// <summary>원목 항목 하나가 참조하는 그림(기본·통나무·상태별)의 파일 경로를 모읍니다.</summary>
    private static void CollectLogSpritePaths(SerializedProperty _entry, HashSet<string> _paths)
    {
        AddRefPath(_entry, "sprite", _paths);
        AddRefPath(_entry, "timberSprite", _paths);

        SerializedProperty _states = _entry.FindPropertyRelative("stateSprites");
        for (int j = 0; null != _states && j < _states.arraySize; j++)
        {
            SerializedProperty _state = _states.GetArrayElementAtIndex(j);
            AddRefPath(_state, "sprite", _paths);
            AddRefPath(_state, "timberSprite", _paths);
        }
    }

    private static void AddRefPath(SerializedProperty _entry, string _field, HashSet<string> _paths)
    {
        SerializedProperty _p = _entry.FindPropertyRelative(_field);
        if (null == _p || SerializedPropertyType.ObjectReference != _p.propertyType || null == _p.objectReferenceValue) return;

        _paths.Add(AssetDatabase.GetAssetPath(_p.objectReferenceValue));
    }

    /// <summary>ClearRelativeRef 와 같지만, 끊은 그림을 목록에 모읍니다.</summary>
    private static int ClearLockedRef(SerializedProperty _entry, string _field, HashSet<UnityEngine.Object> _locked)
    {
        SerializedProperty _p = _entry.FindPropertyRelative(_field);
        if (null == _p || SerializedPropertyType.ObjectReference != _p.propertyType || null == _p.objectReferenceValue) return 0;

        _locked.Add(_p.objectReferenceValue);
        lockedLogSpritePaths.Add(AssetDatabase.GetAssetPath(_p.objectReferenceValue));
        _p.objectReferenceValue = null;
        return 1;
    }

    /// <summary>
    /// 미공개 원목 그림을 쓰는 프리팹에서 그 참조를 끊습니다. 원목 데이터만 비워서는 이 프리팹들이 그림을 빌드에 끌고 들어옵니다.
    ///   - UI_ResultLogRow.logSpriteMappings: 결과 화면의 수종·상태별 원목 그림 표. 비우면 GetSprite 가 기본 상태 그림으로 넘어가는데,
    ///     미공개 수종은 결과에 나오지 않으므로 보이지 않습니다.
    ///   - 인벤토리 칸(Slot)·아이템 오라 설정(AuraEffectSetting)의 Image/SpriteRenderer 기본 그림(m_Sprite): 실행 중 실제 아이템 그림으로
    ///     바뀌는 자리표시용이라, 비우지 않고 데모 원목 그림으로 바꿉니다(비우면 흰 사각형이 될 수 있음).
    /// 대신 넣을 데모 원목 그림을 못 찾으면 실패로 올립니다. 다른 곳이 같은 그림을 참조하는지는 빌드 후 ReportLockedLogSpritesInBuild 가 봅니다.
    /// </summary>
    private static int StripLockedLogSpriteRefs(string _prefabPath, HashSet<UnityEngine.Object> _locked, Sprite _demoSprite)
    {
        GameObject _root = AssetDatabase.LoadAssetAtPath<GameObject>(_prefabPath);
        if (null == _root) return MissingAsset(_prefabPath);
        if (0 == _locked.Count) return 0;

        Component[] _all = _root.GetComponentsInChildren<Component>(true);
        int _total = 0;

        for (int i = 0; i < _all.Length; i++)
        {
            if (null == _all[i]) continue;

            SerializedObject _so = new SerializedObject(_all[i]);
            SerializedProperty _it = _so.GetIterator();
            int _changed = 0;

            while (true == _it.Next(true))
            {
                if (SerializedPropertyType.ObjectReference != _it.propertyType || null == _it.objectReferenceValue) continue;
                if (false == _locked.Contains(_it.objectReferenceValue)) continue;

                if ("m_Sprite" == _it.name && null == _demoSprite)
                {
                    ReportFailure($"[DemoStrip] {_prefabPath} 의 {_all[i].GetType().Name}.{_it.propertyPath} 에 미공개 원목 그림이 있는데, 대신 넣을 데모 원목 그림을 찾지 못했습니다.");
                    continue;
                }

                _it.objectReferenceValue = "m_Sprite" == _it.name ? _demoSprite : null;
                _changed++;
            }

            if (0 == _changed) continue;

            Backup(_prefabPath);
            _so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(_all[i]);
            _total += _changed;
        }

        return _total;
    }

    /// <summary>미공개 나무(포자막)의 실드 회복 규칙입니다. EHealthComponent는 null이면 회복하지 않습니다.</summary>
    private static int StripTreeRegenStrategies(DemoFeatureScope _s)
    {
        ScriptableObject _db = AssetDatabase.LoadAssetAtPath<ScriptableObject>(TREE_STAT_DB_PATH);
        if (null == _db) return MissingAsset(TREE_STAT_DB_PATH);

        SerializedObject _so = new SerializedObject(_db);
        SerializedProperty _list = _so.FindProperty("treeStatDatas");
        int _c = 0;

        for (int i = 0; null != _list && i < _list.arraySize; i++)
        {
            SerializedProperty _e = _list.GetArrayElementAtIndex(i);
            if (true == _s.trees.Contains((TreeType)_e.FindPropertyRelative("treeType").intValue)) continue;

            _c += ClearRelativeRef(_e, "regenStrategy");
        }

        return ApplyIfChanged(_so, _db, TREE_STAT_DB_PATH, _c);
    }

#endregion

#region 정식판 기능 에셋 제외 - 도우미

    /// <summary>
    /// 프리팹 안에서 이름이 같은 컴포넌트를 전부 찾아 고칩니다. 타입을 이름으로 찾는 이유는
    /// 네임스페이스·어셈블리가 다른 런타임 타입을 이 에디터 스크립트가 직접 참조하지 않기 위해서입니다.
    /// 컴포넌트가 없으면(브랜치에 기능이 아직 없음) 조용히 0을 돌려줍니다.
    /// </summary>
    private static int EditComponents(GameObject _root, string _typeName, string _assetPath, Func<SerializedObject, int> _edit)
    {
        Component[] _all = _root.GetComponentsInChildren<Component>(true);
        int _total = 0;
        int _found = 0;

        for (int i = 0; i < _all.Length; i++)
        {
            if (null == _all[i] || _typeName != _all[i].GetType().Name) continue;

            _found++;
            SerializedObject _so = new SerializedObject(_all[i]);
            int _changed = _edit(_so);
            if (0 == _changed) continue;

            Backup(_assetPath);
            _so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(_all[i]);
            _total += _changed;
        }

        // 타입 이름으로 찾으므로, 클래스 이름이 바뀌면 조용히 0이 된다. 그러면 그 컴포넌트의 정식판 참조가 그대로 실린다.
        if (0 == _found) MissingComponent(_assetPath, _typeName);

        return _total;
    }

    private static int MissingAsset(string _assetPath)
    {
        ReportFailure($"[DemoStrip] 제외 대상 에셋을 찾지 못했습니다: {_assetPath}");
        return 0;
    }

    private static int MissingComponent(string _assetPath, string _typeName)
    {
        ReportFailure($"[DemoStrip] {_assetPath} 에서 {_typeName} 컴포넌트를 찾지 못했습니다. 이름이 바뀌었다면 DemoContentStripper 도 고치십시오.");
        return 0;
    }

    private static int ApplyIfChanged(SerializedObject _so, UnityEngine.Object _target, string _assetPath, int _changed)
    {
        if (0 == _changed) return 0;

        Backup(_assetPath);
        _so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(_target);
        return _changed;
    }

    private static int ClearRef(SerializedObject _so, string _field)
    {
        SerializedProperty _p = _so.FindProperty(_field);
        if (null == _p || SerializedPropertyType.ObjectReference != _p.propertyType || null == _p.objectReferenceValue) return 0;

        _p.objectReferenceValue = null;
        return 1;
    }

    private static int ClearRelativeRef(SerializedProperty _entry, string _field)
    {
        SerializedProperty _p = _entry.FindPropertyRelative(_field);
        if (null == _p || SerializedPropertyType.ObjectReference != _p.propertyType || null == _p.objectReferenceValue) return 0;

        _p.objectReferenceValue = null;
        return 1;
    }

    private static int ClearArray(SerializedObject _so, string _field)
    {
        SerializedProperty _p = _so.FindProperty(_field);
        if (null == _p || false == _p.isArray || 0 == _p.arraySize) return 0;

        _p.arraySize = 0;
        return 1;
    }

    /// <summary>
    /// 이름이 _typeName 인 컴포넌트가 붙은 오브젝트 아래(자신 포함)의 모든 컴포넌트에서, 다른 에셋의 그림·텍스처·재질·셰이더·소리·프리팹 참조를 끊습니다.
    /// 같은 프리팹 안의 오브젝트 참조(중첩 프리팹 내부 포함)와 스크립트·메시는 건드리지 않습니다.
    /// 데모에서 켜지지 않는 부분에만 쓰십시오. 켜지는 부분에 쓰면 빈 그림·분홍 재질이 보입니다.
    /// </summary>
    private static int ClearAssetRefsUnder(GameObject _root, string _typeName, string _assetPath)
    {
        Component[] _owners = _root.GetComponentsInChildren<Component>(true);
        int _found = 0;
        int _total = 0;

        for (int i = 0; i < _owners.Length; i++)
        {
            if (null == _owners[i] || _typeName != _owners[i].GetType().Name) continue;

            _found++;
            Component[] _parts = _owners[i].GetComponentsInChildren<Component>(true);

            for (int j = 0; j < _parts.Length; j++)
            {
                if (null == _parts[j] || _parts[j] is Transform) continue;
                // 타일맵은 타일 에셋과 그 그림을 짝으로 들고 있고, 발자국 충돌(TilemapFootprintCollider)도 이것으로 만든다. 그림만 끊으면 짝이 어긋난다.
                if ("Tilemap" == _parts[j].GetType().Name || "TilemapRenderer" == _parts[j].GetType().Name) continue;

                SerializedObject _so = new SerializedObject(_parts[j]);
                SerializedProperty _it = _so.GetIterator();
                int _changed = 0;

                while (true == _it.Next(true))
                {
                    if (SerializedPropertyType.ObjectReference != _it.propertyType) continue;

                    UnityEngine.Object _ref = _it.objectReferenceValue;
                    if (null == _ref) continue;
                    if (false == (_ref is Sprite || _ref is Texture || _ref is Material || _ref is Shader || _ref is AudioClip || _ref is GameObject)) continue;

                    string _refPath = AssetDatabase.GetAssetPath(_ref);
                    if (true == string.IsNullOrEmpty(_refPath) || _refPath == _assetPath) continue;

                    _it.objectReferenceValue = null;
                    _changed++;
                }

                if (0 == _changed) continue;

                Backup(_assetPath);
                _so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(_parts[j]);
                _total += _changed;
            }
        }

        if (0 == _found) MissingComponent(_assetPath, _typeName);

        return _total;
    }

    /// <summary>
    /// "항상 포함 셰이더"(GraphicsSettings)에서 데모에서 꺼진 기능의 셰이더를 빌드 동안 뺍니다.
    /// 기록을 먼저 남기고 빼므로, 빌드가 중간에 죽어도 RestoreAlwaysIncludedShaders 가 원래 순번에 다시 넣습니다.
    /// 지금은 회전 베기 칼날 셰이더 하나입니다(WhirlwindVFX 는 셰이더가 없으면 연출을 건너뜀).
    /// </summary>
    private static int HoldAlwaysIncludedShaders(DemoFeatureScope _s)
    {
        if (true == _s.whirlwind) return 0;

        Shader _shader = AssetDatabase.LoadAssetAtPath<Shader>(WHIRLWIND_BLADE_SHADER_PATH);
        if (null == _shader) return MissingAsset(WHIRLWIND_BLADE_SHADER_PATH);

        SerializedObject _gs = new SerializedObject(UnityEngine.Rendering.GraphicsSettings.GetGraphicsSettings());
        SerializedProperty _list = _gs.FindProperty("m_AlwaysIncludedShaders");
        if (null == _list || false == _list.isArray)
        {
            ReportFailure("[DemoStrip] GraphicsSettings 의 항상 포함 셰이더 목록을 읽지 못했습니다.");
            return 0;
        }

        int _held = 0;
        for (int i = _list.arraySize - 1; i >= 0; i--)
        {
            if (_list.GetArrayElementAtIndex(i).objectReferenceValue != _shader) continue;

            // 설정 파일 원본도 떠 둔다. 아래 저장(SaveAssets)이 뺀 목록을 디스크에 쓰므로, 복구 때 메모리와 파일을 둘 다 되돌린다.
            string _fileBackup = Path.Combine(BackupDirectory, GRAPHICS_SETTINGS_BACKUP_NAME);
            if (false == File.Exists(_fileBackup)) File.Copy(ToAbsolute(GRAPHICS_SETTINGS_PATH), _fileBackup, true);

            File.AppendAllText(Path.Combine(BackupDirectory, ALWAYS_INCLUDED_HOLD_MANIFEST), $"{i}\t{WHIRLWIND_BLADE_SHADER_PATH}\n");

            int _before = _list.arraySize;
            _list.GetArrayElementAtIndex(i).objectReferenceValue = null;
            _list.DeleteArrayElementAtIndex(i);
            if (_list.arraySize == _before) _list.DeleteArrayElementAtIndex(i);
            _held++;
        }

        if (0 == _held) return 0;

        _gs.ApplyModifiedPropertiesWithoutUndo();
        return _held;
    }

    /// <summary>HoldAlwaysIncludedShaders 가 뺀 셰이더를 원래 순번에 다시 넣고 GraphicsSettings 를 저장합니다.</summary>
    private static List<string> RestoreAlwaysIncludedShaders(string _backupDir)
    {
        List<string> _restored = new List<string>();
        string _manifest = Path.Combine(_backupDir, ALWAYS_INCLUDED_HOLD_MANIFEST);
        if (false == File.Exists(_manifest)) return _restored;

        UnityEngine.Object _settings = UnityEngine.Rendering.GraphicsSettings.GetGraphicsSettings();
        SerializedObject _gs = new SerializedObject(_settings);
        SerializedProperty _list = _gs.FindProperty("m_AlwaysIncludedShaders");

        // 기록은 뒤 순번부터 남겼으므로, 거꾸로 읽어 앞 순번부터 넣어야 원래 자리가 맞는다.
        string[] _lines = File.ReadAllLines(_manifest);
        for (int i = _lines.Length - 1; i >= 0; i--)
        {
            string[] _cols = _lines[i].Split('\t');
            if (2 != _cols.Length || false == int.TryParse(_cols[0], out int _index)) continue;

            Shader _shader = AssetDatabase.LoadAssetAtPath<Shader>(_cols[1]);
            if (null == _shader || null == _list) continue;

            bool _present = false;
            for (int j = 0; j < _list.arraySize; j++) _present |= _list.GetArrayElementAtIndex(j).objectReferenceValue == _shader;
            if (true == _present) continue;

            _index = Mathf.Clamp(_index, 0, _list.arraySize);
            _list.InsertArrayElementAtIndex(_index);
            _list.GetArrayElementAtIndex(_index).objectReferenceValue = _shader;
            _restored.Add("GraphicsSettings 항상 포함 셰이더: " + _cols[1]);
        }

        if (0 < _restored.Count) _gs.ApplyModifiedPropertiesWithoutUndo();

        // 메모리를 되돌린 뒤 파일도 원본으로 덮는다(SaveAssetIfDirty 는 프로젝트 설정을 쓰지 않는다).
        string _fileBackup = Path.Combine(_backupDir, GRAPHICS_SETTINGS_BACKUP_NAME);
        if (true == File.Exists(_fileBackup)) File.Copy(_fileBackup, ToAbsolute(GRAPHICS_SETTINGS_PATH), true);

        return _restored;
    }

    /// <summary>VFXComponent.vfxPoolDataList 에서 태그가 맞는 항목의 프리팹만 끊습니다(항목 자체는 남김).</summary>
    private static int ClearVfxPoolEntries(SerializedObject _so, HashSet<string> _tags)
    {
        if (0 == _tags.Count) return 0;

        SerializedProperty _list = _so.FindProperty("vfxPoolDataList");
        int _c = 0;

        for (int i = 0; null != _list && i < _list.arraySize; i++)
        {
            SerializedProperty _e = _list.GetArrayElementAtIndex(i);
            SerializedProperty _tag = _e.FindPropertyRelative("vfxTag");
            if (null == _tag || false == _tags.Contains(_tag.stringValue)) continue;

            _c += ClearRelativeRef(_e, "effectPrefab");
        }

        return _c;
    }

    /// <summary>맵별 목록에서 데모 최대 맵보다 뒤의 맵 항목의 참조만 끊습니다.</summary>
    private static int ClearUnreachableMapEntries(SerializedObject _so, string _listField, string _refField, DemoFeatureScope _s)
    {
        SerializedProperty _list = _so.FindProperty(_listField);
        int _c = 0;

        for (int i = 0; null != _list && i < _list.arraySize; i++)
        {
            SerializedProperty _e = _list.GetArrayElementAtIndex(i);
            SerializedProperty _map = _e.FindPropertyRelative("mapType");
            if (null == _map || true == _s.MapReachable(_map.intValue)) continue;

            _c += ClearRelativeRef(_e, _refField);
        }

        return _c;
    }

    /// <summary>
    /// Graphics/VFX/Resources 폴더의 이름을 잠시 바꿉니다. 기록을 먼저 남기고 옮기므로, 옮긴 직후
    /// 에디터가 죽어도 다음 실행 때 RestoreHeldFolders가 되돌립니다.
    /// </summary>
    private static bool HoldVfxResourcesFolder()
    {
        if (false == AssetDatabase.IsValidFolder(VFX_RESOURCES_FOLDER)) return false;

        string _held = Path.GetDirectoryName(VFX_RESOURCES_FOLDER).Replace('\\', '/') + "/" + VFX_RESOURCES_HOLD_NAME;

        if (true == AssetDatabase.IsValidFolder(_held))
        {
            ReportFailure($"[DemoStrip] {_held} 가 이미 있어 VFX Resources 폴더 제외를 건너뜁니다. 이전 빌드의 잔재인지 확인하십시오.");
            return false;
        }

        File.AppendAllText(Path.Combine(BackupDirectory, FOLDER_MOVE_MANIFEST), _held + "\t" + VFX_RESOURCES_FOLDER + "\n");

        string _error = AssetDatabase.RenameAsset(VFX_RESOURCES_FOLDER, VFX_RESOURCES_HOLD_NAME);
        if (false == string.IsNullOrEmpty(_error))
        {
            ReportFailure($"[DemoStrip] VFX Resources 폴더 이름을 바꾸지 못했습니다: {_error}");
            return false;
        }

        return true;
    }

    /// <summary>
    /// Resources 안의 파일 하나를 빌드 동안 Resources 밖(_holdPath)으로 옮깁니다. Resources 는 참조가 없어도 통째로 실리기 때문입니다.
    /// 폴더와 같은 기록 파일에 먼저 적고 옮기므로, 옮긴 직후 에디터가 죽어도 다음 실행 때 RestoreHeldFolders 가 되돌립니다.
    /// </summary>
    private static bool HoldAssetOutsideResources(string _assetPath, string _holdPath)
    {
        if (null == AssetDatabase.GetMainAssetTypeAtPath(_assetPath))
        {
            ReportFailure($"[DemoStrip] {_assetPath} 를 찾지 못해 빌드에서 빼지 못했습니다. 옮겼거나 이름을 바꿨다면 DemoContentStripper 도 고치십시오.");
            return false;
        }

        if (null != AssetDatabase.GetMainAssetTypeAtPath(_holdPath))
        {
            ReportFailure($"[DemoStrip] {_holdPath} 가 이미 있어 {_assetPath} 를 빼지 못했습니다. 이전 빌드의 잔재인지 확인하십시오.");
            return false;
        }

        File.AppendAllText(Path.Combine(BackupDirectory, FOLDER_MOVE_MANIFEST), _holdPath + "\t" + _assetPath + "\n");

        string _error = AssetDatabase.MoveAsset(_assetPath, _holdPath);
        if (false == string.IsNullOrEmpty(_error))
        {
            ReportFailure($"[DemoStrip] {_assetPath} 를 옮기지 못했습니다: {_error}");
            return false;
        }

        return true;
    }

    /// <summary>빌드 동안 옮겨 둔 폴더(이름 바꿈)와 파일(Resources 밖으로 옮김)을 기록 파일대로 되돌립니다.</summary>
    private static List<string> RestoreHeldFolders(string _backupDir)
    {
        List<string> _restored = new List<string>();
        string _manifest = Path.Combine(_backupDir, FOLDER_MOVE_MANIFEST);

        if (false == File.Exists(_manifest)) return _restored;

        string[] _lines = File.ReadAllLines(_manifest);

        for (int i = 0; i < _lines.Length; i++)
        {
            string[] _pair = _lines[i].Split('\t');
            if (2 != _pair.Length) continue;

            string _held = _pair[0];
            string _original = _pair[1];
            string _error;

            if (true == AssetDatabase.IsValidFolder(_held))
            {
                if (true == AssetDatabase.IsValidFolder(_original)) continue;
                _error = AssetDatabase.RenameAsset(_held, Path.GetFileName(_original));
            }
            else if (null != AssetDatabase.GetMainAssetTypeAtPath(_held))
            {
                if (null != AssetDatabase.GetMainAssetTypeAtPath(_original)) continue;
                _error = AssetDatabase.MoveAsset(_held, _original);
            }
            else
            {
                continue;
            }

            if (true == string.IsNullOrEmpty(_error))
            {
                _restored.Add(_original);
            }
            else
            {
                Debug.LogError($"[DemoStrip] {_held} 를 {_original} 로 되돌리지 못했습니다: {_error}\n직접 원래 자리로 옮기십시오.");
            }
        }

        return _restored;
    }

#endregion

#region 백업 / 복구

    private static string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;

    /// <summary>
    /// 백업 위치입니다. <b>Library 아래는 .gitignore 대상(/[Ll]ibrary/)입니다.</b>
    ///
    /// 빌드가 비정상 종료돼 백업이 남은 상태에서 Library를 지우면(유니티 문제 해결의 기본 수순)
    /// 여기서의 복구는 불가능해지고, 원본 에셋은 <b>수정된 채</b> 남습니다.
    /// 다만 대상 에셋은 전부 버전 관리 대상이라 그때는 git 쪽에서 되돌리면 됩니다 —
    /// 빌드가 중간에 죽었다면 Library를 지우기 전에 git status를 먼저 보십시오.
    ///
    /// 백업을 Assets 아래로 옮기지 마십시오. 그 순간 백업 파일 자체가 빌드에 실립니다.
    /// </summary>
    private static string BackupDirectory => Path.Combine(ProjectRoot, "Library", BACKUP_FOLDER);

    private static string ToAbsolute(string _assetPath)
    {
        return Path.Combine(ProjectRoot, _assetPath.Replace('/', Path.DirectorySeparatorChar));
    }

    /// <summary>
    /// 원본을 한 번만 백업합니다. 같은 에셋을 여러 단계가 고치므로(GameInstaller, AudioDatabase),
    /// 두 번째 백업이 첫 단계의 수정본을 "원본"으로 덮어쓰지 않게 합니다. 백업 폴더는 매 빌드 시작 때
    /// 복구와 함께 비워지므로 이전 빌드의 파일이 남아 있을 일은 없습니다.
    /// </summary>
    private static void Backup(string _assetPath)
    {
        string _dest = Path.Combine(BackupDirectory, Path.GetFileName(_assetPath));
        if (true == File.Exists(_dest)) return;

        File.Copy(ToAbsolute(_assetPath), _dest, true);
    }

    /// <summary>복원 추적 대상(TRACKED_ASSET_PATHS)일 때만 백업하고 true 를 돌려줍니다. 아니면 고치면 안 되므로 false 입니다.</summary>
    private static bool BackupIfTracked(string _assetPath)
    {
        if (_assetPath != FindAssetPathByFileName(Path.GetFileName(_assetPath))) return false;

        Backup(_assetPath);
        return true;
    }

    private static string FindAssetPathByFileName(string _fileName)
    {
        for (int i = 0; i < TRACKED_ASSET_PATHS.Length; i++)
        {
            if (Path.GetFileName(TRACKED_ASSET_PATHS[i]) == _fileName) return TRACKED_ASSET_PATHS[i];
        }

        return null;
    }

    /// <summary>
    /// 추적 대상에 같은 파일명이 둘 이상이면 빌드를 멈춥니다.
    ///
    /// 백업 키가 파일명이라, 충돌하면 한쪽 백업이 다른 쪽에 덮어써지고 복원 시 원본이 뒤바뀝니다.
    /// 그 결과는 "빌드는 성공했는데 에셋이 조용히 잘린 채로 남는 것"이라 늦게 발견됩니다.
    /// 여기서 터뜨리는 편이 훨씬 싸므로 예외로 올립니다.
    /// </summary>
    private static void AssertNoDuplicateFileNames()
    {
        for (int i = 0; i < TRACKED_ASSET_PATHS.Length; i++)
        {
            for (int j = i + 1; j < TRACKED_ASSET_PATHS.Length; j++)
            {
                if (Path.GetFileName(TRACKED_ASSET_PATHS[i]) != Path.GetFileName(TRACKED_ASSET_PATHS[j])) continue;

                throw new BuildFailedException(
                    $"[DemoStrip] 백업 대상 파일명이 겹칩니다: {TRACKED_ASSET_PATHS[i]} / {TRACKED_ASSET_PATHS[j]}. " +
                    "백업 키가 파일명이라 한쪽이 덮어써지고 복원이 어긋납니다. 둘 중 하나의 파일명을 바꾸십시오.");
            }
        }
    }

    /// <summary>
    /// 백업이 남아 있으면 원본으로 되돌립니다. 백업 폴더의 존재 자체가 "아직 복구 안 됨" 표시입니다.
    /// </summary>
    public static void RestoreIfNeeded(bool _isEditorStartup)
    {
        string _dir = BackupDirectory;
        if (false == Directory.Exists(_dir)) return;

        // 이름을 바꿔 둔 폴더부터 되돌린다. 아래 파일 복구와 무관하지만, 기록 파일이 백업 폴더 안에 있어
        // 폴더를 지우기 전에 읽어야 한다.
        List<string> _restored = RestoreHeldFolders(_dir);
        _restored.AddRange(RestoreAlwaysIncludedShaders(_dir));

        // .asset 뿐 아니라 .prefab도 백업되므로 전부 훑는다.
        // 이름이 복구 대상 표에 없는 파일은 아래에서 건너뛴다.
        string[] _files = Directory.GetFiles(_dir);

        for (int i = 0; i < _files.Length; i++)
        {
            string _target = FindAssetPathByFileName(Path.GetFileName(_files[i]));
            if (null == _target) continue;

            File.Copy(_files[i], ToAbsolute(_target), true);
            AssetDatabase.ImportAsset(_target, ImportAssetOptions.ForceUpdate);

            _restored.Add(_target);
        }

        Directory.Delete(_dir, true);

        if (0 == _restored.Count) return;

        string _message = "[DemoStrip] 원본 데이터베이스를 복구했습니다:\n  " + string.Join("\n  ", _restored.ToArray());

        if (true == _isEditorStartup)
        {
            Debug.LogWarning(_message + "\n이전 빌드가 정상적으로 끝나지 않은 것 같습니다. 내용이 맞는지 한 번 확인하세요.");
        }
        else
        {
            Debug.Log(_message);
        }
    }

#endregion
}

/// <summary>
/// 빌드가 도중에 죽어 백업이 남은 경우를 대비해, 에디터가 켜질 때 한 번 복구를 시도합니다.
/// </summary>
[InitializeOnLoad]
internal static class DemoContentStripRecovery
{
    static DemoContentStripRecovery()
    {
        // 에셋 임포트가 가능한 시점까지 미룬다.
        EditorApplication.delayCall += () => DemoContentStripper.RestoreIfNeeded(true);
    }
}
