Imports System.IO
Imports System.Text
Imports Xunit

Public Class StartupArgumentsTests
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
