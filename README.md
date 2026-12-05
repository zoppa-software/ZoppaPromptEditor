# zpe

English | [日本語](README.ja.md)

zpe (zoppa prompt editor) is a text editor for the Windows terminal. It supports keyboard and mouse editing and can open and save files in UTF-8, UTF-16, Shift_JIS, and other encodings.

## Build and run

Run these commands from the repository root in Windows Command Prompt. Building the VB.NET project requires the .NET SDK 8.0 or later and the .NET Framework 4.8 Developer Pack. Running the executable requires the .NET Framework 4.8 runtime.

```bat
dotnet build src\ZoppaPromptEditor\ZoppaPromptEditor.vbproj -c Release
src\ZoppaPromptEditor\bin\Release\net48\zpe.exe "notes.txt"
src\ZoppaPromptEditor\bin\Release\net48\zpe.exe "C:\docs\work notes.txt"
src\ZoppaPromptEditor\bin\Release\net48\zpe.exe --encode shift_jis "C:\docs\old notes.txt"
src\ZoppaPromptEditor\bin\Release\net48\zpe.exe --help
```

You can pass one path at startup. Relative paths are resolved from the current working directory. Put paths containing spaces in double quotes. Omit the path to edit an untitled document, or provide a new file name to create it on the first save.

Use `--encode` to specify an encoding. With no encoding option or with `--encode auto`, zpe uses the file's byte order mark (BOM), or UTF-8 if there is no BOM. Once the editor is running, use `:open` to open another file. Run `--help` or `-h` to see startup options and editing instructions.

The editor stores text and line endings as UTF-8 byte arrays and converts visible rows to strings for display. Saving without an explicit encoding preserves the current encoding and BOM. Changing the encoding preserves existing line endings.

## Startup macros

Run `zpe --macro "startup.txt" "notes.txt"` to open the document and run a UTF-8 macro before editing. Start each command on a new line. For example, this macro appends the current date and time and saves the document.

```text
:go $
:now
:save
```

To insert multiple lines, enclose the argument to `:i` in double quotes. Write `""` to insert a literal double quote inside the quoted text.

```text
:go $
:i "
First line
Second line with ""quotes"""
:save
```

Blank lines between commands are skipped, and the leading colon is optional. A failed command reports the file and starting line number and stops execution. A successful quit command ends the editor immediately.

Without an interactive console, the editor exits after the macro. Include a save command if the macro changes the document. Unsaved changes at the end of a batch cause a nonzero exit.

The interface and help appear in Japanese on a Japanese Windows UI and fall back to English otherwise. Text is stored in the [Japanese resources](src/ZoppaPromptEditor/Resources/EditorStrings.ja.resx) and [English resources](src/ZoppaPromptEditor/Resources/EditorStrings.resx). When distributing a build, place `zpe.exe.config` beside `zpe.exe` and keep `zpe.resources.dll` in the `ja` subdirectory.

## Color settings

Edit `appSettings` in `zpe.exe.config` using `#RRGGBB` values, then restart zpe. The build reads its initial settings from [App.config](src/ZoppaPromptEditor/App.config).

| Setting | Affects | Default |
| --- | --- | --- |
| `LineNumberColor` | Line numbers displayed by `:no on` | `#FFF2A8` |
| `EmptyLineMarkerColor` | The `~` markers below the end of the document | `#244A99` |
| `HighlightForegroundColor` | Search match text | `#00FF00` |
| `CommandBackgroundColor` | Optional command and status bar background override | Automatic |

At startup, the editor uses the terminal's foreground and background colors to shade the cursor line and the command and status bar. It uses the Windows console palette when the terminal does not report its colors.

Missing or invalid values use the defaults. Terminals without virtual terminal output use the standard 16 console colors.

## Editing and commands

Type to insert text. Use the arrow keys to move, Home and End to reach the start and end of a line, and Page Up and Page Down to move one page. Enter inserts a line break, Tab inserts a tab, and Backspace and Delete remove text.

Press Ctrl+A to select the entire document, hold Shift while moving the cursor, or drag with the left mouse button. Dragging above or below the text area scrolls and extends the selection. Ctrl+C copies, Ctrl+X cuts, and Ctrl+V pastes. Typing or pasting replaces the selection. Press Backspace or Delete to remove it, or Esc to clear it.

Use Ctrl+click to extend the editor selection to the clicked position, including after scrolling. Shift+click also works in console hosts that forward it. Windows Terminal uses Shift+click for its own text selection.

When the document extends below the text area, drag the vertical scrollbar thumb (`|`) at the far right to move through the document. Click the shaded track above or below the thumb to scroll by one page. The scrollbar uses the same background as the command and status bar.

Press Ctrl+Z to undo and Ctrl+Y to redo. A cut or multiline paste is one edit. Making a new edit after Undo clears the redo history.

The bottom line shows the file name, the unsaved mark `[+]`, and the cursor position. Press Esc to open the command prompt, type after the colon, and press Enter. To cancel, clear the text with Backspace, then press Backspace or Enter while the prompt is empty.

| Command or shortcut | Action |
| --- | --- |
| `:save [encoding] [file]` | Save. Omit the encoding to keep the current settings. |
| `:sq [encoding] [file]` | Save with the same arguments as `:save`, then quit if saving succeeds. |
| `:q` | Quit if there are no unsaved changes. |
| `:q!` | Discard unsaved changes and quit. |
| `:help` | Open help. Scroll with Up, Down, or the mouse wheel. Press Esc to return to editing. |
| `:search [text]` | Search the document and highlight matches. |
| `:replace old new` | Replace matches throughout the document. |
| `:go line` | Go to the start of the specified line. Line numbering starts at 1. |
| `:go 0` / `:go $` | Go to the start or end of the document. |
| `:now` | Insert the local date and time at the cursor. The bundled configuration uses `yyyy-MM-dd HH:mm:ss`. |
| `:i text` / `:i "text"` | Insert text at the cursor. Quoted text can span lines in a macro. |
| `:no on` / `:no off` | Show or hide line numbers. They are shown at startup. |
| `:open [encoding] file` | Open an existing file. If the encoding is omitted, use the BOM or fall back to UTF-8. |
| Ctrl+S / Ctrl+O | Fill in `:save` or `:open`. Add arguments as needed and press Enter. |
| Ctrl+F / Ctrl+H | Fill in `:search` or `:replace`. Add the search or replacement text and press Enter. |
| Ctrl+G | Fill in `:go`. Add a line number, `0`, or `$` and press Enter. |
| Ctrl+Q | Behaves like `:q`. |

Give an untitled document a file name on its first save, for example `:save "work notes.txt"`. After that, `:save` and `:sq` can omit the path. Saving overwrites an existing file at the destination.

To change the `:now` format, edit `NowFormat` in `zpe.exe.config` under `appSettings` and restart zpe. Use a .NET date and time format. A missing, blank, or invalid setting uses `yyyyMMddHHmmss`.

For example, `:i  hello world` inserts one leading space followed by `hello world`. When the first character after the separator is a double quote, write each literal quote inside the quoted text as `""`. A macro preserves line breaks inside the quotes and uses the document's line endings.

```text
:i "First line
He said ""hello""."
```

An unquoted argument ends at the end of the line and preserves spaces and quotes literally. The characters `\n` are inserted literally in both forms. In the interactive command prompt, pasted line breaks become spaces. Paste directly into the document to keep them.

Use `:save "new notes.txt"` to save under a different name with the same encoding, or `:save shift_jis "old notes.txt"` to save as Shift_JIS. Use `utf-8` for UTF-8 without a BOM and `utf-8-bom` to include one. After a successful save with an explicit encoding, subsequent saves default to that encoding.

To open a file with an explicit encoding, use a command such as `:open shift_jis "C:\docs\old notes.txt"`. Encoding names such as `utf-8`, `utf-16`, and `euc-jp`, or code page numbers such as `932`, are accepted. Use `:open auto notes.txt` to request automatic detection. Quote paths that contain spaces or are also encoding names. Save any changes before switching files.

Search is case-sensitive and moves the cursor to the first match at or after its current position, wrapping at the end of the document. Highlights update as you edit. Press F3 or Ctrl+N for the next match, and Shift+F3 or Ctrl+P for the previous match. Use the Ctrl shortcuts if your terminal intercepts F3.

Replacement is case-sensitive and processes non-overlapping matches. Quote arguments containing spaces, as in `:replace "old notes" "new notes"`. Use `""` as the replacement to delete each match, and Ctrl+Z to undo the entire replacement.

## Source and verification

| Directory | Contents |
| --- | --- |
| [src/](src/) | VB.NET editor and localized resources |
| [tests/](tests/) | xUnit tests |
| [installer/](installer/) | Visual Studio setup project and MSI build script |
| [docs/](docs/) | Design documentation |
| [examples/](examples/) | [Sample text](examples/sample.txt) for trying the editor |

To build the installer, open `ZoppaPromptEditor.slnx` in Visual Studio with the Microsoft Visual Studio Installer Projects extension and build the `Release` configuration. The build creates `installer/Release/zpe_installer.msi` and `installer/Release/setup.exe`. These are build outputs suitable for attaching to a GitHub Release.

The [design document](docs/design.md) describes how the editor is organized and links to the detailed implementation reports (in Japanese).

`Program.vb` handles startup. `Editor.vb` coordinates console input and rendering. `EditorInput.vb` interprets keys and applies edits, `EditorCommands.vb` handles commands, and `EditorHelp.vb` manages help pages. `Document.vb` handles text and file I/O, `EditorSearch.vb` handles matching and highlights, and `Display.vb` calculates terminal cell widths.

To check the editor manually, start it, type several lines including Japanese text, save with `:save`, and quit with `:q`. Reopen the file to verify its contents, then make another edit and confirm that `:q` keeps the editor open.

The xUnit tests cover keyboard input, editing, saving, startup macros, and display calculations. Run them from the repository root.

```bat
dotnet test tests\ZoppaPromptEditor.Tests\ZoppaPromptEditor.Tests.vbproj -c Release
```

## License

See [LICENSE](LICENSE).
