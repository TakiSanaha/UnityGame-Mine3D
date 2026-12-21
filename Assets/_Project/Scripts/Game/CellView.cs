using UnityEngine;

namespace Mine3D.Game
{
    /// <summary>
    /// 1 セル分の見た目（角柱の本体＋文字ラベル）。状態の判断はせず、渡された見た目をそのまま描くだけ。
    /// 形（正方形・三角形・六角形）は BoardView から渡されるメッシュで決まる。
    /// 角柱は盤面の基準面（z = 0）に底面を置き、カメラ側（-Z 方向）に向かって伸びる。
    /// </summary>
    public sealed class CellView : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); // URP のシェーダー
        private static readonly int ColorId = Shader.PropertyToID("_Color");         // 組み込みシェーダー（予備）

        private Transform _body;
        private MeshRenderer _bodyRenderer;
        private Transform _labelTransform;
        private TextMesh _label;
        private MaterialPropertyBlock _capBlock;
        private MaterialPropertyBlock _sideBlock;
        private float _thicknessUnit;
        private float _sideShade;

        /// <summary>盤面上のセルのインデックス。</summary>
        public int Index { get; private set; }

        /// <summary>BoardView から生成直後に呼ばれる。</summary>
        /// <param name="index">セルのインデックス。</param>
        /// <param name="prismMesh">厚み 1 の角柱メッシュ（セル中心が原点。サブメッシュ 0 が上下面、1 が側面）。</param>
        /// <param name="bodyMaterial">本体のマテリアル（色は MaterialPropertyBlock で個別に変える）。</param>
        /// <param name="font">ラベルのフォント。</param>
        /// <param name="labelHeight">ラベルの文字の高さ（ワールド単位）。</param>
        /// <param name="thicknessUnit">厚みの基準（ワールド単位）。Apply の heightRatio に掛ける。</param>
        /// <param name="sideShade">側面の明るさ（上面の色に掛ける係数）。立体感を出すため上面より暗くする。</param>
        public void Initialize(int index, Mesh prismMesh, Material bodyMaterial, Font font, float labelHeight, float thicknessUnit, float sideShade)
        {
            Index = index;
            _thicknessUnit = thicknessUnit;
            _sideShade = sideShade;
            _capBlock = new MaterialPropertyBlock();
            _sideBlock = new MaterialPropertyBlock();

            // 本体の角柱（クリック判定も本体の形と厚みに合わせる）
            var body = new GameObject("Body");
            _body = body.transform;
            _body.SetParent(transform, false);
            body.AddComponent<MeshFilter>().sharedMesh = prismMesh;
            _bodyRenderer = body.AddComponent<MeshRenderer>();
            _bodyRenderer.sharedMaterials = new[] { bodyMaterial, bodyMaterial };
            _bodyRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _bodyRenderer.receiveShadows = false;
            body.AddComponent<MeshCollider>().sharedMesh = prismMesh;

            // 数字などのラベル（カメラは -Z 側から盤面を見ている前提）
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
        }

        /// <summary>見た目を反映する。</summary>
        /// <param name="color">上面の色（側面はこれを暗くした色）。</param>
        /// <param name="heightRatio">本体の厚み（基準に対する比率）。未開封は厚く、開封済みは薄くする。</param>
        /// <param name="text">ラベルの文字（空なら非表示）。</param>
        /// <param name="textColor">ラベルの色。</param>
        public void Apply(Color color, float heightRatio, string text, Color textColor)
        {
            var side = new Color(color.r * _sideShade, color.g * _sideShade, color.b * _sideShade, color.a);
            _capBlock.SetColor(BaseColorId, color);
            _capBlock.SetColor(ColorId, color);
            _sideBlock.SetColor(BaseColorId, side);
            _sideBlock.SetColor(ColorId, side);
            _bodyRenderer.SetPropertyBlock(_capBlock, PrismMeshBuilder.CapSubMesh);
            _bodyRenderer.SetPropertyBlock(_sideBlock, PrismMeshBuilder.SideSubMesh);

            // 底面を z = 0 にそろえ、厚みの分だけカメラ側へ伸ばす
            float depth = Mathf.Max(0.001f, _thicknessUnit * heightRatio);
            _body.localScale = new Vector3(1f, 1f, depth);
            _body.localPosition = new Vector3(0f, 0f, -depth * 0.5f);

            // 上面の少し手前にラベルを置く
            _labelTransform.localPosition = new Vector3(0f, 0f, -depth - 0.01f);
            _label.text = text ?? string.Empty;
            _label.color = textColor;
        }
    }
}
