#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using PresentationLayer.UISystem.CustomNumber;
using PresentationLayer.VFX;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 특성 찍기 이펙트(노드 임팩트 · 희귀 노드 장식 · 게이지 도착) 에셋 구성기. 여러 번 실행해도 같은 결과로 맞춘다.
///  1) 텍스처: 노드 임팩트 후광 2종(Impact r6.5 / Max r8), 희귀 프레임 위상 12종, 부드러운 점(HUD 도착용), 희귀 노드 공유 층 아틀라스(희귀 후광 r7 + 부드러운 점, T_TraitFxAtlas)
///     희귀 프레임 텍스처의 R 채널에 노드 위상을 싣는다(정점 알파는 CanvasGroup 흐림이 곱해져 쓸 수 없다). 레벨 배지 번쩍 마스크(밝은 픽셀만, T_TraitBadgeMask_NN)도 굽는다.
///  2) 머티리얼: M_UITraitFrameFlow(프레임), M_UITraitFxCombined(공유 층 합친 셰이더) 1개씩
///  3) AbilityNode.prefab: AbilityVisual 안에 임팩트 그래픽 + 희귀 프레임(AbilityBase 바로 위) + 희귀 데이터 제공자(UI_TraitRareNodeFx). 자식 Canvas 없음. 옛 Shiny 효과·루프 효과 제거
///  4) AbilityHUD.prefab: 게이지 도착 반응(UI_PrestigeArrivalFx), 앵커 풀, 채움 열 범위, 숫자 글리프. 도착 그래픽은 Fill과 숫자 사이 형제 순서
///  5) TentUI.prefab: UI_TentAbilityComponent.prestigeArrivalFx 연결, AbilityContent(moveTarget) 아래 희귀 공유 층 2장(TraitRareLayerBack / Front) + UI_TraitRareLayers 조정자, traitRareLayers 연결
/// 새 그래픽마다 TentUICircleRevealStencil(MaskReader)을 붙인다. 프리팹은 PrefabUtility.LoadPrefabContents로만 고친다.
/// </summary>
public static class TraitApplyFxBuilder
{
    private const string TextureFolder = "Assets/Graphics/VFX/TraitFx";
    private const string MaterialFolder = "Assets/Graphics/VFX/Materials";
    private const string NodePrefabPath = "Assets/Prefabs/UI/TentUI/AbilityNode.prefab";
    private const string HudPrefabPath = "Assets/Prefabs/UI/TentUI/AbilityHUD.prefab";
    private const string TentUiPrefabPath = "Assets/Prefabs/UI/TentUI/TentUI.prefab";
    private const string BaseTexturePath = "Assets/Graphics/Ability/Ability_Base.png";
    private const string MainFillTexturePath = "Assets/Graphics/Ability/Ability_HUD/NewAbilityBar_Fill.png";
    private const string RegionFillTexturePath = "Assets/Graphics/Ability/Ability_HUD/AdditionalBar_Fill.png";
    private const string PlusGlyphPath = "Assets/Graphics/Font/CurrencyNumFont/Currency_+.png";
    private const string BadgeSheetPath = "Assets/Graphics/Ability/AbilityLevels.png";

    private const int PhaseCount = 12;
    private const int AnchorCount = 12;
    private const int LabelGlyphCount = 4;
    private const int BarWidth = 128;
    private const int BarHeight = 30;
    private const int BadgeBrightThreshold = 200;
    private const float RareHaloRadius = 7.0f;
    private const int SoftDotSize = 64;
    private const int AtlasGutter = 2;
    private const int AtlasRegionSize = 64;   // 희귀 후광(r7) 한 변 = 32 + 2 x ceil(0.75 x 7 x 3)
    private const int HaloAtlasX = 2;
    private const int SoftAtlasX = 70;
    private const int AtlasWidth = 136;
    private const int AtlasHeight = 68;

    private class BakeResult
    {
        public bool[] insideNode;   // 32x32, 위쪽이 0행, 노드 안(프레임 + 내부)
        public int[] framePx;       // x, y 쌍(위쪽이 y = 0)
        public Sprite haloImpact;
        public Sprite haloMax;
        public Sprite[] frameRare = new Sprite[PhaseCount];
        public Sprite[] badgeSprites;   // AbilityLevels.png의 배지 칸(이름 번호 순)
        public Sprite[] badgeMasks;     // 같은 칸에서 밝은 픽셀(최대 채널 > 200)만 남긴 마스크
        public Texture2D softDot;
        public Texture2D atlas;
        public Material frameMaterial;
        public Material combinedMaterial;
    }

    [MenuItem("LumberBoy/VFX/Build Trait Apply Fx")]
    public static void Build()
    {
        EnsureFolder(TextureFolder);

        BakeResult bake = new BakeResult();
        BakeTextures(bake);
        BuildMaterials(bake);

        BuildNodePrefab(bake);
        BuildHudPrefab();
        WireTentUi(bake);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[TraitApplyFxBuilder] 완료. framePx = " + (bake.framePx.Length / 2) + "개");
    }

    // 노드 프리팹만 다시 만든다(메뉴 없음, 에디터 스크립트에서 호출). 텍스처·머티리얼은 Build()와 같이 다시 굽는다(같은 결과).
    public static void BuildNodeOnly()
    {
        EnsureFolder(TextureFolder);

        BakeResult bake = new BakeResult();
        BakeTextures(bake);
        BuildMaterials(bake);

        BuildNodePrefab(bake);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[TraitApplyFxBuilder] 노드 프리팹만 다시 만들었다.");
    }

    // ---------- 텍스처 ----------

    private static void BakeTextures(BakeResult _bake)
    {
        Color32[] basePixels = LoadPixels(BaseTexturePath, out int bw, out int bh);
        BuildNodeMask(basePixels, bw, bh, _bake);

        _bake.haloImpact = WriteHaloSprite("T_TraitNodeHalo_Impact", 6.5f, _bake.insideNode);
        _bake.haloMax = WriteHaloSprite("T_TraitNodeHalo_Max", 8.0f, _bake.insideNode);
        for (int k = 0; k < PhaseCount; k++)
        {
            _bake.frameRare[k] = WriteFrameSprite("T_TraitRareFrame_" + k.ToString("00"), basePixels, bw, bh, k);
        }

        _bake.softDot = WriteSoftDot("T_TraitSoftDot");
        _bake.atlas = WriteAtlas("T_TraitFxAtlas", _bake.insideNode);
        BakeBadgeMasks(_bake);
    }

    // 레벨 배지 번쩍용 마스크: AbilityLevels.png의 각 칸에서 밝은 픽셀(최대 채널 > 200)만 남긴다(시안은 밝은 픽셀만 칠한다). 칸 크기·위치는 원본 스프라이트와 같다.
    private static void BakeBadgeMasks(BakeResult _bake)
    {
        UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(BadgeSheetPath);
        List<Sprite> cells = new List<Sprite>(16);
        for (int i = 0; i < assets.Length; i++)
        {
            Sprite sprite = assets[i] as Sprite;
            if (null != sprite) cells.Add(sprite);
        }

        cells.Sort(CompareSpriteNumber);
        Color32[] sheet = LoadPixels(BadgeSheetPath, out int sw, out _);
        _bake.badgeSprites = cells.ToArray();
        _bake.badgeMasks = new Sprite[cells.Count];
        for (int c = 0; c < cells.Count; c++)
        {
            Rect rect = cells[c].rect;
            int cw = Mathf.RoundToInt(rect.width);
            int ch = Mathf.RoundToInt(rect.height);
            int cx = Mathf.RoundToInt(rect.x);
            int cy = Mathf.RoundToInt(rect.y);
            Color32[] pixels = new Color32[cw * ch];
            for (int y = 0; y < ch; y++)
            {
                for (int x = 0; x < cw; x++)
                {
                    Color32 p = sheet[(cy + y) * sw + cx + x];
                    bool bBright = 0 < p.a && BadgeBrightThreshold < Mathf.Max(p.r, Mathf.Max(p.g, p.b));
                    pixels[y * cw + x] = true == bBright ? new Color32(255, 255, 255, p.a) : new Color32(0, 0, 0, 0);
                }
            }

            _bake.badgeMasks[c] = WriteSprite("T_TraitBadgeMask_" + c.ToString("00"), cw, ch, pixels);
        }
    }

    // "AbilityLevels_10" 같은 이름의 끝 번호 순서
    private static int CompareSpriteNumber(Sprite _a, Sprite _b)
    {
        return ParseTrailingNumber(_a.name).CompareTo(ParseTrailingNumber(_b.name));
    }

    private static int ParseTrailingNumber(string _name)
    {
        int index = _name.LastIndexOf('_');
        return 0 <= index && int.TryParse(_name.Substring(index + 1), out int value) ? value : 0;
    }

    // Ability_Base.png: 가장자리에서 투명 픽셀로 이어지는 곳(깎인 모서리 포함)은 노드 밖, 나머지는 노드 안(시안 buildNodeMask)
    private static void BuildNodeMask(Color32[] _pixels, int _w, int _h, BakeResult _bake)
    {
        bool[] outside = new bool[_w * _h];
        Stack<int> stack = new Stack<int>();
        for (int x = 0; x < _w; x++)
        {
            stack.Push(x);
            stack.Push((_h - 1) * _w + x);
        }

        for (int y = 0; y < _h; y++)
        {
            stack.Push(y * _w);
            stack.Push(y * _w + _w - 1);
        }

        while (0 < stack.Count)
        {
            int index = stack.Pop();
            if (true == outside[index] || 0 < _pixels[index].a) continue;

            outside[index] = true;
            int x = index % _w;
            int y = index / _w;
            if (0 < x) stack.Push(index - 1);
            if (x < _w - 1) stack.Push(index + 1);
            if (0 < y) stack.Push(index - _w);
            if (y < _h - 1) stack.Push(index + _w);
        }

        _bake.insideNode = new bool[32 * 32];
        List<int> frame = new List<int>(700);
        for (int ry = 0; ry < 32; ry++)
        {
            for (int rx = 0; rx < 32; rx++)
            {
                int texIndex = (31 - ry) * _w + rx;
                _bake.insideNode[ry * 32 + rx] = false == outside[texIndex];
                if (0 < _pixels[texIndex].a)
                {
                    frame.Add(rx);
                    frame.Add(ry);
                }
            }
        }

        _bake.framePx = frame.ToArray();
    }

    private static float Erf(float _x)
    {
        float sg = 0.0f > _x ? -1.0f : 1.0f;
        float x = Mathf.Abs(_x);
        float t = 1.0f / (1.0f + 0.3275911f * x);
        return sg * (1.0f - (((((1.061405429f * t - 1.453152027f) * t) + 1.421413741f) * t - 0.284496736f) * t + 0.254829592f) * t * Mathf.Exp(-x * x));
    }

    private static float BoxBlur1(float _p, float _a, float _b, float _sigma)
    {
        float k = 1.0f / (Mathf.Sqrt(2.0f) * _sigma);
        return 0.5f * (Erf((_b - _p) * k) - Erf((_a - _p) * k));
    }

    // 시안 glowRect를 32x32 노드 사각형에 대해 그대로 굽는다. 알파 = v(0.6 x 블러1 + 0.4 x 블러2), rgb = 흰색
    private static Color32[] BuildHaloPixels(float _r, bool[] _inside, out int _size)
    {
        float s1 = _r * 0.35f;
        float s2 = _r * 0.75f;
        int pad = Mathf.CeilToInt(s2 * 3.0f);
        int size = 32 + pad * 2;
        Color32[] pixels = new Color32[size * size];

        for (int ty = 0; ty < size; ty++)
        {
            int cy = size - 1 - ty;
            float py = (ty - pad) + 0.5f;
            float gy1 = BoxBlur1(py, 0.0f, 32.0f, s1);
            float gy2 = BoxBlur1(py, 0.0f, 32.0f, s2);
            for (int tx = 0; tx < size; tx++)
            {
                int rx = tx - pad;
                float v = 0.0f;
                int rowFromTop = ty - pad;
                bool bHole = 0 <= rx && 32 > rx && 0 <= rowFromTop && 32 > rowFromTop && true == _inside[rowFromTop * 32 + rx];
                if (false == bHole)
                {
                    float px = rx + 0.5f;
                    v = 0.6f * BoxBlur1(px, 0.0f, 32.0f, s1) * gy1 + 0.4f * BoxBlur1(px, 0.0f, 32.0f, s2) * gy2;
                }

                pixels[cy * size + tx] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(v) * 255.0f));
            }
        }

        _size = size;
        return pixels;
    }

    private static Sprite WriteHaloSprite(string _name, float _r, bool[] _inside)
    {
        Color32[] pixels = BuildHaloPixels(_r, _inside, out int size);
        return WriteSprite(_name, size, size, pixels);
    }

    // 희귀 프레임: A = Ability_Base 모양, R = 위상
    private static Sprite WriteFrameSprite(string _name, Color32[] _base, int _w, int _h, int _phaseIndex)
    {
        byte phaseByte = (byte)Mathf.RoundToInt((float)_phaseIndex / PhaseCount * 255.0f);
        Color32[] pixels = new Color32[_w * _h];
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = new Color32(phaseByte, 0, 0, _base[i].a);

        return WriteSprite(_name, _w, _h, pixels);
    }

    // 부드러운 점: 알파 = exp(-2.2 x (1.7 u)^2), u = 중심에서의 거리 / 반폭. u >= 1은 0
    private static Color32[] BuildSoftDotPixels(int _size)
    {
        Color32[] pixels = new Color32[_size * _size];
        for (int y = 0; y < _size; y++)
        {
            for (int x = 0; x < _size; x++)
            {
                float dx = x + 0.5f - _size * 0.5f;
                float dy = y + 0.5f - _size * 0.5f;
                float u = Mathf.Sqrt(dx * dx + dy * dy) / (_size * 0.5f);
                float a = 1.0f <= u ? 0.0f : Mathf.Exp(-2.2f * (1.7f * u) * (1.7f * u));
                pixels[y * _size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255.0f));
            }
        }

        return pixels;
    }

    private static Texture2D WriteSoftDot(string _name)
    {
        const int size = 64;
        string path = TextureFolder + "/" + _name + ".png";
        WritePng(path, size, size, BuildSoftDotPixels(size));
        ConfigureAlphaTexture(path);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // 희귀 노드 공유 층 아틀라스: 희귀 후광(r7, 64x64) + 부드러운 점(64x64). 사이·가장자리에 투명 여백 2텍셀. 알파만 쓴다.
    private static Texture2D WriteAtlas(string _name, bool[] _inside)
    {
        Color32[] halo = BuildHaloPixels(RareHaloRadius, _inside, out int haloSize);
        Color32[] soft = BuildSoftDotPixels(SoftDotSize);
        if (HaloAtlasX + haloSize + AtlasGutter > SoftAtlasX || haloSize != AtlasRegionSize)
            Debug.LogError("[TraitApplyFxBuilder] 아틀라스 영역 상수가 후광 크기(" + haloSize + ")와 맞지 않습니다.");

        Color32[] pixels = new Color32[AtlasWidth * AtlasHeight];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 0);

        for (int y = 0; y < haloSize; y++)
            for (int x = 0; x < haloSize; x++)
                pixels[(AtlasGutter + y) * AtlasWidth + HaloAtlasX + x] = halo[y * haloSize + x];

        for (int y = 0; y < SoftDotSize; y++)
            for (int x = 0; x < SoftDotSize; x++)
                pixels[(AtlasGutter + y) * AtlasWidth + SoftAtlasX + x] = soft[y * SoftDotSize + x];

        string path = TextureFolder + "/" + _name + ".png";
        WritePng(path, AtlasWidth, AtlasHeight, pixels);
        ConfigureAlphaTexture(path);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    private static void ConfigureAlphaTexture(string _path)
    {
        TextureImporter importer = AssetImporter.GetAtPath(_path) as TextureImporter;
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = false;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = false;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.SaveAndReimport();
    }

    // 1 텍스처 픽셀 = 1 아트 픽셀(ppu 1), Point, 압축 없음, 선형(R 채널이 위상 값 그대로 읽히게)
    private static Sprite WriteSprite(string _name, int _w, int _h, Color32[] _pixels)
    {
        string path = TextureFolder + "/" + _name + ".png";
        WritePng(path, _w, _h, _pixels);

        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 1.0f;
        importer.sRGBTexture = false;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = false;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Point;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.npotScale = TextureImporterNPOTScale.None;

        TextureImporterSettings settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteAlignment = (int)SpriteAlignment.Center;
        settings.spritePivot = new Vector2(0.5f, 0.5f);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        importer.SetTextureSettings(settings);
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    private static void WritePng(string _path, int _w, int _h, Color32[] _pixels)
    {
        Texture2D texture = new Texture2D(_w, _h, TextureFormat.RGBA32, false, true);
        texture.SetPixels32(_pixels);
        texture.Apply(false);
        File.WriteAllBytes(_path, texture.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(_path, ImportAssetOptions.ForceUpdate);
    }

    private static Color32[] LoadPixels(string _path, out int _w, out int _h)
    {
        Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
        texture.LoadImage(File.ReadAllBytes(_path));
        _w = texture.width;
        _h = texture.height;
        Color32[] pixels = texture.GetPixels32();
        UnityEngine.Object.DestroyImmediate(texture);
        return pixels;
    }

    // ---------- 머티리얼 ----------

    private static void BuildMaterials(BakeResult _bake)
    {
        _bake.frameMaterial = BuildMaterial("M_UITraitFrameFlow", "Custom/UI/UITraitFrameFlow");
        _bake.combinedMaterial = BuildMaterial("M_UITraitFxCombined", "Custom/UI/UITraitFxCombined");
        if (null != _bake.combinedMaterial)
        {
            _bake.combinedMaterial.SetVector("_HaloRect", new Vector4(HaloAtlasX, AtlasGutter, AtlasRegionSize, AtlasRegionSize));
            _bake.combinedMaterial.SetFloat("_GlowMax", TraitFxShared.GlowMax);
            EditorUtility.SetDirty(_bake.combinedMaterial);
        }
    }

    private static Material BuildMaterial(string _name, string _shaderName)
    {
        Shader shader = Shader.Find(_shaderName);
        if (null == shader)
        {
            Debug.LogError("[TraitApplyFxBuilder] 셰이더를 찾지 못했습니다: " + _shaderName);
            return null;
        }

        string path = MaterialFolder + "/" + _name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (null == material)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        else if (material.shader != shader)
        {
            material.shader = shader;
        }

        // F4 색 흐름 팔레트는 [청록, 보라, 청록]. 민트는 찍기 가능 초록과 붙어 뺐다(2026-12-14)
        Color violet = TraitFxShared.Lin(150, 128, 255);
        Color frameCol = TraitFxShared.RareFrame;
        material.SetVector("_ColFrame", new Vector4(frameCol.r, frameCol.g, frameCol.b, 0.0f));
        material.SetVector("_ColViolet", new Vector4(violet.r, violet.g, violet.b, 0.0f));
        // 희귀 후광(UITraitFxCombined)은 노드 상태색을 따른다(2026-12-15). UI_TentAbilityComponent의 상태색과 같은 값
        Color canApplyCol = TraitFxShared.Lin(0, 255, 0);
        Color cannotCol = TraitFxShared.Lin(185, 74, 66);
        material.SetVector("_ColCanApply", new Vector4(canApplyCol.r, canApplyCol.g, canApplyCol.b, 0.0f));
        material.SetVector("_ColCannot", new Vector4(cannotCol.r, cannotCol.g, cannotCol.b, 0.0f));
        material.SetFloat("_FixedTime", -1.0f);
        EditorUtility.SetDirty(material);
        return material;
    }

    // ---------- AbilityNode.prefab ----------

    private static void BuildNodePrefab(BakeResult _bake)
    {
        Material addMat = LoadMaterial("M_UILootGlowAdd");
        Material flashMat = LoadMaterial("M_UILootGlowFlash");
        Material particleMat = LoadMaterial("M_UILootParticles");

        GameObject root = PrefabUtility.LoadPrefabContents(NodePrefabPath);
        try
        {
            AbilityNode node = root.GetComponent<AbilityNode>();
            Transform visual = FindDeep(root.transform, "AbilityVisual");
            Transform baseT = visual.Find("AbilityBase");
            Transform bgT = visual.Find("AbilityBG");
            Transform pictureT = visual.Find("AbilityPicture");
            Transform levelT = visual.Find("AbilityLevel");

            // 이전 결과 정리(다시 실행해도 같은 결과). 옛 자식 Canvas 구성(TraitRareFx / TraitImpactFx 아래 RareCanvas·ImpactCanvas)도 함께 지운다.
            string[] oldNames =
            {
                "TraitRareHalo", "TraitRareFrame", "TraitRareFx", "TraitImpactFx",
                "TraitRareSoftBack", "TraitRarePixelsBack", "TraitRareSoftFront", "TraitRarePixelsFront",
                "ImpactHalo", "ImpactFlashBG", "ImpactFlashPicture", "ImpactFlashFrame", "ImpactFlashLevel", "ImpactParticles"
            };
            for (int i = 0; i < oldNames.Length; i++) DestroyChild(visual, oldNames[i]);
            DestroyChild(root.transform, "TraitBurstFx");

            // 옛 희귀 효과: Shiny UIEffect(AbilityBase)와 루프 효과 이미지
            RemoveLegacyEffects(root.transform, baseT);

            // 희귀 프레임(AbilityBase 바로 위)만 노드 안에 둔다. 후광·궤도·별가루는 TentUI의 공유 층(UI_TraitRareLayer)이 그린다. 색은 청록 고정.
            Image frame = NewImage<PixelStableImage>("TraitRareFrame", visual, _bake.frameRare[0], _bake.frameMaterial);
            frame.color = TraitFxShared.RareFrameUi;
            CopyRect(frame.rectTransform, baseT as RectTransform);
            // v1.4 진행도 차오름: 아래쪽부터 채우는 Filled(채움은 UV를 늘이지 않고 잘라 쓰므로 셰이더의 픽셀 좌표가 그대로 맞는다). fillAmount는 UI_TraitRareNodeFx.SetProgress가 정한다.
            // 진행 바(AbilityBar) 바로 뒤에 놓아 바가 칠한 자리를 색 흐름이 덮는다(프레임 마스크는 테두리 픽셀뿐이라 아이콘·배지는 가리지 않는다).
            frame.type = Image.Type.Filled;
            frame.fillMethod = Image.FillMethod.Vertical;
            frame.fillOrigin = (int)Image.OriginVertical.Bottom;
            frame.fillAmount = 1.0f;
            Transform barT = visual.Find("AbilityBar");
            frame.transform.SetSiblingIndex((null != barT ? barT : baseT).GetSiblingIndex() + 1);
            frame.gameObject.SetActive(false);

            RectTransform rareFxRect = NewRect("TraitRareFx", visual);
            UI_TraitRareNodeFx rareFx = rareFxRect.gameObject.AddComponent<UI_TraitRareNodeFx>();

            SerializedObject rareSo = new SerializedObject(rareFx);
            rareSo.FindProperty("frameImage").objectReferenceValue = frame;
            rareSo.FindProperty("visualRoot").objectReferenceValue = visual as RectTransform;
            SetObjectArray(rareSo.FindProperty("frameSprites"), _bake.frameRare);
            SetIntArray(rareSo.FindProperty("framePx"), _bake.framePx);
            rareSo.ApplyModifiedPropertiesWithoutUndo();

            // 임팩트(AbilityVisual 맨 뒤쪽): 후광 + 노드 그림 복사 덮기 4장 + 픽셀
            RectTransform impactRect = NewRect("TraitImpactFx", visual);
            UI_TraitNodeImpactFx impactFx = impactRect.gameObject.AddComponent<UI_TraitNodeImpactFx>();
            Image impactHalo = NewImage<Image>("ImpactHalo", visual, _bake.haloImpact, addMat);
            impactHalo.gameObject.SetActive(false);
            Image flashBg = NewFlashImage("ImpactFlashBG", visual, flashMat);
            Image flashPicture = NewFlashImage("ImpactFlashPicture", visual, flashMat);
            Image flashFrame = NewFlashImage("ImpactFlashFrame", visual, flashMat);
            Image flashLevel = NewFlashImage("ImpactFlashLevel", visual, flashMat);
            // 자유 입자와 그 빛은 노드가 찌그러져도 변형되지 않게 AbilityVisual 밖(루트의 형제 TraitBurstFx)에 둔다
            RectTransform burstRect = NewRect("TraitBurstFx", root.transform);
            burstRect.sizeDelta = new Vector2(160.0f, 160.0f);
            burstRect.SetSiblingIndex(visual.GetSiblingIndex() + 1);
            UI_TraitSoftQuads burstGlow = NewSoftQuads("BurstGlow", burstRect, addMat, _bake.softDot);
            burstGlow.gameObject.SetActive(false);
            UI_LootGlowParticles impactParticles = NewParticles("BurstPixels", burstRect, particleMat);
            impactParticles.gameObject.SetActive(false);

            SerializedObject impactSo = new SerializedObject(impactFx);
            impactSo.FindProperty("haloImage").objectReferenceValue = impactHalo;
            impactSo.FindProperty("haloSpriteNormal").objectReferenceValue = _bake.haloImpact;
            impactSo.FindProperty("haloSpriteMax").objectReferenceValue = _bake.haloMax;
            impactSo.FindProperty("flashBackground").objectReferenceValue = flashBg;
            impactSo.FindProperty("flashPicture").objectReferenceValue = flashPicture;
            impactSo.FindProperty("flashFrame").objectReferenceValue = flashFrame;
            impactSo.FindProperty("flashLevel").objectReferenceValue = flashLevel;
            impactSo.FindProperty("sourceBackground").objectReferenceValue = bgT.GetComponent<Image>();
            impactSo.FindProperty("sourcePicture").objectReferenceValue = pictureT.GetComponent<Image>();
            impactSo.FindProperty("sourceFrame").objectReferenceValue = baseT.GetComponent<Image>();
            impactSo.FindProperty("sourceLevel").objectReferenceValue = levelT.GetComponent<Image>();
            SetObjectArray(impactSo.FindProperty("badgeSprites"), _bake.badgeSprites);
            SetObjectArray(impactSo.FindProperty("badgeMasks"), _bake.badgeMasks);
            impactSo.FindProperty("particles").objectReferenceValue = impactParticles;
            impactSo.FindProperty("glow").objectReferenceValue = burstGlow;
            impactSo.ApplyModifiedPropertiesWithoutUndo();

            // 새 그래픽마다 원형 공개 스텐실 리더(열림 연출 중 원 밖이 가려진다)
            AddStencilReader(frame);
            AddStencilReader(impactHalo);
            AddStencilReader(flashBg);
            AddStencilReader(flashPicture);
            AddStencilReader(flashFrame);
            AddStencilReader(flashLevel);
            AddStencilReader(impactParticles);
            AddStencilReader(burstGlow);

            SerializedObject nodeSo = new SerializedObject(node);
            nodeSo.FindProperty("traitImpactFx").objectReferenceValue = impactFx;
            nodeSo.FindProperty("traitRareFx").objectReferenceValue = rareFx;
            nodeSo.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, NodePrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // 옛 Shiny 테두리(AbilityBase의 UIEffect 계열)와 LoopEffect_First/Second를 지운다
    private static void RemoveLegacyEffects(Transform _root, Transform _baseT)
    {
        DestroyDeep(_root, "LoopEffect_First");
        DestroyDeep(_root, "LoopEffect_Second");

        Component[] components = _baseT.GetComponents<Component>();
        for (int i = 0; i < components.Length; i++)
        {
            Component c = components[i];
            if (null == c) continue;

            string typeName = c.GetType().Name;
            if (true == typeName.Contains("UIEffect") || true == typeName.Contains("PixelStableUIEffect"))
                UnityEngine.Object.DestroyImmediate(c);
        }
    }

    // ---------- AbilityHUD.prefab ----------

    private static void BuildHudPrefab()
    {
        Material addMat = LoadMaterial("M_UILootGlowAdd");
        Material flashMat = LoadMaterial("M_UILootGlowFlash");
        Material particleMat = LoadMaterial("M_UILootParticles");
        Texture2D softDot = AssetDatabase.LoadAssetAtPath<Texture2D>(TextureFolder + "/T_TraitSoftDot.png");

        GameObject root = PrefabUtility.LoadPrefabContents(HudPrefabPath);
        try
        {
            Transform visual = FindDeep(root.transform, "Visual");
            RectTransform mainRect = visual.Find("Main") as RectTransform;
            RectTransform fillRect = visual.Find("Fill") as RectTransform;
            Transform fontT = visual.Find("FontMaker_For_Bar");
            Transform addBar = visual.Find("AdditionalBar");
            RectTransform regionFillRect = addBar.Find("Fill") as RectTransform;
            Image fillImage = fillRect.GetComponent<Image>();
            FontMaker fontMaker = fontT.GetComponent<FontMaker>();
            AbilityRegionBar regionBar = addBar.GetComponent<AbilityRegionBar>();

            DestroyChild(visual, "PrestigeArrivalFx");
            DestroyChild(visual, "MainArrivalFx");
            DestroyChild(addBar, "RegionArrivalFx");
            DestroyChild(regionFillRect, "RegionAnchors");

            Sprite fillSprite = fillImage.sprite;
            if (null == fillSprite || 6 != Mathf.RoundToInt(fillSprite.rect.x) || 117 != Mathf.RoundToInt(fillSprite.rect.width))
                Debug.LogWarning("[TraitApplyFxBuilder] 메인 Fill 스프라이트가 시안(x 6, 폭 117)과 다릅니다. UI_PrestigeArrivalFx 상수를 확인하세요.");

            // 호스트(Visual 가운데, 1x1)
            RectTransform host = NewRect("PrestigeArrivalFx", visual);
            host.sizeDelta = Vector2.one;
            UI_PrestigeArrivalFx fx = host.gameObject.AddComponent<UI_PrestigeArrivalFx>();

            // 메인 도착 앵커 12개(호스트 아래, 항상 활성)
            RectTransform[] mainAnchors = new RectTransform[AnchorCount];
            for (int i = 0; i < AnchorCount; i++)
            {
                mainAnchors[i] = NewRect("MainAnchor_" + i, host);
                mainAnchors[i].sizeDelta = Vector2.one;
            }

            // 지역 도착 앵커 12개(지역 Fill 아래 — 지역 바가 내려오는 동안 같이 움직인다)
            RectTransform regionAnchorRoot = NewRect("RegionAnchors", regionFillRect);
            RectTransform[] regionAnchors = new RectTransform[AnchorCount];
            for (int i = 0; i < AnchorCount; i++)
            {
                regionAnchors[i] = NewRect("RegionAnchor_" + i, regionAnchorRoot);
                regionAnchors[i].sizeDelta = Vector2.one;
            }

            // 메인 도착 층: Fill과 숫자(FontMaker_For_Bar) 사이 형제 순서, 바 가운데에 128x30. 자식 Canvas 없이 HUD 캔버스의 일반 그래픽이다.
            RectTransform mainFxRect = NewRect("MainArrivalFx", visual);
            mainFxRect.sizeDelta = new Vector2(BarWidth, BarHeight);
            mainFxRect.position = mainRect.TransformPoint(mainRect.rect.center);
            mainFxRect.SetSiblingIndex(fillRect.GetSiblingIndex() + 1);

            Image fillLift = NewImage<Image>("FillLift", mainFxRect, fillSprite, addMat);
            fillLift.type = Image.Type.Filled;
            fillLift.fillMethod = Image.FillMethod.Horizontal;
            fillLift.fillOrigin = 0;
            fillLift.rectTransform.pivot = fillRect.pivot;
            fillLift.rectTransform.sizeDelta = fillRect.rect.size;
            fillLift.rectTransform.position = fillRect.position;
            fillLift.enabled = false;
            UI_LootGlowParticles mainOver = NewParticles("ArrivalOver", mainFxRect, flashMat);
            UI_TraitSoftQuads mainSoft = NewSoftQuads("ArrivalSoft", mainFxRect, addMat, softDot);
            UI_LootGlowParticles mainPixels = NewParticles("ArrivalPixels", mainFxRect, particleMat);
            AddStencilReader(fillLift);
            AddStencilReader(mainOver);
            AddStencilReader(mainSoft);
            AddStencilReader(mainPixels);

            // +N 라벨(글리프 RawImage 4개: '+' + 최대 3자리)
            RectTransform labelRoot = NewRect("PlusLabel", host);
            labelRoot.sizeDelta = Vector2.zero;
            labelRoot.position = mainFxRect.position;
            RawImage[] glyphs = new RawImage[LabelGlyphCount];
            for (int i = 0; i < LabelGlyphCount; i++)
            {
                GameObject g = new GameObject("LabelGlyph_" + i, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
                g.layer = labelRoot.gameObject.layer;
                RectTransform gr = g.GetComponent<RectTransform>();
                gr.SetParent(labelRoot, false);
                gr.anchorMin = gr.anchorMax = gr.pivot = new Vector2(0.5f, 0.5f);
                gr.sizeDelta = new Vector2(12.0f, 12.0f);
                glyphs[i] = g.GetComponent<RawImage>();
                glyphs[i].raycastTarget = false;
                AddStencilReader(glyphs[i]);
                g.SetActive(false);
            }

            Texture[] labelTextures = new Texture[11];
            int[] labelLeftPad = new int[11];
            int[] labelInk = new int[11];
            SerializedObject fontSo = new SerializedObject(fontMaker);
            for (int d = 0; d < 10; d++)
            {
                Sprite sprite = fontSo.FindProperty("currency" + d).objectReferenceValue as Sprite;
                labelTextures[d] = sprite.texture;
                MeasureInk(AssetDatabase.GetAssetPath(sprite.texture), out labelLeftPad[d], out labelInk[d]);
            }

            labelTextures[10] = AssetDatabase.LoadAssetAtPath<Texture2D>(PlusGlyphPath);
            MeasureInk(PlusGlyphPath, out labelLeftPad[10], out labelInk[10]);

            mainFxRect.gameObject.SetActive(false);

            // 지역 도착 층: 지역 Fill과 NumberRoot 사이 형제 순서, 지역 Fill 가운데에 128x30
            RectTransform regionFxRect = NewRect("RegionArrivalFx", addBar);
            regionFxRect.sizeDelta = new Vector2(BarWidth, BarHeight);
            regionFxRect.position = regionFillRect.TransformPoint(regionFillRect.rect.center);
            regionFxRect.SetSiblingIndex(addBar.Find("NumberRoot").GetSiblingIndex());
            UI_LootGlowParticles regionOver = NewParticles("RegionOver", regionFxRect, flashMat);
            UI_TraitSoftQuads regionSoft = NewSoftQuads("RegionSoft", regionFxRect, addMat, softDot);
            UI_LootGlowParticles regionPixels = NewParticles("RegionPixels", regionFxRect, particleMat);
            AddStencilReader(regionOver);
            AddStencilReader(regionSoft);
            AddStencilReader(regionPixels);
            regionFxRect.gameObject.SetActive(false);

            // 채움 열 범위(바 가운데 기준, 128열)
            BakeColumnRange(MainFillTexturePath, out int[] mainMin, out int[] mainMax);
            BakeColumnRange(RegionFillTexturePath, out int[] regionMin, out int[] regionMax);

            SerializedObject so = new SerializedObject(fx);
            so.FindProperty("mainFxRoot").objectReferenceValue = mainFxRect;
            so.FindProperty("mainFillRect").objectReferenceValue = fillRect;
            so.FindProperty("mainFillImage").objectReferenceValue = fillImage;
            so.FindProperty("mainBarRect").objectReferenceValue = mainRect;
            so.FindProperty("fontMakerForBar").objectReferenceValue = fontMaker;
            so.FindProperty("fillLift").objectReferenceValue = fillLift;
            so.FindProperty("mainOver").objectReferenceValue = mainOver;
            so.FindProperty("mainSoft").objectReferenceValue = mainSoft;
            so.FindProperty("mainPixels").objectReferenceValue = mainPixels;
            SetObjectArray(so.FindProperty("mainAnchors"), mainAnchors);
            SetIntArray(so.FindProperty("mainColumnMinY"), mainMin);
            SetIntArray(so.FindProperty("mainColumnMaxY"), mainMax);
            so.FindProperty("labelRoot").objectReferenceValue = labelRoot;
            SetObjectArray(so.FindProperty("labelGlyphs"), glyphs);
            SetObjectArray(so.FindProperty("labelTextures"), labelTextures);
            SetIntArray(so.FindProperty("labelLeftPad"), labelLeftPad);
            SetIntArray(so.FindProperty("labelInk"), labelInk);
            so.FindProperty("regionBar").objectReferenceValue = regionBar;
            so.FindProperty("regionFxRoot").objectReferenceValue = regionFxRect;
            so.FindProperty("regionOver").objectReferenceValue = regionOver;
            so.FindProperty("regionSoft").objectReferenceValue = regionSoft;
            so.FindProperty("regionPixels").objectReferenceValue = regionPixels;
            SetObjectArray(so.FindProperty("regionAnchors"), regionAnchors);
            SetIntArray(so.FindProperty("regionColumnMinY"), regionMin);
            SetIntArray(so.FindProperty("regionColumnMaxY"), regionMax);
            so.ApplyModifiedPropertiesWithoutUndo();

            // 기하 가정 점검(시안: 메인 Fill 가운데 y +0.5, 바 128x30)
            Vector3 fillCenterInMain = mainRect.InverseTransformPoint(fillRect.TransformPoint(fillRect.rect.center));
            Debug.Log("[TraitApplyFxBuilder] 메인 Fill 가운데(Main 기준) = " + fillCenterInMain + " (시안 기대값 약 (0.5, 0.5)), Main 크기 = " + mainRect.rect.size + ", 폰트 위치 = " + (fontT as RectTransform).anchoredPosition);

            PrefabUtility.SaveAsPrefabAsset(root, HudPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // 글리프 텍스처의 잉크 열 범위(왼쪽 여백, 폭)
    private static void MeasureInk(string _path, out int _leftPad, out int _ink)
    {
        Color32[] pixels = LoadPixels(_path, out int w, out int h);
        int x0 = w;
        int x1 = -1;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (0 < pixels[y * w + x].a)
                {
                    if (x < x0) x0 = x;
                    if (x > x1) x1 = x;
                }
            }
        }

        _leftPad = x0;
        _ink = x1 - x0 + 1;
    }

    // 채움 이미지(128x30 텍스처)의 열마다 칠해진 가장 낮은·높은 칸의 아래 모서리 y(바 가운데 기준). 비어 있으면 min 1 > max 0.
    private static void BakeColumnRange(string _path, out int[] _min, out int[] _max)
    {
        Color32[] pixels = LoadPixels(_path, out int w, out int h);
        _min = new int[BarWidth];
        _max = new int[BarWidth];
        for (int x = 0; x < BarWidth; x++)
        {
            int lo = int.MaxValue;
            int hi = int.MinValue;
            for (int y = 0; y < h; y++)
            {
                if (0 < pixels[y * w + x].a)
                {
                    lo = Mathf.Min(lo, y - h / 2);
                    hi = Mathf.Max(hi, y - h / 2);
                }
            }

            _min[x] = int.MaxValue == lo ? 1 : lo;
            _max[x] = int.MaxValue == lo ? 0 : hi;
        }
    }

    // ---------- TentUI.prefab ----------

    private static void WireTentUi(BakeResult _bake)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(TentUiPrefabPath);
        try
        {
            UI_TentAbilityComponent component = root.GetComponentInChildren<UI_TentAbilityComponent>(true);
            UI_PrestigeArrivalFx fx = root.GetComponentInChildren<UI_PrestigeArrivalFx>(true);
            if (null == component || null == fx)
            {
                Debug.LogError("[TraitApplyFxBuilder] TentUI.prefab에서 UI_TentAbilityComponent 또는 UI_PrestigeArrivalFx를 찾지 못했습니다.");
                return;
            }

            SerializedObject so = new SerializedObject(component);
            so.FindProperty("prestigeArrivalFx").objectReferenceValue = fx;

            // 희귀 노드 장식 공유 층: AbilityContent(moveTarget) 아래 뒤 층(맨 앞 형제)·앞 층. 노드는 런타임에 그 사이로 들어오고, 정렬은 UI_TraitRareLayers.Arrange가 맞춘다.
            RectTransform moveTarget = so.FindProperty("moveTarget").objectReferenceValue as RectTransform;
            if (null == moveTarget)
            {
                Debug.LogError("[TraitApplyFxBuilder] UI_TentAbilityComponent.moveTarget이 비어 있습니다.");
                return;
            }

            DestroyChild(moveTarget, "TraitRareLayerBack");
            DestroyChild(moveTarget, "TraitRareLayerFront");
            UI_TraitRareLayers oldLayers = moveTarget.GetComponent<UI_TraitRareLayers>();
            if (null != oldLayers) UnityEngine.Object.DestroyImmediate(oldLayers);

            UI_TraitRareLayer back = NewRareLayer("TraitRareLayerBack", moveTarget, _bake);
            back.transform.SetSiblingIndex(0);
            UI_TraitRareLayer front = NewRareLayer("TraitRareLayerFront", moveTarget, _bake);
            UI_TraitRareLayers layers = moveTarget.gameObject.AddComponent<UI_TraitRareLayers>();
            SerializedObject layersSo = new SerializedObject(layers);
            layersSo.FindProperty("back").objectReferenceValue = back;
            layersSo.FindProperty("front").objectReferenceValue = front;
            layersSo.ApplyModifiedPropertiesWithoutUndo();

            so.FindProperty("traitRareLayers").objectReferenceValue = layers;
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, TentUiPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // 공유 층 한 장: 0 크기 사각형(좌표 원점 = 사각형 중심), 합친 머티리얼, 아틀라스 영역, 원형 공개 스텐실 리더
    private static UI_TraitRareLayer NewRareLayer(string _name, Transform _parent, BakeResult _bake)
    {
        RectTransform rt = NewRect(_name, _parent);
        UI_TraitRareLayer layer = rt.gameObject.AddComponent<UI_TraitRareLayer>();
        layer.material = _bake.combinedMaterial;
        layer.raycastTarget = false;
        float w = AtlasWidth;
        float h = AtlasHeight;
        Vector4 haloUv = new Vector4(HaloAtlasX / w, AtlasGutter / h, (HaloAtlasX + AtlasRegionSize) / w, (AtlasGutter + AtlasRegionSize) / h);
        Vector4 softUv = new Vector4(SoftAtlasX / w, AtlasGutter / h, (SoftAtlasX + SoftDotSize) / w, (AtlasGutter + SoftDotSize) / h);
        layer.SetAtlas(_bake.atlas, softUv, haloUv, new Vector2(AtlasRegionSize, AtlasRegionSize));
        AddStencilReader(layer);
        return layer;
    }

    private static Material LoadMaterial(string _name)
    {
        return AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/" + _name + ".mat");
    }

    private static Transform FindDeep(Transform _root, string _name)
    {
        if (_root.name == _name) return _root;

        for (int i = 0; i < _root.childCount; i++)
        {
            Transform found = FindDeep(_root.GetChild(i), _name);
            if (null != found) return found;
        }

        return null;
    }

    private static void DestroyChild(Transform _parent, string _name)
    {
        Transform child = _parent.Find(_name);
        while (null != child)
        {
            UnityEngine.Object.DestroyImmediate(child.gameObject);
            child = _parent.Find(_name);
        }
    }

    private static void DestroyDeep(Transform _root, string _name)
    {
        Transform found = FindDeep(_root, _name);
        while (null != found)
        {
            UnityEngine.Object.DestroyImmediate(found.gameObject);
            found = FindDeep(_root, _name);
        }
    }

    private static RectTransform NewRect(string _name, Transform _parent)
    {
        GameObject go = new GameObject(_name, typeof(RectTransform));
        go.layer = _parent.gameObject.layer;
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(_parent, false);
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = Vector2.zero;
        return rt;
    }

    private static RectTransform NewStretchRect(string _name, Transform _parent)
    {
        RectTransform rt = NewRect(_name, _parent);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        return rt;
    }

    private static void CopyRect(RectTransform _dst, RectTransform _src)
    {
        _dst.anchorMin = _src.anchorMin;
        _dst.anchorMax = _src.anchorMax;
        _dst.pivot = _src.pivot;
        _dst.anchoredPosition = _src.anchoredPosition;
        _dst.sizeDelta = _src.sizeDelta;
        _dst.localScale = _src.localScale;
    }

    private static Image NewImage<T>(string _name, Transform _parent, Sprite _sprite, Material _material) where T : Image
    {
        RectTransform rt = NewRect(_name, _parent);
        Image image = rt.gameObject.AddComponent<T>();
        image.sprite = _sprite;
        image.material = _material;
        image.raycastTarget = false;
        image.color = Color.white;
        if (null != _sprite) rt.sizeDelta = new Vector2(_sprite.rect.width, _sprite.rect.height);
        return image;
    }

    private static Image NewFlashImage(string _name, Transform _parent, Material _material)
    {
        Image image = NewImage<Image>(_name, _parent, null, _material);
        image.enabled = false;
        return image;
    }

    private static UI_LootGlowParticles NewParticles(string _name, Transform _parent, Material _material)
    {
        RectTransform rt = NewStretchRect(_name, _parent);
        UI_LootGlowParticles particles = rt.gameObject.AddComponent<UI_LootGlowParticles>();
        particles.material = _material;
        particles.raycastTarget = false;
        return particles;
    }

    private static UI_TraitSoftQuads NewSoftQuads(string _name, Transform _parent, Material _material, Texture _texture)
    {
        RectTransform rt = NewStretchRect(_name, _parent);
        UI_TraitSoftQuads soft = rt.gameObject.AddComponent<UI_TraitSoftQuads>();
        soft.material = _material;
        soft.raycastTarget = false;
        SerializedObject so = new SerializedObject(soft);
        so.FindProperty("softTexture").objectReferenceValue = _texture;
        so.ApplyModifiedPropertiesWithoutUndo();
        return soft;
    }

    // 원형 공개 연출의 스텐실 리더. 부모 캔버스가 쓴 스텐실 안에서만 그려진다(TentUICircleRevealStencil이 StencilMaterial 사본으로 바꿔 준다).
    private static void AddStencilReader(Graphic _graphic)
    {
        TentUICircleRevealStencil reader = _graphic.GetComponent<TentUICircleRevealStencil>();
        if (null == reader) reader = _graphic.gameObject.AddComponent<TentUICircleRevealStencil>();

        reader.ConfigureAsMaskReader();
    }

    private static void SetObjectArray<T>(SerializedProperty _prop, T[] _values) where T : UnityEngine.Object
    {
        _prop.arraySize = _values.Length;
        for (int i = 0; i < _values.Length; i++)
            _prop.GetArrayElementAtIndex(i).objectReferenceValue = _values[i];
    }

    private static void SetIntArray(SerializedProperty _prop, int[] _values)
    {
        _prop.arraySize = _values.Length;
        for (int i = 0; i < _values.Length; i++)
            _prop.GetArrayElementAtIndex(i).intValue = _values[i];
    }

    private static void EnsureFolder(string _path)
    {
        if (true == AssetDatabase.IsValidFolder(_path)) return;

        string parent = Path.GetDirectoryName(_path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(_path));
    }
}
#endif
