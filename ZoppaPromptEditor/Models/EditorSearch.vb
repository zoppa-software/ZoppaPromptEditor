Imports System.Threading
Imports System.Threading.Tasks

Friend NotInheritable Class EditorSearch
    ''' <summary>
    ''' 表示中の行の前後、この行数ぶんのハイライトをバックグラウンドで先読みする。
    ''' </summary>
    Friend Const PrefetchMargin As Integer = 40

    Private ReadOnly document As Document
    Private ReadOnly pattern As Utf8Pattern

    ' 行の内容（byte[]）の参照をキーに、ハイライトするセルの範囲を保持する。
    ' 行が編集されると配列が作り直されるため、古い結果は一致しなくなる。
    ' 参照比較のため、Dictionary は既定の比較子（Array は参照で比較される）で使う。
    Private ReadOnly cacheLock As New Object()
    Private ReadOnly cache As New Dictionary(Of IReadOnlyList(Of Byte), (Start As Integer, [End] As Integer)())()
    Private prefetchCancel As CancellationTokenSource

    Public Sub New(document As Document, query As String)
        Me.document = document
        pattern = New Utf8Pattern(query)
    End Sub

    Public Function Find(cursor As (Row As Integer, ByteOffset As Integer)) As (
        Count As Long, Target As (Row As Integer, ByteOffset As Integer)?)
        Dim count As Long
        Dim first As (Row As Integer, ByteOffset As Integer)? = Nothing
        Dim target As (Row As Integer, ByteOffset As Integer)? = Nothing
        For row = 0 To document.Count - 1
            Dim ranges = ScanLine(document(row))
            count += ranges.Length
            If ranges.Length = 0 Then Continue For
            If Not first.HasValue Then first = (row, ranges(0).Start)
            If target.HasValue OrElse row < cursor.Row Then Continue For
            Dim offset = If(row = cursor.Row, cursor.ByteOffset, 0)
            For Each range In ranges
                If range.Start < offset Then Continue For
                target = (row, range.Start)
                Exit For
            Next
        Next

        target = If(target, first)
        If target.HasValue Then
            Dim location = target.Value
            target = CursorAtMatch(location.Row, location.ByteOffset)
        End If
        Return (count, target)
    End Function

    Public Function FindAdjacent(cursor As (Row As Integer, ByteOffset As Integer), backward As Boolean
                                 ) As (Row As Integer, ByteOffset As Integer)?
        Dim row = cursor.Row
        ' A match can begin inside a text element. Skip that whole element when moving forward.
        Dim limit = If(backward, cursor.ByteOffset, Utf8Text.NextBoundary(document(row), cursor.ByteOffset))
        For visited = 0 To document.Count
            Dim ranges = ScanLine(document(row))
            Dim index = If(backward, ranges.Length - 1, 0)
            If visited = 0 Then
                index = If(backward, Array.FindLastIndex(ranges, Function(range) range.Start < limit),
                           Array.FindIndex(ranges, Function(range) range.Start >= limit))
            End If
            If index >= 0 AndAlso index < ranges.Length Then Return CursorAtMatch(row, ranges(index).Start)

            row = If(backward, If(row = 0, document.Count - 1, row - 1), If(row = document.Count - 1, 0, row + 1))
        Next
        Return Nothing
    End Function

    Private Function CursorAtMatch(row As Integer, offset As Integer) As (Row As Integer, ByteOffset As Integer)
        Return (row, Utf8Text.PreviousBoundary(document(row), offset + 1))
    End Function

    ''' <summary>
    ''' 表示中の行（firstVisible から lastVisible まで）の前後 PrefetchMargin 行のハイライトを、バックグラウンドで計算して保持する。
    ''' 行の参照は UI スレッドで取り、ワーカーは変更されない配列と、変更されない pattern だけを読む。
    ''' 新しい呼び出しは未完了の計算を取り消す。
    ''' </summary>
    Public Sub Prefetch(firstVisible As Integer, lastVisible As Integer)
        Dim firstRow = Math.Max(0, firstVisible - PrefetchMargin)
        Dim lastRow = Math.Min(document.Count - 1, lastVisible + PrefetchMargin)
        If firstRow > lastRow Then Return

        Dim window As New HashSet(Of IReadOnlyList(Of Byte))()
        For row = firstRow To lastRow
            window.Add(document(row))
        Next

        Dim missing As New List(Of IReadOnlyList(Of Byte))()
        Dim token As CancellationToken
        SyncLock cacheLock
            ' 窓から外れた行の結果は捨てる。
            Dim stale = cache.Keys.Where(Function(line) Not window.Contains(line)).ToList()
            For Each line In stale
                cache.Remove(line)
            Next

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
    Private Sub ScanInBackground(lines As List(Of IReadOnlyList(Of Byte)), token As CancellationToken)
        For Each line In lines
            If token.IsCancellationRequested Then Return
            Dim spans = ComputeCells(line)
            SyncLock cacheLock
                If token.IsCancellationRequested Then Return
                cache(line) = spans
            End SyncLock
        Next
    End Sub

    ''' <summary>
    ''' 行のハイライトするセルの範囲を返す。先読みの結果があればそれを使い、なければ同期で計算する。
    ''' </summary>
    Private Function CellsFor(line As IReadOnlyList(Of Byte)) As (Start As Integer, [End] As Integer)()
        SyncLock cacheLock
            Dim cached As (Start As Integer, [End] As Integer)()
            If cache.TryGetValue(line, cached) Then Return cached
        End SyncLock
        Return ComputeCells(line)
    End Function

    ''' <summary>
    ''' 行の一致から、ハイライトするセルの範囲（表示セル位置の組）を計算する。行の内容だけで決まる。
    ''' </summary>
    Private Function ComputeCells(line As IReadOnlyList(Of Byte)) As (Start As Integer, [End] As Integer)()
        Dim ranges = ScanLine(line)
        If ranges.Length = 0 Then Return Array.Empty(Of (Start As Integer, [End] As Integer))()

        Dim spans As New List(Of (Start As Integer, [End] As Integer))()
        Dim index = 0
        Dim cell = 0
        Dim start = -1
        For Each element In Utf8Text.Elements(line)
            While index < ranges.Length AndAlso ranges(index).End <= element.Offset
                index += 1
            End While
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
        If start >= 0 Then spans.Add((start, cell))
        Return spans.ToArray()
    End Function

    ''' <summary>
    ''' 指定した行のハイライトするセルの範囲を返す。範囲外の行は空。
    ''' </summary>
    Public Function HighlightCells(row As Integer) As IEnumerable(Of (Start As Integer, [End] As Integer))
        If row >= document.Count Then Return Array.Empty(Of (Start As Integer, [End] As Integer))()
        Return CellsFor(document(row))
    End Function

    ''' <summary>
    ''' 行の一致を重ならないものとして数える。置換（Document.ReplaceAll）と同じ件数になるようにする。
    ''' </summary>
    Private Function ScanLine(line As IReadOnlyList(Of Byte)) As (Start As Integer, [End] As Integer)()
        Return pattern.FindMatches(line, allowOverlap:=False).ToArray()
    End Function
End Class
