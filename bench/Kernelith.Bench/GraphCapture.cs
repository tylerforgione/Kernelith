using Kernelith.Runtime;

using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

internal static unsafe class GraphCapture
{
    private record struct EntryRecord(uint Unused);

    public static bool Run(GpuDevice device)
    {
        if (device.QueryFeatures().WorkGraphsTier == D3D12_WORK_GRAPHS_TIER.D3D12_WORK_GRAPHS_TIER_NOT_SUPPORTED)
        {
            Console.WriteLine($"  skipped: {device.Adapter.Name} has no work graph support");
            return true;   // don't fail if no support
        }

        Console.WriteLine("\n-- work graph capture --");
        string src = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Shaders", "wg_hello.hlsl"));

        using var dxc = new ShaderCompiler();
        using var graph = new WorkGraph(device, dxc.Compile(src, "", "lib_6_8", sourceName: "wg_hello.hlsl"));

        using var counter = new GpuBuffer(device, sizeof(uint), GpuMemory.Default);
        using var zero = new GpuBuffer(device, sizeof(uint), GpuMemory.Upload);
        using var readback = new GpuBuffer(device, sizeof(uint), GpuMemory.Readback);
        using var cmd = new CommandList(device);
        zero.Write<uint>([0u]);

        using ComPtr<IDXGraphicsAnalysis> ga = default;
        bool capturing = DXGIGetDebugInterface1(0u, __uuidof<IDXGraphicsAnalysis>(), (void**)ga.GetAddressOf()).SUCCEEDED;
        Console.WriteLine(capturing ? " PIX attached, capturing" : " PIX not attached, running without capture");

        device.WaitIdle();
        if (capturing) ga.Get()->BeginCapture();
        cmd.Begin();
        cmd.Transition(counter, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST);
        cmd.Copy(counter, zero, sizeof(uint));
        cmd.DispatchGraph<EntryRecord>(graph, counter, [new EntryRecord(0)], graph.EntrypointIndex("Root"));
        cmd.Transition(counter, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_SOURCE);
        cmd.Copy(readback, counter, sizeof(uint));
        cmd.Submit();
        if (capturing) ga.Get()->EndCapture();

        var result = new uint[1];
        readback.Read<uint>(result);
        Console.WriteLine($" child launches {result[0]} (expected 256)");
        return result[0] == 256;
    }
}