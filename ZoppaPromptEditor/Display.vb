Imports System.Globalization
Imports System.Text

Friend Module Display
    Public Function Width(text As String) As Integer
        Dim endCell = 0
        For Each element In Elements(text)
            endCell = element.Cell + element.Width
        Next
        Return endCell
    End Function

    Public Function IndexAtCell(text As String, cell As Integer) As Integer
        For Each element In Elements(text)
            If element.Cell + element.Width > cell Then Return element.Index
        Next
        Return text.Length
    End Function

    Public Function Slice(text As String, start As Integer, width As Integer, ByRef cells As Integer) As String
        Dim result As New StringBuilder()
        cells = 0
        If width = 0 Then Return ""

        For Each element In Elements(text)
            If element.Cell >= start + width Then Exit For
            Dim endCell = element.Cell + element.Width
            If endCell <= start Then Continue For

            Dim visible = Math.Min(endCell, start + width) - Math.Max(start, element.Cell)
            If element.Text = vbTab OrElse visible < element.Width Then
                result.Append(" "c, visible)
            ElseIf Char.IsControl(element.Text(0)) Then
                result.Append("?"c)
            Else
                result.Append(element.Text)
            End If
            cells += visible
        Next
        Return result.ToString()
    End Function

    Public Iterator Function Wrap(text As String, width As Integer) As IEnumerable(Of String)
        Dim start = 0
        Dim startCell = 0
        For Each element In Elements(text)
            If element.Index > start AndAlso element.Cell + element.Width - startCell > width Then
                Yield text.Substring(start, element.Index - start)
                start = element.Index
                startCell = element.Cell
            End If
        Next
        Yield text.Substring(start)
    End Function

    Private Iterator Function Elements(text As String) As IEnumerable(Of (Text As String, Index As Integer, Cell As Integer, Width As Integer))
        Dim cell = 0
        Dim enumerator = StringInfo.GetTextElementEnumerator(text)
        While enumerator.MoveNext()
            Dim element = enumerator.GetTextElement()
            Dim scalar = Char.ConvertToUtf32(element, 0)
            Dim width = CellWidth(scalar, cell)
            Yield (element, enumerator.ElementIndex, cell, width)
            cell += width
        End While
    End Function

    Public Function CellWidth(scalar As Integer, cell As Integer) As Integer
        Return If(scalar = 9, 4 - cell Mod 4, If(IsWide(scalar), 2, 1))
    End Function

    Private Function IsWide(scalar As Integer) As Boolean
        Select Case scalar
            Case &H1100 To &H115F, &H2329 To &H232A, &H2E80 To &HA4CF, &HAC00 To &HD7A3,
                 &HF900 To &HFAFF, &HFE10 To &HFE19, &HFE30 To &HFE6F, &HFF01 To &HFF60,
                 &HFFE0 To &HFFE6, &H1F300 To &H1FAFF, &H20000 To &H3FFFD
                Return True
            Case Else
                Return False
        End Select
    End Function
End Module
