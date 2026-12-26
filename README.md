# FolDir

Windows のエクスプローラーをイメージした、軽快さと見た目を重視したファイルエクスプローラーです。

このページは Windows 版の説明です。Mac 版は [docs/mac.md](docs/mac.md) にあります。

## 動かし方

Visual Studio で `FolDir.slnx` を開いて F5、またはコマンドで:

```powershell
dotnet run --project src/FolDir.Win -p:Platform=x64
```

速度を確かめるときは、ネイティブコードになる Release 版を発行してください。「C++ によるデスクトップ開発」ワークロードが必要です。
`vswhere.exe` が見つからないと表示されたら、Developer PowerShell から実行します。

```powershell
dotnet publish src/FolDir.Win -c Release -p:Platform=x64 -p:WindowsPackageType=None -o publish
```

テスト:

```powershell
dotnet test tests/FolDir.Core.Tests
```

## できること

- タブ、アドレスバー、サイドバー、詳細ウィンドウ、ホーム画面。ライトとダークは「表示」→「テーマ」で選べ、Windows の設定に合わせることもできる
- 詳細表示とアイコン表示。アイコンの大きさは右下のスライダーで変えられる
- コピー、移動、名前の変更、削除と、それらを元に戻す操作（Ctrl+Z）。完全に削除したものと、上書きや統合をしたものは戻せない
- フォルダー内の検索。大文字と小文字、全角と半角、ひらがなとカタカナを区別しない
- Git のブランチ名を、アドレスバー、一覧、詳細ウィンドウに表示
- 右クリックから、ZIP の圧縮と展開、複製、VS Code・ターミナル・エクスプローラーで開く

### 主なキー操作

| キー | 動作 |
| --- | --- |
| Space | プレビュー。開いたまま矢印キーで次の項目へ移れる |
| Ctrl+Z | 元に戻す |
| F2 / Delete / Shift+Delete | 名前の変更 / ごみ箱へ / 完全に削除 |
| Ctrl+Shift+N / Ctrl+Shift+C | 新しいフォルダー / パスのコピー |
| Ctrl+T / Ctrl+W / Ctrl+Tab / Ctrl+N | タブを開く / 閉じる / 切り替え / 新しいウィンドウ |
| Alt+← / Alt+→ / Alt+↑ | 戻る / 進む / 上へ（マウスの戻る・進むボタンも使える） |
| Ctrl+L / Ctrl+F | アドレスを入力 / 検索 |
| Ctrl+Shift+6 / 3 / 2 | 詳細 / 中アイコン / 大アイコン |
| Alt+Shift+P / Ctrl+H / F11 | 詳細ウィンドウ / 隠しファイル / 全画面 |

## 構成

| 場所 | 役割 |
| --- | --- |
| `src/FolDir.Core` | 列挙・並べ替え・検索・差分更新・ZIP・Git のブランチなど。Windows に依存しないので、他の OS 版でも再利用できる |
| `src/FolDir.Win` | WinUI 3 の画面と、Windows シェルとの連携（アイコン、コピー、右クリックメニュー） |
| `tests/FolDir.Core.Tests` | Core のテスト |
| `src/FolDir.Mac`、`FolDir.Mac.Core`、`FolDir.Mac.Platform` | Mac 版（C# + Avalonia）。`FolDir.Mac.slnx` で開き、Windows 版とは独立してビルドする |

## 速さのための方針

- 一覧は OS の列挙結果だけで作り、項目ごとの追加の読み込みをしない
- 並べ替えは比較キーを並列に作ってから行う
- 画面に見えている行だけを作り、行の中身はバインディングを使わず直接設定する
- アイコンは別スレッドで、いま見えているものから読み込む
- 外部での変更は差分だけを反映し、選択とスクロール位置を保つ
