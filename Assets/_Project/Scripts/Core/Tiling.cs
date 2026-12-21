using System;
using System.Collections.Generic;

namespace Mine3D.Core
{
    /// <summary>平面を敷き詰めるセルの形。</summary>
    public enum TileShape
    {
        /// <summary>正方形。</summary>
        Square,

        /// <summary>正三角形（上向き・下向きが交互に並ぶ）。</summary>
        Triangle,

        /// <summary>
        /// 正六角形（頂点が上を向く向き。奇数行を半マス右にずらす）。
        /// 3D の六角柱では、層ごとに斜めにずらし、マスの中心が下の層の「3 マスが集まる角」の真上に来るように積む。
        /// </summary>
        Hexagon,

        /// <summary>
        /// 互い違いの正方形（レンガ積み）。1 列おきに半マス下にずらし、1 マスが 6 マスと辺で接する
        /// （頂点だけで接するマスがない）。3D の立方体で使う（層ごとに半マス横にずらして積む）。
        /// </summary>
        StaggeredSquare,
    }

    /// <summary>
    /// 格子点（整数座標）。y は下向きに増える。
    /// 頂点を整数で表すことで、「2 つのセルが同じ頂点を持つか」を誤差なく判定できる。
    /// 実際の長さへの換算は <see cref="Tiling.UnitX"/> / <see cref="Tiling.UnitY"/> で行う。
    /// </summary>
    public readonly struct LatticePoint : IEquatable<LatticePoint>
    {
        public LatticePoint(int x, int y)
        {
            X = x;
            Y = y;
        }

        public int X { get; }
        public int Y { get; }

        public bool Equals(LatticePoint other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is LatticePoint other && Equals(other);
        public override int GetHashCode() => unchecked(X * 397 ^ Y);
        public override string ToString() => $"({X}, {Y})";
    }

    /// <summary>
    /// 多角形セルによる平面の敷き詰め。各セルの頂点（格子点）を持ち、
    /// 隣接関係（<see cref="TilingTopology"/>）と表示用の形状の両方の元になる。
    /// セルのインデックスは「列が速く変化する」順（index = column + row * Columns）。
    /// </summary>
    public sealed class Tiling
    {
        private readonly LatticePoint[][] _cells;

        private Tiling(TileShape shape, int columns, int rows, double unitX, double unitY, LatticePoint[][] cells)
        {
            Shape = shape;
            Columns = columns;
            Rows = rows;
            UnitX = unitX;
            UnitY = unitY;
            _cells = cells;
        }

        /// <summary>セルの形。</summary>
        public TileShape Shape { get; }

        /// <summary>列数。</summary>
        public int Columns { get; }

        /// <summary>行数。</summary>
        public int Rows { get; }

        /// <summary>セルの総数。</summary>
        public int CellCount => _cells.Length;

        /// <summary>格子の x 方向 1 単位の長さ（辺の長さ 1 のとき）。</summary>
        public double UnitX { get; }

        /// <summary>格子の y 方向 1 単位の長さ（辺の長さ 1 のとき）。</summary>
        public double UnitY { get; }

        /// <summary>セルの頂点（多角形の周に沿った順）。</summary>
        public IReadOnlyList<LatticePoint> GetVertices(int index) => _cells[index];

        /// <summary>セルの列番号。</summary>
        public int GetColumn(int index) => index % Columns;

        /// <summary>セルの行番号。</summary>
        public int GetRow(int index) => index / Columns;

        /// <summary>隣接の定義を指定して、盤面ロジック用のトポロジを作る。</summary>
        public TilingTopology CreateTopology(NeighborMode mode) => new TilingTopology(this, mode);

        /// <summary>形と大きさを指定して敷き詰めを作る。</summary>
        /// <param name="shape">セルの形。</param>
        /// <param name="columns">列数。</param>
        /// <param name="rows">行数。</param>
        /// <param name="phase">
        /// 3D で層ごとに 0 と 1 を交互に指定して、上下の層をずらすためのもの（0: ずらさない、1: ずらす）。
        /// 互い違いの正方形は半マス右へ、正六角形は「3 マスが集まる角」の位置まで斜め（右下）へずらす。
        /// ほかの形では無視する。
        /// </param>
        public static Tiling Create(TileShape shape, int columns, int rows, int phase = 0)
        {
            if (columns <= 0) throw new ArgumentOutOfRangeException(nameof(columns), "列数は 1 以上にしてください。");
            if (rows <= 0) throw new ArgumentOutOfRangeException(nameof(rows), "行数は 1 以上にしてください。");

            switch (shape)
            {
                case TileShape.Square: return CreateSquare(columns, rows);
                case TileShape.Triangle: return CreateTriangle(columns, rows);
                case TileShape.Hexagon:
                    // 六角形の中心から右下の角まで（x: 幅の半分、y: 辺の半分）ずらす
                    int shift = ((phase % 2) + 2) % 2;
                    return CreateHexagon(columns, rows, shift, shift);
                case TileShape.StaggeredSquare: return CreateStaggeredSquare(columns, rows, phase);
                default: throw new ArgumentOutOfRangeException(nameof(shape));
            }
        }

        // 正方形: 格子 1 単位 = 辺の長さ
        private static Tiling CreateSquare(int columns, int rows)
        {
            var cells = new LatticePoint[columns * rows][];
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    cells[c + r * columns] = new[]
                    {
                        new LatticePoint(c, r),
                        new LatticePoint(c + 1, r),
                        new LatticePoint(c + 1, r + 1),
                        new LatticePoint(c, r + 1),
                    };
                }
            }
            return new Tiling(TileShape.Square, columns, rows, 1.0, 1.0, cells);
        }

        // 正三角形: x は辺の半分、y は三角形の高さを 1 単位とする。
        // (c + r) が偶数なら上向き（頂点が上）、奇数なら下向き。
        private static Tiling CreateTriangle(int columns, int rows)
        {
            var cells = new LatticePoint[columns * rows][];
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    bool up = (c + r) % 2 == 0;
                    cells[c + r * columns] = up
                        ? new[]
                        {
                            new LatticePoint(c + 1, r),
                            new LatticePoint(c + 2, r + 1),
                            new LatticePoint(c, r + 1),
                        }
                        : new[]
                        {
                            new LatticePoint(c, r),
                            new LatticePoint(c + 2, r),
                            new LatticePoint(c + 1, r + 1),
                        };
                }
            }
            return new Tiling(TileShape.Triangle, columns, rows, 0.5, Math.Sqrt(3.0) / 2.0, cells);
        }

        // 互い違いの正方形: x・y とも辺の半分を 1 単位とする。
        // 奇数列の正方形は y が 1 単位（半マス）下がる。phase が 1 なら全体を x 方向に 1 単位（半マス）右へずらす。
        // 左右の辺の中点も頂点に含めることで、半マスずれた隣の列の正方形と「辺の一部」を共有していることを、
        // 頂点の一致で判定できるようにしている。
        private static Tiling CreateStaggeredSquare(int columns, int rows, int phase)
        {
            int offsetX = ((phase % 2) + 2) % 2;
            var cells = new LatticePoint[columns * rows][];
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    int left = 2 * c + offsetX;
                    int top = 2 * r + c % 2;
                    cells[c + r * columns] = new[]
                    {
                        new LatticePoint(left, top),
                        new LatticePoint(left + 2, top),
                        new LatticePoint(left + 2, top + 1),
                        new LatticePoint(left + 2, top + 2),
                        new LatticePoint(left, top + 2),
                        new LatticePoint(left, top + 1),
                    };
                }
            }
            return new Tiling(TileShape.StaggeredSquare, columns, rows, 0.5, 0.5, cells);
        }

        // 正六角形（頂点が上）: x は幅の半分（√3/2）、y は辺の半分（1/2）を 1 単位とする。
        // 奇数行は半マス右にずらす。中心は (2c + 1 + 行の奇偶 + phase, 3r + 2)。
        /// <summary>
        /// 正六角形の敷き詰めを、格子の単位（x: 幅の半分、y: 辺の半分）で指定した量だけずらして作る。
        /// </summary>
        public static Tiling CreateHexagon(int columns, int rows, int offsetX, int offsetY)
        {
            if (columns <= 0) throw new ArgumentOutOfRangeException(nameof(columns), "列数は 1 以上にしてください。");
            if (rows <= 0) throw new ArgumentOutOfRangeException(nameof(rows), "行数は 1 以上にしてください。");
            var cells = new LatticePoint[columns * rows][];
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    int cx = 2 * c + 1 + (r % 2) + offsetX;
                    int cy = 3 * r + 2 + offsetY;
                    cells[c + r * columns] = new[]
                    {
                        new LatticePoint(cx, cy - 2),
                        new LatticePoint(cx + 1, cy - 1),
                        new LatticePoint(cx + 1, cy + 1),
                        new LatticePoint(cx, cy + 2),
                        new LatticePoint(cx - 1, cy + 1),
                        new LatticePoint(cx - 1, cy - 1),
                    };
                }
            }
            return new Tiling(TileShape.Hexagon, columns, rows, Math.Sqrt(3.0) / 2.0, 0.5, cells);
        }
    }
}
