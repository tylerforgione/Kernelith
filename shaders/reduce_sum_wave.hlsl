#define RS "SRV(t0), UAV(u0), RootConstants(num32BitConstants=2, b0)"
#ifndef GROUP_SIZE
#define GROUP_SIZE 256
#endif

StructuredBuffer<float> In : register(t0);
RWStructuredBuffer<float> Partials : register(u0);
cbuffer Constants : register(b0) { uint N; uint NumGroups; }

groupshared float s[32]; // only holds 1 value per wave

[RootSignature(RS)]
[numthreads(GROUP_SIZE, 1, 1)]
void main (uint3 gid : SV_GroupID, uint3 gtid : SV_GroupThreadID)
{
    uint t = gtid.x;

    float acc = 0.0f;
    uint globalIdx = gid.x * GROUP_SIZE + t;
    uint gridStride = GROUP_SIZE * NumGroups;

    for (uint i = globalIdx; i < N; i += gridStride)
    {
        acc += In[i];
    }

    float w = WaveActiveSum(acc);
    
    uint lanes = WaveGetLaneCount();
    uint waveId = t / lanes;
    uint numWaves = GROUP_SIZE / lanes;

    if(WaveIsFirstLane()) s[waveId] = w;
    GroupMemoryBarrierWithGroupSync();

    if (waveId == 0)
    {
        float v = (t < numWaves) ? s[t] : 0.0f;
        float groupTotal = WaveActiveSum(v);
        if (t == 0) Partials[gid.x] = groupTotal;
    }
}