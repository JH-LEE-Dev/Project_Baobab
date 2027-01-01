using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 프레스티지 레벨업에 필요한 경험치. 인스펙터에서 고친다(Assets/Scriptable Obj/NGPlus/PrestigeExpData_NGPlus).
/// 일반 모드 값은 GameInstaller 프리팹의 SkillManager.experienceToLevelUp에 있고, 서로 따라오지 않는다.
/// 새 게임+에서만 SkillManager.GetPrestigeExpLimit이 읽는다.
/// </summary>
[CreateAssetMenu(fileName = "PrestigeExpData_NGPlus", menuName = "Game/NGPlus Prestige Exp Data")]
public sealed class NGPlusPrestigeExpData : ScriptableObject
{
    [Tooltip("프레스티지 레벨 구간별 필요 경험치. Element 0 = 레벨 0에서 1로, Element 11 = 레벨 11에서 12로. 특성을 한 번 찍을 때마다 경험치가 1 오른다. 인덱스를 넘으면 마지막 값을 쓴다.")]
    [Min(1)]
    [SerializeField] private int[] experienceToLevelUp = { 40, 40, 60, 60, 65, 70, 70, 70, 70, 80, 80, 140 };

    public bool HasValues => null != experienceToLevelUp && 0 < experienceToLevelUp.Length;

    public int GetLimit(int _prestigeLevel) => experienceToLevelUp[Mathf.Clamp(_prestigeLevel, 0, experienceToLevelUp.Length - 1)];
}
