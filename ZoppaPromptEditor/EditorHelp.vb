Friend NotInheritable Class EditorHelp
    Private ReadOnly sourceLines As String() =
        EditorResources.GetText(EditorMessage.HelpBody).Split({vbCrLf, vbLf, vbCr}, StringSplitOptions.None)
    Private topLine As Integer
    Private maxTopLine As Integer

    Public Sub Scroll(distance As Integer)
        topLine = Math.Max(0, Math.Min(maxTopLine, topLine + distance))
    End Sub

    Public Function GetPage(width As Integer, height As Integer) As String()
        Dim lines = sourceLines.SelectMany(Function(line) Display.Wrap(line, width)).ToArray()
        maxTopLine = Math.Max(0, lines.Length - height)
        topLine = Math.Min(topLine, maxTopLine)
        Return lines.Skip(topLine).Take(height).ToArray()
    End Function
End Class
