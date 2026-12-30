using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Sprites;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// 새 게임+ 전리품 블랙홀의 본체와 나무 흡입을 그린다.
    /// 검은 구 뒤에서 같은 모양의 구들이 어긋나 점멸하며, 바닥 타일은 NGPlusTileTremble이 처리한다.
    /// </summary>
    public static class VFX_NGPlusBlackHole
    {
        /// <summary>목표 크기까지 자라는 시간(초).</summary>
        public const float GrowTime = 1.5f;
        /// <summary>끝날 때 한 점으로 오그라드는 시간(초).</summary>
        public const float CollapseTime = 0.15f;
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
        /// <summary>연출이 남아 있는가(터진 뒤 정리까지).</summary>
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
        public static void Prepare(Material _body, Material _tree)
        {
            if (null == _body || null == _tree) return;

            if (null == driver) driver = CreateDriver();
            driver.SetMaterials(_body, _tree);
        }

        /// <summary>블랙홀을 연다. _duration은 자라는 시간을 포함해 오그라들기까지의 시간(초).</summary>
        public static void Play(Vector3 _ground, float _duration, int _tier, Action _onBurst)
        {
            if (null != driver) driver.Play(_ground, _duration, _tier, _onBurst, Time.time, Time.frameCount);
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

        /// <summary>터진 뒤 원목이 쏟아지는 동안(지금부터 _seconds초) 연출 종료를 미룬다. onBurst 안에서 부른다.</summary>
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
        public static void PreviewPlay(Vector3 _ground, float _duration, int _tier, float _now) => driver.Play(_ground, _duration, _tier, null, _now, Mathf.RoundToInt(_now * 60f));
        public static void PreviewSwallow(Sprite _top, Sprite _bottom, Vector3 _position, float _now) => driver.SwallowSprites(_top, Color.white, _position, _bottom, Color.white, _position, _position, 0, _now);
        public static void PreviewDraw(float _now) { if (null != driver) driver.Draw(_now, 1f / 60f, Mathf.RoundToInt(_now * 60f)); }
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

            private const string AirSortingLayer = "FlyingItem";
            private const string ObjectSortingLayer = "Objects";
            private const int BodySortingOrder = -60;
            private const float BodyWidthScale = 1.55f;
            private const int TreeSortingOrder = -50;
            // 셰이더 NGPlusBlackHole의 GHOST_CAPACITY, BURST_PARTICLES와 같아야 한다.
            private const int GhostCapacity = 6;
            private const int BurstParticleCount = 46;
            private const int ShardCount = 16;
            private const float BurstParticleTime = 0.9f;

            // 점멸하는 구: 벌어짐, 잘림, 점멸 빠르기
            private const float GlitchSpread = 2f;
            private const float GlitchCut = 0.3f;
            private const float GlitchBlink = 2f;
            private const int GlitchSeed = 3; // 해시의 셋째 값
            private const int GhostSectors = 5; // 둘레를 나눠 맡는 구의 수
            // 구역마다의 기본 색과, 가끔 바뀌는 색(ghostPalette의 번호)
            private static readonly int[] SectorColors = { 4, 2, 3, 1, 4 };
            private static readonly int[] SwapColors = { 4, 1, 0, 2, 4 };
            private static readonly Vector2[] SideDirections = { Vector2.left, Vector2.right, new Vector2(0f, -1f), new Vector2(0f, 1f) };
            // 열리기 전에 뒤쪽 구가 커지는 크기(다 자란 본체 대비)
            private const float PrePopScale = 0.42f;
            private const float RippleTime = 0.34f;
            private const float RippleRadius = 82f;
            private const float RecoilKick = 105f;
            private const float SquashKick = -4.5f;
            private const float BurstTailTime = 2.05f;

            private static readonly float[] ShadowRadiusByTier = { 13f, 13f, 16f, 20f };
            private static readonly float[] ShakeByTier = { 6.5f, 6.5f, 7.75f, 9f };
            private const float ShakeTime = 0.42f;
            private const float PopShake = 0.55f;
            private const float BurstShake = 1f;
            private static readonly float[] KickByTier = { 0.12f, 0.12f, 0.16f, 0.2f };
            private const float KickTime = 0.2f;
            private const float RumbleShake = 2.6f;
            private const float RumblePeriod = 0.09f;

            // 나무가 버티는 시간과 빨려 드는 시간(초). 멀수록 조금 길다.
            private const float HoldTime = 0.032f;
            private const float HoldTimeSpread = 0.022f;
            private const float SwallowTime = 0.5f;
            private const float LeanPixels = 11f;
            // 낙하 법칙의 지수(셰이더 NGPlusBlackHoleTree의 FALL_POWER와 같아야 한다)
            private const float FallPower = 2.2f;

            // 본체가 꿀렁이는 용수철
            private const float SpringStiffness = 420f;
            private const float SpringDamping = 15f;
            private const float SpringKick = 2.6f;

            private static readonly int EffectID = Shader.PropertyToID("_Effect");
            private static readonly int FlowID = Shader.PropertyToID("_Flow");
            private static readonly int GroundID = Shader.PropertyToID("_Ground");
            private static readonly int SquashID = Shader.PropertyToID("_Squash");
            private static readonly int CenterID = Shader.PropertyToID("_Center");
            private static readonly int FrontCutID = Shader.PropertyToID("_FrontCut");
            private static readonly int GhostCountID = Shader.PropertyToID("_GhostCount");
            private static readonly int GhostID = Shader.PropertyToID("_Ghost");
            private static readonly int GhostColorID = Shader.PropertyToID("_GhostColor");
            private static readonly int GhostCutID = Shader.PropertyToID("_GhostCut");
            private static readonly int HoleID = Shader.PropertyToID("_Hole");
            private static readonly int MaskColorID = Shader.PropertyToID("_MaskColor");
            private static readonly int MaskStencilID = Shader.PropertyToID("_MaskStencil");
            private static readonly int ClockID = Shader.PropertyToID("_Clock");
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
            private Mesh atmosphereMesh;
            private Mesh shadowMesh;
            private Mesh rippleMesh;
            private Mesh burstMesh;
            private Mesh treeMesh;
            private MeshRenderer bodyRenderer;
            private MeshRenderer atmosphereRenderer;
            private MeshRenderer shadowRenderer;
            private MeshRenderer rippleRenderer;
            private MeshRenderer burstRenderer;
            private MaterialPropertyBlock burstBlock;
            private MaterialPropertyBlock atmosphereBlock;
            private MaterialPropertyBlock rippleBlock;
            private bool bCapturing;
            private Material treeMaterial;
            private Material treeMaskMaterial;
            private MaterialPropertyBlock bodyBlock;
            private readonly List<Meal> meals = new List<Meal>(24);

            private bool bPlaying;
            private bool bBurst;
            private bool bPopped;
            private float nextRumble;
            private float startTime;
            private int startFrame;
            private float lastEatTime;
            // 점멸하는 구(앞의 것부터). 자리는 y가 아래로 커지는 좌표다.
            private readonly Vector4[] ghostShapes = new Vector4[GhostCapacity];
            private readonly Vector4[] ghostColors = new Vector4[GhostCapacity];
            private readonly Vector4[] ghostCuts = new Vector4[GhostCapacity];
            private readonly float[] ghostSpreads = new float[GhostCapacity];
            // 남보라, 노랑, 빨강, 청록, 흰색(선형)
            private readonly Vector4[] ghostPalette = new Vector4[5];
            private int ghostCount;
            private Vector4 frontCut;
            private float duration;
            private int tier;
            private Action onBurst;
            private Vector2 groundPx;
            private Vector2 mouthPx;
            private float radiusPx;
            private Vector2 recoil;
            private Vector2 recoilSpeed;
            private Vector2 squashAxis;
            private float squash;
            private float squashSpeed;
            private float spring;
            private float springSpeed;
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
                ghostPalette[0] = PaletteColor(0.25f, 0.12f, 0.5f, 0.75f);
                ghostPalette[1] = PaletteColor(1f, 0.86f, 0.3f, 1f);
                ghostPalette[2] = PaletteColor(1f, 0.25f, 0.4f, 1f);
                ghostPalette[3] = PaletteColor(0.3f, 0.93f, 1f, 1f);
                ghostPalette[4] = PaletteColor(1f, 1f, 1f, 1f);

                MeshWriter writer = new MeshWriter();
                writer.Quad(0, Vector4.zero);
                bodyMesh = writer.Build("NGPlusBlackHoleBody");
                writer.Quad(0, Vector4.zero);
                treeMesh = writer.Build("NGPlusBlackHoleTree");

                bodyRenderer = CreateRenderer("Body", bodyMesh, AirSortingLayer, BodySortingOrder);
                writer.Quad(1, Vector4.zero);
                shadowMesh = writer.Build("NGPlusBlackHoleShadow");
                shadowRenderer = CreateRenderer("Shadow", shadowMesh, "ShockWave", -2);

                for (int i = 0; i < ShardCount; i++) writer.Quad(2, new Vector4(i, 0f, 0f, 0f));
                atmosphereMesh = writer.Build("NGPlusBlackHoleAtmosphere");
                atmosphereRenderer = CreateRenderer("Atmosphere", atmosphereMesh, AirSortingLayer, BodySortingOrder - 1);
                atmosphereBlock = new MaterialPropertyBlock();

                writer.Quad(3, Vector4.zero);
                rippleMesh = writer.Build("NGPlusBlackHoleRipple");
                rippleRenderer = CreateRenderer("Ripple", rippleMesh, AirSortingLayer, BodySortingOrder - 1);
                rippleBlock = new MaterialPropertyBlock();

                // 마지막 쿼드는 닫히는 순간의 흰 마름모
                for (int i = 0; i <= BurstParticleCount; i++) writer.Quad(4, new Vector4(i, 0f, 0f, 0f));
                burstMesh = writer.Build("NGPlusBlackHoleBurst");
                burstRenderer = CreateRenderer("Burst", burstMesh, AirSortingLayer, BodySortingOrder);
                burstBlock = new MaterialPropertyBlock();
            }

            private static Vector4 PaletteColor(float _r, float _g, float _b, float _a)
            {
                Color linear = new Color(_r, _g, _b, _a).linear;
                return linear;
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
                SetDistortionVisible(false);
                DestroyMesh(bodyMesh);
                DestroyMesh(atmosphereMesh);
                DestroyMesh(shadowMesh);
                DestroyMesh(rippleMesh);
                DestroyMesh(burstMesh);
                DestroyMesh(treeMesh);
                DestroyObject(treeMaskMaterial);
            }

            private static void DestroyMesh(Mesh _mesh) => DestroyObject(_mesh);

            private static void DestroyObject(UnityEngine.Object _object)
            {
                if (null == _object) return;
                if (Application.isPlaying) Destroy(_object);
                else DestroyImmediate(_object);
            }

            public void SetMaterials(Material _body, Material _tree)
            {
                bodyRenderer.sharedMaterial = _body;
                shadowRenderer.sharedMaterial = _body;
                atmosphereRenderer.sharedMaterial = _body;
                rippleRenderer.sharedMaterial = _body;
                burstRenderer.sharedMaterial = _body;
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
                shadowRenderer.enabled = false;
                atmosphereRenderer.enabled = false;
                burstRenderer.enabled = false;
                SetDistortionVisible(false);
                for (int i = 0; i < meals.Count; i++) EndMeal(meals[i]);
            }

            public void KeepPouring(float _until)
            {
                if (bPlaying) pourUntil = _until;
            }

            public void Play(Vector3 _ground, float _duration, int _tier, Action _onBurst, float _now, int _frame)
            {
                StopAll();

                bPlaying = true;
                bBurst = false;
                bPopped = false;
                nextRumble = 0f;
                startTime = _now;
                startFrame = _frame;
                lastEatTime = float.NegativeInfinity;
                pourUntil = 0f;
                duration = Mathf.Max(GrowTime, _duration);
                tier = Mathf.Clamp(_tier, 1, 3);
                onBurst = _onBurst;
                groundPx = new Vector2(Mathf.Round(_ground.x * PixelsPerUnit), Mathf.Round(_ground.y * PixelsPerUnit));
                mouthPx = groundPx + new Vector2(0f, Mathf.Round(HoverHeight * PixelsPerUnit));
                spring = 0f;
                springSpeed = 0f;

                recoil = Vector2.zero;
                recoilSpeed = Vector2.zero;
                squashAxis = Vector2.right;
                squash = 0f;
                squashSpeed = 0f;

                radiusPx = NGPlusTuning.BlackHoleRadius(tier) * PixelsPerUnit;
                Vector3 range = new Vector3(radiusPx * 2f / PixelsPerUnit + 3f, radiusPx / PixelsPerUnit + 4f, 2f);
                // 가장 멀리 간 뒤쪽 구와 흩어지는 입자까지 감싼다
                bodyRenderer.bounds = new Bounds(Mouth, new Vector3(7f, 7f, 2f));
                burstRenderer.bounds = new Bounds(Mouth, new Vector3(8f, 8f, 2f));
                shadowRenderer.bounds = new Bounds(_ground, new Vector3(4f, 4f, 2f));
                atmosphereRenderer.bounds = new Bounds(_ground + Vector3.up * HoverHeight * 0.5f, range);
                rippleRenderer.bounds = new Bounds(Mouth, new Vector3(7f, 7f, 2f));
                Draw(_now, 0f, _frame);
            }

            private void LateUpdate()
            {
                if (bPlaying) Draw(Time.time, Time.deltaTime, Time.frameCount);
            }

            public void Draw(float _now, float _deltaTime, int _frame)
            {
                if (false == bPlaying) return;

                float age = _now - startTime;
                float collapse = Mathf.Clamp01((age - duration) / CollapseTime);
                float burstAge = age - (duration + CollapseTime);

                for (int i = 0; i < meals.Count; i++)
                {
                    Meal meal = meals[i];
                    if (meal.bActive && _now >= meal.start + SwallowTime) FinishMeal(meal);
                }
                StepSpring(_deltaTime);

                float popAge = age - PopTime;
                float wind = Mathf.Clamp01((age - duration + WindTime) / WindTime) * (1f - collapse);
                if (popAge >= 0f && false == bPopped)
                {
                    bPopped = true;
                    springSpeed = SpringKick * 2f;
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

                mouth += new Vector2(Mathf.Round(recoil.x), Mathf.Round(recoil.y));
                for (int i = 0; i < meals.Count; i++)
                {
                    if (meals[i].bActive) DrawMeal(meals[i], _now, mouth, shadowRadius);
                }

                // 열리기 전에는 검은 구 없이 뒤쪽 구만 깜빡인다
                bool bBlack = shadowRadius > 0.6f;
                float blackRadius = shadowRadius * BodyWidthScale;
                float reach = BuildGhosts(age, _now, blackRadius, wind, collapse, burstAge);
                bodyRenderer.enabled = bBlack || ghostCount > 0;
                if (bodyRenderer.enabled)
                {
                    bodyBlock.SetVector(CenterID, new Vector4(mouth.x, mouth.y, blackRadius, reach));
                    bodyBlock.SetVector(GroundID, new Vector4(groundPx.x, groundPx.y, 0f, 0f));
                    bodyBlock.SetVector(SquashID, new Vector4(squashAxis.x, squashAxis.y, squash, 0f));
                    bodyBlock.SetVector(EffectID, new Vector4(age, 1f, 0f, 0f));
                    bodyBlock.SetVector(FrontCutID, frontCut);
                    bodyBlock.SetFloat(GhostCountID, ghostCount);
                    bodyBlock.SetVectorArray(GhostID, ghostShapes);
                    bodyBlock.SetVectorArray(GhostColorID, ghostColors);
                    bodyBlock.SetVectorArray(GhostCutID, ghostCuts);
                    bodyRenderer.SetPropertyBlock(bodyBlock);
                    shadowRenderer.SetPropertyBlock(bodyBlock);
                }

                shadowRenderer.enabled = bBlack;
                atmosphereRenderer.enabled = bBlack && age >= PopTime && collapse < 1f;
                if (atmosphereRenderer.enabled)
                {
                    atmosphereBlock.SetVector(CenterID, new Vector4(mouth.x, mouth.y, blackRadius, 0f));
                    atmosphereBlock.SetVector(GroundID, new Vector4(groundPx.x, groundPx.y, radiusPx * BodyScaleAt(age), 0f));
                    atmosphereBlock.SetVector(FlowID, new Vector4(age, 0f, 0f, 0f));
                    atmosphereRenderer.SetPropertyBlock(atmosphereBlock);
                }

                burstRenderer.enabled = burstAge >= 0f && burstAge < BurstParticleTime;
                if (burstRenderer.enabled)
                {
                    burstBlock.SetVector(CenterID, new Vector4(mouthPx.x, mouthPx.y, 0f, 0f));
                    burstBlock.SetVector(FlowID, new Vector4(burstAge, 0f, 0f, 0f));
                    burstRenderer.SetPropertyBlock(burstBlock);
                }

                bool bRipple = burstAge >= 0f && burstAge < RippleTime;
                SetDistortionVisible(bBlack || bRipple);
                if (bRipple)
                {
                    float progress = burstAge / RippleTime;
                    float radius = Mathf.Lerp(2f, RippleRadius, 1f - (1f - progress) * (1f - progress));
                    rippleBlock.SetVector(CenterID, new Vector4(mouthPx.x, mouthPx.y, radius, 0f));
                    rippleBlock.SetVector(EffectID, new Vector4(progress, 0f, 0f, 0f));
                    rippleRenderer.SetPropertyBlock(rippleBlock);
                }
                else if (bBlack) rippleRenderer.SetPropertyBlock(bodyBlock);

                if (burstAge >= 0f && false == bBurst)
                {
                    bBurst = true;
                    Burst();
                }
                if (burstAge > BurstTailTime && _now >= pourUntil) StopAll();
            }

            private void SetDistortionVisible(bool _visible)
            {
                rippleRenderer.enabled = _visible;
                if (bCapturing == _visible) return;
                bCapturing = _visible;
                if (_visible) SortingLayerTextureGate.Acquire();
                else SortingLayerTextureGate.Release();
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
                    recoilSpeed += (-SpringStiffness * recoil - SpringDamping * recoilSpeed) * step;
                    recoil += recoilSpeed * step;
                    squashSpeed += (-SpringStiffness * squash - SpringDamping * squashSpeed) * step;
                    squash += squashSpeed * step;
                }
                spring = Mathf.Clamp(spring, -0.12f, 0.18f);
                recoil = Vector2.ClampMagnitude(recoil, 9f);
                squash = Mathf.Clamp(squash, -0.23f, 0.23f);
            }

            // // 점멸하는 구

            // 그 순간의 뒤쪽 구와 앞 구의 잘림을 채우고, 가장 멀리 그려지는 거리(px)를 돌려준다. 시각만으로 정해진다.
            private float BuildGhosts(float _age, float _now, float _radius, float _wind, float _collapse, float _burstAge)
            {
                ghostCount = 0;
                frontCut = new Vector4(0f, 0f, 0f, 1f);
                if (_burstAge >= 0f) return _radius;

                // 열릴 때마다 다른 점멸이 나오게 한다
                int salt = unchecked(startFrame * 7919);
                // 삼킨 직후, 떨 때, 열린 직후, 닫힐 때는 늘 폭발한다
                bool bBurstBeat = KickAt(_age, _now, salt) > 0.32f || _wind > 0.35f || _age < PopTime + 0.12f || _collapse > 0f;
                bool bHold = false;
                bool bShiver = false;
                float power = 1f;
                int slow = Mathf.FloorToInt(_age * 7.5f * GlitchBlink);
                if (false == bBurstBeat)
                {
                    float roll = Hash(slow + salt, 70, GlitchSeed);
                    bHold = roll < 0.27f;
                    bShiver = false == bHold && roll < 0.45f;
                    bBurstBeat = false == bHold && false == bShiver;
                    power = 0.55f + 0.45f * Hash(slow + salt, 75);
                }

                int beat;
                if (bBurstBeat) beat = Mathf.FloorToInt(_age * 30f * GlitchBlink);
                else if (bShiver) beat = Mathf.FloorToInt(_age * 13f * GlitchBlink) + 9000;
                else beat = slow + 20000;
                beat += salt;

                float ghostRadius = _radius;
                if (_age > 0f && _age < PopTime) ghostRadius = ShadowRadiusByTier[tier] * BodyWidthScale * PrePopScale * Mathf.SmoothStep(0f, 1f, _age / PopTime);

                float reach = _radius;
                if (ghostRadius >= 1.5f)
                {
                    // 둘레를 N등분해 구마다 한 구역씩 맡기고 통째로 돌려, 한쪽으로 몰리지 않게 한다
                    float rotation = Hash(beat, 60, GlitchSeed) * 6.283f;
                    int axis = Hash(beat, 61, GlitchSeed) < 0.5f ? 0 : 1;
                    float skip = bBurstBeat ? 0.8f : (bShiver ? 0.65f : 0.4f);
                    for (int i = 0; i < GhostSectors; i++)
                    {
                        int key = i * 17;
                        bool bAlwaysOn = false == bBurstBeat && false == bShiver && i < 2;
                        if (false == bAlwaysOn && Hash(beat, key + 1, GlitchSeed) > skip && (i < GhostSectors - 1 || 0 < ghostCount)) continue;

                        float angle = rotation + (i + 0.15f + 0.7f * Hash(beat, key + 2, GlitchSeed)) * 6.283f / GhostSectors;
                        float roll = Hash(beat, key + 3, GlitchSeed);
                        float distance = (bBurstBeat ? (2.5f + 4.5f * roll) * power : 2f + 1.8f * roll) * GlitchSpread;
                        int color = SectorColors[i];
                        if (Hash(beat, key + 4, GlitchSeed) < 0.25f) color = SwapColors[(int)(Hash(beat, key + 9, GlitchSeed) * SwapColors.Length)];

                        // 가로로 잘린 구와 세로로 잘린 구를 번갈아 둔다
                        Vector4 piece = new Vector4(0f, 0f, 0f, 1f);
                        float cutChance = (bBurstBeat ? 0.95f : 0.8f) * Mathf.Min(1f, GlitchCut * 2f);
                        if (Hash(beat, key + 5, GlitchSeed) < cutChance)
                        {
                            float width = bBurstBeat ? 4f + 6f * Hash(beat, key + 6, GlitchSeed) * power : 2.5f + 2.5f * Hash(beat, key + 6, GlitchSeed);
                            int thickness = 3 + (int)(Hash(beat, key + 10, GlitchSeed) * (bBurstBeat ? 8f : 11f));
                            int direction = 0 != ((i + axis) & 1) ? -1 : 1;
                            piece = new Vector4(width * GlitchCut * Mathf.Min(1.6f, GlitchSpread), bBurstBeat ? 0.24f : 0.14f, thickness,
                                direction * (1 + (int)(Hash(beat, key + 11, GlitchSeed) * 4000f)));
                        }

                        float size = ghostRadius + (Hash(beat, key + 7, GlitchSeed) < 0.2f ? 1f : 0f);
                        Vector2 offset = new Vector2(Mathf.Floor(Mathf.Cos(angle) * distance + 0.5f), Mathf.Floor(Mathf.Sin(angle) * distance + 0.5f));
                        reach = Mathf.Max(reach, AddGhost(offset, size, color, distance, piece));
                    }

                    // 구에서 떨어져 나간 얇은 토막. 왼쪽·오른쪽·위·아래 가운데 한 곳
                    if (bBurstBeat)
                    {
                        int side = (int)(Hash(beat, 1, 44) * 4f);
                        float far = (5f + 5f * Hash(beat, 2, 44)) * GlitchSpread * power;
                        Vector2 offset = SideDirections[side] * far;
                        Vector4 piece = new Vector4(4f * GlitchCut, 0.8f, 2 + (int)(Hash(beat, 4, 44) * 3f),
                            (side < 2 ? 1 : -1) * (1 + (int)(Hash(beat, 5, 44) * 4000f)));
                        reach = Mathf.Max(reach, AddGhost(offset, ghostRadius, Hash(beat, 3, 44) < 0.6f ? 4 : 2, 99f, piece));
                    }
                }

                // 가장 심한 순간에는 앞의 검은 구도 잠깐 잘린다
                if (bBurstBeat && _radius > 5f && Hash(beat, 80) < 0.5f * power)
                {
                    frontCut = new Vector4((3f + 5f * Hash(beat, 81)) * GlitchCut, 0.1f, 5 + (int)(Hash(beat, 82) * 9f),
                        (Hash(beat, 87) < 0.5f ? -1 : 1) * (1 + (int)(Hash(beat, 83) * 4000f)));
                }

                return reach + 1f;
            }

            // 벌어진 거리(_distance)가 가까운 순서로 끼워 넣고, 그 구가 닿는 가장 먼 거리를 돌려준다.
            private float AddGhost(Vector2 _offset, float _radius, int _color, float _distance, Vector4 _cut)
            {
                int at = ghostCount;
                while (0 < at && ghostSpreads[at - 1] > _distance)
                {
                    ghostShapes[at] = ghostShapes[at - 1];
                    ghostColors[at] = ghostColors[at - 1];
                    ghostCuts[at] = ghostCuts[at - 1];
                    ghostSpreads[at] = ghostSpreads[at - 1];
                    at--;
                }

                ghostShapes[at] = new Vector4(_offset.x, _offset.y, _radius, 0f);
                ghostColors[at] = ghostPalette[_color];
                ghostCuts[at] = _cut;
                ghostSpreads[at] = _distance;
                ghostCount++;
                return _offset.magnitude + _radius + _cut.x;
            }

            // 점멸을 폭발로 몰아 가는 충격의 세기
            private float KickAt(float _age, float _now, int _salt)
            {
                float kick = Mathf.Max(Pulse(_age, 0.1f, 0.35f), Pulse(_age, PopTime, 1f));

                // 1.7초 뒤부터 0.75 ~ 1.45초마다
                float at = 1.7f;
                for (int i = 0; at < duration - 0.6f; i++)
                {
                    kick = Mathf.Max(kick, Pulse(_age, at, 0.5f + 0.5f * Hash(i + _salt, 8)));
                    at += 0.75f + 0.7f * Hash(i + _salt, 12);
                }

                for (int i = 0; i < 4; i++) kick = Mathf.Max(kick, Pulse(_age, duration - WindTime + 0.02f + i * 0.13f, 0.5f + 0.17f * i));
                kick = Mathf.Max(kick, Pulse(_age, duration + 0.03f, 1.25f));

                // 나무를 삼킨 직후
                float eaten = _now - lastEatTime;
                if (eaten >= 0f && eaten <= 1f) kick = Mathf.Max(kick, 0.6f * Mathf.Exp(-9f * eaten));
                return kick;
            }

            private static float Pulse(float _age, float _at, float _strength)
            {
                float passed = _age - _at;
                return passed >= 0f && passed < 0.4f ? _strength * Mathf.Exp(-10f * passed) : 0f;
            }

            // 정수 해시. 0 이상 1 미만
            private static float Hash(int _a, int _b, int _c = 0)
            {
                unchecked
                {
                    uint hash = (uint)(_a + 1) * 0x9e3779b9u + (uint)(_b + 7) * 0x7feb352du + (uint)(_c + 3) * 0x51ed270bu;
                    hash = (hash ^ (hash >> 16)) * 0x7feb352du;
                    hash = (hash ^ (hash >> 15)) * 0x846ca68bu;
                    hash ^= hash >> 16;
                    return (hash >> 8) * (1f / 16777216f);
                }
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
                // 닫히기 시작하기 전에 0.5초 연출을 마칠 수 있는 나무만 받는다.
                if (_now + SwallowTime > startTime + duration) return 0f;

                Meal meal = TakeMeal();
                meal.bActive = true;
                meal.bLifted = false;
                meal.bFront = _bFront;
                meal.start = _now;
                meal.treePx = new Vector2(Mathf.Round(_treePosition.x * PixelsPerUnit), Mathf.Round(_treePosition.y * PixelsPerUnit));
                meal.side = Mathf.Clamp((mouthPx.x - meal.treePx.x) / 48f, -1f, 1f);
                meal.seed = Mathf.Repeat(Mathf.Abs(Mathf.Sin(meal.treePx.x * 12.9898f + meal.treePx.y * 78.233f) * 43758.547f), 1f);

                meal.holdTime = HoldTime + HoldTimeSpread * meal.seed;
                meal.fallTime = SwallowTime - meal.holdTime;

                MaterialPropertyBlock block = meal.block;
                block.Clear();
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

            private void FinishMeal(Meal _meal)
            {
                Vector2 incoming = _meal.treePx - mouthPx;
                squashAxis = incoming.sqrMagnitude > 0.01f ? incoming.normalized : Vector2.up;
                recoilSpeed = Vector2.ClampMagnitude(recoilSpeed + squashAxis * RecoilKick, RecoilKick * 2f);
                squashSpeed = Mathf.Max(squashSpeed + SquashKick, SquashKick * 1.6f);
                lastEatTime = _meal.start + SwallowTime;
                EndMeal(_meal);
            }

            private void DrawMeal(Meal _meal, float _now, Vector2 _mouth, float _shadowRadius)
            {
                float age = _now - _meal.start;
                float fall = Mathf.Clamp01((age - _meal.holdTime) / _meal.fallTime);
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
                float flash = 1f - Mathf.Clamp01(age / _meal.holdTime);

                // 가장 먼 점(뿌리나 나무 꼭대기)이 끝에 닿도록 낙하량을 맞춘다
                float reach = Vector2.Distance(_meal.treePx, _mouth) + 34f;
                float s = Mathf.Pow(reach, FallPower) * Mathf.Pow(fall, 1.35f);

                MaterialPropertyBlock block = _meal.block;
                block.SetVector(HoleID, new Vector4(_mouth.x, _mouth.y, _shadowRadius, _shadowRadius * BodyWidthScale));
                block.SetVector(SquashID, new Vector4(squashAxis.x, squashAxis.y, squash, 0f));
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
