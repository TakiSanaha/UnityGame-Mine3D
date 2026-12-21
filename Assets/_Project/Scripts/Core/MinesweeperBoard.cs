using System;
using System.Collections.Generic;

namespace Mine3D.Core
{
    /// <summary>
    /// マインスイーパの盤面とルール。Unity に依存しない純粋な C# で、
    /// 盤面の形（2D / 3D など）は <see cref="IBoardTopology"/> に任せている。
    ///
    /// 主なルール:
    /// - 地雷は最初にセルを開けたときに配置する（初手とその周囲には置かない＝初手で負けない）。
    /// - 周囲に地雷が 0 個のセルを開けると、周囲も連鎖して開く。
    /// - 開封済みの数字セルに対し、周囲の旗の数が数字と一致していれば、残りの周囲をまとめて開ける（コード）。
    /// - 地雷以外をすべて開ければ勝ち、地雷を開けたら負け。
    /// </summary>
    public sealed class MinesweeperBoard
    {
        private readonly IBoardTopology _topology;
        private readonly Random _random;
        private readonly bool[] _mines;
        private readonly int[] _adjacentMines;
        private readonly CellState[] _states;
        private int _revealedSafeCells;

        /// <summary>
        /// 地雷をランダムに配置する盤面を作る（配置は最初の <see cref="Reveal"/> のとき）。
        /// </summary>
        /// <param name="topology">盤面の形。</param>
        /// <param name="mineCount">地雷の数（1 以上、セル数未満）。</param>
        /// <param name="seed">乱数シード。null なら毎回ランダム。同じシードなら同じ配置になる。</param>
        public MinesweeperBoard(IBoardTopology topology, int mineCount, int? seed = null)
        {
            _topology = topology ?? throw new ArgumentNullException(nameof(topology));
            if (mineCount < 1 || mineCount >= topology.CellCount)
                throw new ArgumentOutOfRangeException(nameof(mineCount), "地雷の数は 1 以上、セル数未満にしてください。");

            MineCount = mineCount;
            _random = seed.HasValue ? new Random(seed.Value) : new Random();
            _mines = new bool[topology.CellCount];
            _adjacentMines = new int[topology.CellCount];
            _states = new CellState[topology.CellCount];
            Status = GameStatus.Ready;
        }

        /// <summary>
        /// 地雷の位置を明示して盤面を作る（テストやデバッグ用）。この場合、初手保護は働かない。
        /// </summary>
        public static MinesweeperBoard CreateWithMines(IBoardTopology topology, IEnumerable<int> mineIndices)
        {
            if (topology == null) throw new ArgumentNullException(nameof(topology));
            if (mineIndices == null) throw new ArgumentNullException(nameof(mineIndices));

            var unique = new HashSet<int>(mineIndices);
            foreach (int index in unique)
            {
                if (index < 0 || index >= topology.CellCount)
                    throw new ArgumentOutOfRangeException(nameof(mineIndices), "地雷の位置が盤面の外です。");
            }

            var board = new MinesweeperBoard(topology, unique.Count, 0);
            board.PlaceMines(unique);
            return board;
        }

        /// <summary>盤面の形。</summary>
        public IBoardTopology Topology => _topology;

        /// <summary>セルの総数。</summary>
        public int CellCount => _topology.CellCount;

        /// <summary>地雷の総数。</summary>
        public int MineCount { get; }

        /// <summary>立っている旗の数。</summary>
        public int FlagCount { get; private set; }

        /// <summary>残り地雷数の目安（地雷数 − 旗の数）。旗を立てすぎると負になる。</summary>
        public int RemainingMineEstimate => MineCount - FlagCount;

        /// <summary>ゲームの進行状態。</summary>
        public GameStatus Status { get; private set; }

        /// <summary>ゲームが終わっているか（勝ち・負けのどちらか）。</summary>
        public bool IsGameOver => Status == GameStatus.Won || Status == GameStatus.Lost;

        /// <summary>地雷がすでに配置されているか。</summary>
        public bool MinesPlaced { get; private set; }

        /// <summary>負けたときに開けてしまった地雷のインデックス。それ以外は -1。</summary>
        public int ExplodedIndex { get; private set; } = -1;

        /// <summary>セルの状態。</summary>
        public CellState GetState(int index)
        {
            ValidateIndex(index);
            return _states[index];
        }

        /// <summary>そのセルが地雷か。地雷配置前は常に false。</summary>
        public bool IsMine(int index)
        {
            ValidateIndex(index);
            return _mines[index];
        }

        /// <summary>周囲の地雷数。地雷配置前は常に 0。</summary>
        public int GetAdjacentMineCount(int index)
        {
            ValidateIndex(index);
            return _adjacentMines[index];
        }

        /// <summary>周囲に立っている旗の数。</summary>
        public int GetAdjacentFlagCount(int index)
        {
            ValidateIndex(index);
            int count = 0;
            foreach (int n in _topology.GetNeighbors(index))
            {
                if (_states[n] == CellState.Flagged) count++;
            }
            return count;
        }

        /// <summary>
        /// セルを開ける。開封済み・旗付き・ゲーム終了後は何もしない。
        /// </summary>
        /// <returns>状態が変わったセルのインデックス（表示の更新用）。</returns>
        public IReadOnlyList<int> Reveal(int index)
        {
            ValidateIndex(index);
            var changed = new List<int>();
            if (IsGameOver || _states[index] != CellState.Hidden) return changed;

            if (!MinesPlaced) PlaceMinesRandomly(index);

            RevealInternal(index, changed);
            return changed;
        }

        /// <summary>
        /// 開封済みの数字セルの周囲をまとめて開ける（コード）。
        /// 周囲の旗の数が数字と一致しているときだけ動作する。旗の位置が間違っていれば負けになる。
        /// </summary>
        /// <returns>状態が変わったセルのインデックス。</returns>
        public IReadOnlyList<int> Chord(int index)
        {
            ValidateIndex(index);
            var changed = new List<int>();
            if (IsGameOver || _states[index] != CellState.Revealed) return changed;
            if (_adjacentMines[index] == 0) return changed;
            if (GetAdjacentFlagCount(index) != _adjacentMines[index]) return changed;

            foreach (int n in _topology.GetNeighbors(index))
            {
                if (IsGameOver) break;
                if (_states[n] == CellState.Hidden) RevealInternal(n, changed);
            }
            return changed;
        }

        /// <summary>
        /// 未開封セルの旗を付け外しする。開封済み・ゲーム終了後は何もしない。
        /// </summary>
        /// <returns>状態が変わったら true。</returns>
        public bool ToggleFlag(int index)
        {
            ValidateIndex(index);
            if (IsGameOver) return false;

            switch (_states[index])
            {
                case CellState.Hidden:
                    _states[index] = CellState.Flagged;
                    FlagCount++;
                    return true;
                case CellState.Flagged:
                    _states[index] = CellState.Hidden;
                    FlagCount--;
                    return true;
                default:
                    return false;
            }
        }

        private void RevealInternal(int start, List<int> changed)
        {
            if (_mines[start])
            {
                _states[start] = CellState.Revealed;
                changed.Add(start);
                ExplodedIndex = start;
                Status = GameStatus.Lost;
                return;
            }

            // 幅優先で連鎖オープン（再帰だと大きな盤面でスタックが深くなるため）
            var queue = new Queue<int>();
            Open(start, changed);
            queue.Enqueue(start);

            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                if (_adjacentMines[current] != 0) continue;

                foreach (int n in _topology.GetNeighbors(current))
                {
                    if (_states[n] != CellState.Hidden || _mines[n]) continue;
                    Open(n, changed);
                    queue.Enqueue(n);
                }
            }

            if (_revealedSafeCells == CellCount - MineCount)
            {
                Status = GameStatus.Won;
            }
        }

        private void Open(int index, List<int> changed)
        {
            _states[index] = CellState.Revealed;
            _revealedSafeCells++;
            changed.Add(index);
            if (Status == GameStatus.Ready) Status = GameStatus.Playing;
        }

        private void PlaceMinesRandomly(int firstIndex)
        {
            // 初手のセルとその周囲は地雷を置かない（置き場所が足りなければ初手のセルだけ除外）
            var excluded = new HashSet<int> { firstIndex };
            foreach (int n in _topology.GetNeighbors(firstIndex)) excluded.Add(n);
            if (CellCount - excluded.Count < MineCount)
            {
                excluded.Clear();
                excluded.Add(firstIndex);
            }

            var candidates = new List<int>(CellCount);
            for (int i = 0; i < CellCount; i++)
            {
                if (!excluded.Contains(i)) candidates.Add(i);
            }

            // Fisher–Yates で先頭 MineCount 個を選ぶ
            for (int i = 0; i < MineCount; i++)
            {
                int j = _random.Next(i, candidates.Count);
                int tmp = candidates[i];
                candidates[i] = candidates[j];
                candidates[j] = tmp;
            }

            PlaceMines(candidates.GetRange(0, MineCount));
        }

        private void PlaceMines(IEnumerable<int> mineIndices)
        {
            foreach (int index in mineIndices)
            {
                _mines[index] = true;
            }
            for (int i = 0; i < CellCount; i++)
            {
                int count = 0;
                foreach (int n in _topology.GetNeighbors(i))
                {
                    if (_mines[n]) count++;
                }
                _adjacentMines[i] = count;
            }
            MinesPlaced = true;
        }

        private void ValidateIndex(int index)
        {
            if (index < 0 || index >= CellCount)
                throw new ArgumentOutOfRangeException(nameof(index), "セルのインデックスが範囲外です。");
        }
    }
}
