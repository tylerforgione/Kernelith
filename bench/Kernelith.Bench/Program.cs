using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

using Kernelith.Runtime;

using TerraFX.Interop.DirectX;

bool debug = args.Contains("--debug");

// 1. List every adapter
var adapters = GpuAdapter.Enumerate();
Console.WriteLine("Adapters:");
for (int i = 0; i < adapters.Count; i++)
{
    var ad = adapters[i];
    Console.WriteLine($"  [{i}] {ad.Name,-32} {ad.VramBytes / (1024.0 * 1024 * 1024),5:F1} GB  " +
                      $"drv {ad.DriverVersionString}  vid 0x{ad.VendorId:X4} did 0x{ad.DeviceId:X4}");
}
if (adapters.Count == 0) { Console.WriteLine("No hardware adapters found."); return 1; }

// 2. Pick one: KERNELITH_ADAPTER substring match, else the first (high-performance) adapter
string? filter = Environment.GetEnvironmentVariable("KERNELITH_ADAPTER");
var chosen = filter is null
    ? adapters[0]
    : adapters.FirstOrDefault(x => x.Name.Contains(filter, StringComparison.OrdinalIgnoreCase));
if (chosen is null)
{
    Console.WriteLine($"No adapter matches KERNELITH_ADAPTER='{filter}'.");
    return 1;
}
Console.WriteLine($"\nUsing: {chosen.Name}");

// 3. Create the device (debug layer only with --debug: it adds CPU overhead to every call)
using var device = new GpuDevice(chosen, enableDebugLayer: debug);
if (debug && !device.DebugLayerEnabled)
    Console.WriteLine("warning: D3D12 debug layer unavailable");
Console.WriteLine($"Debug layer: {(device.DebugLayerEnabled ? "on" : "off")}");

var core = Process.GetCurrentProcess().Modules.Cast<ProcessModule>()
    .FirstOrDefault(m => m.ModuleName.Equals("D3D12Core.dll", StringComparison.OrdinalIgnoreCase));
Console.WriteLine($"D3D12Core: {core?.FileName} ({core?.FileVersionInfo.FileVersion})");

// 4. Feature report, one property per line
var report = device.QueryFeatures();
Console.WriteLine("\nFeatures:");
foreach (var p in typeof(FeatureReport).GetProperties())
    Console.WriteLine($"  {p.Name,-26} {p.GetValue(report)}");

string messages = device.DrainMessages();
if (messages.Length > 0) Console.WriteLine($"\nDebug layer messages:\n{messages}");

// 5. vector_add bandwidth benchmark
const int N = 64 * 1024 * 1024;         // 256 MB per buffer: far bigger than any L2
const int GroupSize = 256;
const int Warmup = 3, Reps = 30, Total = Warmup + Reps;
ulong bytes = (ulong)N * sizeof(float);
Console.WriteLine($"\nvector_add: N = {N:N0} ({bytes >> 20} MB per buffer), {Warmup} warmup + {Reps} timed reps");

using var compiler = new ShaderCompiler();
string shaderPath = Path.Combine(AppContext.BaseDirectory, "Shaders", "vector_add.hlsl");
using var kernel = new ComputeKernel(device,
    compiler.Compile(File.ReadAllText(shaderPath), "main", "cs_6_5", sourceName: "vector_add.hlsl"));

using var bufA = new GpuBuffer(device, bytes, GpuMemory.Default);
using var bufB = new GpuBuffer(device, bytes, GpuMemory.Default);
using var bufC = new GpuBuffer(device, bytes, GpuMemory.Default);
using var cmd = new CommandList(device);

var rng = new Random(42);
var hostA = new float[N];
var hostB = new float[N];
for (int i = 0; i < N; i++) { hostA[i] = rng.NextSingle(); hostB[i] = rng.NextSingle(); }

{   // upload buffers live only inside this block, so their 512 MB is freed right after
    using var upA = new GpuBuffer(device, bytes, GpuMemory.Upload);
    using var upB = new GpuBuffer(device, bytes, GpuMemory.Upload);
    upA.Write<float>(hostA);
    upB.Write<float>(hostB);

    cmd.Begin();
    cmd.Transition(bufA, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST);
    cmd.Transition(bufB, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST);
    cmd.Copy(bufA, upA, bytes);
    cmd.Copy(bufB, upB, bytes);
    cmd.Submit();
}

// one command list, all reps; the UAV barrier stops rep i+1 from overlapping rep i
using var timer = new GpuTimer(device, 2 * Total);
cmd.Begin();
cmd.Transition(bufA, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
cmd.Transition(bufB, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
cmd.Transition(bufC, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_UNORDERED_ACCESS);
for (uint i = 0; i < Total; i++)
{
    cmd.Timestamp(timer, 2 * i);
    cmd.DispatchVectorAdd(kernel, bufA, bufB, bufC, N, GroupSize);
    cmd.Timestamp(timer, 2 * i + 1);
    cmd.UavBarrier(bufC);
}
cmd.ResolveTimestamps(timer, 2 * Total);
cmd.Submit();
ulong[] ticks = timer.ReadTicks(2 * Total);

// verify: a broken kernel that writes nothing would look very fast
var hostC = new float[N];
using (var rb = new GpuBuffer(device, bytes, GpuMemory.Readback))
{
    cmd.Begin();
    cmd.Transition(bufC, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_SOURCE);
    cmd.Copy(rb, bufC, bytes);
    cmd.Submit();
    rb.Read<float>(hostC);
}
var pick = new Random(7);
for (int k = 0; k < 1000; k++)
{
    int i = k == 0 ? N - 1 : pick.Next(N);   // always check the last element too
    float expected = hostA[i] + hostB[i];
    if (BitConverter.SingleToInt32Bits(hostC[i]) != BitConverter.SingleToInt32Bits(expected))
    {
        Console.WriteLine($"MISMATCH at [{i}]: expected {expected}, got {hostC[i]}");
        return 2;
    }
}
Console.WriteLine("verify: 1000 spot checks OK");

// stats over the timed reps only
var ms = new double[Reps];
for (int r = 0; r < Reps; r++)
{
    int q = 2 * (Warmup + r);
    ms[r] = timer.ToMilliseconds(ticks[q], ticks[q + 1]);
}
var sorted = ms.Order().ToArray();
double Pct(double frac) => sorted[Math.Clamp((int)Math.Ceiling(frac * sorted.Length) - 1, 0, sorted.Length - 1)];
double Gbps(double t) => 3.0 * bytes / (t * 1e6);   // read A + read B + write C
double min = sorted[0], med = Pct(0.5), p90 = Pct(0.9);
Console.WriteLine($"vector_add  median {med:F4} ms ({Gbps(med):F1} GB/s)   " +
                  $"min {min:F4} ms ({Gbps(min):F1} GB/s)   p90 {p90:F4} ms ({Gbps(p90):F1} GB/s)");

if (device.DebugLayerEnabled)
{
    // CSV: one row per timed rep, invariant culture so decimals are always '.'
    static string FindRepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "Kernelith.slnx"))) return d.FullName;
        return Directory.GetCurrentDirectory();
    }
    var inv = CultureInfo.InvariantCulture;
    var now = DateTime.UtcNow;
    string dir = Path.Combine(FindRepoRoot(), "bench", "results");
    Directory.CreateDirectory(dir);
    string slug = Regex.Replace(chosen.Name, "[^A-Za-z0-9]+", "-").Trim('-');
    string csvPath = Path.Combine(dir, $"{now:yyyyMMdd-HHmmss}-{slug}.csv");
    using (var w = new StreamWriter(csvPath))
    {
        w.WriteLine("timestamp_utc,adapter,driver,agility,kernel,n,group_size,rep,gpu_ms,gbps");
        for (int r = 0; r < Reps; r++)
            w.WriteLine(string.Join(',',
                now.ToString("o", inv), $"\"{chosen.Name}\"", chosen.DriverVersionString,
                device.AgilitySdkVersion.ToString(inv), "vector_add", N.ToString(inv), GroupSize.ToString(inv),
                r.ToString(inv), ms[r].ToString("F6", inv), Gbps(ms[r]).ToString("F2", inv)));
    }
    Console.WriteLine($"wrote {csvPath}");
}
string leftover = device.DrainMessages();
if (leftover.Length > 0) Console.WriteLine($"\nDebug layer messages:\n{leftover}");
return 0;