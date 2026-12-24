Imports System.Drawing
Imports System.Runtime.InteropServices
Imports System.Windows.Forms

''' <summary>How much memory the graphics card and the computer are using now.</summary>
Public Module Usage
    <StructLayout(LayoutKind.Sequential)>
    Private Structure MemoryStatus
        Public Size, Load As UInteger
        Public Total, Free, TotalPage, FreePage, TotalVirtual, FreeVirtual, Extended As ULong
    End Structure
    <StructLayout(LayoutKind.Explicit, Size:=16)>
    Private Structure CounterValue
        <FieldOffset(0)> Public Status As UInteger
        <FieldOffset(8)> Public Large As Long
    End Structure

    Private Declare Function GlobalMemoryStatusEx Lib "kernel32" (ByRef m As MemoryStatus) As Boolean
    Private Declare Unicode Function PdhOpenQueryW Lib "pdh" (source As String, user As IntPtr, ByRef query As IntPtr) As Integer
    Private Declare Unicode Function PdhAddEnglishCounterW Lib "pdh" (query As IntPtr, path As String, user As IntPtr, ByRef counter As IntPtr) As Integer
    Private Declare Function PdhCollectQueryData Lib "pdh" (query As IntPtr) As Integer
    Private Declare Function PdhGetFormattedCounterValue Lib "pdh" (counter As IntPtr, format As Integer, kind As IntPtr, ByRef value As CounterValue) As Integer
    Private Declare Function PdhCloseQuery Lib "pdh" (query As IntPtr) As Integer

    ''' <summary>Bytes in use and in total, or zeros.</summary>
    Public Function Ram() As (Used As Long, Total As Long)
        Dim m As New MemoryStatus With {.Size = CUInt(Marshal.SizeOf(Of MemoryStatus)())}
        If Not GlobalMemoryStatusEx(m) Then Return (0, 0)
        Return (CLng(m.Total - m.Free), CLng(m.Total))
    End Function

    Public Function Own() As Long
        Using p = Process.GetCurrentProcess() : Return p.WorkingSet64 : End Using
    End Function

    ''' <summary>For the pictures of the self-test.</summary>
    Public Property Pretend As Long

    Private _query, _counter As IntPtr
    Private _of As String
    Private _broken As Boolean

    ''' <summary>Memory of the card that all programs use together, as the Task Manager shows it; -1 when Windows can't tell.</summary>
    Public Function Card(g As GpuInfo) As Long
        If Pretend > 0 Then Return Pretend
        If _broken OrElse g Is Nothing Then Return -1
        Try
            Dim name = $"\GPU Adapter Memory(luid_0x{g.LuidHigh:X8}_0x{g.LuidLow:X8}_phys_0)\Dedicated Usage"
            If _of <> name Then
                If _query <> IntPtr.Zero Then PdhCloseQuery(_query)
                _query = IntPtr.Zero
                _of = name
                If PdhOpenQueryW(Nothing, IntPtr.Zero, _query) <> 0 OrElse PdhAddEnglishCounterW(_query, name, IntPtr.Zero, _counter) <> 0 Then _broken = True : Return -1
            End If
            Dim v As CounterValue
            If PdhCollectQueryData(_query) <> 0 OrElse PdhGetFormattedCounterValue(_counter, &H400, IntPtr.Zero, v) <> 0 OrElse v.Status > 1 Then Return -1
            Return v.Large
        Catch ex As Exception When TypeOf ex Is DllNotFoundException OrElse TypeOf ex Is EntryPointNotFoundException
            _broken = True
            Return -1
        End Try
    End Function
End Module

''' <summary>One line at the bottom of the window: graphics memory, memory, and the models that are loaded.</summary>
Public Class Meter
    Inherits Control

    Private _parts As New List(Of (Label As String, Text As String, Share As Double))
    Private _models As String = ""

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        SetStyle(ControlStyles.Selectable, False)
        TabStop = False
        Font = Theme.F(8.5F)
    End Sub

    Public Sub Read(card As GpuInfo)
        Dim parts As New List(Of (String, String, Double))
        If card IsNot Nothing Then
            Dim used = Usage.Card(card)
            parts.Add((Lang.T("Μνήμη κάρτας", "VRAM"), If(used < 0, "", Gb(used) & Lang.T(" από ", " of ")) & Gb(card.VramBytes) & " GB", If(used < 0, -1, used / Math.Max(1.0, card.VramBytes))))
        End If
        Dim r = Usage.Ram()
        If r.Total > 0 Then parts.Add(("RAM", $"{Gb(r.Used)}{Lang.T(" από ", " of ")}{Gb(r.Total)} GB (InkVoice {Gb(Usage.Own())})", r.Used / r.Total))
        Dim all = InUse.List()
        Dim models = Lang.T("Φορτωμένα: ", "Loaded: ") & If(all.Count = 0, Lang.T("κανένα μοντέλο", "no model"), String.Join(", ", all))
        If models = _models AndAlso parts.SequenceEqual(_parts) Then Return
        _parts = parts
        _models = models
        Text = String.Join("  ", parts.Select(Function(p) p.Item1 & " " & p.Item2)) & "  " & models
        Invalidate()
    End Sub

    Private Shared Function Gb(bytes As Long) As String
        Return (bytes / (1L << 30)).ToString("0.0")
    End Function

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        e.Graphics.Clear(Parent.BackColor)
        Const Flags As TextFormatFlags = TextFormatFlags.NoPrefix Or TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPadding
        Dim x = 0
        For Each p In _parts
            Dim w = TextWidth(p.Label, Font)
            TextRenderer.DrawText(e.Graphics, p.Label, Font, New Rectangle(x, 0, w, Height), Theme.Dim_, Flags)
            x += w + Dip(8)
            If p.Share >= 0 Then
                Dim bar As New Rectangle(x, (Height - Dip(6)) \ 2, Dip(56), Dip(6))
                Theme.Fill(e.Graphics, bar, Dip(3), Theme.Hover)
                Dim full = Math.Max(Dip(6), CInt(bar.Width * Math.Clamp(p.Share, 0, 1)))
                Theme.Fill(e.Graphics, New Rectangle(bar.X, bar.Y, full, bar.Height), Dip(3), If(p.Share > 0.92, Color.FromArgb(230, 120, 80), Theme.Accent))
                x += bar.Width + Dip(8)
            End If
            w = TextWidth(p.Text, Font)
            TextRenderer.DrawText(e.Graphics, p.Text, Font, New Rectangle(x, 0, w, Height), Theme.Ink, Flags)
            x += w + Dip(22)
        Next
        If Width - x > Dip(60) Then TextRenderer.DrawText(e.Graphics, _models, Font, New Rectangle(x, 0, Width - x, Height), Theme.Dim_, Flags)
    End Sub
End Class
