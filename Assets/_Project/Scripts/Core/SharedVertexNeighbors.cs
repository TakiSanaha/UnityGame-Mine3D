using System;
using System.Collections.Generic;

namespace Mine3D.Core
{
    /// <summary>
    /// 「2 つのセルが共有する頂点の数」から隣接関係を求める共通処理。
    /// 2D の多角形でも 3D の多面体でも、頂点を誤差なく比較できるキー（整数座標）で表せば同じ方法で扱える。
    /// </summary>
    internal static class SharedVertexNeighbors
    {
        /// <param name="cellCount">セルの数。</param>
        /// <param name="getVertices">セルの頂点（キー）の一覧を返す関数。</param>
        /// <param name="minSharedVertices">隣とみなすために必要な共有頂点の数。</param>
        /// <returns>セルごとの隣接セル（インデックス昇順）。</returns>
        public static int[][] Build<TKey>(int cellCount, Func<int, IEnumerable<TKey>> getVertices, int minSharedVertices)
        {
            // 頂点 → その頂点を持つセルの一覧
            var cellsByVertex = new Dictionary<TKey, List<int>>();
            var verticesByCell = new List<TKey>[cellCount];
            for (int i = 0; i < cellCount; i++)
            {
                verticesByCell[i] = new List<TKey>(getVertices(i));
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
            var sharedCounts = new Dictionary<int, int>();
            for (int i = 0; i < cellCount; i++)
            {
                sharedCounts.Clear();
                foreach (var v in verticesByCell[i])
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
                    if (pair.Value >= minSharedVertices) neighbors.Add(pair.Key);
                }
                neighbors.Sort();
                result[i] = neighbors.ToArray();
            }
            return result;
        }
    }
}
