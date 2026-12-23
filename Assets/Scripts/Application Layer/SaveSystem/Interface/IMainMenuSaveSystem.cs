public interface IMainMenuSaveSystem
{
    bool HasSaveData();
    bool IsNewGamePlusUnlocked();
    bool IsNewGamePlusRevealPending();
    void MarkNewGamePlusRevealed();
}
