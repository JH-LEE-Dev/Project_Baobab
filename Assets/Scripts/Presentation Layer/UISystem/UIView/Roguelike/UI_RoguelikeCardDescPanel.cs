using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;

/// <summary>카드 선택 툴팁과 보유 카드 상세 패널의 내용 및 텍스트 배치.</summary>
public class UI_RoguelikeCardDescPanel : MonoBehaviour
{
    // 레벨 표기 I~VI(액티브 7레벨은 VI까지, 마지막 레벨은 MAX). 공통 패시브는 I~IV, 마지막(5레벨)이 MAX.
    private static readonly string[] LevelLabels = { string.Empty, "I", "II", "III", "IV", "V", "VI" };
    private const string RubyLabel = "±";
    public const string UpgradeColorHex = "#54D86A";
    public const string FailColorHex = "#B94A42";
    public const string MaxColorHex = "#58D7F2";
    private const string BenefitColorTag = "<color=" + UpgradeColorHex + ">";
    private const string DemeritColorTag = "<color=" + FailColorHex + ">";
    private const string MaxColorTag = "<color=" + MaxColorHex + ">";
    private const string ColorEndTag = "</color>";
    private const string BenefitMarker = "{+}";
    private const string DemeritMarker = "{-}";
    private const string EndMarker = "{/}";
    private const char MarkerStartChar = '{';
    private static readonly Regex TooltipPercent = new Regex(
        @"<color=#54D86A>[^<>]*</color>|<[^>]*>|([+\-−]?(?:\p{Nd}+(?:[.,]\p{Nd}+)?[ \u00a0\u202f]*[%％٪]|[%％٪][ \u00a0\u202f]*\p{Nd}+(?:[.,]\p{Nd}+)?))", RegexOptions.IgnoreCase);
    private static readonly MatchEvaluator ColorTooltipPercent = match =>
        match.Groups[1].Success ? BenefitColorTag + match.Value + ColorEndTag : match.Value;

    public const float MinPanelWidth = 190f;
    public const float MinPanelHeight = 36f;
    private const float DefaultMaxPanelWidth = 320f;
    private const float PaddingX = 6f;
    private const float PaddingY = 4f;
    // 카드 선택 화면은 9-슬라이스 바탕(본편 툴팁 바탕, 테두리 2px + 둥근 모서리) 위에 글자를 얹으므로 테두리 + 여백만큼 안쪽으로 들인다.
    private const float SelectPaddingX = 12f;
    private const float SelectPaddingY = 8f;
    private const float RowGap = 2f;
    // 구분선이 있으면 이름 줄과 설명 사이에 선(dividerThickness칸) + 위아래 3칸씩을 둔다.
    private const float DividerMargin = 3f;
    private const float LevelGap = 6f;
    private const float MinLineHeight = 12f;
    private const float Unbounded = 10000f;

    //외부 의존성 (프리팹에서 연결)
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text levelText;
    [SerializeField] private TMP_Text descriptionText;
    // 선택. 있으면 이름 줄 아래에 구분선을 놓는다(보유 카드 확인 화면 1칸, 카드 선택 화면은 본편 툴팁 선 그림 2칸).
    [SerializeField] private RectTransform divider;
    [SerializeField] private float dividerThickness = 1f;
    [SerializeField, Tooltip("카드 선택 화면은 제목과 레벨을 한 줄에 놓고 내용에 맞춰 패널을 배치한다.")]
    private bool bCardSelectMode;

    //상태 변수
    private LocalizationManager localizationManager;
    private float maxPanelWidth = DefaultMaxPanelWidth;
    private float fixedWidth;
    private readonly StringBuilder benefitBuilder = new StringBuilder(128);
    private readonly StringBuilder demeritBuilder = new StringBuilder(64);
    private readonly StringBuilder descriptionBuilder = new StringBuilder(256);
    private readonly StringBuilder markerBuilder = new StringBuilder(256);
    private readonly StringBuilder levelBuilder = new StringBuilder(32);

    public void Initialize(LocalizationManager _localizationManager)
    {
        localizationManager = _localizationManager;
    }

    /// <summary>패널이 넓어질 수 있는 한계 폭. 화면이 좁으면 화면 폭 안으로 제한한다.</summary>
    public void SetMaxWidth(float _width)
    {
        maxPanelWidth = Mathf.Clamp(_width, MinPanelWidth, DefaultMaxPanelWidth);
    }

    /// <summary>카드 선택 툴팁이 사용할 수 있는 화면 폭.</summary>
    public void SetWidthLimit(float _width)
    {
        maxPanelWidth = Mathf.Max(SelectPaddingX * 2f + 2f, Mathf.Floor(_width * 0.5f) * 2f);
    }

    /// <summary>0보다 크면 내용과 관계없이 이 폭으로 그린다. 0이면 내용에 맞춘 폭.</summary>
    public void SetFixedWidth(float _width)
    {
        fixedWidth = _width;
    }

    // // 표시

    public void SetCard(in RoguelikeCardViewData _data)
    {
        GetCardTexts(in _data, out string name, out string level, out string description);
        ApplyTexts(name, level, description);
        Show();
    }

    /// <summary>카드가 아닌 항목(건너뛰기·리롤 버튼)의 이름과 설명.</summary>
    public void SetInfo(string _name, string _description)
    {
        ApplyTexts(_name, string.Empty, _description);
        Show();
    }

    public void Clear()
    {
        ApplyTexts(string.Empty, string.Empty, string.Empty);
        Show();
    }

    /// <summary>
    /// 보유 카드 확인 화면. 기본 설명만 보여 준다(효과 줄 없음).
    /// 줄바꿈·폭 규칙은 카드 선택 화면과 같다.
    /// </summary>
    public void SetOwnedCard(in RoguelikeOwnedCardViewData _data)
    {
        ApplyOwnedTexts(in _data);
        Show();
    }

    public float MeasureOwnedHeight(in RoguelikeOwnedCardViewData _data)
    {
        SetOwnedCard(in _data);
        return ((RectTransform)transform).sizeDelta.y;
    }

    public float MeasureCardHeight(in RoguelikeCardViewData _data)
    {
        GetCardTexts(in _data, out string name, out string level, out string description);
        return Layout(name, level, description, false);
    }

    public float MeasureInfoHeight(string _name, string _description)
    {
        return Layout(_name, string.Empty, _description, false);
    }

    private void GetCardTexts(in RoguelikeCardViewData _data, out string _name, out string _level, out string _description)
    {
        _name = LocalizeCard(_data.nameKey);
        _level = GetLevelLabel(in _data);
        _description = BuildDescription(in _data);
        if (bCardSelectMode)
        {
            if (0 < _level.Length) _name += " " + _level;
            _level = string.Empty;
            return;
        }

        _level = ColorLevelLabel(_level, _data.kind, _data.bRuby, _data.levelAfterPurchase, _data.maxLevel);
    }

    private void ApplyOwnedTexts(in RoguelikeOwnedCardViewData _data)
    {
        string levelLabel = BuildLevelLabel(localizationManager, _data.kind, _data.bRuby, _data.level, _data.maxLevel);
        levelLabel = ColorLevelLabel(levelLabel, _data.kind, _data.bRuby, _data.level, _data.maxLevel);
        ApplyTexts(LocalizeCard(_data.nameKey), levelLabel, BuildOwnedDescription(in _data));
    }

    private string ColorLevelLabel(string _label, ECardKind _kind, bool _bRuby, int _level, int _maxLevel)
    {
        if (string.IsNullOrEmpty(_label) || _bRuby || ECardKind.Ruby == _kind || ECardKind.Prism == _kind) return _label;

        bool bMax = 0 < _maxLevel && Mathf.Max(1, _level) >= _maxLevel;
        if (false == bMax) return _label;

        levelBuilder.Clear();
        levelBuilder.Append(MaxColorTag).Append(_label).Append(ColorEndTag);
        return levelBuilder.ToString();
    }

    /// <summary>기본 설명 + 현재 보유 레벨까지의 누적 효과 줄(버프는 금색, 계약 디메리트는 붉은색). 효과 줄이 없으면 기본 설명만이다.</summary>
    private string BuildOwnedDescription(in RoguelikeOwnedCardViewData _data)
    {
        string rawDescription = RoguelikeCardEffectText.FormatDescription(_data.card, _data.level, true, localizationManager, LocalizeCard(_data.descriptionKey));
        string description = ApplyColorMarkers(rawDescription);
        RoguelikeCardEffectText.BuildOwned(in _data, localizationManager, benefitBuilder, demeritBuilder, "\n");
        return AppendEffectBuilders(description);
    }

    /// <summary>기본 설명 + 고르면 적용되는 효과 줄(버프는 금색, 계약 디메리트는 붉은색). 효과 줄이 없으면 기본 설명만이다.</summary>
    private string BuildDescription(in RoguelikeCardViewData _data)
    {
        string rawDescription = RoguelikeCardEffectText.FormatDescription(_data.card, _data.levelAfterPurchase, false, localizationManager, LocalizeCard(_data.descriptionKey));
        RoguelikeCardEffectText.Build(in _data, localizationManager, benefitBuilder, demeritBuilder);
        if (false == bCardSelectMode) return AppendEffectBuilders(ApplyColorMarkers(rawDescription));

        descriptionBuilder.Clear();
        descriptionBuilder.Append(rawDescription);
        if (0 < benefitBuilder.Length) descriptionBuilder.Append('\n').Append(benefitBuilder);
        if (0 < demeritBuilder.Length) descriptionBuilder.Append('\n').Append(demeritBuilder);
        string tooltipDescription = descriptionBuilder.ToString();
        tooltipDescription = tooltipDescription.Replace(BenefitMarker, string.Empty)
            .Replace(DemeritMarker, string.Empty).Replace(EndMarker, string.Empty);
        return TooltipPercent.Replace(tooltipDescription, ColorTooltipPercent).TrimStart('\n');
    }

    private string AppendEffectBuilders(string _description)
    {
        if (0 == benefitBuilder.Length && 0 == demeritBuilder.Length) return _description;

        descriptionBuilder.Clear();
        descriptionBuilder.Append(_description);

        if (0 < benefitBuilder.Length)
        {
            if (0 < descriptionBuilder.Length) descriptionBuilder.Append('\n');
            descriptionBuilder.Append(BenefitColorTag).Append(benefitBuilder).Append(ColorEndTag);
        }

        if (0 < demeritBuilder.Length)
        {
            if (0 < descriptionBuilder.Length) descriptionBuilder.Append('\n');
            descriptionBuilder.Append(DemeritColorTag).Append(demeritBuilder).Append(ColorEndTag);
        }

        return descriptionBuilder.ToString();
    }

    /// <summary>
    /// 설명 안의 색 마커를 리치텍스트로 바꾼다. {+} → 버프색 시작, {-} → 디메리트색 시작, {/} → 색 끝. 닫지 않은 마커는 끝에서 닫는다.
    /// 마커가 없으면 원문을 그대로 돌려준다.
    /// </summary>
    private string ApplyColorMarkers(string _text)
    {
        if (string.IsNullOrEmpty(_text) || 0 > _text.IndexOf(MarkerStartChar)) return _text;

        markerBuilder.Clear();
        bool bOpen = false;
        int i = 0;
        while (i < _text.Length)
        {
            if (MarkerStartChar == _text[i])
            {
                if (0 == string.CompareOrdinal(_text, i, BenefitMarker, 0, BenefitMarker.Length))
                {
                    if (true == bOpen) markerBuilder.Append(ColorEndTag);
                    markerBuilder.Append(BenefitColorTag);
                    bOpen = true;
                    i += BenefitMarker.Length;
                    continue;
                }

                if (0 == string.CompareOrdinal(_text, i, DemeritMarker, 0, DemeritMarker.Length))
                {
                    if (true == bOpen) markerBuilder.Append(ColorEndTag);
                    markerBuilder.Append(DemeritColorTag);
                    bOpen = true;
                    i += DemeritMarker.Length;
                    continue;
                }

                if (0 == string.CompareOrdinal(_text, i, EndMarker, 0, EndMarker.Length))
                {
                    if (true == bOpen) markerBuilder.Append(ColorEndTag);
                    bOpen = false;
                    i += EndMarker.Length;
                    continue;
                }
            }

            markerBuilder.Append(_text[i]);
            i++;
        }

        if (true == bOpen) markerBuilder.Append(ColorEndTag);
        return markerBuilder.ToString();
    }

    private void ApplyTexts(string _name, string _level, string _description)
    {
        gameObject.SetActive(true);

        nameText.text = _name;
        levelText.text = _level;
        descriptionText.text = _description;
    }

    private float PadX => bCardSelectMode ? SelectPaddingX : PaddingX;
    private float PadY => bCardSelectMode ? SelectPaddingY : PaddingY;

    private void Show()
    {
        Layout(nameText.text, levelText.text, descriptionText.text, true);
    }

    private float Layout(string _name, string _level, string _description, bool _bApply)
    {
        float levelWidth = PreferredWidth(levelText, _level);
        float levelSpace = 0f < levelWidth ? levelWidth + LevelGap : 0f;
        float panelWidth = fixedWidth;
        if (0f >= panelWidth)
        {
            float titleWidth = PreferredWidth(nameText, _name) + levelSpace;
            float preferredWidth = Mathf.Max(titleWidth, PreferredWidth(descriptionText, _description)) + PadX * 2f;
            panelWidth = bCardSelectMode
                ? Mathf.Min(maxPanelWidth, Mathf.Ceil(preferredWidth * 0.5f) * 2f)
                : Mathf.Clamp(preferredWidth, MinPanelWidth, maxPanelWidth);
        }

        float innerWidth = panelWidth - PadX * 2f;
        float nameWidth = Mathf.Max(0f, innerWidth - levelSpace);
        float nameHeight = Mathf.Max(MinLineHeight, MeasureHeight(nameText, _name, nameWidth));
        float descHeight = string.IsNullOrEmpty(_description) ? 0f : Mathf.Max(MinLineHeight, MeasureHeight(descriptionText, _description, innerWidth));
        float dividerSpace = null != divider ? DividerMargin * 2f + dividerThickness : RowGap;
        float descTop = PadY + nameHeight + dividerSpace;
        float panelHeight = Mathf.Max(MinPanelHeight, descTop + descHeight + PadY);
        if (false == _bApply) return panelHeight;

        SetTopLeft(nameText.rectTransform, PadX, PadY, nameWidth, nameHeight);
        SetTopLeft(levelText.rectTransform, panelWidth - PadX - levelWidth, PadY, levelWidth, nameHeight);
        SetTopLeft(descriptionText.rectTransform, PadX, descTop, innerWidth, descHeight);
        if (null != divider) SetTopLeft(divider, PadX, PadY + nameHeight + DividerMargin, innerWidth, dividerThickness);
        ((RectTransform)transform).sizeDelta = new Vector2(panelWidth, panelHeight);
        return panelHeight;
    }

    private static float PreferredWidth(TMP_Text _text, string _value)
    {
        return string.IsNullOrEmpty(_value) ? 0f : Mathf.Ceil(_text.GetPreferredValues(_value, Unbounded, Unbounded).x);
    }

    private static float MeasureHeight(TMP_Text _text, string _value, float _width)
    {
        return Mathf.Ceil(_text.GetPreferredValues(_value, _width, Unbounded).y);
    }

    /// <summary>앵커·피벗이 왼쪽 위(0, 1)인 자식을 패널 왼쪽 위에서 (_left, _top)만큼 떨어진 곳에 놓는다.</summary>
    private static void SetTopLeft(RectTransform _rect, float _left, float _top, float _width, float _height)
    {
        _rect.anchorMin = new Vector2(0f, 1f);
        _rect.anchorMax = new Vector2(0f, 1f);
        _rect.pivot = new Vector2(0f, 1f);
        _rect.sizeDelta = new Vector2(_width, _height);
        _rect.anchoredPosition = new Vector2(Mathf.Floor(_left), -Mathf.Floor(_top));
    }

    private string LocalizeCard(string _key)
    {
        if (string.IsNullOrEmpty(_key)) return string.Empty;

        string text = null != localizationManager ? localizationManager.GetText(_key) : string.Empty;
        return string.IsNullOrEmpty(text) ? _key : text;
    }

    private string GetLevelLabel(in RoguelikeCardViewData _data)
    {
        return BuildLevelLabel(localizationManager, _data.kind, _data.bRuby, _data.levelAfterPurchase, _data.maxLevel);
    }

    /// <summary>
    /// 레벨 표기. 루비(계약)는 ±, 프리즘은 없음, 마지막 레벨(카드 데이터의 최대 레벨)은 MAX, 그 전은 I~VI. 최대 레벨을 모르면(0) 표기를 숨긴다.
    /// 설명 패널과 보관함 카드 셀이 같은 표기를 쓰도록 공개한다.
    /// </summary>
    public static string BuildLevelLabel(LocalizationManager _localizationManager, ECardKind _kind, bool _bRuby, int _level, int _maxLevel)
    {
        if (_bRuby || ECardKind.Ruby == _kind) return RubyLabel;
        if (ECardKind.Prism == _kind) return string.Empty;

        int level = Mathf.Max(1, _level);
        if (_maxLevel <= 0) return string.Empty;
        if (level >= _maxLevel) return null != _localizationManager ? _localizationManager.GetText(LocKeys.RoguelikeUI.roguelikeCardLevelMax) : string.Empty;

        return level < LevelLabels.Length ? LevelLabels[level] : string.Empty;
    }

}
