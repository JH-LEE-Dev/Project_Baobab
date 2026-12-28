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

#endif
