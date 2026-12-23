using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

using static TerraFX.Interop.Windows.Windows;

namespace Kernelith.Runtime;

public enum GpuMemory { Default, Upload, Readback }

public sealed unsafe class GpuBuffer : IDisposable
{
    private ComPtr<ID3D12Resource> _resource;

    public ulong SizeInBytes { get; }
    public GpuMemory Memory { get; }
    internal ID3D12Resource* Native => _resource.Get();
    internal D3D12_RESOURCE_STATES State { get; set; }
    internal ulong GpuAddress => _resource.Get()->GetGPUVirtualAddress();

    public GpuBuffer(GpuDevice device, ulong sizeInBytes, GpuMemory memory)
    {
        var (heapType, flags, state) = memory switch
        {
            GpuMemory.Default => (D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_DEFAULT,
                                D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_ALLOW_UNORDERED_ACCESS,
                                D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON),
            GpuMemory.Upload => (D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_UPLOAD,
                                D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_NONE,
                                D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_GENERIC_READ),
            GpuMemory.Readback => (D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_READBACK,
                                D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_NONE,
                                D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST),
            _ => throw new ArgumentOutOfRangeException(nameof(memory))
        };

        ArgumentOutOfRangeException.ThrowIfZero(sizeInBytes);
        sizeInBytes = (sizeInBytes + 3) & ~3UL; // 4-byte alignment

        var desc = new D3D12_RESOURCE_DESC
        {
            Dimension = D3D12_RESOURCE_DIMENSION.D3D12_RESOURCE_DIMENSION_BUFFER,
            Alignment = 0, // default 64KB
            Width = sizeInBytes,
            Height = 1,
            DepthOrArraySize = 1,
            MipLevels = 1,
            Format = DXGI_FORMAT.DXGI_FORMAT_UNKNOWN, // buffer is untyped
            SampleDesc = new DXGI_SAMPLE_DESC { Count = 1, Quality = 0 },
            Layout = D3D12_TEXTURE_LAYOUT.D3D12_TEXTURE_LAYOUT_ROW_MAJOR,
            Flags = flags
        };
        var heap = new D3D12_HEAP_PROPERTIES { Type = heapType };

        Check.ThrowIfFailed(device.Native->CreateCommittedResource(&heap, D3D12_HEAP_FLAGS.D3D12_HEAP_FLAG_NONE, &desc, state, null,
                                                                    __uuidof<ID3D12Resource>(), (void**)_resource.GetAddressOf()));
        State = state;
        SizeInBytes = sizeInBytes;
        Memory = memory;
    }

    public void Write<T>(ReadOnlySpan<T> data) where T : unmanaged
    {
        if (Memory != GpuMemory.Upload) throw new InvalidOperationException($"Write requires an Upload buffer. Currently: {Memory}");

        ulong bytes = (ulong)data.Length * (ulong)sizeof(T);
        if (bytes > SizeInBytes) throw new ArgumentException($"{bytes} bytes cannot fit in a buffer of size {SizeInBytes}.", nameof(data));

        D3D12_RANGE noRead = default;
        void* p;
        Check.ThrowIfFailed(Native->Map(0, &noRead, &p));

        data.CopyTo(new Span<T>(p, data.Length));
        Native->Unmap(0, null);
    }

    public void Read<T>(Span<T> destination) where T : unmanaged
    {
        if (Memory != GpuMemory.Readback) throw new InvalidOperationException($"Read requires a Readback buffer. Currently: {Memory}");

        ulong bytes = (ulong)destination.Length * (ulong)sizeof(T);
        if (bytes > SizeInBytes) throw new ArgumentException($"{bytes} bytes cannot fit in a buffer of size {SizeInBytes}.", nameof(destination));

        void* p;
        D3D12_RANGE r = new D3D12_RANGE { Begin = 0, End = (nuint)bytes };
        Check.ThrowIfFailed(Native->Map(0, &r, &p));
        new ReadOnlySpan<T>(p, destination.Length).CopyTo(destination);

        D3D12_RANGE noWrite = default;
        Native->Unmap(0, &noWrite);
    }

    public void Dispose() => _resource.Dispose();
}