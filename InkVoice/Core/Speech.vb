Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports System.Text.RegularExpressions
Imports System.Threading
Imports Microsoft.ML.OnnxRuntime
Imports Microsoft.ML.OnnxRuntime.Tensors

''' <summary>What the voice says in one go, and the silence after it.</summary>
Public Class Piece
    Public Property Text As String
    ''' <summary>Seconds, before the user's pause setting.</summary>
    Public Property Pause As Double
    ''' <summary>Live narration: whose voice, how it is played and how loud.</summary>
    Public Property Voice As String = ""
    Public Property How As Manner
    Public Property Gain As Double = 1
End Class

''' <summary>A word that should be read in another way.</summary>
Public Class Saying
    Public Property Written As String = ""
    Public Property Spoken As String = ""
End Class

''' <summary>Cuts a chapter into sentences the voice can read.</summary>
Public Class Script
    Public Const MaxPiece As Integer = 220
    Private ReadOnly _greek As Greek
    Private ReadOnly _lang As String
    Private ReadOnly _sayings As List(Of (Rx As Regex, Spoken As String))

    Public Sub New(language As String, book As IEnumerable(Of String), sayings As IEnumerable(Of Saying), Optional scanned As Boolean = False)
        _lang = language
        If language = "el" Then _greek = New Greek(book, scanned)
        _sayings = If(sayings, {}).Where(Function(s) If(s.Written, "").Trim() <> "").OrderByDescending(Function(s) s.Written.Length).Select(
            Function(s)
                Dim w = s.Written.Trim()
                Dim rx = If(Char.IsLetterOrDigit(w(0)), "(?<![\p{L}\d])", "") & Regex.Escape(w).Replace("\ ", "\s+") & If(Char.IsLetterOrDigit(w(w.Length - 1)), "(?![\p{L}\d])", "")
                Return (New Regex(rx, RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant), If(s.Spoken, "").Trim())
            End Function).ToList()
    End Sub

    ''' <summary>One paragraph as it is read, still in one piece.</summary>
    Public Function Spoken(paragraph As String) As String
        Dim t = paragraph.Normalize(NormalizationForm.FormC)
        For Each s In _sayings
            Dim word = s.Spoken
            t = s.Rx.Replace(t, Function(m) word)
        Next
        t = Regex.Replace(t, "(?:https?://|www\.)\S+", If(_lang = "el", "ηλεκτρονική διεύθυνση", " "))
        ' note numbers in brackets
        t = Regex.Replace(t, "\[\s*\d{1,3}\s*\]", "")
        If _greek IsNot Nothing Then t = _greek.Prepare(t)
        t = Regex.Replace(t, "[\u200B-\u200F\u2028\u2029\uFEFF\u00AD]", "")
        t = Regex.Replace(t, "[«»""\u201C\u201D\u201E\u201F‹›]", "")
        t = Regex.Replace(t, "^\s*[—–\-•·*]+\s*", "")
        t = Regex.Replace(t, "([.!;?…])\s*[—–-]\s*", "$1 ")
        t = Regex.Replace(t, "\s*[—–]\s*|\s-+\s", ", ")
        t = Regex.Replace(t, "\s*[(\[{]\s*", ", ")
        t = Regex.Replace(t, "\s*[)\]}]\s*(?=[.,;:!?…])", "")
        t = Regex.Replace(t, "\s*[)\]}]\s*", ", ")
        t = Regex.Replace(t, "\.{2,}|…", "… ")
        t = Regex.Replace(t, "[*_~|<>#=^\\]+", " ")
        t = Regex.Replace(t, "\s+([.,;:!?…·])", "$1")
        t = Regex.Replace(t, "([,:·])(?:\s*[,:·])+", "$1")
        t = Regex.Replace(t, ",\s*([.;!?…])", "$1")
        t = Regex.Replace(t, "^[\s,.:·…]+", "")
        Return Regex.Replace(t, "\s+", " ").Trim()
    End Function

    Public Function Sentences(text As String) As List(Of String)
        Dim res As New List(Of String), from = 0
        Dim ends = If(_lang = "el", "[.!;?…]+", "[.!?…]+")
        For Each m As Match In Regex.Matches(text, ends & "[’')\]]*\s+(?=(\S))")
            ' a small letter goes on with the same sentence: "Τι; ρώτησε."
            If Char.IsLower(m.Groups(1).Value(0)) Then Continue For
            ' a single capital in front of the full stop is an initial
            If m.Value(0) = "."c AndAlso m.Index >= 1 AndAlso Char.IsUpper(text(m.Index - 1)) AndAlso (m.Index = 1 OrElse Not Char.IsLetter(text(m.Index - 2))) Then Continue For
            res.Add(text.Substring(from, m.Index + m.Length - from).Trim())
            from = m.Index + m.Length
        Next
        If from < text.Length Then res.Add(text.Substring(from).Trim())
        Return res.Where(Function(s) s.Any(Function(c) Char.IsLetterOrDigit(c))).ToList()
    End Function

    ''' <summary>Cuts a long sentence, at a comma if there is one near the middle.</summary>
    Public Shared Function Cut(s As String) As List(Of String)
        Dim res As New List(Of String)
        While s.Length > MaxPiece
            Dim half = s.Length \ 2
            Dim target = If(s.Length < MaxPiece * 2, half, CInt(MaxPiece * 0.8)), best = -1
            For Each marks In {";·:", ",", " "}
                For i = 20 To MaxPiece - 2
                    If i >= s.Length - 10 Then Exit For
                    If marks.Contains(s(i)) AndAlso (marks = " " OrElse s(i + 1) = " "c) AndAlso (best < 0 OrElse Math.Abs(i - target) < Math.Abs(best - target)) Then best = i
                Next
                If best >= 0 AndAlso (marks = " " OrElse Math.Abs(best - target) < MaxPiece * 0.4) Then Exit For
                If marks <> " " Then best = -1
            Next
            If best < 0 Then best = MaxPiece - 1 ' one endless word
            res.Add(s.Substring(0, best + 1).Trim())
            s = s.Substring(best + 1).Trim()
        End While
        If s <> "" Then res.Add(s)
        Return res
    End Function

    ''' <summary>The same chapter for live narration: every line with its voice and mood.</summary>
    Public Function LivePieces(c As Chapter, readTitle As Boolean, narrator As String, cast As IEnumerable(Of CastMember)) As List(Of Piece)
        Dim res As New List(Of Piece)
        If readTitle Then res.AddRange(Pieces(New Chapter With {.Title = c.Title}, True))
        For Each p In res : p.Voice = narrator : p.How = New Manner With {.Style = Moods.Plain, .Guide = 2} : p.Gain = 1 : Next
        For i = 0 To c.Acts.Count - 1
            Dim a = c.Acts(i), who = If(a.Speech, cast.FirstOrDefault(Function(x) x.Name = a.Who), Nothing)
            Dim voice_ = If(who Is Nothing OrElse who.Voice = "", narrator, who.Voice), first = res.Count
            Dim group As New StringBuilder
            Dim put = Sub()
                          If group.Length > 0 Then res.Add(New Piece With {.Text = group.ToString(), .Pause = 0.3, .Voice = voice_, .How = Moods.Manner(a), .Gain = Moods.Loudness(a)})
                          group.Clear()
                      End Sub
            For Each s In Sentences(Spoken(a.Text)).SelectMany(Function(x) Cut(x))
                If group.Length > 0 AndAlso group.Length + s.Length > 190 Then put()
                If group.Length > 0 Then group.Append(" "c)
                group.Append(s)
            Next
            put()
            If res.Count = first Then Continue For
            Dim last = res(res.Count - 1)
            If Not Regex.IsMatch(last.Text, "[.!;?…,:·]$") Then last.Text &= "."
            Dim gap = If(i + 1 < c.Acts.Count, c.Acts(i + 1).Paragraph - a.Paragraph, 1)
            last.Pause = If(gap = 0, If(last.Text.EndsWith(","c), 0.12, 0.3), If(gap > 1, 1.6, 0.65)) * Moods.Silence(a)
        Next
        Return res
    End Function

    Public Function Pieces(c As Chapter, readTitle As Boolean) As List(Of Piece)
        Dim res As New List(Of Piece)
        If readTitle AndAlso c.Title.Trim() <> "" Then
            Dim t = Spoken(c.Title)
            If t.Any(Function(x) Char.IsLetterOrDigit(x)) Then
                If Not Regex.IsMatch(t, "[.!;?…]$") Then t &= "."
                For Each s In Cut(t) : res.Add(New Piece With {.Text = s, .Pause = 0.3}) : Next
                res(res.Count - 1).Pause = 1.3
            End If
        End If
        For Each p In c.Paragraphs()
            If Not p.Any(Function(x) Char.IsLetterOrDigit(x)) Then
                ' "* * *" between two scenes
                If res.Count > 0 Then res(res.Count - 1).Pause = Math.Max(res(res.Count - 1).Pause, 1.6)
                Continue For
            End If
            Dim group As New StringBuilder, first = res.Count
            Dim put = Sub()
                          If group.Length > 0 Then res.Add(New Piece With {.Text = group.ToString(), .Pause = 0.32})
                          group.Clear()
                      End Sub
            For Each s In Sentences(Spoken(p)).SelectMany(Function(x) Cut(x))
                ' short sentences are read together: the melody is more natural
                If group.Length > 0 AndAlso group.Length + s.Length > 170 Then put()
                If group.Length > 0 Then group.Append(" "c)
                group.Append(s)
            Next
            put()
            If res.Count > first Then
                Dim last = res(res.Count - 1)
                Dim title = p.Length < 90 AndAlso Not Regex.IsMatch(p, "[.!;?…:»"",]\s*$")
                last.Pause = If(title, 1.0, 0.7)
                If Not Regex.IsMatch(last.Text, "[.!;?…,:·]$") Then last.Text &= "."
            End If
        Next
        Return res
    End Function
End Class

''' <summary>
''' The voice: Supertonic 3. The heavy half runs on the graphics card when there is one, otherwise on the processor.
''' Speak can be called by several threads at once.
''' </summary>
Public Class Voice
    Implements IDisposable

    Public Shared ReadOnly Ids As String() = {"F1", "F2", "F3", "F4", "F5", "M1", "M2", "M3", "M4", "M5"}
    Private ReadOnly _dur, _enc As InferenceSession
    Private _vec, _voc As InferenceSession
    ' the graphics card takes one sentence at a time
    Private _gVec, _gVoc As InferenceSession
    Private ReadOnly _turn As New Object
    Private ReadOnly _cpuGate As New Object
    ''' <summary>The graphics card in use, or Nothing. Becomes Nothing when the card fails.</summary>
    Public ReadOnly Property Card As GpuInfo
    Private ReadOnly _index As Integer()
    Private ReadOnly _chunk, _channels As Integer
    Public ReadOnly Rate As Integer
    Private ReadOnly _dir As String
    Private ReadOnly _styles As New Dictionary(Of String, (Ttl As DenseTensor(Of Single), Dp As DenseTensor(Of Single)))

    Public Sub New(dir As String, Optional gpu As GpuInfo = Nothing)
        _dir = dir
        Engines.UseOnnx()
        _dur = Open("duration_predictor", Nothing)
        _enc = Open("text_encoder", Nothing)
        If gpu IsNot Nothing Then
            Try
                _gVec = Open("vector_estimator", gpu)
                _gVoc = Open("vocoder", gpu)
                _Card = gpu
                Log.Write("The voice runs on " & gpu.Name)
            Catch ex As Exception When CardError(ex)
                DropCard(ex)
            End Try
        End If
        If _Card Is Nothing Then OpenCpu()
        Using doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "tts.json")))
            Dim ae = doc.RootElement.GetProperty("ae"), ttl = doc.RootElement.GetProperty("ttl")
            Rate = ae.GetProperty("sample_rate").GetInt32()
            Dim factor = ttl.GetProperty("chunk_compress_factor").GetInt32()
            _chunk = ae.GetProperty("base_chunk_size").GetInt32() * factor
            _channels = ttl.GetProperty("latent_dim").GetInt32() * factor
        End Using
        _shown = InUse.Add("Supertonic 3", _Card IsNot Nothing)
        _index = JsonSerializer.Deserialize(Of Integer())(File.ReadAllText(Path.Combine(dir, "unicode_indexer.json")))
    End Sub

    Private ReadOnly _shown As IDisposable

    Private Function Open(name As String, gpu As GpuInfo) As InferenceSession
        Using so As New SessionOptions
            ' processor: one thread per sentence and many sentences at once is faster than many threads per sentence
            so.IntraOpNumThreads = 1
            so.InterOpNumThreads = 1
            so.ExecutionMode = Microsoft.ML.OnnxRuntime.ExecutionMode.ORT_SEQUENTIAL
            so.EnableCpuMemArena = False
            so.LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR
            If gpu IsNot Nothing Then
                so.EnableMemoryPattern = False
                InkVoice.Gpu.Attach(so, gpu)
            End If
            Return New InferenceSession(Path.Combine(_dir, name & ".onnx"), so)
        End Using
    End Function

    Private Sub OpenCpu()
        SyncLock _cpuGate
            If _vec Is Nothing Then _vec = Open("vector_estimator", Nothing)
            If _voc Is Nothing Then _voc = Open("vocoder", Nothing)
        End SyncLock
    End Sub

    Private Shared Function CardError(ex As Exception) As Boolean
        Return TypeOf ex Is OnnxRuntimeException OrElse TypeOf ex Is EntryPointNotFoundException OrElse TypeOf ex Is DllNotFoundException OrElse TypeOf ex Is Runtime.InteropServices.SEHException
    End Function

    Private Sub DropCard(ex As Exception)
        Log.Write("The voice does not run on the graphics card, using the processor", ex)
        _Card = Nothing
    End Sub

    ''' <summary>The card prepares itself anew for every length, so lengths are rounded up to a few sizes.</summary>
    Private Shared Function Rounded(n As Integer, unit As Integer) As Integer
        Return ((n + unit - 1) \ unit) * unit
    End Function

    Private Shared Function MaskOf(n As Integer, full As Integer) As DenseTensor(Of Single)
        Return New DenseTensor(Of Single)(Enumerable.Range(0, full).Select(Function(i) If(i < n, 1.0F, 0.0F)).ToArray(), {1, 1, full})
    End Function

    Private Function Style(id As String) As (Ttl As DenseTensor(Of Single), Dp As DenseTensor(Of Single))
        SyncLock _styles
            Dim s As (Ttl As DenseTensor(Of Single), Dp As DenseTensor(Of Single)) = Nothing
            If _styles.TryGetValue(id, s) Then Return s
            Using doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(_dir, id & ".json")))
                Dim read = Function(name As String)
                               Dim e = doc.RootElement.GetProperty(name)
                               Dim dims = e.GetProperty("dims").EnumerateArray().Select(Function(x) x.GetInt32()).ToArray()
                               Dim data = e.GetProperty("data").EnumerateArray().SelectMany(Function(a) a.EnumerateArray()).SelectMany(Function(a) a.EnumerateArray()).Select(Function(x) x.GetSingle()).ToArray()
                               Return New DenseTensor(Of Single)(data, dims)
                           End Function
                s = (read("style_ttl"), read("style_dp"))
            End Using
            _styles(id) = s
            Return s
        End SyncLock
    End Function

    ''' <summary>The characters the voice knows, in its own spelling (accents apart from their letters).</summary>
    Public Function Codes(text As String, lang As String) As Long()
        Dim t = text.Normalize(NormalizationForm.FormKD).Replace("–", "-").Replace("—", "-").Replace("’", "'").Replace("‘", "'").Replace("΄", "'")
        t = Regex.Replace(t, "\s+", " ").Trim()
        If Not Regex.IsMatch(t, "[.!?;:,')\]}…»]$") Then t &= "."
        Dim known = New String(t.Where(Function(c) AscW(c) < _index.Length AndAlso _index(AscW(c)) >= 0).ToArray())
        Return ("<" & lang & ">" & known & "</" & lang & ">").Select(Function(c) CLng(_index(AscW(c)))).ToArray()
    End Function

    ''' <summary>Reads a piece of text. Returns samples from -1 to 1, without silence at the ends.</summary>
    Public Function Speak(text As String, lang As String, voiceId As String, steps As Integer, speed As Double, seed As Integer) As Single()
        Dim ids = Codes(text, lang), n = ids.Length, st = Style(voiceId), gpu = Card IsNot Nothing OrElse RoundAlways
        Dim full = If(gpu, Rounded(n, 64), n)
        Array.Resize(ids, full)
        Dim one = New DenseTensor(Of Long)(ids, {1, full})
        Dim mask = MaskOf(n, full)
        Dim seconds As Double
        Using r = _dur.Run({NamedOnnxValue.CreateFromTensor("text_ids", one), NamedOnnxValue.CreateFromTensor("style_dp", st.Dp), NamedOnnxValue.CreateFromTensor("text_mask", mask)})
            seconds = r.First().AsTensor(Of Single)().First() / speed
        End Using
        If Not Double.IsFinite(seconds) OrElse seconds <= 0 Then Throw New InvalidDataException("The voice gave no length for: " & text)
        Dim samples = CInt(seconds * Rate), real = (samples + _chunk - 1) \ _chunk
        Dim len = If(gpu, Rounded(real, 24), real)
        Dim rnd As New Random(seed), noise(_channels * len - 1) As Single
        For c = 0 To _channels - 1
            For i = 0 To real - 1
                noise(c * len + i) = CSng(Math.Sqrt(-2.0 * Math.Log(1.0 - rnd.NextDouble())) * Math.Cos(2.0 * Math.PI * rnd.NextDouble()))
            Next
        Next
        Dim latentMask = MaskOf(real, len)
        Using e = _enc.Run({NamedOnnxValue.CreateFromTensor("text_ids", one), NamedOnnxValue.CreateFromTensor("style_ttl", st.Ttl), NamedOnnxValue.CreateFromTensor("text_mask", mask)})
            Dim emb = e.First().AsTensor(Of Single)()
            Dim draw = Function(vec As InferenceSession, voc As InferenceSession) As Single()
                           Dim x = noise
                           For k = 0 To steps - 1
                               Using v = vec.Run({NamedOnnxValue.CreateFromTensor("noisy_latent", New DenseTensor(Of Single)(x, {1, _channels, len})), NamedOnnxValue.CreateFromTensor("text_emb", emb), NamedOnnxValue.CreateFromTensor("style_ttl", st.Ttl),
                                                  NamedOnnxValue.CreateFromTensor("text_mask", mask), NamedOnnxValue.CreateFromTensor("latent_mask", latentMask),
                                                  NamedOnnxValue.CreateFromTensor("total_step", New DenseTensor(Of Single)({CSng(steps)}, {1})), NamedOnnxValue.CreateFromTensor("current_step", New DenseTensor(Of Single)({CSng(k)}, {1}))})
                                   x = v.First().AsTensor(Of Single)().ToArray()
                               End Using
                           Next
                           Using w = voc.Run({NamedOnnxValue.CreateFromTensor("latent", New DenseTensor(Of Single)(x, {1, _channels, len}))})
                               Return w.First().AsTensor(Of Single)().ToArray()
                           End Using
                       End Function
            Dim all As Single() = Nothing
            If Card IsNot Nothing Then
                SyncLock _turn
                    If Card IsNot Nothing Then
                        Try
                            all = draw(_gVec, _gVoc)
                            If Not all.All(Function(q) Single.IsFinite(q)) Then
                                all = Nothing
                                DropCard(New InvalidDataException("unusable numbers"))
                            End If
                        Catch ex As Exception When CardError(ex)
                            DropCard(ex)
                        End Try
                    End If
                End SyncLock
            End If
            If all Is Nothing Then
                OpenCpu()
                all = draw(_vec, _voc)
            End If
            Return Trim(all, Math.Min(samples, all.Length), Rate)
        End Using
    End Function

    ''' <summary>For the tests: the lengths of the graphics card, on the processor.</summary>
    Friend Property RoundAlways As Boolean

    ''' <summary>Cuts silence at both ends, so that the pauses are exactly as long as they should be.</summary>
    Public Shared Function Trim(s As Single(), count As Integer, rate As Integer) As Single()
        Dim win = rate \ 100, a = 0, z = count
        While a + win <= z AndAlso Loud(s, a, win) < 0.004F : a += win : End While
        While z - win >= a AndAlso Loud(s, z - win, win) < 0.003F : z -= win : End While
        a = Math.Max(0, a - win * 3)
        z = Math.Min(count, z + win * 6)
        If z <= a Then Return {}
        Dim r = s.AsSpan(a, z - a).ToArray(), fade = Math.Min(win, r.Length \ 2)
        For i = 0 To fade - 1
            r(i) *= i / CSng(fade)
            r(r.Length - 1 - i) *= i / CSng(fade)
        Next
        Return r
    End Function

    Private Shared Function Loud(s As Single(), at As Integer, n As Integer) As Single
        Dim m = 0.0F
        For i = at To at + n - 1 : m = Math.Max(m, Math.Abs(s(i))) : Next
        Return m
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        _shown?.Dispose()
        For Each x In {_dur, _enc, _vec, _voc, _gVec, _gVoc} : x?.Dispose() : Next
    End Sub
End Class

Public Module Wav
    ''' <summary>A complete WAV file in memory, for listening to a sample.</summary>
    Public Function Make(samples As Single(), rate As Integer) As Byte()
        Dim ms As New MemoryStream, w As New BinaryWriter(ms)
        w.Write(Encoding.ASCII.GetBytes("RIFF")) : w.Write(36 + samples.Length * 2) : w.Write(Encoding.ASCII.GetBytes("WAVEfmt "))
        w.Write(16) : w.Write(1S) : w.Write(1S) : w.Write(rate) : w.Write(rate * 2) : w.Write(2S) : w.Write(16S)
        w.Write(Encoding.ASCII.GetBytes("data")) : w.Write(samples.Length * 2)
        w.Write(ToPcm(samples))
        Return ms.ToArray()
    End Function

    Public Function ToPcm(samples As Single()) As Byte()
        Dim b(samples.Length * 2 - 1) As Byte
        For i = 0 To samples.Length - 1
            Dim v = CInt(Math.Clamp(samples(i), -1.0F, 1.0F) * 32767)
            b(i * 2) = CByte(v And 255)
            b(i * 2 + 1) = CByte((v >> 8) And 255)
        Next
        Return b
    End Function
End Module
