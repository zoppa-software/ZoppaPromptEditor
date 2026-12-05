Imports System.Globalization
Imports System.Reflection
Imports System.Resources

Friend Enum EditorMessage
    Usage
    StartupOptions
    InteractiveUsage
    StartupError
    MacroCommandError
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
    InsertUsage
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
    Private ReadOnly displayVersion As String =
        GetType(EditorMessage).Assembly.GetCustomAttribute(Of AssemblyInformationalVersionAttribute)().InformationalVersion

    Public Function GetText(message As EditorMessage) As String
        Return Resources.GetString(message.ToString(), CultureInfo.CurrentUICulture)
    End Function

    Public Function FormatText(message As EditorMessage, ParamArray arguments As Object()) As String
        Return String.Format(CultureInfo.CurrentCulture, GetText(message), arguments)
    End Function

    Public Function GetHelpText() As String
        Return FormatText(EditorMessage.HelpBody, displayVersion)
    End Function
End Module
