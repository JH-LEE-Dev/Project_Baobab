#ifndef QUAKE_OVERHEAT_GLOW_INCLUDED
#define QUAKE_OVERHEAT_GLOW_INCLUDED

// 새 게임+ 과열 지진(흑요 부적) 틈 빛 색. 본편 지진은 다시 칠하지 않고 물(용암) 층 색 그대로다. 물(용암) 타일 그림을 그대로 쓰되, 밝기만 읽어 푸른 불꽃 색 띠(과열 3단계 아우라와 같은 결)로 다시 칠한다.
// 밝기 순서(명암)는 그대로 남으므로 용암 무늬·물 무늬가 푸른 불길 무늬로 보이고, 조명(낮밤)으로 어두워진 만큼 짙은 남색 쪽으로 내려간다.
// 색은 선형 값이다. HDR 세기(_HDRIntensity)는 이 색에 곱해져 블룸이 번진다.
static const half3 QuakeGlowDark = half3(0.01, 0.01, 0.07);
static const half3 QuakeGlowIndigo = half3(0.05, 0.04, 0.5);
static const half3 QuakeGlowBlue = half3(0.05, 0.3, 1.0);
static const half3 QuakeGlowSky = half3(0.35, 0.8, 1.0);
static const half3 QuakeGlowWhite = half3(0.88, 0.97, 1.0);

half3 QuakeOverheatGlowRemap(half3 _color)
{
    half l = saturate(dot(_color, half3(0.2126h, 0.7152h, 0.0722h)));

    if (l < 0.12h) return lerp(QuakeGlowDark, QuakeGlowIndigo, l / 0.12h);
    if (l < 0.4h) return lerp(QuakeGlowIndigo, QuakeGlowBlue, (l - 0.12h) / 0.28h);
    if (l < 0.72h) return lerp(QuakeGlowBlue, QuakeGlowSky, (l - 0.4h) / 0.32h);
    return lerp(QuakeGlowSky, QuakeGlowWhite, (l - 0.72h) / 0.28h);
}

// ===== 틈에서 솟는 불길 =====
// 본편 지진과 새 게임+ 과열 지진이 같은 불길을 쓰고 색만 다르다(본편 용암 계열, 새 게임+ 위의 푸른 불꽃 계열).
// 틈 빛 타일(QuakeTileRipple.BuildGlowTiles)은 띠 위 빈 줄에 "불길 자리 표시"를 담는다(알파 0): R = 띠 맨 위에서 몇 줄 위인지 × 12,
// G = 틈 깊이(띠 줄 수) × 15, B = 255. 여기서는 그 표시와 텍셀 번호(월드 픽셀 열)만으로 불길 혀를 픽셀 단위로 그린다.
// 혀 높이는 열마다 값 노이즈로 정하고 초당 QuakeFlameFps번 계단식으로 바뀐다(픽셀 아트 이글거림). 틈이 깊을수록 높고 밝다.
// 틈이 닫히면(깊이가 줄면) 불길도 함께 잦아든다. 조명(낮밤)은 받지 않는다 - 스스로 빛나는 불이다.
// 본편 지진의 불길 색. 기 모음 연출(QuakeChargeEffect)의 용암 계열과 같은 값이다(푸른 색과 자리마다 짝: 밝은 노랑↔하늘빛, 주황↔파랑, 진홍↔남보라).
static const half3 QuakeFlameLavaWhite = half3(1.0, 1.0, 0.87);
static const half3 QuakeFlameLavaLight = half3(1.0, 0.81, 0.35);
static const half3 QuakeFlameLavaOrange = half3(1.0, 0.32, 0.047);
static const half3 QuakeFlameLavaCrimson = half3(0.69, 0.05, 0.024);
static const float QuakeFlameFps = 12.0;
static const float QuakeFlameRowStep = 12.0;
static const float QuakeFlameDepthStep = 15.0;

float QuakeFlameHash(float2 _p)
{
    _p = frac(_p * float2(0.1031, 0.1137));
    _p += dot(_p, _p.yx + 19.19);
    return frac((_p.x + _p.y) * _p.x);
}

float QuakeFlameNoise(float2 _p)
{
    float2 i = floor(_p);
    float2 f = frac(_p);
    f = f * f * (3.0 - 2.0 * f);
    float a = QuakeFlameHash(i);
    float b = QuakeFlameHash(i + float2(1, 0));
    float c = QuakeFlameHash(i + float2(0, 1));
    float d = QuakeFlameHash(i + float2(1, 1));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

// 이 텍셀에 그릴 불길 색(선형, HDR 세기 _hdr 반영, _bLava면 본편 용암 계열)과 알파. 불길 자리가 아니거나 혀 밖이면 알파 0.
half4 QuakeCrackFlame(float4 _texel, float2 _texelId, float _hdr, bool _bLava)
{
    if (_texel.a > 0.0 || _texel.b < 0.5) return half4(0, 0, 0, 0);

    // 텍스처는 sRGB라 읽은 값이 선형으로 풀려 있다. 표시 값(sRGB 바이트)으로 되돌린다.
    float3 lin = _texel.rgb;
    float3 enc = (lin <= 0.0031308 ? lin * 12.92 : 1.055 * pow(abs(lin), 1.0 / 2.4) - 0.055) * 255.0;
    float k = round(enc.r / QuakeFlameRowStep);
    float depth = round(enc.g / QuakeFlameDepthStep);
    if (k < 1.0) return half4(0, 0, 0, 0);

    half3 white = _bLava ? QuakeFlameLavaWhite : QuakeGlowWhite;
    half3 light = _bLava ? QuakeFlameLavaLight : QuakeGlowSky;
    half3 middle = _bLava ? QuakeFlameLavaOrange : QuakeGlowBlue;
    half3 tip = _bLava ? QuakeFlameLavaCrimson : QuakeGlowIndigo;

    float tick = floor(_Time.y * QuakeFlameFps);
    float col = _texelId.x;

    // 틈 깊이 2줄(갓 벌어짐) → 0, 8줄 이상 → 1.
    float strength = saturate((depth - 2.0) / 6.0);
    float maxHeight = lerp(2.0, 12.0, strength);

    // 혀 모양: 열 방향으로 느리게 변하는 노이즈를 뾰족하게 만들어 끝이 가는 혀 여러 개로 가른다. 시간 축은 틱마다 건너뛴다.
    // 혀 사이도 바닥에 낮은 불길이 이어져(0.18) 틈 전체가 타오르는 것처럼 보인다.
    float tongue = QuakeFlameNoise(float2(col * 0.27, tick * 0.5));
    tongue = saturate(tongue * 1.5 - 0.25);
    tongue = 0.18 + 0.82 * tongue * sqrt(tongue);
    // 혀 끝만 한 줄씩 들썩인다(이웃 열과 엇갈리게).
    float jitter = QuakeFlameHash(float2(col, tick)) - 0.5;
    float height = maxHeight * tongue + jitter * lerp(0.6, 1.4, strength);

    // 높은 혀 위로 떨어져 오르는 불티 한 점(드물게).
    if (k > height + 1.0)
    {
        float sparkSeed = QuakeFlameHash(float2(col * 1.7 + 3.1, floor(tick * 0.5)));
        float sparkRow = floor(height + 2.0 + frac(sparkSeed * 7.3) * 3.0 + fmod(tick, 2.0));
        if (strength > 0.4 && tongue > 0.55 && sparkSeed > 0.93 && k == sparkRow) return half4(light * lerp(1.0, _hdr, 0.3), 1.0);
        return half4(0, 0, 0, 0);
    }
    if (k > height) return half4(0, 0, 0, 0);

    // 혀 안 색: 밑동(띠 바로 위) 흰 심 → 하늘빛 → 파랑 → 끝 남보라(본편은 흰 심 → 밝은 노랑 → 주황 → 끝 진홍). 깊은 틈일수록 흰 심이 높다.
    float v = (k - 0.5) / max(height, 1.0);
    // 블룸은 흰 심에만 크게 번지게 한다: 흰 심만 HDR 세기를 다 받고, 하늘빛은 일부, 파랑·남보라 몸통은 받지 않아
    // 블룸에 혀 모양과 색이 뭉개지지 않는다.
    half3 c;
    if (v < 0.25 * strength + 0.1) c = white * _hdr;
    else if (v < 0.55) c = light * lerp(1.0, _hdr, 0.3);
    else if (v < 0.82) c = middle;
    else c = tip;
    return half4(c, 1.0);
}

#endif // QUAKE_OVERHEAT_GLOW_INCLUDED
