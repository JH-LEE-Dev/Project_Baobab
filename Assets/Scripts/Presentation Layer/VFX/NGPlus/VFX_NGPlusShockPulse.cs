using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// [새 게임+ 전용] 벌목 로봇+ "감전 파동" 연출. RobotPierceSystem이 하나를 들고 모든 파동이 같이 쓴다.
/// 동작 하나하나는 번개처럼 짧게 번쩍이고, 서로 다른 장면을 이어 0.8초쯤을 채운다.
/// - 타격(0초): 꽉 찬 뾰족한 덩어리가 터져 끊기지 않은 고리로 밀려 나가고, 다 퍼진 뒤에 한꺼번에 끊어진다.
/// - 방전(0.02초): 고리 밑에서 번개가 사방으로 번쩍이고, 꺼졌다가 같은 길로 한 번 더 친다. 파동에 맞은 나무로도 친다.
/// - 나무 타기(0.17초): 굵은 번개가 밑동에서 우듬지로 치솟고, 발밑에서 작은 충격이 한 번 더 터진다.
/// - 순환(0.25초): 전류 두 줄기가 고리 둘레를 반대로 달려 맞은편에서 부딪치며 터진다.
/// - 잔전기(0.45초~): 맞은 나무에서 짧게 번쩍이고, 불티가 땅에서 튄다.
/// 범위 특성과 과열로 반지름이 커지면(범위 특성 5단계와 과열 150이면 기본의 6.25배) 꺾임만 크게 하고 테두리·섬광·번개는 오히려 가늘게 한다(2.5배에서 테두리 굵기 0.44배, 2.8배부터 0.4배로 멈춘다. 번개는 그 제곱근만큼). 화면을 덮지 않게 줄기 수도 조금만 늘린다.
/// 충격과 땅을 타는 번개는 바닥층(나무와 드론 아래), 나무를 타는 번개와 불티는 위층에 그린다.
/// 조각은 태어날 때 고리 버퍼에 한 번만 쓰고, 움직임과 식는 색은 NGPlusShockPulse 셰이더가 시간으로 계산한다.
/// 좌표는 화면 칸(32칸 = 1유닛, y 아래)이다. 버퍼는 만들 때 한 번 잡고, 살아 있는 것이 없으면 렌더러를 끈다. 시각 전용이다.
/// </summary>
public sealed class VFX_NGPlusShockPulse
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Vertex
    {
        public Vector4 a, b, c, d;
    }

    private const int Capacity = 4096;      // 층마다. 가득 차면 가장 오래된 조각을 덮어쓴다
    private const int GroundOrder = 20;     // 바닥층(ShockWave) 안에서의 차례
    private const int AirOrder = 29998;     // 위층(FlyingItem)에서 레일포 연기·입자 위. 번개가 연기에 묻히지 않는다
    private const float Drag = 20f;         // 충격이 잦아드는 빠르기(셰이더 식과 같다)
    private const float WaveDrag = 13f;     // 파동의 앞면이 잦아드는 빠르기. 충격보다 느려 밀려 나가는 것이 보인다
    private const float ArtRadius = NGPlusTuning.RobotPulseIsoRadius * 32f; // 모양을 맞춘 반지름(기본 파동, 칸). 이보다 넓으면 개수로 채운다
    private const int FullLinks = 5;        // 파동 하나에서 나무로 옮겨붙는 번개를 온전히 그리는 수
    private const int MainBolts = 3, ThinBolts = 5; // 땅으로 뻗는 굵은 줄기와 가는 줄기
    private const int ClimbBolts = 5;       // 나무를 타는 줄기
    private const int LapArcs = 3;          // 반 바퀴를 나누는 줄기 수
    private const float Shock = 0f, Bolt = 1f, Spark = 2f;
    private const MeshUpdateFlags UploadFlags = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontResetBoneBounds | MeshUpdateFlags.DontRecalculateBounds;

    private static readonly int ClockId = Shader.PropertyToID("_Clock");

    //외부 의존성
    private readonly Material normal, overheat;

    //내부 의존성
    private readonly Layer ground, air;

    //상태 변수
    private Layer target;   // 지금 조각을 넣는 층
    private float clock;
    private bool bOverheatPalette;
    private uint rng = 0x51ED270Bu;
    private int linked;                     // 마지막 파동에서 나무로 옮겨붙은 번개 수

    public VFX_NGPlusShockPulse(NGPlusVfxSet _vfx, Transform _root, int _groundLayerId, int _airLayerId)
    {
        normal = new Material(_vfx.pulseMaterial);
        overheat = new Material(null != _vfx.pulseOverheatMaterial ? _vfx.pulseOverheatMaterial : _vfx.pulseMaterial);
        ground = new Layer("ShockPulseGround", _root, _groundLayerId, GroundOrder, normal);
        air = new Layer("ShockPulseAir", _root, _airLayerId, AirOrder, normal);
        target = ground;
        Clear();
    }

    /// <summary>_at(밑동 칸)에서 가로 반지름 _radius칸(판정 반지름)인 파동을 터뜨린다.</summary>
    public void Play(Vector2 _at, float _radius, bool _bOverheat)
    {
        SetPalette(_bOverheat);
        target = ground;

        // wide = 기본보다 넓어진 배수(0이면 기본), core = 천천히 커지는 덩어리의 반지름
        float wide = Mathf.Max(0f, _radius / ArtRadius - 1f), spill = Mathf.Min(1f, wide);
        // bold = 꺾임과 마디가 커지는 배수, light = 테두리·섬광이 가벼워지는 배수, slim = 번개가 가늘어지는 배수(덜 줄여 뿌리 쪽 굵기를 남긴다). 커질수록 크게 꺾이되 가늘어져 화면을 덮지 않는다
        float bold = Bold(_radius), light = Light(_radius), slim = Mathf.Sqrt(light), core = Mathf.Min(_radius, ArtRadius * bold);
        linked = 0f < spill ? 0 : int.MinValue; // 기본 크기는 수를 세어 덜지 않는다

        // 방전: 고리 밑에서 튀어나와 앞지르는 번개. 굵은 것은 번쩍이고 꺼졌다가 같은 길로 한 번 더 치고, 그 사이를 가는 것들이 엇박으로 스친다.
        // 파동이 넓으면 굵은 줄기가 늘고 안쪽에서부터 뻗는다. 뿌리 자리와 때가 저마다 달라 바큇살로 보이지 않는다
        float turn = Next();
        // 파동의 앞면 안쪽은 번개 밑에 깔려 땅을 물들인다
        float rim = _radius + core * 0.04f, front = core * 1.04f * Mathf.Lerp(1f, 0.85f, (bold - 1f) * 1.1f), waveSeed = Seed(), heavy = Range(-Mathf.PI, Mathf.PI);
        Wave(_at, rim, front, waveSeed, heavy, light, -0.34f * light * light);
        int mains = MainBolts + Mathf.RoundToInt(wide * 0.33f), thins = ThinBolts;
        for (int i = 0; i < mains + thins; i++)
        {
            bool bMain = i < mains;
            float angle = bMain ? (i + turn + Range(-0.28f, 0.28f) * (1f + 0.7f * spill)) * (Mathf.PI * 2f / mains) : (i + turn + 0.5f + Range(-0.4f, 0.4f)) * (Mathf.PI * 2f / thins);
            // 똑바로 위아래로 뻗으면 막대기처럼 보여서 비스듬히 튼다
            float cos = Mathf.Cos(angle);
            Vector2 dir = new Vector2(Mathf.Abs(cos) < 0.45f ? (cos < 0f ? -0.45f : 0.45f) : cos, Mathf.Sin(angle) * 0.5f);
            float root = _radius * (bMain ? 0.6f - spill * Range(0.05f, 0.42f) : 0.6f + 0.2f * spill);
            float over = 0 == i ? Range(0.85f, 1.15f) : bMain ? Range(0.45f, 0.8f) : Range(0.25f, 0.65f);
            // 넓은 파동의 줄기는 범위 끝 언저리에서 저마다 다르게 멈춘다
            float reach = _radius + core * (over - spill * (bMain ? Range(0.35f, 0.9f) : 0.2f));
            float thick = (0 == i ? Range(8f, 9.5f) : bMain ? Range(5.5f, 7.5f) : Range(3f, 4.5f)) * slim;
            Vector2 from = _at + dir * root, to = _at + dir * reach;
            float more = Long(from, to);
            float seed = Seed(), amp = bold * Range(3.5f, 5.5f) * Mathf.Lerp(0.6f, 1f, Mathf.Abs(dir.y) * 2f), bow = Range(-7f, 7f) * (1f + 2f * more), fork = bMain || 0 == Pick(2) ? Range(0.3f, 0.6f) : 0f, side = Side();
            float delay = bMain ? 0.02f + 0.06f * i / mains : Range(0.05f, 0.2f), run = 0.03f + 0.03f * more;
            Lightning(from, to, delay, Range(0.08f, 0.115f) + 0.03f * more, thick, amp, bow, fork, side, run, 0.05f + 0.02f * more, seed, bold);
            if (false == bMain) continue;
            Lightning(from, to, delay + Range(0.115f, 0.135f) + 0.03f * more, 0.085f + 0.02f * more, thick * 0.75f, amp, bow, fork, side, run * 0.7f, 0.035f + 0.02f * more, seed, bold);
            // 끝이 땅에 닿는 순간 작게 번쩍이고 불티가 튄다
            Burst(to, Range(4.5f, 6.5f), delay + run - 0.005f, 0.085f, 1.6f, 2.2f, 1.6f);
            for (int s = 0; s < 2; s++) SparkOut(to, dir + new Vector2(Range(-0.5f, 0.5f), Range(-0.25f, 0.25f)), delay + run + Range(0f, 0.03f), 1f);
        }

        // 넓어진 안쪽을 짧은 방전이 여기저기서 번쩍이며 채운다. 고리가 지나간 자리부터 시작해 바깥으로 번진다
        int fills = Mathf.RoundToInt(wide * wide * 0.42f);
        for (int i = 0; i < fills; i++)
        {
            float part = Mathf.Sqrt(Mathf.Lerp(0.06f, 0.85f, (i + Next()) / fills)), angle = (i * 0.382f + turn + Range(-0.1f, 0.1f)) * (Mathf.PI * 2f);
            // 바깥쪽으로 비스듬히 흘러 바큇살도 고리도 되지 않는다
            float flow = angle + Side() * Range(0.5f, 1.3f), length = Range(26f, 48f) * bold;
            Vector2 from = Rim(_at, _radius * part, angle), to = from + new Vector2(Mathf.Cos(flow) * length, Mathf.Sin(flow) * length * 0.6f);
            float delay = 0.03f + Arrive(part) + Range(0f, 0.28f);
            Lightning(from, to, delay, Range(0.08f, 0.11f), Range(4f, 7.5f) * slim, Range(3.5f, 5f) * bold, Range(-6f, 6f) * bold, Range(0.3f, 0.6f), Side(), 0.025f, 0.045f, Seed(), bold);
            if (0 == (i & 1)) Burst(to, Range(4f, 6.5f), delay + 0.02f, 0.085f, 1.6f, 2.2f, 1.6f);
            else SparkOut(to, (to - from).normalized, delay + 0.03f, 1f);
        }

        // 순환: 한 점에서 갈라진 전류 두 줄기가 둘레를 반대로 달려, 맞은편에서 부딪치며 터진다. 둘레가 길면 토막 수를 늘린다
        int laps = Mathf.RoundToInt(LapArcs * (1f + wide * 0.8f));
        float start = Range(0f, Mathf.PI * 2f), step = Mathf.PI / laps, pace = (0.105f + 0.02f * wide) / laps;
        for (int i = 0; i < laps * 2; i++)
        {
            float way = 0 == (i & 1) ? 1f : -1f;
            int lap = i / 2;
            float a0 = start + way * step * lap, a1 = a0 + way * step * 1.1f;
            Vector2 from = Rim(_at, rim, a0), to = Rim(_at, rim, a1), axis = (to - from).normalized;
            float bow = Vector2.Dot(Rim(_at, rim, (a0 + a1) * 0.5f) - (from + to) * 0.5f, new Vector2(-axis.y, axis.x));
            Lightning(from, to, 0.25f + pace * lap, 0.1f, 7f * slim, 3.5f * bold, bow, 0f, 1f, 0.03f, 0.045f, Seed(), bold);
        }
        Vector2 clash = Rim(_at, rim, start + Mathf.PI);
        float meet = 0.25f + pace * laps;
        float spread = Range(0f, Mathf.PI * 2f);
        for (int i = 0; i < 3; i++)
        {
            float angle = spread + (i + Range(-0.25f, 0.25f)) * (Mathf.PI * 2f / 3f);
            Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.6f);
            Lightning(clash + dir * 4f, clash + dir * Range(17f, 26f) * bold, meet + Range(0f, 0.03f), 0.1f, Range(4f, 5.5f) * slim, 3.5f * bold, Range(-3f, 3f), 0.4f, Side(), 0.025f, 0.045f, Seed(), bold);
        }
        Burst(clash, ArtRadius * 0.34f, meet, 0.12f, 1.7f, 2.2f, 1.5f);

        // 타격은 번개보다 나중에 넣어 위에 그린다. 번개가 고리 밖으로만 보인다
        Wave(_at, rim, front, waveSeed, heavy, light, 1f);
        Burst(_at, ArtRadius * 0.62f * bold, 0.17f, 0.17f, 2f, 0.5f * light, 0.9f, ArtRadius * 0.62f);

        // 넓은 파동은 가운데가 다시 터질 때 번개 한두 줄기가 함께 뻗어 가운데와 테두리를 잇는다. 길이와 사이가 저마다 달라 바큇살이 되지 않는다
        int cores = Mathf.Min(Mathf.RoundToInt(wide * 0.6f), 2);
        for (int i = 0; i < cores; i++)
        {
            float angle = (i + turn + 0.35f + Range(-0.3f, 0.3f)) * (Mathf.PI * 2f / cores);
            Vector2 from = Rim(_at, core * 0.15f, angle), to = Rim(_at, _radius * Range(0.5f, 0.88f), angle + Range(-0.35f, 0.35f));
            float more = Long(from, to);
            Lightning(from, to, 0.165f + 0.02f * i, 0.12f + 0.03f * more, Range(6f, 8f) * slim, Range(4f, 5.5f) * bold, Range(-9f, 9f) * bold, Range(0.3f, 0.5f), Side(), 0.03f + 0.02f * more, 0.06f + 0.02f * more, Seed(), bold);
        }

        target = air;
        // 나무 타기: 굵은 줄기 하나가 밑동에서 우듬지로 치솟고, 가는 줄기들이 저마다 다른 높이까지 뒤따른다
        float lean = Side();
        int climbs = ClimbBolts;
        for (int i = 0; i < climbs; i++)
        {
            bool bMain = 0 == i;
            float side = 0 == (i & 1) ? lean : -lean;
            Lightning(_at + new Vector2(side * Range(0f, 7f), Range(-3f, 1f)), _at + new Vector2(side * Range(-4f, 15f), bMain ? Range(-52f, -44f) : Range(-44f, -24f)),
                bMain ? 0.17f : Range(0.2f, 0.4f), Range(0.085f, 0.125f), bMain ? 9.5f : Range(3.5f, 6.5f), Range(4f, 7f), side * Range(-2f, 9f),
                bMain || 0 == Pick(2) ? Range(0.3f, 0.55f) : 0f, side, 0.035f, 0.05f, Seed());
        }
        Linger(_at + new Vector2(0f, -16f), 4, 0.42f, 0.78f);

        for (int i = 0; i < 6; i++)
        {
            float angle = Range(0f, Mathf.PI * 2f);
            SparkOut(clash, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.5f), meet + 0.015f + Range(0f, 0.03f), 1.3f);
        }

        int sparks = Mathf.RoundToInt((14 + Pick(5)) * (1f + wide * 0.15f));
        for (int i = 0; i < sparks; i++)
        {
            float angle = Range(0f, Mathf.PI * 2f), part = Range(0.3f, 0.95f);
            Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.5f);
            SparkOut(_at + dir * (_radius * part), dir, Arrive(part) + Range(0f, 0.05f), 1f);
        }
    }

    /// <summary>파동에 맞은 나무로 옮겨붙는 번개. _tree는 나무 줄기 높이의 칸이다. Play 바로 뒤에 부른다.</summary>
    public void Link(Vector2 _at, Vector2 _tree, float _radius)
    {
        target = air;
        float dx = _tree.x - _at.x, dy = (_tree.y - _at.y) * 2f;
        // 충격보다 번개가 앞선다. 피해는 이미 들어갔으니 오래 늦추지 않는다
        float delay = 0.02f + Arrive(Mathf.Sqrt(dx * dx + dy * dy) / Mathf.Max(_radius, 1f)) * 0.3f;
        float light = Light(_radius), slim = Mathf.Sqrt(light), more = Long(_at, _tree), run = 0.025f + 0.03f * more, leave = 0.05f + 0.02f * more;
        float seed = Seed(), bow = Range(-6f, 6f) * (1f + 2f * more), fork = 0f < more ? Range(0.3f, 0.5f) : 0f;
        // 맞은 나무가 많으면 나무마다 한 줄기만 남긴다. 다 그리면 가운데가 면발처럼 엉킨다
        bool bFull = FullLinks > linked++;
        if (false == bFull) fork = 0f;
        Lightning(_at, _tree, delay, 0.1f + 0.03f * more, (7.5f + 1.5f * more) * slim, 5f, bow, fork, 1f, run, leave, seed);
        if (bFull) Lightning(_at, _tree, delay + 0.13f + 0.03f * more, 0.08f + 0.02f * more, (5f + more) * slim, 5f, bow, fork, 1f, run * 0.8f, 0.035f + 0.02f * more, seed);
        // 굵은 줄기 곁을 가는 줄기가 다른 길로 따라간다
        if (bFull) Lightning(_at, _tree + new Vector2(Range(-6f, 6f), Range(-8f, 4f)), delay + Range(0.03f, 0.08f), 0.09f + 0.03f * more, Range(3f, 4.5f) * slim, 6f, -bow * 1.4f, 0.4f, Side(), run, leave, Seed());
        Burst(_tree, 11f * light, delay + run, 0.12f, 1f, 2f, 1.1f);
        Linger(_tree, 3, delay + 0.26f, delay + 0.62f);
        for (int i = 0; i < 4; i++)
        {
            float angle = Range(0f, Mathf.PI * 2f);
            SparkOut(_tree, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.5f), delay + Range(0.04f, 0.08f), 1.3f);
        }
    }

    /// <summary>시계를 옮긴다. 일시정지(0) 동안은 그대로 멈춘다.</summary>
    public void Advance(float _deltaTime)
    {
        clock += _deltaTime;
    }

    /// <summary>이번 프레임의 새 조각을 올린다. 파동이 모두 터진 뒤(LateUpdate)에 부른다.</summary>
    public void Render()
    {
        bool bGround = ground.Trim(clock), bAir = air.Trim(clock);
        if (false == bGround && false == bAir)
        {
            // 모두 꺼지면 시계를 0으로 되돌려 float 정밀도를 지킨다
            if (0f != clock) Clear();
            return;
        }
        (bOverheatPalette ? overheat : normal).SetFloat(ClockId, clock);
        ground.Draw(bGround);
        air.Draw(bAir);
    }

    public void Clear()
    {
        clock = 0f;
        ground.Clear();
        air.Clear();
    }

    public void Dispose()
    {
        ground.Dispose();
        air.Dispose();
        Object.Destroy(normal);
        Object.Destroy(overheat);
    }

    // ── 조각 ──

    // 범위가 넓어질 때 꺾임이 커지는 배수와 굵기가 가벼워지는 배수. 기본 크기에서는 둘 다 1이고, 굵기는 중간 단계에서 이미 거의 다 얇아진다
    private static float Bold(float _radius) => Mathf.Pow(Mathf.Max(1f, _radius / ArtRadius), 0.35f);
    private static float Light(float _radius) => Mathf.Max(0.4f, Mathf.Pow(Mathf.Max(1f, _radius / ArtRadius), -0.9f));

    // 충격이 반지름의 _part 비율에 닿는 때(초)
    private static float Arrive(float _part) => -Mathf.Log(1f - Mathf.Clamp(_part, 0f, 0.93f)) / WaveDrag;

    // 줄기가 기본 파동에서 나오는 길이(60칸)를 넘어 길어진 정도(0~1). 셰이더의 휘청임과 같은 구간이다
    private static float Long(Vector2 _from, Vector2 _to) => Mathf.Clamp01((Vector2.Distance(_from, _to) - 60f) / 60f);

    // 덩어리로 터져 고리가 되고 찢어진다. _squash = 세로 눌림(땅 2, 서 있는 것 1), _scale = 띠와 뿔의 크기를 재는 반지름(0이면 _radius)
    private void Burst(Vector2 _at, float _radius, float _delay, float _life, float _squash, float _band, float _horn, float _scale = 0f)
    {
        if (0f >= _scale) _scale = _radius;
        Put(Shock, _delay, _life, Seed(), new Vector4(_at.x, _at.y, _radius, 0.34f * _scale / _radius),
            new Vector4(_squash, Range(-Mathf.PI, Mathf.PI), _band, Drag), new Vector4(_horn, _scale, _radius / _scale, 0f));
    }

    // 파동의 앞면(_part = 1)과 그 안쪽의 물든 땅(음수 = 진하기). 둘은 같은 씨앗으로 가장자리가 꼭 맞는다
    private void Wave(Vector2 _at, float _radius, float _scale, float _seed, float _heavy, float _light, float _part)
    {
        Put(Shock, 0f, 0.34f, _seed, new Vector4(_at.x, _at.y, _radius, 0.34f * _scale / _radius),
            new Vector4(2f, _heavy, 0.42f * _light, WaveDrag), new Vector4(0.5f * Mathf.Sqrt(_light), _scale, _radius / _scale, _part));
    }

    private void Lightning(Vector2 _from, Vector2 _to, float _delay, float _life, float _thick, float _amp, float _bow, float _fork, float _side, float _run, float _leave, float _seed, float _bold = 1f)
    {
        Put(Bolt, _delay, _life, _seed, new Vector4(_from.x, _from.y, _to.x, _to.y), new Vector4(_thick, _amp, _bow, _fork), new Vector4(_run, _leave, _side * _bold, 0f));
    }

    // 맞은 나무에 남아 짧게 스치는 전기
    private void Linger(Vector2 _at, int _count, float _from, float _to)
    {
        for (int i = 0; i < _count; i++)
        {
            float angle = Range(0f, Mathf.PI * 2f), length = Range(9f, 14f);
            Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            Vector2 middle = _at + new Vector2(Range(-6f, 6f), Range(-8f, 6f));
            Lightning(middle - dir * length, middle + dir * length, Mathf.Lerp(_from, _to, (i + Next()) / _count), 0.085f, 5f, 4f, Range(-5f, 5f), 0f, 1f, 0.02f, 0.035f, Seed());
        }
    }

    private void SparkOut(Vector2 _at, Vector2 _dir, float _delay, float _power)
    {
        float speed = Range(25f, 120f) * _power;
        float cool = Range(0.7f, 1.4f);
        Put(Spark, _delay, Range(0.28f, 0.66f), 0f, new Vector4(_at.x, _at.y, _dir.x * speed, _dir.y * speed),
            new Vector4(Range(35f, 95f) * _power, 380f, 2.5f, 0f), new Vector4(0.1f * cool, 0.26f * cool, 0.42f * cool, 0f));
    }

    // 땅 위 둘레의 한 점
    private static Vector2 Rim(Vector2 _at, float _radius, float _angle) => _at + new Vector2(Mathf.Cos(_angle) * _radius, Mathf.Sin(_angle) * _radius * 0.5f);

    private float Seed() => Mathf.Floor(Range(0f, 999f));
    private float Side() => 0 == Pick(2) ? -1f : 1f;

    private void Put(float _kind, float _delay, float _life, float _seed, in Vector4 _a, in Vector4 _c, in Vector4 _d)
    {
        float birth = clock + _delay;
        target.Put(new Vertex { a = _a, b = new Vector4(birth, _life, _kind, _seed), c = _c, d = _d }, birth + _life);
    }

    private void SetPalette(bool _bOverheat)
    {
        if (bOverheatPalette == _bOverheat) return;
        bOverheatPalette = _bOverheat;
        // 색은 재질에 있으므로 바뀌면 남은 것을 지운다(과열 여부는 숲 안에서 바뀌지 않는다)
        Clear();
        ground.SetMaterial(_bOverheat ? overheat : normal);
        air.SetMaterial(_bOverheat ? overheat : normal);
    }

    // ── 난수(본편과 같은 전역 Random을 건드리지 않는 자체 xorshift) ──

    private float Next()
    {
        rng ^= rng << 13;
        rng ^= rng >> 17;
        rng ^= rng << 5;
        return (rng & 0xFFFFFF) / 16777216f;
    }

    private float Range(float _min, float _max) => _min + (_max - _min) * Next();
    private int Pick(int _count) => Mathf.Min(_count - 1, (int)(Next() * _count));

    // ── 한 층: 조각을 담는 고리 버퍼와 그것을 그리는 렌더러 ──

    private sealed class Layer
    {
        private readonly Mesh mesh;
        private readonly MeshRenderer renderer;
        private readonly Vertex[] vertices = new Vertex[Capacity * 4];
        private readonly float[] ends = new float[Capacity];
        private int next, tail, count, dirtyFrom, dirty;
        private float end;

        public Layer(string _name, Transform _root, int _layerId, int _order, Material _material)
        {
            mesh = new Mesh { name = _name };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(Capacity * 4,
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float32, 4));
            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Length, 0, UploadFlags);
            ushort[] indices = new ushort[Capacity * 6];
            for (int i = 0; i < Capacity; i++)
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

            GameObject go = new GameObject(_name);
            go.transform.SetParent(_root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.sortingLayerID = _layerId;
            renderer.sortingOrder = _order;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.enabled = false;
        }

        public void SetMaterial(Material _material) => renderer.sharedMaterial = _material;

        public void Put(in Vertex _vertex, float _end)
        {
            int first = next * 4;
            vertices[first] = _vertex;
            vertices[first + 1] = _vertex;
            vertices[first + 2] = _vertex;
            vertices[first + 3] = _vertex;
            ends[next] = _end;
            if (Capacity > count) count++;
            else tail = (tail + 1) % Capacity;
            if (0 == dirty) dirtyFrom = next;
            next = (next + 1) % Capacity;
            if (Capacity > dirty) dirty++;
            end = Mathf.Max(end, _end);
        }

        /// <summary>앞에서부터 수명이 끝난 조각을 버린다. 그릴 것이 남았으면 true.</summary>
        public bool Trim(float _clock)
        {
            while (0 < count && ends[tail] <= _clock)
            {
                tail = (tail + 1) % Capacity;
                count--;
            }
            return 0 < count && end > _clock;
        }

        public void Draw(bool _bAlive)
        {
            if (false == _bAlive)
            {
                if (renderer.enabled) renderer.enabled = false;
                return;
            }
            if (0 < dirty)
            {
                int from = dirty >= Capacity ? 0 : dirtyFrom;
                int head = Mathf.Min(dirty, Capacity - from);
                mesh.SetVertexBufferData(vertices, from * 4, from * 4, head * 4, 0, UploadFlags);
                if (head < dirty) mesh.SetVertexBufferData(vertices, 0, 0, (dirty - head) * 4, 0, UploadFlags);
                dirty = 0;
            }
            // 구간이 고리 끝을 넘으면 고리 전체를 그린다
            bool bWrapped = Capacity < tail + count;
            mesh.SetSubMesh(0, new SubMeshDescriptor(bWrapped ? 0 : tail * 6, (bWrapped ? Capacity : count) * 6), UploadFlags);
            if (!renderer.enabled) renderer.enabled = true;
        }

        public void Clear()
        {
            next = tail = count = dirty = dirtyFrom = 0;
            end = 0f;
            if (null != renderer && renderer.enabled) renderer.enabled = false;
        }

        public void Dispose() => Object.Destroy(mesh);
    }
}
