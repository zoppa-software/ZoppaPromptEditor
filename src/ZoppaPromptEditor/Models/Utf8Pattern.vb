''' <summary>
''' UTF-8 のバイト列から検索語の一致位置を探す。KMP 法（接頭辞関数を使う方法）で照合する。
''' 位置はすべてバイトオフセットで表す。
''' </summary>
Friend NotInheritable Class Utf8Pattern

    ''' <summary>検索語を UTF-8 に変換したバイト列。</summary>
    Private ReadOnly pattern As Byte()

    ''' <summary>
    ''' 各位置で終わる検索語の接頭辞のうち、接尾辞にもなっている最長の長さ（接頭辞関数）。
    ''' 不一致になったときに、どこから照合を続けるかを決める。
    ''' たとえば検索語が「abab」の場合、末尾の「ab」が先頭の「ab」と一致するため、最後の値は 2 になる。
    ''' </summary>
    Private ReadOnly prefixes As Integer()

    ''' <summary>検索語を UTF-8 に変換し、接頭辞関数を計算する。</summary>
    ''' <param name="text">検索語。厳格な UTF-8 として変換できない文字があると例外になる。</param>
    Public Sub New(text As String)
        pattern = Utf8Text.StrictUtf8.GetBytes(text)
        ReDim prefixes(pattern.Length - 1)
        ' 1 バイトだけの接頭辞には、それ自身より短い空でない接尾辞がないため、先頭要素は 0 のままにする。
        For index = 1 To pattern.Length - 1
            ' 直前の位置で見つかった最長の候補を、現在のバイトで延ばせるか調べる。
            prefixes(index) = ExtendMatch(prefixes(index - 1), pattern(index))
        Next
    End Sub

    ''' <summary>バイト列の中で検索語と一致する範囲を、先頭から順に列挙する。</summary>
    ''' <param name="line">検索対象の UTF-8 バイト列。</param>
    ''' <param name="allowOverlap">True なら、一致した範囲の末尾を次の一致の先頭として再利用できる。</param>
    ''' <returns>一致範囲の開始（Start）と終了（End、この位置は含まない）の組。</returns>
    Public Function FindMatches(line As IReadOnlyList(Of Byte), allowOverlap As Boolean) As IEnumerable(Of (Start As Integer, [End] As Integer))
        ' 検索語が空、または対象より長い場合は一致しない。
        If pattern.Length = 0 OrElse line.Count < pattern.Length Then
            Return Array.Empty(Of (Integer, Integer))()
        End If

        ' 配列なら高速な経路を使い、それ以外は一般的な列挙で照合する。
        Dim bytes = TryCast(line, Byte())
        If bytes IsNot Nothing Then
            Return FindInArray(bytes, allowOverlap)
        End If
        Return FindInList(line, allowOverlap)
    End Function

    ''' <summary>バイト配列を先頭から走査して一致を列挙する。一致の候補がないときは Array.IndexOf で次の候補まで飛ばす。</summary>
    ''' <param name="line">検索対象のバイト配列。</param>
    ''' <param name="allowOverlap">一致同士の重なりを許すかどうか。</param>
    ''' <returns>一致範囲の開始と終了の組。</returns>
    Private Iterator Function FindInArray(line As Byte(), allowOverlap As Boolean) As IEnumerable(Of (Start As Integer, [End] As Integer))
        Dim patternLength = pattern.Length
        Dim first = pattern(0)
        Dim lastStart = line.Length - patternLength
        ' 「abab」が一致した直後は、重なりを許す場合だけ末尾の「ab」を次の一致に引き継ぐ。
        Dim afterMatch = If(allowOverlap, prefixes(patternLength - 1), 0)
        Dim length = 0
        Dim offset = 0

        While offset < line.Length
            ' 一致中かどうかで処理を分ける。一致していなければ新しい一致の開始位置を探す。
            If length = 0 Then
                ' 検索語の残りの長さ分のバイトがもう無ければ、以降に一致はない。
                If offset > lastStart Then
                    Return
                End If

                If line(offset) <> first Then
                    ' 部分一致の途中ではないので、一致は検索語の先頭バイトからしか始まらない。先頭バイトの次の出現位置まで飛ばす。
                    offset = Array.IndexOf(line, first, offset + 1, lastStart - offset)
                    If offset < 0 Then
                        Return
                    End If
                End If
                length = 1
            Else
                ' 現在の入力バイトで一致が続かなくなるまで、接頭辞関数をたどって一致の長さを短くする。
                Dim value = line(offset)
                While length > 0 AndAlso pattern(length) <> value
                    length = prefixes(length - 1)
                End While
                ' 入力バイトが検索語の次のバイトと一致すれば、一致の長さを1つ伸ばす。
                If pattern(length) = value Then
                    length += 1
                End If
            End If

            ' 次の入力バイトへ進む。
            offset += 1

            ' 検索語全体が一致したら範囲を返す。重なりを許す場合は接頭辞関数で一致の長さを戻し、許さない場合は0に戻す。
            If length = patternLength Then
                Yield (offset - length, offset)
                length = afterMatch
            End If
        End While
    End Function

    ''' <summary>任意の読み取り専用リストを先頭から1バイトずつ照合して一致を列挙する。</summary>
    ''' <param name="line">検索対象のバイト列。</param>
    ''' <param name="allowOverlap">一致同士の重なりを許すかどうか。</param>
    ''' <returns>一致範囲の開始と終了の組。</returns>
    Private Iterator Function FindInList(line As IReadOnlyList(Of Byte), allowOverlap As Boolean) As IEnumerable(Of (Start As Integer, [End] As Integer))
        Dim length = 0
        Dim offset = 0
        For Each value In line
            ' 入力バイトを加えて一致の長さを更新する。
            length = ExtendMatch(length, value)

            ' 次の入力バイトの位置へ進む（この時点の offset は処理したバイト数）。
            offset += 1

            ' 検索語全体が一致したら範囲を返す。重なりを許す場合は接頭辞関数で一致の長さを戻し、許さない場合は0に戻す。
            If length = pattern.Length Then
                Yield (offset - length, offset)
                length = If(allowOverlap, prefixes(length - 1), 0)
            End If
        Next
    End Function

    ''' <summary>
    ''' 現在 <paramref name="length"/> バイト一致している状態に、次のバイト <paramref name="value"/> を加えて一致の長さを更新する。
    ''' 一致しなければ接頭辞関数をたどって、より短い一致から再開する。
    ''' </summary>
    ''' <param name="length">現在の一致の長さ。</param>
    ''' <param name="value">次の入力バイト。</param>
    ''' <returns>更新後の一致の長さ。</returns>
    Private Function ExtendMatch(length As Integer, value As Byte) As Integer
        ' 入力位置は戻さず、照合済み部分の末尾と一致する、より短い接頭辞を同じバイトで試す。
        While length > 0 AndAlso pattern(length) <> value
            length = prefixes(length - 1)
        End While
        Return If(pattern(length) = value, length + 1, length)
    End Function

End Class
