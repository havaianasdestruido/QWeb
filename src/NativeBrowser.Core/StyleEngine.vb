Option Strict Off
Option Explicit On
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Text
Imports System.Text.RegularExpressions

Namespace NativeBrowser.Core

    ''' <summary>
    ''' CSS cascade: UA sheet + presentational attributes + author sheets + inline style,
    ''' shorthand expansion, var(), inheritance and font-size resolution.
    ''' After Apply, every DomElement.Style holds longhand computed values.
    ''' </summary>
    Public NotInheritable Class StyleEngine

        Private Sub New()
        End Sub

        Private Const OriginUA As Integer = 1
        Private Const OriginHint As Integer = 2
        Private Const OriginAuthor As Integer = 3
        Private Const OriginInline As Integer = 4

        Private Shared ReadOnly Sides As String() = {"top", "right", "bottom", "left"}

        Private Shared ReadOnly Inherited As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            "color", "font-family", "font-style", "font-weight", "line-height", "text-align", "text-decoration",
            "visibility", "white-space", "list-style-type", "cursor", "text-transform", "border-collapse",
            "border-spacing", "direction"}

        Private Shared ReadOnly KeywordProps As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            "display", "float", "text-align", "visibility", "white-space", "text-transform", "vertical-align",
            "overflow", "overflow-x", "overflow-y", "position", "list-style-type", "box-sizing", "flex-direction",
            "justify-content", "border-collapse", "clear", "font-style", "cursor", "background-repeat",
            "background-size", "text-decoration"}

        Private Shared ReadOnly UaCss As String = String.Join(vbLf, New String() {
            "head,link,meta,script,style,title,base,template,datalist,noembed,noscript,area,param,source,track,colgroup,col,[hidden]{display:none}",
            "html,body{display:block}",
            "body{margin:8px}",
            "address,article,aside,blockquote,center,dd,details,dialog,dir,div,dl,dt,fieldset,figcaption,figure,footer,form,h1,h2,h3,h4,h5,h6,header,hgroup,hr,main,menu,nav,ol,p,pre,section,summary,ul,legend,noscript,optgroup{display:block}",
            "li{display:list-item}",
            "table{display:table;border-spacing:2px}",
            "thead{display:table-header-group}tbody{display:table-row-group}tfoot{display:table-footer-group}",
            "tr{display:table-row}td,th{display:table-cell;padding:1px}caption{display:table-caption}",
            "img,button,input,select,textarea,progress,meter,video,audio,canvas,iframe,object,embed,svg{display:inline-block}",
            "input[type=hidden]{display:none}",
            "h1{font-size:2em;margin:.67em 0;font-weight:bold}h2{font-size:1.5em;margin:.83em 0;font-weight:bold}",
            "h3{font-size:1.17em;margin:1em 0;font-weight:bold}h4{margin:1.33em 0;font-weight:bold}",
            "h5{font-size:.83em;margin:1.67em 0;font-weight:bold}h6{font-size:.67em;margin:2.33em 0;font-weight:bold}",
            "p,dl,menu{margin:1em 0}ul,ol{margin:1em 0;padding-left:40px}ul ul,ul ol,ol ul,ol ol{margin:0}",
            "dd{margin-left:40px}blockquote,figure{margin:1em 40px}",
            "pre,code,kbd,samp,tt{font-family:Consolas,'Courier New',monospace;font-size:13px}",
            "pre{white-space:pre;margin:1em 0}hr{margin:8px 0}",
            "a[href]{color:#0000ee;text-decoration:underline;cursor:pointer}",
            "b,strong,th{font-weight:bold}th{text-align:center}",
            "i,em,cite,var,dfn,address{font-style:italic}",
            "u,ins{text-decoration:underline}s,strike,del{text-decoration:line-through}",
            "small{font-size:smaller}big{font-size:larger}sub,sup{font-size:smaller}mark{background-color:#ff0;color:#000}",
            "center{text-align:center}",
            "ul{list-style-type:disc}ul ul{list-style-type:circle}ul ul ul{list-style-type:square}ol{list-style-type:decimal}",
            "fieldset{margin:0 2px;padding:.35em .75em .625em;border:2px groove #c0c0c0}legend{padding:0 2px}",
            "button,input,select,textarea{font:13.333px 'Segoe UI',Tahoma,Arial,sans-serif}"})

        Private Shared ReadOnly UaSheet As CssStylesheet = CssParser.Parse(UaCss)

        ' ------------------------------------------------------------ rule index

        Private NotInheritable Class Entry
            Public Selector As ComplexSelector
            Public Rule As CssRule
            Public Origin As Integer
            Public Seq As Long
        End Class

        Private NotInheritable Class RuleIndex
            Public ReadOnly ById As New Dictionary(Of String, List(Of Entry))()
            Public ReadOnly ByClass As New Dictionary(Of String, List(Of Entry))()
            Public ReadOnly ByTag As New Dictionary(Of String, List(Of Entry))()
            Public ReadOnly Universal As New List(Of Entry)()

            Private Shared Sub Put(d As Dictionary(Of String, List(Of Entry)), key As String, e As Entry)
                Dim l As List(Of Entry) = Nothing
                If Not d.TryGetValue(key, l) Then
                    l = New List(Of Entry)()
                    d(key) = l
                End If
                l.Add(e)
            End Sub

            Public Sub AddSheet(sheet As CssStylesheet, origin As Integer, sheetIndex As Integer)
                For Each r As CssRule In sheet.Rules
                    For Each s As ComplexSelector In r.Selectors
                        Dim en As New Entry()
                        en.Selector = s
                        en.Rule = r
                        en.Origin = origin
                        en.Seq = CLng(sheetIndex) * 10000000L + r.Order
                        Dim last As CompoundSelector = s.Compounds(s.Compounds.Count - 1)
                        If last.NeverMatches Then Continue For
                        If last.Id IsNot Nothing Then
                            Put(ById, last.Id, en)
                        ElseIf last.Classes.Count > 0 Then
                            Put(ByClass, last.Classes(0), en)
                        ElseIf last.Tag IsNot Nothing Then
                            Put(ByTag, last.Tag, en)
                        Else
                            Universal.Add(en)
                        End If
                    Next
                Next
            End Sub

            Public Sub Collect(el As DomElement, result As List(Of Entry))
                Dim l As List(Of Entry) = Nothing
                Dim id As String = el.GetAttribute("id")
                If id IsNot Nothing AndAlso ById.TryGetValue(id, l) Then result.AddRange(l)
                Dim cls As String = el.GetAttribute("class")
                If cls IsNot Nothing Then
                    For Each c As String In cls.Split(New Char() {" "c, ControlChars.Tab, ControlChars.Lf, ControlChars.Cr}, StringSplitOptions.RemoveEmptyEntries)
                        If ByClass.TryGetValue(c, l) Then result.AddRange(l)
                    Next
                End If
                If ByTag.TryGetValue(el.TagName, l) Then result.AddRange(l)
                result.AddRange(Universal)
            End Sub
        End Class

        Private NotInheritable Class Weighted
            Public Decl As CssDeclaration
            Public Origin As Integer
            Public Spec As Integer
            Public Seq As Long
            Public Idx As Integer
        End Class

        Private Shared Function CompareWeighted(a As Weighted, b As Weighted) As Integer
            Dim c As Integer = a.Decl.Important.CompareTo(b.Decl.Important)
            If c <> 0 Then Return c
            c = a.Origin.CompareTo(b.Origin)
            If c <> 0 Then Return c
            c = a.Spec.CompareTo(b.Spec)
            If c <> 0 Then Return c
            c = a.Seq.CompareTo(b.Seq)
            If c <> 0 Then Return c
            Return a.Idx.CompareTo(b.Idx)
        End Function

        ' ------------------------------------------------------------ entry point

        Public Shared Sub Apply(doc As DomDocument, authorSheets As IList(Of CssStylesheet))
            Dim idx As New RuleIndex()
            idx.AddSheet(UaSheet, OriginUA, 0)
            Dim n As Integer = 1
            If authorSheets IsNot Nothing Then
                For Each s As CssStylesheet In authorSheets
                    If s IsNot Nothing Then idx.AddSheet(s, OriginAuthor, n)
                    n += 1
                Next
            End If

            Dim initial As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            initial("font-size") = "16px"
            initial("color") = "#000000"
            initial("font-family") = "'Times New Roman', serif"
            initial("font-weight") = "normal"
            initial("font-style") = "normal"
            initial("text-align") = "left"
            initial("line-height") = "normal"
            initial("white-space") = "normal"
            initial("visibility") = "visible"
            initial("list-style-type") = "disc"
            doc.Root.Style = initial

            For Each c As DomNode In doc.Root.Children
                Dim e As DomElement = TryCast(c, DomElement)
                If e IsNot Nothing Then ComputeNode(e, initial, idx, 0)
            Next
        End Sub

        Private Shared Sub ComputeNode(el As DomElement, parent As Dictionary(Of String, String), idx As RuleIndex, depth As Integer)
            Dim st As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            For Each kv As KeyValuePair(Of String, String) In parent
                If Inherited.Contains(kv.Key) OrElse kv.Key.StartsWith("--", StringComparison.Ordinal) Then st(kv.Key) = kv.Value
            Next

            If depth > 400 Then
                st("font-size") = parent("font-size")
                el.Style = st
                Return
            End If

            Dim cands As New List(Of Entry)()
            idx.Collect(el, cands)
            Dim matched As New List(Of Weighted)()
            For Each en As Entry In cands
                If MatchesComplex(en.Selector, el) Then
                    Dim k As Integer = 0
                    For Each d As CssDeclaration In en.Rule.Declarations
                        matched.Add(New Weighted With {.Decl = d, .Origin = en.Origin, .Spec = en.Selector.Specificity, .Seq = en.Seq, .Idx = k})
                        k += 1
                    Next
                End If
            Next
            Dim hk As Integer = 0
            For Each d As CssDeclaration In Hints(el)
                matched.Add(New Weighted With {.Decl = d, .Origin = OriginHint, .Spec = 0, .Seq = 0, .Idx = hk})
                hk += 1
            Next
            Dim inl As String = el.GetAttribute("style")
            If inl IsNot Nothing Then
                Dim ik As Integer = 0
                For Each d As CssDeclaration In CssParser.ParseDeclarations(inl)
                    matched.Add(New Weighted With {.Decl = d, .Origin = OriginInline, .Spec = 0, .Seq = 0, .Idx = ik})
                    ik += 1
                Next
            End If
            matched.Sort(AddressOf CompareWeighted)

            For Each w As Weighted In matched
                If w.Decl.Name.StartsWith("--", StringComparison.Ordinal) Then st(w.Decl.Name) = w.Decl.Value
            Next
            For Each w As Weighted In matched
                If w.Decl.Name.StartsWith("--", StringComparison.Ordinal) Then Continue For
                Dim v As String = ResolveVars(w.Decl.Value, st)
                If v Is Nothing Then Continue For
                SetProp(st, w.Decl.Name, v, parent)
            Next
            If Not st.ContainsKey("font-size") Then st("font-size") = parent("font-size")
            el.Style = st

            For Each c As DomNode In el.Children
                Dim ce As DomElement = TryCast(c, DomElement)
                If ce IsNot Nothing Then ComputeNode(ce, st, idx, depth + 1)
            Next
        End Sub

        ' ------------------------------------------------------------ selector matching

        Public Shared Function MatchesSelector(selector As String, el As DomElement) As Boolean
            If String.IsNullOrWhiteSpace(selector) OrElse el Is Nothing Then Return False
            For Each parsed As ComplexSelector In CssParser.ParseSelectorList(selector)
                If parsed.Compounds.Count > 0 AndAlso MatchesComplex(parsed, el) Then Return True
            Next
            Return False
        End Function

        Public Shared Function MatchesParsed(sel As ComplexSelector, el As DomElement) As Boolean
            Return sel IsNot Nothing AndAlso sel.Compounds.Count > 0 AndAlso MatchesComplex(sel, el)
        End Function

        Private Shared Function MatchesComplex(sel As ComplexSelector, el As DomElement) As Boolean
            Return MatchFrom(sel, sel.Compounds.Count - 1, el)
        End Function

        Private Shared Function MatchFrom(sel As ComplexSelector, i As Integer, el As DomElement) As Boolean
            If Not MatchesCompound(sel.Compounds(i), el) Then Return False
            If i = 0 Then Return True
            Select Case sel.Combinators(i)
                Case ">"c
                    Dim p As DomElement = el.Parent
                    Return p IsNot Nothing AndAlso MatchFrom(sel, i - 1, p)
                Case "+"c
                    Dim pr As DomElement = PrevElement(el)
                    Return pr IsNot Nothing AndAlso MatchFrom(sel, i - 1, pr)
                Case "~"c
                    Dim sib As DomElement = PrevElement(el)
                    While sib IsNot Nothing
                        If MatchFrom(sel, i - 1, sib) Then Return True
                        sib = PrevElement(sib)
                    End While
                    Return False
                Case Else
                    Dim a As DomElement = el.Parent
                    While a IsNot Nothing
                        If MatchFrom(sel, i - 1, a) Then Return True
                        a = a.Parent
                    End While
                    Return False
            End Select
        End Function

        Private Shared Function PrevElement(el As DomElement) As DomElement
            Dim p As DomElement = el.Parent
            If p Is Nothing Then Return Nothing
            Dim prev As DomElement = Nothing
            For Each n As DomNode In p.Children
                If n Is el Then Return prev
                Dim e As DomElement = TryCast(n, DomElement)
                If e IsNot Nothing Then prev = e
            Next
            Return Nothing
        End Function

        Private Shared Function MatchesCompound(c As CompoundSelector, el As DomElement) As Boolean
            If c.NeverMatches Then Return False
            If c.Tag IsNot Nothing AndAlso Not String.Equals(c.Tag, el.TagName, StringComparison.Ordinal) Then Return False
            If c.Id IsNot Nothing AndAlso Not String.Equals(c.Id, el.GetAttribute("id"), StringComparison.Ordinal) Then Return False
            For Each cl As String In c.Classes
                If Not el.HasClass(cl) Then Return False
            Next
            For Each a As AttrSelector In c.Attrs
                If Not MatchAttr(a, el) Then Return False
            Next
            For Each p As String In c.Pseudos
                If Not MatchPseudo(p, el) Then Return False
            Next
            For Each nt As CompoundSelector In c.Nots
                If MatchesCompound(nt, el) Then Return False
            Next
            Return True
        End Function

        Private Shared Function MatchAttr(a As AttrSelector, el As DomElement) As Boolean
            Dim v As String = el.GetAttribute(a.Name)
            If v Is Nothing Then Return False
            If a.Op = "" Then Return True
            Dim t As String = a.Value
            If a.IgnoreCase Then
                v = v.ToLowerInvariant()
                t = t.ToLowerInvariant()
            End If
            Select Case a.Op
                Case "=" : Return v = t
                Case "~=" : Return Array.IndexOf(v.Split(" "c), t) >= 0
                Case "|=" : Return v = t OrElse v.StartsWith(t & "-", StringComparison.Ordinal)
                Case "^=" : Return t.Length > 0 AndAlso v.StartsWith(t, StringComparison.Ordinal)
                Case "$=" : Return t.Length > 0 AndAlso v.EndsWith(t, StringComparison.Ordinal)
                Case "*=" : Return t.Length > 0 AndAlso v.IndexOf(t, StringComparison.Ordinal) >= 0
            End Select
            Return False
        End Function

        Private Shared Function ElementIndex(el As DomElement, ByRef total As Integer) As Integer
            Dim p As DomElement = el.Parent
            Dim idx As Integer = 0
            total = 0
            If p Is Nothing Then Return 1
            For Each n As DomNode In p.Children
                Dim e As DomElement = TryCast(n, DomElement)
                If e Is Nothing Then Continue For
                total += 1
                If e Is el Then idx = total
            Next
            Return idx
        End Function

        Private Shared Function NthMatches(arg As String, pos As Integer) As Boolean
            Dim s As String = arg.Replace(" ", "")
            If s = "odd" Then Return pos Mod 2 = 1
            If s = "even" Then Return pos Mod 2 = 0
            Dim num As Integer
            If Integer.TryParse(s, num) Then Return pos = num
            Dim m As Match = Regex.Match(s, "^([+-]?\d*)n([+-]\d+)?$")
            If Not m.Success Then Return False
            Dim aStr As String = m.Groups(1).Value
            Dim a As Integer = If(aStr = "" OrElse aStr = "+", 1, If(aStr = "-", -1, Integer.Parse(aStr)))
            Dim b As Integer = If(m.Groups(2).Success, Integer.Parse(m.Groups(2).Value), 0)
            If a = 0 Then Return pos = b
            Dim d As Integer = pos - b
            Return d Mod a = 0 AndAlso d \ a >= 0
        End Function

        Private Shared Function MatchPseudo(p As String, el As DomElement) As Boolean
            Dim total As Integer
            Select Case p
                Case "link", "any-link" : Return (el.TagName = "a" OrElse el.TagName = "area") AndAlso el.HasAttribute("href")
                Case "root" : Return el.TagName = "html"
                Case "first-child" : Return ElementIndex(el, total) = 1
                Case "last-child"
                    Dim i As Integer = ElementIndex(el, total)
                    Return i = total
                Case "only-child"
                    ElementIndex(el, total)
                    Return total = 1
                Case "empty" : Return el.Children.Count = 0
                Case "checked" : Return el.HasAttribute("checked") OrElse el.HasAttribute("selected")
                Case "disabled" : Return el.HasAttribute("disabled")
                Case "enabled" : Return Not el.HasAttribute("disabled")
            End Select
            If p.StartsWith("nth-child(", StringComparison.Ordinal) Then
                Return NthMatches(p.Substring(10, p.Length - 11), ElementIndex(el, total))
            End If
            If p.StartsWith("nth-last-child(", StringComparison.Ordinal) Then
                Dim i2 As Integer = ElementIndex(el, total)
                Return NthMatches(p.Substring(15, p.Length - 16), total - i2 + 1)
            End If
            Return False   ' :hover, :focus, :active, :visited ... never match in a static renderer
        End Function

        ' ------------------------------------------------------------ var()

        Private Shared ReadOnly VarRe As New Regex("var\(\s*(--[\w-]+)\s*(?:,\s*([^)]*))?\)", RegexOptions.Compiled)

        Private Shared Function ResolveVars(value As String, st As Dictionary(Of String, String)) As String
            If value.IndexOf("var(", StringComparison.Ordinal) < 0 Then Return value
            Dim res As String = value
            For pass As Integer = 0 To 4
                Dim failed As Boolean = False
                res = VarRe.Replace(res, Function(m As Match)
                                             Dim v As String = Nothing
                                             If st.TryGetValue(m.Groups(1).Value, v) Then Return v
                                             If m.Groups(2).Success Then Return m.Groups(2).Value.Trim()
                                             failed = True
                                             Return ""
                                         End Function)
                If failed Then Return Nothing
                If res.IndexOf("var(", StringComparison.Ordinal) < 0 Then Exit For
            Next
            Return res
        End Function

        ' ------------------------------------------------------------ presentational attributes

        Private Shared Function Decl(name As String, value As String) As CssDeclaration
            Return New CssDeclaration With {.Name = name, .Value = value}
        End Function

        Private Shared Function DimensionValue(v As String) As String
            If v Is Nothing Then Return Nothing
            Dim t As String = v.Trim()
            If t.Length = 0 Then Return Nothing
            If t.EndsWith("%", StringComparison.Ordinal) Then Return t
            Dim f As Single
            If Single.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, f) Then Return t & "px"
            Return Nothing
        End Function

        Private Shared Function AncestorTable(el As DomElement) As DomElement
            Dim p As DomElement = el.Parent
            While p IsNot Nothing
                If p.TagName = "table" Then Return p
                p = p.Parent
            End While
            Return Nothing
        End Function

        Private Shared Function Hints(el As DomElement) As List(Of CssDeclaration)
            Dim l As New List(Of CssDeclaration)()
            Dim tag As String = el.TagName
            Dim v As String = el.GetAttribute("bgcolor")
            If v IsNot Nothing AndAlso (tag = "body" OrElse tag = "table" OrElse tag = "tr" OrElse tag = "td" OrElse tag = "th") Then
                l.Add(Decl("background-color", If(Regex.IsMatch(v, "^[0-9a-fA-F]{6}$"), "#" & v, v)))
            End If
            If tag = "body" AndAlso el.GetAttribute("text") IsNot Nothing Then l.Add(Decl("color", el.GetAttribute("text")))
            If tag = "font" Then
                If el.GetAttribute("color") IsNot Nothing Then l.Add(Decl("color", el.GetAttribute("color")))
                If el.GetAttribute("face") IsNot Nothing Then l.Add(Decl("font-family", el.GetAttribute("face")))
                Dim sz As String = el.GetAttribute("size")
                Dim n As Integer
                If sz IsNot Nothing Then
                    Dim sizes As Integer() = {10, 13, 16, 18, 24, 32, 48}
                    Dim rel As Boolean = sz.StartsWith("+") OrElse sz.StartsWith("-")
                    If Integer.TryParse(sz.Trim(), n) Then
                        Dim lvl As Integer = If(rel, 3 + n, n)
                        lvl = Math.Max(1, Math.Min(7, lvl))
                        l.Add(Decl("font-size", sizes(lvl - 1).ToString() & "px"))
                    End If
                End If
            End If
            Dim al As String = el.GetAttribute("align")
            If al IsNot Nothing Then
                al = al.ToLowerInvariant()
                Select Case tag
                    Case "div", "p", "h1", "h2", "h3", "h4", "h5", "h6", "td", "th", "tr", "tbody", "thead", "tfoot", "caption"
                        If al = "center" OrElse al = "left" OrElse al = "right" Then l.Add(Decl("text-align", al))
                    Case "table"
                        If al = "center" Then
                            l.Add(Decl("margin-left", "auto"))
                            l.Add(Decl("margin-right", "auto"))
                        End If
                End Select
            End If
            If el.GetAttribute("valign") IsNot Nothing Then l.Add(Decl("vertical-align", el.GetAttribute("valign").ToLowerInvariant()))
            Select Case tag
                Case "img", "table", "td", "th", "hr", "iframe", "canvas", "video", "object", "embed", "svg"
                    Dim w As String = DimensionValue(el.GetAttribute("width"))
                    Dim h As String = DimensionValue(el.GetAttribute("height"))
                    If w IsNot Nothing Then l.Add(Decl("width", w))
                    If h IsNot Nothing Then l.Add(Decl("height", h))
            End Select
            If el.HasAttribute("nowrap") AndAlso (tag = "td" OrElse tag = "th") Then l.Add(Decl("white-space", "nowrap"))
            If tag = "table" Then
                Dim b As Integer
                If Integer.TryParse(el.GetAttribute("border"), b) AndAlso b > 0 Then
                    l.Add(Decl("border", b.ToString() & "px outset gray"))
                End If
            ElseIf tag = "td" OrElse tag = "th" Then
                Dim t As DomElement = AncestorTable(el)
                If t IsNot Nothing Then
                    Dim b As Integer
                    If Integer.TryParse(t.GetAttribute("border"), b) AndAlso b > 0 Then l.Add(Decl("border", "1px inset gray"))
                    Dim cp As Integer
                    If Integer.TryParse(t.GetAttribute("cellpadding"), cp) Then l.Add(Decl("padding", cp.ToString() & "px"))
                End If
            End If
            Return l
        End Function

        ' ------------------------------------------------------------ property assignment / shorthands

        Private Shared Function ParsePx(s As String, fallback As Single) As Single
            Dim f As Single
            If s IsNot Nothing AndAlso Single.TryParse(s.Replace("px", ""), NumberStyles.Float, CultureInfo.InvariantCulture, f) Then Return f
            Return fallback
        End Function

        Private Shared Sub Box4(st As Dictionary(Of String, String), fmt As String, value As String)
            Dim p As List(Of String) = CssParser.SplitWhitespace(value)
            If p.Count = 0 Then Return
            Dim t, r, b, l As String
            t = p(0)
            r = If(p.Count > 1, p(1), t)
            b = If(p.Count > 2, p(2), t)
            l = If(p.Count > 3, p(3), r)
            st(String.Format(fmt, "top")) = t
            st(String.Format(fmt, "right")) = r
            st(String.Format(fmt, "bottom")) = b
            st(String.Format(fmt, "left")) = l
        End Sub

        Private Shared Function IsBorderStyle(t As String) As Boolean
            Select Case t
                Case "none", "hidden", "solid", "dashed", "dotted", "double", "groove", "ridge", "inset", "outset"
                    Return True
            End Select
            Return False
        End Function

        Private Shared Function IsBorderWidth(t As String) As Boolean
            If t = "thin" OrElse t = "medium" OrElse t = "thick" Then Return True
            Return t.Length > 0 AndAlso (Char.IsDigit(t(0)) OrElse t(0) = "."c)
        End Function

        Private Shared Sub SetBorderSide(st As Dictionary(Of String, String), side As String, value As String)
            Dim w As String = Nothing, s As String = Nothing, c As String = Nothing
            For Each tk As String In CssParser.SplitWhitespace(value)
                Dim t As String = tk.ToLowerInvariant()
                If IsBorderStyle(t) Then
                    s = t
                ElseIf IsBorderWidth(t) Then
                    w = t
                Else
                    c = tk
                End If
            Next
            st("border-" & side & "-width") = If(w, "medium")
            st("border-" & side & "-style") = If(s, "none")
            st("border-" & side & "-color") = If(c, "currentcolor")
        End Sub

        Private Shared Function GradientColor(v As String) As String
            Dim m As Match = Regex.Match(v, "(#[0-9a-fA-F]{3,8}|rgba?\([^)]*\))")
            Return If(m.Success, m.Value, Nothing)
        End Function

        Private Shared Sub SetProp(st As Dictionary(Of String, String), name As String, value As String, parent As Dictionary(Of String, String))
            name = name.ToLowerInvariant()
            value = value.Trim()
            If value.Length = 0 Then Return
            Dim lv As String = value.ToLowerInvariant()
            If lv = "inherit" Then
                Dim pv As String = Nothing
                If parent.TryGetValue(name, pv) Then st(name) = pv Else st.Remove(name)
                Return
            End If
            If lv = "initial" OrElse lv = "unset" Then
                st.Remove(name)
                Return
            End If

            Select Case name
                Case "margin" : Box4(st, "margin-{0}", value)
                Case "padding" : Box4(st, "padding-{0}", value)
                Case "border-width" : Box4(st, "border-{0}-width", value)
                Case "border-style" : Box4(st, "border-{0}-style", lv)
                Case "border-color" : Box4(st, "border-{0}-color", value)
                Case "border"
                    For Each sd As String In Sides
                        SetBorderSide(st, sd, value)
                    Next
                Case "border-top", "border-right", "border-bottom", "border-left"
                    SetBorderSide(st, name.Substring(7), value)
                Case "border-radius"
                    st("border-radius") = CssParser.SplitWhitespace(value)(0)
                Case "background"
                    Dim bgc As String = Nothing, bgi As String = "none", rep As String = "repeat", grad As String = Nothing
                    For Each tk As String In CssParser.SplitWhitespace(value)
                        Dim t As String = tk.ToLowerInvariant()
                        If t.StartsWith("url(", StringComparison.Ordinal) Then
                            bgi = tk
                        ElseIf t.Contains("gradient(") Then
                            grad = GradientColor(tk)
                        ElseIf t = "no-repeat" OrElse t = "repeat-x" OrElse t = "repeat-y" OrElse t = "repeat" Then
                            rep = t
                        ElseIf t = "cover" OrElse t = "contain" Then
                            st("background-size") = t
                        ElseIf t = "currentcolor" OrElse CssValues.ParseColor(t).HasValue Then
                            bgc = tk
                        End If
                    Next
                    st("background-color") = If(bgc, If(grad, "transparent"))
                    st("background-image") = bgi
                    st("background-repeat") = rep
                Case "background-image"
                    st(name) = If(lv.Contains("gradient("), "none", value)
                Case "font"
                    Dim fstyle As String = "normal", fweight As String = "normal"
                    Dim toks As List(Of String) = CssParser.SplitWhitespace(value)
                    For i As Integer = 0 To toks.Count - 1
                        Dim t As String = toks(i).ToLowerInvariant()
                        If t = "italic" OrElse t = "oblique" Then
                            fstyle = "italic"
                        ElseIf t = "bold" OrElse t = "bolder" Then
                            fweight = "bold"
                        ElseIf t = "normal" OrElse t = "small-caps" OrElse t = "lighter" Then
                            ' defaults
                        Else
                            Dim wn As Integer
                            If Integer.TryParse(t, wn) AndAlso wn >= 100 AndAlso wn <= 900 Then
                                fweight = If(wn >= 600, "bold", "normal")
                                Continue For
                            End If
                            Dim slash As Integer = t.IndexOf("/"c)
                            Dim sz As String = If(slash > 0, t.Substring(0, slash), t)
                            If slash > 0 AndAlso slash < t.Length - 1 Then st("line-height") = t.Substring(slash + 1)
                            st("font-style") = fstyle
                            st("font-weight") = fweight
                            SetProp(st, "font-size", sz, parent)
                            If i + 1 < toks.Count Then st("font-family") = String.Join(" ", toks.GetRange(i + 1, toks.Count - i - 1))
                            Return
                        End If
                    Next
                Case "font-size"
                    st("font-size") = ResolveFontSizeString(value, parent)
                Case "font-weight"
                    Dim wn As Integer
                    If lv = "bold" OrElse lv = "bolder" Then
                        st(name) = "bold"
                    ElseIf lv = "normal" OrElse lv = "lighter" Then
                        st(name) = "normal"
                    ElseIf Integer.TryParse(lv, wn) Then
                        st(name) = If(wn >= 600, "bold", "normal")
                    End If
                Case "font-style"
                    st(name) = If(lv = "oblique", "italic", lv)
                Case "text-decoration", "text-decoration-line"
                    st("text-decoration") = lv
                Case "list-style"
                    For Each tk As String In CssParser.SplitWhitespace(lv)
                        Select Case tk
                            Case "none", "disc", "circle", "square", "decimal", "lower-alpha", "upper-alpha", "lower-roman", "upper-roman", "decimal-leading-zero", "lower-latin", "upper-latin"
                                st("list-style-type") = tk
                        End Select
                    Next
                Case "overflow"
                    st("overflow") = lv
                Case Else
                    If KeywordProps.Contains(name) OrElse name.EndsWith("-style", StringComparison.Ordinal) Then
                        st(name) = lv
                    Else
                        st(name) = value
                    End If
            End Select
        End Sub

        Private Shared Function ResolveFontSizeString(value As String, parent As Dictionary(Of String, String)) As String
            Dim ppx As Single = ParsePx(parent("font-size"), 16)
            Dim px As Single = CssValues.ResolveFontSize(value, ppx)
            Return px.ToString("0.##", CultureInfo.InvariantCulture) & "px"
        End Function

    End Class

End Namespace
