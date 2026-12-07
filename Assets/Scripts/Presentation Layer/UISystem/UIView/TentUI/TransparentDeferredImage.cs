using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 색 알파가 0이라 그려지지 않는 동안 위치·크기·스프라이트 변화로 생기는 정점 재생성을 미루는 Image.
// 지금 올라가 있는 메시의 정점 알파가 모두 0이고 지금 다시 만들어도 정점 알파가 모두 0이면(색 알파 0, 메시 수정 컴포넌트 없음),
// 투명 메시 생략(cullTransparentMesh)이 켜진 CanvasRenderer는 두 메시 모두 그리지 않으므로 화면 결과가 같다.
// 색이 바뀌면 color setter가 SetVerticesDirty를 부르고, 알파가 0이 아니면 그때 지금 상태로 다시 만든다.
//
// 이동 알림(OnRectTransformDimensionsChange)도 정점 재생성을 미룰 수 있고 레이아웃 표시가 아무 일도 하지 않는 경우에는 받자마자 끝낸다.
// Graphic은 이동 알림마다 SetVerticesDirty + SetLayoutDirty를 부르는데, SetLayoutDirty의 LayoutRebuilder.MarkLayoutForRebuild는
// 부모에 ILayoutGroup이 없고 자기 자신에 ILayoutController가 없으면 대기열에 넣지 않고 돌아간다(컴포넌트 조회만 함).
// 그 조건(부모 · 자신에 그런 컴포넌트가 아예 없음)을 부모가 바뀔 때마다 한 번 확인해 두고, 레이아웃 콜백이 없으면 둘 다 건너뛴다.
// 텐트 노드처럼 끌기 때마다 수백 개가 이동 알림을 받는 곳에서 그 조회 비용을 없앤다(레이아웃 컴포넌트를 런타임에 붙이는 곳은 없다).
public class TransparentDeferredImage : Image
{
    private static readonly List<Color32> meshColorBuffer = new List<Color32>(4);
    private static readonly List<Component> layoutComponentBuffer = new List<Component>(4);

    // 끄면(false) 이동 알림을 원래 Graphic처럼 처리한다(측정 · 대조용 스위치).
    public static bool bSkipNoOpMoveNotification = true;

    // 이 그래픽의 레이아웃 표시가 아무 일도 하지 않는지(부모에 ILayoutGroup · 자신에 ILayoutController가 없음): 0 미확인, 1 아무 일도 안 함, 2 아님
    private int layoutMarkNoOpState;

    // 지금 CanvasRenderer에 올라가 있는 메시의 정점 알파가 모두 0인지
    private bool isUploadedMeshTransparent;

    public override void SetVerticesDirty()
    {
        if (CanDeferVertices())
            return;

        base.SetVerticesDirty();
    }

    protected override void OnRectTransformDimensionsChange()
    {
        // SetVerticesDirty는 미뤄지고(CanDeferVertices) SetLayoutDirty는 아무 일도 하지 않으면, 원래 처리와 결과가 같다.
        // 에디터 편집 모드의 MarkLayoutForRebuild는 자식 레이아웃 그룹도 표시하므로 플레이 중에만 건너뛴다.
        if (bSkipNoOpMoveNotification && Application.isPlaying && null == m_OnDirtyLayoutCallback && CanDeferVertices() && IsLayoutMarkNoOp())
            return;

        base.OnRectTransformDimensionsChange();
    }

    protected override void OnTransformParentChanged()
    {
        layoutMarkNoOpState = 0;
        base.OnTransformParentChanged();
    }

    protected override void UpdateGeometry()
    {
        base.UpdateGeometry();
        isUploadedMeshTransparent = IsMeshTransparent(workerMesh);
    }

    protected override void OnDisable()
    {
        // 꺼지면 CanvasRenderer 메시가 지워지므로, 다시 켜질 때는 원래대로 한 번 만든다.
        isUploadedMeshTransparent = false;
        base.OnDisable();
    }

    private bool CanDeferVertices()
    {
        if (false == isUploadedMeshTransparent || false == IsActive())
            return false;

        if (0f != color.a)
            return false;

        if (null != m_OnDirtyVertsCallback)
            return false;

        CanvasRenderer renderer = canvasRenderer;
        if (null == renderer || false == renderer.cullTransparentMesh)
            return false;

        // 메시 수정 컴포넌트는 색 알파와 무관한 정점(외곽선 등)을 더할 수 있으므로 미루지 않는다.
        if (TryGetComponent(typeof(IMeshModifier), out Component _))
            return false;

        return true;
    }

    // LayoutRebuilder.MarkLayoutForRebuild가 아무 일도 하지 않는지(켜짐 여부와 상관없이 그런 컴포넌트가 아예 없을 때만 참)
    private bool IsLayoutMarkNoOp()
    {
        if (0 == layoutMarkNoOpState)
        {
            bool isNoOp = true;
            RectTransform parentRect = rectTransform.parent as RectTransform;
            if (null != parentRect)
            {
                parentRect.GetComponents(typeof(ILayoutGroup), layoutComponentBuffer);
                isNoOp = 0 == layoutComponentBuffer.Count;
            }

            if (isNoOp)
            {
                GetComponents(typeof(ILayoutController), layoutComponentBuffer);
                isNoOp = 0 == layoutComponentBuffer.Count;
            }

            layoutComponentBuffer.Clear();
            layoutMarkNoOpState = isNoOp ? 1 : 2;
        }

        return 1 == layoutMarkNoOpState;
    }

    private static bool IsMeshTransparent(Mesh _mesh)
    {
        if (null == _mesh)
            return false;

        meshColorBuffer.Clear();
        _mesh.GetColors(meshColorBuffer);
        if (meshColorBuffer.Count != _mesh.vertexCount)
            return false;

        for (int i = 0; i < meshColorBuffer.Count; i++)
        {
            if (0 != meshColorBuffer[i].a)
                return false;
        }

        return true;
    }
}
