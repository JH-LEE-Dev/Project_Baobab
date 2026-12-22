using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 대지역 버튼의 잠금 자물쇠(13x17) 픽셀 애니메이션.
/// 지역마다 몸통 안 셰이딩·열쇠 구멍 맥동 빛·고리 빛 순환·바깥 입자('.' '+')를 다르게 그린다.
/// 21x27 CPU 텍스처(RawImage)에 직접 찍으며, 자물쇠는 텍스처의 (4, 9)부터(위 기준) 놓인다.
/// 어두운 외곽선 바깥에는 밝은 지역색 1칸 바깥 선을 두른다(고리 안쪽 빈칸 제외).
/// 시안(Docs/Roguelike/_Work/NavLockMockup/index.html)의 drawLock을 1:1로 옮긴 것이고, 30fps 고정 스텝·scaled 시간이다.
/// </summary>
[RequireComponent(typeof(RawImage))]
public class HUD_PopupNav_RegionLockFx : MonoBehaviour
{
    private enum RegionStyle
    {
        None,
        Grass,
        Spore,
        Star,
        Lava,
    }

    /// <summary>해금 연출용 자물쇠 조각 한 칸(자물쇠 로컬 좌표, 왼쪽 위가 (0,0), 고리 들림으로 y가 음수일 수 있음).</summary>
    public struct UnlockPix
    {
        public int x;
        public int y;
        public Color32 color;
        public bool isDark;
    }

    private const int TexWidth = 21;
    private const int TexHeight = 27;
    private const int LockOffsetX = 4;
    private const int LockOffsetY = 9;
    private const int LockWidth = 13;
    private const int LockHeight = 17;
    private const float StepSeconds = 1f / 30f;
    private const float MaxCatchUpSeconds = 0.25f;

    // 마스크 칸 종류
    private const byte KindEmpty = 0;
    private const byte KindOutline = 1;
    private const byte KindShackle = 2;
    private const byte KindBody = 3;
    private const byte KindKeyhole = 4;

    // 자물쇠 모양 (O 외곽선, S 고리, F 몸통, K 열쇠 구멍)
    private static readonly string[] maskRows = new string[LockHeight]
    {
        "....OOOOO....",
        "...OSSSSSO...",
        "..OSSOOOSSO..",
        "..OSO...OSO..",
        "..OSO...OSO..",
        "..OSO...OSO..",
        "OOOOOOOOOOOOO",
        "OFFFFFFFFFFFO",
        "OFFFFFFFFFFFO",
        "OFFFFFKFFFFFO",
        "OFFFFKKKFFFFO",
        "OFFFFKKKFFFFO",
        "OFFFFFKFFFFFO",
        "OFFFFFKFFFFFO",
        "OFFFFFFFFFFFO",
        "OFFFFFFFFFFFO",
        "OOOOOOOOOOOOO",
    };

    private static readonly Color32 outlineColor = Hex(0x222034);
    private static readonly Color32 lavaShackleHot = Hex(0xfe5200);
    private static readonly Color32 lavaShackleWarm = Hex(0x9a3923);
    private static readonly Color32 lavaShackleBase = Hex(0x3a2c2d);

    private static readonly Color32[] grassPalette = { Hex(0x143907), Hex(0x1a4f0a), Hex(0x258a09), Hex(0x37c000), Hex(0x6dd03c), Hex(0xa1e283), Hex(0xe1f8c8) };
    private static readonly Color32[] sporePalette = { Hex(0x4f477c), Hex(0x6d61aa), Hex(0x927ed0), Hex(0xbaa1fe), Hex(0xdabbfe), Hex(0xf1d1fe) };
    private static readonly Color32[] starPalette = { Hex(0x071a45), Hex(0x0b2e70), Hex(0x104196), Hex(0x2368bc), Hex(0x4399da), Hex(0x6abfee), Hex(0xcefefe) };
    private static readonly Color32[] lavaPalette = { Hex(0x2a1410), Hex(0x5a1e0e), Hex(0xa8300c), Hex(0xfe5200), Hex(0xfe9a1a), Hex(0xfefe00) };

    private static readonly float[] sporeCuts = { 0.38f, 0.55f, 0.72f, 0.9f };
    private static readonly float[] starCuts = { 0.35f, 0.55f, 0.72f, 0.9f };
    private static readonly float[] lavaCuts = { 0.5f, 0.68f, 0.85f };

    // 마스크에서 한 번만 계산되는 정적 데이터
    private static readonly byte[] maskKind = new byte[LockWidth * LockHeight];
    private static readonly float[] keyDistance = new float[LockWidth * LockHeight];
    private static readonly int[] shackleOrder = new int[LockWidth * LockHeight];
    private static readonly int shackleCount;
    private static readonly int bodyMinX;
    private static readonly int bodyTop;
    private static readonly int bodyWidth;
    private static readonly int bodyHeight;
    private static readonly int shackleMinX;
    private static readonly int shackleMaxX;

    //외부 의존성
    [Tooltip("자물쇠를 그릴 RawImage (비워두면 같은 오브젝트에서 찾음)")]
    [SerializeField] private RawImage image;

    //내부 의존성
    private Texture2D texture;
    private Color32[] buffer;
    private Color32[] overlayColor;
    private bool[] overlayMask;
    private bool[] outerVisited;
    private int[] outerQueue;
    private int[] outerLine;

    //상태 변수
    private RegionStyle style = RegionStyle.None;
    private double seed = 0.0;
    private Color32[] palette;
    private float[] cuts;
    private Color32 shackleBase;
    private Color32 shackleShine;
    private Color32 outerLineColor;
    private int stepCount = 0;
    private float stepAccumulator = 0f;

    // 해금 연출 충전 상태(켜져 있으면 내부 시간 대신 연출이 준 시간으로 그린다)
    private bool chargeActive = false;
    private float chargeBoost = 0f;
    private int chargeLift = 0;
    private bool chargeSilhouette = false;
    private Color32 chargeSilColor;
    private float chargeTime = 0f;

    // 거절 연출 열쇠 구멍 번쩍 세기(0이면 평소 그림과 같다)
    private float denyBoost = 0f;

    // 그리기 대상 전환(버퍼 / 목록)
    private UnlockPix[] emitList;
    private int emitCount = 0;
    private bool emitSilhouette = false;
    private Color32 emitSilColor;

    static HUD_PopupNav_RegionLockFx()
    {
        int _firstBody = LockHeight;
        int _lastBody = 0;
        int _minX = LockWidth;
        int _maxX = 0;
        int _sMin = LockWidth;
        int _sMax = 0;
        int _keyCount = 0;
        int[] _keyX = new int[LockWidth * LockHeight];
        int[] _keyY = new int[LockWidth * LockHeight];
        int[] _shX = new int[LockWidth * LockHeight];
        int[] _shY = new int[LockWidth * LockHeight];
        double[] _shAngle = new double[LockWidth * LockHeight];
        int _shCount = 0;

        for (int y = 0; y < LockHeight; y++)
        {
            string _row = maskRows[y];

            for (int x = 0; x < LockWidth; x++)
            {
                char _c = _row[x];
                byte _kind = KindEmpty;

                if ('O' == _c)
                {
                    _kind = KindOutline;
                }
                else if ('S' == _c)
                {
                    _kind = KindShackle;
                    _sMin = Mathf.Min(_sMin, x);
                    _sMax = Mathf.Max(_sMax, x);
                    _shX[_shCount] = x;
                    _shY[_shCount] = y;
                    _shAngle[_shCount] = System.Math.Atan2(y - LockHeight * 0.4, x - LockWidth / 2.0);
                    _shCount++;
                }
                else if ('F' == _c || 'K' == _c)
                {
                    _kind = 'K' == _c ? KindKeyhole : KindBody;
                    _firstBody = Mathf.Min(_firstBody, y);
                    _lastBody = Mathf.Max(_lastBody, y);
                    _minX = Mathf.Min(_minX, x);
                    _maxX = Mathf.Max(_maxX, x);

                    if ('K' == _c)
                    {
                        _keyX[_keyCount] = x;
                        _keyY[_keyCount] = y;
                        _keyCount++;
                    }
                }

                maskKind[y * LockWidth + x] = _kind;
            }
        }

        // 고리 칸을 각도 순으로 정렬(안정 삽입 정렬). 시안의 shk.sort와 같은 순서.
        for (int i = 1; i < _shCount; i++)
        {
            int _px = _shX[i];
            int _py = _shY[i];
            double _pa = _shAngle[i];
            int j = i - 1;

            while (0 <= j && _shAngle[j] > _pa)
            {
                _shX[j + 1] = _shX[j];
                _shY[j + 1] = _shY[j];
                _shAngle[j + 1] = _shAngle[j];
                j--;
            }

            _shX[j + 1] = _px;
            _shY[j + 1] = _py;
            _shAngle[j + 1] = _pa;
        }

        for (int i = 0; i < shackleOrder.Length; i++)
        {
            shackleOrder[i] = -1;
        }

        for (int i = 0; i < _shCount; i++)
        {
            shackleOrder[_shY[i] * LockWidth + _shX[i]] = i;
        }

        // 열쇠 구멍까지의 최단 거리(최대 99)
        for (int y = 0; y < LockHeight; y++)
        {
            for (int x = 0; x < LockWidth; x++)
            {
                double _best = 99.0;

                for (int k = 0; k < _keyCount; k++)
                {
                    double _dx = _keyX[k] - x;
                    double _dy = _keyY[k] - y;
                    double _d = System.Math.Sqrt(_dx * _dx + _dy * _dy);

                    if (_best > _d)
                        _best = _d;
                }

                keyDistance[y * LockWidth + x] = (float)_best;
            }
        }

        shackleCount = _shCount;
        bodyMinX = _minX;
        bodyTop = _firstBody;
        bodyWidth = _maxX - _minX + 1;
        bodyHeight = _lastBody - _firstBody + 1;
        shackleMinX = _sMin;
        shackleMaxX = _sMax;
    }

    //퍼블릭 초기화 및 제어 메서드

    /// <summary>지역 스타일을 고르고 시간을 0으로 되돌린 뒤 첫 프레임을 바로 그린다. 대지역 4곳 외에는 비운다.</summary>
    public void Setup(MapType _mapType)
    {
        EnsureTexture();

        switch (_mapType)
        {
            case MapType.WideGreenForest:
                ApplyStyle(RegionStyle.Grass, 0);
                break;
            case MapType.FluffySporeForest:
                ApplyStyle(RegionStyle.Spore, 1);
                break;
            case MapType.StarrootForest:
                ApplyStyle(RegionStyle.Star, 2);
                break;
            case MapType.MagmaForest:
                ApplyStyle(RegionStyle.Lava, 3);
                break;
            default:
                style = RegionStyle.None;
                break;
        }

        stepCount = 0;
        stepAccumulator = 0f;
        chargeActive = false;
        denyBoost = 0f;
        Redraw();
    }

    /// <summary>
    /// 거절 연출의 열쇠 구멍 번쩍(0~1)을 정하고, 그림에 드러나는 단계가 바뀔 때만 바로 다시 그린다. 0.55 초과면 열쇠 구멍이 팔레트 최상단색, 0.25 초과면 최상단-2,
    /// 열쇠 구멍에서 1.5칸 이내 몸통은 round(boost × (L-1) × 0.55) 단계까지 끌어올린다(시안 drawRegLock과 같음). 0이면 평소 그림과 같다.
    /// </summary>
    public void SetDenyBoost(float _boost)
    {
        if (denyBoost == _boost)
            return;

        bool _changed = DenyEdgeStage(denyBoost) != DenyEdgeStage(_boost) || DenyBodyStage(denyBoost) != DenyBodyStage(_boost);
        denyBoost = _boost;

        if (true == _changed)
            Redraw();
    }

    /// <summary>
    /// 해금 연출 충전 중의 자물쇠를 그린다. 시안 lockPix(reg, warp(τ), s, boost, lift)와 같다.
    /// _boost 0~1 빛 차오름, _lift 고리 들림(px, 왼쪽 다리는 몸통에 남음), _useSilhouette 모든 칸 단색(바깥 입자 없음).
    /// </summary>
    public void SetUnlockCharge(float _boost, int _lift, bool _useSilhouette, Color32 _silhouetteColor, float _tau)
    {
        EnsureTexture();
        chargeActive = true;
        chargeBoost = _boost;
        chargeLift = _lift;
        chargeSilhouette = _useSilhouette;
        chargeSilColor = _silhouetteColor;
        chargeTime = (float)(_tau + 1.6 * (double)_tau * _tau);
        Redraw();
    }

    /// <summary>충전 상태를 끄고 평소 재생으로 돌아간다.</summary>
    public void ClearUnlockCharge()
    {
        if (false == chargeActive)
            return;

        chargeActive = false;
        Redraw();
    }

    /// <summary>
    /// 시안 lockPix(reg, warp(τ), s, boost 1, lift 2, withOut false)가 내는 칸 목록을 같은 순서로 _dst에 채우고 개수를 돌려준다.
    /// 화면 버퍼·텍스처는 건드리지 않는다. _dst 용량은 256 이상으로 잡을 것.
    /// </summary>
    public int BuildUnlockSnapshot(double _tau, UnlockPix[] _dst)
    {
        if (null == _dst || RegionStyle.None == style)
            return 0;

        EnsureTexture();
        float _t = (float)(_tau + 1.6 * _tau * _tau);
        return DrawLock(_t, 1f, 2, false, default(Color32), false, _dst);
    }

    //일반 비즈니스 로직 및 내부 메서드

    private static Color32 Hex(int _rgb)
    {
        return new Color32((byte)((_rgb >> 16) & 0xFF), (byte)((_rgb >> 8) & 0xFF), (byte)(_rgb & 0xFF), 255);
    }

    // 번쩍 세기가 열쇠 구멍 색을 바꾸는 단계(DrawLock의 0.55/0.25 분기와 같다).
    private static int DenyEdgeStage(float _boost)
    {
        return 0.55f < _boost ? 2 : (0.25f < _boost ? 1 : 0);
    }

    // 번쩍 세기가 주변 몸통을 끌어올리는 팔레트 단계(DrawLock의 RoundJs 식과 같다). 0이면 평소 그림과 같다.
    private int DenyBodyStage(float _boost)
    {
        if (0f >= _boost || null == palette)
            return 0;

        int _last = palette.Length - 1;
        return RoundJs(_boost * (_last - 1) * 0.55f);
    }

    // JS Math.round(.5는 +방향으로 올림)와 같은 반올림. Mathf.RoundToInt는 짝수 쪽으로 반올림해서 쓰지 않는다.
    private static int RoundJs(float _v)
    {
        return Mathf.FloorToInt(_v + 0.5f);
    }

    private static float Fract(float _v)
    {
        return _v - Mathf.Floor(_v);
    }

    // sin 값에 43758을 곱한 뒤 소수부를 쓰므로 float(유효 7자리)로는 값이 무너진다. 시안(JS double)과 같은 결과를 내도록 double로 계산한다.
    private static float Hash2(double _x, double _y)
    {
        double _v = System.Math.Sin(_x * 127.1 + _y * 311.7) * 43758.5453;
        return (float)(_v - System.Math.Floor(_v));
    }

    private static float ValueNoise(float _x, float _y)
    {
        int _xi = Mathf.FloorToInt(_x);
        int _yi = Mathf.FloorToInt(_y);
        float _xf = _x - _xi;
        float _yf = _y - _yi;
        float _sx = _xf * _xf * (3f - 2f * _xf);
        float _sy = _yf * _yf * (3f - 2f * _yf);
        float _a = Hash2(_xi, _yi);
        float _b = Hash2(_xi + 1, _yi);
        float _c = Hash2(_xi, _yi + 1);
        float _d = Hash2(_xi + 1, _yi + 1);

        return _a + (_b - _a) * _sx + (_c - _a) * _sy + (_a - _b - _c + _d) * _sx * _sy;
    }

    private static int Level(float _h, float[] _cuts)
    {
        int i = 0;

        while (i < _cuts.Length && _h >= _cuts[i])
        {
            i++;
        }

        return i;
    }

    private void EnsureTexture()
    {
        if (null != texture)
            return;

        if (null == image)
            image = GetComponent<RawImage>();

        texture = new Texture2D(TexWidth, TexHeight, TextureFormat.RGBA32, false);
        texture.name = "HUD_PopupNav_RegionLockFx";
        texture.filterMode = FilterMode.Point;
        texture.wrapMode = TextureWrapMode.Clamp;
        buffer = new Color32[TexWidth * TexHeight];
        overlayColor = new Color32[bodyWidth * bodyHeight];
        overlayMask = new bool[bodyWidth * bodyHeight];
        outerVisited = new bool[TexWidth * TexHeight];
        outerQueue = new int[TexWidth * TexHeight];
        outerLine = new int[TexWidth * TexHeight];
        texture.SetPixels32(buffer);
        texture.Apply(false);

        image.texture = texture;
        image.color = Color.white;
        image.raycastTarget = false;
    }

    private void ApplyStyle(RegionStyle _style, int _regionIndex)
    {
        style = _style;
        seed = _regionIndex * 0.17;

        switch (_style)
        {
            case RegionStyle.Grass:
                palette = grassPalette;
                cuts = null;
                shackleBase = grassPalette[2];
                shackleShine = grassPalette[5];
                outerLineColor = grassPalette[5];
                break;
            case RegionStyle.Spore:
                palette = sporePalette;
                cuts = sporeCuts;
                shackleBase = sporePalette[2];
                shackleShine = sporePalette[5];
                outerLineColor = sporePalette[4];
                break;
            case RegionStyle.Star:
                palette = starPalette;
                cuts = starCuts;
                shackleBase = starPalette[3];
                shackleShine = starPalette[6];
                outerLineColor = starPalette[5];
                break;
            default:
                palette = lavaPalette;
                cuts = lavaCuts;
                shackleBase = lavaShackleBase;
                shackleShine = lavaPalette[3];
                outerLineColor = lavaPalette[4];
                break;
        }
    }

    // 몸통 안 입자: 몸통 로컬 좌표, 같은 칸에는 나중에 쓴 것이 이긴다. 몸통 밖은 무시.
    private void AddInner(int _x, int _y, Color32 _c)
    {
        if (0 > _x || bodyWidth <= _x || 0 > _y || bodyHeight <= _y)
            return;

        int _idx = _y * bodyWidth + _x;
        overlayColor[_idx] = _c;
        overlayMask[_idx] = true;
    }

    private void AddInnerPlus(int _x, int _y, Color32 _c)
    {
        AddInner(_x + 1, _y, _c);
        AddInner(_x - 1, _y, _c);
        AddInner(_x, _y + 1, _c);
        AddInner(_x, _y - 1, _c);
    }

    // 바깥 입자: 자물쇠 로컬 좌표(왼쪽 위 (0,0)). 자물쇠가 차지한 칸이거나 텍스처 밖이면 버린다.
    private void AddOuter(int _x, int _y, Color32 _c)
    {
        if (0 <= _y && LockHeight > _y && 0 <= _x && LockWidth > _x && KindEmpty != maskKind[_y * LockWidth + _x])
            return;

        int _tx = LockOffsetX + _x;
        int _ty = LockOffsetY + _y;

        if (0 > _tx || TexWidth <= _tx || 0 > _ty || TexHeight <= _ty)
            return;

        buffer[(TexHeight - 1 - _ty) * TexWidth + _tx] = _c;
    }

    private void AddOuterPlus(int _x, int _y, Color32 _c)
    {
        AddOuter(_x + 1, _y, _c);
        AddOuter(_x - 1, _y, _c);
        AddOuter(_x, _y + 1, _c);
        AddOuter(_x, _y - 1, _c);
    }

    private int Shade(int _x, int _y, float _t)
    {
        int _bw = bodyWidth;
        int _bh = bodyHeight;
        float _s = (float)seed;

        switch (style)
        {
            case RegionStyle.Grass:
            {
                int _i = _bh * 0.3f > _y ? 5 : (_bh * 0.55f > _y ? 4 : 3);
                int _bH = 2 + Mathf.FloorToInt(Hash2(_x, seed) * 3f);
                int _sway = RoundJs(Mathf.Sin(_t * 2.6f + _x * 0.7f + _s) * 1f);
                int _sx = _x - _sway;

                if (_bh - _bH + 1 <= _y)
                {
                    _i = (_bh - 1 == _y) ? 1 : 2;
                }
                else if (_bh - _bH == _y)
                {
                    int _h = 2 + Mathf.FloorToInt(Hash2(_sx, seed) * 3f);

                    if (_bh - _h == _y)
                        _i = 2;
                }

                float _bx = Fract(_t / 2.2f + _s) * (_bw + _bh + 8) - 6f;

                if (1.1f > Mathf.Abs(_x + _y * 0.6f - _bx) && 3 <= _i)
                    _i = Mathf.Min(_i + 1, 6);

                return _i;
            }
            case RegionStyle.Spore:
            {
                float _n = ValueNoise(_x * 0.34f + Mathf.Sin(_t * 0.8f + _y * 0.35f) * 0.9f + _s * 5f, _y * 0.34f + _t * 0.6f);
                return Level(_n * 0.8f + (1f - (float)_y / _bh) * 0.3f, cuts);
            }
            case RegionStyle.Star:
            {
                float _n = ValueNoise(_x * 0.3f + _t * 0.25f + _s * 5f, _y * 0.3f - _t * 0.1f);
                float _b = Mathf.Sin(_x * 0.55f + _y * 0.35f - _t * 1.6f) * 0.5f + 0.5f;
                return Level(_n * 0.7f + _b * 0.35f - ((float)_y / _bh) * 0.1f, cuts);
            }
            default:
            {
                float _c = ValueNoise(_x * 0.3f + _t * 0.35f + _s * 7f, _y * 0.3f + 7f);

                if (0.68f < _c)
                    return 0.8f < _c ? 0 : 1;

                float _n = 0.6f * ValueNoise(_x * 0.38f + _s * 3f, _y * 0.38f - _t * 0.9f)
                         + 0.4f * ValueNoise(_x * 0.75f - _t * 0.5f, _y * 0.75f + _t * 0.3f + _s);
                return 2 + Level(_n * 0.9f + ((float)_y / _bh) * 0.35f + Mathf.Sin(_t * 3f + _x * 0.4f) * 0.05f, cuts);
            }
        }
    }

    private void BuildInnerParticles(float _t)
    {
        int _bw = bodyWidth;
        int _bh = bodyHeight;
        float _s = (float)seed;

        switch (style)
        {
            case RegionStyle.Grass:
            {
                float _p = Fract(_t / 2.6f + _s);

                if (0.6f > _p)
                {
                    float _q = _p / 0.6f;
                    AddInner(Mathf.FloorToInt(_q * (_bw + 2)) - 1, 1 + RoundJs(Mathf.Sin(_q * 9f) * 1f) + Mathf.FloorToInt(_bh * 0.2f), grassPalette[2]);
                }
                break;
            }
            case RegionStyle.Spore:
            {
                Color32 _c = sporePalette[5];

                for (int i = 0; i < 4; i++)
                {
                    float _ph = _t / 2.0f + i * 0.25f + _s;
                    float _p = Fract(_ph);
                    int _k = Mathf.FloorToInt(_ph);
                    int _x = Mathf.FloorToInt(Hash2(i, _k + seed * 9.0) * _bw) + RoundJs(Mathf.Sin(_t * 3f + i) * 1f);
                    AddInner(_x, _bh - 1 - Mathf.FloorToInt(_p * _bh), _c);
                }

                float _p2 = Fract(_t / 2.8f + _s);
                int _k2 = Mathf.FloorToInt(_t / 2.8f + _s);

                if (0.14f > _p2)
                {
                    int _cx = 1 + Mathf.FloorToInt(Hash2(_k2, 7f) * (_bw - 2));
                    int _cy = 1 + Mathf.FloorToInt(Hash2(_k2, 3f) * (_bh - 2));
                    AddInner(_cx, _cy, _c);

                    if (0.04f < _p2)
                        AddInnerPlus(_cx, _cy, _c);
                }
                break;
            }
            case RegionStyle.Star:
            {
                Color32 _c = starPalette[6];

                for (int i = 0; i < 5; i++)
                {
                    int _x = Mathf.FloorToInt(Hash2(i, seed * 3.0 + 1.0) * _bw);
                    int _y = Mathf.FloorToInt(Hash2(i + 9, seed * 3.0 + 2.0) * _bh);
                    float _b = Mathf.Sin(_t * 2.7f + i * 2.1f + _s * 6f);

                    if (0.86f < _b)
                    {
                        AddInner(_x, _y, _c);
                        AddInnerPlus(_x, _y, _c);
                    }
                    else if (-0.3f < _b)
                    {
                        AddInner(_x, _y, _c);
                    }
                }

                float _p = Fract(_t / 2.4f + _s);

                if (0.32f > _p)
                {
                    float _q = _p / 0.32f;
                    int _hx = RoundJs(_bw + 1 - _q * (_bw + _bh));
                    int _hy = RoundJs(-1f + _q * (_bh + 2) * 0.75f);
                    AddInner(_hx + 2, _hy - 2, _c);
                    AddInner(_hx + 1, _hy - 1, _c);
                    AddInner(_hx, _hy, _c);
                }
                break;
            }
            default:
            {
                Color32 _c = lavaPalette[5];

                for (int i = 0; i < 3; i++)
                {
                    float _ph = _t / 1.3f + i * 0.37f + _s;
                    float _p = Fract(_ph);
                    int _k = Mathf.FloorToInt(_ph);
                    int _x = Mathf.FloorToInt(Hash2(i, _k + 3f) * _bw);
                    int _y = _bh - 1 - Mathf.FloorToInt(Mathf.Min(_p, 0.85f) * _bh * 0.8f);

                    if (0.85f > _p)
                    {
                        AddInner(_x, _y, _c);
                    }
                    else if (0.95f > _p)
                    {
                        AddInner(_x, _y, _c);
                        AddInner(_x + 1, _y, _c);
                        AddInner(_x - 1, _y, _c);
                        AddInner(_x, _y - 1, _c);
                    }
                }
                break;
            }
        }
    }

    private void BuildOuterParticles(float _t)
    {
        int _by = bodyTop;
        float _s = (float)seed;

        switch (style)
        {
            case RegionStyle.Grass:
            {
                float _p = Fract(_t / 3.1f + _s + 0.4f);

                if (0.5f > _p)
                {
                    float _q = _p / 0.5f;
                    AddOuter(shackleMaxX + 1 + Mathf.FloorToInt(_q * 7f), 1 + Mathf.FloorToInt(_q * 4f) + RoundJs(Mathf.Sin(_q * 12f)), 0.6f > _q ? grassPalette[4] : grassPalette[3]);
                }
                break;
            }
            case RegionStyle.Spore:
            {
                for (int i = 0; i < 3; i++)
                {
                    float _ph = _t / 2.4f + i * 0.33f + _s;
                    float _p = Fract(_ph);
                    int _k = Mathf.FloorToInt(_ph);
                    int _x0 = shackleMinX + Mathf.FloorToInt(Hash2(i, _k) * (shackleMaxX - shackleMinX + 1));
                    Color32 _c = 0.4f > _p ? sporePalette[5] : (0.75f > _p ? sporePalette[4] : sporePalette[3]);
                    AddOuter(_x0 + RoundJs(Mathf.Sin(_p * 7f + i) * 1.4f), -Mathf.FloorToInt(_p * 8f), _c);
                }
                break;
            }
            case RegionStyle.Star:
            {
                float _p = Fract(_t / 1.9f + _s + 0.5f);
                int _k = Mathf.FloorToInt(_t / 1.9f + _s + 0.5f);

                if (0.3f > _p)
                {
                    bool _side = 0.5f > Hash2(_k, 5f);
                    int _x = true == _side ? -2 : LockWidth + 1;
                    int _y = _by + Mathf.FloorToInt(Hash2(_k, 6f) * (LockHeight - _by - 2));
                    Color32 _c = starPalette[6];
                    AddOuter(_x, _y, _c);

                    if (0.2f > _p)
                        AddOuterPlus(_x, _y, _c);
                }
                break;
            }
            default:
            {
                for (int i = 0; i < 4; i++)
                {
                    float _ph = _t / 1.6f + i * 0.27f + _s;
                    float _p = Fract(_ph);
                    int _k = Mathf.FloorToInt(_ph);

                    if (0.92f < _p)
                        continue;

                    int _x0 = Mathf.FloorToInt(Hash2(i, _k + 1f) * LockWidth);
                    Color32 _c = 0.35f > _p ? lavaPalette[5] : (0.65f > _p ? lavaPalette[3] : lavaPalette[2]);
                    AddOuter(_x0 + RoundJs(Mathf.Sin(_p * 6f + i) * 1.2f), _by - 1 - Mathf.FloorToInt(_p * 9f), _c);
                }
                break;
            }
        }
    }

    // 한 칸을 낸다. 목록 모드면 목록에, 아니면 자물쇠 텍스처 버퍼에 찍는다(나중에 쓴 것이 이긴다).
    private void Emit(int _x, int _y, Color32 _c, bool _dark)
    {
        if (null != emitList)
        {
            if (emitCount < emitList.Length)
            {
                emitList[emitCount].x = _x;
                emitList[emitCount].y = _y;
                emitList[emitCount].color = _c;
                emitList[emitCount].isDark = _dark;
            }

            emitCount++;
            return;
        }

        int _tx = LockOffsetX + _x;
        int _ty = LockOffsetY + _y;

        if (0 > _tx || TexWidth <= _tx || 0 > _ty || TexHeight <= _ty)
            return;

        buffer[(TexHeight - 1 - _ty) * TexWidth + _tx] = true == emitSilhouette ? emitSilColor : _c;
    }

    // 자물쇠를 그린다. _list가 있으면 버퍼 대신 목록으로 낸다(개수 반환).
    private int DrawLock(float _t, float _boost, int _lift, bool _silhouette, Color32 _silColor, bool _withOuter, UnlockPix[] _list)
    {
        float _s = (float)seed;
        int _bw = bodyWidth;
        int _last = palette.Length - 1;

        emitList = _list;
        emitCount = 0;
        emitSilhouette = _silhouette;
        emitSilColor = _silColor;

        if (null == _list)
            System.Array.Clear(buffer, 0, buffer.Length);

        System.Array.Clear(overlayMask, 0, overlayMask.Length);
        BuildInnerParticles(_t);

        int _shineI = Mathf.FloorToInt(Fract(_t / 2.0f + _s) * shackleCount * 1.6f);

        // 열쇠 구멍 빛 반경·세기(스텝당 한 번)
        float _r0 = 2.8f + 0.6f * Mathf.Sin(_t * 1.7f + _s * 4f) + _boost * 9f;
        float _pulse = Mathf.Min(1f, 0.88f + 0.12f * Mathf.Sin(_t * 2.4f + _s * 6f) + _boost);

        for (int y = 0; y < LockHeight; y++)
        {
            for (int x = 0; x < LockWidth; x++)
            {
                int _cell = y * LockWidth + x;
                byte _kind = maskKind[_cell];

                if (KindEmpty == _kind)
                    continue;

                // 몸통 위(고리·윗 외곽선)만 고리 들림만큼 올라간다.
                int _sy = (bodyTop - 1 > y) ? y - _lift : y;

                if (KindOutline == _kind || KindKeyhole == _kind)
                {
                    Color32 _edge = outlineColor;

                    if (KindKeyhole == _kind && 0f < denyBoost)
                    {
                        if (0.55f < denyBoost)
                            _edge = palette[_last];
                        else if (0.25f < denyBoost)
                            _edge = palette[Mathf.Max(0, _last - 2)];
                    }

                    Emit(x, _sy, _edge, true);

                    if (0 < _lift && bodyTop - 1 > y && bodyTop - 1 - _lift <= y && 4 >= x)
                    {
                        for (int k = 1; k <= _lift; k++)
                        {
                            Emit(x, y - _lift + k, outlineColor, true);
                        }
                    }
                }
                else if (KindShackle == _kind)
                {
                    Color32 _out = shackleBase;

                    if (_shineI == shackleOrder[_cell] || 0.85f < _boost)
                        _out = shackleShine;

                    if (RegionStyle.Lava == style && bodyTop - 2 <= y && 0.2f < Mathf.Sin(_t * 4f + x))
                        _out = bodyTop - 1 <= y ? lavaShackleHot : lavaShackleWarm;

                    Emit(x, _sy, _out, false);

                    if (0 < _lift && bodyTop - 1 - _lift <= y && 4 >= x)
                    {
                        for (int k = 1; k <= _lift; k++)
                        {
                            Emit(x, y - _lift + k, _out, false);
                        }
                    }
                }
                else
                {
                    Color32 _out;
                    int _bx = x - bodyMinX;
                    int _byy = y - bodyTop;
                    float _d = keyDistance[_cell];
                    int _ovIdx = _byy * _bw + _bx;

                    if (true == overlayMask[_ovIdx] && 1.5f < _d)
                    {
                        _out = overlayColor[_ovIdx];
                    }
                    else
                    {
                        int _i = Shade(_bx, _byy, _t);

                        if (KindOutline == maskKind[_cell - LockWidth])
                            _i = Mathf.Min(_i + 1, _last);

                        // 열쇠 구멍 빛: 거리에 따라 줄고, 반경·세기가 맥동하며, 흐르는 노이즈로 가장자리가 섞인다.
                        float _g = Mathf.Max(0f, 1f - (_d - 1f) / _r0) * _pulse;

                        if (0f < _g)
                        {
                            float _j = (ValueNoise(_bx * 0.9f + _t * 1.4f + _s * 5f, _byy * 0.9f - _t * 1.1f) - 0.5f) * 1.1f;
                            _i = Mathf.Max(_i, Mathf.Min(_last, Mathf.FloorToInt(_g * _last + _j)));
                        }

                        // 거절 연출 번쩍: 열쇠 구멍 바로 옆 1칸까지만 끌어올린다(몸통 나머지는 평소 그림 그대로).
                        if (0f < denyBoost && 1.5f >= _d)
                            _i = Mathf.Max(_i, Mathf.Min(_last, RoundJs(denyBoost * (_last - 1) * 0.55f)));

                        // 몸통은 음영 결과보다 팔레트 한 단계 밝게 그려 잠금 붉은 바탕과의 대비를 확보한다.
                        _out = palette[Mathf.Min(_i + 1, _last)];
                    }

                    Emit(x, y, _out, false);
                }
            }
        }

        if (null == _list)
            DrawOuterLine();

        if (null == _list && true == _withOuter)
            BuildOuterParticles(_t);

        int _count = emitCount;
        emitList = null;
        emitCount = 0;
        emitSilhouette = false;
        return _count;
    }

    // 자물쇠 바깥 1칸 선: 텍스처 가장자리에서 빈칸을 상하좌우로 따라 퍼져 닿는 칸 중 8방향(대각선 포함) 이웃에 자물쇠 칸이 있는 칸을 칠한다(모서리가 이어지고, 고리 안쪽 빈칸은 퍼짐이 닿지 않아 제외).
    private void DrawOuterLine()
    {
        int _total = TexWidth * TexHeight;
        int _head = 0;
        int _tail = 0;
        int _lineCount = 0;

        System.Array.Clear(outerVisited, 0, _total);

        // 텍스처 테두리의 빈칸을 시작점으로 넣는다.
        for (int y = 0; y < TexHeight; y++)
        {
            for (int x = 0; x < TexWidth; x++)
            {
                if (0 != y && TexHeight - 1 != y && 0 != x && TexWidth - 1 != x)
                    continue;

                int _idx = y * TexWidth + x;

                if (0 != buffer[_idx].a)
                    continue;

                outerVisited[_idx] = true;
                outerQueue[_tail++] = _idx;
            }
        }

        // 상하좌우로 빈칸을 따라 퍼진다.
        while (_head < _tail)
        {
            int _cur = outerQueue[_head++];
            int _cx = _cur % TexWidth;
            int _cy = _cur / TexWidth;

            if (0 < _cx)
            {
                int _n = _cur - 1;

                if (false == outerVisited[_n] && 0 == buffer[_n].a)
                {
                    outerVisited[_n] = true;
                    outerQueue[_tail++] = _n;
                }
            }

            if (TexWidth - 1 > _cx)
            {
                int _n = _cur + 1;

                if (false == outerVisited[_n] && 0 == buffer[_n].a)
                {
                    outerVisited[_n] = true;
                    outerQueue[_tail++] = _n;
                }
            }

            if (0 < _cy)
            {
                int _n = _cur - TexWidth;

                if (false == outerVisited[_n] && 0 == buffer[_n].a)
                {
                    outerVisited[_n] = true;
                    outerQueue[_tail++] = _n;
                }
            }

            if (TexHeight - 1 > _cy)
            {
                int _n = _cur + TexWidth;

                if (false == outerVisited[_n] && 0 == buffer[_n].a)
                {
                    outerVisited[_n] = true;
                    outerQueue[_tail++] = _n;
                }
            }
        }

        // 방문한 칸 중 8방향 이웃에 자물쇠 칸이 있는 칸을 먼저 모은다(칠하기가 판정에 섞이지 않게).
        for (int i = 0; i < _tail; i++)
        {
            int _cur = outerQueue[i];
            int _cx = _cur % TexWidth;
            int _cy = _cur / TexWidth;
            bool _touch = (0 < _cx && 0 != buffer[_cur - 1].a)
                       || (TexWidth - 1 > _cx && 0 != buffer[_cur + 1].a)
                       || (0 < _cy && 0 != buffer[_cur - TexWidth].a)
                       || (TexHeight - 1 > _cy && 0 != buffer[_cur + TexWidth].a)
                       || (0 < _cx && 0 < _cy && 0 != buffer[_cur - TexWidth - 1].a)
                       || (TexWidth - 1 > _cx && 0 < _cy && 0 != buffer[_cur - TexWidth + 1].a)
                       || (0 < _cx && TexHeight - 1 > _cy && 0 != buffer[_cur + TexWidth - 1].a)
                       || (TexWidth - 1 > _cx && TexHeight - 1 > _cy && 0 != buffer[_cur + TexWidth + 1].a);

            if (true == _touch)
                outerLine[_lineCount++] = _cur;
        }

        Color32 _paint = true == emitSilhouette ? emitSilColor : outerLineColor;

        for (int i = 0; i < _lineCount; i++)
        {
            buffer[outerLine[i]] = _paint;
        }
    }

    private void Redraw()
    {
        if (null == texture || RegionStyle.None == style)
        {
            if (null != texture)
            {
                System.Array.Clear(buffer, 0, buffer.Length);
                texture.SetPixels32(buffer);
                texture.Apply(false);
            }
            return;
        }

        if (true == chargeActive)
            DrawLock(chargeTime, chargeBoost, chargeLift, chargeSilhouette, chargeSilColor, false == chargeSilhouette, null);
        else
            DrawLock(stepCount / 30f, 0f, 0, false, default(Color32), true, null);

        texture.SetPixels32(buffer);
        texture.Apply(false);
    }

    //유니티 라이프사이클 이벤트 함수

    private void Awake()
    {
        EnsureTexture();
    }

    private void Update()
    {
        if (null == texture || RegionStyle.None == style || true == chargeActive)
            return;

        stepAccumulator = Mathf.Min(stepAccumulator + Time.deltaTime, MaxCatchUpSeconds);

        if (StepSeconds > stepAccumulator)
            return;

        while (StepSeconds <= stepAccumulator)
        {
            stepAccumulator -= StepSeconds;
            stepCount++;
        }

        Redraw();
    }

    private void OnDestroy()
    {
        if (null != texture)
            Destroy(texture);
    }
}
