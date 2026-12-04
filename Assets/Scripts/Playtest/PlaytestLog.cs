using System.Diagnostics;

/// <summary>
/// 지인 플레이 테스트 기록의 진입점입니다. 게임 코드는 이 클래스만 부릅니다.
///
/// [정식 빌드에서 사라지는 방식]
/// 모든 함수에 [Conditional("BAOBAB_PLAYTEST")]가 붙어 있어, 디파인이 없으면 호출하는 줄이
/// 인자 계산까지 통째로 컴파일에서 빠집니다. 이 클래스 껍데기(빈 함수)만 남고 기록 본체
/// (PlaytestRecorder)는 디파인 안에서만 빌드에 들어갑니다.
/// 디파인 문자열은 PlaytestBuildToggle.PLAYTEST_DEFINE과 같아야 합니다(속성 인자라 문자열을 그대로 씀).
///
/// [게임 코드 쪽 호출 위치] - 걷어낼 때 저장소에서 "PlaytestLog." 를 검색하면 전부 나옵니다.
///   SaveManager.Initialize / Release / DeleteSaveData / ApplyLoadedData
///   SkillManager.TryApplySkill (특성 구매)
///   InDungeonObjectManager.TriggerSporeBigExplosion (포자 대폭발)
/// 나머지 기록은 모두 기존 신호(SignalHub)·이벤트 구독으로 받아 게임 코드를 건드리지 않습니다.
/// </summary>
public static class PlaytestLog
{
    /// <summary>게임 세션 시작(GameInstaller가 만들어질 때마다). 신호 구독을 시작합니다.</summary>
    [Conditional("BAOBAB_PLAYTEST")]
    public static void Attach(SaveManager _saveManager, SignalHub _signalHub, SkillSystem _skillSystem, InventoryManager _inventoryManager,
        DensityManager _densityManager, InDungeonObjectManager _inDungeonObjectManager, TutorialSystem _tutorialSystem, OffroadContainer _offroadContainer)
    {
#if BAOBAB_PLAYTEST
        PlaytestRecorder.Attach(_saveManager, _signalHub, _skillSystem, _inventoryManager, _densityManager, _inDungeonObjectManager, _tutorialSystem, _offroadContainer);
#endif
    }

    /// <summary>게임 세션 끝(메인 메뉴·엔딩으로 갈 때). 신호 구독을 풉니다.</summary>
    [Conditional("BAOBAB_PLAYTEST")]
    public static void Detach()
    {
#if BAOBAB_PLAYTEST
        PlaytestRecorder.Detach();
#endif
    }

    /// <summary>새로하기로 세이브가 지워졌다. 이 세이브 기준 플레이 시계를 0으로 돌립니다.</summary>
    [Conditional("BAOBAB_PLAYTEST")]
    public static void NewGame()
    {
#if BAOBAB_PLAYTEST
        PlaytestRecorder.NewGame();
#endif
    }

    /// <summary>이어하기로 세이브를 읽었다.</summary>
    [Conditional("BAOBAB_PLAYTEST")]
    public static void SaveLoaded()
    {
#if BAOBAB_PLAYTEST
        PlaytestRecorder.SaveLoaded();
#endif
    }

    /// <summary>특성 한 단계를 샀다. _newLevel은 산 뒤의 레벨입니다.</summary>
    [Conditional("BAOBAB_PLAYTEST")]
    public static void TraitBought(SkillType _type, int _newLevel, int _maxLevel, long _moneyCost, long _carrotCost)
    {
#if BAOBAB_PLAYTEST
        PlaytestRecorder.TraitBought(_type, _newLevel, _maxLevel, _moneyCost, _carrotCost);
#endif
    }

    /// <summary>포자 대폭발이 터졌다(전리품 효과).</summary>
    [Conditional("BAOBAB_PLAYTEST")]
    public static void SporeBigExplosion(int _tier)
    {
#if BAOBAB_PLAYTEST
        PlaytestRecorder.SporeBigExplosion(_tier);
#endif
    }
}
