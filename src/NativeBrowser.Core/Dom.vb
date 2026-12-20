Option Strict Off
Option Explicit On
Option Infer On

Imports System.Collections.Generic
Imports System.Text

Namespace NativeBrowser.Core

    ''' <summary>Base class of every DOM node.</summary>
    Public MustInherit Class DomNode
        Public Property Parent As DomElement
    End Class

    ''' <summary>A run of character data.</summary>
    Public NotInheritable Class DomText
        Inherits DomNode

        Public Property Data As String

        Public Sub New(data As String)
            Me.Data = data
        End Sub
    End Class

    ''' <summary>An element. <see cref="Style"/> holds the computed style after StyleEngine.Apply.</summary>
    Public NotInheritable Class DomElement
        Inherits DomNode

        Public ReadOnly Property TagName As String
        Public ReadOnly Property Attributes As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Public ReadOnly Property Children As New List(Of DomNode)()
        Public Property Style As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

        Public Sub New(tagName As String)
            Me.TagName = tagName.ToLowerInvariant()
        End Sub

        Public Function GetAttribute(name As String) As String
            Dim v As String = Nothing
            If Attributes.TryGetValue(name, v) Then Return v
            Return Nothing
        End Function

        Public Function HasAttribute(name As String) As Boolean
            Return Attributes.ContainsKey(name)
        End Function

        Public Sub AppendChild(child As DomNode)
            child.Parent = Me
            Children.Add(child)
        End Sub

        Public Function HasClass(name As String) As Boolean
            Dim c As String = GetAttribute("class")
            If c Is Nothing Then Return False
            For Each p As String In c.Split(New Char() {" "c, ControlChars.Tab, ControlChars.Lf, ControlChars.Cr}, StringSplitOptions.RemoveEmptyEntries)
                If String.Equals(p, name, StringComparison.Ordinal) Then Return True
            Next
            Return False
        End Function

        ''' <summary>Concatenated text of all descendant text nodes.</summary>
        Public Function TextContent() As String
            Dim sb As New StringBuilder()
            AppendText(Me, sb)
            Return sb.ToString()
        End Function

        Private Shared Sub AppendText(el As DomElement, sb As StringBuilder)
            For Each n As DomNode In el.Children
                Dim t As DomText = TryCast(n, DomText)
                If t IsNot Nothing Then
                    sb.Append(t.Data)
                Else
                    AppendText(DirectCast(n, DomElement), sb)
                End If
            Next
        End Sub

        ''' <summary>All descendant elements in document order.</summary>
        Public Iterator Function Descendants() As IEnumerable(Of DomElement)
            Dim stack As New Stack(Of IEnumerator(Of DomNode))()
            stack.Push(DirectCast(Children, IEnumerable(Of DomNode)).GetEnumerator())
            While stack.Count > 0
                Dim it As IEnumerator(Of DomNode) = stack.Peek()
                If Not it.MoveNext() Then
                    stack.Pop()
                    Continue While
                End If
                Dim e As DomElement = TryCast(it.Current, DomElement)
                If e IsNot Nothing Then
                    Yield e
                    stack.Push(DirectCast(e.Children, IEnumerable(Of DomNode)).GetEnumerator())
                End If
            End While
        End Function

        Public Function FirstDescendant(tag As String) As DomElement
            For Each e As DomElement In Descendants()
                If e.TagName = tag Then Return e
            Next
            Return Nothing
        End Function
    End Class

    ''' <summary>A parsed document: html/head/body are guaranteed to exist after parsing.</summary>
    Public NotInheritable Class DomDocument
        Public ReadOnly Property Root As New DomElement("#document")
        Public Property Html As DomElement
        Public Property Head As DomElement
        Public Property Body As DomElement
        Public Property BaseUri As Uri

        Public ReadOnly Property Title As String
            Get
                Dim t As DomElement = Root.FirstDescendant("title")
                If t Is Nothing Then Return ""
                Return System.Text.RegularExpressions.Regex.Replace(t.TextContent(), "\s+", " ").Trim()
            End Get
        End Property

        Public Function GetElementById(id As String) As DomElement
            For Each e As DomElement In Root.Descendants()
                If String.Equals(e.GetAttribute("id"), id, StringComparison.Ordinal) Then Return e
            Next
            Return Nothing
        End Function
    End Class

End Namespace
