using System.Collections.Generic;
using Mine3D.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mine3D.Game
{
    /// <summary>
    /// 2D マインスイーパのゲーム進行。盤面ロジック（Core）と見た目（BoardView）をつなぎ、
    /// マウス・キーボード入力、カメラ調整、画面上部の HUD と Config メニューを担当する。
    ///
    /// 操作:
    /// - 左クリック: セルを開く（開封済みの数字セルなら、周囲をまとめて開く）
    /// - 右クリック: 旗の付け外し
    /// - 中クリック: 周囲をまとめて開く
    /// - R キー: 同じ設定でやり直し
    /// - Esc キー / Config ボタン: Config メニューの開閉
    /// </summary>
    [RequireComponent(typeof(BoardView))]
    public sealed class MinesweeperGame : MonoBehaviour
    {
        [Header("設定")]
        [SerializeField, Tooltip("保存された設定が無いときに使う初期設定")]
        private GameSettings defaultSettings = new GameSettings();

        [SerializeField, Tooltip("Config で選んだ設定を保存し、次回起動時にも使う")]
        private bool rememberSettings = true;

        [SerializeField, Tooltip("0 なら毎回ランダム。0 以外なら同じ配置を再現できる（デバッグ用）")]
        private int seed;

        [Header("表示")]
        [SerializeField] private Color backgroundColor = new Color(0.12f, 0.13f, 0.16f);
        [SerializeField, Tooltip("盤面の周囲に空ける余白（盤面サイズに対する比率）")]
        private float margin = 0.06f;

        // HUD の高さ（基準解像度 720p での px）
        private const float HudHeight = 64f;
        private const float ReferenceScreenHeight = 720f;
        private const float ConfigWidth = 520f;
        private const float ConfigHeight = 400f;

        private static readonly string[] ShapeLabels = { "Square", "Triangle", "Hexagon" };
        private static readonly string[] DifficultyLabels = { "Beginner", "Intermediate", "Expert", "Custom" };

        private BoardView _view;
        private Camera _camera;
        private GameSettings _settings;
        private BoardSize _size;
        private MinesweeperBoard _board;
        private bool _timerStarted;
        private float _startTime;
        private float _endTime;
        private Vector2Int _lastScreenSize;

        // IMGUI のボタンで決まった操作。OnGUI の途中で画面構成を変えると IMGUI のレイアウトが崩れるため、次の Update で実行する
        private System.Action _pendingAction;

        // Config メニュー
        private bool _configOpen;
        private GameSettings _draft;
        private string _customColumnsText;
        private string _customRowsText;
        private string _customMinesText;

        private GUIStyle _hudLabelStyle;
        private GUIStyle _hudStatusStyle;
        private GUIStyle _sectionStyle;
        private GUIStyle _noteStyle;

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
            _settings = rememberSettings ? GameSettings.Load(defaultSettings) : defaultSettings.Clone();
            NewGame();
        }

        /// <summary>現在の設定で新しいゲームを始める。</summary>
        public void NewGame()
        {
            _size = _settings.Resolve();
            var tiling = Tiling.Create(_settings.shape, _size.Columns, _size.Rows);
            var topology = tiling.CreateTopology(_settings.neighborMode);
            _board = new MinesweeperBoard(topology, _size.Mines, seed != 0 ? seed : (int?)null);
            _view.Build(_board, tiling);

            _timerStarted = false;
            _startTime = 0f;
            _endTime = 0f;
            FitCamera();
        }

        /// <summary>設定を差し替えて新しいゲームを始める。</summary>
        public void ApplySettings(GameSettings settings)
        {
            _settings = settings.Clone();
            if (rememberSettings) _settings.Save();
            NewGame();
        }

        private void Update()
        {
            if (_board == null) return;

            if (_pendingAction != null)
            {
                var action = _pendingAction;
                _pendingAction = null;
                action();
            }

            var screenSize = new Vector2Int(Screen.width, Screen.height);
            if (screenSize != _lastScreenSize) FitCamera();

            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.escapeKey.wasPressedThisFrame)
                {
                    if (_configOpen) CloseConfig();
                    else OpenConfig();
                }
                if (!_configOpen && keyboard.rKey.wasPressedThisFrame)
                {
                    NewGame();
                    return;
                }
            }

            if (_configOpen)
            {
                _view.SetHover(-1);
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

            int index;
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

        // ---- HUD と Config メニュー（IMGUI。試作用の簡易表示） ----

        private float HudScale => Mathf.Max(1f, Screen.height / ReferenceScreenHeight);

        private bool IsOverHud(Vector2 screenPosition)
        {
            // Input System の座標は左下原点
            return screenPosition.y > Screen.height - HudHeight * HudScale;
        }

        private void OpenConfig()
        {
            _draft = _settings.Clone();
            _customColumnsText = _draft.customColumns.ToString();
            _customRowsText = _draft.customRows.ToString();
            _customMinesText = _draft.customMines.ToString();
            _configOpen = true;
        }

        private void CloseConfig()
        {
            _configOpen = false;
            _draft = null;
        }

        private void OnGUI()
        {
            if (_board == null) return;
            EnsureStyles();

            float scale = HudScale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float screenWidth = Screen.width / scale;
            float screenHeight = Screen.height / scale;

            DrawHud(screenWidth);
            if (_configOpen && _draft != null) DrawConfig(screenWidth, screenHeight);
        }

        private void EnsureStyles()
        {
            if (_hudLabelStyle != null) return;

            _hudLabelStyle = new GUIStyle(GUI.skin.label) { fontSize = 18, alignment = TextAnchor.MiddleLeft };
            _hudLabelStyle.normal.textColor = Color.white;
            _hudStatusStyle = new GUIStyle(_hudLabelStyle) { fontStyle = FontStyle.Bold };
            _sectionStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold };
            _sectionStyle.normal.textColor = Color.white;
            _noteStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true };
            _noteStyle.normal.textColor = new Color(0.8f, 0.8f, 0.8f);
        }

        private void DrawHud(float screenWidth)
        {
            GUI.Box(new Rect(0, 0, screenWidth, HudHeight), GUIContent.none);

            GUILayout.BeginArea(new Rect(12, 8, screenWidth - 24, HudHeight - 16));
            GUILayout.BeginHorizontal();

            GUILayout.Label($"Mines: {_board.RemainingMineEstimate}", _hudLabelStyle, GUILayout.Width(110), GUILayout.Height(48));
            GUILayout.Label($"Time: {Mathf.FloorToInt(ElapsedSeconds)}", _hudLabelStyle, GUILayout.Width(100), GUILayout.Height(48));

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
                    int neighbors = GameSettings.GetNeighborCount(_settings.shape, _settings.neighborMode);
                    status = $"{ShapeLabels[(int)_settings.shape]} {_size.Columns}x{_size.Rows}  ({neighbors} neighbors)";
                    _hudStatusStyle.normal.textColor = Color.white;
                    break;
            }
            GUILayout.Label(status, _hudStatusStyle, GUILayout.Height(48));

            GUILayout.FlexibleSpace();

            if (GUILayout.Button("Config (Esc)", GUILayout.Width(120), GUILayout.Height(40)))
            {
                _pendingAction = () =>
                {
                    if (_configOpen) CloseConfig();
                    else OpenConfig();
                };
            }
            if (GUILayout.Button("Restart (R)", GUILayout.Width(110), GUILayout.Height(40)))
            {
                _pendingAction = () =>
                {
                    CloseConfig();
                    NewGame();
                };
            }

            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void DrawConfig(float screenWidth, float screenHeight)
        {
            // 背景を暗くして、盤面の操作ができないことを示す
            var previousColor = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.5f);
            GUI.DrawTexture(new Rect(0, HudHeight, screenWidth, screenHeight - HudHeight), Texture2D.whiteTexture);
            GUI.color = previousColor;

            var rect = new Rect((screenWidth - ConfigWidth) * 0.5f, HudHeight + Mathf.Max(8f, (screenHeight - HudHeight - ConfigHeight) * 0.5f), ConfigWidth, ConfigHeight);
            GUI.Box(rect, GUIContent.none);
            GUI.Box(rect, GUIContent.none); // 2 回重ねて不透明度を上げる

            GUILayout.BeginArea(new Rect(rect.x + 16, rect.y + 12, rect.width - 32, rect.height - 24));

            GUILayout.Label("Config", _sectionStyle);
            GUILayout.Space(6);

            // セルの形
            GUILayout.Label("Cell shape", _sectionStyle);
            _draft.shape = (TileShape)GUILayout.Toolbar((int)_draft.shape, ShapeLabels, GUILayout.Height(30));
            GUILayout.Space(8);

            // 隣接の定義
            GUILayout.Label("Neighbors (cells counted by the numbers)", _sectionStyle);
            bool isHexagon = _draft.shape == TileShape.Hexagon;
            var neighborLabels = new[]
            {
                $"Edge only ({GameSettings.GetNeighborCount(_draft.shape, NeighborMode.EdgeOnly)})",
                $"Edge + Vertex ({GameSettings.GetNeighborCount(_draft.shape, NeighborMode.EdgeOrVertex)})",
            };
            GUI.enabled = !isHexagon;
            _draft.neighborMode = (NeighborMode)GUILayout.Toolbar((int)_draft.neighborMode, neighborLabels, GUILayout.Height(30));
            GUI.enabled = true;
            if (isHexagon)
            {
                GUILayout.Label("Hexagons only touch along edges, so both options give 6 neighbors.", _noteStyle);
            }
            GUILayout.Space(8);

            // 難易度
            GUILayout.Label("Difficulty", _sectionStyle);
            _draft.difficulty = (DifficultyLevel)GUILayout.Toolbar((int)_draft.difficulty, DifficultyLabels, GUILayout.Height(30));
            if (_draft.difficulty == DifficultyLevel.Custom)
            {
                GUILayout.BeginHorizontal();
                _customColumnsText = IntField("Columns", _customColumnsText, ref _draft.customColumns);
                _customRowsText = IntField("Rows", _customRowsText, ref _draft.customRows);
                _customMinesText = IntField("Mines", _customMinesText, ref _draft.customMines);
                GUILayout.EndHorizontal();
            }

            var size = _draft.Resolve();
            float density = 100f * size.Mines / size.CellCount;
            GUILayout.Label($"Board: {size.Columns} x {size.Rows} = {size.CellCount} cells, {size.Mines} mines ({density:0.#}%)", _noteStyle);

            GUILayout.FlexibleSpace();

            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Apply & New Game", GUILayout.Width(170), GUILayout.Height(36)))
            {
                var applied = _draft;
                _pendingAction = () =>
                {
                    CloseConfig();
                    ApplySettings(applied);
                };
            }
            if (GUILayout.Button("Cancel", GUILayout.Width(100), GUILayout.Height(36)))
            {
                _pendingAction = CloseConfig;
            }
            GUILayout.EndHorizontal();

            GUILayout.EndArea();
        }

        // 数値入力欄。数字として読めたときだけ値を更新する
        private static string IntField(string label, string text, ref int value)
        {
            GUILayout.Label(label, GUILayout.Width(60));
            string edited = GUILayout.TextField(text, 3, GUILayout.Width(60));
            if (int.TryParse(edited, out int parsed)) value = parsed;
            GUILayout.Space(10);
            return edited;
        }
    }
}
