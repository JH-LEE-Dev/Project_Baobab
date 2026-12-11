using DG.Tweening;
using PresentationLayer.UISystem;
using UnityEngine;
using UnityEngine.UI;

public sealed class AbilityPrestigeLevelDisplay : MonoBehaviour
{
    internal const float LevelLabelGap = 1f;
    internal const int DigitOutlineOverlap = 1;
    private const float SlideDistance = 5f;
    private static readonly Color32[] LevelColors =
    {
        new Color32(0x7E, 0xED, 0xBE, 0xFF),
        new Color32(0xED, 0xD8, 0x7E, 0xFF)
    };

    private RectTransform root;
    private Sprite[] digitSprites;
    private readonly int[] inkWidths = new int[10];
    private readonly int[] rightPadding = new int[10];
    private Image levelLabel;
    private Color levelTint = Color.white;
    private DigitPair displayedDigits;
    private DigitPair outgoingDigits;
    private int displayedLevel = -1;
    private int displayedDigitWidth;
    private int outgoingDigitWidth;
    private Tween slide;

    private struct DigitPair
    {
        public RectTransform Rect;
        public Image Tens;
        public Image Units;
    }

    public void Initialize(Sprite[] sprites, Sprite levelSprite)
    {
        root = (RectTransform)transform;
        root.sizeDelta = Vector2.zero;
        digitSprites = sprites;
        for (int digit = 0; digit < inkWidths.Length; digit++)
            CacheInkBounds(digit);

        outgoingDigits = CreateDigits("Outgoing Number");
        displayedDigits = CreateDigits("Current Number");
        outgoingDigits.Rect.gameObject.SetActive(false);

        levelLabel = CreateImage("Level Label", root);
        levelLabel.sprite = levelSprite;
        levelLabel.rectTransform.sizeDelta = levelSprite.rect.size;
        PlaceLabel(0f);
        UpdateColorCycle(Time.unscaledTime);
    }

    private void Update()
    {
        UpdateColorCycle(Time.unscaledTime);
    }

    private void UpdateColorCycle(float time)
    {
        if (levelLabel == null)
            return;

        Color tint = TMPInlineStyleAnimator.EvaluateColorCycle(LevelColors, time, TMPInlineStyleAnimator.DefaultColorCycleDuration);
        if (levelTint == tint)
            return;

        levelTint = tint;
        levelLabel.color = tint;
        TintDigits(displayedDigits, displayedDigits.Units.color.a);
        if (outgoingDigits.Rect.gameObject.activeSelf)
            TintDigits(outgoingDigits, outgoingDigits.Units.color.a);
    }

    public void SetPosition(Vector2 position)
    {
        root.anchoredPosition = new Vector2(Mathf.Round(position.x), Mathf.Round(position.y));
    }

    public void SetLevel(int level, bool animate)
    {
        level = Mathf.Clamp(level, 0, SkillManager.MaxPrestigeLevel);
        if (level == displayedLevel && animate)
            return;

        StopSlide();
        int previousLevel = displayedLevel;
        displayedLevel = level;
        displayedDigitWidth = SetNumber(displayedDigits, level + 1);
        PlaceLabel(displayedDigitWidth);

        if (!animate || previousLevel < 0)
            return;

        outgoingDigitWidth = SetNumber(outgoingDigits, previousLevel + 1);
        outgoingDigits.Rect.gameObject.SetActive(true);
        UpdateSlide(0f);
        slide = DOVirtual.Float(0f, 1f, 0.32f, UpdateSlide)
            .SetEase(Ease.OutBack, 1.12f)
            .SetUpdate(true)
            .OnComplete(StopSlide);
    }

    private DigitPair CreateDigits(string objectName)
    {
        var go = new GameObject(objectName, typeof(RectTransform));
        go.layer = gameObject.layer;
        var rect = (RectTransform)go.transform;
        rect.SetParent(root, false);
        rect.sizeDelta = Vector2.zero;
        return new DigitPair { Rect = rect, Tens = CreateImage("Tens Digit", rect), Units = CreateImage("Units Digit", rect) };
    }

    private Image CreateImage(string objectName, RectTransform parent)
    {
        var go = new GameObject(objectName, typeof(RectTransform), typeof(Image));
        go.layer = gameObject.layer;
        var image = go.GetComponent<Image>();
        RectTransform rect = image.rectTransform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(1f, 0.5f);
        image.raycastTarget = false;
        return image;
    }

    private void CacheInkBounds(int digit)
    {
        Sprite sprite = digitSprites[digit];
        GetHorizontalInk(sprite, out int left, out int width);
        inkWidths[digit] = width;
        rightPadding[digit] = Mathf.RoundToInt(sprite.rect.width) - left - width;
    }

    internal static void GetHorizontalInk(Sprite sprite, out int leftPadding, out int inkWidth)
    {
        leftPadding = 0;
        inkWidth = Mathf.RoundToInt(sprite.rect.width);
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

        if (right >= left)
        {
            leftPadding = left;
            inkWidth = right - left + 1;
        }
    }

    private int SetNumber(DigitPair pair, int number)
    {
        int units = number % 10;
        SetDigit(pair.Units, units, 0f);
        int width = inkWidths[units];
        pair.Tens.enabled = number >= 10;
        if (pair.Tens.enabled)
        {
            int tens = number / 10;
            SetDigit(pair.Tens, tens, DigitOutlineOverlap - width);
            width += inkWidths[tens] - DigitOutlineOverlap;
        }
        return width;
    }

    private void PlaceLabel(float digitWidth)
    {
        levelLabel.rectTransform.anchoredPosition = new Vector2(-digitWidth - LevelLabelGap, -1f);
    }

    private void SetDigit(Image image, int digit, float right)
    {
        image.sprite = digitSprites[digit];
        image.rectTransform.sizeDelta = image.sprite.rect.size;
        image.rectTransform.anchoredPosition = new Vector2(right + rightPadding[digit], 0f);
    }

    private void PlaceDigits(DigitPair pair, float offset, float alpha)
    {
        pair.Rect.anchoredPosition = new Vector2(Mathf.Round(offset), 0f);
        TintDigits(pair, alpha);
    }

    private void TintDigits(DigitPair pair, float alpha)
    {
        Color color = levelTint;
        color.a = alpha;
        pair.Units.color = pair.Tens.color = color;
    }

    private void UpdateSlide(float progress)
    {
        float fade = Mathf.Clamp01(progress);
        float outgoingOffset = Mathf.Round(-progress * SlideDistance);
        float displayedOffset = Mathf.Round(-(1f - progress) * 2f);
        PlaceDigits(outgoingDigits, outgoingOffset, 1f - fade);
        PlaceDigits(displayedDigits, displayedOffset, fade);
        float digitWidth = displayedDigitWidth - displayedOffset;
        if (fade < 1f)
            digitWidth = Mathf.Max(digitWidth, outgoingDigitWidth - outgoingOffset);
        PlaceLabel(digitWidth);
    }

    private void StopSlide()
    {
        if (slide != null && slide.IsActive())
            slide.Kill(false);
        slide = null;
        if (outgoingDigits.Rect != null)
            outgoingDigits.Rect.gameObject.SetActive(false);
        if (displayedDigits.Rect != null)
            PlaceDigits(displayedDigits, 0f, 1f);
        if (levelLabel != null)
            PlaceLabel(displayedDigitWidth);
    }

    public void CompletePresentation()
    {
        StopSlide();
    }

    private void OnDestroy()
    {
        slide?.Kill(false);
    }
}
