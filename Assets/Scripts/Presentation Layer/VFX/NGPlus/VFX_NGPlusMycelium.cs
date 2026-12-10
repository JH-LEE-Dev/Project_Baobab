using UnityEngine;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// [새 게임+ 전용] 포자 대폭발에 덧붙는 "균사망 연쇄" 연출. 대폭발 그림(VFX_SporeBigExplosion)은 그대로 두고,
    /// 2스테이지 뭉글포자숲의 포자(땅에 스미는 포자·떠다니는 발광 포자)를 "땅 밑으로 이어진 숲"으로 풀어 덧그린다.
    /// 그물 모양과 시각은 NGPlusMyceliumNetwork 하나를 판정과 같이 쓴다.
    ///
    /// 흐름(발동 순간 0초)
    ///  1. 대폭발이 터지는 순간(뿌리 시각) 대폭발을 일으킨 나무 밑동에서 균사가 사방으로 퍼져 나온다.
    ///  2. 뻗기: 균사 본줄기(한쪽으로 완만하게 휜 곡선)가 나무뿌리처럼 바닥을 기어 다음 나무로 자란다. 군데군데 땅 위로 들떠
    ///     아치를 그렸다 파고들고(들뜬 곳은 줄기와 체커 그림자 사이로 땅이 보인다), 부모 쪽은 같은 색 2px로 굵다가 1px로 가늘어진다.
    ///     줄기 곡선과 잔가지(자리·쪽·각도·길이)는 가지마다 따로 정해 규칙적인 무늬가 생기지 않게 한다. 색은 단계의 밝은 색 한 계열에 발광 세기로만 강약을 둔다.
    ///     자라는 끝에는 작은 빛 망울이 기어가고, 지나간 자리 양옆으로 잔가지가 돋아 자랐다가(일부는 한 번 더 갈라짐)
    ///     잠깐 머문 뒤 끝부터 거둬들여 사라진다.
    ///     나무 밑동에 닿으면 작은 반원 매듭으로 감는다. 나무를 못 찾은 가지는 땅을 조금 기다 멈춘다(막다른 끝 - 매듭·터짐 없음).
    ///  3. 터짐: 밑동을 감은 나무는 곧바로 터진다(그 나무로 온 균사가 번쩍, 나무는 단계 색으로 번쩍 - InDungeonObjectManager).
    ///     수관에서 포자가 뿜어져 퍼지고 몇 알은 천천히 떠올라 깜빡이다 사라진다(2스테이지 공중 포자). 터진 나무에서 다음 균사가 돋아 연쇄가 이어진다.
    ///  4. 흩어지기: 터지고 조금 뒤 그 나무로 온 균사는 부모 쪽부터 점점이 흩어져, 그물이 번져 나가는 앞쪽만 남는다.
    ///
    /// 층: 균사·매듭·바닥 고리는 바닥 메쉬(ShockWave 레이어, 나무·캐릭터 뒤 - 균사가 나무 밑으로 파고드는 것처럼 보인다),
    ///     포자 분출·섬광은 공중 메쉬(FlyingItem 레이어).
    /// 색은 포자 대폭발 단계 색을 따른다(I 초록 / II 연보라 / III 금). 정점 알파가 발광 세기다(BrandWrapGlow 셰이더).
    ///
    /// 성능: 균사 픽셀은 발동 때 한 번 래스터해 두고(시각·거리 포함) 프레임마다 시각만 보고 고른다. 입자는 경과 시간만으로 계산하는
    /// 닫힌 식이다. 픽셀 채우기는 일꾼 스레드(PixelVfxWorkQueue), 고정 박자(PixelVfxClock)로 돈다. 재생 중 할당이 없다.
    /// 드라이버 하나(숨김, 씬 넘어 유지)가 동시에 최대 MaxChains개를 그린다. 일반 모드에서는 만들지도 부르지도 않는다.
    /// </summary>
    public static class VFX_NGPlusMycelium
    {
        private static Driver driver;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            driver = null;
        }

        /// <summary>균사에 맞은 나무가 번쩍일 색(단계의 밝은 색, sRGB).</summary>
        public static Color GetTreeFlashColor(int _tier)
        {
            int b = (Mathf.Clamp(_tier, 0, 3) * 4 + 2) * 3;
            return new Color(Driver.TierColorBytes[b] / 255f, Driver.TierColorBytes[b + 1] / 255f, Driver.TierColorBytes[b + 2] / 255f, 1f);
        }

        /// <summary>드라이버를 미리 만든다(숲 입장 때, 플레이 중에만). 재질이 없으면 아무것도 하지 않는다.</summary>
        public static void Prepare(Material _material)
        {
            if (null == _material || false == Application.isPlaying) return;

            if (null == driver) driver = CreateDriver(true);
            driver.SetMaterial(_material);
        }

        /// <summary>그물 하나를 재생한다. 그물 값은 복사해 두므로 호출 뒤 바꿔도 된다.</summary>
        public static void Play(NGPlusMyceliumNetwork _network, int _tier, uint _seed)
        {
            if (null == driver || null == _network || _network.count <= 0) return;

            driver.Play(_network, _tier, _seed, Application.isPlaying ? Time.time : 0f);
        }

        /// <summary>재생 중인 것을 모두 지운다(던전 정리).</summary>
        public static void StopAll()
        {
            if (null != driver) driver.StopAll();
        }

        // 편집 모드 확인용(임시 씬 렌더). 플레이 중에는 쓰지 않는다.
        public static void PreviewCreate(Material _material)
        {
            if (null == driver) driver = CreateDriver(false);
            driver.SetMaterial(_material);
        }

        public static void PreviewDraw(float _now)
        {
            if (null != driver) driver.DrawNow(_now);
        }

        public static void PreviewDestroy()
        {
            if (null != driver) UnityEngine.Object.DestroyImmediate(driver.gameObject);
            driver = null;
        }

        private static Driver CreateDriver(bool _bPlayMode)
        {
            GameObject go = new GameObject("NGPlusMycelium");
            go.hideFlags = HideFlags.HideInHierarchy | (_bPlayMode ? HideFlags.None : HideFlags.DontSave);
            if (_bPlayMode) UnityEngine.Object.DontDestroyOnLoad(go);
            Driver created = go.AddComponent<Driver>();
            created.Init();
            return created;
        }

        private sealed class Driver : MonoBehaviour, IPixelVfxDeferred
        {
            private const int MaxChains = 8;
            private const int MaxPixels = 8192;
            private const int GroundQuadBudget = 12000;
            private const int AirQuadBudget = 5000;
            private const float PixelsPerUnit = 32f;

            private const string GroundSortingLayer = "ShockWave";
            private const int GroundSortingOrder = 0;
            private const string AirSortingLayer = "FlyingItem";
            private const int AirSortingOrder = 10;

            // 균사 본줄기 모양(픽셀). 줄기마다 다른 곡선이다: 한쪽으로 휜 정도, 휘는 마루의 자리(앞/뒤로 쏠림), 느린 S자 굽이, 잔물결을
            // 각각 따로 정해 섞는다(모든 줄기가 같은 활 모양으로 휘어 복사한 것처럼 보이지 않게). 양끝은 곧게 밑동에서 빠져나와 곧장 닿는다.
            private const float BendRatio = 0.16f;
            private const float BendMin = 2f;
            private const float BendMax = 12f;
            private const float SwayRatio = 0.6f;
            private const float RippleMax = 1.6f;
            private const int KnotRadiusX = 4;
            private const int KnotRadiusY = 2;

            // 입체감(아이소메트릭): 본줄기는 군데군데 땅 위로 들떠 아치를 그렸다가 다시 땅으로 파고든다(나무뿌리처럼).
            // 줄기는 들뜬 높이만큼 위에 그리고, 그림자는 ShadowMinLift 이상 들뜬 곳에만 땅 자리에 체커로 옅게 깐다 - 줄기와 그림자 사이로 땅이 보여야
            // 들뜬 것으로 읽힌다(땅에 붙은 곳에 붙여 깔면 어두운 테두리로만 보인다).
            // 부모 쪽은 같은 색 한 줄을 위에 더해 2px로 굵고, 자식 쪽으로 가며 한 칸 걸러 찍다가(체커로 가늘어짐) 1px이 된다.
            private const float ArchHeight = 3.4f;
            private const float ArchLength = 26f;
            private const int ShadowMinLift = 2;
            private const float ThickPart = 0.42f;
            private const float ThickTaper = 0.16f;
            private const float ThickMinLength = 28f;

            // 잔가지: 본줄기 끝이 지나간 뒤 옆으로 돋아 자랐다가(끝이 늘어남), 잠깐 머문 뒤 끝부터 거둬들여 사라진다.
            // 자리·쪽·각도·길이를 가지마다 따로 정한다(고른 간격으로 좌우를 번갈아 돋으면 생선뼈처럼 보인다). 간격은 들쭉날쭉하고
            // 자식 쪽으로 갈수록 촘촘해진다(뿌리 끝이 더 잘게 갈라지는 것처럼). 일부는 중간에서 한 번 더 갈라진다.
            // 뿌리 쪽은 본줄기 높이에서 시작해 끝으로 갈수록 땅으로 파고든다.
            private const float TwigSpacing = 15f;
            private const int TwigMaxPerLink = 11;
            private const float TwigLengthMin = 6f;
            private const float TwigLengthSpread = 10f;
            private const float TwigDelay = 0.04f;
            private const float TwigGrowSpeed = 70f;
            private const float TwigHoldMin = 0.22f;
            private const float TwigHoldSpread = 0.25f;
            private const float TwigRetractSpeed = 55f;
            private const float ForkChance = 0.6f;

            // 균사 색 시각(초)
            private const float TipHotTime = 0.04f;
            private const float TipLightTime = 0.25f;
            private const float FreshTime = 0.08f;
            // 나무가 터질 때 그 나무로 온 균사가 번쩍이는 길이
            private const float PopFlashTime = 0.12f;
            // 터진 뒤(막다른 끝은 닿은 뒤) 균사가 남아 있다가 부모 쪽부터 점점이 흩어지기까지
            private const float LingerTime = 0.55f;
            private const float DeadEndLingerTime = 0.3f;
            private const float DissolveSpread = 0.3f;
            private const float DimLead = 0.12f;

            // 바닥 고리
            private const float RingTime = 0.28f;
            private const float RingStartRadius = 3f;
            private const float RingReach = 9f;

            // 포자 내쉼: 균사에 맞은 나무가 수관 곳곳에서 포자를 훅 내쉰다. 한 점에서 쏘아 올려 떨어뜨리면 불티처럼 보이므로,
            // 수관 타원 안 여러 자리에서 바깥쪽으로 짧게 밀려 나온 뒤(항력으로 금방 멈춤) 가볍게 떠 흔들리며 반짝이다 사라진다.
            // 색은 밝은 단계 색에 발광만 줄여 가고 어두운 색으로 식지 않는다(끝은 깜빡이며 사라진다).
            private const float PuffDrag = 6f;
            private const float PuffSpeedMin = 32f;
            private const float PuffSpeedSpread = 46f;
            private const float PuffEmitSpread = 0.12f;
            private const float PuffLifeMin = 0.55f;
            private const float PuffLifeSpread = 0.55f;
            private const float PuffRiseMin = 5f;
            private const float PuffRiseSpread = 10f;
            private const float PuffSinkChance = 0.3f;
            private const float PuffSink = 5f;
            private const float PuffSwayMax = 3.5f;
            private const float MoteLife = 1.15f;
            // 수관 타원(밑동에서 높이, 가로·세로 반지름, px) - 포자가 나오는 자리
            private const int CanopyLift = 21;
            private const float CanopyRadiusX = 11f;
            private const float CanopyRadiusY = 9f;

            // 마지막 터짐 뒤 입자·균사가 다 사라질 때까지
            // (내쉰 포자는 길어야 PuffEmitSpread + PuffLifeMin + PuffLifeSpread = 1.22초라 이 안에 다 사라진다)
            private const float TailTime = MoteLife + 0.5f;

            private static readonly int[] BurstCountByTier = { 12, 12, 16, 20 };
            private static readonly int[] MoteCountByTier = { 3, 3, 4, 5 };

            // 단계별 색(sRGB): 어두운 / 기본 / 밝은 / 뜨거운. 1 초록, 2 연보라, 3 금(포자 대폭발 단계 색과 같은 계열). 0은 1과 같다.
            internal static readonly byte[] TierColorBytes =
            {
                40, 92, 70,    96, 196, 128,   150, 238, 150,   240, 255, 236,
                40, 92, 70,    96, 196, 128,   150, 238, 150,   240, 255, 236,
                78, 58, 140,   160, 128, 232,  198, 172, 252,   248, 244, 255,
                128, 86, 34,   226, 172, 78,   255, 212, 120,   255, 250, 236,
            };

            // 들뜬 줄기 그림자 색(sRGB). 단계 색이 아니라 땅을 어둡게 누른 중립색이고, 체커로 찍어 반투명한 땅 그림자처럼 보이게 한다.
            private static readonly Color ShadowColor = new Color(40f / 255f, 72f / 255f, 74f / 255f, 1f);

            // 그리는 순서 = 종류 번호 순서(그림자 → 잔가지 → 본줄기 몸통 → 굵은 부분 윗줄 → 매듭). 같은 칸이면 뒤에 그린 것이 보인다.
            private const byte KindShadow = 0;
            private const byte KindTwig = 1;
            private const byte KindThread = 2;
            private const byte KindHighlight = 3;
            private const byte KindKnot = 4;
            private const int KindCount = 5;

            private sealed class Slot
            {
                public bool bActive;
                public float startTime;
                public float endTime;
                public int tier;
                public uint seed;
                public readonly NGPlusMyceliumNetwork network = new NGPlusMyceliumNetwork();
                public readonly int[] nodeX = new int[NGPlusMyceliumNetwork.MaxNodes];
                public readonly int[] nodeY = new int[NGPlusMyceliumNetwork.MaxNodes];
                // 부모 쪽 균사 출발점(뿌리 자식은 대폭발 가장자리 안쪽)
                public readonly int[] startX = new int[NGPlusMyceliumNetwork.MaxNodes];
                public readonly int[] startY = new int[NGPlusMyceliumNetwork.MaxNodes];
                public readonly float[] popTimes = new float[NGPlusMyceliumNetwork.MaxNodes];
                // 마디로 오는 균사가 흩어지기 시작하는 시각
                public readonly float[] fadeTimes = new float[NGPlusMyceliumNetwork.MaxNodes];
                // 마디로 오는 균사 본줄기 픽셀 범위(자라는 끝 찾기용)
                public readonly int[] threadFirst = new int[NGPlusMyceliumNetwork.MaxNodes];
                public readonly int[] threadEnd = new int[NGPlusMyceliumNetwork.MaxNodes];
                // 부모 쪽이 굵은(윗줄이 더해진 2px) 균사인지
                public readonly bool[] thick = new bool[NGPlusMyceliumNetwork.MaxNodes];

                // 미리 래스터한 균사 픽셀: 자리, 나타나는 시각, 사라지는 시각, 속한 마디, 종류
                public int pixelCount;
                public readonly int[] px = new int[MaxPixels];
                public readonly int[] py = new int[MaxPixels];
                public readonly float[] appear = new float[MaxPixels];
                public readonly float[] vanish = new float[MaxPixels];
                public readonly byte[] link = new byte[MaxPixels];
                public readonly byte[] kind = new byte[MaxPixels];
                // 본줄기 위치(0 부모 쪽 ~ 255 자식 쪽) - 굵기·흩어지는 순서
                public readonly byte[] along = new byte[MaxPixels];
                // 본줄기 픽셀의 들뜬 높이(px) - 잔가지가 이 높이에서 돋는다
                public readonly byte[] lift = new byte[MaxPixels];
            }

            private static readonly PixelQuadBuffer groundBuffer = new PixelQuadBuffer(GroundQuadBudget);
            private static readonly PixelQuadBuffer airBuffer = new PixelQuadBuffer(AirQuadBudget);

            private readonly Slot[] slots = new Slot[MaxChains];
            private readonly PixelPainter groundPainter = new PixelPainter();
            private readonly PixelPainter airPainter = new PixelPainter();
            // 단계 x 색(4) - 정점 알파는 그릴 때 넣는다
            private readonly Color32[] palette = new Color32[4 * 4];
            private Color32 shadowColor;

            // 래스터 작업 배열(주 스레드, Play에서만)
            private readonly int[] lineX = new int[512];
            private readonly int[] lineY = new int[512];

            private MeshRenderer groundRenderer;
            private MeshRenderer airRenderer;
            private Mesh groundMesh;
            private Mesh airMesh;
            private ulong groundHash;
            private ulong airHash;
            private int groundVertexCount = -1;
            private int airVertexCount = -1;

            private int deferredSlot = -1;
            private int lastTick = int.MinValue;
            private float clockPhase;
            private float frameNow;
            private bool bNeedsClear;

            private bool bInitialized;

            private void Awake()
            {
                Init();
            }

            // 편집 모드에서 AddComponent하면 Awake가 불리지 않으므로 만든 쪽이 직접 부른다. 두 번 불러도 된다.
            public void Init()
            {
                if (bInitialized) return;
                bInitialized = true;

                for (int i = 0; i < MaxChains; i++) slots[i] = new Slot();

                groundRenderer = CreateLayer(gameObject, GroundSortingLayer, GroundSortingOrder, GroundQuadBudget, "NGPlusMyceliumGround", out groundMesh);

                GameObject air = new GameObject("Air");
                air.hideFlags = gameObject.hideFlags;
                air.transform.SetParent(transform, false);
                airRenderer = CreateLayer(air, AirSortingLayer, AirSortingOrder, AirQuadBudget, "NGPlusMyceliumAir", out airMesh);

                clockPhase = PixelVfxClock.NextPhase();
                BuildPalette();
            }

            private static MeshRenderer CreateLayer(GameObject _go, string _layer, int _order, int _budget, string _name, out Mesh _mesh)
            {
                MeshFilter filter = _go.AddComponent<MeshFilter>();
                MeshRenderer renderer = _go.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.sortingLayerName = _layer;
                renderer.sortingOrder = _order;
                renderer.enabled = false;

                _mesh = new Mesh { name = _name };
                _mesh.MarkDynamic();
                filter.sharedMesh = _mesh;
                PixelQuadBuffer.ReserveMesh(_mesh, Mathf.Min(_budget, 2000));
                return renderer;
            }

            private void BuildPalette()
            {
                for (int i = 0; i < palette.Length; i++)
                {
                    int b = i * 3;
                    Color color = new Color(TierColorBytes[b] / 255f, TierColorBytes[b + 1] / 255f, TierColorBytes[b + 2] / 255f, 1f);
                    // 정점 색은 셰이더가 그대로 내보내므로 선형 색 공간이면 선형으로 바꿔 넣어야 화면에서 같은 색이 된다.
                    if (ColorSpace.Linear == QualitySettings.activeColorSpace) color = color.linear;
                    palette[i] = (Color32)color;
                }

                Color shadow = ShadowColor;
                if (ColorSpace.Linear == QualitySettings.activeColorSpace) shadow = shadow.linear;
                shadowColor = (Color32)shadow;
                shadowColor.a = 0;
            }

            public void SetMaterial(Material _material)
            {
                if (groundRenderer.sharedMaterial != _material) groundRenderer.sharedMaterial = _material;
                if (airRenderer.sharedMaterial != _material) airRenderer.sharedMaterial = _material;
            }

            public void Play(NGPlusMyceliumNetwork _network, int _tier, uint _seed, float _now)
            {
                // 미뤄 둔 그리기가 슬롯을 읽고 있을 수 있으므로 먼저 끝낸다.
                CompleteDeferred();

                Slot slot = null;
                for (int i = 0; i < MaxChains; i++)
                {
                    if (false == slots[i].bActive)
                    {
                        slot = slots[i];
                        break;
                    }
                }

                // 다 찼으면 가장 먼저 시작한 것을 덮어쓴다(판정은 따로 돌아 영향이 없다).
                if (null == slot)
                {
                    slot = slots[0];
                    for (int i = 1; i < MaxChains; i++)
                    {
                        if (slots[i].startTime < slot.startTime) slot = slots[i];
                    }
                }

                slot.network.CopyFrom(_network);
                slot.tier = Mathf.Clamp(_tier, 0, 3);
                slot.seed = _seed;
                slot.startTime = _now;
                slot.endTime = _now + _network.LastPopTime() + TailTime;
                slot.bActive = true;

                NGPlusMyceliumNetwork net = slot.network;
                for (int i = 0; i < net.count; i++)
                {
                    slot.nodeX[i] = Mathf.RoundToInt(net.positions[i].x * PixelsPerUnit);
                    slot.nodeY[i] = Mathf.RoundToInt(net.positions[i].y * PixelsPerUnit);
                    slot.startX[i] = Mathf.RoundToInt(net.linkStarts[i].x * PixelsPerUnit);
                    slot.startY[i] = Mathf.RoundToInt(net.linkStarts[i].y * PixelsPerUnit);
                    slot.popTimes[i] = net.PopTime(i);
                }

                BuildPixels(slot);
                bNeedsClear = false;
            }

            public void StopAll()
            {
                CompleteDeferred();
                for (int i = 0; i < MaxChains; i++) slots[i].bActive = false;
                bNeedsClear = true;
            }
            // 균사 래스터(주 스레드). 마디 i로 오는 균사 본줄기는 출발점에서 i까지 한쪽으로 완만하게 휜 곡선 + 잔물결이다(촘촘히 찍은 점을 Bresenham으로 잇는다).
            // 본줄기 픽셀을 먼저 이어서 담고(자라는 끝을 찾을 수 있게), 굵은 부분 윗줄·그림자·잔가지·매듭을 뒤에 담는다.
            // 픽셀마다 나타나는 시각과 사라지는 시각을 미리 정해 두므로, 그릴 때는 시각만 비교한다.
            private void BuildPixels(Slot _slot)
            {
                NGPlusMyceliumNetwork net = _slot.network;
                uint seed = _slot.seed;
                _slot.pixelCount = 0;

                for (int i = 1; i < net.count; i++)
                {
                    int ax = _slot.startX[i];
                    int ay = _slot.startY[i];
                    int bx = _slot.nodeX[i];
                    int by = _slot.nodeY[i];
                    float dx = bx - ax;
                    float dy = by - ay;
                    float length = Mathf.Sqrt(dx * dx + dy * dy);

                    _slot.threadFirst[i] = _slot.pixelCount;
                    _slot.threadEnd[i] = _slot.pixelCount;
                    _slot.fadeTimes[i] = net.deadEnds[i] ? net.reachTimes[i] + DeadEndLingerTime : net.popTimes[i] + LingerTime;
                    _slot.thick[i] = length >= ThickMinLength;
                    if (length < 1f) continue;

                    float tx = dx / length;
                    float ty = dy / length;
                    float nx = -ty;
                    float ny = tx;
                    // 줄기마다 따로: 한쪽으로 휜 정도(거의 곧은 것부터), 휘는 마루의 자리, 느린 S자 굽이, 잔물결의 세기·마디 수·위상.
                    float side = NGPlusMyceliumNetwork.Hash01(seed, i, 1) < 0.5f ? -1f : 1f;
                    float bendScale = Mathf.Clamp(length * BendRatio, BendMin, BendMax);
                    float bend = side * bendScale * (0.15f + 0.85f * NGPlusMyceliumNetwork.Hash01(seed, i, 2));
                    float skew = Mathf.Lerp(0.6f, 1.6f, NGPlusMyceliumNetwork.Hash01(seed, i, 7));
                    float sway = bendScale * SwayRatio * (2f * NGPlusMyceliumNetwork.Hash01(seed, i, 8) - 1f);
                    float ripple = RippleMax * (0.3f + 0.7f * NGPlusMyceliumNetwork.Hash01(seed, i, 3));
                    float waves = 1.2f + length / 45f * (0.6f + 0.8f * NGPlusMyceliumNetwork.Hash01(seed, i, 9));
                    float phase = NGPlusMyceliumNetwork.Hash01(seed, i, 4) * 6.2831853f;
                    int samples = Mathf.Clamp(Mathf.CeilToInt(length / 3f), 2, 120);

                    int count = 0;
                    int prevX = ax;
                    int prevY = ay;
                    for (int s = 1; s <= samples; s++)
                    {
                        float f = s / (float)samples;
                        // 양끝은 곧게(밑동에서 곧장 빠져나와 곧장 닿는다). 휘는 마루는 skew만큼 앞뒤로 쏠리고, S자 굽이(sin 2πf)는 양끝에서 0이다.
                        float envelope = Mathf.Sin(Mathf.Pow(f, skew) * Mathf.PI);
                        float offset = bend * envelope + sway * Mathf.Sin(f * 6.2831853f) + ripple * envelope * Mathf.Sin(f * waves * 6.2831853f + phase);
                        int x = s == samples ? bx : Mathf.RoundToInt(ax + dx * f + nx * offset);
                        int y = s == samples ? by : Mathf.RoundToInt(ay + dy * f + ny * offset);
                        count = RasterLine(prevX, prevY, x, y, count);
                        prevX = x;
                        prevY = y;
                    }
                    count = RemoveCorners(count);

                    float t0 = net.linkStartTimes[i];
                    float t1 = net.reachTimes[i];
                    float denominator = Mathf.Max(1, count - 1);
                    // 아치: 들뜬 혹(사인의 위쪽 반)과 땅에 붙은 구간(아래쪽 반은 0)이 번갈아 온다. 양끝은 땅에 붙는다.
                    float arches = Mathf.Max(1f, length / ArchLength);
                    float archPhase = NGPlusMyceliumNetwork.Hash01(seed, i, 5);

                    // 본줄기 몸통
                    int threadStart = _slot.pixelCount;
                    for (int k = 0; k < count; k++)
                    {
                        float f = k / denominator;
                        float arch = Mathf.Max(0f, Mathf.Sin((f * arches + archPhase) * Mathf.PI));
                        int lift = Mathf.RoundToInt(ArchHeight * Mathf.Sin(f * Mathf.PI) * arch);
                        float appear = t0 + (t1 - t0) * f;
                        float vanish = _slot.fadeTimes[i] + DissolveSpread * (0.6f * f + 0.4f * NGPlusMyceliumNetwork.Hash01(seed, i, 1000 + k));
                        AddPixel(_slot, lineX[k], lineY[k] + lift, appear, vanish, i, KindThread, f, lift);
                    }
                    int threadCount = _slot.pixelCount - threadStart;
                    _slot.threadEnd[i] = _slot.pixelCount;

                    // 굵은 부분 윗줄(부모 쪽만, 몸통과 같은 색 - 명암을 넣지 않는다)과 들뜬 곳의 그림자
                    float thickEnd = ThickPart * (0.75f + 0.5f * NGPlusMyceliumNetwork.Hash01(seed, i, 10));
                    for (int k = 0; k < threadCount; k++)
                    {
                        int p = threadStart + k;
                        float f = _slot.along[p] / 255f;
                        // 끝은 한 칸 걸러 찍어 가늘어진다.
                        if (_slot.thick[i] && (f < thickEnd || (f < thickEnd + ThickTaper && 0 == (k & 1))))
                        {
                            AddPixel(_slot, _slot.px[p], _slot.py[p] + 1, _slot.appear[p], _slot.vanish[p], i, KindHighlight, f, _slot.lift[p]);
                        }
                        AddShadow(_slot, p, i, f);
                    }

                    // 잔가지: 자리(들쭉날쭉한 간격, 자식 쪽으로 촘촘), 쪽(좌우 무작위), 각도, 길이를 가지마다 따로 정한다.
                    if (6 < threadCount)
                    {
                        float f = 0.08f + 0.12f * NGPlusMyceliumNetwork.Hash01(seed, i, 6);
                        for (int r = 0; r < TwigMaxPerLink && f < 0.94f; r++)
                        {
                            int anchor = threadStart + Mathf.Clamp(Mathf.RoundToInt(f * (threadCount - 1)), 0, threadCount - 1);
                            float sideSign = NGPlusMyceliumNetwork.Hash01(seed, i, 30 + r) < 0.5f ? -1f : 1f;
                            float angle = (22f + 48f * NGPlusMyceliumNetwork.Hash01(seed, i, 50 + r)) * Mathf.Deg2Rad * sideSign;
                            float cos = Mathf.Cos(angle);
                            float sin = Mathf.Sin(angle);
                            // 길이는 한쪽으로 몰린 분포(짧은 것이 많고 가끔 길다), 자식 쪽은 조금 짧다.
                            float lengthRandom = NGPlusMyceliumNetwork.Hash01(seed, i, 60 + r);
                            float twigLength = (TwigLengthMin + TwigLengthSpread * lengthRandom * Mathf.Sqrt(lengthRandom)) * (1.1f - 0.3f * f);
                            AddTwig(_slot, i, anchor, tx * cos - ty * sin, tx * sin + ty * cos, twigLength, 100 + r * 8, true);

                            // 다음 자리: 간격이 들쭉날쭉하고(가끔 몰리거나 비고) 자식 쪽으로 갈수록 좁아진다.
                            float gapRandom = NGPlusMyceliumNetwork.Hash01(seed, i, 40 + r);
                            float gap = TwigSpacing * (0.35f + 1.9f * gapRandom * gapRandom) * (1.45f - 0.8f * f);
                            f += gap / length;
                        }
                    }

                    // 막다른 끝은 감을 나무가 없다.
                    if (false == net.deadEnds[i]) AddKnot(_slot, bx, by, t1, i);
                }
            }

            // 잔가지 하나. _anchor는 이미 담긴 픽셀(본줄기나 부모 잔가지) 번호다. 끝이 자라 나가고, 머문 뒤 끝부터 거둬들인다.
            // 뿌리 쪽은 _anchor의 높이에서 시작해 끝으로 갈수록 땅으로 파고든다. _bCanFork면 중간에서 한 번 더 갈라진다.
            private void AddTwig(Slot _slot, int _link, int _anchor, float _dirX, float _dirY, float _length, int _key, bool _bCanFork)
            {
                uint seed = _slot.seed;
                int anchorLift = _slot.lift[_anchor];
                int sx = _slot.px[_anchor];
                int sy = _slot.py[_anchor] - anchorLift;
                // 아이소메트릭 바닥이라 세로는 눌러 그린다.
                float ex = sx + _dirX * _length;
                float ey = sy + _dirY * _length * 0.7f;
                float bendSide = NGPlusMyceliumNetwork.Hash01(seed, _link, _key) < 0.5f ? -1f : 1f;
                float bend = bendSide * (1.5f + 2f * NGPlusMyceliumNetwork.Hash01(seed, _link, _key + 1));
                int mx = Mathf.RoundToInt((sx + ex) * 0.5f - _dirY * bend);
                int my = Mathf.RoundToInt((sy + ey) * 0.5f + _dirX * bend * 0.7f);

                int count = RasterLine(sx, sy, mx, my, 0);
                count = RasterLine(mx, my, Mathf.RoundToInt(ex), Mathf.RoundToInt(ey), count);
                count = RemoveCorners(count);
                if (count < 2) return;

                float start = _slot.appear[_anchor] + TwigDelay;
                float growEnd = start + count / TwigGrowSpeed;
                float hold = TwigHoldMin + TwigHoldSpread * NGPlusMyceliumNetwork.Hash01(seed, _link, _key + 2);
                float retractStart = growEnd + hold;
                // 붙어 있는 줄기보다 늦게 남지 않게 한다.
                float latest = _slot.vanish[_anchor];
                float denominator = Mathf.Max(1, count - 1);

                int first = _slot.pixelCount;
                // 0번은 붙은 줄기 위 점이라 건너뛴다.
                for (int k = 1; k < count; k++)
                {
                    int lift = Mathf.RoundToInt(anchorLift * (1f - k / denominator));
                    float appear = start + k / TwigGrowSpeed;
                    float vanish = Mathf.Min(latest, retractStart + (count - 1 - k) / TwigRetractSpeed);
                    if (vanish <= appear) continue;
                    AddPixel(_slot, lineX[k], lineY[k] + lift, appear, vanish, _link, KindTwig, _slot.along[_anchor] / 255f, lift);
                }
                int last = _slot.pixelCount;

                for (int p = first; p < last; p++)
                {
                    AddShadow(_slot, p, _link, _slot.along[p] / 255f);
                }

                if (_bCanFork && 4 < last - first && NGPlusMyceliumNetwork.Hash01(seed, _link, _key + 3) < ForkChance)
                {
                    int forkAnchor = first + (last - first) * 11 / 20;
                    float forkSide = NGPlusMyceliumNetwork.Hash01(seed, _link, _key + 4) < 0.5f ? -1f : 1f;
                    float angle = (30f + 20f * NGPlusMyceliumNetwork.Hash01(seed, _link, _key + 5)) * Mathf.Deg2Rad * forkSide;
                    float cos = Mathf.Cos(angle);
                    float sin = Mathf.Sin(angle);
                    float forkLength = 3f + 3f * NGPlusMyceliumNetwork.Hash01(seed, _link, _key + 6);
                    AddTwig(_slot, _link, forkAnchor, _dirX * cos - _dirY * sin, _dirX * sin + _dirY * cos, forkLength, _key + 7, false);
                }
            }

            // 픽셀 _p가 ShadowMinLift 이상 들떴으면 땅 자리(오른쪽 아래로 한 칸)에 그림자를 깐다. 월드 픽셀 체커로 한 칸 걸러 찍어
            // 반투명한 땅 그림자처럼 보이게 한다(자라는 동안에도 무늬가 흔들리지 않는다). 땅에 붙은 곳은 깔지 않는다.
            private void AddShadow(Slot _slot, int _p, int _link, float _along)
            {
                int lift = _slot.lift[_p];
                if (lift < ShadowMinLift) return;

                int x = _slot.px[_p] + 1;
                int y = _slot.py[_p] - lift - 1;
                if (0 != ((x + y) & 1)) return;

                AddPixel(_slot, x, y, _slot.appear[_p], _slot.vanish[_p], _link, KindShadow, _along, 0);
            }

            private void AddKnot(Slot _slot, int _cx, int _cy, float _appear, int _link)
            {
                // 작은 midpoint 타원의 아래 반쪽만 찍어 밑동을 받쳐 감는 매듭으로 보이게 한다(위 반쪽은 밑동 뒤라 그리지 않는다).
                int count = BuildEllipse(KnotRadiusX, KnotRadiusY, lineX, lineY);
                for (int k = 0; k < count; k++)
                {
                    if (0 < lineY[k]) continue;
                    float vanish = _slot.fadeTimes[_link] + DissolveSpread * (0.6f + 0.4f * NGPlusMyceliumNetwork.Hash01(_slot.seed, 900 + _link, k));
                    AddPixel(_slot, _cx + lineX[k], _cy + lineY[k], _appear + 0.015f * (k & 3), vanish, _link, KindKnot, 1f, 0);
                }
            }

            private void AddPixel(Slot _slot, int _x, int _y, float _appear, float _vanish, int _link, byte _kind, float _along, int _lift)
            {
                int index = _slot.pixelCount;
                if (MaxPixels <= index) return;

                _slot.px[index] = _x;
                _slot.py[index] = _y;
                _slot.appear[index] = _appear;
                _slot.vanish[index] = _vanish;
                _slot.link[index] = (byte)_link;
                _slot.kind[index] = _kind;
                _slot.along[index] = (byte)(Mathf.Clamp01(_along) * 255f);
                _slot.lift[index] = (byte)Mathf.Clamp(_lift, 0, 255);
                _slot.pixelCount = index + 1;
            }

            // Bresenham 직선을 lineX/lineY의 _start 자리부터 담는다. 시작점이 앞 점과 같으면 건너뛴다. 담긴 끝 자리를 돌려준다.
            private int RasterLine(int _x0, int _y0, int _x1, int _y1, int _start)
            {
                int count = _start;
                int dx = Mathf.Abs(_x1 - _x0);
                int dy = -Mathf.Abs(_y1 - _y0);
                int sx = _x0 < _x1 ? 1 : -1;
                int sy = _y0 < _y1 ? 1 : -1;
                int err = dx + dy;
                int x = _x0;
                int y = _y0;

                while (count < lineX.Length)
                {
                    if (0 == count || lineX[count - 1] != x || lineY[count - 1] != y)
                    {
                        lineX[count] = x;
                        lineY[count] = y;
                        count++;
                    }

                    if (x == _x1 && y == _y1) break;

                    int e2 = 2 * err;
                    if (e2 >= dy)
                    {
                        err += dy;
                        x += sx;
                    }
                    if (e2 <= dx)
                    {
                        err += dx;
                        y += sy;
                    }
                }

                return count;
            }

            // 앞뒤 점이 대각으로 붙은 가운데 점(L자 모서리)을 지워 1px 굵기를 지킨다.
            private int RemoveCorners(int _count)
            {
                if (_count < 3) return _count;

                int write = 1;
                for (int read = 1; read < _count - 1; read++)
                {
                    int prevX = lineX[write - 1];
                    int prevY = lineY[write - 1];
                    int nextX = lineX[read + 1];
                    int nextY = lineY[read + 1];
                    if (1 == Mathf.Abs(nextX - prevX) && 1 == Mathf.Abs(nextY - prevY)) continue;

                    lineX[write] = lineX[read];
                    lineY[write] = lineY[read];
                    write++;
                }

                lineX[write] = lineX[_count - 1];
                lineY[write] = lineY[_count - 1];
                return write + 1;
            }

            // midpoint 타원 윤곽 점(원점 기준)을 담는다. 같은 점은 한 번만.
            private static int BuildEllipse(int _rx, int _ry, int[] _outX, int[] _outY)
            {
                int count = 0;
                if (_rx <= 0 || _ry <= 0)
                {
                    _outX[0] = 0;
                    _outY[0] = 0;
                    return 1;
                }

                double rx2 = (double)_rx * _rx;
                double ry2 = (double)_ry * _ry;
                int x = 0;
                int y = _ry;
                double px = 0;
                double py = 2 * rx2 * y;
                double d1 = ry2 - rx2 * _ry + 0.25 * rx2;

                while (px < py)
                {
                    count = AddQuad(x, y, _outX, _outY, count);
                    x++;
                    px += 2 * ry2;
                    if (d1 < 0)
                    {
                        d1 += ry2 + px;
                    }
                    else
                    {
                        y--;
                        py -= 2 * rx2;
                        d1 += ry2 + px - py;
                    }
                }

                double d2 = ry2 * (x + 0.5) * (x + 0.5) + rx2 * (y - 1) * (y - 1) - rx2 * ry2;
                while (0 <= y)
                {
                    count = AddQuad(x, y, _outX, _outY, count);
                    y--;
                    py -= 2 * rx2;
                    if (d2 > 0)
                    {
                        d2 += rx2 - py;
                    }
                    else
                    {
                        x++;
                        px += 2 * ry2;
                        d2 += rx2 - py + px;
                    }
                }

                return count;
            }

            private static int AddQuad(int _x, int _y, int[] _outX, int[] _outY, int _count)
            {
                int count = _count;
                if (_outX.Length < count + 4) return count;

                _outX[count] = _x; _outY[count] = _y; count++;
                if (0 != _x) { _outX[count] = -_x; _outY[count] = _y; count++; }
                if (0 != _y) { _outX[count] = _x; _outY[count] = -_y; count++; }
                if (0 != _x && 0 != _y) { _outX[count] = -_x; _outY[count] = -_y; count++; }
                return count;
            }

            private void LateUpdate()
            {
                if (false == Application.isPlaying) return;

                float now = Time.time;
                bool bAny = false;
                for (int i = 0; i < MaxChains; i++)
                {
                    Slot slot = slots[i];
                    if (false == slot.bActive) continue;

                    if (now > slot.endTime)
                    {
                        slot.bActive = false;
                        bNeedsClear = true;
                        continue;
                    }

                    bAny = true;
                }

                if (false == bAny)
                {
                    if (false == bNeedsClear) return;

                    // 마지막 그림을 지운다(빈 그림으로 한 번 올리면 렌더러가 꺼진다).
                    bNeedsClear = false;
                    frameNow = now;
                    deferredSlot = PixelVfxWorkQueue.Enqueue(this);
                    return;
                }

                if (false == PixelVfxClock.ShouldStep(ref lastTick, clockPhase, PixelVfxClock.Rate)) return;

                frameNow = now;
                deferredSlot = PixelVfxWorkQueue.Enqueue(this);
            }

            public void DrawNow(float _now)
            {
                CompleteDeferred();
                frameNow = _now;
                ((IPixelVfxDeferred)this).ComputeDeferred();
                ((IPixelVfxDeferred)this).ApplyDeferred();
            }

            void IPixelVfxDeferred.ComputeDeferred()
            {
                groundPainter.Begin(groundBuffer, Matrix4x4.identity, 0f);
                airPainter.Begin(airBuffer, Matrix4x4.identity, 0f);

                for (int i = 0; i < MaxChains; i++)
                {
                    Slot slot = slots[i];
                    if (false == slot.bActive) continue;

                    float t = frameNow - slot.startTime;
                    if (t < 0f || frameNow > slot.endTime) continue;

                    DrawThreads(slot, t);
                    DrawGroundRings(slot, t);
                    DrawAir(slot, t);
                }
            }

            void IPixelVfxDeferred.ApplyDeferred()
            {
                deferredSlot = -1;
                groundPainter.Commit(groundMesh, groundRenderer, ref groundHash, ref groundVertexCount);
                airPainter.Commit(airMesh, airRenderer, ref airHash, ref airVertexCount);
            }

            private void CompleteDeferred()
            {
                if (0 <= deferredSlot) PixelVfxWorkQueue.CompleteNow(deferredSlot, this);
            }

            private Color32 Tone(int _tier, int _tone, float _glow)
            {
                Color32 color = palette[_tier * 4 + _tone];
                color.a = (byte)(Mathf.Clamp01(_glow) * 255f);
                return color;
            }

            // 0 어두운 / 1 기본 / 2 밝은 / 3 뜨거운
            // 종류 번호 순서대로 나눠 그린다(그림자 → 잔가지 → 본줄기 몸통 → 굵은 부분 윗줄 → 매듭, 같은 칸이면 뒤에 그린 것이 보인다).
            private void DrawThreads(Slot _slot, float _t)
            {
                int tier = _slot.tier;
                NGPlusMyceliumNetwork net = _slot.network;

                // 색은 단계의 밝은 색 한 계열로만 쓰고 발광 세기로 강약을 둔다(어두운 단계 색은 줄기에 쓰지 않는다 - 테두리·명암처럼 보인다).
                // 그림자만 땅을 누른 중립색이다.
                Color32 shadow = shadowColor;
                Color32 dim = Tone(tier, 2, 0f);
                Color32 body = Tone(tier, 2, 0.28f);
                Color32 twigColor = Tone(tier, 2, 0.18f);
                Color32 twigFresh = Tone(tier, 2, 0.45f);
                Color32 knotColor = Tone(tier, 2, 0.35f);
                Color32 hot = Tone(tier, 3, 1f);

                for (int pass = 0; pass < KindCount; pass++)
                {
                    for (int p = 0; p < _slot.pixelCount; p++)
                    {
                        byte kind = _slot.kind[p];
                        if (kind != pass) continue;

                        float appear = _slot.appear[p];
                        if (_t < appear) continue;
                        float vanish = _slot.vanish[p];
                        if (_t >= vanish) continue;

                        int link = _slot.link[p];
                        Color32 color;
                        if (KindShadow == kind)
                        {
                            color = shadow;
                        }
                        else if (vanish - _t < DimLead)
                        {
                            // 사라지기 직전 한 번 식는다(발광만 줄고 색 계열은 그대로).
                            color = dim;
                        }
                        else
                        {
                            float age = _t - appear;
                            if (KindTwig == kind)
                            {
                                color = age < FreshTime ? twigFresh : twigColor;
                            }
                            else
                            {
                                float sincePop = _t - _slot.popTimes[link];
                                if (age < TipHotTime)
                                {
                                    color = hot;
                                }
                                else if (false == net.deadEnds[link] && 0f <= sincePop && sincePop < PopFlashTime)
                                {
                                    // 나무가 터지는 순간 그 나무로 온 균사가 번쩍인다.
                                    color = Tone(tier, 3, 0.9f - 0.6f * sincePop / PopFlashTime);
                                }
                                else if (age < TipLightTime)
                                {
                                    color = Tone(tier, 2, 0.7f + (0.28f - 0.7f) * (age / TipLightTime));
                                }
                                else if (KindKnot == kind)
                                {
                                    color = knotColor;
                                }
                                else
                                {
                                    color = body;
                                }
                            }
                        }

                        groundPainter.Dot(_slot.px[p], _slot.py[p], color);
                    }
                }

                // 자라는 끝: 작은 빛 망울이 균사 끝을 따라 기어간다.
                Color32 bulb = Tone(tier, 2, 0.8f);
                for (int i = 1; i < net.count; i++)
                {
                    if (_t < net.linkStartTimes[i] || _t >= net.reachTimes[i]) continue;

                    int tip = -1;
                    for (int p = _slot.threadFirst[i]; p < _slot.threadEnd[i]; p++)
                    {
                        if (_slot.appear[p] > _t) break;
                        tip = p;
                    }
                    if (tip < 0) continue;

                    groundPainter.Shape(PixelPainter.ShapePlus, _slot.px[tip], _slot.py[tip], bulb);
                    groundPainter.Dot(_slot.px[tip], _slot.py[tip], hot);
                }
            }

            private void DrawGroundRings(Slot _slot, float _t)
            {
                int tier = _slot.tier;
                NGPlusMyceliumNetwork net = _slot.network;

                // 터짐: 나무 마디마다 바닥 고리가 퍼진다(뿌리는 대폭발 자리, 막다른 끝은 나무가 없어 건너뛴다).
                for (int i = 1; i < net.count; i++)
                {
                    if (net.deadEnds[i]) continue;

                    float lt = _t - _slot.popTimes[i];
                    if (lt < 0f || lt >= RingTime) continue;

                    float u = lt / RingTime;
                    float ease = 1f - (1f - u) * (1f - u);
                    int rx = Mathf.RoundToInt(RingStartRadius + RingReach * ease);
                    DrawRing(_slot.nodeX[i], _slot.nodeY[i], rx, true, u < 0.5f ? Tone(tier, 2, 0.5f) : Tone(tier, 1, 0.12f));
                }
            }

            // 바닥 고리(가로 _rx, 세로 절반). midpoint 타원 한 겹, _bDashed면 한 칸 걸러.
            private void DrawRing(int _cx, int _cy, int _rx, bool _bDashed, Color32 _color)
            {
                int rx = Mathf.Max(1, _rx);
                int ry = Mathf.Max(1, rx / 2);
                double rx2 = (double)rx * rx;
                double ry2 = (double)ry * ry;
                int x = 0;
                int y = ry;
                double px = 0;
                double py = 2 * rx2 * y;
                double d1 = ry2 - rx2 * ry + 0.25 * rx2;

                while (px < py)
                {
                    PlotRing(_cx, _cy, x, y, _bDashed, _color);
                    x++;
                    px += 2 * ry2;
                    if (d1 < 0)
                    {
                        d1 += ry2 + px;
                    }
                    else
                    {
                        y--;
                        py -= 2 * rx2;
                        d1 += ry2 + px - py;
                    }
                }

                double d2 = ry2 * (x + 0.5) * (x + 0.5) + rx2 * (y - 1) * (y - 1) - rx2 * ry2;
                while (0 <= y)
                {
                    PlotRing(_cx, _cy, x, y, _bDashed, _color);
                    y--;
                    py -= 2 * rx2;
                    if (d2 > 0)
                    {
                        d2 += rx2 - py;
                    }
                    else
                    {
                        x++;
                        px += 2 * ry2;
                        d2 += rx2 - py + px;
                    }
                }
            }

            private void PlotRing(int _cx, int _cy, int _x, int _y, bool _bDashed, Color32 _color)
            {
                if (_bDashed && 0 != ((_x + _y) & 1)) return;

                groundPainter.Dot(_cx + _x, _cy + _y, _color);
                if (0 != _x) groundPainter.Dot(_cx - _x, _cy + _y, _color);
                if (0 != _y) groundPainter.Dot(_cx + _x, _cy - _y, _color);
                if (0 != _x && 0 != _y) groundPainter.Dot(_cx - _x, _cy - _y, _color);
            }

            private void DrawAir(Slot _slot, float _t)
            {
                int tier = _slot.tier;
                NGPlusMyceliumNetwork net = _slot.network;
                uint seed = _slot.seed;

                // 나무 마디만 터진다(뿌리는 대폭발 자리, 막다른 끝은 나무가 없다).
                for (int i = 1; i < net.count; i++)
                {
                    if (net.deadEnds[i]) continue;

                    float lt = _t - _slot.popTimes[i];
                    if (lt < 0f) continue;

                    int bx = _slot.nodeX[i];
                    int by = _slot.nodeY[i];

                    DrawPuff(seed, i, bx, by + CanopyLift, lt, tier);
                    DrawMotes(seed, i, bx, by + CanopyLift - 10, lt, tier);
                }
            }

            // 수관 곳곳에서 훅 내쉬어지는 포자(닫힌 식: 바깥으로 밀려 나오는 항력 운동 + 느린 떠오름/가라앉음 + 흔들림).
            // _cx, _cy는 수관 타원 중심이다.
            private void DrawPuff(uint _seed, int _node, int _cx, int _cy, float _lt, int _tier)
            {
                int count = BurstCountByTier[_tier];
                for (int j = 0; j < count; j++)
                {
                    float r0 = NGPlusMyceliumNetwork.Hash01(_seed, 1000 + _node, j);
                    float r1 = NGPlusMyceliumNetwork.Hash01(_seed, 2000 + _node, j);
                    float r2 = NGPlusMyceliumNetwork.Hash01(_seed, 3000 + _node, j);
                    float r3 = NGPlusMyceliumNetwork.Hash01(_seed, 3500 + _node, j);

                    // 한꺼번에가 아니라 조금씩 엇갈려 나온다.
                    float age = _lt - PuffEmitSpread * r3 * r3;
                    float life = PuffLifeMin + PuffLifeSpread * r2;
                    if (age < 0f || age >= life) continue;

                    // 나오는 자리: 수관 타원 안(가장자리 쪽이 많게), 밀려 나가는 방향은 그 자리의 바깥쪽에 위쪽을 조금 더한다.
                    float angle = r0 * 6.2831853f;
                    float radius = Mathf.Sqrt(0.25f + 0.75f * r1);
                    float ox = Mathf.Cos(angle);
                    float oy = Mathf.Sin(angle);
                    float sx = _cx + ox * CanopyRadiusX * radius;
                    float sy = _cy + oy * CanopyRadiusY * radius;
                    float speed = PuffSpeedMin + PuffSpeedSpread * r2;
                    float vx = ox * speed;
                    float vy = (oy * 0.8f + 0.35f) * speed;

                    // 밀려 나온 뒤에는 가볍게 떠오르거나(대부분) 천천히 가라앉고, 좌우로 흔들린다(흔들림은 서서히 붙는다).
                    float drift = r3 < PuffSinkChance ? -PuffSink : PuffRiseMin + PuffRiseSpread * r1;
                    float sway = PuffSwayMax * (0.4f + 0.6f * r0) * (1f - Mathf.Exp(-3f * age)) * Mathf.Sin(age * (4f + 3f * r2) + r3 * 6.2831853f);
                    float e = (1f - Mathf.Exp(-PuffDrag * age)) / PuffDrag;
                    int x = Mathf.RoundToInt(sx + vx * e + sway);
                    int y = Mathf.RoundToInt(sy + vy * e + drift * age);

                    // 처음엔 밝게 번쩍이고, 발광만 차츰 줄어든다. 마지막 4분의 1은 깜빡이며 사라진다(어두운 색으로 식지 않는다).
                    float u = age / life;
                    if (0.75f <= u && Mathf.Sin(age * 24f + r0 * 6.2831853f) < 0f) continue;
                    Color32 color = age < 0.05f ? Tone(_tier, 3, 1f)
                        : u < 0.35f ? Tone(_tier, 2, Mathf.Lerp(0.7f, 0.3f, u / 0.35f))
                        : u < 0.75f ? Tone(_tier, 2, 0.2f)
                        : Tone(_tier, 2, 0.05f);

                    int shape = (0 == (j & 3) && age < 0.12f) ? PixelPainter.ShapePlus : PixelPainter.ShapeDot;
                    airPainter.Shape(shape, x, y, color);
                }
            }

            // 천천히 떠올라 깜빡이다 사라지는 발광 포자(2스테이지 공중 포자)
            private void DrawMotes(uint _seed, int _node, int _bx, int _by, float _lt, int _tier)
            {
                int count = MoteCountByTier[_tier];
                for (int j = 0; j < count; j++)
                {
                    float r0 = NGPlusMyceliumNetwork.Hash01(_seed, 4000 + _node, j);
                    float r1 = NGPlusMyceliumNetwork.Hash01(_seed, 5000 + _node, j);
                    float r2 = NGPlusMyceliumNetwork.Hash01(_seed, 6000 + _node, j);
                    float delay = 0.05f + 0.12f * r2;
                    float age = _lt - delay;
                    float life = MoteLife * (0.75f + 0.25f * r1);
                    if (age < 0f || age >= life) continue;

                    float phase = r0 * 6.2831853f;
                    int x = _bx + Mathf.RoundToInt((r0 - 0.5f) * 18f + Mathf.Sin(age * 5f + phase) * 3f);
                    int y = _by + Mathf.RoundToInt(10f + age * (16f + 14f * r1));

                    // 끝은 어두운 색으로 식지 않고 옅어지며 깜빡여 사라진다.
                    float u = age / life;
                    float twinkle = 0.5f + 0.5f * Mathf.Sin(age * 15f + phase);
                    if (0.7f <= u && twinkle < 0.5f) continue;
                    Color32 color = u < 0.7f ? Tone(_tier, 2, 0.3f + 0.7f * twinkle)
                        : Tone(_tier, 2, 0.05f);

                    airPainter.Dot(x, y, color);
                }
            }

            private void OnDisable()
            {
                CompleteDeferred();
            }

            private void OnDestroy()
            {
                if (null != groundMesh) DestroyImmediateOrNot(groundMesh);
                if (null != airMesh) DestroyImmediateOrNot(airMesh);
                if (driver == this) driver = null;
            }

            private static void DestroyImmediateOrNot(UnityEngine.Object _object)
            {
                if (Application.isPlaying) Destroy(_object);
                else DestroyImmediate(_object);
            }
        }
    }
}
