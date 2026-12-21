using System.Linq;
using Mine3D.Core;
using NUnit.Framework;

namespace Mine3D.Core.Tests
{
    public class LayeredTopologyTests
    {
        private static LayeredTopology Create(TileShape shape, SolidNeighborMode mode, int columns = 8, int rows = 8, int layers = 3)
        {
            return new LayeredTopology(Tiling.Create(shape, columns, rows), layers, mode);
        }

        // 中央の層の内側のセル（立方体: 6/18/26、六角柱: 8/20/20）
        [TestCase(TileShape.Square, SolidNeighborMode.Face, 6)]
        [TestCase(TileShape.Square, SolidNeighborMode.FaceOrEdge, 18)]
        [TestCase(TileShape.Square, SolidNeighborMode.FaceEdgeOrVertex, 26)]
        [TestCase(TileShape.Hexagon, SolidNeighborMode.Face, 8)]
        [TestCase(TileShape.Hexagon, SolidNeighborMode.FaceOrEdge, 20)]
        [TestCase(TileShape.Hexagon, SolidNeighborMode.FaceEdgeOrVertex, 20)]
        public void InteriorCellInMiddleLayer_HasExpectedNeighborCount(TileShape shape, SolidNeighborMode mode, int expected)
        {
            var topology = Create(shape, mode);
            int planar = 4 + 4 * 8;
            Assert.AreEqual(expected, topology.GetNeighbors(topology.ToIndex(planar, 1)).Count);
            // 六角形はずれている行（奇数行）も確認する
            Assert.AreEqual(expected, topology.GetNeighbors(topology.ToIndex(4 + 5 * 8, 1)).Count);
        }

        // 一番手前の層は、片側の層が無いぶん少ない（立方体: 5/13/17、六角柱: 7/13/13）
        [TestCase(TileShape.Square, SolidNeighborMode.Face, 5)]
        [TestCase(TileShape.Square, SolidNeighborMode.FaceOrEdge, 13)]
        [TestCase(TileShape.Square, SolidNeighborMode.FaceEdgeOrVertex, 17)]
        [TestCase(TileShape.Hexagon, SolidNeighborMode.Face, 7)]
        [TestCase(TileShape.Hexagon, SolidNeighborMode.FaceOrEdge, 13)]
        [TestCase(TileShape.Hexagon, SolidNeighborMode.FaceEdgeOrVertex, 13)]
        public void InteriorCellInOuterLayer_HasFewerNeighbors(TileShape shape, SolidNeighborMode mode, int expected)
        {
            var topology = Create(shape, mode);
            Assert.AreEqual(expected, topology.GetNeighbors(topology.ToIndex(4 + 4 * 8, 0)).Count);
            Assert.AreEqual(expected, topology.GetNeighbors(topology.ToIndex(4 + 4 * 8, 2)).Count);
        }

        [Test]
        public void Cubes_AllMode_MatchesGridTopology()
        {
            var topology = Create(TileShape.Square, SolidNeighborMode.FaceEdgeOrVertex, 5, 4, 3);
            var grid = new GridTopology(5, 4, 3);
            Assert.AreEqual(grid.CellCount, topology.CellCount);
            for (int i = 0; i < grid.CellCount; i++)
            {
                CollectionAssert.AreEquivalent(grid.GetNeighbors(i), topology.GetNeighbors(i));
            }
        }

        [Test]
        public void FaceNeighbors_IncludeCellsDirectlyAboveAndBelow()
        {
            var topology = Create(TileShape.Hexagon, SolidNeighborMode.Face);
            int planar = 4 + 4 * 8;
            var neighbors = topology.GetNeighbors(topology.ToIndex(planar, 1));

            CollectionAssert.Contains(neighbors, topology.ToIndex(planar, 0));
            CollectionAssert.Contains(neighbors, topology.ToIndex(planar, 2));
            // 残りの 6 つは同じ層の、辺を共有する六角形
            Assert.AreEqual(6, neighbors.Count(n => topology.GetLayer(n) == 1));
        }

        [Test]
        public void LayerAndPlanarIndex_RoundTrip()
        {
            var topology = Create(TileShape.Square, SolidNeighborMode.Face, 6, 5, 3);
            for (int i = 0; i < topology.CellCount; i++)
            {
                Assert.AreEqual(i, topology.ToIndex(topology.GetPlanarIndex(i), topology.GetLayer(i)));
            }
        }

        [TestCase(TileShape.Square)]
        [TestCase(TileShape.Hexagon)]
        public void Neighbors_AreSymmetricAndNested(TileShape shape)
        {
            var face = Create(shape, SolidNeighborMode.Face, 5, 4);
            var edge = Create(shape, SolidNeighborMode.FaceOrEdge, 5, 4);
            var all = Create(shape, SolidNeighborMode.FaceEdgeOrVertex, 5, 4);
            for (int i = 0; i < all.CellCount; i++)
            {
                CollectionAssert.DoesNotContain(all.GetNeighbors(i), i);
                CollectionAssert.IsSubsetOf(face.GetNeighbors(i), edge.GetNeighbors(i));
                CollectionAssert.IsSubsetOf(edge.GetNeighbors(i), all.GetNeighbors(i));
                foreach (int n in all.GetNeighbors(i))
                {
                    CollectionAssert.Contains(all.GetNeighbors(n), i);
                }
            }
        }

        [TestCase(TileShape.Square, SolidNeighborMode.FaceEdgeOrVertex)]
        [TestCase(TileShape.Hexagon, SolidNeighborMode.Face)]
        [TestCase(TileShape.Hexagon, SolidNeighborMode.FaceOrEdge)]
        public void Board_PlaysOnLayeredBoards(TileShape shape, SolidNeighborMode mode)
        {
            var topology = Create(shape, mode);
            for (int seed = 0; seed < 30; seed++)
            {
                var board = new MinesweeperBoard(topology, 20, seed);
                int first = seed * 17 % topology.CellCount;
                board.Reveal(first);

                Assert.AreNotEqual(GameStatus.Lost, board.Status, $"seed={seed}");
                Assert.AreEqual(0, board.GetAdjacentMineCount(first), $"seed={seed}");
                Assert.AreEqual(20, Enumerable.Range(0, topology.CellCount).Count(board.IsMine));
            }
        }

        [Test]
        public void FloodFill_CrossesLayers()
        {
            // 地雷が 1 つだけなら、どこから開けても層をまたいで全部開く
            var topology = Create(TileShape.Hexagon, SolidNeighborMode.Face, 4, 4, 3);
            var board = MinesweeperBoard.CreateWithMines(topology, new[] { topology.ToIndex(0, 2) });
            board.Reveal(topology.ToIndex(15, 0));
            Assert.AreEqual(GameStatus.Won, board.Status);
        }
    }
}
