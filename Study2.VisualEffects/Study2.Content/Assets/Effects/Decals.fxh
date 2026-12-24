// Decals.fxh
// Clustered forward decals (see Study2.Game/Rendering/Decals.cs): every surface shader that receives decals
// loops over its cluster's decals and tints its albedo where a decal's box covers the pixel, before
// lighting, so decals are lit exactly like the surface under them; a decal may also emit light
// (embers in a scorch), added after lighting. Cf. Godot 4's Decal node
// (clustered forward) and id's clustered decals in Doom (2016) (Sousa, "The devil is in the details",
// SIGGRAPH 2016). Usage: include this file after LightingFunctions.fxh, call ApplyDecals on the albedo
// before lighting and add the emission it returns after.

#define MAX_CLUSTER_DECALS 32   // DecalList.MaxDecalsPerCluster: decals a pixel evaluates at most

// Clustered decals (Decals.cs): each decal's data, six rows (v = (row + 0.5) / 6):
//   0: xyz centre, w = 1 / half depth (projection along -Y)
//   1: world-to-decal rotation about Y (cos, -sin of the yaw); 1 / half width, 1 / half length
//   2: atlas uv offset xy, scale zw
//   3: albedo rgb, opacity a
//   4: erosion threshold, edge hardness, glow edge softness, mask density
//   5: emitted rgb (HDR, times intensity); a = mask threshold of the glowing part
// and the decal clusters' ranges and index lists, in the light clusters' grid.
texture DecalDataTexture;
sampler2D DecalDataSampler = sampler_state
{
    Texture = <DecalDataTexture>;
    MinFilter = Point;
    MagFilter = Point;
    MipFilter = Point;
    AddressU = Clamp;
    AddressV = Clamp;
};
texture DecalClusterTexture;
sampler2D DecalClusterSampler = sampler_state
{
    Texture = <DecalClusterTexture>;
    MinFilter = Point;
    MagFilter = Point;
    MipFilter = Point;
    AddressU = Clamp;
    AddressV = Clamp;
};
texture DecalIndexTexture;
sampler2D DecalIndexSampler = sampler_state
{
    Texture = <DecalIndexTexture>;
    MinFilter = Point;
    MagFilter = Point;
    MipFilter = Point;
    AddressU = Clamp;
    AddressV = Clamp;
};
float DecalDataTexel;   // 1 / the data texture's width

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

float4 DecalData(float u, float row)
{
    return tex2Dlod(DecalDataSampler, float4(u, (row + 0.5) / 6.0, 0.0, 0.0));
}

// pixel: the pixel's position on the target (VPOS), for its cluster.
float3 ApplyDecals(float3 albedo, float3 worldPos, float3 n, float2 pixel, out float3 emission)
{
    emission = 0;
    // The surface's screen-space derivatives, taken here, before the loop: inside it, neighbouring pixels
    // can be walking different decal lists (a 2x2 quad across a depth-slice boundary), where implicit
    // derivatives are undefined. Each decal's UV gradients follow from these exactly (the projection is
    // linear), and the atlas is sampled with them (tex2Dgrad), as Doom (2016) samples its clustered
    // decals. tex2Dlod is no way out on DesktopGL: MojoShader drops its level in pixel shaders.
    float3 dPdx = ddx(worldPos);
    float3 dPdy = ddy(worldPos);
    float facing = smoothstep(DecalNormalFadeStart, DecalNormalFadeEnd, n.y);
    float2 range = round(tex2Dlod(DecalClusterSampler, float4(ClusterCoordinate(worldPos, pixel), 0.0, 0.0)).xy);

    [loop]
    for (int i = 0; i < MAX_CLUSTER_DECALS; ++i)
    {
        // A fixed count, branching past the unused entries (a `break` never exits on DesktopGL; see
        // PointLighting).
        if (i < range.y)
        {
            float4 select;
            float4 at = ClusterListTexel(range.x + i, select);
            float u = (ClusterListIndex(tex2Dlod(DecalIndexSampler, at), select) + 0.5) * DecalDataTexel;
            float4 center = DecalData(u, 0.0);
            float4 axes = DecalData(u, 1.0);
            float3 offset = worldPos - center.xyz;
            // Into the decal's box: yaw about Y, then normalize to -1..1 on every axis.
            float2 local = float2(axes.x * offset.x + axes.y * offset.z, -axes.y * offset.x + axes.x * offset.z) * axes.zw;
            float depth = abs(offset.y) * center.w;
            float4 color = DecalData(u, 3.0);
            if (color.a > 0.0 && max(abs(local.x), abs(local.y)) < 1.0 && depth < 1.0)
            {
                float4 rect = DecalData(u, 2.0);
                float4 shape = DecalData(u, 4.0);
                // Image top toward +Z, as world-aligned sprites map their masks (seen from above, the
                // mask reads as authored).
                float2 uv = rect.xy + (local * float2(0.5, -0.5) + 0.5) * rect.zw;
                float2 uvScale = float2(0.5, -0.5) * axes.zw * rect.zw;
                float2 uvDx = float2(axes.x * dPdx.x + axes.y * dPdx.z, -axes.y * dPdx.x + axes.x * dPdx.z) * uvScale;
                float2 uvDy = float2(axes.x * dPdy.x + axes.y * dPdy.z, -axes.y * dPdy.x + axes.x * dPdy.z) * uvScale;
                float mask = tex2Dgrad(DecalAtlasSampler, uv, uvDx, uvDy).r;
                float coverage = smoothstep(shape.x, shape.x + (1.0 - shape.y), mask);
                float fade = facing * saturate((1.0 - depth) / DecalDepthFade);
                // Mask density: opacity follows the mask (dense centre, thin streaks), reaching full where the
                // mask is above ~0.6.
                float density = lerp(1.0, saturate(mask * 1.6), shape.w);
                albedo = lerp(albedo, color.rgb, coverage * density * color.a * fade);
                float4 glow = DecalData(u, 5.0);
                // The glow stays within the revealed part of the decal (it grows and recedes with it); its
                // edge gradient is centred on the threshold, so softness changes the blend, not the size.
                float glowThreshold = max(glow.a, shape.x);
                emission += glow.rgb * smoothstep(glowThreshold - 0.5 * shape.z, glowThreshold + 0.5 * shape.z, mask)
                          * coverage * fade;
            }
        }
    }
    return albedo;
}
