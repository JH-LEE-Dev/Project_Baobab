using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Tilemaps;

/// <summary>
/// 지진 물결(QuakeTileRipple)의 복제층(개별 모드 타일맵)을 "층 × 줄마다 한 덩어리 메쉬"로 대신 그린다. 그림은 복제층 타일맵과 같고
/// 그리기 준비만 싸다(TileRowStripRenderer와 같은 생각 - 바닥·물 타일맵 대신 지진 동안만 켜지는 복제층에 쓴다).
///
/// [왜]
///   복제층은 화면(+여유)의 칸을 통째로 옮겨 그리는 개별 모드 타일맵 여러 장이다. 개별 모드는 화면 안의 칸을 프레임마다 하나씩
///   준비해 그리므로 지진이 도는 동안 그리기 준비가 크게 늘어난다(실측 2026-12-01: 게임 카메라 약 2ms).
///
/// [어떻게 같은 그림이 되는가]
///   복제층은 칸을 옮기지 않고 피벗만 옮긴 사본 타일로 높이를 낸다(QuakeTileRipple [높이는 피벗을 옮긴 그림으로]). 그래서 정렬 위치는
///   칸 자리 그대로이고, 같은 정렬 순서의 복제층끼리는 "줄(칸 x + y) → 층의 앞뒤 밀림(SortNudge)" 순으로 그려진다.
///   - 층마다 줄 하나를 메쉬 하나로 만들고, 정렬 순서를 "묶음 시작 + (맨 뒤 줄부터의 차례) × SubSlots + 층 차례"로 준다.
///     묶음은 복제층 타일맵의 정렬 순서가 같은 층들이다(바닥·물·테두리·틈 빛·장식 / 물 장식 / 해안선).
///   - 줄 메쉬는 그 줄의 영역 칸마다 네모 한 칸(정점 4개) 자리를 미리 잡아 둔다. 칸의 타일이 바뀌면 그 자리의 정점만 고쳐 쓰고,
///     타일이 걷히면 넓이 0인 네모로 둔다. 텍스처가 달라질 때만 인덱스를 다시 짠다.
///   - 정점 위치·UV·색은 타일(그림 하나짜리 Tile)의 스프라이트와 칸 색 × 타일맵 색, 칸 변환으로 만든다 - 타일맵이 그 칸에 쓰는 값과 같다.
///
/// [복제층 타일맵에는 쓰지 않는다]
///   줄 메쉬가 그리는 물결은 QuakeTileRipple이 복제층 타일맵에 쓰지 않고, 같은 변경(옮겨 쓰기 · 바뀐 칸)을 이 클래스에만 넘긴다
///   (타일 쓰기가 물결 갱신에서 가장 큰 몫이다). 줄 메쉬를 보이는 동안 복제층 타일맵 렌더러는 꺼 둔다.
///   줄 메쉬로 같은 그림을 낼 수 없는 것을 만나거나(Tile이 아닌 타일, 네모가 아닌 스프라이트, 애니메이션 타일, 같은 묶음에서
///   비켜 놓인 층) 오류가 나면 그 물결은 받기를 그만두고(IsFeeding = false), QuakeTileRipple이 복제층 타일맵을 그 순간의 상태로
///   되살려(ReviveLiftTilemaps) 타일맵으로 그린다.
/// </summary>
public sealed class QuakeLiftStripRenderer
{
    // 한 줄 안에서 층의 앞뒤를 가르는 차례 수(층 차례 0 ~ SubSlots - 1).
    public const int SubSlots = 8;

    // 줄의 배열과 메쉬 버퍼를 자리 수보다 이만큼 넉넉하게 잡는다. 영역 크기가 지진마다 한두 칸씩 달라져도 다시 잡지 않게 한다.
    private const int SlotSlack = 4;
    // 같은 묶음의 층이 이보다 더 비켜 놓여 있으면(월드) 줄 순서로 같은 그림을 낼 수 없다. SortNudge(0.001)의 몇 배까지만 받는다.
    private const float MaxGroupOffset = 0.01f;

    [StructLayout(LayoutKind.Sequential)]
    private struct Vertex
    {
        public Vector3 position;
        public Color color;
        public Vector2 uv;
    }

    // 타일 하나의 그림(네모 한 장). 정점은 왼쪽 아래, 왼쪽 위, 오른쪽 아래, 오른쪽 위 차례다.
    private sealed class TileInfo
    {
        public bool bSupported;
        public bool bEmpty;
        public Sprite sprite;
        public Texture texture;
        public Vector2 p0, p1, p2, p3;
        public Vector2 uv0, uv1, uv2, uv3;
        public Color color;
        public Matrix4x4 transform;
    }

    private sealed class Row
    {
        public GameObject go;
        public MeshRenderer renderer;
        public Mesh mesh;
        public Vertex[] vertices = new Vertex[0];
        public sbyte[] slotTex = new sbyte[0];
        public int capacity;
        public int xStart;
        public int generation = -1;
        public int meshSlots = -1;
        public int dirtyMin = int.MaxValue;
        public int dirtyMax = -1;
        public bool bIndexDirty;
        public bool bBoundsDirty;
        public bool bQueued;
        public bool bHasBounds;
        public Vector3 boundsMin;
        public Vector3 boundsMax;
        // 오브젝트 · 렌더러에 마지막으로 넣은 값(같으면 다시 넣지 않는다 - 줄이 많아 엔진 호출 수가 준비 프레임 비용이 된다)
        public bool bRendererOn;
        public bool bGoActive;
        public bool bPropsSet;
        public int setGoLayer;
        public int setSortingLayer;
        public int setSortingOrder;
        public uint setRenderingMask;
    }

    private sealed class Layer
    {
        public Tilemap lift;
        public TilemapRenderer liftRenderer;
        public int sub;
        public bool bUniform;
        public int groupOrder;
        public int orderBase;
        public GameObject root;
        public Row[] rows = new Row[0];
        public readonly List<Texture> textures = new List<Texture>(8);
        public readonly List<Sprite> textureSprites = new List<Sprite>(8);
        public readonly List<Material> materials = new List<Material>(8);
        public Material syncedSource;
        public Vector3 anchor0;
        public Vector3 anchorX;
        public Vector3 anchorY;
        public Matrix4x4 orientation;
        public bool bOrientationIdentity;
        public Color mapColor;
        public bool bHasTiles;
        public bool bWantEnabled;
        public int generation = -1;
        // 이번 지진에서 줄에 넣을 값(복제층 타일맵 · 렌더러에서 층마다 한 번만 읽는다)
        public int propsGeneration = -1;
        public int goLayer;
        public int sortingLayerId;
        public uint renderingMask;
    }

    private sealed class ReferenceComparer<T> : IEqualityComparer<T> where T : class
    {
        public bool Equals(T _a, T _b) => ReferenceEquals(_a, _b);
        public int GetHashCode(T _value) => RuntimeHelpers.GetHashCode(_value);
    }

    private static readonly VertexAttributeDescriptor[] VertexLayout =
    {
        new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
        new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
    };

    // 경계는 직접 넣는다. 인덱스 검증은 끄지 않는다(어긋나면 엔진이 오류로 알려 준다).
    private const MeshUpdateFlags UpdateFlags = MeshUpdateFlags.DontRecalculateBounds;

    /// <summary>끄면 다음 지진부터 줄 메쉬를 쓰지 않고 복제층 타일맵으로 그린다(비교·문제 확인용).</summary>
    public static bool bEnabled = true;

    /// <summary>지금 만들어져 있는 인스턴스(비교·진단용). 없으면 null.</summary>
    public static QuakeLiftStripRenderer Current { get; private set; }

    // // 내부 의존성
    private readonly List<Layer> layers = new List<Layer>(12);
    private readonly Dictionary<Tilemap, Layer> layerOf = new Dictionary<Tilemap, Layer>(12, new ReferenceComparer<Tilemap>());
    private readonly Dictionary<TileBase, TileInfo> tileInfos = new Dictionary<TileBase, TileInfo>(512, new ReferenceComparer<TileBase>());
    private readonly List<Row> dirtyRows = new List<Row>(512);
    private readonly List<Layer> dirtyRowLayers = new List<Layer>(512);
    private readonly List<int> dirtyRowIndices = new List<int>(512);
    // 지금 옮겨 쓰고 있는 층(올리기를 밀어 둔 줄이 있을 수 있는 층)
    private Layer copyLayer;
    private readonly List<Material> materialScratch = new List<Material>(8);
    private readonly List<int> groupOrders = new List<int>(4);
    private readonly SecondarySpriteTexture[] secondaryScratch = new SecondarySpriteTexture[8];
    private readonly int[] texStart = new int[128];
    private readonly int[] texCount = new int[128];
    private readonly SubMeshDescriptor[] subMeshScratch = new SubMeshDescriptor[128];
    private ushort[] indexScratch = new ushort[1024];
    private BoundsInt region;
    private int rowMin;
    private int rowCount;
    private int generation;
    // 이번 지진을 줄 메쉬로 그릴 수 있는지(변경을 받아 메쉬에 옮기는 중).
    private bool bFeeding;
    // 지진이 복제층을 보이라고 했는지.
    private bool bVisible;
    // 줄 메쉬(true)와 복제층 타일맵(false) 가운데 어느 쪽으로 그릴지(비교·진단용).
    private bool bShowStrips = true;
    private bool bHooked;
    private bool bLinearColor;
    private bool bFailureLogged;

    public bool IsFeeding => bFeeding;

    /// <summary>지진이 복제층을 보이라고 한 상태인지(줄 메쉬든 복제층 타일맵이든 화면에 나와 있다).</summary>
    public bool IsVisible => bVisible;

    /// <summary>지금 줄 메쉬가 화면에 그려지고 있는지.</summary>
    public bool IsShowingStrips => bFeeding && bVisible && bShowStrips;

    /// <summary>
    /// 새 지진의 영역을 받아 준비한다. 쓸 수 없는 조건이면 false(그 지진은 복제층 타일맵으로 그린다).
    /// 이어서 AddLayer로 층을 모두 알리고 Seal로 마친다.
    /// </summary>
    public bool Begin(BoundsInt _region, bool _bAllowed)
    {
        Hide();
        bFeeding = false;
        bVisible = false;
        generation++;
        copyLayer = null;
        layers.Clear();
        layerOf.Clear();
        dirtyRows.Clear();
        dirtyRowLayers.Clear();
        dirtyRowIndices.Clear();

        if (false == bEnabled || false == _bAllowed) return false;
        // 줄 메쉬는 SRP 배처 경로에서만 스프라이트 색이 채워진다(TileRowStripRenderer [재질] 참고)
        if (false == GraphicsSettings.useScriptableRenderPipelineBatching) return false;
        if (0 >= _region.size.x || 0 >= _region.size.y) return false;

        region = _region;
        bLinearColor = ColorSpace.Linear == QualitySettings.activeColorSpace;
        rowMin = _region.xMin + _region.yMin;
        rowCount = _region.size.x + _region.size.y - 1;
        bFeeding = true;
        Current = this;
        return true;
    }

    /// <summary>
    /// 복제층 하나를 알린다. _sub는 같은 줄 안에서 그려지는 차례(작을수록 먼저 - 복제층의 앞뒤 밀림 순서와 같아야 한다),
    /// _bUniform은 텍스처가 한 장뿐인 층(테두리·틈 빛)이다 - 칸이 처음 채워질 때마다 인덱스를 다시 짜지 않게 자리를 미리 다 잡는다.
    /// </summary>
    public void AddLayer(Tilemap _lift, int _sub, bool _bUniform)
    {
        if (false == bFeeding || null == _lift) return;

        TilemapRenderer liftRenderer = _lift.GetComponent<TilemapRenderer>();
        if (null == liftRenderer || _sub < 0 || _sub >= SubSlots || layerOf.ContainsKey(_lift))
        {
            MarkUnsupported();
            return;
        }

        Layer layer = FindPooledLayer(_lift);
        layer.lift = _lift;
        layer.liftRenderer = liftRenderer;
        layer.sub = _sub;
        layer.bUniform = _bUniform;
        layer.groupOrder = liftRenderer.sortingOrder;
        layer.bHasTiles = false;
        layer.bWantEnabled = false;
        layer.generation = generation;
        layers.Add(layer);
        layerOf.Add(_lift, layer);
    }

    /// <summary>층을 다 알린 뒤 묶음마다 정렬 순서 범위를 정한다.</summary>
    public void Seal()
    {
        if (false == bFeeding) return;

        groupOrders.Clear();
        for (int l = 0; l < layers.Count; l++)
        {
            if (false == groupOrders.Contains(layers[l].groupOrder)) groupOrders.Add(layers[l].groupOrder);
        }

        groupOrders.Sort();
        if (0 == groupOrders.Count)
        {
            MarkUnsupported();
            return;
        }

        int span = rowCount * SubSlots;
        // 정렬 순서는 16비트 범위다
        if ((long)groupOrders[0] + (long)span * groupOrders.Count > short.MaxValue)
        {
            MarkUnsupported();
            return;
        }

        for (int l = 0; l < layers.Count; l++)
        {
            Layer layer = layers[l];
            layer.orderBase = groupOrders[0] + groupOrders.IndexOf(layer.groupOrder) * span;
            PrepareLayer(layer);
        }

        // 지난 지진에서 쓰고 이번에는 없는 층의 오브젝트는 감춘다
        for (int p = 0; p < pooled.Count; p++)
        {
            if (pooled[p].generation != generation && null != pooled[p].root) pooled[p].root.SetActive(false);
        }
    }

    // 줄 메쉬는 그리기 전용이다. 여기서 난 오류가 지진 로직(복제층 타일맵 쓰기 포함)을 끊으면 안 되므로, 잡아서 이 지진을 복제층 타일맵으로 돌린다.
    private void Fail(System.Exception _exception)
    {
        if (false == bFailureLogged)
        {
            bFailureLogged = true;
            Debug.LogException(_exception);
        }

        for (int i = 0; i < dirtyRows.Count; i++) dirtyRows[i].bQueued = false;
        dirtyRows.Clear();
        dirtyRowLayers.Clear();
        dirtyRowIndices.Clear();
        MarkUnsupported();
    }

    /// <summary>이 지진은 줄 메쉬로 같은 그림을 낼 수 없다. 복제층 타일맵으로 그린다.</summary>
    public void MarkUnsupported()
    {
        if (false == bFeeding) return;

        bFeeding = false;
        Apply();
    }

    /// <summary>복제층에 옮겨 쓴 칸들(Tilemap.SetTiles(칸, 타일) - 칸 색·변환은 타일의 값).</summary>
    public void Copied(Tilemap _lift, List<Vector3Int> _positions, List<TileBase> _tiles)
    {
        if (false == bFeeding || 0 == _positions.Count) return;

        try
        {
            CopiedCore(_lift, _positions, _tiles);
        }
        catch (System.Exception exception)
        {
            Fail(exception);
        }
    }

    private void CopiedCore(Tilemap _lift, List<Vector3Int> _positions, List<TileBase> _tiles)
    {
        if (false == layerOf.TryGetValue(_lift, out Layer layer))
        {
            MarkUnsupported();
            return;
        }

        // 다른 층으로 넘어왔다. 앞 층에서 밀어 둔 줄을 먼저 다 올린다(밀린 줄은 늘 한 층의 것이다).
        if (false == ReferenceEquals(copyLayer, layer))
        {
            Flush();
            copyLayer = layer;
            if (false == bFeeding) return;
        }

        for (int i = 0; i < _positions.Count; i++)
        {
            TileInfo info = InfoOf(_tiles[i]);
            if (false == info.bSupported)
            {
                MarkUnsupported();
                return;
            }

            if (false == WriteCell(layer, _positions[i], info, info.color, info.transform)) return;
        }

        if (bVisible)
        {
            Flush();
            return;
        }

        UploadCompletedRows(_positions[_positions.Count - 1]);
    }

    /// <summary>
    /// 옮겨 쓰는 동안(복제층이 아직 숨겨져 있다) 칸이 다 넘어온 줄만 올리고, 나머지는 목록에 남겨 다음 몫에서 칸이 더 온 뒤 한 번에 올린다.
    /// 같은 줄(칸 x + y가 같은 칸들)이 여러 몫에 걸쳐 채워지므로, 몫마다 올리면 줄 하나를 두 번씩 올리게 된다(실측 2026-12-01).
    /// 옮겨 쓰기는 칸을 아래 줄(y)부터, 줄 안에서는 x 차례로 넘긴다(QuakeTileRipple.CopyStep). 그래서 마지막으로 넘어온 칸을 보면
    /// 더 올 칸이 없는 줄을 알 수 있다. 차례가 이 가정과 달라도 그림은 틀리지 않는다 - 손댄 줄은 모두 목록에 남아 있다가
    /// 층이 바뀔 때, 복제층을 보이거나 숨길 때(SetVisible), 물결 갱신 때(Flush) 올라간다.
    /// </summary>
    private void UploadCompletedRows(Vector3Int _last)
    {
        int lastLine = region.yMax - 1;
        // 줄의 마지막 칸은 영역의 왼쪽 끝(x 최소)이거나 맨 윗줄(y 최대)에 있다
        int doneKey = region.xMin + _last.y;
        bool bLastLine = _last.y == lastLine;
        int kept = 0;
        int count = dirtyRows.Count;
        for (int i = 0; i < count; i++)
        {
            int rowIndex = dirtyRowIndices[i];
            int rowKey = rowIndex + rowMin;
            if (rowKey <= doneKey || (bLastLine && rowKey - lastLine <= _last.x))
            {
                UploadRow(dirtyRowLayers[i], dirtyRows[i], rowIndex);
                continue;
            }

            dirtyRows[kept] = dirtyRows[i];
            dirtyRowLayers[kept] = dirtyRowLayers[i];
            dirtyRowIndices[kept] = rowIndex;
            kept++;
        }

        dirtyRows.RemoveRange(kept, count - kept);
        dirtyRowLayers.RemoveRange(kept, count - kept);
        dirtyRowIndices.RemoveRange(kept, count - kept);
    }

    /// <summary>복제층의 바뀐 칸들(Tilemap.SetTiles(TileChangeData[], true) - 칸 색·변환은 넘긴 값). Flush는 부른 쪽이 층을 다 넘긴 뒤 한 번 부른다.</summary>
    public void Changed(Tilemap _lift, List<TileChangeData> _changes)
    {
        if (false == bFeeding || 0 == _changes.Count) return;

        try
        {
            ChangedCore(_lift, _changes);
        }
        catch (System.Exception exception)
        {
            Fail(exception);
        }
    }

    private void ChangedCore(Tilemap _lift, List<TileChangeData> _changes)
    {
        if (false == layerOf.TryGetValue(_lift, out Layer layer))
        {
            MarkUnsupported();
            return;
        }

        for (int i = 0; i < _changes.Count; i++)
        {
            TileChangeData change = _changes[i];
            TileInfo info = InfoOf(change.tile);
            if (false == info.bSupported)
            {
                MarkUnsupported();
                return;
            }

            if (false == WriteCell(layer, change.position, info, change.color, change.transform)) return;
        }
    }

    /// <summary>바뀐 줄의 메쉬를 올린다.</summary>
    public void Flush()
    {
        if (false == bFeeding)
        {
            dirtyRows.Clear();
            dirtyRowLayers.Clear();
            dirtyRowIndices.Clear();
            return;
        }

        try
        {
            for (int i = 0; i < dirtyRows.Count; i++) UploadRow(dirtyRowLayers[i], dirtyRows[i], dirtyRowIndices[i]);
        }
        catch (System.Exception exception)
        {
            Fail(exception);
        }

        dirtyRows.Clear();
        dirtyRowLayers.Clear();
        dirtyRowIndices.Clear();
    }

    /// <summary>
    /// 지진이 복제층 렌더러를 켜거나 끈 직후에 부른다(QuakeTileRipple.SetLiftsVisible). 켜진 층만 줄 메쉬로 보이고,
    /// 줄 메쉬를 보이는 동안 그 복제층 타일맵 렌더러는 꺼 둔다.
    /// </summary>
    public void SetVisible(bool _bVisible)
    {
        // 옮겨 쓰는 동안 밀어 둔 줄을 마저 올린다(보이기 전에 반드시, 미리 데우기처럼 보이지 않고 끝날 때도 메쉬 버퍼는 잡아 둔다)
        Flush();
        bVisible = _bVisible;
        for (int l = 0; l < layers.Count; l++)
        {
            Layer layer = layers[l];
            layer.bWantEnabled = _bVisible && null != layer.liftRenderer && layer.liftRenderer.enabled;
        }

        try
        {
            Apply();
        }
        catch (System.Exception exception)
        {
            Fail(exception);
        }
    }

    /// <summary>줄 메쉬(true)와 복제층 타일맵(false) 가운데 어느 쪽으로 그릴지 바꾼다(비교·진단용). 복제층 타일맵은 되살려진 뒤에만 내용이 있다.</summary>
    public void SetShown(bool _bStrips)
    {
        bShowStrips = _bStrips;
        Apply();
    }

    /// <summary>만든 오브젝트·메쉬·재질을 모두 없앤다(복제층이 없어질 때).</summary>
    public void Dispose()
    {
        Hide();
        bFeeding = false;
        bVisible = false;
        for (int p = 0; p < pooled.Count; p++)
        {
            Layer layer = pooled[p];
            for (int r = 0; r < layer.rows.Length; r++)
            {
                if (null != layer.rows[r] && null != layer.rows[r].mesh) DestroyObject(layer.rows[r].mesh);
            }

            for (int m = 0; m < layer.materials.Count; m++)
            {
                if (null != layer.materials[m]) DestroyObject(layer.materials[m]);
            }

            if (null != layer.root) DestroyObject(layer.root);
        }

        pooled.Clear();
        layers.Clear();
        layerOf.Clear();
        dirtyRows.Clear();
        dirtyRowLayers.Clear();
        dirtyRowIndices.Clear();
        if (ReferenceEquals(Current, this)) Current = null;
    }

    // // 내부 메서드

    // 지난 지진의 층 오브젝트(같은 복제층 타일맵이면 다시 쓴다).
    private readonly List<Layer> pooled = new List<Layer>(12);

    private Layer FindPooledLayer(Tilemap _lift)
    {
        for (int p = 0; p < pooled.Count; p++)
        {
            if (ReferenceEquals(pooled[p].lift, _lift)) return pooled[p];
        }

        Layer layer = new Layer();
        pooled.Add(layer);
        return layer;
    }

    private void PrepareLayer(Layer _layer)
    {
        Tilemap lift = _layer.lift;
        if (null == _layer.root)
        {
            _layer.root = new GameObject("QuakeLiftStrips_" + lift.name);
            _layer.root.transform.SetParent(lift.transform.parent, false);
            _layer.root.SetActive(false);
        }

        // 복제층 타일맵과 같은 자리(메쉬 정점은 타일맵 로컬 좌표다 - 앞뒤 밀림만큼 비켜 놓인 것도 그대로 따른다)
        Transform rootTransform = _layer.root.transform;
        rootTransform.localPosition = lift.transform.localPosition;
        rootTransform.localRotation = lift.transform.localRotation;
        rootTransform.localScale = lift.transform.localScale;
        _layer.root.layer = lift.gameObject.layer;

        // 칸 기준점은 칸 좌표의 1차식이다. 기준 칸과 x·y 한 칸 차이만 타일맵에 묻는다.
        Vector3 tileAnchor = lift.tileAnchor;
        _layer.anchor0 = lift.CellToLocalInterpolated(tileAnchor);
        _layer.anchorX = lift.CellToLocalInterpolated(new Vector3(1f + tileAnchor.x, tileAnchor.y, tileAnchor.z)) - _layer.anchor0;
        _layer.anchorY = lift.CellToLocalInterpolated(new Vector3(tileAnchor.x, 1f + tileAnchor.y, tileAnchor.z)) - _layer.anchor0;
        _layer.orientation = lift.orientationMatrix;
        _layer.bOrientationIdentity = _layer.orientation.isIdentity;
        _layer.syncedSource = null;

        if (_layer.rows.Length < rowCount)
        {
            Row[] grown = new Row[rowCount];
            System.Array.Copy(_layer.rows, grown, _layer.rows.Length);
            _layer.rows = grown;
        }
    }

    private TileInfo InfoOf(TileBase _tile)
    {
        if (null == _tile) return emptyInfo;
        if (tileInfos.TryGetValue(_tile, out TileInfo info)) return info;

        info = new TileInfo();
        tileInfos.Add(_tile, info);

        // 그림 하나짜리 타일(Tile)만 다룬다. 다른 타일은 칸에 무엇을 그릴지 타일맵에 물어야 안다.
        Tile tile = _tile as Tile;
        if (null == tile) return info;

        info.color = tile.color;
        info.transform = tile.transform;
        Sprite sprite = tile.sprite;
        if (null == sprite)
        {
            info.bSupported = true;
            info.bEmpty = true;
            return info;
        }

        Vector2[] vertices = sprite.vertices;
        Vector2[] uv = sprite.uv;
        if (4 != vertices.Length || 4 != uv.Length || 6 != sprite.triangles.Length) return info;

        // 네모의 네 꼭짓점을 왼쪽 아래, 왼쪽 위, 오른쪽 아래, 오른쪽 위로 가린다(축에 나란한 네모가 아니면 다루지 않는다)
        Vector2 center = (vertices[0] + vertices[1] + vertices[2] + vertices[3]) * 0.25f;
        int filled = 0;
        for (int v = 0; v < 4; v++)
        {
            int corner = (vertices[v].x > center.x ? 2 : 0) + (vertices[v].y > center.y ? 1 : 0);
            filled |= 1 << corner;
            switch (corner)
            {
                case 0: info.p0 = vertices[v]; info.uv0 = uv[v]; break;
                case 1: info.p1 = vertices[v]; info.uv1 = uv[v]; break;
                case 2: info.p2 = vertices[v]; info.uv2 = uv[v]; break;
                default: info.p3 = vertices[v]; info.uv3 = uv[v]; break;
            }
        }

        if (15 != filled || info.p0.x != info.p1.x || info.p2.x != info.p3.x || info.p0.y != info.p2.y || info.p1.y != info.p3.y) return info;

        info.sprite = sprite;
        info.texture = sprite.texture;
        info.bSupported = null != info.texture;
        return info;
    }

    private static readonly TileInfo emptyInfo = new TileInfo { bSupported = true, bEmpty = true, color = Color.white, transform = Matrix4x4.identity };

    private bool WriteCell(Layer _layer, Vector3Int _cell, TileInfo _info, Color _color, Matrix4x4 _transform)
    {
        int x = _cell.x;
        int y = _cell.y;
        if (x < region.xMin || x >= region.xMax || y < region.yMin || y >= region.yMax || 0 != _cell.z)
        {
            MarkUnsupported();
            return false;
        }

        // 칸 변환에 이동이 있으면 개별 모드의 정렬 위치가 칸 자리와 달라져 줄 순서로는 같은 그림이 안 된다
        if (0f != _transform.m03 || 0f != _transform.m13 || 0f != _transform.m23)
        {
            MarkUnsupported();
            return false;
        }

        int rowIndex = x + y - rowMin;
        Row row = _layer.rows[rowIndex];
        if (null == row)
        {
            row = new Row();
            _layer.rows[rowIndex] = row;
        }

        if (row.generation != generation) ResetRow(_layer, row, rowIndex);

        int slot = x - row.xStart;
        int first = slot * 4;
        Vertex[] vertices = row.vertices;
        if (_info.bEmpty)
        {
            // 걷힌 칸: 넓이 0인 네모로 둔다(인덱스는 그대로)
            vertices[first] = default;
            vertices[first + 1] = default;
            vertices[first + 2] = default;
            vertices[first + 3] = default;
        }
        else
        {
            if (false == _layer.bHasTiles && false == CheckLayerPlacement(_layer)) return false;

            int tex = TextureIndex(_layer, _info);
            if (tex < 0)
            {
                MarkUnsupported();
                return false;
            }

            if (row.slotTex[slot] != tex)
            {
                row.slotTex[slot] = (sbyte)tex;
                row.bIndexDirty = true;
            }

            Vector3 anchor = _layer.anchor0 + _layer.anchorX * x + _layer.anchorY * y;
            // 칸 색은 타일맵 렌더러처럼 감마 값으로 곱한 뒤, 선형 색 공간이면 선형으로 바꿔 정점에 싣는다(메쉬 정점 색은 저절로 바뀌지 않는다)
            Color color = _color * _layer.mapColor;
            if (bLinearColor) color = color.linear;
            Vector3 q0, q1, q2, q3;
            if (_layer.bOrientationIdentity && _transform.isIdentity)
            {
                q0 = new Vector3(anchor.x + _info.p0.x, anchor.y + _info.p0.y, anchor.z);
                q1 = new Vector3(anchor.x + _info.p1.x, anchor.y + _info.p1.y, anchor.z);
                q2 = new Vector3(anchor.x + _info.p2.x, anchor.y + _info.p2.y, anchor.z);
                q3 = new Vector3(anchor.x + _info.p3.x, anchor.y + _info.p3.y, anchor.z);
            }
            else
            {
                Matrix4x4 matrix = _layer.orientation * _transform;
                q0 = anchor + matrix.MultiplyPoint3x4(new Vector3(_info.p0.x, _info.p0.y, 0f));
                q1 = anchor + matrix.MultiplyPoint3x4(new Vector3(_info.p1.x, _info.p1.y, 0f));
                q2 = anchor + matrix.MultiplyPoint3x4(new Vector3(_info.p2.x, _info.p2.y, 0f));
                q3 = anchor + matrix.MultiplyPoint3x4(new Vector3(_info.p3.x, _info.p3.y, 0f));
            }

            vertices[first].position = q0; vertices[first].color = color; vertices[first].uv = _info.uv0;
            vertices[first + 1].position = q1; vertices[first + 1].color = color; vertices[first + 1].uv = _info.uv1;
            vertices[first + 2].position = q2; vertices[first + 2].color = color; vertices[first + 2].uv = _info.uv2;
            vertices[first + 3].position = q3; vertices[first + 3].color = color; vertices[first + 3].uv = _info.uv3;
            Grow(row, q0);
            Grow(row, q1);
            Grow(row, q2);
            Grow(row, q3);
        }

        if (slot < row.dirtyMin) row.dirtyMin = slot;
        if (slot > row.dirtyMax) row.dirtyMax = slot;
        if (false == row.bQueued)
        {
            row.bQueued = true;
            dirtyRows.Add(row);
            dirtyRowLayers.Add(_layer);
            dirtyRowIndices.Add(rowIndex);
        }

        return true;
    }

    // 같은 묶음(복제층 타일맵의 정렬 순서가 같은 층들)에서 타일이 있는 층끼리 앞뒤 밀림보다 크게 비켜 놓여 있으면 줄 순서로 못 그린다.
    private bool CheckLayerPlacement(Layer _layer)
    {
        _layer.mapColor = _layer.lift.color;
        Vector3 position = _layer.lift.transform.localPosition;
        for (int l = 0; l < layers.Count; l++)
        {
            Layer other = layers[l];
            if (ReferenceEquals(other, _layer) || false == other.bHasTiles || other.groupOrder != _layer.groupOrder) continue;

            Vector3 delta = other.lift.transform.localPosition - position;
            if (Mathf.Abs(delta.x) > MaxGroupOffset || Mathf.Abs(delta.y) > MaxGroupOffset || Mathf.Abs(delta.z) > MaxGroupOffset)
            {
                MarkUnsupported();
                return false;
            }
        }

        _layer.bHasTiles = true;
        return true;
    }

    private int TextureIndex(Layer _layer, TileInfo _info)
    {
        List<Texture> textures = _layer.textures;
        for (int i = 0; i < textures.Count; i++)
        {
            if (ReferenceEquals(textures[i], _info.texture)) return i;
        }

        if (textures.Count >= texStart.Length) return -1;

        textures.Add(_info.texture);
        _layer.textureSprites.Add(_info.sprite);
        Material source = _layer.liftRenderer.sharedMaterial;
        Material material = null != source ? new Material(source) : null;
        if (null != material) material.name = "QuakeLiftStrip_" + _layer.lift.name + "_" + (textures.Count - 1);
        _layer.materials.Add(material);
        if (null != material && null != source) SyncMaterial(_layer, textures.Count - 1, source);
        return textures.Count - 1;
    }

    private static void Grow(Row _row, Vector3 _point)
    {
        if (false == _row.bHasBounds)
        {
            _row.bHasBounds = true;
            _row.boundsMin = _point;
            _row.boundsMax = _point;
            _row.bBoundsDirty = true;
            return;
        }

        if (_point.x < _row.boundsMin.x) { _row.boundsMin.x = _point.x; _row.bBoundsDirty = true; }
        if (_point.y < _row.boundsMin.y) { _row.boundsMin.y = _point.y; _row.bBoundsDirty = true; }
        if (_point.z < _row.boundsMin.z) { _row.boundsMin.z = _point.z; _row.bBoundsDirty = true; }
        if (_point.x > _row.boundsMax.x) { _row.boundsMax.x = _point.x; _row.bBoundsDirty = true; }
        if (_point.y > _row.boundsMax.y) { _row.boundsMax.y = _point.y; _row.bBoundsDirty = true; }
        if (_point.z > _row.boundsMax.z) { _row.boundsMax.z = _point.z; _row.bBoundsDirty = true; }
    }

    // 이번 지진에서 이 줄을 처음 쓴다. 줄의 영역 칸마다 자리를 잡고 모두 비운다.
    private void ResetRow(Layer _layer, Row _row, int _rowIndex)
    {
        int rowKey = _rowIndex + rowMin;
        int xStart = Mathf.Max(region.xMin, rowKey - (region.yMax - 1));
        int xEnd = Mathf.Min(region.xMax - 1, rowKey - region.yMin);
        int capacity = xEnd - xStart + 1;

        _row.generation = generation;
        _row.xStart = xStart;
        _row.capacity = capacity;
        _row.bQueued = false;
        if (_row.vertices.Length < capacity * 4) _row.vertices = new Vertex[(capacity + SlotSlack) * 4];
        else System.Array.Clear(_row.vertices, 0, capacity * 4);

        if (_row.slotTex.Length < capacity) _row.slotTex = new sbyte[capacity + SlotSlack];
        // 텍스처가 한 장뿐인 층은 모든 자리를 그 텍스처로 잡아 둔다(빈 자리는 넓이 0이라 그려지지 않는다)
        sbyte initial = (sbyte)(_layer.bUniform && 1 == _layer.textures.Count ? 0 : -1);
        for (int s = 0; s < capacity; s++) _row.slotTex[s] = initial;

        _row.dirtyMin = 0;
        _row.dirtyMax = capacity - 1;
        _row.bIndexDirty = true;
        _row.bHasBounds = false;
        _row.bBoundsDirty = false;

        if (null == _row.go)
        {
            _row.go = new GameObject("Row");
            _row.go.transform.SetParent(_layer.root.transform, false);
            _row.mesh = new Mesh { name = "QuakeLiftStrip" };
            _row.mesh.MarkDynamic();
            _row.go.AddComponent<MeshFilter>().sharedMesh = _row.mesh;
            _row.renderer = _row.go.AddComponent<MeshRenderer>();
            _row.renderer.shadowCastingMode = ShadowCastingMode.Off;
            _row.renderer.receiveShadows = false;
            _row.renderer.lightProbeUsage = LightProbeUsage.Off;
            _row.renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _row.renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            _row.renderer.allowOcclusionWhenDynamic = false;
            // 메쉬를 올릴 때(UploadRow) 켠다
            _row.renderer.enabled = false;
            _row.bRendererOn = false;
            _row.bGoActive = true;
            _row.bPropsSet = false;
        }

        if (_layer.propsGeneration != generation)
        {
            _layer.propsGeneration = generation;
            _layer.goLayer = _layer.lift.gameObject.layer;
            _layer.sortingLayerId = _layer.liftRenderer.sortingLayerID;
            _layer.renderingMask = _layer.liftRenderer.renderingLayerMask;
        }

        // 줄 번호가 클수록 화면 위쪽이라 먼저 그려져야 한다. 같은 줄 안에서는 층 차례대로.
        int sortingOrder = _layer.orderBase + (rowCount - 1 - _rowIndex) * SubSlots + _layer.sub;
        // 영역 크기가 같으면 지진마다 값이 같다. 달라진 것만 넣는다.
        if (false == _row.bPropsSet || _row.setGoLayer != _layer.goLayer)
        {
            _row.go.layer = _layer.goLayer;
            _row.setGoLayer = _layer.goLayer;
        }

        if (false == _row.bPropsSet || _row.setSortingLayer != _layer.sortingLayerId)
        {
            _row.renderer.sortingLayerID = _layer.sortingLayerId;
            _row.setSortingLayer = _layer.sortingLayerId;
        }

        if (false == _row.bPropsSet || _row.setSortingOrder != sortingOrder)
        {
            _row.renderer.sortingOrder = sortingOrder;
            _row.setSortingOrder = sortingOrder;
        }

        if (false == _row.bPropsSet || _row.setRenderingMask != _layer.renderingMask)
        {
            _row.renderer.renderingLayerMask = _layer.renderingMask;
            _row.setRenderingMask = _layer.renderingMask;
        }

        _row.bPropsSet = true;
        // 렌더러는 지난 지진에서 켜진 채일 수 있다. 이 줄은 방금 올릴 줄 목록에 들어갔고, 그려지기 전에 UploadRow가 새 내용과 함께 켜고 끈다.
        if (false == _row.bGoActive)
        {
            _row.go.SetActive(true);
            _row.bGoActive = true;
        }
    }

    private void UploadRow(Layer _layer, Row _row, int _rowIndex)
    {
        _row.bQueued = false;
        Mesh mesh = _row.mesh;
        int vertexCount = _row.capacity * 4;
        if (_row.meshSlots < _row.capacity)
        {
            // 메쉬의 두 버퍼는 자리 수보다 조금 넉넉하게 잡아 두고 모자랄 때만 다시 잡는다(영역 크기는 카메라 자리에 따라 지진마다 한두 칸씩 달라진다).
            // 예전 범위가 새 버퍼 밖을 가리키지 않게 서브메쉬를 먼저 비운다.
            _row.meshSlots = _row.capacity + SlotSlack;
            mesh.SetSubMeshes(subMeshScratch, 0, 0, UpdateFlags);
            mesh.SetVertexBufferParams(_row.meshSlots * 4, VertexLayout);
            mesh.SetIndexBufferParams(_row.meshSlots * 6, IndexFormat.UInt16);
            _row.dirtyMin = 0;
            _row.dirtyMax = _row.capacity - 1;
            _row.bIndexDirty = true;
        }

        if (_row.dirtyMax >= _row.dirtyMin)
        {
            int start = _row.dirtyMin * 4;
            mesh.SetVertexBufferData(_row.vertices, start, start, (_row.dirtyMax - _row.dirtyMin + 1) * 4, 0, UpdateFlags);
        }

        _row.dirtyMin = int.MaxValue;
        _row.dirtyMax = -1;

        Bounds bounds = default;
        if (_row.bHasBounds) bounds.SetMinMax(_row.boundsMin, _row.boundsMax);

        if (_row.bIndexDirty)
        {
            _row.bIndexDirty = false;
            bool bOn = RebuildIndices(_layer, _row, mesh, vertexCount, bounds) > 0;
            _row.bBoundsDirty = true;
            if (_row.bRendererOn != bOn)
            {
                _row.renderer.enabled = bOn;
                _row.bRendererOn = bOn;
            }
        }

        if (_row.bBoundsDirty)
        {
            _row.bBoundsDirty = false;
            mesh.bounds = bounds;
            // 컬링이 쓰는 경계를 렌더러에 직접 넣는다(메쉬 경계만 바꾸면 이미 등록된 렌더러의 컬링 경계가 따라오지 않는 경우가 있었다)
            _row.renderer.localBounds = bounds;
        }
    }

    // 자리별 텍스처대로 인덱스와 서브메쉬 범위, 재질 목록을 새로 올린다. 인덱스를 잡은 자리 수를 돌려준다.
    private int RebuildIndices(Layer _layer, Row _row, Mesh _mesh, int _vertexCount, Bounds _bounds)
    {
        int textureCount = _layer.textures.Count;
        for (int t = 0; t < textureCount; t++) texCount[t] = 0;

        sbyte[] slotTex = _row.slotTex;
        int capacity = _row.capacity;
        int used = 0;
        for (int s = 0; s < capacity; s++)
        {
            if (slotTex[s] >= 0)
            {
                texCount[slotTex[s]]++;
                used++;
            }
        }

        if (indexScratch.Length < used * 6) indexScratch = new ushort[Mathf.NextPowerOfTwo(used * 6)];

        materialScratch.Clear();
        int offset = 0;
        for (int t = 0; t < textureCount; t++)
        {
            texStart[t] = offset;
            offset += texCount[t] * 6;
            texCount[t] = 0;
        }

        for (int s = 0; s < capacity; s++)
        {
            int tex = slotTex[s];
            if (tex < 0) continue;

            int at = texStart[tex] + texCount[tex] * 6;
            texCount[tex]++;
            int v = s * 4;
            // 왼쪽 아래, 왼쪽 위, 오른쪽 아래 / 오른쪽 아래, 왼쪽 위, 오른쪽 위
            indexScratch[at] = (ushort)v;
            indexScratch[at + 1] = (ushort)(v + 1);
            indexScratch[at + 2] = (ushort)(v + 2);
            indexScratch[at + 3] = (ushort)(v + 2);
            indexScratch[at + 4] = (ushort)(v + 1);
            indexScratch[at + 5] = (ushort)(v + 3);
        }

        // 인덱스 버퍼는 줄의 자리 수만큼 잡아 둔 크기 그대로 두고(UploadRow) 앞쪽만 고쳐 쓴다. 서브메쉬 범위는 SetSubMeshes로 한 번에 바꾼다 -
        // 서브메쉬 수(subMeshCount)를 줄이거나 범위를 하나씩 바꾸면 엔진이 인덱스 버퍼를 잘라 내 뒤의 범위 지정이 어긋난다(실측).
        // 범위 밖에 남은 예전 인덱스는 어느 서브메쉬에도 들지 않아 그려지지 않는다.
        if (used > 0) _mesh.SetIndexBufferData(indexScratch, 0, 0, used * 6, UpdateFlags);

        int subMeshes = 0;
        for (int t = 0; t < textureCount; t++)
        {
            if (0 == texCount[t]) continue;

            SubMeshDescriptor descriptor = new SubMeshDescriptor(texStart[t], texCount[t] * 6, MeshTopology.Triangles);
            descriptor.firstVertex = 0;
            descriptor.vertexCount = _vertexCount;
            descriptor.bounds = _bounds;
            subMeshScratch[subMeshes] = descriptor;
            materialScratch.Add(_layer.materials[t]);
            subMeshes++;
        }

        _mesh.SetSubMeshes(subMeshScratch, 0, subMeshes, UpdateFlags);
        _row.renderer.SetSharedMaterials(materialScratch);
        return used;
    }

    private void Hide()
    {
        for (int l = 0; l < layers.Count; l++)
        {
            if (null != layers[l].root && layers[l].root.activeSelf) layers[l].root.SetActive(false);
        }

        SetHooked(false);
    }

    // 지금 상태(먹이는 중인지, 지진이 보이라고 했는지, 비교용 선택)에 맞춰 줄 메쉬와 복제층 타일맵 렌더러를 켜고 끈다.
    private void Apply()
    {
        bool bStrips = bFeeding && bVisible && bShowStrips;
        for (int l = 0; l < layers.Count; l++)
        {
            Layer layer = layers[l];
            bool bLayerStrips = bStrips && layer.bWantEnabled;
            if (bLayerStrips)
            {
                // 이번 지진에서 쓰지 않은 줄(지난 지진의 메쉬가 남아 있다)은 감춘다
                Row[] rows = layer.rows;
                for (int r = 0; r < rows.Length; r++)
                {
                    Row row = rows[r];
                    if (null == row || row.generation == generation || false == row.bGoActive) continue;

                    if (null != row.go) row.go.SetActive(false);
                    row.bGoActive = false;
                }

                SyncLayerMaterials(layer, true);
            }

            if (null != layer.root && layer.root.activeSelf != bLayerStrips) layer.root.SetActive(bLayerStrips);
            if (null != layer.liftRenderer) layer.liftRenderer.enabled = layer.bWantEnabled && false == bLayerStrips;
        }

        SetHooked(bStrips);
    }

    private void SetHooked(bool _bHooked)
    {
        if (bHooked == _bHooked) return;

        bHooked = _bHooked;
        RenderPipelineManager.beginContextRendering -= OnBeginContextRendering;
        if (_bHooked) RenderPipelineManager.beginContextRendering += OnBeginContextRendering;
    }

    // 복제층 재질은 지진 동안에도 값이 바뀐다(틈 빛 번쩍임의 HDR 세기 등). 그리기 직전에 사본을 맞춘다.
    private void OnBeginContextRendering(ScriptableRenderContext _context, List<Camera> _cameras)
    {
        if (false == IsShowingStrips) return;

        for (int l = 0; l < layers.Count; l++)
        {
            if (layers[l].bWantEnabled) SyncLayerMaterials(layers[l], layers[l].bUniform);
        }
    }

    // 사본 재질을 복제층 타일맵 재질의 지금 값으로 맞춘다. _bForce가 아니면 복제층 렌더러의 재질이 바뀐 층만 다시 맞춘다.
    private void SyncLayerMaterials(Layer _layer, bool _bForce)
    {
        if (null == _layer.liftRenderer) return;

        Material source = _layer.liftRenderer.sharedMaterial;
        if (null == source) return;
        if (false == _bForce && ReferenceEquals(source, _layer.syncedSource)) return;

        _layer.syncedSource = source;
        for (int i = 0; i < _layer.materials.Count; i++) SyncMaterial(_layer, i, source);
    }

    private void SyncMaterial(Layer _layer, int _index, Material _source)
    {
        Material material = _layer.materials[_index];
        if (null == material) return;

        if (material.shader != _source.shader) material.shader = _source.shader;
        material.CopyPropertiesFromMaterial(_source);
        // 속성 블록 없이 SRP 배처 경로로 그린다(TileRowStripRenderer [재질] 참고)
        material.enableInstancing = false;
        material.mainTexture = _layer.textures[_index];
        int count = _layer.textureSprites[_index].GetSecondaryTextures(secondaryScratch);
        for (int s = 0; s < count; s++)
        {
            if (null != secondaryScratch[s].texture) material.SetTexture(secondaryScratch[s].name, secondaryScratch[s].texture);
        }
    }

    private static void DestroyObject(UnityEngine.Object _object)
    {
        if (Application.isPlaying) UnityEngine.Object.Destroy(_object);
        else UnityEngine.Object.DestroyImmediate(_object);
    }
}
