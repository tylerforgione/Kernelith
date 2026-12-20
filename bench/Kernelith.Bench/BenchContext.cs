using System.Diagnostics;

using Kernelith.Runtime;

using static TerraFX.Interop.DirectX.D3D12_RESOURCE_STATES;

namespace Kernelith.Bench;

internal sealed class BenchContext : IDisposable
{
    public GpuDevice Device { get; }
    public int Warmup { get; }
    public int Reps { get; }
    private readonly CommandList _cmd;
    private readonly ShaderCompiler _compiler;
    private readonly GpuTimer _timer;
    private readonly ShaderCache _cache;

    public BenchContext(GpuDevice device, int warmup, int reps)
    {
        Device = device; Warmup = warmup; Reps = reps;
        _cmd = new CommandList(device);
        _compiler = new ShaderCompiler();
        string cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kernelith", "ShaderCache");
        _cache = new ShaderCache(_compiler, cacheDir);
        _timer = new GpuTimer(device, (uint)(2 * (warmup + reps)));
    }

    public ComputeKernel LoadKernel(string file, IReadOnlyDictionary<string, string>? defines = null)
    {
        string src = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Shaders", file));

        int hitsBefore = _cache.Hits;
        var sw = Stopwatch.StartNew();
        byte[] dxil = _cache.GetOrCompile(src, "main", "cs_6_5", defines, file);
        sw.Stop();

        Console.WriteLine($"  {file}: {(_cache.Hits > hitsBefore ? "cache hit" : "compiled")} in {sw.Elapsed.TotalMilliseconds:F1} ms");
        return new ComputeKernel(Device, dxil);
    }

    public GpuBuffer Upload(float[] data)
    {
        ulong bytes = (ulong)data.Length * sizeof(float);
        var buf = new GpuBuffer(Device, bytes, GpuMemory.Default);
        using var up = new GpuBuffer(Device, bytes, GpuMemory.Upload);
        up.Write<float>(data);
        _cmd.Begin();
        _cmd.Transition(buf, D3D12_RESOURCE_STATE_COPY_DEST);
        _cmd.Copy(buf, up, bytes);
        _cmd.Submit();
        return buf;
    }

    public float[] Download(GpuBuffer buf, int count)
    {
        ulong bytes = (ulong)count * sizeof(float);
        using var rb = new GpuBuffer(Device, bytes, GpuMemory.Readback);
        _cmd.Begin();
        _cmd.Transition(buf, D3D12_RESOURCE_STATE_COPY_SOURCE);
        _cmd.Copy(rb, buf, bytes);
        _cmd.Submit();
        var result = new float[count];
        rb.Read<float>(result);
        return result;
    }

    // returns GPU time of each timed rep (warmups dropped) in ms
    public double[] Time(Action<CommandList> setup, Action<CommandList> rep, GpuBuffer output)
    {
        WarmUp(setup, rep, output);
        uint total = (uint)(Warmup + Reps);
        _cmd.Begin();
        setup(_cmd);
        for (uint i = 0; i < total; i++)
        {
            _cmd.Timestamp(_timer, 2 * i);
            rep(_cmd);
            _cmd.Timestamp(_timer, 2 * i + 1);
            _cmd.UavBarrier(output);
        }
        _cmd.ResolveTimestamps(_timer, 2 * total);
        _cmd.Submit();

        ulong[] ticks = _timer.ReadTicks(2 * total);
        var ms = new double[Reps];
        for (int r = 0; r < Reps; r++)
        {
            int q = 2 * (Warmup + r);
            ms[r] = _timer.ToMilliseconds(ticks[q], ticks[q + 1]);
        }
        return ms;
    }

    // keep the GPU busy with this kernel for `seconds` so clocks reach their steady boost state
    private void WarmUp(Action<CommandList> setup, Action<CommandList> rep, GpuBuffer output, double seconds = 1.0)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < seconds)
        {
            _cmd.Begin();
            setup(_cmd);
            for (int i = 0; i < 50; i++) { rep(_cmd); _cmd.UavBarrier(output); }
            _cmd.Submit();
        }
    }

    public void Dispose()
    {
        _timer.Dispose();
        _compiler.Dispose();
        _cmd.Dispose();
    }
}