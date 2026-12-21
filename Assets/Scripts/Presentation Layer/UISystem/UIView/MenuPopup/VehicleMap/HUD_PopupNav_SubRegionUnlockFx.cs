using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 소지역(나무) 해금 연출(충전 → 펑 → 조각 흡수 → 맞은 자리부터 디졸브 → 두 나무 동시 통통 튐·지역 입자 → 30% 가라앉음)을
/// 버튼마다 하나씩 붙는 오버레이 그래픽(HUD_PopupNav_RegionUnlockParticles) 한 장에 소수 좌표 칸으로 그린다.
/// 시안(Docs/Roguelike/_Work/NavLockMockup/subunlock/index.html v3)의 build/drawNew(모드 A, 빨아들임·통통 튐·지역 입자 켬)를 옮긴 것이다.
/// 오버레이 로컬 좌표는 아트 1px = 1단위, 원점은 재생 시작 때의 자물쇠 왼쪽 위, y는 아래가 +다.
/// 나무 이미지는 펑에서 원래 색으로 켜고, 오버레이가 나무 칸을 검정으로 덮었다가 맞은 자리부터 걷어낸다.
/// 시간은 따라잡기 상한 없이 scaled 경과를 그대로 쓰고, 읽은 스프라이트 픽셀은 정적으로 캐시한다(Read/Write 필요, 아틀라스 금지).
/// </summary>
[RequireComponent(typeof(HUD_PopupNav_RegionUnlockParticles))]
public class HUD_PopupNav_SubRegionUnlockFx : MonoBehaviour
{
    // 입자 모양
    private const byte ShapeDot = 0;
    private const byte ShapePlus = 1;
    private const byte ShapeCross = 2;
    private const byte ShapeDiamond = 3;
    private const byte ShapeCircle = 4;

    // 펑 모양 순서에서 쓰는 색 번호
    private const byte ColWhite = 0;
    private const byte ColLight = 1;
    private const byte ColMid = 2;

    private const int RegionCount = 4;
    private const int MaxTrees = 2;
    private const int TreeWidth = 32;
    private const int TreeHeight = 64;
    private const int TreePixelCapacity = 2048;
    private const int LockPixelCapacity = 1024;
    private const int FragCapacity = 30;
    private const int SampleCount = 360;
    private const int PullCapacity = 10;
    private const int PopCapacity = 10;
    private const int ChargeCapacity = 10;
    private const int CrownCapacity = 10;

    private const double TP = 0.70;
    private const double F = 1.0 / 30.0;
    private const double SampleHz = 120.0;
    private const double CellOverlap = 0.02;

    // 지역 순서: 0 풀빛너른숲, 1 몽글포자숲, 2 별뿌리숲, 3 용암숲
    private static readonly Color32[] lightColors = { Hex(0xa1e283), Hex(0xdabbfe), Hex(0x6abfee), Hex(0xfe9a1a) };
    private static readonly Color32[] midColors = { Hex(0x37c000), Hex(0x927ed0), Hex(0x2368bc), Hex(0xfe5200) };
    private static readonly Color32 whiteColor = Hex(0xffffff);
    private static readonly Color32 lavaShadeColor = new Color32(157, 51, 0, 255);
    private static readonly int[] fragTotals = { 26, 22, 30, 30 };
    private static readonly int[] popTotals = { 6, 7, 8, 10 };
    private static readonly int[] chargeTotals = { 5, 8, 10, 10 };
    private static readonly int[] crownTotals = { 9, 7, 9, 10 };

    // 비(非)용암 지역 조각 물리(시안 build의 P 표). 용암(3)은 포물선이라 쓰지 않는다.
    private static readonly double[] speedMin = { 35.0, 20.0, 60.0 };
    private static readonly double[] speedMax = { 70.0, 45.0, 110.0 };
    private static readonly double[] dragValue = { 3.0, 2.5, 5.0 };
    private static readonly double[] homeMin = { 0.22, 0.30, 0.12 };
    private static readonly double[] homeMax = { 0.42, 0.50, 0.24 };
    private static readonly double[] homeV0 = { 60.0, 40.0, 90.0 };
    private static readonly double[] homeAcc = { 220.0, 180.0, 400.0 };
    private static readonly double[] homeCap = { 180.0, 140.0, 280.0 };
    private static readonly double[] upValue = { 0.0, -20.0, -6.0 };

    // 가운데 펑 4단(지역별 모양·색)
    private static readonly byte[][] popShapes =
    {
        new byte[] { ShapeDiamond, ShapeDiamond, ShapePlus, ShapeDot },
        new byte[] { ShapeCircle, ShapeCircle, ShapePlus, ShapeDot },
        new byte[] { ShapeDiamond, ShapeCross, ShapePlus, ShapeDot },
        new byte[] { ShapeDiamond, ShapeCircle, ShapePlus, ShapeDot }
    };
    private static readonly byte[][] popColors =
    {
        new byte[] { ColWhite, ColLight, ColMid, ColLight },
        new byte[] { ColWhite, ColLight, ColLight, ColLight },
        new byte[] { ColWhite, ColLight, ColWhite, ColLight },
        new byte[] { ColLight, ColMid, ColLight, ColMid }
    };

    // 용암 조각이 줄어드는 사다리(●, ◆, +, .)
    private static readonly byte[] ladder = { ShapeCircle, ShapeDiamond, ShapePlus, ShapeDot };

    // 모양별 칸 오프셋(시안 SHAPES)
    private static readonly sbyte[][] shapeOffsets = BuildShapeOffsets();

    // 정적 캐시
    private static readonly Dictionary<Sprite, byte[]> alphaCache = new Dictionary<Sprite, byte[]>(32);
    private static readonly byte[] lockX = new byte[LockPixelCapacity];
    private static readonly byte[] lockY = new byte[LockPixelCapacity];
    private static readonly Color32[] lockColor = new Color32[LockPixelCapacity];
    private static readonly bool[] lockWhite = new bool[LockPixelCapacity];
    private static readonly bool[] lockGray = new bool[LockPixelCapacity];
    private static int lockCount = 0;
    private static Sprite lockSprite = null;

    private struct Frag
    {
        public int n;
        public byte shape;
        public Color32 col;
        public double tHome;
        public double hitT;
        public double tx;
        public double ty;
        public double ph;
    }

    private struct Pull
    {
        public double sx;
        public double sy;
        public double t;
        public double d;
    }

    private struct Pop
    {
        public double x;
        public double y;
        public double t;
        public Color32 col;
    }

    private struct Charge
    {
        public double t0;
        public double ph;
        public double life;
        public double a0;
        public double r0;
        public double x;
        public double y;
        public double vy;
        public Color32 col;
    }

    private struct Crown
    {
        public double x;
        public double y;
        public double delay;
        public double life;
        public double ph;
        public double vx;
        public double vy;
        public Color32 col;
    }

    //외부 의존성
    [Tooltip("칸을 그리는 그래픽(같은 오브젝트, 비워두면 GetComponent)")]
    [SerializeField] private HUD_PopupNav_RegionUnlockParticles particleGraphic;

    //내부 의존성
    private RectTransform selfRect;
    private Image lockImage;
    private readonly HUD_PopupNav_TreeProp[] treeProps = new HUD_PopupNav_TreeProp[MaxTrees];
    private readonly RectTransform[] treeVisuals = new RectTransform[MaxTrees];
    private readonly Vector2[] treeVisualsPos = new Vector2[MaxTrees];
    private readonly Vector3[] corners = new Vector3[4];

    private byte[][] treePxX;
    private byte[][] treePxY;
    private byte[][] treePxA;
    private double[][] treeR;
    private readonly int[] treePxCount = new int[MaxTrees];
    private readonly int[] treeMinY = new int[MaxTrees];
    private readonly int[] treeX0 = new int[MaxTrees];
    private readonly int[] treeY0 = new int[MaxTrees];
    private readonly double[] treeD = new double[MaxTrees];

    private double[][] hitTime;
    private double[][] hitX;
    private double[][] hitY;
    private readonly int[] hitCount = new int[MaxTrees];

    private Frag[] frags;
    private float[] fragPos;
    private double[] splashVx;
    private double[] splashVy;
    private Pull[] pulls;
    private Pop[] pops;
    private Charge[] charges;
    private Crown[][] crowns;
    private int[] poolIndex;
    private int[] topIndex;

    //상태 변수
    private bool playing = false;
    private int regionIndex = 0;
    private int treeCount = 0;
    private int fragCount = 0;
    private int popCount = 0;
    private int chargeCount = 0;
    private int crownCount = 0;
    private uint rndState = 0;
    private double shakeSeed = 0.0;
    private double elapsed = 0.0;
    private double groupDone = 0.0;
    private double endTotal = 0.0;
    private double crownEnd = 0.0;
    private bool popDone = false;
    private bool idleDone = false;
    private bool bounceApplied = false;
    private double bounceSx = 1.0;
    private double bounceSy = 1.0;
    private double bounceTx = 0.0;

    //퍼블릭 초기화 및 제어 메서드

    /// <summary>
    /// 해금 연출을 처음부터 재생한다. 나무 픽셀을 읽을 수 없거나 참조가 없으면 false(호출 쪽이 예비 경로로 간다).
    /// 호출 쪽은 이 시각 이후 GetEndTime() 뒤에 다음 단계를 잇는다.
    /// </summary>
    public bool Play(MapType _mapType, ForestType _forestType, RectTransform _lockRect, Image _lockImage, List<HUD_PopupNav_TreeProp> _props, Sprite[] _tops, Sprite[] _bottoms, Sprite[] _shieldTops, Sprite[] _shieldBottoms, Sprite[] _highlightTops, Sprite[] _highlightBottoms)
    {
        EndPlay(true, false);

        // 처음 켜질 때 Awake가 enabled=false로 OnDisable→EndPlay를 부르므로 상태를 채우기 전에 먼저 켠다.
        gameObject.SetActive(true);

        EnsureBuffers();

        int _ri = RegionIndexOf(_mapType);

        if (0 > _ri || null == _lockRect || null == _lockImage || null == _props || null == _tops || null == _bottoms || null == _shieldTops || null == _shieldBottoms || null == _highlightTops || null == _highlightBottoms)
        {
            Debug.LogWarning("[HUD_PopupNav_SubRegionUnlockFx] 해금 연출을 시작할 수 없습니다(지역 또는 참조 없음).");
            gameObject.SetActive(false);
            return false;
        }

        if (false == EnsureLockPixels(_lockImage.sprite))
        {
            gameObject.SetActive(false);
            return false;
        }

        regionIndex = _ri;
        treeCount = 0;

        for (int i = 0; i < _props.Count && i < MaxTrees && i < _tops.Length && i < _bottoms.Length && i < _shieldTops.Length && i < _shieldBottoms.Length && i < _highlightTops.Length && i < _highlightBottoms.Length; i++)
        {
            HUD_PopupNav_TreeProp _prop = _props[i];

            if (null == _prop || false == _prop.gameObject.activeSelf)
                continue;

            if (false == BuildTreePixels(treeCount, _tops[i], _bottoms[i], _shieldTops[i], _shieldBottoms[i], _highlightTops[i], _highlightBottoms[i]))
            {
                gameObject.SetActive(false);
                return false;
            }

            treeProps[treeCount] = _prop;
            treeCount++;
        }

        if (0 == treeCount)
        {
            Debug.LogWarning("[HUD_PopupNav_SubRegionUnlockFx] 활성 나무가 없어 해금 연출을 시작할 수 없습니다.");
            gameObject.SetActive(false);
            return false;
        }

        lockImage = _lockImage;

        // 오버레이 원점을 자물쇠 왼쪽 위(자물쇠의 로컬 위치·크기 기준이라 회전·스케일 영향 없음)에 놓는다.
        Transform _lockParent = _lockRect.parent;
        Vector2 _lockSize = _lockRect.rect.size;
        Vector3 _lockLocal = _lockRect.localPosition + new Vector3(-_lockSize.x * _lockRect.pivot.x, _lockSize.y * (1f - _lockRect.pivot.y), 0f);
        Vector3 _lockWorld = null != _lockParent ? _lockParent.TransformPoint(_lockLocal) : _lockLocal;

        selfRect.localRotation = Quaternion.identity;
        selfRect.localScale = Vector3.one;
        selfRect.position = _lockWorld;

        for (int i = 0; i < treeCount; i++)
        {
            RectTransform _treeRect = treeProps[i].transform as RectTransform;
            _treeRect.GetWorldCorners(corners);
            Vector3 _tl = selfRect.InverseTransformPoint(corners[1]);

            treeX0[i] = Mathf.RoundToInt(_tl.x);
            treeY0[i] = Mathf.RoundToInt(-_tl.y);

            Transform _vis = treeProps[i].transform.Find("Visuals");
            treeVisuals[i] = null != _vis ? _vis as RectTransform : null;
            treeVisualsPos[i] = null != treeVisuals[i] ? treeVisuals[i].anchoredPosition : Vector2.zero;
        }

        shakeSeed = 1.0 + (int)_forestType * 977.0;
        rndState = (uint)(1 + (int)_forestType * 977);

        Build();

        elapsed = 0.0;
        popDone = false;
        idleDone = false;
        bounceApplied = false;
        bounceSx = 1.0;
        bounceSy = 1.0;
        bounceTx = 0.0;
        playing = true;

        // 자물쇠 그림은 오버레이가 대신 그린다.
        lockImage.enabled = false;

        enabled = true;

        Draw(0.0);

        return true;
    }

    /// <summary>즉시 멈추고 오버레이를 끈 뒤 자물쇠·나무 변형을 되돌린다.</summary>
    public void Stop()
    {
        EndPlay(true, true);
    }

    /// <summary>재생 시작 기준으로 30% 가라앉음이 끝나는 시각(초). 다음 단계(NEW)를 잇는 기준이다.</summary>
    public float GetEndTime()
    {
        return (float)(groupDone + 0.85);
    }

    /// <summary>이 버튼의 묶음 완성 시각(초, 재생 시작 기준). 소지역 여러 개를 동시에 해금할 때 공통 시각을 고르는 재료다.</summary>
    public float GetGroupDone()
    {
        return (float)groupDone;
    }

    /// <summary>
    /// 묶음 완성 시각을 max(자기 값, _t)로 늦춘다. 통통 튐·머리 입자·Idle 색 복귀·오버레이 끝이 모두 이 시각 기준이라 함께 늦춰진다.
    /// 디졸브(나무별 R·D)는 그대로이므로 먼저 끝난 나무는 완성된 모습으로 기다린다. 재생 시작 직후(Play 직후) 호출한다.
    /// </summary>
    public void SyncGroupDone(float _t)
    {
        if (_t > groupDone)
            groupDone = _t;

        endTotal = Math.Max(groupDone + 0.85, groupDone + crownEnd);
    }

    //일반 비즈니스 로직 및 내부 메서드

    private static Color32 Hex(int _rgb)
    {
        return new Color32((byte)((_rgb >> 16) & 0xFF), (byte)((_rgb >> 8) & 0xFF), (byte)(_rgb & 0xFF), 255);
    }

    private static sbyte[][] BuildShapeOffsets()
    {
        sbyte[][] _list = new sbyte[5][];

        _list[ShapeDot] = new sbyte[] { 0, 0 };
        _list[ShapePlus] = new sbyte[] { 0, 0, 1, 0, -1, 0, 0, 1, 0, -1 };
        _list[ShapeCross] = new sbyte[] { 0, 0, 1, 1, -1, -1, 1, -1, -1, 1 };

        sbyte[] _diamond = new sbyte[13 * 2];
        int _n = 0;

        for (int y = -2; y <= 2; y++)
        {
            for (int x = -2; x <= 2; x++)
            {
                if (2 >= Math.Abs(x) + Math.Abs(y))
                {
                    _diamond[_n] = (sbyte)x;
                    _diamond[_n + 1] = (sbyte)y;
                    _n += 2;
                }
            }
        }

        _list[ShapeDiamond] = _diamond;

        sbyte[] _circle = new sbyte[12 * 2];
        _n = 0;

        for (int y = -1; y <= 2; y++)
        {
            for (int x = -1; x <= 2; x++)
            {
                if (false == ((-1 == x || 2 == x) && (-1 == y || 2 == y)))
                {
                    _circle[_n] = (sbyte)x;
                    _circle[_n + 1] = (sbyte)y;
                    _n += 2;
                }
            }
        }

        _list[ShapeCircle] = _circle;

        return _list;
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

    // 시안 hash: sin×43758은 float로는 무너지므로 반드시 double
    private static double Hash(double _n)
    {
        double _s = Math.Sin(_n * 127.1 + 311.7) * 43758.5453;
        return _s - Math.Floor(_s);
    }

    private static double Sst(double _a, double _b, double _x)
    {
        double _t = Math.Min(1.0, Math.Max(0.0, (_x - _a) / (_b - _a)));
        return _t * _t * (3.0 - 2.0 * _t);
    }

    private static double Hypot(double _x, double _y)
    {
        return Math.Sqrt(_x * _x + _y * _y);
    }

    // 시안 rng(mulberry32)
    private double Rnd()
    {
        rndState += 0x6D2B79F5u;
        uint _t = (rndState ^ (rndState >> 15)) * (1u | rndState);
        _t = (_t + ((_t ^ (_t >> 7)) * (61u | _t))) ^ _t;
        return (_t ^ (_t >> 14)) / 4294967296.0;
    }

    private double ShakeVal(int _seg, double _fr, double _ch)
    {
        double _a = Hash(_seg * 1.31 + _ch * 17.7 + shakeSeed) * 2.0 - 1.0;
        double _b = Hash((_seg + 1) * 1.31 + _ch * 17.7 + shakeSeed) * 2.0 - 1.0;
        double _e = _fr * _fr * (3.0 - 2.0 * _fr);
        return _a + (_b - _a) * _e;
    }

    private void EnsureBuffers()
    {
        if (null == selfRect)
            selfRect = transform as RectTransform;

        if (null == particleGraphic)
            particleGraphic = GetComponent<HUD_PopupNav_RegionUnlockParticles>();

        if (null != frags)
            return;

        treePxX = new byte[MaxTrees][];
        treePxY = new byte[MaxTrees][];
        treePxA = new byte[MaxTrees][];
        treeR = new double[MaxTrees][];
        hitTime = new double[MaxTrees][];
        hitX = new double[MaxTrees][];
        hitY = new double[MaxTrees][];
        crowns = new Crown[MaxTrees][];

        for (int i = 0; i < MaxTrees; i++)
        {
            treePxX[i] = new byte[TreePixelCapacity];
            treePxY[i] = new byte[TreePixelCapacity];
            treePxA[i] = new byte[TreePixelCapacity];
            treeR[i] = new double[TreePixelCapacity];
            hitTime[i] = new double[FragCapacity];
            hitX[i] = new double[FragCapacity];
            hitY[i] = new double[FragCapacity];
            crowns[i] = new Crown[CrownCapacity];
        }

        frags = new Frag[FragCapacity];
        fragPos = new float[FragCapacity * SampleCount * 2];
        splashVx = new double[FragCapacity * 3];
        splashVy = new double[FragCapacity * 3];
        pulls = new Pull[PullCapacity];
        pops = new Pop[PopCapacity];
        charges = new Charge[ChargeCapacity];
        poolIndex = new int[LockPixelCapacity];
        topIndex = new int[TreePixelCapacity];
    }

    // 자물쇠 스프라이트 픽셀을 한 번만 읽어 정적으로 캐시한다(알파 > 0인 칸, 흰 칸 표시).
    private static bool EnsureLockPixels(Sprite _sprite)
    {
        if (null != lockSprite && lockSprite == _sprite && 0 < lockCount)
            return true;

        if (null == _sprite || null == _sprite.texture || false == _sprite.texture.isReadable)
        {
            Debug.LogWarning("[HUD_PopupNav_SubRegionUnlockFx] 자물쇠 스프라이트가 없거나 Read/Write가 꺼져 있습니다. 예비 연출로 진행합니다.");
            return false;
        }

        Rect _r = _sprite.textureRect;
        int _w = (int)_r.width;
        int _h = (int)_r.height;
        int _tw = _sprite.texture.width;

        if (32 != _w || 32 != _h)
        {
            Debug.LogWarning("[HUD_PopupNav_SubRegionUnlockFx] 자물쇠 스프라이트가 32x32가 아닙니다. 예비 연출로 진행합니다.");
            return false;
        }

        Color32[] _px = _sprite.texture.GetPixels32();
        int _n = 0;

        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                Color32 _c = _px[((int)_r.y + 31 - y) * _tw + (int)_r.x + x];

                if (0 < _c.a)
                {
                    lockX[_n] = (byte)x;
                    lockY[_n] = (byte)y;
                    lockColor[_n] = new Color32(_c.r, _c.g, _c.b, 255);
                    lockWhite[_n] = 255 == _c.r;
                    lockGray[_n] = 145 == _c.r;
                    _n++;
                }
            }
        }

        lockCount = _n;
        lockSprite = _sprite;

        return 0 < _n;
    }

    // 나무 스프라이트 알파(위에서부터 행, 32x64)를 한 번만 읽어 캐시한다. 읽을 수 없으면 null.
    private static byte[] GetAlpha(Sprite _sprite)
    {
        if (null == _sprite)
            return null;

        byte[] _cached;

        if (true == alphaCache.TryGetValue(_sprite, out _cached))
            return _cached;

        Texture2D _tex = _sprite.texture;

        if (null == _tex || false == _tex.isReadable)
        {
            Debug.LogWarning("[HUD_PopupNav_SubRegionUnlockFx] 나무 스프라이트 Read/Write가 꺼져 있습니다: " + _sprite.name);
            return null;
        }

        Rect _r = _sprite.textureRect;

        if (TreeWidth != (int)_r.width || TreeHeight != (int)_r.height)
        {
            Debug.LogWarning("[HUD_PopupNav_SubRegionUnlockFx] 나무 스프라이트가 32x64가 아닙니다: " + _sprite.name);
            return null;
        }

        Color32[] _px = _tex.GetPixels32();
        byte[] _a = new byte[TreeWidth * TreeHeight];

        for (int y = 0; y < TreeHeight; y++)
        {
            for (int x = 0; x < TreeWidth; x++)
            {
                _a[y * TreeWidth + x] = _px[((int)_r.y + TreeHeight - 1 - y) * _tex.width + (int)_r.x + x].a;
            }
        }

        alphaCache[_sprite] = _a;

        return _a;
    }

    // 시안 prepAssets: Bottom 위에 Top을 덮은 합성 알파로 나무 칸 목록(알파 > 0)과 minY를 만든다.
    // 합성 순서: Bottom → Top → ShieldBottom → ShieldTop → HighlightBottom → HighlightTop(없는 층은 건너뜀, 알파 over 합성)
    private bool BuildTreePixels(int _ti, Sprite _top, Sprite _bottom, Sprite _shieldTop, Sprite _shieldBottom, Sprite _highlightTop, Sprite _highlightBottom)
    {
        byte[] _at = GetAlpha(_top);
        byte[] _ab = GetAlpha(_bottom);

        if (null == _at || null == _ab)
            return false;

        byte[] _ast = null;
        byte[] _asb = null;
        byte[] _aht = null;
        byte[] _ahb = null;

        if (null != _shieldBottom && null == (_asb = GetAlpha(_shieldBottom)))
            return false;

        if (null != _shieldTop && null == (_ast = GetAlpha(_shieldTop)))
            return false;

        if (null != _highlightBottom && null == (_ahb = GetAlpha(_highlightBottom)))
            return false;

        if (null != _highlightTop && null == (_aht = GetAlpha(_highlightTop)))
            return false;

        int _n = 0;
        int _minY = TreeHeight;

        for (int y = 0; y < TreeHeight; y++)
        {
            for (int x = 0; x < TreeWidth; x++)
            {
                int _pix = y * TreeWidth + x;
                double _t = _at[_pix] / 255.0;
                double _b = _ab[_pix] / 255.0;
                double _acc = _t + _b * (1.0 - _t);

                if (null != _asb)
                    _acc = _asb[_pix] / 255.0 + _acc * (1.0 - _asb[_pix] / 255.0);

                if (null != _ast)
                    _acc = _ast[_pix] / 255.0 + _acc * (1.0 - _ast[_pix] / 255.0);

                if (null != _ahb)
                    _acc = _ahb[_pix] / 255.0 + _acc * (1.0 - _ahb[_pix] / 255.0);

                if (null != _aht)
                    _acc = _aht[_pix] / 255.0 + _acc * (1.0 - _aht[_pix] / 255.0);

                int _a = (int)Math.Floor(_acc * 255.0 + 0.5);

                if (0 < _a)
                {
                    treePxX[_ti][_n] = (byte)x;
                    treePxY[_ti][_n] = (byte)y;
                    treePxA[_ti][_n] = (byte)_a;
                    _n++;

                    if (y < _minY)
                        _minY = y;
                }
            }
        }

        treePxCount[_ti] = _n;
        treeMinY[_ti] = _minY;

        return 0 < _n;
    }

    // 시안 build(단일 묶음). rnd 호출 순서는 시안과 같다.
    private void Build()
    {
        int _k = regionIndex;
        bool _lava = 3 == _k;
        bool _star = 2 == _k;
        bool _grass = 0 == _k;
        bool _spore = 1 == _k;
        Color32 _light = lightColors[_k];
        Color32 _mid = midColors[_k];
        double _cx = 16.0;
        double _cy = 13.0;
        int _nF = fragTotals[_k];

        for (int i = 0; i < treeCount; i++)
        {
            hitCount[i] = 0;
        }

        int _poolCount = lockCount;

        for (int j = 0; j < _poolCount; j++)
        {
            poolIndex[j] = j;
        }

        fragCount = 0;

        for (int i = 0; i < _nF && 0 < _poolCount; i++)
        {
            int _pi = (int)Math.Floor(Rnd() * _poolCount);
            int _src = poolIndex[_pi];

            Array.Copy(poolIndex, _pi + 1, poolIndex, _pi, _poolCount - _pi - 1);
            _poolCount--;

            double _px = lockX[_src] + 0.5;
            double _py = lockY[_src] + 0.5;
            double _dx = _px - _cx + (Rnd() - 0.5) * 3.0;
            double _dy = _py - _cy + (Rnd() - 0.5) * 3.0;
            double _dl = Hypot(_dx, _dy);

            if (0.0 == _dl)
                _dl = 1.0;

            _dx /= _dl;
            _dy /= _dl;

            int _ti = i % treeCount;
            int _tpi = (int)Math.Floor(Rnd() * treePxCount[_ti]);
            double _tx = treeX0[_ti] + treePxX[_ti][_tpi] + 0.5;
            double _ty = treeY0[_ti] + treePxY[_ti][_tpi] + 0.5;
            double _ph = Rnd() * 6.28;
            Color32 _col = Rnd() < 0.45 ? whiteColor : (Rnd() < 0.75 ? _light : _mid);

            int _base = fragCount * SampleCount * 2;
            double _hitT = -1.0;
            int _s = 0;
            double _tHome = TP;

            if (true == _lava)
            {
                double _t0 = TP + Rnd() * 0.06;
                double _tf = 0.45 + Rnd() * 0.3;
                double _g = 260.0;
                double _vx = (_tx - _px) / _tf;
                double _vy = (_ty - _py - 0.5 * _g * _tf * _tf) / _tf;

                _tHome = _t0;

                for (; _s < SampleCount; _s++)
                {
                    double _t = TP + _s / SampleHz;
                    double _a = Math.Max(0.0, _t - _t0);

                    fragPos[_base + _s * 2] = (float)(_px + _vx * _a);
                    fragPos[_base + _s * 2 + 1] = (float)(_py + _vy * _a + 0.5 * _g * _a * _a);

                    if (_a >= _tf)
                    {
                        _hitT = _t;
                        break;
                    }
                }
            }
            else
            {
                double _sp = speedMin[_k] + Rnd() * (speedMax[_k] - speedMin[_k]);
                double _vx = _dx * _sp;
                double _vy = _dy * _sp + upValue[_k];

                _tHome = TP + homeMin[_k] + Rnd() * (homeMax[_k] - homeMin[_k]);

                for (; _s < SampleCount; _s++)
                {
                    double _t = TP + _s / SampleHz;
                    double _dt = 1.0 / SampleHz;
                    double _age = _t - TP;

                    if (_t < _tHome)
                    {
                        double _f = Math.Exp(-dragValue[_k] * _dt);

                        _vx *= _f;
                        _vy *= _f;

                        if (true == _grass)
                        {
                            _vx += Math.Cos(_age * 9.0 + _ph) * 90.0 * _dt;
                            _vy += 30.0 * _dt;
                        }

                        if (true == _spore)
                        {
                            _vy -= 30.0 * _dt;
                            _vx += Math.Cos(_age * 7.0 + _ph) * 40.0 * _dt;
                        }
                    }
                    else
                    {
                        double _vm = Math.Min(homeCap[_k], homeV0[_k] + (_t - _tHome) * homeAcc[_k]);
                        double _ex = _tx - _px;
                        double _ey = _ty - _py;
                        double _d = Hypot(_ex, _ey);

                        if (0.0 == _d)
                            _d = 1.0;

                        double _a = 1.0 - Math.Exp(-7.0 * _dt);

                        _vx += (_ex / _d * _vm - _vx) * _a;
                        _vy += (_ey / _d * _vm - _vy) * _a;

                        if (true == _grass)
                            _vx += Math.Cos(_age * 11.0 + _ph) * 60.0 * _dt;
                    }

                    _px += _vx * _dt;
                    _py += _vy * _dt;

                    fragPos[_base + _s * 2] = (float)_px;
                    fragPos[_base + _s * 2 + 1] = (float)_py;

                    if (_t >= _tHome && Hypot(_tx - _px, _ty - _py) < 2.0)
                    {
                        _hitT = _t;
                        break;
                    }
                }
            }

            if (0.0 > _hitT)
                _hitT = TP + SampleCount / SampleHz;

            hitTime[_ti][hitCount[_ti]] = _hitT;
            hitX[_ti][hitCount[_ti]] = treePxX[_ti][_tpi];
            hitY[_ti][hitCount[_ti]] = treePxY[_ti][_tpi];
            hitCount[_ti]++;

            byte _shape;

            if (true == _spore)
                _shape = 14 > i ? ShapeCircle : ShapeDiamond;
            else if (true == _lava)
                _shape = 12 > i ? ShapeCircle : (20 > i ? ShapeDiamond : ShapePlus);
            else
                _shape = 0 != i % 2 ? ShapePlus : ShapeCross;

            if (true == _lava)
            {
                for (int j = 0; j < 3; j++)
                {
                    splashVx[fragCount * 3 + j] = (Rnd() - 0.5) * 50.0;
                    splashVy[fragCount * 3 + j] = -(20.0 + Rnd() * 30.0);
                }
            }

            frags[fragCount].n = _s;
            frags[fragCount].shape = _shape;
            frags[fragCount].col = _col;
            frags[fragCount].tHome = _tHome;
            frags[fragCount].hitT = _hitT;
            frags[fragCount].tx = _tx;
            frags[fragCount].ty = _ty;
            frags[fragCount].ph = _ph;
            fragCount++;
        }

        // 나무별 디졸브 시각 R, 완성 시각 D, 머리 입자
        groupDone = 0.0;
        crownCount = crownTotals[_k];
        crownEnd = 0.0;

        for (int ti = 0; ti < treeCount; ti++)
        {
            double _last = 0.0;

            for (int h = 0; h < hitCount[ti]; h++)
            {
                if (hitTime[ti][h] > _last)
                    _last = hitTime[ti][h];
            }

            double _maxR = 0.0;
            double[] _r = treeR[ti];

            for (int pi = 0; pi < treePxCount[ti]; pi++)
            {
                double _hv = Hash(pi * 7.1 + ti * 31.0) * 0.05;
                double _m = 1e9;

                for (int h = 0; h < hitCount[ti]; h++)
                {
                    double _v = hitTime[ti][h] + Hypot(treePxX[ti][pi] - hitX[ti][h], treePxY[ti][pi] - hitY[ti][h]) / 32.0 + _hv;

                    if (_v < _m)
                        _m = _v;
                }

                if (0 == hitCount[ti])
                    _m = TP;

                _m = Math.Min(_m, _last + 0.35);
                _r[pi] = _m;

                if (_m > _maxR)
                    _maxR = _m;
            }

            treeD[ti] = _maxR + F * 2.0;

            if (treeD[ti] > groupDone)
                groupDone = treeD[ti];

            int _lim = treeMinY[ti] + (true == _star ? 14 : 8);
            int _topCount = 0;

            for (int pi = 0; pi < treePxCount[ti]; pi++)
            {
                if (treePxY[ti][pi] < _lim)
                {
                    topIndex[_topCount] = pi;
                    _topCount++;
                }
            }

            for (int i = 0; i < crownCount; i++)
            {
                int _p = topIndex[(int)Math.Floor(Rnd() * _topCount)];
                Crown _q = new Crown();

                _q.x = treeX0[ti] + treePxX[ti][_p] + 0.5;
                _q.y = treeY0[ti] + treePxY[ti][_p] + 0.5;
                _q.delay = Rnd() * (true == _star ? 0.45 : 0.12);
                _q.life = 0.5 + Rnd() * 0.4;
                _q.ph = Rnd() * 6.0;
                _q.col = Rnd() < 0.5 ? _light : (true == _star ? whiteColor : _mid);

                if (true == _grass)
                {
                    _q.vx = (Rnd() - 0.5) * 50.0;
                    _q.vy = -(10.0 + Rnd() * 18.0);
                }
                else if (true == _spore)
                {
                    _q.vx = (Rnd() - 0.5) * 10.0;
                    _q.vy = -(6.0 + Rnd() * 7.0);
                }
                else if (true == _star)
                {
                    _q.vx = 0.0;
                    _q.vy = 0.0;
                    _q.life = 0.2 + Rnd() * 0.15;
                }
                else
                {
                    _q.vx = (Rnd() - 0.5) * 14.0;
                    _q.vy = -(25.0 + Rnd() * 30.0);
                }

                crowns[ti][i] = _q;

                if (_q.delay + _q.life > crownEnd)
                    crownEnd = _q.delay + _q.life;
            }
        }

        // 작은 펑
        popCount = popTotals[_k];
        int _nP = popCount;

        for (int i = 0; i < _nP; i++)
        {
            double _a = (double)i / _nP * Math.PI * 2.0 + Rnd() * 0.8;
            double _rad = 5.0 + Rnd() * (true == _lava ? 9.0 : 6.0);

            pops[i].x = _cx + Math.Cos(_a) * _rad;
            pops[i].y = _cy + Math.Sin(_a) * _rad * 0.8;
            pops[i].t = TP + Rnd() * 0.18;
            pops[i].col = 0 != i % 2 ? _light : (true == _lava ? _mid : whiteColor);
        }

        // 나무에서 빛 빨아들임
        for (int i = 0; i < PullCapacity; i++)
        {
            int _ti = i % treeCount;
            int _p = (int)Math.Floor(Rnd() * treePxCount[_ti]);

            pulls[i].sx = treeX0[_ti] + treePxX[_ti][_p] + 0.5;
            pulls[i].sy = treeY0[_ti] + treePxY[_ti][_p] + 0.5;
            pulls[i].t = 0.15 + Rnd() * 0.33;
            pulls[i].d = 0.2 + Rnd() * 0.08;
        }

        // 충전 입자(지역별)
        chargeCount = chargeTotals[_k];

        for (int i = 0; i < chargeCount; i++)
        {
            Charge _q = new Charge();

            _q.t0 = 0.1 + Rnd() * 0.42;
            _q.ph = Rnd() * 6.28;
            _q.col = Rnd() < 0.5 ? _light : (true == _star ? whiteColor : _mid);

            if (true == _grass)
            {
                _q.life = 0.3;
                _q.a0 = Rnd() * 6.28;
                _q.r0 = 14.0 + Rnd() * 4.0;
            }
            else if (true == _spore)
            {
                _q.life = 0.35 + Rnd() * 0.15;
                _q.x = _cx + (Rnd() - 0.5) * 16.0;
                _q.y = _cy + 3.0 + Rnd() * 6.0;
                _q.vy = -(10.0 + Rnd() * 8.0);
            }
            else if (true == _star)
            {
                _q.life = 0.2 + Rnd() * 0.1;
                double _a = Rnd() * 6.28;
                double _rd = 7.0 + Rnd() * 8.0;
                _q.x = _cx + Math.Cos(_a) * _rd;
                _q.y = _cy + Math.Sin(_a) * _rd;
            }
            else
            {
                _q.life = 0.3 + Rnd() * 0.2;
                _q.x = _cx + (Rnd() - 0.5) * 14.0;
                _q.y = _cy + 9.0;
                _q.vy = -(25.0 + Rnd() * 20.0);
            }

            charges[i] = _q;
        }

        // 오버레이 끝: 30% 가라앉음 끝(GD+0.85)과 머리 입자가 모두 사라지는 시각 중 늦은 쪽
        endTotal = Math.Max(groupDone + 0.85, groupDone + crownEnd);
    }

    // ----- 그리기 도구 -----

    private void Cell(double _x, double _y, Color32 _c, double _w, double _h)
    {
        float _ov = (1.0 != _w || 1.0 != _h) ? (float)CellOverlap : 0f;

        particleGraphic.AddRect((float)_x, (float)_y, (float)_w + _ov, (float)_h + _ov, _c);
    }

    private void Shape(double _x, double _y, byte _s, Color32 _c)
    {
        sbyte[] _o = shapeOffsets[_s];

        for (int i = 0; i < _o.Length; i += 2)
        {
            particleGraphic.AddRect((float)(_x + _o[i]), (float)(_y + _o[i + 1]), 1f, 1f, _c);
        }
    }

    private Color32 PopColor(byte _code, Color32 _light, Color32 _mid)
    {
        return ColWhite == _code ? whiteColor : (ColLight == _code ? _light : _mid);
    }

    // ----- 그리기 -----

    // 통통 튐 값을 계산한다(묶음 완성 GD 이후, 두 나무 공통).
    private void UpdateBounce(double _t)
    {
        bounceSx = 1.0;
        bounceSy = 1.0;
        bounceTx = 0.0;

        if (groupDone >= _t)
            return;

        double _u = _t - groupDone;

        if (1 == regionIndex)
        {
            double _e = Math.Exp(-6.0 * _u);

            bounceSx = 1.0 + 0.16 * _e * Math.Cos(16.0 * _u);
            bounceSy = 1.0 - 0.13 * _e * Math.Cos(16.0 * _u);
        }
        else
        {
            double _k = 0.14 * Math.Exp(-8.0 * _u) * Math.Cos(20.0 * _u);

            bounceSy = 1.0 + _k;
            bounceSx = 1.0 - _k * 0.6;
        }

        if (3 == regionIndex && 0.22 > _u)
            bounceTx = 0 != (int)Math.Floor(_u / F) % 2 ? 1.0 : -1.0;

        // 이미지는 Visuals를 밑동(스프라이트 아래에서 4px 위, 중심에서 -28) 기준으로 늘리고 줄인다.
        if (1.5 > _u)
        {
            for (int i = 0; i < treeCount; i++)
            {
                if (null == treeVisuals[i])
                    continue;

                treeVisuals[i].localScale = new Vector3((float)bounceSx, (float)bounceSy, 1f);
                treeVisuals[i].anchoredPosition = treeVisualsPos[i] + new Vector2((float)bounceTx, 28f * (float)(bounceSy - 1.0));
            }

            bounceApplied = true;
        }
        else if (true == bounceApplied)
        {
            RestoreVisuals();
        }
    }

    private void RestoreVisuals()
    {
        for (int i = 0; i < treeCount; i++)
        {
            if (null == treeVisuals[i])
                continue;

            treeVisuals[i].localScale = Vector3.one;
            treeVisuals[i].anchoredPosition = treeVisualsPos[i];
        }

        bounceApplied = false;
    }

    // 나무 칸: 펑 이후 맞은 자리에서 멀수록 늦게 걷히는 검정 덮개, 걷힌 직후 가장자리 프레임은 지역색.
    private void DrawTrees(double _t)
    {
        if (TP > _t)
            return;

        int _k = regionIndex;
        Color32 _light = lightColors[_k];
        Color32 _mid = midColors[_k];

        for (int ti = 0; ti < treeCount; ti++)
        {
            double _cx = treeX0[ti] + 16.0 + bounceTx;
            double _base = treeY0[ti] + 60.0;
            double[] _r = treeR[ti];

            for (int pi = 0; pi < treePxCount[ti]; pi++)
            {
                byte _a = treePxA[ti][pi];
                Color32 _c;

                if (_t < _r[pi])
                {
                    _c = new Color32(0, 0, 0, _a);
                }
                else
                {
                    int _f = (int)Math.Floor((_t - _r[pi]) / F);

                    if (2 == _k)
                    {
                        if (1 > _f) _c = whiteColor;
                        else if (2 > _f) _c = _light;
                        else continue;
                    }
                    else if (3 == _k)
                    {
                        if (1 > _f) _c = _light;
                        else if (2 > _f) _c = _mid;
                        else continue;
                    }
                    else if (1 == _k)
                    {
                        if (3 > _f) _c = _light;
                        else continue;
                    }
                    else
                    {
                        if (2 > _f) _c = _light;
                        else continue;
                    }

                    _c.a = _a;
                }

                double _x = _cx + (treeX0[ti] + treePxX[ti][pi] - (treeX0[ti] + 16.0)) * bounceSx;
                double _y = _base + (treeY0[ti] + treePxY[ti][pi] - _base) * bounceSy;

                Cell(_x, _y, _c, bounceSx, bounceSy);
            }
        }
    }

    // 자물쇠 충전(떨림·차오름·빛 빨아들임·지역 충전 입자). t < TP에서만 부른다.
    private void DrawCharge(double _t)
    {
        int _k = regionIndex;
        Color32 _light = lightColors[_k];
        Color32 _mid = midColors[_k];
        double _amp = 0.12 > _t ? 0.0 : Sst(0.08, TP - 0.1, _t);
        double _u = _t * 30.0;
        int _seg = (int)Math.Floor(_u);
        double _fr = _u - _seg;
        double _ox = 0.0;
        double _oy = 0.0;
        double _rot = 0.0;
        double _lsx = 1.0;
        double _lsy = 1.0;

        if (0 == _k)
        {
            double _ph = 2.0 * Math.PI * (3.0 * _t + 3.0 * _t * _t);

            _rot = Math.Sin(_ph) * 18.0 * _amp * Math.PI / 180.0;
            _ox = Math.Sin(_ph) * 3.0 * _amp;
            _oy = ShakeVal(_seg, _fr, 2.0) * 1.5 * _amp;
        }
        else if (1 == _k)
        {
            double _ph = 2.0 * Math.PI * (3.0 * _t + 5.0 * _t * _t);
            double _s = Math.Sin(_ph) * 0.14 * _amp;

            _lsx = 1.0 + _s;
            _lsy = 1.0 - _s;
            _ox = ShakeVal(_seg, _fr, 1.0) * 1.5 * _amp;
            _oy = -Math.Max(0.0, _s) * 6.0;
        }
        else
        {
            double _m = 3 == _k ? 9.0 : 7.0;
            double _mr = 3 == _k ? 18.0 : 14.0;

            _ox = ShakeVal(_seg, _fr, 1.0) * _m * _amp;
            _oy = ShakeVal(_seg, _fr, 2.0) * _m * _amp;
            _rot = ShakeVal(_seg, _fr, 3.0) * _mr * _amp * Math.PI / 180.0;
        }

        bool _sil = TP - F * 2.0 <= _t;
        int _fillRow = 27 - (int)Math.Floor(Sst(0.25, 0.62, _t) * 24.0);
        bool _flick = 2 == _k && 0.3 < _t && 0 == (int)Math.Floor(_t / F) % 3;

        // 자물쇠(회전·확대 후 칸 하나를 sx x sy로 그림)
        double _lcx = 16.0;
        double _lcy = 13.0;
        double _co = Math.Cos(_rot);
        double _si = Math.Sin(_rot);

        for (int i = 0; i < lockCount; i++)
        {
            double _rx = (lockX[i] + 0.5 - 16.0) * _lsx;
            double _ry = (lockY[i] + 0.5 - 13.0) * _lsy;
            double _x = _lcx + _ox + _rx * _co - _ry * _si;
            double _y = _lcy + _oy + _rx * _si + _ry * _co;
            Color32 _c;

            if (true == _sil)
                _c = whiteColor;
            else if ((false == lockWhite[i] && false == lockGray[i]) || lockY[i] < _fillRow || true == _flick)
                _c = lockColor[i];
            else if (true == lockGray[i])
                _c = 3 == _k ? lavaShadeColor : _mid;
            else if (3 == _k && lockY[i] >= _fillRow + 2)
                _c = _mid;
            else
                _c = _light;

            particleGraphic.AddRotRect((float)_x, (float)_y, (float)(_lsx + CellOverlap), (float)(_lsy + CellOverlap), (float)_co, (float)_si, _c);
        }

        // 나무에서 빛 빨아들임
        for (int i = 0; i < PullCapacity; i++)
        {
            double _kk = (_t - pulls[i].t) / pulls[i].d;

            if (0.0 > _kk || 1.0 <= _kk)
                continue;

            double _e = _kk * _kk;

            Shape(pulls[i].sx + (_lcx - pulls[i].sx) * _e, pulls[i].sy + (_lcy - pulls[i].sy) * _e, 0.25 > _kk ? ShapePlus : ShapeDot, _light);
        }

        // 지역 충전 입자
        for (int i = 0; i < chargeCount; i++)
        {
            double _a = _t - charges[i].t0;

            if (0.0 > _a || _a > charges[i].life)
                continue;

            double _kk = _a / charges[i].life;
            int _f = (int)Math.Floor(_a / F);
            double _x;
            double _y;
            byte _s;

            if (0 == _k)
            {
                double _ang = charges[i].a0 + _a * 9.0;
                double _rd = charges[i].r0 * (1.0 - _kk);

                _x = _lcx + Math.Cos(_ang) * _rd;
                _y = _lcy + Math.Sin(_ang) * _rd * 0.7;
                _s = 0.8 < _kk ? ShapeDot : (0 != (_f / 3) % 2 ? ShapePlus : ShapeCross);
            }
            else if (1 == _k)
            {
                _x = charges[i].x + Math.Sin(_a * 8.0 + charges[i].ph) * 1.5;
                _y = charges[i].y + charges[i].vy * _a;
                _s = 0.45 > _kk ? ShapeCircle : (0.75 > _kk ? ShapePlus : ShapeDot);
            }
            else if (2 == _k)
            {
                _x = charges[i].x;
                _y = charges[i].y;
                _s = 0.7 < _kk ? ShapeDot : (0 != _f % 2 ? ShapeCross : ShapePlus);
            }
            else
            {
                _x = charges[i].x + Math.Sin(_a * 14.0 + charges[i].ph);
                _y = charges[i].y + charges[i].vy * _a;
                _s = 0.4 > _kk ? ShapePlus : ShapeDot;
            }

            Shape(_x - 0.5, _y - 0.5, _s, charges[i].col);
        }
    }

    // 가운데 펑 4단과 작은 펑
    private void DrawPop(double _t)
    {
        int _k = regionIndex;
        Color32 _light = lightColors[_k];
        Color32 _mid = midColors[_k];
        int _pf = (int)Math.Floor((_t - TP) / F);

        if (0 <= _pf && 8 > _pf)
            Shape(16.0, 13.0, popShapes[_k][_pf >> 1], PopColor(popColors[_k][_pf >> 1], _light, _mid));

        for (int i = 0; i < popCount; i++)
        {
            int _f = (int)Math.Floor((_t - pops[i].t) / F);

            if (0 > _f || 6 <= _f)
                continue;

            byte _s;

            if (1 == _k || 3 == _k)
                _s = 2 > _f ? ShapeCircle : (4 > _f ? ShapePlus : ShapeDot);
            else
                _s = 2 > _f ? ShapePlus : (4 > _f ? ShapeCross : ShapeDot);

            Shape(pops[i].x, pops[i].y, _s, pops[i].col);
        }
    }

    // 조각: 날아가는 모양·꼬리, 닿은 자리 표시, 용암 방울
    private void DrawFrags(double _t)
    {
        if (TP > _t)
            return;

        int _k = regionIndex;
        Color32 _light = lightColors[_k];
        Color32 _mid = midColors[_k];

        for (int i = 0; i < fragCount; i++)
        {
            if (1 > frags[i].n)
                continue;

            if (_t >= frags[i].hitT)
            {
                double _a = _t - frags[i].hitT;
                int _f = (int)Math.Floor(_a / F);

                if (4 > _f)
                {
                    byte _hs;

                    if (1 == _k)
                        _hs = 2 > _f ? ShapePlus : ShapeDot;
                    else if (2 == _k)
                        _hs = 2 > _f ? ShapeCross : ShapePlus;
                    else
                        _hs = 2 > _f ? ShapePlus : ShapeDot;

                    Shape(frags[i].tx, frags[i].ty, _hs, _light);
                }

                if (3 == _k && 0.3 > _a)
                {
                    for (int j = 0; j < 3; j++)
                    {
                        Cell(frags[i].tx + splashVx[i * 3 + j] * _a - 0.5, frags[i].ty + splashVy[i * 3 + j] * _a + 130.0 * _a * _a - 0.5, _mid, 1.0, 1.0);
                    }
                }

                continue;
            }

            int _base = i * SampleCount * 2;
            double _kf = (_t - TP) * SampleHz;
            int _k0 = Math.Min(frags[i].n - 1, (int)Math.Floor(_kf));
            int _k1 = Math.Min(frags[i].n - 1, _k0 + 1);
            double _fa = _kf - Math.Floor(_kf);
            double _x = fragPos[_base + _k0 * 2] + (fragPos[_base + _k1 * 2] - fragPos[_base + _k0 * 2]) * _fa;
            double _y = fragPos[_base + _k0 * 2 + 1] + (fragPos[_base + _k1 * 2 + 1] - fragPos[_base + _k0 * 2 + 1]) * _fa;
            double _age = _t - TP;
            double _dist = Hypot(frags[i].tx - _x, frags[i].ty - _y);
            int _ff = (int)Math.Floor(_age / F);
            byte _s;

            if (0 == _k)
                _s = _dist < 8.0 ? ShapeDot : (0 != (int)Math.Floor(_ff / 3.0 + frags[i].ph) % 2 ? ShapePlus : ShapeCross);
            else if (2 == _k)
                _s = _dist < 8.0 ? ShapeDot : (0 != _ff % 2 ? ShapePlus : ShapeCross);
            else if (1 == _k)
                _s = _dist < 8.0 ? ShapeDot : (0.45 > _age ? frags[i].shape : ShapePlus);
            else
            {
                int _li = LadderIndex(frags[i].shape) + (int)Math.Floor(_age / 0.25);

                _s = _dist < 6.0 ? ShapeDot : ladder[Math.Min(3, _li)];
            }

            int _kb = Math.Max(0, _k0 - 4);
            double _vx = (_x - fragPos[_base + _kb * 2]) * 30.0;
            double _vy = (_y - fragPos[_base + _kb * 2 + 1]) * 30.0;
            double _sp = Hypot(_vx, _vy);
            int _tl = 2 == _k ? 3 : (3 == _k ? 2 : 0);

            if (0 < _tl && _t > frags[i].tHome + 0.04 && _sp > 50.0)
            {
                double _ux = _vx / _sp;
                double _uy = _vy / _sp;

                for (int j = 1; j <= _tl; j++)
                {
                    Cell(_x - _ux * j - 0.5, _y - _uy * j - 0.5, frags[i].col, 1.0, 1.0);
                }
            }

            Shape(_x - 0.5, _y - 0.5, _s, frags[i].col);
        }
    }

    private static int LadderIndex(byte _shape)
    {
        for (int i = 0; i < ladder.Length; i++)
        {
            if (_shape == ladder[i])
                return i;
        }

        return 0;
    }

    // 머리 입자(묶음 완성 GD 이후)
    private void DrawCrown(double _t)
    {
        int _k = regionIndex;

        for (int ti = 0; ti < treeCount; ti++)
        {
            for (int i = 0; i < crownCount; i++)
            {
                Crown _q = crowns[ti][i];
                double _age = _t - groupDone - _q.delay;

                if (0.0 > _age || _age > _q.life)
                    continue;

                double _kk = _age / _q.life;
                int _f = (int)Math.Floor(_age / F);
                double _x = _q.x + _q.vx * _age;
                double _y = _q.y + _q.vy * _age;
                byte _s;

                if (0 == _k)
                {
                    _y += 35.0 * _age * _age;
                    _x += Math.Sin(_age * 9.0 + _q.ph) * 2.0;
                    _s = 0.75 < _kk ? ShapeDot : (0 != (_f / 3) % 2 ? ShapePlus : ShapeCross);
                }
                else if (1 == _k)
                {
                    _x += Math.Sin(_age * 5.0 + _q.ph) * 2.0;
                    _s = 0.35 > _kk ? ShapeCircle : (0.65 > _kk ? ShapePlus : ShapeDot);
                }
                else if (2 == _k)
                {
                    _s = 0.7 < _kk ? ShapeDot : (0 != _f % 2 ? ShapeCross : ShapePlus);
                }
                else
                {
                    _x += Math.Sin(_age * 14.0 + _q.ph);
                    _s = 0.4 > _kk ? ShapePlus : ShapeDot;
                }

                Shape(_x - 0.5, _y - 0.5, _s, _q.col);
            }
        }
    }

    // 시각 _t(초)의 한 장면을 처음부터 그린다(상태 없는 함수).
    private void Draw(double _t)
    {
        particleGraphic.Clear();

        UpdateBounce(_t);
        DrawTrees(_t);

        if (TP > _t)
            DrawCharge(_t);

        DrawPop(_t);
        DrawFrags(_t);
        DrawCrown(_t);

        particleGraphic.Commit();
    }

    // 펑 시점·30% 가라앉음 시점의 한 번짜리 사건
    private void RunEvents(double _t)
    {
        if (false == popDone && TP <= _t)
        {
            popDone = true;

            Sound.PlayUI(SoundID.NaviUnLock);
            Sound.PlayUI(SoundID.NaviUnLockEX);

            for (int i = 0; i < treeCount; i++)
            {
                treeProps[i].SetVisualState(TreeVisualState.Unlocked_Hover, 0f);
            }
        }

        if (false == idleDone && groupDone + 0.35 <= _t)
        {
            idleDone = true;

            for (int i = 0; i < treeCount; i++)
            {
                treeProps[i].SetVisualState(TreeVisualState.Unlocked_Idle, 0.5f);
            }
        }
    }

    // 끝낸다. _restoreLock이면 자물쇠 그림을 다시 켠다(중단), 정상 종료는 자물쇠를 꺼 둔 채로 둔다.
    private void EndPlay(bool _restoreLock, bool _deactivate)
    {
        if (false == playing)
            return;

        playing = false;
        enabled = false;

        // 멈춘 그림이 남지 않도록 칸을 비우고 한 번 갱신한다.
        if (null != particleGraphic)
        {
            particleGraphic.Clear();
            particleGraphic.Commit();
        }

        for (int i = 0; i < treeCount; i++)
        {
            if (null == treeVisuals[i])
                continue;

            treeVisuals[i].localScale = Vector3.one;
            treeVisuals[i].anchoredPosition = treeVisualsPos[i];
        }

        bounceApplied = false;

        if (true == _restoreLock && null != lockImage)
            lockImage.enabled = true;

        for (int i = 0; i < MaxTrees; i++)
        {
            treeProps[i] = null;
            treeVisuals[i] = null;
        }

        lockImage = null;
        treeCount = 0;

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

        elapsed += Time.deltaTime;

        RunEvents(elapsed);
        Draw(elapsed);

        if (elapsed >= endTotal)
            EndPlay(false, true);
    }

    private void OnDisable()
    {
        if (true == playing)
            EndPlay(true, false);
    }
}
