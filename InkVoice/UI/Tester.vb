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
        Dim small As Single()() = {
            ({-0.58F, 1.62F, -0.07F, 0.43F, 0.76F, -0.68F, 1.03F, -2.24F, -2.36F}),
            ({-1.17F, -0.06F, -1.05F, -2.7F, 0.02F, -0.81F, -2.34F, -15.67F, -15.71F}),
            ({-0.76F, -2.02F, -2.17F, -1.9F, -1.8F, -1.34F, -2.62F, -11.11F, -11.03F}),
            ({1.21F, 0.98F, 0.92F, -0.08F, -0.04F, 1.22F, 0.44F, 0.19F, 0.17F}),
            ({0.09F, 0.77F, -0.1F, 0.66F, 0.23F, 1.55F, 2.94F, 9.92F, 9.85F}),
            ({1.36F, 0.7F, 1.33F, -0.98F, 0.13F, 0.67F, 1.51F, -2.22F, -2.27F}),
            ({0.21F, 0.19F, 1.53F, 0.1F, 0.54F, -0.43F, -1.01F, 6.85F, 6.9F}),
            ({0.84F, -0.59F, -0.46F, 1.22F, -0.55F, 0.07F, -0.47F, -5.18F, -5.18F})}
        For Each f In Directory.GetFiles("tests\card", "*.onnx").OrderBy(Function(x) x.Length)
            Dim clock = Stopwatch.StartNew(), want = If(f.Contains("30"), right, small), here = Path.Combine(Paths.Tools, "actor", Path.GetFileName(f))
            File.Copy(f, here, True)
            Try
                Using so As New Microsoft.ML.OnnxRuntime.SessionOptions
                    so.EnableMemoryPattern = False
                    Gpu.Attach(so, Nothing)
                    Using m As New Microsoft.ML.OnnxRuntime.InferenceSession(here, so), r As New CardRunner(m, Path.Combine(Paths.Tools, "actor", "language_model_fp16.onnx_data"))
                        Say(True, $"{Path.GetFileName(f)} opened in {clock.Elapsed.TotalSeconds:0.0} s")
                        For i = 0 To want.Length - 1
                            clock.Restart()
                            For b = 0 To 1
                                For j = 0 To 1023 : r.Input(b * 1024 + j) = CSng(0.4 * Math.Sin(i * 7.1 + j * (0.37 + i * 0.05) + b * 1.3)) : Next
                            Next
                            r.Go(i)
                            Dim at = i, far = Enumerable.Range(0, 9).Max(Function(q) Math.Abs(r.Scores(Math.Min(q * 1024, 8193)) - want(at)(q)))
                            Say(far < 0.1, $"step {i}: {clock.Elapsed.TotalSeconds:0.00} s, off by {far:0.000}")
                        Next
                    End Using
                End Using
            Catch ex As Exception
                Say(False, Path.GetFileName(f) & ": " & ex.Message)
            End Try
        Next
    End Sub

    ''' <summary>The expressive voice on DirectML, line by line.</summary>
    Private Sub OnCard()
        Dim missing = Asset.Missing(Asset.ForLive(True).Where(Function(i) i <> "director" AndAlso Not i.StartsWith("llama") AndAlso i <> "whisper-gpu"))
        Say(missing.Count = 0, "files for the card are in place " & String.Join(", ", missing.Select(Function(a) a.Id)))
        SoftCard.Use()
        Say(True, "DirectML accepts the software card")
        Steps()
        Dim sample As Single()
        Using v As New Voice(Path.Combine(Paths.Tools, "voice"))
            Dim s = v.Speak("Η νύχτα έπεσε γρήγορα πάνω από το χωριό. Κανείς δεν μιλούσε, μα όλοι ήξεραν πως κάτι είχε αλλάξει για πάντα.", "el", "F1", 8, 1.0, 11)
            sample = Enumerable.Range(0, CInt(s.LongLength * Actor.Rate \ v.Rate)).Select(Function(i) s(CInt(Math.Min(s.Length - 1, i * CLng(v.Rate) \ Actor.Rate)))).ToArray()
        End Using
        Using a As New Actor(Path.Combine(Paths.Tools, "actor"), New GpuInfo With {.Name = "software card"}, False), ear As New Ear(False)
            a.Meet("F1", sample)
            a.EndOfMeeting()
            Dim n = 0
            For Each line In {"Η Κατερίνα άνοιξε αργά την πόρτα.", "Ποιος είναι εκεί; ρώτησε ο Στάθης.", "Κανείς δεν απάντησε εκείνο το βράδυ."}
                Dim words0 = a.Think_, sound0 = a.Sound_
                Dim w = a.Speak(line, "el", "F1", New Manner With {.Strength = 0.5, .Hold = 0.5}, 5, CancellationToken.None)
                n += 1
                File.WriteAllBytes(Path.Combine(_out, $"card-{n}.wav"), Wav.Make(w, Actor.Rate))
                Dim heard = ear.Hear(w, Actor.Rate, "el", CancellationToken.None), mark = Ear.Match(Ear.Sound(line, Nothing), Ear.Sound(heard, Nothing))
                Say(a.Device IsNot Nothing AndAlso mark > 0.6, $"on the card, line {n}: {w.Length / Actor.Rate:0.0} s of sound, words {a.Think_ - words0:0.0} s on {If(a.Device, "processor")}, sound {a.Sound_ - sound0:0.0} s on {If(a.SoundDevice, "processor")}, {mark:0.00} '{heard}'")
            Next
        End Using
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
