Imports System.IO

''' <summary>The models that are in memory now. Whoever opens one says so, and says when it is closed.</summary>
Public Module InUse
    Private ReadOnly _all As New List(Of Entry)

    Private Class Entry
        Implements IDisposable
        Public Name As String, Card As Boolean
        Public Sub Dispose() Implements IDisposable.Dispose
            SyncLock _all : _all.Remove(Me) : End SyncLock
        End Sub
    End Class

    Public Function Add(name As String, onCard As Boolean) As IDisposable
        Dim e As New Entry With {.Name = name, .Card = onCard}
        SyncLock _all : _all.Add(e) : End SyncLock
        Return e
    End Function

    Public Function List() As List(Of String)
        SyncLock _all
            Return _all.Select(Function(e) e.Name & If(e.Card, Lang.T(" (κάρτα)", " (card)"), Lang.T(" (επεξεργαστής)", " (processor)"))).Distinct().ToList()
        End SyncLock
    End Function
End Module

''' <summary>A model or tool in the folder "tools", as the settings show it.</summary>
Public Class ModelInfo
    Public Property Name As String
    Public Property Use As String
    Private ReadOnly _files As Func(Of IEnumerable(Of String))

    Private Sub New(name_ As String, use_ As String, files As Func(Of IEnumerable(Of String)))
        Name = name_
        Use = use_
        _files = files
    End Sub

    Private Shared Function Inside(folder As String) As IEnumerable(Of String)
        Dim d = Path.Combine(Paths.Tools, folder)
        Return If(Directory.Exists(d), Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories), Array.Empty(Of String)())
    End Function

    Public Shared Function All() As List(Of ModelInfo)
        Dim isModel = Function(f As String) Path.GetExtension(f) = ".gguf" OrElse Path.GetFileName(f).StartsWith("director")
        Dim res As New List(Of ModelInfo) From {
            New ModelInfo("Supertonic 3", Lang.T("Οι 10 φωνές, για κάθε αφήγηση", "The 10 voices, for every narration"), Function() Inside("voice")),
            New ModelInfo("VoxCPM2", Lang.T("Εκφραστική φωνή της ζωντανής αφήγησης", "Expressive voice of live narration"), Function() Inside("vox")),
            New ModelInfo("Gemma 4 E4B", Lang.T("Σκηνοθέτης: βρίσκει ποιος μιλάει και πώς", "Director: finds who speaks and how"), Function() Inside("llama").Where(isModel)),
            New ModelInfo("llama.cpp", Lang.T("Μηχανή του σκηνοθέτη", "Engine of the director"), Function() Inside("llama").Where(Function(f) Not isModel(f))),
            New ModelInfo("Whisper small", Lang.T("Ακούει κάθε γραμμή και βρίσκει λάθη", "Listens to every line and finds mistakes"), Function() Inside("whisper").Concat(Inside("whisper-gpu")).Concat(Inside("whisper-cpu"))),
            New ModelInfo("Tesseract", Lang.T("Αναγνώριση κειμένου σε σαρώσεις", "Text recognition for scans"), Function() Inside("tessdata")),
            New ModelInfo("FFmpeg", Lang.T("Φτιάχνει τα αρχεία M4B και MP3", "Makes the M4B and MP3 files"), Function() Inside("ffmpeg"))}
        Dim old As New ModelInfo("Chatterbox", Lang.T("Παλιά φωνή, δεν χρησιμοποιείται πια", "Old voice, not used any more"), Function() Inside("actor").Concat(Inside("turbo")))
        If old.Size > 0 Then res.Add(old)
        Return res
    End Function

    Public ReadOnly Property Size As Long
        Get
            Return _files().Sum(Function(f) New FileInfo(f).Length)
        End Get
    End Property

    ''' <summary>Deletes the files, all or none: False when one of them is still in use.</summary>
    Public Function Delete() As Boolean
        Dim list = _files().ToList()
        For Each f In list
            Try
                Using New FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None) : End Using
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                Log.Write(Name & " was not deleted, a file is in use: " & Path.GetFileName(f))
                Return False
            End Try
        Next
        For Each f In list : File.Delete(f) : Next
        Log.Write($"Deleted {Name}: {list.Count} files")
        Return True
    End Function
End Class
