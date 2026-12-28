#ifndef NGPLUS_ROBOT_BOLT_PATH_INCLUDED
#define NGPLUS_ROBOT_BOLT_PATH_INCLUDED

// 새 게임+ 벌목 로봇+ 번개 창의 입체 경로. 번개(NGPlusRobotBolt)와 땅 빛(NGPlusRobotBoltLight)이 같은 식을 써서
// 땅에 비친 빛이 번개의 굽이를 그대로 따라가고, 땅으로 내리꽂히는 전기의 착지점이 맞는다.
// 먼저 NGPlusPixelFx.hlsl을 포함해야 한다. 거리는 모두 픽셀, 진행 거리 x는 화면에서 잰다.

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
