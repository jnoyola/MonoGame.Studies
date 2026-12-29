// Foliage.fx: instanced trees, rocks and plants, and grass. Meshes are vertex coloured; alpha is how much
// the wind moves a vertex (plants), or how far up the blade it is (grass).
#include "Common.fxh"

float3 CellOrigin;          // of the instances, relative to the camera
float4 Wind;                // direction xz, strength, speed
float Inset;                // draws a solid thing's shadow this much smaller, so its levels of detail don't shade each other
float Fade;                 // 1 whole; below, a dithered share of the pixels
float2 ViewportSize;
float3 Watched;             // what the camera follows, relative to the camera; zero when it follows nothing
float4 GrassShape;          // height, width, distance it ends at, how much wider for blades thinned out
float4 Benders[8];          // what pushes grass aside: relative position, radius

struct PlantInput
{
    float3 Position : POSITION0;
    float3 Normal : NORMAL0;
    float4 Color : COLOR0;
    float4 Place : TEXCOORD1;       // instance: position in its cell, scale
    float4 Turn : COLOR1;           // instance: cos and sin of its yaw, tilt xz, as 0..1
    float4 Tint : COLOR2;           // instance: colour, phase
    float4 Tip : COLOR3;            // instance: grass tip colour, stiffness; for plants, their colour far away
};

struct PlantOutput
{
    float4 Position : SV_Position;
    float3 Rel : TEXCOORD0;
    float3 Normal : TEXCOORD1;
    float4 Color : TEXCOORD2;       // albedo, translucency
    float4 Screen : TEXCOORD3;
};

void Orient(PlantInput vin, out float3 offset, out float3 normal)
{
    float2 turn = vin.Turn.xy * 2.0 - 1.0;
    float3 p = vin.Position * vin.Place.w;
    p.xz = float2(p.x * turn.x + p.z * turn.y, p.z * turn.x - p.x * turn.y);
    normal = vin.Normal;
    normal.xz = float2(normal.x * turn.x + normal.z * turn.y, normal.z * turn.x - normal.x * turn.y);
    float2 tilt = vin.Turn.zw * 2.0 - 1.0;
    float3 up = float3(tilt.x, sqrt(saturate(1.0 - dot(tilt, tilt))), tilt.y);
    float3 right = normalize(float3(up.y, -up.x, 0));
    float3 forward = cross(right, up);
    offset = right * p.x + up * p.y + forward * p.z;
    normal = right * normal.x + up * normal.y + forward * normal.z;
}

float3 PlacePlant(PlantInput vin, out float3 normal)
{
    float3 offset;
    Orient(vin, offset, normal);
    float3 rel = CellOrigin + vin.Place.xyz + offset;
    // A slow lean of the whole plant and a quick flutter of its ends.
    float2 at = rel.xz + Eye.xz;
    float gust = sin(Time * Wind.w * 0.9 + dot(at, Wind.xy) * 0.05 + vin.Tint.w * 6.28) * 0.6 + 0.6;
    float flutter = sin(Time * Wind.w * 4.3 + vin.Position.x * 5.0 + vin.Position.y * 3.0 + vin.Tint.w * 6.28);
    rel.xz += Wind.xy * Wind.z * vin.Color.a * (gust * offset.y * 0.035 + flutter * 0.03);
    return rel;
}

PlantOutput VSPlant(PlantInput vin)
{
    PlantOutput vout;
    float3 normal;
    vout.Rel = PlacePlant(vin, normal);
    vout.Position = mul(float4(vout.Rel, 1), ViewProjection);
    // Far off a forest is one canopy: lit from above, and nearer the colour of its hill. Close by, single trees.
    float far = smoothstep(60.0, 700.0, length(vout.Rel)) * step(0.004, vin.Color.a);
    vout.Normal = normalize(lerp(normal, float3(0, 1, 0), far * 0.45));
    // Bark keeps its own colour: its sway is an odd number (PlantBuilder.Vertex).
    float own = step(0.5, frac(vin.Color.a * 127.5 + 0.25));
    vout.Color = float4(lerp(ToLinear(vin.Color.rgb), 1.0, far * 0.2) * lerp(lerp(ToLinear(vin.Tint.rgb), ToLinear(vin.Tip.rgb), far), 1.0, own), vin.Color.a);
    vout.Screen = vout.Position;
    return vout;
}

float3 ShadePlant(PlantOutput pin, float3 n)
{
    float shadow = min(CascadeShadow(pin.Rel, n), HorizonShadow(pin.Rel)) * CloudShadow(pin.Rel);
    float light = SunLight(n, shadow);
    float3 view = normalize(-pin.Rel);
    // Leaves glow with the sun behind them.
    float behind = saturate(dot(-n, SunDirection) * 0.5 + 0.35) * pow(saturate(dot(-view, SunDirection)), 3.0) * shadow * pin.Color.a;
    float edge = pow(1.0 - saturate(dot(n, view)), 4.0) * Bands.w * light;
    return pin.Color.rgb * (SunColor * (light + behind) + Ambient(n, light)) + SkyAmbient * edge * 0.6;
}

float4 PSPlant(PlantOutput pin) : SV_Target0
{
    return ToScene(ShadePlant(pin, normalize(pin.Normal)), pin.Rel);
}

void Dither(float4 screen, float fade)
{
    float threshold = DitherPattern(screen, ViewportSize) + 0.03;
    // Above zero keeps the low thresholds, below zero the rest: two levels of detail add up to one.
    clip(fade >= 0.0 ? fade - threshold : threshold + fade);
}

float4 PSPlantFading(PlantOutput pin) : SV_Target0
{
    Dither(pin.Screen, Fade);
    return PSPlant(pin);
}

// For plants close by: leaves the camera is among dissolve, and so do those between it and what it follows.
float4 PSPlantNear(PlantOutput pin) : SV_Target0
{
    float whole = smoothstep(0.8, 2.4, length(pin.Rel));
    float reach = length(Watched);
    float3 along = Watched / max(reach, 0.01);
    float depth = dot(pin.Rel, along);
    float aside = length(pin.Rel - along * depth);
    float inFront = 1.0 - smoothstep(reach - 1.0, reach - 0.3, depth);
    Dither(pin.Screen, min(whole, lerp(1.0, smoothstep(0.9, 1.7, aside), inFront)));
    return PSPlant(pin);
}

PlantOutput VSGrass(PlantInput vin)
{
    PlantOutput vout;
    float up = vin.Color.a;
    float2 turn = vin.Turn.xy * 2.0 - 1.0;
    float3 base = CellOrigin + vin.Place.xyz;
    float distance = length(base);
    // Shrinks into the ground toward its end, so it never pops; wider where fewer clumps are drawn.
    float reach = 1.0 - smoothstep(GrassShape.z * 0.7, GrassShape.z, distance);
    float3 p = vin.Position * float3(GrassShape.y * GrassShape.w, 1, GrassShape.y * GrassShape.w);
    p.xz = float2(p.x * turn.x + p.z * turn.y, p.z * turn.x - p.x * turn.y);
    float height = GrassShape.x * vin.Place.w * reach;
    float3 rel = base + float3(p.x, p.y * height, p.z);

    // The wind rolls over it in waves.
    float2 at = base.xz + Eye.xz;
    float wave = sin(dot(at, Wind.xy) * 0.35 - Time * Wind.w * 1.6 + sin(at.x * 0.11 + at.y * 0.07) * 2.0) * 0.5 + 0.5;
    float quiver = sin(Time * Wind.w * 5.0 + vin.Tint.w * 40.0) * 0.12;
    float2 lean = Wind.xy * Wind.z * (wave * 0.55 + 0.1 + quiver);
    for (int i = 0; i < 8; ++i)
    {
        float3 away = rel - Benders[i].xyz;
        float close = saturate(1.0 - length(away) / max(Benders[i].w, 0.01));
        lean += away.xz / max(length(away.xz), 0.05) * close * 1.7;
    }
    lean *= up * up * height * (1.0 - vin.Tip.a * 0.5);
    rel.xz += lean;
    rel.y -= dot(lean, lean) / max(height, 0.05) * 0.45;

    vout.Rel = rel;
    vout.Position = mul(float4(rel, 1), ViewProjection);
    // Lit as the ground it stands on, so far grass and bare ground are one field.
    float2 tilt = vin.Turn.zw * 2.0 - 1.0;
    float3 ground = float3(tilt.x, sqrt(saturate(1.0 - dot(tilt, tilt))), tilt.y);
    vout.Normal = normalize(ground + float3(p.x, 0, p.z) * 0.35 * up);
    float3 color = lerp(ToLinear(vin.Tint.rgb), ToLinear(vin.Tip.rgb), up * up * saturate(1.3 - distance / GrassShape.z));
    vout.Color = float4(color * lerp(0.62 + 0.38 * saturate(distance / 45.0), 1.0, up), 0.6 * up);
    vout.Screen = vout.Position;
    return vout;
}

ShadowOutput VSPlantShadow(PlantInput vin)
{
    float3 normal;
    float3 rel = PlacePlant(vin, normal);
    rel -= normal * Inset * vin.Place.w;
    return ToShadow(rel);
}

TECHNIQUE(Plant, VSPlant, PSPlant)
TECHNIQUE(PlantFading, VSPlant, PSPlantFading)
TECHNIQUE(PlantNear, VSPlant, PSPlantNear)
TECHNIQUE(Grass, VSGrass, PSPlant)
TECHNIQUE(PlantShadow, VSPlantShadow, PSShadow)
