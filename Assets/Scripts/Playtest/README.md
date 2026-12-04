# 지인 플레이 테스트 기록

지인 플레이 테스트에서 밸런스 확인용 플레이 기록을 테스터 PC에 파일로 남깁니다. **정식 빌드에는 들어가지 않습니다.**

## 켜고 끄기

- `Tools > 빌드 > 플레이 테스트 기록 빌드에 포함` 메뉴가 `BAOBAB_PLAYTEST` 디파인을 넣고 뺍니다.
- 켜면 에디터 플레이도 기록합니다. 에디터 기록은 `Playtest_Editor` 폴더에 따로 쌓입니다.
- 켠 채로 스토어 출력 폴더(`<스토어>_<배포>`)에 배포 빌드를 하려 하면 빌드가 실패합니다. 플레이 테스트 빌드는 다른 폴더에 만드십시오.
- 업로드 전 검사(`UploadPreflightCheck`)와 `leak_scan.py`도 이 기록이 들어간 빌드를 잡아냅니다.
- **플레이 테스트 빌드를 만든 뒤에는 반드시 다시 끄십시오.**

## 테스터에게 받을 파일

탐색기 주소창에 아래 경로를 붙여 넣으면 폴더가 열립니다(스팀 빌드 기준).

```
%LOCALAPPDATA%\LumberBoy\Playtest
```

- `playtest_log.jsonl` — 사건 기록입니다. **필수**로 받습니다.
- `playtest_state.json` — 테스터 ID와 누적 시간입니다. 없어도 분석에는 지장이 없습니다.
- 마지막 상태를 확인하려면 한 단계 위 폴더의 세이브(`SaveData_Full.dat`, 데모 빌드는 `SaveData.dat`)도 받습니다.
- 버그나 크래시가 있었다면 `%USERPROFILE%\AppData\LocalLow\HiddenStageGames\LumberBoy\Player.log`도 받습니다. 이 파일은 게임을 다시 켜면 새로 써지므로 다시 켜기 전에 받아야 합니다.

## 기록 형식

한 줄에 JSON 하나씩 들어 있습니다. 모든 줄에 다음 공통 필드가 붙습니다.

| 필드 | 뜻 |
|---|---|
| `t` | 테스터 PC 시각 |
| `ses` | 실행 번호(몇 번째로 켰는지) |
| `act` | 이 세이브 기준 누적 **플레이 시간**(초). 마을·던전에서 마지막 입력 후 60초 안쪽인 시간입니다. 구름 전환이나 튜토리얼 인트로 같은 연출 중에는 입력이 없어도 포함합니다. |
| `idle` | 이 세이브 기준 누적 **무입력 대기**(초). 마을·던전에서 60초 넘게 입력이 없던 시간입니다. |
| `out` | 누적 **바깥 시간**(초). 메인 메뉴, 엔딩, 로딩, ESC 일시정지·옵션, 창 포커스를 잃은 시간입니다. |
| `ev` | 사건 이름 |

`act`·`idle`·`out` 세 값은 새로하기를 하면 0으로 돌아갑니다(`new_game` 사건).

| 사건 | 주요 필드 |
|---|---|
| `session_start` / `session_end` | 테스터 `id`, 빌드 버전, 데모/정식, 스토어, 직전 실행이 비정상 종료였는지(`prevUnclean`), OS, GPU, 해상도 |
| `new_game` / `save_loaded` / `snapshot_after_load` | 불러온 직후의 특성 레벨, 프레스티지, 코인, 열린 숲 |
| `scene` | 씬 이동(`from` → `to`) |
| `town_arrive` / `town_leave` | 마을 체류 구간별 시간, 도착·출발 코인, 수입, 특성 구매 수와 지출, 제재소 투입 수, 출발 때 바로 살 수 있던 특성 수(`affordableTraits`), 돈만 모자란 특성 중 가장 싼 값 |
| `expedition_start` / `expedition_end` | 숲, 튜토리얼/다시 하기 여부, 구간별 시간, 조작 시작 시점, 스태미나가 바닥난 시점, 남은 스태미나 비율, 벌목 수, 보석 나무(황금·다이아·프리즘), 획득 원목(보관함 증가분), 보관함 용량, 대시·포자 대폭발·유성우·지진 횟수, 얻은 전리품 |
| `trait_buy` | 특성, 레벨, 비용, 남은 코인, 프레스티지 |
| `prestige_up` / `forest_unlock` | 프레스티지 단계, 새로 열린 숲 |
| `loot_get` | 전리품과 얻은 숲 |
| `tutorial` / `region_guide` | 단계별 시작·완료 |
| `idle_gap` | 30초 넘게 입력이 없던 구간의 원래 길이(`sec`), 그 위치, 시작·끝 시점에 제재소가 돌고 있었는지 |
| `pause` / `resume`, `focus_lost` / `focus_back` | 일시정지와 포커스 이탈, 그 길이 |
| `input_device` | 키보드·마우스와 패드 사이의 전환 |
| `ending_depart` | 엔딩으로 출발한 시점 |

**잠수 기준을 바꿔 다시 계산하기:** `idle_gap`의 `sec`은 입력이 없던 전체 길이입니다. 기준을 T초(30 이상)로 바꾸려면 구간마다 `max(0, sec - T)`를 대기로 보고, `act`에서 그 차이만큼 옮기면 됩니다.

**개인정보:** 이름, 계정, 경로, 기기 고유 ID는 남기지 않습니다. 테스터 구분은 처음 실행할 때 만든 무작위 `id`뿐입니다. 파일은 테스터 PC에만 쓰고 어디에도 보내지 않습니다.

## 걷어내기

1. 이 폴더(`Assets/Scripts/Playtest`)를 통째로 지웁니다.
2. 저장소에서 `PlaytestLog.`를 검색해 나오는 줄을 지웁니다. 모두 `// PLAYTEST` 표시가 붙은 한 줄짜리입니다.
   - `SaveManager.cs`: Initialize, Release, DeleteSaveData, ApplyLoadedData
   - `SkillManager.cs`: TryApplySkill
   - `InDungeonObjectManager.cs`: TriggerSporeBigExplosion
3. 디파인 목록에 `BAOBAB_PLAYTEST`가 남아 있으면 지웁니다.
4. `UploadPreflightCheck`의 `BAOBAB_PLAYTEST` 검사와 `leak_scan.py`의 `PlaytestRecorder`·`playtest_log` 항목은 지우지 않고 남겨 둬도 됩니다. 남겨 두면 다시 들어오는 것을 계속 막아 줍니다.
