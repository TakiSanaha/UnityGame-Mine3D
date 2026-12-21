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
    /// - 左ドラッグ: 盤面のまわりを回るように視点を回転、ホイールボタンのドラッグ: 上下左右に平行移動、マウスホイール: ズーム
    /// - 右クリック: 旗の付け外し
    /// - 中クリック（ホイールボタンを動かさずに離す）: 周囲をまとめて開く
    /// - R キー: 同じ設定でやり直し
    /// - Esc キー / Config ボタン: Config メニューの開閉
    /// - 矢印キー: カメラの回転（左右）・傾き（上下）、Home キーで元に戻す
    /// - 3D のみ: Tab / PageDown で次の層、Shift+Tab / PageUp で前の層にフォーカス、数字キー 1〜9 で層を選択、0 ですべての層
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

        [SerializeField, Tooltip("ドラッグで視点を回すときの感度（度/ピクセル）")]
        private float dragSensitivity = 0.3f;

        [SerializeField, Tooltip("これ以上マウスが動いたらクリックではなくドラッグとみなす（ピクセル）")]
        private float dragThreshold = 6f;

        // HUD の高さ（基準解像度 720p での px）
        private const float HudHeight = 64f;
        private const float ReferenceScreenHeight = 720f;
        private const float ConfigWidth = 520f;
        private const float ConfigHeight = 620f;

        private static readonly string[] DimensionLabels = { "2D (plane)", "3D (layers)" };
        private static readonly string[] ShapeLabels = { "Square", "Hexagon" };
        private static readonly string[] SolidShapeLabels = { "Cube (staggered)", "Hex prism" };
        private static readonly TileShape[] Shapes = { TileShape.Square, TileShape.Hexagon };
        private static readonly Key[] LayerKeys =
        {
            Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9,
        };
        private static readonly string[] SizeNames = { "Small", "Medium", "Large", "Custom" };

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
        private float _zoom = 1f;

        // 左ボタンのドラッグ（視点の回転）とクリックの区別
        private bool _leftPressed;
        private bool _dragging;
        private Vector2 _pressPosition;
        private Vector2 _lastMousePosition;

        // ホイールボタンのドラッグ（平行移動）とクリックの区別
        private bool _middlePressed;
        private bool _middleDragging;
        private Vector2 _middlePressPosition;
        private Vector2 _middleLastPosition;

        // 平行移動の量（ワールド座標）と、画面 1 ピクセルあたりのワールドでの長さ（注視点の位置で）
        private Vector3 _pan;
        private float _worldPerPixel = 0.01f;

        private const float MinZoom = 0.3f;
        private const float MaxZoom = 3f;

        // 視点の傾きの上限。2D は真横手前まで、3D は裏側まで回り込める
        private float MaxTilt => _view != null && _view.Is3D ? 180f : 85f;

        // IMGUI のボタンで決まった操作。OnGUI の途中で画面構成を変えると IMGUI のレイアウトが崩れるため、次の Update で実行する
        private System.Action _pendingAction;

        // Config メニュー
        private bool _configOpen;
        private GameSettings _draft;
        private string _customColumnsText;
        private string _customRowsText;
        private string _customLayersText;
        private bool _customTextIs3D;
        private bool _previewHighlight;
        private float _previewThickness;
        private float _previewLayerGap;
        private float _previewTilt;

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
            _view.SetCamera(_camera);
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

            Tiling[] layerTilings;
            IBoardTopology topology;
            if (_settings.Is3D)
            {
                // 立方体は互い違い（レンガ積み）に並べ、層ごとに半マス横にずらす。
                // 六角柱は層ごとに、中心が下の層の「3 マスが集まる角」の真上に来るよう斜めにずらす
                var shape = _settings.solidShape == TileShape.Square ? TileShape.StaggeredSquare : _settings.solidShape;
                layerTilings = new Tiling[_size.Layers];
                for (int layer = 0; layer < _size.Layers; layer++)
                {
                    layerTilings[layer] = Tiling.Create(shape, _size.Columns, _size.Rows, layer % 2);
                }
                topology = new LayeredTopology(layerTilings, _settings.EffectiveSolidNeighborMode);
            }
            else
            {
                var tiling = Tiling.Create(_settings.shape, _size.Columns, _size.Rows);
                layerTilings = new[] { tiling };
                topology = tiling.CreateTopology(_settings.PlanarNeighborMode);
            }

            _board = new MinesweeperBoard(topology, _size.Mines, seed != 0 ? seed : (int?)null);
            ApplyAppearance(_settings);
            _view.Build(_board, layerTilings, _settings.Is3D);
            _pan = Vector3.zero;
            _viewTilt = Mathf.Clamp(_viewTilt, 0f, MaxTilt);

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
                ApplyAppearance(_settings);
                FitCamera();
            }
            else
            {
                NewGame();
            }
        }

        private void ApplyAppearance(GameSettings settings)
        {
            _view.SetAppearance(settings.thickness, settings.layerGap, settings.highlightNeighbors);
        }

        private void ResetCameraAngles()
        {
            _viewTilt = _settings.viewTilt;
            _viewYaw = 0f;
            _zoom = 1f;
            _pan = Vector3.zero;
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
                if (!_configOpen)
                {
                    HandleCameraKeys(keyboard);
                    HandleLayerKeys(keyboard);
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
            bool overHud = IsOverHud(mousePosition);

            // 左ボタン: 動かさずに離したらクリック、動かしたら視点の回転
            if (mouse.leftButton.wasPressedThisFrame && !overHud)
            {
                _leftPressed = true;
                _dragging = false;
                _pressPosition = mousePosition;
                _lastMousePosition = mousePosition;
            }
            bool leftClick = false;
            if (_leftPressed)
            {
                if (!_dragging && (mousePosition - _pressPosition).magnitude > dragThreshold) _dragging = true;
                if (_dragging)
                {
                    var delta = mousePosition - _lastMousePosition;
                    RotateView(-delta.x * dragSensitivity, delta.y * dragSensitivity);
                }
                _lastMousePosition = mousePosition;

                if (mouse.leftButton.wasReleasedThisFrame || !mouse.leftButton.isPressed)
                {
                    leftClick = !_dragging;
                    _leftPressed = false;
                    _dragging = false;
                }
            }

            // ホイールボタン: 動かさずに離したらクリック（周囲をまとめて開く）、動かしたら平行移動
            if (mouse.middleButton.wasPressedThisFrame && !overHud)
            {
                _middlePressed = true;
                _middleDragging = false;
                _middlePressPosition = mousePosition;
                _middleLastPosition = mousePosition;
            }
            bool middleClick = false;
            if (_middlePressed)
            {
                if (!_middleDragging && (mousePosition - _middlePressPosition).magnitude > dragThreshold) _middleDragging = true;
                if (_middleDragging)
                {
                    var delta = mousePosition - _middleLastPosition;
                    var rotation = _camera.transform.rotation;
                    // 画面上でつかんだ盤面がマウスについてくるように、カメラを逆向きに動かす
                    _pan -= (rotation * Vector3.right * delta.x + rotation * Vector3.up * delta.y) * _worldPerPixel;
                    FitCamera();
                }
                _middleLastPosition = mousePosition;

                if (mouse.middleButton.wasReleasedThisFrame || !mouse.middleButton.isPressed)
                {
                    middleClick = !_middleDragging;
                    _middlePressed = false;
                    _middleDragging = false;
                }
            }

            // ホイール: ズーム
            float scroll = mouse.scroll.ReadValue().y;
            if (!overHud && Mathf.Abs(scroll) > 0.01f)
            {
                _zoom = Mathf.Clamp(_zoom * (scroll > 0f ? 0.9f : 1.1f), MinZoom, MaxZoom);
                FitCamera();
            }

            if (overHud || _dragging || _middleDragging)
            {
                _view.SetHover(-1);
                return;
            }

            int index;
            _view.TryGetCellIndex(_camera.ScreenPointToRay(mousePosition), out index);
            _view.SetHover(index);
            if (index < 0) return;

            if (leftClick)
            {
                // 開封済みの数字セルを左クリックしたら、まとめて開く（よくある便利操作）
                var changed = _board.GetState(index) == CellState.Revealed
                    ? _board.Chord(index)
                    : _board.Reveal(index);
                AfterAction(changed);
            }
            else if (middleClick)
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

        // ---- 3D の層フォーカス ----

        private void HandleLayerKeys(Keyboard keyboard)
        {
            if (!_view.Is3D) return;

            int focus = _view.FocusLayer;
            bool shift = keyboard.shiftKey.isPressed;
            bool next = (keyboard.tabKey.wasPressedThisFrame && !shift) || keyboard.pageDownKey.wasPressedThisFrame;
            bool previous = (keyboard.tabKey.wasPressedThisFrame && shift) || keyboard.pageUpKey.wasPressedThisFrame;
            if (next)
            {
                // すべて → 1 層目 → 2 層目 → … → すべて
                focus = focus + 1 >= _view.Layers ? -1 : focus + 1;
            }
            else if (previous)
            {
                focus = focus < 0 ? _view.Layers - 1 : focus - 1;
            }
            if (keyboard.digit0Key.wasPressedThisFrame) focus = -1;
            for (int i = 0; i < LayerKeys.Length && i < _view.Layers; i++)
            {
                if (keyboard[LayerKeys[i]].wasPressedThisFrame) focus = i;
            }

            if (focus != _view.FocusLayer)
            {
                _view.SetFocusLayer(focus);
                _view.SetHover(-1);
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
                _zoom = 1f;
                _pan = Vector3.zero;
                FitCamera();
            }

            SetViewAngles(yaw, tilt);
        }

        // 視点を相対的に回す（ドラッグ用）
        private void RotateView(float deltaYaw, float deltaTilt)
        {
            SetViewAngles(_viewYaw + deltaYaw, _viewTilt + deltaTilt);
        }

        private void SetViewAngles(float yaw, float tilt)
        {
            yaw = Mathf.Repeat(yaw + 180f, 360f) - 180f;
            tilt = Mathf.Clamp(tilt, 0f, MaxTilt);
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
            var center = _view.Center + new Vector3(0f, 0f, -_view.StackDepth * 0.5f) + _pan;

            // カメラは盤面の手前（-Z 側）にあり、傾けると盤面の下側から見上げる位置へ回り込む
            var rotation = Quaternion.AngleAxis(_viewYaw, Vector3.forward) * Quaternion.AngleAxis(-_viewTilt, Vector3.right);
            _camera.transform.rotation = rotation;

            if (_view.Is3D)
            {
                // 3D: どの向きから見ても盤面全体（を囲む球）が画面に収まる距離に置く（回転しても距離が変わらない）
                _camera.orthographic = false;
                _camera.fieldOfView = fieldOfView;

                var size = _view.Size;
                float depth = _view.StackDepth;
                float radius = 0.5f * Mathf.Sqrt(size.x * size.x + size.y * size.y + depth * depth) * (1f + margin * 2f);
                float tanV = Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad);
                float halfV = Mathf.Atan(tanV * available);
                float halfH = Mathf.Atan(tanV * aspect);
                float distance = radius / Mathf.Sin(Mathf.Min(halfV, halfH)) * _zoom;
                _worldPerPixel = 2f * distance * tanV / Screen.height;

                var target = center + rotation * Vector3.up * (distance * tanV * hudFraction);
                _camera.transform.position = target + rotation * new Vector3(0f, 0f, -distance);
                _camera.nearClipPlane = 0.05f;
                _camera.farClipPlane = distance + radius * 2f + 10f;
            }
            else if (_viewTilt < 0.5f)
            {
                _camera.orthographic = true;
                float sizeForHeight = extent.y * 0.5f / available;
                float sizeForWidth = extent.x * 0.5f / aspect;
                float orthographicSize = Mathf.Max(sizeForHeight, sizeForWidth) * _zoom;
                _camera.orthographicSize = orthographicSize;
                _worldPerPixel = 2f * orthographicSize / Screen.height;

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
                float halfHeight = extent.y * 0.5f * Mathf.Cos(tiltRad) + _view.StackDepth * 0.5f * Mathf.Sin(tiltRad);
                float halfWidth = extent.x * 0.5f;
                float distance = Mathf.Max(halfHeight / (tanV * available), halfWidth / tanH);
                // 手前側の縁はカメラに近いぶん大きく見えるので、その分だけ離す
                distance += extent.y * 0.5f * Mathf.Sin(tiltRad);
                distance *= _zoom;
                _worldPerPixel = 2f * distance * tanV / Screen.height;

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
            ResetCustomTexts();
            _previewHighlight = _draft.highlightNeighbors;
            _previewThickness = _draft.thickness;
            _previewLayerGap = _draft.layerGap;
            _previewTilt = _draft.viewTilt;
            _configOpen = true;
        }

        // 自由入力欄の文字列を、現在のモードの値で初期化する
        private void ResetCustomTexts()
        {
            _customTextIs3D = _draft.Is3D;
            _customColumnsText = (_customTextIs3D ? _draft.customColumns3D : _draft.customColumns2D).ToString();
            _customRowsText = (_customTextIs3D ? _draft.customRows3D : _draft.customRows2D).ToString();
            _customLayersText = _draft.customLayers3D.ToString();
        }

        private void CloseConfig()
        {
            if (_configOpen)
            {
                // プレビュー中の見た目を、確定している設定に戻す
                ApplyAppearance(_settings);
                if (_draft != null && !Mathf.Approximately(_draft.viewTilt, _settings.viewTilt))
                {
                    ResetCameraAngles();
                }
                FitCamera();
            }
            _configOpen = false;
            _draft = null;
        }

        // Config で見た目を変えている間は、盤面にすぐ反映して確認できるようにする
        private void PreviewAppearance()
        {
            if (!Mathf.Approximately(_draft.thickness, _previewThickness)
                || !Mathf.Approximately(_draft.layerGap, _previewLayerGap)
                || _draft.highlightNeighbors != _previewHighlight)
            {
                _previewThickness = _draft.thickness;
                _previewLayerGap = _draft.layerGap;
                _previewHighlight = _draft.highlightNeighbors;
                ApplyAppearance(_draft);
                FitCamera();
            }
            if (!Mathf.Approximately(_draft.viewTilt, _previewTilt))
            {
                _previewTilt = _draft.viewTilt;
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
                    int neighbors = _settings.GetActiveNeighborCount();
                    if (_settings.Is3D)
                    {
                        string shapeName = SolidShapeLabels[_settings.solidShape == TileShape.Hexagon ? 1 : 0];
                        string layer = _view.FocusLayer < 0 ? "All" : (_view.FocusLayer + 1).ToString();
                        status = $"{shapeName} {_size.Columns}x{_size.Rows}x{_size.Layers}  ({neighbors} nb)  Layer: {layer}/{_size.Layers} [Tab]";
                    }
                    else
                    {
                        status = $"{ShapeLabels[_settings.shape == TileShape.Hexagon ? 1 : 0]} {_size.Columns}x{_size.Rows}  ({neighbors} neighbors)";
                    }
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
            GUILayout.Space(4);

            // 画面の構成（どの項目を出すか）は、この描画の最初の値で決める。
            // IMGUI は 1 フレームに複数回 OnGUI を呼ぶため、途中で構成が変わるとレイアウトが崩れる。
            // 選択の変更は最後にまとめて _draft に反映する。
            bool is3D = _draft.Is3D;
            var sizePreset = _draft.ActiveSize;
            if (_customTextIs3D != is3D) ResetCustomTexts();

            // モード（2D / 3D）
            GUILayout.Label("Mode", _sectionStyle);
            int dimension = GUILayout.Toolbar((int)_draft.dimension, DimensionLabels, GUILayout.Height(30));
            GUILayout.Space(6);

            // マスの形（3D は隣接の定義も）
            GUILayout.Label("Cell shape", _sectionStyle);
            int shapeChoice;
            int neighborChoice = (int)_draft.solidNeighborMode;
            if (is3D)
            {
                int solidIndex = _draft.solidShape == TileShape.Hexagon ? 1 : 0;
                shapeChoice = GUILayout.Toolbar(solidIndex, SolidShapeLabels, GUILayout.Height(30));
                GUILayout.Space(6);

                var shapeForLabels = Shapes[solidIndex];
                bool isHexagon = shapeForLabels == TileShape.Hexagon;
                GUILayout.Label("Neighbors (cells counted by the numbers)", _sectionStyle);
                var neighborLabels = new[]
                {
                    $"Face ({GameSettings.GetSolidNeighborCount(shapeForLabels, SolidNeighborMode.Face)})",
                    $"+ Edge ({GameSettings.GetSolidNeighborCount(shapeForLabels, SolidNeighborMode.FaceOrEdge)})",
                };
                int current = Mathf.Min((int)_draft.solidNeighborMode, 1);
                GUI.enabled = !isHexagon;
                neighborChoice = GUILayout.Toolbar(current, neighborLabels, GUILayout.Height(30));
                GUI.enabled = true;
                GUILayout.Label(isHexagon
                    ? "Hex prisms: each layer is shifted diagonally so a cell sits over the corner of 3 cells below. It overlaps 3 cells above and 3 below by 1/3 each (12 neighbors; corner-only touches are not counted)."
                    : "Cubes: staggered by half a cell in a layer and shifted by half a cell between layers. No corner-only contact.", _noteStyle);
            }
            else
            {
                int planarIndex = _draft.shape == TileShape.Hexagon ? 1 : 0;
                shapeChoice = GUILayout.Toolbar(planarIndex, ShapeLabels, GUILayout.Height(30));
                GUILayout.Label($"Neighbors: square {GameSettings.GetNeighborCount(TileShape.Square)}, hexagon {GameSettings.GetNeighborCount(TileShape.Hexagon)}.", _noteStyle);
            }
            GUILayout.Space(6);

            // 大きさ
            GUILayout.Label(is3D ? "Size (columns x rows x layers)" : "Size (columns x rows)", _sectionStyle);
            var sizeLabels = new string[SizeNames.Length];
            for (int i = 0; i < SizeNames.Length; i++)
            {
                var preset = (SizePreset)i;
                sizeLabels[i] = preset == SizePreset.Custom ? SizeNames[i] : $"{SizeNames[i]} {_draft.DescribePreset(preset)}";
            }
            int sizeChoice = GUILayout.Toolbar((int)sizePreset, sizeLabels, GUILayout.Height(30));
            if (sizePreset == SizePreset.Custom)
            {
                GUILayout.BeginHorizontal();
                if (is3D)
                {
                    _customColumnsText = IntField("Columns", _customColumnsText, ref _draft.customColumns3D);
                    _customRowsText = IntField("Rows", _customRowsText, ref _draft.customRows3D);
                    _customLayersText = IntField("Layers", _customLayersText, ref _draft.customLayers3D);
                }
                else
                {
                    _customColumnsText = IntField("Columns", _customColumnsText, ref _draft.customColumns2D);
                    _customRowsText = IntField("Rows", _customRowsText, ref _draft.customRows2D);
                }
                GUILayout.EndHorizontal();
            }

            // 地雷の割合
            GUILayout.BeginHorizontal();
            float density = _draft.ActiveMineDensity;
            GUILayout.Label($"Mines: {density * 100f:0}%", GUILayout.Width(150));
            density = Mathf.Round(GUILayout.HorizontalSlider(density, GameSettings.MinMineDensity, GameSettings.MaxMineDensity) * 100f) / 100f;
            if (is3D) _draft.mineDensity3D = density;
            else _draft.mineDensity2D = density;
            GUILayout.EndHorizontal();

            var size = _draft.Resolve();
            string dimensions = is3D ? $"{size.Columns} x {size.Rows} x {size.Layers}" : $"{size.Columns} x {size.Rows}";
            GUILayout.Label($"Board: {dimensions} = {size.CellCount} cells, {size.Mines} mines", _noteStyle);
            if (is3D && size.CellCount > 3000)
            {
                GUILayout.Label("Large spaces may take a moment to build and run slower.", _noteStyle);
            }
            GUILayout.Space(6);

            // 見た目（ゲームを続けたまま変更でき、盤面にすぐ反映される）
            GUILayout.Label("Appearance (previewed live)", _sectionStyle);
            GUILayout.BeginHorizontal();
            if (is3D)
            {
                GUILayout.Label($"Layer gap: {_draft.layerGap:0.00}", GUILayout.Width(150));
                float layerGap = GUILayout.HorizontalSlider(_draft.layerGap, 0f, GameSettings.MaxLayerGap);
                _draft.layerGap = Mathf.Round(layerGap * 20f) / 20f;
            }
            else
            {
                GUILayout.Label($"Thickness: {_draft.thickness:0.00}", GUILayout.Width(150));
                float thickness = GUILayout.HorizontalSlider(_draft.thickness, GameSettings.MinThickness, GameSettings.MaxThickness);
                _draft.thickness = Mathf.Round(thickness * 20f) / 20f;
            }
            GUILayout.EndHorizontal();
            if (is3D)
            {
                GUILayout.Label("Cell height is fixed: cube = edge length, hex prism = 2 x edge length.", _noteStyle);
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label($"View tilt: {_draft.viewTilt:0}°", GUILayout.Width(150));
            _draft.viewTilt = Mathf.Round(GUILayout.HorizontalSlider(_draft.viewTilt, 0f, GameSettings.MaxViewTilt));
            GUILayout.EndHorizontal();

            _draft.highlightNeighbors = GUILayout.Toggle(_draft.highlightNeighbors, " Highlight neighbors of the cell under the cursor");
            GUILayout.Label(is3D
                ? "Drag: rotate, wheel-drag: pan, wheel: zoom, Home: reset.  Tab / PgUp / PgDn / 1-9: focus a layer, 0: all."
                : "Drag: rotate, wheel-drag: pan, wheel: zoom, Home: reset.", _noteStyle);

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

            // 選択の変更を反映する（次のフレームの描画から画面構成に反映される）
            if (_draft != null)
            {
                _draft.dimension = (BoardDimension)dimension;
                if (is3D)
                {
                    _draft.solidShape = Shapes[shapeChoice];
                    _draft.solidNeighborMode = (SolidNeighborMode)neighborChoice;
                    _draft.size3D = (SizePreset)sizeChoice;
                }
                else
                {
                    _draft.shape = Shapes[shapeChoice];
                    _draft.size2D = (SizePreset)sizeChoice;
                }
            }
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
