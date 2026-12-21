using System.Collections.Generic;
using Mine3D.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mine3D.Game
{
    /// <summary>
    /// 2D マインスイーパのゲーム進行。盤面ロジック（Core）と見た目（BoardView）をつなぎ、
    /// マウス・キーボード入力、カメラ調整、画面上部の HUD を担当する。
    ///
    /// 操作:
    /// - 左クリック: セルを開く（開封済みの数字セルなら、周囲をまとめて開く）
    /// - 右クリック: 旗の付け外し
    /// - 中クリック: 周囲をまとめて開く
    /// - R キー: 同じ設定でやり直し
    /// </summary>
    [RequireComponent(typeof(BoardView))]
    public sealed class MinesweeperGame : MonoBehaviour
    {
        /// <summary>難易度のプリセット。</summary>
        [System.Serializable]
        public struct Difficulty
        {
            public string name;
            public int width;
            public int height;
            public int mines;

            public Difficulty(string name, int width, int height, int mines)
            {
                this.name = name;
                this.width = width;
                this.height = height;
                this.mines = mines;
            }
        }

        [Header("盤面")]
        [SerializeField, Min(2)] private int width = 9;
        [SerializeField, Min(2)] private int height = 9;
        [SerializeField, Min(1)] private int mineCount = 10;

        [SerializeField, Tooltip("0 なら毎回ランダム。0 以外なら同じ配置を再現できる（デバッグ用）")]
        private int seed;

        [Header("表示")]
        [SerializeField] private Color backgroundColor = new Color(0.12f, 0.13f, 0.16f);
        [SerializeField, Tooltip("盤面の周囲に空ける余白（盤面サイズに対する比率）")]
        private float margin = 0.08f;

        [Header("難易度プリセット（HUD のボタン）")]
        [SerializeField]
        private Difficulty[] presets =
        {
            new Difficulty("Beginner", 9, 9, 10),
            new Difficulty("Intermediate", 16, 16, 40),
            new Difficulty("Expert", 30, 16, 99),
        };

        // HUD の高さ（基準解像度 720p での px）
        private const float HudHeight = 64f;
        private const float ReferenceScreenHeight = 720f;

        private BoardView _view;
        private Camera _camera;
        private MinesweeperBoard _board;
        private bool _timerStarted;
        private float _startTime;
        private float _endTime;
        private Vector2Int _lastScreenSize;
        private GUIStyle _hudLabelStyle;
        private GUIStyle _hudStatusStyle;

        private void Awake()
        {
            _view = GetComponent<BoardView>();
            _camera = Camera.main;
            if (_camera == null)
            {
                var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
                _camera = cameraObject.AddComponent<Camera>();
            }
        }

        private void Start()
        {
            NewGame();
        }

        /// <summary>現在の設定で新しいゲームを始める。</summary>
        public void NewGame()
        {
            width = Mathf.Max(2, width);
            height = Mathf.Max(2, height);
            mineCount = Mathf.Clamp(mineCount, 1, width * height - 1);

            var grid = new GridTopology(width, height);
            _board = new MinesweeperBoard(grid, mineCount, seed != 0 ? seed : (int?)null);
            _view.Build(_board, grid);
            _timerStarted = false;
            _startTime = 0f;
            _endTime = 0f;
            FitCamera();
        }

        /// <summary>盤面サイズと地雷数を指定して新しいゲームを始める。</summary>
        public void NewGame(int newWidth, int newHeight, int newMineCount)
        {
            width = newWidth;
            height = newHeight;
            mineCount = newMineCount;
            NewGame();
        }

        private void Update()
        {
            if (_board == null) return;

            var screenSize = new Vector2Int(Screen.width, Screen.height);
            if (screenSize != _lastScreenSize) FitCamera();

            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.rKey.wasPressedThisFrame)
            {
                NewGame();
                return;
            }

            var mouse = Mouse.current;
            if (mouse == null) return;

            Vector2 mousePosition = mouse.position.ReadValue();
            if (IsOverHud(mousePosition))
            {
                _view.SetHover(-1);
                return;
            }

            int index = -1;
            _view.TryGetCellIndex(_camera.ScreenPointToRay(mousePosition), out index);
            _view.SetHover(index);
            if (index < 0) return;

            if (mouse.leftButton.wasPressedThisFrame)
            {
                // 開封済みの数字セルを左クリックしたら、まとめて開く（よくある便利操作）
                var changed = _board.GetState(index) == CellState.Revealed
                    ? _board.Chord(index)
                    : _board.Reveal(index);
                AfterAction(changed);
            }
            else if (mouse.middleButton.wasPressedThisFrame)
            {
                AfterAction(_board.Chord(index));
            }
            else if (mouse.rightButton.wasPressedThisFrame)
            {
                if (_board.ToggleFlag(index)) _view.Refresh(new[] { index });
            }
        }

        private void AfterAction(IReadOnlyList<int> changed)
        {
            if (changed.Count == 0) return;

            if (!_timerStarted && _board.Status != GameStatus.Ready)
            {
                _timerStarted = true;
                _startTime = Time.time;
            }

            if (_board.IsGameOver)
            {
                _endTime = Time.time;
                _view.RefreshAll(); // 地雷の位置などをまとめて表示
            }
            else
            {
                _view.Refresh(changed);
            }
        }

        private float ElapsedSeconds
        {
            get
            {
                if (!_timerStarted) return 0f;
                float end = _board.IsGameOver ? _endTime : Time.time;
                return end - _startTime;
            }
        }

        // ---- カメラ ----

        private void FitCamera()
        {
            _lastScreenSize = new Vector2Int(Screen.width, Screen.height);
            if (_camera == null || Screen.height == 0) return;

            _camera.orthographic = true;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = backgroundColor;
            _camera.transform.rotation = Quaternion.identity; // +Z 方向を見る

            float aspect = (float)Screen.width / Screen.height;
            float hudFraction = Mathf.Clamp01(HudHeight * HudScale / Screen.height);
            var size = _view.Size * (1f + margin * 2f);

            // HUD を除いた領域に盤面全体が収まる大きさにする
            float sizeForHeight = size.y * 0.5f / Mathf.Max(0.1f, 1f - hudFraction);
            float sizeForWidth = size.x * 0.5f / aspect;
            float orthographicSize = Mathf.Max(sizeForHeight, sizeForWidth);
            _camera.orthographicSize = orthographicSize;

            // HUD の分だけカメラを上にずらし、盤面を HUD の下の領域の中央に置く
            var center = _view.Center;
            _camera.transform.position = new Vector3(center.x, center.y + orthographicSize * hudFraction, center.z - 10f);
            _camera.nearClipPlane = 0.1f;
            _camera.farClipPlane = 100f;
        }

        // ---- HUD（IMGUI。試作用の簡易表示） ----

        private float HudScale => Mathf.Max(1f, Screen.height / ReferenceScreenHeight);

        private bool IsOverHud(Vector2 screenPosition)
        {
            // Input System の座標は左下原点
            return screenPosition.y > Screen.height - HudHeight * HudScale;
        }

        private void OnGUI()
        {
            if (_board == null) return;

            if (_hudLabelStyle == null)
            {
                _hudLabelStyle = new GUIStyle(GUI.skin.label) { fontSize = 18, alignment = TextAnchor.MiddleLeft };
                _hudLabelStyle.normal.textColor = Color.white;
                _hudStatusStyle = new GUIStyle(_hudLabelStyle) { fontStyle = FontStyle.Bold };
            }

            float scale = HudScale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float screenWidth = Screen.width / scale;

            GUI.Box(new Rect(0, 0, screenWidth, HudHeight), GUIContent.none);

            GUILayout.BeginArea(new Rect(12, 8, screenWidth - 24, HudHeight - 16));
            GUILayout.BeginHorizontal();

            GUILayout.Label($"Mines: {_board.RemainingMineEstimate}", _hudLabelStyle, GUILayout.Width(120), GUILayout.Height(48));
            GUILayout.Label($"Time: {Mathf.FloorToInt(ElapsedSeconds)}", _hudLabelStyle, GUILayout.Width(110), GUILayout.Height(48));

            string status;
            switch (_board.Status)
            {
                case GameStatus.Won:
                    status = "CLEAR!";
                    _hudStatusStyle.normal.textColor = new Color(0.5f, 1f, 0.5f);
                    break;
                case GameStatus.Lost:
                    status = "BOOM...  (R to retry)";
                    _hudStatusStyle.normal.textColor = new Color(1f, 0.5f, 0.5f);
                    break;
                default:
                    status = $"{width} x {height}";
                    _hudStatusStyle.normal.textColor = Color.white;
                    break;
            }
            GUILayout.Label(status, _hudStatusStyle, GUILayout.Height(48));

            GUILayout.FlexibleSpace();

            foreach (var preset in presets)
            {
                if (GUILayout.Button(preset.name, GUILayout.Width(110), GUILayout.Height(40)))
                {
                    NewGame(preset.width, preset.height, preset.mines);
                }
            }
            if (GUILayout.Button("Restart (R)", GUILayout.Width(110), GUILayout.Height(40)))
            {
                NewGame();
            }

            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void OnValidate()
        {
            width = Mathf.Max(2, width);
            height = Mathf.Max(2, height);
            mineCount = Mathf.Clamp(mineCount, 1, width * height - 1);
        }
    }
}
