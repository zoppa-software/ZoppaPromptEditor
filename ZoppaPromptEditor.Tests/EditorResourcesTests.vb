Imports System.Globalization
Imports Xunit

Public Class EditorResourcesTests
    <Theory>
    <InlineData("ja-JP", "保存しました。", "挿入")>
    <InlineData("en-US", "Saved.", "INSERT")>
    <InlineData("fr-FR", "Saved.", "INSERT")>
    Public Sub ResolvesMessagesForUiCulture(cultureName As String, saved As String, insertMode As String)
        Dim originalCulture = CultureInfo.CurrentUICulture
        Try
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(cultureName)
            For Each message As EditorMessage In [Enum].GetValues(GetType(EditorMessage))
                Assert.False(String.IsNullOrWhiteSpace(EditorResources.GetText(message)), message.ToString())
            Next

            Assert.Equal(saved, EditorResources.GetText(EditorMessage.Saved))
            Dim status = EditorResources.FormatText(EditorMessage.InsertStatus, "notes.txt", " [+]")
            Assert.Contains("notes.txt [+]", status)
            Assert.Contains(insertMode, status)

            Dim commands As New EditorCommands()
            Dim help = commands.Execute("help", Document.Open(Nothing))
            Assert.True(help.ShowHelp)
            Assert.False(help.ShouldExit)
            Dim text = EditorResources.GetText(EditorMessage.HelpBody)
            Assert.Contains(":help", text)
            Assert.Contains(If(cultureName = "ja-JP", "ヘルプ", "Help"), text)
        Finally
            CultureInfo.CurrentUICulture = originalCulture
        End Try
    End Sub
End Class
