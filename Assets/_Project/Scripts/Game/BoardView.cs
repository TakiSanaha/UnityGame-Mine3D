using System.Collections.Generic;
using Mine3D.Core;
using UnityEngine;

namespace Mine3D.Game
{
    /// <summary>
    /// 盤面全体の見た目。敷き詰め（Tiling）の各セルを角柱として並べ、
    /// MinesweeperBoard の状態に合わせて各セルの見た目を決める。
    ///
    /// - 2D: 1 枚の平面。角柱の厚みは Config の Thickness で決まる。
    /// - 3D: 同じ平面を層として積み重ねる。マスの高さは形で決まる（立方体は辺と同じ、六角柱は辺の 2 倍）。
    ///   層 0 が最も手前（カメラ側）。特定の層にフォーカスすると、それ以外の層は小さく表示して奥が見えるようにする。
    ///
    /// 盤面の基準面（一番奥の層の底面）は z = 0 で、マスはカメラ側（-Z 方向）へ伸びる。
    /// </summary>
    public sealed class BoardView : MonoBehaviour
    {
        [Header("レイアウト（辺の長さ。面積がおおよそそろうように調整）")]
        [SerializeField] private float squareSide = 1f;
        [SerializeField] private float triangleSide = 1.5f;
        [SerializeField] private float hexagonSide = 0.62f;

        [SerializeField, Tooltip("セル同士のすき間（ワールド単位）")]
        private float gap = 0.08f;

        [SerializeField, Range(0.5f, 2f), Tooltip("数字の大きさ（セルの内接円に対する比率）")]
        private float labelRatio = 1.2f;

        [SerializeField, Range(0.2f, 1f), Tooltip("側面の明るさ（上面の色に対する比率）")]
        private float sideShade = 0.6f;

        [Header("3D の層フォーカス")]
        [SerializeField, Range(0.1f, 1f), Tooltip("フォーカス外の層のマスの大きさ（通常の大きさに対する比率）")]
        private float ghostScale = 0.3f;

        [SerializeField, Range(0.1f, 1f), Tooltip("フォーカス外の層で、強調中の隣接マスの大きさ")]
        private float ghostHighlightScale = 0.5f;

        [SerializeField, Range(0.1f, 1f), Tooltip("フォーカス外の層のマスの明るさ")]
        private float ghostBrightness = 0.55f;

        [Header("色")]
        [SerializeField] private Color hiddenColor = new Color(0.45f, 0.53f, 0.66f);
        [SerializeField] private Color hiddenHoverColor = new Color(0.60f, 0.69f, 0.82f);
        [SerializeField] private Color flaggedColor = new Color(0.95f, 0.62f, 0.20f);
        [SerializeField] private Color revealedColor = new Color(0.88f, 0.88f, 0.85f);
        [SerializeField] private Color revealedHoverColor = new Color(0.95f, 0.95f, 0.92f);
        [SerializeField] private Color explodedColor = new Color(0.90f, 0.20f, 0.20f);
        [SerializeField] private Color mineColor = new Color(0.72f, 0.45f, 0.45f);

        [Header("隣接マスの強調（カーソルを合わせたマスの近傍）")]
        [SerializeField] private Color hiddenNeighborColor = new Color(0.36f, 0.70f, 0.68f);
        [SerializeField] private Color flaggedNeighborColor = new Color(1.00f, 0.78f, 0.42f);
        [SerializeField] private Color revealedNeighborColor = new Color(0.74f, 0.92f, 0.88f);

        // 2D: 開封済みのマスの厚み（未開封の厚みに対する比率と下限）。開けたマスが沈んで見えるようにする
        private const float RevealedHeightRatio2D = 0.15f;
        private const float MinRevealedHeight2D = 0.04f;

        // 3D: 開封済みのマスはマスの高さに対してこの比率の薄い板にする
        private const float RevealedHeightRatio3D = 0.12f;

        private const string FlagText = "F";
        private const string MineText = "●";
        private const string WrongFlagText = "×";

        // 古典的なマインスイーパの数字色（9 以上は暗い色でまとめる）
        private static readonly Color[] NumberColors =
        {
            Color.clear,
            new Color(0.10f, 0.20f, 0.90f), // 1
            new Color(0.10f, 0.55f, 0.10f), // 2
            new Color(0.85f, 0.10f, 0.10f), // 3
            new Color(0.10f, 0.10f, 0.50f), // 4
            new Color(0.50f, 0.10f, 0.10f), // 5
            new Color(0.10f, 0.50f, 0.50f), // 6
            new Color(0.10f, 0.10f, 0.10f), // 7
            new Color(0.40f, 0.40f, 0.40f), // 8
        };

        private readonly List<CellView> _cells = new List<CellView>();
        private readonly Dictionary<string, Mesh> _meshes = new Dictionary<string, Mesh>();
        private readonly HashSet<int> _highlighted = new HashSet<int>();
        private Material _bodyMaterial;
        private Font _font;
        private MinesweeperBoard _board;
        private int _hoverIndex = -1;

        // 盤面の構成
        private bool _is3D;
        private int _layers = 1;
        private int _planarCount;
        private Vector2[] _planarPositions = new Vector2[0];
        private float _cellHeight = 1f;   // 3D: マス 1 つの高さ（ワールド単位）
        private float _thicknessUnit = 1f; // 2D: 厚みの基準（ワールド単位）

        // 見た目の設定
        private bool _highlightNeighbors = true;
        private float _thickness = 0.5f;
        private float _layerGap = 0.6f;
        private int _focusLayer = -1;

        /// <summary>盤面の基準面の中心（ワールド座標）。マスはここから -Z 方向へ伸びる。</summary>
        public Vector3 Center => transform.position;

        /// <summary>盤面の大きさ（ワールド単位、XY）。</summary>
        public Vector2 Size { get; private set; }

        /// <summary>盤面全体の奥行き（ワールド単位、Z 方向。未開封のマスの高さ基準）。</summary>
        public float StackDepth => _is3D
            ? _layers * _cellHeight + (_layers - 1) * _cellHeight * _layerGap
            : _thicknessUnit * _thickness;

        /// <summary>3D 盤面か。</summary>
        public bool Is3D => _is3D;

        /// <summary>層の数（2D は 1）。</summary>
        public int Layers => _layers;

        /// <summary>フォーカス中の層（-1 ならすべての層を通常表示）。</summary>
        public int FocusLayer => _focusLayer;

        /// <summary>見た目の設定を変える。盤面は作り直さずに全セルを更新する。</summary>
        /// <param name="thickness">2D: 未開封のマスの厚み（セルの大きさに対する比率）。</param>
        /// <param name="layerGap">3D: 層と層のすき間（マスの高さに対する比率）。</param>
        /// <param name="highlightNeighbors">カーソルを合わせたマスの隣接マスを強調するか。</param>
        public void SetAppearance(float thickness, float layerGap, bool highlightNeighbors)
        {
            _thickness = Mathf.Max(0.01f, thickness);
            _layerGap = Mathf.Max(0f, layerGap);
            _highlightNeighbors = highlightNeighbors;
            ApplyLayout();
            RefreshAll();
        }

        /// <summary>3D で特定の層にフォーカスする（-1 ですべての層を通常表示）。</summary>
        public void SetFocusLayer(int layer)
        {
            int next = _is3D ? Mathf.Clamp(layer, -1, _layers - 1) : -1;
            if (next == _focusLayer) return;
            _focusLayer = next;
            RefreshAll();
        }

        /// <summary>盤面に合わせてセルを作り直す。</summary>
        /// <param name="board">盤面ロジック。</param>
        /// <param name="tiling">1 層分の敷き詰め。</param>
        /// <param name="layers">層の数（2D は 1）。</param>
        /// <param name="is3D">3D 表示にするか（マスの高さを形から決め、層を積み重ねる）。</param>
        public void Build(MinesweeperBoard board, Tiling tiling, int layers, bool is3D)
        {
            EnsureResources();
            Clear();

            _board = board;
            _hoverIndex = -1;
            _highlighted.Clear();
            _is3D = is3D;
            _layers = Mathf.Max(1, layers);
            _planarCount = tiling.CellCount;
            _focusLayer = -1;

            float side = GetSideLength(tiling.Shape);
            float unitX = (float)tiling.UnitX * side;
            float unitY = (float)tiling.UnitY * side;

            // 各セルの頂点をワールド座標（格子の y は下向きなので反転）に変換し、全体の範囲を求める
            var polygons = new Vector2[_planarCount][];
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < _planarCount; i++)
            {
                var lattice = tiling.GetVertices(i);
                var polygon = new Vector2[lattice.Count];
                for (int v = 0; v < lattice.Count; v++)
                {
                    polygon[v] = new Vector2(lattice[v].X * unitX, -lattice[v].Y * unitY);
                    min = Vector2.Min(min, polygon[v]);
                    max = Vector2.Max(max, polygon[v]);
                }
                polygons[i] = polygon;
            }
            Size = max - min;
            var boardCenter = (min + max) * 0.5f;

            // 1 層分のセルの形と位置
            _planarPositions = new Vector2[_planarCount];
            var meshes = new Mesh[_planarCount];
            var labelHeights = new float[_planarCount];
            var thicknessUnits = new float[_planarCount];
            for (int i = 0; i < _planarCount; i++)
            {
                var polygon = polygons[i];
                var center = Vector2.zero;
                foreach (var p in polygon) center += p;
                center /= polygon.Length;

                // すき間の分だけ中心に向かって縮めた、中心基準の多角形
                float innerRadius = PrismMeshBuilder.InnerRadius(polygon, center);
                float shrink = Mathf.Max(0.5f, 1f - gap * 0.5f / innerRadius);
                var local = new Vector2[polygon.Length];
                for (int v = 0; v < polygon.Length; v++) local[v] = (polygon[v] - center) * shrink;

                _planarPositions[i] = center - boardCenter;
                meshes[i] = GetMesh(local);
                labelHeights[i] = innerRadius * labelRatio;

                if (is3D)
                {
                    // 立方体は高さ＝辺の長さ、六角柱は高さ＝辺の長さの 2 倍（見た目上の辺＝すき間を除いた辺）
                    float edge = (local[1] - local[0]).magnitude;
                    _cellHeight = edge * (tiling.Shape == TileShape.Hexagon ? 2f : 1f);
                    thicknessUnits[i] = _cellHeight;
                }
                else
                {
                    _thicknessUnit = innerRadius * 2f;
                    thicknessUnits[i] = _thicknessUnit;
                }
            }

            for (int layer = 0; layer < _layers; layer++)
            {
                for (int p = 0; p < _planarCount; p++)
                {
                    int index = p + layer * _planarCount;
                    string name = _is3D
                        ? $"Cell_L{layer + 1}_{tiling.GetColumn(p)}_{tiling.GetRow(p)}"
                        : $"Cell_{tiling.GetColumn(p)}_{tiling.GetRow(p)}";
                    var cellObject = new GameObject(name);
                    cellObject.transform.SetParent(transform, false);
                    var cell = cellObject.AddComponent<CellView>();
                    cell.Initialize(index, meshes[p], _bodyMaterial, _font, labelHeights[p], thicknessUnits[p], sideShade);
                    _cells.Add(cell);
                }
            }

            ApplyLayout();
            RefreshAll();
        }

        /// <summary>全セルの見た目を更新する。</summary>
        public void RefreshAll()
        {
            UpdateHighlight();
            for (int i = 0; i < _cells.Count; i++) Refresh(i);
        }

        /// <summary>指定セルの見た目を更新する。</summary>
        public void Refresh(IEnumerable<int> indices)
        {
            foreach (int i in indices) Refresh(i);
        }

        /// <summary>マウスが乗っているセルを設定する（-1 で解除）。</summary>
        public void SetHover(int index)
        {
            if (index == _hoverIndex) return;
            int previous = _hoverIndex;
            _hoverIndex = index;
            if (previous >= 0) Refresh(previous);
            UpdateHighlight();
            if (index >= 0) Refresh(index);
        }

        /// <summary>レイが当たったセルのインデックスを返す。</summary>
        public bool TryGetCellIndex(Ray ray, out int index)
        {
            index = -1;
            if (!Physics.Raycast(ray, out var hit, 1000f)) return false;
            var cell = hit.collider.GetComponentInParent<CellView>();
            if (cell == null || cell.transform.parent != transform) return false;
            index = cell.Index;
            return true;
        }

        private int GetLayer(int index) => _planarCount > 0 ? index / _planarCount : 0;

        // 各セルを、層ごとの高さに置く（一番奥の層の底面が z = 0）
        private void ApplyLayout()
        {
            for (int i = 0; i < _cells.Count; i++)
            {
                int layer = GetLayer(i);
                var planar = _planarPositions[i % _planarCount];
                float z = _is3D ? -(_layers - 1 - layer) * _cellHeight * (1f + _layerGap) : 0f;
                _cells[i].transform.localPosition = new Vector3(planar.x, planar.y, z);
            }
        }

        /// <summary>カーソル位置に合わせて強調する隣接マスを更新する（変化したマスだけ描き直す）。</summary>
        private void UpdateHighlight()
        {
            var next = new HashSet<int>();
            if (_highlightNeighbors && _board != null && !_board.IsGameOver && _hoverIndex >= 0 && _hoverIndex < _board.CellCount)
            {
                foreach (int n in _board.Topology.GetNeighbors(_hoverIndex)) next.Add(n);
            }

            var changed = new List<int>();
            foreach (int i in _highlighted)
            {
                if (!next.Contains(i)) changed.Add(i);
            }
            foreach (int i in next)
            {
                if (!_highlighted.Contains(i)) changed.Add(i);
            }

            _highlighted.Clear();
            _highlighted.UnionWith(next);
            foreach (int i in changed) Refresh(i);
        }

        private void Refresh(int index)
        {
            if (_board == null || index < 0 || index >= _cells.Count) return;

            bool hover = index == _hoverIndex && !_board.IsGameOver;
            bool neighbor = !hover && _highlighted.Contains(index);
            bool ghost = _is3D && _focusLayer >= 0 && GetLayer(index) != _focusLayer;

            Color color;
            float height;
            string text;
            Color textColor;
            Describe(index, hover, neighbor, out color, out height, out text, out textColor);

            float footprint = 1f;
            if (ghost)
            {
                // フォーカス外の層は小さく暗く表示する（強調中の隣接マスは少し大きく、色もそのまま）
                footprint = neighbor ? ghostHighlightScale : ghostScale;
                if (!neighbor) color = new Color(color.r * ghostBrightness, color.g * ghostBrightness, color.b * ghostBrightness, color.a);
            }

            _cells[index].Apply(color, height, text, textColor, footprint);
        }

        // セルの状態から、色・厚み（基準に対する比率）・ラベルを決める
        private void Describe(int index, bool hover, bool neighbor, out Color color, out float height, out string text, out Color textColor)
        {
            float hiddenHeight = _is3D ? 1f : _thickness;
            float revealedHeight = _is3D
                ? RevealedHeightRatio3D
                : Mathf.Max(MinRevealedHeight2D, _thickness * RevealedHeightRatio2D);

            var state = _board.GetState(index);
            bool isMine = _board.IsMine(index);

            // 決着後は答え合わせとして地雷や誤った旗を見せる
            if (_board.Status == GameStatus.Lost)
            {
                if (index == _board.ExplodedIndex)
                {
                    color = explodedColor; height = revealedHeight; text = MineText; textColor = Color.black;
                    return;
                }
                if (isMine && state != CellState.Flagged)
                {
                    color = mineColor; height = revealedHeight; text = MineText; textColor = Color.black;
                    return;
                }
                if (!isMine && state == CellState.Flagged)
                {
                    color = flaggedColor * 0.7f; height = hiddenHeight; text = WrongFlagText; textColor = Color.black;
                    return;
                }
            }
            else if (_board.Status == GameStatus.Won && isMine)
            {
                color = flaggedColor; height = hiddenHeight; text = FlagText; textColor = Color.black;
                return;
            }

            switch (state)
            {
                case CellState.Flagged:
                    color = neighbor ? flaggedNeighborColor : flaggedColor;
                    height = hiddenHeight; text = FlagText; textColor = Color.black;
                    return;
                case CellState.Revealed:
                    int count = _board.GetAdjacentMineCount(index);
                    color = hover ? revealedHoverColor : neighbor ? revealedNeighborColor : revealedColor;
                    height = revealedHeight;
                    text = count > 0 ? count.ToString() : string.Empty;
                    textColor = count < NumberColors.Length ? NumberColors[count] : Color.black;
                    return;
                default:
                    color = hover ? hiddenHoverColor : neighbor ? hiddenNeighborColor : hiddenColor;
                    height = hiddenHeight; text = string.Empty; textColor = Color.clear;
                    return;
            }
        }

        private void Clear()
        {
            foreach (var cell in _cells)
            {
                if (cell != null) Destroy(cell.gameObject);
            }
            _cells.Clear();

            foreach (var mesh in _meshes.Values)
            {
                if (mesh != null) Destroy(mesh);
            }
            _meshes.Clear();
        }

        private float GetSideLength(TileShape shape)
        {
            switch (shape)
            {
                case TileShape.Triangle: return triangleSide;
                case TileShape.Hexagon: return hexagonSide;
                default: return squareSide;
            }
        }

        // 同じ形（三角形なら上向き・下向き）のセルは同じメッシュを共有する
        private Mesh GetMesh(Vector2[] localPolygon)
        {
            var key = new System.Text.StringBuilder();
            foreach (var p in localPolygon) key.Append(p.x.ToString("F3")).Append(',').Append(p.y.ToString("F3")).Append(';');
            string k = key.ToString();

            if (!_meshes.TryGetValue(k, out var mesh))
            {
                mesh = PrismMeshBuilder.Build(localPolygon, $"CellPrism_{localPolygon.Length}_{_meshes.Count}");
                _meshes.Add(k, mesh);
            }
            return mesh;
        }

        private void EnsureResources()
        {
            if (_font == null)
            {
                _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }

            if (_bodyMaterial == null)
            {
                // ライティングに左右されない単色表示にする（URP の Unlit が無ければ組み込みの Unlit/Color）
                var shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null) shader = Shader.Find("Unlit/Color");
                _bodyMaterial = new Material(shader) { name = "CellBody (Runtime)" };
            }
        }

        private void OnDestroy()
        {
            Clear();
            if (_bodyMaterial != null) Destroy(_bodyMaterial);
        }
    }
}
