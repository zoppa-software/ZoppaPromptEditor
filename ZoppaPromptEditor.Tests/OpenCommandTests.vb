Imports System.IO
Imports System.Text
Imports Xunit

Public Class OpenCommandTests
    <Theory>
    <InlineData("shift_jis", 932)>
    <InlineData("932", 932)>
    <InlineData("euc-jp", 51932)>
    <InlineData("utf-16", 1200)>
    Public Sub OpensAndSavesUsingSpecifiedEncodingWithoutAddingBom(name As String, codePage As Integer)
        Dim filePath = Path.Combine(Path.GetTempPath(), $"zoppa open {Guid.NewGuid():N}.txt")
        Dim fileEncoding = Encoding.GetEncoding(codePage)
        Dim original = "日本語" & vbCrLf & "二行目"
        Try
            File.WriteAllBytes(filePath, fileEncoding.GetBytes(original))
            Dim commands As New EditorCommands()
            Dim result = commands.Execute($"open {name} ""{filePath}""", Document.Open(Nothing))
            Dim opened = result.OpenedDocument
            Assert.True(opened IsNot Nothing, result.Message)
            Assert.Equal(filePath, opened.Path)
            Assert.Equal(Of Byte)(Encoding.UTF8.GetBytes("日本語"), opened(0))

            opened.Insert(1, 0, "追加")
            opened.Save(filePath)
            Assert.Equal(Of Byte)(fileEncoding.GetBytes("日本語" & vbCrLf & "追加二行目"), File.ReadAllBytes(filePath))
        Finally
            File.Delete(filePath)
        End Try
    End Sub

    <Fact>
    Public Sub RejectsUnknownEncodingMissingFileAndIncompatibleBom()
        Dim filePath = Path.Combine(Path.GetTempPath(), $"zoppa-open-{Guid.NewGuid():N}.txt")
        Dim current = Document.Open(Nothing)
        Dim commands As New EditorCommands()
        Try
            Assert.Null(commands.Execute($"open utf-8 ""{filePath}""", current).OpenedDocument)
            Assert.False(File.Exists(filePath))

            File.WriteAllText(filePath, "日本語", New UTF8Encoding(True))
            Dim unsupported = commands.Execute($"open invalid-name ""{filePath}""", current)
            Assert.Null(unsupported.OpenedDocument)
            Assert.Equal(EditorResources.FormatText(EditorMessage.UnknownEncoding, "invalid-name"), unsupported.Message)
            Dim mismatch = commands.Execute($"open shift_jis ""{filePath}""", current)
            Assert.Null(mismatch.OpenedDocument)
            Assert.Contains("BOM", mismatch.Message)

            Dim opened = commands.Execute($"open auto ""{filePath}""", current).OpenedDocument
            Assert.Equal("日本語", opened.GetDisplayText(0))
        Finally
            File.Delete(filePath)
        End Try
    End Sub

    <Fact>
    Public Sub OpenWithoutEncodingDetectsBomOrUsesUtf8()
        Dim filePath = Path.Combine(Path.GetTempPath(), $"zoppa open automatic {Guid.NewGuid():N}.txt")
        Dim commands As New EditorCommands()
        Try
            For Each fileEncoding In New Encoding() {New UnicodeEncoding(False, True), New UTF8Encoding(False)}
                File.WriteAllText(filePath, "日本語", fileEncoding)
                Dim result = commands.Execute($"open ""{filePath}""", Document.Open(Nothing))
                Assert.True(result.OpenedDocument IsNot Nothing, result.Message)
                Assert.Equal(fileEncoding.WebName, result.OpenedDocument.EncodingName)
                Assert.Equal("日本語", result.OpenedDocument.GetDisplayText(0))
            Next
        Finally
            File.Delete(filePath)
        End Try
    End Sub

    <Fact>
    Public Sub SaveWithAnUnencodableCharacterLeavesOriginalFileUntouched()
        Dim filePath = Path.Combine(Path.GetTempPath(), $"zoppa-open-{Guid.NewGuid():N}.txt")
        Dim original = Encoding.GetEncoding(932).GetBytes("日本")
        Try
            File.WriteAllBytes(filePath, original)
            Dim commands As New EditorCommands()
            Dim current = Document.Open(Nothing)
            Assert.Null(commands.Execute($"open utf-8 ""{filePath}""", current).OpenedDocument)

            Dim opened = commands.Execute($"open shift_jis ""{filePath}""", current).OpenedDocument
            opened.Insert(0, 0, "😀")
            Assert.Throws(Of EncoderFallbackException)(Sub() opened.Save(filePath))
            Assert.True(opened.Dirty)
            Assert.Equal(Of Byte)(original, File.ReadAllBytes(filePath))
        Finally
            File.Delete(filePath)
        End Try
    End Sub

    <Fact>
    Public Sub OpenKeepsDirtyDocumentAndSwitchesAfterSave()
        Dim currentPath = Path.Combine(Path.GetTempPath(), $"zoppa-old-{Guid.NewGuid():N}.txt")
        Dim targetPath = Path.Combine(Path.GetTempPath(), $"zoppa-new-{Guid.NewGuid():N}.txt")
        Try
            File.WriteAllText(targetPath, "新しい文書")
            Dim current = Document.Open(currentPath)
            Dim keyboard As New EditorInput(current)
            keyboard.Handle(New ConsoleKeyInfo("a"c, ConsoleKey.A, False, False, False), 5)
            TypeOpenCommand(keyboard, targetPath)

            Assert.Same(current, keyboard.ActiveDocument)
            Assert.Equal((0, 1), keyboard.Cursor)
            Assert.Equal(EditorResources.GetText(EditorMessage.OpenUnsavedChanges), keyboard.StatusMessage)

            current.Save(currentPath)
            TypeOpenCommand(keyboard, targetPath)
            Assert.NotSame(current, keyboard.ActiveDocument)
            Assert.Equal((0, 0), keyboard.Cursor)
            Assert.Equal("新しい文書", keyboard.ActiveDocument.GetDisplayText(0))
        Finally
            File.Delete(currentPath)
            File.Delete(targetPath)
        End Try
    End Sub

    Private Shared Sub TypeOpenCommand(keyboard As EditorInput, targetPath As String)
        keyboard.Handle(New ConsoleKeyInfo(ChrW(27), ConsoleKey.Escape, False, False, False), 5)
        For Each character In $"open utf-8 ""{targetPath}"""
            keyboard.Handle(New ConsoleKeyInfo(character, ConsoleKey.A, False, False, False), 5)
        Next
        keyboard.Handle(New ConsoleKeyInfo(ChrW(13), ConsoleKey.Enter, False, False, False), 5)
    End Sub
End Class
