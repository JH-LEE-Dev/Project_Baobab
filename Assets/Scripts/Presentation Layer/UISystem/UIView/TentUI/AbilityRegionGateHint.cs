using Coffee.UIEffects;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class AbilityRegionGateHint : MonoBehaviour
{
    internal const string DefaultPendingText = "해금 조건";
    private const float TextGap = 3f;
    private const float IconGap = 2f;
    private const float BackgroundPaddingX = 4f;
    private const float FadeDuration = 0.3f;
    private static readonly Color PendingColor = new Color32(0xFF, 0xA2, 0xA5, 0xFF);

    private RectTransform root;
    private CanvasGroup canvasGroup;
    private Tween fade;
    private bool visible;
    private Image background;
    private Image lockImage;
    private Image levelLabel;
    private Image tens;
    private Image units;
    private TextMeshProUGUI message;
    private Sprite[] digits;
    private int shownLevel = -1;
    private string conditionText = DefaultPendingText;

    public void Initialize(TMP_FontAsset font, Sprite lockSprite, Sprite levelSprite, Sprite[] digitSprites)
    {
        root = (RectTransform)transform;
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
        root.anchoredPosition = new Vector2(0f, -17f);
        root.sizeDelta = Vector2.zero;
        canvasGroup = gameObject.AddComponent<CanvasGroup>();
        canvasGroup.alpha = 0f;
        canvasGroup.blocksRaycasts = false;
        canvasGroup.interactable = false;
        digits = digitSprites;
        background = CreateImage("Backdrop", null);
        background.color = new Color(0f, 0f, 0f, 0.7f);
        lockImage = CreateImage("Lock", lockSprite);
        levelLabel = CreateImage("Level Label", levelSprite);
        tens = CreateImage("Tens Digit", digits[0]);
        units = CreateImage("Units Digit", digits[0]);

        var textObject = new GameObject("Condition Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.layer = gameObject.layer;
        message = textObject.GetComponent<TextMeshProUGUI>();
        message.rectTransform.SetParent(root, false);
        message.font = font;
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
        if (conditionText == text)
            return;

        conditionText = text;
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
        tens.enabled = shownLevel >= 10;
        tens.sprite = digits[shownLevel / 10];
        units.sprite = digits[shownLevel % 10];
        levelLabel.color = tens.color = units.color = message.color = PendingColor;
        message.text = conditionText;
        FontLocalizer.Apply(message);
        // The bitmap atlas needs a 1:1 scale at the 360p reference resolution.
        message.fontSize = message.font.faceInfo.pointSize / Mathf.Max(0.01f, message.font.faceInfo.scale);
        float textWidth = Mathf.Ceil(message.GetPreferredValues(message.text).x);
        float rowHeight = Mathf.Max(16f, 2f * Mathf.Ceil((message.fontSize + 4f) * 0.5f));
        message.rectTransform.sizeDelta = new Vector2(textWidth, rowHeight);

        float lockWidth = SetSpriteSize(lockImage) + IconGap;
        float labelWidth = SetSpriteSize(levelLabel) + AbilityPrestigeLevelDisplay.LevelLabelGap;
        int tensPadding = 0;
        int tensWidth = 0;
        AbilityPrestigeLevelDisplay.GetHorizontalInk(units.sprite, out int unitsPadding, out int unitsWidth);
        SetSpriteSize(units);
        if (tens.enabled)
        {
            AbilityPrestigeLevelDisplay.GetHorizontalInk(tens.sprite, out tensPadding, out tensWidth);
            tensWidth -= AbilityPrestigeLevelDisplay.DigitOutlineOverlap;
            SetSpriteSize(tens);
        }

        float digitsX = lockWidth + labelWidth;
        float textX = digitsX + tensWidth + unitsWidth + TextGap;
        float width = textX + textWidth;
        float x = Mathf.Round(-width * 0.5f);
        lockImage.rectTransform.anchoredPosition = new Vector2(x, -1f);
        levelLabel.rectTransform.anchoredPosition = new Vector2(x + lockWidth, -2f);
        tens.rectTransform.anchoredPosition = new Vector2(x + digitsX - tensPadding, -1f);
        units.rectTransform.anchoredPosition = new Vector2(x + digitsX + tensWidth - unitsPadding, -1f);
        message.rectTransform.anchoredPosition = new Vector2(x + textX, 0f);
        background.rectTransform.anchoredPosition = new Vector2(x - BackgroundPaddingX, 0f);
        background.rectTransform.sizeDelta = new Vector2(width + 2f * BackgroundPaddingX, rowHeight);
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

    private static float SetSpriteSize(Image image)
    {
        image.rectTransform.sizeDelta = image.sprite.rect.size;
        return image.rectTransform.sizeDelta.x;
    }

    private Image CreateImage(string objectName, Sprite sprite)
    {
        var go = new GameObject(objectName, typeof(RectTransform), typeof(Image));
        go.layer = gameObject.layer;
        var image = go.GetComponent<Image>();
        image.rectTransform.SetParent(root, false);
        image.rectTransform.pivot = new Vector2(0f, 0.5f);
        image.sprite = sprite;
        image.raycastTarget = false;
        return image;
    }
}
