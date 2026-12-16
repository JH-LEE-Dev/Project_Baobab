using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using DG.Tweening;
using PresentationLayer.UISystem;

/// <summary>
/// 튜토리얼 단계별 퀘스트 목표와 가이드를 EscapeMenu 스타일의 분리선 DimBG 및 텍스트 연출로 표시하는 UI 컴포넌트입니다.
/// </summary>
public class UI_TutorialQuest : MonoBehaviour
{
    // 외부 의존성
    [Header("UI References")]
    [SerializeField] private RectTransform bgRoot;
    [SerializeField] private CanvasGroup bgCanvasGroup;
    [SerializeField] private CanvasGroup contentCanvasGroup;
    [SerializeField] private RectTransform textContainer;
    [SerializeField] private TextMeshProUGUI questTitleText;
    [SerializeField] private GameObject questDescRoot;
    [SerializeField] private TextMeshProUGUI questDescText;

    [Header("Text Point Settings")]
    [SerializeField] private RectTransform titleTextPoint;
    [SerializeField] private RectTransform descTextPoint;

    [Header("Background Dim Settings")]
    [SerializeField] private bool useBgFadeIn = true;
    [SerializeField] private bool useBgFadeOut = true;
    [SerializeField] private float bgTargetWidth = 900f;
    [SerializeField] private float bgOpenDuration = 0.35f;
    [SerializeField] private float bgCloseDuration = 0.25f;
    [SerializeField] private Ease bgOpenEase = Ease.OutQuart;
    [SerializeField] private Ease bgCloseEase = Ease.InQuart;
    [SerializeField] private float bgPieceStaggerDelay = 0.04f;

    [Header("Quest Colors")]
    [SerializeField] private Color inProgressColor = Color.white;
    [SerializeField] private Color completedColor = new Color(0.49f, 0.93f, 0.75f, 1f); // #7EEDBE
    [SerializeField] private float colorTransitionDuration = 0.3f;
    [SerializeField] private Ease colorTransitionEase = Ease.OutQuad;

    [Header("Text Scale Animation")]
    [SerializeField] private Vector3 startScale = new Vector3(1.25f, 1.25f, 1f);
    [SerializeField] private Vector3 targetScale = Vector3.one;
    [SerializeField] private float scaleDuration = 0.3f;
    [SerializeField] private Ease scaleEase = Ease.OutBack;

    [Header("Completed Transition Timing")]
    [SerializeField] private float completedHoldDuration = 1.0f;

    [Tooltip("이미 클리어된 퀘스트를 띄울 때, 등장 연출이 끝난 뒤 완료 색상으로 전환하기까지의 대기 시간")]
    [SerializeField] private float preCompletedShowHoldDuration = 0.3f;

    [Header("Completed Text Pop")]
    [SerializeField] private float completedTextPopDuration = 0.3f;
    [SerializeField] private Vector3 completedTextSquashScale = new Vector3(1.12f, 0.88f, 1.0f);
    [SerializeField] private Vector3 completedTextStretchScale = new Vector3(0.96f, 1.08f, 1.0f);

    [Header("Transform Settings")]
    [SerializeField] private float yOffset = 0f;

    [Header("Custom Sequence Settings")]
    [SerializeField] private float customInitialDuration = 2.0f;
    [SerializeField] private float customCompletedHoldDuration = 2.0f;

    // 내부 의존성
    private Vector2 baseAnchoredPosition;

    // 인스펙터에 지정된 기본 Y 오프셋. SetYOffset(지역 해금 연출)으로 바뀐 위치를 일반 퀘스트 표시 때 이 값으로 되돌린다.
    private float defaultYOffset;
    private const float HiddenBGWidth = 0f;
    private const float DefaultBGTargetAlpha = 0.95f;

    // 2·3·4 대지역 기믹 안내 문구 키 (Resources/Localization/TutorialQuestUI.json)
    private const string SporeForestGuideTitleKey = "SporeForestGuide_Title";
    private const string SporeForestGuideDescKey = "SporeForestGuide_Desc";
    private const string StarrootForestGuideTitleKey = "StarrootForestGuide_Title";
    private const string StarrootForestGuideDescKey = "StarrootForestGuide_Desc";
    private const string MagmaForestGuideTitleKey = "MagmaForestGuide_Title";
    private const string MagmaForestGuideDescKey = "MagmaForestGuide_Desc";

    private LocalizationManager localizationManager;
    private Action cachedRefreshLocalizedTexts;

    private TutorialQuestBGPiece[] bgPieces = Array.Empty<TutorialQuestBGPiece>();
    private int activeBGCount = 1;

    private Sequence showSequence;
    private Sequence hideSequence;
    private Sequence stepTransitionSequence;
    private Sequence completedSequence;

    // ESC 일시정지 전용 퇴장 연출. 이 연출은 HideCompletedEvent를 발행하지 않으므로
    // hideSequence(발행 책임이 있는 퇴장 연출)와 반드시 분리해서 들고 있어야 한다.
    // 같은 필드를 공유하면 HasPendingHide()가 이걸 "미발행 퇴장 연출"로 오인해
    // 이벤트를 중복 발행하게 된다.
    private Sequence pauseHideSequence;

    private string pendingNextTitle;
    private string pendingNextDesc;

    private TweenCallback cachedOnShowComplete;
    private TweenCallback cachedOnHideComplete;
    private TweenCallback cachedOnTransitionComplete;
    private TweenCallback cachedOnCompletedHide;
    private TweenCallback cachedOnStepMidpoint;
    private TweenCallback cachedOnTransitionBGCollapse;
    private TweenCallback cachedPlayQuestTextAppearSounds;
    private TweenCallback cachedOnCompleteHideCallback;
    private TweenCallback cachedOnPauseHideComplete;
    private TweenCallback cachedPlayQuestCompletedSound;

    private TutorialStep currentStep;
    private bool bIsShowing = false;

    // ESC 일시정지로 안내 UI가 잠시 내려갔고, 일시정지 해제 시 다시 띄워야 하는지.
    private bool isSuspendedByPause = false;

    // ESC 일시정지 메뉴가 열려 있는지. 연출 시퀀스가 전부 SetUpdate(true)(비스케일 시간)라
    // timeScale이 0이어도 그대로 재생되기 때문에, 일시정지 중에 들어온 스텝 시작/완료를
    // 이 플래그로 걸러 일시정지 메뉴 위에 퀘스트가 튀어나오지 않게 한다.
    private bool bPaused = false;

    // 현재 showSequence가 PlayCustomSequence()로 만들어진 것인지. 이 시퀀스는 등장뿐 아니라
    // "완료 색상 → 유지 → 퇴장"까지 한 덩어리라, 일반 등장 연출과 달리 중간에 죽이면
    // HideCompletedEvent가 유실된다(HasPendingHide() 참고).
    private bool bCustomSequenceRunning = false;
    private string currentQuestTitle;
    private string currentQuestDesc;
    public event Action<TutorialStep> HideCompletedEvent;
    public event Action<TutorialStep> StepTransitionCompletedEvent;

    private sealed class TutorialQuestBGPiece
    {
        public RectTransform rectTransform;
        public Graphic graphic;
        public float targetWidth;
        public float targetAlpha;
        public float delay;
    }

    // 퍼블릭 초기화 및 제어 메서드
    public void Initialize(LocalizationManager _localizationManager)
    {
        InitCachedCallbacks();
        localizationManager = _localizationManager;

        CacheCanvasGroups();
        CacheBGPieces();

        if (null != localizationManager)
        {
            if (null == cachedRefreshLocalizedTexts)
                cachedRefreshLocalizedTexts = RefreshLocalizedTexts;

            localizationManager.OnLanguageChanged -= cachedRefreshLocalizedTexts;
            localizationManager.OnLanguageChanged += cachedRefreshLocalizedTexts;
        }

        ResetQuest();
    }

    public void OnTutorialStepStarted(TutorialStep _step)
    {
        if (_step == currentStep && true == bIsShowing)
            return;

        // 이전 퀘스트의 "완료 색상 전환 → 유지 → 숨김" 연출(PlayCompleteAndHide)이 아직 끝나지 않은 상태로
        // 다음 퀘스트가 시작될 수 있다(예: 피로도가 바닥값에 빠르게 도달해 GoHomeBeforeExhausted가
        // FillOffroadContainer의 숨김 연출보다 먼저 시작하는 경우). 이때 아래 PlayStepTransition()이
        // KillSequences()로 진행 중이던 연출을 죽여버리면 HideCompletedEvent가 영영 발행되지 않아,
        // 이 이벤트에 걸려있는 게임 로직(예: 차량 상호작용 잠금 해제)이 씹힌다.
        // 따라서 다음 퀘스트로 넘어가기 직전에 미완료 숨김 연출을 강제로 즉시 완료 처리해 이벤트가
        // 반드시 발행되도록 보장한다.
        ForceCompletePendingHide();
        ApplyYOffset(defaultYOffset);

        currentStep = _step;

        GetQuestTitleAndDesc(_step, out string _title, out string _desc);

        // ESC 일시정지 중에는 안내 UI를 띄우지 않는다. 연출이 비스케일 시간으로 돌기 때문에
        // 그냥 재생하면 일시정지 메뉴 위로 퀘스트가 튀어나온다. 대신 "일시정지로 내려간 퀘스트"로
        // 기록해두고, 일시정지가 풀릴 때 ResumeQuest()가 정상 등장 연출로 띄운다.
        if (true == bPaused)
        {
            SetQuestContent(_title, _desc);
            isSuspendedByPause = true;

            bIsShowing = false;
            PrepareHiddenState();
            return;
        }

        if (true == bIsShowing)
        {
            PlayStepTransition(_title, _desc);
        }
        else
        {
            SetQuestContent(_title, _desc);
            PlayShowQuest();
        }
    }

    public void OnTutorialStepCompleted(TutorialStep _step)
    {
        switch (_step)
        {
            case TutorialStep.CutTree:
            case TutorialStep.FillOffroadContainer:
            case TutorialStep.GoHomeBeforeExhausted:
            case TutorialStep.PutItemsInLogContainer:
            case TutorialStep.ReceiveMoney:
            case TutorialStep.UpgradeAxe:
            case TutorialStep.StartNewLogging:
            case TutorialStep.SporeForestGuide:
            case TutorialStep.StarrootForestGuide:
            case TutorialStep.MagmaForestGuide:
                if (true == bIsShowing)
                {
                    PlayCompleteAndHide();
                    break;
                }

                // ESC 일시정지로 안내 UI가 내려가 있는 동안 스텝이 완료된 경우. 그대로 두면
                // 일시정지 해제 시 이미 끝난 퀘스트가 다시 떠오르고, 그 퀘스트는 두 번 완료될 일이
                // 없으므로 HideCompletedEvent도 영영 발행되지 않아 상호작용 잠금이 풀리지 않는다.
                if (true == bPaused && true == isSuspendedByPause && _step == currentStep)
                {
                    CancelPauseSuspension();
                    HideCompletedEvent?.Invoke(_step);
                }
                break;
        }
    }

    /// <summary>
    /// 띄우기 전에 이미 클리어된 퀘스트(예: 입장 배너 연출 중 대지역 기믹 발현)를 "등장 → 즉시 완료 → 퇴장"으로 보여준다.
    /// 등장부터 퇴장까지를 completedSequence 하나에 담아, HasPendingHide()/ForceCompletePendingHide()/PauseQuest()가
    /// 일반 완료 연출과 똑같이 이 연출을 "HideCompletedEvent 발행이 남은 연출"로 다루게 한다.
    /// </summary>
    public void OnTutorialStepStartedAsCompleted(TutorialStep _step)
    {
        ForceCompletePendingHide();
        ApplyYOffset(defaultYOffset);

        currentStep = _step;

        // ESC 일시정지 중이면 띄우지 않는다. 이미 끝난 퀘스트라 일시정지 해제 후 복원할 필요도 없다.
        if (true == bPaused)
        {
            CancelPauseSuspension();
            HideCompletedEvent?.Invoke(_step);
            return;
        }

        GetQuestTitleAndDesc(_step, out string _title, out string _desc);

        KillSequences();
        bIsShowing = true;

        SetQuestContent(_title, _desc);

        AssignBGDelays();
        PrepareShowState();

        completedSequence = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);

        // 1. 등장 연출
        AppendShowEffect(completedSequence);

        // 2. 진행색으로 잠깐 보여준 뒤
        completedSequence.AppendInterval(Mathf.Max(0.0f, preCompletedShowHoldDuration));

        // 3. 완료 색상 전환 + Pop + 유지
        completedSequence.AppendCallback(cachedPlayQuestCompletedSound);
        AppendCompletionEffect(completedSequence);

        // 4. 퇴장 (PlayHideQuest의 hideSequence가 끝나며 HideCompletedEvent 발행)
        completedSequence.AppendCallback(cachedOnCompleteHideCallback);
        completedSequence.OnComplete(cachedOnCompletedHide);

        // AppendCompletionEffect(BuildCompletedTextPopTween)가 시퀀스 구성 시점에 텍스트 스케일을 목표값으로 맞춰버린다.
        // 트윈 시작값은 실제 재생 시점에 잡히므로, 등장 스케일 연출이 살아 있도록 시작 스케일로 되돌려 둔다.
        if (null != textContainer)
        {
            textContainer.localScale = startScale;
        }
    }

    /// <summary>
    /// 완료하지 못한 퀘스트를 완료 연출 없이 퇴장 연출로 내린다(대지역 기믹 안내를 깨지 못한 채 원정이 끝난 경우).
    /// 다른 퀘스트가 떠 있거나 이미 내려가는 중이면 건드리지 않는다.
    /// </summary>
    public void HideQuestWithoutCompletion(TutorialStep _step)
    {
        if (_step != currentStep)
            return;

        // ESC 일시정지로 내려가 있는 동안이면 일시정지 해제 때 다시 떠오르지 않게만 한다.
        if (true == bPaused && true == isSuspendedByPause)
        {
            CancelPauseSuspension();
            return;
        }

        if (true == HasPendingHide())
            return;

        PlayHideQuest();
    }

    public void SetPauseState(bool _isPaused)
    {
        if (true == _isPaused)
        {
            PauseQuest();
        }
        else
        {
            ResumeQuest();
        }
    }

    /// <summary>
    /// ESC 일시정지 진입. 진행 중이던 연출을 그냥 Kill()하면 그 연출 끝에 걸려 있는
    /// HideCompletedEvent / StepTransitionCompletedEvent가 유실되는데, 이 이벤트로만 풀리는 게임
    /// 로직(OffroadContainer/OffroadVehicle 상호작용 잠금 해제, 다음 튜토리얼 스텝 시작)이 있어
    /// 튜토리얼이 영구히 진행 불가 상태가 된다. 따라서 죽이기 전에 반드시 논리적으로 확정한다.
    /// </summary>
    private void PauseQuest()
    {
        if (true == bPaused)
            return;

        bPaused = true;

        // 죽이기 전에 무엇이 진행 중이었는지 먼저 기록해둔다.
        bool _hasPendingTransition = null != stepTransitionSequence && stepTransitionSequence.IsActive();
        bool _hasPendingHide = HasPendingHide();
        bool _bWasShowing = bIsShowing;
        TutorialStep _pendingStep = currentStep;

        // 전환 연출은 중간 지점(OnStepMidpoint)에서야 다음 퀘스트 텍스트로 교체된다. 그 전에 끊기면
        // 이미 완료된 이전 퀘스트 문구가 currentQuestTitle에 남아 복원 시 되살아나므로 여기서 확정한다.
        if (true == _hasPendingTransition)
        {
            SetQuestContent(pendingNextTitle, pendingNextDesc);
        }

        KillSequences();

        // 완료(초록색) 연출 중이었다면 그 퀘스트는 이미 끝난 것이므로 복원 대상이 아니다.
        isSuspendedByPause = _bWasShowing && false == _hasPendingHide;
        bIsShowing = false;

        if (true == _bWasShowing || true == _hasPendingHide)
        {
            pauseHideSequence = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
            AppendHideEffect(pauseHideSequence, 0f);
            pauseHideSequence.OnComplete(cachedOnPauseHideComplete);
        }

        // 이벤트는 내부 상태를 전부 정리한 뒤 맨 마지막에 발행한다. 구독자(TutorialSystem)가 그 자리에서
        // 곧바로 다음 스텝을 시작해 OnTutorialStepStarted로 재진입할 수 있는데, 그때 세워지는
        // currentStep/currentQuestTitle/isSuspendedByPause를 이 메서드가 나중에 덮어써서는 안 된다.
        if (true == _hasPendingTransition)
        {
            StepTransitionCompletedEvent?.Invoke(_pendingStep);
        }

        if (true == _hasPendingHide)
        {
            HideCompletedEvent?.Invoke(_pendingStep);
        }
    }

    /// <summary>
    /// ESC 일시정지 해제. 일시정지 때문에 내려간 퀘스트가 있을 때만 다시 띄운다.
    /// </summary>
    private void ResumeQuest()
    {
        bPaused = false;

        if (false == isSuspendedByPause)
            return;

        isSuspendedByPause = false;

        if (false == string.IsNullOrEmpty(currentQuestTitle))
        {
            SetQuestContent(currentQuestTitle, currentQuestDesc);
        }
        else
        {
            GetQuestTitleAndDesc(currentStep, out string _title, out string _desc);
            SetQuestContent(_title, _desc);
        }

        PlayShowQuest();
    }

    /// <summary>
    /// 일시정지로 내려간 퀘스트의 복원을 취소한다(그 퀘스트가 일시정지 도중 완료된 경우).
    /// </summary>
    private void CancelPauseSuspension()
    {
        KillSequences();

        isSuspendedByPause = false;
        currentQuestTitle = null;
        currentQuestDesc = null;

        bIsShowing = false;
        PrepareHiddenState();
    }

    public void ResetQuest()
    {
        KillSequences();

        // 메인 메뉴 이동/씬 리셋은 일시정지 상태에서 들어올 수 있는데 그 경로엔
        // SetPauseState(false)가 없다. 여기서 일시정지 플래그까지 확실히 내려야
        // 다음 세션에서 퀘스트가 계속 숨겨진 상태로 남지 않는다.
        bPaused = false;
        isSuspendedByPause = false;
        currentQuestTitle = null;
        currentQuestDesc = null;

        bIsShowing = false;
        PrepareHiddenState();
    }

    public void SetYOffset(float _newYOffset)
    {
        ApplyYOffset(_newYOffset);
    }

    private void ApplyYOffset(float _yOffset)
    {
        yOffset = _yOffset;
        RectTransform _rect = GetComponent<RectTransform>();
        if (null != _rect)
        {
            Vector2 _pos = baseAnchoredPosition;
            _pos.y += _yOffset;
            _rect.anchoredPosition = _pos;
        }
    }

    public void RefreshLocalizedTexts()
    {
        // 숨어 있어도 텍스트 컴포넌트에는 이전 언어의 문구가 그대로 남아 있다. 이 UI는 알파만
        // 0으로 내려 감추므로 오브젝트가 계속 활성이고, 언어를 바꾸면 FontLocalizer가 폰트부터
        // 교체해(LocalizationManager.SetLanguage) 그 폰트로 옛 문구를 한 번 다시 조판하게 된다.
        // 새 폰트에 없는 글자면 TMP가 글리프 누락 경고를 남기고 □로 그린다.
        // (언어 선택은 ESC 메뉴에서 하므로 튜토리얼 중이라면 거의 항상 이 경로로 들어온다)
        //
        // 단, 일시정지로 잠시 내려간 퀘스트(isSuspendedByPause)는 예외다. 복원할 내용이
        // 살아 있는 상태이므로 지우는 대신 아래에서 바꾼 언어로 다시 채운다.
        if (false == bIsShowing && false == isSuspendedByPause)
        {
            ClearQuestTexts();
            return;
        }

        GetQuestTitleAndDesc(currentStep, out string _title, out string _desc);
        SetQuestContent(_title, _desc);
    }

    /// <summary>
    /// 숨은 상태에서 들고 있던 문구를 버립니다. 다음에 다시 띄울 때 현재 언어로 새로 채워집니다.
    ///
    /// 캐시(currentQuestTitle/Desc)까지 비우는 이유: 일시정지 복원(ResumeQuest)이 캐시가 있으면
    /// 그대로 되살리기 때문에, 남겨두면 일시정지 중에 언어를 바꿔도 이전 언어 문구가 돌아옵니다.
    /// 비워두면 currentStep으로 다시 조회해 바뀐 언어가 반영됩니다.
    /// </summary>
    private void ClearQuestTexts()
    {
        currentQuestTitle = null;
        currentQuestDesc = null;

        if (null != questTitleText) questTitleText.text = string.Empty;
        if (null != questDescText) questDescText.text = string.Empty;
    }

    public void PlayCustomSequence(string _title, string _desc = "", float _initialDuration = -1f, float _completedHoldDuration = -1f)
    {
        ForceCompletePendingHide();

        KillSequences();
        bIsShowing = true;

        // KillSequences()가 이 플래그를 내리므로 반드시 그 뒤에 세운다.
        bCustomSequenceRunning = true;

        SetQuestContent(_title, _desc);

        AssignBGDelays();
        PrepareShowState();

        showSequence = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);

        // 1. 등장 연출
        AppendShowEffect(showSequence);

        // 2. 초기 텍스트(진행색) 상태 유지
        float _initialHold = 0f <= _initialDuration ? _initialDuration : Mathf.Max(0.0f, customInitialDuration);
        showSequence.AppendInterval(_initialHold);

        // 3. 완료 색상(녹색) 전환 및 Pop 효과 재생
        showSequence.AppendCallback(PlayQuestCompletedSound);
        AppendCompletionEffect(showSequence);

        // 4. 완료 상태 추가 대기
        float _customHold = 0f <= _completedHoldDuration ? _completedHoldDuration : Mathf.Max(0.0f, customCompletedHoldDuration);
        showSequence.AppendInterval(_customHold);

        // 5. 대기가 끝난 직후 퇴장 연출(PlayHideQuest) 이어서 재생
        showSequence.OnComplete(cachedOnCompleteHideCallback);
    }

    private void PlayShowQuest()
    {
        KillSequences();
        bIsShowing = true;

        AssignBGDelays();
        PrepareShowState();

        showSequence = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);

        AppendShowEffect(showSequence);

        showSequence.OnComplete(cachedOnShowComplete);
    }

    private void AppendShowEffect(Sequence _seq)
    {
        // 1. DimBG 확장 연출
        if (0 < bgPieces.Length)
        {
            SetCanvasGroupAlpha(bgCanvasGroup, 1f);
            InsertBGOpenTweens(_seq);
        }
        else if (null != bgRoot)
        {
            _seq.Append(DOTween.To(GetBGWidth, SetBGWidth, bgTargetWidth, bgOpenDuration).SetEase(bgOpenEase));
            if (null != bgCanvasGroup && true == useBgFadeIn)
            {
                _seq.Join(bgCanvasGroup.DOFade(1f, bgOpenDuration).SetEase(bgOpenEase));
            }
        }

        // 2. 텍스트 컨텐츠 스케일 & 페이드 등장 연출
        float _contentStartTime = 0.05f;

        if (null != contentCanvasGroup)
        {
            _seq.Insert(_contentStartTime, contentCanvasGroup.DOFade(1f, scaleDuration).SetEase(Ease.OutQuad));
        }

        if (null != textContainer)
        {
            _seq.Insert(_contentStartTime, textContainer.DOScale(targetScale, scaleDuration).SetEase(scaleEase));
        }

        _seq.InsertCallback(_contentStartTime, cachedPlayQuestTextAppearSounds);
    }

    private void PlayHideQuest()
    {
        if (false == bIsShowing)
            return;

        KillSequences();
        bIsShowing = false;

        hideSequence = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);

        AppendHideEffect(hideSequence, 0f);

        hideSequence.OnComplete(cachedOnHideComplete);
    }

    private void AppendHideEffect(Sequence _seq, float _startOffset)
    {
        // 1. 텍스트 컨텐츠 스케일 & 페이드아웃 선행 연출
        float _textHideDuration = scaleDuration;

        if (null != contentCanvasGroup)
        {
            _seq.Insert(_startOffset, contentCanvasGroup.DOFade(0f, _textHideDuration).SetEase(Ease.InQuad));
        }

        if (null != textContainer)
        {
            _seq.Insert(_startOffset, textContainer.DOScale(startScale, _textHideDuration).SetEase(Ease.InBack));
        }

        // 2. DimBG 축소 및 페이드 역재생 연출 (글자가 완전히 사라진 후 시작)
        float _bgHideStartTime = _startOffset + _textHideDuration;

        if (0 < bgPieces.Length)
        {
            AssignBGCloseDelays();
            InsertBGCloseTweens(_seq, _bgHideStartTime);
        }
        else if (null != bgRoot)
        {
            _seq.Insert(_bgHideStartTime, DOTween.To(GetBGWidth, SetBGWidth, HiddenBGWidth, bgCloseDuration).SetEase(bgCloseEase));
            if (null != bgCanvasGroup && true == useBgFadeOut)
            {
                _seq.Insert(_bgHideStartTime, bgCanvasGroup.DOFade(0f, bgCloseDuration).SetEase(bgCloseEase));
            }
        }
    }

    private void PlayStepTransition(string _nextTitle, string _nextDesc)
    {
        pendingNextTitle = _nextTitle;
        pendingNextDesc = _nextDesc;

        KillSequences();
        bIsShowing = true;

        PlayQuestCompletedSound();

        stepTransitionSequence = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);

        EnsureBGReachedTarget(stepTransitionSequence);
        AppendCompletionEffect(stepTransitionSequence);
        AppendFadeOutEffect(stepTransitionSequence);
        AppendNextQuestAppearEffect(stepTransitionSequence);

        stepTransitionSequence.OnComplete(cachedOnTransitionComplete);
    }

    private void AppendCompletionEffect(Sequence _seq)
    {
        if (null != questTitleText)
        {
            // Inline colors override vertex colors. Clear them before the whole title turns green.
            if (questTitleText.text.Contains("<COLOR="))
                questTitleText.text = System.Text.RegularExpressions.Regex.Replace(questTitleText.text, @"</?COLOR(?:=[^>]+)?>", string.Empty);
            _seq.Append(questTitleText.DOColor(completedColor, colorTransitionDuration).SetEase(colorTransitionEase));
        }
        else
        {
            _seq.AppendInterval(colorTransitionDuration);
        }

        Tween _completedTextPopTween = BuildCompletedTextPopTween();
        if (null != _completedTextPopTween)
            _seq.Join(_completedTextPopTween);

        float _holdTime = Mathf.Max(0.1f, completedHoldDuration);
        _seq.AppendInterval(_holdTime);
    }

    private void AppendFadeOutEffect(Sequence _seq)
    {
        if (null != contentCanvasGroup)
        {
            _seq.Append(contentCanvasGroup.DOFade(0f, 0.12f).SetEase(Ease.InQuad));
        }
    }

    private void AppendNextQuestAppearEffect(Sequence _seq)
    {
        _seq.AppendCallback(cachedOnStepMidpoint);

        if (null != contentCanvasGroup)
        {
            _seq.Append(contentCanvasGroup.DOFade(1f, scaleDuration).SetEase(Ease.OutQuad));
        }

        if (null != textContainer)
        {
            if (null != contentCanvasGroup)
            {
                _seq.Join(textContainer.DOScale(targetScale, scaleDuration).SetEase(scaleEase));
            }
            else
            {
                _seq.Append(textContainer.DOScale(targetScale, scaleDuration).SetEase(scaleEase));
            }
        }
    }

    /// <summary>
    /// 현재 퀘스트를 완료 색상으로 전환하고 유지시간 대기 후 DimBG를 퇴장시킵니다.
    /// </summary>
    private void PlayCompleteAndHide()
    {
        KillSequences();

        PlayQuestCompletedSound();

        completedSequence = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);

        EnsureBGReachedTarget(completedSequence);
        AppendCompletionEffect(completedSequence);

        completedSequence.AppendCallback(cachedOnCompleteHideCallback);
        completedSequence.OnComplete(cachedOnCompletedHide);
    }

    private Tween BuildCompletedTextPopTween()
    {
        if (null == textContainer)
            return null;

        float _duration = Mathf.Max(0.0f, completedTextPopDuration);
        textContainer.localScale = targetScale;

        if (0.0f >= _duration)
            return null;

        Vector3 _squashScale = Vector3.Scale(targetScale, completedTextSquashScale);
        Vector3 _stretchScale = Vector3.Scale(targetScale, completedTextStretchScale);

        return DOTween.Sequence()
            .Append(textContainer.DOScale(_squashScale, _duration * 0.28f).SetEase(Ease.OutQuad))
            .Append(textContainer.DOScale(_stretchScale, _duration * 0.30f).SetEase(Ease.InOutQuad))
            .Append(textContainer.DOScale(targetScale, _duration * 0.42f).SetEase(Ease.OutBack));
    }

    private void PlayQuestTextAppearSounds()
    {
        Sound.PlayUI(SoundID.MainMenuButtonAppearStart00);
        Sound.PlayUI(SoundID.MainMenuDot02);
    }

    private void PlayQuestCompletedSound()
    {
        Sound.PlayUI(SoundID.AbilityUpgradeFailed);
    }

    private void SetQuestContent(string _title, string _desc)
    {
        currentQuestTitle = _title;
        currentQuestDesc = _desc;

        if (null != questTitleText)
        {
            questTitleText.text = _title;
            questTitleText.color = inProgressColor;
        }

        bool _hasDesc = false == string.IsNullOrEmpty(_desc);
        if (null != questDescRoot)
        {
            questDescRoot.SetActive(_hasDesc);
        }

        if (null != questDescText && _hasDesc)
        {
            questDescText.text = _desc;
        }

        activeBGCount = _hasDesc ? Mathf.Min(2, bgPieces.Length) : Mathf.Min(1, bgPieces.Length);
    }

    private void PrepareShowState()
    {
        if (0 < bgPieces.Length)
        {
            for (int i = 0; i < bgPieces.Length; i++)
            {
                SetBGPieceWidth(bgPieces[i], HiddenBGWidth);
                if (i < activeBGCount)
                {
                    SetGraphicAlpha(bgPieces[i].graphic, useBgFadeIn ? 0f : bgPieces[i].targetAlpha);
                }
                else
                {
                    SetGraphicAlpha(bgPieces[i].graphic, 0f);
                }
            }
        }
        else if (null != bgRoot)
        {
            SetBGWidth(HiddenBGWidth);
        }

        SetCanvasGroupAlpha(bgCanvasGroup, useBgFadeIn ? 0f : 1f);
        SetCanvasGroupAlpha(contentCanvasGroup, 0f);

        if (null != textContainer)
        {
            textContainer.localScale = startScale;
        }

        if (null != questTitleText)
        {
            questTitleText.color = inProgressColor;
        }
    }

    private void PrepareHiddenState()
    {
        if (0 < bgPieces.Length)
        {
            for (int i = 0; i < bgPieces.Length; i++)
            {
                SetBGPieceWidth(bgPieces[i], HiddenBGWidth);
                SetGraphicAlpha(bgPieces[i].graphic, 0f);
            }
        }
        else if (null != bgRoot)
        {
            SetBGWidth(HiddenBGWidth);
        }

        SetCanvasGroupAlpha(bgCanvasGroup, 0f);
        SetCanvasGroupAlpha(contentCanvasGroup, 0f);

        if (null != questDescRoot)
        {
            questDescRoot.SetActive(false);
        }
    }

    private void InsertBGOpenTweens(Sequence _seq)
    {
        if (useBgFadeIn)
        {
            _seq.Insert(0f, DOTween.To(
                GetBGPiecesAlpha,
                SetBGPiecesAlpha,
                1f,
                bgOpenDuration).SetEase(Ease.Linear));
        }

        int _count = Mathf.Clamp(activeBGCount, 1, bgPieces.Length);
        for (int i = 0; i < _count; i++)
        {
            TutorialQuestBGPiece _piece = bgPieces[i];
            float _width = 0f < bgTargetWidth ? bgTargetWidth : _piece.targetWidth;

            _seq.Insert(_piece.delay, DOTween.To(
                () => GetBGPieceWidth(_piece),
                w => SetBGPieceWidth(_piece, w),
                _width,
                bgOpenDuration).SetEase(bgOpenEase));
        }

        for (int i = _count; i < bgPieces.Length; i++)
        {
            SetBGPieceWidth(bgPieces[i], HiddenBGWidth);
            SetGraphicAlpha(bgPieces[i].graphic, 0f);
        }
    }

    private void InsertBGCloseTweens(Sequence _seq, float _startOffset)
    {
        if (useBgFadeOut)
        {
            _seq.Insert(_startOffset, DOTween.To(
                GetBGPiecesAlpha,
                SetBGPiecesAlpha,
                0f,
                bgCloseDuration).SetEase(Ease.Linear));
        }

        int _count = Mathf.Clamp(activeBGCount, 1, bgPieces.Length);
        for (int i = 0; i < _count; i++)
        {
            TutorialQuestBGPiece _piece = bgPieces[i];
            float _pieceTime = _startOffset + _piece.delay;

            _seq.Insert(_pieceTime, DOTween.To(
                () => GetBGPieceWidth(_piece),
                w => SetBGPieceWidth(_piece, w),
                HiddenBGWidth,
                bgCloseDuration).SetEase(bgCloseEase));
        }
    }

    /// <summary>
    /// 퀘스트 등장 연출 도중 완료되거나 스텝이 전환될 때,
    /// 배경 알파와 너비가 중간에서 멈추지 않고 목표 수치까지 부드럽게 완주하도록 보장합니다.
    /// </summary>
    private void EnsureBGReachedTarget(Sequence _seq)
    {
        if (null == _seq) return;

        if (0 < bgPieces.Length)
        {
            SetCanvasGroupAlpha(bgCanvasGroup, 1f);

            float _currentAlpha = GetBGPiecesAlpha();
            float _remainingAlpha = Mathf.Max(0f, 1f - _currentAlpha);
            float _alphaDuration = 0.001f < _remainingAlpha
                ? Mathf.Max(0.05f, _remainingAlpha * bgOpenDuration)
                : 0f;

            if (0.001f < _remainingAlpha)
            {
                _seq.Insert(0f, DOTween.To(
                    GetBGPiecesAlpha,
                    SetBGPiecesAlpha,
                    1f,
                    _alphaDuration).SetEase(Ease.Linear));
            }
            else
            {
                SetBGPiecesAlpha(1f);
            }

            int _count = Mathf.Clamp(activeBGCount, 1, bgPieces.Length);
            for (int i = 0; _count > i; i++)
            {
                TutorialQuestBGPiece _piece = bgPieces[i];
                if (null == _piece) continue;

                float _targetW = 0f < bgTargetWidth ? bgTargetWidth : _piece.targetWidth;
                float _currentW = GetBGPieceWidth(_piece);
                if (_targetW > _currentW + 1f)
                {
                    float _remainingRatio = Mathf.Clamp01((_targetW - _currentW) / Mathf.Max(_targetW, 1f));
                    float _wDuration = Mathf.Max(0.05f, _remainingRatio * bgOpenDuration);

                    _seq.Insert(0f, DOTween.To(
                        () => GetBGPieceWidth(_piece),
                        w => SetBGPieceWidth(_piece, w),
                        _targetW,
                        _wDuration).SetEase(bgOpenEase));
                }
                else
                {
                    SetBGPieceWidth(_piece, _targetW);
                }
            }

            for (int i = _count; bgPieces.Length > i; i++)
            {
                SetBGPieceWidth(bgPieces[i], HiddenBGWidth);
                SetGraphicAlpha(bgPieces[i].graphic, 0f);
            }
        }
        else if (null != bgRoot)
        {
            float _currentW = GetBGWidth();
            if (bgTargetWidth > _currentW + 1f)
            {
                float _remainingRatio = Mathf.Clamp01((bgTargetWidth - _currentW) / Mathf.Max(bgTargetWidth, 1f));
                float _wDuration = Mathf.Max(0.05f, _remainingRatio * bgOpenDuration);
                _seq.Insert(0f, DOTween.To(GetBGWidth, SetBGWidth, bgTargetWidth, _wDuration).SetEase(bgOpenEase));
            }
            else
            {
                SetBGWidth(bgTargetWidth);
            }

            if (null != bgCanvasGroup)
            {
                float _cgAlpha = bgCanvasGroup.alpha;
                if (0.999f > _cgAlpha)
                {
                    float _cgDuration = Mathf.Max(0.05f, (1f - _cgAlpha) * bgOpenDuration);
                    _seq.Insert(0f, bgCanvasGroup.DOFade(1f, _cgDuration).SetEase(bgOpenEase));
                }
                else
                {
                    bgCanvasGroup.alpha = 1f;
                }
            }
        }
    }

    private void AssignBGDelays()
    {
        if (0 >= bgPieces.Length) return;

        for (int i = 0; i < bgPieces.Length; i++)
        {
            bgPieces[i].delay = i * bgPieceStaggerDelay;
        }
    }

    private void AssignBGCloseDelays()
    {
        if (0 >= bgPieces.Length) return;

        int _count = Mathf.Clamp(activeBGCount, 1, bgPieces.Length);
        for (int i = 0; i < _count; i++)
        {
            bgPieces[i].delay = (_count - 1 - i) * bgPieceStaggerDelay;
        }
    }

    private void CacheCanvasGroups()
    {
        if (null != bgRoot && null == bgCanvasGroup)
        {
            bgCanvasGroup = bgRoot.GetComponent<CanvasGroup>();
            if (null == bgCanvasGroup)
                bgCanvasGroup = bgRoot.gameObject.AddComponent<CanvasGroup>();
        }

        if (null != textContainer && null == contentCanvasGroup)
        {
            contentCanvasGroup = textContainer.GetComponent<CanvasGroup>();
            if (null == contentCanvasGroup)
                contentCanvasGroup = textContainer.gameObject.AddComponent<CanvasGroup>();
        }
    }

    private void CacheBGPieces()
    {
        bgPieces = Array.Empty<TutorialQuestBGPiece>();
        if (null == bgRoot) return;

        RectTransform[] _rects = bgRoot.GetComponentsInChildren<RectTransform>(true);
        List<TutorialQuestBGPiece> _list = new List<TutorialQuestBGPiece>(8);

        for (int i = 0; i < _rects.Length; i++)
        {
            RectTransform _rect = _rects[i];
            if (_rect == bgRoot || false == _rect.name.StartsWith("BG_", StringComparison.Ordinal))
                continue;

            Graphic _graphic = _rect.GetComponent<Graphic>();
            if (null == _graphic) continue;

            _list.Add(new TutorialQuestBGPiece
            {
                rectTransform = _rect,
                graphic = _graphic,
                targetWidth = 0f < _rect.rect.width ? _rect.rect.width : bgTargetWidth,
                targetAlpha = DefaultBGTargetAlpha
            });
        }

        // Y 좌표 내림차순 (상단 -> 하단) 정렬
        _list.Sort((left, right) =>
        {
            if (null == left?.rectTransform || null == right?.rectTransform) return 0;
            int _yComp = right.rectTransform.anchoredPosition.y.CompareTo(left.rectTransform.anchoredPosition.y);
            if (0 != _yComp) return _yComp;
            return string.CompareOrdinal(left.rectTransform.name, right.rectTransform.name);
        });

        bgPieces = _list.ToArray();

        if (0 < bgPieces.Length && 0f >= bgTargetWidth)
        {
            bgTargetWidth = bgPieces[0].targetWidth;
        }
        else if (null != bgRoot && 0f >= bgTargetWidth)
        {
            bgTargetWidth = bgRoot.rect.width;
        }
    }

    private float GetBGPieceWidth(TutorialQuestBGPiece _piece)
    {
        return null != _piece?.rectTransform ? _piece.rectTransform.rect.width : 0f;
    }

    private void SetBGPieceWidth(TutorialQuestBGPiece _piece, float _width)
    {
        if (null != _piece?.rectTransform)
        {
            _piece.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, _width);
        }
    }

    private float GetBGPiecesAlpha()
    {
        if (0 >= bgPieces.Length || null == bgPieces[0].graphic) return 0f;
        float _targetAlpha = Mathf.Max(bgPieces[0].targetAlpha, 0.0001f);
        return Mathf.Clamp01(bgPieces[0].graphic.color.a / _targetAlpha);
    }

    private void SetBGPiecesAlpha(float _ratio)
    {
        int _count = Mathf.Clamp(activeBGCount, 1, bgPieces.Length);
        for (int i = 0; i < _count; i++)
        {
            SetGraphicAlpha(bgPieces[i].graphic, bgPieces[i].targetAlpha * _ratio);
        }
        for (int i = _count; i < bgPieces.Length; i++)
        {
            SetGraphicAlpha(bgPieces[i].graphic, 0f);
        }
    }

    private void SetGraphicAlpha(Graphic _graphic, float _alpha)
    {
        if (null == _graphic) return;
        Color _c = _graphic.color;
        _c.a = _alpha;
        _graphic.color = _c;
    }

    private float GetBGWidth()
    {
        return null != bgRoot ? bgRoot.rect.width : 0f;
    }

    private void SetBGWidth(float _width)
    {
        if (null != bgRoot)
        {
            bgRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, _width);
        }
    }

    private void SetCanvasGroupAlpha(CanvasGroup _cg, float _alpha)
    {
        if (null != _cg) _cg.alpha = _alpha;
    }

    private void OnCompleteHideCallback()
    {
        PlayHideQuest();
    }

    /// <summary>
    /// PlayCompleteAndHide()로 시작된 "완료 후 숨김" 연출이 completedSequence(완료 색상/유지) 또는
    /// hideSequence(퇴장 애니메이션) 단계에서 아직 끝나지 않았다면, 남은 연출을 건너뛰고 즉시 숨김
    /// 상태로 확정한 뒤 HideCompletedEvent를 발행한다. 이 이벤트를 구독해 게임 로직을 진행시키는
    /// 쪽(예: 상호작용 잠금 해제)이 다음 퀘스트 시작 타이밍과 무관하게 항상 신호를 받도록 보장하기 위함.
    /// </summary>
    private void ForceCompletePendingHide()
    {
        if (false == HasPendingHide())
            return;

        TutorialStep _hidingStep = currentStep;

        KillSequences();
        bIsShowing = false;
        PrepareHiddenState();

        HideCompletedEvent?.Invoke(_hidingStep);
    }

    /// <summary>
    /// 끝까지 재생돼야 HideCompletedEvent가 발행되는 연출이 진행 중인지.
    /// pauseHideSequence는 이벤트를 발행하지 않는 일시정지 전용 퇴장 연출이라 포함하지 않는다.
    /// </summary>
    private bool HasPendingHide()
    {
        if (null != completedSequence && completedSequence.IsActive())
            return true;

        if (null != hideSequence && hideSequence.IsActive())
            return true;

        // PlayCustomSequence()의 showSequence는 등장부터 퇴장까지 한 시퀀스에 담겨 있어,
        // 일반 등장 연출과 달리 끝까지 가야 HideCompletedEvent가 발행된다.
        if (true == bCustomSequenceRunning && null != showSequence && showSequence.IsActive())
            return true;

        return false;
    }

    private void KillSequences()
    {
        // showSequence의 "커스텀 연출 여부"는 그 시퀀스의 수명과 함께 끝난다.
        bCustomSequenceRunning = false;

        if (null != pauseHideSequence && pauseHideSequence.IsActive())
        {
            pauseHideSequence.Kill();
        }
        pauseHideSequence = null;

        if (null != stepTransitionSequence && stepTransitionSequence.IsActive())
        {
            stepTransitionSequence.Kill();
            stepTransitionSequence = null;
        }

        if (null != showSequence && showSequence.IsActive())
        {
            showSequence.Kill();
            showSequence = null;
        }

        if (null != hideSequence && hideSequence.IsActive())
        {
            hideSequence.Kill();
            hideSequence = null;
        }

        if (null != completedSequence && completedSequence.IsActive())
        {
            completedSequence.Kill();
            completedSequence = null;
        }
    }

    private string GetCutTreeTitle()
    {
        if (null != localizationManager)
        {
            string _text = localizationManager.GetText("CutTree_Title");
            if (false == string.IsNullOrEmpty(_text)) return _text;
        }
        return "나무를 벌목하세요";
    }

    private string GetFillContainerTitle()
    {
        if (null != localizationManager)
        {
            string _text = localizationManager.GetText("FillOffroadContainer_Title");
            if (false == string.IsNullOrEmpty(_text)) return _text;
        }
        return "마을로 가져갈 원목을 <COLOR=8bbeff>운반 상자</COLOR>에 넣으세요!";
    }

    private string GetFillContainerDesc()
    {
        if (null != localizationManager)
        {
            string _text = localizationManager.GetText("FillOffroadContainer_Desc");
            if (false == string.IsNullOrEmpty(_text)) return _text;
        }
        return "넣지 않은 원목은 숲을 떠날 때 사라집니다.";
    }

    private string GetGoHomeTitle()
    {
        if (null != localizationManager)
        {
            string _text = localizationManager.GetText("GoHomeBeforeExhausted_Title");
            if (false == string.IsNullOrEmpty(_text)) return _text;
        }
        return "탈진하기 전에 마을로 돌아가세요!";
    }

    private string GetPutItemsTitle()
    {
        if (null != localizationManager)
        {
            string _text = localizationManager.GetText("PutItemsInLogContainer_Title");
            if (false == string.IsNullOrEmpty(_text)) return _text;
        }
        return "가져온 원목을 <COLOR=8bbeff>제재소 원목 보관함</COLOR>에 넣으세요";
    }

    private string GetReceiveMoneyTitle()
    {
        if (null != localizationManager)
        {
            string _text = localizationManager.GetText("ReceiveMoney_Title");
            if (false == string.IsNullOrEmpty(_text)) return _text;
        }
        return "정산된 금액을 받아 가세요!";
    }

    private string GetUpgradeAxeTitle()
    {
        if (null != localizationManager)
        {
            string _text = localizationManager.GetText("UpgradeAxe_Title");
            if (false == string.IsNullOrEmpty(_text)) return _text;
        }
        return "도끼를 강화하세요.";
    }

    private string GetStartNewLoggingTitle()
    {
        if (null != localizationManager)
        {
            string _text = localizationManager.GetText("StartNewLogging_Title");
            if (false == string.IsNullOrEmpty(_text)) return _text;
        }
        return "새로운 벌목을 시작하세요!";
    }

    // 대지역 기믹 안내 문구 조회. 키가 없거나 비어 있으면 한국어 원문으로 대체한다.
    private string GetLocalizedOrFallback(string _key, string _fallback)
    {
        if (null != localizationManager)
        {
            string _text = localizationManager.GetText(_key);
            if (false == string.IsNullOrEmpty(_text)) return _text;
        }
        return _fallback;
    }

    private void GetQuestTitleAndDesc(TutorialStep _step, out string _title, out string _desc)
    {
        switch (_step)
        {
            case TutorialStep.CutTree:
                _title = GetCutTreeTitle();
                _desc = string.Empty;
                break;
            case TutorialStep.FillOffroadContainer:
                _title = GetFillContainerTitle();
                _desc = GetFillContainerDesc();
                break;
            case TutorialStep.GoHomeBeforeExhausted:
                _title = GetGoHomeTitle();
                _desc = string.Empty;
                break;
            case TutorialStep.PutItemsInLogContainer:
                _title = GetPutItemsTitle();
                _desc = string.Empty;
                break;
            case TutorialStep.ReceiveMoney:
                _title = GetReceiveMoneyTitle();
                _desc = string.Empty;
                break;
            case TutorialStep.UpgradeAxe:
                _title = GetUpgradeAxeTitle();
                _desc = string.Empty;
                break;
            case TutorialStep.StartNewLogging:
                _title = GetStartNewLoggingTitle();
                _desc = string.Empty;
                break;
            case TutorialStep.SporeForestGuide:
                _title = GetLocalizedOrFallback(SporeForestGuideTitleKey, "<COLOR=ff5d8f>포자막</COLOR>을 제거하고 나무를 벌목하세요!");
                _desc = GetLocalizedOrFallback(SporeForestGuideDescKey, "포자막은 계속 회복됩니다!");
                break;
            case TutorialStep.StarrootForestGuide:
                _title = GetLocalizedOrFallback(StarrootForestGuideTitleKey, "같은 별자리의 <COLOR=ff5d8f>별 고리 나무</COLOR>를 모두 베면 <COLOR=ff5d8f>별자리 발현</COLOR>이 일어납니다!");
                _desc = GetLocalizedOrFallback(StarrootForestGuideDescKey, "별자리 발현은 나무의 방어막을 해제합니다.");
                break;
            case TutorialStep.MagmaForestGuide:
                _title = GetLocalizedOrFallback(MagmaForestGuideTitleKey, "<COLOR=ff5d8f>불씨</COLOR>를 획득하면 <COLOR=ff5d8f>과열</COLOR>을 얻을 수 있습니다.");
                _desc = GetLocalizedOrFallback(MagmaForestGuideDescKey, "과열 수치에 따라 강해질 수 있습니다!");
                break;
            default:
                _title = string.Empty;
                _desc = string.Empty;
                break;
        }
    }

    // 유니티 이벤트 함수
    private void Awake()
    {
        defaultYOffset = yOffset;

        RectTransform _rect = GetComponent<RectTransform>();
        if (null != _rect)
        {
            baseAnchoredPosition = _rect.anchoredPosition;
            Vector2 _pos = baseAnchoredPosition;
            _pos.y += yOffset;
            _rect.anchoredPosition = _pos;
        }

        if (null != titleTextPoint && null != questTitleText)
        {
            questTitleText.rectTransform.position = titleTextPoint.position;
        }

        if (null != descTextPoint && null != questDescRoot)
        {
            RectTransform _descRect = questDescRoot.GetComponent<RectTransform>();
            if (null != _descRect)
            {
                _descRect.position = descTextPoint.position;
            }
        }

        InitCachedCallbacks();
        CacheCanvasGroups();
        CacheBGPieces();
    }

    private void InitCachedCallbacks()
    {
        if (null != cachedOnShowComplete) return; // 중복 초기화 방지

        cachedOnShowComplete = OnShowComplete;
        cachedOnHideComplete = OnHideComplete;
        cachedOnTransitionComplete = OnTransitionComplete;
        cachedOnCompletedHide = OnCompletedHide;
        cachedOnStepMidpoint = OnStepMidpoint;
        cachedOnTransitionBGCollapse = OnTransitionBGCollapse;
        cachedPlayQuestTextAppearSounds = PlayQuestTextAppearSounds;
        cachedOnCompleteHideCallback = OnCompleteHideCallback;
        cachedOnPauseHideComplete = OnPauseHideComplete;
        cachedPlayQuestCompletedSound = PlayQuestCompletedSound;
    }

    private void OnShowComplete() { }
    
    private void OnHideComplete() 
    { 
        HideCompletedEvent?.Invoke(currentStep); 
    }

    private void OnPauseHideComplete()
    {
        PrepareHiddenState();
    }
    
    private void OnTransitionComplete() 
    { 
        StepTransitionCompletedEvent?.Invoke(currentStep); 
    }
    
    private void OnCompletedHide() 
    { 
        HideCompletedEvent?.Invoke(currentStep); 
    }

    private void OnStepMidpoint()
    {
        SetQuestContent(pendingNextTitle, pendingNextDesc);
        if (null != textContainer)
        {
            textContainer.localScale = startScale;
        }
    }

    private void OnTransitionBGCollapse() { }

    private void OnDestroy()
    {
        KillSequences();

        if (null != localizationManager && null != cachedRefreshLocalizedTexts)
        {
            localizationManager.OnLanguageChanged -= cachedRefreshLocalizedTexts;
        }

        cachedRefreshLocalizedTexts = null;
        cachedOnPauseHideComplete = null;
        localizationManager = null;
    }
}
