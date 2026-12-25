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
                ListenLive()
            Catch ex As Exception
                Say(False, "live narration: " & ex.ToString())
            End Try
            Say(True, "finished")
            Return
        End If
        Usage.Pretend = 6700L << 20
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

    ''' <summary>A few steps with real text: the numbers of the card must be those of the processor.</summary>
    Private Sub Steps(dir As String)
        Dim names = {"processor", "card"}, runs(1) As Stepper, lines_(1)() As Actor.Line, clock = Stopwatch.StartNew(), cardParts As New List(Of Microsoft.ML.OnnxRuntime.InferenceSession)
        Dim words_ As New Words(Path.Combine(dir, "tokenizer.json")), rows As New List(Of Single())
        Using m As New Microsoft.ML.OnnxRuntime.InferenceSession(Path.Combine(dir, "text_embed_q4.onnx"))
            For Each s In {"Η πόρτα άνοιξε.", "Έλα."}
                Dim ids = words_.Codes(s).Append(101).Select(Function(i) CLng(i)).ToArray()
                Using r = m.Run({Microsoft.ML.OnnxRuntime.NamedOnnxValue.CreateFromTensor("ids", New Microsoft.ML.OnnxRuntime.Tensors.DenseTensor(Of Long)(ids, {1, ids.Length}))}) : rows.Add(r.First().AsTensor(Of Single)().ToArray()) : End Using
            Next
        End Using
        For k = 0 To 1
            Using so As New Microsoft.ML.OnnxRuntime.SessionOptions
                so.AddFreeDimensionOverrideByName("lines", 2)
                so.AddFreeDimensionOverrideByName("take", Stepper.CardTake)
                If k = 1 Then so.EnableMemoryPattern = False : so.EnableProfiling = True : so.ProfileOutputPathPrefix = Path.Combine(_out, "card") : Gpu.Attach(so, Nothing)
                clock.Restart()
                Dim parts As New List(Of Microsoft.ML.OnnxRuntime.InferenceSession)
                For Each p In {"card-sound", "card-patch", "mixed-words"}
                    clock.Restart()
                    parts.Add(New Microsoft.ML.OnnxRuntime.InferenceSession(Actor.StepModel(dir, p), so))
                    Say(True, $"{p} on the {names(k)} opened in {clock.Elapsed.TotalSeconds:0.0} s")
                Next
                If k = 1 Then cardParts = parts
                runs(k) = New Stepper(parts.ToArray(), 2, Stepper.CardTake, k = 1)
            End Using
            ' lines of different lengths: the two must not disturb each other
            lines_(k) = rows.Select(Function(r, n) New Actor.Line(r, 0, "x", 2, n, 100, CancellationToken.None)).ToArray()
        Next
        For i = 0 To 2
            Dim took = ""
            For k = 0 To 1
                clock.Restart()
                runs(k).Begin(lines_(k))
                runs(k).Go()
                took &= $" {clock.Elapsed.TotalSeconds:0.0} s on the {names(k)}"
            Next
            Dim far = 0.0
            For n = 0 To 1
                Dim l = lines_(0)(n), speaks = l.At >= l.Length, from = n
                If speaks Then far = Math.Max(far, Enumerable.Range(from * 256, 256).Max(Function(q) Math.Abs(runs(0).Patches(q) - runs(1).Patches(q))))
                far = Math.Max(far, Enumerable.Range(from * 2, 2).Max(Function(q) Math.Abs(runs(0).Ends(q) - runs(1).Ends(q))) / 10)
                For k = 0 To 1
                    ' both go on from the processor's patch
                    If speaks Then lines_(k)(n).Found.Add(runs(0).Patches.Skip(n * 256).Take(256).ToArray())
                    lines_(k)(n).At = If(speaks, lines_(k)(n).At + 1, Math.Min(l.Length, lines_(k)(n).At + Stepper.CardTake))
                Next
            Next
            Say(far < 0.35, $"step {i}: off by {far:0.000};{took}")
        Next
        ' everything has to run on the card: a part that falls back to the processor costs a trip there and back
        For Each m In cardParts
            Dim f = m.EndProfiling(), text As Byte()
            Using st As New FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete), copy As New MemoryStream : st.CopyTo(copy) : text = copy.ToArray() : End Using
            Using doc = System.Text.Json.JsonDocument.Parse(text)
                Dim nodes = doc.RootElement.EnumerateArray().Where(Function(e) e.GetProperty("cat").GetString() = "Node" AndAlso e.GetProperty("name").GetString().EndsWith("_kernel_time")).Select(
                    Function(e) (Where:=e.GetProperty("args").GetProperty("provider").GetString(), Op:=e.GetProperty("args").GetProperty("op_name").GetString())).ToList()
                For Each g In nodes.GroupBy(Function(n) n.Where) : Say(True, $"{Path.GetFileName(f)}: {g.Key} {g.Count()} nodes: {String.Join(", ", g.GroupBy(Function(n) n.Op).OrderByDescending(Function(o) o.Count()).Take(8).Select(Function(o) o.Key & " " & o.Count()))}") : Next
            End Using
            Try : File.Delete(f) : Catch ex As IOException : End Try
        Next
        runs(0).Dispose() : runs(1).Dispose()
    End Sub

    ''' <summary>The expressive voice on DirectML. Whole lines would take hours on the software card.</summary>
    Private Sub OnCard()
        SoftCard.Use()
        Say(True, "DirectML accepts the software card")
        Dim clock = Stopwatch.StartNew(), rnd As New Random(1), dir = Path.Combine(Paths.Tools, "vox")
        Dim x = Enumerable.Range(0, 64 * 48).Select(Function(q) CSng(rnd.NextDouble() * 2 - 1)).ToArray(), waves(1)() As Single
        For k = 0 To 1
            Using so As New Microsoft.ML.OnnxRuntime.SessionOptions
                If k = 1 Then so.EnableMemoryPattern = False : Gpu.Attach(so, Nothing)
                Using m As New Microsoft.ML.OnnxRuntime.InferenceSession(Path.Combine(dir, "vae_decoder_q4c8.onnx"), so)
                    clock.Restart()
                    Using r = m.Run({Microsoft.ML.OnnxRuntime.NamedOnnxValue.CreateFromTensor("latents", New Microsoft.ML.OnnxRuntime.Tensors.DenseTensor(Of Single)(x, {1, 64, 48}))}) : waves(k) = r.First().AsTensor(Of Single)().ToArray() : End Using
                    Dim w = waves(k)
                    Say(w.Length = 12 * 7680 AndAlso w.All(Function(v) Single.IsFinite(v)), $"sound part, 1.9 s of sound in {clock.Elapsed.TotalSeconds:0.0} s")
                End Using
            End Using
        Next
        Dim off = Enumerable.Range(0, waves(0).Length).Max(Function(q) Math.Abs(waves(0)(q) - waves(1)(q)))
        Say(off < 0.05, $"sound part of the card is off by {off:0.000}")
        Steps(dir)
    End Sub

    ''' <summary>The Listen button with the live voice: the first line has to be heard soon, and the rest after it.</summary>
    Private Sub ListenLive()
        Dim book = Path.Combine(_out, "Δοκιμή ακρόασης.txt")
        File.WriteAllText(book, "Η πόρτα άνοιξε αργά." & vbLf & vbLf & "Κανείς δεν μίλησε. Ο Στάθης κοίταξε τη θάλασσα.")
        Dim settings As New AppSettings With {.SaveFolder = Path.Combine(_out, "live")}
        settings.Make.Live = True
        Dim work As New Worker(settings, New List(Of Job))
        Using f As New MainForm(settings, work)
            f.Show()
            f.AddFiles({book})
            Say(Until(Function() work.Jobs.Count = 1 AndAlso work.Jobs(0).State = JobState.Ready, 60), "the book for listening is open")
            f.TestSelect(0)
            Dim watch = Stopwatch.StartNew()
            f.TestListen()
            Dim first = Until(Function() f.Played >= 1, 900), soon = watch.Elapsed.TotalSeconds
            Dim again = Until(Function() f.Played >= 2, 900)
            Say(first AndAlso again, $"Listen with the live voice: first line after {soon:0} s, {f.Played} lines after {watch.Elapsed.TotalSeconds:0} s")
            f.TestListen()
            Wait(500)
            Say(Until(Function() work.Release(), 120), "Listen stops")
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
            ' the bar of the Listen button
            Dim heard As New Listening(True)
            f.TestBar(heard)
            Say(heard.Now().Share < 0, "Listen: loading")
            heard.Prepare(1, 0.4)
            f.TestBar(heard)
            Shot(f, tag & "-5-listen-check")
            heard.Lines(5)
            heard.Line(0, 1, 0.6)
            f.TestBar(heard)
            Say(heard.Now().Share = 0.6 AndAlso heard.Now().Text.Contains("60%"), "Listen: " & heard.Now().Text)
            Shot(f, tag & "-5-listen-line")
            heard.Playing(1, 10)
            f.TestBar(heard)
            Say(heard.Now().Text.Contains("2"), "Listen: " & heard.Now().Text)
            f.TestBar(Nothing)
            Using d As New DirectionDialog(work.Jobs(0).Book, 0, "F1")
                d.Show(f)
                Shot(d, tag & "-10-direction")
                d.Hint(Lang.T("Ετοιμάζεται η γραμμή 1 από 5: 60%", "Making line 1 of 5: 60%"), 0.6)
                Shot(d, tag & "-10-direction-listen")
                d.Hint("", Double.NaN)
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
            Dim dialogs As (Form, String)() = {(New SettingsDialog(settings), "6-settings"), (New ModelsDialog(Nothing), "6-models"), (New SayingsDialog(settings, "Ο κ. Παπαδόπουλος γεννήθηκε στις 3 Μαΐου 1921."), "7-words"), (New RenameDialog("Κεφάλαιο 1"), "8-rename"), (New CountdownDialog(True), "9-countdown")}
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
        ' deleting models, at the very end
        If Lang.Greek Then Return
        Dim voices = ModelInfo.All().First(Function(m) m.Name = "Supertonic 3"), scans = ModelInfo.All().First(Function(m) m.Name = "Tesseract"), before = voices.Size
        work.GetVoice()
        Say(InUse.List().Any(Function(n) n.StartsWith("Supertonic")), "loaded: " & String.Join(", ", InUse.List()))
        Say(Until(Function() work.Release(), 20), "models are closed")
        Say(voices.Delete() AndAlso voices.Size = 0 AndAlso scans.Delete() AndAlso scans.Size = 0, $"deleted {Fmt.Bytes(before)}")
    End Sub
End Module
