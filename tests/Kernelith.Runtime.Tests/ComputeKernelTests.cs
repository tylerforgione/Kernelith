using System.Runtime.InteropServices;

using TerraFX.Interop.DirectX;

namespace Kernelith.Runtime.Tests;

[Collection("Gpu"), Trait("Category", "Gpu")]
public class ComputeKernelTests(GpuFixture gpu)
{
    private static string LoadShader(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Shaders", name));

    [Fact]
    public void Create_VectorAdd_Succeeds()
    {
        using var dxc = new ShaderCompiler();
        byte[] dxil = dxc.Compile(LoadShader("vector_add.hlsl"), "main", "cs_6_5", sourceName: "vector_add.hlsl");

        using var kernel = new ComputeKernel(gpu.Device, dxil);

        Assert.Equal(string.Empty, gpu.Device.DrainMessages());
    }

    [Fact]
    public void Create_WithoutEmbeddedRootSignature_Throws()
    {
        using var dxc = new ShaderCompiler();
        const string src = """
            RWStructuredBuffer<float> C : register(u0);
            [numthreads(64, 1, 1)]
            void main(uint3 id : SV_DispatchThreadID) { C[id.x] = 1.0f; }
            """;
        byte[] dxil = dxc.Compile(src, "main", "cs_6_5");

        Assert.ThrowsAny<Exception>(() => new ComputeKernel(gpu.Device, dxil));
        gpu.Device.DrainMessages();
    }


}