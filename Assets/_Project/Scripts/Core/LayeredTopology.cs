using System;
using System.Collections.Generic;

namespace Mine3D.Core
{
    /// <summary>3D（多面体のセル）での「隣のマス」の定義。</summary>
    public enum SolidNeighborMode
    {
        /// <summary>面（の一部）を共有するセルだけ（中間の層で、互い違いの立方体 12、ずらした六角柱 14）。</summary>
        Face,

        /// <summary>面か辺を共有するセル（互い違いの立方体 16、ずらした六角柱 14）。</summary>
        FaceOrEdge,

        /// <summary>
        /// 頂点を 1 つでも共有するセル。層ごとに半マスずらした立方体・六角柱は頂点だけで接するマスがないので、
        /// FaceOrEdge と同じになる（真四角に積んだ立方体なら 26）。
        /// </summary>
        FaceEdgeOrVertex,
    }

    /// <summary>
    /// 2D の敷き詰め（<see cref="Tiling"/>）を層として積み重ねた 3D の盤面。
    /// 各セルは多角形を 1 層分の高さだけ押し出した角柱（正方形なら立方体、正六角形なら六角柱）。
    /// 層ごとに別の敷き詰めを使える（互い違いの立方体では、層ごとに列のずれを逆にする）。
    ///
    /// セルを「平面の多角形の内部と周上にある格子点 × 層の境界（下面・上面）」の整数座標の集合で表し、
    /// 共有する点の並び方から接し方（面・辺・頂点）を判定する。
    /// 周上だけでなく内部の格子点も使うので、上下の層が半マスずれて「面の一部どうし」が重なる場合も、
    /// 重なりの部分の点を共有して面と判定できる。重なりが細い菱形になる場合（ずらした六角柱の上下）も
    /// 取りこぼさないよう、Tiling の格子を 2 倍に細かくしてから点を拾う。
    ///
    /// インデックスは「平面内のインデックス + 層 × 1 層のセル数」。層 0 が最も手前（カメラ側）の層。
    /// </summary>
    public sealed class LayeredTopology : IBoardTopology
    {
        // 接し方を判定するときに格子を何倍に細かくするか
        private const int Refinement = 2;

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
            var polygon = _layerTilings[layer].GetVertices(GetPlanarIndex(index));
            var refined = new LatticePoint[polygon.Count];
            for (int i = 0; i < polygon.Count; i++)
            {
                refined[i] = new LatticePoint(polygon[i].X * Refinement, polygon[i].Y * Refinement);
            }
            foreach (var p in LatticePointsInPolygon(refined))
            {
                yield return (p.X, p.Y, layer);
                yield return (p.X, p.Y, layer + 1);
            }
        }

        /// <summary>凸多角形の内部と周上にある格子点をすべて返す。</summary>
        public static List<LatticePoint> LatticePointsInPolygon(IReadOnlyList<LatticePoint> polygon)
        {
            int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
            long area2 = 0;
            for (int i = 0; i < polygon.Count; i++)
            {
                var a = polygon[i];
                var b = polygon[(i + 1) % polygon.Count];
                minX = Math.Min(minX, a.X);
                minY = Math.Min(minY, a.Y);
                maxX = Math.Max(maxX, a.X);
                maxY = Math.Max(maxY, a.Y);
                area2 += (long)a.X * b.Y - (long)b.X * a.Y;
            }
            int orientation = Math.Sign(area2);

            var result = new List<LatticePoint>();
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    bool inside = true;
                    for (int i = 0; i < polygon.Count && inside; i++)
                    {
                        var a = polygon[i];
                        var b = polygon[(i + 1) % polygon.Count];
                        long cross = (long)(b.X - a.X) * (y - a.Y) - (long)(b.Y - a.Y) * (x - a.X);
                        // 周上（cross = 0）も含める。外側なら符号が多角形の向きと逆になる
                        if (cross != 0 && Math.Sign(cross) != orientation) inside = false;
                    }
                    if (inside) result.Add(new LatticePoint(x, y));
                }
            }
            return result;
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
