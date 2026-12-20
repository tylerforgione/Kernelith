using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.DirectX.DXC;
using static TerraFX.Interop.Windows.CLSID;
using static TerraFX.Interop.Windows.Windows;

namespace Kernelith.Runtime;

public sealed unsafe class ShaderCompiler : IDisposable
{
    private ComPtr<IDxcUtils> _utils;
    private ComPtr<IDxcCompiler3> _compiler;

    internal const string Flags = "-WX -Zi -Qembed_debug";
    public string Version { get; }

    public ShaderCompiler()
    {
        try
        {
            Guid clsidDxcUtils = CLSID_DxcUtils;
            Guid clsidDxcCompiler = CLSID_DxcCompiler;
            Check.ThrowIfFailed(DxcCreateInstance(&clsidDxcUtils, __uuidof<IDxcUtils>(), (void**)_utils.GetAddressOf()));
            Check.ThrowIfFailed(DxcCreateInstance(&clsidDxcCompiler, __uuidof<IDxcCompiler3>(), (void**)_compiler.GetAddressOf()));

            string dll = Path.Combine(AppContext.BaseDirectory, "dxcompiler.dll");
            Version = FileVersionInfo.GetVersionInfo(dll).FileVersion
                ?? throw new InvalidOperationException($"{dll} has no file version; the shader cache can't key on it.");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public byte[] Compile(string source, string entrypoint, string target, IReadOnlyDictionary<string, string>? defines = null, string sourceName = "shader.hlsl")
    {
        ObjectDisposedException.ThrowIf(_compiler.Get() == null, this);

        byte[] utf8 = Encoding.UTF8.GetBytes(source);
        fixed (byte* pSrc = utf8)
        {
            var buf = new DxcBuffer { Ptr = pSrc, Size = (nuint)utf8.Length, Encoding = DXC_CP_UTF8 };

            var args = new List<string> { sourceName, "-T", target };
            if (!string.IsNullOrEmpty(entrypoint)) { args.Add("-E"); args.Add(entrypoint); }
            args.AddRange(Flags.Split(' '));
            if (defines != null) foreach (var (k, v) in defines) { args.Add("-D"); args.Add($"{k}={v}"); }

            var ptrs = new nint[args.Count];
            try
            {
                for (int i = 0; i < args.Count; i++) ptrs[i] = Marshal.StringToHGlobalUni(args[i]);

                fixed (nint* pArgs = ptrs)
                {
                    using ComPtr<IDxcResult> result = default;
                    Check.ThrowIfFailed(_compiler.Get()->Compile(&buf, (char**)pArgs, (uint)args.Count, null, __uuidof<IDxcResult>(), (void**)result.GetAddressOf()));
                    HRESULT status;
                    Check.ThrowIfFailed(result.Get()->GetStatus(&status));

                    using ComPtr<IDxcBlobUtf8> errors = default;
                    result.Get()->GetOutput(DXC_OUT_KIND.DXC_OUT_ERRORS, __uuidof<IDxcBlobUtf8>(), (void**)errors.GetAddressOf(), null);
                    string errorText = errors.Get() != null && errors.Get()->GetStringLength() > 0
                        ? Encoding.UTF8.GetString((byte*)errors.Get()->GetStringPointer(), (int)errors.Get()->GetStringLength()) : string.Empty;

                    if (status.FAILED)
                        throw new ShaderCompilationException($"Compiling '{sourceName}' (entry '{entrypoint}', target {target}) failed:\n{errorText}", errorText);

                    using ComPtr<IDxcBlob> obj = default;
                    Check.ThrowIfFailed(result.Get()->GetOutput(DXC_OUT_KIND.DXC_OUT_OBJECT, __uuidof<IDxcBlob>(), (void**)obj.GetAddressOf(), null));

                    return new ReadOnlySpan<byte>(obj.Get()->GetBufferPointer(), (int)obj.Get()->GetBufferSize()).ToArray();
                }
            }
            finally
            {
                foreach (var p in ptrs) if (p != 0) Marshal.FreeHGlobal(p);
            }
        }
    }

    public void Dispose()
    {
        _compiler.Dispose();
        _utils.Dispose();
    }
}

public sealed class ShaderCompilationException(string message, string errors) : Exception(message)
{
    public string Errors { get; } = errors;
}