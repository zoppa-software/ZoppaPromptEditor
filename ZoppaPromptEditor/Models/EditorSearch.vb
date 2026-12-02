Imports System.Threading
Imports System.Threading.Tasks

''' <summary>文書と検索語の組に対して、一致箇所への移動と表示セルの強調範囲を提供する。</summary>
Friend NotInheritable Class EditorSearch
    ''' <summary>表示中の行の前後、この行数ぶんのハイライトをバックグラウンドで先読みする。</summary>
    Friend Const PrefetchMargin As Integer = 40

    ''' <summary>UI スレッドで検索対象の行を取得するための文書。</summary>
    Private ReadOnly document As Document

    ''' <summary>検索語の UTF-8 バイト列と KMP の接頭辞表を保持する。</summary>
    Private ReadOnly pattern As Utf8Pattern

    ' 行の内容（byte[]）の参照をキーに、ハイライトするセルの範囲を保持する。
    ' 行が編集されると配列が作り直されるため、古い結果は一致しなくなる。
    ' 参照比較のため、Dictionary は既定の比較子（Array は参照で比較される）で使う。
    ''' <summary>キャッシュの参照・更新と先読み要求の切り替えを保護するロック。</summary>
    Private ReadOnly cacheLock As New Object()
    ''' <summary>行の内容（byte[]）の参照をキーに、ハイライトするセルの範囲を保持する。</summary>
    Private ReadOnly cache As New Dictionary(Of Byte(), (Start As Integer, [End] As Integer)())()
    ''' <summary>現在の先読み要求を取り消すためのトークンの発行元。</summary>
    Private prefetchCancel As CancellationTokenSource

    ''' <summary>指定した文書に対する検索を初期化し、検索語を照合用のパターンに変換する。</summary>
    ''' <param name="document">検索対象の文書。</param>
    ''' <param name="query">大文字と小文字を区別して照合する検索語。</param>
    Public Sub New(document As Document, query As String)
        Me.document = document
        pattern = New Utf8Pattern(query)
    End Sub

    ''' <summary>
    ''' 文書全体の一致件数と、カーソル位置以降の最初の一致への移動先を返す。
    ''' 末尾まで候補がなければ先頭へ折り返し、一致がなければ移動先は Nothing になる。
    ''' </summary>
    Public Function Find(cursor As (Row As Integer, ByteOffset As Integer)) As (
        Count As Long, Target As (Row As Integer, ByteOffset As Integer)?)
        Dim count As Long
        Dim first As (Row As Integer, ByteOffset As Integer)? = Nothing
        Dim target As (Row As Integer, ByteOffset As Integer)? = Nothing

        ' 移動先が見つかった後も、文書全体の一致件数を数える。
        For row = 0 To document.Count - 1
            ' 行内の一致は開始バイト位置の順に並ぶ。
            Dim ranges = ScanLine(document(row))
            count += ranges.Length

            ' 一致のない行は移動先の判定を省く。
            If ranges.Length = 0 Then
                Continue For
            End If
            ' 折り返しに備えて文書全体の最初の一致を記録する。
            If Not first.HasValue Then
                first = (row, ranges(0).Start)
            End If
            ' カーソルより前の行は件数に含め、移動先の候補から外す。
            If target.HasValue OrElse row < cursor.Row Then
                Continue For
            End If

            ' カーソルのある行だけ開始位置を制限する。
            Dim offset = If(row = cursor.Row, cursor.ByteOffset, 0)
            For Each range In ranges
                If range.Start < offset Then Continue For
                target = (row, range.Start)
                Exit For
            Next
        Next

        ' カーソル以降に一致がなければ文書の先頭側に折り返す。
        target = If(target, first)
        If target.HasValue Then
            Dim location = target.Value
            target = CursorAtMatch(location.Row, location.ByteOffset)
        End If
        Return (count, target)
    End Function

    ''' <summary>現在位置から指定方向の一致へ移動するためのカーソル位置を返す。</summary>
    Public Function FindAdjacent(cursor As (Row As Integer, ByteOffset As Integer), backward As Boolean
                                 ) As (Row As Integer, ByteOffset As Integer)?
        Dim row = cursor.Row
        ' 一致が文字要素の途中から始まる場合があるため、順方向では次の文字境界から探す。
        Dim limit = If(backward, cursor.ByteOffset, Utf8Text.NextBoundary(document(row), cursor.ByteOffset))

        ' 折り返し後は出発行も再訪し、初回に除外した範囲を調べる。
        For visited = 0 To document.Count
            ' 逆方向へ移動する場合も、一致は開始位置順に取得する。
            Dim ranges = ScanLine(document(row))

            ' 途中の行では進行方向の端の一致を使い、初回だけカーソル位置で絞る。
            Dim index = If(backward, ranges.Length - 1, 0)
            If visited = 0 Then
                index = If(backward, Array.FindLastIndex(ranges, Function(range) range.Start < limit),
                           Array.FindIndex(ranges, Function(range) range.Start >= limit))
            End If
            If index >= 0 AndAlso index < ranges.Length Then
                Return CursorAtMatch(row, ranges(index).Start)
            End If

            ' 文書の端では反対側の行へ折り返す。
            row = If(backward,
                     If(row = 0, document.Count - 1, row - 1),
                     If(row = document.Count - 1, 0, row + 1))
        Next
        Return Nothing
    End Function

    ''' <summary>一致の開始位置を、カーソルが置ける文字要素の先頭へ補正する。</summary>
    ''' <param name="row">一致した行のゼロ始まりの行番号。</param>
    ''' <param name="offset">行内の一致開始位置の UTF-8 バイトオフセット。</param>
    ''' <returns>行番号と、文字要素の先頭の UTF-8 バイトオフセット。</returns>
    Private Function CursorAtMatch(row As Integer, offset As Integer) As (Row As Integer, ByteOffset As Integer)
        ' 一致開始位置を含む文字要素の先頭へ移動する。PreviousBoundary は指定位置を含まないため 1 を足す。
        Return (row, Utf8Text.PreviousBoundary(document(row), offset + 1))
    End Function

    ''' <summary>
    ''' 表示中の行（firstVisible から lastVisible まで）の前後 PrefetchMargin 行のハイライトを、バックグラウンドで計算して保持する。
    ''' 行の参照は UI スレッドで取り、ワーカーは変更されない配列と、変更されない pattern だけを読む。
    ''' 新しい呼び出しは未完了の計算を取り消す。
    ''' </summary>
    Public Sub Prefetch(firstVisible As Integer, lastVisible As Integer)
        ' 余白を含めた先読み範囲を文書内に収める。
        Dim firstRow = Math.Max(0, firstVisible - PrefetchMargin)
        Dim lastRow = Math.Min(document.Count - 1, lastVisible + PrefetchMargin)
        If firstRow > lastRow Then
            Return
        End If

        ' ワーカーに渡す行の配列を UI スレッドで集める。
        Dim window As New HashSet(Of Byte())()
        For row = firstRow To lastRow
            window.Add(CType(document(row), Byte()))
        Next

        ' キャッシュの整理と先読み要求の切り替えを同じロック内で行う。
        Dim missing As New List(Of Byte())()
        Dim token As CancellationToken
        SyncLock cacheLock
            ' 窓から外れた行の結果は捨てる。
            Dim stale = cache.Keys.Where(Function(line) Not window.Contains(line)).ToList()
            For Each line In stale
                cache.Remove(line)
            Next

            ' キャッシュに結果がない行だけを先読みする。
            For Each line In window
                If Not cache.ContainsKey(line) Then missing.Add(line)
            Next

            ' 前回の計算は、新しい窓の計算に置き換える。
            If prefetchCancel IsNot Nothing Then prefetchCancel.Cancel()
            prefetchCancel = Nothing
            If missing.Count = 0 Then Return

            Dim source As New CancellationTokenSource()
            prefetchCancel = source
            token = source.Token
        End SyncLock

        Task.Run(Sub() ScanInBackground(missing, token))
    End Sub

    ''' <summary>
    ''' バックグラウンドで各行のハイライトを計算し、取り消されていなければ結果を保存する。
    ''' document には触れない。読むのは変更されない配列と、変更されない pattern だけ。
    ''' </summary>
    Private Sub ScanInBackground(lines As List(Of Byte()), token As CancellationToken)
        For Each line In lines
            ' 取り消し済みの要求では次の行の計算を始めない。
            If token.IsCancellationRequested Then
                Return
            End If

            ' 計算中も UI スレッドがキャッシュを参照できるよう、ロックの外で処理する。
            Dim spans = ComputeCells(line)

            ' 計算中に要求が切り替わることがあるため、書き込む直前に再確認する。
            SyncLock cacheLock
                If token.IsCancellationRequested Then
                    Return
                End If
                cache(line) = spans
            End SyncLock
        Next
    End Sub

    ''' <summary>行のハイライトするセルの範囲を返す。先読みの結果があればそれを使い、なければ同期で計算する。</summary>
    Private Function CellsFor(line As IReadOnlyList(Of Byte)) As (Start As Integer, [End] As Integer)()
        ' キャッシュは行のバイト配列そのものをキーにする。
        Dim bytes = TryCast(line, Byte())
        If bytes IsNot Nothing Then
            ' バックグラウンドで更新される辞書の参照をロックで保護する。
            SyncLock cacheLock
                Dim cached As (Start As Integer, [End] As Integer)() = Nothing
                If cache.TryGetValue(bytes, cached) Then Return cached
            End SyncLock
        End If
        Return ComputeCells(line)
    End Function

    ''' <summary>行の一致から、ハイライトするセルの範囲（表示セル位置の組）を計算する。行の内容だけで決まる。</summary>
    Private Function ComputeCells(line As IReadOnlyList(Of Byte)) As (Start As Integer, [End] As Integer)()
        ' 一致がなければ表示セルへの変換を省く。
        Dim ranges = ScanLine(line)
        If ranges.Length = 0 Then
            Return Array.Empty(Of (Start As Integer, [End] As Integer))()
        End If

        ' 連続して強調される文字要素を1つのセル範囲にまとめる。
        Dim spans As New List(Of (Start As Integer, [End] As Integer))()
        Dim index = 0
        Dim cell = 0

        ' -1 は、まだ確定していない強調範囲がないことを表す。
        Dim start = -1

        ' 連続して強調される文字要素を1つのセル範囲にまとめる。
        For Each element In Utf8Text.Elements(line)
            ' 現在の文字要素より前で終わる一致を読み飛ばす。
            While index < ranges.Length AndAlso ranges(index).End <= element.Offset
                index += 1
            End While

            ' 一致が文字要素の一部に重なる場合も、その要素全体を強調する。
            Dim marked = index < ranges.Length AndAlso ranges(index).Start < element.EndOffset
            If marked Then
                If start < 0 Then start = cell
            ElseIf start >= 0 Then
                spans.Add((start, cell))
                start = -1
            End If
            If index = ranges.Length Then Exit For
            cell += Display.CellWidth(element.Scalar, cell)
        Next
        ' 強調範囲が行末まで続く場合は、最後のセル位置で閉じる。
        If start >= 0 Then spans.Add((start, cell))
        Return spans.ToArray()
    End Function

    ''' <summary>ゼロ始まりの行番号を受け取り、強調するセル範囲を返す。文書末尾より後ろの行は空。</summary>
    Public Function HighlightCells(row As Integer) As IEnumerable(Of (Start As Integer, [End] As Integer))
        If row >= document.Count Then Return Array.Empty(Of (Start As Integer, [End] As Integer))()
        Return CellsFor(document(row))
    End Function

    ''' <summary>指定行の一致を、重複する範囲も含めて開始位置順に取得する。</summary>
    ''' <param name="line">行末コードを除いた本文の UTF-8 バイト列。</param>
    ''' <returns>開始位置を含み、終了位置を含まない UTF-8 バイト範囲の配列。</returns>
    Private Function ScanLine(line As IReadOnlyList(Of Byte)) As (Start As Integer, [End] As Integer)()
        ' たとえば「aaa」から「aa」を検索すると、開始位置が 0 と 1 の両方の一致を返す。
        Return pattern.FindMatches(line, allowOverlap:=True).ToArray()
    End Function

End Class
