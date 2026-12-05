# zpe 設計書

zpe は、Windows の対話型コンソールで動作する VB.NET のテキストエディタです。対象は .NET Framework 4.8 です。1つの文書を開いてすぐに編集でき、画面の最下行をステータス表示とコマンド入力に使います。起動方法と操作一覧は [日本語版 README](../README.ja.md) を参照してください。

## 構成

| 実装 | 責務 |
| --- | --- |
| [Program](../src/ZoppaPromptEditor/Program.vb) | 起動引数とヘルプの処理、初期文書の読み込み、起動時マクロ、コンソールの設定 |
| [Editor](../src/ZoppaPromptEditor/Views/Editor.vb) と [ConsoleInputReader](../src/ZoppaPromptEditor/Views/ConsoleInputReader.vb) | キーとマウスの入力、イベントループ、表示範囲の管理 |
| [EditorInput](../src/ZoppaPromptEditor/ViewModels/EditorInput.vb) と [EditorCommands](../src/ZoppaPromptEditor/ViewModels/EditorCommands.vb) | カーソルと選択範囲、編集とクリップボード、コマンドの検証と実行 |
| [Models](design/models_report.md) | 文書の保持、編集履歴、ファイル入出力、文字境界と検索 |
| [Display](../src/ZoppaPromptEditor/Views/Display.vb)、[ConsoleRenderer](../src/ZoppaPromptEditor/Views/ConsoleRenderer.vb)、[WindowsConsoleMode](../src/ZoppaPromptEditor/Views/WindowsConsoleMode.vb) | 表示セルの計算、変更行の描画、コンソール入出力モードの設定と復元 |
| [EditorColors](../src/ZoppaPromptEditor/Views/EditorColors.vb)、[EditorHelp](../src/ZoppaPromptEditor/ViewModels/EditorHelp.vb)、[Resources](../src/ZoppaPromptEditor/Resources/) | 配色設定、ヘルプ表示、日英の表示文言 |

## 入力から描画まで

`Program.Main` は起動引数を解釈して文書と `EditorInput` を作成します。`--macro` が指定されていれば、同じ `EditorInput` にコマンドを順に渡したあと、対話型コンソールで `Editor.Run` を開始します。対話中はキー入力を `EditorInput` に渡し、マウス操作は表示範囲や選択に反映します。`EditorCommands.Execute` がコマンドを処理し、`EditorInput` がその結果に応じて編集状態を更新します。

文書内の位置はゼロ始まりの行インデックスと UTF-8 バイトオフセットで表します。描画には表示セル幅を使い、行番号欄と本文を分けて整形します。最右列は本文の縦スクロールバー、最下行はコマンド入力とステータス表示に使います。前回から変化した行を書き込みます。`--help` と `:help` は同じ操作説明を使います。

## 起動時マクロ

`Program.RunMacro` はファイル全体を読み込んでからコマンドを実行します。BOM がない場合は厳格な UTF-8 で読み込みます。コマンド開始行の先頭の空白と任意のコロンを取り除き、コマンド間の空行を読み飛ばします。引用形式の `:i` は、閉じ引用符まで空行を含めて読み取り、改行でつないで `EditorInput.Execute` に渡します。コマンドが失敗するとファイル名と1始まりの開始行番号を標準エラーに出力し、終了コード1で終了します。それまでに保存されたファイルへの変更は残ります。

`:q`、`:q!`、`:sq` が終了を指示した場合は後続行を実行しません。対話型コンソールがない場合は描画ループを開始せず、終了指示がなく文書に未保存の変更が残っていれば終了コード1を返します。

## 実装の詳細

文書バッファの構造、Undo・Redo、検索キャッシュ、文字コードと改行の扱いは [Models のデータ構造と更新処理](design/models_report.md) を参照してください。

入力、編集状態、コマンドとヘルプの処理は [ViewModels の状態と処理](design/viewmodels_report.md) を参照してください。

コンソール入力、描画、配色とモード管理は [Views の入力処理と描画](design/views_report.md) を参照してください。

## 検証

[テストプロジェクト](../tests/ZoppaPromptEditor.Tests/ZoppaPromptEditor.Tests.vbproj)は xUnit を使用し、編集と履歴、検索、ファイル入出力、起動時マクロ、配色、スクロールバーの位置計算などを検証します。リポジトリのルートから実行します。

```bat
dotnet test tests\ZoppaPromptEditor.Tests\ZoppaPromptEditor.Tests.vbproj -c Release
```
