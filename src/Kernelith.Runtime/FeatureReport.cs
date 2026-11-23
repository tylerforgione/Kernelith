using TerraFX.Interop.DirectX;

namespace Kernelith.Runtime;

public sealed record FeatureReport(D3D_FEATURE_LEVEL MaxFeatureLevel, D3D_SHADER_MODEL ShaderModel, bool WaveOps, uint WaveLaneMin, uint WaveLaneMax, bool Int64ShaderOps, bool DoublePrecision,
D3D12_RESOURCE_BINDING_TIER ResourceBindingTier, bool Native16Bit, bool AtomicInt64Typed, bool GroupShared, bool AtomicInt64DescriptorHeap, D3D12_WORK_GRAPHS_TIER WorkGraphsTier);