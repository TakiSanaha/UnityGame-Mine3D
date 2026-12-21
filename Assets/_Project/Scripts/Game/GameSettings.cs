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

    /// <summary>盤面（空間）の大きさ。</summary>
    public enum SizePreset
    {
        Small,
        Medium,
        Large,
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

        /// <summary>横（列数）。</summary>
        public int Columns { get; }

        /// <summary>縦（行数）。</summary>
        public int Rows { get; }

        /// <summary>高さ（層の数。2D は 1）。</summary>
        public int Layers { get; }

        public int Mines { get; }
        public int CellCount => Columns * Rows * Layers;
    }

    /// <summary>
    /// Config メニューで選ぶゲーム設定。PlayerPrefs に保存して次回起動時にも引き継ぐ。
    /// 2D と 3D で形・大きさ・地雷の割合は別々に持つ（モードを切り替えても、それぞれの選択を覚えておく）。
    /// </summary>
    [Serializable]
    public sealed class GameSettings
    {
        public const int Min2D = 2;
        public const int Max2D = 60;
        public const int Min3D = 2;
        public const int Max3D = 24;
        public const float MinMineDensity = 0.01f;
        public const float MaxMineDensity = 0.4f;
        public const float MinThickness = 0.05f;
        public const float MaxThickness = 2f;
        public const float MaxViewTilt = 70f;
        public const float MaxLayerGap = 2f;

        private const string PrefsKey = "Mine3D.GameSettings";

        // プリセットの大きさ（小・中・大）
        private static readonly int[] PresetSizes2D = { 10, 20, 30 };
        private static readonly int[] PresetSizes3D = { 6, 12, 18 };

        // ---- ルール（変えると新しいゲームになる） ----

        public BoardDimension dimension = BoardDimension.Plane2D;

        /// <summary>2D のマスの形（Square または Hexagon）。</summary>
        public TileShape shape = TileShape.Square;

        /// <summary>3D のマスの形（Square = 互い違いの立方体、Hexagon = 六角柱）。</summary>
        public TileShape solidShape = TileShape.Hexagon;

        /// <summary>3D の隣接の定義（立方体で使う。六角柱は面のみで固定）。</summary>
        public SolidNeighborMode solidNeighborMode = SolidNeighborMode.Face;

        public SizePreset size2D = SizePreset.Small;
        public int customColumns2D = 15;
        public int customRows2D = 15;
        public float mineDensity2D = 0.15f;

        public SizePreset size3D = SizePreset.Small;
        public int customColumns3D = 8;
        public int customRows3D = 8;
        public int customLayers3D = 8;
        public float mineDensity3D = 0.08f;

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

        /// <summary>現在のモードの大きさの選択。</summary>
        public SizePreset ActiveSize => Is3D ? size3D : size2D;

        /// <summary>現在のモードの地雷の割合。</summary>
        public float ActiveMineDensity => Is3D ? mineDensity3D : mineDensity2D;

        /// <summary>2D の隣接の定義。正方形は頂点も含む 8 近傍、正六角形は 6 近傍（どちらの定義でも同じ）。</summary>
        public NeighborMode PlanarNeighborMode => NeighborMode.EdgeOrVertex;

        /// <summary>現在の設定から盤面の大きさと地雷数を決める（範囲外の値もここで補正する）。</summary>
        public BoardSize Resolve()
        {
            Normalize();

            int columns;
            int rows;
            int layers;
            if (Is3D)
            {
                if (size3D == SizePreset.Custom)
                {
                    columns = customColumns3D;
                    rows = customRows3D;
                    layers = customLayers3D;
                }
                else
                {
                    columns = rows = layers = PresetSizes3D[(int)size3D];
                }
            }
            else
            {
                layers = 1;
                if (size2D == SizePreset.Custom)
                {
                    columns = customColumns2D;
                    rows = customRows2D;
                }
                else
                {
                    columns = rows = PresetSizes2D[(int)size2D];
                }
            }

            int cells = columns * rows * layers;
            int mines = Mathf.Clamp(Mathf.RoundToInt(cells * ActiveMineDensity), 1, cells - 1);
            return new BoardSize(columns, rows, layers, mines);
        }

        /// <summary>プリセットの大きさの表示用の文字列（例: "10x10"、"6x6x6"）。</summary>
        public string DescribePreset(SizePreset preset)
        {
            if (preset == SizePreset.Custom) return "Custom";
            int n = (Is3D ? PresetSizes3D : PresetSizes2D)[(int)preset];
            return Is3D ? $"{n}x{n}x{n}" : $"{n}x{n}";
        }

        private void Normalize()
        {
            // 2D の三角形は廃止したので、古い保存データは正方形に読み替える。3D は立方体か六角柱のみ
            if (shape != TileShape.Square && shape != TileShape.Hexagon) shape = TileShape.Square;
            if (solidShape != TileShape.Square && solidShape != TileShape.Hexagon) solidShape = TileShape.Hexagon;

            customColumns2D = Mathf.Clamp(customColumns2D, Min2D, Max2D);
            customRows2D = Mathf.Clamp(customRows2D, Min2D, Max2D);
            customColumns3D = Mathf.Clamp(customColumns3D, Min3D, Max3D);
            customRows3D = Mathf.Clamp(customRows3D, Min3D, Max3D);
            customLayers3D = Mathf.Clamp(customLayers3D, Min3D, Max3D);
            mineDensity2D = Mathf.Clamp(mineDensity2D, MinMineDensity, MaxMineDensity);
            mineDensity3D = Mathf.Clamp(mineDensity3D, MinMineDensity, MaxMineDensity);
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
            return !Is3D || GetActiveNeighborCount() == other.GetActiveNeighborCount();
        }

        /// <summary>2D で、内側のセルが持つ近傍の数。</summary>
        public static int GetNeighborCount(TileShape shape) => shape == TileShape.Hexagon ? 6 : 8;

        /// <summary>
        /// 3D で、内側のセル（中間の層）が持つ近傍の数。
        /// - 互い違いの立方体（層ごとに半マス横にずらす）: 層内 6 ＋ 上下の層それぞれ 面 3・辺 2 → 面のみ 12、辺も含めて 16
        /// - 六角柱（層ごとに「3 マスが集まる角」の真上へ斜めにずらす）: 層内 6 ＋ 上下の層それぞれ 面 3 → 12
        ///   （上下の層には頂点だけで接するマスも 3 つずつあるが、数えない）
        /// </summary>
        public static int GetSolidNeighborCount(TileShape shape, SolidNeighborMode mode)
        {
            if (shape == TileShape.Hexagon) return 12;
            return mode == SolidNeighborMode.Face ? 12 : 16;
        }

        /// <summary>実際に盤面を作るときの 3D の隣接の定義（六角柱は面のみ、立方体は面のみか辺も含む）。</summary>
        public SolidNeighborMode EffectiveSolidNeighborMode =>
            solidShape == TileShape.Hexagon || solidNeighborMode == SolidNeighborMode.Face
                ? SolidNeighborMode.Face
                : SolidNeighborMode.FaceOrEdge;

        /// <summary>現在の設定で、内側のセルが持つ近傍の数。</summary>
        public int GetActiveNeighborCount() =>
            Is3D ? GetSolidNeighborCount(solidShape, solidNeighborMode) : GetNeighborCount(shape);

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
