Imports Xunit

Public Class EditorHelpTests
    <Fact>
    Public Sub ScrollStopsAtTheLastPageAndClampsAfterResize()
        Const width As Integer = 20
        Dim help As New EditorHelp()
        Dim allLines = help.GetPage(width, 1000)
        Assert.All(allLines, Sub(line) Assert.InRange(Display.Width(line), 0, width))

        help.GetPage(width, 3)
        help.Scroll(allLines.Length)
        Assert.Equal(Of String)(allLines.Skip(allLines.Length - 3), help.GetPage(width, 3))
        Assert.Equal(Of String)(allLines, help.GetPage(width, 1000))
    End Sub
End Class
