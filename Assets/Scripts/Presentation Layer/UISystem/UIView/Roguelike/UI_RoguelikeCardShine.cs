using UnityEngine;
using UnityEngine.UI;

/// <summary>Draws a stepped diagonal highlight inside the card's stencil mask.</summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class UI_RoguelikeCardShine : MaskableGraphic
{
    private int sweepPixel = int.MinValue;

    public void SetProgress(float _progress)
    {
        const int extent = UI_RoguelikeCard.FaceSize;
        int pixel = Mathf.RoundToInt(Mathf.Lerp(-8f, 2f * extent + 8f, _progress));
        if (pixel == sweepPixel) return;

        sweepPixel = pixel;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper _mesh)
    {
        _mesh.Clear();
        if (int.MinValue == sweepPixel) return;

        const int extent = UI_RoguelikeCard.FaceSize;
        Rect rect = GetPixelAdjustedRect();
        for (int x = 0; x < extent; x++)
        {
            int center = sweepPixel - x;
            AddStrip(_mesh, rect, x, center - 7, center - 5, 0.55f);
            AddStrip(_mesh, rect, x, center - 2, center, 0.44f);
            AddStrip(_mesh, rect, x, center, center + 4, 0.98f);
            AddStrip(_mesh, rect, x, center + 4, center + 6, 0.44f);
        }
    }

    private void AddStrip(VertexHelper _mesh, Rect _rect, int _x, int _start, int _end, float _alpha)
    {
        const int extent = UI_RoguelikeCard.FaceSize;
        int top = Mathf.Max(0, _start);
        int bottom = Mathf.Min(extent, _end);
        if (bottom <= top) return;

        float x0 = _rect.xMin + _rect.width * _x / extent;
        float x1 = _rect.xMin + _rect.width * (_x + 1) / extent;
        float y0 = _rect.yMax - _rect.height * bottom / extent;
        float y1 = _rect.yMax - _rect.height * top / extent;
        Color tint = color;
        tint.a *= _alpha;
        int first = _mesh.currentVertCount;
        _mesh.AddVert(new Vector3(x0, y0), tint, Vector2.zero);
        _mesh.AddVert(new Vector3(x0, y1), tint, Vector2.zero);
        _mesh.AddVert(new Vector3(x1, y1), tint, Vector2.zero);
        _mesh.AddVert(new Vector3(x1, y0), tint, Vector2.zero);
        _mesh.AddTriangle(first, first + 1, first + 2);
        _mesh.AddTriangle(first + 2, first + 3, first);
    }
}
