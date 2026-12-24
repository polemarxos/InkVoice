Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Text.Json
Imports System.Text.RegularExpressions
Imports System.Threading
Imports Microsoft.ML.OnnxRuntime
Imports Microsoft.ML.OnnxRuntime.Tensors

''' <summary>How a line is played.</summary>
Public Structure Manner
    ''' <summary>0.25 flat to 1.2 dramatic.</summary>
    Public Strength As Double
    ''' <summary>How closely the voice keeps to its sample; lower gives calmer pacing in strong lines.</summary>
    Public Hold As Double
End Structure

''' <summary>
''' The expressive voice: Chatterbox Multilingual. Speaks like the sample it is given, with more or less feeling.
''' One line at a time.
''' </summary>
Public Class Actor
    Implements IDisposable

    Public Const Rate As Integer = 24000
    Private Const Wide As Integer = 1024, StartSpeech As Integer = 6561, StopSpeech As Integer = 6562

    Private ReadOnly _dir As String
    Private ReadOnly _cpu As New SessionOptions
    Private _enc, _lm, _dec As InferenceSession
    Private _early As Task(Of InferenceSession)
    Private ReadOnly _sound As New SessionOptions
    Private _lmGpu, _decGpu As Boolean
    Private ReadOnly _gpu As GpuInfo
    Private ReadOnly _table As Single()
    Private ReadOnly _vocab As Dictionary(Of String, Integer)
    Private ReadOnly _merges As New Dictionary(Of (String, String), Integer)
    Private ReadOnly _people As New Dictionary(Of String, Person)
    ' one for the words on the processor, one for the sound, one for everything about the card and the people
    Private ReadOnly _words, _voicing, _gate As New Object

    Private Class Person
        Public Cond As Single()
        Public Tokens As Long()
        Public Face As Single()
        Public Features As Single()
        Public Frames As Integer
    End Class

    ' places of the tables inside embed_tokens.onnx_data, in rows
    Private Const RowMood As Integer = 0, RowText As Integer = 1, RowSpeech As Integer = 2353, RowTextPos As Integer = 10547, RowSpeechPos As Integer = 12597

    Public Sub New(dir As String, gpu As GpuInfo, Optional soundOnCard As Boolean = True)
        _dir = dir
        _gpu = gpu
        Engines.UseOnnx()
        _cpu.IntraOpNumThreads = Math.Max(1, If(Environment.ProcessorCount > 4, Environment.ProcessorCount \ 2 + 1, Environment.ProcessorCount))
        _cpu.EnableCpuMemArena = False
        ' the sound part takes several times the memory without the arena
        _sound.IntraOpNumThreads = _cpu.IntraOpNumThreads
        _sound.LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR
        _cpu.LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR
        Dim raw = File.ReadAllBytes(Path.Combine(dir, "embed_tokens.onnx_data"))
        ReDim _table(raw.Length \ 4 - 1)
        Buffer.BlockCopy(raw, 0, _table, 0, raw.Length)
        Using doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "tokenizer.json")))
            Dim m = doc.RootElement.GetProperty("model")
            _vocab = m.GetProperty("vocab").EnumerateObject().ToDictionary(Function(p) p.Name, Function(p) p.Value.GetInt32())
            Dim k = 0
            For Each e In m.GetProperty("merges").EnumerateArray()
                Dim a = If(e.ValueKind = JsonValueKind.String, e.GetString().Split(" "c), e.EnumerateArray().Select(Function(x) x.GetString()).ToArray())
                _merges((a(0), a(1))) = k
                k += 1
            Next
        End Using
        _lmGpu = gpu IsNot Nothing
        _decGpu = gpu IsNot Nothing AndAlso soundOnCard
        _early = Task.Run(Function() Open(SoundModel, _decGpu))
        ' the sound part of earlier versions
        For Each old In {"conditional_decoder.onnx", "conditional_decoder.onnx_data"}
            Try
                File.Delete(Path.Combine(dir, old))
            Catch ex As IOException
            End Try
        Next
    End Sub

    ''' <summary>Name of the graphics card while the language part runs on it.</summary>
    Public ReadOnly Property Device As String
        Get
            Return If(_lmGpu, _gpu.Name, Nothing)
        End Get
    End Property

    Private Const SoundModel As String = "../turbo/conditional_decoder", CardFile As String = "language_model_card"

    Private Function Open(name As String, gpu As Boolean) As InferenceSession
        Dim f = Path.Combine(_dir, name & ".onnx")
        If Not gpu Then Return New InferenceSession(f, If(name = SoundModel, _sound, _cpu))
        Using so As New SessionOptions
            so.EnableMemoryPattern = False
            so.ExecutionMode = Microsoft.ML.OnnxRuntime.ExecutionMode.ORT_SEQUENTIAL
            so.LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR
            If name = CardFile Then so.AddFreeDimensionOverrideByName("rows", 2 * Lines)
            InkVoice.Gpu.Attach(so, _gpu)
            Return New InferenceSession(f, so)
        End Using
    End Function

    ' ---------- the people ----------

    ''' <param name="wave">Mono samples at 24 kHz, about ten seconds of clear speech in the language of the book.</param>
    Public Sub Meet(id As String, wave As Single())
        If Knows(id) Then Return
        If wave.Length < Rate * 2 Then Throw New BookException(Lang.T("Το δείγμα φωνής είναι πολύ σύντομο. Χρειάζονται τουλάχιστον 5 δευτερόλεπτα.", "The voice sample is too short. At least 5 seconds are needed."))
        ' always the same length: a graphics card prepares itself anew for every new size
        Array.Resize(wave, Rate * 10)
        If _enc Is Nothing Then _enc = Open("speech_encoder", False)
        Using r = _enc.Run({NamedOnnxValue.CreateFromTensor("audio_values", New DenseTensor(Of Single)(wave, {1, wave.Length}))})
            Dim v = r.ToDictionary(Function(x) x.Name)
            Dim f = v("speaker_features").AsTensor(Of Single)()
            Dim p = New Person With {.Cond = v("audio_features").AsTensor(Of Single)().ToArray(), .Tokens = v("audio_tokens").AsTensor(Of Long)().ToArray(), .Face = v("speaker_embeddings").AsTensor(Of Single)().ToArray(), .Features = f.ToArray(), .Frames = f.Dimensions.ToArray()(1)}
            SyncLock _people : _people(id) = p : End SyncLock
        End Using
    End Sub

    Public Function Knows(id As String) As Boolean
        SyncLock _people : Return _people.ContainsKey(id) : End SyncLock
    End Function

    ''' <summary>The voices are known: the part that listens to samples is not needed any more.</summary>
    Public Sub EndOfMeeting()
        _enc?.Dispose()
        _enc = Nothing
    End Sub

    ' ---------- text ----------

    Public Function Codes(text As String, language As String) As Integer()
        Dim t = text.ToLowerInvariant().Normalize(NormalizationForm.FormKD).Replace("…", "...").Replace("’", "'").Replace("—", "-").Replace("–", "-")
        Dim res As New List(Of Integer) From {_vocab("[START]"), _vocab("[" & language & "]")}
        Dim unknown = _vocab("[UNK]")
        For Each m As Match In Regex.Matches(t, " |[\w\p{M}]+|[^\w\s\p{M}]")
            If m.Value = " " Then
                res.Add(_vocab("[SPACE]"))
                Continue For
            End If
            Dim parts = m.Value.Select(Function(c) c.ToString()).ToList()
            Do While parts.Count > 1
                Dim best = Integer.MaxValue, at = -1
                For i = 0 To parts.Count - 2
                    Dim r As Integer
                    If _merges.TryGetValue((parts(i), parts(i + 1)), r) AndAlso r < best Then best = r : at = i
                Next
                If at < 0 Then Exit Do
                parts(at) &= parts(at + 1)
                parts.RemoveAt(at + 1)
            Loop
            For Each p In parts
                Dim id As Integer
                res.Add(If(_vocab.TryGetValue(p, id) AndAlso id < 2352, id, unknown))
            Next
        Next
        res.Add(_vocab("[STOP]"))
        Return res.ToArray()
    End Function

    ''' <summary>dst += table row * k</summary>
    Private Sub AddRow(dst As Single(), at As Integer, row As Integer, Optional k As Single = 1)
        Dim p = row * Wide
        For i = 0 To Wide - 1 : dst(at + i) += _table(p + i) * k : Next
    End Sub

    ' ---------- speaking ----------

    ''' <summary>May be called for several lines at the same time: a card finds the words of all of them together.</summary>
    Public Function Speak(text As String, language As String, person As String, how As Manner, seed As Integer, ct As CancellationToken) As Single()
        Dim who As Person
        SyncLock _people : who = _people(person) : End SyncLock
        Dim ids = Codes(text, language), limit = Math.Min(1000, 60 + text.Length * 5), spoken As List(Of Long) = Nothing
        Dim pump = CardPump_()
        If pump IsNot Nothing Then
            Try
                spoken = pump.Say(New CardLine(Opening(who, ids, how), who.Cond.Length \ Wide, person, how.Hold, seed, limit, ct)).GetAwaiter().GetResult()
            Catch ex As Exception When Fails(ex) OrElse TypeOf ex Is InvalidDataException OrElse TypeOf ex Is ObjectDisposedException
                LeaveCard(ex)
            End Try
        End If
        If _gone Then Throw New OperationCanceledException()
        If spoken Is Nothing Then
            SyncLock _words
                Dim t = Stopwatch.StartNew()
                spoken = Think(who, ids, how, seed, limit, ct)
                _think += t.Elapsed.TotalSeconds
            End SyncLock
        End If
        If spoken.Count < 3 Then Return {}
        SyncLock _voicing
            ct.ThrowIfCancellationRequested()
            Dim said = spoken.Count, clock = Stopwatch.StartNew()
            ' full steps of two seconds with silence at the end, for the same reason
            If _decGpu Then spoken.AddRange(Enumerable.Repeat(Quiet, (50 - said Mod 50) Mod 50))
            Dim tokens = who.Tokens.Concat(spoken).ToArray()
            Dim feed = {NamedOnnxValue.CreateFromTensor("speech_tokens", New DenseTensor(Of Long)(tokens, {1, tokens.Length})), NamedOnnxValue.CreateFromTensor("speaker_embeddings", New DenseTensor(Of Single)(who.Face, {1, who.Face.Length})),
                        NamedOnnxValue.CreateFromTensor("speaker_features", New DenseTensor(Of Single)(who.Features, {1, who.Frames, 80}))}
            Dim wave As Single() = Nothing
            If _decGpu Then
                Try
                    If _dec Is Nothing Then _dec = SoundPart(True)
                    Using r = _dec.Run(feed) : wave = r.First().AsTensor(Of Single)().ToArray() : End Using
                    If Not wave.All(Function(x) Single.IsFinite(x)) Then Throw New InvalidDataException("unusable numbers")
                Catch ex As Exception When Fails(ex) OrElse TypeOf ex Is InvalidDataException
                    Log.Write("The sound part of the expressive voice does not run on the graphics card, using the processor", ex)
                    _decGpu = False
                    _dec?.Dispose() : _dec = Nothing
                    wave = Nothing
                End Try
            End If
            If wave Is Nothing Then
                If _dec Is Nothing Then _dec = SoundPart(False)
                Using r = _dec.Run(feed) : wave = r.First().AsTensor(Of Single)().ToArray() : End Using
            End If
            Sound_ += clock.Elapsed.TotalSeconds
            Weigh(clock.Elapsed.TotalSeconds / (said * PerToken / CDbl(Rate)), tokens.Length)
            Return Voice.Trim(wave, Math.Min(wave.Length, If(spoken.Count > said, said * PerToken, wave.Length)), Rate)
        End SyncLock
    End Function

    ' The sound part is thousands of small steps, and not every card is faster at that than the processor. When the card is
    ' not clearly fast, the processor gets the next lines too, and the faster of the two keeps the work.
    Private ReadOnly _sizes As New HashSet(Of Integer)
    Private ReadOnly _cardTimes, _cpuTimes As New List(Of Double)
    Private _other As Task(Of InferenceSession), _aside As InferenceSession
    Private _settled As Boolean

    Private Sub Weigh(perSecond As Double, size As Integer)
        If _settled OrElse _gpu Is Nothing Then Return
        If _decGpu Then
            ' the first time with a size includes the preparation for it
            If Not _sizes.Add(size) Then _cardTimes.Add(perSecond)
            If _other Is Nothing Then
                If _cardTimes.Count < 5 Then Return
                If _cardTimes.Average() < 0.15 Then _settled = True Else _other = Task.Run(Function() Open(SoundModel, False))
            ElseIf _other.IsCompletedSuccessfully Then
                _aside = _dec
                _dec = _other.Result
                _decGpu = False
            ElseIf _other.IsCompleted Then
                _settled = True
            End If
        ElseIf _aside IsNot Nothing Then
            _cpuTimes.Add(perSecond)
            If _cpuTimes.Count < 4 Then Return
            Dim card = _cardTimes.Average(), cpu = _cpuTimes.Average()
            Log.Write($"Sound part, seconds of work for a second of sound: card {card:0.00}, processor {cpu:0.00}")
            Dim loser = _dec
            If card < cpu Then
                _dec = _aside
                _decGpu = True
            Else
                loser = _aside
            End If
            loser.Dispose()
            _aside = Nothing
            _settled = True
        End If
    End Sub

    ''' <summary>The sound token of silence, and how many samples a token is.</summary>
    Private Const Quiet As Long = 4254, PerToken As Integer = 960

    ''' <summary>Seconds spent so far on finding the words, and on turning them into sound.</summary>
    Public ReadOnly Property Think_ As Double
        Get
            Return _think + If(_pump?.Busy, 0)
        End Get
    End Property
    Private _think As Double

    ''' <summary>How many lines are spoken at the same time.</summary>
    Public ReadOnly Property Lines As Integer
        Get
            If Not _lmGpu Then Return 1
            ' every line keeps about 400 MB on the card; the models and Windows need about 4 GB
            Return If(ForceLines > 0, ForceLines, Math.Clamp(CInt(Math.Floor((_gpu.VramGb - 3.5) / 1.2)), 1, 8))
        End Get
    End Property
    ''' <summary>For tests.</summary>
    Public Shared Property ForceLines As Integer

    Public Property Sound_ As Double

    Public ReadOnly Property SoundDevice As String
        Get
            Return If(_decGpu, _gpu.Name, Nothing)
        End Get
    End Property

    ''' <summary>The card gives errors or nonsense: from now on the processor does the words.</summary>
    Public Sub LeaveCard(ex As Exception)
        SyncLock _gate
            If Not _lmGpu OrElse _gone Then Return
            Log.Write("The expressive voice does not run on the graphics card, using the processor", ex)
            _lmGpu = False
            _think += If(_pump?.Busy, 0)
            _pump?.Dispose() : _pump = Nothing
        End SyncLock
    End Sub

    ' ---------- the words, on a graphics card ----------

    Private _pump As CardPump
    Private _gone As Boolean

    ''' <summary>The same model with fixed sizes, which DirectML needs. It uses the big file of the other one.</summary>
    Public Shared Function CardModel(dir As String) As String
        Dim f = Path.Combine(dir, CardFile & ".onnx")
        Using st = GetType(Actor).Assembly.GetManifestResourceStream("card.onnx"), m As New MemoryStream
            If st Is Nothing Then Throw New InvalidDataException("card.onnx is missing from the app")
            st.CopyTo(m)
            If Not File.Exists(f) OrElse Not File.ReadAllBytes(f).AsSpan().SequenceEqual(m.ToArray()) Then File.WriteAllBytes(f, m.ToArray())
        End Using
        Return f
    End Function

    ''' <summary>Nothing when the processor does the words.</summary>
    Private Function CardPump_() As CardPump
        SyncLock _gate
            If Not _lmGpu OrElse _gone Then Return Nothing
            If _pump IsNot Nothing Then Return _pump
            Try
                CardModel(_dir)
                Dim m = Open(CardFile, True)
                _pump = New CardPump(New CardRunner(m, Path.Combine(_dir, "language_model_fp16.onnx_data"), Lines), Me)
                Return _pump
            Catch ex As Exception When Fails(ex) OrElse TypeOf ex Is InvalidDataException
                LeaveCard(ex)
                Return Nothing
            End Try
        End SyncLock
    End Function

    ''' <summary>A line whose sounds are being found.</summary>
    Friend Class CardLine
        Public ReadOnly Rows As Single(), Length, Head, Limit As Integer, Person As String, Hold As Double, Rnd As Random, Ct As CancellationToken
        Public ReadOnly Found As New List(Of Long), Used As New HashSet(Of Integer) From {StartSpeech}
        Public ReadOnly Ready As New TaskCompletionSource(Of List(Of Long))(TaskCreationOptions.RunContinuationsAsynchronously)
        ''' <summary>The position that comes next, and the sound that was found last.</summary>
        Public At, Last, Count As Integer

        Public Sub New(rows_ As Single(), head_ As Integer, person_ As String, hold_ As Double, seed As Integer, limit_ As Integer, ct_ As CancellationToken)
            Rows = rows_
            Length = rows_.Length \ (2 * Wide)
            Head = head_ : Person = person_ : Hold = hold_ : Ct = ct_
            Limit = Math.Min(limit_, CardRunner.Room - Length - 1)
            Rnd = New Random(seed)
        End Sub
    End Class

    
    ''' <summary>
    ''' Finds the sounds of several lines at the same time, one position of each per step. When a line is finished, the next
    ''' one takes its place while the others go on. What the model remembers stays in the memory of the card.
    ''' </summary>
    Friend Class CardPump
        Implements IDisposable

        Private ReadOnly _card As CardRunner
        Private ReadOnly _actor As Actor
        Private ReadOnly _queue As New List(Of CardLine)
        Private ReadOnly _thread As Thread
        Private _end As Boolean
        Private _broken As Exception
        Public Property Busy As Double
        Public Property Steps As Long

        Public Sub New(card As CardRunner, actor As Actor)
            _card = card
            _actor = actor
            _thread = New Thread(AddressOf Work) With {.IsBackground = True, .Name = "words on the card"}
            _thread.Start()
        End Sub

        Public Function Say(l As CardLine) As Task(Of List(Of Long))
            SyncLock _queue
                If _broken IsNot Nothing Then Return Task.FromException(Of List(Of Long))(_broken)
                If _end Then Return Task.FromException(Of List(Of Long))(New ObjectDisposedException("card"))
                _queue.Add(l)
                Monitor.PulseAll(_queue)
            End SyncLock
            Return l.Ready.Task
        End Function

        Private Sub Work()
            Dim places(_card.Lines - 1) As CardLine, remembers(_card.Lines - 1) As String, clock As New Stopwatch
            Try
                Do
                    SyncLock _queue
                        For s = 0 To places.Length - 1
                            If places(s) IsNot Nothing AndAlso places(s).Ct.IsCancellationRequested Then
                                places(s).Ready.TrySetCanceled(places(s).Ct)
                                places(s) = Nothing : remembers(s) = Nothing
                            End If
                            If places(s) Is Nothing AndAlso _queue.Count > 0 Then
                                ' best a line of the person who spoke here last: the card still remembers that voice
                                Dim who = remembers(s), i = Math.Max(0, _queue.FindIndex(Function(q) q.Person = who)), l = _queue(i)
                                _queue.RemoveAt(i)
                                l.At = If(l.Person = who, l.Head, 0)
                                places(s) = l
                                remembers(s) = l.Person
                            End If
                        Next
                        If _end Then Exit Do
                        If places.All(Function(p) p Is Nothing) Then
                            Monitor.Wait(_queue)
                            Continue Do
                        End If
                    End SyncLock
                    clock.Restart()
                    For s = 0 To places.Length - 1
                        Dim l = places(s)
                        ' an empty place runs along at position 0 and spoils what was there
                        If l Is Nothing Then _card.Place(s, 0) : remembers(s) = Nothing : Continue For
                        _card.Place(s, l.At)
                        Dim o = 2 * s * Wide
                        If l.At < l.Length Then
                            Array.Copy(l.Rows, l.At * Wide, _card.Input, o, Wide)
                            Array.Copy(l.Rows, (l.Length + l.At) * Wide, _card.Input, o + Wide, Wide)
                        Else
                            Array.Clear(_card.Input, o, 2 * Wide)
                            For b = 0 To 1
                                _actor.AddRow(_card.Input, o + b * Wide, RowSpeech + l.Last)
                                _actor.AddRow(_card.Input, o + b * Wide, RowSpeechPos + l.Count)
                            Next
                        End If
                    Next
                    _card.Go()
                    Parallel.For(0, places.Length, Sub(s)
                                                       Dim l = places(s)
                                                       If l Is Nothing Then Return
                                                       l.At += 1
                                                       If l.At < l.Length Then Return
                                                       l.Last = Choose(_card.Scores, 2 * s * 8194, l.Hold, l.Used, l.Rnd)
                                                       l.Count += 1
                                                       If l.Last <> StopSpeech Then
                                                           l.Used.Add(l.Last)
                                                           If l.Last < StartSpeech Then l.Found.Add(l.Last)
                                                           If l.Count < l.Limit Then Return
                                                       End If
                                                       places(s) = Nothing
                                                       l.Ready.TrySetResult(l.Found)
                                                   End Sub)
                    Steps += 1
                    Busy += clock.Elapsed.TotalSeconds
                Loop
            Catch ex As Exception
                If TypeOf ex Is AggregateException Then ex = DirectCast(ex, AggregateException).Flatten().InnerExceptions(0)
                SyncLock _queue : _broken = ex : End SyncLock
            End Try
            SyncLock _queue
                _end = True
                For Each l In places.Concat(_queue).Where(Function(x) x IsNot Nothing) : l.Ready.TrySetException(If(_broken, New ObjectDisposedException("card"))) : Next
                _queue.Clear()
            End SyncLock
            _card.Dispose()
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            SyncLock _queue
                _end = True
                Monitor.PulseAll(_queue)
            End SyncLock
            _thread.Join()
        End Sub
    End Class

    Private Function SoundPart(gpu As Boolean) As InferenceSession
        Dim e = _early
        _early = Nothing
        Return If(e IsNot Nothing, e.GetAwaiter().GetResult(), Open(SoundModel, gpu))
    End Function

    Private Shared Function Fails(ex As Exception) As Boolean
        Return TypeOf ex Is OnnxRuntimeException OrElse TypeOf ex Is EntryPointNotFoundException OrElse TypeOf ex Is DllNotFoundException OrElse TypeOf ex Is SEHException
    End Function

    ''' <summary>
    ''' Finds the sounds one after the other. Two readings run side by side, one that knows the text and one that only knows
    ''' the voice; their difference is what makes the words clear.
    ''' </summary>
    Private Function Think(who As Person, ids As Integer(), how As Manner, seed As Integer, limit As Integer, ct As CancellationToken) As List(Of Long)
        If _lm Is Nothing Then _lm = Open("language_model_q4", False)
        Dim x = Opening(who, ids, how), n = x.Length \ (2 * Wide)

        Dim pastNames = _lm.InputNames.Where(Function(s) s.StartsWith("past")).ToList()
        Dim inNames = {"inputs_embeds", "attention_mask"}.Concat(pastNames).ToList(), outNames = {"logits"}.Concat(pastNames.Select(Function(s) s.Replace("past_key_values", "present"))).ToList()
        Dim half = _lm.InputMetadata(pastNames(0)).ElementDataType = TensorElementType.Float16
        Dim rnd As New Random(seed), res As New List(Of Long), used As New HashSet(Of Integer) From {StartSpeech}
        Dim past As New List(Of OrtValue)
        For Each p In pastNames
            past.Add(If(half, OrtValue.CreateTensorValueFromMemory(Array.Empty(Of Float16)(), New Long() {2, 16, 0, 64}), OrtValue.CreateTensorValueFromMemory(Array.Empty(Of Single)(), New Long() {2, 16, 0, 64})))
        Next
        Dim total = n, length = n
        Using run As New RunOptions
            Try
                For i = 0 To limit - 1
                    ct.ThrowIfCancellationRequested()
                    Dim mask = Enumerable.Repeat(1L, 2 * total).ToArray(), logits As Single()
                    Using ex = OrtValue.CreateTensorValueFromMemory(x, New Long() {2, length, Wide}), em = OrtValue.CreateTensorValueFromMemory(mask, New Long() {2, total})
                        Dim outs = _lm.Run(run, inNames, {ex, em}.Concat(past).ToList(), outNames)
                        logits = Tail(outs(0), length)
                        outs(0).Dispose()
                        For Each p In past : p.Dispose() : Next
                        past = outs.Skip(1).ToList()
                    End Using
                    Dim k = Choose(logits, 0, how.Hold, used, rnd)
                    If k = StopSpeech Then Exit For
                    used.Add(k)
                    If k < StartSpeech Then res.Add(k)
                    ReDim x(2 * Wide - 1)
                    For b = 0 To 1
                        AddRow(x, b * Wide, RowSpeech + k)
                        AddRow(x, b * Wide, RowSpeechPos + i + 1)
                    Next
                    length = 1
                    total += 1
                Next
            Finally
                For Each p In past : p.Dispose() : Next
            End Try
        End Using
        Return res
    End Function

    ''' <summary>What the model gets before the first sound: the voice, the mood and the text; the second reading has no text.</summary>
    Private Function Opening(who As Person, ids As Integer(), how As Manner) As Single()
        Dim head = who.Cond.Length \ Wide, n = head + 1 + ids.Length + 2
        Dim x(2 * n * Wide - 1) As Single
        For b = 0 To 1
            Dim o = b * n * Wide
            Array.Copy(who.Cond, 0, x, o, who.Cond.Length)
            AddRow(x, o + head * Wide, RowMood, CSng(how.Strength))
            For i = 0 To ids.Length - 1
                If b = 0 Then AddRow(x, o + (head + 1 + i) * Wide, RowText + ids(i))
                AddRow(x, o + (head + 1 + i) * Wide, RowTextPos + i)
            Next
            For i = n - 2 To n - 1
                AddRow(x, o + i * Wide, RowSpeech + StartSpeech)
                AddRow(x, o + i * Wide, RowSpeechPos)
            Next
        Next
        Return x
    End Function

    ''' <summary>Scores after the last position, for both readings.</summary>
    Private Shared Function Tail(v As OrtValue, length As Integer) As Single()
        Dim width = CInt(v.GetTensorTypeAndShape().Shape(2)), all = v.GetTensorDataAsSpan(Of Single)().ToArray(), r(2 * width - 1) As Single
        Array.Copy(all, (length - 1) * width, r, 0, width)
        Array.Copy(all, (2 * length - 1) * width, r, width, width)
        Return r
    End Function

    Private Shared Function Choose(l As Single(), from As Integer, hold As Double, used As HashSet(Of Integer), rnd As Random) As Integer
        Const temperature As Double = 0.6, penalty As Double = 1.2, floor As Double = 0.05
        Dim n = 8194, p(n - 1) As Double, top = Double.MinValue
        For i = 0 To n - 1
            Dim v = l(from + i) + hold * (l(from + i) - l(from + n + i))
            If Not Double.IsFinite(v) Then Throw New OnnxRuntimeExceptionLike()
            If used.Contains(i) Then v = If(v < 0, v * penalty, v / penalty)
            p(i) = v / temperature
            top = Math.Max(top, p(i))
        Next
        Dim sum = 0.0
        For i = 0 To n - 1
            p(i) = Math.Exp(p(i) - top)
            If p(i) < floor Then p(i) = 0
            sum += p(i)
        Next
        Dim t = rnd.NextDouble() * sum
        For i = 0 To n - 1
            t -= p(i)
            If t < 0 AndAlso p(i) > 0 Then Return i
        Next
        Return StopSpeech
    End Function

    ''' <summary>The card gave unusable numbers.</summary>
    Private Class OnnxRuntimeExceptionLike
        Inherits SEHException
    End Class

    Public Sub Dispose() Implements IDisposable.Dispose
        _gone = True
        ' lines that are still being worked on finish first
        SyncLock _words
        SyncLock _voicing
        SyncLock _gate
            Dim e = _early
            _early = Nothing
            ' an opening that is still running cannot be stopped: whatever comes out of it is thrown away
            If e Is Nothing Then
                _sound.Dispose()
            Else
                e.ContinueWith(Sub(t)
                                   If t.Status = TaskStatus.RanToCompletion Then t.Result.Dispose() Else Log.Write("The sound part did not open", t.Exception)
                                   _sound.Dispose()
                               End Sub)
            End If
            _pump?.Dispose() : _pump = Nothing
            _aside?.Dispose() : _aside = Nothing
            If _other IsNot Nothing AndAlso Not _settled AndAlso Not (_other.IsCompletedSuccessfully AndAlso _dec Is _other.Result) Then _other.ContinueWith(Sub(t) If t.Status = TaskStatus.RanToCompletion Then t.Result.Dispose())
            _enc?.Dispose() : _lm?.Dispose() : _dec?.Dispose() : _cpu.Dispose()
            _enc = Nothing : _lm = Nothing : _dec = Nothing
        End SyncLock
        End SyncLock
        End SyncLock
    End Sub
End Class

''' <summary>
''' The model for cards and what it remembers, for several lines at the same time. Every size is fixed. A line has two
''' readings, so two rows of Input and Scores.
''' </summary>
Public Class CardRunner
    Implements IDisposable

    ''' <summary>How many positions fit: voice, text and sounds of one line.</summary>
    Public Const Room As Integer = 768
    ' where the angles are in language_model_fp16.onnx_data
    Private Const Cosines As Long = 6293504, Sines As Long = 14682112
    Public ReadOnly Lines As Integer
    Public ReadOnly Input, Scores As Single()
    Private ReadOnly _cos, _sin, _mask As Float16(), _hot As Boolean(), _at As Integer()
    Private ReadOnly _allCos, _allSin As Float16()
    Private ReadOnly _model As InferenceSession
    Private ReadOnly _allocator As OrtAllocator
    Private ReadOnly _own As New List(Of IDisposable)
    Private ReadOnly _sides As New List(Of (Ins As List(Of OrtValue), Outs As List(Of OrtValue)))
    Private ReadOnly _inNames, _outNames As List(Of String)
    Private ReadOnly _run As New RunOptions
    Private _turn As Integer
    Private _first As List(Of OrtValue)

    ''' <summary>The model belongs to the runner from now on.</summary>
    Public Sub New(model As InferenceSession, weights As String, lines_ As Integer)
        _model = model
        Lines = lines_
        Dim rows = 2 * Lines
        ReDim Input(rows * 1024 - 1), Scores(rows * 8194 - 1), _cos(rows * 32 - 1), _sin(rows * 32 - 1), _mask(rows * Room - 1), _hot(rows * Room - 1), _at(Lines - 1)
        Array.Fill(_at, -2)
        _allCos = Angles(weights, Cosines)
        _allSin = Angles(weights, Sines)
        Dim past = model.InputNames.Where(Function(s) s.StartsWith("past")).OrderBy(Function(s) s).ToList()
        Using info As New OrtMemoryInfo(If(Gpu.OnProcessor, "Cpu", "DML"), OrtAllocatorType.DeviceAllocator, 0, OrtMemType.Default)
            _allocator = New OrtAllocator(model, info)
        End Using
        Dim given As New Dictionary(Of String, OrtValue) From {
            {"inputs_embeds", OrtValue.CreateTensorValueFromMemory(Input, New Long() {rows, 1, 1024})},
            {"cos", OrtValue.CreateTensorValueFromMemory(_cos, New Long() {rows, 1, 1, 32})}, {"sin", OrtValue.CreateTensorValueFromMemory(_sin, New Long() {rows, 1, 1, 32})},
            {"hot", OrtValue.CreateTensorValueFromMemory(_hot, New Long() {rows, 1, Room, 1})}, {"mask", OrtValue.CreateTensorValueFromMemory(_mask, New Long() {rows, 1, 1, Room})}}
        Dim scores_ = OrtValue.CreateTensorValueFromMemory(Scores, New Long() {rows, 1, 8194})
        _own.AddRange(given.Values)
        _own.Add(scores_)
        ' the model reads one memory and writes the other, and the next time the other way round
        Dim make = Function() past.Select(Function(p)
                                              Dim v = OrtValue.CreateAllocatedTensorValue(_allocator, TensorElementType.Float16, New Long() {rows, 16, Room, 64})
                                              _own.Add(v)
                                              Return v
                                          End Function).ToList()
        Dim small = given.Keys.ToList(), one = make(), two = make()
        For Each s In {(one, two), (two, one)}
            _sides.Add((small.Select(Function(k) given(k)).Concat(s.Item1).ToList(), {scores_}.Concat(s.Item2).ToList()))
        Next
        ' new memory holds anything, also "not a number", which would spread: the first step reads zeros instead
        Dim zeros = OrtValue.CreateTensorValueFromMemory(New Float16(rows * 16 * Room * 64 - 1) {}, New Long() {rows, 16, Room, 64})
        _own.Add(zeros)
        _first = small.Select(Function(k) given(k)).Concat(past.Select(Function(p) zeros)).ToList()
        _inNames = small.Concat(past).ToList()
        _outNames = {"logits"}.Concat(past.Select(Function(s) s.Replace("past_key_values", "present"))).ToList()
    End Sub

    Private Shared Function Angles(file_ As String, offset As Long) As Float16()
        Dim b(Room * 64 - 1) As Byte, r(Room * 32 - 1) As Float16
        Using f = File.OpenRead(file_)
            f.Position = offset
            f.ReadExactly(b, 0, b.Length)
        End Using
        For i = 0 To r.Length - 1 : r(i) = New Float16(BitConverter.ToUInt16(b, i * 2)) : Next
        Return r
    End Function

    ''' <summary>Which position of its line a place gets in the next step; everything before it must have been given.</summary>
    Public Sub Place(line As Integer, at As Integer)
        Dim before = _at(line), never = New Float16(&HF0E2US) ' -10000
        For r = 2 * line To 2 * line + 1
            Array.Copy(_allCos, at * 32, _cos, r * 32, 32)
            Array.Copy(_allSin, at * 32, _sin, r * 32, 32)
            If at = before + 1 Then
                _hot(r * Room + before) = False
            Else
                Array.Clear(_hot, r * Room, Room)
                Array.Fill(_mask, New Float16(0US), r * Room, at + 1)
                Array.Fill(_mask, never, r * Room + at + 1, Room - at - 1)
            End If
            _hot(r * Room + at) = True
            _mask(r * Room + at) = New Float16(0US)
        Next
        _at(line) = at
    End Sub

    Public Sub Go()
        Dim s = _sides(_turn)
        _turn = 1 - _turn
        _model.Run(_run, _inNames, If(_first, s.Ins), _outNames, s.Outs)
        _first = Nothing
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        For Each d In _own : d.Dispose() : Next
        _allocator.Dispose()
        _run.Dispose()
        _model.Dispose()
    End Sub
End Class
