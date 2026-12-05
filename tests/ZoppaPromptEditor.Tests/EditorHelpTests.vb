Imports Xunit

Public Class EditorHelpTests
    <Fact>
    Public Sub HeadingStyleSurvivesWrappingAndSkipsVersionAndBody()
        Dim help As New EditorHelp()
        Dim allLines = help.GetStyledPage(200, 1000)
        Assert.True(allLines(0).IsHeading)
        Assert.False(allLines(1).IsHeading)
        Dim overview = Array.FindIndex(allLines, Function(line) line.Text = "概要" OrElse line.Text = "Overview")
        Assert.True(overview > 0)
        Assert.True(allLines(overview).IsHeading)
        Assert.False(allLines(overview + 1).IsHeading)

        Dim section = Array.FindIndex(allLines, Function(line) line.Text = "キー操作・コマンドの説明" OrElse
                                                                 line.Text = "Keys and commands")
        Assert.True(section > overview)
        Assert.True(allLines(section).IsHeading)
        Dim firstSubheading = allLines(section + 2)
        Assert.Contains(firstSubheading.Text, {"  編集", "  Editing"})
        Assert.False(firstSubheading.IsHeading)
        Assert.StartsWith("    ", allLines(section + 3).Text)

        Dim wrappedTitle = Display.Wrap(allLines(0).Text, 4).ToArray()
        Assert.True(wrappedTitle.Length > 1)
        Dim page = help.GetStyledPage(4, wrappedTitle.Length + 1)
        Assert.Equal(wrappedTitle, page.Take(wrappedTitle.Length).Select(Function(line) line.Text))
        Assert.All(page.Take(wrappedTitle.Length), Sub(line) Assert.True(line.IsHeading))
        Assert.False(page.Last().IsHeading)
    End Sub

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
