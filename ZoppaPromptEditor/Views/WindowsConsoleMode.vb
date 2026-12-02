Imports System.Runtime.InteropServices

Friend NotInheritable Class WindowsConsoleMode
    Implements IDisposable

    Private Const StandardInput As Integer = -10
    Private Const StandardOutput As Integer = -11
    Private Const ProcessedInput As UInteger = &H1UI
    Private Const LineInput As UInteger = &H2UI
    Private Const EchoInput As UInteger = &H4UI
    Private Const VirtualTerminalInput As UInteger = &H200UI
    Private Const ProcessedOutput As UInteger = &H1UI
    Private Const VirtualTerminalOutput As UInteger = &H4UI
    Private Const EnableMouseInput As UInteger = &H10UI
    Private Const QuickEditMode As UInteger = &H40UI
    Private Const ExtendedFlags As UInteger = &H80UI

    Private ReadOnly handle As IntPtr
    Private ReadOnly originalMode As UInteger
    Public ReadOnly Property Enabled As Boolean

    Private Sub New(standardHandle As Integer, enable As UInteger, disable As UInteger)
        handle = GetStdHandle(standardHandle)
        Dim currentMode As UInteger
        If GetConsoleMode(handle, currentMode) Then
            originalMode = currentMode
            Enabled = SetConsoleMode(handle, (currentMode Or enable) And Not disable)
        End If
    End Sub

    Public Shared Function ForEditorInput() As WindowsConsoleMode
        ' Line input makes the console host consume Ctrl+S as Pause.
        ' Mouse input is enabled for the wheel; QuickEdit is disabled because it would consume mouse events.
        Return New WindowsConsoleMode(StandardInput, EnableMouseInput Or ExtendedFlags,
                                      ProcessedInput Or LineInput Or EchoInput Or VirtualTerminalInput Or QuickEditMode)
    End Function

    Public Shared Function ForVirtualTerminalOutput() As WindowsConsoleMode
        Return New WindowsConsoleMode(StandardOutput, ProcessedOutput Or VirtualTerminalOutput, 0UI)
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        If Enabled Then SetConsoleMode(handle, originalMode)
    End Sub

    <DllImport("kernel32.dll")>
    Private Shared Function GetStdHandle(standardHandle As Integer) As IntPtr
    End Function

    <DllImport("kernel32.dll")>
    Private Shared Function GetConsoleMode(consoleHandle As IntPtr, ByRef mode As UInteger) As Boolean
    End Function

    <DllImport("kernel32.dll")>
    Private Shared Function SetConsoleMode(consoleHandle As IntPtr, mode As UInteger) As Boolean
    End Function
End Class
