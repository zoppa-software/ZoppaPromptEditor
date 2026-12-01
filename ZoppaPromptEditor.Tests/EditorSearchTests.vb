Imports Xunit

Public Class EditorSearchTests
    <Fact>
    Public Sub HighlightsRepeatedMultibyteMatchesAfterTabs()
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "a" & vbTab & "日b日")
        buffer.Split(0, buffer(0).Count)
        buffer.Insert(1, 0, "日")
        Dim search As New EditorSearch(buffer, "日")

        Assert.Equal(3L, search.Find((0, 0)).Count)
        Assert.Equal(New (Integer, Integer)() {(4, 6), (7, 9)}, search.HighlightCells(0).ToArray())
        Assert.Equal((0, 6), search.Find((0, 5)).Target.Value)
        Assert.Equal((1, 0), search.Find((0, buffer(0).Count)).Target.Value)
        Assert.Equal((0, 2), search.Find((1, buffer(1).Count)).Target.Value)
    End Sub

    <Fact>
    Public Sub HighlightsOverlappingMatchesAndWholeCombiningCharacters()
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "aaaa e" & ChrW(&H301))
        Dim overlap As New EditorSearch(buffer, "aa")
        Dim combining As New EditorSearch(buffer, ChrW(&H301).ToString())

        Assert.Equal((0, 4), Assert.Single(overlap.HighlightCells(0)))
        Assert.Equal((5, 6), Assert.Single(combining.HighlightCells(0)))
        Assert.Equal((0, 5), combining.Find((0, 0)).Target.Value)
    End Sub

    <Fact>
    Public Sub NavigationSkipsMatchesInsideTheCurrentTextElement()
        Dim buffer = Document.Open(Nothing)
        Dim mark = ChrW(&H301)
        buffer.Insert(0, 0, "e" & mark & mark & "e" & mark)
        Dim search As New EditorSearch(buffer, mark.ToString())

        Assert.Equal((0, 5), search.FindAdjacent((0, 0), backward:=False).Value)
        Assert.Equal((0, 0), search.FindAdjacent((0, 5), backward:=True).Value)
        Assert.Null(New EditorSearch(buffer, "日").FindAdjacent((0, 0), backward:=False))
    End Sub

    <Fact>
    Public Sub SearchQueryKeepsLiteralWhitespaceAfterTheCommandSeparator()
        Dim commands As New EditorCommands()
        Dim buffer = Document.Open(Nothing)
        Assert.Equal(" 日 ", commands.Execute("search  日 ", buffer).SearchQuery)
    End Sub
End Class
