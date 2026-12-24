Imports System.Drawing
Imports System.IO
Imports System.Threading
Imports System.Windows.Forms

Public Module Program
    Public Property RestartAfterExit As Boolean
    Friend SelfTest As String

    <STAThread>
    Public Function Main(args As String()) As Integer
        Application.SetHighDpiMode(HighDpiMode.SystemAware)
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException)
        AddHandler Application.ThreadException, Sub(s, e)
                                                    Log.Write("Unexpected error", e.Exception)
                                                    If SelfTest IsNot Nothing Then Environment.Exit(3)
                                                    MsgDialog.Fail(Nothing, Lang.T("Απρόσμενο σφάλμα", "Unexpected error"), e.Exception.Message & vbCrLf & vbCrLf & Lang.T("Λεπτομέρειες: ", "Details: ") & Log.FilePath)
                                                End Sub
        AddHandler AppDomain.CurrentDomain.UnhandledException, Sub(s, e) Log.Write("Unexpected error in the background", TryCast(e.ExceptionObject, Exception))

        Dim i = Array.IndexOf(args, "--selftest")
        If i >= 0 AndAlso i + 2 < args.Length Then
            SelfTest = args(i + 1)
            Return Tester.Run(args(i + 1), args(i + 2), args.Skip(i + 3).ToArray())
        End If

        ' one window per folder: two copies would fight over the same settings
        Dim name = "InkVoice-" & Convert.ToHexString(Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Paths.BaseDir.ToLowerInvariant()))).Substring(0, 16)
        Using one As New Mutex(False, name)
            Dim mine = False
            Try
                mine = one.WaitOne(TimeSpan.FromSeconds(If(args.Contains("--updated"), 15, 1)))
            Catch ex As AbandonedMutexException
                mine = True
            End Try
            Dim settings = AppSettings.Load()
            Lang.Greek = If(settings.Language = "", Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName = "el", settings.Language = "el")
            Theme.Dark = settings.Dark
            If Not mine Then
                MsgDialog.Info(Nothing, Lang.T("Το InkVoice είναι ήδη ανοιχτό", "InkVoice is already open"), Lang.T("Κοίτα στη γραμμή εργασιών.", "Look in the taskbar."))
                Return 1
            End If
            Log.Write($"InkVoice {Updater.Current().ToString(3)} on {Environment.OSVersion.VersionString}, {Environment.ProcessorCount} threads")
            Dim files = args.Where(Function(a) File.Exists(a) OrElse Directory.Exists(a)).ToArray()
            Dim worker As New Worker(settings, JobList.Load())
            JobList.CleanUp(worker.Jobs)
            Application.Run(New Shell(settings, worker, files))
            one.ReleaseMutex()
        End Using
        If RestartAfterExit Then Process.Start(New ProcessStartInfo(Environment.ProcessPath, "--updated") With {.UseShellExecute = False})?.Dispose()
        Return 0
    End Function
End Module

''' <summary>
''' Keeps one message loop for the whole run, also while the window is rebuilt for another language or theme: books that are
''' being made go on, because their answers always find the same thread.
''' </summary>
Public Class Shell
    Inherits ApplicationContext

    Private ReadOnly _set As AppSettings
    Private ReadOnly _work As Worker

    Public Sub New(settings As AppSettings, worker As Worker, files As String())
        _set = settings
        _work = worker
        Open(files)
    End Sub

    Private Sub Open(files As String())
        Dim f As New MainForm(_set, _work)
        AddHandler f.FormClosed, Sub()
                                     If Not f.Rebuild Then
                                         ExitThread()
                                         Return
                                     End If
                                     Lang.Greek = _set.Language <> "en"
                                     Theme.Dark = _set.Dark
                                     Open({})
                                 End Sub
        If files.Length > 0 Then AddHandler f.Shown, Sub() f.BeginInvoke(Sub() f.AddFiles(files))
        f.Show()
    End Sub
End Class
