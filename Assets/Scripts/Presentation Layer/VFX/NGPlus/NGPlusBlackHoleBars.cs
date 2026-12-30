using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Sprites;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// [새 게임+ 전용] 떠 있던 체력바의 모습 한 장. NGPlusExecuteMark가 체력바를 치우기 직전에 채우고, 블랙홀 연출이 그대로 베껴 빨아들인다.
    /// 층은 화면에 겹친 순서다(배열은 부르는 쪽이 돌려 쓴다).
    /// </summary>
    public sealed class NGPlusBarPicture
    {
        /// <summary>한 체력바의 층 수(셰이더 NGPlusBlackHoleBar의 LAYERS와 같아야 한다).</summary>
        public const int LayerCount = 7;

        public readonly Sprite[] sprites = new Sprite[LayerCount];
        public readonly Color[] tints = new Color[LayerCount];
        public readonly Vector2[] centers = new Vector2[LayerCount]; // 월드
        public readonly Vector2[] sizes = new Vector2[LayerCount];   // 월드
        // x 채운 비율, y 1이면 처형 표시를 얹는 층
        public readonly Vector4[] fills = new Vector4[LayerCount];
        public Vector2 center; // 월드
        public float value;    // 남은 체력(0 ~ 1)
        public float limit;    // 처형 기준(0 ~ 1). 0이면 표시 없음
        public Color markColor;
    }

    /// <summary>
    /// [새 게임+ 전용] 블랙홀(VFX_NGPlusBlackHole)이 삼킨 나무의 체력바가 함께 빨려 드는 연출.
    /// 나무에 붙은 채 같은 순간에 뽑혀 같은 빠르기로 떨어지고, 떨어질수록 테두리가 녹고 가장자리가 결대로 뜯기며 뭉개져 늘어난다.
    /// 그림은 NGPlusBlackHoleBar 셰이더가 그린다. 본편 체력바는 읽기만 한다.
    /// </summary>
    internal sealed class NGPlusBlackHoleBars
    {
        private const float PixelsPerUnit = 32f;
        private const int DropCount = 12;
        // 나무보다 덜 늘어나게 하는 낙하 지수(셰이더의 BAR_POWER와 같아야 한다). 가운데는 나무와 같은 자리로 떨어진다.
        private const float BarPower = 1.7f;
        // 버티는 동안 블랙홀 쪽이 먼저 끌려가는 거리(px)와 물렁하게 출렁이는 폭(px)
        private const float PullPixels = 5f;
        private const float WobblePixels = 1.4f;
        // 막 떠오르던 체력바도 이 시간(초) 안에 또렷해진다
        private const float AppearTime = 0.06f;

        private static readonly int[] TexIDs =
        {
            Shader.PropertyToID("_Tex0"), Shader.PropertyToID("_Tex1"), Shader.PropertyToID("_Tex2"), Shader.PropertyToID("_Tex3"),
            Shader.PropertyToID("_Tex4"), Shader.PropertyToID("_Tex5"), Shader.PropertyToID("_Tex6"),
        };
        private static readonly int LayerRectID = Shader.PropertyToID("_LayerRect");
        private static readonly int LayerUVID = Shader.PropertyToID("_LayerUV");
        private static readonly int LayerTintID = Shader.PropertyToID("_LayerTint");
        private static readonly int LayerFillID = Shader.PropertyToID("_LayerFill");
        private static readonly int MarkID = Shader.PropertyToID("_Mark");
        private static readonly int MarkColorID = Shader.PropertyToID("_MarkColor");
        private static readonly int ColHotID = Shader.PropertyToID("_ColHot");
        private static readonly int HoleID = Shader.PropertyToID("_Hole");
        private static readonly int BarID = Shader.PropertyToID("_Bar");
        private static readonly int FallID = Shader.PropertyToID("_Fall");
        private static readonly int BendID = Shader.PropertyToID("_Bend");
        private static readonly int ClockID = Shader.PropertyToID("_Clock");
        private static readonly int BoxID = Shader.PropertyToID("_Box");

        private sealed class Bar
        {
            public MeshRenderer renderer;
            public readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
            public bool bActive;
            public float start;
            public float holdTime;
            public float fallTime;
            public float seed;
            public float value;
            public float alpha;
            public Vector2 centerPx;
            public Vector2 treePx;
            public float lean; // 나무가 휘며 체력바 높이에서 옆으로 옮겨 가는 거리(px)
        }

        private readonly List<Bar> bars = new List<Bar>(16);
        private readonly Vector4[] rects = new Vector4[NGPlusBarPicture.LayerCount];
        private readonly Vector4[] uvs = new Vector4[NGPlusBarPicture.LayerCount];
        private readonly Vector4[] tints = new Vector4[NGPlusBarPicture.LayerCount];
        private Material material;

        public bool IsReady => null != material;
        /// <summary>메쉬의 방울 수(드라이버가 체력바 쿼드 하나 뒤에 이만큼 붙인다).</summary>
        public static int Drops => DropCount;

        public void SetMaterial(Material _material)
        {
            material = _material;
            for (int i = 0; i < bars.Count; i++) bars[i].renderer.sharedMaterial = _material;
        }

        /// <summary>쉬는 렌더러가 없으면 false. 그때는 Add로 하나 넘긴 뒤 다시 부른다.</summary>
        public bool HasIdle()
        {
            for (int i = 0; i < bars.Count; i++)
            {
                if (false == bars[i].bActive) return true;
            }
            return false;
        }

        public void Add(MeshRenderer _renderer)
        {
            _renderer.sharedMaterial = material;
            bars.Add(new Bar { renderer = _renderer });
        }

        /// <param name="_treePx">나무 밑동(px).</param>
        /// <param name="_treeLean">나무 꼭대기가 휘는 거리(px)와 그 높이(px).</param>
        /// <param name="_holdTime">나무가 뽑히기까지의 시간(초).</param>
        /// <param name="_fallTime">나무가 빨려 드는 시간(초).</param>
        public void Play(NGPlusBarPicture _picture, Vector2 _mouth, float _blackRadius, Color _hot, Vector2 _treePx, Vector2 _treeLean, float _holdTime, float _fallTime, float _seed, float _now)
        {
            Bar bar = null;
            for (int i = 0; i < bars.Count && null == bar; i++)
            {
                if (false == bars[i].bActive) bar = bars[i];
            }
            if (null == bar) return;

            bar.bActive = true;
            bar.start = _now;
            bar.seed = _seed;
            bar.value = Mathf.Clamp01(_picture.value);
            bar.centerPx = new Vector2(Mathf.Round(_picture.center.x * PixelsPerUnit), Mathf.Round(_picture.center.y * PixelsPerUnit));
            bar.treePx = _treePx;
            float up = Mathf.Clamp01((bar.centerPx.y - _treePx.y) / _treeLean.y);
            bar.lean = _treeLean.x * up * up;
            bar.holdTime = _holdTime;
            bar.fallTime = _fallTime;

            float alpha = 0f;
            MaterialPropertyBlock block = bar.block;
            block.Clear();
            for (int i = 0; i < NGPlusBarPicture.LayerCount; i++)
            {
                Sprite sprite = _picture.sprites[i];
                Color tint = _picture.tints[i];
                block.SetTexture(TexIDs[i], null != sprite ? sprite.texture : Texture2D.blackTexture);
                Vector2 size = _picture.sizes[i] * PixelsPerUnit;
                size = new Vector2(Mathf.Max(1f, Mathf.Round(size.x)), Mathf.Max(1f, Mathf.Round(size.y)));
                Vector2 min = (_picture.centers[i] - _picture.center) * PixelsPerUnit - size * 0.5f;
                rects[i] = new Vector4(Mathf.Round(min.x), Mathf.Round(min.y), size.x, size.y);
                Vector4 uv = null != sprite ? DataUtility.GetOuterUV(sprite) : Vector4.zero;
                uvs[i] = new Vector4(uv.x, uv.y, uv.z - uv.x, uv.w - uv.y);
                tint.a = null != sprite ? tint.a : 0f;
                tints[i] = tint.linear;
                alpha = Mathf.Max(alpha, tint.a);
            }
            if (alpha <= 0.01f)
            {
                End(bar);
                return;
            }

            // 떠오르던 정도는 전체 투명도로 따로 넘긴다
            bar.alpha = alpha;
            for (int i = 0; i < tints.Length; i++) tints[i].w /= alpha;
            float width = rects[0].z;
            block.SetVectorArray(LayerRectID, rects);
            block.SetVectorArray(LayerUVID, uvs);
            block.SetVectorArray(LayerTintID, tints);
            block.SetVectorArray(LayerFillID, _picture.fills);
            block.SetVector(MarkID, _picture.limit > 0f ? new Vector4(Mathf.Max(2f, Mathf.Round(width * Mathf.Clamp01(_picture.limit))), width * bar.value, 0f, 0f) : Vector4.zero);
            block.SetVector(MarkColorID, _picture.markColor.linear);
            block.SetVector(ColHotID, _hot.linear);

            Vector2 lo = Vector2.Min(bar.centerPx, _mouth) - Vector2.one * 36f;
            Vector2 hi = Vector2.Max(bar.centerPx, _mouth) + Vector2.one * 36f;
            block.SetVector(BoxID, new Vector4(lo.x, lo.y, hi.x, hi.y));
            bar.renderer.bounds = new Bounds((lo + hi) * (0.5f / PixelsPerUnit), new Vector3((hi.x - lo.x) / PixelsPerUnit, (hi.y - lo.y) / PixelsPerUnit, 10f));
            Draw(bar, _now, _mouth, _blackRadius);
            bar.renderer.enabled = true;
        }

        public void Draw(float _now, Vector2 _mouth, float _blackRadius)
        {
            for (int i = 0; i < bars.Count; i++)
            {
                if (bars[i].bActive) Draw(bars[i], _now, _mouth, _blackRadius);
            }
        }

        private static void Draw(Bar _bar, float _now, Vector2 _mouth, float _blackRadius)
        {
            float age = _now - _bar.start;
            float fall = Mathf.Clamp01((age - _bar.holdTime) / _bar.fallTime);
            if (fall >= 1f)
            {
                End(_bar);
                return;
            }

            // 바 가운데가 나무와 같은 낙하 법칙(VFX_NGPlusBlackHole.DrawMeal)으로 떨어지게 하고, 바 안에서만 덜 늘어나는 지수로 옮긴다
            Vector2 away = _bar.centerPx - _mouth;
            float distance = Mathf.Max(away.magnitude, 1f);
            float reach = Mathf.Max(Vector2.Distance(_bar.treePx, _mouth) + VFX_NGPlusBlackHole.TreeReach, distance + 24f);
            float gone = Mathf.Pow(reach / distance, VFX_NGPlusBlackHole.FallPower) * Mathf.Pow(fall, VFX_NGPlusBlackHole.FallEase);
            if (gone < 1f) gone = 1f - Mathf.Pow(1f - gone, BarPower / VFX_NGPlusBlackHole.FallPower);
            Vector2 axis = away.sqrMagnitude > 1f ? away / distance : Vector2.up;

            float hold = Mathf.Clamp01(age / _bar.holdTime);
            float soft = hold * hold;

            MaterialPropertyBlock block = _bar.block;
            block.SetVector(HoleID, new Vector4(_mouth.x, _mouth.y, _blackRadius, soft));
            block.SetVector(BarID, new Vector4(_bar.centerPx.x, _bar.centerPx.y, axis.x, axis.y));
            block.SetVector(FallID, new Vector4(Mathf.Pow(distance, BarPower) * gone, Mathf.Lerp(_bar.alpha, 1f, age / AppearTime), 0f, _bar.seed));
            block.SetVector(BendID, new Vector4(_bar.lean * soft, PullPixels * soft, WobblePixels * soft, age * 13f));
            block.SetVector(ClockID, new Vector4(age, _bar.holdTime, _bar.fallTime, _bar.value));
            _bar.renderer.SetPropertyBlock(block);
        }

        public void Clear()
        {
            for (int i = 0; i < bars.Count; i++) End(bars[i]);
        }

        private static void End(Bar _bar)
        {
            _bar.bActive = false;
            _bar.renderer.enabled = false;
        }
    }
}
