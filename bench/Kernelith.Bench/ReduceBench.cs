using Kernelith.Runtime;

using static TerraFX.Interop.DirectX.D3D12_RESOURCE_STATES;

namespace Kernelith.Bench;

internal static class ReduceBench
{
    public static bool Run(BenchContext ctx, CsvLog? csv, string shader, int n = 64 * 1024 * 1024, int groupSize = 256)
    {
        string shaderWithoutExt = Path.GetFileNameWithoutExtension(shader);

        ulong bytes = (ulong)n * sizeof(float);
        uint groups = CommandList.ReduceGroupCount((uint)n, (uint)groupSize);
        Console.WriteLine($"\n{shaderWithoutExt} (gs {groupSize}): N = {n:N0} ({bytes >> 20} MB), {groups} groups");

        var rng = new Random(43);
        var host = new float[n];
        double expected = 0, absSum = 0;
        for (int i = 0; i < n; i++)
        {
            host[i] = rng.NextSingle() * 2 - 1;
            expected += host[i];
            absSum += Math.Abs(host[i]);
        }

        var defines = new Dictionary<string, string> { ["GROUP_SIZE"] = groupSize.ToString() };
        using var kernel = ctx.LoadKernel(shader, defines);
        using var input = ctx.Upload(host);
        using var partials = new GpuBuffer(ctx.Device, (ulong)groups * sizeof(float), GpuMemory.Default);

        double[] ms = ctx.Time(
            setup: cmd =>
            {
                cmd.Transition(input, D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
                cmd.Transition(partials, D3D12_RESOURCE_STATE_UNORDERED_ACCESS);
            },
            rep: cmd => cmd.DispatchReduce(kernel, input, partials, (uint)n, (uint)groupSize),
            output: partials);

        double gpu = 0;
        foreach (float p in ctx.Download(partials, (int)groups)) gpu += p;
        double allowed = 1e-4 * absSum;   // each thread chains ~256 float adds at this N
        if (Math.Abs(gpu - expected) > allowed)
        {
            Console.WriteLine($"  MISMATCH: gpu {gpu}, cpu {expected}, allowed ±{allowed}");
            return false;
        }

        Stats.From(ms).Print(shaderWithoutExt, bytes);
        csv?.Append(shaderWithoutExt, n, groupSize, ms, bytes);
        return true;
    }
}