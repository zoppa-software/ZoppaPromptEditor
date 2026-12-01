Imports System.Globalization
Imports System.Resources

Friend Enum EditorMessage
    Usage
    StartupOptions
    InteractiveUsage
    StartupError
    NewFile
    InsertStatus
    SelectionStatus
    ClipboardWriteError
    ClipboardReadError
    ClipboardNullCharacter
    CommandHint
    GoUsage
    GoOutOfRange
    LineNumbersUsage
    HelpBody
    HelpFooter
    SearchResults
    SearchNoMatches
    ReplaceUsage
    ReplaceResult
    UnsavedChanges
    FileNameRequired
    Saved
    SaveError
    SaveUsage
    SavedWithEncoding
    OpenUsage
    OpenUnsavedChanges
    UnknownEncoding
    OpenBomMismatch
    OpenError
    Opened
End Enum

Friend Module EditorResources
    Private ReadOnly Resources As New ResourceManager(
        "ZoppaPromptEditor.EditorStrings", GetType(EditorMessage).Assembly)

    Public Function GetText(message As EditorMessage) As String
        Return Resources.GetString(message.ToString(), CultureInfo.CurrentUICulture)
    End Function

    Public Function FormatText(message As EditorMessage, ParamArray arguments As Object()) As String
        Return String.Format(CultureInfo.CurrentCulture, GetText(message), arguments)
    End Function
End Module
