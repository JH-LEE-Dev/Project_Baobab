using UnityEngine;
using UnityEngine.UI;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// ① 노드 찍힘 임팩트. 특성을 찍은 순간 노드 위에서 0.9초(최대 레벨 1.0초) 동안 재생된다. 타임라인은 시안 drawImpact 그대로다.
    /// - 후광: 노드 모양 구멍이 뚫린 부드러운 빛(T_TraitNodeHalo_Impact/Max)을 가산으로. 연속 시간.
    /// - 백열·식음·레벨 배지 번쩍: 노드 그림(프레임·배경·아이콘)의 스프라이트를 복사한 덮기 이미지의 색·알파. 레벨 배지는 밝은 픽셀만 남긴 마스크 스프라이트(빌더가 굽는다)로 덮는다. 30fps 틱이 바뀔 때만.
    /// - 모서리 반짝·조각: UI_LootGlowParticles 픽셀. 30fps 틱이 바뀔 때만.
    /// 모두 AbilityVisual 맨 뒤쪽(노드 그림 위)에 놓인 TentUI 캔버스의 일반 그래픽이다. 자식 Canvas가 없어 툴팁·커서·원형 공개 스텐실이 그대로 적용된다.
    /// 노드마다 하나이고 같은 노드를 다시 찍으면 처음부터 다시 재생한다. 재생 중 힙 할당이 없다.
    /// </summary>
    public class UI_TraitNodeImpactFx : MonoBehaviour
    {
        private const float NormalDuration = 0.9f;
        private const float MaxDuration = 1.0f;
        private const float HaloWeightNormal = 0.84f;
        private const float HaloWeightMax = 1.26f;
        private const float WeightFrame = 1.0f;
        private const float WeightLevel = 1.0f;
        private const float WeightPicture = 0.6f;
        private const float WeightBackground = 0.25f;
        private const int FragmentNormal = 10;
        private const int FragmentMax = 16;

        private static uint playCounter;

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

        //상태 변수
        private bool bPlaying;
        private bool bMax;
        private float elapsed;
        private uint seed;
        private Color colorMain;
        private Color colorHi;
        private float lastTick = -1.0f;
        private Color32 lastHaloColor;
        private bool bLastHaloValid;
        private Color32 lastFrameColor;
        private Color32 lastBackgroundColor;
        private Color32 lastPictureColor;
        private Color32 lastLevelColor;

        public bool IsPlaying => bPlaying;

        // 퍼블릭 초기화 및 제어 메서드

        /// <summary>_frameColor = 승인 직후 노드 프레임색(UI 색). _bMax = 최대 레벨에 도달한 찍기.</summary>
        public void Play(Color _frameColor, bool _bMax)
        {
            bMax = _bMax;
            // 최대 레벨도 일반 찍기와 같이 노드 프레임색 기반(v1.6). 최대 레벨의 차별점은 큰 후광·긴 시간·백열 2틱·조각 수·거리다.
            colorMain = TraitFxShared.FromFrame(_frameColor);
            colorHi = TraitFxShared.Mix(colorMain, TraitFxShared.White, 0.6f);
            seed = unchecked(++playCounter * 7919u + 12345u);
            elapsed = 0.0f;
            lastTick = -1.0f;
            bLastHaloValid = false;
            bPlaying = true;

            haloImage.gameObject.SetActive(true);
            particles.gameObject.SetActive(true);
            haloImage.sprite = true == _bMax ? haloSpriteMax : haloSpriteNormal;
            haloImage.rectTransform.sizeDelta = haloImage.sprite.rect.size;
            CopySource(flashBackground, sourceBackground);
            CopySource(flashPicture, sourcePicture);
            CopySource(flashFrame, sourceFrame);
            CopyLevel(flashLevel, sourceLevel);

            Evaluate(0.0f);
        }

        public void Stop()
        {
            bPlaying = false;
            haloImage.gameObject.SetActive(false);
            particles.ClearQuads();
            particles.gameObject.SetActive(false);
            flashBackground.enabled = false;
            flashPicture.enabled = false;
            flashFrame.enabled = false;
            flashLevel.enabled = false;
        }

        /// <summary>경과 시간 _t(초)의 모습을 그린다. Update가 매 프레임 부르고, 검수 하네스도 직접 부른다.</summary>
        public void Evaluate(float _t)
        {
            float duration = true == bMax ? MaxDuration : NormalDuration;
            if (duration < _t)
            {
                Stop();
                return;
            }

            UpdateHalo(_t);

            float tq = TraitFxShared.Tick(_t);
            if (tq == lastTick) return;

            lastTick = tq;
            UpdateFlashLayers(tq);
            UpdateParticles(tq);
        }

        // 일반 비즈니스 로직 및 내부 메서드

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

        private void UpdateHalo(float _t)
        {
            float haloDur = true == bMax ? 0.6f : 0.42f;
            float hk = Mathf.Clamp01(1.0f - _t / haloDur);
            float weight = true == bMax ? HaloWeightMax : HaloWeightNormal;
            Color32 color = TraitFxShared.AddColor(colorMain, weight * hk * hk);
            if (true == bLastHaloValid && color.r == lastHaloColor.r && color.g == lastHaloColor.g && color.b == lastHaloColor.b && color.a == lastHaloColor.a) return;

            bLastHaloValid = true;
            lastHaloColor = color;
            haloImage.color = color;
        }

        private void UpdateFlashLayers(float _tq)
        {
            // 백열: 일반 1틱 / 최대 2틱, 그 뒤 테두리색으로 식는다
            float whiteEnd = true == bMax ? 2.0f * TraitFxShared.TickLength : TraitFxShared.TickLength;
            float a0;
            Color c0;
            float s0;
            if (_tq < whiteEnd - 1e-4f)
            {
                a0 = 0.85f;
                c0 = TraitFxShared.White;
                s0 = 1.4f;
            }
            else
            {
                float f = Mathf.Clamp01((_tq - whiteEnd) / (true == bMax ? 0.35f : 0.22f));
                a0 = 0.55f * (1.0f - f) * (1.0f - f);
                c0 = TraitFxShared.Mix(colorMain, TraitFxShared.White, 0.25f * (1.0f - f));
                s0 = 0.95f;
            }

            SetFlash(flashFrame, ref lastFrameColor, c0, s0, a0 * WeightFrame);
            SetFlash(flashPicture, ref lastPictureColor, c0, s0, a0 * WeightPicture);
            SetFlash(flashBackground, ref lastBackgroundColor, c0, s0, a0 * WeightBackground);

            // 레벨 배지 번쩍(흰색 1.7)과 백열을 한 장의 덮기로 합친다. 두 번 덮은 결과와 같다.
            float ab = 0.2f > _tq ? (0.1f > _tq ? 1.0f : 1.0f - (_tq - 0.1f) / 0.1f) : 0.0f;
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

        private void UpdateParticles(float _tq)
        {
            particles.BeginQuads();

            // 모서리 반짝: 노드 네 모서리 바깥
            float ce = TraitFxShared.EaseOutCubic(_tq / 0.2f);
            int ck = 0.1f > _tq ? TraitFxShared.KindPlus5 : (0.17f > _tq ? TraitFxShared.KindPlus : (0.23f > _tq ? TraitFxShared.KindDot : -1));
            if (0 <= ck)
            {
                float d = 17.0f + 4.0f * ce;
                Color32 hiColor = TraitFxShared.PixColor(colorHi, 2.0f);
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sx = -1; sx <= 1; sx += 2)
                    {
                        int ox = TraitFxShared.Round(-0.5f + sx * d);
                        int oy = TraitFxShared.Round(-0.5f + sy * d);
                        TraitFxShared.DrawShape(particles, ck, ox, -oy - 1, hiColor);
                    }
                }
            }

            // 조각
            TraitRng rng = new TraitRng(seed ^ 0xA5A5u);
            int count = true == bMax ? FragmentMax : FragmentNormal;
            for (int i = 0; i < count; i++)
            {
                int side = Mathf.FloorToInt(rng.Next() * 4.0f);
                float along = rng.Next() * 2.0f - 1.0f;
                float px;
                float py;
                float nx;
                float ny;
                if (0 == side) { px = along * 16.0f; py = -16.0f; nx = 0.0f; ny = -1.0f; }
                else if (1 == side) { px = along * 16.0f; py = 16.0f; nx = 0.0f; ny = 1.0f; }
                else if (2 == side) { px = -16.0f; py = along * 16.0f; nx = -1.0f; ny = 0.0f; }
                else { px = 16.0f; py = along * 16.0f; nx = 1.0f; ny = 0.0f; }

                float ang = Mathf.Atan2(ny, nx) + (rng.Next() - 0.5f) * 1.3f;
                float dist = Mathf.Lerp(10.0f, true == bMax ? 26.0f : 22.0f, rng.Next());
                float life = Mathf.Lerp(0.28f, true == bMax ? 0.55f : 0.42f, rng.Next());
                float delay = rng.Next() * 0.03f;
                float tone = rng.Next();
                bool bDiamond = rng.Next() < 0.5f;

                float lt = _tq - delay;
                if (0.0f > lt || lt > life) continue;

                Color c;
                float s;
                if (0.35f > tone) { c = colorHi; s = 1.7f; }
                else if (0.8f > tone) { c = colorMain; s = 1.35f; }
                else { c = TraitFxShared.Mix(colorMain, TraitFxShared.Black, 0.35f); s = 1.0f; }

                float k = TraitFxShared.EaseOutQuart(lt / life);
                float u = lt / life;
                int kind = TraitFxShared.SeqPick(true == bDiamond ? TraitFxShared.SeqDiamond : TraitFxShared.SeqPlain, u);
                int ox = TraitFxShared.Round(px + Mathf.Cos(ang) * dist * k);
                int oy = TraitFxShared.Round(py + Mathf.Sin(ang) * dist * k + 3.0f * u * u);
                TraitFxShared.DrawShape(particles, kind, ox, -oy - 1, TraitFxShared.PixColor(c, s));
            }

            particles.Commit();
        }

        // 유니티 라이프사이클 이벤트 함수

        private void Update()
        {
            if (false == bPlaying) return;

            elapsed += Time.unscaledDeltaTime;
            Evaluate(elapsed);
        }

        private void OnDisable()
        {
            // 노드가 꺼지면(뷰포트 밖 등) 재생을 접는다. 다시 켜졌을 때 마지막 장면이 남지 않게 한다.
            if (true == bPlaying) Stop();
        }
    }
}
