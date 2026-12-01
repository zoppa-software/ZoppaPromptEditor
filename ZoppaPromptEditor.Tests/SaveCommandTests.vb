Imports System.IO
Imports System.Text
Imports Xunit

Public Class SaveCommandTests
    <Fact>
    Public Sub SqWithEncodingAndFileNameSavesBeforeQuitting()
        Dim path = IO.Path.Combine(IO.Path.GetTempPath(), $"zpe sq {Guid.NewGuid():N}.txt")
        Try
            Dim buffer = Document.Open(Nothing)
            buffer.Insert(0, 0, "日本")
            Dim commands As New EditorCommands()

            Dim result = commands.Execute($"sq shift_jis ""{path}""", buffer)
            Assert.True(result.ShouldExit)
            Assert.False(buffer.Dirty)
            Assert.Equal(Of Byte)(Encoding.GetEncoding(932).GetBytes("日本"), File.ReadAllBytes(path))

            buffer.Insert(0, 6, "語")
            Assert.True(commands.Execute("sq", buffer).ShouldExit)
            Assert.Equal(Of Byte)(Encoding.GetEncoding(932).GetBytes("日本語"), File.ReadAllBytes(path))
        Finally
            File.Delete(path)
        End Try
    End Sub

    <Fact>
    Public Sub SqKeepsEditingWhenTheFileNameIsMissingOrSavingFails()
        Dim path = IO.Path.Combine(IO.Path.GetTempPath(), $"zpe-sq-{Guid.NewGuid():N}.txt")
        Try
            Dim buffer = Document.Open(Nothing)
            buffer.Insert(0, 0, "😀")
            Dim commands As New EditorCommands()

            Dim unnamed = commands.Execute("sq", buffer)
            Assert.False(unnamed.ShouldExit)
            Assert.Equal(EditorResources.FormatText(EditorMessage.FileNameRequired, "sq"), unnamed.Message)

            Dim failed = commands.Execute($"sq shift_jis ""{path}""", buffer)
            Assert.False(failed.ShouldExit)
            Assert.Contains(EditorResources.FormatText(EditorMessage.SaveError, ""), failed.Message)
            Assert.False(File.Exists(path))
            Assert.True(buffer.Dirty)
        Finally
            File.Delete(path)
        End Try
    End Sub

    <Theory>
    <InlineData("w")>
    <InlineData("wq")>
    Public Sub LegacySaveCommandsDoNotSaveOrExit(command As String)
        Dim path = IO.Path.Combine(IO.Path.GetTempPath(), $"zpe-legacy-save-{Guid.NewGuid():N}.txt")
        Try
            Dim buffer = Document.Open(path)
            buffer.Insert(0, 0, "日本")

            Dim commands As New EditorCommands()
            Dim result = commands.Execute(command, buffer)
            Assert.Equal(EditorResources.GetText(EditorMessage.CommandHint), result.Message)
            Assert.False(result.ShouldExit)
            Assert.True(buffer.Dirty)
            Assert.False(File.Exists(path))

            Assert.False(commands.Execute("save", buffer).ShouldExit)
            Assert.Equal("日本", File.ReadAllText(path))
            Assert.True(commands.Execute("q", buffer).ShouldExit)
        Finally
            File.Delete(path)
        End Try
    End Sub

    <Fact>
    Public Sub SaveConvertsEncodingAndKeepsItForLaterSaves()
        Dim filePath = Path.Combine(Path.GetTempPath(), $"zoppa save {Guid.NewGuid():N}.txt")
        Dim copyPath = Path.Combine(Path.GetTempPath(), $"zoppa copy {Guid.NewGuid():N}.txt")
        Dim cp932 = Encoding.GetEncoding(932)
        Try
            Dim buffer = Document.Open(Nothing)
            buffer.Insert(0, 0, "日本")
            Dim commands As New EditorCommands()
            Dim result = commands.Execute($"save shift_jis ""{filePath}""", buffer)

            Assert.False(result.ShouldExit)
            Assert.Equal(cp932.WebName, buffer.EncodingName)
            Assert.Equal(filePath, buffer.Path)
            Assert.Equal(Of Byte)(cp932.GetBytes("日本"), File.ReadAllBytes(filePath))

            buffer.Insert(0, 6, "語")
            commands.Execute("save", buffer)
            Assert.Equal(Of Byte)(cp932.GetBytes("日本語"), File.ReadAllBytes(filePath))

            commands.Execute($"save ""{copyPath}""", buffer)
            Assert.Equal(copyPath, buffer.Path)
            Assert.Equal(Of Byte)(cp932.GetBytes("日本語"), File.ReadAllBytes(copyPath))
        Finally
            File.Delete(filePath)
            File.Delete(copyPath)
        End Try
    End Sub

    <Theory>
    <InlineData("utf-8", "")>
    <InlineData("65001", "")>
    <InlineData("utf-8-bom", "EF-BB-BF")>
    Public Sub ExplicitUtf8SaveControlsTheBomAndKeepsLineEndings(name As String, bom As String)
        Dim filePath = Path.Combine(Path.GetTempPath(), $"zoppa-save-{Guid.NewGuid():N}.txt")
        Dim content = "日本" & vbLf & "語" & vbCrLf
        Try
            File.WriteAllText(filePath, content, New UTF8Encoding(True))
            Dim buffer = Document.Open(filePath)
            Dim commands As New EditorCommands()
            commands.Execute($"save {name}", buffer)

            Dim expected = BitConverter.ToString(Encoding.UTF8.GetBytes(content))
            If bom.Length > 0 Then expected = bom & "-" & expected
            Assert.Equal(expected, BitConverter.ToString(File.ReadAllBytes(filePath)))
            commands.Execute("save", buffer)
            Assert.Equal(expected, BitConverter.ToString(File.ReadAllBytes(filePath)))
        Finally
            File.Delete(filePath)
        End Try
    End Sub

    <Fact>
    Public Sub FailedConversionKeepsOriginalFileAndEncoding()
        Dim filePath = Path.Combine(Path.GetTempPath(), $"zoppa-save-{Guid.NewGuid():N}.txt")
        Dim original = Encoding.UTF8.GetBytes("日本")
        Try
            File.WriteAllBytes(filePath, original)
            Dim buffer = Document.Open(filePath)
            Dim commands As New EditorCommands()
            buffer.Insert(0, 6, "😀")
            Dim result = commands.Execute("save shift_jis", buffer)

            Assert.Contains(EditorResources.FormatText(EditorMessage.SaveError, ""), result.Message)
            Assert.True(buffer.Dirty)
            Assert.Equal("utf-8", buffer.EncodingName)
            Assert.Equal(Of Byte)(original, File.ReadAllBytes(filePath))
        Finally
            File.Delete(filePath)
        End Try
    End Sub
End Class
