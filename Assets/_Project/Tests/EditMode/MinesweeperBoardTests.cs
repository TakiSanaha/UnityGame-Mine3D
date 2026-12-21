using System;
using System.Linq;
using Mine3D.Core;
using NUnit.Framework;

namespace Mine3D.Core.Tests
{
    public class MinesweeperBoardTests
    {
        // 3x3 の盤面で、右上 (2,0) だけが地雷のケースをよく使う
        //   y=0: . . *
        //   y=1: . . .
        //   y=2: . . .
        private static MinesweeperBoard CreateSmallBoard(out GridTopology grid)
        {
            grid = new GridTopology(3, 3);
            return MinesweeperBoard.CreateWithMines(grid, new[] { grid.ToIndex(2, 0) });
        }

        [Test]
        public void AdjacentMineCount_IsComputedFromMines()
        {
            var board = CreateSmallBoard(out var grid);
            Assert.AreEqual(1, board.GetAdjacentMineCount(grid.ToIndex(1, 0)));
            Assert.AreEqual(1, board.GetAdjacentMineCount(grid.ToIndex(1, 1)));
            Assert.AreEqual(0, board.GetAdjacentMineCount(grid.ToIndex(0, 2)));
        }

        [Test]
        public void RevealZero_FloodFillsAndWins()
        {
            var board = CreateSmallBoard(out var grid);
            var changed = board.Reveal(grid.ToIndex(0, 2));

            // 地雷以外の 8 マスがすべて連鎖で開く
            Assert.AreEqual(8, changed.Count);
            Assert.AreEqual(GameStatus.Won, board.Status);
            Assert.AreEqual(CellState.Hidden, board.GetState(grid.ToIndex(2, 0)));
        }

        [Test]
        public void RevealNumber_OpensOnlyThatCell()
        {
            var board = CreateSmallBoard(out var grid);
            var changed = board.Reveal(grid.ToIndex(1, 1));

            CollectionAssert.AreEqual(new[] { grid.ToIndex(1, 1) }, changed);
            Assert.AreEqual(GameStatus.Playing, board.Status);
        }

        [Test]
        public void RevealMine_Loses()
        {
            var board = CreateSmallBoard(out var grid);
            int mine = grid.ToIndex(2, 0);
            board.Reveal(mine);

            Assert.AreEqual(GameStatus.Lost, board.Status);
            Assert.AreEqual(mine, board.ExplodedIndex);
            Assert.IsTrue(board.IsGameOver);
        }

        [Test]
        public void NoActionsAfterGameOver()
        {
            var board = CreateSmallBoard(out var grid);
            board.Reveal(grid.ToIndex(2, 0));

            Assert.IsEmpty(board.Reveal(grid.ToIndex(0, 0)));
            Assert.IsFalse(board.ToggleFlag(grid.ToIndex(0, 0)));
        }

        [Test]
        public void ToggleFlag_UpdatesCountsAndBlocksReveal()
        {
            var board = CreateSmallBoard(out var grid);
            int cell = grid.ToIndex(2, 0);

            Assert.IsTrue(board.ToggleFlag(cell));
            Assert.AreEqual(CellState.Flagged, board.GetState(cell));
            Assert.AreEqual(1, board.FlagCount);
            Assert.AreEqual(0, board.RemainingMineEstimate);

            // 旗が立っているセルは開けられない
            Assert.IsEmpty(board.Reveal(cell));
            Assert.AreEqual(GameStatus.Ready, board.Status);

            Assert.IsTrue(board.ToggleFlag(cell));
            Assert.AreEqual(CellState.Hidden, board.GetState(cell));
            Assert.AreEqual(0, board.FlagCount);
        }

        [Test]
        public void ToggleFlag_OnRevealedCell_DoesNothing()
        {
            var board = CreateSmallBoard(out var grid);
            int cell = grid.ToIndex(1, 1);
            board.Reveal(cell);
            Assert.IsFalse(board.ToggleFlag(cell));
        }

        [Test]
        public void Chord_WithCorrectFlags_OpensNeighbors()
        {
            var board = CreateSmallBoard(out var grid);
            int center = grid.ToIndex(1, 1);
            board.Reveal(center);
            board.ToggleFlag(grid.ToIndex(2, 0));

            board.Chord(center);

            Assert.AreEqual(GameStatus.Won, board.Status);
        }

        [Test]
        public void Chord_WithoutEnoughFlags_DoesNothing()
        {
            var board = CreateSmallBoard(out var grid);
            int center = grid.ToIndex(1, 1);
            board.Reveal(center);

            Assert.IsEmpty(board.Chord(center));
            Assert.AreEqual(GameStatus.Playing, board.Status);
        }

        [Test]
        public void Chord_WithWrongFlag_Loses()
        {
            var board = CreateSmallBoard(out var grid);
            int center = grid.ToIndex(1, 1);
            board.Reveal(center);
            board.ToggleFlag(grid.ToIndex(0, 0)); // 間違った場所に旗

            board.Chord(center);

            Assert.AreEqual(GameStatus.Lost, board.Status);
            Assert.AreEqual(grid.ToIndex(2, 0), board.ExplodedIndex);
        }

        [Test]
        public void FirstReveal_IsAlwaysSafeAndOpensArea()
        {
            var grid = new GridTopology(9, 9);
            for (int seed = 0; seed < 200; seed++)
            {
                var board = new MinesweeperBoard(grid, 10, seed);
                int first = (seed * 7) % grid.CellCount;
                board.Reveal(first);

                Assert.AreNotEqual(GameStatus.Lost, board.Status, $"seed={seed}");
                Assert.IsFalse(board.IsMine(first));
                foreach (int n in grid.GetNeighbors(first))
                {
                    Assert.IsFalse(board.IsMine(n), $"seed={seed}: 初手の周囲に地雷がある");
                }
                Assert.AreEqual(0, board.GetAdjacentMineCount(first));
            }
        }

        [Test]
        public void RandomPlacement_HasExactMineCount()
        {
            var grid = new GridTopology(30, 16);
            var board = new MinesweeperBoard(grid, 99, 123);
            board.Reveal(0);

            int mines = Enumerable.Range(0, grid.CellCount).Count(board.IsMine);
            Assert.AreEqual(99, mines);
        }

        [Test]
        public void SameSeed_GivesSameLayout()
        {
            var grid = new GridTopology(16, 16);
            var a = new MinesweeperBoard(grid, 40, 42);
            var b = new MinesweeperBoard(grid, 40, 42);
            a.Reveal(100);
            b.Reveal(100);

            for (int i = 0; i < grid.CellCount; i++)
            {
                Assert.AreEqual(a.IsMine(i), b.IsMine(i));
            }
        }

        [Test]
        public void DenseBoard_FallsBackToExcludingOnlyFirstCell()
        {
            // 3x3 に地雷 8 個：初手の周囲まで除外すると置き場所が足りない
            var grid = new GridTopology(3, 3);
            var board = new MinesweeperBoard(grid, 8, 1);
            board.Reveal(grid.ToIndex(1, 1));

            Assert.AreEqual(GameStatus.Won, board.Status);
            Assert.AreEqual(8, board.GetAdjacentMineCount(grid.ToIndex(1, 1)));
        }

        [Test]
        public void Board3D_WorksWithSameRules()
        {
            var grid = new GridTopology(3, 3, 3);
            var board = MinesweeperBoard.CreateWithMines(grid, new[] { grid.ToIndex(2, 2, 2) });

            Assert.AreEqual(1, board.GetAdjacentMineCount(grid.ToIndex(1, 1, 1)));
            board.Reveal(grid.ToIndex(0, 0, 0));
            Assert.AreEqual(GameStatus.Won, board.Status);
        }

        [Test]
        public void InvalidArguments_Throw()
        {
            var grid = new GridTopology(3, 3);
            Assert.Throws<ArgumentOutOfRangeException>(() => new MinesweeperBoard(grid, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new MinesweeperBoard(grid, 9));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GridTopology(0, 3));
            Assert.Throws<ArgumentOutOfRangeException>(() => new MinesweeperBoard(grid, 1).Reveal(9));
        }
    }
}
