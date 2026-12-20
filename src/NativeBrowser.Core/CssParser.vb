Option Strict Off
Option Explicit On
Option Infer On

Imports System.Collections.Generic
Imports System.Text
Imports System.Text.RegularExpressions

Namespace NativeBrowser.Core

    Public NotInheritable Class CssDeclaration
        Public Name As String
        Public Value As String
        Public Important As Boolean
    End Class

    Public NotInheritable Class AttrSelector
        Public Name As String
        Public Op As String      ' "" (exists), "=", "~=", "|=", "^=", "$=", "*="
        Public Value As String
        Public IgnoreCase As Boolean
    End Class

    Public NotInheritable Class CompoundSelector
        Public Tag As String
        Public Id As String
        Public Classes As New List(Of String)()
        Public Attrs As New List(Of AttrSelector)()
        Public Pseudos As New List(Of String)()
        Public Nots As New List(Of CompoundSelector)()
        Public NeverMatches As Boolean
    End Class

    Public NotInheritable Class ComplexSelector
        Public Compounds As New List(Of CompoundSelector)()
        ''' <summary>Combinators(i) joins Compounds(i-1) and Compounds(i): " ", ">", "+" or "~".</summary>
        Public Combinators As New List(Of Char)()
        Public Specificity As Integer
    End Class

    Public NotInheritable Class CssRule
        Public Selectors As New List(Of ComplexSelector)()
        Public Declarations As New List(Of CssDeclaration)()
        Public Order As Integer
    End Class

    Public NotInheritable Class CssStylesheet
        Public Rules As New List(Of CssRule)()
        Public HasMedia As Boolean
    End Class

    ''' <summary>CSS tokenizer/parser: rules, @media (width queries), selectors, declarations.</summary>
    Public NotInheritable Class CssParser

        Private Sub New()
        End Sub

        Private Shared ReadOnly UrlRe As New Regex("url\(\s*(['""]?)(.*?)\1\s*\)", RegexOptions.IgnoreCase Or RegexOptions.Compiled)

        Public Shared Function Parse(css As String, Optional baseUrl As Uri = Nothing) As CssStylesheet
            Dim sheet As New CssStylesheet()
            If String.IsNullOrEmpty(css) Then Return sheet
            Dim counter As Integer = 0
            ParseInto(StripComments(css), sheet, baseUrl, counter)
            Return sheet
        End Function

        Private Shared Function StripComments(css As String) As String
            If css.IndexOf("/*", StringComparison.Ordinal) < 0 Then Return css
            Dim sb As New StringBuilder(css.Length)
            Dim i As Integer = 0
            While i < css.Length
                If i + 1 < css.Length AndAlso css(i) = "/"c AndAlso css(i + 1) = "*"c Then
                    Dim e As Integer = css.IndexOf("*/", i + 2, StringComparison.Ordinal)
                    If e < 0 Then Exit While
                    i = e + 2
                Else
                    sb.Append(css(i))
                    i += 1
                End If
            End While
            Return sb.ToString()
        End Function

        Private Shared Function FindBlockEnd(css As String, openIdx As Integer) As Integer
            Dim depth As Integer = 0
            Dim quote As Char = ChrW(0)
            Dim i As Integer = openIdx
            While i < css.Length
                Dim c As Char = css(i)
                If quote <> ChrW(0) Then
                    If c = "\"c Then
                        i += 1
                    ElseIf c = quote Then
                        quote = ChrW(0)
                    End If
                ElseIf c = """"c OrElse c = "'"c Then
                    quote = c
                ElseIf c = "{"c Then
                    depth += 1
                ElseIf c = "}"c Then
                    depth -= 1
                    If depth = 0 Then Return i
                End If
                i += 1
            End While
            Return css.Length
        End Function

        Private Shared Sub ParseInto(css As String, sheet As CssStylesheet, baseUrl As Uri, ByRef counter As Integer)
            Dim i As Integer = 0
            Dim n As Integer = css.Length
            While i < n
                While i < n AndAlso Char.IsWhiteSpace(css(i))
                    i += 1
                End While
                If i >= n Then Exit While

                If css(i) = "@"c Then
                    Dim j As Integer = i + 1
                    While j < n AndAlso (Char.IsLetter(css(j)) OrElse css(j) = "-"c)
                        j += 1
                    End While
                    Dim name As String = css.Substring(i + 1, j - i - 1).ToLowerInvariant()
                    Dim k As Integer = j
                    While k < n AndAlso css(k) <> "{"c AndAlso css(k) <> ";"c
                        k += 1
                    End While
                    If k >= n Then Exit While
                    Dim prelude As String = css.Substring(j, k - j).Trim()
                    If css(k) = ";"c Then
                        i = k + 1
                        Continue While
                    End If
                    Dim close As Integer = FindBlockEnd(css, k)
                    Dim inner As String = css.Substring(k + 1, Math.Max(0, close - k - 1))
                    If name = "media" Then
                        sheet.HasMedia = True
                        If MediaMatches(prelude) Then ParseInto(inner, sheet, baseUrl, counter)
                    ElseIf name = "supports" Then
                        ParseInto(inner, sheet, baseUrl, counter)
                    End If
                    i = close + 1
                    Continue While
                End If

                Dim b As Integer = css.IndexOf("{"c, i)
                If b < 0 Then Exit While
                Dim selText As String = css.Substring(i, b - i).Trim()
                Dim e As Integer = FindBlockEnd(css, b)
                Dim body As String = css.Substring(b + 1, Math.Max(0, e - b - 1))
                i = e + 1

                Dim rule As New CssRule()
                rule.Selectors = ParseSelectorList(selText)
                rule.Declarations = ParseDeclarations(body, baseUrl)
                counter += 1
                rule.Order = counter
                If rule.Selectors.Count > 0 AndAlso rule.Declarations.Count > 0 Then sheet.Rules.Add(rule)
            End While
        End Sub

        ' ------------------------------------------------------------ @media

        Private Shared Function MediaMatches(prelude As String) As Boolean
            Dim q As String = prelude.Trim().ToLowerInvariant()
            If q.Length = 0 Then Return True
            For Each alt As String In q.Split(","c)
                If AltMatches(alt.Trim()) Then Return True
            Next
            Return False
        End Function

        Private Shared Function MediaPx(v As String) As Single
            Dim px As Single
            If CssValues.TryLength(v, 16, -1, px) Then Return px
            Return 0
        End Function

        Private Shared Function AltMatches(alt As String) As Boolean
            If alt.StartsWith("not ", StringComparison.Ordinal) Then Return Not AltMatches(alt.Substring(4).Trim())
            Dim parts As String() = alt.Replace(" and ", "&").Split("&"c)
            For Each raw As String In parts
                Dim p As String = raw.Trim()
                If p.StartsWith("only ", StringComparison.Ordinal) Then p = p.Substring(5).Trim()
                If p = "" OrElse p = "screen" OrElse p = "all" Then Continue For
                If p = "print" OrElse p = "speech" Then Return False
                If p.StartsWith("(", StringComparison.Ordinal) Then
                    Dim inner As String = p.Trim("("c, ")"c)
                    Dim ci As Integer = inner.IndexOf(":"c)
                    If ci > 0 Then
                        Dim feature As String = inner.Substring(0, ci).Trim()
                        Dim val As String = inner.Substring(ci + 1).Trim()
                        Select Case feature
                            Case "min-width"
                                If CssValues.ViewportWidth < MediaPx(val) Then Return False
                            Case "max-width"
                                If CssValues.ViewportWidth > MediaPx(val) Then Return False
                            Case "width"
                                If CssValues.ViewportWidth <> MediaPx(val) Then Return False
                            Case "min-height"
                                If CssValues.ViewportHeight < MediaPx(val) Then Return False
                            Case "max-height"
                                If CssValues.ViewportHeight > MediaPx(val) Then Return False
                            Case "height"
                                If CssValues.ViewportHeight <> MediaPx(val) Then Return False
                            Case "orientation"
                                Dim orientation As String = If(CssValues.ViewportWidth > CssValues.ViewportHeight, "landscape", "portrait")
                                If val <> orientation Then Return False
                            Case "prefers-color-scheme"
                                If val <> "light" Then Return False
                            Case "prefers-reduced-motion"
                                If val <> "no-preference" Then Return False
                            Case "hover", "any-hover"
                                If val <> "hover" Then Return False
                            Case "pointer", "any-pointer"
                                If val <> "fine" Then Return False
                            Case Else
                                Return False
                        End Select
                    Else
                        Dim range As Match = Regex.Match(inner, "^(width|height)\s*(<=|>=|<|>|=)\s*(.+)$")
                        If Not range.Success Then Return False
                        Dim actual As Single = If(range.Groups(1).Value = "width", CssValues.ViewportWidth, CssValues.ViewportHeight)
                        Dim limit As Single = MediaPx(range.Groups(3).Value)
                        Select Case range.Groups(2).Value
                            Case "<" : If actual >= limit Then Return False
                            Case "<=" : If actual > limit Then Return False
                            Case ">" : If actual <= limit Then Return False
                            Case ">=" : If actual < limit Then Return False
                            Case "=" : If actual <> limit Then Return False
                        End Select
                    End If
                Else
                    Return False
                End If
            Next
            Return True
        End Function

        ' ------------------------------------------------------------ declarations

        ''' <summary>Splits on a separator that is outside (), [] and quotes.</summary>
        Public Shared Function SplitTopLevel(text As String, sep As Char) As List(Of String)
            Dim res As New List(Of String)()
            Dim depth As Integer = 0
            Dim quote As Char = ChrW(0)
            Dim start As Integer = 0
            Dim i As Integer = 0
            While i < text.Length
                Dim c As Char = text(i)
                If quote <> ChrW(0) Then
                    If c = "\"c Then
                        i += 1
                    ElseIf c = quote Then
                        quote = ChrW(0)
                    End If
                ElseIf c = """"c OrElse c = "'"c Then
                    quote = c
                ElseIf c = "("c OrElse c = "["c Then
                    depth += 1
                ElseIf c = ")"c OrElse c = "]"c Then
                    depth -= 1
                ElseIf c = sep AndAlso depth <= 0 Then
                    res.Add(text.Substring(start, i - start))
                    start = i + 1
                End If
                i += 1
            End While
            If start <= text.Length Then res.Add(text.Substring(start))
            Return res
        End Function

        ''' <summary>Splits on whitespace that is outside parentheses and quotes.</summary>
        Public Shared Function SplitWhitespace(text As String) As List(Of String)
            Dim res As New List(Of String)()
            Dim sb As New StringBuilder()
            Dim depth As Integer = 0
            Dim quote As Char = ChrW(0)
            For Each c As Char In text
                If quote <> ChrW(0) Then
                    sb.Append(c)
                    If c = quote Then quote = ChrW(0)
                ElseIf c = """"c OrElse c = "'"c Then
                    quote = c
                    sb.Append(c)
                ElseIf c = "("c Then
                    depth += 1
                    sb.Append(c)
                ElseIf c = ")"c Then
                    depth -= 1
                    sb.Append(c)
                ElseIf Char.IsWhiteSpace(c) AndAlso depth <= 0 Then
                    If sb.Length > 0 Then
                        res.Add(sb.ToString())
                        sb.Clear()
                    End If
                Else
                    sb.Append(c)
                End If
            Next
            If sb.Length > 0 Then res.Add(sb.ToString())
            Return res
        End Function

        Public Shared Function ParseDeclarations(text As String, Optional baseUrl As Uri = Nothing) As List(Of CssDeclaration)
            Dim res As New List(Of CssDeclaration)()
            If String.IsNullOrWhiteSpace(text) Then Return res
            For Each chunk As String In SplitTopLevel(text, ";"c)
                Dim colon As Integer = chunk.IndexOf(":"c)
                If colon <= 0 Then Continue For
                Dim d As New CssDeclaration()
                d.Name = chunk.Substring(0, colon).Trim().ToLowerInvariant()
                Dim v As String = chunk.Substring(colon + 1).Trim()
                Dim imp As Integer = v.IndexOf("!important", StringComparison.OrdinalIgnoreCase)
                If imp >= 0 Then
                    d.Important = True
                    v = v.Substring(0, imp).Trim()
                End If
                If v.Length = 0 OrElse d.Name.Length = 0 Then Continue For
                If baseUrl IsNot Nothing AndAlso v.IndexOf("url(", StringComparison.OrdinalIgnoreCase) >= 0 Then
                    v = UrlRe.Replace(v, Function(m As Match) AbsoluteUrl(m.Groups(2).Value, baseUrl))
                End If
                d.Value = v
                res.Add(d)
            Next
            Return res
        End Function

        Private Shared Function AbsoluteUrl(rel As String, baseUrl As Uri) As String
            Dim r As String = rel.Trim()
            If r.StartsWith("data:", StringComparison.OrdinalIgnoreCase) Then Return "url(""" & r & """)"
            Dim u As Uri = Nothing
            If Uri.TryCreate(baseUrl, r, u) Then Return "url(""" & u.AbsoluteUri & """)"
            Return "url(""" & r & """)"
        End Function

        ' ------------------------------------------------------------ selectors

        Public Shared Function ParseSelectorList(text As String) As List(Of ComplexSelector)
            Dim res As New List(Of ComplexSelector)()
            For Each part As String In SplitTopLevel(text, ","c)
                Dim s As String = part.Trim()
                If s.Length = 0 Then Continue For
                Dim cs As ComplexSelector = ParseComplex(s)
                If cs IsNot Nothing AndAlso cs.Compounds.Count > 0 Then res.Add(cs)
            Next
            Return res
        End Function

        Private Shared Function ParseComplex(text As String) As ComplexSelector
            Dim sel As New ComplexSelector()
            Dim pending As Char = " "c
            Dim i As Integer = 0
            While i < text.Length
                Dim c As Char = text(i)
                If Char.IsWhiteSpace(c) Then
                    i += 1
                ElseIf c = ">"c OrElse c = "+"c OrElse c = "~"c Then
                    pending = c
                    i += 1
                Else
                    Dim comp As CompoundSelector = ParseCompound(text, i)
                    If comp Is Nothing Then Return Nothing
                    sel.Combinators.Add(pending)
                    pending = " "c
                    sel.Compounds.Add(comp)
                End If
            End While
            Dim ids, cls, tags As Integer
            For Each cp As CompoundSelector In sel.Compounds
                If cp.Id IsNot Nothing Then ids += 1
                cls += cp.Classes.Count + cp.Attrs.Count + cp.Pseudos.Count
                If cp.Tag IsNot Nothing Then tags += 1
                For Each nt As CompoundSelector In cp.Nots
                    If nt.Id IsNot Nothing Then ids += 1
                    cls += nt.Classes.Count + nt.Attrs.Count
                    If nt.Tag IsNot Nothing Then tags += 1
                Next
            Next
            sel.Specificity = ids * 10000 + cls * 100 + tags
            Return sel
        End Function

        Private Shared Function IsIdentChar(c As Char) As Boolean
            Return Char.IsLetterOrDigit(c) OrElse c = "-"c OrElse c = "_"c OrElse AscW(c) > 127
        End Function

        Private Shared Function ReadIdent(text As String, ByRef i As Integer) As String
            Dim s As Integer = i
            While i < text.Length AndAlso (IsIdentChar(text(i)) OrElse text(i) = "\"c)
                If text(i) = "\"c Then i += 1
                i += 1
            End While
            If i > text.Length Then i = text.Length
            Return text.Substring(s, Math.Min(i, text.Length) - s).Replace("\", "")
        End Function

        Private Shared Function ReadBalanced(text As String, ByRef i As Integer, openCh As Char, closeCh As Char) As String
            Dim depth As Integer = 0
            Dim s As Integer = i + 1
            While i < text.Length
                If text(i) = openCh Then depth += 1
                If text(i) = closeCh Then
                    depth -= 1
                    If depth = 0 Then
                        Dim r As String = text.Substring(s, i - s)
                        i += 1
                        Return r
                    End If
                End If
                i += 1
            End While
            Return text.Substring(Math.Min(s, text.Length))
        End Function

        Private Shared Function ParseCompound(text As String, ByRef i As Integer) As CompoundSelector
            Dim comp As New CompoundSelector()
            Dim startI As Integer = i
            While i < text.Length
                Dim c As Char = text(i)
                If Char.IsWhiteSpace(c) OrElse c = ">"c OrElse c = "+"c OrElse c = "~"c Then Exit While
                If c = "*"c Then
                    i += 1
                ElseIf c = "#"c Then
                    i += 1
                    comp.Id = ReadIdent(text, i)
                ElseIf c = "."c Then
                    i += 1
                    comp.Classes.Add(ReadIdent(text, i))
                ElseIf c = "["c Then
                    comp.Attrs.Add(ParseAttr(ReadBalanced(text, i, "["c, "]"c)))
                ElseIf c = ":"c Then
                    i += 1
                    If i < text.Length AndAlso text(i) = ":"c Then
                        i += 1
                        ReadIdent(text, i)
                        comp.NeverMatches = True        ' pseudo-elements never match an element
                        If i < text.Length AndAlso text(i) = "("c Then ReadBalanced(text, i, "("c, ")"c)
                    Else
                        Dim pname As String = ReadIdent(text, i).ToLowerInvariant()
                        Dim arg As String = Nothing
                        If i < text.Length AndAlso text(i) = "("c Then arg = ReadBalanced(text, i, "("c, ")"c)
                        If pname = "not" AndAlso arg IsNot Nothing Then
                            Dim k As Integer = 0
                            Dim inner As CompoundSelector = ParseCompound(arg.Trim(), k)
                            If inner IsNot Nothing Then comp.Nots.Add(inner) Else comp.NeverMatches = True
                        ElseIf pname = "is" OrElse pname = "where" Then
                            comp.NeverMatches = False
                        ElseIf arg IsNot Nothing Then
                            comp.Pseudos.Add(pname & "(" & arg.Trim().ToLowerInvariant() & ")")
                        Else
                            comp.Pseudos.Add(pname)
                        End If
                    End If
                ElseIf IsIdentChar(c) Then
                    comp.Tag = ReadIdent(text, i).ToLowerInvariant()
                Else
                    Return Nothing
                End If
            End While
            If i = startI Then Return Nothing
            Return comp
        End Function

        Private Shared Function ParseAttr(body As String) As AttrSelector
            Dim a As New AttrSelector()
            Dim m As Match = Regex.Match(body.Trim(), "^([^\s~|^$*=\]]+)\s*(?:([~|^$*]?=)\s*(?:""([^""]*)""|'([^']*)'|([^\s\]]+))\s*(i)?)?$")
            If Not m.Success Then
                a.Name = body.Trim().ToLowerInvariant()
                a.Op = ""
                Return a
            End If
            a.Name = m.Groups(1).Value.ToLowerInvariant()
            a.Op = m.Groups(2).Value
            If m.Groups(3).Success Then
                a.Value = m.Groups(3).Value
            ElseIf m.Groups(4).Success Then
                a.Value = m.Groups(4).Value
            Else
                a.Value = m.Groups(5).Value
            End If
            a.IgnoreCase = m.Groups(6).Success
            Return a
        End Function

    End Class

End Namespace
