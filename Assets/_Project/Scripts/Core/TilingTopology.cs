using System;
using System.Collections.Generic;

namespace Mine3D.Core
{
    /// <summary>「隣のマス」の定義。</summary>
    public enum NeighborMode
    {
        /// <summary>辺を共有するセルだけを隣とする（正方形 4、正三角形 3、正六角形 6）。</summary>
        EdgeOnly,

        /// <summary>頂点を 1 つでも共有するセルを隣とする（正方形 8、正三角形 12、正六角形 6）。</summary>
        EdgeOrVertex,
    }

    /// <summary>
    /// <see cref="Tiling"/> のセル同士が共有する頂点の数から隣接関係を求めるトポロジ。
    /// 共有頂点が 2 つ以上なら「辺を共有」、1 つなら「頂点だけを共有」とみなす。
    /// 形ごとの特別扱いがないので、新しい敷き詰めを追加しても隣接の計算はそのまま使える。
    /// </summary>
    public sealed class TilingTopology : IBoardTopology
    {
        private readonly int[][] _neighbors;

        public TilingTopology(Tiling tiling, NeighborMode mode)
        {
            Tiling = tiling ?? throw new ArgumentNullException(nameof(tiling));
            Mode = mode;
            _neighbors = BuildNeighbors(tiling, mode);
        }

        /// <summary>元になった敷き詰め。</summary>
        public Tiling Tiling { get; }

        /// <summary>隣接の定義。</summary>
        public NeighborMode Mode { get; }

        public int CellCount => Tiling.CellCount;

        public IReadOnlyList<int> GetNeighbors(int index)
        {
            if (index < 0 || index >= CellCount)
                throw new ArgumentOutOfRangeException(nameof(index), "セルのインデックスが範囲外です。");
            return _neighbors[index];
        }

        private static int[][] BuildNeighbors(Tiling tiling, NeighborMode mode)
        {
            // 頂点 → その頂点を持つセルの一覧
            var cellsByVertex = new Dictionary<LatticePoint, List<int>>();
            for (int i = 0; i < tiling.CellCount; i++)
            {
                foreach (var v in tiling.GetVertices(i))
                {
                    if (!cellsByVertex.TryGetValue(v, out var list))
                    {
                        list = new List<int>();
                        cellsByVertex.Add(v, list);
                    }
                    list.Add(i);
                }
            }

            int requiredSharedVertices = mode == NeighborMode.EdgeOnly ? 2 : 1;
            var result = new int[tiling.CellCount][];
            var sharedCounts = new Dictionary<int, int>();

            for (int i = 0; i < tiling.CellCount; i++)
            {
                sharedCounts.Clear();
                foreach (var v in tiling.GetVertices(i))
                {
                    foreach (int other in cellsByVertex[v])
                    {
                        if (other == i) continue;
                        sharedCounts.TryGetValue(other, out int count);
                        sharedCounts[other] = count + 1;
                    }
                }

                var neighbors = new List<int>(sharedCounts.Count);
                foreach (var pair in sharedCounts)
                {
                    if (pair.Value >= requiredSharedVertices) neighbors.Add(pair.Key);
                }
                neighbors.Sort();
                result[i] = neighbors.ToArray();
            }
            return result;
        }
    }
}
