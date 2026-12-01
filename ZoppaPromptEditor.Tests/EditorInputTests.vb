Imports Xunit

Public Class EditorInputTests
    <Fact>
    Public Sub InsertAndBackspaceOperateAtCursor()
        Dim buffer = Document.Open(Nothing)
        Dim keyboard As New EditorInput(buffer)
        keyboard.Handle(Key(ConsoleKey.A, "日"c), 5)
        keyboard.Handle(Key(ConsoleKey.Enter), 5)
        keyboard.Handle(Key(ConsoleKey.A, "本"c), 5)
        keyboard.Handle(Key(ConsoleKey.Home), 5)
        keyboard.Handle(Key(ConsoleKey.Backspace), 5)

        Assert.Equal("日本", buffer.GetDisplayText(0))
        Assert.Equal(1, buffer.Count)
        Assert.Equal((0, 3), keyboard.Cursor)
    End Sub

    <Fact>
    Public Sub NavigationAndDeletionKeepUtf8TextElementsIntact()
        Dim buffer = Document.Open(Nothing)
        Dim accented = "e" & ChrW(&H301)
        buffer.Insert(0, 0, "日" & accented & "😀" & "本")
        Dim keyboard As New EditorInput(buffer)
        keyboard.Handle(Key(ConsoleKey.RightArrow), 5)
        Assert.Equal((0, 3), keyboard.Cursor)
        keyboard.Handle(Key(ConsoleKey.RightArrow), 5)
        Assert.Equal((0, 6), keyboard.Cursor)
        keyboard.Handle(Key(ConsoleKey.Delete), 5)
        Assert.Equal("日" & accented & "本", buffer.GetDisplayText(0))
        keyboard.Handle(Key(ConsoleKey.Backspace), 5)
        Assert.Equal((0, 3), keyboard.Cursor)
        Assert.Equal("日本", buffer.GetDisplayText(0))
    End Sub

    <Fact>
    Public Sub PageNavigationKeepsColumnAcrossShorterLines()
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "日本")
        buffer.Split(0, 6)
        buffer.Split(1, 0)
        buffer.Insert(2, 0, "日本")
        Dim keyboard As New EditorInput(buffer)
        keyboard.Handle(Key(ConsoleKey.End), 1)
        keyboard.Handle(Key(ConsoleKey.PageDown), 1)
        Assert.Equal((1, 0), keyboard.Cursor)

        keyboard.Handle(Key(ConsoleKey.PageDown), 1)
        Assert.Equal((2, 6), keyboard.Cursor)
    End Sub

    <Fact>
    Public Sub HelpScrollsAndEscapeRestoresTheEditingCursor()
        Dim buffer = Document.Open(Nothing)
        Dim keyboard As New EditorInput(buffer)
        keyboard.Handle(Key(ConsoleKey.A, "a"c), 5)
        keyboard.Handle(Key(ConsoleKey.Escape), 5)
        keyboard.Handle(Key(ConsoleKey.H, "h"c), 5)
        keyboard.Handle(Key(ConsoleKey.E, "e"c), 5)
        keyboard.Handle(Key(ConsoleKey.L, "l"c), 5)
        keyboard.Handle(Key(ConsoleKey.P, "p"c), 5)
        keyboard.Handle(Key(ConsoleKey.Enter), 5)

        Dim help = keyboard.ActiveHelp
        Assert.NotNull(help)
        Assert.Null(keyboard.CommandText)

        Dim firstPage = help.GetPage(79, 5)
        keyboard.Handle(Key(ConsoleKey.UpArrow), 5)
        Assert.Equal(Of String)(firstPage, help.GetPage(79, 5))
        keyboard.Handle(Key(ConsoleKey.DownArrow), 5)
        Assert.Equal(firstPage(1), help.GetPage(79, 5)(0))
        keyboard.Handle(Key(ConsoleKey.UpArrow), 5)
        Assert.Equal(Of String)(firstPage, help.GetPage(79, 5))

        keyboard.Handle(Key(ConsoleKey.X, "x"c), 5)
        keyboard.Handle(Key(ConsoleKey.Q, control:=True), 5)
        Assert.Equal("a", buffer.GetDisplayText(0))
        Assert.True(keyboard.IsRunning)
        keyboard.Handle(Key(ConsoleKey.Escape), 5)
        Assert.Null(keyboard.ActiveHelp)
        Assert.Equal((0, 1), keyboard.Cursor)
        keyboard.Handle(Key(ConsoleKey.B, "b"c), 5)
        Assert.Equal("ab", buffer.GetDisplayText(0))
    End Sub

    <Fact>
    Public Sub SearchStaysInTheEditorAndHighlightsUpdatedText()
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "前 日本")
        Dim keyboard As New EditorInput(buffer)
        keyboard.Handle(Key(ConsoleKey.End), 5)
        Dim original = keyboard.Cursor

        For attempt = 1 To 2
            keyboard.Handle(Key(ConsoleKey.Escape), 5)
            For Each character In "search 日"
                keyboard.Handle(Key(ConsoleKey.A, character), 5)
            Next
            keyboard.Handle(Key(If(attempt = 1, ConsoleKey.Escape, ConsoleKey.Enter)), 5)
            Assert.Null(keyboard.CommandText)
            If attempt = 1 Then Assert.Equal(original, keyboard.Cursor)
        Next

        Assert.Equal((0, 4), keyboard.Cursor)
        Assert.Equal((3, 5), Assert.Single(keyboard.SearchHighlights.HighlightCells(0)))
        keyboard.Handle(Key(ConsoleKey.A, "a"c), 5)
        Assert.Equal((4, 6), Assert.Single(keyboard.SearchHighlights.HighlightCells(0)))
        Assert.Equal("前 a日本", buffer.GetDisplayText(0))
        keyboard.Handle(Key(ConsoleKey.Delete), 5)
        Assert.Empty(keyboard.SearchHighlights.HighlightCells(0))
        keyboard.Handle(Key(ConsoleKey.Z, control:=True), 5)
        Assert.Equal((4, 6), Assert.Single(keyboard.SearchHighlights.HighlightCells(0)))
    End Sub

    <Fact>
    Public Sub F3AndShiftF3NavigateAndWrapWithoutLeavingTheEditor()
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "日a日")
        buffer.Split(0, 7)
        buffer.Insert(1, 0, "空")
        buffer.Split(1, 3)
        buffer.Insert(2, 0, "b日")
        Dim keyboard As New EditorInput(buffer)
        keyboard.Handle(Key(ConsoleKey.F, control:=True), 5)
        keyboard.Handle(Key(ConsoleKey.Spacebar, " "c), 5)
        keyboard.Handle(Key(ConsoleKey.A, "日"c), 5)
        keyboard.Handle(Key(ConsoleKey.Enter), 5)
        Assert.Equal((0, 0), keyboard.Cursor)

        keyboard.Handle(Key(ConsoleKey.F3), 5)
        Assert.Equal((0, 4), keyboard.Cursor)
        keyboard.Handle(Key(ConsoleKey.F3), 5)
        Assert.Equal((2, 1), keyboard.Cursor)
        keyboard.Handle(Key(ConsoleKey.F3), 5)
        Assert.Equal((0, 0), keyboard.Cursor)

        keyboard.Handle(Key(ConsoleKey.F3, shift:=True), 5)
        Assert.Equal((2, 1), keyboard.Cursor)
        keyboard.Handle(Key(ConsoleKey.F3, shift:=True), 5)
        Assert.Equal((0, 4), keyboard.Cursor)
        Assert.Null(keyboard.CommandText)
        Assert.NotNull(keyboard.SearchHighlights)
    End Sub

    <Fact>
    Public Sub UnsavedQuitRequiresForceAndCommandsStayOutOfDocument()
        Dim buffer = Document.Open(Nothing)
        Dim keyboard As New EditorInput(buffer)
        keyboard.Handle(Key(ConsoleKey.A, "a"c), 5)
        keyboard.Handle(Key(ConsoleKey.Q, control:=True), 5)
        Assert.True(keyboard.IsRunning)
        Assert.Equal(EditorResources.GetText(EditorMessage.UnsavedChanges), keyboard.StatusMessage)

        keyboard.Handle(Key(ConsoleKey.Escape), 5)
        keyboard.Handle(Key(ConsoleKey.Q, "q"c), 5)
        keyboard.Handle(Key(ConsoleKey.D1, "!"c), 5)
        Assert.Equal("q!", keyboard.CommandText)
        keyboard.Handle(Key(ConsoleKey.Enter), 5)

        Assert.False(keyboard.IsRunning)
        Assert.Null(keyboard.CommandText)
        Assert.Equal("a", buffer.GetDisplayText(0))
    End Sub

    <Fact>
    Public Sub ShiftMovementExtendsAndShrinksSelectionAtUtf8Boundaries()
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "日😀本")
        Dim keyboard As New EditorInput(buffer)
        keyboard.Handle(Key(ConsoleKey.End), 5)
        keyboard.Handle(Key(ConsoleKey.LeftArrow, shift:=True), 5)
        keyboard.Handle(Key(ConsoleKey.LeftArrow, shift:=True), 5)
        Assert.Equal((0, 3, 0, 10), keyboard.SelectedRange.Value)

        keyboard.Handle(Key(ConsoleKey.RightArrow, shift:=True), 5)
        Assert.Equal((0, 7, 0, 10), keyboard.SelectedRange.Value)
        keyboard.Handle(Key(ConsoleKey.Escape), 5)
        Assert.Null(keyboard.SelectedRange)
        Assert.Null(keyboard.CommandText)
        Assert.Equal("日😀本", buffer.GetDisplayText(0))
    End Sub

    <Theory>
    <InlineData(ConsoleKey.Delete)>
    <InlineData(ConsoleKey.Backspace)>
    <InlineData(ConsoleKey.X)>
    Public Sub EditingActsOnTheEntireMultilineSelection(keyCode As ConsoleKey)
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "前中")
        buffer.Split(0, 6)
        buffer.Insert(1, 0, "日後")
        Dim keyboard As New EditorInput(buffer)
        keyboard.Handle(Key(ConsoleKey.RightArrow), 5)
        keyboard.Handle(Key(ConsoleKey.DownArrow, shift:=True), 5)
        Assert.Equal((0, 3, 1, 3), keyboard.SelectedRange.Value)

        Dim replaces = keyCode = ConsoleKey.X
        keyboard.Handle(Key(keyCode, If(replaces, "x"c, ChrW(0))), 5)
        Assert.Equal(If(replaces, "前x後", "前後"), buffer.GetDisplayText(0))
        Assert.Equal(1, buffer.Count)
        Assert.Null(keyboard.SelectedRange)
        Assert.Equal((0, If(replaces, 4, 3)), keyboard.Cursor)
    End Sub

    <Fact>
    Public Sub CutWritesMultilineSelectionBeforeRemovingIt()
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "前😀")
        buffer.Split(0, 7)
        buffer.Insert(1, 0, "日後")
        Dim clipboardText As String = Nothing
        Dim keyboard As New EditorInput(buffer,
            Sub(text)
                Assert.Equal("前😀", buffer.GetDisplayText(0))
                Assert.Equal("日後", buffer.GetDisplayText(1))
                clipboardText = text
            End Sub)
        keyboard.Handle(Key(ConsoleKey.RightArrow), 5)
        keyboard.Handle(Key(ConsoleKey.DownArrow, shift:=True), 5)
        keyboard.Handle(Key(ConsoleKey.X, control:=True), 5)

        Assert.Equal("😀" & Environment.NewLine & "日", clipboardText)
        Assert.Equal("前後", buffer.GetDisplayText(0))
        Assert.Equal(1, buffer.Count)
        Assert.Equal((0, 3), keyboard.Cursor)
        Assert.Null(keyboard.SelectedRange)
    End Sub

    <Fact>
    Public Sub CopyWritesMultilineSelectionAndKeepsItSelected()
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "前😀")
        buffer.Split(0, 7)
        buffer.Insert(1, 0, "日後")
        Dim clipboardText As String = Nothing
        Dim keyboard As New EditorInput(buffer, Sub(text) clipboardText = text)
        keyboard.Handle(Key(ConsoleKey.RightArrow), 5)
        keyboard.Handle(Key(ConsoleKey.DownArrow, shift:=True), 5)
        Dim selection = keyboard.SelectedRange
        Dim cursor = keyboard.Cursor
        keyboard.Handle(Key(ConsoleKey.C, control:=True), 5)

        Assert.Equal("😀" & Environment.NewLine & "日", clipboardText)
        Assert.Equal("前😀", buffer.GetDisplayText(0))
        Assert.Equal("日後", buffer.GetDisplayText(1))
        Assert.Equal(selection, keyboard.SelectedRange)
        Assert.Equal(cursor, keyboard.Cursor)
    End Sub

    <Theory>
    <InlineData(ConsoleKey.C)>
    <InlineData(ConsoleKey.X)>
    Public Sub UnavailableClipboardLeavesSelectionAndDocumentIntact(keyCode As ConsoleKey)
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "日本")
        Dim keyboard As New EditorInput(buffer,
            Sub(text) Throw New Runtime.InteropServices.ExternalException())
        keyboard.Handle(Key(ConsoleKey.End, shift:=True), 5)
        Dim selection = keyboard.SelectedRange
        keyboard.Handle(Key(keyCode, control:=True), 5)

        Assert.Equal("日本", buffer.GetDisplayText(0))
        Assert.Equal(selection, keyboard.SelectedRange)
        Assert.Equal(EditorResources.GetText(EditorMessage.ClipboardWriteError), keyboard.StatusMessage)
    End Sub

    <Theory>
    <InlineData(ConsoleKey.C)>
    <InlineData(ConsoleKey.X)>
    Public Sub ClipboardShortcutWithoutSelectionDoesNotTouchClipboard(keyCode As ConsoleKey)
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "日本")
        Dim writes = 0
        Dim keyboard As New EditorInput(buffer, Sub(text) writes += 1)
        keyboard.Handle(Key(keyCode, control:=True), 5)
        Assert.Equal(0, writes)
        Assert.Equal("日本", buffer.GetDisplayText(0))
    End Sub

    <Fact>
    Public Sub ControlSPreparesSaveAndWaitsForEnter()
        Dim path = IO.Path.Combine(IO.Path.GetTempPath(), $"zoppa-save-shortcut-{Guid.NewGuid():N}.txt")
        Try
            IO.File.WriteAllText(path, "before")
            Dim buffer = Document.Open(path)
            buffer.Insert(0, 0, "after ")
            Dim keyboard As New EditorInput(buffer)

            keyboard.Handle(Key(ConsoleKey.S, control:=True), 5)
            Assert.Equal("save", keyboard.CommandText)
            Assert.Equal("before", IO.File.ReadAllText(path))
            keyboard.Handle(Key(ConsoleKey.Escape), 5)
            Assert.Null(keyboard.CommandText)
            Assert.True(buffer.Dirty)

            keyboard.Handle(Key(ConsoleKey.S, control:=True), 5)
            keyboard.Handle(Key(ConsoleKey.Enter), 5)
            Assert.Null(keyboard.CommandText)
            Assert.Equal("after before", IO.File.ReadAllText(path))
            Assert.False(buffer.Dirty)
        Finally
            IO.File.Delete(path)
        End Try
    End Sub

    <Fact>
    Public Sub NoCommandTogglesLineNumbersWithoutEditingTheDocument()
        Dim buffer = Document.Open(Nothing)
        Dim keyboard As New EditorInput(buffer)
        Assert.True(keyboard.LineNumbersVisible)

        For Each argument In {"off", "on", "unknown", "off"}
            keyboard.Handle(Key(ConsoleKey.Escape), 5)
            For Each character In "no " & argument
                keyboard.Handle(Key(ConsoleKey.A, character), 5)
            Next
            keyboard.Handle(Key(ConsoleKey.Enter), 5)
            Assert.Equal(argument <> "off", keyboard.LineNumbersVisible)
            If argument = "unknown" Then
                Assert.Equal(EditorResources.GetText(EditorMessage.LineNumbersUsage), keyboard.StatusMessage)
            End If
        Next

        Assert.Equal((0, 0), keyboard.Cursor)
        Assert.False(buffer.Dirty)
    End Sub

    <Fact>
    Public Sub ControlGPreparesGoAndMovesToRequestedPosition()
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "先頭")
        buffer.Split(0, 6)
        buffer.Insert(1, 0, "日😀")
        Dim keyboard As New EditorInput(buffer)

        keyboard.Handle(Key(ConsoleKey.G, control:=True), 5)
        Assert.Equal("go", keyboard.CommandText)
        Assert.Equal((0, 0), keyboard.Cursor)
        keyboard.Handle(Key(ConsoleKey.Spacebar, " "c), 5)
        keyboard.Handle(Key(ConsoleKey.D2, "2"c), 5)
        keyboard.Handle(Key(ConsoleKey.Enter), 5)
        Assert.Null(keyboard.CommandText)
        Assert.Equal((1, 0), keyboard.Cursor)
    End Sub

    <Theory>
    <InlineData("0", 0, 0)>
    <InlineData("$", 1, 7)>
    Public Sub GoAcceptsDocumentStartAndEnd(argument As String, requestedRow As Integer, offset As Integer)
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "先頭")
        buffer.Split(0, 6)
        buffer.Insert(1, 0, "日😀")
        Dim commands As New EditorCommands()

        Assert.Equal((requestedRow, offset), commands.Execute("go " & argument, buffer).CursorTarget.Value)
    End Sub

    <Fact>
    Public Sub GoRejectsAnOutOfRangeLine()
        Dim buffer = Document.Open(Nothing)
        Dim commands As New EditorCommands()
        Dim result = commands.Execute("go 2", buffer)
        Assert.Null(result.CursorTarget)
        Assert.Equal(EditorResources.FormatText(EditorMessage.GoOutOfRange, 1), result.Message)
    End Sub

    <Fact>
    Public Sub ControlFPreparesSearchAndWaitsForEnter()
        Dim keyboard As New EditorInput(Document.Open(Nothing))
        keyboard.Handle(Key(ConsoleKey.F, control:=True), 5)
        Assert.Equal("search", keyboard.CommandText)
        Assert.Null(keyboard.SearchHighlights)

        keyboard.Handle(Key(ConsoleKey.Enter), 5)
        Assert.Equal("search ", keyboard.CommandText)
        Assert.Null(keyboard.SearchHighlights)
    End Sub

    <Fact>
    Public Sub ControlOPreparesOpenAndAllowsPastingAPathBeforeEnter()
        Dim path = IO.Path.Combine(IO.Path.GetTempPath(), $"zoppa open shortcut {Guid.NewGuid():N}.txt")
        Try
            IO.File.WriteAllText(path, "日本語")
            Dim original = Document.Open(Nothing)
            Dim keyboard As New EditorInput(original, readClipboard:=Function() $" ""{path}""")
            keyboard.Handle(Key(ConsoleKey.O, control:=True), 5)
            Assert.Equal("open", keyboard.CommandText)
            keyboard.Handle(Key(ConsoleKey.V, control:=True), 5)
            Assert.Same(original, keyboard.ActiveDocument)
            Assert.Equal($"open ""{path}""", keyboard.CommandText)

            keyboard.Handle(Key(ConsoleKey.Enter), 5)
            Assert.Null(keyboard.CommandText)
            Assert.Equal(path, keyboard.ActiveDocument.Path)
            Assert.Equal("日本語", keyboard.ActiveDocument.GetDisplayText(0))
        Finally
            IO.File.Delete(path)
        End Try
    End Sub

    <Fact>
    Public Sub PasteReplacesMultilineSelectionAndUsesUtf8CursorOffset()
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "前中")
        buffer.Split(0, 6)
        buffer.Insert(1, 0, "日後")
        Dim keyboard As New EditorInput(buffer, readClipboard:=Function() "😀" & vbCrLf & "あ" & vbLf)
        keyboard.Handle(Key(ConsoleKey.RightArrow), 5)
        keyboard.Handle(Key(ConsoleKey.DownArrow, shift:=True), 5)
        keyboard.Handle(Key(ConsoleKey.V, control:=True), 5)

        Assert.Equal(3, buffer.Count)
        Assert.Equal("前😀", buffer.GetDisplayText(0))
        Assert.Equal("あ", buffer.GetDisplayText(1))
        Assert.Equal("後", buffer.GetDisplayText(2))
        Assert.Equal((2, 0), keyboard.Cursor)
        Assert.Null(keyboard.SelectedRange)
    End Sub

    <Fact>
    Public Sub PastingMultilineCommandDoesNotExecuteIt()
        Dim keyboard As New EditorInput(Document.Open(Nothing), readClipboard:=Function() "q!" & vbCrLf)
        keyboard.Handle(Key(ConsoleKey.Escape), 5)
        keyboard.Handle(Key(ConsoleKey.V, control:=True), 5)
        Assert.True(keyboard.IsRunning)
        Assert.Equal("q! ", keyboard.CommandText)
    End Sub

    <Fact>
    Public Sub ControlASelectsEntireDocumentIncludingItsFinalLineBreak()
        Dim buffer = Document.Open(Nothing)
        buffer.Insert(0, 0, "日本")
        buffer.Split(0, 6)
        buffer.Insert(1, 0, "😀")
        buffer.Split(1, 4)
        Dim copied As String = Nothing
        Dim keyboard As New EditorInput(buffer, Sub(text) copied = text)
        keyboard.Handle(Key(ConsoleKey.RightArrow), 5)
        keyboard.Handle(Key(ConsoleKey.RightArrow, shift:=True), 5)
        keyboard.Handle(Key(ConsoleKey.A, control:=True), 5)

        Assert.Equal((0, 0, 2, 0), keyboard.SelectedRange.Value)
        keyboard.Handle(Key(ConsoleKey.C, control:=True), 5)
        Assert.Equal("日本" & Environment.NewLine & "😀" & Environment.NewLine, copied)

        keyboard.Handle(Key(ConsoleKey.Delete), 5)
        Assert.Equal(1, buffer.Count)
        Assert.Empty(buffer(0))
        Assert.Null(keyboard.SelectedRange)
        Assert.Equal((0, 0), keyboard.Cursor)
    End Sub

    <Fact>
    Public Sub UndoAndRedoTrackTheSavedVersionAndDiscardReplacedHistory()
        Dim path = IO.Path.Combine(IO.Path.GetTempPath(), $"zoppa-undo-{Guid.NewGuid():N}.txt")
        Try
            Dim buffer = Document.Open(path)
            Dim keyboard As New EditorInput(buffer)
            keyboard.Handle(Key(ConsoleKey.A, "日"c), 5)
            keyboard.Handle(Key(ConsoleKey.A, "本"c), 5)
            buffer.Save(path)

            keyboard.Handle(Key(ConsoleKey.Z, control:=True), 5)
            Assert.Equal("日", buffer.GetDisplayText(0))
            Assert.Equal((0, 3), keyboard.Cursor)
            Assert.True(buffer.Dirty)
            keyboard.Handle(Key(ConsoleKey.Y, control:=True), 5)
            Assert.Equal("日本", buffer.GetDisplayText(0))
            Assert.Equal((0, 6), keyboard.Cursor)
            Assert.False(buffer.Dirty)

            keyboard.Handle(Key(ConsoleKey.Z, control:=True), 5)
            keyboard.Handle(Key(ConsoleKey.A, "光"c), 5)
            keyboard.Handle(Key(ConsoleKey.Y, control:=True), 5)
            Assert.Equal("日光", buffer.GetDisplayText(0))
            Assert.True(buffer.Dirty)
            Assert.Equal("日本", IO.File.ReadAllText(path))
        Finally
            IO.File.Delete(path)
        End Try
    End Sub

    <Fact>
    Public Sub UndoAndRedoTreatMultilineReplacementAsOneEdit()
        Dim buffer = Document.Open(Nothing)
        Dim keyboard As New EditorInput(buffer, readClipboard:=Function() "差" & vbLf & "替")
        keyboard.Handle(Key(ConsoleKey.A, "元"c), 5)
        keyboard.Handle(Key(ConsoleKey.A, control:=True), 5)
        keyboard.Handle(Key(ConsoleKey.V, control:=True), 5)
        Assert.Equal(2, buffer.Count)

        keyboard.Handle(Key(ConsoleKey.Z, control:=True), 5)
        Assert.Equal(1, buffer.Count)
        Assert.Equal("元", buffer.GetDisplayText(0))
        Assert.Equal((0, 3), keyboard.Cursor)

        keyboard.Handle(Key(ConsoleKey.Y, control:=True), 5)
        Assert.Equal(2, buffer.Count)
        Assert.Equal("差", buffer.GetDisplayText(0))
        Assert.Equal("替", buffer.GetDisplayText(1))
        Assert.Equal((1, 3), keyboard.Cursor)
    End Sub

    <Fact>
    Public Sub UndoCutRestoresOriginalLineEndingsAndClearsDirtyState()
        Dim path = IO.Path.Combine(IO.Path.GetTempPath(), $"zoppa-undo-cut-{Guid.NewGuid():N}.txt")
        Dim content = "日本" & vbCrLf & "語" & vbLf
        Try
            IO.File.WriteAllText(path, content)
            Dim buffer = Document.Open(path)
            Dim writes = 0
            Dim keyboard As New EditorInput(buffer, Sub(text) writes += 1)
            keyboard.Handle(Key(ConsoleKey.A, control:=True), 5)
            keyboard.Handle(Key(ConsoleKey.X, control:=True), 5)
            Assert.Empty(buffer(0))

            keyboard.Handle(Key(ConsoleKey.Z, control:=True), 5)
            Assert.Equal(content, buffer.GetRangeText(0, 0, 2, 0))
            Assert.False(buffer.Dirty)
            keyboard.Handle(Key(ConsoleKey.Y, control:=True), 5)
            Assert.Empty(buffer(0))
            Assert.True(buffer.Dirty)
            Assert.Equal(1, writes)
        Finally
            IO.File.Delete(path)
        End Try
    End Sub

    Private Shared Function Key(code As ConsoleKey, Optional character As Char = ChrW(0),
                                Optional control As Boolean = False, Optional shift As Boolean = False) As ConsoleKeyInfo
        Return New ConsoleKeyInfo(character, code, shift, False, control)
    End Function
End Class
