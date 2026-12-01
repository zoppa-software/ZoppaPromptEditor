Imports System.Globalization
Imports System.Text

Friend Module FileEncodings
    Public Function TryResolve(name As String, ByRef fileEncoding As Encoding) As Boolean
        Dim normalized = name.ToLowerInvariant()
        Select Case normalized
            Case "utf-8-bom", "utf8-bom"
                fileEncoding = New UTF8Encoding(True, True)
                Return True
            Case "utf8"
                normalized = "utf-8"
            Case "sjis", "shift-jis"
                normalized = "shift_jis"
        End Select

        Dim codePage As Integer
        Dim identifier = If(normalized.StartsWith("cp", StringComparison.Ordinal), normalized.Substring(2), normalized)
        Try
            fileEncoding = If(Integer.TryParse(identifier, NumberStyles.None, CultureInfo.InvariantCulture, codePage),
                              Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback),
                              Encoding.GetEncoding(normalized, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback))
            If fileEncoding.CodePage = Utf8Text.StrictUtf8.CodePage Then fileEncoding = Utf8Text.StrictUtf8
            Return True
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
            fileEncoding = Nothing
            Return False
        End Try
    End Function
End Module
