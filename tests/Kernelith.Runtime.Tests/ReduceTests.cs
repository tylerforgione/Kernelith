using TerraFX.Interop.DirectX;

using static Kernelith.Runtime.Tests.TestData;

namespace Kernelith.Runtime.Tests;

[Collection("Gpu"), Trait("Category", "Gpu")]
public class ReduceTests(GpuFixture gpu)
{
    public static TheoryData<string, int> IntCases()
    {
        var d = new TheoryData<string, int>();
        foreach (var shader in new[] { "reduce_sum.hlsl", "reduce_sum_wave.hlsl" })
            foreach (int n in new[] { 1, 255, 256, 257, 1_000_003, 5_000_000 })
                d.Add(shader, n);
        return d;
    }

    public static TheoryData<string, int> FloatCases()
    {
        var d = new TheoryData<string, int>();
        foreach (var shader in new[] { "reduce_sum.hlsl", "reduce_sum_wave.hlsl" })
            foreach (int n in new[] { 1_000_003, 5_000_000 })
                d.Add(shader, n);
        return d;
    }

    // uploads data, runs one reduce, returns the partials summed on the CPU in double
    private double GpuSum(float[] data, string shader)
    {
        var device = gpu.Device;
        uint n = (uint)data.Length;
        ulong bytes = (ulong)n * sizeof(float);
        uint groups = CommandList.ReduceGroupCount(n);
        ulong pBytes = (ulong)groups * sizeof(float);

        using var dxc = new ShaderCompiler();
        using var kernel = new ComputeKernel(device,
            dxc.Compile(TestShaders.Load(shader), "main", "cs_6_5", sourceName: shader));
        using var upload = new GpuBuffer(device, bytes, GpuMemory.Upload);
        using var input = new GpuBuffer(device, bytes, GpuMemory.Default);
        using var partials = new GpuBuffer(device, pBytes, GpuMemory.Default);
        using var readback = new GpuBuffer(device, pBytes, GpuMemory.Readback);
        using var cmd = new CommandList(device);

        upload.Write<float>(data);
        cmd.Begin();
        cmd.Transition(input, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST);
        cmd.Copy(input, upload, bytes);
        cmd.Transition(input, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
        cmd.Transition(partials, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_UNORDERED_ACCESS);
        cmd.DispatchReduce(kernel, input, partials, n);
        cmd.Transition(partials, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_SOURCE);
        cmd.Copy(readback, partials, pBytes);
        cmd.Submit();

        var p = new float[groups];
        readback.Read<float>(p);
        Assert.Equal(string.Empty, device.DrainMessages());

        double total = 0;
        foreach (float x in p) total += x;
        return total;
    }

    [Theory, MemberData(nameof(IntCases))]
    public void Reduce_IntegerValues_IsExact(string shader, int n)
    {
        var data = RandomIntFloats(n, seed: n);
        long expected = 0;
        foreach (float x in data) expected += (long)x;

        Assert.Equal((double)expected, GpuSum(data, shader));   // every partial sum is an integer < 2^24
    }

    [Theory, MemberData(nameof(FloatCases))]
    public void Reduce_RandomFloats_WithinTolerance(string shader, int n)
    {
        var data = RandomFloats(n, seed: n);
        double expected = 0, absSum = 0;
        foreach (float x in data) { expected += x; absSum += Math.Abs(x); }

        double gpu = GpuSum(data, shader);
        Assert.True(Math.Abs(gpu - expected) <= 1e-5 * absSum,
            $"gpu {gpu}, cpu {expected}, diff {gpu - expected}, allowed {1e-5 * absSum}");
    }
}