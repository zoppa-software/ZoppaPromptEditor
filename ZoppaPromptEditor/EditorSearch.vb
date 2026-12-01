Imports System.Runtime.CompilerServices

Friend NotInheritable Class EditorSearch
    Private ReadOnly document As Document
    Private ReadOnly pattern As Utf8Pattern
    Private ReadOnly matches As New ConditionalWeakTable(Of IReadOnlyList(Of Byte), (Start As Integer, [End] As Integer)())

    Public Sub New(document As Document, query As String)
        Me.document = document
        pattern = New Utf8Pattern(query)
    End Sub

    Public Function Find(cursor As (Row As Integer, ByteOffset As Integer)) As (
        Count As Long, Target As (Row As Integer, ByteOffset As Integer)?)
        Dim count As Long
        Dim first As (Row As Integer, ByteOffset As Integer)? = Nothing
        Dim target As (Row As Integer, ByteOffset As Integer)? = Nothing
        For row = 0 To document.Count - 1
            Dim ranges = matches.GetValue(document(row), AddressOf ScanLine)
            count += ranges.Length
            If ranges.Length = 0 Then Continue For
            If Not first.HasValue Then first = (row, ranges(0).Start)
            If target.HasValue OrElse row < cursor.Row Then Continue For
            Dim offset = If(row = cursor.Row, cursor.ByteOffset, 0)
            For Each range In ranges
                If range.Start < offset Then Continue For
                target = (row, range.Start)
                Exit For
            Next
        Next

        target = If(target, first)
        If target.HasValue Then
            Dim location = target.Value
            target = CursorAtMatch(location.Row, location.ByteOffset)
        End If
        Return (count, target)
    End Function

    Public Function FindAdjacent(cursor As (Row As Integer, ByteOffset As Integer), backward As Boolean
                                 ) As (Row As Integer, ByteOffset As Integer)?
        Dim row = cursor.Row
        ' A match can begin inside a text element. Skip that whole element when moving forward.
        Dim limit = If(backward, cursor.ByteOffset, Utf8Text.NextBoundary(document(row), cursor.ByteOffset))
        For visited = 0 To document.Count
            Dim ranges = matches.GetValue(document(row), AddressOf ScanLine)
            Dim index = If(backward, ranges.Length - 1, 0)
            If visited = 0 Then
                index = If(backward, Array.FindLastIndex(ranges, Function(range) range.Start < limit),
                           Array.FindIndex(ranges, Function(range) range.Start >= limit))
            End If
            If index >= 0 AndAlso index < ranges.Length Then Return CursorAtMatch(row, ranges(index).Start)

            row = If(backward, If(row = 0, document.Count - 1, row - 1), If(row = document.Count - 1, 0, row + 1))
        Next
        Return Nothing
    End Function

    Private Function CursorAtMatch(row As Integer, offset As Integer) As (Row As Integer, ByteOffset As Integer)
        Return (row, Utf8Text.PreviousBoundary(document(row), offset + 1))
    End Function

    Public Iterator Function HighlightCells(row As Integer) As IEnumerable(Of (Start As Integer, [End] As Integer))
        If row >= document.Count Then Return
        Dim line = document(row)
        Dim ranges = matches.GetValue(line, AddressOf ScanLine)
        If ranges.Length = 0 Then Return

        Dim index = 0
        Dim cell = 0
        Dim start = -1
        For Each element In Utf8Text.Elements(line)
            While index < ranges.Length AndAlso ranges(index).End <= element.Offset
                index += 1
            End While
            Dim marked = index < ranges.Length AndAlso ranges(index).Start < element.EndOffset
            If marked Then
                If start < 0 Then start = cell
            ElseIf start >= 0 Then
                Yield (start, cell)
                start = -1
            End If
            If index = ranges.Length Then Exit For
            cell += Display.CellWidth(element.Scalar, cell)
        Next
        If start >= 0 Then Yield (start, cell)
    End Function

    Private Function ScanLine(line As IReadOnlyList(Of Byte)) As (Start As Integer, [End] As Integer)()
        Return pattern.FindMatches(line, allowOverlap:=True).ToArray()
    End Function
End Class
