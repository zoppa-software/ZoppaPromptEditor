Imports Xunit

Public Class DisplayTests
    <Theory>
    <InlineData(1, 10, 0, 0, 0)>
    <InlineData(10, 10, 0, 0, 0)>
    <InlineData(100, 1, 0, 0, 0)>
    <InlineData(20, 10, 0, 0, 5)>
    <InlineData(20, 10, 5, 3, 5)>
    <InlineData(20, 10, 10, 5, 5)>
    <InlineData(Integer.MaxValue, 10, Integer.MaxValue, 9, 1)>
    Public Sub ScrollbarThumbTracksTheVisibleRows(lineCount As Integer, bodyHeight As Integer, topRow As Integer,
                                                 expectedStart As Integer, expectedLength As Integer)
        Assert.Equal((expectedStart, expectedLength), Editor.GetScrollbarThumb(lineCount, bodyHeight, topRow))
    End Sub

    <Fact>
    Public Sub RowKeepsSearchColorsInsideAndOutsideTheSelection()
        Dim matches As (Integer, Integer)() = {(2, 4), (7, 9)}
        Dim row = ConsoleRenderer.FormatRow("abcdefghij", 0, 10, matches, (0, 6))

        Assert.Equal({"", "sab", "hcd", "sef", "pg", "hhi", "pj"}, row.Split(ChrW(27)))
    End Sub

    <Fact>
    Public Sub RowClipsSelectedWideTextAndResetsColorAtTheRightEdge()
        Dim matches As (Integer, Integer)() = {(2, 3)}
        Dim row = ConsoleRenderer.FormatRow("日a語", 1, 4, matches, (0, 5))

        Assert.Equal({"", "s ", "ha", "s語", "p"}, row.Split(ChrW(27)))
    End Sub

    <Fact>
    Public Sub SearchMatchKeepsItsBackgroundAcrossSelectionBoundaries()
        Dim matches As (Integer, Integer)() = {(0, 5)}
        Dim row = ConsoleRenderer.FormatRow("abcde", 0, 5, matches, (1, 4))

        Assert.Equal({"", "habcde", "p"}, row.Split(ChrW(27)))
    End Sub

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
