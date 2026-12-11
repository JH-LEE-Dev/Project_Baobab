using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 대지역 경험치 바의 "현재/최대" 숫자. SmallCurrencyNum 시트(8px 높이, 흰 획 + 검은 외곽선)의 숫자와 '/'를
/// RawImage 하나에 합성한다. 과열 HUD 미니 폰트(HUD_HeatNumber)와 같은 규칙으로, 글자마다 칠해진 열만 잘라 쓰고
/// 이웃 글자와는 검은 외곽선 1px만 겹친다(흰 획은 절대 겹치지 않음).
/// 이 컴포넌트가 붙은 RectTransform이 가로 중앙 기준점이고 글자 밑변이 놓이는 높이다. 글자 이미지(image)는 그 자식이다.
/// </summary>
public class AbilityRegionNumber : MonoBehaviour
{
    public const int GlyphSlash = 10;
    public const int GlyphCount = 11;

    private const int TexWidth = 64;
    private const int Height = 8;
    private const int MaxChars = 16;

    [SerializeField] private RawImage image;
    [SerializeField, Tooltip("이 기준점에서 글자 밑변까지의 높이(픽셀). 기준점을 바 가운데에 두면 줄였다 늘이는 연출이 글자 가운데를 축으로 돈다.")]
    private int baselineY = -4;
    [SerializeField, Tooltip("인덱스 0~9가 숫자 0~9, 10이 '/'. (시트 순서는 _0~_8이 1~9, _9가 0, _12가 '/')")]
    private Sprite[] glyphSprites = new Sprite[GlyphCount];

    private readonly Color32[][] glyphPixels = new Color32[GlyphCount][];
    private readonly int[] glyphWidth = new int[GlyphCount];
    private readonly int[] charBuffer = new int[MaxChars];
    private Texture2D texture;
    private Color32[] buffer;
    private bool bReady;
    private int contentWidth;
    private int shownCurrent = int.MinValue;
    private int shownMax = int.MinValue;
    private Image icon;
    private int iconInkWidth;
    private int iconInkStart;

    public RawImage Image => image;

    public void SetIcon(Sprite sprite)
    {
        if (sprite == null)
        {
            if (icon != null)
                icon.enabled = false;
            iconInkWidth = 0;
        }
        else
        {
            if (icon == null)
            {
                var go = new GameObject("Area Icon", typeof(RectTransform), typeof(Image));
                go.layer = gameObject.layer;
                icon = go.GetComponent<Image>();
                icon.rectTransform.SetParent(transform, false);
                icon.raycastTarget = false;
            }

            icon.enabled = true;
            icon.sprite = sprite;
            icon.rectTransform.sizeDelta = sprite.rect.size;
            iconInkStart = 0;
            iconInkWidth = Mathf.RoundToInt(sprite.rect.width);
            if (HUD_BuffPixelUtil.TryGetSpritePixels(sprite, out var pixels, out int width, out int height))
            {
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
                    iconInkStart = left;
                    iconInkWidth = right - left + 1;
                }
            }
        }

        if (contentWidth > 0)
            ApplyRect();
    }

    public void SetFraction(int _current, int _max)
    {
        int _c = Mathf.Clamp(_current, 0, 9999);
        int _m = Mathf.Clamp(_max, 0, 9999);
        if (_c == shownCurrent && _m == shownMax && bReady)
            return;

        if (false == EnsureReady())
            return;

        shownCurrent = _c;
        shownMax = _m;

        int _count = AppendDigits(_c, 0);
        charBuffer[_count++] = GlyphSlash;
        _count = AppendDigits(_m, _count);
        Rebuild(_count);
    }

    /// <summary>글자 색 곱(흰 획만 물들고 검은 외곽선은 그대로).</summary>
    public void SetColor(Color _color)
    {
        if (null != image && image.color != _color)
            image.color = _color;
    }

    public void SetGlyphSprites(Sprite[] _sprites)
    {
        glyphSprites = _sprites;
        bReady = false;
        shownCurrent = int.MinValue;
    }

    private int AppendDigits(int _value, int _start)
    {
        int _count = _start;
        int _divisor = 1;
        while (_value / _divisor >= 10)
            _divisor *= 10;

        while (_divisor > 0 && _count < MaxChars)
        {
            charBuffer[_count++] = (_value / _divisor) % 10;
            _divisor /= 10;
        }

        return _count;
    }

    private bool EnsureReady()
    {
        if (bReady)
            return true;

        if (null == image || null == glyphSprites || glyphSprites.Length < GlyphCount)
            return false;

        for (int g = 0; g < GlyphCount; g++)
        {
            if (false == ExtractGlyph(g))
                return false;
        }

        if (null == texture)
        {
            texture = new Texture2D(TexWidth, Height, TextureFormat.RGBA32, false);
            texture.name = "AbilityRegionNumber";
            texture.hideFlags = HideFlags.DontSave;
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            buffer = new Color32[TexWidth * Height];
        }

        image.texture = texture;
        image.raycastTarget = false;
        bReady = true;
        return true;
    }

    // 8x8 칸에서 칠해진 열만 잘라 둔다(아래에서 위 순서의 픽셀).
    private bool ExtractGlyph(int _index)
    {
        if (false == HUD_BuffPixelUtil.TryGetSpritePixels(glyphSprites[_index], out Color32[] _pixels, out int _w, out int _h))
            return false;

        int _first = _w;
        int _last = -1;
        for (int x = 0; x < _w; x++)
        {
            for (int y = 0; y < _h; y++)
            {
                if (0 < _pixels[y * _w + x].a)
                {
                    if (x < _first)
                        _first = x;

                    _last = x;
                    break;
                }
            }
        }

        if (_last < _first)
            return false;

        int _gw = _last - _first + 1;
        Color32[] _glyph = new Color32[_gw * Height];
        for (int y = 0; y < Height && y < _h; y++)
        {
            for (int x = 0; x < _gw; x++)
                _glyph[y * _gw + x] = _pixels[y * _w + _first + x];
        }

        glyphPixels[_index] = _glyph;
        glyphWidth[_index] = _gw;
        return true;
    }

    private void Rebuild(int _count)
    {
        System.Array.Clear(buffer, 0, buffer.Length);

        int _x = 0;
        for (int i = 0; i < _count; i++)
        {
            int _g = charBuffer[i];
            Blit(glyphPixels[_g], glyphWidth[_g], _x);
            _x += glyphWidth[_g] - 1;
        }

        contentWidth = Mathf.Clamp(_x + 1, 1, TexWidth);
        texture.SetPixelData(buffer, 0);
        texture.Apply(false);
        ApplyRect();
    }

    // 이미 흰 획이 있는 칸은 건드리지 않는다(검은 외곽선만 겹침 허용).
    private void Blit(Color32[] _glyph, int _gw, int _ox)
    {
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < _gw; x++)
            {
                int _dx = _ox + x;
                if (TexWidth <= _dx)
                    continue;

                Color32 _p = _glyph[y * _gw + x];
                if (0 == _p.a)
                    continue;

                Color32 _cur = buffer[y * TexWidth + _dx];
                if (0 < _cur.a && 255 == _cur.r)
                    continue;

                buffer[y * TexWidth + _dx] = _p;
            }
        }
    }

    // 폭이 홀수여도 반 칸 어긋나지 않게 pivot을 왼쪽 아래에 두고 정수 칸만큼 민다.
    private void ApplyRect()
    {
        image.enabled = true;
        image.uvRect = new Rect(0f, 0f, contentWidth / (float)TexWidth, 1f);

        RectTransform _rect = image.rectTransform;
        _rect.anchorMin = new Vector2(0.5f, 0.5f);
        _rect.anchorMax = new Vector2(0.5f, 0.5f);
        _rect.pivot = new Vector2(0f, 0f);
        _rect.sizeDelta = new Vector2(contentWidth, Height);
        int iconAdvance = iconInkWidth > 0 ? iconInkWidth + 2 : 0;
        int left = -(contentWidth + iconAdvance) / 2;
        _rect.anchoredPosition = new Vector2(left + iconAdvance, baselineY);
        if (icon != null && icon.enabled)
        {
            icon.rectTransform.pivot = new Vector2(0f, 0.5f);
            icon.rectTransform.anchoredPosition = new Vector2(left - iconInkStart, baselineY + Height * 0.5f);
        }
    }

    private void OnDestroy()
    {
        if (null == texture)
            return;

        if (Application.isPlaying)
            Destroy(texture);
        else
            DestroyImmediate(texture);
    }
}
