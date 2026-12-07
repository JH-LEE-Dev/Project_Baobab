# 전리품 성장 UI 가이드 (다음 성장 시점 문구 / 단계별 아우라)

전리품(원목 보험 증서, 포자 포션, 별빛 나침반)의 성장 단계(씨앗 → 꽃 → 나무)를 UI에 보여 주는 작업의 구성과,
**Application Layer 담당에게 요청할 연결**을 정리한 문서입니다.

- UI(Presentation Layer) 쪽은 구현되어 있습니다. 3장의 R1~R7은 모두 **연결 완료**입니다(R4~R7은 2026-12-07).
- R4~R7이 연결되어 **"방금 성장" 증가량과 키 홀드 미리보기**가 실제 게임에서 나옵니다. 연결이 빠지면 기존 성장 줄(`N 에서 성장` / `최대 성장`)과 아우라 색만 나오며, 기존 동작은 깨지지 않습니다.

---

## 1. 무엇이 바뀌었나

| 화면 | 변경 |
|---|---|
| 전리품 기둥 상호작용 화면 (`HUD_LootReveal`) | 설명 아래 한 줄 추가: `🌸 N 에서 성장` / 3단계면 `[M 배지] 최대 성장`(문구 하늘색 `58D7F2`) |
| 마을 전리품 기둥 (`LootDisplayObject`) | 뒤 아우라 색을 **단계별**로(같은 단계면 전리품이 달라도 같은 색) |
| 전리품 기둥 상호작용 화면 (증가량 표시, v4) | 평소 줄 뒤에 키 안내(`[인벤토리 키] 미리보기`)가 붙고, 인벤토리 키를 **누르고 있는 동안** 다음 성장 증가량(최대 2줄)을 교차 페이드로 보여 줌. 성장 후 **첫 열람**에는 방금 성장 증가량을 한 번 보여 줌 |
| 텍스트 효과 | `<sprite>` 태그 사용 시 글자 색/Wave가 밀리지 않도록 `TMPInlineStyleAnimator` 보정 |

### 레이아웃 (`HUD_LootReveal`)

- 띠(`DimBG`/`DissolveBG`) 높이 120 → **132**(중심 0, 66 ~ -66).
- 이름/설명(`TextField`)은 기존 크기/줄바꿈 그대로이고 성장 줄은 별도 `GrowthMask`(RectMask2D) 안의 `TMP_Growth`입니다.
- 이름·설명(`TextField`)을 **위로 16**(`TextShiftUp`) 올립니다. 기둥과 `pillarStartY`/`pillarTargetY`는 원래 값입니다.
- 성장 줄과 증가량 묶음은 `GrowthMask`(360x34, 중심 y -47) 안에 있습니다. 평소/최대 줄 = `TMP_Growth`, 증가량 = `GrowthChange`(머리표 `TMP_GrowthHead` + 행 `TMP_GrowthRow0/1`). 증가량 2줄 기준선은 화면 y 223 / 237, 1줄은 230입니다.
- 머리표 칸은 미리보기 36px(꽃 + N), 방금 성장 20px(UP 배지)이며 행 글자는 그 오른쪽에서 시작합니다.
- 값 변경은 `LootGrowthUiBuilder`의 `BandHeight`/`TextShiftUp`/`Growth*` 상수를 고친 뒤 메뉴 `LumberBoy/UI/Build Loot Growth UI`(증가량만 다시 만들 때는 `LumberBoy/UI/Build Loot Growth Change Only`)를 실행합니다.
  `HUD_LootReveal`의 `growthChange*RowY`·`growthHeadWidth*` 직렬화 값도 같은 숫자로 맞춰집니다.

### 문구 서식

| 부분 | 서식 |
|---|---|
| 꽃 아이콘 | `<sprite="LootGrowthIcons" name="flower">` (TMP 스프라이트 에셋, 원본 `Icon_Flower.png`) |
| `N` | `<COLOR=54D86A>` (초록) |
| `성장` | `<COLOR=7EEDBE,EDD87E><Wave>` |
| `최대 성장` | `<COLOR=58D7F2>` (하늘색) |

현지화 키는 `LootTooltipUI.json`의 `growth_next`(`{0}` = 다음 단계 프레스티지 레벨), `growth_max`이며 18개 언어가 들어 있습니다.
(영어 등은 아이콘과 `{0}` 위치가 한국어와 다릅니다. 번역은 초안이므로 번역가 검수가 필요합니다.)

### 단계별 아우라 색 (시안 A)

| 단계 | 색 |
|---|---|
| 1 (씨앗) | `5BE070` 초록 |
| 2 (꽃) | `B79CEB` 연보라 |
| 3 (나무) | `FFC94A` 금 |

값은 `LootGrowthVisualData` 에셋(`Assets/Scriptable Obj/LootData/`)에서 바꿉니다.
흑요 부적(성장 없음)은 단계 0이라 기존 색을 유지합니다.

### 증가량 표시 (v4)

| 상태 | 언제 | 표시 |
|---|---|---|
| 평소 | 열자마자(이미 본 단계) | `N 에서 성장` + `[키] 미리보기`(다음 성장 증가량이 있을 때만) |
| 미리보기 | 평소 상태에서 인벤토리 키를 누르고 있는 동안 | 머리표(꽃 + 초록 N) + 다음 성장 증가량 1~2줄. 평소 줄과 교차 페이드(0.08 + 0.1초) |
| 방금 성장 | 성장 후 첫 열람(본 단계 < 현재 단계) | 머리표(UP 배지) + 방금 성장한 증가량 1~2줄. 첫 열람에는 미리보기가 나오지 않음 |
| 최대 | 3단계 | M 배지 + `최대 성장` 한 줄(키 안내 없음) |

- 증가량 데이터는 `LootGrowthVisualData`의 `growthChangeRows`(한 칸 전환 1→2, 2→3과 용암 1→3)에 있고, 1→3은 코드가 합쳐 계산합니다(`GetChangeRows`).
  용암(1→3)은 두 줄입니다: 문구 행 `범위 주변 → 화면 전체`(`growth_change_quake_range`) + 수치 행 `데미지 10% → 15%`(`growth_change_quake_damage`, 나무 최대 체력 비율, `InDungeonObjectManager` `quakeTier1/3MaxHpRatio` 임시값과 맞출 것).
  **기획 수치를 바꾸면 이 표와 `LootTooltipUI.json`의 `growth_change_*` 문구를 함께 고쳐야 합니다.** (표 생성 코드: `LootGrowthUiBuilder.BuildChangeRows`)
- 서식은 문구(JSON) 쪽 태그입니다. 수치 행 = 항목명 흰색 / 이전 값 회색 / `→` / 새 값 초록 `54D86A`, 문구 행 = `▲` + 초록 문구. `{0}` = 이전 값, `{1}` = 새 값.
- 키 안내는 `growth_preview_hint`(`{key:Inventory} 미리보기`)를 `TMPKeyIconFormatter`로 치환해 외곽선 키 아이콘(`KeyIcons_*`)을 씁니다. 장치 전환·리바인딩은 기존 `RefreshDescText` 경로로 다시 채웁니다.
- UP 배지 아이콘은 `LootGrowthIcons` TMP 스프라이트 에셋의 `up`입니다(원본 `Icon_GrowthUp.png`, 꽃과 함께 `LootGrowthIcons_Atlas.png`로 묶여 구워짐).
- 최대 성장 줄의 M 배지(금색)는 같은 에셋의 `master`입니다(원본 `Icon_GrowthMaster.png`, 아틀라스 세 번째 칸). `HUD_LootReveal.GrowthMaxHeadTag`가 문구 앞에 붙입니다.

---

## 2. 임시 스프라이트 → 정식 스프라이트 교체

단계별 스프라이트는 아직 없어서, `LootGrowthVisualData`의 9개 항목(전리품 3종 × 단계 3)이 **기존 스프라이트를 복사한 임시값**이며
`isPlaceholder = true`로 표시되어 있습니다.

교체 방법
1. `LootGrowthVisualData.asset`을 연다.
2. `Tier Sprites`에서 해당 (전리품, 단계) 항목의 `Sprite`를 정식 아트로 바꾼다.
3. 그 항목의 `Is Placeholder`를 끈다.

코드 수정은 필요 없습니다. 마을 기둥과 전리품 화면이 같은 데이터를 읽습니다.

임시임을 아는 방법
- 인스펙터의 `Is Placeholder` 체크.
- 플레이 중 임시 스프라이트가 처음 쓰이면 콘솔에 한 번만 경고가 나옵니다:
  `[LootDisplayObject] 임시 스프라이트 사용 중: <전리품> 단계 <N> ...` (화면에는 아무것도 추가로 그리지 않습니다.)

---

## 3. Application Layer에 요청할 연결 (UI는 준비 완료)

UI 담당은 Application Layer를 수정하지 않으므로, 아래를 요청합니다. R1~R3은 **반영 완료**, R4~R7은 **연결 완료(2026-12-07)**입니다.

### R1. 다음 단계가 되는 프레스티지 레벨 조회 (반영 완료)

`InDungeonObjectManager`의 단계 기준 레벨은 비공개 직렬화 필드라 UI가 읽을 방법이 없습니다.
(`lostAndFoundBoxTier2PrestigeLevel`/`Tier3`, `sporePotionTier2`/`Tier3`, `starCompassTier2`/`Tier3`)

```csharp
// ILootDataProvider
/// <summary>다음 단계가 되는 프레스티지 레벨. 이미 최대 단계이거나 성장하지 않는 전리품이면 0.</summary>
int GetNextGrowthPrestigeLevel(LootType _lootType);

// InDungeonObjectManager (기존 GetLootGrowthTier 근처)
public int GetNextGrowthPrestigeLevel(LootType _lootType)
{
    int _tier = GetLootGrowthTier(_lootType);
    if (_tier <= 0 || 3 <= _tier) return 0;

    switch (_lootType)
    {
        case LootType.LostAndFoundBox: return 1 == _tier ? lostAndFoundBoxTier2PrestigeLevel : lostAndFoundBoxTier3PrestigeLevel;
        case LootType.SporePotion:     return 1 == _tier ? sporePotionTier2PrestigeLevel : sporePotionTier3PrestigeLevel;
        case LootType.StarCompass:     return 1 == _tier ? starCompassTier2PrestigeLevel : starCompassTier3PrestigeLevel;
        default: return 0;
    }
}
```

### R2. 전리품 화면에 성장 정보 원천 연결 (반영 완료)

`HUD`에 `ILootDataProvider`를 넘기는 곳(`GameplayUIManager`의 `hudUI.DependencyInjection(...)` 근처)에서 한 번만 호출합니다.

```csharp
screenModalUI.SetGrowthInfoSource(provider.GetLootGrowthTier, provider.GetNextGrowthPrestigeLevel);
```

- `screenModalUI`는 `UIView_ScreenModal`입니다. `Func<LootType,int>` 두 개를 받는 메서드를 UI 쪽에 미리 만들어 두었습니다.
- 이 호출이 없으면 성장 줄은 숨겨집니다.

### R3. 마을 기둥 생성 때 단계 전달 (반영 완료)

`LootPillarManager.SpawnAcquiredPillars`에서 `SetLootDisplay` 바로 뒤에 한 줄 추가합니다.

```csharp
pillar.SetLootDisplay(DisplayOrder[i]);
pillar.SetGrowthTier(_inDungeonObjectManager.GetLootGrowthTier(DisplayOrder[i]));   // 추가
```

- 단계 0(성장하지 않음/모름)이면 UI가 기존 종류별 아우라 색을 그대로 씁니다.

### R4. 전리품별 "본 단계" 저장 (연결 완료, 2026-12-07)

성장 후 첫 열람에 "방금 성장" 증가량을 한 번만 보여 주기 위해, 전리품마다 **마지막으로 열람한 단계**를 저장합니다.

- `SaveData.cs`: `LootGrowthSeenEntry { LootType lootType; int tier; }` 구조체와 `GameSaveData.lootGrowthSeenTiers` 목록(`Clear()`에서 null 보정/비움).
- `SaveManager`: 저장 시 `inDungeonObjectManager.LootGrowthSeenTiers`를 복사하고, 로드 시 `RestoreLootGrowthSeenTiers(_data.lootGrowthSeenTiers)`로 복원합니다. 세이브 버전은 그대로(필드 추가만).
- **필드가 없는 기존 세이브는 본 단계 = 현재 단계**로 읽힙니다(기록이 없으면 `GetSeenLootGrowthTier`가 첫 조회 때 현재 단계를 기록).
- 아직 얻지 않은 전리품(현재 단계 0)은 기록하지 않습니다.

### R5. `ILootDataProvider`에 본 단계 조회/기록 (연결 완료, 2026-12-07)

```csharp
// ILootDataProvider (구현: InDungeonObjectManager)
/// 마지막으로 열람한 성장 단계. 기록이 없으면 현재 단계를 기록하고 돌려준다(얻기 전이면 기록 없이 0).
int GetSeenLootGrowthTier(LootType _lootType);
/// 열람한 성장 단계를 기록한다(저장 대상).
void MarkLootGrowthTierSeen(LootType _lootType, int _tier);
```

- `InDungeonObjectManager.PrestigeLevelIncreased`는 단계가 바뀐 전리품에 본 단계 기록이 없으면 **바뀌기 전 단계를 먼저 기록**합니다(전리품 화면을 안 연 채 성장해도 다음 열람에 "방금 성장"이 나옵니다).

### R6. 전리품 화면에 본 단계 원천 연결 (연결 완료, 2026-12-07)

`GameplayUIManager.DataInjection`의 R2 블록 안에서 연결합니다.

```csharp
screenModalUI.SetGrowthSeenSource(lootDataProvider.GetSeenLootGrowthTier, lootDataProvider.MarkLootGrowthTierSeen);
```

- 이 호출이 없으면 "방금 성장"은 나오지 않습니다.

### R7. 인벤토리 키 홀드 상태 전달 (연결 완료, 2026-12-07)

- `InputReader.IsInventoryKeyHeld`: `actions.Normal.Inventory.IsPressed()` 기반의 원시 홀드 상태(잠금·입력 모드와 무관). `InputManager.IsInventoryKeyHeld`가 이를 감싸고, 델리게이트 연결용 메서드 `InputManager.GetInventoryKeyHeld()`가 있습니다.
- `GameplayUIManager`에서 메서드 그룹으로 연결합니다(람다 없음).

```csharp
if (null != viewCtx.inputManager) screenModalUI.SetGrowthPreviewSource(viewCtx.inputManager.GetInventoryKeyHeld);
```

- 기존 `INVENTORY_LOCK_OWNER_SCREENMODAL` 잠금은 그대로라 키를 눌러도 가방은 열리지 않습니다.
- 이 호출이 없으면 평소 줄의 키 안내와 미리보기는 나오지 않습니다.

---

## 4. 구성 파일 요약

| 파일 | 역할 |
|---|---|
| `Assets/Scripts/Presentation Layer/Environment/LootGrowthVisualData.cs` | 단계별 아우라 색 + (전리품, 단계)별 스프라이트(임시 표시 포함) + 증가량 표(`growthChangeRows`, `GetChangeRows`) |
| `Assets/Scripts/Presentation Layer/Environment/LootDisplayObject.cs` | `SetGrowthTier(int)`: 단계별 아우라 색/스프라이트 적용 |
| `Assets/Scripts/Presentation Layer/UISystem/UIView/HUD/HUD_LootReveal.cs` | 성장 줄·증가량 조립(`SetGrowthInfoSource`/`SetGrowthSeenSource`/`SetGrowthPreviewSource`), 교차 페이드, 단계별 스프라이트, 에디터 테스트 버튼 |
| `Assets/Scripts/Presentation Layer/UISystem/UIView/ScreenModal/UIView_ScreenModal.cs` | 위 세 원천 전달 |
| `Assets/Scripts/Presentation Layer/UISystem/TextMeshPro/TMPInlineStyleAnimator.cs` | `<sprite>` 태그 보정 |
| `Assets/Scripts/Presentation Layer/UISystem/TextMeshPro/Editor/TMPSpriteAssetBuilder.cs` | 꽃·UP 배지·M 배지 아이콘 TMP 스프라이트 에셋 생성(`LumberBoy/UI/Build LootGrowthIcons Sprite Asset`) |
| `Assets/Scripts/Presentation Layer/Environment/Editor/LootGrowthUiBuilder.cs` | 데이터 에셋/프리팹 구성(`LumberBoy/UI/Build Loot Growth UI`, 증가량만: `LumberBoy/UI/Build Loot Growth Change Only`) |
| `Assets/Resources/Localization/LootTooltipUI.json` | `growth_next`, `growth_max`, `growth_preview_hint`, `growth_change_*` 8종 |

스프라이트 에셋 사용법은 [TMPSpriteAsset_Guide.md](TMPSpriteAsset_Guide.md)를 참고하세요.

---

## 5. 에디터 테스트 (HUD_LootReveal 인스펙터)

실제 연결(R4~R7)과 별개로 에디터에서 확인할 수 있게 `HUD_LootReveal` 인스펙터(플레이 모드)에 테스트 버튼이 있습니다(`#if UNITY_EDITOR`).

- `▶ Test JustGrown`: `testLootType`, `testFromTier`, `testToTier`, `testNextLevel`로 "방금 성장" 줄을 바로 보여 줍니다.
- `▶ Toggle Preview Held`: 미리보기 원천을 테스트용 bool로 대체해 키 홀드를 흉내 냅니다.
- (이전 문서의 `LootGrowthDebugConnector`/F6 단계 순환 임시 연결기는 R1~R3 반영으로 제거되었습니다.)

---

## 6. 확인하지 못한 것

- 2026-12-07 검수: 본 단계 로직·세이브 JSON 왕복·필드 없는 예전 세이브 18항목 통과, Play 모드에서 실제 `InputManager.GetInventoryKeyHeld` 연결로 키보드 Tab·패드 LT 홀드 미리보기 전환과 잠금 중 가방 이벤트 0회 확인. 마을 기둥을 직접 열어 보는 전체 흐름은 아직 실행해 보지 않음.
  지금은 같은 프리팹을 별도 화면에 올려 문구/색/Wave/배치/18개 언어 폭을 확인했습니다.
- 마을 기둥의 아우라 색은 `useAuraOrbit` 경로의 `SetCenterGlowColor`를 쓰므로, 실제 렌더 색(HDR/블룸)은 마을에서 직접 보셔야 합니다.
- 번역(영어 외 17개 언어)은 초안입니다.
- **설명이 3줄인 12개 언어(독·불·포·서·러·폴·튀·중남미 서·이·우·체·인니)에서 증가량 2줄(미리보기·방금 성장)이 설명 마지막 줄에 닿습니다.**
  실측(1x 화면 y): 설명 마지막 줄 잉크 아래 끝 212~213, 증가량 첫 줄 잉크 위 끝 211~212 → 간격 -2~+1(기준 2 이상). 평소·최대·증가량 1줄은 간격 2 이상으로 통과합니다.
  레이아웃을 키우지 않고 두었습니다. 해결안: (1) `TextShiftUp` 16 → 20 (이름 위 여백 8 → 4, 설명 3줄 언어 간격 최소 2 확보, 한국어는 시안보다 4px 위로), (2) 3줄 설명 전리품만 증가량을 1줄로 합치는 문구 축약. 결정이 필요합니다.
