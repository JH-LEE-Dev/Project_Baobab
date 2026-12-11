using System;
using System.Collections.Generic;
using UnityEngine;


[Serializable]
public struct SkillSaveData
{
    public SkillType skillType;
    public int currentLevel;
}

[Serializable]
public struct SkillTreeSaveData
{
    public int prestigeLevel;
    public int skillExperience;
    public long highestDiscoveredCoinCost;
    public List<SkillSaveData> skillSaveDatas;

    public void Initialize()
    {
        if (skillSaveDatas == null) skillSaveDatas = new List<SkillSaveData>(30);
        else skillSaveDatas.Clear();
    }
}

[Serializable]
public struct ItemSaveData
{
    public ItemType itemType;
    // Log 전용
    public TreeType treeType;
    public LogState logState;
    // Loot 전용
    public LootType lootType;
    
    // 공용
    public Color color;

    // 실시간 상태 (벨트/커터 위 아이템용)
    public float durability;

    // 커터를 통과해 제재목으로 가공된 상태인지. 없으면 로드 시 원목 외형으로 복원된다.
    // 기존 세이브 파일에는 이 필드가 없어 false(원목)로 읽히는데, 가공 전 상태와 동일하므로 안전하다.
    public bool bIsTimber;

    // 제재소 "동시 가공" 특성으로 이 원목 하나에 묶인 원목 수(벨트/커터 위 아이템용). 묶음이 아니면 0으로 적고,
    // 0(기존 세이브 포함)은 1개로 읽는다.
    public int processBundleCount;

    public int ProcessBundleCount => processBundleCount > 1 ? processBundleCount : 1;

    public static int ToSavedBundleCount(int _bundleCount) => _bundleCount > 1 ? _bundleCount : 0;
}

[Serializable]
public struct BeltItemSaveData
{
    public ItemSaveData itemData;
    public Vector3 position;
    public int targetIndex;
}

[Serializable]
public struct DeactivatingItemSaveData
{
    public ItemSaveData itemData;
    public Vector3 position;
    public float remainingTime;
}

[Serializable]
public struct BeltSaveData
{
    public List<BeltItemSaveData> activeItems;
    // 벨트 끝단 퇴출 연출 대기 중인 아이템(체크포인트 통과 직후, 다음 단계로 넘어가기 직전).
    // 저장하지 않으면 저장 순간 이 구간에 걸린 아이템이 유실된다.
    public List<DeactivatingItemSaveData> deactivatingItems;
    public bool isMoving;

    public void Initialize()
    {
        if (activeItems == null) activeItems = new List<BeltItemSaveData>(10);
        else activeItems.Clear();

        if (deactivatingItems == null) deactivatingItems = new List<DeactivatingItemSaveData>(10);
        else deactivatingItems.Clear();
    }
}

[Serializable]
public struct CutterSaveData
{
    public bool bIsCutting;
    public ItemSaveData cuttingItemData;
}

[Serializable]
public struct LogProcessLineSaveData
{
    public BeltSaveData inBeltData;
    public BeltSaveData outBeltData;
    public CutterSaveData cutterData;

    // 이 라인이 컨테이너에서 마지막으로 원목을 꺼내온 뒤 경과한 시간(라인별 독립 출고 타이머).
    public float lastOutputTimeElapsed;

    public void Initialize()
    {
        inBeltData.Initialize();
        outBeltData.Initialize();
    }
}

[Serializable]
public struct InventorySlotSaveData
{
    public ItemSaveData itemSaveData;
    public int totalCount;
    public int[] treeTypeCounts; // Log 아이템인 경우 세부 나무 종류별 개수
}

[Serializable]
public struct InventorySaveData
{
    public long money;
    public long carrot;

    // 보석 나무 원석 재화. 기존 세이브 파일에는 이 필드들이 없어 0으로 읽히는데,
    // 아직 한 번도 캐지 않은 상태와 같으므로 그대로 안전하다.
    public long goldOre;
    public long diamondOre;
    public long prismOre;

    // 각 원석을 한 번이라도 얻은 적이 있는지. 보유량이 0으로 돌아가도(전부 용광로에 넣어도)
    // 이 값은 남으므로, HUD가 "이미 발견한 재화"를 계속 보여줄 수 있다.
    //
    // 기존 세이브 파일에는 이 필드들이 없어 false로 읽힌다. 그대로 두면 이미 원석을 캐 둔
    // 유저의 HUD가 초기화된 것처럼 보이므로, 읽는 쪽(InventoryManager.LoadSaveData)에서
    // 보유량이 0보다 크면 얻은 적이 있는 것으로 함께 판정한다.
    public bool bHasEverAcquiredGoldOre;
    public bool bHasEverAcquiredDiamondOre;
    public bool bHasEverAcquiredPrismOre;

    public List<InventorySlotSaveData> slots;

    public void Initialize(int _capacity)
    {
        if (slots == null) slots = new List<InventorySlotSaveData>(_capacity);
        else slots.Clear();
    }
}

[Serializable]
public struct LogProcessingSaveData
{
    public InventorySaveData containerInventoryData;
    public long shopMoney;
    // shopMoney에 쌓인 원목 수. 자동 입금 정산 때 이 수만큼(최대 50개) 금화가 날아간다. 이 필드가 없던 세이브는 0(금화 1개).
    public int shopStoredLogCount;
    public bool bFirstTimeEarnMoney;
    public bool bStop;
    public float transferInterval;
    
    // 타이밍 정보
    public float lastTransferTimeElapsed;
    public float lastOutputTimeElapsed;
    public float lastInterval;

    // 라인(벨트+커터+평가기) 상태 - 세트별로 1개씩
    public List<LogProcessLineSaveData> lineDatas;
    public int activeLineCount;

    public int logProcessingStack;

    public void Initialize()
    {
        containerInventoryData.Initialize(SYSTEM_VAR.MAX_INVENTORY_CNT);
        if (lineDatas == null) lineDatas = new List<LogProcessLineSaveData>(3);
        else lineDatas.Clear();
    }
}

/// <summary>숲 하나의 방문 횟수(PlayStatsSaveData.forestVisits).</summary>
[Serializable]
public struct ForestVisitSaveData
{
    public ForestType forestType;
    public int count;
}

/// <summary>본편 누적 플레이 기록(PlayStatsTracker). 게임 동작에는 쓰지 않는다.</summary>
[Serializable]
public struct PlayStatsSaveData
{
    public double playSeconds;
    public int exhaustCount;
    public long treeKillCount;
    public int goldTreeCount;
    public int diamondTreeCount;
    public int prismTreeCount;
    public List<ForestVisitSaveData> forestVisits;
}

/// <summary>
/// 용광로 한 대의 저장 상태. 넣어둔 원석과 진행 중인 가공량만 담는다.
///
/// 몇 대가 열려 있는지는 저장하지 않는다. 그건 특성(스킬 트리)이 정하고 스킬 트리는 이미 저장되므로,
/// 여기에 또 적으면 두 값이 어긋날 수 있다.
///
/// 배열 순서가 아니라 gemOreType으로 찾아 복원한다. 나중에 용광로 순서가 바뀌거나 종류가 늘어도
/// 엉뚱한 용광로에 남의 원석이 들어가지 않는다.
/// </summary>
[Serializable]
public struct BlastFurnaceSaveData
{
    public GemOreType gemOreType;
    public int storedOre;
    public float remainingWork;
}

/// <summary>
/// 전리품 화면에서 마지막으로 본 성장 단계(전리품별). "방금 성장" 표시 판정에 쓴다.
/// </summary>
[Serializable]
public struct LootGrowthSeenEntry
{
    public LootType lootType;
    public int tier;
}

[Serializable]
public struct MapHiddenGaugeSaveData
{
    public MapType mapType;
    public ForestType forestType;
    public float hiddenGauge;
}

[Serializable]
public struct MapAccessSaveData
{
    public MapType mapType;
    public ForestType forestType;
    public bool bCanAccess;
    public bool isUnlocked;
    public bool isNew;
    public bool hasPlayedUnlock;
}

[Serializable]
public struct MapLevelAccessSaveData
{
    public MapType mapType;
    public bool bCanAccess;
    public bool isUnlocked;
    public bool isNew;
    public bool hasPlayedUnlock;
}

[Serializable]
public struct MapTreeDensitySaveData
{
    public MapType mapType;
    public float multiplier;
}

[Serializable]
public struct EnvironmentSaveData
{
    public List<MapHiddenGaugeSaveData> hiddenGaugeDatas;
    public List<MapAccessSaveData> mapAccessDatas;
    public List<MapLevelAccessSaveData> mapLevelAccessDatas;

    public void Initialize()
    {
        if (hiddenGaugeDatas == null) hiddenGaugeDatas = new List<MapHiddenGaugeSaveData>(8);
        else hiddenGaugeDatas.Clear();

        if (mapAccessDatas == null) mapAccessDatas = new List<MapAccessSaveData>(8);
        else mapAccessDatas.Clear();

        if (mapLevelAccessDatas == null) mapLevelAccessDatas = new List<MapLevelAccessSaveData>(8);
        else mapLevelAccessDatas.Clear();
    }
}



[Serializable]
public class GameSaveData
{
    // 이 세이브를 만든 빌드(데모/정식). 값이 없는 예전 세이브는 Unknown(0)으로 역직렬화되며 데모로 간주된다.
    // Clear()에서는 건드리지 않고, 저장 직전에 SaveManager가 항상 현재 빌드 값으로 덮어쓴다.
    public SaveBuildVariant buildVariant;

    // 세이브 형식 번호. 값이 없는 예전 세이브는 0으로 읽힌다. 읽을 때 SaveManager.UpgradeSaveData가
    // 현재 형식(SaveManager.CURRENT_SAVE_VERSION)으로 올리고, 저장 직전에 항상 현재 번호로 덮어쓴다.
    // Clear()에서는 건드리지 않는다.
    public int saveVersion;

    public SkillTreeSaveData skillTreeSaveData;
    public InventorySaveData inventorySaveData;
    public LogProcessingSaveData logProcessingSaveData;
    public EnvironmentSaveData environmentSaveData;
    public InventorySaveData offroadContainerSaveData;
    public bool bHasAcquiredLostAndFoundBox;
    public bool bHasAcquiredSporePotion;
    public bool bHasAcquiredStarCompass;
    public bool bHasAcquiredObsidianCharm;
    // 유성우(별빛 나침반)·지진(흑요 부적) 스택. 원정이 끝나도 유지된다. 이 키가 없는 예전 세이브는 0으로 읽힌다.
    public int meteorShowerStack;
    public int quakeStack;
    // 데모 전용 "황금 나무" 보장을 이미 소진했는지. 이 키가 없는 예전 세이브는 false로 읽히고,
    // 그러면 특성을 찍어둔 상태에서 한 번 더 보장이 무장된다(데모 한정이라 그대로 둔다).
    public bool bGoldTreePityDone;
    // 같은 보장의 진행도. 보장은 "영구히 한 번"이어야 하므로 무장 여부와 임계값 · 지금까지 센
    // 벌목 수를 함께 저장해 세션을 넘어 누적시킨다. 저장하지 않으면 게임을 다시 켤 때마다
    // 임계값이 새로 뽑히고 벌목 수가 0으로 돌아가, 짧게 끊어 플레이하면 영영 터지지 않는다.
    //
    // goldTreePityThreshold는 무장 시 반드시 1 이상이므로, 0은 "이 키가 없는 예전 세이브"를
    // 뜻하는 신호로 쓰인다(InDungeonObjectManager.RestoreGoldTreePity 참고).
    public bool bGoldTreePityArmed;
    public int goldTreePityThreshold;
    public int goldTreePityTreeKillCount;
    // 2·3·4 대지역 첫 입장 기믹 안내(Quest UI)를 클리어했는지. 키가 없는 예전 세이브는 false로 읽힌다.
    public bool bSporeForestGuideDone;
    public bool bStarrootForestGuideDone;
    public bool bMagmaForestGuideDone;
    public List<LootType> currentOwnedLoots;
    // 처음 얻었지만 아직 마을에서 기둥 등장 연출을 보지 못한 전리품. 이 키가 없는 예전 세이브는 null로 읽혀
    // 빈 목록이 되므로, 이미 얻어 둔 전리품의 기둥은 연출 없이 서 있다.
    public List<LootType> pendingLootPillarReveals;
    // 전리품 화면에서 마지막으로 본 성장 단계. 이 키가 없는 예전 세이브는 null로 읽혀 빈 목록이 되며,
    // 기록이 없는 전리품은 처음 조회할 때 현재 단계를 본 것으로 기록하므로 "방금 성장"이 잘못 뜨지 않는다.
    public List<LootGrowthSeenEntry> lootGrowthSeenTiers;

    // 엔딩을 본 적이 있는지(엔딩 씬 마지막 화면에 도착해야 true, 그 전에 끄면 본 것으로 치지 않는다). 이 키가 없는 예전 세이브는 false로 읽힌다.
    // Clear()에서는 건드리지 않고, 저장 직전에 SaveManager가 항상 현재 값으로 덮어쓴다.
    // 예전 세이브에 남아 있는, 지금은 없는 필드의 키는 JsonUtility가 대응하는 필드가 없어 무시한다.
    public bool bEndingSeen;

    // 이 세이브가 새 게임+(NewGamePlusMode) 회차인지. 이 키가 없는 예전 세이브는 false(본편)로 읽힌다.
    // Clear()에서는 건드리지 않고, 저장 직전에 SaveManager가 항상 NewGamePlusMode.IsActive로 덮어쓴다.
    public bool bNewGamePlus;

    // 본편 누적 플레이 기록(엔딩 기록 화면용, PlayStatsTracker). 이 키가 없는 예전 세이브는 0(목록은 null)으로 읽혀 0부터 센다.
    // Clear()에서는 건드리지 않고, 저장 직전에 SaveManager가 항상 현재 값으로 덮어쓴다.
    public PlayStatsSaveData playStats;

    // 용광로 상태. 이 키가 없는 예전 세이브를 읽으면 JsonUtility가 null로 두므로, 읽는 쪽에서
    // null을 "용광로에 아무것도 없음"으로 처리한다(기존 세이브는 용광로 자체가 없던 시절이라 그게 맞다).
    public List<BlastFurnaceSaveData> blastFurnaceSaveDatas;

    public void Clear()
    {
        skillTreeSaveData.Initialize();
        inventorySaveData.Initialize(SYSTEM_VAR.MAX_INVENTORY_CNT);
        offroadContainerSaveData.Initialize(SYSTEM_VAR.MAX_INVENTORY_CNT);
        logProcessingSaveData.Initialize();
        environmentSaveData.Initialize();

        if (currentOwnedLoots == null) currentOwnedLoots = new List<LootType>(10);
        else currentOwnedLoots.Clear();

        if (pendingLootPillarReveals == null) pendingLootPillarReveals = new List<LootType>(4);
        else pendingLootPillarReveals.Clear();

        if (lootGrowthSeenTiers == null) lootGrowthSeenTiers = new List<LootGrowthSeenEntry>(4);
        else lootGrowthSeenTiers.Clear();

        if (blastFurnaceSaveDatas == null) blastFurnaceSaveDatas = new List<BlastFurnaceSaveData>(3);
        else blastFurnaceSaveDatas.Clear();

        // 이 객체는 SaveManager(DontDestroyOnLoad)에 캐싱되어 세션이 바뀌어도 살아남는다.
        // 아래 플래그들은 SaveGameData()에서 inDungeonObjectManager가 있을 때만 덮어써지므로,
        // 여기서 비워두지 않으면 이전 세션(새로하기 이전)의 값이 그대로 남을 수 있다.
        bHasAcquiredLostAndFoundBox = false;
        bHasAcquiredSporePotion = false;
        bHasAcquiredStarCompass = false;
        bHasAcquiredObsidianCharm = false;
        meteorShowerStack = 0;
        quakeStack = 0;
        bGoldTreePityDone = false;
        bGoldTreePityArmed = false;
        goldTreePityThreshold = 0;
        goldTreePityTreeKillCount = 0;
        bSporeForestGuideDone = false;
        bStarrootForestGuideDone = false;
        bMagmaForestGuideDone = false;
    }
}

/// <summary>
/// 저장 시점에 "운반 중(포터 인벤토리/컨테이너 사이를 날아가는 중)"이라 어느 컨테이너 슬롯에도
/// 아직 커밋되지 않은 로그를, 라이브 게임 상태는 전혀 건드리지 않고 직렬화될 세이브 구조체에만
/// 가상으로 합산해주는 헬퍼. (저장은 게임을 종료하지 않고 계속 진행하는 경로라, 라이브 상태를
/// 실제로 이동시키면 재개 시 눈에 보이는 교란이 생기므로 세이브 데이터에만 반영한다.)
/// </summary>
public static class SaveDataMerge
{
    private static readonly int treeTypeArrayLen = Enum.GetValues(typeof(TreeType)).Length;

    /// <summary>
    /// 로그 한 개를 이미 채워진 슬롯 저장 데이터(_data.slots)에 병합한다. 같은 (나무종류/등급)
    /// 슬롯에 자리가 있으면 거기에 합치고, 없으면 빈 슬롯에 새로 넣는다. 넣을 자리가 전혀 없으면
    /// false를 반환한다(마을 저장 조건에선 발생하지 않아야 함 - 호출부에서 경고 로그 처리).
    /// </summary>
    public static bool AddLog(ref InventorySaveData _data, TreeType _treeType, LogState _logState, Color _color, int _maxItemsPerSlot)
    {
        if (_data.slots == null) return false;

        // 1. 같은 조합의 기존 슬롯에 자리가 있으면 거기에 합친다.
        for (int i = 0; i < _data.slots.Count; i++)
        {
            InventorySlotSaveData slot = _data.slots[i];
            if (slot.itemSaveData.itemType == ItemType.Log &&
                slot.itemSaveData.treeType == _treeType &&
                slot.itemSaveData.logState == _logState &&
                slot.totalCount < _maxItemsPerSlot)
            {
                slot.totalCount++;
                if (slot.treeTypeCounts == null || slot.treeTypeCounts.Length != treeTypeArrayLen)
                    slot.treeTypeCounts = new int[treeTypeArrayLen];
                slot.treeTypeCounts[(int)_treeType]++;
                _data.slots[i] = slot;
                return true;
            }
        }

        // 2. 빈 슬롯에 새로 넣는다.
        for (int i = 0; i < _data.slots.Count; i++)
        {
            InventorySlotSaveData slot = _data.slots[i];
            if (slot.itemSaveData.itemType == ItemType.None && slot.totalCount == 0)
            {
                slot.itemSaveData = new ItemSaveData
                {
                    itemType = ItemType.Log,
                    treeType = _treeType,
                    logState = _logState,
                    color = _color
                };
                slot.totalCount = 1;
                slot.treeTypeCounts = new int[treeTypeArrayLen];
                slot.treeTypeCounts[(int)_treeType] = 1;
                _data.slots[i] = slot;
                return true;
            }
        }

        return false;
    }
}
