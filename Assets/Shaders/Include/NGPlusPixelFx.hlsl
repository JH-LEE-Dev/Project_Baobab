#ifndef NGPLUS_PIXEL_FX_INCLUDED
#define NGPLUS_PIXEL_FX_INCLUDED

// 새 게임+ 절차 연출 공용 도구. 본편 픽셀 이펙트(ShockWaveFx·OverheatShockWaveFx)와 같은 문법을 쓴다.
// - 픽셀은 월드 32PPU 격자에 찍는다(회전한 쿼드여도 픽셀은 화면 격자와 나란하다).
// - 출력은 불투명(색 x 발광 배율, 알파 1). 빈 픽셀은 버린다. 사라질 때는 반투명 대신 크기 줄이기·체커로 성기게 한다.
// - 팔레트 Vector의 a는 발광 세기(0 ~ 1)다. 흰 심지만 크게 빛나 블룸이 터지고, 색 픽셀은 거의 빛나지 않는다.
// 쿼드는 SpriteRenderer(1유닛 정사각 FullRect 스프라이트)를 늘려 쓴다. 묶여 그려지면 오브젝트 행렬이 단위 행렬이라
// 쿼드의 월드 축은 화면 미분으로 구하고, 중심은 C#이 픽셀 격자(1/32)에 맞춰 둔 값을 반올림해 되찾는다.

struct NGPlusAttributes
{
    float4 positionOS : POSITION;
    float4 color : COLOR;
    float2 uv : TEXCOORD0;
};

struct NGPlusVaryings
{
    float4 positionHCS : SV_POSITION;
    float4 color : COLOR;
    float2 uv : TEXCOORD0;
    float2 worldPos : TEXCOORD1;
};

NGPlusVaryings NGPlusVert(NGPlusAttributes input)
{
    NGPlusVaryings o = (NGPlusVaryings)0;
    o.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
    o.uv = input.uv;
    o.worldPos = TransformObjectToWorld(input.positionOS.xyz).xy;
    o.color = input.color * unity_SpriteColor;
    return o;
}

// 렌더러 색으로 넘긴 연출 값은 선형 색 공간 프로젝트에서 sRGB → 선형으로 바뀌어 들어온다. 넘긴 그대로의 값으로 되돌린다.
float3 NGPlusDecodeParams(float3 _c)
{
#if defined(UNITY_COLORSPACE_GAMMA)
    return _c;
#else
    float3 lo = _c * 12.92;
    float3 hi = 1.055 * pow(max(_c, 0.0), 1.0 / 2.4) - 0.055;
    return lerp(hi, lo, step(_c, 0.0031308));
#endif
}

// 쿼드의 월드 축(uv 0 → 1에 해당하는 월드 벡터)을 화면 미분으로 구한다.
void NGPlusQuadAxes(float2 _uv, float2 _world, out float2 _axisU, out float2 _axisV)
{
    float2 dUVx = ddx(_uv);
    float2 dUVy = ddy(_uv);
    float2 dWx = ddx(_world);
    float2 dWy = ddy(_world);
    float det = dUVx.x * dUVy.y - dUVy.x * dUVx.y;
    det = abs(det) > 1e-12 ? det : 1e-12;
    _axisU = (dWx * dUVy.y - dWy * dUVx.y) / det;
    _axisV = (dWy * dUVx.x - dWx * dUVy.x) / det;
}

// 쿼드 중심(월드). C#이 1/32 격자에 맞춰 두므로 픽셀 단위로 반올림해 조각마다 같은 값을 얻는다(픽셀 좌표 정수).
float2 NGPlusCenterPx(float2 _uv, float2 _world, float2 _axisU, float2 _axisV, float _ppu)
{
    float2 c = _world - _axisU * (_uv.x - 0.5) - _axisV * (_uv.y - 0.5);
    return round(c * _ppu);
}

float NGPlusHash(float _n)
{
    return frac(sin(_n * 12.9898) * 43758.5453);
}

float NGPlusHash2(float2 _p)
{
    return frac(sin(dot(_p, float2(127.1, 311.7))) * 43758.5453);
}

// 1픽셀 선(브레젠험 꼴): 선분 a → b(픽셀 좌표)에서 주축 방향으로 잰 거리가 반 픽셀 안이면 켠다.
// _halfThick = 0.5면 1픽셀, 1.0이면 2픽셀. 반환값은 선분 위 진행 비율(0 ~ 1), 선 밖이면 -1.
float NGPlusLinePx(float2 _p, float2 _a, float2 _b, float _halfThick)
{
    float2 ab = _b - _a;
    float len2 = max(dot(ab, ab), 1e-4);
    float k = dot(_p - _a, ab) / len2;
    if (k < 0.0 || k > 1.0) return -1.0;
    float2 q = _a + ab * k;
    float2 d = abs(_p - q);
    float major = max(abs(ab.x), abs(ab.y));
    // 주축이 x면 세로 거리, y면 가로 거리로 잰다(대각에서도 픽셀이 두 겹으로 붙지 않는다).
    float minor = abs(ab.x) >= abs(ab.y) ? d.y : d.x;
    return minor < _halfThick ? k : -1.0;
}

// 체커(2칸 중 1칸). 사라지는 마지막 단계에서 픽셀을 성기게 한다.
bool NGPlusChecker(float2 _px)
{
    return 0.0 == fmod(abs(_px.x + _px.y), 2.0);
}

// 30프레임 단위로 끊긴 전역 시간 박자(무늬 떨림용). 시간은 64초로 접어 sin 해시 정밀도를 지킨다.
float NGPlusTick30()
{
    return floor(frac(_Time.y / 64.0) * 64.0 * 30.0);
}

// ── 벌목 로봇+ 번개 경로 ──
// 새 게임+ 벌목 로봇+ 번개 창의 입체 경로. 번개(NGPlusRobotBolt)와 땅 빛(NGPlusRobotBoltLight)이 같은 식을 써서
// 땅에 비친 빛이 번개의 굽이를 그대로 따라가고, 땅으로 내리꽂히는 전기의 착지점이 맞는다.
// 거리는 모두 픽셀, 진행 거리 x는 화면에서 잰다.

static const float BOLT_TICK_FPS = 28.0; // 번개가 다시 떨리는 속도(본편 드론 레이저 jitterInterval 0.035초와 같다)
static const float BOLT_BEND_PX = 40.0;  // 큰 굽이 간격(땅 위)
static const float BOLT_ARC_PX = 62.0;   // 땅으로 내리꽂히는 전기가 돋을 수 있는 간격(땅 위)

// 꺾은선 잡음(-1 ~ 1). 곡선으로 다듬지 않아 마디가 각지게 꺾인다.
float NGPlusBoltKink(float _x, float _seed)
{
    float k = floor(_x);
    float a = NGPlusHash(k * 1.37 + _seed);
    float b = NGPlusHash((k + 1.0) * 1.37 + _seed);
    return lerp(a, b, _x - k) * 2.0 - 1.0;
}

// 진행 방향 간격은 세로로 날수록 짧아 보인다(가로 1 ~ 세로 약 1.6).
float NGPlusBoltShorten(float2 _dir)
{
    return lerp(1.0, sqrt(_dir.x * _dir.x + 4.0 * _dir.y * _dir.y), 0.6);
}

// 남은 전기(1 → 0). 식으면서 떨림이 잦아들어, 꺼질 때는 잔 굽이까지 제자리에 가만히 굳는다.
float NGPlusBoltLive(float _age)
{
    return 1.0 - smoothstep(0.07, 0.19, _age);
}

// 진행 거리 x에서 x = 땅 위 옆 위치(땅 픽셀), y = 기준 높이에서의 오르내림. 큰 굽이는 제자리, 잔 굽이는 두 박자마다 다시 튄다.
float2 NGPlusBoltPath(float _x, float _shorten, float _seed, float _slowTick, float _live)
{
    float bend = BOLT_BEND_PX / _shorten;
    float side = NGPlusBoltKink(_x / bend + 0.5, _seed) * 4.2 + lerp(NGPlusBoltKink(_x / 13.0, _seed * 1.7), NGPlusBoltKink(_x / 13.0, _seed * 1.7 + _slowTick * 3.7), _live) * 1.4;
    float rise = NGPlusBoltKink(_x / (bend * 0.8) + 0.2, _seed * 1.9) * 2.8 + lerp(NGPlusBoltKink(_x / 10.0, _seed * 2.9), NGPlusBoltKink(_x / 10.0, _seed * 2.9 + _slowTick * 2.3), _live) * 1.4;
    return float2(side, rise) * saturate(_x / 22.0); // 총구에는 붙어 있다
}

// 칸 k에서 땅으로 내리꽂히는 전기. x = 줄기에서 갈라지는 진행 거리, yz = 착지점(바로 아래 땅에서 벗어난 화면 픽셀), w = 1이면 켜짐.
float4 NGPlusBoltArc(float _k, float _shorten, float _seed, float _shotTime, float _overheat)
{
    float beat = floor(_shotTime * BOLT_TICK_FPS / 3.0 + NGPlusHash(_k * 2.9 + _seed)); // 세 박자씩 머물고, 칸마다 엇갈린다
    float at = (_k + 0.15 + 0.7 * NGPlusHash(_k * 5.3 + beat * 1.7 + _seed)) * BOLT_ARC_PX / _shorten;
    float2 land = (float2(NGPlusHash(_k * 7.1 + beat * 2.9 + _seed), NGPlusHash(_k * 3.7 + beat * 4.1 + _seed)) - 0.5) * float2(30.0, 13.0);
    float on = NGPlusHash(_k * 9.7 + beat * 6.3 + _seed) < lerp(0.42, 0.55, _overheat) && at > 26.0 ? 1.0 : 0.0;
    return float4(at, land, on);
}

// ── 벌목 로봇+ 포탄 (NGPlusRobotShell · NGPlusRobotShellImpact 공용) ──

// 부드러운 1차원 잡음(0 ~ 1)
float NGPlusNoise1(float _x)
{
    float k = floor(_x);
    float f = _x - k;
    return lerp(NGPlusHash(k * 1.31), NGPlusHash((k + 1.0) * 1.31), f * f * (3.0 - 2.0 * f));
}

// 부드러운 2차원 잡음(0 ~ 1), 두 겹
float NGPlusNoise2(float2 _p)
{
    float sum = 0.0;
    float weight = 0.67;
    [unroll] for (int i = 0; i < 2; i++)
    {
        float2 k = floor(_p);
        float2 f = _p - k;
        f = f * f * (3.0 - 2.0 * f);
        float a = lerp(NGPlusHash2(k), NGPlusHash2(k + float2(1.0, 0.0)), f.x);
        float b = lerp(NGPlusHash2(k + float2(0.0, 1.0)), NGPlusHash2(k + float2(1.0, 1.0)), f.x);
        sum += lerp(a, b, f.y) * weight;
        weight = 0.33;
        _p = _p * 2.1 + 17.3;
    }
    return sum;
}

// 초를 _fps 박자로 끊는다. 먼저 1/960초로 반올림해, 박자가 바뀌는 순간 픽셀마다 앞뒤 박자가 섞여 줄무늬가 생기는 것을 막는다.
float NGPlusStepTime(float _t, float _fps)
{
    return floor((round(_t * 960.0) + 0.25) * _fps / 960.0) / _fps;
}

// 연기 덩어리 하나가 이 픽셀에 보태는 짙기. 여러 개를 더하면 하나로 이어진 구름이 된다.
float NGPlusPuff(float2 _d, float _r)
{
    float f = saturate(1.0 - dot(_d, _d) / max(_r * _r, 0.25));
    return f * f;
}

// 4x4 베이어 문턱값(0 ~ 1)
float NGPlusBayer4(float2 _px)
{
    float2 a = fmod(abs(_px), 4.0);
    float2 hi = floor(a * 0.5);
    float2 lo = a - hi * 2.0;
    float h = fmod(hi.x * 2.0 + hi.y * 3.0, 4.0);
    float l = fmod(lo.x * 2.0 + lo.y * 3.0, 4.0);
    return (l * 4.0 + h + 0.5) / 16.0;
}

// 값(0 ~ 1)을 _steps 단계로 끊고, 단계가 바뀌는 자리만 좁게 디더로 푼다. _soft = 디더가 차지하는 폭(0 = 칼같은 경계, 1 = 전부 디더)
float NGPlusDitherStep(float _value, float _steps, float _soft, float2 _pix)
{
    return saturate(floor(_value * _steps + 0.5 + (NGPlusBayer4(_pix) - 0.5) * _soft) / _steps);
}

// 도트 연기. 부드럽게 비치는 대신 가까운 세 톤과 두 단계 옅기로 끊어 그리고, 경계만 디더로 풀어 딱딱해 보이지 않게 한다.
// _density = 덩어리 짙기 합, _lit = 위를 향한 정도(-1 ~ 1), _grain = 결을 뽑을 좌표, _k 0 → 1로 갈수록 결대로 흩어진다, _age = 나온 지 지난 시간(초, 갓 나오면 불빛이 남아 붉다).
half4 NGPlusSmoke(float _density, float _lit, float2 _grain, float _k, float _age, half3 _fire, half3 _smoke, float2 _pix)
{
    float n = NGPlusNoise2(_grain);
    float body = saturate(_density * lerp(0.9, 2.6, n)) * saturate(1.25 - 1.25 * _k * _k + (n - 0.6) * 3.6 * _k);
    float cover = NGPlusDitherStep(body, 2.0, 0.8, _pix);
    float tone = NGPlusDitherStep(0.5 + 0.5 * _lit + (n - 0.5) * 0.5, 2.0, 0.7, _pix);
    float warm = NGPlusDitherStep(1.0 - smoothstep(0.03, 0.13, _age), 3.0, 0.8, _pix);
    half3 color = lerp(_smoke * half3(0.7h, 0.7h, 0.76h), _smoke, (half)tone);
    return half4(lerp(color, _fire, (half)warm), (half)cover);
}

// 앞으로 뿜는 불길. _p = 뿜는 자리에서 (앞, 옆) 픽셀, _burn 0 → 1로 갈수록 뿌리부터 꺼진다. 반환값은 식은 정도(0 = 백열), 불 밖이면 -1.
float NGPlusBlast(float2 _p, float _length, float _halfWidth, float _burn, float _seed)
{
    float u = _p.x / max(_length, 1.0);
    if (u < 0.0 || u > 1.0) return -1.0;
    float tongue = NGPlusNoise1(_p.x * 0.17 + _seed * 7.0 + (_p.y > 0.0 ? 31.0 : 0.0)) - 0.5;
    float hw = _halfWidth * (1.9 * sqrt(u) * pow(1.0 - u, 0.75) + (0.12 + 0.75 * tongue * u) * sqrt(1.0 - u)) * (1.0 - 0.55 * _burn);
    float d = abs(_p.y) / max(hw, 0.6);
    if (d > 1.0 || u < _burn * 1.15 - 0.15 * (1.0 - d)) return -1.0;
    return _burn * 0.75 + d * d * 0.5 + u * 0.22;
}

#endif
