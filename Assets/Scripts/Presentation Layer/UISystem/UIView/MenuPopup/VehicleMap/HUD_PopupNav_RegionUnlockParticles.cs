using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 대지역 해금 연출의 움직이는 입자를 매 프레임 소수 위치 그대로 그리는 그래픽.
/// 아트 1px(RectTransform 1단위)짜리 정사각형을 쿼드로 쌓아 한 번에 그린다. 좌표는 오버레이 픽셀 좌표(왼쪽 위 원점, 아래가 +)이며,
/// RectTransform은 오버레이와 같은 200x90·피벗 (0,1)이어야 로컬 (0,0)이 왼쪽 위가 된다. 버퍼는 미리 잡아 두고 재사용한다(할당 없음).
/// </summary>
public class HUD_PopupNav_RegionUnlockParticles : MaskableGraphic
{
    private const int QuadCapacity = 4096;

    //내부 의존성
    private readonly float[] quadX = new float[QuadCapacity];
    private readonly float[] quadY = new float[QuadCapacity];
    private readonly Color32[] quadColor = new Color32[QuadCapacity];
    private UIVertex vertex = UIVertex.simpleVert;

    //상태 변수
    private int quadCount = 0;

    //퍼블릭 초기화 및 제어 메서드

    /// <summary>쌓아 둔 칸을 모두 비운다(메시는 Commit을 불러야 갱신된다).</summary>
    public void Clear()
    {
        quadCount = 0;
    }

    /// <summary>오버레이 픽셀 좌표 (_x, _y)를 왼쪽 위로 하는 1x1 칸을 추가한다. 가득 차면 무시한다.</summary>
    public void AddCell(float _x, float _y, Color32 _c)
    {
        if (QuadCapacity <= quadCount)
            return;

        quadX[quadCount] = _x;
        quadY[quadCount] = _y;
        quadColor[quadCount] = _c;
        quadCount++;
    }

    /// <summary>쌓은 칸을 메시에 반영하도록 요청한다.</summary>
    public void Commit()
    {
        SetVerticesDirty();
    }

    //일반 비즈니스 로직 및 내부 메서드

    protected override void OnPopulateMesh(VertexHelper _vh)
    {
        _vh.Clear();

        vertex.uv0 = Vector2.zero;

        for (int i = 0; i < quadCount; i++)
        {
            float _x = quadX[i];
            float _y = -quadY[i];
            int _b = i * 4;

            vertex.color = quadColor[i];

            vertex.position = new Vector3(_x, _y - 1f, 0f);
            _vh.AddVert(vertex);
            vertex.position = new Vector3(_x, _y, 0f);
            _vh.AddVert(vertex);
            vertex.position = new Vector3(_x + 1f, _y, 0f);
            _vh.AddVert(vertex);
            vertex.position = new Vector3(_x + 1f, _y - 1f, 0f);
            _vh.AddVert(vertex);

            _vh.AddTriangle(_b, _b + 1, _b + 2);
            _vh.AddTriangle(_b + 2, _b + 3, _b);
        }
    }

    //유니티 라이프사이클 이벤트 함수

    protected override void OnEnable()
    {
        raycastTarget = false;
        base.OnEnable();
    }
}
