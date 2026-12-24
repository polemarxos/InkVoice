Imports System.Drawing
Imports System.IO
Imports System.Threading.Tasks
Imports System.Windows.Forms

Public Class SettingsDialog
    Inherits DialogBase

    Private ReadOnly _device As New Choice, _lang As New Choice, _theme As New Choice, _ocr As New Choice, _ocrLang As New Choice, _after As New Choice
    Private ReadOnly _notes As New Switch
    Private ReadOnly _set As AppSettings

    Public Sub New(settings As AppSettings, Optional release As Func(Of Boolean) = Nothing)
        MyBase.New(Lang.T("Ρυθμίσεις", "Settings"), 600, 600)
        _set = settings
        Row(20, Lang.T("Συσκευή για τη φωνή", "Device for the voice"), _device)
        _device.Add("auto", Lang.T("Αυτόματα (κάρτα γραφικών, αν υπάρχει)", "Automatic (graphics card if there is one)"))
        For Each g In Gpu.List() : _device.Add("gpu:" & g.Name, $"{g.Name} ({g.VramGb:0.#} GB)") : Next
        _device.Add("cpu", Lang.T("Επεξεργαστής", "Processor"))
        _device.Value = settings.Device
        Row(68, Lang.T("Αναγνώριση κειμένου (OCR)", "Text recognition (OCR)"), _ocr)
        _ocr.Add("Auto", Lang.T("Μόνο όπου χρειάζεται", "Only where it is needed"))
        _ocr.Add("Always", Lang.T("Πάντα, σε όλες τις σελίδες PDF", "Always, on all PDF pages"))
        _ocr.Add("Never", Lang.T("Ποτέ", "Never"))
        _ocr.Value = settings.Ocr.ToString()
        Row(116, Lang.T("Γλώσσα σάρωσης", "Language of scans"), _ocrLang)
        _ocrLang.Add("ell+eng", Lang.T("Ελληνικά και αγγλικά", "Greek and English"))
        _ocrLang.Add("grc+ell+eng", Lang.T("Πολυτονικά, ελληνικά και αγγλικά", "Polytonic Greek, Greek and English"))
        _ocrLang.Add("eng", Lang.T("Μόνο αγγλικά", "English only"))
        _ocrLang.Value = settings.OcrLanguages
        AddLabel(Lang.T("Παράλειψη υποσημειώσεων στα PDF", "Leave out footnotes of PDFs"), 24, 171, 460, 24, False, 9.5F, True)
        _notes.IsOn = settings.SkipFootnotes
        _notes.Location = New Point(Dip(576) - _notes.Width, Dip(171))
        Body.Controls.Add(_notes)
        Row(212, Lang.T("Όταν τελειώσουν όλα", "When everything is done"), _after)
        _after.Add("nothing", Lang.T("Τίποτα", "Do nothing"))
        _after.Add("sleep", Lang.T("Αναστολή υπολογιστή", "Put the computer to sleep"))
        _after.Add("off", Lang.T("Τερματισμός υπολογιστή", "Shut the computer down"))
        _after.Value = settings.AfterAll
        Row(260, Lang.T("Γλώσσα", "Language"), _lang)
        _lang.Add("el", "Ελληνικά") : _lang.Add("en", "English")
        _lang.Value = If(Lang.Greek, "el", "en")
        Row(308, Lang.T("Εμφάνιση", "Appearance"), _theme)
        _theme.Add("dark", Lang.T("Σκούρα", "Dark")) : _theme.Add("light", Lang.T("Φωτεινή", "Light"))
        _theme.Value = If(settings.Dark, "dark", "light")
        AddLabel(Lang.T("Χώρος στον δίσκο", "Disk space"), 24, 366, 200, 24, False, 9.5F, True)
        Dim space = AddLabel(Used(), 24, 392, 552, 22, True, 9)
        Dim models As New Btn(Lang.T("Μοντέλα", "Models"), "list") With {.Location = New Point(Dip(24), Dip(422))}
        AddHandler models.Click, Sub()
                                     Using d As New ModelsDialog(release) : d.ShowDialog(Me) : End Using
                                     space.Text = Used()
                                 End Sub
        Dim open As New Btn(Lang.T("Άνοιγμα φακέλου", "Open folder"), "folder") With {.Top = Dip(422)}
        AddHandler open.Click, Sub() Shell_.Open(Paths.BaseDir)
        Dim logBtn As New Btn(Lang.T("Αντιγραφή καταγραφής", "Copy the log"), "copy") With {.Top = Dip(422)}
        logBtn.Left = Dip(576) - logBtn.Width
        open.Left = logBtn.Left - Dip(8) - open.Width
        AddHandler logBtn.Click, Sub() CopyLog(logBtn)
        Body.Controls.Add(models)
        Body.Controls.Add(open)
        Body.Controls.Add(logBtn)
        AddLabel("InkVoice " & GetType(SettingsDialog).Assembly.GetName().Version.ToString(3) & Lang.T(" · όλα γίνονται στον υπολογιστή σου", " · everything runs on your computer"), 24, 472, 552, 22, True, 9)
        AddLabel(Lang.T("Φωνές: Supertonic 3 (Open RAIL-M), VoxCPM2 (Apache 2.0). Σκηνοθέτης: Gemma 4. OCR: Tesseract. Ήχος: FFmpeg.", "Voices: Supertonic 3 (Open RAIL-M), VoxCPM2 (Apache 2.0). Director: Gemma 4. OCR: Tesseract. Audio: FFmpeg."), 24, 494, 552, 36, True, 9)
        AddButton(Lang.T("Αποθήκευση", "Save"), Look.Primary, DialogResult.OK)
        AddButton(Lang.T("Άκυρο", "Cancel"), Look.Normal, DialogResult.Cancel)
    End Sub

    Private Shared Function Used() As String
        Dim size = Function(d As String) Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Sum(Function(f) New FileInfo(f).Length)
        Return Lang.T($"Μοντέλα και εργαλεία: {Fmt.Bytes(size(Paths.Tools))} · Μισοτελειωμένα: {Fmt.Bytes(size(Paths.Work))}", $"Models and tools: {Fmt.Bytes(size(Paths.Tools))} · Unfinished parts: {Fmt.Bytes(size(Paths.Work))}")
    End Function

    ''' <summary>The whole log as text on the clipboard.</summary>
    Private Shared Sub CopyLog(b As Btn)
        Try
            Clipboard.SetDataObject(If(File.Exists(Log.FilePath), File.ReadAllText(Log.FilePath), "-"), True, 5, 100)
            b.Text = Lang.T("Αντιγράφηκε", "Copied")
            b.IconName = "check"
        Catch ex As Exception When TypeOf ex Is Runtime.InteropServices.ExternalException OrElse TypeOf ex Is IOException
            Log.Write("The log could not be copied", ex)
            Shell_.Open(Log.FilePath)
        End Try
        b.Invalidate()
    End Sub

    Private Sub Row(y As Integer, caption As String, c As Choice)
        AddLabel(caption, 24, y + 7, 204, 24, False, 9.5F, True)
        c.Bounds = New Rectangle(Dip(232), Dip(y), Dip(344), Dip(36))
        Body.Controls.Add(c)
    End Sub

    ''' <summary>True when the window has to be rebuilt (language or theme).</summary>
    Public Function Apply() As Boolean
        Dim rebuild = (_lang.Value = "el") <> Lang.Greek OrElse (_theme.Value = "dark") <> Theme.Dark
        _set.Device = _device.Value
        _set.Ocr = [Enum].Parse(Of OcrMode)(_ocr.Value)
        _set.OcrLanguages = _ocrLang.Value
        _set.SkipFootnotes = _notes.IsOn
        _set.AfterAll = _after.Value
        _set.Language = _lang.Value
        _set.Dark = _theme.Value = "dark"
        _set.Save()
        Return rebuild
    End Function
End Class

''' <summary>All models and tools that were downloaded, with their size, and a button to delete each.</summary>
Public Class ModelsDialog
    Inherits DialogBase

    Private ReadOnly _release As Func(Of Boolean)
    Private ReadOnly _total As Label

    ''' <param name="release">Closes the models that are in memory; False while they are needed.</param>
    Public Sub New(release As Func(Of Boolean))
        MyBase.New(Lang.T("Μοντέλα", "Models"), 640, 88 + ModelInfo.All().Count * 56 + 64)
        _release = release
        _total = AddLabel("", 24, 16, 592, 22, True, 9)
        Dim y = 48
        For Each m In ModelInfo.All()
            Dim model = m
            AddLabel(m.Name, 24, y, 380, 22, False, 10, True)
            AddLabel(m.Use, 24, y + 22, 400, 20, True, 9)
            Dim size = AddLabel("", 430, y + 11, 78, 22, False, 9.5F)
            size.TextAlign = ContentAlignment.TopRight
            Dim b As New Btn(Lang.T("Διαγραφή", "Delete")) With {.Top = Dip(y + 4)}
            b.Left = Dip(616) - b.Width
            Dim show = Sub()
                           Dim n = model.Size
                           size.Text = If(n = 0, "–", Fmt.Bytes(n))
                           b.Enabled = n > 0
                       End Sub
            AddHandler b.Click, Sub()
                                    If Not MsgDialog.Ask(Me, Lang.T("Διαγραφή: ", "Delete: ") & model.Name, Lang.T("Αν χρειαστεί ξανά, θα κατέβει από την αρχή.", "It will be downloaded again when it is needed."), Lang.T("Διαγραφή", "Delete")) Then Return
                                    Remove(model)
                                    show()
                                    Total()
                                End Sub
            Body.Controls.Add(b)
            show()
            y += 56
        Next
        Total()
        AddButton(Lang.T("Κλείσιμο", "Close"), Look.Normal, DialogResult.Cancel)
    End Sub

    Private Sub Total()
        _total.Text = Lang.T("Όλα μαζί: ", "All together: ") & Fmt.Bytes(ModelInfo.All().Sum(Function(m) m.Size)) & Lang.T(" στον φάκελο tools", " in the tools folder")
    End Sub

    Private Sub Remove(m As ModelInfo)
        If _release IsNot Nothing AndAlso Not _release() Then
            MsgDialog.Info(Me, Lang.T("Χρησιμοποιείται τώρα", "In use now"), Lang.T("Διάγραψέ το όταν τελειώσει ή σταματήσει η μετατροπή.", "Delete it when the conversion has finished or stopped."))
            Return
        End If
        Try
            Cursor = Cursors.WaitCursor
            If Not m.Delete() Then MsgDialog.Info(Me, Lang.T("Χρησιμοποιείται ακόμα", "Still in use"), Lang.T("Κλείσε και άνοιξε ξανά το InkVoice, και διάγραψέ το πριν ξεκινήσεις κάτι άλλο.", "Close InkVoice, open it again, and delete it before you start anything else."))
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Log.Write(m.Name & " could not be deleted", ex)
            MsgDialog.Fail(Me, Lang.T("Δεν διαγράφηκε", "Not deleted"), ex.Message)
        Finally
            Cursor = Cursors.Default
        End Try
    End Sub
End Class

Public Module Shell_
    Public Sub Open(path As String)
        Try
            Process.Start(New ProcessStartInfo(path) With {.UseShellExecute = True})?.Dispose()
        Catch ex As Exception
            Log.Write("Could not open " & path, ex)
        End Try
    End Sub

    Public Sub Show(file As String)
        Try
            Process.Start("explorer.exe", "/select,""" & file & """")?.Dispose()
        Catch ex As Exception
            Log.Write("Could not show " & file, ex)
        End Try
    End Sub
End Module

''' <summary>The user's own pronunciations, one per line: "written = spoken".</summary>
Public Class SayingsDialog
    Inherits DialogBase

    Private ReadOnly _list As TextBox, _try As TextBox, _result As Label

    Public Sub New(settings As AppSettings, example As String, Optional language As String = "el")
        MyBase.New(Lang.T("Λεξικό προφοράς", "Pronunciation"), 600, 520)
        AddLabel(Lang.T("Γράψε μία λέξη σε κάθε γραμμή: πρώτα όπως είναι στο βιβλίο, μετά = και πώς θέλεις να ακούγεται.", "Write one word per line: first as it is in the book, then = and how it should sound."), 24, 16, 552, 42, True)
        _list = Field(62, 210, True)
        _list.Text = String.Join(vbCrLf, settings.Sayings.Select(Function(s) s.Written & " = " & s.Spoken))
        If _list.Text = "" Then _list.PlaceholderText = Lang.T("Shakespeare = Σέξπιρ", "Dr. = Doctor")
        AddLabel(Lang.T("Δοκιμή: γράψε μια πρόταση", "Try it: write a sentence"), 24, 284, 552, 22, False, 9.5F, True)
        _try = Field(308, 34, False)
        _try.Text = example
        AddLabel(Lang.T("Θα διαβαστεί έτσι:", "It will be read like this:"), 24, 354, 552, 20, True, 9)
        _result = AddLabel("", 24, 376, 552, 72, False, 10)
        _result.AutoEllipsis = True
        Dim refresh_ = Sub()
                           _result.Text = New Script(language, {_try.Text}, Parse()).Spoken(_try.Text)
                       End Sub
        AddHandler _list.TextChanged, Sub() refresh_()
        AddHandler _try.TextChanged, Sub() refresh_()
        refresh_()
        AddButton(Lang.T("Αποθήκευση", "Save"), Look.Primary, DialogResult.OK)
        AddButton(Lang.T("Άκυρο", "Cancel"), Look.Normal, DialogResult.Cancel)
        AcceptButton = Nothing
    End Sub

    Private Function Field(y As Integer, h As Integer, many As Boolean) As TextBox
        Dim frame As New Panel With {.BackColor = Theme.Raised, .Bounds = New Rectangle(Dip(24), Dip(y), Dip(552), Dip(h)), .Padding = New Padding(Dip(10), Dip(7), Dip(4), Dip(5))}
        Dim t As New TextBox With {.Multiline = many, .AcceptsReturn = many, .BorderStyle = BorderStyle.None, .BackColor = Theme.Raised, .ForeColor = Theme.Ink, .Font = Theme.F(10.5F), .Dock = DockStyle.Fill, .ScrollBars = If(many, ScrollBars.Vertical, ScrollBars.None)}
        AddHandler t.HandleCreated, Sub() Theme.Native(t)
        frame.Controls.Add(t)
        Body.Controls.Add(frame)
        Return t
    End Function

    Public Function Parse() As List(Of Saying)
        Dim res As New List(Of Saying)
        For Each l In _list.Lines
            Dim i = l.IndexOf("="c)
            If i > 0 AndAlso l.Substring(0, i).Trim() <> "" Then res.Add(New Saying With {.Written = l.Substring(0, i).Trim(), .Spoken = l.Substring(i + 1).Trim()})
        Next
        Return res
    End Function
End Class

''' <summary>Counts down before the computer goes off, so that someone at the desk can stop it.</summary>
Public Class CountdownDialog
    Inherits DialogBase

    Private _left As Integer = 60
    Private ReadOnly _text As Label
    Private ReadOnly _timer As New Timer With {.Interval = 1000}

    Public Sub New(off As Boolean)
        MyBase.New("InkVoice", 460, 190)
        AddLabel(If(off, Lang.T("Ο υπολογιστής θα τερματιστεί", "The computer will shut down"), Lang.T("Ο υπολογιστής θα μπει σε αναστολή", "The computer will go to sleep")), 24, 24, 412, 28, False, 12, True)
        _text = AddLabel("", 24, 60, 412, 24, True)
        AddButton(Lang.T("Ακύρωση", "Cancel"), Look.Primary, DialogResult.Cancel)
        Dim show_ = Sub() _text.Text = Lang.T($"Όλα τα βιβλία τελείωσαν. Σε {_left} δευτερόλεπτα.", $"All books are done. In {_left} seconds.")
        show_()
        AddHandler _timer.Tick, Sub()
                                    _left -= 1
                                    show_()
                                    If _left <= 0 Then _timer.Stop() : DialogResult = DialogResult.OK
                                End Sub
        AddHandler Shown, Sub() _timer.Start()
        AddHandler FormClosed, Sub() _timer.Dispose()
    End Sub
End Class
