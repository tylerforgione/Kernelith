using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

using static TerraFX.Interop.DirectX.D3D12;
using static TerraFX.Interop.Windows.Windows;

namespace Kernelith.Runtime;

public sealed unsafe class CommandList : IDisposable
{
    private readonly GpuDevice _device;
    private ComPtr<ID3D12CommandAllocator> _allocator;
    private ComPtr<ID3D12GraphicsCommandList> _list;
    private readonly HashSet<GpuBuffer> _touched = new();
    private ComPtr<ID3D12GraphicsCommandList10> _list10;

    public CommandList(GpuDevice device)
    {
        try
        {
            _device = device;

            Check.ThrowIfFailed(_device.Native->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE.D3D12_COMMAND_LIST_TYPE_COMPUTE,
                                                                        __uuidof<ID3D12CommandAllocator>(), (void**)_allocator.GetAddressOf()));
            Check.ThrowIfFailed(_device.Native->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE.D3D12_COMMAND_LIST_TYPE_COMPUTE, _allocator.Get(),
                                                                    null, __uuidof<ID3D12GraphicsCommandList>(), (void**)_list.GetAddressOf()));
            _list.Get()->QueryInterface(__uuidof<ID3D12GraphicsCommandList10>(), (void**)_list10.GetAddressOf());
            Check.ThrowIfFailed(_list.Get()->Close()); // gets created open
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Begin() { Check.ThrowIfFailed(_allocator.Get()->Reset()); Check.ThrowIfFailed(_list.Get()->Reset(_allocator.Get(), null)); }

    public void Transition(GpuBuffer buf, D3D12_RESOURCE_STATES to)
    {
        if (buf.State == to) return;

        var b = new D3D12_RESOURCE_BARRIER
        {
            Type = D3D12_RESOURCE_BARRIER_TYPE.D3D12_RESOURCE_BARRIER_TYPE_TRANSITION
        };

        b.Transition.pResource = buf.Native;
        b.Transition.StateBefore = buf.State;
        b.Transition.StateAfter = to;
        b.Transition.Subresource = D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES;

        _list.Get()->ResourceBarrier(1, &b);
        buf.State = to;
        _touched.Add(buf);
    }

    public void Copy(GpuBuffer dst, GpuBuffer src, ulong bytes)
    {
        if (bytes > dst.SizeInBytes || bytes > src.SizeInBytes)
            throw new ArgumentOutOfRangeException(nameof(bytes),
                $"Copy of {bytes} bytes exceeds buffer size (src {src.Memory} {src.SizeInBytes} B, dst {dst.Memory} {dst.SizeInBytes} B).");
        _list.Get()->CopyBufferRegion(dst.Native, 0, src.Native, 0, bytes);
    }

    public void Submit()
    {
        Check.ThrowIfFailed(_list.Get()->Close());

        var l = (ID3D12CommandList*)_list.Get(); // cannot implicitly cast structs

        _device.Queue->ExecuteCommandLists(1, &l);
        _device.WaitIdle();

        foreach (var buf in _touched) buf.State = D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON;
        _touched.Clear();
    }

    public void Dispose()
    {
        _list10.Dispose();
        _list.Dispose();
        _allocator.Dispose();
    }

    public void DispatchVectorAdd(ComputeKernel k, GpuBuffer a, GpuBuffer b, GpuBuffer c, uint n, uint groupSize = 256)
    {
        uint groups = Math.Min((n + groupSize - 1) / groupSize, 65535u);

        var list = _list.Get();
        list->SetComputeRootSignature(k.RootSignature);
        list->SetPipelineState(k.Pipeline);
        list->SetComputeRootShaderResourceView(0, a.GpuAddress);
        list->SetComputeRootShaderResourceView(1, b.GpuAddress);
        list->SetComputeRootUnorderedAccessView(2, c.GpuAddress);
        uint* constants = stackalloc uint[] { n, groups };
        list->SetComputeRoot32BitConstants(3, 2, constants, 0);
        list->Dispatch(groups, 1, 1);
    }

    public const uint ReduceMaxThreads = 256 * 1024;   // replaces ReduceMaxGroups

    public static uint ReduceGroupCount(uint n, uint groupSize = 256) =>
        Math.Min((n + groupSize - 1) / groupSize, ReduceMaxThreads / groupSize);

    public void DispatchReduce(ComputeKernel k, GpuBuffer input, GpuBuffer partials, uint n, uint groupSize = 256)
    {
        ArgumentOutOfRangeException.ThrowIfZero(n);

        uint groups = ReduceGroupCount(n, groupSize);
        if (partials.SizeInBytes < groups * sizeof(float))
            throw new ArgumentException($"Partials needs {groups} floats, has {partials.SizeInBytes / 4}.", nameof(partials));

        var list = _list.Get();
        list->SetComputeRootSignature(k.RootSignature);
        list->SetPipelineState(k.Pipeline);
        list->SetComputeRootShaderResourceView(0, input.GpuAddress);
        list->SetComputeRootUnorderedAccessView(1, partials.GpuAddress);
        uint* c = stackalloc uint[] { n, groups };
        list->SetComputeRoot32BitConstants(2, 2, c, 0);
        list->Dispatch(groups, 1, 1);
    }

    public void Timestamp(GpuTimer t, uint index)
        => _list.Get()->EndQuery(t.Heap, D3D12_QUERY_TYPE.D3D12_QUERY_TYPE_TIMESTAMP, index);

    public void ResolveTimestamps(GpuTimer t, uint count)
        => _list.Get()->ResolveQueryData(t.Heap, D3D12_QUERY_TYPE.D3D12_QUERY_TYPE_TIMESTAMP, 0, count, t.Readback.Native, 0);

    public void UavBarrier(GpuBuffer buffer)
    {
        var barrier = new D3D12_RESOURCE_BARRIER { Type = D3D12_RESOURCE_BARRIER_TYPE.D3D12_RESOURCE_BARRIER_TYPE_UAV };
        barrier.UAV.pResource = buffer.Native;
        _list.Get()->ResourceBarrier(1, &barrier);
    }

    public void DispatchGraph<T>(WorkGraph graph, GpuBuffer uav, ReadOnlySpan<T> records, uint entrypointIndex = 0) where T : unmanaged
    {
        if (_list10.Get() == null)
            throw new NotSupportedException("ID3D12GraphicsCommandList10 is not available on this runtime.");

        if (graph.BackingMemory is { } backing)
            Transition(backing, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_UNORDERED_ACCESS);
        Transition(uav, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_UNORDERED_ACCESS);

        var list = _list10.Get();
        list->SetComputeRootSignature(graph.RootSignature);
        list->SetComputeRootUnorderedAccessView(0, uav.GpuAddress);

        var program = new D3D12_SET_PROGRAM_DESC { Type = D3D12_PROGRAM_TYPE.D3D12_PROGRAM_TYPE_WORK_GRAPH };

        program.WorkGraph.ProgramIdentifier = graph.ProgramId;
        program.WorkGraph.Flags = graph.BackingInitialized
            ? D3D12_SET_WORK_GRAPH_FLAGS.D3D12_SET_WORK_GRAPH_FLAG_NONE
            : D3D12_SET_WORK_GRAPH_FLAGS.D3D12_SET_WORK_GRAPH_FLAG_INITIALIZE;

        if (graph.BackingMemory is { } mem)
        {
            program.WorkGraph.BackingMemory.StartAddress = mem.GpuAddress;
            program.WorkGraph.BackingMemory.SizeInBytes = mem.SizeInBytes;
        }
        list->SetProgram(&program);
        graph.BackingInitialized = true;

        fixed (T* p = records)
        {
            var dispatch = new D3D12_DISPATCH_GRAPH_DESC { Mode = D3D12_DISPATCH_MODE.D3D12_DISPATCH_MODE_NODE_CPU_INPUT };
            dispatch.NodeCPUInput.EntrypointIndex = entrypointIndex;
            dispatch.NodeCPUInput.NumRecords = (uint)records.Length;
            dispatch.NodeCPUInput.pRecords = p;
            dispatch.NodeCPUInput.RecordStrideInBytes = (ulong)sizeof(T);

            list->DispatchGraph(&dispatch);
        }
    }
}