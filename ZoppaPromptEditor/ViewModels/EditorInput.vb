Imports System.Globalization
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Threading
Imports System.Windows.Forms

Friend NotInheritable Class EditorInput
    Private document As Document
    Private ReadOnly commands As New EditorCommands()
    Private ReadOnly writeClipboard As Action(Of String)
    Private ReadOnly readClipboard As Func(Of String)
    Private row As Integer
    Private byteOffset As Integer
    Private preferredCell As Integer?
    Private command As String
    Private message As String
    Private highSurrogate As Char?
    Private running As Boolean = True
    Private help As EditorHelp
    Private highlights As EditorSearch
    Private selectionAnchor As (Row As Integer, ByteOffset As Integer)?
    Private showLineNumbers As Boolean = True

    Public Sub New(document As Document, Optional writeClipboard As Action(Of String) = Nothing,
                   Optional readClipboard As Func(Of String) = Nothing)
        Me.document = document
        Me.writeClipboard = If(writeClipboard, Sub(text) Clipboard.SetText(text, TextDataFormat.UnicodeText))
        Me.readClipboard = If(readClipboard, Function() Clipboard.GetText(TextDataFormat.UnicodeText))
    End Sub

    Public ReadOnly Property ActiveDocument As Document
        Get
            Return document
        End Get
    End Property

    Public ReadOnly Property LineNumbersVisible As Boolean
        Get
            Return showLineNumbers
        End Get
    End Property

    Public ReadOnly Property Cursor As (Row As Integer, ByteOffset As Integer)
        Get
            Return (row, byteOffset)
        End Get
    End Property

    Public ReadOnly Property SelectedRange As (StartRow As Integer, StartOffset As Integer, EndRow As Integer, EndOffset As Integer)?
        Get
            If Not selectionAnchor.HasValue Then Return Nothing
            Dim anchor = selectionAnchor.Value
            If anchor.Equals(Cursor) Then Return Nothing
            If anchor.Row < row OrElse (anchor.Row = row AndAlso anchor.ByteOffset < byteOffset) Then
                Return (anchor.Row, anchor.ByteOffset, row, byteOffset)
            End If
            Return (row, byteOffset, anchor.Row, anchor.ByteOffset)
        End Get
    End Property

    Public ReadOnly Property CommandText As String
        Get
            Return command
        End Get
    End Property

    Public ReadOnly Property StatusMessage As String
        Get
            Return message
        End Get
    End Property

    Public ReadOnly Property IsRunning As Boolean
        Get
            Return running
        End Get
    End Property

    Public ReadOnly Property ActiveHelp As EditorHelp
        Get
            Return help
        End Get
    End Property

    Public ReadOnly Property SearchHighlights As EditorSearch
        Get
            Return highlights
        End Get
    End Property

    ''' <summary>
    ''' ヘルプ表示中のみ、ヘルプの表示位置を移動する。
    ''' </summary>
    Public Sub ScrollHelp(lines As Integer)
        If help IsNot Nothing Then help.Scroll(lines)
    End Sub

    ''' <summary>
    ''' 列位置を保ったまま、指定行へカーソルを移動する。行番号は文書内に丸める。
    ''' </summary>
    Public Sub MoveToRow(target As Integer)
        preferredCell = If(preferredCell, Utf8Text.CellAtOffset(document(row), byteOffset))
        row = Clamp(target, 0, document.Count - 1)
        byteOffset = Utf8Text.OffsetAtCell(document(row), preferredCell.Value)
    End Sub

    ''' <summary>
    ''' マウスの左ボタンによる選択。begin が True なら押下位置から選択を始め、False ならドラッグで選択の終点を動かす。
    ''' </summary>
    Public Sub SelectTo(targetRow As Integer, targetOffset As Integer, begin As Boolean)
        If begin Then
            MoveCursor((targetRow, targetOffset))
            selectionAnchor = Cursor
        Else
            row = targetRow
            byteOffset = targetOffset
            preferredCell = Nothing
        End If
    End Sub

    Public Sub Handle(key As ConsoleKeyInfo, pageHeight As Integer)
        If help IsNot Nothing Then
            Select Case key.Key
                Case ConsoleKey.Escape
                    help = Nothing
                Case ConsoleKey.UpArrow
                    help.Scroll(-1)
                Case ConsoleKey.DownArrow
                    help.Scroll(1)
            End Select
            Return
        End If

        If Char.IsHighSurrogate(key.KeyChar) Then
            highSurrogate = key.KeyChar
            Return
        End If

        Dim input As String = Nothing
        If highSurrogate.HasValue AndAlso Char.IsLowSurrogate(key.KeyChar) Then
            input = highSurrogate.Value.ToString() & key.KeyChar
        ElseIf Not Char.IsControl(key.KeyChar) AndAlso Not Char.IsSurrogate(key.KeyChar) Then
            input = key.KeyChar.ToString()
        End If
        highSurrogate = Nothing
        message = Nothing
        Dim controlOnly = (key.Modifiers And (ConsoleModifiers.Control Or ConsoleModifiers.Alt)) = ConsoleModifiers.Control
        If controlOnly AndAlso key.Key = ConsoleKey.V Then
            PasteClipboard()
            Return
        End If

        If command IsNot Nothing Then
            Select Case key.Key
                Case ConsoleKey.Escape
                    command = Nothing
                Case ConsoleKey.Enter
                    Dim entered = command
                    command = Nothing
                    Execute(entered)
                Case ConsoleKey.Backspace
                    If command.Length > 0 Then
                        command = command.Substring(0, PreviousBoundary(command, command.Length))
                    End If
                Case Else
                    command &= input
            End Select
            Return
        End If

        If key.Key = ConsoleKey.F3 AndAlso (key.Modifiers And (ConsoleModifiers.Control Or ConsoleModifiers.Alt)) = 0 Then
            MoveToAdjacentMatch((key.Modifiers And ConsoleModifiers.Shift) <> 0)
            Return
        End If

        If controlOnly Then
            Select Case key.Key
                Case ConsoleKey.A
                    row = document.Count - 1
                    byteOffset = document(row).Count
                    selectionAnchor = (0, 0)
                    preferredCell = Nothing
                    Return
                Case ConsoleKey.C
                    CopySelection()
                    Return
                Case ConsoleKey.X
                    CutSelection()
                    Return
                Case ConsoleKey.S
                    command = "save "
                    Return
                Case ConsoleKey.O
                    command = "open "
                    Return
                Case ConsoleKey.F
                    command = "search "
                    Return
                Case ConsoleKey.G
                    command = "go "
                    Return
                Case ConsoleKey.H
                    command = "replace "
                    Return
                Case ConsoleKey.Z
                    RestoreEditPosition(document.Undo())
                    Return
                Case ConsoleKey.Y
                    RestoreEditPosition(document.Redo())
                    Return
                Case ConsoleKey.Q
                    Execute("q")
                    Return
                Case ConsoleKey.N
                    MoveToAdjacentMatch(backward:=False)
                    Return
                Case ConsoleKey.P
                    MoveToAdjacentMatch(backward:=True)
                    Return
            End Select
        End If

        ' カーソルを移動した後の入力は、移動前の入力と別の履歴にする。
        Select Case key.Key
            Case ConsoleKey.LeftArrow, ConsoleKey.RightArrow, ConsoleKey.UpArrow, ConsoleKey.DownArrow,
                 ConsoleKey.Home, ConsoleKey.End, ConsoleKey.PageUp, ConsoleKey.PageDown
                document.BreakMerge()
        End Select

        Select Case key.Key
            Case ConsoleKey.LeftArrow, ConsoleKey.RightArrow, ConsoleKey.UpArrow, ConsoleKey.DownArrow,
                 ConsoleKey.Home, ConsoleKey.End, ConsoleKey.PageUp, ConsoleKey.PageDown
                If (key.Modifiers And ConsoleModifiers.Shift) = ConsoleModifiers.Shift Then
                    If Not selectionAnchor.HasValue Then selectionAnchor = Cursor
                Else
                    Dim range = SelectedRange
                    selectionAnchor = Nothing
                    If range.HasValue AndAlso (key.Key = ConsoleKey.LeftArrow OrElse key.Key = ConsoleKey.RightArrow) Then
                        Dim moveLeft = key.Key = ConsoleKey.LeftArrow
                        row = If(moveLeft, range.Value.StartRow, range.Value.EndRow)
                        byteOffset = If(moveLeft, range.Value.StartOffset, range.Value.EndOffset)
                        preferredCell = Nothing
                        Return
                    End If
                End If
        End Select

        Dim distance As Integer
        Select Case key.Key
            Case ConsoleKey.UpArrow
                distance = -1
            Case ConsoleKey.DownArrow
                distance = 1
            Case ConsoleKey.PageUp
                distance = -Math.Max(1, pageHeight)
            Case ConsoleKey.PageDown
                distance = Math.Max(1, pageHeight)
        End Select

        If distance <> 0 Then
            MoveToRow(row + distance)
            Return
        End If

        preferredCell = Nothing
        Dim line = document(row)
        Select Case key.Key
            Case ConsoleKey.Escape
                If Not SelectedRange.HasValue Then command = ""
                selectionAnchor = Nothing
            Case ConsoleKey.LeftArrow
                If byteOffset > 0 Then
                    byteOffset = Utf8Text.PreviousBoundary(line, byteOffset)
                ElseIf row > 0 Then
                    row -= 1
                    byteOffset = document(row).Count
                End If
            Case ConsoleKey.RightArrow
                If byteOffset < line.Count Then
                    byteOffset = Utf8Text.NextBoundary(line, byteOffset)
                ElseIf row + 1 < document.Count Then
                    row += 1
                    byteOffset = 0
                End If
            Case ConsoleKey.Home
                byteOffset = 0
            Case ConsoleKey.End
                byteOffset = line.Count
            Case ConsoleKey.Enter
                ApplyEdit(Sub()
                              RemoveSelection()
                              document.Split(row, byteOffset)
                              row += 1
                              byteOffset = 0
                          End Sub)
            Case ConsoleKey.Backspace, ConsoleKey.Delete
                ApplyEdit(Sub() DeleteText(key.Key = ConsoleKey.Backspace))
            Case ConsoleKey.Tab
                ApplyEdit(Sub() Insert(vbTab))
            Case Else
                ' 空白以外の文字入力だけを連続する1つの編集にまとめる（空白・改行・削除は区切りになる）。
                If input IsNot Nothing Then ApplyEdit(Sub() Insert(input), mergeable:=input.All(Function(c) Not Char.IsWhiteSpace(c)))
        End Select
    End Sub

    Private Sub DeleteText(backward As Boolean)
        If RemoveSelection() Then Return

        Dim line = document(row)
        If backward Then
            If byteOffset > 0 Then
                Dim previous = Utf8Text.PreviousBoundary(line, byteOffset)
                document.Remove(row, previous, byteOffset)
                byteOffset = previous
            ElseIf row > 0 Then
                row -= 1
                byteOffset = document(row).Count
                document.Join(row)
            End If
        ElseIf byteOffset < line.Count Then
            document.Remove(row, byteOffset, Utf8Text.NextBoundary(line, byteOffset))
        ElseIf row + 1 < document.Count Then
            document.Join(row)
        End If
    End Sub

    Private Sub Insert(text As String)
        RemoveSelection()
        byteOffset += document.Insert(row, byteOffset, text)
    End Sub

    Private Function RemoveSelection() As Boolean
        Dim range = SelectedRange
        selectionAnchor = Nothing
        If Not range.HasValue Then Return False

        Dim selected = range.Value
        document.Remove(selected.StartRow, selected.StartOffset, selected.EndRow, selected.EndOffset)
        row = selected.StartRow
        byteOffset = selected.StartOffset
        Return True
    End Function

    Private Sub CutSelection()
        If Not CopySelection() Then Return

        ApplyEdit(Sub() RemoveSelection())
    End Sub

    Private Function CopySelection() As Boolean
        Dim range = SelectedRange
        If Not range.HasValue Then Return False

        Dim selected = range.Value
        Dim text = document.GetRangeText(selected.StartRow, selected.StartOffset, selected.EndRow, selected.EndOffset)
        If text.IndexOf(ChrW(0)) >= 0 Then
            message = EditorResources.GetText(EditorMessage.ClipboardNullCharacter)
            Return False
        End If

        Try
            writeClipboard(text)
        Catch ex As Exception When TypeOf ex Is ExternalException OrElse TypeOf ex Is ThreadStateException
            message = EditorResources.GetText(EditorMessage.ClipboardWriteError)
            Return False
        End Try
        Return True
    End Function

    Private Sub PasteClipboard()
        Dim text As String
        Try
            text = readClipboard()
        Catch ex As Exception When TypeOf ex Is ExternalException OrElse TypeOf ex Is ThreadStateException
            message = EditorResources.GetText(EditorMessage.ClipboardReadError)
            Return
        End Try
        If String.IsNullOrEmpty(text) Then Return

        Dim parts = text.Split({vbCrLf, vbLf, vbCr}, StringSplitOptions.None)
        Try
            If command IsNot Nothing Then
                Dim singleLine = String.Join(" ", parts)
                Utf8Text.StrictUtf8.GetByteCount(singleLine)
                command &= singleLine
                Return
            End If

            Dim encoded = parts.Select(Function(part) Utf8Text.StrictUtf8.GetBytes(part)).ToArray()
            ApplyEdit(Sub()
                          RemoveSelection()
                          Dim target = document.InsertLines(row, byteOffset, encoded)
                          row = target.Row
                          byteOffset = target.ByteOffset
                      End Sub)
        Catch ex As EncoderFallbackException
            message = EditorResources.GetText(EditorMessage.ClipboardReadError)
        End Try
    End Sub

    Private Sub ApplyEdit(action As Action, Optional mergeable As Boolean = False)
        document.BeginEdit(Cursor, mergeable)
        Try
            action()
            ' An edit can join adjacent text elements at the cursor.
            byteOffset = Utf8Text.NextBoundary(document(row), byteOffset - 1)
        Finally
            If document.EndEdit(Cursor) Then
                preferredCell = Nothing
            End If
        End Try
    End Sub

    Private Sub RestoreEditPosition(target As (Row As Integer, ByteOffset As Integer)?)
        If Not target.HasValue Then Return
        MoveCursor(target.Value)
    End Sub

    Private Shared Function PreviousBoundary(text As String, index As Integer) As Integer
        Return StringInfo.ParseCombiningCharacters(text).LastOrDefault(Function(start) start < index)
    End Function

    Private Shared Function Clamp(value As Integer, min As Integer, max As Integer) As Integer
        Return Math.Min(Math.Max(value, min), max)
    End Function

    Private Sub Execute(entered As String)
        Dim result = commands.Execute(entered, document)
        message = result.Message
        running = Not result.ShouldExit
        If result.OpenedDocument IsNot Nothing Then
            document = result.OpenedDocument
            MoveCursor((0, 0))
            highlights = Nothing
        End If
        If result.CursorTarget.HasValue Then MoveCursor(result.CursorTarget.Value)
        If result.LineNumbersVisible.HasValue Then showLineNumbers = result.LineNumbersVisible.Value
        If result.ShowHelp Then help = New EditorHelp()
        If result.SearchQuery IsNot Nothing Then RunSearch(result.SearchQuery)
        If result.Replacement.HasValue Then
            Dim replacement = result.Replacement.Value
            ApplyEdit(Sub() ReplaceText(replacement.Source, replacement.Text))
        End If
    End Sub

    Private Sub ReplaceText(source As String, replacement As String)
        Dim result = document.ReplaceAll(source, replacement)
        If result.FirstChange.HasValue Then
            Dim target = result.FirstChange.Value
            Dim line = document(target.Row)
            Dim offset = If(target.ByteOffset = line.Count, line.Count,
                            Utf8Text.PreviousBoundary(line, target.ByteOffset + 1))
            MoveCursor((target.Row, offset))
        End If
        message = If(result.Count = 0, EditorResources.GetText(EditorMessage.SearchNoMatches),
                     EditorResources.FormatText(EditorMessage.ReplaceResult, result.Count))
    End Sub

    Private Sub RunSearch(query As String)
        If query.Length = 0 Then
            command = "search "
            Return
        End If

        highlights = New EditorSearch(document, query)
        Dim result = highlights.Find(Cursor)
        If result.Target.HasValue Then MoveCursor(result.Target.Value)
        message = If(result.Count = 0, EditorResources.GetText(EditorMessage.SearchNoMatches),
                     EditorResources.FormatText(EditorMessage.SearchResults, result.Count))
    End Sub

    ''' <summary>
    ''' 検索結果の次(または前)の一致へカーソルを移す。検索していないときは何もしない。
    ''' </summary>
    Private Sub MoveToAdjacentMatch(backward As Boolean)
        Dim target = highlights?.FindAdjacent(Cursor, backward)
        If target.HasValue Then MoveCursor(target.Value)
    End Sub

    Private Sub MoveCursor(target As (Row As Integer, ByteOffset As Integer))
        row = target.Row
        byteOffset = target.ByteOffset
        preferredCell = Nothing
        selectionAnchor = Nothing
    End Sub

End Class
