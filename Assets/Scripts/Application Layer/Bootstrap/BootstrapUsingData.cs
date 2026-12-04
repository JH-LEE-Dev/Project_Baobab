
public enum SceneType
{
    None,
    MainMenu,
    Town,
    DungeonScene,
    MAX,

    // 엔딩 씬. 기존 값(특히 MAX)의 정수값이 바뀌지 않도록 맨 뒤에 붙였다.
    // 6은 예전에 이 앞에 있던 값을 지울 때 엔딩의 정수값이 바뀌지 않도록 고정한 것이다.
    Ending = 6,
}

public struct SceneChangeData
{
    public SceneType currentScene;
    public SceneType prevScene;
    public ForestType forestType;
    public MapType mapType;
    public SceneChangeData(SceneType _currentScene, SceneType _prevScene, ForestType _forestType, MapType _mapType)
    {
        currentScene = _currentScene;
        prevScene = _prevScene;
        mapType = _mapType;
        forestType = _forestType;
    }
}