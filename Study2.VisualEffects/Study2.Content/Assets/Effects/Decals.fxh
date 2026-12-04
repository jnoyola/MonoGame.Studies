// Decals.fxh
// Forward decals (see Study2.Game/Rendering/Decals.cs): every surface shader that receives decals loops
// over this frame's list and tints its albedo where a decal's box covers the pixel, before lighting, so
// decals are lit, fogged and shadowed exactly like the surface under them; a decal may also emit light
// (embers in a scorch), added after lighting. Cf. Godot 4's Decal node
// (clustered forward) and id's clustered decals in Doom (2016) (Sousa, "The devil is in the details",
// SIGGRAPH 2016). Usage: include this file after LightingFunctions.fxh, call ApplyDecals on the albedo
// before lighting and add the emission it returns after.

#define MAX_DECALS 16          // DecalList.Capacity
#define DECAL_SLOT_TEXELS 256  // DecalAtlas.SlotSize

float4 DecalCenter[MAX_DECALS];  // xyz centre, w = 1 / half depth (projection along -Y)
float4 DecalAxes[MAX_DECALS];    // world-to-decal rotation about Y (cos, -sin of the yaw); 1 / half width, 1 / half length
float4 DecalRect[MAX_DECALS];    // atlas uv offset xy, scale zw
float4 DecalColor[MAX_DECALS];   // albedo rgb, opacity a (0 = unused slot)
float4 DecalShape[MAX_DECALS];   // erosion threshold, edge hardness, glow edge softness, mask density
float4 DecalEmission[MAX_DECALS]; // emitted rgb (HDR, times intensity); a = mask threshold of the glowing part
float DecalAtlasMips;

texture DecalAtlas;
sampler2D DecalAtlasSampler = sampler_state
{
    Texture = <DecalAtlas>;
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = Linear;
    AddressU = Clamp;
    AddressV = Clamp;
};

// Faces steeper than this from horizontal fade the decal out, so a ground mark doesn't smear down the
// sides of objects standing in it (cf. Godot's Decal Normal Fade, Unity's decal Angle Fade).
static const float DecalNormalFadeStart = 0.35;
static const float DecalNormalFadeEnd = 0.7;
// The last part of the box's depth fades out, so the mark doesn't end in a hard cut on raised
// surfaces (cf. Godot's Upper/Lower Fade).
static const float DecalDepthFade = 0.3;

float3 ApplyDecals(float3 albedo, float3 worldPos, float3 n, out float3 emission)
{
    emission = 0;
    // Footprint of one pixel on the surface, in world units: picks the atlas mip per decal so distant
    // marks don't shimmer (the loop's texture fetches are in branches, which have no derivatives).
    float footprint = max(length(ddx(worldPos)), length(ddy(worldPos)));
    float facing = smoothstep(DecalNormalFadeStart, DecalNormalFadeEnd, n.y);

    for (int i = 0; i < MAX_DECALS; ++i)
    {
        float4 color = DecalColor[i];
        float3 offset = worldPos - DecalCenter[i].xyz;
        float4 axes = DecalAxes[i];
        // Into the decal's box: yaw about Y, then normalize to -1..1 on every axis.
        float2 local = float2(axes.x * offset.x + axes.y * offset.z, -axes.y * offset.x + axes.x * offset.z) * axes.zw;
        float depth = abs(offset.y) * DecalCenter[i].w;
        if (color.a > 0.0 && max(abs(local.x), abs(local.y)) < 1.0 && depth < 1.0)
        {
            // Image top toward +Z, as world-aligned sprites map their masks (seen from above, the
            // mask reads as authored).
            float2 uv = DecalRect[i].xy + (local * float2(0.5, -0.5) + 0.5) * DecalRect[i].zw;
            float4 shape = DecalShape[i];
            float texelsPerUnit = DECAL_SLOT_TEXELS * 0.5 * max(axes.z, axes.w);
            float lod = clamp(log2(max(footprint * texelsPerUnit, 1e-4)), 0.0, DecalAtlasMips);
            float mask = tex2Dlod(DecalAtlasSampler, float4(uv, 0.0, lod)).r;
            float coverage = smoothstep(shape.x, shape.x + (1.0 - shape.y), mask);
            float fade = facing * saturate((1.0 - depth) / DecalDepthFade);
            // Mask density: opacity follows the mask (dense centre, thin streaks), reaching full where the
            // mask is above ~0.6.
            float density = lerp(1.0, saturate(mask * 1.6), shape.w);
            albedo = lerp(albedo, color.rgb, coverage * density * color.a * fade);
            float4 glow = DecalEmission[i];
            // The glow stays within the revealed part of the decal (it grows and recedes with it); its
            // edge gradient is centred on the threshold, so softness changes the blend, not the size.
            float glowThreshold = max(glow.a, shape.x);
            emission += glow.rgb * smoothstep(glowThreshold - 0.5 * shape.z, glowThreshold + 0.5 * shape.z, mask)
                      * coverage * fade;
        }
    }
    return albedo;
}
