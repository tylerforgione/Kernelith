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
}