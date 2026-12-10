using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

using static TerraFX.Interop.Windows.Windows;

namespace Kernelith.Runtime;

public sealed unsafe class GpuTimer : IDisposable
{
    private ComPtr<ID3D12QueryHeap> _heap;
    private readonly GpuBuffer _readback;

    public uint Capacity { get; }
    public double TicksPerSecond { get; }

    internal ID3D12QueryHeap* Heap => _heap.Get();
    internal GpuBuffer Readback => _readback;
    public GpuTimer(GpuDevice device, uint count)
    {
        try
        {
            ArgumentOutOfRangeException.ThrowIfZero(count);
            Capacity = count;

            ulong frequency = 0;
            Check.ThrowIfFailed(device.Queue->GetTimestampFrequency(&frequency));
            TicksPerSecond = frequency;

            var desc = new D3D12_QUERY_HEAP_DESC { Type = D3D12_QUERY_HEAP_TYPE.D3D12_QUERY_HEAP_TYPE_TIMESTAMP, Count = Capacity, NodeMask = 0 };
            Check.ThrowIfFailed(device.Native->CreateQueryHeap(&desc, __uuidof<ID3D12QueryHeap>(), (void**)_heap.GetAddressOf()));

            _readback = new GpuBuffer(device, (ulong)Capacity * sizeof(ulong), GpuMemory.Readback);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public ulong[] ReadTicks(uint count)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, Capacity);
        var ticks = new ulong[count];
        _readback.Read<ulong>(ticks);
        return ticks;
    }

    public double ToMilliseconds(ulong startTicks, ulong endTicks)
        => (endTicks - startTicks) * 1000.0 / TicksPerSecond;

    public void Dispose()
    {
        _readback?.Dispose();
        _heap.Dispose();
    }
}