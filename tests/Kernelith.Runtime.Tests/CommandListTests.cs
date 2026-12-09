using System.Runtime.InteropServices;

using TerraFX.Interop.DirectX;

namespace Kernelith.Runtime.Tests;

[Collection("Gpu"), Trait("Category", "Gpu")]
public class CommandListTests(GpuFixture gpu)
{
    [Fact]
    public void RoundTrip_UploadDefaultReadback_IsBitExact()
    {
        var device = gpu.Device;
        const int n = 1_000_000;
        ulong bytes = (ulong)n * sizeof(float);

        using var upload = new GpuBuffer(device, bytes, GpuMemory.Upload);
        using var gpuBuf = new GpuBuffer(device, bytes, GpuMemory.Default);
        using var readback = new GpuBuffer(device, bytes, GpuMemory.Readback);
        using var cmd = new CommandList(device);

        // Two passes with different data: the second checks state tracking across submits
        foreach (int seed in new[] { 1, 2 })
        {
            var data = RandomFloats(n, seed);
            var result = new float[n];

            upload.Write<float>(data);

            cmd.Begin();
            cmd.Transition(gpuBuf, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST);
            cmd.Copy(gpuBuf, upload, bytes);       // system RAM → VRAM
            cmd.Transition(gpuBuf, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_SOURCE);
            cmd.Copy(readback, gpuBuf, bytes);     // VRAM → system RAM
            cmd.Submit();                          // waits for the GPU

            readback.Read<float>(result);

            AssertBitExact(data, result, seed);
            Assert.Equal(D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON, gpuBuf.State);  // decay applied
            Assert.Equal(string.Empty, device.DrainMessages());
        }
    }

    private static float[] RandomFloats(int n, int seed)
    {
        var rng = new Random(seed);
        var a = new float[n];
        for (int i = 0; i < n; i++) a[i] = rng.NextSingle() * 2000f - 1000f;  // include negatives
        return a;
    }

    // Compare raw bits, and report the first mismatch instead of "sequences differ"
    private static void AssertBitExact(float[] expected, float[] actual, int seed)
    {
        var e = MemoryMarshal.Cast<float, uint>(expected);
        var a = MemoryMarshal.Cast<float, uint>(actual);
        for (int i = 0; i < e.Length; i++)
            if (e[i] != a[i])
                Assert.Fail($"Pass {seed}: first mismatch at [{i}]: expected {expected[i]} (0x{e[i]:X8}), got {actual[i]} (0x{a[i]:X8})");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(256)]
    [InlineData(257)]
    [InlineData(1_000_003)]
    public void VectorAdd_MatchesCpu(int n)
    {
        var device = gpu.Device;
        const float Sentinel = -12345f;
        ulong bytes = (ulong)n * sizeof(float);
        ulong cBytes = bytes + sizeof(float);          // one extra slot past N for the bounds check

        var aData = RandomFloats(n, seed: 1);
        var bData = RandomFloats(n, seed: 2);
        var cInit = new float[n + 1];
        Array.Fill(cInit, Sentinel);

        using var dxc = new ShaderCompiler();
        using var kernel = new ComputeKernel(device,
            dxc.Compile(TestShaders.Load("vector_add.hlsl"), "main", "cs_6_5", sourceName: "vector_add.hlsl"));

        using var upA = new GpuBuffer(device, bytes, GpuMemory.Upload);
        using var upB = new GpuBuffer(device, bytes, GpuMemory.Upload);
        using var upC = new GpuBuffer(device, cBytes, GpuMemory.Upload);
        using var a = new GpuBuffer(device, bytes, GpuMemory.Default);
        using var b = new GpuBuffer(device, bytes, GpuMemory.Default);
        using var c = new GpuBuffer(device, cBytes, GpuMemory.Default);
        using var rb = new GpuBuffer(device, cBytes, GpuMemory.Readback);
        using var cmd = new CommandList(device);

        upA.Write<float>(aData);
        upB.Write<float>(bData);
        upC.Write<float>(cInit);

        cmd.Begin();
        // 1. upload inputs, and fill C with sentinels
        cmd.Transition(a, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST);
        cmd.Transition(b, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST);
        cmd.Transition(c, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST);
        cmd.Copy(a, upA, bytes);
        cmd.Copy(b, upB, bytes);
        cmd.Copy(c, upC, cBytes);
        // 2. compute
        cmd.Transition(a, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
        cmd.Transition(b, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
        cmd.Transition(c, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_UNORDERED_ACCESS);
        cmd.DispatchVectorAdd(kernel, a, b, c, (uint)n);
        // 3. read back
        cmd.Transition(c, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_SOURCE);
        cmd.Copy(rb, c, cBytes);
        cmd.Submit();

        var result = new float[n + 1];
        rb.Read<float>(result);

        for (int i = 0; i < n; i++)
        {
            float expected = aData[i] + bData[i];      // float math, same as the GPU
            if (BitConverter.SingleToUInt32Bits(result[i]) != BitConverter.SingleToUInt32Bits(expected))
                Assert.Fail($"n={n}: mismatch at [{i}]: {aData[i]} + {bData[i]} expected {expected}, got {result[i]}");
        }
        Assert.Equal(Sentinel, result[n]);             // bounds guard: thread n must not have written
        Assert.Equal(string.Empty, device.DrainMessages());
    }
}