using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using DG.Tweening;
using DG.Tweening.Core;
using PresentationLayer.DOTweenAnimationSystem;
using Coffee.UIEffects;

public class HUD_PopupNav_RegionBtn : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    [Header("UI References")]
    [Tooltip("버튼 클릭 영역 (레이캐스트용 이미지)")]
    [SerializeField] private Image clickImage;
    [Tooltip("배경 이미지를 교체할 대상 Image (비워두면 clickImage 사용)")]
    [SerializeField] private Image bgImage;
    [Tooltip("프레임 이미지 (배경과 동일한 색상 연출이 적용됨)")]
    [SerializeField] private Image frameImage;
    [Tooltip("NEW 뱃지 오브젝트")]
    [SerializeField] private GameObject newIndicatorObj;
    [Tooltip("잠금(Lock) 아이콘 등 상태 비주얼 오브젝트")]
    [SerializeField] private GameObject lockVisualObj;
    [Tooltip("잠금 자물쇠 픽셀 애니메이션")]
    [SerializeField] private HUD_PopupNav_RegionLockFx lockFx;
    [Tooltip("잠긴 지역을 눌렀을 때의 거절 연출(자물쇠 흔들림·열쇠 구멍 번쩍·지역 입자)")]
    [SerializeField] private HUD_PopupNav_LockDenyFx lockDenyFx;

    [Header("Additional Image Settings")]
    [Tooltip("추가 이미지 (버튼과 동기화됨)")]
    [SerializeField] private Image additionalImage;
    [Tooltip("해금 상태일 때의 추가 이미지 색상")]
    [SerializeField] private Color additionalUnlockedColor = Color.white;
    [Tooltip("잠금 상태일 때의 추가 이미지 색상")]
    [SerializeField] private Color additionalLockedColor = Color.gray;

    [Header("DOTween Settings")]
    [Tooltip("선택 시 연출 시간")]
    [SerializeField] private float selectDuration = 0.2f;

    [Header("UIEffect & Color Settings")]
    [SerializeField] private UIEffect uiEffect;
    [SerializeField] private float colorTransitionDuration = 0.2f;
    [SerializeField] private Ease colorTransitionEase = Ease.Linear;
    
    [Header("Shadow Outline Colors")]
    [ColorUsage(true, true)] [SerializeField] private Color normalShadowColor = Color.white;
    [ColorUsage(true, true)] [SerializeField] private Color hoverShadowColor = Color.white;
    [ColorUsage(true, true)] [SerializeField] private Color clickShadowColor = Color.white;

    [Header("Locked State Settings")]
    [Tooltip("잠금 상태의 기본 섀도우 색상")]
    [ColorUsage(true, true)] [SerializeField] private Color lockedNormalShadowColor = Color.gray;
    [Tooltip("잠금 상태의 호버 섀도우 색상")]
    [ColorUsage(true, true)] [SerializeField] private Color lockedHoverShadowColor = Color.gray;
    [Tooltip("잠금 상태의 클릭 섀도우 색상")]
    [ColorUsage(true, true)] [SerializeField] private Color lockedClickShadowColor = Color.gray;
    
    [Tooltip("잠금 상태의 기본 배경 색상")]
    [SerializeField] private Color lockedNormalBgColor = Color.gray;
    [Tooltip("잠금 상태의 호버 배경 색상")]
    [SerializeField] private Color lockedHoverBgColor = Color.gray;
    [Tooltip("잠금 상태의 클릭 배경 색상")]
    [SerializeField] private Color lockedClickBgColor = Color.gray;

    [Header("Background Colors")]
    [SerializeField] private Color normalBgColor = Color.white;
    [SerializeField] private Color hoverBgColor = Color.white;
    [SerializeField] private Color clickBgColor = Color.white;
    
    [Header("Select Animation")]
    [Tooltip("선택(클릭) 시 흔들림 강도")]
    [SerializeField] private float selectPunchStrength = 1.1f;

    [Header("Unlock Animation Settings")]
    [Tooltip("버튼 비주얼 최종 연출(색상 복구 등) 시간. 해금 오버레이가 없을 때만 쓰인다.")]
    [SerializeField] private float unlockDuration = 0.5f;

    [Header("Hover Animation (Region)")]
    [Tooltip("호버 시 이동할 X축 거리")]
    [SerializeField] private float hoverMoveX = 20f;
    [Tooltip("호버 이동 연출 시간")]
    [SerializeField] private float hoverMoveDuration = 0.2f;
    [Tooltip("호버 이동 이즈(Ease)")]
    [SerializeField] private Ease hoverMoveEase = Ease.OutQuad;

    [Header("Cursor Settings")]
    [Tooltip("커서가 따라다닐 타겟 트랜스폼 (비워두면 자기 자신)")]
    [SerializeField] private RectTransform cursorTargetTransform;
    [Tooltip("커서 패딩 (여백)")]
    [SerializeField] private Vector2 cursorPadding = new Vector2(10f, 10f);
    [Tooltip("커서 오프셋")]
    [SerializeField] private Vector2 cursorOffset = Vector2.zero;
    [Tooltip("커스텀 커서 크기 사용 여부 (false면 타겟의 rect size 사용)")]
    [SerializeField] private bool useCustomCursorSize = false;
    [Tooltip("커스텀 커서 크기")]
    [SerializeField] private Vector2 customCursorSize = new Vector2(300f, 150f);
    [Tooltip("호버 시 커서 모션 세팅")]
    [SerializeField] private CursorMotionSettings hoverCursorMotion = CursorMotionSettings.RowSubtle;

    private ICursorBoxUI cursorBoxUI;
    private RectTransform cachedRectTransform;
    private RectTransform CachedRectTransform
    {
        get
        {
            if (null == cachedRectTransform)
            {
                cachedRectTransform = GetComponent<RectTransform>();
            }
            return cachedRectTransform;
        }
    }

    private Tween unlockTween;
    private Tween hoverTween;
    private Tween clearNewTween;
    private Tween colorTween;
    private bool isSelected = false;
    
    // 비주얼 연출을 적용할 자식 트랜스폼 목록 (clickImage 제외)
    private System.Collections.Generic.List<Transform> visualChildren = new System.Collections.Generic.List<Transform>();
    private float[] originalLocalX;

    private HUD_PopupNav_Main mainController;
    private MapEnvironmentDataInfo myInfo;
    private int appearSoundIndex = -1;
    
    // 런타임 캐싱 데이터
    private ParticleSystem newIndicatorParticle;
    private HUD_PopupNav_RegionUnlockFx playingUnlockFx;
    private Sprite unlockedBgSprite;
    public TweenCallback CachedActivate { get; private set; }
    private TweenCallback cachedPlayParticle;
    private TweenCallback cachedClearNewComplete;
    private TweenCallback cachedUnlockStep1;
    private TweenCallback cachedUnlockStep2;
    private TweenCallback cachedUnlockMotionComplete;
    private TweenCallback cachedUnlockSound;
    private TweenCallback cachedDisableUIEffectIfUnlocked;
    private DOGetter<Color> cachedGetShadowColor;
    private DOSetter<Color> cachedSetShadowColor;

    private Action pendingClearNewCompleteAction;
    private bool isPointerOver = false;
    private bool isInitialized = false;

    public MapType GetMapType() => (true == isInitialized ? myInfo.mapType : MapType.None);
    public bool IsUnlocked => (true == isInitialized && true == myInfo.isUnlocked);
    public bool IsSelected => isSelected;
    public bool IsPointerOver => isPointerOver;

    /// <summary>해금 연출 오버레이가 대상 버튼을 그릴 때 필요한 정보</summary>
    public struct UnlockFxContext
    {
        public MapType mapType;
        public RectTransform buttonRect;
        public HUD_PopupNav_RegionLockFx lockFx;
        public Color lockedBgColor;
        public Color normalBgColor;
    }

    private void Awake()
    {
        if (null == cachedRectTransform)
        {
            cachedRectTransform = GetComponent<RectTransform>();
        }

        CachedActivate = ActivateObject;
        cachedPlayParticle = PlayNewIndicatorParticle;
        cachedClearNewComplete = OnClearNewComplete;
        cachedUnlockStep1 = OnUnlockStep1;
        cachedUnlockStep2 = OnUnlockStep2;
        cachedUnlockMotionComplete = OnUnlockMotionComplete;
        if (null == cachedGetShadowColor) cachedGetShadowColor = GetShadowColor;
        if (null == cachedSetShadowColor) cachedSetShadowColor = SetShadowColor;
        if (null == cachedDisableUIEffectIfUnlocked) cachedDisableUIEffectIfUnlocked = DisableUIEffectIfUnlocked;
        if (null == cachedUnlockSound) cachedUnlockSound = PlayUnlockSound;

        CacheVisualChildren();
    }

    private void CacheVisualChildren()
    {
        if (null == originalLocalX || 0 == originalLocalX.Length)
        {
            visualChildren.Clear();
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform _child = transform.GetChild(i);
                if (null != clickImage && _child == clickImage.transform)
                {
                    continue;
                }
                visualChildren.Add(_child);
            }

            originalLocalX = new float[visualChildren.Count];
            for (int i = 0; i < visualChildren.Count; i++)
            {
                originalLocalX[i] = visualChildren[i].localPosition.x;
            }
        }
    }

    public void Initialize(HUD_PopupNav_Main _mainController, MapEnvironmentDataInfo _info, LocalizationManager _localizationManager, ICursorBoxUI _cursorBoxUI, Sprite _bgSprite = null, int _appearSoundIndex = -1)
    {
        mainController = _mainController;
        myInfo = _info;
        isInitialized = true;
        cursorBoxUI = _cursorBoxUI;
        appearSoundIndex = _appearSoundIndex;
        unlockedBgSprite = _bgSprite;

        CacheVisualChildren();

        if (null == cachedGetShadowColor) cachedGetShadowColor = GetShadowColor;
        if (null == cachedSetShadowColor) cachedSetShadowColor = SetShadowColor;
        if (null == cachedDisableUIEffectIfUnlocked) cachedDisableUIEffectIfUnlocked = DisableUIEffectIfUnlocked;
        if (null == cachedUnlockSound) cachedUnlockSound = PlayUnlockSound;

        bool _isLocked = (false == _info.isUnlocked);

        SetupVisualState(_isLocked, _info);

        isPointerOver = false; // 초기화 시 포인터 오버 상태 리셋
        SetSelectedState(false);
    }

    private void SetupVisualState(bool _isLocked, MapEnvironmentDataInfo _info)
    {
        Image _targetImage = (null != bgImage) ? bgImage : clickImage;
        if (null != _targetImage)
        {
            if (false == _isLocked && null != unlockedBgSprite)
            {
                _targetImage.sprite = unlockedBgSprite;
            }
        }

        if (null != lockVisualObj)
        {
            lockVisualObj.SetActive(_isLocked);

            if (true == _isLocked)
            {
                // 해금 연출이 중간에 끊겨도 자물쇠가 크기 0·회전 상태로 남지 않게 되돌린다.
                lockVisualObj.transform.localScale = Vector3.one;
                lockVisualObj.transform.localRotation = Quaternion.identity;

                if (null != lockFx)
                {
                    lockFx.Setup(_info.mapType);
                }

                if (null != lockDenyFx)
                {
                    lockDenyFx.Setup(_info.mapType);
                }
            }
            else if (null != lockDenyFx)
            {
                lockDenyFx.Stop();
            }
        }

        if (null != newIndicatorObj)
        {
            bool _showNew = (true == isInitialized && true == _info.isNew && false == _isLocked);
            newIndicatorObj.SetActive(_showNew);
            if (true == _showNew)
            {
                newIndicatorObj.transform.localScale = Vector3.one;
            }
        }
    }

    private void ActivateObject()
    {
        gameObject.SetActive(true);

        switch (appearSoundIndex)
        {
            case 0: Sound.PlayUI(SoundID.MainMenuDot01); break;
            case 1: Sound.PlayUI(SoundID.MainMenuDot02); break;
            case 2: Sound.PlayUI(SoundID.MainMenuDot03); break;
            case 3: Sound.PlayUI(SoundID.MainMenuDot04); break;
        }
    }

    public void OnPointerClick(PointerEventData _eventData)
    {
        if (null == mainController || true == mainController.IsInputBlockedExceptTransition)
        {
            return;
        }

        if (false == isInitialized || false == myInfo.isUnlocked)
        {
            Sound.PlayUI(SoundID.NaviLocked);
            PlayLockedInteraction();
            return;
        }

        if (true == isSelected)
        {
            return;
        }

        // 클릭 시 색상 연출 (일시적으로 click 색상 -> hover 색상)
        if (null != colorTween && true == colorTween.IsActive())
        {
            colorTween.Kill();
            colorTween = null;
        }
        Sequence _seq = DOTween.Sequence();
        float _halfDuration = colorTransitionDuration * 0.5f;
        bool _isUnlocked = (true == isInitialized && true == myInfo.isUnlocked);

        if (null != uiEffect)
        {
            uiEffect.enabled = true;
            Color _targetClickShadow = _isUnlocked ? clickShadowColor : lockedClickShadowColor;
            Color _targetHoverShadow = _isUnlocked ? hoverShadowColor : lockedHoverShadowColor;
            
            if (null == cachedGetShadowColor) cachedGetShadowColor = GetShadowColor;
            if (null == cachedSetShadowColor) cachedSetShadowColor = SetShadowColor;

            _seq.Append(DOTween.To(cachedGetShadowColor, cachedSetShadowColor, _targetClickShadow, _halfDuration).SetEase(colorTransitionEase).SetTarget(uiEffect));
            _seq.Append(DOTween.To(cachedGetShadowColor, cachedSetShadowColor, _targetHoverShadow, _halfDuration).SetEase(colorTransitionEase).SetTarget(uiEffect));
        }

        Image _targetBgImg = (null != bgImage) ? bgImage : clickImage;
        Color _targetClickBg = _isUnlocked ? clickBgColor : lockedClickBgColor;
        Color _targetHoverBg = _isUnlocked ? hoverBgColor : lockedHoverBgColor;

        if (null != _targetBgImg)
        {
            _seq.Insert(0, _targetBgImg.DOColor(_targetClickBg, _halfDuration).SetEase(colorTransitionEase).SetTarget(_targetBgImg));
            _seq.Insert(_halfDuration, _targetBgImg.DOColor(_targetHoverBg, _halfDuration).SetEase(colorTransitionEase).SetTarget(_targetBgImg));
        }
        if (null != frameImage)
        {
            if (true == _isUnlocked)
            {
                _seq.Insert(0, frameImage.DOColor(_targetClickBg, _halfDuration).SetEase(colorTransitionEase).SetTarget(frameImage));
                _seq.Insert(_halfDuration, frameImage.DOColor(_targetHoverBg, _halfDuration).SetEase(colorTransitionEase).SetTarget(frameImage));
            }
        }
        _seq.SetTarget(this);
        colorTween = _seq;

        mainController.HandleRegionSelected(myInfo.mapType);
    }

    public void OnPointerEnter(PointerEventData _eventData)
    {
        // 게임패드 모드이거나 UI 입력이 차단된 상태일 때는 포커스를 즉시 전환하지 않음
        if (null != mainController && true == mainController.IsGamepadMode) return;
        if (null == mainController || true == mainController.IsInputBlockedExceptTransition)
        {
            return;
        }

        // 이미 호버 상태인 경우 중복 트리거 방지
        if (true == isPointerOver)
        {
            return;
        }

        isPointerOver = true;

        if (null != mainController)
        {
            mainController.StopAllSubRegionHoverEffects();
        }

        if (true == isSelected)
        {
            return;
        }

        // 대지역 호버 효과음 재생
        Sound.PlayUI(SoundID.NaviMainHover);
        
        TriggerHover();
    }

    public void ForceStopHoverEffect()
    {
        isPointerOver = false;

        if (null != hoverTween && true == hoverTween.IsActive())
        {
            hoverTween.Kill();
            hoverTween = null;
        }

        if (false == isSelected)
        {
            Sequence _seq = DOTween.Sequence();
            for (int i = 0; i < visualChildren.Count; i++)
            {
                if (null != originalLocalX && i < originalLocalX.Length)
                {
                    _seq.Join(visualChildren[i].DOLocalMoveX(originalLocalX[i], hoverMoveDuration).SetEase(hoverMoveEase));
                }
            }
            hoverTween = _seq;

            bool _isUnlocked = (true == isInitialized && true == myInfo.isUnlocked);
            Color _targetNormalShadow = _isUnlocked ? normalShadowColor : lockedNormalShadowColor;
            Color _targetNormalBg = _isUnlocked ? normalBgColor : lockedNormalBgColor;
            TweenColors(_targetNormalShadow, _targetNormalBg, true);
        }

        if (null != cursorBoxUI)
        {
            RectTransform _target = null != cursorTargetTransform ? cursorTargetTransform : CachedRectTransform;
            if (cursorBoxUI.IsTarget(_target))
            {
                var _settings = cursorBoxUI.MotionSettings;
                if (null != _settings)
                {
                    float _originalHide = _settings.hideDuration;
                    try
                    {
                        _settings.hideDuration = 0.03f;
                        cursorBoxUI.Hide(_target);
                    }
                    finally
                    {
                        _settings.hideDuration = _originalHide;
                    }
                }
                else
                {
                    cursorBoxUI.Hide(_target);
                }
            }
        }
    }

    public void EvaluateHoverState()
    {
        // 게임패드 모드이거나 UI 입력이 차단된 상태일 때는 호버 상태 재평가를 유보
        if (null != mainController && true == mainController.IsGamepadMode) return;
        if (null == mainController || true == mainController.IsInputBlockedExceptTransition)
        {
            return;
        }

        if (true == IsMouseOver())
        {
            // 팝업 오픈 또는 포커스 복귀 시점에 마우스가 이미 위에 있고 미선택된 대지역이면 사운드 재생
            if (false == isPointerOver && false == isSelected)
            {
                Sound.PlayUI(SoundID.NaviMainHover);
            }

            isPointerOver = true;
            TriggerHover();
        }
        else
        {
            if (true == isPointerOver)
            {
                isPointerOver = false;
                ForceStopHoverEffect();
            }
        }
    }

    public void TriggerHover()
    {
        if (null != mainController && true == mainController.IsClosing)
        {
            return;
        }

        if (null != mainController)
        {
            // 소지역 그룹 전체 호버 해제 + 동일 대지역 그룹 내 자신을 제외한 나머지 호버 해제 (상호 배타성 보장)
            mainController.StopAllSubRegionHoverEffects();
            mainController.StopAllRegionHoverEffectsExcept(this);
            mainController.HandleRegionHovered(GetMapType());
        }

        if (false == isSelected)
        {
            bool _isUnlocked = (true == isInitialized && true == myInfo.isUnlocked);
            Color _targetHoverShadow = _isUnlocked ? hoverShadowColor : lockedHoverShadowColor;
            Color _targetHoverBg = _isUnlocked ? hoverBgColor : lockedHoverBgColor;
            TweenColors(_targetHoverShadow, _targetHoverBg, false);
            
            ClearNewIndicator();

            if (null != hoverTween && true == hoverTween.IsActive())
            {
                hoverTween.Kill();
                hoverTween = null;
            }
            
            // clickImage(Raycast) 영역은 움직이지 않도록 루트 대신 비주얼 자식들만 연출
            Sequence _seq = DOTween.Sequence();
            for (int i = 0; i < visualChildren.Count; i++)
            {
                if (null != originalLocalX && i < originalLocalX.Length)
                {
                    _seq.Join(visualChildren[i].DOLocalMoveX(originalLocalX[i] + hoverMoveX, hoverMoveDuration).SetEase(hoverMoveEase));
                }
            }
            _seq.SetTarget(this);
            hoverTween = _seq;
        }

        if (null != cursorBoxUI)
        {
            RectTransform _target = null != cursorTargetTransform ? cursorTargetTransform : CachedRectTransform;
            if (false == cursorBoxUI.IsShowing || false == cursorBoxUI.IsTarget(_target))
            {
                Vector2 _size = useCustomCursorSize ? customCursorSize : (_target.rect.size + cursorPadding);
                cursorBoxUI.Show(_target, _size, cursorOffset, hoverCursorMotion);
            }
        }
    }

    public void OnPointerExit(PointerEventData _eventData)
    {
        if (null != mainController && true == mainController.IsGamepadMode) return;
        isPointerOver = false;

        if (null == mainController || true == mainController.IsInputBlockedExceptTransition)
        {
            return;
        }

        if (false == isSelected)
        {
            bool _isUnlocked = (true == isInitialized && true == myInfo.isUnlocked);
            Color _targetNormalShadow = _isUnlocked ? normalShadowColor : lockedNormalShadowColor;
            Color _targetNormalBg = _isUnlocked ? normalBgColor : lockedNormalBgColor;
            TweenColors(_targetNormalShadow, _targetNormalBg, true);

            if (null != hoverTween && true == hoverTween.IsActive())
            {
                hoverTween.Kill();
                hoverTween = null;
            }

            Sequence _seq = DOTween.Sequence();
            for (int i = 0; i < visualChildren.Count; i++)
            {
                if (null != originalLocalX && i < originalLocalX.Length)
                {
                    _seq.Join(visualChildren[i].DOLocalMoveX(originalLocalX[i], hoverMoveDuration).SetEase(hoverMoveEase));
                }
            }
            _seq.SetTarget(this);
            hoverTween = _seq;
        }

        if (null != cursorBoxUI)
        {
            RectTransform _target = null != cursorTargetTransform ? cursorTargetTransform : CachedRectTransform;
            cursorBoxUI.Hide(_target);
        }
    }

    public bool IsMouseOver()
    {
        if (false == gameObject.activeInHierarchy || false == isInitialized) return false;
        if (null != mainController && true == mainController.IsGamepadMode) return false;

        RectTransform _rect = null != clickImage ? clickImage.rectTransform : CachedRectTransform;
        if (null == _rect) return false;

        // 마우스 장치가 없으면 가리키는 위치도 없으므로 호버가 아니다. 예전 Input.mousePosition으로 대신 읽으면
        // 이 프로젝트는 새 입력 시스템 전용(activeInputHandler: 1)이라 InvalidOperationException이 난다.
        UnityEngine.InputSystem.Mouse _mouse = UnityEngine.InputSystem.Mouse.current;
        if (null == _mouse) return false;

        Vector2 _mousePos = _mouse.position.ReadValue();

        Canvas _canvas = GetComponentInParent<Canvas>();
        Camera _cam = (null != _canvas && RenderMode.ScreenSpaceOverlay != _canvas.renderMode)
            ? _canvas.worldCamera
            : null;

        return RectTransformUtility.RectangleContainsScreenPoint(_rect, _mousePos, _cam);
    }

    private void TweenColors(Color _targetShadow, Color _targetBg, bool _isIdle = false)
    {
        if (null != colorTween && true == colorTween.IsActive())
        {
            colorTween.Kill();
            colorTween = null;
        }

        Sequence _seq = DOTween.Sequence();
        bool _isUnlocked = (true == isInitialized && true == myInfo.isUnlocked);

        if (null != uiEffect)
        {
            if (false == _isIdle || false == _isUnlocked)
            {
                uiEffect.enabled = true;
            }

            if (null == cachedGetShadowColor) cachedGetShadowColor = GetShadowColor;
            if (null == cachedSetShadowColor) cachedSetShadowColor = SetShadowColor;

            _seq.Join(DOTween.To(cachedGetShadowColor, cachedSetShadowColor, _targetShadow, colorTransitionDuration).SetEase(colorTransitionEase).SetTarget(uiEffect));

            if (true == _isIdle && true == _isUnlocked)
            {
                if (null == cachedDisableUIEffectIfUnlocked) cachedDisableUIEffectIfUnlocked = DisableUIEffectIfUnlocked;
                _seq.OnComplete(cachedDisableUIEffectIfUnlocked);
            }
        }

        Image _targetBgImg = (null != bgImage) ? bgImage : clickImage;
        if (null != _targetBgImg)
        {
            _seq.Join(_targetBgImg.DOColor(_targetBg, colorTransitionDuration).SetEase(colorTransitionEase).SetTarget(_targetBgImg));
        }
        if (null != frameImage)
        {
            if (true == _isUnlocked)
            {
                _seq.Join(frameImage.DOColor(_targetBg, colorTransitionDuration).SetEase(colorTransitionEase).SetTarget(frameImage));
            }
        }
        if (null != additionalImage)
        {
            Color _targetAdditionalColor = true == _isUnlocked ? additionalUnlockedColor : additionalLockedColor;
            _seq.Join(additionalImage.DOColor(_targetAdditionalColor, colorTransitionDuration).SetEase(colorTransitionEase).SetTarget(additionalImage));
        }

        _seq.SetTarget(this);
        colorTween = _seq;
    }

    private Action pendingUnlockCompleteAction;

    /// <summary>
    /// 잠긴 대지역을 눌렀을 때의 거절 연출(자물쇠 좌우 흔들림 + 열쇠 구멍 번쩍 + 지역 입자)을 처음부터 재생한다.
    /// 해금 연출 중이거나 잠겨 있지 않으면 재생하지 않는다.
    /// </summary>
    public void PlayLockedInteraction()
    {
        if (null == lockDenyFx || false == isInitialized || true == myInfo.isUnlocked)
        {
            return;
        }

        if (null != playingUnlockFx || (null != unlockTween && true == unlockTween.IsActive()))
        {
            return;
        }

        if (null == lockVisualObj || false == lockVisualObj.activeSelf)
        {
            return;
        }

        lockDenyFx.Play();
    }

    /// <summary>
    /// 해금 연출. _unlockFx(공용 오버레이)가 있고 자물쇠가 켜져 있으면 떨림 → 펑 → 흡수 → 번짐 연출을 쓰고,
    /// 없으면 연출 없이 바로 전환한다. 전환(Step1)은 오버레이의 지역 드러남이 끝나는 시점(τ=2.12)에 호출된다.
    /// </summary>
    public void PlayUnlockMotion(Action _onComplete, float _speedRate = 1.0f, HUD_PopupNav_RegionUnlockFx _unlockFx = null)
    {
        pendingUnlockCompleteAction = _onComplete;

        if (null != unlockTween && true == unlockTween.IsActive())
        {
            unlockTween.Kill();
            unlockTween = null;
        }

        StopUnlockFx();

        if (null != lockDenyFx)
        {
            lockDenyFx.Stop();
        }

        if (null != mainController)
        {
            mainController.PlayUnlockStartSoundIfNeeded();
        }

        Sequence _seq = DOTween.Sequence();
        float _timeScale = 1.0f / _speedRate;
        bool _hasLock = (null != lockVisualObj && true == lockVisualObj.activeSelf);
        bool _useFx = (null != _unlockFx && true == _hasLock && null != lockFx);

        if (true == _useFx)
        {
            Image _bgTarget = (null != bgImage) ? bgImage : clickImage;

            UnlockFxContext _ctx = new UnlockFxContext();
            _ctx.mapType = myInfo.mapType;
            _ctx.buttonRect = _bgTarget.rectTransform;
            _ctx.lockFx = lockFx;
            _ctx.lockedBgColor = _bgTarget.color;
            _ctx.normalBgColor = normalBgColor;

            float _popTime = _unlockFx.GetRealDuration(_speedRate, HUD_PopupNav_RegionUnlockFx.PopTau);
            float _revealTime = _unlockFx.GetRealDuration(_speedRate, HUD_PopupNav_RegionUnlockFx.RevealTau);
            float _endTime = _unlockFx.GetRealDuration(_speedRate, HUD_PopupNav_RegionUnlockFx.EndTau);

            playingUnlockFx = _unlockFx;
            _unlockFx.Play(_ctx, _speedRate);

            _seq.AppendInterval(_popTime);
            _seq.AppendCallback(cachedUnlockSound);
            _seq.AppendInterval(_revealTime - _popTime);
            _seq.AppendCallback(cachedUnlockStep1);
            _seq.AppendInterval(_endTime - _revealTime);
        }
        else
        {
            if (true == _hasLock)
            {
                _seq.AppendCallback(cachedUnlockSound);
            }

            _seq.AppendCallback(cachedUnlockStep1);
            _seq.AppendInterval(unlockDuration * _timeScale);
        }

        _seq.AppendCallback(cachedUnlockStep2);

        if (null != newIndicatorObj)
        {
            _seq.Append(newIndicatorObj.transform.DOScale(Vector3.one, 0.4f * _timeScale).SetEase(Ease.OutBack));
        }

        _seq.OnComplete(cachedUnlockMotionComplete);
        unlockTween = _seq;
    }

    private void StopUnlockFx()
    {
        if (null != playingUnlockFx)
        {
            playingUnlockFx.Stop();
            playingUnlockFx = null;
        }
    }

    private void OnUnlockStep1()
    {
        if (null != lockVisualObj)
        {
            Image _img = lockVisualObj.GetComponent<Image>();
            if (null != _img)
            {
                _img.enabled = false;
            }
            else
            {
                lockVisualObj.SetActive(false);
            }
        }

        myInfo.isUnlocked = true;
        
        Image _targetImage = (null != bgImage) ? bgImage : clickImage;
        if (null != _targetImage && null != unlockedBgSprite)
        {
            _targetImage.sprite = unlockedBgSprite;
        }

        // 오버레이가 드러낸 칸은 일반 배경색으로 가라앉는 중이므로 Background도 같은 색으로 즉시 맞춘다.
        if (null != playingUnlockFx && null != _targetImage)
        {
            _targetImage.color = normalBgColor;
        }

        Color _targetNormalShadow = normalShadowColor;
        Color _targetNormalBg = normalBgColor;
        TweenColors(_targetNormalShadow, _targetNormalBg, true);
    }

    private void OnUnlockStep2()
    {
        if (null != newIndicatorObj)
        {
            newIndicatorObj.SetActive(true);
            newIndicatorObj.transform.localScale = Vector3.zero;
        }
    }

    private void OnUnlockMotionComplete()
    {
        myInfo.isUnlocked = true;
        playingUnlockFx = null;

        if (null != lockVisualObj)
        {
            lockVisualObj.SetActive(false);
        }
        pendingUnlockCompleteAction?.Invoke();
        pendingUnlockCompleteAction = null;

        if (true == isPointerOver)
        {
            EvaluateHoverState();
        }
    }

    private Tween selectTween;

    public void SetSelectedState(bool _isSelected, bool _playClickAnim = true)
    {
        isSelected = _isSelected;

        if (null != selectTween && true == selectTween.IsActive())
        {
            selectTween.Kill();
            selectTween = null;
        }

        if (null != hoverTween && true == hoverTween.IsActive())
        {
            hoverTween.Kill();
            hoverTween = null;
        }

        if (null != uiEffect)
        {
            uiEffect.edgeMode = _isSelected ? EdgeMode.Shiny : EdgeMode.None;
        }

        bool _isUnlocked = (true == isInitialized && true == myInfo.isUnlocked);

        if (true == _isSelected)
        {
            Color _targetHoverShadow = _isUnlocked ? hoverShadowColor : lockedHoverShadowColor;
            Color _targetHoverBg = _isUnlocked ? hoverBgColor : lockedHoverBgColor;

            if (true == _playClickAnim)
            {
                Sequence _seq = DOTween.Sequence();
                for (int i = 0; i < visualChildren.Count; i++)
                {
                    if (null != originalLocalX && i < originalLocalX.Length)
                    {
                        _seq.Join(visualChildren[i].DOLocalMoveX(originalLocalX[i] + hoverMoveX, hoverMoveDuration).SetEase(hoverMoveEase));
                    }
                    _seq.Join(visualChildren[i].DOPunchScale(new Vector3(selectPunchStrength, selectPunchStrength, 1f) - Vector3.one, selectDuration, 5, 0.5f));
                }
                _seq.SetTarget(this);
                selectTween = _seq;
                TweenColors(_targetHoverShadow, _targetHoverBg, false);
            }
            else
            {
                bool _needMove = false;
                for (int i = 0; i < visualChildren.Count; i++)
                {
                    if (null != originalLocalX && i < originalLocalX.Length && 0.1f < Mathf.Abs(visualChildren[i].localPosition.x - (originalLocalX[i] + hoverMoveX)))
                    {
                        _needMove = true;
                        break;
                    }
                }

                if (true == _needMove)
                {
                    Sequence _seq = DOTween.Sequence();
                    for (int i = 0; i < visualChildren.Count; i++)
                    {
                        visualChildren[i].localScale = Vector3.one;
                        if (null != originalLocalX && i < originalLocalX.Length)
                        {
                            _seq.Join(visualChildren[i].DOLocalMoveX(originalLocalX[i] + hoverMoveX, hoverMoveDuration).SetEase(hoverMoveEase));
                        }
                    }
                    _seq.SetTarget(this);
                    selectTween = _seq;
                }
                else
                {
                    for (int i = 0; i < visualChildren.Count; i++)
                    {
                        visualChildren[i].localScale = Vector3.one;
                        if (null != originalLocalX && i < originalLocalX.Length)
                        {
                            visualChildren[i].localPosition = new Vector3(originalLocalX[i] + hoverMoveX, visualChildren[i].localPosition.y, visualChildren[i].localPosition.z);
                        }
                    }
                }
                TweenColors(_targetHoverShadow, _targetHoverBg, false);
            }
        }
        else
        {
            Color _targetNormalShadow = _isUnlocked ? normalShadowColor : lockedNormalShadowColor;
            Color _targetNormalBg = _isUnlocked ? normalBgColor : lockedNormalBgColor;

            if (null != hoverTween && true == hoverTween.IsActive())
            {
                hoverTween.Kill();
                hoverTween = null;
            }

            if (true == _playClickAnim)
            {
                Sequence _seq = DOTween.Sequence();
                for (int i = 0; i < visualChildren.Count; i++)
                {
                    visualChildren[i].localScale = Vector3.one;
                    if (null != originalLocalX && i < originalLocalX.Length)
                    {
                        _seq.Join(visualChildren[i].DOLocalMoveX(originalLocalX[i], hoverMoveDuration).SetEase(hoverMoveEase));
                    }
                }
                _seq.SetTarget(this);
                hoverTween = _seq;
            }
            else
            {
                bool _needMove = false;
                for (int i = 0; i < visualChildren.Count; i++)
                {
                    if (null != originalLocalX && i < originalLocalX.Length && 0.1f < Mathf.Abs(visualChildren[i].localPosition.x - originalLocalX[i]))
                    {
                        _needMove = true;
                        break;
                    }
                }

                if (true == _needMove)
                {
                    Sequence _seq = DOTween.Sequence();
                    for (int i = 0; i < visualChildren.Count; i++)
                    {
                        visualChildren[i].localScale = Vector3.one;
                        if (null != originalLocalX && i < originalLocalX.Length)
                        {
                            _seq.Join(visualChildren[i].DOLocalMoveX(originalLocalX[i], hoverMoveDuration).SetEase(hoverMoveEase));
                        }
                    }
                    _seq.SetTarget(this);
                    hoverTween = _seq;
                }
                else
                {
                    for (int i = 0; i < visualChildren.Count; i++)
                    {
                        visualChildren[i].localScale = Vector3.one;
                        if (null != originalLocalX && i < originalLocalX.Length)
                        {
                            visualChildren[i].localPosition = new Vector3(originalLocalX[i], visualChildren[i].localPosition.y, visualChildren[i].localPosition.z);
                        }
                    }
                }
            }
            TweenColors(_targetNormalShadow, _targetNormalBg, true);
        }
    }

    public void ClearNewIndicator()
    {
        if (null != newIndicatorObj && true == newIndicatorObj.activeSelf)
        {
            if (null != clearNewTween && true == clearNewTween.IsActive())
            {
                return;
            }

            Transform _newTr = newIndicatorObj.transform;
            _newTr.localScale = Vector3.one;

            if (null == newIndicatorParticle)
            {
                newIndicatorParticle = newIndicatorObj.GetComponentInChildren<ParticleSystem>();
            }

            Sequence _seq = DOTween.Sequence();

            // 1. 뽀잉 하면서 눌리는 느낌 (가로는 살짝 퍼지고 세로는 눌림)
            _seq.Append(_newTr.DOScale(new Vector3(1.2f, 0.7f, 1f), 0.1f).SetEase(Ease.OutQuad));

            // 2 & 3. Y축은 원래 스케일로 돌아가면서 X축은 0으로 줄어들고, 동시에 파티클 재생
            _seq.AppendCallback(cachedPlayParticle);
            _seq.Append(_newTr.DOScale(new Vector3(0f, 1f, 1f), 0.15f).SetEase(Ease.InQuad));

            _seq.OnComplete(cachedClearNewComplete);
            _seq.SetTarget(this);

            clearNewTween = _seq;
        }
    }

    private void PlayNewIndicatorParticle()
    {
        if (null != newIndicatorParticle)
        {
            newIndicatorParticle.Play();
        }
    }

    private void PlayUnlockSound()
    {
        Sound.PlayUI(SoundID.NaviUnLock);
        Sound.PlayUI(SoundID.NaviUnLockEX);
    }

    private void OnClearNewComplete()
    {
        if (null != newIndicatorObj)
        {
            newIndicatorObj.SetActive(false);
            newIndicatorObj.transform.localScale = Vector3.one;
        }
    }

    private Color GetShadowColor() 
    { 
        if (null != uiEffect) return uiEffect.shadowColor; 
        return Color.clear;
    }
    
    private void SetShadowColor(Color c) 
    { 
        if (null != uiEffect) uiEffect.shadowColor = c; 
    }

    private void DisableUIEffectIfUnlocked() 
    { 
        if (null != uiEffect && true == isInitialized && true == myInfo.isUnlocked) 
        {
            uiEffect.enabled = false; 
        }
    }


    private void OnDestroy()
    {
        StopUnlockFx();
        if (null != colorTween && true == colorTween.IsActive()) { colorTween.Kill(); colorTween = null; }
        if (null != hoverTween && true == hoverTween.IsActive()) { hoverTween.Kill(); hoverTween = null; }
        if (null != unlockTween && true == unlockTween.IsActive()) { unlockTween.Kill(); unlockTween = null; }
        if (null != selectTween && true == selectTween.IsActive()) { selectTween.Kill(); selectTween = null; }
        if (null != clearNewTween && true == clearNewTween.IsActive()) { clearNewTween.Kill(); clearNewTween = null; }
    }
}
