using System.Collections;
using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 프로펠러기를 타고 떠나는 엔딩 출발. 본편 엔딩 출발(EndingDepartureRoutine)과 순서는 같고 차 대신 비행기가 움직인다.
///   주인이 탄다 → 강아지가 달려와 탄다 → 시동(콜록거리다 펑) → 바퀴를 굴리며 앞으로 나아간다 → 나아가는 동안 카메라가 하늘로 올라가고 구름이 덮는다 → 엔딩 씬.
/// </summary>
public partial class TownProductionManager
{
    // 한 명이 탄 뒤 다음으로 넘어가기까지(본편 엔딩 출발과 같다)
    private const float NGPlusAfterBoardSeconds = 0.25f;
    // 시동을 건 뒤 바퀴가 구르기까지. 펑(2.7초) 하고 기수가 가라앉은 다음이다.
    private const float NGPlusTaxiDelay = 3.4f;
    private const float NGPlusTaxiAcceleration = 2.6f;
    private const float NGPlusTaxiMaxSpeed = 9f;
    // 구르기 시작한 뒤 카메라가 올라가기까지
    private const float NGPlusAscendDelay = 1.1f;

    private bool StartNGPlusEndingDeparture(PuppyManager _puppyManager)
    {
        TownObjectManager townObjectManager = FindAnyObjectByType<TownObjectManager>();
        NGPlusAirplane airplane = null != townObjectManager ? NGPlusTownAirplane.Of(townObjectManager).BeginDeparture() : null;
        if (null == airplane) return false;

        endingDepartureCoroutine = StartCoroutine(NGPlusEndingDepartureRoutine(_puppyManager, airplane));
        return true;
    }

    private IEnumerator NGPlusEndingDepartureRoutine(PuppyManager _puppyManager, NGPlusAirplane _airplane)
    {
        // 1. 주인 탑승
        inputManager.PauseMove(true);

        originalRidePosition = character.transform.position;
        character.transform.position = characterRidePoint.position;
        character.bRide = true;
        character.gameObject.SetActive(false);
        character.EnableShadow();
        yield return NGPlusBoardRoutine(_airplane);

        // 2. 강아지가 주인이 오른 자리까지 달려와 똑같이 탄다.
        if (null != _puppyManager && _puppyManager.HasPuppyInTown)
        {
            bool bArrived = false;
            _puppyManager.BoardVehicle(originalRidePosition, () => bArrived = true);
            while (false == bArrived) yield return null;

            _puppyManager.HidePuppyForRide();
            yield return NGPlusBoardRoutine(_airplane);
        }

        EndingBoardedEvent?.Invoke();

        // 3. 시동
        inputManager.PauseInteractKey(true); // 종료 시점은 EndingAscendComplete()
        StartCoroutine(PopupUIDown());
        Rumble.Play(EHapticEvent.VehicleIgnition);
        _airplane.StartEngine();
        yield return new WaitForSeconds(NGPlusTaxiDelay);

        // 4. 바퀴를 굴리며 본편 차가 나가는 길을 따라 나아간다. 나아가는 동안 카메라가 올라간다.
        Vector3 ground = _airplane.transform.position;
        Vector3 direction = offroadDriveEndPoint.position - ground;
        direction.z = 0f;
        direction.Normalize();
        float speed = 0f;
        float elapsed = 0f;
        bool bAscending = false;
        while (null != _airplane)
        {
            speed = Mathf.MoveTowards(speed, NGPlusTaxiMaxSpeed, NGPlusTaxiAcceleration * Time.deltaTime);
            ground += direction * (speed * Time.deltaTime);
            _airplane.SetPose(ground, 0f, speed);

            elapsed += Time.deltaTime;
            if (false == bAscending && elapsed >= NGPlusAscendDelay)
            {
                bAscending = true;
                BeginNGPlusEndingAscend();
            }

            yield return null;
        }
    }

    private static IEnumerator NGPlusBoardRoutine(NGPlusAirplane _airplane)
    {
        Rumble.Play(EHapticEvent.VehicleBoard);
        _airplane.PlayBoarding(); // 문소리는 비행기가 낸다
        while (_airplane.IsBoarding) yield return null;
        yield return new WaitForSeconds(NGPlusAfterBoardSeconds);
    }

    // 본편 StartEndingSkyRoutine과 같은 순서: BGM 페이드아웃 → 카메라 상승 → 구름이 덮음(같은 프레임).
    private void BeginNGPlusEndingAscend()
    {
        Sound.FadeOutBGM(endingAscendDuration);
        skyCameraProductionManager.PlayAscendForEnding(character.transform, endingAscendDuration, endingAscendHoverSeconds, EndingAscendComplete);

        EndingSkyCover cover = EndingSkyCover.Create(endingSkyCoverPrefab);
        if (null != cover) cover.PlayCover();
    }
}
