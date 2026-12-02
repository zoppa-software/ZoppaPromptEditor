Imports System.Collections.Specialized
Imports System.Configuration
Imports System.Globalization

Friend NotInheritable Class EditorColors
    Private Shared ReadOnly ConsolePalette As Integer() = {
        &H0, &H80, &H8000, &H8080, &H800000, &H800080, &H808000, &HC0C0C0,
        &H808080, &HFF, &HFF00, &HFFFF, &HFF0000, &HFF00FF, &HFFFF00, &HFFFFFF
    }

    Public ReadOnly Property LineNumber As (Rgb As Integer, Fallback As ConsoleColor)
    Public ReadOnly Property EmptyLineMarker As (Rgb As Integer, Fallback As ConsoleColor)
    Public ReadOnly Property HighlightBackground As (Rgb As Integer, Fallback As ConsoleColor)
    Public ReadOnly Property HighlightForeground As ConsoleColor
    Public ReadOnly Property HighlightFallbackForeground As ConsoleColor
    Public ReadOnly Property CommandBackground As (Rgb As Integer, Fallback As ConsoleColor)

    Public Sub New(settings As NameValueCollection)
        LineNumber = ReadColor(settings("LineNumberColor"), &HFFF2A8, ConsoleColor.Yellow)
        EmptyLineMarker = ReadColor(settings("EmptyLineMarkerColor"), &H244A99, ConsoleColor.DarkBlue)
        HighlightBackground = ReadColor(settings("HighlightBackgroundColor"), &HC7EBC5, ConsoleColor.Green)
        CommandBackground = ReadColor(settings("CommandBackgroundColor"), &H404040, ConsoleColor.DarkGray)
        HighlightForeground = ContrastingForeground(HighlightBackground.Rgb)
        HighlightFallbackForeground = ContrastingForeground(ConsolePalette(CInt(HighlightBackground.Fallback)))
    End Sub

    Public Shared Function Load() As EditorColors
        Try
            Return New EditorColors(ConfigurationManager.AppSettings)
        Catch ex As ConfigurationErrorsException
            Return New EditorColors(New NameValueCollection())
        End Try
    End Function

    Private Shared Function ContrastingForeground(rgb As Integer) As ConsoleColor
        Dim red = (rgb >> 16) And &HFF
        Dim green = (rgb >> 8) And &HFF
        Dim blue = rgb And &HFF
        Dim brightness = 299 * red + 587 * green + 114 * blue
        Return If(brightness >= 128000, ConsoleColor.Black, ConsoleColor.White)
    End Function

    Private Shared Function ReadColor(value As String, defaultRgb As Integer,
                                      fallback As ConsoleColor) As (Rgb As Integer, Fallback As ConsoleColor)
        Dim text = If(value, "").Trim()
        Dim rgb As Integer
        If text.Length <> 7 OrElse text(0) <> "#"c OrElse
            Not Integer.TryParse(text.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, rgb) Then
            Return (defaultRgb, fallback)
        End If
        Return (rgb, If(rgb = defaultRgb, fallback, NearestConsoleColor(rgb)))
    End Function

    Private Shared Function NearestConsoleColor(rgb As Integer) As ConsoleColor
        Dim bestIndex = 0
        Dim bestDistance = Integer.MaxValue
        For index = 0 To ConsolePalette.Length - 1
            Dim candidate = ConsolePalette(index)
            Dim red = ((rgb >> 16) And &HFF) - ((candidate >> 16) And &HFF)
            Dim green = ((rgb >> 8) And &HFF) - ((candidate >> 8) And &HFF)
            Dim blue = (rgb And &HFF) - (candidate And &HFF)
            Dim distance = red * red + green * green + blue * blue
            If distance < bestDistance Then
                bestIndex = index
                bestDistance = distance
            End If
        Next
        Return CType(bestIndex, ConsoleColor)
    End Function
End Class
