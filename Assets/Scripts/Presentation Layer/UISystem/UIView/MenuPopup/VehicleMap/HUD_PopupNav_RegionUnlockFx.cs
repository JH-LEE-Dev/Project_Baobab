using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 대지역 해금 연출(떨림 → 철컥 → 펑 → 조각 흡수 → 지역 그림 번짐 → 마무리)을 한 장의 200x90 CPU 텍스처에 그리는 공용 오버레이.
/// 시안(Docs/Roguelike/_Work/NavLockMockup/unlock/index.html v1.3)의 simulate/render를 옮긴 것으로,
/// 내부 계산은 시안 패널 좌표(200x130)를 그대로 쓰고 그릴 때만 오버레이 좌표로 옮긴다(버튼 왼쪽 위가 (28, 32)).
/// 30fps 고정 스텝·scaled 시간이며, 입자 시뮬레이션은 스텝마다 이어서 계산한다(시안은 매 프레임 처음부터 재계산).
/// 움직이는 입자(조각·불티·꼬리·마무리 입자)는 텍스처가 아니라 자식 그래픽(HUD_PopupNav_RegionUnlockParticles)이 매 프레임 소수 위치로 그리고,
/// 자물쇠 충전 떨림과 펑 직후 버튼 흔들림도 매 프레임 연속 시간으로 계산한다(스냅 없음).
/// 사용한 텍스처 픽셀은 처음 재생할 때 한 번만 읽어 정적으로 캐시한다. 해당 png를 아틀라스에 넣으면 읽기가 깨진다.
/// </summary>
[RequireComponent(typeof(RawImage))]
public class HUD_PopupNav_RegionUnlockFx : MonoBehaviour
{
    // 입자 모양
    private const byte ShapeDot = 0;
    private const byte ShapePlus = 1;
    private const byte ShapeCross = 2;
    private const byte ShapeHollow = 3;
    private const byte ShapeCircle = 4;
    private const byte ShapeDiamond = 5;

    private const int OverWidth = 200;
    private const int OverHeight = 90;
    private const int PadX = 28;
    private const int PadY = 32;
    private const int BtnWidth = 144;
    private const int BtnHeight = 26;
    private const int RegionCount = 4;
    private const int SrcCapacity = 256;
    private const int ParticleCapacity = 320;
    private const int LavaLatticeW = 40;
    private const int LavaLatticeH = 16;

    private const float StepSeconds = 1f / 30f;

    // 충전 떨림(DOShakePosition/Rotation과 같은 방식): 위치 세기(아트 px)·회전 세기(도)·초당 진동 수
    private const float ChargeShakeStrength = 7f;
    private const float ChargeShakeRotation = 14f;
    private const double ChargeShakeVibrato = 30.0;

    // 타임라인(연출 시간 τ, 1배 기준)
    private const double TP = 0.70;
    private const double TA0 = TP + 0.33;
    private const double TFB = 1.72;
    private const double TF = 2.12;
    private const double TEnd = TF + 1.25;
    private const double Snap = 0.12;
    private const double HoldSeconds = 2.0 / 30.0;

    private static readonly int[] posX = { 4, 17, 30, 43 };
    private static readonly int[] posY = { 7, 36, 65, 94 };

    // 지역별 연출 설정(시안 FX 표)
    private static readonly Color32[] ringColors = { Hex(0xa1e283), Hex(0xdabbfe), Hex(0x6abfee), Hex(0xfe5200) };
    private static readonly Color32[] rimColors = { Hex(0xe1f8c8), Hex(0xf1d1fe), Hex(0xcefefe), Hex(0xfefe00) };
    private static readonly byte[] sigShapeA = { ShapeDiamond, ShapeCircle, ShapePlus, ShapeCircle };
    private static readonly byte[] sigShapeB = { ShapePlus, ShapeHollow, ShapeDiamond, ShapePlus };
    private static readonly Color32[] sigColorA = { Hex(0x6dd03c), Hex(0xf1d1fe), Hex(0xcefefe), Hex(0xfe9a1a) };
    private static readonly Color32[] sigColorB = { Hex(0xa1e283), Hex(0xdabbfe), Hex(0x6abfee), Hex(0xfefe00) };
    private static readonly double[] speedMin = { 50.0, 25.0, 70.0, 40.0 };
    private static readonly double[] speedMax = { 120.0, 70.0, 150.0, 100.0 };
    private static readonly double[] upSpeed = { 0.0, 0.0, 0.0, 55.0 };

    private static readonly Color32 whiteColor = Hex(0xffffff);
    private static readonly Color32 grassLeafColor = Hex(0x6dd03c);
    private static readonly Color32 sporeColor = Hex(0xf1d1fe);
    private static readonly Color32 starColor = Hex(0xcefefe);
    private static readonly Color32 lavaEmberColor = Hex(0xfe9a1a);

    // 작은 펑 모양 순서(큰 것 / 작은 것)
    private static readonly byte[] popSeqBig = { ShapeDiamond, ShapeDiamond, ShapePlus, ShapePlus, ShapeDot, ShapeDot };
    private static readonly byte[] popSeqSmall = { ShapePlus, ShapePlus, ShapeCross, ShapeCross, ShapeDot };

    // 펑 직후 흔들림(아트 px, y는 아래가 +)
    private static readonly int[] shakeX = { 2, -2, 1, -1, 1 };
    private static readonly int[] shakeY = { 0, 1, -1, 0, 0 };

    // 정적 캐시(처음 재생 때 한 번)
    private static RegionData[] regionData;
    private static readonly float[] decodeLut = BuildDecodeLut();

    private sealed class RegionData
    {
        public int x0;
        public int y0;
        public int bodyCount;
        public int[] bodyX;
        public int[] bodyY;
        public Color32[] bodyColor;
        public Color32[] buttonColor;
        public double[] staticNz;
        public double[] sweepDist;
        public int[] idx;
        public int outlineCount;
        public int[] outlineX;
        public int[] outlineY;
        public int[][] cells;
    }

    private struct Particle
    {
        public int i;
        public double x;
        public double y;
        public double px;
        public double py;
        public double vx;
        public double vy;
        public Color32 c;
        public byte shape;
        public bool dark;
        public bool sig;
        public bool burst;
        public bool gone;
        public bool absorbing;
        public double ta;
        public double dur;
        public double tx;
        public double ty;
        public double sw;
        public double die;
        public double ax;
        public double ay;
        public double kx;
        public double ky;
    }

    private struct Seed
    {
        public double x;
        public double y;
        public double b;
        public bool sig;
    }

    //외부 의존성
    [Tooltip("그릴 RawImage (비워두면 같은 오브젝트에서 찾음)")]
    [SerializeField] private RawImage image;
    [Tooltip("지역 그림 4장(풀빛너른숲·몽글포자숲·별뿌리숲·용암숲 순, 144x26, Read/Write 켬)")]
    [SerializeField] private Texture2D[] regionArtTextures;
    [Tooltip("버튼 몸통 모양(Button.png, Read/Write 켬)")]
    [SerializeField] private Texture2D buttonShapeTexture;
    [Tooltip("버튼 테두리(ButtonOutline.png, Read/Write 켬)")]
    [SerializeField] private Texture2D buttonOutlineTexture;
    [Tooltip("움직이는 입자를 매 프레임 소수 위치로 그리는 그래픽(RegionUnlockFx 자식, 200x90·피벗 (0,1))")]
    [SerializeField] private HUD_PopupNav_RegionUnlockParticles particleGraphic;

    //내부 의존성
    private Texture2D texture;
    private RectTransform selfRect;
    private RectTransform shakeTarget;
    private RectTransform buttonRect;
    private HUD_PopupNav_RegionLockFx lockFx;
    private RectTransform lockRect;
    private readonly Vector3[] corners = new Vector3[4];

    // 검수용: 200x90 버퍼. 행 순서는 SetPixelData와 같다. 0행이 맨 아래, 89행이 맨 위(화면 기준). 열은 왼쪽이 0.
    private Color32[] pixels;
    private Color32[] basePixels;
    private int[] fxm;
    private Color32[] lockedBase;
    private bool[] revealed;
    private double[] revealValue;
    private double[] lavaNz;
    // 다 자란(반지름 12) 씨앗의 기여를 칸마다 접어 둔 최댓값(12 - 거리). 노이즈는 매 스텝 빼서 비교한다.
    private double[] seedFoldMax;
    private bool[] seedFolded;
    // 용암 노이즈의 격자점 해시(스텝마다 다시 채움)
    private double[] lavaLattice;
    // 몸통이 가라앉는 구간의 색 곱 결과(채널 3 × 256, 스텝마다 새로 채움)
    private byte[] tintCache;
    private int[] tintStampOf;
    private int tintStamp = 0;
    private double lavaLatticeX0;
    private double lavaLatticeY0;
    private int lavaLatticeCols;
    private int lavaLatticeRows;
    private Particle[] particles;
    private Seed[] seeds;
    private Seed[] pops;
    private HUD_PopupNav_RegionLockFx.UnlockPix[] srcPix;

    //상태 변수
    private bool playing = false;
    private bool linearSpace = false;
    private int regionIndex = -1;
    private RegionData region;
    private double rate = 1.0;
    private int stepCount = 0;
    private int endFrame = 0;
    private int popFrame = 0;
    private float stepAccumulator = 0f;
    private bool created = false;
    private int firstFrame = 0;
    private int particleCount = 0;
    private int seedCount = 0;
    private int popCount = 0;
    private uint rndState = 0;
    private Color lockedTint;
    private Color normalTint;
    private Vector2 lockBasePos;
    private Quaternion lockBaseRot;
    private bool particleShown = false;
    private Vector3 shakeBasePos;
    private bool lockHidden = false;
    private bool shakeApplied = false;

    //퍼블릭 초기화 및 제어 메서드

    /// <summary>해금 연출을 처음부터 재생한다. 이미 재생 중이면 먼저 정리한다.</summary>
    public void Play(HUD_PopupNav_RegionBtn.UnlockFxContext _ctx, float _speedRate)
    {
        EndPlay(false);

        // 처음 켜질 때 Awake가 enabled=false로 OnDisable→EndPlay를 부르므로 상태를 채우기 전에 먼저 켠다.
        gameObject.SetActive(true);

        int _ri = RegionIndexOf(_ctx.mapType);

        if (0 > _ri || null == _ctx.buttonRect || null == _ctx.lockFx)
        {
            Debug.LogWarning("[HUD_PopupNav_RegionUnlockFx] 해금 연출을 시작할 수 없습니다(지역 또는 참조 없음).");
            gameObject.SetActive(false);
            return;
        }

        if (false == EnsureReady())
        {
            gameObject.SetActive(false);
            return;
        }

        regionIndex = _ri;
        region = regionData[_ri];
        rate = 1.0f >= _speedRate ? 1.0 : _speedRate;
        buttonRect = _ctx.buttonRect;
        lockFx = _ctx.lockFx;
        lockRect = lockFx.transform as RectTransform;
        lockedTint = _ctx.lockedBgColor;
        normalTint = _ctx.normalBgColor;
        linearSpace = ColorSpace.Linear == QualitySettings.activeColorSpace;

        shakeTarget = selfRect.parent as RectTransform;
        shakeBasePos = null != shakeTarget ? shakeTarget.localPosition : Vector3.zero;
        shakeApplied = false;
        lockBasePos = null != lockRect ? lockRect.anchoredPosition : Vector2.zero;
        lockBaseRot = null != lockRect ? lockRect.localRotation : Quaternion.identity;
        lockHidden = false;

        double _lockR = TintFactor(lockedTint.r);
        double _lockG = TintFactor(lockedTint.g);
        double _lockB = TintFactor(lockedTint.b);

        for (int j = 0; j < region.bodyCount; j++)
        {
            Color32 _b = region.buttonColor[j];
            lockedBase[j] = new Color32(
                TintChannel(_b.r, _lockR),
                TintChannel(_b.g, _lockG),
                TintChannel(_b.b, _lockB),
                255);
        }

        double _tp = Math.Ceiling(Real0(TP, rate) * 30.0 - 1e-6);
        popFrame = (int)_tp;
        endFrame = (int)Math.Floor(RealOf(TEnd, rate) * 30.0 + 0.5);

        created = false;
        firstFrame = 0;
        particleCount = 0;
        seedCount = 0;
        ResetSeedFold();

        popCount = 0;
        stepCount = 0;
        stepAccumulator = 0f;
        playing = true;

        enabled = true;

        SimStep();
        Redraw();
    }

    /// <summary>즉시 멈추고 오버레이를 끈 뒤 자물쇠·흔들림 위치를 되돌린다.</summary>
    public void Stop()
    {
        EndPlay(true);
    }

    /// <summary>연출 시간 τ(1배 기준 초)가 실제로 몇 초 뒤인지(멈칫·배속 포함).</summary>
    public float GetRealDuration(float _speedRate, float _tau)
    {
        double _r = 1.0f >= _speedRate ? 1.0 : _speedRate;
        return (float)RealOf(_tau, _r);
    }

    /// <summary>
    /// 연출 시간 상수(1배 기준 τ). RegionBtn 시퀀스가 펑·교체·끝 시점을 계산할 때 쓴다.
    /// </summary>
    public static float PopTau { get { return (float)TP; } }
    public static float RevealTau { get { return (float)TF; } }
    public static float EndTau { get { return (float)TEnd; } }

    //일반 비즈니스 로직 및 내부 메서드

    private static Color32 Hex(int _rgb)
    {
        return new Color32((byte)((_rgb >> 16) & 0xFF), (byte)((_rgb >> 8) & 0xFF), (byte)(_rgb & 0xFF), 255);
    }

    private static float[] BuildDecodeLut()
    {
        float[] _lut = new float[256];

        for (int i = 0; i < 256; i++)
        {
            double _v = i / 255.0;
            _lut[i] = (float)(0.04045 >= _v ? _v / 12.92 : Math.Pow((_v + 0.055) / 1.055, 2.4));
        }

        return _lut;
    }

    // JS Math.round와 같은 반올림(.5는 +방향)
    private static int RoundJs(double _v)
    {
        return (int)Math.Floor(_v + 0.5);
    }

    // Uint8ClampedArray 저장과 같은 반올림(짝수 쪽) + 0~255 제한
    private static byte ToByte(double _v)
    {
        double _r = Math.Round(_v, MidpointRounding.ToEven);

        if (0.0 > _r)
            return 0;

        if (255.0 < _r)
            return 255;

        return (byte)_r;
    }

    // 시안 h2: sin×43758은 float로는 무너지므로 반드시 double
    private static double H2(double _x, double _y)
    {
        double _v = Math.Sin(_x * 127.1 + _y * 311.7) * 43758.5453;
        return _v - Math.Floor(_v);
    }

    private static double Vn(double _x, double _y)
    {
        double _xi = Math.Floor(_x);
        double _yi = Math.Floor(_y);
        double _xf = _x - _xi;
        double _yf = _y - _yi;
        double _sx = _xf * _xf * (3.0 - 2.0 * _xf);
        double _sy = _yf * _yf * (3.0 - 2.0 * _yf);
        double _a = H2(_xi, _yi);
        double _b = H2(_xi + 1.0, _yi);
        double _c = H2(_xi, _yi + 1.0);
        double _d = H2(_xi + 1.0, _yi + 1.0);

        return _a + (_b - _a) * _sx + (_c - _a) * _sy + (_a - _b - _c + _d) * _sx * _sy;
    }

    private static double Sst(double _a, double _b, double _x)
    {
        double _u = Math.Min(1.0, Math.Max(0.0, (_x - _a) / (_b - _a)));
        return _u * _u * (3.0 - 2.0 * _u);
    }

    private static double Hypot(double _x, double _y)
    {
        return Math.Sqrt(_x * _x + _y * _y);
    }

    private static int RegionIndexOf(MapType _mapType)
    {
        switch (_mapType)
        {
            case MapType.WideGreenForest: return 0;
            case MapType.FluffySporeForest: return 1;
            case MapType.StarrootForest: return 2;
            case MapType.MagmaForest: return 3;
            default: return -1;
        }
    }

    // ----- 시간 변환(시안 tau0/real0/tau/real) -----

    private static double Tau0(double _t, double _rate)
    {
        if (1.0 == _rate)
            return _t;

        return Snap > _t ? TP - Snap + _t : TP + (_t - Snap) * _rate;
    }

    private static double Real0(double _x, double _rate)
    {
        if (1.0 == _rate)
            return _x;

        return TP > _x ? Math.Max(0.0, _x - (TP - Snap)) : Snap + (_x - TP) / _rate;
    }

    private static double TauOf(double _t, double _rate)
    {
        double _tp = Math.Ceiling(Real0(TP, _rate) * 30.0 - 1e-6) / 30.0;

        if (_t < _tp)
            return Tau0(_t, _rate);

        if (_t < _tp + HoldSeconds)
            return TP;

        return Tau0(_t - HoldSeconds, _rate);
    }

    private static double RealOf(double _x, double _rate)
    {
        return Real0(_x, _rate) + (TP < _x ? HoldSeconds : 0.0);
    }

    // ----- 색 -----

    private static double EncodeSrgb(double _v)
    {
        if (0.0 >= _v)
            return 0.0;

        return 0.0031308 >= _v ? 12.92 * _v : 1.055 * Math.Pow(_v, 1.0 / 2.4) - 0.055;
    }

    private static double GammaToLinear(double _v)
    {
        if (0.0 >= _v)
            return 0.0;

        return 0.04045 >= _v ? _v / 12.92 : Math.Pow((_v + 0.055) / 1.055, 2.4);
    }

    // 정점색 채널(0~1, sRGB 표기)을 TintChannel이 받는 계수로 바꾼다. Linear면 리니어로 디코드, 감마면 그대로.
    private double TintFactor(double _f)
    {
        return true == linearSpace ? GammaToLinear(_f) : _f;
    }

    // UI Image 색 곱. 엔진 실측(Linear): UI 정점색도 리니어로 바뀌어 곱해지므로 결과는 단순 곱에 가깝다(흰색×0.35→88, 흰색×0.415→106).
    // _f는 TintFactor를 거친 계수. Linear: enc(dec(c) × _f), 감마 공간이면 단순 곱.
    private byte TintChannel(byte _c, double _f)
    {
        if (1.0 <= _f)
            return _c;

        if (true == linearSpace)
            return ToByte(EncodeSrgb(decodeLut[_c] * _f) * 255.0);

        return ToByte(_c * _f);
    }

    private static int ColorId(Color32 _c)
    {
        return ((_c.r << 16) | (_c.g << 8) | _c.b) + 1;
    }

    // ----- 난수(mulberry32, 32비트 정수 연산) -----

    private double Rnd()
    {
        rndState += 0x6D2B79F5u;
        uint _t = (rndState ^ (rndState >> 15)) * (1u | rndState);
        _t = (_t + ((_t ^ (_t >> 7)) * (61u | _t))) ^ _t;
        return (_t ^ (_t >> 14)) / 4294967296.0;
    }

    // ----- 준비 -----

    private bool EnsureReady()
    {
        if (null == selfRect)
            selfRect = transform as RectTransform;

        if (null == texture)
        {
            if (null == image)
                image = GetComponent<RawImage>();

            texture = new Texture2D(OverWidth, OverHeight, TextureFormat.RGBA32, false);
            texture.name = "HUD_PopupNav_RegionUnlockFx";
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;

            pixels = new Color32[OverWidth * OverHeight];
            basePixels = new Color32[OverWidth * OverHeight];
            fxm = new int[OverWidth * OverHeight];
            lockedBase = new Color32[BtnWidth * BtnHeight];
            revealed = new bool[BtnWidth * BtnHeight];
            revealValue = new double[BtnWidth * BtnHeight];
            lavaNz = new double[BtnWidth * BtnHeight];
            seedFoldMax = new double[BtnWidth * BtnHeight];
            seedFolded = new bool[ParticleCapacity];
            lavaLattice = new double[LavaLatticeW * LavaLatticeH];
            tintCache = new byte[3 * 256];
            tintStampOf = new int[3 * 256];
            particles = new Particle[ParticleCapacity];
            seeds = new Seed[ParticleCapacity];
            pops = new Seed[ParticleCapacity];
            srcPix = new HUD_PopupNav_RegionLockFx.UnlockPix[SrcCapacity];

            texture.SetPixelData(pixels, 0);
            texture.Apply(false);

            image.texture = texture;
            image.color = Color.white;
            image.raycastTarget = false;
        }

        if (null == regionData)
        {
            if (null == regionArtTextures || RegionCount > regionArtTextures.Length || null == buttonShapeTexture || null == buttonOutlineTexture)
            {
                Debug.LogError("[HUD_PopupNav_RegionUnlockFx] 지역 그림·버튼 모양·테두리 텍스처가 연결되지 않았습니다.");
                return false;
            }

            for (int i = 0; i < RegionCount; i++)
            {
                if (null == regionArtTextures[i] || false == regionArtTextures[i].isReadable)
                {
                    Debug.LogError("[HUD_PopupNav_RegionUnlockFx] 지역 그림 텍스처가 없거나 Read/Write가 꺼져 있습니다: " + i);
                    return false;
                }
            }

            if (false == buttonShapeTexture.isReadable || false == buttonOutlineTexture.isReadable)
            {
                Debug.LogError("[HUD_PopupNav_RegionUnlockFx] Button·ButtonOutline 텍스처의 Read/Write가 꺼져 있습니다.");
                return false;
            }

            BuildRegionData(regionArtTextures, buttonShapeTexture, buttonOutlineTexture);
        }

        return true;
    }

    // 지역별 몸통·테두리·번짐 노이즈를 한 번만 만든다(시안 prep).
    private static void BuildRegionData(Texture2D[] _art, Texture2D _shape, Texture2D _outline)
    {
        Color32[] _bt = _shape.GetPixels32();
        Color32[] _ol = _outline.GetPixels32();
        int _max = BtnWidth * BtnHeight;
        RegionData[] _list = new RegionData[RegionCount];
        int[] _bucketOf = new int[_max];
        int[] _bucketCount = new int[24];
        int[] _bucketFill = new int[24];

        for (int r = 0; r < RegionCount; r++)
        {
            Color32[] _ar = _art[r].GetPixels32();
            RegionData _d = new RegionData();
            _d.x0 = posX[r];
            _d.y0 = posY[r];
            _d.bodyX = new int[_max];
            _d.bodyY = new int[_max];
            _d.bodyColor = new Color32[_max];
            _d.buttonColor = new Color32[_max];
            _d.staticNz = new double[_max];
            _d.sweepDist = new double[_max];
            _d.idx = new int[_max];
            _d.outlineX = new int[_max];
            _d.outlineY = new int[_max];

            for (int i = 0; i < _max; i++)
            {
                _d.idx[i] = -1;
            }

            Array.Clear(_bucketCount, 0, 24);

            for (int y = 0; y < BtnHeight; y++)
            {
                for (int x = 0; x < BtnWidth; x++)
                {
                    // GetPixels32는 아래 행부터라서 위에서부터 y행은 (BtnHeight-1-y)
                    int _k = (BtnHeight - 1 - y) * BtnWidth + x;

                    if (0 != _ol[_k].a)
                    {
                        _d.outlineX[_d.outlineCount] = x;
                        _d.outlineY[_d.outlineCount] = y;
                        _d.outlineCount++;
                    }
                    else if (0 != _bt[_k].a && 0 != _ar[_k].a)
                    {
                        int _j = _d.bodyCount;
                        int _px = _d.x0 + x;
                        int _py = _d.y0 + y;

                        _d.bodyX[_j] = _px;
                        _d.bodyY[_j] = _py;
                        _d.bodyColor[_j] = _ar[_k];
                        _d.buttonColor[_j] = _bt[_k];
                        _d.idx[y * BtnWidth + x] = _j;
                        // 마무리 쓸기의 중심 거리(DrawBody에서 매 스텝 같은 값을 다시 구하지 않게 미리 둔다)
                        _d.sweepDist[_j] = Hypot((_px - (_d.x0 + 72)) * 0.9, _py - (_d.y0 + 13));

                        switch (r)
                        {
                            case 0: _d.staticNz[_j] = H2(_px, 3.0) * 2.4; break;
                            case 1: _d.staticNz[_j] = (Vn(_px * 0.22, _py * 0.22) - 0.5) * 6.0; break;
                            case 2: _d.staticNz[_j] = H2(_px, _py) * 1.1; break;
                            default: _d.staticNz[_j] = 0.0; break;
                        }

                        // 흡수 목표 칸 묶음(가로 12 × 세로 2)
                        int _cx = Math.Min(11, (int)Math.Floor((x - y * 0.45) / 12.0));
                        int _cy = 13 > y ? 0 : 1;

                        if (0 <= _cx)
                        {
                            _bucketOf[_j] = _cy * 12 + _cx;
                            _bucketCount[_cy * 12 + _cx]++;
                        }
                        else
                        {
                            _bucketOf[_j] = -1;
                        }

                        _d.bodyCount++;
                    }
                }
            }

            int _nonEmpty = 0;

            for (int b = 0; b < 24; b++)
            {
                if (0 < _bucketCount[b])
                    _nonEmpty++;
            }

            _d.cells = new int[_nonEmpty][];
            int _ci = 0;

            for (int b = 0; b < 24; b++)
            {
                _bucketFill[b] = 0;

                if (0 < _bucketCount[b])
                {
                    _d.cells[_ci] = new int[_bucketCount[b]];
                    _bucketCount[b] = _ci + 1; // 이후 1-based 칸 번호로 재사용
                    _ci++;
                }
                else
                {
                    _bucketCount[b] = 0;
                }
            }

            for (int j = 0; j < _d.bodyCount; j++)
            {
                int _b = _bucketOf[j];

                if (0 > _b)
                    continue;

                int _cell = _bucketCount[_b] - 1;
                _d.cells[_cell][_bucketFill[_b]] = j;
                _bucketFill[_b]++;
            }

            _list[r] = _d;
        }

        regionData = _list;
    }

    // ----- 시뮬레이션 -----

    private void StepMotion(ref Particle _p, double _dt, double _t)
    {
        double _k;

        switch (regionIndex)
        {
            case 0:
                _k = Math.Pow(0.86, _dt * 30.0);
                _p.vx *= _k;
                _p.vy *= _k;
                _p.x += _p.vx * _dt + Math.Sin(_t * 12.0 + _p.i) * 0.35 * _dt * 30.0;
                _p.y += _p.vy * 0.55 * _dt;
                break;
            case 1:
                _k = Math.Pow(0.9, _dt * 30.0);
                _p.vx *= _k;
                _p.vy = _p.vy * _k - 14.0 * _dt;
                _p.x += _p.vx * _dt + Math.Sin(_t * 8.0 + _p.i) * 0.3 * _dt * 30.0;
                _p.y += _p.vy * _dt;
                break;
            case 2:
                _k = Math.Pow(0.8, _dt * 30.0);
                _p.vx *= _k;
                _p.vy *= _k;
                _p.x += _p.vx * _dt;
                _p.y += _p.vy * _dt;
                break;
            default:
                _p.vy += 260.0 * _dt;
                _k = Math.Pow(0.93, _dt * 30.0);
                _p.vx *= _k;
                _p.vy *= _k;
                _p.x += _p.vx * _dt;
                _p.y += _p.vy * _dt;
                break;
        }
    }

    // 씨앗 목록을 비울 때 접어 둔 값도 같이 비운다.
    private void ResetSeedFold()
    {
        Array.Clear(seedFolded, 0, seedFolded.Length);

        for (int j = 0; j < seedFoldMax.Length; j++)
        {
            seedFoldMax[j] = double.NegativeInfinity;
        }
    }

    // 펑 프레임에 입자를 만든다. 자물쇠 조각 → 지역 대표 입자 → 불티 순서, rnd 호출 순서는 시안과 같다.
    private void CreateParticles()
    {
        particleCount = 0;
        seedCount = 0;
        ResetSeedFold();
        popCount = 0;
        rndState = (uint)(1234 + regionIndex * 77);

        int _x0 = region.x0;
        int _y0 = region.y0;
        int _lcx = _x0 + 72;
        int _lcy = _y0 + 15;
        int _ox = _x0 + 66;
        int _oy = _y0 + 5;
        double _sMin = speedMin[regionIndex];
        double _sMax = speedMax[regionIndex];
        double _up = upSpeed[regionIndex];
        int _srcCount = Math.Min(SrcCapacity, lockFx.BuildUnlockSnapshot(TP - 4.0 / 30.0, srcPix));
        int _ci = 0;

        for (int i = 0; i < _srcCount; i++)
        {
            HUD_PopupNav_RegionLockFx.UnlockPix _s = srcPix[i];
            double _px = _ox + _s.x;
            double _py = _oy + _s.y;
            double _a = Math.Atan2(_py - _lcy, _px - _lcx) + (Rnd() - 0.5) * 0.9;
            double _sp = (_sMin * 0.5 + Rnd() * (_sMax * 1.2 - _sMin * 0.5)) * 1.9;
            double _sxk = 1.5;
            bool _dark = _s.isDark;

            // 체크무늬로 솎아 처음부터 같은 색 조각이 2x2로 붙지 않게 한다
            if ((_s.x + _s.y) % 2 != (true == _dark ? 1 : 0))
                continue;

            if (true == _dark && 0.5 > Rnd())
                continue;

            if (ParticleCapacity <= particleCount)
                break;

            Particle _p = new Particle();
            _p.i = i;
            _p.x = _px;
            _p.y = _py;
            _p.px = _px;
            _p.py = _py;
            _p.vx = Math.Cos(_a) * _sp * _sxk;
            _p.vy = Math.Sin(_a) * _sp - (0.0 < _up ? _up * (0.5 + Rnd()) : 0.0);
            _p.c = _s.color;
            _p.shape = ShapeDot;
            _p.dark = _dark;

            if (true == _dark)
            {
                _p.die = TP + 0.12 + Rnd() * 0.25;
            }
            else
            {
                int[] _cell = region.cells[(_ci * 7) % region.cells.Length];
                _ci++;
                int _tg = _cell[(int)Math.Floor(Rnd() * _cell.Length)];
                _p.ta = TA0 + Rnd() * 0.32;
                _p.dur = 0.26 + Rnd() * 0.16 + 0.08;
                _p.tx = region.bodyX[_tg];
                _p.ty = region.bodyY[_tg];
                _p.sw = (0.5 > Rnd() ? -1.0 : 1.0) * (0.25 + Rnd() * 0.35);
            }

            particles[particleCount] = _p;
            particleCount++;
        }

        for (int i = 0; i < 14; i++)
        {
            double _a = Rnd() * Math.PI * 2.0;
            double _sp = _sMax * (0.35 + Rnd() * 1.05) * 1.7;
            double _rr = Rnd() * 3.0;
            int[] _cell = region.cells[(int)Math.Floor(Rnd() * region.cells.Length)];
            int _tg = _cell[(int)Math.Floor(Rnd() * _cell.Length)];
            int _sx0 = RoundJs(_lcx + Math.Cos(_a) * _rr);
            int _sy0 = RoundJs(_lcy - 2 + Math.Sin(_a) * _rr);

            if (ParticleCapacity <= particleCount)
                break;

            Particle _p = new Particle();
            _p.i = 900 + i;
            _p.x = _sx0;
            _p.y = _sy0;
            _p.px = _sx0;
            _p.py = _sy0;
            _p.vx = Math.Cos(_a) * _sp * 1.5;
            _p.vy = Math.Sin(_a) * _sp - (0.0 < _up ? _up * 1.3 : 0.0);
            _p.c = 0 == i % 2 ? sigColorA[regionIndex] : sigColorB[regionIndex];
            _p.shape = 0 == i % 2 ? sigShapeA[regionIndex] : sigShapeB[regionIndex];
            _p.sig = true;
            _p.ta = TA0 + 0.05 + Rnd() * 0.3;
            _p.dur = 0.3 + Rnd() * 0.12;
            _p.tx = region.bodyX[_tg];
            _p.ty = region.bodyY[_tg];
            _p.sw = (0.5 > Rnd() ? -1.0 : 1.0) * 0.4;
            particles[particleCount] = _p;
            particleCount++;
        }

        for (int i = 0; i < 14; i++)
        {
            double _a = Rnd() * Math.PI * 2.0;
            double _sp = 70.0 + Rnd() * 200.0;
            double _rr = Rnd() * 3.0;
            int _sx0 = RoundJs(_lcx + Math.Cos(_a) * _rr);
            int _sy0 = RoundJs(_lcy - 2 + Math.Sin(_a) * _rr);

            if (ParticleCapacity <= particleCount)
                break;

            Particle _p = new Particle();
            _p.i = 950 + i;
            _p.x = _sx0;
            _p.y = _sy0;
            _p.px = _sx0;
            _p.py = _sy0;
            _p.vx = Math.Cos(_a) * _sp * 1.6;
            _p.vy = Math.Sin(_a) * _sp * 0.7;
            _p.c = 0 != i % 2 ? rimColors[regionIndex] : ringColors[regionIndex];
            _p.shape = 0 != i % 2 ? ShapeCross : ShapePlus;
            _p.burst = true;
            _p.die = TP + 0.22 + Rnd() * 0.2;
            particles[particleCount] = _p;
            particleCount++;
        }
    }

    private void StepParticles(double _t, double _dt)
    {
        int _lcx = region.x0 + 72;
        int _lcy = region.y0 + 15;

        for (int k = 0; k < particleCount; k++)
        {
            if (true == particles[k].gone)
                continue;

            particles[k].px = particles[k].x;
            particles[k].py = particles[k].y;

            if (true == particles[k].dark || true == particles[k].burst)
            {
                if (_t >= particles[k].die)
                {
                    particles[k].gone = true;
                    continue;
                }

                if (true == particles[k].burst)
                {
                    double _bk = Math.Pow(0.8, _dt * 30.0);
                    particles[k].vx *= _bk;
                    particles[k].vy *= _bk;
                    particles[k].x += particles[k].vx * _dt;
                    particles[k].y += particles[k].vy * _dt;
                }
                else
                {
                    StepMotion(ref particles[k], _dt, _t);
                }

                continue;
            }

            if (_t < particles[k].ta)
            {
                StepMotion(ref particles[k], _dt, _t);
                continue;
            }

            if (false == particles[k].absorbing)
            {
                particles[k].absorbing = true;
                particles[k].ax = particles[k].x;
                particles[k].ay = particles[k].y;
                double _dx = particles[k].x - _lcx;
                double _dy = particles[k].y - _lcy;
                particles[k].kx = particles[k].x + _dx * 0.35 - _dy * particles[k].sw * 1.6;
                particles[k].ky = particles[k].y + _dy * 0.35 + _dx * particles[k].sw * 0.6;
            }

            double _u = Math.Min(1.0, (_t - particles[k].ta) / particles[k].dur);
            double _e = _u * _u;
            double _m = 1.0 - _e;
            particles[k].x = _m * _m * particles[k].ax + 2.0 * _m * _e * particles[k].kx + _e * _e * particles[k].tx;
            particles[k].y = _m * _m * particles[k].ay + 2.0 * _m * _e * particles[k].ky + _e * _e * particles[k].ty;

            if (1.0 <= _u)
            {
                particles[k].gone = true;

                if (seedCount < seeds.Length)
                {
                    seeds[seedCount].x = particles[k].tx;
                    seeds[seedCount].y = particles[k].ty;
                    seeds[seedCount].b = _t;
                    seedCount++;
                }

                if (popCount < pops.Length)
                {
                    pops[popCount].x = particles[k].tx;
                    pops[popCount].y = particles[k].ty;
                    pops[popCount].b = _t;
                    pops[popCount].sig = particles[k].sig;
                    popCount++;
                }
            }
        }
    }

    // 현재 stepCount 프레임의 시뮬레이션을 한 스텝 진행한다.
    private void SimStep()
    {
        double _t = TauOf(stepCount / 30.0, rate);

        if (false == created && TP <= _t)
        {
            CreateParticles();
            created = true;
            firstFrame = stepCount;
        }

        if (true == created)
        {
            double _dt = stepCount == firstFrame ? (_t - TP + 1.0 / 30.0) : (_t - TauOf((stepCount - 1) / 30.0, rate));
            StepParticles(_t, _dt);
        }
    }

    // 검수용: 한 스텝 진행하고 다시 그린다.
    private void StepOnce()
    {
        stepCount++;
        SimStep();
        Redraw();

        if (endFrame <= stepCount)
            EndPlay(true);
    }

    // ----- 그리기 도구(텍스처에 찍는 점은 아트 1px 격자 정수 좌표, 패널 좌표 입력. G로 시작하는 것은 입자 그래픽용 소수 좌표) -----

    private int PixelIndex(int _ox, int _oy)
    {
        return (OverHeight - 1 - _oy) * OverWidth + _ox;
    }

    private void PutPanel(int _x, int _y, Color32 _c, int _fxId)
    {
        int _ox = _x - region.x0 + PadX;
        int _oy = _y - region.y0 + PadY;

        if (0 > _ox || OverWidth <= _ox || 0 > _oy || OverHeight <= _oy)
            return;

        int _i = PixelIndex(_ox, _oy);
        pixels[_i] = new Color32(_c.r, _c.g, _c.b, 255);
        fxm[_i] = _fxId;
    }

    private void FPut(double _x, double _y, Color32 _c)
    {
        PutPanel(RoundJs(_x), RoundJs(_y), _c, ColorId(_c));
    }

    private void FPutInt(int _x, int _y, Color32 _c)
    {
        PutPanel(_x, _y, _c, ColorId(_c));
    }

    private void SPutInt(int _x, int _y, Color32 _c)
    {
        PutPanel(_x, _y, _c, -ColorId(_c));
    }

    // 입자 그래픽용 칸: 패널 좌표를 PutPanel과 같은 식으로 오버레이 좌표로 옮기되 반올림하지 않는다. 오버레이 밖이면 건너뛴다.
    private void GCell(double _x, double _y, Color32 _c)
    {
        float _ox = (float)(_x - region.x0 + PadX);
        float _oy = (float)(_y - region.y0 + PadY);

        if (-1f >= _ox || OverWidth <= _ox || -1f >= _oy || OverHeight <= _oy)
            return;

        particleGraphic.AddCell(_ox, _oy, new Color32(_c.r, _c.g, _c.b, 255));
    }

    // Shape와 같은 모양·칸 오프셋을 소수 중심에서 그대로 낸다(중심 반올림 없음).
    private void GShape(double _x, double _y, byte _s, Color32 _c)
    {
        if (ShapeDiamond == _s)
        {
            for (int dy = -2; dy <= 2; dy++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    if (2 >= Math.Abs(dx) + Math.Abs(dy))
                        GCell(_x + dx, _y + dy, _c);
                }
            }

            return;
        }

        if (ShapeCircle == _s)
        {
            for (int dy = -1; dy <= 2; dy++)
            {
                for (int dx = -1; dx <= 2; dx++)
                {
                    if (false == ((-1 == dx || 2 == dx) && (-1 == dy || 2 == dy)))
                        GCell(_x + dx, _y + dy, _c);
                }
            }

            return;
        }

        if (ShapeHollow != _s)
            GCell(_x, _y, _c);

        if (ShapePlus == _s || ShapeHollow == _s)
        {
            GCell(_x + 1, _y, _c);
            GCell(_x - 1, _y, _c);
            GCell(_x, _y + 1, _c);
            GCell(_x, _y - 1, _c);
        }
        else if (ShapeCross == _s)
        {
            GCell(_x + 1, _y + 1, _c);
            GCell(_x - 1, _y - 1, _c);
            GCell(_x + 1, _y - 1, _c);
            GCell(_x - 1, _y + 1, _c);
        }
    }

    private void Shape(double _x, double _y, byte _s, Color32 _c)
    {
        int _xi = RoundJs(_x);
        int _yi = RoundJs(_y);

        if (ShapeDiamond == _s)
        {
            for (int dy = -2; dy <= 2; dy++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    if (2 >= Math.Abs(dx) + Math.Abs(dy))
                        SPutInt(_xi + dx, _yi + dy, _c);
                }
            }

            return;
        }

        if (ShapeCircle == _s)
        {
            for (int dy = -1; dy <= 2; dy++)
            {
                for (int dx = -1; dx <= 2; dx++)
                {
                    if (false == ((-1 == dx || 2 == dx) && (-1 == dy || 2 == dy)))
                        SPutInt(_xi + dx, _yi + dy, _c);
                }
            }

            return;
        }

        if (ShapeHollow != _s)
            FPutInt(_xi, _yi, _c);

        if (ShapePlus == _s || ShapeHollow == _s)
        {
            FPutInt(_xi + 1, _yi, _c);
            FPutInt(_xi - 1, _yi, _c);
            FPutInt(_xi, _yi + 1, _c);
            FPutInt(_xi, _yi - 1, _c);
        }
        else if (ShapeCross == _s)
        {
            FPutInt(_xi + 1, _yi + 1, _c);
            FPutInt(_xi - 1, _yi - 1, _c);
            FPutInt(_xi + 1, _yi - 1, _c);
            FPutInt(_xi - 1, _yi + 1, _c);
        }
    }

    // ----- 그리기 -----

    private void DrawCharge(double _t)
    {
        double _boost = Sst(0.08, TP - 0.1, _t);
        int _lift = TP - Snap <= _t ? 2 : (TP - 0.16 <= _t ? 1 : 0);

        double _rf = 1.0 == rate ? 1.0 : 0.5;
        bool _sil = TP - 2.0 / 30.0 * _rf <= _t;
        Color32 _silColor = TP - 1.0 / 30.0 * _rf <= _t ? rimColors[regionIndex] : whiteColor;

        lockFx.SetUnlockCharge((float)_boost, _lift, _sil, _silColor, (float)_t);
    }

    private void DrawBody(double _t)
    {
        int _x0 = region.x0;
        int _y0 = region.y0;
        int _n = region.bodyCount;
        bool _lava = 3 == regionIndex;
        bool _grass = 0 == regionIndex;
        double[] _nz = _lava ? lavaNz : region.staticNz;
        Color32 _rim = rimColors[regionIndex];

        if (true == _lava)
        {
            double _lt = _t * 2.0;
            FillLavaLattice(_lt);

            for (int j = 0; j < _n; j++)
            {
                _nz[j] = (VnLattice(region.bodyX[j] * 0.2 - _lt, region.bodyY[j] * 0.3 + _lt * 0.4) - 0.5) * 7.0;
            }
        }

        for (int j = 0; j < _n; j++)
        {
            revealValue[j] = -99.0;
        }

        // 씨앗마다 반지름 상자 안의 칸만 돌아 칸별 최댓값을 갱신한다(결과는 전체 순회와 같다).
        // 다 자란 씨앗(반지름 12)은 이후 스텝에서도 반지름·상자·거리가 그대로라(_t는 줄지 않음) 처음 한 번만 돌아
        // 칸별 (12 - 거리) 최댓값에 접어 두고, 아래에서 노이즈를 빼 비교한다. 반올림은 단조라 max(a - nz) = max(a) - nz로 값이 같다.
        for (int k = 0; k < seedCount; k++)
        {
            if (true == seedFolded[k])
                continue;

            double _r = Math.Min(12.0, 40.0 * (_t - seeds[k].b));

            if (0.0 >= _r)
                continue;

            bool _full = 12.0 == _r;

            int _hx = (int)Math.Ceiling((_r + 4.0) / (_lava ? 0.8 : 1.0)) + 1;
            int _hy = (int)Math.Ceiling((_r + 4.0) / (_grass ? 0.55 : 1.0)) + 1;
            int _sx = (int)seeds[k].x - _x0;
            int _sy = (int)seeds[k].y - _y0;
            int _lx0 = Math.Max(0, _sx - _hx);
            int _lx1 = Math.Min(BtnWidth - 1, _sx + _hx);
            int _ly0 = Math.Max(0, _sy - _hy);
            int _ly1 = Math.Min(BtnHeight - 1, _sy + _hy);

            for (int ly = _ly0; ly <= _ly1; ly++)
            {
                for (int lx = _lx0; lx <= _lx1; lx++)
                {
                    int _j = region.idx[ly * BtnWidth + lx];

                    if (0 > _j)
                        continue;

                    double _dx = region.bodyX[_j] - seeds[k].x;
                    double _dy = region.bodyY[_j] - seeds[k].y;
                    double _d = _grass ? Hypot(_dx, _dy * 0.55) : (_lava ? Hypot(_dx * 0.8, _dy) : Hypot(_dx, _dy));

                    if (true == _full)
                    {
                        double _a = _r - _d;

                        if (_a > seedFoldMax[_j])
                            seedFoldMax[_j] = _a;

                        continue;
                    }

                    double _v = _r - _d - _nz[_j];

                    if (_v > revealValue[_j])
                        revealValue[_j] = _v;
                }
            }

            if (true == _full)
                seedFolded[k] = true;
        }

        for (int j = 0; j < _n; j++)
        {
            double _a = seedFoldMax[j];

            if (double.NegativeInfinity == _a)
                continue;

            double _v = _a - _nz[j];

            if (_v > revealValue[j])
                revealValue[j] = _v;
        }

        if (TFB < _t)
        {
            double _sweep = 210.0 * (_t - TFB);

            for (int j = 0; j < _n; j++)
            {
                double _v = _sweep - region.sweepDist[j] - _nz[j];

                if (_v > revealValue[j])
                    revealValue[j] = _v;
            }
        }

        for (int j = 0; j < _n; j++)
        {
            revealed[j] = 0.0 < revealValue[j];
        }

        // 밝기: 시안은 DIM(0.6)으로 가라앉지만 여기서는 버튼의 일반 배경색으로 가라앉아 끝에서 Background와 같은 색이 된다.
        double _bsh = TF + 0.45 > _t ? 0.0 : Sst(TF + 0.45, TF + 0.95, _t);
        double _fr = TintFactor(1.0 - (1.0 - normalTint.r) * _bsh);
        double _fg = TintFactor(1.0 - (1.0 - normalTint.g) * _bsh);
        double _fb = TintFactor(1.0 - (1.0 - normalTint.b) * _bsh);
        bool _edgePhase = TF + 0.3 > _t;
        tintStamp++;

        for (int j = 0; j < _n; j++)
        {
            if (false == revealed[j])
                continue;

            Color32 _c0 = region.bodyColor[j];
            double _r = 0.0 < _bsh ? TintCached(0, _c0.r, _fr) : _c0.r;
            double _g = 0.0 < _bsh ? TintCached(1, _c0.g, _fg) : _c0.g;
            double _b = 0.0 < _bsh ? TintCached(2, _c0.b, _fb) : _c0.b;

            if (true == _edgePhase)
            {
                int _lx = region.bodyX[j] - _x0;
                int _ly = region.bodyY[j] - _y0;
                bool _edge = IsEdge(_lx + 1, _ly) || IsEdge(_lx - 1, _ly) || IsEdge(_lx, _ly + 1) || IsEdge(_lx, _ly - 1);

                if (true == _edge)
                {
                    _r = _rim.r;
                    _g = _rim.g;
                    _b = _rim.b;
                }
                else if (3.2 > revealValue[j])
                {
                    _r = _r + (_rim.r - _r) * 0.4;
                    _g = _g + (_rim.g - _g) * 0.4;
                    _b = _b + (_rim.b - _b) * 0.4;
                }
            }

            int _i = PixelIndex(region.bodyX[j] - _x0 + PadX, region.bodyY[j] - _y0 + PadY);
            pixels[_i] = new Color32(ToByte(_r), ToByte(_g), ToByte(_b), 255);
        }
    }

    // TintChannel 결과를 이번 스텝 안에서 채널·입력값별로 한 번만 구한다(같은 입력이면 같은 값).
    private byte TintCached(int _ch, byte _c, double _f)
    {
        int _k = _ch * 256 + _c;

        if (tintStamp != tintStampOf[_k])
        {
            tintStampOf[_k] = tintStamp;
            tintCache[_k] = TintChannel(_c, _f);
        }

        return tintCache[_k];
    }

    // 이번 스텝 용암 노이즈가 닿는 격자점의 H2를 미리 구한다. 격자 원점은 lavaLatticeX0·Y0(정수 double).
    private void FillLavaLattice(double _lt)
    {
        int _bx0 = region.x0;
        int _by0 = region.y0;
        double _x0 = Math.Floor(_bx0 * 0.2 - _lt);
        double _x1 = Math.Floor((_bx0 + BtnWidth - 1) * 0.2 - _lt) + 1.0;
        double _y0 = Math.Floor(_by0 * 0.3 + _lt * 0.4);
        double _y1 = Math.Floor((_by0 + BtnHeight - 1) * 0.3 + _lt * 0.4) + 1.0;

        lavaLatticeX0 = _x0;
        lavaLatticeY0 = _y0;
        lavaLatticeCols = (int)(_x1 - _x0) + 1;
        lavaLatticeRows = (int)(_y1 - _y0) + 1;

        if (LavaLatticeW < lavaLatticeCols || LavaLatticeH < lavaLatticeRows)
        {
            lavaLatticeCols = 0;
            lavaLatticeRows = 0;
            return;
        }

        for (int iy = 0; iy < lavaLatticeRows; iy++)
        {
            for (int ix = 0; ix < lavaLatticeCols; ix++)
            {
                lavaLattice[iy * LavaLatticeW + ix] = H2(_x0 + ix, _y0 + iy);
            }
        }
    }

    // Vn과 같은 식. 격자점 해시는 FillLavaLattice가 채운 값을 쓴다(범위 밖이면 직접 구한다).
    private double VnLattice(double _x, double _y)
    {
        double _xi = Math.Floor(_x);
        double _yi = Math.Floor(_y);
        int _ix = (int)(_xi - lavaLatticeX0);
        int _iy = (int)(_yi - lavaLatticeY0);

        if (0 > _ix || 0 > _iy || lavaLatticeCols <= _ix + 1 || lavaLatticeRows <= _iy + 1)
            return Vn(_x, _y);

        double _xf = _x - _xi;
        double _yf = _y - _yi;
        double _sx = _xf * _xf * (3.0 - 2.0 * _xf);
        double _sy = _yf * _yf * (3.0 - 2.0 * _yf);
        int _o = _iy * LavaLatticeW + _ix;
        double _a = lavaLattice[_o];
        double _b = lavaLattice[_o + 1];
        double _c = lavaLattice[_o + LavaLatticeW];
        double _d = lavaLattice[_o + LavaLatticeW + 1];

        return _a + (_b - _a) * _sx + (_c - _a) * _sy + (_a - _b - _c + _d) * _sx * _sy;
    }

    // 이웃 칸이 몸통이면서 아직 드러나지 않았는가
    private bool IsEdge(int _lx, int _ly)
    {
        if (0 > _lx || BtnWidth <= _lx || 0 > _ly || BtnHeight <= _ly)
            return false;

        int _q = region.idx[_ly * BtnWidth + _lx];
        return 0 <= _q && false == revealed[_q];
    }

    private void DrawFlash(double _t)
    {
        double _k = TP + 0.05 > _t ? 0.4 : 0.18;
        Color32 _ring = ringColors[regionIndex];

        for (int j = 0; j < region.bodyCount; j++)
        {
            Color32 _b = lockedBase[j];
            int _i = PixelIndex(region.bodyX[j] - region.x0 + PadX, region.bodyY[j] - region.y0 + PadY);
            pixels[_i] = new Color32(
                ToByte(_b.r + (_ring.r - _b.r) * _k),
                ToByte(_b.g + (_ring.g - _b.g) * _k),
                ToByte(_b.b + (_ring.b - _b.b) * _k),
                255);
        }
    }

    private void DrawOutline(Color32 _c)
    {
        for (int j = 0; j < region.outlineCount; j++)
        {
            pixels[PixelIndex(region.outlineX[j] + PadX, region.outlineY[j] + PadY)] = new Color32(_c.r, _c.g, _c.b, 255);
        }
    }

    private void DrawPop(double _t)
    {
        double _a = _t - TP;
        int _cx = region.x0 + 72;
        int _cy = region.y0 + 15;
        Color32 _rim = rimColors[regionIndex];
        Color32 _ring = ringColors[regionIndex];

        if (0.035 > _a)
            Shape(_cx, _cy - 2, ShapeDiamond, whiteColor);
        else if (0.07 > _a)
            Shape(_cx, _cy - 2, ShapeDiamond, _rim);
        else if (0.1 > _a)
            Shape(_cx, _cy - 2, ShapePlus, _rim);
        else if (0.135 > _a)
            FPut(_cx, _cy - 2, _rim);

        for (int k = 0; k < 12; k++)
        {
            int _side = 0 != k % 2 ? 1 : -1;
            double _dist = 10 + (k / 2) * 11 + H2(k, 31.0) * 5.0;
            double _px = _cx + _side * _dist;
            double _py = region.y0 + 5 + RoundJs(H2(k, 32.0) * 16.0);
            double _d = 0.02 + _dist / 70.0 * 0.16;
            int _age = (int)Math.Floor((_a - _d) * 30.0);

            if (0 > _age)
                continue;

            bool _big = 0 == k % 3;
            byte[] _seq = true == _big ? popSeqBig : popSeqSmall;

            if (_seq.Length <= _age)
                continue;

            Color32 _c = true == _big ? _rim : (0 != k % 2 ? _ring : _rim);
            Shape(_px, _py, _seq[_age], _c);
        }
    }

    // 움직이는 입자를 particleGraphic에 소수 위치로 쏟는다. 머리 위치는 직전 스텝(px,py)과 현재 스텝(x,y)을 _alpha로 보간한다.
    private void DrawParticles(double _t, double _alpha)
    {
        double _a = _t - TP;
        bool _twinkle = 2 == regionIndex;

        for (int k = 0; k < particleCount; k++)
        {
            if (true == particles[k].gone)
                continue;

            byte _s = particles[k].shape;

            if (true == particles[k].sig)
            {
                bool _big = ShapeDiamond == _s || ShapeCircle == _s;

                if (false == particles[k].absorbing)
                {
                    if (true == _twinkle && ShapePlus == _s)
                        _s = 0 != (stepCount / 3) % 2 ? ShapeCross : ShapePlus;
                    else if (true == _big)
                        _s = 0.18 > _a ? _s : (0.34 > _a ? ShapePlus : ShapeDot);
                    else
                        _s = 0.34 > _a ? _s : ShapeDot;
                }
                else
                {
                    _s = ShapeDot;
                }
            }

            if (true == particles[k].burst)
            {
                double _life = particles[k].die - _t;
                _s = 0.08 > _life ? ShapeDot : _s;
            }

            if (true == particles[k].dark)
                _s = ShapeDot;

            double _mx = particles[k].x - particles[k].px;
            double _my = particles[k].y - particles[k].py;
            double _len = Hypot(_mx, _my);
            double _hx = particles[k].px + _mx * _alpha;
            double _hy = particles[k].py + _my * _alpha;
            bool _tail = false == particles[k].dark && false == particles[k].burst && true == particles[k].absorbing && 1.5 < _len;

            if (true == _tail)
            {
                double _ux = _mx / _len;
                double _uy = _my / _len;

                for (int i = 1; i <= 3; i++)
                {
                    GCell(_hx - _ux * i, _hy - _uy * i, particles[k].c);
                }
            }

            GShape(_hx, _hy, _s, particles[k].c);
        }
    }

    private void DrawPopFlashes(double _t)
    {
        Color32 _rim = rimColors[regionIndex];

        for (int k = 0; k < popCount; k++)
        {
            double _a = _t - pops[k].b;

            if (0.0 > _a || 0.1 <= _a)
                continue;

            if (true == pops[k].sig)
                Shape(pops[k].x, pops[k].y, 0.05 > _a ? ShapePlus : ShapeDot, _rim);
            else if (0.04 > _a)
                FPut(pops[k].x, pops[k].y, whiteColor);
        }
    }

    // 지역 마무리 입자(시안 finish). _a는 연속 시간 기준이라 움직임이 매 프레임 부드럽고, 모양 단계 판정은 그대로다.
    private void DrawFinish(double _a)
    {
        int _x0 = region.x0;
        int _y0 = region.y0;
        int _f = stepCount;

        switch (regionIndex)
        {
            case 0:
                for (int i = 0; i < 6; i++)
                {
                    double _u = (_a - i * 0.06) / 0.85;

                    if (0.0 > _u || 1.0 <= _u)
                        continue;

                    double _sx = _x0 + 20 + H2(i, 4.0) * 100.0;
                    GShape(_sx + Math.Sin(_u * 7.0 + i) * 3.0 + _u * 8.0 * (0 != i % 2 ? 1 : -1), _y0 + 3 - _u * 14.0, 0.5 > _u ? ShapePlus : ShapeDot, grassLeafColor);
                }
                break;
            case 1:
                for (int i = 0; i < 10; i++)
                {
                    double _u = (_a - i * 0.05) / 0.85;

                    if (0.0 > _u || 1.0 <= _u)
                        continue;

                    double _sx = _x0 + 14 + H2(i, 9.0) * 112.0;
                    GShape(_sx + Math.Sin(_u * 9.0 + i * 2) * 2.0, _y0 + 20 - H2(i, 5.0) * 10.0 - _u * 18.0, 0.4 > _u ? ShapeHollow : ShapeDot, sporeColor);
                }
                break;
            case 2:
                for (int i = 0; i < 7; i++)
                {
                    int _s = (int)Math.Floor((_a - i * 0.06) * 30.0);

                    if (0 > _s || 7 <= _s)
                        continue;

                    byte _shape = 2 > _s ? ShapeDiamond : (4 > _s ? ShapePlus : (5 > _s ? ShapeCross : ShapeDot));
                    GShape(_x0 + 14 + i * 19 + H2(i, 8.0) * 6.0, _y0 + 4 + H2(i, 9.0) * 17.0, _shape, starColor);
                }

                for (int i = 0; i < 4; i++)
                {
                    int _s = (int)Math.Floor((_a - 0.45 - i * 0.12) * 30.0);

                    if (0 > _s || 7 <= _s)
                        continue;

                    double _sx = _x0 + 18 + i * 30 + H2(i, 2.0) * 10.0;
                    double _sy = _y0 + 5 + H2(i, 3.0) * 14.0;
                    byte _shape = 3 > _s ? ShapePlus : (5 > _s ? ShapeCross : ShapeDot);
                    GShape(_sx, _sy, _shape, starColor);
                }
                break;
            default:
                for (int i = 0; i < 10; i++)
                {
                    double _u = (_a - i * 0.05) / 0.85;

                    if (0.0 > _u || 1.0 <= _u)
                        continue;

                    if (0.22 > H2(i, _f))
                        continue;

                    double _sx = _x0 + 16 + H2(i, 7.0) * 110.0;
                    GShape(_sx + Math.Sin(_u * 5.0 + i) * 1.5, _y0 + 22 - _u * 22.0, 0.35 > _u ? ShapePlus : ShapeDot, lavaEmberColor);
                }
                break;
        }
    }

    // 입자끼리 겹쳐 같은 색 2x2가 생기면 오른쪽 아래 점을 지운다(팻픽셀 금지). ●·◆는 음수 번호라 대상이 아니다.
    private void Declump()
    {
        for (int oy = 0; oy < OverHeight - 1; oy++)
        {
            for (int ox = 0; ox < OverWidth - 1; ox++)
            {
                int _i = PixelIndex(ox, oy);
                int _a = fxm[_i];

                if (0 >= _a)
                    continue;

                int _right = PixelIndex(ox + 1, oy);
                int _down = PixelIndex(ox, oy + 1);
                int _diag = PixelIndex(ox + 1, oy + 1);

                if (_a == fxm[_right] && _a == fxm[_down] && _a == fxm[_diag])
                {
                    pixels[_diag] = basePixels[_diag];
                    fxm[_diag] = 0;
                }
            }
        }
    }

    // 오버레이를 버튼 왼쪽 위 기준으로 놓는다(호버로 Visual이 움직여도 따라간다). 로컬 좌표를 정수로 반올림.
    private void UpdatePlacement()
    {
        Transform _parent = selfRect.parent;

        if (null == _parent || null == buttonRect)
            return;

        buttonRect.GetWorldCorners(corners);
        Vector3 _tl = _parent.InverseTransformPoint(corners[1]);
        Vector3 _pos = selfRect.localPosition;
        selfRect.localPosition = new Vector3(Mathf.Round(_tl.x) - PadX, Mathf.Round(_tl.y) + PadY, _pos.z);
    }

    // 펑 직후 흔들림 표의 _i번 값(표 밖은 0이라 마지막 값 뒤에서 원래 자리로 부드럽게 돌아온다)
    private static float ShakeEntry(int[] _table, int _i)
    {
        return 0 <= _i && _i < _table.Length ? _table[_i] : 0f;
    }

    // 연속 스텝 위치(stepCount + 남은 비율)로 표의 이웃 두 값을 선형 보간한다. 매 프레임 호출된다.
    private void UpdateShake()
    {
        if (null == shakeTarget)
            return;

        double _s = stepCount + stepAccumulator / StepSeconds - (popFrame + 2);

        if (-1.0 < _s && _s < shakeX.Length)
        {
            int _k = (int)Math.Floor(_s);
            float _f = (float)(_s - _k);
            float _sx = ShakeEntry(shakeX, _k) + (ShakeEntry(shakeX, _k + 1) - ShakeEntry(shakeX, _k)) * _f;
            float _sy = ShakeEntry(shakeY, _k) + (ShakeEntry(shakeY, _k + 1) - ShakeEntry(shakeY, _k)) * _f;

            shakeTarget.localPosition = shakeBasePos + new Vector3(_sx, -_sy, 0f);
            shakeApplied = true;
        }
        else if (true == shakeApplied)
        {
            shakeTarget.localPosition = shakeBasePos;
            shakeApplied = false;
        }
    }

    // 지역·구간 번호·채널로 정한 -1~1 값(결정적, 할당 없음)
    private double ShakeNoise(int _segment, double _channel)
    {
        return H2(_segment + regionIndex * 131, _channel) * 2.0 - 1.0;
    }

    // 구간 _segment와 다음 구간의 목표값을 smoothstep으로 이은 값(-1~1)
    private double ShakeValue(int _segment, double _fraction, double _channel)
    {
        double _a = ShakeNoise(_segment, _channel);
        double _b = ShakeNoise(_segment + 1, _channel);
        double _e = _fraction * _fraction * (3.0 - 2.0 * _fraction);

        return _a + (_b - _a) * _e;
    }

    // 충전 떨림: 매 프레임 연속 시간 _t(τ)로 자물쇠를 소수 위치·회전으로 흔든다. 세기는 펑 직전까지 점점 세진다.
    private void UpdateChargeShake(double _t)
    {
        if (null == lockRect || true == lockHidden || TP <= _t)
            return;

        double _amp = 0.12 <= _t ? Sst(0.08, TP - 0.1, _t) : 0.0;
        double _u = _t * ChargeShakeVibrato;
        int _seg = (int)Math.Floor(_u);
        double _fr = _u - _seg;
        float _ox = (float)(ShakeValue(_seg, _fr, 1.0) * ChargeShakeStrength * _amp);
        float _oy = (float)(ShakeValue(_seg, _fr, 2.0) * ChargeShakeStrength * _amp);
        float _rot = (float)(ShakeValue(_seg, _fr, 3.0) * ChargeShakeRotation * _amp);

        lockRect.anchoredPosition = lockBasePos + new Vector2(_ox, _oy);
        lockRect.localRotation = lockBaseRot * Quaternion.Euler(0f, 0f, _rot);
    }

    // 입자 메시를 비운다(그려 둔 것이 있을 때만 갱신 요청).
    private void ClearParticleMesh()
    {
        if (false == particleShown || null == particleGraphic)
            return;

        particleGraphic.Clear();
        particleGraphic.Commit();
        particleShown = false;
    }

    // 입자 메시를 다시 만든다. 모양 판정은 스텝 시간(_tStep), 마무리 입자는 연속 시간(_tCont), 위치는 _alpha로 보간.
    private void RebuildParticles(double _tStep, double _tCont, double _alpha)
    {
        if (null == particleGraphic)
            return;

        if (TP > _tStep)
        {
            ClearParticleMesh();
            return;
        }

        particleGraphic.Clear();
        DrawParticles(_tStep, _alpha);

        if (TF <= _tCont)
            DrawFinish(_tCont - TF);

        particleGraphic.Commit();
        particleShown = true;
    }

    // 스텝과 무관하게 매 표시 프레임 갱신하는 것: 충전 떨림·펑 직후 흔들림·입자 메시.
    private void UpdateSmooth()
    {
        double _alpha = Math.Min(1.0, Math.Max(0.0, stepAccumulator / StepSeconds));
        double _tStep = TauOf(stepCount / 30.0, rate);
        double _tCont = TauOf((stepCount + _alpha) / 30.0, rate);

        UpdateChargeShake(_tCont);
        UpdateShake();
        RebuildParticles(_tStep, _tCont, _alpha);
    }

    private void Redraw()
    {
        double _t = TauOf(stepCount / 30.0, rate);

        Array.Clear(pixels, 0, pixels.Length);
        Array.Clear(fxm, 0, fxm.Length);

        UpdatePlacement();

        if (TP > _t)
        {
            DrawCharge(_t);
        }
        else
        {
            if (false == lockHidden)
            {
                lockHidden = true;

                if (null != lockRect)
                {
                    lockRect.anchoredPosition = lockBasePos;
                    lockRect.localRotation = lockBaseRot;
                }

                lockFx.gameObject.SetActive(false);
            }

            Color32 _rim = rimColors[regionIndex];

            // 몸통 드러남은 일반 배경색으로 가라앉는 구간(TF+0.95)까지만 그린다. 그 뒤는 Background 스프라이트가 같은 색으로 보인다.
            if (TA0 <= _t && TF + 0.95 > _t)
                DrawBody(_t);

            if (TP <= _t && TP + 0.1 > _t)
                DrawFlash(_t);

            if (TP <= _t && TP + 0.067 > _t)
                DrawOutline(ringColors[regionIndex]);

            if (TF <= _t && TF + 0.067 > _t)
                DrawOutline(whiteColor);
            else if (TF + 0.067 <= _t && TF + 0.134 > _t)
                DrawOutline(_rim);

            Array.Copy(pixels, basePixels, pixels.Length);

            if (TP + 0.5 > _t)
                DrawPop(_t);

            DrawPopFlashes(_t);

            Declump();
        }

        texture.SetPixelData(pixels, 0);
        texture.Apply(false);
    }

    private void EndPlay(bool _deactivate)
    {
        if (false == playing)
            return;

        playing = false;
        enabled = false;

        if (null != lockRect)
        {
            lockRect.anchoredPosition = lockBasePos;
            lockRect.localRotation = lockBaseRot;
        }

        if (null != lockFx)
            lockFx.ClearUnlockCharge();

        ClearParticleMesh();

        // 멈춘 그림이 남지 않도록 투명으로 한 번 올린다(OnDisable 경로로 끝나도 다시 켤 때 깨끗하다).
        if (null != pixels)
        {
            Array.Clear(pixels, 0, pixels.Length);

            if (null != texture)
            {
                texture.SetPixelData(pixels, 0);
                texture.Apply(false);
            }
        }

        if (true == shakeApplied && null != shakeTarget)
            shakeTarget.localPosition = shakeBasePos;

        shakeApplied = false;
        buttonRect = null;
        lockFx = null;
        lockRect = null;

        if (true == _deactivate)
            gameObject.SetActive(false);
    }

    //유니티 라이프사이클 이벤트 함수

    private void Awake()
    {
        enabled = false;
    }

    private void Update()
    {
        if (false == playing)
            return;

        stepAccumulator += Time.deltaTime;

        if (StepSeconds <= stepAccumulator)
        {
            int _steps = 0;

            while (StepSeconds <= stepAccumulator)
            {
                stepAccumulator -= StepSeconds;
                _steps++;
            }

            // 밀린 스텝은 시뮬레이션만 진행하고 마지막 한 번만 그린다(endFrame을 넘는 스텝은 진행하지 않는다).
            for (int i = 1; i < _steps && stepCount + 1 < endFrame; i++)
            {
                stepCount++;
                SimStep();
            }

            StepOnce();

            if (false == playing)
                return;
        }

        // 스텝 사이 매 프레임: 떨림·입자를 연속 시간으로 갱신한다.
        UpdateSmooth();
    }

    private void OnDisable()
    {
        if (true == playing)
            EndPlay(false);
    }

    private void OnDestroy()
    {
        if (null != texture)
            Destroy(texture);
    }
}
