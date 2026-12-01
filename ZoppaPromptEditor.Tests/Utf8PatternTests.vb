Imports System.Text
Imports Xunit

Public Class Utf8PatternTests
    <Fact>
    Public Sub MatchesByteOffsetsOnArraysAndReadOnlyLists()
        VerifyMatches("", "日")
        VerifyMatches("日", "")
        VerifyMatches("a", "b")
        VerifyMatches("aaaab", "aab")
        VerifyMatches("aaaaa", "aa")
        VerifyMatches("abababab", "abab")
        VerifyMatches("日本語日本語", "語日")
        VerifyMatches("😀😀😀", "😀😀")

        Dim random As New Random(1234)
        Dim alphabet = {"a", "b", "日", "語", "😀"}
        For sample = 1 To 200
            Dim line = RandomText(random, alphabet, random.Next(1, 40))
            Dim query = RandomText(random, alphabet, random.Next(1, 7))
            VerifyMatches(line, query)
        Next
    End Sub

    Private Shared Sub VerifyMatches(line As String, query As String)
        Dim bytes = Encoding.UTF8.GetBytes(line)
        Dim matcher As New Utf8Pattern(query)
        For Each allowOverlap In {True, False}
            Dim expected As New List(Of (Start As Integer, [End] As Integer))
            If query.Length > 0 Then
                Dim position = 0
                Dim queryLength = Encoding.UTF8.GetByteCount(query)
                While position < line.Length
                    Dim match = line.IndexOf(query, position, StringComparison.Ordinal)
                    If match < 0 Then Exit While
                    Dim offset = Encoding.UTF8.GetByteCount(line.Substring(0, match))
                    expected.Add((offset, offset + queryLength))
                    position = match + If(allowOverlap, 1, query.Length)
                End While
            End If

            Assert.Equal(Of (Integer, Integer))(expected, matcher.FindMatches(bytes, allowOverlap))
            Assert.Equal(Of (Integer, Integer))(expected, matcher.FindMatches(Array.AsReadOnly(bytes), allowOverlap))
        Next
    End Sub

    Private Shared Function RandomText(random As Random, alphabet As String(), length As Integer) As String
        Return String.Concat(Enumerable.Range(0, length).Select(Function(index) alphabet(random.Next(alphabet.Length))))
    End Function
End Class
