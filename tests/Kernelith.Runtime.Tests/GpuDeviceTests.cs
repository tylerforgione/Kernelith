using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

using static TerraFX.Interop.Windows.Windows;

namespace Kernelith.Runtime.Tests;

[Collection("Gpu"), Trait("Category", "Gpu")]
public unsafe class GpuDeviceTests
{

    [Fact]
    public void Device_CreatesCleanly()
    {
        using var device = new GpuDevice(TestGpu.Adapter, enableDebugLayer: true);
        Assert.SkipUnless(device.DebugLayerEnabled, "D3D12 debug layer unavailable");
        Assert.True(device.QueryFeatures().ShaderModel >= D3D_SHADER_MODEL.D3D_SHADER_MODEL_6_0);
        Assert.Equal(string.Empty, device.DrainMessages());
    }

    [Fact]
    public void DebugLayer_ReportsInvalidCalls()
    {
        using var device = new GpuDevice(TestGpu.Adapter, enableDebugLayer: true);
        Assert.SkipUnless(device.DebugLayerEnabled, "D3D12 debug layer unavailable");

        var heap = new D3D12_HEAP_PROPERTIES { Type = D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_DEFAULT };
        var desc = new D3D12_RESOURCE_DESC
        {
            Dimension = D3D12_RESOURCE_DIMENSION.D3D12_RESOURCE_DIMENSION_BUFFER,
            Width = 0,                         // invalid on purpose
            Height = 1,
            DepthOrArraySize = 1,
            MipLevels = 1,
            Format = DXGI_FORMAT.DXGI_FORMAT_UNKNOWN,
            SampleDesc = new DXGI_SAMPLE_DESC { Count = 1 },
            Layout = D3D12_TEXTURE_LAYOUT.D3D12_TEXTURE_LAYOUT_ROW_MAJOR,
        };

        ID3D12Resource* res = null;
        HRESULT hr = device.Native->CreateCommittedResource(
            &heap, D3D12_HEAP_FLAGS.D3D12_HEAP_FLAG_NONE, &desc,
            D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON, null,
            __uuidof<ID3D12Resource>(), (void**)&res);
        if (res != null) res->Release();

        Assert.True(hr.FAILED);
        Assert.NotEqual(string.Empty, device.DrainMessages());
    }

    [Fact]
    public void Fence_WaitIdleCompletes()
    {
        using var device = new GpuDevice(TestGpu.Adapter, enableDebugLayer: true);
        device.WaitIdle();
        device.WaitIdle();
        Assert.Equal(2UL, device.LastSignaledValue);
        Assert.Equal(device.LastSignaledValue, device.CompletedFenceValue);
        Assert.Equal(string.Empty, device.DrainMessages());
    }

    [Fact]
    public void WaitIdle_AfterDispose_Throws()
    {
        var device = new GpuDevice(TestGpu.Adapter, enableDebugLayer: true);
        device.Dispose();
        Assert.Throws<ObjectDisposedException>(() => device.WaitIdle());
        device.Dispose();
    }
}