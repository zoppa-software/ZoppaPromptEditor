Imports System.Collections.Specialized
Imports Xunit

Public Class EditorColorsTests
    <Theory>
    <InlineData(&H0, &HFFFFFF, &H262626, &H404040)>
    <InlineData(&HFFFFFF, &H0, &HD9D9D9, &HBFBFBF)>
    <InlineData(&H204080, &HE0E0E0, &H3D588E, &H506898)>
    Public Sub BlendsCursorAndStatusBackgroundsWithTerminalColors(background As Integer, foreground As Integer,
                                                               cursorRgb As Integer, statusRgb As Integer)
        Dim colors As New EditorColors(New NameValueCollection())
        colors.ApplyTerminalColor(False, background)
        colors.ApplyTerminalColor(True, foreground)

        Assert.Equal(cursorRgb, colors.CursorLineBackground.Rgb)
        Assert.Equal(statusRgb, colors.CommandBackground.Rgb)
    End Sub

    <Fact>
    Public Sub ConsolePaletteSuppliesFallbackColorsAndPreservesTheExplicitBarBackground()
        Dim colors As New EditorColors(New NameValueCollection From {{"CommandBackgroundColor", "#202020"}})
        Dim palette(15) As Integer
        palette(0) = &HFFFFFF
        palette(1) = &HD0D0D0
        colors.ApplyConsolePalette(palette, 7, 0)

        Assert.Equal((&HD9D9D9, ConsoleColor.DarkBlue), colors.CursorLineBackground)
        Assert.Equal((&H202020, ConsoleColor.Black), colors.CommandBackground)
    End Sub

    <Fact>
    Public Sub ParsesTerminalColorRepliesWithBothTerminators()
        Dim escape = ChrW(27)
        Assert.Equal((True, &HFFFFFF), ConsoleInputReader.ParseColorReply(escape & "]10;rgb:ffff/ffff/ffff" & escape & "\").Value)
        Assert.Equal((False, &H204080), ConsoleInputReader.ParseColorReply(escape & "]11;rgb:20/40/80" & ChrW(7)).Value)
        Assert.False(ConsoleInputReader.ParseColorReply(escape & "]11;rgb:20/xx/80" & ChrW(7)).HasValue)
    End Sub

    <Fact>
    Public Sub ColorRepliesSplitAcrossInputReadsDoNotReachTheEditorAsKeys()
        Dim colors As New EditorColors(New NameValueCollection())
        Dim escape = ChrW(27)
        Dim replies = escape & "]10;rgb:0000/0000/0000" & escape & "\" &
            escape & "]11;rgb:ffff/ffff/ffff" & escape & "\"
        Using input As New ConsoleInputReader()
            For Each character In replies
                Dim key As New ConsoleKeyInfo(character, CType(0, ConsoleKey), False, False, False)
                Assert.True(input.ReadColorReply(key, AddressOf colors.ApplyTerminalColor,
                                                Sub(unexpected) Assert.Fail($"Unexpected key {unexpected.KeyChar}")))
            Next
        End Using
        Assert.Equal(&HD9D9D9, colors.CursorLineBackground.Rgb)
        Assert.Equal(&HBFBFBF, colors.CommandBackground.Rgb)
    End Sub

    <Fact>
    Public Sub MissingAndInvalidColorsUseTheDefaultForegrounds()
        Dim settings As New NameValueCollection From {
            {"LineNumberColor", "#nope"}
        }
        Dim colors As New EditorColors(settings)

        Assert.Equal((&HFFF2A8, ConsoleColor.Yellow), colors.LineNumber)
        Assert.Equal((&H244A99, ConsoleColor.DarkBlue), colors.EmptyLineMarker)
        Assert.Equal((&HFF00, ConsoleColor.Green), colors.HighlightForeground)
        Assert.Equal((&H6400, ConsoleColor.DarkGreen), colors.HighlightBackground)
        Assert.Equal((&H2D2D2D, ConsoleColor.DarkGray), colors.CursorLineBackground)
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
            {"HighlightForegroundColor", "#000080"}
        }
        Dim colors As New EditorColors(settings)

        Assert.Equal((&HFF0000, ConsoleColor.Red), colors.LineNumber)
        Assert.Equal((&HFF00, ConsoleColor.Green), colors.EmptyLineMarker)
        Assert.Equal((&H80, ConsoleColor.DarkBlue), colors.HighlightForeground)
        Assert.Equal((&H779AE3, ConsoleColor.Gray), colors.SelectionBackground)
        Assert.Equal((&H0, ConsoleColor.Black), colors.SelectionForeground)
    End Sub
End Class
