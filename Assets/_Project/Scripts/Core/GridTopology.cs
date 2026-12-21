using System;
using System.Collections.Generic;

namespace Mine3D.Core
{
    /// <summary>
    /// N 次元の直交格子。各セルは「全座標の差がそれぞれ -1..+1 以内」のセルと隣接する（ムーア近傍）。
    /// 2D なら最大 8 近傍、3D なら最大 26 近傍になる。
    /// インデックスと座標の対応は、先頭の次元ほど速く変化する（2D なら index = x + y * width）。
    /// </summary>
    public sealed class GridTopology : IBoardTopology
    {
        private readonly int[] _size;
        private readonly int[] _strides;
        private readonly int[][] _neighbors;

        /// <param name="size">各次元の大きさ。例: 2D なら (幅, 高さ)、3D なら (幅, 高さ, 奥行き)。</param>
        public GridTopology(params int[] size)
        {
            if (size == null || size.Length == 0)
                throw new ArgumentException("少なくとも 1 次元が必要です。", nameof(size));

            _size = (int[])size.Clone();
            _strides = new int[_size.Length];

            long count = 1;
            for (int d = 0; d < _size.Length; d++)
            {
                if (_size[d] <= 0)
                    throw new ArgumentOutOfRangeException(nameof(size), "各次元の大きさは 1 以上にしてください。");
                _strides[d] = (int)count;
                count *= _size[d];
                if (count > int.MaxValue)
                    throw new ArgumentOutOfRangeException(nameof(size), "セル数が大きすぎます。");
            }

            CellCount = (int)count;
            _neighbors = BuildNeighbors();
        }

        public int CellCount { get; }

        /// <summary>次元数（2D なら 2、3D なら 3）。</summary>
        public int Dimensions => _size.Length;

        /// <summary>指定次元の大きさ。</summary>
        public int GetSize(int dimension) => _size[dimension];

        public IReadOnlyList<int> GetNeighbors(int index)
        {
            ValidateIndex(index);
            return _neighbors[index];
        }

        /// <summary>座標からインデックスへ変換する。</summary>
        public int ToIndex(params int[] coordinates)
        {
            if (coordinates == null || coordinates.Length != _size.Length)
                throw new ArgumentException($"座標は {_size.Length} 次元で指定してください。", nameof(coordinates));

            int index = 0;
            for (int d = 0; d < _size.Length; d++)
            {
                if (coordinates[d] < 0 || coordinates[d] >= _size[d])
                    throw new ArgumentOutOfRangeException(nameof(coordinates), "座標が盤面の外です。");
                index += coordinates[d] * _strides[d];
            }
            return index;
        }

        /// <summary>インデックスから座標へ変換する。</summary>
        public int[] ToCoordinates(int index)
        {
            ValidateIndex(index);
            var coordinates = new int[_size.Length];
            for (int d = 0; d < _size.Length; d++)
            {
                coordinates[d] = index / _strides[d] % _size[d];
            }
            return coordinates;
        }

        private void ValidateIndex(int index)
        {
            if (index < 0 || index >= CellCount)
                throw new ArgumentOutOfRangeException(nameof(index), "セルのインデックスが範囲外です。");
        }

        private int[][] BuildNeighbors()
        {
            int dims = _size.Length;
            var result = new int[CellCount][];

            // -1/0/+1 の全組み合わせ（3^dims 通り）から「全部 0」を除いたものがオフセット
            var offsets = new List<int[]>();
            int combos = 1;
            for (int d = 0; d < dims; d++) combos *= 3;
            for (int c = 0; c < combos; c++)
            {
                var offset = new int[dims];
                int rest = c;
                bool allZero = true;
                for (int d = 0; d < dims; d++)
                {
                    offset[d] = rest % 3 - 1;
                    rest /= 3;
                    if (offset[d] != 0) allZero = false;
                }
                if (!allZero) offsets.Add(offset);
            }

            var neighbors = new List<int>(offsets.Count);
            for (int i = 0; i < CellCount; i++)
            {
                var origin = ToCoordinates(i);
                neighbors.Clear();
                foreach (var offset in offsets)
                {
                    int index = 0;
                    bool inside = true;
                    for (int d = 0; d < dims; d++)
                    {
                        int c = origin[d] + offset[d];
                        if (c < 0 || c >= _size[d])
                        {
                            inside = false;
                            break;
                        }
                        index += c * _strides[d];
                    }
                    if (inside) neighbors.Add(index);
                }
                result[i] = neighbors.ToArray();
            }
            return result;
        }
    }
}
