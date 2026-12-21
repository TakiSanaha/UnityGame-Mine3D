# CLAUDE.md — UnityGame-Mine3D

Claude Code がこのリポジトリで作業するときのルールと前提。

## プロジェクト概要

- Unity を使った 3D ゲーム開発のお試し（試作）。題材は 3D 空間で地雷の位置を推定する「3D マインスイーパ」。完成品として作り込むことは目的にしておらず、UI・見た目・性能などは最低限（README の「試作としての位置づけと制約」を参照）。
- 現在は 2D マインスイーパ（正方形・正六角形のマス）と、それを層として積み重ねた 3D モード（互い違いの立方体・六角柱。大きさは 6〜18 の立方体状か自由入力）がある。3D は上下の層をずらして積む構成をベースにする（立方体は半マス横、六角柱は「3 マスが集まる角」の真上へ斜め）。正三角形は試したうえでゲームからは外した（Core の `Tiling` には残っている）。
- Unity 6000.7.1f1 / URP（Universal 3D テンプレート）/ 入力は Input System（旧 Input Manager は無効）。

## フォルダ構成

```
Assets/_Project/                 … 自作のものはすべてここに置く
  Scripts/Core/                  … ゲームロジック（Mine3D.Core.asmdef、Unity 非依存）
  Scripts/Game/                  … 表示・入力・HUD（Mine3D.Game.asmdef）
  Scripts/Editor/                … エディタ拡張（Mine3D.Editor.asmdef）
  Tests/EditMode/                … Core のテスト（Mine3D.Core.Tests.asmdef、NUnit）
  Scenes/                        … シーン（メニュー「Mine3D」から生成）
DotnetTests/                     … Unity を起動せずに Core のテストを回す .NET プロジェクト
```

`Assets/Scenes`・`Assets/Settings`・`Assets/TutorialInfo` は URP テンプレート由来。`Settings` は URP の設定なので消さないこと。

## 設計の原則

- **Core は Unity に依存させない。** `Mine3D.Core.asmdef` は `noEngineReferences: true`。`UnityEngine` を使うコードは `Game` 側に書く。
- 盤面の形は `IBoardTopology`（セル数と隣接関係だけ）で抽象化している。ルール（`MinesweeperBoard`）は形を知らない。
  - `Tiling` + `TilingTopology`: 2D の多角形タイリング（正方形・正三角形・正六角形・互い違いの正方形）。頂点を整数の格子点で持ち、共有する頂点の並び方から接し方を判定する（1 点＝頂点、一直線上の 2 点以上＝辺、一直線上にない 3 点以上＝面）。互い違いの正方形は左右の辺の中点も頂点に含め、半マスずれた隣とも辺で接すると判定できるようにしている。`NeighborMode` で「辺のみ／頂点も含む」を切り替える。新しい形を足すときは `Tiling` に頂点の作り方を追加するだけでよい。
  - `LayeredTopology`: `Tiling` を層として積み重ねた 3D 盤面（層ごとに別の `Tiling` を渡せる）。セルを「平面の多角形の内部と周上の格子点 × 層の境界」の点の集合で持ち、共有する点の並び方で接し方（面・辺・頂点）を求める。内部の点も使うので、上下の層で面の一部どうしが重なる場合も面と判定できる。`SolidNeighborMode` で切り替える。インデックスは「層内インデックス + 層 × 1 層のセル数」、層 0 が最も手前。
  - 3D は層ごとに `Tiling.Create` の phase 0/1 を交互にして積む。
    - 立方体は `TileShape.StaggeredSquare`（1 列おきに半マス縦にずらした正方形）を、層ごとに半マス横にずらす。頂点だけの接触がない（中間の層の近傍: 面 12・辺も含めて 16）。
    - 六角柱は層ごとに斜め（x: 幅の半分、y: 辺の半分）にずらし、中心が下の層の「3 マスが集まる角」の真上に来るようにする。上下の層の 3 マスと面の 1/3 ずつが重なる（近傍 12、面のみで固定）。頂点だけで接するマスも上下に 3 つずつあるが数えない。横だけのずらしは重なりが 42%・42%・8%・8% と不均等で分かりにくかったため不採用。
  - 上下の層で面の一部が細い形で重なる場合も取りこぼさないよう、`LayeredTopology` は格子を 2 倍に細かくしてから点を拾う。
  - 接し方の判定は `SharedVertexNeighbors` に共通化している。
  - `GridTopology`: N 次元の直交格子（ムーア近傍）。立方体の `LayeredTopology`（すべて隣接）と同じ結果になる（テストで確認）。
  - 3D 化の作業の中心は `Game` 側（並べ方・カメラ・断面表示などの見せ方・入力）。
- 2D と 3D は Config の Mode で切り替える別モード（`GameSettings.dimension`）。形・大きさ（`SizePreset`）・地雷の割合は 2D と 3D で別々に持つ。2D の隣接は固定（正方形 8・六角形 6）、3D の立方体だけ面のみ／辺も含むを選べる（六角柱は面のみ。`GameSettings.EffectiveSolidNeighborMode`）。
- 3D のマスの高さは形で決まる（立方体＝辺の長さ、六角柱＝辺の長さの 2 倍）。層の間隔は Config の Layer gap。層にフォーカスすると、ほかの層は縮小表示してクリック対象から外す。
- 3D の開けたマスは本体を消して輪郭線（`PrismMeshBuilder.BuildFrame`）を残し、数字はマスの空間の中央にビルボード表示する。数字のまわりにだけ小さな当たり判定を置き、奥のマスのクリックを妨げないようにしている。見た目は `BoardView.Describe` が `CellLook` として決め、`CellView.Apply` が描く。
- 視点は左ドラッグ・矢印キーで回転、ホイールボタンのドラッグで平行移動、ホイールでズーム。クリック（左・中）は「ドラッグしなかったボタンの離し」で判定する。3D のカメラは盤面を囲む球が収まる距離に置く（回転しても距離が変わらない）。
- 表示側は `Tiling` の頂点から角柱メッシュ（`PrismMeshBuilder`）を作ってセルを描く。角柱は底面を z = 0 にそろえてカメラ側（-Z）へ伸ばす。メッシュは上下面と側面でサブメッシュを分け、側面を暗くして立体感を出している（ライティングに頼らない Unlit 表示）。
- 2D のカメラは傾き 0 なら真上からの平行投影、それ以外は斜めからの透視投影（`MinesweeperGame.FitCamera`）。
- ゲーム設定は `GameSettings` にまとめ、Config メニューで切り替えて PlayerPrefs に保存する。ルール（形・隣接・大きさ・地雷数）が変わると新しいゲーム、見た目（厚み・層の間隔・傾き・隣接マスの強調）だけなら続けたまま反映する。
- 3D の Large（18×18×18 ＝ 5,832 マス）ではセルごとに GameObject・MeshCollider・TextMesh を持つため重くなりうる。重さが問題になったら、描画のまとめ（GPU インスタンシング等）やクリック判定の方式を見直す。
- `MinesweeperBoard` は状態が変わったセルの一覧を返す。表示側はそれを受けて必要なセルだけ更新する。

## 検証の手順

Claude Code からは Unity エディタを操作できない。次の 2 段階で確認する。

1. **ロジック**: `dotnet test DotnetTests`
   - Core と EditMode テストのソースをそのまま参照してビルドする。C# 9 に固定しているので、Unity で使えない構文もここで検出できる。
   - main へのプッシュ時に GitHub Actions（`.github/workflows/core-tests.yml`）でも自動実行される。
   - 手元で NuGet に接続できない環境では、プッシュ後の Actions の結果で確認する。Core や Tests を変更したら、全件成功を確認してから完了報告する。
2. **表示・操作（ユーザーが確認）**: Unity エディタで Play。Test Runner（Window > General > Test Runner）の EditMode でも同じテストが走る。
   - Game / Editor 側のコードは Unity でしかコンパイルできない。変更したときは、Unity の Console にエラーが出ていないか確認してもらうよう依頼する。

## コーディング規約

- C# 9 まで（file-scoped namespace などの C# 10 以降の構文は使わない）。
- コメント・ドキュメントは日本語。ゲーム内の表示文字列は当面英語（フォントの都合）。
- private フィールドは `_camelCase`、Inspector に出すフィールドは `[SerializeField] private` + camelCase。
- 非推奨 API（`FindObjectOfType` や旧 `Input` クラスなど）は使わない。

## やってはいけないこと

- `.unity` / `.prefab` / `.asset` の YAML を手で書き換えない（参照が壊れやすい）。シーンやオブジェクトを作る必要があれば、Editor スクリプト（メニュー）かランタイム生成で行う。
- `.meta` ファイルを手で作らない・消さない。Unity が生成したものはスクリプト本体と一緒にコミットする。
- `Library/` `Temp/` `Logs/` `UserSettings/` には触れない（Git 管理外の生成物）。

## Git の運用

- コミット・プッシュは Claude が行ってよい。コミットは作業のまとまりごとに分け、メッセージは日本語で「何を・なぜ」が分かるように書く。
- force push・履歴の書き換え・ブランチの削除は、ユーザーの明示的な指示がない限り行わない。
- 画像・モデル・音声などは Git LFS 管理（`.gitattributes`）。LFS が使えない環境からは、これらのファイルをコミットしない。
- 親フォルダ `scripts` は別のリポジトリで、このリポジトリはそこに gitlink（コミットの参照）として登録されている。親側の更新はユーザーが行う。
