# zpe 設計書

## 概要

zpe は、Windows の対話型コンソールで動作する VB.NET のテキストエディタです。対象ランタイムは .NET Framework 4.8 です。1つの文書を開き、起動直後から入力できます。画面の最下行はステータス表示とコマンド入力に使います。起動方法とコマンド一覧は [README.md](README.md) を参照してください。

## 構成

| 実装 | 責務 |
| --- | --- |
| [Program](ZoppaPromptEditor/Program.vb) | 起動引数と `--help` の処理、初期文書の読み込み、コンソール設定の復元 |
| [Editor](ZoppaPromptEditor/Views/Editor.vb) | キー入力のイベントループ、表示範囲、本文・最下行・ヘルプの描画 |
| [EditorInput](ZoppaPromptEditor/ViewModels/EditorInput.vb) | キーの解釈、カーソルと選択範囲、編集操作、クリップボード、コマンドの結果の適用 |
| [EditorCommands](ZoppaPromptEditor/ViewModels/EditorCommands.vb) | コマンド引数の検証、ファイルの読み込みと保存、終了判断、移動先や表示設定の返却 |
| [Document](ZoppaPromptEditor/Models/Document.vb) | 文書バッファ、編集と履歴、ファイル入出力 |
| [EditorSearch](ZoppaPromptEditor/Models/EditorSearch.vb)、[Utf8Pattern](ZoppaPromptEditor/Models/Utf8Pattern.vb) | 本文中の一致範囲と移動先の計算、検索と一括置換で共有する UTF-8 の照合 |
| [Utf8Text](ZoppaPromptEditor/Models/Utf8Text.vb)、[Display](ZoppaPromptEditor/Views/Display.vb) | UTF-8 上の文字境界、表示セルとの座標変換、描画用の切り出しと折り返し |
| [ConsoleRenderer](ZoppaPromptEditor/Views/ConsoleRenderer.vb)、[WindowsConsoleMode](ZoppaPromptEditor/Views/WindowsConsoleMode.vb) | 変更行の描画、カーソル配置、Windows コンソールの入出力モード |
| [ConsoleInputReader](ZoppaPromptEditor/Views/ConsoleInputReader.vb) | コンソールの入力バッファを直接読み、キー押下、マウスホイール、左ボタンの押下とドラッグを取り出す |
| [EditorColors](ZoppaPromptEditor/Views/EditorColors.vb) | `zpe.exe.config` から行番号・`~`・強調表示・コマンド入力行の背景色を読み込む |
| [EditorHelp](ZoppaPromptEditor/ViewModels/EditorHelp.vb)、[EditorResources](ZoppaPromptEditor/Resources/EditorResources.vb) | ヘルプの表示範囲とスクロール、表示言語に応じたリソースの取得 |

`Program.Main` が文書を開いて `Editor.Run` を開始します。入力ループは `ConsoleInputReader` でコンソールの入力バッファを直接読み、キー押下を `EditorInput.Handle` に渡します。マウスホイールは表示位置を動かし、カーソルが画面外に出た場合のみ画面内の行へ寄せます。左ボタンの押下とドラッグは画面座標を文書の行と桁に変換し、`EditorInput.SelectTo` で範囲選択に使います。ヘルプ表示中はヘルプのページを動かします。`Editor` は確定した状態を参照して次の画面を描画します。ウィンドウの寸法が変わったときも描画を更新します。

## 文書と編集履歴

- `Document` は各行を `(Content As Byte(), Ending As Byte())` で保持します。本文と行末は内部で厳格な UTF-8 として扱い、既存の CRLF・LF・CR を行単位で保持します。文書末尾に改行があれば、その後ろに空行を持ちます。空文書にも空行が1つあります。
- 内部位置はゼロ始まりの `(行インデックス, UTF-8 バイトオフセット)` です。画面の行番号とカーソル位置は1始まりです。カーソル移動では文字の境界を、画面上の列の計算では表示セル幅を使います。縦移動では元の表示列を覚え、短い行を挟んでも移動先に十分な幅があればその列へ戻ります。
- 選択範囲は Shift 移動の開始位置とカーソル位置から作ります。範囲は開始位置を含み、終了位置の手前までです。行をまたいだ範囲には改行も含みます。切り取りはクリップボードへの書き込みに成功してから削除します。挿入する改行には、読み込み時に最初に現れた改行形式を使います。改行のない文書では Windows の既定の改行を使います。
- `ApplyEdit` は `BeginEdit` と `EndEdit` の間に変更行と編集前後のカーソル位置を記録します。貼り付け、切り取り、一括置換はそれぞれ1件の履歴です。取り消し後に新しい編集をすると、やり直し履歴を破棄します。`Dirty` は現在と直近の保存時のリビジョンを比較して求めます。

## コマンド、検索、表示

- Esc で最下行のコマンド入力を開始します。Ctrl+O／S／F／G／H はそれぞれ `:open`、`:save`、`:search`、`:go`、`:replace` を入力欄に入れます。Enter で `EditorCommands.Execute` を呼び、結果に応じて文書、カーソル、行番号表示などを更新します。`:help` は上下でスクロールし、Esc で編集に戻ります。
- `:search` は各行の生の UTF-8 バイト列を大文字・小文字を区別して照合し、一致箇所を本文中で強調表示します。検索結果は行のバイト配列をキーにキャッシュします。編集で行の配列が置き換わると、その行の一致範囲を計算し直します。F3／Shift+F3 は一致箇所を前後にたどり、文書の端で折り返します。F3 が届かない端末のために、Ctrl+N／Ctrl+P も同じ動作にしています。
- `:replace` は重複しない一致を文書全体で置換します。変更する行を先に組み立ててから、1件の編集として適用します。二重引用符で空白を含む引数を指定でき、置換後に `""` を渡すと一致した文字列を削除します。
- `Editor` は表示対象の行を描画時に文字列へ変換します。行番号の欄と本文の表示セルは別に計算し、横スクロール、タブ、選択範囲、検索の強調表示を本文の座標で処理します。`ConsoleRenderer` は前回と比較して変化した行だけを書き込みます。仮想端末出力を利用できる場合は、行の更新とカーソルの移動をまとめて送ります。

## ファイル入出力と表示言語

- `--encode`、`:open`、`:save` の文字コード名やコードページ番号は [FileEncodings](ZoppaPromptEditor/Models/FileEncodings.vb) で解決します。読み込み時に指定が省略された場合や `auto` の場合は BOM を判定し、BOM がなければ UTF-8 を使います。明示した文字コードと既存の BOM が食い違う場合は、読み込みエラーとして扱います。`:open` は未保存の文書があると切り替えを止めます。
- 保存時は元の文字コードと BOM、または `:save` で指定された設定を使用します。保存先と同じディレクトリに一時ファイルを書き出し、書き込み完了後に保存先へ移動または置換します。成功後に文書のパス、文字コード、保存済みリビジョンを更新します。
- 日本語と英語の表示文言は [Resources](ZoppaPromptEditor/Resources/) にあります。現在の UI カルチャで日本語のリソースを取得できない場合は英語へフォールバックします。`--help` と `:help` は操作説明の本文を共有します。

## 検証

[テストプロジェクト](ZoppaPromptEditor.Tests/ZoppaPromptEditor.Tests.vbproj)は xUnit を使います。UTF-8 の編集境界、改行と BOM、保存失敗時の状態、入力と選択、取り消しとやり直し、検索と置換、起動引数、ローカライズを検証します。クリップボードを使うキー操作は読み書き用のデリゲートを差し替えて検証できます。

```bat
dotnet test ZoppaPromptEditor.Tests\ZoppaPromptEditor.Tests.vbproj -c Release
```
