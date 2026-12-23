using System.Runtime.InteropServices;

using TerraFX.Interop.DirectX;

using TerraFX.Interop.Windows;

using static TerraFX.Interop.DirectX.D3D12_STATE_SUBOBJECT_TYPE;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace Kernelith.Runtime;

public sealed unsafe class WorkGraph : IDisposable
{
    private ComPtr<ID3D12RootSignature> _rootSignature;
    private ComPtr<ID3D12StateObject> _stateObject;
    private ComPtr<ID3D12WorkGraphProperties> _props;
    private readonly GpuBuffer? _backing;

    public string ProgramName { get; }
    public ulong BackingMinBytes { get; }
    public ulong BackingMaxBytes { get; }

    internal ID3D12RootSignature* RootSignature => _rootSignature.Get();
    internal D3D12_PROGRAM_IDENTIFIER ProgramId { get; }
    internal uint Index { get; }
    internal GpuBuffer? BackingMemory => _backing;
    internal bool BackingInitialized { get; set; }

    public WorkGraph(GpuDevice device, byte[] library, string programName = "Graph")
    {
        if (device.QueryFeatures().WorkGraphsTier == D3D12_WORK_GRAPHS_TIER.D3D12_WORK_GRAPHS_TIER_NOT_SUPPORTED)
            throw new NotSupportedException($"{device.Adapter.Name} does not support work graphs");

        ProgramName = programName;
        try
        {
            var param = new D3D12_ROOT_PARAMETER1
            {
                ParameterType = D3D12_ROOT_PARAMETER_TYPE.D3D12_ROOT_PARAMETER_TYPE_UAV,
                ShaderVisibility = D3D12_SHADER_VISIBILITY.D3D12_SHADER_VISIBILITY_ALL
            };
            param.Descriptor.ShaderRegister = 0;
            param.Descriptor.RegisterSpace = 0;

            var rsDesc = new D3D12_VERSIONED_ROOT_SIGNATURE_DESC
            {
                Version = D3D_ROOT_SIGNATURE_VERSION.D3D_ROOT_SIGNATURE_VERSION_1_1,
            };
            rsDesc.Desc_1_1.NumParameters = 1;
            rsDesc.Desc_1_1.pParameters = &param;

            using ComPtr<ID3DBlob> blob = default, errors = default;
            HRESULT hr = D3D12SerializeVersionedRootSignature(&rsDesc, blob.GetAddressOf(), errors.GetAddressOf());
            if (hr.FAILED)
                throw new COMException(errors.Get() != null ? new string((sbyte*)errors.Get()->GetBufferPointer()) : "root signature serialization failed", hr);
            Check.ThrowIfFailed(device.Native->CreateRootSignature(0, blob.Get()->GetBufferPointer(), blob.Get()->GetBufferSize(), __uuidof<ID3D12RootSignature>(), (void**)_rootSignature.GetAddressOf()));

            fixed (byte* pLib = library)
            fixed (char* pName = programName)
            {
                var lib = new D3D12_DXIL_LIBRARY_DESC
                {
                    DXILLibrary = new D3D12_SHADER_BYTECODE { pShaderBytecode = pLib, BytecodeLength = (nuint)library.Length }
                };
                var globalRs = new D3D12_GLOBAL_ROOT_SIGNATURE { pGlobalRootSignature = _rootSignature.Get() };
                var graph = new D3D12_WORK_GRAPH_DESC
                {
                    ProgramName = pName,
                    Flags = D3D12_WORK_GRAPH_FLAGS.D3D12_WORK_GRAPH_FLAG_INCLUDE_ALL_AVAILABLE_NODES,
                };

                D3D12_STATE_SUBOBJECT* sub = stackalloc D3D12_STATE_SUBOBJECT[3];
                sub[0] = new D3D12_STATE_SUBOBJECT { Type = D3D12_STATE_SUBOBJECT_TYPE_DXIL_LIBRARY, pDesc = &lib };
                sub[1] = new D3D12_STATE_SUBOBJECT { Type = D3D12_STATE_SUBOBJECT_TYPE.D3D12_STATE_SUBOBJECT_TYPE_GLOBAL_ROOT_SIGNATURE, pDesc = &globalRs };
                sub[2] = new D3D12_STATE_SUBOBJECT { Type = D3D12_STATE_SUBOBJECT_TYPE_WORK_GRAPH, pDesc = &graph };

                var soDesc = new D3D12_STATE_OBJECT_DESC
                {
                    Type = D3D12_STATE_OBJECT_TYPE.D3D12_STATE_OBJECT_TYPE_EXECUTABLE,
                    NumSubobjects = 3,
                    pSubobjects = sub
                };

                using ComPtr<ID3D12Device5> device5 = default;
                Check.ThrowIfFailed(device.Native->QueryInterface(__uuidof<ID3D12Device5>(), (void**)device5.GetAddressOf()));
                Check.ThrowIfFailed(device5.Get()->CreateStateObject(&soDesc, __uuidof<ID3D12StateObject>(), (void**)_stateObject.GetAddressOf()));

                using ComPtr<ID3D12StateObjectProperties1> soProps = default;
                Check.ThrowIfFailed(_stateObject.Get()->QueryInterface(__uuidof<ID3D12StateObjectProperties1>(), (void**)soProps.GetAddressOf()));
                ProgramId = soProps.Get()->GetProgramIdentifier(pName);

                Check.ThrowIfFailed(_stateObject.Get()->QueryInterface(__uuidof<ID3D12WorkGraphProperties>(), (void**)_props.GetAddressOf()));
                Index = _props.Get()->GetWorkGraphIndex(pName);

                D3D12_WORK_GRAPH_MEMORY_REQUIREMENTS req;
                _props.Get()->GetWorkGraphMemoryRequirements(Index, &req);
                BackingMinBytes = req.MinSizeInBytes;
                BackingMaxBytes = req.MaxSizeInBytes;
            }

            ulong size = Math.Max(BackingMinBytes, BackingMaxBytes);
            if (size > 0) _backing = new GpuBuffer(device, size, GpuMemory.Default);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public uint EntrypointIndex(string nodeName, uint arrayIndex = 0)
    {
        fixed (char* pNode = nodeName)
            return _props.Get()->GetEntrypointIndex(Index, new D3D12_NODE_ID { Name = pNode, ArrayIndex = arrayIndex });
    }

    internal string Describe()
    {
        var p = _props.Get();
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"graphs: {p->GetNumWorkGraphs()}, index: {Index}, program: {new string(p->GetProgramName(Index))}");
        sb.AppendLine($"nodes: {p->GetNumNodes(Index)}, entrypoints: {p->GetNumEntrypoints(Index)}");
        uint nodes = p->GetNumNodes(Index);
        for (uint i = 0; i < nodes; i++)
        {
            D3D12_NODE_ID id = p->GetNodeID(Index, i);
            sb.AppendLine($"node {i}: '{new string(id.Name)}' [{id.ArrayIndex}]");
        }
        uint entries = p->GetNumEntrypoints(Index);
        for (uint i = 0; i < entries; i++)
        {
            D3D12_NODE_ID id = p->GetEntrypointID(Index, i);
            sb.AppendLine($"entrypoint {i}: '{new string(id.Name)}' [{id.ArrayIndex}]");
        }
        return sb.ToString();
    }

    public void Dispose()
    {
        _backing?.Dispose();
        _props.Dispose();
        _stateObject.Dispose();
        _rootSignature.Dispose();
    }
}