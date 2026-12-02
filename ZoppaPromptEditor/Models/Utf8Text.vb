Imports System.Globalization
Imports System.Runtime.CompilerServices
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' UTF-8 のバイト列上で、表示上の文字（書記素クラスタ）の境界や表示セル位置を計算する。
''' 位置はすべてバイトオフセットで表す。
''' </summary>
Friend Module Utf8Text

    ''' <summary>この長さ（バイト）以上の行だけ、文字境界のチェックポイントを作って検索を速くする。</summary>
    Private Const IndexThreshold As Integer = 1024

    ''' <summary>チェックポイントを置く間隔（バイト）。</summary>
    Private Const CheckpointInterval As Integer = 256

    ''' <summary>行の配列ごとのチェックポイント。行が編集されると配列が作り直されるため、古い記録は自動的に使われなくなる。</summary>
    Private ReadOnly checkpointCache As New ConditionalWeakTable(Of Byte(), Checkpoints)()

    ''' <summary>チェックポイントの先読みの取り消しに使う。</summary>
    Private ReadOnly prefetchLock As New Object()

    ''' <summary>前回の先読み要求を取り消すためのトークン。</summary>
    Private prefetchCancel As CancellationTokenSource

    ''' <summary>BOM を出力せず、不正なバイト列で例外を送出する厳格な UTF-8 エンコーディング。</summary>
    Public ReadOnly StrictUtf8 As New UTF8Encoding(False, True)

    ''' <summary><paramref name="offset"/> より前にある最後の文字境界を返す。境界がなければ 0。</summary>
    ''' <param name="bytes">UTF-8 のバイト列。</param>
    ''' <param name="offset">基準となるバイトオフセット。</param>
    ''' <returns>基準位置より前の文字境界のバイトオフセット。</returns>
    Public Function PreviousBoundary(bytes As IReadOnlyList(Of Byte), offset As Integer) As Integer
        ' 基準位置がチェックポイントと一致しても、その手前の文字を調べられる位置から走査する。
        Dim checkpoint = CheckpointBeforeOffset(bytes, offset, strict:=True)
        Dim previous = 0
        For Each element In Elements(bytes, checkpoint.Offset)
            If element.Offset >= offset Then Exit For
            previous = element.Offset
        Next
        Return previous
    End Function

    ''' <summary><paramref name="offset"/> より後にある最初の文字境界を返す。境界がなければバイト列の末尾。</summary>
    ''' <param name="bytes">UTF-8 のバイト列。</param>
    ''' <param name="offset">基準となるバイトオフセット。</param>
    ''' <returns>基準位置より後の文字境界のバイトオフセット。</returns>
    Public Function NextBoundary(bytes As IReadOnlyList(Of Byte), offset As Integer) As Integer
        Dim checkpoint = CheckpointBeforeOffset(bytes, offset, strict:=False)
        For Each element In Elements(bytes, checkpoint.Offset)
            If element.Offset > offset Then
                Return element.Offset
            End If
        Next
        Return bytes.Count
    End Function

    ''' <summary>バイトオフセットに対応する表示セル位置（先頭からの表示幅）を返す。</summary>
    ''' <param name="bytes">UTF-8 のバイト列。</param>
    ''' <param name="offset">バイトオフセット。</param>
    ''' <returns><paramref name="offset"/> より前の文字の表示幅の合計。</returns>
    Public Function CellAtOffset(bytes As IReadOnlyList(Of Byte), offset As Integer) As Integer
        Dim checkpoint = CheckpointBeforeOffset(bytes, offset, strict:=True)
        ' タブの幅は行頭からの列に依存するため、チェックポイントの累積セル位置を引き継ぐ。
        Dim cell = checkpoint.Cell
        For Each element In Elements(bytes, checkpoint.Offset)
            If element.Offset >= offset Then Exit For
            cell += Display.CellWidth(element.Scalar, cell)
        Next
        Return cell
    End Function

    ''' <summary>指定セルを占める文字要素の先頭バイトオフセットを返す。行末以降ならバイト列の末尾を返す。</summary>
    ''' <param name="bytes">UTF-8 のバイト列。</param>
    ''' <param name="targetCell">表示セル位置。</param>
    ''' <returns>その表示セル位置にある文字の先頭のバイトオフセット。</returns>
    Public Function OffsetAtCell(bytes As IReadOnlyList(Of Byte), targetCell As Integer) As Integer
        Dim checkpoint = CheckpointBeforeCell(bytes, targetCell)
        Dim cell = checkpoint.Cell
        For Each element In Elements(bytes, checkpoint.Offset)
            cell += Display.CellWidth(element.Scalar, cell)
            ' 文字の右端は範囲に含まない。たとえば全角文字の2セルはどちらも同じ先頭バイトを返す。
            If cell > targetCell Then
                Return element.Offset
            End If
        Next
        Return bytes.Count
    End Function

    ''' <summary>行の配列に対応するチェックポイントを返す。短い行や配列でない場合は Nothing。</summary>
    Private Function CheckpointsFor(bytes As IReadOnlyList(Of Byte)) As Checkpoints
        Dim array = TryCast(bytes, Byte())
        If array Is Nothing OrElse array.Length < IndexThreshold Then Return Nothing
        Return checkpointCache.GetValue(array, AddressOf BuildCheckpoints)
    End Function

    ''' <summary>
    ''' 指定オフセットより前（strict が True なら未満、False なら以下）にある最も近いチェックポイントを返す。
    ''' なければ行頭（0, 0）。
    ''' </summary>
    Private Function CheckpointBeforeOffset(bytes As IReadOnlyList(Of Byte), offset As Integer, strict As Boolean) As (Offset As Integer, Cell As Integer)
        Dim checkpoints = CheckpointsFor(bytes)
        If checkpoints Is Nothing Then Return (0, 0)
        Dim index = LastIndexWithin(checkpoints.Offsets, offset, strict)
        If index < 0 Then Return (0, 0)
        Return (checkpoints.Offsets(index), checkpoints.Cells(index))
    End Function

    ''' <summary>指定セル位置以下にある最も近いチェックポイントを返す。なければ行頭（0, 0）。</summary>
    Private Function CheckpointBeforeCell(bytes As IReadOnlyList(Of Byte), targetCell As Integer) As (Offset As Integer, Cell As Integer)
        Dim checkpoints = CheckpointsFor(bytes)
        If checkpoints Is Nothing Then Return (0, 0)
        Dim index = LastIndexWithin(checkpoints.Cells, targetCell, strict:=False)
        If index < 0 Then Return (0, 0)
        Return (checkpoints.Offsets(index), checkpoints.Cells(index))
    End Function

    ''' <summary>昇順（非減少）の値のうち、limit より小さい（strict）か以下（非 strict）の最後の添字を返す。なければ -1。</summary>
    Private Function LastIndexWithin(values As Integer(), limit As Integer, strict As Boolean) As Integer
        Dim low = 0
        Dim high = values.Length - 1
        Dim result = -1
        While low <= high
            Dim middle = (low + high) \ 2
            Dim within = If(strict, values(middle) < limit, values(middle) <= limit)
            If within Then
                result = middle
                low = middle + 1
            Else
                high = middle - 1
            End If
        End While
        Return result
    End Function

    ''' <summary>長い行を先頭から走査し、CheckpointInterval バイトごとに文字の先頭を記録する。</summary>
    Private Function BuildCheckpoints(bytes As Byte()) As Checkpoints
        Dim offsets As New List(Of Integer)()
        Dim cells As New List(Of Integer)()
        Dim cell = 0
        Dim nextMark = 0
        For Each element In Elements(bytes)
            ' 間隔の目安を越えた最初の文字境界を選ぶため、結合文字の途中から走査を再開することはない。
            If element.Offset >= nextMark Then
                offsets.Add(element.Offset)
                cells.Add(cell)
                nextMark = element.Offset + CheckpointInterval
            End If

            ' 文字の表示幅を累積する。結合文字は基底文字にまとめるため、セル位置は増えない。
            cell += Display.CellWidth(element.Scalar, cell)
        Next
        Return New Checkpoints(offsets.ToArray(), cells.ToArray())
    End Function

    ''' <summary>
    ''' 指定した行の内容（配列）について、長い行のチェックポイントをバックグラウンドで作って保持する。
    ''' 配列は変更されないため、ワーカーは UI スレッドの状態に触れない。新しい呼び出しは未完了の作成を取り消す。
    ''' </summary>
    Friend Sub PrefetchCheckpoints(lines As IEnumerable(Of Byte()))
        Dim missing As New List(Of Byte())()

        ' 未登録の長い行だけを先読みの対象にする。
        For Each line In lines
            If line.Length < IndexThreshold Then Continue For
            Dim unused As Checkpoints = Nothing
            If Not checkpointCache.TryGetValue(line, unused) Then missing.Add(line)
        Next

        ' 先読み要求の切り替えをロックで保護する。
        Dim token As CancellationToken
        SyncLock prefetchLock
            ' 以前の要求が残っていれば取り消す。
            If prefetchCancel IsNot Nothing Then prefetchCancel.Cancel()

            ' 新しい対象がなければ、取り消しだけで終える。
            prefetchCancel = Nothing
            If missing.Count = 0 Then Return

            ' 次の要求から取り消せるよう、トークンの発行元を保持する。
            Dim source As New CancellationTokenSource()
            prefetchCancel = source
            token = source.Token
        End SyncLock

        ' 対象の行配列を確定してからバックグラウンドで走査する。
        Task.Run(Sub() BuildInBackground(missing, token))
    End Sub

    ''' <summary>バックグラウンドで長い行のチェックポイントを作成する。</summary>
    ''' <param name="lines">対象の行配列のリスト。</param>
    ''' <param name="token">キャンセルトークン。</param>
    Private Sub BuildInBackground(lines As List(Of Byte()), token As CancellationToken)
        For Each line In lines
            ' キャンセルは行の切り替え時に確認する。作成中の行の走査は最後まで行う。
            If token.IsCancellationRequested Then Return
            checkpointCache.GetValue(line, AddressOf BuildCheckpoints)
        Next
    End Sub

    ''' <summary>UTF-8 のバイト列を表示上の文字単位で列挙する。結合文字は直前の基底文字にまとめる。</summary>
    ''' <param name="bytes">UTF-8 のバイト列。</param>
    ''' <returns>
    ''' 各文字の開始オフセット（Offset）、先頭のコードポイント（Scalar）、
    ''' 終了オフセット（EndOffset、結合文字を含む）の組。
    ''' </returns>
    Friend Iterator Function Elements(bytes As IReadOnlyList(Of Byte), Optional startOffset As Integer = 0) As IEnumerable(Of (Offset As Integer, Scalar As Integer, EndOffset As Integer))
        Dim position = startOffset
        While position < bytes.Count
            Dim start = position
            Dim scalar = ReadScalar(bytes, position)

            ' 次の位置が非 ASCII のときだけ、後続の結合文字を調べる。
            If position < bytes.Count AndAlso bytes(position) >= &H80 Then
                ' .NET Framework の StringInfo と同じ区切り方にする。基底文字は後続の結合文字とまとめる。
                Dim category = GetCategory(scalar)
                If Not IsCombining(category) AndAlso category <> UnicodeCategory.Control AndAlso
                    category <> UnicodeCategory.Format AndAlso category <> UnicodeCategory.OtherNotAssigned Then
                    ' 基底文字の後に続く結合文字を順に取り込み、position を最後の結合文字の終端まで進める。
                    Dim nextPosition = position
                    While nextPosition < bytes.Count AndAlso bytes(nextPosition) >= &H80
                        Dim nextScalar = ReadScalar(bytes, nextPosition)
                        If Not IsCombining(GetCategory(nextScalar)) Then Exit While
                        position = nextPosition
                    End While
                End If
            End If
            ' 基底文字とそれに続く結合文字を1つの文字として返す。
            Yield (start, scalar, position)
        End While
    End Function

    ''' <summary>指定位置の UTF-8 シーケンスを1つのコードポイントとして読み取り、位置を次の文字へ進める。</summary>
    ''' <param name="bytes">UTF-8 のバイト列。</param>
    ''' <param name="position">読み取り開始位置。読み取り後に次の位置へ進む。</param>
    ''' <returns>読み取ったコードポイント。</returns>
    Private Function ReadScalar(bytes As IReadOnlyList(Of Byte), ByRef position As Integer) As Integer
        ' ファイル入力と挿入テキストは、バッファに入る前に検証済みである。
        Dim first As Integer = bytes(position)
        position += 1
        If first < &H80 Then
            Return first
        End If

        ' 先頭バイトから後続バイトの数を求める（2バイト形式は1、3バイト形式は2、4バイト形式は3）。
        Dim continuationCount = If(first < &HE0, 1, If(first < &HF0, 2, 3))

        ' 先頭バイトの下位ビットを取り出し、後続バイトの下位6ビットを順に連結してコードポイントを組み立てる。
        Dim scalar = first And (&H7F >> (continuationCount + 1))
        For index = 1 To continuationCount
            scalar = (scalar << 6) Or (bytes(position) And &H3F)
            position += 1
        Next
        Return scalar
    End Function

    ''' <summary>コードポイントの Unicode 一般カテゴリを返す（BMP 外の文字にも対応）。</summary>
    ''' <param name="scalar">コードポイント。</param>
    ''' <returns>Unicode 一般カテゴリ。</returns>
    Private Function GetCategory(scalar As Integer) As UnicodeCategory
        If scalar <= &HFFFF Then
            Return CharUnicodeInfo.GetUnicodeCategory(ChrW(scalar))
        End If
        Return CharUnicodeInfo.GetUnicodeCategory(Char.ConvertFromUtf32(scalar), 0)
    End Function

    ''' <summary>結合文字（結合記号、間隔結合記号、囲み記号）かどうかを判定する。</summary>
    ''' <param name="category">Unicode 一般カテゴリ。</param>
    ''' <returns>結合文字なら True。</returns>
    Private Function IsCombining(category As UnicodeCategory) As Boolean
        Return category = UnicodeCategory.NonSpacingMark OrElse
               category = UnicodeCategory.SpacingCombiningMark OrElse
               category = UnicodeCategory.EnclosingMark
    End Function


    ''' <summary>長い行の文字境界を間引いて記録したもの。Offsets は昇順、Cells は非減少（セル位置）。</summary>
    Private NotInheritable Class Checkpoints
        Public ReadOnly Offsets As Integer()
        Public ReadOnly Cells As Integer()

        Public Sub New(offsets As Integer(), cells As Integer())
            Me.Offsets = offsets
            Me.Cells = cells
        End Sub
    End Class

End Module
