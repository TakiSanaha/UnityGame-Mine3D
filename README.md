# UnityGame-Mine3D

3D 空間で地雷の位置を推定する「3D マインスイーパ」を目指す Unity プロジェクト。
現在は第 1 段階として、通常の 2D マインスイーパが遊べる状態。

## 開発環境

| 項目 | 内容 |
|---|---|
| エンジン | Unity 6000.7.1f1（Unity Hub 経由） |
| テンプレート | Universal 3D（URP） |
| 入力 | Input System |
| エディタ | Visual Studio 2022 または VS Code（C# Dev Kit + Unity 拡張） |
| AI 開発支援 | Claude Code（ルールは `CLAUDE.md`） |
| バージョン管理 | Git + Git LFS（画像・モデル・音声などのバイナリ） |

## 遊び方（2D 版）

1. Unity でプロジェクトを開く。
2. メニュー **Mine3D > Create Minesweeper 2D Scene** を実行（`Assets/_Project/Scenes/Minesweeper2D.unity` が作られて開く）。
3. Play ボタンで開始。

| 操作 | 内容 |
|---|---|
| 左クリック | セルを開く（開封済みの数字セルなら周囲をまとめて開く） |
| 右クリック | 旗の付け外し |
| 中クリック | 周囲をまとめて開く |
| R キー | やり直し |
| 画面上部のボタン | 難易度（Beginner 9×9/10、Intermediate 16×16/40、Expert 30×16/99） |

盤面サイズ・地雷数・乱数シードは、シーン内の `MinesweeperGame` オブジェクトの Inspector でも変更できる。

## フォルダ構成

```
Assets/_Project/
  Scripts/Core/     … ゲームロジック（Unity 非依存。2D/3D 共通）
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

1. 2D マインスイーパ（現在）
2. 3D 化（立方格子・26 近傍、カメラ操作、内部セルの見せ方）
3. 3D ならではの遊び（断面表示、形状バリエーションなど）
