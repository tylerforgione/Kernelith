using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.DirectX.DXGI;
using static TerraFX.Interop.Windows.Windows;

namespace Kernelith.Runtime;

public sealed unsafe class GpuDevice : IDisposable
{
    private ComPtr<ID3D12Device> _device;
    private ComPtr<ID3D12InfoQueue> _infoQueue;
    private ComPtr<ID3D12Device16> _device16;

    public GpuAdapter Adapter { get; }
    public bool DebugLayerEnabled { get; }
    public uint AgilitySdkVersion => D3D12Runtime.AgilitySdkVersion;
    internal ID3D12Device* Native
    {
        get { ObjectDisposedException.ThrowIf(_disposed, this); return _device.Get(); }
    }

    private ComPtr<ID3D12CommandQueue> _queue;
    internal ID3D12CommandQueue* Queue
    {
        get { ObjectDisposedException.ThrowIf(_disposed, this); return _queue.Get(); }
    }
    private ComPtr<ID3D12Fence> _fence;
    private HANDLE _fenceEvent;
    private ulong _lastSignaled;

    public ulong CompletedFenceValue => _fence.Get()->GetCompletedValue();
    public ulong LastSignaledValue => _lastSignaled;

    public GpuDevice(GpuAdapter adapter, bool enableDebugLayer)
    {
        Adapter = adapter;

        var d3d = D3D12Runtime.GetFactory(enableDebugLayer, out bool debugOn);
        DebugLayerEnabled = debugOn;

        try
        {
            using ComPtr<IDXGIFactory4> factory = default;
            Check.ThrowIfFailed(CreateDXGIFactory2(DebugLayerEnabled ? DXGI_CREATE_FACTORY_DEBUG : 0u, __uuidof<IDXGIFactory4>(), (void**)factory.GetAddressOf()));

            using ComPtr<IDXGIAdapter1> dxgiAdapter = default;
            Check.ThrowIfFailed(factory.Get()->EnumAdapterByLuid(adapter.Luid, __uuidof<IDXGIAdapter1>(), (void**)dxgiAdapter.GetAddressOf()));

            Check.ThrowIfFailed(d3d->CreateDevice((IUnknown*)dxgiAdapter.Get(), D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_12_0, __uuidof<ID3D12Device>(), (void**)_device.GetAddressOf()));

            _device.Get()->QueryInterface(__uuidof<ID3D12Device16>(), (void**)_device16.GetAddressOf());  // ok if it fails... CheckFeature falls back

            if (DebugLayerEnabled &&
                _device.Get()->QueryInterface(__uuidof<ID3D12InfoQueue>(), (void**)_infoQueue.GetAddressOf()).SUCCEEDED)
            {
                if (Debugger.IsAttached)
                    _infoQueue.Get()->SetBreakOnSeverity(D3D12_MESSAGE_SEVERITY.D3D12_MESSAGE_SEVERITY_ERROR, TRUE);
            }

            var commandQueueDesc = new D3D12_COMMAND_QUEUE_DESC { Type = D3D12_COMMAND_LIST_TYPE.D3D12_COMMAND_LIST_TYPE_COMPUTE };
            Check.ThrowIfFailed(_device.Get()->CreateCommandQueue(&commandQueueDesc, __uuidof<ID3D12CommandQueue>(), (void**)_queue.GetAddressOf()));

            Check.ThrowIfFailed(_device.Get()->CreateFence(0, D3D12_FENCE_FLAGS.D3D12_FENCE_FLAG_NONE, __uuidof<ID3D12Fence>(), (void**)_fence.GetAddressOf()));
            _fenceEvent = CreateEventW(null, FALSE, FALSE, null);
            if (_fenceEvent == HANDLE.NULL)
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private HRESULT CheckFeature(D3D12_FEATURE feature, void* data, uint size) =>
    _device16.Get() != null
        ? _device16.Get()->CheckFeatureSupport1(feature, data, size, D3D12Runtime.AgilitySdkVersion)
        : _device.Get()->CheckFeatureSupport(feature, data, size);

    private bool _disposed;

    public void Dispose()
    {
        if (_disposed) return;
        try
        {
            if (_queue.Get() != null && _fence.Get() != null && _fenceEvent != HANDLE.NULL) WaitIdle();
        }
        finally
        {
            _disposed = true;
            if (_fenceEvent != HANDLE.NULL)
            {
                CloseHandle(_fenceEvent);
                _fenceEvent = HANDLE.NULL;
            }
            _fence.Dispose();
            _queue.Dispose();
            _infoQueue.Dispose();
            _device16.Dispose();
            _device.Dispose();
        }
    }

    public string DrainMessages()
    {
        ID3D12InfoQueue* queue = _infoQueue.Get();
        if (queue is null) return string.Empty;

        ulong count = queue->GetNumStoredMessagesAllowedByRetrievalFilter();
        if (count == 0) return string.Empty;

        var sb = new StringBuilder();

        for (ulong i = 0; i < count; i++)
        {
            nuint size = 0;
            if (queue->GetMessage(i, null, &size).FAILED || size == 0) continue;

            D3D12_MESSAGE* msg = (D3D12_MESSAGE*)NativeMemory.Alloc(size);

            try
            {
                if (queue->GetMessage(i, msg, &size).FAILED) continue;

                string text = msg->pDescription is null ? string.Empty : Marshal.PtrToStringAnsi((nint)msg->pDescription) ?? String.Empty;

                sb.Append('[').Append(msg->Severity).Append(']').Append(msg->Category).Append(" #").Append((int)msg->ID).Append(": ").AppendLine(text);
            }
            finally
            {
                NativeMemory.Free(msg);
            }
        }

        queue->ClearStoredMessages();
        return sb.ToString();
    }

    private bool TryQuery<T>(D3D12_FEATURE feature, out T data) where T : unmanaged
    {
        T local = default;
        bool ok = CheckFeature(feature, &local, (uint)sizeof(T)).SUCCEEDED;
        data = local;
        return ok;
    }


    private D3D_FEATURE_LEVEL QueryMaxFeatureLevel()
    {
        D3D_FEATURE_LEVEL* levels = stackalloc D3D_FEATURE_LEVEL[] { D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_12_2, D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_12_1, D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_12_0 };
        var fl = new D3D12_FEATURE_DATA_FEATURE_LEVELS { NumFeatureLevels = 3, pFeatureLevelsRequested = levels };
        Check.ThrowIfFailed(CheckFeature(D3D12_FEATURE.D3D12_FEATURE_FEATURE_LEVELS, &fl, (uint)sizeof(D3D12_FEATURE_DATA_FEATURE_LEVELS)));
        return fl.MaxSupportedFeatureLevel;
    }

    private D3D_SHADER_MODEL QueryShaderModel()
    {
        foreach (var sm in new[] { D3D_SHADER_MODEL.D3D_SHADER_MODEL_6_9, D3D_SHADER_MODEL.D3D_SHADER_MODEL_6_8,D3D_SHADER_MODEL.D3D_SHADER_MODEL_6_7,D3D_SHADER_MODEL.D3D_SHADER_MODEL_6_6,
        D3D_SHADER_MODEL.D3D_SHADER_MODEL_6_5,D3D_SHADER_MODEL.D3D_SHADER_MODEL_6_4,D3D_SHADER_MODEL.D3D_SHADER_MODEL_6_3,D3D_SHADER_MODEL.D3D_SHADER_MODEL_6_2,D3D_SHADER_MODEL.D3D_SHADER_MODEL_6_1,
        D3D_SHADER_MODEL.D3D_SHADER_MODEL_6_0})
        {
            var d = new D3D12_FEATURE_DATA_SHADER_MODEL { HighestShaderModel = sm };
            if (CheckFeature(D3D12_FEATURE.D3D12_FEATURE_SHADER_MODEL, &d, (uint)sizeof(D3D12_FEATURE_DATA_SHADER_MODEL)).SUCCEEDED) return d.HighestShaderModel;
        }
        return D3D_SHADER_MODEL.D3D_SHADER_MODEL_NONE;
    }

    public FeatureReport QueryFeatures()
    {
        TryQuery(D3D12_FEATURE.D3D12_FEATURE_D3D12_OPTIONS, out D3D12_FEATURE_DATA_D3D12_OPTIONS o0);
        TryQuery(D3D12_FEATURE.D3D12_FEATURE_D3D12_OPTIONS1, out D3D12_FEATURE_DATA_D3D12_OPTIONS1 o1);
        TryQuery(D3D12_FEATURE.D3D12_FEATURE_D3D12_OPTIONS4, out D3D12_FEATURE_DATA_D3D12_OPTIONS4 o4);
        TryQuery(D3D12_FEATURE.D3D12_FEATURE_D3D12_OPTIONS9, out D3D12_FEATURE_DATA_D3D12_OPTIONS9 o9);
        TryQuery(D3D12_FEATURE.D3D12_FEATURE_D3D12_OPTIONS11, out D3D12_FEATURE_DATA_D3D12_OPTIONS11 o11);
        TryQuery(D3D12_FEATURE.D3D12_FEATURE_D3D12_OPTIONS21, out D3D12_FEATURE_DATA_D3D12_OPTIONS21 o21);

        return new FeatureReport(
            MaxFeatureLevel: QueryMaxFeatureLevel(),
            ShaderModel: QueryShaderModel(),
            WaveOps: o1.WaveOps != 0,
            WaveLaneMin: o1.WaveLaneCountMin,
            WaveLaneMax: o1.WaveLaneCountMax,
            Int64ShaderOps: o1.Int64ShaderOps != 0,
            DoublePrecision: o0.DoublePrecisionFloatShaderOps != 0,
            ResourceBindingTier: o0.ResourceBindingTier,
            Native16Bit: o4.Native16BitShaderOpsSupported != 0,
            AtomicInt64Typed: o9.AtomicInt64OnTypedResourceSupported != 0,
            GroupShared: o9.AtomicInt64OnGroupSharedSupported != 0,
            AtomicInt64DescriptorHeap: o11.AtomicInt64OnDescriptorHeapResourceSupported != 0,
            WorkGraphsTier: o21.WorkGraphsTier
        );
    }

    public ulong Signal()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ulong v = ++_lastSignaled;
        Check.ThrowIfFailed(Queue->Signal(_fence.Get(), v));
        return v;
    }

    public void Wait(ulong value, uint timeoutMs = 10_000)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, _lastSignaled);
        if (_fence.Get()->GetCompletedValue() >= value) return;
        Check.ThrowIfFailed(_fence.Get()->SetEventOnCompletion(value, _fenceEvent));
        if (WaitForSingleObject(_fenceEvent, timeoutMs) != WAIT.WAIT_OBJECT_0)
            throw new TimeoutException($"GPU did not reach fence {value}; " + $"device removed reason: 0x{_device.Get()->GetDeviceRemovedReason().Value:X8}");
    }

    public void WaitIdle() => Wait(Signal());
}