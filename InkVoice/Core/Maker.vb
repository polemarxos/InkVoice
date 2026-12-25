Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks

Public Class MakeOptions
    Public Property Voice As String = "F1"
    ''' <summary>1 is the normal speed.</summary>
    Public Property Speed As Double = 1.0
    ''' <summary>5 fast, 8 normal, 14 best.</summary>
    Public Property Steps As Integer = 8
    Public Property Pauses As Double = 1.0
    ''' <summary>m4b (one file with chapters), mp3 (one file per chapter), mp3one (one file).</summary>
    Public Property Format As String = "m4b"
    Public Property Bitrate As Integer = 96
    Public Property ReadTitles As Boolean = True
    ''' <summary>Expressive voice, moods, and a voice for every character.</summary>
    Public Property Live As Boolean

    Public Sub Fix()
        If Not InkVoice.Voice.Ids.Contains(Voice) AndAlso Not (Live AndAlso OwnVoices.Exists(Voice)) Then Voice = "F1"
        Speed = Math.Clamp(Speed, 0.7, 1.6)
        Pauses = Math.Clamp(Pauses, 0.4, 2.5)
        If Not {5, 8, 14}.Contains(Steps) Then Steps = 8
        If Not {"m4b", "mp3", "mp3one"}.Contains(Format) Then Format = "m4b"
        If Not {64, 96, 128, 192}.Contains(Bitrate) Then Bitrate = 96
    End Sub

    Public Function Copy() As MakeOptions
        Return DirectCast(MemberwiseClone(), MakeOptions)
    End Function
End Class

Public Class MakeProgress
    Public Property Text As String
    Public Property Fraction As Double
    ''' <summary>Seconds left, or below zero when not known yet.</summary>
    Public Property Left As Double = -1
End Class

''' <summary>Characters per second of speech and of work, to tell how long things take.</summary>
Public Module Estimate
    ''' <summary>Length of the audio in seconds.</summary>
    Public Function Audio(letters As Long, opt As MakeOptions) As Double
        Return letters / 12.6 / opt.Speed * (0.88 + 0.12 * opt.Pauses)
    End Function
End Module

''' <summary>Makes the audio files of a book. Finished sentences and chapters are kept, so a stopped book goes on where it was.</summary>
Public Class Maker
    Private ReadOnly _voice As Voice
    Private ReadOnly _work As String
    Private _stage As Stage
    ''' <summary>Called when the director has finished, with the book and its cast.</summary>
    Public Property Directed As Action(Of Book)
    ''' <summary>Stop when the director has finished, so that the user can look at the suggestions first.</summary>
    Public Property OnlyDirect As Boolean
    ''' <summary>Graphics card for live narration, or Nothing.</summary>
    Public Property Card As GpuInfo
    ''' <summary>The graphics card takes one sentence at a time; three keep it busy.</summary>
    Private ReadOnly Property Threads As Integer
        Get
            If _stage IsNot Nothing Then Return _stage.Together
            Return If(_voice.Card IsNot Nothing, 3, DefaultThreads())
        End Get
    End Property

    Public Shared Function DefaultThreads() As Integer
        Dim n = Environment.ProcessorCount
        Return If(n <= 4, Math.Max(1, n), Math.Clamp(n * 5 \ 8, 3, 16))
    End Function

    ''' <param name="work">Folder for the unfinished parts of this book.</param>
    Public Sub New(voice As Voice, work As String)
        _voice = voice
        _work = work
        Directory.CreateDirectory(work)
    End Sub

    Private Shared Function Hash(ParamArray parts As Object()) As String
        Return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(String.Join(ChrW(1), parts.Select(Function(p) Convert.ToString(p, Globalization.CultureInfo.InvariantCulture)))))).Substring(0, 24).ToLowerInvariant()
    End Function

    Private Class Part
        Public Chapter As Chapter
        Public Pieces As List(Of Piece)
        Public Keys As List(Of String)
        Public File As String
        Public Seconds As Double
        Public Letters As Long
        Public Rate As Integer
        Public Tempo As Double
    End Class

    Public Function Run(book As Book, opt As MakeOptions, sayings As IEnumerable(Of Saying), outDir As String, report As Action(Of MakeProgress), ct As CancellationToken, Optional gate As ManualResetEventSlim = Nothing) As List(Of String)
        Try
            Return RunNow(book, opt, sayings, outDir, report, ct, gate)
        Finally
            _stage?.Dispose()
            _stage = Nothing
        End Try
    End Function

    Private Function RunNow(book As Book, opt As MakeOptions, sayings As IEnumerable(Of Saying), outDir As String, report As Action(Of MakeProgress), ct As CancellationToken, gate As ManualResetEventSlim) As List(Of String)
        opt.Fix()
        Dim lang_ = If(book.Language = "", "el", book.Language)
        Dim used = book.Chapters.Where(Function(c) c.Include).ToList()
        If used.Count = 0 Then Throw New BookException(Lang.T("Δεν έχει επιλεγεί κανένα κεφάλαιο.", "No chapter is selected."))
        Dim script As New Script(lang_, book.Chapters.Select(Function(c) c.Text), sayings, book.OcrPages > 0)
        Dim live = opt.Live AndAlso Stage.Speaks(lang_), start = 0.0
        If OnlyDirect AndAlso Not live Then Throw New BookException(Lang.T("Η ζωντανή αφήγηση δεν υπάρχει ακόμη για αυτή τη γλώσσα.", "Live narration does not exist for this language yet."))
        ' a voice of the user only works in live narration
        If Not live Then opt.Live = False : opt.Fix()
        If live Then
            For Each c In used : c.Acts = Acts.For_(c) : Next
            If used.Any(Function(c) c.Acts.Any(Function(a) Not a.Done)) Then
                start = If(OnlyDirect, 1, 0.15)
                Dim say = Sub(f As Double) report?.Invoke(New MakeProgress With {.Text = Lang.T("Σκηνοθεσία: ποιος μιλάει και πώς", "Directing: who speaks, and how"), .Fraction = f * start})
                say(0)
                Using d As New Director(Card)
                    ' save after every chapter: a stopped book does not start over
                    For i = 0 To used.Count - 1
                        Dim n = i
                        d.Direct({used(i).Acts}, book.Cast, opt.Voice, Sub(f) say((n + f) / used.Count), ct)
                        Directed?.Invoke(book)
                    Next
                End Using
            End If
            Director.GiveVoices(book.Cast, opt.Voice)
            If OnlyDirect Then
                Directed?.Invoke(book)
                Return New List(Of String)
            End If
            _stage = New Stage(_voice, Card, lang_, If(lang_ = "el", New Greek(book.Chapters.Select(Function(c) c.Text)), Nothing))
        End If
        Dim rate_ = If(live, Actor.Rate, _voice.Rate)
        Dim ext = If(opt.Format = "m4b", "m4a", "mp3")
        Dim parts As New List(Of Part)
        For Each c In used
            Dim p As New Part With {.Chapter = c, .Pieces = If(live, script.LivePieces(c, opt.ReadTitles, opt.Voice, book.Cast), script.Pieces(c, opt.ReadTitles)), .Rate = rate_, .Tempo = If(live, opt.Speed, 1.0)}
            If p.Pieces.Count = 0 Then Continue For
            p.Keys = p.Pieces.Select(Function(x) If(live, Hash("live3", x.Text, lang_, OwnVoices.Print(x.Voice), x.How.Style, x.How.Guide, x.Gain), Hash("v2", x.Text, lang_, opt.Voice, opt.Steps, opt.Speed))).ToList()
            p.File = Path.Combine(_work, "c_" & Hash(String.Join(",", p.Keys.Select(Function(k, i) k & ":" & p.Pieces(i).Pause)), opt.Pauses, opt.Bitrate, If(live, opt.Speed, 0), ext) & "." & ext)
            p.Letters = p.Pieces.Sum(Function(x) CLng(x.Text.Length))
            parts.Add(p)
        Next
        If parts.Count = 0 Then Throw New BookException(Lang.T("Δεν υπάρχει κείμενο για ανάγνωση στα επιλεγμένα κεφάλαια.", "There is no text to read in the selected chapters."))
        Dim total = parts.Sum(Function(p) p.Letters)
        CheckSpace(_work, 200L * 1024 * 1024 + parts.Max(Function(p) p.Letters) * 6500)
        CheckSpace(outDir, 50L * 1024 * 1024 + CLng(Estimate.Audio(total, opt) * opt.Bitrate * 125 * 1.1))
        Dim done = 0L, fresh = 0L, clock = Stopwatch.StartNew(), lastShown = 0L, idle = 0L
        For i = 0 To parts.Count - 1
            Dim p = parts(i), name = p.Chapter.Title, number = i + 1
            Dim show = Sub(force As Boolean)
                           Dim now = clock.ElapsedMilliseconds
                           If Not force AndAlso now - Interlocked.Read(lastShown) < 150 Then Return
                           Interlocked.Exchange(lastShown, now)
                           Dim d = Interlocked.Read(done), f = Interlocked.Read(fresh), busy = (now - Interlocked.Read(idle)) / 1000.0
                           report?.Invoke(New MakeProgress With {.Text = Lang.T($"Κεφάλαιο {number}/{parts.Count}: {name}", $"Chapter {number}/{parts.Count}: {name}") & " · " & If(If(live, _stage.Device, _voice.Card?.Name), Lang.T("επεξεργαστής", "processor")), .Fraction = start + (0.985 - start) * d / total, .Left = If(f > 1500 AndAlso busy > 8, (total - d) / (f / busy), -1)})
                       End Sub
            show(True)
            gate?.Wait(ct)
            If Ready(p) Then
                Interlocked.Add(done, p.Letters)
                Continue For
            End If
            Try
                Parallel.For(0, p.Pieces.Count, New ParallelOptions With {.MaxDegreeOfParallelism = Threads, .CancellationToken = ct},
                             Sub(k)
                                 If gate IsNot Nothing AndAlso Not gate.IsSet Then
                                     Dim t = clock.ElapsedMilliseconds
                                     gate.Wait(ct)
                                     Interlocked.Exchange(idle, Math.Max(Interlocked.Read(idle), Interlocked.Read(idle) + (clock.ElapsedMilliseconds - t) \ Threads))
                                 End If
                                 Dim f = Path.Combine(_work, "p_" & p.Keys(k) & ".pcm")
                                 If Not File.Exists(f) Then
                                     Save(f, Wav.ToPcm(If(live, _stage.Play(p.Pieces(k), Convert.ToInt32(p.Keys(k).Substring(0, 7), 16), ct), SpeakSafely(p.Pieces(k).Text, lang_, opt, p.Keys(k)))))
                                     Interlocked.Add(fresh, p.Pieces(k).Text.Length)
                                 End If
                                 Interlocked.Add(done, p.Pieces(k).Text.Length)
                                 show(False)
                             End Sub)
            Catch ex As AggregateException
                Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.Flatten().InnerExceptions(0)).Throw()
            End Try
            Encode(p, opt, ct)
        Next
        gate?.Wait(ct)
        report?.Invoke(New MakeProgress With {.Text = Lang.T("Δημιουργία αρχείου…", "Making the file…"), .Fraction = 0.99})
        Dim files = Assemble(book, parts, opt, outDir, ct)
        report?.Invoke(New MakeProgress With {.Text = Lang.T("Έτοιμο", "Done"), .Fraction = 1, .Left = 0})
        Return files
    End Function

    ''' <summary>Reads a piece; if it comes out silent or far too long, tries again with other noise.</summary>
    Private Function SpeakSafely(text As String, lang_ As String, opt As MakeOptions, key As String) As Single()
        Dim seed = Convert.ToInt32(key.Substring(0, 7), 16), best As Single() = {}
        For attempt = 0 To 2
            Dim s = _voice.Speak(text, lang_, opt.Voice, opt.Steps, 1.05 * opt.Speed, seed + attempt * 7919)
            Dim ok = s.Length > 0 AndAlso Not Single.IsNaN(s(s.Length \ 2)) AndAlso Rms(s) > 0.006 AndAlso s.Length / CDbl(_voice.Rate) < 2.5 + text.Length * 0.3 / opt.Speed
            If ok Then Return s
            If s.Length > best.Length AndAlso Not s.Any(Function(v) Single.IsNaN(v)) Then best = s
        Next
        Log.Write("The voice was unsure about: " & text)
        Return best
    End Function

    Private Shared Function Rms(s As Single()) As Double
        Dim t = 0.0
        For Each v In s : t += CDbl(v) * v : Next
        Return Math.Sqrt(t / Math.Max(1, s.Length))
    End Function

    Private Shared Sub Save(file As String, data As Byte())
        Dim tmp = file & "." & Environment.CurrentManagedThreadId & ".tmp"
        IO.File.WriteAllBytes(tmp, data)
        IO.File.Move(tmp, file, True)
    End Sub

    Private Function Ready(p As Part) As Boolean
        Dim len = p.File & ".len"
        If Not File.Exists(p.File) OrElse Not File.Exists(len) Then Return False
        Return Double.TryParse(File.ReadAllText(len), Globalization.NumberStyles.Float, Globalization.CultureInfo.InvariantCulture, p.Seconds) AndAlso p.Seconds > 0
    End Function

    ''' <summary>Joins the sentences of a chapter with their pauses, evens out the volume and compresses.</summary>
    Private Sub Encode(p As Part, opt As MakeOptions, ct As CancellationToken)
        ct.ThrowIfCancellationRequested()
        Dim files = p.Keys.Select(Function(k) Path.Combine(_work, "p_" & k & ".pcm")).ToList()
        ' average loudness of the parts with voice
        Dim sum = 0.0, n = 0L
        For Each f In files.Distinct()
            Dim b = File.ReadAllBytes(f)
            For i = 0 To b.Length - 2 Step 8
                Dim v = BitConverter.ToInt16(b, i) / 32768.0
                If Math.Abs(v) > 0.005 Then sum += v * v : n += 1
            Next
        Next
        Dim level = If(n = 0, 0.05, Math.Sqrt(sum / n)), gain = Math.Clamp(20 * Math.Log10(0.115 / level), -12, 16)
        Dim samples = 0L, tmp = p.File & ".tmp"
        Dim codec = If(opt.Format = "m4b", {"-c:a", "aac", "-f", "ipod"}, {"-c:a", "libmp3lame", "-f", "mp3"})
        Ffmpeg.Run({"-f", "s16le", "-ar", p.Rate.ToString(), "-ac", "1", "-i", "pipe:0", "-af", $"volume={gain.ToString("0.00", Globalization.CultureInfo.InvariantCulture)}dB,alimiter=limit=0.8:level=false{If(Math.Abs(p.Tempo - 1) < 0.01, "", ",atempo=" & p.Tempo.ToString("0.00", Globalization.CultureInfo.InvariantCulture))}", "-ar", "44100"}.
                   Concat(codec.Take(2)).Concat({"-b:a", opt.Bitrate & "k", "-map_metadata", "-1"}).Concat(codec.Skip(2)).Concat({"-y", tmp}), ct,
                   Sub(s)
                       Dim quiet = Sub(seconds As Double)
                                       Dim z(CInt(seconds * p.Rate) * 2 - 1) As Byte
                                       s.Write(z, 0, z.Length)
                                       samples += z.Length \ 2
                                   End Sub
                       quiet(0.5)
                       For i = 0 To files.Count - 1
                           ct.ThrowIfCancellationRequested()
                           Dim b = File.ReadAllBytes(files(i))
                           s.Write(b, 0, b.Length)
                           samples += b.Length \ 2
                           quiet(If(i = files.Count - 1, 1.2, p.Pieces(i).Pause * opt.Pauses / If(p.Tempo = 1, Math.Sqrt(opt.Speed), 1)))
                       Next
                   End Sub)
        p.Seconds = samples / CDbl(p.Rate) / p.Tempo
        File.Move(tmp, p.File, True)
        File.WriteAllText(p.File & ".len", p.Seconds.ToString("R", Globalization.CultureInfo.InvariantCulture))
        For Each f In files.Distinct() : File.Delete(f) : Next
    End Sub

    Private Function Assemble(book As Book, parts As List(Of Part), opt As MakeOptions, outDir As String, ct As CancellationToken) As List(Of String)
        Directory.CreateDirectory(outDir)
        Dim title = If(book.Title.Trim() = "", Lang.T("Βιβλίο", "Book"), book.Title.Trim())
        Dim name = Fmt.SafeName(If(book.Author.Trim() = "", title, book.Author.Trim() & " - " & title))
        Dim cover = MakeCover(book, ct)
        Dim about = Lang.T("Ανάγνωση από συνθετική φωνή (AI)", "Read by a synthetic (AI) voice")
        Dim tags = Function(t As String, track As String) As String()
                       Dim l As New List(Of String) From {"-metadata", "title=" & t, "-metadata", "album=" & title, "-metadata", "genre=Audiobook", "-metadata", "comment=" & about}
                       If book.Author.Trim() <> "" Then l.AddRange({"-metadata", "artist=" & book.Author.Trim(), "-metadata", "album_artist=" & book.Author.Trim()})
                       If track <> "" Then l.AddRange({"-metadata", "track=" & track})
                       Return l.ToArray()
                   End Function
        If opt.Format = "mp3" Then
            Dim folder = Free(Path.Combine(outDir, name), True), res As New List(Of String)
            Dim building = folder & ".part"
            If Directory.Exists(building) Then Directory.Delete(building, True)
            Directory.CreateDirectory(building)
            For i = 0 To parts.Count - 1
                Dim f = Fmt.SafeName((i + 1).ToString(New String("0"c, Math.Max(2, parts.Count.ToString().Length))) & " - " & Limit(parts(i).Chapter.Title, 70)) & ".mp3"
                Dim args As New List(Of String) From {"-i", parts(i).File}
                If cover <> "" Then args.AddRange({"-i", cover, "-map", "0:a", "-map", "1:v", "-c:v", "copy", "-disposition:v:0", "attached_pic"})
                args.AddRange({"-c:a", "copy", "-id3v2_version", "3"})
                args.AddRange(tags(parts(i).Chapter.Title, $"{i + 1}/{parts.Count}"))
                args.AddRange({"-f", "mp3", "-y", Path.Combine(building, f)})
                Ffmpeg.Run(args, ct)
                res.Add(Path.Combine(folder, f))
            Next
            Directory.Move(building, folder)
            Return res
        End If
        Dim list = Path.Combine(_work, "list.txt"), meta = Path.Combine(_work, "meta.txt")
        File.WriteAllLines(list, parts.Select(Function(p) "file '" & Path.GetFileName(p.File) & "'"))
        Dim sb As New StringBuilder(";FFMETADATA1" & vbLf), at = 0.0
        For Each p In parts
            sb.Append("[CHAPTER]" & vbLf & "TIMEBASE=1/1000" & vbLf & "START=" & CLng(at * 1000) & vbLf)
            at += p.Seconds
            sb.Append("END=" & CLng(at * 1000) & vbLf & "title=" & RegularExpressions.Regex.Replace(p.Chapter.Title, "([=;#\\])", "\$1").Replace(vbLf, " ") & vbLf)
        Next
        File.WriteAllText(meta, sb.ToString(), New UTF8Encoding(False))
        Dim target = Free(Path.Combine(outDir, name & If(opt.Format = "m4b", ".m4b", ".mp3")), False), half = target & ".part"
        Dim a As New List(Of String) From {"-f", "concat", "-safe", "0", "-i", list, "-f", "ffmetadata", "-i", meta}
        If cover <> "" Then a.AddRange({"-i", cover, "-map", "0:a", "-map", "2:v", "-c:v", "copy", "-disposition:v:0", "attached_pic"}) Else a.AddRange({"-map", "0:a"})
        a.AddRange({"-map_metadata", "1", "-map_chapters", "1", "-c:a", "copy"})
        a.AddRange(tags(title, ""))
        a.AddRange(If(opt.Format = "m4b", {"-movflags", "+faststart", "-f", "ipod"}, {"-id3v2_version", "3", "-f", "mp3"}))
        a.AddRange({"-y", half})
        Ffmpeg.Run(a, ct)
        File.Move(half, target)
        Return New List(Of String) From {target}
    End Function

    Private Shared Function Limit(t As String, n As Integer) As String
        Return If(t.Length <= n, t, t.Substring(0, n).TrimEnd() & "…")
    End Function

    ''' <summary>A name that is not taken: finished audiobooks are never overwritten.</summary>
    Private Shared Function Free(name As String, folder As Boolean) As String
        Dim k = 2, r = name
        While File.Exists(r) OrElse Directory.Exists(r)
            r = If(folder, name & " (" & k & ")", Path.Combine(Path.GetDirectoryName(name), Path.GetFileNameWithoutExtension(name) & " (" & k & ")" & Path.GetExtension(name)))
            k += 1
        End While
        Return r
    End Function

    Private Function MakeCover(book As Book, ct As CancellationToken) As String
        If book.Cover Is Nothing OrElse book.Cover.Length < 100 Then Return ""
        Dim src = Path.Combine(_work, "cover.src"), dst = Path.Combine(_work, "cover.jpg")
        Try
            File.WriteAllBytes(src, book.Cover)
            Ffmpeg.Run({"-i", src, "-frames:v", "1", "-vf", "scale='min(1400,iw)':-2", "-pix_fmt", "yuvj420p", "-q:v", "3", "-f", "image2", "-update", "1", "-y", dst}, ct)
            Return dst
        Catch ex As Exception When TypeOf ex IsNot OperationCanceledException
            Log.Write("The cover could not be used", ex)
            Return ""
        End Try
    End Function

    Private Shared Sub CheckSpace(dir As String, need As Long)
        Dim space As Long
        Try
            Directory.CreateDirectory(dir)
            space = New DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))).AvailableFreeSpace
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is DriveNotFoundException
            Return ' a network folder: can't tell
        Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IOException
            Throw New BookException(Lang.T("Δεν μπορώ να γράψω στον φάκελο: ", "Can't write to the folder: ") & dir, ex)
        End Try
        If space < need Then Throw New BookException(Lang.T($"Δεν υπάρχει αρκετός χώρος στον δίσκο: χρειάζονται περίπου {Fmt.Bytes(need)} και υπάρχουν {Fmt.Bytes(space)}.", $"Not enough disk space: about {Fmt.Bytes(need)} needed, {Fmt.Bytes(space)} free."))
    End Sub
End Class

Public Module Ffmpeg
    Public Function Exe() As String
        If Not OperatingSystem.IsWindows() Then Return "ffmpeg"
        Return Path.Combine(Paths.Tools, "ffmpeg", "ffmpeg.exe")
    End Function

    ''' <param name="feed">Writes to ffmpeg's input.</param>
    Public Sub Run(args As IEnumerable(Of String), ct As CancellationToken, Optional feed As Action(Of Stream) = Nothing)
        Dim si As New ProcessStartInfo(Exe()) With {.UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardError = True, .RedirectStandardInput = True, .StandardErrorEncoding = Encoding.UTF8}
        For Each a In {"-hide_banner", "-loglevel", "error"}.Concat(If(feed Is Nothing, {"-nostdin"}, Array.Empty(Of String)())).Concat(args) : si.ArgumentList.Add(a) : Next
        Using p = Process.Start(si)
            Dim err = p.StandardError.ReadToEndAsync()
            Dim broken As Exception = Nothing
            Using reg = ct.Register(Sub() Kill(p))
                Try
                    If feed IsNot Nothing Then feed(p.StandardInput.BaseStream)
                    p.StandardInput.Close()
                Catch ex As IOException
                    broken = ex ' ffmpeg stopped early: its own message says why
                Catch
                    Kill(p)
                    Throw
                End Try
                p.WaitForExit()
            End Using
            ct.ThrowIfCancellationRequested()
            If p.ExitCode <> 0 OrElse broken IsNot Nothing Then
                Dim text = err.GetAwaiter().GetResult().Trim()
                Log.Write("ffmpeg failed: " & text)
                If text.Contains("No space left") Then Throw New BookException(Lang.T("Ο δίσκος γέμισε.", "The disk is full."))
                Throw New IOException(Lang.T("Το αρχείο ήχου δεν δημιουργήθηκε: ", "The audio file was not made: ") & text.Split(vbLf(0)).LastOrDefault(), broken)
            End If
        End Using
    End Sub

    Private Sub Kill(p As Process)
        Try
            If Not p.HasExited Then p.Kill()
        Catch
        End Try
    End Sub
End Module
