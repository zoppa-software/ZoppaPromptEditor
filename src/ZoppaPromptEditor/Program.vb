Imports System.Text

Imports System.IO

''' <summary>メインプログラム。</summary>
Friend Module Program

    ''' <summary>エントリーポイント。</summary>
    ''' <param name="args">コマンドライン引数。</param>
    ''' <returns>プロセス戻り値。</returns>
    <STAThread>
    Public Function Main(args As String()) As Integer
        Console.OutputEncoding = Encoding.UTF8

        ' コマンドライン引数の解析
        Dim path As String = Nothing
        Dim encodingName As String = Nothing
        Dim ishelp As Boolean = False
        Dim macroPath As String = Nothing
        If Not TryReadArguments(args, path, encodingName, ishelp, macroPath) Then
            Console.Error.WriteLine(EditorResources.GetText(EditorMessage.Usage))
            Return 1
        End If

        ' ヘルプを表示する
        If ishelp Then
            Console.WriteLine(EditorResources.GetText(EditorMessage.Usage))
            Console.WriteLine(EditorResources.GetText(EditorMessage.StartupOptions))
            Console.WriteLine()
            Console.WriteLine(EditorResources.GetHelpText())
            Return 0
        End If

        ' 文字コード名を解決する。省略時と auto の判定は Document.Open に任せる。
        Dim fileEncoding As Encoding = Nothing
        If Not EditorCommands.GetEncodingByName(encodingName, fileEncoding) Then
            Console.Error.WriteLine(EditorResources.FormatText(EditorMessage.UnknownEncoding, encodingName))
            Return 1
        End If

        Dim interactive = Not Console.IsInputRedirected AndAlso Not Console.IsOutputRedirected
        If Not interactive AndAlso macroPath Is Nothing Then
            Console.Error.WriteLine(EditorResources.GetText(EditorMessage.InteractiveUsage))
            Return 1
        End If

        Try
            Dim input As New EditorInput(Document.Open(path, fileEncoding))
            If macroPath IsNot Nothing AndAlso Not RunMacro(macroPath, input) Then Return 1
            If Not input.IsRunning Then Return 0
            If Not interactive Then
                If Not input.ActiveDocument.Dirty Then Return 0
                Console.Error.WriteLine(EditorResources.GetText(EditorMessage.UnsavedChanges))
                Return 1
            End If

            ' 端末入力の文字コードを UTF-8 に設定する。
            Console.InputEncoding = Encoding.UTF8

            Try
                ' 編集用のコンソール入力モードを有効にし、終了時に元に戻す。
                Using inputMode = WindowsConsoleMode.ForEditorInput()
                    Dim editor As New Editor(input, EditorColors.Load())
                    editor.Run()
                End Using
            Finally
                Console.Clear()
            End Try
            Return 0

        Catch ex As Exception When Document.IsFileError(ex)
            Console.Error.WriteLine(EditorResources.FormatText(EditorMessage.StartupError, ex.Message))
            Return 1
        End Try
    End Function

    ''' <summary>マクロを読み込み、各行をエディタのコマンドとして実行する。</summary>
    Friend Function RunMacro(path As String, input As EditorInput) As Boolean
        Dim lines = File.ReadAllLines(path, Utf8Text.StrictUtf8)
        Dim index = 0
        While index < lines.Length
            Dim lineNumber = index + 1
            Dim command = lines(index).TrimStart()
            index += 1
            If command.StartsWith(":", StringComparison.Ordinal) Then command = command.Substring(1).TrimStart()
            If String.IsNullOrWhiteSpace(command) Then Continue While

            Dim prefix = EditorCommands.QuotedInsertPrefix
            If command.StartsWith(prefix, StringComparison.Ordinal) AndAlso EditorCommands.FindClosingQuote(command, prefix.Length) < 0 Then
                Dim quotedCommand As New StringBuilder(command)
                While index < lines.Length
                    Dim continuation = lines(index)
                    index += 1
                    quotedCommand.Append(vbLf).Append(continuation)
                    If EditorCommands.FindClosingQuote(continuation, 0) >= 0 Then Exit While
                End While
                command = quotedCommand.ToString()
            End If

            If Not input.Execute(command) Then
                Console.Error.WriteLine(EditorResources.FormatText(EditorMessage.MacroCommandError, path, lineNumber, input.StatusMessage))
                Return False
            End If
            If Not input.IsRunning Then Exit While
        End While
        Return True
    End Function

    ''' <summary>コマンドライン引数を解析し、ファイルパス、文字コード名、ヘルプ指定を返す。</summary>
    ''' <param name="args">コマンドライン引数。</param>
    ''' <param name="path">位置引数として指定されたファイルパス。省略時は Nothing。</param>
    ''' <param name="encodingName">オプションで指定された文字コード名。省略時は Nothing。</param>
    ''' <param name="ishelp">ヘルプ表示の指定があれば True。</param>
    ''' <param name="macroPath">起動時に実行するマクロファイルのパス。</param>
    ''' <returns>解析に成功した場合は True。重複や不正な引数がある場合は False。</returns>
    Friend Function TryReadArguments(args As String(),
                                     ByRef path As String,
                                     ByRef encodingName As String,
                                     ByRef ishelp As Boolean,
                                     Optional ByRef macroPath As String = Nothing) As Boolean
        path = Nothing
        encodingName = Nothing
        macroPath = Nothing
        Dim parseOptions = True
        Dim index = 0
        While index < args.Length
            Dim argument = args(index)

            If parseOptions AndAlso argument = "--" Then
                ' 以降はハイフンで始まる引数もファイル名として扱う。
                parseOptions = False

            ElseIf parseOptions AndAlso (argument = "--encode" OrElse argument.StartsWith("--encode=", StringComparison.Ordinal)) Then
                ' 文字コードの重複指定をエラーにする。
                If encodingName IsNot Nothing Then
                    Return False
                End If

                ' 空白区切りと等号付きの両形式から文字コード名を取り出す。
                If argument = "--encode" Then
                    index += 1
                    If index >= args.Length Then
                        Return False
                    End If
                    encodingName = args(index)
                Else
                    encodingName = argument.Substring("--encode=".Length)
                End If

                ' 空の値やオプション終端の記号を文字コード名として受け付けない。
                If String.IsNullOrWhiteSpace(encodingName) OrElse encodingName = "--" Then
                    Return False
                End If

            ElseIf parseOptions AndAlso (argument = "--macro" OrElse argument.StartsWith("--macro=", StringComparison.Ordinal)) Then
                If macroPath IsNot Nothing Then Return False
                If argument = "--macro" Then
                    index += 1
                    If index >= args.Length OrElse args(index).StartsWith("-", StringComparison.Ordinal) Then Return False
                    macroPath = args(index)
                Else
                    macroPath = argument.Substring("--macro=".Length)
                End If
                If String.IsNullOrWhiteSpace(macroPath) Then Return False

            ElseIf parseOptions AndAlso (argument = "--help" OrElse argument = "-h") Then
                ' 短縮形と長い形式を同じヘルプ指定として扱い、重複を拒否する。
                If ishelp Then
                    Return False
                End If
                ishelp = True
            Else
                ' 位置引数として空でないファイルパスを1つまで受け付ける。
                If path IsNot Nothing OrElse String.IsNullOrEmpty(argument) Then
                    Return False
                End If
                path = argument
            End If
            index += 1
        End While

        ' 文字コードを指定した場合は、対象のファイルパスも必要。
        Return encodingName Is Nothing OrElse path IsNot Nothing
    End Function

End Module
