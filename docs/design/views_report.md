# Views の入力処理と描画

`Views` は Windows コンソールの入力イベントを読み、編集状態を画面に反映します。`Editor` が入力と描画のループを持ち、文書の編集やコマンドの状態管理を `EditorInput` に任せます。 [ViewModels の状態と処理](viewmodels_report.md)

## 型と役割

| 型 | 役割 |
| --- | --- |
| [Editor](../../src/ZoppaPromptEditor/Views/Editor.vb) | イベントループ、表示範囲、マウス選択、スクロールバー、本文と最下行の組み立て。 |
| [ConsoleInputReader と MouseAction](../../src/ZoppaPromptEditor/Views/ConsoleInputReader.vb) | コンソールバッファを読み、キー押下・ホイール・左ボタン操作を通知する。 |
| [ConsoleRenderer](../../src/ZoppaPromptEditor/Views/ConsoleRenderer.vb) | 画面行を整形して前回と比較し、変更行とカーソルの位置を出力する。 |
| [Display](../../src/ZoppaPromptEditor/Views/Display.vb) | 文字列の表示幅、セル座標、切り出し、折り返しを計算する。 |
| [EditorColors](../../src/ZoppaPromptEditor/Views/EditorColors.vb) | 設定と端末の配色から表示要素の RGB 色と標準コンソール色を求める。 |
| [WindowsConsoleMode](../../src/ZoppaPromptEditor/Views/WindowsConsoleMode.vb) | コンソールの入出力モードを変更し、破棄時に復元する。 |

## Editor

### イベントループと表示範囲

`Run` は `ConsoleInputReader` と `ConsoleRenderer` を開き、描画、入力待機、イベント処理を繰り返します。待機は入力、ウィンドウの変化、ドラッグ時の自動スクロールで終わります。描画中の範囲エラーや I/O エラーと同時にウィンドウが変化していれば、描画キャッシュを無効化して次のフレームで再試行します。

| フィールド | 保持する情報 |
| --- | --- |
| `topRow`、`leftCell` | 表示を開始する文書の行と本文の表示セル。 |
| `followingCursor` | カーソルに合わせて表示位置を調整するかどうか。 |
| `scrollbarThumb`、`scrollbarGrab` | つまみの表示位置と長さ、ドラッグ開始時の位置。 |
| `gutterWidth` | 行番号欄の幅。行番号の桁数と空白1セルから決まり、表示幅が足りなければ0。 |
| `dragging`、`dragScreenX`、`dragScreenY` | マウスでの選択中かどうかと、最後に受け取ったコンソールバッファ上の座標。 |
| `autoScrollStep`、`lastAutoScroll` | 本文の外でドラッグしたときに動かす方向と、前回スクロールした時刻。 |

### マウスと描画

左ボタンの押下で本文の行から選択を始めます。マウス位置からウィンドウの原点と行番号欄の幅を引き、スクロール位置を加えて、行と表示セルを求めます。`Utf8Text.OffsetAtCell` で UTF-8 バイト位置へ変換し、`EditorInput.SelectTo` に渡します。本文の上や下でドラッグを続けると、80 ms 間隔で1行ずつスクロールして選択を広げます。

ホイールは文書上のカーソル位置と選択範囲を保ったまま表示範囲を変更します。カーソルが表示範囲外に出ると非表示になり、キー操作で追従を再開します。ヘルプを表示しているときはヘルプをスクロールし、コマンド入力中のホイールは無視します。

`Draw` はカーソル追従中に表示位置を調整し、検索の強調範囲と長い行のチェックポイントを先読みします。本文は表示行ごとに文字列へ変換し、行番号欄と別々に扱います。検索一致と選択範囲を同時に描画し、重なるセルには検索一致の文字色と背景色を適用します。文書末尾より下の画面行は `~` で示します。最下行はコマンド入力または状態表示に使用します。ヘルプ表示中は `EditorHelp.GetStyledPage` の結果とフッターを描画します。 [Editor.vb](../../src/ZoppaPromptEditor/Views/Editor.vb)

本文を2行以上表示でき、文書が本文領域より長い場合は最右列にスクロールバーを描画します。つまみの長さは本文の表示行数と文書の総行数の比率で決まり、最小は1セルです。つまみの位置は先頭の表示行を移動可能な区間に対応付けて求めます。行数の積は64ビット整数で計算します。つまみは `|`、トラックは空白で、どちらも最下行と同じ背景色を使います。つまみのドラッグで表示位置を変更し、トラックのクリックで上下に1ページ移動します。

## ConsoleInputReader

`ReadConsoleInputW` で最大16件の `INPUT_RECORD` を一度に取得します。レコードは共用体を含むため、20バイト単位の非管理バッファに格納し、イベント種別に応じて決められたオフセットから値を読みます。`HasPendingInput` はコンソールに待機中のイベントがあるかを問い合わせます。非管理バッファは `Dispose` で解放します。

| 入力 | 通知内容 |
| --- | --- |
| キー押下 | 仮想キー、Unicode 文字、Shift・Alt・Ctrl を `ConsoleKeyInfo` に変換する。キー解放は通知しない。 |
| ホイール | 符号付きの回転値から方向を取り、1イベントにつき上方向なら -3 行、下方向なら +3 行を通知する。 |
| 左ボタン | `leftDown` と現在の状態から `Down`、`Drag`、`Up` を判定し、コンソールバッファ上の座標を通知する。 |
| 端末の配色応答 | キーイベントに含まれる OSC 10・11 の RGB 応答を読み取り、配色更新に渡す。応答が複数回の読み取りに分かれても保持する。 |

## ConsoleRenderer

1. `BeginFrame` は出力バッファを空にします。ウィンドウの原点または寸法が変わった場合は、前回の行とカーソルの記録を初期化します。
2. `WriteRow` は接頭部と最右列を除いた幅で本文を切り出し、強調範囲を表示セルで切り分けます。本文末尾は空白で埋め、スクロールバーがある行は最右列に1セル追加します。接頭部、配色、整形済み本文、スクロールバーの状態と背景色が前回と一致した行は出力を省きます。
3. 仮想端末（VT）出力が有効な場合は RGB 色とカーソル移動の制御シーケンスをバッファに蓄積し、`EndFrame` でまとめて出力します。VT を利用できない場合は `Console.SetCursorPosition` と標準コンソール色を使って変更行を直接描画し、行の描画後に元の色を復元します。

`Dispose` は出力モードを管理する `WindowsConsoleMode` を破棄します。 [ConsoleRenderer.vb](../../src/ZoppaPromptEditor/Views/ConsoleRenderer.vb)

## Display

`Display` は .NET の文字列を `StringInfo` の文字要素単位で走査します。対象の全角文字や絵文字は2セル、通常の文字は1セル、タブは次の4セル区切りまでと数えます。`Utf8Text` も同じ `CellWidth` を使います。

- `Width` は表示セル数を返します。`IndexAtCell` はセルを占める文字要素の UTF-16 インデックスを返します。
- `Slice` は表示セルの区間を切り出します。タブと表示範囲に一部だけ入る幅広文字は、見えている幅の空白にします。その他の制御文字は `?` に置き換えます。
- `Wrap` は文字要素の境界で行を折り返します。ヘルプ表示が画面幅に応じた行を作るために使います。 [Display.vb](../../src/ZoppaPromptEditor/Views/Display.vb)

## EditorColors

`Load` はアプリケーション設定を読み、行番号、文書末尾より下のマーカー、検索一致の文字色を決めます。有効な `CommandBackgroundColor` があれば、コマンド欄、ステータスバー、スクロールバーの背景色に適用します。

起動時は Windows コンソールの16色パレットと現在の前景・背景を取得します。VT 出力が有効なら OSC 10・11 でも前景色と背景色を問い合わせ、応答が届くたびに RGB の配色を更新します。カーソル行は背景色に文字色を15%混ぜ、コマンド欄の自動配色は25%混ぜます。標準コンソール色で描く自動配色には、現在の前景色・背景色のインデックスを除いたパレットから RGB 距離が最小の色を選びます。 [EditorColors.vb](../../src/ZoppaPromptEditor/Views/EditorColors.vb)

## WindowsConsoleMode

`WindowsConsoleMode` は対象ハンドルのモードを読み、指定のフラグを有効化または無効化します。`Enabled` はモード変更が成功したかを示します。変更に成功した場合は `Dispose` で保存しておいたモードに戻します。

| 生成メソッド | 設定内容 |
| --- | --- |
| `ForEditorInput` | マウス入力と拡張フラグを有効にし、加工入力、行入力、エコー、VT 入力、QuickEdit を無効にする。起動時に `Program` が使用する。 |
| `ForVirtualTerminalOutput` | 加工出力と VT 出力を有効にする。`ConsoleRenderer` が使用する。 |
| `ReadPalette` | `GetConsoleScreenBufferInfoEx` から16色のパレットと前景・背景色のインデックスを読む。 |

## コンソール入出力の流れ

```mermaid
flowchart LR
    A["Windows コンソールの入力バッファ"] --> B["ConsoleInputReader"]
    B --> C["Editor のイベントループ"]
    C --> D["EditorInput が編集状態を更新"]
    D --> E["Editor が表示する行を組み立てる"]
    E --> F["ConsoleRenderer が変更行を出力"]
    F --> G["Windows コンソールの画面"]
```
