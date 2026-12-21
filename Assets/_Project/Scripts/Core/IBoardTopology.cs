using System.Collections.Generic;

namespace Mine3D.Core
{
    /// <summary>
    /// 盤面の「形」を表す。セルは 0..CellCount-1 の整数インデックスで識別し、
    /// どのセル同士が隣接しているかだけをロジック側に伝える。
    /// 2D の正方格子・3D の立方格子・将来の特殊形状などは、この実装を差し替えるだけで扱える。
    /// </summary>
    public interface IBoardTopology
    {
        /// <summary>セルの総数。</summary>
        int CellCount { get; }

        /// <summary>指定セルに隣接するセルのインデックス一覧（自分自身は含まない）。</summary>
        IReadOnlyList<int> GetNeighbors(int index);
    }
}
