using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// [새 게임+ 전용] 벌목 로봇+ 레일포의 입자·연기·섬광. RobotPierceSystem이 하나를 들고 모든 드론과 발이 같이 쓴다.
/// - 입자(. + x)와 연기 덩어리: 태어날 때 고리 버퍼에 한 번만 쓰고, 움직임은 NGPlusRobotRail 셰이더가 시간으로 계산한다.
///   그리는 층마다 고리가 하나다(아래부터 발밑 먼지 → 연기 → 잔불 → 포구 입자).
/// - 섬광(포구·나무): 시트를 칸 순서대로 재생한다.
/// 좌표는 화면 칸(32칸 = 1유닛, y 아래)이다. 모든 버퍼는 만들 때 한 번 잡고, 살아 있는 것이 없는 렌더러는 끈다. 시각 전용이다.
/// </summary>
public sealed class VFX_NGPlusRobotRail
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Vertex
    {
        public Vector4 a, b, c, d;
    }

    // 뿌리기·잔불 입자 하나(뭉치면 members개)
    private struct Mote
    {
        public float birth, life, x, y, vx, vy, drag, gravity, sway, swayRate, size;
        public float t1, t2, t3;
        public int shape, members, color; // color 0 = 흰색 → 노랑 → 주황 → 빨강으로 식는다
    }

    private sealed class Ring
    {
        public Mesh mesh;
        public MeshRenderer renderer;
        public Vertex[] vertices;
        public float[] ends;       // 칸마다 그 입자가 꺼지는 때
        public int capacity, next, tail, count, dirtyFrom, dirty;
        public float end;
    }

    private struct Flash
    {
        public SpriteRenderer renderer;
        public float birth;
        public Vector2 at, dir;    // 칸
        public int row;
        public bool bMuzzle;
    }

    private const int EmberCapacity = 16000;
    private const int SmokeCapacity = 2048;
    private const int DustCapacity = 256;
    private const int MoteCapacity = 512;
    private const int FlashCapacity = 64;
    private const int HitColumns = 7;      // 나무 섬광 시트의 칸 수
    private const int MuzzleColumns = 6;   // 포구 섬광 시트의 칸 수
    private const float Speed = NGPlusTuning.RobotBoltSpeed * 32f; // 칸/초
    private const float TailLife = 0.144f; // 잔상 수명(NGPlusRobotShell 재질 _TailLife와 같게)
    private const float EmberAmount = 1.7f;
    private const float EmberTime = 1.6f;
    private const int Cooling = 0;
    private const int White = 1, Yellow = 2, Orange = 3, Red = 4, Dust = 8;
    private const int Dot = 0, Plus = 1, Cross = 2;
    private const MeshUpdateFlags UploadFlags = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontResetBoneBounds | MeshUpdateFlags.DontRecalculateBounds;

    private static readonly int ClockId = Shader.PropertyToID("_Clock");
    private static readonly int[] HotColors = { White, Yellow, Yellow, Yellow, Orange, Orange, Red };
    private static readonly int[] SprayShapes = { Dot, Dot, Plus, Cross };
    private static readonly int[] MemberShapes = { Dot, Dot, Dot, Plus, Cross };
    private static readonly int[] EmberShapes = { Dot, Dot, Dot, Plus, Cross };
    private static readonly int[] ThinSizes = { 1, 1, 1, 2 };
    private static readonly int[] FatCounts = { 4, 5, 7 };
    private static readonly float[] FrameTimes = { 0.034f, 0.067f, 0.1f, 0.15f, 0.22f, 0.3f, 0.38f };

    //외부 의존성
    private readonly Transform root;
    private readonly NGPlusVfxSet vfx;

    //내부 의존성
    private readonly Material particleNormal, particleOverheat, flashNormal, flashOverheat;
    private readonly Ring dust, smoke, embers, motes;
    private readonly Flash[] flashes = new Flash[FlashCapacity];
    private readonly SpriteRenderer[] freeFlashes = new SpriteRenderer[FlashCapacity];
    // 연기 뭉치를 아래쪽부터 그리기 위한 정렬 버퍼
    private readonly double[] cloudU = new double[32];
    private readonly double[] cloudAngle = new double[32];
    private readonly int[] cloudOrder = new int[32];

    //상태 변수
    private int flashCount, freeFlashCount;
    private bool bOverheatPalette;
    private float clock;
    private int stream, roll; // 난수 줄기(시안과 같은 정수 섞기)
    private int knocks;       // 파동에만 맞은 나무마다 다른 줄기를 쓴다

    public VFX_NGPlusRobotRail(NGPlusVfxSet _vfx, Transform _root, int _groundLayerId, int _airLayerId)
    {
        vfx = _vfx;
        root = _root;
        particleNormal = NewMaterial(_vfx.railMaterial, null);
        particleOverheat = NewMaterial(null != _vfx.railOverheatMaterial ? _vfx.railOverheatMaterial : _vfx.railMaterial, null);
        flashNormal = NewMaterial(_vfx.railMaterial, "NG_RAIL_SPRITE");
        flashOverheat = NewMaterial(null != _vfx.railOverheatMaterial ? _vfx.railOverheatMaterial : _vfx.railMaterial, "NG_RAIL_SPRITE");

        dust = NewRing("RailDust", DustCapacity, _groundLayerId, -1);
        smoke = NewRing("RailSmoke", SmokeCapacity, _airLayerId, 29995);
        embers = NewRing("RailEmber", EmberCapacity, _airLayerId, 29997);
        motes = NewRing("RailMote", MoteCapacity, _airLayerId, 30001);

        for (int i = 0; i < FlashCapacity; i++)
        {
            GameObject go = new GameObject("RailFlash");
            go.transform.SetParent(_root, false);
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sortingLayerID = _airLayerId;
            sr.enabled = false;
            freeFlashes[freeFlashCount++] = sr;
        }
    }

    /// <summary>레일포 재질 사본. _keyword로 셰이더 갈래를 고른다(null = 입자).</summary>
    public static Material NewMaterial(Material _source, string _keyword)
    {
        if (null == _source) return null;
        Material material = new Material(_source);
        if (null != _keyword) material.EnableKeyword(_keyword);
        return material;
    }

    /// <summary>시안과 같은 정수 섞기(0 ~ 1).</summary>
    public static double Hash(int _a, int _b, int _c)
    {
        unchecked
        {
            uint h = (uint)(_a + 1) * 0x9e3779b9u + (uint)(_b + 7) * 0x7feb352du + (uint)(_c + 3) * 0x51ed270bu;
            h = (h ^ (h >> 16)) * 0x7feb352du;
            h = (h ^ (h >> 15)) * 0x846ca68bu;
            return (h ^ (h >> 16)) / 4294967296.0;
        }
    }

    /// <summary>
    /// 발사 순간. _origin = 총구 칸, _dir = 진행 방향(칸, y 아래), _length = 화면 끝까지(칸), _altitude = 총구의 땅 위 높이(칸).
    /// _emberScale = 잔불의 수명과 식는 시간 배율(공격이 빠를수록 짧다).
    /// </summary>
    public void Fire(int _seed, Vector2 _origin, Vector2 _dir, float _length, float _altitude, float _emberScale, bool _bOverheat)
    {
        SetPalette(_bOverheat);
        SpawnDust(_seed, _origin, _altitude);
        SpawnSmoke(_seed, _origin, _dir, _length);
        SpawnTrailEmbers(_seed, _origin, _dir, _length, _emberScale);
        SpawnMuzzleMotes(_seed, _origin, _dir);

        if (null == vfx.railMuzzleFrames || vfx.railMuzzleFrames.Length < 5 * MuzzleColumns) return;
        // 방향 행: 위(0) → 옆(2) → 아래(4). 왼쪽은 좌우로 뒤집는다
        int d = (int)Math.Floor(Math.Atan2(-_dir.y, Math.Abs(_dir.x)) / (Math.PI / 4.0) + 0.5);
        AddFlash(new Flash { birth = clock, at = _origin + _dir * 7f, dir = _dir, row = 2 - d, bMuzzle = true }, 30002, _dir.x < -0.38f);
    }

    /// <summary>레일구가 나무를 뚫은 순간(실제로 때린 나무만). _age = 뚫은 뒤 이미 지난 시간(초).</summary>
    public void Hit(int _seed, int _index, Vector2 _at, Vector2 _dir, float _age, bool _bOverheat)
    {
        SetPalette(_bOverheat);
        float born = clock - _age;

        Seed(_seed, 40 + _index);
        bool bOdd = 1 == _index % 2;
        Cloud(born + 0.02f, _at + _dir * 4f, _dir, bOdd ? 13f : 19f, bOdd ? 6 : 10, 3f, bOdd ? 8f : 11f, bOdd ? 0.36f : 0.48f, 6f, 0.035f);

        Seed(_seed, 70 + _index);
        Spray(born, _at, _dir, 12, 0.8f, 140f, 520f);

        if (null == vfx.railHitFrames || vfx.railHitFrames.Length < 3 * HitColumns) return;
        Seed(_seed, 10 + _index);
        AddFlash(new Flash { birth = born, at = _at, dir = _dir, row = (int)Math.Floor(Next(0.0, 3.0)) }, 29996, false);
    }

    /// <summary>감전 파동에만 맞은 나무에서 튀는 1칸 입자 4개. _away = 파동 한가운데에서 바깥쪽(칸, y 아래).</summary>
    public void Knock(int _seed, Vector2 _at, Vector2 _away, bool _bOverheat)
    {
        SetPalette(_bOverheat);
        Seed(_seed, 100 + (knocks++ & 1023));
        float angle = Mathf.Atan2(_away.y, _away.x);
        for (int i = 0; i < 4; i++)
        {
            float a = angle + (float)Next(-1.3, 1.3);
            float v = (float)Next(60.0, 150.0);
            Put(embers, clock, (float)Next(0.2, 0.4), _at, new Vector2(Mathf.Cos(a) * v, Mathf.Sin(a) * v * 0.5f - (float)Next(40.0, 100.0)),
                5f, 300f, new Vector4(0f, 0f, 0f, Info(0, Dot, HotColors[PickIndex(HotColors.Length)])), new Vector4(0f, 0f, 0f, 1f));
        }
    }

    /// <summary>시계를 옮긴다. 일시정지(deltaTime 0) 동안은 그대로 멈춘다.</summary>
    public void Advance(float _deltaTime)
    {
        clock += _deltaTime;
    }

    /// <summary>이번 프레임의 새 입자를 올리고 섬광을 넘긴다. 발사·명중이 모두 끝난 뒤(LateUpdate)에 부른다.</summary>
    public void Render()
    {
        UpdateFlashes();
        bool bLive = Upload(dust);
        bLive |= Upload(smoke);
        bLive |= Upload(embers);
        bLive |= Upload(motes);
        // 모두 꺼지면 시계를 0으로 되돌려 float 정밀도를 지킨다
        if (!bLive && 0 == flashCount) clock = 0f;
    }

    public void Clear()
    {
        Clear(dust);
        Clear(smoke);
        Clear(embers);
        Clear(motes);
        for (int i = flashCount - 1; i >= 0; i--) ReleaseFlash(i);
        clock = 0f;
    }

    public void Dispose()
    {
        UnityEngine.Object.Destroy(dust.mesh);
        UnityEngine.Object.Destroy(smoke.mesh);
        UnityEngine.Object.Destroy(embers.mesh);
        UnityEngine.Object.Destroy(motes.mesh);
        UnityEngine.Object.Destroy(particleNormal);
        UnityEngine.Object.Destroy(particleOverheat);
        UnityEngine.Object.Destroy(flashNormal);
        UnityEngine.Object.Destroy(flashOverheat);
    }

    // ── 난수 ──

    private void Seed(int _seed, int _group)
    {
        stream = _seed * 97 + _group;
        roll = 0;
    }

    private double Next() => Hash(stream, roll++, 17);
    private double Next(double _min, double _max) => _min + (_max - _min) * Hash(stream, roll++, 17);
    private float Range(double _min, double _max) => (float)Next(_min, _max);
    private int PickIndex(int _length) => (int)Math.Floor(Next() * _length);

    // ── 발사 한 번 ──

    // 발밑 먼지 아홉 알
    private void SpawnDust(int _seed, Vector2 _origin, float _altitude)
    {
        Seed(_seed, 3);
        for (int i = 0; i < 9; i++)
        {
            double a = i / 9.0 * Math.PI * 2.0 + Next(-0.5, 0.5);
            double v = Next(60.0, 190.0);
            float cos = (float)Math.Cos(a), sin = (float)Math.Sin(a);
            float birth = clock + Range(0.0, 0.03);
            float life = Range(0.2, 0.4);
            Vector2 at = new Vector2(_origin.x + cos * Range(3.0, 12.0), 0f);
            at.y = _origin.y + _altitude + sin * Range(2.0, 6.0);
            float size = Range(2.0, 6.0);
            int color = Dust + PickIndex(3);
            Put(dust, birth, life, at, new Vector2(cos * (float)v, sin * (float)v * 0.5f), 7f, 0f,
                new Vector4(0f, 0f, 0f, Info(1, 0, color)), new Vector4(0f, 0f, -1f, size));
        }
    }

    // 포구 뭉게구름과 궤적을 따라 튀는 작은 덩어리
    private void SpawnSmoke(int _seed, Vector2 _origin, Vector2 _dir, float _length)
    {
        Seed(_seed, 4);
        Cloud(clock + 0.012f, _origin + _dir * 17f, _dir, 25f, 15, 3.5f, 12.5f, 0.54f, 8f, 0.045f);

        for (double s = 24.0; s < _length; s += Next(24.0, 56.0))
        {
            float q = 0 == PickIndex(2) ? -1f : 1f;
            float v = Range(50.0, 170.0);
            float size = Range(2.0, 3.5);
            float life = Range(0.2, 0.36);
            int color = Dust + PickIndex(2);
            float ox = Range(-1.0, 1.0);
            float oy = Range(-1.0, 0.4);
            Puff(clock + (float)s / Speed + 0.01f, life, _origin + _dir * (float)s,
                new Vector2(-_dir.y * q * v + _dir.x * 50f, _dir.x * q * v + _dir.y * 50f), size, color, 6f, -14f, 0f, ox, oy, false);
        }
    }

    // 뭉게구름: 가운데 큰 원, 바깥 작은 원이 둥글게 부풀고 바깥부터 사라진다
    private void Cloud(float _birth, Vector2 _at, Vector2 _dir, float _radius, int _count, float _sizeMin, float _sizeMax, float _life, float _forward, float _hot)
    {
        for (int i = 0; i < _count; i++)
        {
            double u = Math.Sqrt((i + 0.4) / _count);
            double a = i * 2.39996 + Next(-0.35, 0.35);
            cloudU[i] = u;
            cloudAngle[i] = a;
            // 아래쪽(y가 큰 것)부터 그린다(삽입 정렬)
            double key = Math.Sin(a) * u;
            int k = i;
            while (k > 0 && Math.Sin(cloudAngle[cloudOrder[k - 1]]) * cloudU[cloudOrder[k - 1]] < key)
            {
                cloudOrder[k] = cloudOrder[k - 1];
                k--;
            }
            cloudOrder[k] = i;
        }

        for (int i = 0; i < _count; i++)
        {
            int index = cloudOrder[i];
            double u = cloudU[index];
            float ux = (float)Math.Cos(cloudAngle[index]), uy = (float)Math.Sin(cloudAngle[index]);
            float fu = (float)u;
            float birth = _birth + Range(0.0, 0.018);
            Vector2 at = new Vector2(_at.x + ux * fu * 3f, _at.y + uy * fu * 3f);
            Vector2 velocity = new Vector2((ux * fu * _radius + _dir.x * _forward) * 6.5f, (uy * fu * _radius * 0.82f + _dir.y * _forward) * 6.5f);
            float size = Mathf.Lerp(_sizeMax, _sizeMin, (float)Math.Pow(u, 1.3)) * Range(0.85, 1.1);
            float life = _life * Mathf.Lerp(0.82f, 0.55f, fu) * Range(0.85, 1.1);
            float ox = ux + Range(-0.3, 0.3);
            int color = Dust + (uy * fu > 0.3f ? 2 : uy * fu < -0.15f ? 0 : 1);
            Puff(birth, life, at, velocity, size, color, 6.5f, -20f, _hot, ox, uy - 0.25f, true);
        }
    }

    // 연기 덩어리 하나: 불투명한 원이 초승달로 파먹히며 사라진다. 작은 것은 작아져 사라진다
    private void Puff(float _birth, float _life, Vector2 _at, Vector2 _velocity, float _size, int _color, float _drag, float _gravity, float _hot, float _ox, float _oy, bool _bMayMoon)
    {
        float length = Mathf.Sqrt(_ox * _ox + _oy * _oy);
        if (0f == length) length = 1f;
        float moon = _bMayMoon && _size >= 6f ? Range(0.3, 0.5) : -1f;
        float t1 = 0f, t2 = 0f;
        if (0f < _hot)
        {
            t1 = _hot * Range(0.5, 1.0);
            t2 = _hot * Range(1.1, 1.8);
        }
        Put(smoke, _birth, _life, _at, _velocity, _drag, _gravity,
            new Vector4(t1, t2, 0f, Info(1, 1, _color)), new Vector4(_ox / length, _oy / length, moon, _size));
    }

    // 궤적을 따라 남아 떠오르며 식는 잔불과, 포구에서 뿌리는 입자
    private void SpawnTrailEmbers(int _seed, Vector2 _origin, Vector2 _dir, float _length, float _emberScale)
    {
        Seed(_seed, 2);
        int ghost = _seed * 31 + 7;
        float time = EmberTime * _emberScale;
        for (double s = 8.0; s < _length; s += Next(0.8, 1.9) / EmberAmount)
        {
            int j = (int)Math.Floor(s);
            double tailLife = 0.82 + 0.4 * Smooth(j, 30.0, ghost, 1);
            double bend = (Smooth(j, 38.0, ghost, 3) - 0.5) * 15.0 + (Smooth(j, 13.0, ghost, 4) - 0.5) * 4.0;
            double u = Next();
            float q = 0 == PickIndex(2) ? -1f : 1f;
            float off = (float)(bend * u * 0.8 + q * Next(0.0, 4.5) * (1.0 - u));
            float fs = (float)s;
            bool bBig = Next() < 0.26;

            Mote m = default;
            m.birth = clock + fs / Speed + (float)(TailLife * tailLife * (0.22 + 0.73 * u));
            m.life = (float)((Next(0.35, 0.7) + (bBig ? 0.3 : 0.0)) * time);
            m.x = _origin.x + _dir.x * fs - _dir.y * off;
            m.y = _origin.y + _dir.y * fs + _dir.x * off;
            float along = Range(20.0, 60.0);
            float sideX = Range(8.0, 46.0);
            m.vx = _dir.x * along - _dir.y * q * sideX;
            float sideY = Range(8.0, 46.0);
            float rise = Range(16.0, 54.0);
            m.vy = _dir.y * 20f + _dir.x * q * sideY * 0.6f - rise;
            m.drag = 2f;
            m.sway = Range(2.0, 4.5);
            m.swayRate = Range(5.0, 9.0);
            Next(0.0, 6.0); // 위상은 입자마다 다시 뽑는다
            m.shape = EmberShapes[PickIndex(EmberShapes.Length)];
            m.size = 1f;
            m.members = bBig ? 3 : 1;
            m.color = Cooling;
            SetCooling(ref m, 0.03, 0.2 * EmberTime, _emberScale);
            Add(m);
        }

        Spray(clock, _origin + _dir * 8f, _dir, 18, 0.75f, 160f, 620f);
    }

    // 포구에서 피어오르는 입자 여덟 알
    private void SpawnMuzzleMotes(int _seed, Vector2 _origin, Vector2 _dir)
    {
        Seed(_seed, 1);
        for (int i = 0; i < 8; i++)
        {
            float birth = clock + 0.1f + Range(0.0, 0.3);
            float life = Range(0.2, 0.4);
            Vector2 at = new Vector2(_origin.x + Range(-3.0, 3.0), 0f);
            at.y = _origin.y + Range(-3.0, 3.0);
            Vector2 velocity = new Vector2(Range(-14.0, 14.0) + _dir.x * 12f, 0f);
            velocity.y = Range(-40.0, -14.0);
            int shape = SprayShapes[PickIndex(3)];
            int color = 0 == PickIndex(2) ? Yellow : Orange;
            Put(motes, birth, life, at, velocity, 2f, 0f, new Vector4(0f, 0f, 0f, Info(0, shape, color)), new Vector4(0f, 0f, 0f, 1f));
        }
    }

    // _angle 안에서 _dir 쪽으로 뿌린다. 열에 서넛은 뭉치로 튄다
    private void Spray(float _birth, Vector2 _at, Vector2 _dir, int _count, float _angle, float _speedMin, float _speedMax)
    {
        for (int i = 0; i < _count; i++)
        {
            double a = Next(-_angle, _angle);
            double v = Next(_speedMin, _speedMax);
            double c = Math.Cos(a), n = Math.Sin(a);

            Mote m = default;
            bool bFat = Next() < 0.35;
            float life = 0f;
            if (bFat)
            {
                m.members = FatCounts[PickIndex(FatCounts.Length)];
                m.size = 1 + PickIndex(2);
                life = Range(0.3, 0.52);
                m.drag = 6f;
                m.color = Cooling;
                SetCooling(ref m, 0.06, 0.2, 1f);
            }
            else
            {
                m.members = 1;
                m.size = ThinSizes[PickIndex(ThinSizes.Length)];
                m.drag = 5f;
                m.gravity = 60f;
                m.color = -1; // 뜨거운 색 하나
            }
            m.birth = _birth + Range(0.0, 0.02);
            float ownLife = Range(0.2, 0.45);
            m.life = bFat ? life : ownLife;
            m.x = _at.x + Range(-3.0, 3.0);
            m.y = _at.y + Range(-3.0, 3.0);
            m.vx = (float)((_dir.x * c - _dir.y * n) * v);
            m.vy = (float)((_dir.y * c + _dir.x * n) * v * 0.88);
            m.shape = SprayShapes[PickIndex(SprayShapes.Length)];
            Add(m);
        }
    }

    private void SetCooling(ref Mote _mote, double _white, double _hot, float _scale)
    {
        _mote.t1 = (float)(_white * Next(0.6, 1.3)) * _scale;
        _mote.t2 = (float)(_hot * Next(0.8, 1.3)) * _scale;
        _mote.t3 = (float)(_hot * Next(1.7, 2.3)) * _scale;
    }

    // 입자 하나를 넣는다. 뭉치면 둘레에 1칸짜리를 더 붙인다
    private void Add(in Mote _mote)
    {
        Next(); // 시안과 같은 순서를 지키는 빈 뽑기(기본 위상)
        int hot = HotColors[PickIndex(HotColors.Length)];
        int color = 0 > _mote.color ? hot : _mote.color;

        for (int i = 0; i < _mote.members; i++)
        {
            float w = i / (float)Math.Max(1, _mote.members - 1);
            float phase = (float)Math.Floor(Next(0.0, 9999.0));
            float birth = _mote.birth, life = _mote.life, x = _mote.x, y = _mote.y, vx = _mote.vx, vy = _mote.vy;
            int shape = _mote.shape;
            float size = _mote.size;
            if (0 < i)
            {
                double a = Next(0.0, Math.PI * 2.0);
                float m = Range(0.8, 3.4);
                float ox = (float)Math.Cos(a) * m, oy = (float)Math.Sin(a) * m;
                float v = 1f - 0.42f * w + Range(-0.05, 0.05);
                float t = Range(-0.09, 0.09);
                shape = MemberShapes[PickIndex(MemberShapes.Length)];
                size = 1f;
                birth += i * 0.004f;
                life *= Mathf.Lerp(1f, 0.55f, w) * Range(0.85, 1.1);
                x += ox * 0.6f;
                y += oy * 0.6f;
                vx = _mote.vx * v - _mote.vy * t;
                vy = _mote.vy * v + _mote.vx * t;
            }
            Put(embers, birth, life, new Vector2(x, y), new Vector2(vx, vy), _mote.drag, _mote.gravity,
                new Vector4(_mote.t1, _mote.t2, _mote.t3, Info(0, shape, color)), new Vector4(_mote.sway, _mote.swayRate, phase, size));
        }
    }

    private static double Smooth(int _s, double _step, int _a, int _b)
    {
        double u = _s / _step;
        int k = (int)Math.Floor(u);
        double f = u - k;
        double e = f * f * (3.0 - 2.0 * f);
        double from = Hash(_a, k, _b);
        return from + (Hash(_a, k + 1, _b) - from) * e;
    }

    private static float Info(int _kind, int _shape, int _color) => _kind + _shape * 2 + _color * 8;

    // ── 섬광 ──

    private void AddFlash(Flash _flash, int _order, bool _bFlip)
    {
        if (0 == freeFlashCount) return;
        SpriteRenderer sr = freeFlashes[--freeFlashCount];
        Material material = bOverheatPalette ? flashOverheat : flashNormal;
        if (sr.sharedMaterial != material) sr.sharedMaterial = material;
        sr.sortingOrder = _order;
        sr.transform.localScale = new Vector3(_bFlip ? -1f : 1f, 1f, 1f);
        _flash.renderer = sr;
        flashes[flashCount++] = _flash;
    }

    private void UpdateFlashes()
    {
        for (int i = flashCount - 1; i >= 0; i--)
        {
            Flash flash = flashes[i];
            float age = clock - flash.birth;
            float shown = flash.bMuzzle ? age * 0.95f : age;
            int columns = flash.bMuzzle ? MuzzleColumns : HitColumns;
            int frame = 0;
            while (frame < FrameTimes.Length && shown >= FrameTimes[frame]) frame++;
            if (frame >= columns)
            {
                ReleaseFlash(i);
                continue;
            }

            Sprite[] frames = flash.bMuzzle ? vfx.railMuzzleFrames : vfx.railHitFrames;
            Sprite sprite = frames[flash.row * columns + frame];
            if (flash.renderer.sprite != sprite) flash.renderer.sprite = sprite;
            // 나무 섬광은 뚫고 나가는 쪽으로 조금 밀린다
            Vector2 at = flash.bMuzzle ? flash.at : flash.at + flash.dir * Mathf.Min(6f, Mathf.Max(age, 0f) * 60f);
            flash.renderer.transform.position = new Vector3(Mathf.Floor(at.x + 0.5f) / 32f, -Mathf.Floor(at.y + 0.5f) / 32f, 0f);
            if (!flash.renderer.enabled) flash.renderer.enabled = true;
        }
    }

    private void ReleaseFlash(int _index)
    {
        SpriteRenderer sr = flashes[_index].renderer;
        sr.enabled = false;
        freeFlashes[freeFlashCount++] = sr;
        flashes[_index] = flashes[--flashCount];
    }

    // ── 고리 버퍼 ──

    private void SetPalette(bool _bOverheat)
    {
        if (bOverheatPalette == _bOverheat) return;
        bOverheatPalette = _bOverheat;
        // 색은 재질에 있으므로 바뀌면 남은 것을 지운다(과열 여부는 숲 안에서 바뀌지 않는다)
        Clear();
        Material material = _bOverheat ? particleOverheat : particleNormal;
        dust.renderer.sharedMaterial = material;
        smoke.renderer.sharedMaterial = material;
        embers.renderer.sharedMaterial = material;
        motes.renderer.sharedMaterial = material;
    }

    private Ring NewRing(string _name, int _capacity, int _layerId, int _order)
    {
        Ring ring = new Ring { capacity = _capacity, vertices = new Vertex[_capacity * 4], ends = new float[_capacity] };

        Mesh mesh = new Mesh { name = _name };
        mesh.MarkDynamic();
        mesh.SetVertexBufferParams(_capacity * 4,
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float32, 4));
        mesh.SetVertexBufferData(ring.vertices, 0, 0, ring.vertices.Length, 0, UploadFlags);
        ushort[] indices = new ushort[_capacity * 6];
        for (int i = 0; i < _capacity; i++)
        {
            int v = i * 4, k = i * 6;
            indices[k] = (ushort)v;
            indices[k + 1] = (ushort)(v + 1);
            indices[k + 2] = (ushort)(v + 2);
            indices[k + 3] = (ushort)v;
            indices[k + 4] = (ushort)(v + 2);
            indices[k + 5] = (ushort)(v + 3);
        }
        mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt16);
        mesh.SetIndexBufferData(indices, 0, 0, indices.Length, UploadFlags);
        mesh.subMeshCount = 1;
        mesh.SetSubMesh(0, new SubMeshDescriptor(0, 0), UploadFlags);
        // 자리는 셰이더가 정하므로 화면 밖 판단으로 꺼지지 않게 넓게 잡는다
        mesh.bounds = new Bounds(Vector3.zero, new Vector3(4000f, 4000f, 10f));
        ring.mesh = mesh;

        GameObject go = new GameObject(_name);
        go.transform.SetParent(root, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = particleNormal;
        renderer.sortingLayerID = _layerId;
        renderer.sortingOrder = _order;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.enabled = false;
        ring.renderer = renderer;
        return ring;
    }

    private void Put(Ring _ring, float _birth, float _life, Vector2 _at, Vector2 _velocity, float _drag, float _gravity, in Vector4 _c, in Vector4 _d)
    {
        Vertex vertex = new Vertex
        {
            a = new Vector4(_at.x, _at.y, _velocity.x, _velocity.y),
            b = new Vector4(_birth, _life, _drag, _gravity),
            c = _c,
            d = _d,
        };
        int first = _ring.next * 4;
        _ring.vertices[first] = vertex;
        _ring.vertices[first + 1] = vertex;
        _ring.vertices[first + 2] = vertex;
        _ring.vertices[first + 3] = vertex;
        _ring.ends[_ring.next] = _birth + _life;
        // 고리가 가득 차면 가장 오래된 칸을 덮어쓴다
        if (_ring.capacity > _ring.count) _ring.count++;
        else _ring.tail = (_ring.tail + 1) % _ring.capacity;
        if (0 == _ring.dirty) _ring.dirtyFrom = _ring.next;
        _ring.next = (_ring.next + 1) % _ring.capacity;
        if (_ring.capacity > _ring.dirty) _ring.dirty++;
        _ring.end = Mathf.Max(_ring.end, _birth + _life);
    }

    // 새로 쓴 칸을 올리고, 다 꺼진 앞쪽 칸을 뺀 구간만 그린다. 살아 있는 것이 있으면 true.
    private bool Upload(Ring _ring)
    {
        while (0 < _ring.count && _ring.ends[_ring.tail] <= clock)
        {
            _ring.tail = (_ring.tail + 1) % _ring.capacity;
            _ring.count--;
        }
        if (0 == _ring.count || _ring.end <= clock)
        {
            Clear(_ring);
            return false;
        }

        if (0 < _ring.dirty)
        {
            int from = _ring.dirty >= _ring.capacity ? 0 : _ring.dirtyFrom;
            int head = Mathf.Min(_ring.dirty, _ring.capacity - from);
            _ring.mesh.SetVertexBufferData(_ring.vertices, from * 4, from * 4, head * 4, 0, UploadFlags);
            if (head < _ring.dirty) _ring.mesh.SetVertexBufferData(_ring.vertices, 0, 0, (_ring.dirty - head) * 4, 0, UploadFlags);
            _ring.dirty = 0;
        }
        _ring.renderer.sharedMaterial.SetFloat(ClockId, clock);
        // 구간이 고리 끝을 넘으면 고리 전체를 그린다
        bool bWrapped = _ring.capacity < _ring.tail + _ring.count;
        _ring.mesh.SetSubMesh(0, new SubMeshDescriptor(bWrapped ? 0 : _ring.tail * 6, (bWrapped ? _ring.capacity : _ring.count) * 6), UploadFlags);
        if (!_ring.renderer.enabled) _ring.renderer.enabled = true;
        return true;
    }

    // 다음에 쓸 때 처음 칸부터 다시 채운다. 남은 정점은 그리는 구간 밖이라 다시 쓰일 때 덮인다.
    private static void Clear(Ring _ring)
    {
        _ring.next = _ring.tail = _ring.count = _ring.dirty = _ring.dirtyFrom = 0;
        _ring.end = 0f;
        if (_ring.renderer.enabled) _ring.renderer.enabled = false;
    }
}
