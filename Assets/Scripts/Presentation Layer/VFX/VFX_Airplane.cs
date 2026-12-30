using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// 프로펠러기의 탑승 먼지, 배기 연기, 불꽃, 바닥 먼지를 32 PPU 픽셀 칸으로 그린다.
    /// 모든 그림은 시각만으로 정해지는 식이라 상태를 쌓지 않는다. 시각은 AirplaneMotion이 넘긴다.
    ///
    /// 수치와 식은 Docs/Roguelike/_Work/AirplaneFx/sim.js와 같다. 좌표는 시안의 화면 칸(비행기 그림 왼쪽 위 = 151, 49)으로
    /// 계산해 같은 자리에서 반올림한 뒤 게임 칸(x = 그림 x - 72, y = 84 - 그림 y)으로 옮긴다. 난수 씨앗이 0이면 시안과 같은 칸이 나온다.
    ///
    /// 메쉬는 비행기 뒤(FxBack)와 앞(FxFront) 두 개다. 한 메쉬 안에서는 정점 순서가 그리는 순서다.
    /// 색은 정점 색에, 발광 세기는 정점 알파에 싣는다(BrandWrapGlow). 불꽃의 밝은 두 색만 빛난다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VFX_Airplane : MonoBehaviour
    {
        private enum PathKind
        {
            Cough,
            Bang,
            Wash
        }

        // 연기·먼지 덩어리 하나(시안 화면 칸). lowTone은 밑색, highTone은 왼쪽 위에 얹는 밝은 면이다.
        private struct Puff
        {
            public double x;
            public double y;
            public double radius;
            public int lowTone;
            public int highTone;
        }

        // 덩어리가 나이에 따라 지나가는 길. 종류에 따라 쓰는 값이 다르다.
        private struct Path
        {
            public PathKind kind;

            // Cough
            public double startTime;
            public double sweepTime;
            public bool bSwept;
            public double spread;
            public double drop;
            public double rise;
            public double phase;

            // Cough, Bang
            public double speed;

            // Bang
            public double directionX;
            public double directionY;

            // Wash
            public double start;
            public double reach;
            public double reachScale;
            public double side;
            public double height;
            public double life;
        }

        // ---------- AirplaneMotion과 함께 쓰는 시각표 (sim.js) ----------

        internal const double BoardShutTime = 0.16;
        internal const double SpinTime = 2.50;
        internal const double CatchTime = 2.70;
        internal const double EngineSeedTimeOffset = 3.1;
        internal static readonly double[] CoughTimes = { 0.10, 0.72, 0.92, 1.42, 1.92, 2.14 };
        internal static readonly double[] CoughPowers = { 1.0, 0.55, 0.9, 0.6, 1.0, 0.8 };

        // ---------- 좌표 (시안 화면 칸) ----------

        private const double ArtOriginX = 151.0;
        private const double ArtOriginY = 49.0;
        private const int CellShiftX = 72;
        private const int CellBaseY = 84;
        private const double ExhaustX = 96.0;
        private const double ExhaustY = 78.0;
        private const double BodyAxisX = -0.926;
        private const double BodyAxisY = -0.377;
        private const double GroundAxisX = -0.894;
        private const double GroundAxisY = -0.447;
        private const float PixelsPerUnit = 32.0f;

        // 그려질 수 있는 범위(게임 칸). 씨앗을 바꿔 가며 잰 범위(x -169~52, y -19~101)보다 넉넉하게 잡았다.
        private const int CullMinX = -360;
        private const int CullMaxX = 80;
        private const int CullMinY = -40;
        private const int CullMaxY = 200;

        // 시동이 걸린 뒤 계속 나오는 바닥 먼지. 처음 시안보다 개수는 3.2배, 크기는 1.45배다.
        private const double WashFlowInterval = 0.036 / 3.2;
        private const double WashFlowScale = 1.45;

        private const int SeedStride = 100003;
        // 한 번에 모으는 덩어리의 최대 수: 바닥 먼지 한쪽 (큰 것 46 + 흐름 85) x 6 = 786, 배기 연기와 펑 (37 + 26) x 6 = 378.
        private const int PuffCapacity = 1024;
        // 씨앗 12개로 40초를 그렸을 때 최대 쿼드 수는 뒤 763, 앞 1275였다.
        private const int BackQuadBudget = 1536;
        private const int FrontQuadBudget = 2560;

        // ---------- 색 ----------

        private const int DustTone = 0;
        private const int LightTone = 2;
        private const int MidTone = 4;
        private const int DarkTone = 6;
        private const int FlameTone = 8;

        // 불꽃의 발광 세기(정점 알파). 재질의 GlowMin 1 / GlowMax 2.2 기준으로 금색은 1.3배, 주황은 1.8배다.
        // 더 올리면 초록 성분까지 가득 차서 시안의 금색이 레몬색으로 뭉개진다.
        private const float GoldGlow = 0.25f;
        private const float OrangeGlow = 0.667f;

        private static readonly int[] ToneColors =
        {
            0xcfc4a2, 0xefe6c9,     // 먼지
            0xc9c6bd, 0xefece2,     // 옅은 연기
            0x8f8b84, 0xb5b1a8,     // 중간 연기
            0x4b4742, 0x6b665f,     // 검은 연기
            0xf5be4b, 0xe1690c, 0x781c06    // 불꽃
        };

        private static readonly PixelQuadBuffer backBuffer = new PixelQuadBuffer(BackQuadBudget);
        private static readonly PixelQuadBuffer frontBuffer = new PixelQuadBuffer(FrontQuadBudget);
        private static readonly Puff[] puffs = new Puff[PuffCapacity];
        private static int puffCount;

        //외부 의존성
        [SerializeField] private MeshFilter backFilter;
        [SerializeField] private MeshRenderer backRenderer;
        [SerializeField] private MeshFilter frontFilter;
        [SerializeField] private MeshRenderer frontRenderer;

        //내부 의존성
        private readonly Color32[] tones = new Color32[ToneColors.Length];
        private Mesh backMesh;
        private Mesh frontMesh;
        private Vector3 cullCenter;
        private Vector3 cullSize;
        private bool isInitialized;

        //상태 변수
        private int boardPlayCount;
        private int enginePlayCount;
        private int boardSeed;
        private int engineSeed;
        private int lastTick = int.MinValue;
        private float tickPhase;
        private int backVertexCount = -1;
        private int frontVertexCount = -1;
        private ulong backHash;
        private ulong frontHash;

        /// <summary>
        /// 탑승 연출을 새로 시작한다. 첫 재생은 시안과 같은 씨앗이고 그다음부터 씨앗이 바뀐다.
        /// </summary>
        public void BeginBoarding()
        {
            boardSeed = unchecked(boardPlayCount * SeedStride);
            boardPlayCount++;
            RestartClock();
        }

        /// <summary>
        /// 시동 연출을 새로 시작한다. 첫 재생은 시안과 같은 씨앗이고 그다음부터 씨앗이 바뀐다.
        /// </summary>
        public void BeginEngine()
        {
            engineSeed = unchecked(enginePlayCount * SeedStride);
            enginePlayCount++;
            RestartClock();
        }

        /// <summary>
        /// 주어진 시각의 그림을 그린다. 초당 30번만 다시 계산한다.
        /// </summary>
        /// <param name="_boardTime">탑승 시작 뒤 지난 시간. 음수면 없음.</param>
        /// <param name="_engineTime">시동 시작 뒤 지난 시간. 음수면 없음.</param>
        /// <param name="_engineStopTime">시동을 끈 시각(시동 시작 기준). 음수면 켜져 있음. 이 시각 뒤에는 새 입자가 나오지 않는다.</param>
        public void Render(double _boardTime, double _engineTime, double _engineStopTime)
        {
            EnsureInitialized();

            if (0.0 > _boardTime && 0.0 > _engineTime)
            {
                Clear();
                return;
            }

            if (false == PixelVfxClock.ShouldStep(ref lastTick, tickPhase, PixelVfxClock.Rate))
                return;

            if (false == PixelVfxCulling.IsVisible(backFilter.transform.TransformPoint(cullCenter), cullSize))
                return;

            double limit = 0.0 <= _engineStopTime ? _engineStopTime : double.PositiveInfinity;

            backBuffer.Clear();
            frontBuffer.Clear();

            // 뒤: 뒷바퀴 먼지 -> 바닥 먼지
            if (0.0 <= _boardTime)
                DrawBoardingDust(backBuffer, _boardTime, false);

            if (0.0 <= _engineTime)
                DrawWashDust(backBuffer, _engineTime, limit, false);

            // 앞: 앞바퀴 먼지 -> 바닥 먼지 -> 배기 연기와 펑 -> 불꽃
            if (0.0 <= _boardTime)
                DrawBoardingDust(frontBuffer, _boardTime, true);

            if (0.0 <= _engineTime)
            {
                DrawWashDust(frontBuffer, _engineTime, limit, true);
                AddCoughs(_engineTime, limit);
                AddBang(_engineTime, limit);
                DrawCloud(frontBuffer);
                DrawFlame(frontBuffer, _engineTime, limit);
            }

            Apply(backBuffer, backMesh, backRenderer, ref backVertexCount, ref backHash);
            Apply(frontBuffer, frontMesh, frontRenderer, ref frontVertexCount, ref frontHash);
        }

        /// <summary>
        /// 그려 둔 것을 모두 감춘다.
        /// </summary>
        public void Clear()
        {
            if (null != backRenderer && true == backRenderer.enabled)
                backRenderer.enabled = false;

            if (null != frontRenderer && true == frontRenderer.enabled)
                frontRenderer.enabled = false;

            backVertexCount = -1;
            frontVertexCount = -1;
        }

        /// <summary>
        /// sim.js의 rnd(i, k)와 같은 0~1 해시.
        /// </summary>
        internal static double Rnd(int _index, int _channel)
        {
            unchecked
            {
                uint hash = (uint)(_index + 1) * 374761393u ^ (uint)(_channel + 7) * 668265263u;
                hash = (hash ^ (hash >> 13)) * 1274126177u;
                return (hash ^ (hash >> 16)) / 4294967296.0;
            }
        }

        /// <summary>
        /// sim.js의 spring(t, d, f, k)와 같은 감쇠 진동.
        /// </summary>
        internal static double Spring(double _time, double _duration, double _frequency, double _damping)
        {
            if (0.0 > _time || _duration < _time)
                return 0.0;

            return Math.Exp(-_damping * _time / _duration) * Math.Sin(_frequency * _time / _duration);
        }

        internal static double Clamp01(double _value)
        {
            return 0.0 > _value ? 0.0 : 1.0 < _value ? 1.0 : _value;
        }

        private void RestartClock()
        {
            lastTick = int.MinValue;
            tickPhase = PixelVfxClock.NextPhase();
        }

        private void EnsureInitialized()
        {
            if (true == isInitialized)
                return;

            isInitialized = true;
            backMesh = CreateMesh("VFX_AirplaneBack", backFilter, backRenderer, BackQuadBudget);
            frontMesh = CreateMesh("VFX_AirplaneFront", frontFilter, frontRenderer, FrontQuadBudget);

            cullCenter = new Vector3((CullMinX + CullMaxX) * 0.5f / PixelsPerUnit, (CullMinY + CullMaxY) * 0.5f / PixelsPerUnit, 0.0f);
            cullSize = new Vector3((CullMaxX - CullMinX) / PixelsPerUnit + 2.0f * PixelVfxCulling.MarginUnits,
                (CullMaxY - CullMinY) / PixelsPerUnit + 2.0f * PixelVfxCulling.MarginUnits, PixelVfxCulling.BoundsDepth);

            BuildTones();
        }

        private static Mesh CreateMesh(string _name, MeshFilter _filter, MeshRenderer _renderer, int _quadBudget)
        {
            Mesh mesh = new Mesh { name = _name };
            mesh.MarkDynamic();
            PixelQuadBuffer.ReserveMesh(mesh, _quadBudget);
            _filter.sharedMesh = mesh;

            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.enabled = false;
            return mesh;
        }

        // 정점 색은 셰이더가 그대로 출력하므로, 선형 색 공간에서는 sRGB 목표 색을 선형으로 바꿔 넣어야 화면에서 같은 색으로 보인다.
        private void BuildTones()
        {
            bool bLinear = ColorSpace.Linear == QualitySettings.activeColorSpace;

            for (int i = 0; i < ToneColors.Length; i++)
            {
                int hex = ToneColors[i];
                Color color = new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255);
                if (true == bLinear)
                    color = color.linear;

                // 불꽃의 밝은 두 색만 발광한다.
                color.a = FlameTone == i ? GoldGlow : FlameTone + 1 == i ? OrangeGlow : 0.0f;
                tones[i] = color;
            }
        }

        private void Apply(PixelQuadBuffer _buffer, Mesh _mesh, MeshRenderer _renderer, ref int _vertexCount, ref ulong _hash)
        {
            int count = _buffer.VertexCount;
            if (0 == count)
            {
                if (true == _renderer.enabled)
                    _renderer.enabled = false;

                _vertexCount = 0;
                return;
            }

            if (count != _vertexCount || _buffer.ContentHash != _hash)
            {
                _buffer.Upload(_mesh, 0);
                _vertexCount = count;
                _hash = _buffer.ContentHash;

                if (true == _buffer.TryGetLocalBounds(out Vector2 min, out Vector2 max))
                    _mesh.bounds = new Bounds((min + max) * 0.5f, max - min);
            }

            if (false == _renderer.enabled)
                _renderer.enabled = true;
        }

        // ---------- 탑승: 문이 닫히며 바퀴가 눌릴 때 나는 먼지 ----------

        private void DrawBoardingDust(PixelQuadBuffer _buffer, double _boardTime, bool _bFront)
        {
            if (true == _bFront)
                AddBoardingPuffs(_boardTime - 0.19, ArtOriginX + 76.0, ArtOriginY + 93.0, 12, 50, 1.15);
            else
                AddBoardingPuffs(_boardTime - 0.21, ArtOriginX + 30.0, ArtOriginY + 58.0, 6, 80, 0.7);

            DrawCloud(_buffer);
        }

        private void AddBoardingPuffs(double _time, double _x, double _y, int _count, int _seed, double _power)
        {
            for (int i = 0; i < _count; i++)
            {
                int index = unchecked(_seed + i + boardSeed);
                double age = _time - Rnd(index, 90) * 0.03;
                double life = 0.28 + Rnd(index, 91) * 0.26;
                if (0.0 > age || life < age)
                    continue;

                double ratio = age / life;
                int direction = 0 != i % 2 ? 1 : -1;
                double distance = (5.0 + Rnd(index, 92) * 15.0) * _power * (1.0 - Math.Exp(-8.0 * age));
                double x = _x + direction * distance;
                double y = _y + (Rnd(index, 93) - 0.5) * 4.0 - 3.0 * distance * 0.12 - 5.0 * age;
                double radius = (1.2 + Rnd(index, 94) * 2.3) * _power * (1.0 - Math.Pow(ratio, 1.8));
                AddPuff(x, y, radius, DustTone, DustTone + 1);
            }
        }

        // ---------- 시동: 콜록거리는 배기 연기 ----------

        // 프로펠러 바람에 쓸려 가는 거리
        private static double Sweep(double _time, double _sweepTime)
        {
            double elapsed = Math.Max(0.0, _time - _sweepTime);
            return Math.Min(260.0, 620.0 * elapsed * elapsed);
        }

        private void AddCoughs(double _time, double _limit)
        {
            for (int k = 0; k < CoughTimes.Length; k++)
            {
                double start = CoughTimes[k];
                double power = CoughPowers[k];
                int count = (int)Math.Floor(3.0 + 4.0 * power + 0.5);

                for (int i = 0; i < count; i++)
                {
                    int number = k * 20 + i;
                    int index = unchecked(number + engineSeed);
                    double delay = Rnd(index, 1) * 0.09;
                    double age = _time - start - delay;
                    if (0.0 > age || _limit < start + delay)
                        continue;

                    double life = 1.15 + Rnd(index, 2) * 0.75;
                    double sweepTime = SpinTime + 0.12 + Rnd(index, 9) * 0.1;
                    // 프로펠러가 빨라지기 전에 껐다면 바람이 일지 않는다.
                    bool bSwept = sweepTime <= _limit;
                    double wind = true == bSwept ? Sweep(_time, sweepTime) : 0.0;
                    double gone = 0.0 < wind ? Clamp01((_time - SpinTime - 0.15) / 0.42) : 0.0;
                    if (life < age || 1.0 <= gone)
                        continue;

                    double ratio = age / life;
                    double radius = (1.2 + power * (1.6 + Rnd(index, 4) * 2.6) * Math.Sqrt(Clamp01(age / 0.35)))
                        * (1.0 - Math.Pow(ratio, 3.0)) * (1.0 - gone * 0.7);

                    Path path = new Path
                    {
                        kind = PathKind.Cough,
                        startTime = start,
                        sweepTime = sweepTime,
                        bSwept = bSwept,
                        speed = (16.0 + Rnd(index, 3) * 22.0) * power,
                        spread = Rnd(index, 5),
                        drop = Rnd(index, 6),
                        rise = Rnd(index, 7),
                        phase = number
                    };

                    AddClump(index, in path, age, radius * 0.86, 0 != k % 2 ? LightTone : MidTone, 6.0 < wind);
                }
            }
        }

        // ---------- 시동: 펑 하고 터지는 연기와 불꽃 ----------

        private void AddBang(double _time, double _limit)
        {
            double elapsed = _time - CatchTime;

            for (int i = 0; i < 26; i++)
            {
                int index = unchecked(i + engineSeed);
                double delay = Rnd(index, 31) * 0.10;
                double age = elapsed - delay;
                if (0.0 > age || _limit < CatchTime + delay)
                    continue;

                double life = 0.42 + Rnd(index, 32) * 0.42;
                if (life < age)
                    continue;

                double ratio = age / life;
                double angle = (Rnd(index, 34) - 0.5) * 0.62;
                double cos = Math.Cos(angle);
                double sin = Math.Sin(angle);
                double radius = (2.2 + Rnd(index, 35) * 4.6) * Math.Sqrt(Clamp01(age / 0.12)) * (1.0 - Math.Pow(ratio, 2.4));

                Path path = new Path
                {
                    kind = PathKind.Bang,
                    speed = 60.0 + Rnd(index, 33) * 110.0,
                    directionX = GroundAxisX * cos - GroundAxisY * sin,
                    directionY = GroundAxisY * cos + GroundAxisX * sin
                };

                int tone = 2 > i % 5 ? DarkTone : 4 > i % 5 ? MidTone : LightTone;
                AddClump(unchecked(i + 900 + engineSeed), in path, age, radius * 0.85, tone, true);
            }
        }

        private void DrawFlame(PixelQuadBuffer _buffer, double _time, double _limit)
        {
            DrawFlameBurst(_buffer, _time, _limit, CatchTime - 0.02, 64, 1.15, 41);
            DrawFlameBurst(_buffer, _time, _limit, 1.92, 12, 0.5, 51);
        }

        private void DrawFlameBurst(PixelQuadBuffer _buffer, double _time, double _limit, double _start, int _count, double _power, int _channel)
        {
            for (int i = 0; i < _count; i++)
            {
                int index = unchecked(i + engineSeed);
                double delay = Rnd(index, _channel) * 0.05;
                double age = _time - _start - delay;
                if (0.0 > age || _limit < _start + delay)
                    continue;

                double life = 0.10 + Rnd(index, _channel + 1) * 0.17 * _power;
                if (life < age)
                    continue;

                double ratio = age / life;
                double distance = (10.0 + Rnd(index, _channel + 2) * 24.0) * _power * (1.0 - Math.Exp(-13.0 * age));
                double angle = (Rnd(index, _channel + 3) - 0.5) * 1.0;
                double cos = Math.Cos(angle);
                double sin = Math.Sin(angle);
                double baseX = -0.86;
                double baseY = 0.36;
                double x = ArtOriginX + ExhaustX + (baseX * cos - baseY * sin) * distance;
                double y = ArtOriginY + ExhaustY + (baseY * cos + baseX * sin) * distance - 10.0 * age;
                int tone = FlameTone + (0.35 > ratio ? 0 : 0.7 > ratio ? 1 : 2);
                int width = 0.45 > ratio ? 2 : 1;
                AddPixels(_buffer, x - width / 2.0, y - width / 2.0, width, width, tone);
            }
        }

        // ---------- 땅을 훑고 지나가는 먼지 ----------

        private void DrawWashDust(PixelQuadBuffer _buffer, double _time, double _limit, bool _bFront)
        {
            for (int i = 0; i < 46; i++)
            {
                double start = SpinTime + 0.12 + 0.42 * Math.Pow(Rnd(unchecked(i + engineSeed), 60), 0.8);
                AddWashPuff(i, start, true, _time, _limit, _bFront);
            }

            int first = (int)Math.Max(0.0, Math.Floor((_time - 3.0 - 1.0) / WashFlowInterval));
            int last = (int)Math.Floor((_time - 3.0) / WashFlowInterval);
            for (int n = first; n <= last; n++)
                AddWashPuff(500 + n, 3.0 + n * WashFlowInterval, false, _time, _limit, _bFront);

            DrawCloud(_buffer);
        }

        private void AddWashPuff(int _number, double _start, bool _bBig, double _time, double _limit, bool _bFront)
        {
            double age = _time - _start;
            if (0.0 > age || _limit < _start)
                return;

            int index = unchecked(_number + engineSeed);
            double life = (true == _bBig ? 0.55 : 0.45) + Rnd(index, 61) * 0.5;
            if (life < age)
                return;

            double ratio = age / life;
            double side = (Rnd(index, 62) - 0.5) * 2.0;
            if ((0.12 < side) != _bFront)
                return;

            Path path = new Path
            {
                kind = PathKind.Wash,
                start = Rnd(index, 63) * 46.0 - 6.0,
                reach = true == _bBig ? 160.0 : 130.0,
                reachScale = 0.6 + Rnd(index, 64) * 0.6,
                side = side,
                height = (true == _bBig ? 9.0 : 6.0) * Rnd(index, 65),
                life = life
            };

            double radius = ((true == _bBig ? 1.8 : 1.1) + Rnd(index, 66) * (true == _bBig ? 3.4 : 2.2))
                * Math.Sqrt(Clamp01(age / 0.1)) * (1.0 - Math.Pow(ratio, 2.2)) * (true == _bBig ? 1.0 : WashFlowScale);

            AddClump(unchecked(_number + 1500 + engineSeed), in path, age, radius * 0.9, DustTone, true);
        }

        // ---------- 덩어리 ----------

        private static void PathPosition(in Path _path, double _age, out double _x, out double _y)
        {
            if (PathKind.Cough == _path.kind)
            {
                double eased = 1.0 - Math.Exp(-3.4 * _age);
                double wind = true == _path.bSwept ? Sweep(_path.startTime + _age, _path.sweepTime) : 0.0;
                _x = ArtOriginX + ExhaustX - _path.speed * eased * (0.75 + _path.spread * 0.5) + BodyAxisX * wind;
                _y = ArtOriginY + ExhaustY + 4.0 * eased * _path.drop - (7.0 + _path.rise * 9.0) * _age * _age * 0.9
                    - 4.0 * _age + BodyAxisY * wind + Math.Sin(_age * 3.0 + _path.phase) * 1.5;
            }
            else if (PathKind.Bang == _path.kind)
            {
                double distance = _path.speed * (1.0 - Math.Exp(-3.6 * _age));
                _x = ArtOriginX + ExhaustX + _path.directionX * distance;
                _y = ArtOriginY + ExhaustY + 4.0 + _path.directionY * distance * 0.7 - 12.0 * _age * _age;
            }
            else
            {
                double distance = _path.start + _path.reach * (1.0 - Math.Exp(-2.5 * _age)) * _path.reachScale;
                double lateral = _path.side * (7.0 + distance * 0.20);
                double height = _path.height * Math.Sin(Math.Min(1.0, _age / _path.life * 1.3) * Math.PI * 0.6);
                _x = ArtOriginX + 112.0 + GroundAxisX * distance - 0.894 * lateral;
                _y = ArtOriginY + 96.0 + GroundAxisY * distance + 0.447 * lateral - height;
            }
        }

        // 덩어리 하나: (바람에 실렸으면) 지나온 자리의 꼬리 3개, 옆에 붙는 혹 2개, 본체
        private static void AddClump(int _index, in Path _path, double _age, double _radius, int _tone, bool _bWind)
        {
            PathPosition(in _path, _age, out double x, out double y);
            if (0.5 > _radius)
                return;

            if (true == _bWind && 1.3 < _radius)
            {
                for (int k = 3; 0 < k; k--)
                {
                    PathPosition(in _path, Math.Max(0.0, _age - 0.022 * k), out double trailX, out double trailY);
                    AddPuff(trailX, trailY, _radius * (1.0 - 0.24 * k), _tone, _tone);
                }
            }

            if (2.0 < _radius)
            {
                for (int k = 0; k < 2; k++)
                {
                    double angle = Rnd(_index, 120 + k) * 6.28;
                    AddPuff(x + Math.Cos(angle) * _radius * 0.75, y + Math.Sin(angle) * _radius * 0.55,
                        _radius * (0.5 + Rnd(_index, 122 + k) * 0.25), _tone, _tone + 1);
                }
            }

            AddPuff(x, y, _radius, _tone, _tone + 1);
        }

        private static void AddPuff(double _x, double _y, double _radius, int _lowTone, int _highTone)
        {
            ref Puff puff = ref puffs[puffCount];
            puff.x = _x;
            puff.y = _y;
            puff.radius = _radius;
            puff.lowTone = _lowTone;
            puff.highTone = _highTone;
            puffCount++;
        }

        // 밑색을 모두 칠한 뒤 밝은 면을 왼쪽 위로 얹어 한 덩어리로 보이게 한다. 그린 뒤 목록을 비운다.
        private void DrawCloud(PixelQuadBuffer _buffer)
        {
            for (int i = 0; i < puffCount; i++)
                AddDisc(_buffer, puffs[i].x, puffs[i].y, puffs[i].radius, puffs[i].lowTone);

            for (int i = 0; i < puffCount; i++)
            {
                if (2.6 <= puffs[i].radius && puffs[i].highTone != puffs[i].lowTone)
                    AddDisc(_buffer, puffs[i].x - 1.0, puffs[i].y - 1.0, puffs[i].radius - 1.3, puffs[i].highTone);
            }

            puffCount = 0;
        }

        // ---------- 픽셀 ----------

        private void AddDisc(PixelQuadBuffer _buffer, double _x, double _y, double _radius, int _tone)
        {
            if (0.5 > _radius)
                return;

            int x = RoundCell(_x);
            int y = RoundCell(_y);

            if (1.0 > _radius)
            {
                AddCells(_buffer, x, y, 1, 1, _tone);
                return;
            }

            if (1.5 > _radius)
            {
                AddCells(_buffer, x, y, 2, 2, _tone);
                return;
            }

            int rows = (int)Math.Floor(_radius);
            for (int d = -rows; d <= rows; d++)
            {
                int halfWidth = (int)Math.Floor(Math.Sqrt(_radius * _radius - d * d) + 0.3);
                AddCells(_buffer, x - halfWidth, y + d, 2 * halfWidth + 1, 1, _tone);
            }
        }

        private void AddPixels(PixelQuadBuffer _buffer, double _x, double _y, int _width, int _height, int _tone)
        {
            AddCells(_buffer, RoundCell(_x), RoundCell(_y), _width, _height, _tone);
        }

        // 시안 화면 칸(왼쪽 위 기준, y 아래가 +)의 직사각형을 게임 칸으로 옮겨 넣는다.
        private void AddCells(PixelQuadBuffer _buffer, int _x, int _y, int _width, int _height, int _tone)
        {
            int left = _x - (int)ArtOriginX - CellShiftX;
            int top = CellBaseY - (_y - (int)ArtOriginY);
            _buffer.AddLocalRect(left, top - _height, left + _width, top, tones[_tone]);
        }

        // JavaScript의 Math.round와 같은 반올림
        private static int RoundCell(double _value)
        {
            return (int)Math.Floor(_value + 0.5);
        }

        private void OnDisable()
        {
            Clear();
        }

        private void OnDestroy()
        {
            if (null != backMesh)
                Destroy(backMesh);

            if (null != frontMesh)
                Destroy(frontMesh);
        }
    }
}
