using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 옵션 미리보기 창의 텍스처를 시안 재료(촬영 PNG)에서 만듭니다. 아트가 바뀌면 시안 폴더의 img를 다시 만든 뒤 실행합니다.
/// - 모닥불 300장: 색 번호를 8×8 조각으로 나눠 같은 조각은 한 번만 저장(FireTiles) + 조각 번호 지도(FireMap) + 색표
/// - 블룸 층: 색 번호(RG16) + 색표
/// - 나머지: 압축 없는 그대로의 그림
/// - 색보정 표의 재료(대비·명암 색·채도 곡선까지 계산한 값, 1·3스테이지): Grade.bytes
/// - 별 연결고리 장면: 바탕 270장(별 연결고리 곁에 모닥불, 모닥불과 같은 조각 방식) + 연결고리 메쉬(프리팹으로 만든 것)
/// </summary>
public static class OptionPreviewTextureBuilder
{
    private const string SourceRoot = "Docs/Roguelike/_Work/OptionPreviewMockup/";
    private const string OutputRoot = "Assets/Resources/OptionPreview/";
    private const int LutSize = 32;
    // 모닥불 시트: 프레임 116×192, 20열×15행. 조각 크기와 가로 조각 수는 셰이더의 값과 같아야 한다.
    private const int FireFrameWidth = 116;
    private const int FireFrameHeight = 192;
    private const int FireColumns = 20;
    private const int FireRows = 15;
    // 별 연결고리 바탕: 9초(초당 30장). 프레임 크기와 가로 장 수는 모닥불과 같다.
    private const int StarRows = 14;
    private const int StarFrames = 270;
    private const string LinePrefabPath = "Assets/Prefabs/VFX/Constellation/VFX_ConstellationDottedLine.prefab";
    private const string StarProfilePath = "Assets/Prefabs/Objects/Camera/Camera/Stage3 Grading Profile.asset";
    // 촬영한 창 한가운데의 월드 좌표
    private const float StarCenterX = 27.4375f;
    private const float StarCenterY = 31f;
    private const int TileSize = 8;
    private const int FrameTilesX = (FireFrameWidth + TileSize - 1) / TileSize;     // 15 (남는 4칸은 번호 0)
    private const int FrameTilesY = FireFrameHeight / TileSize;                     // 24
    private const int TileAtlasColumns = 128;

    [Serializable]
    private class Meta
    {
        public MetaEntry b;
        public MetaEntry s;     // 별 연결고리 바탕
    }

    [Serializable]
    private class MetaEntry
    {
        public float m;     // 블룸 층의 최댓값(선형)
        public float mc;    // 크로스헤어 블룸 층의 최댓값(선형)
        // s에서는 m이 밝은 색(1 초과)을 나눈 배율
    }

    [MenuItem("Tools/Option Preview/Rebuild Textures")]
    public static void Build()
    {
        if (false == Directory.Exists(SourceRoot + "img"))
        {
            Debug.LogError("[OptionPreview] 시안 재료 폴더가 없습니다: " + SourceRoot + "img");
            return;
        }
        Directory.CreateDirectory(OutputRoot);

        BuildFireTiles("fx_b", "FireTiles", "FireMap", "FirePalette", FireRows, FireColumns * FireRows, null, null);
        BuildFireTiles("star_fx", "StarTiles", "StarMap", "StarPalette", StarRows, StarFrames, "star_above", "StarAbove");
        BuildStarLine();
        BuildIndexed("glow_b", "GlowIndex", "GlowPalette");

        Copy("base_b", "FireBase", true, FilterMode.Point);
        Copy("base_c", "CrossBase", true, FilterMode.Point);
        // 시안은 크로스헤어 모양 값도 sRGB로 읽는다. 같은 모습이 되도록 그대로 따른다.
        Copy("cross", "CrossMask", true, FilterMode.Point);
        Copy("glow_c", "CrossGlow", true, FilterMode.Bilinear);
        // 강조 장면은 sRGB 값 그대로 겹쳐야 해서 선형 변환 없이 읽는다.
        BuildAtlas("Highlight", "hl_ground", "hl_char", "hl_char1", "hl_tree");
        BuildGrade();

        AssetDatabase.Refresh();
        Debug.Log("[OptionPreview] 텍스처를 다시 만들었습니다: " + OutputRoot);
    }

    private static Texture2D Load(string _name)
    {
        return LoadFile(SourceRoot + "img/" + _name + ".png");
    }

    private static Texture2D LoadFile(string _path)
    {
        Texture2D _texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        _texture.LoadImage(File.ReadAllBytes(_path));
        return _texture;
    }

    private static void Copy(string _source, string _name, bool _isSrgb, FilterMode _filter)
    {
        File.Copy(SourceRoot + "img/" + _source + ".png", OutputRoot + _name + ".png", true);
        Import(_name, _isSrgb, _filter, TextureImporterFormat.RGBA32);
    }

    private static void Save(Color32[] _pixels, int _width, int _height, string _name)
    {
        Texture2D _texture = new Texture2D(_width, _height, TextureFormat.RGBA32, false);
        _texture.SetPixels32(_pixels);
        File.WriteAllBytes(OutputRoot + _name + ".png", _texture.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(_texture);
    }

    private static void BuildIndexed(string _source, string _indexName, string _paletteName)
    {
        if (false == TryBuildCodes(_source, _paletteName, null, null, out Color32[] _indices, out int _width, out int _height)) return;

        Save(_indices, _width, _height, _indexName);
        Import(_indexName, false, FilterMode.Point, TextureImporterFormat.RG16);
    }

    // 좌표는 셰이더처럼 위에서 아래로 센다. 픽셀 배열은 아래 줄부터라 읽고 쓸 때 뒤집는다.
    private static void BuildFireTiles(string _source, string _tilesName, string _mapName, string _paletteName, int _rows, int _frames,
        string _aboveSource, string _abovePaletteName)
    {
        if (false == TryBuildCodes(_source, _paletteName, _aboveSource, _abovePaletteName, out Color32[] _codes, out int _width, out int _height)) return;

        if (FireFrameWidth * FireColumns != _width || FireFrameHeight * _rows != _height)
        {
            Debug.LogError($"[OptionPreview] {_source}의 크기가 {_width}x{_height}라 프레임으로 나눌 수 없습니다.");
            return;
        }

        int _mapWidth = FrameTilesX * FireColumns;
        int _mapHeight = FrameTilesY * _rows;
        Color32[] _map = new Color32[_mapWidth * _mapHeight];
        Dictionary<string, int> _lookup = new Dictionary<string, int>(32768);
        List<string> _tiles = new List<string>(32768);
        char[] _buffer = new char[TileSize * TileSize];     // 칸마다 색 번호 하나
        for (int _my = 0; _mapHeight > _my; _my++)
        {
            for (int _mx = 0; _mapWidth > _mx; _mx++)
            {
                // 마지막 줄의 남는 칸은 첫 조각을 가리킨다(조각 수에 더하지 않는다).
                if (_frames <= ((_my / FrameTilesY) * FireColumns) + (_mx / FrameTilesX))
                {
                    _map[((_mapHeight - 1 - _my) * _mapWidth) + _mx] = Encode(0);
                    continue;
                }

                int _left = ((_mx / FrameTilesX) * FireFrameWidth) + ((_mx % FrameTilesX) * TileSize);
                int _top = ((_my / FrameTilesY) * FireFrameHeight) + ((_my % FrameTilesY) * TileSize);
                for (int y = 0; TileSize > y; y++)
                {
                    for (int x = 0; TileSize > x; x++)
                    {
                        bool _isInside = FireFrameWidth > ((_mx % FrameTilesX) * TileSize) + x;
                        _buffer[(y * TileSize) + x] = (true == _isInside)
                            ? (char)Decode(_codes[((_height - 1 - (_top + y)) * _width) + _left + x])
                            : (char)0;
                    }
                }

                string _key = new string(_buffer);
                if (false == _lookup.TryGetValue(_key, out int _index))
                {
                    _index = _tiles.Count;
                    _lookup.Add(_key, _index);
                    _tiles.Add(_key);
                }
                _map[((_mapHeight - 1 - _my) * _mapWidth) + _mx] = Encode(_index);
            }
        }

        if (65536 < _tiles.Count)
        {
            Debug.LogError($"[OptionPreview] {_source}의 조각이 {_tiles.Count}개라 조각 번호로 나눌 수 없습니다.");
            return;
        }

        int _atlasWidth = TileAtlasColumns * TileSize;
        int _atlasHeight = ((_tiles.Count + TileAtlasColumns - 1) / TileAtlasColumns) * TileSize;
        Color32[] _atlas = new Color32[_atlasWidth * _atlasHeight];
        for (int i = 0; _atlas.Length > i; i++) _atlas[i] = Encode(0);
        for (int i = 0; _tiles.Count > i; i++)
        {
            int _left = (i % TileAtlasColumns) * TileSize;
            int _top = (i / TileAtlasColumns) * TileSize;
            for (int y = 0; TileSize > y; y++)
            {
                for (int x = 0; TileSize > x; x++)
                {
                    _atlas[((_atlasHeight - 1 - (_top + y)) * _atlasWidth) + _left + x] = Encode(_tiles[i][(y * TileSize) + x]);
                }
            }
        }

        Save(_atlas, _atlasWidth, _atlasHeight, _tilesName);
        Save(_map, _mapWidth, _mapHeight, _mapName);
        Import(_tilesName, false, FilterMode.Point, TextureImporterFormat.RG16);
        Import(_mapName, false, FilterMode.Point, TextureImporterFormat.RG16);
        Debug.Log($"[OptionPreview] {_source}: 조각 {_tiles.Count}개");
        VerifyFireTiles(_codes, _width, _height, _tilesName, _mapName, _frames);
    }

    // 저장한 지도와 조각으로 시트를 다시 조립해 원본 색 번호와 모두 같은지 확인한다.
    private static void VerifyFireTiles(Color32[] _codes, int _width, int _height, string _tilesName, string _mapName, int _frames)
    {
        Texture2D _tiles = LoadFile(OutputRoot + _tilesName + ".png");
        Texture2D _map = LoadFile(OutputRoot + _mapName + ".png");
        Color32[] _tilePixels = _tiles.GetPixels32();
        Color32[] _mapPixels = _map.GetPixels32();
        int _different = 0;
        for (int y = 0; _height > y; y++)
        {
            for (int x = 0; _width > x; x++)
            {
                int _frameX = x % FireFrameWidth;
                int _frameY = y % FireFrameHeight;
                if (_frames <= ((y / FireFrameHeight) * FireColumns) + (x / FireFrameWidth)) continue;
                int _mx = ((x / FireFrameWidth) * FrameTilesX) + (_frameX / TileSize);
                int _my = ((y / FireFrameHeight) * FrameTilesY) + (_frameY / TileSize);
                int _index = Decode(_mapPixels[((_map.height - 1 - _my) * _map.width) + _mx]);
                int _tx = ((_index % TileAtlasColumns) * TileSize) + (_frameX % TileSize);
                int _ty = ((_index / TileAtlasColumns) * TileSize) + (_frameY % TileSize);
                if (Decode(_tilePixels[((_tiles.height - 1 - _ty) * _tiles.width) + _tx]) != Decode(_codes[((_height - 1 - y) * _width) + x])) _different++;
            }
        }
        UnityEngine.Object.DestroyImmediate(_tiles);
        UnityEngine.Object.DestroyImmediate(_map);

        if (0 < _different) Debug.LogError($"[OptionPreview] 조각을 다시 조립한 결과가 원본과 {_different}칸 다릅니다.");
        else Debug.Log($"[OptionPreview] 조각 재조립 검사 통과: {_width * _height}칸 모두 같음");
    }

    private static Color32 Encode(int _index)
    {
        return new Color32((byte)(_index & 255), (byte)(_index >> 8), 0, 255);
    }

    private static int Decode(Color32 _code)
    {
        return _code.r | (_code.g << 8);
    }

    // 색이 65536가지를 넘지 않는 그림을 색 번호(R: 낮은 8비트, G: 높은 8비트)와 색표(가로 256)로 나눈다. 색표는 여기서 저장한다.
    // _aboveSource가 있으면 같은 자리의 두 색을 한 짝으로 세고, 번호가 같은 색표를 하나 더 저장한다.
    private static bool TryBuildCodes(string _source, string _paletteName, string _aboveSource, string _abovePaletteName,
        out Color32[] _codes, out int _width, out int _height)
    {
        Texture2D _texture = Load(_source);
        Color32[] _pixels = _texture.GetPixels32();
        _width = _texture.width;
        _height = _texture.height;
        UnityEngine.Object.DestroyImmediate(_texture);
        Color32[] _abovePixels = null;
        if (null != _aboveSource)
        {
            Texture2D _aboveTexture = Load(_aboveSource);
            _abovePixels = _aboveTexture.GetPixels32();
            UnityEngine.Object.DestroyImmediate(_aboveTexture);
        }
        Color32[] _indices = new Color32[_pixels.Length];
        Dictionary<long, int> _lookup = new Dictionary<long, int>(32768);
        List<Color32> _palette = new List<Color32>(32768);
        List<Color32> _abovePalette = new List<Color32>(32768);
        for (int i = 0; _pixels.Length > i; i++)
        {
            Color32 _color = _pixels[i];
            Color32 _above = (null != _abovePixels) ? _abovePixels[i] : default;
            long _key = (uint)(_color.r | (_color.g << 8) | (_color.b << 16) | (_color.a << 24))
                | ((long)(_above.r | (_above.g << 8) | (_above.b << 16)) << 32);
            if (false == _lookup.TryGetValue(_key, out int _index))
            {
                _index = _palette.Count;
                _lookup.Add(_key, _index);
                _palette.Add(_color);
                _abovePalette.Add(_above);
            }
            _indices[i] = Encode(_index);
        }

        _codes = _indices;

        if (65536 < _palette.Count)
        {
            Debug.LogError($"[OptionPreview] {_source}의 색이 {_palette.Count}가지라 색 번호로 나눌 수 없습니다.");
            return false;
        }

        int _rows = (_palette.Count + 255) / 256;
        Color32[] _table = new Color32[256 * _rows];
        _palette.CopyTo(_table);

        Save(_table, 256, _rows, _paletteName);
        Import(_paletteName, true, FilterMode.Point, TextureImporterFormat.RGBA32);
        if (null != _abovePixels)
        {
            _abovePalette.CopyTo(_table);
            Save(_table, 256, _rows, _abovePaletteName);
            Import(_abovePaletteName, true, FilterMode.Point, TextureImporterFormat.RGBA32);
        }
        Debug.Log($"[OptionPreview] {_source}: 색 {_palette.Count}가지");
        return true;
    }

    private static void BuildAtlas(string _name, params string[] _sources)
    {
        Color32[] _atlas = null;
        int _width = 0;
        int _height = 0;
        for (int i = 0; _sources.Length > i; i++)
        {
            Texture2D _texture = Load(_sources[i]);
            if (null == _atlas)
            {
                _width = _texture.width;
                _height = _texture.height;
                _atlas = new Color32[_width * _sources.Length * _height];
            }
            Color32[] _pixels = _texture.GetPixels32();
            for (int y = 0; _height > y; y++)
            {
                Array.Copy(_pixels, y * _width, _atlas, (y * _width * _sources.Length) + (i * _width), _width);
            }
            UnityEngine.Object.DestroyImmediate(_texture);
        }

        Save(_atlas, _width * _sources.Length, _height, _name);
        Import(_name, false, FilterMode.Point, TextureImporterFormat.RGBA32);
    }

    private static void Import(string _name, bool _isSrgb, FilterMode _filter, TextureImporterFormat _format)
    {
        string _path = OutputRoot + _name + ".png";
        AssetDatabase.ImportAsset(_path);
        TextureImporter _importer = (TextureImporter)AssetImporter.GetAtPath(_path);
        _importer.textureType = TextureImporterType.Default;
        _importer.sRGBTexture = _isSrgb;
        _importer.alphaSource = TextureImporterAlphaSource.FromInput;
        _importer.alphaIsTransparency = false;
        _importer.mipmapEnabled = false;
        _importer.isReadable = false;
        _importer.npotScale = TextureImporterNPOTScale.None;
        _importer.filterMode = _filter;
        _importer.wrapMode = TextureWrapMode.Clamp;
        _importer.maxTextureSize = 4096;
        _importer.textureCompression = TextureImporterCompression.Uncompressed;

        TextureImporterPlatformSettings _settings = _importer.GetDefaultPlatformTextureSettings();
        _settings.maxTextureSize = 4096;
        _settings.format = _format;
        _settings.textureCompression = TextureImporterCompression.Uncompressed;
        _importer.SetPlatformTextureSettings(_settings);
        _importer.SaveAndReimport();
    }

    // 연결고리는 게임 프리팹이 만드는 메쉬를 그대로 창의 아트 픽셀 좌표(왼쪽 위 0, 아래가 +)로 옮겨 저장한다.
    private static void BuildStarLine()
    {
        string[] _lines = File.ReadAllLines(SourceRoot + "img/star_nodes.txt");
        List<ConstellationNode> _nodes = new List<ConstellationNode>(_lines.Length);
        foreach (string _line in _lines)
        {
            string[] _values = _line.Split(' ');
            if (2 > _values.Length) continue;

            Vector3 _position = new Vector3(float.Parse(_values[0], CultureInfo.InvariantCulture), float.Parse(_values[1], CultureInfo.InvariantCulture), 0f);
            _nodes.Add(new ConstellationNode(_position, false));
        }

        UnityEngine.SceneManagement.Scene _scene = EditorSceneManager.NewPreviewScene();
        try
        {
            GameObject _prefab = AssetDatabase.LoadAssetAtPath<GameObject>(LinePrefabPath);
            GameObject _instance = (GameObject)PrefabUtility.InstantiatePrefab(_prefab, _scene);
            _instance.GetComponent<ConstellationDottedLine>().SetNodes(_nodes, true);
            Mesh _source = _instance.GetComponent<MeshFilter>().sharedMesh;

            List<Vector3> _vertices = new List<Vector3>(_source.vertexCount);
            List<Vector3> _normals = new List<Vector3>(_source.vertexCount);
            List<Vector2> _uv0 = new List<Vector2>(_source.vertexCount);
            List<Vector2> _uv1 = new List<Vector2>(_source.vertexCount);
            List<Color> _colors = new List<Color>(_source.vertexCount);
            _source.GetVertices(_vertices);
            _source.GetNormals(_normals);
            _source.GetUVs(0, _uv0);
            _source.GetUVs(1, _uv1);
            _source.GetColors(_colors);
            for (int i = 0; _vertices.Count > i; i++)
            {
                _vertices[i] = new Vector3(((_vertices[i].x - StarCenterX) * 32f) + 50f, 88f - ((_vertices[i].y - StarCenterY) * 32f), 0f);
                _normals[i] = new Vector3(_normals[i].x, -_normals[i].y, 0f);
            }

            // 있던 에셋은 바로 고쳐 쓴다(guid 유지). CopySerialized는 올라가 있는 정점 버퍼를 갱신하지 않는다.
            string _path = OutputRoot + "StarLine.asset";
            Mesh _asset = AssetDatabase.LoadAssetAtPath<Mesh>(_path);
            bool _isNew = null == _asset;
            if (true == _isNew) _asset = new Mesh { name = "StarLine" };
            _asset.Clear();
            _asset.SetVertices(_vertices);
            _asset.SetNormals(_normals);
            _asset.SetUVs(0, _uv0);
            _asset.SetUVs(1, _uv1);
            _asset.SetColors(_colors);
            _asset.SetTriangles(_source.triangles, 0);
            _asset.UploadMeshData(false);
            if (true == _isNew)
            {
                AssetDatabase.CreateAsset(_asset, _path);
            }
            else
            {
                EditorUtility.SetDirty(_asset);
                AssetDatabase.SaveAssetIfDirty(_asset);
            }
            Debug.Log($"[OptionPreview] 연결고리 메쉬: 정점 {_vertices.Count}개");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(_scene);
        }
    }

    // 시안의 색보정 표 재료와 같은 계산(게임 URP 순서: 대비 +8 → 1스테이지 명암 색 → 채도 곡선). 채도만 게임에서 곱한다.
    // 앞에 블룸 배율 셋과 별 장면 한가운데를 적고, 표의 칸마다 색(3), 밝기, 채도 배율의 5개 값을 적는다(1스테이지, 3스테이지 순서).
    private static void BuildGrade()
    {
        Meta _meta = JsonUtility.FromJson<Meta>(File.ReadAllText(SourceRoot + "meta.json"));

        double[] _linear = new double[LutSize];
        for (int i = 0; LutSize > i; i++)
        {
            double _log = (((0.244161 * Math.Log10((5.555556 * i / (LutSize - 1)) + 0.047996)) + 0.386036 - 0.4135884) * 1.08) + 0.4135884;
            _linear[i] = Math.Max(0.0, (Math.Pow(10.0, (_log - 0.386036) / 0.244161) - 0.047996) / 5.555556);
        }

        double[] _shadows = { 0.47, 0.52, 0.56 };
        double[] _highlights = { 0.56, 0.53, 0.47 };
        double[] _gamma = new double[3];
        double[] _color = new double[3];

        using (MemoryStream _stream = new MemoryStream())
        using (BinaryWriter _writer = new BinaryWriter(_stream))
        {
            _writer.Write(_meta.b.m);
            _writer.Write(_meta.b.mc);
            _writer.Write(_meta.s.m);
            _writer.Write(StarCenterX);
            _writer.Write(StarCenterY);
            for (int b = 0; LutSize > b; b++)
            {
                for (int g = 0; LutSize > g; g++)
                {
                    for (int r = 0; LutSize > r; r++)
                    {
                        _gamma[0] = Math.Pow(_linear[r], 1.0 / 2.2);
                        _gamma[1] = Math.Pow(_linear[g], 1.0 / 2.2);
                        _gamma[2] = Math.Pow(_linear[b], 1.0 / 2.2);
                        double _luma = Math.Max(0.0, Math.Min(1.0, Luminance(Math.Min(1.0, _gamma[0]), Math.Min(1.0, _gamma[1]), Math.Min(1.0, _gamma[2]))));
                        for (int i = 0; 3 > i; i++)
                        {
                            double _soft = SoftLight(_gamma[i], 0.5 + ((_shadows[i] - 0.5) * (1.0 - _luma)));
                            _soft = SoftLight(_soft, 0.5 + ((_highlights[i] - 0.5) * _luma));
                            _color[i] = Math.Pow(Math.Max(0.0, _soft), 2.2);
                        }

                        double _max = Math.Max(_color[0], Math.Max(_color[1], _color[2]));
                        double _saturation = (_max - Math.Min(_color[0], Math.Min(_color[1], _color[2]))) / (_max + 1e-10);
                        double _curve = 0.5 > _saturation ? _saturation * 2.0 : (_saturation * 2.0) - 1.0;
                        _curve = _curve * _curve * (3.0 - (2.0 * _curve));

                        _writer.Write((float)_color[0]);
                        _writer.Write((float)_color[1]);
                        _writer.Write((float)_color[2]);
                        _writer.Write((float)Luminance(_color[0], _color[1], _color[2]));
                        _writer.Write((float)(2.0 * (0.5 > _saturation ? 0.5 - (0.005 * _curve) : 0.495 - (0.02 * _curve))));
                    }
                }
            }
            WriteStarGrade(_writer, _linear);
            _writer.Flush();
            File.WriteAllBytes(OutputRoot + "Grade.bytes", _stream.ToArray());
        }
        AssetDatabase.ImportAsset(OutputRoot + "Grade.bytes");
    }

    // 3스테이지 표: 대비 +8 → 어두운 곳 색(ShadowsMidtonesHighlights) → 색조별 채도(HueVsSat). 값은 프로필에서 읽는다.
    private static void WriteStarGrade(BinaryWriter _writer, double[] _linear)
    {
        VolumeProfile _profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(StarProfilePath);
        if (false == _profile.TryGet(out ShadowsMidtonesHighlights _smh) || false == _profile.TryGet(out ColorCurves _curves))
        {
            throw new InvalidOperationException("[OptionPreview] 3스테이지 색보정 프로필에 필요한 항목이 없습니다: " + StarProfilePath);
        }

        (Vector4 _shadows, Vector4 _midtones, Vector4 _highlights) = ColorUtils.PrepareShadowsMidtonesHighlights(
            _smh.shadows.value, _smh.midtones.value, _smh.highlights.value);

        for (int b = 0; LutSize > b; b++)
        {
            for (int g = 0; LutSize > g; g++)
            {
                for (int r = 0; LutSize > r; r++)
                {
                    Vector3 _color = new Vector3((float)_linear[r], (float)_linear[g], (float)_linear[b]);
                    float _luma = (float)Luminance(_color.x, _color.y, _color.z);
                    float _shadowFactor = 1f - SmoothRange(_smh.shadowsStart.value, _smh.shadowsEnd.value, _luma);
                    float _highlightFactor = SmoothRange(_smh.highlightsStart.value, _smh.highlightsEnd.value, _luma);
                    Vector3 _weight = ((Vector3)_shadows * _shadowFactor)
                        + ((Vector3)_midtones * (1f - _shadowFactor - _highlightFactor))
                        + ((Vector3)_highlights * _highlightFactor);
                    _color = Vector3.Scale(_color, _weight);

                    Color.RGBToHSV(new Color(_color.x, _color.y, _color.z), out float _hue, out _, out _);
                    float _saturationScale = _curves.hueVsSat.value.Evaluate(_hue) * 2f;

                    _writer.Write(_color.x);
                    _writer.Write(_color.y);
                    _writer.Write(_color.z);
                    _writer.Write((float)Luminance(_color.x, _color.y, _color.z));
                    _writer.Write(_saturationScale);
                }
            }
        }
    }

    // HLSL smoothstep
    private static float SmoothRange(float _from, float _to, float _value)
    {
        float _t = Mathf.Clamp01((_value - _from) / (_to - _from));
        return _t * _t * (3f - (2f * _t));
    }

    private static double Luminance(double _r, double _g, double _b)
    {
        return (0.2126729 * _r) + (0.7151522 * _g) + (0.072175 * _b);
    }

    private static double SoftLight(double _base, double _blend)
    {
        return 0.5 <= _blend
            ? (Math.Sqrt(_base) * ((2.0 * _blend) - 1.0)) + (2.0 * _base * (1.0 - _blend))
            : (2.0 * _base * _blend) + (_base * _base * (1.0 - (2.0 * _blend)));
    }
}
