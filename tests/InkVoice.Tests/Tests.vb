Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports System.Threading
Imports Xunit

Public Class GreekTests
    Private Shared Function Say(t As String) As String
        Return New Script("el", {"Ο Οδυσσέας γύρισε. Η επιστροφή του Οδυσσέα στην Ιθάκη."}, Nothing).Spoken(t)
    End Function

    <Theory>
    <InlineData("Ήταν το 1821.", "Ήταν το χίλια οκτακόσια είκοσι ένα.")>
    <InlineData("Το 1940 οι Έλληνες", "Το χίλια εννιακόσια σαράντα οι Έλληνες")>
    <InlineData("Στις 25 Μαρτίου 1821", "Στις είκοσι πέντε Μαρτίου χίλια οκτακόσια είκοσι ένα")>
    <InlineData("Την 1η Μαΐου", "Την πρώτη Μαΐου")>
    <InlineData("στις 3 Μαΐου", "στις τρεις Μαΐου")>
    <InlineData("350 άνθρωποι", "τριακόσιοι πενήντα άνθρωποι")>
    <InlineData("200 σελίδες", "διακόσιες σελίδες")>
    <InlineData("4 μήνες και 3 μέρες", "τέσσερις μήνες και τρεις μέρες")>
    <InlineData("3 χρόνια", "τρία χρόνια")>
    <InlineData("1 ώρα και 1 λεπτό", "μία ώρα και ένα λεπτό")>
    <InlineData("Είχε 1.250.000 κατοίκους", "Είχε ένα εκατομμύριο διακόσιες πενήντα χιλιάδες κατοίκους")>
    <InlineData("των 300 Σπαρτιατών", "των τριακοσίων Σπαρτιατών")>
    <InlineData("1.300 στρατιώτες", "χίλιοι τριακόσιοι στρατιώτες")>
    <InlineData("Κόστισε 12,50 €", "Κόστισε δώδεκα ευρώ και πενήντα λεπτά")>
    <InlineData("το 15% των μαθητών", "το δεκαπέντε τοις εκατό των μαθητών")>
    <InlineData("3,14", "τρία κόμμα δεκατέσσερα")>
    <InlineData("Στις 10:30 το πρωί", "Στις δέκα και τριάντα το πρωί")>
    <InlineData("Στις 3:00", "Στις τρεις")>
    <InlineData("1914-1918", "χίλια εννιακόσια δεκατέσσερα έως χίλια εννιακόσια δεκαοκτώ")>
    <InlineData("στις 12/5/1990", "στις δώδεκα Μαΐου χίλια εννιακόσια ενενήντα")>
    <InlineData("τον 19ο αιώνα", "τον δέκατο ένατο αιώνα")>
    <InlineData("του 20ού αιώνα", "του εικοστού αιώνα")>
    <InlineData("τον XIX αιώνα", "τον δέκατο ένατο αιώνα")>
    <InlineData("του XIX αιώνα", "του δέκατου ένατου αιώνα")>
    <InlineData("Η τάξη των 25 μαθητών", "Η τάξη των είκοσι πέντε μαθητών")>
    <InlineData("οι 21 ήρωες", "οι είκοσι ένας ήρωες")>
    <InlineData("Στο 3ο και 4ο κεφάλαιο", "Στο τρίτο και τέταρτο κεφάλαιο")>
    <InlineData("Ο 2ος και η 5η", "Ο δεύτερος και η πέμπτη")>
    <InlineData("σελ. 145-150", "σελίδα εκατόν σαράντα πέντε έως εκατόν πενήντα")>
    <InlineData("στους 38°C", "στους τριάντα οκτώ βαθμούς")>
    <InlineData("τηλ. 2101234567", "τηλέφωνο δύο ένα μηδέν ένα δύο τρία τέσσερα πέντε έξι επτά")>
    Public Sub Numbers_(written As String, spoken As String)
        Assert.Equal(spoken, Say(written))
    End Sub

    <Theory>
    <InlineData("Ο Β΄ Παγκόσμιος Πόλεμος", "Ο δεύτερος Παγκόσμιος Πόλεμος")>
    <InlineData("του Β' Παγκοσμίου Πολέμου", "του δεύτερου Παγκοσμίου Πολέμου")>
    <InlineData("Ο Κωνσταντίνος ΙΑ΄ πολέμησε", "Ο Κωνσταντίνος ενδέκατος πολέμησε")>
    <InlineData("ο Γεώργιος Α' ήρθε", "ο Γεώργιος πρώτος ήρθε")>
    <InlineData("Κεφάλαιο Γ΄", "Κεφάλαιο τρίτο")>
    <InlineData("Μέρος Β΄", "Μέρος δεύτερο")>
    <InlineData("Κεφάλαιο IV", "Κεφάλαιο τέταρτο")>
    <InlineData("Ο Λουδοβίκος XIV", "Ο Λουδοβίκος δέκατος τέταρτος")>
    <InlineData("Μ' αρέσει κι Θ' αρχίσω", "Μ' αρέσει κι Θ' αρχίσω")>
    <InlineData("Κ' εγώ σ' αγαπώ", "Κ' εγώ σ' αγαπώ")>
    Public Sub Letter_numerals(written As String, spoken As String)
        Assert.Equal(spoken, Say(written))
    End Sub

    <Theory>
    <InlineData("π.χ. ψωμί, τυρί κ.λπ.", "παραδείγματος χάρη ψωμί, τυρί και λοιπά.")>
    <InlineData("Ο κ. Παπαδόπουλος και η κ. Μαρία", "Ο κύριος Παπαδόπουλος και η κυρία Μαρία")>
    <InlineData("Είδα τον κ. Νίκο.", "Είδα τον κύριο Νίκο.")>
    <InlineData("Το 480 π.Χ. έγινε η μάχη.", "Το τετρακόσια ογδόντα προ Χριστού έγινε η μάχη.")>
    <InlineData("Έζησε το 300 μ.Χ. Μετά πέθανε.", "Έζησε το τριακόσια μετά Χριστόν. Μετά πέθανε.")>
    <InlineData("Κ. Π. Καβάφης", "κάπα πι Καβάφης")>
    <InlineData("Ο Αγ. Γεώργιος και η Αγ. Μαρίνα", "Ο Άγιος Γεώργιος και η Αγία Μαρίνα")>
    Public Sub Abbreviations(written As String, spoken As String)
        Assert.Equal(spoken, Say(written))
    End Sub

    <Theory>
    <InlineData("ΚΕΦΑΛΑΙΟ ΠΡΩΤΟ", "κεφάλαιο πρώτο")>
    <InlineData("Η ΕΠΙΣΤΡΟΦΗ ΤΟΥ ΟΔΥΣΣΕΑ", "Η επιστροφή του οδυσσέα")>
    <InlineData("Δουλεύει στη ΔΕΗ", "Δουλεύει στη δεή")>
    <InlineData("Ο ΑΝΘΡΩΠΟΣ", "Ο άνθρωπος")>
    <InlineData("ΕΛΛΆΔΑ", "ελλάδα")>
    Public Sub Capitals(written As String, spoken As String)
        Assert.Equal(spoken, Say(written))
    End Sub

    <Theory>
    <InlineData("Ὁ ἄνθρωπος εἶναι ἐλεύθερος καὶ ἡ ψυχή του", "Ο άνθρωπος είναι ελεύθερος και η ψυχή του")>
    <InlineData("τῆς Ἑλλάδος τὰ παιδιά", "της Ελλάδος τα παιδιά")>
    <InlineData("ᾠδὴ στὴν ἐλευθερία, ποῦ πᾶς;", "ωδή στην ελευθερία, πού πας;")>
    <InlineData("Μαΐου, ευφυΐα, προϋπόθεση", "Μαΐου, ευφυΐα, προϋπόθεση")>
    Public Sub Old_accents(written As String, spoken As String)
        Assert.Equal(spoken, Greek.Monotonic(written))
    End Sub

    <Fact>
    Public Sub Latin_letters_inside_Greek_words()
        Assert.Equal("Το βιβλίο και ο άνθρωπος", Greek.FixMixed("Tο βιβλίo και ο άνθρωπoς"))
        Assert.Equal("Μίλησε για το Oscar και τον Tom.", Greek.FixMixed("Μίλησε για το Oscar και τον Tom."))
        Assert.Equal("Αγόρασε iPhone στο New York", Greek.FixMixed("Αγόρασε iPhone στο New York"))
        Assert.Equal("ΤΟ ΝΗΣΙ ΚΑΙ Η ΘΑΛΑΣΣΑ", Greek.FixMixed("TO ΝΗΣΙ KAI H ΘΑΛΑΣΣΑ"))
    End Sub

    <Fact>
    Public Sub Manner_and_pace_of_a_line()
        For Each m In Moods.All
            For l = 1 To 5
                For Each speech In {True, False}
                    Dim s = Moods.Manner(New Act With {.Text = "x", .Mood = m.Id, .Level = l, .Speech = speech}).Style
                    Assert.Matches("^[a-z, ]{4,60}$", s)
                Next
            Next
        Next
        Dim p As New Piece With {.Text = "Πώς σου φαίνεται το καινούργιο δωμάτιο;", .How = New Manner With {.Style = Moods.Plain}}
        Assert.True(Stage.Rushed(p, 1.8))
        Assert.False(Stage.Rushed(p, 2.3))
    End Sub

    <Theory>
    <InlineData("Htav ευρύχωρο xa σκιερό.", "Ήταν ευρύχωρο και σκιερό.")>
    <InlineData("Htav ο Τζος.", "Ήταν ο Τζος.")>
    <InlineData("Na. Ποιος είναυ;", "Ναι. Ποιος είναι;")>
    <InlineData("Χαι ο Ρέι γέλασε.", "Και ο Ρέι γέλασε.")>
    <InlineData("Ο Ζαν TL ήρθε.", "Ο Ζαν ήρθε.")>
    <InlineData("eT.", "")>
    <InlineData("Διάβασε Harry Potter and the Stone στην TV.", "Διάβασε Harry Potter and the Stone στην TV.")>
    <InlineData("Ο Tom πήγε στο Disney World.", "Ο Tom πήγε στο Disney World.")>
    <InlineData("Τα παιδιά είπαν καλά λόγια για το χαλί.", "Τα παιδιά είπαν καλά λόγια για το χαλί.")>
    Public Sub Misread_words_of_a_scan(written As String, wanted As String)
        Dim s As New Script("el", {"Το σπίτι ήταν ευρύχωρο και σκιερό. Ο Τζος και ο Ρέι είπαν καλά λόγια."}, Nothing, True)
        Assert.Equal(wanted, s.Spoken(written))
    End Sub

    <Theory>
    <InlineData("«Έλα εδώ», του είπε.", "Έλα εδώ, του είπε.")>
    <InlineData("— Τι κάνεις; — Τίποτα.", "Τι κάνεις; Τίποτα.")>
    <InlineData("Ήρθε (αργά) στο σπίτι.", "Ήρθε, αργά, στο σπίτι.")>
    <InlineData("Ήρθε στο σπίτι (αργά).", "Ήρθε στο σπίτι, αργά.")>
    <InlineData("Και τότε...", "Και τότε…")>
    <InlineData("Το λεξικό [12] λέει", "Το λεξικό λέει")>
    Public Sub Punctuation(written As String, spoken As String)
        Assert.Equal(spoken, Say(written))
    End Sub

    <Fact>
    Public Sub Own_words()
        Dim s As New Script("el", {}, {New Saying With {.Written = "Shakespeare", .Spoken = "Σέξπιρ"}, New Saying With {.Written = "Dr.", .Spoken = "Δόκτωρ"}})
        Assert.Equal("Ο Σέξπιρ έγραψε. Shakespeareικός", s.Spoken("Ο shakespeare έγραψε. Shakespeareικός"))
        Assert.Equal("Δόκτωρ Ουάτσον", s.Spoken("Dr. Ουάτσον"))
    End Sub

    <Fact>
    Public Sub Every_number_has_words()
        For n = 0 To 12000
            For Each g In [Enum].GetValues(Of Gender)()
                For Each f In [Enum].GetValues(Of Inflection)()
                    Dim w = Numbers.Cardinal(n, g, f)
                    Assert.False(w.Contains("  ") OrElse w.Trim() <> w OrElse w = "" OrElse w.Any(Function(c) Char.IsDigit(c)), n & ": " & w)
                Next
            Next
        Next
        Assert.Equal("εκατόν ένας", Numbers.Cardinal(101, Gender.Masculine))
        Assert.Equal("δύο χιλιάδες εννιακόσιες", Numbers.Cardinal(2900, Gender.Feminine))
        Assert.Equal(1994, Numbers.Roman("MCMXCIV"))
        Assert.Equal(16, Numbers.Letters("ΙΣΤ"))
    End Sub
End Class

Public Class ScriptTests
    <Fact>
    Public Sub Pieces_keep_every_word_and_stay_short()
        Dim words = String.Join(" ", Enumerable.Range(1, 400).Select(Function(i) "λέξη" & If(i Mod 9 = 0, ",", "") & If(i Mod 57 = 0, ".", "")))
        Dim c As New Chapter With {.Title = "Κεφάλαιο 1", .Text = words & vbLf & vbLf & "* * *" & vbLf & vbLf & "Τέλος."}
        Dim s As New Script("el", {}, Nothing), p = s.Pieces(c, True)
        Assert.All(p, Sub(x) Assert.InRange(x.Text.Length, 1, Script.MaxPiece + 1))
        Assert.Equal(400, p.Sum(Function(x) RegularExpressions.Regex.Matches(x.Text, "λέξη").Count))
        Assert.Equal("Κεφάλαιο ένα.", p(0).Text)
        Assert.Equal(1.6, p(p.Count - 2).Pause)
    End Sub

    <Fact>
    Public Sub Sentences_are_found()
        Dim s As New Script("el", {}, Nothing)
        Assert.Equal({"Τι ώρα είναι; ρώτησε.", "Κανείς δεν απάντησε!", "Έφυγε…"}, s.Sentences("Τι ώρα είναι; ρώτησε. Κανείς δεν απάντησε! Έφυγε…"))
        Assert.Equal({"One; two.", "Three?"}, New Script("en", {}, Nothing).Sentences("One; two. Three?"))
    End Sub

    <Fact>
    Public Sub One_endless_word_does_not_hang()
        Assert.Equal(3, Script.Cut(New String("α"c, 600)).Count)
    End Sub

    <Fact>
    Public Sub Empty_and_odd_text()
        Dim s As New Script("el", {}, Nothing)
        For Each q In {"", " ", "...", "—", "()", "«»", "§", ";", "1", "Α΄", "κ.", "€", "%", "-", "3.", "...!!", "12:99", "99/99/9999", "00", "1.2.3.4", "١٢٣", ChrW(&HD83D) & ChrW(&HDE00)}
            Dim r = s.Pieces(New Chapter With {.Title = q, .Text = q}, True)
            Assert.All(r, Sub(x) Assert.NotEqual("", x.Text))
        Next
    End Sub
End Class

Public Class ReaderTests
    Implements IDisposable
    Private ReadOnly _dir As String = Directory.CreateTempSubdirectory("pv").FullName

    Private Function Put(name As String, text As String, Optional enc As Encoding = Nothing) As String
        Dim f = Path.Combine(_dir, name)
        File.WriteAllBytes(f, If(enc, New UTF8Encoding(False)).GetBytes(text))
        Return f
    End Function

    Private Shared Function Open(f As String) As Book
        Return Reader.Open({f}, New ReadOptions With {.Ocr = OcrMode.Never}, CancellationToken.None)
    End Function

    Private Function Zip(name As String, ParamArray entries As (Name As String, Text As String)()) As String
        Dim f = Path.Combine(_dir, name)
        Using z = ZipFile.Open(f, ZipArchiveMode.Create)
            For Each e In entries
                Using w As New StreamWriter(z.CreateEntry(e.Name).Open(), New UTF8Encoding(False)) : w.Write(e.Text) : End Using
            Next
        End Using
        Return f
    End Function

    Private Const Container As String = "<container><rootfiles><rootfile full-path=""OEBPS/content.opf""/></rootfiles></container>"

    <Fact>
    Public Sub Epub_with_contents_notes_and_cover()
        Dim opf = "<package xmlns:dc='x'><metadata><dc:title>Το Νησί</dc:title><dc:creator>Άννα Π.</dc:creator><meta name='cover' content='c'/></metadata><manifest>" &
            "<item id='n' href='nav.xhtml' properties='nav' media-type='application/xhtml+xml'/><item id='a' href='text/ch%201.xhtml' media-type='application/xhtml+xml'/><item id='b' href='text/b.xhtml' media-type='application/xhtml+xml'/><item id='c' href='cover.jpg' media-type='image/jpeg'/></manifest>" &
            "<spine><itemref idref='n'/><itemref idref='a'/><itemref idref='b'/></spine></package>"
        Dim nav = "<html xmlns:epub='e'><nav epub:type='toc'><ol><li><a href='text/ch%201.xhtml'>Πρώτο</a></li><li><a href='text/ch%201.xhtml#two'>Δεύτερο</a></li><li><a href='text/b.xhtml'>Τρίτο</a></li></ol></nav></html>"
        Dim a = "<?xml version='1.0'?><html><head><title>x</title><style>p{}</style></head><body><h1>Πρώτο</h1><p>Καλημέρα&nbsp;κόσμε<sup><a href='#f'>12</a></sup>.</p><p>Κι <i>άλλο</i> ένα.<br/>Τέλος</p><h2 id='two'>Δεύτερο</h2><p>Κείμενο &amp; ακόμα.</p></body></html>"
        Dim b = Open(Zip("a.epub", ("mimetype", "application/epub+zip"), ("META-INF/container.xml", Container), ("OEBPS/content.opf", opf), ("OEBPS/nav.xhtml", nav), ("OEBPS/text/ch 1.xhtml", a), ("OEBPS/text/b.xhtml", "<html><body><p>Τρίτο κείμενο χωρίς τίτλο.</p></body></html>"), ("OEBPS/cover.jpg", "jpgdata")))
        Assert.Equal("Το Νησί", b.Title)
        Assert.Equal("Άννα Π.", b.Author)
        Assert.Equal("el", b.Language)
        Assert.NotNull(b.Cover)
        Assert.Equal({"Πρώτο", "Δεύτερο", "Τρίτο"}, b.Chapters.Select(Function(c) c.Title))
        Assert.Equal({"Καλημέρα κόσμε.", "Κι άλλο ένα. Τέλος"}, b.Chapters(0).Paragraphs())
        Assert.Equal("Κείμενο & ακόμα.", b.Chapters(1).Text)
    End Sub

    <Fact>
    Public Sub Epub_with_copy_protection_is_refused()
        Dim enc = "<encryption><EncryptedData><CipherData><CipherReference URI='OEBPS/a.xhtml'/></CipherData></EncryptedData></encryption>"
        Dim ex = Assert.Throws(Of BookException)(Sub() Open(Zip("d.epub", ("META-INF/container.xml", Container), ("META-INF/encryption.xml", enc), ("OEBPS/content.opf", "<package/>"))))
        Assert.Contains("DRM", ex.Message)
    End Sub

    <Fact>
    Public Sub Damaged_files_give_a_clear_message()
        For Each n In {"a.epub", "b.docx", "c.odt", "d.fb2", "e.rtf", "f.pdf"}
            Assert.Throws(Of BookException)(Sub() Open(Put(n, "αυτό δεν είναι βιβλίο")))
        Next
        Assert.Throws(Of BookException)(Sub() Open(Put("g.txt", "  " & vbLf)))
        Assert.Throws(Of BookException)(Sub() Open(Path.Combine(_dir, "missing.txt")))
    End Sub

    <Fact>
    Public Sub Old_Greek_text_files()
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)
        Dim t = "Κεφάλαιο 1" & vbCrLf & "Μια φορά κι έναν καιρό ήταν ένας βασιλιάς." & vbCrLf & "Κεφάλαιο 2" & vbCrLf & "Και ζήσαν αυτοί καλά."
        For Each cp In {1253, 737}
            Dim b = Open(Put("t" & cp & ".txt", t, Encoding.GetEncoding(cp)))
            Assert.Equal({"Κεφάλαιο 1", "Κεφάλαιο 2"}, b.Chapters.Select(Function(c) c.Title))
            Assert.Equal("Και ζήσαν αυτοί καλά.", b.Chapters(1).Text)
        Next
        Assert.Equal(t, Reader.Decode(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(t)).ToArray()))
    End Sub

    <Fact>
    Public Sub Lines_cut_at_a_fixed_width_become_paragraphs()
        Dim p = "Ήταν ένα πρωινό σαν όλα τα άλλα και η θάλασσα έλαμπε κάτω από τον ήλιο. Οι ψαράδες είχαν γυρίσει νωρίς από το πέλαγος και καθάριζαν τα δίχτυα τους στην προκυμαία, ενώ τα παιδιά έτρεχαν ξυπόλητα πάνω στις ζεστές πέτρες του μικρού λιμανιού."
        Dim wrap = Function(s As String)
                       Dim lines As New List(Of String), cur = ""
                       For Each w In s.Split(" "c)
                           If cur.Length + w.Length > 48 Then lines.Add(cur.Trim()) : cur = ""
                           cur &= w & " "
                       Next
                       lines.Add(cur.Trim())
                       Return String.Join(vbLf, lines)
                   End Function
        Dim b = Open(Put("w.txt", String.Join(vbLf & vbLf, wrap(p), wrap(p), wrap(p)).Replace("πέλαγος", "πέλα-" & vbLf & "γος")))
        Assert.Equal({p, p, p}, b.Chapters(0).Paragraphs())
    End Sub

    <Fact>
    Public Sub Word_document()
        Dim w = "xmlns:w='http://w'"
        Dim styles = $"<w:styles {w}><w:style w:styleId='1'><w:name w:val='heading 1'/></w:style></w:styles>"
        Dim doc = $"<w:document {w}><w:body><w:p><w:pPr><w:pStyle w:val='1'/></w:pPr><w:r><w:t>Αρχή</w:t></w:r></w:p><w:p><w:r><w:t>Πρώτη </w:t></w:r><w:r><w:t>πρόταση.</w:t></w:r><w:del><w:r><w:t>σβησμένο</w:t></w:r></w:del></w:p><w:p><w:pPr><w:pStyle w:val='1'/></w:pPr><w:r><w:t>Μέση</w:t></w:r></w:p><w:p><w:r><w:t>Δεύτερη.</w:t></w:r></w:p></w:body></w:document>"
        Dim b = Open(Zip("Νίκος - Το έργο.docx", ("word/document.xml", doc), ("word/styles.xml", styles)))
        Assert.Equal("Νίκος", b.Author)
        Assert.Equal("Το έργο", b.Title)
        Assert.Equal({"Αρχή", "Μέση"}, b.Chapters.Select(Function(c) c.Title))
        Assert.Equal("Πρώτη πρόταση.", b.Chapters(0).Text)
    End Sub

    <Fact>
    Public Sub Rtf_with_Greek()
        Dim b = Open(Put("r.rtf", "{\rtf1\ansi\ansicpg1253{\fonttbl{\f0\fcharset161 Arial;}}{\info{\author x}}\f0 \'ca\'e1\'eb\'e7\'ec\'dd\'f1\'e1 \u954?\u972?\u963?\u956?\u949?.\par " & "\'cd\'e1\'e9.}"))
        Assert.Equal({"Καλημέρα κόσμε.", "Ναι."}, b.Chapters(0).Paragraphs())
    End Sub

    <Fact>
    Public Sub Fb2_and_odt()
        Dim b = Open(Put("x.fb2", "<?xml version='1.0' encoding='utf-8'?><FictionBook xmlns='f'><description><title-info><author><first-name>Α</first-name><last-name>Β</last-name></author><book-title>Τίτλος</book-title></title-info></description><body><section><title><p>Ένα</p></title><p>Κείμενο πρώτο.</p></section><section><title><p>Δύο</p></title><p>Κείμενο δεύτερο.</p></section></body></FictionBook>"))
        Assert.Equal("Α Β", b.Author)
        Assert.Equal({"Ένα", "Δύο"}, b.Chapters.Select(Function(c) c.Title))
        b = Open(Zip("y.odt", ("content.xml", "<o xmlns:text='t'><text:h text:outline-level='1'>Ένα</text:h><text:p>Κεί<text:span>μενο</text:span><text:note>σημ</text:note>.</text:p><text:h text:outline-level='1'>Δύο</text:h><text:p>Τέλος.</text:p></o>")))
        Assert.Equal({"Κείμενο.", "Τέλος."}, b.Chapters.Select(Function(c) c.Text))
    End Sub

    <Fact>
    Public Sub Pictures_of_a_folder_are_one_book_in_order()
        Directory.CreateDirectory(Path.Combine(_dir, "scan"))
        For Each n In {"scan/σελ 10.jpg", "scan/σελ 2.jpg", "scan/σελ 1.jpg"} : Put(n, "x") : Next
        Put("ένα.txt", "x") : Put("cover.png", "x") : Put("άσχετο.xyz", "x")
        Dim unknown = 0, r = JobList.Collect({_dir}, unknown)
        Assert.Equal(2, r.Count)
        Assert.Equal({"σελ 1.jpg", "σελ 2.jpg", "σελ 10.jpg"}, r.First(Function(x) x.Count = 3).Select(Function(f) Path.GetFileName(f)))
        r = JobList.Collect({Path.Combine(_dir, "άσχετο.xyz")}, unknown)
        Assert.Equal(1, unknown)
    End Sub

    <Fact>
    Public Sub Headings_and_sentences_that_look_like_them()
        For Each q In {"ΚΕΦΑΛΑΙΟ 1", "Κεφάλαιο Α΄: Η αρχή", "Πρόλογος", "Μέρος πρώτο", "ΠΡΩΤΟ ΚΕΦΑΛΑΙΟ", "Chapter 12", "ΕΠΙΛΟΓΟΣ", "ΚΕΦΑΛΑΙΟ ΔΕΥΤΕΡΟ", "ΜΕΡΟΣ Β΄", "Κεφάλαιο εικοστό πρώτο"} : Assert.True(Chapters_.LooksLikeHeading(q), q) : Next
        For Each q In {"Κεφάλαιο που δεν έκλεισε ποτέ", "Μέρος του σχεδίου ήταν να φύγουν.", "Κεφάλαιο που δεν έκλεισε ποτέ, είπε,", "Η εισαγωγή ήταν μεγάλη.", "Βιβλίο δεν είχε ανοίξει ποτέ."} : Assert.False(Chapters_.LooksLikeHeading(q), q) : Next
    End Sub

    <Fact>
    Public Sub Greek_words_read_as_Latin_are_settled()
        Dim w = Function(t As String, c As Double, x As Integer) New Ocr.Word With {.Text = t, .Conf = c, .Line = "1", .Par = "1", .X = x, .Y = 0, .W = 50, .H = 10}
        Dim words As New List(Of Ocr.Word) From {w("ypappa", 80, 0), w("Kal", 70, 60), w("iPhone", 90, 120), w("σπίτι", 95, 180)}
        Ocr.Settle(words, New List(Of Ocr.Word) From {w("γράμμα", 60, 1), w("και", 90, 60), w("ΙΡΠοπε", 40, 121), w("σπίτι", 95, 180)})
        Assert.Equal("γράμμα και iPhone σπίτι", Ocr.ToLines(words, 0, 500, 500)(0).Text)
    End Sub

    <Fact>
    Public Sub Titles_with_a_wrong_letter()
        Assert.Equal("ΕΠΙΛΟΓΟΣ", Layout.MendTitle("ΕΠΙΛΟΓΤΟΣ"))
        Assert.Equal("ΚΕΦΑΛΑΙΟ 3", Layout.MendTitle("ΚΕΦΑΛΑΙ0 3".Replace("0"c, "Ω"c)))
        Assert.Equal("ΦΑΛΑΙΝΑ ΣΤΟ ΝΗΣΙ", Layout.MendTitle("ΦΑΛΑΙΝΑ ΣΤΟ ΝΗΣΙ"))
    End Sub

    <Fact>
    Public Sub Broken_text_layers_are_noticed()
        Assert.True(PagesReader.Unreadable(""))
        Assert.True(PagesReader.Unreadable(New String(ChrW(&HF041), 200)))
        Assert.True(PagesReader.Unreadable("xkcdf bcdfgh jklmn pqrst vwxz bcdfg hjklm npqrs tvwxz bcdf ghjk lmnp"))
        Assert.False(PagesReader.Unreadable("Μια κανονική πρόταση με αρκετές λέξεις για να είναι σίγουρο το αποτέλεσμα."))
        Assert.Equal("Κεφάλαιο", PagesReader.OldToNew("ÊåöÜëáéï"))
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Directory.Delete(_dir, True)
    End Sub
End Class

Public Class OtherTests
    <Fact>
    Public Sub Versions_and_checksums()
        Assert.True(UpdateLogic.IsNewer(UpdateLogic.ParseVersion("v1.10.0"), New Version(1, 9, 9)))
        Assert.False(UpdateLogic.IsNewer(UpdateLogic.ParseVersion("1.0.0"), New Version(1, 0, 0, 0)))
        Assert.Equal(New String("a"c, 64), UpdateLogic.HashFromSums(New String("A"c, 64) & "  x.zip", "x.zip"))
    End Sub

    <Fact>
    Public Sub Names_for_Windows()
        Assert.Equal("Α_ Β_", Fmt.SafeName("Α: Β?"))
        Assert.Equal("_CON", Fmt.SafeName("CON"))
        Assert.Equal("book", Fmt.SafeName("..."))
    End Sub

    <Fact>
    Public Sub Language_by_words()
        Assert.Equal("el", Languages.Detect("Καλημέρα σε όλους"))
        Assert.Equal("en", Languages.Detect("It was the best of times and the worst of times"))
        Assert.Equal("de", Languages.Detect("Der Mann und die Frau waren nicht da, und das war ein Problem"))
        Assert.Equal("el", Languages.Detect(""))
    End Sub
End Class

Public Class ActTests
    Private Shared Function Cut(ParamArray p As String()) As String()
        Return Acts.Split(p).Select(Function(a) If(a.Speech, "Λ:", "Α:") & a.Text).ToArray()
    End Function

    <Fact>
    Public Sub Speech_and_narration_are_told_apart()
        Assert.Equal({"Λ:Άργησες,", "Α:είπε η Κατερίνα από το σκαλοπάτι."}, Cut("— Άργησες, είπε η Κατερίνα από το σκαλοπάτι."))
        Assert.Equal({"Λ:Ο καιρός φταίει,", "Α:απάντησε εκείνος και πέταξε το σχοινί.", "Λ:Εσύ γιατί δεν κοιμάσαι;"}, Cut("— Ο καιρός φταίει, απάντησε εκείνος και πέταξε το σχοινί. Εσύ γιατί δεν κοιμάσαι;"))
        Assert.Equal({"Λ:Φύγε!", "Α:του φώναξε ο γέρος."}, Cut("- Φύγε! του φώναξε ο γέρος."))
        Assert.Equal({"Λ:Έλα,", "Α:της είπε", "Λ:μη φοβάσαι."}, Cut("— Έλα, — της είπε — μη φοβάσαι."))
        Assert.Equal({"Α:Γύρισε και είπε:", "Λ:Δεν έρχομαι.", "Α:Και έφυγε."}, Cut("Γύρισε και είπε: «Δεν έρχομαι.» Και έφυγε."))
        Assert.Equal({"Λ:Πού πας;", "Α:ρώτησε η μητέρα."}, Cut("«Πού πας;» ρώτησε η μητέρα."))
        Assert.Equal({"Α:Διάβαζε το «Πόλεμος και Ειρήνη» στον κήπο."}, Cut("Διάβαζε το «Πόλεμος και Ειρήνη» στον κήπο."))
        Assert.Equal({"Λ:Δεν ξέρω τι λέει ο κόσμος."}, Cut("— Δεν ξέρω τι λέει ο κόσμος."))
    End Sub

    <Fact>
    Public Sub No_word_is_lost()
        Dim t = {"— Άργησες, είπε η Κατερίνα. Πού ήσουν; — Στο λιμάνι, απάντησε. Ο αέρας, ξέρεις…", "Τότε φώναξε: «Βοήθεια!» και έτρεξε. «Κανείς», σκέφτηκε, «δεν ακούει».", "Μια πρόταση. Κι άλλη μία. " & String.Join(" ", Enumerable.Repeat("Και μια ακόμη μεγάλη πρόταση για να κοπεί.", 12))}
        Dim letters = Function(x As String) New String(x.Where(Function(c) Char.IsLetterOrDigit(c)).ToArray())
        Assert.Equal(letters(String.Concat(t)), letters(String.Concat(Acts.Split(t).Select(Function(a) a.Text))))
    End Sub

    <Fact>
    Public Sub Answers_of_the_director()
        Dim a = Acts.Split({"— Άργησες, είπε η Κατερίνα.", "— Ο καιρός φταίει, απάντησε εκείνος. Εσύ;", "— Όχι! φώναξε."})
        Dim cast As New List(Of CastMember)
        Director.Apply("1|Κατερίνα|γυναίκα|θυμός|3" & vbLf & "2|αγωνία|2" & vbLf & "3|Ο γέρος|άντρας|ήρεμο|2" & vbLf & "4|ουδέτερο|2" & vbLf & "5|Άγνωστος|άντρας|έκπληξη|3" & vbLf & "6|Εκείνη|γυναίκα|θυμός|9" & vbLf & "x|y", a, 0, a.Count - 1, cast)
        Assert.Equal({"Κατερίνα", "", "Γέρος", "", "Γέρος", "Κατερίνα", ""}, a.Select(Function(x) x.Who))
        Assert.All(a, Sub(x) Assert.True(x.Done))
        Assert.Equal(5, a(5).Level)
        Director.GiveVoices(cast, "F1")
        Assert.Equal({"F2", "M1"}, cast.Select(Function(c) c.Voice))
    End Sub

    <Fact>
    Public Sub Decisions_survive_a_change_of_the_text()
        Dim c As New Chapter With {.Text = "— Έλα." & vbLf & vbLf & "Βράδιαζε."}
        c.Acts = Acts.For_(c)
        c.Acts(0).Who = "Άννα" : c.Acts(0).Done = True : c.Acts(1).Done = True
        c.Text &= vbLf & vbLf & "Έβρεχε."
        Dim n = Acts.For_(c)
        Assert.Equal({"Άννα", "", ""}, n.Select(Function(a) a.Who))
        Assert.Equal({True, True, False}, n.Select(Function(a) a.Done))
    End Sub

    <Fact>
    Public Sub The_ear_compares_sounds_not_spelling()
        Dim g As New Greek
        Assert.Equal(Ear.Sound("Μη φοβάσαι, είκοσι χρόνια!", g), Ear.Sound("μι φοβάσε 20 χρόνια", g))
        Assert.True(Ear.Match(Ear.Sound("Άννα", g), Ear.Sound("Ανά", g)) < 0.9)
    End Sub

    <Fact>
    Public Sub Names_of_men_become_nominative()
        Dim c As New Chapter With {.Text = "— Έλα, είπε στον Στάθη." & vbLf & vbLf & "— Πού είναι; ρώτησε ο Νίκος τον Λουκά." & vbLf & vbLf & "— Εδώ, είπε η Ελένη."}
        Dim a = Acts.For_(c), cast As New List(Of CastMember)
        Dim said = a.Select(Function(x, i) (Act:=x, N:=i + 1)).Where(Function(x) x.Act.Speech).ToList()
        Dim who = {"Στάθη|άντρας", "Νίκο|άντρας", "Ελένη|γυναίκα"}
        Director.Apply(String.Join(vbLf, said.Select(Function(x, i) $"{x.N}|{who(i)}|χαρά|3")), a, 0, a.Count - 1, cast)
        Assert.Equal({"Στάθης", "Νίκος", "Ελένη"}, said.Select(Function(x) x.Act.Who))
        Assert.Equal({"Στάθης", "Νίκος", "Ελένη"}, cast.Select(Function(x) x.Name))
    End Sub

    <Fact>
    Public Sub Own_voice_is_only_for_live_narration()
        Dim o As New MakeOptions With {.Voice = "own:does-not-exist.wav", .Live = True}
        o.Fix()
        Assert.Equal("F1", o.Voice)
        Assert.False(OwnVoices.IsOwn(o.Voice))
        Assert.Equal("x", OwnVoices.Name("own:x.wav"))
    End Sub

    <Fact>
    Public Sub Names_of_scanner_files_are_not_chapters()
        For Each s In {"2013_01_25_20_21_18", "IMG_0012", "scan0001.jpg", "Σάρωση 20130125"} : Assert.True(PagesReader.LooksLikeFile(s), s) : Next
        For Each s In {"1", "12", "Κεφάλαιο 1", "Chapter 12: 1821", "Το 1922"} : Assert.False(PagesReader.LooksLikeFile(s), s) : Next
    End Sub
End Class
