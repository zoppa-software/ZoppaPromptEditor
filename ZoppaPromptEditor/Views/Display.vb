Imports System.Globalization
Imports System.Text

''' <summary>文字列の文字要素とコンソールの表示セルを対応付ける。</summary>
Friend Module Display

    ''' <summary>文字列全体が占める表示セル数を求める。</summary>
    ''' <param name="text">測定する文字列。</param>
    ''' <returns>行頭からの表示幅。単位はセル。</returns>
    Public Function Width(text As String) As Integer
        Dim endCell = 0
        For Each element In Elements(text)
            endCell = element.Cell + element.Width
        Next
        Return endCell
    End Function

    ''' <summary>指定セルを占める文字要素の位置を返す。</summary>
    ''' <param name="text">対象の文字列。</param>
    ''' <param name="cell">行頭からのゼロ始まりのセル位置。</param>
    ''' <returns>文字要素の先頭の UTF-16 インデックス。末尾以降なら文字列長。</returns>
    Public Function IndexAtCell(text As String, cell As Integer) As Integer
        For Each element In Elements(text)
            If element.Cell + element.Width > cell Then Return element.Index
        Next
        Return text.Length
    End Function

    ''' <summary>表示セル範囲を切り出す。タブや一部だけ見える文字を空白に、ほかの制御文字を疑問符に置き換える。</summary>
    ''' <param name="text">切り出し元の文字列。</param>
    ''' <param name="start">開始セル位置。</param>
    ''' <param name="width">切り出す最大セル数。</param>
    ''' <param name="cells">出力した実際のセル数。</param>
    ''' <returns>描画用に整形した可視部分。</returns>
    Public Function Slice(text As String, start As Integer, width As Integer, ByRef cells As Integer) As String
        ' 文字要素のセル位置と幅を計算し、切り出し範囲と重なる部分を描画用に整形する。
        Dim result As New StringBuilder()
        cells = 0
        If width = 0 Then Return ""

        For Each element In Elements(text)
            ' 文字要素の表示セル範囲が切り出し範囲と重なっていなければスキップする。
            If element.Cell >= start + width Then Exit For
            Dim endCell = element.Cell + element.Width
            If endCell <= start Then Continue For

            ' 切り出し範囲と重なる部分のセル数を求め、タブや制御文字は空白に置き換える。
            Dim visible = Math.Min(endCell, start + width) - Math.Max(start, element.Cell)

            ' 文字要素の表示幅が切り出し範囲より大きい場合は、切り出し範囲の幅に合わせる。
            If element.Text = vbTab OrElse visible < element.Width Then
                result.Append(" "c, visible)
            ElseIf Char.IsControl(element.Text(0)) Then
                result.Append("?"c)
            Else
                result.Append(element.Text)
            End If
            cells += visible
        Next
        Return result.ToString()
    End Function

    ''' <summary>表示セル幅を基準に、文字要素の境界で文字列を折り返す。</summary>
    ''' <param name="text">折り返す文字列。</param>
    ''' <param name="width">折り返しの基準となる表示セル幅。</param>
    ''' <returns>折り返し後の行を順に列挙する。</returns>
    Public Iterator Function Wrap(text As String, width As Integer) As IEnumerable(Of String)
        Dim start = 0
        Dim startCell = 0

        ' 文字要素のセル位置と幅を計算し、折り返し幅を超える前に行を切り出す。
        For Each element In Elements(text)
            If element.Index > start AndAlso element.Cell + element.Width - startCell > width Then
                ' 切り出す行の幅が折り返し幅を超えたら、行を返す。切り出し位置は文字要素の境界に揃える。
                Yield text.Substring(start, element.Index - start)

                ' 次の行の開始位置を更新する。次の行の開始セル位置は、折り返し幅を超えた文字要素の先頭セル位置。
                start = element.Index
                startCell = element.Cell
            End If
        Next
        Yield text.Substring(start)
    End Function

    ''' <summary>文字要素と、その UTF-16 インデックス、セル位置、表示幅を列挙する。</summary>
    Private Iterator Function Elements(text As String) As IEnumerable(Of (Text As String, Index As Integer, Cell As Integer, Width As Integer))
        Dim cell = 0
        Dim enumerator = StringInfo.GetTextElementEnumerator(text)
        While enumerator.MoveNext()
            ' 文字要素の先頭の UTF-16 インデックスと、行頭からのセル位置、表示幅を返す。
            Dim element = enumerator.GetTextElement()
            Dim scalar = Char.ConvertToUtf32(element, 0)
            Dim width = CellWidth(scalar, cell)

            ' 文字要素の先頭の UTF-16 インデックス、行頭からのセル位置、表示幅を返す。
            Yield (element, enumerator.ElementIndex, cell, width)
            cell += width
        End While
    End Function

    ''' <summary>与えられたコードポイントが占める表示セル数を返す。</summary>
    ''' <param name="scalar">文字要素の先頭の Unicode コードポイント。</param>
    ''' <param name="cell">行頭からの現在セル位置。タブ幅の計算に使う。</param>
    ''' <returns>タブなら次の4セル区切りまでの幅。それ以外は1または2セル。</returns>
    Public Function CellWidth(scalar As Integer, cell As Integer) As Integer
        Return If(scalar = 9, 4 - cell Mod 4, If(IsWide(scalar), 2, 1))
    End Function

    ''' <summary>エディタが2セル幅として扱うコードポイントの範囲を判定する。</summary>
    Private Function IsWide(scalar As Integer) As Boolean
        Select Case scalar
            Case &H1100 To &H115F, &H2329 To &H232A, &H2E80 To &HA4CF, &HAC00 To &HD7A3,
                 &HF900 To &HFAFF, &HFE10 To &HFE19, &HFE30 To &HFE6F, &HFF01 To &HFF60,
                 &HFFE0 To &HFFE6, &H1F300 To &H1FAFF, &H20000 To &H3FFFD
                Return True
            Case Else
                Return False
        End Select
    End Function
End Module
