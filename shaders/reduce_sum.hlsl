#define RS "SRV(t0), UAV(u0), RootConstants(num32BitConstants=2, b0)"
#ifndef GROUP_SIZE
#define GROUP_SIZE 256
#endif

StructuredBuffer<float> In : register(t0);
RWStructuredBuffer<float> Partials : register(u0);
cbuffer Constants : register(b0) { uint N; uint NumGroups; }

groupshared float s[GROUP_SIZE];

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

    s[t] = acc;
    GroupMemoryBarrierWithGroupSync();

    [unroll]
    for (uint stride = GROUP_SIZE / 2; stride > 0; stride >>= 1)
    {
        if (t < stride) s[t] += s[t + stride];
        GroupMemoryBarrierWithGroupSync();
    }

    if (t == 0) Partials[gid.x] = s[0];
}