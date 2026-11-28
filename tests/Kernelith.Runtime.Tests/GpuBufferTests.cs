using Kernelith.Runtime;

using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

using static TerraFX.Interop.Windows.Windows;

namespace Kernelith.Runtime.Tests;

[Collection("Gpu"), Trait("Category", "Gpu")]
public unsafe class GpuBufferTests(GpuFixture gpu)
{
    [Theory]
    [InlineData(GpuMemory.Default)]
    [InlineData(GpuMemory.Upload)]
    [InlineData(GpuMemory.Readback)]
    public void Create_EachKind(GpuMemory memory)
    {
        var device = gpu.Device;
        using var buf = new GpuBuffer(device, 4 * 1024 * 1024, memory);

        var expectedState = memory switch
        {
            GpuMemory.Default => D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON,
            GpuMemory.Upload => D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_GENERIC_READ,
            GpuMemory.Readback => D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST,
            _ => throw new ArgumentOutOfRangeException(nameof(memory))
        };

        Assert.Equal(memory, buf.Memory);
        Assert.Equal(4UL * 1024 * 1024, buf.SizeInBytes);
        Assert.Equal(expectedState, buf.State);
        Assert.Equal(string.Empty, device.DrainMessages());
    }
}