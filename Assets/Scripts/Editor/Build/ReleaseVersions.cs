/// <summary>
/// 배포(데모/정식)마다 따로 매기는 게임 버전입니다. <b>버전을 올릴 때는 여기만 고칩니다.</b>
///
/// [왜 따로 두는가]
/// PlayerSettings.bundleVersion 은 프로젝트에 하나뿐이라 데모와 정식이 같은 값을 씁니다.
/// 그런데 두 배포는 버전 이력이 다릅니다(데모는 1.0.x 로 공개돼 왔고, 정식은 별도로 매김).
/// 한 값을 같이 쓰면 데모 빌드 때 올린 번호가 그대로 정식 빌드에 실립니다
/// (2026-12-14 STOVE 정식 첫 빌드가 데모 번호 1.0.5 로 나갈 뻔함).
///
/// [어떻게 맞춰지는가]
/// · PlatformBuildModeSwitcher 가 `배포 - 데모` / `배포 - 정식` 으로 전환할 때 bundleVersion 을 이 값으로 씁니다.
/// · PlatformConsistencyGuard 가 배포 빌드 직전에 bundleVersion 이 이 값과 다르면 빌드를 멈춥니다.
/// 그러니 ProjectSettings 의 bundleVersion 을 손으로 고치지 마십시오. 다음 전환 때 덮어써지고,
/// 그 전에 빌드하면 가드에 걸립니다.
///
/// 메인 메뉴의 버전 문구("Demo V…"/"Release V…")와 빌드 스탬프·업로드 스크립트는 모두
/// bundleVersion 을 읽으므로 따로 고칠 곳이 없습니다.
/// </summary>
public static class ReleaseVersions
{
    /// <summary>데모 빌드 버전입니다.</summary>
    public const string DEMO = "1.0.5";

    /// <summary>정식 빌드 버전입니다. 지인 플레이 테스트·촬영용 정식 빌드도 이 값을 씁니다.</summary>
    public const string FULL = "0.9.2";

    public static string For(BuildRelease _release)
    {
        return (BuildRelease.Full == _release) ? FULL : DEMO;
    }
}
