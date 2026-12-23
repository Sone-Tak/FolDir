# FolDir

Windows のエクスプローラーをイメージした、軽快さと見た目を重視したファイルエクスプローラーです。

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

## 構成

| 場所 | 役割 |
| --- | --- |
| `src/FolDir.Core` | 列挙・並べ替え・検索・差分更新など。Windows に依存しないので、他の OS 版でも再利用できる |
| `src/FolDir.Win` | WinUI 3 の画面と、Windows シェルとの連携（アイコン、コピー、右クリックメニュー） |
| `tests/FolDir.Core.Tests` | Core のテスト |

## 速さのための方針

- 一覧は OS の列挙結果だけで作り、項目ごとの追加の読み込みをしない
- 並べ替えは比較キーを並列に作ってから行う
- 画面に見えている行だけを作り、行の中身はバインディングを使わず直接設定する
- アイコンは別スレッドで、いま見えているものから読み込む
- 外部での変更は差分だけを反映し、選択とスクロール位置を保つ
