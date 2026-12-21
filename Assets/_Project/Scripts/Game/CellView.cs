using UnityEngine;

namespace Mine3D.Game
{
    /// <summary>1 セルの見た目の指定。BoardView が盤面の状態から決めて CellView に渡す。</summary>
    public struct CellLook
    {
        /// <summary>本体（角柱）の上面の色。側面はこれを暗くした色。</summary>
        public Color Color;

        /// <summary>本体の厚み（基準に対する比率）。</summary>
        public float Height;

        /// <summary>本体を表示するか（3D の開けたマスでは消して、奥を見通せるようにする）。</summary>
        public bool ShowBody;

        /// <summary>ラベルの文字（空なら非表示）。</summary>
        public string Text;

        /// <summary>ラベルの色。</summary>
        public Color TextColor;

        /// <summary>
        /// ラベルをマスの空間の中央に浮かべ、常にカメラの方へ向ける（3D の数字）。
        /// false なら本体の上面に貼り付ける。
        /// </summary>
        public bool FloatingLabel;

        /// <summary>輪郭線（格子）を表示するか。</summary>
        public bool ShowFrame;

        /// <summary>輪郭線の色。</summary>
        public Color FrameColor;

        /// <summary>
        /// 大きさの比率（1 で通常）。1 未満は 3D のフォーカス外の層の縮小表示で、
        /// 奥の層が見えるように小さくし、ラベル・輪郭線・クリック判定を無効にする。
        /// </summary>
        public float Footprint;
    }

    /// <summary>
    /// 1 セル分の見た目（角柱の本体・輪郭線・文字ラベル）。状態の判断はせず、渡された見た目をそのまま描くだけ。
    /// 形（正方形・三角形・六角形など）は BoardView から渡されるメッシュで決まる。
    /// 角柱はセルの基準面（z = 0）に底面を置き、カメラ側（-Z 方向）に向かって伸びる。
    /// </summary>
    public sealed class CellView : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); // URP のシェーダー
        private static readonly int ColorId = Shader.PropertyToID("_Color");         // 組み込みシェーダー（予備）

        private Transform _body;
        private MeshRenderer _bodyRenderer;
        private MeshCollider _bodyCollider;
        private Transform _frame;
        private MeshRenderer _frameRenderer;
        private Transform _labelTransform;
        private TextMesh _label;
        private SphereCollider _labelCollider;
        private MaterialPropertyBlock _capBlock;
        private MaterialPropertyBlock _sideBlock;
        private MaterialPropertyBlock _frameBlock;
        private float _thicknessUnit;
        private float _sideShade;
        private bool _floatingLabel;

        /// <summary>盤面上のセルのインデックス。</summary>
        public int Index { get; private set; }

        /// <summary>BoardView から生成直後に呼ばれる。</summary>
        /// <param name="index">セルのインデックス。</param>
        /// <param name="prismMesh">厚み 1 の角柱メッシュ（セル中心が原点。サブメッシュ 0 が上下面、1 が側面）。</param>
        /// <param name="frameMesh">厚み 1 の輪郭線メッシュ（不要なら null）。</param>
        /// <param name="bodyMaterial">本体のマテリアル（色は MaterialPropertyBlock で個別に変える）。</param>
        /// <param name="frameMaterial">輪郭線のマテリアル。</param>
        /// <param name="font">ラベルのフォント。</param>
        /// <param name="labelHeight">ラベルの文字の高さ（ワールド単位）。</param>
        /// <param name="thicknessUnit">厚みの基準（ワールド単位）。3D ではマス 1 つの高さ。</param>
        /// <param name="sideShade">側面の明るさ（上面の色に掛ける係数）。立体感を出すため上面より暗くする。</param>
        public void Initialize(int index, Mesh prismMesh, Mesh frameMesh, Material bodyMaterial, Material frameMaterial,
            Font font, float labelHeight, float thicknessUnit, float sideShade)
        {
            Index = index;
            _thicknessUnit = thicknessUnit;
            _sideShade = sideShade;
            _capBlock = new MaterialPropertyBlock();
            _sideBlock = new MaterialPropertyBlock();
            _frameBlock = new MaterialPropertyBlock();

            // 本体の角柱（クリック判定も本体の形と厚みに合わせる）
            var body = new GameObject("Body");
            _body = body.transform;
            _body.SetParent(transform, false);
            body.AddComponent<MeshFilter>().sharedMesh = prismMesh;
            _bodyRenderer = body.AddComponent<MeshRenderer>();
            _bodyRenderer.sharedMaterials = new[] { bodyMaterial, bodyMaterial };
            _bodyRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _bodyRenderer.receiveShadows = false;
            _bodyCollider = body.AddComponent<MeshCollider>();
            _bodyCollider.sharedMesh = prismMesh;

            // 輪郭線（マス 1 つ分の高さで固定）
            if (frameMesh != null)
            {
                var frame = new GameObject("Frame");
                _frame = frame.transform;
                _frame.SetParent(transform, false);
                _frame.localScale = new Vector3(1f, 1f, thicknessUnit);
                _frame.localPosition = new Vector3(0f, 0f, -thicknessUnit * 0.5f);
                frame.AddComponent<MeshFilter>().sharedMesh = frameMesh;
                _frameRenderer = frame.AddComponent<MeshRenderer>();
                _frameRenderer.sharedMaterial = frameMaterial;
                _frameRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _frameRenderer.receiveShadows = false;
                _frameRenderer.enabled = false;
            }

            // 数字などのラベル
            var labelObject = new GameObject("Label");
            _labelTransform = labelObject.transform;
            _labelTransform.SetParent(transform, false);
            _label = labelObject.AddComponent<TextMesh>();
            _label.font = font;
            _label.fontSize = 64;
            _label.characterSize = labelHeight * 10f / _label.fontSize;
            _label.anchor = TextAnchor.MiddleCenter;
            _label.alignment = TextAlignment.Center;
            var labelRenderer = labelObject.GetComponent<MeshRenderer>();
            labelRenderer.sharedMaterial = font.material;
            labelRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // 浮かべた数字にカーソルを合わせられるよう、数字のまわりだけにクリック判定を置く
            // （開けたマス全体に判定を置くと、その奥のマスをクリックできなくなるため）
            _labelCollider = labelObject.AddComponent<SphereCollider>();
            _labelCollider.radius = labelHeight * 0.6f;
            _labelCollider.enabled = false;
        }

        /// <summary>見た目を反映する。</summary>
        public void Apply(CellLook look)
        {
            float footprint = look.Footprint <= 0f ? 1f : look.Footprint;
            bool normal = footprint >= 0.999f;
            string text = normal ? look.Text ?? string.Empty : string.Empty;

            // 本体
            var side = new Color(look.Color.r * _sideShade, look.Color.g * _sideShade, look.Color.b * _sideShade, look.Color.a);
            _capBlock.SetColor(BaseColorId, look.Color);
            _capBlock.SetColor(ColorId, look.Color);
            _sideBlock.SetColor(BaseColorId, side);
            _sideBlock.SetColor(ColorId, side);
            _bodyRenderer.SetPropertyBlock(_capBlock, PrismMeshBuilder.CapSubMesh);
            _bodyRenderer.SetPropertyBlock(_sideBlock, PrismMeshBuilder.SideSubMesh);

            // 底面を z = 0 にそろえ、厚みの分だけカメラ側へ伸ばす（縮小表示のときは本来の位置の中ほどに小さく置く）
            float fullDepth = Mathf.Max(0.001f, _thicknessUnit * look.Height);
            _body.localScale = new Vector3(footprint, footprint, fullDepth * footprint);
            _body.localPosition = new Vector3(0f, 0f, -fullDepth * 0.5f);
            _bodyRenderer.enabled = look.ShowBody;
            _bodyCollider.enabled = look.ShowBody && normal;

            // 輪郭線
            if (_frameRenderer != null)
            {
                bool showFrame = look.ShowFrame && normal;
                _frameRenderer.enabled = showFrame;
                if (showFrame)
                {
                    _frameBlock.SetColor(BaseColorId, look.FrameColor);
                    _frameBlock.SetColor(ColorId, look.FrameColor);
                    _frameRenderer.SetPropertyBlock(_frameBlock);
                }
            }

            // ラベル
            _floatingLabel = look.FloatingLabel;
            if (_floatingLabel)
            {
                // マス 1 つ分の空間の中央に浮かべる（向きは FaceCamera で毎フレーム合わせる）
                _labelTransform.localPosition = new Vector3(0f, 0f, -_thicknessUnit * 0.5f);
            }
            else
            {
                // 本体の上面の少し手前に貼り付ける
                _labelTransform.localPosition = new Vector3(0f, 0f, -fullDepth - 0.01f);
                _labelTransform.localRotation = Quaternion.identity;
            }
            _label.text = text;
            _label.color = look.TextColor;
            _labelCollider.enabled = _floatingLabel && normal && text.Length > 0;
        }

        /// <summary>浮かべたラベルをカメラの方へ向ける（毎フレーム BoardView から呼ばれる）。</summary>
        public void FaceCamera(Quaternion cameraRotation)
        {
            if (_floatingLabel) _labelTransform.rotation = cameraRotation;
        }
    }
}
