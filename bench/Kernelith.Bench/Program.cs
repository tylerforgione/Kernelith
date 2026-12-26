using Kernelith.Bench;
using Kernelith.Runtime;

bool debug = args.Contains("--debug");
var chosen = Setup.PickAdapter();
if (chosen is null) return 1;

using var device = new GpuDevice(chosen, enableDebugLayer: debug);
Setup.PrintDevice(device, debug);
if (args.Contains("--pix")) return GraphCapture.Run(device) ? 0 : 2;

using var ctx = new BenchContext(device, warmup: 3, reps: 100);
using var csv = device.DebugLayerEnabled ? null : CsvLog.Create(device);   // never log validation runs

bool ok = true;

int[] sizes = args.Contains("--sweep") ? [64, 128, 256, 512, 1024] : [256];
foreach (int gs in sizes)
{
    ok &= VectorAddBench.Run(ctx, csv, groupSize: gs);
    ok &= ReduceBench.Run(ctx, csv, "reduce_sum_wave.hlsl", groupSize: gs);
}

ok &= Setup.PrintMessages(device);
if (csv is not null) Console.WriteLine($"\nwrote {csv.FilePath}");
return ok ? 0 : 2;