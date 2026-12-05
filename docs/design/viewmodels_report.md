# ViewModels の状態と処理

`ViewModels` はキー操作やコマンドを解釈し、文書、カーソル、選択範囲、ヘルプの状態を更新します。`Editor` は公開プロパティから現在の状態を取得して描画します。本文の保持や永続化は `Document` が担当します。 [Models のデータ構造と更新処理](models_report.md)

## 型と役割

| 型 | 役割 |
| --- | --- |
| [EditorInput](../../src/ZoppaPromptEditor/ViewModels/EditorInput.vb) | 入力を解釈し、編集、移動、選択、クリップボード、コマンド結果を反映する。 |
| [EditorCommands と Result](../../src/ZoppaPromptEditor/ViewModels/EditorCommands.vb) | コマンドと引数を解釈し、ファイル操作の結果や入力側で適用する指示を返す。 |
| [EditorHelp](../../src/ZoppaPromptEditor/ViewModels/EditorHelp.vb) | 操作説明を表示幅で折り返し、スクロール位置に応じた1ページを返す。 |

## EditorInput

### 保持する状態

| フィールド | 意味 |
| --- | --- |
| `document`、`row`、`byteOffset` | 現在の文書、ゼロ始まりの行番号、行内の UTF-8 バイト位置。 |
| `preferredCell` | 縦移動で維持する表示列。短い行を挟んでも、十分な幅のある行に進めば元の列に戻れる。 |
| `selectionAnchor` | Shift 移動やマウス選択を始めた位置。`SelectedRange` はアンカーとカーソルを文書順に並べ、同じ位置なら `Nothing` を返す。 |
| `command`、`message`、`running` | コマンド入力文字列、最下行に出すメッセージ、編集ループの継続状態。`command=Nothing` は通常編集、空文字列はコマンド入力開始直後を表す。 |
| `highSurrogate` | 次のキーイベントで下位サロゲートを受け取るまで保持する上位サロゲート。 |
| `help`、`highlights`、`showLineNumbers` | 表示中のヘルプ、有効な検索、行番号を表示するかどうか。 |

### 入力の振り分けとカーソル

`Handle` は、ヘルプ表示中は Esc と上下キーを処理して戻ります。通常は補助平面の文字をサロゲート対から組み立て、Ctrl+V を本文とコマンド入力の両方で受け付けます。コマンド入力中に Enter を押すと入力を確定し、空欄の場合は入力欄を閉じます。Backspace は末尾の文字要素を削除し、入力が空の状態で押すと本文の編集に戻ります。本文では検索移動、クリップボード操作、Undo・Redo、カーソル移動、編集へ振り分けます。

左右移動は `Utf8Text` の文字境界を使い、行端では隣の行に移ります。上下やページ移動の `MoveToRow` は表示列を保持し、対象行の UTF-8 位置に換算します。Shift 移動は開始位置をアンカーとして保持します。選択中に Shift を押さず左右へ移動すると、選択の対応する端に移動します。マウスの `SelectTo` には、ビューが画面座標から換算した文書位置が渡されます。

### 編集とクリップボード

- `ApplyEdit` は `Document.BeginEdit` と `EndEdit` の間で処理します。編集で隣接する文字が一つの文字要素になった場合に備え、確定前にカーソルを文字境界へ補正します。非空白文字の入力は履歴の結合候補になり、矢印・Home・End・ページ移動は入力グループを区切ります。
- 挿入や削除は選択範囲を優先します。選択がなければ、Backspace と Delete は文字要素単位で削除し、行端では隣の行と結合します。Enter は行を分割します。
- コピーでは選択中の元の改行を含めて取得し、NUL が含まれる場合はメッセージを返します。切り取りで本文を削除するのは、コピーに成功した後です。クリップボードは既定で Windows Forms を使い、テストでは読み書きのデリゲートを差し替えられます。
- 貼り付けでは CRLF・LF・CR で分割します。本文への貼り付けはすべての部分を厳格な UTF-8 に変換してから1件の編集として適用します。コマンド欄では改行を空白に置き換えて追記します。

### コマンド結果の反映

`Execute` は対話入力と起動時マクロで共用し、メッセージと終了状態を更新してコマンドの成否を返します。文書を開いた場合は先頭に移動し、以前の検索を解除します。検索語が空ならコマンド欄を再び開き、検索語があれば新しい `EditorSearch` で件数と移動先を求めます。一括置換とコマンドによる文字列挿入は `ApplyEdit` で実行します。一括置換で変更があれば最初の変更位置へ移動します。 [EditorInput.vb](../../src/ZoppaPromptEditor/ViewModels/EditorInput.vb)

## EditorCommands

### 実行結果

`Execute` はコマンド名と引数を分け、コマンド結果を `Result` として返します。ファイルの読み込みと保存は `EditorCommands` が実行し、カーソル移動、検索、一括置換、ヘルプ表示などは `EditorInput` が結果を適用します。

| 結果フィールド | 用途 |
| --- | --- |
| `Message`、`ShouldExit` | 最下行に出す結果やエラーと、編集を終了するかどうか。 |
| `Failed` | マクロの実行を中断するコマンドエラー。 |
| `OpenedDocument`、`CursorTarget` | 読み込み済みの文書、または移動先の行番号と UTF-8 バイト位置。 |
| `LineNumbersVisible`、`ShowHelp` | 行番号設定の変更とヘルプ表示の要求。 |
| `SearchQuery`、`Replacement` | 検索語、または一括置換する検索語と置換後の文字列。 |
| `TextToInsert` | `:i` または `:now` がカーソル位置に挿入するテキスト。 |

### 引数とファイル操作

- `:search` はコマンド名直後の区切り1文字より後を検索語として残します。`:replace` は引数を2つ読み取り、空白を含む値を二重引用符で囲めます。引用内で連続した2個の引用符は1文字として扱えます。検索語は空にできず、空の置換文字列は削除を意味します。
- `:go` は1始まりの行番号を内部の行番号に変換します。`0` は文書先頭、`$` は最終行末です。範囲外の行番号には結果メッセージを返します。
- `:i` は最初の区切り空白より後ろを挿入します。引数が二重引用符で始まる場合は囲みを外し、内側の `""` を `"` に変換します。マクロは閉じ引用符までの改行を保持し、挿入時に文書の改行コードを使います。引用符で囲まない場合は1行の空白と引用符をそのまま保持します。コマンドによる挿入は、複数行でも1件の編集履歴になります。
- `:now` は `DateTime.Now` を `InvariantCulture` で整形します。`appSettings` の `NowFormat` には .NET の日時書式を指定し、同梱の設定は `yyyy-MM-dd HH:mm:ss` です。設定が空欄、未指定、無効、または整形結果に改行を含む場合は `yyyyMMddHHmmss` を使います。
- `:open` は現在の文書に未保存の編集があれば切り替えを止めます。文字コードの省略や `auto` は `Nothing` として `Document.Open` に渡し、既存ファイルだけを対象にします。
- `:save` と `:sq` は、保存先が省略されれば現在の文書パスを使います。単独の引数が文字コード名として解決できれば文字コード指定とし、引用符で始まる引数はファイル名として扱います。`:sq` が終了を指示するのは保存成功時です。`:q` は未保存の変更があると止まり、`:q!` は終了を指示します。 [EditorCommands.vb](../../src/ZoppaPromptEditor/ViewModels/EditorCommands.vb)

## EditorHelp

`sourceLines` はローカライズ済みの操作説明を CRLF・LF・CR で分割して保持します。`GetPage(width, height)` のたびに `Display.Wrap` で現在の幅に折り返し、折り返し後の行数から `maxTopLine` を再計算します。ウィンドウサイズが変わって表示可能な範囲が変わったら `topLine` を収め、そこから最大 `height` 行を返します。`Scroll` は現在の上限内で表示位置を進めます。 [EditorHelp.vb](../../src/ZoppaPromptEditor/ViewModels/EditorHelp.vb)

## 入力から状態更新までの流れ

```mermaid
flowchart LR
    A["Editor が受け取った入力"] --> B["EditorInput"]
    M["Program が読み込んだマクロ"] --> B
    B --> C["Document の編集"]
    B --> D["EditorCommands でコマンド実行"]
    D --> E["Result を EditorInput に適用"]
    E --> C
    E --> F["検索・ヘルプ・表示設定を更新"]
    C --> G["Editor が状態を取得して描画"]
    F --> G
```
