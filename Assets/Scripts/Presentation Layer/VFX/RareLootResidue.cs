using UnityEngine;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// 흡입으로 획득되어 꺼진 희귀 전리품(VFX_RareLootAppear)이 남긴 금빛 꼬리·흩날리는 조각·도착 반짝임을 끝까지 그리는 숨김 드라이버.
    /// 획득 순간 LootManager가 아이템을 풀로 돌려 vfxRoot가 꺼지므로, 그대로 두면 0.3초짜리 꼬리가 뚝 끊기고 도착 반짝임을 그릴 곳도 없다.
    /// 이펙트가 꺼질 때(OnDisable, 흡입 중이었을 때만) 남은 것을 여기로 넘긴다(Adopt). 구조는 OverheatEmberResidue를 따른다.
    ///
    /// 드라이버는 이펙트가 처음 켜질 때(Prepare) 숨김 GameObject + DontDestroyOnLoad로 하나만 만든다. 넘겨받는 쪽(Adopt)은 OnDisable에서 불리므로
    /// 오브젝트를 만들지 않는다(씬을 닫는 중에 만들면 "Some objects were not cleaned up" 경고가 뜬다). 드라이버가 없으면 넘겨받지 않고 버린다.
    /// 슬롯의 렌더러 오브젝트는 넘겨받을 때가 아니라 드라이버 LateUpdate에서 처음 쓸 때 만든다.
    ///
    /// 슬롯 하나가 그리는 것: 빛 꼬리 리본 메쉬(가산) + 꼬리 심선 픽셀 메쉬(가산) + 조각·도착 `+` 픽셀 메쉬(BrandWrapGlow) + 도착 반짝임 부드러운 빛 스프라이트.
    /// 메쉬는 월드 원점·회전 없음이라 월드 픽셀을 그대로 그린다. 정렬은 넘겨준 이펙트의 값을 따른다.
    /// 흩날리는 조각의 식과 입자 그리기는 이펙트와 이 드라이버가 같은 정적 함수(StepShed / DrawShed / DrawParticle)를 쓴다.
    /// </summary>
    public static class RareLootResidue
    {
        /// <summary>흩날리는 조각 배열 칸 수(이펙트와 슬롯이 같은 크기를 쓴다)</summary>
        public const int ShedCapacity = 48;

        /// <summary>
        /// 조각이 사라지는 구간의 페이드가 이 값 아래로 내려가면 그리지 않는다. 입자 재질(BrandWrapGlow)은 정점 알파가 투명도가 아니라
        /// 발광 배율이라(출력 알파 1) 서서히 투명해질 수 없으므로, 알파 페이드는 이렇게 근사한다.
        /// </summary>
        public const float ShedFadeCutoff = 0.34f;

        private const int SlotCapacity = 4;
        private const int QuadBudget = 512;
        private const int SlotMeshQuadReserve = 128;
        private const float RibbonDuration = 0.3f;
        private const float RibbonMaterialIntensity = 1.0f;
        private const float MaxFrameStep = 0.05f;
        private const float PixelUnit = 1.0f / 32.0f;

        // 도착 반짝임(시안 drawArrive)
        private const float ArriveLifetime = 0.4f;
        private const float ArriveBodyRaise = 9.0f;
        private const float ArrivePlusLife = 0.34f;
        private const float ArriveSpreadTime = 0.25f;
        private const float ArriveGlowDiameter = 8.485f * 5.0f;
        private static readonly float[] ArriveAngle = { 60.0f, 125.0f, 20.0f, 160.0f };
        private static readonly float[] ArriveDistance = { 13.0f, 12.0f, 9.0f, 10.0f };

        /// <summary>흩날리는 조각 하나. 위치 = (x, y) + (vx, vy) x age, 월드 px(y 위쪽).</summary>
        public struct ShedPiece
        {
            public float x;
            public float y;
            public float vx;
            public float vy;
            public float age;
            public float life;
            public float weight;    // 밝기 배율(낙하 꼬리 조각은 0.8)
            public int shape;       // PixelPainter.Shape* 상수
        }

        // 슬롯 하나: 넘겨받은 꼬리·조각·도착 반짝임과 그것을 그리는 렌더러
        private sealed class Slot
        {
            public readonly OverheatEmberTrail trail = new OverheatEmberTrail();
            public readonly ShedPiece[] pieces = new ShedPiece[ShedCapacity];
            public readonly Color32[] tones = new Color32[3];
            public readonly Color32[] coreTones = new Color32[6];

            public bool bActive;
            public float lifeTime;
            public float intensity;
            public float width;

            public bool bArrive;
            public float arriveAge;
            public float arriveX;
            public float arriveY;
            public float additiveGlow;
            public Color arriveColor;
            public Sprite arriveSprite;
            public Material arriveMaterial;

            public Material cometMaterial;
            public Material lineMaterial;
            public Material glowMaterial;
            public int sortingLayerID;
            public int cometOrder;
            public int lineOrder;
            public int glowOrder;

            public MeshRenderer ribbonRenderer;
            public Mesh ribbonMesh;
            public MeshRenderer lineRenderer;
            public Mesh lineMesh;
            public ulong lineHash;
            public int lineVertexCount = -1;
            public MeshRenderer glowRenderer;
            public Mesh glowMesh;
            public ulong glowHash;
            public int glowVertexCount = -1;
            public SpriteRenderer arriveRenderer;
        }

        private static readonly Slot[] slots = CreateSlots();
        private static ResidueDriver driver;

        // 도메인 리로드를 끈 Enter Play Mode 설정에서도 이전 세션의 드라이버 참조가 남지 않도록 플레이 시작마다 비운다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            for (int i = 0; i < slots.Length; i++) ResetSlotRenderers(slots[i]);
            driver = null;
        }

        private static Slot[] CreateSlots()
        {
            Slot[] created = new Slot[SlotCapacity];
            for (int i = 0; i < created.Length; i++) created[i] = new Slot();
            return created;
        }

        private static void ResetSlotRenderers(Slot _slot)
        {
            _slot.bActive = false;
            _slot.ribbonRenderer = null;
            _slot.ribbonMesh = null;
            _slot.lineRenderer = null;
            _slot.lineMesh = null;
            _slot.glowRenderer = null;
            _slot.glowMesh = null;
            _slot.arriveRenderer = null;
            _slot.trail.Clear();
        }

        /// <summary>드라이버를 미리 만든다. 이펙트가 켜질 때(평상시 플레이 중) 부른다. 이미 있거나 플레이 중이 아니면 아무것도 하지 않는다.</summary>
        public static void Prepare()
        {
            if (null != driver || false == Application.isPlaying) return;

            GameObject go = new GameObject("RareLootResidue");
            // DontSave 계열은 플레이 종료 뒤에도 남아 다음 세션의 새 드라이버와 함께 두 번 그릴 수 있으므로 숨김만 하고 씬 생존은 DontDestroyOnLoad에 맡긴다.
            go.hideFlags = HideFlags.HideInHierarchy;
            UnityEngine.Object.DontDestroyOnLoad(go);
            driver = go.AddComponent<ResidueDriver>();
        }

        /// <summary>
        /// 꺼지는 이펙트의 꼬리 기록·조각·도착 반짝임을 넘겨받는다. 드라이버가 없으면(씬 정리 중 먼저 파괴된 경우 등) 넘겨받지 않는다.
        /// 꼬리는 기록 없이 늙히며 0.3초 안에 사라지고, 조각은 나이만 늘어난다. 도착 반짝임은 _bArrive일 때 (_rootX, _rootY + 9px) 몸통 자리에서 켜진다.
        /// 머티리얼·정렬·정점 색 표는 넘겨준 이펙트의 것을 쓴다(_tones: 입자 톤 3색, _coreTones: 꼬리 심선 6색).
        /// </summary>
        public static void Adopt(OverheatEmberTrail _trail, ShedPiece[] _pieces, float _rootX, float _rootY, bool _bArrive,
            float _intensity, float _width, float _additiveGlow, Color _arriveColor, Sprite _arriveSprite, Material _arriveMaterial,
            Color32[] _tones, Color32[] _coreTones, int _sortingLayerID, int _cometOrder, int _lineOrder, int _glowOrder,
            Material _cometMaterial, Material _lineMaterial, Material _glowMaterial)
        {
            if (null == _trail || null == _pieces) return;
            if (null == driver || false == Application.isPlaying) return;
            if (null == _cometMaterial || null == _lineMaterial || null == _glowMaterial) return;

            Slot slot = null;
            for (int i = 0; i < slots.Length; i++)
            {
                if (false == slots[i].bActive)
                {
                    slot = slots[i];
                    break;
                }
            }

            // 다 찼으면 가장 오래된 슬롯을 덮어쓴다
            if (null == slot)
            {
                slot = slots[0];
                for (int i = 1; i < slots.Length; i++)
                {
                    if (slots[i].lifeTime > slot.lifeTime) slot = slots[i];
                }
            }

            _trail.CopyTo(slot.trail);
            System.Array.Copy(_pieces, slot.pieces, ShedCapacity);
            System.Array.Copy(_tones, slot.tones, slot.tones.Length);
            System.Array.Copy(_coreTones, slot.coreTones, slot.coreTones.Length);

            slot.bActive = true;
            slot.lifeTime = 0.0f;
            slot.intensity = _intensity;
            slot.width = _width;

            slot.bArrive = _bArrive && null != _arriveSprite && null != _arriveMaterial;
            slot.arriveAge = 0.0f;
            slot.arriveX = _rootX;
            slot.arriveY = _rootY + ArriveBodyRaise;
            slot.additiveGlow = _additiveGlow;
            slot.arriveColor = _arriveColor;
            slot.arriveSprite = _arriveSprite;
            slot.arriveMaterial = _arriveMaterial;

            slot.cometMaterial = _cometMaterial;
            slot.lineMaterial = _lineMaterial;
            slot.glowMaterial = _glowMaterial;
            slot.sortingLayerID = _sortingLayerID;
            slot.cometOrder = _cometOrder;
            slot.lineOrder = _lineOrder;
            slot.glowOrder = _glowOrder;

            // 새 내용을 반드시 한 번 올리게 한다
            slot.lineVertexCount = -1;
            slot.glowVertexCount = -1;
        }

        // ---------- 이펙트와 드라이버가 함께 쓰는 입자 도우미 ----------

        /// <summary>조각 배열의 나이를 _dt만큼 늘린다. 살아 있는 조각이 하나라도 있으면 true.</summary>
        public static bool StepShed(ShedPiece[] _pieces, float _dt)
        {
            bool bAny = false;
            for (int i = 0; i < _pieces.Length; i++)
            {
                if (_pieces[i].age >= _pieces[i].life) continue;

                _pieces[i].age += _dt;
                if (_pieces[i].age < _pieces[i].life) bAny = true;
            }

            return bAny;
        }

        /// <summary>
        /// 흩날리는 조각을 그린다(월드 px 격자). a = 나이 / 수명: a > 0.5면 `.`, 톤 a &lt; 0.3 -> 0 / &lt; 0.65 -> 1 / 그 밖 2,
        /// a > 0.8이면 (1 - a) / 0.2로 줄어든다(시안 drawComet의 조각 식).
        /// </summary>
        public static void DrawShed(PixelPainter _painter, ShedPiece[] _pieces, Color32[] _tones)
        {
            for (int i = 0; i < _pieces.Length; i++)
            {
                ShedPiece p = _pieces[i];
                if (p.age >= p.life) continue;

                float a = p.age / p.life;
                int shape = 0.5f < a ? PixelPainter.ShapeDot : p.shape;
                int tone = 0.3f > a ? 0 : (0.65f > a ? 1 : 2);
                float fade = 0.8f < a ? (1.0f - a) / 0.2f : 1.0f;
                if (ShedFadeCutoff > fade) continue;

                DrawParticle(_painter, shape, Mathf.RoundToInt(p.x + p.vx * p.age), Mathf.RoundToInt(p.y + p.vy * p.age), _tones, tone, fade * p.weight);
            }
        }

        /// <summary>
        /// 입자 하나(월드 px 격자, y 위쪽). 입자 하나는 한 색이고, `+` `x` `◆`만 가운데 한 칸을 한 단계 밝은 톤으로 칠한다(시안 px()의 중심 규칙).
        /// _alphaScale은 정점 알파(발광 배율)에 곱한다.
        /// </summary>
        public static void DrawParticle(PixelPainter _painter, int _shape, int _x, int _y, Color32[] _tones, int _tone, float _alphaScale)
        {
            Color32 color = ScaleAlpha(_tones[_tone], _alphaScale);
            Color32 center = ScaleAlpha(_tones[Mathf.Max(0, _tone - 1)], _alphaScale);

            switch (_shape)
            {
                case PixelPainter.ShapePlus:
                    _painter.Dot(_x, _y + 1, color);
                    _painter.Dot(_x - 1, _y, color);
                    _painter.Dot(_x, _y, center);
                    _painter.Dot(_x + 1, _y, color);
                    _painter.Dot(_x, _y - 1, color);
                    break;

                case PixelPainter.ShapeCross:
                    _painter.Dot(_x - 1, _y + 1, color);
                    _painter.Dot(_x + 1, _y + 1, color);
                    _painter.Dot(_x, _y, center);
                    _painter.Dot(_x - 1, _y - 1, color);
                    _painter.Dot(_x + 1, _y - 1, color);
                    break;

                case PixelPainter.ShapeDiamond:
                    _painter.Dot(_x, _y + 2, color);
                    _painter.HLine(_x - 1, _x + 1, _y + 1, color);
                    _painter.HLine(_x - 2, _x - 1, _y, color);
                    _painter.Dot(_x, _y, center);
                    _painter.HLine(_x + 1, _x + 2, _y, color);
                    _painter.HLine(_x - 1, _x + 1, _y - 1, color);
                    _painter.Dot(_x, _y - 2, color);
                    break;

                case PixelPainter.ShapeCircle:
                    _painter.Shape(PixelPainter.ShapeCircle, _x, _y, color);
                    break;

                default:
                    _painter.Dot(_x, _y, color);
                    break;
            }
        }

        public static Color32 ScaleAlpha(Color32 _color, float _scale)
        {
            _color.a = (byte)Mathf.RoundToInt(_color.a * Mathf.Clamp01(_scale));
            return _color;
        }

        private static float EaseOutCubic(float _x)
        {
            float inv = 1.0f - Mathf.Clamp01(_x);
            return 1.0f - inv * inv * inv;
        }

        // 번쩍 세기: _hold초 동안 1을 유지하고, _length초까지 줄어 0이 된다(VFX_RareLootAppear.PeakDecay와 같다)
        private static float PeakDecay(float _time, float _hold, float _length)
        {
            if (_hold > _time) return 1.0f;
            if (_length <= _time) return 0.0f;
            return 1.0f - EaseOutCubic((_time - _hold) / (_length - _hold));
        }

        // ---------- 드라이버 ----------

        private sealed class ResidueDriver : MonoBehaviour
        {
            // 드라이버가 하나뿐이라 버퍼도 하나다(슬롯마다 채우고 바로 올린다).
            private static readonly PixelQuadBuffer buffer = new PixelQuadBuffer(QuadBudget);
            private static readonly OverheatEmberTrail.RibbonScratch ribbonScratch = new OverheatEmberTrail.RibbonScratch();

            // 내부 의존성
            private readonly PixelPainter painter = new PixelPainter();

            private void DrawSlot(Slot _slot, float _dt)
            {
                EnsureRenderers(_slot);

                // 늙히기: 꼬리는 기록 없이, 조각은 나이만, 도착 반짝임은 시간만
                _slot.lifeTime += _dt;
                _slot.trail.Step(_dt, false, 0.0f, 0.0f, 0.0f, RibbonDuration);
                bool bShed = StepShed(_slot.pieces, _dt);
                bool bArriveAlive = false;
                if (true == _slot.bArrive)
                {
                    _slot.arriveAge += _dt;
                    bArriveAlive = ArriveLifetime >= _slot.arriveAge;
                }

                // 렌더러 값 맞추기
                if (_slot.ribbonRenderer.sharedMaterial != _slot.cometMaterial) _slot.ribbonRenderer.sharedMaterial = _slot.cometMaterial;
                if (_slot.lineRenderer.sharedMaterial != _slot.lineMaterial) _slot.lineRenderer.sharedMaterial = _slot.lineMaterial;
                if (_slot.glowRenderer.sharedMaterial != _slot.glowMaterial) _slot.glowRenderer.sharedMaterial = _slot.glowMaterial;
                ApplySorting(_slot.ribbonRenderer, _slot.sortingLayerID, _slot.cometOrder);
                ApplySorting(_slot.lineRenderer, _slot.sortingLayerID, _slot.lineOrder);
                ApplySorting(_slot.glowRenderer, _slot.sortingLayerID, _slot.glowOrder);

                // 빛 꼬리 리본(가산). 렌더러가 월드 원점에 있어 변환은 항등이다
                if (true == _slot.trail.bHasPoints || true == _slot.ribbonRenderer.enabled)
                {
                    ribbonScratch.Clear();
                    _slot.trail.ComputeRibbon(ribbonScratch, Matrix4x4.identity, RibbonDuration, _slot.intensity, _slot.width, RibbonMaterialIntensity);
                    _slot.trail.UploadRibbon(_slot.ribbonMesh, _slot.ribbonRenderer);
                }

                // 꼬리 심선(가산 픽셀)
                painter.Begin(buffer, Matrix4x4.identity, 0.0f);
                if (true == _slot.trail.bHasPoints) _slot.trail.DrawCore(painter, _slot.coreTones);
                painter.Commit(_slot.lineMesh, _slot.lineRenderer, ref _slot.lineHash, ref _slot.lineVertexCount);

                // 조각 + 도착 `+`(BrandWrapGlow)
                painter.Begin(buffer, Matrix4x4.identity, 0.0f);
                if (true == bShed) DrawShed(painter, _slot.pieces, _slot.tones);
                if (true == bArriveAlive) DrawArrivePluses(_slot);
                painter.Commit(_slot.glowMesh, _slot.glowRenderer, ref _slot.glowHash, ref _slot.glowVertexCount);

                // 도착 반짝임 빛(부드러운 가산 스프라이트)
                DrawArriveGlow(_slot, bArriveAlive);

                if (false == _slot.trail.bHasPoints && false == bShed && false == bArriveAlive) _slot.bActive = false;
            }

            private void DrawArrivePluses(Slot _slot)
            {
                float age = _slot.arriveAge;
                for (int i = 0; i < ArriveAngle.Length; i++)
                {
                    if (ArrivePlusLife < age) continue;

                    float a = age / ArrivePlusLife;
                    float radians = ArriveAngle[i] * Mathf.Deg2Rad;
                    float r = ArriveDistance[i] * EaseOutCubic(age / ArriveSpreadTime);
                    int shape = 0.5f < a ? PixelPainter.ShapeDot : PixelPainter.ShapePlus;
                    int tone = 0.35f > a ? 0 : 1;
                    float fade = 0.8f < a ? (1.0f - a) / 0.2f : 1.0f;
                    if (ShedFadeCutoff > fade) continue;

                    DrawParticle(painter, shape, Mathf.RoundToInt(_slot.arriveX + Mathf.Cos(radians) * r), Mathf.RoundToInt(_slot.arriveY + Mathf.Sin(radians) * r), _slot.tones, tone, fade);
                }
            }

            private void DrawArriveGlow(Slot _slot, bool _bArriveAlive)
            {
                SpriteRenderer sr = _slot.arriveRenderer;
                float env = true == _bArriveAlive ? PeakDecay(_slot.arriveAge, 0.05f, 0.3f) : 0.0f;
                if (0.002f >= env)
                {
                    if (true == sr.enabled) sr.enabled = false;
                    return;
                }

                if (sr.sprite != _slot.arriveSprite) sr.sprite = _slot.arriveSprite;
                if (sr.sharedMaterial != _slot.arriveMaterial) sr.sharedMaterial = _slot.arriveMaterial;
                ApplySorting(sr, _slot.sortingLayerID, _slot.glowOrder);

                // 가산 색: 머티리얼 _Glow 배율을 나눠 원하는 세기가 되게 알파를 정한다(이펙트의 Add와 같다)
                Color color = _slot.arriveColor;
                color.a = Mathf.Clamp01(1.0f * env / Mathf.Max(0.01f, _slot.additiveGlow));
                sr.color = color;

                Transform t = sr.transform;
                t.position = new Vector3(_slot.arriveX * PixelUnit, _slot.arriveY * PixelUnit, 0.0f);
                t.localScale = new Vector3(ArriveGlowDiameter * PixelUnit, ArriveGlowDiameter * PixelUnit, 1.0f);
                if (false == sr.enabled) sr.enabled = true;
            }

            private static void ApplySorting(Renderer _renderer, int _layerID, int _order)
            {
                if (_renderer.sortingLayerID != _layerID) _renderer.sortingLayerID = _layerID;
                if (_renderer.sortingOrder != _order) _renderer.sortingOrder = _order;
            }

            // 슬롯의 렌더러·메쉬를 처음 쓸 때 만든다
            private void EnsureRenderers(Slot _slot)
            {
                if (null != _slot.ribbonRenderer) return;

                _slot.ribbonRenderer = CreateMeshObject("Ribbon", false, out _slot.ribbonMesh);
                _slot.lineRenderer = CreateMeshObject("Line", true, out _slot.lineMesh);
                _slot.glowRenderer = CreateMeshObject("Glow", true, out _slot.glowMesh);

                GameObject go = new GameObject("Arrive");
                go.hideFlags = HideFlags.HideInHierarchy;
                go.transform.SetParent(transform, false);
                _slot.arriveRenderer = go.AddComponent<SpriteRenderer>();
                _slot.arriveRenderer.enabled = false;

                _slot.lineVertexCount = -1;
                _slot.glowVertexCount = -1;
            }

            private MeshRenderer CreateMeshObject(string _name, bool _bReserve, out Mesh _mesh)
            {
                GameObject go = new GameObject(_name);
                go.hideFlags = HideFlags.HideInHierarchy;
                go.transform.SetParent(transform, false);
                MeshFilter filter = go.AddComponent<MeshFilter>();
                MeshRenderer meshRenderer = go.AddComponent<MeshRenderer>();
                meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                meshRenderer.receiveShadows = false;
                meshRenderer.enabled = false;

                _mesh = new Mesh { name = "RareLootResidue_" + _name };
                _mesh.MarkDynamic();
                filter.sharedMesh = _mesh;
                if (true == _bReserve) PixelQuadBuffer.ReserveMesh(_mesh, SlotMeshQuadReserve);
                return meshRenderer;
            }

            // 유니티 이벤트 함수

            private void Awake()
            {
                if (null != driver && this != driver) Destroy(gameObject);
            }

            private void LateUpdate()
            {
                if (driver != this) return;

                float dt = Mathf.Min(Time.deltaTime, MaxFrameStep);
                for (int i = 0; i < slots.Length; i++)
                {
                    if (true == slots[i].bActive) DrawSlot(slots[i], dt);
                }
            }

            private void OnDestroy()
            {
                if (driver != this) return;

                // 슬롯의 렌더러는 이 오브젝트의 자식이라 함께 파괴된다. 메쉬만 지우고 슬롯을 비운다.
                for (int i = 0; i < slots.Length; i++)
                {
                    if (null != slots[i].ribbonMesh) Destroy(slots[i].ribbonMesh);
                    if (null != slots[i].lineMesh) Destroy(slots[i].lineMesh);
                    if (null != slots[i].glowMesh) Destroy(slots[i].glowMesh);
                    ResetSlotRenderers(slots[i]);
                }

                driver = null;
            }
        }
    }
}
