using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// 카드 선택 화면의 설명 패널. 기획서 v2.3 "카드 아래에 넓은 박스 하나. 커서가 올라간 카드의 이름(첫 줄) + 레벨 + 효과".
/// 카드뿐 아니라 건너뛰기·리롤 아이콘 버튼의 이름·설명도 여기서 보여 준다(SetInfo) - 버튼에는 글자가 없다.
///
/// 카드 패널은 수치를 보여 주지 않는다. 기본 설명 안의 색 마커 {+}...{/}(강화 구절) · {-}...{/}(약화 구절)를 리치텍스트 색으로 바꿔 그린다(ApplyColorMarkers).
///
/// [글자 색 - 본편 인크리멘탈 툴팁 규칙(UI_TentAbilityComponent)과 같다]
///   업그레이드 · 상승 · 가능  쨍한 초록 #54D86A   강화 구절 · 오르는 효과 줄 · 카드 선택 화면의 레벨(고르면 오르는 레벨)
///   부족 · 불가 · 실패        쨍하지 않은 붉은색 #B94A42   약화 구절 · 계약 디메리트 줄 · 사용 불가 문구(화면이 SetInfo에 색을 넣는다)
///   최대 · 가득 · 풀충전      하늘색 #58D7F2   MAX 레벨 표기(카드 선택 · 보유 카드 공통)
///   보유 카드 화면의 일반 레벨(I~VI)은 "현재 보유 레벨"이라 오르는 값이 아니므로 기본 글자색 그대로 둔다. 루비(±) · 프리즘(표기 없음)도 기본색.
///
/// [바탕 틴트] 카드 선택 화면은 본편 툴팁 바탕(NewAbilityToolTip, 흰 테두리)을 쓰고 SetFrameColor로 상태색을 입힌다(고를 수 있음 = 초록, 사용 불가 = 붉은색).
/// 마커는 번역과 상관없이 고정 토큰이라, 어느 언어(영어 폴백 포함)든 같은 규칙으로 변환된다.
/// 보유 카드 화면은 기본 설명만 보여 준다(효과 줄 없음).
/// 문구는 LocalizationManager로 읽는다(카드 이름·설명은 문자열 키, MAX는 LocKeys). 데이터가 아직 없어 비어 있으면 카드 키 문자열을 그대로 보여 준다.
///
/// [문구를 자르지 않는다] 이 패널은 카드의 뜻을 확인하는 곳이라 `...`로 줄이지 않는다. 글자가 길면 패널이 넓어지고, 그래도 모자라면 높이가 자란다.
///
/// [줄바꿈은 문구가 정한다] 번역문 안의 `\n`(수동 줄바꿈)을 그대로 따른다. 줄을 어디서 나눠야 자연스러운지는 그 언어를 아는 번역가가 정하는 것이 프로젝트 방침이다
/// (영문 용어집: 긴 설명은 문장 안에서 `\n`으로 직접 나눈다). 패널은 그 줄들 중 가장 긴 줄이 들어가는 폭으로 맞추고, 수동 줄바꿈이 없거나 한 줄이 최대 폭보다 길 때만
/// TMP가 공백에서 자동으로 줄바꿈한다(TMP Settings의 Modern Hangul Line Breaking Rules가 켜져 있어야 한글이 단어 단위로 끊긴다). 글자 영역은 패널 안쪽 폭을 그대로 쓴다.
///
/// [카드 선택 모드 - bCardSelectMode, 시안 v4] 카드 선택 화면만 켠다(보유 카드 확인 화면은 끈 채로 지금 동작 그대로).
///   효과 수치 줄을 붙이지 않는다(이름 + 레벨 한 줄 + 설명). 설명 문구 안의 수동 줄바꿈은 이어 붙이고(중국어 · 일본어는 붙여 쓰고 나머지는 공백)
///   고정 폭 안에서 다시 흐르게 하되, 같은 줄 수 안에서 가장 좁은 폭을 찾아 각 줄 길이를 고르게 한다(한 단어만 떨어지는 줄 방지). 줄 수는 3줄 이하를 목표로 한다(QA).
///   높이는 포커스한 카드 내용에 맞추고, 바뀔 때 heightTweenSeconds 동안 정수 픽셀로 늘거나 준다(unscaled). 윗변은 고정이다.
///
/// [화면 전체 폭 통일] 호버를 옮길 때 박스 크기가 달라지면 어지러우므로, 화면이 열릴 때 보일 수 있는 모든 내용을 재 보고(Measure*) 가장 넓은 폭을 SetFixedWidth로 고정한다.
/// </summary>
public class UI_RoguelikeCardDescPanel : MonoBehaviour
{
    // 레벨 표기 I~VI(액티브 7레벨은 VI까지, 마지막 레벨은 MAX). 공통 패시브는 I~IV, 마지막(5레벨)이 MAX.
    private static readonly string[] LevelLabels = { string.Empty, "I", "II", "III", "IV", "V", "VI" };
    private const string RubyLabel = "±";
    private const char LineBreak = (char)10;
    // 이 코드값 이상은 한중일 부수 · 가나 · 한자 · 전각 기호 영역(U+2E80~)으로 보고 공백 없이 잇는다.
    private const char CjkStartChar = (char)0x2E80;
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
    [SerializeField, Tooltip("카드 선택 화면 모드: 효과 수치 줄 없음 · 설명 다시 흐르기 · 높이 변화 연출. 보유 카드 확인 화면은 끈다.")]
    private bool bCardSelectMode;
    [SerializeField] private float heightTweenSeconds = 0.1f;
    [SerializeField, Tooltip("상태색을 입힐 바탕(SetFrameColor). 비어 있으면 이 오브젝트의 Image.")]
    private UnityEngine.UI.Image background;

    //상태 변수
    private LocalizationManager localizationManager;
    private float maxPanelWidth = DefaultMaxPanelWidth;
    private float fixedWidth;
    private readonly StringBuilder benefitBuilder = new StringBuilder(128);
    private readonly StringBuilder demeritBuilder = new StringBuilder(64);
    private readonly StringBuilder descriptionBuilder = new StringBuilder(256);
    private readonly StringBuilder markerBuilder = new StringBuilder(256);
    private float targetHeight;
    private float heightFrom;
    private float heightClock = 1f;
    private bool bHeightInitialized;
    private readonly StringBuilder levelBuilder = new StringBuilder(32);

    /// <summary>마지막으로 정한 패널 높이(높이 변화 연출 중에도 도착 높이). 측정에 쓴다.</summary>
    public float TargetHeight => true == bCardSelectMode ? targetHeight : ((RectTransform)transform).sizeDelta.y;

    /// <summary>높이 변화 연출 없이 지금 도착 높이로 바로 맞춘다(화면이 열릴 때).</summary>
    public void SnapHeight()
    {
        heightClock = 1f;
        RectTransform panel = (RectTransform)transform;
        panel.sizeDelta = new Vector2(panel.sizeDelta.x, targetHeight);
    }

    public void Initialize(LocalizationManager _localizationManager)
    {
        localizationManager = _localizationManager;
    }

    /// <summary>바탕(본편 툴팁 테두리)에 상태색을 입힌다. 알파는 바탕 원래 값을 지킨다(본편 AbilityToolTip.SetBackgroundColor와 같은 방식).</summary>
    public void SetFrameColor(Color _color)
    {
        if (null == background) background = GetComponent<UnityEngine.UI.Image>();
        if (null == background) return;

        _color.a = background.color.a;
        background.color = _color;
    }

    /// <summary>패널이 넓어질 수 있는 한계 폭. 화면이 좁으면 화면 폭 안으로 제한한다.</summary>
    public void SetMaxWidth(float _width)
    {
        maxPanelWidth = Mathf.Clamp(_width, MinPanelWidth, DefaultMaxPanelWidth);
    }

    /// <summary>패널이 넓어질 수 있는 한계 폭을 그대로 정한다(SetMaxWidth의 기본 상한 없이 - 카드 선택 화면 툴팁용). 최소 폭보다 좁아지지는 않는다.</summary>
    public void SetWidthLimit(float _width)
    {
        maxPanelWidth = Mathf.Max(MinPanelWidth, _width);
    }

    /// <summary>0보다 크면 내용과 관계없이 이 폭으로 그린다. 0이면 내용에 맞춘 폭.</summary>
    public void SetFixedWidth(float _width)
    {
        fixedWidth = _width;
    }

    // // 표시

    public void SetCard(in RoguelikeCardViewData _data)
    {
        ApplyCardTexts(in _data);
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

    // // 측정 (패널이 그 내용으로 그려진 채 남는다. 부른 쪽이 끝나고 Clear나 다시 그리기로 정리한다)

    public float MeasureOwnedHeight(in RoguelikeOwnedCardViewData _data)
    {
        SetOwnedCard(in _data);
        return TargetHeight;
    }

    public float MeasureCardHeight(in RoguelikeCardViewData _data)
    {
        SetCard(in _data);
        return TargetHeight;
    }

    public float MeasureInfoHeight(string _name, string _description)
    {
        SetInfo(_name, _description);
        return TargetHeight;
    }

    // // 내부

    private void ApplyCardTexts(in RoguelikeCardViewData _data)
    {
        // 카드 선택 화면의 레벨은 고르면 오르는 레벨이라 업그레이드 색(최대면 최대 색).
        string levelLabel = ColorLevelLabel(GetLevelLabel(in _data), _data.kind, _data.bRuby, _data.levelAfterPurchase, _data.maxLevel, bCardSelectMode);
        ApplyTexts(LocalizeCard(_data.nameKey), levelLabel, BuildDescription(in _data));
    }

    private void ApplyOwnedTexts(in RoguelikeOwnedCardViewData _data)
    {
        string levelLabel = BuildLevelLabel(localizationManager, _data.kind, _data.bRuby, _data.level, _data.maxLevel);
        levelLabel = ColorLevelLabel(levelLabel, _data.kind, _data.bRuby, _data.level, _data.maxLevel, false);
        ApplyTexts(LocalizeCard(_data.nameKey), levelLabel, BuildOwnedDescription(in _data));
    }

    /// <summary>레벨 표기에 색을 입힌다: 최대 레벨은 하늘색, _bUpgrade면 나머지 레벨(I~VI)은 초록. 루비 · 프리즘 · 빈 표기는 그대로.</summary>
    private string ColorLevelLabel(string _label, ECardKind _kind, bool _bRuby, int _level, int _maxLevel, bool _bUpgrade)
    {
        if (string.IsNullOrEmpty(_label) || _bRuby || ECardKind.Ruby == _kind || ECardKind.Prism == _kind) return _label;

        bool bMax = 0 < _maxLevel && Mathf.Max(1, _level) >= _maxLevel;
        if (false == bMax && false == _bUpgrade) return _label;

        levelBuilder.Clear();
        levelBuilder.Append(true == bMax ? MaxColorTag : BenefitColorTag).Append(_label).Append(ColorEndTag);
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
        string description = ApplyColorMarkers(rawDescription);
        if (true == bCardSelectMode)
        {
            description = JoinManualLines(description);
            RoguelikeCardEffectText.Build(in _data, localizationManager, benefitBuilder, demeritBuilder, " · ");
            return AppendEffectBuilders(description);
        }

        RoguelikeCardEffectText.Build(in _data, localizationManager, benefitBuilder, demeritBuilder, "\n");
        return AppendEffectBuilders(description);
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

    /// <summary>수동 줄바꿈을 이어 붙인다. 중국어 · 일본어는 붙여 쓰고, 나머지 언어는 공백으로 잇는다.</summary>
    private string JoinManualLines(string _text)
    {
        if (string.IsNullOrEmpty(_text) || 0 > _text.IndexOf(LineBreak)) return _text;

        bool bNoSpace = false;
        if (null != localizationManager)
        {
            Language lang = localizationManager.CurrentLanguage;
            bNoSpace = Language.JA == lang || Language.ZH_HANS == lang || Language.ZH_HANT == lang;
        }

        descriptionBuilder.Clear();
        int start = 0;
        while (start <= _text.Length)
        {
            int end = _text.IndexOf(LineBreak, start);
            if (0 > end) end = _text.Length;
            string part = _text.Substring(start, end - start).Trim();
            if (0 < part.Length)
            {
                // 중국어 · 일본어라도 이음매 양쪽이 모두 라틴 문자면(번역이 없어 영어 원문으로 대체된 경우 등) 공백으로 잇는다.
                if (0 < descriptionBuilder.Length)
                {
                    bool bCjkJoint = CjkStartChar <= descriptionBuilder[descriptionBuilder.Length - 1] || CjkStartChar <= part[0];
                    if (false == bNoSpace || false == bCjkJoint) descriptionBuilder.Append(' ');
                }
                descriptionBuilder.Append(part);
            }
            start = end + 1;
        }
        return descriptionBuilder.ToString();
    }

    /// <summary>_maxWidth에서의 줄 수를 유지하는 가장 좁은 폭(각 줄 길이를 고르게). 한 줄이면 그대로.</summary>
    private float BalancedWidth(float _maxWidth)
    {
        if (string.IsNullOrEmpty(descriptionText.text)) return _maxWidth;

        float fullHeight = MeasureHeight(descriptionText, _maxWidth);
        float lineHeight = Mathf.Max(1f, Mathf.Ceil(descriptionText.GetPreferredValues("A", Unbounded, Unbounded).y));
        if (fullHeight <= lineHeight * 1.5f) return _maxWidth;

        float low = Mathf.Floor(_maxWidth * 0.5f);
        float high = _maxWidth;
        for (int i = 0; 8 > i; i++)
        {
            float mid = Mathf.Floor((low + high) * 0.5f);
            if (MeasureHeight(descriptionText, mid) <= fullHeight) high = mid;
            else low = mid + 1f;
        }
        return Mathf.Ceil(high);
    }

    private void ApplyTexts(string _name, string _level, string _description)
    {
        gameObject.SetActive(true);

        nameText.text = _name;
        levelText.text = _level;
        descriptionText.text = _description;
    }

    /// <summary>
    /// 이 내용이 줄바꿈 없이(수동 줄바꿈만으로) 들어가는 가장 좁은 패널 폭. 한계 폭을 넘으면 한계 폭.
    /// 이름 줄은 이름 + 레벨 표기가 한 줄에 놓이고, 설명은 가장 긴 줄이 들어가야 한다.
    /// </summary>
    private float RequiredWidth()
    {
        float levelWidth = LevelWidth();
        float nameWidth = string.IsNullOrEmpty(nameText.text) ? 0f : Mathf.Ceil(nameText.GetPreferredValues(nameText.text, Unbounded, Unbounded).x);
        float descWidth = string.IsNullOrEmpty(descriptionText.text) ? 0f : Mathf.Ceil(descriptionText.GetPreferredValues(descriptionText.text, Unbounded, Unbounded).x);

        float inner = Mathf.Max(descWidth, nameWidth + (0f < levelWidth ? levelWidth + LevelGap : 0f));
        return Mathf.Clamp(inner + PadX * 2f, MinPanelWidth, maxPanelWidth);
    }

    private float PadX => true == bCardSelectMode ? SelectPaddingX : PaddingX;
    private float PadY => true == bCardSelectMode ? SelectPaddingY : PaddingY;

    private float LevelWidth()
    {
        return string.IsNullOrEmpty(levelText.text) ? 0f : Mathf.Ceil(levelText.GetPreferredValues(levelText.text, Unbounded, Unbounded).x);
    }

    /// <summary>글자 영역과 패널 높이를 다시 정한다(왼쪽 위 기준 정수 픽셀).</summary>
    private void Show()
    {
        RectTransform panel = (RectTransform)transform;
        float panelWidth = 0f < fixedWidth ? fixedWidth : RequiredWidth();
        float innerWidth = panelWidth - PadX * 2f;

        float levelWidth = LevelWidth();
        float nameBoxWidth = Mathf.Max(0f, innerWidth - (0f < levelWidth ? levelWidth + LevelGap : 0f));
        float descBoxWidth = innerWidth;
        if (true == bCardSelectMode) descBoxWidth = BalancedWidth(innerWidth);

        float nameHeight = Mathf.Max(MinLineHeight, MeasureHeight(nameText, nameBoxWidth));
        float descHeight = string.IsNullOrEmpty(descriptionText.text) ? 0f : Mathf.Max(MinLineHeight, MeasureHeight(descriptionText, descBoxWidth));

        SetTopLeft(nameText.rectTransform, PadX, PadY, nameBoxWidth, nameHeight);
        SetTopLeft(levelText.rectTransform, panelWidth - PadX - levelWidth, PadY, levelWidth, nameHeight);
        bool bDivider = null != divider;
        float dividerSpace = DividerMargin * 2f + dividerThickness;
        float descTop = PadY + nameHeight + (true == bDivider ? dividerSpace : RowGap);
        SetTopLeft(descriptionText.rectTransform, PadX, descTop, descBoxWidth, descHeight);
        if (true == bDivider) SetTopLeft(divider, PadX, PadY + nameHeight + DividerMargin, innerWidth, dividerThickness);

        float panelHeight = Mathf.Max(MinPanelHeight, descTop + descHeight + PadY);
        if (false == bCardSelectMode)
        {
            panel.sizeDelta = new Vector2(panelWidth, panelHeight);
            return;
        }

        // 카드 선택 모드: 폭은 바로, 높이는 도착 높이를 정하고 Update가 정수 픽셀로 따라간다.
        panelHeight = Mathf.Ceil(panelHeight);
        if (false == bHeightInitialized)
        {
            bHeightInitialized = true;
            targetHeight = panelHeight;
            heightClock = 1f;
            panel.sizeDelta = new Vector2(panelWidth, panelHeight);
            return;
        }

        panel.sizeDelta = new Vector2(panelWidth, panel.sizeDelta.y);
        if (targetHeight == panelHeight) return;

        heightFrom = panel.sizeDelta.y;
        targetHeight = panelHeight;
        heightClock = 0f;
    }

    private void UpdateHeight()
    {
        if (false == bCardSelectMode || 1f <= heightClock) return;

        heightClock = Mathf.Min(1f, heightClock + Time.unscaledDeltaTime / Mathf.Max(0.01f, heightTweenSeconds));
        float t = 1f - (1f - heightClock) * (1f - heightClock) * (1f - heightClock);
        RectTransform panel = (RectTransform)transform;
        panel.sizeDelta = new Vector2(panel.sizeDelta.x, Mathf.Round(Mathf.Lerp(heightFrom, targetHeight, t)));
    }

    private static float MeasureHeight(TMP_Text _text, float _width)
    {
        return Mathf.Ceil(_text.GetPreferredValues(_text.text, _width, Unbounded).y);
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

    private void Update()
    {
        UpdateHeight();
    }
}
