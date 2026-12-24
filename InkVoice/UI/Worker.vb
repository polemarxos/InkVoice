Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' Opens books and makes audiobooks, one after the other, in the background. Everything here is called and answered on the
''' window's thread; only the heavy work runs elsewhere.
''' </summary>
Public Class Worker
    Private Declare Function SetThreadExecutionState Lib "kernel32" (flags As UInteger) As UInteger

    Public ReadOnly Property Jobs As List(Of Job)
    Private ReadOnly _set As AppSettings
    Private _ui As SynchronizationContext
    Private _voice As Voice
    Private _voiceDevice As String = ""
    Private ReadOnly _voiceGate As New Object
    Private _opening As Boolean
    Private _openStop As CancellationTokenSource
    Private _openNow As Job
    Private _makeStop As CancellationTokenSource
    Private _makeNow As Job
    Private _skip As Boolean
    Private ReadOnly _direct As New HashSet(Of Job)
    Private _preview As Stage
    Private _previewKey As String = ""
    Private ReadOnly _gate As New ManualResetEventSlim(True)
    Private ReadOnly _wanted As New HashSet(Of Job)
    Private ReadOnly _again As New Dictionary(Of Job, OcrMode)

    ''' <summary>One book changed; Nothing means the list or the state of the whole program.</summary>
    Public Event Changed(j As Job)
    ''' <summary>Every waiting book is finished.</summary>
    Public Event Finished(done As Integer, failed As Integer)
    ''' <summary>The director has finished a book that waited only for that.</summary>
    Public Event Directed(j As Job)

    Public Sub New(settings As AppSettings, jobs As List(Of Job))
        _set = settings
        Me.Jobs = jobs
    End Sub

    Public ReadOnly Property Running As Boolean
        Get
            Return _makeStop IsNot Nothing
        End Get
    End Property

    Public ReadOnly Property Paused As Boolean
        Get
            Return Not _gate.IsSet
        End Get
    End Property

    Public ReadOnly Property Current As Job
        Get
            Return _makeNow
        End Get
    End Property

    ''' <summary>Called once the window exists: goes on opening the books of last time.</summary>
    Public Sub Start()
        _ui = SynchronizationContext.Current
        OpenAll()
    End Sub

    Private Sub Tell(j As Job)
        RaiseEvent Changed(j)
    End Sub

    Private Sub Post(j As Job)
        _ui.Post(Sub() Tell(j), Nothing)
    End Sub

    Public Sub Add(files As IEnumerable(Of List(Of String)))
        For Each f In files
            If Jobs.Any(Function(j) j.Files.SequenceEqual(f, StringComparer.OrdinalIgnoreCase)) Then Continue For
            Jobs.Add(New Job With {.Files = f})
        Next
        Save()
        Tell(Nothing)
        OpenAll()
    End Sub

    Public Sub Save()
        JobList.Save(Jobs)
    End Sub

    Public Sub Remove(j As Job)
        If j Is _makeNow Then _skip = True : _makeStop?.Cancel() : _gate.Set()
        If j Is _openNow Then _openStop?.Cancel()
        Jobs.Remove(j)
        _wanted.Remove(j)
        Save()
        Tell(Nothing)
    End Sub

    ''' <summary>Reads the file again and forgets the user's changes in the text.</summary>
    Public Sub Reopen(j As Job, mode As OcrMode)
        If j Is _makeNow OrElse j Is _openNow Then Return
        _again(j) = mode
        j.Book = Nothing
        j.State = JobState.Added
        j.Message = ""
        Tell(j)
        OpenAll()
    End Sub

    Private Async Sub OpenAll()
        If _opening OrElse _ui Is Nothing Then Return
        _opening = True
        Try
            Do
                ' books that were finished last time are opened too, to show their cover and chapters
                Dim j = Jobs.FirstOrDefault(Function(x) x.State = JobState.Added OrElse (x.State = JobState.Done AndAlso x.Book Is Nothing AndAlso Not x.Tried))
                If j Is Nothing Then Exit Do
                Dim before = j.State, mode = _set.Ocr, again = _again.Remove(j, mode)
                If Not again Then mode = _set.Ocr
                j.Tried = True
                _openNow = j
                _openStop = New CancellationTokenSource
                j.State = JobState.Opening : j.Fraction = 0 : j.Detail = ""
                Tell(j)
                Dim ct = _openStop.Token, langs = _set.OcrLanguages
                Dim opt As New ReadOptions With {.Ocr = mode, .OcrLanguages = langs, .SkipFootnotes = _set.SkipFootnotes,
                    .Report = Sub(f, t)
                                  j.Fraction = f : j.Detail = t
                                  Post(j)
                              End Sub,
                    .NeedOcr = Sub() Downloader.EnsureAsync(Asset.ForOcr(langs), Sub(p)
                                                                                     j.Detail = Lang.T("Λήψη αρχείων αναγνώρισης κειμένου…", "Downloading text recognition files…")
                                                                                     Post(j)
                                                                                 End Sub, ct).GetAwaiter().GetResult()}
                Try
                    Await Task.Run(Sub() j.Open(opt, again, ct))
                    j.State = If(before = JobState.Done, JobState.Done, If(_wanted.Remove(j), JobState.Waiting, JobState.Ready))
                Catch ex As OperationCanceledException
                    j.State = JobState.Failed : j.Message = Lang.T("Ακυρώθηκε", "Cancelled")
                Catch ex As Exception
                    If TypeOf ex IsNot BookException Then Log.Write("Could not open " & j.Files(0), ex) Else Log.Write("Could not open a book: " & ex.Message)
                    j.State = JobState.Failed : j.Message = Explain(ex)
                    _wanted.Remove(j)
                End Try
                _openStop.Dispose()
                _openStop = Nothing : _openNow = Nothing
                j.Fraction = 0 : j.Detail = ""
                Tell(j)
            Loop
        Finally
            _opening = False
        End Try
        Save()
        Tell(Nothing)
    End Sub

    Private Shared Function Explain(ex As Exception) As String
        If TypeOf ex Is AggregateException Then ex = ex.GetBaseException()
        If TypeOf ex Is UnauthorizedAccessException Then Return Lang.T("Δεν υπάρχει άδεια για αυτό το αρχείο ή τον φάκελο.", "No permission for this file or folder.")
        If TypeOf ex Is OutOfMemoryException Then Return Lang.T("Δεν έφτασε η μνήμη του υπολογιστή.", "The computer ran out of memory.")
        If TypeOf ex Is DllNotFoundException Then Return Lang.T("Λείπει ένα αρχείο της εφαρμογής: ", "A file of the app is missing: ") & ex.Message
        Return ex.Message
    End Function

    Public Function GetVoice() As Voice
        SyncLock _voiceGate
            ' another device was chosen: whoever still uses the old voice keeps it until done
            If _voice Is Nothing OrElse _voiceDevice <> _set.Device Then
                _voiceDevice = _set.Device
                _voice = New Voice(Path.Combine(Paths.Tools, "voice"), Gpu.Choose(_voiceDevice))
            End If
            Return _voice
        End SyncLock
    End Function

    ''' <summary>Live narration for listening to a few lines; kept, because it takes long to open.</summary>
    Public Function Preview(language As String, texts As IEnumerable(Of String)) As Stage
        Dim v = GetVoice()
        SyncLock _voiceGate
            Dim key = language & "|" & _set.Device
            If _preview Is Nothing OrElse _previewKey <> key Then
                _preview?.Dispose()
                _preview = Nothing
                _preview = New Stage(v, Gpu.Choose(_set.Device), language, If(language = "el", New Greek(texts), Nothing))
                _previewKey = key
            End If
            Return _preview
        End SyncLock
    End Function

    ''' <summary>Closes the models that are in memory. False while books are being opened or made.</summary>
    Public Function Release() As Boolean
        If Running OrElse _opening Then Return False
        EndPreview()
        SyncLock _voiceGate
            _voice?.Dispose()
            _voice = Nothing
        End SyncLock
        GC.Collect()
        GC.WaitForPendingFinalizers()
        Return True
    End Function

    Private Sub EndPreview()
        SyncLock _voiceGate
            _preview?.Dispose()
            _preview = Nothing
        End SyncLock
    End Sub

    Public Function OptionsOf(j As Job) As MakeOptions
        Return If(j?.Options, _set.Make)
    End Function

    Public Function FolderOf(j As Job) As String
        Return If(_set.SaveFolder <> "", _set.SaveFolder, Path.GetDirectoryName(Path.GetFullPath(j.Files(0))))
    End Function

    ''' <summary>Books that a click on Start would make.</summary>
    Public Function Startable() As List(Of Job)
        Return Jobs.Where(Function(j) {JobState.Added, JobState.Opening, JobState.Ready}.Contains(j.State)).ToList()
    End Function

    ''' <param name="onlyDirect">Decide who speaks and how, but make no audio yet.</param>
    Public Async Sub Make(books As IEnumerable(Of Job), Optional onlyDirect As Boolean = False)
        For Each j In books
            If j.State = JobState.Working OrElse Not Jobs.Contains(j) Then Continue For
            If onlyDirect Then _direct.Add(j) Else _direct.Remove(j)
            If j.Book Is Nothing Then
                _wanted.Add(j)
                If j.State = JobState.Failed OrElse j.State = JobState.Done Then j.State = JobState.Added
            Else
                j.State = JobState.Waiting
            End If
            j.Message = "" : j.Fraction = 0
        Next
        Tell(Nothing)
        OpenAll()
        If Running Then Return
        Dim done = 0, failed = 0, stopped = False
        _makeStop = New CancellationTokenSource
        _gate.Set()
        ' the computer must not fall asleep in the middle of a book
        If OperatingSystem.IsWindows() Then SetThreadExecutionState(&H80000001UI)
        Tell(Nothing)
        Try
            Do
                Dim j = Jobs.FirstOrDefault(Function(x) x.State = JobState.Waiting)
                If j Is Nothing Then
                    If _wanted.Count = 0 OrElse _makeStop.IsCancellationRequested Then Exit Do
                    Await Task.Delay(200)
                    Continue Do
                End If
                _makeNow = j
                j.State = JobState.Working : j.Fraction = 0 : j.Left = -1
                Tell(j)
                Dim ct = _makeStop.Token, folder = FolderOf(j), opt = OptionsOf(j).Copy()
                ' a copy, so that changes in the window can't get in the way
                Dim book = JsonSerializer.Deserialize(Of Book)(JsonSerializer.Serialize(j.Book)), say = _set.Sayings.ToList()
                Dim onlyThis = _direct.Remove(j)
                Try
                    Dim made = Await Task.Run(Function()
                                                  EndPreview()
                                                  Dim m As New Maker(GetVoice(), j.Folder()) With {.OnlyDirect = onlyThis, .Card = If(opt.Live, Gpu.Choose(_set.Device), Nothing), .Directed = Sub(b) TakeActs(j, b)}
                                                  Return m.Run(book, opt, say, folder, Sub(p)
                                                                                           j.Fraction = p.Fraction : j.Detail = p.Text : j.Left = p.Left
                                                                                           Post(j)
                                                                                       End Sub, ct, _gate)
                                              End Function)
                    If onlyThis Then
                        j.State = JobState.Ready
                        ' after the acts, which are on their way through the message queue
                        _ui.Post(Sub() RaiseEvent Directed(j), Nothing)
                    Else
                        j.Output = made
                        j.State = JobState.Done : j.Fraction = 1 : done += 1
                    End If
                Catch ex As OperationCanceledException
                    j.State = JobState.Ready
                    If _skip Then
                        ' only this book was removed: go on with the rest
                        _skip = False
                        _makeStop.Dispose()
                        _makeStop = New CancellationTokenSource
                    Else
                        stopped = True
                    End If
                Catch ex As Exception
                    If TypeOf ex IsNot BookException Then Log.Write("Could not make " & j.Name(), ex)
                    j.State = JobState.Failed : j.Message = Explain(ex) : failed += 1
                End Try
                _makeNow = Nothing
                j.Left = -1 : j.Detail = ""
                Save()
                Tell(j)
            Loop Until stopped
        Finally
            If OperatingSystem.IsWindows() Then SetThreadExecutionState(&H80000000UI)
            _makeStop.Dispose()
            _makeStop = Nothing : _makeNow = Nothing
            _gate.Set()
            _wanted.Clear()
            _direct.Clear()
            For Each j In Jobs.Where(Function(x) x.State = JobState.Waiting) : j.State = JobState.Ready : Next
            Save()
            Tell(Nothing)
        End Try
        If Not stopped Then RaiseEvent Finished(done, failed)
    End Sub

    ''' <summary>Comes from the working copy of the book: only the direction is taken over.</summary>
    Private Sub TakeActs(j As Job, from As Book)
        Dim acts = from.Chapters.Select(Function(c) c.Acts).ToList(), cast = from.Cast.Select(Function(c) New CastMember With {.Name = c.Name, .Sex = c.Sex, .Voice = c.Voice}).ToList()
        _ui.Post(Sub()
                     If j.Book Is Nothing OrElse j.Book.Chapters.Count <> acts.Count Then Return
                     For i = 0 To acts.Count - 1 : j.Book.Chapters(i).Acts = acts(i) : Next
                     j.Book.Cast = cast
                     Try
                         j.SaveBook()
                     Catch ex As Exception
                         Log.Write("The direction could not be saved", ex)
                     End Try
                 End Sub, Nothing)
    End Sub

    Public Sub Pause(on_ As Boolean)
        If on_ Then _gate.Reset() Else _gate.Set()
        Tell(Nothing)
    End Sub

    ''' <summary>Stops everything. What is ready stays, and the next start goes on from there.</summary>
    Public Sub StopAll()
        _skip = False
        _makeStop?.Cancel()
        _gate.Set()
    End Sub

    Public Sub StopOpening()
        For Each j In Jobs.Where(Function(x) x.State = JobState.Added) : j.Tried = True : Next
        _openStop?.Cancel()
    End Sub
End Class
