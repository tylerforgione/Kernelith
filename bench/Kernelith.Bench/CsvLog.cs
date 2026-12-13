using System.Globalization;
using System.Text.RegularExpressions;

using Kernelith.Runtime;

namespace Kernelith.Bench;

internal sealed class CsvLog : IDisposable
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly StreamWriter _w;
    private readonly string _prefix;   // timestamp,adapter,driver,agility: the same on every row
    public string FilePath { get; }

    private CsvLog(string path, string prefix)
    {
        FilePath = path;
        _prefix = prefix;
        _w = new StreamWriter(path);
        _w.WriteLine("timestamp_utc,adapter,driver,agility,kernel,n,group_size,rep,gpu_ms,gbps");
    }

    public static CsvLog Create(GpuDevice device)
    {
        var now = DateTime.UtcNow;
        string dir = Path.Combine(FindRepoRoot(), "bench", "results");
        Directory.CreateDirectory(dir);
        string slug = Regex.Replace(device.Adapter.Name, "[^A-Za-z0-9]+", "-").Trim('-');
        string prefix = string.Join(',', now.ToString("o", Inv), $"\"{device.Adapter.Name}\"",
                                    device.Adapter.DriverVersionString, device.AgilitySdkVersion.ToString(Inv));
        return new CsvLog(Path.Combine(dir, $"{now:yyyyMMdd-HHmmss}-{slug}.csv"), prefix);
    }

    public void Append(string kernel, int n, int groupSize, double[] ms, double bytesPerRep)
    {
        for (int r = 0; r < ms.Length; r++)
            _w.WriteLine(string.Join(',', _prefix, kernel, n.ToString(Inv), groupSize.ToString(Inv), r.ToString(Inv),
                ms[r].ToString("F6", Inv), Stats.Gbps(bytesPerRep, ms[r]).ToString("F2", Inv)));
    }

    public void Dispose() => _w.Dispose();

    private static string FindRepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "Kernelith.slnx"))) return d.FullName;
        return Directory.GetCurrentDirectory();
    }
}