Imports System.Globalization
Imports System.IO
Imports System.Threading

Friend NotInheritable Class Editor
    Private ReadOnly keyboard As EditorInput
    Private ReadOnly colors As EditorColors
    Private topRow As Integer
    Private leftCell As Integer

    Public Sub New(document As Document, colors As EditorColors)
        keyboard = New EditorInput(document)
        Me.colors = colors
    End Sub

    Public Sub Run()
        Using renderer As New ConsoleRenderer(colors)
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

                While Not Console.KeyAvailable AndAlso view.Equals(ReadWindow())
                    Thread.Sleep(40)
                End While

                If Console.KeyAvailable Then
                    keyboard.Handle(Console.ReadKey(intercept:=True), Console.WindowHeight - 1)
                End If
            End While
        End Using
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
        Dim gutterWidth = 0
        If keyboard.LineNumbersVisible Then
            Dim desiredWidth = document.Count.ToString(CultureInfo.InvariantCulture).Length + 1
            If desiredWidth < width Then gutterWidth = desiredWidth
        End If
        Dim textWidth = width - gutterWidth
        topRow = Math.Min(row, Math.Max(topRow, row - Math.Max(1, bodyHeight) + 1))
        Dim highlights = keyboard.SearchHighlights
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
            renderer.WriteRow(prompt, bodyHeight, scroll)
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
        renderer.WriteRow(If(keyboard.StatusMessage, label & New String(" "c, statusWidth - visible) & location), bodyHeight, 0)
        renderer.EndFrame(If(bodyHeight > 0, gutterWidth + cursorCell - leftCell, 0), If(bodyHeight > 0, row - topRow, 0))
    End Sub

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
