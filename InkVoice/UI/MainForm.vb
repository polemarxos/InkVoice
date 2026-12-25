Imports System.Drawing
Imports System.IO
Imports System.Media
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>Books on the left, chapters and text in the middle, voice and output on the right, start button below.</summary>
Public Class MainForm
    Inherits Form

    Private ReadOnly _set As AppSettings
    Private ReadOnly _work As Worker
    Public Property Rebuild As Boolean

    Private ReadOnly _top As New Panel, _left As New Panel, _mid As New Panel, _right As New Panel, _foot As New Panel
    Private ReadOnly _add, _addDir, _words, _gear As Btn
    Private ReadOnly _books As New BookList
    Private ReadOnly _booksHead As Label
    Private ReadOnly _empty As New EmptyView

    Private ReadOnly _title, _author As TextBox
    Private ReadOnly _cover As New PictureBox
    Private ReadOnly _bookLang As New Choice
    Private ReadOnly _info As Label
    Private ReadOnly _chapters As New ChapterList
    Private ReadOnly _chHead, _textHead As Label
    Private ReadOnly _all As Btn, _listen As Btn, _roles As Btn
    Private _direction As DirectionDialog
    Private _hint As String = ""
    Private _listening As Listening
    Private ReadOnly _watch As New System.Windows.Forms.Timer With {.Interval = 60}
    Private _card As GpuInfo
    Private ReadOnly _textFrame As New Panel
    Private ReadOnly _text As New TextBox
    Private ReadOnly _wait As Label

    Private ReadOnly _own As New Switch
    Private ReadOnly _voice As New Choice, _quality As New Choice, _format As New Choice, _rate As New Choice
    Private ReadOnly _sample As Btn
    Private ReadOnly _speed As New Slider, _pauses As New Slider
    Private ReadOnly _titles As New Switch
    Private ReadOnly _folder As Label, _browse As Btn, _beside As Btn

    Private ReadOnly _start, _pause, _stop As Btn
    Private ReadOnly _status, _detail As Label
    Private ReadOnly _bar As New ThinBar
    Private _fraction As Double

    Private ReadOnly _meter As New Meter
    Private ReadOnly _tick As New System.Windows.Forms.Timer With {.Interval = 1200}
    Private ReadOnly _tips As New ToolTip
    Private _job As Job, _chapter As Chapter, _filling As Boolean, _dirty As Boolean
    Private _player As SoundPlayer, _playing As Btn, _playTurn As Integer
    Private _playStop As New CancellationTokenSource
    Private _ended As String = ""
    Private _updating As Boolean

    Public Sub New(settings As AppSettings, worker As Worker)
        _set = settings
        _work = worker
        AutoScaleMode = AutoScaleMode.None
        Text = "InkVoice"
        Icon = Theme.AppIcon()
        Font = Theme.F(9.5F)
        BackColor = Theme.Back
        ForeColor = Theme.Ink
        DoubleBuffered = True
        AllowDrop = True
        KeyPreview = True
        StartPosition = FormStartPosition.CenterScreen
        MinimumSize = New Size(Dip(1080), Dip(718))
        Dim area = Screen.PrimaryScreen.WorkingArea
        Size = New Size(Math.Min(area.Width, If(settings.WindowW > 0, settings.WindowW, Dip(1320))), Math.Min(area.Height, If(settings.WindowH > 0, settings.WindowH, Dip(840))))
        If settings.Maximized Then WindowState = FormWindowState.Maximized

        For Each p In {_top, _left, _mid, _right, _foot}
            p.BackColor = Theme.Panel
            Controls.Add(p)
        Next
        _mid.BackColor = Theme.Back

        ' top
        AddHandler _top.Paint, Sub(s, e)
                                   Using l = Theme.Logo(Dip(32)) : e.Graphics.DrawImageUnscaled(l, Dip(16), Dip(12)) : End Using
                                   Theme.Text(e.Graphics, "InkVoice", Theme.F(13, True), New Rectangle(Dip(58), 0, Dip(180), Dip(56)), Theme.Ink, LeftText)
                               End Sub
        _add = Put(_top, New Btn(Lang.T("Προσθήκη βιβλίων", "Add books"), "plus", Look.Primary), Sub() PickFiles())
        _addDir = Put(_top, New Btn(Lang.T("Προσθήκη φακέλου", "Add a folder"), "folder"), Sub() PickFolder())
        _words = Put(_top, New Btn(Lang.T("Λεξικό προφοράς", "Pronunciation"), "words"), Sub() EditWords())
        _gear = Put(_top, New Btn(Lang.T("Ρυθμίσεις", "Settings"), "gear"), Sub() OpenSettings())

        ' left
        _booksHead = Head(_left, Lang.T("Βιβλία", "Books"))
        _left.Controls.Add(_books)
        AddHandler _books.SelectedIndexChanged, Sub() If Not _filling Then Choose(Picked(Of Job)(_books))
        AddHandler _books.RemoveClicked, Sub(j) RemoveJob(j)
        AddHandler _books.MouseUp, Sub(s, e) If e.Button = MouseButtons.Right AndAlso Picked(Of Job)(_books) IsNot Nothing Then BookMenu(Picked(Of Job)(_books), e.Location)
        AddHandler _books.DoubleClick, Sub() If _job?.State = JobState.Done Then ShowResult(_job)

        ' middle
        _cover.BackColor = Theme.Back
        AddHandler _cover.Paint, Sub(s, e) If _cover.Image Is Nothing Then Pictures.Draw(e.Graphics, Nothing, _cover.ClientRectangle, "")
        _mid.Controls.Add(_cover)
        _title = Edit(_mid, Theme.F(14, True))
        _title.PlaceholderText = Lang.T("Τίτλος", "Title")
        _author = Edit(_mid, Theme.F(10.5F))
        _author.PlaceholderText = Lang.T("Συγγραφέας", "Author")
        AddHandler _title.TextChanged, Sub() Named()
        AddHandler _author.TextChanged, Sub() Named()
        For Each l In Languages.All : _bookLang.Add(l.Code, If(Lang.Greek, l.El, l.En)) : Next
        AddHandler _bookLang.Changed, Sub() Named()
        _mid.Controls.Add(_bookLang)
        _tips.SetToolTip(_bookLang, Lang.T("Γλώσσα ανάγνωσης", "Reading language"))
        _roles = Put(_mid, New Btn(Lang.T("Σκηνοθεσία", "Direction"), "masks"), Sub() Direct())
        _tips.SetToolTip(_roles, Lang.T("Ποιος μιλάει, με ποια φωνή και πώς", "Who speaks, with which voice and how"))
        _info = New Label With {.AutoSize = False, .UseMnemonic = False, .AutoEllipsis = True, .ForeColor = Theme.Dim_, .Font = Theme.F(9), .BackColor = Theme.Back}
        _mid.Controls.Add(_info)
        _chHead = Head(_mid, Lang.T("Κεφάλαια", "Chapters"))
        _all = Put(_mid, New Btn(Lang.T("Όλα", "All"), Nothing, Look.Ghost), Sub() TickAll())
        _chapters.Options = Function() _work.OptionsOf(_job)
        _mid.Controls.Add(_chapters)
        AddHandler _chapters.SelectedIndexChanged, Sub() If Not _filling Then ChooseChapter(Picked(Of Chapter)(_chapters))
        AddHandler _chapters.Ticked, Sub()
                                         _dirty = True
                                         ShowInfo()
                                         _books.Redraw(_books.SelectedIndex)
                                     End Sub
        AddHandler _chapters.DoubleClick, Sub() RenameChapter()
        _textHead = Head(_mid, "")
        _textHead.AutoEllipsis = True
        _listen = Put(_mid, New Btn(Lang.T("Άκουσε", "Listen"), "play"), Sub() ListenHere())
        _tips.SetToolTip(_listen, Lang.T("Διαβάζει από τον δείκτη, ή ό,τι έχεις επιλέξει", "Reads from the cursor, or what you selected"))
        _textFrame.BackColor = Theme.Panel
        _textFrame.Padding = New Padding(Dip(14), Dip(12), Dip(4), Dip(8))
        _text.Multiline = True
        _text.MaxLength = 0
        _text.BorderStyle = BorderStyle.None
        _text.BackColor = Theme.Panel
        _text.ForeColor = Theme.Ink
        _text.Font = Theme.F(11)
        _text.ScrollBars = ScrollBars.Vertical
        _text.Dock = DockStyle.Fill
        AddHandler _text.HandleCreated, Sub() Theme.Native(_text)
        AddHandler _text.TextChanged, Sub() If Not _filling Then _dirty = True
        _textFrame.Controls.Add(_text)
        _mid.Controls.Add(_textFrame)
        _wait = New Label With {.AutoSize = False, .UseMnemonic = False, .TextAlign = ContentAlignment.MiddleCenter, .ForeColor = Theme.Dim_, .Font = Theme.F(12), .BackColor = Theme.Back}
        _mid.Controls.Add(_wait)
        Controls.Add(_empty)
        AddHandler _empty.Click, Sub() PickFiles()

        ' right
        Caption(_right, Lang.T("Φωνή", "Voice"), 16)
        _voice.Font = Theme.F(9.5F)

        _right.Controls.Add(_voice)
        _sample = Put(_right, New Btn("", "play"), Sub() ListenSample())
        _tips.SetToolTip(_sample, Lang.T("Άκουσε ένα δείγμα", "Hear a sample"))
        _speed.Caption = Lang.T("Ταχύτητα", "Speed") : _speed.Minimum = 0.7 : _speed.Maximum = 1.5 : _speed.StepSize = 0.05 : _speed.Format = Function(v) v.ToString("0.00") & "×"
        _pauses.Caption = Lang.T("Παύσεις", "Pauses") : _pauses.Minimum = 0.5 : _pauses.Maximum = 2 : _pauses.StepSize = 0.1 : _pauses.Format = Function(v) v.ToString("0.0") & "×"
        _right.Controls.Add(_speed) : _right.Controls.Add(_pauses)
        Caption(_right, Lang.T("Αφήγηση", "Narration"), 160)
        _quality.Add("5", Lang.T("Γρήγορη", "Fast")) : _quality.Add("8", Lang.T("Κανονική", "Normal")) : _quality.Add("14", Lang.T("Κορυφαία (πιο αργή)", "Best (slower)")) : _quality.Add("live", Lang.T("Ζωντανή, με ρόλους", "Live, with roles"))
        _tips.SetToolTip(_quality, Lang.T("Ζωντανή: ο αφηγητής ζει την ιστορία και κάθε χαρακτήρας έχει δική του φωνή. Θέλει κάρτα γραφικών και πολύ περισσότερο χρόνο.", "Live: the narrator lives the story and every character has a voice. Needs a graphics card and much more time."))
        _right.Controls.Add(_quality)
        Caption(_right, Lang.T("Αρχείο", "File"), 232)
        _format.Add("m4b", Lang.T("M4B – ένα αρχείο με κεφάλαια", "M4B – one file with chapters")) : _format.Add("mp3", Lang.T("MP3 – ένα ανά κεφάλαιο", "MP3 – one per chapter")) : _format.Add("mp3one", Lang.T("MP3 – ένα αρχείο", "MP3 – one file"))
        _right.Controls.Add(_format)
        For Each k In {64, 96, 128, 192} : _rate.Add(k.ToString(), k & " kbps") : Next
        _right.Controls.Add(_rate)
        Caption(_right, Lang.T("Ανάγνωση τίτλων", "Read the titles"), 350)
        _right.Controls.Add(_titles)
        Caption(_right, Lang.T("Μόνο για αυτό το βιβλίο", "Only for this book"), 384)
        _right.Controls.Add(_own)
        _tips.SetToolTip(_own, Lang.T("Κλειστό: οι ρυθμίσεις ισχύουν για όλα τα βιβλία", "Off: the settings are for all books"))
        Caption(_right, Lang.T("Αποθήκευση σε", "Save to"), 424)
        _folder = New Label With {.AutoSize = False, .AutoEllipsis = True, .UseMnemonic = False, .ForeColor = Theme.Dim_, .Font = Theme.F(9)}
        _right.Controls.Add(_folder)
        _browse = Put(_right, New Btn(Lang.T("Αλλαγή", "Change"), "folder"), Sub() PickOutput())
        _beside = Put(_right, New Btn(Lang.T("Δίπλα στο βιβλίο", "Next to the book")), Sub()
                                                                                       _set.SaveFolder = ""
                                                                                       _set.Save()
                                                                                       ShowFolder()
                                                                                   End Sub)
        For Each c In {_voice, _quality, _format, _rate}
            AddHandler c.Changed, Sub() ReadOptions_()
        Next
        For Each s In {_speed, _pauses}
            AddHandler s.Moved, Sub() ReadOptions_()
        Next
        AddHandler _titles.Toggled, Sub() ReadOptions_()
        AddHandler _own.Toggled, Sub()
                                     If _job Is Nothing Then _own.IsOn = False : Return
                                     _job.Options = If(_own.IsOn, _set.Make.Copy(), Nothing)
                                     _work.Save()
                                     ShowOptions()
                                 End Sub

        ' foot
        _start = Put(_foot, New Btn(Lang.T("Δημιουργία audiobook", "Make audiobooks"), "play", Look.Primary) With {.Height = Dip(44), .Font = Theme.F(11, True)}, Sub() StartAll())
        _start.Fit()
        _pause = Put(_foot, New Btn(Lang.T("Παύση", "Pause"), "pause") With {.Height = Dip(44)}, Sub() _work.Pause(Not _work.Paused))
        _stop = Put(_foot, New Btn(Lang.T("Διακοπή", "Stop"), "stop") With {.Height = Dip(44)}, Sub()
                                                                                                   _stop.Enabled = False
                                                                                                   _work.StopAll()
                                                                                               End Sub)
        _foot.Controls.Add(_meter)
        _status = New Label With {.AutoSize = False, .AutoEllipsis = True, .UseMnemonic = False, .Font = Theme.F(10, True)}
        _detail = New Label With {.AutoSize = False, .AutoEllipsis = True, .UseMnemonic = False, .Font = Theme.F(9), .ForeColor = Theme.Dim_}
        AddHandler _watch.Tick, Sub()
                                    If _listening Is Nothing Then Return
                                    Dim n = _listening.Now()
                                    ' the text only when it changes, the bar all the time
                                    If n.Text <> _hint Then Hint(n.Text) : Return
                                    If Not _work.Running Then _bar.Share = n.Share
                                    _direction?.Hint(n.Text, n.Share)
                                End Sub
        _foot.Controls.Add(_status) : _foot.Controls.Add(_detail) : _foot.Controls.Add(_bar)

        AddHandler _work.Changed, AddressOf WorkChanged
        AddHandler _work.Finished, AddressOf WorkFinished
        AddHandler _work.Directed, AddressOf WorkDirected
        AddHandler _tick.Tick, Sub()
                                   Keep()
                                   If WindowState <> FormWindowState.Minimized Then _meter.Read(MeterCard())
                               End Sub
        _meter.Read(MeterCard())
        _tick.Start()
        FillBooks()
        ShowOptions()
        Arrange()
    End Sub

    ' ---------- building blocks ----------

    Private Function Put(parent As Control, b As Btn, click As Action) As Btn
        parent.Controls.Add(b)
        AddHandler b.Click, Sub() click()
        Return b
    End Function

    ''' <summary>The chosen row; safe while the list is being filled.</summary>
    Private Shared Function Picked(Of TItem As Class)(l As ListBox) As TItem
        Dim i = l.SelectedIndex
        Return If(i < 0 OrElse i >= l.Items.Count, Nothing, TryCast(l.Items(i), TItem))
    End Function

    Private Shared Function Head(parent As Control, text As String) As Label
        Dim l As New Label With {.Text = text, .AutoSize = False, .UseMnemonic = False, .Font = Theme.F(10.5F, True), .ForeColor = Theme.Ink, .TextAlign = ContentAlignment.MiddleLeft, .BackColor = parent.BackColor}
        parent.Controls.Add(l)
        Return l
    End Function

    Private Shared Sub Caption(parent As Control, text As String, y As Integer)
        parent.Controls.Add(New Label With {.Text = text, .AutoSize = False, .UseMnemonic = False, .Font = Theme.F(9, True), .ForeColor = Theme.Ink, .Bounds = New Rectangle(Dip(18), Dip(y), Dip(220), Dip(22))})
    End Sub

    Private Shared Function Edit(parent As Control, f As Font) As TextBox
        Dim t As New TextBox With {.BorderStyle = BorderStyle.None, .BackColor = Theme.Back, .ForeColor = Theme.Ink, .Font = f}
        parent.Controls.Add(t)
        Return t
    End Function

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        Theme.TitleBar(Me)
    End Sub

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        If _start IsNot Nothing Then Arrange()
    End Sub

    Private Sub Arrange()
        If WindowState = FormWindowState.Minimized Then Return
        SuspendLayout()
        Dim w = ClientSize.Width, h = ClientSize.Height, gap = Dip(1), topH = Dip(56), footH = Dip(94), leftW = Dip(320), rightW = Dip(296)
        _top.SetBounds(0, 0, w, topH)
        _foot.SetBounds(0, h - footH, w, footH)
        Dim y = topH + gap, bodyH = h - footH - gap - y
        _left.SetBounds(0, y, leftW, bodyH)
        _right.SetBounds(w - rightW, y, rightW, bodyH)
        _mid.SetBounds(leftW, y, w - leftW - rightW, bodyH)
        _empty.SetBounds(0, y, w - rightW, bodyH)
        ' top
        _add.Location = New Point(leftW + Dip(20), Dip(10))
        _addDir.Location = New Point(_add.Right + Dip(10), Dip(10))
        _gear.Location = New Point(w - _gear.Width - Dip(16), Dip(10))
        _words.Location = New Point(_gear.Left - _words.Width - Dip(10), Dip(10))
        ' left
        _booksHead.SetBounds(Dip(18), Dip(8), leftW - Dip(36), Dip(30))
        _books.SetBounds(0, Dip(42), leftW, bodyH - Dip(46))
        ' middle
        Dim m = w - leftW - rightW, x = Dip(20)
        _cover.SetBounds(x, Dip(16), Dip(64), Dip(90))
        Dim tx = _cover.Right + Dip(16)
        _bookLang.SetBounds(m - Dip(20) - Dip(150), Dip(16), Dip(150), Dip(34))
        _title.SetBounds(tx, Dip(18), _bookLang.Left - tx - Dip(12), Dip(30))
        _author.SetBounds(tx, Dip(52), m - tx - Dip(20), Dip(24))
        If _roles.Tag IsNot Nothing Then
            ' live narration: a button under the language
            _roles.SetBounds(_bookLang.Left, Dip(62), Dip(150), Dip(36))
            _author.Width = _roles.Left - tx - Dip(12)
        End If
        _info.SetBounds(tx, Dip(82), If(_roles.Tag Is Nothing, m - Dip(20), _roles.Left - Dip(12)) - tx, Dip(22))
        Dim cy = Dip(120), cw = CInt(Math.Clamp((m - Dip(56)) * 0.4, Dip(200), Dip(360)))
        _chHead.SetBounds(x, cy, cw - _all.Width - Dip(6), Dip(34))
        _all.SetBounds(x + cw - _all.Width, cy, _all.Width, Dip(34))
        _chapters.SetBounds(x, cy + Dip(38), cw, bodyH - cy - Dip(38) - Dip(16))
        Dim ex = x + cw + Dip(16)
        _listen.Location = New Point(m - Dip(20) - _listen.Width, cy)
        _textHead.SetBounds(ex, cy, _listen.Left - ex - Dip(8), Dip(34))
        _textFrame.SetBounds(ex, cy + Dip(38), m - Dip(20) - ex, bodyH - cy - Dip(38) - Dip(16))
        _wait.SetBounds(0, 0, m, bodyH)
        ' right
        Dim rx = Dip(18), rw = rightW - Dip(36)
        _sample.SetBounds(rightW - Dip(18) - Dip(40), Dip(42), Dip(40), Dip(36))
        _voice.SetBounds(rx, Dip(42), _sample.Left - rx - Dip(8), Dip(36))
        _speed.SetBounds(rx, Dip(92), (rw - Dip(16)) \ 2, Dip(44))
        _pauses.SetBounds(_speed.Right + Dip(16), Dip(92), (rw - Dip(16)) \ 2, Dip(44))
        _quality.SetBounds(rx, Dip(184), rw, Dip(36))
        _format.SetBounds(rx, Dip(256), rw, Dip(36))
        _rate.SetBounds(rx, Dip(300), rw, Dip(36))
        _titles.Location = New Point(rightW - Dip(18) - _titles.Width, Dip(350))
        _own.Location = New Point(rightW - Dip(18) - _own.Width, Dip(384))
        _folder.SetBounds(rx, Dip(448), rw, Dip(36))
        _browse.Location = New Point(rx, Dip(490))
        _beside.Location = New Point(rightW - Dip(18) - _beside.Width, Dip(490))
        ' foot
        _start.Location = New Point(w - Dip(18) - _start.Width, Dip(16))
        _stop.Location = New Point(w - Dip(18) - _stop.Width, Dip(16))
        _pause.Location = New Point(_stop.Left - Dip(10) - _pause.Width, Dip(16))
        Dim fr = Math.Min(_start.Left, _pause.Left) - Dip(24)
        _status.SetBounds(Dip(18), Dip(9), fr - Dip(18), Dip(24))
        _detail.SetBounds(Dip(18), Dip(34), fr - Dip(18), Dip(20))
        _bar.SetBounds(Dip(18), Dip(57), fr - Dip(18), Dip(6))
        _meter.SetBounds(Dip(18), Dip(68), w - Dip(36), Dip(20))
        ResumeLayout()
    End Sub

    ' ---------- showing ----------

    Private Sub FillBooks()
        _filling = True
        Dim keep = _job
        _books.BeginUpdate()
        If Not _books.Items.Cast(Of Job)().SequenceEqual(_work.Jobs) Then
            _books.Empty()
            For Each j In _work.Jobs : _books.Items.Add(j) : Next
        End If
        If keep IsNot Nothing AndAlso _work.Jobs.Contains(keep) Then _books.SelectedItem = keep Else If _work.Jobs.Count > 0 Then _books.SelectedIndex = 0
        _books.EndUpdate()
        _filling = False
        Dim now = Picked(Of Job)(_books)
        If now IsNot _job OrElse now Is Nothing Then Choose(now)
        _booksHead.Text = Lang.T("Βιβλία", "Books") & If(_work.Jobs.Count > 0, "  " & _work.Jobs.Count, "")
        _empty.Visible = _work.Jobs.Count = 0
        If _empty.Visible Then _empty.BringToFront()
        ShowState()
    End Sub

    Private Sub Choose(j As Job)
        Keep()
        _job = j
        ShowBook()
        ShowOptions()
    End Sub

    Private Sub ShowBook()
        _filling = True
        Dim b = _job?.Book
        Dim ready = b IsNot Nothing
        _roles.Visible = ready AndAlso _roles.Tag IsNot Nothing
        For Each c In {CType(_cover, Control), _title, _author, _bookLang, _info, _chHead, _all, _chapters, _textHead, _listen, _textFrame} : c.Visible = ready : Next
        _wait.Visible = Not ready
        Dim old = _cover.Image
        _cover.Image = Nothing
        old?.Dispose()
        _chapters.Empty()
        If ready Then
            _cover.Image = Pictures.Small(b.Cover, _cover.Width, _cover.Height)
            _title.Text = b.Title
            _author.Text = b.Author
            _bookLang.Value = b.Language
            _chapters.BeginUpdate()
            For Each c In b.Chapters : _chapters.Items.Add(c) : Next
            _chapters.EndUpdate()
            Dim first = Math.Max(0, b.Chapters.FindIndex(Function(c) c.Include))
            If b.Chapters.Count > 0 Then _chapters.SelectedIndex = first
        End If
        _filling = False
        ChooseChapter(Picked(Of Chapter)(_chapters))
        ShowInfo()
        ShowLock()
        ShowWait()
    End Sub

    Private Sub ShowWait()
        If _job Is Nothing OrElse _job.Book IsNot Nothing Then Return
        Dim t = ""
        Select Case _job.State
            Case JobState.Failed : t = _job.Message
            Case JobState.Opening : t = If(_job.Detail = "", Lang.T("Άνοιγμα του βιβλίου…", "Opening the book…"), _job.Detail)
            Case Else : t = Lang.T("Το βιβλίο θα ανοίξει σε λίγο", "The book will open soon")
        End Select
        If _wait.Text <> t Then _wait.Text = t
    End Sub

    Private Sub ShowInfo()
        Dim b = _job?.Book
        If b Is Nothing Then Return
        Dim use = b.Chapters.Where(Function(c) c.Include).ToList()
        _info.Text = Lang.T($"{use.Count} από {b.Chapters.Count} κεφάλαια · περίπου {Fmt.Time(Estimate.Audio(b.Letters(), _work.OptionsOf(_job)))} ήχου", $"{use.Count} of {b.Chapters.Count} chapters · about {Fmt.Time(Estimate.Audio(b.Letters(), _work.OptionsOf(_job)))} of audio") &
            If(b.OcrPages > 0, Lang.T($" · OCR σε {b.OcrPages} σελίδες, βεβαιότητα {b.OcrSure:0}%", $" · OCR on {b.OcrPages} pages, certainty {b.OcrSure:0}%"), "")
        If _work.OptionsOf(_job).Live Then
            _info.Text &= If(Not Stage.Speaks(b.Language), Lang.T(" · η ζωντανή αφήγηση δεν υπάρχει για αυτή τη γλώσσα", " · no live narration for this language"), If(_card Is Nothing, Lang.T(" · ζωντανή στον επεξεργαστή: πολύ αργή", " · live on the processor: very slow"), ""))
        End If
        _tips.SetToolTip(_info, _info.Text)
        _all.Text = If(use.Count = b.Chapters.Count, Lang.T("Κανένα", "None"), Lang.T("Όλα", "All"))
        _all.Fit()
        _all.Left = _chapters.Right - _all.Width
        _chHead.Width = _all.Left - _chHead.Left - Dip(6)
    End Sub

    Private Sub ChooseChapter(c As Chapter)
        KeepText()
        _filling = True
        _chapter = c
        _textHead.Text = If(c Is Nothing, "", c.Title)
        _text.Text = If(c Is Nothing, "", c.Text.Replace(vbCrLf, vbLf).Replace(vbLf, vbCrLf))
        _text.Select(0, 0)
        _filling = False
    End Sub

    ''' <summary>The book that is being read aloud can't be changed.</summary>
    Private Sub ShowLock()
        Dim locked = _job IsNot Nothing AndAlso _job.State = JobState.Working
        For Each box In {_title, _author, _text}
            If box.ReadOnly <> locked Then
                box.ReadOnly = locked
                box.BackColor = If(box Is _text, Theme.Panel, Theme.Back)
            End If
        Next
        _chapters.Locked = locked
        _all.Enabled = Not locked
        _bookLang.Enabled = Not locked
        _roles.Enabled = Not locked
    End Sub

    Private Sub ShowOptions()
        _filling = True
        Dim o = _work.OptionsOf(_job)
        _voice.Clear()
        For Each v In Voice.Ids.Concat(If(o.Live, OwnVoices.List(), New List(Of String))) : _voice.Add(v, OwnVoices.Name(v)) : Next
        If o.Live Then _voice.Add("+", Lang.T("Προσθήκη δικής σου φωνής…", "Add your own voice…"))
        _voice.Value = o.Voice
        If o.Live Then _card = Gpu.Choose(_set.Device)
        _roles.Tag = If(o.Live, "live", Nothing)
        _roles.Visible = o.Live AndAlso _job?.Book IsNot Nothing
        _speed.Value = o.Speed
        _pauses.Value = o.Pauses
        _quality.Value = If(o.Live, "live", o.Steps.ToString())
        _format.Value = o.Format
        _rate.Value = o.Bitrate.ToString()
        _titles.IsOn = o.ReadTitles
        _own.IsOn = _job?.Options IsNot Nothing
        _own.Enabled = _job IsNot Nothing
        _filling = False
        If _start IsNot Nothing Then Arrange()
        ShowFolder()
        ShowInfo()
        _chapters.Invalidate()
    End Sub

    Private Sub ReadOptions_()
        If _filling Then Return
        Dim o = _work.OptionsOf(_job)
        If _voice.Value = "+" Then
            Dim added = AddOwnVoice()
            If added <> "" Then o.Voice = added : _dirty = True
            ShowOptions()
            Return
        End If
        o.Voice = _voice.Value
        o.Speed = _speed.Value
        o.Pauses = _pauses.Value
        Dim live = _quality.Value = "live", turned = live <> o.Live
        o.Live = live
        If Not live Then o.Steps = Integer.Parse(_quality.Value)
        o.Format = _format.Value
        o.Bitrate = Integer.Parse(_rate.Value)
        o.ReadTitles = _titles.IsOn
        o.Fix()
        _dirty = True
        If turned Then ShowOptions()
        ShowInfo()
        _chapters.Invalidate()
    End Sub

    Private Sub ShowFolder()
        _folder.Text = If(_set.SaveFolder = "", Lang.T("Στον φάκελο του κάθε βιβλίου", "The folder of each book"), _set.SaveFolder)
        _beside.Enabled = _set.SaveFolder <> ""
    End Sub

    Private Sub ShowState()
        Dim run = _work.Running, n = _work.Startable().Count
        _start.Visible = Not run
        _pause.Visible = run
        _stop.Visible = run
        If run Then
            _pause.Text = If(_work.Paused, Lang.T("Συνέχεια", "Resume"), Lang.T("Παύση", "Pause"))
            _pause.IconName = If(_work.Paused, "play", "pause")
            _pause.Fit()
            _pause.Left = _stop.Left - Dip(10) - _pause.Width
        Else
            _stop.Enabled = True
        End If
        _start.Enabled = n > 0 AndAlso Not _updating
        If _updating Then Return
        Dim j = _work.Current, waiting = _work.Jobs.Where(Function(x) x.State = JobState.Waiting).Count()
        If run Then
            _status.Text = If(_work.Paused, Lang.T("Σε παύση – ", "Paused – "), "") & If(j Is Nothing, Lang.T("Προετοιμασία…", "Preparing…"), j.Name()) & If(waiting > 0, Lang.T($"   (+{waiting} σε αναμονή)", $"   (+{waiting} waiting)"), "")
            _detail.Text = If(j Is Nothing, "", If(j.Detail = "", Lang.T("Φόρτωση της φωνής…", "Loading the voice…"), j.Detail) & If(j.Left >= 0 AndAlso Not _work.Paused, Lang.T(" · απομένουν ", " · left ") & Fmt.Time(j.Left), ""))
            _fraction = If(j Is Nothing, 0, j.Fraction)
        Else
            _fraction = 0
            If _ended <> "" Then
                _status.Text = _ended
            ElseIf n = 0 Then
                _status.Text = If(_work.Jobs.Count = 0, Lang.T("Πρόσθεσε βιβλία για να ξεκινήσεις", "Add books to begin"), Lang.T("Δεν περιμένει κανένα βιβλίο", "No book is waiting"))
            Else
                _status.Text = If(n = 1, Lang.T("1 βιβλίο έτοιμο για μετατροπή", "1 book ready to convert"), Lang.T($"{n} βιβλία έτοιμα για μετατροπή", $"{n} books ready to convert"))
            End If
            Dim seconds = _work.Startable().Where(Function(x) x.Book IsNot Nothing).Sum(Function(x) Estimate.Audio(x.Book.Letters(), _work.OptionsOf(x)))
            _detail.Text = If(_hint <> "", _hint, If(seconds > 0, Lang.T("Συνολικός ήχος: περίπου ", "Audio in total: about ") & Fmt.Time(seconds), ""))
        End If
        If Not run AndAlso _listening IsNot Nothing Then _fraction = _listening.Now().Share
        _bar.Visible = run OrElse _listening IsNot Nothing
        _bar.Share = _fraction
    End Sub

    Private Sub WorkChanged(j As Job)
        If IsDisposed OrElse Not IsHandleCreated Then Return
        If j Is Nothing Then
            FillBooks()
            _books.Invalidate()
            ShowLock()
            Return
        End If
        _books.Redraw(_work.Jobs.IndexOf(j))
        If j Is _job Then
            ' the book has just been opened
            If (j.Book IsNot Nothing) <> _chapters.Visible Then ShowBook() Else ShowWait() : ShowLock()
        End If
        ShowState()
    End Sub

    Private Sub WorkFinished(done As Integer, failed As Integer)
        If done + failed = 0 Then Return
        _ended = If(done = 1, Lang.T("Έτοιμο: 1 audiobook", "Done: 1 audiobook"), Lang.T($"Έτοιμα: {done} audiobook", $"Done: {done} audiobooks")) & If(failed > 0, Lang.T($" · {failed} με πρόβλημα", $" · {failed} with a problem"), "")
        ShowState()
        If Program.SelfTest IsNot Nothing Then Return
        SystemSounds.Asterisk.Play()
        If _set.AfterAll = "nothing" Then Return
        Using d As New CountdownDialog(_set.AfterAll = "off")
            If d.ShowDialog(Me) <> DialogResult.OK Then Return
        End Using
        Keep()
        If _set.AfterAll = "sleep" Then Application.SetSuspendState(PowerState.Suspend, False, False) Else Process.Start(New ProcessStartInfo("shutdown", "/s /t 5") With {.CreateNoWindow = True, .UseShellExecute = False})?.Dispose()
    End Sub

    ' ---------- saving changes ----------

    Private Sub KeepText()
        If _chapter Is Nothing OrElse _filling OrElse Not _text.Modified Then Return
        _chapter.Text = _text.Text.Replace(vbCrLf, vbLf)
        _text.Modified = False
        _dirty = True
    End Sub

    Private Sub Keep()
        KeepText()
        If Not _dirty Then Return
        _dirty = False
        Try
            If _job?.Book IsNot Nothing Then _job.SaveBook()
            ' a finished book that was changed can be made again
            If _job?.State = JobState.Done AndAlso _job.Book IsNot Nothing Then _job.State = JobState.Ready : _ended = "" : _books.Redraw(_books.SelectedIndex) : ShowState()
            _work.Save()
            _set.Save()
        Catch ex As Exception
            Log.Write("Changes could not be saved", ex)
        End Try
        ShowInfo()
        If _chapters.SelectedIndex >= 0 Then _chapters.Redraw(_chapters.SelectedIndex)
    End Sub

    Private Sub Named()
        If _filling OrElse _job?.Book Is Nothing Then Return
        _job.Book.Title = _title.Text
        _job.Book.Author = _author.Text
        _job.Book.Language = _bookLang.Value
        _dirty = True
        _books.Redraw(_books.SelectedIndex)
    End Sub

    ' ---------- adding and removing ----------

    Public Sub AddFiles(names As IEnumerable(Of String))
        Dim unknown = 0, before = _work.Jobs.Count
        Dim found As List(Of List(Of String))
        Try
            found = JobList.Collect(names, unknown)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            MsgDialog.Fail(Me, Lang.T("Τα αρχεία δεν διαβάζονται", "The files can't be read"), ex.Message)
            Return
        End Try
        _ended = ""
        _work.Add(found)
        If _work.Jobs.Count > before Then _books.SelectedIndex = before
        If found.Count = 0 Then
            MsgDialog.Info(Me, Lang.T("Δεν βρέθηκαν βιβλία", "No books found"), Lang.T("Υποστηρίζονται: ", "Supported: ") & "EPUB, PDF, DOCX, ODT, FB2, RTF, TXT, HTML, JPG, PNG, TIFF.")
        ElseIf unknown > 0 Then
            _ended = Lang.T($"{unknown} αρχεία δεν είναι βιβλία και δεν προστέθηκαν", $"{unknown} files are not books and were not added")
            ShowState()
        End If
    End Sub

    Private Sub PickFiles()
        Using d As New OpenFileDialog With {.Multiselect = True, .Title = Lang.T("Διάλεξε βιβλία", "Choose books"),
            .Filter = Lang.T("Βιβλία και σελίδες", "Books and pages") & "|" & String.Join(";", Reader.Books.Concat(Reader.Pictures).Append(".fb2.zip").Select(Function(e) "*" & e)) & "|" & Lang.T("Όλα τα αρχεία", "All files") & "|*.*"}
            If d.ShowDialog(Me) = DialogResult.OK Then AddFiles(d.FileNames)
        End Using
    End Sub

    Private Sub PickFolder()
        Using d As New FolderBrowserDialog With {.UseDescriptionForTitle = True, .Description = Lang.T("Φάκελος με βιβλία (και οι υποφάκελοι)", "Folder with books (and its subfolders)")}
            If d.ShowDialog(Me) = DialogResult.OK Then AddFiles({d.SelectedPath})
        End Using
    End Sub

    Protected Overrides Sub OnDragEnter(e As DragEventArgs)
        If e.Data.GetDataPresent(DataFormats.FileDrop) Then e.Effect = DragDropEffects.Copy : _empty.Dropping = True : _empty.Invalidate()
        MyBase.OnDragEnter(e)
    End Sub

    Protected Overrides Sub OnDragLeave(e As EventArgs)
        _empty.Dropping = False : _empty.Invalidate()
        MyBase.OnDragLeave(e)
    End Sub

    Protected Overrides Sub OnDragDrop(e As DragEventArgs)
        _empty.Dropping = False : _empty.Invalidate()
        Dim files = TryCast(e.Data.GetData(DataFormats.FileDrop), String())
        If files IsNot Nothing Then BeginInvoke(Sub() AddFiles(files))
        MyBase.OnDragDrop(e)
    End Sub

    Private Sub RemoveJob(j As Job)
        If j.State = JobState.Working AndAlso Not MsgDialog.Ask(Me, Lang.T("Το βιβλίο μετατρέπεται τώρα", "This book is being converted"), Lang.T("Να σταματήσει και να φύγει από τη λίστα;", "Stop it and take it off the list?"), Lang.T("Αφαίρεση", "Remove"), True) Then Return
        If j Is _job Then _chapter = Nothing : _dirty = False
        _work.Remove(j)
    End Sub

    Private Sub BookMenu(j As Job, at As Point)
        Dim m As New ContextMenuStrip With {.ShowImageMargin = False}
        Dim item = Sub(text As String, enabled As Boolean, act As Action)
                       Dim i As New ToolStripMenuItem(text) With {.Enabled = enabled}
                       AddHandler i.Click, Sub() act()
                       m.Items.Add(i)
                   End Sub
        Dim idle = j.State <> JobState.Working AndAlso j.State <> JobState.Opening
        item(Lang.T("Μετατροπή μόνο αυτού", "Convert only this one"), idle AndAlso j.State <> JobState.Waiting, Sub() StartSome({j}))
        item(Lang.T("Άνοιγμα φακέλου αποτελέσματος", "Show the result"), j.Output.Any(Function(f) File.Exists(f)), Sub() ShowResult(j))
        m.Items.Add(New ToolStripSeparator)
        item(Lang.T("Άνοιγμα ξανά από το αρχείο", "Open again from the file"), idle, Sub() Again(j, _set.Ocr))
        If j.Files(0).EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) Then item(Lang.T("Άνοιγμα ξανά με OCR σε όλες τις σελίδες", "Open again with OCR on all pages"), idle, Sub() Again(j, OcrMode.Always))
        m.Items.Add(New ToolStripSeparator)
        item(Lang.T("Αφαίρεση από τη λίστα", "Remove from the list"), True, Sub() RemoveJob(j))
        item(Lang.T("Αφαίρεση όσων ολοκληρώθηκαν", "Remove all that are done"), _work.Jobs.Any(Function(x) x.State = JobState.Done), Sub()
                                                                                                                                  For Each x In _work.Jobs.Where(Function(q) q.State = JobState.Done).ToList() : RemoveJob(x) : Next
                                                                                                                              End Sub)
        Theme.StyleMenu(m)
        AddHandler m.Closed, Sub() BeginInvoke(Sub() m.Dispose())
        m.Show(_books, at)
    End Sub

    Private Sub Again(j As Job, mode As OcrMode)
        If j.Book IsNot Nothing AndAlso Not MsgDialog.Ask(Me, Lang.T("Άνοιγμα ξανά;", "Open again?"), Lang.T("Οι αλλαγές που έκανες στο κείμενο αυτού του βιβλίου θα χαθούν.", "Your changes in the text of this book will be lost."), Lang.T("Άνοιγμα ξανά", "Open again")) Then Return
        If j Is _job Then _chapter = Nothing : _dirty = False
        _work.Reopen(j, mode)
        If j Is _job Then ShowBook()
    End Sub

    Private Sub ShowResult(j As Job)
        Dim f = j.Output.FirstOrDefault(Function(x) File.Exists(x))
        If f IsNot Nothing Then Shell_.Show(f)
    End Sub

    ' ---------- chapters ----------

    Private Sub TickAll()
        Dim b = _job?.Book
        If b Is Nothing Then Return
        Dim want = Not b.Chapters.All(Function(c) c.Include)
        For Each c In b.Chapters : c.Include = want : Next
        _dirty = True
        _chapters.Invalidate()
        _books.Redraw(_books.SelectedIndex)
        ShowInfo()
    End Sub

    Private Sub RenameChapter()
        Dim c = Picked(Of Chapter)(_chapters)
        If c Is Nothing OrElse _chapters.Locked OrElse _chapters.PointToClient(Cursor.Position).X < Dip(36) Then Return
        Using d As New RenameDialog(c.Title)
            If d.ShowDialog(Me) <> DialogResult.OK Then Return
            c.Title = d.Value
        End Using
        _textHead.Text = c.Title
        _dirty = True
        _chapters.Invalidate()
    End Sub

    ' ---------- listening ----------

    Private Function HaveVoice() As Boolean
        Return DownloadDialog.Ensure(Front(), Asset.ForVoice(), Lang.T("Για την ανάγνωση χρειάζονται οι φωνές και το FFmpeg.", "Reading aloud needs the voices and FFmpeg."))
    End Function

    ''' <summary>The window that messages belong to.</summary>
    Private Function Front() As Form
        Return If(CType(_direction, Form), Me)
    End Function

    Private Function HaveLive() As Boolean
        Dim card = Gpu.Choose(_set.Device)
        ' the director alone needs more than 5 GB when there is no card to hold it
        If card Is Nothing AndAlso GC.GetGCMemoryInfo().TotalAvailableMemoryBytes < 11L << 30 Then
            MsgDialog.Fail(Front(), Lang.T("Δεν φτάνει η μνήμη", "Not enough memory"), Lang.T("Χωρίς κάρτα γραφικών, η ζωντανή αφήγηση χρειάζεται υπολογιστή με 16 GB μνήμη.", "Without a graphics card, live narration needs a computer with 16 GB of memory."))
            Return False
        End If
        Return DownloadDialog.Ensure(Front(), Asset.ForLive(card IsNot Nothing), Lang.T("Για τη ζωντανή αφήγηση χρειάζονται η εκφραστική φωνή, ο σκηνοθέτης και ο έλεγχος που ακούει το αποτέλεσμα.", "Live narration needs the expressive voice, the director and the check that listens to the result.") &
            If(card Is Nothing, vbCrLf & vbCrLf & Lang.T("Θα δουλέψει στον επεξεργαστή, και εκεί είναι πολύ αργή: κάθε ώρα ήχου θέλει αρκετές ώρες.", "It will run on the processor, where it is very slow: every hour of audio takes several hours."), ""))
    End Function

    ''' <summary>Gives back the new voice, or an empty text.</summary>
    Private Function AddOwnVoice() As String
        If Not HaveVoice() Then Return ""
        If Not MsgDialog.Ask(Front(), Lang.T("Δική σου φωνή", "Your own voice"), Lang.T("Διάλεξε μια ηχογράφηση 10 έως 15 δευτερολέπτων με καθαρή ομιλία, χωρίς μουσική και θόρυβο, στη γλώσσα του βιβλίου.", "Choose a recording of 10 to 15 seconds with clear speech, without music or noise, in the language of the book.") & vbCrLf & vbCrLf &
                             Lang.T("Χρησιμοποίησε μόνο τη δική σου φωνή ή τη φωνή κάποιου που συμφώνησε.", "Use only your own voice, or the voice of someone who agreed."), Lang.T("Επιλογή αρχείου", "Choose a file")) Then Return ""
        Using d As New OpenFileDialog With {.Title = Lang.T("Δείγμα φωνής", "Voice sample"), .Filter = Lang.T("Ήχος", "Audio") & "|*.wav;*.mp3;*.m4a;*.ogg;*.opus;*.flac;*.wma;*.aac"}
            If d.ShowDialog(Front()) <> DialogResult.OK Then Return ""
            Dim id = ""
            Try
                id = OwnVoices.Add(d.FileName)
                If Stage.OwnSample(id).Length < Actor.Rate * 5 Then Throw New BookException(Lang.T("Χρειάζονται τουλάχιστον 5 δευτερόλεπτα ομιλίας.", "At least 5 seconds of speech are needed."))
                Return id
            Catch ex As Exception
                Log.Write("A voice could not be added", ex)
                OwnVoices.Drop(id, d.FileName)
                MsgDialog.Fail(Front(), Lang.T("Η φωνή δεν προστέθηκε", "The voice was not added"), ex.Message)
                Return ""
            End Try
        End Using
    End Function

    Private Sub ListenSample()
        Listen(_sample, If(_bookLang.Value = "el" OrElse _job Is Nothing OrElse _job.Book Is Nothing, "Μια φορά κι έναν καιρό, σε ένα μικρό νησί, ζούσε ένας γέρος ψαράς που ήξερε όλες τις ιστορίες της θάλασσας.", FirstWords()), If(_job?.Book Is Nothing, "el", _bookLang.Value))
    End Sub

    Private Function FirstWords() As String
        Dim c = _job.Book.Chapters.FirstOrDefault(Function(x) x.Include AndAlso x.Text.Length > 60)
        Return If(c Is Nothing, _job.Book.Title, Script.Cut(c.Paragraphs().First(Function(p) p.Length > 20))(0))
    End Function

    Private Sub ListenHere()
        If _chapter Is Nothing Then Return
        Dim t = _text.Text, at = Math.Min(_text.SelectionStart, t.Length)
        If at >= t.TrimEnd().Length Then at = 0
        If _text.SelectionLength > 3 Then
            t = _text.SelectedText
        Else
            ' from the beginning of the sentence
            While at > 0 AndAlso Not (".!;?…".Contains(t(at - 1)) OrElse t(at - 1) = vbLf(0)) : at -= 1 : End While
            t = t.Substring(at)
        End If
        If t.Length > 1200 Then t = t.Substring(0, t.LastIndexOf(" "c, 1200) + 1)
        If t.Trim() <> "" Then Listen(_listen, t, _bookLang.Value)
    End Sub

    Private Sub StopSound()
        _playTurn += 1
        _playStop.Cancel()
        _playStop = New CancellationTokenSource
        _watch.Stop()
        _listening = Nothing
        If _hint <> "" Then Hint("")
        _player?.Stop()
        _player?.Dispose()
        _player = Nothing
        If _playing IsNot Nothing Then _playing.IconName = "play" : _playing.Invalidate()
        _playing = Nothing
    End Sub

    ''' <summary>A short word about what is going on, also in the window with the roles.</summary>
    Private Sub Hint(text As String)
        _hint = text
        ShowState()
        _direction?.Hint(text, If(_listening Is Nothing, Double.NaN, _listening.Now().Share))
    End Sub

    ''' <summary>The sound of the live voice at the speed that was chosen, as the audiobook will have it.</summary>
    Private Shared Function Paced(s As Single(), speed As Double, ct As CancellationToken) As Byte()
        If Math.Abs(speed - 1) < 0.01 Then Return Wav.Make(s, Actor.Rate)
        Dim f = Path.Combine(Paths.Work, "listen-" & Guid.NewGuid().ToString("N") & ".wav"), pcm = Wav.ToPcm(s)
        Try
            Ffmpeg.Run({"-f", "s16le", "-ar", Actor.Rate.ToString(), "-ac", "1", "-i", "pipe:0", "-af", "atempo=" & speed.ToString("0.00", Globalization.CultureInfo.InvariantCulture), "-c:a", "pcm_s16le", "-y", f}, ct, Sub(p) p.Write(pcm, 0, pcm.Length))
            Return File.ReadAllBytes(f)
        Finally
            If File.Exists(f) Then File.Delete(f)
        End Try
    End Function

    ''' <param name="scene">Lines with roles, instead of the text.</param>
    Private Async Sub Listen(b As Btn, text As String, language As String, Optional scene As Chapter = Nothing, Optional cast As List(Of CastMember) = Nothing, Optional narrator As String = Nothing)
        Dim mine = _playing Is b
        StopSound()
        If mine Then Return
        Dim live = _work.OptionsOf(_job).Live AndAlso Stage.Speaks(language)
        If live AndAlso _work.Running Then
            MsgDialog.Info(Front(), Lang.T("Η ζωντανή φωνή είναι απασχολημένη", "The live voice is busy"), Lang.T("Μπορείς να ακούσεις δείγματα όταν τελειώσει ή σταματήσει η μετατροπή.", "You can hear samples when the conversion has finished or stopped."))
            Return
        End If
        If Not If(live, HaveLive(), HaveVoice()) Then Return
        If live Then
            If cast Is Nothing Then cast = If(_job?.Book?.Cast, New List(Of CastMember))
            If scene Is Nothing Then
                scene = New Chapter With {.Text = text.Replace(vbCrLf, vbLf), .Acts = If(b Is _listen, _chapter?.Acts, Nothing)}
                scene.Acts = Acts.For_(scene)
            End If
        End If
        Dim ct = _playStop.Token
        Dim turn = _playTurn, o = _work.OptionsOf(_job).Copy(), say = _set.Sayings.ToList()
        Dim book = If(_job?.Book Is Nothing, New List(Of String), _job.Book.Chapters.Select(Function(c) c.Text).ToList())
        Dim scanned = If(_job?.Book?.OcrPages, 0) > 0
        _playing = b
        b.IconName = "stop" : b.Invalidate()
        Dim mind = New Listening(live)
        _listening = mind
        Hint(mind.Now().Text)
        _watch.Start()
        Try
            If live Then
                ' all lines are prepared together, and the first is heard as soon as it is ready
                Dim lines = Await Task.Run(Function()
                                               Dim s = _work.Preview(language, book), chosen As New List(Of Piece), letters = 0
                                               s.Told = AddressOf mind.Prepare
                                               For Each piece In New Script(language, book, say, scanned).LivePieces(scene, False, If(narrator, o.Voice), cast)
                                                   chosen.Add(piece)
                                                   letters += piece.Text.Length
                                                   If letters > 450 OrElse chosen.Count >= s.Together Then Exit For
                                               Next
                                               mind.Lines(chosen.Count)
                                               Return chosen.Select(Function(p, i) Task.Factory.StartNew(
                                                   Function() Paced(s.Play(p, 7, ct, Sub(n, f) mind.Line(i, n, f)).Concat(New Single(CInt(p.Pause * o.Pauses * Actor.Rate) - 1) {}).ToArray(), o.Speed, ct), ct, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToList()
                                           End Function)
                For i = 0 To lines.Count - 1
                    mind.Waiting(i)
                    Dim part = Await lines(i)
                    If turn <> _playTurn OrElse IsDisposed Then Return
                    _player?.Dispose()
                    _player = New SoundPlayer(New MemoryStream(part))
                    _player.Play()
                    Played += 1
                    Dim lasts = (part.Length - 44) / (2.0 * BitConverter.ToInt32(part, 24))
                    mind.Playing(i, lasts)
                    Await Task.Delay(TimeSpan.FromSeconds(lasts + 0.05), ct)
                    If turn <> _playTurn OrElse IsDisposed Then Return
                Next
                StopSound()
                Return
            End If
            Dim wave = Await Task.Run(Function()
                                          Dim v = _work.GetVoice(), all As New List(Of Single)
                                          For Each p In New Script(language, book, say, scanned).Pieces(New Chapter With {.Text = text.Replace(vbCrLf, vbLf)}, False)
                                              If turn <> _playTurn Then Return Nothing
                                              all.AddRange(v.Speak(p.Text, language, o.Voice, o.Steps, 1.05 * o.Speed, 7))
                                              all.AddRange(New Single(CInt(p.Pause * o.Pauses * v.Rate) - 1) {})
                                              If all.Count > v.Rate * 45 Then Exit For
                                          Next
                                          Return Wav.Make(all.ToArray(), v.Rate)
                                      End Function)
            If turn <> _playTurn OrElse wave Is Nothing OrElse IsDisposed Then Return
            _player = New SoundPlayer(New MemoryStream(wave))
            _player.Play()
            Dim whole = (wave.Length - 44) / (2.0 * BitConverter.ToInt32(wave, 24))
            mind.Playing(0, whole)
            Await Task.Delay(TimeSpan.FromSeconds(whole + 0.3))
            If turn = _playTurn AndAlso Not IsDisposed Then StopSound()
        Catch ex As OperationCanceledException
        Catch ex As Exception
            If turn <> _playTurn Then Return
            Log.Write("Could not play a sample", ex)
            If turn = _playTurn AndAlso Not IsDisposed Then
                StopSound()
                MsgDialog.Fail(Front(), Lang.T("Το δείγμα δεν ακούγεται", "The sample can't be played"), ex.Message)
            End If
        End Try
    End Sub

    ' ---------- making ----------

    Private Sub StartAll()
        StartSome(_work.Startable())
    End Sub

    ''' <summary>Shows who speaks and how; the first time the director has to read the book.</summary>
    Private Sub Direct()
        Keep()
        StopSound()
        Dim b = _job?.Book
        If b Is Nothing Then Return
        If Not Stage.Speaks(b.Language) Then
            MsgDialog.Info(Me, Lang.T("Δεν γίνεται σε αυτή τη γλώσσα", "Not in this language"), Lang.T("Η ζωντανή αφήγηση δεν υπάρχει ακόμη για αυτή τη γλώσσα.", "Live narration does not exist for this language yet."))
            Return
        End If
        If b.Chapters.Any(Function(c) c.Acts IsNot Nothing AndAlso c.Acts.Count > 0) Then
            ShowDirection()
        ElseIf MsgDialog.Ask(Me, Lang.T("Να διαβάσει ο σκηνοθέτης το βιβλίο;", "Let the director read the book?"), Lang.T("Θα βρει ποιος μιλάει σε κάθε διάλογο και με τι διάθεση, στα επιλεγμένα κεφάλαια. Μετά βλέπεις και διορθώνεις τις προτάσεις του, πριν γίνει ο ήχος.", "It finds who speaks in every dialogue and in what mood, in the selected chapters. Then you can see and correct its suggestions before the audio is made."), Lang.T("Ξεκίνα", "Start")) Then
            DirectNow()
        End If
    End Sub

    Private Sub DirectNow()
        If Not HaveLive() Then Return
        _ended = ""
        _work.Make({_job}, True)
    End Sub

    Private Sub ShowDirection()
        Dim j = _job, o = _work.OptionsOf(j), answer As DialogResult
        Using d As New DirectionDialog(j.Book, j.Book.Chapters.IndexOf(_chapter), o.Voice)
            d.AddVoice = AddressOf AddOwnVoice
            d.Listen = Sub(b, acts_, cast, teller) Listen(b, "", j.Book.Language, New Chapter With {.Acts = acts_}, cast, teller)
            _direction = d
            answer = d.ShowDialog(Me)
            StopSound()
            _direction = Nothing
            If answer = DialogResult.Cancel Then Return
            o.Voice = d.Apply()
        End Using
        _dirty = True
        Keep()
        ShowOptions()
        If answer = DialogResult.Retry Then DirectNow()
    End Sub

    Private Sub WorkDirected(j As Job)
        _ended = Lang.T("Η σκηνοθεσία είναι έτοιμη: ", "The direction is ready: ") & j.Name()
        ShowState()
        If Program.SelfTest Is Nothing AndAlso j Is _job AndAlso Form.ActiveForm Is Me Then ShowDirection()
    End Sub

    Private Sub StartSome(books As IEnumerable(Of Job))
        Keep()
        StopSound()
        Dim list = books.ToList()
        If list.Count = 0 OrElse Not If(list.Any(Function(j) _work.OptionsOf(j).Live), HaveLive(), HaveVoice()) Then Return
        _ended = ""
        _work.Make(list)
    End Sub

    Private Sub PickOutput()
        Using d As New FolderBrowserDialog With {.UseDescriptionForTitle = True, .Description = Lang.T("Πού να αποθηκεύονται τα audiobook;", "Where should the audiobooks be saved?")}
            If Directory.Exists(_set.SaveFolder) Then d.InitialDirectory = _set.SaveFolder
            If d.ShowDialog(Me) <> DialogResult.OK Then Return
            _set.SaveFolder = d.SelectedPath
        End Using
        _set.Save()
        ShowFolder()
    End Sub

    Private Sub EditWords()
        Dim example = If(_text.SelectionLength > 3, _text.SelectedText, "")
        If example = "" Then example = If(_job?.Book IsNot Nothing AndAlso _chapter IsNot Nothing, _chapter.Paragraphs().FirstOrDefault(), Nothing)
        If example = "" Then example = "Ο κ. Παπαδόπουλος γεννήθηκε στις 3 Μαΐου 1921."
        If example.Length > 200 Then example = example.Substring(0, 200)
        Using d As New SayingsDialog(_set, example, If(_job?.Book Is Nothing, "el", _bookLang.Value))
            If d.ShowDialog(Me) <> DialogResult.OK Then Return
            _set.Sayings = d.Parse()
        End Using
        _set.Save()
    End Sub

    Private Function MeterCard() As GpuInfo
        If Usage.Pretend > 0 Then Return New GpuInfo With {.Name = "test", .VramBytes = 16L << 30}
        Return If(Gpu.Choose(_set.Device), Gpu.Choose("auto"))
    End Function

    Private Sub OpenSettings()
        Using d As New SettingsDialog(_set, Function()
                                                       StopSound()
                                                       Return _work.Release()
                                                   End Function)
            If d.ShowDialog(Me) <> DialogResult.OK OrElse Not d.Apply() Then Return
        End Using
        Rebuild = True
        Close()
    End Sub

    ' ---------- window ----------

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        _work.Start()
        If Program.SelfTest Is Nothing Then LookForUpdate()
    End Sub

    Private Async Sub LookForUpdate()
        Updater.RemoveOld()
        Try
            Dim u = Await Updater.CheckAsync()
            If u Is Nothing OrElse IsDisposed OrElse _work.Running Then Return
            If Not MsgDialog.Ask(Me, Lang.T("Νέα έκδοση ", "New version ") & u.Version.ToString(3), u.Notes, Lang.T("Ενημέρωση", "Update")) OrElse _work.Running Then Return
            Keep()
            _updating = True
            _status.Text = Lang.T("Λήψη ενημέρωσης…", "Downloading the update…")
            ShowState()
            Try
                Await Updater.InstallAsync(u)
                Program.RestartAfterExit = True
            Finally
                _updating = False
            End Try
            Close()
        Catch ex As Exception
            ' no internet, or a firewall that has not been answered yet: not worth a page in the log
            If TypeOf ex Is Net.Http.HttpRequestException Then Log.Write("Could not look for an update: " & ex.Message) Else Log.Write("Update", ex)
            If Not IsDisposed Then ShowState()
        End Try
    End Sub

    Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
        If e.Control AndAlso e.KeyCode = Keys.O Then PickFiles() : e.SuppressKeyPress = True
        If e.KeyCode = Keys.Delete AndAlso _books.Focused AndAlso _job IsNot Nothing Then RemoveJob(_job) : e.SuppressKeyPress = True
        MyBase.OnKeyDown(e)
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If _work.Running AndAlso Not Rebuild AndAlso e.CloseReason = CloseReason.UserClosing AndAlso Program.SelfTest Is Nothing Then
            If Not MsgDialog.Ask(Me, Lang.T("Η μετατροπή δεν τελείωσε", "The conversion is not finished"), Lang.T("Ό,τι έχει γίνει κρατιέται και θα συνεχίσει από εκεί την επόμενη φορά.", "What is done is kept, and it goes on from there next time."), Lang.T("Κλείσιμο", "Close")) Then
                e.Cancel = True
                MyBase.OnFormClosing(e)
                Return
            End If
        End If
        Keep()
        StopSound()
        _set.Maximized = WindowState = FormWindowState.Maximized
        If WindowState = FormWindowState.Normal Then _set.WindowW = Width : _set.WindowH = Height
        _set.Save()
        _work.Save()
        If Not Rebuild Then _work.StopAll() : _work.StopOpening()
        MyBase.OnFormClosing(e)
    End Sub

    Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
        RemoveHandler _work.Changed, AddressOf WorkChanged
        RemoveHandler _work.Finished, AddressOf WorkFinished
        RemoveHandler _work.Directed, AddressOf WorkDirected
        _tick.Dispose()
        _tips.Dispose()
        MyBase.OnFormClosed(e)
    End Sub

    ' ---------- for the self-test ----------

    Friend Property Played As Integer
    ''' <summary>For the pictures: the bar as it looks while a line is made.</summary>
    Friend Sub TestBar(l As Listening)
        _listening = l
        Hint(If(l Is Nothing, "", l.Now().Text))
    End Sub
    Friend Sub TestListen()
        ListenHere()
    End Sub
    Friend Sub TestStart()
        _work.Make(_work.Startable())
    End Sub
    Friend Sub TestSelect(i As Integer)
        _books.SelectedIndex = i
    End Sub
    Friend Sub TestType(text As String)
        _text.SelectAll()
        _text.SelectedText = text
        _text.Modified = True
        Keep()
    End Sub
    ''' <summary>The edit box of Wine can't draw its stand-in for Segoe UI.</summary>
    Friend Sub TestFont()
        _text.Font = New Font("DejaVu Sans", 10)
    End Sub
    ''' <summary>Lines on the screen that end in the middle of a word.</summary>
    Friend Function TestCutLines() As Integer
        Dim t = _text.Text, n = 0
        For i = 1 To _text.GetLineFromCharIndex(t.Length)
            Dim at = _text.GetFirstCharIndexFromLine(i)
            If at > 0 AndAlso at < t.Length AndAlso Char.IsLetter(t(at - 1)) AndAlso Char.IsLetter(t(at)) Then n += 1
        Next
        Return n
    End Function
    Friend Sub TestChapter(i As Integer)
        _chapters.SelectedIndex = i
    End Sub
End Class

Public Class RenameDialog
    Inherits DialogBase

    Private ReadOnly _box As TextBox

    Public Sub New(title As String, Optional caption As String = Nothing)
        MyBase.New(If(caption, Lang.T("Τίτλος κεφαλαίου", "Chapter title")), 460, 140)
        Dim frame As New Panel With {.BackColor = Theme.Raised, .Bounds = New Rectangle(Dip(24), Dip(22), Dip(412), Dip(36)), .Padding = New Padding(Dip(10), Dip(8), Dip(8), Dip(4))}
        _box = New TextBox With {.Text = title, .BorderStyle = BorderStyle.None, .BackColor = Theme.Raised, .ForeColor = Theme.Ink, .Font = Theme.F(10.5F), .Dock = DockStyle.Fill}
        frame.Controls.Add(_box)
        Body.Controls.Add(frame)
        AddButton(Lang.T("Αποθήκευση", "Save"), Look.Primary, DialogResult.OK)
        AddButton(Lang.T("Άκυρο", "Cancel"), Look.Normal, DialogResult.Cancel)
        AddHandler Shown, Sub() _box.Focus()
    End Sub

    Public ReadOnly Property Value As String
        Get
            Return _box.Text.Trim()
        End Get
    End Property
End Class
