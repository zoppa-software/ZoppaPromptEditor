Imports System.Collections.Specialized
Imports System.Configuration
Imports System.Globalization

''' <summary>設定から表示要素の RGB 色と標準コンソール色を決める。</summary>
Friend NotInheritable Class EditorColors
    ''' <summary>標準コンソール16色の RGB 値を ConsoleColor の順に並べたパレット。</summary>
    Private Shared ReadOnly ConsolePalette As Integer() = {
        &H0, &H80, &H8000, &H8080, &H800000, &H800080, &H808000, &HC0C0C0,
        &H808080, &HFF, &HFF00, &HFFFF, &HFF0000, &HFF00FF, &HFFFF00, &HFFFFFF
    }

    ''' <summary>行番号の前景色。</summary>
    Public ReadOnly Property LineNumber As (Rgb As Integer, Fallback As ConsoleColor)

    ''' <summary>文書末尾より下に表示する行マーカーの前景色。</summary>
    Public ReadOnly Property EmptyLineMarker As (Rgb As Integer, Fallback As ConsoleColor)

    ''' <summary>Microsoft Edit の内蔵パレットを基準にした選択背景色。</summary>
    Public ReadOnly Property SelectionBackground As (Rgb As Integer, Fallback As ConsoleColor) = (&H779AE3, ConsoleColor.Gray)

    ''' <summary>選択範囲の前景色。</summary>
    Public ReadOnly Property SelectionForeground As (Rgb As Integer, Fallback As ConsoleColor) = (&H0, ConsoleColor.Black)

    ''' <summary>検索結果に使う強調背景色。</summary>
    Public ReadOnly Property HighlightBackground As (Rgb As Integer, Fallback As ConsoleColor)

    ''' <summary>RGB の強調背景に合わせた前景色。</summary>
    Public ReadOnly Property HighlightForeground As ConsoleColor

    ''' <summary>標準コンソール色の強調背景に合わせた前景色。</summary>
    Public ReadOnly Property HighlightFallbackForeground As ConsoleColor

    ''' <summary>最下行に使う背景色。</summary>
    Public ReadOnly Property CommandBackground As (Rgb As Integer, Fallback As ConsoleColor)

    ''' <summary>設定を読み取り、表示要素の色と強調時の前景色を決める。</summary>
    ''' <param name="settings">アプリケーションの配色設定。</param>
    Public Sub New(settings As NameValueCollection)
        LineNumber = ReadColor(settings("LineNumberColor"), &HFFF2A8, ConsoleColor.Yellow)
        EmptyLineMarker = ReadColor(settings("EmptyLineMarkerColor"), &H244A99, ConsoleColor.DarkBlue)
        HighlightBackground = ReadColor(settings("HighlightBackgroundColor"), &HC7EBC5, ConsoleColor.Green)
        CommandBackground = ReadColor(settings("CommandBackgroundColor"), &H404040, ConsoleColor.DarkGray)
        HighlightForeground = ContrastingForeground(HighlightBackground.Rgb)
        HighlightFallbackForeground = ContrastingForeground(ConsolePalette(CInt(HighlightBackground.Fallback)))
    End Sub

    ''' <summary>アプリケーション設定から配色を作る。設定が読めない場合は既定色を使う。</summary>
    Public Shared Function Load() As EditorColors
        Try
            Return New EditorColors(ConfigurationManager.AppSettings)
        Catch ex As ConfigurationErrorsException
            Return New EditorColors(New NameValueCollection())
        End Try
    End Function

    ''' <summary>背景の明るさから黒または白の前景色を選ぶ。</summary>
    Private Shared Function ContrastingForeground(rgb As Integer) As ConsoleColor
        Dim red = (rgb >> 16) And &HFF
        Dim green = (rgb >> 8) And &HFF
        Dim blue = rgb And &HFF
        Dim brightness = 299 * red + 587 * green + 114 * blue
        Return If(brightness >= 128000, ConsoleColor.Black, ConsoleColor.White)
    End Function

    ''' <summary>設定値を RGB と標準コンソール色に変換し、無効な値には既定色を使う。</summary>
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

    ''' <summary>RGB 成分の距離が最も小さい標準コンソール色を返す。</summary>
    Private Shared Function NearestConsoleColor(rgb As Integer) As ConsoleColor
        ' RGB の距離は、赤、緑、青の差の二乗の和で計算する。平方根は不要。
        Dim bestIndex = 0
        Dim bestDistance = Integer.MaxValue

        ' 標準コンソール色のパレットを走査し、距離が最小の色を選ぶ。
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
