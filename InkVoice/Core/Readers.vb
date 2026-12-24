Imports System.IO
Imports System.IO.Compression
Imports System.Net
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Xml.Linq

Public Enum OcrMode
    Auto
    Always
    Never
End Enum

Public Class ReadOptions
    Public Property Ocr As OcrMode = OcrMode.Auto
    ''' <summary>Tesseract languages, like "ell+eng".</summary>
    Public Property OcrLanguages As String = "ell+eng"
    Public Property SkipFootnotes As Boolean = True
    Public Property Report As Action(Of Double, String)
    ''' <summary>Called on a worker thread before the first page is recognised: downloads the language files.</summary>
    Public Property NeedOcr As Action
End Class

''' <summary>Opens every supported kind of book.</summary>
Public Module Reader
    Public ReadOnly Pictures As String() = {".png", ".jpg", ".jpeg", ".tif", ".tiff", ".bmp", ".webp"}
    Public ReadOnly Books As String() = {".epub", ".pdf", ".docx", ".odt", ".fb2", ".txt", ".html", ".htm", ".xhtml", ".rtf", ".md"}

    Public Function IsSupported(file As String) As Boolean
        Dim e = Path.GetExtension(file).ToLowerInvariant()
        Return Books.Contains(e) OrElse Pictures.Contains(e) OrElse file.EndsWith(".fb2.zip", StringComparison.OrdinalIgnoreCase)
    End Function

    Public Function IsPicture(file As String) As Boolean
        Return Pictures.Contains(Path.GetExtension(file).ToLowerInvariant())
    End Function

    ''' <param name="files">One file, or several pictures that are the pages of one book.</param>
    Public Function Open(files As IList(Of String), opt As ReadOptions, ct As CancellationToken) As Book
        Dim first = files(0)
        If Not File.Exists(first) Then Throw New BookException(Lang.T("Το αρχείο δεν βρέθηκε: ", "File not found: ") & first)
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)
        Dim b As Book
        Try
            If IsPicture(first) Then
                b = PagesReader.Pictures(files, opt, ct)
            Else
                Select Case Path.GetExtension(first).ToLowerInvariant()
                    Case ".epub" : b = Epub(first)
                    Case ".pdf" : b = PagesReader.Pdf(first, opt, ct)
                    Case ".docx" : b = Docx(first)
                    Case ".odt" : b = Odt(first)
                    Case ".fb2", ".zip" : b = Fb2(first)
                    Case ".html", ".htm", ".xhtml" : b = Web(first)
                    Case ".rtf" : b = FromText(Rtf(File.ReadAllBytes(first)))
                    Case ".txt", ".md" : b = FromText(Decode(File.ReadAllBytes(first)))
                    Case Else : Throw New BookException(Lang.T("Αυτός ο τύπος αρχείου δεν υποστηρίζεται.", "This file type is not supported."))
                End Select
            End If
        Catch ex As InvalidDataException
            Throw New BookException(Lang.T("Το αρχείο είναι χαλασμένο ή δεν είναι αυτό που λέει η κατάληξή του.", "The file is damaged, or is not what its extension says."), ex)
        Catch ex As Xml.XmlException
            Throw New BookException(Lang.T("Το αρχείο έχει λάθη και δεν ανοίγει.", "The file has errors and can't be opened."), ex)
        End Try
        b.Title = Clean(b.Title)
        b.Author = Clean(b.Author)
        If b.Title = "" OrElse Regex.IsMatch(b.Title, "^(untitled|microsoft word|document\d*|unknown|χωρίς τίτλο)", RegexOptions.IgnoreCase) Then
            Dim name = Path.GetFileNameWithoutExtension(first).Replace("_", " ")
            ' "1-Το-σπίτι-των-νεκρών"
            If Not name.Contains(" "c) AndAlso name.Where(Function(c) c = "-"c).Count() >= 2 Then name = name.Replace("-", " ")
            b.Title = Clean(name)
            ' "Author - Title.pdf"
            Dim m = Regex.Match(b.Title, "^(.{3,60}?)\s+[-–—]\s+(.{2,})$")
            If m.Success AndAlso b.Author = "" Then b.Author = m.Groups(1).Value : b.Title = m.Groups(2).Value
        End If
        If b.Chapters.Count = 1 AndAlso b.Chapters(0).Title = "" Then b.Chapters(0).Title = b.Title
        If b.Chapters.All(Function(c) c.Text.Trim() = "") Then
            Throw New BookException(Lang.T("Δεν βρέθηκε κείμενο σε αυτό το αρχείο.", "No text was found in this file.") & If(opt.Ocr = OcrMode.Never, " " & Lang.T("Αν είναι σκαναρισμένο, άνοιξε την αναγνώριση κειμένου (OCR).", "If it is a scan, turn on text recognition (OCR)."), ""))
        End If
        Dim sample = String.Join(" ", b.Chapters.Where(Function(c) c.Include).Select(Function(c) c.Text))
        b.Language = Languages.Detect(sample)
        Return b
    End Function

    Private Function Clean(t As String) As String
        Return Regex.Replace(If(t, ""), "\s+", " ").Trim()
    End Function

    ' ---------- text ----------

    ''' <summary>UTF-8, UTF-16, or one of the old Greek code pages.</summary>
    Public Function Decode(data As Byte()) As String
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)
        If data.Length >= 3 AndAlso data(0) = &HEF AndAlso data(1) = &HBB AndAlso data(2) = &HBF Then Return Encoding.UTF8.GetString(data, 3, data.Length - 3)
        If data.Length >= 2 AndAlso data(0) = &HFF AndAlso data(1) = &HFE Then Return Encoding.Unicode.GetString(data, 2, data.Length - 2)
        If data.Length >= 2 AndAlso data(0) = &HFE AndAlso data(1) = &HFF Then Return Encoding.BigEndianUnicode.GetString(data, 2, data.Length - 2)
        Try
            Return New UTF8Encoding(False, True).GetString(data)
        Catch ex As DecoderFallbackException
        End Try
        Dim w = Encoding.GetEncoding(1253).GetString(data), d = Encoding.GetEncoding(737).GetString(data), l = Encoding.GetEncoding(1252).GetString(data)
        ' Greek text has many more small letters than capitals and few symbols; count what makes sense
        Dim score = Function(s As String) s.Count(Function(c) "αεηιοντσρςάέήίόύώ".Contains(c)) - 3 * s.Count(Function(c) c > ChrW(127) AndAlso Not Char.IsLetter(c) AndAlso Not "«»·’–—… ".Contains(c))
        If score(d) > score(w) AndAlso score(d) > 0 Then Return d
        Return If(score(w) > data.Length \ 20, w, l)
    End Function

    Public Function FromText(text As String) As Book
        text = text.Replace(vbCrLf, vbLf).Replace(vbCr, vbLf).Replace(ChrW(12), vbLf & vbLf)
        Dim lines = text.Split(vbLf(0))
        Dim full = lines.Where(Function(l) l.Trim() <> "").ToList()
        If full.Count = 0 Then Return New Book
        Dim blocks As New List(Of Block)
        Dim blank = lines.Length - full.Count
        ' three layouts: empty lines between paragraphs, one paragraph per line, or lines cut at a fixed width
        Dim longest = full.Select(Function(l) l.Length).OrderBy(Function(n) n).ElementAt(CInt(full.Count * 0.95) - If(full.Count > 1, 1, 0))
        Dim wrapped = longest < 120 AndAlso full.Count > 8 AndAlso full.Where(Function(l) l.Length > longest * 0.7).Count() > full.Count * 0.4
        If Not wrapped AndAlso blank < full.Count \ 20 OrElse Not wrapped Then
            For Each l In full : blocks.Add(Mark(l)) : Next
        Else
            Dim sb As New StringBuilder
            Dim put = Sub()
                          If sb.Length > 0 Then blocks.Add(Mark(sb.ToString()))
                          sb.Clear()
                      End Sub
            For i = 0 To lines.Length - 1
                Dim l = lines(i).TrimEnd()
                If l.Trim() = "" Then
                    put()
                    Continue For
                End If
                If sb.Length > 0 AndAlso Regex.IsMatch(l, "^(\t| {2,})\S") AndAlso Regex.IsMatch(sb.ToString(), "[.!;?»…""]$") Then put()
                If Chapters_.LooksLikeHeading(l.Trim()) AndAlso (sb.Length = 0 OrElse Regex.IsMatch(sb.ToString(), "[.!;?»…""]$")) Then
                    put()
                    blocks.Add(Mark(l))
                    Continue For
                End If
                Join(sb, l.Trim())
            Next
            put()
        End If
        Return New Book With {.Chapters = Chapters_.Build(blocks, Nothing, "")}
    End Function

    Private Function Mark(line As String) As Block
        Dim m = Regex.Match(line, "^\s*(#{1,6})\s+(.*)$")
        If m.Success Then Return New Block With {.Text = m.Groups(2).Value.Trim(), .Level = m.Groups(1).Length}
        Return New Block With {.Text = Regex.Replace(line, "\s+", " ").Trim()}
    End Function

    ''' <summary>Adds a line to a paragraph; a word that was cut at the end of the line becomes whole again.</summary>
    Public Sub Join(sb As StringBuilder, line As String)
        If sb.Length = 0 Then
            sb.Append(line)
            Return
        End If
        Dim last = sb(sb.Length - 1)
        If (last = "-"c OrElse last = ChrW(&HAD) OrElse last = ChrW(2) OrElse last = "¬"c OrElse last = ChrW(&H2010)) AndAlso sb.Length > 1 AndAlso Char.IsLetter(sb(sb.Length - 2)) AndAlso Char.IsLower(line(0)) Then
            sb.Length -= 1
            sb.Append(line)
        Else
            sb.Append(" "c).Append(line)
        End If
    End Sub

    ' ---------- RTF ----------

    Private Function Rtf(data As Byte()) As String
        Dim s = Encoding.Latin1.GetString(data)
        If Not s.StartsWith("{\rtf") Then Throw New BookException(Lang.T("Το αρχείο δεν είναι RTF.", "The file is not RTF."))
        Dim cp = Regex.Match(s, "\\ansicpg(\d+)")
        Dim enc = Encoding.GetEncoding(If(cp.Success, Integer.Parse(cp.Groups(1).Value), 1253))
        ' a font can bring its own character set: 161 is Greek
        Dim fonts As New Dictionary(Of String, Encoding)
        For Each m As Match In Regex.Matches(s, "\{\\f(\d+)[^{}]*?\\fcharset(\d+)")
            Select Case m.Groups(2).Value
                Case "161" : fonts(m.Groups(1).Value) = Encoding.GetEncoding(1253)
                Case "204" : fonts(m.Groups(1).Value) = Encoding.GetEncoding(1251)
                Case "238" : fonts(m.Groups(1).Value) = Encoding.GetEncoding(1250)
            End Select
        Next
        Dim out As New StringBuilder, skip As New Stack(Of Boolean), hidden = False, uc = 1, eat = 0, cur = enc
        For Each m As Match In Regex.Matches(s, "\\([a-z]+)(-?\d+)? ?|\\'([0-9a-fA-F]{2})|\\([^a-z])|([{}])|[\r\n]+|([^\\{}\r\n])")
            If m.Groups(5).Success Then
                If m.Value = "{" Then
                    skip.Push(hidden)
                ElseIf skip.Count > 0 Then
                    hidden = skip.Pop()
                End If
            ElseIf m.Groups(1).Success Then
                Dim w = m.Groups(1).Value
                Select Case w
                    Case "par", "sect", "page" : If Not hidden Then out.Append(vbLf & vbLf)
                    Case "line", "tab", "cell" : If Not hidden Then out.Append(" "c)
                    Case "emdash" : If Not hidden Then out.Append("—"c)
                    Case "endash" : If Not hidden Then out.Append("–"c)
                    Case "lquote", "rquote" : If Not hidden Then out.Append("’"c)
                    Case "ldblquote" : If Not hidden Then out.Append("«"c)
                    Case "rdblquote" : If Not hidden Then out.Append("»"c)
                    Case "uc" : uc = Integer.Parse("0" & m.Groups(2).Value)
                    Case "f" : If Not fonts.TryGetValue(m.Groups(2).Value, cur) Then cur = enc
                    Case "u"
                        If Not hidden Then out.Append(ChrW(Integer.Parse(m.Groups(2).Value) And &HFFFF))
                        eat = uc
                    Case "fonttbl", "colortbl", "stylesheet", "info", "pict", "header", "footer", "headerl", "headerr", "footerl", "footerr", "footnote", "generator", "listtable", "themedata", "datastore", "xmlnstbl", "latentstyles" : hidden = True
                End Select
            ElseIf m.Groups(3).Success Then
                If eat > 0 Then
                    eat -= 1
                ElseIf Not hidden Then
                    out.Append(cur.GetString({Convert.ToByte(m.Groups(3).Value, 16)}))
                End If
            ElseIf m.Groups(4).Success Then
                If m.Groups(4).Value = "*" Then hidden = True Else If m.Groups(4).Value = "~" Then out.Append(" "c) Else If "\{}".Contains(m.Groups(4).Value) AndAlso Not hidden Then out.Append(m.Groups(4).Value)
            ElseIf m.Groups(6).Success Then
                If eat > 0 Then eat -= 1 Else If Not hidden Then out.Append(cur.GetString({CByte(AscW(m.Value(0)))}))
            End If
        Next
        Return out.ToString()
    End Function

    ' ---------- web page ----------

    Private Function Web(file As String) As Book
        Dim s = Decode(IO.File.ReadAllBytes(file))
        Dim b As New Book
        Dim t = Regex.Match(s, "<title[^>]*>(.*?)</title>", RegexOptions.Singleline Or RegexOptions.IgnoreCase)
        If t.Success Then b.Title = Html.PlainText(t.Groups(1).Value)
        b.Chapters = Chapters_.Build(Html.Read(s), Nothing, b.Title)
        Return b
    End Function

    ' ---------- EPUB ----------

    Private Function Entry(z As ZipArchive, name As String) As ZipArchiveEntry
        Return If(z.GetEntry(name), z.Entries.FirstOrDefault(Function(e) e.FullName.Equals(name, StringComparison.OrdinalIgnoreCase)))
    End Function

    Private Function Bytes(e As ZipArchiveEntry) As Byte()
        If e.Length > 200L << 20 Then Throw New InvalidDataException("entry too large")
        Using s = e.Open(), ms As New MemoryStream
            s.CopyTo(ms)
            Return ms.ToArray()
        End Using
    End Function

    Private Function XmlOf(e As ZipArchiveEntry) As XDocument
        Dim s = Decode(Bytes(e))
        s = Regex.Replace(s, "<!DOCTYPE[^>\[]*(\[.*?\])?[^>]*>", "", RegexOptions.Singleline)
        ' named entities are not known without the DTD
        s = Regex.Replace(s, "&(?!amp;|lt;|gt;|quot;|apos;|#)(\w+);", Function(m) WebUtility.HtmlDecode(m.Value).Replace("&", "&amp;"))
        Return XDocument.Parse(s.TrimStart(ChrW(&HFEFF)))
    End Function

    Public Function Resolve(baseFile As String, href As String) As String
        Dim hash = href.IndexOf("#"c)
        Dim frag = If(hash >= 0, href.Substring(hash), "")
        If hash >= 0 Then href = href.Substring(0, hash)
        href = Uri.UnescapeDataString(href).Replace("\", "/")
        If href = "" Then Return baseFile & frag
        Dim parts = If(baseFile.Contains("/"c), baseFile.Substring(0, baseFile.LastIndexOf("/"c)).Split("/"c).ToList(), New List(Of String))
        For Each p In href.Split("/"c)
            If p = ".." Then
                If parts.Count > 0 Then parts.RemoveAt(parts.Count - 1)
            ElseIf p <> "." AndAlso p <> "" Then
                parts.Add(p)
            End If
        Next
        Return String.Join("/", parts) & Uri.UnescapeDataString(frag)
    End Function

    Private Function Epub(file As String) As Book
        Using z = ZipFile.OpenRead(file)
            Dim enc = Entry(z, "META-INF/encryption.xml")
            If enc IsNot Nothing Then
                ' hidden fonts are normal, encrypted text means copy protection
                Dim locked = XmlOf(enc).Descendants().Where(Function(x) x.Name.LocalName = "CipherReference").Select(Function(x) If(CStr(x.Attribute("URI")), "")).Any(Function(u) Regex.IsMatch(u, "\.(x?html?|xml|ncx)$", RegexOptions.IgnoreCase))
                If locked Then Throw New BookException(Lang.T("Το βιβλίο έχει κλείδωμα αντιγραφής (DRM) και δεν μπορεί να διαβαστεί.", "This book is copy-protected (DRM) and can't be read."))
            End If
            Dim con = Entry(z, "META-INF/container.xml")
            Dim opfName As String = Nothing
            If con IsNot Nothing Then opfName = XmlOf(con).Descendants().Where(Function(x) x.Name.LocalName = "rootfile").Select(Function(x) CStr(x.Attribute("full-path"))).FirstOrDefault()
            Dim opfEntry = If(opfName Is Nothing, z.Entries.FirstOrDefault(Function(e) e.FullName.EndsWith(".opf", StringComparison.OrdinalIgnoreCase)), Entry(z, opfName))
            If opfEntry Is Nothing Then Throw New InvalidDataException("no package file")
            opfName = opfEntry.FullName
            Dim opf = XmlOf(opfEntry)
            Dim all = opf.Descendants().ToList()
            Dim b As New Book With {
                .Title = all.Where(Function(x) x.Name.LocalName = "title").Select(Function(x) x.Value).FirstOrDefault(),
                .Author = String.Join(", ", all.Where(Function(x) x.Name.LocalName = "creator").Select(Function(x) Clean(x.Value)).Distinct().Take(3))}
            Dim items = all.Where(Function(x) x.Name.LocalName = "item" AndAlso x.Attribute("id") IsNot Nothing AndAlso x.Attribute("href") IsNot Nothing).GroupBy(Function(x) CStr(x.Attribute("id"))).ToDictionary(Function(g) g.Key, Function(g) g.First())
            Dim pathOf = Function(x As XElement) Resolve(opfName, CStr(x.Attribute("href")))
            ' text, in reading order
            Dim blocks As New List(Of Block)
            For Each r In all.Where(Function(x) x.Name.LocalName = "itemref")
                Dim it As XElement = Nothing
                If Not items.TryGetValue(If(CStr(r.Attribute("idref")), ""), it) Then Continue For
                If CStr(r.Attribute("linear")) = "no" OrElse (If(CStr(it.Attribute("properties")), "")).Split(" "c).Contains("nav") Then Continue For
                Dim name = pathOf(it), e = Entry(z, name)
                If e Is Nothing Then Continue For
                Dim page = Html.Read(Decode(Bytes(e)), name)
                If page.Count > 0 AndAlso page(0).Text = "" AndAlso page.Count = 1 Then Continue For
                blocks.AddRange(page)
            Next
            ' table of contents: EPUB 3 first, then the older NCX
            Dim toc As New List(Of TocEntry)
            Dim nav = items.Values.FirstOrDefault(Function(x) If(CStr(x.Attribute("properties")), "").Split(" "c).Contains("nav"))
            If nav IsNot Nothing Then
                Dim name = pathOf(nav), e = Entry(z, name)
                If e IsNot Nothing Then
                    Dim s = Decode(Bytes(e))
                    Dim part = Regex.Matches(s, "<nav\b([^>]*)>(.*?)</nav>", RegexOptions.Singleline Or RegexOptions.IgnoreCase).FirstOrDefault(Function(m) Html.Attribute(m.Groups(1).Value, "epub:type") = "toc")
                    For Each m As Match In Regex.Matches(If(part Is Nothing, s, part.Groups(2).Value), "<a\b([^>]*)>(.*?)</a>", RegexOptions.Singleline Or RegexOptions.IgnoreCase)
                        Dim href = Html.Attribute(m.Groups(1).Value, "href")
                        If href <> "" Then toc.Add(New TocEntry With {.Title = Html.PlainText(m.Groups(2).Value), .Target = Resolve(name, href)})
                    Next
                End If
            End If
            If toc.Count < 2 Then
                Dim ncx = items.Values.FirstOrDefault(Function(x) CStr(x.Attribute("media-type")) = "application/x-dtbncx+xml")
                Dim e = If(ncx Is Nothing, Nothing, Entry(z, pathOf(ncx)))
                If e IsNot Nothing Then
                    toc.Clear()
                    For Each p In XmlOf(e).Descendants().Where(Function(x) x.Name.LocalName = "navPoint")
                        Dim label = p.Elements().FirstOrDefault(Function(x) x.Name.LocalName = "navLabel"), src = p.Elements().FirstOrDefault(Function(x) x.Name.LocalName = "content")
                        If label IsNot Nothing AndAlso src?.Attribute("src") IsNot Nothing Then toc.Add(New TocEntry With {.Title = Clean(label.Value), .Target = Resolve(e.FullName, CStr(src.Attribute("src")))})
                    Next
                End If
            End If
            b.Chapters = Chapters_.Build(blocks, If(toc.Count > 1, toc, Nothing), b.Title)
            ' cover
            Dim cover = items.Values.FirstOrDefault(Function(x) If(CStr(x.Attribute("properties")), "").Contains("cover-image"))
            If cover Is Nothing Then
                Dim id = all.Where(Function(x) x.Name.LocalName = "meta" AndAlso CStr(x.Attribute("name")) = "cover").Select(Function(x) CStr(x.Attribute("content"))).FirstOrDefault()
                If id IsNot Nothing Then items.TryGetValue(id, cover)
            End If
            If cover Is Nothing Then cover = items.Values.FirstOrDefault(Function(x) If(CStr(x.Attribute("media-type")), "").StartsWith("image/") AndAlso Regex.IsMatch(CStr(x.Attribute("id")) & CStr(x.Attribute("href")), "cover", RegexOptions.IgnoreCase))
            If cover IsNot Nothing AndAlso If(CStr(cover.Attribute("media-type")), "") Like "image/*" Then
                Dim e = Entry(z, pathOf(cover))
                If e IsNot Nothing AndAlso Not e.FullName.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) Then b.Cover = Bytes(e)
            End If
            Return b
        End Using
    End Function

    ' ---------- Word, LibreOffice, FictionBook ----------

    Private Function Docx(file As String) As Book
        Using z = ZipFile.OpenRead(file)
            Dim doc = Entry(z, "word/document.xml")
            If doc Is Nothing Then Throw New InvalidDataException("no document")
            ' style id -> heading level, by the built-in English name (the id itself is translated in Greek Word)
            Dim levels As New Dictionary(Of String, Integer)
            Dim st = Entry(z, "word/styles.xml")
            If st IsNot Nothing Then
                For Each s In XmlOf(st).Descendants().Where(Function(x) x.Name.LocalName = "style")
                    Dim id = Attr(s, "styleId"), name = Attr(s.Elements().FirstOrDefault(Function(x) x.Name.LocalName = "name"), "val")
                    Dim m = Regex.Match(name, "^heading (\d)$", RegexOptions.IgnoreCase)
                    If m.Success Then levels(id) = Integer.Parse(m.Groups(1).Value) Else If name.Equals("Title", StringComparison.OrdinalIgnoreCase) Then levels(id) = 1
                Next
            End If
            Dim blocks As New List(Of Block)
            For Each p In XmlOf(doc).Descendants().Where(Function(x) x.Name.LocalName = "p" AndAlso Not x.Ancestors().Any(Function(a) a.Name.LocalName = "Fallback" OrElse a.Name.LocalName = "txbxContent"))
                Dim sb As New StringBuilder
                For Each x In p.Descendants().Where(Function(q) Not q.Ancestors().TakeWhile(Function(a) a IsNot p).Any(Function(a) {"del", "txbxContent", "Fallback"}.Contains(a.Name.LocalName)))
                    Select Case x.Name.LocalName
                        Case "t" : sb.Append(x.Value)
                        Case "tab", "br", "cr" : sb.Append(" "c)
                        Case "noBreakHyphen" : sb.Append("-"c)
                    End Select
                Next
                Dim lvl = 0
                levels.TryGetValue(Attr(p.Descendants().FirstOrDefault(Function(x) x.Name.LocalName = "pStyle"), "val"), lvl)
                blocks.Add(New Block With {.Text = Clean(sb.ToString()), .Level = lvl})
            Next
            Dim b As New Book
            Dim core = Entry(z, "docProps/core.xml")
            If core IsNot Nothing Then
                Dim x = XmlOf(core)
                b.Title = x.Descendants().Where(Function(q) q.Name.LocalName = "title").Select(Function(q) q.Value).FirstOrDefault()
                b.Author = x.Descendants().Where(Function(q) q.Name.LocalName = "creator").Select(Function(q) q.Value).FirstOrDefault()
            End If
            b.Chapters = Chapters_.Build(blocks, Nothing, If(b.Title, ""))
            Return b
        End Using
    End Function

    Private Function Attr(x As XElement, name As String) As String
        Return If(x?.Attributes().FirstOrDefault(Function(a) a.Name.LocalName = name)?.Value, "")
    End Function

    Private Function Odt(file As String) As Book
        Using z = ZipFile.OpenRead(file)
            Dim doc = Entry(z, "content.xml")
            If doc Is Nothing Then Throw New InvalidDataException("no content")
            Dim blocks As New List(Of Block)
            For Each p In XmlOf(doc).Descendants().Where(Function(x) (x.Name.LocalName = "p" OrElse x.Name.LocalName = "h") AndAlso Not x.Ancestors().Any(Function(a) {"note", "tracked-changes"}.Contains(a.Name.LocalName)))
                Dim sb As New StringBuilder
                For Each n In p.DescendantNodes().Where(Function(q) Not q.Ancestors().TakeWhile(Function(a) a IsNot p).Any(Function(a) a.Name.LocalName = "note"))
                    If TypeOf n Is XText Then sb.Append(DirectCast(n, XText).Value)
                    If TypeOf n Is XElement AndAlso {"s", "tab", "line-break"}.Contains(DirectCast(n, XElement).Name.LocalName) Then sb.Append(" "c)
                Next
                Dim lvl = 0
                If p.Name.LocalName = "h" AndAlso Not Integer.TryParse(Attr(p, "outline-level"), lvl) Then lvl = 1
                blocks.Add(New Block With {.Text = Clean(sb.ToString()), .Level = lvl})
            Next
            Dim b As New Book
            Dim meta = Entry(z, "meta.xml")
            If meta IsNot Nothing Then
                Dim x = XmlOf(meta)
                b.Title = x.Descendants().Where(Function(q) q.Name.LocalName = "title").Select(Function(q) q.Value).FirstOrDefault()
                b.Author = x.Descendants().Where(Function(q) q.Name.LocalName = "initial-creator" OrElse q.Name.LocalName = "creator").Select(Function(q) q.Value).FirstOrDefault()
            End If
            b.Chapters = Chapters_.Build(blocks, Nothing, If(b.Title, ""))
            Return b
        End Using
    End Function

    Private Function Fb2(file As String) As Book
        Dim data As Byte()
        If file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) Then
            Using z = ZipFile.OpenRead(file)
                Dim e = z.Entries.FirstOrDefault(Function(x) x.FullName.EndsWith(".fb2", StringComparison.OrdinalIgnoreCase))
                If e Is Nothing Then Throw New InvalidDataException("no fb2 inside")
                data = Bytes(e)
            End Using
        Else
            data = IO.File.ReadAllBytes(file)
        End If
        Dim doc As XDocument
        Using ms As New MemoryStream(data)
            doc = XDocument.Load(ms)
        End Using
        Dim info = doc.Descendants().FirstOrDefault(Function(x) x.Name.LocalName = "title-info")
        Dim b As New Book
        If info IsNot Nothing Then
            b.Title = info.Elements().Where(Function(x) x.Name.LocalName = "book-title").Select(Function(x) x.Value).FirstOrDefault()
            b.Author = String.Join(", ", info.Elements().Where(Function(x) x.Name.LocalName = "author").Select(Function(a) String.Join(" ", a.Elements().Where(Function(x) {"first-name", "middle-name", "last-name"}.Contains(x.Name.LocalName)).Select(Function(x) x.Value.Trim()).Where(Function(x) x <> ""))))
            Dim img = Attr(info.Descendants().FirstOrDefault(Function(x) x.Name.LocalName = "image"), "href").TrimStart("#"c)
            Dim bin = doc.Descendants().FirstOrDefault(Function(x) x.Name.LocalName = "binary" AndAlso img <> "" AndAlso Attr(x, "id") = img)
            If bin IsNot Nothing Then
                Try : b.Cover = Convert.FromBase64String(bin.Value) : Catch ex As FormatException : End Try
            End If
        End If
        Dim blocks As New List(Of Block)
        Dim body = doc.Descendants().FirstOrDefault(Function(x) x.Name.LocalName = "body")
        If body Is Nothing Then Throw New InvalidDataException("no body")
        For Each x In body.Descendants().Where(Function(q) {"title", "p", "subtitle", "v", "text-author"}.Contains(q.Name.LocalName))
            If x.Name.LocalName = "title" Then
                blocks.Add(New Block With {.Text = Clean(String.Join(". ", x.Elements().Select(Function(q) q.Value.Trim()).Where(Function(q) q <> ""))), .Level = Math.Max(1, x.Ancestors().Where(Function(a) a.Name.LocalName = "section").Count())})
            ElseIf Not x.Ancestors().Any(Function(a) a.Name.LocalName = "title") Then
                blocks.Add(New Block With {.Text = Clean(String.Concat(x.DescendantNodes().OfType(Of XText).Where(Function(t) Attr(t.Parent, "type") <> "note").Select(Function(t) t.Value)))})
            End If
        Next
        b.Chapters = Chapters_.Build(blocks, Nothing, If(b.Title, ""))
        Return b
    End Function
End Module
