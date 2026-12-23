using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public enum AbilityCostTier
{
    All,
    K,
    M,
    B,
    T
}

public sealed class AbilityCostFilter : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    private const float TransitionDuration = 0.4f;
    private const float LabelPopDuration = 0.16f;
    private const float LabelHideDuration = 0.10f;
    private const float ActiveIconOffset = -9f;
    private const float IconPressOffset = 3f;
    private const float ShoulderPromptGap = 2f;

    private UI_TentAbilityComponent owner;
    private Button button;
    private RectTransform iconRect;
    private Image shoulderPrompt;
    private KeyIconDatabase keyIconDatabase;
    private const string ShoulderBindingPath = "<Gamepad>/rightShoulder";
    private Image tierLabel;
    private Sprite[] tierSprites;
    private RawImage iconOutline;
    private RawImage tierOutline;
    private Texture2D iconOutlineTexture;
    private Texture2D[] tierOutlineTextures;
    private bool pointerInside;
    private bool hovered;
    private bool shoulderHeld;
    private AbilityCostTier highestUnlockedTier;
    private Sequence transition;

    public AbilityCostTier Tier { get; private set; }
    public RectTransform HitArea => (RectTransform)transform;
    public bool CanPress => highestUnlockedTier >= AbilityCostTier.M &&
                            isActiveAndEnabled && button != null && button.IsInteractable();

    public void Initialize(RectTransform moneyPivot, Sprite icon, Sprite[] labels, KeyIconDatabase keyIcons, UI_TentAbilityComponent ability)
    {
        owner = ability;
        keyIconDatabase = keyIcons;
        tierSprites = labels;
        var anchor = new Vector2(1f - moneyPivot.anchorMin.x, moneyPivot.anchorMin.y);
        HitArea.pivot = new Vector2(1f, 0.5f);
        HitArea.anchorMin = HitArea.anchorMax = anchor;
        HitArea.anchoredPosition = new Vector2(-moneyPivot.anchoredPosition.x, moneyPivot.anchoredPosition.y);
        HitArea.sizeDelta = new Vector2(32f, 24f);

        Image hitImage = GetComponent<Image>();
        hitImage.color = Color.clear;
        hitImage.canvasRenderer.cullTransparentMesh = false;
        button = GetComponent<Button>();
        button.targetGraphic = hitImage;
        button.transition = Selectable.Transition.None;
        button.navigation = new Navigation { mode = Navigation.Mode.None };

        iconRect = CreateImage("Sorting Icon", icon).rectTransform;
        tierLabel = CreateImage("Price Tier", tierSprites[0]);
        tierLabel.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        iconOutline = CreateOutline(iconRect);
        iconOutlineTexture = BuildOutlineTexture(icon);
        SetOutlineTexture(iconOutline, iconOutlineTexture);
        tierOutline = CreateOutline(tierLabel.rectTransform);
        tierOutlineTextures = System.Array.ConvertAll(tierSprites, BuildOutlineTexture);
        // 패드 종류에 맞는 RB/R1 아이콘은 패드 모드로 바뀔 때 고른다. 처음 크기는 엑스박스 아이콘으로 잡는다.
        Sprite shoulderIcon = GetShoulderIcon(EGamepadIconSet.Xbox);
        if (shoulderIcon != null)
        {
            shoulderPrompt = CreateImage("RB Prompt", shoulderIcon, iconRect);
            RectTransform promptRect = shoulderPrompt.rectTransform;
            promptRect.anchorMin = promptRect.anchorMax = new Vector2(0f, 0.5f);
            promptRect.anchoredPosition = new Vector2(-ShoulderPromptGap, 0f);
            shoulderPrompt.enabled = false;
        }
        ResetFilter();
        gameObject.SetActive(false);
    }

    internal static AbilityCostTier GetPriceTier(long cost)
    {
        if (cost >= 1_000_000_000_000L)
            return AbilityCostTier.T;
        if (cost >= 1_000_000_000L)
            return AbilityCostTier.B;
        if (cost >= 1_000_000L)
            return AbilityCostTier.M;
        return AbilityCostTier.K;
    }

    internal void SetHighestUnlockedTier(AbilityCostTier tier)
    {
        if (highestUnlockedTier == tier)
            return;

        highestUnlockedTier = tier;
        if (Tier > highestUnlockedTier)
            ResetFilter();

        gameObject.SetActive(highestUnlockedTier >= AbilityCostTier.M);
    }

    public void ResetFilter()
    {
        transition?.Kill(false);
        transition = null;
        Tier = AbilityCostTier.All;
        iconRect.anchoredPosition = Vector2.zero;
        tierLabel.rectTransform.localScale = Vector3.zero;
        tierLabel.enabled = false;
        RefreshOutlines();
    }

    public void Press()
    {
        if (!CanPress || !owner.CanChangeCostFilter())
            return;

        Sound.PlayUI(SoundID.ResultUIHover);
        Tier = Tier >= highestUnlockedTier ? AbilityCostTier.All : Tier + 1;
        PlayTransition();
        owner.SetCostTier(Tier);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        pointerInside = true;
        RefreshHover();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        pointerInside = false;
        RefreshHover();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (owner == null || !owner.IsMouseKeyboardControlMode ||
            eventData.button != PointerEventData.InputButton.Left || AbilityNode.IsDraggedClick(eventData))
            return;

        Press();
    }

    internal void SetGamepadMode(bool enabled, EGamepadIconSet iconSet)
    {
        if (shoulderPrompt != null)
        {
            if (enabled)
                SetGamepadIconSet(iconSet);
            shoulderPrompt.enabled = enabled;
        }

        SetGamepadShoulderHeld(false);
        RefreshHover();
    }

    internal void SetGamepadIconSet(EGamepadIconSet iconSet)
    {
        Sprite icon = GetShoulderIcon(iconSet);
        if (shoulderPrompt == null || icon == null || shoulderPrompt.sprite == icon)
            return;

        shoulderPrompt.sprite = icon;
        shoulderPrompt.rectTransform.sizeDelta = icon.rect.size;
    }

    private Sprite GetShoulderIcon(EGamepadIconSet iconSet) =>
        keyIconDatabase != null ? keyIconDatabase.GetIcon(ShoulderBindingPath, iconSet) : null;

    internal void SetGamepadShoulderHeld(bool held)
    {
        if (shoulderHeld == held)
            return;

        shoulderHeld = held;
        RefreshOutlines();
    }

    private void Update()
    {
        if (pointerInside)
            RefreshHover();
    }

    private void RefreshHover()
    {
        // The pointer can already be over the button when the opening reveal enables input.
        bool nextHovered = pointerInside && CanPress && owner.IsMouseKeyboardControlMode && owner.CanChangeCostFilter();
        if (nextHovered == hovered)
            return;

        hovered = nextHovered;
        RefreshOutlines();
        if (hovered)
            Sound.PlayUI(SoundID.OptionClick);
    }

    private void RefreshOutlines()
    {
        bool outlined = hovered || shoulderHeld;
        iconOutline.enabled = outlined;
        tierOutline.enabled = outlined && tierLabel.enabled;
    }

    private void PlayTransition()
    {
        transition?.Kill(false);
        bool showTier = Tier != AbilityCostTier.All;
        RectTransform labelRect = tierLabel.rectTransform;
        if (showTier)
        {
            tierLabel.sprite = tierSprites[(int)Tier - 1];
            labelRect.sizeDelta = tierLabel.sprite.rect.size;
            labelRect.anchoredPosition = new Vector2(-labelRect.sizeDelta.x * 0.5f, 0f);
            labelRect.localScale = Vector3.zero;
            tierLabel.enabled = true;
            SetOutlineTexture(tierOutline, tierOutlineTextures[(int)Tier - 1]);
            RefreshOutlines();
        }

        float targetX = showTier ? ActiveIconOffset : 0f;
        transition = DOTween.Sequence().SetUpdate(true).SetTarget(this);
        if (showTier && Mathf.Abs(iconRect.anchoredPosition.x - targetX) < 0.5f)
        {
            transition.Append(iconRect.DOAnchorPosX(targetX - IconPressOffset, 0.10f).SetEase(Ease.OutCubic));
            transition.Append(iconRect.DOAnchorPosX(targetX, TransitionDuration - 0.10f).SetEase(Ease.OutBack, 1.15f));
        }
        else
        {
            transition.Append(iconRect.DOAnchorPosX(targetX, TransitionDuration).SetEase(Ease.OutBack, 1.7f));
        }

        Tween labelTween = showTier
            ? labelRect.DOScale(1f, LabelPopDuration).SetEase(Ease.OutBack, 1.6f)
            : labelRect.DOScale(0f, LabelHideDuration).SetEase(Ease.InQuad);
        transition.Insert(0f, labelTween);
        transition.OnComplete(() =>
        {
            tierLabel.enabled = showTier;
            RefreshOutlines();
            transition = null;
        });
    }

    private Image CreateImage(string imageName, Sprite sprite, RectTransform parent = null)
    {
        var go = new GameObject(imageName, typeof(RectTransform), typeof(Image));
        go.layer = gameObject.layer;
        var image = go.GetComponent<Image>();
        RectTransform rect = image.rectTransform;
        rect.SetParent(parent == null ? transform : parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = sprite.rect.size;
        image.sprite = sprite;
        image.raycastTarget = false;
        return image;
    }

    private RawImage CreateOutline(RectTransform parent)
    {
        var go = new GameObject("Hover Outline", typeof(RectTransform), typeof(RawImage));
        go.layer = gameObject.layer;
        var outline = go.GetComponent<RawImage>();
        outline.rectTransform.SetParent(parent, false);
        outline.rectTransform.anchorMin = outline.rectTransform.anchorMax = outline.rectTransform.pivot =
            new Vector2(0.5f, 0.5f);
        outline.rectTransform.anchoredPosition = Vector2.zero;
        outline.raycastTarget = false;
        return outline;
    }

    private static void SetOutlineTexture(RawImage outline, Texture2D texture)
    {
        outline.texture = texture;
        outline.rectTransform.sizeDelta = new Vector2(texture.width, texture.height);
    }

    private static Texture2D BuildOutlineTexture(Sprite sprite)
    {
        HUD_BuffPixelUtil.TryGetSpritePixels(sprite, out Color32[] pixels, out int width, out int height);
        int paddedWidth = width + 2;
        int paddedHeight = height + 2;
        var outline = new Color32[paddedWidth * paddedHeight];
        var white = new Color32(255, 255, 255, 255);

        // Pad by one pixel so the outline also follows artwork that touches the texture edge.
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            if (pixels[y * width + x].a == 0)
                continue;

            int center = (y + 1) * paddedWidth + x + 1;
            outline[center - 1] = white;
            outline[center + 1] = white;
            outline[center - paddedWidth] = white;
            outline[center + paddedWidth] = white;
        }

        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            if (pixels[y * width + x].a != 0)
                outline[(y + 1) * paddedWidth + x + 1] = default;
        }

        var texture = new Texture2D(paddedWidth, paddedHeight, TextureFormat.RGBA32, false)
        {
            name = sprite.name + " Hover Outline",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.DontSave
        };
        texture.SetPixels32(outline);
        texture.Apply(false, true);
        return texture;
    }

    private void OnDisable()
    {
        pointerInside = false;
        hovered = false;
        shoulderHeld = false;
        if (iconRect != null)
            ResetFilter();
    }

    private void OnDestroy()
    {
        if (tierOutlineTextures == null)
            return;

        ReleaseOutlineTexture(iconOutlineTexture);
        foreach (Texture2D texture in tierOutlineTextures)
            ReleaseOutlineTexture(texture);
    }

    private static void ReleaseOutlineTexture(Texture texture)
    {
        if (Application.isPlaying)
            Destroy(texture);
        else
            DestroyImmediate(texture);
    }
}
