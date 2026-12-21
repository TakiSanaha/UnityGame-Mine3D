using System;
using System.Collections.Generic;

namespace Mine3D.Core
{
    /// <summary>3D（多面体のセル）での「隣のマス」の定義。</summary>
    public enum SolidNeighborMode
    {
        /// <summary>面を共有するセルだけ（立方体 6、六角柱 8）。</summary>
        Face,

        /// <summary>面か辺を共有するセル（立方体 18、六角柱 20）。</summary>
        FaceOrEdge,

        /// <summary>頂点を 1 つでも共有するセル（立方体 26、六角柱 20）。</summary>
        FaceEdgeOrVertex,
    }

    /// <summary>
    /// 2D の敷き詰め（<see cref="Tiling"/>）を層として積み重ねた 3D の盤面。
    /// 各セルは多角形を 1 層分の高さだけ押し出した角柱（正方形なら立方体、正六角形なら六角柱）。
    ///
    /// セルの頂点を「平面の格子点 × 層の境界（下面・上面）」の整数座標で表し、共有する頂点の数から隣接を求める。
    /// 共有頂点が 3 個以上なら面、2 個なら辺、1 個なら頂点を共有している。
    ///
    /// インデックスは「平面内のインデックス + 層 × 1 層のセル数」。層 0 が最も手前（カメラ側）の層。
    /// </summary>
    public sealed class LayeredTopology : IBoardTopology
    {
        private readonly int[][] _neighbors;

        public LayeredTopology(Tiling tiling, int layers, SolidNeighborMode mode)
        {
            Tiling = tiling ?? throw new ArgumentNullException(nameof(tiling));
            if (layers <= 0) throw new ArgumentOutOfRangeException(nameof(layers), "層の数は 1 以上にしてください。");

            Layers = layers;
            Mode = mode;
            PlanarCellCount = tiling.CellCount;

            int minShared;
            switch (mode)
            {
                case SolidNeighborMode.Face: minShared = 3; break;
                case SolidNeighborMode.FaceOrEdge: minShared = 2; break;
                default: minShared = 1; break;
            }

            _neighbors = SharedVertexNeighbors.Build(CellCount, GetVertices, minShared);
        }

        /// <summary>1 層分の敷き詰め。</summary>
        public Tiling Tiling { get; }

        /// <summary>層の数。</summary>
        public int Layers { get; }

        /// <summary>隣接の定義。</summary>
        public SolidNeighborMode Mode { get; }

        /// <summary>1 層あたりのセル数。</summary>
        public int PlanarCellCount { get; }

        public int CellCount => PlanarCellCount * Layers;

        public IReadOnlyList<int> GetNeighbors(int index)
        {
            if (index < 0 || index >= CellCount)
                throw new ArgumentOutOfRangeException(nameof(index), "セルのインデックスが範囲外です。");
            return _neighbors[index];
        }

        /// <summary>セルの層（0 が最も手前）。</summary>
        public int GetLayer(int index) => index / PlanarCellCount;

        /// <summary>セルの、層の中でのインデックス。</summary>
        public int GetPlanarIndex(int index) => index % PlanarCellCount;

        /// <summary>層と層内のインデックスからセルのインデックスを求める。</summary>
        public int ToIndex(int planarIndex, int layer) => planarIndex + layer * PlanarCellCount;

        private IEnumerable<(int X, int Y, int Z)> GetVertices(int index)
        {
            int layer = GetLayer(index);
            foreach (var p in Tiling.GetVertices(GetPlanarIndex(index)))
            {
                yield return (p.X, p.Y, layer);
                yield return (p.X, p.Y, layer + 1);
            }
        }
    }
}
