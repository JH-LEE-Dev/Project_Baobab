using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// [새 게임+ 전용] 4스테이지 전리품 "운석"의 그림. 판정과 지진은 NGPlusMeteorSystem이 맡고, 여기서는 넘겨받은 시각대로 그리기만 한다.
///
///  - 낙하: 불타는 바위가 비스듬히 떨어지고 재 연기가 길게 남는다. 땅 그림자가 착탄 지점으로 다가가며 커지고 짙어진다.
///  - 충돌: 밑동이 땅에 닿은 채 아주 잠깐 버티고(그림의 시계만 늦춘다 - 게임 시간은 그대로) 그 아래에서 흰빛이 새어 나오다 터진다.
///  - 폭발: 불줄기가 제각각 뻗고, 한껏 넘치게 부풀었다 가라앉는다. 불빛이 둘레의 땅과 나무를 비춘다. 불덩이들이 저마다 다른 때에 부풀고 식어 재 연기로 솟는다. 떨어지던 쪽으로 더 멀리 밀려 나가고 불붙은 돌과 흙이 튄다.
///  - 땅: 불먼지가 나무 사이를 굴러 폭발 범위 끝까지 밀려 나가고, 그을린 자국의 잉걸이 서서히 꺼진다.
///
/// 층: 그림자는 다른 그림자와 같은 층, 땅 그림은 바닥 이펙트 층(나무·캐릭터 뒤), 운석·폭발·파편은 공중 층.
/// 재질 사본·메쉬는 숲에 들어올 때 한 번 만들고, 재생 중에는 할당이 없다. 난수는 따로 둔 것이라 본편 난수 순서와 상관없다.
/// </summary>
public sealed class VFX_NGPlusMeteor
{
    /// <summary>하늘에서 나타나 부딪칠 때까지(초).</summary>
    public const float FallTime = 1f;

    private const float Ppu = 32f;
    private const string ShadowLayer = "TreeShadow";
    private const string GroundLayer = "ShockWave";
    private const string AirLayer = "FlyingItem";
    private const int AirOrder = 30000;

    // 떨어지기 시작하는 곳(착탄 지점에서 땅 위로 비낀 거리와 높이, 월드). 화면 아래쪽에 떨어져도 화면 밖에서 나타난다.
    private const float StartSide = 6.2f;
    private const float StartDepth = 0.8f;
    private const float StartHeight = 13f;

    private const float TrailTime = 1.2f;  // 부딪친 뒤 항적이 남는 시간
    private const float BlastTime = 2.3f;
    private const float FlashTime = 0.07f; // 불덩이 전체가 하얗게 부푸는 시간
    private const float FlashLead = 0.012f; // 첫 프레임부터 이만큼 부푼 채 시작한다
    // 부딪친 채 버티는 시간과, 그동안 폭발이 흐르는 빠르기
    private const float HoldTime = 0.05f;
    private const float HoldSpeed = 0.35f;
    // 불덩이가 땅을 덮은 뒤에 그을음을 드러낸다
    private const float ScorchDelay = 0.13f;
    private const float LightTime = 1.1f;
    private const float LightPower = 2.2f;
    private const float DustTime = 1.4f;
    private const float ScorchTime = 3.4f;
    private const float ChunkTime = 2f;

    // 셰이더 NGPlusMeteorBlast의 MAX_PUFFS와 같아야 한다
    private const int PuffMax = 79;
    // 불줄기: 줄기마다 끝으로 갈수록 작아지는 덩이 여럿
    private const int JetCount = 7;
    private const int JetPuffs = 5;
    private const int CloudCount = PuffMax - JetCount * JetPuffs;
    private const int DustCount = 34;
    // 땅먼지는 바닥에 깔려 납작하다
    private const float DustSquash = 1.45f;
    // 셰이더 NGPlusMeteorChunk의 GRAVITY와 같아야 한다
    private const float ChunkGravity = 560f;
    private const int ShedCount = 34;
    private const int RockMax = 24;
    private const int SparkMax = 76;
    private const int ClodMax = 26;
    private const int ChunkMax = ShedCount + RockMax + SparkMax + ClodMax;

    private static readonly int StartID = Shader.PropertyToID("_StartPx");
    private static readonly int EndID = Shader.PropertyToID("_EndPx");
    private static readonly int CenterID = Shader.PropertyToID("_CenterPx");
    private static readonly int TimeID = Shader.PropertyToID("_T");
    private static readonly int FallTimeID = Shader.PropertyToID("_FallTime");
    private static readonly int RadiusID = Shader.PropertyToID("_RadiusPx");
    private static readonly int SizeID = Shader.PropertyToID("_SizePx");
    private static readonly int ScorchTimeID = Shader.PropertyToID("_ScorchTime");
    private static readonly int SquashID = Shader.PropertyToID("_Squash");
    private static readonly int LeanID = Shader.PropertyToID("_Lean");
    private static readonly int NearID = Shader.PropertyToID("_Near");
    private static readonly int PowerID = Shader.PropertyToID("_Power");
    private static readonly int SeedID = Shader.PropertyToID("_Seed");
    private static readonly int PuffsID = Shader.PropertyToID("_Puffs");
    private static readonly int PuffInfoID = Shader.PropertyToID("_PuffInfo");
    private static readonly int PuffCountID = Shader.PropertyToID("_PuffCount");

    // 불덩이 하나. 거리는 폭발 반지름의 비율이다.
    private struct Puff
    {
        public Vector2 reach;  // 밀려 나가 멈추는 자리
        public float drag;     // 클수록 빨리 멈춘다
        public float rise;     // 식으면서 떠오르는 빠르기
        public float drift;    // 바람에 밀리는 빠르기
        public float radius;
        public float birth;
        public float cooling;  // 온도가 절반 아래로 식는 데 걸리는 정도(초)
        public float life;
        public float seed;
        public float front;    // 클수록 앞에 그린다
    }

    private static readonly System.Comparison<Puff> FrontFirst = (_a, _b) => _b.front.CompareTo(_a.front);

    private struct ChunkVertex
    {
        public Vector3 corner;
        public Vector4 move;
        public Vector4 info;
        public Vector2 extra;
    }

    private static readonly VertexAttributeDescriptor[] ChunkLayout =
    {
        new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 2),
    };

    private readonly GameObject root;
    private readonly Mesh quad;
    private readonly Mesh chunkMesh;
    private readonly MeshRenderer shadow;
    private readonly MeshRenderer ground;
    private readonly MeshRenderer fall;
    private readonly MeshRenderer blast;
    private readonly MeshRenderer chunks;
    private readonly MeshRenderer dust;
    private readonly MeshRenderer glow;
    private readonly Puff[] puffs = new Puff[PuffMax];
    private readonly Puff[] dustPuffs = new Puff[DustCount];
    private readonly Vector4[] puffValues = new Vector4[PuffMax];
    private readonly Vector4[] puffInfos = new Vector4[PuffMax];
    private readonly ChunkVertex[] chunkVertices = new ChunkVertex[ChunkMax * 4];

    private System.Random random = new System.Random(1);
    private float lightScale = 1f;
    private Vector2 impact;      // 월드, 픽셀 격자에 맞춘 값
    private Vector2 startOffset; // 착탄 지점에서 잰 화면 위 출발 자리
    private Vector2 shadowOffset;
    private float lean;          // 떨어지던 쪽(가로 -1 ~ 1)
    private float blastPx;
    private float rockPx;
    private int chunkCount;

    public bool IsPlaying { get; private set; }

    public VFX_NGPlusMeteor(NGPlusVfxSet _set, Transform _parent)
    {
        root = new GameObject("MeteorVfx");
        root.transform.SetParent(_parent, false);

        quad = new Mesh { name = "NGPlusMeteorQuad" };
        quad.SetVertices(new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(0.5f, -0.5f, 0f) });
        quad.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);

        chunkMesh = new Mesh { name = "NGPlusMeteorChunks" };
        chunkMesh.MarkDynamic();
        chunkMesh.SetVertexBufferParams(ChunkMax * 4, ChunkLayout);
        int[] indices = new int[ChunkMax * 6];
        for (int i = 0; i < ChunkMax; i++)
        {
            indices[i * 6] = i * 4;
            indices[i * 6 + 1] = i * 4 + 1;
            indices[i * 6 + 2] = i * 4 + 2;
            indices[i * 6 + 3] = i * 4;
            indices[i * 6 + 4] = i * 4 + 2;
            indices[i * 6 + 5] = i * 4 + 3;
        }
        chunkMesh.SetIndices(indices, MeshTopology.Triangles, 0, false);

        if (null == _set) return;
        shadow = Create("Shadow", quad, _set.meteorShadowMaterial, ShadowLayer, 0);
        ground = Create("Ground", quad, _set.meteorGroundMaterial, GroundLayer, -1);
        dust = Create("Dust", quad, _set.meteorBlastMaterial, GroundLayer, 0);
        fall = Create("Fall", quad, _set.meteorFallMaterial, AirLayer, AirOrder);
        blast = Create("Blast", quad, _set.meteorBlastMaterial, AirLayer, AirOrder + 1);
        chunks = Create("Chunks", chunkMesh, _set.meteorChunkMaterial, AirLayer, AirOrder + 2);
        // 땅·나무·캐릭터만 비추고 불 자체는 비추지 않는다
        glow = Create("Light", quad, _set.meteorLightMaterial, AirLayer, AirOrder - 1);
    }

    public void Dispose()
    {
        Release(shadow);
        Release(ground);
        Release(fall);
        Release(blast);
        Release(chunks);
        Release(dust);
        Release(glow);
        Destroy(quad);
        Destroy(chunkMesh);
        Destroy(root);
    }

    /// <summary>
    /// 떨어지기 시작한다. _fromRight면 오른쪽 위에서 왼쪽 아래로 떨어진다. _blastRadius는 폭발 범위(바닥 평면 거리)로, 보이는 폭발도 여기에 맞춘다.
    /// </summary>
    public void Begin(Vector2 _impact, bool _fromRight, float _blastRadius, float _rockRadius, int _seed, float _lightScale = 1f)
    {
        random = new System.Random(_seed);
        lightScale = _lightScale;
        impact = new Vector2(Mathf.Round(_impact.x * Ppu), Mathf.Round(_impact.y * Ppu)) / Ppu;
        float side = true == _fromRight ? 1f : -1f;
        shadowOffset = new Vector2(StartSide * side, StartDepth);
        startOffset = shadowOffset + new Vector2(0f, StartHeight);
        lean = -side;
        blastPx = _blastRadius * Ppu;
        rockPx = _rockRadius * Ppu;
        float seed = Range(1f, 60f);

        // 바위의 가운데가 아니라 밑동이 땅에 닿는다
        Vector2 end = impact + new Vector2(0f, _rockRadius * 0.55f);
        Vector2 start = impact + startOffset;
        Vector2 size = new Vector2(Mathf.Abs(startOffset.x), startOffset.y) + Vector2.one * (_rockRadius * 4.4f);
        Place(fall, (start + end) * 0.5f, size, seed);
        Set(fall, StartID, start * Ppu);
        Set(fall, EndID, end * Ppu);
        Set(fall, FallTimeID, FallTime);
        Set(fall, RadiusID, rockPx);

        // 폭발과 땅먼지의 네모는 프레임마다 덩이가 있는 만큼만 덮는다(DrawPuffs)
        Place(blast, impact, Vector2.one, seed);
        Set(blast, CenterID, impact * Ppu);
        Set(blast, SizeID, blastPx);
        Set(blast, SquashID, 1f);

        Place(dust, impact, Vector2.one, seed);
        Set(dust, CenterID, impact * Ppu);
        Set(dust, SizeID, blastPx);
        Set(dust, SquashID, DustSquash);

        Place(ground, impact, new Vector2(_blastRadius * 3f, _blastRadius * 1.5f), seed);
        Set(ground, CenterID, impact * Ppu);
        Set(ground, SizeID, blastPx);
        Set(ground, ScorchTimeID, ScorchTime);
        Set(ground, LeanID, lean);

        Place(shadow, impact, Vector2.one * (_rockRadius * 3f), seed);
        Set(shadow, SizeID, rockPx * 1.05f);
        Place(glow, impact, Vector2.one, seed);

        FillPuffs();
        FillChunks();
        if (null != chunks) chunkMesh.bounds = new Bounds(new Vector3(impact.x, impact.y + StartHeight * 0.5f, 0f), new Vector3(60f, 60f, 1f));
        IsPlaying = true;
    }

    /// <summary>_time은 떨어지기 시작한 뒤, _blastTime은 부딪친 뒤 지난 시간(초, 아직이면 음수).</summary>
    public void Draw(float _time, float _blastTime)
    {
        if (false == IsPlaying) return;

        bool bHit = 0f <= _blastTime;
        // 부딪친 직후에는 폭발의 시계가 천천히 가고, 바위는 땅에 닿은 채 남는다
        bool bHold = bHit && _blastTime < HoldTime;
        float burst = true == bHold ? _blastTime * HoldSpeed : _blastTime - HoldTime * (1f - HoldSpeed);
        float fallTime = bHit && false == bHold ? FallTime + burst : Mathf.Min(true == bHit ? FallTime : _time, FallTime - 0.001f);
        if (Show(fall, false == bHit || burst < TrailTime)) Set(fall, TimeID, fallTime);

        float share = FallShare(fallTime / FallTime);
        Vector2 below = impact + shadowOffset * (1f - share);
        below = new Vector2(Mathf.Round(below.x * Ppu), Mathf.Round(below.y * Ppu)) / Ppu;
        if (Show(shadow, false == bHit))
        {
            shadow.transform.position = below;
            Set(shadow, CenterID, below * Ppu);
            Set(shadow, NearID, share);
        }

        if (Show(chunks, false == bHit || burst < ChunkTime)) Set(chunks, TimeID, true == bHit ? FallTime + burst : fallTime);
        if (Show(ground, bHit && ScorchDelay <= _blastTime && _blastTime < ScorchTime)) Set(ground, TimeID, _blastTime);
        if (Show(blast, bHit && burst < BlastTime)) DrawPuffs(blast, puffs, burst, 1f);
        if (Show(dust, bHit && burst < DustTime)) DrawPuffs(dust, dustPuffs, burst, DustSquash);
        if (Show(glow, false == bHit || _blastTime < LightTime)) DrawLight(true == bHit ? impact : below, share, _blastTime);
        if (true == bHit && ScorchTime <= _blastTime) Hide();
    }

    public void Hide()
    {
        IsPlaying = false;
        Show(shadow, false);
        Show(ground, false);
        Show(fall, false);
        Show(blast, false);
        Show(chunks, false);
        Show(dust, false);
        Show(glow, false);
    }

    // 떨어진 비율. 처음부터 빠르고 땅에 가까울수록 더 빨라진다. 셰이더 NGPlusMeteorFall의 PassTime이 이 식의 역함수다.
    private static float FallShare(float _u)
    {
        _u = Mathf.Clamp01(_u);
        return _u * (0.5f + 0.5f * _u);
    }

    // 떨어지는 동안은 다가올수록 밝아지고, 부딪치면 확 번쩍인 뒤 불이 식는 대로 일렁이며 어두워진다
    private void DrawLight(Vector2 _center, float _near, float _blastTime)
    {
        float reach = rockPx * Mathf.Lerp(4f, 6f, _near);
        float power = 0.9f * _near * _near;
        if (0f <= _blastTime)
        {
            float left = 1f - _blastTime / LightTime;
            float flicker = 0.88f + 0.12f * Mathf.Sin(Mathf.Floor(_blastTime * 24f) * 2.3f);
            power = LightPower * left * left * Mathf.Exp(-_blastTime * 1.6f) * flicker;
            reach = blastPx * Mathf.Lerp(1.9f, 2.7f, Mathf.Clamp01(_blastTime * 12f));
        }
        glow.transform.position = _center;
        glow.transform.localScale = new Vector3(reach * 2f / Ppu, reach * 1.3f / Ppu, 1f);
        Set(glow, CenterID, _center * Ppu);
        Set(glow, SizeID, reach);
        Set(glow, PowerID, power * lightScale);
    }

    // // 폭발

    private void FillPuffs()
    {
        for (int i = 0; i < CloudCount; i++)
        {
            Puff puff = new Puff();
            if (i < 15)
            {
                // 속: 가장 먼저 터지고 가장 오래 뜨겁다. 한가운데 겹치면 과녁처럼 보여 자리를 나눠 갖는다.
                float a = i * 2.4f + Range(-0.5f, 0.5f);
                float far = Mathf.Sqrt((i + Range(0.6f, 1.4f)) / 15f);
                puff.reach = new Vector2(Mathf.Cos(a) * 0.44f * far + lean * 0.05f, 0.2f + Mathf.Sin(a) * 0.24f * far);
                puff.radius = Range(0.19f, 0.34f);
                puff.birth = Range(0f, 0.02f);
                puff.cooling = Range(0.22f, 0.5f);
                puff.rise = Range(0.14f, 0.3f);
                puff.life = Range(1.2f, 1.85f);
                puff.front = Range(0.2f, 0.9f);
            }
            else if (i < 33)
            {
                // 옆으로 밀려 나가는 덩이. 부채꼴을 고르게 나눠 맡되 거리와 크기는 제각각이고, 떨어지던 쪽이 더 멀고 크다.
                float a = Mathf.Lerp(-0.32f, Mathf.PI + 0.32f, (i - 15 + Range(0.05f, 0.95f)) / 18f);
                float down = Mathf.Cos(a) * lean;
                float far = Range(0.42f, 0.86f) * (1f + 0.2f * down);
                puff.reach = new Vector2(Mathf.Cos(a) * far, 0.05f + Mathf.Sin(a) * far * Range(0.55f, 0.82f));
                puff.radius = Range(0.15f, 0.3f) * (1f + 0.2f * down) * Mathf.Lerp(1.15f, 0.85f, far);
                puff.birth = Range(0f, 0.045f);
                puff.cooling = Range(0.13f, 0.3f);
                puff.rise = Range(0.06f, 0.24f);
                puff.life = Range(0.75f, 1.4f);
                puff.front = Range(0f, 0.7f) - Mathf.Sin(a) * 0.4f;
            }
            else
            {
                // 뒤늦게 속에서 다시 터져 오르는 덩이. 몇은 높이 솟아 연기 머리가 된다.
                float up = Range(0.45f, 1.3f);
                puff.reach = new Vector2(Range(-0.3f, 0.3f) + lean * 0.14f * up, up);
                puff.radius = Range(0.18f, 0.35f);
                puff.birth = Range(0.03f, 0.03f + 0.13f * up);
                puff.cooling = Range(0.18f, 0.36f);
                puff.rise = Range(0.16f, 0.32f);
                puff.life = Range(1.1f, 1.95f);
                puff.front = Range(0f, 0.8f);
            }
            puff.drag = Range(11f, 19f);
            puff.drift = lean * Range(0.02f, 0.1f);
            puff.seed = Range(0f, 90f);
            puffs[i] = puff;
        }

        // 불줄기. 길이가 제각각이고 떨어지던 쪽으로 더 멀리 뻗는다. 끝으로 갈수록 가늘고 먼저 식는다.
        for (int i = 0; i < JetCount; i++)
        {
            float a = Mathf.Lerp(-0.22f, Mathf.PI + 0.22f, (i + Range(-0.1f, 1.1f)) / JetCount);
            float length = Mathf.Lerp(0.9f, 1.45f, Range(0f, 1f) * Range(0.4f, 1f)) * (1f + 0.18f * Mathf.Cos(a) * lean);
            float thick = Range(0.13f, 0.21f);
            float bend = Range(-0.22f, 0.22f);
            float front = Range(-0.2f, 1f);
            for (int k = 0; k < JetPuffs; k++)
            {
                // 불덩이 속에서 시작해 끝까지 서로 겹치며 이어진다
                float along = Mathf.Lerp(0.42f, 1f, k / (JetPuffs - 1f));
                float tip = k / (JetPuffs - 1f);
                float way = a + bend * along * along;
                puffs[CloudCount + i * JetPuffs + k] = new Puff
                {
                    reach = new Vector2(Mathf.Cos(way), Mathf.Sin(way) * 0.82f) * (length * along) + new Vector2(0f, 0.08f),
                    radius = thick * Mathf.Lerp(1.15f, 0.6f, tip) * Range(0.85f, 1.15f),
                    birth = 0.012f * k,
                    cooling = Mathf.Lerp(0.24f, 0.13f, tip) * Range(0.85f, 1.2f),
                    rise = Range(0.02f, 0.1f),
                    drift = lean * 0.05f,
                    drag = Range(12f, 17f),
                    life = Mathf.Lerp(0.85f, 0.5f, tip) * Range(0.85f, 1.2f),
                    seed = Range(0f, 90f),
                    front = front,
                };
            }
        }
        System.Array.Sort(puffs, FrontFirst);

        for (int i = 0; i < DustCount; i++)
        {
            // 바깥 줄은 폭발 범위 끝까지 굴러 나가고, 안쪽 줄은 그 뒤를 메운다. 군데군데 비거나 뭉친다.
            bool bInner = 0 == i % 3;
            float a = (i + Range(-0.9f, 0.9f)) * Mathf.PI * 2f / DustCount;
            float far = (true == bInner ? Range(0.45f, 0.68f) : Range(0.76f, 1f)) * (1f + 0.08f * Mathf.Cos(a) * lean);
            dustPuffs[i] = new Puff
            {
                reach = new Vector2(Mathf.Cos(a) * far, Mathf.Sin(a) * far * 0.5f),
                radius = Range(0.09f, 0.21f),
                birth = Range(0f, 0.05f),
                cooling = Range(0.07f, 0.2f),
                rise = Range(0.02f, 0.09f),
                drag = Range(5.5f, 8.5f),
                life = Range(0.6f, 1.35f),
                seed = Range(0f, 90f),
                front = -Mathf.Sin(a) + Range(0f, 0.4f),
            };
        }
        System.Array.Sort(dustPuffs, FrontFirst);
    }

    private void DrawPuffs(MeshRenderer _renderer, Puff[] _puffs, float _time, float _squash)
    {
        // 연기처럼 끊어 움직이되, 터지는 순간은 매 프레임 그린다
        float now = _time < 0.25f ? _time : Mathf.Floor(_time * 24f + 0.01f) / 24f;
        // 부딪치는 순간에는 통째로 백열했다가 곧 덩이가 갈라져 보인다
        float flash = Mathf.Clamp01(1f - now / FlashTime);
        now += FlashLead;
        int count = 0;
        Vector2 min = Vector2.zero;
        Vector2 max = Vector2.zero;
        for (int i = 0; i < _puffs.Length; i++)
        {
            Puff puff = _puffs[i];
            float t = now - puff.birth;
            if (t <= 0f || puff.life <= t) continue;

            float push = 1f - Mathf.Exp(-t * puff.drag);
            float k = t / puff.life;
            Vector2 at = (puff.reach * push + new Vector2(puff.drift, puff.rise) * (t * (1f - 0.35f * k))) * blastPx;
            // 확 넘치게 부풀었다 가라앉고, 연기가 되면서는 천천히 벌어진다
            float over = (t - 0.085f) / 0.05f;
            float grow = (0.3f + 0.7f * (1f - Mathf.Exp(-t * 26f))) * (1f + 0.4f * k) * (1f + 0.24f * Mathf.Exp(-over * over));
            float heat = Mathf.Exp(-Mathf.Pow(t / puff.cooling, 1.45f) * 0.7f);
            float radius = puff.radius * grow * blastPx;
            puffValues[count] = new Vector4(at.x, at.y, radius, heat + flash);
            puffInfos[count] = new Vector4(Mathf.Clamp01((k - 0.25f) / 0.75f), puff.seed, 0f, 0f);
            count++;

            // 셰이더가 덩이를 그리는 가장 먼 거리(rr = 1.5)까지 덮는다
            Vector2 cover = new Vector2(radius, radius / _squash) * 1.23f;
            min = Vector2.Min(min, at - cover);
            max = Vector2.Max(max, at + cover);
        }
        _renderer.transform.position = impact + (min + max) * (0.5f / Ppu);
        _renderer.transform.localScale = new Vector3((max.x - min.x + 2f) / Ppu, (max.y - min.y + 2f) / Ppu, 1f);

        Material material = _renderer.sharedMaterial;
        material.SetVectorArray(PuffsID, puffValues);
        material.SetVectorArray(PuffInfoID, puffInfos);
        material.SetInt(PuffCountID, count);
    }

    // // 파편

    private void FillChunks()
    {
        chunkCount = 0;
        Vector2 center = impact * Ppu;

        // 떨어지는 동안 바위에서 벗겨지는 불티. 바위의 기세를 조금 물려받아 뒤로 처진다.
        Vector2 path = -startOffset * Ppu;
        Vector2 along = path.normalized;
        Vector2 across = new Vector2(-along.y, along.x);
        for (int i = 0; i < ShedCount; i++)
        {
            float u = Range(0.04f, 0.96f);
            float side = Range(-1f, 1f);
            Vector2 at = center + startOffset * Ppu * (1f - FallShare(u)) + across * (side * rockPx * 0.9f) - along * Range(0f, rockPx);
            Vector2 velocity = along * Range(60f, 230f) + across * (side * Range(20f, 110f));
            Add(at, velocity, 0f, u * FallTime, Range(0.14f, 0.42f), Range(0f, 1f) < 0.3f ? 1f : 0.5f, 1);
        }

        // 크기는 큰 것이 드물고 잔 것이 많다
        float scale = blastPx / 160f;
        int rocks = Mathf.RoundToInt(RockMax * Mathf.Lerp(0.6f, 1f, scale));
        for (int i = 0; i < rocks; i++)
        {
            Vector2 way = Scatter();
            float small = Range(0f, 1f);
            float size = Mathf.Lerp(6.4f, 2f, Mathf.Sqrt(small)) * Mathf.Lerp(0.8f, 1f, scale);
            float rise = Range(140f, 390f) * Mathf.Lerp(0.85f, 1.1f, small);
            float life = 2f * rise / ChunkGravity * 1.34f + Range(0.08f, 0.35f);
            Add(center + way * blastPx * 0.2f, way * (Range(120f, 430f) * Mathf.Lerp(0.8f, 1.1f, scale)), rise, FallTime + Range(0f, 0.05f), life, size, 0);
        }
        int sparks = Mathf.RoundToInt(SparkMax * Mathf.Lerp(0.6f, 1f, scale));
        for (int i = 0; i < sparks; i++)
        {
            Vector2 way = Scatter();
            float fast = Range(0f, 1f); // 몇은 빛줄기처럼 길게 뻗고 금방 꺼진다
            Add(center + way * rockPx * 0.6f + new Vector2(0f, Range(0f, rockPx)), way * Mathf.Lerp(150f, 1150f, fast * fast), Range(40f, 420f), FallTime + Range(0f, 0.05f), Mathf.Lerp(0.75f, 0.2f, fast), 0.55f < fast ? 1f : 0.5f, 1);
        }
        int clods = Mathf.RoundToInt(ClodMax * Mathf.Lerp(0.6f, 1f, scale));
        for (int i = 0; i < clods; i++)
        {
            Vector2 way = Scatter();
            float rise = Range(90f, 290f);
            // 흰 불덩이 위에 검은 점으로 찍히지 않게 폭발 가장자리에서 튄다
            Add(center + way * blastPx * Range(0.42f, 0.7f), way * Range(80f, 300f), rise, FallTime + Range(0.03f, 0.07f), 2f * rise / ChunkGravity * 1.34f + Range(0f, 0.2f), Range(1f, 2.7f), 2);
        }

        for (int i = chunkCount * 4; i < chunkVertices.Length; i++) chunkVertices[i] = default;
        chunkMesh.SetVertexBufferData(chunkVertices, 0, 0, chunkVertices.Length, 0, MeshUpdateFlags.DontRecalculateBounds);
    }

    // 튀는 방향(화면, 세로는 바닥이 눌린 만큼 절반). 떨어지던 쪽으로 더 몰린다.
    private Vector2 Scatter()
    {
        float a = Range(0f, Mathf.PI * 2f);
        Vector2 way = new Vector2(Mathf.Cos(a) + lean * 0.38f, Mathf.Sin(a) * 0.5f);
        return way;
    }

    private void Add(Vector2 _at, Vector2 _velocity, float _rise, float _birth, float _life, float _size, int _kind)
    {
        if (ChunkMax <= chunkCount) return;

        // 불붙은 돌은 꼬리 연기까지, 나머지는 몸만 덮는다
        float cover = 0 == _kind ? _size * 3.6f : _size + 3f;
        Vector4 move = new Vector4(_at.x, _at.y, _velocity.x, _velocity.y);
        Vector4 info = new Vector4(_rise, _birth, _life, _size);
        Vector2 extra = new Vector2(_kind, Range(0f, 1f));
        int first = chunkCount * 4;
        for (int i = 0; i < 4; i++)
        {
            float x = 2 <= i ? 1f : -1f;
            float y = 1 == i || 2 == i ? 1f : -1f;
            chunkVertices[first + i] = new ChunkVertex { corner = new Vector3(x, y, cover), move = move, info = info, extra = extra };
        }
        chunkCount++;
    }

    // // 도구

    private float Range(float _min, float _max) => _min + (_max - _min) * (float)random.NextDouble();

    private MeshRenderer Create(string _name, Mesh _mesh, Material _material, string _layer, int _order)
    {
        if (null == _material) return null;

        GameObject go = new GameObject(_name);
        go.transform.SetParent(root.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = _mesh;
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        // 재생 값은 이 사본에만 넣는다(재질 에셋은 그대로)
        renderer.sharedMaterial = new Material(_material) { name = _material.name + " (Runtime)" };
        renderer.sortingLayerID = SortingLayer.NameToID(_layer);
        renderer.sortingOrder = _order;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.enabled = false;
        return renderer;
    }

    private static void Place(MeshRenderer _renderer, Vector2 _center, Vector2 _size, float _seed)
    {
        if (null == _renderer) return;
        _renderer.transform.position = _center;
        _renderer.transform.localScale = new Vector3(_size.x, _size.y, 1f);
        _renderer.sharedMaterial.SetFloat(SeedID, _seed);
    }

    private static bool Show(MeshRenderer _renderer, bool _bShow)
    {
        if (null == _renderer) return false;
        if (_renderer.enabled != _bShow) _renderer.enabled = _bShow;
        return _bShow;
    }

    private static void Set(MeshRenderer _renderer, int _id, float _value)
    {
        if (null != _renderer) _renderer.sharedMaterial.SetFloat(_id, _value);
    }

    private static void Set(MeshRenderer _renderer, int _id, Vector2 _value)
    {
        if (null != _renderer) _renderer.sharedMaterial.SetVector(_id, _value);
    }

    private static void Release(MeshRenderer _renderer)
    {
        if (null != _renderer) Destroy(_renderer.sharedMaterial);
    }

    private static void Destroy(UnityEngine.Object _object)
    {
        if (null == _object) return;
        if (true == Application.isPlaying) UnityEngine.Object.Destroy(_object);
        else UnityEngine.Object.DestroyImmediate(_object);
    }
}
