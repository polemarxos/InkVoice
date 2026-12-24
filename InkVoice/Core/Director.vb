Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports LLama
Imports LLama.Common
Imports LLama.Native
Imports LLama.Sampling

''' <summary>A piece of a chapter that one person says in one mood.</summary>
Public Class Act
    Public Property Text As String = ""
    Public Property Speech As Boolean
    ''' <summary>Paragraph it belongs to; the pause at the end of a paragraph is longer.</summary>
    Public Property Paragraph As Integer
    ''' <summary>Name of the character, or empty for the narrator.</summary>
    Public Property Who As String = ""
    Public Property Mood As String = "ουδέτερο"
    ''' <summary>1 whisper to 5 shout.</summary>
    Public Property Level As Integer = 2
    ''' <summary>False until the director, or the user, has decided.</summary>
    Public Property Done As Boolean
End Class

Public Class CastMember
    Public Property Name As String = ""
    ''' <summary>m or f.</summary>
    Public Property Sex As String = "m"
    ''' <summary>F1…M5, or own:name.</summary>
    Public Property Voice As String = ""
End Class

''' <summary>Cuts the text into narration and speech. The words themselves are never changed.</summary>
Public Module Acts
    Private Const Clitic As String = "(?:(?:μου|σου|του|της|μας|σας|τους|τον|την|το|με|σε)\s+)?"
    Private Const Said As String = "(?:είπ|λέ|ρώτ|απάντ|αποκρίθηκ|απαντ|φώναξ|φωνάζ|ψιθύρ|ψιθυρ|μουρμούρ|μουρμουρ|έκαν|πρόσθεσ|συνέχισ|συνεχίζ|αναφώνησ|ούρλιαξ|γέλασ|αναστέναξ|σχολίασ|παρατήρησ|διέκοψ|επέμειν|παραδέχτηκ|εξήγησ|δήλωσ|μονολόγησ|τραύλισ|διέταξ|παρακάλεσ|κλαψούρισ|βρυχήθηκ|ξεφώνισ|ακούστηκ|πετάχτηκ|κατέληξ|υποσχέθηκ|προειδοποίησ|ικέτεψ|σιγομουρμούρ|έσκουξ|τσίριξ|στρίγκλισ|αποφάσισ|ανακοίνωσ|επανέλαβ|ψέλλισ|ρωτ)\p{L}*"
    Private Const SaidEn As String = "(?:(?:he|she|i|they|we|the\s+\p{L}+|\p{Lu}\p{L}+)\s+)?(?:said|says|asked|replied|answered|whispered|shouted|cried|yelled|muttered|murmured|added|continued|exclaimed)\b"
    Private ReadOnly Tag As New Regex("(?<=[,.!;?…»])\s*[—–-]?\s*(?=(?:" & Clitic & Said & "|" & SaidEn & "))")
    Private ReadOnly TagStart As New Regex("^\s*[—–-]?\s*(?:" & Clitic & Said & "|" & SaidEn & ")")

    Public Function Split(paragraphs As IList(Of String)) As List(Of Act)
        Dim res As New List(Of Act)
        For i = 0 To paragraphs.Count - 1
            Dim p = paragraphs(i), n = i
            If Not p.Any(Function(c) Char.IsLetterOrDigit(c)) Then Continue For
            Dim put = Sub(text As String, speech As Boolean)
                          text = text.Trim()
                          If Not text.Any(Function(c) Char.IsLetterOrDigit(c)) Then Return
                          If speech Then
                              res.Add(New Act With {.Text = text, .Speech = True, .Paragraph = n, .Level = 3})
                          Else
                              For Each part In Calm(text) : res.Add(New Act With {.Text = part, .Paragraph = n}) : Next
                          End If
                      End Sub
            If Regex.IsMatch(p, "^\s*[—–-]\s*\S") Then
                Dashes(Regex.Replace(p, "^\s*[—–-]\s*", ""), put)
            Else
                Quotes(p, put)
            End If
        Next
        Return res
    End Function

    ''' <summary>"Έλα, είπε εκείνη. Σε περιμένω." is speech, narration, speech.</summary>
    Private Sub Dashes(p As String, put As Action(Of String, Boolean))
        For Each part In Regex.Split(p, "(?<=[\p{L}.,;!?…»])\s+[—–]\s*|\s*[—–]\s+(?=\p{L})").Where(Function(x) x.Trim() <> "")
            Dim rest = part
            Do While rest <> ""
                If TagStart.IsMatch(rest) Then
                    ' the narrator goes on until the sentence ends
                    Dim e = Regex.Match(rest, "[.!;?…:]+[»""]?\s+(?=[«""]?\p{Lu})")
                    If Not e.Success Then put(rest, False) : Exit Do
                    put(rest.Substring(0, e.Index + e.Length), False)
                    rest = rest.Substring(e.Index + e.Length)
                Else
                    Dim t = Tag.Match(rest)
                    If Not t.Success OrElse t.Index = 0 Then put(rest, True) : Exit Do
                    put(rest.Substring(0, t.Index), True)
                    rest = rest.Substring(t.Index).TrimStart(" "c, "—"c, "–"c, "-"c)
                End If
            Loop
        Next
    End Sub

    ''' <summary>«…» is speech when it is a sentence, not when it is a title or a single word.</summary>
    Private Sub Quotes(p As String, put As Action(Of String, Boolean))
        Dim from = 0
        For Each m As Match In Regex.Matches(p, "«([^«»]+)»|\u201C([^\u201C\u201D]+)\u201D")
            Dim inner = m.Groups(1).Value & m.Groups(2).Value, before = p.Substring(0, m.Index).TrimEnd(), after = p.Substring(m.Index + m.Length)
            Dim words = Regex.Matches(inner, "\p{L}+").Count
            Dim talks = before.EndsWith(":"c) OrElse TagStart.IsMatch(after.TrimStart(","c, " "c)) OrElse Regex.IsMatch(inner, "[.!;?…,]\s*$") OrElse (words > 3 AndAlso (before = "" OrElse Regex.IsMatch(before, "[.!;?…]$")))
            If Not talks Then Continue For
            put(p.Substring(from, m.Index - from), False)
            put(inner, True)
            from = m.Index + m.Length
        Next
        put(p.Substring(from).TrimStart(","c, " "c, "."c), False)
    End Sub

    ''' <summary>Long narration in parts of two or three sentences, so that the mood can follow the story.</summary>
    Private Iterator Function Calm(text As String) As IEnumerable(Of String)
        Dim sb As New StringBuilder
        For Each s In Regex.Split(text, "(?<=[.!;?…][»""]?)\s+(?=[«""]?\p{Lu})")
            If sb.Length > 0 AndAlso sb.Length + s.Length > 230 Then Yield sb.ToString() : sb.Clear()
            If sb.Length > 0 Then sb.Append(" "c)
            sb.Append(s)
        Next
        If sb.Length > 0 Then Yield sb.ToString()
    End Function

    ''' <summary>The acts of a chapter for its present text; decisions about lines that did not change are kept.</summary>
    Public Function For_(c As Chapter) As List(Of Act)
        Dim fresh = Split(c.Paragraphs())
        If c.Acts Is Nothing OrElse c.Acts.Count = 0 Then Return fresh
        If fresh.Count = c.Acts.Count AndAlso fresh.Zip(c.Acts).All(Function(p) p.First.Text = p.Second.Text AndAlso p.First.Paragraph = p.Second.Paragraph) Then Return c.Acts
        Dim old = c.Acts.Where(Function(a) a.Done).GroupBy(Function(a) a.Text).ToDictionary(Function(g) g.Key, Function(g) New Queue(Of Act)(g))
        For Each a In fresh
            Dim q As Queue(Of Act) = Nothing
            If old.TryGetValue(a.Text, q) AndAlso q.Count > 0 Then
                Dim o = q.Dequeue()
                a.Who = o.Who : a.Mood = o.Mood : a.Level = o.Level : a.Speech = o.Speech : a.Done = True
            End If
        Next
        Return fresh
    End Function
End Module

Public Module Moods
    Public ReadOnly All As (Id As String, En As String)() = {("ουδέτερο", "neutral"), ("ήρεμο", "calm"), ("χαρά", "joy"), ("λύπη", "sadness"), ("φόβος", "fear"), ("θυμός", "anger"), ("αγωνία", "suspense"), ("τρυφερότητα", "tenderness"), ("έκπληξη", "surprise")}

    Public Function Name(id As String) As String
        Return If(Lang.Greek, id, All.FirstOrDefault(Function(m) m.Id = id).En)
    End Function

    ''' <summary>
    ''' The mood in a few English words, which the voice follows without reading them. "slow pace" matters: without it the voice
    ''' speaks Greek faster than an audiobook should.
    ''' </summary>
    Public Function Manner(a As Act) As Manner
        Dim strong = a.Level >= 4, soft = a.Level = 1, s As String
        Select Case a.Mood
            Case "ήρεμο" : s = If(a.Speech, "calm, gentle, slow pace", "calm storyteller, slow pace")
            Case "χαρά" : s = If(strong, "very happy, excited, slow pace", If(a.Speech, "happy, cheerful, slow pace", "cheerful storyteller, slow pace"))
            Case "λύπη" : s = If(strong AndAlso a.Speech, "crying, very sad, slow pace", If(a.Speech, "sad, slow, quiet voice", "sad storyteller, slow pace"))
            Case "φόβος" : s = If(strong, "terrified, trembling voice", If(a.Speech, "scared, trembling voice", "suspenseful storyteller, slow pace"))
            Case "θυμός" : s = If(strong, "angry, shouting", If(a.Speech, "annoyed, tense, slow pace", "serious storyteller, slow pace"))
            Case "αγωνία" : s = If(a.Speech, "worried, slow pace", "suspenseful storyteller, slow pace")
            Case "τρυφερότητα" : s = If(a.Speech, "tender, gentle, slow pace", "warm storyteller, slow pace")
            Case "έκπληξη" : s = If(a.Speech, "surprised, amazed, slow pace", "surprised storyteller, slow pace")
            Case Else : s = If(a.Speech, "calm, relaxed, slow pace", Plain)
        End Select
        Return New Manner With {.Style = If(soft AndAlso Not s.Contains("quiet"), s & ", soft voice", s), .Guide = 2}
    End Function
    Public Const Plain As String = "calm storyteller, slow pace"

    ''' <summary>Louder or softer than the rest, as a factor.</summary>
    Public Function Loudness(a As Act) As Double
        Return {0.7, 0.88, 1.0, 1.15, 1.3}(Math.Clamp(a.Level, 1, 5) - 1)
    End Function

    ''' <summary>How long the silence after a line is, compared with the usual.</summary>
    Public Function Silence(a As Act) As Double
        Select Case a.Mood
            Case "λύπη" : Return 1.35
            Case "αγωνία", "φόβος" : Return If(a.Speech, 1.0, 1.25)
            Case "θυμός", "έκπληξη" : Return 0.8
        End Select
        Return 1
    End Function
End Module

''' <summary>A language model on this computer reads the story and decides who speaks, and how.</summary>
Public Class Director
    Implements IDisposable

    Private Const PerRound As Integer = 24
    Private ReadOnly _weights As LLamaWeights
    Private ReadOnly _params As ModelParams
    Private Shared _native As Boolean
    Private ReadOnly _shown As IDisposable

    Public Sub New(gpu As GpuInfo)
        Dim cards = 0
        If Not _native AndAlso OperatingSystem.IsWindows() Then
            Dim dir = Path.Combine(Paths.Tools, "llama", If(gpu IsNot Nothing, "gpu", "cpu"))
            If gpu IsNot Nothing Then
                Dim cpuPart = Path.Combine(dir, "ggml-cpu.dll")
                If Not File.Exists(cpuPart) Then File.Copy(Path.Combine(Paths.Tools, "llama", "cpu", "ggml-cpu.dll"), cpuPart)
            End If
            NativeLibraryConfig.All.WithLibrary(Path.Combine(dir, "llama.dll"), Nothing)
        End If
        If Not _native Then NativeLibraryConfig.All.WithLogCallback(Sub(l, m) If l = LLamaLogLevel.Error OrElse m.Contains("offloaded") Then Log.Write("llama: " & m.Trim()))
        _native = True
        If gpu IsNot Nothing Then cards = 99
        Dim file_ = Asset.ById("director").Target()
        ' try with the whole model on the card, then half of it, then without
        For Each layers In If(cards > 0, {99, 20, 0}, {0})
            _params = New ModelParams(file_) With {.ContextSize = 6144UI, .GpuLayerCount = layers, .Threads = Math.Max(1, If(Environment.ProcessorCount > 4, Environment.ProcessorCount \ 2, Environment.ProcessorCount))}
            Try
                _weights = LLamaWeights.LoadFromFile(_params)
                _shown = InUse.Add("Gemma 4 E4B", layers > 0)
                Exit For
            Catch ex As Exception When layers > 0
                Log.Write($"The director did not fit on the graphics card with {layers} layers", ex)
            End Try
        Next
    End Sub

    Private Function Ask(prompt As String, grammar_ As String, max As Integer, line As Action, ct As CancellationToken) As String
        Dim sb As New StringBuilder
        ' always the best word; the grammar looks at a few words first, not at the whole dictionary for every one
        Using pipe As New DefaultSamplingPipeline With {.Temperature = 0, .TopK = 40, .TopP = 1, .MinP = 0, .TypicalP = 1, .RepeatPenalty = 1, .Grammar = New Grammar(grammar_, "root"), .GrammarOptimization = DefaultSamplingPipeline.GrammarOptimizationMode.Extended}
            Dim ex As New StatelessExecutor(_weights, _params), clock = Stopwatch.StartNew(), n = 0
            Dim e = ex.InferAsync("<|turn>user" & vbLf & prompt & "<turn|>" & vbLf & "<|turn>model" & vbLf, New InferenceParams With {.MaxTokens = max, .AntiPrompts = {"<turn|>"}, .SamplingPipeline = pipe}, ct).GetAsyncEnumerator(ct)
            Try
                While e.MoveNextAsync().AsTask().GetAwaiter().GetResult()
                    If n = 0 Then _reading += clock.Elapsed.TotalSeconds : clock.Restart()
                    n += 1
                    sb.Append(e.Current)
                    If e.Current.Contains(vbLf) Then line?.Invoke()
                End While
            Finally
                e.DisposeAsync().AsTask().GetAwaiter().GetResult()
                _writing += clock.Elapsed.TotalSeconds
                _words += n
            End Try
        End Using
        Return sb.ToString()
    End Function

    Private _reading, _writing As Double
    Private _words As Integer

    Public Shared Function Prompt(all As List(Of Act), first As Integer, last As Integer, cast As IEnumerable(Of CastMember)) As String
        Dim sb As New StringBuilder
        sb.Append("Είσαι σκηνοθέτης audiobook. Διάβασε το απόσπασμα από ένα βιβλίο. Τα κομμάτια με [λόγια] τα λέει κάποιος χαρακτήρας· το ← δείχνει ποιος μίλησε, αν το λέει το βιβλίο. Τα υπόλοιπα τα διαβάζει ο αφηγητής." & vbLf & vbLf &
            "Για κάθε αριθμημένο κομμάτι γράψε μία γραμμή." & vbLf &
            "Για [λόγια]: αριθμός|όνομα αυτού που μιλάει|άντρας ή γυναίκα|συναίσθημα της φωνής|ένταση" & vbLf &
            "Για αφήγηση: αριθμός|συναίσθημα της φωνής|ένταση" & vbLf & vbLf &
            "- Αν το ← λέει «εκείνος», «εκείνη», «ο γέρος», σκέψου ποιο από τα πρόσωπα της σκηνής είναι και γράψε το όνομά του." & vbLf &
            "- Όποιος μόνο αναφέρεται μέσα στα λόγια, ή του μιλούν, δεν μιλάει." & vbLf &
            "- Χωρίς ← μιλάει συνήθως ο άλλος συνομιλητής." & vbLf &
            "- Το ίδιο πρόσωπο έχει πάντα το ίδιο σύντομο όνομα." & vbLf &
            "- Ο αφηγητής ζει την ιστορία: σε λυπημένη σκηνή έχει λύπη, σε επικίνδυνη αγωνία. Όταν δεν συμβαίνει τίποτα έντονο, είναι ουδέτερο ή ήρεμο." & vbLf &
            "- Ένταση: 1 ψιθυριστά, 2 ήρεμα, 3 ζωντανά, 4 έντονα, 5 κραυγή." & vbLf & vbLf)
        If cast.Any() Then sb.Append("Χαρακτήρες ως τώρα: " & String.Join(", ", cast.Take(30).Select(Function(c) c.Name)) & vbLf & vbLf)
        If first > 0 Then
            sb.Append("Λίγο πριν:" & vbLf)
            For i = Math.Max(0, first - 5) To first - 1 : sb.Append(If(all(i).Speech, If(all(i).Who = "", "", all(i).Who & ": "), "") & all(i).Text & vbLf) : Next
            sb.Append(vbLf)
        End If
        sb.Append("Κομμάτια:" & vbLf)
        For i = first To last
            sb.Append(i - first + 1).Append(". ").Append(If(all(i).Speech, "[λόγια] ", "")).Append(all(i).Text)
            If all(i).Speech AndAlso i < all.Count - 1 AndAlso Not all(i + 1).Speech AndAlso all(i + 1).Paragraph = all(i).Paragraph Then sb.Append(" ← ").Append(all(i + 1).Text.Substring(0, Math.Min(80, all(i + 1).Text.Length)))
            sb.Append(vbLf)
        Next
        Return sb.ToString()
    End Function

    Public Shared Function GrammarOf(all As List(Of Act), first As Integer, last As Integer) As String
        Dim lines = Enumerable.Range(first, last - first + 1).Select(Function(i) """" & (i - first + 1) & "|"" " & If(all(i).Speech, "name ""|"" sex ""|"" ", "") & "mood ""|"" [1-5] ""\n""")
        Return "root ::= " & String.Join(" ", lines) & vbLf & "name ::= [Α-ΩΆ-ΏA-Z] [Α-Ωα-ωΆ-ώA-Za-z. -]{1,28}" & vbLf & "sex ::= ""άντρας"" | ""γυναίκα""" & vbLf & "mood ::= " & String.Join(" | ", Moods.All.Select(Function(m) """" & m.Id & """")) & vbLf
    End Function

    ''' <summary>Decides about every act that has no decision yet.</summary>
    Public Sub Direct(chapters As IList(Of List(Of Act)), cast As List(Of CastMember), narrator As String, report As Action(Of Double), ct As CancellationToken)
        Dim clock = Stopwatch.StartNew()
        Dim total = chapters.Sum(Function(c) c.Where(Function(a) Not a.Done).Count()), done = 0
        For Each acts In chapters
            Dim i = 0
            While i < acts.Count
                If acts(i).Done Then i += 1 : Continue While
                Dim z = i
                While z + 1 < acts.Count AndAlso z - i + 1 < PerRound AndAlso Not acts(z + 1).Done : z += 1 : End While
                ' don't stop between a line and who said it
                If z + 1 < acts.Count AndAlso acts(z).Speech AndAlso Not acts(z + 1).Speech AndAlso z > i Then z -= 1
                Dim lines = 0, before = done
                Dim answer = Ask(Prompt(acts, i, z, cast), GrammarOf(acts, i, z), (z - i + 1) * 40, Sub()
                                                                                                        lines += 1
                                                                                                        report?.Invoke((before + lines) / CDbl(Math.Max(1, total)))
                                                                                                    End Sub, ct)
                Apply(answer, acts, i, z, cast)
                done += z - i + 1
                i = z + 1
            End While
        Next
        If done > 0 Then Log.Write($"The director went through {done} lines in {clock.Elapsed.TotalSeconds:0} s: reading {_reading:0} s, answering {_writing:0} s for {_words} words")
        GiveVoices(cast, narrator)
    End Sub

    Public Shared Sub Apply(answer As String, acts As List(Of Act), first As Integer, last As Integer, cast As List(Of CastMember))
        For Each l In answer.Split(vbLf(0))
            Dim f = l.Trim().Split("|"c), n As Integer
            If f.Length < 3 OrElse Not Integer.TryParse(f(0), n) OrElse n < 1 OrElse first + n - 1 > last Then Continue For
            Dim a = acts(first + n - 1), level As Integer
            If Moods.All.Any(Function(m) m.Id = f(f.Length - 2)) Then a.Mood = f(f.Length - 2)
            If Integer.TryParse(f(f.Length - 1), level) Then a.Level = Math.Clamp(level, 1, 5)
            If a.Speech AndAlso f.Length = 5 Then a.Who = Settle(f(1), If(f(2) = "γυναίκα", "f", "m"), acts, first + n - 1, cast)
        Next
        For i = first To last
            ' "Έλα, είπε. Σε περιμένω.": both halves belong to the same person
            If acts(i).Speech Then
                For k = i - 1 To Math.Max(0, i - 3) Step -1
                    If acts(k).Speech AndAlso acts(k).Who <> "" AndAlso acts(k).Paragraph = acts(i).Paragraph Then acts(i).Who = acts(k).Who : Exit For
                Next
            End If
            acts(i).Done = True
        Next
    End Sub

    ''' <summary>One name for one person. "Εκείνος" and "Άγνωστη" become the person of that sex who was there last.</summary>
    Private Shared Function Settle(name As String, sex As String, acts As List(Of Act), at As Integer, cast As List(Of CastMember)) As String
        Dim n = Regex.Replace(name.Trim(" "c, "."c, "-"c), "^(?:ο|η|το|Ο|Η|Το|ένας|Ένας|μια|Μια|μία|Μία|The|the)\s+", "")
        If n.Length > 0 Then n = Char.ToUpper(n(0)) & n.Substring(1)
        ' "είπε στον Στάθη": the name of a man never ends in η, and "Νίκο" is Νίκος when the story says so
        If sex = "m" AndAlso Regex.IsMatch(n, "^[Α-ΩΆ-Ώ][α-ωά-ώ]+[ηή]$") Then
            n &= "ς"
        ElseIf sex = "m" AndAlso Regex.IsMatch(n, "^[Α-ΩΆ-Ώ][α-ωά-ώ]+[αάοό]$") AndAlso acts.Any(Function(a) Regex.IsMatch(a.Text, "\b" & n & "ς\b")) Then
            n &= "ς"
        End If
        Dim key = Function(s As String) Numbers.StripAccents(s).ToUpperInvariant()
        If n = "" OrElse Regex.IsMatch(key(n), "^(ΑΓΝΩΣΤ|ΕΚΕΙΝ|ΑΥΤΟΣ|ΑΥΤΗ|ΧΑΡΑΚΤΗΡΑΣ|ΟΜΙΛΗΤ|ΣΥΝΟΜΙΛΗΤ|ΑΦΗΓΗΤ|ΚΑΠΟΙ|UNKNOWN|HE$|SHE$|NARRATOR)") Then
            For i = at - 1 To Math.Max(0, at - 40) Step -1
                Dim w = acts(i).Who
                If w <> "" AndAlso cast.Any(Function(c) c.Name = w AndAlso c.Sex = sex) Then Return w
            Next
            n = If(sex = "f", "Γυναίκα", "Άντρας")
        End If
        Dim same = cast.FirstOrDefault(Function(c) key(c.Name) = key(n))
        ' "Κατερίνα Παππά" and "Κατερίνα"
        If same Is Nothing Then same = cast.FirstOrDefault(Function(c) c.Sex = sex AndAlso (key(c.Name).StartsWith(key(n) & " ") OrElse key(n).StartsWith(key(c.Name) & " ")))
        If same Is Nothing Then
            same = New CastMember With {.Name = n, .Sex = sex}
            cast.Add(same)
        End If
        Return same.Name
    End Function

    ''' <summary>Every new character gets a voice that the narrator, and if possible nobody else, has.</summary>
    Public Shared Sub GiveVoices(cast As List(Of CastMember), narrator As String)
        For Each c In cast.Where(Function(x) x.Voice = "")
            Dim pool = Voice.Ids.Where(Function(v) v(0) = If(c.Sex = "f", "F"c, "M"c) AndAlso v <> narrator).ToList()
            c.Voice = pool.OrderBy(Function(v) cast.Where(Function(x) x.Voice = v).Count()).First()
        Next
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        _shown?.Dispose()
        _weights?.Dispose()
    End Sub
End Class
