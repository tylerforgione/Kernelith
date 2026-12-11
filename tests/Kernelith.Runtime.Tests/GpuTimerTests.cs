using TerraFX.Interop.DirectX;

namespace Kernelith.Runtime.Tests;

[Collection("Gpu"), Trait("Category", "Gpu")]
public class GpuTimerTests(GpuFixture gpu, ITestOutputHelper output)
{
    [Fact]
    public void Timestamps_AroundDispatch_ArePositiveAndSane()
    {
        var device = gpu.Device;
        const int n = 1 << 20;
        ulong bytes = (ulong)n * sizeof(float);

        using var dxc = new ShaderCompiler();
        using var kernel = new ComputeKernel(device, dxc.Compile(TestShaders.Load("vector_add.hlsl"), "main", "cs_6_5", sourceName: "vector_add.hlsl"));
        using var a = new GpuBuffer(device, bytes, GpuMemory.Default);
        using var b = new GpuBuffer(device, bytes, GpuMemory.Default);
        using var c = new GpuBuffer(device, bytes, GpuMemory.Default);
        using var timer = new GpuTimer(device, 2);
        using var cmd = new CommandList(device);

        cmd.Begin();
        cmd.Transition(a, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
        cmd.Transition(b, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
        cmd.Transition(c, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_UNORDERED_ACCESS);
        cmd.Timestamp(timer, 0);
        cmd.DispatchVectorAdd(kernel, a, b, c, (uint)n);
        cmd.Timestamp(timer, 1);
        cmd.ResolveTimestamps(timer, 2);
        cmd.Submit();

        ulong[] t = timer.ReadTicks(2);
        double ms = timer.ToMilliseconds(t[0], t[1]);

        output.WriteLine($"vector_add 1M: {ms:F4} ms");
        Assert.True(timer.TicksPerSecond > 0);
        Assert.True(t[1] > t[0], $"end {t[1]} <= start {t[0]}");
        Assert.InRange(ms, 0.0, 1000.0);
        Assert.Equal(string.Empty, device.DrainMessages());
    }
}