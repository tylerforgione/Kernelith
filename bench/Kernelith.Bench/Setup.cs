using System.Diagnostics;

using Kernelith.Runtime;

namespace Kernelith.Bench;

internal static class Setup
{
    public static GpuAdapter? PickAdapter()
    {
        var adapters = GpuAdapter.Enumerate();
        Console.WriteLine("Adapters:");
        for (int i = 0; i < adapters.Count; i++)
        {
            var ad = adapters[i];
            Console.WriteLine($"  [{i}] {ad.Name,-32} {ad.VramBytes / (1024.0 * 1024 * 1024),5:F1} GB  " +
                              $"drv {ad.DriverVersionString}  vid 0x{ad.VendorId:X4} did 0x{ad.DeviceId:X4}");
        }
        if (adapters.Count == 0) { Console.WriteLine("No hardware adapters found."); return null; }

        string? filter = Environment.GetEnvironmentVariable("KERNELITH_ADAPTER");
        var chosen = filter is null
            ? adapters[0]
            : adapters.FirstOrDefault(x => x.Name.Contains(filter, StringComparison.OrdinalIgnoreCase));
        Console.WriteLine(chosen is null ? $"No adapter matches KERNELITH_ADAPTER='{filter}'." : $"\nUsing: {chosen.Name}");
        return chosen;
    }

    public static void PrintDevice(GpuDevice device, bool debugRequested)
    {
        if (debugRequested && !device.DebugLayerEnabled) Console.WriteLine("warning: D3D12 debug layer unavailable");
        Console.WriteLine($"Debug layer: {(device.DebugLayerEnabled ? "on (no CSV written)" : "off")}");

        var core = Process.GetCurrentProcess().Modules.Cast<ProcessModule>()
            .FirstOrDefault(m => m.ModuleName.Equals("D3D12Core.dll", StringComparison.OrdinalIgnoreCase));
        Console.WriteLine($"D3D12Core: {core?.FileName} ({core?.FileVersionInfo.FileVersion})");

        var report = device.QueryFeatures();
        Console.WriteLine("\nFeatures:");
        foreach (var p in typeof(FeatureReport).GetProperties())
            Console.WriteLine($"  {p.Name,-26} {p.GetValue(report)}");
        PrintMessages(device);
    }

    public static bool PrintMessages(GpuDevice device)
    {
        string m = device.DrainMessages();
        if (m.Length > 0) Console.WriteLine($"\nDebug layer messages:\n{m}");
        return m.Length == 0;
    }
}