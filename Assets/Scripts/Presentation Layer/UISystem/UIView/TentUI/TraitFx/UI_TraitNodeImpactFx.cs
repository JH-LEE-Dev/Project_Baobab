using UnityEngine;
using UnityEngine.UI;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// ① 노드 찍힘 임팩트. 시안 TraitClickMaster(fx_common / fx_remaster / fx_master)를 옮겼다. 연쇄 · 마스터 흡입은 빼기로 했다. 모든 시간은 30fps 틱이다.
    /// - 일반 찍기: 흰 원 → 끊긴 겹고리 → 호 퍼짐 → 점(● ◆ + .) 반짝. 노드 프레임색 4톤. 연타(0.4초 안 재클릭)마다 황금각 회전 · 반지름 증가.
    ///   남은 점은 노드로 모이지 않고 제 수명 끝에서 + → . 로 작아지며 사라진다(2026-12-15 흡입 제거 · 작아지며 사라짐).
    /// - 마스터: 노드 흰 번쩍 2틱 + 프레임 번쩍과 함께 청록 큰 터짐 + 3틱 뒤 금색 작은 터짐 + 금색 대각 큰 별 4. 노드는 UIMasterJelly.
    /// 배치 규칙: 노드 모양에 붙는 빛(흰 번쩍 · 노드 모양 후광 · 프레임 번쩍)은 AbilityVisual 안(노드와 같이 찌그러짐),
    /// 자유 입자(원 · 호 · 점 · 별 · 꼬리)와 그 입자의 부드러운 빛은 AbilityVisual 밖 TraitBurstFx(particles · glow)에 같은 좌표 · 같은 틱으로 그린다.
    /// 좌표는 노드 중심 기준 정수 아트 px(y는 시안 기준 아래가 +)이고, 그래픽 로컬 y(위가 +)로 바꿀 때는 -y - 1을 쓴다.
    /// 재생 중 힙 할당이 없다(고정 배열 · 구조체).
    /// </summary>
    public class UI_TraitNodeImpactFx : MonoBehaviour
    {
        private const float HaloWeightNormal = 0.84f;
        private const float HaloWeightMax = 1.26f;
        private const float WeightFrame = 1.0f;
        private const float WeightLevel = 1.0f;
        private const float WeightPicture = 0.6f;
        private const float WeightBackground = 0.25f;

        private const float Tau = 6.2831853f;
        private const float GoldenAngle = 2.39996f;
        private const float TickLen = TraitFxShared.TickLength;
        private const float ChainGap = 0.4f;          // 이 안의 재클릭은 같은 연쇄
        private const float StopNever = 1.0e9f;
        private const float GlowScale = 1.0f;         // 시안 glow 알파 -> 가산 빛 세기
        private const float EndNormal = 1.6f;         // 찍은 뒤 이 시간이 지나면 재생을 끝낸다
        private const float EndMax = 2.4f;
        private const float StarFadeStart = 0.85f;    // 마스터 금빛 별이 이 시각부터 1.3초까지 모양이 줄며 사라진다
        private const float DotFadeTime = 0.25f;      // 터짐 점이 수명 마지막 이 시간 동안 + → . 로 작아지며 사라진다

        private const int MaxClicks = 12;
        private const int DotsPerBurst = 10;
        private const int PixelCapacity = 1536;

        // 구조체 정의

        private struct TraitPal
        {
            public Color32 w;
            public Color32 hi;
            public Color32 mid;
            public Color32 deep;
            public Color hiLin;
            public Color midLin;
        }

        private struct ClickRec
        {
            public float t;              // 30fps 틱에 맞춘 찍은 시각
            public float stamp;          // 연쇄 판정용 실제 시각
            public int index;            // 회전 · 시드용 연번
            public int k;                // 연타 단계
            public bool bMax;
            public bool bFresh;          // 아직 첫 Update를 거치지 않음(시각을 첫 그릴 틱에 맞춘다)
            public TraitPal pal;
            public Color colorLin;
        }

        private struct BurstP
        {
            public float rot;
            public float disk;
            public float r1;
            public float span;
            public float life;
            public float spin;
            public float rise;
            public int nArc;
            public int th;
            public int nDot;
            public uint seed;
            public bool bNoDisk;
            public TraitPal pal;
        }

        private struct DotInfo
        {
            public float ang;
            public float rr;
            public float life;
            public int ph;
            public bool bBig;
        }

        //외부 의존성
        [SerializeField] private Image haloImage;
        [SerializeField] private Sprite haloSpriteNormal;
        [SerializeField] private Sprite haloSpriteMax;
        [SerializeField] private Image flashBackground;
        [SerializeField] private Image flashPicture;
        [SerializeField] private Image flashFrame;
        [SerializeField] private Image flashLevel;
        [SerializeField] private Image sourceBackground;
        [SerializeField] private Image sourcePicture;
        [SerializeField] private Image sourceFrame;
        [SerializeField] private Image sourceLevel;
        [SerializeField] private Sprite[] badgeSprites;
        [SerializeField] private Sprite[] badgeMasks;
        [SerializeField] private UI_LootGlowParticles particles;
        [SerializeField] private UI_TraitSoftQuads glow;

        //내부 의존성
        private AbilityNode owner;
        private TraitPal palCyan;
        private TraitPal palGold;
        private bool bInitialized;

        //상태 변수
        private bool bPlaying;
        private float elapsed;
        private float endTime;
        private float lastTick = -1.0f;
        private int clickCount;
        private int clickCounter;
        private ClickRec[] clicks = new ClickRec[MaxClicks];

        // 가로 한 줄 합치기(같은 줄 · 같은 색 이웃 칸을 사각형 하나로)
        private bool bRun;
        private int runY;
        private int runX0;
        private int runX1;
        private Color32 runColor;

        private bool bHaloSpriteMax;
        private bool bHaloSpriteValid;
        private Color32 lastHaloColor;
        private bool bLastHaloValid;
        private Color32 lastFrameColor;
        private Color32 lastBackgroundColor;
        private Color32 lastPictureColor;
        private Color32 lastLevelColor;

        public bool IsPlaying => bPlaying;

        // 퍼블릭 초기화 및 제어 메서드

        /// <summary>_owner = 이 노드. 연쇄 흡입 · 마스터 때 노드 젤리 모션을 부르는 데 쓴다.</summary>
        public void Initialize(AbilityNode _owner)
        {
            owner = _owner;
            BuildFixedPalettes();
            particles.EnsureCapacity(PixelCapacity);
        }

        /// <summary>_frameColor = 승인 직후 노드 프레임색(UI 색). _bMax = 최대 레벨에 도달한 찍기. 이미 재생 중이면 이어서 연타로 센다.</summary>
        public void Play(Color _frameColor, bool _bMax)
        {
            if (false == bInitialized) BuildFixedPalettes();

            if (false == bPlaying)
            {
                elapsed = 0.0f;
                endTime = 0.0f;
                clickCount = 0;
                clickCounter = 0;
                bLastHaloValid = false;
                bHaloSpriteValid = false;
                bPlaying = true;
                haloImage.gameObject.SetActive(true);
                particles.gameObject.SetActive(true);
                glow.gameObject.SetActive(true);
            }

            // 기록이 가득 차면 가장 오래된 것을 민다
            if (MaxClicks <= clickCount)
            {
                for (int i = 1; i < clickCount; i++) clicks[i - 1] = clicks[i];
                clickCount--;
            }

            // 0.4초 안 재클릭이면 연타 단계를 올린다(퍼짐이 커진다)
            int k = 0;
            if (0 < clickCount && false == clicks[clickCount - 1].bMax && elapsed - clicks[clickCount - 1].stamp <= ChainGap + 1e-4f)
                k = clicks[clickCount - 1].k + 1;

            Color colorLin = TraitFxShared.FromFrame(_frameColor);
            ref ClickRec rec = ref clicks[clickCount];
            rec.t = TraitFxShared.Tick(elapsed);
            rec.stamp = elapsed;
            rec.index = clickCounter;
            rec.k = k;
            rec.bMax = _bMax;
            rec.bFresh = true;
            rec.pal = MakePalFromFrame(_frameColor);
            rec.colorLin = colorLin;
            clickCount++;
            clickCounter++;

            endTime = Mathf.Max(endTime, elapsed + (true == _bMax ? EndMax : EndNormal));
            lastTick = -1.0f;

            CopySource(flashBackground, sourceBackground);
            CopySource(flashPicture, sourcePicture);
            CopySource(flashFrame, sourceFrame);
            CopyLevel(flashLevel, sourceLevel);

            // 마스터는 UIClick 대신 큰 젤리(움츠림 포함)를 찍는 즉시 재생한다
            if (true == _bMax && null != owner) owner.PlayMasterJellyMotion();
        }

        public void Stop()
        {
            bPlaying = false;
            clickCount = 0;
            bRun = false;
            haloImage.gameObject.SetActive(false);
            particles.ClearQuads();
            particles.gameObject.SetActive(false);
            glow.ClearQuads();
            glow.gameObject.SetActive(false);
            flashBackground.enabled = false;
            flashPicture.enabled = false;
            flashFrame.enabled = false;
            flashLevel.enabled = false;
        }

        /// <summary>경과 시간 _t(초)의 모습을 그린다. Update가 매 프레임 부르고, 검수 하네스도 직접 부른다.</summary>
        public void Evaluate(float _t)
        {
            if (false == bPlaying) return;

            if (endTime < _t)
            {
                Stop();
                return;
            }

            float tq = TraitFxShared.Tick(_t);
            if (tq == lastTick) return;

            lastTick = tq;
            DrawTick(tq);
        }

        // 일반 비즈니스 로직 및 내부 메서드

        private void BuildFixedPalettes()
        {
            // 마스터 큰 터짐 = 청록(88,215,242), 작은 터짐 · 큰 별 = 금색(시안 PAL_M)
            palCyan = MakePalFromFrame(new Color(88.0f / 255.0f, 215.0f / 255.0f, 242.0f / 255.0f, 1.0f));
            palGold = MakePal(TraitFxShared.Lin(255, 244, 186), TraitFxShared.Lin(255, 204, 64), TraitFxShared.Lin(206, 120, 18));
            bInitialized = true;
        }

        private static TraitPal MakePal(in Color _hiLin, in Color _midLin, in Color _deepLin)
        {
            TraitPal pal;
            pal.w = TraitFxShared.PixColor(TraitFxShared.White, 1.0f);
            pal.hi = TraitFxShared.PixColor(_hiLin, 1.0f);
            pal.mid = TraitFxShared.PixColor(_midLin, 1.0f);
            pal.deep = TraitFxShared.PixColor(_deepLin, 1.0f);
            pal.hiLin = _hiLin;
            pal.midLin = _midLin;
            return pal;
        }

        // 시안 palOf: 흰 · mix(색, 흰, 0.55) · 색 · mix(색, 검, 0.45). 시안처럼 감마(UI 색) 값에서 섞는다.
        private static TraitPal MakePalFromFrame(in Color _frameGamma)
        {
            Color hi = new Color(
                Mathf.Lerp(_frameGamma.r, 1.0f, 0.55f), Mathf.Lerp(_frameGamma.g, 1.0f, 0.55f), Mathf.Lerp(_frameGamma.b, 1.0f, 0.55f), 1.0f);
            Color deep = new Color(
                Mathf.Lerp(_frameGamma.r, 0.0f, 0.45f), Mathf.Lerp(_frameGamma.g, 0.0f, 0.45f), Mathf.Lerp(_frameGamma.b, 0.0f, 0.45f), 1.0f);
            return MakePal(TraitFxShared.FromFrame(hi), TraitFxShared.FromFrame(_frameGamma), TraitFxShared.FromFrame(deep));
        }

        private static bool IsSourceShown(Image _source)
        {
            return null != _source && null != _source.sprite && true == _source.enabled && true == _source.gameObject.activeInHierarchy;
        }

        private static void CopyRect(Image _flash, Image _source)
        {
            RectTransform dst = _flash.rectTransform;
            RectTransform src = _source.rectTransform;
            dst.anchorMin = src.anchorMin;
            dst.anchorMax = src.anchorMax;
            dst.pivot = src.pivot;
            dst.anchoredPosition = src.anchoredPosition;
            dst.sizeDelta = src.sizeDelta;
            dst.localScale = src.localScale;
        }

        // 노드 그림 한 장(프레임·배경·아이콘)을 같은 위치·모양으로 복사한다. 원본이 꺼져 있으면 덮기도 끈다.
        private static void CopySource(Image _flash, Image _source)
        {
            if (null == _flash) return;

            if (false == IsSourceShown(_source))
            {
                _flash.enabled = false;
                return;
            }

            CopyRect(_flash, _source);
            _flash.sprite = _source.sprite;
            _flash.enabled = true;
        }

        // 레벨 배지: 배지 스프라이트와 같은 칸의 밝은 픽셀 마스크로 덮는다(어두운 외곽선까지 하얗게 칠하지 않는다). 마스크를 못 찾으면 덮지 않는다.
        private void CopyLevel(Image _flash, Image _source)
        {
            if (null == _flash) return;

            Sprite mask = true == IsSourceShown(_source) ? FindBadgeMask(_source.sprite) : null;
            if (null == mask)
            {
                _flash.enabled = false;
                return;
            }

            CopyRect(_flash, _source);
            _flash.sprite = mask;
            _flash.enabled = true;
        }

        private Sprite FindBadgeMask(Sprite _badge)
        {
            for (int i = 0; i < badgeSprites.Length; i++)
            {
                if (badgeSprites[i] == _badge) return badgeMasks[i];
            }

            return null;
        }

        // 첫 Update를 거친 찍기의 시각을 그 틱에 맞춘다. Play 직후 같은 프레임에 틱이 넘어가도 첫 장면(흰 원)이 빠지지 않게 한다.
        private void ResolveFresh(float _t)
        {
            float tick = TraitFxShared.Tick(_t);
            for (int i = 0; i < clickCount; i++)
            {
                if (false == clicks[i].bFresh) continue;

                clicks[i].t = tick;
                clicks[i].bFresh = false;
            }
        }

        // ───────── 한 틱 그리기 ─────────

        private void DrawTick(float _tq)
        {
            particles.BeginQuads();
            glow.BeginQuads();

            for (int i = 0; i < clickCount; i++)
            {
                if (true == clicks[i].bMax) DrawMasterClick(i, _tq);
                else DrawNormalClick(i, _tq);
            }

            glow.Commit();
            particles.Commit();

            UpdateHalo(_tq);
            UpdateFlashLayers(_tq);
        }

        private BurstP MakeNormalBurst(in ClickRec _c)
        {
            BurstP p;
            p.rot = _c.index * GoldenAngle;
            p.disk = 17.0f;
            p.r1 = 34.0f + 3.0f * Mathf.Min(_c.k, 4);
            p.span = 1.0f;
            p.life = 1.0f;
            p.spin = 0.25f;
            p.rise = 4.0f;
            p.nArc = 5;
            p.th = 2;
            p.nDot = DotsPerBurst;
            p.seed = unchecked((uint)(0x5100 + _c.index * 131));
            p.bNoDisk = false;
            p.pal = _c.pal;
            return p;
        }

        private void DrawNormalClick(int _i, float _tq)
        {
            ref ClickRec c = ref clicks[_i];
            float lt = TraitFxShared.Tick(_tq - c.t);

            BurstP p = MakeNormalBurst(in c);
            DrawBurst(in p, lt, StopNever);
        }

        private void DrawMasterClick(int _i, float _tq)
        {
            ref ClickRec c = ref clicks[_i];
            float ml = TraitFxShared.Tick(_tq - c.t);

            BurstP main;
            main.rot = c.index * GoldenAngle;
            main.disk = 20.0f;
            main.r1 = 52.0f;
            main.span = 1.05f;
            main.life = 1.7f;
            main.spin = 0.25f;
            main.rise = 7.0f;
            main.nArc = 6;
            main.th = 3;
            main.nDot = 18;
            main.seed = unchecked((uint)(0x5100 + c.index * 131));
            main.bNoDisk = false;
            main.pal = palCyan;
            DrawBurst(in main, ml, StopNever);

            BurstP second;
            second.rot = c.index * GoldenAngle + 0.5f;
            second.disk = 14.0f;
            second.r1 = 40.0f;
            second.span = 0.8f;
            second.life = 1.2f;
            second.spin = 0.25f;
            second.rise = 4.0f;
            second.nArc = 6;
            second.th = 2;
            second.nDot = 10;
            second.seed = 0x5900u;
            second.bNoDisk = true;
            second.pal = palGold;
            DrawBurst(in second, ml - 3.0f * TickLen, StopNever);

            DrawMasterStars(ml, in palGold, 38.0f);
        }

        // 대각 네 자리 금빛 큰 별: ◆ → 긴 + → + 로 반짝(1.3초).
        // 마지막 0.45초는 밝기는 그대로 두고 긴 + → + → 작은 + → . 로 모양만 줄여 사라진다. 빛은 반지름만 줄인다(2026-12-15).
        private void DrawMasterStars(float _lt, in TraitPal _pal, float _radius)
        {
            if (0.08f > _lt || 1.3f <= _lt) return;

            int stage = StarFadeStart > _lt ? -1 : Mathf.Min(3, Mathf.FloorToInt((_lt - StarFadeStart) / (1.3f - StarFadeStart) * 4.0f));
            float glowRadius = 0 > stage ? 7.0f : Mathf.Lerp(7.0f, 2.0f, stage / 3.0f);

            int f = Mathf.FloorToInt(_lt * 30.0f);
            for (int j = 0; j < 4; j++)
            {
                float a = -Mathf.PI * 3.0f / 4.0f + j * Mathf.PI / 2.0f;
                float x = -0.5f + Mathf.Cos(a) * _radius;
                float y = -0.5f + Mathf.Sin(a) * _radius - 6.0f * _lt;
                int q = (f + j * 3) % 12;

                if (3 > stage) AddGlow(x + 0.5f, y + 0.5f, glowRadius, in _pal.midLin, 3 > q ? 0.55f : 0.25f);

                if (0 > stage)
                {
                    if (3 > q)
                    {
                        DrawShapeAt(TraitFxShared.KindPlus5, x, y, in _pal.hi, true);
                        DrawPixelAt(x + 3.0f, y, in _pal.mid);
                        DrawPixelAt(x - 3.0f, y, in _pal.mid);
                        DrawPixelAt(x, y + 3.0f, in _pal.mid);
                        DrawPixelAt(x, y - 3.0f, in _pal.mid);
                    }
                    else
                    {
                        DrawShapeAt(8 > q ? TraitFxShared.KindDiamond : TraitFxShared.KindPlus, x, y, in _pal.mid, true);
                    }
                }
                else if (0 == stage)
                {
                    DrawShapeAt(TraitFxShared.KindPlus5, x, y, in _pal.hi, true);
                }
                else if (1 == stage)
                {
                    DrawShapeAt(TraitFxShared.KindPlus, x, y, in _pal.hi, true);
                }
                else if (2 == stage)
                {
                    DrawShapeAt(TraitFxShared.KindPlus, x, y, in _pal.mid, false);
                }
                else
                {
                    DrawPixelAt(x, y, in _pal.hi);
                }
            }
        }

        // ───────── 터짐 한 벌(시안 burst) ─────────

        private DotInfo GetDotInfo(in BurstP _p, int _j)
        {
            TraitRng rng = new TraitRng(unchecked(_p.seed + (uint)(_j * 977)));
            DotInfo d;
            d.ang = _p.rot + (_j + 0.5f) * Tau / _p.nDot + (rng.Next() - 0.5f) * 0.55f;
            d.rr = _p.r1 * Mathf.Lerp(0.62f, 1.08f, rng.Next());
            d.life = _p.life * Mathf.Lerp(0.7f, 1.1f, rng.Next());
            d.ph = Mathf.FloorToInt(rng.Next() * 8.0f);
            d.bBig = rng.Next() < 0.45f;
            return d;
        }

        private static void DotPos(in BurstP _p, in DotInfo _d, float _lt, out float _x, out float _y)
        {
            float r = Mathf.Lerp(_p.disk + 2.0f, _d.rr, TraitFxShared.EaseOutQuart(_lt / 0.32f));
            float a = _d.ang + _p.spin * TraitFxShared.EaseOutCubic(_lt / 0.6f);
            _x = Mathf.Cos(a) * r;
            _y = Mathf.Sin(a) * r - _p.rise * _lt;
        }

        private void DrawBurst(in BurstP _p, float _lt, float _stopAt)
        {
            if (0.0f > _lt) return;

            int f = Mathf.FloorToInt(_lt * 30.0f + 1e-6f);
            ref readonly TraitPal pal = ref _p.pal;

            // 0틱: 흰 원 + 둘레 점 6
            if (0 == f && false == _p.bNoDisk)
            {
                AddGlow(0.0f, 0.0f, _p.disk * 1.7f, in pal.midLin, 0.6f);
                DrawDisk(_p.disk, in pal.w, in pal.hi);
                for (int j = 0; j < 6; j++)
                {
                    float a = _p.rot + j * Tau / 6.0f + 0.3f;
                    DrawShapeAt(TraitFxShared.KindCircle,
                        Mathf.Cos(a) * (_p.disk + 3.0f) - 0.5f, Mathf.Sin(a) * (_p.disk + 3.0f) - 0.5f, in pal.mid, false);
                }
            }

            // 1틱: 끊긴 겹고리
            if (1 == f)
            {
                DrawArc(_p.disk + 1.0f, 2, _p.rot, Tau, in pal, 0.12f);
                DrawArc(_p.disk + 4.0f, 1, _p.rot + 1.0f, Tau * 0.8f, in pal, 0.25f);
            }

            // 2틱~: 호가 퍼지며 가늘어지고 짧아짐
            if (2 <= f)
            {
                float u = Mathf.Clamp01((_lt - 2.0f * TickLen) / 0.3f);
                if (1.0f > u)
                {
                    float ringR = Mathf.Lerp(_p.disk + 4.0f, _p.r1 + 2.0f, TraitFxShared.EaseOutCubic(u));
                    int th = 0.3f > u ? _p.th : (0.6f > u ? Mathf.Max(1, _p.th - 1) : 1);
                    float span = _p.span * Mathf.Pow(1.0f - u, 0.8f);
                    float broken = 0.6f < u ? 0.35f : 0.0f;
                    for (int j = 0; j < _p.nArc; j++)
                    {
                        float ac = _p.rot + (j + 0.5f) * Tau / _p.nArc + _p.spin * 1.3f * TraitFxShared.EaseOutCubic(u);
                        DrawArc(ringR, th, ac, span, in pal, broken);
                    }
                }
            }

            // 점: ●/◆로 튀어나가 원을 이루고, 남아서 + . 로 반짝이다 + → . 로 작아지며 꺼짐
            for (int j = 0; j < _p.nDot; j++)
            {
                DotInfo d = GetDotInfo(in _p, j);
                if (_lt >= d.life || _lt >= _stopAt) continue;

                DotPos(in _p, in d, _lt, out float x, out float y);

                if (0.2f > _lt)
                {
                    if (0.1f > _lt) AddGlow(x + 0.5f, y + 0.5f, 5.0f, in pal.midLin, 0.4f);
                    DrawShapeAt(true == d.bBig ? TraitFxShared.KindCircle : TraitFxShared.KindDiamond, x, y, in pal.mid, false);
                }
                else if (_lt > d.life - DotFadeTime)
                {
                    // 깜빡이다 꺼지지 않고 + → . 로 작아지며 사라진다. 밝기는 그대로(2026-12-15)
                    bool bLarge = d.life - _lt > DotFadeTime * 0.5f;
                    DrawShapeAt(true == bLarge ? TraitFxShared.KindPlus : TraitFxShared.KindDot, x, y, in pal.hi, false);
                }
                else
                {
                    int q = (f + d.ph) % 8;
                    Color32 dotColor = (2 > q || 5 <= q) ? pal.hi : pal.mid;
                    DrawShapeAt(5 > q ? TraitFxShared.KindPlus : TraitFxShared.KindDot, x, y, in dotColor, 2 > q);
                }
            }
        }

        // ───────── 픽셀 · 빛 그리기 ─────────

        // 시안 좌표(y 아래가 +) 실수 점에 모양을 그린다. 칸은 시안처럼 반올림, 그래픽 y는 -y - 1.
        private void DrawShapeAt(int _kind, float _x, float _y, in Color32 _color, bool _bCore)
        {
            int x = TraitFxShared.Round(_x);
            int yUp = -TraitFxShared.Round(_y) - 1;
            TraitFxShared.DrawShape(particles, _kind, x, yUp, _color);
            if (true == _bCore) particles.Dot(x, yUp, palCyan.w);
        }

        private void DrawPixelAt(float _x, float _y, in Color32 _color)
        {
            particles.Dot(TraitFxShared.Round(_x), -TraitFxShared.Round(_y) - 1, _color);
        }

        // 시안 rline: 두 점(반올림) 사이 브레젠험 선
        // 시안 dotGlow: 중심(시안 좌표, 칸 중심 기준), 반지름, 색, 세기. 픽셀과 같은 루트 · 같은 틱에 그린다.
        private void AddGlow(float _cx, float _cy, float _radius, in Color _linear, float _strength)
        {
            glow.Dot(_cx, -_cy, _radius, TraitFxShared.AddColor(_linear, _strength * GlowScale));
        }

        // 가로 줄 합치기
        private void RunPixel(int _x, int _y, in Color32 _color)
        {
            if (true == bRun && _y == runY && _x == runX1 &&
                _color.r == runColor.r && _color.g == runColor.g && _color.b == runColor.b && _color.a == runColor.a)
            {
                runX1++;
                return;
            }

            FlushRun();
            bRun = true;
            runY = _y;
            runX0 = _x;
            runX1 = _x + 1;
            runColor = _color;
        }

        private void FlushRun()
        {
            if (false == bRun) return;

            bRun = false;
            particles.Rect(runX0, -runY - 1, runX1, -runY, runColor);
        }

        // 시안 diskDraw: 중심 (0, 0), 반지름 _r. 가장자리 1.2칸은 _edge
        private void DrawDisk(float _r, in Color32 _in, in Color32 _edge)
        {
            int rr = Mathf.CeilToInt(_r + 1.0f);
            for (int y = -rr; y <= rr; y++)
            {
                for (int x = -rr; x <= rr; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f) * (x + 0.5f) + (y + 0.5f) * (y + 0.5f));
                    if (d > _r) continue;

                    if (d > _r - 1.2f) RunPixel(x, y, in _edge);
                    else RunPixel(x, y, in _in);
                }
            }

            FlushRun();
        }

        // 시안 arcDraw: 반지름 _r ~ _r + _th, 중심각 _ac, 폭 _span. 바깥 테 흰색, 안쪽 밝은 색, 양끝 주색. _broken 비율만큼 구멍.
        private void DrawArc(float _r, int _th, float _ac, float _span, in TraitPal _pal, float _broken)
        {
            if (0.02f >= _span) return;

            float ro = _r + _th;
            int lo = Mathf.FloorToInt(-ro - 1.0f);
            int hi = Mathf.CeilToInt(ro + 1.0f);

            // 훑는 칸 줄이기: 호가 놓일 수 있는 칸만 본다(전에는 고리를 감싸는 정사각형 전체를 호마다 훑었다).
            // 아래 범위들은 모두 넉넉히 잡은 "포함 범위"이고 칸마다의 판정식은 그대로라, 그려지는 칸과 그 순서가 전과 같다.
            int xLo = lo;
            int xHi = hi;
            int yLo = lo;
            int yHi = hi;
            GetArcScanBounds(_r, ro, _ac, _span * 0.5f, ref xLo, ref xHi, ref yLo, ref yHi);

            for (int y = yLo; y <= yHi; y++)
            {
                // 이 줄에서 고리(반지름 _r ~ ro)가 걸칠 수 있는 x 범위. 바깥은 반지름 ro + 1 원, 안쪽 구멍은 반지름 _r - 1 원으로 잡고 한 칸씩 더 여유를 둔다.
                float rowDy = Mathf.Abs(y + 0.5f);
                float outerSq = (ro + 1.0f) * (ro + 1.0f) - rowDy * rowDy;
                if (0.0f >= outerSq) continue;

                float outerHalf = Mathf.Sqrt(outerSq);
                int rowLo = Mathf.Max(xLo, Mathf.FloorToInt(-outerHalf - 0.5f) - 1);
                int rowHi = Mathf.Min(xHi, Mathf.CeilToInt(outerHalf - 0.5f) + 1);

                int holeLo = 1;
                int holeHi = 0;
                float innerR = _r - 1.0f;
                if (innerR > rowDy)
                {
                    float innerHalf = Mathf.Sqrt(innerR * innerR - rowDy * rowDy);
                    holeLo = Mathf.CeilToInt(-innerHalf - 0.5f) + 1;
                    holeHi = Mathf.FloorToInt(innerHalf - 0.5f) - 1;
                }

                for (int x = rowLo; x <= rowHi; x++)
                {
                    // 안쪽 구멍(중심에서 _r - 1보다 가까운 칸)은 건너뛴다
                    if (x >= holeLo && x <= holeHi)
                    {
                        x = holeHi;
                        continue;
                    }

                    float dx = x + 0.5f;
                    float dy = y + 0.5f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d < _r || d >= ro) continue;

                    float u = Mathf.Abs(WrapAngle(Mathf.Atan2(dy, dx) - _ac)) / (_span * 0.5f);
                    if (1.0f < u) continue;
                    if (0.0f < _broken && Hash2(x, y) < _broken) continue;

                    float j = (d - _r) / _th;
                    if (0.72f < u) RunPixel(x, y, in _pal.mid);
                    else if (0.5f <= j || 1 == _th) RunPixel(x, y, in _pal.w);
                    else RunPixel(x, y, in _pal.hi);
                }
            }

            FlushRun();
        }

        // 호(반지름 _r ~ _ro, 중심각 _ac, 반폭 _half)를 감싸는 칸 범위로 훑는 범위를 좁힌다. 각도 0.02rad · 칸 2개 여유를 둔 포함 범위다.
        private static void GetArcScanBounds(float _r, float _ro, float _ac, float _half, ref int _xLo, ref int _xHi, ref int _yLo, ref int _yHi)
        {
            // 반 바퀴 가까이 덮는 호(겹고리)는 좁히지 않는다. 값이 이상할 때(NaN)도 좁히지 않는다.
            if (false == (_half < Mathf.PI - 0.05f)) return;

            float a0 = _ac - _half - 0.02f;
            float a1 = _ac + _half + 0.02f;
            float c0 = Mathf.Cos(a0);
            float c1 = Mathf.Cos(a1);
            float s0 = Mathf.Sin(a0);
            float s1 = Mathf.Sin(a1);

            // 구간 안의 cos · sin 최대 · 최소(구간이 축 방향을 지나면 ±1)
            float cMax = true == ArcSpanContains(a0, a1, 0.0f) ? 1.0f : Mathf.Max(c0, c1);
            float cMin = true == ArcSpanContains(a0, a1, Mathf.PI) ? -1.0f : Mathf.Min(c0, c1);
            float sMax = true == ArcSpanContains(a0, a1, Mathf.PI * 0.5f) ? 1.0f : Mathf.Max(s0, s1);
            float sMin = true == ArcSpanContains(a0, a1, -Mathf.PI * 0.5f) ? -1.0f : Mathf.Min(s0, s1);

            // 칸 중심(x + 0.5, y + 0.5)이 들어갈 수 있는 범위
            float xMax = (0.0f < cMax ? _ro : _r) * cMax;
            float xMin = (0.0f > cMin ? _ro : _r) * cMin;
            float yMax = (0.0f < sMax ? _ro : _r) * sMax;
            float yMin = (0.0f > sMin ? _ro : _r) * sMin;

            // 값이 이상하면(NaN) 비교가 거짓이라 좁히지 않는다
            if (false == (xMin <= xMax && yMin <= yMax)) return;

            _xLo = Mathf.Max(_xLo, Mathf.FloorToInt(xMin - 2.5f));
            _xHi = Mathf.Min(_xHi, Mathf.CeilToInt(xMax + 1.5f));
            _yLo = Mathf.Max(_yLo, Mathf.FloorToInt(yMin - 2.5f));
            _yHi = Mathf.Min(_yHi, Mathf.CeilToInt(yMax + 1.5f));
        }

        // 각도 구간 [_a0, _a1]이 _target + 2πk(k 정수) 방향을 지나는지
        private static bool ArcSpanContains(float _a0, float _a1, float _target)
        {
            float k = Mathf.Ceil((_a0 - _target) / Tau);
            return _target + k * Tau <= _a1;
        }

        private static float WrapAngle(float _a)
        {
            float a = (_a + Mathf.PI) % Tau;
            if (0.0f > a) a += Tau;
            return a - Mathf.PI;
        }

        private static float Hash2(int _x, int _y)
        {
            double h = System.Math.Sin(_x * 127.1 + _y * 311.7) * 43758.5453;
            return (float)(h - System.Math.Floor(h));
        }

        // ───────── 노드 모양 빛(AbilityVisual 안) ─────────

        // 후광: 노드 모양 구멍이 뚫린 부드러운 빛을 가산으로. 마스터 = 청록, 일반 = 노드색. 시안 haloK.
        private void UpdateHalo(float _tq)
        {
            ref ClickRec last = ref clicks[clickCount - 1];
            bool bMaxSprite = false;
            float k;
            Color colorLin;
            if (true == last.bMax)
            {
                float mt = TraitFxShared.Tick(_tq - last.t);
                bMaxSprite = true;
                k = Mathf.Pow(1.0f - Mathf.Clamp01(mt / 0.8f), 1.3f);
                colorLin = palCyan.midLin;
            }
            else
            {
                k = 0.0f;
                colorLin = last.pal.midLin;
                for (int i = 0; i < clickCount; i++)
                {
                    float v = Mathf.Pow(1.0f - Mathf.Clamp01(TraitFxShared.Tick(_tq - clicks[i].t) / 0.35f), 1.3f);
                    if (k < v)
                    {
                        k = v;
                        colorLin = clicks[i].pal.midLin;
                    }
                }
            }

            if (false == bHaloSpriteValid || bMaxSprite != bHaloSpriteMax)
            {
                bHaloSpriteValid = true;
                bHaloSpriteMax = bMaxSprite;
                haloImage.sprite = true == bMaxSprite ? haloSpriteMax : haloSpriteNormal;
                haloImage.rectTransform.sizeDelta = haloImage.sprite.rect.size;
            }

            float weight = true == bMaxSprite ? HaloWeightMax : HaloWeightNormal;
            Color32 color = TraitFxShared.AddColor(colorLin, weight * k);
            if (true == bLastHaloValid && color.r == lastHaloColor.r && color.g == lastHaloColor.g && color.b == lastHaloColor.b && color.a == lastHaloColor.a) return;

            bLastHaloValid = true;
            lastHaloColor = color;
            haloImage.color = color;
        }

        private void UpdateFlashLayers(float _tq)
        {
            ref ClickRec last = ref clicks[clickCount - 1];
            Color colorMain = last.colorLin;
            bool bMax = last.bMax;
            float lt = TraitFxShared.Tick(_tq - last.t);

            // 백열: 일반 1틱 / 최대 2틱, 그 뒤 테두리색으로 식는다
            float whiteEnd = true == bMax ? 2.0f * TickLen : TickLen;
            float a0;
            Color c0;
            float s0;
            if (lt < whiteEnd - 1e-4f)
            {
                a0 = 0.85f;
                c0 = TraitFxShared.White;
                s0 = 1.4f;
            }
            else
            {
                float f = Mathf.Clamp01((lt - whiteEnd) / (true == bMax ? 0.35f : 0.22f));
                a0 = 0.55f * (1.0f - f) * (1.0f - f);
                c0 = TraitFxShared.Mix(colorMain, TraitFxShared.White, 0.25f * (1.0f - f));
                s0 = 0.95f;
            }

            // 프레임 번쩍: 마스터만, 찍는 순간부터 0.5초
            float glintA = 0.0f;
            Color glintC = TraitFxShared.White;
            float gl = true == bMax ? lt : -1.0f;
            const float glDur = 0.5f;
            if (0.0f <= gl && gl <= glDur)
            {
                float inv = 1.0f - gl / glDur;
                glintA = inv * inv;
                glintC = gl < TickLen - 1e-4f ? TraitFxShared.White : TraitFxShared.Mix(colorMain, TraitFxShared.White, 0.6f);
            }

            if (glintA > a0 * WeightFrame) SetFlash(flashFrame, ref lastFrameColor, glintC, 1.0f, glintA);
            else SetFlash(flashFrame, ref lastFrameColor, c0, s0, a0 * WeightFrame);

            SetFlash(flashPicture, ref lastPictureColor, c0, s0, a0 * WeightPicture);
            SetFlash(flashBackground, ref lastBackgroundColor, c0, s0, a0 * WeightBackground);

            // 레벨 배지 번쩍(흰색 1.7)과 백열을 한 장의 덮기로 합친다. 두 번 덮은 결과와 같다.
            float ab = 0.2f > lt ? (0.1f > lt ? 1.0f : 1.0f - (lt - 0.1f) / 0.1f) : 0.0f;
            float aw = a0 * WeightLevel;
            float aLevel = 1.0f - (1.0f - aw) * (1.0f - ab);
            if (0.0001f < aLevel)
            {
                float kw = aw * (1.0f - ab) * s0;
                float kb = ab * 1.7f;
                Color hdr = new Color((c0.r * kw + kb) / aLevel, (c0.g * kw + kb) / aLevel, (c0.b * kw + kb) / aLevel, 1.0f);
                SetFlashHdr(flashLevel, ref lastLevelColor, hdr, aLevel);
            }
            else
            {
                SetFlashHdr(flashLevel, ref lastLevelColor, TraitFxShared.White, 0.0f);
            }
        }

        private static void SetFlash(Image _image, ref Color32 _last, in Color _c, float _s, float _a)
        {
            if (null == _image) return;

            Color32 color = TraitFxShared.OverColor(_c, _s, _a);
            Apply(_image, ref _last, color);
        }

        private static void SetFlashHdr(Image _image, ref Color32 _last, in Color _hdr, float _a)
        {
            if (null == _image) return;

            Color32 color = TraitFxShared.OverColor(_hdr, 1.0f, _a);
            Apply(_image, ref _last, color);
        }

        private static void Apply(Image _image, ref Color32 _last, Color32 _color)
        {
            if (_color.r == _last.r && _color.g == _last.g && _color.b == _last.b && _color.a == _last.a) return;

            _last = _color;
            _image.color = _color;
        }

        // 유니티 라이프사이클 이벤트 함수

        private void Update()
        {
            if (false == bPlaying) return;

            elapsed += Time.unscaledDeltaTime;
            ResolveFresh(elapsed);
            Evaluate(elapsed);
        }

        private void OnDisable()
        {
            // 노드가 꺼지면(뷰포트 밖 등) 재생을 접는다. 다시 켜졌을 때 마지막 장면이 남지 않게 한다.
            if (true == bPlaying) Stop();
        }
    }
}
