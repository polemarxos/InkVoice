Imports System.Collections.Concurrent
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports Microsoft.ML.OnnxRuntime
Imports Microsoft.ML.OnnxRuntime.Tensors

''' <summary>How a line is played.</summary>
Public Structure Manner
    ''' <summary>A few English words about the way of speaking, or empty. They are not read aloud.</summary>
    Public Style As String
    ''' <summary>How closely the voice keeps to the text, the sample and the style: 1.5 loose to 3 strict.</summary>
    Public Guide As Double
End Structure

''' <summary>
''' The expressive voice: VoxCPM2. Speaks like the sample it is given, in the manner it is told. The model finds the sound in
''' patches of 0.16 seconds, one after the other; several lines go through it at the same time.
''' </summary>
Public Class Actor
    Implements IDisposable

    Public Const Rate As Integer = 48000
    Friend Const Wide As Integer = 2048, PatchSize As Integer = 256, PerPatch As Integer = 7680
    Private Const SoundStart As Integer = 101, SampleStart As Integer = 103, SampleEnd As Integer = 104
    ''' <summary>The encoder of samples listens to 6.4 seconds at 16 kHz.</summary>
    Private Const SampleSize As Integer = 102400
    ''' <summary>One round of finding a patch of sound; the patch as a word for the language part; the language part.</summary>
    Public Shared Function Parts(card As Boolean) As String()
        ' cards calculate in half precision, which is what they are fast at; the processor in full
        Return {"sound", "patch", "words"}.Select(Function(n) If(card, "card-", "cpu-") & n).ToArray()
    End Function
    Private Const SoundFile As String = "vae_decoder_q4c8"

    Private ReadOnly _dir As String
    Private ReadOnly _gpu As GpuInfo
    Private ReadOnly _cpu As New SessionOptions
    Private ReadOnly _text As InferenceSession
    Private ReadOnly _words As Words
    Private ReadOnly _people As New Dictionary(Of String, Single())
    Private _sample, _patches, _sound, _spare As InferenceSession
    Private _pump As Pump
    Private _onCard, _soundOnCard, _gone As Boolean
    Private _think As Double
    ' one for the sound part, one for the text, one for everything about the card and the people
    Private ReadOnly _voicing, _reading, _gate As New Object

    Public Sub New(dir As String, gpu As GpuInfo, Optional soundOnCard As Boolean = True)
        _dir = dir
        _gpu = gpu
        Engines.UseOnnx()
        _cpu.IntraOpNumThreads = Math.Max(1, If(Environment.ProcessorCount > 4, Environment.ProcessorCount \ 2 + 1, Environment.ProcessorCount))
        _cpu.LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR
        _words = New Words(Path.Combine(dir, "tokenizer.json"))
        _text = Open("text_embed_q4", False)
        _onCard = gpu IsNot Nothing
        _soundOnCard = _onCard AndAlso soundOnCard
    End Sub

    ''' <summary>Name of the graphics card while it finds the sounds.</summary>
    Public ReadOnly Property Device As String
        Get
            Return If(_onCard, _gpu.Name, Nothing)
        End Get
    End Property

    Public ReadOnly Property SoundDevice As String
        Get
            Return If(_soundOnCard, _gpu.Name, Nothing)
        End Get
    End Property

    Private Function Open(name As String, card As Boolean) As InferenceSession
        Dim f = Path.Combine(_dir, name & ".onnx")
        If Not card Then
            If Not name.StartsWith("cpu-") Then Return New InferenceSession(f, _cpu)
            Using so As New SessionOptions
                so.IntraOpNumThreads = _cpu.IntraOpNumThreads
                so.LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR
                so.AddFreeDimensionOverrideByName("lines", 1)
                Return New InferenceSession(f, so)
            End Using
        End If
        Using so As New SessionOptions
            so.EnableMemoryPattern = False
            so.ExecutionMode = Microsoft.ML.OnnxRuntime.ExecutionMode.ORT_SEQUENTIAL
            so.LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR
            If name.StartsWith("card-") Then
                so.AddFreeDimensionOverrideByName("lines", Lines)
                so.AddFreeDimensionOverrideByName("take", Stepper.CardTake)
            End If
            InkVoice.Gpu.Attach(so, _gpu)
            Return New InferenceSession(f, so)
        End Using
    End Function

    ''' <summary>These models come with the app and use the big files that were downloaded.</summary>
    Public Shared Function StepModel(dir As String, name As String) As String
        Dim f = Path.Combine(dir, name & ".onnx")
        Using st = GetType(Actor).Assembly.GetManifestResourceStream(name & ".onnx"), m As New MemoryStream
            If st Is Nothing Then Throw New InvalidDataException(name & ".onnx is missing from the app")
            st.CopyTo(m)
            If Not File.Exists(f) OrElse Not File.ReadAllBytes(f).AsSpan().SequenceEqual(m.ToArray()) Then File.WriteAllBytes(f, m.ToArray())
        End Using
        Return f
    End Function

    ' ---------- the people ----------

    ''' <param name="wave">Mono samples at 48 kHz, more than six seconds of clear speech in the language of the book.</param>
    Public Sub Meet(id As String, wave As Single())
        If Knows(id) Then Return
        Dim from = Math.Max(0, Array.FindIndex(wave, Function(v) Math.Abs(v) > 0.02F) - Rate \ 50)
        If wave.Length - from < Rate * 2 Then Throw New BookException(Lang.T("Το δείγμα φωνής είναι πολύ σύντομο. Χρειάζονται τουλάχιστον 5 δευτερόλεπτα.", "The voice sample is too short. At least 5 seconds are needed."))
        Dim x(SampleSize - 1) As Single
        For i = 0 To SampleSize - 1
            Dim p = from + i * 3
            If p + 2 < wave.Length Then x(i) = (wave(p) + wave(p + 1) + wave(p + 2)) / 3
        Next
        If _sample Is Nothing Then _sample = Open("audio_encoder", False)
        If _patches Is Nothing Then _patches = Open("feat_encoder_q4", False)
        Dim found As Single()
        Using r = _sample.Run({NamedOnnxValue.CreateFromTensor("audio", New DenseTensor(Of Single)(x, {1, SampleSize}))}) : found = r.First().AsTensor(Of Single)().ToArray() : End Using
        Using r = _patches.Run({NamedOnnxValue.CreateFromTensor("feats", New DenseTensor(Of Single)(found, {1, found.Length \ PatchSize, 4, 64}))})
            Dim v = r.First().AsTensor(Of Single)().ToArray()
            SyncLock _people : _people(id) = v : End SyncLock
        End Using
    End Sub

    Public Function Knows(id As String) As Boolean
        SyncLock _people : Return _people.ContainsKey(id) : End SyncLock
    End Function

    ''' <summary>The voices are known: the parts that listen to samples are not needed any more.</summary>
    Public Sub EndOfMeeting()
        _sample?.Dispose() : _sample = Nothing
        _patches?.Dispose() : _patches = Nothing
    End Sub

    ' ---------- speaking ----------

    ''' <summary>What the model gets for a line: the sample of the voice, the manner and the text.</summary>
    Private Function Opening(who As Single(), text As String, style As String) As Single()
        Dim ids = {SampleStart, SampleEnd}.Concat(_words.Codes(If(style = "", "", "(" & style & ")") & text)).Append(SoundStart).Select(Function(i) CLng(i)).ToArray(), e As Single()
        SyncLock _reading
            Using r = _text.Run({NamedOnnxValue.CreateFromTensor("ids", New DenseTensor(Of Long)(ids, {1, ids.Length}))}) : e = r.First().AsTensor(Of Single)().ToArray() : End Using
        End SyncLock
        Dim all(e.Length + who.Length - 1) As Single
        Array.Copy(e, 0, all, 0, Wide)
        Array.Copy(who, 0, all, Wide, who.Length)
        Array.Copy(e, Wide, all, Wide + who.Length, e.Length - Wide)
        Return all
    End Function

    ''' <summary>May be called for several lines at the same time: a card works on all of them together.</summary>
    Public Function Speak(text As String, language As String, person As String, how As Manner, seed As Integer, ct As CancellationToken) As Single()
        Dim who As Single()
        SyncLock _people : who = _people(person) : End SyncLock
        Dim rows = Opening(who, text, how.Style), found As List(Of Single()) = Nothing
        Do
            Dim onCard = _onCard, p = ThePump()
            Try
                found = p.Say(New Line(rows, who.Length \ Wide, person, how.Guide, seed, 25 + text.Length, ct)).GetAwaiter().GetResult()
                Exit Do
            Catch ex As Exception When onCard AndAlso (Fails(ex) OrElse TypeOf ex Is InvalidDataException OrElse TypeOf ex Is ObjectDisposedException)
                LeaveCard(ex)
            Catch ex As ObjectDisposedException When _gone
                Throw New OperationCanceledException()
            End Try
        Loop
        If found.Count = 0 Then Return {}
        Return Sound(found, ct)
    End Function

    Private Shared Function Fails(ex As Exception) As Boolean
        Return TypeOf ex Is OnnxRuntimeException OrElse TypeOf ex Is EntryPointNotFoundException OrElse TypeOf ex Is DllNotFoundException OrElse TypeOf ex Is SEHException
    End Function

    Private Function ThePump() As Pump
        SyncLock _gate
            If _gone Then Throw New OperationCanceledException()
            If _pump IsNot Nothing Then Return _pump
            Dim clock = Stopwatch.StartNew()
            _pump = New Pump(New Stepper(Parts(_onCard).Select(Function(p)
                                                                    StepModel(_dir, p)
                                                                    Return Open(p, _onCard)
                                                                End Function).ToArray(), If(_onCard, Lines, 1), If(_onCard, Stepper.CardTake, 0), _onCard))
            _shown?.Dispose()
            _shown = InUse.Add("VoxCPM2", _onCard)
            Log.Write($"The expressive voice opened in {clock.Elapsed.TotalSeconds:0} s on {If(_onCard, _gpu.Name, "the processor")}, {If(_onCard, Lines, 1)} lines at a time")
            Return _pump
        End SyncLock
    End Function
    Private _shown As IDisposable

    ''' <summary>How long a step takes, for the log.</summary>
    Public ReadOnly Property Pace As String
        Get
            Return If(_pump?.Pace, "")
        End Get
    End Property

    ''' <summary>The card gives errors or nonsense: from now on the processor does the work.</summary>
    Public Sub LeaveCard(ex As Exception)
        SyncLock _gate
            If Not _onCard OrElse _gone Then Return
            Log.Write("The expressive voice does not run on the graphics card, using the processor", ex)
            _onCard = False
            _think += If(_pump?.Busy, 0)
            _pump?.Dispose() : _pump = Nothing
        End SyncLock
    End Sub

    ' ---------- from patches to sound ----------

    ''' <summary>The lengths a card meets go in steps of two seconds: it prepares itself anew for every new size.</summary>
    Private Const SoundStep As Integer = 12

    Private Function Sound(found As List(Of Single()), ct As CancellationToken) As Single()
        SyncLock _voicing
            ct.ThrowIfCancellationRequested()
            If _gone Then Throw New OperationCanceledException()
            Dim clock = Stopwatch.StartNew(), wave As Single() = Nothing, size = 0
            If _soundOnCard Then
                Try
                    If _sound Is Nothing Then _sound = Open(SoundFile, True)
                    size = ((found.Count + SoundStep - 1) \ SoundStep) * SoundStep
                    wave = Decode(found, size)
                    If Not wave.All(Function(x) Single.IsFinite(x)) Then Throw New InvalidDataException("unusable numbers")
                Catch ex As Exception When Fails(ex) OrElse TypeOf ex Is InvalidDataException
                    Log.Write("The sound part of the expressive voice does not run on the graphics card, using the processor", ex)
                    _soundOnCard = False
                    _sound?.Dispose() : _sound = Nothing
                    wave = Nothing
                End Try
            End If
            If wave Is Nothing Then
                If _sound Is Nothing Then _sound = Open(SoundFile, False)
                wave = Decode(found, found.Count)
            End If
            Sound_ += clock.Elapsed.TotalSeconds
            Weigh(clock.Elapsed.TotalSeconds / (found.Count * PerPatch / CDbl(Rate)), size)
            Return Voice.Trim(wave, Math.Min(wave.Length, found.Count * PerPatch), Rate)
        End SyncLock
    End Function

    Private Function Decode(found As List(Of Single()), patches As Integer) As Single()
        Dim n = 4 * patches, x(64 * n - 1) As Single
        For k = 0 To found.Count - 1
            For i = 0 To 3
                For c = 0 To 63 : x(c * n + 4 * k + i) = found(k)(i * 64 + c) : Next
            Next
        Next
        Using r = _sound.Run({NamedOnnxValue.CreateFromTensor("latents", New DenseTensor(Of Single)(x, {1, 64, n}))}) : Return r.First().AsTensor(Of Single)().ToArray() : End Using
    End Function

    ' Not every card is faster at this part than the processor. When the card is not clearly fast, the processor gets the next
    ' lines, and the faster of the two keeps the work.
    Private ReadOnly _sizes As New HashSet(Of Integer)
    Private ReadOnly _cardTimes, _cpuTimes As New List(Of Double)
    Private _settled As Boolean

    Private Sub Weigh(perSecond As Double, size As Integer)
        If _settled OrElse _gpu Is Nothing Then Return
        If _soundOnCard Then
            ' the first time with a size includes the preparation for it
            If Not _sizes.Add(size) Then _cardTimes.Add(perSecond)
            If _cardTimes.Count < 5 Then Return
            If _cardTimes.Average() < 0.05 Then _settled = True : Return
            _spare = _sound
            _sound = Open(SoundFile, False)
            _soundOnCard = False
        ElseIf _spare IsNot Nothing Then
            _cpuTimes.Add(perSecond)
            If _cpuTimes.Count < 4 Then Return
            Dim card = _cardTimes.Average(), cpu = _cpuTimes.Average()
            Log.Write($"Sound part, seconds of work for a second of sound: card {card:0.00}, processor {cpu:0.00}")
            If card < cpu Then
                Dim s = _sound
                _sound = _spare
                _spare = s
                _soundOnCard = True
            End If
            _spare.Dispose()
            _spare = Nothing
            _settled = True
        End If
    End Sub

    ''' <summary>Seconds spent so far on finding the sounds, and on turning them into a wave.</summary>
    Public ReadOnly Property Think_ As Double
        Get
            Return _think + If(_pump?.Busy, 0)
        End Get
    End Property
    Public Property Sound_ As Double

    ''' <summary>How many lines are spoken at the same time.</summary>
    Public ReadOnly Property Lines As Integer
        Get
            If Not _onCard Then Return 1
            ' the model needs about 2 GB, every line about 0.1 GB
            Return If(ForceLines > 0, ForceLines, If(_gpu.VramGb >= 11, 12, If(_gpu.VramGb >= 7, 8, If(_gpu.VramGb >= 5, 4, 2))))
        End Get
    End Property
    ''' <summary>For tests.</summary>
    Public Shared Property ForceLines As Integer

    Public Sub Dispose() Implements IDisposable.Dispose
        _gone = True
        ' lines that are still being worked on finish first
        SyncLock _voicing
        SyncLock _reading
        SyncLock _gate
            _shown?.Dispose()
            _pump?.Dispose() : _pump = Nothing
            EndOfMeeting()
            _sound?.Dispose() : _sound = Nothing
            _spare?.Dispose() : _spare = Nothing
            _text.Dispose()
            _cpu.Dispose()
        End SyncLock
        End SyncLock
        End SyncLock
    End Sub

    ' ---------- several lines at the same time ----------

    ''' <summary>A line whose sounds are being found.</summary>
    Friend Class Line
        Public ReadOnly Rows As Single(), Length, Sample, Limit As Integer, Person As String, Guide As Double, Ct As CancellationToken
        Public ReadOnly Found As New List(Of Single())
        Public ReadOnly Ready As New TaskCompletionSource(Of List(Of Single()))(TaskCreationOptions.RunContinuationsAsynchronously)
        Private ReadOnly _rnd As Random
        ''' <summary>The position that comes next.</summary>
        Public At As Integer
        ''' <summary>The model said that the line ends with the next patch.</summary>
        Public Last As Boolean

        Public Sub New(rows_ As Single(), sample_ As Integer, person_ As String, guide_ As Double, seed As Integer, limit_ As Integer, ct_ As CancellationToken)
            Rows = rows_
            Length = rows_.Length \ Wide
            Sample = sample_ : Person = person_ : Guide = guide_ : Ct = ct_
            Limit = Math.Min(limit_, Stepper.Room - Stepper.CardTake - Length)
            If Limit < 4 Then Throw New BookException("This line is too long for the voice.")
            _rnd = New Random(seed)
        End Sub

        Public Sub Noise(into As Single(), from As Integer)
            For i = from To from + PatchSize - 1 Step 2
                Dim r = Math.Sqrt(-2 * Math.Log(1 - _rnd.NextDouble())), a = 2 * Math.PI * _rnd.NextDouble()
                into(i) = CSng(r * Math.Cos(a))
                into(i + 1) = CSng(r * Math.Sin(a))
            Next
        End Sub
    End Class

    ''' <summary>
    ''' Keeps the places of the model busy: when a line is finished, the next one takes its place while the others go on.
    ''' </summary>
    Friend Class Pump
        Implements IDisposable

        Private ReadOnly _card As Stepper
        Private ReadOnly _queue As New List(Of Line)
        Private ReadOnly _thread As Thread
        Private _end As Boolean
        Private _broken As Exception
        Public Property Busy As Double
        Public ReadOnly Property Pace As String
            Get
                Return _card.Pace
            End Get
        End Property

        Public Sub New(card As Stepper)
            _card = card
            _thread = New Thread(AddressOf Work) With {.IsBackground = True, .Name = "expressive voice"}
            _thread.Start()
        End Sub

        Public Function Say(l As Line) As Task(Of List(Of Single()))
            SyncLock _queue
                If _broken IsNot Nothing Then Return Task.FromException(Of List(Of Single()))(_broken)
                If _end Then Return Task.FromException(Of List(Of Single()))(New ObjectDisposedException("card"))
                _queue.Add(l)
                Monitor.PulseAll(_queue)
            End SyncLock
            Return l.Ready.Task
        End Function

        Private Sub Work()
            Dim places(_card.Lines - 1) As Line, remembers(_card.Lines - 1) As String, clock As New Stopwatch
            Try
                Do
                    SyncLock _queue
                        For s = 0 To places.Length - 1
                            If places(s) IsNot Nothing AndAlso places(s).Ct.IsCancellationRequested Then
                                places(s).Ready.TrySetCanceled(places(s).Ct)
                                places(s) = Nothing : remembers(s) = Nothing
                            End If
                            If places(s) Is Nothing AndAlso _queue.Count > 0 Then
                                ' best a line of the person who spoke here last: the model still remembers that voice
                                Dim who = remembers(s), l = _queue(Math.Max(0, _queue.FindIndex(Function(q) q.Person = who)))
                                _queue.Remove(l)
                                l.At = If(l.Person = who, l.Sample + 1, 0)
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
                    _card.Begin(places)
                    _card.Go()
                    For s = 0 To places.Length - 1
                        Dim l = places(s)
                        If l Is Nothing Then Continue For
                        If l.At < l.Length Then
                            l.At = Math.Min(l.Length, l.At + _card.Take)
                        Else
                            Dim patch(PatchSize - 1) As Single
                            Array.Copy(_card.Patches, s * PatchSize, patch, 0, PatchSize)
                            If Not patch.All(Function(v) Single.IsFinite(v)) Then Throw New InvalidDataException("unusable numbers")
                            l.Found.Add(patch)
                            l.At += 1
                            If (l.Last AndAlso l.Found.Count > 3) OrElse l.Found.Count >= l.Limit Then
                                places(s) = Nothing
                                l.Ready.TrySetResult(l.Found)
                                Continue For
                            End If
                        End If
                        l.Last = _card.Ends(2 * s + 1) > _card.Ends(2 * s)
                    Next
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
End Class

''' <summary>
''' One step of the expressive voice for several lines: the next patch of the lines that speak, and the next part of the text of
''' those that are being prepared. All sizes stay the same, and what the model remembers stays in the memory of the card.
''' </summary>
Public Class Stepper
    Implements IDisposable

    ''' <summary>How many positions fit (sample, text and sounds of one line), and how many of them a card takes at once.</summary>
    Public Const Room As Integer = 512, CardTake As Integer = 8
    Private Const Rounds As Integer = 6
    Private Const Wide As Integer = Actor.Wide, PatchSize As Integer = Actor.PatchSize, Angles As Integer = 128
    Public ReadOnly Lines As Integer
    Public ReadOnly Patches, Ends As Single()
    Public Take As Integer = CardTake
    Private ReadOnly _noise, _before, _guide, _lm, _residual, _word, _lmNext, _residualNext As Single()
    Private ReadOnly _cos(Room * Angles - 1), _sin(Room * Angles - 1) As Single
    Private ReadOnly _sound, _patch, _model As InferenceSession
    Private ReadOnly _round As Long()
    Private ReadOnly _allocator As OrtAllocator
    Private ReadOnly _own As New List(Of IDisposable)
    Private ReadOnly _soundIn As New Dictionary(Of String, OrtValue)
    Private ReadOnly _patchValue As OrtValue
    Private ReadOnly _wordValue As OrtValue
    Private _speaking As Boolean
    Private ReadOnly _shapes As New Dictionary(Of Integer, Shape)
    Private ReadOnly _past, _outNames As List(Of String)
    Private ReadOnly _memory(1) As List(Of OrtValue)
    Private ReadOnly _outs As List(Of OrtValue)
    Private ReadOnly _run As New RunOptions
    Private _zeros As List(Of OrtValue)
    Private _turn As Integer
    Private _s As Shape

    ''' <summary>The inputs whose size depends on how many positions are taken at once.</summary>
    Private Class Shape
        Public Given, Speaks, Sound, Last, Cos, Sin, Mask, Write As Single(), Hot As Boolean()
        Public Values As New Dictionary(Of String, OrtValue)
        Public Sub New(lines As Integer, take As Integer)
            ReDim Given(lines * take * Wide - 1), Speaks(lines * take - 1), Sound(lines * take - 1), Last(lines * take - 1), Cos(lines * take * Angles - 1), Sin(lines * take * Angles - 1), Mask(lines * take * Room - 1), Write(lines * Room * take - 1), Hot(lines * Room - 1)
            Dim n = CLng(lines), t = CLng(take)
            Dim add = Sub(name As String, a As Single(), dims As Long()) Values(name) = OrtValue.CreateTensorValueFromMemory(a, dims)
            add("given", Given, {n, t, Wide}) : add("speaks", Speaks, {n, t, 1}) : add("sound", Sound, {n, t, 1}) : add("last", Last, {n, 1, t})
            add("cos", Cos, {n, 1, t, Angles}) : add("sin", Sin, {n, 1, t, Angles}) : add("mask", Mask, {n, 1, t, Room}) : add("write", Write, {n, 1, Room, t})
            Values("hot") = OrtValue.CreateTensorValueFromMemory(Hot, New Long() {n, 1, Room, 1})
        End Sub
    End Class

    ''' <summary>The models belong to the stepper from now on.</summary>
    ''' <param name="take_">Positions per step, or 0 when the model accepts any number.</param>
    Public Sub New(parts As InferenceSession(), lines_ As Integer, take_ As Integer, onCard As Boolean)
        _sound = parts(0)
        _patch = parts(1)
        _model = parts(2)
        Lines = lines_
        _round = {0L}
        _free = take_ = 0
        ReDim _noise(Lines * PatchSize - 1), _before(Lines * PatchSize - 1), Patches(Lines * PatchSize - 1), _guide(Lines - 1), Ends(Lines * 2 - 1)
        ReDim _word(Lines * Wide - 1), _lm(Lines * Wide - 1), _residual(Lines * Wide - 1), _lmNext(Lines * Wide - 1), _residualNext(Lines * Wide - 1)
        For i = 0 To 63
            Dim f = 1 / Factors(i) / Math.Pow(10000, i / 64.0)
            For p = 0 To Room - 1
                _cos(p * Angles + i) = CSng(Math.Cos(p * f)) : _cos(p * Angles + 64 + i) = _cos(p * Angles + i)
                _sin(p * Angles + i) = CSng(Math.Sin(p * f)) : _sin(p * Angles + 64 + i) = _sin(p * Angles + i)
            Next
        Next
        _past = _model.InputNames.Where(Function(s) s.StartsWith("past")).ToList()
        Dim half = _model.InputMetadata(_past(0)).ElementDataType = TensorElementType.Float16
        Using info As New OrtMemoryInfo(If(onCard AndAlso Not Gpu.OnProcessor, "DML", "Cpu"), OrtAllocatorType.DeviceAllocator, 0, OrtMemType.Default)
            _allocator = New OrtAllocator(_model, info)
        End Using
        Dim n = CLng(Lines), dims = New Long() {n, 2, Room, Angles}
        Dim value = Function(a As Single(), d As Long())
                        Dim v = OrtValue.CreateTensorValueFromMemory(a, d)
                        _own.Add(v)
                        Return v
                    End Function
        _soundIn("noise") = value(_noise, {n, 4, 64}) : _soundIn("before") = value(_before, {n, 4, 64}) : _soundIn("lm_hidden") = value(_lm, {n, 1, Wide}) : _soundIn("residual_hidden") = value(_residual, {n, 1, Wide}) : _soundIn("guide") = value(_guide, {n, 1, 1})
        _wordValue = value(_word, {n, 1, Wide})
        _patchValue = value(Patches, {n, 4, 64})
        _soundIn("step") = OrtValue.CreateTensorValueFromMemory(_round, New Long() {1})
        _own.Add(_soundIn("step"))
        _outs = {value(_lmNext, {n, 1, Wide}), value(_residualNext, {n, 1, Wide}), value(Ends, {n, 1, 2})}.ToList()
        ' the model reads one memory and writes the other, and the next time the other way round
        For k = 0 To 1
            _memory(k) = _past.Select(Function(p)
                                          Dim v = OrtValue.CreateAllocatedTensorValue(_allocator, If(half, TensorElementType.Float16, TensorElementType.Float), dims)
                                          _own.Add(v)
                                          Return v
                                      End Function).ToList()
        Next
        ' new memory holds anything, also "not a number", which would spread: the first step reads zeros instead
        Dim zeros = If(half, OrtValue.CreateTensorValueFromMemory(New Float16(Lines * 2 * Room * Angles - 1) {}, dims), OrtValue.CreateTensorValueFromMemory(New Single(Lines * 2 * Room * Angles - 1) {}, dims))
        _own.Add(zeros)
        _zeros = _past.Select(Function(p) zeros).ToList()
        _outNames = {"lm_next", "residual_next", "stop"}.Concat(_past.Select(Function(s) "present" & s.Substring(4))).ToList()
    End Sub
    Private ReadOnly _free As Boolean

    ''' <summary>Puts the next part of every line in place; an empty place runs along at the far end, where it spoils nothing.</summary>
    Friend Sub Begin(places As Actor.Line())
        ' the processor takes one position when nothing is being prepared
        If _free Then Take = If(places.Any(Function(l) l IsNot Nothing AndAlso l.At < l.Length), CardTake, 1)
        If Not _shapes.TryGetValue(Take, _s) Then
            _s = New Shape(Lines, Take)
            _shapes(Take) = _s
            _own.AddRange(_s.Values.Values)
        End If
        Dim s = _s
        Array.Clear(s.Given) : Array.Clear(s.Speaks) : Array.Clear(s.Sound) : Array.Clear(s.Last) : Array.Clear(s.Write) : Array.Clear(s.Hot)
        Array.Fill(s.Mask, -10000.0F)
        _speaking = False
        For n = 0 To Lines - 1
            Dim l = places(n), at = If(l Is Nothing, Room - Take, l.At), count = 1
            If l IsNot Nothing Then
                _guide(n) = CSng(l.Guide)
                If at < l.Length Then
                    count = Math.Min(Take, l.Length - at)
                    Array.Copy(l.Rows, at * Wide, s.Given, n * Take * Wide, count * Wide)
                    For k = 0 To count - 1 : s.Sound(n * Take + k) = If(at + k > 0 AndAlso at + k <= l.Sample, 1, 0) : Next
                    Array.Clear(_before, n * PatchSize, PatchSize)
                Else
                    _speaking = True
                    s.Speaks(n * Take) = 1
                    s.Sound(n * Take) = 1
                    l.Noise(_noise, n * PatchSize)
                    If l.Found.Count > 0 Then Array.Copy(l.Found(l.Found.Count - 1), 0, _before, n * PatchSize, PatchSize) Else Array.Clear(_before, n * PatchSize, PatchSize)
                End If
            End If
            s.Last(n * Take + count - 1) = 1
            Array.Copy(_cos, at * Angles, s.Cos, n * Take * Angles, Take * Angles)
            Array.Copy(_sin, at * Angles, s.Sin, n * Take * Angles, Take * Angles)
            For k = 0 To Take - 1
                Array.Clear(s.Mask, (n * Take + k) * Room, at + k + 1)
                s.Write((n * Room + at + k) * Take + k) = 1
                s.Hot(n * Room + at + k) = True
            Next
        Next
    End Sub

    Public Sub Go()
        Dim clock = Stopwatch.StartNew()
        If _speaking Then
            Dim names = _soundIn.Keys.ToList(), values = _soundIn.Values.ToList(), out = {_patchValue}.ToList(), result = {"patch"}.ToList()
            For k = 0 To Rounds - 1
                _round(0) = k
                If k > 0 Then Array.Copy(Patches, _noise, _noise.Length)
                _sound.Run(_run, names, values, result, out)
            Next
            _patch.Run(_run, result, out, {"word"}.ToList(), {_wordValue}.ToList())
            _soundTime += clock.Elapsed.TotalMilliseconds
            _soundSteps += 1
            clock.Restart()
        End If
        Dim small = _s.Values.Append(New KeyValuePair(Of String, OrtValue)("word", _wordValue)).ToList()
        Dim ins = small.Select(Function(p) p.Value).Concat(If(_zeros, _memory(_turn))).ToList()
        _zeros = Nothing
        _model.Run(_run, small.Select(Function(p) p.Key).Concat(_past).ToList(), ins, _outNames, _outs.Concat(_memory(1 - _turn)).ToList())
        _turn = 1 - _turn
        ' the first steps include the preparation of the card
        _wordTime += clock.Elapsed.TotalMilliseconds
        _wordSteps += 1
        If _wordSteps = 10 AndAlso Not _warm Then _warm = True : _soundTime = 0 : _wordTime = 0 : _soundSteps = 0 : _wordSteps = 0
        Array.Copy(_lmNext, _lm, _lm.Length)
        Array.Copy(_residualNext, _residual, _residual.Length)
    End Sub

    Private _soundTime, _wordTime As Double, _soundSteps, _wordSteps As Integer, _warm As Boolean

    Public ReadOnly Property Pace As String
        Get
            Return $"a step takes {_soundTime / Math.Max(1, _soundSteps):0} ms for the sound and {_wordTime / Math.Max(1, _wordSteps):0} ms for the words"
        End Get
    End Property

    Public Sub Dispose() Implements IDisposable.Dispose
        For Each d In _own : d.Dispose() : Next
        _allocator.Dispose()
        _run.Dispose()
        _sound.Dispose()
        _patch.Dispose()
        _model.Dispose()
    End Sub

    Private Shared ReadOnly Factors As Double() = {0.99779972, 1.014658296, 1.03496804, 1.059429246, 1.088881502, 1.124330136, 1.166977104, 1.218256807, 1.279877235, 1.353866675, 1.442625904, 1.548985336, 1.676265824, 1.828340761, 2.009695609, 2.225478927, 2.48153638, 2.784415935, 3.14132891, 3.560047845, 4.04871938, 4.615569542, 5.26848195, 6.014438592, 6.858830049, 7.804668264, 8.851768732, 9.996004929, 11.228766118, 12.536757561, 13.902257701, 15.303885189, 16.71783761, 18.119465098, 19.484965238, 20.792956681, 22.02571787, 23.169954068, 24.217054536, 25.16289275, 26.007284207, 26.75324085, 27.406153257, 27.973003419, 28.461674954, 28.88039389, 29.237306865, 29.54018642, 29.796243872, 30.012027191, 30.193382038, 30.345456976, 30.472737463, 30.579096895, 30.667856124, 30.741845564, 30.803465993, 30.854745696, 30.897392664, 30.932841298, 30.962293553, 30.986754759, 31.007064503, 31.023923079}
End Class

''' <summary>Cuts a text into the pieces the expressive voice knows.</summary>
Public Class Words
    Private ReadOnly _vocab As Dictionary(Of String, Integer)
    Private ReadOnly _merges As New Dictionary(Of (String, String), Integer)

    Public Sub New(file_ As String)
        Using doc = JsonDocument.Parse(File.ReadAllBytes(file_))
            Dim m = doc.RootElement.GetProperty("model"), k = 0
            _vocab = m.GetProperty("vocab").EnumerateObject().ToDictionary(Function(p) p.Name, Function(p) p.Value.GetInt32())
            For Each e In m.GetProperty("merges").EnumerateArray()
                Dim s = If(e.ValueKind = JsonValueKind.String, e.GetString(), Nothing), cut = If(s Is Nothing, 0, s.IndexOf(" "c, 1))
                Dim pair = If(s Is Nothing, (e(0).GetString(), e(1).GetString()), (s.Substring(0, cut), s.Substring(cut + 1)))
                _merges(pair) = k
                k += 1
            Next
        End Using
    End Sub

    Public Function Codes(text As String) As List(Of Integer)
        Dim parts = (ChrW(&H2581) & text.Replace(" "c, ChrW(&H2581))).EnumerateRunes().Select(Function(r) r.ToString()).ToList()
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
        Dim res As New List(Of Integer)
        For Each p In parts
            Dim id As Integer
            If _vocab.TryGetValue(p, id) Then
                res.Add(id)
            Else
                For Each b In Encoding.UTF8.GetBytes(p) : res.Add(_vocab($"<0x{b:X2}>")) : Next
            End If
        Next
        Return res
    End Function
End Class
