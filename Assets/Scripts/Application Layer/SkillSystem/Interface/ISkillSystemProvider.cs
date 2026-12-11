using System.Collections.Generic;

public interface ISkillSystemProvider
{
    AbilityLevelUpRejectReason TryApplySkill(SkillType _type);
#if UNITY_EDITOR
    // 비용 없이 찍는 테스트 기능. 에디터 전용이다.
    AbilityLevelUpRejectReason TryApplySkillWithoutCost(SkillType _type);
#endif
    AbilityLevelUpRejectReason CanApplySkill(SkillType _type);
    void RequestSkillValuePreviewData(SkillType _type);
    bool IsApplied(SkillType _type, out int _level);
    List<SkillNode> GetPrerequisites(SkillType _type);
    SkillInfo GetSkillInfo(SkillType _type);
    long HighestDiscoveredCoinCost { get; }
    void RecordDiscoveredCoinCost(long cost);
    int GetCurrentPrestigeLevel();
    int GetCurrentPrestigeExp();
    int GetPrestigeExpLimit();
    bool IsPrestigeLevelUpLocked();
    // 대지역 경험치(기믹 특성 레벨 합). 대지역은 2~4, 0이면 표시할 대지역 없음.
    int GetCurrentRegion();
    int GetRegionExp(int _region);
    int GetRegionExpLimit(int _region);
    int GetGimmickRegion(SkillType _type);
    int GetFirstLockedPrestigeLevel();
}
