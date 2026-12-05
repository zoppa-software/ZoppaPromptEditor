Imports System.Globalization
Imports System.IO
Imports System.Threading

''' <summary>コンソールの入力ループを実行し、編集中の文書と状態を画面に描画する。</summary>
Friend NotInheritable Class Editor
    ''' <summary>ドラッグによる自動スクロールの間隔。単位はミリ秒。</summary>
    Private Const AutoScrollIntervalMs As Long = 80

    ''' <summary>ヘルプの見出しに使う濃いグレーの背景色と標準コンソール色。</summary>
    Private Shared ReadOnly HelpHeadingBackground As (Rgb As Integer, Fallback As ConsoleColor)? =
        (&H404040, ConsoleColor.DarkGray)

    ''' <summary>入力を処理し、文書とカーソルの状態を保持する。</summary>
    Private ReadOnly keyboard As EditorInput

    ''' <summary>描画で使う配色。</summary>
    Private ReadOnly colors As EditorColors

    ''' <summary>本文の先頭に表示するゼロ始まりの文書行番号。</summary>
    Private topRow As Integer
    Private followingCursor As Boolean = True

    ''' <summary>本文の左端に表示する行内セル位置。</summary>
    Private leftCell As Integer

    ''' <summary>行番号欄の幅。単位は表示セル。</summary>
    Private gutterWidth As Integer

    ''' <summary>左ボタンのドラッグで範囲を選択しているかどうか。</summary>
    Private dragging As Boolean

    ''' <summary>最後に受け取ったドラッグ位置のコンソールバッファ列。</summary>
    Private dragScreenX As Integer

    ''' <summary>最後に受け取ったドラッグ位置のコンソールバッファ行。</summary>
    Private dragScreenY As Integer

    ' ドラッグが本文の上(-1)または下(1)の外にあるときの、表示位置を動かす向き。本文内なら0。
    ''' <summary>本文の外でドラッグしたときのスクロール方向。</summary>
    Private autoScrollStep As Integer

    ''' <summary>最後に自動スクロールした時点の経過ミリ秒。</summary>
    Private lastAutoScroll As Long

    ''' <summary>自動スクロールの経過時間を計測する時計。</summary>
    Private ReadOnly clock As System.Diagnostics.Stopwatch = System.Diagnostics.Stopwatch.StartNew()

    ''' <summary>初期文書と配色を設定する。</summary>
    ''' <param name="document">最初に編集する文書。</param>
    ''' <param name="colors">描画に使う配色。</param>
    Public Sub New(document As Document, colors As EditorColors)
        keyboard = New EditorInput(document)
        Me.colors = colors
    End Sub

    ''' <summary>描画とキー・マウス入力の処理を、編集終了まで繰り返す。</summary>
    Public Sub Run()
        Using input As New ConsoleInputReader(), renderer As New ConsoleRenderer(colors)
            While keyboard.IsRunning
                ' 画面のサイズが変わった場合は、描画器を無効化して再描画する。
                Dim view = ReadWindow()
                Try
                    renderer.BeginFrame(view)
                    Draw(view, renderer)
                Catch ex As Exception When (TypeOf ex Is ArgumentOutOfRangeException OrElse TypeOf ex Is IOException) AndAlso
                    Not view.Equals(ReadWindow())
                    renderer.Invalidate()
                    Continue While
                End Try

                ' 入力が来るまで待つ。ドラッグ中で本文の外にある場合は、一定間隔で自動スクロールする。
                While Not input.HasPendingInput() AndAlso view.Equals(ReadWindow()) AndAlso Not AutoScrollDue()
                    Thread.Sleep(40)
                End While

                ' サイズ変更やタイマーでも待機を抜けるため、入力があるときだけ読み取る。
                If input.HasPendingInput() Then
                    Dim displayedTopRow = topRow
                    input.Drain(Sub(key)
                                    ' Shift など修飾キーだけの入力ではホイールで動かした表示を戻さない。
                                    If key.KeyChar <> ChrW(0) OrElse [Enum].IsDefined(GetType(ConsoleKey), key.Key) Then
                                        followingCursor = True
                                    End If
                                    keyboard.Handle(key, Console.WindowHeight - 1)
                                End Sub,
                                Sub(lines) ScrollView(lines, Console.WindowHeight - 1),
                                Sub(action, x, y, extend) MouseSelect(action, x, y, view, displayedTopRow, extend))
                End If
                If AutoScrollDue() Then AutoScrollDrag()
            End While
        End Using
    End Sub

    ''' <summary>左ボタンの押下とドラッグで範囲を選択する。画面座標を、描画時の表示位置とガター幅から文書の行と桁に変換する。</summary>
    ''' <param name="action">左ボタン操作の種別。</param>
    ''' <param name="screenX">コンソールバッファ上の列。</param>
    ''' <param name="screenY">コンソールバッファ上の行。</param>
    ''' <param name="view">現在のウィンドウの原点と寸法。</param>
    ''' <param name="displayedTopRow">描画済みの本文の先頭行。</param>
    ''' <param name="extend">Shift または Ctrl キーが押された状態でのクリック。</param>
    Private Sub MouseSelect(action As ConsoleInputReader.MouseAction, screenX As Integer, screenY As Integer,
                            view As (Left As Integer, Top As Integer, Width As Integer, Height As Integer),
                            displayedTopRow As Integer, extend As Boolean)
        ' ヘルプ表示中とコマンド入力中は本文のマウス選択を受け付けない。
        If keyboard.ActiveHelp IsNot Nothing OrElse keyboard.CommandText IsNot Nothing Then
            StopDrag()
            Return
        End If

        Select Case action
            Case ConsoleInputReader.MouseAction.Down
                ' 本文の外で押した場合は選択を始めない。
                dragScreenX = screenX
                dragScreenY = screenY
                dragging = screenY - view.Top >= 0 AndAlso screenY - view.Top < view.Height - 1
                If dragging Then
                    SelectDragPoint(view, displayedTopRow, begin:=True, extend:=extend)
                Else
                    StopDrag()
                End If

            Case ConsoleInputReader.MouseAction.Drag
                ' ドラッグ中に本文の外に出た場合は、選択を続けつつ自動スクロールする。
                If Not dragging Then Return
                dragScreenX = screenX
                dragScreenY = screenY
                SelectDragPoint(view, displayedTopRow, begin:=False)
            Case Else
                StopDrag()
        End Select
    End Sub

    ''' <summary>ドラッグ中の画面座標を文書の行と桁に変換して選択する。本文の外にある間は、その方向を自動スクロールの向きとして記録する。</summary>
    ''' <param name="view">現在のウィンドウの原点と寸法。</param>
    ''' <param name="firstRow">座標変換に使う本文の先頭行。</param>
    ''' <param name="begin">選択範囲の開始操作なら True。</param>
    ''' <param name="extend">修飾キー付きのクリックで選択を広げる場合は True。</param>
    Private Sub SelectDragPoint(view As (Left As Integer, Top As Integer, Width As Integer, Height As Integer),
                                firstRow As Integer, begin As Boolean, Optional extend As Boolean = False)
        Dim bodyHeight = view.Height - 1
        If bodyHeight < 1 Then
            StopDrag()
            Return
        End If

        ' ウィンドウの原点を引き、ドラッグ位置をウィンドウ内の相対座標にする。
        Dim localX = dragScreenX - view.Left
        Dim localY = dragScreenY - view.Top
        Dim direction = If(localY < 0, -1, If(localY >= bodyHeight, 1, 0))
        If direction <> 0 AndAlso autoScrollStep = 0 Then
            ' 外に出た直後は、次の待機の終了を待たずに1行動かす。
            lastAutoScroll = clock.ElapsedMilliseconds - AutoScrollIntervalMs
        End If
        autoScrollStep = direction

        ' 本文の上下では表示範囲の端の行を使う。行番号欄を除いた列を UTF-8 バイト位置へ変換する。
        Dim document = keyboard.ActiveDocument
        Dim screenRow = Math.Min(Math.Max(localY, 0), bodyHeight - 1)
        Dim documentRow = Math.Min(firstRow + screenRow, document.Count - 1)
        Dim cell = leftCell + Math.Max(0, localX - gutterWidth)
        Dim offset = Utf8Text.OffsetAtCell(document(documentRow), cell)
        keyboard.SelectTo(documentRow, offset, begin, extend)
        followingCursor = True
    End Sub

    ''' <summary>ドラッグ中の自動スクロールを実行する時刻に達したかどうかを返す。</summary>
    Private Function AutoScrollDue() As Boolean
        Return autoScrollStep <> 0 AndAlso clock.ElapsedMilliseconds - lastAutoScroll >= AutoScrollIntervalMs
    End Function

    ''' <summary>ドラッグが本文の外にある間、一定間隔で表示位置を1行動かし、選択を端まで広げる。</summary>
    Private Sub AutoScrollDrag()
        lastAutoScroll = clock.ElapsedMilliseconds
        Dim view = ReadWindow()
        ScrollView(autoScrollStep, view.Height - 1)
        SelectDragPoint(view, topRow, begin:=False)
    End Sub

    ''' <summary>ドラッグによる選択と自動スクロールを終了する。</summary>
    Private Sub StopDrag()
        dragging = False
        autoScrollStep = 0
    End Sub

    ''' <summary>ホイールで表示位置を動かす。カーソルと選択範囲は文書上の位置を保つ。</summary>
    ''' <param name="lines">移動する行数。負の値は上方向。</param>
    ''' <param name="bodyHeight">本文を表示できる行数。</param>
    Private Sub ScrollView(lines As Integer, bodyHeight As Integer)
        If keyboard.ActiveHelp IsNot Nothing Then
            keyboard.ScrollHelp(lines)
            Return
        End If
        If keyboard.CommandText IsNot Nothing Then Return

        ' 表示位置を移動する。本文の行数が表示できる行数より少ない場合は、topRow は0に固定される。
        Dim lastRow = keyboard.ActiveDocument.Count - 1
        Dim visibleHeight = Math.Max(1, bodyHeight)
        Dim maxTop = Math.Max(0, lastRow - visibleHeight + 1)
        topRow = Math.Min(maxTop, Math.Max(0, topRow + lines))

        followingCursor = False
    End Sub

    ''' <summary>コンソールバッファ内のウィンドウ原点と、現在のウィンドウの寸法を取得する。</summary>
    Private Shared Function ReadWindow() As (Left As Integer, Top As Integer, Width As Integer, Height As Integer)
        Return (Console.WindowLeft, Console.WindowTop, Console.WindowWidth, Console.WindowHeight)
    End Function

    ''' <summary>現在の状態に応じて本文、ヘルプ、最下行を描画する。</summary>
    ''' <param name="view">描画対象ウィンドウの原点と寸法。</param>
    ''' <param name="renderer">行とカーソルを出力する描画器。</param>
    Private Sub Draw(view As (Left As Integer, Top As Integer, Width As Integer, Height As Integer), renderer As ConsoleRenderer)
        ' 右端の1セルと、最下行のコマンド・状態表示欄を本文の領域から除く。
        Dim width = view.Width - 1
        Dim bodyHeight = view.Height - 1

        ' ヘルプ表示中は表示幅に合わせたページを描画し、本文領域がある場合は最下行に操作案内を出す。
        Dim document = keyboard.ActiveDocument
        Dim help = keyboard.ActiveHelp
        If help IsNot Nothing Then
            Dim helpHeight = Math.Max(1, bodyHeight)
            Dim lines = help.GetStyledPage(width, helpHeight)
            For screenRow = 0 To helpHeight - 1
                If screenRow < lines.Length Then
                    Dim line = lines(screenRow)
                    renderer.WriteRow(line.Text, screenRow, 0,
                                      background:=If(line.IsHeading, HelpHeadingBackground, Nothing))
                Else
                    renderer.WriteRow("", screenRow, 0)
                End If
            Next
            If bodyHeight > 0 Then
                renderer.WriteRow(EditorResources.GetText(EditorMessage.HelpFooter), bodyHeight, 0)
            End If
            renderer.EndFrame(width, bodyHeight)
            Return
        End If

        ' カーソルのバイト位置を本文内の表示セル位置に変換する。
        Dim cursor = keyboard.Cursor
        Dim row = cursor.Row
        Dim cursorCell = Utf8Text.CellAtOffset(document(row), cursor.ByteOffset)

        ' 文書の総行数の桁数に空白1セルを加える。本文の幅を確保できる場合だけ行番号欄を表示する。
        gutterWidth = 0
        If keyboard.LineNumbersVisible Then
            Dim desiredWidth = document.Count.ToString(CultureInfo.InvariantCulture).Length + 1
            If desiredWidth < width Then gutterWidth = desiredWidth
        End If

        ' カーソルの行が本文の表示範囲に入るよう、表示開始行を調整する。
        Dim textWidth = width - gutterWidth
        If followingCursor Then
            topRow = Math.Min(row, Math.Max(topRow, row - Math.Max(1, bodyHeight) + 1))
        Else
            topRow = Math.Min(topRow, Math.Max(0, document.Count - Math.Max(1, bodyHeight)))
        End If

        ' 表示行周辺の検索強調範囲と、長い行の文字境界を先読みする。
        Dim highlights = keyboard.SearchHighlights
        If highlights IsNot Nothing AndAlso bodyHeight > 0 Then highlights.Prefetch(topRow, topRow + bodyHeight - 1)
        If bodyHeight > 0 Then Utf8Text.PrefetchCheckpoints(LinesAround(document, topRow, topRow + bodyHeight - 1))

        ' カーソルが見えるよう横スクロール位置を調整する。検索中でカーソルが本文内なら、その右に最大2セル分の表示幅を確保する。
        Dim matchSpace = If(highlights IsNot Nothing AndAlso cursor.ByteOffset < document(row).Count, Math.Min(2, textWidth), 0)
        If followingCursor Then leftCell = Math.Min(cursorCell, Math.Max(leftCell, cursorCell - textWidth + matchSpace))
        Dim cursorColumn = gutterWidth + cursorCell - leftCell
        Dim cursorVisible = row >= topRow AndAlso row - topRow < bodyHeight AndAlso
            cursorColumn >= gutterWidth AndAlso cursorColumn <= width

        Dim selection = keyboard.SelectedRange
        For screenRow = 0 To bodyHeight - 1
            Dim documentRow = topRow + screenRow
            If documentRow >= document.Count Then
                Dim marker = If(textWidth > 0, "~", "")
                renderer.WriteRow("", screenRow, 0, prefix:=New String(" "c, gutterWidth) & marker,
                                  prefixColor:=colors.EmptyLineMarker)
                Continue For
            End If

            ' 選択中は選択範囲を強調し、通常時は検索の一致範囲を強調する。
            Dim ranges = If(selection.HasValue, SelectionCells(document, documentRow, selection.Value),
                            highlights?.HighlightCells(documentRow))
            Dim prefix = If(gutterWidth = 0, "", (documentRow + 1).ToString(CultureInfo.InvariantCulture).PadLeft(gutterWidth - 1) & " ")
            renderer.WriteRow(document.GetDisplayText(documentRow), screenRow, leftCell, ranges, prefix,
                              colors.LineNumber, selected:=selection.HasValue)
        Next

        ' コマンド入力中は最下行にプロンプトを表示し、入力末尾が見える位置まで横スクロールする。
        Dim command = keyboard.CommandText
        If command IsNot Nothing Then
            Dim prompt = ":" & command
            Dim promptWidth = Display.Width(prompt)
            Dim scroll = Math.Max(0, promptWidth - width)
            renderer.WriteRow(prompt, bodyHeight, scroll, background:=colors.CommandBackground)
            renderer.EndFrame(promptWidth - scroll, bodyHeight)
            Return
        End If

        ' 状態メッセージがあれば優先する。通常はファイル名、未保存マーク、1始まりの行・列を表示する。
        Dim fileName = If(Path.GetFileName(document.Path), EditorResources.GetText(EditorMessage.NewFile))
        Dim location = $" {row + 1}:{cursorCell + 1}"
        Dim dirtyMark = If(document.Dirty, " [+]", "")
        Dim statusKey = If(selection.HasValue, EditorMessage.SelectionStatus, EditorMessage.InsertStatus)
        Dim status = EditorResources.FormatText(statusKey, fileName, dirtyMark)
        Dim statusWidth = Math.Max(0, width - location.Length)
        Dim visible As Integer
        Dim label = Display.Slice(status, 0, statusWidth, visible)
        renderer.WriteRow(If(keyboard.StatusMessage, label & New String(" "c, statusWidth - visible) & location), bodyHeight, 0,
                          background:=colors.CommandBackground)
        renderer.EndFrame(If(cursorVisible, cursorColumn, 0),
                          If(cursorVisible, row - topRow, bodyHeight), cursorVisible)
    End Sub

    ''' <summary>
    ''' 表示範囲の前後 EditorSearch.PrefetchMargin 行の行の内容（配列）を返す。
    ''' </summary>
    Private Shared Iterator Function LinesAround(document As Document, firstVisible As Integer, lastVisible As Integer) As IEnumerable(Of IReadOnlyList(Of Byte))
        Dim first = Math.Max(0, firstVisible - EditorSearch.PrefetchMargin)
        Dim last = Math.Min(document.Count - 1, lastVisible + EditorSearch.PrefetchMargin)
        For row = first To last
            Yield document(row)
        Next
    End Function

    ''' <summary>指定した行と選択範囲が重なる部分を表示セルの区間に変換する。</summary>
    ''' <param name="document">選択対象の文書。</param>
    ''' <param name="row">ゼロ始まりの文書行番号。</param>
    ''' <param name="selection">選択範囲の両端。オフセットは行内 UTF-8 バイト位置。</param>
    ''' <returns>開始を含み終了を含まないセル区間。対象行が選択外なら Nothing。</returns>
    Private Shared Function SelectionCells(document As Document, row As Integer,
                                           selection As (StartRow As Integer, StartOffset As Integer, EndRow As Integer, EndOffset As Integer)
                                           ) As IEnumerable(Of (Start As Integer, [End] As Integer))
        If row < selection.StartRow OrElse row > selection.EndRow Then Return Nothing

        Dim line = document(row)
        Dim start = If(row = selection.StartRow, Utf8Text.CellAtOffset(line, selection.StartOffset), 0)
        Dim finish = If(row = selection.EndRow, Utf8Text.CellAtOffset(line, selection.EndOffset),
                        Utf8Text.CellAtOffset(line, line.Count) + 1)
        Return {(start, finish)}
    End Function

End Class
