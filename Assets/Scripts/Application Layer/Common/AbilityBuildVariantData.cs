using UnityEngine;

/// <summary>
/// 데모/정식/새 게임+ 특성 데이터 세트를 한 곳에서 선택합니다.
/// AbilityTool과 런타임 UI가 같은 기준을 써서 JSON과 SkillDataBase가 서로 엇갈리지 않게 합니다.
///
/// 새 게임+(NGPlus)는 빌드 종류가 아니라 정식 빌드 안의 플레이 모드다. 정식 빌드에서 NewGamePlusMode가 켜져 있으면
/// NGPlus 세트를 쓴다. 세트가 비어 있으면(아직 연결 전) 정식 세트로 돌아간다.
/// </summary>
[CreateAssetMenu(fileName = "AbilityBuildVariantData", menuName = "Game/Ability Build Variant Data")]
public class AbilityBuildVariantData : ScriptableObject
{
    [Header("Demo")]
    [SerializeField] private TextAsset demoAbilityNodeDatabase;
    [SerializeField] private SkillDataBase demoSkillDataBase;

    [Header("Full")]
    [SerializeField] private TextAsset fullAbilityNodeDatabase;
    [SerializeField] private SkillDataBase fullSkillDataBase;

    [Header("New Game+ (정식 빌드의 새 게임+ 모드)")]
    [SerializeField] private TextAsset ngPlusAbilityNodeDatabase;
    [SerializeField] private SkillDataBase ngPlusSkillDataBase;

    private bool UsesNewGamePlusSet =>
        true == NewGamePlusMode.IsActive && null != ngPlusAbilityNodeDatabase && null != ngPlusSkillDataBase;

    public TextAsset CurrentAbilityNodeDatabase =>
        BuildInfo.IsDemo ? demoAbilityNodeDatabase : (UsesNewGamePlusSet ? ngPlusAbilityNodeDatabase : fullAbilityNodeDatabase);

    public SkillDataBase CurrentSkillDataBase =>
        BuildInfo.IsDemo ? demoSkillDataBase : (UsesNewGamePlusSet ? ngPlusSkillDataBase : fullSkillDataBase);

    public TextAsset DemoAbilityNodeDatabase => demoAbilityNodeDatabase;
    public SkillDataBase DemoSkillDataBase => demoSkillDataBase;
    public TextAsset FullAbilityNodeDatabase => fullAbilityNodeDatabase;
    public SkillDataBase FullSkillDataBase => fullSkillDataBase;
    public TextAsset NewGamePlusAbilityNodeDatabase => ngPlusAbilityNodeDatabase;
    public SkillDataBase NewGamePlusSkillDataBase => ngPlusSkillDataBase;

    public string CurrentVariantLabel => BuildInfo.IsDemo ? "DEMO" : (UsesNewGamePlusSet ? "NGPLUS" : "FULL");

    public bool HasCurrentDataSet =>
        null != CurrentAbilityNodeDatabase && null != CurrentSkillDataBase;
}
