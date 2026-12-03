using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(CanvasRenderer))]
public sealed class AbilityLineGraphic : MaskableGraphic
{
    private readonly List<AbilityLineMeshQuad> quads = new List<AbilityLineMeshQuad>();
    private Sprite lineSprite;

    public override Texture mainTexture => lineSprite != null ? lineSprite.texture : s_WhiteTexture;

    public void SetLineSprite(Sprite _lineSprite)
    {
        if (lineSprite == _lineSprite)
            return;

        lineSprite = _lineSprite;
        SetMaterialDirty();
        SetVerticesDirty();
    }

    public void SetQuads(IReadOnlyList<AbilityLineMeshQuad> _quads)
    {
        // 받은 사각형이 지금 메시를 만든 사각형과 비트 단위로 모두 같으면 메시도 똑같으므로 다시 만들지 않는다.
        if (AreSameQuads(_quads))
            return;

        quads.Clear();

        if (_quads != null)
        {
            for (int i = 0; i < _quads.Count; i++)
                quads.Add(_quads[i]);
        }

        SetVerticesDirty();
    }

    private bool AreSameQuads(IReadOnlyList<AbilityLineMeshQuad> _quads)
    {
        int count = _quads != null ? _quads.Count : 0;
        if (count != quads.Count)
            return false;

        for (int i = 0; i < count; i++)
        {
            if (IsSameQuad(quads[i], _quads[i]) == false)
                return false;
        }

        return true;
    }

    private static bool IsSameQuad(AbilityLineMeshQuad _a, AbilityLineMeshQuad _b)
    {
        Rect rectA = _a.Rect;
        Rect rectB = _b.Rect;
        Color32 colorA = _a.Color;
        Color32 colorB = _b.Color;
        Vector4 shineA = _a.ShineProgress;
        Vector4 shineB = _b.ShineProgress;
        return IsSameBits(rectA.x, rectB.x) &&
               IsSameBits(rectA.y, rectB.y) &&
               IsSameBits(rectA.width, rectB.width) &&
               IsSameBits(rectA.height, rectB.height) &&
               colorA.r == colorB.r &&
               colorA.g == colorB.g &&
               colorA.b == colorB.b &&
               colorA.a == colorB.a &&
               IsSameBits(shineA.x, shineB.x) &&
               IsSameBits(shineA.y, shineB.y) &&
               IsSameBits(shineA.z, shineB.z) &&
               IsSameBits(shineA.w, shineB.w) &&
               IsSameBits(_a.ShineColorIndex, _b.ShineColorIndex);
    }

    private static bool IsSameBits(float _a, float _b)
    {
        return System.BitConverter.SingleToInt32Bits(_a) == System.BitConverter.SingleToInt32Bits(_b);
    }

    // 메시는 받은 사각형 목록으로만 정해지고 이 그래픽의 RectTransform 위치 · 크기를 읽지 않는다.
    // 선 렌더러가 화면 평행 이동 때 이 그래픽을 옮기면 픽셀 퍼펙트 캔버스가 이동 알림을 보내는데,
    // 크기가 메시를 만들 때와 같으면 다시 만들어도 같은 메시라 건너뛴다(레이아웃 그룹 · 컨트롤러도 없다).
    // 끄면(false) 원래처럼 알림마다 다시 만든다(측정 · 대조용 스위치).
    public static bool bSkipMoveNotification = true;
    private bool hasBuiltRectSize;
    private Vector2 builtRectSize;

    protected override void OnRectTransformDimensionsChange()
    {
        if (bSkipMoveNotification && hasBuiltRectSize && Application.isPlaying && null == m_OnDirtyLayoutCallback)
        {
            Vector2 size = rectTransform.rect.size;
            if (size.x == builtRectSize.x && size.y == builtRectSize.y)
                return;
        }

        base.OnRectTransformDimensionsChange();
    }

    protected override void OnPopulateMesh(VertexHelper _vertexHelper)
    {
        builtRectSize = rectTransform.rect.size;
        hasBuiltRectSize = true;
        _vertexHelper.Clear();

        if (lineSprite == null || quads.Count == 0)
            return;

        Vector4 outerUv = DataUtility.GetOuterUV(lineSprite);
        for (int i = 0; i < quads.Count; i++)
            AddQuad(_vertexHelper, quads[i], outerUv);
    }

    private static void AddQuad(
        VertexHelper _vertexHelper,
        AbilityLineMeshQuad _quad,
        Vector4 _outerUv)
    {
        int vertexStart = _vertexHelper.currentVertCount;
        UIVertex vertex = UIVertex.simpleVert;
        vertex.color = _quad.Color;

        vertex.position = new Vector2(_quad.Rect.xMin, _quad.Rect.yMin);
        vertex.uv0 = new Vector2(_outerUv.x, _outerUv.y);
        vertex.uv1 = new Vector4(_quad.ShineProgress.x, _quad.ShineColorIndex, 0f, 0f);
        _vertexHelper.AddVert(vertex);

        vertex.position = new Vector2(_quad.Rect.xMin, _quad.Rect.yMax);
        vertex.uv0 = new Vector2(_outerUv.x, _outerUv.w);
        vertex.uv1 = new Vector4(_quad.ShineProgress.y, _quad.ShineColorIndex, 0f, 0f);
        _vertexHelper.AddVert(vertex);

        vertex.position = new Vector2(_quad.Rect.xMax, _quad.Rect.yMax);
        vertex.uv0 = new Vector2(_outerUv.z, _outerUv.w);
        vertex.uv1 = new Vector4(_quad.ShineProgress.z, _quad.ShineColorIndex, 0f, 0f);
        _vertexHelper.AddVert(vertex);

        vertex.position = new Vector2(_quad.Rect.xMax, _quad.Rect.yMin);
        vertex.uv0 = new Vector2(_outerUv.z, _outerUv.y);
        vertex.uv1 = new Vector4(_quad.ShineProgress.w, _quad.ShineColorIndex, 0f, 0f);
        _vertexHelper.AddVert(vertex);

        _vertexHelper.AddTriangle(vertexStart, vertexStart + 1, vertexStart + 2);
        _vertexHelper.AddTriangle(vertexStart, vertexStart + 2, vertexStart + 3);
    }
}

public readonly struct AbilityLineMeshQuad
{
    public Rect Rect { get; }
    public Color32 Color { get; }
    public Vector4 ShineProgress { get; }
    public float ShineColorIndex { get; }

    public AbilityLineMeshQuad(Rect _rect, Color _color, Vector4 _shineProgress, float _shineColorIndex)
    {
        Rect = _rect;
        Color = _color;
        ShineProgress = _shineProgress;
        ShineColorIndex = _shineColorIndex;
    }
}
