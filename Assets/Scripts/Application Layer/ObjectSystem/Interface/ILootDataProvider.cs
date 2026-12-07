using System;
using System.Collections.Generic;

public interface ILootDataProvider
{
    IReadOnlyList<LootType> CurrentOwnedLoots { get; }
    event Action<LootType> LootAcquiredEvent;

    /// <summary>
    /// 성장형 전리품의 지금 단계(1부터)입니다. 성장하지 않는 전리품이거나 아직 얻지 않았으면 0입니다.
    /// 지금은 "원목 보험 증서"(LostAndFoundBox)·"포자 포션"(SporePotion)·"별빛 나침반"(StarCompass)이 성장합니다
    /// (프레스티지 레벨에 따라 I → II → III). "흑요 부적"(ObsidianCharm)은 II 없이 I → III으로 자랍니다.
    /// </summary>
    int GetLootGrowthTier(LootType _lootType);

    /// <summary>다음 단계가 되는 프레스티지 레벨. 이미 최대 단계이거나 성장하지 않는 전리품이면 0.</summary>
    int GetNextGrowthPrestigeLevel(LootType _lootType);

    /// <summary>
    /// 전리품 화면에서 마지막으로 본 성장 단계. 기록이 없으면 지금 단계를 기록하고 돌려줍니다
    /// (예전 세이브·처음 얻은 전리품이 "방금 성장"으로 잘못 표시되지 않게). 아직 얻지 않았으면 기록 없이 0.
    /// </summary>
    int GetSeenLootGrowthTier(LootType _lootType);

    /// <summary>전리품 화면에서 본 성장 단계를 기록합니다. 세이브에 저장됩니다.</summary>
    void MarkLootGrowthTierSeen(LootType _lootType, int _tier);

    /// <summary>
    /// 성장형 전리품의 단계가 프레스티지 레벨 상승으로 올랐을 때 (전리품, 새 단계)로 옵니다.
    /// 처음 얻을 때는 오지 않으니, 그때는 LootAcquiredEvent를 받은 뒤 GetLootGrowthTier로 읽으세요.
    /// 효과는 다음 숲 방문부터 적용되지만, 표시는 이 알림 시점에 바꿔도 됩니다.
    /// </summary>
    event Action<LootType, int> LootGrowthTierChangedEvent;
}
