using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

public class InputReader
{
    //이벤트
    public event Action<Vector2> MoveEvent;
    public event Action MoveTriggerEvent;
    public event Action<Vector2> MouseMoveEvent;

    /// <summary>
    /// 패드 조준 스틱의 원시 벡터입니다. (데드존 처리된 -1~1)
    /// 여기서는 화면·월드 좌표를 알지 못하므로 방향만 전달하고, 해석은 소비하는 쪽이 합니다.
    /// </summary>
    public event Action<Vector2> AimEvent;
    public event Action InventoryKeyEvent;

    public event Action MouseClickEvent;
    public event Action MouseReleaseEvent;
    public event Action ESCButtonPressedEvent;
    public event Action InteractionKeyPressedEvent;

    /// <summary>
    /// UI 모드라 InteractionKeyPressedEvent가 막혀 있는 동안, 키보드로 들어온 상호작용 키 입력만
    /// 예외로 통과시키는 전용 통로입니다. 텐트 UI처럼 "같은 키(E)로 열고 닫는" 화면이 자기 자신을
    /// 닫을 방법을 잃지 않게 하기 위한 것입니다.
    ///
    /// 패드는 일부러 제외합니다 - 상호작용(buttonSouth/A)이 특성 UI의 "노드 찍기" 버튼과 같은 물리
    /// 버튼이라, 여기서도 통과시키면 노드를 찍을 때마다 뒤에서 텐트도 같이 닫혀버립니다. 패드는
    /// B(UICancelEvent)나 Start(ESCButtonPressedEvent)로 닫아야 합니다.
    /// </summary>
    public event Action InteractionKeyPressedWhileUIModeEvent;
    public event Action InteractionKeyCanceledEvent;

    /// <summary>
    /// 원목 교체 키(기본 Q / 패드 Y)가 눌렸습니다. 실제로 교체가 가능한 상황인지, 인벤토리가
    /// 열려 있는지는 받는 쪽(GameplayUICoordinator)이 판단합니다.
    /// </summary>
    public event Action LogSwapKeyPressedEvent;

    /// <summary>
    /// 대시 키(기본 Space / 패드 X)가 눌렸습니다. 대시를 쓸 수 있는 상황인지(전리품 보유, 쿨타임,
    /// 캐릭터 상태)는 받는 쪽(Character)이 판단합니다.
    /// </summary>
    public event Action DashKeyPressedEvent;

    /// <summary>키 바인딩이 실제로 변경(리바인딩 완료/리셋)될 때 발생합니다. UI가 표시 문자열을 다시 조회하도록 알리는 용도입니다.</summary>
    public event Action KeyBindingsChangedEvent;

    /// <summary>유저가 조작에 쓰는 장치가 키보드/마우스 ↔ 게임패드로 바뀔 때 발생합니다.</summary>
    public event Action<EInputDeviceType> InputDeviceChangedEvent;

    /// <summary>표시할 패드 아이콘 세트가 바뀔 때 발생합니다. (패드 교체, 옵션에서 수동 지정 변경)</summary>
    public event Action<EGamepadIconSet> GamepadIconSetChangedEvent;

    /// <summary>패드가 물리적으로 연결/해제될 때 발생합니다. (true = 하나 이상 연결됨)</summary>
    public event Action<bool> GamepadConnectionChangedEvent;

    /// <summary>입력 모드(게임플레이 ↔ UI)가 바뀔 때 발생합니다.</summary>
    public event Action<EInputMode> InputModeChangedEvent;

    /// <summary>UI의 취소(패드 B/○)입니다. 키보드 ESC는 기존대로 ESCButtonPressedEvent로 옵니다.</summary>
    public event Action UICancelEvent;

    /// <summary>UI 탭 전환입니다. -1 = 왼쪽(LB/PageUp), +1 = 오른쪽(RB/PageDown).</summary>
    public event Action<int> UITabShiftEvent;

    /// <summary>
    /// UI용 마우스 휠의 원시 델타입니다. 스크롤한 양에 비례해 움직여야 하는 곳(목록 스크롤 등)에서 씁니다.
    /// 한 칸에 한 단계씩 이산적으로 반응해야 하는 곳에서는 UIScrollNotchEvent를 쓰세요.
    /// </summary>
    public event Action<Vector2> UIScrollEvent;

    /// <summary>
    /// 휠 입력이 "한 칸(디텐트)" 분량만큼 쌓일 때마다 방향(-1 = 아래, +1 = 위)만 통지합니다.
    /// 특성 창 줌처럼 한 칸에 한 단계씩 반응해야 하는 곳에서 씁니다.
    /// 왜 누적이 필요한지는 AccumulateUIScrollNotch의 주석을 보세요.
    /// </summary>
    public event Action<int> UIScrollNotchEvent;

    //내부 의존성
    private InputActionSystem actions;

    private InputDeviceTracker deviceTracker;

    private EInputMode currentInputMode = EInputMode.Gameplay;

    private static readonly ERebindableAction[] rebindableActions = (ERebindableAction[])Enum.GetValues(typeof(ERebindableAction));

    // ESC는 메뉴 토글용으로 예약되어 있어, 다른 액션에 재할당하지 못하게 막는다.
    private const string RESERVED_ESCAPE_PATH = "<Keyboard>/escape";

    // "아무 키"는 어떤 키를 눌러도 함께 눌린 것으로 잡히는 가상 컨트롤이다. ESC만 지정 대상에서 빼면 ESC를 눌렀을 때 이것이 대신 지정된다.
    private const string KEYBOARD_ANY_KEY_PATH = "<Keyboard>/anyKey";

    // 패드로 리바인딩을 취소하는 버튼. 게임플레이 키 배치와 무관한 UI 관례(뒤로가기 = B/○)이므로
    // 배치가 정해지기 전에도 고정해 둘 수 있다.
    private const string RESERVED_GAMEPAD_CANCEL_PATH = "<Gamepad>/buttonEast";

    // 패드 Start(메뉴) 버튼은 ESC 메뉴 열기에 고정돼 있다. 다른 행동을 여기에 지정하면 누를 때마다 그 행동과 ESC 메뉴가 함께 열린다.
    private const string RESERVED_GAMEPAD_MENU_PATH = "<Gamepad>/start";

    // 스틱은 이동·조준 전용이라 방향을 버튼처럼 지정할 수 없다. (StartRebind, RemoveStickDirectionOverrides)
    private const string GAMEPAD_LEFT_STICK_PATH = "<Gamepad>/leftStick";
    private const string GAMEPAD_RIGHT_STICK_PATH = "<Gamepad>/rightStick";

    private InputActionRebindingExtensions.RebindingOperation rebindOperation;

    private bool bPauseMove = false;

    private Vector2 keyboardMoveInput;

    // 패드 이동 입력의 축별 히스테리시스 상태(-1 / 0 / +1)와, 마지막으로 발행한 이동 벡터.
    //
    // 왜 필요한가: Move의 패드 바인딩은 leftStick의 up/down/left/right를 버튼으로 읽는 2DVector
    // 컴포짓인데, 이 버튼 판정에는 릴리즈 히스테리시스가 없다(press point 0.5 단순 비교). 그래서
    // 대각선으로 밀 때처럼 한 축이 임계값에 걸치면 아날로그 노이즈와 엄지 떨림만으로 그 축이 매 프레임
    // 켜졌다 꺼지고, 이동 방향이 대각선 ↔ 아래/옆 사이를 덜덜 떤다. 켤 때(0.5)보다 낮은 값(0.35)에서
    // 꺼주면 경계에 완충 구간이 생겨 멈춘다. axisDeadzone(0.125~0.925)을 되돌리면 원시 기울기로는
    // 약 0.405~0.525 구간이다.
    //
    // Unity에도 같은 개념의 InputSettings.buttonReleaseThreshold(기본 0.75 → 0.375)가 있지만
    // 컴포짓의 버튼 읽기에는 적용되지 않는다(InputActionState가 ButtonControl.isPressed를 그대로 쓴다).
    // 그래서 여기서 직접 건다.
    //
    // 조준·바라보는 방향도 결국 이 값을 따라가므로, 여기 한 곳만 안정화하면 이동과 방향이 어긋날 수 없다.
    private const float GamepadMoveAxisPressPoint = 0.5f;
    private const float GamepadMoveAxisReleasePoint = 0.35f;

    // 대각선 길이를 1로 맞추는 계수. Unity의 DpadControl.MakeDpadVector가 쓰는 값과 같아야
    // 기존 컴포짓이 내보내던 값과 완전히 동일해진다.
    private const float GamepadMoveDiagonalFactor = 0.707107f;

    private int gamepadMoveAxisX = 0;
    private int gamepadMoveAxisY = 0;
    private Vector2 lastGamepadMoveInput = Vector2.zero;

    // 휠 한 칸 분량이 쌓일 때마다 UIScrollNotchEvent를 한 번 발행하기 위한 누적값이다.
    //
    // 부호만 보고 이벤트당 한 단계씩 반응하면 안 되는 이유: 고해상도/프리스핀 휠과 터치패드는
    // 같은 물리 회전을 잘게 쪼갠 여러 개의 작은 이벤트로 보낸다. 크기를 버리고 부호만 쓰면
    // 일반 디텐트 휠보다 몇 배 빠르게 반응해서, "민감한 마우스에서 확 튄다"는 문제가 된다.
    // 크기를 누적해 한 칸 단위로 환산하면 장치 종류와 프레임레이트에 관계없이 실제 회전량에
    // 비례하게 된다. 일반 디텐트 휠은 한 칸이 정확히 1이므로 기존 동작과 완전히 같다.
    private float uiScrollAccumulator = 0f;

    // 마지막으로 휠 입력이 들어온 시각(unscaled). 한 칸에 못 미치는 미세 입력이 오래 남아 있다가
    // 한참 뒤에 갑자기 한 단계를 터뜨리는 일이 없도록, 일정 시간 멈추면 잔량을 버린다.
    private float uiScrollLastInputTime = float.NegativeInfinity;

    // 이 시간 이상 휠이 멈춰 있으면 누적 잔량을 폐기한다.
    private const float UI_SCROLL_IDLE_RESET_SECONDS = 0.25f;

    // 이벤트 하나에서 한 번에 발행할 수 있는 최대 칸 수. 큰 델타 하나가 화면을 통째로 넘겨버리는 것을 막는다.
    private const int UI_SCROLL_MAX_NOTCHES_PER_EVENT = 3;

    // 부동소수 오차 흡수용 여유분(한 칸 대비 비율). 1/6칸씩 보내는 고해상도 휠은 여섯 번 더해도
    // 0.99998이라 이 여유가 없으면 한 칸이 영원히 한 번씩 밀린다.
    private const float UI_SCROLL_NOTCH_EPSILON_RATIO = 0.001f;

    // ──────────────────────────────────────────────────────────────────────────────
    // [수명 규약] 아래 잠금 상태들은 전부 "앱이 켜져 있는 내내" 살아남는다.
    //
    // InputReader는 InputManager(BootStrap 컴포넌트)가 new로 한 번 만들어 들고 있고,
    // Release()는 InputManager.OnDestroy = 앱 종료 때만 불린다. 즉 escLockOwners /
    // inventoryLockOwners / pauseInteractCount / pauseUICancelCount / bPauseMove /
    // currentInputMode는 씬 전환은 물론 메인 메뉴 복귀로도 초기화되지 않는다.
    //
    // 그래서 잠금 하나가 짝을 놓치면 증상이 "이번 판에서 키가 안 먹는다"가 아니라
    // "게임을 껐다 켤 때까지 그 키가 죽는다"가 된다.
    //
    // 이걸 일괄로 되돌려주는 그물은 없고, 앞으로도 만들지 않는다. 블랭킷 해제는 아래
    // IsMovePaused 주석이 PauseMove에 대해 적어둔 것과 같은 문제를 일으킨다 - 실패를
    // 감추고, 아직 잠가야 하는 쪽까지 같이 풀어버린다.
    //
    // 대신 지키는 규약은 이것이다:
    //   잠금을 거는 쪽이 자기 OnDestroy에서도 반납할 것.
    //   (Hide/OnHide만으로는 부족하다. UIManager.ReleaseAllUIView()는 view.Release()만 부르고
    //    OnHide를 타지 않으므로, 뷰가 열린 채 파괴되면 OnHide 반납은 실행되지 않는다)
    //
    // 이미 이 규약을 따르고 있는 선례:
    //   UIView_ESC.ReleaseInputLock()      - OnDestroy에서, 이벤트를 비우기 전에
    //   UIView_Tent / UIView_Warning       - OnDestroy에서 ResumeSharedUICancelAfterPresentation()
    //   GameplayUICoordinator.Release()    - 인벤토리 소유자 3종을 명시적으로 반납
    //   HUD_PopupNav_Main.OnDestroy        - 해금 연출이 올린 pauseInteractCount 반납
    //   UI_Option.OnDestroy                - 진행 중이던 리바인딩을 CancelRebindSilently()로 정리
    // ──────────────────────────────────────────────────────────────────────────────

    // 단순 bool이 아닌 카운터인 이유: 던전 진입 연출(TownProductionManager.StartSkyProduction 등)과
    // 내비게이션 팝업 해금 연출(GameplayUICoordinator) 등 서로 다른 시스템이 겹치는 타이밍에 각자
    // Pause(true/false)를 걸 수 있는데, bool이면 한쪽이 먼저 false를 걸어 다른 쪽이 아직 막아야 하는
    // 구간에서 조기 해제되어 버린다.
    private int pauseInteractCount = 0;

    // ESC 잠금은 카운터가 아니라 "소유자 집합"이다.
    //
    // 카운터로 두면 안 되는 이유: 기존 호출부들은 의도적으로 짝이 맞지 않는다. 던전 진입 구간은
    // TownSystem.DungeonSelected와 GameplayUICoordinator.DungeonConfirmStarted가 같은 구간을 각각
    // 한 번씩(안전망 목적으로 중복) 걸고 해제는 한 번만 하며, Bootstrap.SetupMainMenuScene()은 다른
    // 시스템이 씬 전환 전에 걸어둔 잠금을 일괄로 푼다. 카운터라면 이 경우들이 전부 "안 풀린 잠금"으로
    // 남아 ESC가 영구히 죽는다.
    //
    // 반대로 단순 bool도 안 되는 이유: 서로 다른 시스템이 겹쳐 잠글 때 한쪽의 해제가 다른 쪽의
    // 잠금까지 같이 풀어버린다. 소유자별로 나눠 두면 각자 자기 것만 걸고 풀 수 있어 둘 다 해결된다.
    private readonly HashSet<string> escLockOwners = new HashSet<string>();

    /// <summary>PauseESCKey(bool)이 사용하는 기본 소유자 키입니다. (기존 호출부 호환용)</summary>
    public const string ESC_LOCK_OWNER_LEGACY = "Legacy";

    /// <summary>ESC 메뉴 자신의 등장/퇴장 연출이 거는 잠금의 소유자 키입니다.</summary>
    public const string ESC_LOCK_OWNER_ESCUI = "ESCUIProduction";

    // UI 취소(패드 B/○) 잠금. ESC 잠금과 달리 거는 쪽이 UIView_ESC 하나뿐이고 소유권 추적으로
    // 걸기/풀기가 정확히 1:1로 보장되므로 카운터로 충분하다.
    private int pauseUICancelCount = 0;

    // 인벤토리 키 잠금. 던전 진입 연출(마을에서 던전을 확정한 시점부터 입장 연출이 끝날 때까지)과
    // TentUI(특성 창)가 열려 있는 구간이 서로 겹쳐 잠글 수 있어 ESC와 같은 소유자별 잠금을 쓴다 -
    // 단순 bool이면 한쪽의 해제가 아직 막아야 하는 다른 쪽의 잠금까지 같이 풀어버린다.
    private readonly HashSet<string> inventoryLockOwners = new HashSet<string>();

    /// <summary>PauseInventoryKey(bool)이 사용하는 기본 소유자 키입니다. (던전 진입 연출 등 기존 호출부)</summary>
    public const string INVENTORY_LOCK_OWNER_LEGACY = "Legacy";

    /// <summary>TentUI(특성 창)가 열려 있는 동안 거는 잠금의 소유자 키입니다.</summary>
    public const string INVENTORY_LOCK_OWNER_TENTUI = "TentUI";

    /// <summary>
    /// WarningUI(확인 팝업)가 떠 있는 동안 거는 잠금의 소유자 키입니다.
    /// WarningUI는 ESC/내비게이션과 달리 입력 모드를 UI로 바꾸지 않으므로 별도 잠금이 필요합니다.
    /// </summary>
    public const string INVENTORY_LOCK_OWNER_WARNINGUI = "WarningUI";

    /// <summary>
    /// LootPillar 상호작용 UI(UIView_ScreenModal)가 떠 있는 동안 거는 잠금의 소유자 키입니다.
    /// ScreenModal도 스스로 입력 모드를 UI로 바꾸지만, 그 잠금은 다른 시스템이 먼저 걸어둔 UI 모드를
    /// 되돌릴 때 함께 풀릴 수 있으므로 인벤토리는 소유자별 잠금으로 따로 못 박습니다.
    /// </summary>
    public const string INVENTORY_LOCK_OWNER_SCREENMODAL = "ScreenModal";

    public void Initialize(InputDeviceSettings _deviceSettings)
    {
        if (null == deviceTracker)
        {
            deviceTracker = new InputDeviceTracker();

            deviceTracker.DeviceChangedEvent += OnInputDeviceChanged;
            deviceTracker.IconSetChangedEvent += OnGamepadIconSetChanged;
            deviceTracker.GamepadConnectionChangedEvent += OnGamepadConnectionChanged;
        }

        deviceTracker.Initialize(_deviceSettings);

        if (actions == null)
        {
            actions = new InputActionSystem();

            LoadKeyBindings();

            actions.Normal.ESC.performed += OnESCButtonPressed;

            // Move 액션 바인딩 추가
            actions.Normal.Move.performed += OnMove;
            actions.Normal.Move.canceled += OnMove;
            actions.Normal.Mouse.performed += OnMouseMove;
            actions.Normal.Click.performed += OnMouseClick;
            actions.Normal.Click.canceled += OnMouseReleased;
            actions.Normal.Inventory.performed += OnInventoryKeyPressed;
            actions.Normal.Interaction.performed += InteractionKeyPressed;
            actions.Normal.Interaction.canceled += InteractionKeyCanceled;
            actions.Normal.LogSwap.performed += LogSwapKeyPressed;
            actions.Normal.Dash.performed += DashKeyPressed;

            actions.Normal.Aim.performed += OnAim;
            actions.Normal.Aim.canceled += OnAim;

            actions.UI.Cancel.performed += OnUICancel;
            actions.UI.TabLeft.performed += OnUITabLeft;
            actions.UI.TabRight.performed += OnUITabRight;
            actions.UI.ScrollWheel.performed += OnUIScrollWheel;
        }

        actions.Normal.Enable();

        // UI 맵은 항상 켜 둔다. 모드에 따라 껐다 켜는 것이 아니라, 게임플레이 쪽 전달만 막는 방식이다.
        // (탭 전환·취소는 UI가 떠 있을 때만 의미가 있으니 구독자 쪽에서 판단한다)
        actions.UI.Enable();
    }

    public void Release()
    {
        // 리바인딩이 걸린 채 종료되는 상황에서 콜백을 태우지 않고 조용히 정리한다.
        // (Dispose만으로는 StartRebind가 꺼둔 액션이 꺼진 채로 남으므로 아래 헬퍼를 쓴다)
        CancelRebindSilently();

        // Release가 두 번 불릴 수 있어(InputManager.Release + OnDestroy) 구독 해제는 멱등해야 한다.
        deviceTracker?.Release();

        actions.Normal.Disable();

        actions.Normal.ESC.performed -= OnESCButtonPressed;

        // Move 액션 바인딩 해제
        actions.Normal.Move.performed -= OnMove;
        actions.Normal.Move.canceled -= OnMove;
        actions.Normal.Mouse.performed -= OnMouseMove;
        actions.Normal.Click.performed -= OnMouseClick;
        actions.Normal.Click.canceled -= OnMouseReleased;
        actions.Normal.Inventory.performed -= OnInventoryKeyPressed;
        actions.Normal.Interaction.performed -= InteractionKeyPressed;
        actions.Normal.Interaction.canceled -= InteractionKeyCanceled;
        actions.Normal.LogSwap.performed -= LogSwapKeyPressed;
        actions.Normal.Dash.performed -= DashKeyPressed;

        actions.Normal.Aim.performed -= OnAim;
        actions.Normal.Aim.canceled -= OnAim;

        actions.UI.Cancel.performed -= OnUICancel;
        actions.UI.TabLeft.performed -= OnUITabLeft;
        actions.UI.TabRight.performed -= OnUITabRight;
        actions.UI.ScrollWheel.performed -= OnUIScrollWheel;

        ResetUIScrollAccumulation();

        actions.UI.Disable();
    }

    /// <summary>
    /// InputManager가 매 프레임 호출합니다. 이벤트로 처리할 수 없는, 상태를 계속 지켜봐야 하는
    /// 것들만 여기서 돕니다. (장치 자동 전환 판정, 리바인딩 취소 감시)
    /// 일시정지 중에도 전부 동작해야 하므로 unscaled 델타를 넘겨야 합니다.
    /// </summary>
    public void Tick(float _unscaledDeltaTime)
    {
        deviceTracker?.Tick(_unscaledDeltaTime);
        UpdateGamepadMove();
        UpdateRebindCancel();
    }

    /// <summary>
    /// 리바인딩 대기를 ESC나 패드 B로 취소하는 경로입니다. 어느 장치의 키를 기다리든 둘 다 취소합니다.
    ///
    /// WithCancelingThrough에 맡기지 않고 직접 감시합니다. 그쪽으로 취소하면 Input System이 그 입력을 버려
    /// 버튼을 누르고 있다는 기록이 남지 않습니다. 그러면 대기 창이 닫힌 뒤 같은 장치의 다른 입력(다른 키, 스틱)이
    /// 들어올 때 ESC·B가 새로 눌린 것으로 잡혀 옵션 창까지 닫힙니다.
    ///
    /// 보통은 OnESCButtonPressed·OnUICancel이 먼저 취소합니다. 하지만 다른 키를 누르고 있으면 그 입력이 지정 후보로
    /// 취급되어 액션 알림이 막히므로, 장치 상태를 보는 이 감시가 함께 있어야 합니다.
    /// </summary>
    private void UpdateRebindCancel()
    {
        if (null == rebindOperation) return;

        Keyboard _keyboard = Keyboard.current;
        Gamepad _gamepad = Gamepad.current;

        if ((null != _keyboard && true == _keyboard.escapeKey.wasPressedThisFrame)
            || (null != _gamepad && true == _gamepad.buttonEast.wasPressedThisFrame))
        {
            CancelRebind();
        }
    }

    // 입력 장치 (키보드/마우스 ↔ 게임패드)

    /// <summary>지금 유저가 조작에 쓰고 있는 장치입니다. 물리적 연결 여부가 아니라 "마지막으로 실제 입력이 들어온 쪽"입니다.</summary>
    public EInputDeviceType CurrentDevice => null != deviceTracker ? deviceTracker.CurrentDevice : EInputDeviceType.KeyboardMouse;

    /// <summary>CurrentDevice == Gamepad 의 편의 표현입니다.</summary>
    public bool IsGamepadMode => null != deviceTracker && deviceTracker.IsGamepadMode;

    /// <summary>패드가 물리적으로 하나 이상 연결되어 있는지입니다. 실제 사용 여부와는 별개입니다.</summary>
    public bool IsGamepadConnected => null != deviceTracker && deviceTracker.IsGamepadConnected;

    /// <summary>화면에 그릴 패드 아이콘 세트입니다. 수동 지정이 켜져 있으면 그 값, 아니면 자동 판별 결과입니다.</summary>
    public EGamepadIconSet CurrentGamepadIconSet => null != deviceTracker ? deviceTracker.CurrentIconSet : EGamepadIconSet.Generic;

    /// <summary>수동 지정과 무관한 자동 판별 결과입니다. 옵션에서 "자동 (Xbox)"처럼 보여줄 때 씁니다.</summary>
    public EGamepadIconSet DetectedGamepadIconSet => null != deviceTracker ? deviceTracker.DetectedIconSet : EGamepadIconSet.Generic;

    /// <summary>
    /// 이번 프레임에 어느 장치에서든 "의도적인 조작"이 들어왔는지입니다. 유휴 타이머 해제처럼
    /// 무슨 키인지는 상관없고 입력이 있었다는 사실만 필요한 곳에서 씁니다.
    /// (마우스 이동과 휠 스크롤도 포함되므로 "아무 키나 누르세요"에는 쓰지 마세요)
    ///
    /// 주의: InputManager.Update에서 갱신되므로 스크립트 실행 순서에 따라 최대 1프레임 늦게
    /// 보일 수 있습니다. 위 용도에서는 문제가 되지 않지만, 프레임 정확도가 필요한 곳에는 쓰지 마세요.
    /// </summary>
    public bool AnyInputThisFrame => null != deviceTracker && deviceTracker.AnyInputThisFrame;

    /// <summary>
    /// 이번 프레임에 키나 버튼이 실제로 눌렸는지입니다. AnyInputThisFrame과 달리 마우스 이동,
    /// 휠 스크롤, 스틱 기울임은 포함하지 않으므로 "아무 키나 누르세요" 화면에는 이쪽을 씁니다.
    ///
    /// 주의: AnyInputThisFrame과 같은 갱신 시점을 쓰므로 최대 1프레임 늦게 보일 수 있습니다.
    /// </summary>
    public bool AnyButtonInputThisFrame => null != deviceTracker && deviceTracker.AnyButtonInputThisFrame;

    /// <summary>
    /// 이번 프레임에 키나 버튼이 눌려 있는지입니다. AnyButtonInputThisFrame이 눌린 순간만 잡는 것과
    /// 달리 누르고 있는 동안 계속 true이며, 마우스 이동·휠 스크롤·스틱 기울임은 포함하지 않습니다.
    /// (크레딧 배속처럼 "누르고 있는 동안"이 조건인 곳에 씁니다)
    /// </summary>
    public bool AnyButtonHeldThisFrame => null != deviceTracker && deviceTracker.AnyButtonHeldThisFrame;

    /// <summary>
    /// 패드 아이콘 표기를 수동으로 고정합니다. _bUseOverride가 false면 자동 판별로 되돌립니다.
    /// (Steam Input이나 서드파티 어댑터 때문에 자동 판별이 틀리는 경우가 반드시 생기므로 필요합니다)
    /// </summary>
    public void SetGamepadIconSetOverride(bool _bUseOverride, EGamepadIconSet _iconSet)
    {
        deviceTracker?.SetIconSetOverride(_bUseOverride, _iconSet);
    }

    /// <summary>
    /// 장치 표기를 즉시 강제 전환합니다. 연출/튜토리얼 같은 예외 상황용이며,
    /// 다음 실제 입력이 들어오면 다시 자동 판별로 돌아갑니다.
    /// </summary>
    public void ForceInputDevice(EInputDeviceType _device)
    {
        deviceTracker?.ForceDevice(_device);
    }

    // 입력 모드 (게임플레이 ↔ UI)

    /// <summary>지금 입력이 게임플레이로 가는지 UI로 가는지입니다.</summary>
    public EInputMode CurrentInputMode => currentInputMode;

    /// <summary>
    /// 현재 리바인딩된 상호작용 키(Interaction Action)가 이번 프레임에 눌렸는지 여부입니다.
    /// </summary>
    public bool WasInteractionPressedThisFrame => null != actions && true == actions.Normal.Interaction.WasPressedThisFrame();

    /// <summary>
    /// 입력 모드를 바꿉니다. 팝업·메뉴를 열 때 UI로, 닫을 때 Gameplay로 되돌리세요.
    ///
    /// UI로 바꾸는 순간 이동 입력을 0으로 흘려보냅니다. 그러지 않으면 키를 누른 채 창이 열렸을 때
    /// 캐릭터가 계속 걸어갑니다. (PauseMove와 같은 이유)
    /// </summary>
    public void SetInputMode(EInputMode _mode)
    {
        if (currentInputMode == _mode) return;

        currentInputMode = _mode;

        if (EInputMode.UI == _mode)
        {
            MoveEvent?.Invoke(Vector2.zero);
        }
        else if (false == bPauseMove)
        {
            MoveEvent?.Invoke(keyboardMoveInput);
        }

        // 모드가 바뀌는 경계에서 이전 구간의 휠 잔량이 넘어가지 않게 한다.
        ResetUIScrollAccumulation();

        InputModeChangedEvent?.Invoke(currentInputMode);
    }

    /// <summary>게임플레이 입력을 지금 전달해도 되는지입니다.</summary>
    private bool CanDispatchGameplay => EInputMode.Gameplay == currentInputMode;

    /// <summary>
    /// 지금 인벤토리 키가 눌리면 가방 여닫기로 전달되는지입니다(소유자 잠금 없음 + 게임플레이 입력 모드).
    /// 키 입력 없이 가방을 다시 여는 쪽(맵 이동 뒤 복원)이 키와 같은 조건으로 막히도록 쓴다.
    /// </summary>
    public bool CanDispatchInventoryKey => 0 == inventoryLockOwners.Count && CanDispatchGameplay;

    private void OnUICancel(InputAction.CallbackContext context)
    {
        if (false == context.performed) return;

        // 리바인딩 취소는 잠금보다 먼저 판정한다. 여기서 막히면 패드만 쓰는 유저가 키 입력 대기
        // 상태에서 빠져나올 수단을 잃는다.
        if (true == IsRebinding)
        {
            CancelRebind();
            return;
        }

        if (0 < pauseUICancelCount) return;

        if (null == UICancelEvent) return;

        Delegate[] _invocationList = UICancelEvent.GetInvocationList();
        for (int i = 0; i < _invocationList.Length; i++)
        {
            Action _handler = _invocationList[i] as Action;
            if (null == _handler) continue;

            if (_handler.Target is UnityEngine.Object _unityObj && null == _unityObj)
            {
                UICancelEvent -= _handler;
                continue;
            }

            try
            {
                _handler.Invoke();
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }
    }

    private void OnUITabLeft(InputAction.CallbackContext context)
    {
        UITabShiftEvent?.Invoke(-1);
    }

    private void OnUITabRight(InputAction.CallbackContext context)
    {
        UITabShiftEvent?.Invoke(1);
    }

    // UI 전용 패드 확인/취소 (A / B)

    /// <summary>
    /// UI가 "확인"으로 쓰는 패드 버튼입니다. (A/×, <c>buttonSouth</c>)
    ///
    /// 읽는 쪽은 아래 6개 프로퍼티를 쓰고, 이 게터는 그 구현을 한곳에 모아두기 위한 것입니다.
    ///
    /// 리바인딩 대기 중에는 일부러 null을 돌려줍니다. 그 구간의 A는 "새로 할당할 버튼"이고
    /// B는 "리바인딩 취소"(UpdateRebindCancel)라서, UI까지 같이 반응하면 키를 바꾸는
    /// 순간 뒤에 있는 화면이 함께 닫히거나 확인이 눌립니다.
    /// </summary>
    private ButtonControl GamepadUIConfirmButton => (true == IsRebinding) ? null : Gamepad.current?.buttonSouth;

    /// <summary>UI가 "취소"로 쓰는 패드 버튼입니다. (B/○, <c>buttonEast</c>) 자세한 설명은 GamepadUIConfirmButton 참고.</summary>
    private ButtonControl GamepadUICancelButton => (true == IsRebinding) ? null : Gamepad.current?.buttonEast;

    /// <summary>
    /// UI 확인(패드 A/×)이 이번 프레임에 눌렸는지입니다.
    ///
    /// 패드 전용 통로입니다. 키보드·마우스 입력은 전혀 섞이지 않고, 키 설정(리바인딩)으로 바뀌지도
    /// 않습니다 - "UI의 확인은 A, 취소는 B"는 콘솔 관례라서 유저가 바꿀 대상이 아닙니다.
    /// 키보드에서의 확인/취소는 각 화면이 기존대로 처리하세요. (Enter는 EventSystem의 UI.Submit,
    /// ESC는 ESCButtonPressedEvent)
    ///
    /// 매번 장치를 직접 읽으므로 스크립트 실행 순서와 무관하게 언제 읽어도 그 프레임의 값입니다.
    /// Update에서 폴링해서 쓰세요.
    /// <code>
    /// if (true == viewCtx.inputManager.WasGamepadUIConfirmPressedThisFrame) { Confirm(); }
    /// </code>
    ///
    /// 주의 1: 잠금(PauseUICancelKey / SetESCKeyLock)을 거치지 않는 원시 입력입니다. 연출 중
    /// 재입력을 막아야 하면 화면 쪽에서 자체 플래그로 걸러주세요.
    /// 주의 2: 취소는 UICancelEvent와 같은 물리 버튼(B)입니다. 한 화면에서 둘을 같이 쓰면 취소가
    /// 두 번 처리되므로 화면마다 한쪽만 고르세요.
    /// </summary>
    public bool WasGamepadUIConfirmPressedThisFrame => true == GamepadUIConfirmButton?.wasPressedThisFrame;

    /// <summary>UI 확인(패드 A/×)이 이번 프레임에 떼어졌는지입니다. 누르고 있는 동안 차오르는 게이지 등에 씁니다.</summary>
    public bool WasGamepadUIConfirmReleasedThisFrame => true == GamepadUIConfirmButton?.wasReleasedThisFrame;

    /// <summary>UI 확인(패드 A/×)을 지금 누르고 있는지입니다. (꾹 눌러 확인, 연속 증감 등)</summary>
    public bool IsGamepadUIConfirmHeld => true == GamepadUIConfirmButton?.isPressed;

    /// <summary>UI 취소(패드 B/○)가 이번 프레임에 눌렸는지입니다. 나머지 설명은 WasGamepadUIConfirmPressedThisFrame 참고.</summary>
    public bool WasGamepadUICancelPressedThisFrame => true == GamepadUICancelButton?.wasPressedThisFrame;

    /// <summary>UI 취소(패드 B/○)가 이번 프레임에 떼어졌는지입니다.</summary>
    public bool WasGamepadUICancelReleasedThisFrame => true == GamepadUICancelButton?.wasReleasedThisFrame;

    /// <summary>UI 취소(패드 B/○)를 지금 누르고 있는지입니다. (꾹 눌러 되돌리기 등)</summary>
    public bool IsGamepadUICancelHeld => true == GamepadUICancelButton?.isPressed;

    /// <summary>
    /// 인벤토리 키를 지금 누르고 있는지입니다. 잠금·입력 모드와 무관한 원시 눌림 상태입니다. (전리품 화면 미리보기용)
    /// 가방을 여는 이벤트는 기존처럼 잠금이 막습니다. 리바인딩·패드(LT 누름 기준값)는 액션이 그대로 처리합니다.
    /// </summary>
    public bool IsInventoryKeyHeld => null != actions && true == actions.Normal.Inventory.IsPressed();

    /// <summary>
    /// 휠 한 칸에 해당하는 원시 델타 크기입니다.
    ///
    /// Input System의 기본 설정(ScrollDeltaBehavior.UniformAcrossAllPlatforms)에서는 플랫폼과
    /// 무관하게 한 칸이 1로 정규화되어 들어옵니다. 프로젝트 설정을 KeepPlatformSpecificInputRange로
    /// 바꾸면 Windows만 120 단위가 되므로, 그때도 임계값이 어긋나지 않도록 여기서 함께 처리합니다.
    /// </summary>
    private static float UIScrollUnitsPerNotch
    {
        get
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_WSA
            if (InputSettings.ScrollDeltaBehavior.KeepPlatformSpecificInputRange
                == InputSystem.settings.scrollDeltaBehavior)
            {
                return 120f;
            }
#endif
            return 1f;
        }
    }

    private void OnUIScrollWheel(InputAction.CallbackContext context)
    {
        Vector2 _delta = context.ReadValue<Vector2>();

        // PassThrough 액션이라 휠이 멈추면서 값이 0으로 돌아오는 순간에도 콜백이 한 번 더 온다.
        if (true == Mathf.Approximately(0f, _delta.x) && true == Mathf.Approximately(0f, _delta.y)) return;

        UIScrollEvent?.Invoke(_delta);

        AccumulateUIScrollNotch(_delta.y);
    }

    /// <summary>
    /// 휠 델타를 누적해 한 칸이 찰 때마다 UIScrollNotchEvent를 발행합니다.
    ///
    /// 핵심은 "부호가 아니라 크기를 쓴다"는 것입니다. 이벤트가 올 때마다 한 단계씩 반응하면
    /// 회전량이 같아도 이벤트를 잘게 쪼개 보내는 장치(고해상도 휠, 프리스핀 휠, 터치패드)에서
    /// 몇 배로 빠르게 반응합니다. 누적해서 한 칸 단위로 끊으면 장치와 프레임레이트에 관계없이
    /// 물리 회전량에 비례하게 됩니다.
    /// </summary>
    private void AccumulateUIScrollNotch(float _scrollY)
    {
        if (true == Mathf.Approximately(0f, _scrollY)) return;

        // 일시정지(timeScale = 0) 중에도 UI는 동작해야 하므로 unscaled를 쓴다.
        float _now = Time.unscaledTime;

        // 한동안 멈춰 있었다면 그때 남은 잔량은 지금 입력과 무관하므로 버린다.
        if (UI_SCROLL_IDLE_RESET_SECONDS < _now - uiScrollLastInputTime)
            uiScrollAccumulator = 0f;

        uiScrollLastInputTime = _now;

        // 방향이 바뀌면 반대 방향 잔량을 즉시 버린다. 남겨두면 방향을 되돌릴 때 그 잔량을
        // 먼저 상쇄해야 해서 첫 한 칸이 씹히는 느낌이 난다.
        if (0f > uiScrollAccumulator * _scrollY)
            uiScrollAccumulator = 0f;

        uiScrollAccumulator += _scrollY;

        float _unitsPerNotch = UIScrollUnitsPerNotch;
        if (0f >= _unitsPerNotch) return;

        int _notchCount = Mathf.FloorToInt(
            (Mathf.Abs(uiScrollAccumulator) + _unitsPerNotch * UI_SCROLL_NOTCH_EPSILON_RATIO) / _unitsPerNotch);
        if (0 >= _notchCount) return;

        int _direction = 0f < uiScrollAccumulator ? 1 : -1;

        // 잔량은 0으로 밀지 말고 쓴 만큼만 뺀다. 0으로 밀면 빠르게 굴릴 때 한 칸에 못 미친
        // 나머지가 매번 사라져 실제 회전량보다 적게 반응한다.
        uiScrollAccumulator -= _direction * _notchCount * _unitsPerNotch;

        // 한 이벤트가 만들 수 있는 단계 수는 제한한다. 초과분은 잔량으로 남기지 않고 버린다
        // (남겨두면 다음 입력에서 몰아서 터진다).
        if (UI_SCROLL_MAX_NOTCHES_PER_EVENT < _notchCount)
            _notchCount = UI_SCROLL_MAX_NOTCHES_PER_EVENT;

        for (int i = 0; i < _notchCount; ++i)
            UIScrollNotchEvent?.Invoke(_direction);
    }

    /// <summary>
    /// 누적된 휠 잔량을 버립니다. 휠로 조작하는 화면을 열고 닫을 때처럼, 이전 구간에서 쌓인
    /// 입력이 넘어오면 안 되는 시점에 호출하세요.
    /// </summary>
    public void ResetUIScrollAccumulation()
    {
        uiScrollAccumulator = 0f;
        uiScrollLastInputTime = float.NegativeInfinity;
    }

    private void OnInputDeviceChanged(EInputDeviceType _device)
    {
        if (null == InputDeviceChangedEvent) return;

        Delegate[] _invocationList = InputDeviceChangedEvent.GetInvocationList();
        for (int i = 0; i < _invocationList.Length; i++)
        {
            Action<EInputDeviceType> _handler = _invocationList[i] as Action<EInputDeviceType>;
            if (null == _handler) continue;

            if (_handler.Target is UnityEngine.Object _unityObj && null == _unityObj)
            {
                InputDeviceChangedEvent -= _handler;
                continue;
            }

            try
            {
                _handler.Invoke(_device);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }
    }

    private void OnGamepadIconSetChanged(EGamepadIconSet _iconSet)
    {
        if (null == GamepadIconSetChangedEvent) return;

        Delegate[] _invocationList = GamepadIconSetChangedEvent.GetInvocationList();
        for (int i = 0; i < _invocationList.Length; i++)
        {
            Action<EGamepadIconSet> _handler = _invocationList[i] as Action<EGamepadIconSet>;
            if (null == _handler) continue;

            if (_handler.Target is UnityEngine.Object _unityObj && null == _unityObj)
            {
                GamepadIconSetChangedEvent -= _handler;
                continue;
            }

            try
            {
                _handler.Invoke(_iconSet);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }
    }

    private void OnGamepadConnectionChanged(bool _bConnected)
    {
        if (null == GamepadConnectionChangedEvent) return;

        Delegate[] _invocationList = GamepadConnectionChangedEvent.GetInvocationList();
        for (int i = 0; i < _invocationList.Length; i++)
        {
            Action<bool> _handler = _invocationList[i] as Action<bool>;
            if (null == _handler) continue;

            if (_handler.Target is UnityEngine.Object _unityObj && null == _unityObj)
            {
                GamepadConnectionChangedEvent -= _handler;
                continue;
            }

            try
            {
                _handler.Invoke(_bConnected);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }
    }

    /// <summary>
    /// 지금 이동 입력이 잠겨 있는지입니다.
    ///
    /// PauseMove는 소유자별 잠금이 아니라 단일 bool이라, 잠깐 겹쳐 잠그는 쪽(ESC 일시정지)이
    /// 해제할 때 false를 박아버리면 원래 잠그고 있던 쪽의 잠금까지 함께 풀린다.
    /// 겹쳐 잠그는 쪽은 이 값을 미리 읽어두었다가 그대로 되돌려야 한다.
    ///
    /// [규칙] 이동 잠금을 새로 거는 지점을 추가할 때는, 해제할 때 false를 박지 말고
    /// 잠그기 직전의 IsMovePaused를 저장했다가 그 값으로 되돌릴 것.
    /// (선례: GameplayUICoordinator.bMovePausedBeforeEsc, KnockBackState.bMovePausedBeforeKnockBack,
    ///  UIView_Tent.bMovePausedBeforeShow)
    ///
    /// ESC/인벤토리 잠금처럼 소유자 집합(escLockOwners)으로 바꾸지 않는 이유:
    /// PauseMove는 잠그는 쪽과 푸는 쪽이 씬·시스템 경계를 넘어 의도적으로 짝이 맞지 않는다.
    /// (TeleportManager가 잠그고 다음 씬의 InDungeonProductionManager.CameraDownIsEnd가 풀거나,
    ///  BootStrap.SetupMainMenuScene/MainMenuInstaller가 "누가 걸었든 전부" 푸는 식)
    /// 소유자별로 나누면 그 블랭킷 해제들의 의미가 바뀌고, 짝을 하나라도 놓치는 순간
    /// 실패 방향이 "조금 일찍 풀림"에서 "영영 안 풀림(조작 불가)"으로 나빠진다.
    /// 잠금 지점이 실제로 늘어나는 시점에 신규 호출부부터 소유자 키를 도입하는 편이 안전하다.
    /// </summary>
    public bool IsMovePaused => bPauseMove;

    public void PauseMove(bool _bPause)
    {
        bPauseMove = _bPause;

        if (_bPause == true)
        {
            MoveEvent?.Invoke(Vector2.zero);
        }
        else
        {
            MoveEvent?.Invoke(keyboardMoveInput);
        }
    }

    public void ClearPrevKeyboardInput()
    {
        keyboardMoveInput = Vector2.zero;
    }

    /// <summary>
    /// 패드 조준 스틱의 현재 값을 직접 읽습니다. (데드존 처리된 -1~1)
    ///
    /// AimEvent만으로는 "스틱을 기울인 채 가만히 있는" 상태를 알 수 없습니다. 값이 변할 때만
    /// performed가 오기 때문에, 스틱을 붙잡고 있어도 이벤트는 끊깁니다. 조준을 일정 시간 뒤에
    /// 놓아주려면 "지금 스틱이 기울어져 있는가"를 매 프레임 확인할 수 있어야 하므로 폴링 통로를 엽니다.
    ///
    /// 게임패드 전용 액션이라 키보드/마우스 조작에는 아무 영향이 없습니다.
    /// </summary>
    public Vector2 ReadAimStick()
    {
        if (null == actions || false == CanDispatchGameplay)
            return Vector2.zero;

        return actions.Normal.Aim.ReadValue<Vector2>();
    }

    /// <summary>
    /// 패드 왼쪽 스틱의 방향 벡터입니다. (stickDeadzone이 적용된 원본, 길이 0~1)
    ///
    /// 이동 판정에 쓰는 축 값(ResolveMoveAxis)과 달리 기울인 각도를 그대로 보존합니다.
    /// 이동은 8방향으로 끊어야 하지만 조준은 스틱이 가리키는 곳을 그대로 따라가야 하므로,
    /// 각도가 중요한 쪽에서 씁니다. 축별로 데드존을 먹이면 축 근처에서 각도가 찌그러집니다.
    ///
    /// 게임패드 전용이라 키보드/마우스 조작에는 아무 영향이 없습니다.
    /// </summary>
    public Vector2 ReadMoveStick()
    {
        if (false == CanDispatchGameplay)
            return Vector2.zero;

        Gamepad _gamepad = Gamepad.current;
        if (null == _gamepad)
            return Vector2.zero;

        return _gamepad.leftStick.ReadValue();
    }

    /// <summary>
    /// 패드 이동 입력을 매 프레임 다시 판정해서, 값이 바뀔 때만 이동 이벤트를 발행합니다.
    ///
    /// 액션 콜백(OnMove)이 아니라 폴링인 이유: 히스테리시스의 해제 임계값(0.35)이 컴포짓의 판정
    /// 임계값(0.5)보다 낮습니다. 컴포짓은 0.5를 지나는 순간 이미 "뗌"으로 이벤트를 한 번 보내고 그
    /// 뒤로는 조용하므로, 콜백만 봐서는 0.35를 지나는 시점을 알 수 없습니다.
    /// (자세한 이유는 GamepadMoveAxisPressPoint 주석 참고)
    /// </summary>
    private void UpdateGamepadMove()
    {
        bool _bBlocked = bPauseMove || false == CanDispatchGameplay;
        Gamepad _gamepad = Gamepad.current;

        Vector2 _move = Vector2.zero;

        if (null != _gamepad && false == _bBlocked)
        {
            // leftStick 통짜(stickDeadzone)가 아니라 x/y 축(axisDeadzone)을 읽는다. 컴포짓의
            // up/down/left/right가 보던 값과 같은 가공을 거쳐야 판정 기준이 어긋나지 않는다.
            gamepadMoveAxisX = ResolveMoveAxis(_gamepad.leftStick.x.ReadValue(), gamepadMoveAxisX);
            gamepadMoveAxisY = ResolveMoveAxis(_gamepad.leftStick.y.ReadValue(), gamepadMoveAxisY);

            _move = new Vector2(gamepadMoveAxisX, gamepadMoveAxisY);

            if (0 != gamepadMoveAxisX && 0 != gamepadMoveAxisY)
                _move *= GamepadMoveDiagonalFactor;
        }
        else
        {
            gamepadMoveAxisX = 0;
            gamepadMoveAxisY = 0;
        }

        if (_move == lastGamepadMoveInput)
            return;

        lastGamepadMoveInput = _move;

        if (Vector2.zero == _move)
        {
            // 스틱을 놓았다고 키보드로 누르고 있던 이동까지 지우면 안 된다.
            // (막혀 있는 동안에는 키보드 입력도 흘려보내지 않는다)
            MoveEvent?.Invoke(_bBlocked ? Vector2.zero : keyboardMoveInput);
            return;
        }

        MoveTriggerEvent?.Invoke();
        MoveEvent?.Invoke(_move);
    }

    /// <summary>
    /// 축 하나의 상태(-1 / 0 / +1)를 히스테리시스를 걸어 판정합니다.
    /// 꺼져 있던 축은 GamepadMoveAxisPressPoint를 넘어야 켜지고, 켜져 있던 축은 그보다 낮은
    /// GamepadMoveAxisReleasePoint 아래로 내려가야 꺼집니다.
    /// </summary>
    private int ResolveMoveAxis(float _value, int _currentState)
    {
        float _magnitude = Mathf.Abs(_value);
        int _sign = 0f <= _value ? 1 : -1;

        if (0 == _currentState)
            return GamepadMoveAxisPressPoint <= _magnitude ? _sign : 0;

        // 이미 켜져 있던 축은 더 낮은 값까지 버틴다. 반대쪽으로 넘어간 경우에는 부호만 따라간다.
        return GamepadMoveAxisReleasePoint <= _magnitude ? _sign : 0;
    }

    public void OnMove(InputAction.CallbackContext context)
    {
        // 캐시는 패드발 콜백에서도 갱신해야 한다. 이 값은 "액션이 마지막으로 내보낸 이동 입력"이고,
        // 스틱을 놓았을 때와 이동 잠금이 풀릴 때 되돌려 보내는 값이기 때문이다.
        // 여기서 건너뛰면, 키보드와 패드를 섞어 쓸 때 낡은 방향이 남아 캐릭터가 혼자 걸어간다.
        // (키를 뗀 이벤트가 패드 컨트롤로 전달되면 갱신을 놓치게 된다)
        keyboardMoveInput = context.ReadValue<Vector2>();

        // 패드 이동은 위의 폴링 경로가 히스테리시스를 걸어 처리한다. 여기서 또 발행하면 히스테리시스가
        // 없는 원래 값이 섞여 들어와, 경계에서 방향이 그대로 떨린다.
        if (null != context.control && context.control.device is Gamepad)
            return;

        if (bPauseMove || false == CanDispatchGameplay)
        {
            MoveEvent?.Invoke(Vector2.zero);
            return;
        }

        MoveTriggerEvent?.Invoke();
        MoveEvent?.Invoke(keyboardMoveInput);
    }

    private void OnESCButtonPressed(InputAction.CallbackContext context)
    {
        // 리바인딩 취소는 로딩·잠금보다 먼저 판정한다. 키 입력 대기에서는 언제나 빠져나올 수 있어야 한다. (OnUICancel과 같은 규칙)
        if (true == IsRebinding)
        {
            CancelRebind();
            return;
        }

        if (LoadingManager.Instance != null && LoadingManager.Instance.IsLoading)
            return;

        if (0 < escLockOwners.Count)
            return;

        ESCButtonPressedEvent?.Invoke();
    }

    private void OnAim(InputAction.CallbackContext context)
    {
        if (false == CanDispatchGameplay) return;

        AimEvent?.Invoke(context.ReadValue<Vector2>());
    }

    private void OnMouseMove(InputAction.CallbackContext context)
    {
        Vector2 move = context.ReadValue<Vector2>();

        MouseMoveEvent?.Invoke(move);
    }

    private void OnMouseClick(InputAction.CallbackContext context)
    {
        if (false == CanDispatchGameplay) return;

        MouseClickEvent?.Invoke();
    }

    private void OnMouseReleased(InputAction.CallbackContext context)
    {
        // 떼는 신호는 모드와 무관하게 항상 전달한다.
        // 공격을 누른 상태에서 팝업이 열리면 이 신호가 사라져 공격이 눌린 채로 남는다.
        MouseReleaseEvent?.Invoke();
    }

    private void ClearAllEvent()
    {
        MoveEvent = null;
    }

    private void OnInventoryKeyPressed(InputAction.CallbackContext context)
    {
        // 소유자별 잠금이 하나라도 있으면 막힌다.
        if (0 < inventoryLockOwners.Count)
            return;

        // 인벤토리 기본 키가 Tab이라, Alt+Tab으로 창을 전환할 때 들어오는 Tab에 가방이 여닫히지 않게 한다.
        // 인벤토리 키 자체를 Alt로 바꿔 둔 경우는 거르지 않는다(그 Alt 입력이 곧 인벤토리 키다).
        if (context.control is KeyControl _key && _key.device is Keyboard _keyboard && true == _keyboard.altKey.isPressed
            && Key.LeftAlt != _key.keyCode && Key.RightAlt != _key.keyCode)
            return;

        // UI 모드(ESC 일시정지 메뉴, 내비게이션 팝업, 결과창, 특성 창 등이 떠 있는 구간)에서는
        // 인벤토리 키를 게임플레이 쪽으로 흘리지 않는다. 다른 게임플레이 키(상호작용/포션/공격)는
        // 모두 CanDispatchGameplay로 걸러지는데 인벤토리만 빠져 있어서, 메뉴 위로 가방이 겹쳐
        // 열리고 그 상태로 조작까지 되는 버그가 있었다.
        if (false == CanDispatchGameplay)
            return;

        InventoryKeyEvent?.Invoke();
    }

    private void InteractionKeyPressed(InputAction.CallbackContext context)
    {
        if (0 >= pauseInteractCount)
        {
            if (true == CanDispatchGameplay)
            {
                InteractionKeyPressedEvent?.Invoke();
            }
            else if (context.control?.device is Keyboard)
            {
                InteractionKeyPressedWhileUIModeEvent?.Invoke();
            }
        }
    }

    private void InteractionKeyCanceled(InputAction.CallbackContext context)
    {
        // 떼는 신호는 언제나 전달한다. (OnMouseReleased 주석 참고)
        InteractionKeyCanceledEvent?.Invoke();
    }

    public void PauseMouse(bool _boolean)
    {
        if (_boolean == true)
        {
            actions.Normal.Mouse.performed -= OnMouseMove;
            actions.Normal.Click.performed -= OnMouseClick;
            actions.Normal.Click.canceled -= OnMouseReleased;
        }
        else
        {
            actions.Normal.Mouse.performed -= OnMouseMove;
            actions.Normal.Click.performed -= OnMouseClick;
            actions.Normal.Click.canceled -= OnMouseReleased;

            actions.Normal.Mouse.performed += OnMouseMove;
            actions.Normal.Click.performed += OnMouseClick;
            actions.Normal.Click.canceled += OnMouseReleased;
        }
    }

    public void PauseInteractKey(bool _boolean)
    {
        if (true == _boolean)
        {
            pauseInteractCount++;
        }
        else if (0 < pauseInteractCount)
        {
            pauseInteractCount--;
        }
    }

    /// <summary>
    /// 기본 소유자로 ESC 키를 잠그거나 풉니다. 기존 호출부(던전 진입/귀환 연출 등)의 동작을
    /// 그대로 유지하기 위해 하나의 공용 소유자를 씁니다 - 즉 여러 번 걸어도 한 번 풀면 풀립니다.
    /// 다른 시스템의 잠금과 섞이면 안 되는 곳은 SetESCKeyLock(소유자, ...)을 쓰세요.
    /// </summary>
    public void PauseESCKey(bool _boolean)
    {
        SetESCKeyLock(ESC_LOCK_OWNER_LEGACY, _boolean);
    }

    /// <summary>
    /// 지정한 소유자 이름으로 ESC 키를 잠그거나 풉니다. 같은 소유자가 여러 번 잠가도 한 번 풀면
    /// 풀리고(멱등), 다른 소유자의 잠금은 건드리지 않습니다.
    /// </summary>
    public void SetESCKeyLock(string _owner, bool _locked)
    {
        if (true == string.IsNullOrEmpty(_owner))
            return;

        if (true == _locked)
            escLockOwners.Add(_owner);
        else
            escLockOwners.Remove(_owner);
    }

    /// <summary>
    /// UI 취소(패드 B/○) 입력을 잠그거나 풉니다. ESC 메뉴 등장/퇴장 연출처럼 "연출 중 재입력"을
    /// 막아야 하는 구간에서 ESC 잠금과 함께 걸어야 합니다 - ESC만 막으면 패드 유저는 B로 그대로
    /// 뚫고 들어옵니다.
    ///
    /// 리바인딩 취소는 이 잠금과 무관하게 항상 동작합니다. (OnUICancel 참고)
    /// </summary>
    public void PauseUICancelKey(bool _boolean)
    {
        if (true == _boolean)
        {
            pauseUICancelCount++;
        }
        else if (0 < pauseUICancelCount)
        {
            pauseUICancelCount--;
        }
    }

    /// <summary>
    /// 기본 소유자로 인벤토리 키를 잠그거나 풉니다. 기존 호출부(던전 진입 연출 등)의 동작을 그대로
    /// 유지하기 위해 하나의 공용 소유자를 씁니다 - 즉 여러 번 걸어도 한 번 풀면 풀립니다.
    /// 다른 시스템의 잠금과 섞이면 안 되는 곳은 SetInventoryKeyLock(소유자, ...)을 쓰세요.
    /// </summary>
    public void PauseInventoryKey(bool _boolean)
    {
        SetInventoryKeyLock(INVENTORY_LOCK_OWNER_LEGACY, _boolean);
    }

    /// <summary>
    /// 지정한 소유자 이름으로 인벤토리 키를 잠그거나 풉니다. 같은 소유자가 여러 번 잠가도 한 번 풀면
    /// 풀리고(멱등), 다른 소유자의 잠금은 건드리지 않습니다.
    /// </summary>
    public void SetInventoryKeyLock(string _owner, bool _locked)
    {
        if (true == string.IsNullOrEmpty(_owner))
            return;

        if (true == _locked)
            inventoryLockOwners.Add(_owner);
        else
            inventoryLockOwners.Remove(_owner);
    }

    /// <summary>
    /// 원목 교체 키입니다. 게임플레이 입력이 살아 있는 구간에서만 전달합니다 - 인벤토리 팝업은
    /// 입력 모드를 UI로 바꾸지 않으므로(가방을 연 채로 계속 움직일 수 있다) 이 조건으로 막히지
    /// 않고, ESC 메뉴나 특성 창처럼 진짜 UI 모드인 구간에서만 걸러진다.
    /// </summary>
    public void LogSwapKeyPressed(InputAction.CallbackContext context)
    {
        if (false == CanDispatchGameplay) return;

        LogSwapKeyPressedEvent?.Invoke();
    }

    /// <summary>
    /// 대시 키입니다. 원목 교체 키와 같은 이유로 게임플레이 입력이 살아 있는 구간에서만 전달합니다
    /// (인벤토리 팝업은 UI 모드가 아니므로 가방을 연 채로도 대시할 수 있다).
    /// </summary>
    private void DashKeyPressed(InputAction.CallbackContext context)
    {
        if (false == CanDispatchGameplay) return;

        DashKeyPressedEvent?.Invoke();
    }

    // 키 리바인딩
    public bool IsRebinding => null != rebindOperation;

    public IReadOnlyList<ERebindableAction> GetRebindableActions()
    {
        return rebindableActions;
    }

    /// <summary>UI에 표시할 현재 바인딩 문자열입니다. (예: "W", "Left Shift")</summary>
    public string GetBindingDisplayString(ERebindableAction _action)
    {
        GetBindingTarget(_action, out InputAction _inputAction, out int _bindingIndex);
        return _inputAction.GetBindingDisplayString(_bindingIndex);
    }

    /// <summary>현재 바인딩된 컨트롤의 원본 경로입니다. (예: "&lt;Keyboard&gt;/w") 아이콘 스프라이트 매핑용으로, 표시 문자열과 달리 로케일에 흔들리지 않습니다.</summary>
    public string GetBindingPath(ERebindableAction _action)
    {
        GetBindingTarget(_action, out InputAction _inputAction, out int _bindingIndex);
        return _inputAction.bindings[_bindingIndex].effectivePath;
    }

    // 장치별 바인딩 조회
    //
    // 위의 인자 하나짜리 GetBindingDisplayString / GetBindingPath는 "항상 키보드/마우스 바인딩"을
    // 돌려줍니다. 키 설정 화면은 어떤 장치를 쓰고 있든 키보드 배치를 보여줘야 하므로 그대로 둡니다.
    // 화면에 띄우는 조작 안내(HUD 프롬프트 등)처럼 현재 장치를 따라가야 하는 곳만
    // 아래의 장치 인자 버전을 쓰세요.

    /// <summary>
    /// 지정한 장치에 해당하는 바인딩 경로입니다. 그 장치용 바인딩이 아직 없으면 null입니다.
    /// (패드 바인딩을 .inputactions에 추가하기 전에는 Gamepad로 조회하면 항상 null입니다)
    /// </summary>
    public string GetBindingPath(ERebindableAction _action, EInputDeviceType _device)
    {
        if (false == TryGetBindingTarget(_action, _device, out InputAction _inputAction, out int _bindingIndex)) return null;

        return _inputAction.bindings[_bindingIndex].effectivePath;
    }

    /// <summary>
    /// 지정한 장치에 해당하는 표시 문자열입니다. 그 장치용 바인딩이 아직 없으면 빈 문자열입니다.
    /// </summary>
    public string GetBindingDisplayString(ERebindableAction _action, EInputDeviceType _device)
    {
        if (false == TryGetBindingTarget(_action, _device, out InputAction _inputAction, out int _bindingIndex)) return string.Empty;

        return _inputAction.GetBindingDisplayString(_bindingIndex);
    }

    /// <summary>현재 사용 중인 장치 기준의 바인딩 경로입니다. 해당 장치용 바인딩이 없으면 null입니다.</summary>
    public string GetBindingPathForCurrentDevice(ERebindableAction _action)
    {
        return GetBindingPath(_action, CurrentDevice);
    }

    /// <summary>현재 사용 중인 장치 기준의 표시 문자열입니다. 해당 장치용 바인딩이 없으면 빈 문자열입니다.</summary>
    public string GetBindingDisplayStringForCurrentDevice(ERebindableAction _action)
    {
        return GetBindingDisplayString(_action, CurrentDevice);
    }

    /// <summary>
    /// 지정한 액션에 그 장치용 바인딩이 존재하는지입니다.
    /// UI는 이 값이 false면 프롬프트 아이콘을 숨기는 식으로 쓰면 됩니다.
    /// (예: 마우스 조준처럼 패드에 대응 바인딩이 없는 액션)
    /// </summary>
    public bool HasBindingFor(ERebindableAction _action, EInputDeviceType _device)
    {
        return TryGetBindingTarget(_action, _device, out _, out _);
    }

    /// <summary>
    /// 액션과 장치로 실제 바인딩 인덱스를 찾습니다.
    ///
    /// 키보드/마우스는 GetBindingTarget이 갖고 있는 고정 인덱스를 그대로 씁니다.
    /// 패드는 바인딩이 어떤 순서로 추가될지 알 수 없으므로 인덱스를 하드코딩하지 않고
    /// 액션의 바인딩 목록을 훑어서 찾습니다. 덕분에 나중에 .inputactions에 패드 바인딩을
    /// 어떤 순서로 넣어도 이 코드는 손댈 필요가 없습니다.
    ///
    /// 단, 키보드 쪽 인덱스는 여전히 하드코딩이므로 패드 바인딩은 반드시 기존 바인딩
    /// **뒤에 추가**해야 합니다. 중간에 끼워 넣으면 키보드 인덱스가 밀려 키 설정 화면이 깨집니다.
    /// </summary>
    private bool TryGetBindingTarget(ERebindableAction _action, EInputDeviceType _device, out InputAction _inputAction, out int _bindingIndex)
    {
        // 없어진 액션 값(예: 7 = 옛 물약 키)을 저장한 프리팹이 남아 있어도 예외 대신 "바인딩 없음"으로 처리한다.
        if (0 > Array.IndexOf(rebindableActions, _action))
        {
            _inputAction = null;
            _bindingIndex = -1;
            return false;
        }

        GetBindingTarget(_action, out _inputAction, out int _keyboardIndex);

        if (EInputDeviceType.Gamepad != _device)
        {
            _bindingIndex = _keyboardIndex;
            return true;
        }

        // Move처럼 컴포지트의 한 파트를 가리키는 액션이면, 같은 파트 이름을 가진 패드 바인딩을 먼저 찾는다.
        // (D-Pad를 2DVector 컴포지트로 구성한 경우가 여기에 걸린다)
        string _partName = _inputAction.bindings[_keyboardIndex].isPartOfComposite
            ? _inputAction.bindings[_keyboardIndex].name
            : null;

        int _fallbackIndex = -1;

        for (int i = 0; i < _inputAction.bindings.Count; i++)
        {
            InputBinding _binding = _inputAction.bindings[i];

            if (true == _binding.isComposite) continue;
            if (false == IsGamepadBindingPath(_binding.effectivePath)) continue;

            if (null != _partName)
            {
                if (true == _binding.isPartOfComposite
                    && true == string.Equals(_binding.name, _partName, StringComparison.OrdinalIgnoreCase))
                {
                    _bindingIndex = i;
                    return true;
                }

                // 스틱 하나를 Move에 직접 물린 경우엔 파트가 없다. 컴포지트 파트를 못 찾았을 때의 대안으로 남겨둔다.
                if (false == _binding.isPartOfComposite && _fallbackIndex < 0)
                {
                    _fallbackIndex = i;
                }

                continue;
            }

            _bindingIndex = i;
            return true;
        }

        if (_fallbackIndex >= 0)
        {
            _bindingIndex = _fallbackIndex;
            return true;
        }

        _bindingIndex = -1;
        return false;
    }

    /// <summary>
    /// 바인딩 경로가 게임패드 계열 장치를 가리키는지입니다.
    /// 문자열 앞부분을 직접 비교하지 않고 레이아웃 상속을 확인하므로,
    /// &lt;Gamepad&gt; 뿐 아니라 &lt;XInputController&gt;, &lt;DualShockGamepad&gt; 같은
    /// 구체 레이아웃으로 바인딩해도 올바르게 판정됩니다.
    /// </summary>
    private static bool IsGamepadBindingPath(string _path)
    {
        if (true == string.IsNullOrEmpty(_path)) return false;

        string _layout = InputControlPath.TryGetDeviceLayout(_path);
        if (true == string.IsNullOrEmpty(_layout)) return false;

        return InputSystem.IsFirstLayoutBasedOnSecond(_layout, "Gamepad");
    }

    /// <summary>지정한 액션이 다른 리바인딩 가능한 액션과 같은 키를 쓰고 있는지 여부입니다.</summary>
    public bool IsConflicting(ERebindableAction _action)
    {
        return IsConflicting(_action, EInputDeviceType.KeyboardMouse);
    }

    /// <summary>
    /// 지정한 장치 안에서 이 액션이 다른 액션과 같은 입력을 쓰고 있는지 여부입니다.
    ///
    /// 장치를 넘나드는 비교는 하지 않습니다. 키보드의 E와 패드의 A는 서로 다른 장치의
    /// 입력이라 동시에 눌릴 일이 없으므로 충돌이 아닙니다.
    /// </summary>
    public bool IsConflicting(ERebindableAction _action, EInputDeviceType _device)
    {
        // 유저가 바꿀 수 없는 항목은 충돌을 만들 수도 없다.
        //
        // 이 검사가 없으면 패드에서 MoveUp/Down/Left/Right가 전부 같은 leftStick 바인딩을
        // 가리키기 때문에 서로를 중복으로 신고하고, HasAnyConflict가 영원히 true가 되어
        // 키 설정 저장이 통째로 막힌다.
        if (false == IsRebindable(_action, _device)) return false;

        if (false == TryGetBindingTarget(_action, _device, out InputAction _inputAction, out int _bindingIndex)) return false;

        string _path = _inputAction.bindings[_bindingIndex].effectivePath;
        return TryFindConflict(_action, _device, _path, out _);
    }

    /// <summary>
    /// 중복된 입력이 하나라도 있는지 여부입니다. (모든 장치를 통틀어)
    ///
    /// 저장 차단 판단에 쓰이므로 일부러 장치를 가리지 않습니다. 키보드 탭만 보고 저장을 허용하면
    /// 패드 쪽 중복이 그대로 파일에 기록되어 버립니다.
    /// 특정 탭의 표시용으로는 장치 인자 버전을 쓰세요.
    /// </summary>
    public bool HasAnyConflict()
    {
        return HasAnyConflict(EInputDeviceType.KeyboardMouse) || HasAnyConflict(EInputDeviceType.Gamepad);
    }

    /// <summary>지정한 장치 안에 중복된 입력이 하나라도 있는지 여부입니다.</summary>
    public bool HasAnyConflict(EInputDeviceType _device)
    {
        for (int i = 0; i < rebindableActions.Length; i++)
        {
            if (true == IsConflicting(rebindableActions[i], _device)) return true;
        }

        return false;
    }

    /// <summary>
    /// 지정한 액션을 그 장치에서 유저가 바꿀 수 있는지 여부입니다.
    /// UI는 false인 항목의 "변경" 버튼을 비활성화하면 됩니다. (표시는 그대로 하세요)
    /// </summary>
    public bool IsRebindable(ERebindableAction _action, EInputDeviceType _device)
    {
        if (EInputDeviceType.Gamepad != _device) return true;

        if (false == GamepadDefaultBindings.IsRebindableOnGamepad(_action)) return false;

        // 패드 바인딩이 없는 액션은 바꿀 대상 자체가 없다.
        return HasBindingFor(_action, EInputDeviceType.Gamepad);
    }

    /// <summary>
    /// 현재 바인딩을 파일에 기록합니다.
    /// 중복된 키가 남아 있으면 저장하지 않고 false를 반환합니다.
    ///
    /// 리바인딩과 기본값 초기화는 메모리의 키만 바꿉니다. 옵션 창은 컨트롤 탭에서도 '적용'을 눌렀을 때
    /// 이 메서드로 확정하고, 적용 없이 닫으면 창을 열 때(또는 마지막 적용 때) 적어 둔 키로 되돌립니다.
    ///
    /// 적어 두기와 되돌리기는 UI_Option(CaptureKeyBindings · RevertKeyBindings)이 하며, 이 클래스의 비공개 함수
    /// TryGetBindingTarget과 KeyBindingsChangedEvent를 이름으로 찾아(리플렉션) 씁니다. 두 이름을 바꾸면 되돌리기가 꺼져
    /// 키가 바꾸는 즉시 저장되고, 겹친 키 맞바꾸기도 멈춰 겹친 상태에서는 저장이 막힙니다.
    /// </summary>
    public bool CommitEditSession()
    {
        if (true == HasAnyConflict()) return false;

        SaveKeyBindings();
        return true;
    }

    // 시작할 때 키 배치 파일이 있었는데 읽지 못했다(잠금 등). 이번 실행은 기본 키로 진행 중이라, 그대로 저장하면
    // 유저가 예전에 바꿔 둔 키가 모두 지워진다. 저장 전에 다시 읽어 합친다(RecoverUnreadableKeyBindingFile).
    private bool bKeyBindingFileUnreadable = false;

    // 아직 파일에 기록하지 못한 키 배치(파일을 계속 못 읽어 보류했거나 쓰기에 실패). 없으면 null. 다음 확정 · 종료 때 다시 시도한다.
    // 종료 때의 키가 아니라 확정한 순간의 키를 들고 있는다. 그 뒤 옵션 창에서 바꾸기만 하고 적용하지 않은 키가 섞이지 않게 하기 위해서다.
    private string pendingKeyBindingJson = null;
    // 위 키 배치를 확정할 때의 bResetAllBindingsThisSession.
    private bool bPendingKeyBindingResetAll = false;

    // 이번 실행에서 "전체 기본값으로"를 눌렀다. 이 경우 못 읽었던 파일의 예전 키를 되살리지 않는다.
    // 적용하지 않고 닫으면 DiscardUnappliedReset이 되돌린다.
    private bool bResetAllBindingsThisSession = false;
    // 겹침 정리에서 지우지 않을 바인딩(파일과 합칠 때 이번 실행에서 고른 키). 합치는 동안만 채운다.
    private HashSet<Guid> conflictProtectedBindingIds;

    private void SaveKeyBindings()
    {
        if (true == bKeyBindingFileUnreadable && false == RecoverUnreadableKeyBindingFile())
        {
            HoldKeyBindings(actions.asset.SaveBindingOverridesAsJson());
            return;
        }

        WriteKeyBindings(actions.asset.SaveBindingOverridesAsJson());
    }

    private void WriteKeyBindings(string _json)
    {
        if (true == KeyBindingRepository.Save(_json)) pendingKeyBindingJson = null;
        else HoldKeyBindings(_json);
    }

    private void HoldKeyBindings(string _json)
    {
        pendingKeyBindingJson = _json;
        bPendingKeyBindingResetAll = bResetAllBindingsThisSession;
    }

    /// <summary>
    /// 보류된 키 배치 저장이 있으면 다시 시도합니다. 종료 직전에 InputManager가 부릅니다.
    /// 지금 키를 확정했던 키로 되돌린 뒤 저장하므로, 종료 때 말고는 부르면 안 됩니다.
    /// </summary>
    public void RetryPendingKeyBindingSave()
    {
        if (null == pendingKeyBindingJson || null == actions) return;

        actions.asset.LoadBindingOverridesFromJson(pendingKeyBindingJson);
        bResetAllBindingsThisSession = bPendingKeyBindingResetAll;

        SaveKeyBindings();
    }

    /// <summary>
    /// 못 읽었던 키 배치 파일을 다시 읽습니다. 지금은 읽히면 파일의 키 위에 이번 실행에서 바꾼 키만 얹고 true,
    /// 여전히 못 읽으면 파일을 지키기 위해 false(저장 보류). 파일이 없거나 못 쓰는 파일이면 그대로 저장해도 되므로 true.
    /// </summary>
    private bool RecoverUnreadableKeyBindingFile()
    {
        EKeyBindingLoadResult _result = KeyBindingRepository.TryLoad(out string _fileJson);

        if (EKeyBindingLoadResult.Unreadable == _result)
        {
            Debug.LogWarning("[InputReader] The key binding file is still unreadable; the save is held so the file is not overwritten.");
            return false;
        }

        bKeyBindingFileUnreadable = false;
        if (EKeyBindingLoadResult.Loaded != _result || true == bResetAllBindingsThisSession) return true;

        // 이번 실행은 기본 키에서 시작했으므로, 지금 들고 있는 오버라이드가 곧 이번 실행에서 바꾼 키다.
        // 파일의 키를 먼저 깔고 그 위에 얹는다. 겹치는 키는 부팅 때와 같은 규칙으로 정리한다.
        // 겹치면 이번 실행에서 고른 키를 지키고 파일 쪽 키를 기본값으로 되돌린다. 평소 규칙(액션 순서)대로면 방금 고른 키가
        // 튕겨 나갈 수 있다. 이번 실행 키끼리는 확정 때 이미 겹침이 없으므로, 남는 겹침은 둘째 정리에서 평소 규칙으로 푼다.
        string _sessionJson = actions.asset.SaveBindingOverridesAsJson();
        HashSet<Guid> _sessionBindingIds = new HashSet<Guid>();
        foreach (InputBinding _binding in actions.asset.bindings)
        {
            if (false == string.IsNullOrEmpty(_binding.overridePath)) _sessionBindingIds.Add(_binding.id);
        }

        actions.asset.LoadBindingOverridesFromJson(_fileJson);
        RemoveStickDirectionOverrides();
        actions.asset.LoadBindingOverridesFromJson(_sessionJson, false);

        conflictProtectedBindingIds = _sessionBindingIds;
        try
        {
            ResolveLoadedBindingConflicts();
        }
        finally
        {
            conflictProtectedBindingIds = null;
        }
        ResolveLoadedBindingConflicts();

        KeyBindingsChangedEvent?.Invoke();
        return true;
    }

    /// <summary>
    /// 지정한 액션의 키 입력을 기다리기 시작합니다. 완료/취소/중복 여부는 _onFinished로 통지됩니다.
    /// Duplicate여도 키는 그대로 적용되며(스왑으로 해소하기 전까지는 중복 허용), UI는 경고만 표시하면 됩니다.
    /// 리바인딩 중에는 대상 액션이 비활성화되어 게임플레이에 반영되지 않습니다.
    /// </summary>
    public void StartRebind(ERebindableAction _action, Action<ERebindResult, ERebindableAction?> _onFinished)
    {
        StartRebind(_action, EInputDeviceType.KeyboardMouse, _onFinished);
    }

    /// <summary>
    /// 지정한 장치의 바인딩을 다시 잡습니다.
    /// 바꿀 수 없는 조합(IsRebindable == false)이면 아무 일도 하지 않고 Canceled로 통지합니다.
    /// </summary>
    public void StartRebind(ERebindableAction _action, EInputDeviceType _device, Action<ERebindResult, ERebindableAction?> _onFinished)
    {
        if (null != rebindOperation)
        {
            CancelRebind();
        }

        // 여기서 걸리면 입력 대기 자체를 시작하지 않고 즉시 콜백이 돌아온다. UI가 안내창을 먼저
        // 띄우는 구조라면 그 창이 뜨자마자 닫히는 것처럼 보이므로, 버튼을 미리 잠그는 편이 낫다.
        if (false == IsRebindable(_action, _device)
            || false == TryGetBindingTarget(_action, _device, out InputAction _inputAction, out int _bindingIndex))
        {
            _onFinished?.Invoke(ERebindResult.NotRebindable, null);
            return;
        }

        _inputAction.Disable();

        InputActionRebindingExtensions.RebindingOperation _rebind = _inputAction.PerformInteractiveRebinding(_bindingIndex)
            // 취소 키(ESC, 패드 B)는 WithCancelingThrough로 걸지 않고 UpdateRebindCancel이 처리한다. (이유는 그 함수 주석)

            // 지정에 쓴 입력을 다른 액션에는 알리지 않되, 누르고 있다는 상태는 장치에 남긴다.
            // 이 줄이 없으면 상태까지 버려져 isPressed가 false로 남는다. 그러면 UI가 버튼 떼기를 기다리지 못하고,
            // 누른 채로 스틱이 조금만 움직여도 그 버튼이 새로 눌린 것으로 잡혀 뒤쪽 줄이나 탭이 눌린다.
            .WithActionEventNotificationsBeingSuppressed()

            // 리바인딩 대상은 전부 버튼 계열이다. (키, 마우스 버튼, 패드 페이스 버튼·트리거·D-Pad는
            // 모두 Button 레이아웃을 기반으로 한다)
            //
            // 이 제한이 반드시 있어야 하는 이유: .inputactions의 이 액션들은 expectedControlType이
            // 비어 있어서 PerformInteractiveRebinding이 스스로 후보를 좁히지 못한다. 그러면 스틱 전체와
            // x·y축(leftStick, leftStick/x …), dpad 벡터까지 후보가 된다.
            //
            // 스틱의 네 방향(leftStick/up …)은 Button이라 이 제한을 통과한다. 그쪽은 아래 패드 분기에서 경로로 막는다.
            .WithExpectedControlType("Button")

            // 시작 시점 대비 이만큼은 변해야 "눌렀다"로 인정한다.
            // 기본값 0.2는 아날로그 트리거의 잔여 신호나 스틱이 중립으로 돌아오는 움직임까지
            // 통과시킨다. 버튼은 0↔1이라 0.5로 올려도 아무 영향이 없다.
            .WithMagnitudeHavingToBeGreaterThan(0.5f);

        // 장치 한정은 제외(블랙리스트)가 아니라 허용(화이트리스트)으로 건다.
        //
        // 제외 방식은 "적어둔 장치만" 막으므로 조이스틱·가상 장치·서드파티 어댑터처럼 목록에 없는
        // 것이 그대로 새어 들어온다. 게다가 꺾쇠 없는 표기("Gamepad")는 레이아웃이 아니라 장치
        // **이름**과 비교되는데, 실제 패드의 이름은 XInputControllerWindows 같은 구체 레이아웃
        // 이름이라 영원히 일치하지 않는다. 즉 그런 줄은 있어도 아무 일도 하지 않는다.
        if (EInputDeviceType.Gamepad == _device)
        {
            _rebind = _rebind
                .WithControlsHavingToMatchPath("<Gamepad>/*")
                // B/○는 취소 전용이라 새 바인딩으로 잡히면 안 된다. 잡히는 순간
                // 그 유저는 다음부터 리바인딩 대기에서 빠져나올 수단을 잃는다.
                .WithControlsExcluding(RESERVED_GAMEPAD_CANCEL_PATH)
                // Start는 ESC 메뉴 전용이라 새 바인딩으로 잡지 않는다(아래 키보드 분기의 ESC와 같은 자리).
                .WithControlsExcluding(RESERVED_GAMEPAD_MENU_PATH)
                // 스틱은 이동·조준 전용이다. 경로를 적으면 그 아래 네 방향까지 함께 빠진다.
                // 스틱 누르기(L3·R3)는 leftStickPress·rightStickPress라는 다른 컨트롤이라 그대로 지정할 수 있다.
                .WithControlsExcluding(GAMEPAD_LEFT_STICK_PATH)
                .WithControlsExcluding(GAMEPAD_RIGHT_STICK_PATH);
        }
        else
        {
            _rebind = _rebind
                .WithControlsHavingToMatchPath("<Keyboard>/*")
                // ESC는 취소 전용이라 새 바인딩으로 잡히면 안 된다.
                .WithControlsExcluding(RESERVED_ESCAPE_PATH)
                .WithControlsExcluding(KEYBOARD_ANY_KEY_PATH);

            // Attack만 기본값이 마우스 좌클릭이라 마우스 버튼도 허용한다.
            // (허용 경로는 OR로 합쳐진다. 이동/스크롤은 위의 Button 제한에서 이미 걸러진다)
            if (ERebindableAction.Attack == _action)
            {
                _rebind = _rebind.WithControlsHavingToMatchPath("<Mouse>/*");
            }
        }

        InputActionRebindingExtensions.RebindingOperation _operation = _rebind
            .OnComplete(_op => CompleteRebind(_action, _device, _inputAction, _bindingIndex, _onFinished))
            .OnCancel(_op => CancelRebindInternal(_inputAction, _onFinished))
            .Start();

        // 극히 드물게 Start() 호출 도중 동기적으로 완료/취소되어(예: 리바인딩을 시작한 프레임에
        // 이미 매칭되는 컨트롤이 눌려 있는 경우) OnComplete/OnCancel이 먼저 실행돼 버릴 수 있다.
        // 그 경우 rebindOperation은 이미 콜백에서 정리(Dispose)되었으므로, 아래에서 되살리지 않는다.
        if (true == _operation.completed || true == _operation.canceled)
        {
            _operation.Dispose();
            return;
        }

        rebindOperation = _operation;
    }

    /// <summary>
    /// 진행 중인 리바인딩을 취소합니다. 컨트롤이 아직 확정되지 않았으므로 원래 키는 그대로 유지됩니다.
    /// </summary>
    public void CancelRebind()
    {
        rebindOperation?.Cancel();
    }

    /// <summary>
    /// 진행 중인 리바인딩을 <b>완료 콜백 없이</b> 정리합니다. 원래 키는 그대로 유지됩니다.
    ///
    /// CancelRebind()와 다른 점은 _onFinished를 태우지 않는다는 것뿐입니다. 파괴 중인 쪽에서
    /// 쓰라고 있는 통로입니다 - CancelRebind()는 OnCancel → CancelRebindInternal을 거쳐
    /// 콜백을 되돌려 주는데, 그 콜백의 주인(UI_Option 등)이 이미 정리되는 중이면 이미
    /// 파괴된 UI를 다시 만지게 됩니다.
    ///
    /// Dispose()만으로 끝내면 안 되는 이유 1: Input System은 Cancel()이나 완료 때만 입력 처리 방식을 원래대로 돌립니다.
    /// StartRebind()가 바꿔 둔 방식(WithActionEventNotificationsBeingSuppressed)이 남으면, 이어서 정상으로 취소해도
    /// 게임을 끌 때까지 풀리지 않습니다. 그래서 콜백을 비운 뒤 Cancel()까지 거칩니다.
    ///
    /// 이유 2: StartRebind()가 대상 액션을 Disable()해 두는데
    /// RebindingOperation.Dispose()는 그걸 되돌리지 않습니다. 정리만 하고 넘어가면 그 키가
    /// 꺼진 채로 남고, InputReader는 앱 수명이라 <b>게임을 껐다 켤 때까지</b> 돌아오지 않습니다.
    /// 같은 이유로 IsRebinding도 true로 굳어 패드 UI 확인/취소(GamepadUIConfirmButton /
    /// GamepadUICancelButton)가 통째로 null을 반환하게 됩니다.
    /// </summary>
    public void CancelRebindSilently()
    {
        if (null == rebindOperation)
        {
            return;
        }

        InputAction _rebindingAction = rebindOperation.action;

        rebindOperation.OnCancel(null);
        rebindOperation.Cancel();
        rebindOperation.Dispose();
        rebindOperation = null;

        if (null != _rebindingAction)
        {
            _rebindingAction.Enable();
        }
    }

    private void CompleteRebind(ERebindableAction _action, EInputDeviceType _device, InputAction _inputAction, int _bindingIndex, Action<ERebindResult, ERebindableAction?> _onFinished)
    {
        DisposeRebindOperation();
        _inputAction.Enable();

        string _newPath = _inputAction.bindings[_bindingIndex].effectivePath;

        KeyBindingsChangedEvent?.Invoke();

        if (true == TryFindConflict(_action, _device, _newPath, out ERebindableAction _conflict))
        {
            _onFinished?.Invoke(ERebindResult.Duplicate, _conflict);
            return;
        }

        _onFinished?.Invoke(ERebindResult.Success, null);
    }

    private void CancelRebindInternal(InputAction _inputAction, Action<ERebindResult, ERebindableAction?> _onFinished)
    {
        DisposeRebindOperation();
        _inputAction.Enable();
        _onFinished?.Invoke(ERebindResult.Canceled, null);
    }

    private void DisposeRebindOperation()
    {
        rebindOperation?.Dispose();
        rebindOperation = null;
    }

    private bool TryFindConflict(ERebindableAction _self, EInputDeviceType _device, string _path, out ERebindableAction _conflict)
    {
        if (true == string.IsNullOrEmpty(_path))
        {
            _conflict = default;
            return false;
        }

        for (int i = 0; i < rebindableActions.Length; i++)
        {
            ERebindableAction _candidate = rebindableActions[i];
            if (_candidate == _self) continue;

            // 바꿀 수 없는 항목은 충돌 상대가 되지 않는다. (위 IsConflicting의 주석 참고)
            if (false == IsRebindable(_candidate, _device)) continue;

            // 그 장치에 바인딩이 없는 액션은 비교 대상이 아니다.
            if (false == TryGetBindingTarget(_candidate, _device, out InputAction _candidateAction, out int _candidateIndex)) continue;

            string _candidatePath = _candidateAction.bindings[_candidateIndex].effectivePath;

            if (true == string.Equals(_candidatePath, _path, StringComparison.OrdinalIgnoreCase))
            {
                _conflict = _candidate;
                return true;
            }
        }

        _conflict = default;
        return false;
    }

    /// <summary>지정한 액션을 기본 바인딩으로 되돌립니다. (메모리상 변경일 뿐, 파일 기록은 CommitEditSession에서 이뤄집니다)</summary>
    public void ResetBinding(ERebindableAction _action)
    {
        ResetBinding(_action, EInputDeviceType.KeyboardMouse);
    }

    /// <summary>지정한 장치의 바인딩만 기본값으로 되돌립니다. (메모리상 변경일 뿐, 파일 기록은 CommitEditSession에서)</summary>
    public void ResetBinding(ERebindableAction _action, EInputDeviceType _device)
    {
        if (false == TryGetBindingTarget(_action, _device, out InputAction _inputAction, out int _bindingIndex)) return;

        _inputAction.RemoveBindingOverride(_bindingIndex);

        KeyBindingsChangedEvent?.Invoke();
    }

    /// <summary>모든 리바인딩 가능한 액션을 기본 바인딩으로 되돌립니다. (메모리상 변경일 뿐, 파일 기록은 CommitEditSession에서 이뤄집니다)</summary>
    public void ResetAllBindings()
    {
        actions.asset.RemoveAllBindingOverrides();
        bResetAllBindingsThisSession = true;

        KeyBindingsChangedEvent?.Invoke();
    }

    /// <summary>
    /// 적용하지 않은 전체 초기화를 없던 일로 합니다. 옵션 창이 키를 되돌릴 때 함께 부릅니다. (키 자체는 옵션 창이 되돌립니다)
    ///
    /// 표시를 무조건 끄지 않고 마지막으로 확정한 때의 값으로 돌립니다. 초기화를 '적용'했지만 파일을 못 써 보류 중이면,
    /// 그 초기화는 그대로 살아 있어야 합니다. 보류 중이 아니면 확정한 키가 이미 파일에 있으므로 표시가 필요 없습니다.
    /// </summary>
    public void DiscardUnappliedReset()
    {
        bResetAllBindingsThisSession = null != pendingKeyBindingJson && true == bPendingKeyBindingResetAll;
    }

    /// <summary>
    /// 부팅 시 파일에 저장된 바인딩 오버라이드를 불러옵니다.
    ///
    /// 불러온 뒤 키 중복을 정리합니다. 저장은 중복이 있으면 막히므로(CommitEditSession) 파일 자체는 항상
    /// 깨끗하지만, 기본 배치가 바뀌면 예전 오버라이드가 새 기본값과 겹칠 수 있습니다. 예를 들어 예전 배치에서
    /// 인벤토리(Space)와 물약(Q)을 맞바꾼 유저는 "인벤토리 = Q" 오버라이드를 들고 있는데, 지금은 Q가 원목 교체의
    /// 기본값입니다. 그대로 두면 두 액션이 같은 키에 반응하고, 키 설정을 저장할 수 없게 됩니다.
    /// </summary>
    private void LoadKeyBindings()
    {
        EKeyBindingLoadResult _result = KeyBindingRepository.TryLoad(out string _json);
        if (EKeyBindingLoadResult.Unreadable == _result)
        {
            bKeyBindingFileUnreadable = true;
            return;
        }

        if (EKeyBindingLoadResult.Loaded != _result) return;

        actions.asset.LoadBindingOverridesFromJson(_json);

        // 스틱 방향을 먼저 지운다. 기본값으로 돌아간 키가 다른 키와 겹치면 겹침 정리가 이어서 푼다.
        bool _bChanged = RemoveStickDirectionOverrides();
        _bChanged |= ResolveLoadedBindingConflicts();

        if (true == _bChanged) WriteKeyBindings(actions.asset.SaveBindingOverridesAsJson());
    }

    /// <summary>
    /// 예전에 패드 키로 잘못 지정된 스틱 방향(leftStick/up 등)을 지워 기본값으로 되돌립니다. 하나라도 지웠으면 true입니다.
    /// 지금은 StartRebind가 막지만, 막기 전에 저장된 파일에는 남아 있을 수 있습니다.
    /// 이동은 원래 스틱에 묶여 있고 패드에서 바꿀 수 없는 액션이라 건드리지 않습니다.
    /// </summary>
    private bool RemoveStickDirectionOverrides()
    {
        bool _bRemoved = false;

        for (int i = 0; i < rebindableActions.Length; i++)
        {
            ERebindableAction _action = rebindableActions[i];
            if (false == IsRebindable(_action, EInputDeviceType.Gamepad)) continue;
            if (false == TryGetBindingTarget(_action, EInputDeviceType.Gamepad, out InputAction _inputAction, out int _bindingIndex)) continue;

            string _overridePath = _inputAction.bindings[_bindingIndex].overridePath;
            if (false == IsStickDirectionPath(_overridePath)) continue;

            _inputAction.RemoveBindingOverride(_bindingIndex);
            _bRemoved = true;

            Debug.LogWarning($"[InputReader] 스틱 방향으로 저장된 패드 키를 기본값으로 되돌렸습니다: {_action} {_overridePath} -> {_inputAction.bindings[_bindingIndex].effectivePath}");
        }

        return _bRemoved;
    }

    private static bool IsStickDirectionPath(string _path)
    {
        if (true == string.IsNullOrEmpty(_path)) return false;

        return true == _path.StartsWith(GAMEPAD_LEFT_STICK_PATH + "/", StringComparison.OrdinalIgnoreCase)
            || true == _path.StartsWith(GAMEPAD_RIGHT_STICK_PATH + "/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 불러온 오버라이드 중 서로 겹치는 액션의 오버라이드를 지워 기본값으로 되돌립니다. 하나라도 되돌렸으면 true입니다.
    /// 기본 배치끼리는 겹치지 않으므로 반복하면 반드시 끝납니다(되돌린 기본값이 또 다른 오버라이드와 겹치면
    /// 다음 바퀴에서 그쪽도 되돌린다). 겹치지 않는 다른 액션의 설정은 그대로 둡니다.
    /// </summary>
    private bool ResolveLoadedBindingConflicts()
    {
        bool _bChanged = false;

        // 한 바퀴에 최소 한 액션은 기본값으로 돌아가므로 액션 수만큼이면 충분하다. 상한은 무한 루프 방지용이다.
        for (int _pass = 0; _pass <= rebindableActions.Length; _pass++)
        {
            bool _bResetThisPass = false;

            _bResetThisPass |= ResetConflictingOverrides(EInputDeviceType.KeyboardMouse);
            _bResetThisPass |= ResetConflictingOverrides(EInputDeviceType.Gamepad);

            if (false == _bResetThisPass) break;
            _bChanged = true;
        }

        return _bChanged;
    }

    /// <summary>지정한 장치에서 중복 중인 액션의 오버라이드를 지웁니다. 실제로 지운 것이 있으면 true입니다.</summary>
    private bool ResetConflictingOverrides(EInputDeviceType _device)
    {
        bool _bReset = false;

        for (int i = 0; i < rebindableActions.Length; i++)
        {
            ERebindableAction _action = rebindableActions[i];
            if (false == IsConflicting(_action, _device)) continue;
            if (false == TryGetBindingTarget(_action, _device, out InputAction _inputAction, out int _bindingIndex)) continue;

            // 이미 기본값인 쪽은 지울 것이 없다. 상대편(오버라이드를 가진 쪽)이 같은 바퀴에서 되돌아간다.
            string _overridePath = _inputAction.bindings[_bindingIndex].overridePath;
            if (true == string.IsNullOrEmpty(_overridePath)) continue;
            if (null != conflictProtectedBindingIds && conflictProtectedBindingIds.Contains(_inputAction.bindings[_bindingIndex].id)) continue;

            _inputAction.RemoveBindingOverride(_bindingIndex);
            _bReset = true;

            // 유저가 직접 고른 키를 되돌리는 것이므로 무엇을 바꿨는지 남긴다(신고가 오면 추적할 수 있게).
            Debug.LogWarning($"[InputReader] 저장된 키 설정이 다른 액션과 겹쳐 기본값으로 되돌렸습니다: {_action} ({_device}) {_overridePath} -> {_inputAction.bindings[_bindingIndex].effectivePath}");
        }

        return _bReset;
    }

    /// <summary>
    /// ERebindableAction을 실제 InputAction과 바인딩 인덱스로 변환합니다.
    /// Move는 2DVector 컴포지트라 파트 인덱스(1~4)로, 나머지는 단일 바인딩(0)으로 접근합니다.
    /// </summary>
    private void GetBindingTarget(ERebindableAction _action, out InputAction _inputAction, out int _bindingIndex)
    {
        switch (_action)
        {
            case ERebindableAction.MoveUp: _inputAction = actions.Normal.Move; _bindingIndex = 1; break;
            case ERebindableAction.MoveDown: _inputAction = actions.Normal.Move; _bindingIndex = 2; break;
            case ERebindableAction.MoveLeft: _inputAction = actions.Normal.Move; _bindingIndex = 3; break;
            case ERebindableAction.MoveRight: _inputAction = actions.Normal.Move; _bindingIndex = 4; break;
            case ERebindableAction.Inventory: _inputAction = actions.Normal.Inventory; _bindingIndex = 0; break;
            case ERebindableAction.Interaction: _inputAction = actions.Normal.Interaction; _bindingIndex = 0; break;
            case ERebindableAction.Attack: _inputAction = actions.Normal.Click; _bindingIndex = 0; break;
            case ERebindableAction.LogSwap: _inputAction = actions.Normal.LogSwap; _bindingIndex = 0; break;
            case ERebindableAction.Dash: _inputAction = actions.Normal.Dash; _bindingIndex = 0; break;
            default: throw new ArgumentOutOfRangeException(nameof(_action), _action, null);
        }
    }
}
