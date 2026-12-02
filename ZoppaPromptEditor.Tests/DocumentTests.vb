Imports System.IO
Imports System.Text
Imports Xunit

Public Class DocumentTests
    <Fact>
    Public Sub InsertSplitJoinAndRemoveUpdateDocument()
        Dim buffer = Document.Open(Nothing)
        Assert.Null(buffer.Path)
        Assert.Empty(buffer(0))
        Assert.False(buffer.Dirty)

        Assert.Equal(9, buffer.Insert(0, 0, "日本語"))
        buffer.Split(0, 6)
        Assert.Equal(2, buffer.Count)
        Assert.Equal(Of Byte)(Encoding.UTF8.GetBytes("日本"), buffer(0))
        Assert.Equal(Of Byte)(Encoding.UTF8.GetBytes("語"), buffer(1))

        buffer.Join(0)
        buffer.Remove(0, 3, 6)
        Assert.Equal(1, buffer.Count)
        Assert.Equal("日語", buffer.GetDisplayText(0))
        Assert.True(buffer.Dirty)
    End Sub

    <Fact>
    Public Sub SaveNewFileUsesUtf8WithoutBom()
        Dim filePath = Path.Combine(Path.GetTempPath(), $"zoppa-{Guid.NewGuid():N}.txt")
        Try
            Dim buffer = Document.Open(filePath)
            Assert.False(File.Exists(filePath))
            buffer.Insert(0, 0, "新規")
            buffer.Save(filePath)

            Assert.Equal(Of Byte)(Encoding.UTF8.GetBytes("新規"), File.ReadAllBytes(filePath))
            Assert.Equal(Of Byte)(Encoding.UTF8.GetBytes("新規"), Document.Open(filePath)(0))
            Assert.False(buffer.Dirty)
        Finally
            File.Delete(filePath)
        End Try
    End Sub

    <Fact>
    Public Sub SaveExistingFilePreservesBomAndMixedLineEndings()
        Dim filePath = Path.Combine(Path.GetTempPath(), $"zoppa-{Guid.NewGuid():N}.txt")
        Dim original = "一行目" & vbCrLf & "二行目" & vbLf
        Try
            File.WriteAllText(filePath, original, Encoding.Unicode)
            Dim buffer = Document.Open(filePath)
            Assert.Equal(3, buffer.Count)
            buffer.Insert(0, 0, "追記")
            buffer.Save(filePath)

            Dim expected = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("追記" & original))
            Assert.Equal(Of Byte)(expected, File.ReadAllBytes(filePath))
            Assert.False(buffer.Dirty)
        Finally
            File.Delete(filePath)
        End Try
    End Sub

    <Fact>
    Public Sub SaveUtf8BomPreservesOriginalBytesAndLineEndings()
        Dim filePath = Path.Combine(Path.GetTempPath(), $"zoppa-{Guid.NewGuid():N}.txt")
        Dim encoding As New UTF8Encoding(True, True)
        Try
            File.WriteAllText(filePath, "日" & vbCr & "😀" & vbLf, encoding)
            Dim buffer = Document.Open(filePath)
            Assert.Equal(Of Byte)(encoding.GetBytes("日"), buffer(0))
            Assert.Throws(Of ArgumentOutOfRangeException)(Sub() buffer.Split(1, 1))
            buffer.Insert(1, 4, "本")
            buffer.Save(filePath)

            Dim expected = encoding.GetPreamble().Concat(encoding.GetBytes("日" & vbCr & "😀本" & vbLf))
            Assert.Equal(Of Byte)(expected, File.ReadAllBytes(filePath))
        Finally
            File.Delete(filePath)
        End Try
    End Sub

    <Fact>
    Public Sub ConsecutiveMergeableEditsUndoAndRedoAsOne()
        Dim buffer = Document.Open(Nothing)
        buffer.BeginEdit((0, 0), mergeable:=True)
        buffer.Insert(0, 0, "a")
        buffer.EndEdit((0, 1))
        buffer.BeginEdit((0, 1), mergeable:=True)
        buffer.Insert(0, 1, "b")
        buffer.EndEdit((0, 2))

        Assert.Equal("ab", buffer.GetDisplayText(0))
        Assert.Equal((0, 0), buffer.Undo().Value)
        Assert.Equal("", buffer.GetDisplayText(0))
        Assert.False(buffer.Undo().HasValue)

        Assert.Equal((0, 2), buffer.Redo().Value)
        Assert.Equal("ab", buffer.GetDisplayText(0))
    End Sub

    <Theory>
    <InlineData(True)>
    <InlineData(False)>
    Public Sub OnlySuccessfulSaveBreaksTypingGroup(saveSucceeds As Boolean)
        Dim filePath = Path.Combine(Path.GetTempPath(), $"zoppa-{Guid.NewGuid():N}.txt")
        Try
            Dim buffer = Document.Open(Nothing)
            buffer.BeginEdit((0, 0), mergeable:=True)
            buffer.Insert(0, 0, "a")
            buffer.EndEdit((0, 1))

            If saveSucceeds Then
                buffer.Save(filePath)
            Else
                Assert.Throws(Of DirectoryNotFoundException)(Sub() buffer.Save(Path.Combine(filePath, "missing.txt")))
            End If

            buffer.BeginEdit((0, 1), mergeable:=True)
            buffer.Insert(0, 1, "b")
            buffer.EndEdit((0, 2))
            Assert.True(buffer.Dirty)

            Assert.Equal((0, If(saveSucceeds, 1, 0)), buffer.Undo().Value)
            Assert.Equal(If(saveSucceeds, "a", ""), buffer.GetDisplayText(0))
            Assert.False(buffer.Dirty)

            Assert.Equal((0, 2), buffer.Redo().Value)
            Assert.Equal("ab", buffer.GetDisplayText(0))
            Assert.True(buffer.Dirty)
        Finally
            File.Delete(filePath)
        End Try
    End Sub

    <Fact>
    Public Sub NonMergeableEditBreaksTypingGroup()
        Dim buffer = Document.Open(Nothing)
        buffer.BeginEdit((0, 0), mergeable:=True)
        buffer.Insert(0, 0, "a")
        buffer.EndEdit((0, 1))
        buffer.BeginEdit((0, 1))
        buffer.Insert(0, 1, " ")
        buffer.EndEdit((0, 2))
        buffer.BeginEdit((0, 2), mergeable:=True)
        buffer.Insert(0, 2, "b")
        buffer.EndEdit((0, 3))

        buffer.Undo()
        Assert.Equal("a ", buffer.GetDisplayText(0))
        buffer.Undo()
        Assert.Equal("a", buffer.GetDisplayText(0))
        buffer.Undo()
        Assert.Equal("", buffer.GetDisplayText(0))
    End Sub

    <Fact>
    Public Sub UndoHistoryKeepsOnlyTheNewestEntriesWithinLimit()
        Dim buffer = Document.Open(Nothing)
        buffer.UndoLimit = 2
        For column = 0 To 2
            buffer.BeginEdit((0, column))
            buffer.Insert(0, column, "x")
            buffer.EndEdit((0, column + 1))
        Next
        Assert.Equal("xxx", buffer.GetDisplayText(0))

        buffer.Undo()
        buffer.Undo()
        Assert.Equal("x", buffer.GetDisplayText(0))
        Assert.False(buffer.Undo().HasValue)
        Assert.Equal("x", buffer.GetDisplayText(0))
    End Sub

    <Fact>
    Public Sub LoweringUndoLimitDropsOldestEntries()
        Dim buffer = Document.Open(Nothing)
        For column = 0 To 2
            buffer.BeginEdit((0, column))
            buffer.Insert(0, column, "x")
            buffer.EndEdit((0, column + 1))
        Next

        buffer.UndoLimit = 1
        buffer.Undo()
        Assert.Equal("xx", buffer.GetDisplayText(0))
        Assert.False(buffer.Undo().HasValue)
    End Sub

    <Fact>
    Public Sub UndoLimitMustBePositive()
        Dim buffer = Document.Open(Nothing)
        Assert.Throws(Of ArgumentOutOfRangeException)(Sub() buffer.UndoLimit = 0)
    End Sub

    <Fact>
    Public Sub StreamingReadRoundTripsAcrossChunkBoundaries()
        ' 読み取りチャンク（64KB）の境界に CRLF、多バイト文字、サロゲートペアを置く。
        Dim sourcePath = Path.Combine(Path.GetTempPath(), $"zoppa-{Guid.NewGuid():N}.txt")
        Dim copyPath = Path.Combine(Path.GetTempPath(), $"zoppa-{Guid.NewGuid():N}.txt")
        Dim text = New String("a"c, 65535) & vbCrLf & "日" & vbCr & New String("b"c, 70000) & vbLf & "😀"
        Try
            File.WriteAllBytes(sourcePath, Encoding.UTF8.GetBytes(text))
            Dim buffer = Document.Open(sourcePath)
            Assert.Equal(4, buffer.Count)
            buffer.Save(copyPath)
            Assert.Equal(File.ReadAllBytes(sourcePath), File.ReadAllBytes(copyPath))
        Finally
            File.Delete(sourcePath)
            File.Delete(copyPath)
        End Try
    End Sub

    <Fact>
    Public Sub StreamingReadRoundTripsUtf16AcrossChunkBoundaries()
        Dim sourcePath = Path.Combine(Path.GetTempPath(), $"zoppa-{Guid.NewGuid():N}.txt")
        Dim copyPath = Path.Combine(Path.GetTempPath(), $"zoppa-{Guid.NewGuid():N}.txt")
        Dim text = New String("a"c, 40000) & vbCrLf & "😀x" & vbLf
        Try
            File.WriteAllText(sourcePath, text, Encoding.Unicode)
            Dim buffer = Document.Open(sourcePath)
            Assert.Equal(3, buffer.Count)
            buffer.Save(copyPath)
            Assert.Equal(File.ReadAllBytes(sourcePath), File.ReadAllBytes(copyPath))
        Finally
            File.Delete(sourcePath)
            File.Delete(copyPath)
        End Try
    End Sub

    <Fact>
    Public Sub TruncatedUtf8SequenceAtEndOfFileIsRejected()
        Dim filePath = Path.Combine(Path.GetTempPath(), $"zoppa-{Guid.NewGuid():N}.txt")
        Try
            File.WriteAllBytes(filePath, {CByte(&H61), CByte(&HE6), CByte(&H97)})
            Assert.Throws(Of DecoderFallbackException)(Sub() Document.Open(filePath))
        Finally
            File.Delete(filePath)
        End Try
    End Sub

    <Fact>
    Public Sub FailedSaveLeavesDocumentDirtyAndUnnamed()
        Dim parentPath = Path.Combine(Path.GetTempPath(), $"zoppa-{Guid.NewGuid():N}")
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "未保存")

        Assert.Throws(Of DirectoryNotFoundException)(Sub() buffer.Save(Path.Combine(parentPath, "note.txt")))
        Assert.Null(buffer.Path)
        Assert.True(buffer.Dirty)
        Assert.Equal("未保存", buffer.GetDisplayText(0))
    End Sub
End Class
