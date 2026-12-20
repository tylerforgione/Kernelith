using Kernelith.Runtime;

using static TerraFX.Interop.DirectX.D3D12_RESOURCE_STATES;

namespace Kernelith.Bench;

internal static class VectorAddBench
{
    public static bool Run(BenchContext ctx, CsvLog? csv, int n = 64 * 1024 * 1024, int groupSize = 256)
    {
        ulong bytes = (ulong)n * sizeof(float);
        Console.WriteLine($"\nvector_add (gs: {groupSize}): N = {n:N0} ({bytes >> 20} MB per buffer)");

        var rng = new Random(42);
        var hostA = new float[n];
        var hostB = new float[n];
        for (int i = 0; i < n; i++) { hostA[i] = rng.NextSingle(); hostB[i] = rng.NextSingle(); }

        var defines = new Dictionary<string, string> { ["GROUP_SIZE"] = groupSize.ToString() };
        using var kernel = ctx.LoadKernel("vector_add.hlsl", defines);
        using var a = ctx.Upload(hostA);
        using var b = ctx.Upload(hostB);
        using var c = new GpuBuffer(ctx.Device, bytes, GpuMemory.Default);

        double[] ms = ctx.Time(
            setup: cmd =>
            {
                cmd.Transition(a, D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
                cmd.Transition(b, D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
                cmd.Transition(c, D3D12_RESOURCE_STATE_UNORDERED_ACCESS);
            },
            rep: cmd => cmd.DispatchVectorAdd(kernel, a, b, c, (uint)n, (uint)groupSize),
            output: c);

        // verify: a kernel that writes nothing would look very fast
        float[] hostC = ctx.Download(c, n);
        var pick = new Random(7);
        for (int k = 0; k < 1000; k++)
        {
            int i = k == 0 ? n - 1 : pick.Next(n);   // always check the last element
            float expected = hostA[i] + hostB[i];
            if (BitConverter.SingleToInt32Bits(hostC[i]) != BitConverter.SingleToInt32Bits(expected))
            {
                Console.WriteLine($"  MISMATCH at [{i}]: expected {expected}, got {hostC[i]}");
                return false;
            }
        }

        double bytesPerRep = 3.0 * bytes;   // read A + read B + write C
        Stats.From(ms).Print("vector_add", bytesPerRep);
        csv?.Append("vector_add", n, groupSize, ms, bytesPerRep);
        return true;
    }
}