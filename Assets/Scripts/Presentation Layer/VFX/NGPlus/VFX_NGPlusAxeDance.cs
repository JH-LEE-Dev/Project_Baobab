using System.Runtime.InteropServices;
using PresentationLayer.VFX;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// [새 게임+ 전용] 도끼군무의 그리기. 좌표는 모두 월드 픽셀(32 PPU, y 위)이고 방향은 등각 각도(도)다. 판정은 하지 않는다.
///
///  - 입자·섬광·불덩이·자국: PixelPainter 한 장(맨 앞). 밝은 색이 위에 오게 색 단계별로 모아 찍는다.
///  - 빛 잔상: 도끼마다 PixelPainter 한 장(그 도끼 바로 뒤). 도끼가 1픽셀 갈 때마다 조각을 남기고 조각은 제자리에서 작아진다.
///  - 초승달 베기·불꽃 혀·날이 쓸고 간 면: NGPlusAxeDanceFx 셰이더가 칸마다 모양을 계산한다. CPU는 감싸는 띠만 만든다.
///  - 회오리 띠: 같은 셰이더. 조각을 땅 높이 0.5유닛 줄별 메쉬에 나눠 담아 나무와 같은 정렬값을 준다(앞의 나무에 가려진다).
///  - 회전 베기: 초승달 세 장이 나무를 돌다가 그대로 벤다. 나무 뒤를 지나는 장은 회오리 띠의 줄 메쉬에, 앞을 지나는 장은 맨 앞에 그린다.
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

    private const float Ppu = 32f;
    private const float Tau = Mathf.PI * 2f;
    private const string SortingLayerName = "Objects";
    private const int ShapeSortingOrder = 32765;
    private const int ParticleSortingOrder = 32766;
    /// <summary>베는 중인 도끼가 불꽃과 나무에 묻히지 않게 올리는 순서.</summary>
    public const int FrontSortingOrder = 32767;

    private const int ParticleCapacity = 2000;
    private const int RunCapacity = 4000;      // 색 단계마다 맨 앞 그림의 가로줄 수
    private const int FlashCapacity = 256;
    private const int ImpactCapacity = 128;
    private const int RollCapacity = 384;
    private const int BurnCapacity = 128;
    private const int TonguesPerBurn = 6;
    private const int GushCapacity = 384;
    private const int ScarCapacity = 96;
    private const int TrailCapacity = 96;
    private const int TrailPointCapacity = 72;
    private const int GhostCapacity = 640;
    private const float GhostLife = 0.36f;     // 빛 잔상 한 조각이 사라지는 시간
    private const float GhostKeep = 0.75f;
    private const int SweepCapacity = 32;
    private const int SweepSegments = 24;
    private const int RowCapacity = 40;
    private const int RowQuadCapacity = 384;
    private const int ShapeQuadCapacity = 8000;
    private const float RowHeight = 0.5f;      // 회오리 띠를 나누는 땅 높이 줄(월드)
    private const float SweepFrontMargin = 9f; // 띠의 땅 자리보다 이만큼(픽셀) 앞선 나무부터 띠를 가린다

    // 회전 베기. 각도(라디안)는 도는 쪽으로 잰 값이고, 도는 동안·모이는 동안·벤 뒤의 빠르기가 끊기지 않고 이어진다.
    private const int OrbitCapacity = 48;
    private const int OrbitBlades = 3;
    private const int OrbitGhosts = 4;         // 한 장마다 뒤에 남는 잔상 수
    private const int OrbitSegments = 8;
    private const float OrbitTime = 0.25f;     // 도는 시간(초)
    private const float OrbitTurn = 4.305f;    // 그동안 도는 각도
    private const float OrbitSpeed = 20.6f;    // 다 돌았을 때 빠르기(라디안/초)
    private const float OrbitCutSpeed = 36f;   // 베는 순간 빠르기
    private const float OrbitStartSpeed = 2f * OrbitTurn / OrbitTime - OrbitSpeed;
    private const float OrbitFade = 0.38f;     // 벤 뒤 사라지는 시간
    private const float OrbitFadePower = 1.25f;
    private const float OrbitLeadMin = 4.5f;   // 다 돈 뒤 벨 때까지 적어도 이만큼 더 돈다
    private const float OrbitEchoGap = 0.05f;  // 세 줄 베기에서 줄 사이 시간
    private const float OrbitGather = 0.1f;    // 다 돌기 이만큼 전부터 모이기 시작한다
    private const float OrbitHopHeight = 30f;  // 베인 나무가 튀는 최고 높이(픽셀). 본편의 화면 밖 판정 범위(위 4) 안이어야 한다
    private const float OrbitGravity = 1050f;  // NGPlusTreeRide의 Gravity와 같다(px/초²)
    private const float OrbitThird = Tau / 3f;
    private const float OrbitFlat = 0.64f;     // 도는 면의 세로 눌림. 셰이더 Orbit의 값과 같다

    private const int ShapeCrescent = 0;
    private const int ShapeTongue = 1;
    private const int ShapeSweep = 2;
    private const int ShapeSwath = 3;
    private const int ShapeOrbit = 4;

    private static readonly int ColorWhiteId = Shader.PropertyToID("_ColorWhite");
    private static readonly int ColorYellowId = Shader.PropertyToID("_ColorYellow");
    private static readonly int ColorOrangeId = Shader.PropertyToID("_ColorOrange");
    private static readonly int ColorRedId = Shader.PropertyToID("_ColorRed");

    private struct Particle
    {
        public float x, y, vx, vy, t, life, size, drag, up, sw, ph, floor;
        public float x0, y0;                        // 빨려 들기 시작한 자리
        public float gx, gy, z, spin, push, rise;   // 회오리를 타는 불씨: 땅 자리, 높이, 도는 속도, 바깥 속도, 오르는 속도
        public byte kind;
        public byte tone;
        public sbyte target;                        // 빨려 들 도끼 번호(-1 없음)
        public bool bVortex;
        public bool bFloor;
    }

    private struct Flash { public float t, dur, x, y, radius; public int seed; }
    private struct ImpactFlash { public float t, x, y, power; public int seed; }
    private struct Crescent { public float t, dur, x, y, deg, radius, thickness, from, swing, half, side, tilt; public int seed; }
    private struct Burn { public TreeObj tree; public int reuse; public float t, dur; }
    private struct Tongue { public float x, y, h, w, delay, lean; public int seed; }
    private struct Gush { public float t, dur, x, y, h, w, lean; public int seed; }
    private struct Scar { public TreeObj tree; public int reuse; public float t, dur, ax, ay, length, radius, bend; }
    private struct Trail { public bool bLive; public float life, width, last; public int seed, head, count; }
    private struct TrailPoint { public float t, ox, oy, ix, iy, s; }
    private struct Ghost { public float x, y, bx, by, t, ux, uy, life, width; public int n; }
    private struct Sweep { public float cx, cy, radius, th, arc, thickness, thin, flow, cool, lick, groundY; public int seed; }
    private struct Run { public int x0, x1, y; }
    private struct Orbit
    {
        public TreeObj tree;
        public int reuse;
        public float t, x, y;
        public float side;     // 도는 쪽(오른쪽으로 베면 1, 왼쪽이면 -1)
        public float tilt;     // 벨 때 도는 면이 기우는 각도(라디안)
        public float rise;     // 다 돈 뒤 베는 순간까지 걸리는 시간
        public float turned;   // 베는 순간까지 도는 각도
        public float sparkAt;  // 다음에 칼끝 불티를 낼 시각
        public int lead;       // 끝까지 남아 베는 장
        public int beat;       // 도는 동안 나무를 스친 횟수
        public int cuts;       // 지금까지 벤 줄 수
        public bool bEcho;     // 세 줄로 벤다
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
    private readonly Crescent[] crescents = new Crescent[RollCapacity];
    private readonly Burn[] burns = new Burn[BurnCapacity];
    private readonly Tongue[] tongues = new Tongue[BurnCapacity * TonguesPerBurn];
    private readonly Gush[] gushes = new Gush[GushCapacity];
    private readonly Scar[] scars = new Scar[ScarCapacity];
    private readonly Trail[] trails = new Trail[TrailCapacity];
    private readonly TrailPoint[] trailPoints = new TrailPoint[TrailCapacity * TrailPointCapacity];
    private readonly Sweep[] sweeps = new Sweep[SweepCapacity];
    private readonly Orbit[] orbits = new Orbit[OrbitCapacity];
    private readonly Run[][] runs = new Run[4][];
    private readonly int[] runCounts = new int[4];
    private readonly Color32[] levelColors = new Color32[5];
    private readonly AxeSlot[] slots;
    private readonly ShapeBatch front;
    private readonly ShapeBatch[] rows = new ShapeBatch[RowCapacity];
    private readonly int[] rowIds = new int[RowCapacity];
    private readonly PixelQuadBuffer particleBuffer;
    private readonly PixelPainter particlePainter;
    private readonly Mesh particleMesh;
    private readonly MeshRenderer particleRenderer;
    private readonly GameObject root;
    private readonly Material spinMaterial;
    private readonly Texture2D spinTexture;
    private readonly bool bEnabled;

    //상태 변수
    private float clock;
    private int particleCount;
    private int flashCount;
    private int impactCount;
    private int crescentCount;
    private int burnCount;
    private int gushCount;
    private int scarCount;
    private int sweepCount;
    private int orbitCount;
    private int rowCount;
    private int trailNext;
    private ulong particleHash;
    private int particleVertexCount = -1;
    private Vector2 vortexCenter;

    /// <summary>회오리를 타는 불씨에 더해지는 바깥 방향 속도(음수면 빨려 든다).</summary>
    public float VortexPull { get; set; }
    /// <summary>회오리를 타는 불씨가 도는 세기 배율.</summary>
    public float VortexSpin { get; set; } = 1f;
    public bool Enabled => bEnabled;

    public VFX_NGPlusAxeDance(NGPlusVfxSet _vfx, Transform _parent, NGPlusTreeRide _ride, int _axeCount)
    {
        ride = _ride;
        if (null == _vfx || null == _vfx.axeDanceFxMaterial || null == _vfx.axeDanceSpinMaterial || null == _vfx.axeDanceLightMaterial) return;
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

        particleBuffer = new PixelQuadBuffer(RunCapacity * 4, false);
        particlePainter = new PixelPainter();
        particleMesh = NewMesh("AxeDanceParticles");
        PixelQuadBuffer.ReserveMesh(particleMesh, RunCapacity * 4);
        particleMesh.bounds = new Bounds(Vector3.zero, new Vector3(2000f, 2000f, 10f));
        particleRenderer = NewRenderer("Particles", particleMesh, _vfx.axeDanceLightMaterial, layer, ParticleSortingOrder);

        front = NewShapeBatch("Shapes", _vfx.axeDanceFxMaterial, layer, ShapeSortingOrder, ShapeQuadCapacity);
        for (int i = 0; i < RowCapacity; i++) rows[i] = NewShapeBatch("Ribbon", _vfx.axeDanceFxMaterial, layer, 0, RowQuadCapacity);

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

    /// <summary>나아가는 방향(_deg)으로 세운 회전면의 두 축(화면, y 위).</summary>
    public static void SpinPlane(float _deg, out Vector2 _e1, out Vector2 _e2)
    {
        float dx = Mathf.Cos(_deg * Mathf.Deg2Rad);
        float dy = Mathf.Sin(_deg * Mathf.Deg2Rad);
        _e1 = new Vector2(dx * 0.97f, dy * 0.5f);
        _e2 = new Vector2(0f <= dy ? 0.38f : -0.38f, 0.88f);
    }

    /// <summary>_deg 방향 회전면에서 _spin만큼 돈 도끼의 자루→머리 축과 등→날 축. 어느 각도에서도 얇아지지 않게 벌려 준다.</summary>
    public static void SpinPose(float _deg, float _spin, out Vector2 _handle, out Vector2 _edge)
    {
        SpinPlane(_deg, out Vector2 e1, out Vector2 e2);
        float c = Mathf.Cos(_spin * Mathf.Deg2Rad);
        float n = Mathf.Sin(_spin * Mathf.Deg2Rad);
        _handle = c * e1 + n * e2;
        _edge = n * e1 - c * e2;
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
        for (int i = 0; i < RowCapacity; i++) Object.Destroy(rows[i].mesh);
        for (int i = 0; i < slots.Length; i++)
        {
            Object.Destroy(slots[i].mesh);
            Object.Destroy(slots[i].spin.mesh);
        }
        Object.Destroy(spinMaterial);
        Object.Destroy(spinTexture);
        if (null != root) Object.Destroy(root);
    }

    /// <summary>그리던 것을 모두 지운다.</summary>
    public void Clear()
    {
        particleCount = flashCount = impactCount = crescentCount = burnCount = gushCount = scarCount = sweepCount = orbitCount = 0;
        VortexPull = 0f;
        VortexSpin = 1f;
        for (int i = 0; i < TrailCapacity; i++) trails[i].bLive = false;
        if (false == bEnabled) return;

        particleRenderer.enabled = false;
        front.renderer.enabled = false;
        for (int i = 0; i < RowCapacity; i++) rows[i].renderer.enabled = false;
        for (int i = 0; i < slots.Length; i++)
        {
            AxeSlot slot = slots[i];
            slot.ghostHead = slot.ghostCount = 0;
            slot.bStarted = false;
            slot.renderer.enabled = false;
            slot.spin.renderer.enabled = false;
        }
    }

    /// <summary>_dt만큼 입자와 이펙트를 진행하고 메쉬를 다시 만든다.</summary>
    public void Tick(float _dt)
    {
        if (false == bEnabled) return;
        clock += _dt;
        Advance(_dt);
        DrawParticles();
        DrawAfterimages();
        rowCount = 0;
        DrawShapes();
        DrawRibbons();
        sweepCount = 0;
    }

    // // 도끼

    /// <summary>
    /// 도끼 한 자루의 이번 프레임 자리(그림 가운데, 픽셀)와 날 끝(픽셀). _bTrail이면 지나온 1픽셀마다 빛 조각을 남긴다.
    /// _life가 0이면 기본 수명이다.
    /// </summary>
    public void SetAxe(int _index, Vector2 _head, Vector2 _blade, bool _bTrail, float _life, float _width, int _sortingOrder, float _dt)
    {
        if (false == bEnabled || _index >= slots.Length) return;
        AxeSlot slot = slots[_index];
        slot.blade = _blade;
        slot.renderer.sortingOrder = _sortingOrder - 1;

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
                            t = clock, n = slot.serial, ux = dx / length, uy = dy / length, life = _life, width = _width,
                        };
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

    // // 입자

    public void Spark(float _x, float _y, float _vx, float _vy, float _life, int _kind, float _size, int _tone, float _sway = 0f, float _up = 34f, float _drag = 3.2f)
    {
        if (false == bEnabled || ParticleCapacity <= particleCount) return;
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
        Spark(_x, _y, _vx, _vy, 0f < _life ? _life : Range(0.35f, 0.75f), _kind, _size, _tone, _sway, _up, _drag);
        particles[particleCount - 1].floor = _floor;
        particles[particleCount - 1].bFloor = true;
    }

    /// <summary>도끼 날로 빨려 드는 점.</summary>
    public void Converge(float _x, float _y, int _axe, float _life, int _kind, float _size, int _tone)
    {
        if (false == bEnabled || ParticleCapacity <= particleCount) return;
        Spark(_x, _y, 0f, 0f, _life, _kind, _size, _tone);
        particles[particleCount - 1].target = (sbyte)_axe;
        particles[particleCount - 1].x0 = _x;
        particles[particleCount - 1].y0 = _y;
    }

    /// <summary>회오리의 가운데(땅, 픽셀).</summary>
    public void SetVortexCenter(Vector2 _center) => vortexCenter = _center;

    /// <summary>회오리를 타는 불씨. _gx,_gy는 땅 자리, _z는 높이, _spin은 도는 속도, _push는 바깥 속도(픽셀/초).</summary>
    public void Vortex(float _gx, float _gy, float _z, float _spin, float _push, float _rise, float _life, int _kind, float _size, int _tone)
    {
        if (false == bEnabled || ParticleCapacity <= particleCount) return;
        particles[particleCount++] = new Particle
        {
            x = _gx, y = _gy + _z, gx = _gx, gy = _gy, z = _z, spin = _spin, push = _push, rise = _rise,
            life = _life, kind = (byte)_kind, size = _size, tone = (byte)_tone, ph = Range(0f, 6.28f), target = -1, bVortex = true,
        };
    }

    private void Puff(float _x, float _y, float _vx, float _vy, float _size, float _life, float _delay = 0f)
    {
        if (ParticleCapacity <= particleCount) return;
        Spark(_x, _y, _vx, _vy, _life, KindPuff, _size, 0, 0f, 46f, 6f);
        particles[particleCount - 1].t = -_delay;
    }

    /// <summary>불덩이가 뭉게뭉게 튀어나와 작아진다. _bAimed면 _deg 쪽 부채꼴로.</summary>
    public void Blaze(float _x, float _y, int _count, float _speed, float _size, float _up, bool _bAimed = false, float _deg = 0f)
    {
        if (false == bEnabled) return;
        float aim = Mathf.Atan2(Mathf.Sin(_deg * Mathf.Deg2Rad) * 0.5f, Mathf.Cos(_deg * Mathf.Deg2Rad));
        for (int i = 0; i < _count; i++)
        {
            float a = true == _bAimed ? aim + (Value() + Value() - 1f) * 1.2f : Range(0f, Tau);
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

    /// <summary>굴러 베기: 초승달이 회전면을 따라 감기며 가늘어진다.</summary>
    public void Roll(float _x, float _y, float _deg, float _radius, float _thickness, float _duration, float _from = 100f, float _swing = 210f, float _delay = 0f, float _side = 1f, float _tilt = 0f)
    {
        if (false == bEnabled || RollCapacity <= crescentCount) return;
        crescents[crescentCount++] = new Crescent
        {
            t = -_delay, dur = _duration, x = _x, y = _y, deg = _deg, radius = _radius, thickness = _thickness,
            from = _from, swing = _swing, half = 1.3f, side = _side, tilt = _tilt, seed = Index(10000),
        };
    }

    /// <summary>맞은 나무가 잠깐 타오른다. 불꽃은 나무와 함께 들리고 흔들린다.</summary>
    public void AddBurn(TreeObj _tree, float _duration, float _power)
    {
        if (false == bEnabled || null == _tree || BurnCapacity <= burnCount) return;
        int at = burnCount++;
        burns[at] = new Burn { tree = _tree, reuse = _tree.ReuseCount, dur = _duration };
        int seed = (int)(_tree.transform.position.x * 7f + clock);
        for (int i = 0; i < TonguesPerBurn; i++)
        {
            float a = i / (TonguesPerBurn - 1f);
            tongues[at * TonguesPerBurn + i] = new Tongue
            {
                x = Mathf.Lerp(-11f, 11f, Hash(i, seed)) * (1f - a * 0.45f),
                y = Mathf.Lerp(8f, 40f, a) + Range(-3f, 3f),
                h = Range(11f, 18f) * _power,
                w = Range(2.6f, 4.2f) * _power,
                delay = a * 0.09f + Range(0f, 0.03f),
                seed = Index(10000),
                lean = Range(-0.25f, 0.25f),
            };
        }
    }

    /// <summary>뿌리에서 솟는 불길.</summary>
    public void AddGush(float _x, float _y, float _height, float _width, float _duration)
    {
        if (false == bEnabled || GushCapacity <= gushCount) return;
        gushes[gushCount++] = new Gush { x = _x, y = _y, h = _height, w = _width, dur = _duration, seed = Index(10000), lean = Range(-0.18f, 0.18f) };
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

    /// <summary>맞은 나무의 반응: 섬광 → 되받아 베는 자국 → 불덩이와 불똥 → 튀며 타오름.</summary>
    public void HitFx(TreeObj _tree, float _deg, float _power)
    {
        if (null == _tree) return;
        float cos = Mathf.Cos(_deg * Mathf.Deg2Rad);
        ride.Push(_tree, (0f <= cos ? 1f : -1f) * (130f + 150f * Mathf.Abs(cos)) * _power);
        ride.Hop(_tree, 125f * _power);
        if (false == bEnabled) return;

        Vector2 ground = (Vector2)_tree.transform.position * Ppu;
        float x = ground.x;
        float y = ground.y + 21f + ride.HeightOf(_tree);
        AddFlash(x, y, 6.5f * _power, 0.075f);
        Roll(x, y, _deg + Sign() * Range(55f, 100f), 29f * _power, 16f * _power, 0.25f, Range(0f, 360f), 250f, 0.055f, Sign(), Range(-0.25f, 0.25f));
        Blaze(x, y, Mathf.RoundToInt(8f * _power), 250f * _power, 5f * _power, 60f, true, _deg);
        Chips(x, y, _deg, Mathf.RoundToInt(13f * _power), 290f * _power, 3f, ground.y);
        Glitter(x, y + 4f, Mathf.RoundToInt(9f * _power), 15f, 22f);
        AddBurn(_tree, 0.62f, _power);
    }

    // // 회전 베기

    /// <summary>
    /// 도끼가 닿은 나무를 초승달 세 장이 돌다가 멈추지 않고 그대로 벤다. 베는 순간은 CutDelay초 뒤다.
    /// _variant: 0 한 장으로, 1 세 줄로, 2 비스듬히 한 장으로, 3 비스듬히 세 줄로.
    /// </summary>
    public void SpinCut(TreeObj _tree, float _deg, int _variant)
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

        if (OrbitCapacity <= orbitCount) return;
        float side = 0f <= dx ? 1f : -1f;
        float left = LeadTurn(side, out int lead);
        orbits[orbitCount++] = new Orbit
        {
            tree = _tree, reuse = _tree.ReuseCount, x = ground.x, y = ground.y + 20f, side = side,
            tilt = 2 <= _variant ? 0.5f : 0f, bEcho = 0 != _variant % 2, lead = lead,
            rise = RiseTime(left), turned = OrbitTurn + left, sparkAt = OrbitTime,
        };
    }

    /// <summary>도끼가 뚫고 지나가며 스친 나무: 작은 베기 하나와 불티.</summary>
    public void Graze(TreeObj _tree, float _deg)
    {
        if (false == bEnabled || null == _tree) return;
        Vector2 ground = (Vector2)_tree.transform.position * Ppu;
        Impact(_tree, _deg, 0.35f);
        AddFlash(ground.x, ground.y + 21f, 3.5f, 0.05f);
        Roll(ground.x, ground.y + 21f, _deg, 25f, 14f, 0.22f);
        Chips(ground.x, ground.y + 21f, _deg, 6, 260f, 2.6f, ground.y);
        ride.Jolt(_tree, new Vector2(Mathf.Cos(_deg * Mathf.Deg2Rad) * 3.5f, Mathf.Sin(_deg * Mathf.Deg2Rad) * 1.6f));
    }

    /// <summary>SpinCut을 부르고 나서 나무를 크게 베는 순간까지 걸리는 시간(초). 베는 쪽에 따라 조금 다르다.</summary>
    public static float CutDelay(float _deg)
    {
        return OrbitTime + RiseTime(LeadTurn(0f <= Mathf.Cos(_deg * Mathf.Deg2Rad) ? 1f : -1f, out _));
    }

    private static float RiseTime(float _left) => _left / ((OrbitSpeed + OrbitCutSpeed) * 0.5f);

    // 다 돈 뒤 나무 앞(화면 아래쪽)에 가장 먼저 오는 장과, 거기까지 더 돌 각도
    private static float LeadTurn(float _side, out int _lead)
    {
        _lead = 0;
        float best = float.MaxValue;
        for (int i = 0; i < OrbitBlades; i++)
        {
            float left = Mathf.Repeat(_side * (Mathf.PI * 0.5f - i * OrbitThird) - OrbitTurn, Tau);
            if (OrbitLeadMin > left) left += Tau;
            if (best <= left) continue;
            best = left;
            _lead = i;
        }
        return best;
    }

    // 시작하고 _s초 뒤까지 돈 각도
    private static float OrbitAngle(in Orbit _o, float _s)
    {
        if (OrbitTime > _s) return OrbitStartSpeed * _s + (OrbitSpeed - OrbitStartSpeed) / (2f * OrbitTime) * _s * _s;
        float u = _s - OrbitTime;
        if (_o.rise > u) return OrbitTurn + OrbitSpeed * u + (OrbitCutSpeed - OrbitSpeed) / (2f * _o.rise) * u * u;
        float left = 1f - Mathf.Clamp01((u - _o.rise) / OrbitFade);
        return _o.turned + OrbitCutSpeed * OrbitFade / (OrbitFadePower + 1f) * (1f - Mathf.Pow(left, OrbitFadePower + 1f));
    }

    private static float OrbitRadius(in Orbit _o, float _s)
    {
        float open = 1f - Mathf.Min(1f, _s / 0.1f);
        float radius = 0f < open ? Mathf.Lerp(10f, 47f, 1f - open * open * open) : Mathf.Lerp(47f, 38f, Ease((_s - 0.1f) / (OrbitTime - 0.1f)));
        return radius + 18f * Ease((_s - OrbitTime + 0.02f) / (_o.rise + 0.12f));
    }

    private static float OrbitTilt(in Orbit _o, float _s) => _o.side * _o.tilt * Ease((_s - OrbitTime + 0.04f) / (_o.rise + 0.06f));

    // 번쩍임은 본편 피격(0.15초)보다 짧아야 베는 순간이 하얗게 덮이지 않는다
    private static void FlashTree(TreeObj _tree, int _reuse, float _seconds)
    {
        if (true == IsPresent(_tree, _reuse) && null != _tree.treeVisualComponent) _tree.treeVisualComponent.PlayTintFlash(Color.white, _seconds);
    }

    // 도는 동안의 스침, 베는 순간, 칼끝에서 떨어지는 불티
    private void StepOrbit(ref Orbit _o)
    {
        float hit = OrbitTime + _o.rise;
        if (hit - 0.03f > _o.t)
        {
            int beat = Mathf.FloorToInt((OrbitAngle(in _o, _o.t) + 0.2f) / OrbitThird);
            if (_o.beat < beat)
            {
                _o.beat = beat;
                float way = 0 != beat % 2 ? 1f : -1f;
                if (true == IsPresent(_o.tree, _o.reuse))
                {
                    ride.Jolt(_o.tree, new Vector2(way * (3f + beat * 0.45f), 0f));
                    ride.Push(_o.tree, way * (75f + beat * 15f));
                    if (0f < way && OrbitTime > _o.t) FlashTree(_o.tree, _o.reuse, 0.032f);
                }
                for (int i = 0; i < 3; i++)
                {
                    Spark(_o.x + _o.side * Range(6f, 20f), _o.y + Range(-10f, 4f), _o.side * Range(90f, 230f), Range(-10f, 90f), Range(0.2f, 0.4f),
                        Value() < 0.6f ? KindDiamond : KindStreak, Range(1.4f, 2.5f), Index(3), 0f, -430f, 3f);
                }
            }
        }

        int count = true == _o.bEcho ? 3 : 1;
        while (_o.cuts < count && hit + _o.cuts * OrbitEchoGap <= _o.t)
        {
            CutTree(in _o, _o.cuts);
            _o.cuts++;
        }

        float end = Mathf.Min(_o.t, hit + OrbitFade * 0.6f);
        if (_o.sparkAt > end) return;
        float angle = _o.side * (_o.side * _o.lead * OrbitThird + OrbitAngle(in _o, _o.t));
        float radius = OrbitRadius(in _o, _o.t);
        float tilt = OrbitTilt(in _o, _o.t);
        float c = Mathf.Cos(tilt);
        float s = Mathf.Sin(tilt);
        float px = Mathf.Cos(angle) * radius * 1.02f;
        float py = Mathf.Sin(angle) * radius * 0.67f;
        int each = 0.5f < Ease((_o.t - OrbitTime) / _o.rise) ? 2 : 1;
        while (_o.sparkAt <= end)
        {
            _o.sparkAt += 1f / 60f;
            float vx = -Mathf.Sin(angle) * _o.side * Range(60f, 170f);
            float vy = Mathf.Cos(angle) * _o.side * Range(40f, 110f) - 20f;
            for (int i = 0; i < each; i++)
            {
                Spark(_o.x + px * c - py * s + Range(-3f, 3f), _o.y - (px * s + py * c) + Range(-3f, 3f), vx * c - vy * s, -(vx * s + vy * c),
                    Range(0.25f, 0.6f), 0 != i ? KindStreak : KindDiamond, Range(1.5f, 2.8f), Index(3), 0f, -430f, 2.6f);
            }
        }
    }

    // 나무를 크게 베는 순간. 세 줄 베기면 두 번째·세 번째 줄이 작게 뒤따른다.
    private void CutTree(in Orbit _o, int _line)
    {
        float power = 0 == _line ? 1.6f : 1 == _line ? 0.7f : 0.9f;
        float height = 0 == _line ? 0f : 1 == _line ? 17f : -14f;
        if (true == IsPresent(_o.tree, _o.reuse))
        {
            FlashTree(_o.tree, _o.reuse, 0.045f);
            ride.Jolt(_o.tree, new Vector2(-_o.side * 6f * power, 0f));
            // 미는 힘은 첫 줄에만 준다. 줄마다 더하면 나무 그림이 본편의 화면 밖 판정 범위(좌우 1.5)를 넘게 기운다
            if (0 == _line) ride.SetPush(_o.tree, -_o.side * 230f * power);
            // 연달아 베여도 정해진 높이까지만 튄다. 이미 그보다 높이 떠 있으면(액티브) 건드리지 않는다
            float room = OrbitHopHeight - ride.HeightOf(_o.tree);
            if (0f < room) ride.SetSpeed(_o.tree, Mathf.Min((0f < _o.tilt ? 170f : 130f) * power, Mathf.Sqrt(2f * OrbitGravity * room)));
            if (0 == _line) AddBurn(_o.tree, 0.45f, 0.7f);
        }

        AddFlash(_o.x, _o.y + height, 0 == _line ? 6f : 4f, 0.045f);
        float c = Mathf.Cos(_o.side * _o.tilt);
        float s = Mathf.Sin(_o.side * _o.tilt);
        int count = Mathf.RoundToInt(15f * power);
        for (int i = 0; i < count; i++)
        {
            float v = Range(140f, 380f) * power;
            float spread = Range(-0.42f, 0.42f);
            float ux = -_o.side * Mathf.Cos(spread);
            float uy = Mathf.Sin(spread);
            Spark(_o.x + Range(-6f, 6f), _o.y + height + Range(-6f, 6f), (ux * c - uy * s) * v, -(ux * s + uy * c) * v, Range(0.22f, 0.55f),
                Value() < 0.65f ? KindDiamond : KindStreak, Range(1.6f, 3.2f), Index(3), 0f, -430f, 3.2f);
        }
    }

    // // 날이 쓸고 간 면

    /// <summary>날이 지나간 면 하나를 연다. _life초 지난 자리부터 사라진다. 돌려준 번호로 점을 더한다.</summary>
    public int OpenTrail(float _life, float _width)
    {
        if (false == bEnabled) return -1;
        trailNext = (trailNext + 1) % TrailCapacity;
        trails[trailNext] = new Trail { bLive = true, life = _life, width = _width, last = clock, seed = Index(100000) };
        return trailNext;
    }

    /// <summary>_age초 전에 날 바깥(_outer)과 안쪽(_inner)이 있던 자리를 잇는다(픽셀).</summary>
    public void AddTrailPoint(int _trail, float _age, Vector2 _outer, Vector2 _inner)
    {
        if (0 > _trail || false == trails[_trail].bLive) return;
        ref Trail trail = ref trails[_trail];
        float s = 0f;
        if (0 < trail.count)
        {
            TrailPoint before = trailPoints[_trail * TrailPointCapacity + (trail.head + trail.count - 1) % TrailPointCapacity];
            float dx = _outer.x - before.ox;
            float dy = _outer.y - before.oy;
            s = before.s + Mathf.Sqrt(dx * dx + dy * dy);
        }

        int at = (trail.head + trail.count) % TrailPointCapacity;
        if (TrailPointCapacity == trail.count) trail.head = (trail.head + 1) % TrailPointCapacity;
        else trail.count++;
        trail.last = clock - _age;
        trailPoints[_trail * TrailPointCapacity + at] = new TrailPoint { t = clock - _age, ox = _outer.x, oy = _outer.y, ix = _inner.x, iy = _inner.y, s = s };
    }

    /// <summary>
    /// 이번 프레임의 회오리 띠 한 자락. (_cx,_cy)는 띠의 가운데(떠 있는 높이 포함), _groundY는 땅 가운데 높이(픽셀), _th는 머리 각도, _arc는 길이(도).
    /// </summary>
    public void AddSweep(float _cx, float _cy, float _groundY, float _radius, float _th, float _arc, float _thickness, float _thin, float _flow, int _seed, float _cool, float _lick)
    {
        if (false == bEnabled || SweepCapacity <= sweepCount || 1f <= _thin || 1f > _thickness || 4f > _arc) return;
        sweeps[sweepCount++] = new Sweep
        {
            cx = _cx, cy = _cy, groundY = _groundY, radius = _radius, th = _th, arc = _arc, thickness = _thickness,
            thin = _thin, flow = _flow, seed = _seed, cool = _cool, lick = _lick,
        };
    }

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

            if (true == p.bVortex)
            {
                AdvanceVortex(ref p, _dt);
                continue;
            }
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
        // 겹치는 순서가 바뀌지 않게 앞에서부터 당겨 담는다
        int live = 0;
        for (int i = 0; i < crescentCount; i++)
        {
            crescents[i].t += _dt;
            if (crescents[i].t < crescents[i].dur) crescents[live++] = crescents[i];
        }
        crescentCount = live;
        for (int i = burnCount - 1; 0 <= i; i--)
        {
            burns[i].t += _dt;
            if (burns[i].t < burns[i].dur && true == IsPresent(burns[i].tree, burns[i].reuse)) continue;
            int last = --burnCount;
            if (i == last) continue;
            burns[i] = burns[last];
            System.Array.Copy(tongues, last * TonguesPerBurn, tongues, i * TonguesPerBurn, TonguesPerBurn);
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
        live = 0;
        for (int i = 0; i < orbitCount; i++)
        {
            orbits[i].t += _dt;
            StepOrbit(ref orbits[i]);
            if (orbits[i].t < OrbitTime + orbits[i].rise + OrbitFade + 0.05f) orbits[live++] = orbits[i];
        }
        orbitCount = live;
        for (int i = 0; i < TrailCapacity; i++)
        {
            if (true == trails[i].bLive && clock - trails[i].last > trails[i].life + 0.06f) trails[i].bLive = false;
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

    private void AdvanceVortex(ref Particle _p, float _dt)
    {
        float dx = _p.gx - vortexCenter.x;
        float dy = (_p.gy - vortexCenter.y) * 2f;
        float r = Mathf.Max(6f, Mathf.Sqrt(dx * dx + dy * dy));
        float px = dx / r;
        float py = dy / r;
        _p.spin *= Mathf.Exp(-1.5f * _dt);
        float w = _p.spin * VortexSpin;
        float push = _p.push + VortexPull * Mathf.Min(1f, r / 70f);
        float vx = -py * w + px * push;
        float vy = (px * w + py * push) * 0.5f;
        _p.gx += vx * _dt;
        _p.gy += vy * _dt;
        _p.rise += 26f * _dt;
        _p.z += _p.rise * _dt;
        _p.vx = vx * 0.5f;
        _p.vy = (vy + _p.rise) * 0.5f;
        _p.x = _p.gx;
        _p.y = _p.gy + _p.z;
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
        else if (KindDiamond == _p.kind)
        {
            Diamond(x, y, Mathf.RoundToInt(size * 0.8f), level);
        }
        else if (KindCross == _p.kind)
        {
            int r = Mathf.Min(2, Mathf.RoundToInt(size * 1.1f * (0.65f + 0.35f * Mathf.Sin(_p.t * 30f + _p.ph))));
            AddRun(level, x, x, y);
            int arm = Mathf.Max(1, level - 1);
            for (int i = 1; i <= r; i++)
            {
                AddRun(arm, x + i, x + i, y);
                AddRun(arm, x - i, x - i, y);
                AddRun(arm, x, x, y + i);
                AddRun(arm, x, x, y - i);
            }
        }
        else
        {
            if (1.35f < size)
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

    // // 빛 잔상

    private void DrawAfterimages()
    {
        for (int axe = 0; axe < slots.Length; axe++)
        {
            AxeSlot slot = slots[axe];
            slot.painter.Begin(slot.buffer, Matrix4x4.identity, 0f);
            int id = axe * 13;

            // 날이 그은 빛: 9칸짜리 토막마다 제자리에서 양 끝과 두께가 함께 줄어든다(오래된 것부터 찍어 새 빛이 위에 온다)
            for (int i = 0; i < slot.ghostCount; i++)
            {
                ref Ghost p = ref slot.ghosts[(slot.ghostHead + i) % GhostCapacity];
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
                if (0 != p.n % 12) continue;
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

    // // 셰이더 모양(불꽃 혀, 날이 쓸고 간 면, 초승달)

    private void DrawShapes()
    {
        front.count = 0;

        for (int i = 0; i < burnCount; i++)
        {
            ref Burn burn = ref burns[i];
            Vector2 ground = (Vector2)burn.tree.transform.position * Ppu;
            float height = ride.HeightOf(burn.tree);
            for (int j = 0; j < TonguesPerBurn; j++)
            {
                ref Tongue q = ref tongues[i * TonguesPerBurn + j];
                float k = (burn.t - q.delay) / (burn.dur - 0.12f);
                if (0f >= k || 1f <= k) continue;
                AddTongue(ground.x + q.x + ride.ShiftOf(burn.tree, q.y), ground.y + height + q.y, q.h, q.w, k, burn.t, q.seed, q.lean, 0f);
            }
        }
        for (int i = 0; i < gushCount; i++)
        {
            ref Gush gush = ref gushes[i];
            AddTongue(gush.x, gush.y, gush.h, gush.w, gush.t / gush.dur, gush.t, gush.seed, gush.lean, 1f);
        }
        for (int i = 0; i < TrailCapacity; i++)
        {
            // 먼저 연 것부터 그린다
            int at = (trailNext + 1 + i) % TrailCapacity;
            if (true == trails[at].bLive) AddSwath(at);
        }
        for (int i = 0; i < crescentCount; i++)
        {
            if (0f <= crescents[i].t) AddCrescent(in crescents[i]);
        }
        for (int i = 0; i < orbitCount; i++) AddOrbit(in orbits[i]);

        Upload(front);
    }

    private void AddTongue(float _x, float _y, float _height, float _width, float _k, float _t, int _seed, float _lean, float _variant)
    {
        float reach = _width + Mathf.Abs(_lean) * _height * 1.2f + _height * 0.08f + 2f;
        Vector4 d0 = new Vector4(Mathf.Floor(_x), Mathf.Floor(_y), _width, _height);
        Vector4 d1 = new Vector4(_k, _t, _seed, _lean);
        Vector4 d2 = new Vector4(_variant, 0f, 0f, 0f);
        Vector4 d3 = new Vector4(ShapeTongue, 0f, 0f, 0f);
        float x0 = _x - reach;
        float x1 = _x + reach;
        float y0 = _y - 5f;
        float y1 = _y + _height * 1.25f + 2f;
        if (front.vertices.Length < front.count + 4) return;
        AddVertex(front, x0, y0, d0, d1, d2, d3);
        AddVertex(front, x0, y1, d0, d1, d2, d3);
        AddVertex(front, x1, y1, d0, d1, d2, d3);
        AddVertex(front, x1, y0, d0, d1, d2, d3);
    }

    private void AddSwath(int _index)
    {
        ref Trail trail = ref trails[_index];
        Vector4 d1 = new Vector4(trail.width, trail.seed, 0f, 0f);
        Vector4 d3 = new Vector4(ShapeSwath, 0f, 0f, 0f);
        for (int n = 1; n < trail.count; n++)
        {
            TrailPoint q = trailPoints[_index * TrailPointCapacity + (trail.head + n - 1) % TrailPointCapacity];
            TrailPoint p = trailPoints[_index * TrailPointCapacity + (trail.head + n) % TrailPointCapacity];
            float age = (clock - p.t) / trail.life;
            if (1f <= age) continue;
            if (front.vertices.Length < front.count + 4) return;

            float before = Mathf.Max(0f, (clock - q.t) / trail.life);
            age = Mathf.Max(0f, age);
            float lenQ = Mathf.Sqrt((q.ix - q.ox) * (q.ix - q.ox) + (q.iy - q.oy) * (q.iy - q.oy));
            float lenP = Mathf.Sqrt((p.ix - p.ox) * (p.ix - p.ox) + (p.iy - p.oy) * (p.iy - p.oy));
            // 안쪽 끝은 두께 흔들림이 넘칠 수 있어 1.2배까지 넉넉히 편다
            AddVertex(front, q.ox, q.oy, new Vector4(0f, q.s, before, lenQ), d1, default, d3);
            AddVertex(front, q.ox + (q.ix - q.ox) * 1.2f, q.oy + (q.iy - q.oy) * 1.2f, new Vector4(lenQ * 1.2f, q.s, before, lenQ), d1, default, d3);
            AddVertex(front, p.ox + (p.ix - p.ox) * 1.2f, p.oy + (p.iy - p.oy) * 1.2f, new Vector4(lenP * 1.2f, p.s, age, lenP), d1, default, d3);
            AddVertex(front, p.ox, p.oy, new Vector4(0f, p.s, age, lenP), d1, default, d3);
        }
    }

    private void AddCrescent(in Crescent _c)
    {
        float k = _c.t / _c.dur;
        float one = 1f - Mathf.Min(1f, k * 1.25f);
        float q = (_c.from - _c.side * _c.swing * (1f - one * one * one)) * Mathf.Deg2Rad;
        float cos = Mathf.Cos(q);
        float sin = Mathf.Sin(q);
        float dx = Mathf.Cos(_c.deg * Mathf.Deg2Rad);
        float dy = Mathf.Sin(_c.deg * Mathf.Deg2Rad);
        Vector2 e1 = new Vector2(dx * 0.97f, dy * 0.5f);
        Vector2 e2 = new Vector2((0f <= dy ? 0.38f : -0.38f) + _c.tilt, 0.88f);
        Vector2 a = cos * e1 + sin * e2;
        Vector2 b = _c.side * (-sin * e1 + cos * e2);
        float thickness = _c.thickness * Mathf.Min(1f, 0.5f + k * 6f);
        float thin = Mathf.Clamp01((k - 0.35f) / 0.68f);
        if (0.02f > Mathf.Abs(a.x * b.y - a.y * b.x) || 1f <= thin || 0.6f > thickness) return;

        Vector4 d0 = new Vector4(_c.x, _c.y, _c.radius, _c.half);
        Vector4 d1 = new Vector4(a.x, a.y, b.x, b.y);
        Vector4 d2 = new Vector4(thickness, thin, _c.t * 12f, 0.38f);
        Vector4 d3 = new Vector4(ShapeCrescent, _c.seed, 0f, 0f);
        const int Segments = 10;
        float outer = _c.radius + 4f;
        float inner = Mathf.Max(0f, _c.radius - thickness - 4f);
        float beforeCos = Mathf.Cos(-_c.half);
        float beforeSin = Mathf.Sin(-_c.half);
        for (int i = 1; i <= Segments; i++)
        {
            float t = -_c.half + 2f * _c.half * i / Segments;
            float c = Mathf.Cos(t);
            float s = Mathf.Sin(t);
            if (front.vertices.Length < front.count + 4) return;
            float ax = a.x * beforeCos + b.x * beforeSin;
            float ay = a.y * beforeCos + b.y * beforeSin;
            float bx = a.x * c + b.x * s;
            float by = a.y * c + b.y * s;
            AddVertex(front, _c.x + ax * inner, _c.y + ay * inner, d0, d1, d2, d3);
            AddVertex(front, _c.x + ax * outer, _c.y + ay * outer, d0, d1, d2, d3);
            AddVertex(front, _c.x + bx * outer, _c.y + by * outer, d0, d1, d2, d3);
            AddVertex(front, _c.x + bx * inner, _c.y + by * inner, d0, d1, d2, d3);
            beforeCos = c;
            beforeSin = s;
        }
    }

    // 나무를 도는 초승달 세 장과 잔상. 나무 뒤를 지나는 것은 나무 바로 뒤 줄에, 앞을 지나는 것은 맨 앞에 담는다.
    private void AddOrbit(in Orbit _o)
    {
        float gap = Mathf.Lerp(0.021f, 0.0125f, Ease((_o.t - OrbitTime) / _o.rise));
        ShapeBatch behind = Row(Mathf.FloorToInt((_o.y - 20f) / Ppu / RowHeight) + 1);
        for (int i = 0; i < OrbitBlades; i++)
        {
            for (int j = OrbitGhosts; 0 <= j; j--)
            {
                float s = _o.t - j * gap;
                if (0f <= s) AddOrbitBlade(in _o, i, j, s, behind);
            }
        }
    }

    // 세로 값은 계산하는 동안 아래가 +다(각도 90도가 나무 앞).
    private void AddOrbitBlade(in Orbit _o, int _blade, int _ghost, float _s, ShapeBatch _behind)
    {
        float hit = OrbitTime + _o.rise;
        float gatherFrom = OrbitTime - OrbitGather;
        float after = Mathf.Clamp01((_s - hit) / OrbitFade);
        float late = _s - OrbitTime;
        float height = (_blade - 1) * 11f;
        float behindBy = 0f;
        float scale;
        if (_o.lead == _blade)
        {
            height *= 1f - Ease((_s - gatherFrom) / (hit - gatherFrom));
            scale = true == _o.bEcho
                ? 1f + 0.75f * Ease(late / _o.rise)
                : 1f + 0.4f * Ease((late - _o.rise * 0.35f) / 0.09f) + 0.6f * Ease((late - _o.rise * 0.7f) / 0.09f);
        }
        else
        {
            // 나머지 두 장은 앞장을 따라붙는다. 세 줄 베기면 바짝 붙어 위아래로 벌어지고, 아니면 겹쳐지며 하나가 된다.
            behindBy = Mathf.Repeat(_o.side * (_o.lead - _blade) * OrbitThird, Tau);
            int order = Mathf.PI > behindBy ? 1 : 2;
            float gatherTo = true == _o.bEcho ? hit + 0.02f : OrbitTime + _o.rise * (1 == order ? 0.6f : 0.95f);
            float e = Ease((_s - gatherFrom) / (gatherTo - gatherFrom));
            if (false == _o.bEcho && 1f <= e) return;
            behindBy = Mathf.Lerp(behindBy, true == _o.bEcho ? 0.4f * order : 0f, e);
            height = Mathf.Lerp(height, true == _o.bEcho ? (1 == order ? -19f : 17f) : 0f, e);
            scale = true == _o.bEcho ? Mathf.Lerp(1f, 1 == order ? 1.1f : 0.9f, e) : 1f;
        }
        scale *= 1f - Mathf.Pow(Mathf.Clamp01((after - 0.26f) / 0.64f), 1.2f);
        if (0.05f >= scale) return;

        float angle = _o.lead * OrbitThird + _o.side * (OrbitAngle(in _o, _s) - behindBy);
        float radius = OrbitRadius(in _o, _s);
        float length = 1.95f + 0.8f * Ease(late / (_o.rise + 0.03f)) - 1.5f * Ease((after - 0.35f) / 0.6f);
        float hot = 0.3f * Ease(late / _o.rise) * (1f - after * 1.6f);
        float tilt = OrbitTilt(in _o, _s);
        float c = Mathf.Cos(tilt);
        float n = Mathf.Sin(tilt);
        float depth = Mathf.Sin(angle);
        bool bBehind = 0f > depth;
        ShapeBatch batch = true == bBehind ? _behind : front;
        if (null == batch || batch.vertices.Length < batch.count + OrbitSegments * 4) return;

        float bladeRadius = radius * 0.74f;
        float thickness = (12f + 8f * Mathf.Clamp01(_s / (OrbitTime * 0.9f))) * (1f - _ghost * 0.13f) * scale;
        float px = Mathf.Cos(angle) * radius * 0.3f;
        float py = height + depth * radius * (0.2f - 0.06f * OrbitFlat);
        float x = _o.x + px * c - py * n;
        float y = _o.y - (px * n + py * c);
        float head = angle + _o.side * length * 0.5f;
        float heat = 0 < _ghost ? -0.17f * _ghost + hot * 0.5f : (true == bBehind ? 0f : 0.26f) + hot;

        Vector4 d0 = new Vector4(x, y, bladeRadius, thickness);
        Vector4 d1 = new Vector4(head, length, _ghost * 0.15f, heat);
        Vector4 d2 = new Vector4(c, n, _o.side, 0f);
        Vector4 d3 = new Vector4(ShapeOrbit, _blade * 7f, 0f, 0f);
        // 칸이 잘리지 않게 조금 넉넉히 감싼다. 안쪽은 꼬리가 말려 드는 만큼(0.2)과 두께 흔들림(1.16배)까지 덮는다.
        const float Pad = 0.05f;
        float step = (length + Pad * 2f) / OrbitSegments;
        float outer = (bladeRadius + 3f) / Mathf.Cos(step * 0.5f);
        float inner = Mathf.Max(-2f, bladeRadius * 0.8f - thickness * 1.2f - 3f);
        float t = head + _o.side * Pad;
        float ex = Mathf.Cos(t);
        float ey = Mathf.Sin(t) * OrbitFlat;
        float beforeX = ex * c - ey * n;
        float beforeY = -(ex * n + ey * c);
        for (int i = 1; i <= OrbitSegments; i++)
        {
            t = head + _o.side * (Pad - step * i);
            ex = Mathf.Cos(t);
            ey = Mathf.Sin(t) * OrbitFlat;
            float nowX = ex * c - ey * n;
            float nowY = -(ex * n + ey * c);
            AddVertex(batch, x + beforeX * inner, y + beforeY * inner, d0, d1, d2, d3);
            AddVertex(batch, x + beforeX * outer, y + beforeY * outer, d0, d1, d2, d3);
            AddVertex(batch, x + nowX * outer, y + nowY * outer, d0, d1, d2, d3);
            AddVertex(batch, x + nowX * inner, y + nowY * inner, d0, d1, d2, d3);
            beforeX = nowX;
            beforeY = nowY;
        }
    }

    // // 회오리 띠

    private void DrawRibbons()
    {
        for (int i = 0; i < sweepCount; i++)
        {
            ref Sweep w = ref sweeps[i];
            Vector4 d0 = new Vector4(w.cx, w.cy, w.radius, w.th);
            Vector4 d1 = new Vector4(w.arc, w.thickness, w.thin, w.flow);
            Vector4 d2 = new Vector4(w.seed, w.cool, w.lick, 0f);
            Vector4 d3 = new Vector4(ShapeSweep, 0f, 0f, 0f);
            float step = w.arc / SweepSegments;
            // 현이 호 안쪽을 지나므로 바깥 반지름은 그만큼 넓힌다
            float outer = (w.radius + 1.5f) / Mathf.Cos(step * 0.5f * Mathf.Deg2Rad);
            float inner = Mathf.Max(0f, w.radius - w.thickness * 1.8f - 1.5f);
            float middle = w.radius - w.thickness * 0.5f;
            for (int s = 0; s < SweepSegments; s++)
            {
                float a0 = (w.th - step * s) * Mathf.Deg2Rad;
                float a1 = (w.th - step * (s + 1)) * Mathf.Deg2Rad;
                float ground = w.groundY + Mathf.Sin((a0 + a1) * 0.5f) * middle * 0.5f;
                ShapeBatch batch = Row(Mathf.FloorToInt((ground - SweepFrontMargin) / Ppu / RowHeight));
                if (null == batch || batch.vertices.Length < batch.count + 4) continue;

                float c0 = Mathf.Cos(a0);
                float s0 = Mathf.Sin(a0) * 0.5f;
                float c1 = Mathf.Cos(a1);
                float s1 = Mathf.Sin(a1) * 0.5f;
                AddVertex(batch, w.cx + c0 * inner, w.cy + s0 * inner, d0, d1, d2, d3);
                AddVertex(batch, w.cx + c0 * outer, w.cy + s0 * outer, d0, d1, d2, d3);
                AddVertex(batch, w.cx + c1 * outer, w.cy + s1 * outer, d0, d1, d2, d3);
                AddVertex(batch, w.cx + c1 * inner, w.cy + s1 * inner, d0, d1, d2, d3);
            }
        }

        for (int i = 0; i < RowCapacity; i++)
        {
            if (i < rowCount) Upload(rows[i]);
            else rows[i].renderer.enabled = false;
        }
    }

    // 땅 높이 줄 하나의 메쉬. 정렬값은 그 줄 가운데에 선 나무와 같다.
    private ShapeBatch Row(int _row)
    {
        for (int i = 0; i < rowCount; i++)
        {
            if (rowIds[i] == _row) return rows[i];
        }
        if (RowCapacity <= rowCount) return null;

        ShapeBatch batch = rows[rowCount];
        rowIds[rowCount++] = _row;
        batch.count = 0;
        batch.renderer.sortingOrder = -Mathf.RoundToInt((_row + 0.5f) * RowHeight * 100f);
        return batch;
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
    private static float Ease(float _t)
    {
        _t = Mathf.Clamp01(_t);
        return _t * _t * (3f - 2f * _t);
    }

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
    private float Sign() => random.NextDouble() < 0.5 ? 1f : -1f;
}
