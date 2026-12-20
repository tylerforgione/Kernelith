using static Kernelith.Runtime.Tests.TestShaders;

namespace Kernelith.Runtime.Tests;

public class ShaderCompilerTests
{
    [Fact]
    public void Compile_VectorAdd_ProducesDxil()
    {
        using var dxc = new ShaderCompiler();
        byte[] dxil = dxc.Compile(Load("vector_add.hlsl"), "main", "cs_6_5", sourceName: "vector_add.hlsl");

        Assert.True(dxil.Length > 4);
        Assert.Equal("DXBC"u8.ToArray(), dxil[..4]);    // container magic, even for DXIL
    }

    [Fact]
    public void Compile_SyntaxError_Throws()
    {
        using var dxc = new ShaderCompiler();
        const string bad = "[numthreads(1,1,1)] void main() { int x = ; }";

        var ex = Assert.Throws<ShaderCompilationException>(() => dxc.Compile(bad, "main", "cs_6_5"));
        Assert.Contains("error", ex.Errors);
    }

    [Fact]
    public void Compile_Defines_ArePassedThrough()
    {
        using var dxc = new ShaderCompiler();
        const string src = """
            #ifndef FOO
            #error FOO missing
            #endif
            [numthreads(1,1,1)] void main() {}
            """;

        Assert.Throws<ShaderCompilationException>(() => dxc.Compile(src, "main", "cs_6_5"));
        dxc.Compile(src, "main", "cs_6_5", new Dictionary<string, string> { ["FOO"] = "1" });  // must not throw
    }

    [Fact]
    public void Compile_WgHello_DoesNotThrow()
    {
        using var dxc = new ShaderCompiler();
        byte[] dxil = dxc.Compile(Load("wg_hello.hlsl"), "", "lib_6_8", sourceName: "wg_hello.hlsl");

        Assert.True(dxil.Length > 4);
        Assert.Equal("DXBC"u8.ToArray(), dxil[..4]);
    }
}