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
    ///     아치를 그렸다 파고들고(줄기와 오른쪽 아래 그림자 사이로 땅이 보인다), 부모 쪽은 윗면 하이라이트가 있는 2px로 굵다.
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

            // 균사 본줄기 모양(픽셀). 부모에서 자식까지 한쪽으로 휜 완만한 곡선에 잔물결을 얹는다(곧은 꺾은선의 번개 같은 느낌을 피한다).
            private const float BendRatio = 0.16f;
            private const float BendMin = 3f;
            private const float BendMax = 12f;
            private const float RippleMax = 1.3f;
            private const int KnotRadiusX = 4;
            private const int KnotRadiusY = 2;

            // 입체감(아이소메트릭): 본줄기는 군데군데 땅 위로 들떠 아치를 그렸다가 다시 땅으로 파고든다(나무뿌리처럼).
            // 줄기는 들뜬 높이만큼 위에 그리고, 그림자는 땅 자리에서 오른쪽 아래로 한 칸 비켜 깐다 - 들뜬 곳은 줄기와 그림자 사이로 땅이 보인다.
            // 부모 쪽 굵은 부분은 윗면 하이라이트 한 줄을 더해 2px 굵기(밝은 윗면 + 기본색 몸통)로, 자식 쪽으로 갈수록 1px로 가늘어진다.
            private const float ArchHeight = 2.4f;
            private const float ArchLength = 26f;
            private const float ThickPart = 0.5f;
            private const float ThickMinLength = 28f;

            // 잔가지: 본줄기 끝이 지나간 뒤 옆으로 돋아 자랐다가(끝이 늘어남), 잠깐 머문 뒤 끝부터 거둬들여 사라진다.
            // 일부는 중간에서 한 번 더 갈라진다. 뿌리 쪽은 본줄기 높이에서 시작해 끝으로 갈수록 땅으로 파고든다.
            private const float TwigSpacing = 11f;
            private const int TwigMaxPerLink = 11;
            private const float TwigLengthMin = 7f;
            private const float TwigLengthSpread = 9f;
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

            // 포자 분출
            private const float BurstGravity = 170f;
            private const float BurstDrag = 4f;
            private const float BurstLift = 6f;
            private const float MoteLife = 1.15f;
            // 터질 때 포자가 퍼져 나오는 수관 높이(밑동에서 px)
            private const int CanopyLift = 20;

            // 마지막 터짐 뒤 입자·균사가 다 사라질 때까지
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

            // 그리는 순서 = 종류 번호 순서(그림자 → 잔가지 → 본줄기 몸통 → 윗면 하이라이트 → 매듭). 같은 칸이면 뒤에 그린 것이 보인다.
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
                // 부모 쪽이 굵은(윗면 하이라이트가 있는) 균사인지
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
            // 본줄기 픽셀을 먼저 이어서 담고(자라는 끝을 찾을 수 있게), 윗면 하이라이트·그림자·잔가지·매듭을 뒤에 담는다.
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
                    float side = NGPlusMyceliumNetwork.Hash01(seed, i, 1) < 0.5f ? -1f : 1f;
                    float bend = side * Mathf.Clamp(length * BendRatio, BendMin, BendMax) * (0.6f + 0.4f * NGPlusMyceliumNetwork.Hash01(seed, i, 2));
                    float ripple = RippleMax * NGPlusMyceliumNetwork.Hash01(seed, i, 3);
                    float waves = 1.5f + length / 40f;
                    float phase = NGPlusMyceliumNetwork.Hash01(seed, i, 4) * 6.2831853f;
                    int samples = Mathf.Clamp(Mathf.CeilToInt(length / 3f), 2, 120);

                    int count = 0;
                    int prevX = ax;
                    int prevY = ay;
                    for (int s = 1; s <= samples; s++)
                    {
                        float f = s / (float)samples;
                        // 양끝은 곧게(밑동에서 곧장 빠져나와 곧장 닿는다), 가운데가 가장 많이 휜다.
                        float envelope = Mathf.Sin(f * Mathf.PI);
                        float offset = bend * envelope + ripple * envelope * Mathf.Sin(f * waves * 6.2831853f + phase);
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

                    // 윗면 하이라이트(부모 쪽 굵은 부분만, 끝은 들쭉날쭉하게 가늘어진다)와 그림자(땅 자리에서 오른쪽 아래로 한 칸)
                    for (int k = 0; k < threadCount; k++)
                    {
                        int p = threadStart + k;
                        float f = _slot.along[p] / 255f;
                        if (_slot.thick[i] && f < ThickPart * (0.8f + 0.4f * NGPlusMyceliumNetwork.Hash01(seed, i, 2000 + k)))
                        {
                            AddPixel(_slot, _slot.px[p], _slot.py[p] + 1, _slot.appear[p], _slot.vanish[p], i, KindHighlight, f, _slot.lift[p]);
                        }
                        AddPixel(_slot, _slot.px[p] + 1, _slot.py[p] - _slot.lift[p] - 1, _slot.appear[p], _slot.vanish[p], i, KindShadow, f, 0);
                    }

                    // 잔가지: 본줄기를 따라 고르게(조금씩 어긋나게) 양옆으로 번갈아 돋는다.
                    if (6 < threadCount)
                    {
                        int twigCount = Mathf.Clamp(Mathf.RoundToInt(length / TwigSpacing), 1, TwigMaxPerLink);
                        float firstSide = NGPlusMyceliumNetwork.Hash01(seed, i, 6) < 0.5f ? -1f : 1f;
                        for (int r = 0; r < twigCount; r++)
                        {
                            float f = 0.1f + 0.82f * (r + 0.25f + 0.5f * NGPlusMyceliumNetwork.Hash01(seed, i, 40 + r)) / twigCount;
                            int anchor = threadStart + Mathf.Clamp(Mathf.RoundToInt(f * (threadCount - 1)), 0, threadCount - 1);
                            float sideSign = (0 == (r & 1)) ? firstSide : -firstSide;
                            float angle = (30f + 25f * NGPlusMyceliumNetwork.Hash01(seed, i, 50 + r)) * Mathf.Deg2Rad * sideSign;
                            float cos = Mathf.Cos(angle);
                            float sin = Mathf.Sin(angle);
                            float twigLength = TwigLengthMin + TwigLengthSpread * NGPlusMyceliumNetwork.Hash01(seed, i, 60 + r);
                            AddTwig(_slot, i, anchor, tx * cos - ty * sin, tx * sin + ty * cos, twigLength, 100 + r * 8, true);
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
                    AddPixel(_slot, _slot.px[p] + 1, _slot.py[p] - _slot.lift[p] - 1, _slot.appear[p], _slot.vanish[p], _link, KindShadow, _slot.along[p] / 255f, 0);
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
            // 종류 번호 순서대로 나눠 그린다(그림자 → 잔가지 → 본줄기 몸통 → 윗면 하이라이트 → 매듭, 같은 칸이면 뒤에 그린 것이 보인다).
            private void DrawThreads(Slot _slot, float _t)
            {
                int tier = _slot.tier;
                NGPlusMyceliumNetwork net = _slot.network;

                // 그림자는 어두운 색을 한 번 더 눌러 채도를 낮춘다(몸통보다 땅 그림자에 가깝게).
                Color32 shadow = Tone(tier, 0, 0f);
                shadow.r = (byte)(shadow.r * 0.72f);
                shadow.g = (byte)(shadow.g * 0.72f);
                shadow.b = (byte)(shadow.b * 0.72f);
                Color32 dim = Tone(tier, 1, 0.04f);
                Color32 bodyThin = Tone(tier, 2, 0.16f);
                Color32 bodyThick = Tone(tier, 1, 0.12f);
                Color32 highlight = Tone(tier, 2, 0.32f);
                Color32 twigColor = Tone(tier, 1, 0.1f);
                Color32 twigFresh = Tone(tier, 2, 0.45f);
                Color32 knotColor = Tone(tier, 2, 0.28f);
                Color32 hot = Tone(tier, 3, 1f);
                byte thickAlong = (byte)(ThickPart * 255f);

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
                            // 사라지기 직전 한 번 어두워진다.
                            color = KindTwig == kind ? shadow : dim;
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
                                    color = Tone(tier, 2, 0.7f + (0.16f - 0.7f) * (age / TipLightTime));
                                }
                                else if (KindHighlight == kind)
                                {
                                    color = highlight;
                                }
                                else if (KindKnot == kind)
                                {
                                    color = knotColor;
                                }
                                else
                                {
                                    color = _slot.thick[link] && _slot.along[p] < thickAlong ? bodyThick : bodyThin;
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

                    DrawBurst(seed, i, bx, by + CanopyLift - (int)BurstLift, lt, tier);
                    DrawMotes(seed, i, bx, by + CanopyLift - 10, lt, tier);
                }
            }

            // 밑동에서 위로 뿜어 오르는 포자(항력 + 중력의 닫힌 식)
            private void DrawBurst(uint _seed, int _node, int _bx, int _by, float _lt, int _tier)
            {
                int count = BurstCountByTier[_tier];
                for (int j = 0; j < count; j++)
                {
                    float r0 = NGPlusMyceliumNetwork.Hash01(_seed, 1000 + _node, j);
                    float r1 = NGPlusMyceliumNetwork.Hash01(_seed, 2000 + _node, j);
                    float r2 = NGPlusMyceliumNetwork.Hash01(_seed, 3000 + _node, j);
                    float life = 0.42f + 0.38f * r2;
                    if (_lt >= life) continue;

                    float angle = (90f + (r0 - 0.5f) * 120f) * Mathf.Deg2Rad;
                    float speed = 70f + 120f * r1;
                    float e = (1f - Mathf.Exp(-BurstDrag * _lt)) / BurstDrag;
                    int x = _bx + Mathf.RoundToInt(Mathf.Cos(angle) * speed * e);
                    int y = _by + Mathf.RoundToInt(BurstLift + Mathf.Sin(angle) * speed * e - 0.5f * BurstGravity * _lt * _lt);

                    float u = _lt / life;
                    Color32 color = u < 0.15f ? Tone(_tier, 3, 1f)
                        : u < 0.4f ? Tone(_tier, 2, 0.6f)
                        : u < 0.75f ? Tone(_tier, 1, 0.2f)
                        : Tone(_tier, 0, 0f);

                    int shape = (0 == (j & 3) && u < 0.3f) ? PixelPainter.ShapePlus : PixelPainter.ShapeDot;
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

                    float u = age / life;
                    float twinkle = 0.5f + 0.5f * Mathf.Sin(age * 15f + phase);
                    Color32 color = u < 0.7f ? Tone(_tier, 2, 0.3f + 0.7f * twinkle)
                        : u < 0.88f ? Tone(_tier, 1, 0.2f)
                        : Tone(_tier, 0, 0f);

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
