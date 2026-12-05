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
    Private ReadOnly selectionStart As String

    ''' <summary>描画対象ウィンドウの原点と寸法。</summary>
    Private view As (Left As Integer, Top As Integer, Width As Integer, Height As Integer)

    ''' <summary>画面行ごとの接頭部、配色、整形済みの本文。</summary>
    Private displayedRows As (Prefix As String, Color As (Rgb As Integer, Fallback As ConsoleColor)?,
                              Background As (Rgb As Integer, Fallback As ConsoleColor)?, Body As String,
                              Selected As Boolean)()

    ''' <summary>最後に置いたウィンドウ内のカーソル位置。</summary>
    Private displayedCursor As (Column As Integer, Row As Integer)?
    Private cursorHidden As Boolean

    ''' <summary>配色を保持し、強調を開始する制御シーケンスを準備する。</summary>
    ''' <param name="colors">描画に使う配色。</param>
    Public Sub New(colors As EditorColors)
        Me.colors = colors
        highlightStart = RgbSequence(colors.HighlightBackground.Rgb, 48) &
            ChrW(27) & If(colors.HighlightForeground = ConsoleColor.Black, "[30m", "[97m")
        selectionStart = RgbSequence(colors.SelectionBackground.Rgb, 48) &
            RgbSequence(colors.SelectionForeground.Rgb, 38)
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
    ''' <param name="selected">強調セルに選択色を使うかどうか。</param>
    Public Sub WriteRow(text As String, row As Integer, scroll As Integer,
                        Optional highlights As IEnumerable(Of (Start As Integer, [End] As Integer)) = Nothing,
                        Optional prefix As String = "",
                        Optional prefixColor As (Rgb As Integer, Fallback As ConsoleColor)? = Nothing,
                        Optional background As (Rgb As Integer, Fallback As ConsoleColor)? = Nothing,
                        Optional selected As Boolean = False)
        ' 表示幅に整形した行を作り、前回の出力と異なる場合だけ書き出す。
        Dim width = view.Width - 1 - prefix.Length
        Dim body = FormatRow(text, scroll, width, highlights)

        ' 接頭部が空文字列なら、前景色の設定は不要なので null にする。
        If prefix.Length = 0 Then prefixColor = Nothing

        ' 前回の出力と同じなら何もしない。前回の出力がない場合は、配列の要素が Nothing なので異なると判定される。
        selected = selected AndAlso body.Contains(ChrW(27))
        Dim styledRow = (Prefix:=prefix, Color:=prefixColor, Background:=background, Body:=body, Selected:=selected)
        If displayedRows(row).Equals(styledRow) Then Return

        Dim parts = body.Split(ChrW(27))
        If consoleMode.Enabled Then
            Dim markedStyle = If(selected, selectionStart, highlightStart)
            'カーソル位置を更新する制御シーケンスを出力バッファに追加する。
            AppendCursor(0, row)
            ' 行の背景は行全体に掛ける。強調表示の後も背景を保つため、通常部分の切り替えにも背景を含める。
            Dim plainStyle = ChrW(27) & "[39;49m"

            ' 強調表示の前後で背景色を維持するため、強調開始の制御シーケンスに背景色を含める。
            If background.HasValue Then
                Dim backgroundStyle = RgbSequence(background.Value.Rgb, 48)
                plainStyle = ChrW(27) & "[39m" & backgroundStyle
                pending.Append(backgroundStyle)
            End If

            ' 接頭部の前景色を設定する制御シーケンスを出力バッファに追加する。接頭部が空文字列なら何もしない。
            If prefixColor.HasValue Then
                pending.Append(RgbSequence(prefixColor.Value.Rgb, 38)).Append(prefix).Append(ChrW(27)).Append("[39m")
            Else
                pending.Append(prefix)
            End If

            ' 強調表示の前後で背景色を維持するため、強調開始の制御シーケンスに背景色を含める。
            For index = 0 To parts.Length - 1
                If index > 0 Then
                    pending.Append(If(index Mod 2 = 1, markedStyle, plainStyle))
                End If
                pending.Append(parts(index))
            Next

            If background.HasValue Then
                ' 行末まで現在の背景色で消去してから、背景色を既定に戻す。
                pending.Append(ChrW(27)).Append("[K").Append(ChrW(27)).Append("[49m")
            End If
        Else
            ' カーソル位置を直接設定して、接頭部と本文を出力する。強調表示は無視する。
            Console.SetCursorPosition(view.Left, view.Top + row)
            WritePrefix(prefix, prefixColor)

            ' 行の本文を出力する。強調表示は無視する。
            Dim foreground = Console.ForegroundColor
            Dim originalBackground = Console.BackgroundColor
            Try
                ' 行全体の背景色を設定する。強調表示の後も背景を保つため、通常部分の切り替えにも背景を含める。
                If background.HasValue Then Console.BackgroundColor = background.Value.Fallback

                ' 文字要素の表示幅が切り出し範囲より大きい場合は、切り出し範囲の幅に合わせる。
                If parts.Length = 1 Then
                    Console.Write(body)
                Else
                    Dim markedForeground = If(selected, colors.SelectionForeground.Fallback, colors.HighlightFallbackForeground)
                    Dim markedBackground = If(selected, colors.SelectionBackground.Fallback, colors.HighlightBackground.Fallback)
                    ' 強調表示の前後で背景色を維持するため、強調開始の制御シーケンスに背景色を含める。
                    For index = 0 To parts.Length - 1
                        Dim marked = index Mod 2 = 1
                        Console.ForegroundColor = If(marked, markedForeground, foreground)
                        Console.BackgroundColor = If(marked, markedBackground,
                                                     If(background.HasValue, background.Value.Fallback, originalBackground))
                        Console.Write(parts(index))
                    Next
                End If
            Finally
                ' 行末まで現在の背景色で消去してから、前景色と背景色を既定に戻す。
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

    ''' <summary>表示範囲の本文に強調境界を付け、残りの幅を空白で埋める。</summary>
    Private Shared Function FormatRow(text As String, scroll As Integer, width As Integer,
                                      highlights As IEnumerable(Of (Start As Integer, [End] As Integer))) As String
        ' 文字要素のセル位置と幅を計算し、切り出し範囲と重なる部分を描画用に整形する。
        Dim position = scroll
        Dim limit = scroll + width
        Dim cells As Integer
        Dim result As New StringBuilder()

        ' 文字要素のセル位置と幅を計算し、切り出し範囲と重なる部分を描画用に整形する。
        If highlights IsNot Nothing Then
            For Each range In highlights
                ' 文字要素のセル位置と幅を計算し、切り出し範囲と重なる部分を描画用に整形する。
                Dim start = Math.Max(position, range.Start)
                Dim finish = Math.Min(limit, range.End)
                If start >= limit Then Exit For
                If finish <= start Then Continue For

                ' 文字要素のセル位置と幅を計算し、切り出し範囲と重なる部分を描画用に整形する。
                result.Append(Display.Slice(text, position, start - position, cells))
                result.Append(ChrW(27)).Append(Display.Slice(text, start, finish - start, cells))
                result.Append(" "c, finish - start - cells).Append(ChrW(27))
                position = finish
            Next
        End If

        ' 文字要素のセル位置と幅を計算し、切り出し範囲と重なる部分を描画用に整形する。
        result.Append(Display.Slice(text, position, limit - position, cells))
        result.Append(" "c, limit - position - cells)
        Return result.ToString()
    End Function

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
