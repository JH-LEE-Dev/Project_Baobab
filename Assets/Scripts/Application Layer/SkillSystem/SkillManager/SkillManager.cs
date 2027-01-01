using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 런타임 스킬 데이터 노드 (트리 구조 및 레벨 관리)
/// </summary>
public class SkillNode
{
    public SkillType skillType;
    public int currentLevel;
    public int maxLevel;
    public SkillCost cost;
    public List<SkillCommandInfo> commands;
    public List<SkillNode> prerequisiteNodes;

    public bool bApplied => currentLevel > 0;

    public SkillNode(SkillType _type, int _maxLevel, SkillCost _cost, List<SkillCommandInfo> _commands)
    {
        skillType = _type;
        currentLevel = 0;
        maxLevel = _maxLevel;
        cost = _cost;
        commands = _commands;
        prerequisiteNodes = new List<SkillNode>(4);
    }

    public bool GetNextLevelCost(out long _money, out long _carrot)
    {
        int nextLevel = currentLevel + 1;
        _money = GetLevelCoinCost(nextLevel);
        _carrot = EvaluateCost(cost.carrotCurve, nextLevel);

        return true;
    }

    internal long GetLevelCoinCost(int level) => EvaluateCost(cost.moneyCurve, level);

    private static long EvaluateCost(ProgressionCurve _curve, int _targetLevel)
    {
        return MoneyMath.RoundToLong(_curve.EvaluateDecimal(_targetLevel), MidpointRounding.AwayFromZero);
    }
}

public struct SkillDispatchInfo
{
    public int level;
    public SkillCommandInfo commandInfo;
    public SkillDispatchInfo(int _level, SkillCommandInfo _info)
    {
        level = _level;
        commandInfo = _info;
    }
}

public class SkillManager : MonoBehaviour, ISkillSystemProvider
{
    public long HighestDiscoveredCoinCost { get; private set; }

    public void RecordDiscoveredCoinCost(long cost)
    {
        HighestDiscoveredCoinCost = Math.Max(HighestDiscoveredCoinCost, cost);
    }

    public event Action<SkillDispatchInfo> SkillValuePreviewRequestEvent;
    public event Action<int> PrestigeLevelIncreasedEvent;
    public Action<SkillDispatchInfo> DispatchSkillsEvent;

    // 외부 의존성
    //
    // SkillDataBase를 직접 물지 않고 한 단계 건너뛴다. 데모와 정식은 스킬 목록이 다른데,
    // 프리팹이 특정 SkillDataBase를 직접 참조하면 그 한쪽이 빌드 종류와 무관하게 그대로 실린다.
    // (실제로 GameInstaller가 SkillDataBase_Demo를 물고 있어 정식 빌드에도 데모 목록이 나갔다)
    //
    // UI(UI_TentAbilityComponent)와 AbilityTool은 이미 이 에셋을 통해 데이터를 고르므로,
    // 여기만 따로 두면 화면에 그려지는 노드 트리와 실제 스킬 목록이 서로 엇갈린다.
    // AbilityBuildVariantStripper가 빌드 시 반대 버전 참조를 끊는 것도 이 에셋 기준이라,
    // 직접 참조는 미공개 스킬 데이터가 데모 빌드에 실릴 경로로도 남는다.
    [SerializeField] private AbilityBuildVariantData abilityBuildVariantData;

    private IInventoryForSkill inventory;

    // 내부 의존성
    private Dictionary<SkillType, SkillNode> skillNodeMap;
    [SerializeField] private int prestigeLevel = 0;
    [SerializeField] private int skillExperience = 0;
    [Tooltip("프레스티지 레벨 구간별 필요 경험치 (0-1, 1-2 등). 인덱스 초과 시 마지막 값을 사용합니다.")]
    [SerializeField] private int[] experienceToLevelUp = new int[] { 40 };
    // 새 게임+ 전용 필요 경험치. 새 게임+일 때만 읽고, 비어 있으면 위의 일반 모드 값을 쓴다.
    [SerializeField] private NGPlusPrestigeExpData ngPlusPrestigeExpData;

    // 프레스티지 최대 레벨. 여기서 더 오르지 않고, 경험치도 초기화하지 않는다(HUD는 MAX로 표기).
    public const int MaxPrestigeLevel = 12;

    // 대지역 하나는 소지역 3개다. 프레스티지 레벨 3마다 다음 대지역(2-1, 3-1, 4-1, 소풍)으로 넘어간다.
    private const int PrestigeLevelsPerRegion = 3;
    private const int FirstGimmickRegion = 2;
    private const int LastGimmickRegion = 4;

    // 대지역 경험치 = 그 대지역 기믹 특성들의 현재 레벨 합. 다 채워야 다음 대지역으로 가는 레벨업(6·9·12)이 열린다.
    // 최대치는 각 특성의 최대 레벨 합이다(정식: 2스테이지 36, 3스테이지 62, 4스테이지 71).
    private static readonly SkillType[][] RegionGimmickSkills =
    {
        // 2스테이지 - 포자막 회복 억제 I·M, 포자 절단 I·M, 포자 충격 I·M, 포자막 폭발, 포자막 폭발 증폭
        new[]
        {
            SkillType.SporeShieldRegenBlock1, SkillType.SporeShieldRegenBlock3,
            SkillType.SporeShieldCut1, SkillType.SporeShieldCut3,
            SkillType.SporeShieldPenetration1, SkillType.SporeShieldPenetration3,
            SkillType.ShieldExplosionUnlock, SkillType.ShieldExplosionDamage1,
        },
        // 3스테이지 - 별 고리 베기 I·II·M, 별길 걸음 I·M, 방어막 관통력 I·M, 별자리 데미지 I·M, 발현 낙인 I·M, 별자리 잔상
        new[]
        {
            SkillType.StarMarkDamage1, SkillType.StarMarkDamage2, SkillType.StarMarkDamage3,
            SkillType.StarPathSpeedBoost1, SkillType.StarPathSpeedBoost2,
            SkillType.BarrierPenetration1, SkillType.BarrierPenetration2,
            SkillType.ConstellationDamage1, SkillType.ConstellationDamage2,
            SkillType.ManifestationBrand1, SkillType.ManifestationBrand2,
            SkillType.ConstellationAfterimage1,
        },
        // 4스테이지 - 불씨 과열 획득량 증가 I·II·M, 불씨 드랍량 증가 I·M, 열기 내성 강화 I·M, 산불조심, 과열 효율 증가, 과열 최대치 증가, 예열 I·M
        new[]
        {
            SkillType.OverheatGainBonus1, SkillType.OverheatGainBonus2, SkillType.OverheatGainBonus3,
            SkillType.EmberDropBonus1, SkillType.EmberDropBonus2,
            SkillType.TreeHeatResistance1, SkillType.TreeHeatResistance2,
            SkillType.EmberEverywhere,
            SkillType.OverheatEfficiency,
            SkillType.OverheatMaxIncrease,
            SkillType.Preheat1, SkillType.Preheat2,
        },
    };

    /// <summary>
    /// 스킬 매니저 초기화 및 스킬 트리 구축
    /// </summary>
    public void Initialize(IInventoryForSkill _inventory)
    {
        inventory = _inventory;
        HighestDiscoveredCoinCost = 0L;

        SkillDataBase skillDataBase = abilityBuildVariantData != null
            ? abilityBuildVariantData.CurrentSkillDataBase
            : null;

        if (skillDataBase == null || skillDataBase.skills == null)
        {
            Debug.LogError(
                $"[SkillManager] {BuildInfo.Variant} SkillDataBase is not assigned.");
            return;
        }

        int skillCount = skillDataBase.skills.Count;
        skillNodeMap = new Dictionary<SkillType, SkillNode>(skillCount);

        // 1단계: 모든 스킬 노드 생성
        for (int i = 0; i < skillCount; i++)
        {
            Skill skillData = skillDataBase.skills[i];

            // 중복 방지
            if (skillNodeMap.ContainsKey(skillData.skillType)) continue;

            SkillNode node = new SkillNode(
                skillData.skillType,
                skillData.maxLevel,
                skillData.cost,
                skillData.skillTypes
            );
            skillNodeMap.Add(skillData.skillType, node);
        }

        // 2단계: 선행 스킬 트리 구조 연결
        for (int i = 0; i < skillCount; i++)
        {
            Skill skillData = skillDataBase.skills[i];
            if (!skillNodeMap.TryGetValue(skillData.skillType, out SkillNode currentNode)) continue;

            List<SkillType> prerequisites = skillData.prerequisiteSkills;
            if (prerequisites == null) continue;

            for (int j = 0; j < prerequisites.Count; j++)
            {
                SkillType prereqType = prerequisites[j];
                if (skillNodeMap.TryGetValue(prereqType, out SkillNode prereqNode))
                {
                    currentNode.prerequisiteNodes.Add(prereqNode);
                }
            }
        }
    }

    /// <summary>
    /// 특정 스킬 습득 시도 (ISkillSystemProvider 구현)
    /// </summary>
    public AbilityLevelUpRejectReason TryApplySkill(SkillType _type)
    {
        //if (EnablePrototypeAutoPass)
        //return AbilityLevelUpRejectReason.Pass;

        AbilityLevelUpRejectReason reason = CanApplySkill(_type);
        if (reason != AbilityLevelUpRejectReason.Pass) return reason;

        if (!skillNodeMap.TryGetValue(_type, out SkillNode node))
            return AbilityLevelUpRejectReason.None;

        if (!node.GetNextLevelCost(out long moneyCost, out long carrotCost))
            return AbilityLevelUpRejectReason.None;

        // 1. 재화 체크 (Money)
        if (inventory.GetCurrentMoney() < moneyCost)
        {
            return AbilityLevelUpRejectReason.NotEnoughMoney;
        }

        // 2. 재화 체크 (Carrot)
        if (inventory.GetCurrentCarrot() < carrotCost)
        {
            return AbilityLevelUpRejectReason.NotEnoughCarrot;
        }

        // 재화 차감
        if (moneyCost > 0) inventory.DecreaseMoney(moneyCost);
        if (carrotCost > 0) inventory.DecreaseCarrot(carrotCost);

        RecordDiscoveredCoinCost(moneyCost);
        // 레벨업
        node.currentLevel++;

        PlaytestLog.TraitBought(_type, node.currentLevel, node.maxLevel, moneyCost, carrotCost); // PLAYTEST

        // 특성을 찍는 순간 (가벼운 진동)
        Rumble.Play(EHapticEvent.SkillPoint);

        // 경험치 증가 및 프레스티지 레벨업 처리
        skillExperience++;
        ProcessPrestigeLevelUp();

        // 스킬 적용 이벤트 발생 (등록된 모든 커맨드 발송)
        if (node.commands != null)
        {
#if UNITY_EDITOR
            Debug.Log($"특성 적용 -> 타입 : {_type} (Level: {node.currentLevel})");
#endif

            for (int i = 0; i < node.commands.Count; i++)
            {
                var info = new SkillDispatchInfo(node.currentLevel, node.commands[i]);

                DispatchSkillsEvent?.Invoke(info);
            }
        }

        return AbilityLevelUpRejectReason.Pass;
    }

    /// <summary>
    /// 해당 스킬이 습득 가능한 상태인지 확인 (ISkillSystemProvider 구현)
    /// </summary>
    public AbilityLevelUpRejectReason CanApplySkill(SkillType _type)
    {
        //if (EnablePrototypeAutoPass)
        //return AbilityLevelUpRejectReason.Pass;

        if (!skillNodeMap.TryGetValue(_type, out SkillNode node))
            return AbilityLevelUpRejectReason.None;

        // 1. 최대 레벨 체크
        if (node.currentLevel >= node.maxLevel)
        {
            return AbilityLevelUpRejectReason.MaxLevel;
        }

        // 2. 선행 스킬 습득 체크
        List<SkillNode> prerequisites = node.prerequisiteNodes;
        for (int i = 0; i < prerequisites.Count; i++)
        {
            if (!prerequisites[i].bApplied)
            {
                return AbilityLevelUpRejectReason.None; // 선행 스킬 미습득
            }
        }

        // 3. 재화 체크
        if (!node.GetNextLevelCost(out long moneyCost, out long carrotCost))
            return AbilityLevelUpRejectReason.None;

        if (inventory.GetCurrentMoney() < moneyCost)
        {
            return AbilityLevelUpRejectReason.NotEnoughMoney;
        }

        if (inventory.GetCurrentCarrot() < carrotCost)
        {
            return AbilityLevelUpRejectReason.NotEnoughCarrot;
        }

        return AbilityLevelUpRejectReason.Pass;
    }

    // 비용 없이 스킬을 찍는 테스트 기능이다. 호출하는 곳(어빌리티 트리 자동 찍기)이 모두 에디터 전용이라 빌드에서는 코드째 뺀다.
#if UNITY_EDITOR
    /// <summary>
    /// 비용(재화) 소모 없이 스킬을 습득하는 함수 (단, 선행 스킬 및 최대 레벨 조건은 확인합니다)
    /// </summary>
    public AbilityLevelUpRejectReason TryApplySkillWithoutCost(SkillType _type)
    {
        if (!skillNodeMap.TryGetValue(_type, out SkillNode node))
            return AbilityLevelUpRejectReason.None;

        // 1. 최대 레벨 체크
        if (node.currentLevel >= node.maxLevel)
        {
            return AbilityLevelUpRejectReason.MaxLevel;
        }

        // 2. 선행 스킬 습득 체크
        List<SkillNode> prerequisites = node.prerequisiteNodes;
        for (int i = 0; i < prerequisites.Count; i++)
        {
            if (!prerequisites[i].bApplied)
            {
                return AbilityLevelUpRejectReason.None; // 선행 스킬 미습득
            }
        }

        // 재화 차감 및 검사 로직 생략 (비용 없이 레벨업 진행)

        RecordDiscoveredCoinCost(node.GetLevelCoinCost(node.currentLevel + 1));
        // 레벨업
        node.currentLevel++;

        // 특성을 찍는 순간 (가벼운 진동)
        Rumble.Play(EHapticEvent.SkillPoint);

        // 경험치 증가 및 프레스티지 레벨업 처리
        skillExperience++;
        ProcessPrestigeLevelUp();

        // 스킬 적용 이벤트 발생 (등록된 모든 커맨드 발송)
        if (node.commands != null)
        {
            Debug.Log($"특성 적용(무비용) -> 타입 : {_type} (Level: {node.currentLevel})");

            for (int i = 0; i < node.commands.Count; i++)
            {
                var info = new SkillDispatchInfo(node.currentLevel, node.commands[i]);
                DispatchSkillsEvent?.Invoke(info);
            }
        }

        return AbilityLevelUpRejectReason.Pass;
    }
#endif

    /// <summary>
    /// 특정 스킬을 이미 습득했는지 확인하고 레벨을 반환함 (ISkillSystemProvider 구현)
    /// </summary>
    public bool IsApplied(SkillType _type, out int _level)
    {
        if (skillNodeMap.TryGetValue(_type, out SkillNode node))
        {
            _level = node.currentLevel;
            return node.bApplied;
        }
        _level = 0;
        return false;
    }

    /// <summary>
    /// 특정 스킬의 선행 스킬 노드 리스트를 반환 (ISkillSystemProvider 구현)
    /// </summary>
    public List<SkillNode> GetPrerequisites(SkillType _type)
    {
        if (skillNodeMap.TryGetValue(_type, out SkillNode node))
        {
            return node.prerequisiteNodes;
        }
        return null;
    }

    /// <summary>
    /// 특정 스킬의 상세 정보(레벨, 비용, 선행 스킬 등)를 반환 (ISkillSystemProvider 구현)
    /// </summary>
    public SkillInfo GetSkillInfo(SkillType _type)
    {
        SkillInfo info = new SkillInfo();
        info.skillType = _type;

        if (skillNodeMap.TryGetValue(_type, out SkillNode node))
        {
            info.currentLevel = node.currentLevel;
            info.maxLevel = node.maxLevel;

            long nextCarrotCost;
            long nextMoneyCost;
            // 다음 레벨 비용 계산
            node.GetNextLevelCost(out nextMoneyCost, out nextCarrotCost);

            if (nextMoneyCost > 0)
            {
                info.nextCost = nextMoneyCost;
                info.moneyType = MoneyType.Coin;
            }
            else if (nextCarrotCost > 0)
            {
                info.nextCost = nextCarrotCost;
                info.moneyType = MoneyType.Carrot;
            }


            // 선행 스킬 리스트 구성
            if (node.prerequisiteNodes != null && node.prerequisiteNodes.Count > 0)
            {
                info.prerequisiteSkills = new List<SkillType>(node.prerequisiteNodes.Count);
                for (int i = 0; i < node.prerequisiteNodes.Count; i++)
                {
                    info.prerequisiteSkills.Add(node.prerequisiteNodes[i].skillType);
                }
            }
        }

        return info;
    }

    /// <summary>
    /// 세이브를 위해 현재 습득한(레벨 > 0) 모든 스킬 데이터를 리스트에 채워줌 (GC Alloc 최소화)
    /// </summary>
    public void PopulateSkillSaveData(ref SkillTreeSaveData _saveData)
    {
        _saveData.prestigeLevel = prestigeLevel;
        _saveData.skillExperience = skillExperience;
        _saveData.highestDiscoveredCoinCost = HighestDiscoveredCoinCost;
        _saveData.skillSaveDatas.Clear();

        foreach (var pair in skillNodeMap)
        {
            SkillNode node = pair.Value;
            if (node.currentLevel > 0)
            {
                _saveData.skillSaveDatas.Add(new SkillSaveData
                {
                    skillType = node.skillType,
                    currentLevel = node.currentLevel
                });
            }
        }
    }

    /// <summary>
    /// 세이브된 데이터를 불러와서 스킬 상태를 복구하고 효과를 적용함
    /// </summary>
    public void LoadSaveData(SkillTreeSaveData _data)
    {
        prestigeLevel = _data.prestigeLevel;
        skillExperience = _data.skillExperience;
        HighestDiscoveredCoinCost = Math.Max(0L, _data.highestDiscoveredCoinCost);
        bool restoreLegacyCosts = HighestDiscoveredCoinCost == 0L;

        if (_data.skillSaveDatas == null) return;

        // 불러오는 동안은 특성마다 레벨 1부터 다시 보내므로(다 찍은 세이브면 800번 넘게) 명령별 확인 로그를 찍지 않는다.
        SkillCommand.bSuppressDebugLog = true;
        try
        {
            foreach (var data in _data.skillSaveDatas)
            {
                if (skillNodeMap.TryGetValue(data.skillType, out SkillNode node))
                {
                    node.currentLevel = data.currentLevel;
                    if (restoreLegacyCosts)
                    {
                        int acquiredLevels = Mathf.Min(node.currentLevel, node.maxLevel);
                        for (int level = 1; level <= acquiredLevels; level++)
                            RecordDiscoveredCoinCost(node.GetLevelCoinCost(level));
                    }

                    // 스킬 효과 재적용 (각 레벨에 대해 이벤트를 발송해야 할 수도 있으나,
                    // 현재 구조상 마지막 레벨의 효과만 발송해도 누적되는지 확인 필요.
                    // 대부분의 시스템이 레벨별 절대값을 사용한다면 마지막 레벨만 발송)
                    if (node.commands != null)
                    {
                        for (int lvl = 1; lvl <= node.currentLevel; lvl++)
                        {
                            for (int i = 0; i < node.commands.Count; i++)
                            {
                                var info = new SkillDispatchInfo(lvl, node.commands[i]);
                                DispatchSkillsEvent?.Invoke(info);
                            }
                        }
                    }
                }
            }
        }
        finally
        {
            SkillCommand.bSuppressDebugLog = false;
        }
        Debug.Log("[SkillManager] Skill Save Data Loaded and Applied.");
    }

    public int GetCurrentPrestigeLevel()
    {
        return prestigeLevel;
    }

    public int GetCurrentPrestigeExp()
    {
        return skillExperience;
    }

    public int GetPrestigeExpLimit()
    {
        return GetPrestigeExpLimit(prestigeLevel);
    }

    private int GetPrestigeExpLimit(int _prestigeLevel)
    {
        if (NewGamePlusMode.IsActive && null != ngPlusPrestigeExpData && ngPlusPrestigeExpData.HasValues) return ngPlusPrestigeExpData.GetLimit(_prestigeLevel);

        if (experienceToLevelUp == null || experienceToLevelUp.Length == 0) return 40;
        int index = Mathf.Clamp(_prestigeLevel, 0, experienceToLevelUp.Length - 1);
        return experienceToLevelUp[index];
    }

    /// <summary>
    /// 쌓인 경험치로 오를 수 있는 만큼 프레스티지 레벨을 올린다.
    /// 다음 대지역으로 넘어가는 레벨(6·9·12)은 지금 대지역 경험치를 다 채워야 열린다. 잠긴 동안에도 경험치는 계속 쌓이고,
    /// 잠금이 풀리면 넘친 만큼 한 번에 여러 레벨을 오를 수 있다(남은 경험치는 다음 레벨로 이월 - 유실 없음).
    /// </summary>
    private void ProcessPrestigeLevelUp()
    {
        int levelBefore = prestigeLevel;

        while (prestigeLevel < MaxPrestigeLevel &&
               skillExperience >= GetPrestigeExpLimit(prestigeLevel) &&
               false == IsRegionGateLocked(prestigeLevel + 1))
        {
            skillExperience -= GetPrestigeExpLimit(prestigeLevel);
            prestigeLevel++;
        }

        if (prestigeLevel == levelBefore)
            return;

        // 프레스티지 레벨업은 특성 습득 진동보다 훨씬 세고 길어서, 같은 프레임에 겹쳐도
        // GamepadHaptics의 "더 강한 쪽이 이긴다" 규칙에 따라 이쪽 파형이 남는다.
        Rumble.Play(EHapticEvent.PrestigeLevelUp);

        // 여러 레벨을 한 번에 올라도 알림은 한 번만 보낸다(지역 해금·전리품 성장은 최종 레벨 기준으로 처리된다).
        PrestigeLevelIncreasedEvent?.Invoke(prestigeLevel);
    }

    // _targetLevel로 오르는 것이 대지역 경험치 때문에 막혀 있는가.
    private bool IsRegionGateLocked(int _targetLevel)
    {
        if (_targetLevel % PrestigeLevelsPerRegion != 0)
            return false;

        int region = _targetLevel / PrestigeLevelsPerRegion;
        if (region < FirstGimmickRegion || region > LastGimmickRegion)
            return false;

        int limit = GetRegionExpLimit(region);
        return limit > 0 && GetRegionExp(region) < limit;
    }

    /// <summary>
    /// 지금 진행 중인 대지역(2~4). 2-1에 들어가기 전(프레스티지 레벨 3 미만)이거나 기믹 특성이 없는 데이터(데모)면 0.
    /// 프레스티지 레벨 12(소풍)는 4스테이지를 다 채운 상태로 본다.
    /// </summary>
    public int GetCurrentRegion()
    {
        if (prestigeLevel < (FirstGimmickRegion - 1) * PrestigeLevelsPerRegion)
            return 0;

        int region = Mathf.Clamp(prestigeLevel / PrestigeLevelsPerRegion + 1, FirstGimmickRegion, LastGimmickRegion);
        return GetRegionExpLimit(region) > 0 ? region : 0;
    }

    public int GetRegionExp(int _region)
    {
        SkillType[] skills = GetRegionGimmickSkills(_region);
        if (skills == null || skillNodeMap == null)
            return 0;

        int sum = 0;
        for (int i = 0; i < skills.Length; i++)
        {
            if (skillNodeMap.TryGetValue(skills[i], out SkillNode node))
                sum += node.currentLevel;
        }

        return sum;
    }

    public int GetRegionExpLimit(int _region)
    {
        SkillType[] skills = GetRegionGimmickSkills(_region);
        if (skills == null || skillNodeMap == null)
            return 0;

        int sum = 0;
        for (int i = 0; i < skills.Length; i++)
        {
            if (skillNodeMap.TryGetValue(skills[i], out SkillNode node))
                sum += node.maxLevel;
        }

        return sum;
    }

    /// <summary>
    /// 프레스티지 경험치는 다 찼는데 대지역 경험치가 모자라 다음 레벨로 못 오르는 상태(HUD 자물쇠).
    /// </summary>
    public bool IsPrestigeLevelUpLocked()
    {
        return prestigeLevel < MaxPrestigeLevel &&
               skillExperience >= GetPrestigeExpLimit(prestigeLevel) &&
               IsRegionGateLocked(prestigeLevel + 1);
    }

    private static SkillType[] GetRegionGimmickSkills(int _region)
    {
        int index = _region - FirstGimmickRegion;
        return index >= 0 && index < RegionGimmickSkills.Length ? RegionGimmickSkills[index] : null;
    }

    public int GetGimmickRegion(SkillType _type)
    {
        for (int region = FirstGimmickRegion; region <= LastGimmickRegion; region++)
        {
            if (Array.IndexOf(GetRegionGimmickSkills(region), _type) >= 0)
                return region;
        }

        return 0;
    }

    public int GetFirstLockedPrestigeLevel()
    {
        for (int region = FirstGimmickRegion; region <= LastGimmickRegion; region++)
        {
            int targetLevel = GetRegionGatePrestigeLevel(region);
            if (targetLevel > prestigeLevel && IsRegionGateLocked(targetLevel))
                return targetLevel;
        }

        return MaxPrestigeLevel + 1;
    }

    internal static int GetRegionGatePrestigeLevel(int region) => region * PrestigeLevelsPerRegion;

    public void RequestSkillValuePreviewData(SkillType _type)
    {
        if (skillNodeMap.TryGetValue(_type, out SkillNode node))
        {
            if (node.commands != null)
            {
                int targetLevel = Mathf.Min(node.currentLevel + 1, node.maxLevel);
                for (int i = 0; i < node.commands.Count; i++)
                {
                    SkillDispatchInfo info = new SkillDispatchInfo(targetLevel, node.commands[i]);
                    SkillValuePreviewRequestEvent?.Invoke(info);
                }
            }
        }
    }
}
