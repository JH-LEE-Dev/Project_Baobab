# 키 설정(리바인딩) 시스템 - UI 작업 가이드

키 리바인딩의 실제 처리는 `InputManager` / `InputReader`가 담당합니다. UI는 `viewCtx.inputManager`를 통해서만 접근하면 되고, Input System(`InputAction` 등) 타입을 직접 다룰 필요는 없습니다.

- 실행부: [InputReader.cs](InputReader/InputReader.cs)
- 위임부(UI가 실제로 호출하는 곳): [InputManager.cs](InputManager/InputManager.cs)
- 타입 정의: [RebindTypes.cs](InputReader/RebindTypes.cs)

## 1. 동작 방식 요약

키를 바꾸면 메모리의 키가 바로 바뀌고, 파일에는 **`적용`을 눌러야** 기록됩니다. 적용하지 않고 창을 닫으면 원래 키로 되돌립니다.

```
창 열기        → 지금 키를 적어 둔다            (UI_Option.CaptureKeyBindings)
  ├─ 키 바꾸기/초기화 → 메모리에만 반영
  ├─ [적용]        → CommitEditSession()     // 겹친 키가 없으면 파일에 기록, true 반환. 적어 둔 키도 갱신
  └─ 적용 없이 닫기 → 적어 둔 키로 되돌린다     (UI_Option.RevertKeyBindings)
```

**중요**: `StartRebind`, `ResetBinding`, `ResetAllBindings`은 파일에 저장하지 않습니다. 오직 `CommitEditSession()`만 저장합니다. 적어 두기와 되돌리기는 `InputManager`에 API가 없고 `UI_Option`이 직접 합니다. 이때 `InputReader`의 비공개 함수 `TryGetBindingTarget`과 이벤트 `KeyBindingsChangedEvent`를 이름으로 찾아(리플렉션) 쓰므로, 두 이름을 바꾸려면 `UI_Option`도 함께 고쳐야 합니다.

## 2. API 레퍼런스 (`viewCtx.inputManager`)

| 메서드 | 반환값 | 설명 |
|---|---|---|
| `GetRebindableActions()` | `IReadOnlyList<ERebindableAction>` | 리바인딩 가능한 전체 액션 목록. 이 순서대로 리스트 UI를 그리면 됨 |
| `GetBindingDisplayString(action)` | `string` | 화면에 텍스트로 보여줄 표시 문자열 (예: `"W"`, `"Left Shift"`) |
| `GetBindingPath(action)` | `string` | 아이콘 매핑용 원본 컨트롤 경로 (예: `"<Keyboard>/w"`). 로케일에 흔들리지 않으므로 **아이콘 스프라이트는 이 값 기준으로 매핑**할 것 |
| `IsConflicting(action)` | `bool` | 이 액션이 다른 액션과 키가 겹치는 상태인지 (행 하이라이트용) |
| `HasAnyConflict()` | `bool` | 중복이 하나라도 남아 있는지 (남아 있으면 저장되지 않음) |
| `IsRebinding` | `bool` | 현재 키 입력을 기다리는 중인지 |
| `StartRebind(action, onFinished)` | - | 해당 액션의 키보드·마우스 입력 대기 시작. 패드는 `StartRebind(action, device, onFinished)` |
| `CancelRebind()` | - | 키 입력 대기 중단 (원래 키 유지) |
| `ResetBinding(action)` | - | 해당 액션만 기본 키로 되돌림 (메모리에만) |
| `ResetAllBindings()` | - | 전체를 기본 키로 되돌림 (메모리에만) |
| `CommitEditSession()` | `bool` | **적용 버튼.** 중복 있으면 저장 안 하고 `false` |

변경 알림 이벤트는 `InputManager`가 아니라 `inputReader`에 있습니다 (다른 입력 이벤트들과 동일한 접근 관례):

```csharp
viewCtx.inputManager.inputReader.KeyBindingsChangedEvent += RefreshList;
```

리바인딩 완료, 리셋, 적용 없이 닫을 때의 되돌리기에서 이 이벤트가 발생합니다. (입력 대기를 취소하면 키가 바뀌지 않으므로 발생하지 않습니다) **리스트 갱신은 각 API의 반환값이 아니라 이 이벤트 하나만 구독해서 처리**하면 됩니다.

### `ERebindResult` (StartRebind 콜백 결과)
```csharp
public enum ERebindResult { Success, Canceled, Duplicate, NotRebindable }
```
- `Duplicate`여도 키는 **그대로 적용됩니다**. 겹친 채로는 저장되지 않으므로(`CommitEditSession()`이 `false`) UI가 풀어 줘야 합니다. 옵션 창은 겹친 상대에게 원래 키를 넘겨 서로 맞바꿉니다(`UI_Option.SwapConflictingBinding`).
- `NotRebindable`은 그 장치에서 바꿀 수 없는 항목이라 입력 대기를 시작하지 않은 것입니다. (예: 패드의 이동)

## 3. 사용 예시

실제로 쓰는 코드는 [UI_Option.cs](../../Presentation%20Layer/UISystem/UIView/Option/UI_Option.cs)입니다. 새 화면을 만들 때는 아래 함수를 참고하세요.

| 하는 일 | 함수 |
|---|---|
| 창을 열 때 지금 키 적어 두기 | `CaptureKeyBindings` |
| 입력 대기 시작 | `OnRowRebindRequested`, `OnGamepadRowRebindRequested` |
| 입력 대기 끝 처리(맞바꾸기, 버튼 떼기 기다리기) | `OnRebindFinished` |
| 적용 | `OnApplyClicked` → `CommitKeyBindingsIfResolved` |
| 적용 없이 닫을 때 되돌리기 | `RevertKeyBindings` |

## 4. 리바인딩 가능한 액션 및 기본 키

`ERebindableAction`에 정의된 항목과 기본값입니다. 패드 기본 키는 [RebindTypes.cs](InputReader/RebindTypes.cs)의 `GamepadDefaultBindings` 표를 보세요. `ESC`, `Mouse`(마우스 이동)는 시스템 예약/포인터 입력이라 리바인딩 대상에서 제외되어 있습니다.

| ERebindableAction | 기본 키 | 비고 |
|---|---|---|
| `MoveUp` | W | 이동은 컴포지트라 4방향이 각각 독립된 항목 |
| `MoveDown` | S | |
| `MoveLeft` | A | |
| `MoveRight` | D | |
| `Inventory` | Tab | |
| `Interaction` | E | |
| `Attack` | 마우스 좌클릭 | 실제 액션은 `Click`. 유일하게 마우스 버튼으로도 재할당 가능한 항목 |
| `LogSwap` | Q | 원목 교체 |
| `Dash` | Space | |

`ERebindableAction`이라는 이름 자체는 코드 식별자일 뿐이므로, 화면에 보여줄 한글 라벨(예: `Interaction` → "상호작용")은 UI 쪽에서 별도 매핑 테이블이나 로컬라이징 키로 관리해야 합니다.

> `SwitchMode`/`AxeMode`/`RifleMode`/`Reload`/`AimCorrection`은 목록에 없습니다. 예전에는 `.inputactions` 에셋에 액션이 남아 있었지만 `InputReader`가 구독하지 않는 죽은 바인딩(예전 무기 전환 시스템의 잔재)이라 리바인딩 대상에서 제외했고, 지금은 에셋에서도 삭제되었습니다.

## 5. 주의사항

- **ESC로 리바인딩 취소**: 키 입력 대기 중 ESC를 누르면 로딩·ESC 잠금과 상관없이 항상 리바인딩이 취소됩니다 (그 키 자체를 새 바인딩으로 지정할 수 없음). 별도 취소 버튼을 만들고 싶다면 `CancelRebind()`를 호출하세요.
- **적용하지 않은 초기화**: `ResetAllBindings()`를 부른 뒤 적용하지 않고 키를 되돌릴 때는 `DiscardUnappliedReset()`도 함께 부르세요. (옵션 창은 `RevertKeyBindings`에서 부릅니다)
- **B로 패드 리바인딩 취소**: 패드에서는 B가 취소입니다. B와 Start(메뉴), 스틱 방향은 새 바인딩으로 지정할 수 없습니다. 스틱 누르기(L3·R3)는 지정할 수 있습니다.
- **지정한 버튼은 누른 상태로 남아 있음**: 입력 대기가 끝난 순간 유저는 아직 버튼을 누르고 있습니다. 장치의 `isPressed`로 뗐는지 확인한 뒤 대기 창을 닫으면, 뒤쪽 줄이 같은 입력에 눌리지 않습니다.
- **마우스 제외 (Attack 예외)**: `Attack`을 제외한 나머지 액션은 리바인딩 캡처 시 마우스 컨트롤을 무시하도록 되어 있어 실수로 마우스 이동/클릭이 키로 잡히지 않습니다. `Attack`만 예외적으로 마우스 버튼도 새 바인딩으로 허용됩니다 (기본값 자체가 좌클릭이므로).
- **아이콘 매핑은 `GetBindingPath` 기준으로**: `GetBindingDisplayString`은 사람이 읽기 위한 문자열이라 표시 형태가 바뀔 수 있습니다. 아이콘 스프라이트 딕셔너리의 키로는 `GetBindingPath`가 주는 원본 경로(`"<Keyboard>/w"` 등)를 쓰세요.
