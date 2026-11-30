using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ESC 메뉴의 최상위 UIView 컴포넌트입니다.
/// 유니티 기본 Button 대신 UI_EscapeMenu 컴포넌트와 연동하여 애니메이션 및 이벤트를 중계하며,
/// 옵션 버튼 클릭 시 되감기 역모션 후 UI_Option을 열고, 옵션 창이 닫히면 ESC 메뉴를 다시 복원합니다.
/// [로그라이크 전용] 도전과제 버튼도 같은 흐름이다 - 되감기 후 도전과제 창(UIView_RoguelikeChallenges)을 열고, 창이 닫히면 ESC 메뉴를 복원합니다.
/// </summary>
public class UIView_ESC : UIView
{
    public event Action ResumeButtonClickedEvent;
    public event Action OptionButtonClickedEvent;
    public event Action GoToMainMenuButtonClickedEvent;
    public event Action ExitButtonClickedEvent;
    public event Action SaveGameButtonClickedEvent;

    /// <summary>
    /// 연출 재생 중 키보드 동작(ESC 등) 잠금/해제 요청 이벤트 (true = 잠금, false = 해제)
    /// </summary>
    public event Action<bool> UIInputLockChangedEvent;
    // 도전과제 창 표시 통지(true = 열림, false = 닫힘). 카드 선택 화면이 보유 카드 창과 같은 연출로 가라앉고 돌아오게 하는 데 쓴다.
    public event Action<bool> ChallengesViewVisibilityChangedEvent;
    // ESC 메뉴 표시 통지(true = 열림(OnShow), false = 닫기 연출까지 끝나 완전히 닫힘(OnHide)). 로그라이크 카드 선택 화면이 그동안 입력을 막는 데 쓴다.
    public event Action<bool> VisibilityChangedEvent;

    [Header("UI References")]
    [SerializeField] private Transform uiRoot;
    [SerializeField] private GameObject uiPrefab;
    [SerializeField] private UI_EscapeMenu escapeMenu;

    [Header("Sub Views")]
    [SerializeField] private UI_Option optionUI; // 인스펙터 바인딩 지원
    [SerializeField] private UI_WarningPopup warningPopup;
    [SerializeField, Tooltip("도전과제 창 프리팹(UIView_RoguelikeChallenges). 처음 열 때 이 화면 아래에 만든다.")]
    private UIView_RoguelikeChallenges roguelikeChallengesPrefab;

    [Header("Input Lock Settings")]
    [SerializeField, Tooltip("1. ESC 메뉴 패널 등장 연출 중 키보드 입력 Lock 여부")]
    private bool lockOnMenuAppear = true;

    [SerializeField, Tooltip("2. ESC 메뉴 -> 옵션 패널 전환 연출 중 키보드 입력 Lock 여부")]
    private bool lockOnTransitionToOption = true;

    [SerializeField, Tooltip("3. 옵션 패널 -> ESC 메뉴 복귀 연출 중 키보드 입력 Lock 여부")]
    private bool lockOnTransitionFromOption = true;

    private Action cachedCloseProductionFinished;
    private Action cachedOptionMenuCloseCompleted;
    private Action cachedOptionClosed;
    private Action cachedMenuAppearCompleted;
    private Action cachedReturnFromOptionCompleted;
    private Action cachedChallengesMenuCloseCompleted;
    private Action cachedChallengesViewClosed;
    private Action cachedReturnFromChallengesCompleted;

    private bool isClosing = false;
    private bool isOpeningOption = false;

    // [로그라이크 전용] 도전과제 창. 처음 열 때 한 번 만들어 계속 쓴다.
    private UIView_RoguelikeChallenges roguelikeChallengesView;
    private readonly List<RoguelikeChallengeViewData> roguelikeChallengeBuffer = new List<RoguelikeChallengeViewData>(24);
    private bool isOpeningChallenges = false;
    // ESC 메뉴가 시스템 경로(Hide · HideImmediately)로 닫히며 도전과제 창을 함께 닫는 동안 true. 창이 닫히며 ESC 메뉴를 다시 열지 않게 한다.
    private bool bSuppressChallengesReturn = false;

    // 지금 이 뷰가 입력 잠금을 쥐고 있는지.
    //
    // 잠금을 푸는 일은 등장/퇴장 연출의 완료 콜백(OnMenuAppearCompleted 등)이 담당하는데, 그 연출이
    // 끝나기 전에 다른 연출이 시작되면 UI_EscapeMenu.KillProductionSequences()가 진행 중인 시퀀스를
    // Kill()로 죽인다. DOTween의 Kill()은 OnComplete를 발동시키지 않으므로 그 콜백은 통째로 사라지고,
    // 결과적으로 잠금이 영구히 남아 ESC가 죽는다. (패드로 ESC 메뉴를 열자마자 B로 닫으면 재현)
    //
    // 그래서 "연출이 끝났는가"에 의존하지 않고 소유 여부를 직접 들고 있다가, 상태가 바뀌는 모든
    // 지점에서 ReleaseInputLock()으로 확실히 반납한다.
    private bool isInputCurrentlyLocked = false;
    // 설치 시점(GameplayUIInstaller)에도 UIManager.Open()이 Show()를 호출했다가 곧바로 Hide()하는데,
    // 이때의 Hide는 닫기 연출을 거치는 비동기라 OnHide가 몇 프레임 뒤에 온다. 그 사이 오디오가
    // 먹먹해지고 루프가 꺼지는 게 메인 메뉴에서 실제로 들리므로, 진짜 일시정지(ShowPauseMenu)로
    // 열린 경우에만 오디오를 건드린다. escapeMenu.SetSoundsEnabled와 같은 취지의 플래그다.
    private bool isPauseShow = false;

    // 이 메뉴를 열기 직전의 입력 모드. 닫을 때 Gameplay를 박는 대신 이 값으로 되돌린다.
    //
    // 입력 모드는 스택이 아니라 단일 값이라, 이미 UI 모드를 쥐고 있는 창(결과창 등) 위로 이 메뉴가
    // 열렸다가 닫히면 그 창이 아직 UI 모드여야 하는데도 Gameplay로 풀려버린다.
    // 실제로 탈진 사망 결과창에서 그 경로가 열려 있었다.
    private EInputMode inputModeBeforeShow = EInputMode.Gameplay;

    // 옵션 · 도전과제 하위 창이 열려 있거나 열리는 중인가(이름은 코디네이터가 참조하므로 유지).
    public bool IsOptionOpen => (null != optionUI && true == optionUI.gameObject.activeInHierarchy) || true == isOpeningOption
        || true == isOpeningChallenges || (null != roguelikeChallengesView && true == roguelikeChallengesView.IsVisible);

    public override void Initialize(UIViewContext _ctx)
    {
        base.Initialize(_ctx);

        cachedCloseProductionFinished = OnCloseProductionFinished;
        cachedOptionMenuCloseCompleted = OnOptionMenuCloseCompleted;
        cachedOptionClosed = OnOptionClosed;
        cachedMenuAppearCompleted = OnMenuAppearCompleted;
        cachedReturnFromOptionCompleted = OnReturnFromOptionCompleted;

        if (null != uiPrefab)
        {
            Transform _parent = null != uiRoot ? uiRoot : transform;
            GameObject _instance = Instantiate(uiPrefab, _parent);
            if (null == escapeMenu)
            {
                escapeMenu = _instance.GetComponentInChildren<UI_EscapeMenu>(true);
            }

            if (null == optionUI)
            {
                optionUI = _instance.GetComponentInChildren<UI_Option>(true);
            }

            if (null == warningPopup)
            {
                warningPopup = _instance.GetComponentInChildren<UI_WarningPopup>(true);
            }
        }

        if (null == escapeMenu)
        {
            escapeMenu = GetComponentInChildren<UI_EscapeMenu>(true);
        }

        if (null == optionUI)
        {
            optionUI = GetComponentInChildren<UI_Option>(true);
        }

        if (null == warningPopup)
        {
            warningPopup = GetComponentInChildren<UI_WarningPopup>(true);
        }

        if (null != warningPopup)
        {
            warningPopup.Initialize(_ctx);
        }

        if (null != escapeMenu)
        {
            escapeMenu.Initialize(
                _ctx?.localizationManager,
                OnResumeButtonClicked,
                OnOptionButtonClicked,
                OnGoToMainMenuButtonClicked,
                OnExitButtonClicked,
                warningPopup,
                _ctx?.inputManager,
                OnChallengesButtonClicked);
        }

        if (null != optionUI)
        {
            optionUI.Initialize(_ctx);
        }
    }

    public override void OnDestroy()
    {
        // 잠금을 쥔 채로 파괴되면(씬 전환 등) InputManager는 살아남아 그 잠금이 다음 씬까지 따라간다.
        // 반드시 UIInputLockChangedEvent를 비우기 전에 반납해야 통지가 실제로 전달된다.
        ReleaseInputLock();

        ResumeButtonClickedEvent = null;
        OptionButtonClickedEvent = null;
        GoToMainMenuButtonClickedEvent = null;
        ExitButtonClickedEvent = null;
        SaveGameButtonClickedEvent = null;
        UIInputLockChangedEvent = null;
        ChallengesViewVisibilityChangedEvent = null;
        VisibilityChangedEvent = null;

        if (null != roguelikeChallengesView && null != cachedChallengesViewClosed)
        {
            roguelikeChallengesView.HiddenEvent -= cachedChallengesViewClosed;
        }

        cachedCloseProductionFinished = null;
        cachedOptionMenuCloseCompleted = null;
        cachedOptionClosed = null;
        cachedMenuAppearCompleted = null;
        cachedReturnFromOptionCompleted = null;
        cachedChallengesMenuCloseCompleted = null;
        cachedChallengesViewClosed = null;
        cachedReturnFromChallengesCompleted = null;

        if (null != warningPopup)
        {
            warningPopup.Release();
        }

        base.OnDestroy();
    }

    public override void Show()
    {
        // 직전 퇴장 연출이 완료 콜백을 남긴 채 교체될 수 있으므로, 새 연출을 시작하기 전에 반납한다.
        ReleaseInputLock();

        isClosing = false;
        isOpeningOption = false;
        isOpeningChallenges = false;

        // Overlay 루트에는 로그라이크 카드 선택 · 보유 카드 · 결과 창이 ESC보다 나중에 생성되어 형제 순서상 앞에 그려진다.
        // ESC 메뉴는 항상 그 위에 보여야 하므로 열릴 때마다 Overlay 루트의 마지막 형제(= 가장 앞)로 올린다.
        // 옵션 창(UI_Option)은 ESC 프리팹의 자식이라 함께 올라간다.
        transform.SetAsLastSibling();

        base.Show();
    }

    public void ShowPauseMenu()
    {
        if (null != escapeMenu)
            escapeMenu.SetSoundsEnabled(true);

        isPauseShow = true;
        Show();
    }

    public override void Hide()
    {
        HideWithProduction(true);
    }

    /// <summary>닫기 연출로 닫는다. _bPlayCloseSound = false는 계속하기 버튼으로 닫을 때(버튼 클릭음과 닫힘음이 겹치지 않게).</summary>
    private void HideWithProduction(bool _bPlayCloseSound)
    {
        if (false == IsVisible || true == isClosing || true == isOpeningOption || true == isOpeningChallenges) return;

        // 아래 PlayCloseProduction()이 아직 재생 중인 등장 연출을 죽이면서 그 완료 콜백(=잠금 해제)을
        // 함께 없앤다. 그러기 전에 여기서 확실히 반납한다.
        ReleaseInputLock();

        if (null != optionUI && true == optionUI.gameObject.activeInHierarchy)
        {
            optionUI.Hide();
        }

        CloseChallengesViewWithoutReturn();

        if (null != warningPopup && true == warningPopup.IsActive)
        {
            warningPopup.HideImmediately();
        }

        if (null != escapeMenu && true == gameObject.activeInHierarchy)
        {
            isClosing = true;

            if (null == cachedCloseProductionFinished)
                cachedCloseProductionFinished = OnCloseProductionFinished;

            escapeMenu.PlayCloseProduction(cachedCloseProductionFinished, _bPlayCloseSound);
        }
        else
        {
            OnCloseProductionFinished();
        }
    }

    public void HideImmediately()
    {
        ReleaseInputLock();

        isClosing = false;
        isOpeningOption = false;
        isOpeningChallenges = false;

        if (null != optionUI && true == optionUI.gameObject.activeInHierarchy)
        {
            optionUI.Hide();
        }

        CloseChallengesViewWithoutReturn();

        if (null != warningPopup && true == warningPopup.IsActive)
        {
            warningPopup.HideImmediately();
        }

        base.Hide();
        gameObject.SetActive(false);

        if (null != escapeMenu)
            escapeMenu.SetSoundsEnabled(false);
    }

    protected override void OnShow()
    {
        base.OnShow();
        gameObject.SetActive(true);

        // 반드시 UI로 바꾸기 전에 읽는다.
        inputModeBeforeShow = viewCtx?.inputManager?.CurrentInputMode ?? EInputMode.Gameplay;
        viewCtx?.inputManager?.SetInputMode(EInputMode.UI);

        // ESC 메뉴 = 일시정지. BGM을 먹먹하게 하고, 게임플레이 사운드는 통째로 죽여
        // BGM과 이 메뉴의 조작음만 들리게 한다.
        if (true == isPauseShow)
        {
            Sound.RequestAudioDuck();
            Sound.SetGameplayAudioMuted(true);
        }

        if (null != escapeMenu)
        {
            // 1. ESC 메뉴 패널 등장 시작 시 Lock
            if (true == lockOnMenuAppear)
            {
                DispatchInputLock(true);
            }

            if (null == cachedMenuAppearCompleted)
            {
                cachedMenuAppearCompleted = OnMenuAppearCompleted;
            }

            escapeMenu.PlayOpenProduction(cachedMenuAppearCompleted);
        }

        VisibilityChangedEvent?.Invoke(true);
    }

    protected override void OnHide()
    {
        // 어떤 경로로 닫히든 마지막 안전망. (Hide/HideImmediately/OnCloseProductionFinished가 이미
        // 반납했다면 멱등 가드에 걸려 아무 일도 하지 않는다)
        ReleaseInputLock();

        // Gameplay를 박지 않고 열기 직전 값으로 되돌린다. (inputModeBeforeShow 참고)
        // 원래 Gameplay였다면 결과는 종전과 완전히 동일하다.
        viewCtx?.inputManager?.SetInputMode(inputModeBeforeShow);

        base.OnHide();

        if (true == isPauseShow)
        {
            isPauseShow = false;
            Sound.ReleaseAudioDuck();
            Sound.SetGameplayAudioMuted(false);
        }

        VisibilityChangedEvent?.Invoke(false);
    }

    private void OnMenuAppearCompleted()
    {
        // 1-1. ESC 메뉴 패널 등장 연출 종료 시 Unlock
        if (true == lockOnMenuAppear)
        {
            DispatchInputLock(false);
        }
    }

    private void OnCloseProductionFinished()
    {
        ReleaseInputLock();

        isClosing = false;
        base.Hide();
        gameObject.SetActive(false);

        if (null != escapeMenu)
            escapeMenu.SetSoundsEnabled(false);
    }

    public void OnResumeButtonClicked()
    {
        if (true == isClosing || true == isOpeningOption) return;

        // 버튼 클릭음이 이미 났으므로 닫힘음은 내지 않는다.
        HideWithProduction(false);
        if (null != ResumeButtonClickedEvent)
        {
            ResumeButtonClickedEvent.Invoke();
        }
    }

    public void OnOptionButtonClicked()
    {
        if (true == isClosing || true == isOpeningOption) return;

        isOpeningOption = true;

        // 2. ESC Menu -> Option 전환 연출 시작 시 Lock
        if (true == lockOnTransitionToOption)
        {
            DispatchInputLock(true);
        }

        if (null != escapeMenu)
        {
            if (null == cachedOptionMenuCloseCompleted)
                cachedOptionMenuCloseCompleted = OnOptionMenuCloseCompleted;

            escapeMenu.PlayCloseProduction(cachedOptionMenuCloseCompleted, false);
        }
        else
        {
            OnOptionMenuCloseCompleted();
        }
    }

    public void CloseOption()
    {
        if (true == isOpeningOption || true == isOpeningChallenges) return;

        if (null != optionUI && true == optionUI.gameObject.activeInHierarchy)
        {
            optionUI.Hide();
        }
    }

    private void OnOptionMenuCloseCompleted()
    {
        isOpeningOption = false;

        if (null != optionUI)
        {
            if (null == cachedOptionClosed)
                cachedOptionClosed = OnOptionClosed;

            optionUI.Show(cachedOptionClosed);
        }

        // 2-1. Option Panel 등장(오픈) 완료 시 Unlock
        if (true == lockOnTransitionToOption)
        {
            DispatchInputLock(false);
        }

        if (null != OptionButtonClickedEvent)
        {
            OptionButtonClickedEvent.Invoke();
        }
    }

    private void OnOptionClosed()
    {
        if (false == IsVisible) return;

        if (null != escapeMenu)
        {
            // 3. Option -> ESC Menu 복귀 연출 시작 시 Lock
            if (true == lockOnTransitionFromOption)
            {
                DispatchInputLock(true);
            }

            if (null == cachedReturnFromOptionCompleted)
            {
                cachedReturnFromOptionCompleted = OnReturnFromOptionCompleted;
            }

            escapeMenu.PlayOpenProduction(cachedReturnFromOptionCompleted);
        }
    }

    private void OnReturnFromOptionCompleted()
    {
        // 3-1. ESC Menu 복귀 연출 완료 시 Unlock
        if (true == lockOnTransitionFromOption)
        {
            DispatchInputLock(false);
        }

        if (null != escapeMenu)
        {
            escapeMenu.SelectOptionButton();
        }
    }

    /// <summary>
    /// [로그라이크 전용] 도전과제 버튼. 옵션 버튼과 같은 흐름 - ESC 메뉴를 되감기 역모션으로 닫은 뒤 도전과제 창을 연다.
    /// 창이 닫히면(OnChallengesViewClosed) ESC 메뉴가 다시 등장한다.
    /// </summary>
    public void OnChallengesButtonClicked()
    {
        if (true == isClosing || true == isOpeningOption || true == isOpeningChallenges || null == roguelikeChallengesPrefab) return;

        isOpeningChallenges = true;

        // ESC 메뉴 -> 도전과제 전환 연출 시작 시 Lock (옵션 전환과 같은 플래그를 쓴다)
        if (true == lockOnTransitionToOption)
        {
            DispatchInputLock(true);
        }

        if (null != escapeMenu)
        {
            if (null == cachedChallengesMenuCloseCompleted)
                cachedChallengesMenuCloseCompleted = OnChallengesMenuCloseCompleted;

            escapeMenu.PlayCloseProduction(cachedChallengesMenuCloseCompleted, false);
        }
        else
        {
            OnChallengesMenuCloseCompleted();
        }
    }

    private void OnChallengesMenuCloseCompleted()
    {
        isOpeningChallenges = false;

        if (null == roguelikeChallengesView)
        {
            roguelikeChallengesView = Instantiate(roguelikeChallengesPrefab, transform);
            RectTransform _rect = roguelikeChallengesView.transform as RectTransform;
            if (null != _rect)
            {
                _rect.anchorMin = Vector2.zero;
                _rect.anchorMax = Vector2.one;
                _rect.offsetMin = Vector2.zero;
                _rect.offsetMax = Vector2.zero;
            }

            roguelikeChallengesView.Initialize(viewCtx);
            // 인게임은 깊이 관리(UIDepthController)가 ESC/B를 받아 이 창을 먼저 닫는다. 창이 직접 ESC를 받지 않는다.
            roguelikeChallengesView.SetStandaloneClose(false);

            // 닫힘 통지는 HiddenEvent를 쓴다. ClosedEvent는 모달 입력 정리(RoguelikeModalInput.NotifyClosed)보다 먼저 오지만 HiddenEvent는 그 뒤에 와서,
            // 복귀할 때 입력 모드를 ESC 메뉴 기준(UI)으로 다시 맞출 수 있다.
            if (null == cachedChallengesViewClosed)
                cachedChallengesViewClosed = OnChallengesViewClosed;

            roguelikeChallengesView.HiddenEvent += cachedChallengesViewClosed;
            roguelikeChallengesView.gameObject.SetActive(false);
        }

        roguelikeChallengesView.transform.SetAsLastSibling();

        // 달성 기록은 달성 순간 저장되므로 열 때마다 파일을 읽으면 런 도중에도 최신 상태다.
        roguelikeChallengeBuffer.Clear();
        RoguelikeChallenges.FillViewData(RoguelikeRecordRepository.Load(), viewCtx?.localizationManager, roguelikeChallengeBuffer);

        // 카드 선택 화면이 공용 커서 박스를 숨기는 것이 도전과제 창이 커서를 띄우기 전에 끝나도록 열기 직전에 알린다.
        ChallengesViewVisibilityChangedEvent?.Invoke(true);
        roguelikeChallengesView.OpenChallenges(roguelikeChallengeBuffer);

        // 도전과제 창 등장 시작 -> 전환 잠금 해제 (옵션 창 등장 완료 시 Unlock과 같은 시점)
        if (true == lockOnTransitionToOption)
        {
            DispatchInputLock(false);
        }
    }

    private void OnChallengesViewClosed()
    {
        // 시스템 경로로 닫혀 아래 가드에 걸려도 카드 선택 화면이 덮인 채 남지 않도록 가드보다 먼저 알린다.
        ChallengesViewVisibilityChangedEvent?.Invoke(false);

        if (false == IsVisible || true == bSuppressChallengesReturn) return;

        // 도전과제 창은 로그라이크 모달이라 닫히며 입력 모드를 "시스템이 원하는 상태"(전투 단계면 Gameplay)로 돌려놓는다.
        // ESC 메뉴가 떠 있는 동안은 UI 모드여야 하므로 복귀 전에 다시 맞춘다(원래 모드는 ESC 메뉴가 닫힐 때 OnHide가 복원한다).
        viewCtx?.inputManager?.SetInputMode(EInputMode.UI);

        if (null != escapeMenu)
        {
            // 도전과제 -> ESC 메뉴 복귀 연출 시작 시 Lock (옵션 복귀와 같은 플래그를 쓴다)
            if (true == lockOnTransitionFromOption)
            {
                DispatchInputLock(true);
            }

            if (null == cachedReturnFromChallengesCompleted)
                cachedReturnFromChallengesCompleted = OnReturnFromChallengesCompleted;

            escapeMenu.PlayOpenProduction(cachedReturnFromChallengesCompleted);
        }
    }

    private void OnReturnFromChallengesCompleted()
    {
        if (true == lockOnTransitionFromOption)
        {
            DispatchInputLock(false);
        }

        if (null != escapeMenu)
        {
            escapeMenu.SelectChallengesButton();
        }
    }

    /// <summary>ESC 메뉴가 시스템 경로(Hide · HideImmediately)로 닫힐 때 떠 있는 도전과제 창을 함께 닫는다. 창이 닫히며 ESC 메뉴가 다시 열리지 않게 한다.</summary>
    private void CloseChallengesViewWithoutReturn()
    {
        if (null == roguelikeChallengesView || false == roguelikeChallengesView.IsVisible) return;

        bSuppressChallengesReturn = true;
        roguelikeChallengesView.Hide();
        bSuppressChallengesReturn = false;
    }

    private void DispatchInputLock(bool _isLocked)
    {
        // 같은 상태를 두 번 통지하지 않는다. 중복 잠금은 해제 한 번으로 안 풀리는 사고를,
        // 중복 해제는 다른 시스템의 잠금까지 건드리는 사고를 만든다.
        if (_isLocked == isInputCurrentlyLocked) return;

        isInputCurrentlyLocked = _isLocked;

        if (null != UIInputLockChangedEvent)
        {
            UIInputLockChangedEvent.Invoke(_isLocked);
        }
    }

    /// <summary>
    /// 쥐고 있던 입력 잠금을 반납합니다. 연출이 중간에 교체되어 완료 콜백이 유실되더라도 잠금이
    /// 남지 않도록, 상태가 바뀌는 모든 지점에서 호출합니다. 쥔 것이 없으면 아무 일도 하지 않습니다.
    /// </summary>
    private void ReleaseInputLock()
    {
        DispatchInputLock(false);
    }

    /// <summary>
    /// [로그라이크 전용] 메인메뉴 버튼 문구를 "로비"로 바꾼다(기획서 3-7). 누르면 같은 GoToMainMenuButtonClickedEvent가 나가고,
    /// 로그라이크 시스템이 그 요청을 "포기 → 결과 화면 → 로비"로 처리한다. 본편에서는 호출되지 않는다.
    /// </summary>
    public void SetLobbyMode(bool _bLobbyMode)
    {
        if (null == escapeMenu) escapeMenu = GetComponentInChildren<UI_EscapeMenu>(true);
        escapeMenu?.SetLobbyMode(_bLobbyMode);
    }

    public void OnGoToMainMenuButtonClicked()
    {
        if (true == isClosing || true == isOpeningOption) return;

        HideImmediately();

        if (null != GoToMainMenuButtonClickedEvent)
        {
            GoToMainMenuButtonClickedEvent.Invoke();
        }
    }

    public void OnExitButtonClicked()
    {
        if (true == isClosing || true == isOpeningOption) return;

        HideImmediately();

        if (null != ExitButtonClickedEvent)
        {
            ExitButtonClickedEvent.Invoke();
        }
    }

    public void OnSaveGameButton()
    {
        if (true == isClosing || true == isOpeningOption) return;

        if (null != SaveGameButtonClickedEvent)
        {
            SaveGameButtonClickedEvent.Invoke();
        }
    }
}
