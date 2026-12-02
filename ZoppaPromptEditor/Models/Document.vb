Imports System.Configuration
Imports System.Globalization
Imports System.IO
Imports System.Text

Friend NotInheritable Class Document
    ''' <summary>
    ''' Undo 履歴の既定の最大件数。App.config の UndoLimit で変更できる。
    ''' </summary>
    Private Const FallbackUndoLimit As Integer = 1000

    ''' <summary>
    ''' ファイルを読み込むときの 1 回あたりの読み取りサイズ（バイト）。
    ''' </summary>
    Private Const ReadChunkSize As Integer = 64 * 1024

    ''' <summary>
    ''' 保存時のファイル書き込みバッファのサイズ（バイト）。
    ''' </summary>
    Private Const WriteBufferSize As Integer = 64 * 1024

    Private Shared ReadOnly DefaultUndoLimit As Integer = LoadDefaultUndoLimit()

    Private Shared ReadOnly BomEncodings As Encoding() = {
        New UTF32Encoding(False, True, True),
        New UTF32Encoding(True, True, True),
        New UTF8Encoding(True, True),
        New UnicodeEncoding(False, True, True),
        New UnicodeEncoding(True, True, True)
    }

    ' 改行コードは全行で共有する（行ごとに配列を確保しない）。
    Private Shared ReadOnly CrEnding As Byte() = {13}
    Private Shared ReadOnly LfEnding As Byte() = {10}
    Private Shared ReadOnly CrLfEnding As Byte() = {13, 10}

    Private ReadOnly lines As New List(Of (Content As Byte(), Ending As Byte()))
    Private fileEncoding As Encoding
    Private preamble As Byte()
    Private ReadOnly lineBreak As Byte()
    Private filePath As String
    Private revision As Long
    Private lastRevision As Long
    Private savedRevision As Long
    ' 末尾が最新。上限を超えると先頭（最も古い履歴）から捨てる。
    Private ReadOnly undoStack As New LinkedList(Of Edit)
    Private ReadOnly redoStack As New Stack(Of Edit)
    Private pendingEdit As Edit
    Private maxUndoCount As Integer = DefaultUndoLimit

    Private Structure LineChange
        Public Row As Integer
        Public Before As (Content As Byte(), Ending As Byte())()
        Public After As (Content As Byte(), Ending As Byte())()
    End Structure

    Private NotInheritable Class Edit
        Public ReadOnly Changes As New List(Of LineChange)
        Public Mergeable As Boolean
        Public BeforeRevision As Long
        Public AfterRevision As Long
        Public BeforeCursor As (Row As Integer, ByteOffset As Integer)
        Public AfterCursor As (Row As Integer, ByteOffset As Integer)
    End Class

    Private Sub New(path As String, source As Stream, filePreamble As Byte(), encoding As Encoding)
        filePath = path
        fileEncoding = encoding
        preamble = filePreamble
        ReadLines(source, encoding, New LineSplitter(lines))
        ' 最初の改行コードを行区切りに使う。改行が無ければ環境の改行コードを使う。
        lineBreak = If(lines.Count > 1, lines(0).Ending, Utf8Text.StrictUtf8.GetBytes(Environment.NewLine))
    End Sub

    ''' <summary>
    ''' ストリームを固定長のチャンクで読み、UTF-8 のバイト列にしてから行に分割する。
    ''' ファイル全体のバイト列を保持しないため、読み込み中のピークメモリを抑える。
    ''' </summary>
    Private Shared Sub ReadLines(source As Stream, encoding As Encoding, splitter As LineSplitter)
        Dim raw(ReadChunkSize - 1) As Byte
        Dim utf8Source = encoding.CodePage = Utf8Text.StrictUtf8.CodePage
        Dim decoder = encoding.GetDecoder()
        Dim encoder = Utf8Text.StrictUtf8.GetEncoder()
        Dim chars As Char() = Nothing
        Dim utf8Chunk As Byte() = Nothing
        If Not utf8Source Then
            chars = New Char(encoding.GetMaxCharCount(ReadChunkSize) - 1) {}
            utf8Chunk = New Byte(Utf8Text.StrictUtf8.GetMaxByteCount(chars.Length) - 1) {}
        End If

        While True
            Dim read = source.Read(raw, 0, raw.Length)
            If read = 0 Then Exit While
            If utf8Source Then
                splitter.Feed(raw, read)
            Else
                Dim charCount = decoder.GetChars(raw, 0, read, chars, 0, False)
                Dim byteCount = encoder.GetBytes(chars, 0, charCount, utf8Chunk, 0, False)
                splitter.Feed(utf8Chunk, byteCount)
            End If
        End While

        ' 末尾に残っている不完全な文字を変換する（UTF-8 の検証は行単位で行う）。
        If Not utf8Source Then
            Dim charCount = decoder.GetChars(raw, 0, 0, chars, 0, True)
            Dim byteCount = encoder.GetBytes(chars, 0, charCount, utf8Chunk, 0, True)
            splitter.Feed(utf8Chunk, byteCount)
        End If
        splitter.Finish()
    End Sub

    ''' <summary>
    ''' UTF-8 のバイト列をチャンクごとに受け取り、改行で行に分割して lines へ追加する。
    ''' CR が次のチャンクの先頭にある LF と対になる場合に備え、チャンク末尾の CR は次の入力まで保留する。
    ''' </summary>
    Private NotInheritable Class LineSplitter
        Private ReadOnly lines As List(Of (Content As Byte(), Ending As Byte()))
        Private ReadOnly pendingBytes As New MemoryStream()
        Private deferredCr As Boolean

        Public Sub New(lines As List(Of (Content As Byte(), Ending As Byte())))
            Me.lines = lines
        End Sub

        Public Sub Feed(buffer As Byte(), count As Integer)
            Dim start = 0
            If deferredCr AndAlso count > 0 Then
                deferredCr = False
                If buffer(0) = 10 Then
                    Emit(CrLfEnding)
                    start = 1
                Else
                    Emit(CrEnding)
                End If
            End If

            Dim lineStart = start
            Dim index = start
            While index < count
                Dim current = buffer(index)
                If current = 10 Then
                    AppendPartial(buffer, lineStart, index - lineStart)
                    Emit(LfEnding)
                    index += 1
                    lineStart = index
                ElseIf current = 13 Then
                    AppendPartial(buffer, lineStart, index - lineStart)
                    index += 1
                    If index < count Then
                        If buffer(index) = 10 Then
                            Emit(CrLfEnding)
                            index += 1
                        Else
                            Emit(CrEnding)
                        End If
                    Else
                        deferredCr = True
                    End If
                    lineStart = index
                Else
                    index += 1
                End If
            End While
            AppendPartial(buffer, lineStart, count - lineStart)
        End Sub

        Public Sub Finish()
            If deferredCr Then
                deferredCr = False
                Emit(CrEnding)
            End If
            lines.Add((TakeContent(), Array.Empty(Of Byte)()))
        End Sub

        Private Sub AppendPartial(buffer As Byte(), offset As Integer, length As Integer)
            If length > 0 Then pendingBytes.Write(buffer, offset, length)
        End Sub

        Private Sub Emit(ending As Byte())
            lines.Add((TakeContent(), ending))
        End Sub

        Private Function TakeContent() As Byte()
            If pendingBytes.Length = 0 Then Return Array.Empty(Of Byte)()
            Dim content = pendingBytes.ToArray()
            pendingBytes.SetLength(0)
            ' 行の内容は改行（ASCII）で切られているので、行単位で UTF-8 として検証できる。不正なら例外。
            Utf8Text.StrictUtf8.GetCharCount(content)
            Return content
        End Function
    End Class

    Public ReadOnly Property Path As String
        Get
            Return filePath
        End Get
    End Property

    Public ReadOnly Property Dirty As Boolean
        Get
            Return revision <> savedRevision
        End Get
    End Property

    Public ReadOnly Property EncodingName As String
        Get
            Return fileEncoding.WebName
        End Get
    End Property

    Public ReadOnly Property Count As Integer
        Get
            Return lines.Count
        End Get
    End Property

    Default Public ReadOnly Property Item(row As Integer) As IReadOnlyList(Of Byte)
        Get
            Return lines(row).Content
        End Get
    End Property

    Public Function GetDisplayText(row As Integer) As String
        Return Utf8Text.StrictUtf8.GetString(lines(row).Content)
    End Function

    Public Shared Function Open(path As String,
                                Optional encoding As Encoding = Nothing,
                                Optional allowNew As Boolean = True) As Document
        '
        Dim noPreamble = Array.Empty(Of Byte)()
        If path Is Nothing Then
            Return New Document(Nothing, Stream.Null, noPreamble, Utf8Text.StrictUtf8)
        End If

        path = IO.Path.GetFullPath(path)
        Dim input As FileStream
        Try
            input = New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan)
        Catch ex As FileNotFoundException When allowNew
            Dim newEncoding = If(encoding, Utf8Text.StrictUtf8)
            Return New Document(path, Stream.Null, newEncoding.GetPreamble(), newEncoding)
        End Try

        Using input
            Dim head = ReadHead(input)
            For Each candidate In BomEncodings
                Dim signature = candidate.GetPreamble()
                If head.Take(signature.Length).SequenceEqual(signature) Then
                    If encoding IsNot Nothing AndAlso candidate.CodePage <> encoding.CodePage Then
                        Throw New InvalidDataException(
                            EditorResources.FormatText(EditorMessage.OpenBomMismatch, encoding.WebName, candidate.WebName))
                    End If
                    input.Position = signature.Length
                    Return New Document(path, input, signature, If(encoding, candidate))
                End If
            Next
            input.Position = 0
            Return New Document(path, input, noPreamble, If(encoding, Utf8Text.StrictUtf8))
        End Using
    End Function

    ''' <summary>
    ''' 先頭の最大 4 バイトを読む。BOM の判定に使う。
    ''' </summary>
    Private Shared Function ReadHead(stream As Stream) As Byte()
        Dim head(3) As Byte
        Dim count = 0
        While count < head.Length
            Dim read = stream.Read(head, count, head.Length - count)
            If read = 0 Then Exit While
            count += read
        End While
        Return head.Take(count).ToArray()
    End Function

    Public Function Insert(row As Integer, column As Integer, value As String) As Integer
        Dim added = Utf8Text.StrictUtf8.GetBytes(value)
        Dim line = lines(row)
        ValidateOffset(line.Content, column)
        ReplaceLines(row, 1, {(ReplaceRange(line.Content, column, column, added), line.Ending)})
        Return added.Length
    End Function

    Public Sub Split(row As Integer, column As Integer)
        Dim line = lines(row)
        ValidateOffset(line.Content, column)
        ReplaceLines(row, 1, {
            (CopyRange(line.Content, 0, column), lineBreak),
            (CopyRange(line.Content, column, line.Content.Length - column), line.Ending)
        })
    End Sub

    Public Function InsertLines(row As Integer, offset As Integer, parts As Byte()()) As (Row As Integer, ByteOffset As Integer)
        Dim line = lines(row)
        ValidateOffset(line.Content, offset)
        If parts.Length = 1 Then
            ReplaceLines(row, 1, {(ReplaceRange(line.Content, offset, offset, parts(0)), line.Ending)})
            Return (row, offset + parts(0).Length)
        End If

        Dim last = parts.Length - 1
        Dim following(last) As (Content As Byte(), Ending As Byte())
        following(0) = (ReplaceRange(line.Content, offset, line.Content.Length, parts(0)), lineBreak)
        For index = 1 To last - 1
            following(index) = (parts(index), lineBreak)
        Next
        following(last) = (ReplaceRange(line.Content, 0, offset, parts(last)), line.Ending)
        ReplaceLines(row, 1, following)
        Return (row + last, parts(last).Length)
    End Function

    Public Sub Remove(row As Integer, start As Integer, endIndex As Integer)
        Dim line = lines(row)
        ValidateOffset(line.Content, start)
        ValidateOffset(line.Content, endIndex)
        If endIndex < start Then Throw New ArgumentOutOfRangeException(NameOf(endIndex))
        ReplaceLines(row, 1, {(ReplaceRange(line.Content, start, endIndex, Array.Empty(Of Byte)()), line.Ending)})
    End Sub

    Public Sub Join(row As Integer)
        Dim nextLine = lines(row + 1)
        Dim content = lines(row).Content
        ReplaceLines(row, 2, {(ReplaceRange(content, content.Length, content.Length, nextLine.Content), nextLine.Ending)})
    End Sub

    Public Sub Remove(startRow As Integer, startOffset As Integer, endRow As Integer, endOffset As Integer)
        If startRow = endRow Then
            Remove(startRow, startOffset, endOffset)
            Return
        End If
        If endRow < startRow Then Throw New ArgumentOutOfRangeException(NameOf(endRow))

        Dim first = lines(startRow).Content
        Dim last = lines(endRow)
        ValidateOffset(first, startOffset)
        ValidateOffset(last.Content, endOffset)
        Dim tail = CopyRange(last.Content, endOffset, last.Content.Length - endOffset)
        ReplaceLines(startRow, endRow - startRow + 1, {(ReplaceRange(first, startOffset, first.Length, tail), last.Ending)})
    End Sub

    Public Function GetRangeText(startRow As Integer, startOffset As Integer, endRow As Integer, endOffset As Integer) As String
        Dim text As New StringBuilder()
        For row = startRow To endRow
            Dim line = lines(row)
            Dim start = If(row = startRow, startOffset, 0)
            Dim finish = If(row = endRow, endOffset, line.Content.Length)
            text.Append(Utf8Text.StrictUtf8.GetString(line.Content, start, finish - start))
            If row < endRow Then text.Append(Utf8Text.StrictUtf8.GetString(line.Ending))
        Next
        Return text.ToString()
    End Function

    Public Function ReplaceAll(source As String, replacement As String) As (
        Count As Long, FirstChange As (Row As Integer, ByteOffset As Integer)?)
        Dim search As New Utf8Pattern(source)
        Dim added = Utf8Text.StrictUtf8.GetBytes(replacement)
        Dim unchanged = String.Equals(source, replacement, StringComparison.Ordinal)
        Dim updatedLines As New List(Of (Row As Integer, Content As Byte()))
        Dim firstChange As (Row As Integer, ByteOffset As Integer)? = Nothing
        Dim count As Long

        For row = 0 To lines.Count - 1
            Dim content = lines(row).Content
            Dim ranges = search.FindMatches(content, allowOverlap:=False).ToArray()
            count += ranges.Length
            If ranges.Length = 0 OrElse unchanged Then Continue For

            Dim sourceLength = ranges(0).End - ranges(0).Start
            Dim result(content.Length + ranges.Length * (added.Length - sourceLength) - 1) As Byte
            Dim readOffset = 0
            Dim writeOffset = 0
            For Each range In ranges
                Dim prefixLength = range.Start - readOffset
                Buffer.BlockCopy(content, readOffset, result, writeOffset, prefixLength)
                writeOffset += prefixLength
                Buffer.BlockCopy(added, 0, result, writeOffset, added.Length)
                writeOffset += added.Length
                readOffset = range.End
            Next
            Buffer.BlockCopy(content, readOffset, result, writeOffset, content.Length - readOffset)
            updatedLines.Add((row, result))
            If Not firstChange.HasValue Then firstChange = (row, ranges(0).Start)
        Next

        For Each updated In updatedLines
            ReplaceLines(updated.Row, 1, {(updated.Content, lines(updated.Row).Ending)})
        Next
        Return (count, firstChange)
    End Function

    Public Sub Save(path As String, Optional encoding As Encoding = Nothing)
        path = IO.Path.GetFullPath(path)
        Dim targetEncoding = If(encoding, fileEncoding)
        Dim targetPreamble = If(encoding Is Nothing, preamble, targetEncoding.GetPreamble())
        Dim temporaryPath = IO.Path.Combine(IO.Path.GetDirectoryName(path), $".zoppa-{Guid.NewGuid():N}.tmp")
        Dim stream As New FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read, WriteBufferSize)
        Try
            Using activeStream As FileStream = stream
                activeStream.Write(targetPreamble, 0, targetPreamble.Length)
                Dim encoder As New LineEncoder(activeStream, targetEncoding)
                For Each line In lines
                    encoder.Write(line.Content)
                    encoder.Write(line.Ending)
                Next
                encoder.Flush()
            End Using
            If File.Exists(path) Then
                File.Replace(temporaryPath, path, Nothing)
            Else
                File.Move(temporaryPath, path)
            End If
        Finally
            File.Delete(temporaryPath)
        End Try
        filePath = path
        fileEncoding = targetEncoding
        preamble = targetPreamble
        savedRevision = revision
    End Sub

    ''' <summary>
    ''' 編集を開始する。mergeable が True の編集は、直前の編集と同じ行への 1 行内変更であれば履歴に結合される。
    ''' </summary>
    Public Sub BeginEdit(cursor As (Row As Integer, ByteOffset As Integer), Optional mergeable As Boolean = False)
        pendingEdit = New Edit With {.BeforeRevision = revision, .BeforeCursor = cursor, .Mergeable = mergeable}
    End Sub

    Public Function EndEdit(cursor As (Row As Integer, ByteOffset As Integer)) As Boolean
        Dim entry = pendingEdit
        pendingEdit = Nothing
        If entry.Changes.Count = 0 Then Return False

        entry.AfterRevision = revision
        entry.AfterCursor = cursor
        redoStack.Clear()
        If Not TryMergeIntoLast(entry) Then PushUndo(entry)
        Return True
    End Function

    ''' <summary>
    ''' Undo 履歴の最大件数。超えた場合は最も古い履歴から捨てる。1 以上でなければならない。
    ''' </summary>
    Public Property UndoLimit As Integer
        Get
            Return maxUndoCount
        End Get
        Set(value As Integer)
            If value < 1 Then Throw New ArgumentOutOfRangeException(NameOf(value))
            maxUndoCount = value
            TrimUndoHistory()
        End Set
    End Property

    ''' <summary>
    ''' 直前の編集を結合対象から外す。以降の編集は直前の編集と結合されず、別の履歴になる。
    ''' </summary>
    Public Sub BreakMerge()
        If undoStack.Count > 0 Then undoStack.Last.Value.Mergeable = False
    End Sub

    Private Sub PushUndo(entry As Edit)
        undoStack.AddLast(entry)
        TrimUndoHistory()
    End Sub

    Private Sub TrimUndoHistory()
        While undoStack.Count > maxUndoCount
            undoStack.RemoveFirst()
        End While
    End Sub

    Private Shared Function LoadDefaultUndoLimit() As Integer
        Try
            Dim configured As Integer
            If Integer.TryParse(ConfigurationManager.AppSettings("UndoLimit"), NumberStyles.Integer,
                                CultureInfo.InvariantCulture, configured) AndAlso configured >= 1 Then
                Return configured
            End If
        Catch ex As ConfigurationErrorsException
            ' 設定ファイルを読めない場合は既定値を使う。
        End Try
        Return FallbackUndoLimit
    End Function

    ''' <summary>
    ''' 直前の履歴と同じ行の 1 行内変更が連続している場合に、その履歴へ編集を結合する。
    ''' 結合後は、最初の編集前の行内容と最後の編集後の行内容だけを保持する。
    ''' </summary>
    Private Function TryMergeIntoLast(entry As Edit) As Boolean
        If Not entry.Mergeable OrElse undoStack.Count = 0 Then Return False

        Dim previous = undoStack.Last.Value
        If Not previous.Mergeable OrElse previous.AfterRevision <> entry.BeforeRevision Then Return False
        If previous.Changes.Count <> 1 OrElse entry.Changes.Count <> 1 Then Return False

        Dim first = previous.Changes(0)
        Dim last = entry.Changes(0)
        If first.Row <> last.Row OrElse
            first.Before.Length <> 1 OrElse first.After.Length <> 1 OrElse
            last.Before.Length <> 1 OrElse last.After.Length <> 1 Then
            Return False
        End If

        previous.Changes(0) = New LineChange With {
            .Row = first.Row, .Before = first.Before, .After = last.After
        }
        previous.AfterRevision = entry.AfterRevision
        previous.AfterCursor = entry.AfterCursor
        Return True
    End Function

    Public Function Undo() As (Row As Integer, ByteOffset As Integer)?
        If undoStack.Count = 0 Then Return Nothing

        Dim entry = undoStack.Last.Value
        undoStack.RemoveLast()
        For index = entry.Changes.Count - 1 To 0 Step -1
            Dim change = entry.Changes(index)
            ApplyLines(change.Row, change.After.Length, change.Before)
        Next
        revision = entry.BeforeRevision
        redoStack.Push(entry)
        Return entry.BeforeCursor
    End Function

    Public Function Redo() As (Row As Integer, ByteOffset As Integer)?
        If redoStack.Count = 0 Then Return Nothing

        Dim entry = redoStack.Pop()
        For Each change In entry.Changes
            ApplyLines(change.Row, change.Before.Length, change.After)
        Next
        revision = entry.AfterRevision
        PushUndo(entry)
        Return entry.AfterCursor
    End Function

    Private Sub ReplaceLines(row As Integer, count As Integer, replacement As (Content As Byte(), Ending As Byte())())
        If pendingEdit IsNot Nothing Then
            ' Edits replace the byte arrays, so history can reuse the original line data.
            pendingEdit.Changes.Add(New LineChange With {
                .Row = row, .Before = lines.GetRange(row, count).ToArray(), .After = replacement
            })
        Else
            undoStack.Clear()
            redoStack.Clear()
        End If
        ApplyLines(row, count, replacement)
        lastRevision += 1
        revision = lastRevision
    End Sub

    Private Sub ApplyLines(row As Integer, count As Integer, replacement As (Content As Byte(), Ending As Byte())())
        If count = 1 AndAlso replacement.Length = 1 Then
            lines(row) = replacement(0)
        Else
            lines.RemoveRange(row, count)
            lines.InsertRange(row, replacement)
        End If
    End Sub

    ''' <summary>
    ''' UTF-8 のバイト列を保存先の文字コードへ変換して書き出す。
    ''' エンコーダと変換用バッファを保存中ずっと使い回すため、行ごとに配列を確保しない。
    ''' </summary>
    Private NotInheritable Class LineEncoder
        Private ReadOnly output As Stream
        Private ReadOnly targetEncoding As Encoding
        Private ReadOnly encoder As Encoder
        Private ReadOnly passThrough As Boolean
        Private charBuffer As Char() = Array.Empty(Of Char)()
        Private byteBuffer As Byte() = Array.Empty(Of Byte)()

        Public Sub New(output As Stream, targetEncoding As Encoding)
            Me.output = output
            Me.targetEncoding = targetEncoding
            passThrough = targetEncoding.CodePage = Utf8Text.StrictUtf8.CodePage
            If Not passThrough Then encoder = targetEncoding.GetEncoder()
        End Sub

        Public Sub Write(utf8 As Byte())
            If utf8.Length = 0 Then Return
            If passThrough Then
                output.Write(utf8, 0, utf8.Length)
                Return
            End If

            Dim charCount = Utf8Text.StrictUtf8.GetCharCount(utf8)
            If charBuffer.Length < charCount Then charBuffer = New Char(charCount - 1) {}
            Dim decoded = Utf8Text.StrictUtf8.GetChars(utf8, 0, utf8.Length, charBuffer, 0)

            Dim maxBytes = targetEncoding.GetMaxByteCount(decoded)
            If byteBuffer.Length < maxBytes Then byteBuffer = New Byte(maxBytes - 1) {}
            Dim written = encoder.GetBytes(charBuffer, 0, decoded, byteBuffer, 0, False)
            output.Write(byteBuffer, 0, written)
        End Sub

        ''' <summary>
        ''' エンコーダに残っている状態を書き出す。
        ''' </summary>
        Public Sub Flush()
            If passThrough Then Return

            Dim maxBytes = targetEncoding.GetMaxByteCount(1)
            If byteBuffer.Length < maxBytes Then byteBuffer = New Byte(maxBytes - 1) {}
            Dim written = encoder.GetBytes(Array.Empty(Of Char)(), 0, 0, byteBuffer, 0, True)
            output.Write(byteBuffer, 0, written)
        End Sub
    End Class

    Private Shared Function CopyRange(bytes As Byte(), start As Integer, count As Integer) As Byte()
        If count = 0 Then Return Array.Empty(Of Byte)()
        Dim result(count - 1) As Byte
        Buffer.BlockCopy(bytes, start, result, 0, count)
        Return result
    End Function

    Private Shared Sub ValidateOffset(bytes As Byte(), offset As Integer)
        If offset < 0 OrElse offset > bytes.Length OrElse
            (offset < bytes.Length AndAlso (bytes(offset) And &HC0) = &H80) Then
            Throw New ArgumentOutOfRangeException(NameOf(offset))
        End If
    End Sub

    Private Shared Function ReplaceRange(bytes As Byte(), start As Integer, endIndex As Integer, added As Byte()) As Byte()
        Dim result(bytes.Length - (endIndex - start) + added.Length - 1) As Byte
        Buffer.BlockCopy(bytes, 0, result, 0, start)
        Buffer.BlockCopy(added, 0, result, start, added.Length)
        Buffer.BlockCopy(bytes, endIndex, result, start + added.Length, bytes.Length - endIndex)
        Return result
    End Function

    Public Shared Function IsFileError(ex As Exception) As Boolean
        Return TypeOf ex Is IOException OrElse TypeOf ex Is InvalidDataException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
            TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
    End Function
End Class
