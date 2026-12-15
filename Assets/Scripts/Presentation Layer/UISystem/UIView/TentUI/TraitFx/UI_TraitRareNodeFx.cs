using UnityEngine;
using UnityEngine.UI;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// 희귀 노드(이름에 서식 태그가 있는 노드) 장식. 시안 5의 확정 조합: 기본 프레임 + 숨 쉬는 후광 + R1 반딧불 궤도 + R2 피어오르는 별가루 + F1 프레임 발광 숨쉬기 + F2 프레임 결정 반짝임 + F4 색 흐름.
    /// 장식 색(후광 · 반딧불 · 별가루 · 반짝임)은 노드 프레임색(상태색)을 따른다. 보라 포인트 자리는 노드색의 밝은 톤(흰색 55% 혼합)이다(사용자 결정 2026-12-15, 이전 청록 고정 대체).
    /// 프레임 이미지(F1 · F4 색 흐름) 색은 빌더가 구워 둔 그대로다.
    /// 단 프레임 재착색(F1·F4 색 흐름)은 1레벨 이상(찍은 노드)에서만 켠다(v1.3, 사용자 결정 A안). 0레벨 노드는 원래 상태색 프레임을 보이고 후광·반딧불·별가루만 희귀함을 표시한다.
    /// v1.2 구성(드로우콜 최적화): 이 컴포넌트는 데이터 제공자다.
    /// - 프레임(RareFrame, M_UITraitFrameFlow)만 노드 안(AbilityBase 바로 위)에 남는다. 셰이더 시간으로 움직이고 CPU 갱신 0.
    ///   노드마다 다른 위상은 정점 알파가 아니라 텍스처 R 채널(위상 12종 스프라이트)에 싣는다. 정점 알파는 CanvasGroup(비용 필터 흐림)이 곱해져 위상으로 쓸 수 없다.
    /// - 후광 · 궤도 · 별가루 · 결정 반짝임은 노드 안에 그래픽을 두지 않고 공유 층(UI_TraitRareLayer 뒤 층 / 앞 층)에 쿼드를 내보낸다(Emit).
    ///   켜질 때 UI_TraitRareLayers에 등록하고 꺼지면 해제한다. 30fps 틱이 바뀌거나 이 노드의 위치·흐림이 바뀌면 조정자가 Emit을 부른다.
    ///   뒤 층은 모든 노드보다 먼저 그려져 노드가 가리고, 앞 층은 모든 노드 위에 그려진다(이웃 노드 위로도 지나간다. 시안도 같다).
    /// 좌표는 모두 노드 중심 기준 오프셋이다. 시안은 y가 아래쪽 +이고 그래픽 로컬은 y가 위쪽 +이므로 칸은 (x, -y-1), 연속 좌표는 (x, -y)로 옮긴다.
    /// 노드 중심은 AbilityVisual 사각형 중심을 층 로컬 좌표로 바꿔 쓴다(레벨업 파동으로 노드가 움직이면 장식도 따라간다). 비용 필터 흐림(노드 CanvasGroup 알파)은 세기에 곱한다.
    /// 재생 중 힙 할당이 없다.
    /// </summary>
    public class UI_TraitRareNodeFx : MonoBehaviour
    {
        private const float PhaseStep = 1.37f;
        private const float OrbitRadiusX = 24.0f;
        private const float OrbitRadiusY = 8.5f;
        private const float OrbitTilt = -0.38f;
        private const float OrbitPeriod = 4.6f;
        private const int TrailCount = 7;
        private const int DustCount = 4;
        private const int StarSlotCount = 6;
        private const float PlacementEpsilon = 0.001f;

        private static readonly float orbitCos = Mathf.Cos(OrbitTilt);
        private static readonly float orbitSin = Mathf.Sin(OrbitTilt);
        private static readonly float[] dustOffsetX = { 0.0f, 1.0f, -1.0f, 0.0f, 0.0f };
        private static readonly float[] dustOffsetY = { 0.0f, 0.0f, 0.0f, 1.0f, -1.0f };

        //외부 의존성
        [SerializeField] private Image frameImage;
        [SerializeField] private RectTransform visualRoot;
        [SerializeField] private Sprite[] frameSprites;
        [SerializeField, HideInInspector] private int[] framePx;

        //내부 의존성
        private AbilityNode ownerNode;
        private CanvasGroup ownerGroup;
        private UI_TraitRareLayers registeredLayers;
        private UI_TraitRareLayer layerBack;
        private UI_TraitRareLayer layerFront;

        //상태 변수
        private bool bShown;
        private int rareIndex = -1;
        private float phase;
        private float haloPhase01;
        private float emitDim = 1.0f;
        private float lastCenterX = float.NaN;
        private float lastCenterY = float.NaN;
        private float lastAxisXx;
        private float lastAxisXy;
        private float lastAxisYx;
        private float lastAxisYy;
        private int lastDimByte = -1;
        private float frameFill = -1.0f;
        private int nodeState;                                    // 0 = 마스터(청록) · 1 = 찍기 가능 · 2 = 비용 부족. 후광 셰이더가 정점 G로 받는다
        private Color nodeColor = TraitFxShared.RareFrame;        // 노드 프레임색(선형)
        private Color accentColor = TraitFxShared.RareFrame;      // 노드 프레임색의 밝은 톤(선형). 이전 보라 자리
        private bool bColorValid;

        public bool IsShown => bShown;

        // 퍼블릭 초기화 및 제어 메서드

        /// <summary>장식을 켠다. _rareIndex는 노드 데이터 ID 해시(같은 노드는 항상 같은 값). 위상·난수 시드가 여기서 정해진다. _bLearned(1레벨 이상)이면 프레임 색 흐름(F1·F4)을 켜고, 아니면 끄고 상태색 프레임을 그대로 보인다. 후광·반딧불·별가루는 항상 켠다.</summary>
        public void Show(int _rareIndex, bool _bLearned)
        {
            if (false == bShown || rareIndex != _rareIndex)
            {
                rareIndex = _rareIndex;
                phase = _rareIndex * PhaseStep;
                int bucket = Mathf.Abs(_rareIndex) % frameSprites.Length;
                frameImage.sprite = frameSprites[bucket];
                haloPhase01 = bucket / (float)frameSprites.Length;
                lastCenterX = float.NaN;
            }

            frameImage.gameObject.SetActive(_bLearned);
            if (true == bShown) return;

            bShown = true;
            Register();
        }

        /// <summary>노드 상태색을 받는다. _state: 0 = 마스터 · 1 = 찍기 가능 · 2 = 비용 부족. _frameColor = 노드 프레임색(UI 감마 색). 바뀌면 다음 프레임에 다시 내보낸다.</summary>
        public void SetNodeState(int _state, Color _frameColor)
        {
            if (true == bColorValid && _state == nodeState) return;

            bColorValid = true;
            nodeState = _state;
            nodeColor = TraitFxShared.FromFrame(_frameColor);
            Color hi = new Color(Mathf.Lerp(_frameColor.r, 1.0f, 0.55f), Mathf.Lerp(_frameColor.g, 1.0f, 0.55f), Mathf.Lerp(_frameColor.b, 1.0f, 0.55f), 1.0f);
            accentColor = TraitFxShared.FromFrame(hi);
            lastDimByte = -1;
        }

        /// <summary>
        /// 프레임 색 흐름의 차오름(v1.4). 노드의 진행 바(AbilityBar)와 같은 식(AbilityNode.GetFrameProgressFill)으로 아래쪽부터 채운다: 최대 레벨이면 전체, 아니면 (아래 테두리 3줄 + round(26 x 레벨/최대)) / 32.
        /// 레벨이 오르는 순간 임팩트 백열과 같은 프레임에 바뀌므로 따로 애니메이션하지 않는다. 값이 바뀔 때만 쓴다.
        /// </summary>
        public void SetProgress(int _currentLevel, int _maxLevel)
        {
            if (null == frameImage) return;

            float fill = AbilityNode.GetFrameProgressFill(_currentLevel, _maxLevel);
            if (fill == frameFill) return;

            frameFill = fill;
            frameImage.fillAmount = fill;
        }

        public void Hide()
        {
            if (false == bShown) return;

            bShown = false;
            frameImage.gameObject.SetActive(false);
            Unregister();
        }

        /// <summary>이 노드의 중심 · 축(층 로컬 좌표, 회전·크기 포함)과 흐림(0~1)이 지난 Emit 이후 바뀌었는지. 조정자가 틱 사이에도 매 프레임 확인한다.</summary>
        public bool IsPlacementChanged(Transform _layerSpace)
        {
            ComputePlacement(_layerSpace, out float cx, out float cy, out float axx, out float axy, out float ayx, out float ayy, out int dimByte);
            if (float.IsNaN(lastCenterX) || dimByte != lastDimByte) return true;

            return PlacementEpsilon < Mathf.Abs(cx - lastCenterX) || PlacementEpsilon < Mathf.Abs(cy - lastCenterY)
                || PlacementEpsilon < Mathf.Abs(axx - lastAxisXx) || PlacementEpsilon < Mathf.Abs(axy - lastAxisXy)
                || PlacementEpsilon < Mathf.Abs(ayx - lastAxisYx) || PlacementEpsilon < Mathf.Abs(ayy - lastAxisYy);
        }

        /// <summary>이번 틱(_tq초)의 장식을 공유 층에 내보낸다. 조정자가 부른다.</summary>
        public void Emit(UI_TraitRareLayer _back, UI_TraitRareLayer _front, double _tq)
        {
            ComputePlacement(_back.transform, out float cx, out float cy, out float axx, out float axy, out float ayx, out float ayy, out int dimByte);
            lastCenterX = cx;
            lastCenterY = cy;
            lastAxisXx = axx;
            lastAxisXy = axy;
            lastAxisYx = ayx;
            lastAxisYy = ayy;
            lastDimByte = dimByte;
            emitDim = dimByte / 255.0f;

            layerBack = _back;
            layerFront = _front;
            _back.SetOrigin(cx, cy);
            _front.SetOrigin(cx, cy);

            // 후광만 노드의 회전·크기를 따른다(호버·클릭 모션 중 똑바른 사각형이 남지 않게). 반딧불·별가루는 점이라 중심만 따른다.
            _back.Halo(haloPhase01, nodeState, emitDim, axx, axy, ayx, ayy);
            BuildSoft(_tq);
            BuildPixels(_tq);
        }

        // 일반 비즈니스 로직 및 내부 메서드

        private void Register()
        {
            if (false == bShown || false == isActiveAndEnabled || null != registeredLayers) return;

            UI_TraitRareLayers layers = UI_TraitRareLayers.Current;
            if (null == layers) return;

            layers.Register(this);
            registeredLayers = layers;
        }

        private void Unregister()
        {
            if (null == registeredLayers) return;

            registeredLayers.Unregister(this);
            registeredLayers = null;
        }

        // 노드 중심(AbilityVisual 사각형 중심)과 AbilityVisual의 x / y 축 벡터(회전·크기 포함)를 층 로컬 좌표로, 노드 CanvasGroup 알파를 0~255 바이트로
        private void ComputePlacement(Transform _layerSpace, out float _cx, out float _cy, out float _axisXx, out float _axisXy, out float _axisYx, out float _axisYy, out int _dimByte)
        {
            Vector3 world = visualRoot.TransformPoint(visualRoot.rect.center);
            Vector3 local = _layerSpace.InverseTransformPoint(world);
            _cx = local.x;
            _cy = local.y;

            Vector3 axisX = _layerSpace.InverseTransformVector(visualRoot.TransformVector(Vector3.right));
            Vector3 axisY = _layerSpace.InverseTransformVector(visualRoot.TransformVector(Vector3.up));
            _axisXx = axisX.x;
            _axisXy = axisX.y;
            _axisYx = axisY.x;
            _axisYy = axisY.y;

            // 노드 CanvasGroup(비용 필터)은 처음 흐려질 때 만들어지므로 없으면 매번 찾는다. 위쪽 그룹(AbiliyBG 페이드)은 층도 같이 받으니 곱하지 않는다.
            if (null == ownerNode) ownerNode = GetComponentInParent<AbilityNode>(true);
            if (null == ownerGroup && null != ownerNode) ownerNode.TryGetComponent(out ownerGroup);

            float dim = null != ownerGroup ? ownerGroup.alpha : 1.0f;
            _dimByte = Mathf.RoundToInt(Mathf.Clamp01(dim) * 255.0f);
        }

        // 궤도 위치(노드 중심 기준, y 아래쪽 +). 시안 orbitPos
        private static void OrbitPos(double _theta, out float _x, out float _y, out bool _bFront)
        {
            float th = (float)(_theta % (System.Math.PI * 2.0));
            float ex = Mathf.Cos(th) * OrbitRadiusX;
            float ey = Mathf.Sin(th) * OrbitRadiusY;
            _x = ex * orbitCos - ey * orbitSin;
            _y = ex * orbitSin + ey * orbitCos;
            _bFront = 0.0f < Mathf.Sin(th);
        }

        // 노드 뒤로 지나가는 픽셀: 뒤 층에 그린다(노드 그림이 위에 있어 사각형 안은 자연히 가려진다)
        private void PixBehind(float _x, float _y, in Color _c, float _s)
        {
            int xr = TraitFxShared.Round(_x);
            int yr = TraitFxShared.Round(_y);
            layerBack.Pixel(xr, -yr - 1, xr + 1, -yr, TraitFxShared.PixColor(_c, _s * emitDim));
        }

        private void PixFront(float _x, float _y, in Color _c, float _s)
        {
            int xr = TraitFxShared.Round(_x);
            int yr = TraitFxShared.Round(_y);
            layerFront.Pixel(xr, -yr - 1, xr + 1, -yr, TraitFxShared.PixColor(_c, _s * emitDim));
        }

        private void ShapeFront(int _kind, float _x, float _y, in Color _c, float _s)
        {
            layerFront.Shape(_kind, TraitFxShared.Round(_x), -TraitFxShared.Round(_y) - 1, TraitFxShared.PixColor(_c, _s * emitDim));
        }

        // F2 결정 반짝임(시안 943~957행). 이번 틱에 반짝이면 true
        private bool EvalCrystal(double _tq, out int _x, out int _y, out float _la)
        {
            _x = 0;
            _y = 0;
            _la = 0.0f;

            int pairCount = framePx.Length / 2;
            if (0 >= pairCount) return false;

            TraitRng r0 = new TraitRng(unchecked((uint)(rareIndex * 4241 + 3)));
            float p = 0.45f + r0.Next() * 0.15f;
            double off = r0.Next() * p;
            double cyc = System.Math.Floor((_tq + off) / p);
            double age = (_tq + off) - cyc * p;
            TraitRng r = new TraitRng(unchecked((uint)((long)cyc * 15485863L + rareIndex * 97L)));
            float st = r.Next() * 0.2f;
            float la = (float)age - st;
            if (0.0f > la || 0.2f <= la) return false;

            int k = Mathf.FloorToInt(r.Next() * pairCount);
            _x = framePx[k * 2] - 16;
            _y = framePx[k * 2 + 1] - 16;
            _la = la;
            return true;
        }

        // R2 가끔 반짝(시안 862~878행). 이번 틱에 반짝이면 true. 위치는 연속 좌표(시안의 x + 0.5 = 반짝 중심)
        private bool EvalSparkle(double _tq, out float _x, out float _y, out float _la, out bool _bAccent)
        {
            _x = 0.0f;
            _y = 0.0f;
            _la = 0.0f;
            _bAccent = false;

            TraitRng r1 = new TraitRng(unchecked((uint)(rareIndex * 977 + 5)));
            float p = 1.15f + r1.Next() * 0.4f;
            double off = r1.Next() * p;
            double cyc = System.Math.Floor((_tq + off) / p);
            double age = (_tq + off) - cyc * p;
            TraitRng r = new TraitRng(unchecked((uint)((long)cyc * 104729L + rareIndex * 59L)));
            float st = r.Next() * 0.5f;
            float la = (float)age - st;
            if (0.0f > la || 0.27f <= la) return false;

            float an = r.Next() * Mathf.PI * 2.0f;
            float rad = 20.0f + r.Next() * 6.0f;
            _bAccent = r.Next() >= 0.75f;
            _x = -0.5f + Mathf.Cos(an) * rad;
            _y = -0.5f + Mathf.Sin(an) * rad * 0.85f;
            _la = la;
            return true;
        }

        // 부드러운 빛(30fps 틱): 궤도 잔상, 결정 반짝임·별가루 반짝의 번짐
        private void BuildSoft(double _tq)
        {
            double w = System.Math.PI * 2.0 / OrbitPeriod;
            for (int k = 0; k < 2; k++)
            {
                Color col = 0 == k ? nodeColor : accentColor;
                double th = w * _tq + k * System.Math.PI + phase;
                for (int m = TrailCount - 1; m >= 0; m--)
                {
                    OrbitPos(th - m * 0.07, out float x, out float y, out bool bFront);
                    float f = 1.0f - m / (float)TrailCount;
                    float radius = 1.6f + 2.0f * f;
                    if (true == bFront) layerFront.Soft(x, -y, radius, TraitFxShared.AddColor(col, 0.5f * f * f * emitDim));
                    else layerBack.Soft(x, -y, radius, TraitFxShared.AddColor(col, 0.32f * f * f * emitDim));
                }
            }

            if (true == EvalCrystal(_tq, out int cx, out int cy, out float cla) && 0.067f > cla)
                layerFront.Soft(cx + 0.5f, -(cy + 0.5f), 3.5f, TraitFxShared.AddColor(nodeColor, 0.45f * emitDim));

            if (true == EvalSparkle(_tq, out float sx, out float sy, out float sla, out bool bAccent) && 0.1f > sla)
                layerFront.Soft(sx + 0.5f, -(sy + 0.5f), 4.0f, TraitFxShared.AddColor(true == bAccent ? accentColor : nodeColor, 0.35f * emitDim));
        }

        // 픽셀(30fps 틱이 바뀔 때만)
        private void BuildPixels(double _tq)
        {
            Color white = TraitFxShared.White;
            double w = System.Math.PI * 2.0 / OrbitPeriod;

            // F2 결정 반짝임
            if (true == EvalCrystal(_tq, out int fx, out int fy, out float fla))
            {
                Color hiC = TraitFxShared.Mix(nodeColor, white, 0.7f);
                if (0.067f > fla)
                {
                    ShapeFront(TraitFxShared.KindPlus, fx, fy, hiC, 1.7f);
                    PixFront(fx, fy, white, 2.2f);
                }
                else if (0.134f > fla)
                {
                    ShapeFront(TraitFxShared.KindPlus, fx, fy, hiC, 1.3f);
                    PixFront(fx, fy, white, 1.7f);
                }
                else
                {
                    PixFront(fx, fy, white, 1.5f);
                }
            }

            // R1 반딧불 궤도: 픽셀 심 + 흘리는 가루
            for (int k = 0; k < 2; k++)
            {
                Color col = 0 == k ? nodeColor : accentColor;
                OrbitPos(w * _tq + k * System.Math.PI + phase, out float qx, out float qy, out bool bFront);
                Color core = TraitFxShared.Mix(col, white, 0.45f);
                if (true == bFront)
                {
                    ShapeFront(TraitFxShared.KindPlus, qx, qy, col, 1.05f);
                    PixFront(qx, qy, core, 1.55f);
                }
                else
                {
                    for (int d = 0; d < dustOffsetX.Length; d++)
                    {
                        bool bCenter = 0 == d;
                        PixBehind(qx + dustOffsetX[d], qy + dustOffsetY[d], bCenter ? core : col, bCenter ? 1.2f : 0.75f);
                    }
                }

                // 0.16초마다 한 점, 0.6초 동안 제자리에서 꺼짐
                for (int j = 0; j < DustCount; j++)
                {
                    double te = System.Math.Floor(_tq / 0.16 - j) * 0.16;
                    double age = _tq - te;
                    if (0.0 > age || 0.6 < age) continue;

                    OrbitPos(w * te + k * System.Math.PI + phase, out float px, out float py, out _);
                    TraitRng rr = new TraitRng(unchecked((uint)((long)System.Math.Floor(te * 100.0) * 31L + rareIndex * 7L + k)));
                    int jx = TraitFxShared.Round((rr.Next() - 0.5f) * 3.0f);
                    int jy = TraitFxShared.Round((rr.Next() - 0.5f) * 3.0f) + TraitFxShared.Round((float)age * 4.0f);
                    PixBehind(px + jx, py + jy, TraitFxShared.Mix(col, white, 0.2f), 1.25f * (1.0f - (float)age / 0.6f));
                }
            }

            // R2 피어오르는 별가루
            for (int j = 0; j < StarSlotCount; j++)
            {
                TraitRng r0 = new TraitRng(unchecked((uint)(rareIndex * 101 + j * 13)));
                float p = 1.7f + r0.Next() * 0.6f;
                double off = r0.Next() * p;
                const float life = 1.45f;
                double cyc = System.Math.Floor((_tq + off) / p);
                double age = (_tq + off) - cyc * p;
                if (life < age) continue;

                TraitRng r = new TraitRng(unchecked((uint)((long)cyc * 7919L + rareIndex * 131L + j * 17L)));
                float side = r.Next();
                float sx;
                float sy;
                if (0.5f > side)
                {
                    sx = -16.0f - 4.0f + r.Next() * 40.0f;
                    sy = 16.0f + 1.0f + r.Next() * 4.0f;
                }
                else
                {
                    sx = 0.75f > side ? -16.0f - 3.0f - r.Next() * 5.0f : 16.0f + 2.0f + r.Next() * 5.0f;
                    sy = -16.0f + 6.0f + r.Next() * 28.0f;
                }

                float f = (float)age / life;
                float x = sx + Mathf.Sin((float)age * 3.2f + j) * 1.3f;
                float y = sy - (12.0f + r.Next() * 10.0f) * TraitFxShared.EaseOutCubic(f);
                bool bPlus = 0.25f <= f && 0.5f > f;
                Color col = r.Next() < 0.75f ? TraitFxShared.Mix(nodeColor, white, 0.25f) : TraitFxShared.Mix(accentColor, white, 0.25f);
                float s = (true == bPlus ? 1.45f : 1.25f) * (0.8f < f ? (1.0f - f) / 0.2f : 1.0f);
                if (true == bPlus)
                {
                    for (int d = 0; d < dustOffsetX.Length; d++)
                        PixBehind(x + dustOffsetX[d], y + dustOffsetY[d], col, 0 == d ? s : s * 0.8f);
                }
                else
                {
                    PixBehind(x, y, col, s);
                }
            }

            // 가끔 무작위 위치에서 한 번 반짝
            if (true == EvalSparkle(_tq, out float spx, out float spy, out float sla, out bool bAccent))
            {
                Color col = true == bAccent ? accentColor : nodeColor;
                if (0.1f > sla)
                {
                    for (int k2 = -2; k2 <= 2; k2++)
                    {
                        bool bNear = 1 > Mathf.Abs(k2);
                        PixBehind(spx + k2, spy, TraitFxShared.Mix(col, white, bNear ? 0.6f : 0.2f), bNear ? 1.8f : 1.3f);
                        if (0 != k2) PixBehind(spx, spy + k2, TraitFxShared.Mix(col, white, 0.2f), 1.3f);
                    }
                }
                else if (0.2f > sla)
                {
                    Color mixed = TraitFxShared.Mix(col, white, 0.3f);
                    for (int d = 0; d < dustOffsetX.Length; d++)
                        PixBehind(spx + dustOffsetX[d], spy + dustOffsetY[d], mixed, 1.3f);
                }
                else
                {
                    PixBehind(spx, spy, col, 1.1f);
                }
            }
        }

        // 유니티 라이프사이클 이벤트 함수

        private void OnEnable()
        {
            Register();
        }

        private void OnDisable()
        {
            // 노드가 꺼졌다 켜져도 상태는 AbilityNode가 다시 정한다(RefreshImportantNodeEffect)
            Unregister();
        }
    }
}
