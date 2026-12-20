Option Strict Off
Option Explicit On
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Net
Imports System.Text
Imports System.Text.RegularExpressions

Namespace NativeBrowser.Core

    ''' <summary>
    ''' Tolerant HTML tokenizer + tree builder. Not a full HTML5 parser, but handles the
    ''' real-world cases that matter for rendering: void tags, raw-text elements, implied
    ''' end tags (p/li/dt/dd/tr/td/th/option...), missing html/head/body, entities.
    ''' </summary>
    Public NotInheritable Class HtmlParser

        Private Sub New()
        End Sub

        Private Const MaxDepth As Integer = 200

        Private Shared ReadOnly VoidTags As New HashSet(Of String)(New String() {
            "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr"})

        Private Shared ReadOnly RawTextTags As New HashSet(Of String)(New String() {"script", "style", "textarea", "title"})
        Private Shared ReadOnly HeadTags As New HashSet(Of String)(New String() {"base", "link", "meta", "script", "style", "template", "title", "noscript"})

        Private Shared ReadOnly BlockClosesP As New HashSet(Of String)(New String() {
            "address", "article", "aside", "blockquote", "center", "details", "dir", "div", "dl", "fieldset",
            "figcaption", "figure", "footer", "form", "h1", "h2", "h3", "h4", "h5", "h6", "header", "hr",
            "main", "menu", "nav", "ol", "p", "pre", "section", "table", "ul"})

        Public Shared Function Parse(html As String) As DomDocument
            If html Is Nothing Then html = ""
            Dim doc As New DomDocument()
            Dim stack As New List(Of DomElement)()
            stack.Add(doc.Root)
            Dim seen As New Dictionary(Of String, DomElement)()
            Dim text As New StringBuilder()
            Dim i As Integer = 0
            Dim n As Integer = html.Length

            While i < n
                If html(i) <> "<"c Then
                    Dim j As Integer = html.IndexOf("<"c, i)
                    If j < 0 Then j = n
                    text.Append(html, i, j - i)
                    i = j
                    Continue While
                End If
                If i + 1 >= n Then
                    text.Append("<"c)
                    i += 1
                    Continue While
                End If

                Dim nx As Char = html(i + 1)
                If nx = "!"c Then
                    Flush(text, stack)
                    If String.CompareOrdinal(html, i, "<!--", 0, 4) = 0 Then
                        Dim ce As Integer = html.IndexOf("-->", i + 4, StringComparison.Ordinal)
                        i = If(ce < 0, n, ce + 3)
                    Else
                        Dim de As Integer = html.IndexOf(">"c, i)
                        i = If(de < 0, n, de + 1)
                    End If

                ElseIf nx = "?"c Then
                    Flush(text, stack)
                    Dim pe As Integer = html.IndexOf(">"c, i)
                    i = If(pe < 0, n, pe + 1)

                ElseIf nx = "/"c Then
                    Dim k As Integer = i + 2
                    Dim ke As Integer = k
                    While ke < n AndAlso (Char.IsLetterOrDigit(html(ke)) OrElse html(ke) = "-"c OrElse html(ke) = ":"c)
                        ke += 1
                    End While
                    Dim endGt As Integer = html.IndexOf(">"c, i)
                    Flush(text, stack)
                    If ke > k Then CloseTag(stack, html.Substring(k, ke - k).ToLowerInvariant())
                    i = If(endGt < 0, n, endGt + 1)

                ElseIf Char.IsLetter(nx) Then
                    Dim p As Integer = i + 1
                    Dim q As Integer = p
                    While q < n AndAlso Not Char.IsWhiteSpace(html(q)) AndAlso html(q) <> ">"c AndAlso html(q) <> "/"c
                        q += 1
                    End While
                    Dim tag As String = html.Substring(p, q - p).ToLowerInvariant()
                    Dim el As New DomElement(tag)
                    Dim selfClose As Boolean = False
                    i = ParseAttributes(html, q, el, selfClose)
                    Flush(text, stack)

                    If tag = "html" OrElse tag = "head" OrElse tag = "body" Then
                        Dim existing As DomElement = Nothing
                        If seen.TryGetValue(tag, existing) Then
                            For Each kv As KeyValuePair(Of String, String) In el.Attributes
                                If Not existing.Attributes.ContainsKey(kv.Key) Then existing.Attributes(kv.Key) = kv.Value
                            Next
                            Continue While
                        End If
                        seen(tag) = el
                    End If

                    ImplicitClose(stack, tag)
                    stack(stack.Count - 1).AppendChild(el)

                    If RawTextTags.Contains(tag) AndAlso Not selfClose Then
                        Dim closeIdx As Integer = html.IndexOf("</" & tag, i, StringComparison.OrdinalIgnoreCase)
                        Dim contentEnd As Integer = If(closeIdx < 0, n, closeIdx)
                        Dim raw As String = html.Substring(i, contentEnd - i)
                        If raw.Length > 0 Then
                            If tag = "textarea" OrElse tag = "title" Then raw = DecodeEntities(raw)
                            el.AppendChild(New DomText(raw))
                        End If
                        Dim gt As Integer = If(closeIdx < 0, -1, html.IndexOf(">"c, closeIdx))
                        i = If(gt < 0, n, gt + 1)
                    ElseIf Not VoidTags.Contains(tag) AndAlso Not selfClose AndAlso stack.Count < MaxDepth Then
                        stack.Add(el)
                    End If

                Else
                    text.Append("<"c)
                    i += 1
                End If
            End While

            Flush(text, stack)
            Normalize(doc)
            Return doc
        End Function

        Private Shared Function DecodeEntities(value As String) As String
            If value.IndexOf("&"c) < 0 Then Return value
            value = Regex.Replace(value, "&(nbsp|amp|lt|gt|quot)(?![A-Za-z0-9=;])", "&$1;", RegexOptions.IgnoreCase)
            Return WebUtility.HtmlDecode(value)
        End Function

        Private Shared Sub Flush(text As StringBuilder, stack As List(Of DomElement))
            If text.Length = 0 Then Return
            Dim s As String = text.ToString()
            text.Clear()
            stack(stack.Count - 1).AppendChild(New DomText(DecodeEntities(s)))
        End Sub

        Private Shared Function ParseAttributes(html As String, start As Integer, el As DomElement, ByRef selfClose As Boolean) As Integer
            Dim n As Integer = html.Length
            Dim q As Integer = start
            While q < n
                While q < n AndAlso Char.IsWhiteSpace(html(q))
                    q += 1
                End While
                If q >= n Then Exit While
                Dim c As Char = html(q)
                If c = ">"c Then Return q + 1
                If c = "/"c Then
                    If q + 1 < n AndAlso html(q + 1) = ">"c Then
                        selfClose = True
                        Return q + 2
                    End If
                    q += 1
                    Continue While
                End If

                Dim s As Integer = q
                While q < n AndAlso Not Char.IsWhiteSpace(html(q)) AndAlso html(q) <> "="c AndAlso html(q) <> ">"c AndAlso
                      Not (html(q) = "/"c AndAlso q + 1 < n AndAlso html(q + 1) = ">"c)
                    q += 1
                End While
                Dim attrName As String = html.Substring(s, q - s).ToLowerInvariant()
                While q < n AndAlso Char.IsWhiteSpace(html(q))
                    q += 1
                End While

                Dim attrValue As String = ""
                If q < n AndAlso html(q) = "="c Then
                    q += 1
                    While q < n AndAlso Char.IsWhiteSpace(html(q))
                        q += 1
                    End While
                    If q < n AndAlso (html(q) = """"c OrElse html(q) = "'"c) Then
                        Dim quote As Char = html(q)
                        q += 1
                        Dim e As Integer = html.IndexOf(quote, q)
                        If e < 0 Then e = n
                        attrValue = html.Substring(q, e - q)
                        q = Math.Min(n, e + 1)
                    Else
                        Dim vs As Integer = q
                        While q < n AndAlso Not Char.IsWhiteSpace(html(q)) AndAlso html(q) <> ">"c
                            q += 1
                        End While
                        attrValue = html.Substring(vs, q - vs)
                    End If
                    attrValue = DecodeEntities(attrValue)
                End If

                If attrName.Length > 0 AndAlso Not el.Attributes.ContainsKey(attrName) Then
                    el.Attributes(attrName) = attrValue
                End If
            End While
            Return n
        End Function

        ' ---- implied end tags -------------------------------------------------

        Private Shared Function Top(stack As List(Of DomElement)) As DomElement
            Return stack(stack.Count - 1)
        End Function

        Private Shared Sub PopWhile(stack As List(Of DomElement), ParamArray names As String())
            While stack.Count > 1 AndAlso Array.IndexOf(names, Top(stack).TagName) >= 0
                stack.RemoveAt(stack.Count - 1)
            End While
        End Sub

        Private Shared Sub CloseIfInScope(stack As List(Of DomElement), tag As String, stops As String())
            For k As Integer = stack.Count - 1 To 1 Step -1
                Dim t As String = stack(k).TagName
                If t = tag Then
                    stack.RemoveRange(k, stack.Count - k)
                    Return
                End If
                If Array.IndexOf(stops, t) >= 0 Then Return
            Next
        End Sub

        Private Shared Sub ImplicitClose(stack As List(Of DomElement), tag As String)
            If BlockClosesP.Contains(tag) AndAlso Top(stack).TagName = "p" Then stack.RemoveAt(stack.Count - 1)
            Select Case tag
                Case "body"
                    PopWhile(stack, "head")
                Case "li"
                    CloseIfInScope(stack, "li", New String() {"ul", "ol", "menu", "dir"})
                Case "dt", "dd"
                    CloseIfInScope(stack, "dt", New String() {"dl"})
                    CloseIfInScope(stack, "dd", New String() {"dl"})
                Case "tr"
                    PopWhile(stack, "td", "th", "tr")
                Case "td", "th"
                    PopWhile(stack, "td", "th")
                Case "thead", "tbody", "tfoot"
                    PopWhile(stack, "td", "th", "tr", "thead", "tbody", "tfoot")
                Case "option"
                    PopWhile(stack, "option")
                Case "optgroup"
                    PopWhile(stack, "option", "optgroup")
            End Select
        End Sub

        Private Shared Sub CloseTag(stack As List(Of DomElement), tag As String)
            Dim boundary As String() = New String() {"table", "td", "th", "caption"}
            Dim tagIsBoundary As Boolean = Array.IndexOf(boundary, tag) >= 0
            For k As Integer = stack.Count - 1 To 1 Step -1
                Dim t As String = stack(k).TagName
                If t = tag Then
                    stack.RemoveRange(k, stack.Count - k)
                    Return
                End If
                If Not tagIsBoundary AndAlso Array.IndexOf(boundary, t) >= 0 Then Return
            Next
        End Sub

        ' ---- html/head/body normalisation ------------------------------------

        Private Shared Sub Normalize(doc As DomDocument)
            Dim htmlEl As DomElement = doc.Root.Children.OfType(Of DomElement)().FirstOrDefault(Function(x) x.TagName = "html")
            If htmlEl Is Nothing Then
                htmlEl = New DomElement("html")
                Dim kids As List(Of DomNode) = doc.Root.Children.ToList()
                doc.Root.Children.Clear()
                For Each k As DomNode In kids
                    htmlEl.AppendChild(k)
                Next
                doc.Root.AppendChild(htmlEl)
            Else
                ' anything that followed </html> belongs to the body
                Dim extra As List(Of DomNode) = doc.Root.Children.Where(Function(x) x IsNot htmlEl).ToList()
                For Each x As DomNode In extra
                    doc.Root.Children.Remove(x)
                    htmlEl.AppendChild(x)
                Next
            End If

            Dim headEl As DomElement = htmlEl.Children.OfType(Of DomElement)().FirstOrDefault(Function(x) x.TagName = "head")
            Dim bodyEl As DomElement = htmlEl.Children.OfType(Of DomElement)().FirstOrDefault(Function(x) x.TagName = "body")

            If bodyEl Is Nothing Then bodyEl = New DomElement("body")
            If headEl Is Nothing Then headEl = New DomElement("head")

            Dim beforeBody As Boolean = True
            For Each x As DomNode In htmlEl.Children.ToArray()
                If x Is bodyEl Then beforeBody = False
                If x Is headEl OrElse x Is bodyEl Then Continue For
                Dim el As DomElement = TryCast(x, DomElement)
                Dim txt As DomText = TryCast(x, DomText)
                If beforeBody AndAlso el IsNot Nothing AndAlso HeadTags.Contains(el.TagName) Then
                    htmlEl.Children.Remove(x)
                    headEl.AppendChild(x)
                    Continue For
                End If
                If txt IsNot Nothing AndAlso String.IsNullOrWhiteSpace(txt.Data) AndAlso beforeBody AndAlso headEl.Parent Is Nothing Then
                    htmlEl.Children.Remove(x)
                    Continue For
                End If
                beforeBody = False
                htmlEl.Children.Remove(x)
                bodyEl.AppendChild(x)
            Next
            If headEl.Parent Is Nothing Then
                headEl.Parent = htmlEl
                htmlEl.Children.Insert(0, headEl)
            End If
            If bodyEl.Parent Is Nothing Then htmlEl.AppendChild(bodyEl)

            doc.Html = htmlEl
            doc.Head = headEl
            doc.Body = bodyEl
        End Sub

    End Class

End Namespace
