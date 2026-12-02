Imports System.Runtime.InteropServices

''' <summary>
''' コンソールの入力バッファを直接読み、キー入力、マウスホイール、左ボタンの操作を取り出す。
''' Console.ReadKey はマウスイベントを読み捨てるため、このクラスで読む。
''' INPUT_RECORD は union を含むため、構造体の配列としてではなく非管理メモリ上のバイト列として、オフセットを指定して読む。
''' </summary>
Friend NotInheritable Class ConsoleInputReader
    Implements IDisposable

    Private Const StdInputHandle As Integer = -10
    Private Const RecordSize As Integer = 20
    Private Const MaxRecords As Integer = 16
    Private Const KeyEventType As Integer = &H1
    Private Const MouseEventType As Integer = &H2
    Private Const MouseMoved As Integer = &H1
    Private Const MouseWheeled As Integer = &H4
    Private Const LeftButton As Integer = &H1
    Private Const ShiftPressed As Integer = &H10
    Private Const AltPressed As Integer = &H3
    Private Const CtrlPressed As Integer = &HC
    Private Const WheelLinesPerNotch As Integer = 3

    Public Enum MouseAction
        Down
        Drag
        Up
    End Enum

    ' INPUT_RECORD のオフセット: EventType @0、union @4。
    ' KEY_EVENT_RECORD: bKeyDown @4、wVirtualKeyCode @10、UnicodeChar @14、dwControlKeyState @16。
    ' MOUSE_EVENT_RECORD: dwMousePosition @4、dwButtonState @8、dwEventFlags @16。
    Private Const EventTypeOffset As Integer = 0
    Private Const KeyDownOffset As Integer = 4
    Private Const VirtualKeyOffset As Integer = 10
    Private Const UnicodeCharOffset As Integer = 14
    Private Const KeyControlStateOffset As Integer = 16
    Private Const MousePositionOffset As Integer = 4
    Private Const MouseButtonStateOffset As Integer = 8
    Private Const MouseEventFlagsOffset As Integer = 16

    Private ReadOnly handle As IntPtr = GetStdHandle(StdInputHandle)
    Private ReadOnly buffer As IntPtr = Marshal.AllocHGlobal(RecordSize * MaxRecords)
    Private leftDown As Boolean

    ''' <summary>
    ''' 読み取り待ちの入力イベントがあるかを返す。キーの押し離しやマウス移動も含む。
    ''' </summary>
    Public Function HasPendingInput() As Boolean
        Dim count As UInteger
        Return GetNumberOfConsoleInputEvents(handle, count) AndAlso count > 0
    End Function

    ''' <summary>
    ''' 待機中の入力イベントをすべて読み、キー押下、ホイール、左ボタンの操作をそれぞれ通知する。
    ''' ホイールの通知値は行数で、負の値が上方向。マウス座標はコンソールバッファ上の位置。
    ''' </summary>
    Public Sub Drain(onKey As Action(Of ConsoleKeyInfo), onWheel As Action(Of Integer),
                     onMouse As Action(Of MouseAction, Integer, Integer))
        Dim count As Integer
        If Not ReadConsoleInput(handle, buffer, MaxRecords, count) Then Return

        For index = 0 To count - 1
            Dim record = IntPtr.Add(buffer, index * RecordSize)
            Dim eventType = Marshal.ReadInt16(record, EventTypeOffset) And &HFFFF
            If eventType = KeyEventType AndAlso Marshal.ReadInt32(record, KeyDownOffset) <> 0 Then
                onKey(ToKeyInfo(record))
            ElseIf eventType = MouseEventType Then
                DispatchMouse(record, onWheel, onMouse)
            End If
        Next
    End Sub

    Private Sub DispatchMouse(record As IntPtr, onWheel As Action(Of Integer),
                              onMouse As Action(Of MouseAction, Integer, Integer))
        Dim flags = Marshal.ReadInt32(record, MouseEventFlagsOffset)
        Dim buttons = Marshal.ReadInt32(record, MouseButtonStateOffset)
        If (flags And MouseWheeled) <> 0 Then
            ' ホイール量は ButtonState の上位ワードに符号付きで入る。正の値は手前から奥への回転(上方向)。
            Dim delta = buttons >> 16
            If delta <> 0 Then onWheel(-Math.Sign(delta) * WheelLinesPerNotch)
            Return
        End If

        Dim pressed = (buttons And LeftButton) <> 0
        Dim position = Marshal.ReadInt32(record, MousePositionOffset)
        Dim x = position And &HFFFF
        Dim y = position >> 16
        If pressed AndAlso Not leftDown Then
            onMouse(MouseAction.Down, x, y)
        ElseIf pressed AndAlso (flags And MouseMoved) <> 0 Then
            onMouse(MouseAction.Drag, x, y)
        ElseIf Not pressed AndAlso leftDown Then
            onMouse(MouseAction.Up, x, y)
        End If
        leftDown = pressed
    End Sub

    Private Shared Function ToKeyInfo(record As IntPtr) As ConsoleKeyInfo
        Dim state = Marshal.ReadInt32(record, KeyControlStateOffset)
        Dim keyChar = ChrW(Marshal.ReadInt16(record, UnicodeCharOffset) And &HFFFF)
        Dim virtualKey = Marshal.ReadInt16(record, VirtualKeyOffset) And &HFFFF
        Return New ConsoleKeyInfo(keyChar, CType(virtualKey, ConsoleKey),
                                  (state And ShiftPressed) <> 0,
                                  (state And AltPressed) <> 0,
                                  (state And CtrlPressed) <> 0)
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        Marshal.FreeHGlobal(buffer)
    End Sub

    <DllImport("kernel32.dll")>
    Private Shared Function GetStdHandle(standardHandle As Integer) As IntPtr
    End Function

    <DllImport("kernel32.dll")>
    Private Shared Function GetNumberOfConsoleInputEvents(consoleInput As IntPtr, ByRef count As UInteger) As Boolean
    End Function

    <DllImport("kernel32.dll", EntryPoint:="ReadConsoleInputW")>
    Private Shared Function ReadConsoleInput(consoleInput As IntPtr, buffer As IntPtr, length As Integer,
                                             ByRef read As Integer) As Boolean
    End Function

End Class
