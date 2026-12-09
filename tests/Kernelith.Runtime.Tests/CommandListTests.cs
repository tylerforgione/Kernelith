using TerraFX.Interop.DirectX;

using static Kernelith.Runtime.Tests.TestData;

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

        // second pass checks state tracking across submits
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
            Assert.Equal(D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON, gpuBuf.State);
            Assert.Equal(string.Empty, device.DrainMessages());
        }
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
        // upload inputs, and fill C with sentinels
        cmd.Transition(a, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST);
        cmd.Transition(b, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST);
        cmd.Transition(c, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST);
        cmd.Copy(a, upA, bytes);
        cmd.Copy(b, upB, bytes);
        cmd.Copy(c, upC, cBytes);
        // compute
        cmd.Transition(a, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
        cmd.Transition(b, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
        cmd.Transition(c, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_UNORDERED_ACCESS);
        cmd.DispatchVectorAdd(kernel, a, b, c, (uint)n);
        // read back
        cmd.Transition(c, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_SOURCE);
        cmd.Copy(rb, c, cBytes);
        cmd.Submit();

        var result = new float[n + 1];
        rb.Read<float>(result);

        for (int i = 0; i < n; i++)
        {
            float expected = aData[i] + bData[i];
            if (BitConverter.SingleToUInt32Bits(result[i]) != BitConverter.SingleToUInt32Bits(expected))
                Assert.Fail($"n={n}: mismatch at [{i}]: {aData[i]} + {bData[i]} expected {expected}, got {result[i]}");
        }
        Assert.Equal(Sentinel, result[n]);              // thread n must not have written
        Assert.Equal(string.Empty, device.DrainMessages());
    }
}