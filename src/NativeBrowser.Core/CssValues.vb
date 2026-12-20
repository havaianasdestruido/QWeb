Option Strict Off
Option Explicit On
Option Infer On

Imports System.Drawing
Imports System.Globalization
Imports System.Text

Namespace NativeBrowser.Core

    ''' <summary>Parsing helpers for CSS colors and lengths.</summary>
    Public NotInheritable Class CssValues

        Private Sub New()
        End Sub

        ''' <summary>Viewport used for vw/vh units and @media evaluation (set by the host before styling).</summary>
        Public Shared Property ViewportWidth As Integer = 1024
        Public Shared Property ViewportHeight As Integer = 768

        Private Shared ReadOnly Inv As CultureInfo = CultureInfo.InvariantCulture

        ' ---------------------------------------------------------------- colors

        ''' <summary>Returns Nothing when the text is not a color.</summary>
        Public Shared Function ParseColor(value As String) As Color?
            If value Is Nothing Then Return Nothing
            Dim v As String = value.Trim().ToLowerInvariant()
            If v.Length = 0 Then Return Nothing
            If v = "transparent" Then Return Color.Transparent
            If v(0) = "#"c Then Return ParseHex(v.Substring(1))
            If v.StartsWith("rgb", StringComparison.Ordinal) Then Return ParseRgb(v)
            If v.StartsWith("hsl", StringComparison.Ordinal) Then Return ParseHsl(v)
            If v = "rebeccapurple" Then Return Color.FromArgb(102, 51, 153)
            If v.Contains("grey") Then v = v.Replace("grey", "gray")
            If Char.IsLetter(v(0)) Then
                Dim c As Color = Color.FromName(v)
                If c.IsKnownColor Then Return c
            End If
            Return Nothing
        End Function

        Private Shared Function ParseHex(h As String) As Color?
            Try
                If h.Length = 3 OrElse h.Length = 4 Then
                    Dim sb As New StringBuilder()
                    For Each ch As Char In h
                        sb.Append(ch).Append(ch)
                    Next
                    h = sb.ToString()
                End If
                If h.Length <> 6 AndAlso h.Length <> 8 Then Return Nothing
                Dim r As Integer = Convert.ToInt32(h.Substring(0, 2), 16)
                Dim g As Integer = Convert.ToInt32(h.Substring(2, 2), 16)
                Dim b As Integer = Convert.ToInt32(h.Substring(4, 2), 16)
                Dim alpha As Integer = If(h.Length = 8, Convert.ToInt32(h.Substring(6, 2), 16), 255)
                Return Color.FromArgb(alpha, r, g, b)
            Catch ex As FormatException
                Return Nothing
            End Try
        End Function

        Private Shared Function FunctionArgs(v As String) As String()
            Dim o As Integer = v.IndexOf("("c)
            Dim c As Integer = v.LastIndexOf(")"c)
            If o < 0 OrElse c < o Then Return Nothing
            Dim inner As String = v.Substring(o + 1, c - o - 1).Replace("/"c, " "c).Replace(","c, " "c)
            Return inner.Split(New Char() {" "c}, StringSplitOptions.RemoveEmptyEntries)
        End Function

        Private Shared Function ParseNumber(s As String, ByRef f As Single) As Boolean
            Return Single.TryParse(s.TrimEnd("%"c), NumberStyles.Float, Inv, f)
        End Function

        Private Shared Function ParseRgb(v As String) As Color?
            Dim parts As String() = FunctionArgs(v)
            If parts Is Nothing OrElse parts.Length < 3 Then Return Nothing
            Dim rgb(2) As Integer
            For i As Integer = 0 To 2
                Dim f As Single
                If Not ParseNumber(parts(i), f) Then Return Nothing
                If parts(i).EndsWith("%") Then f = f * 2.55F
                rgb(i) = Math.Max(0, Math.Min(255, CInt(Math.Round(f))))
            Next
            Dim alpha As Integer = 255
            If parts.Length >= 4 Then
                Dim a As Single
                If ParseNumber(parts(3), a) Then
                    If parts(3).EndsWith("%") Then a = a / 100.0F
                    alpha = CInt(Math.Round(Math.Max(0, Math.Min(1, a)) * 255))
                End If
            End If
            Return Color.FromArgb(alpha, rgb(0), rgb(1), rgb(2))
        End Function

        Private Shared Function ParseHsl(v As String) As Color?
            Dim parts As String() = FunctionArgs(v)
            If parts Is Nothing OrElse parts.Length < 3 Then Return Nothing
            Dim h, s, l As Single
            If Not ParseNumber(parts(0).Replace("deg", ""), h) Then Return Nothing
            If Not ParseNumber(parts(1), s) Then Return Nothing
            If Not ParseNumber(parts(2), l) Then Return Nothing
            s = Math.Max(0, Math.Min(1, s / 100.0F))
            l = Math.Max(0, Math.Min(1, l / 100.0F))
            h = ((h Mod 360.0F) + 360.0F) Mod 360.0F
            Dim c As Single = (1 - Math.Abs(2 * l - 1)) * s
            Dim x As Single = c * (1 - Math.Abs((h / 60.0F) Mod 2 - 1))
            Dim m As Single = l - c / 2
            Dim r1, g1, b1 As Single
            Select Case CInt(Math.Floor(h / 60.0F))
                Case 0 : r1 = c : g1 = x : b1 = 0
                Case 1 : r1 = x : g1 = c : b1 = 0
                Case 2 : r1 = 0 : g1 = c : b1 = x
                Case 3 : r1 = 0 : g1 = x : b1 = c
                Case 4 : r1 = x : g1 = 0 : b1 = c
                Case Else : r1 = c : g1 = 0 : b1 = x
            End Select
            Dim alpha As Integer = 255
            If parts.Length >= 4 Then
                Dim a As Single
                If ParseNumber(parts(3), a) Then
                    If parts(3).EndsWith("%") Then a /= 100.0F
                    alpha = CInt(Math.Round(Math.Max(0, Math.Min(1, a)) * 255))
                End If
            End If
            Return Color.FromArgb(alpha, CInt(Math.Round((r1 + m) * 255)), CInt(Math.Round((g1 + m) * 255)), CInt(Math.Round((b1 + m) * 255)))
        End Function

        ' ---------------------------------------------------------------- lengths

        Private Shared Function TrySum(expr As String, fontPx As Single, percentBase As Single, ByRef px As Single, depth As Integer) As Boolean
            If depth > 64 Then Return False
            expr = expr.Trim()
            If expr.StartsWith("(") AndAlso expr.EndsWith(")") Then
                Dim nesting As Integer = 0, outer As Boolean = True
                For i As Integer = 0 To expr.Length - 1
                    If expr(i) = "("c Then nesting += 1
                    If expr(i) = ")"c Then nesting -= 1
                    If nesting = 0 AndAlso i < expr.Length - 1 Then outer = False : Exit For
                Next
                If outer Then Return TrySum(expr.Substring(1, expr.Length - 2), fontPx, percentBase, px, depth + 1)
            End If
            For Each operators As String In New String() {"+-", "*/"}
                Dim nesting As Integer = 0
                For i As Integer = expr.Length - 1 To 1 Step -1
                    Dim ch As Char = expr(i)
                    If ch = ")"c Then nesting += 1
                    If ch = "("c Then nesting -= 1
                    If nesting <> 0 OrElse Not operators.Contains(ch.ToString()) Then Continue For
                    If (ch = "+"c OrElse ch = "-"c) AndAlso (Not Char.IsWhiteSpace(expr(i - 1)) OrElse i + 1 >= expr.Length OrElse Not Char.IsWhiteSpace(expr(i + 1))) Then Continue For
                    Dim a, b As Single
                    If Not TrySum(expr.Substring(0, i), fontPx, percentBase, a, depth + 1) OrElse Not TrySum(expr.Substring(i + 1), fontPx, percentBase, b, depth + 1) Then Return False
                    Select Case ch
                        Case "+"c : px = a + b
                        Case "-"c : px = a - b
                        Case "*"c : px = a * b
                        Case "/"c
                            If b = 0 Then Return False
                            px = a / b
                    End Select
                    Return Not Single.IsInfinity(px) AndAlso Not Single.IsNaN(px)
                Next
            Next
            Return TryLengthCore(expr, fontPx, percentBase, px, depth + 1)
        End Function

        ''' <summary>
        ''' Converts a CSS length to CSS pixels. percentBase &lt; 0 means "percentages not resolvable".
        ''' Returns False for auto, keywords and unsupported expressions.
        ''' </summary>
        Public Shared Function TryLength(value As String, fontPx As Single, percentBase As Single, ByRef px As Single) As Boolean
            Return TryLengthCore(value, fontPx, percentBase, px, 0)
        End Function

        Private Shared Function TryLengthCore(value As String, fontPx As Single, percentBase As Single, ByRef px As Single, depth As Integer) As Boolean
            If depth > 64 Then Return False
            If value Is Nothing Then Return False
            Dim v As String = value.Trim().ToLowerInvariant()
            If v.Length = 0 Then Return False
            If v.EndsWith(")") Then
                Dim open As Integer = v.IndexOf("("c)
                If open > 0 Then
                    Dim fn As String = v.Substring(0, open)
                    Dim expr As String = v.Substring(open + 1, v.Length - open - 2)
                    If fn = "calc" Then Return TrySum(expr, fontPx, percentBase, px, depth + 1)
                    If fn = "min" OrElse fn = "max" OrElse fn = "clamp" Then
                        Dim args As List(Of String) = CssParser.SplitTopLevel(expr, ","c)
                        If args.Count = 0 OrElse (fn = "clamp" AndAlso args.Count <> 3) Then Return False
                        Dim vals As New List(Of Single)()
                        For Each arg As String In args
                            Dim n As Single
                            If Not TryLengthCore(arg, fontPx, percentBase, n, depth + 1) Then Return False
                            vals.Add(n)
                        Next
                        px = vals(0)
                        If fn = "clamp" Then
                            px = Math.Max(vals(0), Math.Min(vals(1), vals(2)))
                        Else
                            For Each n As Single In vals
                                px = If(fn = "min", Math.Min(px, n), Math.Max(px, n))
                            Next
                        End If
                        Return True
                    End If
                End If
            End If
            If v = "0" Then
                px = 0
                Return True
            End If
            Dim i As Integer = 0
            While i < v.Length AndAlso (Char.IsDigit(v(i)) OrElse v(i) = "."c OrElse v(i) = "-"c OrElse v(i) = "+"c)
                i += 1
            End While
            If i = 0 Then Return False
            Dim num As Single
            If Not Single.TryParse(v.Substring(0, i), NumberStyles.Float, Inv, num) Then Return False
            Dim unit As String = v.Substring(i).Trim()
            Select Case unit
                Case "px", ""
                    px = num
                Case "em"
                    px = num * fontPx
                Case "ex"
                    px = num * fontPx * 0.5F
                Case "rem"
                    px = num * 16
                Case "pt"
                    px = num * 96.0F / 72.0F
                Case "pc"
                    px = num * 16
                Case "in"
                    px = num * 96
                Case "cm"
                    px = num * 96.0F / 2.54F
                Case "mm"
                    px = num * 96.0F / 25.4F
                Case "vw"
                    px = num * ViewportWidth / 100.0F
                Case "vh"
                    px = num * ViewportHeight / 100.0F
                Case "%"
                    If percentBase < 0 Then Return False
                    px = num * percentBase / 100.0F
                Case Else
                    Return False
            End Select
            Return True
        End Function

        ''' <summary>Resolves a font-size value (keywords, %, em, absolute) against the parent's pixel size.</summary>
        Public Shared Function ResolveFontSize(value As String, parentPx As Single) As Single
            Dim v As String = value.Trim().ToLowerInvariant()
            Select Case v
                Case "xx-small" : Return 9
                Case "x-small" : Return 10
                Case "small" : Return 13
                Case "medium" : Return 16
                Case "large" : Return 18
                Case "x-large" : Return 24
                Case "xx-large" : Return 32
                Case "smaller" : Return parentPx / 1.2F
                Case "larger" : Return parentPx * 1.2F
            End Select
            Dim px As Single
            If TryLength(v, parentPx, parentPx, px) Then Return Math.Max(1, px)
            Return parentPx
        End Function

    End Class

End Namespace
