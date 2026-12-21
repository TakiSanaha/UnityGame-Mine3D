using System;
using System.Collections.Generic;

namespace Mine3D.Core
{
    /// <summary>3D（多面体のセル）での「隣のマス」の定義。</summary>
    public enum SolidNeighborMode
    {
        /// <summary>面を共有するセルだけ（互い違いの立方体 10、六角柱 8）。</summary>
        Face,

        /// <summary>面か辺を共有するセル（互い違いの立方体 14、六角柱 20）。</summary>
        FaceOrEdge,

        /// <summary>頂点を 1 つでも共有するセル（互い違いの立方体 22、六角柱 20）。</summary>
        FaceEdgeOrVertex,
    }

    /// <summary>
    /// 2D の敷き詰め（<see cref="Tiling"/>）を層として積み重ねた 3D の盤面。
    /// 各セルは多角形を 1 層分の高さだけ押し出した角柱（正方形なら立方体、正六角形なら六角柱）。
    /// 層ごとに別の敷き詰めを使える（互い違いの立方体では、層ごとに列のずれを逆にする）。
    ///
    /// セルの頂点を「平面の格子点 × 層の境界（下面・上面）」の整数座標で表し、
    /// 共有する点の並び方から接し方（面・辺・頂点）を判定する。
    ///
    /// インデックスは「平面内のインデックス + 層 × 1 層のセル数」。層 0 が最も手前（カメラ側）の層。
    /// </summary>
    public sealed class LayeredTopology : IBoardTopology
    {
        private readonly Tiling[] _layerTilings;
        private readonly int[][] _neighbors;

        /// <summary>同じ敷き詰めを指定の層数だけ積み重ねる。</summary>
        public LayeredTopology(Tiling tiling, int layers, SolidNeighborMode mode)
            : this(Repeat(tiling, layers), mode)
        {
        }

        /// <summary>層ごとの敷き詰めを指定して積み重ねる（すべての層でセル数が同じであること）。</summary>
        public LayeredTopology(IReadOnlyList<Tiling> layerTilings, SolidNeighborMode mode)
        {
            if (layerTilings == null) throw new ArgumentNullException(nameof(layerTilings));
            if (layerTilings.Count == 0) throw new ArgumentOutOfRangeException(nameof(layerTilings), "層の数は 1 以上にしてください。");

            _layerTilings = new Tiling[layerTilings.Count];
            for (int i = 0; i < layerTilings.Count; i++)
            {
                _layerTilings[i] = layerTilings[i] ?? throw new ArgumentNullException(nameof(layerTilings));
                if (_layerTilings[i].CellCount != _layerTilings[0].CellCount)
                    throw new ArgumentException("すべての層でセル数をそろえてください。", nameof(layerTilings));
            }

            Mode = mode;
            PlanarCellCount = _layerTilings[0].CellCount;

            ContactKind minimum;
            switch (mode)
            {
                case SolidNeighborMode.Face: minimum = ContactKind.Face; break;
                case SolidNeighborMode.FaceOrEdge: minimum = ContactKind.Edge; break;
                default: minimum = ContactKind.Vertex; break;
            }

            _neighbors = SharedVertexNeighbors.Build(CellCount, GetVertices, minimum);
        }

        /// <summary>1 層目の敷き詰め（すべての層で同じ形の場合の代表）。</summary>
        public Tiling Tiling => _layerTilings[0];

        /// <summary>層の数。</summary>
        public int Layers => _layerTilings.Length;

        /// <summary>隣接の定義。</summary>
        public SolidNeighborMode Mode { get; }

        /// <summary>1 層あたりのセル数。</summary>
        public int PlanarCellCount { get; }

        public int CellCount => PlanarCellCount * Layers;

        /// <summary>指定した層の敷き詰め。</summary>
        public Tiling GetLayerTiling(int layer) => _layerTilings[layer];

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
            foreach (var p in _layerTilings[layer].GetVertices(GetPlanarIndex(index)))
            {
                yield return (p.X, p.Y, layer);
                yield return (p.X, p.Y, layer + 1);
            }
        }

        private static Tiling[] Repeat(Tiling tiling, int layers)
        {
            if (tiling == null) throw new ArgumentNullException(nameof(tiling));
            if (layers <= 0) throw new ArgumentOutOfRangeException(nameof(layers), "層の数は 1 以上にしてください。");
            var result = new Tiling[layers];
            for (int i = 0; i < layers; i++) result[i] = tiling;
            return result;
        }
    }
}
