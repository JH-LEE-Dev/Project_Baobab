using System;
using System.Collections.Generic;
using DG.Tweening;
using PresentationLayer.DOTweenAnimationSystem;
using PresentationLayer.UISystem;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 엔딩 소풍 장면의 마지막 기록 화면. 본편 원정 결과창(UIView_Result)과 같은 등장 연출을 쓴다.
///   1. 검은 배경이 결과창과 같은 값(BlackBG 알파·0.3초)으로 깔리고, 제목(감사 문구)이 아래에서 올라오며 나타난다.
///   2. 플레이 기록 줄이 하나씩 차례로 나타난다. 줄마다 글자가 튀어 오르며(TMPInlineStyleAnimator.PlayRevealBounce, FontPop) 숫자가
///      0부터 차오른다(결과창 벌목 수와 같은 0.8초 OutQuad, GetItem 음이 조금씩 높아진다). 한 줄이 다 차오르면 다음 줄.
///   3. 다 나오면 OK 버튼이 결과창 버튼처럼 올라오고, 누르면(마우스·게임패드 확인) 결과창 닫기 연출 뒤 _onConfirm.
///      버튼 선택도 결과창과 같다: 나올 때 게임패드면 버튼을 고르고 아니면 마우스 위치로 커서를 맞춘다. 보는 도중 게임패드로 바꾸면
///      버튼을 고르고, 키보드·마우스로 바꾸면 선택을 풀고 마우스 위치로 다시 맞춘다(UIView_Result.OnInputDeviceChanged).
/// 글자·버튼·커서·배경은 결과창 프리팹에서 그대로 옮긴 것이다.
/// </summary>
public class EndingResultPanel : MonoBehaviour
{
    // 결과창(UIView_Result)과 같은 값.
    private const float FontPopSoundInterval = 0.04f;
    private const float CountSoundInterval = 0.05f;
    private const float CountPitchStep = 0.02f;
    private const float CountMaxPitch = 1.5f;
    private const float UnlockRowOffset = 44f; // 22px 기록 줄 하나를 비운다.
    private const float ButtonBottomMargin = 8f;

    [Serializable]
    public struct Row
    {
        public RectTransform section;
        public TMP_Text text;
        public TMPInlineStyleAnimator animator;
    }

    [SerializeField] private Image blackBG;
    [SerializeField] private Row titleRow;
    [SerializeField] private Row[] statRows;
    [SerializeField] private RectTransform sectionButton;
    [SerializeField] private RectTransform buttonVisual;
    [SerializeField] private Button buttonTouchArea;
    [SerializeField] private UISelectionCursor selectionCursorPrefab;
    [SerializeField] private RectTransform selectionCursorParent;
    [Tooltip("선택 커서 크기(결과창 UIView_Result.prefab의 selectionCursorSize와 같은 값).")]
    [SerializeField] private Vector2 selectionCursorSize = new Vector2(66f, 32f);

    [Header("연출 (결과창과 같은 값)")]
    [SerializeField] private float openDuration = 0.3f;
    [SerializeField] private float openYOffset = -30f;
    [SerializeField] private Ease openEase = Ease.OutCubic;
    [SerializeField] private float headerOverlapDelay = 0.15f;
    [SerializeField] private float countUpDuration = 0.8f;
    [SerializeField] private float closeDuration = 0.3f;
    [SerializeField] private float closeYOffset = -20f;
    [Tooltip("한 줄이 다 차오른 뒤 다음 줄이 나오기까지의 쉼.")]
    [SerializeField] private float rowGap = 0.2f;
    [Tooltip("마지막 줄 뒤 OK 버튼이 나오기까지의 쉼.")]
    [SerializeField] private float beforeButtonDelay = 0.35f;

    /// <summary>한 줄의 글. _progress(0~1)만큼 차오른 숫자로 만든다.</summary>
    public delegate string RowFormatter(float _progress);

    private readonly List<Vector2> rowStartPositions = new List<Vector2>();
    private Vector2 titleStart;
    private Vector2 buttonStart;
    private Row unlockRow;
    private bool bShowUnlockRow;
    private float buttonSlideOffset;
    private float blackTargetAlpha = 0.984f;
    private bool bCached;
    private Sequence openSequence;
    private Sequence closeSequence;
    private Action confirmAction;
    private bool bButtonReady;
    private bool bClosing;
    private InputManager inputManager;
    private UISelectionCursor cursorInstance;
    private UIHoverSelectionTarget hoverTarget;
    private float lastFontPopTime = float.NegativeInfinity;
    private float lastCountSoundTime = float.NegativeInfinity;
    private float countPitch = 1f;
    private Action<EInputDeviceType> cachedOnInputDeviceChanged;

    private void Awake()
    {
        Cache();
        gameObject.SetActive(false);
    }

    private void Cache()
    {
        if (bCached) return;
        bCached = true;

        if (null != blackBG) blackTargetAlpha = blackBG.color.a;
        if (null != titleRow.section) titleStart = titleRow.section.anchoredPosition;
        if (null != sectionButton) buttonStart = sectionButton.anchoredPosition;
        rowStartPositions.Clear();
        if (null != statRows)
        {
            for (int i = 0; i < statRows.Length; i++)
            {
                rowStartPositions.Add(null != statRows[i].section ? statRows[i].section.anchoredPosition : Vector2.zero);
            }
        }

        if (null != buttonTouchArea)
        {
            buttonTouchArea.onClick.RemoveListener(OnConfirm);
            buttonTouchArea.onClick.AddListener(OnConfirm);
            buttonTouchArea.navigation = new Navigation { mode = Navigation.Mode.None };
        }
        // 결과창처럼 버튼 그림은 레이캐스트를 받지 않고 터치 영역만 받는다.
        if (null != buttonVisual)
        {
            Graphic[] graphics = buttonVisual.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < graphics.Length; i++) graphics[i].raycastTarget = false;
        }
    }

    /// <summary>
    /// 기록 화면을 연다. _rows는 statRows 순서대로 한 줄씩의 글 만들기(진행도 0~1 → 글).
    /// </summary>
    public void Open(string _title, IList<RowFormatter> _rows, Action _onConfirm, string _unlockMessage = null)
    {
        Cache();
        gameObject.SetActive(true);
        confirmAction = _onConfirm;
        bButtonReady = false;
        bClosing = false;
        lastFontPopTime = float.NegativeInfinity;
        lastCountSoundTime = float.NegativeInfinity;
        countPitch = 1f;

        if (null == inputManager) inputManager = FindAnyObjectByType<InputManager>();
        if (null != inputManager?.inputReader)
        {
            cachedOnInputDeviceChanged ??= OnInputDeviceChanged;
            inputManager.inputReader.InputDeviceChangedEvent -= cachedOnInputDeviceChanged;
            inputManager.inputReader.InputDeviceChangedEvent += cachedOnInputDeviceChanged;
        }
        EnsureCursor();
        SetButtonInteractable(false);

        if (null != titleRow.text) titleRow.text.text = _title ?? string.Empty;

        // 숨긴 채 시작
        if (null != blackBG) blackBG.color = WithAlpha(blackBG.color, 0f);
        SetHidden(titleRow.section, titleStart + new Vector2(0f, openYOffset));
        int rowCount = statRows?.Length ?? 0;
        int visibleRowCount = Mathf.Min(rowCount, _rows.Count);
        PrepareUnlockRow(_unlockMessage, visibleRowCount);
        SetHidden(sectionButton, buttonStart);
        SetButtonSlideOffset(openYOffset);
        for (int i = 0; i < rowCount; i++)
        {
            SetHidden(statRows[i].section, rowStartPositions[i]);
            if (null != statRows[i].section) statRows[i].section.gameObject.SetActive(i < visibleRowCount);
        }

        KillSequences();
        Sound.PlayUI(SoundID.ResultUIOpen);

        openSequence = DOTween.Sequence();
        if (null != blackBG) openSequence.Join(blackBG.DOFade(blackTargetAlpha, openDuration));
        JoinOpen(openSequence, titleRow.section, titleStart, 0f);
        openSequence.InsertCallback(0f, () => titleRow.animator?.PlayRevealBounce(TryPlayFontPop));

        float cursor = openDuration;
        cursor += headerOverlapDelay;
        for (int i = 0; i < visibleRowCount; i++)
        {
            Row row = statRows[i];
            RowFormatter format = _rows[i];
            if (null == format) continue;

            openSequence.InsertCallback(cursor, () =>
            {
                SetVisible(row.section, true);
                if (null != row.text) row.text.text = format(0f);
                row.animator?.PlayRevealBounce(TryPlayFontPop);
            });

            float progress = 0f;
            int lastShown = -1;
            openSequence.Insert(cursor, DOTween.To(() => progress, _v =>
            {
                progress = _v;
                if (null == row.text) return;

                string text = format(progress);
                // 결과창처럼 숫자가 바뀔 때마다 GetItem 음을 조금씩 높여 낸다.
                int hash = text.GetHashCode();
                if (hash == lastShown) return;
                lastShown = hash;
                row.text.text = text;
                if (progress > 0f) TryPlayCountSound();
            }, 1f, countUpDuration).SetEase(Ease.OutQuad));

            cursor += countUpDuration + rowGap;
        }

        if (bShowUnlockRow)
        {
            openSequence.InsertCallback(cursor, () =>
            {
                SetVisible(unlockRow.section, true);
                unlockRow.animator?.PlayRevealBounce(TryPlayFontPop);
            });
            cursor += openDuration + beforeButtonDelay;
        }
        else
        {
            cursor += beforeButtonDelay - rowGap;
        }

        InsertButtonMotion(openSequence, cursor, openDuration, 0f, 1f);
        openSequence.InsertCallback(cursor + openDuration, () =>
        {
            SetCanvasRaycast(sectionButton, true);
            SetButtonInteractable(true);
            bButtonReady = true;
            if (IsGamepadMode()) SelectButton();
            else RefreshButtonHover();
        });
    }

    private void PrepareUnlockRow(string _message, int _visibleRowCount)
    {
        bShowUnlockRow = false;
        if (!string.IsNullOrEmpty(_message) && _visibleRowCount > 0)
        {
            Row lastRow = statRows[_visibleRowCount - 1];
            if (unlockRow.section == null && lastRow.section != null)
            {
                RectTransform section = Instantiate(lastRow.section, lastRow.section.parent);
                section.name = "Section_NewGamePlus";
                unlockRow = new Row
                {
                    section = section,
                    text = section.GetComponentInChildren<TMP_Text>(true),
                    animator = section.GetComponentInChildren<TMPInlineStyleAnimator>(true)
                };
            }

            if (unlockRow.text != null)
            {
                bShowUnlockRow = true;
                unlockRow.text.text = _message;
                SetHidden(unlockRow.section, rowStartPositions[_visibleRowCount - 1] + Vector2.down * UnlockRowOffset);
            }
        }

        if (unlockRow.section != null)
            unlockRow.section.gameObject.SetActive(bShowUnlockRow);
    }

    private void OnRectTransformDimensionsChange()
    {
        if (bCached && bShowUnlockRow)
            SetButtonSlideOffset(buttonSlideOffset);
    }

    private void SetButtonSlideOffset(float _offset)
    {
        buttonSlideOffset = _offset;
        if (sectionButton == null)
            return;

        Vector2 position = buttonStart + Vector2.up * _offset;
        if (bShowUnlockRow && transform is RectTransform panel)
        {
            float buttonHalfHeight = Mathf.Max(buttonVisual != null ? buttonVisual.rect.height : 0f, selectionCursorSize.y) * 0.5f;
            float bottomLimit = panel.rect.yMin + buttonHalfHeight + ButtonBottomMargin;
            position.y = Mathf.Max(position.y - UnlockRowOffset, bottomLimit);
        }

        sectionButton.anchoredPosition = position;
    }

    private void InsertButtonMotion(Sequence _sequence, float _at, float _duration, float _offset, float _alpha)
    {
        if (sectionButton == null)
            return;

        _sequence.Insert(_at, DOTween.To(() => buttonSlideOffset, SetButtonSlideOffset, _offset, _duration).SetEase(openEase));
        CanvasGroup group = GetGroup(sectionButton);
        if (group != null)
            _sequence.Insert(_at, group.DOFade(_alpha, _duration).SetEase(openEase));
    }

    private void Update()
    {
        if (false == bButtonReady || bClosing || null == inputManager) return;
        if (false == inputManager.IsGamepadMode || false == inputManager.WasGamepadUIConfirmPressedThisFrame) return;

        OnConfirm();
    }

    private void OnConfirm()
    {
        if (false == bButtonReady || bClosing) return;

        bClosing = true;
        bButtonReady = false;
        SetButtonInteractable(false);
        SetCanvasRaycast(sectionButton, false);
        ClearButtonSelection();
        if (null != cursorInstance) cursorInstance.HideImmediately();

        // 결과창 닫기 연출: 배경이 걷히고 모든 칸이 조금 내려가며 사라진다.
        KillSequences();
        Sound.PlayUI(SoundID.ResultUIClose);
        closeSequence = DOTween.Sequence();
        if (null != blackBG) closeSequence.Join(blackBG.DOFade(0f, closeDuration).SetEase(openEase));
        JoinClose(closeSequence, titleRow.section, titleStart);
        InsertButtonMotion(closeSequence, 0f, closeDuration, closeYOffset, 0f);
        int rowCount = null != statRows ? statRows.Length : 0;
        for (int i = 0; i < rowCount; i++) JoinClose(closeSequence, statRows[i].section, rowStartPositions[i]);
        if (bShowUnlockRow)
            JoinClose(closeSequence, unlockRow.section, unlockRow.section.anchoredPosition);

        Action action = confirmAction;
        confirmAction = null;
        closeSequence.OnComplete(() =>
        {
            gameObject.SetActive(false);
            action?.Invoke();
        });
    }

    private void JoinOpen(Sequence _sequence, RectTransform _section, Vector2 _target, float _at)
    {
        if (null == _section) return;
        CanvasGroup group = GetGroup(_section);
        _sequence.Insert(_at, _section.DOAnchorPos(_target, openDuration).SetEase(openEase));
        if (null != group) _sequence.Insert(_at, group.DOFade(1f, openDuration).SetEase(openEase));
    }

    private void JoinClose(Sequence _sequence, RectTransform _section, Vector2 _start)
    {
        if (null == _section || false == _section.gameObject.activeSelf) return;
        CanvasGroup group = GetGroup(_section);
        _sequence.Join(_section.DOAnchorPos(_start + new Vector2(0f, closeYOffset), closeDuration).SetEase(openEase));
        if (null != group) _sequence.Join(group.DOFade(0f, closeDuration).SetEase(openEase));
    }

    private void SetHidden(RectTransform _section, Vector2 _position)
    {
        if (null == _section) return;
        _section.anchoredPosition = _position;
        CanvasGroup group = GetGroup(_section);
        if (null == group) return;
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;
    }

    private void SetVisible(RectTransform _section, bool _bVisible)
    {
        CanvasGroup group = GetGroup(_section);
        if (null == group) return;
        group.alpha = _bVisible ? 1f : 0f;
    }

    private void SetCanvasRaycast(RectTransform _section, bool _bEnabled)
    {
        CanvasGroup group = GetGroup(_section);
        if (null == group) return;
        group.interactable = _bEnabled;
        group.blocksRaycasts = _bEnabled;
    }

    private static CanvasGroup GetGroup(RectTransform _section)
    {
        if (null == _section) return null;
        CanvasGroup group = _section.GetComponent<CanvasGroup>();
        if (null == group) group = _section.gameObject.AddComponent<CanvasGroup>();
        return group;
    }

    private void SetButtonInteractable(bool _bEnabled)
    {
        if (null != buttonTouchArea) buttonTouchArea.interactable = _bEnabled;
    }

    // 결과창처럼 마우스를 올리거나 게임패드로 고르면 선택 커서가 버튼을 감싸고 버튼이 흔들린다.
    private void EnsureCursor()
    {
        if (null != hoverTarget || null == buttonTouchArea) return;

        if (null != selectionCursorPrefab)
        {
            Transform parent = null != selectionCursorParent ? selectionCursorParent : transform;
            cursorInstance = Instantiate(selectionCursorPrefab, parent);
            // 결과창(EnsureSelectionCursorInstance)처럼 크기를 정하고 숨긴 채 둔다.
            cursorInstance.Initialize(selectionCursorSize);
        }

        hoverTarget = buttonTouchArea.GetComponent<UIHoverSelectionTarget>();
        if (null == hoverTarget) hoverTarget = buttonTouchArea.gameObject.AddComponent<UIHoverSelectionTarget>();
        RectTransform visual = null != buttonVisual ? buttonVisual : buttonTouchArea.transform as RectTransform;
        ObjectMotionPlayer motion = null != buttonVisual ? buttonVisual.GetComponentInChildren<ObjectMotionPlayer>(true) : null;
        hoverTarget.Initialize(cursorInstance, visual, motion, IsGamepadMode);
        hoverTarget.PointerEnteredEvent -= OnHovered;
        hoverTarget.PointerEnteredEvent += OnHovered;
    }

    // 결과창 SelectDefaultButton과 같다.
    private void SelectButton()
    {
        if (bClosing || null == buttonTouchArea || false == buttonTouchArea.interactable || false == buttonTouchArea.gameObject.activeInHierarchy) return;

        if (null == EventSystem.current)
        {
            hoverTarget?.ForceSelect();
            return;
        }

        if (EventSystem.current.currentSelectedGameObject == buttonTouchArea.gameObject) hoverTarget?.ForceSelect();
        else EventSystem.current.SetSelectedGameObject(buttonTouchArea.gameObject);
    }

    private void ClearButtonSelection()
    {
        if (null == EventSystem.current || null == buttonTouchArea) return;
        if (EventSystem.current.currentSelectedGameObject == buttonTouchArea.gameObject) EventSystem.current.SetSelectedGameObject(null);
    }

    // 결과창 RefreshButtonHoverTargets와 같다: 버튼이 나온 순간이나 키보드·마우스로 돌아온 순간 마우스가 이미 버튼 위에 있으면 커서를 띄운다.
    private void RefreshButtonHover()
    {
        Mouse mouse = Mouse.current;
        if (null == mouse || null == hoverTarget || null == buttonTouchArea) return;
        if (false == buttonTouchArea.isActiveAndEnabled || false == buttonTouchArea.IsInteractable()) return;

        hoverTarget.RefreshHover(mouse.position.ReadValue(), GetUICamera());
    }

    private Camera GetUICamera()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (null == canvas || RenderMode.ScreenSpaceOverlay == canvas.renderMode) return null;
        return null != canvas.worldCamera ? canvas.worldCamera : Camera.main;
    }

    // 결과창 OnInputDeviceChanged와 같다.
    private void OnInputDeviceChanged(EInputDeviceType _device)
    {
        if (bClosing || false == bButtonReady || false == gameObject.activeInHierarchy) return;

        if (EInputDeviceType.Gamepad == _device)
        {
            SelectButton();
            return;
        }

        if (EInputDeviceType.KeyboardMouse == _device)
        {
            ClearButtonSelection();
            RefreshButtonHover();
        }
    }

    private void OnHovered()
    {
        Sound.PlayUI(SoundID.ResultUIHover);
    }

    private bool IsGamepadMode()
    {
        return null != inputManager && inputManager.IsGamepadMode;
    }

    private void TryPlayFontPop()
    {
        float now = Time.unscaledTime;
        if (now - lastFontPopTime < FontPopSoundInterval) return;
        Sound.PlayUI(SoundID.FontPop);
        lastFontPopTime = now;
    }

    private void TryPlayCountSound()
    {
        float now = Time.unscaledTime;
        if (now - lastCountSoundTime < CountSoundInterval) return;
        Sound.PlayUI(SoundID.GetItem, 1f, countPitch, bypassDucking: true);
        lastCountSoundTime = now;
        countPitch = Mathf.Min(countPitch + CountPitchStep, CountMaxPitch);
    }

    private void KillSequences()
    {
        if (null != openSequence && openSequence.IsActive()) openSequence.Kill();
        if (null != closeSequence && closeSequence.IsActive()) closeSequence.Kill();
        openSequence = null;
        closeSequence = null;
    }

    private static Color WithAlpha(Color _color, float _alpha)
    {
        _color.a = _alpha;
        return _color;
    }

    private void OnDestroy()
    {
        KillSequences();
        if (null != hoverTarget) hoverTarget.PointerEnteredEvent -= OnHovered;
        if (null != inputManager?.inputReader && null != cachedOnInputDeviceChanged)
            inputManager.inputReader.InputDeviceChangedEvent -= cachedOnInputDeviceChanged;
        if (null != buttonTouchArea) buttonTouchArea.onClick.RemoveListener(OnConfirm);
    }
}
