using System.Runtime.InteropServices;

using TerraFX.Interop.DirectX;

namespace Kernelith.Runtime.Tests;

[Collection("Gpu"), Trait("Category", "Gpu")]
public class WorkGraphTests(GpuFixture gpu, ITestOutputHelper output)
{
    [Fact]
    public void Create_HelloGraph_Succeeds()
    {
        Assert.SkipWhen(gpu.Device.QueryFeatures().WorkGraphsTier == D3D12_WORK_GRAPHS_TIER.D3D12_WORK_GRAPHS_TIER_NOT_SUPPORTED,
                        "no work graph support on this adapter");

        using var dxc = new ShaderCompiler();
        byte[] lib = dxc.Compile(TestShaders.Load("wg_hello.hlsl"), "", "lib_6_8", sourceName: "wg_hello.hlsl");

        WorkGraph graph;
        try { graph = new WorkGraph(gpu.Device, lib); }
        catch
        {
            output.WriteLine(gpu.Device.DrainMessages());   // why D3D12 rejected it; also stops it leaking into other tests
            throw;
        }

        using (graph)
        {
            // temporary diagnostics: what does the state object actually contain?
            output.WriteLine(graph.Describe());
            uint entry = graph.EntrypointIndex("Root");
            output.WriteLine($"backing memory: min {graph.BackingMinBytes} B, max {graph.BackingMaxBytes} B, entry Root = {entry}");

            string messages = gpu.Device.DrainMessages();
            output.WriteLine(messages);

            Assert.True(graph.BackingMaxBytes >= graph.BackingMinBytes);
            Assert.Equal(0u, entry);    // the only entry node
            Assert.Equal(string.Empty, messages);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EntryRecord { public uint Unused; }

    [Fact]
    public void Dispatch_HelloGraph_WritesExpectedRecordCount()
    {
        Assert.SkipWhen(gpu.Device.QueryFeatures().WorkGraphsTier == D3D12_WORK_GRAPHS_TIER.D3D12_WORK_GRAPHS_TIER_NOT_SUPPORTED,
                        "no work graph support on this adapter");
        var device = gpu.Device;

        using var dxc = new ShaderCompiler();
        using var graph = new WorkGraph(device, dxc.Compile(TestShaders.Load("wg_hello.hlsl"), "", "lib_6_8", sourceName: "wg_hello.hlsl"));
        using var counter = new GpuBuffer(device, sizeof(uint), GpuMemory.Default);
        using var zero = new GpuBuffer(device, sizeof(uint), GpuMemory.Upload);
        using var readback = new GpuBuffer(device, sizeof(uint), GpuMemory.Readback);
        using var cmd = new CommandList(device);

        zero.Write<uint>([0u]);
        cmd.Begin();
        cmd.Transition(counter, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST);
        cmd.Copy(counter, zero, sizeof(uint));                       // Counter[0] = 0
        cmd.DispatchGraph<EntryRecord>(graph, counter, [new EntryRecord()], graph.EntrypointIndex("Root"));
        cmd.Transition(counter, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_SOURCE);
        cmd.Copy(readback, counter, sizeof(uint));
        cmd.Submit();

        var result = new uint[1];
        readback.Read<uint>(result);

        Assert.Equal(string.Empty, device.DrainMessages());
        Assert.Equal(256u, result[0]);   // 1 record x 4 groups x 64 threads, one Child launch each
    }
}