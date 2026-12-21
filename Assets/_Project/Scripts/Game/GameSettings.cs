using System;
using Mine3D.Core;
using UnityEngine;

namespace Mine3D.Game
{
    /// <summary>難易度。</summary>
    public enum DifficultyLevel
    {
        Beginner,
        Intermediate,
        Expert,
        Custom,
    }

    /// <summary>盤面の大きさと地雷数。</summary>
    public readonly struct BoardSize
    {
        public BoardSize(int columns, int rows, int mines)
        {
            Columns = columns;
            Rows = rows;
            Mines = mines;
        }

        public int Columns { get; }
        public int Rows { get; }
        public int Mines { get; }
        public int CellCount => Columns * Rows;
    }

    /// <summary>
    /// Config メニューで選ぶゲーム設定。PlayerPrefs に保存して次回起動時にも引き継ぐ。
    /// </summary>
    [Serializable]
    public sealed class GameSettings
    {
        public const int MinColumns = 2;
        public const int MaxColumns = 60;
        public const int MinRows = 2;
        public const int MaxRows = 40;
        public const float MinThickness = 0.05f;
        public const float MaxThickness = 2f;
        public const float MaxViewTilt = 70f;

        private const string PrefsKey = "Mine3D.GameSettings";

        // 地雷の密度（クラシックな正方形版の初級・中級・上級に合わせた値）
        private static readonly float[] Densities = { 10f / 81f, 40f / 256f, 99f / 480f };

        public TileShape shape = TileShape.Square;
        public NeighborMode neighborMode = NeighborMode.EdgeOrVertex;
        public DifficultyLevel difficulty = DifficultyLevel.Beginner;
        public int customColumns = 12;
        public int customRows = 10;
        public int customMines = 20;

        // ---- 見た目（ゲームを作り直さずに反映できる） ----

        /// <summary>未開封のマスの厚み（セルの大きさに対する比率）。</summary>
        public float thickness = 0.5f;

        /// <summary>カメラの傾き（度）。0 で真上から見下ろす。</summary>
        public float viewTilt = 35f;

        /// <summary>カーソルを合わせたマスの隣接マスを強調するか。</summary>
        public bool highlightNeighbors = true;

        /// <summary>
        /// 盤面のルール（形・隣接・大きさ・地雷数）が同じか。違う場合は新しいゲームが必要になる。
        /// </summary>
        public bool HasSameRules(GameSettings other)
        {
            if (other == null) return false;
            var a = Resolve();
            var b = other.Resolve();
            return shape == other.shape
                && GetEffectiveNeighborMode() == other.GetEffectiveNeighborMode()
                && a.Columns == b.Columns && a.Rows == b.Rows && a.Mines == b.Mines;
        }

        // 六角形はどちらの隣接定義でも同じなので、比較のときは区別しない
        private NeighborMode GetEffectiveNeighborMode() =>
            shape == TileShape.Hexagon ? NeighborMode.EdgeOnly : neighborMode;

        /// <summary>現在の設定から盤面の大きさと地雷数を決める。</summary>
        public BoardSize Resolve()
        {
            int columns;
            int rows;
            int mines;

            if (difficulty == DifficultyLevel.Custom)
            {
                columns = Mathf.Clamp(customColumns, MinColumns, MaxColumns);
                rows = Mathf.Clamp(customRows, MinRows, MaxRows);
                mines = customMines;
            }
            else
            {
                GetPresetSize(shape, difficulty, out columns, out rows);
                mines = Mathf.RoundToInt(columns * rows * Densities[(int)difficulty]);
            }

            mines = Mathf.Clamp(mines, 1, columns * rows - 1);
            thickness = Mathf.Clamp(thickness, MinThickness, MaxThickness);
            viewTilt = Mathf.Clamp(viewTilt, 0f, MaxViewTilt);
            return new BoardSize(columns, rows, mines);
        }

        /// <summary>
        /// 難易度ごとの盤面の大きさ。形ごとに、セル数が正方形版とほぼ同じで、
        /// 盤面全体の縦横比も近くなるように選んでいる。
        /// </summary>
        public static void GetPresetSize(TileShape shape, DifficultyLevel level, out int columns, out int rows)
        {
            switch (shape)
            {
                case TileShape.Triangle:
                    // 三角形は横に半マスずつ重なるので、列を多めにする
                    if (level == DifficultyLevel.Beginner) { columns = 13; rows = 7; }
                    else if (level == DifficultyLevel.Intermediate) { columns = 23; rows = 12; }
                    else { columns = 37; rows = 13; }
                    break;
                case TileShape.Hexagon:
                    if (level == DifficultyLevel.Beginner) { columns = 9; rows = 9; }
                    else if (level == DifficultyLevel.Intermediate) { columns = 16; rows = 16; }
                    else { columns = 26; rows = 18; }
                    break;
                default:
                    if (level == DifficultyLevel.Beginner) { columns = 9; rows = 9; }
                    else if (level == DifficultyLevel.Intermediate) { columns = 16; rows = 16; }
                    else { columns = 30; rows = 16; }
                    break;
            }
        }

        /// <summary>形と隣接定義の組み合わせで、内側のセルが持つ近傍の数。</summary>
        public static int GetNeighborCount(TileShape shape, NeighborMode mode)
        {
            switch (shape)
            {
                case TileShape.Triangle: return mode == NeighborMode.EdgeOnly ? 3 : 12;
                case TileShape.Hexagon: return 6;
                default: return mode == NeighborMode.EdgeOnly ? 4 : 8;
            }
        }

        public GameSettings Clone() => (GameSettings)MemberwiseClone();

        /// <summary>保存された設定を読む。無ければ fallback の複製を返す。</summary>
        public static GameSettings Load(GameSettings fallback)
        {
            var result = fallback != null ? fallback.Clone() : new GameSettings();
            if (!PlayerPrefs.HasKey(PrefsKey)) return result;

            try
            {
                JsonUtility.FromJsonOverwrite(PlayerPrefs.GetString(PrefsKey), result);
            }
            catch (ArgumentException)
            {
                // 壊れた保存データは無視して既定値を使う
                result = fallback != null ? fallback.Clone() : new GameSettings();
            }
            return result;
        }

        /// <summary>設定を保存する。</summary>
        public void Save()
        {
            PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }
    }
}
