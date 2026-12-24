# 새 게임+ 작업 규칙 (본편 보호)

새 게임+를 만드는 동안 본편(일반 모드의 마을·숲·특성창)의 최적화와 동작이 그대로 남도록 지키는 규칙이다.
작업자는 이 규칙대로 작업하면 된다. 본편이 실제로 그대로인지 재는 점검은 점검 담당자가 따로 한다.

**한 줄 원칙: 일반 모드에서는 새 게임+ 코드가 한 줄도 실행되지 않고, 본편의 계산 결과·화면·프레임이 작업 전과 같아야 한다.**

이미 들어가 있는 코드 중에는 이 규칙보다 느슨한 것이 있다(예: `InDungeonObjectManager` 안의 새 게임+ 루틴과 수치 칸). 그것은 그대로 두고, 새로 하는 작업부터 이 규칙을 따른다. 기존 코드를 규칙에 맞추겠다고 옮기거나 정리하지 않는다.

용어
- **본편 파일**: 경로에 `NGPlus`나 `NewGamePlus`가 들어가지 않은 모든 스크립트·프리팹·씬·데이터·셰이더·재질
- **전용 파일**: 경로에 `NGPlus`나 `NewGamePlus`가 들어간 파일
- **모드 확인**: `NewGamePlusMode.IsActive`

---

## 1. 파일을 두는 곳

**1-1. 새로 만드는 파일은 전부 전용 파일로 만든다.** 경로(폴더나 파일 이름)에 `NGPlus`가 들어가야 한다.
체험판 빌드는 빌드가 끝난 뒤 경로에 `NGPlus`가 든 에셋이 들어갔는지 검사한다. 이름이 다르면 이 검사에 걸리지 않고 체험판에 딸려 들어간다.

| 종류 | 두는 곳(지금 쓰는 자리) |
|---|---|
| 스크립트 | 해당 기능 폴더 아래 `NGPlus/` 폴더, 또는 파일 이름 `NGPlus…` |
| 셰이더 | `Assets/Shaders/VFX/NGPlus….shader`, 공용 함수는 `Assets/Shaders/Include/NGPlusPixelFx.hlsl` |
| 재질 | `Assets/Graphics/VFX/Materials/NGPlus/` |
| 데이터 에셋 | `Assets/Scriptable Obj/NGPlus/`, 또는 본편 에셋 옆에 `…_NGPlus.asset`(특성 노드는 `AbilityNodeDatabase_NGPlus.json`) |
| 소리 | `Assets/Sounds/NGPlus/` |
| 고정 수치 | `NGPlusTuning`(상수 모음) |
| 연출용 그림·재질 묶음 | `NGPlusVfxSet` |

**1-2. 본편 파일의 이름을 바꾸거나 옮기지 않는다.** 새 게임+용으로 고쳐 쓰고 싶으면 복제해서 전용 파일로 만든다.

---

## 2. 본편 코드에 손댈 때

본편 스크립트는 되도록 건드리지 않는다. 건드려야 하면 아래 범위 안에서만 한다.

**2-1. 본편 파일에 넣는 것은 "모드 확인 한 줄 + 전용 클래스 호출"까지다.** 루틴 본문·수치·풀·상태는 전용 파일에 둔다.

```csharp
// 좋음
if (NewGamePlusMode.IsActive) NGPlusSomething.Play(center, tier);

// 나쁨: 본편 클래스 안에 새 게임+ 루틴 본문과 수치를 써 넣음
```

**2-2. 본편이 타는 경로와 새 게임+가 타는 경로를 가르는 방법은 셋뿐이다.**

| 방법 | 본보기 |
|---|---|
| 모드 확인 | `StartCoroutine(NewGamePlusMode.IsActive ? NGPlusMeteorShowerRoutine(tier) : MeteorShowerRoutine(tier));` |
| 새 게임+ 특성으로만 바뀌는 스탯 | `StatComponent.boomerangPlusCount`(기본 0). 쓰는 쪽에서 모드 확인도 같이 한다 |
| 데이터 에셋 교체 | `(NewGamePlusMode.IsActive && null != ngPlusTreeStatDataBase) ? ngPlusTreeStatDataBase : treeStatDataBase` |

**2-3. 본편의 기존 줄은 고치지 않는다.** 새 게임+ 몫은 본편 줄이 끝난 뒤에 따로 덧붙인다.

```csharp
// 나쁨: 본편 줄을 고침. 배율이 1이어도 계산 순서와 반올림 자리가 달라져 값의 마지막 자리가 바뀔 수 있다
float damage = attack * multiplier * ngPlusScale;

// 좋음: 본편 줄은 그대로, 새 게임+ 몫은 따로
float damage = attack * multiplier;
if (NewGamePlusMode.IsActive) damage *= ngPlusScale;
```

**2-4. 본편 함수를 새 게임+와 같이 쓰려고 고치지 않는다.** 아래는 전부 금지다.
- 매개변수·반환값을 바꾸거나 추가하기
- 공통 부분을 뽑아 새 함수로 묶기, 줄을 합치거나 쪼개기, 순서 바꾸기
- 접근 제한자만 바꾸는 것 이상으로 본문을 손보기

비슷한 루틴이 필요하면 본편 루틴은 그대로 두고 전용 루틴을 새로 쓴다.

**2-5. 본편 경로에 아래를 추가하지 않는다.**
- 난수 호출(`UnityEngine.Random`). 새 게임+ 코드도 본편과 같은 전역 난수 대신 자체 난수를 쓴다(`ShockWavePlusExplosionSystem`의 방식)
- 코루틴 시작, 신호(이벤트) 발행, 본편 신호의 발행 순서·횟수 변경
- `Update` · `LateUpdate` · `FixedUpdate`에서 매 프레임 하는 일(모드 확인 한 번 말고는 0)
- 할당(`new`, 문자열 조합, LINQ, 람다 캡처), `Find…`, `GetComponent…`

**2-6. 본편 컴포넌트에 `Update` · `LateUpdate` · `FixedUpdate` · `OnGUI`를 새로 만들지 않는다.**
매 프레임 돌아야 하는 것은 전용 컴포넌트로 만들고, 새 게임+일 때만 생성한다.

**2-7. 모드 값을 정하는 것은 메인 메뉴의 세 입구뿐이다.** `NewGamePlusMode.SetActive`를 다른 곳에서 부르지 않는다.
앱이 켜져 있는 동안 메인 메뉴로 돌아가 다른 모드로 다시 시작할 수 있으므로, 모드 값을 정적 변수나 씬을 넘어 살아남는 오브젝트에 저장해 두지 않는다. 쓸 때마다 읽는다.

**2-8. 새 게임+ 특성으로만 바뀌는 스탯은 지금 방식대로 만든다.**
`public 타입 이름 { get; private set; } = 기본값;` 꼴로, 프리팹에 저장되지 않게 하고, 기본값은 "아무 효과 없음"(0 · false · 배율 1)으로 둔다.

---

## 3. 데이터와 수치

**3-1. 본편 데이터 에셋의 값·항목·순서를 바꾸지 않는다.**
`SkillDataBase_Full` · `SkillDataBase_Demo`, `AbilityNodeDatabase_Full.json` · `AbilityNodeDatabase_Demo.json`, `Tree Stat Data Base`, `LogItemValueDataBase` 등의 에셋과, 프리팹에 직접 들어 있는 본편 값(나무 등급 확률, 드랍 수, 원목 내구도 등)이 모두 해당된다.
새 게임+ 값은 `…_NGPlus` 에셋이나 `NGPlusTuning`에 넣는다.

**3-2. 특성 편집 도구로 작업할 때는 대상을 새 게임+ 데이터로 맞춘 뒤 저장한다.** 본편·체험판 노드 데이터를 연 채로 저장하지 않는다.

**3-3. 실행 중에 본편 데이터 에셋을 고쳐 쓰지 않는다.** 에디터에서는 플레이가 끝나도 바뀐 값이 에셋에 남는다.
값을 바꿔 써야 하면 복사본을 만들어 쓴다(`new List<TreeGradeProb>(ngPlusTreeBalanceData.treeGradeProbs)`처럼).

**3-4. 본편 컴포넌트에 새 게임+ 수치 칸(`[SerializeField]` 숫자·불·열거형)을 새로 만들지 않는다.**
캐릭터·오브젝트·GameInstaller 프리팹에 저장되는 수치는 정식 스탯 기준값 대조에 잡힌다. 수치는 전용 데이터 에셋이나 `NGPlusTuning`에 둔다.

**3-5. 스탯 기준값은 건드리지 않는다.** `StatBaseline_Full.txt` · `StatBaseline_Demo.txt`를 고치지 않고, `Tools > 빌드 > 스탯 기준값 승인` 메뉴를 누르지 않는다. 승인은 점검 담당자가 한다.

**3-6. 시험하려고 바꾼 값을 커밋하지 않는다.** 기본 캐릭터의 스탯(스킬로만 얻는 능력은 0 · 꺼짐이어야 한다), 시작 돈, 디버그 스위치 등.

---

## 4. 프리팹·씬·에셋

**4-1. 본편 프리팹과 씬의 기존 값·기존 오브젝트를 바꾸지 않는다.** 위치, 정렬 순서, 재질, 스프라이트, 컴포넌트 설정, 자식 구성 전부 해당된다.

**4-2. 본편 프리팹과 씬에 오브젝트·컴포넌트·렌더러를 추가하지 않는다.** 꺼 둔 채로 넣는 것도 안 된다.
새 게임+ 오브젝트는 실행 중에 모드 확인 뒤 만든다. 마을은 화면에 그리는 물체 수가 판마다 거의 일정해서, 하나만 늘어도 본편 그리기 횟수가 달라진다.

**4-3. 본편 프리팹에서 새 게임+ 에셋을 가리켜야 하면 먼저 `NGPlusVfxSet` 같은 기존 묶음에 넣을 수 있는지 본다.**
참조 칸을 새로 만들 수밖에 없으면 다음을 모두 지킨다.
- 칸 이름을 `ngPlus…`로 시작한다
- 에셋 참조만 둔다(수치는 3-4에 따라 금지)
- 칸이 비어 있어도 오류 없이 돌게 한다(체험판 빌드에서는 비워진다)
- `DemoContentStripper`에 그 칸을 비우는 줄을 추가한다(기존 `ClearRef(_so, "ngPlus…")` 줄과 같은 꼴)

**4-4. 새 게임+ 효과음을 소리 데이터베이스에 추가하면 `DemoContentStripper`의 체험판에서 빼는 소리 목록에도 추가한다**(`_drop.Add(SoundID.LumiHit)` 줄과 같은 꼴).

**4-5. 프리팹·씬을 열었다가 저장만 해서 생긴 변경을 커밋하지 않는다.** 내가 의도한 줄만 남기고 나머지는 되돌린다.

**4-6. 본편 UI는 캔버스 설정을 바꾸지 않는다.** 픽셀 퍼펙트, 기준 해상도(폭 640), 캔버스 구성, 본편 HUD 프리팹의 배치.
새 게임+ UI는 전용 프리팹으로 만들고 새 게임+일 때만 띄운다.

---

## 5. 셰이더·재질·그리기

**5-1. 본편 셰이더와 재질을 고치지 않는다.** 속성·키워드·패스 추가도 안 된다. 필요하면 복제해 `NGPlus…` 이름으로 만든다.
특히 아래는 원본의 첫 패스 본문이 합친 셰이더에도 그대로 들어 있어, 한쪽만 바뀌면 그림이 어긋난다.
- 바닥·물 타일: 물 타일 셰이더(`WaterTilemapShader`)와 숲별 바닥 셰이더(`GroundForestBreathLit` · `GroundLavaGlowLit` · `GroundWindGustLit`) ↔ `TileRowStripMerged`
- 원목: `Custom-Sprite-Default_LogItem` · `OutlineRing_LogItem` ↔ `LogItemBodyRingMerged`

**5-2. 실행 중에 본편 재질의 값을 바꾸지 않는다**(`sharedMaterial.Set…`, 키워드 켜기). 에디터에서는 재질 파일 자체가 바뀐다.
새 게임+ 연출은 전용 재질을 쓴다.

**5-3. 전역 셰이더 값(`Shader.SetGlobal…`)과 본편 공용 시스템의 상태를 바꿨으면, 바꾼 곳에서 되돌린다.**
켜기·끄기를 쌍으로 만들고, 원정이 끝날 때는 조건 없이 끈다. 본보기: `NGPlusStarWave.End()`가 `StageForestBreath.EndOverride()`를 부르고, 던전 종료 정리에서 `NGPlusStarWave.End()`를 늘 부른다.

**5-4. 본편 물체의 정렬 레이어·정렬 순서·렌더러 켜짐 여부를 바꾸지 않는다.** 본편 타일맵의 렌더 모드(개별 모드)도 바꾸지 않는다.

---

## 6. 실행 중 상태

**6-1. 새 게임+ 오브젝트·풀·재질 사본은 모드 확인 뒤에서만 만든다.** 일반 모드에서는 만들어지지도, 미리 채워지지도 않아야 한다.
본보기: `if (NewGamePlusMode.IsActive && 0 < sporePotionTierThisRun) NGPlusSporeFieldSystem.Prepare(...)`

**6-2. 본편 풀의 크기·미리 채우는 개수·풀 검사 방식을 바꾸지 않는다.** 새 게임+에 더 필요하면 전용 풀을 만든다.

**6-3. 씬을 넘어 살아남는 전용 오브젝트(`DontDestroyOnLoad`)는 두 가지를 지킨다.**
- 할 일이 없을 때 `Update`가 바로 끝난다(목록이 비었으면 아무것도 하지 않음)
- 씬이 바뀔 때 남은 예약·연출·상태를 비운다(`ShockWavePlusExplosionSystem.OnActiveSceneChanged` 방식)

**6-4. 정적 변수에 남는 상태는 원정이 끝날 때 초기 값으로 돌린다.** 빌드에서는 앱을 끄기 전까지 정적 값이 그대로 남아, 새 게임+를 하다가 메인 메뉴로 나가 본편을 이어하면 그 값이 본편으로 넘어간다.

**6-5. 본편 신호(이벤트)는 새 게임+일 때만 구독하고, 구독한 곳에서 해제한다.**

**6-6. 전역 설정을 실행 중에 바꾸지 않는다.** `Time.timeScale`, `Application.targetFrameRate`, `QualitySettings`, 물리 설정 등.
예외: 도끼군무 몰아 베기의 순간 멈춤(`NGPlusAxeDanceSystem`)만 `Time.timeScale`을 한 번에 최대 0.1초 바꾼다. 본편 지진과 같은 안전장치를 쓴다(배율이 1일 때만 걸고, 일시정지에 양보하고, 실제 시간으로 풀고, 정리·파괴 때 되돌린다). 2026-12-24 승인.

---

## 7. 세이브와 열거형

**7-1. 저장되는 열거형은 끝에만 추가한다.** `SkillType`과 `SkillCommandType`은 번호를 적지 않은 열거형이고 세이브·에셋에는 숫자로 저장된다.
- 새 항목은 새 게임+ 구역의 맨 끝(`SkillType`은 `MAX` 바로 앞)에 넣는다
- 중간에 끼워 넣기, 순서 바꾸기, 기존 항목 지우기·이름 바꾸기 금지
- `ForestType` · `MapType` · 나무 종류 · 원목 상태 등 다른 저장되는 열거형도 같다

**7-2. 세이브 데이터는 칸을 추가만 한다.** 기존 칸의 이름·타입·뜻을 바꾸거나 지우지 않는다.
새 칸은 그 칸이 없는 옛 세이브(= 기본값)로 읽혔을 때 본편이 지금과 똑같이 돌아야 한다.

**7-3. `bNewGamePlus`를 직접 쓰지 않는다.** 저장할 때 `SaveManager`가 모드 값으로 덮어쓴다.

**7-4. 현지화 키는 추가만 한다.** 본편에서 쓰는 기존 키의 이름과 문구를 바꾸지 않는다.

---

## 8. 프로젝트 설정

아래는 본편 전체에 걸리므로 새 게임+ 작업으로는 바꾸지 않는다.
- `ProjectSettings/` 아래 전부(품질, 물리, 태그·레이어·정렬 레이어, 스크립트 실행 순서, 에디터 설정)
- 렌더 파이프라인 에셋과 렌더러 설정
- 입력 액션 에셋
- `Packages/manifest.json`
- 빌드 스크립트와 빌드 가드(`Assets/Scripts/Editor/Build/`). 단 4-3 · 4-4의 `DemoContentStripper` 줄 추가는 예외

---

## 9. 커밋

**9-1. 새 게임+ 작업과 본편 수정을 한 커밋에 섞지 않는다.**

**9-2. 제목 꼬리표는 지금처럼 `NGPlus`를 넣어 쓴다.** `[Feature/NGPlus]`, `[Tweak/NGPlus]`처럼.

**9-3. 본편 파일을 하나라도 건드렸으면 커밋 메시지에 적는다.** 파일 이름, 무엇을 넣었는지, 어느 규칙(2-2의 세 방법 중 무엇)으로 갈랐는지.

적는 꼴의 예:

```
[Feature/NGPlus] 충격파+ 소형 폭발 추가
본편 파일: AxeExtraAttackCreator.cs - 모드 확인 뒤 ShockWavePlusExplosionSystem 호출 한 곳 추가
          Character.prefab - ngPlusVfx 참조 칸 하나 추가(DemoContentStripper에 비우는 줄 추가)
```

**9-4. 임시 도구·시험용 씬·측정 파일을 커밋하지 않는다.**

---

## 10. 규칙을 지킬 수 없을 때

- 본편 줄을 고쳐야만 되는 경우, 본편 프리팹·셰이더·데이터를 바꿔야만 되는 경우에는 **작업을 멈추고 점검 담당자에게 먼저 알린다.** 직접 고치고 나중에 알리지 않는다.
- 작업 중 본편 버그를 발견해도 새 게임+ 커밋에서 같이 고치지 않는다. 알리고, 고치더라도 별도 커밋으로 한다.
- 이 문서에 없는 경우는 한 줄 원칙으로 판단한다. 일반 모드에서 무엇이든 달라질 수 있으면 하지 않는다.

---

참고: 지금 새 게임+가 본편과 닿아 있는 곳의 목록은 [MainGameBaseline/README.md](MainGameBaseline/README.md) 6번 절에 있다.
