Imports System.Globalization
Imports System.IO
Imports System.Text

Friend NotInheritable Class EditorCommands
    Public Structure Result
        Public Property Message As String
        Public Property ShouldExit As Boolean
        Public Property ShowHelp As Boolean
        Public Property SearchQuery As String
        Public Property OpenedDocument As Document
        Public Property CursorTarget As (Row As Integer, ByteOffset As Integer)?
        Public Property LineNumbersVisible As Boolean?
        Public Property Replacement As (Source As String, Text As String)?
    End Structure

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
            Case "no"
                Select Case arguments
                    Case "on"
                        Return New Result With {.LineNumbersVisible = True}
                    Case "off"
                        Return New Result With {.LineNumbersVisible = False}
                    Case Else
                        Return New Result With {.Message = EditorResources.GetText(EditorMessage.LineNumbersUsage)}
                End Select
            Case "open"
                Return OpenDocument(arguments, document)
            Case "save", "sq"
                Return SaveWithEncoding(commandName, arguments, document)
            Case "q", "q!"
                If separator < 0 Then
                    If commandName = "q" AndAlso document.Dirty Then
                        Return New Result With {.Message = EditorResources.GetText(EditorMessage.UnsavedChanges)}
                    End If
                    Return New Result With {.ShouldExit = True}
                End If
        End Select

        Return New Result With {.Message = EditorResources.GetText(EditorMessage.CommandHint)}
    End Function

    Private Shared Function ReadReplacement(arguments As String) As Result
        Dim position = 0
        Dim source As String = Nothing
        Dim replacement As String = Nothing
        If Not ReadTextArgument(arguments, position, source) OrElse source.Length = 0 OrElse
            Not ReadTextArgument(arguments, position, replacement) OrElse position < arguments.Length Then
            Return New Result With {.Message = EditorResources.GetText(EditorMessage.ReplaceUsage)}
        End If
        Return New Result With {.Replacement = (source, replacement)}
    End Function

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

    Private Shared Function GoToPosition(argument As String, document As Document) As Result
        If argument = "$" Then
            Dim lastRow = document.Count - 1
            Return New Result With {.CursorTarget = (lastRow, document(lastRow).Count)}
        End If

        Dim line As Integer
        If Not Integer.TryParse(argument, NumberStyles.None, CultureInfo.InvariantCulture, line) Then
            Return New Result With {.Message = EditorResources.GetText(EditorMessage.GoUsage)}
        End If
        If line > document.Count Then
            Return New Result With {.Message = EditorResources.FormatText(EditorMessage.GoOutOfRange, document.Count)}
        End If
        Return New Result With {.CursorTarget = (Math.Max(0, line - 1), 0)}
    End Function

    Private Shared Function OpenDocument(arguments As String, current As Document) As Result
        Dim parts = SplitFileArguments(arguments)
        Dim filePath = If(parts.FilePath, parts.First.Trim(""""c))
        If filePath.Length = 0 Then
            Return New Result With {.Message = EditorResources.GetText(EditorMessage.OpenUsage)}
        End If
        If current.Dirty Then
            Return New Result With {.Message = EditorResources.GetText(EditorMessage.OpenUnsavedChanges)}
        End If

        Dim encoding As Encoding = Nothing
        If parts.FilePath IsNot Nothing AndAlso Not GetEncodingByName(parts.First, encoding) Then
            Return New Result With {.Message = EditorResources.FormatText(EditorMessage.UnknownEncoding, parts.First)}
        End If

        Try
            Dim opened = Document.Open(filePath, encoding, allowNew:=False)
            Return New Result With {
                .OpenedDocument = opened,
                .Message = EditorResources.FormatText(EditorMessage.Opened, Path.GetFileName(opened.Path), opened.EncodingName)
            }
        Catch ex As Exception When Document.IsFileError(ex)
            Return New Result With {.Message = EditorResources.FormatText(EditorMessage.OpenError, ex.Message)}
        End Try
    End Function

    ''' <summary>
    ''' エンコーディング名を解決する。未指定または "auto" の場合は Nothing を返して成功とする。
    ''' </summary>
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

    Private Shared Function SaveWithEncoding(commandName As String, arguments As String, document As Document) As Result
        Dim savePath = document.Path
        Dim encoding As Encoding = Nothing
        If arguments.Length > 0 Then
            Dim parts = SplitFileArguments(arguments)
            If parts.FilePath IsNot Nothing Then
                If Not FileEncodings.TryResolve(parts.First, encoding) Then
                    Return New Result With {.Message = EditorResources.FormatText(EditorMessage.UnknownEncoding, parts.First)}
                End If
                savePath = parts.FilePath
            ElseIf arguments.StartsWith(""""c) OrElse Not FileEncodings.TryResolve(parts.First, encoding) Then
                savePath = parts.First.Trim(""""c)
            End If
        End If
        Return SaveDocument(document, savePath, encoding, commandName)
    End Function

    Private Shared Function SplitFileArguments(arguments As String) As (First As String, FilePath As String)
        Dim separator = arguments.IndexOf(" "c)
        If separator < 0 OrElse arguments(0) = """"c Then Return (arguments, Nothing)
        Return (arguments.Substring(0, separator), arguments.Substring(separator + 1).TrimStart().Trim(""""c))
    End Function

    Private Shared Function SaveDocument(document As Document, savePath As String, encoding As Encoding, commandName As String) As Result
        If String.IsNullOrEmpty(savePath) Then
            Dim message = If(encoding Is Nothing, EditorMessage.FileNameRequired, EditorMessage.SaveUsage)
            Return New Result With {.Message = EditorResources.FormatText(message, commandName)}
        End If
        Try
            document.Save(savePath, encoding)
            Dim message = If(encoding Is Nothing, EditorResources.GetText(EditorMessage.Saved),
                             EditorResources.FormatText(EditorMessage.SavedWithEncoding, document.EncodingName))
            Return New Result With {.Message = message, .ShouldExit = commandName = "sq"}
        Catch ex As Exception When Document.IsFileError(ex)
            Return New Result With {.Message = EditorResources.FormatText(EditorMessage.SaveError, ex.Message)}
        End Try
    End Function

End Class
