#define RS "SRV(t0), SRV(t1), UAV(u0), RootConstants(num32BitConstants=2, b0)"
#ifndef GROUP_SIZE
#define GROUP_SIZE 256
#endif

StructuredBuffer<float> A: register(t0);
StructuredBuffer<float> B: register(t1);
RWStructuredBuffer<float> C: register(u0);
cbuffer Constants : register(b0) { uint N; uint NumGroups; };

[RootSignature(RS)]
[numthreads(256, 1, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
    for (uint i = id.x; i < N; i += GROUP_SIZE * NumGroups)
        C[id.x] = A[id.x] + B[id.x];
}