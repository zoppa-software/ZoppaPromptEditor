Imports System.Globalization
Imports System.Text

Friend NotInheritable Class ConsoleRenderer
    Implements IDisposable

    Private ReadOnly consoleMode As WindowsConsoleMode = WindowsConsoleMode.ForVirtualTerminalOutput()
    Private ReadOnly pending As New StringBuilder()
    Private ReadOnly colors As EditorColors
    Private ReadOnly highlightStart As String
    Private view As (Left As Integer, Top As Integer, Width As Integer, Height As Integer)
    Private displayedRows As (Prefix As String, Color As (Rgb As Integer, Fallback As ConsoleColor)?,
                              Background As (Rgb As Integer, Fallback As ConsoleColor)?, Body As String)()
    Private displayedCursor As (Column As Integer, Row As Integer)?

    Public Sub New(colors As EditorColors)
        Me.colors = colors
        highlightStart = RgbSequence(colors.HighlightBackground.Rgb, 48) &
            ChrW(27) & If(colors.HighlightForeground = ConsoleColor.Black, "[30m", "[97m")
    End Sub

    Public Sub BeginFrame(window As (Left As Integer, Top As Integer, Width As Integer, Height As Integer))
        pending.Clear()
        If displayedRows Is Nothing OrElse Not view.Equals(window) Then
            view = window
            ReDim displayedRows(window.Height - 1)
            displayedCursor = Nothing
        End If
    End Sub

    Public Sub WriteRow(text As String, row As Integer, scroll As Integer,
                        Optional highlights As IEnumerable(Of (Start As Integer, [End] As Integer)) = Nothing,
                        Optional prefix As String = "",
                        Optional prefixColor As (Rgb As Integer, Fallback As ConsoleColor)? = Nothing,
                        Optional background As (Rgb As Integer, Fallback As ConsoleColor)? = Nothing)
        Dim width = view.Width - 1 - prefix.Length
        Dim body = FormatRow(text, scroll, width, highlights)
        If prefix.Length = 0 Then prefixColor = Nothing
        Dim styledRow = (Prefix:=prefix, Color:=prefixColor, Background:=background, Body:=body)
        If displayedRows(row).Equals(styledRow) Then Return

        Dim parts = body.Split(ChrW(27))
        If consoleMode.Enabled Then
            AppendCursor(0, row)
            ' 行の背景は行全体に掛ける。強調表示の後も背景を保つため、通常部分の切り替えにも背景を含める。
            Dim plainStyle = ChrW(27) & "[39;49m"
            If background.HasValue Then
                Dim backgroundStyle = RgbSequence(background.Value.Rgb, 48)
                plainStyle = ChrW(27) & "[39m" & backgroundStyle
                pending.Append(backgroundStyle)
            End If
            If prefixColor.HasValue Then
                pending.Append(RgbSequence(prefixColor.Value.Rgb, 38)).Append(prefix).Append(ChrW(27)).Append("[39m")
            Else
                pending.Append(prefix)
            End If
            For index = 0 To parts.Length - 1
                If index > 0 Then
                    pending.Append(If(index Mod 2 = 1, highlightStart, plainStyle))
                End If
                pending.Append(parts(index))
            Next
            If background.HasValue Then
                ' 行末まで現在の背景色で消去してから、背景色を既定に戻す。
                pending.Append(ChrW(27)).Append("[K").Append(ChrW(27)).Append("[49m")
            End If
        Else
            Console.SetCursorPosition(view.Left, view.Top + row)
            WritePrefix(prefix, prefixColor)
            Dim foreground = Console.ForegroundColor
            Dim originalBackground = Console.BackgroundColor
            Try
                If background.HasValue Then Console.BackgroundColor = background.Value.Fallback
                If parts.Length = 1 Then
                    Console.Write(body)
                Else
                    For index = 0 To parts.Length - 1
                        Dim marked = index Mod 2 = 1
                        Console.ForegroundColor = If(marked, colors.HighlightFallbackForeground, foreground)
                        Console.BackgroundColor = If(marked, colors.HighlightBackground.Fallback,
                                                     If(background.HasValue, background.Value.Fallback, originalBackground))
                        Console.Write(parts(index))
                    Next
                End If
            Finally
                Console.ForegroundColor = foreground
                Console.BackgroundColor = originalBackground
            End Try
        End If

        displayedRows(row) = styledRow
        displayedCursor = Nothing
    End Sub

    Private Shared Function RgbSequence(rgb As Integer, channel As Integer) As String
        Return String.Format(CultureInfo.InvariantCulture, "{0}[{1};2;{2};{3};{4}m", ChrW(27), channel,
                             (rgb >> 16) And &HFF, (rgb >> 8) And &HFF, rgb And &HFF)
    End Function

    Private Shared Sub WritePrefix(prefix As String, color As (Rgb As Integer, Fallback As ConsoleColor)?)
        If prefix.Length = 0 Then Return
        If Not color.HasValue Then
            Console.Write(prefix)
            Return
        End If
        Dim original = Console.ForegroundColor
        Try
            Console.ForegroundColor = color.Value.Fallback
            Console.Write(prefix)
        Finally
            Console.ForegroundColor = original
        End Try
    End Sub

    Private Shared Function FormatRow(text As String, scroll As Integer, width As Integer,
                                      highlights As IEnumerable(Of (Start As Integer, [End] As Integer))) As String
        Dim position = scroll
        Dim limit = scroll + width
        Dim cells As Integer
        Dim result As New StringBuilder()
        If highlights IsNot Nothing Then
            For Each range In highlights
                Dim start = Math.Max(position, range.Start)
                Dim finish = Math.Min(limit, range.End)
                If start >= limit Then Exit For
                If finish <= start Then Continue For

                result.Append(Display.Slice(text, position, start - position, cells))
                result.Append(ChrW(27)).Append(Display.Slice(text, start, finish - start, cells))
                result.Append(" "c, finish - start - cells).Append(ChrW(27))
                position = finish
            Next
        End If
        result.Append(Display.Slice(text, position, limit - position, cells))
        result.Append(" "c, limit - position - cells)
        Return result.ToString()
    End Function

    Public Sub EndFrame(column As Integer, row As Integer)
        Dim cursor = (Column:=column, Row:=row)
        If displayedCursor.HasValue AndAlso displayedCursor.Value.Equals(cursor) Then Return

        If consoleMode.Enabled Then
            AppendCursor(column, row)
            Console.Write(pending.ToString())
        Else
            Console.SetCursorPosition(view.Left + column, view.Top + row)
        End If
        displayedCursor = cursor
    End Sub

    Public Sub Invalidate()
        displayedRows = Nothing
        displayedCursor = Nothing
    End Sub

    Private Sub AppendCursor(column As Integer, row As Integer)
        pending.Append(ChrW(27)).Append("["c).
            Append((row + 1).ToString(CultureInfo.InvariantCulture)).Append(";"c).
            Append((column + 1).ToString(CultureInfo.InvariantCulture)).Append("H"c)
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        consoleMode.Dispose()
    End Sub
End Class
