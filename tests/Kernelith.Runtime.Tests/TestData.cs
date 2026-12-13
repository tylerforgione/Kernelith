using System.Runtime.InteropServices;

namespace Kernelith.Runtime.Tests;

internal static class TestData
{
    public static float[] RandomFloats(int n, int seed, float min = -1000f, float max = 1000f)
    {
        var rng = new Random(seed);
        var a = new float[n];
        for (int i = 0; i < n; i++) a[i] = min + rng.NextSingle() * (max - min);
        return a;
    }

    // compare raw bits, and report the first mismatch instead of "sequences differ"
    public static void AssertBitExact(float[] expected, float[] actual, int seed)
    {
        var e = MemoryMarshal.Cast<float, uint>(expected);
        var a = MemoryMarshal.Cast<float, uint>(actual);
        for (int i = 0; i < e.Length; i++)
            if (e[i] != a[i])
                Assert.Fail($"Pass {seed}: first mismatch at [{i}]: expected {expected[i]} (0x{e[i]:X8}), got {actual[i]} (0x{a[i]:X8})");
    }

    public static float[] RandomIntFloats(int n, int seed, int min = -8, int max = 8)
    {
        var rnd = new Random(seed);
        var a = new float[n];
        for (int i = 0; i < n; i++) a[i] = rnd.Next(min, max + 1);
        return a;
    }
}