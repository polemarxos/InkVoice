Imports System.IO
Imports System.Text.RegularExpressions
Imports System.Threading
Imports Whisper.net
Imports Whisper.net.LibraryLoader

''' <summary>Listens to what the expressive voice said and compares it with the text.</summary>
Public Class Ear
    Implements IDisposable

    Private ReadOnly _factory As WhisperFactory
    Private Shared _loaded As String
    Private ReadOnly _shown As IDisposable

    Public Sub New(gpu As Boolean)
        If OperatingSystem.IsWindows() AndAlso _loaded Is Nothing Then
            ' Windows can hold one Whisper engine per run of the program
            _loaded = If(gpu, "whisper-gpu", "whisper-cpu")
            RuntimeOptions.LibraryPath = Path.Combine(Paths.Tools, _loaded, "whisper.dll")
            RuntimeOptions.RuntimeLibraryOrder = New List(Of RuntimeLibrary) From {If(gpu, RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu)}
        End If
        _factory = WhisperFactory.FromPath(Path.Combine(Paths.Tools, "whisper", "ggml-small-q5_1.bin"), New WhisperFactoryOptions With {.UseGpu = gpu})
        _shown = InUse.Add("Whisper small", gpu)
    End Sub

    ''' <summary>Seconds of work so far.</summary>
    Public Property Busy As Double

    Public Function Hear(samples As Single(), rate As Integer, language As String, ct As CancellationToken) As String
        Dim n = CInt(samples.LongLength * 16000 \ rate), x(Math.Max(17600, n + 4000) - 1) As Single
        For i = 0 To n - 1
            Dim p = i * CDbl(rate) / 16000, a = CInt(Math.Floor(p)), f = CSng(p - a)
            x(i) = samples(Math.Min(a, samples.Length - 1)) * (1 - f) + samples(Math.Min(a + 1, samples.Length - 1)) * f
        Next
        Dim text = ""
        ' it takes a moment, and stopping it halfway leaves the engine in a state that can't be cleaned up
        SyncLock _factory
            Dim clock = Stopwatch.StartNew()
            Dim w = _factory.CreateBuilder().WithThreads(Math.Clamp(Environment.ProcessorCount - 1, 1, 8)).WithLanguage(language).WithNoContext().Build()
            Dim e = w.ProcessAsync(x, CancellationToken.None).GetAsyncEnumerator()
            Try
                While e.MoveNextAsync().AsTask().GetAwaiter().GetResult() : text &= e.Current.Text & " " : End While
            Finally
                e.DisposeAsync().AsTask().GetAwaiter().GetResult()
                w.DisposeAsync().AsTask().GetAwaiter().GetResult()
            End Try
            Busy += clock.Elapsed.TotalSeconds
        End SyncLock
        ct.ThrowIfCancellationRequested()
        Return text.Trim()
    End Function

    ''' <summary>Greek the way it sounds: "φοβάσαι" and "φοβάσε" are the same, "Άννα" and "Ανά" are not.</summary>
    Public Shared Function Sound(text As String, greek_ As Greek) As String
        Dim t = If(greek_ Is Nothing, text, greek_.Prepare(text)).ToLowerInvariant()
        t = Regex.Replace(t, "[^\p{L}]", "")
        For Each p In {("αι", "ε"), ("αί", "έ"), ("ει", "ι"), ("εί", "ί"), ("οι", "ι"), ("οί", "ί"), ("υι", "ι"), ("ου", "U"), ("ού", "Ú"), ("η", "ι"), ("ή", "ί"), ("υ", "ι"), ("ύ", "ί"), ("ϋ", "ι"), ("ΰ", "ί"), ("ϊ", "ι"), ("ΐ", "ί"), ("ω", "ο"), ("ώ", "ό"), ("ς", "σ")}
            t = t.Replace(p.Item1, p.Item2)
        Next
        ' one-syllable words are written with and without an accent; double letters sound like one
        Return Regex.Replace(t, "([^αεοιάέόί])\1+", "$1")
    End Function

    ''' <summary>1 when everything was said, lower with every wrong sound.</summary>
    Public Shared Function Match(wanted As String, heard As String) As Double
        If wanted = "" Then Return 1
        Return 1 - Layout.Steps(wanted, heard) / CDbl(Math.Max(wanted.Length, heard.Length))
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        _shown.Dispose()
        _factory.Dispose()
    End Sub
End Class
