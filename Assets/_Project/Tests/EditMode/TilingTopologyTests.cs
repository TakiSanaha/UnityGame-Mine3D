using System.Linq;
using Mine3D.Core;
using NUnit.Framework;

namespace Mine3D.Core.Tests
{
    public class TilingTopologyTests
    {
        private static int Index(Tiling tiling, int column, int row) => column + row * tiling.Columns;

        private static int NeighborCount(TileShape shape, NeighborMode mode, int columns, int rows, int column, int row)
        {
            var tiling = Tiling.Create(shape, columns, rows);
            return tiling.CreateTopology(mode).GetNeighbors(Index(tiling, column, row)).Count;
        }

        // ---- 内側のセルの近傍数（形と隣接定義の組み合わせ） ----

        [TestCase(TileShape.Square, NeighborMode.EdgeOnly, 4)]
        [TestCase(TileShape.Square, NeighborMode.EdgeOrVertex, 8)]
        [TestCase(TileShape.Triangle, NeighborMode.EdgeOnly, 3)]
        [TestCase(TileShape.Triangle, NeighborMode.EdgeOrVertex, 12)]
        [TestCase(TileShape.Hexagon, NeighborMode.EdgeOnly, 6)]
        [TestCase(TileShape.Hexagon, NeighborMode.EdgeOrVertex, 6)]
        public void InteriorCell_HasExpectedNeighborCount(TileShape shape, NeighborMode mode, int expected)
        {
            // 10x10 の中ほど。三角形は上向き (4,4)・下向き (5,4) の両方を確認する
            Assert.AreEqual(expected, NeighborCount(shape, mode, 10, 10, 4, 4));
            Assert.AreEqual(expected, NeighborCount(shape, mode, 10, 10, 5, 4));
            // 六角形は奇数行（ずれている行）も確認する
            Assert.AreEqual(expected, NeighborCount(shape, mode, 10, 10, 4, 5));
        }

        [Test]
        public void Square_EdgeOrVertex_MatchesGridTopology()
        {
            var tiling = Tiling.Create(TileShape.Square, 7, 5);
            var topology = tiling.CreateTopology(NeighborMode.EdgeOrVertex);
            var grid = new GridTopology(7, 5);
            for (int i = 0; i < grid.CellCount; i++)
            {
                CollectionAssert.AreEquivalent(grid.GetNeighbors(i), topology.GetNeighbors(i));
            }
        }

        [Test]
        public void Square_CornerCounts()
        {
            Assert.AreEqual(2, NeighborCount(TileShape.Square, NeighborMode.EdgeOnly, 5, 5, 0, 0));
            Assert.AreEqual(3, NeighborCount(TileShape.Square, NeighborMode.EdgeOrVertex, 5, 5, 0, 0));
        }

        [Test]
        public void Triangle_EdgeNeighbors_AreLeftRightAndVertical()
        {
            var tiling = Tiling.Create(TileShape.Triangle, 10, 10);
            var topology = tiling.CreateTopology(NeighborMode.EdgeOnly);

            // (4,4) は上向き: 左右と、下の行の同じ列（底辺を共有）
            CollectionAssert.AreEquivalent(
                new[] { Index(tiling, 3, 4), Index(tiling, 5, 4), Index(tiling, 4, 5) },
                topology.GetNeighbors(Index(tiling, 4, 4)));

            // (5,4) は下向き: 左右と、上の行の同じ列（上辺を共有）
            CollectionAssert.AreEquivalent(
                new[] { Index(tiling, 4, 4), Index(tiling, 6, 4), Index(tiling, 5, 3) },
                topology.GetNeighbors(Index(tiling, 5, 4)));
        }

        [Test]
        public void Triangle_VertexNeighbors_SpanThreeRows()
        {
            var tiling = Tiling.Create(TileShape.Triangle, 10, 10);
            var topology = tiling.CreateTopology(NeighborMode.EdgeOrVertex);

            // 上向き (4,4): 同じ行の左右 2 つずつ、上の行 3 つ、下の行 5 つ
            var neighbors = topology.GetNeighbors(Index(tiling, 4, 4));
            Assert.AreEqual(4, neighbors.Count(n => tiling.GetRow(n) == 4));
            Assert.AreEqual(3, neighbors.Count(n => tiling.GetRow(n) == 3));
            Assert.AreEqual(5, neighbors.Count(n => tiling.GetRow(n) == 5));
        }

        [Test]
        public void Hexagon_Neighbors_DependOnRowParity()
        {
            var tiling = Tiling.Create(TileShape.Hexagon, 10, 10);
            var topology = tiling.CreateTopology(NeighborMode.EdgeOnly);

            // 偶数行 (4,4): 上下の行は左寄り (3,4 列)
            CollectionAssert.AreEquivalent(
                new[]
                {
                    Index(tiling, 3, 4), Index(tiling, 5, 4),
                    Index(tiling, 3, 3), Index(tiling, 4, 3),
                    Index(tiling, 3, 5), Index(tiling, 4, 5),
                },
                topology.GetNeighbors(Index(tiling, 4, 4)));

            // 奇数行 (4,5): 上下の行は右寄り (4,5 列)
            CollectionAssert.AreEquivalent(
                new[]
                {
                    Index(tiling, 3, 5), Index(tiling, 5, 5),
                    Index(tiling, 4, 4), Index(tiling, 5, 4),
                    Index(tiling, 4, 6), Index(tiling, 5, 6),
                },
                topology.GetNeighbors(Index(tiling, 4, 5)));
        }

        [TestCase(TileShape.Square)]
        [TestCase(TileShape.Triangle)]
        [TestCase(TileShape.Hexagon)]
        public void Neighbors_AreSymmetricAndExcludeSelf(TileShape shape)
        {
            foreach (NeighborMode mode in new[] { NeighborMode.EdgeOnly, NeighborMode.EdgeOrVertex })
            {
                var topology = Tiling.Create(shape, 6, 5).CreateTopology(mode);
                for (int i = 0; i < topology.CellCount; i++)
                {
                    var neighbors = topology.GetNeighbors(i);
                    CollectionAssert.DoesNotContain(neighbors, i);
                    foreach (int n in neighbors)
                    {
                        CollectionAssert.Contains(topology.GetNeighbors(n), i);
                    }
                }
            }
        }

        [TestCase(TileShape.Square)]
        [TestCase(TileShape.Triangle)]
        [TestCase(TileShape.Hexagon)]
        public void EdgeNeighbors_AreSubsetOfVertexNeighbors(TileShape shape)
        {
            var tiling = Tiling.Create(shape, 6, 5);
            var edge = tiling.CreateTopology(NeighborMode.EdgeOnly);
            var vertex = tiling.CreateTopology(NeighborMode.EdgeOrVertex);
            for (int i = 0; i < tiling.CellCount; i++)
            {
                CollectionAssert.IsSubsetOf(edge.GetNeighbors(i), vertex.GetNeighbors(i));
            }
        }

        [TestCase(TileShape.Square, NeighborMode.EdgeOnly)]
        [TestCase(TileShape.Triangle, NeighborMode.EdgeOnly)]
        [TestCase(TileShape.Triangle, NeighborMode.EdgeOrVertex)]
        [TestCase(TileShape.Hexagon, NeighborMode.EdgeOnly)]
        public void Board_PlaysOnEveryTiling(TileShape shape, NeighborMode mode)
        {
            var topology = Tiling.Create(shape, 12, 10).CreateTopology(mode);
            for (int seed = 0; seed < 50; seed++)
            {
                var board = new MinesweeperBoard(topology, 15, seed);
                int first = seed * 13 % topology.CellCount;
                board.Reveal(first);

                Assert.AreNotEqual(GameStatus.Lost, board.Status, $"seed={seed}");
                Assert.AreEqual(0, board.GetAdjacentMineCount(first), $"seed={seed}");
                Assert.AreEqual(15, Enumerable.Range(0, topology.CellCount).Count(board.IsMine));
            }
        }

        [Test]
        public void Board_RevealingAllSafeCellsWins_OnTriangles()
        {
            var topology = Tiling.Create(TileShape.Triangle, 9, 6).CreateTopology(NeighborMode.EdgeOnly);
            var board = new MinesweeperBoard(topology, 8, 7);
            board.Reveal(0);
            for (int i = 0; i < topology.CellCount && !board.IsGameOver; i++)
            {
                if (!board.IsMine(i)) board.Reveal(i);
            }
            Assert.AreEqual(GameStatus.Won, board.Status);
        }

        [Test]
        public void StaggeredSquare_HasSixEdgeNeighborsAndNoVertexOnlyContacts()
        {
            var tiling = Tiling.Create(TileShape.StaggeredSquare, 8, 8);
            var edge = tiling.CreateTopology(NeighborMode.EdgeOnly);
            var vertex = tiling.CreateTopology(NeighborMode.EdgeOrVertex);

            Assert.AreEqual(6, edge.GetNeighbors(Index(tiling, 4, 4)).Count);
            Assert.AreEqual(6, edge.GetNeighbors(Index(tiling, 5, 4)).Count);
            for (int i = 0; i < tiling.CellCount; i++)
            {
                CollectionAssert.AreEquivalent(edge.GetNeighbors(i), vertex.GetNeighbors(i));
            }
        }
    }
}
