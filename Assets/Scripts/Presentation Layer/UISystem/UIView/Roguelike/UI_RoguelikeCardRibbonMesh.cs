using UnityEngine;
using UnityEngine.UI;

/// <summary>Bends a horizontal band of a card sprite in two-pixel columns.</summary>
[DisallowMultipleComponent]
public sealed class UI_RoguelikeCardRibbonMesh : BaseMeshEffect
{
    public const int Columns = 32;

    // Positions in the source's 64 px canvas, measured from the bottom.
    private static readonly int[] BandEdges = { 0, 5, 28, 36, 64 };
    private int[] wave;

    public void SetWave(int[] _wave, bool _bChanged, bool _bAnimate)
    {
        bool bNewWave = wave != _wave;
        wave = _wave;
        enabled = _bAnimate;
        if (_bAnimate && (bNewWave || _bChanged) && graphic.isActiveAndEnabled)
            graphic.SetVerticesDirty();
    }

    public static int Sample(int _column, float _seconds, float _phase)
    {
        float x = 2f * (_column + 0.5f) / Columns - 1f;
        float edge = Mathf.SmoothStep(0f, 1f, Mathf.Abs(x));
        float wave = 1.10f * Mathf.Sin(1.55f * _seconds + _phase + 2.35f * x)
            + 0.33f * Mathf.Sin(2.50f * _seconds - 0.65f * _phase - 3.20f * x);
        float tipDrift = 0.54f * Mathf.Sin(1.10f * _seconds + _phase + 1.60f * x);
        return Mathf.RoundToInt(Mathf.Lerp(wave, tipDrift, edge));
    }

    public override void ModifyMesh(VertexHelper _mesh)
    {
        if (false == IsActive() || null == wave || 4 != _mesh.currentVertCount) return;

        UIVertex bottomLeft = default;
        UIVertex topRight = default;
        _mesh.PopulateUIVertex(ref bottomLeft, 0);
        _mesh.PopulateUIVertex(ref topRight, 2);
        _mesh.Clear();

        for (int column = 0; column < Columns; column++)
        {
            float x0 = column / (float)Columns;
            float x1 = (column + 1) / (float)Columns;
            int offset = wave[column];
            if (0 == offset)
            {
                AddBand(_mesh, bottomLeft, topRight, x0, x1, 0f, 1f, 0, 0);
                continue;
            }

            const float sourceHeight = UI_RoguelikeCard.FaceSize;
            for (int band = 0; band < BandEdges.Length - 1; band++)
            {
                float y0 = BandEdges[band] / sourceHeight;
                float y1 = BandEdges[band + 1] / sourceHeight;
                int offset0 = band == 1 || band == 2 ? offset : 0;
                int offset1 = band == 0 || band == 1 ? offset : 0;
                AddBand(_mesh, bottomLeft, topRight, x0, x1, y0, y1, offset0, offset1);
            }
        }
    }

    private static void AddBand(VertexHelper _mesh, UIVertex _min, UIVertex _max,
        float _left, float _right, float _bottom, float _top, int _bottomOffset, int _topOffset)
    {
        int first = _mesh.currentVertCount;
        AddVertex(_mesh, _min, _max, _left, _bottom, _bottomOffset);
        AddVertex(_mesh, _min, _max, _left, _top, _topOffset);
        AddVertex(_mesh, _min, _max, _right, _top, _topOffset);
        AddVertex(_mesh, _min, _max, _right, _bottom, _bottomOffset);
        _mesh.AddTriangle(first, first + 1, first + 2);
        _mesh.AddTriangle(first + 2, first + 3, first);
    }

    private static void AddVertex(VertexHelper _mesh, UIVertex _min, UIVertex _max, float _x, float _y, int _offset)
    {
        UIVertex vertex = _min;
        vertex.position.x = Mathf.Lerp(_min.position.x, _max.position.x, _x);
        vertex.position.y = Mathf.Lerp(_min.position.y, _max.position.y, _y) + _offset;
        vertex.uv0.x = Mathf.Lerp(_min.uv0.x, _max.uv0.x, _x);
        vertex.uv0.y = Mathf.Lerp(_min.uv0.y, _max.uv0.y, _y);
        _mesh.AddVert(vertex);
    }
}
