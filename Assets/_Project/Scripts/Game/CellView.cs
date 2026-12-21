using UnityEngine;

namespace Mine3D.Game
{
    /// <summary>1 セル分の見た目（立方体の本体＋文字ラベル）。状態の判断はせず、渡された見た目をそのまま描くだけ。</summary>
    public sealed class CellView : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); // URP のシェーダー
        private static readonly int ColorId = Shader.PropertyToID("_Color");         // 組み込みシェーダー（予備）

        private Transform _body;
        private MeshRenderer _bodyRenderer;
        private Transform _labelTransform;
        private TextMesh _label;
        private MaterialPropertyBlock _block;
        private float _cellSize;

        /// <summary>盤面上のセルのインデックス。</summary>
        public int Index { get; private set; }

        /// <summary>BoardView から生成直後に呼ばれる。</summary>
        public void Initialize(int index, float cellSize, float gap, Material bodyMaterial, Font font, float labelScale)
        {
            Index = index;
            _cellSize = cellSize;
            _block = new MaterialPropertyBlock();

            // クリック判定用のコライダー（見た目の高さに関係なく一定）
            var collider = gameObject.AddComponent<BoxCollider>();
            collider.size = new Vector3(cellSize, cellSize, cellSize * 0.6f);

            // 本体の立方体（コライダーは不要なので外す）
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Body";
            Destroy(body.GetComponent<Collider>());
            _body = body.transform;
            _body.SetParent(transform, false);
            float bodySize = cellSize - gap;
            _body.localScale = new Vector3(bodySize, bodySize, bodySize);
            _bodyRenderer = body.GetComponent<MeshRenderer>();
            _bodyRenderer.sharedMaterial = bodyMaterial;
            _bodyRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _bodyRenderer.receiveShadows = false;

            // 数字などのラベル（カメラは -Z 側から +Z 方向を見ている前提）
            var labelObject = new GameObject("Label");
            _labelTransform = labelObject.transform;
            _labelTransform.SetParent(transform, false);
            _label = labelObject.AddComponent<TextMesh>();
            _label.font = font;
            _label.fontSize = 64;
            _label.characterSize = cellSize * labelScale * 10f / _label.fontSize;
            _label.anchor = TextAnchor.MiddleCenter;
            _label.alignment = TextAlignment.Center;
            var labelRenderer = labelObject.GetComponent<MeshRenderer>();
            labelRenderer.sharedMaterial = font.material;
            labelRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>見た目を反映する。</summary>
        /// <param name="color">本体の色。</param>
        /// <param name="heightRatio">本体の厚み（セルの大きさに対する比率）。未開封は厚く、開封済みは薄くする。</param>
        /// <param name="text">ラベルの文字（空なら非表示）。</param>
        /// <param name="textColor">ラベルの色。</param>
        public void Apply(Color color, float heightRatio, string text, Color textColor)
        {
            _block.SetColor(BaseColorId, color);
            _block.SetColor(ColorId, color);
            _bodyRenderer.SetPropertyBlock(_block);

            float depth = _cellSize * heightRatio;
            var scale = _body.localScale;
            _body.localScale = new Vector3(scale.x, scale.y, depth);

            // 本体の手前の面（-Z 側）の少し手前にラベルを置く
            _labelTransform.localPosition = new Vector3(0f, 0f, -depth * 0.5f - 0.01f);
            _label.text = text ?? string.Empty;
            _label.color = textColor;
        }
    }
}
