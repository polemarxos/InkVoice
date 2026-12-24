Imports System.Drawing
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>
''' InkVoice.exe --selftest [folder for results] [folder with books]: downloads what is needed, opens every book, makes
''' audiobooks like a user would, checks the layout and takes pictures of every window. Used by the automatic build.
''' </summary>
Public Module Tester
    Private _out As String
    Private _failed As Integer
    Private _screen As Boolean

    Private Sub Say(ok As Boolean, text As String)
        If Not ok Then _failed += 1
        File.AppendAllText(Path.Combine(_out, "selftest.txt"), If(ok, "ok    ", "FAIL  ") & text & Environment.NewLine)
    End Sub

    Public Function Run(outDir As String, books As String, opts As String()) As Integer
        _out = Path.GetFullPath(outDir)
        _screen = opts.Contains("screen")
        Directory.CreateDirectory(_out)
        ' inside a real message loop, like the app itself
        Dim start As New System.Windows.Forms.Timer With {.Interval = 50}
        AddHandler start.Tick, Sub()
                                   start.Stop()
                                   RunAll(books, opts)
                                   Application.ExitThread()
                               End Sub
        start.Start()
        Application.Run()
        Return If(_failed = 0, 0, 2)
    End Function

    Private Sub RunAll(books As String, opts As String())
        Try
            Dim ids = Asset.ForVoice().Concat(Asset.ForOcr("grc+ell+eng")).ToArray()
            If Not opts.Contains("nonet") Then Task.Run(Function() Downloader.EnsureAsync(ids, Nothing, CancellationToken.None)).GetAwaiter().GetResult()
            Say(Asset.Missing(ids).Count = 0, "voices and tools are in place")
        Catch ex As Exception
            Say(False, ex.ToString())
        End Try
        Say(True, "graphics cards: " & String.Join(", ", Gpu.List().Select(Function(g) $"{g.Index} {g.Name} {g.VramGb:0.0} GB")))
        Try
            ' a card that does not exist must end up on the processor, with a voice
            Using v As New Voice(Path.Combine(Paths.Tools, "voice"), New GpuInfo With {.Index = 9, .Name = "none"})
                Say(v.Speak("Καλημέρα σε όλους.", "el", "F1", 5, 1, 1).Length > v.Rate \ 2 AndAlso v.Card Is Nothing, "a failing card falls back to the processor")
            End Using
        Catch ex As Exception
            Say(False, ex.ToString())
        End Try
        If opts.Contains("card") Then
            Try
                Dim run = Task.Run(Sub()
                                       If Not opts.Contains("nonet") Then Downloader.EnsureAsync(Asset.ForLive(True).Where(Function(i) i <> "director" AndAlso Not i.StartsWith("llama")).Append("whisper-cpu").ToArray(), Nothing, CancellationToken.None).GetAwaiter().GetResult()
                                       OnCard()
                                   End Sub)
                While Not run.IsCompleted : Wait(200) : End While
                run.GetAwaiter().GetResult()
            Catch ex As Exception
                Say(False, "on the card: " & ex.ToString())
            End Try
            Say(True, "finished")
            Return
        End If
        If opts.Contains("live") Then
            Try
                Dim run = Task.Run(Sub()
                                       If Not opts.Contains("nonet") Then Downloader.EnsureAsync(Asset.ForLive(False), Nothing, CancellationToken.None).GetAwaiter().GetResult()
                                       Live()
                                   End Sub)
                While Not run.IsCompleted : Wait(200) : End While
                run.GetAwaiter().GetResult()
            Catch ex As Exception
                Say(False, "live narration: " & ex.ToString())
            End Try
            Say(True, "finished")
            Return
        End If
        For Each look In {(True, True), (False, False)}
            Theme.Dark = look.Item1
            Lang.Greek = look.Item2
            Dim tag = If(look.Item1, "dark-el", "light-en")
            Try
                Windows(tag, books, look.Item1, Not opts.Contains("nomake"))
            Catch ex As Exception
                Say(False, "windows " & tag & ": " & ex.ToString())
            End Try
        Next
        Say(True, "finished")
    End Sub

    ''' <summary>Eight steps of the model for cards, with made-up input: the numbers must be those of the processor.</summary>
    Private Sub Steps()
        Dim right As Single()() = {
            ({-1.39F, 1.38F, -0.88F, -1.11F, -0.34F, -1.11F, -0.72F, -10.85F, -10.83F}),
            ({-1.07F, 2.35F, 0.03F, -0.55F, 1.34F, -0.66F, 0.07F, -11.06F, -11.02F}),
            ({0.48F, 0.52F, -0.56F, -2.10F, -0.42F, -1.92F, -1.37F, -11.52F, -11.49F}),
            ({-0.19F, 0.66F, 0.09F, -1.02F, 0.00F, -1.03F, -0.24F, -9.76F, -9.76F}),
            ({-1.73F, -0.62F, -0.52F, -1.56F, 0.13F, -1.09F, -0.84F, -6.67F, -6.65F}),
            ({-1.36F, 0.01F, -0.44F, -1.27F, -0.90F, -1.84F, -1.49F, -8.84F, -8.80F}),
            ({-0.25F, 1.09F, 1.15F, -0.81F, 0.60F, -1.00F, 0.07F, -6.58F, -6.51F}),
            ({-0.81F, 0.15F, -0.79F, -1.86F, -1.08F, -1.87F, -1.23F, -8.75F, -8.72F})}
        Dim clock = Stopwatch.StartNew(), dir = Path.Combine(Paths.Tools, "actor")
        Using so As New Microsoft.ML.OnnxRuntime.SessionOptions
            so.EnableMemoryPattern = False
            so.AddFreeDimensionOverrideByName("rows", 4)
            Gpu.Attach(so, Nothing)
            Using m As New Microsoft.ML.OnnxRuntime.InferenceSession(Actor.CardModel(dir), so), r As New CardRunner(m, Path.Combine(dir, "language_model_fp16.onnx_data"), 2)
                Say(True, $"model for cards opened in {clock.Elapsed.TotalSeconds:0.0} s")
                For i = 0 To right.Length - 1
                    clock.Restart()
                    ' the second line starts two steps later: the two must not disturb each other
                    Dim first = i, second = Math.Max(0, i - 2)
                    For b = 0 To 3
                        Dim n = If(b < 2, first, second)
                        For j = 0 To 1023 : r.Input(b * 1024 + j) = CSng(0.4 * Math.Sin(n * 7.1 + j * (0.37 + n * 0.05) + (b Mod 2) * 1.3)) : Next
                    Next
                    r.Place(0, first)
                    r.Place(1, second)
                    r.Go()
                    Dim far = Enumerable.Range(0, 9).Max(Function(q) Math.Max(Math.Abs(r.Scores(q * 1024) - right(first)(q)), Math.Abs(r.Scores(2 * 8194 + q * 1024) - right(second)(q))))
                    Say(far < 0.1, $"step {i}: {clock.Elapsed.TotalSeconds:0.00} s, off by {far:0.000}")
                Next
            End Using
        End Using
    End Sub

    ''' <summary>The model for cards on DirectML. Whole lines would take hours on the software card.</summary>
    Private Sub OnCard()
        SoftCard.Use()
        Say(True, "DirectML accepts the software card")
        Dim clock = Stopwatch.StartNew(), rnd As New Random(1)
        Using so As New Microsoft.ML.OnnxRuntime.SessionOptions
            so.EnableMemoryPattern = False
            Gpu.Attach(so, Nothing)
            Using m As New Microsoft.ML.OnnxRuntime.InferenceSession(Path.Combine(Paths.Tools, "turbo", "conditional_decoder.onnx"), so)
                Say(True, $"sound part opened in {clock.Elapsed.TotalSeconds:0.0} s")
                For i = 1 To 2
                    clock.Restart()
                    Dim tokens = Enumerable.Range(0, 300).Select(Function(q) CLng(rnd.Next(6561))).ToArray()
                    Dim feed = {Microsoft.ML.OnnxRuntime.NamedOnnxValue.CreateFromTensor("speech_tokens", New Microsoft.ML.OnnxRuntime.Tensors.DenseTensor(Of Long)(tokens, {1, 300})),
                                Microsoft.ML.OnnxRuntime.NamedOnnxValue.CreateFromTensor("speaker_embeddings", New Microsoft.ML.OnnxRuntime.Tensors.DenseTensor(Of Single)(Enumerable.Repeat(0.05F, 192).ToArray(), {1, 192})),
                                Microsoft.ML.OnnxRuntime.NamedOnnxValue.CreateFromTensor("speaker_features", New Microsoft.ML.OnnxRuntime.Tensors.DenseTensor(Of Single)(Enumerable.Repeat(-6.0F, 40000).ToArray(), {1, 500, 80}))}
                    Using r = m.Run(feed)
                        Dim w = r.First().AsTensor(Of Single)().ToArray()
                        Say(w.Length = 48000 AndAlso w.All(Function(v) Single.IsFinite(v) AndAlso Math.Abs(v) < 2), $"sound part, 2 s of sound in {clock.Elapsed.TotalSeconds:0.0} s, {w.Length} samples")
                    End Using
                Next
            End Using
        End Using
        Steps()
    End Sub

    ''' <summary>A very small book through the whole of live narration. Needs the big downloads, so it is not part of the usual test.</summary>
    Private Sub Live()
        Dim missing = Asset.Missing(Asset.ForLive(False))
        Say(missing.Count = 0, "live narration is in place " & String.Join(", ", missing.Select(Function(a) a.Id)))
        Dim b As New Book With {.Title = "Δοκιμή", .Language = "el"}
        b.Chapters.Add(New Chapter With {.Title = "", .Text = "Η Κατερίνα άνοιξε την πόρτα." & vbLf & vbLf & "— Άργησες πολύ απόψε, είπε στον Στάθη."})
        Dim watch = Stopwatch.StartNew()
        Dim m As New Maker(New Voice(Path.Combine(Paths.Tools, "voice")), Path.Combine(_out, "live-work")) With {
            .Directed = Sub(x) Say(x.Chapters(0).Acts.All(Function(a) a.Done), $"directed in {watch.Elapsed.TotalSeconds:0} s: " & String.Join(" / ", x.Chapters(0).Acts.Select(Function(a) $"{a.Who} {a.Mood} {a.Level} {a.Text}")))}
        Dim files = m.Run(b, New MakeOptions With {.Live = True}, New List(Of Saying), Path.Combine(_out, "live"), Nothing, CancellationToken.None)
        Say(files.Count = 1 AndAlso New FileInfo(files(0)).Length > 10000, $"live audiobook in {watch.Elapsed.TotalSeconds:0} s: {New FileInfo(files(0)).Length} bytes")
    End Sub

    Private Sub Wait(ms As Integer)
        Dim t = Stopwatch.StartNew()
        While t.ElapsedMilliseconds < ms
            Application.DoEvents()
            Thread.Sleep(10)
        End While
    End Sub

    Private Function Until(done As Func(Of Boolean), seconds As Integer) As Boolean
        Dim t = Stopwatch.StartNew()
        While Not done() AndAlso t.Elapsed.TotalSeconds < seconds : Wait(50) : End While
        Return done()
    End Function

    Private Sub Shot(f As Form, name As String)
        Wait(500)
        Using b As New Bitmap(f.Width, f.Height)
            If _screen Then
                f.Activate()
                Wait(200)
                Using g = Graphics.FromImage(b) : g.CopyFromScreen(f.Location, Point.Empty, b.Size) : End Using
            Else
                f.DrawToBitmap(b, New Rectangle(Point.Empty, b.Size))
            End If
            b.Save(Path.Combine(_out, name & ".png"))
        End Using
        CheckLayout(f, name)
    End Sub

    ''' <summary>Finds controls that stick out of their parent, overlap, or have text that does not fit.</summary>
    Private Sub CheckLayout(c As Control, name As String)
        Dim shown = c.Controls.Cast(Of Control).Where(Function(k) k.Visible AndAlso k.Width > 0).ToList()
        For Each k In shown
            If TypeOf k Is ListBox Then
                Dim l = DirectCast(k, ListBox)
                Say(l.SelectedIndex < l.Items.Count, $"{name}: {k.GetType().Name} row {l.SelectedIndex} of {l.Items.Count}, {l.SelectedIndices.Count} selected")
                Continue For
            End If
            Dim id = $"{name}: {k.GetType().Name} '{k.Text.Substring(0, Math.Min(40, k.Text.Length))}'"
            If k.Left < -1 OrElse k.Top < -1 OrElse k.Right > c.ClientSize.Width + 1 OrElse k.Bottom > c.ClientSize.Height + 1 Then Say(False, id & $" sticks out {k.Bounds} of {c.ClientSize}")
            If TypeOf k Is Btn AndAlso k.Text <> "" Then
                Dim b = DirectCast(k, Btn)
                If TextWidth(b.Text, b.Font) + If(b.IconName Is Nothing, 0, Dip(b.IconSize + 8)) + If(b.ShowArrow, Dip(28), 0) > b.Width - Dip(8) Then Say(False, id & " text is cut")
            End If
            If TypeOf k Is Label AndAlso k.Text <> "" Then
                Dim need = TextRenderer.MeasureText(k.Text, k.Font, New Size(k.Width, 9999), TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix)
                If need.Height > k.Height + Dip(4) AndAlso Not DirectCast(k, Label).AutoEllipsis Then Say(False, id & $" needs {need.Height} px, has {k.Height}")
            End If
            CheckLayout(k, name)
        Next
        For i = 0 To shown.Count - 1
            For j = i + 1 To shown.Count - 1
                If TypeOf shown(i) Is EmptyView OrElse TypeOf shown(j) Is EmptyView Then Continue For
                If shown(i).Bounds.IntersectsWith(shown(j).Bounds) Then Say(False, $"{name}: {shown(i).GetType().Name} '{shown(i).Text}' overlaps {shown(j).GetType().Name} '{shown(j).Text}'")
            Next
        Next
    End Sub

    Private Sub Windows(tag As String, books As String, full As Boolean, make As Boolean)
        Dim made = Path.Combine(_out, "made-" & tag)
        Dim settings As New AppSettings With {.WindowW = Dip(1360), .WindowH = Dip(840), .SaveFolder = made}
        settings.Make.Steps = 5
        Dim work As New Worker(settings, New List(Of Job))
        Dim over = False, good = 0, bad = 0
        AddHandler work.Finished, Sub(d, f)
                                      over = True
                                      good = d
                                      bad = f
                                  End Sub
        Using f As New MainForm(settings, work)
            f.Show()
            If _screen Then f.TestFont()
            Shot(f, tag & "-0-empty")
            ' a folder with everything in it, plus a file that is not what it says
            Dim broken = Path.Combine(_out, "Χαλασμένο βιβλίο.epub")
            File.WriteAllText(broken, "x")
            f.AddFiles({books, broken})
            Wait(400)
            Shot(f, tag & "-1-opening")
            Dim opened = Until(Function() work.Jobs.All(Function(j) j.State = JobState.Ready OrElse j.State = JobState.Failed), 900)
            Say(opened, "all books were opened")
            For Each j In work.Jobs
                Say(j.State = JobState.Ready OrElse j.Files(0) = broken, $"{Path.GetFileName(j.Files(0))}: {j.State} {j.Message} {j.Book?.Chapters.Count} chapters, OCR {j.Book?.OcrPages} pages {j.Book?.OcrSure:0}%")
            Next
            For i = 0 To work.Jobs.Count - 1
                f.TestSelect(i)
                Shot(f, tag & "-2-book-" & i)
                Say(f.TestCutLines() = 0, $"book {i}: {f.TestCutLines()} lines end in the middle of a word")
            Next
            f.TestSelect(0)
            If make Then
                ' short versions, so that the test does not take an hour
                For i = 0 To work.Jobs.Count - 1
                    If work.Jobs(i).Book Is Nothing Then Continue For
                    f.TestSelect(i)
                    For k = 0 To work.Jobs(i).Book.Chapters.Count - 1
                        f.TestChapter(k)
                        f.TestType("Αυτό είναι ένα μικρό κείμενο για δοκιμή." & vbCrLf & vbCrLf & "Στις 3 Μαΐου 1921 τελείωσε.")
                    Next
                    Say(work.Jobs(i).Book.Chapters.All(Function(c) c.Text.EndsWith("1921 τελείωσε.") AndAlso c.Paragraphs().Count = 2), "typed text is kept")
                Next
                work.Jobs(0).Options = New MakeOptions With {.Format = "mp3", .Steps = 5, .Voice = "M1"}
                Dim want = work.Startable().Count
                f.TestStart()
                Until(Function() work.Current IsNot Nothing AndAlso work.Current.Fraction > 0.05, 120)
                work.Pause(True)
                Shot(f, tag & "-3-working")
                ' sentences that were already being read may still finish
                Dim holds = False
                For n = 1 To 15
                    Dim held = If(work.Current?.Fraction, -1)
                    Wait(4000)
                    holds = work.Paused AndAlso held = If(work.Current?.Fraction, -2)
                    If holds Then Exit For
                Next
                ' the second round finds its sentences ready from the first one, and can be over before the pause
                Say(holds OrElse over, If(holds, "pause holds", "finished before the pause: " & over))
                work.Pause(False)
                If full Then
                    work.StopAll()
                    Say(Until(Function() Not work.Running, 60), "stop works")
                    Say(work.Startable().Count > 0, "stopped books can go on")
                    f.TestStart()
                End If
                Dim ended = Until(Function() over, 1500)
                Dim files = If(Directory.Exists(made), Directory.GetFiles(made, "*", SearchOption.AllDirectories), {})
                Say(ended AndAlso bad = 0 AndAlso good > 0 AndAlso files.Any(Function(n) n.EndsWith(".m4b")) AndAlso files.Any(Function(n) n.EndsWith(".mp3")) AndAlso Not files.Any(Function(n) n.Contains(".part")), $"made {good} of {want}, {bad} failed, {files.Length} files: " & String.Join(" | ", files.Select(Function(n) Path.GetRelativePath(made, n) & " " & New FileInfo(n).Length)))
                For Each j In work.Jobs.Where(Function(x) x.State = JobState.Failed AndAlso x.Files(0) <> broken) : Say(False, j.Name() & ": " & j.Message) : Next
                Shot(f, tag & "-4-done")
            End If
            f.Size = f.MinimumSize
            Shot(f, tag & "-5-small")
            ' live narration: the buttons of the main window and the window with the roles
            Dim scene = "Η πόρτα άνοιξε αργά. Η Κατερίνα στάθηκε στο κατώφλι και κράτησε την ανάσα της, γιατί κάποιος ήταν μέσα στο σπίτι." & vbLf & vbLf & "— Ποιος είναι εκεί; ψιθύρισε." & vbLf & vbLf & "— Εγώ είμαι, μη φοβάσαι, είπε ο Στάθης. Ήρθα νωρίτερα." & vbLf & vbLf & "— Με τρόμαξες! φώναξε εκείνη."
            For Each j In work.Jobs.Where(Function(x) x.Book IsNot Nothing)
                j.Book.Chapters(0).Text = scene
                j.Book.Chapters(0).Acts = Nothing
                j.Book.Chapters(0).Acts = Acts.For_(j.Book.Chapters(0))
                Dim who = {"Κατερίνα", "Στάθης", "Στάθης", "Κατερίνα"}, n1 = 0
                For Each a In j.Book.Chapters(0).Acts
                    If a.Speech Then a.Who = who(Math.Min(n1, 3)) : n1 += 1
                    a.Mood = "αγωνία" : a.Done = True
                Next
                j.Book.Cast = New List(Of CastMember) From {New CastMember With {.Name = "Κατερίνα", .Sex = "f", .Voice = "F2"}, New CastMember With {.Name = "Στάθης", .Voice = "M1"}}
            Next
            settings.Make.Live = True
            f.TestSelect(1) : f.TestSelect(0)
            Shot(f, tag & "-5-small-live")
            f.Size = New Size(Dip(1360), Dip(840))
            Shot(f, tag & "-5-live")
            Using d As New DirectionDialog(work.Jobs(0).Book, 0, "F1")
                d.Show(f)
                Shot(d, tag & "-10-direction")
                d.TestPick(1, 3)
                Shot(d, tag & "-11-lines")
                d.RenameTo(d.TestCast("Στάθης"), "Κατερίνα")
                Say(d.TestCast("Στάθης") Is Nothing, "two characters become one")
                If work.Jobs(0).Book.Chapters.Count > 1 Then
                    d.TestChapter(1)
                    Shot(d, tag & "-12-empty-chapter")
                End If
                Say(work.Jobs(0).Book.Cast.Count = 2, "the book keeps its roles until Save")
                d.Apply()
                Say(work.Jobs(0).Book.Cast.Count = 1 AndAlso work.Jobs(0).Book.Chapters(0).Acts.Where(Function(a) a.Speech).All(Function(a) a.Who = "Κατερίνα"), "Save changes the roles")
            End Using
            settings.Make.Live = False
            f.TestSelect(1) : f.TestSelect(0)
            Dim dialogs As (Form, String)() = {(New SettingsDialog(settings), "6-settings"), (New SayingsDialog(settings, "Ο κ. Παπαδόπουλος γεννήθηκε στις 3 Μαΐου 1921."), "7-words"), (New RenameDialog("Κεφάλαιο 1"), "8-rename"), (New CountdownDialog(True), "9-countdown")}
            For Each d In dialogs
                Using d.Item1
                    d.Item1.Show(f)
                    Shot(d.Item1, tag & "-" & d.Item2)
                End Using
            Next
            Dim n0 = work.Jobs.Count
            work.Remove(work.Jobs(0))
            Say(work.Jobs.Count = n0 - 1, "removing works")
        End Using
        Until(Function() Not work.Running, 30)
    End Sub
End Module
