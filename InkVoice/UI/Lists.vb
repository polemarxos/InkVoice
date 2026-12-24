Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.IO
Imports System.Windows.Forms

''' <summary>A list that draws its own rows, without flicker.</summary>
Public MustInherit Class RowList
    Inherits ListBox

    Private _hover As Integer = -1

    Protected Sub New(rowHeight As Integer)
        DrawMode = DrawMode.OwnerDrawFixed
        BorderStyle = BorderStyle.None
        IntegralHeight = False
        ItemHeight = rowHeight
        BackColor = Theme.Panel
        ForeColor = Theme.Ink
        Font = Theme.F(9.5F)
    End Sub

    Protected ReadOnly Property HoverRow As Integer
        Get
            Return _hover
        End Get
    End Property

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        Theme.Native(Me)
    End Sub

    Protected MustOverride Sub DrawRow(g As Graphics, r As Rectangle, index As Integer, selected As Boolean)

    Protected Overrides Sub OnDrawItem(e As DrawItemEventArgs)
        If e.Index < 0 OrElse e.Index >= Items.Count OrElse e.Bounds.Width <= 0 Then Return
        ' text on a plain bitmap looks right only on a filled background, so the row is filled first
        Using b As New Bitmap(e.Bounds.Width, e.Bounds.Height), g = Graphics.FromImage(b)
            g.Clear(BackColor)
            DrawRow(g, New Rectangle(Point.Empty, b.Size), e.Index, (e.State And DrawItemState.Selected) <> 0)
            e.Graphics.DrawImageUnscaled(b, e.Bounds.Location)
        End Using
    End Sub

    Protected Overrides Sub WndProc(ByRef m As Message)
        ' WM_ERASEBKGND: only the part below the last row
        If m.Msg = &H14 AndAlso Items.Count > 0 Then
            Dim last = GetItemRectangle(Items.Count - 1)
            If last.Bottom < ClientSize.Height Then
                Using g = Graphics.FromHdc(m.WParam), b As New SolidBrush(BackColor)
                    g.FillRectangle(b, 0, Math.Max(0, last.Bottom), ClientSize.Width, ClientSize.Height)
                End Using
            End If
            m.Result = CType(1, IntPtr)
            Return
        End If
        MyBase.WndProc(m)
    End Sub

    ''' <summary>Takes the selection away first: the list otherwise points to a row that is gone.</summary>
    Public Sub Empty()
        If Items.Count > 0 Then SelectedIndex = -1
        Items.Clear()
    End Sub

    Public Sub Redraw(index As Integer)
        If index >= 0 AndAlso index < Items.Count AndAlso IsHandleCreated Then Invalidate(GetItemRectangle(index))
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        Dim i = IndexFromPoint(e.Location)
        If i >= 0 AndAlso i < Items.Count AndAlso Not GetItemRectangle(i).Contains(e.Location) Then i = -1
        If i <> _hover Then
            Dim old = _hover
            _hover = i
            Redraw(old) : Redraw(i)
        End If
        MyBase.OnMouseMove(e)
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        Dim old = _hover
        _hover = -1
        Redraw(old)
        MyBase.OnMouseLeave(e)
    End Sub

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        Invalidate()
    End Sub
End Class

''' <summary>The books, with their cover, state and progress.</summary>
Public Class BookList
    Inherits RowList

    Private ReadOnly _covers As New Dictionary(Of Book, Image)
    Public Event RemoveClicked(j As Job)

    Public Sub New()
        MyBase.New(Dip(84))
    End Sub

    Private Function CoverOf(j As Job) As Image
        If j.Book Is Nothing Then Return Nothing
        Dim i As Image = Nothing
        If _covers.TryGetValue(j.Book, i) Then Return i
        i = Pictures.Small(j.Book.Cover, Dip(44), Dip(62))
        _covers(j.Book) = i
        Return i
    End Function

    Private Shared Function CloseRect(r As Rectangle) As Rectangle
        Return New Rectangle(r.Right - Dip(32), r.Y + Dip(8), Dip(20), Dip(20))
    End Function

    Protected Overrides Sub DrawRow(g As Graphics, r As Rectangle, index As Integer, selected As Boolean)
        Dim j = DirectCast(Items(index), Job)
        Dim card = New Rectangle(r.X + Dip(6), r.Y + Dip(3), r.Width - Dip(12), r.Height - Dip(6))
        Dim back = If(selected, Theme.AccentSoft, If(index = HoverRow, Theme.Raised, BackColor))
        If back <> BackColor Then Theme.Fill(g, card, Dip(8), back)
        Dim c = CoverOf(j), box = New Rectangle(card.X + Dip(8), card.Y + Dip(8), Dip(44), Dip(62))
        Pictures.Draw(g, c, box, j.Name())
        Dim x = box.Right + Dip(12), w = card.Right - x - Dip(10)
        Dim closing = index = HoverRow
        TextOn(g, j.Name(), Theme.F(9.5F, True), New Rectangle(x, card.Y + Dip(7), w - If(closing, Dip(22), 0), Dip(20)), Theme.Ink, back)
        Dim author = If(j.Book?.Author, "")
        If author = "" Then author = Path.GetExtension(j.Files(0)).TrimStart("."c).ToUpperInvariant() & If(j.Files.Count > 1, Lang.T($" · {j.Files.Count} σελίδες", $" · {j.Files.Count} pages"), "")
        TextOn(g, author, Theme.F(8.5F), New Rectangle(x, card.Y + Dip(27), w, Dip(18)), Theme.Dim_, back)
        Dim line = "", ink = Theme.Dim_, bar = -1.0
        Select Case j.State
            Case JobState.Added : line = Lang.T("Στη σειρά για άνοιγμα", "Waiting to open")
            Case JobState.Opening : line = If(j.Detail = "", Lang.T("Άνοιγμα…", "Opening…"), j.Detail) : bar = j.Fraction
            Case JobState.Ready : line = Lang.T($"Έτοιμο για μετατροπή · {j.Book.Chapters.Where(Function(q) q.Include).Count()} κεφ.", $"Ready to convert · {j.Book.Chapters.Where(Function(q) q.Include).Count()} ch.")
            Case JobState.Waiting : line = Lang.T("Σε αναμονή", "Waiting")
            Case JobState.Working : line = $"{Math.Floor(j.Fraction * 100)}%" & If(j.Left >= 0, Lang.T(" · απομένουν ", " · left ") & Fmt.Time(j.Left), "") : ink = Theme.Ink : bar = j.Fraction
            Case JobState.Done : line = Lang.T("Ολοκληρώθηκε", "Done") : ink = If(Theme.Dark, Color.FromArgb(110, 214, 160), Color.FromArgb(20, 120, 70))
            Case JobState.Failed : line = j.Message : ink = Theme.Danger
        End Select
        Dim y = card.Y + Dip(47), tx = x
        If j.State = JobState.Done Then Icons.Draw(g, "check", New Rectangle(x, y + Dip(2), Dip(14), Dip(14)), ink) : tx += Dip(18)
        If j.State = JobState.Failed Then Icons.Draw(g, "warning", New Rectangle(x, y + Dip(2), Dip(14), Dip(14)), ink) : tx += Dip(18)
        TextOn(g, line, Theme.F(8.5F), New Rectangle(tx, y, card.Right - tx - Dip(10), Dip(18)), ink, back)
        If bar >= 0 Then
            Dim t = New Rectangle(x, card.Bottom - Dip(10), w, Dip(4))
            Theme.Fill(g, t, Dip(2), Theme.Hover)
            Theme.Fill(g, New Rectangle(t.X, t.Y, Math.Max(Dip(4), CInt(t.Width * Math.Clamp(bar, 0, 1))), t.Height), Dip(2), Theme.Accent)
        End If
        If closing Then Icons.Draw(g, "close", New Rectangle(card.Right - Dip(24), card.Y + Dip(9), Dip(14), Dip(14)), Theme.Dim_)
    End Sub

    Friend Shared Sub TextOn(g As Graphics, t As String, f As Font, r As Rectangle, ink As Color, back As Color)
        TextRenderer.DrawText(g, t, f, r, ink, back, LeftText)
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        Dim i = IndexFromPoint(e.Location)
        If e.Button = MouseButtons.Left AndAlso i >= 0 AndAlso i < Items.Count AndAlso Rectangle.Inflate(CloseRect(GetItemRectangle(i)), Dip(4), Dip(4)).Contains(e.Location) Then
            RaiseEvent RemoveClicked(DirectCast(Items(i), Job))
            Return
        End If
        ' the right button chooses the row too, for its menu
        If e.Button = MouseButtons.Right AndAlso i >= 0 AndAlso i < Items.Count AndAlso GetItemRectangle(i).Contains(e.Location) Then SelectedIndex = i
        MyBase.OnMouseDown(e)
    End Sub
End Class

''' <summary>The chapters of a book, with a tick for those that will be read.</summary>
Public Class ChapterList
    Inherits RowList

    Public Property Options As Func(Of MakeOptions)
    Public Property Locked As Boolean
    Public Event Ticked As EventHandler

    Public Sub New()
        MyBase.New(Dip(40))
    End Sub

    Protected Overrides Sub DrawRow(g As Graphics, r As Rectangle, index As Integer, selected As Boolean)
        Dim c = DirectCast(Items(index), Chapter)
        Dim card = New Rectangle(r.X + Dip(4), r.Y + Dip(1), r.Width - Dip(8), r.Height - Dip(2))
        Dim back = If(selected, Theme.AccentSoft, If(index = HoverRow, Theme.Raised, BackColor))
        If back <> BackColor Then Theme.Fill(g, card, Dip(7), back)
        Dim box = New Rectangle(card.X + Dip(9), card.Y + (card.Height - Dip(18)) \ 2, Dip(18), Dip(18))
        Theme.Fill(g, box, Dip(5), If(c.Include, Theme.Accent, Theme.Hover))
        If c.Include Then Icons.Draw(g, "check", Rectangle.Inflate(box, -Dip(2), -Dip(2)), Color.White) Else Theme.Border(g, box, Dip(5), Theme.Dim_)
        Dim length = Fmt.Time(Estimate.Audio(c.Text.Length + c.Title.Length, Options()()))
        Dim tw = TextWidth(length, Theme.F(8.5F)) + Dip(4)
        Dim ink = If(c.Include, Theme.Ink, Theme.Dim_)
        BookList.TextOn(g, If(c.Title = "", Lang.T("(χωρίς τίτλο)", "(no title)"), c.Title), Theme.F(9.5F), New Rectangle(box.Right + Dip(10), card.Y, card.Right - box.Right - Dip(28) - tw, card.Height), ink, back)
        TextRenderer.DrawText(g, length, Theme.F(8.5F), New Rectangle(card.Right - tw - Dip(8), card.Y, tw, card.Height), Theme.Dim_, back, RightText)
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        Dim i = IndexFromPoint(e.Location)
        If e.Button = MouseButtons.Left AndAlso i >= 0 AndAlso i < Items.Count AndAlso GetItemRectangle(i).Contains(e.Location) AndAlso e.X < Dip(36) Then
            Toggle(i)
            Return
        End If
        MyBase.OnMouseDown(e)
    End Sub

    Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
        If e.KeyCode = Keys.Space AndAlso SelectedIndex >= 0 Then Toggle(SelectedIndex) : e.Handled = True : e.SuppressKeyPress = True
        MyBase.OnKeyDown(e)
    End Sub

    Private Sub Toggle(i As Integer)
        If Locked Then Return
        Dim c = DirectCast(Items(i), Chapter)
        c.Include = Not c.Include
        Redraw(i)
        RaiseEvent Ticked(Me, EventArgs.Empty)
    End Sub
End Class

Public Module Pictures
    ''' <summary>A small copy of a cover, or Nothing when Windows can't read it.</summary>
    Public Function Small(data As Byte(), w As Integer, h As Integer) As Image
        If data Is Nothing OrElse data.Length < 100 Then Return Nothing
        Try
            Using ms As New MemoryStream(data), src = Image.FromStream(ms)
                Dim k = Math.Max(w / CDbl(src.Width), h / CDbl(src.Height))
                Dim b As New Bitmap(w, h)
                Using g = Graphics.FromImage(b)
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality
                    Dim ww = CSng(src.Width * k), hh = CSng(src.Height * k)
                    g.DrawImage(src, (w - ww) / 2, (h - hh) / 2, ww, hh)
                End Using
                Return b
            End Using
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    Public Sub Draw(g As Graphics, cover As Image, box As Rectangle, name As String)
        If cover IsNot Nothing Then
            Dim old = g.SmoothingMode
            Using p = Theme.Round(box, Dip(4)), b As New TextureBrush(cover)
                g.SmoothingMode = SmoothingMode.AntiAlias
                b.TranslateTransform(box.X, box.Y)
                g.FillPath(b, p)
            End Using
            g.SmoothingMode = old
            Return
        End If
        Theme.Fill(g, box, Dip(4), Theme.Hover)
        Dim s = Math.Min(box.Width, box.Height) \ 2
        Icons.Draw(g, "book", New Rectangle(box.X + (box.Width - s) \ 2, box.Y + (box.Height - s) \ 2, s, s), Theme.Dim_)
    End Sub
End Module
