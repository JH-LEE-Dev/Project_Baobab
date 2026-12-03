using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Tilemaps;

/// <summary>
/// 바닥·물 타일맵(개별 모드)을 "줄마다 한 덩어리 메쉬"로 대신 그린다. 그림은 개별 모드와 같고 그리기 준비만 싸다.
///
/// [왜]
///   바닥과 물 타일맵은 칸 단위로 서로 앞뒤를 가려야 해서 TilemapRenderer 개별 모드(Individual)로 그린다. 개별 모드는 화면 안의
///   칸(약 950장)을 프레임마다 하나씩 준비하고 그린다. 이 비용이 숲의 그리기·컬링에서 가장 큰 몫이었다.
///
/// [어떻게 같은 그림이 되는가]
///   개별 모드는 칸을 화면 세로 위치 순서(위쪽부터)로 그린다. 아이소메트릭 격자에서 세로 위치가 같은 칸(칸 x + y가 같은 "줄")끼리는
///   가로로 한 칸 폭만큼 떨어져 있어 서로 겹치지 않는다. 그래서 줄 안의 순서는 그림에 영향이 없고, 줄과 줄의 순서만 지키면 된다.
///   - 타일맵마다 줄 하나를 메쉬 하나로 만든다(그 줄에 쓰인 텍스처마다 서브메쉬 하나).
///   - 정렬 순서를 "타일맵의 정렬 순서 - 줄 번호"로 주어 위쪽 줄부터 그려지게 한다. 바닥과 물이 같은 줄 번호 기준을 쓰므로
///     두 타일맵의 줄이 개별 모드처럼 서로 섞여 그려진다.
///   - 정점 위치·UV·색은 타일맵에서 칸마다 읽은 값(스프라이트 메쉬, 칸 변환, 칸 색 × 타일맵 색)으로 만든다.
///   원래 TilemapRenderer는 끄기만 한다. 타일 데이터는 그대로라 지진 물결(QuakeTileRipple)·충돌·길찾기 등 타일을 읽는 쪽은 바뀌지 않는다.
///   다만 "렌더러가 켜진 층만 보이는 층"으로 치는 쪽은 꺼진 렌더러를 보고 바닥·물을 빼 버린다. 그런 쪽은 IsDrawing으로 묻는다
///   (QuakeTileRipple.CollectVisible - 이것이 없던 동안 본편 지진에서 바닥 블록이 출렁이지 않았다).
///
/// [재질]
///   TilemapRenderer는 그릴 때 칸의 스프라이트 텍스처를 끼워 준다. 메쉬는 그럴 수 없어 텍스처마다 원본 재질의 사본을 둔다.
///   - 원본 렌더러에 걸린 속성 블록 값(물의 _HDRIntensity 등)은 사본 재질에 옮겨 담는다. 속성 블록을 메쉬 렌더러에 그대로 주면
///     SRP 배처 경로를 벗어나고, 그 경로에서는 스프라이트 색(unity_SpriteColor)이 채워지지 않아 타일이 그려지지 않는다.
///     같은 이유로 사본의 인스턴싱은 끈다.
///   - 원본 렌더러의 재질이 바뀌면(스테이지 재질 교체, 타일 프레임 애니메이션 켜짐 사본) 그리기 직전에 알아채 사본을 다시 맞춘다.
///   - 바닥과 물의 사본은 합친 셰이더(Custom/2D/TileRowStripMerged) 하나를 쓴다. 줄 순서가 "바닥 줄 → 물 줄 → 바닥 줄"로 번갈아 가므로
///     두 층의 셰이더가 다르면 물 줄마다 셰이더를 두 번 갈아 끼운다(화면에 걸린 물 줄 약 50개에 전환 약 100번). 합친 셰이더는 원본
///     셰이더들의 본문을 그대로 담고 재질 값(_TileStripIsWater)으로 바닥 · 물을, 재질 키워드로 그 숲의 바닥 본문을 고른다.
///     물이 WaterTilemapShader이고 바닥이 아는 셰이더(ResolveMergedKind의 목록)일 때만 쓰고, 아니면 층마다 원본 셰이더로 그린다.
///
/// [쓰지 않는 경우 - 원래 타일맵 그대로 그린다]
///   SRP 배처가 꺼져 있음, 타일맵이 개별 모드가 아님, 바닥과 물의 정렬 층·순서가 다름, 칸 변환에 이동이 들어 있음(개별 모드의
///   정렬 위치가 달라진다). 로그라이크는 지형을 실행 중에 바꾸므로 부르는 쪽(TileMapGenerator)에서 쓰지 않는다.
///
/// [같이 관찰된 것 - 타일 그림과는 무관]
///   정렬 층·순서·정렬 축 거리가 모두 같은 렌더러끼리 겹칠 때 누가 위에 그려지는지는 게임이 정하지 않아, 실행 조건이 조금만 달라도
///   두 갈래 중 하나로 갈린다(나무 렌더러를 전부 껐다가 반대 순서로 켜면 겹친 자리가 뒤집히고, 원래 순서로 다시 켜면 돌아온다).
///   같은 줄에 한 칸 간격으로 나란히 선 두 나무 사이의 좁은 띠(가로 3픽셀쯤)가 그런 자리다. 줄 메쉬를 처음 넣었을 때의 골든 세 번은
///   이 띠가 예전 기준과 반대 갈래였지만, 같은 줄 메쉬 코드로 뒤에 돌린 골든은 예전 기준과 같은 갈래였고, 이펙트 일괄 처리의 반영 시점만
///   바꿔도 갈래가 바뀌었다(2026-11-27). 줄 메쉬 고유의 부작용이라고 볼 근거는 없다.
///
/// 검증(2026-11-27):
///   - 네 숲 3단계와 별뿌리 숲 1단계에서 같은 프레임에 두 방식으로 그려 화면 전체 픽셀 대조(지진 중 포함) - 차이 0.
///   - 숲 골든(별뿌리·마그마·포자 1단계): 로직·난수·물리 기록 차이 0. 별뿌리 숲의 그림 차이 1,056칸은 덤프 9프레임의
///     1,252픽셀 모두 위에 적은 띠(나란한 나무 쌍의 가운데선에서 0.25칸 이내) 안이었다.
///
/// 검증(2026-12-01, 합친 셰이더):
///   - 네 숲 3단계에서 같은 프레임에 합친 셰이더와 층마다 원본 셰이더로 그려 화면 전체 픽셀 대조(bMergedShader를 바꿔 가며, 지진 중 포함)
///     101표본 차이 0. 물 · 바닥 표시를 일부러 뒤바꾸면 87표본에서 차이가 잡혔다. 셰이더를 바꾼 직후의 첫 그리기는 방식과 무관하게
///     조금 다르게 나와(원인 미확인) 한 번 버리고 그 다음 그리기끼리 맞댔다.
///   - 에디터 실측: 셰이더 전환 프레임당 -93 ~ -102번, 게임 카메라 그리기 -0.16 ~ -0.22ms, 그래픽카드 시간은 그대로.
/// </summary>
public sealed class TileRowStripRenderer
{
    private struct TileRec
    {
        public int row;
        public int tex;
        public int geo;
        public Vector3 anchor;
        public Matrix4x4 matrix;
        public Color color;
    }

    private sealed class SpriteGeo
    {
        public Vector2[] vertices;
        public Vector2[] uv;
        public ushort[] triangles;
    }

    private sealed class Strip
    {
        public GameObject go;
        public MeshRenderer renderer;
        public Mesh mesh;
    }

    private sealed class Layer
    {
        public Tilemap map;
        public TilemapRenderer source;
        public GameObject root;
        public Material syncedSource;
        public readonly List<Texture> textures = new List<Texture>(8);
        public readonly List<Sprite> textureSprites = new List<Sprite>(8);
        public readonly List<Material> materials = new List<Material>(8);
        public readonly List<Strip> strips = new List<Strip>(320);
        public readonly List<TileRec> recs = new List<TileRec>(20000);
        public int used;
        // 이번 Rebuild에서 줄 메쉬를 만든 층인지(예전 빌드의 층이 남아 있을 수 있다)
        public bool bBuilt;
    }

    private sealed class RecComparer : IComparer<TileRec>
    {
        public int Compare(TileRec _a, TileRec _b)
        {
            if (_a.row != _b.row) return _a.row < _b.row ? -1 : 1;
            if (_a.tex != _b.tex) return _a.tex < _b.tex ? -1 : 1;
            return 0;
        }
    }

    /// <summary>끄면 다음 맵 생성부터 줄 메쉬를 만들지 않고 원래 타일맵으로 그린다(비교·문제 확인용).</summary>
    public static bool bEnabled = true;

    /// <summary>
    /// 바닥 줄과 물 줄의 사본 재질이 합친 셰이더 하나를 쓰게 한다. 끄면 층마다 원본 셰이더를 쓴다(비교·진단용).
    /// 값을 바꾼 뒤 ResyncMaterials를 불러야 반영된다.
    /// </summary>
    public static bool bMergedShader = true;

    /// <summary>지금 줄 메쉬를 가진 인스턴스(비교·진단용). 없으면 null.</summary>
    public static TileRowStripRenderer Current { get; private set; }

    /// <summary>
    /// 줄 메쉬를 다시 만들거나 걷을 때마다 바뀌는 번호. 줄 메쉬는 타일을 다 깐 뒤 한 번 만들고 그 뒤로 타일이 바뀌지 않는다는 전제로 그린다.
    /// 같은 전제로 타일 내용을 떠 두는 쪽(QuakeTileRipple의 타일 표)이 이 번호가 같을 때만 떠 둔 것을 쓴다.
    /// </summary>
    public static int BuildSerial { get; private set; }

    private static readonly RecComparer recComparer = new RecComparer();

    // 합친 셰이더(Assets/Shaders/TileRowStripMerged.shader). 이름으로 찾으므로 항상 포함 셰이더에 들어 있어야 빌드에서 찾힌다.
    private const string MergedShaderName = "Custom/2D/TileRowStripMerged";
    private const string WaterShaderName = "Custom/WaterTilemapShader";
    // 합친 셰이더의 바닥 본문 키워드. 번호는 ResolveMergedKind가 돌려주는 값이다(-1 = 키워드 없음 = Sprite-Lit-Default).
    private static readonly string[] mergedKindKeywords = { "_TILESTRIP_WINDGUST", "_TILESTRIP_FORESTBREATH", "_TILESTRIP_LAVAGLOW" };
    private static readonly int isWaterId = Shader.PropertyToID("_TileStripIsWater");
    private static readonly int hdrIntensityId = Shader.PropertyToID("_HDRIntensity");
    private static readonly int tileFrameGridId = Shader.PropertyToID("_TileFrameGrid");
    private const int KindOriginal = -2;
    private static Shader mergedShader;
    private static bool bMergedShaderLooked;

    // // 내부 의존성
    private readonly List<Layer> layers = new List<Layer>(2);
    private readonly Dictionary<Sprite, int> geoIndex = new Dictionary<Sprite, int>(64);
    private readonly List<SpriteGeo> geos = new List<SpriteGeo>(64);
    private readonly List<Vector3> vertexScratch = new List<Vector3>(1024);
    private readonly List<Vector2> uvScratch = new List<Vector2>(1024);
    private readonly List<Color> colorScratch = new List<Color>(1024);
    private readonly List<List<int>> triangleScratch = new List<List<int>>(8);
    private readonly List<Material> materialScratch = new List<Material>(8);
    private readonly SecondarySpriteTexture[] secondaryScratch = new SecondarySpriteTexture[8];
    // 유니티 오브젝트라 생성자(타일맵 생성기의 필드 초기화) 시점에는 만들 수 없다. 처음 쓸 때 만든다.
    private MaterialPropertyBlock blockScratch;
    private TileBase[] blockBuffer = new TileBase[0];
    private bool bActive;
    private bool bShown;
    // 지금 사본 재질에 걸려 있는 방식: KindOriginal = 층마다 원본 셰이더, -1 이상 = 합친 셰이더(ResolveMergedKind의 값)
    private int appliedKind = KindOriginal;

    public bool IsActive => bActive;

    /// <summary>
    /// 이 타일맵을 지금 줄 메쉬가 대신 그리고 있는지. 원래 렌더러는 꺼져 있지만 화면에는 보이는 층이다.
    /// 렌더러가 켜졌는지로 보이는 층을 가리는 쪽(QuakeTileRipple)이 꺼진 렌더러를 숨긴 층으로 잘못 보지 않게 묻는다.
    /// </summary>
    public static bool IsDrawing(Tilemap _map)
    {
        TileRowStripRenderer current = Current;
        if (null == current || false == current.bActive || false == current.bShown || null == _map) return false;

        for (int l = 0; l < current.layers.Count; l++)
        {
            Layer layer = current.layers[l];
            if (true == layer.bBuilt && ReferenceEquals(layer.map, _map)) return true;
        }

        return false;
    }

    /// <summary>
    /// 지금 타일맵 내용으로 줄 메쉬를 다시 만들고 원래 렌더러를 끈다. 만들 수 없는 조건이면 원래 타일맵 그대로 둔다.
    /// 타일을 다 깔고(재질·속성 블록까지 정해진 뒤) 부른다. _water는 없어도 된다.
    /// </summary>
    public void Rebuild(Tilemap _ground, Tilemap _water)
    {
        Clear();
        if (false == bEnabled || null == _ground) return;
        // 줄 메쉬는 SRP 배처 경로에서만 스프라이트 색이 채워진다(위 [재질] 참고)
        if (false == GraphicsSettings.useScriptableRenderPipelineBatching) return;

        Layer ground = PrepareLayer(0, _ground);
        if (null == ground) return;

        Layer water = null != _water ? PrepareLayer(1, _water) : null;
        if (null != _water && null == water) return;

        // 두 타일맵이 같은 정렬 층·순서일 때만 줄 번호로 섞어 그릴 수 있다
        if (null != water && (water.source.sortingLayerID != ground.source.sortingLayerID || water.source.sortingOrder != ground.source.sortingOrder)) return;

        if (false == Collect(ground)) return;
        if (null != water && false == Collect(water)) return;

        int rowMin = int.MaxValue;
        int rowMax = int.MinValue;
        RowRange(ground, ref rowMin, ref rowMax);
        if (null != water) RowRange(water, ref rowMin, ref rowMax);
        if (rowMin > rowMax) return;
        // 정렬 순서는 16비트 범위다
        if (ground.source.sortingOrder - (rowMax - rowMin) < short.MinValue) return;

        BuildLayer(ground, rowMin);
        if (null != water) BuildLayer(water, rowMin);
        appliedKind = KindOriginal;

        bActive = true;
        Current = this;
        SetShown(true);
        RenderPipelineManager.beginContextRendering -= OnBeginContextRendering;
        RenderPipelineManager.beginContextRendering += OnBeginContextRendering;
    }

    /// <summary>줄 메쉬를 감추고 원래 타일맵 렌더러를 다시 켠다. 만들어 둔 메쉬 오브젝트는 다음 Rebuild에서 다시 쓴다.</summary>
    public void Clear()
    {
        unchecked { BuildSerial++; }
        RenderPipelineManager.beginContextRendering -= OnBeginContextRendering;
        if (true == bActive) SetShown(false);
        bActive = false;
        if (ReferenceEquals(Current, this)) Current = null;
        for (int l = 0; l < layers.Count; l++)
        {
            Layer layer = layers[l];
            layer.recs.Clear();
            layer.syncedSource = null;
            layer.bBuilt = false;
            if (null != layer.root) layer.root.SetActive(false);
        }
    }

    /// <summary>만든 오브젝트·메쉬·재질을 모두 없앤다(타일맵 생성기가 파괴될 때).</summary>
    public void Dispose()
    {
        Clear();
        for (int l = 0; l < layers.Count; l++)
        {
            Layer layer = layers[l];
            for (int i = 0; i < layer.strips.Count; i++)
            {
                if (null != layer.strips[i].mesh) Object.Destroy(layer.strips[i].mesh);
            }

            DestroyMaterials(layer);
            if (null != layer.root) Object.Destroy(layer.root);
        }

        layers.Clear();
    }

    /// <summary>줄 메쉬(true)와 원래 타일맵(false) 가운데 어느 쪽으로 그릴지 바꾼다. 줄 메쉬가 만들어져 있을 때만 뜻이 있다(비교·진단용).</summary>
    public void SetShown(bool _bStrips)
    {
        if (false == bActive) return;

        bShown = _bStrips;
        for (int l = 0; l < layers.Count; l++)
        {
            Layer layer = layers[l];
            if (false == layer.bBuilt) continue;
            if (null != layer.source) layer.source.enabled = false == _bStrips;
            if (null != layer.root) layer.root.SetActive(_bStrips);
        }

        if (true == _bStrips) SyncMaterials(true);
    }

    // // 내부 메서드

    private Layer PrepareLayer(int _index, Tilemap _map)
    {
        TilemapRenderer source = _map.GetComponent<TilemapRenderer>();
        if (null == source || TilemapRenderer.Mode.Individual != source.mode || null == source.sharedMaterial) return null;

        while (layers.Count <= _index) layers.Add(new Layer());
        Layer layer = layers[_index];
        if (false == ReferenceEquals(layer.map, _map))
        {
            // 다른 타일맵이면(격자가 새로 만들어짐) 예전 오브젝트는 버린다
            if (null != layer.root) Object.Destroy(layer.root);
            for (int i = 0; i < layer.strips.Count; i++)
            {
                if (null != layer.strips[i].mesh) Object.Destroy(layer.strips[i].mesh);
            }

            layer.strips.Clear();
            layer.root = null;
        }

        layer.map = _map;
        layer.source = source;
        layer.used = 0;
        layer.recs.Clear();
        return layer;
    }

    // 타일맵의 칸을 훑어 그릴 칸 목록을 만든다. 줄 메쉬로 같은 그림을 낼 수 없는 칸이 있으면 false.
    private bool Collect(Layer _layer)
    {
        Tilemap map = _layer.map;
        BoundsInt bounds = map.cellBounds;
        int cellCount = bounds.size.x * bounds.size.y * bounds.size.z;
        if (0 >= cellCount) return true;

        if (blockBuffer.Length < cellCount) blockBuffer = new TileBase[cellCount];
        int got = map.GetTilesBlockNonAlloc(bounds, blockBuffer);
        Vector3 anchorOffset = map.tileAnchor;
        Matrix4x4 orientation = map.orientationMatrix;
        Color mapColor = map.color;
        _layer.textures.Clear();
        _layer.textureSprites.Clear();

        int index = 0;
        for (int z = bounds.zMin; z < bounds.zMax; z++)
        {
            for (int y = bounds.yMin; y < bounds.yMax; y++)
            {
                for (int x = bounds.xMin; x < bounds.xMax; x++, index++)
                {
                    if (index >= got || null == blockBuffer[index]) continue;

                    Vector3Int cell = new Vector3Int(x, y, z);
                    Sprite sprite = map.GetSprite(cell);
                    if (null == sprite) continue;

                    Matrix4x4 tileMatrix = map.GetTransformMatrix(cell);
                    // 칸 변환에 이동이 있으면 개별 모드의 정렬 위치가 칸 자리와 달라져 줄 순서로는 같은 그림이 안 된다
                    if (0f != tileMatrix.m03 || 0f != tileMatrix.m13 || 0f != tileMatrix.m23) return false;

                    Texture texture = sprite.texture;
                    int tex = _layer.textures.IndexOf(texture);
                    if (0 > tex)
                    {
                        tex = _layer.textures.Count;
                        _layer.textures.Add(texture);
                        _layer.textureSprites.Add(sprite);
                    }

                    if (false == geoIndex.TryGetValue(sprite, out int geo))
                    {
                        geo = geos.Count;
                        geos.Add(new SpriteGeo { vertices = sprite.vertices, uv = sprite.uv, triangles = sprite.triangles });
                        geoIndex.Add(sprite, geo);
                    }

                    _layer.recs.Add(new TileRec
                    {
                        row = x + y,
                        tex = tex,
                        geo = geo,
                        anchor = map.CellToLocalInterpolated(new Vector3(x + anchorOffset.x, y + anchorOffset.y, z + anchorOffset.z)),
                        matrix = orientation * tileMatrix,
                        color = map.GetColor(cell) * mapColor,
                    });
                }
            }
        }

        System.Array.Clear(blockBuffer, 0, cellCount);
        _layer.recs.Sort(recComparer);
        return true;
    }

    private static void RowRange(Layer _layer, ref int _rowMin, ref int _rowMax)
    {
        List<TileRec> recs = _layer.recs;
        if (0 == recs.Count) return;

        // 줄 번호 순으로 정렬돼 있다
        if (recs[0].row < _rowMin) _rowMin = recs[0].row;
        if (recs[recs.Count - 1].row > _rowMax) _rowMax = recs[recs.Count - 1].row;
    }

    private void BuildLayer(Layer _layer, int _rowMin)
    {
        Tilemap map = _layer.map;
        if (null == _layer.root)
        {
            _layer.root = new GameObject("TileRowStrips_" + map.name);
            _layer.root.transform.SetParent(map.transform.parent, false);
        }

        // 타일맵과 같은 자리(메쉬 정점은 타일맵 로컬 좌표다)
        Transform rootTransform = _layer.root.transform;
        rootTransform.localPosition = map.transform.localPosition;
        rootTransform.localRotation = map.transform.localRotation;
        rootTransform.localScale = map.transform.localScale;
        _layer.root.layer = map.gameObject.layer;
        _layer.root.SetActive(false);

        DestroyMaterials(_layer);
        for (int i = 0; i < _layer.textures.Count; i++)
        {
            _layer.materials.Add(new Material(_layer.source.sharedMaterial) { name = "TileRowStrip_" + map.name + "_" + i });
        }

        _layer.syncedSource = null;
        _layer.bBuilt = true;

        List<TileRec> recs = _layer.recs;
        int start = 0;
        while (start < recs.Count)
        {
            int row = recs[start].row;
            int end = start;
            while (end < recs.Count && recs[end].row == row) end++;

            BuildStrip(_layer, row, _rowMin, start, end);
            start = end;
        }

        for (int i = _layer.used; i < _layer.strips.Count; i++)
        {
            if (null != _layer.strips[i].go) _layer.strips[i].go.SetActive(false);
        }
    }

    private void BuildStrip(Layer _layer, int _row, int _rowMin, int _start, int _end)
    {
        Strip strip = NextStrip(_layer);
        vertexScratch.Clear();
        uvScratch.Clear();
        colorScratch.Clear();
        materialScratch.Clear();

        List<TileRec> recs = _layer.recs;
        int subMesh = -1;
        int currentTex = -1;
        for (int i = _start; i < _end; i++)
        {
            TileRec rec = recs[i];
            if (rec.tex != currentTex)
            {
                currentTex = rec.tex;
                subMesh++;
                while (triangleScratch.Count <= subMesh) triangleScratch.Add(new List<int>(1024));
                triangleScratch[subMesh].Clear();
                materialScratch.Add(_layer.materials[rec.tex]);
            }

            SpriteGeo geo = geos[rec.geo];
            int baseIndex = vertexScratch.Count;
            Vector2[] vertices = geo.vertices;
            for (int v = 0; v < vertices.Length; v++)
            {
                vertexScratch.Add(rec.anchor + rec.matrix.MultiplyPoint3x4(new Vector3(vertices[v].x, vertices[v].y, 0f)));
                uvScratch.Add(geo.uv[v]);
                colorScratch.Add(rec.color);
            }

            List<int> triangles = triangleScratch[subMesh];
            ushort[] source = geo.triangles;
            for (int t = 0; t < source.Length; t++) triangles.Add(baseIndex + source[t]);
        }

        Mesh mesh = strip.mesh;
        mesh.Clear();
        mesh.indexFormat = vertexScratch.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(vertexScratch);
        mesh.SetUVs(0, uvScratch);
        mesh.SetColors(colorScratch);
        mesh.subMeshCount = subMesh + 1;
        for (int s = 0; s <= subMesh; s++) mesh.SetTriangles(triangleScratch[s], s, false);
        mesh.RecalculateBounds();

        strip.renderer.SetSharedMaterials(materialScratch);
        strip.renderer.sortingLayerID = _layer.source.sortingLayerID;
        // 줄 번호가 클수록 화면 위쪽이라 먼저 그려져야 한다
        strip.renderer.sortingOrder = _layer.source.sortingOrder - (_row - _rowMin);
        strip.renderer.renderingLayerMask = _layer.source.renderingLayerMask;
        strip.go.layer = _layer.map.gameObject.layer;
        strip.go.SetActive(true);
    }

    private static Strip NextStrip(Layer _layer)
    {
        if (_layer.used < _layer.strips.Count) return _layer.strips[_layer.used++];

        Strip strip = new Strip();
        strip.go = new GameObject("Row");
        strip.go.transform.SetParent(_layer.root.transform, false);
        strip.mesh = new Mesh { name = "TileRowStrip" };
        strip.mesh.MarkDynamic();
        strip.go.AddComponent<MeshFilter>().sharedMesh = strip.mesh;
        strip.renderer = strip.go.AddComponent<MeshRenderer>();
        strip.renderer.shadowCastingMode = ShadowCastingMode.Off;
        strip.renderer.receiveShadows = false;
        strip.renderer.lightProbeUsage = LightProbeUsage.Off;
        strip.renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        strip.renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        strip.renderer.allowOcclusionWhenDynamic = false;
        _layer.strips.Add(strip);
        _layer.used++;
        return strip;
    }

    private static void DestroyMaterials(Layer _layer)
    {
        for (int i = 0; i < _layer.materials.Count; i++)
        {
            if (null != _layer.materials[i]) Object.Destroy(_layer.materials[i]);
        }

        _layer.materials.Clear();
    }

    private void OnBeginContextRendering(ScriptableRenderContext _context, List<Camera> _cameras)
    {
        if (true == bActive && true == bShown) SyncMaterials(false);
    }

    // 사본 재질을 원본 타일맵 재질의 지금 값으로 맞춘다. _bForce가 아니면 원본 렌더러의 재질이 바뀐 층만 다시 맞춘다.
    private void SyncMaterials(bool _bForce)
    {
        // 바뀐 층이 없으면 할 일이 없다(매 프레임 불린다)
        bool bChanged = _bForce;
        for (int l = 0; l < layers.Count && false == bChanged; l++)
        {
            Layer layer = layers[l];
            if (false == layer.bBuilt || null == layer.source || 0 == layer.materials.Count) continue;

            Material source = layer.source.sharedMaterial;
            if (null != source && false == ReferenceEquals(source, layer.syncedSource)) bChanged = true;
        }

        if (false == bChanged) return;

        // 합친 셰이더를 쓸지는 두 층의 원본 셰이더가 함께 정한다. 방식이 바뀌면 두 층 모두 다시 맞춘다.
        int kind = ResolveMergedKind();
        if (kind != appliedKind)
        {
            appliedKind = kind;
            _bForce = true;
        }

        for (int l = 0; l < layers.Count; l++)
        {
            Layer layer = layers[l];
            if (false == layer.bBuilt || null == layer.source || 0 == layer.materials.Count) continue;

            Material source = layer.source.sharedMaterial;
            if (null == source) continue;
            if (false == _bForce && ReferenceEquals(source, layer.syncedSource)) continue;

            layer.syncedSource = source;
            bool bBlock = layer.source.HasPropertyBlock();
            if (true == bBlock)
            {
                if (null == blockScratch) blockScratch = new MaterialPropertyBlock();
                layer.source.GetPropertyBlock(blockScratch);
            }

            for (int i = 0; i < layer.materials.Count; i++)
            {
                Material material = layer.materials[i];
                Shader shader = KindOriginal == kind ? source.shader : mergedShader;
                if (material.shader != shader) material.shader = shader;
                material.CopyPropertiesFromMaterial(source);
                material.enableInstancing = false;
                if (true == bBlock) BakeBlock(material, blockScratch);
                // 원본 값(과 속성 블록 값)을 다 옮긴 뒤에 합친 셰이더의 고르기 값을 넣는다(옮기기가 키워드까지 덮어쓴다)
                ApplyMergedKind(material, kind, 1 == l);

                material.mainTexture = layer.textures[i];
                int count = layer.textureSprites[i].GetSecondaryTextures(secondaryScratch);
                for (int s = 0; s < count; s++)
                {
                    if (null != secondaryScratch[s].texture) material.SetTexture(secondaryScratch[s].name, secondaryScratch[s].texture);
                }
            }
        }
    }

    /// <summary>사본 재질을 원본 재질의 지금 값으로 모두 다시 맞춘다(bMergedShader를 바꾼 뒤 · 비교·진단용).</summary>
    public void ResyncMaterials()
    {
        if (true == bActive) SyncMaterials(true);
    }

    // 두 층을 합친 셰이더로 그릴 수 있으면 바닥 본문 번호(-1 = Sprite-Lit-Default, 0 이상 = mergedKindKeywords의 번호), 아니면 KindOriginal.
    // 원본 재질이 바뀐 프레임에만 불린다(셰이더 이름 읽기가 문자열을 만든다).
    private int ResolveMergedKind()
    {
        if (false == bMergedShader || layers.Count < 2) return KindOriginal;

        // layers[0] = 바닥, layers[1] = 물(Rebuild가 그 차례로 준비한다)
        Layer ground = layers[0];
        Layer water = layers[1];
        if (false == ground.bBuilt || false == water.bBuilt || null == ground.source || null == water.source) return KindOriginal;

        Material groundSource = ground.source.sharedMaterial;
        Material waterSource = water.source.sharedMaterial;
        if (null == groundSource || null == waterSource || null == groundSource.shader || null == waterSource.shader) return KindOriginal;
        if (WaterShaderName != waterSource.shader.name) return KindOriginal;

        int kind;
        switch (groundSource.shader.name)
        {
            case "Universal Render Pipeline/2D/Sprite-Lit-Default": kind = -1; break;
            case "Custom/2D/GroundWindGustLit": kind = 0; break;
            case "Custom/2D/GroundForestBreathLit": kind = 1; break;
            case "Custom/2D/GroundLavaGlowLit": kind = 2; break;
            default: return KindOriginal;
        }

        if (false == bMergedShaderLooked || null == mergedShader)
        {
            bMergedShaderLooked = true;
            mergedShader = Shader.Find(MergedShaderName);
        }

        if (null == mergedShader || false == mergedShader.isSupported) return KindOriginal;

        return kind;
    }

    // 합친 셰이더의 고르기 값을 넣는다. 원본 셰이더로 돌아갈 때(KindOriginal)는 바닥 본문 키워드만 끈다.
    private static void ApplyMergedKind(Material _material, int _kind, bool _bWater)
    {
        for (int k = 0; k < mergedKindKeywords.Length; k++)
        {
            if (k == _kind) _material.EnableKeyword(mergedKindKeywords[k]);
            else _material.DisableKeyword(mergedKindKeywords[k]);
        }

        if (KindOriginal == _kind) return;

        _material.SetFloat(isWaterId, _bWater ? 1f : 0f);
        if (false == _bWater)
        {
            // 바닥 원본 셰이더에는 없는 물 전용 값. 합친 셰이더의 둘째 · 셋째 패스가 읽으므로 아무 일도 안 하는 값으로 둔다.
            _material.SetFloat(hdrIntensityId, 1f);
            _material.SetVector(tileFrameGridId, Vector4.zero);
        }
    }

    // 속성 블록에 든 값을 재질에 옮겨 담는다(QuakeTileRipple.ApplySourceMaterial과 같은 방식)
    private static void BakeBlock(Material _material, MaterialPropertyBlock _block)
    {
        Shader shader = _material.shader;
        int count = shader.GetPropertyCount();
        for (int p = 0; p < count; p++)
        {
            int id = shader.GetPropertyNameId(p);
            switch (shader.GetPropertyType(p))
            {
                case ShaderPropertyType.Float:
                case ShaderPropertyType.Range:
                    if (_block.HasFloat(id)) _material.SetFloat(id, _block.GetFloat(id));
                    break;
                case ShaderPropertyType.Color:
                    if (_block.HasColor(id)) _material.SetColor(id, _block.GetColor(id));
                    break;
                case ShaderPropertyType.Vector:
                    if (_block.HasVector(id)) _material.SetVector(id, _block.GetVector(id));
                    break;
            }
        }
    }
}
