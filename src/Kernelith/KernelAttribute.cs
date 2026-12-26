namespace Kernelith;

[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class KernelAttribute : Attribute
{
    public int GroupSize { get; set; } = 256;
}

public readonly struct Buffer<T> where T : unmanaged
{
    public T this[uint i] { get => throw Gpu.Only(); set => throw Gpu.Only(); }
}

public readonly struct ReadOnlyBuffer<T> where T : unmanaged
{
    public T this[uint i] => throw Gpu.Only();
}

public static class Threads
{
    public static uint X => throw Gpu.Only();
    public static uint Y => throw Gpu.Only();
    public static uint Z => throw Gpu.Only();
}

internal static class Gpu
{
    internal static Exception Only() => new InvalidOperationException("Kernel code only runs on GPU");
}
