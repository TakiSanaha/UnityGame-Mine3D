# UnityGame-Mine3D

3D 空間で地雷の位置を推定する「3D マインスイーパ」を目指す Unity プロジェクト。
現在は、2D マインスイーパ（正方形・正三角形・正六角形のマス）と、それを 3 層に積み重ねた 3D モード（立方体・六角柱）が遊べる状態。

## 開発環境

| 項目 | 内容 |
|---|---|
| エンジン | Unity 6000.7.1f1（Unity Hub 経由） |
| テンプレート | Universal 3D（URP） |
| 入力 | Input System |
| エディタ | Visual Studio 2022 または VS Code（C# Dev Kit + Unity 拡張） |
| AI 開発支援 | Claude Code（ルールは `CLAUDE.md`） |
| バージョン管理 | Git + Git LFS（画像・モデル・音声などのバイナリ） |

## 遊び方

1. Unity でプロジェクトを開く。
2. メニュー **Mine3D > Create Minesweeper 2D Scene** を実行（`Assets/_Project/Scenes/Minesweeper2D.unity` が作られて開く）。作成済みなら **Open Minesweeper 2D Scene** で開く。
3. Play ボタンで開始。

| 操作 | 内容 |
|---|---|
| 左クリック | セルを開く（開封済みの数字セルなら周囲をまとめて開く） |
| 右クリック | 旗の付け外し |
| 中クリック | 周囲をまとめて開く |
| R キー | やり直し |
| Esc キー / Config ボタン | Config メニューの開閉 |
| 矢印キー | カメラの回転（左右）・傾き（上下）。Home キーで Config の値に戻す |
| Tab ／ 1〜9 ／ 0 | （3D のみ）フォーカスする層の切り替え ／ 層を選択（1 が最も手前） ／ すべての層 |

カーソルを合わせたマスの隣接マス（数字が数える範囲）は色が変わる。

### Config メニュー

| 項目 | 選択肢 |
|---|---|
| Mode | 2D (plane)（一平面）／ 3D (layers)（3 層） |
| Cell shape | 2D: Square（正方形）／ Triangle（正三角形）／ Hexagon（正六角形）<br>3D: Cube（立方体）／ Hex prism（六角柱） |
| Neighbors | 2D: Edge only（辺を共有）／ Edge + Vertex（頂点の共有も含む）<br>3D: Face（面を共有）／ + Edge（辺の共有も含む）／ + Vertex（頂点の共有も含む） |
| Difficulty | Beginner ／ Intermediate ／ Expert ／ Custom（列数・行数・地雷数を指定） |
| Thickness | （2D）マス（角柱）の厚み。0.05〜2.0（セルの大きさに対する比率）。開けたマスは薄くなる |
| Layer gap | （3D）層と層のすき間。0〜2.0（マスの高さに対する比率） |
| View tilt | カメラの傾き。0° で真上から（平行投影）、それ以外は斜めから見る |
| Highlight neighbors | カーソルを合わせたマスの隣接マスを強調するか |

数字が数えるマスの数は、形と Neighbors の組み合わせで決まる。

| 形 | Edge only | Edge + Vertex |
|---|---|---|
| 正方形 | 4 | 8（通常のマインスイーパ） |
| 正三角形 | 3 | 12 |
| 正六角形 | 6 | 6（頂点だけで接するマスがないため同じ） |

3D（中間の層のマス）では次のとおり。

| 形 | Face | + Edge | + Vertex |
|---|---|---|---|
| 立方体 | 6 | 18 | 26 |
| 六角柱 | 8（横 6 + 上下 2） | 20 | 20（頂点だけで接するマスがないため同じ） |

### 3D モード

- 2D の盤面 1 枚を 1 層として、3 層に積み重ねる。マスの高さは、立方体は辺の長さと同じ、六角柱は辺の長さの 2 倍。
- 開けたマスは薄い板になる。層の間のすき間（Layer gap）を広げて斜めから見ると、奥の層が見えやすい。
- Tab や数字キーで層にフォーカスすると、ほかの層のマスは小さく表示され（クリック不可）、奥の層まで見通せる。カーソルを合わせたマスの隣接マスは、ほかの層でも大きめに強調される。
- 3D の難易度プリセットは 1 層あたり 6×6／8×8／11×10。近傍が多く数字が大きくなりやすいので、地雷の密度は 2D より低め（7%／10%／13%）。

難易度のプリセットは、形ごとにセル数と地雷の密度が正方形版（9×9/10、16×16/40、30×16/99）とほぼ同じになるようにしている。
形・隣接・難易度を変えると新しいゲームになる。見た目（Thickness・View tilt・Highlight neighbors）だけの変更は、ゲームを続けたまま反映される（Config を開いている間はスライダーの値がすぐ盤面に反映される）。
選んだ設定は保存され、次回の起動時にも使われる。乱数シードは、シーン内の `MinesweeperGame` の Inspector で指定できる。

## フォルダ構成

```
Assets/_Project/
  Scripts/Core/     … ゲームロジック（Unity 非依存。盤面の形・隣接関係・ルール）
  Scripts/Game/     … 表示・入力・HUD
  Scripts/Editor/   … シーン生成メニュー
  Tests/EditMode/   … Core のテスト
DotnetTests/        … Unity なしで Core のテストを回す .NET プロジェクト
```

## テスト

- Unity 上: Window > General > Test Runner > EditMode > Run All
- Unity なし: `dotnet test DotnetTests`（.NET 8 SDK が必要）

## 初回セットアップ（別 PC でクローンする場合）

```powershell
git lfs install
git clone https://github.com/TakiSanaha/UnityGame-Mine3D.git
```

Unity Hub →「Add」→「Add project from disk」でクローンしたフォルダを開く。

## ロードマップ

1. 2D マインスイーパ（正方形・正三角形・正六角形）
2. 3D 化の第一歩: 層を積み重ねた 3D モード（立方体・六角柱。現在）
3. 3D ならではの遊び（断面表示、形状バリエーションなど）
