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
}