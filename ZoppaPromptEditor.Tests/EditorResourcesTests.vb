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
            Dim text = EditorResources.GetHelpText()
            Dim heading = If(cultureName = "ja-JP", "zpe（zoppa prompt editor）", "zpe (zoppa prompt editor)")
            Dim versionLine = If(cultureName = "ja-JP", "バージョン: 1.0.0.1", "Version: 1.0.0.1")
            Assert.StartsWith(heading & vbLf & versionLine & vbLf, text.Replace(vbCrLf, vbLf))
            Assert.Contains(":help", text)
            Assert.Contains("Copyright © 2026 zoppa software", text)
            Assert.Contains(If(cultureName = "ja-JP", "開発者: zoppa software", "Author: zoppa software"), text)
        Finally
            CultureInfo.CurrentUICulture = originalCulture
        End Try
    End Sub
End Class
