// Terrain.fx: the ground. Up to eight surfaces blend by weight and by their relief; each pixel samples
// only those present. Cliffs are textured from the sides. The faceted technique draws whole triangles in
// one colour for low-poly worlds, with no textures at all.
#include "Common.fxh"
#include "NodeVertex.fxh"

TEXTURE(ShapeMap, Clamp, Anisotropic, Linear)
TEXTURE(WeightMapA, Clamp, Linear, Linear)
TEXTURE(WeightMapB, Clamp, Linear, Linear)
// One per surface: normal xy, relief, tone (SurfacePatterns.cs).
TEXTURE(Pattern0, Wrap, Anisotropic, Linear)
TEXTURE(Pattern1, Wrap, Anisotropic, Linear)
TEXTURE(Pattern2, Wrap, Anisotropic, Linear)
TEXTURE(Pattern3, Wrap, Anisotropic, Linear)
TEXTURE(Pattern4, Wrap, Anisotropic, Linear)
TEXTURE(Pattern5, Wrap, Anisotropic, Linear)
TEXTURE(Pattern6, Wrap, Anisotropic, Linear)
TEXTURE(Pattern7, Wrap, Anisotropic, Linear)
TEXTURE(TrackMap, Clamp, Linear, None)

float3 LowColors[8], HighColors[8];
float4 Tiling[2];           // one over each surface's repeat, metres
float4 Softness[2];         // how deep feet sink into each surface
float4 Shine[2];
float4 Texturing;           // tone contrast, relief of light, sharpness of blends, large-scale variation
float4 Strata;              // layered rock: amount, one over the layers' height; contour lines: amount, spacing
float3 StrataColor;
float3 WaterTint;
float WetReach;             // how far above the water the wash wets the ground
float WaterPaint;           // 1 paints water into the ground, on nodes too coarse to hold a river's mesh
float4 TrackFrame;          // world xz of the tracks' corner relative to the camera, one over their size, texel
float4 Brush;               // the sculpting ring: relative xz, radius, strength

struct TerrainOutput
{
    float4 Position : SV_Position;
    float3 Rel : TEXCOORD0;
    float4 Grid : TEXCOORD1;        // node uv, morph, world height
    float3 World : TEXCOORD2;       // xz, and how far under water
};

TerrainOutput VSTerrain(NodeInput vin)
{
    TerrainOutput vout;
    float morph;
    float3 rel = PlaceNode(vin, morph);
    vout.Position = mul(float4(rel, 1), ViewProjection);
    vout.Rel = rel;
    vout.Grid = float4(vin.Grid.xz, morph, rel.y + Eye.y);
    vout.World = float3(rel.xz + Eye.xz, vin.Heights.z - vout.Grid.w);
    return vout;
}

struct Ground
{
    float3 Color;
    float2 Tilt;
    float Shine;
};

// Large soft variation, so a plain of one surface isn't one colour.
float Variation(float2 world)
{
    return tex2D(NoiseMapSampler, world / 210.0).g * 0.6 + tex2D(NoiseMapSampler, world / 37.0).b * 0.4;
}

float3 RockColor(float3 low, float3 high, float tone, float2 world, float height, float2 dx, float2 dy, float hx, float hy)
{
    float wander = tex2Dgrad(NoiseMapSampler, world / 300.0, dx / 300.0, dy / 300.0).r * 9.0;
    float layer = tex2Dgrad(NoiseMapSampler, float2((height + wander) * Strata.y, 0.37), float2(hx * Strata.y, 0), float2(hy * Strata.y, 0)).a;
    float3 color = lerp(low, high, tone);
    return lerp(color, lerp(low, StrataColor, smoothstep(0.35, 0.65, layer)) * (0.75 + 0.5 * tone), Strata.x);
}

// Relief decides who shows at a border: grass keeps to the cracks between stones.
#define SURFACE(index, weight, tiling, shine) \
    [branch] if (weight > 0.012) \
    { \
        float4 p = tex2Dgrad(Pattern##index##Sampler, world * tiling, dx * tiling, dy * tiling); \
        float share = weight * (0.12 + pow(abs(p.b), Texturing.z)); \
        float tone = saturate(0.5 + (p.a - 0.5) * Texturing.x + broad); \
        color += lerp(LowColors[index], HighColors[index], tone) * share; \
        tilt += (p.rg * 2.0 - 1.0) * share; \
        gloss += shine * share; \
        total += share; \
    }

Ground Blend(float4 a, float4 b, float3 n, float2 world, float height)
{
    float3 color = 0;
    float2 tilt = 0;
    float gloss = 0;
    float total = 1e-4;
    float2 dx = ddx(world), dy = ddy(world);
    float hx = ddx(height), hy = ddy(height);
    float broad = (Variation(world) - 0.5) * Texturing.w;

    SURFACE(0, a.x, Tiling[0].x, Shine[0].x)
    SURFACE(1, a.y, Tiling[0].y, Shine[0].y)
    SURFACE(2, a.z, Tiling[0].z, Shine[0].z)
    SURFACE(3, a.w, Tiling[0].w, Shine[0].w)
    SURFACE(4, b.x, Tiling[1].x, Shine[1].x)
    SURFACE(6, b.z, Tiling[1].z, Shine[1].z)
    SURFACE(7, b.w, Tiling[1].w, Shine[1].w)

    // Rock, seen along whichever axis it faces most (two taps of a triplanar three: its top is other
    // surfaces' business).
    [branch] if (b.y > 0.012)
    {
        float t = Tiling[1].y;
        float2 facing = abs(n.xz) + 0.02;
        facing = facing * facing * facing;
        facing /= facing.x + facing.y;
        float4 p = tex2Dgrad(Pattern5Sampler, float2(world.y, -height) * t, float2(dx.y, -hx) * t, float2(dy.y, -hy) * t) * facing.x
            + tex2Dgrad(Pattern5Sampler, float2(world.x, -height) * t, float2(dx.x, -hx) * t, float2(dy.x, -hy) * t) * facing.y;
        float share = b.y * (0.12 + pow(abs(p.b), Texturing.z));
        float tone = saturate(0.5 + (p.a - 0.5) * Texturing.x + broad);
        color += RockColor(LowColors[5], HighColors[5], tone, world, height, dx, dy, hx, hy) * share;
        tilt += (p.rg * 2.0 - 1.0) * share;
        gloss += Shine[1].y * share;
        total += share;
    }
    Ground ground;
    ground.Color = color / total;
    ground.Tilt = tilt / total;
    ground.Shine = gloss / total;
    return ground;
}

float3 Light(float3 albedo, float3 n, float open, float shine, float3 rel)
{
    float shadow = min(CascadeShadow(rel, n), HorizonShadow(rel)) * CloudShadow(rel);
    float light = SunLight(n, shadow);
    float3 view = normalize(-rel);
    float3 color = albedo * (SunColor * light + Ambient(n, light) * open);
    float glint = pow(saturate(dot(n, normalize(view + SunDirection))), 38.0) * shine;
    float edge = pow(1.0 - saturate(dot(n, view)), 4.0);
    return color + SunColor * light * glint + SkyAmbient * edge * (shine * 0.35 + Bands.w * light);
}

float3 Marks(float3 color, float3 rel, float height)
{
    // Contour lines, a pixel or so wide at any distance; every fifth is heavier.
    float level = height / Strata.w;
    float width = max(fwidth(level), 1e-5);
    float apart = abs(frac(level - 0.5) - 0.5);
    float heavy = abs(frac(level * 0.2 - 0.5) - 0.5) * 5.0;
    float ink = max((1.0 - saturate(apart / width - 0.35)) * 0.55, 1.0 - saturate(heavy / width - 0.9)) * saturate(1.6 - width * 3.0);
    color *= 1.0 - Strata.z * ink * 0.75;

    float ring = abs(length(rel.xz - Brush.xy) - Brush.z);
    float inside = saturate(1.0 - length(rel.xz - Brush.xy) / max(Brush.z, 0.01));
    float line_ = 1.0 - saturate(ring / (0.03 * Brush.z + 0.05));
    return color + Brush.w * (line_ * 0.9 + inside * 0.05);
}

float3 UnpackNormal(float2 xz)
{
    float3 n;
    n.xz = xz * 2.0 - 1.0;
    n.y = sqrt(saturate(1.0 - dot(n.xz, n.xz)));
    return n;
}

float4 ShadeTerrain(TerrainOutput pin, float4 shape)
{
    float2 uv = MapCoordinate(pin.Grid.xy);
    float4 a = tex2D(WeightMapASampler, uv);
    float4 b = tex2D(WeightMapBSampler, uv);
    float3 n = UnpackNormal(shape.xy);

    Ground ground = Blend(a, b, n, pin.World.xy, pin.Grid.w);

    // Tracks press soft ground down: a dent in the light and darker, packed colour.
    float2 trackUv = (pin.Rel.xz - TrackFrame.xy) * TrackFrame.z;
    float soft = dot(a, Softness[0]) + dot(b, Softness[1]);
    float pressed = tex2Dlod(TrackMapSampler, float4(trackUv, 0, 0)).r;
    float2 dent = float2(tex2Dlod(TrackMapSampler, float4(trackUv + float2(TrackFrame.w, 0), 0, 0)).r,
        tex2Dlod(TrackMapSampler, float4(trackUv + float2(0, TrackFrame.w), 0, 0)).r) - pressed;
    float inWindow = step(max(abs(trackUv.x - 0.5), abs(trackUv.y - 0.5)), 0.49);
    soft *= inWindow;

    float near = saturate(1.35 - length(pin.Rel) * 0.004);
    float2 lean = ground.Tilt * Texturing.y * near + dent * soft * 2.2;
    n = normalize(float3(n.x + lean.x, n.y, n.z + lean.y));

    float3 albedo = ground.Color * (1.0 - pressed * soft * 0.42);
    float depth = shape.a * shape.a * 40.0;
    // Wet as far up as the wash reaches, and below.
    float wet = smoothstep(-WetReach, -0.01, pin.World.z + (Variation(pin.World.xy * 9.0) - 0.5) * 0.1);
    albedo *= 1.0 - 0.42 * wet;
    float3 color = Light(albedo, n, shape.b, ground.Shine, pin.Rel);
    float painted = WaterPaint * saturate(depth * 1.5);
    float3 mirror = SkyColor(reflect(normalize(pin.Rel), float3(0, 1, 0)));
    color = lerp(color, WaterTint * (SunColor * 0.35 + SkyAmbient) * 0.7 + mirror * 0.35, painted);

    color = Marks(color, pin.Rel, pin.Grid.w);
    return ToScene(color, pin.Rel);
}

float4 SampleShape(TerrainOutput pin)
{
    // A vertex on its way to the coarser level takes coarser light with it.
    return tex2Dbias(ShapeMapSampler, float4(MapCoordinate(pin.Grid.xy), 0, pin.Grid.z));
}

float4 PSTerrain(TerrainOutput pin) : SV_Target0
{
    return ShadeTerrain(pin, SampleShape(pin));
}

// Only nodes with holes pay for discarding.
float4 PSTerrainHoles(TerrainOutput pin) : SV_Target0
{
    float4 shape = SampleShape(pin);
    clip(shape.b - 0.17);
    return ShadeTerrain(pin, shape);
}

// Whole triangles: the normal of the plane itself, and the maps read at its middle.
float4 ShadeFacets(TerrainOutput pin, uniform bool holes)
{
    float2 cell = pin.Grid.xy * 64.0;
    float2 corner = floor(cell);
    float2 within = cell - corner;
    float2 middle = corner + (within.x >= within.y ? float2(0.667, 0.333) : float2(0.333, 0.667));
    float2 uv = MapCoordinate(middle / 64.0);
    float2 dx = ddx(pin.Grid.xy), dy = ddy(pin.Grid.xy);
    float4 shape = tex2Dgrad(ShapeMapSampler, uv, dx, dy);
    if (holes)
        clip(shape.b - 0.17);
    float4 a = tex2Dgrad(WeightMapASampler, uv, dx, dy);
    float4 b = tex2Dgrad(WeightMapBSampler, uv, dx, dy);
    float3 n = normalize(cross(ddx(pin.Rel), ddy(pin.Rel)));
    n *= sign(n.y);

    // The strongest surfaces win, so borders follow the triangles.
    a = pow(a, 3.0);
    b = pow(b, 3.0);
    float2 world = pin.World.xy + (middle - cell) * NodeFrame.z / 64.0;
    float tone = saturate(0.5 + (frac(sin(dot(floor(world * 2.0), float2(12.9898, 78.233))) * 43758.5) - 0.5) * 0.35
        + (tex2Dlod(NoiseMapSampler, float4(world / 210.0, 0, 0)).g - 0.5) * Texturing.w);
    float3 color = 0;
    float total = 1e-4;
#define FACET(index, weight) color += lerp(LowColors[index], HighColors[index], tone) * weight; total += weight;
    FACET(0, a.x) FACET(1, a.y) FACET(2, a.z) FACET(3, a.w) FACET(4, b.x) FACET(6, b.z) FACET(7, b.w)
    color += lerp(lerp(LowColors[5], HighColors[5], tone), StrataColor,
        Strata.x * step(0.5, tex2Dlod(NoiseMapSampler, float4(pin.Grid.w * Strata.y, 0.37, 0, 0)).a)) * b.y;
    total += b.y;
    float depth = shape.a * shape.a * 40.0;
    float3 albedo = color / total * (1.0 - 0.4 * saturate(depth * 2.0));
    float3 lit = Light(albedo, n, lerp(1.0, shape.b, 0.6), 0, pin.Rel);
    lit = lerp(lit, WaterTint * (SunColor * 0.35 + SkyAmbient), WaterPaint * saturate(depth * 1.5));
    return ToScene(Marks(lit, pin.Rel, pin.Grid.w), pin.Rel);
}

float4 PSFacets(TerrainOutput pin) : SV_Target0 { return ShadeFacets(pin, false); }
float4 PSFacetsHoles(TerrainOutput pin) : SV_Target0 { return ShadeFacets(pin, true); }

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
    return float4(color * color, length(pin.Rel));
}

ShadowOutput VSShadow(NodeInput vin)
{
    float morph;
    float3 rel = PlaceNode(vin, morph);
    rel.y -= SkirtDepth;    // a coarser mesh is sunk by about its error, or it would shade the finer ground it casts on
    return ToShadow(rel);
}

TECHNIQUE(Textured, VSTerrain, PSTerrain)
TECHNIQUE(TexturedHoles, VSTerrain, PSTerrainHoles)
TECHNIQUE(Faceted, VSTerrain, PSFacets)
TECHNIQUE(FacetedHoles, VSTerrain, PSFacetsHoles)
TECHNIQUE(Levels, VSTerrain, PSLevels)
TECHNIQUE(Shadow, VSShadow, PSShadow)
