using System.Collections.Generic;
using DG.Tweening;
using NaughtyAttributes;
using PresentationLayer.DOTweenAnimationSystem;
using PresentationLayer.UISystem.CustomNumber;
using UnityEngine;
using UnityEngine.UI;

#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways]
public class AbilityHUD : MonoBehaviour
{
    private const float DownTickMinimumInterval = 0.04f;
    private const float LevelUpParticleReferencePixelsPerUnit = 32.0f;
    public const int MaxPrestigeLevel = 12;
    private enum EventSpriteEffectType
    {
        LevelUpSpark,
        FontSpark,
        FlowerAppear,
        Count
    }

    [Header("UI References")]
    [SerializeField] private Image fillImage;
    [SerializeField] private FontMaker fontMakerForBar;
    [SerializeField] private Sprite maxExperienceSprite;
    [SerializeField] private FontMaker fontMakerForFlowerStack;
    [SerializeField] private ObjectMotionPlayer barFontMotionPlayer;

    [Header("Level Up Sprite Effect")]
    [SerializeField] private GameObject levelUpSpriteEffectRoot;
    [SerializeField] private Image levelUpAboveEffectImage;
    [SerializeField] private Sprite[] levelUpAboveEffectFrames;
    [SerializeField, Min(1.0f)] private float levelUpSpriteEffectFrameRate = 24.0f;

    [Header("Level Up Particle Effect")]
    [SerializeField] private Canvas abilityHUDCanvas;
    [SerializeField] private Canvas levelUpParticleCanvas;
    [SerializeField] private GameObject levelUpParticleLeftRoot;
    [SerializeField] private GameObject levelUpParticleRightRoot;
    [SerializeField] private string levelUpParticleSortingLayer = "HUD";
    [SerializeField] private int abilityHUDSortingOrder = 2;
    [SerializeField] private int levelUpParticleSortingOrder = 1;
    [SerializeField, Min(0.0f)] private float levelUpParticleEmissionDuration = 1.5f;

    [Header("Event Sprite Effects")]
    [SerializeField] private Image levelUpSparkEffectImage;
    [SerializeField] private Sprite[] levelUpSparkEffectFrames;
    [SerializeField] private Image fontSparkEffectImage;
    [SerializeField] private Sprite[] fontSparkEffectFrames;
    [SerializeField] private Image flowerAppearEffectImage;
    [SerializeField] private Sprite[] flowerAppearEffectFrames;
    [SerializeField] private Vector2 flowerAppearEffectOffset = new Vector2(0.0f, 6.0f);
    [SerializeField, Min(1.0f)] private float eventSpriteEffectFrameRate = 30.0f;

    [Header("Ability Bar")]
    [SerializeField] private int maxExperience = 50;
    [SerializeField] private int currentExperience;
    [SerializeField] private string barFontExperienceMotionTag = "Experience";
    [SerializeField] private bool resetBarFontMotionBeforePlay = true;

    [Header("Reset Effect")]
    [SerializeField] private float resetSquashDuration = 0.25f;
    [SerializeField] private Vector3 resetSquashScale = new Vector3(1.25f, 0.8f, 1.0f);
    [SerializeField] private float resetColorDuration = 1.5f;
    [SerializeField] private float resetColorFlashInterval = 0.12f;
    [SerializeField] private Color resetHighlightYellow = new Color(1.0f, 0.95f, 0.2f, 1.0f);
    [SerializeField] private Color resetHighlightRed = new Color(1.0f, 0.45f, 0.35f, 1.0f);
    [SerializeField] private Color resetFillHighlightYellow = new Color(1.0f, 0.95f, 0.2f, 1.0f);
    [SerializeField] private float resetDrainDuration = 1.5f;
    [SerializeField] private float resetShakeStrength = 1.0f;
    [SerializeField] private int resetShakeVibrato = 40;

    [Header("Prestige Lock (대지역 경험치 부족으로 레벨업이 막힘)")]
    [SerializeField] private Sprite lockSprite;

    [Header("Region Bar (대지역 경험치)")]
    [SerializeField] private AbilityRegionBar regionBar;
    [SerializeField] private RectTransform flowerPivot;
    [SerializeField] private string regionFontExperienceMotionTag = "RegionExperience";
    [SerializeField, Tooltip("대지역 바가 다 내려왔을 때 Visual 기준 Y. 숨어 있을 때는 0(프레스티지 바 뒤).")]
    private float regionBarShownY = -15.0f;
    [SerializeField] private float regionBarDropDelay = 0.15f;
    [SerializeField] private float regionBarDropDuration = 0.7f;

    [Header("Flower Stack")]
    [SerializeField] private int flowerStack;
    [SerializeField] private RectTransform flowerObjectPivot;
    [SerializeField] private GameObject flowerVisualPrefab;
    [SerializeField] private float flowerObjectMinX = -55.0f;
    [SerializeField] private float flowerObjectMaxX = 55.0f;
    [SerializeField] private int flowerObjectMinY = 0;
    [SerializeField] private int flowerObjectMaxY = 2;
    [SerializeField] private float flowerObjectRandomOffsetX = 2.0f;
    [SerializeField] private float flowerStackPopScale = 1.8f;
    [SerializeField] private float flowerStackPopDuration = 0.45f;
    [SerializeField, HideInInspector] private List<Vector2> flowerObjectPositions = new List<Vector2>();

#if UNITY_EDITOR
    // 인스펙터 테스트 버튼용 값이라 버튼과 함께 빌드에서 뺀다.
    [Header("Debug Effect Buttons (빌드에는 포함되지 않음)")]
    [SerializeField] private int debugEffectExperience = 10;
    [SerializeField] private int debugEffectMaxExperience = 50;
    [SerializeField] private int debugEffectFlowerStack = 3;
#endif

    public int CurrentExperience => currentExperience;
    public int MaxExperience => maxExperience;
    public int FlowerStack => flowerStack;

    private Sequence resetEffectSequence;
    private Sequence flowerStackPopSequence;
    private Tween levelUpSpriteEffectTween;
    private Tween levelUpParticleStopTween;
    private readonly Tween[] eventSpriteEffectTweens = new Tween[(int)EventSpriteEffectType.Count];
    private readonly Image[] activeEventSpriteEffectImages = new Image[(int)EventSpriteEffectType.Count];
    private readonly Sprite[][] activeEventSpriteEffectFrames = new Sprite[(int)EventSpriteEffectType.Count][];
    private readonly float[] activeEventSpriteEffectFrameRates = new float[(int)EventSpriteEffectType.Count];
    private readonly int[] activeEventSpriteEffectLastFrameIndices = new int[(int)EventSpriteEffectType.Count];
    private readonly List<RectTransform> spawnedFlowerObjects = new List<RectTransform>();
    private readonly List<RectTransform> pooledFlowerObjects = new List<RectTransform>();
    private RectTransform barFontRectTransform;
    private RectTransform flowerStackFontRectTransform;
    private Vector3 barFontInitialScale = Vector3.one;
    private Vector2 barFontInitialAnchoredPosition;
    private Vector3 flowerStackFontInitialScale = Vector3.one;
    private Vector2 flowerStackFontInitialAnchoredPosition;
    private Color fillInitialColor = Color.white;
    private AudioHandle downStartSoundHandle = AudioHandle.Invalid;
    private int resetDrainTargetExperience;
    private int resetTargetFlowerStack;
    private int resetStartExperience;
    private float resetFlashTweenDuration;
    private float levelUpSpriteEffectActiveFrameRate;
    private int levelUpSpriteEffectLastFrameIndex;
    private float lastDownTickSoundElapsed = float.NegativeInfinity;
    private bool playExperienceMotionAfterReset;
    private bool playFlowerDangleAfterReset;
    private ParticleSystem[] levelUpParticleSystems;
    private bool deferCanvasSortingSettings;
    private bool bMaxExperienceShown;
    private Image maxExperienceImage;

    // 대지역 경험치 표시 상태
    [System.Serializable]
    public struct RegionState
    {
        public int Region;
        public int Experience;
        public int Limit;

        public RegionState(int _region, int _experience, int _limit)
        {
            Region = Mathf.Max(0, _region);
            Limit = Mathf.Max(1, _limit);
            Experience = Mathf.Clamp(_experience, 0, Limit);
        }

        public bool IsVisible => Region > 0;

        public bool Equals(RegionState _other)
        {
            return Region == _other.Region && Experience == _other.Experience && Limit == _other.Limit;
        }
    }

    private bool bPrestigeLocked;
    private Image lockImage;
    private RegionState regionState;
    private RegionState regionResetTarget;
    private bool bRegionResetActive;
    private bool playRegionMotionAfterReset;
    private Tween regionDropTween;
    private float regionDropProgress;
    private bool bLayoutBaseCached;
    private float regionBarHiddenY;
    private Vector2 flowerPivotBasePosition;
    private Vector2 fontSparkBasePosition;
    private RectTransform regionNumberRect;
    private Vector3 regionNumberInitialScale = Vector3.one;
    private Vector2 regionNumberInitialAnchoredPosition;

    private void Awake()
    {
        // Canvas 설정은 Awake 중에 적용하면 SendMessage 경고가 발생하므로 OnEnable로 미룬다.
        deferCanvasSortingSettings = true;
        try
        {
            BindReferencesIfNeeded();
        }
        finally
        {
            deferCanvasSortingSettings = false;
        }

        SortSerializedSpriteEffectFrames();

        HideLevelUpSpriteEffect();
        StopLevelUpParticleEffect();
        HideIdleEventSpriteEffects();
        RefreshOrSchedule();
    }

    private void OnEnable()
    {
        BindReferencesIfNeeded();

        if (Application.isPlaying && (null == levelUpSpriteEffectTween || false == levelUpSpriteEffectTween.IsActive()))
            HideLevelUpSpriteEffect();

        if (Application.isPlaying && (null == levelUpParticleStopTween || false == levelUpParticleStopTween.IsActive()))
            StopLevelUpParticleEffect();

        HideIdleEventSpriteEffects();

        RefreshOrSchedule();
    }

    private void OnTransformParentChanged()
    {
        BindReferencesIfNeeded();
    }

    private void OnValidate()
    {
        SortSerializedSpriteEffectFrames();
        maxExperience = Mathf.Max(1, maxExperience);
        currentExperience = Mathf.Clamp(currentExperience, 0, maxExperience);
        flowerStack = Mathf.Max(0, flowerStack);

        // OnValidate 중 Canvas 설정을 건드리면 SendMessage 경고가 발생하므로 지연 적용한다.
        deferCanvasSortingSettings = true;
        try
        {
            BindReferencesIfNeeded();
            RefreshOrSchedule();
        }
        finally
        {
            deferCanvasSortingSettings = false;
        }
    }

    public void SetExperience(int _currentExperience)
    {
        SetExperience(_currentExperience, maxExperience);
    }

    public void SetExperience(int _currentExperience, int _maxExperience)
    {
        StopResetExperienceEffect(true);
        ClearDeferredExperienceMotion();
        maxExperience = Mathf.Max(1, _maxExperience);
        currentExperience = ClampExperience(_currentExperience);
        RefreshAbilityBar();
    }

    public void SetState(int _currentExperience, int _maxExperience, int _flowerStack)
    {
        StopResetExperienceEffect(true);
        ClearDeferredExperienceMotion();
        maxExperience = Mathf.Max(1, _maxExperience);
        currentExperience = ClampExperience(_currentExperience);
        flowerStack = Mathf.Max(0, _flowerStack);
        bMaxExperienceShown = flowerStack >= MaxPrestigeLevel;
        Refresh();
    }

    /// <summary>
    /// 연출 없이 바로 맞춘다. 대지역 바는 보여야 하면 다 내려온 자리에, 아니면 프레스티지 바 뒤에 숨긴다.
    /// </summary>
    public void SetState(int _currentExperience, int _maxExperience, int _flowerStack, bool _prestigeLocked, RegionState _region)
    {
        StopResetExperienceEffect(true);
        StopRegionDrop();
        // 바로 맞추는 호출이므로 남아 있을 수 있는 대지역 전환 표시도 끝낸다.
        bRegionResetActive = false;
        bPrestigeLocked = _prestigeLocked;
        regionState = _region;
        SetRegionDropProgress(_region.IsVisible ? 1.0f : 0.0f);
        ApplyRegionValues(_region);
        SetState(_currentExperience, _maxExperience, _flowerStack);
    }

    /// <summary>
    /// 레벨업 없이 경험치만 바뀌었을 때(특성 하나 찍음). 대지역 경험치가 바뀌었으면 대지역 숫자도 프레스티지 숫자처럼 튄다.
    /// </summary>
    public void SetExperience_Effect(int _currentExperience, int _maxExperience, bool _prestigeLocked, RegionState _region)
    {
        bPrestigeLocked = _prestigeLocked;

        if (IsResetExperienceEffectPlaying())
        {
            if (bRegionResetActive)
            {
                regionResetTarget = _region;
            }
            else if (false == regionState.Equals(_region))
            {
                regionState = _region;
                ApplyRegionValues(_region);
                playRegionMotionAfterReset = true;
            }

            SetExperience_Effect(_currentExperience, _maxExperience);
            return;
        }

        bool _regionChanged = false == regionState.Equals(_region);
        regionState = _region;
        if (_regionChanged)
            ApplyRegionValues(_region);

        SetExperience_Effect(_currentExperience, _maxExperience);

        if (_regionChanged && _region.IsVisible)
            PlayRegionExperienceMotion();
    }

    /// <summary>
    /// 프레스티지 레벨업 연출. 여러 레벨을 한 번에 올라도 한 번의 연출로 뛴다.
    /// 대지역 바는 처음 보일 때(2-1 진입) 프레스티지 바 뒤에서 내려오고, 대지역이 바뀌면 프레스티지 바와 같은 연출로 새 대지역 값으로 줄어든다.
    /// </summary>
    public void ResetExperience_Effect(int _targetExperience, int _maxExperience, int _targetFlowerStack, bool _prestigeLocked, RegionState _region)
    {
        // 앞 연출이 아직 돌고 있으면 먼저 끝난 상태로 맞춘다(대지역 값도 그 연출의 목표로 확정).
        if (IsResetExperienceEffectPlaying())
            StopResetExperienceEffect(true);

        bPrestigeLocked = _prestigeLocked;
        RegionState _previousRegion = regionState;
        bRegionResetActive = false;
        bool _playRegionMotion = false;

        if (false == _previousRegion.IsVisible && _region.IsVisible)
        {
            regionState = _region;
            ApplyRegionValues(_region);
            PlayRegionDrop();
        }
        else if (_previousRegion.IsVisible && _region.IsVisible && _previousRegion.Region != _region.Region)
        {
            regionResetTarget = _region;
            bRegionResetActive = true;
        }
        else if (false == _previousRegion.Equals(_region))
        {
            regionState = _region;
            ApplyRegionValues(_region);
            _playRegionMotion = _region.IsVisible;
        }

        ResetExperience_Effect(_targetExperience, _maxExperience, _targetFlowerStack);

        // 레벨업 연출 시작이 지연 모션 표시를 비우므로, 대지역 숫자 모션 예약은 그 뒤에 건다.
        if (_playRegionMotion)
        {
            playRegionMotionAfterReset = true;
            if (false == IsResetExperienceEffectPlaying())
                ScheduleDeferredExperienceMotion();
        }
    }

    public void CancelPresentation()
    {
        StopResetExperienceEffect(true);
        ClearDeferredExperienceMotion();
        StopRegionDrop();
        StopLevelUpSpriteEffect();
        StopLevelUpParticleEffect();
        StopAllEventSpriteEffects();
        StopDownStartSound();
        StopBarFontExperienceMotion();
        StopFlowerStackPopEffect();
        StopFlowerVisualPresentationEffects();
    }

    public void SetExperience_Effect(int _currentExperience)
    {
        SetExperience_Effect(_currentExperience, maxExperience);
    }

    public void SetExperience_Effect(int _currentExperience, int _maxExperience)
    {
        maxExperience = Mathf.Max(1, _maxExperience);
        int _clampedExperience = ClampExperience(_currentExperience);

        if (IsResetExperienceEffectPlaying())
        {
            resetDrainTargetExperience = _clampedExperience;
            playExperienceMotionAfterReset = true;
            playFlowerDangleAfterReset = true;
            return;
        }

        int _previousExperience = currentExperience;
        currentExperience = _clampedExperience;

        // TODO: Add experience number/bar animation timing here.
        RefreshAbilityBar();
        PlayBarFontExperienceMotion();

        if (currentExperience > _previousExperience)
            PlayFlowerDangleEffect();
    }

    public void ResetExperience_Effect()
    {
        ResetExperience_Effect(0, maxExperience, flowerStack + 1);
    }

    public void ResetExperience_Effect(int _targetExperience, int _maxExperience, int _targetFlowerStack)
    {
        maxExperience = Mathf.Max(1, _maxExperience);
        resetDrainTargetExperience = ClampExperience(_targetExperience);
        resetTargetFlowerStack = Mathf.Max(0, _targetFlowerStack);
        PlayResetExperienceEffect();
    }

    public void AddExperience(int _amount)
    {
        SetExperience(currentExperience + _amount);
    }

    public void SetFlowerStack(int _flowerStack)
    {
        int _targetFlowerStack = Mathf.Max(0, _flowerStack);
        if (IsResetExperienceEffectPlaying())
        {
            resetTargetFlowerStack = _targetFlowerStack;
            return;
        }

        SetFlowerStackImmediate(_targetFlowerStack);
    }

    public void SetFlowerStack_Effect(int _flowerStack)
    {
        int _targetFlowerStack = Mathf.Max(0, _flowerStack);
        if (IsResetExperienceEffectPlaying())
        {
            resetTargetFlowerStack = _targetFlowerStack;
            return;
        }

        // TODO: Add flower stack change animation timing here.
        SetFlowerStackImmediate(_targetFlowerStack);
    }

    // 인스펙터 테스트 버튼 - 에디터에서 사람이 눌러야만 실행되므로 빌드에는 넣지 않는다.
#if UNITY_EDITOR
    [Button("SetExperience_Effect")]
    private void DebugSetExperienceEffect()
    {
        SetExperience_Effect(debugEffectExperience, debugEffectMaxExperience);
    }

    [Button("ResetExperience_Effect")]
    private void DebugResetExperienceEffect()
    {
        ResetExperience_Effect();
    }

    [Button("SetFlowerStack_Effect")]
    private void DebugSetFlowerStackEffect()
    {
        SetFlowerStack_Effect(debugEffectFlowerStack);
    }
#endif

    public void Refresh()
    {
        RefreshAbilityBar();
        RefreshFlowerStack();
    }

    private void RefreshOrSchedule()
    {
#if UNITY_EDITOR
        if (false == Application.isPlaying)
        {
            ScheduleEditorRefresh();
            return;
        }
#endif

        Refresh();
    }

#if UNITY_EDITOR
    private void ScheduleEditorRefresh()
    {
        EditorApplication.delayCall -= DelayedEditorRefresh;
        EditorApplication.delayCall += DelayedEditorRefresh;
    }

    private void DelayedEditorRefresh()
    {
        EditorApplication.delayCall -= DelayedEditorRefresh;

        if (null == this || Application.isPlaying)
            return;

        BindReferencesIfNeeded();
        Refresh();
    }
#endif

    private void RefreshAbilityBar()
    {
        // 자물쇠: 프레스티지 경험치는 다 찼지만 대지역 경험치가 모자라 다음 레벨로 못 오르는 상태. 레벨업 연출 중에는 숨긴다.
        bool _showLock = bPrestigeLocked && false == bMaxExperienceShown && null != lockSprite &&
            false == IsResetExperienceEffectPlaying();

        if (null != fillImage)
        {
            fillImage.type = Image.Type.Filled;
            fillImage.fillMethod = Image.FillMethod.Horizontal;
            fillImage.fillOrigin = 0;
            fillImage.fillAmount = bMaxExperienceShown || _showLock ? 1f : Mathf.Clamp01((float)currentExperience / maxExperience);
        }

        if (null != fontMakerForBar)
        {
            if (bMaxExperienceShown && null != maxExperienceSprite)
            {
                EnsureMaxExperienceImage();
                fontMakerForBar.Clear();
                maxExperienceImage.gameObject.SetActive(true);
                SetLockImageActive(false);
            }
            else if (_showLock)
            {
                if (null != maxExperienceImage)
                    maxExperienceImage.gameObject.SetActive(false);
                fontMakerForBar.Clear();
                SetLockImageActive(true);
            }
            else
            {
                if (null != maxExperienceImage)
                    maxExperienceImage.gameObject.SetActive(false);
                SetLockImageActive(false);
                fontMakerForBar.SetFraction(currentExperience, maxExperience);
            }
        }
    }

    private void SetLockImageActive(bool _active)
    {
        if (false == _active)
        {
            if (null != lockImage && lockImage.gameObject.activeSelf)
                lockImage.gameObject.SetActive(false);
            return;
        }

        EnsureLockImage();
        if (null != lockImage && false == lockImage.gameObject.activeSelf)
            lockImage.gameObject.SetActive(true);
    }

    private void ApplyRegionValues(RegionState _region)
    {
        BindReferencesIfNeeded();
        ApplyBoundRegionValues(_region);
    }

    // 참조가 이미 잡힌 뒤에 매 프레임 부르는 곳(UpdateResetDrain)용. 그 연출은 PlayResetExperienceEffect가
    // BindReferencesIfNeeded를 부른 뒤에만 돌므로, 매 프레임 입자 목록을 다시 모으고(할당) 설정을 다시 넣지 않는다.
    private void ApplyBoundRegionValues(RegionState _region)
    {
        if (null == regionBar)
            return;

        if (regionBar.gameObject.activeSelf != _region.IsVisible)
            regionBar.gameObject.SetActive(_region.IsVisible);

        if (false == _region.IsVisible)
            return;

        regionBar.SetValues(_region.Region, _region.Experience, _region.Limit);
        if (false == bRegionResetActive)
            regionBar.ApplyBaseNumberColor();
    }

    // 2-1 진입(프레스티지 레벨 3) 때 대지역 바가 프레스티지 바 뒤에서 내려오고, 꽃 아이콘·숫자도 같은 만큼 함께 내려간다.
    private void PlayRegionDrop()
    {
        StopRegionDrop();
        SetRegionDropProgress(0.0f);
        regionDropTween = DOVirtual.Float(0.0f, 1.0f, Mathf.Max(0.01f, regionBarDropDuration), SetRegionDropProgress)
            .SetDelay(Mathf.Max(0.0f, regionBarDropDelay))
            .SetEase(Ease.OutCubic)
            .OnComplete(CompleteRegionDrop);
    }

    private void CompleteRegionDrop()
    {
        regionDropTween = null;
        SetRegionDropProgress(1.0f);
    }

    // 진행 중이던 내려오기를 멈추고 지금 상태의 최종 자리로 맞춘다.
    private void StopRegionDrop()
    {
        if (null != regionDropTween && regionDropTween.IsActive())
        {
            regionDropTween.Kill(false);
            SetRegionDropProgress(regionState.IsVisible ? 1.0f : 0.0f);
        }

        regionDropTween = null;
    }

    private void SetRegionDropProgress(float _progress)
    {
        CacheLayoutBase();
        regionDropProgress = Mathf.Clamp01(_progress);

        // 픽셀 단위로만 움직이고, 다 내려온 자리(regionBarShownY)보다 더 내려가지 않는다.
        float _offset = Mathf.Round((regionBarShownY - regionBarHiddenY) * regionDropProgress);

        if (null != regionBar)
            SetAnchoredY(regionBar.transform as RectTransform, regionBarHiddenY + _offset);

        if (null != flowerPivot)
            SetAnchoredY(flowerPivot, flowerPivotBasePosition.y + _offset);

        if (null != fontSparkEffectImage)
            SetAnchoredY(fontSparkEffectImage.rectTransform, fontSparkBasePosition.y + _offset);
    }

    private static void SetAnchoredY(RectTransform _rect, float _y)
    {
        if (null == _rect || _rect.anchoredPosition.y == _y)
            return;

        _rect.anchoredPosition = new Vector2(_rect.anchoredPosition.x, _y);
    }

    // 프리팹에 놓인 자리(대지역 바가 숨은 상태)를 기준으로 기억한다.
    private void CacheLayoutBase()
    {
        if (bLayoutBaseCached)
            return;

        BindReferencesIfNeeded();
        bLayoutBaseCached = true;
        RectTransform _regionRect = null == regionBar ? null : regionBar.transform as RectTransform;
        regionBarHiddenY = null == _regionRect ? 0.0f : _regionRect.anchoredPosition.y;
        flowerPivotBasePosition = null == flowerPivot ? Vector2.zero : flowerPivot.anchoredPosition;
        fontSparkBasePosition = null == fontSparkEffectImage ? Vector2.zero : fontSparkEffectImage.rectTransform.anchoredPosition;
    }

    // MAX 글자처럼 바 숫자 자리에 띄운다(숫자 모션이 그대로 자물쇠에도 걸린다).
    private void EnsureLockImage()
    {
        if (null != lockImage || null == fontMakerForBar || null == lockSprite)
            return;

        Transform _existing = fontMakerForBar.transform.Find("LockImage");
        if (null != _existing)
        {
            lockImage = _existing.GetComponent<Image>();
            if (null != lockImage)
                return;
        }

        GameObject _lockObject = new GameObject("LockImage", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        _lockObject.layer = fontMakerForBar.gameObject.layer;
        if (false == Application.isPlaying)
            _lockObject.hideFlags = HideFlags.DontSave;
        _lockObject.transform.SetParent(fontMakerForBar.transform, false);
        lockImage = _lockObject.GetComponent<Image>();
        lockImage.sprite = lockSprite;
        lockImage.raycastTarget = false;
        RectTransform _lockRect = lockImage.rectTransform;
        _lockRect.anchorMin = _lockRect.anchorMax = new Vector2(0.5f, 0.5f);
        // 홀수 크기(15x15)라도 픽셀 칸에 맞도록 pivot을 정수 칸에 둔다. 바 Fill 중앙(0.5, 0.5)에 맞춘다.
        Vector2 _size = lockSprite.rect.size;
        _lockRect.pivot = new Vector2(Mathf.Floor(_size.x * 0.5f) / _size.x, Mathf.Floor(_size.y * 0.5f) / _size.y);
        _lockRect.sizeDelta = _size;
        _lockRect.anchoredPosition = Vector2.zero;
    }

    private void EnsureMaxExperienceImage()
    {
        if (null != maxExperienceImage) return;

        Transform existingMax = fontMakerForBar.transform.Find("MaxExperienceImage");
        if (null != existingMax)
        {
            maxExperienceImage = existingMax.GetComponent<Image>();
            if (null != maxExperienceImage) return;
        }

        GameObject maxObject = new GameObject("MaxExperienceImage", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        maxObject.layer = fontMakerForBar.gameObject.layer;
        maxObject.transform.SetParent(fontMakerForBar.transform, false);
        maxExperienceImage = maxObject.GetComponent<Image>();
        maxExperienceImage.sprite = maxExperienceSprite;
        maxExperienceImage.raycastTarget = false;
        RectTransform maxRect = maxExperienceImage.rectTransform;
        maxRect.anchorMin = maxRect.anchorMax = maxRect.pivot = new Vector2(0.5f, 0.5f);
        maxRect.anchoredPosition = Vector2.zero;
        maxRect.sizeDelta = maxExperienceSprite.rect.size;
    }

    private int ClampExperience(int _experience)
    {
        return Mathf.Clamp(_experience, 0, maxExperience);
    }

    private void PlayResetExperienceEffect()
    {
        BindReferencesIfNeeded();
        StopResetExperienceEffect(true);
        StopBarFontExperienceMotion();
        playExperienceMotionAfterReset = false;
        playFlowerDangleAfterReset = false;

        if (null == fontMakerForBar)
        {
            // 연출 없이 끝나므로 대지역 바도 바로 목표값으로 확정한다(전환 중 표시가 남지 않게).
            FinishRegionReset();
            currentExperience = ClampExperience(resetDrainTargetExperience);
            SetFlowerStack(resetTargetFlowerStack);
            Refresh();
            return;
        }

        barFontRectTransform = fontMakerForBar.GetComponent<RectTransform>();
        if (null != barFontRectTransform)
        {
            barFontInitialScale = barFontRectTransform.localScale;
            barFontInitialAnchoredPosition = barFontRectTransform.anchoredPosition;
        }

        flowerStackFontRectTransform = null == fontMakerForFlowerStack ? null : fontMakerForFlowerStack.GetComponent<RectTransform>();
        if (null != flowerStackFontRectTransform)
        {
            flowerStackFontInitialScale = flowerStackFontRectTransform.localScale;
            flowerStackFontInitialAnchoredPosition = flowerStackFontRectTransform.anchoredPosition;
        }

        // 대지역이 바뀌는 레벨업이면 대지역 바도 프레스티지 바와 같은 연출(새 대지역 최대치로 가득 → 점멸 → 목표값으로 줄어듦)을 탄다.
        regionNumberRect = bRegionResetActive && null != regionBar ? regionBar.NumberRoot : null;
        if (null != regionNumberRect)
        {
            regionNumberInitialScale = regionNumberRect.localScale;
            regionNumberInitialAnchoredPosition = regionNumberRect.anchoredPosition;
        }

        if (bRegionResetActive)
        {
            regionState = new RegionState(regionResetTarget.Region, regionResetTarget.Limit, regionResetTarget.Limit);
            ApplyRegionValues(regionState);
        }

        // The reset begins from a visually full bar using the newly applied limit.
        // The previous limit can differ, so using the old absolute experience here
        // would make the fill jump before the drain starts.
        resetStartExperience = maxExperience;
        currentExperience = resetStartExperience;
        RefreshAbilityBar();
        lastDownTickSoundElapsed = float.NegativeInfinity;

        fillInitialColor = null == fillImage ? Color.white : fillImage.color;
        ApplyResetFlashColors(0.0f, 0.0f);

        resetEffectSequence = DOTween.Sequence();
        resetEffectSequence.AppendCallback(PlayResetStartEffects);
        resetEffectSequence.Join(BuildResetSquashTween());
        if (null != regionNumberRect)
            resetEffectSequence.Join(BuildSquashTween(regionNumberRect, regionNumberInitialScale));
        resetEffectSequence.Join(BuildResetColorFlashTween());
        resetEffectSequence.AppendCallback(PlayFlowerStackGrowEffect);
        if (resetTargetFlowerStack < MaxPrestigeLevel)
        {
            resetEffectSequence.AppendCallback(PlayDownStartSound);
            resetEffectSequence.Append(DOVirtual.Float(0.0f, 1.0f, Mathf.Max(0.0f, resetDrainDuration), UpdateResetDrain).SetEase(Ease.Linear));
        }
        else
        {
            // 꽃 성장과 숫자 팝은 끝까지 재생하며, MAX 게이지는 유지하고 색상만 원래대로 돌린다.
            resetEffectSequence.Append(DOVirtual.Float(0f, 1f,
                Mathf.Max(flowerStackPopDuration, resetDrainDuration), UpdateMaxColorReturn).SetEase(Ease.Linear));
        }
        resetEffectSequence.OnKill(RestoreResetExperienceEffectState);
        resetEffectSequence.OnComplete(CompleteResetEffect);
    }

    private void PlayResetStartEffects()
    {
        if (resetTargetFlowerStack >= MaxPrestigeLevel)
        {
            bMaxExperienceShown = true;
            RefreshAbilityBar();
        }
        Sound.PlayUI(SoundID.AbilityHUDLevelUp);
        PlayLevelUpSpriteEffect();
        PlayLevelUpParticleEffect();
        PlayEventSpriteEffect(EventSpriteEffectType.LevelUpSpark);

        if (null != barFontRectTransform)
            barFontRectTransform.DOShakeAnchorPos(
                Mathf.Max(0.0f, resetColorDuration + resetDrainDuration),
                resetShakeStrength,
                Mathf.Max(1, resetShakeVibrato),
                90.0f,
                false,
                true);

        if (null != regionNumberRect)
            regionNumberRect.DOShakeAnchorPos(
                Mathf.Max(0.0f, resetColorDuration + resetDrainDuration),
                resetShakeStrength,
                Mathf.Max(1, resetShakeVibrato),
                90.0f,
                false,
                true);
    }

    private void UpdateMaxColorReturn(float _progress)
    {
        // 점멸의 마지막 색에서 이어서 복원해 색상이 멈추거나 다시 점멸하지 않게 한다.
        fontMakerForBar?.SetGlyphColor(GetResetFontFlashColor(resetFlashTweenDuration, _progress));
        if (null != maxExperienceImage)
            maxExperienceImage.color = GetResetFontFlashColor(resetFlashTweenDuration, _progress);
        if (null != fillImage)
            fillImage.color = GetResetFillFlashColor(resetFlashTweenDuration, _progress);
    }

    private void UpdateResetDrain(float _progress)
    {
        int _targetExperience = ClampExperience(resetDrainTargetExperience);
        int _previousExperience = currentExperience;
        currentExperience = Mathf.RoundToInt(Mathf.Lerp(resetStartExperience, _targetExperience, _progress));
        TryPlayDownTickSound(
            _previousExperience,
            currentExperience,
            resetDrainDuration * _progress);
        if (bRegionResetActive)
        {
            int _regionExperience = Mathf.RoundToInt(Mathf.Lerp(regionResetTarget.Limit, regionResetTarget.Experience, _progress));
            regionState = new RegionState(regionResetTarget.Region, _regionExperience, regionResetTarget.Limit);
            ApplyBoundRegionValues(regionState);
        }

        ApplyResetFlashColors(resetColorDuration + (resetDrainDuration * _progress), _progress);
        RefreshAbilityBar();
    }

    private void CompleteResetEffect()
    {
        // 자물쇠는 연출이 끝나야 다시 보이므로 시퀀스를 먼저 비운다.
        resetEffectSequence = null;
        currentExperience = ClampExperience(resetDrainTargetExperience);
        FinishRegionReset();
        RefreshAbilityBar();
        RestoreResetExperienceEffectState();
        ScheduleDeferredExperienceMotion();
    }

    private void FinishRegionReset()
    {
        if (false == bRegionResetActive)
            return;

        bRegionResetActive = false;
        regionState = regionResetTarget;
        ApplyRegionValues(regionState);
    }

    private Tween BuildResetSquashTween()
    {
        if (null == barFontRectTransform)
            return DOVirtual.DelayedCall(Mathf.Max(0.0f, resetSquashDuration), DoNothing);

        return BuildSquashTween(barFontRectTransform, barFontInitialScale);
    }

    private Tween BuildSquashTween(RectTransform _target, Vector3 _initialScale)
    {
        float _halfDuration = Mathf.Max(0.0f, resetSquashDuration) * 0.5f;
        Vector3 _targetScale = new Vector3(
            _initialScale.x * resetSquashScale.x,
            _initialScale.y * resetSquashScale.y,
            _initialScale.z * resetSquashScale.z);

        return DOTween.Sequence()
            .Append(_target.DOScale(_targetScale, _halfDuration).SetEase(Ease.OutBack))
            .Append(_target.DOScale(_initialScale, _halfDuration).SetEase(Ease.OutBack));
    }

    private void PlayFlowerStackGrowEffect()
    {
        int _previousFlowerStack = flowerStack;
        FlowerVisual _newFlowerVisual = AddFlowerStackFromReset();
        if (flowerStack != _previousFlowerStack)
            PlayEventSpriteEffect(EventSpriteEffectType.FontSpark);

        if (null != _newFlowerVisual)
        {
            Sound.PlayUI(SoundID.AbilityHUDFlowerGrow);
            PlayEventSpriteEffect(
                EventSpriteEffectType.FlowerAppear,
                _newFlowerVisual.transform as RectTransform,
                flowerAppearEffectOffset);
        }

        if (null == flowerStackFontRectTransform)
        {
            _newFlowerVisual?.PlayGrow();
            return;
        }

        StopFlowerStackPopEffect();
        flowerStackFontRectTransform.DOKill(false);
        flowerStackFontRectTransform.localScale = flowerStackFontInitialScale;
        flowerStackFontRectTransform.anchoredPosition = flowerStackFontInitialAnchoredPosition;

        flowerStackPopSequence = DOTween.Sequence();
        flowerStackPopSequence.Append(flowerStackFontRectTransform.DOScale(flowerStackFontInitialScale * flowerStackPopScale, flowerStackPopDuration * 0.22f).SetEase(Ease.OutExpo));
        flowerStackPopSequence.Append(flowerStackFontRectTransform.DOScale(flowerStackFontInitialScale * 0.86f, flowerStackPopDuration * 0.22f).SetEase(Ease.InOutSine));
        flowerStackPopSequence.Append(flowerStackFontRectTransform.DOScale(flowerStackFontInitialScale * 1.12f, flowerStackPopDuration * 0.20f).SetEase(Ease.InOutSine));
        flowerStackPopSequence.Append(flowerStackFontRectTransform.DOScale(flowerStackFontInitialScale, flowerStackPopDuration * 0.36f).SetEase(Ease.OutBack));
        flowerStackPopSequence.OnComplete(CompleteFlowerStackPopEffect);

        _newFlowerVisual?.PlayGrow();
    }

    private void CompleteFlowerStackPopEffect()
    {
        flowerStackPopSequence = null;
    }

    private void StopFlowerStackPopEffect()
    {
        bool _wasPlaying = null != flowerStackPopSequence && flowerStackPopSequence.IsActive();
        if (_wasPlaying)
            flowerStackPopSequence.Kill(false);

        flowerStackPopSequence = null;

        if (_wasPlaying && null != flowerStackFontRectTransform)
        {
            flowerStackFontRectTransform.localScale = flowerStackFontInitialScale;
            flowerStackFontRectTransform.anchoredPosition = flowerStackFontInitialAnchoredPosition;
        }
    }

    private void StopFlowerVisualPresentationEffects()
    {
        CollectFlowerObjectLists();
        StopFlowerVisualPresentationEffects(spawnedFlowerObjects);
        StopFlowerVisualPresentationEffects(pooledFlowerObjects);
    }

    private static void StopFlowerVisualPresentationEffects(List<RectTransform> _flowerObjects)
    {
        for (int i = 0; i < _flowerObjects.Count; i++)
        {
            RectTransform _flowerObject = _flowerObjects[i];
            if (null == _flowerObject)
                continue;

            _flowerObject.GetComponent<FlowerVisual>()?.StopPresentationEffects();
        }
    }

    private void TryPlayDownTickSound(int _previousExperience, int _currentExperience, float _elapsed)
    {
        if (_currentExperience >= _previousExperience ||
            _elapsed - lastDownTickSoundElapsed < DownTickMinimumInterval)
        {
            return;
        }

        lastDownTickSoundElapsed = _elapsed;
        Sound.PlayUI(SoundID.AbilityHUDDownTick);
    }

    private void PlayDownStartSound()
    {
        StopDownStartSound();
        downStartSoundHandle = Sound.PlayTracked(
            SoundID.AbilityHUDDownStart,
            Vector3.zero,
            1.0f,
            false);
    }

    private void StopDownStartSound()
    {
        if (false == downStartSoundHandle.IsValid)
            return;

        Sound.StopTracked(downStartSoundHandle);
        downStartSoundHandle = AudioHandle.Invalid;
    }

    private Tween BuildResetColorFlashTween()
    {
        resetFlashTweenDuration = Mathf.Max(0.0f, resetColorDuration);
        return DOVirtual.Float(0.0f, resetFlashTweenDuration, resetFlashTweenDuration, UpdateResetFlashColors)
            .SetEase(Ease.Linear)
            .OnComplete(CompleteResetFlashColors);
    }

    private void UpdateResetFlashColors(float _elapsedTime)
    {
        ApplyResetFlashColors(_elapsedTime, 0.0f);
    }

    private void CompleteResetFlashColors()
    {
        ApplyResetFlashColors(resetFlashTweenDuration, 0.0f);
    }

    private static void DoNothing()
    {
    }

    private void ApplyResetFlashColors(float _elapsedTime, float _whiteBlend)
    {
        fontMakerForBar?.SetGlyphColor(GetResetFontFlashColor(_elapsedTime, _whiteBlend));
        if (null != maxExperienceImage)
            maxExperienceImage.color = GetResetFontFlashColor(_elapsedTime, _whiteBlend);

        if (null != fillImage)
            fillImage.color = GetResetFillFlashColor(_elapsedTime, _whiteBlend);

        if (bRegionResetActive && null != regionBar)
        {
            // 점멸이 끝나 갈수록 흰색 대신 대지역 바의 기본 숫자 색(가득 차면 하늘색)으로 돌아간다.
            float _flashProgress = GetResetFlashProgress(_elapsedTime);
            Color _flashColor = Color.Lerp(resetHighlightYellow, resetHighlightRed, _flashProgress);
            regionBar.SetNumberColor(Color.Lerp(_flashColor, regionBar.GetBaseNumberColor(), Mathf.Clamp01(_whiteBlend)));
            if (null != regionBar.FillImage)
            {
                Color _fillHighlight = Color.Lerp(Color.white, resetFillHighlightYellow, _flashProgress);
                regionBar.FillImage.color = Color.Lerp(_fillHighlight, Color.white, Mathf.Clamp01(_whiteBlend));
            }
        }
    }

    private Color GetResetFontFlashColor(float _elapsedTime, float _whiteBlend)
    {
        float _flashProgress = GetResetFlashProgress(_elapsedTime);
        Color _flashColor = Color.Lerp(resetHighlightYellow, resetHighlightRed, _flashProgress);
        return Color.Lerp(_flashColor, Color.white, Mathf.Clamp01(_whiteBlend));
    }

    private Color GetResetFillFlashColor(float _elapsedTime, float _whiteBlend)
    {
        float _flashProgress = GetResetFlashProgress(_elapsedTime);
        Color _highlightColor = MultiplyColor(fillInitialColor, resetFillHighlightYellow);
        Color _flashColor = Color.Lerp(fillInitialColor, _highlightColor, _flashProgress);
        return Color.Lerp(_flashColor, fillInitialColor, Mathf.Clamp01(_whiteBlend));
    }

    private float GetResetFlashProgress(float _elapsedTime)
    {
        float _flashInterval = Mathf.Max(0.01f, resetColorFlashInterval);
        return Mathf.PingPong(_elapsedTime / _flashInterval, 1.0f);
    }

    private Color MultiplyColor(Color _left, Color _right)
    {
        return new Color(
            _left.r * _right.r,
            _left.g * _right.g,
            _left.b * _right.b,
            _left.a * _right.a);
    }

    private bool IsResetExperienceEffectPlaying()
    {
        return null != resetEffectSequence && resetEffectSequence.IsActive();
    }

    private void StopResetExperienceEffect(bool _restoreState)
    {
        bool _wasPlaying = null != resetEffectSequence && resetEffectSequence.IsActive();

        if (_wasPlaying)
            resetEffectSequence.Kill(false);

        resetEffectSequence = null;

        if (_restoreState && _wasPlaying)
        {
            // 중간에 끊겨도 대지역 바는 연출이 향하던 값으로 확정한다.
            FinishRegionReset();
            RestoreResetExperienceEffectState();
        }

        if (_wasPlaying == false)
        {
            playExperienceMotionAfterReset = false;
            playFlowerDangleAfterReset = false;
            playRegionMotionAfterReset = false;
        }
    }

    private void RestoreResetExperienceEffectState()
    {
        StopLevelUpSpriteEffect();
        StopLevelUpParticleEffect();
        StopAllEventSpriteEffects();
        StopDownStartSound();
        StopBarFontExperienceMotion();

        if (null != barFontRectTransform)
        {
            barFontRectTransform.DOKill(false);
            barFontRectTransform.localScale = barFontInitialScale;
            barFontRectTransform.anchoredPosition = barFontInitialAnchoredPosition;
        }

        if (null != flowerStackFontRectTransform)
        {
            StopFlowerStackPopEffect();
            flowerStackFontRectTransform.DOKill(false);
            flowerStackFontRectTransform.localScale = flowerStackFontInitialScale;
            flowerStackFontRectTransform.anchoredPosition = flowerStackFontInitialAnchoredPosition;
        }

        StopFlowerVisualPresentationEffects();

        if (null != regionNumberRect)
        {
            regionNumberRect.DOKill(false);
            regionNumberRect.localScale = regionNumberInitialScale;
            regionNumberRect.anchoredPosition = regionNumberInitialAnchoredPosition;
            regionNumberRect = null;
        }

        if (null != regionBar)
        {
            regionBar.ApplyBaseNumberColor();
            if (null != regionBar.FillImage)
                regionBar.FillImage.color = Color.white;
        }

        fontMakerForBar?.ResetGlyphColor();
        if (null != maxExperienceImage)
            maxExperienceImage.color = Color.white;
        if (null != fillImage)
            fillImage.color = fillInitialColor;
    }

    private void RefreshFlowerStack()
    {
        if (null != fontMakerForFlowerStack)
            // 내부 프레스티지 레벨은 0부터지만 화면 숫자는 1부터 보여준다(꽃 개수는 내부 값 그대로).
            fontMakerForFlowerStack.SetNumber(flowerStack + 1);

        if (Application.isPlaying)
            SyncFlowerObjects();
#if UNITY_EDITOR
        else
            ScheduleEditorFlowerObjectSync();
#endif
    }

    private void SetFlowerStackImmediate(int _flowerStack)
    {
        flowerStack = Mathf.Max(0, _flowerStack);
        RefreshFlowerStack();
    }

#if UNITY_EDITOR
    private void ScheduleEditorFlowerObjectSync()
    {
        EditorApplication.delayCall -= DelayedEditorFlowerObjectSync;
        EditorApplication.delayCall += DelayedEditorFlowerObjectSync;
    }

    private void DelayedEditorFlowerObjectSync()
    {
        EditorApplication.delayCall -= DelayedEditorFlowerObjectSync;

        if (null == this || Application.isPlaying)
            return;

        BindReferencesIfNeeded();
        SyncFlowerObjects();
    }
#endif

    private void SyncFlowerObjects()
    {
        if (null == flowerObjectPivot)
            return;

        if (null == flowerVisualPrefab)
            return;

        flowerStack = Mathf.Max(0, flowerStack);
        EnsureFlowerObjectPositionCount(flowerStack);
        CollectFlowerObjectLists();

        for (int i = spawnedFlowerObjects.Count - 1; i >= flowerStack; i--)
            ReleaseFlowerObject(spawnedFlowerObjects[i]);

        CollectFlowerObjectLists();

        while (spawnedFlowerObjects.Count < flowerStack)
        {
            RectTransform _flowerObject = CreateFlowerObject(spawnedFlowerObjects.Count);
            if (null == _flowerObject)
                break;

            spawnedFlowerObjects.Add(_flowerObject);
        }

        int _visibleCount = Mathf.Min(flowerStack, spawnedFlowerObjects.Count);
        for (int i = 0; i < _visibleCount; i++)
        {
            RectTransform _flowerObject = spawnedFlowerObjects[i];
            if (null == _flowerObject)
                continue;

            _flowerObject.name = GetFlowerObjectName(i);
            _flowerObject.SetSiblingIndex(i);
            _flowerObject.anchorMin = new Vector2(0.5f, 0.5f);
            _flowerObject.anchorMax = new Vector2(0.5f, 0.5f);
            _flowerObject.pivot = new Vector2(0.5f, 0.5f);
            _flowerObject.anchoredPosition = flowerObjectPositions[i];
            ConfigureFlowerObject(_flowerObject, i);
        }

        SortFlowerObjectsByY();
    }

    private void EnsureFlowerObjectPositionCount(int _targetCount)
    {
        while (flowerObjectPositions.Count > _targetCount)
            flowerObjectPositions.RemoveAt(flowerObjectPositions.Count - 1);

        while (flowerObjectPositions.Count < _targetCount)
            flowerObjectPositions.Add(CreateNextFlowerObjectPosition());
    }

    private Vector2 CreateNextFlowerObjectPosition()
    {
        float _centerX = GetWidestFlowerGapCenterX();
        float _randomX = Random.Range(-flowerObjectRandomOffsetX, flowerObjectRandomOffsetX);
        float _x = Mathf.Round(Mathf.Clamp(_centerX + _randomX, flowerObjectMinX, flowerObjectMaxX));
        float _y = Mathf.Round(Random.Range(flowerObjectMinY, flowerObjectMaxY + 1));
        return new Vector2(_x, Mathf.Clamp(_y, flowerObjectMinY, flowerObjectMaxY));
    }

    private float GetWidestFlowerGapCenterX()
    {
        if (0 == flowerObjectPositions.Count)
            return Mathf.Round((flowerObjectMinX + flowerObjectMaxX) * 0.5f);

        List<float> _sortedXPositions = new List<float>(flowerObjectPositions.Count);
        for (int i = 0; i < flowerObjectPositions.Count; i++)
            _sortedXPositions.Add(Mathf.Clamp(flowerObjectPositions[i].x, flowerObjectMinX, flowerObjectMaxX));

        _sortedXPositions.Sort();

        float _bestLeft = flowerObjectMinX;
        float _bestRight = _sortedXPositions[0];
        float _bestWidth = _bestRight - _bestLeft;

        for (int i = 0; i < _sortedXPositions.Count - 1; i++)
        {
            float _left = _sortedXPositions[i];
            float _right = _sortedXPositions[i + 1];
            float _width = _right - _left;
            if (_width <= _bestWidth)
                continue;

            _bestLeft = _left;
            _bestRight = _right;
            _bestWidth = _width;
        }

        float _lastWidth = flowerObjectMaxX - _sortedXPositions[_sortedXPositions.Count - 1];
        if (_lastWidth > _bestWidth)
        {
            _bestLeft = _sortedXPositions[_sortedXPositions.Count - 1];
            _bestRight = flowerObjectMaxX;
        }

        return Mathf.Round((_bestLeft + _bestRight) * 0.5f);
    }

    private void CollectFlowerObjectLists()
    {
        spawnedFlowerObjects.Clear();
        pooledFlowerObjects.Clear();

        if (null == flowerObjectPivot)
            return;

        for (int i = 0; i < flowerObjectPivot.childCount; i++)
        {
            Transform _child = flowerObjectPivot.GetChild(i);
            bool _isFlowerObject = _child.name.StartsWith("FlowerObject_");
            bool _isPooledFlowerObject = _child.name.StartsWith("PooledFlowerObject_");
            if (false == _isFlowerObject && false == _isPooledFlowerObject)
                continue;

            if (_child is RectTransform _rectTransform && _isFlowerObject && _child.gameObject.activeSelf)
                spawnedFlowerObjects.Add(_rectTransform);

            if (_child is RectTransform _pooledRectTransform && false == _child.gameObject.activeSelf)
                pooledFlowerObjects.Add(_pooledRectTransform);
        }

        spawnedFlowerObjects.Sort(CompareFlowerObjectIndex);
    }

    private void CollectSpawnedFlowerObjects()
    {
        CollectFlowerObjectLists();
    }

    private RectTransform CreateFlowerObject(int _index)
    {
        RectTransform _pooledFlowerObject = GetPooledFlowerObject();
        if (null != _pooledFlowerObject)
        {
            _pooledFlowerObject.gameObject.SetActive(true);
            _pooledFlowerObject.SetParent(flowerObjectPivot, false);
            _pooledFlowerObject.name = GetFlowerObjectName(_index);
            ConfigureFlowerObject(_pooledFlowerObject, _index);
            return _pooledFlowerObject;
        }

        GameObject _flowerObject = null;

#if UNITY_EDITOR
        if (false == Application.isPlaying)
            _flowerObject = PrefabUtility.InstantiatePrefab(flowerVisualPrefab, flowerObjectPivot) as GameObject;
#endif

        if (null == _flowerObject)
            _flowerObject = Instantiate(flowerVisualPrefab, flowerObjectPivot, false);

        if (null == _flowerObject)
            return null;

        _flowerObject.name = GetFlowerObjectName(_index);
        RectTransform _flowerRectTransform = _flowerObject.transform as RectTransform;
        ConfigureFlowerObject(_flowerRectTransform, _index);
        return _flowerRectTransform;
    }

    private RectTransform GetPooledFlowerObject()
    {
        for (int i = pooledFlowerObjects.Count - 1; i >= 0; i--)
        {
            RectTransform _flowerObject = pooledFlowerObjects[i];
            pooledFlowerObjects.RemoveAt(i);

            if (null != _flowerObject)
                return _flowerObject;
        }

        return null;
    }

    private void ConfigureFlowerObject(RectTransform _flowerObject, int _index)
    {
        if (null == _flowerObject)
            return;

        FlowerVisual _flowerVisual = _flowerObject.GetComponent<FlowerVisual>();
        if (null != _flowerVisual)
            _flowerVisual.SetBottomVariant(_index);
    }

    private void SortFlowerObjectsByY()
    {
        spawnedFlowerObjects.Sort(CompareFlowerObjectSorting);

        for (int i = 0; i < spawnedFlowerObjects.Count; i++)
        {
            if (null != spawnedFlowerObjects[i])
                spawnedFlowerObjects[i].SetSiblingIndex(i);
        }

        spawnedFlowerObjects.Sort(CompareFlowerObjectIndex);
    }

    private int CompareFlowerObjectSorting(RectTransform _left, RectTransform _right)
    {
        if (null == _left && null == _right)
            return 0;

        if (null == _left)
            return -1;

        if (null == _right)
            return 1;

        int _yCompare = _right.anchoredPosition.y.CompareTo(_left.anchoredPosition.y);
        return 0 != _yCompare ? _yCompare : GetFlowerObjectIndex(_left).CompareTo(GetFlowerObjectIndex(_right));
    }

    private void PlayFlowerDangleEffect()
    {
        CollectFlowerObjectLists();

        for (int i = 0; i < spawnedFlowerObjects.Count; i++)
        {
            if (null == spawnedFlowerObjects[i])
                continue;

            FlowerVisual _flowerVisual = spawnedFlowerObjects[i].GetComponent<FlowerVisual>();
            if (null != _flowerVisual)
                _flowerVisual.PlayDangle();
        }
    }

    private FlowerVisual AddFlowerStackFromReset()
    {
        int _previousFlowerStack = flowerStack;
        int _targetFlowerStack = Mathf.Max(0, resetTargetFlowerStack);
        SetFlowerStackImmediate(_targetFlowerStack);

        if (_targetFlowerStack <= _previousFlowerStack)
            return null;

        int _newFlowerIndex = _targetFlowerStack - 1;
        CollectFlowerObjectLists();

        for (int i = 0; i < spawnedFlowerObjects.Count; i++)
        {
            if (GetFlowerObjectIndex(spawnedFlowerObjects[i]) != _newFlowerIndex)
                continue;

            return spawnedFlowerObjects[i].GetComponent<FlowerVisual>();
        }

        return null;
    }

    private void ReleaseFlowerObject(RectTransform _flowerObject)
    {
        if (null == _flowerObject)
            return;

        if (Application.isPlaying)
        {
            _flowerObject.name = $"PooledFlowerObject_{pooledFlowerObjects.Count:00}";
            _flowerObject.gameObject.SetActive(false);
            pooledFlowerObjects.Add(_flowerObject);
            return;
        }

        DestroyImmediate(_flowerObject.gameObject);
    }

    private int CompareFlowerObjectIndex(RectTransform _left, RectTransform _right)
    {
        return GetFlowerObjectIndex(_left).CompareTo(GetFlowerObjectIndex(_right));
    }

    private int GetFlowerObjectIndex(RectTransform _rectTransform)
    {
        if (null == _rectTransform)
            return int.MaxValue;

        const string _prefix = "FlowerObject_";
        string _name = _rectTransform.name;
        if (false == _name.StartsWith(_prefix))
            return int.MaxValue;

        string _indexText = _name.Substring(_prefix.Length);
        return int.TryParse(_indexText, out int _index) ? _index : int.MaxValue;
    }

    private string GetFlowerObjectName(int _index)
    {
        return $"FlowerObject_{_index:00}";
    }

    private void BindReferencesIfNeeded()
    {
        if (null == fillImage)
            fillImage = FindChildComponent<Image>("Fill");

        if (null == fontMakerForBar)
            fontMakerForBar = FindChildComponent<FontMaker>("FontMaker_For_Bar");

        if (null == fontMakerForFlowerStack)
            fontMakerForFlowerStack = FindChildComponent<FontMaker>("FontMaker_For_FlowerStack");

        if (null == flowerObjectPivot)
            flowerObjectPivot = FindChildComponent<RectTransform>("FlowerObjectPivot");

        if (null == flowerPivot)
            flowerPivot = FindChildComponent<RectTransform>("FlowerPivot");

        if (null == regionBar)
            regionBar = FindChildComponent<AbilityRegionBar>("AdditionalBar");

        if (null == barFontMotionPlayer)
            barFontMotionPlayer = GetComponent<ObjectMotionPlayer>();

        if (null == barFontMotionPlayer)
            barFontMotionPlayer = FindChildComponent<ObjectMotionPlayer>("Motions");

        if (null == levelUpSpriteEffectRoot)
        {
            Transform _effectRoot = FindChild(transform, "VFX_Sprite");
            levelUpSpriteEffectRoot = null == _effectRoot ? null : _effectRoot.gameObject;
        }

        if (null == levelUpAboveEffectImage)
            levelUpAboveEffectImage = FindChildComponent<Image>("Above_AboveEffect");

        if (null == levelUpParticleCanvas)
            levelUpParticleCanvas = FindChildComponent<Canvas>("LevelUpParticleCanvas");

        if (null == abilityHUDCanvas)
            abilityHUDCanvas = GetComponent<Canvas>();

        if (null == levelUpParticleLeftRoot)
        {
            Transform _leftParticleRoot = FindChild(transform, "VFX_LevelUpPop_Left");
            levelUpParticleLeftRoot = null == _leftParticleRoot ? null : _leftParticleRoot.gameObject;
        }

        if (null == levelUpParticleRightRoot)
        {
            Transform _rightParticleRoot = FindChild(transform, "VFX_LevelUpPop_Right");
            levelUpParticleRightRoot = null == _rightParticleRoot ? null : _rightParticleRoot.gameObject;
        }

        CacheAndConfigureLevelUpParticleEffect();

        if (null == levelUpSparkEffectImage)
            levelUpSparkEffectImage = FindChildComponent<Image>("LevelUp_Spark");

        if (null == fontSparkEffectImage)
            fontSparkEffectImage = FindChildComponent<Image>("Font_Spark");

        if (null == flowerAppearEffectImage)
            flowerAppearEffectImage = FindChildComponent<Image>("Appear_Flower");

        if (null != levelUpAboveEffectImage)
            levelUpAboveEffectImage.raycastTarget = false;
        SetEventSpriteEffectRaycastTargets(false);

        if (null != levelUpSpriteEffectRoot)
            levelUpSpriteEffectRoot.SetActive(true);
    }

    private void OnDisable()
    {
        if (Application.isPlaying)
            CancelPresentation();
    }

    private void OnDestroy()
    {
        CancelPresentation();
    }

    private void PlayLevelUpSpriteEffect()
    {
        StopLevelUpSpriteEffect();

        int _aboveFrameCount = null == levelUpAboveEffectFrames ? 0 : levelUpAboveEffectFrames.Length;
        if (null == levelUpSpriteEffectRoot || _aboveFrameCount <= 0)
            return;

        levelUpSpriteEffectRoot.SetActive(true);
        SetSpriteEffectFrame(levelUpAboveEffectImage, levelUpAboveEffectFrames, 0);

        levelUpSpriteEffectActiveFrameRate = Mathf.Max(1.0f, levelUpSpriteEffectFrameRate);
        float _duration = _aboveFrameCount / levelUpSpriteEffectActiveFrameRate;
        levelUpSpriteEffectLastFrameIndex = 0;
        levelUpSpriteEffectTween = DOVirtual.Float(0.0f, _duration, _duration, UpdateLevelUpSpriteEffectFrame)
        .SetEase(Ease.Linear)
        .SetUpdate(true)
        .OnComplete(CompleteLevelUpSpriteEffect);
    }

    private void UpdateLevelUpSpriteEffectFrame(float _elapsedTime)
    {
        int _frameIndex = Mathf.FloorToInt(_elapsedTime * levelUpSpriteEffectActiveFrameRate);
        if (_frameIndex == levelUpSpriteEffectLastFrameIndex)
            return;

        levelUpSpriteEffectLastFrameIndex = _frameIndex;
        SetSpriteEffectFrame(levelUpAboveEffectImage, levelUpAboveEffectFrames, _frameIndex);
    }

    private void CompleteLevelUpSpriteEffect()
    {
        levelUpSpriteEffectTween = null;
        HideLevelUpSpriteEffect();
    }

    private void StopLevelUpSpriteEffect()
    {
        if (null != levelUpSpriteEffectTween && levelUpSpriteEffectTween.IsActive())
            levelUpSpriteEffectTween.Kill(false);

        levelUpSpriteEffectTween = null;
        HideLevelUpSpriteEffect();
    }

    private void HideLevelUpSpriteEffect()
    {
        SetSpriteEffectFrame(levelUpAboveEffectImage, null, -1);
    }

    private void PlayLevelUpParticleEffect()
    {
        StopLevelUpParticleEffect();
        CacheAndConfigureLevelUpParticleEffect();
        if (null == levelUpParticleSystems || 0 == levelUpParticleSystems.Length)
            return;

        SetLevelUpParticleRootsActive(true);
        float _maxParticleLifetime = 0.0f;
        for (int i = 0; i < levelUpParticleSystems.Length; i++)
        {
            ParticleSystem _particleSystem = levelUpParticleSystems[i];
            if (null == _particleSystem)
                continue;

            ParticleSystem.MainModule _main = _particleSystem.main;
            _particleSystem.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            _particleSystem.Play(false);
            _maxParticleLifetime = Mathf.Max(_maxParticleLifetime, _main.startLifetime.constantMax);
        }

        float _emissionDuration = Mathf.Max(0.0f, levelUpParticleEmissionDuration);
        levelUpParticleStopTween = DOTween.Sequence()
            .AppendInterval(_emissionDuration)
            .AppendCallback(StopLevelUpParticleEmission)
            .AppendInterval(Mathf.Max(0.0f, _maxParticleLifetime))
            .OnComplete(CompleteLevelUpParticleEffect)
            .SetUpdate(true);
    }

    private void CompleteLevelUpParticleEffect()
    {
        levelUpParticleStopTween = null;
        SetLevelUpParticleRootsActive(false);
    }

    private void StopLevelUpParticleEffect()
    {
        if (null != levelUpParticleStopTween && levelUpParticleStopTween.IsActive())
            levelUpParticleStopTween.Kill(false);

        levelUpParticleStopTween = null;
        if (null != levelUpParticleSystems)
        {
            for (int i = 0; i < levelUpParticleSystems.Length; i++)
            {
                if (null != levelUpParticleSystems[i])
                    levelUpParticleSystems[i].Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        SetLevelUpParticleRootsActive(false);
    }

    private void ApplyCanvasSortingSettings()
    {
        if (deferCanvasSortingSettings)
            return;

        ApplyCanvasSortingSettings(abilityHUDCanvas, abilityHUDSortingOrder, false);
        ApplyCanvasSortingSettings(levelUpParticleCanvas, levelUpParticleSortingOrder, true);
    }

    private void ApplyCanvasSortingSettings(Canvas _canvas, int _sortingOrder, bool _applyReferencePixelsPerUnit)
    {
        if (null == _canvas)
            return;

        // 같은 값을 다시 대입해도 Canvas가 갱신 메시지를 보내므로 달라진 값만 적용한다.
        if (false == _canvas.overrideSorting)
            _canvas.overrideSorting = true;

        if (_canvas.sortingLayerName != levelUpParticleSortingLayer)
            _canvas.sortingLayerName = levelUpParticleSortingLayer;

        if (_canvas.sortingOrder != _sortingOrder)
            _canvas.sortingOrder = _sortingOrder;

        if (_applyReferencePixelsPerUnit &&
            false == Mathf.Approximately(_canvas.referencePixelsPerUnit, LevelUpParticleReferencePixelsPerUnit))
            _canvas.referencePixelsPerUnit = LevelUpParticleReferencePixelsPerUnit;
    }

    private void CacheAndConfigureLevelUpParticleEffect()
    {
        ApplyCanvasSortingSettings();

        List<ParticleSystem> _particleSystems = new List<ParticleSystem>(4);
        AddParticleSystems(levelUpParticleLeftRoot, _particleSystems);
        AddParticleSystems(levelUpParticleRightRoot, _particleSystems);
        levelUpParticleSystems = _particleSystems.ToArray();
        for (int i = 0; i < levelUpParticleSystems.Length; i++)
        {
            ParticleSystem _particleSystem = levelUpParticleSystems[i];
            ParticleSystem.MainModule _main = _particleSystem.main;
            _main.loop = true;
            _main.playOnAwake = false;
            _main.useUnscaledTime = true;

            ParticleSystemRenderer _renderer = _particleSystem.GetComponent<ParticleSystemRenderer>();
            if (null == _renderer)
                continue;

            _renderer.sortingLayerName = levelUpParticleSortingLayer;
            _renderer.sortingOrder = levelUpParticleSortingOrder;
        }
    }

    private static void AddParticleSystems(GameObject _root, List<ParticleSystem> _results)
    {
        if (null == _root || null == _results)
            return;

        _results.AddRange(_root.GetComponentsInChildren<ParticleSystem>(true));
    }

    private void StopLevelUpParticleEmission()
    {
        if (null == levelUpParticleSystems)
            return;

        for (int i = 0; i < levelUpParticleSystems.Length; i++)
        {
            if (null != levelUpParticleSystems[i])
                levelUpParticleSystems[i].Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    private void SetLevelUpParticleRootsActive(bool _active)
    {
        if (null != levelUpParticleLeftRoot)
            levelUpParticleLeftRoot.SetActive(_active);

        if (null != levelUpParticleRightRoot)
            levelUpParticleRightRoot.SetActive(_active);
    }

    private void PlayEventSpriteEffect(
        EventSpriteEffectType _effectType,
        RectTransform _target = null,
        Vector2 _targetOffset = default)
    {
        int _effectIndex = (int)_effectType;
        StopEventSpriteEffect(_effectType);

        Image _effectImage = GetEventSpriteEffectImage(_effectType);
        Sprite[] _frames = GetEventSpriteEffectFrames(_effectType);
        if (null == _effectImage || null == _frames || 0 == _frames.Length)
            return;

        if (null != _target)
            SnapEffectToTarget(_effectImage.rectTransform, _target, _targetOffset);

        SetSpriteEffectFrame(_effectImage, _frames, 0);

        float _frameRate = Mathf.Max(1.0f, eventSpriteEffectFrameRate);
        float _duration = _frames.Length / _frameRate;
        activeEventSpriteEffectImages[_effectIndex] = _effectImage;
        activeEventSpriteEffectFrames[_effectIndex] = _frames;
        activeEventSpriteEffectFrameRates[_effectIndex] = _frameRate;
        activeEventSpriteEffectLastFrameIndices[_effectIndex] = 0;

        switch (_effectType)
        {
            case EventSpriteEffectType.LevelUpSpark:
                eventSpriteEffectTweens[_effectIndex] = CreateEventSpriteEffectTween(
                    _duration,
                    UpdateLevelUpSparkEffect,
                    CompleteLevelUpSparkEffect);
                break;
            case EventSpriteEffectType.FontSpark:
                eventSpriteEffectTweens[_effectIndex] = CreateEventSpriteEffectTween(
                    _duration,
                    UpdateFontSparkEffect,
                    CompleteFontSparkEffect);
                break;
            case EventSpriteEffectType.FlowerAppear:
                eventSpriteEffectTweens[_effectIndex] = CreateEventSpriteEffectTween(
                    _duration,
                    UpdateFlowerAppearEffect,
                    CompleteFlowerAppearEffect);
                break;
        }
    }

    private static Tween CreateEventSpriteEffectTween(
        float _duration,
        TweenCallback<float> _updateCallback,
        TweenCallback _completeCallback)
    {
        return DOVirtual.Float(0.0f, _duration, _duration, _updateCallback)
            .SetEase(Ease.Linear)
            .SetUpdate(true)
            .OnComplete(_completeCallback);
    }

    private void UpdateLevelUpSparkEffect(float _elapsedTime)
    {
        UpdateEventSpriteEffect(EventSpriteEffectType.LevelUpSpark, _elapsedTime);
    }

    private void UpdateFontSparkEffect(float _elapsedTime)
    {
        UpdateEventSpriteEffect(EventSpriteEffectType.FontSpark, _elapsedTime);
    }

    private void UpdateFlowerAppearEffect(float _elapsedTime)
    {
        UpdateEventSpriteEffect(EventSpriteEffectType.FlowerAppear, _elapsedTime);
    }

    private void UpdateEventSpriteEffect(EventSpriteEffectType _effectType, float _elapsedTime)
    {
        int _effectIndex = (int)_effectType;
        Sprite[] _frames = activeEventSpriteEffectFrames[_effectIndex];
        if (null == _frames || 0 == _frames.Length)
            return;

        int _frameIndex = Mathf.Min(
            Mathf.FloorToInt(_elapsedTime * activeEventSpriteEffectFrameRates[_effectIndex]),
            _frames.Length - 1);
        if (_frameIndex == activeEventSpriteEffectLastFrameIndices[_effectIndex])
            return;

        activeEventSpriteEffectLastFrameIndices[_effectIndex] = _frameIndex;
        SetSpriteEffectFrame(activeEventSpriteEffectImages[_effectIndex], _frames, _frameIndex);
    }

    private void CompleteLevelUpSparkEffect()
    {
        CompleteEventSpriteEffect(EventSpriteEffectType.LevelUpSpark);
    }

    private void CompleteFontSparkEffect()
    {
        CompleteEventSpriteEffect(EventSpriteEffectType.FontSpark);
    }

    private void CompleteFlowerAppearEffect()
    {
        CompleteEventSpriteEffect(EventSpriteEffectType.FlowerAppear);
    }

    private void CompleteEventSpriteEffect(EventSpriteEffectType _effectType)
    {
        int _effectIndex = (int)_effectType;
        eventSpriteEffectTweens[_effectIndex] = null;
        SetSpriteEffectFrame(activeEventSpriteEffectImages[_effectIndex], null, -1);
        activeEventSpriteEffectImages[_effectIndex] = null;
        activeEventSpriteEffectFrames[_effectIndex] = null;
    }

    private void StopEventSpriteEffect(EventSpriteEffectType _effectType)
    {
        int _effectIndex = (int)_effectType;
        Tween _tween = eventSpriteEffectTweens[_effectIndex];
        if (null != _tween && _tween.IsActive())
            _tween.Kill(false);

        eventSpriteEffectTweens[_effectIndex] = null;
        SetSpriteEffectFrame(GetEventSpriteEffectImage(_effectType), null, -1);
        activeEventSpriteEffectImages[_effectIndex] = null;
        activeEventSpriteEffectFrames[_effectIndex] = null;
    }

    private void StopAllEventSpriteEffects()
    {
        for (int i = 0; i < (int)EventSpriteEffectType.Count; i++)
            StopEventSpriteEffect((EventSpriteEffectType)i);
    }

    private void HideIdleEventSpriteEffects()
    {
        for (int i = 0; i < (int)EventSpriteEffectType.Count; i++)
        {
            Tween _tween = eventSpriteEffectTweens[i];
            if (null == _tween || false == _tween.IsActive())
                SetSpriteEffectFrame(GetEventSpriteEffectImage((EventSpriteEffectType)i), null, -1);
        }
    }

    private Sprite[] GetEventSpriteEffectFrames(EventSpriteEffectType _effectType)
    {
        switch (_effectType)
        {
            case EventSpriteEffectType.LevelUpSpark:
                return levelUpSparkEffectFrames;
            case EventSpriteEffectType.FontSpark:
                return fontSparkEffectFrames;
            case EventSpriteEffectType.FlowerAppear:
                return flowerAppearEffectFrames;
            default:
                return null;
        }
    }

    private Image GetEventSpriteEffectImage(EventSpriteEffectType _effectType)
    {
        switch (_effectType)
        {
            case EventSpriteEffectType.LevelUpSpark:
                return levelUpSparkEffectImage;
            case EventSpriteEffectType.FontSpark:
                return fontSparkEffectImage;
            case EventSpriteEffectType.FlowerAppear:
                return flowerAppearEffectImage;
            default:
                return null;
        }
    }

    private static void SnapEffectToTarget(
        RectTransform _effectRectTransform,
        RectTransform _target,
        Vector2 _targetOffset)
    {
        if (null == _effectRectTransform || null == _target || null == _effectRectTransform.parent)
            return;

        Vector3 _localTargetPosition = _effectRectTransform.parent.InverseTransformPoint(_target.position);
        _effectRectTransform.anchoredPosition = new Vector2(
            Mathf.Round(_localTargetPosition.x + _targetOffset.x),
            Mathf.Round(_localTargetPosition.y + _targetOffset.y));
    }

    private void SortSerializedSpriteEffectFrames()
    {
        SortSpriteFrames(levelUpAboveEffectFrames);
        SortSpriteFrames(levelUpSparkEffectFrames);
        SortSpriteFrames(fontSparkEffectFrames);
        SortSpriteFrames(flowerAppearEffectFrames);
    }

    private static void SetSpriteEffectFrame(Image _image, Sprite[] _frames, int _frameIndex)
    {
        if (null == _image)
            return;

        bool _hasFrame = null != _frames && _frameIndex >= 0 && _frameIndex < _frames.Length;
        if (_image.enabled != _hasFrame)
            _image.enabled = _hasFrame;

        if (_hasFrame && _image.sprite != _frames[_frameIndex])
            _image.sprite = _frames[_frameIndex];
    }

    private static void SortSpriteFrames(Sprite[] _frames)
    {
        if (null == _frames || _frames.Length <= 1)
            return;

        System.Array.Sort(_frames, CompareSpriteFrameNames);
    }

    private static int CompareSpriteFrameNames(Sprite _left, Sprite _right)
    {
        int _leftIndex = GetSpriteFrameIndex(_left);
        int _rightIndex = GetSpriteFrameIndex(_right);
        int _indexComparison = _leftIndex.CompareTo(_rightIndex);
        if (_indexComparison != 0)
            return _indexComparison;

        string _leftName = null == _left ? string.Empty : _left.name;
        string _rightName = null == _right ? string.Empty : _right.name;
        return string.CompareOrdinal(_leftName, _rightName);
    }

    private static int GetSpriteFrameIndex(Sprite _sprite)
    {
        if (null == _sprite || string.IsNullOrEmpty(_sprite.name))
            return int.MaxValue;

        string _name = _sprite.name;
        int _digitStart = _name.Length;
        while (_digitStart > 0 && char.IsDigit(_name[_digitStart - 1]))
            _digitStart--;

        if (_digitStart >= _name.Length)
            return int.MaxValue;

        return int.TryParse(_name.Substring(_digitStart), out int _index)
            ? _index
            : int.MaxValue;
    }

    private void SetEventSpriteEffectRaycastTargets(bool _raycastTarget)
    {
        if (null != levelUpSparkEffectImage)
            levelUpSparkEffectImage.raycastTarget = _raycastTarget;

        if (null != fontSparkEffectImage)
            fontSparkEffectImage.raycastTarget = _raycastTarget;

        if (null != flowerAppearEffectImage)
            flowerAppearEffectImage.raycastTarget = _raycastTarget;
    }

    private void PlayBarFontExperienceMotion()
    {
        if (null == barFontMotionPlayer || string.IsNullOrEmpty(barFontExperienceMotionTag))
            return;

        if (IsResetExperienceEffectPlaying())
        {
            playExperienceMotionAfterReset = true;
            return;
        }

        barFontMotionPlayer.Play(barFontExperienceMotionTag, bReset: resetBarFontMotionBeforePlay);
    }

    private void StopBarFontExperienceMotion()
    {
        if (null == barFontMotionPlayer)
            return;

        if (false == string.IsNullOrEmpty(barFontExperienceMotionTag))
            barFontMotionPlayer.Stop(barFontExperienceMotionTag);

        if (false == string.IsNullOrEmpty(regionFontExperienceMotionTag))
            barFontMotionPlayer.Stop(regionFontExperienceMotionTag);
    }

    private void PlayRegionExperienceMotion()
    {
        if (null == barFontMotionPlayer || string.IsNullOrEmpty(regionFontExperienceMotionTag))
            return;

        if (IsResetExperienceEffectPlaying())
        {
            playRegionMotionAfterReset = true;
            return;
        }

        barFontMotionPlayer.Play(regionFontExperienceMotionTag, bReset: resetBarFontMotionBeforePlay);
    }

    private void PlayDeferredExperienceMotion()
    {
        if (playExperienceMotionAfterReset)
        {
            playExperienceMotionAfterReset = false;
            PlayBarFontExperienceMotion();
        }

        if (playFlowerDangleAfterReset)
        {
            playFlowerDangleAfterReset = false;
            PlayFlowerDangleEffect();
        }

        if (playRegionMotionAfterReset)
        {
            playRegionMotionAfterReset = false;
            if (regionState.IsVisible)
                PlayRegionExperienceMotion();
        }
    }

    private void ScheduleDeferredExperienceMotion()
    {
        if (playExperienceMotionAfterReset == false && playFlowerDangleAfterReset == false && playRegionMotionAfterReset == false)
            return;

        DOVirtual.DelayedCall(0.0f, PlayDeferredExperienceMotion).SetUpdate(true);
    }

    private void ClearDeferredExperienceMotion()
    {
        playExperienceMotionAfterReset = false;
        playFlowerDangleAfterReset = false;
        playRegionMotionAfterReset = false;
    }

    private T FindChildComponent<T>(string _name) where T : Component
    {
        Transform _child = FindChild(transform, _name);
        return null == _child ? null : _child.GetComponent<T>();
    }

    private Transform FindChild(Transform _root, string _name)
    {
        if (null == _root)
            return null;

        for (int i = 0; i < _root.childCount; i++)
        {
            Transform _child = _root.GetChild(i);
            if (_child.name == _name)
                return _child;

            Transform _result = FindChild(_child, _name);
            if (null != _result)
                return _result;
        }

        return null;
    }
}
