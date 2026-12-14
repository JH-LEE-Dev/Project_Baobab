using UnityEngine;
using UnityEngine.UI;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// 부드러운 점(T_TraitSoftDot) 사각형을 한 장의 메쉬로 묶어 그리는 UGUI 그래픽. UI_LootGlowParticles와 같은 호출 순서(BeginQuads → Dot → Commit)를 쓰지만
    /// 위치·반지름이 실수이고 메인 텍스처가 부드러운 점이다. 시안의 glow(cx, cy, r, c, s)와 같은 모양(exp(-2.2 d^2 / r^2), 반지름 1.7r에서 끊김)을 그린다.
    /// 좌표는 이 그래픽의 로컬 좌표(1 단위 = 1 아트 px, y 위쪽 +)다. 머티리얼은 가산(M_UILootGlowAdd)을 쓴다.
    /// 배열은 미리 잡아 재사용하므로 재생 중 힙 할당이 없다.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class UI_TraitSoftQuads : MaskableGraphic
    {
        private const int QuadCapacity = 128;
        private const float ReachScale = 1.7f;   // 텍스처 끝 = 반지름의 1.7배(시안 glow의 d2 <= 2.9)

        private struct SoftQuad
        {
            public float x0;
            public float y0;
            public float x1;
            public float y1;
            public Color32 color;
        }

        //외부 의존성
        [SerializeField] private Texture softTexture;

        //상태 변수
        private SoftQuad[] quads = new SoftQuad[QuadCapacity];
        private int quadCount;
        private int committedCount = -1;

        public override Texture mainTexture
        {
            get { return null != softTexture ? softTexture : s_WhiteTexture; }
        }

        // 퍼블릭 초기화 및 제어 메서드

        public void SetTexture(Texture _texture)
        {
            softTexture = _texture;
            SetMaterialDirty();
        }

        public void BeginQuads()
        {
            quadCount = 0;
        }

        /// <summary>그린 내용을 메쉬에 반영한다. 지난번도 비어 있었고 이번에도 비어 있으면 아무것도 하지 않는다.</summary>
        public void Commit()
        {
            if (0 == quadCount && 0 == committedCount) return;

            committedCount = quadCount;
            SetVerticesDirty();
        }

        public void ClearQuads()
        {
            quadCount = 0;
            Commit();
        }

        /// <summary>부드러운 점 하나. 중심 (_cx, _cy), 시안 반지름 _radius.</summary>
        public void Dot(float _cx, float _cy, float _radius, Color32 _color)
        {
            if (quads.Length <= quadCount) System.Array.Resize(ref quads, quads.Length * 2);

            float h = _radius * ReachScale;
            ref SoftQuad q = ref quads[quadCount];
            q.x0 = _cx - h;
            q.y0 = _cy - h;
            q.x1 = _cx + h;
            q.y1 = _cy + h;
            q.color = _color;
            quadCount++;
        }

        // 일반 비즈니스 로직 및 내부 메서드

        protected override void OnPopulateMesh(VertexHelper _vh)
        {
            _vh.Clear();

            for (int i = 0; i < quadCount; i++)
            {
                ref SoftQuad q = ref quads[i];
                int v = _vh.currentVertCount;
                _vh.AddVert(new Vector3(q.x0, q.y0, 0.0f), q.color, new Vector4(0.0f, 0.0f, 0.0f, 0.0f));
                _vh.AddVert(new Vector3(q.x0, q.y1, 0.0f), q.color, new Vector4(0.0f, 1.0f, 0.0f, 0.0f));
                _vh.AddVert(new Vector3(q.x1, q.y1, 0.0f), q.color, new Vector4(1.0f, 1.0f, 0.0f, 0.0f));
                _vh.AddVert(new Vector3(q.x1, q.y0, 0.0f), q.color, new Vector4(1.0f, 0.0f, 0.0f, 0.0f));
                _vh.AddTriangle(v, v + 1, v + 2);
                _vh.AddTriangle(v, v + 2, v + 3);
            }
        }

        // 유니티 라이프사이클 이벤트 함수

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
        }
    }
}
