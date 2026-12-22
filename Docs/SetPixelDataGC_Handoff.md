# SetPixelData GC 할당 제거: 변경 내역과 인계

작성일 2026-12-22 · 브랜치 SW-Branch · Unity 6000.4.10f1

- 1~3장: UI 쪽에서 바꾼 내용(완료)
- 4장: Application Layer 담당자에게 넘기는 내용(미수정)

## 1. 배경

`Texture2D.SetPixelData(배열, 0)`은 코드가 색을 채운 배열을 텍스처에 복사하는 유니티 함수다. 에디터에서 재면 호출마다 관리 힙 할당이 1건 생긴다. 초당 수십 번 다시 그리는 UI에서는 이 할당이 계속 쌓인다.

| 방법 | 쓸 수 있는 배열 | 100회 호출의 할당 |
|---|---|---|
| `SetPixelData(배열, 0)` | 제한 없음 | 100건 |
| `SetPixels32(배열)` | `Color32[]` | 0건 |
| `GetPixelData<T>(0).CopyFrom(배열)` | 텍스처 형식과 맞는 배열 | 0건 |

세 방법 모두 뒤에 `Apply`를 불러야 화면에 반영된다.

## 2. UI 변경 내역 (완료)

`SetPixelData(버퍼, 0)` 12곳을 `SetPixels32(버퍼)`로 바꿨다. 12곳 모두 `Color32[]` 버퍼, RGBA32 텍스처, 밉맵 없음이고 버퍼 길이는 너비 × 높이와 같다.

경로는 `Assets/Scripts/Presentation Layer/UISystem/UIView/` 아래다.

| 파일 | 행 | 함수 | 화면에서 보이는 것 | 호출 시점 |
|---|---|---|---|---|
| `HUD/Stemina/HUD_Stemina.cs` | 874 | BuildPrismFaces | (초기화) | 윤곽 표를 만들 때 |
| | 947 | StopPrism | 무적 프리즘 | 프리즘이 끝날 때 1회 |
| | 1198 | PaintPrism | 무적 프리즘 | 무적 중 14fps + 채움 픽셀이 바뀐 프레임 |
| | 1538 | ClearEdgePixels | 바 앞쪽 머리 | 머리를 지울 때 1회 |
| | 1704 | PaintFrontEdge | 바 앞쪽 머리 | 바가 비거나 가득 차지 않은 동안 30fps + 채움 픽셀이 바뀐 프레임 |
| `HUD/Equipment/HUD_HeatSparks.cs` | 74 | Initialize | (초기화) | 최초 1회 |
| | 215 | Redraw | 과열 게이지 불티 | 불티가 있는 동안 30fps |
| `HUD/Equipment/HUD_HeatNumber.cs` | 205 | Rebuild | 과열 단계·배율 숫자 | 숫자가 바뀔 때 |
| `TentUI/AbilityRegionNumber.cs` | 219 | Rebuild | 지역 경험치 숫자 | 숫자가 바뀔 때 |
| `MenuPopup/VehicleMap/HUD_PopupNav_RegionUnlockFx.cs` | 516 | EnsureReady | (초기화) | 최초 1회 |
| | 1812 | Redraw | 대지역 해금 연출 | 연출 중 30fps |
| | 1842 | EndPlay | 대지역 해금 연출 | 연출이 끝날 때 1회 |

- 초기화용 3곳도 함께 바꿨다. 같은 텍스처에 두 방식을 섞지 않기 위해서다.
- `HUD_PopupNav_RegionUnlockFx.cs` 160행 주석의 함수 이름도 맞췄다.
- 변수명, 그리기 계산, 호출 주기, `Apply(false)`, 프리팹은 바꾸지 않았다.

## 3. UI 검증 결과

편집 모드에서 실제 프리팹의 컴포넌트를 띄우고, 같은 입력으로 수정 전후 텍스처의 원본 바이트를 비교했다.

| 대상 | 수정 전 할당 (100회) | 수정 후 할당 (100회) | 비교한 그림 | 바이트 차이 |
|---|---|---|---|---|
| 스태미너 바 머리 | 100건 | 0건 | 301장 | 0 |
| 스태미너 무적 프리즘 | 100건 | 0건 | 302장 | 0 |
| 과열 불티 | 100건 | 0건 | 401장 | 0 |
| 과열 숫자 | 100건 | 0건 | 1,500장 | 0 |
| 지역 경험치 숫자 | 100건 | 0건 | 1,000장 | 0 |
| 대지역 해금 연출 | 100건 | 0건 | 4지역 × 104장 | 0 |

- 컴파일 오류 0건.
- 플레이 모드와 빌드 실행 파일에서는 재지 않았다.
- 검증용 임시 스크립트는 지웠다.

## 4. Application Layer 인계 (미수정)

경로는 `Assets/Scripts/Application Layer/` 아래다. 세 곳 모두 `byte[]` 배열과 R8 텍스처다.

| 파일 | 행 | 현재 코드 |
|---|---|---|
| `EnvironmentSystem/TileMapGenerator/StageLavaGlow.cs` | 179 | `glowTexture.SetPixelData(glowBytes, 0);` |
| `EnvironmentSystem/TileMapGenerator/StageLavaSeaMap.cs` | 60 | `seaTexture.SetPixelData(seaBytes, 0);` |
| `EnvironmentSystem/TileMapGenerator/StageShoreMap.cs` | 167 | `shoreTexture.SetPixelData(shoreBytes, 0);` |

### 반복 호출 여부

- **본편: 반복 아님.** `TileMapGenerator.ApplyStageAmbienceMaps`에서 맵을 만들 때 1회 부른다.
- **엔딩: 반복.** `EndingDirector` → `EndingForest.UpdateRoad` → `RefreshWaterMaps` 순서로 부른다. 만들어 둔 줄 범위가 그대로면 건너뛰므로 매 프레임은 아니고, 차가 한 줄 나아갈 때마다 실행된다.
- 할당은 줄이 바뀔 때 텍스처를 올리는 지도마다 1건이다. 지금 스테이지 설정으로는 최대 2건이다(1·2스테이지는 `StageShoreMap` 1건, 3스테이지는 0건, 4스테이지는 `StageLavaGlow`·`StageLavaSeaMap` 2건).

### 우선순위

낮음. 고장은 아니고, 엔딩에서만 줄 단위로 생기는 작은 할당이다.

### 고치는 방법

`SetPixels32`는 `Color32[]` 전용이라 쓸 수 없다. 아래처럼 바꾼다.

```csharp
glowTexture.GetPixelData<byte>(0).CopyFrom(glowBytes);
seaTexture.GetPixelData<byte>(0).CopyFrom(seaBytes);
shoreTexture.GetPixelData<byte>(0).CopyFrom(shoreBytes);
```

- 바로 뒤의 `Apply(false, false)`는 그대로 둔다.
- `CopyFrom`은 배열 길이가 텍스처의 너비 × 높이와 정확히 같아야 한다. 현재 세 파일의 배열은 모두 이 크기로 만들어진다.
- R8 텍스처 3개 크기(37x53, 64x48, 101x77)에 무작위 값 50장씩 올려 비교했다. 바이트 차이 0, 할당 0건이었다. 위 세 파일에 직접 적용해 본 것은 아니다.

### 고친 뒤 확인할 것

1. 본편 4스테이지의 용암 빛 번짐·용암 바다 거품과 온도 무늬, 1·2스테이지의 물 깊이 색이 이전과 같은지 (`StageShoreMap` 텍스처는 물 깊이 색에만 쓰인다. 3스테이지 반딧불은 텍스처가 아니라 배열을 직접 읽어 영향이 없다)
2. 엔딩에서 길이 이어지는 동안 같은 연출이 끊기지 않는지
3. 5장의 방법으로 잰 할당이 0건인지

## 5. 할당 재는 방법

`GC.GetTotalMemory`나 스레드 할당 카운터는 이 에디터에서 작은 할당을 잡지 못했다. 횟수를 세는 `Recorder`를 쓰고, `new byte[16]` 대조군이 반복 횟수만큼 나오는지 함께 확인한다.

```csharp
var recorder = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
recorder.enabled = false;
recorder.FilterToCurrentThread();
recorder.enabled = true;

for (int i = 0; i < 100; i++)
{
    // 잴 코드
}

recorder.enabled = false;
int count = recorder.sampleBlockCount;
recorder.CollectFromAllThreads();
```
