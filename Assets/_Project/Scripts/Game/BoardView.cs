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
    /// - 3D: 平面を層として積み重ねる。マスの高さは形で決まる（立方体は辺と同じ、六角柱は辺の 2 倍）。
    ///   層 0 が最も手前（カメラ側）。特定の層にフォーカスすると、それ以外の層は小さく表示して奥が見えるようにする。
    ///   開けたマスは本体を消して輪郭線（格子）だけを薄く残し、数字はマスの空間の中央にカメラの方を向けて浮かべる。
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

        [Header("3D の開けたマス")]
        [SerializeField, Tooltip("開けたマスに残す輪郭線の色")]
        private Color frameColor = new Color(0.36f, 0.42f, 0.52f);
        [SerializeField, Tooltip("カーソルを合わせた開けたマスの輪郭線の色")]
        private Color frameHoverColor = new Color(0.92f, 0.95f, 1.00f);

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

        // 3D で暗い背景に浮かべる数字の色（明るめ。配列より大きい数は最後の色）
        private static readonly Color[] FloatingNumberColors =
        {
            Color.clear,
            new Color(0.45f, 0.70f, 1.00f), // 1
            new Color(0.45f, 0.92f, 0.45f), // 2
            new Color(1.00f, 0.45f, 0.45f), // 3
            new Color(0.78f, 0.58f, 1.00f), // 4
            new Color(1.00f, 0.66f, 0.30f), // 5
            new Color(0.30f, 0.92f, 0.92f), // 6
            new Color(1.00f, 1.00f, 1.00f), // 7
            new Color(1.00f, 0.90f, 0.40f), // 8 以上
        };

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
        private readonly Dictionary<string, Mesh> _frameMeshes = new Dictionary<string, Mesh>();
        private Material _bodyMaterial;
        private Material _frameMaterial;
        private Font _font;
        private Camera _viewCamera;
        private MinesweeperBoard _board;
        private int _hoverIndex = -1;

        // 盤面の構成
        private bool _is3D;
        private int _layers = 1;
        private int _planarCount;
        private Vector2[] _cellPositions = new Vector2[0];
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

        /// <summary>3D で数字をカメラの方へ向けるために使うカメラ。</summary>
        public void SetCamera(Camera viewCamera)
        {
            _viewCamera = viewCamera;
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
        /// <param name="layerTilings">層ごとの敷き詰め（2D は 1 つ）。層 0 が最も手前。</param>
        /// <param name="is3D">3D 表示にするか（マスの高さを形から決め、層を積み重ねる）。</param>
        public void Build(MinesweeperBoard board, IReadOnlyList<Tiling> layerTilings, bool is3D)
        {
            EnsureResources();
            Clear();

            _board = board;
            _hoverIndex = -1;
            _highlighted.Clear();
            _is3D = is3D;
            _layers = Mathf.Max(1, layerTilings.Count);
            _planarCount = layerTilings[0].CellCount;
            _focusLayer = -1;

            var shape = layerTilings[0].Shape;
            float side = GetSideLength(shape);
            int cellCount = _planarCount * _layers;

            // 各セルの頂点をワールド座標（格子の y は下向きなので反転）に変換し、全体の範囲を求める
            var polygons = new Vector2[cellCount][];
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            for (int layer = 0; layer < _layers; layer++)
            {
                var tiling = layerTilings[layer];
                float unitX = (float)tiling.UnitX * side;
                float unitY = (float)tiling.UnitY * side;
                for (int p = 0; p < _planarCount; p++)
                {
                    var lattice = tiling.GetVertices(p);
                    var polygon = new Vector2[lattice.Count];
                    for (int v = 0; v < lattice.Count; v++)
                    {
                        polygon[v] = new Vector2(lattice[v].X * unitX, -lattice[v].Y * unitY);
                        min = Vector2.Min(min, polygon[v]);
                        max = Vector2.Max(max, polygon[v]);
                    }
                    polygons[p + layer * _planarCount] = polygon;
                }
            }
            Size = max - min;
            var boardCenter = (min + max) * 0.5f;

            _cellPositions = new Vector2[cellCount];
            for (int i = 0; i < cellCount; i++)
            {
                var polygon = polygons[i];
                var center = Vector2.zero;
                foreach (var p in polygon) center += p;
                center /= polygon.Length;

                // すき間の分だけ中心に向かって縮めた、中心基準の多角形
                float innerRadius = PrismMeshBuilder.InnerRadius(polygon, center);
                float shrink = Mathf.Max(0.5f, 1f - gap * 0.5f / innerRadius);
                var local = new Vector2[polygon.Length];
                var localMin = new Vector2(float.MaxValue, float.MaxValue);
                var localMax = new Vector2(float.MinValue, float.MinValue);
                for (int v = 0; v < polygon.Length; v++)
                {
                    local[v] = (polygon[v] - center) * shrink;
                    localMin = Vector2.Min(localMin, local[v]);
                    localMax = Vector2.Max(localMax, local[v]);
                }

                float thicknessUnit;
                if (is3D)
                {
                    // 立方体は高さ＝辺の長さ（＝幅）、六角柱は高さ＝辺の長さの 2 倍（見た目上の辺＝すき間を除いた辺）
                    _cellHeight = shape == TileShape.Hexagon
                        ? (local[1] - local[0]).magnitude * 2f
                        : localMax.x - localMin.x;
                    thicknessUnit = _cellHeight;
                }
                else
                {
                    _thicknessUnit = innerRadius * 2f;
                    thicknessUnit = _thicknessUnit;
                }

                int layer = i / _planarCount;
                int planar = i % _planarCount;
                var tiling = layerTilings[layer];
                string name = _is3D
                    ? $"Cell_L{layer + 1}_{tiling.GetColumn(planar)}_{tiling.GetRow(planar)}"
                    : $"Cell_{tiling.GetColumn(planar)}_{tiling.GetRow(planar)}";

                _cellPositions[i] = center - boardCenter;
                var cellObject = new GameObject(name);
                cellObject.transform.SetParent(transform, false);
                var cell = cellObject.AddComponent<CellView>();
                cell.Initialize(i, GetMesh(local), is3D ? GetFrameMesh(local) : null, _bodyMaterial, _frameMaterial,
                    _font, innerRadius * labelRatio, thicknessUnit, sideShade);
                _cells.Add(cell);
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
                var position = _cellPositions[i];
                float z = _is3D ? -(_layers - 1 - layer) * _cellHeight * (1f + _layerGap) : 0f;
                _cells[i].transform.localPosition = new Vector3(position.x, position.y, z);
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

            var look = Describe(index, hover, neighbor);
            if (ghost)
            {
                // フォーカス外の層は小さく暗く表示する（強調中の隣接マスは少し大きく、色もそのまま）
                look.Footprint = neighbor ? ghostHighlightScale : ghostScale;
                if (!neighbor)
                {
                    look.Color = new Color(look.Color.r * ghostBrightness, look.Color.g * ghostBrightness, look.Color.b * ghostBrightness, look.Color.a);
                }
                // 開けたマスはフォーカス外では隠す（強調中の隣接マスは位置が分かるように小さな板で示す）
                if (!look.ShowBody && neighbor)
                {
                    look.ShowBody = true;
                    look.Color = revealedNeighborColor;
                    look.Height = RevealedHeightRatio3D;
                }
            }

            _cells[index].Apply(look);
        }

        // セルの状態から見た目を決める
        private CellLook Describe(int index, bool hover, bool neighbor)
        {
            float hiddenHeight = _is3D ? 1f : _thickness;
            float revealedHeight = _is3D
                ? RevealedHeightRatio3D
                : Mathf.Max(MinRevealedHeight2D, _thickness * RevealedHeightRatio2D);

            var look = new CellLook
            {
                Color = hiddenColor,
                Height = hiddenHeight,
                ShowBody = true,
                Text = string.Empty,
                TextColor = Color.clear,
                FloatingLabel = false,
                ShowFrame = false,
                FrameColor = frameColor,
                Footprint = 1f,
            };

            var state = _board.GetState(index);
            bool isMine = _board.IsMine(index);

            // 決着後は答え合わせとして地雷や誤った旗を見せる
            if (_board.Status == GameStatus.Lost)
            {
                if (index == _board.ExplodedIndex || (isMine && state != CellState.Flagged))
                {
                    look.Color = index == _board.ExplodedIndex ? explodedColor : mineColor;
                    if (_is3D)
                    {
                        // 3D では地雷のマスを（小さめの）塊として残す
                        look.Height = hiddenHeight;
                        look.Footprint = 0.6f;
                        look.ShowFrame = true;
                    }
                    else
                    {
                        look.Height = revealedHeight;
                        look.Text = MineText;
                        look.TextColor = Color.black;
                    }
                    return look;
                }
                if (!isMine && state == CellState.Flagged)
                {
                    look.Color = flaggedColor * 0.7f;
                    look.Text = WrongFlagText;
                    look.TextColor = Color.black;
                    return look;
                }
            }
            else if (_board.Status == GameStatus.Won && isMine)
            {
                look.Color = flaggedColor;
                look.Text = FlagText;
                look.TextColor = Color.black;
                return look;
            }

            switch (state)
            {
                case CellState.Flagged:
                    look.Color = neighbor ? flaggedNeighborColor : flaggedColor;
                    look.Text = FlagText;
                    look.TextColor = Color.black;
                    return look;

                case CellState.Revealed:
                    int count = _board.GetAdjacentMineCount(index);
                    look.Text = count > 0 ? count.ToString() : string.Empty;
                    if (_is3D)
                    {
                        // 本体を消して輪郭線だけを残し、数字は空間の中央に浮かべる
                        look.ShowBody = false;
                        look.ShowFrame = true;
                        look.FrameColor = hover ? frameHoverColor : neighbor ? revealedNeighborColor : frameColor;
                        look.FloatingLabel = true;
                        look.TextColor = hover || neighbor
                            ? Color.white
                            : FloatingNumberColors[Mathf.Min(count, FloatingNumberColors.Length - 1)];
                    }
                    else
                    {
                        look.Color = hover ? revealedHoverColor : neighbor ? revealedNeighborColor : revealedColor;
                        look.Height = revealedHeight;
                        look.TextColor = count < NumberColors.Length ? NumberColors[count] : Color.black;
                    }
                    return look;

                default:
                    look.Color = hover ? hiddenHoverColor : neighbor ? hiddenNeighborColor : hiddenColor;
                    return look;
            }
        }

        private void LateUpdate()
        {
            if (!_is3D || _viewCamera == null) return;
            var rotation = _viewCamera.transform.rotation;
            foreach (var cell in _cells) cell.FaceCamera(rotation);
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

            foreach (var mesh in _frameMeshes.Values)
            {
                if (mesh != null) Destroy(mesh);
            }
            _frameMeshes.Clear();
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
            string k = PolygonKey(localPolygon);
            if (!_meshes.TryGetValue(k, out var mesh))
            {
                mesh = PrismMeshBuilder.Build(localPolygon, $"CellPrism_{localPolygon.Length}_{_meshes.Count}");
                _meshes.Add(k, mesh);
            }
            return mesh;
        }

        private Mesh GetFrameMesh(Vector2[] localPolygon)
        {
            string k = PolygonKey(localPolygon);
            if (!_frameMeshes.TryGetValue(k, out var mesh))
            {
                mesh = PrismMeshBuilder.BuildFrame(localPolygon, $"CellFrame_{localPolygon.Length}_{_frameMeshes.Count}");
                _frameMeshes.Add(k, mesh);
            }
            return mesh;
        }

        private static string PolygonKey(Vector2[] polygon)
        {
            var key = new System.Text.StringBuilder();
            foreach (var p in polygon)
            {
                key.Append(p.x.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)).Append(',');
                key.Append(p.y.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)).Append(';');
            }
            return key.ToString();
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
                _frameMaterial = new Material(shader) { name = "CellFrame (Runtime)" };
            }
        }

        private void OnDestroy()
        {
            Clear();
            if (_bodyMaterial != null) Destroy(_bodyMaterial);
            if (_frameMaterial != null) Destroy(_frameMaterial);
        }
    }
}
