using System;
using System.Collections;
using System.Collections.Generic;
using PresentationLayer.UISystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class HUD_Message : MonoBehaviour
{
    private const float HiddenWidth = 1f;

    private class BgPiece
    {
        public RectTransform rectTransform;
        public Graphic graphic;
        public float targetWidth;
        public float targetAlpha;
        public float delay;
    }

    [Header("UI References")]
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text subText;
    [SerializeField] private TMPInlineStyleAnimator titleAnimator;
    [SerializeField] private TMPInlineStyleAnimator subAnimator;
    [SerializeField] private CanvasGroup canvasGroup;

    [Header("Animation")]
    [SerializeField] private float showDelay = 1f;
    [SerializeField] private float bgExpandDuration = 0.25f;
    [SerializeField] private float titleRevealDelay = 0.125f;
    [SerializeField] private float holdDuration = 1.5f;
    [SerializeField] private float fadeOutDuration = 0.8f;

    private LocalizationManager localizationManager;
    private ForestType forestType = ForestType.None;
    private DungeonState dungeonState = DungeonState.None;
    private Coroutine animationCoroutine;
    private Graphic[] graphicTargets;
    private BgPiece[] bgPieces;
    private WaitForSeconds cachedShowDelayWait;
    private float cachedShowDelayValue = -1f;
    private WaitForSeconds cachedHoldDurationWait;
    private float cachedHoldDurationValue = -1f;

    // 좁은 화면 맞춤(FitToVisibleWidth): 배너 묶음(Visual)과 프리팹에 저장된 원래 X.
    private RectTransform visualRect;
    private float visualBaseX;
    private float visualBaseY;
    private bool hasVisualBaseX;

    // 배너 연출(등장 → 유지 → 퇴장)이 끝까지 재생된 순간. Hide()로 중간에 끊긴 경우에는 발행하지 않는다.
    public event Action PlayCompletedEvent;

    // 배너 연출이 재생 중인지(시작 지연 구간 포함).
    public bool IsPlaying => null != animationCoroutine;

    public void Initialize(LocalizationManager _localizationManager)
    {
        localizationManager = _localizationManager;
        CacheReferences();
        RefreshTexts();

        if (null != localizationManager)
        {
            localizationManager.OnLanguageChanged -= HandleLanguageChanged;
            localizationManager.OnLanguageChanged += HandleLanguageChanged;
        }

        Hide();
    }

    public void Release()
    {
        if (null != localizationManager)
            localizationManager.OnLanguageChanged -= HandleLanguageChanged;

        PlayCompletedEvent = null;
    }

    // 배너가 떠 있는 동안(ESC 일시정지 중 옵션에서) 언어가 바뀌면 새 문구로 칸 폭·띠 높이를 다시 맞춘다.
    // 맞춤은 원래 값에서 다시 계산하므로 몇 번 불러도 같고, 기준 화면에서는 아무 값도 쓰지 않는다.
    private void HandleLanguageChanged()
    {
        RefreshTexts();

        if (true == gameObject.activeInHierarchy)
            FitToVisibleWidth();
    }

    // 배너가 떠 있는 동안 화면 크기가 바뀌면(Alt+Enter로 창모드 ↔ 전체화면 등) 다시 맞춘다.
    // 이 배너는 캔버스에 맞춰 늘어나지 않아 크기 변경 알림을 받지 못하므로, 떠 있는 동안(몇 초)만 맞춘 때의 캔버스 크기와 비교한다.
    private void LateUpdate()
    {
        if (null == narrowFittedRootRect || narrowFittedRootRect.rect.size == narrowFittedCanvasSize)
            return;

        FitToVisibleWidth();
    }

    public void SetMessage(ForestType _forestType, DungeonState _dungeonState)
    {
        forestType = _forestType;
        dungeonState = _dungeonState;

        RefreshTexts();
    }

    public void Play()
    {
        RefreshTexts();
        gameObject.SetActive(true);
        FitToVisibleWidth();

        if (null != animationCoroutine)
            StopCoroutine(animationCoroutine);

        animationCoroutine = StartCoroutine(PlayAnimation());
    }

    public void Hide()
    {
        if (null != animationCoroutine)
        {
            StopCoroutine(animationCoroutine);
            animationCoroutine = null;
        }

        SetupHiddenState();
        gameObject.SetActive(false);
    }

    private IEnumerator PlayAnimation()
    {
        SetupHiddenState();
        gameObject.SetActive(true);

        if (0f < showDelay)
        {
            if (null == cachedShowDelayWait || cachedShowDelayValue != showDelay)
            {
                cachedShowDelayValue = showDelay;
                cachedShowDelayWait = new WaitForSeconds(showDelay);
            }

            yield return cachedShowDelayWait;
        }

        yield return PlayShowAnimation();

        if (0f < holdDuration)
        {
            if (null == cachedHoldDurationWait || cachedHoldDurationValue != holdDuration)
            {
                cachedHoldDurationValue = holdDuration;
                cachedHoldDurationWait = new WaitForSeconds(holdDuration);
            }

            yield return cachedHoldDurationWait;
        }

        yield return PlayHideAnimation();

        animationCoroutine = null;
        gameObject.SetActive(false);

        PlayCompletedEvent?.Invoke();
    }

    private IEnumerator PlayShowAnimation()
    {
        bool titleRevealed = false;
        float lastBgDelay = AssignRandomBgDelays();
        float totalBgDuration = lastBgDelay + bgExpandDuration;
        float elapsed = 0f;

        while (elapsed < totalBgDuration)
        {
            elapsed += Time.deltaTime;
            UpdateBgPieces(elapsed);

            if (false == titleRevealed && elapsed >= lastBgDelay + titleRevealDelay)
            {
                titleRevealed = true;
                SetGraphicAlpha(titleText, 1f);
                titleAnimator?.PlayRevealBounce();
            }

            yield return null;
        }

        SetBgPiecesComplete();

        if (false == titleRevealed)
        {
            SetGraphicAlpha(titleText, 1f);
            titleAnimator?.PlayRevealBounce();
        }

        SetGraphicAlpha(subText, 1f);
        subAnimator?.PlayRevealBounce();
    }

    private IEnumerator PlayHideAnimation()
    {
        if (null == canvasGroup)
            yield break;

        float elapsed = 0f;
        canvasGroup.alpha = 1f;

        while (elapsed < fadeOutDuration)
        {
            elapsed += Time.deltaTime;
            float ratio = fadeOutDuration <= 0f ? 1f : Mathf.Clamp01(elapsed / fadeOutDuration);
            canvasGroup.alpha = Mathf.Lerp(1f, 0f, ratio);
            yield return null;
        }

        canvasGroup.alpha = 0f;
    }

    /// <summary>
    /// 좁은 화면(보이는 가로 640 미만)에서 배너를 화면 왼쪽 끝을 따라 안으로 옮깁니다.
    /// 제목과 부제는 왼쪽 정렬이고 띠(BG)는 화면 왼쪽 밖에서 시작하는 구성이라, 화면 끝이 들어온 만큼 그대로 옮기면
    /// 글자와 화면 끝 사이 거리, 띠가 화면 밖에서 시작하는 모양이 기준 화면과 같게 유지됩니다.
    /// 기준 화면(16:9·16:10·울트라와이드)에서는 옮길 양이 0이라 위치를 건드리지 않습니다.
    /// </summary>
    public void FitToVisibleWidth()
    {
        if (null == visualRect)
            visualRect = transform.Find("Visual") as RectTransform;

        if (null == visualRect)
            return;

        if (false == hasVisualBaseX)
        {
            visualBaseX = visualRect.anchoredPosition.x;
            visualBaseY = visualRect.anchoredPosition.y;
            hasVisualBaseX = true;
        }

        RectTransform _rootRect = NarrowScreenLayout.FindRootCanvasRect(transform);
        narrowFittedRootRect = _rootRect;
        narrowFittedCanvasSize = null != _rootRect ? _rootRect.rect.size : Vector2.zero;
        float _inset = NarrowScreenLayout.GetEdgeInset(_rootRect);
        Vector2 _target = new Vector2(visualBaseX + _inset, visualBaseY);
        if (visualRect.anchoredPosition != _target)
            visualRect.anchoredPosition = _target;

        // 제목이 두 줄이 되면 띠가 위로 늘어나므로, 묶음을 그만큼 내려 띠 윗변을 원래 자리(화면 위에서의 거리)에 둔다.
        float _titleExtra = FitTextsToVisibleWidth(_rootRect, 0f < _inset);
        if (0f < _titleExtra)
            visualRect.anchoredPosition = new Vector2(_target.x, visualBaseY - _titleExtra);
    }

    // 마지막으로 맞춘 때의 루트 캔버스와 그 크기. 떠 있는 동안 크기가 바뀌면 다시 맞춘다(LateUpdate).
    private RectTransform narrowFittedRootRect;
    private Vector2 narrowFittedCanvasSize;

    // 좁은 화면 맞춤에서 건드리는 칸들의 원래 값.
    private bool hasNarrowTextBase;
    private Vector2 titleBaseSize;
    private Vector2 titleBasePosition;
    private Vector2 subBaseSize;
    private RectTransform topBgRect;
    private RectTransform bottomBgRect;
    private Vector2 topBgBaseSizeAndY;
    private Vector2 bottomBgBaseSizeAndY;

    /// <summary>
    /// 5:4처럼 아주 좁은 화면에서는 긴 지역 이름·부제가 화면 폭보다 길 수 있습니다. 그때만 칸 폭을 보이는 폭에 맞춰 줄바꿈하고
    /// (오른쪽 여백 = 왼쪽 여백), 늘어난 줄만큼 띠를 키웁니다. 제목은 마지막 줄 자리를 지키며 위로, 부제는 아래로 늘어나고,
    /// 띠는 맨 위·맨 아래 줄(단색 사각형)의 높이만 늘립니다. 글자 크기는 그대로이고 늘이는 양은 짝수 정수 픽셀입니다.
    /// 화면 안에 들어가는 문구와 기준 화면에서는 원래 값을 그대로 둡니다.
    /// </summary>
    private float FitTextsToVisibleWidth(RectTransform _rootRect, bool _bNarrow)
    {
        if (null == titleText || null == subText)
            return 0f;

        if (false == hasNarrowTextBase)
        {
            hasNarrowTextBase = true;
            titleBaseSize = titleText.rectTransform.sizeDelta;
            titleBasePosition = titleText.rectTransform.anchoredPosition;
            subBaseSize = subText.rectTransform.sizeDelta;

            CacheBgPieces();
            for (int i = 0; null != bgPieces && i < bgPieces.Length; i++)
            {
                RectTransform _rect = bgPieces[i].rectTransform;
                if (null == topBgRect || _rect.anchoredPosition.y > topBgRect.anchoredPosition.y) topBgRect = _rect;
                if (null == bottomBgRect || _rect.anchoredPosition.y < bottomBgRect.anchoredPosition.y) bottomBgRect = _rect;
            }

            if (null != topBgRect) topBgBaseSizeAndY = new Vector2(topBgRect.sizeDelta.y, topBgRect.anchoredPosition.y);
            if (null != bottomBgRect) bottomBgBaseSizeAndY = new Vector2(bottomBgRect.sizeDelta.y, bottomBgRect.anchoredPosition.y);
        }

        Rect _visible = NarrowScreenLayout.GetVisibleRect(_rootRect);
        float _titleExtra = FitTextWidth(titleText, titleBaseSize.x, _rootRect, _visible, _bNarrow);
        float _subExtra = FitTextWidth(subText, subBaseSize.x, _rootRect, _visible, _bNarrow);

        // 제목은 가운데 정렬(세로)이라 늘어난 줄의 절반만큼 올려 마지막 줄을 원래 자리에 둔다. 부제는 위 정렬이라 아래로 늘어난다.
        SetAnchoredY(titleText.rectTransform, titleBasePosition.y + (_titleExtra * 0.5f));
        SetBgHeight(topBgRect, topBgBaseSizeAndY, _titleExtra, 1f);
        SetBgHeight(bottomBgRect, bottomBgBaseSizeAndY, _subExtra, -1f);
        return _titleExtra;
    }

    // 칸 폭을 정하고, 줄바꿈으로 늘어난 높이(짝수 정수)를 돌려준다.
    private static float FitTextWidth(TMP_Text _text, float _baseWidth, RectTransform _rootRect, Rect _visible, bool _bNarrow)
    {
        float _width = _baseWidth;
        float _extra = 0f;

        if (true == _bNarrow)
        {
            // 칸은 왼쪽 피벗이라 xMin이 글 시작점. 오른쪽에도 왼쪽과 같은 여백을 남긴다.
            float _left = NarrowScreenLayout.GetHorizontalExtent(_text.rectTransform, _rootRect).x;
            float _margin = Mathf.Max(0f, _left - _visible.xMin);
            float _available = Mathf.Floor(_visible.xMax - _margin - _left);

            Vector2 _single = _text.GetPreferredValues(_text.text, float.PositiveInfinity, 0f);
            if (_single.x > _available && 0f < _available)
            {
                _width = Mathf.Min(_baseWidth, _available);
                float _height = _text.GetPreferredValues(_text.text, _width, 0f).y;
                _extra = Mathf.Max(0f, Mathf.Ceil((_height - _single.y) * 0.5f) * 2f);
            }
        }

        Vector2 _size = _text.rectTransform.sizeDelta;
        if (_size.x != _width)
        {
            _size.x = _width;
            _text.rectTransform.sizeDelta = _size;
        }

        return _extra;
    }

    private static void SetAnchoredY(RectTransform _rect, float _y)
    {
        Vector2 _position = _rect.anchoredPosition;
        if (_position.y == _y)
            return;

        _position.y = _y;
        _rect.anchoredPosition = _position;
    }

    // 띠 한 줄의 높이를 늘린다. 안쪽 끝은 그대로 두고 바깥(_direction: 위 +1, 아래 -1)으로만 늘어난다. 폭(연출)은 건드리지 않는다.
    private static void SetBgHeight(RectTransform _rect, Vector2 _baseSizeAndY, float _extra, float _direction)
    {
        if (null == _rect)
            return;

        Vector2 _size = _rect.sizeDelta;
        float _height = _baseSizeAndY.x + _extra;
        if (_size.y != _height)
        {
            _size.y = _height;
            _rect.sizeDelta = _size;
        }

        SetAnchoredY(_rect, _baseSizeAndY.y + (_extra * 0.5f * _direction));
    }

    private void CacheReferences()
    {
        if (null == canvasGroup)
            canvasGroup = GetComponent<CanvasGroup>();

        if (null == canvasGroup)
            canvasGroup = gameObject.AddComponent<CanvasGroup>();

        TMP_Text[] texts = GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < texts.Length; i++)
        {
            if (null == titleText && texts[i].name == "TitleText")
                titleText = texts[i];
            else if (null == subText && texts[i].name == "SubText")
                subText = texts[i];
        }

        if (null != titleText && null == titleAnimator)
            titleAnimator = titleText.GetComponent<TMPInlineStyleAnimator>();

        if (null != subText && null == subAnimator)
            subAnimator = subText.GetComponent<TMPInlineStyleAnimator>();

        graphicTargets = GetComponentsInChildren<Graphic>(true);
        CacheBgPieces();
    }

    private void RefreshTexts()
    {
        if (null != titleText)
            titleText.text = ResolveText(forestType);

        if (null != subText)
            subText.text = ResolveText(dungeonState);
    }

    private string ResolveText<T>(T _enumValue) where T : struct, System.Enum
    {
        if (null == localizationManager)
            return _enumValue.ToString();

        string localizedText = localizationManager.GetText(_enumValue);
        return string.IsNullOrEmpty(localizedText) ? _enumValue.ToString() : localizedText;
    }

    private void SetupHiddenState()
    {
        CacheReferences();

        if (null != canvasGroup)
            canvasGroup.alpha = 1f;

        SetBgPiecesHidden();

        if (null == graphicTargets)
            return;

        for (int i = 0; i < graphicTargets.Length; i++)
            SetGraphicAlpha(graphicTargets[i], 0f);
    }

    private void CacheBgPieces()
    {
        if (null != bgPieces && bgPieces.Length > 0)
            return;

        List<BgPiece> pieces = new List<BgPiece>(4);
        RectTransform[] rectTransforms = GetComponentsInChildren<RectTransform>(true);
        for (int i = 0; i < rectTransforms.Length; i++)
        {
            RectTransform rectTransform = rectTransforms[i];
            if (rectTransform.name.StartsWith("BG_") == false)
                continue;

            Graphic graphic = rectTransform.GetComponent<Graphic>();
            if (null == graphic)
                continue;

            pieces.Add(new BgPiece
            {
                rectTransform = rectTransform,
                graphic = graphic,
                targetWidth = Mathf.Max(rectTransform.sizeDelta.x, HiddenWidth),
                targetAlpha = graphic.color.a
            });
        }

        pieces.Sort((left, right) => string.CompareOrdinal(left.rectTransform.name, right.rectTransform.name));
        bgPieces = pieces.ToArray();
    }

    private float AssignRandomBgDelays()
    {
        if (null == bgPieces || bgPieces.Length == 0)
            return 0f;

        float[] delays = { 0f, 0.07f, 0.14f, 0.21f };

        for (int i = delays.Length - 1; i > 0; i--)
        {
            int randomIndex = UnityEngine.Random.Range(0, i + 1);
            float temp = delays[i];
            delays[i] = delays[randomIndex];
            delays[randomIndex] = temp;
        }

        float lastDelay = 0f;
        for (int i = 0; i < bgPieces.Length; i++)
        {
            float delay = delays[i % delays.Length];
            bgPieces[i].delay = delay;
            lastDelay = Mathf.Max(lastDelay, delay);
        }

        return lastDelay;
    }

    private void UpdateBgPieces(float _elapsed)
    {
        if (null == bgPieces)
            return;

        for (int i = 0; i < bgPieces.Length; i++)
        {
            BgPiece piece = bgPieces[i];
            float progress = bgExpandDuration <= 0f ? 1f : Mathf.Clamp01((_elapsed - piece.delay) / bgExpandDuration);
            float alphaProgress = bgExpandDuration <= 0f ? 1f : Mathf.Clamp01(_elapsed / bgExpandDuration);
            SetBgPiece(piece, Mathf.Lerp(HiddenWidth, piece.targetWidth, EaseOutCubic(progress)), Mathf.Lerp(0f, piece.targetAlpha, alphaProgress));
        }
    }

    private float EaseOutCubic(float _value)
    {
        float inverse = 1f - Mathf.Clamp01(_value);
        return 1f - (inverse * inverse * inverse);
    }

    private void SetBgPiecesHidden()
    {
        if (null == bgPieces)
            return;

        for (int i = 0; i < bgPieces.Length; i++)
            SetBgPiece(bgPieces[i], HiddenWidth, 0f);
    }

    private void SetBgPiecesComplete()
    {
        if (null == bgPieces)
            return;

        for (int i = 0; i < bgPieces.Length; i++)
            SetBgPiece(bgPieces[i], bgPieces[i].targetWidth, bgPieces[i].targetAlpha);
    }

    private void SetBgPiece(BgPiece _piece, float _width, float _alpha)
    {
        if (null == _piece || null == _piece.rectTransform)
            return;

        Vector2 sizeDelta = _piece.rectTransform.sizeDelta;
        sizeDelta.x = _width;
        _piece.rectTransform.sizeDelta = sizeDelta;

        SetGraphicAlpha(_piece.graphic, _alpha);
    }

    private void SetGraphicAlpha(Graphic _graphic, float _alpha)
    {
        if (null == _graphic)
            return;

        Color color = _graphic.color;
        color.a = _alpha;
        _graphic.color = color;
    }
}
