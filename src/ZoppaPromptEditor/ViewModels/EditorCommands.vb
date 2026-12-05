Imports System.Configuration
Imports System.Globalization
Imports System.IO
Imports System.Text

''' <summary>入力されたコマンドを解釈し、ファイル操作の結果や入力側への指示を返す。</summary>
Friend NotInheritable Class EditorCommands
    Private Const DefaultNowFormat As String = "yyyyMMddHHmmss"
    Friend Const QuotedInsertPrefix As String = "i """

    ''' <summary>コマンド名と引数を読み取り、対応する処理の結果を返す。</summary>
    ''' <param name="entered">先頭のコロンを含まないコマンド入力。</param>
    ''' <param name="document">現在の文書。</param>
    ''' <returns>状態に反映する指示または結果メッセージ。</returns>
    Public Function Execute(entered As String, document As Document) As Result
        Dim rawText = entered.TrimStart()
        Dim text = rawText.TrimEnd()
        Dim separator = text.IndexOf(" "c)
        Dim commandName = If(separator < 0, text, text.Substring(0, separator))
        Dim arguments = If(separator < 0, "", text.Substring(separator + 1).TrimStart())

        Select Case commandName
            Case ""
                Return New Result()
            Case "help"
                Return New Result With {.ShowHelp = True}
            Case "search"
                Dim query = If(rawText.Length = commandName.Length, "", rawText.Substring(commandName.Length + 1))
                Return New Result With {.SearchQuery = query}
            Case "replace"
                Return ReadReplacement(arguments)
            Case "go"
                Return GoToPosition(arguments, document)
            Case "now"
                If arguments.Length = 0 Then
                    Return New Result With {.TextToInsert = FormatNow(DateTime.Now, ReadNowFormat())}
                End If
            Case "i"
                If rawText.Length > commandName.Length + 1 Then
                    Return ReadInsertion(rawText.Substring(commandName.Length + 1))
                End If
            Case "no"
                Select Case arguments
                    Case "on"
                        Return New Result With {.LineNumbersVisible = True}
                    Case "off"
                        Return New Result With {.LineNumbersVisible = False}
                    Case Else
                        Return Failure(EditorResources.GetText(EditorMessage.LineNumbersUsage))
                End Select
            Case "open"
                Return OpenDocument(arguments, document)
            Case "save", "sq"
                Return SaveWithEncoding(commandName, arguments, document)
            Case "q", "q!"
                If separator < 0 Then
                    If commandName = "q" AndAlso document.Dirty Then
                        Return Failure(EditorResources.GetText(EditorMessage.UnsavedChanges))
                    End If
                    Return New Result With {.ShouldExit = True}
                End If
        End Select

        Return Failure(EditorResources.GetText(EditorMessage.CommandHint))
    End Function

    Private Shared Function ReadInsertion(text As String) As Result
        Const quote As Char = """"c
        If text(0) = quote Then
            Dim closing = FindClosingQuote(text, 1)
            If closing >= 0 AndAlso String.IsNullOrWhiteSpace(text.Substring(closing + 1)) Then
                Return New Result With {.TextToInsert = text.Substring(1, closing - 1).Replace(New String(quote, 2), quote.ToString())}
            End If
        ElseIf Not text.Contains(vbCr) AndAlso Not text.Contains(vbLf) Then
            Return New Result With {.TextToInsert = text}
        End If
        Return Failure(EditorResources.GetText(EditorMessage.InsertUsage))
    End Function

    ''' <summary>連続する引用符2文字を飛ばし、閉じ引用符の位置を返す。</summary>
    Friend Shared Function FindClosingQuote(text As String, start As Integer) As Integer
        Dim index = text.IndexOf(""""c, start)
        While index >= 0
            If index + 1 = text.Length OrElse text(index + 1) <> """"c Then Return index
            index = text.IndexOf(""""c, index + 2)
        End While
        Return -1
    End Function

    Private Shared Function ReadNowFormat() As String
        Try
            Return ConfigurationManager.AppSettings("NowFormat")
        Catch ex As ConfigurationErrorsException
            Return Nothing
        End Try
    End Function

    ''' <summary>設定された .NET の書式で日時を整形する。無効な場合は既定の書式を使う。</summary>
    Friend Shared Function FormatNow(value As DateTime, format As String) As String
        If Not String.IsNullOrWhiteSpace(format) Then
            Try
                Dim formatted = value.ToString(format, CultureInfo.InvariantCulture)
                If Not formatted.Contains(vbCr) AndAlso Not formatted.Contains(vbLf) Then Return formatted
            Catch ex As FormatException
                ' 無効な書式には既定値を使う。
            End Try
        End If
        Return value.ToString(DefaultNowFormat, CultureInfo.InvariantCulture)
    End Function

    ''' <summary>検索語と置換後の文字列を読み取る。検索語は空にできない。</summary>
    Private Shared Function ReadReplacement(arguments As String) As Result
        Dim position = 0
        Dim source As String = Nothing
        Dim replacement As String = Nothing
        If Not ReadTextArgument(arguments, position, source) OrElse source.Length = 0 OrElse
            Not ReadTextArgument(arguments, position, replacement) OrElse position < arguments.Length Then
            Return Failure(EditorResources.GetText(EditorMessage.ReplaceUsage))
        End If
        Return New Result With {.Replacement = (source, replacement)}
    End Function

    ''' <summary>引用符付きまたは空白区切りの引数を一つ読み取る。</summary>
    ''' <param name="arguments">解析する引数欄。</param>
    ''' <param name="position">読み取り位置。処理した文字の分だけ進む。</param>
    ''' <param name="value">読み取った引数の値。</param>
    ''' <returns>引数を正常に読み取った場合は True。</returns>
    Private Shared Function ReadTextArgument(arguments As String, ByRef position As Integer, ByRef value As String) As Boolean
        While position < arguments.Length AndAlso Char.IsWhiteSpace(arguments(position))
            position += 1
        End While
        If position = arguments.Length Then Return False

        If arguments(position) <> """"c Then
            Dim start = position
            While position < arguments.Length AndAlso Not Char.IsWhiteSpace(arguments(position))
                position += 1
            End While
            value = arguments.Substring(start, position - start)
            Return True
        End If

        Dim buffer As New StringBuilder()
        position += 1
        While position < arguments.Length
            Dim current = arguments(position)
            position += 1
            If current = """"c Then
                If position = arguments.Length OrElse Char.IsWhiteSpace(arguments(position)) Then
                    value = buffer.ToString()
                    Return True
                End If
                If arguments(position) <> """"c Then Return False
                position += 1
            End If
            buffer.Append(current)
        End While
        Return False
    End Function

    ''' <summary>行番号または末尾指定を文書内のカーソル位置に変換する。</summary>
    Private Shared Function GoToPosition(argument As String, document As Document) As Result
        If argument = "$" Then
            Dim lastRow = document.Count - 1
            Return New Result With {.CursorTarget = (lastRow, document(lastRow).Count)}
        End If

        Dim line As Integer
        If Not Integer.TryParse(argument, NumberStyles.None, CultureInfo.InvariantCulture, line) Then
            Return Failure(EditorResources.GetText(EditorMessage.GoUsage))
        End If
        If line > document.Count Then
            Return Failure(EditorResources.FormatText(EditorMessage.GoOutOfRange, document.Count))
        End If
        Return New Result With {.CursorTarget = (Math.Max(0, line - 1), 0)}
    End Function

    ''' <summary>未保存の変更がないことを確認し、既存ファイルを開く。</summary>
    Private Shared Function OpenDocument(arguments As String, current As Document) As Result
        Dim parts = SplitFileArguments(arguments)
        Dim filePath = If(parts.FilePath, parts.First.Trim(""""c))
        If filePath.Length = 0 Then
            Return Failure(EditorResources.GetText(EditorMessage.OpenUsage))
        End If
        If current.Dirty Then
            Return Failure(EditorResources.GetText(EditorMessage.OpenUnsavedChanges))
        End If

        Dim encoding As Encoding = Nothing
        If parts.FilePath IsNot Nothing AndAlso Not GetEncodingByName(parts.First, encoding) Then
            Return Failure(EditorResources.FormatText(EditorMessage.UnknownEncoding, parts.First))
        End If

        Try
            Dim opened = Document.Open(filePath, encoding, allowNew:=False)
            Return New Result With {
                .OpenedDocument = opened,
                .Message = EditorResources.FormatText(EditorMessage.Opened, Path.GetFileName(opened.Path), opened.EncodingName)
            }
        Catch ex As Exception When Document.IsFileError(ex)
            Return Failure(EditorResources.FormatText(EditorMessage.OpenError, ex.Message))
        End Try
    End Function

    ''' <summary>エンコーディング名を解決する。未指定または "auto" の場合は Nothing を返して成功とする。</summary>
    ''' <param name="encodeName">明示された文字コード名、auto、または Nothing。</param>
    ''' <param name="getEncoding">解決された文字コード。自動判定の場合は Nothing。</param>
    ''' <returns>指定を解決できた場合は True。</returns>
    Friend Shared Function GetEncodingByName(encodeName As String, ByRef getEncoding As Encoding) As Boolean
        getEncoding = Nothing
        If encodeName Is Nothing OrElse String.Equals(encodeName, "auto", StringComparison.OrdinalIgnoreCase) Then
            Return True
        End If
        Dim encoding As Encoding = Nothing
        If Not FileEncodings.TryResolve(encodeName, encoding) Then
            Return False
        End If
        getEncoding = encoding
        Return True
    End Function

    ''' <summary>文字コードと保存パスの指定を解釈して保存を実行する。</summary>
    Private Shared Function SaveWithEncoding(commandName As String, arguments As String, document As Document) As Result
        Dim savePath = document.Path
        Dim encoding As Encoding = Nothing
        If arguments.Length > 0 Then
            Dim parts = SplitFileArguments(arguments)
            If parts.FilePath IsNot Nothing Then
                If Not FileEncodings.TryResolve(parts.First, encoding) Then
                    Return Failure(EditorResources.FormatText(EditorMessage.UnknownEncoding, parts.First))
                End If
                savePath = parts.FilePath
            ElseIf arguments.StartsWith(""""c) OrElse Not FileEncodings.TryResolve(parts.First, encoding) Then
                savePath = parts.First.Trim(""""c)
            End If
        End If
        Return SaveDocument(document, savePath, encoding, commandName)
    End Function

    ''' <summary>引数欄を先頭のトークンと残りのファイルパスに分ける。引用符から始まる場合は全体を先頭の値として扱う。</summary>
    Private Shared Function SplitFileArguments(arguments As String) As (First As String, FilePath As String)
        Dim separator = arguments.IndexOf(" "c)
        If separator < 0 OrElse arguments(0) = """"c Then Return (arguments, Nothing)
        Return (arguments.Substring(0, separator), arguments.Substring(separator + 1).TrimStart().Trim(""""c))
    End Function

    ''' <summary>指定先へ文書を保存し、成功時に限り sq の終了指示を返す。</summary>
    Private Shared Function SaveDocument(document As Document, savePath As String, encoding As Encoding, commandName As String) As Result
        If String.IsNullOrEmpty(savePath) Then
            Dim message = If(encoding Is Nothing, EditorMessage.FileNameRequired, EditorMessage.SaveUsage)
            Return Failure(EditorResources.FormatText(message, commandName))
        End If
        Try
            document.Save(savePath, encoding)
            Dim message = If(encoding Is Nothing, EditorResources.GetText(EditorMessage.Saved),
                             EditorResources.FormatText(EditorMessage.SavedWithEncoding, document.EncodingName))
            Return New Result With {.Message = message, .ShouldExit = commandName = "sq"}
        Catch ex As Exception When Document.IsFileError(ex)
            Return Failure(EditorResources.FormatText(EditorMessage.SaveError, ex.Message))
        End Try
    End Function

    Private Shared Function Failure(message As String) As Result
        Return New Result With {.Message = message, .Failed = True}
    End Function

    ''' <summary>コマンドの処理結果と、エディタが適用する状態変更を保持する。</summary>
    Public Structure Result
        ''' <summary>コマンドが失敗した場合は True。</summary>
        Public Property Failed As Boolean
        ''' <summary>状態欄へ表示する操作結果やエラー。</summary>
        Public Property Message As String
        ''' <summary>編集ループを終了する場合は True。</summary>
        Public Property ShouldExit As Boolean
        ''' <summary>ヘルプを開く場合は True。</summary>
        Public Property ShowHelp As Boolean
        ''' <summary>検索語。空文字列は検索の入力欄を再表示する指示で、Nothing は検索指示がないことを表す。</summary>
        Public Property SearchQuery As String
        ''' <summary>読み込みに成功した文書。</summary>
        Public Property OpenedDocument As Document
        ''' <summary>移動先の行番号と行内 UTF-8 バイトオフセット。</summary>
        Public Property CursorTarget As (Row As Integer, ByteOffset As Integer)?
        ''' <summary>行番号表示の新しい設定。Nothing の場合は変更なし。</summary>
        Public Property LineNumbersVisible As Boolean?
        ''' <summary>一括置換に使う検索語と置換後の文字列。</summary>
        Public Property Replacement As (Source As String, Text As String)?
        ''' <summary>カーソル位置に挿入する文字列。</summary>
        Public Property TextToInsert As String
    End Structure

End Class
