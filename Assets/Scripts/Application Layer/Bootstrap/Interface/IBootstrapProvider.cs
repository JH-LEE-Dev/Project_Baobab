
public interface IBootStrapProvider
{
    void GoToMainMenuScene();

    void GoToTownScene(bool _bNewGame);

    /// <summary>던전 → 마을 귀환 전용. 새 게임/이어하기 어느 쪽도 아니다. (BootStrap 구현부 주석 참고)</summary>
    void ReturnToTownScene();
    void GoToDungeonFromMainMenu();
    /// <summary>메인메뉴 → 새 게임+. 세이브를 지우고 튜토리얼 없이 마을에서 시작한다. (BootStrap 구현부 주석 참고)</summary>
    void GoToNewGamePlusFromMainMenu();
    public void GoToOtherScene(MapType _mapType, ForestType _forestType);

    /// <summary>마을 → 엔딩 씬. 메인메뉴로 나갈 때처럼 GameInstaller를 해제하고 넘어간다.</summary>
    void GoToEndingScene();
}
