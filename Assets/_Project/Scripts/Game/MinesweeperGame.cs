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
    /// - 矢印キー: カメラの回転（左右）・傾き（上下）、Home キーで元に戻す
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

        [SerializeField, Range(20f, 60f), Tooltip("斜めから見るときのカメラの画角（度）")]
        private float fieldOfView = 35f;

        [SerializeField, Tooltip("矢印キーでカメラを回す速さ（度/秒）")]
        private float cameraRotateSpeed = 90f;

        // HUD の高さ（基準解像度 720p での px）
        private const float HudHeight = 64f;
        private const float ReferenceScreenHeight = 720f;
        private const float ConfigWidth = 520f;
        private const float ConfigHeight = 560f;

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

        // カメラの向き（度）。傾きは Config の値から始まり、矢印キーで一時的に変えられる
        private float _viewTilt;
        private float _viewYaw;

        // IMGUI のボタンで決まった操作。OnGUI の途中で画面構成を変えると IMGUI のレイアウトが崩れるため、次の Update で実行する
        private System.Action _pendingAction;

        // Config メニュー
        private bool _configOpen;
        private GameSettings _draft;
        private string _customColumnsText;
        private string _customRowsText;
        private string _customMinesText;
        private bool _previewHighlight;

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
            _settings.Resolve(); // 範囲外の値を補正する
            ResetCameraAngles();
            NewGame();
        }

        /// <summary>現在の設定で新しいゲームを始める。</summary>
        public void NewGame()
        {
            _size = _settings.Resolve();
            var tiling = Tiling.Create(_settings.shape, _size.Columns, _size.Rows);
            var topology = tiling.CreateTopology(_settings.neighborMode);
            _board = new MinesweeperBoard(topology, _size.Mines, seed != 0 ? seed : (int?)null);
            _view.SetAppearance(_settings.thickness, _settings.highlightNeighbors);
            _view.Build(_board, tiling);

            _timerStarted = false;
            _startTime = 0f;
            _endTime = 0f;
            FitCamera();
        }

        /// <summary>
        /// 設定を差し替える。盤面のルールが変わる場合は新しいゲームを始め、
        /// 見た目だけの変更なら今のゲームを続けたまま反映する。
        /// </summary>
        public void ApplySettings(GameSettings settings)
        {
            bool sameRules = _settings.HasSameRules(settings);
            _settings = settings.Clone();
            _settings.Resolve();
            if (rememberSettings) _settings.Save();
            ResetCameraAngles();

            if (sameRules)
            {
                _view.SetAppearance(_settings.thickness, _settings.highlightNeighbors);
                FitCamera();
            }
            else
            {
                NewGame();
            }
        }

        private void ResetCameraAngles()
        {
            _viewTilt = _settings.viewTilt;
            _viewYaw = 0f;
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
                if (!_configOpen) HandleCameraKeys(keyboard);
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

        private void HandleCameraKeys(Keyboard keyboard)
        {
            float step = cameraRotateSpeed * Time.deltaTime;
            float yaw = _viewYaw;
            float tilt = _viewTilt;

            if (keyboard.leftArrowKey.isPressed) yaw -= step;
            if (keyboard.rightArrowKey.isPressed) yaw += step;
            if (keyboard.upArrowKey.isPressed) tilt += step * 0.5f;
            if (keyboard.downArrowKey.isPressed) tilt -= step * 0.5f;
            if (keyboard.homeKey.wasPressedThisFrame)
            {
                yaw = 0f;
                tilt = _settings.viewTilt;
            }

            yaw = Mathf.Repeat(yaw + 180f, 360f) - 180f;
            tilt = Mathf.Clamp(tilt, 0f, GameSettings.MaxViewTilt);
            if (!Mathf.Approximately(yaw, _viewYaw) || !Mathf.Approximately(tilt, _viewTilt))
            {
                _viewYaw = yaw;
                _viewTilt = tilt;
                FitCamera();
            }
        }

        /// <summary>
        /// 盤面全体が HUD の下の領域に収まるようにカメラを置く。
        /// 傾き 0 なら真上から見下ろす平行投影、それ以外は斜めから見る透視投影にする（角柱の厚みが見える）。
        /// </summary>
        private void FitCamera()
        {
            _lastScreenSize = new Vector2Int(Screen.width, Screen.height);
            if (_camera == null || Screen.height == 0) return;

            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = backgroundColor;

            float aspect = (float)Screen.width / Screen.height;
            float hudFraction = Mathf.Clamp01(HudHeight * HudScale / Screen.height);
            float available = Mathf.Max(0.1f, 1f - hudFraction);

            // 盤面を回転させたときに画面上で占める幅・高さ
            float yawRad = _viewYaw * Mathf.Deg2Rad;
            float cos = Mathf.Abs(Mathf.Cos(yawRad));
            float sin = Mathf.Abs(Mathf.Sin(yawRad));
            var board = _view.Size;
            var extent = new Vector2(board.x * cos + board.y * sin, board.x * sin + board.y * cos) * (1f + margin * 2f);

            // 盤面の基準面は z = 0、角柱は -Z 側に伸びる。厚みの中ほどを注視点にする
            var center = _view.Center + new Vector3(0f, 0f, -_view.Thickness * 0.5f);

            // カメラは盤面の手前（-Z 側）にあり、傾けると盤面の下側から見上げる位置へ回り込む
            var rotation = Quaternion.AngleAxis(_viewYaw, Vector3.forward) * Quaternion.AngleAxis(-_viewTilt, Vector3.right);
            _camera.transform.rotation = rotation;

            if (_viewTilt < 0.5f)
            {
                _camera.orthographic = true;
                float sizeForHeight = extent.y * 0.5f / available;
                float sizeForWidth = extent.x * 0.5f / aspect;
                float orthographicSize = Mathf.Max(sizeForHeight, sizeForWidth);
                _camera.orthographicSize = orthographicSize;

                // HUD の分だけ注視点を上にずらし、盤面を HUD の下の領域の中央に置く
                var target = center + rotation * Vector3.up * (orthographicSize * hudFraction);
                _camera.transform.position = target + rotation * new Vector3(0f, 0f, -50f);
                _camera.nearClipPlane = 0.1f;
                _camera.farClipPlane = 200f;
            }
            else
            {
                _camera.orthographic = false;
                _camera.fieldOfView = fieldOfView;

                float tiltRad = _viewTilt * Mathf.Deg2Rad;
                float tanV = Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad);
                float tanH = tanV * aspect;

                // 傾けると盤面の縦方向は cos(傾き) 倍に縮んで見え、厚みの分だけ伸びる
                float halfHeight = extent.y * 0.5f * Mathf.Cos(tiltRad) + _view.Thickness * Mathf.Sin(tiltRad);
                float halfWidth = extent.x * 0.5f;
                float distance = Mathf.Max(halfHeight / (tanV * available), halfWidth / tanH);
                // 手前側の縁はカメラに近いぶん大きく見えるので、その分だけ離す
                distance += extent.y * 0.5f * Mathf.Sin(tiltRad);

                var target = center + rotation * Vector3.up * (distance * tanV * hudFraction);
                _camera.transform.position = target + rotation * new Vector3(0f, 0f, -distance);
                _camera.nearClipPlane = 0.1f;
                _camera.farClipPlane = distance + extent.magnitude + 10f;
            }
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
            _previewHighlight = _draft.highlightNeighbors;
            _configOpen = true;
        }

        private void CloseConfig()
        {
            if (_configOpen)
            {
                // プレビュー中の見た目を、確定している設定に戻す
                _view.SetAppearance(_settings.thickness, _settings.highlightNeighbors);
                ResetCameraAngles();
                FitCamera();
            }
            _configOpen = false;
            _draft = null;
        }

        // Config で見た目を変えている間は、盤面にすぐ反映して確認できるようにする
        private void PreviewAppearance()
        {
            if (!Mathf.Approximately(_draft.thickness, _view.Thickness) || _draft.highlightNeighbors != _previewHighlight)
            {
                _previewHighlight = _draft.highlightNeighbors;
                _view.SetAppearance(_draft.thickness, _draft.highlightNeighbors);
                FitCamera();
            }
            if (!Mathf.Approximately(_draft.viewTilt, _viewTilt) || !Mathf.Approximately(_viewYaw, 0f))
            {
                _viewTilt = _draft.viewTilt;
                _viewYaw = 0f;
                FitCamera();
            }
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
            GUILayout.Space(8);

            // 見た目（ゲームを続けたまま変更でき、盤面にすぐ反映される）
            GUILayout.Label("Appearance (previewed live)", _sectionStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Thickness: {_draft.thickness:0.00}", GUILayout.Width(150));
            float thickness = GUILayout.HorizontalSlider(_draft.thickness, GameSettings.MinThickness, GameSettings.MaxThickness);
            _draft.thickness = Mathf.Round(thickness * 20f) / 20f;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label($"View tilt: {_draft.viewTilt:0}°", GUILayout.Width(150));
            _draft.viewTilt = Mathf.Round(GUILayout.HorizontalSlider(_draft.viewTilt, 0f, GameSettings.MaxViewTilt));
            GUILayout.EndHorizontal();

            _draft.highlightNeighbors = GUILayout.Toggle(_draft.highlightNeighbors, " Highlight neighbors of the cell under the cursor");
            GUILayout.Label("Arrow keys rotate / tilt the camera during play (Home resets).", _noteStyle);

            PreviewAppearance();

            GUILayout.FlexibleSpace();

            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            bool rulesChanged = !_settings.HasSameRules(_draft);
            if (GUILayout.Button(rulesChanged ? "Apply & New Game" : "Apply", GUILayout.Width(170), GUILayout.Height(36)))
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
