using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

/// <summary>
/// 텐트 UI 대지역 경험치 바(프레스티지 경험치 바 아래로 내려오는 AdditionalBar)의 화면 표시.
/// 채움 양·숫자·대지역별 채움 셰이더·가득 참 색만 다룬다. 등장(내려오기)과 레벨업 연출 순서는 AbilityHUD가 정한다.
/// </summary>
public class AbilityRegionBar : MonoBehaviour
{
    private const float FillStepInterval = 1f / 30f;
    private const int FillStepsPerSecond = 30;
    // 셰이더(UI_AbilityRegionFill)의 FILL_LOOP_SECONDS와 같은 값. 모든 채움 움직임이 이 주기에 맞물려 되감아도 끊기지 않는다.
    private const int FillLoopSeconds = 28900;
    private const int FillLoopSteps = FillLoopSeconds * FillStepsPerSecond;
    private const int FirstRegion = 2;
    private const float FullPulsePeriod = 2f;

    private static readonly int SpriteUvRectId = Shader.PropertyToID("_SpriteUVRect");
    private static readonly int SpritePixelSizeId = Shader.PropertyToID("_SpritePixelSize");
    private static readonly int ThemeId = Shader.PropertyToID("_Theme");
    private static readonly int FillTimeId = Shader.PropertyToID("_FillTime");
    private static readonly int FullPulseId = Shader.PropertyToID("_FullPulse");

    [SerializeField] private Image fillImage;
    [SerializeField] private AbilityRegionNumber number;
    [SerializeField] private RectTransform numberRoot;
    [SerializeField] private Material fillMaterialTemplate;
    [SerializeField] private Sprite[] regionIcons;
    [SerializeField, Tooltip("대지역 경험치가 가득 찼을 때의 숫자 색(게임 공통 '가득 참' 색)")]
    private Color fullColor = new Color32(0x58, 0xD7, 0xF2, 0xFF);

    private Material fillMaterial;
#if UNITY_EDITOR
    // 편집 모드에서는 런타임 텍스처·재질을 만들지 않는다(프리팹에 저장되지 않는 참조가 섞이지 않게).
    // 임시 씬 렌더 확인 때만 켠다.
    public static bool EditorPreviewInEditMode;
    private static bool bAllowEditModePreview => EditorPreviewInEditMode;
#else
    private const bool bAllowEditModePreview = false;
#endif
    public static bool IsEditorPreviewEnabled => bAllowEditModePreview;
    private int region;
    private int experience;
    private int experienceLimit = 1;
    private bool bFullColorShown;
    private float fullPulseTime;
    // 시간은 1/30초 칸 수(정수)로 세어 오래 켜 두어도 누적 오차 없이 되감는다.
    private int fillStep;
    private float fillStepTimer;
    // Fill 스프라이트에서 실제로 칠해진 열 범위(스프라이트 폭 128 중 가운데만 칠해져 있다).
    private bool bFillColumnsCached;
    private int fillColumnStart;
    private int fillColumnWidth;
    private int fillSpriteWidth = 1;

    public RectTransform NumberRoot => numberRoot;
    public Image FillImage => fillImage;
    public int Region => region;
    public Color FullColor => fullColor;
    public bool IsFull => experience >= experienceLimit;

    public void SetValues(int _region, int _experience, int _experienceLimit)
    {
        bool wasFull = IsFull;
        bool regionChanged = region != _region;
        experienceLimit = Mathf.Max(1, _experienceLimit);
        experience = Mathf.Clamp(_experience, 0, experienceLimit);
        if (regionChanged)
        {
            region = _region;
            ApplyTheme();
            int index = region - FirstRegion;
            if (number != null)
                number.SetIcon(regionIcons != null && index >= 0 && index < regionIcons.Length ? regionIcons[index] : null);
        }

        Refresh();
        if (regionChanged || wasFull != IsFull)
            ResetFullPulse();
    }

    public void Refresh()
    {
        if (false == Application.isPlaying && false == bAllowEditModePreview)
            return;

        EnsureMaterial();

        if (null != fillImage)
        {
            fillImage.type = Image.Type.Filled;
            fillImage.fillMethod = Image.FillMethod.Horizontal;
            fillImage.fillOrigin = 0;
            fillImage.fillAmount = GetPixelFillAmount();
        }

        if (null != number)
            number.SetFraction(experience, experienceLimit);

        bFullColorShown = IsFull;
    }

    // 채움 비율을 칠해진 열 범위 안의 정수 픽셀로 옮긴다. 조금이라도 찼으면 1칸 이상, 가득 차기 전에는 마지막 칸을 비운다.
    private float GetPixelFillAmount()
    {
        return GetPixelFillAmount(experience, experienceLimit);
    }

    private float GetPixelFillAmount(int _experience, int _limit)
    {
        CacheFillColumns();
        if (0 >= _experience || fillColumnWidth <= 0)
            return 0f;

        int _pixels = _limit <= _experience
            ? fillColumnWidth
            : Mathf.Clamp(Mathf.FloorToInt((float)_experience / _limit * fillColumnWidth), 1, fillColumnWidth - 1);

        return Mathf.Clamp01((fillColumnStart + _pixels) / (float)fillSpriteWidth);
    }

    /// <summary>
    /// 지정한 경험치·한계로 채웠을 때 채움 끝의 x(채움 이미지 사각형 가운데 기준, 로컬 px). 아직 바에 반영되기 전의 값도 구할 수 있다.
    /// 경험치 비행의 도착점과 도착 반응(UI_PrestigeArrivalFx)이 쓴다.
    /// </summary>
    public float GetFillEndLocalX(int _experience, int _limit)
    {
        if (null == fillImage)
            return 0f;

        int _safeLimit = Mathf.Max(1, _limit);
        float _width = fillImage.rectTransform.rect.width;
        return GetPixelFillAmount(Mathf.Clamp(_experience, 0, _safeLimit), _safeLimit) * _width - _width * 0.5f;
    }

    private void CacheFillColumns()
    {
        if (bFillColumnsCached || null == fillImage || null == fillImage.sprite)
            return;

        bFillColumnsCached = true;
        fillSpriteWidth = Mathf.Max(1, Mathf.RoundToInt(fillImage.sprite.rect.width));
        fillColumnStart = 0;
        fillColumnWidth = fillSpriteWidth;

        if (false == HUD_BuffPixelUtil.TryGetSpritePixels(fillImage.sprite, out Color32[] _pixels, out int _w, out int _h))
            return;

        int _first = _w;
        int _last = -1;
        for (int x = 0; x < _w; x++)
        {
            for (int y = 0; y < _h; y++)
            {
                if (0 < _pixels[y * _w + x].a)
                {
                    _first = Mathf.Min(_first, x);
                    _last = x;
                    break;
                }
            }
        }

        if (_last < _first)
            return;

        fillColumnStart = _first;
        fillColumnWidth = _last - _first + 1;
    }

    /// <summary>
    /// 숫자 기본 색. 대지역 경험치가 가득 찼으면 '가득 참' 색, 아니면 흰색(레벨업 점멸 색은 여기에 곱해진다).
    /// </summary>
    public Color GetBaseNumberColor()
    {
        return bFullColorShown ? fullColor : Color.white;
    }

    public void SetNumberColor(Color _color)
    {
        if (null != number)
            number.SetColor(_color);
    }

    public void ApplyBaseNumberColor()
    {
        SetNumberColor(GetBaseNumberColor());
    }

    private void EnsureMaterial()
    {
        if (null != fillMaterial || null == fillImage || null == fillMaterialTemplate)
            return;

        fillMaterial = new Material(fillMaterialTemplate);
        fillMaterial.name = fillMaterialTemplate.name + " (Instance)";
        fillMaterial.hideFlags = HideFlags.DontSave;
        if (null != fillImage.sprite)
        {
            fillMaterial.SetVector(SpriteUvRectId, DataUtility.GetOuterUV(fillImage.sprite));
            Rect _rect = fillImage.sprite.rect;
            fillMaterial.SetVector(SpritePixelSizeId, new Vector4(_rect.width, _rect.height, 0f, 0f));
        }

        fillImage.material = fillMaterial;
        ApplyTheme();
    }

    private void ApplyTheme()
    {
        if (null == fillMaterial)
            return;

        SetFillFloat(ThemeId, Mathf.Clamp(region - FirstRegion, 0, 2));
    }

    private void Update()
    {
        if (null == fillMaterial)
            return;

        // 바가 비어 있으면 보이는 칸이 없으므로 시간을 넣지 않는다.
        if (null == fillImage || fillImage.fillAmount <= 0f)
            return;

        float deltaTime = Time.unscaledDeltaTime;
        UpdateFullPulse(deltaTime);
        fillStepTimer += deltaTime;
        if (fillStepTimer < FillStepInterval)
            return;

        int _steps = Mathf.FloorToInt(fillStepTimer / FillStepInterval);
        fillStepTimer -= _steps * FillStepInterval;
        fillStep = (fillStep + _steps % FillLoopSteps) % FillLoopSteps;
        SetFillFloat(FillTimeId, fillStep / (float)FillStepsPerSecond);
    }

    private void UpdateFullPulse(float deltaTime)
    {
        if (!IsFull || fillMaterial == null)
            return;

        fullPulseTime = Mathf.Repeat(fullPulseTime + deltaTime, FullPulsePeriod);
        float phase = fullPulseTime / FullPulsePeriod * 2f * Mathf.PI;
        SetFillFloat(FullPulseId, 0.5f - 0.5f * Mathf.Cos(phase));
    }

    private void ResetFullPulse()
    {
        fullPulseTime = 0f;
        if (fillMaterial != null)
            SetFillFloat(FullPulseId, 0f);
    }

    private void OnDisable() => ResetFullPulse();

    private void SetFillFloat(int property, float value)
    {
        fillMaterial.SetFloat(property, value);
        if (fillImage.canvasRenderer.materialCount == 0)
            return;

        // UI 마스크가 적용된 Canvas는 원본 재질 대신 스텐실용 복사본을 렌더링한다.
        Material rendered = fillImage.canvasRenderer.GetMaterial();
        if (rendered != null && rendered != fillMaterial && rendered != fillMaterialTemplate && rendered.HasProperty(property))
            rendered.SetFloat(property, value);
    }

    private void OnDestroy()
    {
        if (null == fillMaterial)
            return;

        if (null != fillImage && fillImage.material == fillMaterial)
            fillImage.material = null;

        if (Application.isPlaying)
            Destroy(fillMaterial);
        else
            DestroyImmediate(fillMaterial);
    }
}
