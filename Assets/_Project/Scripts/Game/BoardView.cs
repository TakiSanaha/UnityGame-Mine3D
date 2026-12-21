using System.Collections.Generic;
using Mine3D.Core;
using UnityEngine;

namespace Mine3D.Game
{
    /// <summary>
    /// 盤面全体の見た目。2D 盤面のセルを XY 平面に並べ、MinesweeperBoard の状態に合わせて各セルの見た目を決める。
    /// （3D 化するときは、主にこのクラスの「並べ方」と「見せ方」を差し替える想定）
    /// </summary>
    public sealed class BoardView : MonoBehaviour
    {
        [Header("レイアウト")]
        [SerializeField, Tooltip("セル 1 マスの大きさ（ワールド単位）")]
        private float cellSize = 1f;

        [SerializeField, Tooltip("セル同士のすき間")]
        private float gap = 0.08f;

        [SerializeField, Range(0.2f, 1f), Tooltip("数字の大きさ（セルに対する比率）")]
        private float labelScale = 0.6f;

        [Header("色")]
        [SerializeField] private Color hiddenColor = new Color(0.45f, 0.53f, 0.66f);
        [SerializeField] private Color hiddenHoverColor = new Color(0.60f, 0.69f, 0.82f);
        [SerializeField] private Color flaggedColor = new Color(0.95f, 0.62f, 0.20f);
        [SerializeField] private Color revealedColor = new Color(0.88f, 0.88f, 0.85f);
        [SerializeField] private Color revealedHoverColor = new Color(0.95f, 0.95f, 0.92f);
        [SerializeField] private Color explodedColor = new Color(0.90f, 0.20f, 0.20f);
        [SerializeField] private Color mineColor = new Color(0.72f, 0.45f, 0.45f);

        private const float HiddenHeight = 0.6f;
        private const float RevealedHeight = 0.12f;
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
        private Material _bodyMaterial;
        private Font _font;
        private MinesweeperBoard _board;
        private int _hoverIndex = -1;

        /// <summary>盤面の中心（ワールド座標）。</summary>
        public Vector3 Center => transform.position;

        /// <summary>盤面の大きさ（ワールド単位、XY）。</summary>
        public Vector2 Size { get; private set; }

        /// <summary>現在表示している盤面に合わせてセルを作り直す。</summary>
        public void Build(MinesweeperBoard board, GridTopology grid)
        {
            EnsureResources();
            Clear();

            _board = board;
            _hoverIndex = -1;

            int width = grid.GetSize(0);
            int height = grid.GetSize(1);
            Size = new Vector2(width * cellSize, height * cellSize);

            for (int i = 0; i < grid.CellCount; i++)
            {
                var coord = grid.ToCoordinates(i);
                // (0,0) が左上になるよう、y は下向きに並べる
                var local = new Vector3(
                    (coord[0] - (width - 1) * 0.5f) * cellSize,
                    ((height - 1) * 0.5f - coord[1]) * cellSize,
                    0f);

                var cellObject = new GameObject($"Cell_{coord[0]}_{coord[1]}");
                cellObject.transform.SetParent(transform, false);
                cellObject.transform.localPosition = local;
                var cell = cellObject.AddComponent<CellView>();
                cell.Initialize(i, cellSize, gap, _bodyMaterial, _font, labelScale);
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
            if (_bodyMaterial != null) Destroy(_bodyMaterial);
        }
    }
}
