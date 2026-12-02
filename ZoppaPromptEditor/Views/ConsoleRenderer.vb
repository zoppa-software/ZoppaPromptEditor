Imports System.Globalization
Imports System.Text

''' <summary>前回と異なる行とカーソルを Windows コンソールに出力する。</summary>
Friend NotInheritable Class ConsoleRenderer
    Implements IDisposable

    ''' <summary>仮想端末出力の有効化と復元を管理する。</summary>
    Private ReadOnly consoleMode As WindowsConsoleMode = WindowsConsoleMode.ForVirtualTerminalOutput()
    ''' <summary>仮想端末出力で一フレーム分の表示を組み立てるバッファ。</summary>
    Private ReadOnly pending As New StringBuilder()
    ''' <summary>RGB と標準コンソール色の設定。</summary>
    Private ReadOnly colors As EditorColors
    ''' <summary>強調を開始する仮想端末制御シーケンス。</summary>
    Private ReadOnly highlightStart As String
    ''' <summary>描画対象ウィンドウの原点と寸法。</summary>
    Private view As (Left As Integer, Top As Integer, Width As Integer, Height As Integer)
    ''' <summary>画面行ごとの接頭部、配色、整形済みの本文。</summary>
    Private displayedRows As (Prefix As String, Color As (Rgb As Integer, Fallback As ConsoleColor)?,
                              Background As (Rgb As Integer, Fallback As ConsoleColor)?, Body As String)()
    ''' <summary>最後に置いたウィンドウ内のカーソル位置。</summary>
    Private displayedCursor As (Column As Integer, Row As Integer)?

    ''' <summary>配色を保持し、強調を開始する制御シーケンスを準備する。</summary>
    ''' <param name="colors">描画に使う配色。</param>
    Public Sub New(colors As EditorColors)
        Me.colors = colors
        highlightStart = RgbSequence(colors.HighlightBackground.Rgb, 48) &
            ChrW(27) & If(colors.HighlightForeground = ConsoleColor.Black, "[30m", "[97m")
    End Sub

    ''' <summary>新しいフレームを開始する。ウィンドウが変わった場合は前回の描画記録を初期化する。</summary>
    ''' <param name="window">コンソールバッファ内のウィンドウ原点と寸法。</param>
    Public Sub BeginFrame(window As (Left As Integer, Top As Integer, Width As Integer, Height As Integer))
        pending.Clear()
        If displayedRows Is Nothing OrElse Not view.Equals(window) Then
            view = window
            ReDim displayedRows(window.Height - 1)
            displayedCursor = Nothing
        End If
    End Sub

    ''' <summary>行を表示幅に整形し、前回の出力から変化した場合に書き出す。</summary>
    ''' <param name="text">表示する本文。</param>
    ''' <param name="row">ウィンドウ内のゼロ始まりの行。</param>
    ''' <param name="scroll">本文の左端に表示するセル位置。</param>
    ''' <param name="highlights">本文内の強調セル範囲。終了位置は含まない。</param>
    ''' <param name="prefix">行番号など本文の前に出す文字列。</param>
    ''' <param name="prefixColor">接頭部の前景色。</param>
    ''' <param name="background">行全体に適用する背景色。</param>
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

    ''' <summary>指定された RGB 色を前景または背景に設定する仮想端末制御シーケンスを作る。</summary>
    Private Shared Function RgbSequence(rgb As Integer, channel As Integer) As String
        Return String.Format(CultureInfo.InvariantCulture, "{0}[{1};2;{2};{3};{4}m", ChrW(27), channel,
                             (rgb >> 16) And &HFF, (rgb >> 8) And &HFF, rgb And &HFF)
    End Function

    ''' <summary>標準コンソール色で接頭部を書き出し、元の色を復元する。</summary>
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

    ''' <summary>表示範囲の本文に強調境界を付け、残りの幅を空白で埋める。</summary>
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

    ''' <summary>カーソルを配置し、仮想端末出力のバッファがあれば一括出力する。</summary>
    ''' <param name="column">ウィンドウ内のゼロ始まりの列。</param>
    ''' <param name="row">ウィンドウ内のゼロ始まりの行。</param>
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

    ''' <summary>次回の描画で全行とカーソルを更新できるよう、前回の出力記録を破棄する。</summary>
    Public Sub Invalidate()
        displayedRows = Nothing
        displayedCursor = Nothing
    End Sub

    ''' <summary>指定位置に移動する仮想端末制御シーケンスを出力バッファに追加する。</summary>
    Private Sub AppendCursor(column As Integer, row As Integer)
        pending.Append(ChrW(27)).Append("["c).
            Append((row + 1).ToString(CultureInfo.InvariantCulture)).Append(";"c).
            Append((column + 1).ToString(CultureInfo.InvariantCulture)).Append("H"c)
    End Sub

    ''' <summary>変更したコンソール出力モードを復元する。</summary>
    Public Sub Dispose() Implements IDisposable.Dispose
        consoleMode.Dispose()
    End Sub
End Class
