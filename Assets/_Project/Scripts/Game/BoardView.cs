using System.Collections.Generic;
using Mine3D.Core;
using UnityEngine;

namespace Mine3D.Game
{
    /// <summary>
    /// 盤面全体の見た目。敷き詰め（Tiling）の各セルを角柱として XY 平面に並べ、
    /// MinesweeperBoard の状態に合わせて各セルの見た目を決める。
    /// （3D 化するときは、主にこのクラスの「並べ方」と「見せ方」を差し替える想定）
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

        [Header("色")]
        [SerializeField] private Color hiddenColor = new Color(0.45f, 0.53f, 0.66f);
        [SerializeField] private Color hiddenHoverColor = new Color(0.60f, 0.69f, 0.82f);
        [SerializeField] private Color flaggedColor = new Color(0.95f, 0.62f, 0.20f);
        [SerializeField] private Color revealedColor = new Color(0.88f, 0.88f, 0.85f);
        [SerializeField] private Color revealedHoverColor = new Color(0.95f, 0.95f, 0.92f);
        [SerializeField] private Color explodedColor = new Color(0.90f, 0.20f, 0.20f);
        [SerializeField] private Color mineColor = new Color(0.72f, 0.45f, 0.45f);

        private const float HiddenHeight = 0.5f;
        private const float RevealedHeight = 0.1f;
        private const string FlagText = "F";
        private const string MineText = "●";
        private const string WrongFlagText = "×";

        // 古典的なマインスイーパの数字色（9 以上は 3D 用に暗い色でまとめる）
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
        private Material _bodyMaterial;
        private Font _font;
        private MinesweeperBoard _board;
        private int _hoverIndex = -1;

        /// <summary>盤面の中心（ワールド座標）。</summary>
        public Vector3 Center => transform.position;

        /// <summary>盤面の大きさ（ワールド単位、XY）。</summary>
        public Vector2 Size { get; private set; }

        /// <summary>現在表示している盤面に合わせてセルを作り直す。</summary>
        public void Build(MinesweeperBoard board, Tiling tiling)
        {
            EnsureResources();
            Clear();

            _board = board;
            _hoverIndex = -1;

            float side = GetSideLength(tiling.Shape);
            float unitX = (float)tiling.UnitX * side;
            float unitY = (float)tiling.UnitY * side;

            // 各セルの頂点をワールド座標（格子の y は下向きなので反転）に変換し、全体の範囲を求める
            var polygons = new Vector2[tiling.CellCount][];
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < tiling.CellCount; i++)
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

            for (int i = 0; i < tiling.CellCount; i++)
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

                var cellObject = new GameObject($"Cell_{tiling.GetColumn(i)}_{tiling.GetRow(i)}");
                cellObject.transform.SetParent(transform, false);
                cellObject.transform.localPosition = center - boardCenter;
                var cell = cellObject.AddComponent<CellView>();
                cell.Initialize(i, GetMesh(local), _bodyMaterial, _font,
                    innerRadius * labelRatio, innerRadius * 2f);
                _cells.Add(cell);
            }

            RefreshAll();
        }

        /// <summary>全セルの見た目を更新する。</summary>
        public void RefreshAll()
        {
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
            if (index >= 0) Refresh(index);
        }

        /// <summary>レイが当たったセルのインデックスを返す。</summary>
        public bool TryGetCellIndex(Ray ray, out int index)
        {
            index = -1;
            if (!Physics.Raycast(ray, out var hit, 1000f)) return false;
            var cell = hit.collider.GetComponent<CellView>();
            if (cell == null || cell.transform.parent != transform) return false;
            index = cell.Index;
            return true;
        }

        private void Refresh(int index)
        {
            if (_board == null || index < 0 || index >= _cells.Count) return;

            bool hover = index == _hoverIndex && !_board.IsGameOver;
            var state = _board.GetState(index);
            bool isMine = _board.IsMine(index);
            var cell = _cells[index];

            // 決着後は答え合わせとして地雷や誤った旗を見せる
            if (_board.Status == GameStatus.Lost)
            {
                if (index == _board.ExplodedIndex)
                {
                    cell.Apply(explodedColor, RevealedHeight, MineText, Color.black);
                    return;
                }
                if (isMine && state != CellState.Flagged)
                {
                    cell.Apply(mineColor, RevealedHeight, MineText, Color.black);
                    return;
                }
                if (!isMine && state == CellState.Flagged)
                {
                    cell.Apply(flaggedColor * 0.7f, HiddenHeight, WrongFlagText, Color.black);
                    return;
                }
            }
            else if (_board.Status == GameStatus.Won && isMine)
            {
                cell.Apply(flaggedColor, HiddenHeight, FlagText, Color.black);
                return;
            }

            switch (state)
            {
                case CellState.Hidden:
                    cell.Apply(hover ? hiddenHoverColor : hiddenColor, HiddenHeight, string.Empty, Color.clear);
                    break;
                case CellState.Flagged:
                    cell.Apply(flaggedColor, HiddenHeight, FlagText, Color.black);
                    break;
                case CellState.Revealed:
                    int count = _board.GetAdjacentMineCount(index);
                    string text = count > 0 ? count.ToString() : string.Empty;
                    var textColor = count < NumberColors.Length ? NumberColors[count] : Color.black;
                    cell.Apply(hover ? revealedHoverColor : revealedColor, RevealedHeight, text, textColor);
                    break;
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
