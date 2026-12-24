Imports System.IO
Imports System.Threading
Imports Xunit

''' <summary>Tests with the real engines. They run when PV_BASE points to a folder with "tools" in it.</summary>
Public Class LiveTests
    Private Shared ReadOnly Base As String = Environment.GetEnvironmentVariable("PV_BASE")
    Private ReadOnly _o As Xunit.Abstractions.ITestOutputHelper

    Public Sub New(o As Xunit.Abstractions.ITestOutputHelper)
        _o = o
        If Base <> "" Then Paths.BaseDir = Base
    End Sub

    Private Shared Function Data(ParamArray n As String()) As String()
        Return n.Select(Function(x) Path.Combine(AppContext.BaseDirectory, "Data", x)).ToArray()
    End Function

    Private Sub Show(b As Book)
        _o.WriteLine($"{b.Title} / {b.Author} / {b.Language} / ocr {b.OcrPages} pages {b.OcrSure:0.0}% / cover {b.Cover?.Length}")
        For Each c In b.Chapters
            _o.WriteLine($"## [{If(c.Include, "x", " ")}] {c.Title}")
            For Each p In c.Paragraphs() : _o.WriteLine("   | " & p) : Next
        Next
    End Sub

    <Fact>
    Public Sub Pdf_with_text()
        Dim b = Reader.Open(Data("text.pdf"), New ReadOptions, CancellationToken.None)
        Show(b)
        Assert.Equal("Μ. Δοκιμίδης", b.Author)
        Assert.Equal({"ΚΕΦΑΛΑΙΟ ΠΡΩΤΟ", "ΚΕΦΑΛΑΙΟ ΔΕΥΤΕΡΟ", "ΕΠΙΛΟΓΟΣ"}, b.Chapters.Select(Function(c) c.Title))
        Assert.Equal({15, 12, 1}, b.Chapters.Select(Function(c) c.Paragraphs().Count))
        Dim all = String.Join(" ", b.Chapters.Select(Function(c) c.Text))
        Assert.DoesNotContain("ΔΟΚΙΜΙΔΗΣ", all) : Assert.DoesNotContain("ΝΗΣΙΟΥ", all) : Assert.DoesNotContain("προίκα", all)
        Assert.NotNull(b.Cover)
    End Sub

    <Fact>
    Public Sub Scanned_pdf_reads_almost_like_the_original()
        If Base = "" Then Return
        Dim t = Reader.Open(Data("text.pdf"), New ReadOptions, CancellationToken.None)
        Dim clock = Stopwatch.StartNew()
        Dim b = Reader.Open(Data("scan.pdf"), New ReadOptions, CancellationToken.None)
        _o.WriteLine("seconds " & clock.Elapsed.TotalSeconds)
        Show(b)
        Assert.Equal(t.Chapters.Select(Function(c) c.Title), b.Chapters.Select(Function(c) c.Title))
        Assert.Equal(t.Chapters.Select(Function(c) c.Paragraphs().Count), b.Chapters.Select(Function(c) c.Paragraphs().Count))
        Dim words = Function(x As Book) x.Chapters.SelectMany(Function(c) c.Text.Split({" "c, vbLf(0)}, StringSplitOptions.RemoveEmptyEntries)).ToList()
        Dim a = words(t), z = words(b), same = a.Zip(z).Where(Function(p) p.First = p.Second).Count()
        _o.WriteLine($"{same} of {a.Count} words are the same")
        Assert.True(a.GroupBy(Function(w) w).Sum(Function(g) Math.Min(g.Count(), z.Where(Function(w) w = g.Key).Count())) > a.Count * 0.98)
    End Sub

    <Fact>
    Public Sub Photos_of_pages()
        If Base = "" Then Return
        Dim b = Reader.Open(Data("photo 1.jpg", "photo 2.jpg"), New ReadOptions, CancellationToken.None)
        Show(b)
        Assert.Contains(b.Chapters, Function(c) c.Text.Contains("καΐκι"))
    End Sub

    <Fact>
    Public Sub Rounded_lengths_sound_the_same()
        If Base = "" Then Return
        Using v As New Voice(Path.Combine(Base, "tools", "voice"), New GpuInfo With {.Index = 0, .Name = "none"})
            Assert.Null(v.Card)
            Dim t = "Το καΐκι έφτασε στο λιμάνι λίγο πριν ξημερώσει."
            Dim a = v.Speak(t, "el", "M1", 8, 1.05, 1)
            v.RoundAlways = True
            Dim b = v.Speak(t, "el", "M1", 8, 1.05, 1)
            File.WriteAllBytes(Path.Combine(Base, "rounded.wav"), Wav.Make(b, v.Rate))
            Dim n = Math.Min(a.Length, b.Length), diff = 0.0, own = 0.0
            For i = 0 To n - 1 : diff += (a(i) - b(i)) ^ 2 : own += a(i) ^ 2 : Next
            _o.WriteLine($"lengths {a.Length} {b.Length}, difference {Math.Sqrt(diff / own):0.0000}")
            Assert.InRange(b.Length, a.Length * 0.97, a.Length * 1.03)
        End Using
    End Sub

    <Theory>
    <InlineData("m4b")> <InlineData("mp3")> <InlineData("mp3one")>
    Public Sub Makes_an_audiobook(format As String)
        If Base = "" Then Return
        Dim out = Path.Combine(Base, "out-" & format)
        If Directory.Exists(out) Then Directory.Delete(out, True)
        Dim src = Reader.Open(Data("text.pdf"), New ReadOptions, CancellationToken.None)
        src.Chapters(0).Text = String.Join(vbLf & vbLf, src.Chapters(0).Paragraphs().Take(5))
        src.Chapters(1).Text = String.Join(vbLf & vbLf, src.Chapters(1).Paragraphs().Take(3))
        Using v As New Voice(Path.Combine(Base, "tools", "voice"))
            Dim m As New Maker(v, Path.Combine(Base, "work", "t"))
            Dim opt As New MakeOptions With {.Format = format}
            Dim clock = Stopwatch.StartNew()
            Dim last = 0.0
            ' stop in the middle, then go on
            If format = "m4b" Then
                Using stop_ As New CancellationTokenSource
                    Assert.ThrowsAny(Of OperationCanceledException)(Sub() m.Run(src, opt, Nothing, out, Sub(p) If p.Fraction > 0.3 Then stop_.Cancel(), stop_.Token))
                End Using
                Assert.False(Directory.Exists(out) AndAlso Directory.GetFiles(out).Length > 0)
            End If
            Dim files = m.Run(src, opt, Nothing, out, Sub(p)
                                                          Assert.InRange(p.Fraction, 0, 1)
                                                          last = p.Fraction
                                                      End Sub, CancellationToken.None)
            _o.WriteLine($"{clock.Elapsed.TotalSeconds:0.0} s, estimate {Estimate.Audio(src.Letters(), opt):0} s of audio")
            Assert.Equal(1.0, last)
            Assert.Equal(If(format = "mp3", 3, 1), files.Count)
            ' as long as the text needs, not a few seconds
            Dim seconds = files.Sum(Function(f) New FileInfo(f).Length) / (opt.Bitrate * 125.0)
            _o.WriteLine($"{seconds:0} s made")
            Assert.InRange(seconds, Estimate.Audio(src.Letters(), opt) * 0.7, Estimate.Audio(src.Letters(), opt) * 1.5)
            Assert.Equal("<el>γεια</el>".Length + 1, v.Codes("γεια", "el").Length)
            ' again: nothing is overwritten and nothing is read twice
            clock.Restart()
            Dim more = m.Run(src, opt, Nothing, out, Nothing, CancellationToken.None)
            Assert.NotEqual(files(0), more(0))
            Assert.True(clock.Elapsed.TotalSeconds < 12)
        End Using
    End Sub

    <Fact>
    Public Sub Live_narration()
        If Base = "" OrElse Environment.GetEnvironmentVariable("PV_LIVE") = "" Then Return
        Dim t = "Το καΐκι του μπαρμπα-Στάθη έφτασε στο λιμάνι λίγο πριν ξημερώσει." & vbLf & vbLf & "— Άργησες, είπε η Κατερίνα από το σκαλοπάτι." & vbLf & vbLf & "— Ο καιρός φταίει, απάντησε εκείνος και πέταξε το σχοινί. Εσύ γιατί δεν κοιμάσαι;" & vbLf & vbLf &
            "— Ο Νίκος… Ο Νίκος πνίγηκε, ψιθύρισε και ξέσπασε σε κλάματα." & vbLf & vbLf & "— Όχι! Λες ψέματα! φώναξε ο γέρος."
        Dim b As New Book With {.Title = "Ζωντανή δοκιμή", .Language = "el"}
        b.Chapters.Add(New Chapter With {.Title = "Κεφάλαιο 1", .Text = t})
        ' the director and the voices one after the other: a small computer can't hold both
        Dim plan = Path.Combine(Base, "plan.json")
        If Environment.GetEnvironmentVariable("PV_LIVE") = "director" Then
            b.Chapters(0).Acts = Acts.For_(b.Chapters(0))
            Using d As New Director(Nothing) : d.Direct({b.Chapters(0).Acts}, b.Cast, "F1", Nothing, CancellationToken.None) : End Using
            For Each a In b.Chapters(0).Acts : _o.WriteLine($"{If(a.Speech, a.Who, "-")} | {a.Mood} {a.Level} | {a.Text}") : Next
            JsonFile.Save(plan, b)
            Return
        End If
        If File.Exists(plan) Then b = System.Text.Json.JsonSerializer.Deserialize(Of Book)(File.ReadAllText(plan))
        Dim out = Path.Combine(Base, "out-live")
        If Directory.Exists(out) Then Directory.Delete(out, True)
        Using v As New Voice(Path.Combine(Base, "tools", "voice"))
            Dim m As New Maker(v, Path.Combine(Base, "work", "live")), clock = Stopwatch.StartNew()
            Dim f = m.Run(b, New MakeOptions With {.Live = True}, Nothing, out, Nothing, CancellationToken.None)
            For Each a In b.Chapters(0).Acts : _o.WriteLine($"{If(a.Speech, a.Who, "-")} | {a.Mood} {a.Level} | {a.Text}") : Next
            _o.WriteLine(String.Join(", ", b.Cast.Select(Function(c) c.Name & " " & c.Sex & " " & c.Voice)) & $"; {clock.Elapsed.TotalSeconds:0} s")
            Assert.Single(f)
        End Using
    End Sub
End Class
