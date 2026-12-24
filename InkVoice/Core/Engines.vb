Imports System.IO
Imports System.Runtime.InteropServices

''' <summary>ONNX Runtime and DirectML come with the app.</summary>
Public Module Engines
    Private _ready As Boolean
    Private ReadOnly _gate As New Object

    ''' <summary>Loads both by full path: Windows has older copies of its own in System32.</summary>
    Public Sub UseOnnx()
        SyncLock _gate
            If _ready Then Return
            _ready = True
            If Not OperatingSystem.IsWindows() Then Return
            Dim dirs = If(TryCast(AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES"), String), "").Split(Path.PathSeparator).Append(AppContext.BaseDirectory).Where(Function(d) d <> "").ToList()
            For Each n In {"DirectML.dll", "onnxruntime.dll"}
                Dim f = dirs.Select(Function(d) Path.Combine(d, n)).FirstOrDefault(Function(x) File.Exists(x))
                If f Is Nothing Then Log.Write(n & " was not found next to the app") : Continue For
                Dim h As IntPtr
                If Not NativeLibrary.TryLoad(f, h) Then Log.Write(n & " could not be loaded")
            Next
        End SyncLock
    End Sub
End Module

Public Class GpuInfo
    Public Property Index As Integer
    Public Property Name As String
    Public Property VramBytes As Long
    Public Property LuidLow As UInteger
    Public Property LuidHigh As Integer

    Public ReadOnly Property VramGb As Double
        Get
            Return VramBytes / (1L << 30)
        End Get
    End Property
End Class

''' <summary>Lists the graphics cards in the order DirectML numbers them.</summary>
Public Module Gpu
    ''' <summary>For tests on computers without a card: puts Windows' own software card in place of a real one.</summary>
    Public Property Stand As Action(Of Microsoft.ML.OnnxRuntime.SessionOptions)

    ''' <summary>For tests: the memory of a "card" that is the processor.</summary>
    Public Property OnProcessor As Boolean

    Public Sub Attach(options As Microsoft.ML.OnnxRuntime.SessionOptions, card As GpuInfo)
        If OnProcessor Then Return
        If Stand IsNot Nothing Then Stand.Invoke(options) Else options.AppendExecutionProvider_DML(card.Index)
    End Sub

    <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
    Private Structure AdapterDesc
        <MarshalAs(UnmanagedType.ByValTStr, SizeConst:=128)> Public Description As String
        Public VendorId As UInteger
        Public DeviceId As UInteger
        Public SubSysId As UInteger
        Public Revision As UInteger
        Public DedicatedVideo As UIntPtr
        Public DedicatedSystem As UIntPtr
        Public SharedSystem As UIntPtr
        Public LuidLow As UInteger
        Public LuidHigh As Integer
        Public Flags As UInteger
    End Structure

    Private Declare Function CreateDXGIFactory1 Lib "dxgi" (ByRef riid As Guid, ByRef factory As IntPtr) As Integer

    <UnmanagedFunctionPointer(CallingConvention.StdCall)>
    Private Delegate Function EnumAdapters1Fn(this As IntPtr, index As UInteger, ByRef adapter As IntPtr) As Integer
    <UnmanagedFunctionPointer(CallingConvention.StdCall)>
    Private Delegate Function GetDesc1Fn(this As IntPtr, ByRef desc As AdapterDesc) As Integer

    Private Function Method(Of TFn)(obj As IntPtr, slot As Integer) As TFn
        Dim table = Marshal.ReadIntPtr(obj)
        Return Marshal.GetDelegateForFunctionPointer(Of TFn)(Marshal.ReadIntPtr(table, slot * IntPtr.Size))
    End Function

    Private _list As List(Of GpuInfo)

    Public Function List() As List(Of GpuInfo)
        If _list IsNot Nothing Then Return _list
        Dim res As New List(Of GpuInfo)
        Dim factory As IntPtr
        Try
            Dim iid As New Guid("770aae78-f26f-4dba-a829-253c83d1b387")
            If CreateDXGIFactory1(iid, factory) >= 0 AndAlso factory <> IntPtr.Zero Then
                Dim enumFn = Method(Of EnumAdapters1Fn)(factory, 12)
                For i = 0 To 15
                    Dim ad As IntPtr
                    If enumFn(factory, CUInt(i), ad) < 0 Then Exit For
                    Try
                        Dim d As New AdapterDesc
                        If Method(Of GetDesc1Fn)(ad, 10)(ad, d) >= 0 Then
                            ' flag 2 = software adapter (Microsoft Basic Render Driver)
                            If (d.Flags And 2UI) = 0 AndAlso d.VendorId <> &H1414UI Then
                                res.Add(New GpuInfo With {.Index = i, .Name = d.Description.Trim(), .VramBytes = CLng(d.DedicatedVideo.ToUInt64()), .LuidLow = d.LuidLow, .LuidHigh = d.LuidHigh})
                            End If
                        End If
                    Finally
                        Marshal.Release(ad)
                    End Try
                Next
            End If
        Catch ex As Exception
            Log.Write("Could not list the graphics cards", ex)
        Finally
            If factory <> IntPtr.Zero Then Marshal.Release(factory)
        End Try
        _list = res
        Return res
    End Function

    ''' <summary>The chosen card, the one with the most memory for "auto", or Nothing for the CPU.</summary>
    Public Function Choose(setting As String) As GpuInfo
        If setting = "cpu" Then Return Nothing
        Dim all = List()
        If setting IsNot Nothing AndAlso setting.StartsWith("gpu:") Then
            Dim hit = all.FirstOrDefault(Function(g) g.Name = setting.Substring(4))
            If hit IsNot Nothing Then Return hit
        End If
        ' built-in graphics with little memory of its own is slower than the processor for this work
        Return all.Where(Function(g) g.VramGb >= 2.0).OrderByDescending(Function(g) g.VramBytes).FirstOrDefault()
    End Function
End Module
