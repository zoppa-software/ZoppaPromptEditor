Imports System.Text

Friend Module Program
    <STAThread>
    Public Function Main(args As String()) As Integer
        Console.OutputEncoding = Encoding.UTF8
        If args.Length = 1 AndAlso (args(0) = "--help" OrElse args(0) = "-h") Then
            Console.WriteLine(EditorResources.GetText(EditorMessage.Usage))
            Console.WriteLine(EditorResources.GetText(EditorMessage.StartupOptions))
            Console.WriteLine()
            Console.WriteLine(EditorResources.GetText(EditorMessage.HelpBody))
            Return 0
        End If

        Dim path As String = Nothing
        Dim encodingName As String = Nothing
        If Not TryReadArguments(args, path, encodingName) Then
            Console.Error.WriteLine(EditorResources.GetText(EditorMessage.Usage))
            Return 1
        End If

        Dim fileEncoding As Encoding = Nothing
        If encodingName IsNot Nothing AndAlso Not String.Equals(encodingName, "auto", StringComparison.OrdinalIgnoreCase) AndAlso
            Not FileEncodings.TryResolve(encodingName, fileEncoding) Then
            Console.Error.WriteLine(EditorResources.FormatText(EditorMessage.UnknownEncoding, encodingName))
            Return 1
        End If

        If Console.IsInputRedirected OrElse Console.IsOutputRedirected Then
            Console.Error.WriteLine(EditorResources.GetText(EditorMessage.InteractiveUsage))
            Return 1
        End If

        Try
            Console.InputEncoding = Encoding.UTF8
            Dim openedDocument = Document.Open(path, fileEncoding)
            Try
                Using inputMode = WindowsConsoleMode.ForEditorInput()
                    Dim editor As New Editor(openedDocument, EditorColors.Load())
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

    Friend Function TryReadArguments(args As String(), ByRef path As String, ByRef encodingName As String) As Boolean
        path = Nothing
        encodingName = Nothing
        Dim parseOptions = True
        Dim index = 0
        While index < args.Length
            Dim argument = args(index)
            If parseOptions AndAlso argument = "--" Then
                parseOptions = False
            ElseIf parseOptions AndAlso (argument = "--encode" OrElse argument.StartsWith("--encode=", StringComparison.Ordinal)) Then
                If encodingName IsNot Nothing Then Return False
                If argument = "--encode" Then
                    index += 1
                    If index >= args.Length Then Return False
                    encodingName = args(index)
                Else
                    encodingName = argument.Substring("--encode=".Length)
                End If
                If String.IsNullOrWhiteSpace(encodingName) OrElse encodingName = "--" Then Return False
            Else
                If path IsNot Nothing OrElse String.IsNullOrEmpty(argument) Then Return False
                path = argument
            End If
            index += 1
        End While
        Return encodingName Is Nothing OrElse path IsNot Nothing
    End Function
End Module
