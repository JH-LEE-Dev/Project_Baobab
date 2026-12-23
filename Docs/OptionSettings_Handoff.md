# 옵션 설정·키 변경: Application Layer 인계

작성일 2026-12-22 · 브랜치 SW-Branch · Unity 6000.4.10f1

옵션 화면 전수 조사에서 찾은 문제 중 Application Layer에서 고쳐야 하는 7건이다.

> **2026-12-22 7건 모두 고쳤다.** 아래 본문은 고치기 전 상태를 적은 기록이다. 제안과 다르게 고친 곳은 [처리 결과](#처리-결과)에 있다.
>
> **2026-12-23 재검사에서 찾은 3건(A8~A10)도 모두 고쳤다.** 내용은 [확인 요청](#확인-요청), 고친 방법은 맨 아래 [확인 요청 처리 결과](#확인-요청-처리-결과)에 있다.

경로는 `Assets/Scripts/Application Layer/` 아래다.

| 번호 | 플레이어에게 보이는 문제 | 확인 방법 |
|---|---|---|
| A1 | 패드 키를 바꿀 때 스틱을 기울이면 스틱 방향이 키로 지정된다 | 가상 패드로 재현, 해결 방법도 확인 |
| A2 | 볼륨만 적용했는데 화면 설정을 다시 건다 | 코드 |
| A3 | 해상도를 고르고 적용 없이 닫아도 화면 설정을 다시 건다 | 코드 |
| A4 | 언어를 바꾼 뒤 비정상 종료되면 적용하지 않은 값도 저장돼 있다 | 코드 |
| A5 | 적용하지 않은 키가 종료할 때 저장될 수 있다(매우 드묾) | 코드 |
| A6 | 주석과 가이드가 지금 동작과 다르다 | 문서 |
| A7 | 지정할 버튼을 조금 길게 누르면 입력 대기 창이 다시 열리거나 탭이 넘어갈 때가 있다 | 가상 패드로 재현, 해결 방법은 모의 시험으로 확인 |

## A1. 스틱 방향이 키로 지정됨

**위치**: `InputSystem/InputReader/InputReader.cs` `StartRebind`

`WithExpectedControlType("Button")`이 스틱을 막는다고 주석에 적혀 있지만, `leftStick/up` 같은 네 방향도 `Button` 종류라 통과한다. 스틱 전체와 x·y축만 막힌다.

지정된 뒤에는 겹침 표시도 나오지 않는다. 이동은 패드에서 바꿀 수 없는 동작이라 `TryFindConflict`가 비교에서 뺀다. 예를 들어 대시가 `leftStick/up`이 되면 위로 걸을 때마다 대시한다.

**확인한 결과** (같은 조건의 입력 대기에 가상 패드 입력)

| 입력 | 지금 | 아래 두 줄을 더했을 때 |
|---|---|---|
| 왼쪽 스틱 위 | `leftStick/up`으로 지정 | 지정 안 됨 |
| 오른쪽 스틱 왼쪽 | `rightStick/left`로 지정 | 지정 안 됨 |
| L3 | 지정 | 지정 |
| 십자키 위 | 지정 | 지정 |

```csharp
.WithControlsExcluding("<Gamepad>/leftStick")
.WithControlsExcluding("<Gamepad>/rightStick")
```

이미 스틱 방향으로 저장한 플레이어가 있을 수 있다. 키 배치 파일을 불러온 뒤, 패드에서 바꿀 수 있는 동작의 경로가 `<Gamepad>/leftStick/` 또는 `<Gamepad>/rightStick/`으로 시작하면 그 변경을 지워 기본값으로 되돌려야 한다. 겹침 정리(`ResolveLoadedBindingConflicts`)보다 먼저 해야 한다.

## A2. 볼륨만 적용했는데 화면 설정을 다시 검

**위치**: `SettingsSystem/SettingsManager.cs` `MarkDisplayDirty`, `CommitChanges`

`isDisplayDirty`는 화면 항목을 한 번이라도 건드리면 켜지고, 값이 원래대로 돌아와도 꺼지지 않는다.

다시 거는 순서:
1. 백그라운드 일시정지를 바꾼다.
2. 적용하지 않고 닫는다. 값은 되돌아가지만 `ApplyNonDisplaySettings`만 불려 표시가 남는다.
3. 다시 열어 볼륨을 바꾸고 적용한다. `CommitChanges`가 `ApplyDisplaySettings`를 불러 `Screen.SetResolution`이 실행된다.

창 모드를 바꿨다가 화살표로 되돌린 뒤 볼륨을 적용해도 같다. 빌드에서 깜빡임이나 창 이동이 보이는지는 확인하지 않았다.

**제안**: `CommitChanges`에서 표시 대신 마지막으로 건 값과 비교한다. `appliedWindowMode`와 `appliedResolution`은 이미 있으므로 백그라운드 일시정지의 적용값만 더하면 된다. 전체 화면끼리는 해상도 차이를 무시한다. 백그라운드 일시정지만 바뀌었다면 `Application.runInBackground`만 바꾸고 화면은 걸지 않는다.

## A3. 적용 없이 닫아도 화면 설정을 다시 검

**위치**: `UI_Option.cs` `RestoreSnapshot` → `SettingsManager.ApplySettings`

해상도와 창 모드는 적용을 눌러야 화면에 걸린다. 그래서 적용 없이 닫으면 화면은 그대로여야 하는데, 되돌리기가 `ApplySettings`를 불러 `Screen.SetResolution`이 실행된다.

UI에서 `ApplyNonDisplaySettings`로 바꾸면 되지만, 지금 바꾸면 A2의 표시가 더 자주 남는다. **A2를 고친 뒤 UI 쪽에 알려 주면 UI에서 바꾼다.**

## A4. 언어를 바꾸면 적용하지 않은 값도 함께 저장됨

**위치**: `SettingsSystem/SettingsManager.cs` `CycleLanguage`

언어는 바꾸는 즉시 `Save()`로 설정 전체를 쓴다. 이때 아직 적용하지 않은 해상도·볼륨도 파일에 들어간다. 정상으로 닫거나 끄면 되돌려 다시 저장하므로, 문제는 그사이에 강제 종료될 때만 남는다.

**제안**: 옵션 화면의 언어도 이제 적용으로 확정하므로, `CycleLanguage`는 글자만 바꾸고 저장하지 않는다. 바꾸기 전에 첫 실행 설정 팝업(`UI_InitialSetupPopup`)이 이 즉시 저장에 기대고 있는지 확인해야 한다.

## A5. 적용하지 않은 키가 종료할 때 저장될 수 있음

**위치**: `InputSystem/InputReader/InputReader.cs` `RetryPendingKeyBindingSave`

앞서 키 저장이 실패해 다시 저장하기로 표시된 상태에서만 생긴다. 이때 옵션을 다시 열어 키를 바꾸고 적용 없이 게임을 끄면, 종료 처리가 그 시점의 키를 저장한다.

**제안**: 저장에 실패했을 때 저장하려던 내용(JSON)을 보관하고, 다시 시도할 때 그 내용을 쓴다. `RecoverUnreadableKeyBindingFile`의 합치기와 함께 봐야 한다.

## A6. 주석과 가이드

옵션 화면은 컨트롤 탭을 포함한 네 탭 모두 `적용`에서 저장하고, 적용 없이 닫으면 키도 되돌린다.

- `InputReader.CommitEditSession` 주석: "저장하지 않고 닫기가 없다", "컨트롤 탭에 적용 버튼이 없다"고 적혀 있다.
- `InputSystem/KeyBindingSystem_UI가이드.md`: 지금 없는 `BeginEditSession`·`DiscardEditSession`을 부르라고 안내한다.
- `StartRebind` 주석: 스틱 방향까지 막힌다는 설명을 A1과 함께 고친다.

UI는 키를 되돌리려고 `InputReader`의 비공개 함수 `TryGetBindingTarget`과 `KeyBindingsChangedEvent` 필드를 리플렉션(이름으로 찾아 부르는 방식)으로 쓴다. 두 이름을 바꾸면 되돌리기가 꺼지고 키가 바꾸는 즉시 저장된다. 공개 함수로 열어 주면 UI에서 그 코드를 없앨 수 있다.

## A7. 지정한 버튼을 누르고 있는 것을 UI가 알 수 없음

**위치**: `InputSystem/InputReader/InputReader.cs` `StartRebind`

입력 대기 중 지정에 쓰인 입력은 Input System이 가로챈다(기본값). 그래서 버튼을 누르고 있어도 장치 상태에는 누름이 기록되지 않고, `isPressed`가 false로 나온다.

UI는 지정한 버튼을 뗄 때까지 대기 창을 남겨 뒤쪽 줄이 눌리지 않게 막는다. 누름이 기록되지 않으면 연출이 끝나는 0.3초 뒤에 창이 먼저 닫힌다. 그 뒤 버튼을 떼기 전에 스틱이 조금이라도 움직이면 그때 새로 누른 것으로 처리된다.

**확인한 결과** (대시를 지정하고 버튼을 누른 채 0.5~0.6초 뒤 스틱을 조금 움직임)

| 지정한 버튼 | 지금 | 가로채기를 껐을 때 |
|---|---|---|
| A | 대기 창이 다시 열림 | 정상 |
| LB | 이전 탭으로 넘어감 | 정상 |
| X, Y | 시험하지 않음 | 정상 |

0.03초만 짧게 눌러도 네 버튼 모두 정상으로 지정되고, 뒤쪽 초기화·적용은 눌리지 않았다.

```csharp
.WithMatchingEventsBeingSuppressed(false)
```

모의 시험은 이 줄 대신 시험 코드에서 가로챈 표시를 지워 같은 조건을 만든 것이다. 줄을 넣은 뒤 패드와 마우스로 다시 확인해야 한다. 대기 중에는 UI가 뒤쪽 이동·탭 전환·클릭을 막지만, 옵션 밖의 게임 동작이 같은 입력에 반응하지 않는지도 봐야 한다.

## 처리 결과

| 번호 | 고친 방법 | 제안과 다른 점 |
|---|---|---|
| A1 | 스틱 두 개를 지정 대상에서 뺐다. 이미 저장된 스틱 방향은 `RemoveStickDirectionOverrides`가 지운다 | 파일을 다시 읽어 합칠 때(`RecoverUnreadableKeyBindingFile`)도 지운다 |
| A2 | `ApplyChangedDisplaySettings`가 마지막으로 건 값과 달라진 것만 건다 | `isDisplayDirty`는 남겼다. 비교만 하면, 못 읽었던 설정 파일을 되찾은 뒤 볼륨만 적용해도 창 모드가 바뀐다 |
| A3 | `RestoreSnapshot`이 `ApplyNonDisplaySettings`만 부른다 | 부르는 곳이 없어진 `ApplySettings`는 지웠다 |
| A4 | `CycleLanguage`가 저장하지 않는다 | 첫 실행 팝업은 `SetLanguage`를 쓰므로 그쪽 저장은 그대로 둔다 |
| A5 | 저장하려던 키(JSON)를 보관했다가 종료 때 그 키를 쓴다 | 없음 |
| A6 | 주석과 가이드를 지금 동작에 맞췄다 | 가이드의 기본 키 표도 고쳤다 |
| A7 | `StartRebind`에 `.WithActionEventNotificationsBeingSuppressed()`를 넣었다 | 가로채기를 끄는 대신, 누른 상태는 남기고 다른 동작에 알리는 것만 막는다 |

B로 입력 대기를 취소할 때도 A7과 같은 문제가 있어 함께 고쳤다. 취소를 `WithCancelingThrough`에 맡기면 B를 누르고 있다는 기록이 남지 않아, 대기 창이 닫힌 뒤 스틱이 조금만 움직여도 B가 새로 눌린 것으로 잡힌다. 패드의 B는 이제 `UpdateRebindCancel`과 `OnUICancel`이 처리한다.

`TryGetBindingTarget`과 `KeyBindingsChangedEvent`는 이름을 그대로 두었고, UI의 리플렉션도 그대로다.

## 확인 요청

`0e0451b6c`를 재검사하면서 찾은 3건이다. A1~A7과 패드 B 취소는 재검사를 통과했다.

세 건 모두 재현해 확인했고 고쳤다. 아래 본문은 고치기 전 상태를 적은 기록이다. 위치는 모두 `InputSystem/InputReader/InputReader.cs`이다.

| 번호 | 내용 | 확인 방법 | UI 쪽 의견 | 판단 (고침 / 그대로 둠 / 보류) |
|---|---|---|---|---|
| A8 | ESC로 입력 대기를 취소하고 누른 채 다른 키를 누르면 옵션 창까지 닫힌다 | 가상 키보드로 재현 | 고치는 편이 좋다 | 고침 |
| A9 | 대기 중에 옵션 창이 밖에서 꺼지면 Input System의 처리 방식이 원래대로 돌아오지 않는다 | 가상 키보드로 재현 | 지금은 영향이 없어 급하지 않다 | 고침 |
| A10 | 키 파일을 못 읽은 실행에서 초기화한 뒤 적용 없이 닫아도 초기화한 것으로 남는다 | 코드 | 아주 드물다 | 고침 |

### A8. ESC로 취소한 뒤 옵션 창까지 닫힘

**물어볼 것**: ESC도 패드 B처럼 고쳐야 하는가, 아니면 이 정도는 그대로 두어도 되는가?

키보드 키 입력 대기에서 ESC를 누르고, 떼지 않은 채 A를 눌렀다.

| ESC를 누른 뒤 A를 누를 때까지 | 결과 |
|---|---|
| 0.1초, 0.2초 | 닫기 신호는 나가지만 옵션 창은 열려 있음 |
| 0.3초, 0.6초 | 옵션 창이 닫힘 |
| A 대신 ESC를 누른 상태가 한 번 더 전달됨 (0.6초) | 옵션 창이 닫힘 |
| 다른 키 없이 ESC만 누르다 뗌 | 정상 |

원인은 앞서 고친 패드 B와 같아 보인다. `WithCancelingThrough`로 취소하면 그 입력이 버려져 ESC를 누르고 있다는 기록이 남지 않는다. 그래서 다음 키보드 입력이 올 때 ESC가 새로 눌린 것으로 잡힌다.

실제 키보드에서 ESC만 길게 눌러도 닫히는지는 확인하지 않았다. 닫힌다면 훨씬 자주 겪는 문제가 되므로, 이것부터 확인하면 판단하기 쉽다.

고친다면 `OnESCButtonPressed`에서 `IsRebinding`일 때 `CancelRebind()`를 부르고 끝내는 방법이 있다(`OnUICancel`과 같은 방식). 이때 주의할 점이 있다.
- `WithCancelingThrough`를 빼면 ESC가 키로 지정될 수 있으므로 지정 대상에서 빼야 한다.
- ESC만 빼면 `<Keyboard>/anyKey`(아무 키)가 대신 후보가 된다. 이것도 `Button` 종류이고 `<Keyboard>/*`에 들어가므로 함께 빼야 한다.
- 취소 판정은 ESC 잠금(`escLockOwners`)과 로딩 검사보다 먼저 해야 지금처럼 항상 취소된다.

이 방법은 코드로만 검토했고 시험하지 않았다.

### A9. 입력 처리 방식이 원래대로 돌아오지 않음

**물어볼 것**: 지금 게임에 영향이 없는데도 정리해 둘 것인가?

`CancelRebindSilently`는 `Cancel` 없이 `Dispose`만 부른다. Input System 1.19.0은 `Cancel`이나 완료 때만 입력 처리 방식을 원래대로 돌리고, `Dispose`에서는 돌리지 않는다. A7에서 넣은 `WithActionEventNotificationsBeingSuppressed()` 때문에 바뀐 방식이 그대로 남는다.

- 이 방식은 처리됨(`handled`)으로 표시한 입력에만 쓰인다. 게임 코드에서 표시하는 곳은 `TownGoldenRunner`뿐이라 지금 플레이에는 영향이 없다.
- 에디터에서는 플레이를 다시 켜도 남는다. 이 상태에서는 A8이 나타나지 않으므로, A8은 에디터를 다시 켠 뒤 시험해야 한다.

고친다면 완료 콜백을 부르지 않으면서 `Cancel`까지 거치게 하는 방법이 있다. `Cancel` 전에 `OnCancel(null)`로 콜백을 비우면 된다. 이 방법도 시험하지 않았다.

### A10. 적용하지 않은 초기화가 남음

**물어볼 것**: 이렇게 드문 경우까지 막을 것인가?

`ResetAllBindings`가 켠 `bResetAllBindingsThisSession`은 적용 없이 닫아 키가 되돌아가도 꺼지지 않는다. 문제가 되는 순서는 다음과 같다.
1. 게임을 켤 때 키 배치 파일을 읽지 못한다(다른 프로그램이 잡고 있는 경우 등).
2. 옵션에서 키를 초기화하고 적용 없이 닫는다.
3. 같은 실행에서 다른 키를 바꾸고 적용한다. 이때는 파일이 읽힌다.
4. `RecoverUnreadableKeyBindingFile`이 초기화한 것으로 보고 파일의 예전 키를 합치지 않는다. 예전에 바꿔 둔 키가 사라진다.

코드로만 확인했고 재현하지 않았다. 고친다면 되돌리는 쪽이 UI(`UI_Option.RevertKeyBindings`)라서, 초기화 표시를 끄는 공개 함수가 필요하다. 만들어 주면 UI에서 부른다.

## 확인 요청 처리 결과

| 번호 | 고친 방법 |
|---|---|
| A8 | `WithCancelingThrough`를 빼고, 키보드 지정 대상에서 ESC와 `anyKey`를 제외했다. 취소는 `OnESCButtonPressed`(로딩·ESC 잠금보다 먼저 판정)와 `UpdateRebindCancel`이 처리한다 |
| A9 | `CancelRebindSilently`가 콜백을 비운 뒤 `Cancel`까지 거친다(제안대로) |
| A10 | `DiscardUnappliedReset`을 만들고 `UI_Option.RevertKeyBindings`에서 부른다 |

제안과 다르게 고친 곳은 두 가지다.

- **A8**: `OnESCButtonPressed`만으로는 다른 키를 누르고 있을 때 ESC로 취소되지 않는다. 누르고 있는 키 때문에 그 입력이 지정 후보로 취급되어 액션 알림이 막히기 때문이다. 그래서 패드 B처럼 장치 상태도 직접 본다.
- **A10**: 초기화 표시를 무조건 끄지 않고 마지막으로 확정한 때의 값으로 돌린다. 초기화를 적용했지만 파일이 잠겨 저장이 보류된 상태에서 표시를 끄면, 나중에 예전 키가 되살아난다.

에디터 플레이에서 가상 키보드·패드로 고치기 전과 후를 비교했다(A8은 0.1·0.3·0.6초와 같은 ESC 상태가 한 번 더 전달되는 경우). 실제 키보드·패드와 빌드에서는 확인하지 않았다.

A9는 입력 대기 중에 플레이를 끝내도 생겼다. 고치기 전 코드로 그렇게 끝낸 에디터는 다시 켜야 방식이 원래대로 돌아온다.
