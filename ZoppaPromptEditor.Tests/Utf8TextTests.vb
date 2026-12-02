Imports System.Linq
Imports System.Text
Imports Xunit

Public Class Utf8TextTests
    <Fact>
    Public Sub LongLineQueriesMatchFullScanAtEveryOffset()
        ' 1024 バイト以上の行にして、チェックポイントを使う経路を通す。結合文字、タブ、全角文字を含める。
        Dim unit = "ab日e" & ChrW(&H301) & ChrW(9) & "😀"
        Dim bytes = Encoding.UTF8.GetBytes(String.Concat(Enumerable.Repeat(unit, 200)))
        Assert.True(bytes.Length >= 1024)

        For offset = 0 To bytes.Length
            Assert.Equal(ReferencePrevious(bytes, offset), Utf8Text.PreviousBoundary(bytes, offset))
            Assert.Equal(ReferenceNext(bytes, offset), Utf8Text.NextBoundary(bytes, offset))
            Assert.Equal(ReferenceCell(bytes, offset), Utf8Text.CellAtOffset(bytes, offset))
        Next

        Dim maxCell = ReferenceCell(bytes, bytes.Length)
        For cell = 0 To maxCell + 1
            Assert.Equal(ReferenceOffsetAtCell(bytes, cell), Utf8Text.OffsetAtCell(bytes, cell))
        Next
    End Sub

    <Fact>
    Public Sub PrefetchedCheckpointsGiveTheSameResults()
        Dim unit = "ab日e" & ChrW(&H301) & ChrW(9) & "😀"
        Dim bytes = Encoding.UTF8.GetBytes(String.Concat(Enumerable.Repeat(unit, 200)))
        Dim shortLine = Encoding.UTF8.GetBytes("短い行")

        Utf8Text.PrefetchCheckpoints({CType(bytes, IReadOnlyList(Of Byte)), shortLine})
        For offset = 0 To bytes.Length
            Assert.Equal(ReferenceCell(bytes, offset), Utf8Text.CellAtOffset(bytes, offset))
            Assert.Equal(ReferenceNext(bytes, offset), Utf8Text.NextBoundary(bytes, offset))
        Next
    End Sub

    ' 以下は、チェックポイントを使わない従来の全走査による基準の実装。

    Private Shared Function ReferencePrevious(bytes As Byte(), offset As Integer) As Integer
        Dim previous = 0
        For Each element In Utf8Text.Elements(bytes)
            If element.Offset >= offset Then Exit For
            previous = element.Offset
        Next
        Return previous
    End Function

    Private Shared Function ReferenceNext(bytes As Byte(), offset As Integer) As Integer
        For Each element In Utf8Text.Elements(bytes)
            If element.Offset > offset Then Return element.Offset
        Next
        Return bytes.Length
    End Function

    Private Shared Function ReferenceCell(bytes As Byte(), offset As Integer) As Integer
        Dim cell = 0
        For Each element In Utf8Text.Elements(bytes)
            If element.Offset >= offset Then Exit For
            cell += Display.CellWidth(element.Scalar, cell)
        Next
        Return cell
    End Function

    Private Shared Function ReferenceOffsetAtCell(bytes As Byte(), targetCell As Integer) As Integer
        Dim cell = 0
        For Each element In Utf8Text.Elements(bytes)
            cell += Display.CellWidth(element.Scalar, cell)
            If cell > targetCell Then Return element.Offset
        Next
        Return bytes.Length
    End Function
End Class
