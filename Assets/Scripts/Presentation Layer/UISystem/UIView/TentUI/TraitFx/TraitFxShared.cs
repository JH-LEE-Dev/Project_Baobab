using UnityEngine;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// 특성 찍기 이펙트(노드 임팩트 · 희귀 노드 장식 · 게이지 도착)가 같이 쓰는 계산. 시안(TraitApplyFx/template.html)의 공용 함수를 옮겼다.
    /// - 시간: 30fps 틱, easeOutCubic/Quart
    /// - 난수: 시안의 mulberry32를 그대로 옮긴 할당 없는 구조체(같은 시드면 같은 결과)
    /// - 팔레트: 시안의 sRGB 색을 선형으로 바꾼 값
    /// - 정점 색: UI 발광 규약(UI_LootRevealGlow와 같음). 정점 rgb는 감마, 정점 알파는 발광 세기 / 2.5
    /// 모든 함수는 힙 할당이 없다.
    /// </summary>
    public static class TraitFxShared
    {
        public const float GlowMax = 2.5f;           // M_UILootGlowAdd / M_UILootParticles의 _GlowMax와 같아야 한다
        public const float TickLength = 1.0f / 30.0f;

        // 입자 모양. 0~4는 PixelPainter 상수와 같고 5만 새로 둔다(가로세로 5px 십자)
        public const int KindDot = PixelPainter.ShapeDot;
        public const int KindPlus = PixelPainter.ShapePlus;
        public const int KindCross = PixelPainter.ShapeCross;      // 시안의 x
        public const int KindCircle = PixelPainter.ShapeCircle;    // 시안의 ●(2x2)
        public const int KindDiamond = PixelPainter.ShapeDiamond;  // 시안의 ◆
        public const int KindPlus5 = 5;

        public static readonly int[] SeqDiamond = { KindDiamond, KindPlus, KindCross, KindDot };
        public static readonly int[] SeqPlain = { KindPlus, KindCross, KindDot };

        // 색 공간은 처음 쓸 때 읽는다(MonoBehaviour 생성자 안에서 정적 초기화가 돌면 activeColorSpace를 읽을 수 없다)
        private static int linearSpaceState = -1;

        // 선형 -> 감마 바이트 표(0~1을 GammaLutSize 등분). Mathf.LinearToGammaSpace는 호출마다 네이티브를 건너 정점 색 수만 개를 만들 때 느려서 표로 읽는다(표 오차 0.5 바이트 이하). 처음 쓸 때 한 번 만든다.
        private const int GammaLutSize = 16384;
        private static byte[] gammaLut;

        // 팔레트(선형). 시안의 lin(r,g,b)
        public static readonly Color White = new Color(1.0f, 1.0f, 1.0f, 1.0f);
        public static readonly Color Black = new Color(0.0f, 0.0f, 0.0f, 1.0f);
        public static readonly Color Gauge = Lin(180, 235, 161);
        public static readonly Color GaugeHi = Lin(226, 255, 214);
        public static readonly Color RegionDefault = Lin(182, 228, 126);
        public static readonly Color RegionBlue = Lin(122, 184, 255);
        public static readonly Color RegionOrange = Lin(255, 127, 36);
        public static readonly Color Violet = Lin(136, 145, 255);

        // 희귀 노드 프레임 기준색(사용자 결정 2026-12-14: 상태와 무관하게 청록 고정). UI 색(감마 바이트)과 시안용 선형 색
        public static readonly Color32 RareFrameUi = new Color32(88, 215, 242, 255);
        public static readonly Color RareFrame = Lin(88, 215, 242);

        // 시간

        /// <summary>시안의 tick(t): 30fps 격자로 내린 시간</summary>
        public static float Tick(float _t)
        {
            return Mathf.Floor(_t * 30.0f + 1e-6f) / 30.0f;
        }

        public static long TickIndex(double _t)
        {
            return (long)System.Math.Floor(_t * 30.0 + 1e-6);
        }

        public static float EaseOutCubic(float _x)
        {
            float inv = 1.0f - Mathf.Clamp01(_x);
            return 1.0f - inv * inv * inv;
        }

        public static float EaseOutQuart(float _x)
        {
            float inv = 1.0f - Mathf.Clamp01(_x);
            return 1.0f - inv * inv * inv * inv;
        }

        public static float Smoothstep01(float _x)
        {
            float t = Mathf.Clamp01(_x);
            return t * t * (3.0f - 2.0f * t);
        }

        /// <summary>자바스크립트 Math.round와 같은 반올림(.5는 위로)</summary>
        public static int Round(float _v)
        {
            return Mathf.FloorToInt(_v + 0.5f);
        }

        // 색

        public static Color Lin(int _r, int _g, int _b)
        {
            return new Color(Mathf.GammaToLinearSpace(_r / 255.0f), Mathf.GammaToLinearSpace(_g / 255.0f), Mathf.GammaToLinearSpace(_b / 255.0f), 1.0f);
        }

        public static Color Mix(in Color _a, in Color _b, float _t)
        {
            return new Color(
                Mathf.LerpUnclamped(_a.r, _b.r, _t),
                Mathf.LerpUnclamped(_a.g, _b.g, _t),
                Mathf.LerpUnclamped(_a.b, _b.b, _t),
                1.0f);
        }

        /// <summary>노드 프레임색(UI 색, 감마)을 시안이 쓰는 선형 색으로 바꾼다</summary>
        public static Color FromFrame(in Color _frameGamma)
        {
            return new Color(Mathf.GammaToLinearSpace(_frameGamma.r), Mathf.GammaToLinearSpace(_frameGamma.g), Mathf.GammaToLinearSpace(_frameGamma.b), 1.0f);
        }


        private static byte ToGammaByte(float _linear)
        {
            float v = Mathf.Clamp01(_linear);
            if (0 > linearSpaceState) linearSpaceState = ColorSpace.Linear == QualitySettings.activeColorSpace ? 1 : 0;
            if (0 == linearSpaceState) return (byte)Mathf.RoundToInt(v * 255.0f);

            if (null == gammaLut)
            {
                byte[] table = new byte[GammaLutSize + 1];
                for (int i = 0; i <= GammaLutSize; i++)
                    table[i] = (byte)Mathf.RoundToInt(Mathf.LinearToGammaSpace(i / (float)GammaLutSize) * 255.0f);
                gammaLut = table;
            }

            return gammaLut[(int)(v * GammaLutSize + 0.5f)];
        }

        private static byte ToByte(float _v)
        {
            return (byte)Mathf.RoundToInt(Mathf.Clamp01(_v) * 255.0f);
        }

        /// <summary>UIPixelGlow(픽셀 입자): rgb = 색 x 세기, 알파 = saturate(3 x 세기 / 2.5). 정점 rgb = 색, 정점 알파 = 세기 / 2.5.</summary>
        public static Color32 PixColor(in Color _linear, float _intensity)
        {
            return new Color32(ToGammaByte(_linear.r), ToGammaByte(_linear.g), ToGammaByte(_linear.b), ToByte(_intensity / GlowMax));
        }

        /// <summary>가산 빛(M_UILootGlowAdd): rgb = 색 x 세기 x 텍스처 알파</summary>
        public static Color32 AddColor(in Color _linear, float _intensity)
        {
            return PixColor(_linear, _intensity);
        }

        /// <summary>덮기 빛(M_UILootGlowFlash, TintScale 2): 화면에는 (색 x 세기)가 _alpha로 덮인다. 정점 rgb = 색 x 세기 / 2.</summary>
        public static Color32 OverColor(in Color _linear, float _intensity, float _alpha)
        {
            return new Color32(ToGammaByte(_linear.r * _intensity * 0.5f), ToGammaByte(_linear.g * _intensity * 0.5f), ToGammaByte(_linear.b * _intensity * 0.5f), ToByte(_alpha));
        }

        // 입자 모양

        public static int SeqPick(int[] _seq, float _f)
        {
            int index = Mathf.FloorToInt(Mathf.Clamp01(_f) * _seq.Length);
            return _seq[Mathf.Min(_seq.Length - 1, index)];
        }

        /// <summary>
        /// 입자 하나를 그린다. (_x, _yUp)는 중심 칸의 왼쪽 아래 모서리이고 y는 위쪽이 +다(그래픽 로컬 좌표).
        /// 시안의 shape(kind, x, y)는 y가 아래쪽이 +인 칸 (x, y)이므로 호출 측이 _yUp = -y - 1로 바꿔 넘긴다.
        /// </summary>
        public static void DrawShape(UI_LootGlowParticles _graphic, int _kind, int _x, int _yUp, Color32 _color)
        {
            if (KindPlus5 == _kind)
            {
                _graphic.Rect(_x - 2, _yUp, _x + 3, _yUp + 1, _color);
                _graphic.Rect(_x, _yUp + 1, _x + 1, _yUp + 3, _color);
                _graphic.Rect(_x, _yUp - 2, _x + 1, _yUp, _color);
                return;
            }

            _graphic.Shape(_kind, _x, _yUp, _color);
        }
    }

    /// <summary>시안 mulberry32의 포팅. 같은 시드면 같은 수열이다. 구조체라 할당이 없다.</summary>
    public struct TraitRng
    {
        private uint state;

        public TraitRng(uint _seed)
        {
            state = _seed;
        }

        /// <summary>0 이상 1 미만</summary>
        public float Next()
        {
            unchecked
            {
                state += 0x6D2B79F5u;
                uint t = state;
                t = (t ^ (t >> 15)) * (t | 1u);
                t = (t + (t ^ (t >> 7)) * (t | 61u)) ^ t;
                uint r = t ^ (t >> 14);
                return Mathf.Min((float)(r / 4294967296.0), 0.99999994f);
            }
        }
    }
}
