using UnityEngine;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// 낙하 한 개의 충돌 정보. 데미지 판정 쪽(Application Layer)이 읽는다. position은 월드 좌표(충돌 중심), time은 재생 시작 후 충돌까지의 초.
    /// </summary>
    public struct StarRainImpact
    {
        public Vector3 position;
        public float time;
    }

    /// <summary>
    /// 별 비(유성우). 캐릭터 주변에 별이 비스듬히 여러 개 떨어진다. 낙하 한 개는 "예고(줄무늬 원판 + 점선 고리, 닿기 직전 조준 고리가 좁혀짐) ->
    /// 낙하(강조색 꼬리 + 지나간 자리에 남는 반짝이) -> 충돌(바닥 섬광 + 별 섬광 + 빛기둥 + 2중 충격파 고리 + 8방향 줄기 + 파편 별 + 솟는 별가루) ->
    /// 바닥 별 자국이 입자로 풀림" 순서로 진행하는 독립된 단위이고,
    /// 이 이펙트 하나가 낙하 N개를 정해진 시각에 돌려 같은 메쉬 두 개(바닥 / 공중)에 함께 그린다. 낙하마다 인스턴스를 만들지 않는다.
    ///
    /// 픽셀 규칙
    /// - 모든 그림은 32 PPU 정수 픽셀이다. 한 줄에서 이어지는 같은 톤은 쿼드 하나로 합친다. 반투명이 없고 알파는 발광 세기다(BrandWrapGlow).
    /// - 색 계열마다 최대 3톤: 푸른 계열(옅음/중간/진함), 흰색(섬광 전용), 단계 강조색(씨앗 푸른 옅음, 꽃 보라, 나무 금색).
    /// - 낙하/줄기/파편/솟는 별은 렌더 프레임마다 시간으로 다시 계산해(연속) 부드럽게 움직이고, 섬광 단계/점멸/디더는 24Hz 단계로 끊어서 도트 느낌을 지킨다.
    /// - 위치는 경과 시간과 해시만으로 계산하는 닫힌 식이라 프레임 속도와 무관하고, 낙하 위치/시각은 시드로 정해져 판정 쪽과 같은 값을 얻을 수 있다.
    ///
    /// 지속시간은 [2, 10]초, 낙하 수는 [최소(초당 3개 x 지속시간), 최대 100]으로 제한된다(ClampCount). 풀 인스턴스로 쓰이며 루트 ParticleSystem 수명이 끝나면 풀로 돌아간다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter))]
    [RequireComponent(typeof(MeshRenderer))]
    public class VFX_StarRain : MonoBehaviour, IPixelVfxDeferred
    {
        /// <summary>낙하 수 상한. 판정 쪽도 같은 값으로 제한한다.</summary>
        public const int MaxCount = 100;

        /// <summary>지속시간 범위(초). 판정 쪽도 같은 값으로 제한한다.</summary>
        public const float MinDuration = 2.0f;
        public const float MaxDuration = 10.0f;

        /// <summary>낙하 수 하한을 정하는 초당 낙하 수(지속시간 x 이 값, 올림).</summary>
        public const float MinPerSecond = 3.0f;

        /// <summary>[새 게임+ 별빛 물결 유성우] 낙하 목록을 직접 받아 그릴 때(PlayImpacts)의 낙하 수 상한.</summary>
        public const int WaveMaxCount = 160;

        /// <summary>낙하 시각을 이펙트의 틱(1/24초)에 맞춘다. PlayImpacts에 넘기는 시각은 이 값이어야 그림과 판정이 같은 순간이다.</summary>
        public static float QuantizeImpactTime(float _time)
        {
            return Mathf.RoundToInt(_time * TicksPerSecond) / TicksPerSecond;
        }

        /// <summary>낙하 자리를 이펙트의 32 PPU 픽셀 한가운데에 맞춘다. PlayImpacts에 넘기는 자리는 이 값이어야 그림과 판정이 같은 자리다.</summary>
        public static Vector3 QuantizeImpactPosition(Vector3 _position)
        {
            return new Vector3((Mathf.FloorToInt(_position.x * PixelsPerUnit) + 0.5f) / PixelsPerUnit, (Mathf.FloorToInt(_position.y * PixelsPerUnit) + 0.5f) / PixelsPerUnit, _position.z);
        }

        [Header("기본값 (Play를 부르지 않았을 때)")]
        [SerializeField, Range(1, 3), Tooltip("1 씨앗(하늘색), 2 꽃(보라), 3 나무(금색)")]
        private int defaultTier = 2;
        [SerializeField, Range(MinDuration, MaxDuration), Tooltip("낙하가 이어지는 시간(초)")]
        private float defaultDuration = 4.0f;
        [SerializeField, Range(1.0f, 6.0f), Tooltip("낙하 범위(가로 반지름, 월드 유닛). 세로는 절반이다.")]
        private float defaultRadius = 2.4f;

        // 최악(지속시간 2초·낙하 100개·범위 6)에도 한 메쉬 최대 약 6700쿼드라 어떤 조합이든 낙하가 다 그려지도록 여유를 둔다
        [Header("쿼드 예산")]
        [SerializeField, Tooltip("두 메쉬를 합친 한 프레임 쿼드 상한. 넘으면 더 그리지 않는다.")]
        private int quadBudget = 8000;

        [Header("공중 메쉬 소팅")]
        [SerializeField] private int sortingOrderOffset = 0;

        [Header("바닥 메쉬 (예고/줄기/별 자국이 나무와 캐릭터 뒤에 그려지도록 분리)")]
        [SerializeField] private MeshFilter groundMeshFilter;
        [SerializeField] private MeshRenderer groundMeshRenderer;
        [SerializeField, Tooltip("바닥 메쉬 소팅 레이어. 나무/캐릭터가 있는 Objects보다 아래여야 한다.")]
        private string groundSortingLayerName = "ShockWave";
        [SerializeField] private int groundSortingOrder = 0;

        private const float PixelsPerUnit = 32.0f;
        private const float TicksPerSecond = 24.0f;
        private const float GroundSquashY = 0.5f;
        private const float FirstImpactTime = 0.9f;     // 첫 낙하가 닿는 시각(초)
        private const float TailMargin = 0.2f;          // 지속시간 끝에서 마지막 낙하까지 남기는 시간(초)
        private const float MinSpacing = 22.0f;         // 낙하끼리 최소 간격(바닥 거리 환산 px)
        private const int PlaceAttempts = 80;
        private const int FallTicks = 12;
        private const int TeleTicks = 17;
        private const int ImpactTicks = 22;             // 충돌 후 연출이 끝나는 틱(별가루·별 자국까지)
        private const int RingTicks = 10;               // 충격파 고리가 퍼졌다가 토막으로 흩어지는 틱
        private const int LockTicks = 5;                // 닿기 직전 조준 고리가 중심으로 좁혀지는 틱
        private const int SparkleCount = 8;             // 낙하 길에 남는 반짝이 수
        private const float SparkleLife = 9.0f;         // 반짝이 수명(틱)
        private const int DenseActiveCount = 16;        // 예고~여운 구간에 있는 낙하가 이만큼 이상이면 보조 연출을 덜어낸다
        private const float OffsetX = 72.0f;            // 낙하 시작점(충돌점 기준, 오른쪽 위에서 비스듬히)
        private const float OffsetY = -165.0f;          // 화면 아래가 +인 좌표에서 위쪽 = 음수
        private const float FallCurve = 1.6f;

        private const int RowChunkShift = 4;            // Layer.rowChunks 묶음 크기 = 16칸
        private const int RowChunkSize = 1 << RowChunkShift;
        private const int RowChunkCapacity = 64;        // 한 줄이 담는 묶음 수(ulong 비트 수). 이보다 넓은 격자는 묶음 없이 훑는다.
        private const ulong DeBruijn64 = 0x03F79D71B4CB0A89UL;
        private static readonly int[] DeBruijnIndex =
        {
            0, 1, 48, 2, 57, 49, 28, 3, 61, 58, 50, 42, 38, 29, 17, 4,
            62, 55, 59, 36, 53, 51, 43, 22, 45, 39, 33, 30, 24, 18, 12, 5,
            63, 47, 56, 27, 60, 41, 37, 16, 54, 35, 52, 21, 44, 32, 23, 11,
            46, 26, 40, 15, 34, 20, 31, 10, 25, 14, 19, 9, 13, 8, 7, 6,
        };

        private const byte ToneNone = 0;
        private const byte ToneWhite = 1;
        private const byte ToneIce = 2;
        private const byte ToneBlue = 3;
        private const byte ToneDeep = 4;
        private const byte ToneAccent = 5;
        private const byte ToneAccentHi = 6;            // 강조색 밝은 톤(발광 강함): 낙하 머리, 충돌 순간, 고리 앞머리
        // [PlayImpacts] 유성마다 고르는 강조색 세 갈래(기본 / 밝은 톤). 일반 재생은 쓰지 않는다.
        private const byte ToneSky = 7;
        private const byte ToneSkyHi = 8;
        private const byte ToneViolet = 9;
        private const byte ToneVioletHi = 10;
        private const byte ToneGold = 11;
        private const byte ToneGoldHi = 12;
        private const int ToneCount = 13;

        private struct Unit
        {
            public int x;           // 시전자 발밑 기준 화면 픽셀(오른쪽 +)
            public int y;           // 시전자 발밑 기준 화면 픽셀(아래쪽 +)
            public int impactTick;
            public uint seed;
            public bool bBig;
            // [PlayImpacts] 유성마다 다른 낙하(각도·길이·빠르기)와 크기·꾸밈 정도. 일반 재생은 false(아래 값을 쓰지 않는다).
            public bool bVar;
            public float fallX;
            public float fallY;
            public float fallTicks;
            public float scale;
            public byte style;      // StyleSmall / StyleMid / StyleBig
            public byte acc;        // 이 유성의 강조색(ToneSky / ToneViolet / ToneGold)
            public byte accHi;      // 그 밝은 톤
            public float dirX;      // 날아가는 땅 방향(물결이 가는 쪽, 단위 벡터, 화면 아래쪽 +; 화면에 그릴 때 세로는 절반)
            public float dirY;
        }

        // [PlayImpacts] 유성 꾸밈 정도. 크기, 예고 고리, 착지 잔물결 겹 수·내려앉는 별 수, 큰 유성 2단 폭발이 달라진다.
        private const byte StyleSmall = 0;
        private const byte StyleMid = 1;
        private const byte StyleBig = 2;
        // 큰 유성 확률: 몰아치는 박자 정점(같은 때 떨어지는 유성이 가장 많은 순간)일수록 높다(최소 ~ 최소 + 몫). 정점에 큰 유성이 몰려 '터지는' 순간이 생긴다.
        private const float WaveBigChanceMin = 0.04f;
        private const float WaveBigChancePeak = 0.30f;
        private const int WavePeakWindowTicks = 3;     // 같은 때로 세는 틱 폭(앞뒤)
        private const float WaveMidChance = 0.42f;     // 큰 유성 다음 몫(나머지는 작은 유성)
        // 혜성 꼬리: 꼬리 길이 배율, 꼬리에서 떨어져 흩날리는 별가루 수명(틱)·개수
        private const float WaveTailScale = 1.35f;
        private const float WaveSparkleLife = 13.0f;
        private const int WaveSparkleCount = 12;
        // 착지: 첫 섬광 배율, 큰 유성 두 번째 폭발 시작 틱, 별 조각(흩어지는 거리 픽셀·부채꼴 반각 라디안), 미끄러진 빛줄기(틱·길이 픽셀)
        private const float WavePopScale = 1.25f;
        // 착지 충격파 고리 시작·퍼지는 반지름(픽셀, 유성 크기 배율 전). 일반 착지(6 + 34)보다 작게.
        private const float WaveRingStart = 4.0f;
        private const float WaveRingReach = 18.0f;
        private const int WaveSecondBurstTick = 6;
        private const float WaveShardReach = 34.0f;
        private const float WaveShardSpread = 0.75f;
        private const float WaveShardSpreadBig = 1.0f;
        private const float WaveSkidTicks = 8.0f;
        private const float WaveSkidLength = 18.0f;
        // 낙하 목록을 받은 재생은 고리를 덜어 낸 만큼 보조 연출을 늦게 덜어 낸다(동시 진행 수 기준).
        private const int DenseWaveActiveCount = 40;
        // 물결을 따라 옆으로 흐르는 거리(픽셀). 일반 재생의 OffsetX와 같은 기울기다.
        private const float WaveDriftPixels = 72.0f;

        private sealed class Layer
        {
            public PixelQuadBuffer buffer;
            public byte[] cells = new byte[0];
            // 줄마다 칠한 16칸 묶음 표시(비트 c = 칸 16c ~ 16c+15). EmitLayer가 칠한 묶음만 훑게 한다.
            public ulong[] rowChunks = new ulong[0];
            public int minX;
            public int minY;
            public int width;
            public int height;
            public int dirtyMinX;
            public int dirtyMinY;
            public int dirtyMaxX;
            public int dirtyMaxY;
            public int worldMinX;
            public int worldMinY;
            public int worldMaxX;
            public int worldMaxY;
        }

        // 격자와 버퍼는 인스턴스마다 둔다(그리기가 일꾼 스레드에서 돌 수 있다 - ComputeDeferred). 예전에는 모든 인스턴스가 한 벌을 같이 썼고
        // 격자 크기는 가장 최근에 시작한 유성우의 범위로 잡혔으므로(SetupLayers), 그 크기를 정적으로 기억해 두고 매 프레임 자기 격자에 맞춘다.
        private static int sharedLayerMinX;
        private static int sharedLayerMinY;
        private static int sharedLayerMaxX;
        private static int sharedLayerMaxY;
        private Layer groundLayer;
        private Layer airLayer;
        // 일반 재생은 앞의 MaxCount개만 쓴다. 뒤쪽은 낙하 목록을 직접 받는 재생(PlayImpacts)만 쓴다.
        private static readonly Unit[] scratchUnits = new Unit[WaveMaxCount];
        private static readonly int[] FlashArms = { 28, 21, 14, 8, 4 };
        private static readonly int[] PillarHeights = { 46, 32, 18, 8 };
        private static readonly int[] CallArmX = { 12, 9, 5, 2 };
        private static readonly int[] CallArmY = { 4, 3, 2, 1 };

        private readonly Unit[] units = new Unit[WaveMaxCount];
        // [PlayImpacts] 받은 낙하 자리(월드)와 틱. Begin에서 시전자 발밑 기준 픽셀로 옮긴다.
        private readonly Vector2[] givenPositions = new Vector2[WaveMaxCount];
        private readonly int[] givenTicks = new int[WaveMaxCount];
        private Vector2 givenWaveOrigin;
        private readonly int[] givenCrowd = new int[WaveMaxCount];
        private bool bGivenImpacts;
        private readonly Color32[] toneColors = new Color32[ToneCount];

        // 내부 의존성
        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;
        private Mesh airMesh;
        private Mesh groundMesh;
        private ParticleSystemRenderer rootParticleRenderer;

        // 상태 변수
        private bool bInitialized;
        private bool bBeginPending;
        private bool bFirstFrame;
        private bool bPlaySet;
        private float elapsed;
        private float totalLength;
        private float frameTicks = 0.5f;
        private bool bDense;
        private int unitCount;
        private int requestedCount;
        private float requestedDuration;
        private float requestedRadius;
        private int requestedSeed;
        private int requestedTier;
        private int originPixelX;
        private int originPixelY;
        private int groundSortingLayerId;
        private int appliedRootSortingLayerID = int.MinValue;
        private int appliedRootSortingOrder = int.MinValue;
        private int airUploadedVertexCount = -1;
        private ulong airUploadedHash;
        private int groundUploadedVertexCount = -1;
        private ulong groundUploadedHash;
        private Vector3 cullingCenter;
        private Vector3 cullingSize = new Vector3(10.0f, 10.0f, PixelVfxCulling.BoundsDepth);

        // 미뤄 둔 그리기(PixelVfxWorkQueue)가 쓸 값. LateUpdate에서 예전과 같은 시점에 읽어 둔다.
        private int deferredSlot = -1;          // 대기열 자리. -1이면 미뤄 둔 그리기가 없다
        private Vector3 deferredPosition;
        private Matrix4x4 deferredWorldToLocal;
        private bool bDeferredGround;
        private Matrix4x4 deferredGroundWorldToLocal;
        private Vector3 deferredGroundPosition;

        public int ImpactCount => unitCount;

        // 퍼블릭 초기화 및 제어 메서드

        /// <summary>
        /// 낙하 수를 허용 범위로 제한한다. 최소는 ceil(지속시간 x 초당 3), 최대는 MaxCount. 판정 쪽도 같은 함수로 맞춘다.
        /// </summary>
        public static int ClampCount(int _count, float _duration)
        {
            int min = Mathf.Min(MaxCount, Mathf.CeilToInt(Mathf.Max(0.0f, _duration) * MinPerSecond));
            return Mathf.Clamp(_count, min, MaxCount);
        }

        /// <summary>
        /// 이번 재생의 낙하 수/지속시간/범위/시드/단계를 정한다. 풀에서 꺼내져 활성화된 직후(첫 LateUpdate 전)에 호출해야 한다.
        /// 위치는 이 오브젝트의 월드 위치(시전자 발밑)가 낙하 범위 중심이다.
        /// </summary>
        /// <param name="_count">낙하 수(ClampCount로 제한됨)</param>
        /// <param name="_duration">낙하가 이어지는 시간(초)</param>
        /// <param name="_radius">낙하 범위 가로 반지름(월드 유닛)</param>
        /// <param name="_seed">낙하 위치/시각을 정하는 시드. 판정 쪽이 ComputeImpacts에 같은 값을 쓰면 같은 결과를 얻는다.</param>
        /// <param name="_tier">1 씨앗, 2 꽃, 3 나무(강조색과 큰 별 개수)</param>
        public void Play(int _count, float _duration, float _radius, int _seed, int _tier)
        {
            CompleteDeferred();
            requestedDuration = Mathf.Clamp(_duration, MinDuration, MaxDuration);
            requestedCount = ClampCount(_count, requestedDuration);
            requestedRadius = Mathf.Clamp(_radius, 1.0f, 6.0f);
            requestedSeed = _seed;
            requestedTier = Mathf.Clamp(_tier, 1, 3);
            bGivenImpacts = false;
            bPlaySet = true;
        }

        /// <summary>
        /// [새 게임+ 별빛 물결 유성우] 낙하 자리·시각을 직접 받아 그린다(판정 쪽이 정한 목록 그대로). 풀에서 꺼내져 활성화된 직후(첫 LateUpdate 전)에 호출해야 한다.
        /// 자리는 QuantizeImpactPosition, 시각은 QuantizeImpactTime으로 맞춘 값이어야 한다. 이 오브젝트 위치(시전자 발밑)에서는 발동 연출만 난다.
        /// 유성은 _waveOrigin(물결 중심, 월드)에서 멀어지는 쪽, 곧 물결이 퍼지는 쪽으로 비스듬히 떨어진다(꼬리는 물결이 온 쪽을 향한다).
        /// </summary>
        public void PlayImpacts(StarRainImpact[] _impacts, int _count, int _seed, int _tier, Vector2 _waveOrigin)
        {
            givenWaveOrigin = _waveOrigin;
            CompleteDeferred();
            int count = Mathf.Clamp(_count, 0, null != _impacts ? Mathf.Min(_impacts.Length, WaveMaxCount) : 0);
            for (int i = 0; i < count; i++)
            {
                givenPositions[i] = _impacts[i].position;
                givenTicks[i] = Mathf.RoundToInt(_impacts[i].time * TicksPerSecond);
            }

            requestedCount = count;
            requestedSeed = _seed;
            requestedTier = Mathf.Clamp(_tier, 1, 3);
            bGivenImpacts = true;
            bPlaySet = true;
        }

        /// <summary>
        /// 낙하의 충돌 위치/시각을 계산해 돌려준다(이펙트 인스턴스 없이). Play에 같은 인자를 쓰면 이펙트가 그리는 낙하와 정확히 일치한다.
        /// _count는 ClampCount로 제한한 값을 써야 한다. 돌려주는 값은 채운 개수.
        /// </summary>
        public static int ComputeImpacts(Vector3 _origin, int _seed, int _count, float _duration, float _radius, StarRainImpact[] _results)
        {
            float duration = Mathf.Clamp(_duration, MinDuration, MaxDuration);
            int count = ClampCount(_count, duration);
            float radius = Mathf.Clamp(_radius, 1.0f, 6.0f);

            BuildUnits(_seed, count, duration, radius, scratchUnits);

            int originX = Mathf.FloorToInt(_origin.x * PixelsPerUnit);
            int originY = Mathf.FloorToInt(_origin.y * PixelsPerUnit);
            int n = Mathf.Min(count, null != _results ? _results.Length : 0);

            for (int i = 0; i < n; i++)
            {
                _results[i].position = new Vector3((originX + scratchUnits[i].x + 0.5f) / PixelsPerUnit, (originY - scratchUnits[i].y + 0.5f) / PixelsPerUnit, _origin.z);
                _results[i].time = scratchUnits[i].impactTick / TicksPerSecond;
            }

            return n;
        }

        /// <summary>
        /// 이번 재생의 낙하 _index번째 충돌 정보. Begin 이후(첫 LateUpdate 이후)에 유효하다.
        /// </summary>
        public bool TryGetImpact(int _index, out StarRainImpact _impact)
        {
            if (_index < 0 || unitCount <= _index)
            {
                _impact = default;
                return false;
            }

            _impact.position = new Vector3((originPixelX + units[_index].x + 0.5f) / PixelsPerUnit, (originPixelY - units[_index].y + 0.5f) / PixelsPerUnit, transform.position.z);
            _impact.time = units[_index].impactTick / TicksPerSecond;
            return true;
        }

        // 일반 비즈니스 로직 및 내부 메서드

        private void EnsureInitialized()
        {
            if (true == bInitialized) return;
            bInitialized = true;

            groundLayer = new Layer { buffer = new PixelQuadBuffer(1600) };
            airLayer = new Layer { buffer = new PixelQuadBuffer(1600) };

            meshFilter = GetComponent<MeshFilter>();
            meshRenderer = GetComponent<MeshRenderer>();
            rootParticleRenderer = null != transform.parent ? transform.parent.GetComponent<ParticleSystemRenderer>() : null;

            airMesh = CreateMesh(meshFilter, meshRenderer, "VFX_StarRain_Air");

            if (null != groundMeshFilter && null != groundMeshRenderer)
            {
                groundMesh = CreateMesh(groundMeshFilter, groundMeshRenderer, "VFX_StarRain_Ground");
                groundSortingLayerId = SortingLayer.NameToID(groundSortingLayerName);
            }
        }

        private static Mesh CreateMesh(MeshFilter _filter, MeshRenderer _renderer, string _name)
        {
            Mesh mesh = new Mesh { name = _name };
            mesh.MarkDynamic();
            PixelQuadBuffer.ReserveMesh(mesh, 2400);
            _filter.sharedMesh = mesh;

            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.enabled = false;
            return mesh;
        }

        // 풀에서 꺼내져 활성화되면 Play가 불릴 시간을 주기 위해 시작을 첫 LateUpdate로 미룬다.
        private void Begin()
        {
            EnsureInitialized();

            if (false == bPlaySet)
            {
                requestedDuration = defaultDuration;
                requestedCount = ClampCount(Mathf.RoundToInt(defaultDuration * MinPerSecond), defaultDuration);
                requestedRadius = defaultRadius;
                requestedSeed = Time.frameCount * 7919;
                requestedTier = defaultTier;
            }

            elapsed = 0.0f;
            bFirstFrame = true;
            airUploadedVertexCount = -1;
            groundUploadedVertexCount = -1;

            Vector3 pos = transform.position;
            originPixelX = Mathf.FloorToInt(pos.x * PixelsPerUnit);
            originPixelY = Mathf.FloorToInt(pos.y * PixelsPerUnit);

            unitCount = requestedCount;
            if (true == bGivenImpacts)
            {
                BuildGivenUnits();
            }
            else
            {
                BuildUnits(requestedSeed, unitCount, requestedDuration, requestedRadius, units);
            }

            if (3 == requestedTier && false == bGivenImpacts)
            {
                // 큰 별 3개(순서가 고정된 자리). 낙하 목록을 받은 재생은 BuildGivenUnits가 크기를 정한다.
                for (int i = 0; i < unitCount; i++)
                {
                    units[i].bBig = 4 == i || 9 == i || 13 == i || (unitCount > 15 && 0 == i % 5 && 0 < i);
                }
            }

            int maxTick = 0;
            for (int i = 0; i < unitCount; i++)
            {
                if (maxTick < units[i].impactTick) maxTick = units[i].impactTick;
            }

            totalLength = (maxTick + ImpactTicks) / TicksPerSecond + 0.1f;

            SetupTones(requestedTier);
            if (true == bGivenImpacts)
            {
                SetupLayersForUnits();
            }
            else
            {
                SetupLayers(requestedRadius * PixelsPerUnit);
            }
        }

        // [PlayImpacts] 받은 낙하 목록을 시전자 발밑 기준 픽셀로 옮긴다. 씨앗은 일반 재생과 같은 식이다.
        private void BuildGivenUnits()
        {
            uint seedU = unchecked((uint)requestedSeed);
            WaveCrowds(givenTicks, unitCount, givenCrowd, out int crowdMin, out int crowdMax);

            for (int k = 0; k < unitCount; k++)
            {
                units[k].x = Mathf.FloorToInt(givenPositions[k].x * PixelsPerUnit) - originPixelX;
                units[k].y = originPixelY - Mathf.FloorToInt(givenPositions[k].y * PixelsPerUnit);
                units[k].impactTick = givenTicks[k];
                uint s = unchecked(seedU * 100u + (uint)k);
                units[k].seed = s;

                byte style = WaveStyleOf(s, givenCrowd[k], crowdMin, crowdMax);

                // 색: 하늘·보라·금. 큰 유성은 금빛이 가장 잦다.
                float hue = Hash(s, 205u, 7u);
                byte acc;
                if (StyleBig == style) acc = hue < 0.55f ? ToneGold : (hue < 0.8f ? ToneViolet : ToneSky);
                else acc = hue < 0.4f ? ToneSky : (hue < 0.72f ? ToneViolet : ToneGold);
                units[k].acc = acc;
                units[k].accHi = (byte)(acc + 1);
                units[k].style = style;
                units[k].bBig = StyleBig == style;
                units[k].scale = StyleBig == style ? 1.35f : (StyleMid == style ? 1.0f : 0.72f);

                // 낙하: 기울기·길이·빠르기를 조금씩 흔든다(큰 유성은 더 높이서, 더 천천히).
                float tilt = 0.7f + 0.6f * Hash(s, 202u, 7u);
                float drop = 0.85f + 0.3f * Hash(s, 203u, 7u);
                if (StyleBig == style) drop *= 1.12f;
                // 물결이 퍼지는 쪽(땅 방향)으로 날아간다. 땅 방향을 화면에 옮기면 세로가 절반이다(아이소메트릭).
                // 시작점 = 충돌점에서 그 반대쪽으로 WaveDriftPixels만큼 + 위로 -OffsetY만큼.
                Vector2 ground = givenPositions[k] - givenWaveOrigin;
                ground.y *= 2.0f;
                if (ground.sqrMagnitude < 1e-6f) ground = Vector2.right;
                ground.Normalize();
                float drift = WaveDriftPixels * tilt;
                units[k].dirX = ground.x;
                units[k].dirY = -ground.y;
                units[k].fallX = -ground.x * drift;
                units[k].fallY = OffsetY * drop + ground.y * 0.5f * drift;
                units[k].fallTicks = 10.0f + 4.0f * Hash(s, 204u, 7u) + (StyleBig == style ? 2.0f : 0.0f);
                units[k].bVar = true;
            }
        }

        // [PlayImpacts] 같은 때(앞뒤 WavePeakWindowTicks) 떨어지는 유성 수와 그 최소·최대. 많을수록 몰아치는 박자 정점이다.
        private static void WaveCrowds(int[] _ticks, int _count, int[] _crowd, out int _min, out int _max)
        {
            _min = int.MaxValue;
            _max = 0;
            for (int k = 0; k < _count; k++)
            {
                int crowd = 0;
                for (int j = 0; j < _count; j++)
                {
                    if (Mathf.Abs(_ticks[j] - _ticks[k]) <= WavePeakWindowTicks) crowd++;
                }

                _crowd[k] = crowd;
                if (crowd < _min) _min = crowd;
                if (_max < crowd) _max = crowd;
            }
        }

        // [PlayImpacts] 유성 크기: 큰 유성은 드물게(박자 정점일수록 자주), 작은 유성이 가장 많다.
        private static byte WaveStyleOf(uint _s, int _crowd, int _min, int _max)
        {
            float peak = _max > _min ? (_crowd - _min) / (float)(_max - _min) : 0.5f;
            float bigChance = WaveBigChanceMin + WaveBigChancePeak * peak * peak;
            float size = Hash(_s, 201u, 7u);
            return size < bigChance ? StyleBig : (size < bigChance + WaveMidChance ? StyleMid : StyleSmall);
        }

        // [PlayImpacts] 격자를 받은 낙하가 모두 들어가는 크기로 잡는다(발동 연출이 나는 시전자 발밑 포함). 여백은 SetupLayers와 같다.
        private void SetupLayersForUnits()
        {
            int uxMin = 0;
            int uxMax = 0;
            int uyMin = 0;
            int uyMax = 0;
            float fallRight = OffsetX;
            float fallLeft = 0.0f;
            float fallUp = -OffsetY;
            for (int i = 0; i < unitCount; i++)
            {
                if (units[i].fallX < fallLeft) fallLeft = units[i].fallX;
                if (units[i].x < uxMin) uxMin = units[i].x;
                if (uxMax < units[i].x) uxMax = units[i].x;
                if (units[i].y < uyMin) uyMin = units[i].y;
                if (uyMax < units[i].y) uyMax = units[i].y;
                if (fallRight < units[i].fallX) fallRight = units[i].fallX;
                if (fallUp < -units[i].fallY) fallUp = -units[i].fallY;
            }

            int minX = uxMin + Mathf.FloorToInt(fallLeft) - 90;
            int maxX = uxMax + Mathf.CeilToInt(fallRight) + 90;
            int minY = uyMin - Mathf.CeilToInt(fallUp) - 90;
            int maxY = uyMax + 50;

            sharedLayerMinX = minX;
            sharedLayerMinY = minY;
            sharedLayerMaxX = maxX;
            sharedLayerMaxY = maxY;

            float centerX = originPixelX + (minX + maxX) * 0.5f;
            float centerY = originPixelY - (minY + maxY) * 0.5f;
            cullingCenter = new Vector3(centerX / PixelsPerUnit, centerY / PixelsPerUnit, transform.position.z);
            cullingSize = new Vector3((maxX - minX) / PixelsPerUnit, (maxY - minY) / PixelsPerUnit, PixelVfxCulling.BoundsDepth);
        }

        private void SetupTones(int _tier)
        {
            // (기본색 x 발광 배율). 알파 = (배율 - 1.2) / 4.8. 한 색 계열 최대 3톤.
            toneColors[ToneWhite] = new Color32(255, 255, 255, 74);
            toneColors[ToneIce] = new Color32(140, 199, 235, 13);
            toneColors[ToneBlue] = new Color32(77, 133, 255, 0);
            toneColors[ToneDeep] = new Color32(43, 71, 184, 0);

            // 강조색 2톤(기본 / 밝은 톤). 블룸에서 흰색으로 날아가지 않도록 채도를 높게 두고 발광은 흰색보다 약하게 둔다.
            // 씨앗은 기본 톤을 예전처럼 옅은 푸른색으로 두고 밝은 톤만 청록으로 더한다(청록을 푸른 계열로 보면 이 계열만 4톤이다).
            if (1 == _tier)
            {
                toneColors[ToneAccent] = toneColors[ToneIce];
                toneColors[ToneAccentHi] = new Color32(110, 232, 255, 18);
            }
            else if (2 == _tier)
            {
                toneColors[ToneAccent] = new Color32(150, 90, 255, 0);
                toneColors[ToneAccentHi] = new Color32(205, 150, 255, 18);
            }
            else
            {
                toneColors[ToneAccent] = new Color32(255, 120, 30, 0);
                toneColors[ToneAccentHi] = new Color32(255, 200, 60, 18);
            }

            // [PlayImpacts] 유성마다 고르는 별빛 세 갈래. 기본 톤은 채도를 높게 둔다.
            // 하늘·보라는 밝은 초록 위에서도 묻히지 않게, 밝은 톤도 흰색에 가깝지 않게(블룸에서 하얗게 날아가지 않게) 진하게 잡는다.
            // 밝은 톤도 발광은 기본(배율 1.2)으로 둔다. 1.5배면 고리·줄기가 흰색으로 날아가 유성 색이 보이지 않는다(흰빛은 머리·첫 섬광만).
            toneColors[ToneSky] = new Color32(25, 150, 255, 0);
            toneColors[ToneSkyHi] = new Color32(85, 210, 255, 0);
            toneColors[ToneViolet] = new Color32(150, 55, 255, 0);
            toneColors[ToneVioletHi] = new Color32(200, 120, 255, 0);
            toneColors[ToneGold] = new Color32(255, 155, 20, 0);
            toneColors[ToneGoldHi] = new Color32(255, 215, 80, 0);
        }

        private void SetupLayers(float _radiusPx)
        {
            float ry = _radiusPx * GroundSquashY;
            int minX = -Mathf.CeilToInt(_radiusPx) - 90;
            int maxX = Mathf.CeilToInt(_radiusPx + OffsetX) + 90;
            int minY = -Mathf.CeilToInt(-OffsetY + ry) - 90;
            int maxY = Mathf.CeilToInt(ry) + 50;

            // 격자 크기는 모든 인스턴스가 같이 쓴다(예전의 공용 격자와 같다). 자기 격자에는 LateUpdate가 매 프레임 맞춘다.
            sharedLayerMinX = minX;
            sharedLayerMinY = minY;
            sharedLayerMaxX = maxX;
            sharedLayerMaxY = maxY;

            // 화면 밖 판단 범위(시전자 발밑 기준 월드 유닛). y는 위쪽이 +이므로 부호를 뒤집는다.
            float centerX = originPixelX + (minX + maxX) * 0.5f;
            float centerY = originPixelY - (minY + maxY) * 0.5f;
            cullingCenter = new Vector3(centerX / PixelsPerUnit, centerY / PixelsPerUnit, transform.position.z);
            cullingSize = new Vector3((maxX - minX) / PixelsPerUnit, (maxY - minY) / PixelsPerUnit, PixelVfxCulling.BoundsDepth);
        }

        private static void PrepareLayer(Layer _layer, int _minX, int _minY, int _maxX, int _maxY)
        {
            _layer.minX = _minX;
            _layer.minY = _minY;
            _layer.width = _maxX - _minX + 1;
            _layer.height = _maxY - _minY + 1;

            int needed = _layer.width * _layer.height;
            if (_layer.cells.Length < needed) _layer.cells = new byte[needed];
            if (_layer.rowChunks.Length < _layer.height) _layer.rowChunks = new ulong[_layer.height];

            ResetDirty(_layer);
        }

        private static void ResetDirty(Layer _layer)
        {
            _layer.dirtyMinX = int.MaxValue;
            _layer.dirtyMinY = int.MaxValue;
            _layer.dirtyMaxX = int.MinValue;
            _layer.dirtyMaxY = int.MinValue;
        }

        // ---------- 해시 / 배치 ----------

        // 상태 없는 해시. 프레임마다 같은 입력이면 같은 값(0~1)이라 입자가 떨리지 않는다.
        private static float Hash(uint _a, uint _b, uint _c)
        {
            uint v = 2166136261u;
            v = unchecked((v ^ _a) * 16777619u);
            v = unchecked((v ^ _b) * 16777619u);
            v = unchecked((v ^ _c) * 16777619u);
            return v / 4294967295.0f;
        }

        private static float Hash(uint _a, uint _b, uint _c, uint _d)
        {
            uint v = 2166136261u;
            v = unchecked((v ^ _a) * 16777619u);
            v = unchecked((v ^ _b) * 16777619u);
            v = unchecked((v ^ _c) * 16777619u);
            v = unchecked((v ^ _d) * 16777619u);
            return v / 4294967295.0f;
        }

        // 낙하 위치/시각을 시드로 정한다(ComputeImpacts와 Begin이 같은 함수를 쓴다).
        private static void BuildUnits(int _seed, int _count, float _duration, float _radius, Unit[] _units)
        {
            float rangeX = _radius * PixelsPerUnit;
            float rangeY = rangeX * GroundSquashY;
            float span = Mathf.Max(0.5f, _duration - FirstImpactTime - TailMargin);

            // 낙하가 많으면 간격을 줄인다(범위 안에 모두 놓이도록). 거리는 바닥 비율로 환산한 값이다.
            float spacing = Mathf.Min(MinSpacing, 1.55f * rangeX / Mathf.Sqrt(Mathf.Max(1, _count)));

            uint seedU = unchecked((uint)_seed);
            int placed = 0;

            for (int k = 0; k < _count; k++)
            {
                float x = 0.0f;
                float y = 0.0f;
                float currentSpacing = spacing;

                for (int a = 0; a < PlaceAttempts; a++)
                {
                    if (0 < a && 0 == a % 20) currentSpacing *= 0.9f;

                    float ang = Hash(seedU, (uint)k, (uint)a, 1u) * 2.0f * Mathf.PI;
                    float r = Mathf.Sqrt(Hash(seedU, (uint)k, (uint)a, 2u));
                    x = Mathf.Cos(ang) * r * rangeX;
                    y = Mathf.Sin(ang) * r * rangeY;

                    if (Mathf.Abs(x) < 14.0f && Mathf.Abs(y) < 9.0f) continue;

                    bool bFree = true;
                    for (int p = 0; p < placed; p++)
                    {
                        float dx = x - _units[p].x;
                        float dy = (y - _units[p].y) * 2.0f;
                        if (Mathf.Sqrt(dx * dx + dy * dy) <= currentSpacing)
                        {
                            bFree = false;
                            break;
                        }
                    }

                    if (true == bFree) break;
                }

                _units[k].x = Mathf.RoundToInt(x);
                _units[k].y = Mathf.RoundToInt(y);
                float t = FirstImpactTime + span * (k + Hash(seedU, (uint)k, 3u) * 0.8f) / _count;
                _units[k].impactTick = Mathf.RoundToInt(t * TicksPerSecond);
                _units[k].seed = unchecked(seedU * 100u + (uint)k);
                _units[k].bBig = false;
                _units[k].bVar = false;
                placed++;
            }
        }

        // ---------- 그리기 도우미 ----------

        private static void Plot(Layer _layer, int _sx, int _sy, byte _tone)
        {
            int gx = _sx - _layer.minX;
            int gy = _sy - _layer.minY;
            if (gx < 0 || _layer.width <= gx || gy < 0 || _layer.height <= gy) return;

            _layer.cells[gy * _layer.width + gx] = _tone;
            _layer.rowChunks[gy] |= 1UL << (gx >> RowChunkShift);

            if (gx < _layer.dirtyMinX) _layer.dirtyMinX = gx;
            if (gy < _layer.dirtyMinY) _layer.dirtyMinY = gy;
            if (_layer.dirtyMaxX < gx) _layer.dirtyMaxX = gx;
            if (_layer.dirtyMaxY < gy) _layer.dirtyMaxY = gy;
        }

        private static void P(Layer _layer, float _x, float _y, byte _tone)
        {
            Plot(_layer, Mathf.RoundToInt(_x), Mathf.RoundToInt(_y), _tone);
        }

        private static void Plus(Layer _layer, float _x, float _y, byte _tone, int _r)
        {
            P(_layer, _x, _y, _tone);
            for (int k = 1; k <= _r; k++)
            {
                P(_layer, _x + k, _y, _tone);
                P(_layer, _x - k, _y, _tone);
                P(_layer, _x, _y + k, _tone);
                P(_layer, _x, _y - k, _tone);
            }
        }

        private static void XMark(Layer _layer, float _x, float _y, byte _tone)
        {
            P(_layer, _x, _y, _tone);
            P(_layer, _x + 1, _y + 1, _tone);
            P(_layer, _x - 1, _y + 1, _tone);
            P(_layer, _x + 1, _y - 1, _tone);
            P(_layer, _x - 1, _y - 1, _tone);
        }

        // 굵기가 줄어드는 도트 별: 중심 3x3, 팔 앞쪽은 2px 두께, 끝은 1px
        private static void DotStar(Layer _layer, float _fx, float _fy, int _arm, byte _core, byte _tip)
        {
            if (_arm <= 0) return;

            int x = Mathf.RoundToInt(_fx);
            int y = Mathf.RoundToInt(_fy);

            for (int j = -1; j <= 1; j++)
            {
                for (int i = -1; i <= 1; i++) Plot(_layer, x + i, y + j, _core);
            }

            int coreEnd = Mathf.Max(2, _arm / 3);
            for (int k = 2; k <= _arm; k++)
            {
                byte tone = k <= coreEnd ? _core : _tip;
                bool bThick = k <= _arm * 0.5f;

                for (int s = -1; s <= 1; s += 2)
                {
                    Plot(_layer, x + s * k, y, tone);
                    Plot(_layer, x, y + s * k, tone);
                    if (true == bThick)
                    {
                        Plot(_layer, x + s * k, y - 1, tone);
                        Plot(_layer, x - 1, y + s * k, tone);
                    }
                }
            }
        }

        // 바닥에 눕힌 별(가로 팔이 길고 세로 팔은 절반). 쿼터뷰 바닥면.
        private static void FlatStar(Layer _layer, int _x, int _y, int _ax, int _ay, byte _tone)
        {
            Plot(_layer, _x, _y, _tone);
            for (int k = 1; k <= _ax; k++)
            {
                Plot(_layer, _x + k, _y, _tone);
                Plot(_layer, _x - k, _y, _tone);
            }

            for (int k = 1; k <= _ay; k++)
            {
                Plot(_layer, _x, _y + k, _tone);
                Plot(_layer, _x, _y - k, _tone);
            }
        }

        private static void LinePx(Layer _layer, float _x0, float _y0, float _x1, float _y1, byte _tone, int _w)
        {
            int n = (int)Mathf.Max(Mathf.Abs(_x1 - _x0), Mathf.Abs(_y1 - _y0));
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)Mathf.Max(1, n);
                float x = _x0 + (_x1 - _x0) * t;
                float y = _y0 + (_y1 - _y0) * t;
                P(_layer, x, y, _tone);
                if (2 <= _w) P(_layer, x + 1, y, _tone);
                if (3 <= _w)
                {
                    P(_layer, x - 1, y, _tone);
                    P(_layer, x, y + 1, _tone);
                }
            }
        }

        private static float EaseOutQuart(float _u)
        {
            float u = Mathf.Clamp01(_u);
            float v = 1.0f - u;
            return 1.0f - v * v * v * v;
        }

        // 대각선 네 팔(별 섬광의 X자 보조 팔). 중심 3x3은 DotStar가 칠하므로 2px부터 그린다.
        private static void DiagArms(Layer _layer, int _x, int _y, int _len, byte _tone)
        {
            for (int k = 2; k <= _len; k++)
            {
                Plot(_layer, _x + k, _y + k, _tone);
                Plot(_layer, _x - k, _y + k, _tone);
                Plot(_layer, _x + k, _y - k, _tone);
                Plot(_layer, _x - k, _y - k, _tone);
            }
        }

        // 채운 바닥 타원. 줄마다 가로로 이어지므로 쿼드가 줄 수만큼만 나온다.
        private static void FillEllipse(Layer _layer, int _cx, int _cy, float _rx, float _ry, byte _tone)
        {
            int iy = (int)_ry;
            float ry = Mathf.Max(0.5f, _ry);

            for (int j = -iy; j <= iy; j++)
            {
                float ey = j / ry;
                int half = (int)(_rx * Mathf.Sqrt(Mathf.Max(0.0f, 1.0f - ey * ey)));
                for (int i = -half; i <= half; i++) Plot(_layer, _cx + i, _cy + j, _tone);
            }
        }

        private const int RingSegments = 24;

        // 바닥 타원 고리(1px 선). 둘레를 RingSegments 토막으로 나눠 _keep(0~1)보다 해시가 큰 토막은 비운다 -
        // keep을 줄이면 고리가 토막으로 끊어지며 흩어진다. 토막 번호는 각도로 정해 고리가 커져도 같은 토막이 비어 있다.
        // 사분면 하나만 삼각함수로 계산하고 나머지는 대칭으로 찍는다.
        private static void Ring(Layer _layer, float _cx, float _cy, float _rx, float _ry, byte _tone, float _keep, uint _s, uint _salt)
        {
            if (_rx < 1.0f)
            {
                P(_layer, _cx, _cy, _tone);
                return;
            }

            const int segPerQuadrant = RingSegments / 4;
            int quarter = Mathf.Max(2, Mathf.CeilToInt(0.5f * Mathf.PI * _rx));
            bool bAll = 1.0f <= _keep;

            for (int k = 0; k <= quarter; k++)
            {
                float ang = 0.5f * Mathf.PI * k / quarter;
                float ox = Mathf.Cos(ang) * _rx;
                float oy = Mathf.Sin(ang) * _ry;
                int seg = Mathf.Min(segPerQuadrant - 1, k * segPerQuadrant / quarter);

                // 사분면 0 (+,+) / 1 (-,+) / 2 (-,-) / 3 (+,-)
                if (true == bAll || Hash(_s, (uint)seg, _salt) <= _keep) P(_layer, _cx + ox, _cy + oy, _tone);
                if (true == bAll || Hash(_s, (uint)(segPerQuadrant + seg), _salt) <= _keep) P(_layer, _cx - ox, _cy + oy, _tone);
                if (true == bAll || Hash(_s, (uint)(2 * segPerQuadrant + seg), _salt) <= _keep) P(_layer, _cx - ox, _cy - oy, _tone);
                if (true == bAll || Hash(_s, (uint)(3 * segPerQuadrant + seg), _salt) <= _keep) P(_layer, _cx + ox, _cy - oy, _tone);
            }
        }

        // ---------- 낙하 한 개 ----------

        private static void FallPosition(in Unit _m, float _u, out float _x, out float _y)
        {
            float f = 1.0f - Mathf.Pow(Mathf.Max(0.0f, _u), FallCurve);
            if (true == _m.bVar)
            {
                _x = _m.x + _m.fallX * f;
                _y = _m.y + _m.fallY * f;
                return;
            }

            _x = _m.x + OffsetX * f;
            _y = _m.y + OffsetY * f;
        }

        // 낙하에 걸리는 틱(일반 재생은 FallTicks)
        private static float FallTicksOf(in Unit _m)
        {
            return true == _m.bVar ? _m.fallTicks : FallTicks;
        }

        private void DrawUnit(in Unit _m, float _ft)
        {
            Layer g = groundLayer;
            Layer a = airLayer;
            float dt = _ft - _m.impactTick;

            // 아직 예고 전이거나 연출이 모두 끝난 낙하는 건너뛴다.
            if (dt < -TeleTicks || ImpactTicks <= dt) return;

            int tick = (int)_ft;
            int dti = Mathf.FloorToInt(dt);
            uint s = _m.seed;

            float fallTicks = FallTicksOf(_m);
            if (dt < 0.0f)
            {
                if (true == _m.bVar) DrawWaveTelegraph(g, _m, tick, dt, s);
                else DrawTelegraph(g, _m, tick, dt, s, bDense);
            }
            if (-fallTicks <= dt && dt < 0.0f) DrawFall(a, _m, tick, dt);
            if (-fallTicks <= dt && dt < (true == _m.bVar ? WaveSparkleLife : SparkleLife)) DrawFallSparkles(a, _m, tick, dt, s, bDense);
            if (0.0f <= dt) DrawImpact(g, a, _m, tick, dt, dti, s);
        }

        // [PlayImpacts] 예고. 물결이 이미 예고 역할을 하므로 줄무늬 원판·조준 고리 없이 가볍게 둔다.
        //   작은 유성: 닿기 직전 작은 별 표식만 깜박인다. 중간: 푸른 점선 고리가 옅게 차오른다. 큰 유성: 점선 고리 + 좁혀지는 조준 고리.
        private static void DrawWaveTelegraph(Layer _g, in Unit _m, int _tick, float _dt, uint _s)
        {
            float u = (_dt + TeleTicks) / TeleTicks;

            if (StyleSmall == _m.style)
            {
                if (u < 0.6f || (u < 0.9f && 0 != (_tick + (int)(_s & 1u)) % 2)) return;
                Plus(_g, _m.x, _m.y, 0.9f < u ? ToneWhite : ToneIce, 0.9f < u ? 2 : 1);
                return;
            }

            float inv = 1.0f - u;
            float rx = (5.0f + 8.0f * (1.0f - inv * inv)) * _m.scale;
            float ry = rx * 0.5f;
            int ph = _tick / 2;
            byte tone = u < 0.5f ? ToneDeep : (u < 0.85f ? ToneBlue : ToneIce);

            const int ringDots = 20;
            float keep = 0.25f + 0.55f * u;
            for (int i = 0; i < ringDots; i++)
            {
                if (keep < Hash(_s, (uint)i, 41u)) continue;
                float ang = 2.0f * Mathf.PI * (i + ph * 0.5f) / ringDots;
                P(_g, _m.x + Mathf.Cos(ang) * rx, _m.y + Mathf.Sin(ang) * ry, tone);
            }

            if (StyleBig == _m.style)
            {
                float lockT = _dt + LockTicks;
                if (0.0f <= lockT)
                {
                    float lu = lockT / LockTicks;
                    float lr = Mathf.Lerp(rx + 14.0f, rx * 0.4f, lu * lu);
                    Ring(_g, _m.x, _m.y, lr, lr * 0.5f, 0 == _tick % 2 ? _m.accHi : _m.acc, 0.75f, _s, 43u);
                }
            }

            if (0.55f < u && (0 == _tick % 2 || 0.8f < u))
            {
                Plus(_g, _m.x, _m.y, u < 0.85f ? ToneIce : ToneWhite, 1 + (int)(u * 2.0f));
            }
        }

        // 예고: 줄무늬 원판 + 점선 고리 + 중심 별 표식(커짐), 닿기 직전에는 조준 고리가 바깥에서 중심으로 좁혀진다. 불투명 픽셀만 쓴다.
        // 낙하가 몰릴 때(_bDense)는 원판을 빼고 고리와 표식만 그린다.
        private static void DrawTelegraph(Layer _g, in Unit _m, int _tick, float _dt, uint _s, bool _bDense)
        {
            float u = (_dt + TeleTicks) / TeleTicks;
            float inv = 1.0f - u;
            float rx = 7.0f + 11.0f * (1.0f - inv * inv);
            float ry = rx * 0.5f;

            byte tone = u < 0.45f ? ToneBlue : (u < 0.8f ? ToneIce : ToneAccent);
            if (0.9f < u && 0 == _tick % 2) tone = ToneWhite;
            byte disc = u < 0.5f ? ToneDeep : (u < 0.8f ? ToneBlue : ToneIce);
            int ph = _tick / 2;

            // 원판: 세 줄에 한 줄 칠한 가로 줄무늬가 위로 흘러간다. 줄마다 가로로 이어져 쿼드가 줄 수만큼만 나온다.
            int iy = (int)ry;
            float irx = rx - 1.0f;
            float iry = Mathf.Max(0.5f, ry - 0.5f);

            for (int j = -iy; j <= iy && false == _bDense; j++)
            {
                if (0 != ((j + ph) % 3 + 3) % 3) continue;

                float ey = j / iry;
                int half = (int)(irx * Mathf.Sqrt(Mathf.Max(0.0f, 1.0f - ey * ey)));
                for (int i = -half; i <= half; i++) Plot(_g, _m.x + i, _m.y + j, disc);
            }

            float lockT = _dt + LockTicks;
            if (0.0f <= lockT)
            {
                float lu = lockT / LockTicks;
                float lr = Mathf.Lerp(rx + 16.0f, rx * 0.4f, lu * lu);
                Ring(_g, _m.x, _m.y, lr, lr * 0.5f, 0 == _tick % 2 ? ToneAccentHi : ToneAccent, 1.0f, _s, 43u);
            }

            const int ringDots = 26;
            float keep = 0.5f + 0.5f * u;
            for (int i = 0; i < ringDots; i += true == _bDense ? 2 : 1)
            {
                if (keep < Hash(_s, (uint)i, 41u)) continue;
                float ang = 2.0f * Mathf.PI * (i + ph * 0.5f) / ringDots;
                P(_g, _m.x + Mathf.Cos(ang) * rx, _m.y + Mathf.Sin(ang) * ry, tone);
            }

            int arm = 2 + (int)(u * 4.0f);
            if (0 == _tick % 2 || 0.6f < u)
            {
                Plus(_g, _m.x, _m.y, u < 0.8f ? ToneIce : ToneWhite, arm);
                if (0.5f < u) XMark(_g, _m.x, _m.y, ToneBlue);
            }
        }

        // 낙하: 머리가 한 프레임 동안 지나간 길을 굵은 흰 선으로 이어 끊김을 없앤다. 꼬리는 흰색 -> 강조색 2톤 -> 옅은 푸른색 -> 점선 순서로
        // 가늘어진다(푸른 바닥에서도 보이도록 강조색 구간을 길게 둔다). 머리는 십자 별 + 대각 팔이고, 닿기 직전 한 틱은 더 크게 번쩍인다.
        private void DrawFall(Layer _a, in Unit _m, int _tick, float _dt)
        {
            float fallTicks = FallTicksOf(_m);
            float u = (_dt + fallTicks) / fallTicks;
            // [PlayImpacts] 유성 크기만큼 꼬리 길이·머리 크기를 줄이거나 늘린다(일반 재생은 1).
            float sc = true == _m.bVar ? _m.scale : 1.0f;
            float tailLimit = (true == bDense ? 34.0f : 92.0f) * sc;
            // [PlayImpacts] 그 유성의 강조색, 혜성처럼 긴 꼬리(색 구간도 같은 배율로 늘린다)
            byte acc = ToneAccent;
            byte accHi = ToneAccentHi;
            float toneStretch = 1.0f;
            if (true == _m.bVar)
            {
                acc = _m.acc;
                accHi = _m.accHi;
                toneStretch = sc * WaveTailScale;
                tailLimit *= WaveTailScale;
            }

            FallPosition(_m, u, out float hx, out float hy);
            FallPosition(_m, u - frameTicks / fallTicks, out float px0, out float py0);
            float sweep = Mathf.Sqrt((hx - px0) * (hx - px0) + (hy - py0) * (hy - py0));

            float prevX = hx;
            float prevY = hy;
            float dist = 0.0f;

            for (int j = 1; ; j++)
            {
                float uj = u - j * 0.012f;
                if (uj < 0.0f) break;

                FallPosition(_m, uj, out float px, out float py);
                dist += Mathf.Sqrt((px - prevX) * (px - prevX) + (py - prevY) * (py - prevY));

                float d = dist - sweep;
                // 낙하가 몰릴 때는 강조색 구간까지만 그려 꼬리를 짧게 한다
                if (tailLimit < d) break;

                float td = true == _m.bVar ? d / toneStretch : d;
                byte tone;
                int w;
                if (td <= 0.0f) { tone = ToneWhite; w = 3; }
                else if (td <= 14.0f) { tone = accHi; w = 3; }
                else if (td <= 34.0f) { tone = acc; w = 2; }
                else if (td <= 56.0f) { tone = ToneIce; w = 2; }
                else { tone = ToneBlue; w = 1; }

                // 꼬리 끝은 점선
                if (56.0f < td && 0 != (j + _tick) % 2)
                {
                    prevX = px;
                    prevY = py;
                    continue;
                }

                LinePx(_a, prevX, prevY, px, py, tone, w);
                prevX = px;
                prevY = py;
            }

            bool bFlare = -1.5f < _dt;
            int arm = true == bFlare ? 12 : (u < 0.85f ? 7 : 9);
            int diag = true == bFlare ? 5 : 3;
            if (true == _m.bVar)
            {
                // 머리 별이 틱마다 0 → 1 → 2 → 1 칸씩 커졌다 작아지며 반짝인다(유성마다 박자가 어긋난다).
                int pulse = (int)((_tick + (_m.seed & 3u)) & 3);
                arm = Mathf.Max(4, Mathf.RoundToInt(arm * sc)) + (3 == pulse ? 1 : pulse);
                diag = Mathf.Max(2, Mathf.RoundToInt(diag * sc));
            }

            int ix = Mathf.RoundToInt(hx);
            int iy = Mathf.RoundToInt(hy);
            DotStar(_a, ix, iy, arm, ToneWhite, accHi);
            DiagArms(_a, ix, iy, diag, acc);
        }

        // 낙하 머리가 지나간 자리에 반짝이가 남는다. 자리는 고정이고 살짝 가라앉으며 깜박이다 사라진다(충돌 뒤에도 남은 수명만큼 이어진다).
        private static void DrawFallSparkles(Layer _a, in Unit _m, int _tick, float _dt, uint _s, bool _bDense)
        {
            float fallTicks = FallTicksOf(_m);
            float headU = (_dt + fallTicks) / fallTicks;
            // [PlayImpacts] 작은 유성은 반짝이를 절반만 남긴다. 나머지는 꼬리에서 별가루가 더 많이 떨어져 나와 흩날리며 흘러내리고 오래 남는다.
            int step = true == _bDense || (true == _m.bVar && StyleSmall == _m.style) ? 2 : 1;
            int count = SparkleCount;
            float life = SparkleLife;
            byte acc = ToneAccent;
            byte accHi = ToneAccentHi;
            if (true == _m.bVar)
            {
                acc = _m.acc;
                accHi = _m.accHi;
                life = WaveSparkleLife;
                if (StyleSmall != _m.style) count = WaveSparkleCount;
            }

            // 낙하가 몰릴 때는 절반만 남긴다
            for (int i = 0; i < count; i += step)
            {
                // 머리가 이 자리(진행률 su)를 지난 뒤 흐른 틱
                float su = 0.1f + 0.8f * (i + Hash(_s, (uint)i, 51u) * 0.6f) / count;
                float age = (headU - su) * fallTicks;
                if (age < 0.0f || life <= age) continue;
                if ((true == _m.bVar ? life * 0.55f : SparkleLife * 0.55f) < age && 0 != (_tick + i) % 2) continue;

                FallPosition(_m, su, out float x, out float y);
                x += (Hash(_s, (uint)i, 52u) - 0.5f) * 10.0f;
                if (true == _m.bVar)
                {
                    // 흩날림: 좌우로 흔들리며 점점 빨리 흘러내린다.
                    x += Mathf.Sin(age * 0.55f + i * 1.7f) * (1.0f + age * 0.25f);
                    y += (Hash(_s, (uint)i, 53u) - 0.5f) * 6.0f + age * (0.9f + age * 0.06f);
                }
                else
                {
                    y += (Hash(_s, (uint)i, 53u) - 0.5f) * 6.0f + age * 0.6f;
                }

                byte tone = age < (true == _m.bVar ? 1.0f : 2.0f) ? ToneWhite : (0 == i % 3 ? accHi : acc);
                if (age < 3.0f || 0 == (_tick + i) % 4) Plus(_a, x, y, tone, age < 4.0f && 0 == i % 2 ? 2 : 1);
                else P(_a, x, y, tone);
            }
        }

        private void DrawImpact(Layer _g, Layer _a, in Unit _m, int _tick, float _dt, int _dti, uint _s)
        {
            // [PlayImpacts] 별빛 물결 유성우는 물결에 어울리는 착지(잔물결 + 내려앉는 별)를 따로 그린다.
            if (true == _m.bVar)
            {
                DrawWaveLanding(_g, _a, _m, _tick, _dt, _dti, _s);
                return;
            }

            float sc = true == _m.bBig ? 1.4f : 1.0f;

            int x = _m.x;
            int y = _m.y;

            // 충돌 순간 바닥 섬광: 첫 틱은 흰 타원, 다음 틱은 강조색으로 줄어든다
            if (_dti < 2)
            {
                FillEllipse(_g, x, y, (13.0f - 5.0f * _dti) * sc, (6.5f - 2.5f * _dti) * sc, 0 == _dti ? ToneWhite : ToneAccentHi);
            }

            // 별 섬광 5단계(24Hz): 십자 팔 + 대각 팔
            if (_dti < FlashArms.Length)
            {
                int arm = (int)(FlashArms[_dti] * sc);
                DotStar(_a, x, y - 1, arm, ToneWhite, ToneAccentHi);
                DiagArms(_a, x, y - 1, (int)(arm * 0.42f), _dti < 2 ? ToneWhite : ToneAccentHi);
            }

            // 빛기둥 4단계: 흰 심지 + 강조색 테두리, 꼭대기에 작은 별
            if (_dti < PillarHeights.Length)
            {
                int hh = (int)(PillarHeights[_dti] * sc);
                int wd = _dti < 2 ? 2 : 1;
                for (int yy = 0; yy < hh; yy++)
                {
                    int w = yy < hh * 0.6f ? wd : 1;
                    for (int xx = -w; xx <= w; xx++)
                    {
                        Plot(_a, x + xx, y - 2 - yy, Mathf.Abs(xx) < w || yy < 3 ? ToneWhite : ToneAccentHi);
                    }
                }

                Plus(_a, x, y - 3 - hh, ToneAccentHi, 2 - Mathf.Min(1, _dti / 2));
            }

            // 충격파 고리(바닥): 빠르게 퍼진 뒤 토막으로 끊어지며 흩어진다. 안쪽에 옅은 고리를 하나 더 붙여 두껍게 보인다.
            if (_dt < RingTicks)
            {
                float u = _dt / RingTicks;
                float r = (6.0f + 34.0f * EaseOutQuart(u)) * sc;
                float keep = u < 0.45f ? 1.0f : 1.0f - (u - 0.45f) / 0.55f;
                byte lead = u < 0.15f ? ToneWhite : (u < 0.6f ? ToneAccentHi : ToneAccent);
                Ring(_g, x, y, r, r * 0.5f, lead, keep, _s, 61u);
                if (u < 0.6f && false == bDense) Ring(_g, x, y, r - 1.5f, (r - 1.5f) * 0.5f, ToneAccent, keep, _s, 61u);
            }

            // 2차 고리: 조금 늦게, 작게 퍼진다(낙하가 몰릴 때는 생략)
            float dt2 = _dt - 3.0f;
            if (false == bDense && 0.0f <= dt2 && dt2 < RingTicks - 2)
            {
                float u2 = dt2 / (RingTicks - 2);
                float r2 = (4.0f + 20.0f * EaseOutQuart(u2)) * sc;
                Ring(_g, x, y, r2, r2 * 0.5f, u2 < 0.5f ? ToneAccentHi : ToneAccent, 1.0f - u2 * 0.8f, _s, 63u);
            }

            // 바닥 방사 줄기: 8방향 같은 길이, 일정한 토막이 같은 속도로 뻗었다가 끝에서 한꺼번에 줄어든다
            if (_dt < 8.0f)
            {
                float u = _dt / 8.0f;
                float len = 30.0f * sc;
                float head = EaseOutQuart(Mathf.Min(1.0f, u / 0.6f)) * len;
                const float seg = 11.0f;
                float tail = u <= 0.6f ? Mathf.Max(0.0f, head - seg) : head - seg * (1.0f - (u - 0.6f) / 0.4f);

                // 낙하가 몰릴 때는 가로·세로 4방향만
                for (int k = 0; k < 8; k += true == bDense ? 2 : 1)
                {
                    float ang = k * Mathf.PI * 0.25f;
                    float dx = Mathf.Cos(ang);
                    float dy = Mathf.Sin(ang) * 0.5f;
                    int from = (int)Mathf.Max(0.0f, tail);
                    int to = (int)head;

                    for (int i = from; i <= to; i++)
                    {
                        float d = head - i;
                        byte tone = d < 2.0f ? ToneWhite : (d < 6.0f ? ToneAccentHi : ToneAccent);
                        P(_g, x + dx * i, y + dy * i, tone);
                    }
                }
            }

            // 파편 별 10개: 사방으로 포물선을 그리며 튀었다가 떨어진다. 먼 것(십자)과 가까운 것(X자) 두 패턴.
            for (int i = 0; i < 10; i++)
            {
                bool bFar = 0 == i % 2;
                int life = bFar ? 15 : 12;
                if (life <= _dt) continue;
                if (life - 3 <= _dt && 0 != (_tick + i) % 2) continue;

                float ang = (i + 0.5f) * Mathf.PI * 0.2f + (Hash(_s, (uint)i, 71u) - 0.5f) * 0.35f;
                float spd = (bFar ? 100.0f : 64.0f) * (0.85f + 0.3f * Hash(_s, (uint)i, 72u));
                float vz = bFar ? 190.0f : 140.0f;
                float ts = _dt / TicksPerSecond;
                float gx = x + Mathf.Cos(ang) * spd * ts * sc;
                float gy = y + Mathf.Sin(ang) * spd * ts * 0.5f * sc;
                float z = Mathf.Max(0.0f, vz * ts - 0.5f * 620.0f * ts * ts);
                byte tone = _dt < 4.0f ? ToneWhite : (bFar ? ToneAccentHi : ToneAccent);

                if (true == bFar) Plus(_a, gx, gy - z, tone, _dt < 6.0f ? 2 : 1);
                else XMark(_a, gx, gy - z, tone);
            }

            // 별가루 6개: 충돌 자리에서 하나씩 피어올라 흔들리며 솟고, 반짝이다 사라진다(낙하가 몰릴 때는 절반)
            for (int i = 0; i < 6; i += true == bDense ? 2 : 1)
            {
                float age = _dt - (3.0f + i * 1.5f);
                if (age < 0.0f || 13.0f <= age) continue;
                if (9.0f <= age && 0 != (_tick + i) % 2) continue;

                float ox = (Hash(_s, (uint)i, 81u) - 0.5f) * 30.0f * sc + Mathf.Sin(age * 0.6f + i) * 2.0f;
                float oy = 4.0f + age * (1.4f + Hash(_s, (uint)i, 82u) * 1.2f);
                byte tone = 0 == (_tick + i) % 3 ? ToneWhite : (0 == i % 2 ? ToneAccentHi : ToneAccent);

                if (0 == (_tick / 2 + i) % 3) Plus(_a, x + ox, y - oy, tone, 1);
                else P(_a, x + ox, y - oy, tone);
            }

            // 바닥 별 자국: 평평한 빛나는 별 하나가 깜박이다 입자로 풀린다
            if (3.0f <= _dt && _dt < ImpactTicks)
            {
                const float dissolveStart = 10.0f;
                float keep = _dt < dissolveStart ? 1.0f : Mathf.Max(0.0f, 1.0f - (_dt - dissolveStart) / (ImpactTicks - dissolveStart));
                int ax = (int)(8.0f * sc);
                const int ay = 3;
                int cellCount = 1 + 2 * ax + 2 * ay;

                for (int idx = 0; idx < cellCount; idx++)
                {
                    ScarCell(idx, ax, out int cx, out int cy);

                    if (keep < Hash(_s, (uint)idx, 31u))
                    {
                        if (dissolveStart <= _dt && Hash(_s, (uint)idx, 32u) < 0.5f)
                        {
                            float rise = (_dt - dissolveStart) * (1.0f + Hash(_s, (uint)idx, 33u) * 1.5f);
                            int shape = (int)(Hash(_s, (uint)idx, 34u) * 3.0f);
                            float px = x + cx;
                            float py = y + cy - rise;

                            if (0 == shape) P(_g, px, py, ToneIce);
                            else if (1 == shape) Plus(_g, px, py, ToneIce, 1);
                            else XMark(_g, px, py, ToneIce);
                        }

                        continue;
                    }

                    if (2 == (_dti / 2) % 3 && _dt < dissolveStart) continue;

                    int near = Mathf.Abs(cx) + Mathf.Abs(cy);
                    byte tone = near <= 1 ? ToneAccentHi : (near <= ax / 2 ? ToneAccent : ToneIce);
                    Plot(_g, x + cx, y + cy, tone);
                }
            }
        }

        // [PlayImpacts] 별빛 물결 착지. 첫 흰 섬광 덩어리(바닥 타원 + 별 섬광)는 일반 착지와 같고(조금 더 크게), 그 뒤는 앞으로 흩어지는 별 조각이다.
        //   별 조각 흩뿌림: 유성이 날아온 힘 그대로 앞쪽(물결이 가는 쪽) 부채꼴로 별 조각이 땅을 미끄러지듯 흩어졌다가 멈춰서 반짝이고 사라진다.
        //   작은 유성 4개, 중간 7개(+ 미끄러진 빛줄기), 큰 유성 11개(+ 두꺼운 빛줄기, 잠시 뒤 한 번 더 터짐).
        //   충격파 고리는 일반 착지와 같은 모양으로 한 겹만(유성 색). 2차 고리·방사 줄기·빛기둥은 그리지 않는다.
        private void DrawWaveLanding(Layer _g, Layer _a, in Unit _m, int _tick, float _dt, int _dti, uint _s)
        {
            float sc = _m.scale;
            byte style = _m.style;
            byte acc = _m.acc;
            byte accHi = _m.accHi;
            int x = _m.x;
            int y = _m.y;

            // 첫 섬광: 첫 틱은 흰 타원·흰 별, 다음 틱부터 그 유성 색으로 줄어든다
            if (_dti < 2)
            {
                FillEllipse(_g, x, y, (13.0f - 5.0f * _dti) * sc * WavePopScale, (6.5f - 2.5f * _dti) * sc * WavePopScale, 0 == _dti ? ToneWhite : accHi);
            }

            if (_dti < FlashArms.Length)
            {
                int arm = (int)(FlashArms[_dti] * sc * (_dti < 2 ? WavePopScale : 1.0f));
                DotStar(_a, x, y - 1, arm, ToneWhite, accHi);
                DiagArms(_a, x, y - 1, (int)(arm * 0.42f), 0 == _dti ? ToneWhite : accHi);
            }

            // 큰 유성 두 번째 폭발: 잠시 뒤 같은 자리에서 흰 타원과 별 섬광이 한 번 더 터진다(첫 폭발보다 조금 작게)
            int dti2 = _dti - WaveSecondBurstTick;
            if (StyleBig == style && 0 <= dti2 && dti2 < FlashArms.Length)
            {
                if (dti2 < 2) FillEllipse(_g, x, y, (10.0f - 4.0f * dti2) * sc, (5.0f - 2.0f * dti2) * sc, 0 == dti2 ? ToneWhite : accHi);
                int arm2 = (int)(FlashArms[dti2] * sc * 0.85f);
                DotStar(_a, x, y - 1, arm2, ToneWhite, accHi);
                DiagArms(_a, x, y - 1, (int)(arm2 * 0.6f), 0 == dti2 ? ToneWhite : accHi);
            }

            // 충격파 고리(바닥): 일반 유성우 착지 고리와 같은 퍼짐·토막 흩어짐을 유성 색으로 한 겹만, 크기는 작게(WaveRingStart + WaveRingReach) 그린다.
            // 큰 유성만 안쪽에 옅은 고리를 붙여 두껍게(낙하가 몰릴 때는 생략). 일반의 2차 고리·방사 줄기는 그리지 않는다.
            if (_dt < RingTicks)
            {
                float u = _dt / RingTicks;
                float r = (WaveRingStart + WaveRingReach * EaseOutQuart(u)) * sc;
                float keep = u < 0.45f ? 1.0f : 1.0f - (u - 0.45f) / 0.55f;
                byte lead = u < 0.15f ? ToneWhite : (u < 0.6f ? accHi : acc);
                Ring(_g, x, y, r, r * 0.5f, lead, keep, _s, 61u);
                if (StyleBig == style && u < 0.6f && false == bDense) Ring(_g, x, y, r - 1.5f, (r - 1.5f) * 0.5f, acc, keep, _s, 61u);
            }

            // 땅 방향(물결이 가는 쪽). 화면에서는 세로가 절반이다.
            float fx = _m.dirX;
            float fy = _m.dirY;

            // 미끄러진 자국: 중간·큰 유성은 착지점에서 앞쪽으로 짧은 빛줄기가 뻗었다가 뒤에서부터 줄어든다.
            if (StyleSmall != style && _dt < WaveSkidTicks)
            {
                float u = _dt / WaveSkidTicks;
                float len = WaveSkidLength * sc;
                float head = EaseOutQuart(Mathf.Min(1.0f, u / 0.5f)) * len;
                float tail = u <= 0.5f ? 0.0f : head * (u - 0.5f) / 0.5f;
                for (int i = (int)tail; i <= (int)head; i++)
                {
                    float d = head - i;
                    byte tone = d < 2.0f ? ToneWhite : (d < 7.0f ? accHi : acc);
                    if (_dt < 2.0f) tone = d < 4.0f ? ToneWhite : accHi;
                    P(_g, x + fx * i, y + fy * i * 0.5f, tone);
                    if (StyleBig == style && i < head - 3.0f) P(_g, x + fx * i, y + fy * i * 0.5f + 1.0f, acc);
                }
            }

            // 별 조각: 앞쪽 부채꼴로 흩어져 땅을 미끄러지다(뒤에 짧은 꼬리) 멈춰서 반짝이고, 끝 무렵 깜박이며 사라진다.
            int shards = StyleBig == style ? 11 : (StyleMid == style ? 7 : 4);
            float spread = StyleBig == style ? WaveShardSpreadBig : WaveShardSpread;
            for (int i = 0; i < shards; i += true == bDense ? 2 : 1)
            {
                float start = 1.5f * Hash(_s, (uint)i, 93u);
                float age = _dt - start;
                if (age < 0.0f) continue;

                float slide = 7.0f + 4.0f * Hash(_s, (uint)i, 94u);
                float twinkle = 6.0f + 3.0f * Hash(_s, (uint)i, 95u);
                if (slide + twinkle <= age) continue;

                // 부채꼴 안 고르게(가운데가 조금 더 멀리)
                float a = ((i + 0.5f) / shards - 0.5f) * 2.0f * spread + (Hash(_s, (uint)i, 96u) - 0.5f) * 0.35f;
                float ca = Mathf.Cos(a);
                float sa = Mathf.Sin(a);
                float dx = fx * ca - fy * sa;
                float dy = fx * sa + fy * ca;
                float reach = (WaveShardReach * (0.55f + 0.45f * Hash(_s, (uint)i, 97u))) * sc * (1.0f - 0.35f * Mathf.Abs(a) / Mathf.Max(0.01f, spread));

                if (age < slide)
                {
                    float p = age / slide;
                    float ease = 1.0f - (1.0f - p) * (1.0f - p) * (1.0f - p);
                    float px = x + dx * reach * ease;
                    float py = y + dy * reach * ease * 0.5f;
                    float z = 6.0f * sc * p * (1.0f - p) * (1.0f - p);    // 처음에만 살짝 떴다가 땅에 붙는다
                    byte tone = age < 2.0f ? ToneWhite : (0 == i % 3 ? accHi : acc);

                    // 뒤로 짧은 꼬리(빠를 때 길고 멈출수록 짧아진다)
                    float trail = (1.0f - p) * 6.0f * sc;
                    if (1.0f <= trail) LinePx(_g, px, py - z, px - dx * trail, py - z - dy * trail * 0.5f, 0 == i % 3 ? accHi : acc, 1);
                    Plus(_g, px, py - z, tone, age < 3.0f && StyleSmall != style ? 2 : 1);
                    continue;
                }

                float rest = age - slide;
                if (twinkle * 0.55f < rest && 0 != (_tick + i) % 2) continue;

                float rx = x + dx * reach;
                float ry = y + dy * reach * 0.5f;
                int blink = (_tick / 2 + i) % 3;
                if (0 == blink) Plus(_g, rx, ry, accHi, 1);
                else if (1 == blink) XMark(_g, rx, ry, acc);
                else P(_g, rx, ry, accHi);
            }
        }

        // 별 자국 칸 목록(가로 팔 -> 세로 팔)의 _idx번째 칸
        private static void ScarCell(int _idx, int _ax, out int _cx, out int _cy)
        {
            _cx = 0;
            _cy = 0;
            if (0 == _idx) return;

            if (_idx <= 2 * _ax)
            {
                int k = (_idx + 1) / 2;
                _cx = 1 == _idx % 2 ? k : -k;
                return;
            }

            int j = _idx - 2 * _ax;
            int kk = (j + 1) / 2;
            _cy = 1 == j % 2 ? kk : -kk;
        }

        // 발동: 발밑 별 섬광과 함께 큰 고리 두 개가 퍼지고 -> 별 6개가 나선으로 솟아오른다
        private void DrawCall(float _ft)
        {
            Layer g = groundLayer;
            Layer a = airLayer;
            int tick = (int)_ft;
            uint s = unchecked((uint)requestedSeed);

            if (tick < 4)
            {
                FlatStar(g, 0, 1, CallArmX[tick], CallArmY[tick], tick < 2 ? ToneWhite : ToneAccentHi);
            }

            for (int k = 0; k < 2; k++)
            {
                float rt = _ft - k * 3.0f;
                float len = 12.0f - k * 2.0f;
                if (rt < 0.0f || len <= rt) continue;

                float u = rt / len;
                float r = 8.0f + (k == 0 ? 64.0f : 40.0f) * EaseOutQuart(u);
                float keep = u < 0.5f ? 1.0f : 1.0f - (u - 0.5f) / 0.5f;
                byte tone = u < 0.3f ? ToneWhite : (u < 0.6f ? ToneAccentHi : ToneAccent);
                Ring(g, 0.0f, 1.0f, r, r * 0.5f, tone, keep, s, 91u + (uint)k);
            }

            for (int i = 0; i < 6; i++)
            {
                float tt = _ft - (1 + i);
                if (tt < 0.0f || 14.0f < tt) continue;

                float u = tt / 14.0f;
                float ang = i * 2.2f + u * 3.2f;
                float x = Mathf.Cos(ang) * 11.0f * (1.0f - 0.4f * u);
                float y = -6.0f - u * u * 118.0f + Mathf.Sin(ang) * 3.0f;
                byte tone = u < 0.5f ? ToneWhite : ToneAccentHi;

                int shape = i % 3;
                if (0 == shape) Plus(a, x, y, tone, 1);
                else if (1 == shape) XMark(a, x, y, tone);
                else
                {
                    P(a, x, y, tone);
                    P(a, x, y + 1.0f, tone);
                }

                if (1.0f < tt)
                {
                    P(a, x, y + 3.0f, ToneAccent);
                    P(a, x, y + 6.0f, ToneIce);
                }
            }
        }

        // ---------- 한 프레임 ----------

        // 이번 프레임 그림을 격자에 그리고 버퍼에 채운다(일꾼 스레드에서 불릴 수 있다). 예전 RebuildMesh에서 메쉬에 올리는 부분만 뺀 것이고,
        // 위치·변환은 LateUpdate에서 읽어 둔 값을 쓴다.
        private void DrawFrame()
        {
            float ft = elapsed * TicksPerSecond;
            Vector3 pos = deferredPosition;

            // 동시에 진행 중인 낙하가 많으면(짧은 지속시간에 낙하 수가 많을 때) 보조 연출을 덜어 쿼드 예산을 넘지 않게 한다.
            int active = 0;
            for (int i = 0; i < unitCount; i++)
            {
                float d = ft - units[i].impactTick;
                if (-TeleTicks <= d && d < ImpactTicks) active++;
            }

            bDense = (true == bGivenImpacts ? DenseWaveActiveCount : DenseActiveCount) <= active;

            DrawCall(ft);
            for (int i = 0; i < unitCount; i++)
            {
                DrawUnit(units[i], ft);
            }

            bool bGround = bDeferredGround;

            Layer skyTarget = airLayer;
            Layer groundTarget = true == bGround ? groundLayer : airLayer;

            airLayer.buffer.Clear();
            airLayer.buffer.SetWorldTransform(deferredWorldToLocal, pos.z);
            ResetWorldBounds(airLayer);

            if (true == bGround)
            {
                groundLayer.buffer.Clear();
                groundLayer.buffer.SetWorldTransform(deferredGroundWorldToLocal, pos.z);
                ResetWorldBounds(groundLayer);
            }

            // 바닥 메쉬가 없으면 모두 공중 메쉬 하나로 그린다(폴백). 바닥을 먼저 넣어 나중에 그리는 공중이 위에 오게 한다.
            EmitLayer(groundLayer, groundTarget.buffer, quadBudget);
            EmitLayer(airLayer, skyTarget.buffer, quadBudget);
        }

        // 채워 둔 버퍼를 메쉬에 올린다(주 스레드). 예전 RebuildMesh의 끝부분 그대로다.
        private void CommitFrame()
        {
            UploadMesh(airLayer.buffer, airMesh, meshRenderer, deferredPosition, airLayer, ref airUploadedVertexCount, ref airUploadedHash);

            if (true == bDeferredGround)
            {
                UploadMesh(groundLayer.buffer, groundMesh, groundMeshRenderer, deferredGroundPosition, groundLayer, ref groundUploadedVertexCount, ref groundUploadedHash);
            }
        }

        private static void ResetWorldBounds(Layer _layer)
        {
            _layer.worldMinX = int.MaxValue;
            _layer.worldMinY = int.MaxValue;
            _layer.worldMaxX = int.MinValue;
            _layer.worldMaxY = int.MinValue;
        }

        // 격자에 모은 톤을 가로로 이어진 같은 톤끼리 쿼드 하나로 합쳐 버퍼에 넣고, 격자를 비운다.
        private void EmitLayer(Layer _layer, PixelQuadBuffer _buffer, int _budget)
        {
            if (_layer.dirtyMaxY < _layer.dirtyMinY)
            {
                return;
            }

            int width = _layer.width;
            Layer boundsOwner = _buffer == groundLayer.buffer ? groundLayer : airLayer;
            // 묶음 표시는 줄당 64묶음(1024칸)까지 담는다. 그보다 넓으면(범위 상한 6에서도 약 640칸이라 현재는 없음) 더러운 사각형 전체를 훑는다.
            bool bChunked = width <= RowChunkCapacity * RowChunkSize;

            for (int gy = _layer.dirtyMinY; gy <= _layer.dirtyMaxY; gy++)
            {
                int row = gy * width;
                ulong chunks = _layer.rowChunks[gy];
                _layer.rowChunks[gy] = 0UL;

                if (false == bChunked)
                {
                    EmitRow(_layer, _buffer, _budget, boundsOwner, gy, row, _layer.dirtyMinX, _layer.dirtyMaxX);
                    continue;
                }

                // 칠하지 않은 묶음은 모두 빈 칸이라 건너뛴다. 묶음은 왼쪽부터 차례로 보고, 한 묶음 끝을 넘어 이어진 같은 톤 구간은
                // 원래처럼 끝까지 합친 뒤 다음 묶음은 그 다음 칸부터 본다(훑는 순서·합치는 구간·쿼드 순서가 원래와 같다).
                int x = _layer.dirtyMinX;
                while (0UL != chunks)
                {
                    // 가장 낮은 켜진 비트(왼쪽 묶음)부터
                    ulong lowest = chunks & (~chunks + 1UL);
                    chunks ^= lowest;
                    int c = DeBruijnIndex[(int)((lowest * DeBruijn64) >> 58)];

                    int from = Mathf.Max(x, c * RowChunkSize);
                    int to = Mathf.Min(_layer.dirtyMaxX, c * RowChunkSize + RowChunkSize - 1);
                    if (from <= to) x = EmitRow(_layer, _buffer, _budget, boundsOwner, gy, row, from, to);
                }
            }

            ResetDirty(_layer);
        }

        // gy줄의 [_from, _to] 칸을 훑어 같은 톤 구간을 쿼드로 넣고 칸을 비운다. 구간은 _to를 넘어서도 더러운 범위(dirtyMaxX) 끝까지 이어 합친다.
        // 다음에 볼 칸 번호를 돌려준다.
        private int EmitRow(Layer _layer, PixelQuadBuffer _buffer, int _budget, Layer _boundsOwner, int _gy, int _row, int _from, int _to)
        {
            int x = _from;

            while (x <= _to)
            {
                byte tone = _layer.cells[_row + x];
                if (ToneNone == tone)
                {
                    x++;
                    continue;
                }

                int start = x;
                while (x + 1 <= _layer.dirtyMaxX && tone == _layer.cells[_row + x + 1]) x++;
                int end = x;

                for (int k = start; k <= end; k++) _layer.cells[_row + k] = ToneNone;

                x++;

                if (_budget * 4 <= _buffer.VertexCount) continue;

                int wx0 = originPixelX + _layer.minX + start;
                int wx1 = originPixelX + _layer.minX + end + 1;
                int wy = originPixelY - (_layer.minY + _gy);
                _buffer.AddWorldRect(wx0, wy, wx1, wy + 1, toneColors[tone]);

                if (wx0 < _boundsOwner.worldMinX) _boundsOwner.worldMinX = wx0;
                if (wy < _boundsOwner.worldMinY) _boundsOwner.worldMinY = wy;
                if (_boundsOwner.worldMaxX < wx1) _boundsOwner.worldMaxX = wx1;
                if (_boundsOwner.worldMaxY < wy + 1) _boundsOwner.worldMaxY = wy + 1;
            }

            return x;
        }

        private static void UploadMesh(PixelQuadBuffer _buffer, Mesh _mesh, MeshRenderer _renderer, Vector3 _objectPosition, Layer _boundsSource, ref int _uploadedVertexCount, ref ulong _uploadedHash)
        {
            if (0 == _buffer.VertexCount)
            {
                if (true == _renderer.enabled) _renderer.enabled = false;
                _uploadedVertexCount = -1;
                return;
            }

            if (_buffer.VertexCount != _uploadedVertexCount || _buffer.ContentHash != _uploadedHash)
            {
                _buffer.Upload(_mesh, 0);
                _uploadedVertexCount = _buffer.VertexCount;
                _uploadedHash = _buffer.ContentHash;

                float minX = _boundsSource.worldMinX / PixelsPerUnit - _objectPosition.x;
                float minY = _boundsSource.worldMinY / PixelsPerUnit - _objectPosition.y;
                float maxX = _boundsSource.worldMaxX / PixelsPerUnit - _objectPosition.x;
                float maxY = _boundsSource.worldMaxY / PixelsPerUnit - _objectPosition.y;

                Bounds bounds = new Bounds(
                    new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, 0.0f),
                    new Vector3(maxX - minX + 0.1f, maxY - minY + 0.1f, PixelVfxCulling.BoundsDepth));

                Bounds current = _mesh.bounds;
                if (current.center != bounds.center || current.size != bounds.size) _mesh.bounds = bounds;
            }

            if (false == _renderer.enabled) _renderer.enabled = true;
        }

        private void HideAll()
        {
            // 화면 밖·끝난 뒤 프레임마다 불리므로 이미 꺼져 있으면 다시 쓰지 않는다
            if (null != meshRenderer && true == meshRenderer.enabled) meshRenderer.enabled = false;
            if (null != groundMeshRenderer && true == groundMeshRenderer.enabled) groundMeshRenderer.enabled = false;
        }

        // 유니티 이벤트 함수

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            CompleteDeferred();
            appliedRootSortingLayerID = int.MinValue;
            appliedRootSortingOrder = int.MinValue;
            bBeginPending = true;
            elapsed = 0.0f;
            HideAll();
        }

        private void LateUpdate()
        {
            if (true == bBeginPending)
            {
                bBeginPending = false;
                Begin();
            }

            if (totalLength <= elapsed)
            {
                HideAll();
                return;
            }

            // 첫 프레임은 시간을 더하지 않아서 t=0 장면이 반드시 한 번 그려진다
            float dt = true == bFirstFrame ? 0.0f : Time.deltaTime;
            bFirstFrame = false;
            elapsed += dt;
            frameTicks = Mathf.Clamp(dt * TicksPerSecond, 0.25f, 1.5f);

            // 소팅은 VFXComponent가 자식 렌더러 전체에 같은 값으로 덮어쓰므로, 루트 렌더러 기준으로 다시 맞춘다
            if (null != rootParticleRenderer)
            {
                int rootLayer = rootParticleRenderer.sortingLayerID;
                int rootOrder = rootParticleRenderer.sortingOrder;
                if (rootLayer != appliedRootSortingLayerID || rootOrder != appliedRootSortingOrder)
                {
                    appliedRootSortingLayerID = rootLayer;
                    appliedRootSortingOrder = rootOrder;
                    meshRenderer.sortingLayerID = rootLayer;
                    meshRenderer.sortingOrder = rootOrder + sortingOrderOffset;
                }
            }

            if (null != groundMesh)
            {
                if (groundMeshRenderer.sortingLayerID != groundSortingLayerId) groundMeshRenderer.sortingLayerID = groundSortingLayerId;
                if (groundMeshRenderer.sortingOrder != groundSortingOrder) groundMeshRenderer.sortingOrder = groundSortingOrder;
            }

            float margin = 2.0f * PixelVfxCulling.MarginUnits;
            Vector3 size = new Vector3(cullingSize.x + margin, cullingSize.y + margin, PixelVfxCulling.BoundsDepth);
            if (false == PixelVfxCulling.IsVisible(cullingCenter, size))
            {
                HideAll();
                return;
            }

            // 그리기는 유니티 API를 쓰지 않는 계산이라 미뤄서 일꾼 스레드에서 돌리고(ComputeDeferred), 메쉬 올리기는 그 뒤 주 스레드에서 한다
            // (ApplyDeferred). 여기서는 그리기가 읽을 유니티 상태를 예전과 같은 시점에 읽어 두고, 격자를 지금의 공용 크기에 맞춘다.
            PrepareLayer(groundLayer, sharedLayerMinX, sharedLayerMinY, sharedLayerMaxX, sharedLayerMaxY);
            PrepareLayer(airLayer, sharedLayerMinX, sharedLayerMinY, sharedLayerMaxX, sharedLayerMaxY);

            deferredPosition = transform.position;
            deferredWorldToLocal = transform.worldToLocalMatrix;
            bDeferredGround = null != groundMesh;
            if (true == bDeferredGround)
            {
                Transform groundTransform = groundMeshRenderer.transform;
                deferredGroundWorldToLocal = groundTransform.worldToLocalMatrix;
                deferredGroundPosition = groundTransform.position;
            }

            deferredSlot = PixelVfxWorkQueue.Enqueue(this);
        }

        // 미뤄 둔 그리기. 일꾼 스레드에서 불릴 수 있다: 이 인스턴스의 데이터(격자·버퍼 포함)와 읽기 전용 표만 쓴다.
        void IPixelVfxDeferred.ComputeDeferred()
        {
            DrawFrame();
        }

        // 미뤄 둔 그리기의 결과를 메쉬에 올린다(주 스레드)
        void IPixelVfxDeferred.ApplyDeferred()
        {
            deferredSlot = -1;
            CommitFrame();
        }

        // 미뤄 둔 그리기가 있으면 지금 끝낸다(꺼지거나 다시 시작되기 전에: 예전에는 LateUpdate에서 이미 끝나 있던 일이다)
        private void CompleteDeferred()
        {
            if (0 <= deferredSlot) PixelVfxWorkQueue.CompleteNow(deferredSlot, this);
        }

        private void OnDisable()
        {
            CompleteDeferred();
            bPlaySet = false;
            bGivenImpacts = false;
            HideAll();
        }

        private void OnDestroy()
        {
            if (null != airMesh)
            {
                Destroy(airMesh);
                airMesh = null;
            }

            if (null != groundMesh)
            {
                Destroy(groundMesh);
                groundMesh = null;
            }
        }

        private void OnValidate()
        {
            defaultDuration = Mathf.Clamp(defaultDuration, MinDuration, MaxDuration);
            defaultRadius = Mathf.Clamp(defaultRadius, 1.0f, 6.0f);
            quadBudget = Mathf.Clamp(quadBudget, 400, 10000);
        }
    }
}
