#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Builds the shared roguelike card prefab and its presentation layers.</summary>
public static class RoguelikeCardBuilder
{
    private const string CardDir = "Assets/Graphics/Roguelike/card/";
    private const string ShadowPath = CardDir + "Card_Shadow.png";
    private const string BackPath = CardDir + "Card_Back.png";
    private const string FaceShadowMaterialPath = "Assets/Materials/UI/Roguelike/UI_CardShadowOpacity.mat";
    private const string NewCardDir = "Assets/Graphics/Roguelike/NewCard/";
    private const string EdgeStripPath = CardDir + "Fx_EdgeStrip.png";
    private const string Dot1Path = CardDir + "Fx_Dot1.png";
    private const string Dot2Path = CardDir + "Fx_Dot2.png";
    private const string Bar2Path = CardDir + "Fx_Bar2.png";
    private const string PlusSmallPath = CardDir + "Fx_PlusS.png";
    private const string PlusLargePath = CardDir + "Fx_PlusL.png";
    private const int EdgeStripWidth = 4;
    private const int ParticlePoolSize = 54;
    public const string PrefabPath = "Assets/Prefabs/Roguelike/UI/UI_RoguelikeCard.prefab";

    public const int FrameWidth = 50;
    public const int FrameHeight = 81;
    private const int HoverLift = UI_RoguelikeCard.HoverLiftPixels;
    private const int ShadowWidth = 40;
    private const int ShadowHeight = 5;

    public const float PixelArtPixelsPerUnit = 32f;

    [MenuItem("LumberBoy/UI/Build Roguelike Card")]
    public static void Build()
    {
        Sprite activeBase = LoadSprite(NewCardDir + "Card_Base_Active.png");
        Sprite passiveBase = LoadSprite(NewCardDir + "Card_Base_Passive.png");
        Sprite prismBase = LoadSprite(NewCardDir + "Card_Base_Prism.png");
        Sprite rubyBase = LoadSprite(NewCardDir + "Card_Base_Ruby.png");
        Sprite labelShadow = LoadSprite(NewCardDir + "Card_Label_Shadow.png");
        Sprite normalLabel = LoadSprite(NewCardDir + "Card_Label_Normal.png");
        Sprite maxLabel = LoadSprite(NewCardDir + "Card_Label_Max.png");
        Sprite picture = LoadSprite(NewCardDir + "Card_Picture_Default.png");
        Sprite pictureShadow = LoadSprite(NewCardDir + "Card_Picture_Default_Shadow.png");
        Sprite maxLevel = LoadSprite(NewCardDir + "Card_Level_M.png");
        Sprite[] levels = new Sprite[10];
        for (int i = 0; i < levels.Length; i++)
        {
            levels[i] = LoadSprite(NewCardDir + $"Card_Level_{i + 1:00}.png");
        }

        Sprite back = LoadSprite(BackPath);
        if (null == activeBase || null == passiveBase || null == prismBase || null == rubyBase ||
            null == labelShadow || null == normalLabel || null == maxLabel || null == picture ||
            null == pictureShadow || null == maxLevel || null == back || System.Array.IndexOf(levels, null) >= 0)
        {
            Debug.LogError("[RoguelikeCardBuilder] Missing card sprites.");
            return;
        }

        Material faceShadowMaterial = AssetDatabase.LoadAssetAtPath<Material>(FaceShadowMaterialPath);
        if (null == faceShadowMaterial)
        {
            Debug.LogError("[RoguelikeCardBuilder] Missing card face shadow material.");
            return;
        }

        Sprite shadow = EnsureSpriteFromPixels(ShadowPath, BuildShadowPixels(ShadowWidth, ShadowHeight), ShadowWidth, ShadowHeight);
        Sprite edgeStrip = EnsureSpriteFromPixels(EdgeStripPath, BuildEdgeStripPixels(EdgeStripWidth, FrameHeight - 4), EdgeStripWidth, FrameHeight - 4);
        Sprite dot1 = EnsureSpriteFromPixels(Dot1Path, BuildFilledPixels(1, 1), 1, 1);
        Sprite dot2 = EnsureSpriteFromPixels(Dot2Path, BuildFilledPixels(2, 2), 2, 2);
        Sprite bar2 = EnsureSpriteFromPixels(Bar2Path, BuildFilledPixels(2, 1), 2, 1);
        Sprite plusSmall = EnsureSpriteFromPixels(PlusSmallPath, BuildPlusPixels(3), 3, 3);
        Sprite plusLarge = EnsureSpriteFromPixels(PlusLargePath, BuildPlusPixels(5), 5, 5);

        GameObject root = new GameObject("UI_RoguelikeCard", typeof(RectTransform));
        root.layer = LayerMask.NameToLayer("UI");
        RectTransform rootRect = (RectTransform)root.transform;
        rootRect.sizeDelta = new Vector2(FrameWidth, FrameHeight);

        Image hitBox = CreateImage("HitBox", rootRect, null, Vector2Int.zero, new Vector2(FrameWidth, FrameHeight + HoverLift));
        hitBox.color = new Color(1f, 1f, 1f, 0f);
        hitBox.raycastTarget = true;

        // 그림자: 카드 아래(Visual보다 먼저 그려진다). 카드 아래 가장자리에 2px 걸치게 놓고, 투명도는 스크립트가 정한다.
        Image shadowImage = CreateImage("Shadow", rootRect, shadow, new Vector2Int((FrameWidth - ShadowWidth) / 2, -3), shadow.rect.size);
        shadowImage.color = new Color(0f, 0f, 0f, 0.35f);

        RectTransform visual = CreateRect("Visual", rootRect, Vector2Int.zero, new Vector2(FrameWidth, FrameHeight));

        // 피벗이 가운데 아래라 폭 스케일이 가운데를 기준으로 줄어든다. 앵커는 왼쪽 아래, 위치는 폭의 절반.
        RectTransform flipRoot = CreateRect("FlipRoot", visual, new Vector2Int(FrameWidth / 2, 0), new Vector2(FrameWidth, FrameHeight));
        flipRoot.pivot = new Vector2(0.5f, 0f);

        int faceSize = UI_RoguelikeCard.FaceSize;
        Vector2Int canvasPosition = new Vector2Int((FrameWidth - faceSize) / 2, (FrameHeight - faceSize) / 2);
        Vector2 canvasSize = new Vector2(faceSize, faceSize);
        Image frameImage = CreateImage("Card_Base", flipRoot, activeBase, canvasPosition, canvasSize);
        Image pictureShadowImage = CreateImage("Card_Picture_Shadow", flipRoot, pictureShadow, canvasPosition, canvasSize);
        Image pictureImage = CreateImage("Card_Picture", flipRoot, picture, canvasPosition, canvasSize);
        Image labelShadowImage = CreateImage("Card_Label_Shadow", flipRoot, labelShadow, canvasPosition, canvasSize);
        pictureShadowImage.material = faceShadowMaterial;
        labelShadowImage.material = faceShadowMaterial;
        Image labelImage = CreateImage("Card_Label", flipRoot, normalLabel, canvasPosition, canvasSize);
        Image levelImage = CreateImage("Card_Level", flipRoot, levels[0], canvasPosition, canvasSize);

        Image flashImage = CreateImage("Flash", flipRoot, activeBase, canvasPosition, canvasSize);
        flashImage.color = new Color(1f, 1f, 1f, 0f);
        flashImage.enabled = false;

        // 옆면(카드 두께): FlipRoot 밖(폭이 줄어도 4px 그대로)에서 가운데에 놓는다. 앞면 테두리 색을 그대로 쓰므로 색은 흰색(틴트 없음)으로 두고 알파만 바꾼다.
        // 프레임 모서리 밖으로 나가지 않게 위아래를 2px씩 안쪽으로.
        Image edgeLineImage = CreateImage("EdgeLine", visual, edgeStrip, new Vector2Int(FrameWidth / 2 - EdgeStripWidth / 2, 2), edgeStrip.rect.size);
        edgeLineImage.color = new Color(1f, 1f, 1f, 0f);
        edgeLineImage.enabled = false;

        UI_RoguelikeCardAura aura = CreateAura("Aura", visual);

        // 입자 이펙트: 카드 맨 위. 입자 풀. 위치와 크기는 스크립트가 정한다.
        RectTransform fxRect = CreateRect("Fx", rootRect, Vector2Int.zero, new Vector2(FrameWidth, FrameHeight));
        Image[] particleImages = new Image[ParticlePoolSize];
        for (int i = 0; i < ParticlePoolSize; i++)
        {
            particleImages[i] = CreateImage("Particle_" + i, fxRect, dot1, Vector2Int.zero, dot1.rect.size);
            particleImages[i].enabled = false;
        }

        UI_RoguelikePixelFx pixelFx = fxRect.gameObject.AddComponent<UI_RoguelikePixelFx>();
        SerializedObject fxSo = new SerializedObject(pixelFx);
        fxSo.FindProperty("dot1Sprite").objectReferenceValue = dot1;
        fxSo.FindProperty("dot2Sprite").objectReferenceValue = dot2;
        fxSo.FindProperty("bar2Sprite").objectReferenceValue = bar2;
        fxSo.FindProperty("plusSmallSprite").objectReferenceValue = plusSmall;
        fxSo.FindProperty("plusLargeSprite").objectReferenceValue = plusLarge;

        SerializedProperty particleProperty = fxSo.FindProperty("particleImages");
        particleProperty.arraySize = particleImages.Length;
        for (int i = 0; i < particleImages.Length; i++) particleProperty.GetArrayElementAtIndex(i).objectReferenceValue = particleImages[i];


        fxSo.ApplyModifiedPropertiesWithoutUndo();

        UI_RoguelikeCard card = root.AddComponent<UI_RoguelikeCard>();
        SerializedObject so = new SerializedObject(card);
        so.FindProperty("visual").objectReferenceValue = visual;
        so.FindProperty("flipRoot").objectReferenceValue = flipRoot;
        so.FindProperty("frameImage").objectReferenceValue = frameImage;
        so.FindProperty("labelShadowImage").objectReferenceValue = labelShadowImage;
        so.FindProperty("labelImage").objectReferenceValue = labelImage;
        so.FindProperty("pictureImage").objectReferenceValue = pictureImage;
        so.FindProperty("pictureShadowImage").objectReferenceValue = pictureShadowImage;
        so.FindProperty("defaultPicture").objectReferenceValue = picture;
        so.FindProperty("defaultPictureShadow").objectReferenceValue = pictureShadow;
        so.FindProperty("levelImage").objectReferenceValue = levelImage;
        so.FindProperty("shadowImage").objectReferenceValue = shadowImage;
        so.FindProperty("flashImage").objectReferenceValue = flashImage;
        so.FindProperty("edgeLineImage").objectReferenceValue = edgeLineImage;
        so.FindProperty("pixelFx").objectReferenceValue = pixelFx;
        so.FindProperty("aura").objectReferenceValue = aura;

        so.FindProperty("activeBase").objectReferenceValue = activeBase;
        so.FindProperty("passiveBase").objectReferenceValue = passiveBase;
        so.FindProperty("prismBase").objectReferenceValue = prismBase;
        so.FindProperty("rubyBase").objectReferenceValue = rubyBase;
        so.FindProperty("normalLabel").objectReferenceValue = normalLabel;
        so.FindProperty("maxLabel").objectReferenceValue = maxLabel;
        so.FindProperty("backSprite").objectReferenceValue = back;

        SerializedProperty levelSprites = so.FindProperty("levelSprites");
        levelSprites.arraySize = levels.Length;
        for (int i = 0; i < levels.Length; i++) levelSprites.GetArrayElementAtIndex(i).objectReferenceValue = levels[i];
        so.FindProperty("maxLevelSprite").objectReferenceValue = maxLevel;

        so.ApplyModifiedPropertiesWithoutUndo();

        // 미리보기용: 레벨 I 위치를 스크립트와 같은 규칙으로 맞춰 둔다.
        card.SetCard(ECardKind.Active, ECardDisplayGrade.Bronze, 1, CardDefinitionSO.ActiveMaxLevel);

        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        UnityEngine.Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        Debug.Log("[RoguelikeCardBuilder] 완료: " + PrefabPath);
    }

    /// <summary>납작한 타원 그림자 픽셀(불투명 검정. 실제 투명도는 Image 색의 알파로 정한다).</summary>
    private static Color32[] BuildShadowPixels(int _w, int _h)
    {
        Color32[] pixels = new Color32[_w * _h];
        float cx = (_w - 1) * 0.5f;
        float cy = (_h - 1) * 0.5f;
        float rx = _w * 0.5f;
        float ry = _h * 0.5f;

        for (int y = 0; y < _h; y++)
        {
            for (int x = 0; x < _w; x++)
            {
                float nx = (x - cx) / rx;
                float ny = (y - cy) / ry;
                if (nx * nx + ny * ny <= 1f) pixels[y * _w + x] = new Color32(0, 0, 0, 255);
            }
        }

        return pixels;
    }

    private static UI_RoguelikeCardAura CreateAura(string _name, RectTransform _parent)
    {
        RectTransform rect = CreateRect(_name, _parent, Vector2Int.zero, new Vector2(FrameWidth, FrameHeight));
        UI_RoguelikeCardAura aura = rect.gameObject.AddComponent<UI_RoguelikeCardAura>();
        aura.raycastTarget = false;

        return aura;
    }

    /// <summary>_w x _h 불투명 흰색 사각형(1px·2px 입자, 2x1 줄기). 색은 스크립트가 틴트로 정한다.</summary>
    private static Color32[] BuildFilledPixels(int _w, int _h)
    {
        Color32[] pixels = new Color32[_w * _h];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 255);
        return pixels;
    }

    /// <summary>십자(+) 모양 반짝. 가운데 100%, 팔은 중심에서 멀어질수록 78% → 63% 로 어두워 입체감을 준다(틴트와 곱해진다).</summary>
    private static Color32[] BuildPlusPixels(int _size)
    {
        Color32[] pixels = new Color32[_size * _size];
        int c = _size / 2;

        for (int i = 0; i < _size; i++)
        {
            int distance = Mathf.Abs(i - c);
            byte value = (byte)(0 == distance ? 255 : (1 == distance ? 199 : 160));
            pixels[c * _size + i] = new Color32(value, value, value, 255);
            pixels[i * _size + c] = new Color32(value, value, value, 255);
        }

        return pixels;
    }

    /// <summary>
    /// 카드 옆면(두께). 앞면 프레임의 3px 테두리 링 색 그대로 어두운 갈색(#663931) - 밝은 갈색(#8f563b) - 밝은 갈색 - 어두운 갈색으로 가로 4px,
    /// 위아래 끝은 프레임의 가장 밝은 하이라이트색(#ca8f73)이고 모서리 한 칸은 둥글게 비운다.
    /// </summary>
    private static Color32[] BuildEdgeStripPixels(int _w, int _h)
    {
        Color32 dark = new Color32(0x66, 0x39, 0x31, 255);
        Color32 mid = new Color32(0x8f, 0x56, 0x3b, 255);
        Color32 light = new Color32(0xca, 0x8f, 0x73, 255);
        Color32[] pixels = new Color32[_w * _h];

        for (int y = 0; y < _h; y++)
        {
            bool bEnd = 0 == y || _h - 1 == y;
            bool bNearEnd = 1 == y || _h - 2 == y;

            for (int x = 0; x < _w; x++)
            {
                bool bSide = 0 == x || _w - 1 == x;
                Color32 c = bSide ? dark : mid;

                if (bEnd)
                {
                    if (bSide) continue;
                    c = light;
                }
                else if (bNearEnd)
                {
                    c = bSide ? mid : light;
                }

                pixels[y * _w + x] = c;
            }
        }

        return pixels;
    }

    /// <summary>
    /// 픽셀 배열(아래에서 위 순서)로 PNG를 만들고 픽셀 아트 규칙(PixelArtPixelsPerUnit, Point 필터, 비압축, Single + Full Rect)으로 가져와 스프라이트를 돌려준다.
    /// 가로 세로가 홀수인 축은 투명 1px을 오른쪽 열 / 위쪽 행에 붙여 짝수로 만든다(PadToEven). 그림은 그대로고 스프라이트 왼쪽 아래가 기준이라 붙은 줄은 오른쪽 · 위로만 자란다.
    /// 같은 경로에 이미 파일이 있으면 덮어쓰지 않는다 - 디자인 이미지로 바꿀 때는 같은 이름으로 교체하면 된다.
    /// _pixelsPerUnit은 9-슬라이스로 쓰는 그림이 캔버스의 Reference Pixels Per Unit과 같아야 테두리가 원래 픽셀 크기로 그려진다(다르면 테두리가 그 비율만큼 줄거나 는다).
    /// </summary>
    public static Sprite EnsureSpriteFromPixels(string _path, Color32[] _pixels, int _w, int _h, float _pixelsPerUnit = PixelArtPixelsPerUnit)
    {
        if (false == System.IO.File.Exists(_path))
        {
            Color32[] evenPixels = PadToEven(_pixels, _w, _h, out int evenWidth, out int evenHeight);

            Texture2D tex = new Texture2D(evenWidth, evenHeight, TextureFormat.RGBA32, false);
            tex.SetPixels32(evenPixels);
            tex.Apply();
            System.IO.File.WriteAllBytes(_path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(_path, ImportAssetOptions.ForceSynchronousImport);

            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(_path);
            ApplyPixelArtImportSettings(importer, _pixelsPerUnit);
            importer.SaveAndReimport();
        }

        return LoadSprite(_path);
    }

    /// <summary>
    /// 홀수인 축에만 투명 1px을 붙여 짝수로 만든다(가로는 오른쪽 열, 세로는 위쪽 행. 배열은 아래에서 위 순서라 위쪽 행은 맨 끝 줄). 원래 픽셀은 바꾸지 않는다.
    /// 이미 짝수면 같은 배열을 그대로 돌려준다.
    /// </summary>
    public static Color32[] PadToEven(Color32[] _pixels, int _w, int _h, out int _evenWidth, out int _evenHeight)
    {
        _evenWidth = _w + (_w & 1);
        _evenHeight = _h + (_h & 1);
        if (_evenWidth == _w && _evenHeight == _h) return _pixels;

        Color32[] padded = new Color32[_evenWidth * _evenHeight];
        for (int y = 0; y < _h; y++)
        {
            for (int x = 0; x < _w; x++) padded[y * _evenWidth + x] = _pixels[y * _w + x];
        }

        return padded;
    }

    /// <summary>픽셀 아트 텍스처의 임포트 설정(사용자가 정한 값)을 _importer에 넣는다. 호출한 쪽이 SaveAndReimport를 부른다.</summary>
    public static void ApplyPixelArtImportSettings(TextureImporter _importer, float _pixelsPerUnit)
    {
        _importer.textureType = TextureImporterType.Sprite;
        _importer.spriteImportMode = SpriteImportMode.Single;
        _importer.spritePixelsPerUnit = _pixelsPerUnit;
        _importer.filterMode = FilterMode.Point;
        _importer.wrapMode = TextureWrapMode.Clamp;
        _importer.mipmapEnabled = false;
        _importer.maxTextureSize = 2048;
        _importer.textureCompression = TextureImporterCompression.Uncompressed;
        _importer.alphaIsTransparency = true;

        TextureImporterSettings settings = new TextureImporterSettings();
        _importer.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        settings.spriteExtrude = 1;
        settings.spriteAlignment = (int)SpriteAlignment.Center;
        settings.spritePivot = new Vector2(0.5f, 0.5f);
        settings.spriteGenerateFallbackPhysicsShape = true;
        _importer.SetTextureSettings(settings);
    }

    /// <summary>임포트 설정이 픽셀 아트 규칙(Single, Point, 밉맵 끔, 압축 없음, 알파 투명, PPU, Full Rect)과 같은지. 사용자가 바꾼 설정을 되돌리지 않도록 이 조건을 만족하면 건드리지 않는다.</summary>
    public static bool IsPixelArtImportOk(TextureImporter _importer, float _pixelsPerUnit)
    {
        TextureImporterSettings settings = new TextureImporterSettings();
        _importer.ReadTextureSettings(settings);

        return TextureImporterType.Sprite == _importer.textureType && SpriteImportMode.Single == _importer.spriteImportMode
            && FilterMode.Point == _importer.filterMode && false == _importer.mipmapEnabled
            && TextureImporterCompression.Uncompressed == _importer.textureCompression && true == _importer.alphaIsTransparency
            && Mathf.Approximately(_pixelsPerUnit, _importer.spritePixelsPerUnit) && SpriteMeshType.FullRect == settings.spriteMeshType;
    }

    /// <summary>경로의 첫 번째 스프라이트(Multiple이면 잘린 첫 조각, Single이면 본체).</summary>
    public static Sprite LoadSprite(string _path)
    {
        UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(_path);
        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is Sprite sprite) return sprite;
        }

        return null;
    }

    /// <summary>이름이 _name인 스프라이트(Multiple 시트의 조각).</summary>
    public static Sprite LoadSprite(string _path, string _name)
    {
        UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(_path);
        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is Sprite sprite && sprite.name == _name) return sprite;
        }

        return null;
    }

    /// <summary>앵커·피벗이 왼쪽 아래(0, 0)인 자식 RectTransform. 위치는 부모 왼쪽 아래 기준 정수 픽셀.</summary>
    public static RectTransform CreateRect(string _name, RectTransform _parent, Vector2Int _position, Vector2 _size)
    {
        GameObject go = new GameObject(_name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");

        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(_parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.zero;
        rect.pivot = Vector2.zero;
        rect.sizeDelta = _size;
        rect.anchoredPosition = _position;
        return rect;
    }

    public static Image CreateImage(string _name, RectTransform _parent, Sprite _sprite, Vector2Int _position, Vector2 _size)
    {
        RectTransform rect = CreateRect(_name, _parent, _position, _size);
        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = _sprite;
        image.type = Image.Type.Simple;
        image.preserveAspect = false;
        image.raycastTarget = false;
        return image;
    }
}
#endif
