using System.Collections.Generic;
using System.Runtime.InteropServices;
using PresentationLayer.VFX;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// [새 게임+ 전용] 도끼군무의 그리기. 좌표는 모두 월드 픽셀(32 PPU, y 위)이고 방향은 등각 각도(도)다. 판정은 하지 않는다.
///
///  - 입자·섬광·불덩이·자국: PixelPainter 한 장(맨 앞). 밝은 색이 위에 오게 색 단계별로 모아 찍는다.
///  - 빛 잔상: 도끼가 1픽셀 갈 때마다 자리를 남긴다. 평소 비행은 그 자리를 이은 띠(셰이더)로, 액티브 중에는 PixelPainter 점으로 그린다. 둘 다 그 도끼 바로 뒤다.
///  - 베고 불이 번지기(기본 공격과 액티브): 날은 NGPlusAxeDanceFx, 번지는 불씨는 NGPlusAxeDanceEmber 셰이더가 칸마다 계산한다. CPU는 감싸는 띠만 만든다.
///  - 벤 자리의 틈(10자루 액티브)과 벤 자국(5자루 액티브)은 NGPlusAxeDanceFx 셰이더가 그린다.
///  - 나무 뒤로 도는 날은 땅 높이 줄별 메쉬에 담아 나무에 가려진다. 5자루의 큰 날은 앞쪽까지 모두 줄별로 나눠 담는다.
///  - 번지는 불씨, 나무에 붙은 불, 떨어져 나온 불씨: VFX_NGPlusAxeDanceEmber(NGPlusAxeDanceEmber 셰이더).
///  - 도는 도끼: NGPlusAxeDanceSpin 셰이더가 옆모습 그림을 회전면에 눕혀 32PPU 칸에 다시 찍는다.
///
/// 모든 버퍼는 만들 때 한 번 잡는다. 시간은 Tick(dt)로만 흐른다(순간 멈춤은 dt 0). 재질이 비어 있으면 아무것도 그리지 않는다.
/// </summary>
public sealed class VFX_NGPlusAxeDance
{
    public const int KindDot = 0;
    public const int KindCross = 1;
    public const int KindDiamond = 2;
    public const int KindStreak = 3;
    private const int KindPuff = 4;

    private const int SlashGapShape = 2;

    // 베고 불이 번지는 베기의 모양. 0~3 난무, 4 기본 공격 한 바퀴, 5 지나가며 스치기, 6 다섯 자루가 함께
    public const int BloomShapeCount = 7;
    public const int BloomCircle = 4;
    public const int BloomGraze = 5;
    public const int BloomHeavy = 6;
    /// <summary>피해가 들어가는 크게 베이는 순간까지 걸리는 시간(초). SpinCut을 부른 때부터 잰다.</summary>
    public const float CutDelay = 0.07f;
    private const float BloomLife = 0.68f;
    private const float BloomGrazeLife = 0.26f;
    private const float BloomLastFrame = 9.75f;
    private const float BloomHeavyFlat = 0.5f;       // 다섯 자루용 큰 날이 도는 면의 세로 눌림
    private const float BloomThickScaleMax = 1.7f;
    private const float BloomSpanScale = 0.96f;
    private const float HeavyFrames = 4f;            // 묵직한 베기가 다 도는 장

    private const float Ppu = 32f;
    private const float Tau = Mathf.PI * 2f;
    private const string SortingLayerName = "Objects";
    // 맨 앞의 겹 순서: 날의 바탕 → 번지는 불씨 → 날의 심지와 틈 → 불 기둥 → 태어난 불씨 → 입자
    private const float DrainGradePriority = 100f;   // 숲 색 보정(StageAtmosphere, 10)보다 위
    private const int GrainSortingOrder = 32762;
    private const int ShapeSortingOrder = 32763;
    private const int ColumnSortingOrder = 32764;
    private const int EmberSortingOrder = 32765;
    private const int ParticleSortingOrder = 32766;
    /// <summary>베는 중인 도끼가 불꽃과 나무에 묻히지 않게 올리는 순서.</summary>
    public const int FrontSortingOrder = 32767;

    private const int ParticleCapacity = 2000;
    private const int RunCapacity = 5500;      // 색 단계마다 맨 앞 그림의 가로줄 수
    private const int ParticleQuadCapacity = 16000;
    private const int FlashCapacity = 256;
    private const int ImpactCapacity = 128;
    private const int BurnCapacity = 128;
    private const float BurnTail = 0.18f;      // 타는 시간이 끝난 뒤 늦게 난 불씨가 남는 시간
    private const float BurnDelay = 0.1f;      // 기본 공격에 맞고 불이 붙기까지
    private const int GushCapacity = 384;
    private const int ScarCapacity = 96;
    private const int SlitCapacity = 128;      // 동시에 떠 있는 자국 수(나무 40그루가 한 나무에 3번까지 겹친다)
    private const float SlitLife = 0.26f;
    private const int GhostCapacity = 640;
    private const float GhostLife = 0.36f;     // 빛 잔상 한 조각이 사라지는 시간
    private const float GhostKeep = 0.8f;
    private const int RowCapacity = 24;
    private const int RowQuadCapacity = 512;
    private const int ShapeQuadCapacity = 8000;
    private const float RowHeight = 1.25f;     // 나무 뒤를 지나는 것을 나누는 땅 높이 줄(월드). 줄마다 세 번 그리므로 좁히면 그리기 횟수가 는다
    private const int SlashCapacity = 256;
    private const int WakeQuadCapacity = 200;
    private const int WakeStep = 4;            // 잔상 띠의 한 토막(픽셀)
    private const float WakeLife = 0.26f;
    private const float TailLife = 0.11f;      // 이어진 꼬리가 사라지는 시간
    private const float TailHalf = 3.4f;       // 이어진 꼬리의 도끼 쪽 반폭(픽셀). 셰이더의 값과 같다
    private const float HeadRide = 0.93f / 1.18f; // 도끼가 따라 도는 반지름(날 반지름에 대한 비율, 날 두께의 가운데)
    private const float ClockWrap = 256f;      // 시계가 이만큼 되면 되돌려 정밀도를 지킨다

    private const int ThumpCapacity = 48;
    private const float OrbitHopHeight = 30f;    // 베인 나무가 튀는 최고 높이(픽셀). 본편의 화면 밖 판정 범위(위 4) 안이어야 한다
    private const float OrbitGravity = 1050f;    // NGPlusTreeRide의 Gravity와 같다(px/초²)
    private const float CutPower = 1.6f;
    private const float OrbitFlat = 0.64f;     // 눕혀 도는 날의 세로 눌림
    private const float SprayScale = 0.55f;    // 튀는 불똥의 크기
    private const float NoFloor = -100000f;

    private const int ShapeWake = 5;
    private const int ShapeTail = 6;           // 끊기지 않는 꼬리
    private const int ShapeGap = 8;
    private const int ShapeSlit = 9;
    private const int ShapeBloom = 10;         // 10 + 모양. 불씨 아래에 깐다
    private const int ShapeBloomTop = 20;      // 20 + 모양. 불씨 위에 심지 색만 덧그린다

    private const float GapRadius = 420f;      // 벤 자리의 틈이 따르는 원의 반지름(크기 단계를 곱한다)
    private static readonly float[] SlashSizes = { 0.72f, 0.98f, 1.26f, 1.95f };
    // 장(0~9)마다 날끝이 간 만큼과 틈이 닫힌 만큼
    private static readonly float[] HeadTable = { 0.16f, 0.44f, 0.7f, 0.86f, 0.95f, 1f, 1.03f, 1.05f, 1.07f, 1.08f };
    private static readonly float[] GapClose = { 0f, 0f, 0f, 0f, 0.1f, 0.3f, 0.52f, 0.72f, 0.88f, 1f };
    // 베고 불이 번지는 베기 모양마다: 반지름, 가장 긴 길이, 두께, 쓸어간 각도, 안쪽 파임, 쓰는 크기(비트)
    private static readonly float[] BloomRadii = { 39f, 34f, 52f, 31f, 50f, 33f, 87f };
    private static readonly float[] BloomSpans = { 2.9f, 2f, 1.9f, 3.5f, 3.9f, 1.9f, 2.5f };
    private static readonly float[] BloomThicks = { 13.3f, 15.4f, 13.3f, 11.9f, 19.6f, 11.9f, 21f };
    private static readonly float[] BloomSweeps = { 4.2f, 2.9f, 2.7f, 4.9f, 5.6f, 2.6f, 3.6f };
    private static readonly float[] BloomInsides = { 0.3f, 0.18f, 0.14f, 0.36f, 0.3f, 0.18f, 0.16f };
    private static readonly int[] BloomSizeMasks = { 0x7, 0x7, 0x7, 0x7, 0x6, 0x1, 0x8 };
    private static readonly int[] CircleShears = { 0, 1, -1 };

    private static readonly int ColorWhiteId = Shader.PropertyToID("_ColorWhite");
    private static readonly int ColorYellowId = Shader.PropertyToID("_ColorYellow");
    private static readonly int ColorOrangeId = Shader.PropertyToID("_ColorOrange");
    private static readonly int ColorRedId = Shader.PropertyToID("_ColorRed");
    // 흑백의 숲별 값. 순서는 풀빛너른·몽글포자·별뿌리·용암
    private static readonly float[] GrayLevels = { 1.15f, 0.672f, 0.8f, 0.9f };    // 회색의 밝기 배율(선형)
    private static readonly float[] GrayShoulders = { 4.2f, 0f, 0f, 0f };          // 밝은 곳을 누르는 정도
    private static readonly float[] GrayKeeps = { 0f, 0f, 0f, 0.2f };              // 배경에 남길 색의 비율
    // 용암숲에서 용암 칸은 회색 대신 이 색으로 낮춘다
    private static readonly Color LavaDrainHigh = new Color32(185, 60, 24, 255);
    private const int LavaForest = 3;

    private struct Particle
    {
        public float x, y, vx, vy, t, life, size, drag, up, sw, ph, floor;
        public float x0, y0;                        // 빨려 들기 시작한 자리
        public byte kind;
        public byte tone;
        public sbyte target;                        // 빨려 들 도끼 번호(-1 없음)
        public bool bFloor;
    }

    private struct Flash { public float t, dur, x, y, radius; public int seed; }
    private struct ImpactFlash { public float t, x, y, power; public int seed; }
    private struct Burn { public TreeObj tree; public int reuse; public float t, dur, power; public int seed; }
    private struct Gush { public float t, dur, x, y, h, w; public int seed; }
    private struct Scar { public TreeObj tree; public int reuse; public float t, dur, ax, ay, length, radius, bend; }
    // 씨앗+의 큰 날에 벤 자리에 그어지는 자국. (x, y)는 나무 밑동에서 벤 높이까지의 자리(픽셀), (dx, dy)는 벤 방향(y 위)
    private struct Slit { public TreeObj tree; public int reuse; public float t, x, y, dx, dy, power, bow; }
    private struct Ghost { public float x, y, bx, by, t, ux, uy, life, width, sx, sy, k; public int n; public bool bUltimate, bTail; }
    private struct Slash
    {
        public float t, life;
        public float x, y;        // 벤 자리(픽셀)
        public float angle;       // 벤 방향(라디안, y 위)
        public float side;        // 도는 쪽(1, -1)
        public float shear;       // 눕힌 면을 기울이는 쪽(-1, 0, 1)
        public float height;      // 땅에서 벤 자리까지의 높이(픽셀)
        public byte shape, size;
        public bool bBloom;       // 베고 불이 번지는 베기
        public sbyte mirror;      // 왼쪽을 보는 베기는 좌우로 뒤집는다(1, -1)
        public short grains;      // 번지는 불씨의 자리(-1 없음)
    }
    private struct Run { public int x0, x1, y; }
    // 날이 닿은 뒤 크게 베이기를 기다리는 나무
    private struct Thump
    {
        public TreeObj tree;
        public int reuse;
        public float t, x, y;
        public float side;     // 날이 도는 쪽(1, -1)
        public float dx, dy;   // 베는 방향
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ShapeVertex
    {
        public Vector3 position;
        public Vector4 d0, d1, d2, d3;
    }

    private sealed class ShapeBatch
    {
        public ShapeVertex[] vertices;
        public Mesh mesh;
        public MeshRenderer renderer;
        public int count;
    }

    private sealed class AxeSlot
    {
        public PixelQuadBuffer buffer;
        public PixelPainter painter;
        public Mesh mesh;
        public MeshRenderer renderer;
        public ulong hash;
        public int vertexCount = -1;
        public readonly Ghost[] ghosts = new Ghost[GhostCapacity];
        public int ghostHead;
        public int ghostCount;
        public float lastX, lastY;
        public bool bStarted;
        public int serial;
        public Vector2 blade;
        public ShapeBatch spin;
        public ShapeBatch wake;
        public float heat;          // 벨 차례가 가까운 정도(0~1)
        public float sx, sy;        // 잔상이 따라가는 날 끝의 치우침
    }

    private static readonly VertexAttributeDescriptor[] ShapeLayout =
    {
        new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 4),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float32, 4),
    };

    private const MeshUpdateFlags UploadFlags = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontResetBoneBounds | MeshUpdateFlags.DontRecalculateBounds;

    //외부 의존성
    private readonly NGPlusTreeRide ride;

    //내부 의존성
    private readonly System.Random random = new System.Random();
    private readonly Particle[] particles = new Particle[ParticleCapacity];
    private readonly Flash[] flashes = new Flash[FlashCapacity];
    private readonly ImpactFlash[] impacts = new ImpactFlash[ImpactCapacity];
    private readonly Burn[] burns = new Burn[BurnCapacity];
    private readonly Gush[] gushes = new Gush[GushCapacity];
    private readonly Scar[] scars = new Scar[ScarCapacity];
    private readonly Slit[] slits = new Slit[SlitCapacity];
    private readonly Slash[] slashes = new Slash[SlashCapacity];
    private readonly Thump[] thumps = new Thump[ThumpCapacity];
    private readonly Run[][] runs = new Run[4][];
    private readonly int[] runCounts = new int[4];
    private readonly Color32[] levelColors = new Color32[5];
    private readonly AxeSlot[] slots;
    private readonly ShapeBatch front;
    private readonly ShapeBatch[] rows = new ShapeBatch[RowCapacity];
    private readonly ShapeBatch under;                                   // 불씨 아래에 까는 번지는 날
    private readonly ShapeBatch[] underRows = new ShapeBatch[RowCapacity];
    private readonly int[] rowIds = new int[RowCapacity];
    private readonly PixelQuadBuffer particleBuffer;
    private readonly PixelPainter particlePainter;
    private readonly Mesh particleMesh;
    private readonly MeshRenderer particleRenderer;
    private readonly GameObject root;
    private readonly Material spinMaterial;
    private readonly NGPlusAxeDanceGrayPass grayPass;
    private readonly Volume drainGrade;             // 액티브 동안만 색 보정의 색을 덮는다
    private readonly VolumeProfile drainGradeProfile;
    private readonly Texture2D spinTexture;
    private readonly VFX_NGPlusAxeDanceEmber ember;
    private readonly bool bEnabled;

    //상태 변수
    private float clock;
    private int particleCount;
    private int flashCount;
    private int impactCount;
    private int burnCount;
    private int gushCount;
    private int scarCount;
    private int slitCount;
    private int slashCount;
    private int thumpCount;
    private int circleTurn;   // 한 바퀴 베기의 눕힌 면을 번갈아 고른다
    private bool bIdle;       // 그릴 것이 없어 쉬는 중
    private int rowCount;
    private ulong particleHash;
    private int particleVertexCount = -1;
    private int drainForest;            // 흑백의 값을 고르는 숲(0~3)

    public bool Enabled => bEnabled;

    public VFX_NGPlusAxeDance(NGPlusVfxSet _vfx, Transform _parent, NGPlusTreeRide _ride, int _axeCount)
    {
        ride = _ride;
        if (null == _vfx || null == _vfx.axeDanceFxMaterial || null == _vfx.axeDanceSpinMaterial || null == _vfx.axeDanceLightMaterial || null == _vfx.axeDanceEmberMaterial) return;
        if (null == _vfx.axeDanceFrames || 16 != _vfx.axeDanceFrames.Length || null == _vfx.axeDanceFrames[4]) return;
        bEnabled = true;

        root = new GameObject("AxeDanceFx");
        root.transform.SetParent(_parent, false);
        int layer = SortingLayer.NameToID(SortingLayerName);

        for (int i = 0; i < runs.Length; i++) runs[i] = new Run[RunCapacity];
        // 색은 모양 재질 한 곳에서만 정한다. 정점 색을 그대로 내는 셰이더라 선형 색으로 바꿔 담는다. 알파는 발광 세기(심지만 블룸 문턱을 넘는다)
        levelColors[1] = Linear(_vfx.axeDanceFxMaterial.GetColor(ColorRedId), 0);
        levelColors[2] = Linear(_vfx.axeDanceFxMaterial.GetColor(ColorOrangeId), 0);
        levelColors[3] = Linear(_vfx.axeDanceFxMaterial.GetColor(ColorYellowId), 0);
        levelColors[4] = Linear(_vfx.axeDanceFxMaterial.GetColor(ColorWhiteId), 105);

        particleBuffer = new PixelQuadBuffer(ParticleQuadCapacity, false);
        particlePainter = new PixelPainter();
        particleMesh = NewMesh("AxeDanceParticles");
        PixelQuadBuffer.ReserveMesh(particleMesh, ParticleQuadCapacity);
        particleMesh.bounds = new Bounds(Vector3.zero, new Vector3(2000f, 2000f, 10f));
        particleRenderer = NewRenderer("Particles", particleMesh, _vfx.axeDanceLightMaterial, layer, ParticleSortingOrder);

        front = NewShapeBatch("Shapes", _vfx.axeDanceFxMaterial, layer, ShapeSortingOrder, ShapeQuadCapacity);
        under = NewShapeBatch("Under", _vfx.axeDanceFxMaterial, layer, GrainSortingOrder - 1, SlashCapacity);
        for (int i = 0; i < RowCapacity; i++)
        {
            rows[i] = NewShapeBatch("Row", _vfx.axeDanceFxMaterial, layer, 0, RowQuadCapacity);
            underRows[i] = NewShapeBatch("RowUnder", _vfx.axeDanceFxMaterial, layer, 0, SlashCapacity);
        }
        ember = new VFX_NGPlusAxeDanceEmber(_vfx.axeDanceEmberMaterial, _vfx.axeDanceFxMaterial, root.transform, layer, GrainSortingOrder, ColumnSortingOrder, EmberSortingOrder);

        // 재질이 비어 있으면 흑백만 빠진다
        if (null != _vfx.axeDanceGrayMaterial)
        {
            grayPass = new NGPlusAxeDanceGrayPass(_vfx.axeDanceGrayMaterial);
            drainGrade = NewDrainGrade(out drainGradeProfile);
        }

        spinTexture = BuildSpinTexture(_vfx.axeDanceFrames[4]);
        spinMaterial = new Material(_vfx.axeDanceSpinMaterial);
        spinMaterial.SetTexture("_MainTex", spinTexture);

        slots = new AxeSlot[_axeCount];
        for (int i = 0; i < slots.Length; i++)
        {
            AxeSlot slot = new AxeSlot { buffer = new PixelQuadBuffer(1500, true), painter = new PixelPainter(), mesh = NewMesh("AxeDanceAfterimage") };
            PixelQuadBuffer.ReserveMesh(slot.mesh, 4000);
            slot.renderer = NewRenderer("Afterimage", slot.mesh, _vfx.axeDanceLightMaterial, layer, 0);
            slot.spin = NewShapeBatch("Spin", spinMaterial, layer, 0, 1);
            slot.wake = NewShapeBatch("Wake", _vfx.axeDanceFxMaterial, layer, 0, WakeQuadCapacity);
            slots[i] = slot;
        }
    }

    // 16방향 도끼 그림에서 날 끝이 그림 가운데로부터 떨어진 자리(픽셀, y 위). 0번부터 시계 방향이다.
    private static readonly Vector2[] BladeOffsets =
    {
        new Vector2(0.5f, -3.3f), new Vector2(2.1f, -3.1f), new Vector2(3.3f, -3.1f), new Vector2(5.3f, -4f),
        new Vector2(5f, -5.1f), new Vector2(3.5f, -6f), new Vector2(2.8f, -7.3f), new Vector2(1.5f, -7.2f),
        new Vector2(0.5f, -6.8f), new Vector2(-0.5f, -7.2f), new Vector2(-1.8f, -7.3f), new Vector2(-2.5f, -6f),
        new Vector2(-4f, -5.1f), new Vector2(-4.3f, -4f), new Vector2(-2.3f, -3.1f), new Vector2(-1.1f, -3.1f),
    };

    public static Vector2 BladeOffset(int _frame) => BladeOffsets[_frame & 15];

    // // 날끝이 가는 값

    /// <summary>_frame장째에 날끝이 간 만큼.</summary>
    public static float SlashHead(float _frame) => 0f >= _frame ? HeadTable[0] * Mathf.Max(0f, 1f + _frame) : Sample(HeadTable, _frame);

    private static float Sample(float[] _table, float _frame)
    {
        int i = Mathf.Min(_table.Length - 2, (int)_frame);
        return Mathf.LerpUnclamped(_table[i], _table[i + 1], Mathf.Min(1f, _frame - i));
    }

    // // 베고 불이 번지는 베기의 모양 값(불씨 표를 만들 때도 쓴다)

    public static bool BloomUses(int _shape, int _size) => 0 != (BloomSizeMasks[_shape] & 1 << _size);
    public static float BloomRadiusOf(int _shape, int _size) => BloomRadii[_shape] * SlashSizes[_size] * 1.18f;
    public static float BloomThickOf(int _shape, int _size) => BloomThicks[_shape] * Mathf.Min(BloomThickScaleMax, SlashSizes[_size] * 1.18f);
    public static float BloomSpanOf(int _shape) => BloomSpans[_shape] * BloomSpanScale;
    public static float BloomSweepOf(int _shape) => BloomSweeps[_shape];
    public static float BloomFlatOf(int _shape) => BloomHeavy == _shape ? BloomHeavyFlat : OrbitFlat;
    public static float BloomInsideOf(int _shape) => BloomInsides[_shape];
    public static float BloomScaleOf(int _size) => SlashSizes[_size] * 1.18f;
    public static int BloomSeedOf(int _shape) => 231 + 7 * _shape;

    /// <summary>_frame장째에 날끝이 간 만큼.</summary>
    public static float BloomHead(int _shape, float _frame)
    {
        if (BloomHeavy != _shape) return SlashHead(_frame * BloomPace(_shape) + 0.3f);
        float k = Mathf.Clamp01(_frame / HeavyFrames);
        return 0.07f + 0.93f * Mathf.Pow(k, 1.45f) * (2.45f - 1.45f * k);
    }

    /// <summary>벤 방향(라디안)을 그리는 32갈래로 끊은 값.</summary>
    public static float BloomWay(float _angle) => (Mathf.RoundToInt(_angle / Tau * 32f) % 32 + 32) % 32 / 32f * Tau;

    /// <summary>
    /// PutBloom(_x, _y, _angle, _side)로 낸 눕혀 도는 날(BloomCircle)이 _age초에 가리키는 머리 자리(픽셀, y 위). 날을 따라 도는 도끼가 쓴다.
    /// 왼쪽을 보는 갈래를 뒤집어 그리는 것과 뒤집지 않고 계산하는 것은 같은 자리다.
    /// </summary>
    public static Vector2 BloomHeadAt(int _size, float _x, float _y, float _angle, float _side, float _age, float _life)
    {
        float way = BloomWay(_angle);
        float cos = Mathf.Cos(way);
        float sin = Mathf.Sin(way);
        float frame = Mathf.Min(BloomLastFrame, Mathf.Max(0f, _age) / _life * 10f);
        float turn = BloomSweeps[BloomCircle] * (BloomHead(BloomCircle, frame) - 0.5f);
        float radius = BloomRadiusOf(BloomCircle, _size) * HeadRide;
        float along = radius * Mathf.Cos(turn);
        float across = radius * Mathf.Sin(turn) * _side;
        return new Vector2(Mathf.Floor(_x) + along * cos - across * sin, -Mathf.Floor(-_y) + (along * sin + across * cos) * OrbitFlat);
    }

    /// <summary>날끝이 _head만큼 가는 장.</summary>
    public static float BloomArrive(int _shape, float _head)
    {
        if (BloomHeavy == _shape)
        {
            for (int i = 0; i < 40; i++)
            {
                if (BloomHead(_shape, i * HeavyFrames / 40f) >= _head) return i * HeavyFrames / 40f;
            }
            return HeavyFrames;
        }

        float frame = 9f;
        float target = Mathf.Clamp(_head, 0.02f, 1f);
        for (int i = 0; i < 60; i++)
        {
            if (SlashHead(i * 0.15f) < target) continue;
            frame = i * 0.15f;
            break;
        }
        return (frame - 0.3f) / BloomPace(_shape);
    }

    private static float BloomPace(int _shape) => BloomCircle == _shape ? 1.5f : 1.7f;

    /// <summary>나아가는 방향(_deg)으로 세운 회전면의 두 축(화면, y 위).</summary>
    private static void SpinPlane(float _deg, out Vector2 _e1, out Vector2 _e2)
    {
        float dx = Mathf.Cos(_deg * Mathf.Deg2Rad);
        float dy = Mathf.Sin(_deg * Mathf.Deg2Rad);
        _e1 = new Vector2(dx * 0.97f, dy * 0.5f);
        _e2 = new Vector2(0f <= dy ? 0.38f : -0.38f, 0.88f);
    }

    /// <summary>_deg 방향 회전면에서 _spin만큼 돈 도끼의 자루→머리 축과 등→날 축. 어느 각도에서도 얇아지지 않게 벌려 준다.</summary>
    public static void SpinPose(float _deg, float _spin, out Vector2 _handle, out Vector2 _edge, bool _bMirror = false)
    {
        SpinPlane(_deg, out Vector2 e1, out Vector2 e2);
        float c = Mathf.Cos(_spin * Mathf.Deg2Rad);
        float n = Mathf.Sin(_spin * Mathf.Deg2Rad);
        _handle = c * e1 + n * e2;
        _edge = true == _bMirror ? c * e2 - n * e1 : n * e1 - c * e2;
        float det = -(_handle.x * _edge.y - _handle.y * _edge.x);
        if (0.3f <= Mathf.Abs(det)) return;

        float g = (0f > det ? -1f : 1f) * (0.3f - Mathf.Abs(det));
        float length = _handle.sqrMagnitude + 0.01f;
        _edge = new Vector2(_edge.x + _handle.y * g / length, _edge.y - _handle.x * g / length);
    }

    public void Dispose()
    {
        if (false == bEnabled) return;
        Object.Destroy(particleMesh);
        Object.Destroy(front.mesh);
        Object.Destroy(under.mesh);
        for (int i = 0; i < RowCapacity; i++)
        {
            Object.Destroy(rows[i].mesh);
            Object.Destroy(underRows[i].mesh);
        }
        for (int i = 0; i < slots.Length; i++)
        {
            Object.Destroy(slots[i].mesh);
            Object.Destroy(slots[i].spin.mesh);
            Object.Destroy(slots[i].wake.mesh);
        }
        ember.Dispose();
        Object.Destroy(spinMaterial);
        grayPass?.Release();
        DestroyDrainGrade();
        Object.Destroy(spinTexture);
        if (null != root) Object.Destroy(root);
    }

    /// <summary>그리던 것을 모두 지운다.</summary>
    public void Clear()
    {
        particleCount = flashCount = impactCount = burnCount = gushCount = scarCount = slitCount = slashCount = thumpCount = 0;
        if (false == bEnabled) return;

        bIdle = false;
        SetDrain(0f, null);
        ember.Clear();
        particleRenderer.enabled = false;
        front.renderer.enabled = false;
        under.renderer.enabled = false;
        for (int i = 0; i < RowCapacity; i++) rows[i].renderer.enabled = underRows[i].renderer.enabled = false;
        for (int i = 0; i < slots.Length; i++)
        {
            AxeSlot slot = slots[i];
            slot.ghostHead = slot.ghostCount = 0;
            slot.bStarted = false;
            slot.heat = 0f;
            slot.renderer.enabled = false;
            slot.spin.renderer.enabled = false;
            slot.wake.renderer.enabled = false;
        }
    }

    /// <summary>흑백의 값을 지금 숲에 맞춘다. 숲마다 나무가 세 가지씩이므로 그중 하나(_type)로 가린다.</summary>
    public void SetDrainForest(TreeType _type)
    {
        drainForest = Mathf.Clamp(((int)_type - (int)TreeType.OakTree) / 3, 0, GrayLevels.Length - 1);
    }

    /// <summary>화면의 색을 _amount(0~1)만큼 뺀다. 0이거나 _camera가 없으면 끈다.</summary>
    public void SetDrain(float _amount, Camera _camera)
    {
        if (null == grayPass) return;

        bool bOn = 0f < _amount && null != _camera;
        float amount = true == bOn ? Mathf.Clamp01(_amount) : 0f;
        Color lava = LavaDrainHigh.linear;
        lava.a = LavaForest == drainForest ? 1f : 0f;
        grayPass.Set(new Vector4(amount, GrayLevels[drainForest], GrayKeeps[drainForest], GrayShoulders[drainForest]), lava, _camera);
        drainGrade.weight = amount;
        drainGrade.enabled = bOn;
    }

    /// <summary>발동하는 순간 도끼 날(_x, _y)에서 튀는 불티.</summary>
    public void Ignite(float _x, float _y, float _radius)
    {
        if (false == bEnabled) return;
        AddFlash(_x, _y, _radius, 0.09f);
        Blaze(_x, _y, 4, 190f, 4.2f, 60f);
        for (int i = 0; i < 12; i++)
        {
            float a = Range(0f, Tau);
            float speed = Range(70f, 260f);
            Spray(_x, _y, Mathf.Cos(a) * speed, Mathf.Sin(a) * speed * 0.7f + 40f, Range(1.6f, 3f), _y - 60f, Mathf.Min(2, (int)Range(0f, 3f)),
                0 != i % 3 ? KindDiamond : KindStreak, Range(0.25f, 0.55f), 3f);
        }
    }

    /// <summary>_dt만큼 입자와 이펙트를 진행하고 메쉬를 다시 만든다.</summary>
    public void Tick(float _dt)
    {
        if (false == bEnabled) return;
        clock += _dt;
        if (ClockWrap <= clock) WrapClock();
        Advance(_dt);
        // 그릴 것이 모두 사라지면 마지막으로 한 번 그려(렌더러를 끄고) 쉰다
        bool bWasIdle = bIdle;
        bIdle = false == HasContent();
        if (true == bWasIdle && true == bIdle) return;
        ember.BeginFrame();
        DrawParticles();
        DrawAfterimages();
        rowCount = 0;
        DrawShapes();
        UploadRows();
        ember.Upload(clock);
    }

    private bool HasContent()
    {
        if (0 < particleCount + flashCount + impactCount + burnCount + gushCount + scarCount + slitCount + slashCount + thumpCount || true == ember.HasLive(clock)) return true;
        for (int i = 0; i < slots.Length; i++)
        {
            if (0 < slots[i].ghostCount) return true;
        }
        return false;
    }

    // 오래 켜 두어도 시간 값의 정밀도가 떨어지지 않게 시계와 적어 둔 때를 함께 되돌린다
    private void WrapClock()
    {
        clock -= ClockWrap;
        for (int i = 0; i < slots.Length; i++)
        {
            Ghost[] ghosts = slots[i].ghosts;
            for (int j = 0; j < ghosts.Length; j++) ghosts[j].t -= ClockWrap;
        }
        ember.Shift(ClockWrap);
    }

    // // 도끼

    /// <summary>
    /// 도끼 한 자루의 이번 프레임 자리(그림 가운데, 픽셀)와 날 끝(픽셀). _bTrail이면 지나온 1픽셀마다 빛 조각을 남긴다.
    /// _life가 0이면 기본 수명이다. _heat는 벨 차례가 가까운 정도(0~1), _bSettle은 베는 중(잔상이 날 끝이 아니라 도끼 가운데를 따라간다),
    /// _bUltimate는 액티브 중(잔상을 점 빛으로 그린다).
    /// </summary>
    public void SetAxe(int _index, Vector2 _head, Vector2 _blade, bool _bTrail, float _life, float _width, int _sortingOrder, float _dt, float _heat, bool _bSettle, bool _bUltimate)
    {
        if (false == bEnabled || _index >= slots.Length) return;
        AxeSlot slot = slots[_index];
        slot.blade = _blade;
        slot.renderer.sortingOrder = _sortingOrder - 1;
        slot.wake.renderer.sortingOrder = _sortingOrder - 1;
        slot.heat += Mathf.Clamp(_heat - slot.heat, -2.6f * _dt, 5f * _dt);
        if (false == slot.bStarted)
        {
            slot.sx = _blade.x - _head.x;
            slot.sy = _blade.y - _head.y;
        }
        float follow = 1f - Mathf.Exp(-_dt * (true == _bSettle ? 12f : 3.5f));
        slot.sx += ((true == _bSettle ? 0f : _blade.x - _head.x) - slot.sx) * follow;
        slot.sy += ((true == _bSettle ? 0f : _blade.y - _head.y) - slot.sy) * follow;

        if (false == slot.bStarted || false == _bTrail)
        {
            slot.bStarted = true;
            slot.lastX = _head.x;
            slot.lastY = _head.y;
        }
        else
        {
            float dx = _head.x - slot.lastX;
            float dy = _head.y - slot.lastY;
            float length = Mathf.Sqrt(dx * dx + dy * dy);
            if (1f <= length)
            {
                int n = Mathf.FloorToInt(length);
                // 순간이동처럼 크게 옮겨졌으면 잇지 않는다
                if (96 > n)
                {
                    for (int i = 1; i <= n; i++)
                    {
                        float f = i / length;
                        slot.serial++;
                        int at = (slot.ghostHead + slot.ghostCount) % GhostCapacity;
                        if (GhostCapacity == slot.ghostCount) slot.ghostHead = (slot.ghostHead + 1) % GhostCapacity;
                        else slot.ghostCount++;
                        slot.ghosts[at] = new Ghost
                        {
                            x = slot.lastX + dx * f, y = slot.lastY + dy * f, bx = _blade.x - _head.x, by = _blade.y - _head.y,
                            t = clock - _dt * (1f - f), n = slot.serial, ux = dx / length, uy = dy / length, life = _life, width = _width,
                            sx = slot.sx, sy = slot.sy, k = true == _bUltimate ? 1f : slot.heat, bUltimate = _bUltimate,
                        };
                        ShedWake(_index, in slot.ghosts[at]);
                    }
                    slot.lastX += dx * n / length;
                    slot.lastY += dy * n / length;
                }
                else
                {
                    slot.lastX = _head.x;
                    slot.lastY = _head.y;
                }
            }
        }

        // 날에서 이따금 흩어지는 불씨
        if (0f < _dt && Value() < _dt * 14f)
        {
            Spark(_blade.x + Range(-3f, 3f), _blade.y, Range(-10f, 10f), Range(-4f, 6f), Range(0.35f, 0.7f), Value() < 0.5f ? KindDot : KindCross, Range(0.8f, 1.6f), 1, 0f, 26f);
        }
    }

    /// <summary>
    /// 끊기지 않는 꼬리를 _from에서 _to까지 잇는다(픽셀). 두 시간은 이번 Tick 앞에서부터 잰 그 자리를 지난 때다.
    /// 앞서 넣은 자리에서 이어지며, BreakTail을 부른 뒤에는 새로 시작한다.
    /// </summary>
    public void AddTail(int _index, Vector2 _from, Vector2 _to, float _fromTime, float _toTime)
    {
        if (false == bEnabled || _index >= slots.Length) return;
        AxeSlot slot = slots[_index];
        float dx = _to.x - _from.x;
        float dy = _to.y - _from.y;
        float length = Mathf.Sqrt(dx * dx + dy * dy);
        if (0.01f > length) return;
        int n = Mathf.Min(96, Mathf.CeilToInt(length));
        for (int i = 1; i <= n; i++)
        {
            float f = (float)i / n;
            slot.serial++;
            int at = (slot.ghostHead + slot.ghostCount) % GhostCapacity;
            if (GhostCapacity == slot.ghostCount) slot.ghostHead = (slot.ghostHead + 1) % GhostCapacity;
            else slot.ghostCount++;
            slot.ghosts[at] = new Ghost
            {
                x = _from.x + dx * f, y = _from.y + dy * f, t = clock + Mathf.Lerp(_fromTime, _toTime, f), n = slot.serial,
                ux = dx / length, uy = dy / length, bTail = true,
            };
        }
    }

    public void BreakTail(int _index)
    {
        if (false == bEnabled || _index >= slots.Length) return;
        slots[_index].serial += 2;
    }

    /// <summary>도는 도끼. _handle은 자루에서 머리, _edge는 등에서 날 쪽 축(화면, y 위)이다.</summary>
    public void SetSpin(int _index, Vector2 _center, Vector2 _handle, Vector2 _edge, int _sortingOrder)
    {
        if (false == bEnabled || _index >= slots.Length) return;
        ShapeBatch batch = slots[_index].spin;
        float cx = Mathf.Round(_center.x);
        float cy = Mathf.Round(_center.y);
        // 셰이더는 시안과 같이 y 아래 좌표로 그림을 읽는다
        Vector4 axes = new Vector4(_handle.x, -_handle.y, _edge.x, -_edge.y);
        Vector4 center = new Vector4(cx, cy, 0f, 0f);
        batch.count = 0;
        AddVertex(batch, cx - 32f, cy - 32f, axes, center, default, default);
        AddVertex(batch, cx - 32f, cy + 32f, axes, center, default, default);
        AddVertex(batch, cx + 32f, cy + 32f, axes, center, default, default);
        AddVertex(batch, cx + 32f, cy - 32f, axes, center, default, default);
        Upload(batch);
        batch.renderer.sortingOrder = _sortingOrder;
    }

    public void HideSpin(int _index)
    {
        if (false == bEnabled || _index >= slots.Length) return;
        slots[_index].spin.renderer.enabled = false;
    }

    /// <summary>도끼를 모두 거둘 때 잔상 시작 자리를 잊고 도는 도끼를 끈다(남은 조각은 제 수명대로 사라진다).</summary>
    public void ReleaseAxes()
    {
        if (false == bEnabled) return;
        for (int i = 0; i < slots.Length; i++)
        {
            slots[i].bStarted = false;
            slots[i].spin.renderer.enabled = false;
        }
    }

    // 잔상이 흘리는 불씨. 평소에는 드문 것 한 겹에, 벨 차례가 가까울수록 굵은 한 겹을 더한다. 액티브 중에는 조금만 낸다
    private void ShedWake(int _axe, in Ghost _ghost)
    {
        int id = _axe * 17 + 5;
        for (int j = 0; j < 2; j++)
        {
            float pick = Hash(_ghost.n * 2 + j, id);
            if (true == _ghost.bUltimate)
            {
                if (0.1f > pick) WakeEmber(in _ghost, id, j, 0.55f, 1f);
                continue;
            }
            if (0.05f > pick) WakeEmber(in _ghost, id, j, 0.7f, 1f);
            if (0.5f * _ghost.k * _ghost.k > pick) WakeEmber(in _ghost, id, j, 1.05f, 1.15f);
        }
    }

    private void WakeEmber(in Ghost _ghost, int _id, int _j, float _life, float _wide)
    {
        float a = Hash(_ghost.n * 2 + _j, _id + 1);
        float b = Hash(_ghost.n * 2 + _j, _id + 2);
        float c = Hash(_ghost.n * 2 + _j, _id + 3);
        ember.Wake(_ghost.x + _ghost.sx, _ghost.y + _ghost.sy, _ghost.ux, _ghost.uy, _ghost.t, _life * (0.35f + 0.9f * a * a + 0.2f * b), a, b, c, _wide);
    }

    // // 입자

    public void Spark(float _x, float _y, float _vx, float _vy, float _life, int _kind, float _size, int _tone, float _sway = 0f, float _up = 34f, float _drag = 3.2f)
    {
        if (false == bEnabled) return;
        // 십자와 마름모 불티는 솟으며 식는 재가 된다(GPU가 움직이고 아래 값은 쓰지 않는다)
        if (true == IsCinder(_kind))
        {
            ember.Cinder(_x, _y, _vx, _vy, _life * 1.25f, clock);
            return;
        }
        if (ParticleCapacity <= particleCount) return;
        particles[particleCount++] = new Particle
        {
            x = _x, y = _y, vx = _vx, vy = _vy, life = _life, kind = (byte)_kind, size = _size, tone = (byte)_tone,
            sw = _sway, up = _up, drag = _drag, ph = Range(0f, 6.28f), target = -1,
        };
    }

    /// <summary>튀어 올랐다 떨어지는 불티. _floor 아래로 내려가면 사라진다.</summary>
    public void Spray(float _x, float _y, float _vx, float _vy, float _size, float _floor, int _tone, int _kind = KindStreak, float _life = 0f, float _drag = 1.1f, float _up = -430f, float _sway = 0f)
    {
        if (false == bEnabled || ParticleCapacity <= particleCount) return;
        Spark(_x, _y, _vx, _vy, 0f < _life ? _life : Range(0.35f, 0.75f), _kind, _size * SprayScale, _tone, _sway, _up, _drag);
        if (true == IsCinder(_kind)) return;
        particles[particleCount - 1].floor = _floor;
        particles[particleCount - 1].bFloor = true;
    }

    private static bool IsCinder(int _kind) => KindCross == _kind || KindDiamond == _kind;

    /// <summary>도끼 날로 빨려 드는 점.</summary>
    public void Converge(float _x, float _y, int _axe, float _life, int _kind, float _size, int _tone)
    {
        if (false == bEnabled || ParticleCapacity <= particleCount) return;
        Spark(_x, _y, 0f, 0f, _life, _kind, _size, _tone);
        if (true == IsCinder(_kind)) return;
        particles[particleCount - 1].target = (sbyte)_axe;
        particles[particleCount - 1].x0 = _x;
        particles[particleCount - 1].y0 = _y;
    }

    private void Puff(float _x, float _y, float _vx, float _vy, float _size, float _life, float _delay = 0f)
    {
        if (ParticleCapacity <= particleCount) return;
        Spark(_x, _y, _vx, _vy, _life, KindPuff, _size, 0, 0f, 46f, 6f);
        particles[particleCount - 1].t = -_delay;
    }

    /// <summary>불덩이가 뭉게뭉게 튀어나와 작아진다.</summary>
    public void Blaze(float _x, float _y, int _count, float _speed, float _size, float _up)
    {
        if (false == bEnabled) return;
        for (int i = 0; i < _count; i++)
        {
            float a = Range(0f, Tau);
            float v = _speed * Range(0.25f, 1f);
            Puff(_x + Range(-6f, 6f), _y + Range(-6f, 6f), Mathf.Cos(a) * v, Mathf.Sin(a) * v * 0.7f + Range(0f, _up), _size * Range(0.6f, 1.1f), Range(0.22f, 0.42f));
        }
    }

    /// <summary>용암 방울.</summary>
    public void Drops(float _x, float _y, int _count, float _speed, float _up, float _floor)
    {
        if (false == bEnabled) return;
        for (int i = 0; i < _count; i++)
        {
            float z = Range(-1f, 1f);
            float w = Value();
            Spray(_x + z * 6f, _y, z * _speed * Range(0.4f, 1f), _up * Range(0.35f, 1f), Range(1.1f, 2.7f), _floor + Range(-12f, 5f), Index(3),
                w < 0.55f ? KindStreak : w < 0.8f ? KindDiamond : KindDot, Range(0.4f, 0.85f), 1.1f, -640f);
        }
    }

    /// <summary>큼직한 불똥이 베인 쪽으로 튀어 올랐다 떨어진다.</summary>
    public void Chips(float _x, float _y, float _deg, int _count, float _speed, float _size, float _floor)
    {
        if (false == bEnabled) return;
        float a = Mathf.Atan2(Mathf.Sin(_deg * Mathf.Deg2Rad) * 0.5f, Mathf.Cos(_deg * Mathf.Deg2Rad));
        for (int i = 0; i < _count; i++)
        {
            float b = 0 != i % 4 ? a + (Value() + Value() - 1f) * 1.1f : Range(0f, Tau);
            float q = _speed * Range(0.35f, 1f);
            Spray(_x + Range(-5f, 5f), _y + Range(-7f, 7f), Mathf.Cos(b) * q, Mathf.Sin(b) * q * 0.7f + Range(50f, 170f), _size * Range(0.6f, 1.15f),
                _floor + Range(-12f, 4f), 0 != i % 3 ? 0 : 1, 0 != i % 3 ? KindDiamond : KindCross, Range(0.4f, 0.8f), 1.6f, -520f);
        }
    }

    public void Glitter(float _x, float _y, int _count, float _rx, float _ry)
    {
        if (false == bEnabled) return;
        for (int i = 0; i < _count; i++)
        {
            Spark(_x + Range(-_rx, _rx), _y + Range(-_ry, _ry), Range(-40f, 40f), Range(-20f, 50f), Range(0.45f, 1.1f),
                Value() < 0.5f ? KindDiamond : Value() < 0.6f ? KindCross : KindDot, Range(1.1f, 2.5f), Value() < 0.5f ? 0 : 1, Range(8f, 26f), 40f);
        }
    }

    // // 이펙트

    public void AddFlash(float _x, float _y, float _radius, float _duration)
    {
        if (false == bEnabled || FlashCapacity <= flashCount) return;
        flashes[flashCount++] = new Flash { x = _x, y = _y, radius = _radius, dur = _duration, seed = Index(10000) };
    }

    /// <summary>맞은 나무의 줄기에서 작은 불씨가 피어오른다. 나무와 함께 들리고 흔들린다.</summary>
    public void AddBurn(TreeObj _tree, float _duration, float _power, float _delay = 0f)
    {
        if (false == bEnabled || null == _tree || BurnCapacity <= burnCount) return;
        burns[burnCount++] = new Burn { tree = _tree, reuse = _tree.ReuseCount, t = -_delay, dur = _duration, power = _power, seed = Index(10000) };
    }

    /// <summary>뿌리에서 솟는 불길.</summary>
    public void AddGush(float _x, float _y, float _height, float _width, float _duration)
    {
        if (false == bEnabled || GushCapacity <= gushCount) return;
        gushes[gushCount++] = new Gush { x = _x, y = _y, h = _height, w = _width, dur = _duration, seed = Index(10000) };
    }

    private void AddScar(TreeObj _tree, float _ax, float _ay, float _length, float _radius, float _duration)
    {
        if (ScarCapacity <= scarCount) return;
        scars[scarCount++] = new Scar { tree = _tree, reuse = _tree.ReuseCount, dur = _duration, ax = _ax, ay = _ay, length = _length, radius = _radius, bend = Range(-3f, 3f) };
    }

    /// <summary>날이 나무에 닿는 순간: 짧은 섬광, 불덩이, 불티, 나무에 남는 달궈진 자국.</summary>
    public void Impact(TreeObj _tree, float _deg, float _power)
    {
        if (false == bEnabled || null == _tree) return;
        Vector2 ground = (Vector2)_tree.transform.position * Ppu;
        float x = ground.x;
        float y = ground.y + 16f;
        float dx = Mathf.Cos(_deg * Mathf.Deg2Rad);
        float dy = Mathf.Sin(_deg * Mathf.Deg2Rad);
        float a = Mathf.Atan2(dy * 0.5f, dx);
        if (ImpactCapacity > impactCount) impacts[impactCount++] = new ImpactFlash { x = x, y = y, power = _power, seed = Index(100000) };

        int n = Mathf.RoundToInt(13f * _power);
        for (int i = 0; i < n; i++)
        {
            float b = a + (Value() + Value() - 1f) * 1.25f;
            float v = Range(30f, 210f);
            Puff(x + Range(-5f, 5f), y + Range(-7f, 7f), Mathf.Cos(b) * v, Mathf.Sin(b) * v * 0.8f + 14f, Range(3f, 8f) * _power, Range(0.16f, 0.4f), Range(0f, 0.05f));
        }
        n = Mathf.RoundToInt(24f * _power);
        for (int i = 0; i < n; i++)
        {
            float b = Value() < 0.22f ? Range(0f, Tau) : a + (Value() + Value() - 1f) * 1.15f;
            float v = Range(90f, 330f);
            Spray(x + Range(-4f, 4f), y + Range(-6f, 6f), Mathf.Cos(b) * v, Mathf.Sin(b) * v * 0.75f + Range(20f, 120f), Range(1.1f, 2.3f), ground.y + Range(-14f, 8f), Index(3));
        }
        n = Mathf.RoundToInt(16f * _power);
        for (int i = 0; i < n; i++)
        {
            float b = a + (Value() + Value() - 1f) * 2f;
            float v = Range(20f, 170f);
            Spark(x + Range(-8f, 8f), y + Range(-8f, 10f), Mathf.Cos(b) * v, Mathf.Sin(b) * v * 0.7f + 20f, Range(0.4f, 1f),
                Value() < 0.42f ? KindDot : Value() < 0.6f ? KindDiamond : KindCross, Range(1f, 2.4f), Index(3), Range(6f, 20f), 30f);
        }
        AddScar(_tree, dx * 0.5f + 0.2f, 0.85f, 13f * _power, 2.5f, 0.6f);
    }

    // // 기본 공격

    /// <summary>
    /// 도끼가 닿은 나무를 날 한 장이 한 바퀴 돌며 벤다. 크게 베이는 순간은 CutDelay초 뒤다. _bMirror면 반대로 돈다.
    /// </summary>
    public void SpinCut(TreeObj _tree, float _deg, bool _bMirror)
    {
        if (false == bEnabled || null == _tree) return;
        Vector2 ground = (Vector2)_tree.transform.position * Ppu;
        float dx = Mathf.Cos(_deg * Mathf.Deg2Rad);
        float dy = Mathf.Sin(_deg * Mathf.Deg2Rad);
        Impact(_tree, _deg, 0.5f);
        AddFlash(ground.x, ground.y + 21f, 5f, 0.05f);
        Chips(ground.x, ground.y + 21f, _deg, 6, 300f, 3f, ground.y);
        ride.Jolt(_tree, new Vector2(dx * 5.5f, dy * 2.6f));
        FlashTree(_tree, _tree.ReuseCount, 0.045f);

        float side = (0f <= dx ? -1f : 1f) * (true == _bMirror ? -1f : 1f);
        float height = 21f + ride.HeightOf(_tree);
        int shear = CircleShears[circleTurn];
        circleTurn = (circleTurn + 1) % CircleShears.Length;
        PutBloom(BloomCircle, 1, ground.x, ground.y + height, Mathf.Atan2(dy * 0.78f, dx), side, height, BloomLife, shear);
        AddBurn(_tree, 0.45f, 0.7f, BurnDelay);

        if (ThumpCapacity <= thumpCount) return;
        thumps[thumpCount++] = new Thump { tree = _tree, reuse = _tree.ReuseCount, x = ground.x, y = ground.y + height, side = side, dx = dx, dy = dy };
    }

    /// <summary>도끼가 뚫고 지나가며 스친 나무: 짧은 베기 하나와 불티.</summary>
    public void Graze(TreeObj _tree, float _deg, bool _bMirror)
    {
        if (false == bEnabled || null == _tree) return;
        Vector2 ground = (Vector2)_tree.transform.position * Ppu;
        float dx = Mathf.Cos(_deg * Mathf.Deg2Rad);
        float dy = Mathf.Sin(_deg * Mathf.Deg2Rad);
        Impact(_tree, _deg, 0.35f);
        AddFlash(ground.x, ground.y + 21f, 3.5f, 0.05f);
        float side = (0f <= dx ? -1f : 1f) * (true == _bMirror ? -1f : 1f);
        float height = 21f + ride.HeightOf(_tree);
        PutBloom(BloomGraze, 0, ground.x, ground.y + height, Mathf.Atan2(dy * 0.78f, dx) - side * 0.9f, side, height, BloomGrazeLife);
        Chips(ground.x, ground.y + 21f, _deg, 6, 260f, 2.6f, ground.y);
        ride.Jolt(_tree, new Vector2(dx * 3.5f, dy * 1.6f));
    }

    // 번쩍임은 본편 피격(0.15초)보다 짧아야 베는 순간이 하얗게 덮이지 않는다
    private static void FlashTree(TreeObj _tree, int _reuse, float _seconds)
    {
        if (true == IsPresent(_tree, _reuse) && null != _tree.treeVisualComponent) _tree.treeVisualComponent.PlayTintFlash(Color.white, _seconds);
    }

    // 나무가 크게 베이는 순간: 번쩍임, 날이 도는 쪽으로 밀림, 튐, 벤 방향의 불똥
    private void CutTree(in Thump _cut)
    {
        if (true == IsPresent(_cut.tree, _cut.reuse))
        {
            FlashTree(_cut.tree, _cut.reuse, 0.045f);
            ride.Jolt(_cut.tree, new Vector2(-_cut.side * 6f * CutPower, 0f));
            ride.SetPush(_cut.tree, -_cut.side * 230f * CutPower);
            // 연달아 베여도 정해진 높이까지만 튄다. 이미 그보다 높이 떠 있으면(액티브) 건드리지 않는다
            float room = OrbitHopHeight - ride.HeightOf(_cut.tree);
            if (0f < room) ride.SetSpeed(_cut.tree, Mathf.Min(130f * CutPower, Mathf.Sqrt(2f * OrbitGravity * room)));
        }

        AddFlash(_cut.x, _cut.y, 6f, 0.045f);
        float a = Mathf.Atan2(_cut.dy * 0.5f, _cut.dx);
        for (int i = 0; i < 12; i++)
        {
            float v = Range(150f, 380f);
            float b = a + Range(-0.5f, 0.5f);
            Spray(_cut.x + Range(-6f, 6f), _cut.y + Range(-6f, 6f), Mathf.Cos(b) * v, Mathf.Sin(b) * v, Range(1.6f, 3.2f), NoFloor, Index(3),
                Value() < 0.65f ? KindDiamond : KindStreak, Range(0.22f, 0.5f), 3.2f);
        }
    }

    // // 벤 자리의 틈과 자국

    /// <summary>벤 길대로 벌어지는 틈. (_x, _y)는 벤 자리(픽셀), _angle은 벤 방향(라디안, y 위), _side는 도는 쪽(1, -1).</summary>
    public void PutGap(int _size, float _x, float _y, float _angle, float _side, float _delay)
    {
        if (false == bEnabled || SlashCapacity <= slashCount) return;
        slashes[slashCount++] = new Slash { t = -_delay, life = 0.2f, x = _x, y = _y, angle = _angle, side = _side, shape = SlashGapShape, size = (byte)_size };
    }

    /// <summary>큰 날이 나무를 벤 자리: 벤 방향(_way, y 위)으로 자국이 그어지고 그 길을 따라 재가 날린다.</summary>
    public void AddSlit(TreeObj _tree, Vector2 _way, float _power)
    {
        if (false == bEnabled || null == _tree || SlitCapacity <= slitCount) return;
        Vector2 position = _tree.transform.position;
        Vector2 at = new Vector2(position.x * Ppu, position.y * Ppu + 21f);
        slits[slitCount++] = new Slit
        {
            tree = _tree, reuse = _tree.ReuseCount, x = at.x, y = at.y, dx = _way.x, dy = _way.y, power = _power,
            bow = 0 != ((int)(position.x * 7f) & 1) ? 1f : -1f,
        };

        float height = ride.HeightOf(_tree);
        int count = Mathf.RoundToInt(16f * _power);
        for (int i = 0; i < count; i++)
        {
            float k = Range(-1f, 1f) * 23f * _power;
            float v = Range(70f, 330f);
            ember.Cinder(at.x + _way.x * k, at.y + height + _way.y * k, _way.x * v + Range(-40f, 40f), _way.y * v + Range(10f, 80f), Range(0.25f, 0.6f), clock);
        }
    }

    // // 베고 불이 번지는 베기. _height는 땅에서 벤 자리까지의 높이(나무에 가려지는 데 쓴다), _shear는 눕힌 면을 기울이는 쪽(-1, 0, 1), _side는 날이 도는 쪽(1, -1)이다

    public void PutBloom(int _shape, int _size, float _x, float _y, float _angle, float _side, float _height, float _life, float _shear = 0f, float _age = 0f)
    {
        if (false == bEnabled || SlashCapacity <= slashCount) return;

        // 방향은 32갈래로 끊는다. 왼쪽을 보는 갈래는 오른쪽 모양을 뒤집은 것과 같다
        int way = (Mathf.RoundToInt(_angle / Tau * 32f) % 32 + 32) % 32;
        int mirror = 8 < way && 24 > way ? -1 : 1;
        if (0 > mirror) way = (48 - way) % 32;
        Slash c = new Slash
        {
            t = _age, life = _life, x = _x, y = _y, angle = way / 32f * Tau, side = _side * mirror, height = _height, shear = _shear * mirror,
            shape = (byte)_shape, size = (byte)_size, bBloom = true, mirror = (sbyte)mirror,
        };
        BloomBasis(in c, out Vector2 anchor, out Vector2 center, out Vector2 e1, out Vector2 e2, out _);
        c.grains = (short)ember.BirthBloom(_shape, _size, center, new Vector4(e1.x, e1.y, e2.x, e2.y), anchor, c.shear * mirror, mirror, RowOrder(RowOf(anchor, _height)), _height);
        slashes[slashCount++] = c;
    }

    private static float BloomFrame(in Slash _c) => Mathf.Min(BloomLastFrame, _c.t / _c.life * 10f);

    // _anchor는 벤 자리(화면 칸, y 아래). _center(벤 자리 기준)와 두 축은 오른쪽을 보는 모양의 값이라, 화면에는 x에 _c.mirror를 곱해 쓴다
    private void BloomBasis(in Slash _c, out Vector2 _anchor, out Vector2 _center, out Vector2 _e1, out Vector2 _e2, out float _radius)
    {
        _anchor = new Vector2(Mathf.Floor(_c.x), Mathf.Floor(-_c.y));

        float flat = BloomHeavy == _c.shape ? BloomHeavyFlat : OrbitFlat;
        float cos = Mathf.Cos(_c.angle);
        float sin = Mathf.Sin(_c.angle);
        _e2 = new Vector2(cos, -sin * flat);
        _e1 = new Vector2(-_c.side * sin, -_c.side * cos * flat);
        _e1.y += _e1.x * 0.42f * _c.shear;
        _e2.y += _e2.x * 0.42f * _c.shear;

        _radius = BloomRadiusOf(_c.shape, _c.size);
        _center = BloomCircle == _c.shape || BloomHeavy == _c.shape ? Vector2.zero : _e2 * (-0.48f * _radius);
    }

    // 번지는 불에서 떨어져 나가는 불씨
    private void ShedBloom(in Slash _c, float _dt)
    {
        float age = _c.t / _c.life;
        if (0 > _c.grains || 0.06f >= age || 0.72f <= age) return;
        int count = Count(_dt * (BloomCircle == _c.shape ? 620f : 210f) * SlashSizes[_c.size] * (0.4f > age ? 1f : 0.6f));
        if (0 == count) return;

        BloomBasis(in _c, out Vector2 anchor, out Vector2 center, out Vector2 e1, out Vector2 e2, out _);
        float fr = BloomFrame(in _c);
        for (int i = 0; i < count; i++)
        {
            // 아직 안 났거나 꺼진 불씨를 고르면 몇 번 다시 고른다
            for (int pick = 0; pick < 4; pick++)
            {
                if (false == ember.TrySampleGrain(_c.shape, _c.size, Value(), fr, out float radius, out float angle, out float sway, out float up)) continue;
                Vector2 offset = center + radius * Mathf.Sin(angle) * e1 + radius * Mathf.Cos(angle) * e2;
                offset.x = (offset.x + sway) * _c.mirror;
                offset.y -= up;
                ShedCinder(anchor + offset, offset, age);
                break;
            }
        }
    }

    // _at은 화면 칸(y 아래) 자리, _from은 벤 자리에서 떨어진 거리. 벤 자리에서 바깥으로 튀어 나간다
    private void ShedCinder(Vector2 _at, Vector2 _from, float _age)
    {
        float length = Mathf.Sqrt(_from.x * _from.x + _from.y * _from.y * 2.56f);
        if (0.001f > length) length = 1f;
        float v = Range(20f, 210f) * (0.4f > _age ? 1f : 0.5f);
        ember.Cinder(_at.x + Range(-2f, 2f), -(_at.y + Range(-2f, 2f)), _from.x / length * v, -(_from.y / length * v * 0.7f - Range(0f, 30f)), Range(0.28f, 0.85f), clock);
    }

    private int Count(float _expected) => (int)_expected + (Value() < _expected % 1f ? 1 : 0);

    // // 진행

    private void Advance(float _dt)
    {
        for (int i = particleCount - 1; 0 <= i; i--)
        {
            ref Particle p = ref particles[i];
            p.t += _dt;
            if (p.t >= p.life)
            {
                particles[i] = particles[--particleCount];
                continue;
            }
            if (0f > p.t) continue;

            if (0 <= p.target)
            {
                float k = p.t / p.life;
                Vector2 to = slots[p.target].blade;
                p.x = Mathf.Lerp(p.x0, to.x, k * k);
                p.y = Mathf.Lerp(p.y0, to.y, k * k);
                continue;
            }

            float e = Mathf.Exp(-p.drag * _dt);
            p.vx *= e;
            p.vy = p.vy * e + p.up * _dt;
            p.x += (p.vx + Mathf.Sin(p.t * 7f + p.ph) * p.sw) * _dt;
            p.y += p.vy * _dt;
            if (true == p.bFloor && 0f > p.vy && p.y <= p.floor) particles[i] = particles[--particleCount];
        }

        for (int i = flashCount - 1; 0 <= i; i--)
        {
            flashes[i].t += _dt;
            if (flashes[i].t >= flashes[i].dur) flashes[i] = flashes[--flashCount];
        }
        for (int i = impactCount - 1; 0 <= i; i--)
        {
            impacts[i].t += _dt;
            if (0.1f <= impacts[i].t) impacts[i] = impacts[--impactCount];
        }
        for (int i = burnCount - 1; 0 <= i; i--)
        {
            burns[i].t += _dt;
            if (burns[i].t < burns[i].dur + BurnTail && true == IsPresent(burns[i].tree, burns[i].reuse)) continue;
            burns[i] = burns[--burnCount];
        }
        for (int i = gushCount - 1; 0 <= i; i--)
        {
            gushes[i].t += _dt;
            if (gushes[i].t >= gushes[i].dur) gushes[i] = gushes[--gushCount];
        }
        for (int i = scarCount - 1; 0 <= i; i--)
        {
            scars[i].t += _dt;
            if (scars[i].t >= scars[i].dur || false == IsPresent(scars[i].tree, scars[i].reuse)) scars[i] = scars[--scarCount];
        }
        for (int i = slitCount - 1; 0 <= i; i--)
        {
            slits[i].t += _dt;
            if (slits[i].t >= SlitLife) slits[i] = slits[--slitCount];
        }
        // 겹치는 순서가 바뀌지 않게 앞에서부터 당겨 담는다
        int live = 0;
        for (int i = 0; i < slashCount; i++)
        {
            ref Slash c = ref slashes[i];
            c.t += _dt;
            if (c.t >= c.life)
            {
                if (true == c.bBloom) ember.EndBloom(c.grains);
                continue;
            }
            if (0f < c.t && 0f < _dt)
            {
                if (true == c.bBloom) ShedBloom(in c, _dt);
            }
            slashes[live++] = c;
        }
        slashCount = live;

        for (int i = thumpCount - 1; 0 <= i; i--)
        {
            thumps[i].t += _dt;
            if (CutDelay > thumps[i].t) continue;
            CutTree(in thumps[i]);
            thumps[i] = thumps[--thumpCount];
        }
        for (int i = 0; i < slots.Length; i++)
        {
            AxeSlot slot = slots[i];
            while (0 < slot.ghostCount && clock - slot.ghosts[slot.ghostHead].t > GhostKeep)
            {
                slot.ghostHead = (slot.ghostHead + 1) % GhostCapacity;
                slot.ghostCount--;
            }
        }
    }

    // // 맨 앞 그림(입자, 섬광, 불덩이, 자국)

    private void DrawParticles()
    {
        for (int i = 0; i < runCounts.Length; i++) runCounts[i] = 0;

        for (int i = 0; i < scarCount; i++) DrawScar(in scars[i]);
        for (int i = 0; i < impactCount; i++) DrawImpact(in impacts[i]);
        for (int i = 0; i < particleCount; i++)
        {
            ref Particle p = ref particles[i];
            if (0f > p.t) continue;
            if (KindPuff == p.kind) DrawPuff(in p);
            else DrawParticle(in p);
        }
        for (int i = 0; i < flashCount; i++) DrawFlash(in flashes[i]);

        particlePainter.Begin(particleBuffer, Matrix4x4.identity, 0f);
        for (int level = 0; level < 4; level++)
        {
            Run[] list = runs[level];
            Color32 color = levelColors[level + 1];
            for (int i = 0; i < runCounts[level]; i++) particlePainter.HLine(list[i].x0, list[i].x1, list[i].y, color);
        }
        // 해시를 끈 버퍼라 사각형 수가 같으면 바뀌지 않은 것으로 본다. 그린 것이 있던 동안에는 매 프레임 올린다.
        if (0 < particleVertexCount) particleVertexCount = -1;
        particlePainter.Commit(particleMesh, particleRenderer, ref particleHash, ref particleVertexCount);
    }

    private void AddRun(int _level, int _x0, int _x1, int _y)
    {
        int bucket = _level - 1;
        if (RunCapacity <= runCounts[bucket] || _x1 < _x0) return;
        runs[bucket][runCounts[bucket]++] = new Run { x0 = _x0, x1 = _x1, y = _y };
    }

    private void Diamond(int _x, int _y, int _radius, int _level)
    {
        for (int j = -_radius; j <= _radius; j++)
        {
            int w = _radius - Mathf.Abs(j);
            AddRun(_level, _x - w, _x + w, _y + j);
        }
    }

    private void Disc(float _x, float _y, float _rx, float _ry, int _level)
    {
        int top = Mathf.FloorToInt(_y + _ry);
        for (int row = Mathf.CeilToInt(_y - _ry); row <= top; row++)
        {
            float v = (row - _y) / Mathf.Max(0.5f, _ry);
            float half = _rx * Mathf.Sqrt(Mathf.Max(0f, 1f - v * v));
            AddRun(_level, Mathf.CeilToInt(_x - half), Mathf.FloorToInt(_x + half), row);
        }
    }

    private void DrawParticle(in Particle _p)
    {
        float k = _p.t / _p.life;
        float size = _p.size * (1f - k * k);
        int x = Mathf.RoundToInt(_p.x);
        int y = Mathf.RoundToInt(_p.y);
        int level = Mathf.Max(1, 4 - _p.tone - (int)(k * 3.4f));

        if (KindStreak == _p.kind)
        {
            float v = Mathf.Sqrt(_p.vx * _p.vx + _p.vy * _p.vy);
            if (0.001f > v) v = 1f;
            int n = (int)Mathf.Min(20f, v * 0.036f);
            for (int i = 0; i <= n; i++)
            {
                int px = Mathf.RoundToInt(_p.x - _p.vx / v * i);
                int py = Mathf.RoundToInt(_p.y - _p.vy / v * i);
                int cool = (int)(i / (n + 1f) * 3f);
                AddRun(Mathf.Max(1, level - cool), px, px, py);
                if (1.5f < size && i <= n * 0.4f) AddRun(Mathf.Max(1, level - 1 - cool), px, px, py - 1);
            }
        }
        else
        {
            if (0.8f < size)
            {
                AddRun(level, x, x + 1, y);
                AddRun(level, x, x + 1, y - 1);
            }
            else
            {
                AddRun(level, x, x, y);
            }
        }
    }

    // 불덩이: 머리가 굵고 지나온 쪽으로 가늘어지는 덩어리
    private void DrawPuff(in Particle _p)
    {
        float k = _p.t / _p.life;
        float r = _p.size * Mathf.Min(1f, 0.45f + k * 4f) * Mathf.Pow(1f - k, 1.25f);
        if (0.4f > r) return;

        float wy = _p.vy + 60f;
        float v = Mathf.Sqrt(_p.vx * _p.vx + wy * wy);
        if (0.001f > v) v = 1f;
        float ux = _p.vx / v;
        float uy = wy / v;
        float heat = Mathf.Pow(1f - k, 0.9f);
        float n = r * 3.2f;
        for (float i = Mathf.Floor(n / 2f) * 2f; 0f <= i; i -= 2f)
        {
            float f = i / Mathf.Max(0.001f, n);
            float radius = r * Mathf.Pow(Mathf.Max(0f, 1f - f), 0.8f);
            if (0.4f > radius) continue;
            float x = _p.x - ux * i + Mathf.Sin(i * 0.35f + _p.ph) * f * 2.5f;
            float y = _p.y - uy * i - f * f * r * 0.6f;
            float h = heat * (1f - f * 0.6f);
            float q = radius + 0.55f;
            Disc(x, y, q * 0.82f, q * 0.41f, Level(h * 0.79f));
            Disc(x, y, q * 0.55f, q * 0.28f, Level(h * 0.96f));
        }
    }

    private void DrawFlash(in Flash _flash)
    {
        float e = 1f - 0.55f * _flash.t / _flash.dur;
        bool bHot = _flash.t < _flash.dur * 0.55f;
        Diamond(Mathf.RoundToInt(_flash.x), Mathf.RoundToInt(_flash.y), Mathf.RoundToInt(_flash.radius * e), true == bHot ? 4 : 3);
        for (int i = 0; i < 4; i++)
        {
            float a = (i * 0.25f + Hash(i, _flash.seed) * 0.2f) * Tau;
            float q = _flash.radius * (1f + 0.35f * Hash(i + 9, _flash.seed));
            Diamond(Mathf.RoundToInt(_flash.x + Mathf.Cos(a) * q), Mathf.RoundToInt(_flash.y - Mathf.Sin(a) * q * 0.8f),
                Mathf.RoundToInt(_flash.radius * (0.4f + 0.25f * Hash(i + 5, _flash.seed)) * e), true == bHot ? 3 : 2);
        }
    }

    private void DrawImpact(in ImpactFlash _impact)
    {
        float k = 1f - _impact.t / 0.1f;
        for (int i = 0; i < 4; i++)
        {
            float a = Hash(i, _impact.seed) * Tau;
            float offset = 0 != i ? 7f * _impact.power : 0f;
            float radius = (0 != i ? 7f : 11f) * _impact.power * Mathf.Pow(k, 0.6f) * 1.1f + 0.55f;
            float x = _impact.x + Mathf.Cos(a) * offset;
            float y = _impact.y - Mathf.Sin(a) * offset * 0.8f;
            Disc(x, y, radius * 0.93f, radius * 0.93f, 3);
            Disc(x, y, radius * 0.69f, radius * 0.69f, 4);
        }
    }

    private void DrawScar(in Scar _scar)
    {
        float k = _scar.t / _scar.dur;
        if (0.45f > (1f - k) * 2.5f) return;
        float grow = Mathf.Clamp01(_scar.t / 0.05f);
        Vector2 ground = (Vector2)_scar.tree.transform.position * Ppu;
        float height = ride.HeightOf(_scar.tree);
        float x0 = ground.x + ride.ShiftOf(_scar.tree, 19f);
        float y0 = ground.y + 19f + height;
        float cool = Mathf.Pow(1f - k, 1.2f);
        float thin = Mathf.Pow(1f - k, 0.7f) * grow;
        for (float i = -_scar.length; i <= _scar.length; i += 0.8f)
        {
            float f = i / _scar.length;
            float q = 1f - f * f;
            float radius = _scar.radius * q * thin;
            if (0.3f > radius) continue;
            float x = x0 + _scar.ax * i + _scar.ay * _scar.bend * q;
            float y = y0 + _scar.ay * i - _scar.ax * _scar.bend * q;
            float disc = (radius + 0.55f) * 0.82f;
            Disc(x, y, disc, disc, Level(cool * (0.5f + 0.5f * q) * 0.8f));
        }
    }

    // 벤 방향으로 곧게 그어졌다가 뒤에서부터 사라지는 자국. 0.5칸마다 찍어 본 칸을 모아 가로줄로 낸다
    // // 빛 잔상

    private void DrawAfterimages()
    {
        for (int axe = 0; axe < slots.Length; axe++)
        {
            AxeSlot slot = slots[axe];
            DrawWake(axe, slot);
            slot.painter.Begin(slot.buffer, Matrix4x4.identity, 0f);
            int id = axe * 13;

            // 날이 그은 빛: 9칸짜리 토막마다 제자리에서 양 끝과 두께가 함께 줄어든다(오래된 것부터 찍어 새 빛이 위에 온다)
            for (int i = 0; i < slot.ghostCount; i++)
            {
                ref Ghost p = ref slot.ghosts[(slot.ghostHead + i) % GhostCapacity];
                if (false == p.bUltimate) continue;
                int q = p.n / 9;
                float z = (p.n % 9 - 4f) / 4.5f;
                float u = (clock - p.t) / ((0f < p.life ? p.life : GhostLife) * (0.75f + 0.5f * Hash(q, id + 3)));
                if (1f <= u) continue;
                float w = (1f - u) * (1f < p.width ? 1f : 1f - z * z * Mathf.Min(1f, u * 2.6f)) * 1.9f * p.width;
                if (0.35f > w) continue;
                float x = p.x + p.bx;
                float y = p.y + p.by;
                for (float m = -w; m <= w; m += 0.7f)
                {
                    int level = Level(1f - u * 0.85f - Mathf.Abs(m) / (1.9f * p.width) * 0.3f);
                    slot.painter.Dot(Mathf.RoundToInt(x - p.uy * m), Mathf.RoundToInt(y + p.ux * m), levelColors[level]);
                }
            }

            // 반짝임도 제자리에 남는다: 십자로 켜졌다가 점으로 줄어든다
            for (int i = 0; i < slot.ghostCount; i++)
            {
                ref Ghost p = ref slot.ghosts[(slot.ghostHead + i) % GhostCapacity];
                if (false == p.bUltimate || 0 != p.n % 12) continue;
                int q = p.n / 12;
                float e = Hash(q, id + 9);
                if (0.25f > e) continue;
                float life = 0f < p.life ? p.life * 2f : GhostLife;
                float u = (clock - p.t - 0.05f) / (life * (0.8f + 0.9f * Hash(q, id + 5)));
                if (0f >= u || 1f <= u) continue;
                float s = (Hash(q, id + 7) - 0.5f) * 20f;
                int x = Mathf.RoundToInt(p.x + p.bx + p.uy * s);
                int y = Mathf.RoundToInt(p.y + p.by - p.ux * s * 0.7f);
                float h = 1f - u * 0.9f;
                slot.painter.Dot(x, y, levelColors[Level(h)]);
                if (0.5f >= e || 0.5f <= u) continue;
                Color32 arm = levelColors[Level(h - 0.1f)];
                slot.painter.Dot(x + 1, y, arm);
                slot.painter.Dot(x - 1, y, arm);
                slot.painter.Dot(x, y + 1, arm);
                slot.painter.Dot(x, y - 1, arm);
            }
            slot.painter.Commit(slot.mesh, slot.renderer, ref slot.hash, ref slot.vertexCount);
        }
    }

    // 평소 비행 잔상: 남긴 자리를 4픽셀마다 이은 띠. 칸 색과 끝의 갈라짐은 셰이더가 계산한다
    private void DrawWake(int _axe, AxeSlot _slot)
    {
        ShapeBatch batch = _slot.wake;
        batch.count = 0;
        Vector4 d1 = new Vector4(_axe * 13 + 2, 0f, 0f, 0f);
        Vector4 d3 = new Vector4(ShapeWake, 0f, 0f, 0f);
        bool bOpen = false;
        Ghost before = default;
        for (int i = 0; i < _slot.ghostCount; i++)
        {
            Ghost p = _slot.ghosts[(_slot.ghostHead + i) % GhostCapacity];
            if (true == p.bUltimate)
            {
                bOpen = false;
                continue;
            }
            // 띠의 마디: 4픽셀마다, 그리고 이어진 자리의 마지막
            bool bLast = i + 1 >= _slot.ghostCount;
            if (false == bLast)
            {
                ref Ghost next = ref _slot.ghosts[(_slot.ghostHead + i + 1) % GhostCapacity];
                bLast = true == next.bUltimate || next.bTail != p.bTail || next.n != p.n + 1 || 0.1f < next.t - p.t;
            }
            if (true == bOpen && false == bLast && 0 != p.n % WakeStep) continue;

            if (true == bOpen)
            {
                if (true == p.bTail) AddTailBand(batch, in before, in p);
                else AddWake(batch, in before, in p, d1, d3);
            }
            before = p;
            bOpen = false == bLast;
        }
        Upload(batch);
    }

    private void AddWake(ShapeBatch _batch, in Ghost _from, in Ghost _to, in Vector4 _d1, in Vector4 _d3)
    {
        float u0 = (clock - _from.t) / (WakeLife * (1f + 1.9f * _from.k));
        float u1 = (clock - _to.t) / (WakeLife * (1f + 1.9f * _to.k));
        if (1f <= u0 && 1f <= u1 || _batch.vertices.Length < _batch.count + 4) return;

        float w0 = 1.9f * Mathf.Lerp(0.8f, 1.45f, _from.k);
        float w1 = 1.9f * Mathf.Lerp(0.8f, 1.45f, _to.k);
        float m0 = 1.7f * w0 + 1f;
        float m1 = 1.7f * w1 + 1f;
        float x0 = _from.x + _from.sx;
        float y0 = _from.y + _from.sy;
        float x1 = _to.x + _to.sx;
        float y1 = _to.y + _to.sy;
        AddVertex(_batch, x0 - _from.uy * m0, y0 + _from.ux * m0, new Vector4(-m0, _from.n, u0, w0), _d1, default, _d3);
        AddVertex(_batch, x0 + _from.uy * m0, y0 - _from.ux * m0, new Vector4(m0, _from.n, u0, w0), _d1, default, _d3);
        AddVertex(_batch, x1 + _to.uy * m1, y1 - _to.ux * m1, new Vector4(m1, _to.n, u1, w1), _d1, default, _d3);
        AddVertex(_batch, x1 - _to.uy * m1, y1 + _to.ux * m1, new Vector4(-m1, _to.n, u1, w1), _d1, default, _d3);
    }

    // 이어진 꼬리의 한 토막. 폭과 색은 나이(0~1)로 셰이더가 정한다
    private void AddTailBand(ShapeBatch _batch, in Ghost _from, in Ghost _to)
    {
        float u0 = (clock - _from.t) / TailLife;
        float u1 = (clock - _to.t) / TailLife;
        if (1f <= u0 && 1f <= u1 || _batch.vertices.Length < _batch.count + 4) return;

        const float margin = TailHalf + 1f;
        Vector4 d3 = new Vector4(ShapeTail, 0f, 0f, 0f);
        AddVertex(_batch, _from.x - _from.uy * margin, _from.y + _from.ux * margin, new Vector4(-margin, 0f, u0, 0f), default, default, d3);
        AddVertex(_batch, _from.x + _from.uy * margin, _from.y - _from.ux * margin, new Vector4(margin, 0f, u0, 0f), default, default, d3);
        AddVertex(_batch, _to.x + _to.uy * margin, _to.y - _to.ux * margin, new Vector4(margin, 0f, u1, 0f), default, default, d3);
        AddVertex(_batch, _to.x - _to.uy * margin, _to.y + _to.ux * margin, new Vector4(-margin, 0f, u1, 0f), default, default, d3);
    }

    // // 셰이더 모양(틈, 번지는 날)과 나무에 붙은 불

    private void DrawShapes()
    {
        front.count = under.count = 0;

        for (int i = 0; i < burnCount; i++)
        {
            ref Burn burn = ref burns[i];
            if (0f > burn.t) continue;
            Vector2 foot = (Vector2)burn.tree.transform.position * Ppu;
            ember.AddBurn(foot.x, foot.y + ride.HeightOf(burn.tree), ride.ShiftOf(burn.tree, 1f), burn.t, burn.dur, burn.power, burn.seed);
        }
        for (int i = 0; i < gushCount; i++)
        {
            ref Gush gush = ref gushes[i];
            if (VFX_NGPlusAxeDanceEmber.ColumnEnd <= gush.t / gush.dur) continue;
            ember.AddColumn(gush.x, gush.y, gush.h, gush.w, gush.t / gush.dur, gush.t, gush.seed);
        }
        for (int i = 0; i < slashCount; i++)
        {
            if (0f > slashes[i].t) continue;
            if (true == slashes[i].bBloom) AddBloom(in slashes[i]);
            else AddGap(in slashes[i]);
        }
        // 자국은 날보다 뒤에 담아 위에 그린다
        for (int i = 0; i < slitCount; i++) AddSlitQuad(in slits[i]);

        Upload(front);
        Upload(under);
    }

    // 자국 하나를 감싸는 사각형. 칸마다의 모양과 색은 셰이더가 정한다
    private void AddSlitQuad(in Slit _slit)
    {
        float reveal = Mathf.Clamp01(_slit.t / 0.03f);
        float gone = Mathf.Clamp01((_slit.t - 0.12f) / 0.12f);
        float length = 23f * _slit.power;
        // 길이를 0.5칸씩 나눈 점 번호 가운데 보이는 처음과 끝
        int from = Mathf.CeilToInt(gone * 1.05f * 4f * length);
        int to = Mathf.FloorToInt(reveal * 4f * length);
        if (from > to) return;

        float height = true == IsPresent(_slit.tree, _slit.reuse) ? ride.HeightOf(_slit.tree) : 0f;
        float x = _slit.x;
        float y = _slit.y + height;
        float width = 3.4f * _slit.power * (1f - 0.45f * gone);
        float bend = _slit.bow * 3.5f;
        float side = width + Mathf.Abs(bend) + 1.5f;
        float halfX = Mathf.Abs(_slit.dx) * (length + 1f) + Mathf.Abs(_slit.dy) * side;
        float halfY = Mathf.Abs(_slit.dy) * (length + 1f) + Mathf.Abs(_slit.dx) * side;
        // 셰이더는 화면 칸(y 아래) 좌표를 받는다
        AddQuad(front, Mathf.Floor(x - halfX), Mathf.Floor(y - halfY), Mathf.Ceil(x + halfX), Mathf.Ceil(y + halfY),
            new Vector4(x, -y, _slit.dx, -_slit.dy), new Vector4(length, width, bend, 0.045f > _slit.t ? 1f : 0f),
            new Vector4(from, to, 0f, 0f), new Vector4(ShapeSlit, 0f, 0f, 0f));
    }

    // 날 한 장을 감싸는 띠를 만들고 불씨에 지금 장을 알린다
    private void AddBloom(in Slash _c)
    {
        float fr = BloomFrame(in _c);
        ember.SetBloomFrame(_c.grains, fr);

        // 날은 머리가 멈출 즈음 꼬리부터 불에 먹힌다
        float eat = BloomHeavy == _c.shape ? Mathf.Clamp01((fr - 3.8f) / 2.2f)
            : BloomCircle == _c.shape ? Mathf.Clamp01((fr - 1.7f) / 2.2f) : Mathf.Clamp01((fr - 1f) / 1.8f);
        if (1f <= eat) return;

        BloomBasis(in _c, out Vector2 anchor, out Vector2 center, out Vector2 e1, out Vector2 e2, out float radius);
        float sweep = BloomSweeps[_c.shape];
        float head = BloomHead(_c.shape, fr);
        float length = Mathf.Min(BloomSpanOf(_c.shape), 0.35f + sweep * head);
        float halfX = radius * Mathf.Sqrt(e1.x * e1.x + e2.x * e2.x) + 2f;
        float halfY = radius * Mathf.Sqrt(e1.y * e1.y + e2.y * e2.y) + 2f;
        center.x *= _c.mirror;
        e1.x *= _c.mirror;
        e2.x *= _c.mirror;
        float x = anchor.x + center.x;
        float y = anchor.y + center.y;
        float shear = _c.shear * _c.mirror;
        float code = ShapeBloom + _c.shape;
        float top = ShapeBloomTop + _c.shape;
        Vector4 d0 = new Vector4(center.x, center.y, radius, BloomInsides[_c.shape]);
        Vector4 d1 = new Vector4(e1.x, e1.y, e2.x, e2.y);
        Vector4 d2 = new Vector4(sweep * (head - 0.5f), length, BloomThickOf(_c.shape, _c.size), eat);
        if (BloomHeavy == _c.shape)
        {
            AddHeavyBands(new Vector4(x - halfX, -(y + halfY), x + halfX, -(y - halfY)), d0, d1, d2, anchor, shear, _c.height);
            return;
        }
        AddQuad(under, x - halfX, -(y + halfY), x + halfX, -(y - halfY), d0, d1, d2, new Vector4(code, shear, anchor.x, anchor.y));
        AddQuad(front, x - halfX, -(y + halfY), x + halfX, -(y - halfY), d0, d1, d2, new Vector4(top, shear, anchor.x, anchor.y));

        int slot = RowSlot(RowOf(anchor, _c.height));
        if (0 > slot) return;
        AddQuad(underRows[slot], x - halfX, -(y + halfY), x + halfX, -(y - halfY), d0, d1, d2, new Vector4(code, shear + 10f, anchor.x, anchor.y));
        AddQuad(rows[slot], x - halfX, -(y + halfY), x + halfX, -(y - halfY), d0, d1, d2, new Vector4(top, shear + 10f, anchor.x, anchor.y));
    }

    // 큰 날은 여러 줄에 걸치므로 칸마다 그 아래 땅이 속한 줄(HeavyRow)에 담는다. 띠를 줄 경계(정수 칸)에서 잘라 한 칸이 한 줄에만 그려진다.
    // _box는 띠의 왼쪽 아래와 오른쪽 위(픽셀, y 위). 벤 자리보다 위의 칸은 뒤쪽 절반, 아래 칸은 앞쪽 절반이다.
    private void AddHeavyBands(in Vector4 _box, in Vector4 _d0, in Vector4 _d1, in Vector4 _d2, Vector2 _anchor, float _shear, float _height)
    {
        float band = RowHeight * Ppu;
        float height = Mathf.Round(_height);
        float split = -_anchor.y;
        int last = HeavyRow(_box.w - height);
        for (int row = HeavyRow(_box.y - height); row <= last; row++)
        {
            float bottom = Mathf.Max(_box.y, height + row * band);
            float top = Mathf.Min(_box.w, height + (row + 1) * band);
            if (top <= bottom) continue;
            int slot = RowSlot(row);
            if (0 > slot) continue;

            for (int back = 0; back < 2; back++)
            {
                if (0f == _shear && (0 == back ? bottom >= split : top <= split)) continue;
                float shear = _shear + back * 10f;
                AddQuad(underRows[slot], _box.x, bottom, _box.z, top, _d0, _d1, _d2, new Vector4(ShapeBloom + BloomHeavy, shear, _anchor.x, _anchor.y));
                AddQuad(rows[slot], _box.x, bottom, _box.z, top, _d0, _d1, _d2, new Vector4(ShapeBloomTop + BloomHeavy, shear, _anchor.x, _anchor.y));
            }
        }
    }

    // 벤 길대로 벌어지는 틈. 나무에 가려지지 않는다. 좌표는 화면 칸(y 아래)
    private void AddGap(in Slash _c)
    {
        float fr = Mathf.Min(9.5f, _c.t / _c.life * 10f);
        if (9f <= fr) return;

        float cos = Mathf.Cos(_c.angle);
        float sin = Mathf.Sin(_c.angle);
        Vector2 e1 = new Vector2(-_c.side * sin, -_c.side * cos * 0.86f);
        Vector2 e2 = new Vector2(cos, -sin * 0.86f);
        float scale = SlashSizes[_c.size];
        float radius = GapRadius * scale;
        Vector2 center = new Vector2(Mathf.Floor(_c.x), Mathf.Floor(-_c.y)) + e2 * (-radius + 4f * scale);
        Vector4 axes = new Vector4(e1.x, e1.y, e2.x, e2.y);

        int frame = (int)fr;
        int early = Mathf.Min(2, frame);
        float grow = 0 == early ? 0.42f : 1 == early ? 0.8f : 1f;
        float span = 0.135f * grow;
        float thickness = 8f * scale * (0 == early ? 0.5f : 1 == early ? 0.82f : 1f);
        float phase = -0.0675f + span;
        float x0 = float.MaxValue;
        float y0 = float.MaxValue;
        float x1 = float.MinValue;
        float y1 = float.MinValue;
        for (int i = 0; i <= 4; i++)
        {
            float a = phase - span * i * 0.25f;
            for (int edge = 0; edge < 2; edge++)
            {
                float r = radius - thickness * edge;
                Vector2 p = center + r * Mathf.Sin(a) * e1 + r * Mathf.Cos(a) * e2;
                x0 = Mathf.Min(x0, p.x);
                y0 = Mathf.Min(y0, p.y);
                x1 = Mathf.Max(x1, p.x);
                y1 = Mathf.Max(y1, p.y);
            }
        }
        AddQuad(front, x0 - 2f, -(y1 + 2f), x1 + 2f, -(y0 - 2f), new Vector4(center.x, center.y, radius, fr), axes,
            new Vector4(span, thickness, GapClose[frame], phase), new Vector4(ShapeGap, 0f, 0f, 0f));
    }

    private static void AddQuad(ShapeBatch _batch, float _x0, float _y0, float _x1, float _y1, in Vector4 _d0, in Vector4 _d1, in Vector4 _d2, in Vector4 _d3)
    {
        if (_batch.vertices.Length < _batch.count + 4) return;
        AddVertex(_batch, _x0, _y0, _d0, _d1, _d2, _d3);
        AddVertex(_batch, _x0, _y1, _d0, _d1, _d2, _d3);
        AddVertex(_batch, _x1, _y1, _d0, _d1, _d2, _d3);
        AddVertex(_batch, _x1, _y0, _d0, _d1, _d2, _d3);
    }

    // // 땅 높이 줄

    private void UploadRows()
    {
        for (int i = 0; i < RowCapacity; i++)
        {
            if (i < rowCount)
            {
                Upload(rows[i]);
                Upload(underRows[i]);
            }
            else
            {
                rows[i].renderer.enabled = underRows[i].renderer.enabled = false;
            }
        }
    }

    // 벤 자리(_anchor, 화면 칸)에서 _height만큼 아래 땅이 속한 줄. 정렬값은 그 줄 가운데에 선 나무와 같다
    private static int RowOf(Vector2 _anchor, float _height) => Mathf.FloorToInt((-_anchor.y - _height) / Ppu / RowHeight + 0.5f);
    /// <summary>땅 높이 줄의 정렬값.</summary>
    public static int RowOrder(int _row) => -Mathf.RoundToInt((_row + 0.5f) * RowHeight * 100f);
    /// <summary>큰 날의 칸과 불씨를 담는 줄. 줄 r은 땅 높이(_ground, 픽셀) [r, r+1) x RowHeight이고, 정렬값이 줄 가운데에 선 나무와 같다.</summary>
    public static int HeavyRow(float _ground) => Mathf.FloorToInt(_ground / (RowHeight * Ppu));

    // 땅 높이 줄 하나의 번호(자리가 없으면 -1). 그 줄 가운데에 선 나무의 정렬값을 사이에 두고 초승달의 바탕과 심지를 둔다
    private int RowSlot(int _row)
    {
        for (int i = 0; i < rowCount; i++)
        {
            if (rowIds[i] == _row) return i;
        }
        if (RowCapacity <= rowCount) return -1;

        int slot = rowCount++;
        rowIds[slot] = _row;
        rows[slot].count = underRows[slot].count = 0;
        int order = RowOrder(_row);
        rows[slot].renderer.sortingOrder = order + 1;
        underRows[slot].renderer.sortingOrder = order - 1;
        return slot;
    }

    // // 메쉬

    private static void AddVertex(ShapeBatch _batch, float _px, float _py, in Vector4 _d0, in Vector4 _d1, in Vector4 _d2, in Vector4 _d3)
    {
        ref ShapeVertex v = ref _batch.vertices[_batch.count++];
        v.position.x = _px / Ppu;
        v.position.y = _py / Ppu;
        v.position.z = 0f;
        v.d0 = _d0;
        v.d1 = _d1;
        v.d2 = _d2;
        v.d3 = _d3;
    }

    private static void Upload(ShapeBatch _batch)
    {
        _batch.renderer.enabled = 0 < _batch.count;
        if (0 == _batch.count) return;
        _batch.mesh.SetVertexBufferData(_batch.vertices, 0, 0, _batch.count, 0, UploadFlags);
        _batch.mesh.SetSubMesh(0, new SubMeshDescriptor(0, _batch.count / 4 * 6), UploadFlags);
    }

    private static Mesh NewMesh(string _name)
    {
        Mesh mesh = new Mesh { name = _name };
        mesh.MarkDynamic();
        return mesh;
    }

    // 숲 색 보정이 어두운·밝은 부분에 다시 넣는 색을 없음으로 덮는 볼륨. 나머지 효과는 건드리지 않는다
    private Volume NewDrainGrade(out VolumeProfile _profile)
    {
        _profile = ScriptableObject.CreateInstance<VolumeProfile>();
        _profile.hideFlags = HideFlags.DontSave;

        ShadowsMidtonesHighlights tones = _profile.Add<ShadowsMidtonesHighlights>();
        tones.hideFlags = HideFlags.DontSave;
        Vector4 neutral = new Vector4(1f, 1f, 1f, 0f);
        tones.shadows.Override(neutral);
        tones.midtones.Override(neutral);
        tones.highlights.Override(neutral);

        SplitToning split = _profile.Add<SplitToning>();
        split.hideFlags = HideFlags.DontSave;
        Color none = new Color(0.5f, 0.5f, 0.5f);
        split.shadows.Override(none);
        split.highlights.Override(none);
        split.balance.Override(0f);

        GameObject child = new GameObject("DrainGrade");
        child.transform.SetParent(root.transform, false);
        child.layer = 0;                            // 카메라의 볼륨 마스크는 0번 레이어뿐이다
        Volume volume = child.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = DrainGradePriority;
        volume.weight = 0f;
        volume.enabled = false;
        volume.sharedProfile = _profile;
        return volume;
    }

    private void DestroyDrainGrade()
    {
        if (null != drainGrade)
        {
            drainGrade.weight = 0f;
            drainGrade.enabled = false;
        }
        if (null == drainGradeProfile) return;

        for (int i = 0; i < drainGradeProfile.components.Count; i++) Object.Destroy(drainGradeProfile.components[i]);
        Object.Destroy(drainGradeProfile);
    }

    private MeshRenderer NewRenderer(string _name, Mesh _mesh, Material _material, int _layer, int _order)
    {
        GameObject child = new GameObject(_name);
        child.transform.SetParent(root.transform, false);
        child.AddComponent<MeshFilter>().sharedMesh = _mesh;
        MeshRenderer renderer = child.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = _material;
        renderer.sortingLayerID = _layer;
        renderer.sortingOrder = _order;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.enabled = false;
        return renderer;
    }

    private ShapeBatch NewShapeBatch(string _name, Material _material, int _layer, int _order, int _quadCapacity)
    {
        int vertexCapacity = _quadCapacity * 4;
        Mesh mesh = NewMesh("AxeDance" + _name);
        mesh.SetVertexBufferParams(vertexCapacity, ShapeLayout);
        mesh.SetIndexBufferParams(_quadCapacity * 6, IndexFormat.UInt16);
        ushort[] indices = new ushort[_quadCapacity * 6];
        for (int i = 0; i < _quadCapacity; i++)
        {
            int v = i * 4;
            indices[i * 6] = (ushort)v;
            indices[i * 6 + 1] = (ushort)(v + 1);
            indices[i * 6 + 2] = (ushort)(v + 2);
            indices[i * 6 + 3] = (ushort)v;
            indices[i * 6 + 4] = (ushort)(v + 2);
            indices[i * 6 + 5] = (ushort)(v + 3);
        }
        mesh.SetIndexBufferData(indices, 0, 0, indices.Length, UploadFlags);
        mesh.subMeshCount = 1;
        mesh.SetSubMesh(0, new SubMeshDescriptor(0, 0), UploadFlags);
        mesh.bounds = new Bounds(Vector3.zero, new Vector3(2000f, 2000f, 10f));
        return new ShapeBatch { vertices = new ShapeVertex[vertexCapacity], mesh = mesh, renderer = NewRenderer(_name, mesh, _material, _layer, _order) };
    }

    // 옆모습 그림을 scale2x로 세 번 키운다. 돌려 찍어도 1칸 선이 끊기지 않는다.
    private static Texture2D BuildSpinTexture(Sprite _sprite)
    {
        Rect rect = _sprite.textureRect;
        int size = Mathf.RoundToInt(rect.width);
        RenderTexture target = RenderTexture.GetTemporary(_sprite.texture.width, _sprite.texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture before = RenderTexture.active;
        Graphics.Blit(_sprite.texture, target);
        RenderTexture.active = target;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "AxeDanceSpin", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        texture.ReadPixels(new Rect(rect.x, rect.y, size, size), 0, 0);
        texture.Apply();
        RenderTexture.active = before;
        RenderTexture.ReleaseTemporary(target);

        Color32[] source = texture.GetPixels32();
        for (int pass = 0; pass < 3; pass++)
        {
            Color32[] doubled = new Color32[size * size * 4];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // 배열은 아래 줄이 먼저라 위/아래 이웃을 그에 맞춰 읽는다
                    Color32 p = source[y * size + x];
                    Color32 up = source[Mathf.Min(size - 1, y + 1) * size + x];
                    Color32 down = source[Mathf.Max(0, y - 1) * size + x];
                    Color32 right = source[y * size + Mathf.Min(size - 1, x + 1)];
                    Color32 left = source[y * size + Mathf.Max(0, x - 1)];
                    int upper = (y * 2 + 1) * size * 2 + x * 2;
                    int lower = y * 2 * size * 2 + x * 2;
                    doubled[upper] = Same(left, up) && false == Same(left, down) && false == Same(up, right) ? up : p;
                    doubled[upper + 1] = Same(up, right) && false == Same(up, left) && false == Same(right, down) ? right : p;
                    doubled[lower] = Same(down, left) && false == Same(down, right) && false == Same(left, up) ? left : p;
                    doubled[lower + 1] = Same(right, down) && false == Same(right, up) && false == Same(down, left) ? down : p;
                }
            }
            source = doubled;
            size *= 2;
        }

        texture.Reinitialize(size, size);
        texture.SetPixels32(source);
        texture.Apply(false, true);
        return texture;
    }

    private static bool Same(Color32 _a, Color32 _b) => _a.r == _b.r && _a.g == _b.g && _a.b == _b.b && _a.a == _b.a;

    // // 계산

    private static bool IsPresent(TreeObj _tree, int _reuse) => null != _tree && _reuse == _tree.ReuseCount && true == _tree.gameObject.activeInHierarchy;
    private static int Level(float _heat) => 0.8f < _heat ? 4 : 0.52f < _heat ? 3 : 0.23f < _heat ? 2 : 1;

    private static Color32 Linear(Color _color, byte _glow)
    {
        Color32 linear = _color.linear;
        linear.a = _glow;
        return linear;
    }

    private static float Hash(int _a, int _b)
    {
        unchecked
        {
            uint h = (uint)(_a * 374761393 + _b * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return (h ^ (h >> 16)) / 4294967296f;
        }
    }

    private float Value() => (float)random.NextDouble();
    private float Range(float _min, float _max) => _min + (_max - _min) * (float)random.NextDouble();
    private int Index(int _count) => random.Next(_count);
}
