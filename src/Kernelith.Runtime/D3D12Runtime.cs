using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.CLSID;
using static TerraFX.Interop.Windows.Windows;

namespace Kernelith.Runtime;

internal static unsafe class D3D12Runtime
{
    public const uint AgilitySdkVersion = 621;   // middle number of the package version; must match the DLL

    private static readonly object s_lock = new();
    private static ID3D12DeviceFactory* s_factory;   // lives for the whole process
    private static bool s_debugOn;

    public static ID3D12DeviceFactory* GetFactory(bool enableDebugLayer, out bool debugEnabled)
    {
        lock (s_lock)
        {
            if (s_factory == null)
            {
                using ComPtr<ID3D12SDKConfiguration1> cfg = default;
                Guid clsidCfg = CLSID_D3D12SDKConfiguration;
                Check.ThrowIfFailed(D3D12GetInterface(&clsidCfg, __uuidof<ID3D12SDKConfiguration1>(), (void**)cfg.GetAddressOf()));
                ID3D12DeviceFactory* factory = null;
                fixed (byte* path = ".\\D3D12\\\0"u8)   // relative to the .exe, null-terminated ANSI
                    Check.ThrowIfFailed(cfg.Get()->CreateDeviceFactory(AgilitySdkVersion, (sbyte*)path,
                        __uuidof<ID3D12DeviceFactory>(), (void**)&factory));
                s_factory = factory;
            }

            if (enableDebugLayer && !s_debugOn)
            {
                using ComPtr<ID3D12Debug> debug = default;
                Guid clsidDebug = CLSID_D3D12Debug;
                if (s_factory->GetConfigurationInterface(&clsidDebug, __uuidof<ID3D12Debug>(),
                        (void**)debug.GetAddressOf()).SUCCEEDED)
                {
                    debug.Get()->EnableDebugLayer();
                    s_debugOn = true;
                }
            }

            debugEnabled = s_debugOn;
            return s_factory;
        }
    }
}