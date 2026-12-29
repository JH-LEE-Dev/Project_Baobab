using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// [새 게임+ 전용] 공중 이펙트(블랙홀)보다 앞에 선 나무와 캐릭터의 윤곽을 찍어, 이펙트가 그 자리를 비켜 그려지게 한다. 이펙트가 그 뒤에 떠 있는 것처럼 앞뒤가 읽힌다.
    ///
    /// 블랙홀은 뒤의 화면을 휘어 보이므로 나무·캐릭터(Objects 층)가 다 그려진 뒤인 FlyingItem 층에 있어야 한다. 그대로 두면 앞에 선 것까지 모두 덮는다.
    /// 앞에 선 것을 이펙트 위에 다시 그리면 반투명해진 나무가 두 번 겹쳐 진해지고, 그 앞에 떨어진 원목까지 덮는다. 그래서 색은 그리지 않고 스텐실에 윤곽만 찍는다
    /// (NGPlusFrontMask.shader). 이펙트가 비켜 간 자리에는 원래 화면이 그대로 남는다. 원래 렌더러는 읽기만 한다. 찍은 윤곽은 이펙트 바로 뒤에 화면 전체에서 지운다.
    ///
    /// 자리는 카메라가 그리기 직전에 맞춘다(지진·도끼군무처럼 그리는 동안에만 나무를 옮기는 연출이 먼저 옮긴 뒤다).
    /// </summary>
    public sealed class NGPlusFrontMask
    {
        private const string SortingLayerName = "FlyingItem";
        private static readonly int PixelSnapID = Shader.PropertyToID("_PixelSnap");
        private static readonly int EnableWindSwayID = Shader.PropertyToID("_EnableWindSway");
        private static readonly int FillID = Shader.PropertyToID("_Fill");
        private static readonly int StencilRefID = Shader.PropertyToID("_StencilRef");

        private struct Copy
        {
            public SpriteRenderer renderer;
            public Transform transform;
        }

        private readonly List<SpriteRenderer> sources = new List<SpriteRenderer>(32);
        private readonly List<Copy> copies = new List<Copy>(32);
        // 원본 재질마다 흔들림 값을 옮겨 담은 윤곽 재질
        private readonly Dictionary<Material, Material> materials = new Dictionary<Material, Material>(8);
        private readonly int sortingOrder;
        private readonly int clearSortingOrder;
        private Material template;
        private Sprite quad;
        // 이펙트를 그린 뒤 윤곽을 지우는 판과 그 재질
        private SpriteRenderer eraser;
        private Material eraserMaterial;
        private MaterialPropertyBlock block;
        private GameObject root;
        private int shown;
        private bool bSubscribed;

        /// <summary>_sortingOrder: 비켜 그릴 이펙트보다 작은 FlyingItem 층 순서. _clearSortingOrder: 그 이펙트보다 큰 순서(윤곽을 지운다).</summary>
        public NGPlusFrontMask(int _sortingOrder, int _clearSortingOrder)
        {
            sortingOrder = _sortingOrder;
            clearSortingOrder = _clearSortingOrder;
        }

        /// <summary>윤곽 재질(NGPlusFrontMask 셰이더)과 지우는 판의 바탕(1유닛 정사각). 하나라도 없으면 아무것도 찍지 않는다.</summary>
        public void SetMaterial(Material _material, Sprite _quad)
        {
            if (null == _quad) _material = null;
            if (template == _material) return;

            Dispose();
            template = _material;
            quad = _quad;
        }

        /// <summary>이번 프레임에 앞에 선 것을 새로 고르기 시작한다. 고른 다음 Show를 부른다.</summary>
        public void Begin()
        {
            sources.Clear();
        }

        /// <summary>이 렌더러들의 윤곽을 찍는다. 꺼져 있거나 그림이 없는 것은 건너뛴다.</summary>
        public void Add(List<SpriteRenderer> _renderers)
        {
            if (null == template) return;

            for (int i = 0; i < _renderers.Count; i++)
            {
                SpriteRenderer renderer = _renderers[i];
                if (null == renderer || false == renderer.enabled || true == renderer.forceRenderingOff || null == renderer.sprite || false == renderer.gameObject.activeInHierarchy) continue;

                sources.Add(renderer);
            }
        }

        /// <summary>윤곽을 찍고 지울 수 있는지(재질이 있는지).</summary>
        public bool IsReady => null != template;

        /// <summary>고른 것만 남기고 나머지 윤곽은 숨긴다. 이펙트 쪽에서 같은 순서에 직접 찍는 윤곽이 있으면 _bOthers를 켠다(고른 것이 없어도 지우는 판을 켠다).</summary>
        public void Show(bool _bOthers = false)
        {
            if (true == _bOthers) EnsureRoot();
            while (copies.Count < sources.Count) copies.Add(Create());
            for (int i = 0; i < copies.Count && (i < sources.Count || i < shown); i++)
            {
                bool bShow = i < sources.Count;
                if (copies[i].renderer.enabled != bShow) copies[i].renderer.enabled = bShow;
            }
            shown = sources.Count;
            bool bAny = 0 < shown || _bOthers;
            if (null != eraser && eraser.enabled != bAny) eraser.enabled = bAny;
            Subscribe(bAny);
        }

        /// <summary>모두 숨긴다.</summary>
        public void Hide()
        {
            sources.Clear();
            if (null != root) Show();
            else Subscribe(false);
        }

        public void Dispose()
        {
            Subscribe(false);
            sources.Clear();
            copies.Clear();
            shown = 0;
            foreach (Material material in materials.Values)
            {
                if (null != material) UnityEngine.Object.Destroy(material);
            }
            materials.Clear();
            if (null != eraserMaterial) UnityEngine.Object.Destroy(eraserMaterial);
            eraserMaterial = null;
            eraser = null;
            if (null != root) UnityEngine.Object.Destroy(root);
            root = null;
        }

        private void EnsureRoot()
        {
            if (null != root) return;

            root = new GameObject("[NGPlus] FrontMask");
            eraserMaterial = new Material(template) { name = "NGPlusFrontMask Eraser", hideFlags = HideFlags.HideAndDontSave };
            eraserMaterial.SetFloat(FillID, 1f);
            eraserMaterial.SetFloat(StencilRefID, 0f);
            eraser = CreateRenderer("Eraser", clearSortingOrder);
            eraser.sprite = quad;
            eraser.sharedMaterial = eraserMaterial;
        }

        private Copy Create()
        {
            EnsureRoot();
            SpriteRenderer renderer = CreateRenderer("Mask", sortingOrder);
            return new Copy { renderer = renderer, transform = renderer.transform };
        }

        private SpriteRenderer CreateRenderer(string _name, int _order)
        {
            GameObject child = new GameObject(_name);
            child.transform.SetParent(root.transform, false);
            SpriteRenderer renderer = child.AddComponent<SpriteRenderer>();
            renderer.sortingLayerName = SortingLayerName;
            renderer.sortingOrder = _order;
            renderer.enabled = false;
            return renderer;
        }

        private Material MaterialFor(Material _source)
        {
            if (null == _source) return template;
            if (true == materials.TryGetValue(_source, out Material material) && null != material) return material;

            material = new Material(template) { name = "NGPlusFrontMask", hideFlags = HideFlags.HideAndDontSave };
            // 흔들림 값이 있는 재질은 나무 셰이더다. 나무 셰이더만 픽셀 맞춤을 한다.
            if (true == _source.HasProperty(EnableWindSwayID))
            {
                material.CopyMatchingPropertiesFromMaterial(_source);
                material.SetFloat(PixelSnapID, 1f);
            }
            materials[_source] = material;
            return material;
        }

        private void Subscribe(bool _bOn)
        {
            if (_bOn == bSubscribed) return;

            bSubscribed = _bOn;
            if (true == _bOn) RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            else RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
        }

        private void OnBeginCamera(ScriptableRenderContext _context, Camera _camera)
        {
            if (null != eraser)
            {
                // 화면보다 넉넉하게
                Vector3 center = _camera.transform.position;
                float height = _camera.orthographicSize * 2.5f;
                eraser.transform.position = new Vector3(center.x, center.y, 0f);
                eraser.transform.localScale = new Vector3(height * Mathf.Max(1f, _camera.aspect), height, 1f);
            }

            block ??= new MaterialPropertyBlock();
            for (int i = 0; i < shown; i++)
            {
                SpriteRenderer from = sources[i];
                SpriteRenderer to = copies[i].renderer;
                if (null == from || null == to)
                {
                    if (null != to) to.enabled = false;
                    continue;
                }

                Transform source = from.transform;
                copies[i].transform.SetPositionAndRotation(source.position, source.rotation);
                copies[i].transform.localScale = source.lossyScale;
                to.sprite = from.sprite;
                to.color = from.color;
                to.flipX = from.flipX;
                to.flipY = from.flipY;
                to.sharedMaterial = MaterialFor(from.sharedMaterial);
                to.renderingLayerMask = from.renderingLayerMask;
                to.gameObject.layer = from.gameObject.layer;
                if (true == from.HasPropertyBlock())
                {
                    from.GetPropertyBlock(block);
                    to.SetPropertyBlock(block);
                }
                else if (true == to.HasPropertyBlock()) to.SetPropertyBlock(null);
            }
        }
    }
}
