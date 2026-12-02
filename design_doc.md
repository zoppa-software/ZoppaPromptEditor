# zpe 設計書

zpe は、Windows の対話型コンソールで動作する VB.NET のテキストエディタです。対象は .NET Framework 4.8 です。1つの文書を開いてすぐに編集でき、画面の最下行をステータス表示とコマンド入力に使います。起動方法と操作一覧は [日本語版 README](README.ja.md) を参照してください。

## 構成

| 実装 | 責務 |
| --- | --- |
| [Program](ZoppaPromptEditor/Program.vb) | 起動引数とヘルプの処理、初期文書の読み込み、コンソールの設定 |
| [Editor](ZoppaPromptEditor/Views/Editor.vb) と [ConsoleInputReader](ZoppaPromptEditor/Views/ConsoleInputReader.vb) | キーとマウスの入力、イベントループ、表示範囲の管理 |
| [EditorInput](ZoppaPromptEditor/ViewModels/EditorInput.vb) と [EditorCommands](ZoppaPromptEditor/ViewModels/EditorCommands.vb) | カーソルと選択範囲、編集とクリップボード、コマンドの検証と実行 |
| [Models](design_sub/models_report.md) | 文書の保持、編集履歴、ファイル入出力、文字境界と検索 |
| [Display](ZoppaPromptEditor/Views/Display.vb)、[ConsoleRenderer](ZoppaPromptEditor/Views/ConsoleRenderer.vb)、[WindowsConsoleMode](ZoppaPromptEditor/Views/WindowsConsoleMode.vb) | 表示セルの計算、変更行の描画、コンソール入出力モードの設定と復元 |
| [EditorColors](ZoppaPromptEditor/Views/EditorColors.vb)、[EditorHelp](ZoppaPromptEditor/ViewModels/EditorHelp.vb)、[Resources](ZoppaPromptEditor/Resources/) | 配色設定、ヘルプ表示、日英の表示文言 |

## 入力から描画まで

`Program.Main` が文書を開いて `Editor.Run` を開始します。キー入力は `EditorInput` に渡し、マウス操作はスクロールや範囲選択に反映します。コマンドを確定すると `EditorCommands.Execute` が処理し、結果に応じて文書やカーソル、表示設定を更新します。未保存の編集がある場合、`:open` は文書の切り替えを止めます。

文書内の位置はゼロ始まりの行インデックスと UTF-8 バイトオフセットで表します。画面上の列には表示セル幅を使います。描画時は行番号欄と本文を別に扱い、前回から変化した行を書き込みます。`--help` と `:help` は同じ操作説明を使います。

## 実装の詳細

文書バッファの構造、Undo・Redo、検索キャッシュ、文字コードと改行の扱いは [Models のデータ構造と更新処理](design_sub/models_report.md) を参照してください。

入力、編集状態、コマンドとヘルプの処理は [ViewModels の状態と処理](design_sub/viewmodels_report.md) を参照してください。

コンソール入力、描画、配色とモード管理は [Views の入力処理と描画](design_sub/views_report.md) を参照してください。

## 検証

[テストプロジェクト](ZoppaPromptEditor.Tests/ZoppaPromptEditor.Tests.vbproj)は xUnit を使用し、編集と履歴、検索、ファイル入出力、起動引数などを検証します。

```bat
dotnet test ZoppaPromptEditor.Tests\ZoppaPromptEditor.Tests.vbproj -c Release
```
