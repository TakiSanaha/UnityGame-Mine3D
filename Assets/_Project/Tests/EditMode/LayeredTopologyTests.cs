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

        // ---- 互い違いの立方体（層内は 1 列おきに半マス縦にずらし、層ごとに半マス横にずらす） ----

        private static LayeredTopology CreateStaggered(SolidNeighborMode mode, int columns = 8, int rows = 8, int layers = 3)
        {
            var tilings = new Tiling[layers];
            for (int layer = 0; layer < layers; layer++)
            {
                tilings[layer] = Tiling.Create(TileShape.StaggeredSquare, columns, rows, layer % 2);
            }
            return new LayeredTopology(tilings, mode);
        }

        // 中間の層: 層内 6（面）＋ 上下の層それぞれ 面 3・辺 2。頂点だけで接するマスはない
        [TestCase(SolidNeighborMode.Face, 12)]
        [TestCase(SolidNeighborMode.FaceOrEdge, 16)]
        [TestCase(SolidNeighborMode.FaceEdgeOrVertex, 16)]
        public void StaggeredCubes_MiddleLayer_NeighborCounts(SolidNeighborMode mode, int expected)
        {
            var topology = CreateStaggered(mode);
            // ずれていない列・ずれた列の両方を確認する
            Assert.AreEqual(expected, topology.GetNeighbors(topology.ToIndex(4 + 3 * 8, 1)).Count);
            Assert.AreEqual(expected, topology.GetNeighbors(topology.ToIndex(5 + 3 * 8, 1)).Count);
        }

        // 一番手前・一番奥の層: 層内 6 ＋ 片側の層の 面 3・辺 2
        [TestCase(SolidNeighborMode.Face, 9)]
        [TestCase(SolidNeighborMode.FaceOrEdge, 11)]
        [TestCase(SolidNeighborMode.FaceEdgeOrVertex, 11)]
        public void StaggeredCubes_OuterLayer_NeighborCounts(SolidNeighborMode mode, int expected)
        {
            var topology = CreateStaggered(mode);
            Assert.AreEqual(expected, topology.GetNeighbors(topology.ToIndex(4 + 3 * 8, 0)).Count);
            Assert.AreEqual(expected, topology.GetNeighbors(topology.ToIndex(5 + 3 * 8, 2)).Count);
        }

        [Test]
        public void StaggeredCubes_HaveNoVertexOnlyContactsAnywhere()
        {
            var edge = CreateStaggered(SolidNeighborMode.FaceOrEdge, 6, 5);
            var vertex = CreateStaggered(SolidNeighborMode.FaceEdgeOrVertex, 6, 5);
            for (int i = 0; i < edge.CellCount; i++)
            {
                CollectionAssert.AreEquivalent(edge.GetNeighbors(i), vertex.GetNeighbors(i));
            }
        }

        [Test]
        public void StaggeredCubes_WithinLayer_SixFaceNeighbors()
        {
            var topology = CreateStaggered(SolidNeighborMode.Face);
            int index = topology.ToIndex(4 + 3 * 8, 1);
            Assert.AreEqual(6, topology.GetNeighbors(index).Count(n => topology.GetLayer(n) == 1));
        }

        [Test]
        public void StaggeredCubes_FaceNeighborsInOtherLayers_ComeFromTwoAdjacentColumns()
        {
            var topology = CreateStaggered(SolidNeighborMode.Face);
            int index = topology.ToIndex(4 + 3 * 8, 1);
            foreach (int layer in new[] { 0, 2 })
            {
                var others = topology.GetNeighbors(index).Where(n => topology.GetLayer(n) == layer).ToList();
                Assert.AreEqual(3, others.Count, $"layer={layer}");
                // 半マス横にずれているので、上下の層では隣り合う 2 列にまたがって重なる
                var columns = others.Select(n => topology.GetPlanarIndex(n) % 8).Distinct().OrderBy(c => c).ToList();
                Assert.AreEqual(2, columns.Count, $"layer={layer}");
                Assert.AreEqual(1, columns[1] - columns[0], $"layer={layer}");
            }
        }

        [Test]
        public void StaggeredCubes_LayersAreShiftedByHalfACell()
        {
            var even = Tiling.Create(TileShape.StaggeredSquare, 4, 4, 0);
            var odd = Tiling.Create(TileShape.StaggeredSquare, 4, 4, 1);
            // x は半マス単位。phase 1 の層は 1 単位（半マス）右にずれる
            Assert.AreEqual(0, even.GetVertices(0)[0].X);
            Assert.AreEqual(1, odd.GetVertices(0)[0].X);
            // 縦のずれ（1 列おきに半マス）はどの層でも同じ
            Assert.AreEqual(even.GetVertices(1)[0].Y, odd.GetVertices(1)[0].Y);
        }

        [Test]
        public void StaggeredCubes_AreSymmetricAndPlayable()
        {
            var topology = CreateStaggered(SolidNeighborMode.FaceOrEdge, 6, 5);
            for (int i = 0; i < topology.CellCount; i++)
            {
                foreach (int n in topology.GetNeighbors(i))
                {
                    CollectionAssert.Contains(topology.GetNeighbors(n), i);
                }
            }

            var board = new MinesweeperBoard(CreateStaggered(SolidNeighborMode.Face), 15, 3);
            board.Reveal(40);
            Assert.AreNotEqual(GameStatus.Lost, board.Status);
        }

        [Test]
        public void LatticePointsInPolygon_IncludesBoundaryAndInterior()
        {
            var square = new[] { new LatticePoint(0, 0), new LatticePoint(2, 0), new LatticePoint(2, 2), new LatticePoint(0, 2) };
            Assert.AreEqual(9, LayeredTopology.LatticePointsInPolygon(square).Count);
        }

        // ---- ずらした六角柱（層ごとに、中心が下の層の「3 マスが集まる角」の真上に来るよう斜めにずらす） ----

        private static LayeredTopology CreateShiftedHex(SolidNeighborMode mode, int columns = 8, int rows = 8, int layers = 3)
        {
            var tilings = new Tiling[layers];
            for (int layer = 0; layer < layers; layer++)
            {
                tilings[layer] = Tiling.Create(TileShape.Hexagon, columns, rows, layer % 2);
            }
            return new LayeredTopology(tilings, mode);
        }

        // 中間の層: 層内 6 ＋ 上下の層それぞれ 3（面の 1/3 ずつが重なる）
        [TestCase(SolidNeighborMode.Face, 12)]
        [TestCase(SolidNeighborMode.FaceOrEdge, 12)]
        [TestCase(SolidNeighborMode.FaceEdgeOrVertex, 18)] // 上下それぞれ 3 マスと頂点だけで接する
        public void ShiftedHex_MiddleLayer_NeighborCounts(SolidNeighborMode mode, int expected)
        {
            var topology = CreateShiftedHex(mode);
            Assert.AreEqual(expected, topology.GetNeighbors(topology.ToIndex(4 + 4 * 8, 1)).Count);
            Assert.AreEqual(expected, topology.GetNeighbors(topology.ToIndex(4 + 5 * 8, 1)).Count);
        }

        [Test]
        public void ShiftedHex_OuterLayer_HasNineNeighbors()
        {
            var topology = CreateShiftedHex(SolidNeighborMode.Face);
            Assert.AreEqual(9, topology.GetNeighbors(topology.ToIndex(4 + 4 * 8, 0)).Count);
            Assert.AreEqual(9, topology.GetNeighbors(topology.ToIndex(4 + 4 * 8, 2)).Count);
        }

        [Test]
        public void ShiftedHex_OtherLayers_ThreeCellsMeetingAtOneCorner()
        {
            // 上下の層で重なる 3 マスは、1 つの角に集まる 3 マス（互いに隣り合っている）
            var topology = CreateShiftedHex(SolidNeighborMode.Face);
            int index = topology.ToIndex(4 + 4 * 8, 1);
            foreach (int layer in new[] { 0, 2 })
            {
                var others = topology.GetNeighbors(index).Where(n => topology.GetLayer(n) == layer).ToList();
                Assert.AreEqual(3, others.Count, $"layer={layer}");
                foreach (int a in others)
                {
                    foreach (int b in others)
                    {
                        if (a != b) CollectionAssert.Contains(topology.GetNeighbors(a), b);
                    }
                }
            }
        }

        [Test]
        public void ShiftedHex_AreSymmetricAndPlayable()
        {
            var topology = CreateShiftedHex(SolidNeighborMode.Face, 6, 6, 4);
            for (int i = 0; i < topology.CellCount; i++)
            {
                foreach (int n in topology.GetNeighbors(i))
                {
                    CollectionAssert.Contains(topology.GetNeighbors(n), i);
                }
            }

            var board = new MinesweeperBoard(topology, 15, 5);
            board.Reveal(50);
            Assert.AreNotEqual(GameStatus.Lost, board.Status);
        }
    }
}
