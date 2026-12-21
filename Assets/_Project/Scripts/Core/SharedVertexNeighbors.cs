using System;
using System.Collections.Generic;

namespace Mine3D.Core
{
    /// <summary>2 つのセルの接し方。</summary>
    public enum ContactKind
    {
        /// <summary>頂点（点）だけで接する。</summary>
        Vertex = 0,

        /// <summary>辺（線分）で接する。</summary>
        Edge = 1,

        /// <summary>面で接する（3D のみ）。</summary>
        Face = 2,
    }

    /// <summary>
    /// 2 つのセルが共有する頂点から「どう接しているか」を判定し、隣接関係を求める共通処理。
    /// 頂点は整数座標で表すので誤差なく比較できる。
    ///
    /// 接し方は、共有する頂点の数ではなく、その点の並び方で決める。
    /// 1 点なら頂点、すべて一直線上なら辺、一直線上にない 3 点以上を含めば面。
    /// （辺の途中にも頂点を置く形＝互い違いの正方形など＝でも、正しく辺と判定できる）
    /// </summary>
    internal static class SharedVertexNeighbors
    {
        /// <param name="cellCount">セルの数。</param>
        /// <param name="getVertices">セルの頂点（整数座標。2D は Z = 0）の一覧を返す関数。</param>
        /// <param name="minimumContact">隣とみなすのに必要な接し方（これ以上の接し方なら隣）。</param>
        /// <returns>セルごとの隣接セル（インデックス昇順）。</returns>
        public static int[][] Build(int cellCount, Func<int, IEnumerable<(int X, int Y, int Z)>> getVertices, ContactKind minimumContact)
        {
            // 頂点 → その頂点を持つセルの一覧
            var cellsByVertex = new Dictionary<(int, int, int), List<int>>();
            var verticesByCell = new List<(int X, int Y, int Z)>[cellCount];
            for (int i = 0; i < cellCount; i++)
            {
                verticesByCell[i] = new List<(int X, int Y, int Z)>(getVertices(i));
                foreach (var v in verticesByCell[i])
                {
                    if (!cellsByVertex.TryGetValue(v, out var list))
                    {
                        list = new List<int>();
                        cellsByVertex.Add(v, list);
                    }
                    list.Add(i);
                }
            }

            var result = new int[cellCount][];
            var shared = new Dictionary<int, List<(int X, int Y, int Z)>>();
            for (int i = 0; i < cellCount; i++)
            {
                shared.Clear();
                foreach (var v in verticesByCell[i])
                {
                    foreach (int other in cellsByVertex[v])
                    {
                        if (other == i) continue;
                        if (!shared.TryGetValue(other, out var points))
                        {
                            points = new List<(int X, int Y, int Z)>();
                            shared.Add(other, points);
                        }
                        points.Add(v);
                    }
                }

                var neighbors = new List<int>(shared.Count);
                foreach (var pair in shared)
                {
                    if (Classify(pair.Value) >= minimumContact) neighbors.Add(pair.Key);
                }
                neighbors.Sort();
                result[i] = neighbors.ToArray();
            }
            return result;
        }

        /// <summary>共有する点の並び方から接し方を判定する。</summary>
        public static ContactKind Classify(IReadOnlyList<(int X, int Y, int Z)> points)
        {
            if (points.Count <= 1) return ContactKind.Vertex;

            var p0 = points[0];
            var d1 = (X: points[1].X - p0.X, Y: points[1].Y - p0.Y, Z: points[1].Z - p0.Z);
            for (int k = 2; k < points.Count; k++)
            {
                var d2 = (X: points[k].X - p0.X, Y: points[k].Y - p0.Y, Z: points[k].Z - p0.Z);
                // 外積が 0 でなければ一直線上にない → 面
                long cx = (long)d1.Y * d2.Z - (long)d1.Z * d2.Y;
                long cy = (long)d1.Z * d2.X - (long)d1.X * d2.Z;
                long cz = (long)d1.X * d2.Y - (long)d1.Y * d2.X;
                if (cx != 0 || cy != 0 || cz != 0) return ContactKind.Face;
            }
            return ContactKind.Edge;
        }
    }
}
