Imports System.IO
Imports System.Text

Friend NotInheritable Class Document
    Private Shared ReadOnly BomEncodings As Encoding() = {
        New UTF32Encoding(False, True, True),
        New UTF32Encoding(True, True, True),
        New UTF8Encoding(True, True),
        New UnicodeEncoding(False, True, True),
        New UnicodeEncoding(True, True, True)
    }

    Private ReadOnly lines As New List(Of (Content As Byte(), Ending As Byte()))
    Private fileEncoding As Encoding
    Private preamble As Byte()
    Private ReadOnly lineBreak As Byte()
    Private filePath As String
    Private revision As Long
    Private lastRevision As Long
    Private savedRevision As Long
    Private ReadOnly undoStack As New Stack(Of Edit)
    Private ReadOnly redoStack As New Stack(Of Edit)
    Private pendingEdit As Edit

    Private Structure LineChange
        Public Row As Integer
        Public Before As (Content As Byte(), Ending As Byte())()
        Public After As (Content As Byte(), Ending As Byte())()
    End Structure

    Private NotInheritable Class Edit
        Public ReadOnly Changes As New List(Of LineChange)
        Public BeforeRevision As Long
        Public AfterRevision As Long
        Public BeforeCursor As (Row As Integer, ByteOffset As Integer)
        Public AfterCursor As (Row As Integer, ByteOffset As Integer)
    End Class

    Private Sub New(path As String, bytes As Byte(), filePreamble As Byte(), encoding As Encoding,
                    Optional start As Integer = 0)
        filePath = path
        fileEncoding = encoding
        preamble = filePreamble
        If encoding.CodePage = Utf8Text.StrictUtf8.CodePage Then
            Utf8Text.StrictUtf8.GetCharCount(bytes, start, bytes.Length - start)
        Else
            bytes = Encoding.Convert(encoding, Utf8Text.StrictUtf8, bytes, start, bytes.Length - start)
            start = 0
        End If

        Dim index = start
        While index < bytes.Length
            Dim current = bytes(index)
            If current = 13 OrElse current = 10 Then
                Dim endingLength = If(current = 13 AndAlso index + 1 < bytes.Length AndAlso bytes(index + 1) = 10, 2, 1)
                lines.Add((CopyRange(bytes, start, index - start), CopyRange(bytes, index, endingLength)))
                index += endingLength
                start = index
            Else
                index += 1
            End If
        End While
        lineBreak = If(lines.Count > 0, lines(0).Ending, Utf8Text.StrictUtf8.GetBytes(Environment.NewLine))
        lines.Add((CopyRange(bytes, start, bytes.Length - start), Array.Empty(Of Byte)()))
    End Sub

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
            Return New Document(Nothing, noPreamble, noPreamble, Utf8Text.StrictUtf8)
        End If

        '
        path = IO.Path.GetFullPath(path)
        Dim bytes As Byte()
        Try
            bytes = File.ReadAllBytes(path)
        Catch ex As FileNotFoundException When allowNew
            Dim newEncoding = If(encoding, Utf8Text.StrictUtf8)
            Return New Document(path, noPreamble, newEncoding.GetPreamble(), newEncoding)
        End Try

        '
        For Each candidate In BomEncodings
            Dim signature = candidate.GetPreamble()
            If bytes.Take(signature.Length).SequenceEqual(signature) Then
                If encoding IsNot Nothing AndAlso candidate.CodePage <> encoding.CodePage Then
                    Throw New InvalidDataException(
                        EditorResources.FormatText(EditorMessage.OpenBomMismatch, encoding.WebName, candidate.WebName))
                End If
                Return New Document(path, bytes, signature, If(encoding, candidate), signature.Length)
            End If
        Next
        Return New Document(path, bytes, noPreamble, If(encoding, Utf8Text.StrictUtf8))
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
        Dim stream As New FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write)
        Try
            Using activeStream As FileStream = stream
                activeStream.Write(targetPreamble, 0, targetPreamble.Length)
                For Each line In lines
                    WriteBytes(activeStream, line.Content, targetEncoding)
                    WriteBytes(activeStream, line.Ending, targetEncoding)
                Next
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

    Public Sub BeginEdit(cursor As (Row As Integer, ByteOffset As Integer))
        pendingEdit = New Edit With {.BeforeRevision = revision, .BeforeCursor = cursor}
    End Sub

    Public Function EndEdit(cursor As (Row As Integer, ByteOffset As Integer)) As Boolean
        Dim entry = pendingEdit
        pendingEdit = Nothing
        If entry.Changes.Count = 0 Then Return False

        entry.AfterRevision = revision
        entry.AfterCursor = cursor
        undoStack.Push(entry)
        redoStack.Clear()
        Return True
    End Function

    Public Function Undo() As (Row As Integer, ByteOffset As Integer)?
        If undoStack.Count = 0 Then Return Nothing

        Dim entry = undoStack.Pop()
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
        undoStack.Push(entry)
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

    Private Shared Sub WriteBytes(stream As Stream, bytes As Byte(), encoding As Encoding)
        If encoding.CodePage <> Utf8Text.StrictUtf8.CodePage Then
            bytes = System.Text.Encoding.Convert(Utf8Text.StrictUtf8, encoding, bytes)
        End If
        stream.Write(bytes, 0, bytes.Length)
    End Sub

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
