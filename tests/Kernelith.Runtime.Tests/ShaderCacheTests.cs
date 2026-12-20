using static Kernelith.Runtime.Tests.TestShaders;

namespace Kernelith.Runtime.Tests;

public sealed class ShaderCacheTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("kernelith-cache-");
    private readonly ShaderCompiler _dxc = new();
    private readonly string _src = Load("vector_add.hlsl");

    public void Dispose()
    {
        _dxc.Dispose();
        _dir.Delete(recursive: true);
    }

    private ShaderCache NewCache() => new(_dxc, _dir.FullName);

    private byte[] Get(ShaderCache cache, Dictionary<string, string>? defines = null) =>
        cache.GetOrCompile(_src, "main", "cs_6_5", defines, "vector_add.hlsl");

    [Fact]
    public void SameInputs_SecondCallHits()
    {
        var cache = NewCache();
        byte[] first = Get(cache);
        byte[] second = Get(cache);

        Assert.Equal(1, cache.Misses);
        Assert.Equal(1, cache.Hits);
        Assert.Equal(first, second);
    }

    [Fact]
    public void NewCacheInstance_SameDirectory_Hits()   // the point of a disk cache: survives between runs
    {
        byte[] first = Get(NewCache());
        var second = NewCache();
        byte[] again = Get(second);

        Assert.Equal(0, second.Misses);
        Assert.Equal(1, second.Hits);
        Assert.Equal(first, again);
    }

    [Fact]
    public void DifferentDefineValue_Misses()
    {
        var cache = NewCache();
        Get(cache, new() { ["GROUP_SIZE"] = "128" });
        Get(cache, new() { ["GROUP_SIZE"] = "256" });

        Assert.Equal(2, cache.Misses);
    }

    [Fact]
    public void DifferentDefineName_Misses()   // catches a key that hashes values but not names
    {
        var cache = NewCache();
        Get(cache, new() { ["GROUP_SIZE"] = "256" });
        Get(cache, new() { ["UNUSED"] = "256" });

        Assert.Equal(2, cache.Misses);
    }

    [Fact]
    public void DefineOrder_DoesNotMatter()
    {
        var cache = NewCache();
        Get(cache, new() { ["GROUP_SIZE"] = "256", ["EXTRA"] = "1" });
        Get(cache, new() { ["EXTRA"] = "1", ["GROUP_SIZE"] = "256" });

        Assert.Equal(1, cache.Misses);
        Assert.Equal(1, cache.Hits);
    }

    [Fact]
    public void CorruptFile_IsRecompiled()
    {
        var cache = NewCache();
        byte[] original = Get(cache);

        string file = Directory.GetFiles(_dir.FullName, "*.dxil").Single();
        File.WriteAllBytes(file, [1, 2, 3]);

        byte[] recovered = Get(cache);
        Assert.Equal(2, cache.Misses);
        Assert.Equal(original, recovered);
        Assert.Equal("DXBC"u8.ToArray(), File.ReadAllBytes(file)[..4]);   // the good file was written back
    }

    [Fact]
    public void CompileError_IsNotCached()
    {
        var cache = NewCache();
        const string bad = "[numthreads(1,1,1)] void main() { int x = ; }";

        Assert.Throws<ShaderCompilationException>(() => cache.GetOrCompile(bad, "main", "cs_6_5"));
        Assert.Empty(Directory.GetFiles(_dir.FullName));   // no .dxil and no leftover .tmp
    }
}