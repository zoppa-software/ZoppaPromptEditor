Imports Xunit

Public Class ReplaceCommandTests
    <Fact>
    Public Sub ReplaceAllIsLiteralAndUndoRestoresEveryChangedLine()
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "古い メモ 古い メモ")
        buffer.Split(0, buffer(0).Count)
        buffer.Insert(1, 0, "古い メモ")
        Dim keyboard As New EditorInput(buffer)

        keyboard.Handle(Key(ConsoleKey.H, control:=True), 5)
        Assert.Equal("replace ", keyboard.CommandText)
        Assert.Equal("古い メモ 古い メモ", buffer.GetDisplayText(0))
        For Each character In """古い メモ"" ""新しい📝"""
            keyboard.Handle(Key(ConsoleKey.A, character), 5)
        Next
        keyboard.Handle(Key(ConsoleKey.Enter), 5)

        Assert.Equal(EditorResources.FormatText(EditorMessage.ReplaceResult, 3), keyboard.StatusMessage)
        Assert.Equal("新しい📝 新しい📝", buffer.GetDisplayText(0))
        Assert.Equal("新しい📝", buffer.GetDisplayText(1))
        Assert.Equal((0, 0), keyboard.Cursor)

        keyboard.Handle(Key(ConsoleKey.Z, control:=True), 5)
        Assert.Equal("古い メモ 古い メモ", buffer.GetDisplayText(0))
        Assert.Equal("古い メモ", buffer.GetDisplayText(1))
        keyboard.Handle(Key(ConsoleKey.Y, control:=True), 5)
        Assert.Equal("新しい📝 新しい📝", buffer.GetDisplayText(0))
        Assert.Equal("新しい📝", buffer.GetDisplayText(1))
    End Sub

    <Fact>
    Public Sub EmptyReplacementDeletesNonOverlappingCaseSensitiveMatches()
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "aaa AA aa")
        Dim commands As New EditorCommands()
        Dim replacement = commands.Execute("replace aa """"", buffer).Replacement.Value

        Assert.Equal(2L, buffer.ReplaceAll(replacement.Source, replacement.Text).Count)
        Assert.Equal("a AA ", buffer.GetDisplayText(0))
        Assert.Equal(1L, buffer.ReplaceAll("a AA ", "").Count)
        Assert.Empty(buffer(0))
        Assert.Equal(0L, buffer.ReplaceAll("missing", "new").Count)
    End Sub

    <Fact>
    Public Sub SearchCountMatchesReplaceCountWithoutOverlap()
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "aaaa aaa")
        buffer.Split(0, buffer(0).Count)
        buffer.Insert(1, 0, "aa")

        Dim search As New EditorSearch(buffer, "aa")
        Assert.Equal(4L, search.Find((0, 0)).Count)
        Assert.Equal(4L, buffer.ReplaceAll("aa", "x").Count)
    End Sub

    <Theory>
    <InlineData("replace old")>
    <InlineData("replace old new extra")>
    <InlineData("replace """" new")>
    <InlineData("replace ""missing end new")>
    Public Sub ReportsUsageForInvalidArguments(command As String)
        Dim commands As New EditorCommands()
        Dim result = commands.Execute(command, Document.Open(Nothing))
        Assert.Null(result.Replacement)
        Assert.Equal(EditorResources.GetText(EditorMessage.ReplaceUsage), result.Message)
    End Sub

    Private Shared Function Key(code As ConsoleKey, Optional character As Char = ChrW(0),
                                Optional control As Boolean = False) As ConsoleKeyInfo
        Return New ConsoleKeyInfo(character, code, False, False, control)
    End Function
End Class
