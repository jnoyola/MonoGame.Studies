// TranslucencyVolume.fxh: the translucency lighting volume (TranslucencyLightingVolume.cs). A grid of
// VOLUME_DIM cubed cells over the lit translucent particles, each holding the point light at its centre:
// the colour summed (VolumeLight.rgb) and a luminance-weighted direction toward the lights (VolumeDirection:
// xyz the weighted sum, w the luminance). The grid's horizontal slices are tiled VOLUME_TILES to a row in
// one VOLUME_ATLAS-square target, slice s at tile (s % VOLUME_TILES, s / VOLUME_TILES), cell (x, z) at its
// texel (x, z).

#define VOLUME_DIM 64.0
#define VOLUME_TILES 8.0
#define VOLUME_ATLAS 512.0

// The top-left texel of slice s's tile.
float2 VolumeTile(float s)
{
    float row = floor(s / VOLUME_TILES);
    return float2(s - row * VOLUME_TILES, row) * VOLUME_DIM;
}

#ifdef VOLUME_SAMPLING
// Needs VolumeMin and VolumeInvCellSize declared first.
texture VolumeLightTexture;
sampler2D VolumeLightSampler = sampler_state
{
    Texture = <VolumeLightTexture>;
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = Point;
    AddressU = Clamp;
    AddressV = Clamp;
};
texture VolumeDirectionTexture;
sampler2D VolumeDirectionSampler = sampler_state
{
    Texture = <VolumeDirectionTexture>;
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = Point;
    AddressU = Clamp;
    AddressV = Clamp;
};

// The point light on a surface at worldPos with normal n, from the volume: trilinear (bilinear in the two
// nearest slices, blended between them), so each pixel pays four texture reads however many lights reach
// it. The light is evaluated as two-band spherical harmonics (Ramamoorthi and Hanrahan, "An Efficient
// Representation for Irradiance Environment Maps", SIGGRAPH 2001): a light of colour C from direction l
// gives C (1/4 + n.l / 2), the clamped-cosine lobe's first two bands, with every colour channel sharing
// the luminance-weighted direction.
float3 VolumeLighting(float3 worldPos, float3 n)
{
    float3 cell = clamp((worldPos - VolumeMin) * VolumeInvCellSize - 0.5, 0.0, VOLUME_DIM - 1.0);
    float s0 = floor(cell.y);
    float s1 = min(s0 + 1.0, VOLUME_DIM - 1.0);
    float f = cell.y - s0;
    float2 inTile = cell.xz + 0.5;   // within [0.5, DIM - 0.5]: bilinear taps never cross into the next tile
    float2 uv0 = (VolumeTile(s0) + inTile) / VOLUME_ATLAS;
    float2 uv1 = (VolumeTile(s1) + inTile) / VOLUME_ATLAS;
    float3 light = lerp(tex2D(VolumeLightSampler, uv0).rgb, tex2D(VolumeLightSampler, uv1).rgb, f);
    float4 direction = lerp(tex2D(VolumeDirectionSampler, uv0), tex2D(VolumeDirectionSampler, uv1), f);
    float3 l = direction.xyz / max(direction.w, 1e-4);
    return light * max(0.25 + 0.5 * dot(n, l), 0.0);
}
#endif
