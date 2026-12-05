Imports System.Runtime.InteropServices

''' <summary>Windows コンソールの入出力モードを一時的に変更し、破棄時に復元する。</summary>
Friend NotInheritable Class WindowsConsoleMode
    Implements IDisposable

    ''' <summary>標準入力ハンドルの識別子。</summary>
    Private Const StandardInput As Integer = -10

    ''' <summary>標準出力ハンドルの識別子。</summary>
    Private Const StandardOutput As Integer = -11

    ''' <summary>加工済み入力のモードフラグ。</summary>
    Private Const ProcessedInput As UInteger = &H1UI

    ''' <summary>行単位で入力を受け取るモードフラグ。</summary>
    Private Const LineInput As UInteger = &H2UI

    ''' <summary>入力を画面に反映するエコーモードのフラグ。</summary>
    Private Const EchoInput As UInteger = &H4UI

    ''' <summary>仮想端末入力のモードフラグ。</summary>
    Private Const VirtualTerminalInput As UInteger = &H200UI

    ''' <summary>加工済み出力のモードフラグ。</summary>
    Private Const ProcessedOutput As UInteger = &H1UI

    ''' <summary>仮想端末出力のモードフラグ。</summary>
    Private Const VirtualTerminalOutput As UInteger = &H4UI

    ''' <summary>マウスイベントを入力バッファに送るモードフラグ。</summary>
    Private Const EnableMouseInput As UInteger = &H10UI

    ''' <summary>コンソール標準のマウス選択を行う QuickEdit のフラグ。</summary>
    Private Const QuickEditMode As UInteger = &H40UI

    ''' <summary>QuickEdit の設定変更を適用するための拡張フラグ。</summary>
    Private Const ExtendedFlags As UInteger = &H80UI

    ''' <summary>モードを変更するコンソールハンドル。</summary>
    Private ReadOnly handle As IntPtr

    ''' <summary>復元に使う変更前のモード。</summary>
    Private ReadOnly originalMode As UInteger

    ''' <summary>コンソールモードの変更に成功した場合は True。</summary>
    Public ReadOnly Property Enabled As Boolean

    ''' <summary>現在のモードを読み取り、指定したフラグを有効化または無効化する。</summary>
    ''' <param name="standardHandle">標準入力または標準出力のハンドル識別子。</param>
    ''' <param name="enable">有効にするフラグのマスク。</param>
    ''' <param name="disable">無効にするフラグのマスク。</param>
    Private Sub New(standardHandle As Integer, enable As UInteger, disable As UInteger)
        handle = GetStdHandle(standardHandle)
        Dim currentMode As UInteger
        If GetConsoleMode(handle, currentMode) Then
            originalMode = currentMode
            Enabled = SetConsoleMode(handle, (currentMode Or enable) And Not disable)
        End If
    End Sub

    ''' <summary>キーとマウスのイベントを読み取れるよう標準入力のモードを設定する。</summary>
    Public Shared Function ForEditorInput() As WindowsConsoleMode
        ' EnableMouseInput を有効にすると、マウスホイールのスクロールが入力バッファに送られる。
        ' QuickEditMode を有効にすると、マウス選択がコンソールホストに処理され、スクロールやコピーができるが、入力バッファに送られない。
        ' ExtendedFlags を有効にすると、QuickEditMode の設定変更が有効になる。
        ' ProcessedInput を有効にすると、Ctrl+C が入力バッファに送られず、コンソールホストが中断する。
        ' LineInput を有効にすると、Enter が押されるまで入力が確定せず、Ctrl+S が入力バッファに送られない。
        ' EchoInput を有効にすると、入力文字が画面に反映される。
        ' VirtualTerminalInput を有効にすると、Ctrl+V で貼り付けた文字列が入力バッファに送られる。
        Return New WindowsConsoleMode(StandardInput, EnableMouseInput Or ExtendedFlags,
                                      ProcessedInput Or LineInput Or EchoInput Or VirtualTerminalInput Or QuickEditMode)
    End Function

    ''' <summary>標準出力で仮想端末制御シーケンスを使えるよう設定する。</summary>
    Public Shared Function ForVirtualTerminalOutput() As WindowsConsoleMode
        Return New WindowsConsoleMode(StandardOutput, ProcessedOutput Or VirtualTerminalOutput, 0UI)
    End Function

    Friend Shared Function ReadPalette() As (Palette As Integer(), Foreground As Integer, Background As Integer)
        Dim info As New ScreenBufferInfo With {.Size = CUInt(Marshal.SizeOf(GetType(ScreenBufferInfo)))}
        If Not GetConsoleScreenBufferInfoEx(GetStdHandle(StandardOutput), info) Then Return Nothing

        ' COLORREF は下位バイトから赤、緑、青の順。
        Dim palette(15) As Integer
        For index = 0 To palette.Length - 1
            Dim color = info.Colors(index)
            palette(index) = CInt(((color And &HFFUI) << 16) Or (color And &HFF00UI) Or ((color >> 16) And &HFFUI))
        Next
        Return (palette, info.Attributes And &HF, (info.Attributes >> 4) And &HF)
    End Function

    <StructLayout(LayoutKind.Sequential)>
    Private Structure ScreenBufferInfo
        Public Size As UInteger
        Public BufferSize As Integer
        Public CursorPosition As Integer
        Public Attributes As UShort
        Public WindowLeft As Short
        Public WindowTop As Short
        Public WindowRight As Short
        Public WindowBottom As Short
        Public MaximumWidth As Short
        Public MaximumHeight As Short
        Public PopupAttributes As UShort
        Public FullscreenSupported As Integer
        <MarshalAs(UnmanagedType.ByValArray, SizeConst:=16)>
        Public Colors As UInteger()
    End Structure

    <DllImport("kernel32.dll")>
    Private Shared Function GetConsoleScreenBufferInfoEx(output As IntPtr, ByRef info As ScreenBufferInfo) As Boolean
    End Function

    ''' <summary>モード変更に成功していた場合は変更前のモードに戻す。</summary>
    Public Sub Dispose() Implements IDisposable.Dispose
        If Enabled Then SetConsoleMode(handle, originalMode)
    End Sub

    ''' <summary>標準ハンドルの識別子に対応するハンドルを取得する。</summary>
    <DllImport("kernel32.dll")>
    Private Shared Function GetStdHandle(standardHandle As Integer) As IntPtr
    End Function

    ''' <summary>指定したコンソールハンドルの現在モードを取得する。</summary>
    <DllImport("kernel32.dll")>
    Private Shared Function GetConsoleMode(consoleHandle As IntPtr, ByRef mode As UInteger) As Boolean
    End Function

    ''' <summary>指定したコンソールハンドルにモードを設定する。</summary>
    <DllImport("kernel32.dll")>
    Private Shared Function SetConsoleMode(consoleHandle As IntPtr, mode As UInteger) As Boolean
    End Function

End Class
