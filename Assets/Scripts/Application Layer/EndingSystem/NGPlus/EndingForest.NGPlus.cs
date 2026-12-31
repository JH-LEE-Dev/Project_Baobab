using System;
using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 프로펠러기 날개에 닿는 나무를 오솔길에서 걷어 낸다. 일반 엔딩에서는 부르지 않는다.
/// </summary>
public partial class EndingForest
{
    /// <summary>
    /// _fromRow ~ _toRow 줄에서 길 가운데로부터 _reachCells칸 안에 선 나무를 바로 없앤다. 없애기 직전에 _onBreak(나무 그림, 그 칸의 스테이지)를 부른다.
    /// 전환 물결로 다시 심긴 나무도 날개 자리에 있으면 다시 걸린다.
    /// </summary>
    public void BreakTreesAcrossRoad(int _fromRow, int _toRow, int _reachCells, Action<TreeVisualComponent, int> _onBreak)
    {
        for (int row = _fromRow; row <= _toRow; row++)
        {
            if (false == rowCells.TryGetValue(row, out RowCells cells)) continue;

            int first = Mathf.Max(0, -_reachCells - roadMinX);
            int last = Mathf.Min(cells.tree.Length - 1, _reachCells - roadMinX);
            for (int i = first; i <= last; i++)
            {
                TreeView tree = cells.tree[i];
                if (null == tree) continue;

                if (null != tree.visual) _onBreak?.Invoke(tree.visual, cells.stage[i]);

                cells.tree[i] = null;
                if (tree.bStar) MarkConstellationCell(roadMinX + i, row); // 별 나무가 빠졌으니 점선을 다시 잇는다
                ReleaseTree(tree);
            }
        }
    }
}
