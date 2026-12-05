Imports System.Runtime.InteropServices
Imports System.Globalization
Imports System.Text
Imports System.Text.RegularExpressions

''' <summary>
''' コンソールの入力バッファを直接読み、キー入力、マウスホイール、左ボタンの操作を取り出す。
''' Console.ReadKey はマウスイベントを読み捨てるため、このクラスで読む。
''' INPUT_RECORD は union を含むため、構造体の配列としてではなく非管理メモリ上のバイト列として、オフセットを指定して読む。
''' </summary>
Friend NotInheritable Class ConsoleInputReader
    Implements IDisposable

    ''' <summary>標準入力ハンドルを取得するための識別子。</summary>
    Private Const StdInputHandle As Integer = -10

    ''' <summary>INPUT_RECORD 一件のバイト数。</summary>
    Private Const RecordSize As Integer = 20

    ''' <summary>一回の読み取りで取得するレコード数の上限。</summary>
    Private Const MaxRecords As Integer = 16

    ''' <summary>キー入力を表すレコード種別。</summary>
    Private Const KeyEventType As Integer = &H1

    ''' <summary>マウス入力を表すレコード種別。</summary>
    Private Const MouseEventType As Integer = &H2

    ''' <summary>マウス移動を示すイベントフラグ。</summary>
    Private Const MouseMoved As Integer = &H1

    ''' <summary>ホイール回転を示すイベントフラグ。</summary>
    Private Const MouseWheeled As Integer = &H4

    ''' <summary>左ボタンの押下を示す状態ビット。</summary>
    Private Const LeftButton As Integer = &H1

    ''' <summary>Shift キーの押下を示す状態ビット。</summary>
    Private Const ShiftPressed As Integer = &H10

    ''' <summary>左右いずれかの Alt キーの押下を示すビットマスク。</summary>
    Private Const AltPressed As Integer = &H3

    ''' <summary>左右いずれかの Ctrl キーの押下を示すビットマスク。</summary>
    Private Const CtrlPressed As Integer = &HC

    ''' <summary>ホイール入力一件を換算するスクロール行数。</summary>
    Private Const WheelLinesPerNotch As Integer = 3

    ' INPUT_RECORD のオフセット: EventType @0、union @4。
    ' KEY_EVENT_RECORD: bKeyDown @4、wVirtualKeyCode @10、UnicodeChar @14、dwControlKeyState @16。
    ' MOUSE_EVENT_RECORD: dwMousePosition @4、dwButtonState @8、dwControlKeyState @12、dwEventFlags @16。
    ''' <summary>レコード種別のバイトオフセット。</summary>
    Private Const EventTypeOffset As Integer = 0

    ''' <summary>キーが押されたかどうかを示す値のバイトオフセット。</summary>
    Private Const KeyDownOffset As Integer = 4

    ''' <summary>仮想キーコードのバイトオフセット。</summary>
    Private Const VirtualKeyOffset As Integer = 10

    ''' <summary>キー入力の UTF-16 コード単位のバイトオフセット。</summary>
    Private Const UnicodeCharOffset As Integer = 14

    ''' <summary>キー入力の修飾キー状態のバイトオフセット。</summary>
    Private Const KeyControlStateOffset As Integer = 16

    ''' <summary>マウス座標のバイトオフセット。</summary>
    Private Const MousePositionOffset As Integer = 4

    ''' <summary>マウスボタン状態またはホイール値のバイトオフセット。</summary>
    Private Const MouseButtonStateOffset As Integer = 8
    Private Const MouseControlStateOffset As Integer = 12

    ''' <summary>マウスイベントのフラグのバイトオフセット。</summary>
    Private Const MouseEventFlagsOffset As Integer = 16

    ''' <summary>標準コンソール入力のハンドル。</summary>
    Private ReadOnly handle As IntPtr = GetStdHandle(StdInputHandle)

    ''' <summary>入力レコードをまとめて受け取る非管理バッファ。</summary>
    Private ReadOnly buffer As IntPtr = Marshal.AllocHGlobal(RecordSize * MaxRecords)

    ''' <summary>直前に確認した左ボタンの押下状態。</summary>
    Private leftDown As Boolean
    Private ReadOnly colorReply As New StringBuilder()
    Private Shared ReadOnly ColorPattern As New Regex("\A(?:\x1B\]|\x9D)(10|11);rgb:([0-9a-f]{1,4})/([0-9a-f]{1,4})/([0-9a-f]{1,4})(?:\x07|\x1B\\|\x9C)\z",
                                                       RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant)

    ''' <summary>読み取り待ちの入力イベントがあるかを返す。キーの押し離しやマウス移動も含む。</summary>
    Public Function HasPendingInput() As Boolean
        Dim count As UInteger
        Return GetNumberOfConsoleInputEvents(handle, count) AndAlso count > 0
    End Function

    ''' <summary>
    ''' 待機中の入力イベントを最大 MaxRecords 件読み、キー押下、ホイール、左ボタンの操作を通知する。
    ''' ホイールの通知値は行数で、負の値が上方向。マウス座標はコンソールバッファ上の位置。
    ''' </summary>
    ''' <param name="onKey">キー押下を受け取る処理。</param>
    ''' <param name="onWheel">符号付きのスクロール行数を受け取る処理。</param>
    ''' <param name="onMouse">左ボタン操作、コンソールバッファ座標、押下時に選択を拡張するかどうかを受け取る処理。</param>
    Public Sub Drain(onKey As Action(Of ConsoleKeyInfo), onWheel As Action(Of Integer),
                     onMouse As Action(Of MouseAction, Integer, Integer, Boolean),
                     onTerminalColor As Action(Of Boolean, Integer))
        ' まとめて読み取る INPUT_RECORD の数を取得する。読み取り中に新しいイベントが追加されても、次回の呼び出しで処理する。
        Dim count As Integer
        If Not ReadConsoleInput(handle, buffer, MaxRecords, count) Then
            Return
        End If

        ' 取得したレコードを順に処理する。キー押下は ConsoleKeyInfo に変換して通知する。マウスはホイールと左ボタン操作に分ける。
        For index = 0 To count - 1
            Dim record = IntPtr.Add(buffer, index * RecordSize)

            'INPUT_RECORD の EventType を調べ、キー押下なら ConsoleKeyInfo に変換して通知する。マウスならホイールと左ボタン操作に分ける。
            Dim eventType = Marshal.ReadInt16(record, EventTypeOffset) And &HFFFF
            If eventType = KeyEventType AndAlso Marshal.ReadInt32(record, KeyDownOffset) <> 0 Then
                Dim key = ToKeyInfo(record)
                If Not ReadColorReply(key, onTerminalColor, onKey) Then onKey(key)
            ElseIf eventType = MouseEventType Then
                DispatchMouse(record, onWheel, onMouse)
            End If
        Next
    End Sub

    Friend Function ReadColorReply(key As ConsoleKeyInfo, onColor As Action(Of Boolean, Integer),
                                   onKey As Action(Of ConsoleKeyInfo)) As Boolean
        ' 端末の応答は仮想キーを持たない文字イベントとして届く。
        If CInt(key.Key) <> 0 AndAlso CInt(key.Key) <> &HE7 Then Return False
        If colorReply.Length = 0 AndAlso key.KeyChar <> ChrW(27) AndAlso key.KeyChar <> ChrW(&H9D) Then Return False

        colorReply.Append(key.KeyChar)
        Dim reply = colorReply.ToString()
        Dim escape = ChrW(27)
        Dim foregroundPrefix = escape & "]10;rgb:"
        Dim backgroundPrefix = escape & "]11;rgb:"
        Dim header = If(reply(0) = ChrW(&H9D), escape & "]" & reply.Substring(1), reply)
        If foregroundPrefix.StartsWith(header, StringComparison.OrdinalIgnoreCase) OrElse
            backgroundPrefix.StartsWith(header, StringComparison.OrdinalIgnoreCase) Then Return True

        If header.StartsWith(foregroundPrefix, StringComparison.OrdinalIgnoreCase) OrElse
            header.StartsWith(backgroundPrefix, StringComparison.OrdinalIgnoreCase) Then
            Dim terminates = key.KeyChar = ChrW(7) OrElse key.KeyChar = ChrW(&H9C) OrElse reply.EndsWith(escape & "\", StringComparison.Ordinal)
            If Not terminates AndAlso reply.Length < 25 Then Return True

            Dim color = ParseColorReply(reply)
            colorReply.Clear()
            If color.HasValue Then onColor(color.Value.IsForeground, color.Value.Rgb)
        Else
            colorReply.Clear()
            For Each character In reply
                onKey(New ConsoleKeyInfo(character, CType(0, ConsoleKey), False, False, False))
            Next
        End If
        Return True
    End Function

    Friend Shared Function ParseColorReply(reply As String) As (IsForeground As Boolean, Rgb As Integer)?
        Dim parsed = ColorPattern.Match(reply)
        If Not parsed.Success Then Return Nothing

        Dim rgb = 0
        For index = 2 To 4
            Dim channel = parsed.Groups(index).Value
            Dim value = Integer.Parse(channel, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)
            Dim maximum = (1 << (channel.Length * 4)) - 1
            rgb = (rgb << 8) Or ((value * 255 + maximum \ 2) \ maximum)
        Next
        Return (parsed.Groups(1).Value = "10", rgb)
    End Function

    ''' <summary>マウスレコードをホイールまたは左ボタン操作の通知に変換する。</summary>
    Private Sub DispatchMouse(record As IntPtr, onWheel As Action(Of Integer),
                              onMouse As Action(Of MouseAction, Integer, Integer, Boolean))
        ' マウスイベントのフラグを調べ、ホイール回転ならスクロール行数を通知する。左ボタン操作なら押下、ドラッグ、離上のいずれかを通知する。
        Dim flags = Marshal.ReadInt32(record, MouseEventFlagsOffset)
        Dim buttons = Marshal.ReadInt32(record, MouseButtonStateOffset)

        If (flags And MouseWheeled) <> 0 Then
            ' ホイール量は ButtonState の上位ワードに符号付きで入る。正の値は手前から奥への回転(上方向)。
            Dim delta = buttons >> 16
            If delta <> 0 Then onWheel(-Math.Sign(delta) * WheelLinesPerNotch)
            Return
        End If

        ' 左ボタンの押下状態を調べ、前回の状態と比較して押下、ドラッグ、離上のいずれかを通知する。座標はコンソールバッファ上の位置。
        Dim pressed = (buttons And LeftButton) <> 0
        Dim position = Marshal.ReadInt32(record, MousePositionOffset)
        Dim x = position And &HFFFF
        Dim y = position >> 16

        ' 左ボタンの押下状態が変化した場合は Down または Up を通知し、押下中にマウスが移動した場合は Drag を通知する。
        If pressed AndAlso Not leftDown Then
            Dim extend = ExtendsMouseSelection(Marshal.ReadInt32(record, MouseControlStateOffset))
            onMouse(MouseAction.Down, x, y, extend)
        ElseIf pressed AndAlso (flags And MouseMoved) <> 0 Then
            onMouse(MouseAction.Drag, x, y, False)
        ElseIf Not pressed AndAlso leftDown Then
            onMouse(MouseAction.Up, x, y, False)
        End If
        leftDown = pressed
    End Sub

    ''' <summary>Windows Terminal が Shift＋クリックを端末の選択に使う場合も、Ctrl＋クリックで本文の選択を拡張できる。</summary>
    Friend Shared Function ExtendsMouseSelection(controlState As Integer) As Boolean
        Return (controlState And (ShiftPressed Or CtrlPressed)) <> 0
    End Function

    ''' <summary>仮想キー、文字、修飾キーの状態から ConsoleKeyInfo を作る。</summary>
    Private Shared Function ToKeyInfo(record As IntPtr) As ConsoleKeyInfo
        Dim state = Marshal.ReadInt32(record, KeyControlStateOffset)
        Dim keyChar = ChrW(Marshal.ReadInt16(record, UnicodeCharOffset) And &HFFFF)
        Dim virtualKey = Marshal.ReadInt16(record, VirtualKeyOffset) And &HFFFF

        ' 仮想キーが ConsoleKey に定義されていない場合は、文字コードを仮想キーとして扱う。制御文字は ConsoleKey に定義されている。
        Return New ConsoleKeyInfo(keyChar, CType(virtualKey, ConsoleKey),
                                  (state And ShiftPressed) <> 0,
                                  (state And AltPressed) <> 0,
                                  (state And CtrlPressed) <> 0)
    End Function

    ''' <summary>入力レコードに使用した非管理バッファを解放する。</summary>
    Public Sub Dispose() Implements IDisposable.Dispose
        Marshal.FreeHGlobal(buffer)
    End Sub

    ''' <summary>標準ハンドルの識別子に対応するハンドルを取得する。</summary>
    <DllImport("kernel32.dll")>
    Private Shared Function GetStdHandle(standardHandle As Integer) As IntPtr
    End Function

    ''' <summary>コンソール入力バッファで待機しているイベント数を取得する。</summary>
    <DllImport("kernel32.dll")>
    Private Shared Function GetNumberOfConsoleInputEvents(consoleInput As IntPtr, ByRef count As UInteger) As Boolean
    End Function

    ''' <summary>コンソール入力バッファから Unicode の入力レコードを読み取る。</summary>
    <DllImport("kernel32.dll", EntryPoint:="ReadConsoleInputW")>
    Private Shared Function ReadConsoleInput(consoleInput As IntPtr, buffer As IntPtr, length As Integer,
                                             ByRef read As Integer) As Boolean
    End Function

    ''' <summary>左ボタン操作の通知種別。</summary>
    Public Enum MouseAction
        ''' <summary>左ボタンの押下。座標は押下時の位置。</summary>
        Down
        ''' <summary>左ボタンの押下中のマウス移動。座標は移動後の位置。</summary>
        Drag
        ''' <summary>左ボタンの離上。座標は離上時の位置。</summary>
        Up
    End Enum

End Class
