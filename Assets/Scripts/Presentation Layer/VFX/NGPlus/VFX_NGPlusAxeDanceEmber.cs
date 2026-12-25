using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// [새 게임+ 전용] 도끼군무의 불 알갱이. 자리는 NGPlusAxeDanceEmber 셰이더가 계산하고 여기서는 번호와 값만 넘긴다.
///  - 베기 알갱이: 초승달마다 알갱이 번호 묶음을 이어 붙인다. 뒤로 도는 알갱이는 땅 높이 줄별 메쉬로 한 번 더 그려 나무에 가려지게 한다.
///  - 불 기둥: 타는 나무의 불과 솟는 불길.
///  - 태어난 불씨: 고리 버퍼에 태어날 때 한 번만 쓴다.
/// 좌표는 월드 픽셀(32 PPU, y 위)로 받아 셰이더의 화면 칸(y 아래)으로 뒤집어 넘긴다. 모든 버퍼는 만들 때 한 번 잡는다.
/// </summary>
public sealed class VFX_NGPlusAxeDanceEmber
{
    private const int SlashSlots = 128;       // 알갱이를 갖는 베기 수(셰이더 _Slash 크기의 1/4). 넘으면 새 베기의 알갱이는 그리지 않는다
    private const int RowSlashSlots = 32;     // 줄 하나에서 뒤로 도는 알갱이를 갖는 베기 수
    /// <summary>불 기둥이 이만큼 진행하면 셰이더가 더 그리지 않는다. 자리를 차지하지 않게 넘기지 않는다.</summary>
    public const float ColumnEnd = 0.915f;
    private const int SizeCount = 3;
    private const int TableWidth = 1024;
    private const int ColumnCapacity = 640;   // 셰이더 _ColumnA·_ColumnB의 크기와 같다
    private const int ColumnGrainMax = 64;
    private const int ColumnQuadCapacity = 16000;
    private const int BornCapacity = 4096;
    private const int BornPuff = 6;
    private const int BornCinder = 7;
    private const int BornWake = 8;

    private static readonly int SlashId = Shader.PropertyToID("_Slash");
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

    private const MeshUpdateFlags UploadFlags = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontResetBoneBounds | MeshUpdateFlags.DontRecalculateBounds;

    //외부 의존성
    private readonly Transform root;
    private readonly int layer;

    //내부 의존성
    private readonly System.Random random = new System.Random();
    private readonly Material frontMaterial;
    private readonly Material backMaterial;
    private readonly Material columnMaterial;
    private readonly Material bornMaterial;
    private readonly Texture2D table;
    private readonly uint[][] blocks;          // (모양, 크기)마다 태어난 순서의 알갱이 번호
    private readonly uint[] scratch;
    private readonly Vector4[] slashData = new Vector4[SlashSlots * 4];
    private readonly int[] slashBlock = new int[SlashSlots];
    private readonly Dots front;
    private readonly Dots[] rows;
    private readonly int[] rowSlots;
    private readonly int[] rowCounts;
    private readonly Vector4[] columnA = new Vector4[ColumnCapacity];
    private readonly Vector4[] columnB = new Vector4[ColumnCapacity];
    private readonly uint[] columnIds = new uint[ColumnQuadCapacity * 4];
    private readonly Dots columns;
    private readonly BornVertex[] born = new BornVertex[BornCapacity * 4];
    private readonly Dots embers;

    //상태 변수
    private int slashCount;
    private int columnCount;
    private int columnVertexCount;
    private int bornNext;
    private int bornFrom;
    private int bornDirty;
    private float bornEnd;
    private bool bWarmed;

    /// <summary>알갱이를 셀 수 있는 줄 수(VFX의 땅 높이 줄과 번호가 같다).</summary>
    public readonly int RowCount;

    public VFX_NGPlusAxeDanceEmber(Material _source, Material _colors, Transform _root, int _layer, int _grainOrder, int _columnOrder, int _bornOrder, int _rowCount)
    {
        root = _root;
        layer = _layer;
        RowCount = _rowCount;
        rows = new Dots[_rowCount];
        rowSlots = new int[_rowCount * RowSlashSlots];
        rowCounts = new int[_rowCount];

        frontMaterial = NewMaterial(_source, _colors);
        backMaterial = NewMaterial(_source, _colors);
        backMaterial.SetFloat(BandId, 1f);
        columnMaterial = NewMaterial(_source, _colors);
        columnMaterial.EnableKeyword("NG_EMBER_COLUMN");
        bornMaterial = NewMaterial(_source, _colors);
        bornMaterial.EnableKeyword("NG_EMBER_BORN");

        int shapeCount = VFX_NGPlusAxeDance.SlashShapeCount;
        blocks = new uint[shapeCount * SizeCount][];
        table = new Texture2D(TableWidth, shapeCount, TextureFormat.RGBAFloat, false, true) { name = "AxeDanceGrains", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        int longest = BuildTable(shapeCount);
        frontMaterial.SetTexture(TabId, table);
        backMaterial.SetTexture(TabId, table);

        scratch = new uint[SlashSlots * longest];
        front = NewDots("Grains", frontMaterial, _grainOrder, SlashSlots * longest, IndexFormat.UInt32);
        for (int i = 0; i < _rowCount; i++) rows[i] = NewDots("GrainRow", backMaterial, 0, RowSlashSlots * longest, IndexFormat.UInt16);
        columns = NewDots("Columns", columnMaterial, _columnOrder, ColumnQuadCapacity * 4, IndexFormat.UInt16);
        embers = NewDots("Embers", bornMaterial, _bornOrder);
    }

    public void Dispose()
    {
        Object.Destroy(front.mesh);
        for (int i = 0; i < RowCount; i++) Object.Destroy(rows[i].mesh);
        Object.Destroy(columns.mesh);
        Object.Destroy(embers.mesh);
        Object.Destroy(frontMaterial);
        Object.Destroy(backMaterial);
        Object.Destroy(columnMaterial);
        Object.Destroy(bornMaterial);
        Object.Destroy(table);
    }

    /// <summary>살아 있는 불씨까지 모두 지운다.</summary>
    public void Clear()
    {
        slashCount = columnCount = columnVertexCount = 0;
        System.Array.Clear(rowCounts, 0, rowCounts.Length);
        System.Array.Clear(born, 0, born.Length);
        bornNext = bornFrom = 0;
        bornDirty = BornCapacity;
        bornEnd = 0f;
        front.renderer.enabled = false;
        for (int i = 0; i < RowCount; i++) rows[i].renderer.enabled = false;
        columns.renderer.enabled = false;
        embers.renderer.enabled = false;
    }

    /// <summary>태어난 불씨가 아직 남아 있는지.</summary>
    public bool HasLive(float _clock) => _clock < bornEnd;

    /// <summary>이번 프레임의 베기와 불 기둥을 새로 모은다.</summary>
    public void BeginFrame()
    {
        slashCount = columnCount = columnVertexCount = 0;
        System.Array.Clear(rowCounts, 0, rowCounts.Length);
    }

    public void SetRowOrder(int _row, int _sortingOrder) => rows[_row].renderer.sortingOrder = _sortingOrder;

    /// <summary>
    /// 초승달 하나의 알갱이. 값은 셰이더 _Slash와 같은 네 칸(화면 칸 좌표)이고, _row는 뒤로 도는 알갱이를 담을 줄(-1이면 앞쪽만).
    /// </summary>
    public void AddSlash(int _shape, int _size, in Vector4 _circle, in Vector4 _axes, in Vector4 _grain, in Vector4 _anchor, int _row)
    {
        if (SlashSlots <= slashCount) return;
        int slot = slashCount++;
        slashData[slot * 4] = _circle;
        slashData[slot * 4 + 1] = _axes;
        slashData[slot * 4 + 2] = _grain;
        slashData[slot * 4 + 3] = _anchor;
        slashBlock[slot] = _shape * SizeCount + _size;
        if (0 <= _row && RowSlashSlots > rowCounts[_row]) rowSlots[_row * RowSlashSlots + rowCounts[_row]++] = slot;
    }

    // // 불 기둥

    /// <summary>타는 불 한 기둥. (_x, _y)는 밑동(픽셀, y 위), _progress는 0~1, _time은 켜진 뒤 흐른 시간.</summary>
    public void AddColumn(float _x, float _y, float _height, float _width, float _progress, float _time, int _seed)
    {
        if (ColumnCapacity <= columnCount) return;
        int count = Mathf.Min(ColumnGrainMax, Mathf.FloorToInt(8f + _height * 0.75f + 0.5f));
        if (columnIds.Length < columnVertexCount + count * 4) return;

        int column = columnCount++;
        columnA[column] = new Vector4(_x, -_y, _height, _width);
        columnB[column] = new Vector4(_progress, _time, _seed, 0f);
        for (int j = 0; j < count; j++)
        {
            uint id = (uint)(column << 8 | j << 2);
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

    /// <summary>작아지며 솟는 불티 도장.</summary>
    public void Puff(float _x, float _y, float _vx, float _vy, float _size, float _life, float _clock)
    {
        Born(new BornVertex
        {
            a = new Vector4(_x, -_y, _vx, -_vy),
            b = new Vector4(_clock, _life, 5f, Range(150f, 330f)),
            c = new Vector4(BornPuff, _size, Range(0f, 6.28f), 0f),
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
        if (0 == bornDirty) bornFrom = bornNext;
        bornNext = (bornNext + 1) % BornCapacity;
        if (BornCapacity > bornDirty) bornDirty++;
        bornEnd = Mathf.Max(bornEnd, _end);
    }

    /// <summary>시계를 _seconds만큼 되돌릴 때 태어난 때도 함께 옮긴다.</summary>
    public void Shift(float _seconds)
    {
        for (int i = 0; i < born.Length; i++) born[i].b.x -= _seconds;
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

        if (true == bWarm && 0 == slashCount)
        {
            slashData[0] = new Vector4(0f, 0f, 0f, 10f);
            AddSlash(0, 0, in slashData[0], default, default, default, 0);
        }
        if (0 < slashCount)
        {
            frontMaterial.SetVectorArray(SlashId, slashData);
            backMaterial.SetVectorArray(SlashId, slashData);
        }

        int count = 0;
        for (int i = 0; i < slashCount; i++) count = Append(count, i);
        SetDots(front, scratch, count);

        for (int row = 0; row < RowCount; row++)
        {
            count = 0;
            for (int i = 0; i < rowCounts[row]; i++) count = Append(count, rowSlots[row * RowSlashSlots + i]);
            SetDots(rows[row], scratch, count);
        }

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
    }

    private int Append(int _count, int _slot)
    {
        uint[] block = blocks[slashBlock[_slot]];
        uint high = (uint)_slot << 11;
        for (int i = 0; i < block.Length; i++) scratch[_count++] = block[i] | high;
        return _count;
    }

    private static void SetDots(in Dots _dots, uint[] _ids, int _count)
    {
        _dots.renderer.enabled = 0 < _count;
        if (0 == _count) return;
        _dots.mesh.SetVertexBufferData(_ids, 0, 0, _count, 0, UploadFlags);
        _dots.mesh.SetSubMesh(0, new SubMeshDescriptor(0, _count / 4 * 6), UploadFlags);
    }

    // // 만들기

    // 베기 모양마다 알갱이 값(태어난 장, 수명, 각도, 안쪽 비율, 솟는 높이, 크기, 색 치우침, 위상)을 표에 담고, 크기마다 태어난 순서 번호 묶음을 만든다
    private int BuildTable(int _shapeCount)
    {
        Color[] pixels = new Color[TableWidth * _shapeCount];
        int longest = 4;
        for (int shape = 0; shape < _shapeCount; shape++)
        {
            float sweep = VFX_NGPlusAxeDance.SlashSweepOf(shape);
            int seed = VFX_NGPlusAxeDance.SlashSeedOf(shape);
            int most = Mathf.Min(TableWidth / 2, Count(shape, SizeCount - 1, sweep));
            float[] tb = new float[most];
            for (int i = 0; i < most; i++)
            {
                tb[i] = Mathf.Pow(Hash(i, 1, seed), 1.7f) * 4.8f;
                float late = Mathf.Clamp01((tb[i] - 1f) / 5f);
                float angle = sweep * (VFX_NGPlusAxeDance.SlashHead(tb[i]) - 0.5f) - Hash(i, 3, seed) * (0.5f + (sweep * 0.75f - 0.5f) * late);
                pixels[shape * TableWidth + i * 2] = new Color(tb[i], 2.2f + 3f * Hash(i, 2, seed), angle, 0.22f + 0.7f * Hash(i, 4, seed));
                pixels[shape * TableWidth + i * 2 + 1] = new Color(4f + 22f * Mathf.Pow(Hash(i, 5, seed), 1.4f), (1.2f + 2.5f * Mathf.Pow(Hash(i, 6, seed), 1.3f)) * (1f - 0.3f * late),
                    (Hash(i, 7, seed) - 0.5f) * 0.3f + late * 0.12f, Hash(i, 8, seed) * 6f);
            }

            for (int size = 0; size < SizeCount; size++)
            {
                int n = Mathf.Min(most, Count(shape, size, sweep));
                float[] keys = new float[n];
                int[] order = new int[n];
                for (int i = 0; i < n; i++)
                {
                    keys[i] = tb[i];
                    order[i] = i;
                }
                System.Array.Sort(keys, order);

                uint[] block = new uint[n * 4];
                for (int i = 0; i < n; i++)
                {
                    for (int k = 0; k < 4; k++) block[i * 4 + k] = (uint)(order[i] << 2 | k);
                }
                blocks[shape * SizeCount + size] = block;
                longest = Mathf.Max(longest, block.Length);
            }
        }
        table.SetPixels(pixels);
        table.Apply(false, true);
        return longest;
    }

    private static int Count(int _shape, int _size, float _sweep) => Mathf.RoundToInt(_sweep * VFX_NGPlusAxeDance.SlashRadius(_shape, _size) * 1.5f);

    // 시안과 같은 섞기. 앞 값이 정수가 아니어서 소수까지 곱한 뒤 버림한다
    private static float Hash(int _grain, int _value, int _seed)
    {
        unchecked
        {
            double a = _grain * 3 + _value * 0.37;
            double b = _seed + 40 + _value;
            uint h = (uint)(long)(a * 374761393.0 + b * 668265263.0);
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
