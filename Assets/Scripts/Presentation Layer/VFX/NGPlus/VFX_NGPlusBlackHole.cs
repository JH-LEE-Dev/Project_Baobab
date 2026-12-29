using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Sprites;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// [새 게임+ 전용] 3스테이지 전리품(별비 씨앗+/꽃+/나무+)의 블랙홀 연출. 렌더링만 한다(어떤 나무를 삼킬지는 부르는 쪽이 정한다).
    ///
    /// 흐름(발동 순간 0초)
    ///  1. 맺히기(0 ~ PopTime): 둘레가 어두워지고 숲과 빛이 허공의 한 점으로 끌려간다.
    ///     열리기(PopTime): 원반 방향으로 섬광이 찢어지며 검은 별이 튀어나온다. 출렁임이 숲을 훑고 카메라가 흔들린다.
    ///     자라기(PopTime ~ GrowTime): 목표 크기까지 자란다. 바닥의 밤빛 웅덩이도 함께 넓어진다.
    ///  2. 떠 있기: 빛의 원반이 돌고 범위 안의 별가루가 끌려온다.
    ///  3. 삼키기(Swallow): 나무가 하얗게 번쩍이고, 잠깐 버티며 휘다가 뿌리째 뽑혀 길게 늘어나며 빨려 든다. 다 삼키면 본체가 꿀렁이고 원반이 밝아진다.
    ///  4. 끝: 닫히기 직전(WindTime) 원반이 빨라지고 본체가 떨며 숲을 끌어당긴다. duration에 순식간에 한 점으로 오그라들고(CollapseTime), 아주 짧게 멈췄다가(HushTime) 터진다.
    ///     터지는 순간 빛과 출렁임이 숲을 훑고 지나가고, 가는 빛 꼬리와 별가루가 풀려나 내려앉는다. 이때 onBurst를 부른다(원목 배출).
    ///
    /// 층: 웅덩이는 바닥(ShockWave 레이어, 나무·캐릭터 뒤), 나머지는 공중(FlyingItem 레이어). 본체는 Objects 레이어까지 그린 화면을 휘어 보여 주므로
    /// 떠 있는 동안 SortingLayerTextureGate에 사용자로 등록한다.
    /// 성능: 메쉬는 처음 한 번만 만든다. 재생 중 매 프레임 하는 일은 렌더러마다 값 몇 개 넘기기뿐이다.
    /// </summary>
    public static class VFX_NGPlusBlackHole
    {
        /// <summary>목표 크기까지 자라는 시간(초).</summary>
        public const float GrowTime = 1.5f;
        /// <summary>끝날 때 한 점으로 오그라드는 시간(초).</summary>
        public const float CollapseTime = 0.15f;
        /// <summary>오그라든 뒤 터지기까지 멈춰 있는 시간(초).</summary>
        public const float HushTime = 0.2f;
        /// <summary>검은 별이 열리는 순간(시작 뒤 초). 그 전에는 빛이 한 점으로 모인다.</summary>
        public const float PopTime = 0.28f;
        /// <summary>오그라들기 전에 본체가 떨며 숲을 끌어당기는 시간(초).</summary>
        public const float WindTime = 0.5f;
        /// <summary>바닥에서 본체 중심까지의 높이(월드). 검은 별의 윗부분이 나무(35~48px) 꼭대기보다 살짝 위에 온다. 더 높이면 하늘에 뜬 것처럼 보여 어느 땅 위인지 헷갈린다.</summary>
        public const float HoverHeight = 1.25f;
        /// <summary>블랙홀 앞에 선 것의 윤곽을 찍는 순서(FlyingItem 레이어). 그 자리를 비켜 그리는 본체·일렁임보다 먼저다.</summary>
        public const int FrontMaskSortingOrder = -62;
        /// <summary>그 윤곽을 지우는 순서. 본체 바로 다음, 빨려 드는 나무와 별가루보다 먼저다.</summary>
        public const int FrontMaskClearSortingOrder = -59;

        // 열린 직후의 크기(다 자란 크기의 비율)
        private const float PopScale = 0.36f;

        private static Driver driver;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            driver = null;
        }

        /// <summary>떠 있는 중인가(자라기 시작해서 오그라들기 전까지). 이 동안만 나무를 삼킬 수 있다.</summary>
        public static bool IsOpen => null != driver && driver.IsOpen;
        /// <summary>연출이 남아 있는가(터진 뒤 별가루가 다 가라앉을 때까지).</summary>
        public static bool IsPlaying => null != driver && driver.IsPlaying;
        /// <summary>연 뒤 _age초의 자란 정도(0 ~ 1). 처음엔 머뭇거리다 중간에 쑥 자라고 끝에서 잦아든다.</summary>
        public static float GrowthAt(float _age)
        {
            float t = Mathf.Clamp01(_age / GrowTime);
            return t * t * (3f - 2f * t);
        }
        /// <summary>연 뒤 _age초에 보이는 본체의 크기(다 자란 크기의 비율). 열리기 전에는 0이고, 열리는 순간 작게 튀어나와 자란다. 블랙홀에 닿았는지를 여기에 맞춘다.</summary>
        public static float BodyScaleAt(float _age)
        {
            float popAge = _age - PopTime;
            if (popAge < 0f) return 0f;

            float open = 1f - Mathf.Pow(1f - Mathf.Clamp01(popAge / 0.09f), 3f);
            return open * Mathf.Lerp(PopScale, 1f, Mathf.SmoothStep(0f, 1f, popAge / (GrowTime - PopTime)));
        }
        /// <summary>자란 정도(0 ~ 1). 처형 기준치·범위·나무 흔들림을 여기에 맞춘다.</summary>
        public static float Growth => null != driver ? driver.Growth : 0f;
        /// <summary>본체 중심(월드).</summary>
        public static Vector3 Mouth => null != driver ? driver.Mouth : Vector3.zero;

        /// <summary>드라이버를 미리 만든다(숲 입장 때). 씬이 내려가면 함께 사라진다. 재질이 없으면 아무것도 하지 않는다.</summary>
        public static void Prepare(Material _body, Material _tree, Material _dust, Material _pool)
        {
            if (null == _body || null == _tree || null == _dust || null == _pool) return;

            if (null == driver) driver = CreateDriver();
            driver.SetMaterials(_body, _tree, _dust, _pool);
        }

        /// <summary>블랙홀을 연다. 반지름은 범위 타원의 가로 반지름(월드), _duration은 자라는 시간을 포함해 오그라들기까지의 시간(초).</summary>
        public static void Play(Vector3 _ground, float _radius, float _duration, int _tier, Action _onBurst)
        {
            if (null != driver) driver.Play(_ground, _radius, _duration, _tier, _onBurst, Time.time);
        }

        /// <summary>
        /// 나무 한 그루를 삼킨다. 부르는 순간의 그림을 베끼므로 나무를 치우기 전에 부른다. 다 빨려 들 때까지 걸리는 시간(초)을 돌려준다(못 삼키면 0).
        /// </summary>
        /// <param name="_lift">그 나무의 그림이 지금 들려 있는 높이(px). 그 높이에서 이어서 빨려 든다.</param>
        /// <param name="_bFront">블랙홀보다 앞에 선 나무인지. 뽑히기 전까지 블랙홀 앞에 보인다(MaskHeld).</param>
        public static float Swallow(TreeVisualComponent _visual, Vector3 _treePosition, int _lift, bool _bFront)
        {
            return null != driver ? driver.Swallow(_visual, _treePosition, _lift, _bFront, Time.time) : 0f;
        }

        /// <summary>
        /// 앞에 선 나무가 뽑히기 전 버티는 동안의 윤곽을 찍는다(색 없이 스텐실만, FrontMaskSortingOrder). 찍은 것이 있으면 true이고, 그때는 부른 쪽이 FrontMaskClearSortingOrder에서 지운다.
        /// </summary>
        public static bool MaskHeld(bool _bOn)
        {
            return null != driver && driver.MaskHeld(_bOn);
        }

        /// <summary>터진 뒤 원목이 쏟아지는 동안(지금부터 _seconds초) 그 자리에 별빛을 남겨 깜빡이게 한다. onBurst 안에서 부른다.</summary>
        public static void KeepPouring(float _seconds)
        {
            if (null != driver) driver.KeepPouring(Time.time + _seconds);
        }

        /// <summary>재생 중인 것을 모두 지운다(던전 정리). onBurst는 부르지 않는다.</summary>
        public static void StopAll()
        {
            if (null != driver) driver.StopAll();
        }

#if UNITY_EDITOR
        // 편집 모드 확인용(임시 씬 렌더). 시각을 직접 넘긴다.
        public static void PreviewPlay(Vector3 _ground, float _radius, float _duration, int _tier, float _now) => driver.Play(_ground, _radius, _duration, _tier, null, _now);
        public static void PreviewSwallow(Sprite _top, Sprite _bottom, Vector3 _position, float _now) => driver.SwallowSprites(_top, Color.white, _position, _bottom, Color.white, _position, _position, 0, _now);
        public static void PreviewDraw(float _now) { if (null != driver) driver.Draw(_now, 1f / 60f); }
        public static void PreviewDestroy()
        {
            if (null != driver) UnityEngine.Object.DestroyImmediate(driver.gameObject);
            driver = null;
        }
#endif

        private static Driver CreateDriver()
        {
            Driver created = new GameObject("[NGPlus] BlackHole").AddComponent<Driver>();
            created.Init();
            return created;
        }

        private sealed class Driver : MonoBehaviour
        {
            private const float PixelsPerUnit = 32f;

            private const string GroundSortingLayer = "ShockWave";
            private const string AirSortingLayer = "FlyingItem";
            private const string ObjectSortingLayer = "Objects";
            private const int BodySortingOrder = -60;
            private const int TreeSortingOrder = -50;
            private const int DustSortingOrder = -40;

            // 조각 종류(셰이더와 같아야 한다)
            private const int KindPool = 0;
            private const int KindDust = 1;
            private const int KindSpark = 2;
            private const int KindFlare = 3;
            private const int KindGrain = 4;
            private const int KindTrail = 5;
            private const int KindShed = 6;
            private const int KindWave = 1;
            private const int KindTree = 0;
            private const int KindLeaf = 1;
            private const int KindSoil = 2;

            private const int DustCount = 150;
            private const int SparkCount = 48;
            private const int GrainCount = 300;
            private const int TrailCount = 24;
            private const int TrailPieces = 8;
            private const int ShedPerTrail = 9;
            private const int LeafCount = 16;
            private const int SoilCount = 6;

            // 단계별 본체 그림자 반지름(px)과 별가루 양(DustCount에 대한 비율)
            private static readonly float[] ShadowRadiusByTier = { 13f, 13f, 16f, 20f };
            private static readonly float[] DustByTier = { 0.4f, 0.4f, 0.62f, 1f };
            // 끝날 때 풀려나는 별가루의 양
            private static readonly float[] GrainByTier = { 0.6f, 0.6f, 0.78f, 1f };
            // 터질 때 카메라 흔들림(세기, 초)과 위로 튕기는 거리(월드)
            private static readonly float[] ShakeByTier = { 6.5f, 6.5f, 7.75f, 9f };
            private const float ShakeTime = 0.42f;
            // 섬광·출렁임·빛이 닿는 크기
            private static readonly float[] PowerByTier = { 0.8f, 0.8f, 1f, 1.25f };
            // 열릴 때의 흔들림(터질 때의 배수)
            private const float PopShake = 0.55f;
            private const float BurstShake = 1f;
            private static readonly float[] KickByTier = { 0.12f, 0.12f, 0.16f, 0.2f };
            private const float KickTime = 0.2f;
            // 원반이 기운 각(본체 재질의 Roll과 같다). 섬광도 이쪽으로 찢어진다.
            private const float DiskTilt = -17f * Mathf.Deg2Rad;
            // 섬광이 걷히는 시간과, 그 뒤 남은 별빛이 깜빡이는 간격(초)
            private const float PopFlareTime = 0.3f;
            private const float FlareTime = 0.36f;
            private const float PopBlastTime = 0.36f;
            private const float BurstFlashTime = 0.13f;
            // 열릴 때와 터질 때 출렁임이 숲을 훑는 시간(초)
            private const float PopRingTime = 0.5f;
            private const float RingTime = 0.85f;
            // 닫히기 직전 땅울림(세기, 간격 초)
            private const float RumbleShake = 2.6f;
            private const float RumblePeriod = 0.09f;
            // 풀려난 별가루가 다 사라지는 시간(초)
            private const float GrainTime = 2.05f;
            private const float TwinklePeriod = 0.11f;

            // 원반이 본체보다 훨씬 넓고 화면 휘어짐은 그보다 더 넓다(그림자 반지름의 배수)
            private const float QuadRadiusScale = 4.8f;
            // 뒤쪽 화면이 휘는 세기. 1이면 실제 계산값인데, 바로 뒤에 나무가 있으면 그 색이 굵은 고리로 번져 원반보다 눈에 띈다.
            private const float LensStrength = 0.5f;

            // 나무가 버티는 시간과 빨려 드는 시간(초). 멀수록 조금 길다.
            private const float HoldTime = 0.14f;
            private const float HoldTimeSpread = 0.14f;
            private const float FallTime = 0.4f;
            private const float FallTimePerUnit = 0.03f;
            private const float MinFallTime = 0.2f;
            private const float LeanPixels = 11f;
            // 낙하 법칙의 지수(셰이더 NGPlusBlackHoleTree의 FALL_POWER와 같아야 한다)
            private const float FallPower = 2.2f;

            // 본체가 꿀렁이는 용수철
            private const float SpringStiffness = 420f;
            private const float SpringDamping = 15f;
            private const float SpringKick = 2.6f;

            // 단계 색(1 하늘, 2 보라, 3 금). 순서: 짙은 색, 바탕, 밝은 색
            private static readonly Color[] TierColors =
            {
                new Color(0.16f, 0.36f, 0.86f), new Color(0.38f, 0.76f, 1f), new Color(0.88f, 0.98f, 1f),
                new Color(0.42f, 0.2f, 0.86f), new Color(0.76f, 0.5f, 1f), new Color(0.98f, 0.91f, 1f),
                new Color(0.84f, 0.32f, 0.12f), new Color(1f, 0.72f, 0.26f), new Color(1f, 0.96f, 0.78f),
            };

            private static readonly int ColDeepID = Shader.PropertyToID("_ColDeep");
            private static readonly int ColBaseID = Shader.PropertyToID("_ColBase");
            private static readonly int ColHotID = Shader.PropertyToID("_ColHot");
            private static readonly int CenterID = Shader.PropertyToID("_Center");
            private static readonly int StateID = Shader.PropertyToID("_State");
            private static readonly int HoleID = Shader.PropertyToID("_Hole");
            private static readonly int MaskColorID = Shader.PropertyToID("_MaskColor");
            private static readonly int MaskStencilID = Shader.PropertyToID("_MaskStencil");
            private static readonly int GroundID = Shader.PropertyToID("_Ground");
            private static readonly int ClockID = Shader.PropertyToID("_Clock");
            private static readonly int BurstID = Shader.PropertyToID("_Burst");
            private static readonly int BlastID = Shader.PropertyToID("_Blast");
            private static readonly int FlareID = Shader.PropertyToID("_Flare");
            private static readonly int WarpID = Shader.PropertyToID("_Warp");
            private static readonly int LightID = Shader.PropertyToID("_Light");
            private static readonly int TopTexID = Shader.PropertyToID("_TopTex");
            private static readonly int BotTexID = Shader.PropertyToID("_BotTex");
            private static readonly int TopRectID = Shader.PropertyToID("_TopRect");
            private static readonly int TopUVID = Shader.PropertyToID("_TopUV");
            private static readonly int BotRectID = Shader.PropertyToID("_BotRect");
            private static readonly int BotUVID = Shader.PropertyToID("_BotUV");
            private static readonly int TopColorID = Shader.PropertyToID("_TopColor");
            private static readonly int BotColorID = Shader.PropertyToID("_BotColor");
            private static readonly int TopGlowTexID = Shader.PropertyToID("_TopGlowTex");
            private static readonly int TopGlowRectID = Shader.PropertyToID("_TopGlowRect");
            private static readonly int TopGlowUVID = Shader.PropertyToID("_TopGlowUV");
            private static readonly int BotGlowTexID = Shader.PropertyToID("_BotGlowTex");
            private static readonly int BotGlowRectID = Shader.PropertyToID("_BotGlowRect");
            private static readonly int BotGlowUVID = Shader.PropertyToID("_BotGlowUV");
            private static readonly int TreeID = Shader.PropertyToID("_Tree");
            private static readonly int FallID = Shader.PropertyToID("_Fall");
            private static readonly int BoxID = Shader.PropertyToID("_Box");

            private static readonly List<SpriteRenderer> bodyBuffer = new List<SpriteRenderer>(6);
            private static readonly List<SpriteRenderer> shadowBuffer = new List<SpriteRenderer>(2);

            private sealed class Meal
            {
                public MeshRenderer renderer;
                public MeshRenderer mask; // 버티는 동안의 윤곽. 앞에 선 나무를 처음 삼킬 때 만든다
                public MaterialPropertyBlock block;
                public bool bActive;
                public bool bLifted;
                public bool bFront;
                public float start;
                public float holdTime;
                public float fallTime;
                public Vector2 treePx;
                public float side;
                public float seed;
            }

            private Mesh bodyMesh;
            private Mesh treeMesh;
            private Mesh dustMesh;
            private Mesh poolMesh;
            private Mesh waveMesh;
            private MeshRenderer bodyRenderer;
            private MeshRenderer dustRenderer;
            private MeshRenderer poolRenderer;
            private MeshRenderer waveRenderer;
            private Material treeMaterial;
            private Material treeMaskMaterial;
            private MaterialPropertyBlock bodyBlock;
            private MaterialPropertyBlock dustBlock;
            private readonly List<Meal> meals = new List<Meal>(24);

            private bool bPlaying;
            private bool bBurst;
            private bool bPopped;
            private float nextRumble;
            private bool bCapturing;
            private float startTime;
            private float shapeSeed;
            private float duration;
            private int tier;
            private Action onBurst;
            private Vector2 groundPx;
            private float radiusPx;
            private Vector2 mouthPx;
            private float spring;
            private float springSpeed;
            private float glow;
            private float pourUntil;
            // 지금 삼키는 나무의 빛나는 무늬(Swallow가 채우고 SwallowSprites가 쓰고 비운다)
            private Sprite topGlowSprite;
            private Sprite bottomGlowSprite;
            private Vector3 topGlowPosition;
            private Vector3 bottomGlowPosition;

            public bool IsPlaying => bPlaying;
            public bool IsOpen => bPlaying && Time.time - startTime < duration;
            public float Growth => bPlaying ? GrowthAt(Time.time - startTime) : 0f;
            public Vector3 Mouth => new Vector3(mouthPx.x / PixelsPerUnit, mouthPx.y / PixelsPerUnit, 0f);

            public void Init()
            {
                bodyBlock = new MaterialPropertyBlock();
                dustBlock = new MaterialPropertyBlock();

                MeshWriter writer = new MeshWriter();
                writer.Quad(0, Vector4.zero);
                bodyMesh = writer.Build("NGPlusBlackHoleBody");
                writer.Quad(KindWave, Vector4.zero);
                waveMesh = writer.Build("NGPlusBlackHoleWave");
                writer.Quad(KindPool, Vector4.zero);
                poolMesh = writer.Build("NGPlusBlackHolePool");

                System.Random random = new System.Random(90210);
                float Next() => (float)random.NextDouble();

                writer.Quad(KindTree, Vector4.zero);
                for (int i = 0; i < LeafCount; i++) writer.Quad(KindLeaf, new Vector4(Next(), Next(), Next(), Next()));
                for (int i = 0; i < SoilCount; i++) writer.Quad(KindSoil, new Vector4(Next(), Next(), Next(), Next()));
                treeMesh = writer.Build("NGPlusBlackHoleTree");

                for (int i = 0; i < DustCount; i++) writer.Quad(KindDust, new Vector4((i + 0.5f) / DustCount, Next(), Next(), Next()));
                for (int i = 0; i < SparkCount; i++) writer.Quad(KindSpark, new Vector4((i + Next()) / SparkCount, Next(), Next(), Next()));
                writer.Quad(KindFlare, Vector4.zero);
                for (int i = 0; i < GrainCount; i++) writer.Quad(KindGrain, new Vector4(Next(), Next(), Next(), Next()));
                for (int i = 0; i < TrailCount; i++)
                {
                    float id = (i + 0.5f) / TrailCount;
                    for (int k = 0; k < ShedPerTrail; k++) writer.Quad(KindShed, new Vector4(id, Next(), Next(), Next()));
                    // 꼬리부터 그려 뜨거운 머리가 위에 온다
                    for (int k = TrailPieces - 1; k >= 0; k--) writer.Quad(KindTrail, new Vector4(id, (float)k / TrailPieces, 1f / TrailPieces, 0f));
                }
                dustMesh = writer.Build("NGPlusBlackHoleDust");

                poolRenderer = CreateRenderer("Pool", poolMesh, GroundSortingLayer, -2);
                waveRenderer = CreateRenderer("Wave", waveMesh, AirSortingLayer, BodySortingOrder - 1);
                bodyRenderer = CreateRenderer("Body", bodyMesh, AirSortingLayer, BodySortingOrder);
                dustRenderer = CreateRenderer("Dust", dustMesh, AirSortingLayer, DustSortingOrder);
            }

            private MeshRenderer CreateRenderer(string _name, Mesh _mesh, string _layer, int _order)
            {
                GameObject child = new GameObject(_name);
                child.layer = gameObject.layer;
                child.transform.SetParent(transform, false);
                child.AddComponent<MeshFilter>().sharedMesh = _mesh;
                MeshRenderer created = child.AddComponent<MeshRenderer>();
                created.shadowCastingMode = ShadowCastingMode.Off;
                created.receiveShadows = false;
                created.lightProbeUsage = LightProbeUsage.Off;
                created.reflectionProbeUsage = ReflectionProbeUsage.Off;
                created.sortingLayerName = _layer;
                created.sortingOrder = _order;
                created.enabled = false;
                return created;
            }

            private void OnDestroy()
            {
                SetCapturing(false);
                DestroyMesh(bodyMesh);
                DestroyMesh(treeMesh);
                DestroyMesh(dustMesh);
                DestroyMesh(poolMesh);
                DestroyMesh(waveMesh);
                DestroyObject(treeMaskMaterial);
            }

            private static void DestroyMesh(Mesh _mesh) => DestroyObject(_mesh);

            private static void DestroyObject(UnityEngine.Object _object)
            {
                if (null == _object) return;
                if (Application.isPlaying) Destroy(_object);
                else DestroyImmediate(_object);
            }

            public void SetMaterials(Material _body, Material _tree, Material _dust, Material _pool)
            {
                bodyRenderer.sharedMaterial = _body;
                waveRenderer.sharedMaterial = _body;
                dustRenderer.sharedMaterial = _dust;
                poolRenderer.sharedMaterial = _pool;
                if (treeMaterial == _tree) return;

                treeMaterial = _tree;
                DestroyObject(treeMaskMaterial);
                treeMaskMaterial = new Material(_tree) { name = "NGPlusBlackHoleTree Mask", hideFlags = HideFlags.HideAndDontSave };
                treeMaskMaterial.SetFloat(MaskColorID, 0f);
                treeMaskMaterial.SetFloat(MaskStencilID, 64f);
                for (int i = 0; i < meals.Count; i++)
                {
                    meals[i].renderer.sharedMaterial = _tree;
                    if (null != meals[i].mask) meals[i].mask.sharedMaterial = treeMaskMaterial;
                }
            }

            public void StopAll()
            {
                bPlaying = false;
                onBurst = null;
                bodyRenderer.enabled = false;
                dustRenderer.enabled = false;
                poolRenderer.enabled = false;
                waveRenderer.enabled = false;
                for (int i = 0; i < meals.Count; i++) EndMeal(meals[i]);
                SetCapturing(false);
            }

            public void KeepPouring(float _until)
            {
                if (bPlaying) pourUntil = _until;
            }

            private void SetCapturing(bool _bCapture)
            {
                if (_bCapture == bCapturing) return;

                bCapturing = _bCapture;
                if (_bCapture) SortingLayerTextureGate.Acquire();
                else SortingLayerTextureGate.Release();
            }

            public void Play(Vector3 _ground, float _radius, float _duration, int _tier, Action _onBurst, float _now)
            {
                StopAll();

                bPlaying = true;
                bBurst = false;
                bPopped = false;
                nextRumble = 0f;
                startTime = _now;
                // 같은 모양으로 두 번 터지지 않게 한다(전역 난수를 쓰지 않으려고 시각과 자리에서 뽑는다)
                shapeSeed = Mathf.Floor(Mathf.Repeat(_now * 37.7f + _ground.x * 11.3f + _ground.y * 5.9f, 89f));
                pourUntil = 0f;
                duration = Mathf.Max(GrowTime, _duration);
                tier = Mathf.Clamp(_tier, 1, 3);
                onBurst = _onBurst;
                groundPx = new Vector2(Mathf.Round(_ground.x * PixelsPerUnit), Mathf.Round(_ground.y * PixelsPerUnit));
                mouthPx = groundPx + new Vector2(0f, Mathf.Round(HoverHeight * PixelsPerUnit));
                radiusPx = _radius * PixelsPerUnit;
                spring = 0f;
                springSpeed = 0f;
                glow = 0f;

                ApplyColors(bodyBlock);
                ApplyColors(dustBlock);
                Bounds bounds = new Bounds(new Vector3(_ground.x, _ground.y + HoverHeight * 0.5f, 0f), new Vector3(_radius * 2f + 24f, _radius + 24f, 10f));
                bodyRenderer.bounds = bounds;
                dustRenderer.bounds = bounds;
                poolRenderer.bounds = bounds;
                waveRenderer.bounds = bounds;
                bodyRenderer.enabled = true;
                dustRenderer.enabled = true;
                poolRenderer.enabled = true;
                SetCapturing(true);
                Draw(_now, 0f);
            }

            private void ApplyColors(MaterialPropertyBlock _block)
            {
                int first = (tier - 1) * 3;
                _block.SetColor(ColDeepID, TierColors[first]);
                _block.SetColor(ColBaseID, TierColors[first + 1]);
                _block.SetColor(ColHotID, TierColors[first + 2]);
            }

            private void LateUpdate()
            {
                if (bPlaying) Draw(Time.time, Time.deltaTime);
            }

            public void Draw(float _now, float _deltaTime)
            {
                if (false == bPlaying) return;

                float age = _now - startTime;
                float growth = GrowthAt(age);
                float collapse = Mathf.Clamp01((age - duration) / CollapseTime);
                float burstAge = age - duration - CollapseTime - HushTime;

                StepSpring(_deltaTime);
                glow = Mathf.Max(0f, glow - _deltaTime * 4.5f);

                float power = PowerByTier[tier];
                float popAge = age - PopTime;
                float wind = Mathf.Clamp01((age - duration + WindTime) / WindTime) * (1f - collapse);
                if (popAge >= 0f && false == bPopped)
                {
                    bPopped = true;
                    springSpeed = SpringKick * 2f;
                    glow = 1f;
                    Shake(PopShake);
                }

                float shadowRadius = ShadowRadiusByTier[tier] * BodyScaleAt(age) * (1f + spring + 0.14f * wind * wind);
                if (collapse > 0f)
                {
                    // 오그라들기 직전 살짝 부풀었다가 순식간에 한 점이 된다
                    float swell = Mathf.Sin(Mathf.Clamp01(collapse / 0.35f) * Mathf.PI) * 0.1f;
                    shadowRadius *= (1f + swell) * (1f - Mathf.Pow(Mathf.InverseLerp(0.3f, 1f, collapse), 1.6f));
                }
                Vector2 mouth = mouthPx + new Vector2(0f, Mathf.Round(Mathf.Sin(age * 1.7f) * 1.3f + Mathf.Sin(age * 2.9f + 1f) * 0.8f));
                if (wind > 0f)
                {
                    // 버티지 못하고 점점 크게 떤다
                    float shiver = 3f * wind * wind;
                    if (_now >= nextRumble && Application.isPlaying)
                    {
                        nextRumble = _now + RumblePeriod;
                        Shake(RumbleShake * wind / ShakeByTier[tier], RumblePeriod * 1.6f, false);
                    }
                    mouth += new Vector2(Mathf.Round((Mathf.PerlinNoise(age * 31f, 0.3f) - 0.5f) * 2f * shiver), Mathf.Round((Mathf.PerlinNoise(0.7f, age * 27f) - 0.5f) * 2f * shiver));
                }

                for (int i = 0; i < meals.Count; i++)
                {
                    if (meals[i].bActive) DrawMeal(meals[i], _now, mouth, shadowRadius);
                }

                bool bBody = shadowRadius > 0.6f;
                bodyRenderer.enabled = bBody;
                bool bWave = SetWave(age, popAge, wind, collapse, burstAge, power);
                waveRenderer.enabled = bWave;
                SetCapturing(bBody || bWave);
                bodyBlock.SetVector(CenterID, new Vector4(mouth.x, mouth.y, shadowRadius, 0f));
                if (bWave) waveRenderer.SetPropertyBlock(bodyBlock);
                if (bBody)
                {
                    bodyBlock.SetVector(StateID, new Vector4(age + wind * wind * 0.5f, Mathf.Max(glow, Mathf.Max(wind, collapse)), LensStrength, Mathf.Ceil(shadowRadius * QuadRadiusScale)));
                    bodyRenderer.SetPropertyBlock(bodyBlock);
                }

                bool bPouring = _now < pourUntil;
                float range = radiusPx * growth * (1f - collapse);
                dustBlock.SetVector(HoleID, new Vector4(mouth.x, mouth.y, bBody ? shadowRadius : 0f, 0f));
                dustBlock.SetVector(GroundID, new Vector4(groundPx.x, groundPx.y, Mathf.Max(range, 1f), collapse >= 1f ? 0f : DustByTier[tier]));
                dustBlock.SetVector(ClockID, new Vector4(age, collapse, GrainByTier[tier], 0f));
                dustBlock.SetVector(BurstID, new Vector4(burstAge, power, -popAge, shapeSeed));
                dustBlock.SetVector(BlastID, BlastAt(popAge, burstAge, power, shapeSeed));
                Vector4 flare = FlareAt(age, popAge, collapse, burstAge, power, bPouring);
                // 빛줄기는 원반 면을 따라 옆으로 찢어진다. 끝날 때의 번쩍임은 거의 둥글다.
                flare.w = burstAge >= 0f ? 1.3f : 4f;
                dustBlock.SetVector(FlareID, flare);
                dustRenderer.SetPropertyBlock(dustBlock);
                poolRenderer.enabled = range > 6f;
                poolRenderer.SetPropertyBlock(dustBlock);

                if (burstAge >= 0f && false == bBurst)
                {
                    bBurst = true;
                    Burst();
                }
                if (burstAge > GrainTime && false == bPouring) StopAll();
            }

            // 한 점의 빛, 열릴 때의 섬광, 원목이 쏟아지는 동안 드문드문 반짝이는 별빛. xy = 긴 쪽·짧은 쪽 반지름(px), z = 기운 각
            private static Vector4 FlareAt(float _age, float _popAge, float _collapse, float _burstAge, float _power, bool _bPouring)
            {
                if (_popAge < 0f)
                {
                    float size = 2f + 9f * Mathf.Pow(_age / PopTime, 2f) + 2f * Mathf.PerlinNoise(_age * 40f, 0.2f);
                    return new Vector4(size * 2.2f, size * 0.7f, DiskTilt, 0f);
                }
                if (_popAge < PopFlareTime) return Slash(_popAge / PopFlareTime, 120f * _power, 11f * _power);
                if (_collapse < 1f) return Vector4.zero;
                if (_burstAge < 0f)
                {
                    // 정적: 빛 한 점이 거의 꺼졌다가, 터지기 바로 전에 날카롭게 되살아난다
                    float still = 1f + _burstAge / HushTime;
                    float size = Mathf.Lerp(8f, 1.2f, Mathf.Clamp01(still * 1.8f)) + 9f * Mathf.Pow(Mathf.InverseLerp(0.7f, 1f, still), 2f);
                    return new Vector4(size * 2.6f, size * 0.6f, DiskTilt, 0f);
                }
                if (_burstAge < FlareTime || false == _bPouring) return Vector4.zero;

                float beat = (_burstAge - FlareTime) / TwinklePeriod;
                float pick = Mathf.PerlinNoise(Mathf.Floor(beat) * 0.77f, 0.5f);
                float left = 1f - Mathf.Repeat(beat, 1f);
                return pick < 0.4f ? Vector4.zero : new Vector4(15f * pick * left, 9f * pick * left, DiskTilt, 0f);
            }

            // 열릴 때 찢겨 날아가는 빛줄기. x = 반지름(px), y = 흩어진 정도, z = 하얀 가운데의 반지름(px), w = 모양 시드
            private static Vector4 BlastAt(float _popAge, float _burstAge, float _power, float _seed)
            {
                if (_burstAge >= 0f)
                {
                    // 끝날 때는 빛줄기 없이 가운데만 아주 짧게 하얗게 번쩍인다
                    float left = Mathf.Clamp01(1f - _burstAge / BurstFlashTime);
                    return left <= 0f ? Vector4.zero : new Vector4(1f, 0.5f, 13f * _power * left * (2f - left), 41f + _seed);
                }

                float t = (_popAge + 0.012f) / PopBlastTime;
                if (_popAge < 0f || t >= 1f) return Vector4.zero;

                float core = Mathf.Max(0f, 1f - t * 3.2f);
                return new Vector4(130f * _power, t, 15f * _power * core * core, 13f + _seed);
            }

            // 단숨에 뻗은 뒤 가늘어지며 사라지는 섬광
            private static Vector4 Slash(float _t, float _length, float _width)
            {
                float open = 1f - Mathf.Pow(1f - Mathf.Clamp01((_t + 0.04f) / 0.16f), 3f);
                float left = 1f - _t;
                return new Vector4(_length * open * (0.35f + 0.65f * left), _width * open * left * left, DiskTilt, 0f);
            }

            // 숲이 끌리고 출렁이고 밝아지는 정도를 본체 값에 채운다. 그릴 것이 없으면 거짓.
            private bool SetWave(float _age, float _popAge, float _wind, float _collapse, float _burstAge, float _power)
            {
                float pull = 0f;
                float ring = 0f;
                float ringPush = 0f;
                float light = 0f;
                if (_burstAge >= 0f)
                {
                    float t = Mathf.Clamp01(_burstAge / RingTime);
                    ring = 330f * _power * (1f - Mathf.Pow(1f - t, 2.4f));
                    ringPush = 17f * _power * (1f - t) * (1f - t);
                    light = 6f * Mathf.Pow(1f - Mathf.Clamp01(_burstAge / 0.55f), 3f);
                    // 끌려와 있던 숲이 바깥으로 튕겨 나갔다가 한 번 되돌아오며 가라앉는다
                    pull = -26f * _power * Mathf.Exp(-5.5f * _burstAge) * Mathf.Cos(_burstAge * 12f) * (1f - t);
                }
                else if (_collapse > 0f || _wind > 0f)
                {
                    float tension = _collapse > 0f ? 0.4f + 0.6f * _collapse : 0.4f * _wind * _wind;
                    pull = 60f * _power * tension;
                    light = -0.85f * tension;
                }
                else if (_popAge < 0f)
                {
                    float gather = Mathf.Pow(_age / PopTime, 1.7f);
                    pull = 17f * gather;
                    light = -0.45f * gather;
                }
                else if (_popAge < PopRingTime)
                {
                    float t = _popAge / PopRingTime;
                    ring = 190f * _power * (1f - Mathf.Pow(1f - t, 2.6f));
                    ringPush = 9f * _power * (1f - t) * (1f - t);
                    light = 1.5f * Mathf.Pow(1f - Mathf.Clamp01(_popAge / 0.3f), 2f);
                }

                bool bEnding = _wind > 0f || _collapse > 0f;
                float pullRadius = (bEnding ? 280f : 190f) * _power;
                float lightRadius = (bEnding ? 460f : 190f) * _power;
                // 터진 빛은 가운데서 시작해 숲을 훑고 나간다
                if (_burstAge >= 0f) lightRadius *= Mathf.Lerp(0.3f, 1f, 1f - Mathf.Pow(1f - Mathf.Clamp01(_burstAge / 0.3f), 2f));
                float size = Mathf.Max(Mathf.Max(0f != pull ? pullRadius : 0f, 0f != light ? lightRadius : 0f), ringPush > 0.3f ? ring * 1.3f + 24f : 0f);
                bodyBlock.SetVector(WarpID, new Vector4(pull, pullRadius, ring, ringPush));
                bodyBlock.SetVector(LightID, new Vector4(light, lightRadius, Mathf.Ceil(size), shapeSeed));
                return size > 1f;
            }

            private void Shake(float _scale)
            {
                Shake(_scale, ShakeTime * _scale, true);
            }

            private void Shake(float _scale, float _time, bool _bKick)
            {
                if (false == Application.isPlaying || false == PixelVfxCulling.IsVisible(Mouth, new Vector3(6f, 6f, 1f))) return;

                CameraMoveController camera = CameraMoveController.Instance;
                if (null == camera) return;

                camera.ShakeCameraIfStronger(ShakeByTier[tier] * _scale, _time);
                if (_bKick) camera.ShakeCameraKick(Vector3.up, KickByTier[tier] * _scale, KickTime, 0, 0f);
            }

            private void Burst()
            {
                Action callback = onBurst;
                onBurst = null;
                Shake(BurstShake);
                callback?.Invoke();
            }

            private void StepSpring(float _deltaTime)
            {
                // 프레임이 길어도 튀지 않게 잘게 나눠 푼다
                float left = Mathf.Min(_deltaTime, 0.1f);
                while (left > 0f)
                {
                    float step = Mathf.Min(left, 0.008f);
                    left -= step;
                    springSpeed += (-SpringStiffness * spring - SpringDamping * springSpeed) * step;
                    spring += springSpeed * step;
                }
                spring = Mathf.Clamp(spring, -0.12f, 0.18f);
            }

            // // 나무 삼키기

            public float Swallow(TreeVisualComponent _visual, Vector3 _treePosition, int _lift, bool _bFront, float _now)
            {
                if (null == _visual || false == IsOpen) return 0f;

                bodyBuffer.Clear();
                shadowBuffer.Clear();
                _visual.CollectLaunchRenderers(bodyBuffer, shadowBuffer);
                // 수관, 밑동과 그 위의 겹그림 한 겹을 베낀다(포자막이 있으면 포자막, 없으면 빛나는 무늬). 어느 그림인지는 정렬 순서로 가린다(TreeVisualComponent.UpdateSortingOrder).
                SpriteRenderer bottom = null;
                SpriteRenderer top = null;
                SpriteRenderer bottomGlow = null;
                SpriteRenderer topGlow = null;
                int topOrder = _visual.GetTopSortingOrder();
                int topGlowOrder = _visual.GetTopHighlightSortingOrder();
                int topShieldOrder = _visual.GetTopShieldSortingOrder();
                for (int i = 0; i < bodyBuffer.Count; i++)
                {
                    SpriteRenderer candidate = bodyBuffer[i];
                    if (candidate.sortingOrder == topOrder) top = candidate;
                    else if (candidate.sortingOrder == topOrder - 1) bottom = candidate;
                    else if (candidate.sortingOrder == topShieldOrder) topGlow = candidate;
                    else if (candidate.sortingOrder == topShieldOrder - 1) bottomGlow = candidate;
                    else if (candidate.sortingOrder == topGlowOrder) topGlow ??= candidate;
                    else if (candidate.sortingOrder == topGlowOrder - 1) bottomGlow ??= candidate;
                }
                bodyBuffer.Clear();
                shadowBuffer.Clear();
                if (null == top && null == bottom) return 0f;

                SpriteRenderer front = null != top ? top : bottom;
                topGlowSprite = null != topGlow ? topGlow.sprite : null;
                bottomGlowSprite = null != bottomGlow ? bottomGlow.sprite : null;
                // 떨림·도끼군무는 그리는 동안에만 나무를 들므로, 지금 읽는 자리는 들리기 전 자리다
                Vector3 lift = new Vector3(0f, _lift / PixelsPerUnit, 0f);
                topGlowPosition = (null != topGlow ? topGlow.transform.position : _treePosition) + lift;
                bottomGlowPosition = (null != bottomGlow ? bottomGlow.transform.position : _treePosition) + lift;
                return SwallowSprites(null != top ? top.sprite : null, null != top ? top.color : Color.white, (null != top ? top.transform.position : _treePosition) + lift,
                    null != bottom ? bottom.sprite : null, null != bottom ? bottom.color : Color.white, (null != bottom ? bottom.transform.position : _treePosition) + lift,
                    _treePosition + lift, front.sortingOrder, _now, _bFront);
            }

            public float SwallowSprites(Sprite _top, Color _topColor, Vector3 _topPosition, Sprite _bottom, Color _bottomColor, Vector3 _bottomPosition,
                Vector3 _treePosition, int _sortingOrder, float _now, bool _bFront = false)
            {
                // 닫히기 전에 다 빨려 들지 못할 나무는 서두르게 하고, 그럴 틈도 없으면 받지 않는다
                float left = startTime + duration - _now - HoldTime - HoldTimeSpread;
                if (left < MinFallTime) return 0f;

                Meal meal = TakeMeal();
                meal.bActive = true;
                meal.bLifted = false;
                meal.bFront = _bFront;
                meal.start = _now;
                meal.treePx = new Vector2(Mathf.Round(_treePosition.x * PixelsPerUnit), Mathf.Round(_treePosition.y * PixelsPerUnit));
                meal.fallTime = Mathf.Min(left, FallTime + FallTimePerUnit * Vector2.Distance(meal.treePx, mouthPx) / PixelsPerUnit);
                meal.side = Mathf.Clamp((mouthPx.x - meal.treePx.x) / 48f, -1f, 1f);
                meal.seed = Mathf.Repeat(Mathf.Abs(Mathf.Sin(meal.treePx.x * 12.9898f + meal.treePx.y * 78.233f) * 43758.547f), 1f);

                meal.holdTime = HoldTime + HoldTimeSpread * meal.seed;

                MaterialPropertyBlock block = meal.block;
                block.Clear();
                ApplyColors(block);
                block.SetVector(TreeID, meal.treePx);
                Vector4 topRect = SetSprite(block, _top, _topColor, _topPosition, meal.treePx, TopTexID, TopRectID, TopUVID, TopColorID);
                Vector4 bottomRect = SetSprite(block, _bottom, _bottomColor, _bottomPosition, meal.treePx, BotTexID, BotRectID, BotUVID, BotColorID);
                SetSprite(block, topGlowSprite, Color.white, topGlowPosition, meal.treePx, TopGlowTexID, TopGlowRectID, TopGlowUVID, 0);
                SetSprite(block, bottomGlowSprite, Color.white, bottomGlowPosition, meal.treePx, BotGlowTexID, BotGlowRectID, BotGlowUVID, 0);
                topGlowSprite = null;
                bottomGlowSprite = null;

                // 나무와 블랙홀을 함께 감싸는 상자(이 안에서만 픽셀을 되짚는다)
                Vector2 min = Vector2.Min(Vector2.Min(topRect, bottomRect), Vector2.zero) + meal.treePx;
                Vector2 max = Vector2.Max(new Vector2(topRect.x + topRect.z, topRect.y + topRect.w), new Vector2(bottomRect.x + bottomRect.z, bottomRect.y + bottomRect.w)) + meal.treePx;
                min = Vector2.Min(min, mouthPx) - Vector2.one * 22f;
                max = Vector2.Max(max, mouthPx) + Vector2.one * 22f;
                block.SetVector(BoxID, new Vector4(min.x, min.y, max.x, max.y));

                meal.renderer.bounds = new Bounds((min + max) * (0.5f / PixelsPerUnit), new Vector3((max.x - min.x) / PixelsPerUnit, (max.y - min.y) / PixelsPerUnit, 10f));
                // 버티는 동안은 원래 나무가 있던 순서에 그대로 서 있다가, 뽑히는 순간 공중으로 올라온다
                meal.renderer.sortingLayerName = ObjectSortingLayer;
                meal.renderer.sortingOrder = _sortingOrder;
                DrawMeal(meal, _now, mouthPx, ShadowRadiusByTier[tier] * GrowthAt(_now - startTime));
                meal.renderer.enabled = true;
                return meal.holdTime + meal.fallTime;
            }

            private static Vector4 SetSprite(MaterialPropertyBlock _block, Sprite _sprite, Color _color, Vector3 _position, Vector2 _treePx, int _texID, int _rectID, int _uvID, int _colorID)
            {
                if (null == _sprite)
                {
                    _block.SetTexture(_texID, Texture2D.blackTexture);
                    _block.SetVector(_rectID, new Vector4(-9999f, -9999f, 1f, 1f));
                    return Vector4.zero;
                }

                Vector4 uv = DataUtility.GetOuterUV(_sprite);
                Vector4 padding = DataUtility.GetPadding(_sprite);
                Rect rect = _sprite.rect;
                float scale = PixelsPerUnit / _sprite.pixelsPerUnit;
                Vector2 origin = new Vector2(_position.x * PixelsPerUnit, _position.y * PixelsPerUnit) - _treePx - _sprite.pivot * scale;
                Vector4 pixelRect = new Vector4(Mathf.Round(origin.x + padding.x * scale), Mathf.Round(origin.y + padding.y * scale),
                    (rect.width - padding.x - padding.z) * scale, (rect.height - padding.y - padding.w) * scale);
                _block.SetTexture(_texID, _sprite.texture);
                _block.SetVector(_rectID, pixelRect);
                _block.SetVector(_uvID, new Vector4(uv.x, uv.y, uv.z - uv.x, uv.w - uv.y));
                if (0 != _colorID) _block.SetColor(_colorID, _color);
                return pixelRect;
            }

            private void DrawMeal(Meal _meal, float _now, Vector2 _mouth, float _shadowRadius)
            {
                float age = _now - _meal.start;
                float fall = Mathf.Clamp01((age - _meal.holdTime) / _meal.fallTime);
                if (fall >= 1f)
                {
                    EndMeal(_meal);
                    springSpeed = Mathf.Min(springSpeed + SpringKick, SpringKick * 1.4f);
                    glow = 1f;
                    return;
                }

                if (false == _meal.bLifted && age >= _meal.holdTime)
                {
                    _meal.bLifted = true;
                    _meal.renderer.sortingLayerName = AirSortingLayer;
                    _meal.renderer.sortingOrder = TreeSortingOrder;
                }

                // 버티기: 끌려가듯 휘며 부르르 떤다. 뽑힌 뒤에는 휜 모양 그대로 빨려 든다.
                float hold = Mathf.Clamp01(age / _meal.holdTime);
                float lean = _meal.side * LeanPixels * hold * hold;
                if (hold < 1f) lean += Mathf.Sin(age * 95f + _meal.seed * 6f) * 1.6f * hold;
                float flash = Mathf.Clamp01(1f - (age - 0.035f) / 0.06f);

                // 가장 먼 점(뿌리나 나무 꼭대기)이 끝에 닿도록 낙하량을 맞춘다
                float reach = Vector2.Distance(_meal.treePx, _mouth) + 34f;
                float s = Mathf.Pow(reach, FallPower) * Mathf.Pow(fall, 1.9f);

                MaterialPropertyBlock block = _meal.block;
                block.SetVector(HoleID, new Vector4(_mouth.x, _mouth.y, _shadowRadius, 0f));
                block.SetVector(FallID, new Vector4(s, lean, flash, _meal.seed));
                block.SetVector(ClockID, new Vector4(age, _meal.holdTime, _meal.fallTime, 0f));
                _meal.renderer.SetPropertyBlock(block);
                if (null != _meal.mask && true == _meal.mask.enabled) _meal.mask.SetPropertyBlock(block);
            }

            public bool MaskHeld(bool _bOn)
            {
                bool bAny = false;
                for (int i = 0; i < meals.Count; i++)
                {
                    Meal meal = meals[i];
                    bool bShow = true == _bOn && true == meal.bActive && true == meal.bFront && false == meal.bLifted;
                    if (true == bShow && null == meal.mask)
                    {
                        meal.mask = CreateRenderer("TreeMask", treeMesh, AirSortingLayer, FrontMaskSortingOrder);
                        meal.mask.sharedMaterial = treeMaskMaterial;
                    }
                    if (null != meal.mask && meal.mask.enabled != bShow)
                    {
                        meal.mask.enabled = bShow;
                        meal.mask.bounds = meal.renderer.bounds;
                        meal.mask.SetPropertyBlock(meal.block);
                    }
                    bAny |= bShow;
                }
                return bAny;
            }

            private Meal TakeMeal()
            {
                for (int i = 0; i < meals.Count; i++)
                {
                    if (false == meals[i].bActive) return meals[i];
                }

                Meal meal = new Meal { renderer = CreateRenderer("Tree", treeMesh, AirSortingLayer, TreeSortingOrder), block = new MaterialPropertyBlock() };
                meal.renderer.sharedMaterial = treeMaterial;
                meals.Add(meal);
                return meal;
            }

            private static void EndMeal(Meal _meal)
            {
                _meal.bActive = false;
                _meal.renderer.enabled = false;
                if (null != _meal.mask) _meal.mask.enabled = false;
            }

            private sealed class MeshWriter
            {
                private readonly List<Vector3> positions = new List<Vector3>();
                private readonly List<Vector4> seeds = new List<Vector4>();
                private readonly List<int> indices = new List<int>();

                public void Quad(int _kind, Vector4 _seed)
                {
                    int first = positions.Count;
                    positions.Add(new Vector3(-1f, -1f, _kind));
                    positions.Add(new Vector3(-1f, 1f, _kind));
                    positions.Add(new Vector3(1f, 1f, _kind));
                    positions.Add(new Vector3(1f, -1f, _kind));
                    for (int i = 0; i < 4; i++) seeds.Add(_seed);
                    indices.Add(first);
                    indices.Add(first + 1);
                    indices.Add(first + 2);
                    indices.Add(first);
                    indices.Add(first + 2);
                    indices.Add(first + 3);
                }

                public Mesh Build(string _name)
                {
                    Mesh mesh = new Mesh { name = _name, hideFlags = HideFlags.HideAndDontSave };
                    mesh.SetVertices(positions);
                    mesh.SetUVs(0, seeds);
                    mesh.SetTriangles(indices, 0);
                    mesh.UploadMeshData(true);
                    positions.Clear();
                    seeds.Clear();
                    indices.Clear();
                    return mesh;
                }
            }
        }
    }
}
