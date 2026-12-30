using System.Collections.Generic;
using PresentationLayer.VFX;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Tilemaps;

/// <summary>
/// [새 게임+ 전용] 블랙홀이 떠 있는 동안 범위 안의 바닥 타일이 빨려 올라갈 듯 뜯겨 들썩인다. 위에 선 나무도 칸을 따라 들린다.
///
/// 본편 타일맵은 건드리지 않는다. 범위 안의 칸을 메쉬로 베껴 타일맵 바로 위(같은 Tiles 층)에 겹쳐 그리고, 그 베낀 칸만 정수 픽셀만큼 들어 올린다.
///  - 바닥: 뒤 칸부터 앞 칸 차례로 그린다. 들린 만큼 타일 그림의 옆면이 그늘진 색으로 드러난다(윗면과 같은 풀색이면 들린 줄 모른다). 앞 칸들도 함께
///    그려지는 칸은 옆면을 통째로 쓰고(남는 부분은 앞 칸이 덮는다), 범위 끝이나 물가의 칸은 세로로 2px씩 잘라 자기 자리 아래로 넘치지 않게 한다.
///  - 장식: 베낀 바닥이 원래 장식을 덮으므로 장식도 베껴 칸과 함께 든다. 범위 바로 앞 칸의 장식과 풀잎 끝도 뒤 칸에 가리지 않게 제자리에 다시 그린다.
/// 물 칸은 떨지 않는다.
///
/// 움직임은 무게가 있는 흙판으로 계산한다(SimTime마다). 빨아들이는 힘은 뭉텅이로 바깥에서 가운데로 흘러들고, 칸은 저마다 다른 힘으로 땅에 붙어 떨며 버티다
/// 뜯겨 올라와 출렁이고, 힘이 빠지면 제 무게로 떨어져 튄다. 옆 칸이 들리면 끌려가 이웃끼리 함께 부풀고, 블랙홀에 가까운 쪽 모서리가 더 들려 기운다.
/// 메쉬는 DrawSteps마다, 높이가 바뀐 칸만 다시 쓴다. 타일 그림은 서로 다른 텍스처라, 쓰는 그림만 한 장에 모아 층마다 한 번에 그린다(그리기 3번).
/// 재질은 타일맵 재질의 사본이다(원본은 바꾸지 않는다).
/// </summary>
public sealed class NGPlusTileTremble
{
    private const float PixelsPerUnit = 32f;
    private const float SimTime = 1f / 60f;
    private const int DrawSteps = 2;         // 떨리는 동안 메쉬를 다시 쓰는 간격(계산 횟수). 터진 뒤에는 매번 쓴다
    private const int MaxCatchUp = 4;        // 화면이 멈췄다 돌아왔을 때 한 번에 따라잡는 계산 횟수
    private const int MaxLift = 14;          // 타일 옆면 그림보다 높이 들지 않는다
    private const int MaxStep = 9;           // 바로 앞 칸보다 이만큼까지만 높이 보인다(더 드러나면 풀 아래 흙 경계의 검은 줄이 점선처럼 비친다)
    private const float EdgePower = 0.26f;   // 가장자리의 세기(가운데 1). 가까울수록 격하게 들썩여 범위가 읽히되, 끝 칸도 떠는 것은 보여야 한다

    // 빨아들이는 힘. 칸이 그 힘과 맞서 떠 있을 높이(px)로 적는다
    private const float PullBase = 1.6f;     // 늘 당기는 힘
    private const float PullSwell = 9.5f;    // 힘의 뭉텅이가 지나갈 때 더해지는 힘
    private const float PullWind = 7f;       // 닫히기 직전 한꺼번에 당기는 힘
    private const float PullKnee = 8f;       // 이보다 센 힘은 PullKneeRatio만큼만 더 들어 올린다(다 같은 높이에서 납작하게 멈추지 않게)
    private const float PullKneeRatio = 0.45f;
    private const float SwellSize = 0.62f;   // 뭉텅이의 촘촘함(월드 1당)
    private const int SwellParts = 4;        // 뭉텅이는 천천히 바뀌므로 칸을 이만큼 나눠 차례로 계산한다
    private const float SwellSpeed = 2.5f;   // 뭉텅이가 가운데로 흘러드는 빠르기

    // 땅에 붙어 버티는 힘(칸마다 다르다). 당기는 힘이 이보다 세지면 뜯기고, ReleaseRatio 아래로 약해지면 떨어진다
    private const float GripMin = 1.4f;
    private const float GripMax = 5f;
    private const float ReleaseRatio = 0.8f;
    private const float SlipBeat = 0.5f;     // 떠 있던 칸이 놓칠지 정하는 간격(초)과 그 확률. 툭 떨어졌다가 SlipTime 뒤에 다시 낚인다
    private const float SlipChance = 0.13f;
    private const float SlipTime = 0.2f;
    private const float DragRatio = 0.35f;   // 옆 칸이 들린 만큼 덜 버틴다

    // 뜯긴 칸의 움직임
    private const float Gravity = 900f;      // px/초²
    private const float FloatStiffness = 95f; // 떠 있을 높이로 끌리는 세기(칸마다 조금 다르다)
    private const float FloatDamping = 6.5f;
    private const float LinkStiffness = 42f; // 옆 칸과 붙어 있으려는 세기
    private const float TearSpeed = 46f;     // 뜯기는 순간 튀어 오르는 속도(px/초)
    private const float BounceSpeed = 55f;   // 이보다 빠르게 떨어지면 한 번 더 작게 튄다(px/초)
    private const float BounceRatio = 0.28f;
    private const float ShiverHeight = 3.4f; // 부르르 떠는 폭(px)
    private const float ShiverRate = 21f;    // 떠는 빠르기(1초에 방향이 바뀌는 횟수 정도, 칸마다 다르다)

    // 기울기: 그림 가운데에서 끝까지의 높이 차이(px, 오른쪽이 들리면 +)
    private const float TiltMax = 3f;
    private const float TiltToHole = 0.24f;  // 들린 높이에 견준, 블랙홀 쪽 모서리가 더 들리는 정도
    private const float TiltToNeighbor = 0.22f;
    private const float TiltStiffness = 170f;
    private const float TiltDamping = 8f;
    private const float TiltKick = 26f;      // 뜯기거나 떨어질 때 흔들리는 세기

    // 터진 뒤: 들렸던 칸이 떨어지고, 충격이 바깥으로 훑고 지나가며 한 번 튄다
    private const float HopDelay = 0.07f;
    private const float HopSpread = 0.26f;   // 충격이 가장자리까지 가는 시간(초)
    private const float HopSpeed = 112f;     // 튀는 속도(px/초)
    private const float SettleTime = 0.8f;

    // 타일 그림(32x32, 피벗 가운데) 속 마름모: 위 16줄이 윗면, 아래 16줄이 옆면이고 2px마다 한 줄씩 비스듬하다
    private const int TileSize = 32;
    private const int Columns = 16;
    private const int AtlasSize = 512;
    private const int SlotSize = TileSize + 2; // 양옆 1px은 옆 텍셀을 읽는 셰이더(돌풍)를 위한 여백이다
    private const int AtlasSide = AtlasSize / SlotSize;

    private const string SortingLayer = "Tiles";
    private const int SortingOrder = 4; // 타일맵 층들(0~3) 바로 위

    // 한 칸을 세로로 나눠 기울이는 조각 수
    private const int Pieces = 4;
    private const int PieceColumns = Columns / Pieces;

    // 드러난 옆면에 곱하는 색. 틈이 살짝 벌어졌을 때는 옅고 DeepLift만큼 벌어지면 다 어두워진다(모든 이음매가 똑같은 줄로 보이지 않게)
    private static readonly Color ThinShade = new Color(0.72f, 0.7f, 0.76f, 1f);
    private static readonly Color DeepShade = new Color(0.32f, 0.28f, 0.44f, 1f);
    private const float DeepLift = 7f;

    // 제 박자로 밝아지는 장식 셰이더들. 차례가 NGPlusTileTrembleDeco의 _Kind(1부터)와 같다. 이 셰이더들은 박자를 그려지는 자리에서 뽑아 사본에 그대로 쓰면 들릴 때마다 깜빡인다.
    private static readonly string[] RhythmShaders = { "Custom/2D/BloomDecoBreath", "Custom/2D/BloomDecoTwinkle", "Custom/2D/DecoCrystalBreathLit" };
    private static readonly int KindID = Shader.PropertyToID("_Kind");

    private const int GroundLayer = 0;
    private const int LayerCount = 3; // 바닥, 장식, 빛나는 장식
    private const int RefreshParts = 8; // 장식이 바뀌었는지(나무가 사라진 자리) 나눠서 다시 읽는다

    private enum Kind : byte
    {
        None,
        Lifted, // 떨리는 칸
        Front,  // 떨리는 칸 바로 앞. 제자리에 두고 풀잎 끝과 장식만 다시 그린다
    }

    private struct Cell
    {
        public Vector3Int position;
        public Kind kind;
        public bool bCovered;  // 앞 칸들도 모두 떨리는 칸이라 윗면을 통째로 써도 된다(아랫변의 점은 앞 칸이 덮는다)
        public bool bWhole;    // 바로 앞 세 칸까지 그런 칸이라 옆면도 통째로 써도 된다
        public float distance; // 가운데 0 ~ 가장자리 1
        public float toHole;   // 블랙홀이 오른쪽이면 +, 왼쪽이면 -
        public Vector2 angle;  // 가운데에서 본 방향(등각)
        public float seed;
        public float grip;
        public bool bLoose;    // 뜯겨 떠 있는지
        public float slipLeft; // 놓쳐서 다시 낚일 때까지 남은 시간(초)
        public bool bHopped;   // 터진 충격이 지나갔는지
        public float height;   // 떨림을 뺀 높이(px)
        public float speed;
        public float tilt;
        public float tiltSpeed;
        public float swell;    // 이 칸에 와 있는 힘의 뭉텅이(0 ~ 1)
        public float shiver;   // 지금 떠는 높이(px)
        public int lift;       // 나무를 들 높이(px)
        public Lifts shown;    // 조각마다 그릴 높이(px)
        public bool bDirty;    // 그림이 바뀌어 메쉬를 통째로 다시 써야 하는지
        public int moved;      // 높이만 바뀐 조각들(비트). 바뀐 조각의 높이만 고쳐 쓴다
    }

    // 칸의 왼쪽 조각부터 차례로 들린 높이(px)
    private struct Lifts
    {
        public int a, b, c, d;

        public int this[int _piece] => 0 == _piece ? a : 1 == _piece ? b : 2 == _piece ? c : d;
        public bool Same(in Lifts _other) => a == _other.a && b == _other.b && c == _other.c && d == _other.d;
    }

    private struct Look
    {
        public int slot; // 모음 그림 속 자리. 음수면 없음. 바닥은 이 자리에 윗면, 다음 자리에 옆면이 있다
        public Color color;
    }

    private sealed class Layer
    {
        public Tilemap map;
        public TilemapRenderer source;
        public Material material;
        public Material syncedFrom;
        public Mesh mesh;
        public MeshRenderer renderer;
        public Vector2 anchor;       // 칸 (0,0,0)의 그림 왼쪽 아래(월드)
        public Look[] looks = new Look[0];
        public Vector3[] vertices = new Vector3[0];
        public Vector2[] uvs = new Vector2[0];
        public Color32[] colors = new Color32[0];
        public Vector3[] rests = new Vector3[0]; // 들리기 전 그림 왼쪽 아래 xy, 들린 높이 z(월드)
        public bool bRhythm;         // 장식의 박자를 들리기 전 자리로 정하는 재질인지
        public int[] triangles = new int[0];
        public int[] starts = new int[0]; // 칸마다 첫 사각형 번호
        public int quads;            // 지금 메쉬에 든 사각형 수
        public int written;
        public bool bMoved;          // 자리가 바뀌어 다시 올려야 하는지
        public bool bRepainted;      // 그림 자리나 색도 바뀌었는지
    }

    private struct Carried
    {
        public TreeObj tree;
        public int reuse;
        public int cell;
    }

    //내부 의존성
    private readonly Layer[] layers = new Layer[LayerCount];
    private readonly Dictionary<Sprite, int> slots = new Dictionary<Sprite, int>(64);
    private readonly Dictionary<Sprite, int> groundSlots = new Dictionary<Sprite, int>(16);
    private readonly List<Tilemap> floorBuffer = new List<Tilemap>(4);
    private readonly List<Tilemap> otherBuffer = new List<Tilemap>(4);
    private readonly List<Carried> carried = new List<Carried>(128);
    private readonly HashSet<TreeObj> carriedTrees = new HashSet<TreeObj>();
    private readonly NGPlusTreeRide ride = new NGPlusTreeRide();
    private ITilemapDataProvider map;
    private Material decoMaterial;
    private GameObject root;
    private Texture2D atlas;
    private MaterialPropertyBlock block;

    //상태 변수
    private Cell[] cells = new Cell[0];
    // 그리는 칸과 그중 떨리는 칸의 번호(작은 번호 = 앞 칸부터)
    private readonly List<int> drawn = new List<int>(512);
    private readonly List<int> lifted = new List<int>(512);
    private int side;
    private Vector3Int first;
    private int usedSlots;
    private bool bActive;
    private float startTime;
    private float duration;
    private float strength;
    private float radius;
    private int lastStep;
    private int seedBase;

    /// <summary>떨리는 중이거나 가라앉는 중인지.</summary>
    public bool IsActive => bActive;

    /// <summary>타일맵과, 제 박자로 밝아지는 장식에 쓸 재질(NGPlusTileTrembleDeco)을 받아 둔다. 그림은 처음 떨릴 때 만든다.</summary>
    public void SetMap(ITilemapDataProvider _map, Material _decoMaterial)
    {
        Stop();
        map = _map;
        decoMaterial = _decoMaterial;
        for (int i = 0; i < LayerCount; i++)
        {
            if (null != layers[i]) layers[i].map = null;
        }
    }

    /// <summary>떨림을 시작한다. 시각은 블랙홀 연출과 같다(_duration에 오그라들고, 터지면 내려앉는다).</summary>
    public void Begin(Vector3 _center, float _radius, float _duration, int _tier, float _now)
    {
        Stop();
        if (false == FindMaps() || false == PickCells(_center, _radius)) return;

        startTime = _now;
        duration = _duration;
        strength = 3 == _tier ? 1.15f : 2 == _tier ? 1f : 0.9f;
        seedBase = Mathf.FloorToInt(Mathf.Repeat(_now * 13.7f, 4096f));
        lastStep = 0;
        radius = _radius;
        bActive = true;

        Bounds bounds = new Bounds(new Vector3(_center.x, _center.y, 0f), new Vector3(_radius * 2f + 6f, _radius + 6f, 1f));
        for (int i = 0; i < LayerCount; i++)
        {
            BuildTopology(layers[i], i);
            layers[i].mesh.bounds = bounds;
            SyncMaterial(layers[i]);
        }
        for (int i = 0; i < LayerCount; i++) Write(layers[i], i);
        ClearDirty();
        for (int i = 0; i < LayerCount; i++) layers[i].renderer.enabled = 0 < layers[i].quads;
    }

    /// <summary>범위 안에 선 나무를 칸과 함께 들썩이게 한다. 같은 나무를 여러 번 불러도 된다.</summary>
    public void Carry(TreeObj _tree)
    {
        if (false == bActive || null == _tree || false == carriedTrees.Add(_tree)) return;

        int cell = IndexOf(map.WorldToCell(_tree.transform.position));
        if (0 > cell || Kind.Lifted != cells[cell].kind)
        {
            carriedTrees.Remove(_tree);
            return;
        }
        carried.Add(new Carried { tree = _tree, reuse = _tree.ReuseCount, cell = cell });
    }

    /// <summary>매 프레임 한 번 부른다. 할 일이 없으면 바로 돌아간다.</summary>
    public void Tick(float _now, float _deltaTime)
    {
        if (true == bActive)
        {
            float age = _now - startTime;
            float burstAge = age - (duration + VFX_NGPlusBlackHole.CollapseTime + VFX_NGPlusBlackHole.HushTime);
            if (SettleTime <= burstAge) Hide();
            else
            {
                int step = Mathf.FloorToInt(age / SimTime);
                int from = Mathf.Max(lastStep, step - MaxCatchUp);
                bool bDraw = 0f <= burstAge ? step != lastStep : step / DrawSteps != lastStep / DrawSteps;
                for (int k = from + 1; k <= step; k++) Simulate(k, k * SimTime, k * SimTime - age + burstAge, bDraw && k == step);
                lastStep = step;
                if (true == bDraw)
                {
                    Refresh(step / DrawSteps % RefreshParts);
                    Show();
                    for (int i = 0; i < LayerCount; i++) Write(layers[i], i);
                    ClearDirty();
                }
                for (int i = 0; i < LayerCount; i++) SyncMaterial(layers[i]);
            }
        }
        CarryTrees(_deltaTime);
    }

    /// <summary>떨림을 바로 지우고 나무를 제자리에 돌려놓는다.</summary>
    public void Stop()
    {
        Hide();
        ride.Clear();
    }

    public void Dispose()
    {
        Stop();
        for (int i = 0; i < LayerCount; i++)
        {
            if (null == layers[i]) continue;
            Destroy(layers[i].mesh);
            Destroy(layers[i].material);
            layers[i] = null;
        }
        Destroy(atlas);
        Destroy(root);
        atlas = null;
        root = null;
        slots.Clear();
        groundSlots.Clear();
        usedSlots = 0;
        map = null;
    }

    private static void Destroy(UnityEngine.Object _object)
    {
        if (null != _object) UnityEngine.Object.Destroy(_object);
    }

    private void Hide()
    {
        bActive = false;
        carried.Clear();
        carriedTrees.Clear();
        for (int i = 0; i < LayerCount; i++)
        {
            if (null != layers[i] && null != layers[i].renderer) layers[i].renderer.enabled = false;
        }
    }

    // // 준비

    private bool FindMaps()
    {
        if (null != layers[GroundLayer] && null != layers[GroundLayer].map) return true;

        // 바닥 차례: 바닥, 바닥 스텐실(그림 없음), 장식, 빛나는 장식. 하나라도 없는 숲이면 떨지 않는다.
        TileMapGenerator generator = map as TileMapGenerator;
        if (null == generator) return false;
        generator.GetVisualTilemapsForRun(floorBuffer, otherBuffer, otherBuffer);
        otherBuffer.Clear();
        if (4 != floorBuffer.Count) return false;

        if (null == root)
        {
            root = new GameObject("[NGPlus] TileTremble");
            atlas = new Texture2D(AtlasSize, AtlasSize, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_SRGB, UnityEngine.Experimental.Rendering.TextureCreationFlags.None)
            {
                name = "NGPlusTileTremble",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            // 옮겨 담지 않은 자리는 투명해야 한다
            atlas.SetPixelData(new byte[AtlasSize * AtlasSize * 4], 0);
            atlas.Apply(false, true);
        }
        SetLayer(GroundLayer, floorBuffer[0]);
        SetLayer(1, floorBuffer[2]);
        SetLayer(2, floorBuffer[3]);
        floorBuffer.Clear();
        return true;
    }

    private void SetLayer(int _index, Tilemap _map)
    {
        Layer layer = layers[_index];
        if (null == layer)
        {
            layer = new Layer { mesh = new Mesh { name = "NGPlusTileTremble", hideFlags = HideFlags.HideAndDontSave } };
            layer.mesh.MarkDynamic();
            GameObject child = new GameObject(0 == _index ? "Ground" : 1 == _index ? "Deco" : "BloomDeco");
            child.transform.SetParent(root.transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = layer.mesh;
            layer.renderer = child.AddComponent<MeshRenderer>();
            layer.renderer.shadowCastingMode = ShadowCastingMode.Off;
            layer.renderer.receiveShadows = false;
            layer.renderer.lightProbeUsage = LightProbeUsage.Off;
            layer.renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            layer.renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            layer.renderer.sortingLayerName = SortingLayer;
            layer.renderer.sortingOrder = SortingOrder + _index;
            layer.renderer.enabled = false;
            layers[_index] = layer;
        }

        layer.map = _map;
        layer.source = _map.GetComponent<TilemapRenderer>();
        layer.renderer.gameObject.layer = _map.gameObject.layer;
        layer.renderer.renderingLayerMask = layer.source.renderingLayerMask;
        layer.syncedFrom = null;
    }

    // 사본 재질을 타일맵 재질의 지금 값으로 맞춘다. 타일맵의 재질이 바뀌었을 때만 일한다(TileRowStripRenderer.SyncMaterials와 같은 방식).
    private void SyncMaterial(Layer _layer)
    {
        Material source = _layer.source.sharedMaterial;
        if (null == source || true == ReferenceEquals(source, _layer.syncedFrom)) return;

        _layer.syncedFrom = source;
        int kind = null != decoMaterial ? System.Array.IndexOf(RhythmShaders, source.shader.name) + 1 : 0;
        _layer.bRhythm = 0 < kind;
        Material look = 0 < kind ? decoMaterial : source;
        if (null == _layer.material)
        {
            _layer.material = new Material(look) { name = "NGPlusTileTremble", hideFlags = HideFlags.HideAndDontSave };
            _layer.renderer.sharedMaterial = _layer.material;
        }
        else
        {
            if (_layer.material.shader != look.shader) _layer.material.shader = look.shader;
            _layer.material.CopyPropertiesFromMaterial(look);
        }
        if (0 < kind)
        {
            _layer.material.CopyMatchingPropertiesFromMaterial(source);
            _layer.material.SetFloat(KindID, kind);
        }
        _layer.material.enableInstancing = false;
        _layer.material.mainTexture = atlas;

        // 타일맵의 속성 블록에는 원래 타일 그림도 들어 있어 통째로 넘기면 안 된다. 수치와 색만 재질에 옮긴다.
        if (false == _layer.source.HasPropertyBlock()) return;

        block ??= new MaterialPropertyBlock();
        _layer.source.GetPropertyBlock(block);
        Shader shader = _layer.material.shader;
        for (int p = 0; p < shader.GetPropertyCount(); p++)
        {
            int id = shader.GetPropertyNameId(p);
            switch (shader.GetPropertyType(p))
            {
                case ShaderPropertyType.Float:
                case ShaderPropertyType.Range:
                    if (true == block.HasFloat(id)) _layer.material.SetFloat(id, block.GetFloat(id));
                    break;
                case ShaderPropertyType.Color:
                    if (true == block.HasColor(id)) _layer.material.SetColor(id, block.GetColor(id));
                    break;
                case ShaderPropertyType.Vector:
                    if (true == block.HasVector(id)) _layer.material.SetVector(id, block.GetVector(id));
                    break;
            }
        }
    }

    // 범위 안 칸을 고른다. 뒤 칸(줄 번호가 큰 칸)부터 놓아 메쉬가 그 차례로 그려지게 한다.
    private bool PickCells(Vector3 _center, float _radius)
    {
        Vector3Int middle = map.WorldToCell(_center);
        // 칸 하나 차이는 등각 거리 0.707이다. 앞 칸까지 담을 여유를 둔다.
        int reach = Mathf.CeilToInt(_radius * 1.4143f) + 4;
        side = reach * 2 + 1;
        first = new Vector3Int(middle.x - reach, middle.y - reach, middle.z);
        int count = side * side;
        if (cells.Length < count) cells = new Cell[count];
        for (int i = 0; i < LayerCount; i++)
        {
            if (layers[i].looks.Length < count) layers[i].looks = new Look[count];
            // 타일 그림의 피벗은 가운데이므로 왼쪽 아래는 반 칸씩 앞이다
            Vector3 anchor = layers[i].map.transform.TransformPoint(layers[i].map.CellToLocalInterpolated(layers[i].map.tileAnchor));
            layers[i].anchor = new Vector2(anchor.x, anchor.y) - Vector2.one * (TileSize * 0.5f / PixelsPerUnit);
        }

        bool bAny = false;
        for (int i = 0; i < count; i++)
        {
            Vector3Int position = first + new Vector3Int(i % side, i / side, 0);
            Vector3 world = map.CellToWorld(position);
            float dx = world.x - _center.x;
            float dy = (world.y - _center.y) * 2f;
            float distance = Mathf.Sqrt(dx * dx + dy * dy) / _radius;
            bool bGood = false == map.IsWaterTile(position);
            for (int l = 0; l < LayerCount; l++)
            {
                // 그림을 옮겨 담을 수 없는 칸은 통째로 빼 둔다(덮인 장식이 사라지지 않게)
                if (true == bGood && distance <= 1.5f) bGood = Read(layers[l], position, i);
                else layers[l].looks[i].slot = -1;
            }
            bGood = bGood && 0 <= layers[GroundLayer].looks[i].slot;
            bool bLifted = bGood && distance <= 1f;
            bAny |= bLifted;
            cells[i] = new Cell
            {
                position = position,
                // 옮겨 담을 수 있는 나머지 칸은 일단 앞 칸 후보다
                kind = bLifted ? Kind.Lifted : bGood ? Kind.Front : Kind.None,
                distance = distance,
                toHole = Mathf.Clamp(-dx / Mathf.Max(0.8f, Mathf.Sqrt(dx * dx + dy * dy)), -1f, 1f),
                angle = new Vector2(dx, dy) / Mathf.Max(0.001f, distance * _radius),
                seed = Hash(position.x, position.y, 77),
                grip = Mathf.Lerp(GripMin, GripMax, Hash(position.x, position.y, 78)),
                bDirty = true,
            };
        }
        if (false == bAny) return false;

        for (int i = 0; i < count; i++)
        {
            int x = i % side;
            int y = i / side;
            if (Kind.Lifted == cells[i].kind)
            {
                cells[i].bCovered = IsCovered(x, y);
                // 옆면을 통째로 그리면 바로 앞 세 칸 밑에 깔린다. 그 칸들도 제 앞이 다 덮인 칸이어야 경계의 빈 점 사이로 비치지 않는다
                cells[i].bWhole = true == cells[i].bCovered && IsCovered(x - 1, y) && IsCovered(x, y - 1) && IsCovered(x - 1, y - 1);
            }
            else if (Kind.Front == cells[i].kind && false == (IsLifted(x + 1, y) || IsLifted(x, y + 1) || IsLifted(x + 1, y + 1) || IsLifted(x + 2, y + 1) || IsLifted(x + 1, y + 2)))
            {
                cells[i].kind = Kind.None;
            }
        }

        drawn.Clear();
        lifted.Clear();
        for (int i = 0; i < count; i++)
        {
            if (Kind.None == cells[i].kind) continue;
            drawn.Add(i);
            if (Kind.Lifted == cells[i].kind) lifted.Add(i);
        }
        return true;
    }

    // 앞 칸들이 모두 떨리는 칸이라, 이 칸의 윗변 아래를 다 덮는지
    private bool IsCovered(int _x, int _y)
    {
        return IsLifted(_x, _y) && IsLifted(_x - 1, _y) && IsLifted(_x, _y - 1) && IsLifted(_x - 1, _y - 1) && IsLifted(_x - 2, _y - 1) && IsLifted(_x - 1, _y - 2);
    }

    private bool IsLifted(int _x, int _y)
    {
        return 0 <= _x && 0 <= _y && _x < side && _y < side && Kind.Lifted == cells[_x + _y * side].kind;
    }

    private int IndexOf(Vector3Int _position)
    {
        int x = _position.x - first.x;
        int y = _position.y - first.y;
        return 0 <= x && 0 <= y && x < side && y < side ? x + y * side : -1;
    }

    // 칸의 그림과 색을 읽는다. 그림을 옮겨 담지 못하면 거짓(그림이 없는 것은 참).
    private bool Read(Layer _layer, Vector3Int _position, int _index)
    {
        Sprite sprite = _layer.map.GetSprite(_position);
        int slot = -1;
        if (null != sprite)
        {
            slot = SlotOf(sprite, layers[GroundLayer] == _layer);
            if (0 > slot || false == _layer.map.GetTransformMatrix(_position).isIdentity)
            {
                _layer.looks[_index].slot = -1;
                return false;
            }
        }

        Color color = 0 <= slot ? _layer.map.GetColor(_position) * _layer.map.color : Color.white;
        if (_layer.looks[_index].slot != slot || _layer.looks[_index].color != color) cells[_index].bDirty = true;
        _layer.looks[_index] = new Look { slot = slot, color = color };
        return true;
    }

    // 타일 그림을 모음 그림에 옮겨 담고 자리 번호를 돌려준다. 바닥 그림은 윗면과 옆면을 나눠 두 자리에 담는다.
    private int SlotOf(Sprite _sprite, bool _bGround)
    {
        Dictionary<Sprite, int> known = _bGround ? groundSlots : slots;
        if (true == known.TryGetValue(_sprite, out int slot)) return slot;

        slot = -1;
        Rect rect = _sprite.rect;
        Texture2D texture = _sprite.texture;
        bool bFits = null != texture && false == _sprite.packed && PixelsPerUnit == _sprite.pixelsPerUnit && TileSize == rect.width && TileSize == rect.height
            && _sprite.pivot == Vector2.one * (TileSize * 0.5f) && texture.graphicsFormat == atlas.graphicsFormat;
        int need = _bGround ? 2 : 1;
        if (true == bFits && usedSlots + need <= AtlasSide * AtlasSide)
        {
            slot = usedSlots;
            usedSlots += need;
            if (false == _bGround) CopyPart(texture, rect, 0, TileSize, 0, TileSize, slot);
            else
            {
                // 여백은 원래 텍스처처럼 끝 텍셀이 이어진다
                int edge = TopEdge(0);
                for (int e = 0; e < 2; e++)
                {
                    int from = 0 == e ? 0 : TileSize - 1;
                    int to = 0 == e ? -1 : TileSize;
                    CopyPart(texture, rect, from, 1, edge, TileSize - edge, slot, to);
                    CopyPart(texture, rect, from, 1, edge - TileSize / 2, TileSize / 2, slot + 1, to);
                }
            }
            for (int c = 0; c < Columns && true == _bGround; c++)
            {
                int edge = TopEdge(c);
                CopyPart(texture, rect, c * 2, 2, edge, TileSize - edge, slot);
                // 옆면은 두 칸 앞 윗면의 아랫변까지(16줄)만. 원래 그림의 맨 아랫줄은 그 앞 칸으로 한 줄 넘쳐, 앞 칸 그림의 빈 점 사이로 비친다
                CopyPart(texture, rect, c * 2, 2, edge - TileSize / 2, TileSize / 2, slot + 1);
                // 돌풍 셰이더(GroundWindGustLit)는 바로 옆 텍셀을 읽는다. 옆 줄과 윗면이 시작되는 높이가 달라 비게 되는 한 점씩을 채워 둔다
                // (윗면의 아랫변은 여전히 2px에 한 줄씩 비스듬하고, 옆면의 점은 제 윗면이 덮는다).
                if (Columns - 1 == c) continue;
                int next = TopEdge(c + 1);
                if (next < edge)
                {
                    CopyPart(texture, rect, c * 2 + 1, 1, next, 1, slot);
                    CopyPart(texture, rect, c * 2 + 2, 1, next, 1, slot + 1);
                }
                else if (edge < next)
                {
                    CopyPart(texture, rect, c * 2 + 2, 1, edge, 1, slot);
                    CopyPart(texture, rect, c * 2 + 1, 1, edge, 1, slot + 1);
                }
            }
        }
        known.Add(_sprite, slot);
        return slot;
    }

    private void CopyPart(Texture2D _from, Rect _rect, int _x, int _width, int _y, int _height, int _slot)
    {
        CopyPart(_from, _rect, _x, _width, _y, _height, _slot, _x);
    }

    // _toX: 자리 안에서 놓을 가로 위치(-1과 TileSize는 양옆 여백)
    private void CopyPart(Texture2D _from, Rect _rect, int _x, int _width, int _y, int _height, int _slot, int _toX)
    {
        Graphics.CopyTexture(_from, 0, 0, (int)_rect.x + _x, (int)_rect.y + _y, _width, _height, atlas, 0, 0, _slot % AtlasSide * SlotSize + 1 + _toX, _slot / AtlasSide * SlotSize + _y);
    }

    // 마름모의 비스듬한 변. 가운데에서 멀수록 위아래가 한 줄씩 줄어든다.
    private static int Slope(int _column)
    {
        return _column < Columns / 2 ? Columns / 2 - 1 - _column : _column - Columns / 2;
    }

    // 윗면이 시작되는 줄(그 아래는 앞 칸이 가리거나 옆면이다)
    private static int TopEdge(int _column)
    {
        return TileSize / 2 + 1 + Slope(_column);
    }

    // // 떨림

    private void Refresh(int _part)
    {
        for (int n = _part; n < drawn.Count; n += RefreshParts)
        {
            int i = drawn[n];
            // 바닥은 바뀌지 않는다. 옮겨 담지 못하는 새 장식은 원래 장식이 덮인 채로 남는다(이 숲들의 장식은 모두 옮겨 담긴다).
            for (int l = GroundLayer + 1; l < LayerCount; l++) Read(layers[l], cells[i].position, i);
        }
    }

    // 한 걸음 계산한다. _burstAge가 0 이상이면 터진 뒤다. _bDraw면 이 걸음을 그린다(그릴 때만 쓰는 떨림을 계산한다).
    private void Simulate(int _step, float _age, float _burstAge, bool _bDraw)
    {
        bool bBurst = 0f <= _burstAge;
        float growth = VFX_NGPlusBlackHole.GrowthAt(_age);
        float wind = Mathf.Clamp01((_age - duration + VFX_NGPlusBlackHole.WindTime) / VFX_NGPlusBlackHole.WindTime);
        wind *= wind;

        for (int n = 0; n < lifted.Count; n++)
        {
            int i = lifted[n];
            ref Cell cell = ref cells[i];
            // 블랙홀이 자라며 힘이 닿는 곳이 가운데부터 넓어진다
            float reached = Mathf.Clamp01((growth * 1.15f - cell.distance) / 0.15f);
            float power = bBurst ? 0f : reached * strength * Mathf.Lerp(EdgePower, 1f, 1f - cell.distance);

            // 힘의 뭉텅이. 거리 쪽으로 밀리며 읽어 가운데로 흘러들고, 방향마다 달라 고른 고리로 보이지 않는다
            // (천천히 바뀌므로 칸을 나눠 SwellParts번에 한 번씩 계산한다)
            if (0 == (n + _step) % SwellParts)
            {
                float flow = Noise(cell.distance * radius * SwellSize + _age * SwellSpeed, cell.angle.x * 1.9f + seedBase, cell.angle.y * 1.9f + _age * 0.3f);
                cell.swell = Mathf.SmoothStep(0f, 1f, (flow - 0.3f) / 0.45f);
            }
            float swell = cell.swell;
            float pull = power * (PullBase + PullSwell * swell + PullWind * wind);
            if (PullKnee < pull) pull = PullKnee + (pull - PullKnee) * PullKneeRatio;

            float left = HeightAt(i - 1 + side, cell.height);
            float right = HeightAt(i + 1 - side, cell.height);
            float around = (HeightAt(i - 1, cell.height) + HeightAt(i + 1, cell.height) + HeightAt(i - side, cell.height) + HeightAt(i + side, cell.height)) * 0.25f;

            float grip = Mathf.Max(0.5f, cell.grip * (1f - wind) - DragRatio * around);
            if (0f < cell.slipLeft) cell.slipLeft -= SimTime;
            else if (true == cell.bLoose && 0f == wind && 2f < cell.height)
            {
                float turn = _age / SlipBeat + cell.seed;
                int beat = Mathf.FloorToInt(turn);
                if ((turn - beat) * SlipBeat < SimTime && Hash(cell.position.x, cell.position.y, seedBase + 9000 + beat) < SlipChance) cell.slipLeft = SlipTime * (0.7f + 0.6f * cell.seed);
            }

            if (0f < cell.slipLeft) cell.bLoose = false;
            else if (false == cell.bLoose && grip < pull)
            {
                cell.bLoose = true;
                cell.speed = Mathf.Max(cell.speed, TearSpeed * (0.5f + 0.5f * cell.seed) * Mathf.Clamp01(power + 0.3f));
                cell.tiltSpeed += (cell.toHole * 0.7f + KickOf(cell, _step) * 0.6f) * TiltKick;
            }
            else if (true == cell.bLoose && pull < grip * ReleaseRatio) cell.bLoose = false;

            if (true == bBurst && false == cell.bHopped && HopDelay + cell.distance * HopSpread <= _burstAge)
            {
                cell.bHopped = true;
                cell.speed = Mathf.Max(cell.speed, HopSpeed * Mathf.Sqrt(strength * (1f - 0.75f * cell.distance) * (0.6f + 0.4f * cell.seed)));
                cell.tiltSpeed += (cell.toHole + KickOf(cell, _step) * 0.5f) * TiltKick;
            }

            // 떠 있을 높이로 끌리며 출렁이거나, 놓여서 떨어진다
            if (true == cell.bLoose) cell.speed += (FloatStiffness * (0.75f + 0.5f * cell.seed) * (pull - cell.height) + LinkStiffness * (around - cell.height) - FloatDamping * cell.speed) * SimTime;
            else if (0f < cell.height || 0f < cell.speed) cell.speed -= Gravity * SimTime;
            cell.height += cell.speed * SimTime;
            if (0f >= cell.height)
            {
                cell.height = 0f;
                if (-BounceSpeed > cell.speed)
                {
                    cell.speed *= -BounceRatio;
                    cell.tiltSpeed += KickOf(cell, _step) * TiltKick;
                }
                else cell.speed = 0f;
            }
            else if (MaxLift < cell.height)
            {
                cell.height = MaxLift;
                cell.speed = Mathf.Min(0f, cell.speed);
            }

            if (true == _bDraw)
            {
                // 떨림. 붙어 있을 때는 버티는 힘에 가까워질수록, 떠 있을 때는 당기는 힘만큼 세다
                float strain = true == cell.bLoose ? 1f : Mathf.Clamp01(pull / grip);
                float shake = Noise(_age * ShiverRate * (0.75f + 0.5f * cell.seed), cell.position.x * 7.3f, cell.position.y * 5.1f) * 2f - 1f;
                cell.shiver = shake * ShiverHeight * strain * Mathf.Sqrt(power) * (0.5f + 0.5f * swell + 0.4f * wind);
            }

            float lean = Mathf.Clamp(cell.toHole * TiltToHole * cell.height + (right - left) * TiltToNeighbor, -TiltMax, TiltMax);
            cell.tiltSpeed += ((lean - cell.tilt) * TiltStiffness - cell.tiltSpeed * TiltDamping) * SimTime;
            cell.tilt = Mathf.Clamp(cell.tilt + cell.tiltSpeed * SimTime, -TiltMax, TiltMax);
        }
    }

    // 뜯기거나 부딪칠 때 기우는 쪽(-1 ~ 1)
    private float KickOf(in Cell _cell, int _step)
    {
        return Hash(_cell.position.x, _cell.position.y, seedBase + _step) * 2f - 1f;
    }

    // 옆 칸의 높이. 들리지 않는 칸(물가·범위 밖)이면 _own을 돌려줘 끌어내리지 않게 한다.
    private float HeightAt(int _index, float _own)
    {
        return 0 <= _index && _index < side * side && Kind.Lifted == cells[_index].kind ? cells[_index].height : _own;
    }

    // 계산한 높이를 조각마다 정수 픽셀로 바꾼다
    private void Show()
    {
        // 번호가 작은 칸이 앞이므로 앞 칸의 높이가 먼저 정해진다. 왼쪽 앞 칸은 이 칸의 왼쪽 절반을, 오른쪽 앞 칸은 오른쪽 절반을 가린다.
        for (int n = 0; n < lifted.Count; n++)
        {
            int i = lifted[n];
            ref Cell cell = ref cells[i];
            Lifts leftFront = cells[i - 1].shown;
            Lifts rightFront = cells[i - side].shown;
            float height = cell.height + cell.shiver;
            // 땅에 놓인 칸은 기울지 않는다. 조금 뜬 칸은 한쪽 모서리가 땅에 닿은 만큼만 기운다
            float tilt = Mathf.Clamp(cell.tilt, -cell.height, cell.height);
            Lifts lifts = new Lifts
            {
                a = ToPixels(height - tilt * 0.75f, leftFront.c),
                b = ToPixels(height - tilt * 0.25f, leftFront.d),
                c = ToPixels(height + tilt * 0.25f, rightFront.a),
                d = ToPixels(height + tilt * 0.75f, rightFront.b),
            };
            cell.lift = (lifts.b + lifts.c + 1) / 2;
            if (true == lifts.Same(cell.shown)) continue;

            cell.moved |= (lifts.a != cell.shown.a ? 1 : 0) | (lifts.b != cell.shown.b ? 2 : 0) | (lifts.c != cell.shown.c ? 4 : 0) | (lifts.d != cell.shown.d ? 8 : 0);
            cell.shown = lifts;
        }
    }

    private static int ToPixels(float _height, int _front)
    {
        return Mathf.Clamp(Mathf.FloorToInt(_height + 0.5f), 0, Mathf.Min(MaxLift, _front + MaxStep));
    }

    private void ClearDirty()
    {
        for (int n = 0; n < drawn.Count; n++)
        {
            cells[drawn[n]].bDirty = false;
            cells[drawn[n]].moved = 0;
        }
    }

    private void CarryTrees(float _deltaTime)
    {
        if (0 < ride.Count) ride.Tick(_deltaTime);
        for (int i = carried.Count - 1; 0 <= i; i--)
        {
            Carried entry = carried[i];
            if (null == entry.tree || entry.reuse != entry.tree.ReuseCount || true == entry.tree.IsPooled)
            {
                carriedTrees.Remove(entry.tree);
                carried[i] = carried[carried.Count - 1];
                carried.RemoveAt(carried.Count - 1);
                continue;
            }

            // 칸이 밀어 올리면 바로 들리고, 칸이 먼저 내려가면 나무는 제 무게로 떨어진다
            int lift = cells[entry.cell].lift;
            if (0 < lift && ride.HeightOf(entry.tree) < lift) ride.Hold(entry.tree, lift);
        }
    }

    // 부드럽게 이어지는 0 ~ 1 잡음
    private static float Noise(float _x, float _y, float _z)
    {
        int x = Mathf.FloorToInt(_x);
        int y = Mathf.FloorToInt(_y);
        int z = Mathf.FloorToInt(_z);
        float u = _x - x;
        float v = _y - y;
        float w = _z - z;
        u *= u * (3f - 2f * u);
        v *= v * (3f - 2f * v);
        w *= w * (3f - 2f * w);
        float near = Mathf.Lerp(Mathf.Lerp(Hash(x, y, z), Hash(x + 1, y, z), u), Mathf.Lerp(Hash(x, y + 1, z), Hash(x + 1, y + 1, z), u), v);
        float far = Mathf.Lerp(Mathf.Lerp(Hash(x, y, z + 1), Hash(x + 1, y, z + 1), u), Mathf.Lerp(Hash(x, y + 1, z + 1), Hash(x + 1, y + 1, z + 1), u), v);
        return Mathf.Lerp(near, far, w);
    }

    // 자리와 차례로 정해지는 0 ~ 1 값(전역 난수를 쓰지 않는다)
    private static float Hash(int _x, int _y, int _z)
    {
        unchecked
        {
            uint h = (uint)_x * 374761393u + (uint)_y * 668265263u + (uint)_z * 2147483647u + 144665u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            h *= 2246822519u;
            return ((h ^ (h >> 13)) & 0xFFFFFFu) / 16777216f;
        }
    }

    // // 메쉬

    // 칸마다 사각형을 어디에 얼마나 둘지 정한다. 뒤 줄(칸 번호의 합이 큰 줄)부터 놓아 그 차례로 그려지게 한다. 떨리는 동안에는 자리와 그림만 바뀐다.
    private void BuildTopology(Layer _layer, int _index)
    {
        int quads = 0;
        if (_layer.starts.Length < side * side) _layer.starts = new int[side * side];
        for (int row = side * 2 - 2; 0 <= row; row--)
        {
            for (int x = Mathf.Max(0, row - side + 1); x <= Mathf.Min(row, side - 1); x++)
            {
                int i = x + (row - x) * side;
                _layer.starts[i] = quads;
                if (Kind.None == cells[i].kind) continue;
                if (Kind.Front == cells[i].kind) quads += GroundLayer == _index ? Columns : 1;
                else if (GroundLayer != _index) quads += Pieces;
                else quads += (true == cells[i].bWhole ? Pieces : Columns) + (true == cells[i].bCovered ? Pieces : Columns);
            }
        }

        if (_layer.vertices.Length < quads * 4)
        {
            int size = Mathf.NextPowerOfTwo(quads * 4);
            _layer.vertices = new Vector3[size];
            _layer.uvs = new Vector2[size];
            _layer.colors = new Color32[size];
            _layer.rests = new Vector3[size];
            _layer.triangles = new int[size / 4 * 6];
            for (int q = 0; q < size / 4; q++)
            {
                _layer.triangles[q * 6] = q * 4;
                _layer.triangles[q * 6 + 1] = q * 4 + 1;
                _layer.triangles[q * 6 + 2] = q * 4 + 2;
                _layer.triangles[q * 6 + 3] = q * 4;
                _layer.triangles[q * 6 + 4] = q * 4 + 2;
                _layer.triangles[q * 6 + 5] = q * 4 + 3;
            }
        }

        _layer.quads = quads;
        _layer.mesh.Clear();
        _layer.mesh.indexFormat = quads * 4 > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        if (0 == quads) return;

        System.Array.Clear(_layer.vertices, 0, quads * 4);
        _layer.mesh.SetVertices(_layer.vertices, 0, quads * 4);
        _layer.mesh.SetTriangles(_layer.triangles, 0, quads * 6, 0, false);
    }

    // 바뀐 칸만 다시 쓴다
    private void Write(Layer _layer, int _index)
    {
        if (0 == _layer.quads) return;

        _layer.bMoved = false;
        _layer.bRepainted = false;
        for (int n = 0; n < drawn.Count; n++)
        {
            int i = drawn[n];
            if (false == cells[i].bDirty)
            {
                if (0 != cells[i].moved && 0 <= _layer.looks[i].slot) Move(_layer, _index, i);
                continue;
            }

            _layer.bMoved = true;
            _layer.bRepainted = true;
            _layer.written = _layer.starts[i];
            Vector3Int position = cells[i].position;
            float left = _layer.anchor.x + (position.x - position.y) * 0.5f;
            float bottom = _layer.anchor.y + (position.x + position.y) * 0.25f;
            Look look = _layer.looks[i];
            if (Kind.Front == cells[i].kind)
            {
                // 바닥은 윗변 위로 삐져나온 풀잎만
                if (GroundLayer != _index) Quad(_layer, look.slot, look.color, left, bottom, 0, TileSize, 0, TileSize, 0);
                else for (int c = 0; c < Columns; c++) Quad(_layer, look.slot, look.color, left, bottom, c * 2, c * 2 + 2, TileSize - Slope(c), TileSize, 0);
                continue;
            }

            Lifts lifts = cells[i].shown;
            const int Width = PieceColumns * 2;
            if (GroundLayer == _index)
            {
                if (true == cells[i].bWhole)
                {
                    for (int p = 0; p < Pieces; p++) Quad(_layer, look.slot + 1, look.color * ShadeOf(lifts[p]), left, bottom, p * Width, p * Width + Width, 0, TileSize, lifts[p]);
                }
                else
                {
                    // 제자리 아랫변까지만, 들린 만큼
                    for (int c = 0; c < Columns; c++)
                    {
                        int lift = lifts[c / PieceColumns];
                        Quad(_layer, look.slot + 1, look.color * ShadeOf(lift), left, bottom, c * 2, c * 2 + 2, TopEdge(c) - lift, TopEdge(c), lift);
                    }
                }
                if (false == cells[i].bCovered)
                {
                    for (int c = 0; c < Columns; c++) Quad(_layer, look.slot, look.color, left, bottom, c * 2, c * 2 + 2, TopEdge(c), TileSize, lifts[c / PieceColumns]);
                    continue;
                }
            }
            for (int p = 0; p < Pieces; p++) Quad(_layer, look.slot, look.color, left, bottom, p * Width, p * Width + Width, 0, TileSize, lifts[p]);
        }
        if (false == _layer.bMoved) return;

        int count = _layer.quads * 4;
        _layer.mesh.SetVertices(_layer.vertices, 0, count, MeshUpdateFlags.DontRecalculateBounds);
        if (true == _layer.bRhythm) _layer.mesh.SetUVs(1, _layer.rests, 0, count, MeshUpdateFlags.DontRecalculateBounds);
        if (false == _layer.bRepainted) return;

        _layer.mesh.SetUVs(0, _layer.uvs, 0, count, MeshUpdateFlags.DontRecalculateBounds);
        _layer.mesh.SetColors(_layer.colors, 0, count, MeshUpdateFlags.DontRecalculateBounds);
    }

    // 높이만 바뀐 칸. 사각형의 차례는 Write와 같다. 바뀐 조각의 높이와, 바닥 옆면의 그늘·드러난 길이만 고친다.
    private void Move(Layer _layer, int _index, int _cell)
    {
        ref Cell cell = ref cells[_cell];
        Look look = _layer.looks[_cell];
        float bottom = _layer.anchor.y + (cell.position.x + cell.position.y) * 0.25f;
        float slotY = (look.slot + 1) / AtlasSide * SlotSize;
        int sides = _layer.starts[_cell];
        int tops = sides + (GroundLayer != _index ? 0 : true == cell.bWhole ? Pieces : Columns);
        bool bTopWhole = GroundLayer != _index || true == cell.bCovered;
        _layer.bMoved = true;
        _layer.bRepainted |= GroundLayer == _index;

        for (int p = 0; p < Pieces; p++)
        {
            if (0 == (cell.moved & 1 << p)) continue;

            int lift = cell.shown[p];
            if (GroundLayer == _index)
            {
                Color32 color = look.color * ShadeOf(lift);
                if (true == cell.bWhole)
                {
                    Raise(_layer, sides + p, bottom, 0, TileSize, lift);
                    Paint(_layer, sides + p, color);
                }
                else
                {
                    for (int c = p * PieceColumns; c < (p + 1) * PieceColumns; c++)
                    {
                        int edge = TopEdge(c);
                        Raise(_layer, sides + c, bottom, edge - lift, edge, lift);
                        Paint(_layer, sides + c, color);
                        float v0 = (slotY + (edge - lift)) / AtlasSize;
                        _layer.uvs[(sides + c) * 4].y = v0;
                        _layer.uvs[(sides + c) * 4 + 3].y = v0;
                    }
                }
            }

            if (true == bTopWhole) Raise(_layer, tops + p, bottom, 0, TileSize, lift);
            else for (int c = p * PieceColumns; c < (p + 1) * PieceColumns; c++) Raise(_layer, tops + c, bottom, TopEdge(c), TileSize, lift);
        }
    }

    private static void Raise(Layer _layer, int _quad, float _bottom, int _y0, int _y1, int _lift)
    {
        int v = _quad * 4;
        float y0 = _bottom + (_y0 + _lift) / PixelsPerUnit;
        float y1 = _bottom + (_y1 + _lift) / PixelsPerUnit;
        _layer.vertices[v].y = y0;
        _layer.vertices[v + 1].y = y1;
        _layer.vertices[v + 2].y = y1;
        _layer.vertices[v + 3].y = y0;
        if (false == _layer.bRhythm) return;

        for (int k = 0; k < 4; k++) _layer.rests[v + k].z = _lift / PixelsPerUnit;
    }

    private static void Paint(Layer _layer, int _quad, Color32 _color)
    {
        for (int k = 0; k < 4; k++) _layer.colors[_quad * 4 + k] = _color;
    }

    private static Color ShadeOf(int _lift)
    {
        return 0 == _lift ? Color.white : Color.Lerp(ThinShade, DeepShade, (_lift - 1) / (DeepLift - 1f));
    }

    // 그림의 [_x0, _x1) x [_y0, _y1)만 _lift만큼 들어 그린다(px). 그림이 없는 칸은 넓이 0으로 접는다.
    private static void Quad(Layer _layer, int _slot, Color32 _color, float _left, float _bottom, int _x0, int _x1, int _y0, int _y1, int _lift)
    {
        int v = _layer.written * 4;
        _layer.written++;
        if (0 > _slot)
        {
            Vector3 fold = new Vector3(_left, _bottom, 0f);
            for (int k = 0; k < 4; k++)
            {
                _layer.vertices[v + k] = fold;
                _layer.uvs[v + k] = Vector2.zero;
                _layer.colors[v + k] = _color;
            }
            return;
        }

        float x0 = _left + _x0 / PixelsPerUnit;
        float x1 = _left + _x1 / PixelsPerUnit;
        float y0 = _bottom + (_y0 + _lift) / PixelsPerUnit;
        float y1 = _bottom + (_y1 + _lift) / PixelsPerUnit;
        _layer.vertices[v] = new Vector3(x0, y0, 0f);
        _layer.vertices[v + 1] = new Vector3(x0, y1, 0f);
        _layer.vertices[v + 2] = new Vector3(x1, y1, 0f);
        _layer.vertices[v + 3] = new Vector3(x1, y0, 0f);

        float slotX = _slot % AtlasSide * SlotSize + 1;
        float slotY = _slot / AtlasSide * SlotSize;
        float u0 = (slotX + _x0) / AtlasSize;
        float u1 = (slotX + _x1) / AtlasSize;
        float v0 = (slotY + _y0) / AtlasSize;
        float v1 = (slotY + _y1) / AtlasSize;
        _layer.uvs[v] = new Vector2(u0, v0);
        _layer.uvs[v + 1] = new Vector2(u0, v1);
        _layer.uvs[v + 2] = new Vector2(u1, v1);
        _layer.uvs[v + 3] = new Vector2(u1, v0);
        Vector3 rest = new Vector3(_left, _bottom, _lift / PixelsPerUnit);
        for (int k = 0; k < 4; k++)
        {
            _layer.colors[v + k] = _color;
            _layer.rests[v + k] = rest;
        }
    }
}
