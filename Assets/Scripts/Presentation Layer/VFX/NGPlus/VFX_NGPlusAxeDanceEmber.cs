using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// [새 게임+ 전용] 도끼군무의 불 알갱이. 자리는 NGPlusAxeDanceEmber 셰이더가 계산하고 여기서는 번호와 값만 넘긴다.
///  - 번지는 불씨: 베고 불이 번지는 베기마다 자리(메쉬) 하나. 번호는 베기가 태어날 때 한 번만 쓰고, 매 프레임은 베기별 값만 넘긴다.
///    5자루의 큰 날은 불씨를 태어난 자리의 땅 높이 줄로 나눠 줄별 메쉬에 담아, 줄마다 나무에 가려지고 그 줄의 날 사이에 놓이게 한다.
///  - 불 기둥: 솟는 불길과 나무에 붙은 불.
///  - 태어난 불씨: 고리 버퍼에 태어날 때 한 번만 쓴다. 그릴 때는 남아 있는 가장 오래된 것부터만 낸다.
/// 좌표는 월드 픽셀(32 PPU, y 위)로 받아 셰이더의 화면 칸(y 아래)으로 뒤집어 넘긴다. 모든 버퍼는 만들 때 한 번 잡는다.
/// </summary>
public sealed class VFX_NGPlusAxeDanceEmber
{
    /// <summary>불 기둥이 이만큼 진행하면 셰이더가 더 그리지 않는다. 자리를 차지하지 않게 넘기지 않는다.</summary>
    public const float ColumnEnd = 0.915f;
    private const int SizeCount = 4;
    private const int TableWidth = 1024;
    private const int ColumnCapacity = 640;   // 셰이더 _ColumnA·_ColumnB의 크기와 같다
    private const int ColumnGrainMax = 64;    // 솟는 불길 한 기둥의 알갱이 수
    private const int BurnGrainMax = 127;     // 나무에 붙은 불의 알갱이 수(번호가 7비트)
    private const int BurnGrains = 110;       // 세기 1일 때
    private const int BloomSlots = 128;       // 번지는 불씨를 갖는 베기 수(셰이더 _Bloom 크기의 1/4). 넘으면 새 베기의 불씨만 빠진다
    private const int BloomTexels = 3;        // 불씨 하나의 표 칸 수
    private const float SpanCircle = 15f;     // 쓸어간 길이 1px당 불씨 수
    private const float SpanCut = 10f;
    private const float BloomMargin = 8f;     // 그리는 범위에 더하는 여유(흔들림과 불씨 크기, 픽셀)
    private const int HeavySets = 2;          // 동시에 떠 있는 큰 날의 수
    private const int HeavyRows = 8;          // 큰 날 하나의 불씨가 걸치는 줄 수
    private const int HeavySpan = 64;         // 큰 날의 불씨 수를 줄마다 세는 칸 수
    private const int ColumnQuadCapacity = 24576;
    private const int BornCapacity = 8192;
    private const int BornCinder = 7;
    private const int BornWake = 8;

    private static readonly int BloomId = Shader.PropertyToID("_Bloom");
    private static readonly int ColumnAId = Shader.PropertyToID("_ColumnA");
    private static readonly int ColumnBId = Shader.PropertyToID("_ColumnB");
    private static readonly int ClockId = Shader.PropertyToID("_Clock");
    private static readonly int BandId = Shader.PropertyToID("_Band");
    private static readonly int TabId = Shader.PropertyToID("_Tab");
    private static readonly int WhiteGlowId = Shader.PropertyToID("_WhiteGlow");

    [StructLayout(LayoutKind.Sequential)]
    private struct BornVertex
    {
        public Vector4 a, b, c;
    }

    private struct Dots
    {
        public Mesh mesh;
        public MeshRenderer renderer;
    }

    // 앞쪽과 나무 뒤쪽이 같은 번호 메쉬를 나눠 쓴다
    private struct BloomSlot
    {
        public Mesh mesh;
        public MeshRenderer front, back;
        public bool bLive;
        public int heavy;          // 줄별로 나눠 담은 큰 날의 묶음 번호(-1 없음)
    }

    // 큰 날 하나의 줄별 메쉬
    private struct HeavySet
    {
        public Mesh[] meshes;
        public MeshRenderer[] renderers;
        public int rows;           // 이번에 쓰는 줄 수
        public bool bUsed;
    }

    // (모양, 크기) 하나의 불씨 묶음: 표에서의 첫 칸, 불씨 수, 태어난 순서의 번호
    private struct BloomBlock
    {
        public int texel, count;
        public float limit;
        public float reach, rise;  // 원 가운데에서 가장 멀리 가는 반지름, 가장 높이 솟는 높이(픽셀)
        public uint[] ids;
        public Vector2[] polar;    // 큰 날만: 태어난 순서대로 (반지름*sin, 반지름*cos)
    }

    private const MeshUpdateFlags UploadFlags = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontResetBoneBounds | MeshUpdateFlags.DontRecalculateBounds;

    //외부 의존성
    private readonly Transform root;
    private readonly int layer;

    //내부 의존성
    private readonly System.Random random = new System.Random();
    private readonly Material columnMaterial;
    private readonly Material bornMaterial;
    private readonly Vector4[] columnA = new Vector4[ColumnCapacity];
    private readonly Vector4[] columnB = new Vector4[ColumnCapacity];
    private readonly uint[] columnIds = new uint[ColumnQuadCapacity * 4];
    private readonly Dots columns;
    private readonly BornVertex[] born = new BornVertex[BornCapacity * 4];
    private readonly float[] bornEnds = new float[BornCapacity]; // 칸마다 그 불씨가 꺼지는 때
    private readonly Dots embers;
    private readonly Material bloomFrontMaterial;
    private readonly Material bloomBackMaterial;
    private readonly Material bloomRowMaterial;   // 앞뒤를 가르지 않는다
    private readonly HeavySet[] heavySets = new HeavySet[HeavySets];
    private readonly uint[] heavyScratch;
    private readonly int[] heavyRowOfGrain;
    private readonly int[] heavyRowCounts = new int[HeavySpan];  // 첫 불씨의 줄을 가운데 칸으로 센다
    private readonly int[] heavyCursors = new int[HeavyRows];    // 줄마다 heavyScratch에 다음으로 쓸 자리
    private Texture2D bloomTable;
    private Color[] bloomPixels;               // 표의 사본. 떨어지는 불씨의 자리를 고를 때 읽는다
    private readonly BloomBlock[] bloomBlocks = new BloomBlock[VFX_NGPlusAxeDance.BloomShapeCount * SizeCount];
    private readonly BloomSlot[] bloomSlots = new BloomSlot[BloomSlots];
    private readonly Vector4[] bloomData = new Vector4[BloomSlots * 4];
    private readonly uint[] bloomScratch;

    //상태 변수
    private int columnCount;
    private int columnVertexCount;
    private int bornNext;
    private int bornTail;        // 그리는 구간의 첫 칸
    private int bornCount;       // 그리는 구간의 칸 수
    private int bornFrom;
    private int bornDirty;
    private float bornEnd;
    private bool bWarmed;

    public VFX_NGPlusAxeDanceEmber(Material _source, Material _colors, Transform _root, int _layer, int _grainOrder, int _columnOrder, int _bornOrder)
    {
        root = _root;
        layer = _layer;
        columnMaterial = NewMaterial(_source, _colors);
        columnMaterial.EnableKeyword("NG_EMBER_COLUMN");
        bornMaterial = NewMaterial(_source, _colors);
        bornMaterial.EnableKeyword("NG_EMBER_BORN");
        bloomFrontMaterial = NewMaterial(_source, _colors);
        bloomFrontMaterial.EnableKeyword("NG_EMBER_BLOOM");
        bloomBackMaterial = NewMaterial(_source, _colors);
        bloomBackMaterial.EnableKeyword("NG_EMBER_BLOOM");
        bloomBackMaterial.SetFloat(BandId, 1f);
        bloomRowMaterial = NewMaterial(_source, _colors);
        bloomRowMaterial.EnableKeyword("NG_EMBER_BLOOM");
        bloomRowMaterial.SetFloat(BandId, -1f);

        int bloomLongest = BuildBloomTable();
        bloomFrontMaterial.SetTexture(TabId, bloomTable);
        bloomBackMaterial.SetTexture(TabId, bloomTable);
        bloomRowMaterial.SetTexture(TabId, bloomTable);
        bloomScratch = new uint[bloomLongest * 4];
        for (int i = 0; i < BloomSlots; i++)
        {
            Mesh mesh = NewMesh("Bloom");
            mesh.SetVertexBufferParams(bloomScratch.Length, new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UInt32, 1));
            mesh.SetVertexBufferData(bloomScratch, 0, 0, bloomScratch.Length, 0, UploadFlags);
            SetQuadIndices(mesh, bloomLongest, 65536 > bloomScratch.Length ? IndexFormat.UInt16 : IndexFormat.UInt32);
            bloomSlots[i] = new BloomSlot
            {
                mesh = mesh,
                front = NewRenderer("Bloom", mesh, bloomFrontMaterial, _grainOrder),
                back = NewRenderer("BloomBack", mesh, bloomBackMaterial, 0),
                heavy = -1,
            };
            bloomData[i * 4 + 2].x = -1f;
        }

        int heavyCount = 1;
        for (int size = 0; size < SizeCount; size++) heavyCount = Mathf.Max(heavyCount, bloomBlocks[VFX_NGPlusAxeDance.BloomHeavy * SizeCount + size].count);
        heavyScratch = new uint[heavyCount * 4];
        heavyRowOfGrain = new int[heavyCount];
        for (int s = 0; s < HeavySets; s++)
        {
            heavySets[s] = new HeavySet { meshes = new Mesh[HeavyRows], renderers = new MeshRenderer[HeavyRows] };
            for (int i = 0; i < HeavyRows; i++)
            {
                Mesh mesh = NewMesh("BloomRow");
                mesh.SetVertexBufferParams(heavyScratch.Length, new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UInt32, 1));
                SetQuadIndices(mesh, heavyCount, 65536 > heavyScratch.Length ? IndexFormat.UInt16 : IndexFormat.UInt32);
                heavySets[s].meshes[i] = mesh;
                heavySets[s].renderers[i] = NewRenderer("BloomRow", mesh, bloomRowMaterial, 0);
                heavySets[s].renderers[i].enabled = false;
            }
        }

        columns = NewDots("Columns", columnMaterial, _columnOrder, ColumnQuadCapacity * 4, IndexFormat.UInt32);
        embers = NewDots("Embers", bornMaterial, _bornOrder);
    }

    public void Dispose()
    {
        Object.Destroy(columns.mesh);
        Object.Destroy(embers.mesh);
        for (int i = 0; i < BloomSlots; i++) Object.Destroy(bloomSlots[i].mesh);
        Object.Destroy(bloomFrontMaterial);
        Object.Destroy(bloomBackMaterial);
        Object.Destroy(bloomRowMaterial);
        for (int s = 0; s < HeavySets; s++)
        {
            for (int i = 0; i < HeavyRows; i++) Object.Destroy(heavySets[s].meshes[i]);
        }
        Object.Destroy(bloomTable);
        Object.Destroy(columnMaterial);
        Object.Destroy(bornMaterial);
    }

    /// <summary>살아 있는 불씨까지 모두 지운다.</summary>
    public void Clear()
    {
        columnCount = columnVertexCount = 0;
        System.Array.Clear(born, 0, born.Length);
        bornNext = bornFrom = bornTail = bornCount = 0;
        bornDirty = BornCapacity;
        bornEnd = 0f;
        columns.renderer.enabled = false;
        embers.renderer.enabled = false;
        for (int i = 0; i < BloomSlots; i++) EndBloom(i);
    }

    /// <summary>태어난 불씨가 아직 남아 있는지.</summary>
    public bool HasLive(float _clock) => _clock < bornEnd;

    /// <summary>이번 프레임의 불 기둥을 새로 모은다.</summary>
    public void BeginFrame() => columnCount = columnVertexCount = 0;

    // // 번지는 불씨. 좌표는 화면 칸(y 아래)

    /// <summary>
    /// 베기 하나의 불씨 자리를 잡고 번호를 쓴다(자리가 없으면 -1). _center는 벤 자리(_anchor)에서 잰 원 가운데, _axes는 두 축이고
    /// 둘 다 오른쪽을 보는 모양의 값이다. _mirror(1, -1)로 좌우를 뒤집는다. _shear는 화면에서 눕힌 기울기, _backOrder는 나무 뒤쪽의 정렬값.
    /// 큰 날은 _height(땅에서 벤 자리까지의 높이, 픽셀)로 불씨마다 줄을 정한다.
    /// </summary>
    public int BirthBloom(int _shape, int _size, Vector2 _center, in Vector4 _axes, Vector2 _anchor, float _shear, int _mirror, int _backOrder, float _height)
    {
        ref BloomBlock block = ref bloomBlocks[_shape * SizeCount + _size];
        if (null == block.ids) return -1;
        int slot = 0;
        while (slot < BloomSlots && true == bloomSlots[slot].bLive) slot++;
        if (BloomSlots == slot) return -1;

        bloomData[slot * 4] = new Vector4(_anchor.x, _anchor.y, _center.x, _center.y);
        bloomData[slot * 4 + 1] = _axes;
        bloomData[slot * 4 + 2] = new Vector4(-1f, _mirror, _shear, block.texel);
        bloomData[slot * 4 + 3] = new Vector4(block.limit, VFX_NGPlusAxeDance.BloomHeavy == _shape ? 1f : 0f, 0f, 0f);

        uint high = (uint)slot << 18;
        ref BloomSlot bloom = ref bloomSlots[slot];
        bloom.bLive = true;
        bloom.back.sortingOrder = _backOrder;
        // 화면 좌우 밖이면 그리지 않게 범위를 준다. 세로 가운데는 정렬에 쓰이므로 0에 둔다
        float halfX = Mathf.Abs(_center.x) + block.reach * (Mathf.Abs(_axes.x) + Mathf.Abs(_axes.z)) + BloomMargin;
        float halfY = Mathf.Abs(_anchor.y) + Mathf.Abs(_center.y) + block.reach * (Mathf.Abs(_axes.y) + Mathf.Abs(_axes.w)) + block.rise + BloomMargin;
        Bounds bounds = new Bounds(new Vector3(_anchor.x / 32f, 0f, 0f), new Vector3(halfX / 16f, halfY / 16f, 1f));
        bloom.mesh.bounds = bounds;
        bloom.heavy = VFX_NGPlusAxeDance.BloomHeavy == _shape ? SplitHeavy(in block, high, _center, in _axes, _anchor, _height, in bounds) : -1;
        // 줄별로 나눠 담은 날은 이 메쉬를 그리지 않는다
        if (0 > bloom.heavy)
        {
            for (int i = 0; i < block.ids.Length; i++) bloomScratch[i] = block.ids[i] | high;
            bloom.mesh.SetVertexBufferData(bloomScratch, 0, 0, block.ids.Length, 0, UploadFlags);
            bloom.mesh.SetSubMesh(0, new SubMeshDescriptor(0, block.ids.Length / 4 * 6), UploadFlags);
        }
        return slot;
    }

    // 불씨를 태어난 자리의 땅 높이 줄로 나눠 담는다(태어난 순서는 지킨다). 남는 묶음이 없으면 -1
    private int SplitHeavy(in BloomBlock _block, uint _high, Vector2 _center, in Vector4 _axes, Vector2 _anchor, float _height, in Bounds _bounds)
    {
        int s = 0;
        while (s < HeavySets && true == heavySets[s].bUsed) s++;
        if (HeavySets == s) return -1;

        // 첫 훑기: 불씨마다 줄을 정하고 줄별 수를 센다
        System.Array.Clear(heavyRowCounts, 0, HeavySpan);
        int first = 0;
        int low = int.MaxValue;
        int high = int.MinValue;
        for (int i = 0; i < _block.count; i++)
        {
            Vector2 polar = _block.polar[i];
            float y = _center.y + polar.x * _axes.y + polar.y * _axes.w;
            // 칸 가운데의 높이(y 위)에서 벤 자리의 높이를 뺀 것이 땅 자리다
            float ground = -(_anchor.y + Mathf.Floor(y + 0.5f) + 0.5f) - _height;
            int row = VFX_NGPlusAxeDance.HeavyRow(ground);
            heavyRowOfGrain[i] = row;
            if (0 == i) first = row - HeavySpan / 2;
            heavyRowCounts[Mathf.Clamp(row - first, 0, HeavySpan - 1)]++;
            low = Mathf.Min(low, row);
            high = Mathf.Max(high, row);
        }

        ref HeavySet set = ref heavySets[s];
        set.bUsed = true;
        set.rows = Mathf.Min(HeavyRows, high - low + 1);
        System.Array.Clear(heavyCursors, 0, HeavyRows);
        for (int row = low; row <= high; row++) heavyCursors[Mathf.Min(HeavyRows - 1, row - low)] += heavyRowCounts[Mathf.Clamp(row - first, 0, HeavySpan - 1)];
        int from = 0;
        for (int k = 0; k < set.rows; k++)
        {
            int count = heavyCursors[k] * 4;
            heavyCursors[k] = from;
            from += count;
        }

        // 둘째 훑기: 태어난 순서대로 제 줄의 구간에 담는다
        for (int i = 0; i < _block.count; i++)
        {
            int k = Mathf.Min(HeavyRows - 1, heavyRowOfGrain[i] - low);
            int to = heavyCursors[k];
            for (int v = 0; v < 4; v++) heavyScratch[to + v] = _block.ids[i * 4 + v] | _high;
            heavyCursors[k] = to + 4;
        }

        int start = 0;
        for (int k = 0; k < set.rows; k++)
        {
            int count = heavyCursors[k] - start;
            Mesh mesh = set.meshes[k];
            if (0 < count) mesh.SetVertexBufferData(heavyScratch, start, 0, count, 0, UploadFlags);
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, count / 4 * 6), UploadFlags);
            mesh.bounds = _bounds;
            set.renderers[k].sortingOrder = VFX_NGPlusAxeDance.RowOrder(low + k);
            start = heavyCursors[k];
        }
        return s;
    }

    public void SetBloomFrame(int _slot, float _frame)
    {
        if (0 <= _slot) bloomData[_slot * 4 + 2].x = _frame;
    }

    public void EndBloom(int _slot)
    {
        if (0 > _slot) return;
        bloomSlots[_slot].bLive = false;
        int heavy = bloomSlots[_slot].heavy;
        if (0 <= heavy)
        {
            heavySets[heavy].bUsed = false;
            for (int i = 0; i < HeavyRows; i++) heavySets[heavy].renderers[i].enabled = false;
            bloomSlots[_slot].heavy = -1;
        }
        bloomData[_slot * 4 + 2].x = -1f;
        bloomSlots[_slot].front.enabled = false;
        bloomSlots[_slot].back.enabled = false;
    }

    /// <summary>
    /// _pick(0~1)번째 불씨의 _frame장 자리(아직 안 났거나 꺼졌으면 false). 반지름, 각도, 옆으로 흔들린 거리, 솟은 높이를 준다.
    /// </summary>
    public bool TrySampleGrain(int _shape, int _size, float _pick, float _frame, out float _radius, out float _angle, out float _sway, out float _up)
    {
        _radius = _angle = _sway = _up = 0f;
        ref BloomBlock block = ref bloomBlocks[_shape * SizeCount + _size];
        if (null == block.ids) return false;
        int at = block.texel + Mathf.Min(block.count - 1, (int)(_pick * block.count)) * BloomTexels;
        Color born = bloomPixels[at];
        float a = (_frame - born.r) / born.g;
        if (0f > a || 1f <= a) return false;

        Color move = bloomPixels[at + 1];
        Color turn = bloomPixels[at + 2];
        float ex = 1f - Mathf.Pow(1f - a, 3.2f);
        _radius = born.a + move.r * ex;
        _angle = born.b + turn.g * ex + turn.b * a;
        _sway = Mathf.Sin(a * 4.2f + turn.r) * 2.6f * a * block.limit;
        _up = move.a * Mathf.Pow(a, 1.5f);
        return true;
    }

    // // 불 기둥

    /// <summary>타는 불 한 기둥. (_x, _y)는 밑동(픽셀, y 위), _progress는 0~1, _time은 켜진 뒤 흐른 시간.</summary>
    public void AddColumn(float _x, float _y, float _height, float _width, float _progress, float _time, int _seed)
    {
        if (ColumnCapacity <= columnCount) return;
        int count = Mathf.Min(ColumnGrainMax, Mathf.FloorToInt(8f + _height * 0.75f + 0.5f));
        if (columnIds.Length < columnVertexCount + count * 4) return;

        columnA[columnCount] = new Vector4(_x, -_y, _height, _width);
        columnB[columnCount] = new Vector4(_progress, _time, _seed, 0f);
        AddColumnIds(count);
    }

    /// <summary>
    /// 나무에 붙은 불. (_x, _y)는 밑동(픽셀, y 위), _lean은 높이 1px당 옆으로 밀린 거리, _time은 붙은 뒤 흐른 시간.
    /// </summary>
    public void AddBurn(float _x, float _y, float _lean, float _time, float _duration, float _power, int _seed)
    {
        if (ColumnCapacity <= columnCount) return;
        int count = Mathf.Min(BurnGrainMax, Mathf.FloorToInt(BurnGrains * _power + 0.5f));
        if (columnIds.Length < columnVertexCount + count * 4) return;

        columnA[columnCount] = new Vector4(_x, -_y, _lean, _power);
        columnB[columnCount] = new Vector4(_time, _duration, _seed, 1f);
        AddColumnIds(count);
    }

    private void AddColumnIds(int _count)
    {
        int column = columnCount++;
        for (int j = 0; j < _count; j++)
        {
            uint id = (uint)(column << 9 | j << 2);
            columnIds[columnVertexCount++] = id;
            columnIds[columnVertexCount++] = id | 1u;
            columnIds[columnVertexCount++] = id | 2u;
            columnIds[columnVertexCount++] = id | 3u;
        }
    }

    // // 태어난 불씨 (좌표와 속도는 픽셀, y 위)

    /// <summary>위로 솟으며 식는 재(1~5칸).</summary>
    public void Cinder(float _x, float _y, float _vx, float _vy, float _life, float _clock)
    {
        float pick = Value();
        int shape = pick < 0.36f ? 0 : pick < 0.5f ? 1 : pick < 0.56f ? 2 : pick < 0.8f ? 3 : 4;
        Born(new BornVertex
        {
            a = new Vector4(_x, -_y, _vx, -_vy),
            b = new Vector4(_clock, _life, Range(3.6f, 6f), Range(110f, 300f)),
            c = new Vector4(BornCinder, shape, Range(0f, 6.28f), 0f),
        }, _clock + _life);
    }

    /// <summary>빛 잔상이 흘리는 불씨. (_ux, _uy)는 지나온 방향, _a·_b·_c는 알갱이의 난수.</summary>
    public void Wake(float _x, float _y, float _ux, float _uy, float _born, float _life, float _a, float _b, float _c, float _wide)
    {
        Born(new BornVertex
        {
            a = new Vector4(_x, -_y, _ux, -_uy),
            b = new Vector4(_born, _life, _a, _c),
            c = new Vector4(BornWake, _b, _wide, 0f),
        }, _born + _life);
    }

    private void Born(in BornVertex _value, float _end)
    {
        int at = bornNext * 4;
        born[at] = born[at + 1] = born[at + 2] = born[at + 3] = _value;
        bornEnds[bornNext] = _end;
        // 고리가 가득 차면 가장 오래된 칸을 덮어쓴다
        if (BornCapacity > bornCount) bornCount++;
        else bornTail = (bornTail + 1) % BornCapacity;
        if (0 == bornDirty) bornFrom = bornNext;
        bornNext = (bornNext + 1) % BornCapacity;
        if (BornCapacity > bornDirty) bornDirty++;
        bornEnd = Mathf.Max(bornEnd, _end);
    }

    /// <summary>시계를 _seconds만큼 되돌릴 때 태어난 때도 함께 옮긴다.</summary>
    public void Shift(float _seconds)
    {
        for (int i = 0; i < born.Length; i++) born[i].b.x -= _seconds;
        for (int i = 0; i < bornEnds.Length; i++) bornEnds[i] -= _seconds;
        bornEnd -= _seconds;
        bornFrom = 0;
        bornDirty = BornCapacity;
    }

    // // 올리기

    public void Upload(float _clock)
    {
        // 숲에 들어온 첫 프레임에 보이지 않는 칸을 하나씩 그려 셰이더를 미리 만들어 둔다
        bool bWarm = false == bWarmed;
        bWarmed = true;

        if (true == bWarm && 0 == columnCount) AddColumn(0f, 0f, 0f, 0f, 1f, 0f, 0);
        if (0 < columnCount)
        {
            columnMaterial.SetVectorArray(ColumnAId, columnA);
            columnMaterial.SetVectorArray(ColumnBId, columnB);
        }
        SetDots(columns, columnIds, columnVertexCount);

        if (0 < bornDirty)
        {
            int first = Mathf.Min(bornDirty, BornCapacity - bornFrom);
            embers.mesh.SetVertexBufferData(born, bornFrom * 4, bornFrom * 4, first * 4, 0, UploadFlags);
            if (first < bornDirty) embers.mesh.SetVertexBufferData(born, 0, 0, (bornDirty - first) * 4, 0, UploadFlags);
            bornDirty = 0;
        }
        bornMaterial.SetFloat(ClockId, _clock);
        embers.renderer.enabled = true == bWarm || _clock < bornEnd;
        TrimBorn(_clock);

        bool bBloom = bWarm;
        for (int i = 0; i < BloomSlots; i++)
        {
            bool bDraw = bloomSlots[i].bLive || (true == bWarm && 0 == i);
            int heavy = bloomSlots[i].heavy;
            bloomSlots[i].front.enabled = bDraw && 0 > heavy;
            bloomSlots[i].back.enabled = bDraw && 0 > heavy;
            bBloom |= bDraw;
            if (0 > heavy) continue;
            for (int k = 0; k < heavySets[heavy].rows; k++) heavySets[heavy].renderers[k].enabled = true;
        }
        if (true == bWarm && false == bloomSlots[0].bLive) bloomSlots[0].mesh.SetSubMesh(0, new SubMeshDescriptor(0, 6), UploadFlags);
        if (false == bBloom) return;
        bloomFrontMaterial.SetVectorArray(BloomId, bloomData);
        bloomBackMaterial.SetVectorArray(BloomId, bloomData);
        bloomRowMaterial.SetVectorArray(BloomId, bloomData);
    }

    // 다 꺼진 앞쪽 칸을 빼고 남은 구간만 그린다. 구간이 고리 끝을 넘으면 고리 전체를 그린다
    private void TrimBorn(float _clock)
    {
        while (0 < bornCount && bornEnds[bornTail] <= _clock)
        {
            bornTail = (bornTail + 1) % BornCapacity;
            bornCount--;
        }
        // 남은 것이 없으면 처음 칸부터 다시 쓴다
        if (0 == bornCount) bornNext = bornTail = 0;

        bool bWrapped = BornCapacity < bornTail + bornCount;
        int first = true == bWrapped ? 0 : bornTail;
        // 처음 한 번은 셰이더를 만들어 두려고 빈 칸 하나를 그린다
        int count = true == bWrapped ? BornCapacity : Mathf.Max(1, bornCount);
        embers.mesh.SetSubMesh(0, new SubMeshDescriptor(first * 6, count * 6), UploadFlags);
    }

    private static void SetDots(in Dots _dots, uint[] _ids, int _count)
    {
        _dots.renderer.enabled = 0 < _count;
        if (0 == _count) return;
        _dots.mesh.SetVertexBufferData(_ids, 0, 0, _count, 0, UploadFlags);
        _dots.mesh.SetSubMesh(0, new SubMeshDescriptor(0, _count / 4 * 6), UploadFlags);
    }

    // // 만들기

    // 쓰는 (모양, 크기)마다 불씨의 바뀌지 않는 값을 표에 담고 태어난 순서의 번호 묶음을 만든다. 가장 긴 묶음의 불씨 수를 돌려준다
    private int BuildBloomTable()
    {
        int texels = 0;
        int longest = 1;
        for (int shape = 0; shape < VFX_NGPlusAxeDance.BloomShapeCount; shape++)
        {
            float span = VFX_NGPlusAxeDance.BloomCircle == shape ? SpanCircle : SpanCut;
            for (int size = 0; size < SizeCount; size++)
            {
                if (false == VFX_NGPlusAxeDance.BloomUses(shape, size)) continue;
                int n = Mathf.FloorToInt(VFX_NGPlusAxeDance.BloomRadiusOf(shape, size) * VFX_NGPlusAxeDance.BloomSpanOf(shape) * span + 0.5f);
                bloomBlocks[shape * SizeCount + size] = new BloomBlock { texel = texels, count = n, limit = Mathf.Min(VFX_NGPlusAxeDance.BloomScaleOf(size), 1.4f) };
                texels += n * BloomTexels;
                longest = Mathf.Max(longest, n);
            }
        }

        int height = (texels + TableWidth - 1) / TableWidth;
        bloomPixels = new Color[TableWidth * height];
        for (int shape = 0; shape < VFX_NGPlusAxeDance.BloomShapeCount; shape++)
        {
            for (int size = 0; size < SizeCount; size++)
            {
                if (true == VFX_NGPlusAxeDance.BloomUses(shape, size)) FillBloom(shape, size, ref bloomBlocks[shape * SizeCount + size]);
            }
        }
        bloomTable = new Texture2D(TableWidth, height, TextureFormat.RGBAFloat, false, true) { name = "AxeDanceBloom", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        bloomTable.SetPixels(bloomPixels);
        bloomTable.Apply(false, true);
        return longest;
    }

    private void FillBloom(int _shape, int _size, ref BloomBlock _block)
    {
        bool bCircle = VFX_NGPlusAxeDance.BloomCircle == _shape;
        bool bHeavy = VFX_NGPlusAxeDance.BloomHeavy == _shape;
        float radius = VFX_NGPlusAxeDance.BloomRadiusOf(_shape, _size);
        float span = VFX_NGPlusAxeDance.BloomSpanOf(_shape);
        float thick = VFX_NGPlusAxeDance.BloomThickOf(_shape, _size);
        float sweep = VFX_NGPlusAxeDance.BloomSweepOf(_shape);
        float inside = VFX_NGPlusAxeDance.BloomInsideOf(_shape);
        float limit = _block.limit;
        int seed = VFX_NGPlusAxeDance.BloomSeedOf(_shape);
        int n = _block.count;
        float[] keys = new float[n];
        int[] order = new int[n];

        for (int i = 0; i < n; i++)
        {
            float rk = Mathf.Pow(Grain(i, 2, seed), 1.25f);
            float l = 1f - (i + Grain(i, 8, seed)) / n;
            float end = sweep * 0.5f - span * l;
            float born = VFX_NGPlusAxeDance.BloomArrive(_shape, 0.5f + end / sweep)
                + (bCircle ? 1.3f : 0.8f) * (0.45f + 0.35f * (1f - l)) * (0.6f + 0.8f * Grain(i, 9, seed));
            float life = (bCircle ? 5.4f : bHeavy ? 4f : 4.8f) * (1f + 0.25f * rk) * (0.45f + 0.75f * Mathf.Pow(Grain(i, 1, seed), 1.2f));

            float env = Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Min(1f, (1f - l) * 0.86f + 0.1f)), 0.7f);
            float bl = Noise(l * span * 2.6f + 3f, seed + 11);
            float b2 = Noise(l * span * 6f + 9f, seed + 17);
            float body = bHeavy ? thick * 0.62f * Mathf.Pow(1f - l, 1.2f) * (1f - rk) : thick * 0.6f * env * (1f - rk) + thick * 0.15f;
            float push = ((bCircle ? 9f : 7f) + (bCircle ? 25f : 19f) * bl * bl + 8f * b2) * env * limit * (0.04f + 0.96f * rk);
            float fromRadius = radius * (1f - inside * l * l) - body + (Grain(i, 6, seed) - 0.5f) * 3f;

            int at = _block.texel + i * BloomTexels;
            bloomPixels[at] = new Color(born, life, end, fromRadius);
            bloomPixels[at + 1] = new Color(push, rk, (1.25f - rk) * (0.6f + 0.8f * Grain(i, 7, seed)) * Mathf.Pow(env, 0.4f),
                (3f + 16f * bl + 6f * Grain(i, 3, seed)) * limit);
            bloomPixels[at + 2] = new Color(l * span * 5f + bl * 5f + rk * 2f, 0.13f * Grain(i, 4, seed), (b2 - 0.5f) * 0.16f,
                (Grain(i, 5, seed) - 0.5f) * 0.34f - 0.12f * bl);
            // 시안은 겹친 칸에서 뜨거운 색이 이긴다. 뜨거울 불씨가 나중에 그려지게 색 치우침·바깥 치우침·난 때로 줄을 세운다
            keys[i] = born + 0.3f * life - rk - 6f * bloomPixels[at + 2].a;
            order[i] = i;
            _block.reach = Mathf.Max(_block.reach, fromRadius + push);
            _block.rise = Mathf.Max(_block.rise, bloomPixels[at + 1].a);
        }

        System.Array.Sort(keys, order);
        if (true == bHeavy)
        {
            _block.polar = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                Color born = bloomPixels[_block.texel + order[i] * BloomTexels];
                _block.polar[i] = new Vector2(born.a * Mathf.Sin(born.b), born.a * Mathf.Cos(born.b));
            }
        }
        _block.ids = new uint[n * 4];
        for (int i = 0; i < n; i++)
        {
            for (int k = 0; k < 4; k++) _block.ids[i * 4 + k] = (uint)(order[i] << 2 | k);
        }
    }

    // 시안의 불씨 난수와 noise1
    private static float Grain(int _grain, int _value, int _seed) => Mix(_grain * 3 + _value * 0.37, _seed + _value * 7);

    private static float Noise(float _x, int _seed)
    {
        int i = Mathf.FloorToInt(_x);
        float t = _x - i;
        return Mathf.Lerp(Mix(i, _seed), Mix(i + 1, _seed), t * t * (3f - 2f * t));
    }

    // 시안과 같은 섞기. 앞 값이 정수가 아니어서 소수까지 곱한 뒤 버림한다
    private static float Mix(double _a, double _b)
    {
        unchecked
        {
            uint h = (uint)(long)(_a * 374761393.0 + _b * 668265263.0);
            h = (h ^ (h >> 13)) * 1274126177u;
            return (h ^ (h >> 16)) / 4294967296f;
        }
    }

    private static Material NewMaterial(Material _source, Material _colors)
    {
        Material material = new Material(_source);
        CopyColor(material, _colors, "_ColorWhite");
        CopyColor(material, _colors, "_ColorYellow");
        CopyColor(material, _colors, "_ColorOrange");
        CopyColor(material, _colors, "_ColorRed");
        material.SetFloat(WhiteGlowId, _colors.GetFloat(WhiteGlowId));
        return material;
    }

    private static void CopyColor(Material _to, Material _from, string _name) => _to.SetColor(_name, _from.GetColor(_name));

    private Dots NewDots(string _name, Material _material, int _order, int _vertexCapacity, IndexFormat _format)
    {
        Mesh mesh = NewMesh(_name);
        mesh.SetVertexBufferParams(_vertexCapacity, new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UInt32, 1));
        SetQuadIndices(mesh, _vertexCapacity / 4, _format);
        return new Dots { mesh = mesh, renderer = NewRenderer(_name, mesh, _material, _order) };
    }

    private Dots NewDots(string _name, Material _material, int _order)
    {
        Mesh mesh = NewMesh(_name);
        mesh.SetVertexBufferParams(born.Length,
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 4));
        mesh.SetVertexBufferData(born, 0, 0, born.Length, 0, UploadFlags);
        SetQuadIndices(mesh, BornCapacity, IndexFormat.UInt16);
        mesh.SetSubMesh(0, new SubMeshDescriptor(0, BornCapacity * 6), UploadFlags);
        return new Dots { mesh = mesh, renderer = NewRenderer(_name, mesh, _material, _order) };
    }

    private static Mesh NewMesh(string _name)
    {
        Mesh mesh = new Mesh { name = "AxeDance" + _name };
        mesh.MarkDynamic();
        return mesh;
    }

    private static void SetQuadIndices(Mesh _mesh, int _quads, IndexFormat _format)
    {
        _mesh.SetIndexBufferParams(_quads * 6, _format);
        if (IndexFormat.UInt16 == _format)
        {
            ushort[] indices = new ushort[_quads * 6];
            for (int i = 0; i < indices.Length; i++) indices[i] = (ushort)(i / 6 * 4 + Corner(i % 6));
            _mesh.SetIndexBufferData(indices, 0, 0, indices.Length, UploadFlags);
        }
        else
        {
            int[] indices = new int[_quads * 6];
            for (int i = 0; i < indices.Length; i++) indices[i] = i / 6 * 4 + Corner(i % 6);
            _mesh.SetIndexBufferData(indices, 0, 0, indices.Length, UploadFlags);
        }
        _mesh.subMeshCount = 1;
        _mesh.SetSubMesh(0, new SubMeshDescriptor(0, 0), UploadFlags);
        _mesh.bounds = new Bounds(Vector3.zero, new Vector3(2000f, 2000f, 10f));
    }

    private static int Corner(int _index) => 0 == _index || 3 == _index ? 0 : 1 == _index ? 1 : 5 == _index ? 3 : 2;

    private MeshRenderer NewRenderer(string _name, Mesh _mesh, Material _material, int _order)
    {
        GameObject child = new GameObject(_name);
        child.transform.SetParent(root, false);
        child.AddComponent<MeshFilter>().sharedMesh = _mesh;
        MeshRenderer renderer = child.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = _material;
        renderer.sortingLayerID = layer;
        renderer.sortingOrder = _order;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.enabled = false;
        return renderer;
    }

    private float Value() => (float)random.NextDouble();
    private float Range(float _min, float _max) => _min + (_max - _min) * (float)random.NextDouble();
}
