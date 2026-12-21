using System.Linq;
using Mine3D.Core;
using NUnit.Framework;

namespace Mine3D.Core.Tests
{
    public class GridTopologyTests
    {
        [Test]
        public void CellCount_IsProductOfSizes()
        {
            Assert.AreEqual(9 * 9, new GridTopology(9, 9).CellCount);
            Assert.AreEqual(4 * 5 * 6, new GridTopology(4, 5, 6).CellCount);
        }

        [Test]
        public void IndexAndCoordinates_RoundTrip()
        {
            var grid = new GridTopology(4, 5, 6);
            for (int i = 0; i < grid.CellCount; i++)
            {
                Assert.AreEqual(i, grid.ToIndex(grid.ToCoordinates(i)));
            }
        }

        [Test]
        public void Index_FirstDimensionChangesFastest()
        {
            var grid = new GridTopology(9, 9);
            Assert.AreEqual(1, grid.ToIndex(1, 0));
            Assert.AreEqual(9, grid.ToIndex(0, 1));
        }

        [TestCase(0, 0, 3)]   // 角
        [TestCase(4, 0, 5)]   // 辺
        [TestCase(4, 4, 8)]   // 内側
        public void Neighbors2D_CountDependsOnPosition(int x, int y, int expected)
        {
            var grid = new GridTopology(9, 9);
            Assert.AreEqual(expected, grid.GetNeighbors(grid.ToIndex(x, y)).Count);
        }

        [TestCase(0, 0, 0, 7)]    // 角
        [TestCase(1, 1, 1, 26)]   // 内側
        public void Neighbors3D_CountDependsOnPosition(int x, int y, int z, int expected)
        {
            var grid = new GridTopology(3, 3, 3);
            Assert.AreEqual(expected, grid.GetNeighbors(grid.ToIndex(x, y, z)).Count);
        }

        [Test]
        public void Neighbors_AreSymmetricAndExcludeSelf()
        {
            var grid = new GridTopology(5, 4, 3);
            for (int i = 0; i < grid.CellCount; i++)
            {
                var neighbors = grid.GetNeighbors(i);
                CollectionAssert.DoesNotContain(neighbors, i);
                Assert.AreEqual(neighbors.Count, neighbors.Distinct().Count());
                foreach (int n in neighbors)
                {
                    CollectionAssert.Contains(grid.GetNeighbors(n), i);
                }
            }
        }
    }
}
