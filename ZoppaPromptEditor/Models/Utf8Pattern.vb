Friend NotInheritable Class Utf8Pattern
    Private ReadOnly pattern As Byte()
    Private ReadOnly prefixes As Integer()

    Public Sub New(text As String)
        pattern = Utf8Text.StrictUtf8.GetBytes(text)
        ReDim prefixes(pattern.Length - 1)
        For index = 1 To pattern.Length - 1
            prefixes(index) = ExtendMatch(prefixes(index - 1), pattern(index))
        Next
    End Sub

    Public Function FindMatches(line As IReadOnlyList(Of Byte), allowOverlap As Boolean) As IEnumerable(Of (Start As Integer, [End] As Integer))
        If pattern.Length = 0 OrElse line.Count < pattern.Length Then
            Return Array.Empty(Of (Integer, Integer))()
        End If

        Dim bytes = TryCast(line, Byte())
        If bytes IsNot Nothing Then Return FindInArray(bytes, allowOverlap)
        Return FindInList(line, allowOverlap)
    End Function

    Private Iterator Function FindInArray(line As Byte(), allowOverlap As Boolean) As IEnumerable(Of (Start As Integer, [End] As Integer))
        Dim patternLength = pattern.Length
        Dim first = pattern(0)
        Dim lastStart = line.Length - patternLength
        Dim afterMatch = If(allowOverlap, prefixes(patternLength - 1), 0)
        Dim length = 0
        Dim offset = 0
        While offset < line.Length
            If length = 0 Then
                If offset > lastStart Then Return
                If line(offset) <> first Then
                    ' With no partial match, only the first pattern byte can start a match.
                    offset = Array.IndexOf(line, first, offset + 1, lastStart - offset)
                    If offset < 0 Then Return
                End If
                length = 1
            Else
                Dim value = line(offset)
                While length > 0 AndAlso pattern(length) <> value
                    length = prefixes(length - 1)
                End While
                If pattern(length) = value Then length += 1
            End If
            offset += 1
            If length = patternLength Then
                Yield (offset - length, offset)
                length = afterMatch
            End If
        End While
    End Function

    Private Iterator Function FindInList(line As IReadOnlyList(Of Byte), allowOverlap As Boolean) As IEnumerable(Of (Start As Integer, [End] As Integer))
        Dim length = 0
        Dim offset = 0
        For Each value In line
            length = ExtendMatch(length, value)
            offset += 1
            If length = pattern.Length Then
                Yield (offset - length, offset)
                length = If(allowOverlap, prefixes(length - 1), 0)
            End If
        Next
    End Function

    Private Function ExtendMatch(length As Integer, value As Byte) As Integer
        While length > 0 AndAlso pattern(length) <> value
            length = prefixes(length - 1)
        End While
        Return If(pattern(length) = value, length + 1, length)
    End Function
End Class
