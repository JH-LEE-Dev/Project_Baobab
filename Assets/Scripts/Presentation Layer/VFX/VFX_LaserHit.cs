using UnityEngine;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// 드론 레이저(전기 스파크 빔)에 맞은 자리의 피격 이펙트. 32 PPU 픽셀 격자에 맞춘 절차적 쿼드 메쉬로 그린다(VFX_ChargeVortex, VFX_OverheatAura와 같은 방식).
    /// VFX_DroneLaserHit 프리팹의 자식으로 붙어서 풀에서 꺼내져 활성화될 때(OnEnable) 재생을 시작하고, 끝나면 스스로 렌더러를 끈다(풀 반환은 루트 ParticleSystem이 맡는다).
    ///
    /// 구성(4겹, 약 0.55초)
    /// 1. 중심 충격: 중심에서 X자 대각선과 십자 광선이 뻗었다 줄어들고, 밝은 원판이 번쩍이며, 점선 충격파 고리가 퍼진다.
    /// 2. 찌리릿 전기: 중심에서 방사형으로 뻗는 지그재그 번개(가지 포함). 모양은 boltFps로 다시 뽑고(방향과 길이도 프레임마다 크게 흔들린다), 가닥마다 확률로 켜졌다 꺼지며
    ///    점멸하고 프레임 전체가 잠깐 꺼지기도 한다. 가닥은 각도와 무관한 무작위 순서로 사라지고, 후반에는 마디가 확률로 빠져 끊긴 조각이 흩어지듯 사라진다.
    /// 3. 스파크 산란: 사방으로 튀는 스파크. 감속과 중력이 붙고, 속도에 비례한 짧은 선으로 그려지며 후반에 깜빡이며 사라진다.
    /// 4. 잔불: 중심 주변에서 `.`/`+` 모양의 작은 불씨가 천천히 떠올랐다 사라진다.
    ///
    /// 색은 상태마다 딱 3가지(진한 색, 중간 색, 밝은 색)만 쓴다. 평소는 노랑 계열, 과열(SetOverheat)과 스텔라 조합(SetTint(Stella))은 파랑 계열이다(드론 레이저 색과 같은 계열).
    /// 밝기 차이는 정점 알파에 실린 HDR 발광 세기(BrandWrapGlow 셰이더)로 낸다. 위치는 매 프레임 계산해서 정수 픽셀에 스냅한다.
    /// </summary>
    [DisallowMultipleComponent]
    public class VFX_LaserHit : MonoBehaviour, IPixelVfxDeferred
    {
        [Header("렌더링")]
        [SerializeField] private Material hitMaterial;
        [SerializeField, Tooltip("루트 렌더러 기준 상대 소팅 오더")] private int sortingOffset = 0;
        // 마지막으로 메쉬 렌더러에 적용한 루트 소팅 값. 같으면 매 프레임 세터 호출을 건너뛴다(OnEnable에서 무효화 - 풀 재생 시 VFXComponent가 자식 소팅을 덮어쓰기 때문).
        private int appliedRootSortingLayerID = int.MinValue;
        private int appliedRootSortingOrder = int.MinValue;

        [Header("시간")]
        [SerializeField, Tooltip("이펙트 전체 길이(초)")] private float totalDuration = 0.55f;

        [Header("중심 충격")]
        [SerializeField, Tooltip("충격 광선이 나타나 사라지기까지의 시간(초)")] private float flashDuration = 0.12f;
        [SerializeField, Tooltip("충격 광선(십자, X자)의 최대 길이(px)")] private float rayMaxLengthPx = 16.0f;
        [SerializeField, Tooltip("중앙 원판의 최대 반지름(px)")] private float discRadiusPx = 4.0f;
        [SerializeField, Tooltip("점선 충격파가 퍼지는 최대 반지름(px)")] private float ringRadiusPx = 20.0f;

        [Header("찌리릿 전기")]
        [SerializeField, Tooltip("번개가 지속되는 시간(초)")] private float boltDuration = 0.36f;
        [SerializeField, Tooltip("번개 모양을 다시 뽑는 속도(fps). 낮을수록 뚝뚝 튄다")] private float boltFps = 30.0f;
        [SerializeField, Range(2, 9), Tooltip("처음에 뻗는 번개 가닥 수")] private int boltCount = 9;
        [SerializeField, Tooltip("번개 길이의 최솟값(px)")] private float boltLengthMinPx = 16.0f;
        [SerializeField, Tooltip("번개 길이의 최댓값(px)")] private float boltLengthMaxPx = 32.0f;
        [SerializeField, Tooltip("번개가 지그재그로 흔들리는 폭(px)")] private float boltJitterPx = 4.5f;

        [Header("스파크")]
        [SerializeField, Range(0, 32), Tooltip("튀는 스파크 개수의 최솟값")] private int sparkCountMin = 16;
        [SerializeField, Range(0, 32), Tooltip("튀는 스파크 개수의 최댓값")] private int sparkCountMax = 20;
        [SerializeField, Tooltip("스파크 초기 속도의 최솟값(px/s)")] private float sparkSpeedMin = 60.0f;
        [SerializeField, Tooltip("스파크 초기 속도의 최댓값(px/s)")] private float sparkSpeedMax = 150.0f;
        [SerializeField, Tooltip("스파크 중력(px/s^2, 아래로)")] private float sparkGravity = 140.0f;
        [SerializeField, Tooltip("스파크 감속(초당)")] private float sparkDrag = 2.5f;
        [SerializeField, Tooltip("스파크 수명의 최솟값(초)")] private float sparkLifeMin = 0.25f;
        [SerializeField, Tooltip("스파크 수명의 최댓값(초)")] private float sparkLifeMax = 0.5f;
        [SerializeField, Tooltip("스파크 선 길이 배율(속도 x 이 값 = 길이 px)")] private float sparkStreakTime = 0.018f;

        [Header("잔불")]
        [SerializeField, Range(0, 8), Tooltip("떠오르는 불씨 개수")] private int emberCount = 5;

        [Header("밝기 (정점 알파 = HDR 발광 세기 0~1)")]
        [SerializeField, Range(0.0f, 2.0f), Tooltip("전체 발광 배율. 1이면 기준값")] private float glowScale = 1.0f;

        private const float TwoPi = Mathf.PI * 2.0f;
        private const float PixelUnitSize = 1.0f / 32.0f; // 로컬 픽셀 1칸의 월드 크기(32 PPU)
        private const int SparkCapacity = 32;
        private const int EmberCapacity = 8;
        private const int MaxLinePixels = 64;
        private const int BoltSegments = 8;
        private const int ThickSegments = 3;        // 본줄기 시작 부분에서 옆에 중간 색 선을 하나 더 붙여 굵게 보이게 하는 마디 수
        private const int SecondBranchSegment = 5;
        private const float BranchLengthRatio = 0.5f;
        private const int BranchSegments = 3;
        private const float ShockRingStart = 0.02f;
        private const float ShockRingEnd = 0.22f;
        private const int ShockRingDots = 14;
        private const float EmberSwapInterval = 0.09f;
        private static readonly Vector3 MeshBoundsSize = new Vector3(100.0f, 100.0f, 10.0f);

        private struct Spark
        {
            public bool bActive;
            public float x;
            public float y;
            public float vx;
            public float vy;
            public float age;
            public float life;
        }

        private struct Ember
        {
            public bool bActive;
            public float x;
            public float y;
            public float vy;
            public float age;
            public float life;
            public int seed;
            public bool bPlus;
        }

        // 색은 상태마다 3가지만 쓴다[과열 여부][진한 색, 중간 색, 밝은 색]. HDR 배율이 곱해져도 흰색으로 날아가지 않도록 기본 색은 어둡게 잡았다.
        private const int ToneDeep = 0;
        private const int ToneMid = 1;
        private const int ToneLight = 2;
        // 블룸 세기 비율(1이면 예전 그대로). 픽셀마다 블룸이 이 비율이 되도록 정점 알파를 낮춘다(BloomGlowAlpha).
        private const float BloomScale = 0.8f;
        // 과열(SetOverheat)일 때 BloomScale 대신 쓰는 블룸 세기 비율. 스텔라 조합 파랑만 켜진 경우는 BloomScale 그대로
        private const float OverheatBloomScale = 0.95f;
        private const int OverheatPalette = 1;
        private static readonly int GlowMinId = Shader.PropertyToID("_GlowMin");
        private static readonly int GlowMaxId = Shader.PropertyToID("_GlowMax");
        private byte[][][] bloomAlpha;
        private byte[][] overheatBloomAlpha; // 과열 파랑 팔레트 전용 알파 표[톤][원래 알파](OverheatBloomScale)
        private static readonly Color32[][] Palettes =
        {
            new Color32[] { new Color32(120, 52, 2, 255), new Color32(190, 112, 6, 255), new Color32(240, 190, 90, 255) },
            new Color32[] { new Color32(12, 50, 170, 255), new Color32(20, 115, 220, 255), new Color32(110, 200, 240, 255) },
        };

        // 스레드별 작업 버퍼. 그리기는 일꾼 스레드에서 돌 수 있어(ComputeDeferred) 스레드마다 하나씩 두고, 한 프레임에 여러 인스턴스가
        // 한 버퍼에 구간을 이어 채운 뒤 반영 때 자기 구간만 메쉬에 올린다. 계산 묶음(PixelVfxWorkQueue.Serial)이 바뀌면 비운다.
        private sealed class Work
        {
            [System.ThreadStatic] private static Work current;

            public readonly PixelQuadBuffer buffer = new PixelQuadBuffer(768, false);
            private int serial;
            private bool bUsed;

            public static Work ForCurrentThread()
            {
                Work work = current;
                if (null == work)
                {
                    work = new Work();
                    current = work;
                }

                int queueSerial = PixelVfxWorkQueue.Serial;
                if (false == work.bUsed || work.serial != queueSerial)
                {
                    work.bUsed = true;
                    work.serial = queueSerial;
                    work.buffer.Clear();
                }

                return work;
            }
        }

        //내부 의존성
        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;
        // meshRenderer의 Transform(자식 오브젝트, 바뀌지 않는다)과 마지막으로 넣은 meshRenderer.enabled. 이 컴포넌트만 켜고 끈다.
        private Transform meshTransform;
        private bool bRendererOn;
        private Mesh mesh;
        private readonly Spark[] sparks = new Spark[SparkCapacity];
        private readonly Ember[] embers = new Ember[EmberCapacity];
        private ParticleSystemRenderer rootParticleRenderer;

        //상태 변수
        private bool bInitialized;
        private bool bFirstFrame;
        private bool bOverheat;
        private bool bStellaTint; // 스텔라 + 드론 조합 색(과열 파랑 팔레트를 쓴다). Begin이 초기화하지 않으므로 호출자가 재생마다 SetTint로 넣는다
        private bool bMeshHasGeometry;
        private float elapsed;
        private int baseSeed;
        private float boltDropChance;   // 지금 프레임에서 번개 마디 하나가 빠질 확률(후반일수록 커진다)
        private uint randomState;

        // 미뤄 둔 계산(PixelVfxWorkQueue)이 쓸 값. LateUpdate에서 예전과 같은 시점에 읽어 둔다.
        private int deferredSlot = -1;          // 대기열 자리. -1이면 미뤄 둔 계산이 없다
        private float deferredDt;
        private Vector3 deferredCenter;         // 메쉬 오브젝트 위치
        private Vector3 deferredLossyScale;
        private bool bDeferredHasRoot;
        private int deferredRootLayer;
        private int deferredRootOrder;
        // 화면 안/밖 판정(1 보임, 0 안 보임, -1 경계 근처 - 반영 때 확정). 고정 범위를 먼저 보고, 확실히 보이지 않을 때만 스파크·잔불까지 넓힌 범위를 본다.
        private int deferredVisFixed;
        private int deferredVisFull;
        private Vector3 deferredFixedSize;
        private Vector3 deferredFullSize;
        // 계산 중에 채우는 버퍼(이 스레드의 작업 버퍼)와, 반영 때 올릴 구간
        private PixelQuadBuffer drawBuffer;
        private PixelQuadBuffer segmentBuffer;
        private int segmentStart;
        private int segmentCount;

        private void EnsureInitialized()
        {
            if (true == bInitialized) return;
            bInitialized = true;

            rootParticleRenderer = null != transform.parent ? transform.parent.GetComponent<ParticleSystemRenderer>() : null;

            GameObject child = new GameObject("LaserHit");
            child.transform.SetParent(transform, false);

            meshFilter = child.AddComponent<MeshFilter>();
            meshRenderer = child.AddComponent<MeshRenderer>();
            meshTransform = child.transform;

            mesh = new Mesh { name = "VFX_LaserHit" };
            mesh.MarkDynamic();
            meshFilter.sharedMesh = mesh;

            meshRenderer.sharedMaterial = hitMaterial;
            BuildBloomAlpha(hitMaterial);
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.enabled = false;
            bRendererOn = false;
        }

        private void Begin()
        {
            EnsureInitialized();
            CompleteDeferred();

            elapsed = 0.0f;
            bFirstFrame = true;
            bOverheat = false;

            Vector3 pos = transform.position;
            randomState = unchecked((uint)(Time.frameCount * 2654435761u) ^ (uint)Mathf.FloorToInt(pos.x * 131.0f + pos.y * 57.0f));
            if (0u == randomState) randomState = 1u;
            baseSeed = (int)(Rand01() * 100000.0f);

            for (int i = 0; i < SparkCapacity; i++) sparks[i].bActive = false;
            for (int i = 0; i < EmberCapacity; i++) embers[i].bActive = false;

            SpawnSparks();
            SpawnEmbers();
        }

        /// <summary>
        /// 과열 상태면 파랑 계열, 아니면 노랑 계열 색을 쓴다. 재생 직후(같은 프레임) 호출한다.
        /// </summary>
        public void SetOverheat(bool _isOverheat)
        {
            CompleteDeferred();
            bOverheat = _isOverheat;
        }

        /// <summary>
        /// 색 계열을 고른다. Stella면 과열과 같은 파랑 팔레트를, Default면 SetOverheat 상태에 따른 기존 팔레트를 쓴다. 재생 직후(같은 프레임) SetOverheat 옆에서 호출한다.
        /// </summary>
        public void SetTint(EDroneLaserTint _tint)
        {
            CompleteDeferred();
            bStellaTint = EDroneLaserTint.Stella == _tint;
        }

        // ---------- 난수 / 유틸 ----------

        private float Rand01()
        {
            randomState = unchecked(randomState * 1664525u + 1013904223u);
            return ((randomState >> 8) & 0xFFFF) / 65535.0f;
        }

        // 정수 씨앗에서 0~1 값 하나를 뽑는 해시(번개 모양처럼 프레임에 고정되어야 하는 값용)
        private static float Hash01(int _a, int _b, int _c)
        {
            uint h = unchecked((uint)(_a * 73856093) ^ (uint)(_b * 19349663) ^ (uint)(_c * 83492791));
            h ^= h >> 13;
            h = unchecked(h * 0x5bd1e995u);
            h ^= h >> 15;
            return (h & 0xFFFF) / 65535.0f;
        }

        private static float EaseOut(float _t)
        {
            return 1.0f - (1.0f - _t) * (1.0f - _t);
        }

        // ---------- 스파크 / 잔불 ----------

        private void SpawnSparks()
        {
            int count = Mathf.Min(SparkCapacity, Mathf.RoundToInt(Mathf.Lerp(sparkCountMin, sparkCountMax, Rand01())));
            for (int i = 0; i < count; i++)
            {
                // 각도를 등분해서 한쪽으로 몰리지 않게 하고 약간 흔든다. 위쪽으로 조금 더 튀도록 초기 속도에 위 성분을 더한다.
                float angle = TwoPi * (i + Rand01() * 0.8f) / count;
                float speed = Mathf.Lerp(sparkSpeedMin, sparkSpeedMax, Rand01());

                sparks[i].bActive = true;
                sparks[i].x = Mathf.Cos(angle) * 3.0f;
                sparks[i].y = Mathf.Sin(angle) * 3.0f;
                sparks[i].vx = Mathf.Cos(angle) * speed;
                sparks[i].vy = Mathf.Sin(angle) * speed + 25.0f;
                sparks[i].age = 0.0f;
                sparks[i].life = Mathf.Lerp(sparkLifeMin, sparkLifeMax, Rand01());
            }
        }

        private void SpawnEmbers()
        {
            int count = Mathf.Min(EmberCapacity, emberCount);
            for (int i = 0; i < count; i++)
            {
                embers[i].bActive = true;
                embers[i].x = (Rand01() - 0.5f) * 12.0f;
                embers[i].y = (Rand01() - 0.5f) * 8.0f;
                embers[i].vy = Mathf.Lerp(10.0f, 24.0f, Rand01());
                embers[i].age = -Rand01() * 0.12f; // 조금씩 어긋나게 나타난다
                embers[i].life = Mathf.Lerp(0.35f, 0.6f, Rand01());
                embers[i].seed = (int)(Rand01() * 1000.0f);
                embers[i].bPlus = Rand01() < 0.5f;
            }
        }

        private void UpdateSparks(float _dt)
        {
            float drag = Mathf.Max(0.0f, 1.0f - sparkDrag * _dt);
            for (int i = 0; i < SparkCapacity; i++)
            {
                if (false == sparks[i].bActive) continue;

                sparks[i].age += _dt;
                if (sparks[i].age >= sparks[i].life)
                {
                    sparks[i].bActive = false;
                    continue;
                }

                sparks[i].vx *= drag;
                sparks[i].vy = sparks[i].vy * drag - sparkGravity * _dt;
                sparks[i].x += sparks[i].vx * _dt;
                sparks[i].y += sparks[i].vy * _dt;
            }
        }

        private void UpdateEmbers(float _dt)
        {
            for (int i = 0; i < EmberCapacity; i++)
            {
                if (false == embers[i].bActive) continue;

                embers[i].age += _dt;
                if (embers[i].age >= embers[i].life)
                {
                    embers[i].bActive = false;
                    continue;
                }

                if (0.0f < embers[i].age) embers[i].y += embers[i].vy * _dt;
            }
        }

        private bool HasActiveParts()
        {
            for (int i = 0; i < SparkCapacity; i++)
            {
                if (true == sparks[i].bActive) return true;
            }

            for (int i = 0; i < EmberCapacity; i++)
            {
                if (true == embers[i].bActive) return true;
            }

            return false;
        }

        // ---------- 그리기 ----------

        // 블룸을 예전의 BloomScale배로 줄이는 알파 표[팔레트][톤][원래 알파]. 재질의 발광 범위로 한 번 만든다(재질이 없으면 null, 알파 그대로).
        private void BuildBloomAlpha(Material _material)
        {
            if (null == _material || false == _material.HasProperty(GlowMinId) || false == _material.HasProperty(GlowMaxId)) return;

            float glowMin = _material.GetFloat(GlowMinId);
            float glowMax = _material.GetFloat(GlowMaxId);
            bloomAlpha = new byte[Palettes.Length][][];
            for (int p = 0; p < Palettes.Length; p++)
            {
                bloomAlpha[p] = new byte[Palettes[p].Length][];
                for (int t = 0; t < Palettes[p].Length; t++)
                {
                    bloomAlpha[p][t] = BloomGlowAlpha.Build(Palettes[p][t], glowMin, glowMax, BloomScale);
                }
            }

            overheatBloomAlpha = new byte[Palettes[OverheatPalette].Length][];
            for (int t = 0; t < Palettes[OverheatPalette].Length; t++)
            {
                overheatBloomAlpha[t] = BloomGlowAlpha.Build(Palettes[OverheatPalette][t], glowMin, glowMax, OverheatBloomScale);
            }
        }

        private byte GlowAlpha(float _glow)
        {
            return (byte)Mathf.RoundToInt(Mathf.Clamp01(_glow * glowScale) * 255.0f);
        }

        private Color32 Tint(int _tone, float _glow)
        {
            int palette = true == bOverheat || true == bStellaTint ? OverheatPalette : 0;
            Color32 color = Palettes[palette][_tone];
            byte alpha = GlowAlpha(_glow);
            if (null != bloomAlpha) alpha = true == bOverheat ? overheatBloomAlpha[_tone][alpha] : bloomAlpha[palette][_tone][alpha];
            return new Color32(color.r, color.g, color.b, alpha);
        }

        private void AddRect(int _x0, int _y0, int _x1, int _y1, Color32 _color)
        {
            drawBuffer.AddLocalRect(_x0, _y0, _x1, _y1, _color);
        }

        // 두 점 사이를 1px 선(브레젠험)으로 그린다(시작점 포함)
        private void DrawLine(int _x0, int _y0, int _x1, int _y1, Color32 _color)
        {
            int dx = Mathf.Abs(_x1 - _x0);
            int dy = Mathf.Abs(_y1 - _y0);
            int stepX = _x0 < _x1 ? 1 : -1;
            int stepY = _y0 < _y1 ? 1 : -1;
            int error = dx - dy;
            int x = _x0;
            int y = _y0;

            AddRect(x, y, x + 1, y + 1, _color);
            for (int i = 0; i < MaxLinePixels && (x != _x1 || y != _y1); i++)
            {
                int doubled = error * 2;
                if (doubled > -dy)
                {
                    error -= dy;
                    x += stepX;
                }
                if (doubled < dx)
                {
                    error += dx;
                    y += stepY;
                }

                AddRect(x, y, x + 1, y + 1, _color);
            }
        }

        // 이번 프레임 그림을 이 스레드의 작업 버퍼에 새 구간으로 채운다(일꾼 스레드에서 불릴 수 있다). 상태와 난수는 건드리지 않는다.
        private void DrawSegment()
        {
            drawBuffer = Work.ForCurrentThread().buffer;
            segmentStart = drawBuffer.BeginSegment();

            DrawImpact();
            DrawBolts();
            DrawSparks();
            DrawEmbers();

            segmentCount = drawBuffer.VertexCount - segmentStart;
            segmentBuffer = drawBuffer;
            drawBuffer = null;
        }

        // 채워 둔 구간을 메쉬에 올린다(주 스레드). 예전 RebuildMesh에서 그리기 뒤에 하던 일 그대로다. 루트 소팅은 LateUpdate에서 읽어 둔 값을 쓴다.
        private void CommitMesh()
        {
            meshTransform.rotation = Quaternion.identity;

            if (true == bDeferredHasRoot)
            {
                int rootLayer = deferredRootLayer;
                int rootOrder = deferredRootOrder;
                if (rootLayer != appliedRootSortingLayerID || rootOrder != appliedRootSortingOrder)
                {
                    appliedRootSortingLayerID = rootLayer;
                    appliedRootSortingOrder = rootOrder;
                    meshRenderer.sortingLayerID = rootLayer;
                    meshRenderer.sortingOrder = rootOrder + sortingOffset;
                }
            }

            bool bEmpty = 0 == segmentCount;
            if (false == bEmpty || true == bMeshHasGeometry)
            {
                segmentBuffer.UploadRange(mesh, MeshBoundsSize, segmentStart, segmentCount);
                bMeshHasGeometry = false == bEmpty;
            }

            if (false == bRendererOn)
            {
                meshRenderer.enabled = true;
                bRendererOn = true;
            }

            segmentBuffer = null;
        }

        // 1. 중심 충격: 십자/X자 광선(길이가 도트 단위로 늘었다 줄어든다), 밝은 원판, 점선 충격파 고리
        private void DrawImpact()
        {
            if (elapsed < flashDuration)
            {
                float t = elapsed / flashDuration;
                float grow = t < 0.35f ? t / 0.35f : 1.0f - (t - 0.35f) / 0.65f;
                int length = Mathf.RoundToInt(rayMaxLengthPx * grow);

                if (0 < length)
                {
                    Color32 light = Tint(ToneLight, 1.0f);
                    Color32 mid = Tint(ToneMid, 0.8f);

                    // 십자 광선: 안쪽 절반은 밝은 색, 바깥 절반은 중간 색
                    int half = Mathf.Max(1, length / 2);
                    AddRect(1, 0, 1 + half, 1, light);
                    AddRect(1 + half, 0, 1 + length, 1, mid);
                    AddRect(-half, 0, 0, 1, light);
                    AddRect(-length, 0, -half, 1, mid);
                    AddRect(0, 1, 1, 1 + half, light);
                    AddRect(0, 1 + half, 1, 1 + length, mid);
                    AddRect(0, -half, 1, 0, light);
                    AddRect(0, -length, 1, -half, mid);

                    // X자 광선: 십자보다 짧게 대각선으로 뻗는다
                    int diagonal = Mathf.Max(1, Mathf.RoundToInt(length * 0.6f));
                    for (int k = 1; k <= diagonal; k++)
                    {
                        Color32 color = k <= diagonal / 2 ? light : mid;
                        AddRect(k, k, k + 1, k + 1, color);
                        AddRect(-k, k, -k + 1, k + 1, color);
                        AddRect(k, -k, k + 1, -k + 1, color);
                        AddRect(-k, -k, -k + 1, -k + 1, color);
                    }
                }

                DrawDisc(Mathf.RoundToInt(discRadiusPx * (1.0f - t)));
            }

            if (elapsed >= ShockRingStart && elapsed < ShockRingEnd)
            {
                float t = (elapsed - ShockRingStart) / (ShockRingEnd - ShockRingStart);
                float radius = 4.0f + ringRadiusPx * EaseOut(t);
                int size = t < 0.4f ? 2 : 1;
                Color32 color = Tint(t < 0.5f ? ToneMid : ToneDeep, Mathf.Lerp(0.85f, 0.35f, t));
                for (int i = 0; i < ShockRingDots; i++)
                {
                    float angle = TwoPi * (i + (t < 0.5f ? 0.0f : 0.5f)) / ShockRingDots;
                    int px = Mathf.RoundToInt(Mathf.Cos(angle) * radius);
                    int py = Mathf.RoundToInt(Mathf.Sin(angle) * radius);
                    AddRect(px, py, px + size, py + size, color);
                }
            }
        }

        // 밝은 중심 + 중간 색 가장자리의 원판. 중심은 (0,0) 칸이다.
        private void DrawDisc(int _radius)
        {
            if (1 > _radius) return;

            float outer = _radius + 0.35f;
            float lightEdge = _radius * 0.5f;
            for (int cy = -_radius; cy <= _radius; cy++)
            {
                for (int cx = -_radius; cx <= _radius; cx++)
                {
                    float d = Mathf.Sqrt(cx * cx + cy * cy);
                    if (d > outer) continue;
                    AddRect(cx, cy, cx + 1, cy + 1, d <= lightEdge ? Tint(ToneLight, 1.0f) : Tint(ToneMid, 0.8f));
                }
            }
        }

        // 2. 찌리릿 전기: 중심에서 방사형으로 뻗는 지그재그 번개. 모양은 boltFps마다 다시 뽑고(같은 프레임 안에서는 고정) 방향과 길이를 크게 흔든다.
        // 가닥마다 고유한 수명(무작위 순서로 사라진다)과 프레임마다 켜질 확률(점멸)이 있고, 프레임 전체가 꺼지는 순간도 있다. 후반에는 마디가 확률로 빠져 조각이 흩어진다.
        private void DrawBolts()
        {
            if (elapsed >= boltDuration) return;

            float t = elapsed / boltDuration;
            int frame = (int)(elapsed * Mathf.Max(1.0f, boltFps));

            // 전기가 불안정하게 튀는 느낌: 처음 0.06초 뒤부터 가끔 프레임 전체가 꺼진다
            if (0.06f <= elapsed && Hash01(frame, 4242, baseSeed) < 0.08f) return;

            boltDropChance = Mathf.Clamp01((t - 0.4f) / 0.6f) * 0.45f;
            float onChance = Mathf.Lerp(0.92f, 0.55f, t);

            for (int b = 0; b < boltCount; b++)
            {
                // 각도 순서가 아니라 가닥마다 무작위 수명을 줘서 아무 방향이나 먼저 사라진다
                float lifeEnd = Mathf.Lerp(0.55f, 1.05f, Hash01(b, 9001, baseSeed));
                if (t >= lifeEnd) continue;

                // 점멸: 프레임마다 확률로 켜졌다 꺼진다
                if (Hash01(b, frame + 31, baseSeed) > onChance) continue;

                // 방향: 가닥마다 자리를 정해 두되 프레임마다 크게 흔들고, 가끔은 방향을 통째로 다시 뽑는다
                float angle = TwoPi * (b + Hash01(b, 1, baseSeed) * 0.5f) / boltCount + (Hash01(b, frame + 5, baseSeed) - 0.5f) * 0.7f;
                if (Hash01(b, frame + 61, baseSeed) < 0.25f) angle = TwoPi * Hash01(b, frame + 77, baseSeed);

                float length = Mathf.Lerp(boltLengthMinPx, boltLengthMaxPx, Hash01(b, frame + 17, baseSeed)) * Mathf.Lerp(0.6f, 1.0f, Hash01(b, frame + 43, baseSeed)) * (1.0f - 0.3f * t);
                DrawBoltPath(b, frame, 0.0f, 0.0f, angle, length, BoltSegments, true);
            }
        }

        // 시작점에서 각도 방향으로 뻗는 지그재그 선. 본줄기(_bMain)는 밝은 색이고 중간에서 가지 하나를 친다. 가지는 중간 색이다.
        private void DrawBoltPath(int _bolt, int _frame, float _startX, float _startY, float _angle, float _length, int _segments, bool _bMain)
        {
            float dirX = Mathf.Cos(_angle);
            float dirY = Mathf.Sin(_angle);
            float perpX = -dirY;
            float perpY = dirX;
            float segment = _length / _segments;

            Color32 color = true == _bMain ? Tint(ToneLight, 0.95f) : Tint(ToneMid, 0.7f);
            Color32 thickColor = Tint(ToneMid, 0.8f);

            // 굵게 붙이는 선은 진행 방향에 수직인 쪽으로 1px 어긋나게 놓는다(가로에 가까우면 세로로, 세로에 가까우면 가로로)
            int thickOffsetX = Mathf.Abs(dirY) > Mathf.Abs(dirX) ? 1 : 0;
            int thickOffsetY = 1 - thickOffsetX;

            int lastX = Mathf.RoundToInt(_startX);
            int lastY = Mathf.RoundToInt(_startY);
            for (int k = 1; k <= _segments; k++)
            {
                // 끝으로 갈수록 흔들림이 줄어들어 가늘게 뾰족해진다
                float taper = 1.0f - (float)k / (_segments + 1);
                float jitter = (Hash01(_bolt * 31 + k, _frame, baseSeed + (true == _bMain ? 0 : 977)) - 0.5f) * 2.0f * boltJitterPx * taper;
                float px = _startX + dirX * segment * k + perpX * jitter;
                float py = _startY + dirY * segment * k + perpY * jitter;
                int x = Mathf.RoundToInt(px);
                int y = Mathf.RoundToInt(py);
                // 후반에는 마디가 확률로 빠진다(끊긴 조각이 흩어지듯 사라짐). 선은 이어져 있지 않아도 다음 마디의 위치는 그대로 계산한다.
                bool bDropped = 0.0f < boltDropChance && Hash01(_bolt * 13 + k, _frame, baseSeed + 777) < boltDropChance;
                if (false == bDropped)
                {
                    if (true == _bMain && k <= ThickSegments)
                    {
                        DrawLine(lastX + thickOffsetX, lastY + thickOffsetY, x + thickOffsetX, y + thickOffsetY, thickColor);
                    }
                    DrawLine(lastX, lastY, x, y, color);
                }

                // 가지: 본줄기의 2번째와 5번째 마디에서 갈라진다(가지는 본줄기의 절반 길이)
                if (false == bDropped && true == _bMain && (2 == k || SecondBranchSegment == k) && Hash01(_bolt + k, _frame, baseSeed + 555) < 0.75f)
                {
                    float side = Hash01(_bolt + k, _frame, baseSeed + 333) < 0.5f ? 1.0f : -1.0f;
                    float branchAngle = _angle + side * Mathf.Lerp(0.6f, 1.05f, Hash01(_bolt + k, _frame, baseSeed + 111));
                    DrawBoltPath(_bolt * 7 + k + 50, _frame, px, py, branchAngle, _length * BranchLengthRatio, BranchSegments, false);
                }

                lastX = x;
                lastY = y;
            }
        }

        // 3. 스파크: 머리 1px + 속도에 비례한 짧은 꼬리 선. 수명이 지날수록 밝은 색 -> 중간 색 -> 진한 색이 되고 마지막에는 깜빡인다.
        private void DrawSparks()
        {
            for (int i = 0; i < SparkCapacity; i++)
            {
                if (false == sparks[i].bActive) continue;

                float u = sparks[i].age / sparks[i].life;
                if (0.75f < u && 0 != ((int)(sparks[i].age * 40.0f) & 1)) continue;

                int tone = u < 0.4f ? ToneLight : (u < 0.75f ? ToneMid : ToneDeep);
                float glow = Mathf.Lerp(0.95f, 0.4f, u);
                Color32 color = Tint(tone, glow);

                int headX = Mathf.RoundToInt(sparks[i].x);
                int headY = Mathf.RoundToInt(sparks[i].y);
                int tailX = Mathf.RoundToInt(sparks[i].x - sparks[i].vx * sparkStreakTime);
                int tailY = Mathf.RoundToInt(sparks[i].y - sparks[i].vy * sparkStreakTime);
                DrawLine(tailX, tailY, headX, headY, Tint(tone == ToneLight ? ToneMid : ToneDeep, glow * 0.7f));
                AddRect(headX, headY, headX + 1, headY + 1, color);
            }
        }

        // 4. 잔불: 천천히 떠오르는 `.`/`+` 모양의 작은 불씨. `+`는 0.09초마다 `x`와 번갈아 바뀌어 회전하는 것처럼 보이고 후반에 깜빡인다.
        private void DrawEmbers()
        {
            for (int i = 0; i < EmberCapacity; i++)
            {
                if (false == embers[i].bActive || 0.0f >= embers[i].age) continue;

                float u = embers[i].age / embers[i].life;
                if (0.7f < u && 0 != ((int)(embers[i].age * 30.0f) & 1)) continue;

                int px = Mathf.RoundToInt(embers[i].x);
                int py = Mathf.RoundToInt(embers[i].y);
                Color32 color = Tint(u < 0.6f ? ToneMid : ToneDeep, Mathf.Lerp(0.8f, 0.35f, u));

                if (true == embers[i].bPlus && u < 0.55f)
                {
                    bool bCross = 0 == (((int)(embers[i].age / EmberSwapInterval) + embers[i].seed) & 1);
                    if (true == bCross)
                    {
                        AddRect(px - 1, py, px + 2, py + 1, color);
                        AddRect(px, py - 1, px + 1, py + 2, color);
                    }
                    else
                    {
                        AddRect(px, py, px + 1, py + 1, color);
                        AddRect(px - 1, py - 1, px, py, color);
                        AddRect(px + 1, py - 1, px + 2, py, color);
                        AddRect(px - 1, py + 1, px, py + 2, color);
                        AddRect(px + 1, py + 1, px + 2, py + 2, color);
                    }
                }
                else
                {
                    AddRect(px, py, px + 1, py + 1, color);
                }
            }
        }

        private void HideRenderer()
        {
            if (null != meshRenderer && true == bRendererOn)
            {
                meshRenderer.enabled = false;
                bRendererOn = false;
            }
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            CompleteDeferred();
            appliedRootSortingLayerID = int.MinValue;
            appliedRootSortingOrder = int.MinValue;
            Begin();
        }

        // 한 프레임의 일을 셋으로 나눈다. 여기(LateUpdate)는 예전과 같은 시점에 유니티 상태(시간, 위치·스케일, 루트 소팅, 절두체)를 읽고 등록만 한다.
        // 입자 이동, 화면 안/밖 판정, 그리기는 ComputeDeferred(일꾼 스레드일 수 있다), 렌더러 켜고 끄기·회전·소팅·메쉬 올리기는 ApplyDeferred(주 스레드)가 한다.
        private void LateUpdate()
        {
            // 첫 프레임은 시간을 더하지 않아서 t=0의 첫 장면(중심 충격)이 반드시 한 번 그려진다
            float dt = true == bFirstFrame ? 0.0f : Time.deltaTime;
            bFirstFrame = false;
            elapsed += dt;

            if (elapsed >= totalDuration && false == HasActiveParts())
            {
                HideRenderer();
                return;
            }

            deferredDt = dt;
            deferredCenter = meshTransform.position;
            deferredLossyScale = meshTransform.lossyScale;
            PixelVfxCulling.PrepareFrame();

            bDeferredHasRoot = null != rootParticleRenderer;
            if (true == bDeferredHasRoot)
            {
                deferredRootLayer = rootParticleRenderer.sortingLayerID;
                deferredRootOrder = rootParticleRenderer.sortingOrder;
            }

            deferredSlot = PixelVfxWorkQueue.Enqueue(this);
        }

        // 미뤄 둔 계산. 일꾼 스레드에서 불릴 수 있다: 이 인스턴스의 데이터, 읽기 전용 표, 이 스레드의 작업 버퍼만 쓴다.
        void IPixelVfxDeferred.ComputeDeferred()
        {
            UpdateSparks(deferredDt);
            UpdateEmbers(deferredDt);

            // 화면 밖이면 시간과 입자만 흐르게 두고 그리지 않는다. 그리기는 상태와 난수를 건드리지 않으므로 다시 보이는 프레임에 같은 그림이 나온다.
            segmentBuffer = null;
            TestOnScreen();
            if (0 == deferredVisFixed && 0 == deferredVisFull) return;

            // 경계 근처(-1)는 보이는지 아직 모른다: 그려 두고, 안 보이는 것으로 확정되면 올리지 않는다
            DrawSegment();
        }

        // 미뤄 둔 계산의 결과를 반영한다(주 스레드)
        void IPixelVfxDeferred.ApplyDeferred()
        {
            deferredSlot = -1;

            // 예전 IsOnScreen과 같은 순서: 고정 범위가 보이면 보임, 아니면 넓힌 범위로 다시 본다
            bool bVisible = 1 == deferredVisFixed
                || (-1 == deferredVisFixed && true == PixelVfxCulling.IsVisible(deferredCenter, deferredFixedSize));
            if (false == bVisible)
            {
                bVisible = 1 == deferredVisFull
                    || (-1 == deferredVisFull && true == PixelVfxCulling.IsVisible(deferredCenter, deferredFullSize));
            }

            if (false == bVisible)
            {
                HideRenderer();
                segmentBuffer = null;
                return;
            }

            CommitMesh();
        }

        // 미뤄 둔 계산이 있으면 지금 끝낸다(상태가 바뀌거나 꺼지기 전에: 예전에는 LateUpdate에서 이미 끝나 있던 일이다)
        private void CompleteDeferred()
        {
            if (0 <= deferredSlot) PixelVfxWorkQueue.CompleteNow(deferredSlot, this);
        }

        // 이번 프레임에 그릴 수 있는 범위(메쉬 중심 기준 로컬 픽셀)가 화면에 걸치는지 본다. 중심 충격·번개는 설정값으로 정해지는 최대 범위를,
        // 스파크(머리와 꼬리)와 잔불은 지금 위치에 모양 크기를 더해 잡는다. 메쉬 회전은 그릴 때 0으로 맞추므로 회전과 무관한 정사각형으로 본다.
        // 대부분 화면 안이므로 고정 범위로 먼저 보고, 그 범위가 확실히 보이는 것이 아닐 때만 스파크·잔불까지 넓혀 다시 본다.
        // 일꾼 스레드에서 불릴 수 있어 위치·스케일은 LateUpdate에서 읽어 둔 값을 쓰고, 판정은 준비해 둔 절두체로 한다(PixelVfxCulling.TestPrepared).
        private void TestOnScreen()
        {
            float boltLength = Mathf.Max(boltLengthMinPx, boltLengthMaxPx);
            float reach = Mathf.Max(rayMaxLengthPx + 2.0f, discRadiusPx + 2.0f);
            reach = Mathf.Max(reach, 4.0f + ringRadiusPx + 3.0f);
            reach = Mathf.Max(reach, boltLength * (1.0f + BranchLengthRatio) + Mathf.Abs(boltJitterPx) * 2.0f + 3.0f);

            Vector3 center = deferredCenter;
            Vector3 scale = deferredLossyScale;
            float unitsPerPixel = PixelUnitSize * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
            float fixedExtent = reach * unitsPerPixel * 2.0f + PixelVfxCulling.MarginUnits * 2.0f;
            deferredFixedSize = new Vector3(fixedExtent, fixedExtent, PixelVfxCulling.BoundsDepth);
            deferredVisFixed = PixelVfxCulling.TestPrepared(center, deferredFixedSize);
            deferredVisFull = 0;
            if (1 == deferredVisFixed) return;

            for (int i = 0; i < SparkCapacity; i++)
            {
                if (false == sparks[i].bActive) continue;
                float tailX = sparks[i].x - sparks[i].vx * sparkStreakTime;
                float tailY = sparks[i].y - sparks[i].vy * sparkStreakTime;
                reach = Mathf.Max(reach, Mathf.Max(Mathf.Max(Mathf.Abs(sparks[i].x), Mathf.Abs(sparks[i].y)), Mathf.Max(Mathf.Abs(tailX), Mathf.Abs(tailY))) + 2.0f);
            }

            for (int i = 0; i < EmberCapacity; i++)
            {
                if (false == embers[i].bActive) continue;
                reach = Mathf.Max(reach, Mathf.Max(Mathf.Abs(embers[i].x), Mathf.Abs(embers[i].y)) + 3.0f);
            }

            float extent = reach * unitsPerPixel * 2.0f + PixelVfxCulling.MarginUnits * 2.0f;
            deferredFullSize = new Vector3(extent, extent, PixelVfxCulling.BoundsDepth);
            deferredVisFull = PixelVfxCulling.TestPrepared(center, deferredFullSize);
        }

        private void OnDisable()
        {
            CompleteDeferred();
            HideRenderer();
        }

        private void OnDestroy()
        {
            if (null != mesh)
            {
                Destroy(mesh);
                mesh = null;
            }
        }
    }
}
