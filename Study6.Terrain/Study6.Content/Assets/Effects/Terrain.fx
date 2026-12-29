// Terrain.fx: the ground, in plain colours by slope and height.
#include "Common.fxh"
#include "NodeVertex.fxh"

TEXTURE(ShapeMap, Clamp, Anisotropic, Linear)      // normal xz, openness, road

struct TerrainOutput
{
    float4 Position : SV_Position;
    float3 Rel : TEXCOORD0;
    float4 Grid : TEXCOORD1;        // node uv, morph, world height
};

TerrainOutput VSTerrain(NodeInput vin)
{
    TerrainOutput vout;
    float morph;
    float3 rel = PlaceNode(vin, morph);
    vout.Position = mul(float4(rel, 1), ViewProjection);
    vout.Rel = rel;
    vout.Grid = float4(vin.Grid.xz, morph, rel.y + Eye.y);
    return vout;
}

float3 UnpackNormal(float2 xz)
{
    float3 n;
    n.xz = xz * 2.0 - 1.0;
    n.y = sqrt(saturate(1.0 - dot(n.xz, n.xz)));
    return n;
}

float4 PSPlain(TerrainOutput pin) : SV_Target0
{
    // A vertex on its way to the coarser level takes coarser light with it.
    float4 shape = tex2Dbias(ShapeMapSampler, float4(MapCoordinate(pin.Grid.xy), 0, pin.Grid.z));
    float3 n = UnpackNormal(shape.xy);

    float3 albedo = float3(0.13, 0.21, 0.06);
    albedo = lerp(albedo, float3(0.80, 0.86, 0.94), smoothstep(290.0, 380.0, pin.Grid.w));     // snow
    albedo = lerp(albedo, float3(0.22, 0.20, 0.175), smoothstep(0.84, 0.74, n.y));             // rock, too steep for either
    albedo = lerp(albedo, float3(0.30, 0.22, 0.13), shape.a);                                  // road
    float3 color = albedo * (SunColor * saturate(dot(n, SunDirection)) + Ambient * shape.b);
    return ToScreen(color, pin.Rel);
}

// Levels of detail in colour, with the mesh drawn over them.
float4 PSLevels(TerrainOutput pin) : SV_Target0
{
    float level = log2(NodeFrame.z / 64.0);
    float3 color = 0.55 + 0.45 * cos(6.2832 * (level * 0.21 + float3(0.0, 0.33, 0.67)));
    float3 n = UnpackNormal(tex2D(ShapeMapSampler, MapCoordinate(pin.Grid.xy)).xy);
    float2 cell = pin.Grid.xy * 64.0;
    float2 edge = abs(frac(cell - 0.5) - 0.5) / max(fwidth(cell), 1e-4);
    float2 border = min(pin.Grid.xy, 1.0 - pin.Grid.xy) / max(fwidth(pin.Grid.xy), 1e-5);
    color *= 0.35 + 0.65 * saturate(dot(n, SunDirection));
    color *= lerp(0.7, 1.0, saturate(min(edge.x, edge.y)));
    color = lerp(color, 1.0, pin.Grid.z * 0.35);
    color *= saturate(min(border.x, border.y) * 0.5);
    return float4(color, 1);
}

TECHNIQUE(Plain, VSTerrain, PSPlain)
TECHNIQUE(Levels, VSTerrain, PSLevels)
