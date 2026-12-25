Imports System.IO
Imports System.Threading

''' <summary>Voices the user added: sound files in the folder "voices" next to the app.</summary>
Public Module OwnVoices
    Private Const Mark As String = "own:"
    Private ReadOnly Kinds As String() = {".wav", ".mp3", ".m4a", ".ogg", ".opus", ".flac", ".wma", ".aac"}

    Public Function Folder() As String
        Return Path.Combine(Paths.BaseDir, "voices")
    End Function

    Public Function List() As List(Of String)
        If Not Directory.Exists(Folder()) Then Return New List(Of String)
        Return Directory.GetFiles(Folder()).Where(Function(f) Kinds.Contains(Path.GetExtension(f).ToLowerInvariant())).Select(Function(f) Mark & Path.GetFileName(f)).OrderBy(Function(f) f).ToList()
    End Function

    Public Function Exists(id As String) As Boolean
        Return IsOwn(id) AndAlso File.Exists(FileOf(id))
    End Function

    Public Function IsOwn(id As String) As Boolean
        Return id IsNot Nothing AndAlso id.StartsWith(Mark)
    End Function

    Public Function FileOf(id As String) As String
        Return Path.Combine(Folder(), Path.GetFileName(id.Substring(Mark.Length)))
    End Function

    Public Function Name(id As String) As String
        If IsOwn(id) Then Return Path.GetFileNameWithoutExtension(id.Substring(Mark.Length))
        Return If(id(0) = "F"c, Lang.T("Γυναικεία ", "Female "), Lang.T("Ανδρική ", "Male ")) & id.Substring(1)
    End Function

    ''' <summary>Identity of a voice for the cache: changes when the user replaces the file.</summary>
    Public Function Print(id As String) As String
        If Not Exists(id) Then Return id
        Dim i As New FileInfo(FileOf(id))
        Return id & i.Length & i.LastWriteTimeUtc.Ticks
    End Function

    ''' <summary>Takes back a voice that turned out not to be usable; the user's own file is never touched.</summary>
    Public Sub Drop(id As String, source As String)
        If Not Exists(id) OrElse Path.GetFullPath(source).Equals(Path.GetFullPath(FileOf(id)), StringComparison.OrdinalIgnoreCase) Then Return
        Try
            File.Delete(FileOf(id))
        Catch ex As IOException
            Log.Write("A voice sample could not be deleted", ex)
        End Try
    End Sub

    Public Function Add(source As String) As String
        Directory.CreateDirectory(Folder())
        Dim target = Path.Combine(Folder(), Fmt.SafeName(Path.GetFileNameWithoutExtension(source)) & Path.GetExtension(source).ToLowerInvariant())
        If Not Path.GetFullPath(source).Equals(Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase) Then File.Copy(source, target, True)
        Return Mark & Path.GetFileName(target)
    End Function
End Module

''' <summary>Live narration: the actor speaks, the ear listens, and a line that came out wrong is said again.</summary>
Public Class Stage
    Implements IDisposable

    Private Const Good As Double = 0.92, Fair As Double = 0.8, Poor As Double = 0.6, Tries As Integer = 3
    Private ReadOnly _voice As Voice
    Private ReadOnly _actor As Actor
    Private ReadOnly _ear As Ear
    Private ReadOnly _lang As String
    Private ReadOnly _greek As Greek

    ''' <summary>Languages of the expressive voice that the plain voice speaks too (it makes the samples).</summary>
    Public Shared Function Speaks(language As String) As Boolean
        Return {"el", "en", "de", "fr", "it", "es", "pt", "ru", "tr", "nl", "pl"}.Contains(language)
    End Function

    Public Sub New(voice As Voice, card As GpuInfo, language As String, greek_ As Greek)
        _voice = voice
        _lang = language
        _greek = greek_
        _actor = New Actor(Path.Combine(Paths.Tools, "vox"), card)
        ForgetOldVoice()
        Try
            _ear = New Ear(card IsNot Nothing)
        Catch ex As Exception
            Log.Write("The listening check does not work; lines are used without it", ex)
        End Try
    End Sub

    ''' <summary>The expressive voice of the first test versions took 3 GB that nothing uses any more.</summary>
    Private Shared Sub ForgetOldVoice()
        For Each f In {"actor/tokenizer.json", "actor/embed_tokens.onnx_data", "actor/speech_encoder.onnx", "actor/speech_encoder.onnx_data", "actor/language_model_q4.onnx", "actor/language_model_q4.onnx_data", "actor/language_model_fp16.onnx",
                       "actor/language_model_fp16.onnx_data", "actor/language_model_card.onnx", "actor/conditional_decoder.onnx", "actor/conditional_decoder.onnx_data", "turbo/conditional_decoder.onnx", "turbo/conditional_decoder.onnx_data"}
            Try
                Dim p = Path.Combine(Paths.Tools, f)
                If File.Exists(p) Then File.Delete(p)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                Log.Write("An old file could not be deleted", ex)
            End Try
        Next
        For Each d In {"actor", "turbo"}
            Dim p = Path.Combine(Paths.Tools, d)
            If Directory.Exists(p) AndAlso Not Directory.EnumerateFileSystemEntries(p).Any() Then Directory.Delete(p)
        Next
    End Sub

    Private _lines, _again, _bad As Integer
    Private _seconds, _marks As Double
    Private ReadOnly _meeting As New Object
    Private ReadOnly _whole As Stopwatch = Stopwatch.StartNew()

    ''' <summary>Now and then a line in the log about where the time goes.</summary>
    Private Sub Note()
        If _lines <> 5 AndAlso _lines Mod 50 <> 0 Then Return
        Log.Write($"Live narration after {_lines} lines: {_seconds:0} s of sound in {_whole.Elapsed.TotalSeconds:0} s; {_actor.Lines} at a time; {_actor.Pace}; voice {_actor.Think_:0} s on {If(_actor.Device, "the processor")}, sound {_actor.Sound_:0} s on {If(_actor.SoundDevice, "the processor")}, listening {If(_ear?.Busy, 0):0} s; {_again} said again, average mark {_marks / _lines:0.00}, {_bad} by the plain voice")
    End Sub

    Public ReadOnly Property Device As String
        Get
            Return _actor.Device
        End Get
    End Property

    ''' <summary>The first seconds of a voice that the user added.</summary>
    Public Shared Function OwnSample(id As String) As Single()
        Dim tmp = Path.Combine(Paths.Work, "voice-" & Guid.NewGuid().ToString("N") & ".f32")
        Try
            Ffmpeg.Run({"-i", OwnVoices.FileOf(id), "-t", "15", "-af", "silenceremove=start_periods=1:start_threshold=-45dB,loudnorm=I=-22:TP=-2", "-ar", Actor.Rate.ToString(), "-ac", "1", "-f", "f32le", "-y", tmp}, CancellationToken.None)
            Dim b = File.ReadAllBytes(tmp), s(b.Length \ 4 - 1) As Single
            Buffer.BlockCopy(b, 0, s, 0, s.Length * 4)
            Return s
        Finally
            If File.Exists(tmp) Then File.Delete(tmp)
        End Try
    End Function

    ''' <summary>Faster than anyone reads a book aloud; an angry or frightened line may be.</summary>
    Public Shared Function Rushed(p As Piece, seconds As Double) As Boolean
        Dim letters = p.Text.Where(Function(c) Char.IsLetter(c)).Count()
        Return letters > 15 AndAlso If(p.How.Style, "").Contains("slow") AndAlso letters / seconds > 17
    End Function

    Private Function Sample(id As String, text As String) As Single()
        If OwnVoices.Exists(id) Then Return OwnSample(id)
        Dim base = If(Voice.Ids.Contains(id), id, "F1")
        Dim t = If(_lang = "el", "Η νύχτα έπεσε γρήγορα πάνω από το χωριό. Κανείς δεν μιλούσε, μα όλοι ήξεραν πως κάτι είχε αλλάξει για πάντα. Τι θα έκαναν τώρα;", If(text.Length < 90, text & " " & text, text))
        Return Fit(_voice.Speak(t, _lang, base, 14, SamplePace, 11), _voice.Rate)
    End Function

    ''' <summary>The expressive voice takes over the pace of its sample.</summary>
    Private Const SamplePace As Double = 0.9

    ''' <summary>To the rate of the actor.</summary>
    Private Shared Function Fit(s As Single(), rate As Integer) As Single()
        Dim n = CInt(s.LongLength * Actor.Rate \ rate), r(n - 1) As Single
        For i = 0 To n - 1
            Dim p = i * CDbl(rate) / Actor.Rate, a = CInt(Math.Floor(p)), f = CSng(p - a)
            r(i) = s(Math.Min(a, s.Length - 1)) * (1 - f) + s(Math.Min(a + 1, s.Length - 1)) * f
        Next
        Return r
    End Function

    ''' <summary>How many lines should be asked for at the same time: those on the card, and some that become sound meanwhile.</summary>
    Public ReadOnly Property Together As Integer
        Get
            Return If(_actor.Device Is Nothing, 2, _actor.Lines + 4)
        End Get
    End Property

    Private ReadOnly _recent As New Queue(Of Double)
    Private _recentLevel As Integer

    ''' <summary>Bad marks one after the other mean that the card is calculating wrongly, not that the lines are difficult.</summary>
    Private Sub Doubt(mark As Double, level As Integer)
        If _ear Is Nothing OrElse _actor.Device Is Nothing Then Return
        Dim bad = False
        SyncLock _recent
            If level < _recentLevel Then Return
            If level > _recentLevel Then _recent.Clear() : _recentLevel = level
            _recent.Enqueue(mark)
            If _recent.Count > 10 Then _recent.Dequeue()
            bad = _recent.Count >= 6 AndAlso _recent.Average() < 0.7
        End SyncLock
        If bad Then _actor.StepDown(level)
    End Sub

    ''' <summary>Hears what the voice is preparing: 0 opening, 1 checking the card, and how much of it is done.</summary>
    Public WriteOnly Property Told As Action(Of Integer, Double)
        Set(value As Action(Of Integer, Double))
            _actor.Told = value
        End Set
    End Property
    Private _shownWords As Integer

    ''' <param name="moved">Hears which try it is and how much of it is done.</param>
    Public Function Play(p As Piece, seed As Integer, ct As CancellationToken, Optional moved As Action(Of Integer, Double) = Nothing) As Single()
        SyncLock _meeting
            If Not _actor.Knows(p.Voice) Then
                _actor.Meet(p.Voice, Sample(p.Voice, p.Text))
                _actor.EndOfMeeting()
            End If
        End SyncLock
        Dim wanted = Ear.Sound(p.Text, _greek), best As Single() = Nothing, bestMark = -1.0, again = 0
        For i = 0 To Tries - 1
            ' a second try when something sounds wrong, a third one only when it is really bad
            If i = 2 AndAlso bestMark >= Fair Then Exit For
            If i > 0 Then again += 1
            ct.ThrowIfCancellationRequested()
            Dim level = _actor.Level, attempt = again
            Dim s = _actor.Speak(p.Text, _lang, p.Voice, p.How, seed + i * 7919, ct, If(moved Is Nothing, Nothing, New Action(Of Double)(Sub(f As Double) moved(attempt, f))))
            Dim seconds = s.Length / CDbl(Actor.Rate), mark = 0.0
            If s.Length > 0 AndAlso seconds < 3 + p.Text.Length * 0.16 Then
                If _ear Is Nothing Then Return Louder(s, p.Gain)
                Dim heard = _ear.Hear(s, Actor.Rate, _lang, ct)
                mark = Ear.Match(wanted, Ear.Sound(heard, _greek))
                If mark < Poor AndAlso Interlocked.Increment(_shownWords) <= 12 Then Log.Write($"Mark {mark:0.00}, {seconds:0.0} s, seed {seed + i * 7919}: '{p.Text}' was heard as '{heard}'")
                If Rushed(p, seconds) Then mark -= 0.09
            End If
            If mark = 0 AndAlso seconds >= 3 + p.Text.Length * 0.16 AndAlso Interlocked.Increment(_shownWords) <= 12 Then Log.Write($"{seconds:0.0} s is too long for this: '{p.Text}'")
            Doubt(mark, level)
            If mark < Good AndAlso _actor.Level <> level Then
                ' the model has changed since: this line starts again
                bestMark = -1 : again = 0 : i = -1
                Continue For
            End If
            If mark > bestMark Then bestMark = mark : best = s
            If mark >= Good Then Exit For
        Next
        If bestMark < Poor Then
            Log.Write($"The expressive voice could not say this ({bestMark:0.00}), the plain voice does: {p.Text}")
            best = Fit(_voice.Speak(p.Text, _lang, If(Voice.Ids.Contains(p.Voice), p.Voice, "F1"), 8, SamplePace, seed), _voice.Rate)
        End If
        SyncLock _meeting
            _lines += 1
            _again += again
            _marks += bestMark
            _seconds += best.Length / CDbl(Actor.Rate)
            If bestMark < Poor Then
                _bad += 1
                ' a card that never gets a line right is not to be trusted
                If _bad >= 4 AndAlso _bad = _lines AndAlso _actor.Device IsNot Nothing Then _actor.LeaveCard(New InvalidDataException("no line could be understood"))
            End If
            Note()
        End SyncLock
        Return Louder(best, p.Gain)
    End Function

    ''' <summary>Every line to the same loudness, and then as loud as its mood asks.</summary>
    Private Shared Function Louder(s As Single(), gain As Double) As Single()
        Dim sum = 0.0, n = 0, top = 0.0F
        For Each v In s
            If Math.Abs(v) > 0.01F Then sum += CDbl(v) * v : n += 1
            top = Math.Max(top, Math.Abs(v))
        Next
        If n = 0 Then Return s
        Dim k = CSng(Math.Min(Math.Clamp(0.09 / Math.Sqrt(sum / n), 0.3, 4) * gain, 0.97 / top))
        For i = 0 To s.Length - 1 : s(i) *= k : Next
        Return s
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        _actor?.Dispose()
        _ear?.Dispose()
    End Sub
End Class
