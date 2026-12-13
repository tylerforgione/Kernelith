using Kernelith.Bench;
using Kernelith.Runtime;

bool debug = args.Contains("--debug");
var chosen = Setup.PickAdapter();
if (chosen is null) return 1;

using var device = new GpuDevice(chosen, enableDebugLayer: debug);
Setup.PrintDevice(device, debug);

using var ctx = new BenchContext(device, warmup: 3, reps: 100);
using var csv = device.DebugLayerEnabled ? null : CsvLog.Create(device);   // never log validation runs

bool ok = VectorAddBench.Run(ctx, csv);
ok &= ReduceBench.Run(ctx, csv, "reduce_sum.hlsl");
ok &= ReduceBench.Run(ctx, csv, "reduce_sum_wave.hlsl");

Setup.PrintMessages(device);
if (csv is not null) Console.WriteLine($"\nwrote {csv.FilePath}");
return ok ? 0 : 2;