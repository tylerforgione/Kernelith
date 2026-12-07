using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

using static TerraFX.Interop.Windows.Windows;

namespace Kernelith.Runtime;

public sealed unsafe class ComputeKernel : IDisposable
{
    private ComPtr<ID3D12RootSignature> _rootSignature;
    private ComPtr<ID3D12PipelineState> _pso;

    internal ID3D12RootSignature* RootSignature => _rootSignature.Get();
    internal ID3D12PipelineState* Pipeline => _pso.Get();

    public ComputeKernel(GpuDevice device, byte[] dxil)
    {
        try
        {
            fixed (byte* p = dxil)
            {
                Check.ThrowIfFailed(device.Native->CreateRootSignature(0, p, (nuint)dxil.Length, __uuidof<ID3D12RootSignature>(), (void**)_rootSignature.GetAddressOf()));

                var desc = new D3D12_COMPUTE_PIPELINE_STATE_DESC
                {
                    pRootSignature = _rootSignature,
                    CS = new D3D12_SHADER_BYTECODE { pShaderBytecode = p, BytecodeLength = (nuint)dxil.Length },
                };
                Check.ThrowIfFailed(device.Native->CreateComputePipelineState(&desc, __uuidof<ID3D12PipelineState>(), (void**)_pso.GetAddressOf()));
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        _pso.Dispose();
        _rootSignature.Dispose();
    }
}