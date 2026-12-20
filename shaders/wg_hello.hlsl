struct ChildRecord { uint value; };
struct EntryRecord { uint unused; };

RWStructuredBuffer<uint> Counter : register(u0);

[Shader("node")]
[NodeLaunch("broadcasting")]
[NodeDispatchGrid(4, 1, 1)]
[NumThreads(64, 1, 1)]
[NodeIsProgramEntry]
void Root(DispatchNodeInputRecord<EntryRecord> input, [MaxRecords(64)] NodeOutput<ChildRecord> Child, uint3 dtid : SV_DispatchThreadId)
{
    ThreadNodeOutputRecords<ChildRecord> rec = Child.GetThreadNodeOutputRecords(1);
    rec.Get().value = dtid.x;
    rec.OutputComplete();
}

[Shader("node")]
[NodeLaunch("broadcasting")]
[NodeDispatchGrid(1, 1, 1)]
[NumThreads(1, 1, 1)]
void Child(DispatchNodeInputRecord<ChildRecord> input)
{
    InterlockedAdd(Counter[0], 1);
}