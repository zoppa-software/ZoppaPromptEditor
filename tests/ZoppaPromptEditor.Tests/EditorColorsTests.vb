Imports System.Collections.Specialized
Imports Xunit

Public Class EditorColorsTests
    <Fact>
    Public Sub MissingAndInvalidColorsUseTheDefaultForegrounds()
        Dim settings As New NameValueCollection From {
            {"LineNumberColor", "#nope"}
        }
        Dim colors As New EditorColors(settings)

        Assert.Equal((&HFFF2A8, ConsoleColor.Yellow), colors.LineNumber)
        Assert.Equal((&H244A99, ConsoleColor.DarkBlue), colors.EmptyLineMarker)
        Assert.Equal((&HC7EBC5, ConsoleColor.Green), colors.HighlightBackground)
        Assert.Equal(ConsoleColor.Black, colors.HighlightForeground)
        Assert.Equal((&H404040, ConsoleColor.DarkGray), colors.CommandBackground)
    End Sub

    <Fact>
    Public Sub ReadsTheCommandLineBackground()
        Dim colors As New EditorColors(New NameValueCollection From {{"CommandBackgroundColor", "#202020"}})

        Assert.Equal((&H202020, ConsoleColor.Black), colors.CommandBackground)
    End Sub

    <Fact>
    Public Sub ReadsRgbForEachDecorationAndMapsItToAConsoleColor()
        Dim settings As New NameValueCollection From {
            {"LineNumberColor", " #ff0000 "},
            {"EmptyLineMarkerColor", "#00FF00"},
            {"HighlightBackgroundColor", "#000080"}
        }
        Dim colors As New EditorColors(settings)

        Assert.Equal((&HFF0000, ConsoleColor.Red), colors.LineNumber)
        Assert.Equal((&HFF00, ConsoleColor.Green), colors.EmptyLineMarker)
        Assert.Equal((&H80, ConsoleColor.DarkBlue), colors.HighlightBackground)
        Assert.Equal(ConsoleColor.White, colors.HighlightForeground)
        Assert.Equal(ConsoleColor.White, colors.HighlightFallbackForeground)
        Assert.Equal((&H779AE3, ConsoleColor.Gray), colors.SelectionBackground)
        Assert.Equal((&H0, ConsoleColor.Black), colors.SelectionForeground)
    End Sub
End Class
