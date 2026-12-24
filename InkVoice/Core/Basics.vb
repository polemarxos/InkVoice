Imports System.IO
Imports System.Text.Json

''' <summary>Folders. Everything lives next to InkVoice.exe, so the whole folder can be moved to another disk or PC.</summary>
Public Module Paths
    Private _base As String

    Public Property BaseDir As String
        Get
            If _base Is Nothing Then _base = FindBase()
            Return _base
        End Get
        Set(value As String)
            _base = value
        End Set
    End Property

    ''' <summary>True when the exe folder can't be written and the user profile is used instead.</summary>
    Public Property IsFallback As Boolean

    Private Function FindBase() As String
        Dim exeDir = Path.GetDirectoryName(Environment.ProcessPath)
        Try
            Dim probe = Path.Combine(exeDir, ".inkvoice-" & Guid.NewGuid().ToString("N") & ".tmp")
            File.WriteAllText(probe, "")
            File.Delete(probe)
            Return exeDir
        Catch
            IsFallback = True
            Dim d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InkVoice")
            Directory.CreateDirectory(d)
            Return d
        End Try
    End Function

    Private Function Folder(name As String) As String
        Dim d = Path.Combine(BaseDir, name)
        Directory.CreateDirectory(d)
        Return d
    End Function

    Public ReadOnly Property Tools As String
        Get
            Return Folder("tools")
        End Get
    End Property

    ''' <summary>Unfinished books.</summary>
    Public ReadOnly Property Work As String
        Get
            Return Folder("work")
        End Get
    End Property
End Module

''' <summary>inkvoice.log next to the exe. Logging never throws.</summary>
Public Module Log
    Private ReadOnly _gate As New Object

    Public ReadOnly Property FilePath As String
        Get
            Return Path.Combine(Paths.BaseDir, "inkvoice.log")
        End Get
    End Property

    Public Sub Write(text As String, Optional ex As Exception = Nothing)
        Try
            SyncLock _gate
                Dim f = FilePath
                If File.Exists(f) AndAlso New FileInfo(f).Length > 1024 * 1024 Then File.Move(f, f & ".old", True)
                Dim line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") & "  " & text
                If ex IsNot Nothing Then line &= Environment.NewLine & "    " & ex.ToString().Replace(vbLf, vbLf & "    ")
                File.AppendAllText(f, line & Environment.NewLine)
            End SyncLock
        Catch
        End Try
    End Sub
End Module

''' <summary>User interface language: every text is written as T("Greek", "English").</summary>
Public Module Lang
    Public Property Greek As Boolean = True

    Public Function T(el As String, en As String) As String
        Return If(Greek, el, en)
    End Function
End Module

Public Class AppSettings
    Public Property Language As String = ""            ' "", "el", "en"
    Public Property Dark As Boolean = True
    ''' <summary>auto, cpu, or gpu:name.</summary>
    Public Property Device As String = "auto"
    Public Property Make As New MakeOptions
    Public Property SaveFolder As String = ""         ' empty: next to the book
    Public Property Ocr As OcrMode = OcrMode.Auto
    Public Property OcrLanguages As String = "ell+eng"
    Public Property SkipFootnotes As Boolean = True
    Public Property Sayings As New List(Of Saying)
    ''' <summary>When all books are done: nothing, sleep, off.</summary>
    Public Property AfterAll As String = "nothing"
    Public Property WindowW As Integer = 0
    Public Property WindowH As Integer = 0
    Public Property Maximized As Boolean = False

    Private Shared Function FileName() As String
        Return Path.Combine(Paths.BaseDir, "settings.json")
    End Function

    Public Shared Function Load() As AppSettings
        Dim s As AppSettings = Nothing
        Try
            If File.Exists(FileName()) Then s = JsonSerializer.Deserialize(Of AppSettings)(File.ReadAllText(FileName()))
        Catch ex As Exception
            Log.Write("Settings could not be read, using defaults", ex)
        End Try
        If s Is Nothing Then s = New AppSettings
        If String.IsNullOrEmpty(s.Device) Then s.Device = "auto"
        If s.Make Is Nothing Then s.Make = New MakeOptions
        If s.Sayings Is Nothing Then s.Sayings = New List(Of Saying)
        If Not {"ell+eng", "grc+ell+eng", "eng"}.Contains(s.OcrLanguages) Then s.OcrLanguages = "ell+eng"
        If Not {"nothing", "sleep", "off"}.Contains(s.AfterAll) Then s.AfterAll = "nothing"
        s.Make.Fix()
        Return s
    End Function

    Public Sub Save()
        Try
            JsonFile.Save(FileName(), Me)
        Catch ex As Exception
            Log.Write("Settings could not be saved", ex)
        End Try
    End Sub
End Class

Public Module JsonFile
    Private ReadOnly Options As New JsonSerializerOptions With {.WriteIndented = True, .Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping}

    ''' <summary>Writes to a temporary file first, so a crash can't leave half a file behind.</summary>
    Public Sub Save(Of TItem)(fileName As String, item As TItem)
        Dim tmp = fileName & ".tmp"
        File.WriteAllText(tmp, JsonSerializer.Serialize(item, Options))
        File.Move(tmp, fileName, True)
    End Sub
End Module

Public Module Fmt
    Public Function Time(seconds As Double) As String
        If Double.IsNaN(seconds) OrElse seconds < 0 Then seconds = 0
        Dim s = CInt(Math.Floor(seconds))
        If s >= 3600 Then Return $"{s \ 3600}:{(s \ 60) Mod 60:00}:{s Mod 60:00}"
        Return $"{s \ 60}:{s Mod 60:00}"
    End Function

    Public Function Bytes(n As Long) As String
        If n >= 1L << 30 Then Return (n / (1L << 30)).ToString("0.0") & " GB"
        If n >= 1L << 20 Then Return (n / (1L << 20)).ToString("0") & " MB"
        Return (n / 1024.0).ToString("0") & " KB"
    End Function

    ''' <summary>A name that Windows accepts as a file or folder name.</summary>
    Public Function SafeName(name As String) As String
        Dim bad = "<>:""/\|?*".ToCharArray()
        Dim sb As New Text.StringBuilder
        For Each c In If(name, "")
            sb.Append(If(AscW(c) < 32 OrElse bad.Contains(c), "_"c, c))
        Next
        Dim r = sb.ToString().Trim().TrimEnd("."c, " "c)
        If r.Length > 100 Then r = r.Substring(0, 100).TrimEnd("."c, " "c)
        If r = "" Then r = "book"
        Dim stem = r.Split("."c)(0).ToUpperInvariant()
        If {"CON", "PRN", "AUX", "NUL"}.Contains(stem) OrElse Text.RegularExpressions.Regex.IsMatch(stem, "^(COM|LPT)[1-9]$") Then r = "_" & r
        Return r
    End Function
End Module
