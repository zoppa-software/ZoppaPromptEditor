Imports System.Globalization
Imports System.Text

''' <summary>
''' UTF-8 のバイト列上で、表示上の文字（書記素クラスタ）の境界や表示セル位置を計算する。
''' 位置はすべてバイトオフセットで表す。
''' </summary>
Friend Module Utf8Text

    ''' <summary>
    ''' BOM を出力せず、不正なバイト列で例外を送出する厳格な UTF-8 エンコーディング。
    ''' </summary>
    Public ReadOnly StrictUtf8 As New UTF8Encoding(False, True)

    ''' <summary>
    ''' <paramref name="offset"/> より前にある最後の文字境界を返す。境界がなければ 0。
    ''' </summary>
    ''' <param name="bytes">UTF-8 のバイト列。</param>
    ''' <param name="offset">基準となるバイトオフセット。</param>
    ''' <returns>基準位置より前の文字境界のバイトオフセット。</returns>
    Public Function PreviousBoundary(bytes As IReadOnlyList(Of Byte), offset As Integer) As Integer
        Dim previous = 0
        For Each element In Elements(bytes)
            If element.Offset >= offset Then Exit For
            previous = element.Offset
        Next
        Return previous
    End Function

    ''' <summary>
    ''' <paramref name="offset"/> より後にある最初の文字境界を返す。境界がなければバイト列の末尾。
    ''' </summary>
    ''' <param name="bytes">UTF-8 のバイト列。</param>
    ''' <param name="offset">基準となるバイトオフセット。</param>
    ''' <returns>基準位置より後の文字境界のバイトオフセット。</returns>
    Public Function NextBoundary(bytes As IReadOnlyList(Of Byte), offset As Integer) As Integer
        For Each element In Elements(bytes)
            If element.Offset > offset Then
                Return element.Offset
            End If
        Next
        Return bytes.Count
    End Function

    ''' <summary>
    ''' バイトオフセットに対応する表示セル位置（先頭からの表示幅）を返す。
    ''' </summary>
    ''' <param name="bytes">UTF-8 のバイト列。</param>
    ''' <param name="offset">バイトオフセット。</param>
    ''' <returns><paramref name="offset"/> より前の文字の表示幅の合計。</returns>
    Public Function CellAtOffset(bytes As IReadOnlyList(Of Byte), offset As Integer) As Integer
        Dim cell = 0
        For Each element In Elements(bytes)
            If element.Offset >= offset Then Exit For
            cell += Display.CellWidth(element.Scalar, cell)
        Next
        Return cell
    End Function

    ''' <summary>
    ''' 表示セル位置を含む文字の先頭バイトオフセットを返す。行末を超える場合はバイト列の末尾。
    ''' </summary>
    ''' <param name="bytes">UTF-8 のバイト列。</param>
    ''' <param name="targetCell">表示セル位置。</param>
    ''' <returns>その表示セル位置にある文字の先頭のバイトオフセット。</returns>
    Public Function OffsetAtCell(bytes As IReadOnlyList(Of Byte), targetCell As Integer) As Integer
        Dim cell = 0
        For Each element In Elements(bytes)
            cell += Display.CellWidth(element.Scalar, cell)
            If cell > targetCell Then
                Return element.Offset
            End If
        Next
        Return bytes.Count
    End Function

    ''' <summary>
    ''' UTF-8 のバイト列を表示上の文字単位で列挙する。結合文字は直前の基底文字にまとめる。
    ''' </summary>
    ''' <param name="bytes">UTF-8 のバイト列。</param>
    ''' <returns>
    ''' 各文字の開始オフセット（Offset）、先頭のコードポイント（Scalar）、
    ''' 終了オフセット（EndOffset、結合文字を含む）の組。
    ''' </returns>
    Friend Iterator Function Elements(bytes As IReadOnlyList(Of Byte)) As IEnumerable(Of (Offset As Integer, Scalar As Integer, EndOffset As Integer))
        Dim position = 0
        While position < bytes.Count
            Dim start = position
            Dim scalar = ReadScalar(bytes, position)

            ' 次の位置が非 ASCII のときだけ、後続の結合文字を調べる。
            If position < bytes.Count AndAlso bytes(position) >= &H80 Then
                ' .NET Framework の StringInfo と同じ区切り方にする。基底文字は後続の結合文字とまとめる。
                Dim category = GetCategory(scalar)
                If Not IsCombining(category) AndAlso category <> UnicodeCategory.Control AndAlso
                    category <> UnicodeCategory.Format AndAlso category <> UnicodeCategory.OtherNotAssigned Then
                    ' 基底文字の後に続く結合文字を順に取り込み、position を最後の結合文字の終端まで進める。
                    Dim nextPosition = position
                    While nextPosition < bytes.Count AndAlso bytes(nextPosition) >= &H80
                        Dim nextScalar = ReadScalar(bytes, nextPosition)
                        If Not IsCombining(GetCategory(nextScalar)) Then Exit While
                        position = nextPosition
                    End While
                End If
            End If
            ' 基底文字とそれに続く結合文字を1つの文字として返す。
            Yield (start, scalar, position)
        End While
    End Function

    ''' <summary>
    ''' 指定位置の UTF-8 シーケンスを1つのコードポイントとして読み取り、位置を次の文字へ進める。
    ''' </summary>
    ''' <param name="bytes">UTF-8 のバイト列。</param>
    ''' <param name="position">読み取り開始位置。読み取り後に次の位置へ進む。</param>
    ''' <returns>読み取ったコードポイント。</returns>
    Private Function ReadScalar(bytes As IReadOnlyList(Of Byte), ByRef position As Integer) As Integer
        ' ファイル入力と挿入テキストは、バッファに入る前に検証済みである。
        Dim first As Integer = bytes(position)
        position += 1
        If first < &H80 Then
            Return first
        End If

        ' 先頭バイトから後続バイトの数を求める（2バイト形式は1、3バイト形式は2、4バイト形式は3）。
        Dim continuationCount = If(first < &HE0, 1, If(first < &HF0, 2, 3))

        ' 先頭バイトの下位ビットを取り出し、後続バイトの下位6ビットを順に連結してコードポイントを組み立てる。
        Dim scalar = first And (&H7F >> (continuationCount + 1))
        For index = 1 To continuationCount
            scalar = (scalar << 6) Or (bytes(position) And &H3F)
            position += 1
        Next
        Return scalar
    End Function

    ''' <summary>
    ''' コードポイントの Unicode 一般カテゴリを返す（BMP 外の文字にも対応）。
    ''' </summary>
    ''' <param name="scalar">コードポイント。</param>
    ''' <returns>Unicode 一般カテゴリ。</returns>
    Private Function GetCategory(scalar As Integer) As UnicodeCategory
        If scalar <= &HFFFF Then
            Return CharUnicodeInfo.GetUnicodeCategory(ChrW(scalar))
        End If
        Return CharUnicodeInfo.GetUnicodeCategory(Char.ConvertFromUtf32(scalar), 0)
    End Function

    ''' <summary>
    ''' 結合文字（結合記号、間隔結合記号、囲み記号）かどうかを判定する。
    ''' </summary>
    ''' <param name="category">Unicode 一般カテゴリ。</param>
    ''' <returns>結合文字なら True。</returns>
    Private Function IsCombining(category As UnicodeCategory) As Boolean
        Return category = UnicodeCategory.NonSpacingMark OrElse
               category = UnicodeCategory.SpacingCombiningMark OrElse
               category = UnicodeCategory.EnclosingMark
    End Function

End Module
