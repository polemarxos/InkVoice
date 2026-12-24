Imports System.Text.RegularExpressions

Public Class Chapter
    Public Property Title As String = ""
    ''' <summary>Paragraphs with an empty line between them.</summary>
    Public Property Text As String = ""
    Public Property Include As Boolean = True
    ''' <summary>Who says what and how, for live narration.</summary>
    Public Property Acts As List(Of Act)

    Public Function Paragraphs() As List(Of String)
        Return Regex.Split(If(Text, "").Replace(vbCr, ""), "\n\s*\n").Select(Function(p) Regex.Replace(p, "\s+", " ").Trim()).Where(Function(p) p <> "").ToList()
    End Function
End Class

Public Class Book
    Public Property Title As String = ""
    Public Property Author As String = ""
    ''' <summary>Two-letter code, or empty when unknown.</summary>
    Public Property Language As String = ""
    Public Property Cover As Byte()
    Public Property Chapters As New List(Of Chapter)
    Public Property Cast As New List(Of CastMember)
    ''' <summary>Pages read with text recognition, and how sure it was (0 to 100).</summary>
    Public Property OcrPages As Integer
    Public Property OcrSure As Double

    Public Function Letters() As Long
        Return Chapters.Where(Function(c) c.Include).Sum(Function(c) CLng(If(c.Text, "").Length))
    End Function
End Class

''' <summary>A problem that the user can understand and act on.</summary>
Public Class BookException
    Inherits Exception
    Public Sub New(message As String, Optional inner As Exception = Nothing)
        MyBase.New(message, inner)
    End Sub
End Class

''' <summary>A piece of a book in reading order.</summary>
Public Class Block
    Public Property Text As String
    ''' <summary>1 to 6 for headings, 0 for text.</summary>
    Public Property Level As Integer
    ''' <summary>"file" and "file#id" names that lead here from the table of contents.</summary>
    Public Property Anchors As New List(Of String)
End Class

Public Class TocEntry
    Public Property Title As String
    Public Property Target As String
End Class

''' <summary>Cuts a stream of paragraphs into chapters.</summary>
Public Module Chapters_
    Private ReadOnly Heading As New Regex("^\s*(?:(?:κεφάλαιο|κεφαλαιο|μέρος|μερος|βιβλίο|βιβλιο|πράξη|πραξη|ενότητα|ενοτητα|chapter|part|book|kapitel|chapitre|capítulo|capitolo)\s+[\p{L}\d]+(?:['’΄ʹ´])?(?:\s*[:.\-–—]?\s*.{0,70})?|(?:το |η |ο )?(?:πρόλογος|προλογος|επίλογος|επιλογος|εισαγωγή|εισαγωγη|ευχαριστίες|ευχαριστιες|σημείωμα του συγγραφέα|παράρτημα|παραρτημα|prologue|epilogue|introduction|preface|foreword|acknowledgements|acknowledgments|afterword)(?:\s*[:.\-–—]\s*.{0,60})?|(?:[πδτέεόο]\p{L}+(?:ο|ό)\s+κεφ[άα]λαιο)(?:\s*[:.\-–—]?\s*.{0,60})?)\s*$", RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant)
    Private ReadOnly SkipTitle As New Regex("^\s*(περιεχόμενα|περιεχομενα|πίνακας περιεχομένων|πινακας περιεχομενων|εξώφυλλο|εξωφυλλο|οπισθόφυλλο|οπισθοφυλλο|copyright.*|πνευματικά δικαιώματα|contents|table of contents|cover|title page|index|ευρετήριο.*|ευρετηριο.*|βιβλιογραφία|βιβλιογραφια|bibliography|σελίδα τίτλου|also by.*|colophon|κολοφώνας)\s*$", RegexOptions.IgnoreCase)

    Public Function LooksLikeHeading(text As String) As Boolean
        If text.Length > 110 OrElse Regex.IsMatch(text, "[,;·]\s*$") Then Return False
        ' small letters with the final sigma in place, so that "ΕΠΙΛΟΓΟΣ" is found too
        text = Greek.Lower(text)
        If Regex.IsMatch(text, "^\s*(?:κεφ[άα]λαιο|μ[έε]ρος|βιβλ[ίι]ο|εν[όο]τητα|πρ[άα]ξη|chapter|part|book|kapitel|chapitre|capítulo|capitolo)\s") Then
            ' "Μέρος του σχεδίου ήταν…" is a sentence, "Μέρος πρώτο" is a title
            If Not Regex.IsMatch(text, "^\s*\p{L}+\s+(?:\d+|[ivxlcιχ]+(?!\p{L})|[α-ω]{1,2}['’΄ʹ´]|[α-ω](?!\p{L})|(?:πρ[ώω]τ|δε[ύυ]τερ|τρ[ίι]τ|τ[έε]ταρτ|π[έε]μπτ|[έε]κτ|[έε]βδομ|[όο]γδο|[έε]νατ|δ[έε]κατ|εν?δ[έε]κατ|δωδ[έε]κατ|εικοστ|τριακοστ)\p{L}{1,3}(?!\p{L})|(?:[έε]να|δ[ύυ]ο|τρ[ίι]α|τ[έε]σσερα|π[έε]ντε|[έε]ξι|επτ[άα]|εφτ[άα]|οκτ[ώω]|οχτ[ώω]|ενν[έε]α|ενν[ιί][άα]|δ[έε]κα|[έε]ντεκα|δ[ώω]δεκα|δεκα\p{L}+|ε[ίι]κοσι|τρι[άα]ντα|σαρ[άα]ντα|πεν[ήη]ντα)(?!\p{L})|(?:one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|\p{L}+teen|twenty|thirty|forty|fifty|the|first|second|third)(?!\p{L}))") Then Return False
        End If
        Return Heading.IsMatch(text)
    End Function

    Public Function Build(blocks As List(Of Block), toc As List(Of TocEntry), bookTitle As String) As List(Of Chapter)
        blocks = blocks.Where(Function(b) b.Text <> "" OrElse b.Anchors.Count > 0).ToList()
        Dim cuts As New SortedDictionary(Of Integer, String)
        If toc IsNot Nothing Then
            Dim where_ As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
            For i = 0 To blocks.Count - 1
                For Each a In blocks(i).Anchors : where_.TryAdd(a, i) : Next
            Next
            For Each e In toc
                Dim i As Integer
                If where_.TryGetValue(e.Target, i) OrElse where_.TryGetValue(e.Target.Split("#"c)(0), i) Then
                    ' several entries at the same place: the first is the outer title
                    If Not cuts.ContainsKey(i) Then cuts(i) = e.Title Else If e.Title <> "" AndAlso Not cuts(i).Contains(e.Title) Then cuts(i) &= ". " & e.Title
                End If
            Next
            If cuts.Count < 2 Then cuts.Clear()
        End If
        If cuts.Count = 0 Then
            Dim levels = blocks.Where(Function(b) b.Level > 0 AndAlso b.Text <> "").GroupBy(Function(b) b.Level).OrderBy(Function(g) g.Key).ToList()
            ' the highest heading level that really divides the book
            Dim use = levels.FirstOrDefault(Function(g) g.Count() >= 2)
            If use IsNot Nothing Then
                For i = 0 To blocks.Count - 1
                    If blocks(i).Level > 0 AndAlso blocks(i).Level <= use.Key Then cuts(i) = blocks(i).Text
                Next
            End If
            Dim named As New SortedDictionary(Of Integer, String)
            For i = 0 To blocks.Count - 1
                If LooksLikeHeading(blocks(i).Text) Then named(i) = blocks(i).Text
            Next
            If named.Count >= 2 AndAlso named.Count > cuts.Count \ 2 Then
                For Each p In named : cuts(p.Key) = p.Value : Next
            End If
        End If
        Dim res As New List(Of Chapter)
        Dim starts = cuts.Keys.ToList()
        If starts.Count = 0 OrElse starts(0) > 0 Then starts.Insert(0, 0)
        For k = 0 To starts.Count - 1
            Dim a = starts(k), z = If(k + 1 < starts.Count, starts(k + 1), blocks.Count)
            Dim title As String = Nothing
            cuts.TryGetValue(a, title)
            title = Tidy(title)
            Dim parts As New List(Of String)
            For i = a To z - 1
                Dim t = blocks(i).Text
                If t = "" Then Continue For
                ' the title is kept apart, so it isn't read twice
                If parts.Count = 0 AndAlso title <> "" AndAlso SameText(title, t) Then Continue For
                parts.Add(t)
            Next
            ' a title right after a title ("Chapter 1" / "The island") belongs to it
            If parts.Count = 0 AndAlso title <> "" AndAlso k + 1 < starts.Count AndAlso toc Is Nothing AndAlso Not IsPart(title) Then
                Dim nextTitle As String = Nothing
                If cuts.TryGetValue(starts(k + 1), nextTitle) AndAlso (title & nextTitle).Length < 120 AndAlso Not LooksLikeHeading(nextTitle) Then
                    cuts(starts(k + 1)) = title & ". " & nextTitle
                    blocks(starts(k + 1)).Text = cuts(starts(k + 1))
                    Continue For
                End If
            End If
            If parts.Count = 0 AndAlso title = "" Then Continue For
            res.Add(New Chapter With {.Title = title, .Text = String.Join(vbLf & vbLf, parts)})
        Next
        Return Finish(res, bookTitle)
    End Function

    Private Function IsPart(title As String) As Boolean
        Return Regex.IsMatch(Greek.Lower(title), "^\s*(μέρος|μερος|βιβλίο|βιβλιο|part|book)\b")
    End Function

    Private Function Tidy(t As String) As String
        Return Regex.Replace(If(t, ""), "\s+", " ").Trim()
    End Function

    Private Function SameText(a As String, b As String) As Boolean
        Dim key = Function(s As String) Regex.Replace(Numbers.StripAccents(s).ToUpperInvariant(), "[^\p{L}\d]", "")
        Return key(a) = key(b)
    End Function

    Private Function Finish(list As List(Of Chapter), bookTitle As String) As List(Of Chapter)
        Dim res As New List(Of Chapter)
        For Each c In list
            If c.Title = "" AndAlso c.Text = "" Then Continue For
            ' a very long chapter is hard to find your way in: cut it at a paragraph, about every 45 minutes
            If c.Text.Length > 90000 AndAlso list.Count < 4 Then
                Dim ps = c.Text.Split({vbLf & vbLf}, StringSplitOptions.RemoveEmptyEntries), sb As New Text.StringBuilder, n = 1
                For Each p In ps
                    sb.Append(p).Append(vbLf & vbLf)
                    If sb.Length > 40000 Then
                        res.Add(New Chapter With {.Title = If(c.Title = "", "", c.Title & " – ") & Lang.T("Μέρος ", "Part ") & n, .Text = sb.ToString().Trim()})
                        sb.Clear() : n += 1
                    End If
                Next
                If sb.Length > 0 Then res.Add(New Chapter With {.Title = If(c.Title = "", "", c.Title & " – ") & Lang.T("Μέρος ", "Part ") & n, .Text = sb.ToString().Trim()})
            Else
                res.Add(c)
            End If
        Next
        For i = 0 To res.Count - 1
            Dim c = res(i)
            If SkipTitle.IsMatch(Greek.Lower(c.Title)) Then c.Include = False
            If Regex.IsMatch(c.Text, "\bISBN\b") AndAlso c.Text.Length < 4000 Then c.Include = False
            If c.Title = "" Then
                If res.Count = 1 Then
                    c.Title = bookTitle
                ElseIf i = 0 AndAlso c.Text.Length < 1500 Then
                    c.Title = Lang.T("Αρχικές σελίδες", "Front pages") : c.Include = False
                Else
                    c.Title = Lang.T("Ενότητα ", "Section ") & (i + 1)
                End If
            End If
        Next
        If res.Count > 0 AndAlso res.All(Function(c) Not c.Include) Then
            For Each c In res : c.Include = True : Next
        End If
        Return res
    End Function
End Module

Public Module Languages
    ''' <summary>Languages of the voices.</summary>
    Public ReadOnly All As (Code As String, El As String, En As String)() = {
        ("el", "Ελληνικά", "Greek"), ("en", "Αγγλικά", "English"), ("de", "Γερμανικά", "German"), ("fr", "Γαλλικά", "French"), ("it", "Ιταλικά", "Italian"), ("es", "Ισπανικά", "Spanish"), ("pt", "Πορτογαλικά", "Portuguese"),
        ("bg", "Βουλγαρικά", "Bulgarian"), ("ro", "Ρουμανικά", "Romanian"), ("ru", "Ρωσικά", "Russian"), ("tr", "Τουρκικά", "Turkish"), ("nl", "Ολλανδικά", "Dutch"), ("pl", "Πολωνικά", "Polish"), ("uk", "Ουκρανικά", "Ukrainian")}

    Private ReadOnly Words As New Dictionary(Of String, String()) From {
        {"en", {"the", "and", "of", "was", "that", "with", "his", "had"}}, {"de", {"der", "und", "die", "nicht", "war", "ein", "ich", "das"}}, {"fr", {"le", "et", "les", "des", "une", "était", "dans", "qui"}},
        {"it", {"che", "di", "il", "era", "una", "non", "gli", "della"}}, {"es", {"que", "el", "los", "una", "por", "había", "con", "las"}}, {"pt", {"que", "não", "uma", "os", "ele", "para", "com", "mais"}},
        {"nl", {"de", "het", "een", "van", "niet", "was", "zijn", "dat"}}, {"pl", {"się", "nie", "na", "że", "jest", "było", "jak", "to"}}, {"ro", {"și", "nu", "în", "era", "pe", "din", "care", "la"}}, {"tr", {"bir", "ve", "bu", "için", "çok", "değil", "ama", "gibi"}}}

    ''' <summary>Language of a text by its letters and most common words; Greek when there is nothing to go by.</summary>
    Public Function Detect(text As String) As String
        If text.Length > 40000 Then text = text.Substring(text.Length \ 3, 20000)
        Dim gr = 0, lat = 0, cyr = 0
        For Each c In text
            If Greek.IsGreek(c) Then
                gr += 1
            ElseIf Char.IsLetter(c) Then
                If c < ChrW(&H250) Then lat += 1 Else If c >= ChrW(&H400) AndAlso c < ChrW(&H530) Then cyr += 1
            End If
        Next
        If gr >= lat AndAlso gr >= cyr Then Return "el"
        If cyr > lat Then
            If text.Contains("ї") OrElse text.Contains("є") Then Return "uk"
            If text.Contains("ы") OrElse text.Contains("э") Then Return "ru"
            Return "bg"
        End If
        Dim found = Regex.Matches(text.ToLowerInvariant(), "\p{L}+").Select(Function(m) m.Value).GroupBy(Function(w) w).ToDictionary(Function(g) g.Key, Function(g) g.Count())
        Dim best = "en", score = 0
        For Each l In Words
            Dim s = l.Value.Sum(Function(w) If(found.ContainsKey(w), found(w), 0))
            If s > score Then score = s : best = l.Key
        Next
        Return best
    End Function
End Module
