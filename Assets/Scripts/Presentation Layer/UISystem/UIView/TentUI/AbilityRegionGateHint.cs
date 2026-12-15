using Coffee.UIEffects;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class AbilityRegionGateHint : MonoBehaviour
{
    internal const string DefaultPendingText = "레벨 {0} 해금 조건";
    private const float IconGap = 2f;
    private const float BackgroundPaddingX = 4f;
    private const float FadeDuration = 0.3f;
    private static readonly Color PendingColor = new Color32(0xFF, 0xA2, 0xA5, 0xFF);

    private RectTransform root;
    private CanvasGroup canvasGroup;
    private Tween fade;
    private bool visible;
    private Image background;
    private RectTransform lockRect;
    private TextMeshProUGUI message;
    private int shownLevel = -1;
    private string conditionFormat = DefaultPendingText;

    public void Initialize(TMP_FontAsset font, Sprite lockSprite)
    {
        root = (RectTransform)transform;
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
        root.anchoredPosition = new Vector2(0f, -17f);
        root.sizeDelta = Vector2.zero;
        canvasGroup = gameObject.AddComponent<CanvasGroup>();
        canvasGroup.alpha = 0f;
        canvasGroup.blocksRaycasts = false;
        canvasGroup.interactable = false;
        var backdrop = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
        backdrop.layer = gameObject.layer;
        background = backdrop.GetComponent<Image>();
        background.rectTransform.SetParent(root, false);
        background.color = new Color(0f, 0f, 0f, 0.7f);
        background.raycastTarget = false;

        var lockObject = new GameObject("Lock", typeof(RectTransform), typeof(Image));
        lockObject.layer = gameObject.layer;
        var lockImage = lockObject.GetComponent<Image>();
        lockImage.sprite = lockSprite;
        lockImage.raycastTarget = false;
        lockRect = lockImage.rectTransform;
        lockRect.SetParent(root, false);
        lockRect.pivot = new Vector2(0f, 0.5f);
        lockRect.sizeDelta = lockSprite.rect.size;

        var textObject = new GameObject("Condition Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.layer = gameObject.layer;
        message = textObject.GetComponent<TextMeshProUGUI>();
        message.rectTransform.SetParent(root, false);
        message.font = font;
        message.color = PendingColor;
        message.alignment = TextAlignmentOptions.MidlineLeft;
        message.textWrappingMode = TextWrappingModes.NoWrap;
        message.raycastTarget = false;
        message.rectTransform.pivot = new Vector2(0f, 0.5f);
        message.OnPreRenderText += SnapTextGlyphs;

        var outline = textObject.AddComponent<UIEffect>();
        outline.shadowMode = ShadowMode.Outline8;
        outline.shadowDistance = new Vector2(1f, -1f);
        outline.shadowIteration = 1;
        outline.shadowFade = 1f;
        outline.shadowBlurIntensity = 1f;
        outline.shadowColorFilter = ColorFilter.Replace;
        outline.shadowColor = Color.black;
        outline.allowToModifyMeshShape = true;
    }

    public void SetText(string text)
    {
        conditionFormat = string.IsNullOrEmpty(text) ? DefaultPendingText : text;
        if (shownLevel >= 0)
            Draw();
    }

    public void SetLevel(int level)
    {
        if (shownLevel == level)
            return;

        shownLevel = level;
        Draw();
    }

    public void SetVisible(bool show)
    {
        if (visible == show)
            return;

        visible = show;
        fade?.Kill();
        float alpha = show ? 1f : 0f;
        if (!isActiveAndEnabled)
        {
            canvasGroup.alpha = alpha;
            return;
        }

        fade = canvasGroup.DOFade(alpha, FadeDuration).SetEase(Ease.Linear).SetUpdate(true)
            .OnKill(() => fade = null);
    }

    private void Draw()
    {
        message.text = string.Format(conditionFormat, shownLevel);
        FontLocalizer.Apply(message);
        // The bitmap atlas needs a 1:1 scale at the 360p reference resolution.
        message.fontSize = message.font.faceInfo.pointSize / Mathf.Max(0.01f, message.font.faceInfo.scale);
        float textWidth = Mathf.Ceil(message.GetPreferredValues(message.text).x);
        float contentHeight = Mathf.Max(lockRect.sizeDelta.y + 2f, message.fontSize + 4f);
        float rowHeight = Mathf.Max(16f, 2f * Mathf.Ceil(contentHeight * 0.5f));
        float iconWidth = lockRect.sizeDelta.x + IconGap;
        float rowWidth = iconWidth + textWidth;
        float rowX = Mathf.Round(-rowWidth * 0.5f);
        lockRect.anchoredPosition = new Vector2(rowX, -1f);
        message.rectTransform.sizeDelta = new Vector2(textWidth, rowHeight);
        message.rectTransform.anchoredPosition = new Vector2(rowX + iconWidth, 0f);
        background.rectTransform.anchoredPosition = new Vector2(rowX + rowWidth * 0.5f, 0f);
        background.rectTransform.sizeDelta = new Vector2(rowWidth + 2f * BackgroundPaddingX, rowHeight);
    }

    private void SnapTextGlyphs(TMP_TextInfo info)
    {
        if (info.lineCount == 0)
            return;

        // This is a single line. Snap its baseline once to preserve the vertical spacing
        // between glyphs whose quads have different bottom edges.
        float baseline = info.lineInfo[0].baseline;
        float verticalOffset = Mathf.Round(baseline) - baseline;
        for (int i = 0; i < info.characterCount; i++)
        {
            TMP_CharacterInfo glyph = info.characterInfo[i];
            if (!glyph.isVisible)
                continue;

            Vector3[] vertices = info.meshInfo[glyph.materialReferenceIndex].vertices;
            int start = glyph.vertexIndex;
            Vector3 corner = vertices[start];
            Vector3 delta = new Vector3(Mathf.Round(corner.x) - corner.x, verticalOffset, 0f);
            for (int j = 0; j < 4; j++)
                vertices[start + j] += delta;
        }
    }

    private void OnDestroy()
    {
        if (message != null)
            message.OnPreRenderText -= SnapTextGlyphs;
    }

    private void OnDisable()
    {
        fade?.Kill();
        if (canvasGroup != null)
            canvasGroup.alpha = visible ? 1f : 0f;
    }
}
