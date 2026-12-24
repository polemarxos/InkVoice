Imports System.IO
Imports System.IO.Compression
Imports System.Net
Imports System.Net.Http
Imports System.Net.Http.Headers
Imports System.Security.Cryptography
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>A file the app needs, with its exact version and checksum.</summary>
Public Class Asset
    Public Property Id As String
    Public Property Title As String
    Public Property Url As String
    Public Property Sha256 As String
    Public Property Size As Long
    ''' <summary>Folder inside "tools".</summary>
    Public Property Folder As String
    ''' <summary>For archives: path inside the archive -> file name. Empty: the download itself is the file.</summary>
    Public Property Extract As Dictionary(Of String, String)
    Public Property FileName As String

    Public Function Target() As String
        Return Path.Combine(Paths.Tools, Folder, If(FileName, Extract.Values.First()))
    End Function

    Public Function IsInstalled() As Boolean
        Dim dir = Path.Combine(Paths.Tools, Folder)
        If Extract Is Nothing Then
            Dim f As New FileInfo(Path.Combine(dir, FileName))
            Return f.Exists AndAlso f.Length = Size
        End If
        Dim marker = Path.Combine(dir, Id & ".ok")
        Return Extract.Values.All(Function(v) File.Exists(Path.Combine(dir, v))) AndAlso File.Exists(marker) AndAlso File.ReadAllText(marker).Trim() = Sha256
    End Function

    Private Const Voice_ As String = "https://huggingface.co/Supertone/supertonic-3/resolve/3cadd1ee6394adea1bd021217a0e650ede09a323/"
    Private Const Tess As String = "https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/87416418657359cb625c412a48b6e1d6d41c29bd/"

    ' the sound part of the Turbo model speaks every language and needs a fifth of the work
    Private Const Turbo As String = "https://huggingface.co/ResembleAI/chatterbox-turbo-ONNX/resolve/d21799bd0354adb85e348b8a0442a8405110a2cf/onnx/"
    Private Const Actor_ As String = "https://huggingface.co/onnx-community/chatterbox-multilingual-ONNX/resolve/452d3f434aa592098f1eedac9099f33642ab2da5/"
    Private Const Nuget As String = "https://api.nuget.org/v3-flatcontainer/"

    Public Shared ReadOnly All As Asset() = {
        New Asset With {.Id = "v_duration_predictor", .Title = "Supertonic 3", .Folder = "voice", .FileName = "duration_predictor.onnx", .Size = 3700147, .Url = Voice_ & "onnx/duration_predictor.onnx",
            .Sha256 = "c3eb91414d5ff8a7a239b7fe9e34e7e2bf8a8140d8375ffb14718b1c639325db"},
        New Asset With {.Id = "v_text_encoder", .Title = "Supertonic 3", .Folder = "voice", .FileName = "text_encoder.onnx", .Size = 36416150, .Url = Voice_ & "onnx/text_encoder.onnx",
            .Sha256 = "c7befd5ea8c3119769e8a6c1486c4edc6a3bc8365c67621c881bbb774b9902ff"},
        New Asset With {.Id = "v_vector_estimator", .Title = "Supertonic 3", .Folder = "voice", .FileName = "vector_estimator.onnx", .Size = 256534781, .Url = Voice_ & "onnx/vector_estimator.onnx",
            .Sha256 = "883ac868ea0275ef0e991524dc64f16b3c0376efd7c320af6b53f5b780d7c61c"},
        New Asset With {.Id = "v_vocoder", .Title = "Supertonic 3", .Folder = "voice", .FileName = "vocoder.onnx", .Size = 101424195, .Url = Voice_ & "onnx/vocoder.onnx",
            .Sha256 = "085de76dd8e8d5836d6ca66826601f615939218f90e519f70ee8a36ed2a4c4ba"},
        New Asset With {.Id = "v_tts", .Title = "Supertonic 3", .Folder = "voice", .FileName = "tts.json", .Size = 8253, .Url = Voice_ & "onnx/tts.json",
            .Sha256 = "42078d3aef1cd43ab43021f3c54f47d2d75ceb4e75f627f118890128b06a0d09"},
        New Asset With {.Id = "v_unicode_indexer", .Title = "Supertonic 3", .Folder = "voice", .FileName = "unicode_indexer.json", .Size = 277676, .Url = Voice_ & "onnx/unicode_indexer.json",
            .Sha256 = "9bf7346e43883a81f8645c81224f786d43c5b57f3641f6e7671a7d6c493cb24f"},
        New Asset With {.Id = "v_F1", .Title = "Supertonic 3", .Folder = "voice", .FileName = "F1.json", .Size = 292046, .Url = Voice_ & "voice_styles/F1.json",
            .Sha256 = "bbdec6ee00231c2c742ad05483df5334cab3b52fda3ba38e6a07059c4563dbc2"},
        New Asset With {.Id = "v_F2", .Title = "Supertonic 3", .Folder = "voice", .FileName = "F2.json", .Size = 292423, .Url = Voice_ & "voice_styles/F2.json",
            .Sha256 = "7c722c6a72707b1a77f035d67f0d1351ba187738e06f7683e8c72b1df3477fc6"},
        New Asset With {.Id = "v_F3", .Title = "Supertonic 3", .Folder = "voice", .FileName = "F3.json", .Size = 290794, .Url = Voice_ & "voice_styles/F3.json",
            .Sha256 = "12f6ef2573baa2defa1128069cb59f203e3ab67c92af77b42df8a0e3a2f7c6ab"},
        New Asset With {.Id = "v_F4", .Title = "Supertonic 3", .Folder = "voice", .FileName = "F4.json", .Size = 291808, .Url = Voice_ & "voice_styles/F4.json",
            .Sha256 = "c2fa764c1225a76dfc3e2c73e8aa4f70d9ee48793860eb34c295fff01c2e032b"},
        New Asset With {.Id = "v_F5", .Title = "Supertonic 3", .Folder = "voice", .FileName = "F5.json", .Size = 291479, .Url = Voice_ & "voice_styles/F5.json",
            .Sha256 = "45966e73316415626cf41a7d1c6f3b4c70dbc1ba2bee5c1978ef0ce33244fc8d"},
        New Asset With {.Id = "v_M1", .Title = "Supertonic 3", .Folder = "voice", .FileName = "M1.json", .Size = 291748, .Url = Voice_ & "voice_styles/M1.json",
            .Sha256 = "e35604687f5d23694b8e91593a93eec0e4eca6c0b02bb8ed69139ab2ea6b0a5b"},
        New Asset With {.Id = "v_M2", .Title = "Supertonic 3", .Folder = "voice", .FileName = "M2.json", .Size = 292055, .Url = Voice_ & "voice_styles/M2.json",
            .Sha256 = "b76cbf62bac707c710cf0ae5aba5e31eea1a6339a9734bfae33ab98499534a50"},
        New Asset With {.Id = "v_M3", .Title = "Supertonic 3", .Folder = "voice", .FileName = "M3.json", .Size = 290198, .Url = Voice_ & "voice_styles/M3.json",
            .Sha256 = "ea1ac35ccb91b0d7ecad533a2fbd0eec10c91513d8951e3b25fbba99954e159b"},
        New Asset With {.Id = "v_M4", .Title = "Supertonic 3", .Folder = "voice", .FileName = "M4.json", .Size = 291522, .Url = Voice_ & "voice_styles/M4.json",
            .Sha256 = "ca8eefad4fcd989c9379032ff3e50738adc547eeb5e221b82593a6d7b3bac303"},
        New Asset With {.Id = "v_M5", .Title = "Supertonic 3", .Folder = "voice", .FileName = "M5.json", .Size = 291469, .Url = Voice_ & "voice_styles/M5.json",
            .Sha256 = "dd22b92740314321f8ae11c5e87f8dd60d060f15dd3a632b5adf77f471f77af2"},
        New Asset With {.Id = "ell", .Title = "Tesseract: Greek", .Folder = "tessdata", .FileName = "ell.traineddata", .Size = 1419514, .Url = Tess & "ell.traineddata",
            .Sha256 = "4fba8a0b461038d51f1c20d043d4f2ac38c4e778f1b90830847f7bd8fa3ba726"},
        New Asset With {.Id = "eng", .Title = "Tesseract: English", .Folder = "tessdata", .FileName = "eng.traineddata", .Size = 4113088, .Url = Tess & "eng.traineddata",
            .Sha256 = "7d4322bd2a7749724879683fc3912cb542f19906c83bcc1a52132556427170b2"},
        New Asset With {.Id = "grc", .Title = "Tesseract: ancient Greek", .Folder = "tessdata", .FileName = "grc.traineddata", .Size = 2246328, .Url = Tess & "grc.traineddata",
            .Sha256 = "57b735557eeb67503803cf9f99786dd0b62417931352601952a0b1a23b6c4759"},
        New Asset With {.Id = "ffmpeg", .Title = "FFmpeg", .Folder = "ffmpeg", .Size = 38893844,
            .Url = "https://files.pythonhosted.org/packages/d9/07/73b19acba7237928a8199c5526d9370b842bf51db457c4cbe835d7d2b9cd/imageio_ffmpeg-0.8.2-py3-none-win_amd64.whl",
            .Sha256 = "c5d528e1daa9c17c71d7a600c31e1a0983ca739a20dd014159b2b7431b0b1ea7",
            .Extract = New Dictionary(Of String, String) From {{"imageio_ffmpeg/binaries/ffmpeg-win-x86_64-*.exe", "ffmpeg.exe"}}},
        New Asset With {.Id = "c_tokenizer_json", .Title = "Chatterbox", .Folder = "actor", .FileName = "tokenizer.json", .Size = 71798, .Url = Actor_ & "tokenizer.json",
            .Sha256 = "29d48c4a178f6af3ad5130097c34744639e9294847b38a7b912c8c68027cb819"},
        New Asset With {.Id = "c_embed_tokens_onnx_data", .Title = "Chatterbox", .Folder = "actor", .FileName = "embed_tokens.onnx_data", .Size = 68390912, .Url = Actor_ & "onnx/embed_tokens.onnx_data",
            .Sha256 = "2a15f7dd73b2ee47f6edf87740324011594b5a528ed6471ae55e327ed6cad68c"},
        New Asset With {.Id = "c_speech_encoder_onnx", .Title = "Chatterbox", .Folder = "actor", .FileName = "speech_encoder.onnx", .Size = 1184608, .Url = Actor_ & "onnx/speech_encoder.onnx",
            .Sha256 = "8f1c8a0f89b77bf9cd5dd8f2e034eb2c79dc00fe70d41196b28c257643b00ccb"},
        New Asset With {.Id = "c_speech_encoder_onnx_data", .Title = "Chatterbox", .Folder = "actor", .FileName = "speech_encoder.onnx_data", .Size = 591274880, .Url = Actor_ & "onnx/speech_encoder.onnx_data",
            .Sha256 = "92f8f290fc9720e169bc2412c507209e20b03f6564bc3243739e25c56f7dfb8f"},
        New Asset With {.Id = "c_turbo_onnx", .Title = "Chatterbox Turbo", .Folder = "turbo", .FileName = "conditional_decoder.onnx", .Size = 1889468, .Url = Turbo & "conditional_decoder.onnx",
            .Sha256 = "8c43f3a1d0ddb1a86e226a244d7cda5396c67f5c6412789c23900c646e3ffc50"},
        New Asset With {.Id = "c_turbo_onnx_data", .Title = "Chatterbox Turbo", .Folder = "turbo", .FileName = "conditional_decoder.onnx_data", .Size = 768593792, .Url = Turbo & "conditional_decoder.onnx_data",
            .Sha256 = "05f162a519f3e9abaf0b7337ae037f4af8b2b30c4455d39b2c61ed3a9b2b5476"},
        New Asset With {.Id = "c_language_model_q4_onnx", .Title = "Chatterbox", .Folder = "actor", .FileName = "language_model_q4.onnx", .Size = 227911, .Url = Actor_ & "onnx/language_model_q4.onnx",
            .Sha256 = "7f8cdca83b2493536cbf3acf421199808a3d68736f55f4eabd20ef8a99da4313"},
        New Asset With {.Id = "c_language_model_q4_onnx_data", .Title = "Chatterbox", .Folder = "actor", .FileName = "language_model_q4.onnx_data", .Size = 353621248, .Url = Actor_ & "onnx/language_model_q4.onnx_data",
            .Sha256 = "e79ab8784122a501718868b9631ff46e151c552d9b24e50f25d721f375e3526c"},
        New Asset With {.Id = "g_language_model_fp16_onnx", .Title = "Chatterbox", .Folder = "actor", .FileName = "language_model_fp16.onnx", .Size = 172657, .Url = Actor_ & "onnx/language_model_fp16.onnx",
            .Sha256 = "0c36a5bbbc2a4ed8c345033896612cd320fd0971a0f5e6447ab4cdd2d7f22e36"},
        New Asset With {.Id = "g_language_model_fp16_onnx_data", .Title = "Chatterbox", .Folder = "actor", .FileName = "language_model_fp16.onnx_data", .Size = 1040316416, .Url = Actor_ & "onnx/language_model_fp16.onnx_data",
            .Sha256 = "16dca11ae994e78427fa3090cc6faf347a15988ca40809c1bd9f2721f3b759a0"},
        New Asset With {.Id = "director", .Title = "Gemma 4 E4B", .Folder = "llama", .FileName = "gemma-4-E4B-it-Q4_K_M.gguf", .Size = 4977171584, .Url = "https://huggingface.co/unsloth/gemma-4-E4B-it-GGUF/resolve/bfc15c382204943c3a8fff0c750b94ae2364d7a3/gemma-4-E4B-it-Q4_K_M.gguf",
            .Sha256 = "85a896a047553e842f25297ee5b031d64ff30147d9c4af17b1e4b394cd1fab87"},
        New Asset With {.Id = "llama-cpu", .Title = "llama.cpp", .Folder = "llama", .Size = 67110721, .Url = Nuget & "llamasharp.backend.cpu/1.1.2/llamasharp.backend.cpu.1.1.2.nupkg",
            .Sha256 = "dc8302493de403e3d26dad8f0f404160bce679117d5fa9adac34231b037be6ff",
            .Extract = New Dictionary(Of String, String) From {{"LLamaSharpRuntimes/win-x64/native/avx2/llama.dll", "cpu/llama.dll"}, {"LLamaSharpRuntimes/win-x64/native/avx2/ggml.dll", "cpu/ggml.dll"}, {"LLamaSharpRuntimes/win-x64/native/avx2/ggml-base.dll", "cpu/ggml-base.dll"}, {"LLamaSharpRuntimes/win-x64/native/avx2/ggml-cpu.dll", "cpu/ggml-cpu.dll"}, {"LLamaSharpRuntimes/win-x64/native/avx2/mtmd.dll", "cpu/mtmd.dll"}}},
        New Asset With {.Id = "llama-gpu", .Title = "llama.cpp (Vulkan)", .Folder = "llama", .Size = 15522319, .Url = Nuget & "llamasharp.backend.vulkan.windows/1.1.2/llamasharp.backend.vulkan.windows.1.1.2.nupkg",
            .Sha256 = "d74f32a2dcbb8d28661083af16de9e39e2ba1e495787075acbe350c0bbaf368e",
            .Extract = New Dictionary(Of String, String) From {{"LLamaSharpRuntimes/win-x64/native/vulkan/llama.dll", "gpu/llama.dll"}, {"LLamaSharpRuntimes/win-x64/native/vulkan/ggml.dll", "gpu/ggml.dll"}, {"LLamaSharpRuntimes/win-x64/native/vulkan/ggml-base.dll", "gpu/ggml-base.dll"}, {"LLamaSharpRuntimes/win-x64/native/vulkan/ggml-vulkan.dll", "gpu/ggml-vulkan.dll"}, {"LLamaSharpRuntimes/win-x64/native/vulkan/mtmd.dll", "gpu/mtmd.dll"}}},
        New Asset With {.Id = "whisper-model", .Title = "Whisper small", .Folder = "whisper", .FileName = "ggml-small-q5_1.bin", .Size = 190085487, .Url = "https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-small-q5_1.bin",
            .Sha256 = "ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb"},
        New Asset With {.Id = "whisper-cpu", .Title = "Whisper", .Folder = "whisper-cpu", .Size = 22328333, .Url = Nuget & "whisper.net.runtime/1.9.6/whisper.net.runtime.1.9.6.nupkg",
            .Sha256 = "7c5b1c3891393123a7e6daa0bb9831d6aeb809e28fceeb917517e2b64ba0ff75",
            .Extract = New Dictionary(Of String, String) From {{"build/win-x64/whisper.dll", "runtimes/win-x64/whisper.dll"}, {"build/win-x64/ggml-whisper.dll", "runtimes/win-x64/ggml-whisper.dll"}, {"build/win-x64/ggml-base-whisper.dll", "runtimes/win-x64/ggml-base-whisper.dll"}, {"build/win-x64/ggml-cpu-whisper.dll", "runtimes/win-x64/ggml-cpu-whisper.dll"}}},
        New Asset With {.Id = "whisper-gpu", .Title = "Whisper (Vulkan)", .Folder = "whisper-gpu", .Size = 38798245, .Url = Nuget & "whisper.net.runtime.vulkan/1.9.6/whisper.net.runtime.vulkan.1.9.6.nupkg",
            .Sha256 = "d2fcb589269d1a70ae164f1402adba977aad3504579dfb50fe993674527be11e",
            .Extract = New Dictionary(Of String, String) From {{"build/win-x64/whisper.dll", "runtimes/vulkan/win-x64/whisper.dll"}, {"build/win-x64/ggml-whisper.dll", "runtimes/vulkan/win-x64/ggml-whisper.dll"}, {"build/win-x64/ggml-base-whisper.dll", "runtimes/vulkan/win-x64/ggml-base-whisper.dll"}, {"build/win-x64/ggml-cpu-whisper.dll", "runtimes/vulkan/win-x64/ggml-cpu-whisper.dll"}, {"build/win-x64/ggml-vulkan-whisper.dll", "runtimes/vulkan/win-x64/ggml-vulkan-whisper.dll"}}}}

    ''' <summary>Everything that reading aloud needs.</summary>
    Public Shared Function ForVoice() As String()
        Return All.Where(Function(a) a.Id.StartsWith("v_") OrElse a.Id = "ffmpeg").Select(Function(a) a.Id).ToArray()
    End Function

    ''' <summary>Live narration: the actor, the director and the ear, on top of the plain voices.</summary>
    Public Shared Function ForLive(gpu As Boolean) As String()
        Return ForVoice().Concat(All.Where(Function(a) a.Id.StartsWith("c_") OrElse (gpu AndAlso a.Id.StartsWith("g_")) OrElse {"director", "llama-cpu", "whisper-model", If(gpu, "whisper-gpu", "whisper-cpu")}.Contains(a.Id) OrElse (gpu AndAlso a.Id = "llama-gpu")).Select(Function(a) a.Id)).ToArray()
    End Function

    Public Shared Function ForOcr(languages As String) As String()
        Return languages.Split("+"c)
    End Function

    Public Shared Function ById(id As String) As Asset
        Return All.First(Function(a) a.Id = id)
    End Function

    Public Shared Function Missing(ids As IEnumerable(Of String)) As List(Of Asset)
        Return ids.Select(Function(i) ById(i)).Where(Function(a) Not a.IsInstalled()).ToList()
    End Function
End Class

Public Class DownloadProgress
    Public Property Title As String
    Public Property Done As Long
    Public Property Total As Long
    Public Property BytesPerSecond As Double
    Public Property Checking As Boolean
End Class

Public Module Downloader
    Private ReadOnly Http As HttpClient = MakeClient()

    Private Function MakeClient() As HttpClient
        Dim c As New HttpClient(New SocketsHttpHandler With {.ConnectTimeout = TimeSpan.FromSeconds(30), .AutomaticDecompression = DecompressionMethods.None}) With {.Timeout = Timeout.InfiniteTimeSpan}
        c.DefaultRequestHeaders.UserAgent.ParseAdd("InkVoice/1.0")
        Return c
    End Function

    ''' <summary>Downloads, checks and unpacks every file that is missing.</summary>
    Public Async Function EnsureAsync(ids As IEnumerable(Of String), progress As Action(Of DownloadProgress), ct As CancellationToken) As Task
        For Each a In Asset.Missing(ids)
            Await FetchAsync(a, progress, ct).ConfigureAwait(False)
        Next
    End Function

    Private Async Function FetchAsync(a As Asset, progress As Action(Of DownloadProgress), ct As CancellationToken) As Task
        Dim dir = Path.Combine(Paths.Tools, a.Folder)
        Directory.CreateDirectory(dir)
        ' the checksum in the name means that a half download of another version is never continued
        Dim part = Path.Combine(dir, a.Id & "-" & a.Sha256.Substring(0, 8) & ".part")
        CheckSpace(dir, a, If(File.Exists(part), New FileInfo(part).Length, 0L))
        Log.Write("Downloading " & a.Id & " from " & a.Url)
        Dim attempt = 0
        Do
            attempt += 1
            Dim failure As Exception = Nothing
            Try
                Await DownloadAsync(a, part, progress, ct).ConfigureAwait(False)
            Catch ex As OperationCanceledException When ct.IsCancellationRequested
                Throw
            Catch ex As Exception When TypeOf ex Is HttpRequestException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is OperationCanceledException
                failure = ex
            End Try
            If failure Is Nothing Then
                progress?.Invoke(New DownloadProgress With {.Title = a.Title, .Done = 1, .Total = 1, .Checking = True})
                Dim actual = Await HashAsync(part, ct).ConfigureAwait(False)
                If actual = a.Sha256 Then Exit Do
                File.Delete(part)
                failure = New InvalidDataException(Lang.T("Το αρχείο που κατέβηκε δεν είναι σωστό: ", "The downloaded file is not correct: ") & a.Title)
            End If
            Log.Write($"Download of {a.Id}, attempt {attempt} failed", failure)
            If attempt >= 4 Then Throw New IOException(Lang.T("Δεν ολοκληρώθηκε η λήψη του ", "Could not download ") & a.Title & ". " & Lang.T("Έλεγξε τη σύνδεση και δοκίμασε ξανά: η λήψη θα συνεχίσει από εκεί που έμεινε.", "Check your connection and try again: the download continues where it stopped."), failure)
            Await Task.Delay(1500 * attempt, ct).ConfigureAwait(False)
        Loop
        Await Task.Run(Sub() Install(a, part, dir), ct).ConfigureAwait(False)
        Log.Write("Installed " & a.Id)
    End Function

    Private Sub CheckSpace(dir As String, a As Asset, already As Long)
        Dim free As Long
        Try
            free = New DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))).AvailableFreeSpace
        Catch
            Return
        End Try
        Dim need = Math.Max(a.Size, 60L << 20) * If(a.Extract Is Nothing, 1, 3) - already + (100L << 20)
        If free < need Then Throw New IOException(Lang.T($"Δεν υπάρχει αρκετός χώρος στον δίσκο: χρειάζονται {Fmt.Bytes(need)} και υπάρχουν {Fmt.Bytes(free)}.", $"Not enough disk space: {Fmt.Bytes(need)} needed, {Fmt.Bytes(free)} free."))
    End Sub

    Private Async Function DownloadAsync(a As Asset, part As String, progress As Action(Of DownloadProgress), ct As CancellationToken) As Task
        Dim have = If(File.Exists(part), New FileInfo(part).Length, 0L)
        If a.Extract Is Nothing AndAlso have = a.Size Then Return
        Using req As New HttpRequestMessage(HttpMethod.Get, a.Url)
            If have > 0 Then req.Headers.Range = New RangeHeaderValue(have, Nothing)
            Using resp = Await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(False)
                If resp.StatusCode = HttpStatusCode.RequestedRangeNotSatisfiable Then Return ' already complete; the checksum decides
                resp.EnsureSuccessStatusCode()
                If resp.StatusCode <> HttpStatusCode.PartialContent Then have = 0
                Dim total = have + If(resp.Content.Headers.ContentLength, 0L)
                Dim clock = Stopwatch.StartNew()
                Dim lastShown = -1000L, got = 0L
                Using src = Await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(False),
                      dst As New FileStream(part, If(have > 0, FileMode.Append, FileMode.Create), FileAccess.Write, FileShare.None, 1 << 20)
                    Dim buf(131071) As Byte
                    Do
                        Dim n As Integer
                        ' a connection that goes quiet for 40 seconds counts as lost
                        Using quiet = CancellationTokenSource.CreateLinkedTokenSource(ct)
                            quiet.CancelAfter(TimeSpan.FromSeconds(40))
                            n = Await src.ReadAsync(buf.AsMemory(), quiet.Token).ConfigureAwait(False)
                        End Using
                        If n = 0 Then Exit Do
                        dst.Write(buf, 0, n)
                        got += n
                        If clock.ElapsedMilliseconds - lastShown > 200 Then
                            lastShown = clock.ElapsedMilliseconds
                            progress?.Invoke(New DownloadProgress With {.Title = a.Title, .Done = have + got, .Total = total, .BytesPerSecond = got / Math.Max(0.2, clock.Elapsed.TotalSeconds)})
                        End If
                    Loop
                End Using
                If total > 0 AndAlso have + got < total Then Throw New IOException("The connection closed early.")
            End Using
        End Using
    End Function

    Private Async Function HashAsync(file As String, ct As CancellationToken) As Task(Of String)
        Using fs As New FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, True)
            Return Convert.ToHexString(Await SHA256.HashDataAsync(fs, ct).ConfigureAwait(False)).ToLowerInvariant()
        End Using
    End Function

    Private Sub Install(a As Asset, part As String, dir As String)
        If a.Extract Is Nothing Then
            File.Move(part, Path.Combine(dir, a.FileName), True)
            Return
        End If
        Using z = ZipFile.OpenRead(part)
            For Each pair In a.Extract
                Dim star = pair.Key.IndexOf("*"c)
                Dim e = z.Entries.FirstOrDefault(Function(x) If(star < 0, x.FullName = pair.Key, x.FullName.StartsWith(pair.Key.Substring(0, star)) AndAlso x.FullName.EndsWith(pair.Key.Substring(star + 1))))
                If e Is Nothing Then Throw New InvalidDataException(pair.Key & " is missing from the download of " & a.Title)
                Dim target = Path.Combine(dir, pair.Value)
                Directory.CreateDirectory(Path.GetDirectoryName(target))
                e.ExtractToFile(target, True)
            Next
        End Using
        File.WriteAllText(Path.Combine(dir, a.Id & ".ok"), a.Sha256)
        File.Delete(part)
    End Sub
End Module
