#ifndef NGPLUS_BLACK_HOLE_FALL_INCLUDED
#define NGPLUS_BLACK_HOLE_FALL_INCLUDED

// 새 게임+ 블랙홀에 빨려 드는 것들(나무, 체력바)이 같이 쓰는 낙하. 부르는 쪽이 Core.hlsl을 먼저 넣는다.
// 그림의 모든 점이 같은 낙하 법칙 r(t) = (r0^p - S)^(1/p)로 떨어진다. 가까운 쪽이 먼저 빨라져 저절로 길게 늘어난다.

// 낙하 법칙의 지수. 1.5가 실제 자유 낙하이고, 클수록 더 길게 늘어난다. VFX_NGPlusBlackHole의 FallPower와 같아야 한다.
#define FALL_POWER 2.2

// 처음 거리 _r0이 _s만큼 떨어진 뒤의 거리
float FallRadius(float _r0, float _s) { return pow(max(pow(abs(_r0), FALL_POWER) - _s, 0.0), 1.0 / FALL_POWER); }

// 지금 _hole에서 _d만큼 떨어진 픽셀이 _s만큼 떨어지기 전에 있던 자리. _fallen은 떨어진 정도(0 ~ 1)
float2 FallSource(float2 _hole, float2 _d, float _s, float _seed, out float _fallen)
{
    float r = max(length(_d), 0.001);
    float r0 = pow(max(pow(abs(r), FALL_POWER) + _s, 0.0), 1.0 / FALL_POWER);
    _fallen = 1.0 - r / r0;
    float turn = _seed > 0.5 ? 0.5 : -0.5;
    float sn, cs;
    sincos(-turn * _fallen * _fallen, sn, cs);
    return _hole + float2(_d.x * cs - _d.y * sn, _d.x * sn + _d.y * cs) * (r0 / r);
}

// 부스러기 자리: 뜯긴 자리에서 살짝 비껴 뜨다가 블랙홀로 곧게 떨어진다.
float2 FallCrumb(float2 _hole, float2 _from, float _u, float _bow)
{
    float2 d = _from - _hole;
    float r0 = max(length(d), 1.0);
    float r = FallRadius(r0, pow(r0, FALL_POWER) * pow(saturate(_u), 1.7));
    float2 dirOut = d / r0;
    float2 across = float2(-dirOut.y, dirOut.x);
    return _hole + dirOut * r + across * _bow * sin(PI * saturate(_u)) * (r / r0);
}

#endif
