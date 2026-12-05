# zpe

日本語 | [English](README.md)

zpe（zoppa prompt editor）は Windows の端末で動作するテキストエディタです。キーボードやマウスで編集し、UTF-8、UTF-16、Shift_JIS などのファイルを読み書きできます。

## ビルドと起動

Windows のコマンドプロンプトで、リポジトリのルートから実行します。VB.NET プロジェクトのビルドには .NET SDK 8.0 以降と .NET Framework 4.8 Developer Pack が必要です。ビルド済みの実行ファイルを起動するには .NET Framework 4.8 ランタイムが必要です。

```bat
dotnet build src\ZoppaPromptEditor\ZoppaPromptEditor.vbproj -c Release
src\ZoppaPromptEditor\bin\Release\net48\zpe.exe "notes.txt"
src\ZoppaPromptEditor\bin\Release\net48\zpe.exe "C:\docs\作業 メモ.txt"
src\ZoppaPromptEditor\bin\Release\net48\zpe.exe --encode shift_jis "C:\docs\古い メモ.txt"
src\ZoppaPromptEditor\bin\Release\net48\zpe.exe --help
```

起動引数にファイルパスを1つ指定すると、そのファイルを開いて編集を始めます。相対パスはコマンドプロンプトの現在のディレクトリを基準に解決します。空白を含むパスは二重引用符で囲みます。

ファイルパスを省略すると無題の文書が開きます。存在しないファイル名を指定すると、初回の保存時に作成します。起動時に文字コードを指定するには `--encode` を使います。省略時や `--encode auto` の場合は BOM を判定し、BOM がなければ UTF-8 で開きます。起動後は `:open` でも文字コードを指定できます。`--help`（または `-h`）で起動オプションとエディタの操作説明を表示します。

文書の本文と改行は内部で UTF-8 のバイト配列として保持し、表示する行を描画時に文字列へ変換します。通常の保存では現在の文字コードと BOM を維持します。文字コードを変更しても、既存の改行コードは保持します。

画面表示やヘルプは Windows の表示言語に従い、日本語環境では日本語、それ以外の環境では英語で表示します。翻訳は [日本語リソース](src/ZoppaPromptEditor/Resources/EditorStrings.ja.resx) と [英語リソース](src/ZoppaPromptEditor/Resources/EditorStrings.resx) にあります。ビルド済みの実行ファイルを配布する際は、`zpe.exe.config` を実行ファイルの隣に置き、`ja\zpe.resources.dll` は `ja` サブフォルダーに配置してください。

## 配色の設定

`zpe.exe` と同じフォルダーにある `zpe.exe.config` の `appSettings` に色を `#RRGGBB` で指定し、zpe を起動し直します。ビルド時の設定元は [App.config](src/ZoppaPromptEditor/App.config) です。

| 設定キー | 対象 | 既定値 |
| --- | --- | --- |
| `LineNumberColor` | `:no on` で表示する行番号 | `#FFF2A8`（淡い黄色） |
| `EmptyLineMarkerColor` | 文書末尾より下の `~` | `#244A99`（濃い青） |
| `HighlightBackgroundColor` | 検索一致箇所の背景 | `#C7EBC5`（淡い緑） |
| `CommandBackgroundColor` | コマンド欄と状態欄の背景 | `#404040`（濃いグレー） |

値が空または無効な場合は既定色を使います。仮想端末出力を使えない場合は、コンソールの16色で表示します。

## 操作

起動直後から文字を入力できます。矢印キーでカーソルを移動し、Home・End で行頭・行末、Page Up・Page Down でページ単位に移動します。Enter、Tab、Backspace、Delete で編集できます。

Ctrl+A で文書全体を選択します。Shift を押しながら移動キーを押すと、複数行にまたがる範囲も選択できます。Ctrl+C でコピー、Ctrl+X で切り取り、Ctrl+V で貼り付けます。選択中に文字入力や貼り付けをすると、選択範囲を置き換えます。Backspace・Delete で削除し、Esc で選択を解除します。

左ボタンでドラッグして範囲を選択できます。本文の上下端より外へドラッグすると、スクロールしながら選択範囲が広がります。

スクロール後も、Ctrl＋クリックでクリックした位置まで本文の選択を広げられます。Shift＋クリックをアプリに渡すコンソールでも同じ操作ができます。Windows Terminal は Shift＋クリックを端末自身の選択に使います。

Ctrl+Z で直前の編集を取り消し、Ctrl+Y でやり直します。切り取りや複数行の貼り付けも一度の操作として扱います。取り消した後に別の編集をすると、その先のやり直し履歴は破棄されます。

最下行にはファイル名、未保存マーク `[+]`、カーソル位置などが表示されます。Esc を押すと最下行に `:` が表示されます。続けて下表のコマンド名を入力し、Enter で実行します。入力を取り消すには、Backspace でコロンの後を空にし、Backspace または Enter を押します。

| 操作 | 動作 |
| --- | --- |
| `:save [文字コード] [ファイル名]` | 保存。文字コードの省略時は現在の設定を使用 |
| `:sq [文字コード] [ファイル名]` | `:save` と同じ引数で保存し、成功したら終了 |
| `:q` | 終了。未保存の変更があれば編集に戻る |
| `:q!` | 未保存の変更を破棄して終了 |
| `:help` | ヘルプを全画面表示。↑・↓またはマウスホイールでスクロールし、Esc で編集に戻る |
| `:search [文字列]` | 文書を検索し、一致箇所を強調表示 |
| `:replace 置換元 置換後` | 文書全体で一致箇所を一括置換 |
| `:go 行番号` | 指定した行の先頭へ移動。最初の行は 1 |
| `:go 0` / `:go $` | 文書の先頭 / 末尾へ移動 |
| `:no on` / `:no off` | 左側の行番号を表示 / 非表示。起動時は表示 |
| `:open [文字コード] ファイル名` | 既存ファイルを開く。文字コードの省略時は BOM を判定 |
| Ctrl+S | 最下行に `:save` を入力。必要な引数を追記し、Enter で保存 |
| Ctrl+O | 最下行に `:open` を入力。ファイル名などを追記し、Enter で開く |
| Ctrl+F | 最下行に `:search` を入力。検索語を追記し、Enter で検索 |
| Ctrl+G | 最下行に `:go` を入力。行番号、`0`、または `$` を追記し、Enter で移動 |
| Ctrl+H | 最下行に `:replace` を入力。置換元と置換後を追記し、Enter で置換 |
| Ctrl+Q | `:q` と同じ |

名前の付いている文書では、`:save` と `:sq` のファイル名を省略できます。無題文書の初回保存は `:save "作業 メモ.txt"` のようにファイル名を指定します。指定した保存先に既存ファイルがあれば上書きします。

`:save shift_jis "古い メモ.txt"` のように保存時の文字コードを指定できます。`utf-8` は BOM なし、`utf-8-bom` は BOM 付きです。保存が成功すると、以降の文字コードを省略した `:save` にも選んだ文字コードが使われます。`:save "新しい メモ.txt"` は現在の文字コードのまま別名で保存し、引数なしの `:save` は現在のファイルに保存します。

たとえば、`:open shift_jis "C:\docs\古い メモ.txt"` で Shift_JIS のファイルを開けます。`utf-8`、`utf-16`、`euc-jp`、`932` などの名前やコードページ番号を指定できます。`:open notes.txt` または `:open auto notes.txt` は BOM を判定し、BOM がなければ UTF-8 で読み込みます。空白を含むパスや文字コード名と同じファイル名は二重引用符で囲みます。ファイルを切り替える前に、未保存の変更は `:save` で保存してください。

`:search 日本語` のように検索語を指定すると、本文中の一致箇所を強調表示します。大文字と小文字を区別し、カーソル位置以降の最初の一致へ移動します。末尾まで見つからなければ文書の先頭から探します。そのまま編集でき、強調表示も更新されます。

F3 または Ctrl+N で次の一致箇所、Shift+F3 または Ctrl+P で前の一致箇所へ移動します。(F3 が届かないターミナルでは Ctrl+N、Ctrl+P を使ってください。)文書の端まで進むと、反対側から検索を続けます。

`:replace "古い メモ" "新しい メモ"` のように、空白を含む文字列は二重引用符で囲みます。大文字と小文字を区別し、置換後に `""` を指定すると一致箇所を削除します。Ctrl+Z で一括置換を取り消せます。

## ソースと動作確認

| フォルダー | 内容 |
| --- | --- |
| [src/](src/) | VB.NET のエディタ本体と翻訳リソース |
| [tests/](tests/) | xUnit のテスト |
| [installer/](installer/) | Visual Studio のセットアッププロジェクトと MSI 用スクリプト |
| [docs/](docs/) | 設計資料 |
| [examples/](examples/) | 動作確認用の[サンプルテキスト](examples/sample.txt) |

インストーラーを作成するには、Microsoft Visual Studio Installer Projects 拡張機能を入れた Visual Studio で `ZoppaPromptEditor.slnx` を開き、`Release` 構成をビルドします。生成される `installer/Release/SetupProject.msi` と `installer/Release/setup.exe` は GitHub Releases の添付ファイルとして配布できます。

実装の構成と詳細レポートは [設計書](docs/design.md) を参照してください。

`EditorSearch.vb` は検索と一致範囲の計算を担当します。

`Program.vb` が起動処理、`Editor.vb` がコンソールでのキー取得と画面描画、`EditorInput.vb` がキーの解釈と編集操作、`EditorCommands.vb` がコマンド実行、`EditorHelp.vb` がヘルプの表示範囲を担当します。`Document.vb` は文書編集とファイル入出力、`Display.vb` は端末上の文字幅を扱います。動作確認では、上記コマンドで起動し、日本語を含む複数行を入力して `:save` で保存し、`:q` で終了します。同じファイルを開き直して内容を確認し、さらに編集した状態で `:q` が終了を止めることを確認してください。

VB.NET と xUnit を使った自動テストは `tests/ZoppaPromptEditor.Tests/` にあります。キー操作、文書編集、ファイル保存、表示幅を確認するには、リポジトリのルートから次を実行します。

```bat
dotnet test tests\ZoppaPromptEditor.Tests\ZoppaPromptEditor.Tests.vbproj -c Release
```

## ライセンス

[LICENSE](LICENSE) を参照してください。
