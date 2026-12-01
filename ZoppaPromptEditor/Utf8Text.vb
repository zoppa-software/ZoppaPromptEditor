Imports System.Globalization
Imports System.Text

Friend Module Utf8Text
    Public ReadOnly StrictUtf8 As New UTF8Encoding(False, True)

    Public Function PreviousBoundary(bytes As IReadOnlyList(Of Byte), offset As Integer) As Integer
        Dim previous = 0
        For Each element In Elements(bytes)
            If element.Offset >= offset Then Exit For
            previous = element.Offset
        Next
        Return previous
    End Function

    Public Function NextBoundary(bytes As IReadOnlyList(Of Byte), offset As Integer) As Integer
        For Each element In Elements(bytes)
            If element.Offset > offset Then Return element.Offset
        Next
        Return bytes.Count
    End Function

    Public Function CellAtOffset(bytes As IReadOnlyList(Of Byte), offset As Integer) As Integer
        Dim cell = 0
        For Each element In Elements(bytes)
            If element.Offset >= offset Then Exit For
            cell += Display.CellWidth(element.Scalar, cell)
        Next
        Return cell
    End Function

    Public Function OffsetAtCell(bytes As IReadOnlyList(Of Byte), targetCell As Integer) As Integer
        Dim cell = 0
        For Each element In Elements(bytes)
            cell += Display.CellWidth(element.Scalar, cell)
            If cell > targetCell Then Return element.Offset
        Next
        Return bytes.Count
    End Function

    Friend Iterator Function Elements(bytes As IReadOnlyList(Of Byte)) As IEnumerable(Of (Offset As Integer, Scalar As Integer, EndOffset As Integer))
        Dim position = 0
        While position < bytes.Count
            Dim start = position
            Dim scalar = ReadScalar(bytes, position)
            If position < bytes.Count AndAlso bytes(position) >= &H80 Then
                ' Match .NET Framework StringInfo: a base character groups with following combining marks.
                Dim category = GetCategory(scalar)
                If Not IsCombining(category) AndAlso category <> UnicodeCategory.Control AndAlso
                    category <> UnicodeCategory.Format AndAlso category <> UnicodeCategory.OtherNotAssigned Then
                    Dim nextPosition = position
                    While nextPosition < bytes.Count AndAlso bytes(nextPosition) >= &H80
                        Dim nextScalar = ReadScalar(bytes, nextPosition)
                        If Not IsCombining(GetCategory(nextScalar)) Then Exit While
                        position = nextPosition
                    End While
                End If
            End If
            Yield (start, scalar, position)
        End While
    End Function

    Private Function ReadScalar(bytes As IReadOnlyList(Of Byte), ByRef position As Integer) As Integer
        ' File input and inserted text are validated before entering the buffer.
        Dim first As Integer = bytes(position)
        position += 1
        If first < &H80 Then Return first

        Dim continuationCount = If(first < &HE0, 1, If(first < &HF0, 2, 3))
        Dim scalar = first And (&H7F >> (continuationCount + 1))
        For index = 1 To continuationCount
            scalar = (scalar << 6) Or (bytes(position) And &H3F)
            position += 1
        Next
        Return scalar
    End Function

    Private Function GetCategory(scalar As Integer) As UnicodeCategory
        If scalar <= &HFFFF Then Return CharUnicodeInfo.GetUnicodeCategory(ChrW(scalar))
        Return CharUnicodeInfo.GetUnicodeCategory(Char.ConvertFromUtf32(scalar), 0)
    End Function

    Private Function IsCombining(category As UnicodeCategory) As Boolean
        Return category = UnicodeCategory.NonSpacingMark OrElse category = UnicodeCategory.SpacingCombiningMark OrElse
            category = UnicodeCategory.EnclosingMark
    End Function
End Module
