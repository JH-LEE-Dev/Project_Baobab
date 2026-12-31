using System.Collections;
using DG.Tweening;
using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 감사 티켓으로 떠난 진 엔딩. 본편 엔딩과 같은 씬·숲·크레딧·결과창을 쓰고 순서만 새로 짠다(일반 엔딩에서는 NGPlusRun이 만들어지지 않는다).
///
///   1. 구름이 걷히며 내려오면 프로펠러기가 오솔길을 본편 차의 두 배 속도로 달리고 있다. 1스테이지 BGM. 날개에 닿는 나무는 바로 부서진다.
///   2. 오른쪽에서 검은 패널이 들어와 크레딧이 흐른다. 건너뛸 수 없고 아무 키나 누르고 있으면 빨라진다. 숲은 1 ~ 4스테이지를 한 번씩 지난다.
///   3. 패널이 빠지고 비행기가 가운데로 온 뒤, 서서히 떠올라 앞쪽 위로 화면을 벗어나며 페이드아웃.
///   4. 맑은 하늘에 작은 비행기가 난다. 잠시 뒤 어두워지며 감사 문구와 플레이 기록(본편 결과 패널)이 나오고 OK를 누르면 끝난다.
///   5. 하늘에서 구름을 지나 메인메뉴로 내려온다.
///
/// 길·카메라·스테이지 경계는 본편 UpdateCarAndCamera가 그대로 움직인다. 차 자리만 비워 두고(car = null) 비행기를 같은 줄에 놓는다.
/// </summary>
public partial class EndingDirector
{
    // 본편 차(2)의 두 배
    private const float NGPlusDriveSpeed = 4f;
    // 비행기 몸체 가운데(바퀴 기준)
    private static readonly Vector3 NGPlusLookOffset = new Vector3(0f, 1f, 0f);

    private NGPlusRun ngPlusRun;

    /// <summary>길을 만들기 전에 부른다. 감사 티켓으로 떠난 것이 아니면 아무것도 바꾸지 않는다.</summary>
    private void PrepareNGPlus()
    {
        NGPlusEndingSet set = NGPlusEndingContext.Set;
        if (null == set || null == set.airplanePrefab || null == forest) return;

        driveSpeed = NGPlusDriveSpeed;
        cameraLookOffset = NGPlusLookOffset;
        if (null != car) car.gameObject.SetActive(false);
        car = null;

        ngPlusRun = gameObject.AddComponent<NGPlusRun>();
        ngPlusRun.Setup(this, set);
    }

    /// <summary>길이 만들어진 뒤 부른다. 새 게임+ 엔딩을 시작했으면 true(본편 순서는 돌지 않는다).</summary>
    private bool TryRunNGPlus()
    {
        if (null == ngPlusRun) return false;

        ngPlusRun.Begin();
        return true;
    }

    private sealed class NGPlusRun : MonoBehaviour
    {
        private const float EngineVolume = 0.45f;
        private const float EngineCreditVolume = 0.25f;

        // 이륙: 달리는 속도를 올리다 바퀴가 뜨고, 떠오르는 빠르기가 점점 붙는다.
        private const float RunUpSeconds = 1.4f;
        private const float RunUpSpeed = 6.5f;
        private const float FlyMaxSpeed = 8f;
        private const float FlyAcceleration = 1.5f;
        private const float ClimbAcceleration = 3.8f;
        private const float ClimbMaxSpeed = 10f;
        private const float ClimbPitch = 9f;
        private const float ClimbPitchSeconds = 1.2f;
        // 뜬 뒤 카메라가 함께 가는 시간. 그 뒤에는 멈추고 비행기만 나간다.
        private const float FollowAfterLiftSeconds = 1.1f;
        private const float FlySecondsBeforeFade = 1.1f;
        private const float FlyFadeSeconds = 1.4f;
        // 바퀴가 이만큼 뜨면 날개가 나무에 닿지 않는다.
        private const float BreakMaxHeight = 0.5f;

        private const float SkyBeforeResultSeconds = 3f;
        // 새 게임+ 전용 하늘(본편 덮개의 사본)을 결과창(EndingCanvas 30000)보다 뒤에 둔다. 본편 덮개의 캔버스는 바꾸지 않는다.
        private const int SkyCanvasOrder = 29000;

        private EndingDirector owner;
        private NGPlusEndingSet set;
        private NGPlusAirplane airplane;
        private NGPlusEndingTreeBreaker breaker;
        private EndingSkyCover sky;
        private Tween engineTween;
        private float engineVolume = EngineVolume;
        private float height;
        private float climbSpeed;
        private float pitch;
        private bool bFlying;
        private bool bRoadDone;

        public void Setup(EndingDirector _owner, NGPlusEndingSet _set)
        {
            owner = _owner;
            set = _set;
        }

        public void Begin()
        {
            airplane = NGPlusAirplane.Create(set, transform, owner.forest.GetRoadPoint(owner.carRow));
            if (null != airplane) airplane.StartEngineRunning(engineVolume);
            breaker = new NGPlusEndingTreeBreaker(owner.forest, set);
            breaker.ClearBehind(owner.carRow, owner.forest.StageBandRows * 3);
            PlaceAirplane();
            StartCoroutine(Run());
        }

        // 본편 Update가 길 위 줄(carRow)과 카메라를 옮긴 뒤 같은 프레임에 비행기를 놓는다.
        private void LateUpdate()
        {
            if (bRoadDone || null == airplane) return;

            if (bFlying)
            {
                climbSpeed = Mathf.Min(ClimbMaxSpeed, climbSpeed + ClimbAcceleration * Time.deltaTime);
                height += climbSpeed * Time.deltaTime;
                pitch = Mathf.MoveTowards(pitch, ClimbPitch, ClimbPitch / ClimbPitchSeconds * Time.deltaTime);
                airplane.SetPitch(pitch);
            }

            PlaceAirplane();
            if (height < BreakMaxHeight) breaker.Advance(owner.carRow);
            owner.forest.UpdateOcclusion(airplane.BodyBounds);
        }

        private void PlaceAirplane()
        {
            if (null != airplane) airplane.SetPose(owner.forest.GetRoadPoint(owner.carRow), height, bFlying ? 0f : owner.carSpeed);
        }

        private IEnumerator Run()
        {
            // 1. 도착: 본편 엔딩과 같다.
            yield return new WaitForSeconds(owner.arriveDelay);

            if (null != owner.cover)
            {
                owner.cover.PlayReveal(null);
                owner.cover.FadeBlack(0f, owner.descentDuration);
            }

            Sound.SetProduction3DVolumeFactor(0f);
            owner.cameraLift = owner.descentHeight;
            owner.UpdateCarAndCamera(0f, true);

            Sound.PlayUI(SoundID.SkyDown);
            Sound.FadeOutBGM(owner.descentDuration * 0.5f);
            Sequence descent = DOTween.Sequence();
            descent.AppendCallback(() => Sound.RampProduction3DVolume(1f, owner.descentDuration));
            descent.Append(DOTween.To(() => owner.cameraLift, _v => owner.cameraLift = _v, 0f, owner.descentDuration));
            descent.SetEase(owner.descentEase);
            owner.cameraLiftTween = descent;
            yield return descent.WaitForCompletion();

            Sound.PlayBGM(SoundID.Stage1BGM);
            if (null != owner.birdShadows) owner.birdShadows.Begin();
            owner.forest.ShrinkRoadBehind();
            yield return new WaitForSeconds(owner.introDriveSeconds);

            // 2. 크레딧
            if (null != owner.credits)
            {
                FadeEngine(EngineCreditVolume, owner.credits.SlideDuration);
                owner.credits.SlideIn();
                yield return owner.PanCamera(1f, owner.credits.SlideDuration);

                bool bScrollDone = false;
                owner.credits.PlayScroll(() => bScrollDone = true);
                owner.creditStartTime = Time.time;
                while (false == bScrollDone) yield return null;

                yield return new WaitForSeconds(owner.afterScrollSeconds);

                owner.credits.SlideOut();
                FadeEngine(EngineVolume, owner.credits.SlideDuration);
                yield return owner.PanCamera(0f, owner.credits.SlideDuration);
            }

            yield return new WaitForSeconds(owner.beforeExitSeconds);

            // 3. 이륙
            yield return TakeOff();

            // 4. 하늘
            yield return SkyScene();

            // 5. 메인메뉴
            yield return DescendToMainMenu();
        }

        private IEnumerator TakeOff()
        {
            owner.bExiting = true; // 속도는 여기서 정한다
            float startSpeed = owner.carSpeed;
            float time = 0f;
            while (time < RunUpSeconds)
            {
                time += Time.deltaTime;
                float ratio = Mathf.Clamp01(time / RunUpSeconds);
                owner.carSpeed = Mathf.Lerp(startSpeed, RunUpSpeed, ratio * ratio);
                yield return null;
            }

            bFlying = true;
            if (null != airplane) airplane.StopGroundDust();

            time = 0f;
            bool bFading = false;
            while (time < FlySecondsBeforeFade + FlyFadeSeconds)
            {
                time += Time.deltaTime;
                owner.carSpeed = Mathf.Min(FlyMaxSpeed, owner.carSpeed + FlyAcceleration * Time.deltaTime);
                if (time >= FollowAfterLiftSeconds) owner.bCameraFollow = false;

                if (false == bFading && time >= FlySecondsBeforeFade)
                {
                    bFading = true;
                    FadeEngine(0f, FlyFadeSeconds);
                    if (null != owner.cover) owner.cover.FadeBlack(1f, FlyFadeSeconds);
                }
                yield return null;
            }
        }

        private IEnumerator SkyScene()
        {
            // 화면이 검을 때 길을 멈추고 비행기를 치운 뒤, 걷혀 있는 본편 덮개를 베껴 구름에 덮인 상태(맑은 하늘)로 깔아 둔다.
            bRoadDone = true;
            owner.bCarDriving = false;
            if (null != owner.birdShadows) owner.birdShadows.ClearFlocks();
            if (null != airplane) Destroy(airplane.gameObject);
            airplane = null;

            EndingSkyCover cover = owner.cover;
            if (null != cover)
            {
                cover.SetBlack(1f);
                sky = Instantiate(cover);
                sky.name = "NGPlusEndingSky";
                sky.SetMainMenuMode(false);
                if (sky.TryGetComponent(out Canvas canvas)) canvas.sortingOrder = SkyCanvasOrder;
                NGPlusSkyAirplane.Create(sky, set.skyAirplaneSprite);
                sky.PlayCover(0f);
                yield return null;
                yield return WaitTween(cover.FadeBlack(0f, owner.picnicFadeInSeconds));
            }

            yield return new WaitForSeconds(SkyBeforeResultSeconds);

            // 마지막 화면에 왔으면 엔딩을 본 것으로 세이브에 남긴다. 새 게임+는 이미 열려 있으므로 해금 안내는 없다.
            MarkEndingSeen();
            if (null == owner.resultPanel) yield break;

            LocalizationManager localization = FindAnyObjectByType<LocalizationManager>();
            string thanks = localization?.GetText(LocKeys.EndingUI.endingThanks);
            bool bConfirmed = false;
            owner.resultPanel.Open(EndingPlayStatsText.FormatTitle(thanks),
                EndingPlayStatsText.BuildRows(EndingContext.playStats, localization), () => bConfirmed = true);
            while (false == bConfirmed) yield return null;
        }

        // 메뉴 패널이 아래에서 올라오고 하늘·구름이 위로 걷혀, 시점이 하늘에서 메인메뉴로 내려온다. 이징은 둘 다 InOutCubic이고
        // 시간은 하늘 1.8초, 메뉴 패널 1.5초다. 사이는 구름 그림이 덮어 뒤쪽 숲이 비치지 않는다(16:9에서 매 프레임 확인).
        private IEnumerator DescendToMainMenu()
        {
            BootStrap bootStrap = FindAnyObjectByType<BootStrap>();
            float duration = null != sky ? sky.MoveDuration : owner.returnAscendDuration;

            Sound.FadeOutBGM(duration);
            Sound.PlayUI(SoundID.SkyDown);
            if (null != bootStrap)
            {
                EndingContext.bReturningToMainMenu = true;
                NGPlusMainMenuDescent.Request();
                bootStrap.BeginMainMenuReturnFromEnding();
            }

            bool bRevealed = null == sky;
            if (false == bRevealed) sky.PlayReveal(() => bRevealed = true);
            while (false == bRevealed) yield return null;

            if (null == bootStrap)
            {
                Debug.LogWarning("[EndingDirector.NGPlus] BootStrap이 없어 메인메뉴로 돌아가지 않습니다(엔딩 씬을 에디터에서 바로 켠 경우).");
                yield break;
            }

            if (null != sky) sky.Dispose();
            if (null != owner.cover) owner.cover.Dispose();
            bootStrap.GoToMainMenuScene();
        }

        private void FadeEngine(float _volume, float _seconds)
        {
            if (null != engineTween && engineTween.IsActive()) engineTween.Kill();
            engineTween = DOTween.To(() => engineVolume, _v =>
            {
                engineVolume = _v;
                if (null != airplane) airplane.SetEngineVolume(_v);
            }, _volume, _seconds);
        }

        private void OnDestroy()
        {
            if (null != engineTween && engineTween.IsActive()) engineTween.Kill();
            breaker?.Dispose();
            NGPlusEndingContext.Clear();
            NGPlusMainMenuDescent.Clear();
        }
    }
}
