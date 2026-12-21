# CLAUDE.md — UnityGame-Mine3D

Claude Code がこのリポジトリで作業するときのルールと前提。

## プロジェクト概要

- 3D 空間で地雷の位置を推定する「3D マインスイーパ」を作るのが最終目標。
- 現在は第 1 段階として、2D マインスイーパ（正方形・正三角形・正六角形のマス）を Unity で動かしている。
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
  - `Tiling` + `TilingTopology`: 2D の多角形タイリング（正方形・正三角形・正六角形）。頂点を整数の格子点で持ち、共有する頂点の数から隣接を求める（2 個以上＝辺を共有、1 個＝頂点だけを共有）。`NeighborMode` で「辺のみ／頂点も含む」を切り替える。新しい形を足すときは `Tiling` に頂点の作り方を追加するだけでよい。
  - `GridTopology`: N 次元の直交格子（ムーア近傍）。3D の立方格子に使える。
  - 3D 化の作業の中心は `Game` 側（並べ方・カメラ・断面表示などの見せ方・入力）。
- 表示側は `Tiling` の頂点から角柱メッシュ（`PrismMeshBuilder`）を作ってセルを描く。角柱は底面を z = 0 にそろえてカメラ側（-Z）へ伸ばす。メッシュは上下面と側面でサブメッシュを分け、側面を暗くして立体感を出している（ライティングに頼らない Unlit 表示）。
- カメラは傾き 0 なら真上からの平行投影、それ以外は斜めからの透視投影（`MinesweeperGame.FitCamera`）。
- ゲーム設定は `GameSettings` にまとめ、Config メニューで切り替えて PlayerPrefs に保存する。ルール（形・隣接・大きさ・地雷数）が変わると新しいゲーム、見た目（厚み・傾き・隣接マスの強調）だけなら続けたまま反映する。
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
