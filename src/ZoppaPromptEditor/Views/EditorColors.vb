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

    Private cursorBackground As (Rgb As Integer, Fallback As ConsoleColor) = (&H2D2D2D, ConsoleColor.DarkGray)
    Private barBackground As (Rgb As Integer, Fallback As ConsoleColor) = (&H404040, ConsoleColor.DarkGray)
    Private ReadOnly hasCommandOverride As Boolean
    Private terminalForeground As Integer?
    Private terminalBackground As Integer?

    ''' <summary>カーソル行の背景色。</summary>
    Public ReadOnly Property CursorLineBackground As (Rgb As Integer, Fallback As ConsoleColor)
        Get
            Return cursorBackground
        End Get
    End Property

    ''' <summary>検索結果の前景色。</summary>
    Public ReadOnly Property HighlightForeground As (Rgb As Integer, Fallback As ConsoleColor)

    ''' <summary>検索結果の背景色。</summary>
    Public ReadOnly Property HighlightBackground As (Rgb As Integer, Fallback As ConsoleColor) = (&H6400, ConsoleColor.DarkGreen)

    ''' <summary>最下行に使う背景色。</summary>
    Public ReadOnly Property CommandBackground As (Rgb As Integer, Fallback As ConsoleColor)
        Get
            Return barBackground
        End Get
    End Property

    ''' <summary>設定を読み取り、表示要素の色を決める。</summary>
    ''' <param name="settings">アプリケーションの配色設定。</param>
    Public Sub New(settings As NameValueCollection)
        LineNumber = ReadColor(settings("LineNumberColor"), &HFFF2A8, ConsoleColor.Yellow)
        EmptyLineMarker = ReadColor(settings("EmptyLineMarkerColor"), &H244A99, ConsoleColor.DarkBlue)
        HighlightForeground = ReadColor(settings("HighlightForegroundColor"), &HFF00, ConsoleColor.Green)
        Dim rgb As Integer
        hasCommandOverride = TryReadRgb(settings("CommandBackgroundColor"), rgb)
        If hasCommandOverride Then barBackground = ReadColor(settings("CommandBackgroundColor"), &H404040, ConsoleColor.DarkGray)
    End Sub

    Friend Sub ApplyConsolePalette(palette As Integer(), foreground As Integer, background As Integer)
        terminalForeground = palette(foreground)
        terminalBackground = palette(background)
        ApplyTerminalBackgrounds()
        cursorBackground.Fallback = NearestConsoleColor(cursorBackground.Rgb, palette, background, foreground)
        If Not hasCommandOverride Then
            barBackground.Fallback = NearestConsoleColor(barBackground.Rgb, palette, background, foreground)
        End If
    End Sub

    Friend Sub ApplyTerminalColor(isForeground As Boolean, rgb As Integer)
        If isForeground Then
            terminalForeground = rgb
        Else
            terminalBackground = rgb
        End If
        ApplyTerminalBackgrounds()
    End Sub

    Private Sub ApplyTerminalBackgrounds()
        If Not terminalBackground.HasValue Then Return
        Dim background = terminalBackground.Value
        Dim foreground = If(terminalForeground, If(background < &H808080, &HFFFFFF, 0))
        cursorBackground.Rgb = Blend(background, foreground, 15)
        If Not hasCommandOverride Then barBackground.Rgb = Blend(background, foreground, 25)
    End Sub

    Private Shared Function Blend(background As Integer, foreground As Integer, percent As Integer) As Integer
        Dim rgb = 0
        For shift = 0 To 16 Step 8
            Dim baseChannel = (background >> shift) And &HFF
            Dim textChannel = (foreground >> shift) And &HFF
            Dim channel = (baseChannel * (100 - percent) + textChannel * percent + 50) \ 100
            rgb = rgb Or (channel << shift)
        Next
        Return rgb
    End Function

    ''' <summary>アプリケーション設定から配色を作る。設定が読めない場合は既定色を使う。</summary>
    Public Shared Function Load() As EditorColors
        Try
            Return New EditorColors(ConfigurationManager.AppSettings)
        Catch ex As ConfigurationErrorsException
            Return New EditorColors(New NameValueCollection())
        End Try
    End Function

    ''' <summary>設定値を RGB と標準コンソール色に変換し、無効な値には既定色を使う。</summary>
    Private Shared Function ReadColor(value As String, defaultRgb As Integer,
                                      fallback As ConsoleColor) As (Rgb As Integer, Fallback As ConsoleColor)
        Dim rgb As Integer
        If Not TryReadRgb(value, rgb) Then Return (defaultRgb, fallback)
        Return (rgb, If(rgb = defaultRgb, fallback, NearestConsoleColor(rgb)))
    End Function

    Private Shared Function TryReadRgb(value As String, ByRef rgb As Integer) As Boolean
        Dim text = If(value, "").Trim()
        Return text.Length = 7 AndAlso text(0) = "#"c AndAlso
            Integer.TryParse(text.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, rgb)
    End Function

    ''' <summary>RGB 成分の距離が最も小さい標準コンソール色を返す。</summary>
    Private Shared Function NearestConsoleColor(rgb As Integer, Optional palette As Integer() = Nothing,
                                               Optional background As Integer = -1, Optional foreground As Integer = -1) As ConsoleColor
        palette = If(palette, ConsolePalette)
        ' RGB の距離は、赤、緑、青の差の二乗の和で計算する。平方根は不要。
        Dim bestIndex = 0
        Dim bestDistance = Integer.MaxValue

        ' 標準コンソール色のパレットを走査し、距離が最小の色を選ぶ。
        For index = 0 To palette.Length - 1
            If index = background OrElse index = foreground Then Continue For
            Dim candidate = palette(index)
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
