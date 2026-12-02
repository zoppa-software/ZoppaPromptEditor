Imports System.Globalization
Imports System.Text

''' <summary>ファイル入出力用の文字コード指定を解決し、変換できない入力を例外として扱うエンコーディングを返す。</summary>
Friend Module FileEncodings

    ''' <summary>ファイル入出力で指定された文字コード名、別名、またはコードページ番号を解決する。</summary>
    ''' <param name="name">呼び出し元で省略や auto を処理した後の文字コード指定。</param>
    ''' <param name="fileEncoding">解決した文字コード。解決できない場合は Nothing。</param>
    ''' <returns>指定された文字コードを利用できる場合は True。</returns>
    Public Function TryResolve(name As String, ByRef fileEncoding As Encoding) As Boolean
        ' 文字コード名と別名は大文字小文字を区別せずに解釈する。
        Dim normalized = name.ToLowerInvariant()

        ' 別名を標準名にそろえる。BOM 付き UTF-8 は専用のエンコーディングを返す。
        Select Case normalized
            Case "utf-8-bom", "utf8-bom"
                ' 保存時に BOM を出力する UTF-8 を作成し、BOM なしに統一する後続処理をスキップする。
                fileEncoding = New UTF8Encoding(True, True)
                Return True
            Case "utf8"
                normalized = "utf-8"
            Case "sjis", "shift-jis"
                normalized = "shift_jis"
        End Select

        ' 932 と cp932 を同じ番号として扱う。番号として解釈できなければ元の名前で検索する。
        Dim codePage As Integer
        Dim identifier = If(normalized.StartsWith("cp", StringComparison.Ordinal), normalized.Substring(2), normalized)
        Try
            ' 番号と名前のどちらで指定しても、変換できない文字やバイトは例外にする。
            fileEncoding = If(Integer.TryParse(identifier, NumberStyles.None, CultureInfo.InvariantCulture, codePage),
                              Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback),
                              Encoding.GetEncoding(normalized, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback))
            ' 通常の UTF-8 指定は、名前と番号のどちらでも BOM なしに統一する。
            If fileEncoding.CodePage = Utf8Text.StrictUtf8.CodePage Then
                fileEncoding = Utf8Text.StrictUtf8
            End If
            Return True
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
            ' 未知の名前や利用できないコードページでは、呼び出し元に失敗を返して以前の値を残さない。
            fileEncoding = Nothing
            Return False
        End Try
    End Function

End Module
