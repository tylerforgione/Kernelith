namespace Kernelith.Runtime.Tests;

internal static class TestGpu
{
    // enumerate once per test run
    private static readonly Lazy<GpuAdapter> _adapter = new(() =>
    {
        string? filter = Environment.GetEnvironmentVariable("KERNELITH_ADAPTER");
        var all = GpuAdapter.Enumerate();
        if (all.Count == 0) throw new InvalidOperationException("No hardware GPU adapters found.");
        return filter is null ? all[0]
             : all.FirstOrDefault(a => a.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
               ?? throw new InvalidOperationException(
                    $"No adapter matches KERNELITH_ADAPTER='{filter}'. Found: {string.Join(", ", all.Select(a => a.Name))}");
    });

    public static GpuAdapter Adapter => _adapter.Value;
}

public sealed class GpuFixture : IDisposable
{
    public GpuDevice Device { get; } = new GpuDevice(TestGpu.Adapter, enableDebugLayer: true);
    public void Dispose() => Device.Dispose();
}

[CollectionDefinition("Gpu")]
public sealed class GpuCollection : ICollectionFixture<GpuFixture>;