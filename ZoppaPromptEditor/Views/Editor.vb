Imports System.Globalization
Imports System.IO
Imports System.Threading

Friend NotInheritable Class Editor
    Private ReadOnly keyboard As EditorInput
    Private ReadOnly colors As EditorColors
    Private topRow As Integer
    Private leftCell As Integer
    Private gutterWidth As Integer
    Private dragging As Boolean
    Private dragScreenX As Integer
    Private dragScreenY As Integer
    ' ドラッグが本文の上(-1)または下(1)の外にあるときの、表示位置を動かす向き。本文内なら0。
    Private autoScrollStep As Integer
    Private lastAutoScroll As Long
    Private ReadOnly clock As System.Diagnostics.Stopwatch = System.Diagnostics.Stopwatch.StartNew()
    Private Const AutoScrollIntervalMs As Long = 80

    Public Sub New(document As Document, colors As EditorColors)
        keyboard = New EditorInput(document)
        Me.colors = colors
    End Sub

    Public Sub Run()
        Using input As New ConsoleInputReader(), renderer As New ConsoleRenderer(colors)
            While keyboard.IsRunning
                Dim view = ReadWindow()
                Try
                    renderer.BeginFrame(view)
                    Draw(view, renderer)
                Catch ex As Exception When (TypeOf ex Is ArgumentOutOfRangeException OrElse TypeOf ex Is IOException) AndAlso
                    Not view.Equals(ReadWindow())
                    renderer.Invalidate()
                    Continue While
                End Try

                While Not input.HasPendingInput() AndAlso view.Equals(ReadWindow()) AndAlso Not AutoScrollDue()
                    Thread.Sleep(40)
                End While

                input.Drain(Sub(key) keyboard.Handle(key, Console.WindowHeight - 1),
                            Sub(lines) ScrollView(lines, Console.WindowHeight - 1),
                            Sub(action, x, y) MouseSelect(action, x, y, ReadWindow()))
                If AutoScrollDue() Then AutoScrollDrag()
            End While
        End Using
    End Sub

    ''' <summary>
    ''' 左ボタンの押下とドラッグで範囲を選択する。画面座標を、描画時の表示位置とガター幅から文書の行と桁に変換する。
    ''' </summary>
    Private Sub MouseSelect(action As ConsoleInputReader.MouseAction, screenX As Integer, screenY As Integer,
                            view As (Left As Integer, Top As Integer, Width As Integer, Height As Integer))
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
                    SelectDragPoint(view, begin:=True)
                Else
                    StopDrag()
                End If
            Case ConsoleInputReader.MouseAction.Drag
                If Not dragging Then Return
                dragScreenX = screenX
                dragScreenY = screenY
                SelectDragPoint(view, begin:=False)
            Case Else
                StopDrag()
        End Select
    End Sub

    ''' <summary>
    ''' ドラッグ中の画面座標を文書の行と桁に変換して選択する。本文の外にある間は、その方向を自動スクロールの向きとして記録する。
    ''' </summary>
    Private Sub SelectDragPoint(view As (Left As Integer, Top As Integer, Width As Integer, Height As Integer), begin As Boolean)
        Dim bodyHeight = view.Height - 1
        If bodyHeight < 1 Then
            StopDrag()
            Return
        End If

        Dim localX = dragScreenX - view.Left
        Dim localY = dragScreenY - view.Top
        Dim direction = If(localY < 0, -1, If(localY >= bodyHeight, 1, 0))
        If direction <> 0 AndAlso autoScrollStep = 0 Then
            ' 外に出た直後は、次の待機の終了を待たずに1行動かす。
            lastAutoScroll = clock.ElapsedMilliseconds - AutoScrollIntervalMs
        End If
        autoScrollStep = direction

        ' 本文の外では、端の行まで選択を広げる。
        Dim document = keyboard.ActiveDocument
        Dim screenRow = Math.Min(Math.Max(localY, 0), bodyHeight - 1)
        Dim documentRow = Math.Min(topRow + screenRow, document.Count - 1)
        Dim cell = leftCell + Math.Max(0, localX - gutterWidth)
        Dim offset = Utf8Text.OffsetAtCell(document(documentRow), cell)
        keyboard.SelectTo(documentRow, offset, begin)
    End Sub

    Private Function AutoScrollDue() As Boolean
        Return autoScrollStep <> 0 AndAlso clock.ElapsedMilliseconds - lastAutoScroll >= AutoScrollIntervalMs
    End Function

    ''' <summary>
    ''' ドラッグが本文の外にある間、一定間隔で表示位置を1行動かし、選択を端まで広げる。
    ''' </summary>
    Private Sub AutoScrollDrag()
        lastAutoScroll = clock.ElapsedMilliseconds
        Dim view = ReadWindow()
        ScrollView(autoScrollStep, view.Height - 1)
        SelectDragPoint(view, begin:=False)
    End Sub

    Private Sub StopDrag()
        dragging = False
        autoScrollStep = 0
    End Sub

    ''' <summary>
    ''' ホイールで表示位置を動かす。カーソルが画面外に出た場合だけ、画面内の最も近い行へ寄せる。
    ''' </summary>
    Private Sub ScrollView(lines As Integer, bodyHeight As Integer)
        If keyboard.ActiveHelp IsNot Nothing Then
            keyboard.ScrollHelp(lines)
            Return
        End If
        If keyboard.CommandText IsNot Nothing Then Return

        Dim lastRow = keyboard.ActiveDocument.Count - 1
        Dim visibleHeight = Math.Max(1, bodyHeight)
        Dim maxTop = Math.Max(0, lastRow - visibleHeight + 1)
        topRow = Math.Min(maxTop, Math.Max(0, topRow + lines))

        Dim visibleLast = Math.Min(lastRow, topRow + visibleHeight - 1)
        Dim row = keyboard.Cursor.Row
        If row < topRow OrElse row > visibleLast Then
            keyboard.MoveToRow(Math.Min(Math.Max(row, topRow), visibleLast))
        End If
    End Sub

    Private Shared Function ReadWindow() As (Left As Integer, Top As Integer, Width As Integer, Height As Integer)
        Return (Console.WindowLeft, Console.WindowTop, Console.WindowWidth, Console.WindowHeight)
    End Function

    Private Sub Draw(view As (Left As Integer, Top As Integer, Width As Integer, Height As Integer), renderer As ConsoleRenderer)
        Dim width = view.Width - 1
        Dim bodyHeight = view.Height - 1
        Dim document = keyboard.ActiveDocument
        Dim help = keyboard.ActiveHelp
        If help IsNot Nothing Then
            Dim helpHeight = Math.Max(1, bodyHeight)
            Dim lines = help.GetPage(width, helpHeight)
            For screenRow = 0 To helpHeight - 1
                renderer.WriteRow(If(screenRow < lines.Length, lines(screenRow), ""), screenRow, 0)
            Next
            If bodyHeight > 0 Then
                renderer.WriteRow(EditorResources.GetText(EditorMessage.HelpFooter), bodyHeight, 0)
            End If
            renderer.EndFrame(width, bodyHeight)
            Return
        End If

        Dim cursor = keyboard.Cursor
        Dim row = cursor.Row
        Dim cursorCell = Utf8Text.CellAtOffset(document(row), cursor.ByteOffset)
        gutterWidth = 0
        If keyboard.LineNumbersVisible Then
            Dim desiredWidth = document.Count.ToString(CultureInfo.InvariantCulture).Length + 1
            If desiredWidth < width Then gutterWidth = desiredWidth
        End If
        Dim textWidth = width - gutterWidth
        topRow = Math.Min(row, Math.Max(topRow, row - Math.Max(1, bodyHeight) + 1))
        Dim highlights = keyboard.SearchHighlights
        If highlights IsNot Nothing AndAlso bodyHeight > 0 Then highlights.Prefetch(topRow, topRow + bodyHeight - 1)
        If bodyHeight > 0 Then Utf8Text.PrefetchCheckpoints(LinesAround(document, topRow, topRow + bodyHeight - 1))
        Dim matchSpace = If(highlights IsNot Nothing AndAlso cursor.ByteOffset < document(row).Count, Math.Min(2, textWidth), 0)
        leftCell = Math.Min(cursorCell, Math.Max(leftCell, cursorCell - textWidth + matchSpace))
        Dim selection = keyboard.SelectedRange
        For screenRow = 0 To bodyHeight - 1
            Dim documentRow = topRow + screenRow
            If documentRow >= document.Count Then
                Dim marker = If(textWidth > 0, "~", "")
                renderer.WriteRow("", screenRow, 0, prefix:=New String(" "c, gutterWidth) & marker,
                                  prefixColor:=colors.EmptyLineMarker)
                Continue For
            End If

            Dim ranges = If(selection.HasValue, SelectionCells(document, documentRow, selection.Value),
                            highlights?.HighlightCells(documentRow))
            Dim prefix = If(gutterWidth = 0, "", (documentRow + 1).ToString(CultureInfo.InvariantCulture).PadLeft(gutterWidth - 1) & " ")
            renderer.WriteRow(document.GetDisplayText(documentRow), screenRow, leftCell, ranges, prefix,
                              colors.LineNumber)
        Next

        Dim command = keyboard.CommandText
        If command IsNot Nothing Then
            Dim prompt = ":" & command
            Dim promptWidth = Display.Width(prompt)
            Dim scroll = Math.Max(0, promptWidth - width)
            renderer.WriteRow(prompt, bodyHeight, scroll, background:=colors.CommandBackground)
            renderer.EndFrame(promptWidth - scroll, bodyHeight)
            Return
        End If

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
        renderer.EndFrame(If(bodyHeight > 0, gutterWidth + cursorCell - leftCell, 0), If(bodyHeight > 0, row - topRow, 0))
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
