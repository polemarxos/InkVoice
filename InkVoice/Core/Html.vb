Imports System.Net
Imports System.Text
Imports System.Text.RegularExpressions

''' <summary>Reads the text of a web page or e-book page. Tolerates broken markup.</summary>
Public Module Html
    Private ReadOnly Tag As New Regex("<!--.*?-->|<!\[CDATA\[(?<cdata>.*?)\]\]>|<[!?][^>]*>|<(?<close>/?)(?<name>[a-zA-Z][\w:.-]*)(?<attr>(?:[^>""']|""[^""]*""|'[^']*')*)>", RegexOptions.Singleline Or RegexOptions.Compiled)
    Private ReadOnly BlockTags As New HashSet(Of String) From {"p", "div", "section", "article", "h1", "h2", "h3", "h4", "h5", "h6", "li", "ul", "ol", "dl", "dt", "dd", "tr", "table", "td", "th", "blockquote", "pre", "hr", "header", "footer", "body", "figure", "figcaption", "aside", "nav", "address", "center", "main"}
    Private ReadOnly Hidden As New HashSet(Of String) From {"script", "style", "head", "svg", "math", "nav", "template", "rt", "rp", "noscript"}

    Public Function Attribute(attrs As String, name As String) As String
        Dim m = Regex.Match(attrs, "(?:^|\s)" & Regex.Escape(name) & "\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s""'>/]+))", RegexOptions.IgnoreCase)
        Return If(m.Success, WebUtility.HtmlDecode(m.Groups(1).Value & m.Groups(2).Value & m.Groups(3).Value), "")
    End Function

    ''' <param name="file">Name of the page: anchors become "file" and "file#id".</param>
    Public Function Read(source As String, Optional file As String = "") As List(Of Block)
        Dim res As New List(Of Block), sb As New StringBuilder
        Dim waiting As New List(Of String) From {file}
        Dim level = 0, skipUntil As String = Nothing, depth = 0
        Dim inline As New Stack(Of String)
        Dim flush = Sub()
                        Dim t = Regex.Replace(sb.ToString(), "[ \t\r\n\u00A0]+", " ").Trim()
                        sb.Clear()
                        If t = "" Then Return
                        res.Add(New Block With {.Text = t, .Level = level, .Anchors = waiting})
                        waiting = New List(Of String)
                    End Sub
        Dim pos = 0
        For Each m As Match In Tag.Matches(source)
            If skipUntil Is Nothing AndAlso m.Index > pos Then sb.Append(WebUtility.HtmlDecode(source.Substring(pos, m.Index - pos)))
            pos = m.Index + m.Length
            If m.Groups("cdata").Success Then
                If skipUntil Is Nothing Then sb.Append(m.Groups("cdata").Value)
                Continue For
            End If
            If Not m.Groups("name").Success Then Continue For
            Dim name = m.Groups("name").Value.ToLowerInvariant(), closing = m.Groups("close").Value = "/", attrs = m.Groups("attr").Value
            Dim selfClosed = attrs.TrimEnd().EndsWith("/"c)
            If name.Contains(":"c) Then name = name.Substring(name.IndexOf(":"c) + 1)
            If skipUntil IsNot Nothing Then
                If name = skipUntil AndAlso Not selfClosed Then
                    depth += If(closing, -1, 1)
                    If depth = 0 Then skipUntil = Nothing
                End If
                Continue For
            End If
            If Not closing Then
                If BlockTags.Contains(name) Then flush()
                Dim id = Attribute(attrs, "id")
                If id = "" AndAlso name = "a" Then id = Attribute(attrs, "name")
                If id <> "" Then waiting.Add(file & "#" & id)
                If selfClosed Then
                    If name = "br" Then sb.Append(" "c)
                    Continue For
                End If
                Dim kind = Attribute(attrs, "epub:type") & " " & Attribute(attrs, "role") & " " & Attribute(attrs, "class")
                ' note numbers inside the text, and page numbers of the printed book, are not read
                Dim note = (name = "a" OrElse name = "sup" OrElse name = "span") AndAlso Regex.IsMatch(kind, "noteref|footnote-?ref|pagebreak|page-?num", RegexOptions.IgnoreCase)
                If name = "sup" OrElse note Then
                    Dim fin = source.IndexOf("</" & m.Groups("name").Value, pos, StringComparison.OrdinalIgnoreCase)
                    If fin > 0 AndAlso Regex.IsMatch(WebUtility.HtmlDecode(Regex.Replace(source.Substring(pos, fin - pos), "<[^>]*>", "")).Trim(), "^[\[\(]?[\d*†‡ivxlc]{0,4}[\]\)]?$", RegexOptions.IgnoreCase) Then skipUntil = name : depth = 1 : Continue For
                End If
                If Hidden.Contains(name) OrElse Regex.IsMatch(Attribute(attrs, "style"), "display\s*:\s*none", RegexOptions.IgnoreCase) Then
                    If Not {"img", "br", "hr", "input", "meta", "link"}.Contains(name) Then skipUntil = name : depth = 1
                    Continue For
                End If
                If name.Length = 2 AndAlso name(0) = "h"c AndAlso name(1) >= "1"c AndAlso name(1) <= "6"c Then level = AscW(name(1)) - 48
                If name = "br" Then sb.Append(" "c)
            ElseIf BlockTags.Contains(name) Then
                flush()
                If name.Length = 2 AndAlso name(0) = "h"c AndAlso Char.IsDigit(name(1)) Then level = 0
            End If
        Next
        If skipUntil Is Nothing AndAlso pos < source.Length Then sb.Append(WebUtility.HtmlDecode(source.Substring(pos)))
        flush()
        ' anchors after the last text still have to lead somewhere
        If waiting.Count > 0 Then res.Add(New Block With {.Text = "", .Anchors = waiting})
        Return res
    End Function

    Public Function PlainText(source As String) As String
        Return Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(source, "<[^>]*>", " ")), "\s+", " ").Trim()
    End Function
End Module
