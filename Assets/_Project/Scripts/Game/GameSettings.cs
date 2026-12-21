using System;
using Mine3D.Core;
using UnityEngine;

namespace Mine3D.Game
{
    /// <summary>盤面の次元（モード）。</summary>
    public enum BoardDimension
    {
        /// <summary>一平面の 2D 盤面。</summary>
        Plane2D,

        /// <summary>平面を層として積み重ねた 3D 盤面。</summary>
        Layered3D,
    }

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
        public BoardSize(int columns, int rows, int layers, int mines)
        {
            Columns = columns;
            Rows = rows;
            Layers = layers;
            Mines = mines;
        }

        public int Columns { get; }
        public int Rows { get; }
        public int Layers { get; }
        public int Mines { get; }
        public int CellCount => Columns * Rows * Layers;
    }

    /// <summary>
    /// Config メニューで選ぶゲーム設定。PlayerPrefs に保存して次回起動時にも引き継ぐ。
    /// 2D と 3D で形・隣接の設定は別々に持つ（モードを切り替えても、それぞれの選択を覚えておく）。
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
        public const float MaxLayerGap = 2f;

        private const string PrefsKey = "Mine3D.GameSettings";

        // 地雷の密度。2D はクラシックな正方形版の初級・中級・上級に合わせた値。
        // 3D は 1 マスの近傍が多く数字が大きくなりやすいので、低めにしている。
        private static readonly float[] Densities2D = { 10f / 81f, 40f / 256f, 99f / 480f };
        private static readonly float[] Densities3D = { 0.07f, 0.10f, 0.13f };

        // ---- ルール（変えると新しいゲームになる） ----

        public BoardDimension dimension = BoardDimension.Plane2D;

        /// <summary>2D のマスの形。</summary>
        public TileShape shape = TileShape.Square;

        /// <summary>2D の隣接の定義。</summary>
        public NeighborMode neighborMode = NeighborMode.EdgeOrVertex;

        /// <summary>3D のマスの形（Square = 互い違いの立方体、Hexagon = 六角柱。三角形は使わない）。</summary>
        public TileShape solidShape = TileShape.Hexagon;

        /// <summary>3D の隣接の定義。</summary>
        public SolidNeighborMode solidNeighborMode = SolidNeighborMode.Face;

        /// <summary>3D の層の数。</summary>
        public int layers = 3;

        public DifficultyLevel difficulty = DifficultyLevel.Beginner;
        public int customColumns = 12;
        public int customRows = 10;
        public int customMines = 20;

        // ---- 見た目（ゲームを作り直さずに反映できる） ----

        /// <summary>2D: 未開封のマスの厚み（セルの大きさに対する比率）。</summary>
        public float thickness = 0.5f;

        /// <summary>3D: 層と層のすき間（マスの高さに対する比率）。</summary>
        public float layerGap = 0.6f;

        /// <summary>カメラの傾き（度）。0 で真上から見下ろす。</summary>
        public float viewTilt = 35f;

        /// <summary>カーソルを合わせたマスの隣接マスを強調するか。</summary>
        public bool highlightNeighbors = true;

        public bool Is3D => dimension == BoardDimension.Layered3D;

        /// <summary>現在のモードで使うマスの形。</summary>
        public TileShape ActiveShape => Is3D ? solidShape : shape;

        /// <summary>現在の設定から盤面の大きさと地雷数を決める（範囲外の値もここで補正する）。</summary>
        public BoardSize Resolve()
        {
            Normalize();

            int columns;
            int rows;
            int layerCount = Is3D ? layers : 1;
            int mines;

            if (difficulty == DifficultyLevel.Custom)
            {
                columns = Mathf.Clamp(customColumns, MinColumns, MaxColumns);
                rows = Mathf.Clamp(customRows, MinRows, MaxRows);
                mines = customMines;
            }
            else
            {
                GetPresetSize(dimension, ActiveShape, difficulty, out columns, out rows);
                float density = (Is3D ? Densities3D : Densities2D)[(int)difficulty];
                mines = Mathf.RoundToInt(columns * rows * layerCount * density);
            }

            mines = Mathf.Clamp(mines, 1, columns * rows * layerCount - 1);
            return new BoardSize(columns, rows, layerCount, mines);
        }

        private void Normalize()
        {
            if (solidShape == TileShape.Triangle) solidShape = TileShape.Hexagon;
            layers = Mathf.Clamp(layers, 1, 10);
            thickness = Mathf.Clamp(thickness, MinThickness, MaxThickness);
            layerGap = Mathf.Clamp(layerGap, 0f, MaxLayerGap);
            viewTilt = Mathf.Clamp(viewTilt, 0f, MaxViewTilt);
        }

        /// <summary>
        /// 盤面のルール（モード・形・隣接・大きさ・地雷数）が同じか。違う場合は新しいゲームが必要になる。
        /// </summary>
        public bool HasSameRules(GameSettings other)
        {
            if (other == null) return false;
            var a = Resolve();
            var b = other.Resolve();
            if (dimension != other.dimension || ActiveShape != other.ActiveShape) return false;
            if (a.Columns != b.Columns || a.Rows != b.Rows || a.Layers != b.Layers || a.Mines != b.Mines) return false;
            return Is3D
                ? GetSolidNeighborModeKey() == other.GetSolidNeighborModeKey()
                : GetPlanarNeighborModeKey() == other.GetPlanarNeighborModeKey();
        }

        // 六角形は辺・頂点のどちらでも同じ近傍になるので、比較のときは区別しない
        private NeighborMode GetPlanarNeighborModeKey() =>
            shape == TileShape.Hexagon ? NeighborMode.EdgeOnly : neighborMode;

        // 六角柱は「面か辺」と「すべて」が同じ近傍になるので、比較のときは区別しない
        private SolidNeighborMode GetSolidNeighborModeKey() =>
            solidShape == TileShape.Hexagon && solidNeighborMode == SolidNeighborMode.FaceEdgeOrVertex
                ? SolidNeighborMode.FaceOrEdge
                : solidNeighborMode;

        /// <summary>
        /// 難易度ごとの盤面の大きさ（1 層あたり）。2D は形ごとに、セル数が正方形版とほぼ同じで、
        /// 盤面全体の縦横比も近くなるように選んでいる。3D は 3 層ぶんで百〜三百マス程度になる大きさ。
        /// </summary>
        public static void GetPresetSize(BoardDimension dimension, TileShape shape, DifficultyLevel level, out int columns, out int rows)
        {
            if (dimension == BoardDimension.Layered3D)
            {
                if (level == DifficultyLevel.Beginner) { columns = 6; rows = 6; }
                else if (level == DifficultyLevel.Intermediate) { columns = 8; rows = 8; }
                else { columns = 11; rows = 10; }
                return;
            }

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

        /// <summary>2D で、形と隣接定義の組み合わせから内側のセルが持つ近傍の数。</summary>
        public static int GetNeighborCount(TileShape shape, NeighborMode mode)
        {
            switch (shape)
            {
                case TileShape.Triangle: return mode == NeighborMode.EdgeOnly ? 3 : 12;
                case TileShape.Hexagon: return 6;
                default: return mode == NeighborMode.EdgeOnly ? 4 : 8;
            }
        }

        /// <summary>
        /// 3D で、形と隣接定義の組み合わせから内側のセル（中間の層）が持つ近傍の数。
        /// 立方体は互い違いに並べる（層内 6 ＋ 上下の層それぞれ 面 2・辺 2・頂点 4）。
        /// </summary>
        public static int GetSolidNeighborCount(TileShape shape, SolidNeighborMode mode)
        {
            if (shape == TileShape.Hexagon) return mode == SolidNeighborMode.Face ? 8 : 20;
            switch (mode)
            {
                case SolidNeighborMode.Face: return 10;
                case SolidNeighborMode.FaceOrEdge: return 14;
                default: return 22;
            }
        }

        /// <summary>現在の設定で、内側のセルが持つ近傍の数。</summary>
        public int GetActiveNeighborCount() =>
            Is3D ? GetSolidNeighborCount(solidShape, solidNeighborMode) : GetNeighborCount(shape, neighborMode);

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
