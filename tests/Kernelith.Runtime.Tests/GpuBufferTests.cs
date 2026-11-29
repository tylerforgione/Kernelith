using Kernelith.Runtime;

using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

using static TerraFX.Interop.Windows.Windows;

namespace Kernelith.Runtime.Tests;

[Collection("Gpu"), Trait("Category", "Gpu")]
public unsafe class GpuBufferTests(GpuFixture gpu)
{
    [Theory]
    [InlineData(GpuMemory.Default)]
    [InlineData(GpuMemory.Upload)]
    [InlineData(GpuMemory.Readback)]
    public void Create_EachKind(GpuMemory memory)
    {
        var device = gpu.Device;
        using var buf = new GpuBuffer(device, 4 * 1024 * 1024, memory);

        var expectedState = memory switch
        {
            GpuMemory.Default => D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON,
            GpuMemory.Upload => D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_GENERIC_READ,
            GpuMemory.Readback => D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST,
            _ => throw new ArgumentOutOfRangeException(nameof(memory))
        };

        Assert.Equal(memory, buf.Memory);
        Assert.Equal(4UL * 1024 * 1024, buf.SizeInBytes);
        Assert.Equal(expectedState, buf.State);
        Assert.Equal(string.Empty, device.DrainMessages());
    }

    [Fact]
    public void Create_RoundsSizeUpTo4()
    {
        var device = gpu.Device;
        using var buf = new GpuBuffer(device, 10, GpuMemory.Default);

        Assert.Equal(12UL, buf.SizeInBytes);
        Assert.Equal(string.Empty, device.DrainMessages());
    }

    [Fact]
    public void Create_ZeroSize_Throws()
    {
        var device = gpu.Device;

        Assert.Throws<ArgumentOutOfRangeException>(() => new GpuBuffer(device, 0, GpuMemory.Default));
        Assert.Equal(string.Empty, device.DrainMessages());
    }

    [Fact]
    public void Write_Upload_Succeeds()
    {
        var device = gpu.Device;

        const int n = 1_000_000;
        var rng = new Random(87324);
        var data = new float[n];
        for (int i = 0; i < n; i++) data[i] = rng.NextSingle();

        using var buf = new GpuBuffer(device, (ulong)n * sizeof(float), GpuMemory.Upload);
        buf.Write<float>(data);

        Assert.Equal(string.Empty, device.DrainMessages());
    }

    [Theory]
    [InlineData(GpuMemory.Default)]
    [InlineData(GpuMemory.Readback)]
    public void Write_WrongKind_Throws(GpuMemory memory)
    {
        var device = gpu.Device;

        using var buf = new GpuBuffer(device, sizeof(float), memory);

        Assert.Throws<InvalidOperationException>(() => buf.Write(new float[] { 32f }));
        Assert.Equal(string.Empty, device.DrainMessages());
    }

    [Fact]
    public void Write_Oversized_Throws()
    {
        var device = gpu.Device;

        using var buf = new GpuBuffer(device, sizeof(float), GpuMemory.Upload);

        Assert.Throws<ArgumentException>(() => buf.Write(new float[] { 32f, 100f }));
        Assert.Equal(string.Empty, device.DrainMessages());
    }

    [Fact]
    public void Read_FreshReadback_IsZero()
    {
        var device = gpu.Device;
        using var buf = new GpuBuffer(device, 4096, GpuMemory.Readback);

        var dst = new float[1024];
        Array.Fill(dst, 123f);
        buf.Read<float>(dst);

        Assert.All(dst, v => Assert.Equal(0f, v));
        Assert.Equal(string.Empty, device.DrainMessages());
    }

    [Theory]
    [InlineData(GpuMemory.Default)]
    [InlineData(GpuMemory.Upload)]
    public void Read_WrongKind_Throws(GpuMemory memory)
    {
        var device = gpu.Device;
        using var buf = new GpuBuffer(device, 4096, memory);

        var dst = new float[1024];
        Array.Fill(dst, 123f);

        Assert.Throws<InvalidOperationException>(() => buf.Read<float>(dst));
        Assert.Equal(string.Empty, device.DrainMessages());
    }

    [Fact]
    public void Read_Oversized_Throws()
    {
        var device = gpu.Device;
        using var buf = new GpuBuffer(device, 4096, GpuMemory.Readback);

        var dst = new float[1025];
        Array.Fill(dst, 123f);

        Assert.Throws<ArgumentException>(() => buf.Read<float>(dst));
        Assert.Equal(string.Empty, device.DrainMessages());
    }
}