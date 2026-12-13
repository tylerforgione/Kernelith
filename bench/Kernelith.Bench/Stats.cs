namespace Kernelith.Bench;

internal readonly record struct Stats(double Median, double Min, double P90)
{
    public static double Gbps(double bytesPerRep, double ms) => bytesPerRep / (ms * 1e6);

    public static Stats From(double[] ms)
    {
        var s = ms.Order().ToArray();
        double Pct(double f) => s[Math.Clamp((int)Math.Ceiling(f * s.Length) - 1, 0, s.Length - 1)];
        return new Stats(Pct(0.5), s[0], Pct(0.9));
    }

    public void Print(string kernel, double bytesPerRep) =>
        Console.WriteLine($"  {kernel,-11} median {Median:F4} ms ({Gbps(bytesPerRep, Median):F1} GB/s)   " +
                          $"min {Min:F4} ms ({Gbps(bytesPerRep, Min):F1} GB/s)   " +
                          $"p90 {P90:F4} ms ({Gbps(bytesPerRep, P90):F1} GB/s)");
}