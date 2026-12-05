using System.Diagnostics;

using Kernelith.Runtime;

// 1. List every adapter
var adapters = GpuAdapter.Enumerate();
Console.WriteLine("Adapters:");
for (int i = 0; i < adapters.Count; i++)
{
    var a = adapters[i];
    Console.WriteLine($"  [{i}] {a.Name,-32} {a.VramBytes / (1024.0 * 1024 * 1024),5:F1} GB  " +
                      $"drv {a.DriverVersionString}  vid 0x{a.VendorId:X4} did 0x{a.DeviceId:X4}");
}
if (adapters.Count == 0) { Console.WriteLine("No hardware adapters found."); return 1; }

// 2. Pick one: KERNELITH_ADAPTER substring match, else the first (high-performance) adapter
string? filter = Environment.GetEnvironmentVariable("KERNELITH_ADAPTER");
var chosen = filter is null
    ? adapters[0]
    : adapters.FirstOrDefault(a => a.Name.Contains(filter, StringComparison.OrdinalIgnoreCase));
if (chosen is null)
{
    Console.WriteLine($"No adapter matches KERNELITH_ADAPTER='{filter}'.");
    return 1;
}
Console.WriteLine($"\nUsing: {chosen.Name}");

// 3. Create the device with validation on
using var device = new GpuDevice(chosen, enableDebugLayer: true);
if (!device.DebugLayerEnabled)
    Console.WriteLine("warning: D3D12 debug layer unavailable (install Windows 'Graphics Tools')");

var core = Process.GetCurrentProcess().Modules.Cast<ProcessModule>()
.FirstOrDefault(m => m.ModuleName.Equals("D3D12Core.dll", StringComparison.OrdinalIgnoreCase));
Console.WriteLine($"D3D12Core: {core?.FileName} ({core?.FileVersionInfo.FileVersion})");

// 4. Feature report, one property per line
var report = device.QueryFeatures();
Console.WriteLine("\nFeatures:");
foreach (var p in typeof(FeatureReport).GetProperties())
    Console.WriteLine($"  {p.Name,-26} {p.GetValue(report)}");

// 5. Anything the debug layer complained about
string messages = device.DrainMessages();
Console.WriteLine(messages.Length == 0 ? "\nDebug layer: no messages." : $"\nDebug layer messages:\n{messages}");

return messages.Length == 0 ? 0 : 2;