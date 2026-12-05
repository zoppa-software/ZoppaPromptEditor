Imports System.IO
Imports System.Text
Imports Xunit

Public Class StartupArgumentsTests
    <Fact>
    Public Sub MacroInsertsQuotedLinesAndEscapedQuotesAsOneEdit()
        Dim macroPath = Path.GetTempFileName()
        Try
            Dim quote = ChrW(34)
            File.WriteAllLines(macroPath, {":go $", ":i " & quote & " first " & New String(quote, 2), "", ":save", "  last" & quote & "  ", ":i !"})
            Dim buffer = Document.Open(Nothing)
            buffer.Insert(0, 0, "prefix")
            Dim input As New EditorInput(buffer)

            Assert.True(Program.RunMacro(macroPath, input))
            Assert.Equal({"prefix first """, "", ":save", "  last!"}, Enumerable.Range(0, buffer.Count).Select(AddressOf buffer.GetDisplayText))
            input.Handle(New ConsoleKeyInfo(ChrW(0), ConsoleKey.Z, False, False, True), 5)
            input.Handle(New ConsoleKeyInfo(ChrW(0), ConsoleKey.Z, False, False, True), 5)
            Assert.Equal(1, buffer.Count)
            Assert.Equal("prefix", buffer.GetDisplayText(0))
        Finally
            File.Delete(macroPath)
        End Try
    End Sub

    <Theory>
    <InlineData(":i ""missing")>
    <InlineData(":i ""closed"" trailing")>
    Public Sub MacroRejectsMalformedQuotedInsertion(line As String)
        Dim macroPath = Path.GetTempFileName()
        Try
            File.WriteAllLines(macroPath, {line, ":i skipped"})
            Dim buffer = Document.Open(Nothing)
            Dim input As New EditorInput(buffer)
            Assert.False(Program.RunMacro(macroPath, input))
            Assert.False(buffer.Dirty)
            Assert.Equal("", buffer.GetDisplayText(0))
        Finally
            File.Delete(macroPath)
        End Try
    End Sub

    <Theory>
    <InlineData(True, "--macro", "作業 手順.txt", "notes.txt")>
    <InlineData(True, "notes.txt", "--macro=作業 手順.txt")>
    <InlineData(True, "--macro=作業 手順.txt")>
    <InlineData(False, "--macro")>
    <InlineData(False, "--macro=")>
    <InlineData(False, "--macro", "--help")>
    <InlineData(False, "--macro", "first.txt", "--macro=second.txt")>
    Public Sub ParsesOneMacroOption(expected As Boolean, ParamArray args As String())
        Dim path As String = Nothing
        Dim encodingName As String = Nothing
        Dim macroPath As String = Nothing
        Dim showHelp = False

        Assert.Equal(expected, Program.TryReadArguments(args, path, encodingName, showHelp, macroPath))
        If expected Then
            Assert.Equal("作業 手順.txt", macroPath)
            Assert.Equal(If(args.Contains("notes.txt"), "notes.txt", Nothing), path)
        End If
    End Sub

    <Theory>
    <InlineData(":no off", True, True)>
    <InlineData(":sq", True, False)>
    <InlineData(":unknown", False, True)>
    Public Sub ExecutesMacroCommandsInOrderAndStopsOnQuitOrFailure(lastCommand As String, expectedSuccess As Boolean,
                                                                 expectedRunning As Boolean)
        Dim macroPath = Path.GetTempFileName()
        Dim documentPath = Path.GetTempFileName()
        Try
            File.WriteAllText(documentPath, "先頭")
            File.WriteAllLines(macroPath, {":go $", "", "i  追加 ", lastCommand, ":i 終端"}, New UTF8Encoding(True))
            Dim input As New EditorInput(Document.Open(documentPath))

            Assert.Equal(expectedSuccess, Program.RunMacro(macroPath, input))
            Assert.Equal(expectedRunning, input.IsRunning)
            Assert.Equal("先頭 追加 " & If(lastCommand = ":no off", "終端", ""), input.ActiveDocument.GetDisplayText(0))
            If Not expectedRunning Then Assert.Equal("先頭 追加 ", File.ReadAllText(documentPath))
        Finally
            File.Delete(macroPath)
            File.Delete(documentPath)
        End Try
    End Sub

    <Fact>
    Public Sub ReadsAnEncodingBeforeOrAfterTheFilePath()
        Dim path As String = Nothing
        Dim encodingName As String = Nothing
        Dim ishelp As Boolean = False

        Assert.True(Program.TryReadArguments({"--encode", "shift_jis", "古い メモ.txt"}, path, encodingName, ishelp))
        Assert.Equal("古い メモ.txt", path)
        Assert.Equal("shift_jis", encodingName)

        Assert.True(Program.TryReadArguments({"古い メモ.txt", "--encode=932"}, path, encodingName, ishelp))
        Assert.Equal("古い メモ.txt", path)
        Assert.Equal("932", encodingName)
    End Sub

    <Fact>
    Public Sub PreservesOpeningAFileWithoutAnEncodingOption()
        Dim path As String = Nothing
        Dim encodingName As String = Nothing
        Dim ishelp As Boolean = False

        Assert.True(Program.TryReadArguments({"メモ.txt"}, path, encodingName, ishelp))
        Assert.Equal("メモ.txt", path)
        Assert.Null(encodingName)

        Assert.True(Program.TryReadArguments({"--", "--encode"}, path, encodingName, ishelp))
        Assert.Equal("--encode", path)
        Assert.Null(encodingName)
    End Sub

    <Fact>
    Public Sub RejectsMissingOrDuplicateEncodingOptionsAndExtraFiles()
        Dim path As String = Nothing
        Dim encodingName As String = Nothing
        Dim ishelp As Boolean = False

        Assert.False(Program.TryReadArguments({"--encode", "メモ.txt"}, path, encodingName, ishelp))
        Assert.False(Program.TryReadArguments({"メモ.txt", "--encode"}, path, encodingName, ishelp))
        Assert.False(Program.TryReadArguments({"--encode=", "メモ.txt"}, path, encodingName, ishelp))
        Assert.False(Program.TryReadArguments({"--encode", "932", "--encode=utf-8", "メモ.txt"}, path, encodingName, ishelp))
        Assert.False(Program.TryReadArguments({"--encode", "932", "a.txt", "b.txt"}, path, encodingName, ishelp))
    End Sub

    <Fact>
    Public Sub NewFileKeepsTheBomRequestedByTheStartupEncoding()
        Dim path = IO.Path.Combine(IO.Path.GetTempPath(), $"zoppa-startup-{Guid.NewGuid():N}.txt")
        Dim fileEncoding As Encoding = Nothing
        Assert.True(FileEncodings.TryResolve("utf-8-bom", fileEncoding))
        Try
            Dim buffer = Document.Open(path, fileEncoding)
            buffer.Insert(0, 0, "日本")
            buffer.Save(path)
            Dim expected = fileEncoding.GetPreamble().Concat(fileEncoding.GetBytes("日本"))
            Assert.Equal(Of Byte)(expected, File.ReadAllBytes(path))
        Finally
            File.Delete(path)
        End Try
    End Sub
End Class
