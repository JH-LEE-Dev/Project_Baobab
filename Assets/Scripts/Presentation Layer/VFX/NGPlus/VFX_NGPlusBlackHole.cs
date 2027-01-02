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
    ///  1. 맺히기(0 ~ PopTime): 숲과 빛이 허공의 한 점으로 끌려가고, 색이 어긋난 구들이 먼저 깜빡인다.
    ///     열리기(PopTime): 섬광이 찢어지며 검은 구가 튀어나온다. 출렁임이 숲을 훑고 카메라가 흔들린다.
    ///     자라기(PopTime ~ GrowTime): 목표 크기까지 자란다.
    ///  2. 떠 있기: 검은 구가 숨 쉬듯 부풀고 늘어나며 천천히 떠다닌다. 범위 안의 별가루가 끌려오고, 번개가 범위 안의 땅에 드문드문 꽂힌다(NGPlusBlackHoleBolts, 판정 없음).
    ///  3. 삼키기(Swallow): 나무가 하얗게 번쩍이고(번개가 친 지 좀 됐으면 그 나무에 꽂힌다), 잠깐 버티며 휘다가 뿌리째 뽑혀 길게 늘어나며 빨려 든다. 다 삼키면 구가 그쪽으로 밀리고 찌그러진다.
    ///  4. 끝: 닫히기 직전(WindTime) 구가 떨며 숲을 끌어당긴다. duration에 순식간에 한 점으로 오그라들고(CollapseTime), 아주 짧게 멈췄다가(HushTime) 터진다.
    ///     터지는 순간 빛과 출렁임이 숲을 훑고 지나가고, 가는 빛 꼬리와 별가루가 풀려나 내려앉는다. 이때 onBurst를 부른다(원목 배출).
    ///
    /// 단계 차이: 색은 한 계열씩(하늘 / 분홍·보라 / 금), 점멸은 모양, 세기, 구에 대한 비율이 모두 같다. 번개는 한 줄기 / 끝에서 갈라짐 / 뿌리처럼 퍼짐.
    ///     열리고 닫힐 때 1단계는 섬광과 흔들림이 작고, 2단계는 크게 부풀며 튀어나오고 별가루가 살랑이고, 3단계는 땅이 먼저 울린다.
    ///
    /// 층: 그림자는 나무 그림자와 같은 바닥(TreeShadow 레이어), 번개가 비춘 빛은 그 위 바닥(ShockWave 레이어, 나무·캐릭터 뒤), 나머지는 공중(FlyingItem 레이어). 본체는 Objects 레이어까지 그린 화면을 휘어 보여 주므로
    /// 떠 있는 동안 SortingLayerTextureGate에 사용자로 등록한다. 번개는 구 뒤와 앞을 두 렌더러로 나눠 그린다.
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
        public const int FrontMaskSortingOrder = -63;
        /// <summary>그 윤곽을 지우는 순서. 본체 바로 다음, 빨려 드는 나무와 별가루보다 먼저다.</summary>
        public const int FrontMaskClearSortingOrder = -59;

        /// <summary>낙하 법칙의 지수(셰이더 NGPlusBlackHoleFall의 FALL_POWER와 같아야 한다).</summary>
        internal const float FallPower = 2.2f;
        // 삼킨 나무가 뽑힌 뒤 빨라지는 정도와, 밑동에서 가장 먼 점까지의 여유(px). 체력바도 같은 값으로 따라 떨어진다.
        internal const float FallEase = 1.9f;
        internal const float TreeReach = 34f;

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
        public static void Prepare(Material _body, Material _tree, Material _dust, Material _pool, Material _shadow, Material _bar)
        {
            if (null == _body || null == _tree || null == _dust || null == _pool) return;

            if (null == driver) driver = CreateDriver();
            driver.SetMaterials(_body, _tree, _dust, _pool, _shadow, _bar);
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
        /// <param name="_gemGrade">삼키는 순간 이 등급의 보석 나무로 변한 뒤 빨려 든다. None이면 지금 모습 그대로다.</param>
        public static float Swallow(TreeVisualComponent _visual, Vector3 _treePosition, int _lift, bool _bFront, TreeGrade _gemGrade)
        {
            return null != driver ? driver.Swallow(_visual, _treePosition, _lift, _bFront, _gemGrade, Time.time) : 0f;
        }

        /// <summary>방금 Swallow로 삼킨 나무가 버티다 뿌리째 뽑혀 빨려 들기 시작할 때까지의 시간(초).</summary>
        public static float HoldTimeOfLast => null != driver ? driver.HoldTimeOfLast : 0f;

        /// <summary>체력바를 빨아들일 수 있는지(재질이 없으면 부른 쪽이 체력바를 그냥 숨긴다).</summary>
        public static bool CanSwallowBar => null != driver && driver.CanSwallowBar;

        /// <summary>방금 Swallow로 삼킨 나무의 체력바를 함께 빨아들인다. 부르는 순간의 그림을 베낀다.</summary>
        public static void SwallowBar(NGPlusBarPicture _picture)
        {
            if (null != driver) driver.SwallowBar(_picture, Time.time);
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
        public static void PreviewPlay(Vector3 _ground, float _duration, int _tier, float _now) => driver.Play(_ground, _duration, _tier, null, _now, Mathf.RoundToInt(_now * 60f));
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
            private const string ShadowSortingLayer = "TreeShadow"; // 나무·드론·부메랑·운석 그림자와 같은 층
            private const string AirSortingLayer = "FlyingItem";
            private const string ObjectSortingLayer = "Objects";
            private const int BodySortingOrder = -61;
            // 구 뒤의 번개(앞에 선 나무·캐릭터 뒤)와 앞의 번개
            private const int BackBoltSortingOrder = -60;
            private const int FrontBoltSortingOrder = -38;
            private const int TreeSortingOrder = -50;
            private const int DustSortingOrder = -40;
            private const int BarSortingOrder = -36; // 체력바는 늘 맨 앞에 떠 있던 것이라 이 연출의 모든 것보다 앞이다

            // 조각 종류(셰이더와 같아야 한다)
            private const int KindPool = 0;
            private const int KindDust = 1;
            private const int KindSpark = 2;
            private const int KindFlare = 3;
            private const int KindGrain = 4;
            private const int KindTrail = 5;
            private const int KindShed = 6;
            private const int KindWave = 1;
            private const int KindBolt = 2;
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

            // 단계별 본체의 기준 반지름(px, 검은 구는 여기에 BodyWidthScale을 곱한다)과 별가루 양(DustCount에 대한 비율)
            private static readonly float[] ShadowRadiusByTier = { 13f, 13f, 16f, 20f };
            private const float BodyWidthScale = 1.55f;
            private static readonly float[] DustByTier = { 0.4f, 0.4f, 0.62f, 1f };
            // 끝날 때 풀려나는 별가루의 양
            private static readonly float[] GrainByTier = { 0.4f, 0.4f, 0.75f, 1f };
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
            // 섬광이 찢어지는 각(본체 재질의 Roll과 같다)
            private const float FlashTilt = -17f * Mathf.Deg2Rad;
            // 섬광이 걷히는 시간과, 그 뒤 남은 별빛이 깜빡이는 간격(초)
            private const float PopFlareTime = 0.3f;
            private const float FlareTime = 0.36f;
            private const float PopBlastTime = 0.36f;
            private const float BurstFlashTime = 0.13f;
            // 열리고 닫힐 때의 단계 차이: 섬광과 빛의 크기, 튀어나오며 부푸는 힘, 닫히기 직전의 떨림
            private static readonly float[] FlashByTier = { 0.5f, 0.5f, 0.8f, 1f };
            private static readonly float[] PopKickByTier = { 1f, 1f, 2.4f, 2f };
            private static readonly float[] ShiverByTier = { 0.4f, 0.4f, 0.7f, 1f };
            // 열릴 때와 터질 때 출렁임이 숲을 훑는 시간(초)
            private const float PopRingTime = 0.5f;
            private const float RingTime = 0.85f;
            // 닫히기 직전 땅울림(세기, 간격 초)
            private const float RumbleShake = 2.6f;
            private const float RumblePeriod = 0.09f;
            // 풀려난 별가루가 다 사라지는 시간(초)
            private const float GrainTime = 2.05f;
            private const float TwinklePeriod = 0.11f;

            // 화면이 휘는 넓이(기준 반지름의 배수)
            private const float QuadRadiusScale = 4.8f;
            // 뒤쪽 화면이 휘는 세기. 1이면 실제 계산값인데, 바로 뒤에 나무가 있으면 그 색이 굵은 고리로 번져 구보다 눈에 띄고 나무를 겨누기 어렵다.
            private const float LensStrength = 0.12f;
            // 열리고 닫히고 터질 때 숲이 끌리고 출렁이는 거리에 곱한다. 크면 화면이 울렁여 플레이를 가린다.
            private const float WarpStrength = 0.18f;

            // 나무가 버티는 시간과 빨려 드는 시간(초). 멀수록 조금 길다.
            private const float HoldTime = 0.14f;
            private const float HoldTimeSpread = 0.14f;
            private const float FallTime = 0.4f;
            private const float FallTimePerUnit = 0.03f;
            private const float MinFallTime = 0.2f;
            private const float LeanPixels = 11f;
            // 나무가 휘는 높이(px). NGPlusBlackHoleTree의 TREE_HEIGHT와 같아야 한다.
            private const float TreeHeight = 56f;
            // 삼키는 순간 보석으로 변한 나무는 변한 모습이 보이게 이만큼 더 버틴다(초)
            private const float GemHoldTime = 0.2f;
            private const int GemRows = 9; // 셰이더 NGPlusBlackHoleTree의 GEM_ROWS와 같아야 한다

            // 본체가 꿀렁이는 용수철
            private const float SpringStiffness = 420f;
            private const float SpringDamping = 15f;
            private const float SpringKick = 2.6f;
            // 나무를 삼키면 그쪽으로 밀리고 찌그러지는 정도
            private const float RecoilKick = 105f;
            private const float SquashKick = -4.5f;

            // 가만히 떠 있을 때의 움직임: 숨 쉬듯 부푸는 비율, 물방울처럼 늘어나는 비율
            private const float BreathAmount = 0.045f;
            private const float IdleSquash = 0.05f;
            // 형태를 버티지 못하는 움직임: 겉면 세 곳이 차례로 새 쪽으로 밀려 나가거나 패이고, 제자리로 오기 전에 다음 것이 온다. 가끔은 크게 뒤틀린다.
            private const int LumpCount = 3; // 셰이더 NGPlusBlackHole의 LUMP_COUNT와 같아야 한다
            private const float LumpStiffness = 300f;
            private const float LumpDamping = 9f;
            private const float LumpHeaveChance = 0.4f;
            private static readonly float[] LumpWidths = { 2f, 3f, 5f }; // 클수록 뾰족하다

            // 번개 사이의 시간(초): 땅에 치는 것, 삼키는 나무에 치는 것이 앞 번개와 떨어져야 하는 시간, 열린 뒤 첫 번개까지
            private const float BoltGapMin = 0.8f;
            private const float BoltGapMax = 1.6f;
            private const float BoltGapTree = 0.6f;
            private const float BoltDelay = 0.8f;
            // 닫히기 전 이 시간(초) 동안은 새로 치지 않는다. 마지막 번개가 다 꺼진 뒤에 닫힌다.
            private const float BoltHush = 0.85f;

            // 점멸하는 구: 벌어짐, 잘림, 점멸 빠르기
            private const float GlitchSpread = 2f;
            private const float GlitchCut = 0.3f;
            private const float GlitchBlink = 2f;
            private const int GlitchSeed = 3; // 해시의 셋째 값
            private const int GhostCapacity = 6; // 셰이더 NGPlusBlackHole의 GHOST_CAPACITY와 같아야 한다
            private const int GhostSectors = 5; // 둘레를 나눠 맡는 구의 수
            // 구역마다의 기본 색과, 가끔 바뀌는 색(ghostPalette의 번호)
            private static readonly int[] SectorColors = { 4, 2, 3, 1, 4 };
            private static readonly int[] SwapColors = { 4, 1, 0, 2, 4 };
            private static readonly Vector2[] SideDirections = { Vector2.left, Vector2.right, new Vector2(0f, -1f), new Vector2(0f, 1f) };
            // 점멸은 세 단계가 같다. px 값들은 3단계 구에서 잰 것이라 작은 구에서는 구 크기만큼 줄여 비율을 맞춘다.
            private const float GlitchHold = 0.27f; // 가만히 있는 때의 비율
            // 열리기 전에 뒤쪽 구가 커지는 크기(다 자란 본체 대비)
            private const float PrePopScale = 0.42f;

            // 단계 색(1 하늘, 2 보라, 3 금). 순서: 짙은 색, 바탕, 밝은 색
            private static readonly Color[] TierColors =
            {
                new Color(0.16f, 0.36f, 0.86f), new Color(0.38f, 0.76f, 1f), new Color(0.88f, 0.98f, 1f),
                new Color(0.42f, 0.2f, 0.86f), new Color(0.76f, 0.5f, 1f), new Color(0.98f, 0.91f, 1f),
                new Color(0.84f, 0.32f, 0.12f), new Color(1f, 0.72f, 0.26f), new Color(1f, 0.96f, 0.78f),
            };

            // 뒤쪽 구의 색(단계마다 한 계열 다섯 가지: 짙은 색, 강한 색 둘, 옅은 색, 흰색)
            private static readonly Color[] GhostColors =
            {
                new Color(0.1f, 0.2f, 0.55f, 0.75f), new Color(0.62f, 0.95f, 1f), new Color(0.2f, 0.5f, 1f), new Color(0.3f, 0.86f, 1f), Color.white,
                new Color(0.3f, 0.1f, 0.5f, 0.75f), new Color(1f, 0.36f, 0.72f), new Color(0.66f, 0.38f, 1f), new Color(1f, 0.74f, 0.92f), Color.white,
                new Color(0.45f, 0.14f, 0.06f, 0.75f), new Color(1f, 0.9f, 0.5f), new Color(1f, 0.5f, 0.12f), new Color(1f, 0.76f, 0.18f), Color.white,
            };
            // 번개 테두리의 두 색
            private static readonly Color[] BoltColors =
            {
                new Color(0.3f, 0.9f, 1f), new Color(0.3f, 0.5f, 1f),
                new Color(0.72f, 0.5f, 1f), new Color(1f, 0.36f, 0.8f),
                new Color(1f, 0.84f, 0.3f), new Color(1f, 0.46f, 0.14f),
            };

            private static readonly int LumpID = Shader.PropertyToID("_Lump");
            private static readonly int FringeAID = Shader.PropertyToID("_FringeA");
            private static readonly int FringeBID = Shader.PropertyToID("_FringeB");
            private static readonly int ColBoltID = Shader.PropertyToID("_ColBolt");
            private static readonly int ColDeepID = Shader.PropertyToID("_ColDeep");
            private static readonly int ColBaseID = Shader.PropertyToID("_ColBase");
            private static readonly int ColHotID = Shader.PropertyToID("_ColHot");
            private static readonly int CenterID = Shader.PropertyToID("_Center");
            private static readonly int StateID = Shader.PropertyToID("_State");
            private static readonly int ShadowID = Shader.PropertyToID("_Shadow");
            private static readonly int HoleID = Shader.PropertyToID("_Hole");
            private static readonly int SquashID = Shader.PropertyToID("_Squash");
            private static readonly int FlashID = Shader.PropertyToID("_Flash");
            private static readonly int FrontCutID = Shader.PropertyToID("_FrontCut");
            private static readonly int GhostCountID = Shader.PropertyToID("_GhostCount");
            private static readonly int GhostID = Shader.PropertyToID("_Ghost");
            private static readonly int GhostColorID = Shader.PropertyToID("_GhostColor");
            private static readonly int GhostCutID = Shader.PropertyToID("_GhostCut");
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
            private static readonly int TopGemID = Shader.PropertyToID("_TopGem");
            private static readonly int BotGemID = Shader.PropertyToID("_BotGem");
            private static readonly int HdrID = Shader.PropertyToID("_HDRIntensity");
            // 보석 재질의 값. 셰이더 NGPlusBlackHoleTree의 Gem이 이 순서로 읽는다(색 두 줄 다음부터).
            private static readonly int[] GemFloatIDs =
            {
                Shader.PropertyToID("_RainbowAmount"), Shader.PropertyToID("_RainbowHueBase"), Shader.PropertyToID("_RainbowHueRange"), Shader.PropertyToID("_RainbowSaturation"),
                Shader.PropertyToID("_FacetSize"), Shader.PropertyToID("_ShadeSteps"), Shader.PropertyToID("_SweepSpeed"), Shader.PropertyToID("_LightFollow"),
                Shader.PropertyToID("_LightHeight"), Shader.PropertyToID("_FacetRandomness"), Shader.PropertyToID("_FormBulge"), Shader.PropertyToID("_FormCenterY"),
                Shader.PropertyToID("_DeepShade"), Shader.PropertyToID("_Whiteness"), Shader.PropertyToID("_FlashThreshold"), Shader.PropertyToID("_FlashStrength"),
                Shader.PropertyToID("_FacetVariation"), Shader.PropertyToID("_LumaInfluence"), Shader.PropertyToID("_LumaBias"), Shader.PropertyToID("_SpecStrength"),
                Shader.PropertyToID("_SparkleRatio"), Shader.PropertyToID("_SparkleSpeed"), Shader.PropertyToID("_SparkleSize"), Shader.PropertyToID("_SparkleBrightness"),
            };
            private static readonly int GemColorID = Shader.PropertyToID("_GemColor");
            private static readonly int GemColorBID = Shader.PropertyToID("_GemColorB");
            private static readonly int GemAmountID = Shader.PropertyToID("_GemAmount");
            private static readonly int IridescenceID = Shader.PropertyToID("_Iridescence");
            private static readonly int GemAlphaID = Shader.PropertyToID("_GemAlpha");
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
            private Mesh boltMesh;
            private MeshRenderer bodyRenderer;
            private MeshRenderer dustRenderer;
            private MeshRenderer poolRenderer;
            private MeshRenderer shadowRenderer;
            private MeshRenderer waveRenderer;
            private MeshRenderer backBoltRenderer;
            private MeshRenderer frontBoltRenderer;
            private Material treeMaterial;
            private Material treeMaskMaterial;
            private MaterialPropertyBlock bodyBlock;
            private MaterialPropertyBlock dustBlock;
            private MaterialPropertyBlock shadowBlock;
            private MaterialPropertyBlock backBoltBlock;
            private MaterialPropertyBlock frontBoltBlock;
            private readonly NGPlusBlackHoleBolts bolts = new NGPlusBlackHoleBolts();
            private readonly List<Meal> meals = new List<Meal>(24);

            private bool bPlaying;
            private bool bBurst;
            private bool bPopped;
            private float nextRumble;
            private bool bCapturing;
            private float startTime;
            private int startFrame;
            private float lastEatTime;
            private float nextBolt;
            private float nextTreeBolt;
            // 점멸하는 구(앞의 것부터). 자리는 y가 아래로 커지는 좌표다.
            private readonly Vector4[] ghostShapes = new Vector4[GhostCapacity];
            private readonly Vector4[] ghostColors = new Vector4[GhostCapacity];
            private readonly Vector4[] ghostCuts = new Vector4[GhostCapacity];
            private readonly float[] ghostSpreads = new float[GhostCapacity];
            // 남보라, 노랑, 빨강, 청록, 흰색(선형)
            private readonly Vector4[] ghostPalette = new Vector4[5];
            private int ghostCount;
            private Vector4 frontCut;
            private float shapeSeed;
            private float duration;
            private int tier;
            private Action onBurst;
            private Vector2 groundPx;
            private float radiusPx;
            private float shadowPx; // 지금 그리는 땅 그림자의 가로 반지름(짝수 px)
            private Vector2 mouthPx;
            private float spring;
            private float springSpeed;
            private Vector2 recoil;
            private Vector2 recoilSpeed;
            private Vector2 squashAxis;
            private float squash;
            private float squashSpeed;
            private readonly float[] lumpAngles = new float[LumpCount];
            private readonly float[] lumpSizes = new float[LumpCount];
            private readonly float[] lumpSpeeds = new float[LumpCount];
            private readonly float[] lumpRests = new float[LumpCount]; // 밀려난 채 머무는 크기
            private readonly Vector4[] lumps = new Vector4[LumpCount];
            private int lurchCount;
            private float lurchAngle;
            private float nextLurch;
            private float pourUntil;
            // 지금 삼키는 나무의 빛나는 무늬(Swallow가 채우고 SwallowSprites가 쓰고 비운다)
            private Sprite topGlowSprite;
            private Sprite bottomGlowSprite;
            private Vector3 topGlowPosition;
            private Vector3 bottomGlowPosition;
            // 지금 삼키는 나무의 보석 재질 값(보석이 아니면 null)과 더 버티는 시간. 쓰임은 위와 같다.
            private Vector4[] topGem;
            private Vector4[] bottomGem;
            private float extraHold;
            private Meal lastMeal;
            private readonly NGPlusBlackHoleBars bars = new NGPlusBlackHoleBars();
            private readonly Vector4[] topGemBuffer = new Vector4[GemRows];
            private readonly Vector4[] bottomGemBuffer = new Vector4[GemRows];
            private MaterialPropertyBlock readBlock;
            private Mesh barMesh;

            public bool IsPlaying => bPlaying;
            public bool IsOpen => bPlaying && Time.time - startTime < duration;
            public float Growth => bPlaying ? GrowthAt(Time.time - startTime) : 0f;
            public Vector3 Mouth => new Vector3(mouthPx.x / PixelsPerUnit, mouthPx.y / PixelsPerUnit, 0f);

            public void Init()
            {
                bodyBlock = new MaterialPropertyBlock();
                dustBlock = new MaterialPropertyBlock();
                shadowBlock = new MaterialPropertyBlock();
                backBoltBlock = new MaterialPropertyBlock();
                frontBoltBlock = new MaterialPropertyBlock();
                readBlock = new MaterialPropertyBlock();
                MeshWriter writer = new MeshWriter();
                writer.Quad(0, Vector4.zero);
                bodyMesh = writer.Build("NGPlusBlackHoleBody");
                writer.Quad(KindWave, Vector4.zero);
                waveMesh = writer.Build("NGPlusBlackHoleWave");
                for (int i = 0; i < NGPlusBlackHoleBolts.SegmentCount; i++) writer.Quad(KindBolt, new Vector4(i, 0f, 0f, 0f));
                boltMesh = writer.Build("NGPlusBlackHoleBolts");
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
                writer.Quad(KindTree, Vector4.zero);
                for (int i = 0; i < NGPlusBlackHoleBars.Drops; i++) writer.Quad(KindLeaf, new Vector4((i + 0.5f) / NGPlusBlackHoleBars.Drops, Next(), Next(), Next()));
                barMesh = writer.Build("NGPlusBlackHoleBar");

                shadowRenderer = CreateRenderer("Shadow", poolMesh, ShadowSortingLayer, 0);
                poolRenderer = CreateRenderer("Pool", poolMesh, GroundSortingLayer, -2);
                waveRenderer = CreateRenderer("Wave", waveMesh, AirSortingLayer, BodySortingOrder - 1);
                bodyRenderer = CreateRenderer("Body", bodyMesh, AirSortingLayer, BodySortingOrder);
                dustRenderer = CreateRenderer("Dust", dustMesh, AirSortingLayer, DustSortingOrder);
                backBoltRenderer = CreateRenderer("BackBolts", boltMesh, AirSortingLayer, BackBoltSortingOrder);
                frontBoltRenderer = CreateRenderer("FrontBolts", boltMesh, AirSortingLayer, FrontBoltSortingOrder);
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
                DestroyMesh(boltMesh);
                DestroyMesh(barMesh);
                DestroyObject(treeMaskMaterial);
            }

            private static void DestroyMesh(Mesh _mesh) => DestroyObject(_mesh);

            private static void DestroyObject(UnityEngine.Object _object)
            {
                if (null == _object) return;
                if (Application.isPlaying) Destroy(_object);
                else DestroyImmediate(_object);
            }

            public void SetMaterials(Material _body, Material _tree, Material _dust, Material _pool, Material _shadow, Material _bar)
            {
                bars.SetMaterial(_bar);
                bodyRenderer.sharedMaterial = _body;
                waveRenderer.sharedMaterial = _body;
                backBoltRenderer.sharedMaterial = _body;
                frontBoltRenderer.sharedMaterial = _body;
                dustRenderer.sharedMaterial = _dust;
                poolRenderer.sharedMaterial = _pool;
                shadowRenderer.sharedMaterial = _shadow;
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
                shadowRenderer.enabled = false;
                waveRenderer.enabled = false;
                backBoltRenderer.enabled = false;
                frontBoltRenderer.enabled = false;
                bolts.Clear();
                for (int i = 0; i < meals.Count; i++) EndMeal(meals[i]);
                bars.Clear();
                lastMeal = null;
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

            public void Play(Vector3 _ground, float _duration, int _tier, Action _onBurst, float _now, int _frame)
            {
                StopAll();

                bPlaying = true;
                bBurst = false;
                bPopped = false;
                shadowPx = 0f;
                nextRumble = 0f;
                startTime = _now;
                startFrame = _frame;
                lastEatTime = float.NegativeInfinity;
                // 같은 모양으로 두 번 터지지 않게 한다(전역 난수를 쓰지 않으려고 시각과 자리에서 뽑는다)
                shapeSeed = Mathf.Floor(Mathf.Repeat(_now * 37.7f + _ground.x * 11.3f + _ground.y * 5.9f, 89f));
                pourUntil = 0f;
                duration = Mathf.Max(GrowTime, _duration);
                tier = Mathf.Clamp(_tier, 1, 3);
                onBurst = _onBurst;
                groundPx = new Vector2(Mathf.Round(_ground.x * PixelsPerUnit), Mathf.Round(_ground.y * PixelsPerUnit));
                mouthPx = groundPx + new Vector2(0f, Mathf.Round(HoverHeight * PixelsPerUnit));
                float radius = NGPlusTuning.BlackHoleRadius(tier);
                radiusPx = radius * PixelsPerUnit;
                spring = 0f;
                springSpeed = 0f;
                recoil = Vector2.zero;
                recoilSpeed = Vector2.zero;
                squashAxis = Vector2.right;
                squash = 0f;
                squashSpeed = 0f;
                System.Array.Clear(lumpSizes, 0, LumpCount);
                System.Array.Clear(lumpSpeeds, 0, LumpCount);
                System.Array.Clear(lumpRests, 0, LumpCount);
                lurchCount = 0;
                lurchAngle = shapeSeed;
                nextLurch = PopTime;
                nextBolt = PopTime + BoltDelay;
                nextTreeBolt = nextBolt;
                bolts.Begin((int)shapeSeed + 7, radiusPx, tier);
                for (int i = 0; i < ghostPalette.Length; i++) ghostPalette[i] = GhostColors[(tier - 1) * ghostPalette.Length + i].linear;

                ApplyColors(bodyBlock);
                ApplyColors(dustBlock);
                ApplyColors(backBoltBlock);
                ApplyColors(frontBoltBlock);
                Bounds bounds = new Bounds(new Vector3(_ground.x, _ground.y + HoverHeight * 0.5f, 0f), new Vector3(radius * 2f + 24f, radius + 24f, 10f));
                bodyRenderer.bounds = bounds;
                dustRenderer.bounds = bounds;
                poolRenderer.bounds = bounds;
                shadowRenderer.bounds = bounds;
                waveRenderer.bounds = bounds;
                backBoltRenderer.bounds = bounds;
                frontBoltRenderer.bounds = bounds;
                bodyRenderer.enabled = true;
                dustRenderer.enabled = true;
                SetCapturing(true);
                Draw(_now, 0f);
            }

            private void ApplyColors(MaterialPropertyBlock _block)
            {
                int first = (tier - 1) * 3;
                _block.SetColor(ColDeepID, TierColors[first]);
                _block.SetColor(ColBaseID, TierColors[first + 1]);
                _block.SetColor(ColHotID, TierColors[first + 2]);
                _block.SetColor(FringeAID, BoltColors[(tier - 1) * 2]);
                _block.SetColor(FringeBID, BoltColors[(tier - 1) * 2 + 1]);
                _block.SetColor(ColBoltID, Color.Lerp(BoltColors[(tier - 1) * 2 + 1], Color.white, 0.3f));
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

                float power = PowerByTier[tier];
                float popAge = age - PopTime;
                float wind = Mathf.Clamp01((age - duration + WindTime) / WindTime) * (1f - collapse);
                if (popAge >= 0f && false == bPopped)
                {
                    bPopped = true;
                    springSpeed = SpringKick * PopKickByTier[tier];
                    Shake(PopShake);
                }

                // 3단계는 열리기 직전 땅이 먼저 울린다
                if (3 == tier && popAge < 0f && _now >= nextRumble && Application.isPlaying)
                {
                    nextRumble = _now + RumblePeriod;
                    Shake(RumbleShake * (age / PopTime) / ShakeByTier[tier], RumblePeriod * 1.6f, false);
                }

                if (age >= nextLurch && age < duration)
                {
                    // 앞의 것과 다른 쪽으로. 셋에 하나는 연달아 오고, 닫힐 때가 다가오면 더 잦아진다.
                    int salt = unchecked(startFrame * 7919 + lurchCount * 31);
                    lurchAngle += 1.7f + 2.9f * Hash(salt, 101);
                    Lurch(lurchAngle, Hash(salt, 102) < 0.66f ? 1f : -0.75f, Hash(salt, 103) < LumpHeaveChance);
                    nextLurch = age + (Hash(salt, 104) < 0.35f ? 0.06f + 0.07f * Hash(salt, 105) : 0.16f + 0.3f * Hash(salt, 105)) * (1f - 0.5f * wind);
                }

                // 숨 쉬듯 부푼다. 주기가 다른 둘을 겹쳐 되풀이가 눈에 띄지 않는다.
                float alive = Mathf.SmoothStep(0f, 1f, popAge / 0.8f) * (1f - wind);
                float breath = BreathAmount * alive * (0.65f * Mathf.Sin(age * 2.3f) + 0.35f * Mathf.Sin(age * 3.9f + 1.3f));
                float shadowRadius = ShadowRadiusByTier[tier] * BodyScaleAt(age) * (1f + spring + breath + 0.14f * wind * wind);
                if (collapse > 0f)
                {
                    // 오그라들기 직전 살짝 부풀었다가 순식간에 한 점이 된다
                    float swell = Mathf.Sin(Mathf.Clamp01(collapse / 0.35f) * Mathf.PI) * 0.1f;
                    shadowRadius *= (1f + swell) * (1f - Mathf.Pow(Mathf.InverseLerp(0.3f, 1f, collapse), 1.6f));
                }
                Vector2 mouth = mouthPx + new Vector2(
                    Mathf.Round(alive * (Mathf.Sin(age * 1.1f + 0.6f) * 1.6f + Mathf.Sin(age * 2.3f) * 0.7f)),
                    Mathf.Round(Mathf.Sin(age * 1.7f) * 1.6f + Mathf.Sin(age * 2.9f + 1f) * 0.9f));
                if (wind > 0f)
                {
                    // 버티지 못하고 점점 크게 떤다
                    float shiver = 3f * wind * wind * ShiverByTier[tier];
                    if (_now >= nextRumble && Application.isPlaying)
                    {
                        nextRumble = _now + RumblePeriod;
                        Shake(RumbleShake * ShiverByTier[tier] * wind / ShakeByTier[tier], RumblePeriod * 1.6f, false);
                    }
                    mouth += new Vector2(Mathf.Round((Mathf.PerlinNoise(age * 31f, 0.3f) - 0.5f) * 2f * shiver), Mathf.Round((Mathf.PerlinNoise(0.7f, age * 27f) - 0.5f) * 2f * shiver));
                }
                mouth += new Vector2(Mathf.Round(recoil.x), Mathf.Round(recoil.y));

                bool bBody = shadowRadius > 0.6f;
                float blackRadius = shadowRadius * BodyWidthScale;
                for (int i = 0; i < meals.Count; i++)
                {
                    if (meals[i].bActive) DrawMeal(meals[i], _now, mouth, blackRadius);
                }
                bars.Draw(_now, mouth, blackRadius);

                if (age < duration - BoltHush && age >= nextBolt)
                {
                    bolts.Wander(mouth - groundPx, blackRadius, Mathf.Max(growth, 0.4f), Mathf.Lerp(2.4f, 3.8f, bolts.Next()), age);
                    RestBolts(age);
                }
                for (int i = 0; i < LumpCount; i++)
                {
                    lumps[i] = new Vector4(Mathf.Cos(lumpAngles[i]), Mathf.Sin(lumpAngles[i]), Mathf.Clamp(lumpSizes[i], -0.24f, 0.34f) * (1f - collapse), LumpWidths[i]);
                }
                Vector4 stretch = SquashAt(age, alive);

                // 열리기 전에는 검은 구 없이 뒤쪽 구만 깜빡인다
                float ghostReach = BuildGhosts(age, _now, blackRadius, wind, collapse, burstAge >= 0f || collapse >= 1f ? 0f : -1f);
                bool bBall = bBody || ghostCount > 0;
                bodyRenderer.enabled = bBall;
                bool bWave = SetWave(age, popAge, wind, collapse, burstAge, power);
                waveRenderer.enabled = bWave;
                SetCapturing(bBall || bWave);
                Vector4 center = new Vector4(mouth.x, mouth.y, bBody ? shadowRadius : 0f, bBody ? blackRadius : 0f);
                bodyBlock.SetVector(CenterID, center);
                if (bWave) waveRenderer.SetPropertyBlock(bodyBlock);
                if (bBall)
                {
                    Vector3 flash = bolts.FlashAt(age);
                    bodyBlock.SetVector(StateID, new Vector4(0f, 0f, LensStrength, Mathf.Ceil(Mathf.Max(shadowRadius * QuadRadiusScale, ghostReach * 1.3f + 4f))));
                    bodyBlock.SetVector(SquashID, stretch);
                    bodyBlock.SetVectorArray(LumpID, lumps);
                    // 하이라이트는 구가 떠다니는 대로 겉면을 따라 천천히 미끄러진다
                    bodyBlock.SetVector(FlashID, new Vector4(flash.x, flash.y, flash.z, 0.3f * Mathf.Sin(age * 1.1f + 0.6f) + 0.14f * Mathf.Sin(age * 2.7f)));
                    bodyBlock.SetVector(FrontCutID, frontCut);
                    bodyBlock.SetFloat(GhostCountID, ghostCount);
                    bodyBlock.SetVectorArray(GhostID, ghostShapes);
                    bodyBlock.SetVectorArray(GhostColorID, ghostColors);
                    bodyBlock.SetVectorArray(GhostCutID, ghostCuts);
                    bodyRenderer.SetPropertyBlock(bodyBlock);
                }

                bool bPouring = _now < pourUntil;
                float range = radiusPx * growth * (1f - collapse);
                dustBlock.SetVector(HoleID, new Vector4(mouth.x, mouth.y, bBody ? blackRadius : 0f, 0f));
                dustBlock.SetVector(GroundID, new Vector4(groundPx.x, groundPx.y, Mathf.Max(range, 1f), collapse >= 1f ? 0f : DustByTier[tier]));
                dustBlock.SetVector(ClockID, new Vector4(age, collapse, GrainByTier[tier], 2 == tier ? 1f : 0f));
                dustBlock.SetVector(BurstID, new Vector4(burstAge, power, -popAge, shapeSeed));
                dustBlock.SetVector(BlastID, BlastAt(popAge, burstAge, power * FlashByTier[tier], shapeSeed));
                Vector4 flare = FlareAt(age, popAge, collapse, burstAge, power * FlashByTier[tier], bPouring);
                // 빛줄기는 한쪽으로 기운 면을 따라 옆으로 찢어진다. 끝날 때의 번쩍임은 거의 둥글다.
                flare.w = burstAge >= 0f ? 1.3f : 4f;
                dustBlock.SetVector(FlareID, flare);
                dustRenderer.SetPropertyBlock(dustBlock);

                bool bBolts = bolts.Apply(backBoltBlock, frontBoltBlock, groundPx, age, burstAge >= 0f ? 1f : Mathf.Max(0.02f, 1f - collapse * collapse));
                if (bBolts)
                {
                    backBoltBlock.SetVector(CenterID, center);
                    frontBoltBlock.SetVector(CenterID, center);
                    backBoltBlock.SetVector(SquashID, stretch);
                    backBoltBlock.SetVectorArray(LumpID, lumps);
                    backBoltRenderer.SetPropertyBlock(backBoltBlock);
                    frontBoltRenderer.SetPropertyBlock(frontBoltBlock);
                }
                backBoltRenderer.enabled = bBolts;
                frontBoltRenderer.enabled = bBolts;

                // 땅 그림자: 구 바로 아래의 타원. 떨림을 따라 옆으로만 움직인다.
                // 가로 반지름을 짝수로 맞춰야 위아래 끝줄이 한두 픽셀로 뾰족해지지 않고, 숨 쉬듯 부푸는 동안 테두리가 자글거리지 않는다.
                // 경계값에서 몇 프레임만 커졌다 돌아오지 않게 1.3px 넘게 벌어졌을 때만 바꾼다.
                if (Mathf.Abs(blackRadius - shadowPx) > 1.3f) shadowPx = 2f * Mathf.Round(blackRadius * 0.5f);
                bool bShadow = bBody && shadowPx > 0f && null != shadowRenderer.sharedMaterial;
                shadowRenderer.enabled = bShadow;
                if (bShadow)
                {
                    shadowBlock.SetVector(ShadowID, new Vector4(Mathf.Floor(mouth.x) + 0.5f, groundPx.y, shadowPx, 0f));
                    shadowRenderer.SetPropertyBlock(shadowBlock);
                }

                // 번개가 비춘 땅. 쿼드는 늘 범위 전체를 덮는다.
                poolRenderer.enabled = bBolts;
                if (bBolts)
                {
                    dustBlock.SetVector(GroundID, new Vector4(groundPx.x, groundPx.y, radiusPx + 70f, 0f));
                    bolts.ApplyLights(dustBlock, groundPx, age);
                    poolRenderer.SetPropertyBlock(dustBlock);
                }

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
                    return new Vector4(size * 2.2f, size * 0.7f, FlashTilt, 0f);
                }
                if (_popAge < PopFlareTime) return Slash(_popAge / PopFlareTime, 120f * _power, 11f * _power);
                if (_collapse < 1f) return Vector4.zero;
                if (_burstAge < 0f)
                {
                    // 정적: 빛 한 점이 거의 꺼졌다가, 터지기 바로 전에 날카롭게 되살아난다
                    float still = 1f + _burstAge / HushTime;
                    float size = Mathf.Lerp(8f, 1.2f, Mathf.Clamp01(still * 1.8f)) + 9f * Mathf.Pow(Mathf.InverseLerp(0.7f, 1f, still), 2f);
                    return new Vector4(size * 2.6f, size * 0.6f, FlashTilt, 0f);
                }
                if (_burstAge < FlareTime || false == _bPouring) return Vector4.zero;

                float beat = (_burstAge - FlareTime) / TwinklePeriod;
                float pick = Mathf.PerlinNoise(Mathf.Floor(beat) * 0.77f, 0.5f);
                float left = 1f - Mathf.Repeat(beat, 1f);
                return pick < 0.4f ? Vector4.zero : new Vector4(15f * pick * left, 9f * pick * left, FlashTilt, 0f);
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
                return new Vector4(_length * open * (0.35f + 0.65f * left), _width * open * left * left, FlashTilt, 0f);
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
                }
                else if (_popAge < 0f)
                {
                    float gather = Mathf.Pow(_age / PopTime, 1.7f);
                    pull = 17f * gather;
                }
                else if (_popAge < PopRingTime)
                {
                    float t = _popAge / PopRingTime;
                    ring = 190f * _power * (1f - Mathf.Pow(1f - t, 2.6f));
                    ringPush = 9f * _power * (1f - t) * (1f - t);
                    light = 1.5f * Mathf.Pow(1f - Mathf.Clamp01(_popAge / 0.3f), 2f);
                }

                light *= FlashByTier[tier];
                pull *= WarpStrength;
                ringPush *= WarpStrength;

                bool bEnding = _wind > 0f || _collapse > 0f;
                float pullRadius = (bEnding ? 280f : 190f) * _power;
                float lightRadius = (_burstAge >= 0f ? 460f : 190f) * _power;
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
                    recoilSpeed += (-SpringStiffness * recoil - SpringDamping * recoilSpeed) * step;
                    recoil += recoilSpeed * step;
                    squashSpeed += (-SpringStiffness * squash - SpringDamping * squashSpeed) * step;
                    squash += squashSpeed * step;
                    for (int i = 0; i < LumpCount; i++)
                    {
                        lumpSpeeds[i] += (LumpStiffness * (lumpRests[i] - lumpSizes[i]) - LumpDamping * lumpSpeeds[i]) * step;
                        lumpSizes[i] += lumpSpeeds[i] * step;
                    }
                }
                spring = Mathf.Clamp(spring, -0.12f, 0.18f);
                recoil = Vector2.ClampMagnitude(recoil, 9f);
                squash = Mathf.Clamp(squash, -0.23f, 0.23f);
            }

            // 겉면 한 곳이 _angle 쪽으로 밀려 나간다(_push가 음수면 패인다). _bHeave면 구 전체가 그 축으로 뒤틀리며 크기도 덜컥 변한다.
            private void Lurch(float _angle, float _push, bool _bHeave)
            {
                int salt = unchecked(startFrame * 7919 + lurchCount * 31);
                int at = lurchCount++ % LumpCount;
                lumpAngles[at] = _angle;
                lumpSizes[at] *= 0.3f;
                lumpRests[at] = _push * (0.07f + 0.08f * Hash(salt, 111));
                lumpSpeeds[at] = _push * (_bHeave ? 3.6f + 2.4f * Hash(salt, 112) : 1.4f);
                if (false == _bHeave) return;

                squashAxis = new Vector2(Mathf.Cos(_angle), Mathf.Sin(_angle));
                squashSpeed += _push * 2.6f;
                springSpeed += (Hash(salt, 113) - 0.6f) * 1.6f;
            }

            // 늘어나는 축과 정도. 가만히 있을 때는 물방울처럼 천천히 축을 바꾸며 늘어나고, 나무를 삼킨 충격이 여기에 더해진다.
            private Vector4 SquashAt(float _age, float _alive)
            {
                float turn = _age * 0.9f + 0.8f * Mathf.Sin(_age * 0.7f);
                float amount = IdleSquash * _alive * (0.7f + 0.3f * Mathf.Sin(_age * 2.6f));
                // 축은 반 바퀴마다 같으므로 두 배 각으로 더한다
                float hit = 2f * Mathf.Atan2(squashAxis.y, squashAxis.x);
                Vector2 sum = new Vector2(Mathf.Cos(turn), Mathf.Sin(turn)) * amount + new Vector2(Mathf.Cos(hit), Mathf.Sin(hit)) * squash;
                float half = 0.5f * Mathf.Atan2(sum.y, sum.x);
                return new Vector4(Mathf.Cos(half), Mathf.Sin(half), Mathf.Min(sum.magnitude, 0.23f), 0f);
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
                float glitch = ShadowRadiusByTier[tier] / ShadowRadiusByTier[3];
                bool bHold = false;
                bool bShiver = false;
                float power = 1f;
                int slow = Mathf.FloorToInt(_age * 7.5f * GlitchBlink);
                if (false == bBurstBeat)
                {
                    float roll = Hash(slow + salt, 70, GlitchSeed);
                    bHold = roll < GlitchHold;
                    bShiver = false == bHold && roll < GlitchHold + 0.18f;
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
                        float distance = (bBurstBeat ? (2.5f + 4.5f * roll) * power : 2f + 1.8f * roll) * GlitchSpread * glitch;
                        int color = SectorColors[i];
                        if (Hash(beat, key + 4, GlitchSeed) < 0.25f) color = SwapColors[(int)(Hash(beat, key + 9, GlitchSeed) * SwapColors.Length)];

                        // 가로로 잘린 구와 세로로 잘린 구를 번갈아 둔다
                        Vector4 piece = new Vector4(0f, 0f, 0f, 1f);
                        float cutChance = (bBurstBeat ? 0.95f : 0.8f) * Mathf.Min(1f, GlitchCut * 2f);
                        if (Hash(beat, key + 5, GlitchSeed) < cutChance)
                        {
                            float width = bBurstBeat ? 4f + 6f * Hash(beat, key + 6, GlitchSeed) * power : 2.5f + 2.5f * Hash(beat, key + 6, GlitchSeed);
                            int thickness = Mathf.RoundToInt((3 + (int)(Hash(beat, key + 10, GlitchSeed) * (bBurstBeat ? 8f : 11f))) * glitch);
                            int direction = 0 != ((i + axis) & 1) ? -1 : 1;
                            piece = new Vector4(width * GlitchCut * Mathf.Min(1.6f, GlitchSpread) * glitch, bBurstBeat ? 0.24f : 0.14f, thickness,
                                direction * (1 + (int)(Hash(beat, key + 11, GlitchSeed) * 4000f)));
                        }

                        float size = ghostRadius + (Hash(beat, key + 7, GlitchSeed) < 0.2f ? 1f : 0f);
                        Vector2 offset = new Vector2(Mathf.Floor(Mathf.Cos(angle) * distance + 0.5f), Mathf.Floor(Mathf.Sin(angle) * distance + 0.5f));
                        reach = Mathf.Max(reach, AddGhost(offset, size, color, distance, piece));
                    }
                }

                // 구에서 떨어져 나간 얇은 토막. 왼쪽·오른쪽·위·아래 가운데 한 곳
                if (bBurstBeat && ghostRadius >= 1.5f)
                {
                    int side = (int)(Hash(beat, 1, 44) * 4f);
                    float far = (5f + 5f * Hash(beat, 2, 44)) * GlitchSpread * power * glitch;
                    Vector2 offset = SideDirections[side] * far;
                    Vector4 piece = new Vector4(4f * GlitchCut * glitch, 0.8f, Mathf.Max(1, Mathf.RoundToInt((2 + (int)(Hash(beat, 4, 44) * 3f)) * glitch)),
                        (side < 2 ? 1 : -1) * (1 + (int)(Hash(beat, 5, 44) * 4000f)));
                    reach = Mathf.Max(reach, AddGhost(offset, ghostRadius, Hash(beat, 3, 44) < 0.6f ? 4 : 2, 99f, piece));
                }

                // 가장 심한 순간에는 앞의 검은 구도 잠깐 잘린다
                if (bBurstBeat && _radius > 5f && Hash(beat, 80) < 0.5f * power)
                {
                    frontCut = new Vector4((3f + 5f * Hash(beat, 81)) * GlitchCut * glitch, 0.1f, Mathf.RoundToInt((5 + (int)(Hash(beat, 82) * 9f)) * glitch),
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

            public float Swallow(TreeVisualComponent _visual, Vector3 _treePosition, int _lift, bool _bFront, TreeGrade _gemGrade, float _now)
            {
                if (null == _visual || false == IsOpen) return 0f;

                bodyBuffer.Clear();
                shadowBuffer.Clear();
                _visual.CollectLaunchRenderers(bodyBuffer, shadowBuffer);
                float room = startTime + duration - _now - HoldTime - HoldTimeSpread - MinFallTime;
                extraHold = 0f;
                // 변할 나무는 삼키기로 정해진 뒤에만 바꾼다(못 삼키면 나무가 그대로 남는다). 바꾼 재질은 나무가 풀로 돌아갈 때 본편이 되돌린다.
                if (TreeGrade.None != _gemGrade && 0f <= room && 0 < bodyBuffer.Count)
                {
                    _visual.ApplyGemVisual(true, _gemGrade);
                    bodyBuffer.Clear();
                    shadowBuffer.Clear();
                    _visual.CollectLaunchRenderers(bodyBuffer, shadowBuffer);
                    extraHold = Mathf.Min(GemHoldTime, room);
                }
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

                bool bGem = _visual.IsGemActive;
                topGem = true == bGem && true == ReadGem(top, _lift, topGemBuffer) ? topGemBuffer : null;
                bottomGem = true == bGem && true == ReadGem(bottom, _lift, bottomGemBuffer) ? bottomGemBuffer : null;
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

            // 보석 재질에서 셰이더가 쓸 값을 모은다. 보석 재질이 아니면 false
            private bool ReadGem(SpriteRenderer _renderer, int _lift, Vector4[] _rows)
            {
                Material gem = null != _renderer ? _renderer.sharedMaterial : null;
                if (null == gem || false == gem.HasProperty(GemColorID) || false == gem.HasProperty(GemAmountID)) return false;

                // 보석 색은 HDR이라 저장된 값 그대로 쓴다
                Color colorA = gem.GetColor(GemColorID);
                Color colorB = gem.GetColor(GemColorBID);
                _rows[0] = new Vector4(colorA.r, colorA.g, colorA.b, gem.GetFloat(GemAmountID));
                _rows[1] = new Vector4(colorB.r, colorB.g, colorB.b, gem.GetFloat(IridescenceID));
                for (int i = 0; i < GemFloatIDs.Length; i++)
                {
                    Vector4 row = 0 == i % 4 ? Vector4.zero : _rows[2 + i / 4];
                    row[i % 4] = gem.GetFloat(GemFloatIDs[i]);
                    _rows[2 + i / 4] = row;
                }
                _renderer.GetPropertyBlock(readBlock);
                float hdr = true == readBlock.HasFloat(HdrID) ? readBlock.GetFloat(HdrID) : gem.GetFloat(HdrID);
                Vector3 pivot = _renderer.transform.position;
                _rows[GemRows - 1] = new Vector4(pivot.x, pivot.y + _lift / PixelsPerUnit, hdr, gem.GetFloat(GemAlphaID));
                return true;
            }

            public float HoldTimeOfLast => null != lastMeal ? lastMeal.holdTime : 0f;

            public bool CanSwallowBar => bars.IsReady;

            public void SwallowBar(NGPlusBarPicture _picture, float _now)
            {
                if (null == lastMeal || false == lastMeal.bActive || false == bars.IsReady) return;

                if (false == bars.HasIdle()) bars.Add(CreateRenderer("Bar", barMesh, AirSortingLayer, BarSortingOrder));
                float blackRadius = ShadowRadiusByTier[tier] * BodyWidthScale * BodyScaleAt(_now - startTime);
                bars.Play(_picture, mouthPx, blackRadius, TierColors[(tier - 1) * 3 + 2],
                    lastMeal.treePx, new Vector2(lastMeal.side * LeanPixels, TreeHeight), lastMeal.holdTime, lastMeal.fallTime, lastMeal.seed, _now);
            }

            public float SwallowSprites(Sprite _top, Color _topColor, Vector3 _topPosition, Sprite _bottom, Color _bottomColor, Vector3 _bottomPosition,
                Vector3 _treePosition, int _sortingOrder, float _now, bool _bFront = false)
            {
                // 닫히기 전에 다 빨려 들지 못할 나무는 서두르게 하고, 그럴 틈도 없으면 받지 않는다
                float left = startTime + duration - _now - HoldTime - HoldTimeSpread - extraHold;
                if (left < MinFallTime - 0.0001f) return 0f;

                Meal meal = TakeMeal();
                meal.bActive = true;
                meal.bLifted = false;
                meal.bFront = _bFront;
                meal.start = _now;
                meal.treePx = new Vector2(Mathf.Round(_treePosition.x * PixelsPerUnit), Mathf.Round(_treePosition.y * PixelsPerUnit));
                meal.fallTime = Mathf.Min(left, FallTime + FallTimePerUnit * Vector2.Distance(meal.treePx, mouthPx) / PixelsPerUnit);
                meal.side = Mathf.Clamp((mouthPx.x - meal.treePx.x) / 48f, -1f, 1f);
                meal.seed = Mathf.Repeat(Mathf.Abs(Mathf.Sin(meal.treePx.x * 12.9898f + meal.treePx.y * 78.233f) * 43758.547f), 1f);

                meal.holdTime = HoldTime + HoldTimeSpread * meal.seed + extraHold;
                extraHold = 0f;
                lastMeal = meal;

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
                // 수관이 없는 보석 나무도 보석으로 그리도록 한쪽 값으로 채운다
                Vector4[] gem = topGem ?? bottomGem;
                if (null != gem)
                {
                    block.SetVectorArray(TopGemID, gem);
                    block.SetVectorArray(BotGemID, bottomGem ?? gem);
                }
                topGem = null;
                bottomGem = null;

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
                float blackRadius = ShadowRadiusByTier[tier] * BodyWidthScale * BodyScaleAt(_now - startTime);
                DrawMeal(meal, _now, mouthPx, blackRadius);
                if (_now - startTime < duration - BoltHush && _now - startTime >= nextTreeBolt)
                {
                    bolts.Strike(mouthPx - groundPx, blackRadius, meal.treePx - groundPx, 3f, _now - startTime);
                    RestBolts(_now - startTime);
                }
                meal.renderer.enabled = true;
                return meal.holdTime + meal.fallTime;
            }

            // 번개가 한 번 치면 땅에 치는 것도 나무에 치는 것도 한동안 쉰다. 번개가 나가는 쪽의 겉면이 함께 튀어나온다.
            private void RestBolts(float _age)
            {
                Lurch(Mathf.Atan2(bolts.Way.y, bolts.Way.x), 1f, true);
                nextBolt = _age + Mathf.Lerp(BoltGapMin, BoltGapMax, bolts.Next());
                nextTreeBolt = _age + BoltGapTree;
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

            private void DrawMeal(Meal _meal, float _now, Vector2 _mouth, float _blackRadius)
            {
                float age = _now - _meal.start;
                float fall = Mathf.Clamp01((age - _meal.holdTime) / _meal.fallTime);
                if (fall >= 1f)
                {
                    Vector2 incoming = _meal.treePx - mouthPx;
                    squashAxis = incoming.sqrMagnitude > 0.01f ? incoming.normalized : Vector2.up;
                    recoilSpeed = Vector2.ClampMagnitude(recoilSpeed + squashAxis * RecoilKick, RecoilKick * 2f);
                    squashSpeed = Mathf.Max(squashSpeed + SquashKick, SquashKick * 1.6f);
                    lastEatTime = _now;
                    EndMeal(_meal);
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
                float reach = Vector2.Distance(_meal.treePx, _mouth) + TreeReach;
                float s = Mathf.Pow(reach, FallPower) * Mathf.Pow(fall, FallEase);

                MaterialPropertyBlock block = _meal.block;
                block.SetVector(HoleID, new Vector4(_mouth.x, _mouth.y, _blackRadius, 0f));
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
