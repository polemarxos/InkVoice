Imports System.Collections.Concurrent
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>A printed line with its place on the page (y grows downwards).</summary>
Public Class Line
    Public Property Page As Integer
    Public Property Text As String
    Public Property X0 As Double
    Public Property X1 As Double
    Public Property Y0 As Double
    Public Property Y1 As Double
    Public Property Size As Double
    Public Property PageW As Double
    Public Property PageH As Double
    Public Property Ocr As Boolean
    Public Property Par As String
    Public Property Sure As Double
End Class

''' <summary>Turns printed lines into paragraphs and headings: no running titles, page numbers or footnotes.</summary>
Public Module Layout
    Private ReadOnly EndsSentence As New Regex("[.!;?…:»""\u201D)]\s*$")
    Private ReadOnly PageNumber As New Regex("^[\s\-–—\[\]().|]*(?:σελ(?:ίδα|\.)?|page|p\.)?\s*(?:\d{1,4}|[ivxlc]{1,7})(?:\s*(?:/|από|of)\s*\d{1,4})?[\s\-–—\[\]().|]*$", RegexOptions.IgnoreCase)

    Private Function Key(t As String) As String
        Return Regex.Replace(Numbers.StripAccents(t).ToUpperInvariant(), "[^\p{L}]", "")
    End Function

    Private Function Median(v As IEnumerable(Of Double), Optional at As Double = 0.5) As Double
        Dim l = v.OrderBy(Function(x) x).ToList()
        Return If(l.Count = 0, 0, l(CInt(Math.Floor((l.Count - 1) * at))))
    End Function

    Public Function ToBlocks(pages As List(Of List(Of Line)), skipNotes As Boolean) As List(Of Block)
        ' sizes are compared inside each kind: recognised lines are measured in pixels
        Dim body = MedianSize(pages)
        Dim big = Function(l As Line) l.Size > body * If(l.Ocr, 1.4, 1.17)
        Dim rims = pages.Select(Function(p) Edges(p)).ToList()
        Dim keys = rims.Select(Function(r) r.Select(Function(l) Key(l.Text)).ToList()).ToList()
        Dim res As New List(Of Block), sb As New StringBuilder, level = 0, startPage = -1
        Dim put = Sub()
                      If sb.Length > 0 Then res.Add(New Block With {.Text = Regex.Replace(sb.ToString(), "\s+", " ").Trim(), .Level = level, .Anchors = New List(Of String) From {"p" & startPage}})
                      sb.Clear()
                  End Sub
        Dim prev As Line = Nothing, prevLeft = 0.0, prevRight = 0.0
        For pageIndex = 0 To pages.Count - 1
            Dim p = pages(pageIndex)
            If p.Count = 0 Then Continue For
            Dim no = pageIndex, rim = rims(no), first = p.MinBy(Function(l) l.Y0), last = p.MaxBy(Function(l) l.Y1)
            Dim lines = p.Where(Function(l)
                                    Dim at = rim.IndexOf(l)
                                    If at < 0 OrElse big(l) Then Return True
                                    If (l Is first OrElse l Is last) AndAlso PageNumber.IsMatch(l.Text) Then Return False
                                    If l.Text.Length > 90 OrElse keys(no)(at).Length < 2 Then Return True
                                    ' a running title is on several pages close to this one, and usually stands apart from the text
                                    Dim twins = 0
                                    For q = Math.Max(0, no - 6) To Math.Min(pages.Count - 1, no + 6)
                                        If q <> no AndAlso keys(q).Any(Function(k) Alike(k, keys(no)(at))) Then twins += 1
                                    Next
                                    Return twins < If(Apart(l, p), 1, 3)
                                End Function).ToList()
            If skipNotes Then lines = WithoutNotes(lines, body)
            If lines.Count = 0 Then Continue For
            Dim long_ = lines.Where(Function(l) l.Text.Length > 25).ToList()
            Dim use = If(long_.Count >= 3, long_, lines)
            Dim left = use.GroupBy(Function(l) Math.Round(l.X0 / (body * 0.6))).OrderByDescending(Function(g) g.Count()).ThenBy(Function(g) g.Key).First().Min(Function(l) l.X0)
            Dim right = Median(use.Select(Function(l) l.X1), 0.85)
            Dim steps_ As New List(Of Double)
            For i = 1 To lines.Count - 1
                Dim d = lines(i).Y0 - lines(i - 1).Y0
                If d > 0 Then steps_.Add(d)
            Next
            Dim pitch = If(steps_.Count = 0, body * 1.4, Median(steps_))
            For i = 0 To lines.Count - 1
                Dim l = lines(i), h = big(l) AndAlso l.Text.Length < 130 AndAlso l.Text.Any(Function(c) Char.IsLetterOrDigit(c)), named = Chapters_.LooksLikeHeading(l.Text)
                Dim lvl = If(h, If(l.Size > body * 1.6, 1, 2), If(named, 2, 0))
                Dim cut As Boolean
                If prev Is Nothing Then
                    cut = True
                ElseIf lvl > 0 OrElse level > 0 Then
                    ' a long title goes on in the next line, in the same size
                    cut = Not (lvl > 0 AndAlso level > 0 AndAlso h AndAlso big(prev) AndAlso Math.Abs(l.Size - prev.Size) < prev.Size * If(l.Ocr, 0.25, 0.06) AndAlso l.Page = prev.Page AndAlso l.Y0 - prev.Y0 < l.Size * 2.4 AndAlso Not named AndAlso sb.Length < 130)
                Else
                    Dim done = EndsSentence.IsMatch(prev.Text), small = Char.IsLower(l.Text.FirstOrDefault(Function(c) Char.IsLetter(c)))
                    Dim indent = l.X0 - left > body * 0.8, same = l.Page = prev.Page
                    Dim talk = Regex.IsMatch(l.Text, "^[—–-]\s?\S") AndAlso done
                    Dim full = prev.X1 > prevRight - (prevRight - prevLeft) * 0.1
                    If small AndAlso Not done Then
                        cut = False
                    ElseIf same Then
                        Dim gap = l.Y0 - prev.Y0
                        cut = gap > pitch * 1.45 OrElse talk OrElse (done AndAlso Not full) OrElse (indent AndAlso prev.X0 - left < body * 0.8) OrElse (Math.Abs(l.Size - prev.Size) > body * If(l.Ocr, 0.5, 0.15) AndAlso Not l.Ocr) OrElse (l.Ocr AndAlso l.Par <> prev.Par AndAlso done)
                    Else
                        cut = talk OrElse (done AndAlso (indent OrElse Not full))
                    End If
                End If
                If cut Then
                    put()
                    level = lvl
                    startPage = l.Page
                End If
                Join(sb, l.Text)
                prev = l
            Next
            prevLeft = left : prevRight = right
        Next
        put()
        ' chapters that are only a number: "7"
        For Each b In res
            If b.Level > 0 AndAlso Regex.IsMatch(b.Text, "^[\s\-–—.]*(\d{1,3}|[IVXLC]{1,6})[\s\-–—.]*$") Then b.Text = Lang.T("Κεφάλαιο ", "Chapter ") & b.Text.Trim(" "c, "-"c, "–"c, "—"c, "."c)
        Next
        Return res
    End Function

    Private Function MedianSize(pages As List(Of List(Of Line))) As Double
        ' weighted by length, so that body text decides
        Dim all = pages.SelectMany(Function(p) p).OrderBy(Function(l) l.Size).ToList()
        Dim total = all.Sum(Function(l) l.Text.Length), run = 0
        For Each l In all
            run += l.Text.Length
            If run * 2 >= total Then Return Math.Max(1, l.Size)
        Next
        Return 10
    End Function

    ''' <summary>The two highest and two lowest lines of a page.</summary>
    Private Function Edges(p As List(Of Line)) As List(Of Line)
        Dim l = p.OrderBy(Function(x) x.Y0).ToList()
        Return l.Take(2).Concat(l.Skip(Math.Max(2, l.Count - 2))).ToList()
    End Function

    ''' <summary>More room to the text than between two lines of it.</summary>
    Private Function Apart(l As Line, p As List(Of Line)) As Boolean
        Dim others = p.Where(Function(x) x IsNot l AndAlso x.Text.Length > 12).ToList()
        If others.Count = 0 Then Return True
        If l.Y0 < l.PageH / 2 Then
            Dim below = others.Where(Function(x) x.Y0 > l.Y0).ToList()
            Return below.Count > 0 AndAlso below.Min(Function(x) x.Y0) - l.Y1 > l.Size * 0.7
        End If
        Dim above = others.Where(Function(x) x.Y1 < l.Y1).ToList()
        Return above.Count > 0 AndAlso l.Y0 - above.Max(Function(x) x.Y1) > l.Size * 0.7
    End Function

    Private ReadOnly TitleWords As String() = {"ΚΕΦΑΛΑΙΟ", "ΠΡΟΛΟΓΟΣ", "ΕΠΙΛΟΓΟΣ", "ΕΙΣΑΓΩΓΗ", "ΠΑΡΑΡΤΗΜΑ", "ΠΕΡΙΕΧΟΜΕΝΑ", "ΕΥΧΑΡΙΣΤΙΕΣ", "ΒΙΒΛΙΟΓΡΑΦΙΑ"}

    ''' <summary>"ΕΠΙΛΟΓΤΟΣ" is a title with one wrong letter: without this the chapter would be lost.</summary>
    Public Function MendTitle(text As String) As String
        If text.Length > 60 Then Return text
        Return Regex.Replace(text, "[Α-ΩA-Z]{7,14}", Function(m)
                                                         Dim hit = TitleWords.FirstOrDefault(Function(w) Steps(w, m.Value) <= 1)
                                                         Return If(hit, m.Value)
                                                     End Function)
    End Function

    ''' <summary>The same words, with room for mistakes of text recognition.</summary>
    Private Function Alike(a As String, b As String) As Boolean
        If a = b Then Return True
        If Math.Min(a.Length, b.Length) < 5 OrElse Math.Abs(a.Length - b.Length) > Math.Max(a.Length, b.Length) \ 5 Then Return False
        Return Steps(a, b) <= Math.Max(a.Length, b.Length) \ 5
    End Function

    ''' <summary>How many letters have to change to get from one word to the other.</summary>
    Public Function Steps(a As String, b As String) As Integer
        Dim row = Enumerable.Range(0, b.Length + 1).ToArray()
        For i = 1 To a.Length
            Dim diag = row(0)
            row(0) = i
            For k = 1 To b.Length
                Dim up = row(k)
                row(k) = Math.Min(Math.Min(up + 1, row(k - 1) + 1), diag + If(a(i - 1) = b(k - 1), 0, 1))
                diag = up
            Next
        Next
        Return row(b.Length)
    End Function

    ''' <summary>Small print at the bottom of the page that starts with a number or a star.</summary>
    Private Function WithoutNotes(lines As List(Of Line), body As Double) As List(Of Line)
        Dim small = lines.Where(Function(l) l.Size < body * If(l.Ocr, 0.86, 0.92) AndAlso l.Y0 > l.PageH * 0.45).ToList()
        Dim start = small.Where(Function(l) Regex.IsMatch(l.Text, "^\s*[\(\[]?(\d{1,3}|\*{1,3}|†)[\)\].]?\s*\S")).OrderBy(Function(l) l.Y0).FirstOrDefault()
        If start Is Nothing OrElse lines.Any(Function(l) l.Y0 > start.Y0 AndAlso l.Text.Length > 12 AndAlso Not small.Contains(l)) Then Return lines
        Return lines.Where(Function(l) l.Y0 < start.Y0 OrElse Not small.Contains(l)).ToList()
    End Function
End Module

Public Module PagesReader
    Private ReadOnly PdfGate As New Object
    Private _pdfReady As Boolean

    Public Function TessData() As String
        Return Path.Combine(Paths.Tools, "tessdata")
    End Function

    Private Class Work
        Public Page As Integer
        Public Pix As Pix
    End Class

    ''' <summary>Recognises pages on several threads. "give" hands out the pictures one by one.</summary>
    Private Function Recognise(count As Integer, give As Func(Of Integer, Pix), opt As ReadOptions, ct As CancellationToken) As List(Of Line)()
        opt.NeedOcr?.Invoke()
        Dim res(count - 1) As List(Of Line), done = 0
        Dim threads = Math.Clamp(Environment.ProcessorCount - 1, 1, 8)
        Dim engines As New ConcurrentBag(Of Ocr)
        Try
            Parallel.For(0, count, New ParallelOptions With {.MaxDegreeOfParallelism = Math.Min(threads, count), .CancellationToken = ct},
                         Sub(i)
                             Dim e As Ocr = Nothing
                             If Not engines.TryTake(e) Then e = New Ocr(TessData(), opt.OcrLanguages)
                             Try
                                 Using p = give(i)
                                     p.ForReading()
                                     res(i) = e.Read(p, i)
                                     ' shadows or crooked lines: prepare the picture and keep the better reading
                                     If Sureness(res(i)) < 82 Then
                                         p.Repair()
                                         Dim second = e.Read(p, i)
                                         If Worth(second) > Worth(res(i)) * 1.05 Then res(i) = second
                                     End If
                                     If Not opt.OcrLanguages.Contains("grc") Then
                                         For Each l In res(i) : l.Text = Layout.MendTitle(Greek.FixMixed(Greek.Monotonic(l.Text))) : Next
                                     End If
                                 End Using
                             Finally
                                 engines.Add(e)
                             End Try
                             Dim n = Interlocked.Increment(done)
                             opt.Report?.Invoke(n / CDbl(count), Lang.T($"Αναγνώριση κειμένου: σελίδα {n} από {count}", $"Text recognition: page {n} of {count}"))
                         End Sub)
        Catch ex As AggregateException
            Dim inner = ex.Flatten().InnerExceptions(0)
            If TypeOf inner Is BookException Then Throw New BookException(inner.Message, inner)
            Throw
        Finally
            For Each e In engines : e.Dispose() : Next
        End Try
        Return res
    End Function

    ''' <summary>Letters times certainty.</summary>
    Private Function Worth(l As List(Of Line)) As Double
        Return l.Sum(Function(x) x.Sure * x.Text.Length)
    End Function

    Private Function Sureness(l As List(Of Line)) As Double
        Return If(l.Count = 0, 0, Worth(l) / l.Sum(Function(x) x.Text.Length))
    End Function

    Private Sub Note(b As Book, pages As IEnumerable(Of List(Of Line)))
        Dim l = pages.SelectMany(Function(p) p).Where(Function(x) x.Ocr).ToList()
        Dim n = l.Sum(Function(x) x.Text.Length)
        If n > 0 Then b.OcrSure = l.Sum(Function(x) x.Sure * x.Text.Length) / n
    End Sub

    ' ---------- pictures ----------

    Public Function Pictures(files As IList(Of String), opt As ReadOptions, ct As CancellationToken) As Book
        If opt.Ocr = OcrMode.Never Then Throw New BookException(Lang.T("Οι εικόνες χρειάζονται αναγνώριση κειμένου (OCR), αλλά είναι κλειστή.", "Pictures need text recognition (OCR), but it is off."))
        Dim b As New Book
        ' a TIFF can hold many pages, all others hold one
        Dim list As New List(Of (File As String, Index As Integer))
        For Each f In files
            Dim n = 1
            If Path.GetExtension(f).ToLowerInvariant() Like ".tif*" Then
                Dim all = Pix.Load(f)
                n = all.Count
                For Each p In all : p.Dispose() : Next
            End If
            For i = 0 To n - 1 : list.Add((f, i)) : Next
        Next
        Using c = Pix.Load(files(0))(0)
            b.Cover = c.ToJpeg(1200)
        End Using
        Dim res = Recognise(list.Count, Function(i)
                                            Dim all = Pix.Load(list(i).File)
                                            For k = 0 To all.Count - 1
                                                If k <> list(i).Index Then all(k).Dispose()
                                            Next
                                            Return all(list(i).Index)
                                        End Function, opt, ct)
        b.OcrPages = list.Count
        Note(b, res)
        If files.Count > 1 Then b.Title = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(files(0))))
        b.Chapters = Chapters_.Build(Layout.ToBlocks(res.ToList(), opt.SkipFootnotes), Nothing, b.Title)
        Return b
    End Function

    ' ---------- PDF ----------

    Public Function Pdf(file As String, opt As ReadOptions, ct As CancellationToken) As Book
        Native.Prepare()
        Dim data = IO.File.ReadAllBytes(file)
        Dim pin = GCHandle.Alloc(data, GCHandleType.Pinned)
        Dim doc = IntPtr.Zero
        Try
            Dim count As Integer
            SyncLock PdfGate
                If Not _pdfReady Then PdfApi.FPDF_InitLibrary() : _pdfReady = True
                doc = PdfApi.FPDF_LoadMemDocument64(pin.AddrOfPinnedObject(), CType(data.Length, UIntPtr), IntPtr.Zero)
                If doc = IntPtr.Zero Then
                    If PdfApi.FPDF_GetLastError() = 4UI Then Throw New BookException(Lang.T("Το PDF έχει κωδικό και δεν ανοίγει. Αποθήκευσέ το πρώτα χωρίς κωδικό.", "The PDF has a password. Save it without a password first."))
                    Throw New InvalidDataException("PDF error " & PdfApi.FPDF_GetLastError())
                End If
                count = PdfApi.FPDF_GetPageCount(doc)
            End SyncLock
            If count = 0 Then Throw New InvalidDataException("no pages")
            Dim b As New Book With {.Title = Meta(doc, "Title"), .Author = Meta(doc, "Author")}
            Dim pages As New List(Of List(Of Line))
            For i = 0 To count - 1
                ct.ThrowIfCancellationRequested()
                pages.Add(If(opt.Ocr = OcrMode.Always, New List(Of Line), TextOf(doc, i)))
                If i Mod 20 = 0 AndAlso opt.Ocr <> OcrMode.Always Then opt.Report?.Invoke(i / CDbl(count), Lang.T($"Ανάγνωση: σελίδα {i + 1} από {count}", $"Reading: page {i + 1} of {count}"))
            Next
            If opt.Ocr <> OcrMode.Always Then FixOldGreek(pages)
            Dim need As New List(Of Integer)
            If opt.Ocr = OcrMode.Always Then
                need.AddRange(Enumerable.Range(0, count))
            ElseIf opt.Ocr = OcrMode.Auto Then
                For i = 0 To count - 1
                    If Unreadable(String.Join(" ", pages(i).Select(Function(l) l.Text))) Then need.Add(i)
                Next
                ' a few pages without text in a normal book are pictures or blanks, not scans
                If need.Count < count * 0.2 Then need.Clear()
            End If
            If need.Count > 0 Then
                Dim res = Recognise(need.Count, Function(i) Render(doc, need(i), 240), opt, ct)
                For i = 0 To need.Count - 1
                    For Each l In res(i) : l.Page = need(i) : Next
                    ' keep what the PDF had when recognition finds nothing
                    If res(i).Count > 0 OrElse opt.Ocr = OcrMode.Always Then pages(need(i)) = res(i)
                Next
                Rescale(pages)
                b.OcrPages = need.Count
                Note(b, pages)
            End If
            Dim blocks = Layout.ToBlocks(pages, opt.SkipFootnotes)
            b.Chapters = Chapters_.Build(blocks, Bookmarks(doc, blocks), If(b.Title, ""))
            Using c = Render(doc, 0, 110)
                b.Cover = c.ToJpeg(1200)
            End Using
            Return b
        Finally
            If doc <> IntPtr.Zero Then
                SyncLock PdfGate
                    PdfApi.FPDF_CloseDocument(doc)
                End SyncLock
            End If
            pin.Free()
        End Try
    End Function

    ''' <summary>Recognised pages are measured in pixels, the others in points: bring both to the same scale.</summary>
    Private Sub Rescale(pages As List(Of List(Of Line)))
        If Not pages.Any(Function(p) p.Any(Function(l) Not l.Ocr)) Then Return
        For Each l In pages.SelectMany(Function(p) p).Where(Function(x) x.Ocr)
            Dim k = 600.0 / l.PageW
            l.X0 *= k : l.X1 *= k : l.Y0 *= k : l.Y1 *= k : l.Size *= k * 1.25 : l.PageH *= k : l.PageW = 600
        Next
    End Sub

    Private Function Meta(doc As IntPtr, tag As String) As String
        SyncLock PdfGate
            Dim n = PdfApi.FPDF_GetMetaText(doc, tag, Nothing, 0)
            If n <= 2 OrElse n > 4000 Then Return ""
            Dim buf(CInt(n) - 1) As Byte
            PdfApi.FPDF_GetMetaText(doc, tag, buf, n)
            Dim t = Encoding.Unicode.GetString(buf, 0, CInt(n) - 2).Trim()
            Return If(OldGreekShare(t) > 0.4, OldToNew(t), t)
        End SyncLock
    End Function

    Private Function TextOf(doc As IntPtr, index As Integer) As List(Of Line)
        Dim res As New List(Of Line)
        SyncLock PdfGate
            Dim page = PdfApi.FPDF_LoadPage(doc, index)
            If page = IntPtr.Zero Then Return res
            Dim text = PdfApi.FPDFText_LoadPage(page)
            Try
                If text = IntPtr.Zero Then Return res
                Dim w = PdfApi.FPDF_GetPageWidthF(page), h = PdfApi.FPDF_GetPageHeightF(page)
                Dim chars As New List(Of (C As Char, X0 As Single, X1 As Single, Top As Single, Bottom As Single))
                Dim close = Sub()
                                Dim ink = chars.Where(Function(q) Not Char.IsWhiteSpace(q.C) AndAlso q.Top > q.Bottom).ToList()
                                If ink.Count > 0 Then
                                    Dim size = CDbl(ink.Select(Function(q) q.Top - q.Bottom).OrderBy(Function(v) v).ElementAt(ink.Count \ 2))
                                    Dim sb As New StringBuilder, seen = False
                                    For Each q In chars
                                        ' small digits after a word are note numbers
                                        If seen AndAlso q.Top > q.Bottom AndAlso q.Top - q.Bottom < size * 0.76 AndAlso Char.IsDigit(q.C) Then Continue For
                                        If Char.IsLetter(q.C) Then seen = True
                                        sb.Append(q.C)
                                    Next
                                    Dim t = Regex.Replace(sb.ToString(), "[ \t\u00A0]+", " ").Trim()
                                    If t <> "" Then res.Add(New Line With {.Page = index, .Text = t, .Size = size, .X0 = ink.Min(Function(q) q.X0), .X1 = ink.Max(Function(q) q.X1), .Y0 = h - ink.Max(Function(q) q.Top), .Y1 = h - ink.Min(Function(q) q.Bottom), .PageW = w, .PageH = h, .Sure = 100})
                                End If
                                chars.Clear()
                            End Sub
                For i = 0 To PdfApi.FPDFText_CountChars(text) - 1
                    Dim u = PdfApi.FPDFText_GetUnicode(text, i)
                    If u = 13 OrElse u = 10 Then
                        close()
                    ElseIf u > 0 AndAlso u < &H10000UI Then
                        Dim r As New PdfApi.RectF
                        PdfApi.FPDFText_GetLooseCharBox(text, i, r)
                        chars.Add((ChrW(CInt(u)), r.Left, r.Right, r.Top, r.Bottom))
                    End If
                Next
                close()
            Finally
                If text <> IntPtr.Zero Then PdfApi.FPDFText_ClosePage(text)
                PdfApi.FPDF_ClosePage(page)
            End Try
        End SyncLock
        Return res
    End Function

    Private Function Render(doc As IntPtr, index As Integer, dpi As Integer) As Pix
        SyncLock PdfGate
            Dim page = PdfApi.FPDF_LoadPage(doc, index)
            If page = IntPtr.Zero Then Throw New BookException(Lang.T($"Η σελίδα {index + 1} του PDF είναι χαλασμένη.", $"Page {index + 1} of the PDF is damaged."))
            Dim bmp = IntPtr.Zero
            Try
                Dim k = dpi / 72.0, pw = PdfApi.FPDF_GetPageWidthF(page), ph = PdfApi.FPDF_GetPageHeightF(page)
                ' very large page sizes would need gigabytes
                k = Math.Min(k, 4200.0 / Math.Max(1, Math.Max(pw, ph)))
                Dim w = Math.Max(1, CInt(pw * k)), h = Math.Max(1, CInt(ph * k))
                bmp = PdfApi.FPDFBitmap_Create(w, h, 0)
                If bmp = IntPtr.Zero Then Throw New OutOfMemoryException()
                PdfApi.FPDFBitmap_FillRect(bmp, 0, 0, w, h, &HFFFFFFFFUI)
                PdfApi.FPDF_RenderPageBitmap(bmp, page, 0, 0, w, h, 0, 1)
                Return Pix.FromBgra(PdfApi.FPDFBitmap_GetBuffer(bmp), w, h, PdfApi.FPDFBitmap_GetStride(bmp))
            Finally
                If bmp <> IntPtr.Zero Then PdfApi.FPDFBitmap_Destroy(bmp)
                PdfApi.FPDF_ClosePage(page)
            End Try
        End SyncLock
    End Function

    Public Function LooksLikeFile(title As String) As Boolean
        Return Regex.IsMatch(title, "\.(jpe?g|png|tiff?|bmp|pdf|djvu)$", RegexOptions.IgnoreCase) OrElse Regex.IsMatch(title, "^(?:img|image|scan|page|dsc|εικόνα|σάρωση)?[\s_-]*\d{3,}[\d\s_.:-]*$", RegexOptions.IgnoreCase) AndAlso title.Where(Function(c) Char.IsDigit(c)).Count() >= 4
    End Function

    Private Function Bookmarks(doc As IntPtr, blocks As List(Of Block)) As List(Of TocEntry)
        Dim found As New List(Of (Title As String, Page As Integer, Depth As Integer))
        SyncLock PdfGate
            Dim walk As Action(Of IntPtr, Integer) = Nothing
            walk = Sub(parent, depth)
                       Dim bm = PdfApi.FPDFBookmark_GetFirstChild(doc, parent)
                       While bm <> IntPtr.Zero AndAlso found.Count < 2000
                           Dim n = PdfApi.FPDFBookmark_GetTitle(bm, Nothing, 0), t = ""
                           If n > 2 Then
                               Dim buf(CInt(n) - 1) As Byte
                               PdfApi.FPDFBookmark_GetTitle(bm, buf, n)
                               t = Encoding.Unicode.GetString(buf, 0, CInt(n) - 2).Trim()
                               If OldGreekShare(t) > 0.4 Then t = OldToNew(t)
                           End If
                           Dim dest = PdfApi.FPDFBookmark_GetDest(doc, bm)
                           Dim p = If(dest = IntPtr.Zero, -1, PdfApi.FPDFDest_GetDestPageIndex(doc, dest))
                           If t <> "" AndAlso p >= 0 Then found.Add((t, p, depth))
                           If depth < 2 Then walk(bm, depth + 1)
                           bm = PdfApi.FPDFBookmark_GetNextSibling(doc, bm)
                       End While
                   End Sub
            walk(IntPtr.Zero, 1)
        End SyncLock
        ' names of the scanner's files ("2013_01_25_20_21_18", "IMG_0012.jpg") say nothing about the book
        If found.Where(Function(f) LooksLikeFile(f.Title)).Count() > found.Count * 0.5 Then Return Nothing
        If found.Where(Function(f) f.Depth = 1).Count() >= 5 Then found = found.Where(Function(f) f.Depth = 1).ToList()
        If found.Count < 2 Then Return Nothing
        Dim key = Function(s As String) Regex.Replace(Numbers.StripAccents(s).ToUpperInvariant(), "[^\p{L}\d]", "")
        Dim res As New List(Of TocEntry), k = 0
        For Each f In found
            Dim here = blocks.Where(Function(b) b.Anchors.Contains("p" & f.Page)).ToList(), want = key(f.Title)
            Dim hit = here.FirstOrDefault(Function(b) b.Text.Length < 200 AndAlso key(b.Text) <> "" AndAlso (key(b.Text) = want OrElse (key(b.Text).Length > 3 AndAlso (want.StartsWith(key(b.Text)) OrElse key(b.Text).StartsWith(want)))))
            If hit Is Nothing Then hit = here.FirstOrDefault()
            ' the page starts in the middle of a paragraph: the next one that starts later
            If hit Is Nothing Then hit = blocks.FirstOrDefault(Function(b) Integer.Parse(b.Anchors(0).Substring(1)) > f.Page)
            If hit Is Nothing Then Continue For
            Dim name = "b" & k
            hit.Anchors.Add(name)
            res.Add(New TocEntry With {.Title = f.Title, .Target = name})
            k += 1
        Next
        Return If(res.Count < 2, Nothing, res)
    End Function

    ' ---------- text that only looks like text ----------

    Private Function OldGreekShare(t As String) As Double
        Dim letters = t.Where(Function(c) Char.IsLetter(c) OrElse (c >= ChrW(&HB8) AndAlso c <= ChrW(&HFF))).Count()
        If letters < 4 Then Return 0
        Return t.Where(Function(c) c >= ChrW(&HB8) AndAlso c <= ChrW(&HFF)).Count() / CDbl(letters)
    End Function

    ''' <summary>"ÊåöÜëáéï" is Greek of the nineties shown with Western letters.</summary>
    Public Function OldToNew(t As String) As String
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)
        Dim west = Encoding.GetEncoding(1252), gr = Encoding.GetEncoding(1253)
        Return String.Concat(t.Select(Function(c) If(c >= ChrW(&HA1) AndAlso c <= ChrW(&HFF), gr.GetString(west.GetBytes(c.ToString())), c.ToString())))
    End Function

    Private Sub FixOldGreek(pages As List(Of List(Of Line)))
        Dim all = String.Concat(pages.SelectMany(Function(p) p).Take(3000).Select(Function(l) l.Text))
        If OldGreekShare(all) < 0.5 Then Return
        For Each l In pages.SelectMany(Function(p) p)
            If OldGreekShare(l.Text) > 0.3 Then l.Text = OldToNew(l.Text)
        Next
    End Sub

    ''' <summary>No text at all, or signs that make no words.</summary>
    Public Function Unreadable(t As String) As Boolean
        Dim ink = t.Where(Function(c) Not Char.IsWhiteSpace(c)).ToList()
        If ink.Where(Function(c) Char.IsLetter(c)).Count() < 25 Then Return True
        Dim bad = ink.Where(Function(c) c = ChrW(&HFFFD) OrElse (c >= ChrW(&HE000) AndAlso c <= ChrW(&HF8FF)) OrElse Char.IsControl(c)).Count()
        If bad > ink.Count * 0.15 Then Return True
        Dim plain = ink.Where(Function(c) Char.IsLetterOrDigit(c) OrElse (".,;:!?·…'’‘""«»()[]-–—/%&*΄" & ChrW(&H201C) & ChrW(&H201D)).Contains(c)).Count()
        If plain < ink.Count * 0.7 Then Return True
        ' real words have vowels
        Dim words = Regex.Matches(t, "\p{L}{4,}").Select(Function(m) Numbers.StripAccents(m.Value).ToUpperInvariant()).ToList()
        If words.Count < 8 Then Return False
        Return words.Where(Function(w) Not w.Any(Function(c) "AEIOUYΑΕΗΙΟΥΩАЕИОУЫЭЮЯІЪ".Contains(c))).Count() > words.Count * 0.35
    End Function
End Module
