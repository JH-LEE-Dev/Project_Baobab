using PresentationLayer.UISystem.CustomNumber;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UI;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// ③ 게이지 도착 반응 + 비행 도착 앵커 + +N 떠오름. AbilityHUD 프리팹의 자식이다(AbilityHUD.cs는 수정하지 않는다).
    /// - 도착 앵커: 경험치 비행(AbilityExperienceProjectile)은 RectTransform을 목표로 받아 매 프레임 그 중심으로 날아간다. 채움 끝에 놓은 1x1 앵커를 목표로 넘긴다.
    ///   앵커는 메인·지역 각 12개 풀이고 가장 오래된 것을 돌려 쓴다(비행 + 꼬리 약 0.44초 동안 같은 앵커가 움직이지 않게).
    /// - v1.3: 비행 중 앵커는 매 프레임 max(목표 채움 끝, 화면의 채움 끝)으로 다시 놓는다. 도착 순간 화면의 채움 끝이 목표 끝보다 1px 넘게 앞이면(레벨업 연출 중 꽉 참 / 비워지는 중, 지역 리셋 중) "연출 중 모드": 새 구간·앞머리 이동 없이 화면의 채움 끝에서 앞머리 1틱 + 빛 + 조각만 재생한다.
    /// - 메인 바 도착(시안 drawArrivalMain): 채움 밝아짐 2번(FillLift), 앞머리 흰 1px 열, 새 구간 강조, 앞머리 빛, 숫자 번쩍, 바 눌림 1px, 조각 7개
    /// - 지역 바 도착(시안 drawArrivalRegion): 채움 끝 3열 번쩍, 빛, 숫자 번쩍, 조각 4개
    /// - +N: 숫자 오른쪽 위에서 떠오르고, 마지막 도착 후 0.55초 안의 도착은 같은 라벨에 누적한다
    /// 좌표는 모두 바 중심 기준 px(y 위쪽 +)다. 시안 좌표(128 폭 바 안의 열 번호 sx, 바 위에서 아래로 센 행)는 x = sx - 64, 칸 아래 모서리 y = 14 - 행으로 옮긴다.
    /// 빛 층은 매 프레임, 픽셀 층은 30fps 틱이 바뀔 때만 다시 그린다. 재생 중 힙 할당이 없다.
    /// 도착 그래픽은 자식 Canvas가 아니라 HUD 캔버스의 일반 그래픽이다. 메인은 Fill과 숫자(FontMaker_For_Bar) 사이, 지역은 지역 Fill과 NumberRoot 사이 형제 순서에 놓여 숫자가 항상 이펙트 위에 그려진다.
    /// </summary>
    public class UI_PrestigeArrivalFx : MonoBehaviour
    {
        private const int MainCapacity = 8;
        private const int RegionCapacity = 4;
        private const int AnchorCount = 12;
        private const int BarWidth = 128;
        private const int BarHalfWidth = 64;
        private const int MainFillStart = 6;            // 128 폭 바 안의 메인 Fill 스프라이트 시작 열(시안 MAIN.fx0)
        private const int MainFillWidth = 117;
        private const float FillDuration = 0.15f;
        private const float MainLifetime = 0.6f;
        private const float RegionLifetime = 0.5f;
        private const float LabelMergeWindow = 0.55f;
        private const float LabelLifetime = 0.75f;
        private const int LabelGlyphBox = 12;
        private const double AnchorTrackSeconds = 0.8;  // 비행 0.3초 + 꼬리 0.44초가 끝날 때까지 앵커를 따라가게 한다
        private const float PresentFlashTime = 0.02f;   // 연출 중 모드 앞머리 번쩍: 1틱

        private static readonly ProfilerMarker updateMarker = new ProfilerMarker("PrestigeArrivalFx.Update");
        private static readonly Color32 LabelColor = new Color32(236, 255, 226, 255);
        private static readonly Color32 NumberFlashColor = new Color32(226, 255, 214, 255);

        private struct MainSlot
        {
            public bool bActive;
            public double t0;
            public int before;
            public int after;
            public int limit;
            public uint seed;
            public bool bPresent;       // 도착 순간 화면의 채움 끝이 목표 끝보다 1px 넘게 앞(레벨업 연출 중 꽉 참 / 비우는 중)
            public float presentCut;    // 그때 화면의 채움 끝 열(조각 출발점)
        }

        private struct RegionSlot
        {
            public bool bActive;
            public double t0;
            public int region;
            public int edgeColumn;
            public uint seed;
            public bool bPresent;       // 지역 리셋 연출 중 등, 화면의 채움 끝이 목표 끝보다 1열 넘게 앞
            public int presentEdge;     // 그때 화면의 채움 끝 열(조각 출발점)
        }

        // 한 슬롯의 이번 시각 계산(시안 drawArrivalMain 앞부분)
        private struct MainCalc
        {
            public float t;
            public float tq;
            public float beforeCut;
            public float animCut;
            public int edgeX;
            public int headX;
        }

        //외부 의존성
        [Header("메인 바")]
        [SerializeField] private RectTransform mainFxRoot;
        [SerializeField] private RectTransform mainFillRect;
        [SerializeField] private Image mainFillImage;
        [SerializeField] private RectTransform mainBarRect;
        [SerializeField] private FontMaker fontMakerForBar;
        [SerializeField] private Image fillLift;
        [SerializeField] private UI_LootGlowParticles mainOver;
        [SerializeField] private UI_TraitSoftQuads mainSoft;
        [SerializeField] private UI_LootGlowParticles mainPixels;
        [SerializeField] private RectTransform[] mainAnchors;
        [SerializeField, HideInInspector] private int[] mainColumnMinY;
        [SerializeField, HideInInspector] private int[] mainColumnMaxY;

        [Header("+N 라벨")]
        [SerializeField] private RectTransform labelRoot;
        [SerializeField] private RawImage[] labelGlyphs;
        [SerializeField] private Texture[] labelTextures;
        [SerializeField] private int[] labelLeftPad;
        [SerializeField] private int[] labelInk;

        [Header("지역 바")]
        [SerializeField] private AbilityRegionBar regionBar;
        [SerializeField] private RectTransform regionFxRoot;
        [SerializeField] private UI_LootGlowParticles regionOver;
        [SerializeField] private UI_TraitSoftQuads regionSoft;
        [SerializeField] private UI_LootGlowParticles regionPixels;
        [SerializeField] private RectTransform[] regionAnchors;
        [SerializeField, HideInInspector] private int[] regionColumnMinY;
        [SerializeField, HideInInspector] private int[] regionColumnMaxY;

        //상태 변수
        private readonly MainSlot[] mainSlots = new MainSlot[MainCapacity];
        private readonly RegionSlot[] regionSlots = new RegionSlot[RegionCapacity];
        private readonly float[] mainAnchorFrac = new float[AnchorCount];
        private readonly double[] mainAnchorUntil = new double[AnchorCount];
        private readonly float[] regionAnchorEndX = new float[AnchorCount];
        private readonly double[] regionAnchorUntil = new double[AnchorCount];
        private bool bAnchorTracking;
        private int mainAnchorCursor;
        private int regionAnchorCursor;
        private long lastMainTick = long.MinValue;
        private long lastRegionTick = long.MinValue;
        private long lastLabelTick = long.MinValue;
        private bool bMainDirty;
        private bool bRegionDirty;
        private bool bMainActive;
        private bool bRegionActive;
        private bool bNumberFlashed;
        private bool bRegionNumberFlashed;
        private bool bSquashed;
        private bool bBaseCached;
        private Vector2 mainBarBasePosition;
        private Vector2 mainFillBasePosition;
        private Vector2 labelBasePosition;
        private Color32 lastLiftColor;
        private float lastFillAmount = -1.0f;
        private bool bLabelActive;
        private int labelCount;
        private double labelLast;

        public bool IsMainActive => bMainActive;

        // 퍼블릭 초기화 및 제어 메서드

        /// <summary>
        /// 메인 바 비행 도착점. _afterExperience = 도착 뒤 경험치(레벨업으로 넘기면 한계값을 넘긴다), _limit = 경험치 한계.
        /// 채움 끝 x - 1, 채움 높이 가운데에 앵커를 놓고 돌려준다(시안 targets).
        /// </summary>
        public RectTransform GetMainArrivalAnchor(int _afterExperience, int _limit)
        {
            CacheBase();
            int index = mainAnchorCursor;
            RectTransform anchor = mainAnchors[index];
            mainAnchorCursor = (index + 1) % mainAnchors.Length;

            float limit = Mathf.Max(1, _limit);
            float frac = Mathf.Clamp01(Mathf.Max(_afterExperience, 0.5f) / limit);
            mainAnchorFrac[index] = frac;
            mainAnchorUntil[index] = Time.unscaledTimeAsDouble + AnchorTrackSeconds;
            bAnchorTracking = true;
            PlaceMainAnchor(anchor, frac);
            return anchor;
        }

        /// <summary>지역 바 비행 도착점. 채움 끝 x - 1, 바 가운데(시안 targets). 화면의 채움 끝이 더 앞이면 거기로 간다(PlaceRegionAnchor).</summary>
        public RectTransform GetRegionArrivalAnchor(int _afterExperience, int _limit)
        {
            int index = regionAnchorCursor;
            RectTransform anchor = regionAnchors[index];
            regionAnchorCursor = (index + 1) % regionAnchors.Length;

            regionAnchorEndX[index] = regionBar.GetFillEndLocalX(Mathf.Max(_afterExperience, 1), _limit);
            regionAnchorUntil[index] = Time.unscaledTimeAsDouble + AnchorTrackSeconds;
            bAnchorTracking = true;
            PlaceRegionAnchor(anchor, regionAnchorEndX[index]);
            return anchor;
        }

        /// <summary>메인 바 도착 반응. 레벨업으로 넘기는 도착은 _afterExperience = _limit(꽉 찬 위치)로 넘긴다. _gain = +N에 더할 값.</summary>
        public void PlayMainArrival(int _beforeExperience, int _afterExperience, int _limit, int _gain)
        {
            if (1 > _limit || 1 > _gain) return;

            CacheBase();
            double now = Time.unscaledTimeAsDouble;

            int index = 0;
            double oldest = double.MaxValue;
            for (int i = 0; i < mainSlots.Length; i++)
            {
                if (false == mainSlots[i].bActive)
                {
                    index = i;
                    oldest = double.MinValue;
                    break;
                }

                if (mainSlots[i].t0 < oldest)
                {
                    oldest = mainSlots[i].t0;
                    index = i;
                }
            }

            ref MainSlot slot = ref mainSlots[index];
            slot.bActive = true;
            slot.t0 = now;
            slot.before = Mathf.Clamp(_beforeExperience, 0, _limit);
            slot.after = Mathf.Clamp(_afterExperience, 0, _limit);
            slot.limit = _limit;
            slot.seed = unchecked((uint)((long)System.Math.Floor(now * 1000.0)) ^ 0xBEEFu);

            // 레벨업 연출 중(화면 게이지가 꽉 차 있거나 비워지는 중)에는 새 경험치 값(작은 값)이 화면의 채움 끝보다 한참 앞쪽이라, 그 앞쪽에서 차오르는 것처럼 보인다. 연출 중 모드로 화면의 채움 끝에서만 재생한다.
            float targetCut = MainFillStart + MainFillWidth * ((float)slot.after / _limit);
            float shownCut = MainFillStart + MainFillWidth * mainFillImage.fillAmount;
            slot.bPresent = 1.0f < shownCut - targetCut;
            slot.presentCut = shownCut;

            if (true == bLabelActive && LabelMergeWindow > now - labelLast)
            {
                labelCount += _gain;
            }
            else
            {
                labelCount = _gain;
            }

            labelLast = now;
            bLabelActive = true;
            lastLabelTick = long.MinValue;

            bMainActive = true;
            bMainDirty = true;
            if (false == mainFxRoot.gameObject.activeSelf) mainFxRoot.gameObject.SetActive(true);
        }

        /// <summary>지역 바 도착 반응. _region = 대지역 번호(색 결정), _afterExperience = 도착 뒤 지역 경험치.</summary>
        public void PlayRegionArrival(int _region, int _afterExperience, int _limit)
        {
            if (1 > _limit || null == regionBar || false == regionBar.isActiveAndEnabled) return;

            double now = Time.unscaledTimeAsDouble;
            float width = regionBar.FillImage.rectTransform.rect.width;
            int edgeColumn = TraitFxShared.Round(regionBar.GetFillEndLocalX(Mathf.Max(_afterExperience, 1), _limit) + width * 0.5f);

            int index = 0;
            double oldest = double.MaxValue;
            for (int i = 0; i < regionSlots.Length; i++)
            {
                if (false == regionSlots[i].bActive)
                {
                    index = i;
                    break;
                }

                if (regionSlots[i].t0 < oldest)
                {
                    oldest = regionSlots[i].t0;
                    index = i;
                }
            }

            ref RegionSlot slot = ref regionSlots[index];
            slot.bActive = true;
            slot.t0 = now;
            slot.region = _region;
            slot.edgeColumn = edgeColumn;
            slot.seed = unchecked((uint)((long)System.Math.Floor(now * 1000.0)) ^ 0xCAFEu);

            // 지역 리셋 연출 중(바가 꽉 차 있거나 비워지는 중)에도 같은 규칙: 화면의 채움 끝이 목표 끝보다 1열 넘게 앞이면 연출 중 모드.
            int shownColumn = TraitFxShared.Round(regionBar.FillImage.fillAmount * width);
            slot.bPresent = 1 < shownColumn - edgeColumn;
            slot.presentEdge = shownColumn;

            bRegionActive = true;
            bRegionDirty = true;
            if (false == regionFxRoot.gameObject.activeSelf) regionFxRoot.gameObject.SetActive(true);
        }

        /// <summary>시각 _now의 모습을 그린다. Update가 매 프레임 부르고, 검수 하네스도 직접 부른다.</summary>
        public void Evaluate(double _now)
        {
            if (true == bMainActive) EvaluateMain(_now);
            if (true == bRegionActive) EvaluateRegion(_now);
        }

        /// <summary>진행 중인 모든 반응을 즉시 끝낸다(검수 하네스·비활성화 정리용).</summary>
        public void StopAll()
        {
            for (int i = 0; i < mainSlots.Length; i++) mainSlots[i].bActive = false;
            for (int i = 0; i < regionSlots.Length; i++) regionSlots[i].bActive = false;
            bLabelActive = false;
            // +N 글자는 mainFxRoot 밖(PlusLabel)에 있어 FinishMain이 끄지 않는다. 텐트가 라벨 도중에 닫히면
            // 마지막 모습 그대로 남아 다시 열었을 때 멈춘 "+N"이 보이므로 여기서 함께 끈다.
            if (null != labelGlyphs)
            {
                for (int i = 0; i < labelGlyphs.Length; i++)
                    if (null != labelGlyphs[i] && true == labelGlyphs[i].gameObject.activeSelf) labelGlyphs[i].gameObject.SetActive(false);
            }
            FinishMain();
            FinishRegion();
        }

        // 일반 비즈니스 로직 및 내부 메서드

        private void CacheBase()
        {
            if (true == bBaseCached) return;

            bBaseCached = true;
            mainBarBasePosition = null != mainBarRect ? mainBarRect.anchoredPosition : Vector2.zero;
            mainFillBasePosition = mainFillRect.anchoredPosition;
            RectTransform fontRect = fontMakerForBar.transform as RectTransform;
            labelBasePosition = null != fontRect ? fontRect.anchoredPosition : Vector2.zero;
        }

        private static Color RegionColor(int _region)
        {
            if (3 == _region) return TraitFxShared.RegionBlue;
            if (4 == _region) return TraitFxShared.RegionOrange;
            return TraitFxShared.RegionDefault;
        }

        private static Color RegionColorUi(int _region)
        {
            if (3 == _region) return new Color32(122, 184, 255, 255);
            if (4 == _region) return new Color32(255, 127, 36, 255);
            return new Color32(182, 228, 126, 255);
        }

        private void CalcMain(in MainSlot _slot, double _now, out MainCalc _c)
        {
            _c.t = (float)(_now - _slot.t0);
            _c.tq = TraitFxShared.Tick(_c.t);
            float limit = _slot.limit;

            // 연출 중 모드: 새 구간이 자라지 않으므로 화면의 채움 끝(비우는 동안 줄어든다)을 그대로 따라간다. 조각은 도착 순간의 끝에서 출발한다.
            if (true == _slot.bPresent)
            {
                float liveCut = MainFillStart + MainFillWidth * mainFillImage.fillAmount;
                _c.beforeCut = liveCut;
                _c.animCut = liveCut;
                _c.edgeX = Mathf.CeilToInt(_slot.presentCut - 0.5f);
                _c.headX = Mathf.Max(0, Mathf.CeilToInt(liveCut - 0.5f) - 1);
                return;
            }

            float cut = MainFillStart + MainFillWidth * (_slot.after / limit);
            _c.beforeCut = MainFillStart + MainFillWidth * (_slot.before / limit);
            _c.animCut = Mathf.Lerp(_c.beforeCut, cut, TraitFxShared.EaseOutCubic(_c.tq / FillDuration));
            _c.edgeX = Mathf.CeilToInt(cut - 0.5f);
            _c.headX = Mathf.CeilToInt(_c.animCut - 0.5f) - 1;
        }

        // 비행 앵커를 목표 채움 끝과 화면에 보이는 채움 끝 중 더 앞쪽에 놓는다. 평소엔 화면 값이 목표보다 작아 목표 그대로이고, 레벨업 연출 중엔 꽉 찬(비워지는) 끝으로 간다.
        private void PlaceMainAnchor(RectTransform _anchor, float _frac)
        {
            float frac = Mathf.Max(_frac, mainFillImage.fillAmount);
            float width = mainFillRect.rect.width;
            Vector2 position = new Vector2(mainFillBasePosition.x + (frac - 0.5f) * width - 1.0f, mainFillBasePosition.y);
            if (_anchor.anchoredPosition != position) _anchor.anchoredPosition = position;
        }

        private void PlaceRegionAnchor(RectTransform _anchor, float _targetEndX)
        {
            RectTransform fillRect = regionBar.FillImage.rectTransform;
            float width = fillRect.rect.width;
            float shownEndX = regionBar.FillImage.fillAmount * width - width * 0.5f;
            Vector2 position = new Vector2(Mathf.Max(_targetEndX, shownEndX) - 1.0f, 0.0f);
            if (_anchor.anchoredPosition != position) _anchor.anchoredPosition = position;
        }

        // 날아가는 중인 앵커를 매 프레임 다시 놓는다(화면의 채움 끝이 움직이므로). 모두 만료되면 추적을 끈다.
        private void UpdateAnchors(double _now)
        {
            bool bAny = false;
            for (int i = 0; i < mainAnchors.Length; i++)
            {
                if (_now >= mainAnchorUntil[i]) continue;

                bAny = true;
                PlaceMainAnchor(mainAnchors[i], mainAnchorFrac[i]);
            }

            if (null != regionBar && null != regionBar.FillImage)
            {
                for (int i = 0; i < regionAnchors.Length; i++)
                {
                    if (_now >= regionAnchorUntil[i]) continue;

                    bAny = true;
                    PlaceRegionAnchor(regionAnchors[i], regionAnchorEndX[i]);
                }
            }

            if (false == bAny) bAnchorTracking = false;
        }

        // 지역 도착의 채움 끝 열. 연출 중 모드면 화면의 채움 끝을 따라간다.
        private int RegionEdgeColumn(in RegionSlot _slot)
        {
            if (false == _slot.bPresent) return _slot.edgeColumn;

            return TraitFxShared.Round(regionBar.FillImage.fillAmount * regionBar.FillImage.rectTransform.rect.width);
        }

        private void EvaluateMain(double _now)
        {
            long tickIndex = TraitFxShared.TickIndex(_now);
            bool bTick = true == bMainDirty || tickIndex != lastMainTick;

            // 슬롯 정리 + 연속 시간 층(채움 밝아짐, 앞머리 빛)
            mainSoft.BeginQuads();
            float lift = 0.0f;
            bool bAny = false;
            for (int i = 0; i < mainSlots.Length; i++)
            {
                if (false == mainSlots[i].bActive) continue;

                CalcMain(mainSlots[i], _now, out MainCalc c);
                if (MainLifetime < c.t)
                {
                    mainSlots[i].bActive = false;
                    bTick = true;
                    continue;
                }

                if (0.0f > c.t) continue;

                bAny = true;
                if (0.12f > c.t) lift += (1.0f - c.t / 0.12f) * (1.0f - c.t / 0.12f) * 0.3f;
                if (0.14f <= c.t && 0.26f > c.t) lift += (1.0f - (c.t - 0.14f) / 0.12f) * (1.0f - (c.t - 0.14f) / 0.12f) * 0.17f;

                float fk = Mathf.Clamp01(1.0f - c.t / 0.3f);
                if (0.0f < fk)
                    mainSoft.Dot(c.headX + 0.5f - BarHalfWidth, 0.5f, 11.0f, TraitFxShared.AddColor(TraitFxShared.GaugeHi, 1.3f * fk * fk));
            }

            mainSoft.Commit();
            UpdateLift(lift);

            if (true == bTick)
            {
                lastMainTick = tickIndex;
                bMainDirty = false;
                RebuildMainTick(_now);
            }

            UpdateLabel(_now, tickIndex);

            if (false == bAny && false == bLabelActive) FinishMain();
        }

        private void UpdateLift(float _lift)
        {
            if (null == fillLift) return;

            Color32 color = TraitFxShared.AddColor(TraitFxShared.Gauge, _lift);
            bool bShow = 0.0005f < _lift;
            if (fillLift.enabled != bShow) fillLift.enabled = bShow;
            if (false == bShow) return;

            if (false == (color.r == lastLiftColor.r && color.g == lastLiftColor.g && color.b == lastLiftColor.b && color.a == lastLiftColor.a))
            {
                lastLiftColor = color;
                fillLift.color = color;
            }

            float amount = mainFillImage.fillAmount;
            if (amount != lastFillAmount)
            {
                lastFillAmount = amount;
                fillLift.fillAmount = amount;
            }
        }

        // 30fps 틱이 바뀔 때: 덮기 열, 조각, 숫자 번쩍, 바 눌림
        private void RebuildMainTick(double _now)
        {
            mainOver.BeginQuads();
            mainPixels.BeginQuads();

            bool bFlash = false;
            bool bSquash = false;
            for (int i = 0; i < mainSlots.Length; i++)
            {
                if (false == mainSlots[i].bActive) continue;

                ref MainSlot slot = ref mainSlots[i];
                CalcMain(slot, _now, out MainCalc c);
                if (0.0f > c.t) continue;

                if (0.05f > c.tq) bSquash = true;
                if (0.1f > c.tq) bFlash = true;

                int squash = 0.05f > c.tq ? 1 : 0;
                float segA = Mathf.Clamp01(1.0f - (c.t - FillDuration) / 0.3f);
                float headA = c.tq < FillDuration + 0.067f ? 1.0f : Mathf.Clamp01(1.0f - (c.tq - FillDuration - 0.067f) / 0.1f);

                // 새로 찬 구간 + 앞머리 흰 열
                Color32 headColor = TraitFxShared.OverColor(TraitFxShared.White, 1.6f, headA);
                Color32 segColor = TraitFxShared.OverColor(TraitFxShared.GaugeHi, 1.3f, segA * 0.85f);
                if (true == slot.bPresent)
                {
                    // 연출 중 모드: 새 구간 강조 없이 화면의 채움 끝 열만 1틱 번쩍
                    int hx = c.headX;
                    if (PresentFlashTime > c.tq && BarWidth > hx && mainColumnMinY[hx] <= mainColumnMaxY[hx])
                        mainOver.Rect(hx - BarHalfWidth, mainColumnMinY[hx] - squash, hx - BarHalfWidth + 1, mainColumnMaxY[hx] + 1 - squash, headColor);
                }
                else
                {
                    int first = Mathf.Max(0, Mathf.FloorToInt(c.beforeCut - 1.5f));
                    int last = Mathf.Min(BarWidth - 1, c.headX);
                    for (int sx = first; sx <= last; sx++)
                    {
                        if (mainColumnMaxY[sx] < mainColumnMinY[sx] || false == (sx + 0.5f < c.animCut)) continue;

                        if (sx == c.headX) mainOver.Rect(sx - BarHalfWidth, mainColumnMinY[sx] - squash, sx - BarHalfWidth + 1, mainColumnMaxY[sx] + 1 - squash, headColor);
                        else if (sx + 0.5f >= c.beforeCut - 1.0f) mainOver.Rect(sx - BarHalfWidth, mainColumnMinY[sx] - squash, sx - BarHalfWidth + 1, mainColumnMaxY[sx] + 1 - squash, segColor);
                    }
                }

                // 조각 7개
                TraitRng rng = new TraitRng(slot.seed);
                for (int k = 0; k < 7; k++)
                {
                    bool bUp = rng.Next() < 0.5f;
                    float ang = (true == bUp ? -1.0f : 1.0f) * Mathf.Lerp(0.35f, 1.35f, rng.Next());
                    float dist = Mathf.Lerp(7.0f, 15.0f, rng.Next());
                    float life = Mathf.Lerp(0.24f, 0.4f, rng.Next());
                    float sy = Mathf.Lerp(9.0f, 20.0f, rng.Next());
                    float tone = rng.Next();
                    if (c.tq > life) continue;

                    Color col = 0.45f > tone ? TraitFxShared.GaugeHi : TraitFxShared.Gauge;
                    float s = 0.45f > tone ? 1.7f : 1.3f;
                    float e = TraitFxShared.EaseOutQuart(c.tq / life);
                    int kind = TraitFxShared.SeqPick(TraitFxShared.SeqDiamond, c.tq / life);
                    int px = TraitFxShared.Round(c.edgeX + Mathf.Cos(ang) * dist * e);
                    int py = TraitFxShared.Round(sy + Mathf.Sin(ang) * dist * e);
                    TraitFxShared.DrawShape(mainPixels, kind, px - BarHalfWidth, 14 - py, TraitFxShared.PixColor(col, s));
                }
            }

            mainOver.Commit();
            mainPixels.Commit();

            SetNumberFlash(bFlash);
            SetSquash(bSquash);
        }

        private void SetNumberFlash(bool _bFlash)
        {
            if (_bFlash == bNumberFlashed) return;

            bNumberFlashed = _bFlash;
            if (true == _bFlash) fontMakerForBar.SetGlyphColor(NumberFlashColor);
            else fontMakerForBar.ResetGlyphColor();
        }

        // 메인 바 묶음(바탕 + 채움 + 덮는 층)을 1px 아래로. 숫자는 AbilityHUD가 따로 흔들고 있어 건드리지 않는다.
        private void SetSquash(bool _bSquash)
        {
            if (_bSquash == bSquashed) return;

            bSquashed = _bSquash;
            float dy = true == _bSquash ? -1.0f : 0.0f;
            if (null != mainBarRect) mainBarRect.anchoredPosition = mainBarBasePosition + new Vector2(0.0f, dy);
            mainFillRect.anchoredPosition = mainFillBasePosition + new Vector2(0.0f, dy);
            if (null != fillLift) fillLift.rectTransform.anchoredPosition = mainFillBasePosition + new Vector2(0.0f, dy);
        }

        // +N 라벨(시안 drawPlus). 틱이 바뀔 때만 위치·알파를 갱신한다.
        private void UpdateLabel(double _now, long _tickIndex)
        {
            if (false == bLabelActive) return;

            float age = (float)(_now - labelLast);
            if (LabelLifetime < age)
            {
                bLabelActive = false;
                for (int i = 0; i < labelGlyphs.Length; i++)
                    if (true == labelGlyphs[i].gameObject.activeSelf) labelGlyphs[i].gameObject.SetActive(false);
                return;
            }

            if (_tickIndex == lastLabelTick) return;

            lastLabelTick = _tickIndex;
            float ageQ = TraitFxShared.Tick(age);
            int rise = TraitFxShared.Round(7.0f * TraitFxShared.EaseOutCubic(ageQ / 0.5f));
            int pop = 0.05f > ageQ ? -1 : 0;
            float alpha = 0.55f > ageQ ? 1.0f : Mathf.Clamp01(1.0f - (ageQ - 0.55f) / 0.2f);

            float numW = fontMakerForBar.preferredWidth;
            int inkLeft = TraitFxShared.Round(labelBasePosition.x - numW * 0.5f) + Mathf.RoundToInt(numW) + 1;
            float centerY = labelBasePosition.y + 4.0f + rise - pop;

            int count = Mathf.Max(0, labelCount);
            int digits = count < 10 ? 1 : (count < 100 ? 2 : (count < 1000 ? 3 : 4));
            digits = Mathf.Min(digits, labelGlyphs.Length - 1);
            int divisor = 1;
            for (int d = 1; d < digits; d++) divisor *= 10;

            Color32 color = LabelColor;
            color.a = (byte)Mathf.RoundToInt(alpha * 255.0f);

            int x = inkLeft;
            for (int g = 0; g < labelGlyphs.Length; g++)
            {
                RawImage glyph = labelGlyphs[g];
                if (g > digits)
                {
                    if (true == glyph.gameObject.activeSelf) glyph.gameObject.SetActive(false);
                    continue;
                }

                int index = 0 == g ? 10 : (count / divisor) % 10;
                if (0 < g) divisor = Mathf.Max(1, divisor / 10);

                glyph.texture = labelTextures[index];
                glyph.color = color;
                RectTransform rect = glyph.rectTransform;
                rect.anchoredPosition = new Vector2(x - labelLeftPad[index] + LabelGlyphBox * 0.5f, centerY);
                if (false == glyph.gameObject.activeSelf) glyph.gameObject.SetActive(true);

                x += labelInk[index] - 1;
            }
        }

        private void FinishMain()
        {
            bMainActive = false;
            SetNumberFlash(false);
            SetSquash(false);
            if (null != fillLift && true == fillLift.enabled) fillLift.enabled = false;
            mainOver.ClearQuads();
            mainPixels.ClearQuads();
            mainSoft.ClearQuads();
            lastMainTick = long.MinValue;
            if (true == mainFxRoot.gameObject.activeSelf) mainFxRoot.gameObject.SetActive(false);
        }

        // 지역 바 도착

        private void EvaluateRegion(double _now)
        {
            long tickIndex = TraitFxShared.TickIndex(_now);
            bool bTick = true == bRegionDirty || tickIndex != lastRegionTick;

            regionSoft.BeginQuads();
            bool bAny = false;
            for (int i = 0; i < regionSlots.Length; i++)
            {
                if (false == regionSlots[i].bActive) continue;

                float t = (float)(_now - regionSlots[i].t0);
                if (RegionLifetime < t)
                {
                    regionSlots[i].bActive = false;
                    bTick = true;
                    continue;
                }

                if (0.0f > t) continue;

                bAny = true;
                float fk = Mathf.Clamp01(1.0f - t / 0.28f);
                if (0.0f < fk)
                    regionSoft.Dot(RegionEdgeColumn(regionSlots[i]) - BarHalfWidth, 0.0f, 8.0f, TraitFxShared.AddColor(RegionColor(regionSlots[i].region), 1.2f * fk * fk));
            }

            regionSoft.Commit();

            if (true == bTick)
            {
                lastRegionTick = tickIndex;
                bRegionDirty = false;
                RebuildRegionTick(_now);
            }

            if (false == bAny) FinishRegion();
        }

        private void RebuildRegionTick(double _now)
        {
            regionOver.BeginQuads();
            regionPixels.BeginQuads();

            bool bFlash = false;
            int flashRegion = 0;
            for (int i = 0; i < regionSlots.Length; i++)
            {
                if (false == regionSlots[i].bActive) continue;

                ref RegionSlot slot = ref regionSlots[i];
                float t = (float)(_now - slot.t0);
                if (0.0f > t) continue;

                float tq = TraitFxShared.Tick(t);
                float fk = Mathf.Clamp01(1.0f - t / 0.28f);
                Color regionColor = RegionColor(slot.region);
                Color32 colColor = 0.05f > tq ? TraitFxShared.OverColor(TraitFxShared.White, 1.6f, 1.0f) : TraitFxShared.OverColor(regionColor, 1.35f, fk);

                // 채움 끝 3열(열 edge-3 ~ edge-1). 연출 중 모드는 화면의 채움 끝에서 1틱만 번쩍한다.
                int edge = RegionEdgeColumn(slot);
                bool bDrawColumns = false == slot.bPresent || PresentFlashTime > tq;
                for (int sx = edge - 3; sx < edge && true == bDrawColumns; sx++)
                {
                    if (0 > sx || BarWidth <= sx || regionColumnMaxY[sx] < regionColumnMinY[sx]) continue;

                    regionOver.Rect(sx - BarHalfWidth, regionColumnMinY[sx], sx - BarHalfWidth + 1, regionColumnMaxY[sx] + 1, colColor);
                }

                if (0.1f > tq)
                {
                    bFlash = true;
                    flashRegion = slot.region;
                }

                // 조각 4개
                TraitRng rng = new TraitRng(slot.seed);
                for (int k = 0; k < 4; k++)
                {
                    float ang = Mathf.PI * 0.5f + (rng.Next() - 0.5f) * 1.6f;
                    float dist = Mathf.Lerp(5.0f, 10.0f, rng.Next());
                    float life = Mathf.Lerp(0.2f, 0.32f, rng.Next());
                    if (tq > life) continue;

                    float e = TraitFxShared.EaseOutQuart(tq / life);
                    int kind = TraitFxShared.SeqPick(TraitFxShared.SeqPlain, tq / life);
                    int px = TraitFxShared.Round((true == slot.bPresent ? slot.presentEdge : slot.edgeColumn) + Mathf.Cos(ang) * dist * e);
                    int py = TraitFxShared.Round(18.0f + Mathf.Sin(ang) * dist * e);
                    TraitFxShared.DrawShape(regionPixels, kind, px - BarHalfWidth, 14 - py, TraitFxShared.PixColor(regionColor, 1.6f));
                }
            }

            regionOver.Commit();
            regionPixels.Commit();

            if (true == bFlash)
            {
                Color flashColor = Color.Lerp(RegionColorUi(flashRegion), Color.white, 0.5f);
                regionBar.SetNumberColor(flashColor);
                bRegionNumberFlashed = true;
            }
            else if (true == bRegionNumberFlashed)
            {
                regionBar.ApplyBaseNumberColor();
                bRegionNumberFlashed = false;
            }
        }

        private void FinishRegion()
        {
            bRegionActive = false;
            if (true == bRegionNumberFlashed && null != regionBar)
            {
                regionBar.ApplyBaseNumberColor();
                bRegionNumberFlashed = false;
            }

            regionOver.ClearQuads();
            regionPixels.ClearQuads();
            regionSoft.ClearQuads();
            lastRegionTick = long.MinValue;
            if (true == regionFxRoot.gameObject.activeSelf) regionFxRoot.gameObject.SetActive(false);
        }

        // 유니티 라이프사이클 이벤트 함수

        private void Update()
        {
            if (false == bAnchorTracking && false == bMainActive && false == bRegionActive) return;

            using (updateMarker.Auto())
            {
                double now = Time.unscaledTimeAsDouble;
                if (true == bAnchorTracking) UpdateAnchors(now);
                if (true == bMainActive || true == bRegionActive) Evaluate(now);
            }
        }

        private void OnDisable()
        {
            if (true == bMainActive || true == bRegionActive || true == bSquashed || true == bNumberFlashed) StopAll();
        }
    }
}
