using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 대지역 해금 연출의 움직이는 입자를 매 프레임 소수 위치 그대로 그리는 그래픽.
/// 아트 1px(RectTransform 1단위)짜리 정사각형을 쿼드로 쌓아 한 번에 그린다. 좌표는 오버레이 픽셀 좌표(왼쪽 위 원점, 아래가 +)이며,
/// RectTransform은 오버레이와 같은 200x90·피벗 (0,1)이어야 로컬 (0,0)이 왼쪽 위가 된다. 버퍼는 켜질 때(또는 Prepare) maxQuads 크기로 한 번 잡고 재사용한다(이후 할당 없음).
/// 회전 칸(AddRotRect)은 중심·크기·회전(cos, sin)으로 꼭짓점 4개를 직접 계산해 기울어도 칸 사이에 틈이 생기지 않게 그린다.
/// </summary>
public class HUD_PopupNav_RegionUnlockParticles : MaskableGraphic
{
    private const int QuadCapacity = 4096;

    // 메시 채우기용 공용 버퍼(모든 인스턴스가 주 스레드에서 하나씩 쓴다). 필요한 정점 수까지만 키운다.
    private static Vector3[] meshPositions;
    private static Color32[] meshColors;
    private static Vector4[] meshUv0;
    private static Vector4[] meshUv1;
    private static Vector4[] meshUv2;
    private static Vector4[] meshUv3;
    private static Vector3[] meshNormals;
    private static Vector4[] meshTangents;
    private static int[] meshIndices;

    //외부 의존성
    [Tooltip("담을 수 있는 최대 칸 수. 쓰는 양이 적은 그래픽은 줄여 메모리를 아낀다(상한 4096).")]
    [SerializeField] private int maxQuads = QuadCapacity;

    //내부 의존성
    private float[] quadX;
    private float[] quadY;
    private float[] quadW;
    private float[] quadH;
    private float[] quadCos;
    private float[] quadSin;
    private bool[] quadRotated;
    private Color32[] quadColor;
    private UIVertex vertex = UIVertex.simpleVert;

    //상태 변수
    private int quadCount = 0;

    //퍼블릭 초기화 및 제어 메서드

    /// <summary>칸 버퍼를 미리 잡는다(이미 있으면 아무것도 안 함). 꺼진 채 시작하는 그래픽이 첫 사용 때 할당하지 않게 부른다.</summary>
    public void Prepare()
    {
        if (null != quadX)
            return;

        int _cap = Mathf.Clamp(maxQuads, 1, QuadCapacity);
        quadX = new float[_cap];
        quadY = new float[_cap];
        quadW = new float[_cap];
        quadH = new float[_cap];
        quadCos = new float[_cap];
        quadSin = new float[_cap];
        quadRotated = new bool[_cap];
        quadColor = new Color32[_cap];
    }

    /// <summary>쌓아 둔 칸을 모두 비운다(메시는 Commit을 불러야 갱신된다).</summary>
    public void Clear()
    {
        quadCount = 0;
    }

    /// <summary>오버레이 픽셀 좌표 (_x, _y)를 왼쪽 위로 하는 1x1 칸을 추가한다. 가득 차면 무시한다.</summary>
    public void AddCell(float _x, float _y, Color32 _c)
    {
        Prepare();

        if (quadX.Length <= quadCount)
            return;

        quadX[quadCount] = _x;
        quadY[quadCount] = _y;
        quadW[quadCount] = 1f;
        quadH[quadCount] = 1f;
        quadCos[quadCount] = 1f;
        quadSin[quadCount] = 0f;
        quadRotated[quadCount] = false;
        quadColor[quadCount] = _c;
        quadCount++;
    }

    /// <summary>오버레이 픽셀 좌표 (_x, _y)를 왼쪽 위로 하는 _w x _h 칸을 추가한다(색의 알파를 그대로 쓴다). 가득 차면 무시한다.</summary>
    public void AddRect(float _x, float _y, float _w, float _h, Color32 _c)
    {
        Prepare();

        if (quadX.Length <= quadCount)
            return;

        quadX[quadCount] = _x;
        quadY[quadCount] = _y;
        quadW[quadCount] = _w;
        quadH[quadCount] = _h;
        quadCos[quadCount] = 1f;
        quadSin[quadCount] = 0f;
        quadRotated[quadCount] = false;
        quadColor[quadCount] = _c;
        quadCount++;
    }

    /// <summary>오버레이 픽셀 좌표 (_cx, _cy)를 중심으로 하는 _w x _h 칸을 (_cos, _sin) 회전(x 오른쪽·y 아래 좌표계)으로 추가한다. 가득 차면 무시한다.</summary>
    public void AddRotRect(float _cx, float _cy, float _w, float _h, float _cos, float _sin, Color32 _c)
    {
        Prepare();

        if (quadX.Length <= quadCount)
            return;

        quadX[quadCount] = _cx;
        quadY[quadCount] = _cy;
        quadW[quadCount] = _w;
        quadH[quadCount] = _h;
        quadCos[quadCount] = _cos;
        quadSin[quadCount] = _sin;
        quadRotated[quadCount] = true;
        quadColor[quadCount] = _c;
        quadCount++;
    }

    /// <summary>쌓은 칸을 메시에 반영하도록 요청한다.</summary>
    public void Commit()
    {
        SetVerticesDirty();
    }

    //일반 비즈니스 로직 및 내부 메서드

    /// <summary>
    /// 칸이 수천 개라 정점 목록(VertexHelper)에 하나씩 넣는 기본 경로 대신 배열에 바로 채워 메시에 올린다.
    /// 채널·값·순서는 OnPopulateMesh + VertexHelper.FillMesh와 같다. 메시 수정 컴포넌트가 붙어 있으면 기본 경로를 쓴다.
    /// </summary>
    protected override void UpdateGeometry()
    {
        if (null != GetComponent<IMeshModifier>())
        {
            base.UpdateGeometry();
            return;
        }

        RectTransform _rt = rectTransform;
        int _n = (null != _rt && 0f <= _rt.rect.width && 0f <= _rt.rect.height) ? quadCount : 0;
        int _vc = _n * 4;

        EnsureMeshBuffers(_vc);

        Vector3[] _pos = meshPositions;
        Color32[] _col = meshColors;

        for (int i = 0; i < _n; i++)
        {
            float _x = quadX[i];
            float _y = -quadY[i];
            float _w = quadW[i];
            float _h = quadH[i];
            int _b = i * 4;
            Color32 _c32 = quadColor[i];

            _col[_b] = _c32;
            _col[_b + 1] = _c32;
            _col[_b + 2] = _c32;
            _col[_b + 3] = _c32;

            if (true == quadRotated[i])
            {
                // OnPopulateMesh와 같은 식(꼭짓점 순서·계산 순서 그대로)
                float _cy = quadY[i];
                float _hw = _w * 0.5f;
                float _hh = _h * 0.5f;
                float _c = quadCos[i];
                float _s = quadSin[i];

                _pos[_b] = new Vector3(_x - _hw * _c - _hh * _s, -(_cy - _hw * _s + _hh * _c), 0f);
                _pos[_b + 1] = new Vector3(_x - _hw * _c + _hh * _s, -(_cy - _hw * _s - _hh * _c), 0f);
                _pos[_b + 2] = new Vector3(_x + _hw * _c + _hh * _s, -(_cy + _hw * _s - _hh * _c), 0f);
                _pos[_b + 3] = new Vector3(_x + _hw * _c - _hh * _s, -(_cy + _hw * _s + _hh * _c), 0f);
            }
            else
            {
                _pos[_b] = new Vector3(_x, _y - _h, 0f);
                _pos[_b + 1] = new Vector3(_x, _y, 0f);
                _pos[_b + 2] = new Vector3(_x + _w, _y, 0f);
                _pos[_b + 3] = new Vector3(_x + _w, _y - _h, 0f);
            }
        }

        Mesh _mesh = workerMesh;
        _mesh.Clear();
        _mesh.SetVertices(_pos, 0, _vc);
        _mesh.SetColors(_col, 0, _vc);
        _mesh.SetUVs(0, meshUv0, 0, _vc);
        _mesh.SetUVs(1, meshUv1, 0, _vc);
        _mesh.SetUVs(2, meshUv2, 0, _vc);
        _mesh.SetUVs(3, meshUv3, 0, _vc);
        _mesh.SetNormals(meshNormals, 0, _vc);
        _mesh.SetTangents(meshTangents, 0, _vc);
        _mesh.SetTriangles(meshIndices, 0, _n * 6, 0);
        _mesh.RecalculateBounds();
        canvasRenderer.SetMesh(_mesh);
    }

    // 공용 버퍼를 _vertexCount 이상으로 키운다. 정점마다 같은 값(UV·법선·접선, OnPopulateMesh의 vertex 기본값)과 삼각형 순서는 키울 때 한 번 채운다.
    private void EnsureMeshBuffers(int _vertexCount)
    {
        int _need = Mathf.Max(4, _vertexCount);

        if (null != meshPositions && meshPositions.Length >= _need)
            return;

        int _cap = Mathf.Min(QuadCapacity * 4, Mathf.NextPowerOfTwo(_need));
        UIVertex _v = UIVertex.simpleVert;
        Vector4 _uv0 = Vector2.zero;

        meshPositions = new Vector3[_cap];
        meshColors = new Color32[_cap];
        meshUv0 = new Vector4[_cap];
        meshUv1 = new Vector4[_cap];
        meshUv2 = new Vector4[_cap];
        meshUv3 = new Vector4[_cap];
        meshNormals = new Vector3[_cap];
        meshTangents = new Vector4[_cap];
        meshIndices = new int[_cap / 4 * 6];

        for (int i = 0; i < _cap; i++)
        {
            meshUv0[i] = _uv0;
            meshUv1[i] = _v.uv1;
            meshUv2[i] = _v.uv2;
            meshUv3[i] = _v.uv3;
            meshNormals[i] = _v.normal;
            meshTangents[i] = _v.tangent;
        }

        for (int q = 0; q < _cap / 4; q++)
        {
            int _b = q * 4;
            int _t = q * 6;
            meshIndices[_t] = _b;
            meshIndices[_t + 1] = _b + 1;
            meshIndices[_t + 2] = _b + 2;
            meshIndices[_t + 3] = _b + 2;
            meshIndices[_t + 4] = _b + 3;
            meshIndices[_t + 5] = _b;
        }
    }

    protected override void OnPopulateMesh(VertexHelper _vh)
    {
        _vh.Clear();

        vertex.uv0 = Vector2.zero;

        for (int i = 0; i < quadCount; i++)
        {
            float _x = quadX[i];
            float _y = -quadY[i];
            float _w = quadW[i];
            float _h = quadH[i];
            int _b = i * 4;

            vertex.color = quadColor[i];

            if (true == quadRotated[i])
            {
                // 회전 칸: 중심(_x, quadY)에서 반 크기 오프셋을 회전해 꼭짓점을 구한다(오버레이 좌표, 메시는 y 뒤집음).
                float _cy = quadY[i];
                float _hw = _w * 0.5f;
                float _hh = _h * 0.5f;
                float _c = quadCos[i];
                float _s = quadSin[i];

                // 오프셋 (dx, dy) → x' = cx + dx*cos - dy*sin, y' = cy + dx*sin + dy*cos. 순서: (-w/2,+h/2), (-w/2,-h/2), (+w/2,-h/2), (+w/2,+h/2)
                vertex.position = new Vector3(_x - _hw * _c - _hh * _s, -(_cy - _hw * _s + _hh * _c), 0f);
                _vh.AddVert(vertex);
                vertex.position = new Vector3(_x - _hw * _c + _hh * _s, -(_cy - _hw * _s - _hh * _c), 0f);
                _vh.AddVert(vertex);
                vertex.position = new Vector3(_x + _hw * _c + _hh * _s, -(_cy + _hw * _s - _hh * _c), 0f);
                _vh.AddVert(vertex);
                vertex.position = new Vector3(_x + _hw * _c - _hh * _s, -(_cy + _hw * _s + _hh * _c), 0f);
                _vh.AddVert(vertex);
            }
            else
            {
                vertex.position = new Vector3(_x, _y - _h, 0f);
                _vh.AddVert(vertex);
                vertex.position = new Vector3(_x, _y, 0f);
                _vh.AddVert(vertex);
                vertex.position = new Vector3(_x + _w, _y, 0f);
                _vh.AddVert(vertex);
                vertex.position = new Vector3(_x + _w, _y - _h, 0f);
                _vh.AddVert(vertex);
            }

            _vh.AddTriangle(_b, _b + 1, _b + 2);
            _vh.AddTriangle(_b + 2, _b + 3, _b);
        }
    }

    //유니티 라이프사이클 이벤트 함수

    protected override void Awake()
    {
        base.Awake();
        Prepare();
    }

    protected override void OnEnable()
    {
        raycastTarget = false;
        base.OnEnable();
    }
}
