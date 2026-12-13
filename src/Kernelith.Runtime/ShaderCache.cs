using System.Security.Cryptography;
using System.Text;

namespace Kernelith.Runtime;

public sealed class ShaderCache
{
    private readonly ShaderCompiler _compiler;
    private readonly string _directory;

    public int Hits { get; private set; }
    public int Misses { get; private set; }
    public ShaderCache(ShaderCompiler compiler, string directory)
    {
        _compiler = compiler;
        _directory = directory;

        Directory.CreateDirectory(directory);
    }

    static bool LooksLikeDxil(byte[] b) =>
        b.Length >= 4 && b[0] == (byte)'D' && b[1] == (byte)'X' && b[2] == (byte)'B' && b[3] == (byte)'C';

    public byte[] GetOrCompile(string source, string entry, string target, IReadOnlyDictionary<string, string>? defines = null, string sourceName = "shader.hlsl")
    {
        string key = Key(source, entry, target, defines, sourceName, _compiler.Version);
        string path = Path.Combine(_directory, key + ".dxil");

        if (File.Exists(path))
        {
            byte[] bytes = File.ReadAllBytes(path);

            if (LooksLikeDxil(bytes)) { Hits++; return bytes; }
        }

        Misses++;

        byte[] compiledBytes = _compiler.Compile(source, entry, target, defines, sourceName);
        string tmpPath = Path.Combine(_directory, $"{key}.{Environment.ProcessId}.tmp");

        File.WriteAllBytes(tmpPath, compiledBytes);
        File.Move(tmpPath, path, overwrite: true);

        return compiledBytes;
    }

    private static string Key(string source, string entry, string target, IReadOnlyDictionary<string, string>? defines, string sourceName, string dxcVersion)
    {
        var sb = new StringBuilder();
        sb.Append(dxcVersion).Append('\0').Append(target).Append('\0').Append(entry).Append('\0').Append(sourceName).Append('\0').Append(ShaderCompiler.Flags).Append('\0');
        if (defines != null)
            foreach (var (k, v) in defines.OrderBy(d => d.Key, StringComparer.Ordinal))
                sb.Append('k').Append('=').Append(v).Append('\0');
        sb.Append(source);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }
}