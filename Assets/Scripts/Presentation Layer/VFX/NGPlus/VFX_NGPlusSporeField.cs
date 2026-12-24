using UnityEngine;
using UnityEngine.Rendering;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// [새 게임+ 전용] 2스테이지 전리품(몽글 씨앗+/꽃+/나무+) 연출. 포자 대폭발에서 날아간 포자가 바닥에 내려앉아 몽글포자 장판이 된다.
    ///
    /// 폭발은 부르는 쪽이 같은 순간 재생하는 본편 포자 대폭발(InDungeonVFXManager.PlaySporeBigExplosionVFX)이 맡는다. 여기서는 구름을 그리지 않는다.
    ///
    /// 흐름(발동 순간 0초)
    ///  1. 모이기(0 ~ BurstDelay): 포자 대폭발이 포자를 빨아들인다. 여기서는 아무것도 그리지 않는다.
    ///  2. 터지기(BurstDelay): 들쭉날쭉한 하얀 섬광이 몇 프레임 번쩍이고 색 불티가 튄다. 포자는 한순간 멈칫했다가 뒤늦게 튕겨 나가고, 카메라가 위로 튕긴다.
    ///     솟구치기: 폭발에서 튀어나온 포자가 사방으로 곧게 장판 넓이만큼 퍼져, 저마다 다른 높이에 떠서 반짝인다.
    ///  3. 쏟아지기(HangTime 뒤): 가운데부터 바깥으로 하얗게 번쩍인 순서대로 한꺼번에 내리꽂힌다. 꽂힌 자리에서 부스러기가 튀고 바로 몽글포자가 돋아 장판이 된다.
    ///  4. 장판: 지속 피해 간격(TickPeriod)마다 물결이 가운데서 바깥으로 지나가며 포자가 부풀고, 몇 알이 떠올라 깜빡이다 사라진다.
    ///  5. 끝: 지속 시간이 다하면 포자가 저마다 오그라들며 사라진다.
    ///
    /// 겹친 장판: 포자는 월드 칸마다 하나만 돋는다. 이미 포자가 있는 칸에 새 장판이 깔리면 그 포자의 수명만 늘어나
    ///     여러 장판이 겹쳐도 두 번 그려지거나 진해지지 않고 하나로 이어져 보인다.
    /// 물: 물 칸에는 포자가 돋지 않는다.
    /// 층: 장판은 바닥(ShockWave 레이어, 나무·캐릭터 뒤), 날아다니는 포자는 공중(FlyingItem 레이어, 포자 대폭발의 연막 앞, 잔 알갱이 뒤).
    /// 색: 포자 대폭발 단계 색과 같다(I 초록 / II 연보라 / III 금). 바닥 장판만 3·4스테이지에서 숲 분위기에 맞는 색을 곱한다(StarrootTintBytes·MagmaTintBytes, 운반 상자와 같은 방식).
    ///
    /// 성능: 메쉬는 발동할 때 한 번만 채우고, 움직임은 전부 셰이더가 시각만으로 계산한다. 재생 중 매 프레임 하는 일은 시각 값 넘기기뿐이고
    /// 드로우 콜은 장판 1 + 날아다니는 포자 1로 고정이다. 할당은 처음 만들 때만 한다. 드라이버는 새 게임+에서 Prepare를 부를 때만 만든다.
    /// </summary>
    public static class VFX_NGPlusSporeField
    {
        /// <summary>발동에서 터지는 순간까지(초). 포자 대폭발과 같다.</summary>
        public const float BurstDelay = 0.2f;
        /// <summary>함께 재생하는 포자 대폭발의 그림 범위 배율. 부르는 쪽이 폭발 반지름에 곱해 넘긴다(피해 범위와는 따로다).</summary>
        public const float BurstRangeScale = 1.15f;
        /// <summary>장판이 물결치는 간격(초) = 지속 피해 간격.</summary>
        public const float TickPeriod = NGPlusTuning.SporeFieldTickPeriod;
        /// <summary>터진 뒤 첫 물결이 가운데서 출발하기까지(초). 포자가 꽂혀 장판이 깔리는 때다.</summary>
        public const float FirstTickDelay = 0.8f;
        /// <summary>물결이 가운데서 가장자리까지 가는 시간(초). 피해도 물결이 닿는 순간 들어간다.</summary>
        public const float WaveTime = 0.26f;

        private static Driver driver;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            driver = null;
        }

        /// <summary>드라이버를 미리 만들고 바닥 장판의 색을 숲에 맞춘다(숲 입장 때). 씬이 내려가면 함께 사라진다. 재질이 없으면 아무것도 하지 않는다.</summary>
        public static void Prepare(Material _material, MapType _mapType)
        {
            if (null == _material) return;

            if (null == driver) driver = CreateDriver();
            driver.SetMaterial(_material);
            driver.SetGroundMap(_mapType);
        }

        /// <summary>
        /// 퍼지는 포자와 장판을 재생한다. 반지름은 장판 타원의 가로 반지름(월드), _duration은 장판이 깔린 뒤 남는 시간(초).
        /// _ground를 넘기면 물 칸에는 포자가 돋지 않는다.
        /// </summary>
        public static void Play(Vector3 _center, float _fieldRadius, float _duration, int _tier, uint _seed, ITilemapDataProvider _ground)
        {
            if (null == driver) return;

            driver.Play(_center, _fieldRadius, _duration, _tier, _seed, _ground, Time.time);
        }

        /// <summary>재생 중인 것을 모두 지운다(던전 정리).</summary>
        public static void StopAll()
        {
            if (null != driver) driver.StopAll();
        }

#if UNITY_EDITOR
        // 편집 모드 확인용(임시 씬 렌더). 시각을 직접 넘긴다.
        public static void PreviewPlay(Vector3 _center, float _fieldRadius, float _duration, int _tier, uint _seed, float _now)
        {
            driver.Play(_center, _fieldRadius, _duration, _tier, _seed, null, _now);
        }

        public static void PreviewDraw(float _now)
        {
            if (null != driver) driver.Draw(_now);
        }

        public static void PreviewDestroy()
        {
            if (null != driver) Object.DestroyImmediate(driver.gameObject);
            driver = null;
        }
#endif

        private static Driver CreateDriver()
        {
            Driver created = new GameObject("[NGPlus] SporeField").AddComponent<Driver>();
            created.Init();
            return created;
        }

        private sealed class Driver : MonoBehaviour
        {
            private const float PixelsPerUnit = 32f;
            private const float IsoSquash = 0.5f;

            private const string GroundSortingLayer = "ShockWave";
            private const int GroundSortingOrder = -1;
            private const string AirSortingLayer = "FlyingItem";
            private const int AirSortingOrder = 10;

            // 조각 종류(셰이더 NGPlusSporeField와 같아야 한다)
            private const int KindPuff = 0;
            private const int KindSpeck = 1;
            private const int KindMote = 2;
            private const int KindGrain = 3;
            private const int KindChip = 4;
            private const int KindMat = 5;
            private const int KindFlare = 6;
            private const int KindSpark = 7;

            private const int GroundCapacity = 8192;
            private const int AirCapacity = 8192;
            private const int CellTableSize = 16384;

            // // 장판
            // 포자 송이가 하나씩 돋는 칸과 가루가 흩어지는 칸(px). 칸 안에서 자리를 흩뜨린다.
            private const int ClusterWidth = 25;
            private const int ClusterHeight = 14;
            private const int SpeckWidth = 10;
            private const int SpeckHeight = 7;
            private const int MaxBalls = 7;
            // 칸 번호표에서 송이의 알(0~6), 떠오르는 포자(7), 깔개(8), 가루(9)를 가르는 번호
            private const int SlotMote = 7;
            private const int SlotMat = 8;
            private const int SlotSpeck = 9;

            // // 퍼지는 포자
            // 터진 뒤 가운데 포자가 꽂히기까지의 시간과, 가장자리로 갈수록 늦어지는 시간(초)
            private const float HangTime = 0.6f;
            private const float PourTime = 0.16f;
            // 부스러기의 중력(px/초^2). 셰이더의 CHIP_GRAVITY와 같아야 한다.
            private const float ChipGravity = 420f;
            // 장판이 될 알갱이는 2x2로 굵게 떨어진다(0 점, 1 +, 2 x, 3 2x2)
            private const int BigGrainShape = 3;

            private const int GrainsPerPlume = 32;
            private static readonly int[] PlumeCountByTier = { 5, 5, 6, 7 };
            private static readonly int[] SparkleCountByTier = { 24, 24, 30, 40 };
            // 터지는 순간 카메라 흔들림(세기, 초). 옵션의 흔들림 비율은 CameraMoveController가 곱한다.
            private static readonly float[] ShakeByTier = { 5f, 5f, 6f, 7.5f };
            private const float ShakeTime = 0.36f;
            // 포자가 쏟아져 꽂히는 순간의 두 번째 흔들림(첫 흔들림에 대한 비율, 초)
            private const float PourShakeRatio = 0.48f;
            // 터지는 순간 카메라가 위로 튕기는 거리(월드)와 돌아오는 시간(초)
            private static readonly float[] KickByTier = { 0.12f, 0.12f, 0.15f, 0.2f };
            private const float KickTime = 0.2f;
            // 섬광의 살과 색 불티의 수
            private static readonly int[] FlareCountByTier = { 15, 15, 17, 20 };
            private static readonly int[] SparkCountByTier = { 45, 45, 55, 70 };
            private const float PourShakeTime = 0.2f;
            // 송이 하나의 알 수(최소)와 송이를 비울 수 있는 칸의 비율(IsEmptyCell)
            private static readonly int[] ClusterBallsByTier = { 3, 3, 4, 4 };
            private static readonly float[] EmptyByTier = { 0.4f, 0.4f, 0.25f, 0.15f };

            // 단계별 색(sRGB): 깊은 / 기본 / 밝은. 포자 대폭발(VFX_SporeBigExplosion)과 같은 값.
            private static readonly byte[] TierColorBytes =
            {
                143, 217, 138, 196, 247, 189, 244, 255, 240,
                143, 217, 138, 196, 247, 189, 244, 255, 240,
                201, 184, 242, 228, 218, 251, 248, 244, 255,
                240, 207, 131, 255, 233, 180, 255, 251, 238,
            };

            // 3·4스테이지에서 바닥 장판에 곱하는 단계별 색(sRGB). OffroadVehicleObj가 운반 상자의 SpriteRenderer.color를 바꾸는 것과 같은 방식이다.
            // 단계 색이 서로 달라 한 값으로는 맞지 않는다(금색에 운반 상자의 푸른색을 곱하면 회색으로 죽는다).
            // 별뿌리 숲: 푸른 버섯빛 청록 / 운반 상자와 같은 푸른 보라 / 은은한 별빛 금색
            private static readonly byte[] StarrootTintBytes = { 128, 176, 214, 128, 176, 214, 144, 157, 224, 228, 208, 190 };
            // 용암 숲: 이끼빛 / 재 섞인 자주 / 꿀빛. 금색이 붉어지면 용암 나무의 위험 표시(선명한 주황)와 헷갈리므로 노란 쪽에 둔다.
            private static readonly byte[] MagmaTintBytes = { 196, 168, 142, 196, 168, 142, 186, 136, 156, 206, 170, 128 };

            // 단계별 불티 강조색 둘(sRGB): 노랑·민트 / 분홍·하늘 / 주황·산호
            private static readonly byte[] PopColorBytes =
            {
                255, 240, 115, 115, 255, 220,
                255, 240, 115, 115, 255, 220,
                255, 150, 230, 150, 210, 255,
                255, 165, 80, 255, 120, 150,
            };

            private static readonly int NowID = Shader.PropertyToID("_Now");
            private static readonly int TickPeriodID = Shader.PropertyToID("_TickPeriod");
            private static readonly int ColDeepID = Shader.PropertyToID("_ColDeep");
            private static readonly int ColBaseID = Shader.PropertyToID("_ColBase");
            private static readonly int ColHotID = Shader.PropertyToID("_ColHot");
            private static readonly int ColPopAID = Shader.PropertyToID("_ColPopA");
            private static readonly int ColPopBID = Shader.PropertyToID("_ColPopB");

            private struct Element
            {
                public float x;        // 목표 자리(px)
                public float y;
                public float kind;
                public float seed;
                public float birth;
                public float death;
                public float originX;  // 출발점(목표 기준 px)
                public float originY;
                public float size;
                public float tickStart;
                public float height;
                public float extra;
                public int cellKey;
            }

            private struct Vertex
            {
                public Vector3 position;
                public Vector4 a;
                public Vector4 b;
                public Vector4 c;
            }

            private static readonly VertexAttributeDescriptor[] VertexLayout =
            {
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 4),
            };

            // 조각 묶음 하나 = 메쉬 하나 = 드로우 콜 하나
            private sealed class Layer
            {
                public Element[] elements;
                public int count;
                public Vertex[] vertices;
                public int[] sortKeys;
                public int[] order;
                public Mesh mesh;
                public MeshRenderer renderer;
                public float lastDeath;
            }

            private Layer ground;
            private Layer air;
            // 칸 → 포자 번호(열린 주소 해시). 발동할 때마다 다시 채운다.
            private readonly int[] cellKeys = new int[CellTableSize];
            private readonly int[] cellValues = new int[CellTableSize];

            private MaterialPropertyBlock block;
            // 바닥 장판은 숲에 맞춘 색을 곱해 따로 넘긴다.
            private MaterialPropertyBlock groundBlock;
            private byte[] groundTintBytes;
            private int currentTier = -1;
            private bool bActive;
            // 다음 터지는 시각과 그때의 흔들림 세기(없으면 음수)
            private float shakeAt = -1f;
            private float shakeIntensity;
            private float pourShakeAt = -1f;
            private uint rng;

            public void Init()
            {
                if (null != ground) return;

                block = new MaterialPropertyBlock();
                groundBlock = new MaterialPropertyBlock();
                ground = CreateLayer("Ground", GroundSortingLayer, GroundSortingOrder, GroundCapacity);
                air = CreateLayer("Air", AirSortingLayer, AirSortingOrder, AirCapacity);
            }

            private Layer CreateLayer(string _name, string _sortingLayer, int _sortingOrder, int _capacity)
            {
                GameObject go = new GameObject(_name);
                go.transform.SetParent(transform, false);

                Layer layer = new Layer
                {
                    elements = new Element[_capacity],
                    vertices = new Vertex[_capacity * 4],
                    sortKeys = new int[_capacity],
                    order = new int[_capacity],
                    mesh = new Mesh { name = "NGPlusSporeField_" + _name },
                    renderer = go.AddComponent<MeshRenderer>(),
                };

                int[] indices = new int[_capacity * 6];
                for (int i = 0; i < _capacity; i++)
                {
                    int v = i * 4;
                    int t = i * 6;
                    indices[t] = v;
                    indices[t + 1] = v + 1;
                    indices[t + 2] = v + 2;
                    indices[t + 3] = v;
                    indices[t + 4] = v + 2;
                    indices[t + 5] = v + 3;
                }

                layer.mesh.MarkDynamic();
                layer.mesh.SetVertexBufferParams(_capacity * 4, VertexLayout);
                layer.mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt32);
                layer.mesh.SetIndexBufferData(indices, 0, 0, indices.Length, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
                layer.mesh.subMeshCount = 1;

                go.AddComponent<MeshFilter>().sharedMesh = layer.mesh;
                layer.renderer.shadowCastingMode = ShadowCastingMode.Off;
                layer.renderer.receiveShadows = false;
                layer.renderer.lightProbeUsage = LightProbeUsage.Off;
                layer.renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                layer.renderer.sortingLayerName = _sortingLayer;
                layer.renderer.sortingOrder = _sortingOrder;
                layer.renderer.enabled = false;
                return layer;
            }

            private void OnDestroy()
            {
                if (null != ground) DestroyMesh(ground.mesh);
                if (null != air) DestroyMesh(air.mesh);
            }

            private static void DestroyMesh(Mesh _mesh)
            {
                if (true == Application.isPlaying) Destroy(_mesh);
                else DestroyImmediate(_mesh);
            }

            public void SetMaterial(Material _material)
            {
                if (ground.renderer.sharedMaterial != _material) ground.renderer.sharedMaterial = _material;
                if (air.renderer.sharedMaterial != _material) air.renderer.sharedMaterial = _material;
            }

            public void SetGroundMap(MapType _mapType)
            {
                groundTintBytes = (MapType.StarrootForest == _mapType) ? StarrootTintBytes : (MapType.MagmaForest == _mapType) ? MagmaTintBytes : null;
                if (0 < currentTier) ApplyGroundColors();
            }

            public void StopAll()
            {
                ground.count = 0;
                air.count = 0;
                ground.renderer.enabled = false;
                air.renderer.enabled = false;
                bActive = false;
                shakeAt = -1f;
                pourShakeAt = -1f;
            }

            private void LateUpdate()
            {
                if (false == bActive) return;

                if (0f <= shakeAt && shakeAt <= Time.time)
                {
                    shakeAt = -1f;
                    CameraMoveController.Instance?.ShakeCameraIfStronger(shakeIntensity, ShakeTime);
                    CameraMoveController.Instance?.ShakeCameraKick(Vector3.up, KickByTier[currentTier], KickTime, 0f, 0f);
                }
                if (0f <= pourShakeAt && pourShakeAt <= Time.time)
                {
                    pourShakeAt = -1f;
                    CameraMoveController.Instance?.ShakeCameraIfStronger(shakeIntensity * PourShakeRatio, PourShakeTime);
                }
                Draw(Time.time);
            }

            /// <summary>시각만 넘긴다. 남은 것이 없으면 렌더러를 끈다.</summary>
            public void Draw(float _now)
            {
                bool bGround = 0 < ground.count && _now < ground.lastDeath;
                bool bAir = 0 < air.count && _now < air.lastDeath;
                if (ground.renderer.enabled != bGround) ground.renderer.enabled = bGround;
                if (air.renderer.enabled != bAir) air.renderer.enabled = bAir;
                bActive = bGround || bAir;
                if (false == bActive) return;

                if (bGround)
                {
                    groundBlock.SetFloat(NowID, _now);
                    ground.renderer.SetPropertyBlock(groundBlock);
                }
                if (bAir)
                {
                    block.SetFloat(NowID, _now);
                    air.renderer.SetPropertyBlock(block);
                }
            }

            public void Play(Vector3 _center, float _fieldRadius, float _duration, int _tier, uint _seed, ITilemapDataProvider _ground, float _now)
            {
                int tier = Mathf.Clamp(_tier, 1, 3);
                ApplyTier(tier);
                rng = (0u == _seed) ? 0x9E3779B9u : _seed;

                float cx = Mathf.Round(_center.x * PixelsPerUnit);
                float cy = Mathf.Round(_center.y * PixelsPerUnit);
                float burst = _now + BurstDelay;

                RemoveExpired(ground, _now);
                RemoveExpired(air, _now);

                // 화면 밖에서 터진 것은 흔들지 않는다. 앞 폭발의 흔들림을 기다리는 중이면 그대로 둔다(잇따라 터져도 흔들림이 밀려나지 않게).
                if (true == PixelVfxCulling.IsVisible(_center, new Vector3(_fieldRadius * 2f, _fieldRadius * 2f * IsoSquash, PixelVfxCulling.BoundsDepth)))
                {
                    shakeIntensity = ShakeByTier[tier];
                    if (shakeAt <= _now) shakeAt = burst;
                    if (pourShakeAt <= _now) pourShakeAt = burst + HangTime + 0.4f * PourTime;
                }
                AddField(cx, cy, _fieldRadius * PixelsPerUnit, tier, burst, burst + HangTime + _duration, _ground);

                Upload(ground, true);
                Upload(air, false);
                bActive = true;
                Draw(_now);
            }

            private void ApplyTier(int _tier)
            {
                if (currentTier == _tier) return;

                currentTier = _tier;
                block.SetFloat(TickPeriodID, TickPeriod);
                block.SetColor(ColDeepID, TierColor(_tier, 0));
                block.SetColor(ColBaseID, TierColor(_tier, 1));
                block.SetColor(ColHotID, TierColor(_tier, 2));
                block.SetColor(ColPopAID, PopColor(_tier, 0));
                block.SetColor(ColPopBID, PopColor(_tier, 1));
                ApplyGroundColors();
            }

            private void ApplyGroundColors()
            {
                groundBlock.SetFloat(TickPeriodID, TickPeriod);
                groundBlock.SetColor(ColDeepID, Tinted(TierColor(currentTier, 0)));
                groundBlock.SetColor(ColBaseID, Tinted(TierColor(currentTier, 1)));
                groundBlock.SetColor(ColHotID, Tinted(TierColor(currentTier, 2)));
            }

            // SpriteRenderer.color와 같은 곱하기(선형 공간에서 곱한다). 1·2스테이지는 단계 색 그대로다.
            private Color Tinted(Color _color)
            {
                if (null == groundTintBytes) return _color;

                int i = currentTier * 3;
                Color tint = new Color32(groundTintBytes[i], groundTintBytes[i + 1], groundTintBytes[i + 2], 255);
                return (_color.linear * tint.linear).gamma;
            }

            private static Color PopColor(int _tier, int _index)
            {
                int i = (_tier * 2 + _index) * 3;
                return new Color32(PopColorBytes[i], PopColorBytes[i + 1], PopColorBytes[i + 2], 255);
            }

            private static Color TierColor(int _tier, int _tone)
            {
                int i = (_tier * 3 + _tone) * 3;
                return new Color32(TierColorBytes[i], TierColorBytes[i + 1], TierColorBytes[i + 2], 255);
            }

            // // 퍼지는 포자

            // 터지는 순간의 섬광과 불티
            private void AddPop(in FieldArea _area, int _tier)
            {
                float y = _area.cy + 16f;
                float reach = _area.radiusX;

                // 살 길이가 저마다 달라 들쭉날쭉한 별이 된다. 긴 살은 드물다.
                int flares = FlareCountByTier[_tier];
                for (int i = 0; i < flares; i++)
                {
                    float a = (i + Range(-0.45f, 0.45f)) * Mathf.PI * 2f / flares;
                    float roll = Next01();
                    float length = reach * Mathf.Lerp(0.28f, 0.95f, roll * roll);
                    Add(air, new Element
                    {
                        x = _area.cx, y = y, kind = KindFlare, seed = Next01(), birth = _area.burst, death = _area.burst + Range(0.07f, 0.13f),
                        originX = Mathf.Cos(a) * length, originY = Mathf.Sin(a) * length * 0.8f, size = Range(3f, 6f),
                    });
                }

                int sparks = SparkCountByTier[_tier];
                for (int i = 0; i < sparks; i++)
                {
                    float a = Next01() * Mathf.PI * 2f;
                    float length = reach * Range(0.55f, 1.25f);
                    float birth = _area.burst + 0.05f + Range(0f, 0.05f);
                    float pick = Next01();
                    Add(air, new Element
                    {
                        x = _area.cx, y = y, kind = KindSpark, seed = Next01(), birth = birth, death = birth + Range(0.35f, 0.85f),
                        originX = Mathf.Cos(a) * length, originY = Mathf.Sin(a) * length * 0.7f, size = Range(6f, 12f), tickStart = Range(20f, 110f),
                        height = (Next01() < 0.6f) ? 2f : 1f, extra = (pick < 0.5f) ? 1f : (pick < 0.88f) ? 2f : 0f,
                    });
                }
            }

            private void AddSpread(in FieldArea _area, int _tier)
            {
                // 포자가 뭉쳐 던져지는 방향들. 간격과 거리가 제각각이라 고리처럼 고르게 퍼지지 않는다.
                int plumes = PlumeCountByTier[_tier];
                float angle = Next01() * Mathf.PI * 2f;
                for (int i = 0; i < plumes; i++)
                {
                    angle += Mathf.PI * 2f / plumes * Range(0.55f, 1.45f);
                    float reach = Range(0.45f, 0.95f);
                    float height = Range(34f, 74f);
                    for (int k = 0; k < GrainsPerPlume; k++)
                    {
                        float a = angle + Gauss(0.34f);
                        float r = Mathf.Clamp(reach * (1f + Gauss(0.28f)), 0.05f, 1.05f);
                        AddGrain(_area, Mathf.Cos(a) * _area.radiusX * r, Mathf.Sin(a) * _area.radiusY * r, height * (1f + Gauss(0.25f)), 0, (Next01() < 0.15f) ? 2 : 0);
                    }
                }

                // 별 모양으로 반짝이는 포자
                int sparkles = SparkleCountByTier[_tier];
                for (int i = 0; i < sparkles; i++)
                {
                    float a = Next01() * Mathf.PI * 2f;
                    float r = Range(0.1f, 1f);
                    AddGrain(_area, Mathf.Cos(a) * _area.radiusX * r, Mathf.Sin(a) * _area.radiusY * r, Range(30f, 95f), (Next01() < 0.5f) ? 1 : 2, 0);
                }
            }

            // 포자 하나를 띄운다. _dx·_dy는 꽂히는 자리(가운데 기준 px). 꽂히는 시각을 돌려준다. 물에 떨어질 포자는 띄우지 않는다.
            private float AddGrain(in FieldArea _area, float _dx, float _dy, float _height, int _shape, int _chips)
            {
                float x = _area.cx + _dx;
                float y = _area.cy + _dy;
                float landed = _area.burst + HangTime + PourTime * _area.Distance(x, y) + Range(-0.05f, 0.07f);
                if (true == _area.IsWater(x, y)) return landed;

                Add(air, new Element
                {
                    x = _area.cx, y = _area.cy, kind = KindGrain, seed = Next01(), birth = _area.burst + Range(0f, 0.012f), death = landed,
                    originX = _dx, originY = _dy, size = Range(4f, 7f), tickStart = Mathf.Max(18f, _height), height = Range(1.5f, 4f), extra = _shape + ((Next01() < 0.45f) ? 10f : 0f),
                });

                for (int i = 0; i < _chips; i++)
                {
                    float up = Range(45f, 95f);
                    Add(air, new Element
                    {
                        x = x, y = y, kind = KindChip, seed = Next01(), birth = landed, death = landed + 2f * up / ChipGravity,
                        originX = Range(-42f, 42f), originY = up, size = Range(-14f, 14f),
                    });
                }
                return landed;
            }

            // // 장판

            private void AddField(float _cx, float _cy, float _radius, int _tier, float _burst, float _end, ITilemapDataProvider _groundTiles)
            {
                RebuildCellTable();

                FieldArea area;
                area.cx = _cx;
                area.cy = _cy;
                area.radiusX = _radius;
                area.radiusY = _radius * IsoSquash;
                area.burst = _burst;
                area.end = _end;
                area.tiles = _groundTiles;

                AddPop(area, _tier);
                AddSpread(area, _tier);
                AddSpecks(area);
                AddClusters(area, _tier);
            }

            private struct FieldArea
            {
                public float cx;
                public float cy;
                public float radiusX;
                public float radiusY;
                public float burst;
                public float end;
                public ITilemapDataProvider tiles;

                // 가운데 0 ~ 가장자리 1(등각 타원 기준)
                public float Distance(float _x, float _y)
                {
                    float nx = (_x - cx) / radiusX;
                    float ny = (_y - cy) / radiusY;
                    return Mathf.Sqrt(nx * nx + ny * ny);
                }

                public bool IsWater(float _x, float _y)
                {
                    return null != tiles && tiles.IsWaterTile(tiles.WorldToCell(new Vector3(_x / PixelsPerUnit, _y / PixelsPerUnit, 0f)));
                }

                // 가운데와 상하좌우 끝(세로는 눌린 타원) 중 하나라도 물이면 참
                public bool TouchesWater(float _x, float _y, float _size)
                {
                    float half = _size * IsoSquash;
                    return true == IsWater(_x, _y) || true == IsWater(_x - _size, _y) || true == IsWater(_x + _size, _y)
                        || true == IsWater(_x, _y - half) || true == IsWater(_x, _y + half);
                }
            }

            // 비우는 칸은 상하좌우 이웃보다 값이 작은 칸에서만 고른다(빈 칸이 붙어 구멍처럼 보이지 않는다).
            private static bool IsEmptyCell(int _x, int _y, float _ratio)
            {
                float value = Hash(_x, _y, 1);
                return value < _ratio
                    && value < Hash(_x - 1, _y, 1) && value < Hash(_x + 1, _y, 1)
                    && value < Hash(_x, _y - 1, 1) && value < Hash(_x, _y + 1, 1);
            }

            // 송이 사이에 흩어진 가루
            private void AddSpecks(in FieldArea _area)
            {
                int minX = Mathf.FloorToInt((_area.cx - _area.radiusX) / SpeckWidth);
                int maxX = Mathf.CeilToInt((_area.cx + _area.radiusX) / SpeckWidth);
                int minY = Mathf.FloorToInt((_area.cy - _area.radiusY) / SpeckHeight);
                int maxY = Mathf.CeilToInt((_area.cy + _area.radiusY) / SpeckHeight);
                for (int cellY = minY; cellY <= maxY; cellY++)
                {
                    for (int cellX = minX; cellX <= maxX; cellX++)
                    {
                        float pick = Hash(cellX, cellY, 13);
                        if (0.62f < pick) continue;

                        float x = Mathf.Floor((cellX + Hash(cellX, cellY, 11)) * SpeckWidth);
                        float y = Mathf.Floor((cellY + Hash(cellX, cellY, 12)) * SpeckHeight);
                        float distance = _area.Distance(x, y);
                        if (1f < distance || true == _area.IsWater(x, y)) continue;

                        // 일부는 날아온 알갱이가 그대로 바닥에 남고, 나머지는 같은 때에 바닥에서 돋는다.
                        int key = CellKey(cellX, cellY, SlotSpeck);
                        float landed = (FindCell(key) < 0 && Next01() < 0.4f) ? Throw(_area, x, y, 0, 0) : 0f;
                        Place(_area, key, distance, landed, new Element { x = x, y = y, kind = KindSpeck, seed = Hash(cellX, cellY, 14), size = (pick < 0.2f) ? 2f : 1f });
                    }
                }
            }

            // 포자 송이. 자리와 모양은 칸 번호로만 정한다(어느 장판이 깔아도 같은 칸에는 같은 송이가 돋는다).
            private void AddClusters(in FieldArea _area, int _tier)
            {
                int minX = Mathf.FloorToInt((_area.cx - _area.radiusX) / ClusterWidth) - 1;
                int maxX = Mathf.CeilToInt((_area.cx + _area.radiusX) / ClusterWidth);
                int minY = Mathf.FloorToInt((_area.cy - _area.radiusY) / ClusterHeight) - 1;
                int maxY = Mathf.CeilToInt((_area.cy + _area.radiusY) / ClusterHeight);
                for (int cellY = minY; cellY <= maxY; cellY++)
                {
                    for (int cellX = minX; cellX <= maxX; cellX++)
                    {
                        if (true == IsEmptyCell(cellX, cellY, EmptyByTier[_tier])) continue;

                        // 줄이 맞아 보이지 않게 한 줄 걸러 반 칸 어긋나게 놓고 칸 안에서 흩뜨린다.
                        float centerX = (cellX + 0.5f * (cellY & 1) + Hash(cellX, cellY, 2) * 0.8f) * ClusterWidth;
                        float centerY = (cellY + Hash(cellX, cellY, 3) * 0.8f) * ClusterHeight;
                        float centerDistance = _area.Distance(centerX, centerY);
                        float rich = Hash(cellX, cellY, 4);
                        int balls = Mathf.Min(MaxBalls, ClusterBallsByTier[_tier] + (int)(rich * rich * 4.99f));
                        // 가운데 알의 크기 단계: 3px ~ 9px
                        float mainLevel = (rich < 0.25f) ? 2f : (rich < 0.8f) ? 3f : 4f;
                        float turn = Hash(cellX, cellY, 5) * Mathf.PI * 2f;

                        // 이 송이의 첫 포자가 내려앉는 순간부터 하나씩 자란다. 이미 돋아 있는 송이와 가운데가 장판 밖인 송이에는 던지지 않는다.
                        float sprout = (centerDistance <= 1f && FindCell(CellKey(cellX, cellY, 0)) < 0) ? Throw(_area, centerX, centerY, BigGrainShape, 3) : 0f;

                        // 깔개는 넓어서 물가에서는 물에 닿지 않을 만큼 줄이고, 줄여도 닿으면 깔지 않는다.
                        float matSize = 9f + 2.4f * mainLevel;
                        if (true == _area.TouchesWater(centerX, centerY, matSize)) matSize *= 0.55f;
                        if (centerDistance <= 0.97f && false == _area.TouchesWater(centerX, centerY, matSize))
                        {
                            Place(_area, CellKey(cellX, cellY, SlotMat), centerDistance, sprout, new Element { x = Mathf.Floor(centerX), y = Mathf.Floor(centerY), kind = KindMat, seed = Hash(cellX, cellY, 6), size = matSize });
                        }

                        for (int k = 0; k < balls; k++)
                        {
                            float h = Hash(cellX, cellY, 20 + k);
                            float level = (0 == k) ? mainLevel : Mathf.Max(1f, mainLevel - 1f - ((h < 0.45f) ? 1f : 0f));
                            // 가운데 알에 딱 붙여 돌아가며 놓는다(바닥 위라 세로는 눌린다).
                            float angle = turn + k * 2.2f + h * 0.8f;
                            float gap = (0 == k) ? 0f : (mainLevel + level + 0.8f) * ((3 < k) ? 1.45f : 1f);
                            float x = Mathf.Floor(centerX + Mathf.Cos(angle) * gap);
                            float y = Mathf.Floor(centerY + Mathf.Sin(angle) * gap * 0.8f);
                            float distance = _area.Distance(x, y);
                            if (1f < distance || true == _area.IsWater(x, y)) continue;

                            float landed = (0f < sprout) ? sprout + k * 0.035f + 0.04f * h : 0f;
                            if (false == Place(_area, CellKey(cellX, cellY, k), distance, landed, new Element { x = x, y = y, kind = KindPuff, seed = h, size = level })) continue;

                            // 가운데 알은 박자마다 가끔 한 알씩 띄운다.
                            if (0 == k) Place(_area, CellKey(cellX, cellY, SlotMote), distance, landed, new Element { x = x, y = y, kind = KindMote, seed = h, size = 1f });
                        }
                    }
                }
            }

            // 장판 조각이 돋을 자리로 포자 하나를 띄우고 꽂히는 시각을 돌려준다.
            private float Throw(in FieldArea _area, float _x, float _y, int _shape, int _chips)
            {
                return AddGrain(_area, _x - _area.cx, _y - _area.cy, Range(26f, 80f), _shape, _chips);
            }

            // 장판 조각 하나를 _birth에 돋게 놓는다. 그 자리에 이미 있으면 수명만 늘리고 거짓을 돌려준다.
            private bool Place(in FieldArea _area, int _key, float _distance, float _birth, Element _element)
            {
                float leave = _area.end + Range(-0.15f, 0.45f);
                int existing = FindCell(_key);
                if (0 <= existing)
                {
                    if (ground.elements[existing].death < leave) ground.elements[existing].death = leave;
                    return false;
                }

                _element.birth = (0f < _birth) ? _birth : _area.burst + HangTime + PourTime * _distance + Range(-0.05f, 0.12f);
                _element.death = leave;
                _element.tickStart = _area.burst + FirstTickDelay + _distance * WaveTime + 0.14f * Hash(_key >> 4, 0, 31);
                _element.cellKey = _key;
                int index = Add(ground, _element);
                if (index < 0) return false;

                InsertCell(_key, index);
                return true;
            }

            // // 조각 묶음

            private int Add(Layer _layer, in Element _element)
            {
                if (_layer.elements.Length <= _layer.count) return -1;

                _layer.elements[_layer.count] = _element;
                return _layer.count++;
            }

            private static void RemoveExpired(Layer _layer, float _now)
            {
                int kept = 0;
                for (int i = 0; i < _layer.count; i++)
                {
                    if (_layer.elements[i].death <= _now) continue;
                    if (kept != i) _layer.elements[kept] = _layer.elements[i];
                    kept++;
                }
                _layer.count = kept;
            }

            // 뒤(위쪽)에 있는 조각부터 그리도록 순서를 정해 정점을 채운다.
            private void Upload(Layer _layer, bool _bGround)
            {
                int count = _layer.count;
                if (0 == count) return;

                float minX = float.MaxValue;
                float minY = float.MaxValue;
                float maxX = float.MinValue;
                float maxY = float.MinValue;
                _layer.lastDeath = 0f;
                for (int i = 0; i < count; i++)
                {
                    ref Element element = ref _layer.elements[i];
                    int rank = -(int)element.y * 4;
                    // 깔개는 맨 뒤
                    if (KindMat == (int)element.kind) rank -= 1 << 20;
                    // 섬광과 불티는 맨 앞
                    else if (KindFlare <= (int)element.kind) rank += 1 << 20;
                    _layer.sortKeys[i] = rank;
                    _layer.order[i] = i;
                    if (_layer.lastDeath < element.death) _layer.lastDeath = element.death;
                    if (element.x < minX) minX = element.x;
                    if (maxX < element.x) maxX = element.x;
                    if (element.y < minY) minY = element.y;
                    if (maxY < element.y) maxY = element.y;
                }
                System.Array.Sort(_layer.sortKeys, _layer.order, 0, count);

                Vertex[] vertices = _layer.vertices;
                for (int i = 0; i < count; i++)
                {
                    ref Element element = ref _layer.elements[_layer.order[i]];
                    Vertex vertex;
                    vertex.position = new Vector3(element.x / PixelsPerUnit, element.y / PixelsPerUnit, 0f);
                    vertex.a = new Vector4(-1f, -1f, element.kind, element.seed);
                    vertex.b = new Vector4(element.birth, element.death, element.originX, element.originY);
                    vertex.c = new Vector4(element.size, element.tickStart, element.height, element.extra);
                    int v = i * 4;
                    vertices[v] = vertex;
                    vertex.a.y = 1f;
                    vertices[v + 1] = vertex;
                    vertex.a.x = 1f;
                    vertices[v + 2] = vertex;
                    vertex.a.y = -1f;
                    vertices[v + 3] = vertex;
                }

                const MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
                _layer.mesh.SetVertexBufferData(vertices, 0, 0, count * 4, 0, flags);
                _layer.mesh.SetSubMesh(0, new SubMeshDescriptor(0, count * 6), flags);

                // 알갱이는 자리를 발사한 곳으로 적으므로, 장판 끝까지 날고 솟는 만큼 넉넉히 잡는다.
                float margin = _bGround ? 1f : 5f;
                Bounds bounds = new Bounds();
                bounds.SetMinMax(new Vector3(minX / PixelsPerUnit - margin, minY / PixelsPerUnit - margin, -5f), new Vector3(maxX / PixelsPerUnit + margin, maxY / PixelsPerUnit + margin, 5f));
                _layer.mesh.bounds = bounds;
            }

            // // 칸 표

            private void RebuildCellTable()
            {
                System.Array.Clear(cellKeys, 0, CellTableSize);
                for (int i = 0; i < ground.count; i++)
                {
                    if (0 != ground.elements[i].cellKey) InsertCell(ground.elements[i].cellKey, i);
                }
            }

            private static int CellKey(int _x, int _y, int _slot)
            {
                // 칸 번호는 13비트씩(±4096칸), 0은 빈 칸 표시로 쓴다.
                return (((_x & 0x1FFF) << 17) | ((_y & 0x1FFF) << 4) | _slot) + 1;
            }

            private static int CellSlot(int _key)
            {
                return (int)(((uint)_key * 2654435769u) >> 18);
            }

            private void InsertCell(int _key, int _index)
            {
                int slot = CellSlot(_key);
                while (0 != cellKeys[slot]) slot = (slot + 1) & (CellTableSize - 1);
                cellKeys[slot] = _key;
                cellValues[slot] = _index;
            }

            private int FindCell(int _key)
            {
                int slot = CellSlot(_key);
                while (0 != cellKeys[slot])
                {
                    if (_key == cellKeys[slot]) return cellValues[slot];
                    slot = (slot + 1) & (CellTableSize - 1);
                }
                return -1;
            }

            // // 난수(본편 전역 난수를 쓰지 않는다)

            private float Next01()
            {
                rng ^= rng << 13;
                rng ^= rng >> 17;
                rng ^= rng << 5;
                return (rng & 0xFFFFFFu) / 16777216f;
            }

            private float Range(float _min, float _max)
            {
                return _min + (_max - _min) * Next01();
            }

            private float Gauss(float _sigma)
            {
                return (Next01() + Next01() + Next01() - 1.5f) * 2f * _sigma;
            }

            private static float Hash(int _x, int _y, int _salt)
            {
                uint h = unchecked((uint)_x * 374761393u + (uint)_y * 668265263u + (uint)_salt * 2246822519u);
                h = unchecked((h ^ (h >> 13)) * 1274126177u);
                h ^= h >> 16;
                return (h & 0xFFFFFFu) / 16777216f;
            }
        }
    }
}
