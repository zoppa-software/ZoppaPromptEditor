''' <summary>ローカライズされた操作説明の折り返しとスクロール位置を管理する。</summary>
Friend NotInheritable Class EditorHelp
    ''' <summary>改行で分割した、折り返し前の操作説明。</summary>
    Private ReadOnly sourceLines As String() =
        EditorResources.GetHelpText().Split({vbCrLf, vbLf, vbCr}, StringSplitOptions.None)
    ''' <summary>折り返し後の行に対する、表示開始位置。</summary>
    Private topLine As Integer
    ''' <summary>現在の表示サイズで許される表示開始位置の上限。</summary>
    Private maxTopLine As Integer

    ''' <summary>表示開始位置を、直近のページ計算で決まった範囲内で移動する。</summary>
    ''' <param name="distance">移動する表示行数。負の値は上方向。</param>
    Public Sub Scroll(distance As Integer)
        topLine = Math.Max(0, Math.Min(maxTopLine, topLine + distance))
    End Sub

    ''' <summary>現在の表示幅で操作説明を折り返し、スクロール位置から表示する行を返す。</summary>
    ''' <param name="width">折り返し幅。単位は表示セル。</param>
    ''' <param name="height">表示できる最大行数。</param>
    ''' <returns>現在のページに表示する行。</returns>
    Public Function GetPage(width As Integer, height As Integer) As String()
        Dim lines = sourceLines.SelectMany(Function(line) Display.Wrap(line, width)).ToArray()
        maxTopLine = Math.Max(0, lines.Length - height)
        topLine = Math.Min(topLine, maxTopLine)
        Return lines.Skip(topLine).Take(height).ToArray()
    End Function
End Class
