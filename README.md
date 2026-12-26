# FolDir

Windows のエクスプローラーをイメージした、軽快さと見た目を重視したファイルエクスプローラーです。

Windows 版（C# + WinUI 3）と Mac 版（C# + Avalonia）があります。完成したアプリは[リリース](https://github.com/Sone-Tak/FolDir/releases)からダウンロードできます。

## 動かし方

どちらの版も `FolDir.slnx` に入っています。ソリューションの中は `Windows` と `Mac` のフォルダーに分かれています。Mac で全体をビルドすると、Windows 版の画面（`FolDir.Win`）は自動で飛ばします。

### Windows 版

Visual Studio で `FolDir.slnx` を開き、上のツールバーでプラットフォームを `x64`、スタートアップ プロジェクトを `FolDir.Win` にして F5、またはコマンドで:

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

### Mac 版

Command Line Tools が必要です。.NET SDK は、無ければ最初の実行時に `.dotnet/` へ入ります。

```sh
scripts/mac/run.sh         # 開発用に起動する
scripts/mac/build-app.sh   # dist/FolDir.app を作る
scripts/mac/test.sh        # Mac 版のすべてのテストを実行する
```

権限や制限などの詳しい説明は [docs/mac.md](docs/mac.md)、設計は [docs/mac-design.md](docs/mac-design.md) にあります。

## できること

- タブ、アドレスバー、サイドバー、詳細ウィンドウ、ホーム画面。ライトとダークは「表示」→「テーマ」で選べ、OS の設定に合わせることもできる
- 詳細表示とアイコン表示。アイコンの大きさは右下のスライダーで変えられる
- コピー、移動、名前の変更、削除と、それらを元に戻す操作。完全に削除したものは戻せない。Windows 版では、上書きや統合をしたものも戻せない
- フォルダー内の検索。大文字と小文字、全角と半角、ひらがなとカタカナを区別しない
- Git のブランチ名を、アドレスバー、一覧、詳細ウィンドウに表示
- 右クリックから、ZIP の圧縮と展開、複製、VS Code・ターミナル・エクスプローラー（Mac では Finder）で開く

### 主なキー操作

| 動作 | Windows | Mac |
| --- | --- | --- |
| プレビュー | Space | Space |
| 元に戻す | Ctrl+Z | ⌘Z |
| 名前の変更 | F2 | F2 |
| ごみ箱へ / 完全に削除 | Delete / Shift+Delete | ⌘Backspace / ⌥⌘Backspace |
| 新しいフォルダー / パスのコピー | Ctrl+Shift+N / Ctrl+Shift+C | ⇧⌘N / ⇧⌘C |
| タブを開く / 閉じる / 切り替え | Ctrl+T / Ctrl+W / Ctrl+Tab | ⌘T / ⌘W / ⌃Tab |
| 新しいウィンドウ | Ctrl+N | ⌘N |
| 戻る / 進む / 上へ | Alt+← / Alt+→ / Alt+↑ | ⌘[ / ⌘] / ⌘↑ |
| アドレスを入力 / 検索 | Ctrl+L / Ctrl+F | ⌘L / ⌘F |
| 詳細表示 | Ctrl+Shift+6 | ⌘1 |
| アイコン表示 | Ctrl+Shift+3（中）/ Ctrl+Shift+2（大） | ⌘2 |
| 詳細ウィンドウ / 隠しファイル | Alt+Shift+P / Ctrl+H | ⌥⌘P / ⇧⌘. |
| 全画面 | F11 | ⌃⌘F |

マウスの側面にある戻る・進むボタンも、どちらの版でも使えます。

## 構成

| 場所 | 役割 |
| --- | --- |
| `src/FolDir.Win` | Windows 版の画面と、Windows シェルとの連携（アイコン、コピー、右クリックメニュー） |
| `src/FolDir.Core` | Windows 版の列挙・並べ替え・検索・差分更新・ZIP・Git のブランチなど。Windows には依存しない |
| `src/FolDir.Mac` | Mac 版の画面 |
| `src/FolDir.Mac.Core` | Mac 版の一覧の読み込み・並べ替え・検索・ファイル操作 |
| `src/FolDir.Mac.Platform` | macOS の機能の呼び出し（アイコン、ゴミ箱、クイックルックなど） |
| `tests/` | それぞれのテスト |

## 速さのための方針

Windows 版の方針です。Mac 版は [docs/mac-design.md](docs/mac-design.md) にあります。

- 一覧は OS の列挙結果だけで作り、項目ごとの追加の読み込みをしない
- 並べ替えは比較キーを並列に作ってから行う
- 画面に見えている行だけを作り、行の中身はバインディングを使わず直接設定する
- アイコンは別スレッドで、いま見えているものから読み込む
- 外部での変更は差分だけを反映し、選択とスクロール位置を保つ
