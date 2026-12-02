Imports System.Configuration
Imports System.Globalization
Imports System.IO
Imports System.Text

''' <summary>文書の行データ、編集履歴、ファイル入出力を管理する。</summary>
Friend NotInheritable Class Document

    ''' <summary>Undo 履歴の既定の最大件数。App.config の UndoLimit で変更できる。</summary>
    Private Const FallbackUndoLimit As Integer = 1000

    ''' <summary>ファイルを読み込むときの 1 回あたりの読み取りサイズ（バイト）。</summary>
    Private Const ReadChunkSize As Integer = 64 * 1024

    ''' <summary>保存時のファイル書き込みバッファのサイズ（バイト）。</summary>
    Private Const WriteBufferSize As Integer = 64 * 1024

    ''' <summary>Undo 履歴の既定の最大件数を読み込む。</summary>
    Private Shared ReadOnly DefaultUndoLimit As Integer = LoadDefaultUndoLimit()

    ''' <summary>BOM（Byte Order Mark）付きのエンコーディングの一覧。</summary>
    Private Shared ReadOnly BomEncodings As Encoding() = {
        New UTF32Encoding(False, True, True),
        New UTF32Encoding(True, True, True),
        New UTF8Encoding(True, True),
        New UnicodeEncoding(False, True, True),
        New UnicodeEncoding(True, True, True)
    }

    ' 改行コードは全行で共有する（行ごとに配列を確保しない）。
    ''' <summary>CR 改行を表す共有バイト配列。</summary>
    Private Shared ReadOnly CrEnding As Byte() = {13}

    ''' <summary>LF 改行を表す共有バイト配列。</summary>
    Private Shared ReadOnly LfEnding As Byte() = {10}

    ''' <summary>CRLF 改行を表す共有バイト配列。</summary>
    Private Shared ReadOnly CrLfEnding As Byte() = {13, 10}

    ' 行末は本文と分けて保持し、既存の改行形式を行ごとに再現できるようにする。
    ''' <summary>文書の本文と行末コードを保持する行リスト。</summary>
    Private ReadOnly lines As New List(Of (Content As Byte(), Ending As Byte()))

    ''' <summary>現在のファイル文字コード。</summary>
    Private fileEncoding As Encoding

    ''' <summary>通常の保存時に書き出す BOM。</summary>
    Private preamble As Byte()

    ''' <summary>新しく挿入する改行コード。</summary>
    Private ReadOnly lineBreak As Byte()

    ''' <summary>現在のファイルパス。無題文書では Nothing。</summary>
    Private filePath As String

    ''' <summary>文書の現在のリビジョン番号。</summary>
    Private revision As Long

    ' Undo で現在位置が戻っても採番は戻さず、分岐後の編集に新しい番号を割り当てる。
    ''' <summary>最後に採番したリビジョン番号。</summary>
    Private lastRevision As Long

    ''' <summary>保存済みリビジョン番号。保存後に Undo で戻っても、保存済み状態は維持される。</summary>
    Private savedRevision As Long

    ' 末尾が最新。上限を超えると先頭（最も古い履歴）から捨てる。
    ''' <summary>取り消せる編集を古い順に保持する履歴。</summary>
    Private ReadOnly undoStack As New LinkedList(Of Edit)

    ''' <summary>取り消した編集を再適用する順序で保持する履歴。</summary>
    Private ReadOnly redoStack As New Stack(Of Edit)

    ''' <summary>開始済みで確定前の編集。</summary>
    Private pendingEdit As Edit

    ''' <summary>Undo 履歴に保持できる最大件数。</summary>
    Private maxUndoCount As Integer = DefaultUndoLimit

    ''' <summary>現在の保存先の絶対パス。無題文書では Nothing。</summary>
    Public ReadOnly Property Path As String
        Get
            Return filePath
        End Get
    End Property

    ''' <summary>現在のリビジョンが保存済みリビジョンと異なる場合に True を返す。</summary>
    Public ReadOnly Property Dirty As Boolean
        Get
            Return revision <> savedRevision
        End Get
    End Property

    ''' <summary>現在のファイル文字コードの Web 名を返す。</summary>
    Public ReadOnly Property EncodingName As String
        Get
            Return fileEncoding.WebName
        End Get
    End Property

    ''' <summary>末尾の空行を含む、文書の行数を返す。空文書は1行。</summary>
    Public ReadOnly Property Count As Integer
        Get
            Return lines.Count
        End Get
    End Property

    ''' <summary>指定行の本文を、行末コードを除く UTF-8 バイト列として参照する。</summary>
    ''' <param name="row">ゼロ始まりの行番号。</param>
    Default Public ReadOnly Property Item(row As Integer) As IReadOnlyList(Of Byte)
        Get
            ' 履歴やキャッシュと共有する配列を返すため、呼び出し元は内容を書き換えない。
            Return lines(row).Content
        End Get
    End Property

    ''' <summary>Undo 履歴の最大件数。超えた場合は最も古い履歴から捨てる。1 以上でなければならない。</summary>
    Public Property UndoLimit As Integer
        Get
            Return maxUndoCount
        End Get
        Set(value As Integer)
            If value < 1 Then Throw New ArgumentOutOfRangeException(NameOf(value))
            maxUndoCount = value
            TrimUndoHistory()
        End Set
    End Property

    ''' <summary>入力を読み込んで行リストを作り、以降の編集で挿入する改行形式を決める。</summary>
    ''' <param name="path">ファイルパス。無題文書では Nothing。</param>
    ''' <param name="source">BOM を除いた本文の入力ストリーム。</param>
    ''' <param name="filePreamble">通常の保存に使用する BOM のバイト列。</param>
    ''' <param name="encoding">入力と通常の保存に使う文字コード。</param>
    Private Sub New(path As String, source As Stream, filePreamble As Byte(), encoding As Encoding)
        ' 保存先の更新が成功してから、文書が保持する保存先と文字コードを更新する。
        filePath = path
        fileEncoding = encoding
        preamble = filePreamble
        ReadLines(source, encoding, New LineSplitter(lines))

        ' 最初の改行コードを行区切りに使う。改行が無ければ環境の改行コードを使う。
        lineBreak = If(lines.Count > 1, lines(0).Ending, Utf8Text.StrictUtf8.GetBytes(Environment.NewLine))
    End Sub

    ''' <summary>
    ''' ストリームを固定長のチャンクで読み、UTF-8 のバイト列にしてから行に分割する。
    ''' ファイル全体のバイト列を保持しないため、読み込み中のピークメモリを抑える。
    ''' </summary>
    Private Shared Sub ReadLines(source As Stream, encoding As Encoding, splitter As LineSplitter)
        Dim raw(ReadChunkSize - 1) As Byte
        Dim utf8Source = encoding.CodePage = Utf8Text.StrictUtf8.CodePage
        Dim decoder = encoding.GetDecoder()
        Dim encoder = Utf8Text.StrictUtf8.GetEncoder()
        Dim chars As Char() = Nothing
        Dim utf8Chunk As Byte() = Nothing

        ' UTF-8 以外の文字コードでは、チャンクごとに変換用のバッファを使い回す。
        If Not utf8Source Then
            chars = New Char(encoding.GetMaxCharCount(ReadChunkSize) - 1) {}
            utf8Chunk = New Byte(Utf8Text.StrictUtf8.GetMaxByteCount(chars.Length) - 1) {}
        End If

        ' 変換用バッファを使い回すため、チャンクごとに読み込んで行に分割する。
        While True
            ' 末尾の不完全な文字を残すため、チャンクの有効範囲を指定して読み込む。
            Dim read = source.Read(raw, 0, raw.Length)
            If read = 0 Then Exit While
            If utf8Source Then
                ' UTF-8 では、チャンクの末尾に不完全な文字があっても、行単位で UTF-8 として検証できる。
                splitter.Feed(raw, read)
            Else
                ' UTF-8 以外の文字コードでは、チャンクごとに変換用のバッファを使い回す。
                Dim charCount = decoder.GetChars(raw, 0, read, chars, 0, False)
                Dim byteCount = encoder.GetBytes(chars, 0, charCount, utf8Chunk, 0, False)
                splitter.Feed(utf8Chunk, byteCount)
            End If
        End While

        ' 末尾に残っている不完全な文字を変換する（UTF-8 の検証は行単位で行う）。
        If Not utf8Source Then
            Dim charCount = decoder.GetChars(raw, 0, 0, chars, 0, True)
            Dim byteCount = encoder.GetBytes(chars, 0, charCount, utf8Chunk, 0, True)
            splitter.Feed(utf8Chunk, byteCount)
        End If
        splitter.Finish()
    End Sub

    ''' <summary>指定行の本文を文字列に変換する。</summary>
    ''' <param name="row">ゼロ始まりの行番号。</param>
    ''' <returns>行末コードを含まない本文。</returns>
    Public Function GetDisplayText(row As Integer) As String
        Return Utf8Text.StrictUtf8.GetString(lines(row).Content)
    End Function

    ''' <summary>指定ファイルを開く。BOM がある場合は文字コードの判定に使う。</summary>
    ''' <param name="path">ファイルパス。Nothing を指定すると無題文書を開く。</param>
    ''' <param name="encoding">指定の文字コード。Nothing の場合は BOM を判定し、BOM がなければ UTF-8 を使う。</param>
    ''' <param name="allowNew">指定したファイルが存在しない場合に空の文書を開けるかどうか。</param>
    ''' <returns>読み込んだ文書、または新しい空文書。</returns>
    Public Shared Function Open(path As String,
                                Optional encoding As Encoding = Nothing,
                                Optional allowNew As Boolean = True) As Document
        ' 無題文書と BOM のない既存ファイルでは、保持する BOM を空にする。
        Dim noPreamble = Array.Empty(Of Byte)()
        If path Is Nothing Then
            Return New Document(Nothing, Stream.Null, noPreamble, Utf8Text.StrictUtf8)
        End If

        ' ファイルパスを絶対パスに変換する。相対パスのままでは、FileStream の FileShare.Read が効かない。
        path = IO.Path.GetFullPath(path)
        Dim input As FileStream
        Try
            input = New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan)
        Catch ex As FileNotFoundException When allowNew
            Dim newEncoding = If(encoding, Utf8Text.StrictUtf8)
            Return New Document(path, Stream.Null, newEncoding.GetPreamble(), newEncoding)
        End Try

        Using input
            Dim head = ReadHead(input)
            ' UTF-16LE と先頭2バイトを共有する UTF-32LE の BOM は先に照合する。
            For Each candidate In BomEncodings
                Dim signature = candidate.GetPreamble()

                ' BOM が一致した場合は、指定の文字コードと異なる場合に例外を投げる。
                If head.Take(signature.Length).SequenceEqual(signature) Then
                    If encoding IsNot Nothing AndAlso candidate.CodePage <> encoding.CodePage Then
                        Throw New InvalidDataException(
                            EditorResources.FormatText(EditorMessage.OpenBomMismatch, encoding.WebName, candidate.WebName))
                    End If

                    ' BOM が一致した場合は、指定の文字コードが Nothing でも、BOM の文字コードを使う。
                    input.Position = signature.Length
                    Return New Document(path, input, signature, If(encoding, candidate))
                End If
            Next

            ' BOM がない場合は、指定の文字コードを使う。指定がなければ UTF-8 を使う。
            input.Position = 0
            Return New Document(path, input, noPreamble, If(encoding, Utf8Text.StrictUtf8))
        End Using
    End Function

    ''' <summary>先頭の最大 4 バイトを読む。BOM の判定に使う。</summary>
    Private Shared Function ReadHead(stream As Stream) As Byte()
        Dim head(3) As Byte
        Dim count = 0
        While count < head.Length
            Dim read = stream.Read(head, count, head.Length - count)
            If read = 0 Then Exit While
            count += read
        End While
        Return head.Take(count).ToArray()
    End Function

    ''' <summary>指定位置に文字列を挿入する。</summary>
    ''' <param name="row">ゼロ始まりの行番号。</param>
    ''' <param name="column">行内の UTF-8 バイトオフセット。</param>
    ''' <param name="value">挿入する文字列。</param>
    ''' <returns>挿入した UTF-8 バイト数。</returns>
    Public Function Insert(row As Integer, column As Integer, value As String) As Integer
        Dim added = Utf8Text.StrictUtf8.GetBytes(value)
        Dim line = lines(row)
        ValidateOffset(line.Content, column)
        ReplaceLines(row, 1, {(ReplaceRange(line.Content, column, column, added), line.Ending)})
        Return added.Length
    End Function

    ''' <summary>指定位置で行を分割し、文書で使用する改行コードを挿入する。</summary>
    ''' <param name="row">ゼロ始まりの行番号。</param>
    ''' <param name="column">分割位置の UTF-8 バイトオフセット。</param>
    Public Sub Split(row As Integer, column As Integer)
        Dim line = lines(row)
        ValidateOffset(line.Content, column)
        ReplaceLines(row, 1, {
            (CopyRange(line.Content, 0, column), lineBreak),
            (CopyRange(line.Content, column, line.Content.Length - column), line.Ending)
        })
    End Sub

    ''' <summary>改行で分割済みのテキストを挿入する。</summary>
    ''' <param name="row">ゼロ始まりの行番号。</param>
    ''' <param name="offset">挿入位置の UTF-8 バイトオフセット。</param>
    ''' <param name="parts">改行を含まない UTF-8 バイト配列を1つ以上並べたもの。挿入後も配列を書き換えないこと。</param>
    ''' <returns>挿入範囲の直後の行番号とバイトオフセット。</returns>
    Public Function InsertLines(row As Integer, offset As Integer, parts As Byte()()) As (Row As Integer, ByteOffset As Integer)
        Dim line = lines(row)
        ValidateOffset(line.Content, offset)
        If parts.Length = 1 Then
            ReplaceLines(row, 1, {(ReplaceRange(line.Content, offset, offset, parts(0)), line.Ending)})
            Return (row, offset + parts(0).Length)
        End If

        Dim last = parts.Length - 1
        ' 貼り付け位置より前の本文は先頭行に、残りの本文と元の行末は末尾行に残す。
        Dim following(last) As (Content As Byte(), Ending As Byte())
        following(0) = (ReplaceRange(line.Content, offset, line.Content.Length, parts(0)), lineBreak)
        For index = 1 To last - 1
            ' 中間行の配列はコピーせずに保持するため、呼び出し元は貼り付け後に変更しない。
            following(index) = (parts(index), lineBreak)
        Next
        following(last) = (ReplaceRange(line.Content, 0, offset, parts(last)), line.Ending)
        ReplaceLines(row, 1, following)
        Return (row + last, parts(last).Length)
    End Function

    ''' <summary>指定行から開始位置を含み、終了位置を含まない範囲を削除する。</summary>
    ''' <param name="row">ゼロ始まりの行番号。</param>
    ''' <param name="start">削除開始位置の UTF-8 バイトオフセット。</param>
    ''' <param name="endIndex">削除終了位置の UTF-8 バイトオフセット。</param>
    Public Sub Remove(row As Integer, start As Integer, endIndex As Integer)
        Dim line = lines(row)
        ValidateOffset(line.Content, start)
        ValidateOffset(line.Content, endIndex)
        If endIndex < start Then Throw New ArgumentOutOfRangeException(NameOf(endIndex))
        ReplaceLines(row, 1, {(ReplaceRange(line.Content, start, endIndex, Array.Empty(Of Byte)()), line.Ending)})
    End Sub

    ''' <summary>指定行と次の行を結合し、次の行の行末コードを引き継ぐ。</summary>
    ''' <param name="row">結合する2行の先頭行番号。ゼロ始まり。</param>
    Public Sub Join(row As Integer)
        Dim nextLine = lines(row + 1)
        Dim content = lines(row).Content
        ReplaceLines(row, 2, {(ReplaceRange(content, content.Length, content.Length, nextLine.Content), nextLine.Ending)})
    End Sub

    ''' <summary>指定範囲を削除する。複数行にまたがる場合は、残った先頭行と末尾行の本文を結合する。</summary>
    ''' <param name="startRow">削除開始行。ゼロ始まり。</param>
    ''' <param name="startOffset">開始行内の UTF-8 バイトオフセット。</param>
    ''' <param name="endRow">削除終了行。ゼロ始まり。</param>
    ''' <param name="endOffset">終了行内の UTF-8 バイトオフセット。この位置は削除範囲に含まない。</param>
    Public Sub Remove(startRow As Integer, startOffset As Integer, endRow As Integer, endOffset As Integer)
        ' 削除範囲が1行の場合は、Remove(row, start, endIndex) を呼ぶ。
        If startRow = endRow Then
            Remove(startRow, startOffset, endOffset)
            Return
        End If
        If endRow < startRow Then Throw New ArgumentOutOfRangeException(NameOf(endRow))

        ' 複数行にまたがる削除では、先頭行の開始位置から末尾行の終了位置までを削除し、残った先頭行と末尾行の本文を結合する。
        Dim first = lines(startRow).Content
        Dim last = lines(endRow)
        ValidateOffset(first, startOffset)
        ValidateOffset(last.Content, endOffset)

        ' 末尾行の終了位置より後ろの本文を先頭行に結合する。
        Dim tail = CopyRange(last.Content, endOffset, last.Content.Length - endOffset)
        ReplaceLines(startRow, endRow - startRow + 1, {(ReplaceRange(first, startOffset, first.Length, tail), last.Ending)})
    End Sub

    ''' <summary>開始位置から終了位置の手前までを文字列として取得する。</summary>
    ''' <param name="startRow">取得開始行。ゼロ始まり。</param>
    ''' <param name="startOffset">開始行内の UTF-8 バイトオフセット。</param>
    ''' <param name="endRow">取得終了行。ゼロ始まり。</param>
    ''' <param name="endOffset">終了行内の UTF-8 バイトオフセット。この位置は取得範囲に含まない。</param>
    ''' <returns>行をまたぐ場合は元の改行コードを含む文字列。</returns>
    Public Function GetRangeText(startRow As Integer, startOffset As Integer, endRow As Integer, endOffset As Integer) As String
        Dim text As New StringBuilder()
        For row = startRow To endRow
            ' 開始行と終了行では、指定されたオフセットを使う。中間行は全文を取得する。
            Dim line = lines(row)
            Dim start = If(row = startRow, startOffset, 0)
            Dim finish = If(row = endRow, endOffset, line.Content.Length)

            ' 開始位置から終了位置の手前までを文字列として取得する。行をまたぐ場合は元の改行コードを含む。
            text.Append(Utf8Text.StrictUtf8.GetString(line.Content, start, finish - start))
            If row < endRow Then text.Append(Utf8Text.StrictUtf8.GetString(line.Ending))
        Next
        Return text.ToString()
    End Function

    ''' <summary>各行の重複しない一致を置換する。</summary>
    ''' <param name="source">大文字と小文字を区別して照合する検索語。</param>
    ''' <param name="replacement">置換後の文字列。空文字列を指定すると一致箇所を削除する。</param>
    ''' <returns>一致件数と、最初に変更した行番号とバイトオフセット。変更がなければ位置は Nothing。</returns>
    Public Function ReplaceAll(source As String, replacement As String) As (
        Count As Long, FirstChange As (Row As Integer, ByteOffset As Integer)?)
        Dim search As New Utf8Pattern(source)
        Dim added = Utf8Text.StrictUtf8.GetBytes(replacement)
        Dim unchanged = String.Equals(source, replacement, StringComparison.Ordinal)
        Dim updatedLines As New List(Of (Row As Integer, Content As Byte()))
        Dim firstChange As (Row As Integer, ByteOffset As Integer)? = Nothing
        Dim count As Long

        For row = 0 To lines.Count - 1
            ' 一致箇所がなければ置換せず、置換前後の文字列が同じ場合も置換しない。
            Dim content = lines(row).Content
            Dim ranges = search.FindMatches(content, allowOverlap:=False).ToArray()
            count += ranges.Length
            If ranges.Length = 0 OrElse unchanged Then Continue For

            ' 一致は重複しないため、置換前後のバイト数の差から出力サイズを確定できる。
            Dim sourceLength = ranges(0).End - ranges(0).Start
            Dim result(content.Length + ranges.Length * (added.Length - sourceLength) - 1) As Byte
            Dim readOffset = 0
            Dim writeOffset = 0
            For Each range In ranges
                ' 置換前の範囲の前までをコピーする。
                Dim prefixLength = range.Start - readOffset
                Buffer.BlockCopy(content, readOffset, result, writeOffset, prefixLength)

                ' 置換後の文字列をコピーする。
                writeOffset += prefixLength
                Buffer.BlockCopy(added, 0, result, writeOffset, added.Length)

                ' 置換後の文字列の長さを加算し、次の読み込み位置を更新する。
                writeOffset += added.Length
                readOffset = range.End
            Next
            Buffer.BlockCopy(content, readOffset, result, writeOffset, content.Length - readOffset)
            updatedLines.Add((row, result))
            If Not firstChange.HasValue Then firstChange = (row, ranges(0).Start)
        Next

        ' すべての置換結果を組み立ててから文書に反映する。
        For Each updated In updatedLines
            ReplaceLines(updated.Row, 1, {(updated.Content, lines(updated.Row).Ending)})
        Next
        Return (count, firstChange)
    End Function

    ''' <summary>一時ファイルに書き出した文書を指定先に保存し、成功後に保存済み状態を更新する。</summary>
    ''' <param name="path">保存先のファイルパス。</param>
    ''' <param name="encoding">保存先の文字コード。Nothing の場合は現在の文字コードと BOM を維持する。</param>
    Public Sub Save(path As String, Optional encoding As Encoding = Nothing)
        path = IO.Path.GetFullPath(path)
        Dim targetEncoding = If(encoding, fileEncoding)
        Dim targetPreamble = If(encoding Is Nothing, preamble, targetEncoding.GetPreamble())

        ' 元のファイルへ直接書き込まず、変換が完了した一時ファイルで差し替える。
        Dim temporaryPath = IO.Path.Combine(IO.Path.GetDirectoryName(path), $".zoppa-{Guid.NewGuid():N}.tmp")
        Dim stream As New FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read, WriteBufferSize)
        Try
            ' 一時ファイルに書き込む。
            Using activeStream As FileStream = stream
                ' BOM を書き込む。BOM がない場合は何も書き込まない。
                activeStream.Write(targetPreamble, 0, targetPreamble.Length)

                ' 文字コード変換を行いながら、行リストを順に書き込む。
                Dim encoder As New LineEncoder(activeStream, targetEncoding)
                For Each line In lines
                    encoder.Write(line.Content)
                    encoder.Write(line.Ending)
                Next
                encoder.Flush()
            End Using

            ' 既存のファイルがあれば置き換え、なければ一時ファイルを移動する。
            If File.Exists(path) Then
                File.Replace(temporaryPath, path, Nothing)
            Else
                File.Move(temporaryPath, path)
            End If
        Finally
            ' 一時ファイルが残っていれば削除する。File.Replace で置き換えた場合は削除されない。
            File.Delete(temporaryPath)
        End Try

        ' 保存先のパスと文字コードを更新する。保存後に Undo で戻れるよう、保存前後の入力を別の履歴にする。
        filePath = path
        fileEncoding = targetEncoding
        preamble = targetPreamble
        savedRevision = revision

        ' 保存時点に Undo で戻れるよう、保存前後の入力を別の履歴にする。
        BreakMerge()
    End Sub

    ''' <summary>編集を開始する。mergeable が True の編集は、直前の編集と同じ行への 1 行内変更であれば履歴に結合される。</summary>
    ''' <param name="cursor">編集前の行番号と UTF-8 バイトオフセット。</param>
    ''' <param name="mergeable">条件を満たす直前の編集と結合できる場合は True。</param>
    Public Sub BeginEdit(cursor As (Row As Integer, ByteOffset As Integer), Optional mergeable As Boolean = False)
        pendingEdit = New Edit With {.BeforeRevision = revision, .BeforeCursor = cursor, .Mergeable = mergeable}
    End Sub

    ''' <summary>編集中の変更を確定し、変更があれば Undo 履歴に記録する。</summary>
    ''' <param name="cursor">編集後の行番号と UTF-8 バイトオフセット。</param>
    ''' <returns>変更を確定した場合は True。</returns>
    Public Function EndEdit(cursor As (Row As Integer, ByteOffset As Integer)) As Boolean
        ' 編集中の変更がなければ、Undo 履歴に記録せずに終了する。
        Dim entry = pendingEdit
        pendingEdit = Nothing
        If entry.Changes.Count = 0 Then Return False

        ' 変更後のリビジョンとカーソル位置を記録し、Redo 履歴を消去する。
        entry.AfterRevision = revision
        entry.AfterCursor = cursor
        redoStack.Clear()

        ' 直前の編集と同じ行の 1 行内変更が連続している場合に、その履歴へ編集を結合する。
        If Not TryMergeIntoLast(entry) Then PushUndo(entry)
        Return True
    End Function

    ''' <summary>直前の編集を結合対象から外す。以降の編集は直前の編集と結合されず、別の履歴になる。</summary>
    Public Sub BreakMerge()
        If undoStack.Count > 0 Then undoStack.Last.Value.Mergeable = False
    End Sub

    ''' <summary>履歴の末尾に編集を追加し、保持件数の上限を適用する。</summary>
    Private Sub PushUndo(entry As Edit)
        undoStack.AddLast(entry)
        TrimUndoHistory()
    End Sub

    ''' <summary>上限を超えた Undo 履歴を古い順に取り除く。</summary>
    Private Sub TrimUndoHistory()
        While undoStack.Count > maxUndoCount
            undoStack.RemoveFirst()
        End While
    End Sub

    ''' <summary>設定から正の整数の Undo 上限を読み取る。設定が無効または取得できない場合は既定値を返す。</summary>
    Private Shared Function LoadDefaultUndoLimit() As Integer
        Try
            Dim configured As Integer
            If Integer.TryParse(ConfigurationManager.AppSettings("UndoLimit"), NumberStyles.Integer,
                                CultureInfo.InvariantCulture, configured) AndAlso configured >= 1 Then
                Return configured
            End If
        Catch ex As ConfigurationErrorsException
            ' 設定ファイルを読めない場合は既定値を使う。
        End Try
        Return FallbackUndoLimit
    End Function

    ''' <summary>
    ''' 直前の履歴と同じ行の 1 行内変更が連続している場合に、その履歴へ編集を結合する。
    ''' 結合後は、最初の編集前の行内容と最後の編集後の行内容だけを保持する。
    ''' </summary>
    Private Function TryMergeIntoLast(entry As Edit) As Boolean
        ' Undo 履歴が空、または直前の編集が結合対象でない場合は結合できない。
        If Not entry.Mergeable OrElse undoStack.Count = 0 Then Return False

        ' 直前の編集が結合対象でない場合は結合できない。
        Dim previous = undoStack.Last.Value
        If Not previous.Mergeable OrElse previous.AfterRevision <> entry.BeforeRevision Then Return False
        If previous.Changes.Count <> 1 OrElse entry.Changes.Count <> 1 Then Return False

        ' 直前の編集と同じ行の 1 行内変更でなければ結合できない。
        Dim first = previous.Changes(0)
        Dim last = entry.Changes(0)
        If first.Row <> last.Row OrElse
            first.Before.Length <> 1 OrElse first.After.Length <> 1 OrElse
            last.Before.Length <> 1 OrElse last.After.Length <> 1 Then
            Return False
        End If

        ' 直前の編集と同じ行の 1 行内変更が連続している場合に、その履歴へ編集を結合する。
        previous.Changes(0) = New LineChange With {
            .Row = first.Row, .Before = first.Before, .After = last.After
        }

        ' 直前の編集の編集後リビジョンとカーソル位置を更新する。
        previous.AfterRevision = entry.AfterRevision
        previous.AfterCursor = entry.AfterCursor
        Return True
    End Function

    ''' <summary>直前の編集を取り消す。</summary>
    ''' <returns>編集前の行番号と UTF-8 バイトオフセット。取り消せる編集がなければ Nothing。</returns>
    Public Function Undo() As (Row As Integer, ByteOffset As Integer)?
        If undoStack.Count = 0 Then Return Nothing

        ' 直前の編集を取り消す。Redo 履歴に記録する。
        Dim entry = undoStack.Last.Value
        undoStack.RemoveLast()

        ' 複数の行変更を逆順に戻し、記録時の行番号が指す位置を復元する。
        For index = entry.Changes.Count - 1 To 0 Step -1
            Dim change = entry.Changes(index)
            ApplyLines(change.Row, change.After.Length, change.Before)
        Next

        ' 取り消した編集のリビジョンとカーソル位置を復元する。
        revision = entry.BeforeRevision
        redoStack.Push(entry)
        Return entry.BeforeCursor
    End Function

    ''' <summary>取り消した直前の編集を再適用する。</summary>
    ''' <returns>編集後の行番号と UTF-8 バイトオフセット。やり直せる編集がなければ Nothing。</returns>
    Public Function Redo() As (Row As Integer, ByteOffset As Integer)?
        If redoStack.Count = 0 Then Return Nothing

        ' 取り消した直前の編集を再適用する。Undo 履歴に記録する。
        Dim entry = redoStack.Pop()
        For Each change In entry.Changes
            ApplyLines(change.Row, change.Before.Length, change.After)
        Next

        ' 取り消した編集のリビジョンとカーソル位置を復元する。
        revision = entry.AfterRevision
        PushUndo(entry)

        Return entry.AfterCursor
    End Function

    ''' <summary>行を置換して新しいリビジョンを採番する。編集中は変更を記録し、編集の開始前なら既存の履歴を消去する。</summary>
    Private Sub ReplaceLines(row As Integer, count As Integer, replacement As (Content As Byte(), Ending As Byte())())
        ' 変更後のリビジョンとカーソル位置を記録し、Redo 履歴を消去する。
        If pendingEdit IsNot Nothing Then
            ' Edits replace the byte arrays, so history can reuse the original line data.
            pendingEdit.Changes.Add(New LineChange With {
                .Row = row, .Before = lines.GetRange(row, count).ToArray(), .After = replacement
            })
        Else
            ' 変更前のリビジョンとカーソル位置を記録し、Redo 履歴を消去する。
            undoStack.Clear()
            redoStack.Clear()
        End If

        ' 行を置換する。
        ApplyLines(row, count, replacement)

        ' リビジョンを更新する。
        lastRevision += 1
        revision = lastRevision
    End Sub

    ''' <summary>指定位置からの行を置換する。履歴の記録やリビジョンの更新は呼び出し元が行う。</summary>
    Private Sub ApplyLines(row As Integer, count As Integer, replacement As (Content As Byte(), Ending As Byte())())
        If count = 1 AndAlso replacement.Length = 1 Then
            ' 1 行の置換は、配列をコピーせずに参照を差し替える。
            lines(row) = replacement(0)
        Else
            ' 複数行の置換は、配列をコピーせずに参照を差し替える。
            lines.RemoveRange(row, count)
            lines.InsertRange(row, replacement)
        End If
    End Sub

    ''' <summary>指定したバイト範囲を独立した配列として取り出す。</summary>
    Private Shared Function CopyRange(bytes As Byte(), start As Integer, count As Integer) As Byte()
        If count = 0 Then Return Array.Empty(Of Byte)()
        Dim result(count - 1) As Byte
        Buffer.BlockCopy(bytes, start, result, 0, count)
        Return result
    End Function

    ''' <summary>オフセットが配列内の UTF-8 コードポイントの先頭、または配列の末尾であることを確認する。</summary>
    Private Shared Sub ValidateOffset(bytes As Byte(), offset As Integer)
        ' 行末は有効な位置。行内では UTF-8 の継続バイトの途中で切らない。
        If offset < 0 OrElse offset > bytes.Length OrElse
            (offset < bytes.Length AndAlso (bytes(offset) And &HC0) = &H80) Then
            Throw New ArgumentOutOfRangeException(NameOf(offset))
        End If
    End Sub

    ''' <summary>開始位置を含み終了位置を含まない範囲を置換した新しい配列を返す。</summary>
    Private Shared Function ReplaceRange(bytes As Byte(), start As Integer, endIndex As Integer, added As Byte()) As Byte()
        Dim result(bytes.Length - (endIndex - start) + added.Length - 1) As Byte
        Buffer.BlockCopy(bytes, 0, result, 0, start)
        Buffer.BlockCopy(added, 0, result, start, added.Length)
        Buffer.BlockCopy(bytes, endIndex, result, start + added.Length, bytes.Length - endIndex)
        Return result
    End Function

    ''' <summary>ファイル操作のエラーとして呼び出し元で処理する例外かを判定する。</summary>
    ''' <param name="ex">判定する例外。</param>
    ''' <returns>ファイル操作のエラーとして扱う場合は True。</returns>
    Public Shared Function IsFileError(ex As Exception) As Boolean
        Return TypeOf ex Is IOException OrElse TypeOf ex Is InvalidDataException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
            TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
    End Function

    ''' <summary>連続する行の置換1件について、開始行と変更前後の行データを保持する。</summary>
    Private Structure LineChange
        ''' <summary>置換を開始するゼロ始まりの行番号。</summary>
        Public Row As Integer
        ''' <summary>置換前の行データ。</summary>
        Public Before As (Content As Byte(), Ending As Byte())()
        ''' <summary>置換後の行データ。</summary>
        Public After As (Content As Byte(), Ending As Byte())()
    End Structure

    ''' <summary>一度の編集操作に属する行変更と、前後のカーソル位置およびリビジョンを保持する。</summary>
    Private NotInheritable Class Edit
        ''' <summary>操作内で発生した行変更を記録順に保持する。</summary>
        Public ReadOnly Changes As New List(Of LineChange)
        ''' <summary>前後の編集と結合できるかどうかを表す。</summary>
        Public Mergeable As Boolean
        ''' <summary>編集前のリビジョン番号。</summary>
        Public BeforeRevision As Long
        ''' <summary>編集後のリビジョン番号。</summary>
        Public AfterRevision As Long
        ''' <summary>編集前のカーソル位置。行番号と行内の UTF-8 バイトオフセット。</summary>
        Public BeforeCursor As (Row As Integer, ByteOffset As Integer)
        ''' <summary>編集後のカーソル位置。行番号と行内の UTF-8 バイトオフセット。</summary>
        Public AfterCursor As (Row As Integer, ByteOffset As Integer)
    End Class

    ''' <summary>
    ''' UTF-8 のバイト列をチャンクごとに受け取り、改行で行に分割して lines へ追加する。
    ''' CR が次のチャンクの先頭にある LF と対になる場合に備え、チャンク末尾の CR は次の入力まで保留する。
    ''' </summary>
    Private NotInheritable Class LineSplitter
        ''' <summary>改行コードを持たない行の本文を保持する作業バッファ。</summary>
        Private ReadOnly lines As List(Of (Content As Byte(), Ending As Byte()))

        ''' <summary>チャンクの有効範囲を走査し、改行が確定した行を出力する。</summary>
        Private ReadOnly pendingBytes As New MemoryStream()

        ''' <summary>チャンク末尾の CR を次の入力まで保留するかどうかを表す。</summary>
        Private deferredCr As Boolean

        ''' <summary>分割した行を書き込む先のリストを受け取る。</summary>
        Public Sub New(lines As List(Of (Content As Byte(), Ending As Byte())))
            Me.lines = lines
        End Sub

        ''' <summary>チャンクの有効範囲を走査し、改行が確定した行を出力する。</summary>
        Public Sub Feed(buffer As Byte(), count As Integer)
            ' チャンクの先頭に保留中の CR がある場合、LF との組み合わせを確認する。
            Dim start = 0
            If deferredCr AndAlso count > 0 Then
                deferredCr = False
                If buffer(0) = 10 Then
                    Emit(CrLfEnding)
                    start = 1
                Else
                    Emit(CrEnding)
                End If
            End If

            ' チャンクの有効範囲を走査し、改行が確定した行を出力する。
            Dim lineStart = start
            Dim index = start
            While index < count
                Dim current = buffer(index)
                If current = 10 Then
                    ' LF 改行が確定したので、行末コードを含めて1行として出力する。
                    AppendPartial(buffer, lineStart, index - lineStart)
                    Emit(LfEnding)
                    index += 1
                    lineStart = index
                ElseIf current = 13 Then
                    ' CR 改行が確定したので、行末コードを含めて1行として出力する。
                    AppendPartial(buffer, lineStart, index - lineStart)
                    index += 1

                    ' CR の直後に LF があるかどうかを確認する。チャンク末尾の CR は次の入力まで保留する。
                    If index < count Then
                        If buffer(index) = 10 Then
                            Emit(CrLfEnding)
                            index += 1
                        Else
                            Emit(CrEnding)
                        End If
                    Else
                        deferredCr = True
                    End If
                    lineStart = index
                Else
                    index += 1
                End If
            End While
            AppendPartial(buffer, lineStart, count - lineStart)
        End Sub

        ''' <summary>保留中の CR を処理し、行末コードを持たない最終行を追加する。</summary>
        Public Sub Finish()
            If deferredCr Then
                deferredCr = False
                Emit(CrEnding)
            End If
            ' 空文書や改行で終わる文書にも、行末コードを持たない最終行を置く。
            lines.Add((TakeContent(), Array.Empty(Of Byte)()))
        End Sub

        ''' <summary>チャンク内の本文を、行末が確定するまで作業バッファに蓄積する。</summary>
        Private Sub AppendPartial(buffer As Byte(), offset As Integer, length As Integer)
            If length > 0 Then pendingBytes.Write(buffer, offset, length)
        End Sub

        ''' <summary>蓄積した本文と確定した行末コードを1行として追加する。</summary>
        Private Sub Emit(ending As Byte())
            lines.Add((TakeContent(), ending))
        End Sub

        ''' <summary>蓄積した本文を厳格な UTF-8 として検証し、次の行のために作業バッファを空にする。</summary>
        Private Function TakeContent() As Byte()
            If pendingBytes.Length = 0 Then Return Array.Empty(Of Byte)()
            Dim content = pendingBytes.ToArray()
            pendingBytes.SetLength(0)
            ' 行の内容は改行（ASCII）で切られているので、行単位で UTF-8 として検証できる。不正なら例外。
            Utf8Text.StrictUtf8.GetCharCount(content)
            Return content
        End Function
    End Class

    ''' <summary>
    ''' UTF-8 のバイト列を保存先の文字コードへ変換して書き出す。
    ''' エンコーダと変換用バッファを保存中ずっと使い回すため、行ごとに配列を確保しない。
    ''' </summary>
    Private NotInheritable Class LineEncoder
        ''' <summary>変換後のバイト列を書き込むストリーム。</summary>
        Private ReadOnly output As Stream
        ''' <summary>保存先の文字コード。変換用バッファの必要サイズを求める際にも使う。</summary>
        Private ReadOnly targetEncoding As Encoding
        ''' <summary>UTF-8 以外の保存で、書き込みをまたいで変換状態を保持するエンコーダ。</summary>
        Private ReadOnly encoder As Encoder
        ''' <summary>内部表現と出力がともに UTF-8 の場合は、変換せずに書き出す。</summary>
        Private ReadOnly passThrough As Boolean
        ''' <summary>UTF-8 を文字に戻すときに再利用するバッファ。</summary>
        Private charBuffer As Char() = Array.Empty(Of Char)()
        ''' <summary>保存先の文字コードで符号化したバイトを保持する作業バッファ。</summary>
        Private byteBuffer As Byte() = Array.Empty(Of Byte)()

        ''' <summary>保存先を受け取り、UTF-8 以外の出力に使うエンコーダを準備する。</summary>
        Public Sub New(output As Stream, targetEncoding As Encoding)
            ' 呼び出し元から保存先ストリームと文字コードを受け取る。
            Me.output = output
            Me.targetEncoding = targetEncoding

            ' コードページで比較するため、BOM 付き UTF-8 でも本文は直接書き出せる。
            passThrough = targetEncoding.CodePage = Utf8Text.StrictUtf8.CodePage
            ' 変換が必要な場合だけ、書き込み間で状態を共有するエンコーダを作る。
            If Not passThrough Then encoder = targetEncoding.GetEncoder()
        End Sub

        ''' <summary>本文または行末の UTF-8 バイト列を保存先の文字コードで書き出す。</summary>
        Public Sub Write(utf8 As Byte())
            ' 空の本文や行末は出力するバイトがないため省略する。
            If utf8.Length = 0 Then Return
            If passThrough Then
                output.Write(utf8, 0, utf8.Length)
                Return
            End If

            ' UTF-8 バイト列を文字にデコードする。
            Dim charCount = Utf8Text.StrictUtf8.GetCharCount(utf8)
            If charBuffer.Length < charCount Then charBuffer = New Char(charCount - 1) {}
            Dim decoded = Utf8Text.StrictUtf8.GetChars(utf8, 0, utf8.Length, charBuffer, 0)

            ' 文字列を保存先の文字コードにエンコードして書き出す。
            Dim maxBytes = targetEncoding.GetMaxByteCount(decoded)
            If byteBuffer.Length < maxBytes Then byteBuffer = New Byte(maxBytes - 1) {}

            ' エンコーダは、前回の呼び出しで文字列の途中で切った場合に、次回の呼び出しで残りを正しくエンコードするために状態を保持する。
            Dim written = encoder.GetBytes(charBuffer, 0, decoded, byteBuffer, 0, False)
            output.Write(byteBuffer, 0, written)
        End Sub

        ''' <summary>エンコーダに残っている状態を書き出す。</summary>
        Public Sub Flush()
            ' UTF-8 の直接出力には、確定させる変換状態がない。
            If passThrough Then Return

            ' 本文が空でも、エンコーダの終了処理に備えて出力領域を確保する。
            Dim maxBytes = targetEncoding.GetMaxByteCount(1)
            If byteBuffer.Length < maxBytes Then byteBuffer = New Byte(maxBytes - 1) {}

            ' 追加入力なしで変換を確定し、エンコーダに残ったバイトを書き出す。
            Dim written = encoder.GetBytes(Array.Empty(Of Char)(), 0, 0, byteBuffer, 0, True)
            output.Write(byteBuffer, 0, written)
        End Sub
    End Class

End Class
