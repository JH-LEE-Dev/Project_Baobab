using UnityEngine;
using UnityEngine.UI;
using System;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using PresentationLayer.DOTweenAnimationSystem;
using DG.Tweening;
using Coffee.UIEffects;

public class AbilityNode : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
{
    private const float AbilityBarMaxHeight = 26f;
    private static readonly Color32 CanApplyHighlightColor = new Color32(0, 255, 0, 255);
    private static readonly Color32 CannotApplyShinyColor = new Color32(255, 106, 98, 255);
    private static readonly Color32 CompletedShinyColor = new Color32(136, 145, 255, 255);

    [Header("Node Data")]
    [SerializeField] private SkillType skillType = SkillType.None;
    [SerializeField] private string displayName;
    [SerializeField] private AbilityLevelBadgeType levelBadge = AbilityLevelBadgeType.None;
    [SerializeField] private int requiredPrestigeLevel;
    [SerializeField] private int currentLevel;
    [SerializeField] private Vector2Int gridPosition;
    [SerializeField] private SkillType[] parentSkillTypes;

    [Header("UI References")]
    [SerializeField] private RectTransform abilityNodeTouchArea;
    [SerializeField] private RectTransform abilityVisualRoot;
    [SerializeField] private Image abilityBaseImage;
    [SerializeField] private Image abilityBackgroundImage;
    [SerializeField] private Image abilityPictureImage;
    [SerializeField] private Image abilityPlusImage;
    [SerializeField] private Image abilityLevelImage;
    [SerializeField] private Image abilityBarImage;
    [SerializeField] private UIEffect abilityBaseEffect;

    [Header("Important Node Loop Effect")]
    [SerializeField] private Image importantNodeLoopEffectFirstImage;
    [SerializeField] private Image importantNodeLoopEffectSecondImage;
    [SerializeField] private Sprite[] importantNodeLoopEffectFrames;
    [SerializeField, Min(1f)] private float importantNodeLoopEffectFrameRate = 16f;

    [Header("Default Visual")]
    [SerializeField] private Sprite defaultPictureSprite;

    [Header("VFX Settings")]
    [SerializeField] private VFXComponent vfxComponent;
    [SerializeField] private string effectLayerTag = "HUD";
    [SerializeField] private string levelUpImpactTag = "LevelUpEffect";

    [Header("Max Level Sprite Effect")]
    [SerializeField] private Image maxLevelUpEffectImage;
    [SerializeField] private Sprite[] maxLevelUpEffectFrames;
    [SerializeField, Min(1f)] private float maxLevelUpEffectFrameRate = 24f;

    [Header("Motion Settings")]
    [SerializeField] private ObjectMotionPlayer motionPlayer;
    [SerializeField] private string hoverMotionTag = "UIHover";
    [SerializeField] private string unHoverMotionTag = "UIUnHover";
    [SerializeField] private string clickMotionTag = "UIClick";
    [SerializeField] private string nonPassClickMotionTag = "UIClick_Nonpass";
    [SerializeField] private bool resetCurrentMotionBeforePlay = false;
    [SerializeField] private float clickCancelDragThreshold = 8f;

    private UI_TentAbilityComponent owner;
    private bool canApplyVisual;
    private bool completedVisual;
    private bool visualHidden;
    private bool isPointerInside;
    private bool isPadCursorInside;
    private bool isPointerHovering;
    private bool consumedRapidClick;
    private Vector2 interactionShakeCompensation;
    private bool hasAppliedInteractionShakeCompensation;

    // 자식 그래픽 목록을 배열 할당 없이 받는 재사용 버퍼(모든 노드가 같이 쓴다. 메인 스레드에서만 쓰고 바로 비운다)
    private static readonly System.Collections.Generic.List<Graphic> visualRaycastGraphicBuffer = new System.Collections.Generic.List<Graphic>(16);
    private Color currentNodeFrameColor = Color.white;
    private MotionEntry hoverMotionEntry;
    private MotionEntry unHoverMotionEntry;
    private MotionEntry clickMotionEntry;
    private MotionEntry nonPassClickMotionEntry;
    private bool progressionVisible = true;
    private bool viewportVisible = true;
    private bool isImportantNode;
    private bool importantNodeLoopEffectInitialized;
    private bool importantNodeLoopEffectPlaying;
    private int importantNodeLoopEffectFirstFrameIndex;
    private int importantNodeLoopEffectSecondFrameIndex;
    private float importantNodeLoopEffectElapsed;
    private Tween maxLevelUpEffectTween;
    private float maxLevelUpEffectActiveFrameRate;
    private int maxLevelUpEffectLastFrameIndex;
    private RectTransform levelUpWaveRoot;
    private Vector2 levelUpWaveDirection;
    private Vector2 levelUpWaveStartOffset;
    private float levelUpWaveDelay;
    private float levelUpWaveDistance;
    private float levelUpWaveImpulseDuration;
    private float levelUpWaveReturnDuration;
    private float levelUpWaveReturnOvershoot;
    private float levelUpWaveElapsed;
    private bool isLevelUpWavePlaying;
    private Image areaIcon;
    private CanvasGroup costFilterCanvasGroup;
    public float CostFilterAlpha { get; private set; } = 1f;
    public bool IsCostFilterDimmed => CostFilterAlpha < 1f;
    private RectTransform areaIconLayoutRoot;
    private float areaIconInkWidth;
    private Vector2 areaIconFrameCorner = Vector2.one;
    private float areaIconFrameWidth = 1f;
    private bool areaIconCleared;
    private float areaIconProgressAlpha = 1f;
    private Tween areaIconFade;
    private RawImage areaIconShine;
    private int areaIconShineFrames;
    private int areaIconShineGroup;
    private int lastShineFrame = -1;
    private const double AreaIconSweepDuration = 0.62;
    private const double AreaIconShineInterval = 1.5;
    private const double AreaIconShineCycle = AreaIconShineInterval * 3;
    private const float AreaIconFadeDuration = 0.2f;

    internal int AreaIconRegion => areaIcon != null && areaIcon.sprite != null ? areaIconShineGroup + 2 : 0;

    public SkillType SkillType => skillType;
    public string DisplayName => displayName;
    public int DescriptionLocId { get; private set; }
    public AbilityLevelBadgeType LevelBadge => levelBadge;
    public int RequiredPrestigeLevel => Mathf.Max(requiredPrestigeLevel, 0);
    public int CurrentLevel => currentLevel;
    public Vector2Int GridPosition => gridPosition;
    public SkillType[] ParentSkillTypes => parentSkillTypes;
    public RectTransform RectTransform => transform as RectTransform;
    public bool CanApplyVisual => canApplyVisual;
    public bool CompletedVisual => completedVisual;
    public Color CurrentNodeFrameColor => currentNodeFrameColor;
    public bool IsPointerInside => isPointerInside || isPadCursorInside;
    public bool IsProgressionVisible => progressionVisible;
    public bool IsViewportVisible => viewportVisible;
    public bool IsVisualVisible => visualHidden == false;
    public VFXComponent VfxTemplate => vfxComponent;

    private void Awake()
    {
        CacheInteractionReferences();
        EnsureLevelUpWaveRoot();
        CacheAbilityBaseEffectReference();
        CacheImportantNodeLoopEffectReferences();
        SortImportantNodeLoopEffectFrames();
        RefreshImportantNodeClassification();

        if (null != motionPlayer)
            motionPlayer.Initialize();

        CacheMaxLevelUpEffectReference();
        SortMaxLevelUpEffectFrames();
        HideMaxLevelUpEffect();
    }

    private void OnEnable()
    {
        CacheInteractionReferences();
        EnsureLevelUpWaveRoot();
        CacheAbilityBaseEffectReference();
        CacheImportantNodeLoopEffectReferences();
        RefreshImportantNodeEffect();
        CacheMaxLevelUpEffectReference();
        HideMaxLevelUpEffect();
        UpdateAreaIconVisibility();
    }

    private void OnDisable()
    {
        StopLevelUpWave();
        StopImportantNodeLoopEffect();
        StopMaxLevelUpEffect();
        CancelHoverState();
        consumedRapidClick = false;
        if (areaIconFade != null)
            FinishAreaIconFade();
        if (areaIcon != null)
            areaIcon.gameObject.SetActive(false);
    }

    private void Update()
    {
        UpdateImportantNodeLoopEffect();
        UpdateLevelUpWave();
        UpdateAreaIconShine(owner?.AreaIconShineElapsed ?? Time.unscaledTimeAsDouble);
    }

    private void LateUpdate()
    {
        if (areaIcon != null && areaIcon.isActiveAndEnabled)
            LayoutAreaIcon();
    }

    private void OnDestroy()
    {
        areaIconFade?.Kill(false);
        if (areaIcon == null || areaIconLayoutRoot == RectTransform)
            return;

        if (Application.isPlaying)
            Destroy(areaIcon.gameObject);
        else
            DestroyImmediate(areaIcon.gameObject);
    }

    public void SetRegionIcon(Sprite sprite, Texture2D shineSheet, RectTransform overlay = null, int shineGroup = 0)
    {
        areaIconFade?.Kill(false);
        areaIconFade = null;
        areaIconCleared = false;
        areaIconProgressAlpha = 1f;
        if (sprite == null)
        {
            if (areaIcon != null)
            {
                areaIcon.sprite = null;
                areaIcon.gameObject.SetActive(false);
            }
            areaIconShineFrames = 0;
            return;
        }

        if (areaIcon == null)
        {
            CacheInteractionReferences();
            var icon = new GameObject("Area Icon", typeof(RectTransform), typeof(Image));
            icon.layer = gameObject.layer;
            areaIcon = icon.GetComponent<Image>();
            areaIcon.raycastTarget = false;

            var shine = new GameObject("Diagonal Shine", typeof(RectTransform), typeof(RawImage));
            shine.layer = gameObject.layer;
            areaIconShine = shine.GetComponent<RawImage>();
            areaIconShine.rectTransform.SetParent(areaIcon.rectTransform, false);
            areaIconShine.raycastTarget = false;
        }

        areaIconLayoutRoot = overlay != null ? overlay : RectTransform;
        areaIcon.rectTransform.SetParent(areaIconLayoutRoot, false);
        areaIcon.sprite = sprite;
        areaIcon.rectTransform.sizeDelta = sprite.rect.size;
        areaIconShine.rectTransform.sizeDelta = sprite.rect.size;
        areaIconShine.texture = shineSheet;
        areaIconShineFrames = shineSheet != null ? shineSheet.width / Mathf.RoundToInt(sprite.rect.width) : 0;
        areaIconShineGroup = shineGroup;
        lastShineFrame = -1;
        areaIconShine.enabled = false;
        CacheAreaIconInk(sprite);
        CacheAreaIconFrameCorner();
        ApplyCostFilterIconAlpha();
        UpdateAreaIconVisibility();
    }

    internal void SetRegionIconCleared(bool cleared, bool animate)
    {
        if (areaIcon == null || (areaIconCleared == cleared && animate))
            return;

        areaIconCleared = cleared;
        if (cleared && animate && areaIcon.isActiveAndEnabled)
        {
            areaIconFade = DOVirtual.Float(areaIconProgressAlpha, 0f, AreaIconFadeDuration, SetAreaIconProgressAlpha)
                .SetEase(Ease.OutSine)
                .SetUpdate(true)
                .OnComplete(() =>
                {
                    areaIconFade = null;
                    UpdateAreaIconVisibility();
                });
            return;
        }

        FinishAreaIconFade();
    }

    private void FinishAreaIconFade()
    {
        Tween fade = areaIconFade;
        areaIconFade = null;
        fade?.Kill(false);
        SetAreaIconProgressAlpha(areaIconCleared ? 0f : 1f);
        UpdateAreaIconVisibility();
    }

    private void SetAreaIconProgressAlpha(float alpha)
    {
        areaIconProgressAlpha = alpha;
        ApplyCostFilterIconAlpha();
    }

    public void SetCostFilterDimmed(bool dimmed)
    {
        float alpha = dimmed ? 0.1f : 1f;
        if (CostFilterAlpha == alpha)
            return;

        CostFilterAlpha = alpha;
        if (costFilterCanvasGroup == null && !TryGetComponent(out costFilterCanvasGroup))
            costFilterCanvasGroup = gameObject.AddComponent<CanvasGroup>();
        costFilterCanvasGroup.alpha = alpha;
        ApplyCostFilterIconAlpha();

        // Keep tracking the pointer while dimmed so restoring the node needs no new enter event.
        if (dimmed)
        {
            EndHover(immediate: true);
            return;
        }

        bool mouseMode = owner?.IsMouseKeyboardControlMode ?? true;
        bool pointerOverNode = mouseMode ? isPointerInside : isPadCursorInside;
        if (pointerOverNode && (owner == null || owner.CanShowNodeHover(this)))
            BeginHover();
    }

    private void ApplyCostFilterIconAlpha()
    {
        if (areaIcon == null)
            return;

        float alpha = areaIconLayoutRoot == RectTransform ? 1f : CostFilterAlpha;
        areaIcon.color = new Color(1f, 1f, 1f, alpha * areaIconProgressAlpha);
        areaIconShine.color = areaIcon.color;
    }

    private void CacheAreaIconInk(Sprite sprite)
    {
        areaIconInkWidth = sprite.rect.width;
        areaIcon.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        if (!HUD_BuffPixelUtil.TryGetSpritePixels(sprite, out var pixels, out int width, out int height))
            return;

        int left = width;
        int right = -1;
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            if (pixels[y * width + x].a == 0)
                continue;
            left = Mathf.Min(left, x);
            right = Mathf.Max(right, x);
        }

        if (right < left)
            return;

        areaIconInkWidth = right - left + 1;
        areaIcon.rectTransform.pivot = new Vector2((left + right + 1f) / (2f * width), 0.5f);
    }

    private void CacheAreaIconFrameCorner()
    {
        areaIconFrameCorner = Vector2.one;
        areaIconFrameWidth = 1f;
        if (abilityBaseImage == null ||
            !HUD_BuffPixelUtil.TryGetSpritePixels(abilityBaseImage.sprite, out var pixels, out int width, out int height))
            return;

        for (int y = height - 1; y >= 0; y--)
        {
            int left = 0;
            while (left < width && pixels[y * width + left].a == 0)
                left++;
            if (left == width)
                continue;

            int right = width - 1;
            while (pixels[y * width + right].a == 0)
                right--;

            areaIconFrameCorner = new Vector2((right + 1f) / width, (y + 1f) / height);
            areaIconFrameWidth = (right - left + 1f) / width;
            return;
        }
    }

    private void UpdateAreaIconVisibility()
    {
        if (areaIcon == null)
            return;

        bool visible = isActiveAndEnabled && !visualHidden && areaIcon.sprite != null && areaIconProgressAlpha > 0f;
        areaIcon.gameObject.SetActive(visible);
        if (visible)
        {
            LayoutAreaIcon();
            UpdateAreaIconShine(owner?.AreaIconShineElapsed ?? Time.unscaledTimeAsDouble);
        }
    }

    private void LayoutAreaIcon()
    {
        if (abilityBaseImage == null || areaIconLayoutRoot == null || areaIconInkWidth <= 0f)
            return;

        RectTransform frame = abilityBaseImage.rectTransform;
        Rect bounds = frame.rect;
        Vector2 corner = bounds.min + Vector2.Scale(bounds.size, areaIconFrameCorner);
        Vector3 worldCorner = frame.TransformPoint(corner);
        Vector3 frameWidth = frame.TransformVector(Vector3.right * (bounds.width * areaIconFrameWidth));
        float widthInOverlay = Mathf.Abs(areaIconLayoutRoot.InverseTransformVector(frameWidth).x);
        float iconScale = Mathf.Min(1f, widthInOverlay / areaIconInkWidth);
        RectTransform iconRect = areaIcon.rectTransform;
        Vector3 position = areaIconLayoutRoot.InverseTransformPoint(worldCorner);
        Vector3 scale = new Vector3(iconScale, iconScale, 1f);
        if (iconRect.localPosition != position)
            iconRect.localPosition = position;
        if (iconRect.localScale != scale)
            iconRect.localScale = scale;
    }

    private void UpdateAreaIconShine(double elapsed)
    {
        if (areaIconShineFrames <= 0 || visualHidden || !areaIcon.gameObject.activeSelf)
            return;

        // All nodes use the same TentUI clock, including nodes that just became visible.
        double sweepTime = elapsed % AreaIconShineCycle - areaIconShineGroup * AreaIconShineInterval;
        if (sweepTime < 0 || sweepTime >= AreaIconSweepDuration)
        {
            areaIconShine.enabled = false;
            lastShineFrame = -1;
            return;
        }

        int frame = (int)(sweepTime / AreaIconSweepDuration * areaIconShineFrames);
        if (frame == lastShineFrame)
            return;

        lastShineFrame = frame;
        areaIconShine.uvRect = new Rect(frame / (float)areaIconShineFrames, 0f, 1f / areaIconShineFrames, 1f);
        areaIconShine.enabled = true;
    }

    public void PlayLevelUpWave(
        Vector2 _direction,
        float _delay,
        float _distance,
        float _impulseDuration,
        float _returnDuration,
        float _returnOvershoot)
    {
        EnsureLevelUpWaveRoot();
        if (levelUpWaveRoot == null)
            return;

        levelUpWaveDirection = _direction.sqrMagnitude > 0.0001f
            ? _direction.normalized
            : Vector2.down;
        levelUpWaveStartOffset = levelUpWaveRoot.anchoredPosition;
        levelUpWaveDelay = Mathf.Max(0f, _delay);
        levelUpWaveDistance = Mathf.Max(0f, _distance);
        levelUpWaveImpulseDuration = Mathf.Max(0.0001f, _impulseDuration);
        levelUpWaveReturnDuration = Mathf.Max(0.0001f, _returnDuration);
        levelUpWaveReturnOvershoot = Mathf.Max(0f, _returnOvershoot);
        levelUpWaveElapsed = 0f;
        isLevelUpWavePlaying = true;
    }

    public void StopLevelUpWave()
    {
        isLevelUpWavePlaying = false;
        levelUpWaveElapsed = 0f;

        if (levelUpWaveRoot != null)
            levelUpWaveRoot.anchoredPosition = Vector2.zero;
    }

    private void UpdateLevelUpWave()
    {
        if (isLevelUpWavePlaying == false || levelUpWaveRoot == null)
            return;

        levelUpWaveElapsed += Time.unscaledDeltaTime;
        if (levelUpWaveElapsed < levelUpWaveDelay)
        {
            float delayProgress = levelUpWaveDelay > 0.0001f
                ? Mathf.Clamp01(levelUpWaveElapsed / levelUpWaveDelay)
                : 1f;
            levelUpWaveRoot.anchoredPosition = Vector2.LerpUnclamped(
                levelUpWaveStartOffset,
                Vector2.zero,
                EaseOutCubic(delayProgress));
            return;
        }

        float motionElapsed = levelUpWaveElapsed - levelUpWaveDelay;
        Vector2 peakOffset = levelUpWaveDirection * levelUpWaveDistance;
        if (motionElapsed < levelUpWaveImpulseDuration)
        {
            float impulseProgress = Mathf.Clamp01(motionElapsed / levelUpWaveImpulseDuration);
            levelUpWaveRoot.anchoredPosition = Vector2.LerpUnclamped(
                Vector2.zero,
                peakOffset,
                EaseOutCubic(impulseProgress));
            return;
        }

        float returnElapsed = motionElapsed - levelUpWaveImpulseDuration;
        float returnProgress = Mathf.Clamp01(returnElapsed / levelUpWaveReturnDuration);
        levelUpWaveRoot.anchoredPosition = Vector2.LerpUnclamped(
            peakOffset,
            Vector2.zero,
            EaseOutBack(returnProgress, levelUpWaveReturnOvershoot));

        if (returnProgress >= 1f)
            StopLevelUpWave();
    }

    private void EnsureLevelUpWaveRoot()
    {
        if (levelUpWaveRoot != null)
            return;

        Transform existingRoot = transform.Find("LevelUpWaveRoot");
        if (existingRoot != null)
            levelUpWaveRoot = existingRoot as RectTransform;

        if (levelUpWaveRoot == null)
        {
            GameObject waveRootObject = new GameObject("LevelUpWaveRoot", typeof(RectTransform));
            waveRootObject.layer = gameObject.layer;
            levelUpWaveRoot = waveRootObject.GetComponent<RectTransform>();
            levelUpWaveRoot.SetParent(transform, false);
            levelUpWaveRoot.anchorMin = new Vector2(0.5f, 0.5f);
            levelUpWaveRoot.anchorMax = new Vector2(0.5f, 0.5f);
            levelUpWaveRoot.pivot = new Vector2(0.5f, 0.5f);
            levelUpWaveRoot.anchoredPosition = Vector2.zero;
            levelUpWaveRoot.sizeDelta = Vector2.one;

            if (abilityVisualRoot != null)
                levelUpWaveRoot.SetSiblingIndex(abilityVisualRoot.GetSiblingIndex());
        }

        ReparentWaveVisual(abilityVisualRoot);

        if (vfxComponent == null)
            return;

        Transform vfxPresentationRoot = vfxComponent.transform;
        while (vfxPresentationRoot.parent != null && vfxPresentationRoot.parent != transform)
            vfxPresentationRoot = vfxPresentationRoot.parent;

        ReparentWaveVisual(vfxPresentationRoot as RectTransform);
    }

    private void ReparentWaveVisual(RectTransform _visualRoot)
    {
        if (_visualRoot == null || levelUpWaveRoot == null || _visualRoot == levelUpWaveRoot)
            return;

        if (_visualRoot.parent == transform)
            _visualRoot.SetParent(levelUpWaveRoot, false);
    }

    private static float EaseOutCubic(float _progress)
    {
        float inverse = 1f - Mathf.Clamp01(_progress);
        return 1f - inverse * inverse * inverse;
    }

    private static float EaseOutBack(float _progress, float _overshoot)
    {
        float shifted = Mathf.Clamp01(_progress) - 1f;
        return 1f + (_overshoot + 1f) * shifted * shifted * shifted +
               _overshoot * shifted * shifted;
    }

    // 특성 노드의 내부 그림을 외부에서 교체한다.
    private void SetPicture(Sprite _sprite)
    {
        if (abilityPlusImage != null)
            abilityPlusImage.gameObject.SetActive(NewGamePlusSkillTypes.ShowsPlus(skillType));

        if (abilityPictureImage == null)
            return;

        abilityPictureImage.sprite = _sprite != null ? _sprite : defaultPictureSprite;
    }

    private void SetLevelBadgeSprite(Sprite _sprite)
    {
        CacheLevelImageIfNeeded();
        if (abilityLevelImage == null)
            return;

        bool shouldShow = levelBadge != AbilityLevelBadgeType.None && _sprite != null;
        abilityLevelImage.gameObject.SetActive(shouldShow);
        abilityLevelImage.sprite = shouldShow ? _sprite : null;
    }

    // 노드가 포인터 이벤트를 전달할 상위 능력 UI 컴포넌트를 연결한다.
    public void BindOwner(UI_TentAbilityComponent _owner)
    {
        owner = _owner;
    }

    public void SetProgressionVisible(bool _visible)
    {
        if (progressionVisible == _visible)
            return;

        progressionVisible = _visible;
        RefreshActiveState();
    }

    public void SetViewportVisible(bool _visible)
    {
        if (viewportVisible == _visible)
            return;

        viewportVisible = _visible;
        RefreshActiveState();
    }

    private void RefreshActiveState()
    {
        bool shouldBeActive = progressionVisible && viewportVisible;
        if (gameObject.activeSelf != shouldBeActive)
            gameObject.SetActive(shouldBeActive);
    }

    public void SetInteractionShakeCompensation(Vector2 _compensation)
    {
        // 보정값이 직전과 같으면 터치 영역 이동량이 0이다. 참조 캐시와 레이캐스트 정리도 첫 호출과 Awake·OnEnable·SetVisualVisible에서
        // 이미 끝나 있으므로 건너뛴다(흔들림이 없는 동안 줌·패드 화면 이동 때마다 모든 노드가 자식 그래픽을 다시 훑던 비용을 없앤다).
        if (hasAppliedInteractionShakeCompensation &&
            _compensation.x == interactionShakeCompensation.x &&
            _compensation.y == interactionShakeCompensation.y)
        {
            return;
        }

        CacheInteractionReferences();
        if (abilityNodeTouchArea == null)
            return;

        abilityNodeTouchArea.anchoredPosition += _compensation - interactionShakeCompensation;
        interactionShakeCompensation = _compensation;
        hasAppliedInteractionShakeCompensation = true;
    }

    // JSON에서 읽은 노드 정의를 현재 프리팹 인스턴스에 반영한다.
    public void ApplyDefinition(AbilityNodeDefinitionJson _definition, SkillType _skillType, string _displayName, Sprite _pictureSprite, Sprite _levelBadgeSprite, float _gridCellSize)
    {
        if (_definition == null)
            return;

        skillType = _skillType;
        DescriptionLocId = _definition.descriptionLocId;
        displayName = _displayName;
        importantNodeLoopEffectInitialized = false;
        RefreshImportantNodeClassification();
        levelBadge = ParseLevelBadge(_definition.levelBadge);
        requiredPrestigeLevel = Mathf.Max(_definition.requiredPrestigeLevel, 0);
        currentLevel = 0;
        gridPosition = new Vector2Int(_definition.gridX, _definition.gridY);
        parentSkillTypes = ConvertParentSkillTypes(_definition.GetParentSkillTypeNames());

        SetPicture(_pictureSprite);
        SetLevelBadgeSprite(_levelBadgeSprite);
        ApplyLevelProgressBar(0, 0);
        ApplyAnchoredPosition(_gridCellSize);
    }

    public void ApplyLocalizedText(string _displayName)
    {
        displayName = _displayName;
        RefreshImportantNodeClassification();
    }

    // 노드의 JSON 기반 그리드 좌표를 실제 UI 좌표로 변환해 적용한다.
    private void ApplyAnchoredPosition(float _gridCellSize)
    {
        RectTransform rectTransform = transform as RectTransform;
        if (rectTransform == null)
            return;

        Vector2 anchoredPosition = new Vector2(gridPosition.x * _gridCellSize, gridPosition.y * _gridCellSize);
        rectTransform.anchoredPosition = new Vector2(
            Mathf.Round(anchoredPosition.x),
            Mathf.Round(anchoredPosition.y));
    }

    // 부모 스킬 문자열 목록을 SkillType 배열로 변환한다.
    private SkillType[] ConvertParentSkillTypes(string[] _parentSkillTypeNames)
    {
        if (_parentSkillTypeNames == null || _parentSkillTypeNames.Length == 0)
            return Array.Empty<SkillType>();

        SkillType[] result = new SkillType[_parentSkillTypeNames.Length];

        for (int i = 0; i < _parentSkillTypeNames.Length; i++)
        {
            if (Enum.TryParse(_parentSkillTypeNames[i], true, out SkillType parsedSkillType))
                result[i] = parsedSkillType;
            else
                result[i] = SkillType.None;
        }

        return result;
    }

    private AbilityLevelBadgeType ParseLevelBadge(string _levelBadge)
    {
        if (string.IsNullOrWhiteSpace(_levelBadge))
            return AbilityLevelBadgeType.None;

        return Enum.TryParse(_levelBadge, true, out AbilityLevelBadgeType parsedLevelBadge)
            ? parsedLevelBadge
            : AbilityLevelBadgeType.None;
    }

    private void CacheLevelImageIfNeeded()
    {
        if (abilityLevelImage != null)
            return;

        Image[] images = GetComponentsInChildren<Image>(true);
        for (int i = 0; i < images.Length; i++)
        {
            if (images[i] != null && images[i].gameObject.name == "AbilityLevel")
            {
                abilityLevelImage = images[i];
                return;
            }
        }
    }

    // 현재 레벨이 1 이상인지 반환한다.
    public bool IsUnlockedByLevel()
    {
        return currentLevel > 0;
    }

    // 현재 레벨을 외부에서 직접 반영한다.
    public void SetCurrentLevel(int _currentLevel)
    {
        currentLevel = Mathf.Max(_currentLevel, 0);
    }

    public void ApplyLevelProgressBar(int _currentLevel, int _maxLevel)
    {
        if (abilityBarImage == null)
            return;

        bool shouldShow = _currentLevel > 0 && _maxLevel > 0 && _currentLevel < _maxLevel;
        abilityBarImage.gameObject.SetActive(shouldShow);
        if (shouldShow == false)
            return;

        RectTransform barRectTransform = abilityBarImage.rectTransform;
        if (barRectTransform == null)
            return;

        float levelRatio = Mathf.Clamp01((float)_currentLevel / _maxLevel);
        Vector2 sizeDelta = barRectTransform.sizeDelta;
        sizeDelta.y = Mathf.Round(AbilityBarMaxHeight * levelRatio);
        barRectTransform.sizeDelta = sizeDelta;
    }

    // 현재 노드의 테두리/배경 표시 상태를 갱신한다.
    public void ApplyVisualState(Color _baseColor, bool _canApply, bool _completed)
    {
        canApplyVisual = _canApply;
        completedVisual = _completed;
        currentNodeFrameColor = _baseColor;

        if (abilityBaseImage != null)
        {
            _baseColor.a = visualHidden ? 0f : _baseColor.a;
            abilityBaseImage.color = _baseColor;
        }

        RefreshImportantNodeEffect();
    }

    public void SetVisualVisible(bool _visible)
    {
        visualHidden = _visible == false;
        CacheInteractionReferences();
        SetTouchAreaRaycastTarget(_visible);

        if (false == _visible)
        {
            CancelHoverState();
            consumedRapidClick = false;
        }

        ApplyImageAlpha(abilityBaseImage, _visible ? 1f : 0f);
        ApplyImageAlpha(abilityBackgroundImage, _visible ? 1f : 0f);
        ApplyImageAlpha(abilityPictureImage, _visible ? 1f : 0f);
        ApplyImageAlpha(abilityPlusImage, _visible ? 1f : 0f);
        ApplyImageAlpha(abilityLevelImage, _visible ? 1f : 0f);
        UpdateAreaIconVisibility();
        RefreshImportantNodeEffect();
    }

    private void CacheAbilityBaseEffectReference()
    {
        if (abilityBaseEffect == null && abilityBaseImage != null)
            abilityBaseEffect = abilityBaseImage.GetComponent<UIEffect>();
    }

    private void RefreshImportantNodeClassification()
    {
        isImportantNode = HasMarkupTag(displayName);
        RefreshImportantNodeEffect();
    }

    private void RefreshImportantNodeEffect()
    {
        CacheAbilityBaseEffectReference();
        bool shouldEnable = isImportantNode && visualHidden == false;
        if (abilityBaseEffect != null)
        {
            if (shouldEnable == false)
            {
                abilityBaseEffect.enabled = false;
            }
            else
            {
                abilityBaseEffect.edgeMode = EdgeMode.Shiny;
                abilityBaseEffect.edgeWidth = 0.5f;
                abilityBaseEffect.edgeColorFilter = ColorFilter.Replace;
                abilityBaseEffect.edgeShinyRate = 0.5f;
                abilityBaseEffect.edgeShinyWidth = 0.4f;
                abilityBaseEffect.edgeShinyAutoPlaySpeed = 0.75f;
                abilityBaseEffect.edgeColor = GetImportantNodeShinyColor();
                abilityBaseEffect.enabled = true;
            }
        }

        RefreshImportantNodeLoopEffect();
    }

    private Color GetImportantNodeShinyColor()
    {
        return completedVisual
            ? CompletedShinyColor
            : canApplyVisual
                ? CanApplyHighlightColor
                : CannotApplyShinyColor;
    }

    private void CacheImportantNodeLoopEffectReferences()
    {
        if (importantNodeLoopEffectFirstImage == null)
        {
            Transform firstTransform = FindChildRecursive(transform, "LoopEffect_First");
            if (firstTransform != null)
                importantNodeLoopEffectFirstImage = firstTransform.GetComponent<Image>();
        }

        if (importantNodeLoopEffectSecondImage == null)
        {
            Transform secondTransform = FindChildRecursive(transform, "LoopEffect_Second");
            if (secondTransform != null)
                importantNodeLoopEffectSecondImage = secondTransform.GetComponent<Image>();
        }

        if (importantNodeLoopEffectFirstImage != null)
            importantNodeLoopEffectFirstImage.raycastTarget = false;

        if (importantNodeLoopEffectSecondImage != null)
            importantNodeLoopEffectSecondImage.raycastTarget = false;
    }

    private void RefreshImportantNodeLoopEffect()
    {
        CacheImportantNodeLoopEffectReferences();
        bool shouldPlay = isImportantNode
            && visualHidden == false
            && isActiveAndEnabled
            && importantNodeLoopEffectFrames != null
            && importantNodeLoopEffectFrames.Length > 0;

        if (shouldPlay == false)
        {
            StopImportantNodeLoopEffect();
            return;
        }

        if (importantNodeLoopEffectInitialized == false)
        {
            importantNodeLoopEffectFirstFrameIndex = UnityEngine.Random.Range(0, importantNodeLoopEffectFrames.Length);
            importantNodeLoopEffectSecondFrameIndex = UnityEngine.Random.Range(0, importantNodeLoopEffectFrames.Length);
            importantNodeLoopEffectElapsed = 0f;
            importantNodeLoopEffectInitialized = true;
        }

        importantNodeLoopEffectPlaying = true;
        SetImportantNodeLoopEffectVisible(true);
        ApplyImportantNodeLoopEffectColors();
        ApplyImportantNodeLoopEffectFrames();
    }

    private void UpdateImportantNodeLoopEffect()
    {
        if (importantNodeLoopEffectPlaying == false
            || importantNodeLoopEffectFrames == null
            || importantNodeLoopEffectFrames.Length == 0)
        {
            return;
        }

        float frameDuration = 1f / Mathf.Max(1f, importantNodeLoopEffectFrameRate);
        importantNodeLoopEffectElapsed += Time.unscaledDeltaTime;
        int advancedFrameCount = Mathf.FloorToInt(importantNodeLoopEffectElapsed / frameDuration);
        if (advancedFrameCount <= 0)
            return;

        importantNodeLoopEffectElapsed -= advancedFrameCount * frameDuration;
        importantNodeLoopEffectFirstFrameIndex =
            (importantNodeLoopEffectFirstFrameIndex + advancedFrameCount) % importantNodeLoopEffectFrames.Length;
        importantNodeLoopEffectSecondFrameIndex =
            (importantNodeLoopEffectSecondFrameIndex + advancedFrameCount) % importantNodeLoopEffectFrames.Length;
        ApplyImportantNodeLoopEffectFrames();
    }

    private void StopImportantNodeLoopEffect()
    {
        importantNodeLoopEffectPlaying = false;
        importantNodeLoopEffectElapsed = 0f;
        SetImportantNodeLoopEffectVisible(false);
    }

    private void SetImportantNodeLoopEffectVisible(bool _visible)
    {
        if (importantNodeLoopEffectFirstImage != null)
            importantNodeLoopEffectFirstImage.gameObject.SetActive(_visible);

        if (importantNodeLoopEffectSecondImage != null)
            importantNodeLoopEffectSecondImage.gameObject.SetActive(_visible);
    }

    private void ApplyImportantNodeLoopEffectColors()
    {
        if (importantNodeLoopEffectFirstImage != null)
            importantNodeLoopEffectFirstImage.color = currentNodeFrameColor;

        if (importantNodeLoopEffectSecondImage != null)
            importantNodeLoopEffectSecondImage.color = GetImportantNodeShinyColor();
    }

    private void ApplyImportantNodeLoopEffectFrames()
    {
        if (importantNodeLoopEffectFrames == null || importantNodeLoopEffectFrames.Length == 0)
            return;

        if (importantNodeLoopEffectFirstImage != null)
            importantNodeLoopEffectFirstImage.sprite = importantNodeLoopEffectFrames[importantNodeLoopEffectFirstFrameIndex];

        if (importantNodeLoopEffectSecondImage != null)
            importantNodeLoopEffectSecondImage.sprite = importantNodeLoopEffectFrames[importantNodeLoopEffectSecondFrameIndex];
    }

    private void SortImportantNodeLoopEffectFrames()
    {
        if (importantNodeLoopEffectFrames != null && importantNodeLoopEffectFrames.Length > 1)
            SortSpriteFramesByName(importantNodeLoopEffectFrames);
    }

    private static bool HasMarkupTag(string _text)
    {
        if (string.IsNullOrEmpty(_text))
            return false;

        int tagStartIndex = _text.IndexOf('<');
        return tagStartIndex >= 0 && _text.IndexOf('>', tagStartIndex + 1) > tagStartIndex;
    }

    public void PlayUnlockAppearMotion()
    {
        PlayClickMotion();
    }

    public void PlayMaxLevelUpEffect()
    {
        StopMaxLevelUpEffect();
        CacheMaxLevelUpEffectReference();
        if (maxLevelUpEffectImage == null || maxLevelUpEffectFrames == null || maxLevelUpEffectFrames.Length == 0)
            return;

        maxLevelUpEffectImage.raycastTarget = false;
        maxLevelUpEffectImage.sprite = maxLevelUpEffectFrames[0];
        maxLevelUpEffectImage.gameObject.SetActive(true);

        maxLevelUpEffectActiveFrameRate = Mathf.Max(1f, maxLevelUpEffectFrameRate);
        float duration = maxLevelUpEffectFrames.Length / maxLevelUpEffectActiveFrameRate;
        maxLevelUpEffectLastFrameIndex = 0;
        maxLevelUpEffectTween = DOVirtual.Float(0f, duration, duration, UpdateMaxLevelUpEffectFrame)
        .SetEase(Ease.Linear)
        .SetUpdate(true)
        .OnComplete(CompleteMaxLevelUpEffect);
    }

    private void UpdateMaxLevelUpEffectFrame(float _elapsedTime)
    {
        int _frameIndex = Mathf.Min(
            Mathf.FloorToInt(_elapsedTime * maxLevelUpEffectActiveFrameRate),
            maxLevelUpEffectFrames.Length - 1);
        if (_frameIndex == maxLevelUpEffectLastFrameIndex)
            return;

        maxLevelUpEffectLastFrameIndex = _frameIndex;
        maxLevelUpEffectImage.sprite = maxLevelUpEffectFrames[_frameIndex];
    }

    private void CompleteMaxLevelUpEffect()
    {
        maxLevelUpEffectTween = null;
        HideMaxLevelUpEffect();
    }

    private void StopMaxLevelUpEffect()
    {
        if (maxLevelUpEffectTween != null && maxLevelUpEffectTween.IsActive())
            maxLevelUpEffectTween.Kill(false);

        maxLevelUpEffectTween = null;
        HideMaxLevelUpEffect();
    }

    private void HideMaxLevelUpEffect()
    {
        if (maxLevelUpEffectImage != null)
            maxLevelUpEffectImage.gameObject.SetActive(false);
    }

    private void CacheMaxLevelUpEffectReference()
    {
        if (maxLevelUpEffectImage == null)
        {
            Transform effectTransform = FindChildRecursive(transform, "MaxLevelUpEffect");
            if (effectTransform != null)
                maxLevelUpEffectImage = effectTransform.GetComponent<Image>();
        }

        if (maxLevelUpEffectImage != null)
            maxLevelUpEffectImage.raycastTarget = false;
    }

    private void SortMaxLevelUpEffectFrames()
    {
        if (maxLevelUpEffectFrames != null && maxLevelUpEffectFrames.Length > 1)
            SortSpriteFramesByName(maxLevelUpEffectFrames);
    }

    // 이미 CompareSpriteFrameNames 기준으로 엄격한 오름차순(같은 순위 없음)이면 정렬 결과가 입력 그대로이므로 정렬을 건너뛴다.
    // 아니면 원래처럼 정렬한다(노드가 처음 켜질 때마다 비교 한 번에 이름 문자열을 여러 번 새로 받던 비용을 줄인다).
    private static void SortSpriteFramesByName(Sprite[] _frames)
    {
        if (IsStrictlyAscendingByFrameName(_frames))
            return;

        Array.Sort(_frames, CompareSpriteFrameNames);
    }

    private static bool IsStrictlyAscendingByFrameName(Sprite[] _frames)
    {
        Sprite previousSprite = _frames[0];
        string previousName = previousSprite == null ? string.Empty : previousSprite.name;
        int previousIndex = GetSpriteFrameIndex(previousSprite, previousName);

        for (int i = 1; i < _frames.Length; i++)
        {
            Sprite currentSprite = _frames[i];
            string currentName = currentSprite == null ? string.Empty : currentSprite.name;
            int currentIndex = GetSpriteFrameIndex(currentSprite, currentName);

            // CompareSpriteFrameNames(previous, current) < 0 과 같은 판정
            int indexComparison = previousIndex.CompareTo(currentIndex);
            if (indexComparison > 0)
                return false;

            if (indexComparison == 0 && string.CompareOrdinal(previousName, currentName) >= 0)
                return false;

            previousName = currentName;
            previousIndex = currentIndex;
        }

        return true;
    }

    private static int CompareSpriteFrameNames(Sprite _left, Sprite _right)
    {
        int leftIndex = GetSpriteFrameIndex(_left);
        int rightIndex = GetSpriteFrameIndex(_right);
        int indexComparison = leftIndex.CompareTo(rightIndex);
        if (indexComparison != 0)
            return indexComparison;

        string leftName = _left == null ? string.Empty : _left.name;
        string rightName = _right == null ? string.Empty : _right.name;
        return string.CompareOrdinal(leftName, rightName);
    }

    private static int GetSpriteFrameIndex(Sprite _sprite)
    {
        if (_sprite == null || string.IsNullOrEmpty(_sprite.name))
            return int.MaxValue;

        string spriteName = _sprite.name;
        int digitStart = spriteName.Length;
        while (digitStart > 0 && char.IsDigit(spriteName[digitStart - 1]))
            digitStart--;

        if (digitStart >= spriteName.Length)
            return int.MaxValue;

        return int.TryParse(spriteName.Substring(digitStart), out int frameIndex)
            ? frameIndex
            : int.MaxValue;
    }

    // GetSpriteFrameIndex(_sprite)와 같은 계산을 이미 읽어 둔 이름으로 한다.
    private static int GetSpriteFrameIndex(Sprite _sprite, string _spriteName)
    {
        if (_sprite == null || string.IsNullOrEmpty(_spriteName))
            return int.MaxValue;

        string spriteName = _spriteName;
        int digitStart = spriteName.Length;
        while (digitStart > 0 && char.IsDigit(spriteName[digitStart - 1]))
            digitStart--;

        if (digitStart >= spriteName.Length)
            return int.MaxValue;

        return int.TryParse(spriteName.Substring(digitStart), out int frameIndex)
            ? frameIndex
            : int.MaxValue;
    }

    // 마우스가 노드 위에 올라오면 상위 컴포넌트에 툴팁 표시를 요청한다.
    public void OnPointerEnter(PointerEventData eventData)
    {
        isPointerInside = true;
        if (owner != null && false == owner.IsMouseKeyboardControlMode)
            return;

        if (owner != null && owner.CanShowNodeHover(this) == false)
            return;

        BeginHover();
    }

    // 마우스가 노드 밖으로 나가면 상위 컴포넌트에 툴팁 숨김을 요청한다.
    public void OnPointerExit(PointerEventData eventData)
    {
        isPointerInside = false;
        if (owner != null && false == owner.IsMouseKeyboardControlMode)
            return;

        if (IsPointerInside)
            return;

        if (owner != null && owner.ShouldKeepNodeHoverCaptured(this))
            return;

        EndHover();
    }

    // 패드 가상 커서는 EventSystem의 실제 포인터가 아니므로 별도 진입점을 사용한다.
    // 마우스가 같은 노드 위에 남아 있을 수 있어 두 Hover 상태를 따로 기억한다.
    public void SetPadCursorHover(bool _isInside)
    {
        if (isPadCursorInside == _isInside)
            return;

        isPadCursorInside = _isInside;

        if (IsPointerInside)
        {
            if (owner == null || owner.CanShowNodeHover(this))
                BeginHover();

            return;
        }

        if (owner != null && owner.ShouldKeepNodeHoverCaptured(this))
            return;

        EndHover();
    }

    public bool ContainsScreenPoint(Vector2 _screenPosition, Camera _eventCamera)
    {
        CacheInteractionReferences();
        RectTransform _hitArea = abilityNodeTouchArea != null ? abilityNodeTouchArea : RectTransform;
        return _hitArea != null && RectTransformUtility.RectangleContainsScreenPoint(_hitArea, _screenPosition, _eventCamera);
    }

    // 어느 마우스 버튼이든 노드에서 눌리면 Hover를 캡처한다. 레벨업 입력은 좌클릭만 처리한다.
    public void OnPointerDown(PointerEventData eventData)
    {
        if (owner != null && false == owner.IsMouseKeyboardControlMode)
            return;

        owner?.CaptureNodeHover(this);

        if (eventData != null && eventData.button != PointerEventData.InputButton.Left)
            return;

#if UNITY_EDITOR
        if (IsShiftPressed())
        {
            consumedRapidClick = true;
            owner?.StartAutoNodeLevelUp(this, IsControlPressed());
            return;
        }
#endif
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (owner != null && false == owner.IsMouseKeyboardControlMode)
            return;

        owner?.ReleaseNodeHoverCapture(this);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (owner != null && false == owner.IsMouseKeyboardControlMode)
            return;

        if (eventData != null && eventData.button != PointerEventData.InputButton.Left)
            return;

        if (consumedRapidClick)
        {
            consumedRapidClick = false;
            return;
        }

        if (IsDraggedClick(eventData))
            return;

        SubmitLevelUpRequest(true);
    }

    /// <summary>
    /// 패드 가상 커서의 A/× 입력을 마우스 좌클릭과 완전히 같은 특성 요청·연출 경로로 보냅니다.
    /// </summary>
    public void SubmitPadSelection()
    {
        if (owner == null || owner.IsMouseKeyboardControlMode)
            return;

        SubmitLevelUpRequest(false);
    }

    /// <summary>
    /// 패드 모드로 바뀔 때 실제 마우스 포인터 위치는 보존하되, 마우스 전용 Hover 연출만 정리합니다.
    /// 키보드/마우스 모드로 돌아오면 RefreshHoverAfterCapture가 같은 위치의 Hover를 복원합니다.
    /// </summary>
    public void SuspendPointerHoverForPadMode()
    {
        if (false == isPadCursorInside)
            EndHover();
    }

    private void SubmitLevelUpRequest(bool _allowEditorModifiers)
    {
        // 가격 소팅으로 흐려진 노드는 호버·툴팁이 뜨지 않으므로 패드처럼 마우스 클릭으로도 강화하지 않는다.
        if (visualHidden || IsCostFilterDimmed)
            return;

        bool isApproved;
#if UNITY_EDITOR
        isApproved = owner != null && (_allowEditorModifiers && IsControlPressed()
            ? owner.TryRequestNodeLevelUpWithoutCost(this)
            : owner.TryRequestNodeLevelUp(this));
#else
        isApproved = owner != null && owner.TryRequestNodeLevelUp(this);
#endif
        if (true == isApproved)
            PlayClickRequestMotion();
        else
            PlayRejectedRequestMotion();
    }

#if UNITY_EDITOR
    private bool IsShiftPressed()
    {
        Keyboard keyboard = Keyboard.current;
        return keyboard != null &&
               (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
    }

    private bool IsControlPressed()
    {
        Keyboard keyboard = Keyboard.current;
        return keyboard != null &&
               (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed);
    }
#endif

    private bool IsDraggedClick(PointerEventData _eventData)
    {
        if (_eventData == null)
            return false;

        float threshold = Mathf.Max(0f, clickCancelDragThreshold);
        if (threshold <= 0f)
            return false;

        Vector2 dragDelta = _eventData.position - _eventData.pressPosition;
        return dragDelta.sqrMagnitude > threshold * threshold;
    }

    public void PlayClickRequestMotion()
    {
        PlayClickMotion();
        PlayApprovedNodeEffect();
    }

    // 특성 찍기에 성공했을 때 노드 이펙트를 재생하는 자리.
    private void PlayApprovedNodeEffect()
    {
        owner?.PlaySharedNodeEffect(
            levelUpImpactTag,
            transform,
            CanApplyHighlightColor,
            effectLayerTag,
            2);
    }

    public void PlayRejectedRequestMotion()
    {
        PlayNonPassClickMotion();
    }

    private void PlayHoverMotion()
    {
        if (null == motionPlayer || string.IsNullOrEmpty(hoverMotionTag))
            return;

        if (motionPlayer.IsPlaying(hoverMotionTag))
            return;

        ResetEntryMotion(clickMotionEntry);
        ResetEntryMotion(unHoverMotionEntry);
        ResetEntryMotion(nonPassClickMotionEntry);
        hoverMotionEntry = motionPlayer.Play(hoverMotionTag, bReset: resetCurrentMotionBeforePlay);
    }

    private void PlayUnHoverMotion()
    {
        if (null == motionPlayer || string.IsNullOrEmpty(unHoverMotionTag))
            return;

        if (IsClickMotionPlaying())
            return;

        ResetEntryMotion(hoverMotionEntry);
        unHoverMotionEntry = motionPlayer.Play(unHoverMotionTag, bReset: resetCurrentMotionBeforePlay);
    }

    private void PlayClickMotion()
    {
        if (null == motionPlayer || string.IsNullOrEmpty(clickMotionTag))
            return;

        ResetEntryMotion(hoverMotionEntry);
        ResetEntryMotion(unHoverMotionEntry);
        ResetEntryMotion(nonPassClickMotionEntry);
        clickMotionEntry = motionPlayer.Play(clickMotionTag, bReset: resetCurrentMotionBeforePlay);
    }

    private void PlayNonPassClickMotion()
    {
        if (null == motionPlayer || string.IsNullOrEmpty(nonPassClickMotionTag))
            return;

        ResetEntryMotion(hoverMotionEntry);
        ResetEntryMotion(unHoverMotionEntry);
        ResetEntryMotion(clickMotionEntry);
        nonPassClickMotionEntry = motionPlayer.Play(nonPassClickMotionTag, bReset: resetCurrentMotionBeforePlay);
    }

    private void ResetEntryMotion(MotionEntry _entry)
    {
        if (null == motionPlayer || null == _entry)
            return;

        motionPlayer.SettingEntryMotion(_entry, true, true);
    }

    private void ApplyImageAlpha(Image _image, float _alpha)
    {
        if (_image == null)
            return;

        Color color = _image.color;
        color.a = _alpha;
        _image.color = color;
    }

    private bool IsClickMotionPlaying()
    {
        if (motionPlayer == null)
            return false;

        bool isClickPlaying = string.IsNullOrEmpty(clickMotionTag) == false &&
                              motionPlayer.IsPlaying(clickMotionTag);
        bool isNonPassClickPlaying = string.IsNullOrEmpty(nonPassClickMotionTag) == false &&
                                     motionPlayer.IsPlaying(nonPassClickMotionTag);

        return isClickPlaying || isNonPassClickPlaying;
    }

    public void RefreshHoverAfterCapture()
    {
        if (isPointerInside && (owner == null || owner.CanShowNodeHover(this)))
            BeginHover();
        else
            EndHover();
    }

    private void BeginHover()
    {
        if (isPointerHovering || IsCostFilterDimmed)
            return;

        isPointerHovering = true;
        owner?.PlayNodeHoverSound();
        owner?.ShowSelectionCursor(this);
        owner?.ShowToolTip(this);
        PlayHoverMotion();
    }

    private void EndHover(bool immediate = false)
    {
        if (isPointerHovering == false)
            return;

        isPointerHovering = false;
        owner?.HideSelectionCursor(this, immediate);
        owner?.HideToolTip(this, immediate);
        if (immediate)
        {
            ResetEntryMotion(hoverMotionEntry);
            ResetEntryMotion(unHoverMotionEntry);
        }
        else
        {
            PlayUnHoverMotion();
        }
    }

    private void CacheInteractionReferences()
    {
        if (abilityNodeTouchArea == null)
            abilityNodeTouchArea = FindChildRecursive(transform, "AbilityNode_TouchArea") as RectTransform;

        if (abilityVisualRoot == null)
            abilityVisualRoot = FindChildRecursive(transform, "AbilityVisual") as RectTransform;

        if (motionPlayer == null)
            motionPlayer = GetComponentInChildren<ObjectMotionPlayer>(true);

        if (vfxComponent == null)
            vfxComponent = GetComponentInChildren<VFXComponent>(true);

        if (EnsureTouchAreaRaycastTarget())
            DisableVisualRaycasts();
    }

    private bool EnsureTouchAreaRaycastTarget()
    {
        if (abilityNodeTouchArea == null)
            return false;

        Image touchAreaImage = abilityNodeTouchArea.GetComponent<Image>();
        if (touchAreaImage != null)
            touchAreaImage.raycastTarget = visualHidden == false;

        return touchAreaImage != null;
    }

    private void SetTouchAreaRaycastTarget(bool _enabled)
    {
        if (abilityNodeTouchArea == null)
            return;

        Image touchAreaImage = abilityNodeTouchArea.GetComponent<Image>();
        if (touchAreaImage != null)
            touchAreaImage.raycastTarget = _enabled;
    }

    private void DisableVisualRaycasts()
    {
        if (abilityVisualRoot == null)
            return;

        // 배열 할당 없이 같은 목록(같은 순서)을 받는다.
        abilityVisualRoot.GetComponentsInChildren(true, visualRaycastGraphicBuffer);
        for (int i = 0; i < visualRaycastGraphicBuffer.Count; i++)
            visualRaycastGraphicBuffer[i].raycastTarget = false;
        visualRaycastGraphicBuffer.Clear();
    }

    private Transform FindChildRecursive(Transform root, string childName)
    {
        if (root == null)
            return null;

        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (child.name == childName)
                return child;

            Transform result = FindChildRecursive(child, childName);
            if (result != null)
                return result;
        }

        return null;
    }

    private void CancelHoverState()
    {
        isPointerInside = false;
        isPadCursorInside = false;
        owner?.NotifyNodeHoverUnavailable(this);

        if (isPointerHovering)
        {
            isPointerHovering = false;
            owner?.HideSelectionCursor(this);
            owner?.HideToolTip(this);
        }
    }
}
