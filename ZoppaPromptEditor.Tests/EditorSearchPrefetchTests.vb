Imports Xunit

Public Class EditorSearchPrefetchTests
    <Fact>
    Public Sub EditedLineIsNotHighlightedFromAPrefetchedResult()
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "abc")
        buffer.Split(0, 3)
        buffer.Insert(1, 0, "xabc")
        Dim search As New EditorSearch(buffer, "abc")
        search.Prefetch(0, 1)

        ' 行の内容を変えると、先読みの結果は使われず、現在の内容で計算される。
        buffer.Remove(0, 0, 3)
        Assert.Empty(search.HighlightCells(0))
        Dim cells = search.HighlightCells(1).ToArray()
        Assert.Single(cells)
        Assert.Equal((1, 4), cells(0))
    End Sub

    <Fact>
    Public Sub PrefetchClampsTheWindowToTheDocument()
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "x")
        buffer.Split(0, 1)
        Dim search As New EditorSearch(buffer, "x")

        search.Prefetch(-100, 500)
        search.Prefetch(5, 1)
        Assert.Single(search.HighlightCells(0).ToArray())
        Assert.Empty(search.HighlightCells(1))
    End Sub

    <Fact>
    Public Sub PrefetchedRowsMatchTheSameRowsAfterAWindowMove()
        Dim buffer = Document.Open(Nothing)
        For row = 0 To 99
            If row > 0 Then buffer.Split(row - 1, buffer(row - 1).Count)
            buffer.Insert(row, 0, If(row Mod 2 = 0, "xa", "ab"))
        Next
        Dim search As New EditorSearch(buffer, "x")

        search.Prefetch(40, 50)
        search.Prefetch(0, 5)
        For row = 0 To 99
            Dim cells = search.HighlightCells(row).ToArray()
            If row Mod 2 = 0 Then
                Assert.Single(cells)
                Assert.Equal((0, 1), cells(0))
            Else
                Assert.Empty(cells)
            End If
        Next
    End Sub
End Class
