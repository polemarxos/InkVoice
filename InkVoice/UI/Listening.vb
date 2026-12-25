Imports System.Drawing
Imports System.Windows.Forms

''' <summary>A thin bar that fills up, or runs back and forth when nobody knows how long something takes.</summary>
Public Class ThinBar
    Inherits Control

    Private _share As Double
    ''' <summary>0 to 1, or a negative number for "not known".</summary>
    Public Property Share As Double
        Get
            Return _share
        End Get
        Set(value As Double)
            _share = value
            Invalidate()
        End Set
    End Property

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        SetStyle(ControlStyles.Selectable, False)
        TabStop = False
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        e.Graphics.Clear(Parent.BackColor)
        Dim r = Height \ 2
        Theme.Fill(e.Graphics, ClientRectangle, r, Theme.Hover)
        If _share < 0 Then
            Dim part = Width \ 4, way = (Environment.TickCount64 Mod 2400) / 1200.0
            Theme.Fill(e.Graphics, New Rectangle(CInt((Width - part) * If(way > 1, 2 - way, way)), 0, part, Height), r, Theme.Accent)
        ElseIf _share > 0 Then
            Theme.Fill(e.Graphics, New Rectangle(0, 0, Math.Max(Height, CInt(Width * Math.Min(1, _share))), Height), r, Theme.Accent)
        End If
    End Sub
End Class

''' <summary>What happens between the click on Listen and the sound. Filled in by the threads that do the work, read by the window.</summary>
Public Class Listening
    Private ReadOnly _gate As New Object
    Private _checking As Double = -1, _shares As Double() = {}, _tries As Integer() = {}, _next As Integer
    Private _playing As Integer = -1, _seconds As Double
    Private ReadOnly _clock As New Stopwatch
    Private ReadOnly _live As Boolean

    Public Sub New(live As Boolean)
        _live = live
    End Sub

    ''' <summary>The voice opens (0) or checks the card (1).</summary>
    Public Sub Prepare(what As Integer, share As Double)
        SyncLock _gate : _checking = If(what = 1, share, -1) : End SyncLock
    End Sub

    Public Sub Lines(count As Integer)
        SyncLock _gate : ReDim _shares(count - 1), _tries(count - 1) : End SyncLock
    End Sub

    Public Sub Line(i As Integer, attempt As Integer, share As Double)
        SyncLock _gate
            If i >= _shares.Length Then Return
            _shares(i) = share
            _tries(i) = attempt
            _checking = -1
        End SyncLock
    End Sub

    ''' <summary>The next line that will be heard.</summary>
    Public Sub Waiting(i As Integer)
        SyncLock _gate : _next = i : _playing = -1 : End SyncLock
    End Sub

    Public Sub Playing(i As Integer, seconds As Double)
        SyncLock _gate : _playing = i : _seconds = seconds : _clock.Restart() : End SyncLock
    End Sub

    ''' <summary>In words, and how much is done (negative: not known).</summary>
    Public Function Now() As (Text As String, Share As Double)
        SyncLock _gate
            Dim n = Math.Max(1, _shares.Length)
            If _playing >= 0 Then Return (Lang.T("Παίζει", "Playing") & If(n > 1, Lang.T($" η γραμμή {_playing + 1} από {n}", $" line {_playing + 1} of {n}"), ""), Math.Min(1, _clock.Elapsed.TotalSeconds / Math.Max(0.1, _seconds)))
            If _checking >= 0 Then Return (Lang.T("Έλεγχος της κάρτας γραφικών, μόνο την πρώτη φορά: ", "Checking the graphics card, only the first time: ") & Percent(_checking), _checking)
            If Not _live Then Return (Lang.T("Ετοιμάζεται ο ήχος…", "Making the sound…"), -1)
            If _next >= _shares.Length OrElse _shares(_next) <= 0 Then Return (Lang.T("Φορτώνει η ζωντανή φωνή…", "Loading the live voice…"), -1)
            Dim s = _shares(_next)
            Return (Lang.T($"Ετοιμάζεται η γραμμή {_next + 1} από {n}: ", $"Making line {_next + 1} of {n}: ") & Percent(s) & If(_tries(_next) > 0, Lang.T($" (προσπάθεια {_tries(_next) + 1})", $" (try {_tries(_next) + 1})"), ""), s)
        End SyncLock
    End Function

    Private Shared Function Percent(share As Double) As String
        Return $"{Math.Clamp(share, 0, 1) * 100:0}%"
    End Function
End Class
