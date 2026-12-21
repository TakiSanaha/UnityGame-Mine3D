# UnityGame-Mine3D

Unity で開発する 3D ゲームのリポジトリ。

## 開発環境

| 項目 | 内容 |
|---|---|
| エンジン | Unity 6000.7.1f1（Unity Hub 経由） |
| テンプレート | Universal 3D（URP） |
| エディタ | Visual Studio 2022 または VS Code（C# Dev Kit + Unity 拡張） |
| バージョン管理 | Git + Git LFS（画像・モデル・音声などのバイナリ） |

## フォルダ構成（予定）

```
Assets/
  _Project/        … 自作アセットはここにまとめる
    Scenes/
    Scripts/
    Prefabs/
    Materials/
    Models/
    Audio/
Packages/          … パッケージ定義（manifest.json）
ProjectSettings/   … プロジェクト設定
```

`Library/` `Temp/` `Logs/` `UserSettings/` などは Unity が自動生成するため Git 管理外。

## 初回セットアップ（別PCでクローンする場合）

```powershell
git lfs install
git clone https://github.com/TakiSanaha/UnityGame-Mine3D.git
```

Unity Hub →「Add」→「Add project from disk」でクローンしたフォルダを開く。

## ゲーム概要

（後で記載）
