#define RS "SRV(t0), SRV(t1), UAV(u0), RootConstants(Num32BitConstants=1, b0)"

StructuredBuffer<float> A: register(t0);
StructuredBuffer<float> B: register(t1);
RWStructuredBuffer<float> C: register(u0);
cbuffer Params : register(b0) { uint N; };

[RootSignature(RS)]
[numthreads(256, 1, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
    if (id.x < N) C[id.x] = A[id.x] + B[id.x];
}