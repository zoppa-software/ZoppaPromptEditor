Imports System.Globalization
Imports System.Text

''' <summary>前回と異なる行とカーソルを Windows コンソールに出力する。</summary>
Friend NotInheritable Class ConsoleRenderer
    Implements IDisposable

    Private Const PlainRun As Char = "p"c
    Private Const SearchRun As Char = "h"c
    Private Const SelectionRun As Char = "s"c

    Public Enum ScrollbarCell
        None
        Track
        Thumb
    End Enum

    ''' <summary>仮想端末出力の有効化と復元を管理する。</summary>
    Private ReadOnly consoleMode As WindowsConsoleMode = WindowsConsoleMode.ForVirtualTerminalOutput()

    ''' <summary>仮想端末出力で一フレーム分の表示を組み立てるバッファ。</summary>
    Private ReadOnly pending As New StringBuilder()

    ''' <summary>RGB と標準コンソール色の設定。</summary>
    Private ReadOnly colors As EditorColors

    ''' <summary>強調を開始する仮想端末制御シーケンス。</summary>
    Private ReadOnly highlightStart As String
    Private ReadOnly selectionStart As String

    ''' <summary>描画対象ウィンドウの原点と寸法。</summary>
    Private view As (Left As Integer, Top As Integer, Width As Integer, Height As Integer)

    ''' <summary>画面行ごとの接頭部、配色、整形済みの本文。</summary>
    Private displayedRows As (Prefix As String, Color As (Rgb As Integer, Fallback As ConsoleColor)?,
                              Background As (Rgb As Integer, Fallback As ConsoleColor)?, Body As String,
                              Scrollbar As ScrollbarCell, ScrollbarBackground As (Rgb As Integer, Fallback As ConsoleColor)?)()

    ''' <summary>最後に置いたウィンドウ内のカーソル位置。</summary>
    Private displayedCursor As (Column As Integer, Row As Integer)?
    Private cursorHidden As Boolean

    ''' <summary>配色を保持し、強調を開始する制御シーケンスを準備する。</summary>
    ''' <param name="colors">描画に使う配色。</param>
    Public Sub New(colors As EditorColors)
        Me.colors = colors
        highlightStart = RgbSequence(colors.HighlightBackground.Rgb, 48) & RgbSequence(colors.HighlightForeground.Rgb, 38)
        selectionStart = RgbSequence(colors.SelectionBackground.Rgb, 48) & RgbSequence(colors.SelectionForeground.Rgb, 38)
    End Sub

    Public Sub RequestTerminalColors()
        If consoleMode.Enabled Then Console.Write(ChrW(27) & "]10;?" & ChrW(7) & ChrW(27) & "]11;?" & ChrW(7))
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
    ''' <param name="selection">本文内の選択セル範囲。終了位置は含まない。</param>
    ''' <param name="scrollbar">ウィンドウの最右列に描くスクロールバーの1セル。</param>
    Public Sub WriteRow(text As String, row As Integer, scroll As Integer,
                        Optional highlights As IEnumerable(Of (Start As Integer, [End] As Integer)) = Nothing,
                        Optional prefix As String = "",
                        Optional prefixColor As (Rgb As Integer, Fallback As ConsoleColor)? = Nothing,
                        Optional background As (Rgb As Integer, Fallback As ConsoleColor)? = Nothing,
                        Optional selection As (Start As Integer, [End] As Integer)? = Nothing,
                        Optional scrollbar As ScrollbarCell = ScrollbarCell.None)
        ' 表示幅に整形した行を作り、前回の出力と異なる場合だけ書き出す。
        Dim width = view.Width - 1 - prefix.Length
        Dim body = FormatRow(text, scroll, width, highlights, selection)

        ' 接頭部が空文字列なら、前景色の設定は不要なので null にする。
        If prefix.Length = 0 Then prefixColor = Nothing

        ' 前回の出力と同じなら何もしない。前回の出力がない場合は、配列の要素が Nothing なので異なると判定される。
        Dim scrollbarBackground As (Rgb As Integer, Fallback As ConsoleColor)? = Nothing
        If scrollbar <> ScrollbarCell.None Then scrollbarBackground = colors.CommandBackground
        Dim styledRow = (Prefix:=prefix, Color:=prefixColor, Background:=background, Body:=body,
                         Scrollbar:=scrollbar, ScrollbarBackground:=scrollbarBackground)
        If displayedRows(row).Equals(styledRow) Then Return

        Dim parts = body.Split(ChrW(27))
        If consoleMode.Enabled Then
            AppendVirtualRow(row, prefix, prefixColor, background, parts, scrollbar, scrollbarBackground)
        Else
            WriteConsoleRow(row, prefix, prefixColor, background, parts, scrollbar, scrollbarBackground)
        End If

        displayedRows(row) = styledRow
        displayedCursor = Nothing
    End Sub

    ''' <summary>仮想端末の制御シーケンスと本文をフレームのバッファに追加する。</summary>
    Private Sub AppendVirtualRow(row As Integer, prefix As String,
                                 prefixColor As (Rgb As Integer, Fallback As ConsoleColor)?,
                                 background As (Rgb As Integer, Fallback As ConsoleColor)?, parts As String(),
                                 scrollbar As ScrollbarCell, scrollbarBackground As (Rgb As Integer, Fallback As ConsoleColor)?)
        AppendCursor(0, row)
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

        pending.Append(parts(0))
        For index = 1 To parts.Length - 1
            Dim part = parts(index)
            Select Case part(0)
                Case SearchRun
                    pending.Append(highlightStart)
                Case SelectionRun
                    pending.Append(selectionStart)
                Case Else
                    pending.Append(plainStyle)
            End Select
            pending.Append(part, 1, part.Length - 1)
        Next

        ' 前フレームで塗った最右列も、現在の背景色で消去する。
        If background.HasValue OrElse displayedRows(row).Background.HasValue OrElse
            displayedRows(row).Scrollbar <> ScrollbarCell.None Then pending.Append(ChrW(27)).Append("[K")
        If background.HasValue Then pending.Append(ChrW(27)).Append("[49m")
        If scrollbarBackground.HasValue Then
            pending.Append(RgbSequence(scrollbarBackground.Value.Rgb, 48)).
                Append(If(scrollbar = ScrollbarCell.Thumb, "|"c, " "c)).Append(ChrW(27)).Append("[49m")
        End If
    End Sub

    ''' <summary>仮想端末が使えない場合に、標準コンソール色で行を描画する。</summary>
    Private Sub WriteConsoleRow(row As Integer, prefix As String,
                                prefixColor As (Rgb As Integer, Fallback As ConsoleColor)?,
                                background As (Rgb As Integer, Fallback As ConsoleColor)?, parts As String(),
                                scrollbar As ScrollbarCell, scrollbarBackground As (Rgb As Integer, Fallback As ConsoleColor)?)
        Console.SetCursorPosition(view.Left, view.Top + row)
        WritePrefix(prefix, prefixColor)

        Dim foreground = Console.ForegroundColor
        Dim originalBackground = Console.BackgroundColor
        Dim rowBackground = If(background.HasValue, background.GetValueOrDefault().Fallback, originalBackground)
        Try
            If background.HasValue Then Console.BackgroundColor = rowBackground
            Console.Write(parts(0))
            For index = 1 To parts.Length - 1
                Dim part = parts(index)
                Select Case part(0)
                    Case SearchRun
                        Console.ForegroundColor = colors.HighlightForeground.Fallback
                        Console.BackgroundColor = colors.HighlightBackground.Fallback
                    Case SelectionRun
                        Console.ForegroundColor = colors.SelectionForeground.Fallback
                        Console.BackgroundColor = colors.SelectionBackground.Fallback
                    Case Else
                        Console.ForegroundColor = foreground
                        Console.BackgroundColor = rowBackground
                End Select
                Console.Write(part.Substring(1))
            Next
            If scrollbarBackground.HasValue Then
                Console.ForegroundColor = foreground
                Console.BackgroundColor = scrollbarBackground.Value.Fallback
                Console.Write(If(scrollbar = ScrollbarCell.Thumb, "|"c, " "c))
            ElseIf displayedRows(row).Scrollbar <> ScrollbarCell.None Then
                Console.BackgroundColor = rowBackground
                Console.Write(" "c)
            End If
        Finally
            Console.ForegroundColor = foreground
            Console.BackgroundColor = originalBackground
        End Try
    End Sub

    ''' <summary>指定された RGB 色を前景または背景に設定する仮想端末制御シーケンスを作る。</summary>
    Private Shared Function RgbSequence(rgb As Integer, channel As Integer) As String
        Return String.Format(CultureInfo.InvariantCulture, "{0}[{1};2;{2};{3};{4}m", ChrW(27), channel,
                             (rgb >> 16) And &HFF, (rgb >> 8) And &HFF, rgb And &HFF)
    End Function

    ''' <summary>標準コンソール色で接頭部を書き出し、元の色を復元する。</summary>
    Private Shared Sub WritePrefix(prefix As String, color As (Rgb As Integer, Fallback As ConsoleColor)?)
        ' 接頭部が空文字列なら、前景色の設定は不要なので何もしない。
        If prefix.Length = 0 Then Return

        ' 前景色が指定されていない場合は、元の色を復元する必要がないので、単に接頭部を書き出す。
        If Not color.HasValue Then
            Console.Write(prefix)
            Return
        End If

        ' 元の前景色を保存する。
        Dim original = Console.ForegroundColor
        Try
            Console.ForegroundColor = color.Value.Fallback
            Console.Write(prefix)
        Finally
            Console.ForegroundColor = original
        End Try
    End Sub

    ''' <summary>表示範囲の本文に配色境界を付ける。重なるセルには検索一致の配色を使う。</summary>
    Friend Shared Function FormatRow(text As String, scroll As Integer, width As Integer,
                                     highlights As IEnumerable(Of (Start As Integer, [End] As Integer)),
                                     selection As (Start As Integer, [End] As Integer)?) As String
        Dim position = scroll
        Dim limit = scroll + Math.Max(0, width)
        Dim result As New StringBuilder()
        Dim style = PlainRun

        If highlights IsNot Nothing Then
            For Each range In highlights
                Dim start = Math.Max(position, range.Start)
                Dim finish = Math.Min(limit, range.End)
                If start >= limit Then Exit For
                If finish <= start Then Continue For

                AppendUnmatched(result, text, position, start, selection, style)
                AppendRun(result, text, start, finish, SearchRun, style)
                position = finish
            Next
        End If

        AppendUnmatched(result, text, position, limit, selection, style)
        If style <> PlainRun Then result.Append(ChrW(27)).Append(PlainRun)
        Return result.ToString()
    End Function

    ''' <summary>選択が区間と重なる部分に選択背景を適用する。</summary>
    Private Shared Sub AppendUnmatched(result As StringBuilder, text As String, start As Integer, finish As Integer,
                                       selection As (Start As Integer, [End] As Integer)?, ByRef style As Char)
        If selection.HasValue Then
            Dim selectedStart = Math.Max(start, selection.Value.Start)
            Dim selectedEnd = Math.Min(finish, selection.Value.End)
            If selectedStart < selectedEnd Then
                AppendRun(result, text, start, selectedStart, PlainRun, style)
                AppendRun(result, text, selectedStart, selectedEnd, SelectionRun, style)
                start = selectedEnd
            End If
        End If
        AppendRun(result, text, start, finish, PlainRun, style)
    End Sub

    ''' <summary>セル区間を切り出し、配色が変わる位置にマーカーを付ける。</summary>
    Private Shared Sub AppendRun(result As StringBuilder, text As String, start As Integer, finish As Integer,
                                 nextStyle As Char, ByRef style As Char)
        If finish <= start Then Return
        If style <> nextStyle Then
            result.Append(ChrW(27)).Append(nextStyle)
            style = nextStyle
        End If
        Dim cells As Integer
        result.Append(Display.Slice(text, start, finish - start, cells))
        result.Append(" "c, finish - start - cells)
    End Sub

    ''' <summary>カーソルを配置し、仮想端末出力のバッファがあれば一括出力する。</summary>
    ''' <param name="column">ウィンドウ内のゼロ始まりの列。</param>
    ''' <param name="row">ウィンドウ内のゼロ始まりの行。</param>
    ''' <param name="visible">カーソルが本文またはコマンド行に表示されるかどうか。</param>
    Public Sub EndFrame(column As Integer, row As Integer, Optional visible As Boolean = True)
        ' カーソル位置が前回と同じなら何もしない。前回のカーソル位置がない場合は、表示位置が異なると判定される。
        Dim cursor = (Column:=column, Row:=row)
        If displayedCursor.HasValue AndAlso displayedCursor.Value.Equals(cursor) AndAlso cursorHidden = Not visible Then Return

        ' 仮想端末出力が有効な場合は、カーソル位置を更新する制御シーケンスを出力バッファに追加し、バッファをまとめて出力する。
        If consoleMode.Enabled Then
            AppendCursor(column, row)
            If cursorHidden = visible Then pending.Append(ChrW(27)).Append(If(visible, "[?25h", "[?25l"))
            Console.Write(pending.ToString())
        Else
            Console.SetCursorPosition(view.Left + column, view.Top + row)
            If cursorHidden = visible Then Console.CursorVisible = visible
        End If

        ' 前回のカーソル位置を更新する。
        displayedCursor = cursor
        cursorHidden = Not visible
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
        Try
            If cursorHidden Then
                If consoleMode.Enabled Then
                    Console.Write(ChrW(27) & "[?25h")
                Else
                    Console.CursorVisible = True
                End If
            End If
        Finally
            consoleMode.Dispose()
        End Try
    End Sub
End Class
