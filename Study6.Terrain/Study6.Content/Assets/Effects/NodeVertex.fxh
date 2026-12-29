// NodeVertex.fxh: placing a landscape node's grid (Landscape.cs). Vertices hold their own height and that
// of the next coarser level's surface, and settle from one to the other with distance.
float3 NodeFrame;       // corner relative to the camera (xz), size
float2 Morph;           // distance settling starts at, one over its length
float SkirtDepth;

struct NodeInput
{
    float3 Grid : POSITION0;        // 0..1 across the node; y marks the skirt
    float3 Heights : TEXCOORD1;     // own, coarser, water
};

float3 PlaceNode(NodeInput vin, out float morph)
{
    float3 rel;
    rel.xz = NodeFrame.xy + vin.Grid.xz * NodeFrame.z;
    rel.y = vin.Heights.x - Eye.y;
    morph = saturate((length(rel) - Morph.x) * Morph.y);
    rel.y = lerp(vin.Heights.x, vin.Heights.y, morph) - Eye.y - vin.Grid.y * SkirtDepth;
    return rel;
}

// A node's maps hold 128 texels across it and one more all round (NodeLayout.MapSize).
float2 MapCoordinate(float2 grid)
{
    return (grid * 128.0 + 1.5) / 131.0;
}
