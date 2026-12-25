Imports System.Drawing
Imports System.Text.RegularExpressions
Imports System.Windows.Forms

''' <summary>The characters, with their voice and how many lines they have in the chapter.</summary>
Public Class CastList
    Inherits RowList

    Public Property Lines As Func(Of CastMember, Integer)

    Public Sub New()
        MyBase.New(Dip(46))
    End Sub

    Protected Overrides Sub DrawRow(g As Graphics, r As Rectangle, index As Integer, selected As Boolean)
        Dim c = DirectCast(Items(index), CastMember)
        Dim card = New Rectangle(r.X + Dip(2), r.Y + Dip(1), r.Width - Dip(4), r.Height - Dip(2))
        Dim back = If(selected, Theme.AccentSoft, If(index = HoverRow, Theme.Raised, BackColor))
        If back <> BackColor Then Theme.Fill(g, card, Dip(7), back)
        Icons.Draw(g, If(c.Name = "", "book", "person"), New Rectangle(card.X + Dip(8), card.Y + (card.Height - Dip(18)) \ 2, Dip(18), Dip(18)), If(selected, Theme.Ink, Theme.Dim_))
        Dim x = card.X + Dip(36), n = Lines(c).ToString()
        Dim tw = TextWidth(n, Theme.F(8.5F)) + Dip(4)
        BookList.TextOn(g, DirectionDialog.NameOf_(c.Name), Theme.F(9.5F, True), New Rectangle(x, card.Y + Dip(4), card.Right - x - tw - Dip(12), Dip(20)), Theme.Ink, back)
        BookList.TextOn(g, OwnVoices.Name(c.Voice), Theme.F(8.5F), New Rectangle(x, card.Y + Dip(23), card.Right - x - tw - Dip(12), Dip(18)), Theme.Dim_, back)
        TextRenderer.DrawText(g, n, Theme.F(8.5F), New Rectangle(card.Right - tw - Dip(8), card.Y, tw, card.Height), Theme.Dim_, back, RightText)
    End Sub
End Class

''' <summary>The lines of a chapter: who says them, in what mood, and the words.</summary>
Public Class ActList
    Inherits RowList

    Public Sub New()
        MyBase.New(Dip(66))
        SelectionMode = SelectionMode.MultiExtended
    End Sub

    Protected Overrides Sub DrawRow(g As Graphics, r As Rectangle, index As Integer, selected As Boolean)
        Dim a = DirectCast(Items(index), Act)
        Dim card = New Rectangle(r.X + Dip(2), r.Y + Dip(1), r.Width - Dip(4), r.Height - Dip(2))
        Dim back = If(selected, Theme.AccentSoft, If(index = HoverRow, Theme.Raised, BackColor))
        If back <> BackColor Then Theme.Fill(g, card, Dip(7), back)
        ' speech has a coloured edge, so that a dialogue can be seen at a glance
        If a.Speech Then Theme.Fill(g, New Rectangle(card.X, card.Y + Dip(8), Dip(3), card.Height - Dip(16)), Dip(1), Theme.Accent)
        Dim x = card.X + Dip(12), w = card.Width - Dip(22), who = DirectionDialog.NameOf_(If(a.Speech, a.Who, ""))
        Dim how = If(a.Done, Moods.Name(a.Mood) & " · " & DirectionDialog.LevelName(a.Level), Lang.T("χωρίς σκηνοθεσία", "not directed yet"))
        Dim hw = TextWidth(how, Theme.F(8.5F)) + Dip(4)
        BookList.TextOn(g, who, Theme.F(9, True), New Rectangle(x, card.Y + Dip(4), w - hw - Dip(8), Dip(18)), If(a.Speech, Theme.Ink, Theme.Dim_), back)
        TextRenderer.DrawText(g, how, Theme.F(8.5F), New Rectangle(card.Right - hw - Dip(10), card.Y + Dip(4), hw, Dip(18)), Theme.Dim_, back, RightText)
        TextRenderer.DrawText(g, a.Text, Theme.F(9), New Rectangle(x, card.Y + Dip(23), w, Dip(38)), If(a.Speech, Theme.Ink, Theme.Mix(Theme.Ink, back, 0.2)), back,
                              TextFormatFlags.WordBreak Or TextFormatFlags.EndEllipsis Or TextFormatFlags.TextBoxControl Or TextFormatFlags.NoPrefix)
    End Sub
End Class

''' <summary>
''' What the director suggests: the characters and their voices, and who says each line and how. Works on a copy; the book
''' changes when the window closes with Save, or with Retry, which also asks for the rest to be directed.
''' </summary>
Public Class DirectionDialog
    Inherits DialogBase

    Private Const Narrator As String = "-", NewOne As String = "+"
    Private ReadOnly _book As Book
    Private ReadOnly _acts As New List(Of List(Of Act))
    Private ReadOnly _cast As List(Of CastMember)
    Private ReadOnly _teller As CastMember
    Private ReadOnly _chapter As New Choice, _who As New Choice, _mood As New Choice, _level As New Choice, _voice As New Choice
    Private ReadOnly _people As New CastList, _lines As New ActList
    Private ReadOnly _hintBar As New ThinBar
    Private ReadOnly _hint As Label, _none As Label, _countHead As Label
    Private ReadOnly _hear, _hearVoice, _rename, _rest As Btn
    Private _filling As Boolean
    ''' <summary>Reads lines aloud: the button that was clicked, the lines, the cast and the narrator's voice.</summary>
    Public Property Listen As Action(Of Btn, List(Of Act), List(Of CastMember), String)
    Public Property AddVoice As Func(Of String)

    Public Shared Function NameOf_(who As String) As String
        Return If(who = "", Lang.T("Αφηγητής", "Narrator"), who)
    End Function

    Public Shared Function LevelName(level As Integer) As String
        Return If(Lang.Greek, {"ψιθυριστά", "ήρεμα", "ζωντανά", "έντονα", "κραυγή"}, {"whisper", "calm", "lively", "strong", "shout"})(Math.Clamp(level, 1, 5) - 1)
    End Function

    Private Shared Function CopyOf(a As Act) As Act
        Return New Act With {.Text = a.Text, .Speech = a.Speech, .Paragraph = a.Paragraph, .Who = a.Who, .Mood = a.Mood, .Level = a.Level, .Done = a.Done}
    End Function

    Public Sub New(book As Book, chapter As Integer, narratorVoice As String)
        MyBase.New(Lang.T("Σκηνοθεσία", "Direction"), 960, 660)
        _book = book
        For Each c In book.Chapters : _acts.Add(If(c.Acts Is Nothing, New List(Of Act), Acts.For_(c).Select(Function(a) CopyOf(a)).ToList())) : Next
        _cast = book.Cast.Select(Function(c) New CastMember With {.Name = c.Name, .Sex = c.Sex, .Voice = c.Voice}).ToList()
        _teller = New CastMember With {.Voice = narratorVoice}

        For i = 0 To book.Chapters.Count - 1 : _chapter.Add(i.ToString(), If(book.Chapters(i).Title = "", (i + 1).ToString(), book.Chapters(i).Title)) : Next
        Place(_chapter, 290, 16, 646, 36)
        AddLabel(Lang.T("Χαρακτήρες", "Characters"), 24, 22, 240, 24, False, 10.5F, True)
        Place(_people, 20, 56, 254, 380)
        _people.Lines = Function(c) _acts(At).Where(Function(a) If(a.Speech, a.Who, "") = c.Name).Count()
        AddLabel(Lang.T("Φωνή του χαρακτήρα", "Voice of the character"), 24, 446, 240, 20, True, 9)
        Place(_voice, 24, 468, 200, 36)
        _hearVoice = Place(New Btn("", "play"), 232, 468, 40, 36)
        _rename = Place(New Btn(Lang.T("Μετονομασία", "Rename")), 24, 514, 0, 36)
        Place(_lines, 288, 62, 652, 374)
        _none = AddLabel(Lang.T("Αυτό το κεφάλαιο δεν έχει σκηνοθετηθεί ακόμη.", "This chapter has not been directed yet."), 288, 200, 652, 60, True, 11)
        _none.TextAlign = ContentAlignment.MiddleCenter
        _countHead = AddLabel("", 290, 446, 640, 20, True, 9)
        Place(_who, 290, 468, 200, 36)
        Place(_mood, 498, 468, 150, 36)
        Place(_level, 656, 468, 140, 36)
        _hear = Place(New Btn(Lang.T("Άκουσε", "Listen"), "play"), 0, 468, 0, 36)
        _hear.Left = Dip(936) - _hear.Width
        _hint = AddLabel(Lang.T("Διάλεξε μία ή περισσότερες γραμμές (με Shift ή Ctrl) και άλλαξε ποιος μιλάει και πώς.", "Choose one or more lines (with Shift or Ctrl) and change who speaks and how."), 290, 510, 646, 34, True, 9)
        Place(_hintBar, 290, 550, 646, 6)
        _hintBar.Visible = False
        For Each m In Moods.All : _mood.Add(m.Id, Moods.Name(m.Id)) : Next
        For i = 1 To 5 : _level.Add(i.ToString(), LevelName(i)) : Next

        AddButton(Lang.T("Αποθήκευση", "Save"), Look.Primary, DialogResult.OK)
        AddButton(Lang.T("Άκυρο", "Cancel"), Look.Normal, DialogResult.Cancel)
        _rest = New Btn("", "masks") With {.Top = Dip(12), .Left = Dip(24)}
        Foot.Controls.Add(_rest)
        AddHandler _rest.Click, Sub() Again()

        AddHandler _chapter.Changed, Sub() ShowChapter()
        AddHandler _people.SelectedIndexChanged, Sub() If Not _filling Then ShowPerson()
        AddHandler _lines.SelectedIndexChanged, Sub() If Not _filling Then ShowLine()
        AddHandler _voice.Changed, Sub() VoicePicked()
        AddHandler _rename.Click, Sub() Rename()
        AddHandler _who.Changed, Sub() WhoPicked()
        AddHandler _mood.Changed, Sub() Change(Sub(a) a.Mood = _mood.Value)
        AddHandler _level.Changed, Sub() Change(Sub(a) a.Level = Integer.Parse(_level.Value))
        AddHandler _hear.Click, Sub() Listen?.Invoke(_hear, Chosen(), _cast, _teller.Voice)
        AddHandler _hearVoice.Click, Sub() HearVoice()

        FillVoices()
        FillPeople(_teller)
        ' the chapter of the main window, or the first one that has something to show
        Dim first = Math.Clamp(chapter, 0, book.Chapters.Count - 1)
        If _acts(first).Count = 0 Then first = Math.Max(0, _acts.FindIndex(Function(l) l.Count > 0))
        _chapter.Value = first.ToString()
        ShowChapter()
    End Sub

    Private Function Place(Of T As Control)(c As T, x As Integer, y As Integer, w As Integer, h As Integer) As T
        c.SetBounds(Dip(x), Dip(y), If(w = 0, c.Width, Dip(w)), Dip(h))
        Body.Controls.Add(c)
        Return c
    End Function

    Private ReadOnly Property At As Integer
        Get
            Return If(_chapter.Value = "", 0, Integer.Parse(_chapter.Value))
        End Get
    End Property

    Private Function Chosen() As List(Of Act)
        Return _lines.SelectedIndices.Cast(Of Integer)().OrderBy(Function(i) i).Select(Function(i) DirectCast(_lines.Items(i), Act)).ToList()
    End Function

    Private Function Person() As CastMember
        Return If(_people.SelectedIndex < 0, _teller, DirectCast(_people.Items(_people.SelectedIndex), CastMember))
    End Function

    ''' <param name="share">For the bar; not a number hides it.</param>
    Public Sub Hint(text As String, share As Double)
        If _hint.Text <> text Then _hint.Text = text
        _hintBar.Visible = Not Double.IsNaN(share)
        If _hintBar.Visible Then _hintBar.Share = share
    End Sub

    ' ---------- showing ----------

    Private Function Missing() As Boolean
        Return Enumerable.Range(0, _acts.Count).Any(Function(i) _book.Chapters(i).Include AndAlso (_acts(i).Count = 0 OrElse _acts(i).Any(Function(a) Not a.Done)))
    End Function

    Private Sub ShowChapter()
        _filling = True
        _lines.BeginUpdate()
        _lines.ClearSelected()
        _lines.Items.Clear()
        For Each a In _acts(At) : _lines.Items.Add(a) : Next
        _lines.EndUpdate()
        If _lines.Items.Count > 0 Then _lines.SelectedIndex = 0
        ' Visible reads as False while the window is not shown yet
        Dim some = _lines.Items.Count > 0
        _lines.Visible = some
        _none.Visible = Not some
        _filling = False
        _rest.Text = If(Missing(), Lang.T("Σκηνοθεσία των υπολοίπων", "Direct the rest"), Lang.T("Ξανά από την αρχή", "Start over"))
        _rest.Fit()
        _people.Invalidate()
        ShowLine()
    End Sub

    Private Sub FillVoices()
        _filling = True
        _voice.Clear()
        For Each v In Voice.Ids.Concat(OwnVoices.List()) : _voice.Add(v, OwnVoices.Name(v)) : Next
        _voice.Add(NewOne, Lang.T("Προσθήκη δικής σου φωνής…", "Add your own voice…"))
        _filling = False
    End Sub

    Private Sub FillPeople(chosen As CastMember)
        _filling = True
        Dim order = _cast.OrderByDescending(Function(c) _acts.Sum(Function(l) l.Where(Function(a) a.Speech AndAlso a.Who = c.Name).Count())).ToList()
        _people.BeginUpdate()
        _people.Empty()
        _people.Items.Add(_teller)
        For Each c In order : _people.Items.Add(c) : Next
        _people.SelectedItem = chosen
        _people.EndUpdate()
        _who.Clear()
        _who.Add(Narrator, NameOf_(""))
        For Each c In order : _who.Add(c.Name, c.Name) : Next
        _who.Add(NewOne, Lang.T("Νέος χαρακτήρας…", "New character…"))
        _filling = False
        ShowPerson()
    End Sub

    Private Sub ShowPerson()
        _voice.Value = Person().Voice
        _rename.Enabled = Person() IsNot _teller
    End Sub

    Private Sub ShowLine()
        Dim l = Chosen()
        For Each b In {CType(_who, Btn), _mood, _level, _hear} : b.Enabled = l.Count > 0 : Next
        _countHead.Text = If(l.Count > 1, Lang.T($"{l.Count} γραμμές", $"{l.Count} lines"), Lang.T("Ποιος μιλάει, διάθεση και ένταση", "Who speaks, mood and strength"))
        If l.Count = 0 Then Return
        _who.Value = If(l(0).Speech AndAlso l(0).Who <> "", l(0).Who, Narrator)
        _mood.Value = l(0).Mood
        _level.Value = l(0).Level.ToString()
    End Sub

    ' ---------- changing ----------

    Private Sub Change(what As Action(Of Act))
        For Each a In Chosen()
            what(a)
            a.Done = True
        Next
        _lines.Invalidate()
        _people.Invalidate()
    End Sub

    Private Sub WhoPicked()
        Dim name = _who.Value
        If name = NewOne Then
            name = AskName("")
            If name = "" OrElse name = Narrator OrElse name = NewOne Then ShowLine() : Return
            If Not _cast.Any(Function(c) c.Name = name) Then
                ' a Greek name that ends in α, η or ω is mostly a woman's
                _cast.Add(New CastMember With {.Name = name, .Sex = If(Regex.IsMatch(name.Split(" "c)(0), "[αάηήωώa]$"), "f", "m")})
                Director.GiveVoices(_cast, _teller.Voice)
            End If
        End If
        Change(Sub(a)
                   a.Speech = name <> Narrator
                   a.Who = If(a.Speech, name, "")
               End Sub)
        FillPeople(If(_cast.FirstOrDefault(Function(c) c.Name = name), _teller))
        ShowLine()
    End Sub

    Private Function AskName(old As String) As String
        Using d As New RenameDialog(old, Lang.T("Όνομα χαρακτήρα", "Name of the character"))
            Return If(d.ShowDialog(Me) = DialogResult.OK, d.Value, "")
        End Using
    End Function

    ''' <summary>A name that exists already joins the two characters: the director sometimes sees one person as two.</summary>
    Private Sub Rename()
        Dim c = Person()
        If c Is _teller Then Return
        Dim name = AskName(c.Name)
        If name = "" OrElse name = c.Name OrElse name = Narrator OrElse name = NewOne Then Return
        RenameTo(c, name)
    End Sub

    Friend Sub RenameTo(c As CastMember, name As String)
        Dim other = _cast.FirstOrDefault(Function(x) x IsNot c AndAlso x.Name = name)
        For Each a In _acts.SelectMany(Function(l) l).Where(Function(x) x.Who = c.Name) : a.Who = name : Next
        If other IsNot Nothing Then _cast.Remove(c) Else c.Name = name
        FillPeople(If(other, c))
        _lines.Invalidate()
        ShowLine()
    End Sub

    Private Sub VoicePicked()
        Dim v = _voice.Value
        If v = NewOne Then
            v = AddVoice?.Invoke()
            FillVoices()
            If v = "" Then ShowPerson() : Return
        End If
        Person().Voice = v
        ShowPerson()
        _people.Invalidate()
    End Sub

    Private Sub HearVoice()
        Dim c = Person()
        Dim a = _acts(At).FirstOrDefault(Function(x) If(x.Speech, x.Who, "") = c.Name AndAlso x.Text.Length > 25)
        If a Is Nothing Then a = _acts.SelectMany(Function(l) l).FirstOrDefault(Function(x) If(x.Speech, x.Who, "") = c.Name)
        If a IsNot Nothing Then Listen?.Invoke(_hearVoice, New List(Of Act) From {a}, _cast, _teller.Voice)
    End Sub

    Private Sub Again()
        If Not Missing() Then
            If Not MsgDialog.Ask(Me, Lang.T("Ξανά από την αρχή;", "Start over?"), Lang.T("Οι αλλαγές σου σε ρόλους και διαθέσεις θα χαθούν.", "Your changes to roles and moods will be lost."), Lang.T("Ξανά", "Start over"), True) Then Return
            For i = 0 To _acts.Count - 1 : If _book.Chapters(i).Include Then _acts(i).Clear()
            Next
            _cast.RemoveAll(Function(c) Not _acts.Any(Function(l) l.Any(Function(a) a.Who = c.Name)))
        End If
        DialogResult = DialogResult.Retry
    End Sub

    ' ---------- for the self-test ----------

    Friend Sub TestPick(from As Integer, last As Integer)
        _lines.ClearSelected()
        For i = from To Math.Min(last, _lines.Items.Count - 1) : _lines.SetSelected(i, True) : Next
    End Sub
    Friend Function TestCast(name As String) As CastMember
        Return _cast.FirstOrDefault(Function(c) c.Name = name)
    End Function
    Friend Sub TestChapter(i As Integer)
        _chapter.Value = i.ToString()
        ShowChapter()
    End Sub

    ''' <summary>Puts the changes into the book. Gives back the voice of the narrator.</summary>
    Public Function Apply() As String
        For i = 0 To _acts.Count - 1 : _book.Chapters(i).Acts = If(_acts(i).Count = 0, Nothing, _acts(i)) : Next
        _book.Cast = _cast
        Return _teller.Voice
    End Function
End Class
