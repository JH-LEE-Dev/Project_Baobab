using System.Collections.Generic;

/// <summary>UI가 읽기만 하는 런 상태. RoguelikeSystem이 구현한다.</summary>
public interface IRoguelikeRunInfo
{
    ERunPhase Phase { get; }
    WaveSpec CurrentWave { get; }
    /// <summary>지역(티어)이 바뀌는 시작 웨이브 목록. 밸런스 tiers[].startWave에서 1웨이브를 뺀 오름차순(예: 8, 16, 23). 웨이브 진행 점 간격용.</summary>
    IReadOnlyList<int> RegionStartWaves { get; }
    int WaveKills { get; }

    int FieldTreeCount { get; }
    int Threshold { get; }
    int SpawnCap { get; }
    EPressureState PressureState { get; }
    /// <summary>웨이브 전투 중이고 현재 스태미너가 초당 손실 × 경고 초(밸런스 lethalWarningSeconds, 4초)보다 작거나 같아, 임계치를 넘기고 얼마 버티지 못하는 상태인가(손실 중이든 아니든). UI가 스태미너 바 경고를 미리 켜는 데 쓴다.</summary>
    bool PressureLossLethal { get; }

    bool IsCardSelectionOpen { get; }
    bool IsFirstPick { get; }
    IReadOnlyList<CardOffer> CurrentOffers { get; }
    /// <summary>제시된 _offerIndex번 칸에 리롤이 남아 있는지(카드 칸마다 1회, 기획서 v3.4 4-1).</summary>
    bool CanRerollSlot(int _offerIndex);

    /// <summary>방금 선택으로 함께 사라져야 하는 배타 카드의 제시 인덱스.</summary>
    IReadOnlyList<int> LastDiscardedOfferIndices { get; }

    RunBuildState Build { get; }
    CardDatabaseSO CardDatabase { get; }
    RoguelikeRecordData Records { get; }

    /// <summary>방금 끝난 판의 기록과 랭킹 진입 순위. 결과 화면이 읽는다.</summary>
    RunRecordEntry LastRunRecord { get; }
    int LastClearRank { get; }
    int LastUnlimitRank { get; }
}
