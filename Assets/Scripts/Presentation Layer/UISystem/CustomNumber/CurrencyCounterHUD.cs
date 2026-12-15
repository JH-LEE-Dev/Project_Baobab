using System;
using NaughtyAttributes;
using UnityEngine;
using UnityEngine.UI;

namespace PresentationLayer.UISystem.CustomNumber
{
    public enum CurrencyCounterLayoutMode
    {
        Left,
        CenterContent,
    }

    public class CurrencyCounterHUD : MonoBehaviour
    {
        private const float ShinyEffectInterval = 3.0f;
        [Serializable]
        private struct CurrencyIconEntry
        {
            public MoneyType moneyType;
            public Sprite icon;
        }

        [Header("UI References")]
        [SerializeField] private Image currencyIcon;
        [SerializeField] private ShinyEffectComponent currencyIconShinyEffect;
        [SerializeField] private CurrencyFontHUD currencyFontHUD;

        [Header("Currency Icons")]
        [SerializeField] private CurrencyIconEntry[] iconEntries;

        [Header("Layout")]
        [SerializeField] private CurrencyCounterLayoutMode layoutMode = CurrencyCounterLayoutMode.Left;
        [SerializeField] private float contentSpacing = 2.0f;

        [Header("Default")]
        [SerializeField] private MoneyType defaultMoneyType = MoneyType.Coin;
        [SerializeField] private long defaultValue;

        [Header("Zero Dim Settings")]
        [SerializeField] private bool dimWhenZero = false;
        [SerializeField] [Range(0.0f, 1.0f)] private float zeroAlpha = 0.35f;
        [SerializeField] [Range(0.0f, 1.0f)] private float normalAlpha = 1.0f;
        [SerializeField] private CanvasGroup canvasGroup;

#if UNITY_EDITOR
        // 인스펙터 테스트 버튼용 값이라 버튼과 함께 빌드에서 뺀다.
        [Header("Debug (빌드에는 포함되지 않음)")]
        [SerializeField] private long debugIncreaseAmount = 100;
        [SerializeField] private long debugDecreaseAmount = 100;
#endif

        private MoneyType currentMoneyType = MoneyType.None;
        private long currentValue;
        private bool initialized;
        private RectTransform currencyIconRect;
        private CanvasGroup currencyIconGroup;
        private RectTransform currencyFontRect;
        private Vector2 defaultIconPosition;
        private Vector2 defaultFontPosition;
        private bool hasCachedLayout;

        public void Initialize()
        {
            if (initialized)
                return;

            initialized = true;

            if (null == canvasGroup)
                canvasGroup = GetComponent<CanvasGroup>();

            if (null == canvasGroup && dimWhenZero)
                canvasGroup = gameObject.AddComponent<CanvasGroup>();

            LayoutElement _layoutElement = GetComponent<LayoutElement>();
            if (null == _layoutElement)
            {
                _layoutElement = gameObject.AddComponent<LayoutElement>();
                _layoutElement.minHeight = 16.0f;
                _layoutElement.preferredHeight = 16.0f;
                _layoutElement.minWidth = 50.0f;
                _layoutElement.preferredWidth = 50.0f;
            }

            if (null == currencyIcon)
                currencyIcon = transform.Find("CurrencyIcon")?.GetComponent<Image>();

            if (null == currencyFontHUD)
                currencyFontHUD = GetComponentInChildren<CurrencyFontHUD>(true);

            if (null == currencyIconShinyEffect && null != currencyIcon)
                currencyIconShinyEffect = currencyIcon.GetComponent<ShinyEffectComponent>();

            CacheLayout();
            SubscribeFontBoundsChanged();
            currencyFontHUD?.Initialize();
            SetMoneyType(defaultMoneyType);
            SetNumber(defaultValue);
            UpdateDimState(defaultValue);
            RefreshLayout();
        }

        private void OnEnable()
        {
            RefreshCurrencyIconShinySchedule();
        }

        private void OnDisable()
        {
            CancelInvoke(nameof(ReplayCurrencyIconShinyEffect));
        }

        private void OnDestroy()
        {
            if (null != currencyFontHUD)
                currencyFontHUD.VisibleContentBoundsChanged -= RefreshLayout;
        }

        public void SetDimWhenZero(bool _enable, float _zeroAlpha = 0.35f, float _normalAlpha = 1.0f)
        {
            InitializeIfNeeded();

            dimWhenZero = _enable;
            zeroAlpha = _zeroAlpha;
            normalAlpha = _normalAlpha;

            if (dimWhenZero && null == canvasGroup)
            {
                canvasGroup = GetComponent<CanvasGroup>();
                if (null == canvasGroup)
                    canvasGroup = gameObject.AddComponent<CanvasGroup>();
            }

            UpdateDimState(currentValue);
        }

        private void UpdateDimState(long _value)
        {
            if (null == canvasGroup)
                return;

            if (false == dimWhenZero)
            {
                canvasGroup.alpha = normalAlpha;
                return;
            }

            canvasGroup.alpha = 0 >= _value ? zeroAlpha : normalAlpha;
        }

        public void SetMoneyType(MoneyType _moneyType)
        {
            InitializeIfNeeded();

            currentMoneyType = _moneyType;

            Sprite _icon = GetIcon(_moneyType);
            if (null == currencyIcon)
                return;

            currencyIcon.sprite = _icon;
            currencyIcon.gameObject.SetActive(null != _icon);

            if (null != currencyIconShinyEffect)
                currencyIconShinyEffect.UseShinyEffect = null != _icon && IsGemOreCurrency(_moneyType);

            RefreshCurrencyIconShinySchedule();
            RefreshLayout();
        }

        public void SetNumber(long _value)
        {
            InitializeIfNeeded();

            // currentValue만 보고 조기 반환하면 안 된다: SetNumberAnimated()는 실제 연출이 끝나기 전에
            // currentValue를 목표값으로 미리 당겨놓으므로, 애니메이션 도중 같은 목표값으로 SetNumber()를
            // 불러 강제로 스냅시키려 해도(예: 세이브 로드 직후 재동기화) 여기서 조용히 씹혀 진행 중이던
            // 트윈/사운드가 멈추지 않는다. 실제 판단은 currencyFontHUD.SetNumber()의 자체 가드
            // (표시값 + 활성 트윈 여부까지 확인함)에 맡긴다.
            currentValue = _value;
            currencyFontHUD?.SetNumber(currentValue);
            UpdateDimState(currentValue);
        }

        public void SetNumberAnimated(long _value, bool _useAmountPivotB = false)
        {
            InitializeIfNeeded();

            if (currentValue == _value)
                return;

            long _previousValue = currentValue;
            currentValue = _value;
            currencyFontHUD?.SetNumberAnimated(currentValue, currentValue - _previousValue, _useAmountPivotB);
            UpdateDimState(currentValue);
        }

        public void SetMode(CurrencyFontAlignmentMode _mode)
        {
            InitializeIfNeeded();
            currencyFontHUD?.SetMode(_mode);
        }

        // 아이콘과 본 금액을 숨기고 증감 "+N"만 보이게 한다. 배치는 그대로 둬 "+N"은 평소와 같은 자리에 뜬다.
        public void SetAmountOnly(bool _amountOnly)
        {
            InitializeIfNeeded();

            // 아이콘의 반짝임(ShinyEffectComponent)은 숨겨진 자식 오브젝트로 그려지므로 Image만 끄면 남는다. 아이콘째 투명하게 만든다.
            if (null != currencyIcon && (_amountOnly || null != currencyIconGroup))
            {
                if (null == currencyIconGroup)
                    currencyIconGroup = currencyIcon.GetComponent<CanvasGroup>();
                if (null == currencyIconGroup)
                    currencyIconGroup = currencyIcon.gameObject.AddComponent<CanvasGroup>();

                currencyIconGroup.alpha = _amountOnly ? 0.0f : 1.0f;
            }

            currencyFontHUD?.SetMainGlyphsHidden(_amountOnly);
        }

        // 표시 금액은 건드리지 않고 증감 "+N"만 띄운다.
        public void PlayDeltaAmount(long _amount, bool _useAmountPivotB = false)
        {
            InitializeIfNeeded();
            currencyFontHUD?.PlayDeltaAmountMotion(_amount, _useAmountPivotB);
        }

        public void SetLayoutMode(CurrencyCounterLayoutMode _mode)
        {
            InitializeIfNeeded();

            if (layoutMode == _mode)
                return;

            layoutMode = _mode;
            RefreshLayout();
        }

        public CurrencyCounterLayoutMode GetLayoutMode()
        {
            return layoutMode;
        }

        public MoneyType GetMoneyType()
        {
            return currentMoneyType;
        }

        public long GetNumber()
        {
            return currentValue;
        }

        private void RefreshCurrencyIconShinySchedule()
        {
            CancelInvoke(nameof(ReplayCurrencyIconShinyEffect));

            if (true == isActiveAndEnabled && null != currencyIconShinyEffect &&
                true == currencyIconShinyEffect.UseShinyEffect)
            {
                InvokeRepeating(nameof(ReplayCurrencyIconShinyEffect),
                    ShinyEffectInterval, ShinyEffectInterval);
            }
        }

        private void ReplayCurrencyIconShinyEffect()
        {
            if (null == currencyIconShinyEffect || false == currencyIconShinyEffect.UseShinyEffect)
            {
                CancelInvoke(nameof(ReplayCurrencyIconShinyEffect));
                return;
            }

            currencyIconShinyEffect.PlayEffect();
        }

        private void InitializeIfNeeded()
        {
            if (false == initialized)
                Initialize();
        }

        private void CacheLayout()
        {
            if (hasCachedLayout)
                return;

            currencyIconRect = null != currencyIcon ? currencyIcon.rectTransform : null;
            currencyFontRect = null != currencyFontHUD ? currencyFontHUD.GetComponent<RectTransform>() : null;

            if (null != currencyIconRect)
                defaultIconPosition = currencyIconRect.anchoredPosition;

            if (null != currencyFontRect)
                defaultFontPosition = currencyFontRect.anchoredPosition;

            hasCachedLayout = true;
        }

        private void SubscribeFontBoundsChanged()
        {
            if (null == currencyFontHUD)
                return;

            currencyFontHUD.VisibleContentBoundsChanged -= RefreshLayout;
            currencyFontHUD.VisibleContentBoundsChanged += RefreshLayout;
        }

        private void RefreshLayout()
        {
            if (false == hasCachedLayout)
                CacheLayout();

            if (layoutMode == CurrencyCounterLayoutMode.Left)
            {
                RestoreDefaultLayout();
                return;
            }

            bool _hasIcon = null != currencyIconRect && currencyIcon.gameObject.activeSelf;
            bool _hasFont = null != currencyFontRect && currencyFontHUD.gameObject.activeSelf &&
                            currencyFontHUD.VisibleContentWidth > 0.0f;

            float _iconWidth = _hasIcon ? currencyIconRect.rect.width : 0.0f;
            float _fontWidth = _hasFont ? currencyFontHUD.VisibleContentWidth : 0.0f;
            float _spacing = _hasIcon && _hasFont ? Mathf.Max(0.0f, contentSpacing) : 0.0f;
            float _leftEdge = -(_iconWidth + _spacing + _fontWidth) * 0.5f;
            float _pixelUnit = null != currencyFontHUD ? currencyFontHUD.PixelUnit : 1.0f;
            _leftEdge = SnapToPixelGrid(_leftEdge, _pixelUnit);

            if (_hasIcon)
            {
                Vector2 _position = currencyIconRect.anchoredPosition;
                _position.x = SnapToPixelGrid(
                    _leftEdge + (_iconWidth * currencyIconRect.pivot.x),
                    _pixelUnit);
                currencyIconRect.anchoredPosition = _position;
                _leftEdge += _iconWidth + _spacing;
            }

            if (_hasFont)
            {
                Vector2 _position = currencyFontRect.anchoredPosition;
                _position.x = SnapToPixelGrid(
                    _leftEdge - currencyFontHUD.VisibleContentLeftEdge,
                    _pixelUnit);
                currencyFontRect.anchoredPosition = _position;
            }
        }

        private static float SnapToPixelGrid(float _value, float _pixelUnit)
        {
            _pixelUnit = Mathf.Max(0.0001f, _pixelUnit);
            return Mathf.Round(_value / _pixelUnit) * _pixelUnit;
        }

        private void RestoreDefaultLayout()
        {
            if (null != currencyIconRect)
                currencyIconRect.anchoredPosition = defaultIconPosition;

            if (null != currencyFontRect)
                currencyFontRect.anchoredPosition = defaultFontPosition;
        }

        private static bool IsGemOreCurrency(MoneyType _moneyType)
        {
            return MoneyType.GoldOre == _moneyType
                || MoneyType.DiamondOre == _moneyType
                || MoneyType.PrismOre == _moneyType;
        }

        private Sprite GetIcon(MoneyType _moneyType)
        {
            if (null == iconEntries)
                return null;

            for (int i = 0; i < iconEntries.Length; i++)
            {
                if (iconEntries[i].moneyType == _moneyType)
                    return iconEntries[i].icon;
            }

            return null;
        }

        private void PlayPlusMotion()
        {
            currencyFontHUD?.PlayIncreaseMotion();
        }

        private void PlayMinusMotion()
        {
            currencyFontHUD?.PlayDecreaseMotion();
        }

        // 인스펙터 테스트 버튼 - 에디터에서 사람이 눌러야만 실행되므로 빌드에는 넣지 않는다.
#if UNITY_EDITOR
        [Button("SetCurrencyText")]
        private void SetCurrencyText()
        {
            SetNumber(1234);
        }

        [Button("Test CenterPivot")]
        private void Test1()
        {
            currencyFontHUD.SetMode(CurrencyFontAlignmentMode.Center);
        }

        [Button("Test LeftPivot")]
        private void Test2()
        {
            currencyFontHUD.SetMode(CurrencyFontAlignmentMode.Left);
        }



        [Button("Debug Play Plus Motion (Pivot B)")]
        private void DebugPlayPlusMotionB()
        {
            InitializeIfNeeded();
            SetNumberAnimated(currentValue + Math.Max(1L, debugIncreaseAmount), true);
        }



        [Button("Debug Play Plus Motion")]
        private void DebugPlayPlusMotion()
        {
            InitializeIfNeeded();
            SetNumberAnimated(currentValue + Math.Max(1L, debugIncreaseAmount));
        }

        [Button("Debug Play Minus Motion")]
        private void DebugPlayMinusMotion()
        {
            InitializeIfNeeded();
            SetNumberAnimated(Math.Max(0L, currentValue - Math.Max(1L, debugDecreaseAmount)));
        }

        [Button("Debug Replay Increase FX")]
        private void DebugReplayIncreaseFx()
        {
            InitializeIfNeeded();
            PlayPlusMotion();
        }

        [Button("Debug Replay Decrease FX")]
        private void DebugReplayDecreaseFx()
        {
            InitializeIfNeeded();
            PlayMinusMotion();
        }
#endif

    }
}
