/// <summary>
/// 세이브 파일이 어느 배포 빌드에서 만들어졌는지 나타냅니다.
/// 이 값은 세이브 파일에 정수로 그대로 직렬화되므로, 기존 값의 숫자를 바꾸거나 재사용하면 안 됩니다.
/// </summary>
public enum SaveBuildVariant
{
    /// <summary>변형 표기가 없던 시절(= 이 기능이 들어가기 전 데모)의 세이브. 항상 데모로 간주합니다.</summary>
    Unknown = 0,
    Demo = 1,
    Release = 2,
}

/// <summary>
/// 이 빌드가 어느 스토어로 나가는지 나타냅니다.
///
/// 세이브에 직렬화되지 않습니다. 세이브가 어느 빌드에서 왔는지는 SaveBuildVariant가 담당하고,
/// 스토어는 세이브 폴더 자체를 가르므로(GamePaths) 파일 안에 표기할 필요가 없습니다.
///
/// 에디터 쪽 PlatformBuildModeSwitcher도 같은 열거형을 씁니다. 둘로 나누면 어느 한쪽만
/// 고쳐지는 순간 스위처가 만든 설정과 게임이 읽는 값이 어긋납니다.
/// </summary>
public enum BuildStore
{
    Steam = 0,
    Stove = 1,
    Itch = 2,
}

/// <summary>
/// 지금 실행 중인 빌드가 데모인지 정식인지 판정합니다.
///
/// [빌드 방법]
/// 정식 출시 빌드를 만들 때만 Project Settings > Player > Scripting Define Symbols 에
/// BAOBAB_FULL_RELEASE 를 추가하십시오. 데모 빌드는 아무 것도 설정할 필요가 없습니다.
///
/// 기본값(정의 없음)을 Demo로 둔 이유:
/// - 이미 배포된 데모는 변형 표기가 없어(Unknown) 어차피 데모로 판정되고, 이후 데모 패치도
///   설정을 잊어버릴 여지가 없다.
/// - 정의를 깜빡했을 때의 결과가 "정식이 데모 세이브를 이어받는 사고"가 아니라
///   "정식 빌드가 자기 세이브만 못 알아보는" 쪽이 되도록, 실수의 방향을 안전한 쪽으로 몰아둔다.
/// </summary>
public static class BuildInfo
{
#if BAOBAB_FULL_RELEASE
    public static SaveBuildVariant Variant => SaveBuildVariant.Release;
#else
    public static SaveBuildVariant Variant => SaveBuildVariant.Demo;
#endif

    public static bool IsFullRelease => SaveBuildVariant.Release == Variant;

    /// <summary>IsFullRelease의 반대입니다. 읽는 쪽 문맥에 맞는 쪽을 쓰세요.</summary>
    public static bool IsDemo => false == IsFullRelease;

    /// <summary>
    /// 이 빌드에서 새 게임+를 쓸 수 있는지입니다. 데모에는 엔딩이 없어 늘 false 입니다.
    ///
    /// BAOBAB_NGPLUS_LOCKED 는 새 게임+가 아직 공개 전일 때(예: 출시 전 지인 테스트 빌드) 빌드할 때만 켜는 디파인입니다.
    /// 켜면 메인 메뉴 버튼·엔딩 해금 안내가 뜨지 않아 새 게임+를 새로 시작할 수 없습니다(SaveManager.IsNewGamePlusUnlocked).
    /// 잠기지 않은 빌드에서 만든 새 게임+ 세이브는 이어하기로 그대로 열립니다(NewGamePlusMode).
    /// 엔딩 시청 기록과 해금 표식 파일은 평소처럼 남으므로(새로하기로 세이브를 지울 때도 옮겨 둠), 디파인 없는 빌드로 바꾸면 그대로 해금됩니다.
    /// </summary>
#if BAOBAB_NGPLUS_LOCKED
    public static bool IsNewGamePlusAvailable => false;
#else
    public static bool IsNewGamePlusAvailable => IsFullRelease;
#endif

    /// <summary>
    /// Steam 앱 ID입니다. 데모와 정식은 Steam에서 **서로 다른 앱**이라 번호가 다릅니다.
    ///
    /// 세이브 변형과 반드시 같은 디파인을 따라야 합니다. 둘이 어긋나면
    /// "정식 앱으로 실행되는데 데모 세이브를 쓰는" 같은 상태가 되고, 나중에 디파인을 맞추는
    /// 순간 그 세이브가 호환되지 않는 것으로 취급되어 덮어써집니다.
    /// 그래서 별도 상수로 두지 않고 여기서 Variant와 함께 파생시킵니다.
    ///
    /// 개발 실행용 steam_appid.txt는 코드가 아니라 파일이라 자동으로 따라오지 않습니다.
    /// 전환은 `Tools > 빌드` 메뉴를 쓰세요. 디파인과 파일을 함께 바꿔줍니다.
    ///
    /// [왜 Store를 보지 않는가 - 일부러 그렇습니다]
    /// 스토어 축이 생겼는데도 이 값이 Variant 하나만 따르는 것이 어색해 보일 수 있습니다.
    /// 하지만 이 프로퍼티를 읽는 곳은 프로젝트 전체에서 <b>SteamManager 한 곳뿐</b>이고,
    /// 그 호출은 `#if !DISABLESTEAMWORKS` 블록 안에 있습니다.
    ///
    /// Steam이 아닌 빌드(STOVE, itch)는 각자의 스토어 디파인과 짝으로 DISABLESTEAMWORKS가
    /// 켜지므로 그 블록이 통째로 컴파일에서 빠지고, 이 값은 애초에 평가되지 않습니다. 즉 스토어
    /// 분리가 런타임 분기가 아니라 <b>컴파일 단계</b>에서 끝나 있어서, 여기서 Store를 다시 볼
    /// 이유가 없습니다. 스토어가 더 늘어나도 같은 규칙(스토어 디파인 + DISABLESTEAMWORKS)을
    /// 지키는 한 이 프로퍼티는 그대로 둬도 됩니다.
    ///
    /// 디파인 짝이 어긋난 채로 배포 빌드가 나가는 경우(=이 값이 Steam이 아닌 빌드에서 살아나는
    /// 유일한 경로)는 PlatformConsistencyGuard가 빌드를 중단시켜 막습니다.
    ///
    /// 에디터 쪽은 스토어를 봅니다. PlatformBuildModeSwitcher.ExpectedSteamAppId는
    /// Steam이 아닐 때 null을 돌려주고, steam_appid.txt도 그때는 건드리지 않습니다.
    /// </summary>
    public static uint SteamAppId => IsFullRelease ? STEAM_APP_ID_RELEASE : STEAM_APP_ID_DEMO;

    /// <summary>LumberBoy</summary>
    public const uint STEAM_APP_ID_RELEASE = 5129170;

    /// <summary>LumberBoy Demo</summary>
    public const uint STEAM_APP_ID_DEMO = 5135490;

    /// <summary>
    /// 이 빌드가 나가는 스토어입니다.
    ///
    /// 극성 주의: <b>디파인이 없는 쪽이 Steam</b>입니다. GamePaths의 세이브 폴더 이름과 같은
    /// 디파인을 따르므로 둘이 어긋날 수 없습니다. (그 주석의 [극성 주의] 참고)
    ///
    /// 런타임에서 이 값이 필요한 곳은 "유저에게 스토어를 말해야 하는 화면"입니다.
    /// 데모 안내 팝업이 대표적입니다 - 상점 링크와 문구가 스토어마다 달라야 하는데,
    /// 그건 프리팹과 번역문에 들어 있어 디파인을 자동으로 따라오지 않습니다.
    ///
    /// itch는 그 화면에서 분기하지 않습니다. 정식 출시가 Steam이라 itch 데모의 상점 버튼도
    /// Steam 상점으로 보내기로 했고, 팝업의 분기가 전부 IsStove를 보므로 itch는 자연히
    /// Steam 쪽으로 떨어집니다. <b>의도한 결과이니 itch 분기를 새로 만들지 마십시오.</b>
    /// 그래서 지금 이 값을 실제로 읽는 곳은 없지만, 스토어를 표시하거나 판정해야 할 때
    /// 부정형(IsStove가 아님 등)을 쓰지 않도록 남겨 둡니다.
    /// </summary>
#if BAOBAB_STOVE
    public static BuildStore Store => BuildStore.Stove;
#elif BAOBAB_ITCH
    public static BuildStore Store => BuildStore.Itch;
#else
    public static BuildStore Store => BuildStore.Steam;
#endif

    public static bool IsStove => BuildStore.Stove == Store;

    public static bool IsItch => BuildStore.Itch == Store;

    /// <summary>
    /// 스토어가 셋이 된 뒤로는 "STOVE가 아님"이 곧 Steam이 아닙니다.
    /// 부정으로 정의하면 새 스토어가 늘어날 때마다 이 값이 조용히 그 스토어까지 삼킵니다.
    /// 다른 곳에서 스토어를 판정할 때도 같은 이유로 부정형을 쓰지 마십시오.
    /// </summary>
    public static bool IsSteam => BuildStore.Steam == Store;

    /// <summary>
    /// 세이브에 기록된 변형을 현재 빌드에서 이어서 플레이해도 되는지 판정합니다.
    /// 데모↔정식은 서로 호환되지 않으며, 호환되지 않는 세이브는 "없는 것"으로 취급되어
    /// 다음 저장 때 그대로 덮어써집니다.
    /// </summary>
    public static bool IsSaveVariantCompatible(SaveBuildVariant _savedVariant)
    {
        // 표기가 없는 세이브(Unknown)는 이 기능이 들어가기 전, 즉 데모에서만 만들어질 수 있었다.
        SaveBuildVariant _normalized = (SaveBuildVariant.Unknown == _savedVariant) ? SaveBuildVariant.Demo : _savedVariant;

        // 아직 모르는 미래 값(구버전 클라이언트가 신버전 세이브를 만난 경우)도 자연히 불일치 처리된다.
        return _normalized == Variant;
    }
}
