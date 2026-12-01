Imports Xunit

Public Class DisplayTests
    <Theory>
    <InlineData("", 0)>
    <InlineData("abc", 3)>
    <InlineData("日a語", 5)>
    <InlineData("😀", 2)>
    Public Sub WidthCountsTerminalCells(content As String, expected As Integer)
        Assert.Equal(expected, Display.Width(content))
    End Sub

    <Fact>
    Public Sub TabsAdvanceToNextTabStop()
        Dim content = "日" & vbTab & "x"
        Assert.Equal(5, Display.Width(content))
        Assert.Equal(1, Display.IndexAtCell(content, 3))
        Assert.Equal(2, Display.IndexAtCell(content, 4))
    End Sub

    <Fact>
    Public Sub SliceReplacesPartiallyVisibleWideCharacterWithSpace()
        Dim cells As Integer
        Assert.Equal(" x", Display.Slice("日x", 1, 2, cells))
        Assert.Equal(2, cells)
    End Sub
End Class
