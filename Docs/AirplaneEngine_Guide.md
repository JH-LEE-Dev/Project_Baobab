# 프로펠러기 엔진 사용 가이드

프로펠러기의 시동음, 프로펠러 소리, 프로펠러 애니메이션을 한 번에 켜고 끄는 `AirplaneEngine`과, 탑승·시동 연출을 맡는 `AirplaneMotion`의 사용 방법입니다.

- `Airplane.prefab`에 이미 붙어 있고 연결도 끝나 있습니다. **탑승 연출, 켜기, 끄기 세 함수만 부르면 됩니다.**
- 시동 연출(떨림, 연기, 불꽃, 먼지)은 켜기·끄기에 따라 저절로 나옵니다.
- 아직 게임에서 이 함수를 부르는 곳은 없습니다. 탑승 로직을 만들 때 연결합니다.
- 바퀴 굴리기, 비행기 이동, 캐릭터를 숨기고 태우는 처리는 이 스크립트들이 하지 않습니다.

---

## 1. 빠른 사용법

```csharp
[SerializeField] private AirplaneMotion airplaneMotion;
[SerializeField] private AirplaneEngine airplaneEngine;

airplaneMotion.PlayBoarding();              // 문이 닫히며 출렁이는 탑승 연출
if (true == airplaneMotion.IsBoarding) { }  // 탑승 연출 중인지 확인한다
airplaneEngine.StartEngine();               // 시동을 건다
airplaneEngine.StopEngine();                // 시동을 끈다
if (true == airplaneEngine.IsRunning) { }   // 켜져 있는지 확인한다
```

| 이름 | 하는 일 | 불러도 무시되는 때 |
|---|---|---|
| `PlayBoarding()` | 탑승 연출을 처음부터 재생한다(0.71초) | 비행기가 비활성 상태일 때 |
| `IsBoarding` | 탑승 연출 중이면 `true` | |
| `StartEngine()` | 시동음부터 처음 순서대로 시작한다 | 이미 켜져 있을 때, 비행기가 비활성 상태일 때 |
| `StopEngine()` | 소리와 프로펠러를 1.3초 동안 늦추며 멈춘다 | 꺼져 있을 때, 이미 끄는 중일 때 |
| `IsRunning` | 켜져 있으면 `true`. 끄기를 부르는 순간 바로 `false`가 된다 | |

부르는 순서는 **캐릭터를 숨긴다 → `PlayBoarding()` → `IsBoarding`이 `false`가 되면 `StartEngine()`** 입니다.

`AirplaneMotion`의 `OnEngineStarted()`, `OnEngineStopped()`는 `AirplaneEngine`이 부르는 함수입니다. 다른 코드에서 부르지 않습니다.

---

## 2. 타고, 켜고, 끌 때 일어나는 일

**`PlayBoarding()`을 부른 뒤**

| 시각 | 연출 |
|---|---|
| 0초 | 문이 열려 있다 |
| 0.11초 | 문의 폭이 줄어든다 |
| 0.14초 | 문 닫는 소리(`OffroadClose`) |
| 0.16초 | 문이 닫히고 몸체·바퀴·프로펠러가 희게 점멸(0.15초). 0.55초 동안 출렁인다 |
| 0.19초, 0.21초 | 앞바퀴, 뒷바퀴에서 먼지 |
| 0.71초 | `IsBoarding`이 `false`가 된다. 남은 먼지는 0.8초 안에 사라진다 |

**`StartEngine()`을 부른 뒤**

| 시각 | 프로펠러 | 소리 |
|---|---|---|
| 0초 | 멈춤 | 시동음 시작 |
| 0.1초 | 날개가 천천히 돌기 시작 | 시동음 |
| 2.5초 | 잔상이 생기며 빨라짐 | 2.65초부터 프로펠러 소리가 커지고 빨라짐 |
| 2.9초 | 최고 속도, 계속 반복 | 시동음과 프로펠러 소리가 겹침 |
| 3.95초 | 최고 속도 | 프로펠러 소리만 계속 반복 |

같은 때의 연출은 아래와 같습니다.

| 시각 | 연출 |
|---|---|
| 0.1, 0.72, 0.92, 1.42, 1.92, 2.14초 | 콜록거리며 배기 연기가 나오고 몸체가 움찔한다 |
| 1.92초 | 작은 불꽃 |
| 2.6초부터 | 남은 연기가 꼬리 쪽으로 쓸려 가고, 바닥 먼지가 나오기 시작한다 |
| 2.7초 | 불꽃과 검은 연기가 터지고 크게 움찔한다. 기수가 앞으로 살짝 쏠린다 |
| 3.0~3.6초 | 기수가 제자리로 돌아오고 떨림이 잔떨림으로 바뀐다 |
| 3.6초 이후 | 잔떨림과 바닥 먼지가 계속된다 |

**`StopEngine()`을 부른 뒤**: 소리는 1.3초 동안 작아지고 낮아지며 끝납니다. 프로펠러도 약 1.3초 동안 느려지며 멈춥니다. 떨림은 1.3초 동안 줄어듭니다. 새 연기·불꽃·먼지는 더 나오지 않고, 이미 나온 것은 제 수명까지 남습니다(길어도 2초).

**도중에 조작했을 때**

| 조작 | 결과 |
|---|---|
| 천천히 도는 중에 끄기 | 약 1초 뒤 멈춘다. 끄는 순간의 각도에 따라 날개가 한 번 살짝 튀어 보일 수 있다 |
| 막 빨라지는 순간에 끄기 | 최고 속도 그림이 잠깐 보인 뒤 느려지며 멈춘다 |
| 끄는 중에 다시 켜기 | 남은 소리를 끊고 시동음부터 다시 시작한다. 남아 있던 입자는 바로 사라지고 연출도 처음부터 다시 나온다 |
| 탑승 연출 중에 켜기 | 두 연출이 겹쳐 나온다 |
| 켜진 채 비활성화하거나 파괴하기 | 소리가 바로 꺼지고 연출은 원래 모습으로 돌아간다. 다시 활성화해도 저절로 켜지지 않으므로 `StartEngine()`을 다시 부른다 |
| `AirplaneEngine` 컴포넌트만 비활성화하기 | 소리가 바로 꺼지고, 떨림과 입자는 `StopEngine()`을 부른 때처럼 줄어들며 끝난다 |

비행기가 움직이면 소리 위치는 자동으로 따라갑니다. 화면에서 멀어지면 다른 게임 소리처럼 작아집니다.

---

## 3. 연결 예시

타고 내리는 순간에 부르는 예시입니다. 클래스와 함수 이름은 실제 탑승 로직에 맞게 바꿉니다.

```csharp
using System.Collections;
using UnityEngine;

public sealed class AirplaneBoardingExample : MonoBehaviour
{
    //외부 의존성
    [SerializeField] private AirplaneMotion airplaneMotion;
    [SerializeField] private AirplaneEngine airplaneEngine;
    [SerializeField] private GameObject character;

    [ContextMenu("타기")]
    public void OnBoarded()
    {
        StartCoroutine(BoardRoutine());
    }

    [ContextMenu("내리기")]
    public void OnLeft()
    {
        StopAllCoroutines();
        airplaneEngine.StopEngine();

        if (null != character)
            character.SetActive(true);
    }

    private IEnumerator BoardRoutine()
    {
        if (null != character)
            character.SetActive(false);

        airplaneMotion.PlayBoarding();

        while (true == airplaneMotion.IsBoarding)
            yield return null;

        airplaneEngine.StartEngine();
    }
}
```

`ContextMenu`는 확인용입니다. 플레이 중에 인스펙터에서 컴포넌트의 점 세 개 메뉴를 열고 `타기`, `내리기`를 누르면 바로 보고 들을 수 있습니다. **마을이나 던전에서 확인하세요.** 메인 메뉴에서는 3D 소리의 음량이 0이라 화면의 움직임만 보이고 소리는 나지 않습니다.

---

## 4. 주의할 점

### 비행기가 움직이거나 날 때

바닥 먼지는 비행기가 땅에 멈춰 있을 때를 기준으로 그립니다. **이동하거나 이륙할 때 먼지를 끄는 기능은 아직 없습니다.** 켜 둔 채 비행기를 옮기면 입자가 비행기에 붙어 함께 움직이고, 공중에서도 계속 나옵니다. 이동 로직을 만들 때 함께 정해야 합니다.

### 씬이 바뀔 때

씬이 새로 로드되면 `AudioManager`가 3D 소리를 모두 끄고, 음량도 0으로 낮춥니다. 음량은 하늘 카메라 연출이 진행되면서 돌아옵니다.

- **씬이 시작되자마자 켜지 않습니다.** 시동음이 들리지 않은 채 지나갑니다. 카메라 연출이 끝난 뒤에 `StartEngine()`을 부릅니다.
- **비행기를 켠 채 씬을 넘기면**(`DontDestroyOnLoad`) 소리는 끊기는데 `IsRunning`은 `true`로 남고, 소리가 저절로 돌아오지 않습니다. 새 씬에서 아래처럼 다시 켭니다. 시동음부터 다시 나옵니다.

```csharp
airplaneEngine.StopEngine();
airplaneEngine.StartEngine();
```

다른 코드에서 `Sound.StopAll3DSounds()`를 직접 부를 때도 똑같이 처리합니다.

### 일시정지

시동을 거는 처음 4초 사이에 일시정지하면(`Time.timeScale = 0`) 시동음은 계속 나오고 프로펠러는 멈춥니다. 다시 시작하면 둘 사이가 벌어집니다. 시동을 거는 동안 일시정지를 막거나, 이 차이를 받아들입니다. 이미 다 켜진 뒤에는 프로펠러 소리가 일시정지 중에도 계속 납니다. 탑승·시동 연출의 움직임과 입자는 일시정지하면 함께 멈춥니다.

---

## 5. 값 조절

### 인스펙터 (`Airplane.prefab` 루트의 `AirplaneEngine`)

| 값 | 기본값 | 뜻 |
|---|---|---|
| `propellerAnimator` | Propeller | 프로펠러의 Animator. 비워 두면 소리만 난다 |
| `propellerSpinDelay` | 0.1초 | 켠 뒤 날개가 천천히 돌기 시작하는 시각 |
| `loopStartDelay` | 2.65초 | 프로펠러 소리가 시작되는 시각 |
| `loopFadeInDuration` | 0.9초 | 프로펠러 소리가 다 커지는 데 걸리는 시간 |
| `loopPitchRampDuration` | 1.3초 | 프로펠러 소리가 제 빠르기가 되는 데 걸리는 시간 |
| `loopStartPitch` | 0.68 | 프로펠러 소리를 시작할 때의 음높이(1이 원래 높이) |
| `stopDuration` | 1.3초 | 끌 때 소리가 사라지는 데 걸리는 시간 |
| `stopPitch` | 0.3 | 끌 때 마지막 음높이 |

**박자는 함께 바꿔야 합니다.**

- 연출의 시각(콜록 6번, 2.7초의 터짐, 2.5초의 날개 가속)은 인스펙터가 아니라 `VFX_Airplane.cs` 위쪽의 상수에 있습니다. 시동음에 맞춘 값이므로 시동음을 바꾸면 함께 바꿉니다.

- 천천히 도는 길이(2.41초)는 `Airplane_Propeller_Crank.anim`에 들어 있습니다. `propellerSpinDelay`를 늦추면 빨라지는 순간도 그만큼 늦어지므로 `loopStartDelay`와 어긋납니다.
- 날개가 느려지며 멈추는 길이(1.3초)는 `Airplane_Propeller_Slow.anim`에 들어 있습니다. `stopDuration`만 바꾸면 소리와 날개가 따로 끝납니다.

### 음량 (`Assets/Scriptable Obj/Audio/AudioDatabase.asset`)

| 소리 | SoundID | 음량 |
|---|---|---|
| 시동음 | `AirplaneStartup` | 0.1 |
| 프로펠러 소리(반복) | `AirplanePropellerLoop` | 0.08 |

아직 마을이나 던전에서 다른 소리와 섞어 듣지 않았습니다. 탑승 로직을 연결한 뒤 이 값으로 크기를 맞춥니다.

---

## 6. 파일

| 파일 | 내용 |
|---|---|
| `Assets/Scripts/Presentation Layer/ObjectSystem/AirplaneEngine.cs` | 켜기·끄기 스크립트 |
| `Assets/Scripts/Presentation Layer/ObjectSystem/AirplaneMotion.cs` | 탑승·시동 연출의 움직임, 점멸, 열린 문, 문소리 |
| `Assets/Scripts/Presentation Layer/VFX/VFX_Airplane.cs` | 바퀴 먼지, 배기 연기, 불꽃, 바닥 먼지 |
| `Assets/Graphics/Objects/Airplane/Airplane_Door.png` | 열린 문 2칸 |
| `Assets/Graphics/VFX/Materials/M_AirplaneFx.mat` | 입자 재질(불꽃만 빛난다) |
| `Assets/Prefabs/Objects/Airplane/Airplane.prefab` | 비행기 프리팹. 루트에 `AirplaneEngine`, `AirplaneMotion`, `VFX_Airplane`이 붙어 있다 |
| `Assets/Animation/Airplane/AC_AirplanePropeller.controller` | 프로펠러 애니메이션 전환. 스위치는 `bRunning` |
| `Assets/Animation/Airplane/Airplane_Propeller_*.anim` | Idle(멈춤), Crank(천천히), Start(빨라짐), Fast(최고 속도), Slow(느려짐) |
| `Assets/Sounds/Airplane/Airplane_Clip/` | 시동음과 프로펠러 소리 wav |

프로펠러의 `bRunning`은 `AirplaneEngine`이 바꾸므로 다른 코드에서 건드리지 않습니다.

바퀴는 따로입니다. 비행기가 땅에서 움직일 때 `Wheel`의 Animator에서 `bRolling`을 켜고, 멈추면 끕니다.
