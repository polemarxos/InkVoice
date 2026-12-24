Imports System.Text
Imports System.Text.RegularExpressions

''' <summary>
''' Turns written Greek into Greek that a voice reads correctly: old accents, capitals without accents, numbers, dates,
''' abbreviations, and Latin letters that text recognition puts inside Greek words.
''' </summary>
Public Class Greek
    Private Const L As String = "[Α-Ωα-ωΆΈΉΊΌΎΏΪΫάέήίόύώϊϋΐΰς]"
    Private Const NotL As String = "(?![Α-Ωα-ωΆΈΉΊΌΎΏΪΫάέήίόύώϊϋΐΰςa-zA-Z])"
    Private Const NotBefore As String = "(?<![Α-Ωα-ωΆΈΉΊΌΎΏΪΫάέήίόύώϊϋΐΰςa-zA-Z])"

    Public Shared Function IsGreek(c As Char) As Boolean
        Return (c >= ChrW(&H370) AndAlso c <= ChrW(&H3FF) AndAlso Char.IsLetter(c)) OrElse (c >= ChrW(&H1F00) AndAlso c <= ChrW(&H1FFF) AndAlso Char.IsLetter(c))
    End Function

    ' ---------- letters ----------

    Private Const LatinLike As String = "ABEZHIKMNOPTYXovuiaptkxvyÁÉÍÓÚáéíóúµ"
    Private Const GreekLike As String = "ΑΒΕΖΗΙΚΜΝΟΡΤΥΧονυιαρτκχνγΆΈΊΌΎάέίόύμ"

    ''' <summary>Old (polytonic) spelling to one accent; also joins loose accents to their letter.</summary>
    Public Shared Function Monotonic(text As String) As String
        text = text.Replace(ChrW(&H37E), ";"c).Replace(ChrW(&H387), "·"c).Replace(ChrW(&HAD), "").Replace(ChrW(&HB5), "μ"c)
        If Not text.Any(Function(c) (c >= ChrW(&H1F00) AndAlso c <= ChrW(&H1FFF)) OrElse (c >= ChrW(&H300) AndAlso c <= ChrW(&H36F))) Then Return text
        ' free-standing breathings and koronis are apostrophes in old texts
        text = Regex.Replace(text, "[\u1FBD\u1FBF\u1FFE]", "’")
        Dim sb As New StringBuilder
        For Each c In text.Normalize(NormalizationForm.FormD)
            Select Case AscW(c)
                Case &H313, &H314, &H345, &H306, &H304 ' breathings, iota below, length marks
                Case &H300, &H342 : sb.Append(ChrW(&H301))
                Case Else : sb.Append(c)
            End Select
        Next
        Dim r = sb.ToString().Normalize(NormalizationForm.FormC)
        ' one-syllable words carry no accent today, apart from these
        Return Regex.Replace(r, NotBefore & L & "+" & NotL, Function(m)
                                                                Dim w = m.Value
                                                                If CountSyllables(w) > 1 Then Return OneAccent(w)
                                                                If {"ή", "πού", "πώς"}.Contains(w.ToLowerInvariant()) Then Return w
                                                                Return Unaccent(w)
                                                            End Function)
    End Function

    ''' <summary>Removes the accent but keeps the dialytika.</summary>
    Public Shared Function Unaccent(w As String) As String
        Return w.Normalize(NormalizationForm.FormD).Replace(ChrW(&H301), "").Normalize(NormalizationForm.FormC)
    End Function

    ''' <summary>"ἄνθρωπός" has two accents only in front of a small word; both are kept, nothing else changes.</summary>
    Private Shared Function OneAccent(w As String) As String
        Return w
    End Function

    Public Shared Function CountSyllables(word As String) As Integer
        Dim w = word.ToLowerInvariant(), n = 0, i = 0
        While i < w.Length
            If "αεηιουωάέήίόύώϊϋΐΰ".Contains(w(i)) Then
                n += 1
                If i + 1 < w.Length AndAlso {"αι", "ει", "οι", "υι", "ου", "αυ", "ευ", "αί", "εί", "οί", "ού", "αύ", "εύ", "υί", "ηυ", "ηύ"}.Contains(w.Substring(i, 2)) Then i += 1
            End If
            i += 1
        End While
        Return n
    End Function

    ''' <summary>Latin letters inside Greek words (and the other way round), a common mistake of text recognition.</summary>
    Public Shared Function FixMixed(text As String) As String
        text = Regex.Replace(text, "[\p{L}]+", Function(m)
                                                   Dim w = m.Value
                                                   Dim g = w.Count(Function(c) IsGreek(c)), lat = w.Length - g
                                                   If g = 0 OrElse lat = 0 Then Return w
                                                   If w.All(Function(c) IsGreek(c) OrElse LatinLike.Contains(c)) Then
                                                       ' a word whose Greek letters all look Latin, and that is mostly Latin, is Latin
                                                       If lat <= g OrElse w.Any(Function(c) IsGreek(c) AndAlso Not GreekLike.Contains(c)) Then Return ToGreek(w)
                                                   End If
                                                   If lat > g AndAlso w.All(Function(c) Not IsGreek(c) OrElse GreekLike.Contains(c)) Then Return New String(w.Select(Function(c) If(IsGreek(c), LatinLike(GreekLike.IndexOf(c)), c)).ToArray())
                                                   Return w
                                               End Function)
        ' small words in capitals that came out entirely in Latin letters
        For round = 1 To 2
            text = Regex.Replace(text, "(?<=[Α-ώ][,.]? )(KAI|TO|TA|TON|THN|TOY|NA|H|O|OI|MIA|ENA|TI|o|ot)(?![\p{L}\d])|(?<![\p{L}\d'’.])(KAI|TO|TA|TON|THN|TOY|H|O|OI|MIA|ENA|o|ot)(?= [Α-ώ])", Function(m) ToGreek(m.Value))
        Next
        Return text
    End Function

    Private Shared Function ToGreek(w As String) As String
        Return New String(w.Select(Function(c) If(LatinLike.Contains(c), GreekLike(LatinLike.IndexOf(c)), c)).ToArray())
    End Function

    ' what text recognition takes a Greek letter for
    Private Shared ReadOnly Looks As New Dictionary(Of Char, String) From {
        {"a"c, "α"}, {"b"c, "β"}, {"c"c, "ςσε"}, {"d"c, "δα"}, {"e"c, "ε"}, {"g"c, "ς"}, {"h"c, "η"}, {"i"c, "ι"}, {"k"c, "κ"}, {"l"c, "ι"}, {"m"c, "μ"}, {"n"c, "ηπν"}, {"o"c, "οσ"}, {"p"c, "ρ"}, {"q"c, "φ"},
        {"r"c, "τγ"}, {"s"c, "ςε"}, {"t"c, "τι"}, {"u"c, "υμι"}, {"v"c, "ν"}, {"w"c, "ω"}, {"x"c, "χκ"}, {"y"c, "γυ"}, {"z"c, "ζ"}}
    Private Shared ReadOnly Alike As New HashSet(Of String) From {"υι", "ιυ", "χκ", "κχ", "νυ", "υν", "οσ", "σο", "εσ", "σε"}
    Private Shared ReadOnly Frequent As New HashSet(Of String)(("και είναι ήταν αυτό αυτός αυτή αυτά από γιατί όμως όταν έτσι κάτι τίποτα πάνω κάτω μέσα τώρα ποτέ πάντα μόνο ακόμα δεν τον την της του στο στη στην στον στις στους μου σου μας σας τους είπε είπα εγώ εσύ ναι που πως έχει είχε εδώ εκεί").Split(" "c))
    Private Shared ReadOnly RealShort As New HashSet(Of String)("ok tv pc cd dj ai it uk us eu id wc gp hp dr mr st".Split(" "c))
    Private ReadOnly _known As New Dictionary(Of String, Integer)
    Private ReadOnly _byLength As New Dictionary(Of Integer, List(Of String))

    ''' <summary>The book comes from text recognition: its own words help to repair the misread ones.</summary>
    Public Property Scanned As Boolean

    Private Sub Learn(book As IEnumerable(Of String))
        For Each part In book
            For Each m As Match In Regex.Matches(Monotonic(part), "(?<![\p{L}])" & L & "{2,}(?![\p{L}])")
                Dim w = Lower(m.Value), n = 0
                _known.TryGetValue(w, n)
                _known(w) = n + 1
            Next
        Next
        For Each w In Frequent.Concat(Common).Concat(Small).Where(Function(x) x.Length > 1).Distinct() : _known(w) = If(_known.ContainsKey(w), _known(w), 0) + 3 : Next
        For Each g In _known.Where(Function(p) p.Value >= 3).GroupBy(Function(p) p.Key.Length) : _byLength(g.Key) = g.OrderByDescending(Function(p) p.Value).Select(Function(p) p.Key).ToList() : Next
    End Sub

    ''' <summary>"Htav" to "ήταν": the most frequent word of the book that looks like this one.</summary>
    Private Function LooksLike(w As String) As String
        Dim t = w.ToLowerInvariant().Normalize(NormalizationForm.FormD).Where(Function(c) Char.IsLetter(c)).ToArray(), all As List(Of String) = Nothing
        If t.Length = 2 AndAlso {"xa", "κa", "ka", "xα", "kα"}.Contains(New String(t)) Then Return "και"
        If t.Length = 2 AndAlso New String(t) = "na" Then Return If(Char.IsUpper(w(0)), "ναι", "να")
        If w.Contains("L"c) Then Return Nothing
        If t.Length < 2 OrElse Not _byLength.TryGetValue(t.Length, all) Then Return Nothing
        Return all.FirstOrDefault(Function(x)
                                      Dim plain = Unaccent(x), set_ As String = Nothing
                                      If plain.Length <> t.Length Then Return False
                                      For i = 0 To t.Length - 1
                                          If plain(i) = t(i) Then Continue For
                                          If Not Looks.TryGetValue(t(i), set_) OrElse Not set_.Contains(plain(i)) Then Return False
                                      Next
                                      Return True
                                  End Function)
    End Function

    Private Shared Function LikeCase(w As String, model As String) As String
        Return If(Char.IsUpper(model(0)), Char.ToUpperInvariant(w(0)) & w.Substring(1), w)
    End Function

    ''' <summary>Words that text recognition got wrong. Foreign words and names stay as they are.</summary>
    Private Function Repair(text As String) As String
        Dim words = Regex.Matches(text, "\p{L}+").ToList(), sb As New StringBuilder, at = 0
        Dim latin = Function(i As Integer) i >= 0 AndAlso i < words.Count AndAlso Not words(i).Value.Any(Function(c) IsGreek(c))
        For i = 0 To words.Count - 1
            Dim m = words(i), w = m.Value, r = w
            If w.Any(Function(c) Not IsGreek(c)) Then
                Dim hit = LooksLike(w)
                Dim before = latin(i) AndAlso latin(i - 1) AndAlso LooksLike(words(i - 1).Value) Is Nothing, after = latin(i) AndAlso latin(i + 1) AndAlso LooksLike(words(i + 1).Value) Is Nothing
                If hit IsNot Nothing AndAlso Not before AndAlso Not after Then
                    r = LikeCase(hit, w)
                ElseIf hit Is Nothing AndAlso latin(i) AndAlso w.Length = 2 AndAlso Not before AndAlso Not after AndAlso Not RealShort.Contains(w.ToLowerInvariant()) Then
                    r = "" ' a speck or a piece of a picture
                End If
            Else
                Dim low = Lower(w), n = 0
                _known.TryGetValue(low, n)
                If w.Length > 2 AndAlso n <= 2 AndAlso Not w.Skip(1).Any(Function(c) Char.IsUpper(c)) Then
                    Dim plain = Unaccent(low)
                    Dim hit = Frequent.FirstOrDefault(Function(f)
                                                          If f.Length <> plain.Length Then Return False
                                                          Dim p = Unaccent(f), wrong = 0
                                                          For k = 0 To p.Length - 1
                                                              If p(k) = plain(k) Then Continue For
                                                              wrong += If(Alike.Contains(plain(k) & p(k)), 1, 9)
                                                          Next
                                                          Return wrong = 1
                                                      End Function)
                    If hit IsNot Nothing Then r = LikeCase(hit, w)
                End If
            End If
            sb.Append(text, at, m.Index - at).Append(r)
            at = m.Index + m.Length
        Next
        Return sb.Append(text, at, text.Length - at).ToString()
    End Function

    ''' <summary>Lower case with the final sigma in its place.</summary>
    Public Shared Function Lower(w As String) As String
        Dim t = w.ToLowerInvariant()
        Return Regex.Replace(t, "σ(?![ά-ώΐ])", "ς")
    End Function

    ' ---------- capitals ----------

    Private ReadOnly _accents As New Dictionary(Of String, String)
    Private Shared ReadOnly Common As String() = ("κεφάλαιο μέρος πρώτο πρώτος πρώτη δεύτερο δεύτερος δεύτερη τρίτο τρίτος τρίτη τέταρτο τέταρτος τέταρτη πέμπτο πέμπτος πέμπτη έκτο έκτος έκτη έβδομο έβδομος έβδομη όγδοο όγδοος όγδοη ένατο ένατος ένατη δέκατο δέκατος δέκατη " &
        "ενδέκατο δωδέκατο εικοστό τριακοστό πρόλογος επίλογος εισαγωγή περιεχόμενα βιβλίο τόμος πράξη σκηνή παράρτημα σημείωμα σημειώσεις ευχαριστίες αφιέρωση βιβλιογραφία συγγραφέας μετάφραση εκδόσεις έκδοση επιμέλεια τίτλος πρωτότυπου " &
        "ένα δύο τρία τέσσερα πέντε έξι επτά εφτά οκτώ οχτώ εννέα εννιά δέκα έντεκα δώδεκα δεκατρία είκοσι τριάντα σαράντα πενήντα εκατό τέλος αρχή ημέρα νύχτα ημερολόγιο γράμμα ιστορία ιστορίες διήγημα διηγήματα μυθιστόρημα ποίηση ποιήματα θέατρο " &
        "ελλάδα αθήνα θεσσαλονίκη κόσμος άνθρωπος άνθρωποι γυναίκα άντρας παιδί παιδιά θάλασσα ζωή θάνατος αγάπη έρωτας πόλεμος ειρήνη θεός ουρανός πόλη σπίτι δρόμος ταξίδι επιστροφή χρόνος χρόνια φωτιά νερό φως σκοτάδι ήλιος φεγγάρι " &
        "αυτό αυτός αυτή αυτά όλα όλοι όχι ναι πάντα ποτέ τώρα μετά πριν εδώ εκεί είναι ήταν έχει είχε κύριος κυρία άγιος αγία μεγάλος μεγάλη μεγάλο μικρός μικρή μικρό νέος νέα νέο παλιός άλλος άλλη άλλο " &
        "ιανουάριος φεβρουάριος μάρτιος απρίλιος μάιος ιούνιος ιούλιος αύγουστος σεπτέμβριος οκτώβριος νοέμβριος δεκέμβριος ιανουαρίου φεβρουαρίου μαρτίου απριλίου μαΐου ιουνίου ιουλίου αυγούστου σεπτεμβρίου οκτωβρίου νοεμβρίου δεκεμβρίου " &
        "δευτέρα τετάρτη παρασκευή σάββατο κυριακή πώς από στον στην στις στους κατά παρά χωρίς μέχρι γιατί όπως όταν ούτε αλλά").Split(" "c)
    Private Shared ReadOnly Small As New HashSet(Of String)("ο η οι το τα του της των τον την τους τις και κι να θα δεν δε μη μην σε με για προς ως σαν μα που πως αν γεια μου σου μας σας ναι τι στο στη στα στου ποιος ποια ποιο ποιοι μια δυο πια γη φως νους ήδη εν εκ".Split(" "c))
    Private Shared ReadOnly Acronyms As New Dictionary(Of String, String) From {
        {"ΔΕΗ", "δεή"}, {"ΟΤΕ", "οτέ"}, {"ΗΠΑ", "ήπα"}, {"ΕΕ", "Ευρωπαϊκή Ένωση"}, {"ΑΕΚ", "άεκ"}, {"ΠΑΟΚ", "πάοκ"}, {"ΕΛΑΣ", "ελάς"}, {"ΕΑΜ", "εάμ"}, {"ΝΑΤΟ", "νάτο"}, {"ΟΗΕ", "οηέ"}, {"ΕΡΤ", "έρτ"}, {"ΕΣΥ", "εσύ"},
        {"ΕΣΣΔ", "Σοβιετική Ένωση"}, {"ΑΦΜ", "αφιμί"}, {"ΚΚΕ", "κουκουέ"}, {"ΠΑΣΟΚ", "πασόκ"}, {"ΝΔ", "νέα δημοκρατία"}, {"ΤΕΙ", "τέι"}, {"ΑΕΙ", "άει"}, {"ΙΚΑ", "ίκα"}, {"ΕΟΚ", "εόκ"}, {"ΑΕ", "άλφα έψιλον"}, {"ΕΠΕ", "επέ"}, {"ΦΠΑ", "φιπιά"}, {"ΚΤΕΛ", "κτελ"}, {"ΟΣΕ", "οσέ"}, {"ΕΛΤΑ", "ελτά"}, {"ΑΤΜ", "έι τι εμ"}, {"ΜΜΕ", "μέσα ενημέρωσης"}}
    Private Shared ReadOnly LetterNames As String() = "άλφα βήτα γάμα δέλτα έψιλον ζήτα ήτα θήτα γιώτα κάπα λάμδα μι νι ξι όμικρον πι ρο σίγμα ταυ ύψιλον φι χι ψι ωμέγα".Split(" "c)

    Private Shared Function LetterName(c As Char) As String
        Dim i = "ΑΒΓΔΕΖΗΘΙΚΛΜΝΞΟΠΡΣΤΥΦΧΨΩ".IndexOf(Unaccent(c.ToString()).ToUpperInvariant()(0))
        Return If(i < 0, c.ToString(), LetterNames(i))
    End Function

    ''' <param name="book">The whole book: its own words teach where the accents of words in capitals go.</param>
    ''' <param name="scanned_">The text comes from text recognition.</param>
    Public Sub New(Optional book As IEnumerable(Of String) = Nothing, Optional scanned_ As Boolean = False)
        For Each w In Common : _accents(Unaccent(w)) = w : Next
        If book Is Nothing Then Return
        Scanned = scanned_
        If scanned_ Then Learn(book)
        Dim count As New Dictionary(Of String, Integer)
        For Each part In book
            For Each m As Match In Regex.Matches(Monotonic(part), NotBefore & L & "{2,}" & NotL)
                If m.Value.Skip(1).Any(Function(c) Char.IsUpper(c)) Then Continue For
                Dim w = Lower(m.Value)
                If Unaccent(w) = w Then Continue For
                Dim n = 0
                count.TryGetValue(w, n)
                count(w) = n + 1
            Next
        Next
        For Each pair In count.OrderBy(Function(p) p.Value) : _accents(Unaccent(pair.Key)) = pair.Key : Next
    End Sub

    ''' <summary>Finds the accent of a word written without one.</summary>
    Public Function Accent(word As String) As String
        Dim w = Lower(word)
        If Unaccent(w) <> w OrElse Small.Contains(w) OrElse CountSyllables(w) < 2 Then Return w
        Dim hit As String = Nothing
        If _accents.TryGetValue(w, hit) Then Return hit
        ' unknown word: the last syllable but one is right most often
        Dim marks = Regex.Matches(w, "αι|ει|οι|υι|ου|αυ|ευ|[αεηιουωϊϋ]")
        If marks.Count < 2 Then Return w
        Dim at = marks(marks.Count - 2)
        Dim pos = at.Index + at.Length - 1
        Dim c = w(pos)
        Dim i = "αεηιουωϊϋ".IndexOf(c)
        Return w.Substring(0, pos) & "άέήίόύώΐΰ"(i) & w.Substring(pos + 1)
    End Function

    Private Function Capitals(text As String) As String
        Dim letters = text.Where(Function(c) Char.IsLetter(c)).ToList()
        Dim shouting = letters.Count > 0 AndAlso letters.Where(Function(c) Char.IsUpper(c)).Count() > letters.Count * 0.7
        Return Regex.Replace(text, NotBefore & "[Α-ΩΆΈΉΊΌΎΏΪΫ]{2,}" & NotL, Function(m)
                                                                                   Dim w = Unaccent(m.Value), hit As String = Nothing
                                                                                   Dim low = Lower(w)
                                                                                   If w <> m.Value Then Return Lower(m.Value)
                                                                                   If Acronyms.TryGetValue(w, hit) Then Return hit
                                                                                   If Small.Contains(low) OrElse _accents.ContainsKey(low) Then Return Accent(w)
                                                                                   If w.Length <= 5 AndAlso (CountSyllables(w) = 0 OrElse (Not shouting AndAlso Regex.IsMatch(w, "[ΒΓΔΖΘΚΛΜΝΞΠΡΣΤΦΧΨ]{3}|^[ΒΓΔΖΘΚΛΜΝΞΠΡΣΤΦΧΨ]{2}[ΑΕΗΙΟΥΩ]$")) AndAlso Not {"ΒΡΕ", "ΠΡΟ", "ΤΡΙΑ"}.Contains(w)) Then Return String.Join(" ", w.Select(Function(c) LetterName(c)))
                                                                                   Return Accent(w)
                                                                               End Function)
    End Function

    ' ---------- abbreviations ----------

    Private Shared ReadOnly Short_ As (Pattern As String, Text As String)() = {
        ("π\.\s?χ\.", "παραδείγματος χάρη"), ("λ\.\s?χ\.", "λόγου χάρη"), ("κ\.\s?λ\.?\s?π\.", "και λοιπά"), ("κ\.?τ\.?λ\.", "και τα λοιπά"), ("κ\.\s?ά\.", "και άλλα"), ("κ\.\s?α\.", "και άλλα"), ("κ\.\s?ο\.\s?κ\.", "και ούτω καθεξής"),
        ("δηλ\.", "δηλαδή"), ("βλ\.", "βλέπε"), ("πρβλ\.", "παράβαλε"), ("σελ\.", "σελίδα"), ("σσ\.", "σελίδες"), ("κεφ\.", "κεφάλαιο"), ("αρ\.", "αριθμός"), ("αριθ\.", "αριθμός"), ("τηλ\.", "τηλέφωνο"), ("εκδ\.", "εκδόσεις"), ("μτφρ?\.", "μετάφραση"),
        ("ό\.\s?π\.", "όπου παραπάνω"), ("ο\.\s?π\.", "όπου παραπάνω"), ("υποσημ\.", "υποσημείωση"), ("σημ\.", "σημείωση"), ("εικ\.", "εικόνα"), ("τ\.\s?μ\.", "τετραγωνικά μέτρα"), ("χλμ\.", "χιλιόμετρα"), ("χιλ\.", "χιλιάδες"), ("εκατ\.", "εκατομμύρια"), ("δισ\.", "δισεκατομμύρια"),
        ("κ\.\s?εκ\.", "κυβικά εκατοστά"), ("εκ\.", "εκατοστά"), ("χγρ\.", "χιλιόγραμμα"), ("γρ\.", "γραμμάρια"), ("μ\.\s?Χ\.", "μετά Χριστόν"), ("π\.\s?Χ\.", "προ Χριστού"), ("μ\.\s?μ\.", "το απόγευμα"), ("π\.\s?μ\.", "το πρωί"),
        ("Αγ\.", "Αγία"), ("Δρ\.?", "Δόκτωρ"), ("δρ\.", "δόκτωρ"), ("λεωφ\.", "λεωφόρος"), ("Λεωφ\.", "Λεωφόρος"), ("αι\.", "αιώνας"), ("π\.δ\.", "προεδρικό διάταγμα"), ("ΥΓ\.?", "Υστερόγραφο"), ("Υ\.\s?Γ\.", "Υστερόγραφο"), ("Η\.\s?Π\.\s?Α\.", "ήπα"), ("Α\.\s?Ε\.", "άλφα έψιλον")}
    ' these can end a sentence: keep the full stop when a capital follows
    Private Shared ReadOnly CanEnd As New HashSet(Of String) From {"και λοιπά", "και τα λοιπά", "και άλλα", "και ούτω καθεξής", "προ Χριστού", "μετά Χριστόν", "το απόγευμα", "το πρωί", "τετραγωνικά μέτρα", "χιλιόμετρα", "εκατοστά", "γραμμάρια", "χιλιόγραμμα", "ήπα", "αιώνας"}
    Private Shared ReadOnly ShortRegex As (Rx As Regex, Text As String)() = Short_.Select(Function(p) (New Regex(NotBefore & p.Pattern & NotL, RegexOptions.CultureInvariant), p.Text)).ToArray()

    Private Shared Function Abbreviations(t As String) As String
        t = Regex.Replace(t, NotBefore & "κ\.\s?κ\.", Function(m) If(Regex.IsMatch(t.Substring(0, m.Index), "τους\s*$"), "κυρίους", "κύριοι"))
        For Each a In ShortRegex
            Dim word = a.Text
            t = a.Rx.Replace(t, Function(m)
                                    Dim rest = t.Substring(m.Index + m.Length)
                                    Dim ends = m.Value.EndsWith("."c) AndAlso CanEnd.Contains(word) AndAlso (rest.Trim() = "" OrElse Regex.IsMatch(rest, "^[»"")]*\s+[«""(—–-]*\s*[Α-ΩΆΈΉΊΌΎΏ]"))
                                    Dim w = word
                                    If w = "αιώνας" Then
                                        Dim before = t.Substring(0, m.Index)
                                        If Regex.IsMatch(before, "(ου|ού)\s*$") Then w = "αιώνα" Else If Regex.IsMatch(before, "\d[οό]\s*$|ων\s*$|ών\s*$") Then w = "αιώνα"
                                    ElseIf w = "Αγία" Then
                                        Dim name = Regex.Match(rest, "^\s*(" & L & "+)").Groups(1).Value
                                        If Regex.IsMatch(name, "(ος|ός|ης|ής|ας|άς)$") AndAlso Not Regex.IsMatch(t.Substring(0, m.Index), "(της|Της)\s*$") Then w = "Άγιος"
                                        If Regex.IsMatch(name, "(ου|ού)$") Then w = "Αγίου"
                                        If Regex.IsMatch(name, "(ο|ό)$") Then w = "Άγιο"
                                        If Regex.IsMatch(t.Substring(0, m.Index), "(της|Της)\s*$") Then w = "Αγίας"
                                    End If
                                    Dim gap = If(rest <> "" AndAlso Char.IsLetterOrDigit(rest(0)), " ", "")
                                    Return w & If(ends, ".", "") & gap
                                End Function)
        Next
        ' κ. = κύριος or κυρία: the article in front decides, otherwise the name
        t = Regex.Replace(t, "(?:" & NotBefore & "(ο|η|τον|την|του|της|στον|στην|Ο|Η|Τον|Την|Του|Της|Στον|Στην)\s+)?" & NotBefore & "(κ|Κ)\.\s?(?=([Α-ΩΆΈΉΊΌΎΏ]" & L & "+))",
                          Function(m)
                              Dim art = m.Groups(1).Value, name = m.Groups(3).Value, w As String
                              Select Case art.ToLowerInvariant()
                                  Case "ο" : w = "κύριος"
                                  Case "τον", "στον" : w = "κύριο"
                                  Case "του" : w = "κυρίου"
                                  Case "η", "την", "στην" : w = "κυρία"
                                  Case "της" : w = "κυρίας"
                                  Case Else
                                      If m.Groups(2).Value = "Κ" Then Return m.Value ' an initial
                                      w = If(Regex.IsMatch(name, "(ος|ός|ης|ής|ας|άς)$"), "κύριος", If(Regex.IsMatch(name, "(ου|ού|η|ή|α|ά)$"), "κυρία", "κύριε"))
                              End Select
                              Return If(art = "", "", art & " ") & w & " "
                          End Function)
        Return t
    End Function

    ' ---------- numbers ----------

    Private Shared ReadOnly MascEs As New HashSet(Of String)("άντρες άνδρες μήνες αγώνες αιώνες πίνακες κανόνες χειμώνες μαθητές φοιτητές στρατιώτες επιβάτες πολίτες παίκτες παίχτες εργάτες πελάτες ναύτες πατέρες γείτονες ήρωες επισκέπτες επιστήμονες γίγαντες μάρτυρες δικαστές καθηγητές εραστές ληστές ποιητές αθλητές κατοίκους τόνοι πόντοι".Split(" "c))
    Private Shared ReadOnly Function_ As New HashSet(Of String)("οι ο η το τα του της των τον την τους τις και κι να θα δεν δε σε με για από στο στη στην στον στα στις στους όταν όπου που πως ως μα αλλά ή είναι ήταν μου σου μας σας".Split(" "c))
    Private Const Months As String = "Ιανουαρίου|Φεβρουαρίου|Μαρτίου|Απριλίου|Μαΐου|Μαίου|Μάη|Ιουνίου|Ιουλίου|Αυγούστου|Σεπτεμβρίου|Οκτωβρίου|Νοεμβρίου|Δεκεμβρίου|Γενάρη|Φλεβάρη|Μάρτη|Απρίλη|Ιούνη|Ιούλη|Αύγουστου|Σεπτέμβρη|Οκτώβρη|Νοέμβρη|Δεκέμβρη"
    Private Shared ReadOnly MonthNames As String() = {"", "Ιανουαρίου", "Φεβρουαρίου", "Μαρτίου", "Απριλίου", "Μαΐου", "Ιουνίου", "Ιουλίου", "Αυγούστου", "Σεπτεμβρίου", "Οκτωβρίου", "Νοεμβρίου", "Δεκεμβρίου"}

    Private Shared Sub Agree(prev As String, nxt As String, n As Long, ByRef g As Gender, ByRef f As Inflection)
        g = Gender.Neuter : f = Inflection.Nominative
        prev = Lower(prev) : nxt = Lower(nxt)
        If nxt = "" OrElse Function_.Contains(nxt) Then
            If prev = "στις" OrElse prev = "τις" Then g = Gender.Feminine
            If prev = "τους" OrElse prev = "στους" Then g = Gender.Masculine : f = Inflection.Accusative
            Return
        End If
        Dim acc = {"τους", "στους", "τον", "στον", "για", "με", "σε", "από", "έχει", "είχε", "έχω", "είχαν"}.Contains(prev)
        If n Mod 10 = 1 AndAlso n Mod 100 <> 11 AndAlso n < 10 Then
            If Regex.IsMatch(nxt, "(μα|ο|ό|ι|ί|ος)$") AndAlso Not Regex.IsMatch(nxt, "(χρόνο|τόνο|πόντο|άνθρωπο|φίλο|όροφο|βαθμό|ος)$") Then Return
            If Regex.IsMatch(nxt, "(α|ά|η|ή)$") Then g = If({"μήνα", "αιώνα", "άντρα", "άνδρα", "αγώνα", "πίνακα"}.Contains(nxt), Gender.Masculine, Gender.Feminine) : f = Inflection.Accusative : Return
            If Regex.IsMatch(nxt, "(ος|ός|ας|άς|ης|ής)$") Then g = Gender.Masculine : Return
            g = Gender.Masculine : f = Inflection.Accusative
            Return
        End If
        If Regex.IsMatch(nxt, "(ων|ών)$") Then
            f = Inflection.Genitive
        ElseIf Regex.IsMatch(nxt, "(οι|οί)$") Then
            g = Gender.Masculine
        ElseIf Regex.IsMatch(nxt, "(ους|ούς)$") Then
            g = Gender.Masculine : f = Inflection.Accusative
        ElseIf Regex.IsMatch(nxt, "(ες|ές|εις)$") Then
            g = If(MascEs.Contains(nxt), Gender.Masculine, Gender.Feminine)
            If g = Gender.Masculine AndAlso acc Then f = Inflection.Accusative
        End If
    End Sub

    Private Shared Function SuffixOf(word As String) As String
        Dim w = Numbers.StripAccents(Lower(word))
        If w = "αιωνας" Then Return "ος"
        If w = "αιωνα" Then Return "ο"
        If w = "αιωνων" Then Return "ων"
        If {"μερος", "τευχος", "ετος"}.Contains(w) Then Return "ο"
        If {"μερους", "τευχους", "ετους"}.Contains(w) Then Return "ου"
        For Each e In {"ους", "ος", "ου", "ων", "ης", "ας", "οι", "ες", "ο", "η", "α", "ω"}
            If w.EndsWith(e) Then Return If(e = "ας", "ης", If(e = "α" OrElse e = "ω", "η", e))
        Next
        Return Nothing
    End Function

    ''' <summary>Ending of an ordinal that belongs to a man's or a woman's name: the article tells which.</summary>
    Private Shared Function NameSuffix(article As String, name As String) As String
        Select Case Lower(article)
            Case "ο" : Return "ος"
            Case "του" : Return "ου"
            Case "τον", "στον" : Return "ο"
            Case "η" : Return "η"
            Case "της" : Return "ης"
            Case "την", "στην" : Return "η"
        End Select
        Dim n = Lower(name)
        If SuffixOf(name) Is Nothing Then Return Nothing
        If Regex.IsMatch(n, "(ης|ής|ας|άς|ος|ός)$") AndAlso SuffixOf(name) <> "ο" Then Return "ος"
        Return SuffixOf(name)
    End Function

    Private Shared Function NumberText(t As String) As String
        Const Num As String = "\d{1,3}(?:\.\d{3})+|\d+"
        ' Greek and Roman numerals next to a name or a noun
        Dim ord As MatchEvaluator = Function(m)
                                        Dim v = If(m.Groups("g").Success, Numbers.Letters(m.Groups("g").Value), Numbers.Roman(m.Groups("r").Value))
                                        If v = 0 OrElse v > 200 Then Return m.Value
                                        Dim before = m.Groups("p").Value, after = m.Groups("n").Value
                                        Dim e As String = Nothing
                                        If before <> "" AndAlso Char.IsUpper(before(0)) AndAlso after = "" Then e = NameSuffix(m.Groups("a").Value, before)
                                        If e Is Nothing AndAlso after <> "" Then e = If(m.Groups("a").Value.ToLowerInvariant() = "του" AndAlso after = "αιώνα", "ου", SuffixOf(after))
                                        If e Is Nothing AndAlso before <> "" Then e = SuffixOf(before)
                                        Dim o = If(e Is Nothing, Nothing, Numbers.Ordinal(v, e))
                                        If o Is Nothing Then o = Numbers.Cardinal(v)
                                        Return m.Groups("lead").Value & o & m.Groups("tail").Value
                                    End Function
        ' ΄ and ʹ always mark a numeral; a plain apostrophe only where it can't be a shortened word (σ', θ', κ')
        Const Letter As String = "(?<g>(?:[ΙΚΛΜΝΞΟΠ]?(?:[ΑΒΓΔΕΖΗΘ]|ΣΤ|Στ)|[ΙΚΛΜΝΞΟΠ])(?=[΄ʹ´])|(?:[ΙΚΛΜΝΞΟΠ](?:[ΑΒΓΔΕΖΗΘ]|ΣΤ|Στ)|ΣΤ|Στ|[ΑΒΓΔΕΖΗ])(?=['’]))['’΄ʹ´]"
        t = Regex.Replace(t, "(?<lead>" & NotBefore & "(?:(?<a>ο|η|του|της|τον|την|στον|στην|Ο|Η|Του|Της|Τον|Την)\s+)?(?<p>[Α-ΩΆΈΉΊΌΎΏ]" & L & "+)\s+)" & Letter & "(?<tail>)" & NotL & "(?!\s+[Α-ΩΆΈΉΊΌΎΏ][ά-ώ])", ord)
        t = Regex.Replace(t, "(?<lead>" & NotBefore & ")" & Letter & "(?<tail>\s+(?<n>" & L & "{3,}))", ord)
        t = Regex.Replace(t, "(?<lead>" & NotBefore & "(?<p>" & L & "+)\s+)" & Letter & "(?<tail>)" & NotL, ord)
        t = Regex.Replace(t, "(?<lead>" & NotBefore & "(?:(?<a>ο|η|του|της|τον|την|Ο|Η|Του|Της|Τον|Την)\s+)?(?<p>[Α-ΩΆΈΉΊΌΎΏ][ά-ώΐ]+)\s+)(?<r>[IVXLCΙΧ]{2,})(?<tail>)(?![\p{L}])", ord)
        t = Regex.Replace(t, "(?<lead>(?<![\p{L}])(?:(?<a>του|Του)\s+)?)(?<r>[IVXLCΙΧ]{1,})(?:ος|ου|ο)?(?<tail>\s+(?<n>αιώνας|αιώνα|αιώνων|αιώνες|αι\.))", ord)
        t = Regex.Replace(t, "(?<lead>" & NotBefore & "(?i:κεφάλαιο|κεφαλαιο|μέρος|μερος|τόμος|τομος|βιβλίο|βιβλιο|πράξη|πραξη|σκηνή|σκηνη)\s+)(?<r>[IVXLCΙΧ]+)(?<tail>)(?![\p{L}])",
                          Function(m)
                              Dim v = Numbers.Roman(m.Groups("r").Value)
                              Return If(v = 0, m.Value, m.Groups("lead").Value & Numbers.Cardinal(v))
                          End Function)
        ' dates: 25/3/1821, 25.3.1821
        t = Regex.Replace(t, "(?<![\d./-])(\d{1,2})([/.-])(\d{1,2})\2(\d{4}|\d{2})(?![\d/])", Function(m)
                                                                                               Dim d = Integer.Parse(m.Groups(1).Value), mo = Integer.Parse(m.Groups(3).Value)
                                                                                               If d < 1 OrElse d > 31 OrElse mo < 1 OrElse mo > 12 Then Return m.Value
                                                                                               Return $"{d} {MonthNames(mo)} {m.Groups(4).Value}"
                                                                                           End Function)
        t = Regex.Replace(t, "(?<!\d[.,]?)(\d{1,2})(?:η|ης)?\s+(" & Months & ")" & NotL, Function(m)
                                                                                            Dim d = Integer.Parse(m.Groups(1).Value)
                                                                                            If d < 1 OrElse d > 31 Then Return m.Value
                                                                                            Dim before = t.Substring(0, m.Index)
                                                                                            Dim day = If(d = 1, If(Regex.IsMatch(before, "(της|Της)\s*$"), "πρώτης", "πρώτη"), Numbers.Cardinal(d, Gender.Feminine))
                                                                                            Return day & " " & m.Groups(2).Value.Replace("Μαίου", "Μαΐου")
                                                                                        End Function)
        ' ordinals: 19ος, 2η, 20ού
        t = Regex.Replace(t, "(?<!\d[.,]?)(\d{1,4})\s?(ος|ός|ου|ού|ο|ό|ον|οι|οί|ους|ούς|ων|ών|η|ή|ης|ής|ην|ες|ές|α|ά)" & NotL, Function(m)
                                                                                                                                 ' "5 η ώρα" keeps its space, but the article after a number is a word of its own
                                                                                                                                 If m.Value.Contains(" "c) Then Return m.Value
                                                                                                                                 Return If(Numbers.Ordinal(Integer.Parse(m.Groups(1).Value), m.Groups(2).Value), m.Value)
                                                                                                                             End Function)
        ' clock
        t = Regex.Replace(t, "(?<![\d:.,])([01]?\d|2[0-4]):([0-5]\d)(?![\d:])", Function(m)
                                                                                 Dim mi = Integer.Parse(m.Groups(2).Value)
                                                                                 Return Numbers.Cardinal(Integer.Parse(m.Groups(1).Value), Gender.Feminine) & If(mi = 0, "", " και " & Numbers.Cardinal(mi))
                                                                             End Function)
        ' money
        t = Regex.Replace(t, "([€$£])\s?(\d[\d.,]*\d|\d)", "$2 $1")
        t = Regex.Replace(t, "(" & Num & "),(\d{2})\s?(€|ευρώ)", Function(m) Numbers.Cardinal(Long.Parse(m.Groups(1).Value.Replace(".", ""))) & " ευρώ" & If(m.Groups(2).Value = "00", "", " και " & Numbers.Cardinal(Integer.Parse(m.Groups(2).Value)) & " λεπτά"))
        t = Regex.Replace(t, "\s?€", " ευρώ")
        t = Regex.Replace(t, "(?<=\d)\s?\$", " δολάρια")
        t = Regex.Replace(t, "(?<=\d)\s?£", " λίρες")
        t = Regex.Replace(t, "\s?‰", " τοις χιλίοις")
        t = Regex.Replace(t, "\s?%", " τοις εκατό")
        t = Regex.Replace(t, "(?<=\d)\s?°\s?[CΚΟCΣ]?" & NotL, " βαθμούς")
        t = Regex.Replace(t, "(?<=\d)\s?(km|χμ|χλμ)" & NotL, " χιλιόμετρα")
        t = Regex.Replace(t, "(?<=\d)\s?(kg)" & NotL, " κιλά")
        t = Regex.Replace(t, "(?<=\d)\s?(cm)" & NotL, " εκατοστά")
        t = Regex.Replace(t, "(?<=^|\s)[−-](?=\d+ (?:βαθμο|τοις))", "μείον ")
        t = Regex.Replace(t, "(?<=\d)\s?[–—-]\s?(?=\d)", " έως ")
        t = Regex.Replace(t, "(?<=\d)\s?[×x]\s?(?=\d)", " επί ")
        t = Regex.Replace(t, "(?<=\d)\s?\+\s?(?=\d)", " συν ")
        t = Regex.Replace(t, "(?<=\d)\s?=\s?(?=\d)", " ίσον ")
        t = t.Replace("½", " μισό")
        ' decimals
        t = Regex.Replace(t, "(?<![\d,])(" & Num & "),(\d+)(?!\d|,\d)", Function(m) Numbers.Cardinal(LongOf(m.Groups(1).Value)) & " κόμμα " & Numbers.Fraction(m.Groups(2).Value))
        ' everything that is left; the words around decide the gender
        Return Regex.Replace(t, "(?:(?<prev>" & L & "+)\s+)?(?<![\d])(?<num>" & Num & ")(?=(?<next>\s+" & L & "+)?)", Function(m)
                                                                                                                         Dim raw = m.Groups("num").Value, lead = m.Value.Substring(0, m.Value.Length - raw.Length)
                                                                                                                         If raw.Length > 12 OrElse (raw.Length >= 7 AndAlso Not raw.Contains("."c)) OrElse (raw.Length > 1 AndAlso raw(0) = "0"c) Then Return lead & Numbers.Digits(raw)
                                                                                                                         Dim n = LongOf(raw), g As Gender, f As Inflection
                                                                                                                         Agree(m.Groups("prev").Value, m.Groups("next").Value.Trim(), n, g, f)
                                                                                                                         Dim p = Lower(m.Groups("prev").Value)
                                                                                                                         If raw.Length = 4 AndAlso n >= 1000 AndAlso n < 2100 AndAlso ({"το", "του", "στο", "έτος", "έτους", "έως", "μέχρι"}.Contains(p) OrElse Regex.IsMatch(m.Groups("prev").Value, "^(" & Months & ")$")) Then g = Gender.Neuter : f = Inflection.Nominative
                                                                                                                         Return lead & Numbers.Cardinal(n, g, f)
                                                                                                                     End Function)
    End Function

    Private Shared Function LongOf(s As String) As Long
        Dim v As Long
        Long.TryParse(s.Replace(".", ""), v)
        Return v
    End Function

    ' ---------- all together ----------

    ''' <summary>One paragraph, ready to be read aloud.</summary>
    Public Function Prepare(text As String) As String
        Dim t = FixMixed(Monotonic(text))
        If Scanned Then t = Repair(t)
        t = Abbreviations(t)
        t = NumberText(t)
        ' initials: "Κ. Π. Καβάφης"
        t = Regex.Replace(t, NotBefore & "([Α-ΩΆΈΉΊΌΎΏ])\.\s?(?=[Α-ΩΆΈΉΊΌΎΏ][ά-ώ.])", Function(m) LetterName(m.Groups(1).Value(0)) & " ")
        t = Capitals(t)
        t = t.Replace("&", " και ")
        Return t
    End Function
End Class
