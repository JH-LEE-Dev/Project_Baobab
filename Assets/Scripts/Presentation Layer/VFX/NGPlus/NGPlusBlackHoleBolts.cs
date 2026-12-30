using UnityEngine;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// [새 게임+ 전용] 블랙홀(VFX_NGPlusBlackHole)이 공격 범위 안의 땅에 내리꽂는 번개의 길. 보이기만 하고 판정은 없다.
    /// 길은 땅 위 자리와 높이를 가진 입체로 잡은 뒤 화면에 눕힌다: 검은 구의 겉면에서 튀어나와 허공으로 솟았다가 땅에 꽂히고, 꽂힌 자리에서 땅바닥을 기어 갈라진다.
    /// 굽이는 큰 것을 먼저 잡고 그 위에 반씩 작은 굽이를 얹는다. 줄기는 땅으로 갈수록 가늘어지고, 가지는 줄기가 가는 쪽으로 비스듬히 갈라진다. 꺼질 때는 구 쪽부터 땅 쪽으로 빠져나간다.
    /// 순식간에 꽂혀 번쩍이고, 거의 꺼졌다가 한 번 더 번쩍인 뒤 사라진다(통틀어 0.15초쯤).
    /// 시작과 끝은 끊기지 않는다: 구 겉면에 빛이 먼저 맺혔다가 거기서 뻗어 나오고, 땅에 닿으면 납작하게 번쩍이며 불꽃이 튄다.
    /// 앞쪽(화면 아래)으로 뻗은 마디는 굵고 구 앞을 지나며, 뒤쪽 마디는 가늘고 구에 가린다. 꽂힌 자리의 땅은 잠깐 밝아진다.
    /// 여기서는 마디의 자리와 시각만 정하고, 달려 나가기·잔 굽이·꺼지기는 NGPlusBlackHole 셰이더(종류 2)가, 땅의 빛은 NGPlusBlackHoleDust 셰이더가 그린다.
    /// </summary>
    internal sealed class NGPlusBlackHoleBolts
    {
        /// <summary>한꺼번에 그릴 수 있는 마디 수(셰이더의 BOLT_COUNT와 같아야 한다). 넘치면 오래된 것부터 덮는다.</summary>
        public const int SegmentCount = 384;
        /// <summary>한꺼번에 땅을 비추는 자리 수(셰이더의 LIGHT_COUNT와 같아야 한다).</summary>
        public const int LightCount = 10;

        // 앞 마디가 다음 마디로 넘어가는 시간(초, 셰이더의 BOLT_STEP과 같아야 한다)
        private const float StepDelay = 0.0015f;
        // 꺼질 때 한 마디가 빠져나가는 시간(초, 셰이더의 BOLT_TAIL과 같아야 한다)
        private const float TailDelay = 0.0015f;
        // 줄기와 가지의 가장 많은 마디 수(2의 거듭제곱)
        private const int TrunkSteps = 16;
        private const float LightTime = 0.16f;
        // 뻗기 전에 구 겉면에 빛이 맺히는 시간(초)
        private const float ChargeTime = 0.016f;
        // 마디 대신 그리는 것의 종류(셰이더의 BOLT_ROOT·BOLT_LAND·BOLT_SPARK와 같아야 한다)
        private const int RootSpot = 8;
        private const int LandSpot = 9;
        private const int Spark = 10;
        // 불꽃이 떨어지는 빠르기(px/초², 셰이더의 SPARK_FALL과 같아야 한다)
        private const float SparkFall = 420f;
        // 번개가 닿는 가장 먼 거리(공격 범위의 배수). 가지와 바닥을 기는 끝까지 이 안에 든다. 삼키는 나무에 꽂힐 때만 그 나무까지 간다.
        private const float ReachRatio = 0.7f;
        // 번개의 크기(줄기 굵기, 가지 길이, 시작점과 끝점의 빛에 함께 곱한다)
        private const float Size = 0.85f;
        // 단계마다 줄기의 굵기. 1단계는 가지 없는 한 줄기, 2단계는 끝에서만 갈라지고, 3단계는 굵고 꽂힌 자리에서 뿌리처럼 퍼진다.
        private static readonly float[] WidthByTier = { 0.7f, 0.7f, 0.85f, 1f };
        // 잔 굽이가 다음 모양으로 흘러가는 시간(초)
        private const float RippleTime = 0.11f;

        private static readonly int BoltLineID = Shader.PropertyToID("_BoltLine");
        private static readonly int BoltTimeID = Shader.PropertyToID("_BoltTime");
        private static readonly int BoltClockID = Shader.PropertyToID("_BoltClock");
        private static readonly int BoltGroundID = Shader.PropertyToID("_BoltGround");
        private static readonly int BoltLightID = Shader.PropertyToID("_BoltLight");

        // 자리는 블랙홀 아래 땅에서 잰 화면 px, 시각은 블랙홀이 열린 뒤 초다
        private readonly Vector4[] lines = new Vector4[SegmentCount];
        private readonly Vector4[] times = new Vector4[SegmentCount];
        // 꽂힌 자리 xy, 번지는 반지름, 시각 / 세기
        private readonly Vector4[] lands = new Vector4[LightCount];
        private readonly float[] landPowers = new float[LightCount];
        private readonly Vector4[] lights = new Vector4[LightCount];
        private readonly Vector3[] path = new Vector3[TrunkSteps + 1];
        private readonly Vector3[] branch = new Vector3[TrunkSteps + 1];
        private System.Random random = new System.Random(1);
        private int nextSegment;
        private int nextLand;
        private float aliveUntil;
        private float lastAngle;
        private float range = 1f;
        private float reach = 1f;
        private float limit = 1f;
        private int tier = 1;
        private Vector2 flashWay = Vector2.up;
        private float flashAt;
        private float flashPower;

        public float Next() => (float)random.NextDouble();

        /// <summary>_range는 공격 범위의 가로 반지름(px), _tier는 단계(1~3)다.</summary>
        public void Begin(int _seed, float _range, int _tier)
        {
            tier = _tier;
            random = new System.Random(_seed);
            range = Mathf.Max(1f, _range);
            reach = range * ReachRatio;
            limit = reach;
            lastAngle = Next() * Mathf.PI * 2f;
            Clear();
        }

        public void Clear()
        {
            aliveUntil = -1f;
            flashAt = -100f;
            nextSegment = 0;
            nextLand = 0;
            for (int i = 0; i < SegmentCount; i++) times[i] = new Vector4(-100f, 0.01f, 1f, 0f);
            for (int i = 0; i < LightCount; i++) lands[i] = new Vector4(0f, 0f, 1f, -100f);
        }

        /// <summary>범위 안 땅 한 곳에 꽂힌다. _growth는 범위가 자란 비율이다. 바로 앞 번개와 다른 쪽을 고른다.</summary>
        public void Wander(Vector2 _ball, float _ballRadius, float _growth, float _width, float _now)
        {
            lastAngle += Mathf.Lerp(1.5f, 4.8f, Next());
            Vector2 land = OnGround(lastAngle, reach * _growth * Mathf.Sqrt(Mathf.Lerp(0.2f, 1f, Next())));
            Strike(_ball, _ballRadius, land, _width, _now);
        }

        /// <summary>_land(블랙홀 아래 땅에서 잰 화면 px)에 꽂힌다.</summary>
        public void Strike(Vector2 _ball, float _ballRadius, Vector2 _land, float _width, float _now)
        {
            Vector3 center = new Vector3(_ball.x, 0f, _ball.y);
            Vector3 land = new Vector3(_land.x, _land.y * 2f, 0f);
            Vector2 way = new Vector2(land.x - center.x, land.y);
            float distance = way.magnitude;
            if (distance < 4f) return;

            limit = Mathf.Max(reach, new Vector2(land.x, land.y).magnitude);

            way /= distance;
            _width *= Size * WidthByTier[tier];
            // 구의 겉면 가운데 그쪽을 보는 곳에서 튀어나온다. 위쪽에서 나온 것은 더 높이 솟는다.
            float up = Mathf.Lerp(-0.25f, 0.95f, Next());
            Vector3 at = center + new Vector3(way.x, way.y, up).normalized * _ballRadius;
            float lift = Mathf.Lerp(4f, 26f, Next()) + Mathf.Max(0f, up) * Mathf.Lerp(10f, 46f, Next());
            int steps = distance + lift > 90f ? TrunkSteps : TrunkSteps / 2;
            float life = Mathf.Lerp(0.08f, 0.105f, Next());
            Shape(path, steps, at, land, 0.17f);
            for (int i = 1; i < steps; i++)
            {
                // 처음에 솟고 끝에서 곤두박질친다
                float along = (float)i / steps;
                path[i].z = Mathf.Max(3f, path[i].z + lift * 4f * along * (1f - along));
                path[i] = Keep(path[i]);
            }
            Put(new Vector4(at.x, at.y * 0.5f + at.z, 0f, 0f), _now, ChargeTime + life + 0.02f, 4f * Size + 1.6f * _width, at.y, RootSpot);
            _now += ChargeTime;
            for (int i = 0; i < steps; i++)
            {
                float along = (float)i / steps;
                Add(path[i], path[i + 1], _now, life, i, _width * Mathf.Lerp(1.2f, 0.62f, along), 1);
            }

            // 가지가 좌우로 번갈아 갈라진다
            int forks = 1 == tier ? 0 : 2 == tier ? 1 + (Next() < 0.6f ? 1 : 0) : 2 + (Next() < 0.45f ? 1 : 0);
            float firstFork = 2 == tier ? 0.5f : 0.2f;
            float forkSpan = 2 == tier ? 0.3f : 0.6f;
            float side = Next() < 0.5f ? 1f : -1f;
            for (int i = 0; i < forks; i++)
            {
                int from = Mathf.Clamp(Mathf.RoundToInt(steps * (firstFork + (i + Next() * 0.8f) * forkSpan / forks)), 1, steps - 1);
                float left = 1f - (float)from / steps;
                Fork(path[from], way, side, distance * left * Size * Mathf.Lerp(0.45f, 0.8f, Next()) + 8f, _width * Mathf.Lerp(0.62f, 0.45f, 1f - left), _now, life, from);
                side = -side;
            }

            float landed = _now + steps * StepDelay;
            float first = Next() * Mathf.PI * 2f;
            int claws = 1 == tier ? 0 : 2 == tier ? 2 : 4 + (Next() < 0.5f ? 1 : 0);
            float clawReach = Size * (3 == tier ? 1.35f : 1f);
            for (int i = 0; i < claws; i++) Crawl(land, first + (i + (Next() - 0.5f) * 0.6f) * Mathf.PI * 2f / claws, clawReach * Mathf.Lerp(12f, 28f, Next()), 3 == tier ? 4 : 2, _now, life, steps);

            Put(new Vector4(land.x, land.y * 0.5f, 0f, 0f), landed, 0.14f, 6f * Size + 2.4f * _width, land.y, LandSpot);
            int sparks = 4 + (int)(Next() * 3f);
            for (int i = 0; i < sparks; i++)
            {
                // 튀어 올랐다가 땅에 다시 닿을 때까지 산다
                float angle = first + (i + Next() * 0.7f) * Mathf.PI * 2f / sparks;
                float speed = Mathf.Lerp(26f, 62f, Next());
                float rise = Mathf.Lerp(46f, 92f, Next());
                Put(new Vector4(land.x, land.y * 0.5f, Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed * 0.5f + rise), landed + 0.02f * Next(), 2f * rise / SparkFall, 1f, land.y, Spark);
            }

            lands[nextLand] = new Vector4(_land.x, _land.y, 40f + 9f * _width, landed);
            landPowers[nextLand] = Mathf.Clamp(0.32f * _width, 0.5f, 1.15f);
            nextLand = (nextLand + 1) % LightCount;
            aliveUntil = Mathf.Max(aliveUntil, landed + LightTime);

            Vector2 seen = new Vector2(way.x, way.y * 0.5f + up * 0.6f);
            if (seen.sqrMagnitude > 0.001f) flashWay = seen.normalized;
            flashAt = _now;
            flashPower = Mathf.Clamp01(_width * 0.33f);
        }

        /// <summary>마지막 번개가 구에서 튀어나온 쪽(화면).</summary>
        public Vector2 Way => flashWay;

        /// <summary>번개 빛을 받는 구의 옆면. xy = 빛이 오는 쪽, z = 세기.</summary>
        public Vector3 FlashAt(float _now)
        {
            float t = (_now - flashAt) / 0.15f;
            return t < 0f || t >= 1f ? Vector3.zero : new Vector3(flashWay.x, flashWay.y, flashPower * Flicker(t));
        }

        /// <summary>
        /// 그릴 값을 넘긴다. 남은 번개가 없으면 거짓이다. _back은 구 뒤, _front는 구 앞을 그리는 렌더러의 값이다.
        /// _scale이 1보다 작으면 그만큼 본체 쪽으로 끌려든다(오그라들 때).
        /// </summary>
        public bool Apply(MaterialPropertyBlock _back, MaterialPropertyBlock _front, Vector2 _groundPx, float _now, float _scale)
        {
            if (_now > aliveUntil) return false;

            Set(_back, _groundPx, _now, _scale, 0f);
            Set(_front, _groundPx, _now, _scale, 1f);
            return true;
        }

        /// <summary>땅이 밝아지는 자리를 넘긴다.</summary>
        public void ApplyLights(MaterialPropertyBlock _pool, Vector2 _groundPx, float _now)
        {
            for (int i = 0; i < LightCount; i++)
            {
                float t = (_now - lands[i].w) / LightTime;
                float power = t < 0f || t >= 1f ? 0f : landPowers[i] * Flicker(t);
                lights[i] = new Vector4(_groundPx.x + lands[i].x, _groundPx.y + lands[i].y, lands[i].z, power);
            }
            _pool.SetVectorArray(BoltLightID, lights);
        }

        private void Set(MaterialPropertyBlock _block, Vector2 _groundPx, float _now, float _scale, float _side)
        {
            _block.SetVectorArray(BoltLineID, lines);
            _block.SetVectorArray(BoltTimeID, times);
            _block.SetVector(BoltGroundID, _groundPx);
            _block.SetVector(BoltClockID, new Vector4(_now, _now / RippleTime, _scale, _side));
        }

        // 번쩍인 뒤 잦아들다가 한 번 되살아난다
        private static float Flicker(float _t)
        {
            float left = (1f - _t) * (1f - _t);
            return _t > 0.34f && _t < 0.48f ? left + 0.3f : left;
        }

        private static Vector2 OnGround(float _angle, float _distance) => new Vector2(Mathf.Cos(_angle) * _distance, Mathf.Sin(_angle) * _distance * 0.5f);

        // 땅에서 잰 거리가 한계를 넘으면 한계 위로 끌어들인다
        private Vector3 Keep(Vector3 _at)
        {
            float far = Mathf.Sqrt(_at.x * _at.x + _at.y * _at.y);
            return far <= limit ? _at : new Vector3(_at.x * limit / far, _at.y * limit / far, _at.z);
        }

        // 두 끝을 잇는 길. 가운데를 옆으로 밀고, 나뉜 두 쪽의 가운데를 다시 더 조금 밀기를 되풀이한다. _bend는 길이에 대한 첫 굽이의 크기다.
        private void Shape(Vector3[] _path, int _steps, Vector3 _from, Vector3 _to, float _bend)
        {
            _path[0] = _from;
            _path[_steps] = _to;
            Vector2 way = new Vector2(_to.x - _from.x, _to.y - _from.y).normalized;
            Vector3 across = new Vector3(-way.y, way.x, 0f);
            float size = Vector3.Distance(_from, _to) * _bend;
            for (int step = _steps; step > 1; step /= 2)
            {
                for (int i = 0; i < _steps; i += step)
                {
                    // 어중간하게 곧은 자리가 없도록 가운데 근처 값은 피한다
                    float push = Mathf.Lerp(0.35f, 1f, Next()) * (Next() < 0.5f ? 1f : -1f);
                    Vector3 middle = Vector3.Lerp(_path[i], _path[i + step], Mathf.Lerp(0.4f, 0.6f, Next()));
                    _path[i + step / 2] = middle + across * (push * size) + new Vector3(0f, 0f, (Next() - 0.5f) * size);
                }
                size *= 0.56f;
            }
        }

        // 줄기가 가는 쪽으로 비스듬히 갈라져 나와 아래로 처지며 가늘어진다
        private void Fork(Vector3 _from, Vector2 _way, float _side, float _reach, float _width, float _now, float _life, int _order)
        {
            float heading = Mathf.Atan2(_way.y, _way.x) + _side * Mathf.Lerp(0.35f, 0.8f, Next());
            Vector3 to = _from + new Vector3(Mathf.Cos(heading) * _reach, Mathf.Sin(heading) * _reach, -_from.z * Mathf.Lerp(0.3f, 0.9f, Next()));
            int steps = _reach > 44f ? 8 : 4;
            Shape(branch, steps, _from, to, 0.15f);
            for (int i = 1; i <= steps; i++)
            {
                branch[i].z = Mathf.Max(0f, branch[i].z);
                branch[i] = Keep(branch[i]);
            }
            for (int i = 0; i < steps; i++) Add(branch[i], branch[i + 1], _now, _life, _order + i, _width * Mathf.Lerp(1f, 0.4f, (float)i / steps), 0);
        }

        // 꽂힌 자리에서 땅바닥을 기어 퍼진다(높이가 없어 납작하게 눕는다)
        private void Crawl(Vector3 _land, float _angle, float _reach, int _steps, float _now, float _life, int _order)
        {
            Shape(branch, _steps, _land, _land + new Vector3(Mathf.Cos(_angle) * _reach, Mathf.Sin(_angle) * _reach, 0f), 0.16f);
            for (int i = 1; i <= _steps; i++)
            {
                branch[i].z = 0f;
                branch[i] = Keep(branch[i]);
            }
            for (int i = 0; i < _steps; i++) Add(branch[i], branch[i + 1], _now, _life, _order + i, 1f, 0);
        }

        // 땅 위 자리 xy와 높이 z로 된 마디를 화면에 눕혀 넣는다. 가까울수록 굵고 멀수록 가늘다. _order(줄기 뿌리에서 몇 번째인지) 차례로 켜지고 같은 차례로 꺼진다.
        private void Add(Vector3 _from, Vector3 _to, float _now, float _hold, int _order, float _width, int _sway)
        {
            float start = _now + _order * StepDelay;
            float life = _now + TrunkSteps * StepDelay * 0.5f + _hold + (_order + 1) * TailDelay - start;
            float depth = (_from.y + _to.y) * 0.5f;
            float width = Mathf.Max(1f, _width * Mathf.Lerp(1.3f, 0.68f, Mathf.InverseLerp(-range, range, depth)));
            Put(new Vector4(_from.x, _from.y * 0.5f + _from.z, _to.x, _to.y * 0.5f + _to.z), start, life, width, depth, _sway);
        }

        // _kind는 마디면 휘는 폭, 아니면 점의 종류다. _depth가 0보다 크면 구보다 뒤에 있다.
        private void Put(Vector4 _line, float _start, float _life, float _width, float _depth, int _kind)
        {
            lines[nextSegment] = _line;
            // 굵기가 음수면 구보다 뒤에 있는 마디다
            times[nextSegment] = new Vector4(_start, _life, _depth > 0f ? -_width : _width, _kind + Mathf.Lerp(0.02f, 0.98f, Next()));
            nextSegment = (nextSegment + 1) % SegmentCount;
            aliveUntil = Mathf.Max(aliveUntil, _start + _life);
        }
    }
}
