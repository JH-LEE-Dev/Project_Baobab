using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// 희귀 노드 장식(후광 · 부드러운 빛 · 픽셀 입자)을 화면 전체에서 한 장의 메쉬·한 개의 머티리얼(M_UITraitFxCombined)로 모아 그리는 공유 그래픽.
    /// 노드마다 장식 그래픽을 따로 두면 장식이 이웃 노드와 겹쳐 UGUI가 노드 사이를 배칭하지 못한다(노드당 머티리얼 전환 약 6회). 이 층 두 장(뒤 층 / 앞 층)이 대신 그린다.
    /// - 정점마다 모드를 고른다. 모드는 uv0.x에 정수 오프셋(모드 x 2)으로 싣는다(셰이더 채널 추가 없음).
    ///   0 = 픽셀 입자(UIPixelGlow와 같은 결과), 1 = 부드러운 가산 빛(UIGlow 가산과 같은 결과), 2 = 희귀 후광(v1.1의 UITraitRareHalo와 같은 F4 색 흐름)
    /// - 정점 색 규약: 0 · 1은 감마 rgb + 알파 = 세기 / 2.5(기존과 같음). 2는 rgb.r = 노드 위상(0~1), 알파 = 노드 흐림(CanvasGroup)
    /// - 좌표는 이 그래픽의 로컬 좌표(1 단위 = 1 아트 px, y 위쪽 +)이고, 노드 중심 오프셋은 SetOrigin으로 더해진다.
    /// 정점 배열은 미리 잡아 두고 모자랄 때만 두 배로 늘린다(유일한 할당). 메쉬는 VertexHelper 없이 직접 채운다(UpdateGeometry 재정의).
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class UI_TraitRareLayer : MaskableGraphic
    {
        public const int MaxVertexCount = 64000;

        private const int InitialVertexCount = 1024;
        private const float SoftReachScale = 1.7f;   // 텍스처 끝 = 반지름의 1.7배(시안 glow의 d2 <= 2.9)
        private const float ModeStep = 2.0f;
        private const float PixelUv = 0.25f;

        private static readonly ProfilerMarker geometryMarker = new ProfilerMarker("TraitRareLayer.UpdateGeometry");

        //외부 의존성
        [SerializeField] private Texture atlasTexture;
        [SerializeField] private Vector4 softUv;     // 아틀라스 안 부드러운 점 영역 (u0, v0, u1, v1)
        [SerializeField] private Vector4 haloUv;     // 아틀라스 안 희귀 후광 영역 (u0, v0, u1, v1)
        [SerializeField] private Vector2 haloSize;   // 후광 텍스처 크기(px = 아트 px)

        //내부 의존성
        private Mesh layerMesh;

        //상태 변수
        private Vector3[] positions = new Vector3[InitialVertexCount];
        private Color32[] colors = new Color32[InitialVertexCount];
        private Vector2[] uvs = new Vector2[InitialVertexCount];
        private int[] indices = new int[InitialVertexCount / 4 * 6];
        private int vertexCount;
        private int committedCount = -1;
        private float originX;
        private float originY;

        public override Texture mainTexture
        {
            get { return null != atlasTexture ? atlasTexture : s_WhiteTexture; }
        }

        public int VertexCount => vertexCount;

        /// <summary>쿼드 _quadCount장을 더 넣을 자리가 남았는지</summary>
        public bool HasRoom(int _quadCount)
        {
            return vertexCount + _quadCount * 4 <= MaxVertexCount;
        }

        // 퍼블릭 초기화 및 제어 메서드

        public void SetAtlas(Texture _atlas, in Vector4 _softUv, in Vector4 _haloUv, in Vector2 _haloSize)
        {
            atlasTexture = _atlas;
            softUv = _softUv;
            haloUv = _haloUv;
            haloSize = _haloSize;
            SetMaterialDirty();
        }

        /// <summary>정점 배열을 최소 _quadCount장 크기로 미리 늘린다(모자라면 두 배씩).</summary>
        public void Reserve(int _quadCount)
        {
            int need = Mathf.Min(MaxVertexCount, _quadCount * 4);
            while (positions.Length < need) Grow();
        }

        public void Begin()
        {
            vertexCount = 0;
        }

        /// <summary>노드 중심(이 그래픽 로컬 좌표). 이후 그리는 모든 도형에 더해진다.</summary>
        public void SetOrigin(float _x, float _y)
        {
            originX = _x;
            originY = _y;
        }

        /// <summary>그린 내용을 메쉬에 반영하도록 표시한다. 지난번도 비어 있었고 이번에도 비어 있으면 아무것도 하지 않는다.</summary>
        public void Commit()
        {
            if (0 == vertexCount && 0 == committedCount) return;

            committedCount = vertexCount;
            // 빈 층이 되면서 CanvasRenderer의 머티리얼 목록이 비워졌을 수 있다(외부 Clear 등). 그릴 것이 생기면 머티리얼을 다시 올린다.
            if (0 < vertexCount && 0 == canvasRenderer.materialCount) SetMaterialDirty();
            SetVerticesDirty();
        }

        public void Clear()
        {
            vertexCount = 0;
            Commit();
        }

        /// <summary>모드 0: 정수 칸 [_x0, _x1) x [_y0, _y1) 픽셀. 색은 TraitFxShared.PixColor.</summary>
        public void Pixel(int _x0, int _y0, int _x1, int _y1, Color32 _color)
        {
            if (_x1 <= _x0 || _y1 <= _y0) return;
            if (false == TryAddQuad(out int v)) return;

            SetQuad(v, _x0, _y0, _x1, _y1, _color, PixelUv, PixelUv, PixelUv, PixelUv, 0.0f);
        }

        /// <summary>
        /// 입자 하나(시뮬레이션 모양): `.` 1px, `+` `x` 3x3, `●` 2x2(기준 칸에서 오른쪽·아래), `◆` 5x5 마름모. y는 위쪽이 +.
        /// </summary>
        public void Shape(int _shape, int _x, int _y, Color32 _color)
        {
            switch (_shape)
            {
                case PixelPainter.ShapePlus:
                    Pixel(_x, _y + 1, _x + 1, _y + 2, _color);
                    Pixel(_x - 1, _y, _x + 2, _y + 1, _color);
                    Pixel(_x, _y - 1, _x + 1, _y, _color);
                    break;

                case PixelPainter.ShapeCross:
                    Pixel(_x - 1, _y + 1, _x, _y + 2, _color);
                    Pixel(_x + 1, _y + 1, _x + 2, _y + 2, _color);
                    Pixel(_x, _y, _x + 1, _y + 1, _color);
                    Pixel(_x - 1, _y - 1, _x, _y, _color);
                    Pixel(_x + 1, _y - 1, _x + 2, _y, _color);
                    break;

                case PixelPainter.ShapeCircle:
                    Pixel(_x, _y - 1, _x + 2, _y + 1, _color);
                    break;

                case PixelPainter.ShapeDiamond:
                    Pixel(_x, _y + 2, _x + 1, _y + 3, _color);
                    Pixel(_x - 1, _y + 1, _x + 2, _y + 2, _color);
                    Pixel(_x - 2, _y, _x + 3, _y + 1, _color);
                    Pixel(_x - 1, _y - 1, _x + 2, _y, _color);
                    Pixel(_x, _y - 2, _x + 1, _y - 1, _color);
                    break;

                default:
                    Pixel(_x, _y, _x + 1, _y + 1, _color);
                    break;
            }
        }

        /// <summary>모드 1: 부드러운 가산 점. 중심 (_cx, _cy), 시안 반지름 _radius. 색은 TraitFxShared.AddColor.</summary>
        public void Soft(float _cx, float _cy, float _radius, Color32 _color)
        {
            if (false == TryAddQuad(out int v)) return;

            float h = _radius * SoftReachScale;
            SetQuad(v, _cx - h, _cy - h, _cx + h, _cy + h, _color, softUv.x, softUv.y, softUv.z, softUv.w, ModeStep);
        }

        /// <summary>
        /// 모드 2: 노드 후광 한 장(노드 중심 기준 후광 텍스처 크기). _phase01 = 노드 위상(0~1), _alpha = 노드 흐림(0~1).
        /// _axisXx/_axisXy, _axisYx/_axisYy = 노드(AbilityVisual)의 x / y 축 벡터(이 그래픽 로컬 기준, 회전·크기 포함).
        /// 네 꼭짓점 = 중심 ± 축X x 반폭 ± 축Y x 반높이라 노드가 기울거나 줄어들면 후광도 같이 돈다(v1.6). 축이 (1,0) / (0,1)이면 똑바른 사각형이다.
        /// </summary>
        public void Halo(float _phase01, int _state, float _alpha, float _axisXx, float _axisXy, float _axisYx, float _axisYy)
        {
            if (false == TryAddQuad(out int v)) return;

            byte phaseByte = (byte)Mathf.RoundToInt(Mathf.Clamp01(_phase01) * 255.0f);
            byte alphaByte = (byte)Mathf.RoundToInt(Mathf.Clamp01(_alpha) * 255.0f);
            // G = 노드 상태(0 / 128 / 255). 셰이더가 상태색(청록 · 찍기 가능 · 비용 부족)을 고른다
            byte stateByte = 0 == _state ? (byte)0 : (1 == _state ? (byte)128 : (byte)255);
            Color32 color = new Color32(phaseByte, stateByte, phaseByte, alphaByte);
            float ax = _axisXx * haloSize.x * 0.5f;
            float ay = _axisXy * haloSize.x * 0.5f;
            float bx = _axisYx * haloSize.y * 0.5f;
            float by = _axisYy * haloSize.y * 0.5f;
            float ox = originX;
            float oy = originY;
            positions[v] = new Vector3(ox - ax - bx, oy - ay - by, 0.0f);
            positions[v + 1] = new Vector3(ox - ax + bx, oy - ay + by, 0.0f);
            positions[v + 2] = new Vector3(ox + ax + bx, oy + ay + by, 0.0f);
            positions[v + 3] = new Vector3(ox + ax - bx, oy + ay - by, 0.0f);
            colors[v] = color;
            colors[v + 1] = color;
            colors[v + 2] = color;
            colors[v + 3] = color;
            float modeOffset = ModeStep * 2.0f;
            uvs[v] = new Vector2(modeOffset + haloUv.x, haloUv.y);
            uvs[v + 1] = new Vector2(modeOffset + haloUv.x, haloUv.w);
            uvs[v + 2] = new Vector2(modeOffset + haloUv.z, haloUv.w);
            uvs[v + 3] = new Vector2(modeOffset + haloUv.z, haloUv.y);
        }

        // 일반 비즈니스 로직 및 내부 메서드

        private bool TryAddQuad(out int _vertex)
        {
            _vertex = vertexCount;
            if (positions.Length < vertexCount + 4)
            {
                if (MaxVertexCount < vertexCount + 4) return false;
                Grow();
            }

            vertexCount += 4;
            return true;
        }

        private void SetQuad(int _v, float _x0, float _y0, float _x1, float _y1, in Color32 _color, float _u0, float _v0, float _u1, float _v1, float _modeOffset)
        {
            float ox = originX;
            float oy = originY;
            positions[_v] = new Vector3(ox + _x0, oy + _y0, 0.0f);
            positions[_v + 1] = new Vector3(ox + _x0, oy + _y1, 0.0f);
            positions[_v + 2] = new Vector3(ox + _x1, oy + _y1, 0.0f);
            positions[_v + 3] = new Vector3(ox + _x1, oy + _y0, 0.0f);
            colors[_v] = _color;
            colors[_v + 1] = _color;
            colors[_v + 2] = _color;
            colors[_v + 3] = _color;
            uvs[_v] = new Vector2(_modeOffset + _u0, _v0);
            uvs[_v + 1] = new Vector2(_modeOffset + _u0, _v1);
            uvs[_v + 2] = new Vector2(_modeOffset + _u1, _v1);
            uvs[_v + 3] = new Vector2(_modeOffset + _u1, _v0);
        }

        private void Grow()
        {
            int next = Mathf.Min(MaxVertexCount, positions.Length * 2);
            System.Array.Resize(ref positions, next);
            System.Array.Resize(ref colors, next);
            System.Array.Resize(ref uvs, next);

            int oldQuads = indices.Length / 6;
            int newQuads = next / 4;
            System.Array.Resize(ref indices, newQuads * 6);
            for (int q = oldQuads; q < newQuads; q++)
            {
                int i = q * 6;
                int v = q * 4;
                indices[i] = v;
                indices[i + 1] = v + 1;
                indices[i + 2] = v + 2;
                indices[i + 3] = v;
                indices[i + 4] = v + 2;
                indices[i + 5] = v + 3;
            }
        }

        private void FillInitialIndices()
        {
            int quads = indices.Length / 6;
            for (int q = 0; q < quads; q++)
            {
                int i = q * 6;
                int v = q * 4;
                indices[i] = v;
                indices[i + 1] = v + 1;
                indices[i + 2] = v + 2;
                indices[i + 3] = v;
                indices[i + 4] = v + 2;
                indices[i + 5] = v + 3;
            }
        }

        // VertexHelper를 거치지 않고 미리 채운 배열을 메쉬로 올린다. 할당 없음.
        protected override void UpdateGeometry()
        {
            using (geometryMarker.Auto())
            {
                if (0 == vertexCount)
                {
                    // canvasRenderer.Clear()는 메시와 함께 머티리얼 목록까지 지워, 뒤에 다시 그릴 때 정점만 올라가고 머티리얼이 없어 안 보이게 된다.
                    // 빈 메시를 올려 메시만 비운다(머티리얼 유지).
                    if (null == layerMesh) return;

                    layerMesh.Clear();
                    canvasRenderer.SetMesh(layerMesh);
                    return;
                }

                if (null == layerMesh)
                {
                    layerMesh = new Mesh();
                    layerMesh.name = "TraitRareLayerMesh";
                    layerMesh.hideFlags = HideFlags.HideAndDontSave;
                    layerMesh.MarkDynamic();
                    layerMesh.bounds = new Bounds(Vector3.zero, new Vector3(100000.0f, 100000.0f, 1.0f));
                    FillInitialIndices();
                }

                const MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
                layerMesh.Clear();
                layerMesh.SetVertices(positions, 0, vertexCount, flags);
                layerMesh.SetColors(colors, 0, vertexCount, flags);
                layerMesh.SetUVs(0, uvs, 0, vertexCount, flags);
                layerMesh.SetIndices(indices, 0, vertexCount / 4 * 6, MeshTopology.Triangles, 0, false);
                layerMesh.bounds = new Bounds(Vector3.zero, new Vector3(100000.0f, 100000.0f, 1.0f));
                canvasRenderer.SetMesh(layerMesh);
            }
        }

        // 유니티 라이프사이클 이벤트 함수

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (null == layerMesh) return;

            if (true == Application.isPlaying) Destroy(layerMesh);
            else DestroyImmediate(layerMesh);
            layerMesh = null;
        }
    }
}
