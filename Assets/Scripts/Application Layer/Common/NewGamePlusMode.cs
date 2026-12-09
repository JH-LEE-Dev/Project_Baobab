/// <summary>
/// 지금 플레이가 새 게임+(엔딩 뒤 해금되는 두 번째 회차)인지 들고 있는 앱 수명 값.
///
/// 특성 데이터(AbilityBuildVariantData)가 이 값을 보고 NGPlus 세트를 고르는데, SkillManager와 특성 UI는
/// GameInstaller가 만들어지는 순간 데이터를 읽는다. 이어하기는 세이브를 그보다 늦게(GameInstaller.LoadGame) 읽으므로
/// 세이브 안의 값만으로는 늦다. 그래서 BootStrap이 메인 메뉴에서 출발하는 순간(GameInstaller 생성 전) 정해 둔다.
///   - 새로하기: false / 새 게임+: true / 이어하기: 디스크 세이브의 bNewGamePlus(SaveManager.ReadNewGamePlusFromDisk)
/// 저장할 때는 SaveManager가 이 값을 세이브에 그대로 쓴다.
///
/// 데모 빌드에는 엔딩이 없어 새 게임+도 없다. 데모에서는 늘 false다.
/// 새 게임+를 잠근 빌드(BuildInfo.IsNewGamePlusAvailable)는 새로 시작하는 입구(메인 메뉴 버튼)만 막는다. 잠기지 않은 빌드에서 만든
/// 새 게임+ 세이브를 이어하면 그대로 새 게임+로 연다 - 본편 특성 데이터로 열면 세이브와 어긋나 그 세션 내내 저장이 막힌다.
/// </summary>
public static class NewGamePlusMode
{
    private static bool bActive;

    public static bool IsActive => false == BuildInfo.IsDemo && bActive;

    public static void SetActive(bool _bActive)
    {
        bActive = _bActive;
    }
}
