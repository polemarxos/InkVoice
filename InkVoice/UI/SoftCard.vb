Imports System.Runtime.InteropServices
Imports Microsoft.ML.OnnxRuntime

''' <summary>
''' Only for the self-test: DirectML on the software card of Windows. Slow, but it follows the same rules as a real card, so
''' a model that DirectML can't run is found without having a card.
''' </summary>
Public Module SoftCard
    Private Declare Function CreateDXGIFactory1 Lib "dxgi" (ByRef riid As Guid, ByRef factory As IntPtr) As Integer
    Private Declare Function D3D12CreateDevice Lib "d3d12" (adapter As IntPtr, level As Integer, ByRef riid As Guid, ByRef device As IntPtr) As Integer
    Private Declare Function DMLCreateDevice1 Lib "DirectML" (device As IntPtr, flags As Integer, level As Integer, ByRef riid As Guid, ByRef dml As IntPtr) As Integer
    Private Declare Function OrtSessionOptionsAppendExecutionProviderEx_DML Lib "onnxruntime" (options As IntPtr, dml As IntPtr, queue As IntPtr) As IntPtr

    <StructLayout(LayoutKind.Sequential)>
    Private Structure QueueDesc
        Public Kind, Priority, Flags As Integer
        Public Node As UInteger
    End Structure

    <UnmanagedFunctionPointer(CallingConvention.StdCall)>
    Private Delegate Function EnumAdaptersFn(this As IntPtr, index As UInteger, ByRef adapter As IntPtr) As Integer
    <UnmanagedFunctionPointer(CallingConvention.StdCall)>
    Private Delegate Function CreateQueueFn(this As IntPtr, ByRef desc As QueueDesc, ByRef riid As Guid, ByRef queue As IntPtr) As Integer

    Private Function Method(Of TFn)(obj As IntPtr, slot As Integer) As TFn
        Return Marshal.GetDelegateForFunctionPointer(Of TFn)(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size))
    End Function

    Private Sub Check(code As Integer, what As String)
        If code < 0 Then Throw New InvalidOperationException($"{what}: {code:X8}")
    End Sub

    Public Sub Use()
        Engines.UseOnnx()
        Dim factory, adapter, device, queue, dml As IntPtr
        Check(CreateDXGIFactory1(New Guid("770aae78-f26f-4dba-a829-253c83d1b387"), factory), "factory")
        Check(Method(Of EnumAdaptersFn)(factory, 12)(factory, 0, adapter), "adapter")
        Check(D3D12CreateDevice(adapter, &HB000, New Guid("189819f1-1db6-4b57-be54-1821339b85f7"), device), "device")
        Check(Method(Of CreateQueueFn)(device, 8)(device, New QueueDesc With {.Kind = 2}, New Guid("0ec870a6-5d7e-4c22-8cfc-5baae07616ed"), queue), "queue")
        Check(DMLCreateDevice1(device, 0, &H5000, New Guid("6dbd6437-96fd-423f-a98c-ae5e7c2a573f"), dml), "DirectML")
        Gpu.Stand = Sub(options)
                        If OrtSessionOptionsAppendExecutionProviderEx_DML(options.DangerousGetHandle(), dml, queue) <> IntPtr.Zero Then Throw New InvalidOperationException("DirectML was not accepted")
                    End Sub
    End Sub
End Module
