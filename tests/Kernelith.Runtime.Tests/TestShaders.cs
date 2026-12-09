// tests/Kernelith.Runtime.Tests/TestShaders.cs
namespace Kernelith.Runtime.Tests;

internal static class TestShaders
{
    public static string Load(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Shaders", name));
}