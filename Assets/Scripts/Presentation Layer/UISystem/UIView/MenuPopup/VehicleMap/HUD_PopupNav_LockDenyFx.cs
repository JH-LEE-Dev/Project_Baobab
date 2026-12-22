using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 잠긴 지역(대지역·소지역)을 눌렀을 때의 거절 연출. 시안 NavLockMockup/deny/tpl.html의 "C 지역 반응"(바탕 B 도리도리)을 1:1로 옮겼다.
/// - 자물쇠가 좌우로 3번(2칸 → 1칸 → 반 칸) 감쇠하며 흔들리고, 그동안 열쇠 구멍이 한 번 번쩍인다.
/// - 지역별 입자(구운 표 HUD_PopupNav_LockDenyData, 시드 3세트를 누를 때마다 돌아가며 사용)는 자물쇠 바로 앞 형제 그래픽이 그려 자물쇠 뒤에 놓인다.
/// 흔들림·입자 위치는 모두 소수 위치(스냅 없음)이며 화면 프레임마다 갱신한다. 입자는 1/240초 스텝으로 속도·감속·중력·좌우 흔들림을 이어서 적분하고,
/// 번쩍은 색 단계가 바뀔 때만, 입자 메시는 보이는 입자가 있거나 막 사라진 프레임에만 다시 만든다. 연타하면 처음부터 다시 재생한다. 힙 할당 없음.
/// 이 컴포넌트는 입자 그래픽(HUD_PopupNav_RegionUnlockParticles)과 같은 오브젝트에 두고, 재생 중에만 켠다.
/// </summary>
public class HUD_PopupNav_LockDenyFx : MonoBehaviour
{
    public enum DenyMode
    {
        Region,
        Sub,
    }

    /// <summary>입자 한 개의 적분 상태(1/240초 스텝 step번까지 반영한 위치·속도와 스텝당 감속값).</summary>
    public struct ParticleState
    {
        public float x;
        public float y;
        public float vx;
        public float vy;
        public float decay;
        public int step;
    }

    private const int ParticleCapacity = 8;
    private const float MaxCatchUpSeconds = 0.25f;
    private const float ShakeSeconds = 0.35f;
    private const float ShakeBase = 2.378f;
    private const float HoverShakeScale = 0.5f;
    private const float SimStep = 1f / 240f;

    // 모양 칸 목록(중심 기준, 아트 칸). 0 '.', 1 '+', 2 'x', 3 '●'
    private static readonly int[] shapeCellCount = { 1, 5, 5, 12 };
    private static readonly float[][] shapeCellX =
    {
        new float[] { 0f },
        new float[] { 0f, 1f, -1f, 0f, 0f },
        new float[] { 0f, 1f, -1f, 1f, -1f },
        new float[] { -1.5f, -0.5f, 0.5f, 1.5f, -1.5f, -0.5f, 0.5f, 1.5f, -1.5f, -0.5f, 0.5f, 1.5f },
    };
    private static readonly float[][] shapeCellY =
    {
        new float[] { 0f },
        new float[] { 0f, 0f, 0f, 1f, -1f },
        new float[] { 0f, 1f, -1f, -1f, 1f },
        new float[] { -1.5f, -1.5f, -1.5f, -1.5f, -0.5f, -0.5f, -0.5f, -0.5f, 0.5f, 0.5f, 0.5f, 0.5f },
    };

    // 지역별 번쩍 색: 최상단색(LIGHT)·중간색(MID)
    private static readonly Color32[] lightColors =
    {
        new Color32(0xe1, 0xf8, 0xc8, 255),
        new Color32(0xf1, 0xd1, 0xfe, 255),
        new Color32(0xce, 0xfe, 0xfe, 255),
        new Color32(0xfe, 0xfe, 0x00, 255),
    };
    private static readonly Color32[] midColors =
    {
        new Color32(0x37, 0xc0, 0x00, 255),
        new Color32(0x92, 0x7e, 0xd0, 255),
        new Color32(0x23, 0x68, 0xbc, 255),
        new Color32(0xfe, 0x52, 0x00, 255),
    };

    // 소지역 자물쇠 스프라이트의 열쇠 구멍 칸(색 (34,32,52), x14~18·y16~23)을 한 번만 읽어 캐시한다.
    private static Sprite keySprite = null;
    private static int keyCount = 0;
    private static readonly int[] keyX = new int[64];
    private static readonly int[] keyY = new int[64];

    //외부 의존성
    [Header("공통")]
    [Tooltip("대지역(자물쇠 RawImage를 흔든다) / 소지역(IMGLock을 흔든다)")]
    [SerializeField] private DenyMode mode = DenyMode.Region;
    [Tooltip("입자를 그리는 그래픽. 자물쇠 바로 앞 형제이며 피벗 (0,1), 로컬 (0,0)이 자물쇠 텍스처/스프라이트의 왼쪽 위여야 한다.")]
    [SerializeField] private HUD_PopupNav_RegionUnlockParticles particleGraphic;
    [Tooltip("흔들 자물쇠 RectTransform")]
    [SerializeField] private RectTransform shakeTarget;
    [Tooltip("입자 좌표(자물쇠 로컬)를 그래픽 좌표로 옮기는 값. 대지역은 자물쇠 텍스처 안 위치 (4, 9), 소지역은 (0, 0)")]
    [SerializeField] private Vector2 particleOffset = Vector2.zero;

    [Header("대지역 전용")]
    [Tooltip("열쇠 구멍 번쩍을 그려 줄 대지역 자물쇠")]
    [SerializeField] private HUD_PopupNav_RegionLockFx regionLockFx;

    [Header("소지역 전용")]
    [Tooltip("열쇠 구멍 칸을 덮는 번쩍 그래픽(IMGLock 자식, 피벗 (0,1), 32x32)")]
    [SerializeField] private HUD_PopupNav_RegionUnlockParticles flashGraphic;
    [Tooltip("열쇠 구멍 칸을 읽을 자물쇠 스프라이트의 Image")]
    [SerializeField] private Image lockImage;

    //내부 의존성
    private readonly ParticleState[] particleStates = new ParticleState[ParticleCapacity];

    //상태 변수
    private int regionIndex = 0;
    private int domainIndex = 0;
    private float shakeScale = 1f;
    private Vector2 shakeOrigin = Vector2.zero;
    private bool hasOrigin = false;
    private int nextSet = 0;
    private HUD_PopupNav_LockDenyData.DenySet activeSet;
    private bool isPlaying = false;
    private bool isHoverOnly = false;
    private float elapsed = 0f;
    private int playFrame = 0;
    private bool particlesVisible = false;
    private int flashStage = 0;

    public bool IsPlaying => isPlaying;
    public bool IsClickPlaying => (true == isPlaying && false == isHoverOnly);

    //퍼블릭 초기화 및 제어 메서드

    /// <summary>지역을 정하고 재생 중이던 것을 멈춰 원래 자리로 되돌린다. 대지역 4곳 외에는 대지역 풀 세트로 둔다.</summary>
    public void Setup(MapType _mapType)
    {
        Stop();

        switch (_mapType)
        {
            case MapType.FluffySporeForest:
                regionIndex = 1;
                break;
            case MapType.StarrootForest:
                regionIndex = 2;
                break;
            case MapType.MagmaForest:
                regionIndex = 3;
                break;
            default:
                regionIndex = 0;
                break;
        }

        domainIndex = (DenyMode.Sub == mode) ? 1 : 0;
        shakeScale = (DenyMode.Sub == mode) ? 1.5f : 1f;

        if (null != shakeTarget)
        {
            shakeOrigin = shakeTarget.anchoredPosition;
            hasOrigin = true;
        }

        // 그래픽 버퍼는 첫 클릭이 아니라 여기서 잡는다(거절 오브젝트는 꺼진 채 시작해 Awake가 늦다).
        if (null != particleGraphic)
            particleGraphic.Prepare();

        if (null != flashGraphic)
            flashGraphic.Prepare();

        if (DenyMode.Sub == mode)
            EnsureKeyCells();
    }

    /// <summary>거절 연출을 처음부터 재생한다(연타하면 다시 시작). 세트는 누를 때마다 돌아간다.</summary>
    public void Play()
    {
        if (false == hasOrigin)
            return;

        activeSet = HUD_PopupNav_LockDenyData.sets[regionIndex][domainIndex][nextSet];
        nextSet = (nextSet + 1) % HUD_PopupNav_LockDenyData.SetCount;
        isHoverOnly = false;
        BeginPlay();
    }

    /// <summary>잠긴 소지역에 올렸을 때의 약한 좌우 흔들림(진폭 0.5배, 번쩍·입자 없음). 클릭 거절이 재생 중이면 시작하지 않는다.</summary>
    public void PlayHover()
    {
        if (false == hasOrigin || true == IsClickPlaying)
            return;

        isHoverOnly = true;
        BeginPlay();
    }

    /// <summary>재생을 멈추고 자물쇠를 원래 자리로, 번쩍·입자를 지운다.</summary>
    public void Stop()
    {
        if (true == hasOrigin && null != shakeTarget)
            shakeTarget.anchoredPosition = shakeOrigin;

        if (null != regionLockFx)
            regionLockFx.SetDenyBoost(0f);

        ClearGraphics();
        isPlaying = false;
        isHoverOnly = false;
        gameObject.SetActive(false);
    }

    /// <summary>시안 poseB의 좌우 흔들림(칸 단위). _t는 재생 시작 후 초, _scale은 자물쇠 크기 배율(대지역 1, 소지역 1.5).</summary>
    public static float ComputeShakeDx(float _t, float _scale)
    {
        if (0f > _t || ShakeSeconds <= _t)
            return 0f;

        float _period = ShakeSeconds / 3f;
        float _env = Mathf.Pow(2f, -_t / _period) * ShakeBase * _scale;
        float _taper = 0.29f < _t ? 1f - SmoothStep(0.29f, ShakeSeconds, _t) : 1f;
        return _env * _taper * Mathf.Sin(2f * Mathf.PI * _t / _period);
    }

    /// <summary>시안 poseB의 열쇠 구멍 번쩍 세기(0~1). 0.02초부터 0.22초 동안 종 모양.</summary>
    public static float ComputeBoost(float _t)
    {
        float _u = (_t - 0.02f) / 0.22f;

        if (0f < _u && 1f > _u)
            return Mathf.Pow(Mathf.Sin(Mathf.PI * _u), 1.2f);

        return 0f;
    }

    /// <summary>입자 상태를 태어난 순간(시안 simP의 시작값)으로 되돌린다.</summary>
    public static void ResetParticle(in HUD_PopupNav_LockDenyData.DenyParticle _p, out ParticleState _state)
    {
        _state.x = _p.x;
        _state.y = _p.y;
        _state.vx = _p.vx;
        _state.vy = _p.vy;
        _state.decay = Mathf.Exp(-_p.drag * SimStep);
        _state.step = 0;
    }

    /// <summary>
    /// 시안 simP: 입자 한 개의 _t초 시점 위치(자물쇠 로컬)·모양·크기. 수명 밖이면 false.
    /// 1/240초 스텝으로 중력·감속·좌우 흔들림을 적분하되, _state에 남긴 지난 스텝 이후만 더한다(_t는 _state를 되돌린 뒤 줄어들지 않아야 한다).
    /// 스텝에 못 미친 나머지 시간은 마지막 속도로 이동한 값만 돌려주고 _state에는 남기지 않는다.
    /// </summary>
    public static bool SampleParticle(in HUD_PopupNav_LockDenyData.DenyParticle _p, ref ParticleState _state, float _t, out float _x, out float _y, out int _shape, out float _size)
    {
        float _age = _t - _p.t0;
        _x = 0f;
        _y = 0f;
        _shape = 0;
        _size = 1f;

        if (0f > _age || _age >= _p.life)
            return false;

        int _n = Mathf.FloorToInt(_age / SimStep);
        float _rem = _age - _n * SimStep;

        for (int i = _state.step; i < _n; i++)
        {
            float _a = i * SimStep;
            _state.vy += _p.g * SimStep;
            _state.vx += Mathf.Cos(_a * _p.sf + _p.ph) * _p.sa * SimStep;
            _state.vx *= _state.decay;
            _state.vy *= _state.decay;
            _state.x += _state.vx * SimStep;
            _state.y += _state.vy * SimStep;
        }

        if (_n > _state.step)
            _state.step = _n;

        float _frac = _age / _p.life;
        int _s = _p.shape0;

        if (_frac >= _p.thresholdB)
            _s = _p.shape1;

        if (_frac >= _p.thresholdC)
            _s = _p.shape2;

        if (true == _p.twinkle && 1 == _s)
            _s = (0 != (Mathf.FloorToInt(_age * 30f / 2f) % 2)) ? 2 : 1;

        _x = _state.x + _state.vx * _rem;
        _y = _state.y + _state.vy * _rem;
        _shape = _s;
        _size = (0 == _s && _age > _p.life - 2f / 30f) ? 0.6f : 1f;
        return true;
    }

    //일반 비즈니스 로직 및 내부 메서드

    private static float SmoothStep(float _a, float _b, float _x)
    {
        float _u = Mathf.Clamp01((_x - _a) / (_b - _a));
        return _u * _u * (3f - 2f * _u);
    }

    private void BeginPlay()
    {
        gameObject.SetActive(true);
        isPlaying = true;
        elapsed = 0f;
        playFrame = Time.frameCount;

        if (false == isHoverOnly)
        {
            HUD_PopupNav_LockDenyData.DenyParticle[] _list = activeSet.particles;

            for (int i = 0; i < _list.Length && i < ParticleCapacity; i++)
            {
                ResetParticle(in _list[i], out particleStates[i]);
            }
        }

        // 직전 재생의 입자·번쩍을 지우고 시작한다. 호버는 이 뒤로 그래픽을 건드리지 않는다.
        ClearGraphics();
        Evaluate(0f);
    }

    private void ClearGraphics()
    {
        if (null != particleGraphic)
        {
            particleGraphic.Clear();
            particleGraphic.Commit();
        }

        if (null != flashGraphic)
        {
            flashGraphic.Clear();
            flashGraphic.Commit();
        }

        particlesVisible = false;
        flashStage = 0;
    }

    // 소지역 자물쇠 스프라이트에서 열쇠 구멍 칸을 읽는다(스프라이트가 바뀌면 다시 읽음).
    private void EnsureKeyCells()
    {
        if (null == lockImage || null == lockImage.sprite)
            return;

        Sprite _sprite = lockImage.sprite;

        if (keySprite == _sprite && 0 < keyCount)
            return;

        Texture2D _tex = _sprite.texture;

        if (null == _tex || false == _tex.isReadable)
        {
            Debug.LogWarning("[HUD_PopupNav_LockDenyFx] 자물쇠 스프라이트가 없거나 Read/Write가 꺼져 있어 열쇠 구멍 번쩍을 건너뜁니다.");
            return;
        }

        Rect _r = _sprite.textureRect;

        if (32 != (int)_r.width || 32 != (int)_r.height)
        {
            Debug.LogWarning("[HUD_PopupNav_LockDenyFx] 자물쇠 스프라이트가 32x32가 아니어서 열쇠 구멍 번쩍을 건너뜁니다.");
            return;
        }

        Color32[] _px = _tex.GetPixels32();
        int _tw = _tex.width;
        int _n = 0;

        for (int y = 16; y <= 23; y++)
        {
            for (int x = 14; x <= 18; x++)
            {
                Color32 _c = _px[((int)_r.y + 31 - y) * _tw + (int)_r.x + x];

                if (0 < _c.a && 34 == _c.r && 32 == _c.g && 52 == _c.b && keyX.Length > _n)
                {
                    keyX[_n] = x;
                    keyY[_n] = y;
                    _n++;
                }
            }
        }

        keyCount = _n;
        keySprite = _sprite;
    }

    private void Evaluate(float _t)
    {
        float _dx = ComputeShakeDx(_t, shakeScale);

        if (true == isHoverOnly)
            _dx *= HoverShakeScale;

        if (null != shakeTarget)
            shakeTarget.anchoredPosition = new Vector2(shakeOrigin.x + _dx, shakeOrigin.y);

        float _boost = (true == isHoverOnly) ? 0f : ComputeBoost(_t);

        if (DenyMode.Region == mode)
        {
            if (null != regionLockFx)
                regionLockFx.SetDenyBoost(_boost);
        }
        else
        {
            DrawFlash(_boost);
        }

        if (null != particleGraphic && false == isHoverOnly)
            DrawParticles(_t);
    }

    private void DrawParticles(float _t)
    {
        HUD_PopupNav_LockDenyData.DenyParticle[] _list = activeSet.particles;
        bool _visible = false;

        particleGraphic.Clear();

        for (int i = 0; i < _list.Length && i < ParticleCapacity; i++)
        {
            float _x;
            float _y;
            int _shape;
            float _size;

            if (false == SampleParticle(in _list[i], ref particleStates[i], _t, out _x, out _y, out _shape, out _size))
                continue;

            _visible = true;
            int _rgb = _list[i].rgb;
            Color32 _col = new Color32((byte)((_rgb >> 16) & 0xFF), (byte)((_rgb >> 8) & 0xFF), (byte)(_rgb & 0xFF), 255);
            float _cx = _x + particleOffset.x;
            float _cy = _y + particleOffset.y;
            int _cells = shapeCellCount[_shape];

            for (int k = 0; k < _cells; k++)
            {
                particleGraphic.AddRect(_cx + shapeCellX[_shape][k] * _size - 0.5f * _size, _cy + shapeCellY[_shape][k] * _size - 0.5f * _size, _size, _size, _col);
            }
        }

        // 보이는 입자가 없고 직전에도 없었으면 메시를 다시 만들지 않는다(마지막 입자가 사라진 프레임에는 한 번 비운다).
        if (true == _visible || true == particlesVisible)
            particleGraphic.Commit();

        particlesVisible = _visible;
    }

    private void DrawFlash(float _boost)
    {
        if (null == flashGraphic)
            return;

        // 색 단계(0 없음, 1 중간색, 2 최상단색)가 바뀔 때만 다시 그린다.
        int _stage = (0.25f < _boost && 0 < keyCount) ? (0.55f < _boost ? 2 : 1) : 0;

        if (flashStage == _stage)
            return;

        flashStage = _stage;
        flashGraphic.Clear();

        if (0 < _stage)
        {
            Color32 _col = 2 == _stage ? lightColors[regionIndex] : midColors[regionIndex];

            for (int i = 0; i < keyCount; i++)
            {
                flashGraphic.AddCell(keyX[i], keyY[i], _col);
            }
        }

        flashGraphic.Commit();
    }

    //유니티 라이프사이클 이벤트 함수

    private void Update()
    {
        // 시작한 프레임은 t=0 그림을 그대로 보여 준다(클릭과 같은 프레임에 Update가 돌아도 건너뛰지 않는다).
        if (false == isPlaying || Time.frameCount == playFrame)
            return;

        elapsed += Mathf.Min(Time.deltaTime, MaxCatchUpSeconds);
        float _end = (true == isHoverOnly) ? ShakeSeconds : activeSet.duration;

        if (elapsed >= _end)
        {
            Stop();
            return;
        }

        Evaluate(elapsed);
    }

    private void OnDisable()
    {
        // 부모가 꺼질 때 자물쇠 위치·번쩍이 남지 않게 되돌린다(Stop이 SetActive를 부르므로 직접 정리한다).
        if (false == isPlaying)
            return;

        if (true == hasOrigin && null != shakeTarget)
            shakeTarget.anchoredPosition = shakeOrigin;

        if (null != regionLockFx)
            regionLockFx.SetDenyBoost(0f);

        ClearGraphics();
        isPlaying = false;
        isHoverOnly = false;
    }
}
