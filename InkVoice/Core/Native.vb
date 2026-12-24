Imports System.IO
Imports System.Reflection
Imports System.Runtime.InteropServices
Imports System.Text

''' <summary>PDFium, Tesseract and Leptonica come with the app; on Linux (tests) the system's own copies are used.</summary>
Public Module Native
    Private _ready As Boolean
    Private ReadOnly _gate As New Object

    Public Sub Prepare()
        SyncLock _gate
            If _ready Then Return
            If Not OperatingSystem.IsWindows() Then NativeLibrary.SetDllImportResolver(GetType(Native).Assembly, AddressOf Find)
            _ready = True
        End SyncLock
    End Sub

    Private Function Find(name As String, asm As Assembly, search As DllImportSearchPath?) As IntPtr
        Dim real = name
        If name.StartsWith("tesseract") Then real = "libtesseract.so.5"
        If name.StartsWith("leptonica") Then real = "liblept.so.5"
        If name = "pdfium" Then real = "libpdfium.so"
        Return NativeLibrary.Load(real, asm, search)
    End Function
End Module

Friend Module PdfApi
    Private Const D As String = "pdfium"
    <DllImport(D)> Public Sub FPDF_InitLibrary()
    End Sub
    <DllImport(D)> Public Function FPDF_LoadMemDocument64(data As IntPtr, size As UIntPtr, password As IntPtr) As IntPtr
    End Function
    <DllImport(D)> Public Sub FPDF_CloseDocument(doc As IntPtr)
    End Sub
    <DllImport(D)> Public Function FPDF_GetLastError() As UInteger
    End Function
    <DllImport(D)> Public Function FPDF_GetPageCount(doc As IntPtr) As Integer
    End Function
    <DllImport(D)> Public Function FPDF_LoadPage(doc As IntPtr, index As Integer) As IntPtr
    End Function
    <DllImport(D)> Public Sub FPDF_ClosePage(page As IntPtr)
    End Sub
    <DllImport(D)> Public Function FPDF_GetPageWidthF(page As IntPtr) As Single
    End Function
    <DllImport(D)> Public Function FPDF_GetPageHeightF(page As IntPtr) As Single
    End Function
    <DllImport(D)> Public Function FPDFText_LoadPage(page As IntPtr) As IntPtr
    End Function
    <DllImport(D)> Public Sub FPDFText_ClosePage(text As IntPtr)
    End Sub
    <DllImport(D)> Public Function FPDFText_CountChars(text As IntPtr) As Integer
    End Function
    <DllImport(D)> Public Function FPDFText_GetUnicode(text As IntPtr, i As Integer) As UInteger
    End Function
    <DllImport(D)> Public Function FPDFText_GetLooseCharBox(text As IntPtr, i As Integer, ByRef r As RectF) As Integer
    End Function
    <DllImport(D)> Public Function FPDFBitmap_Create(w As Integer, h As Integer, alpha As Integer) As IntPtr
    End Function
    <DllImport(D)> Public Function FPDFBitmap_FillRect(b As IntPtr, x As Integer, y As Integer, w As Integer, h As Integer, color As UInteger) As Integer
    End Function
    <DllImport(D)> Public Sub FPDF_RenderPageBitmap(b As IntPtr, page As IntPtr, x As Integer, y As Integer, w As Integer, h As Integer, rotate As Integer, flags As Integer)
    End Sub
    <DllImport(D)> Public Function FPDFBitmap_GetBuffer(b As IntPtr) As IntPtr
    End Function
    <DllImport(D)> Public Function FPDFBitmap_GetStride(b As IntPtr) As Integer
    End Function
    <DllImport(D)> Public Sub FPDFBitmap_Destroy(b As IntPtr)
    End Sub
    <DllImport(D)> Public Function FPDF_GetMetaText(doc As IntPtr, <MarshalAs(UnmanagedType.LPStr)> tag As String, buf As Byte(), len As UInteger) As UInteger
    End Function
    <DllImport(D)> Public Function FPDFBookmark_GetFirstChild(doc As IntPtr, bm As IntPtr) As IntPtr
    End Function
    <DllImport(D)> Public Function FPDFBookmark_GetNextSibling(doc As IntPtr, bm As IntPtr) As IntPtr
    End Function
    <DllImport(D)> Public Function FPDFBookmark_GetTitle(bm As IntPtr, buf As Byte(), len As UInteger) As UInteger
    End Function
    <DllImport(D)> Public Function FPDFBookmark_GetDest(doc As IntPtr, bm As IntPtr) As IntPtr
    End Function
    <DllImport(D)> Public Function FPDFDest_GetDestPageIndex(doc As IntPtr, dest As IntPtr) As Integer
    End Function

    <StructLayout(LayoutKind.Sequential)>
    Public Structure RectF
        Public Left As Single
        Public Top As Single
        Public Right As Single
        Public Bottom As Single
    End Structure
End Module

Friend Module TessApi
    Private Const D As String = "tesseract55"
    <DllImport(D)> Public Function TessBaseAPICreate() As IntPtr
    End Function
    <DllImport(D)> Public Sub TessBaseAPIDelete(h As IntPtr)
    End Sub
    <DllImport(D)> Public Function TessBaseAPIInit3(h As IntPtr, <MarshalAs(UnmanagedType.LPUTF8Str)> path As String, <MarshalAs(UnmanagedType.LPUTF8Str)> lang As String) As Integer
    End Function
    <DllImport(D)> Public Sub TessBaseAPISetPageSegMode(h As IntPtr, mode As Integer)
    End Sub
    <DllImport(D)> Public Function TessBaseAPISetVariable(h As IntPtr, <MarshalAs(UnmanagedType.LPStr)> name As String, <MarshalAs(UnmanagedType.LPStr)> value As String) As Integer
    End Function
    <DllImport(D)> Public Sub TessBaseAPISetImage2(h As IntPtr, pix As IntPtr)
    End Sub
    <DllImport(D)> Public Sub TessBaseAPISetSourceResolution(h As IntPtr, ppi As Integer)
    End Sub
    <DllImport(D)> Public Function TessBaseAPIRecognize(h As IntPtr, monitor As IntPtr) As Integer
    End Function
    <DllImport(D)> Public Function TessBaseAPIGetTsvText(h As IntPtr, page As Integer) As IntPtr
    End Function
    <DllImport(D)> Public Sub TessDeleteText(t As IntPtr)
    End Sub
    <DllImport(D)> Public Sub TessBaseAPIClear(h As IntPtr)
    End Sub
End Module

Friend Module LeptApi
    Private Const D As String = "leptonica-1.87.0"
    <DllImport(D)> Public Function pixReadMem(data As Byte(), size As UIntPtr) As IntPtr
    End Function
    <DllImport(D)> Public Function pixReadMemFromMultipageTiff(data As Byte(), size As UIntPtr, ByRef offset As UIntPtr) As IntPtr
    End Function
    <DllImport(D)> Public Function pixCreate(w As Integer, h As Integer, depth As Integer) As IntPtr
    End Function
    <DllImport(D)> Public Function pixGetData(p As IntPtr) As IntPtr
    End Function
    <DllImport(D)> Public Function pixGetWpl(p As IntPtr) As Integer
    End Function
    <DllImport(D)> Public Function pixGetWidth(p As IntPtr) As Integer
    End Function
    <DllImport(D)> Public Function pixGetHeight(p As IntPtr) As Integer
    End Function
    <DllImport(D)> Public Function pixConvertTo8(p As IntPtr, colormap As Integer) As IntPtr
    End Function
    <DllImport(D)> Public Function pixConvertTo32(p As IntPtr) As IntPtr
    End Function
    <DllImport(D)> Public Function pixBackgroundNormSimple(p As IntPtr, mask As IntPtr, gray As IntPtr) As IntPtr
    End Function
    <DllImport(D)> Public Function pixDeskew(p As IntPtr, reduction As Integer) As IntPtr
    End Function
    <DllImport(D)> Public Function pixScale(p As IntPtr, x As Single, y As Single) As IntPtr
    End Function
    <DllImport(D)> Public Function pixRotateOrth(p As IntPtr, quads As Integer) As IntPtr
    End Function
    <DllImport(D)> Public Function pixWriteMemJpeg(ByRef data As IntPtr, ByRef size As UIntPtr, p As IntPtr, quality As Integer, progressive As Integer) As Integer
    End Function
    <DllImport(D)> Public Sub lept_free(p As IntPtr)
    End Sub
    <DllImport(D)> Public Sub pixDestroy(ByRef p As IntPtr)
    End Sub
    <DllImport(D)> Public Function setMsgSeverity(level As Integer) As Integer
    End Function
End Module

''' <summary>A picture in Leptonica's memory. Every change frees the picture it came from.</summary>
Public Class Pix
    Implements IDisposable

    Friend Handle As IntPtr

    Friend Sub New(h As IntPtr)
        Handle = h
    End Sub

    Public ReadOnly Property Width As Integer
        Get
            Return LeptApi.pixGetWidth(Handle)
        End Get
    End Property
    Public ReadOnly Property Height As Integer
        Get
            Return LeptApi.pixGetHeight(Handle)
        End Get
    End Property

    Public Shared Function Load(file As String) As List(Of Pix)
        Native.Prepare()
        LeptApi.setMsgSeverity(6)
        Dim data = IO.File.ReadAllBytes(file), res As New List(Of Pix)
        If data.Length > 4 AndAlso ((data(0) = &H49 AndAlso data(1) = &H49) OrElse (data(0) = &H4D AndAlso data(1) = &H4D)) Then
            Dim off = UIntPtr.Zero
            Do
                Dim p = LeptApi.pixReadMemFromMultipageTiff(data, CType(data.Length, UIntPtr), off)
                If p = IntPtr.Zero Then Exit Do
                res.Add(New Pix(p))
            Loop While off <> UIntPtr.Zero AndAlso res.Count < 5000
        Else
            Dim p = LeptApi.pixReadMem(data, CType(data.Length, UIntPtr))
            If p <> IntPtr.Zero Then res.Add(New Pix(p))
        End If
        If res.Count = 0 Then Throw New BookException(Lang.T("Η εικόνα δεν ανοίγει: ", "The picture can't be opened: ") & Path.GetFileName(file))
        Dim turn = ExifTurn(data)
        If turn <> 0 Then res(0).Change(LeptApi.pixRotateOrth(res(0).Handle, turn))
        Return res
    End Function

    ''' <summary>Phones save the picture sideways and only note how it was held. Quarter turns clockwise.</summary>
    Public Shared Function ExifTurn(d As Byte()) As Integer
        If d.Length < 20 OrElse d(0) <> &HFF OrElse d(1) <> &HD8 Then Return 0
        Dim p = 2
        While p + 4 < d.Length AndAlso d(p) = &HFF
            Dim len = CInt(d(p + 2)) << 8 Or d(p + 3)
            If d(p + 1) = &HDA Then Return 0
            If d(p + 1) = &HE1 AndAlso p + 18 < d.Length AndAlso d(p + 4) = 69 AndAlso d(p + 5) = 120 Then
                Dim t = p + 10, little = d(t) = &H49
                Dim u16 = Function(o As Integer) As Integer
                              If o < 0 OrElse o + 1 >= d.Length Then Return 0
                              Return If(little, CInt(d(o)) Or CInt(d(o + 1)) << 8, CInt(d(o)) << 8 Or d(o + 1))
                          End Function
                Dim ifd = t + If(little, u16(t + 4), u16(t + 6))
                For i = 0 To u16(ifd) - 1
                    Dim e = ifd + 2 + i * 12
                    If u16(e) = &H112 Then
                        Select Case u16(e + 8)
                            Case 3 : Return 2
                            Case 6 : Return 1
                            Case 8 : Return 3
                        End Select
                        Return 0
                    End If
                Next
                Return 0
            End If
            p += 2 + len
        End While
        Return 0
    End Function

    Public Shared Function FromBgra(src As IntPtr, w As Integer, h As Integer, stride As Integer) As Pix
        Native.Prepare()
        Dim p = LeptApi.pixCreate(w, h, 32)
        If p = IntPtr.Zero Then Throw New OutOfMemoryException()
        Dim dst = LeptApi.pixGetData(p), wpl = LeptApi.pixGetWpl(p)
        Dim a(w * 4 - 1) As Byte, b(w - 1) As Integer
        For y = 0 To h - 1
            Marshal.Copy(src + y * stride, a, 0, w * 4)
            For x = 0 To w - 1
                b(x) = CInt(a(x * 4 + 2)) << 24 Or CInt(a(x * 4 + 1)) << 16 Or CInt(a(x * 4)) << 8 Or 255
            Next
            Marshal.Copy(b, 0, dst + y * wpl * 4, w)
        Next
        Return New Pix(p)
    End Function

    Private Sub Change(fresh As IntPtr)
        If fresh = IntPtr.Zero Then Return ' the step did not work on this picture: keep it as it was
        LeptApi.pixDestroy(Handle)
        Handle = fresh
    End Sub

    ''' <summary>Grey, and letters neither tiny nor huge. Tesseract does the rest best by itself.</summary>
    Public Sub ForReading()
        Change(LeptApi.pixConvertTo8(Handle, 0))
        Dim side = Math.Min(Width, Height)
        If side < 1000 Then
            Dim k = CSng(Math.Min(3.0, 1400.0 / side))
            Change(LeptApi.pixScale(Handle, k, k))
        ElseIf side > 2600 Then
            Dim k = CSng(2200.0 / side)
            Change(LeptApi.pixScale(Handle, k, k))
        End If
    End Sub

    ''' <summary>For difficult pages: evens out shadows and straightens crooked lines.</summary>
    Public Sub Repair()
        If Width < 200 OrElse Height < 200 Then Return
        Change(LeptApi.pixBackgroundNormSimple(Handle, IntPtr.Zero, IntPtr.Zero))
        Change(LeptApi.pixDeskew(Handle, 0))
    End Sub

    Public Function ToJpeg(maxSide As Integer) As Byte()
        Dim tmp = IntPtr.Zero, buf = IntPtr.Zero, size = UIntPtr.Zero
        Dim big = Math.Max(Width, Height)
        Dim k = CSng(Math.Min(1.0, maxSide / CDbl(big)))
        Dim full = LeptApi.pixConvertTo32(Handle)
        Try
            tmp = If(k < 1, LeptApi.pixScale(full, k, k), IntPtr.Zero)
            If LeptApi.pixWriteMemJpeg(buf, size, If(tmp <> IntPtr.Zero, tmp, full), 88, 0) <> 0 OrElse buf = IntPtr.Zero Then Return Nothing
            Dim r(CInt(size.ToUInt64()) - 1) As Byte
            Marshal.Copy(buf, r, 0, r.Length)
            Return r
        Finally
            If buf <> IntPtr.Zero Then LeptApi.lept_free(buf)
            If tmp <> IntPtr.Zero Then LeptApi.pixDestroy(tmp)
            If full <> IntPtr.Zero Then LeptApi.pixDestroy(full)
        End Try
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        If Handle <> IntPtr.Zero Then LeptApi.pixDestroy(Handle)
        Handle = IntPtr.Zero
    End Sub
End Class

''' <summary>One Tesseract engine. Not for use by two threads at once.</summary>
Public Class Ocr
    Implements IDisposable

    Private _h As IntPtr
    ''' <summary>The same languages without English, for books in Greek.</summary>
    Private _native As IntPtr

    Public Sub New(dataDir As String, languages As String)
        Native.Prepare()
        ' pages run in parallel, so each engine keeps to one thread
        Environment.SetEnvironmentVariable("OMP_THREAD_LIMIT", "1")
        _h = Make(dataDir, languages)
        If languages.Contains("+") Then _native = Make(dataDir, languages.Replace("+eng", ""))
    End Sub

    Private Function Make(dataDir As String, languages As String) As IntPtr
        Dim h = TessApi.TessBaseAPICreate()
        If TessApi.TessBaseAPIInit3(h, dataDir, languages) <> 0 Then
            TessApi.TessBaseAPIDelete(h)
            Dispose()
            Throw New BookException(Lang.T("Η αναγνώριση κειμένου δεν ξεκίνησε. Λείπουν τα αρχεία γλώσσας στον φάκελο: ", "Text recognition did not start. Language files are missing from: ") & dataDir)
        End If
        TessApi.TessBaseAPISetPageSegMode(h, 3)
        TessApi.TessBaseAPISetVariable(h, "debug_file", If(OperatingSystem.IsWindows(), "NUL", "/dev/null"))
        Return h
    End Function

    Public Function Read(pix As Pix, page As Integer) As List(Of Line)
        Dim words = Recognise(_h, pix)
        If _native <> IntPtr.Zero AndAlso words.Any(Function(w) IsLatin(w.Text)) AndAlso words.Any(Function(w) w.Text.Any(Function(c) Greek.IsGreek(c))) Then Settle(words, Recognise(_native, pix))
        Return ToLines(words, page, pix.Width, pix.Height)
    End Function

    Public Class Word
        Public Text As String
        Public Conf As Double
        Public Line As String
        Public Par As String
        Public X, Y, W, H As Integer
    End Class

    Private Shared Function IsLatin(t As String) As Boolean
        Return t.Any(Function(c) Char.IsLetter(c)) AndAlso Not t.Any(Function(c) Greek.IsGreek(c))
    End Function

    ''' <summary>"ypappa" or "γράμμα"? Greek words that came out in Latin letters get their second, Greek-only reading, unless that one is much less sure.</summary>
    Public Shared Sub Settle(words As List(Of Word), only As List(Of Word))
        For Each w In words.Where(Function(x) IsLatin(x.Text))
            Dim hit = only.Where(Function(o) Math.Min(o.X + o.W, w.X + w.W) - Math.Max(o.X, w.X) > 0.6 * Math.Max(o.W, w.W) AndAlso Math.Min(o.Y + o.H, w.Y + w.H) - Math.Max(o.Y, w.Y) > 0.5 * Math.Min(o.H, w.H)).FirstOrDefault()
            If hit Is Nothing Then Continue For
            Dim letters = hit.Text.Where(Function(c) Char.IsLetter(c)).ToList()
            If letters.Count = 0 OrElse letters.Any(Function(c) Not Greek.IsGreek(c)) Then Continue For
            ' a real Greek word has one accent, or is short
            Dim accents = hit.Text.Normalize(NormalizationForm.FormD).Where(Function(c) c = ChrW(&H301) OrElse c = ChrW(&H342) OrElse c = ChrW(&H300)).Count()
            Dim likely = accents = 1 OrElse letters.Count <= 3 OrElse letters.All(Function(c) Char.IsUpper(c))
            If (accents = 1 AndAlso letters.Count > 3 AndAlso hit.Conf > 30) OrElse hit.Conf >= w.Conf - If(likely, 20, -8) Then w.Text = hit.Text : w.Conf = hit.Conf
        Next
    End Sub

    Private Shared Function Recognise(h As IntPtr, pix As Pix) As List(Of Word)
        TessApi.TessBaseAPISetImage2(h, pix.Handle)
        TessApi.TessBaseAPISetSourceResolution(h, 300)
        If TessApi.TessBaseAPIRecognize(h, IntPtr.Zero) <> 0 Then Return New List(Of Word)
        Dim t = TessApi.TessBaseAPIGetTsvText(h, 0)
        If t = IntPtr.Zero Then Return New List(Of Word)
        Dim tsv = Marshal.PtrToStringUTF8(t)
        TessApi.TessDeleteText(t)
        TessApi.TessBaseAPIClear(h)
        Return Parse(tsv)
    End Function

    Public Shared Function Parse(tsv As String) As List(Of Word)
        Dim res As New List(Of Word)
        For Each row In tsv.Split(vbLf(0))
            Dim f = row.TrimEnd(vbCr(0)).Split(vbTab(0))
            If f.Length < 12 OrElse f(0) <> "5" Then Continue For
            Dim text = f(11).Trim().Replace(ChrW(&HB5), "μ"c), conf = Double.Parse(f(10), Globalization.CultureInfo.InvariantCulture)
            If text = "" OrElse conf < 12 Then Continue For
            res.Add(New Word With {.Text = text, .Conf = conf, .Line = f(2) & "." & f(3) & "." & f(4), .Par = f(2) & "." & f(3), .X = Integer.Parse(f(6)), .Y = Integer.Parse(f(7)), .W = Integer.Parse(f(8)), .H = Integer.Parse(f(9))})
        Next
        Return res
    End Function

    Public Shared Function ToLines(words As List(Of Word), page As Integer, w As Integer, h As Integer) As List(Of Line)
        Dim res As New List(Of Line)
        For Each g In words.GroupBy(Function(x) x.Line)
            Dim l = g.ToList(), n = l.Sum(Function(x) x.Text.Length)
            Dim line As New Line With {.Page = page, .Ocr = True, .PageW = w, .PageH = h, .Par = l(0).Par, .Text = String.Join(" ", l.Select(Function(x) x.Text)), .Sure = l.Sum(Function(x) x.Conf * x.Text.Length) / n,
                .X0 = l.Min(Function(x) x.X), .Y0 = l.Min(Function(x) x.Y), .X1 = l.Max(Function(x) x.X + x.W), .Y1 = l.Max(Function(x) x.Y + x.H), .Size = l.Select(Function(x) CDbl(x.H)).OrderBy(Function(v) v).ElementAt(l.Count * 3 \ 4)}
            Dim letters = line.Text.Where(Function(c) Char.IsLetterOrDigit(c)).Count()
            ' specks and picture parts come out as unsure bits of text
            If letters > 0 AndAlso Not (line.Sure < 40 AndAlso letters < 12) AndAlso line.Sure > 22 Then res.Add(line)
        Next
        Return res
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        If _h <> IntPtr.Zero Then TessApi.TessBaseAPIDelete(_h)
        If _native <> IntPtr.Zero Then TessApi.TessBaseAPIDelete(_native)
        _h = IntPtr.Zero
        _native = IntPtr.Zero
    End Sub
End Class
