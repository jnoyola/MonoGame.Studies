#include "Macros.fxh"
#include "Lighting.fxh"

DECLARE_TEXTURE(ShapeTexture, 0);   // shape masks (R): the sprite atlas, or a ribbon's own mask
// The material table (ParticleRenderStore.cs): a row of MATERIAL_TEXELS float4s per material, read with exact
// texel lookups. Each sprite carries its material's number, so sprites of any template share a draw.
texture MaterialTable;
sampler2D MaterialSampler = sampler_state
{
    Texture = <MaterialTable>;
    MinFilter = Point;
    MagFilter = Point;
    MipFilter = Point;
    AddressU = Clamp;
    AddressV = Clamp;
};
// r = the opaque scene's distance from the camera (SceneDepth.fxh); one texel per pixel, unfiltered.
texture SceneDepth;
sampler2D SceneDepthSampler = sampler_state
{
    Texture = <SceneDepth>;
    MinFilter = Point;
    MagFilter = Point;
    MipFilter = Point;
    AddressU = Clamp;
    AddressV = Clamp;
};

// Sprite outlines (SpriteCutouts.cs Corners, MaxShapes): each sprite draws a convex polygon fitted to the
// part of its mask that can show instead of a full quad (cf. Unreal's particle cutouts), so the GPU skips
// the empty texels around it. The corners come from a constant array, as vertex textures aren't available.
#define CUTOUT_CORNERS 8
#define MAX_CUTOUTS 16

cbuffer Parameters : register(b0)
{
    float3 CameraPosition;
    float3 CameraForward;
    float4x4 ViewProj;
    float2 MaterialTexel; // 1 / the material table's size (texels across, materials down)
    float2 SceneTexel; // 1 / the scene depth target's size: pixel position to its UV (soft particles)
    float Ribbon;     // > 0: drawing ribbons (ParticleEffect_Ribbon): UV.x runs along the band, UV.y = -1..1 across it
    float RibbonMaterial;     // ribbons: the material (sprites carry theirs)
    float3 RibbonVolumeCenter; // ribbons: the lit volume normals' centre (sprites carry theirs)
    float3 VolumeMin;          // the translucency lighting volume's corner (TranslucencyLightingVolume.cs)
    float3 VolumeInvCellSize;  // and 1 / its cell size
    float4 Cutouts[MAX_CUTOUTS * CUTOUT_CORNERS / 2]; // sprite outlines' corners, two per float4 (SpriteCutouts.cs)
    LIGHTING_PARAMETERS
};
#include "LightingFunctions.fxh"
#define VOLUME_SAMPLING
#include "TranslucencyVolume.fxh"

// The material table's columns (ParticleRenderStore.MaterialTexels).
#define MATERIAL_BASE 0      // emissive, emissive opacity, lit, soft distance
#define MATERIAL_MASK 1      // the mask's atlas rect: xy offset, zw scale (zw = 0: no mask)
#define MATERIAL_SHAPE 2     // mask variants, alpha clip (single layer), heat bands, incandescence
#define MATERIAL_VOLUME 3    // volume normal radius (0 = off), amount, shape (0 sphere, 1 cylinder), mask bump
#define MATERIAL_GLOSS 4     // specular strength, exponent, transmission from the key, ambient transmission
#define MATERIAL_LIQUID 5    // reflectivity, distortion
#define MATERIAL_PALETTE 6   // 6..9: the heat palette, outer to core

float4 MaterialRow(float material, float column)
{
    return tex2Dlod(MaterialSampler, float4((column + 0.5) * MaterialTexel.x, (material + 0.5) * MaterialTexel.y, 0.0, 0.0));
}

// Sprites lying on the ground (world-aligned) are pulled this fraction of their distance toward the
// camera, along the view ray, so they draw over the ground they lie on instead of z-fighting with it:
// a depth offset in the vertex stage (cf. Niagara's sprite Camera Offset), so they need no render state
// of their own and can share a draw. A 24-bit depth buffer with the near plane at 0.1 resolves about
// 5e-5 of the distance at 80 units (the crowd's far edge), so this keeps a tenfold margin there while
// moving them only a few centimetres.
#define GROUND_PULL 0.0005

struct VSVertexInput
{
    float Corner : POSITION0;   // which corner of the sprite's outline
};

struct VSInstanceInput
{
    float3 Position : TEXCOORD0;
    float3 Orientation : TEXCOORD1;
    float Rotation : TEXCOORD2;
    float2 Size : TEXCOORD3;
    float4 Color : COLOR0;
    float EdgeHardness : TEXCOORD4;
    float4 Erosion : TEXCOORD5; // x threshold, y seed, z noise strength, w noise scale
    float Heat : TEXCOORD6;     // heat-band scale (0..~1.5); only used when HeatBands > 0
    float3 VolumeCenter : TEXCOORD7; // lit volume normals: the centre of this particle's emitter (instances of one template share a draw)
    float4 Material : TEXCOORD8; // x = material (row of the table), y = orientation mode (ParticleOrientationMode), z = first outline, w = outlines (mask cells)
};

struct VSOutput
{
    float4 PositionPS : SV_Position;
    float2 UV : TEXCOORD0;
    float4 Color : COLOR0;
    float2 HardnessHeat : TEXCOORD1; // x = edge hardness, y = heat-band scale
    float4 Erosion : TEXCOORD2;
    float4 VolumeOffset : TEXCOORD3; // xyz from the volume centre (lit volume normals; affine in position, so it interpolates exactly), w = material
    // World-space billboard axes after rotation (lit shading); Z toward the camera.
    float3 BasisX : TEXCOORD4;
    float3 BasisY : TEXCOORD5;
    float3 BasisZ : TEXCOORD6;
    float3 WorldPos : TEXCOORD7;
    float4 ScreenBasis : TEXCOORD8; // resolve-UV change per world unit along BasisX (xy) and BasisY (zw); distortion only
};

// -----------------------------------------------------------------------------
// Helpers
// -----------------------------------------------------------------------------
float3 ComputeAxisBillboardUp(float3 position, float3 axis)
{
    float3 toCamera = normalize(CameraPosition - position);
    float3 up = normalize(toCamera - dot(toCamera, axis) * axis);
    return up;
}

// This corner of the sprite's outline, in sprite UV (-1..1): the outline of the mask cell the pixel stage
// will pick (MaskUV: the same cell from the same seed).
float2 CutoutCorner(VSVertexInput vin, VSInstanceInput inst)
{
    float count = max(inst.Material.w, 1.0);
    float cell = min(floor(frac(inst.Erosion.y * 0.618034) * count), count - 1.0);
    float slot = (inst.Material.z + cell) * CUTOUT_CORNERS + vin.Corner;
    float4 pair = Cutouts[(int)(slot * 0.5 + 0.25)];
    return frac(slot * 0.5) > 0.25 ? pair.zw : pair.xy;
}

VSOutput ComputeVSOutput(VSVertexInput vin, VSInstanceInput inst, float3 basisX, float3 basisY)
{
    float2 corner = CutoutCorner(vin, inst);
    float2 local = corner * 0.5 * inst.Size;
    float c = cos(inst.Rotation);
    float s = sin(inst.Rotation);
    float2 rotated = float2(
        local.x * c - local.y * s,
        local.x * s + local.y * c
    );

    float3 worldPos = inst.Position + basisX * rotated.x + basisY * rotated.y;

    VSOutput vout;
    vout.PositionPS = mul(float4(worldPos, 1.0), ViewProj);
    vout.UV = corner;
    vout.Color = inst.Color;
    vout.HardnessHeat = float2(inst.EdgeHardness, inst.Heat);
    vout.Erosion = inst.Erosion;
    vout.VolumeOffset = float4(worldPos - inst.VolumeCenter, inst.Material.x);
    // The UV is unrotated, so the axes it maps onto are the rotated basis.
    float3 axisX = basisX * c + basisY * s;
    float3 axisY = basisY * c - basisX * s;
    float3 z = normalize(cross(basisX, basisY));
    float3 axisZ = dot(z, CameraPosition - inst.Position) < 0.0 ? -z : z;
    vout.BasisX = axisX;
    vout.BasisY = axisY;
    vout.BasisZ = axisZ;
    vout.WorldPos = worldPos;
    // The rotated sprite axes projected to the screen (per vertex, over a short step so it stays
    // linear), for distortion offsets: the pixel stage then needs no matrix.
    const float step = 0.1;
    float4 cx = mul(float4(worldPos + axisX * step, 1.0), ViewProj);
    float4 cy = mul(float4(worldPos + axisY * step, 1.0), ViewProj);
    float2 c0 = vout.PositionPS.xy / vout.PositionPS.w;
    vout.ScreenBasis = float4(cx.xy / cx.w - c0, cy.xy / cy.w - c0) * float4(0.5, -0.5, 0.5, -0.5) / step;
    return vout;
}

// -----------------------------------------------------------------------------
// Vertex Shader
// -----------------------------------------------------------------------------
// One vertex stage for every orientation mode, chosen per particle (each sprite carries its mode), so
// sprites of every mode share a draw.
VSOutput VSInstancedParticle(VSVertexInput vin, VSInstanceInput inst)
{
    float mode = inst.Material.y;
    float3 basisX, basisY;
    if (mode < 0.5)
    {
        // CameraFacing
        float3 forward = normalize(inst.Position - CameraPosition);
        float3 referenceUp = float3(0.0, 1.0, 0.0);
        if (abs(dot(referenceUp, forward)) > 0.999f)
            referenceUp = float3(1.0, 0.0, 0.0);
        basisX = normalize(cross(referenceUp, forward));
        basisY = cross(forward, basisX);
    }
    else if (mode < 1.5)
    {
        // CameraFacingAxisLocked
        float3 up = ComputeAxisBillboardUp(inst.Position, inst.Orientation);
        basisX = inst.Orientation;
        basisY = normalize(cross(inst.Orientation, up));
    }
    else if (mode < 2.5)
    {
        // ViewAligned
        float3 referenceUp = float3(0.0, 1.0, 0.0);
        if (abs(dot(referenceUp, CameraForward)) > 0.999f)
            referenceUp = float3(1.0, 0.0, 0.0);
        basisX = normalize(cross(referenceUp, CameraForward));
        basisY = cross(CameraForward, basisX);
    }
    else if (mode < 3.5)
    {
        // ViewAlignedAxisLocked
        basisX = inst.Orientation;
        basisY = normalize(CameraForward - dot(CameraForward, inst.Orientation) * inst.Orientation);
        basisY = cross(basisY, basisX);
    }
    else
    {
        // WorldAligned: fixed in the world, in the plane whose normal is the particle's orientation (its
        // emission direction), e.g. flat on the ground for Direction = up. Cf. Unity's Render Alignment
        // World/Local, Niagara's Custom Facing Vector. Built like the camera-facing modes (forward = into
        // the quad), with forward away from the viewer so the quad is front-facing from either side.
        float3 forward = -normalize(inst.Orientation);
        if (dot(forward, inst.Position - CameraPosition) < 0.0)
            forward = -forward;
        float3 helper = abs(forward.y) < 0.99 ? float3(0.0, 1.0, 0.0) : float3(0.0, 0.0, 1.0);
        basisX = normalize(cross(helper, forward));
        basisY = cross(forward, basisX);
    }

    VSOutput vout = ComputeVSOutput(vin, inst, basisX, basisY);
    if (mode > 3.5)
        vout.PositionPS = mul(float4(lerp(vout.WorldPos, CameraPosition, GROUND_PULL), 1.0), ViewProj);
    return vout;
}

// Ribbons: the CPU builds both edges of the band (two vertices per sample along the curve), so the
// vertex stage only projects them. The band's frame stands in for the sprite basis: X along the ribbon,
// Y across it, Z its face toward the camera, so lit ribbons shade as round tubes.
struct VSRibbonInput
{
    float3 Position : POSITION0;
    float2 UV : TEXCOORD0;
    float4 Color : COLOR0;
    float EdgeHardness : TEXCOORD1;
    float4 Erosion : TEXCOORD2;
    float Heat : TEXCOORD3;
    float3 Tangent : TEXCOORD4;
    float3 Side : TEXCOORD5;
};

VSOutput VSRibbon(VSRibbonInput vin)
{
    VSOutput vout;
    vout.PositionPS = mul(float4(vin.Position, 1.0), ViewProj);
    vout.UV = vin.UV;
    vout.Color = vin.Color;
    vout.HardnessHeat = float2(vin.EdgeHardness, vin.Heat);
    vout.Erosion = vin.Erosion;
    vout.VolumeOffset = float4(vin.Position - RibbonVolumeCenter, RibbonMaterial);
    vout.BasisX = vin.Tangent;
    vout.BasisY = vin.Side;
    float3 z = cross(vin.Tangent, vin.Side);
    vout.BasisZ = dot(z, CameraPosition - vin.Position) < 0.0 ? -z : z;
    vout.WorldPos = vin.Position;
    vout.ScreenBasis = float4(0.0, 0.0, 0.0, 0.0);
    return vout;
}

// -----------------------------------------------------------------------------
// Pixel Shader
// -----------------------------------------------------------------------------
float Hash21(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float ValueNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = Hash21(i);
    float b = Hash21(i + float2(1, 0));
    float c = Hash21(i + float2(0, 1));
    float d = Hash21(i + float2(1, 1));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

// Texture coordinate in the shape mask, in the atlas (mask = the material's atlas rect). With variants > 1
// the mask is a horizontal strip and each particle uses one cell, picked from its seed (cf. Unity Texture
// Sheet Animation random frame).
float2 MaskUV(float2 uv, float seed, float4 mask, float variants)
{
    float2 t = uv * float2(0.5, -0.5) + 0.5;
    float count = max(variants, 1.0);
    float cell = min(floor(frac(seed * 0.618034) * count), count - 1.0);
    return mask.xy + float2((cell + t.x) / count, t.y) * mask.zw;
}

// Shape field at a sprite UV: 1 at the centre, 0 at the rim, optionally broken up by noise.
// TODO: consider an authored, mipmapped erosion texture instead of the procedural noise (the engine
// standard), for its look. Not for speed: alone it measured ~2.3x the no-noise pixel cost, but in the 4K
// crowd turning noise off saved nothing measurable (sprite cost is the pixels covered, not their
// shading). Re-measure on an integrated GPU before counting it as a saving there.
float ShapeField(float2 uv, float4 erosion, float4 mask, float variants)
{
    float field;
    bool textured = mask.z > 0.0;
    if (Ribbon > 0.0)
    {
        // Across the band: 1 on its centre line, 0 at its edges. A mask spans the band's width, its U
        // running along the ribbon (wrapping when tiled; a ribbon's mask is its own texture, mask = 0,0,1,1).
        field = textured
            ? SAMPLE_TEXTURE(ShapeTexture, float2(uv.x, 0.5 - 0.5 * uv.y)).r
            : saturate(1.0 - abs(uv.y));
    }
    else
    {
        field = saturate(1.0 - length(uv));
        if (textured)
            field = SAMPLE_TEXTURE(ShapeTexture, MaskUV(uv, erosion.y, mask, variants)).r;
    }
    float noiseStrength = erosion.z;
    if (noiseStrength > 0.0)
    {
        float2 p = uv * erosion.w + erosion.y;
        float n = ValueNoise(p) * 0.65 + ValueNoise(p * 2.03 + 17.1) * 0.35;
        field *= lerp(1.0, n * 1.6, noiseStrength);
    }
    return field;
}

// pixel: this pixel's position on the target (VPOS; SV_Position in later shader models).
float4 PSInstancedParticle(VSOutput pin, float2 pixel : VPOS) : SV_Target0
{
    float material = pin.VolumeOffset.w;
    float4 base = MaterialRow(material, MATERIAL_BASE);     // emissive, emissive opacity, lit, soft distance
    float4 mask = MaterialRow(material, MATERIAL_MASK);
    float4 shape = MaterialRow(material, MATERIAL_SHAPE);   // variants, alpha clip, heat bands, incandescence

    // --- Shape field: 1 at the centre, 0 at the rim, optionally broken up by noise ---
    float field = ShapeField(pin.UV, pin.Erosion, mask, shape.x);

    // --- Alpha erosion: threshold rises with age; EdgeHardness sets edge width ---
    // With erosion = 0 and no noise this equals smoothstep(1, EdgeHardness, dist).
    float threshold = pin.Erosion.x;
    float alpha = smoothstep(threshold, threshold + (1.0 - pin.HardnessHeat.x), field);

    // --- Single-layer draws (alpha clip > 0): binary coverage ---
    // The stencil lets exactly one particle write each pixel, so coverage must be all-or-nothing;
    // a partially transparent rim claiming a pixel over another particle's interior shows as a
    // lighter seam. Opacity then comes only from the particle colour (uniform, as in stencil
    // planar shadows).
    if (shape.y > 0.0)
    {
        clip(alpha - shape.y);
        alpha = 1.0;
    }

    // --- Final color ---
    float4 color = pin.Color;
    float4 palette0 = 0, palette1 = 0, palette2 = 0, palette3 = 0;
    if (shape.z + shape.w > 0.0)
    {
        palette0 = MaterialRow(material, MATERIAL_PALETTE);
        palette1 = MaterialRow(material, MATERIAL_PALETTE + 1);
        palette2 = MaterialRow(material, MATERIAL_PALETTE + 2);
        palette3 = MaterialRow(material, MATERIAL_PALETTE + 3);
    }
    if (shape.z > 0.0)
    {
        // Stepped colour bands (toon fire): how deep inside the eroded shape this pixel is,
        // scaled by the particle's heat, picks one of four palette colours. Puffs cool from the
        // inside out as Heat falls over their life.
        float inner = saturate((field - threshold) / max(1.0 - threshold, 0.001));
        float band = inner * pin.HardnessHeat.y * 4.0;
        float3 rgb = palette0.rgb;
        if (band >= 1.0) rgb = palette1.rgb;
        if (band >= 2.0) rgb = palette2.rgb;
        if (band >= 3.0) rgb = palette3.rgb;
        color.rgb = rgb;
    }
    if (base.z > 0.0)
    {
        float4 volume = MaterialRow(material, MATERIAL_VOLUME);   // radius, amount, shape, mask bump
        float4 gloss = MaterialRow(material, MATERIAL_GLOSS);     // specular, exponent, transmission key, ambient
        float reflectivity = MaterialRow(material, MATERIAL_LIQUID).x;
        // Lit matter (smoke, dust): treat the sprite as a hemisphere facing the camera so it has a
        // lit side and a shadow side, like the geometry around it. Cf. Unity URP Particles/Lit and
        // Unreal lit translucency with a spherical (normal-mapped) billboard.
        // Ribbons shade as tubes: round across the band, flat along it.
        float2 uv = Ribbon > 0.0 ? float2(0.0, clamp(pin.UV.y, -1.0, 1.0)) : clamp(pin.UV, -1.0, 1.0);
        float3 bump = 0;
        if (volume.w > 0.0 && mask.z > 0.0 && Ribbon <= 0.0)
        {
            // Height-to-normal from the mask (cf. Unreal NormalFromHeightmap, normal-mapped lit smoke):
            // each lump of the puff tilts toward or away from the light on its own.
            float2 t = MaskUV(pin.UV, pin.Erosion.y, mask, shape.x);
            const float e = 1.0 / 96.0;                                // of one mask's width
            float ex = e / max(shape.x, 1.0) * mask.z;                 // in the atlas
            float ey = e * mask.w;
            float hx = SAMPLE_TEXTURE(ShapeTexture, t + float2(ex, 0)).r - SAMPLE_TEXTURE(ShapeTexture, t - float2(ex, 0)).r;
            float hy = SAMPLE_TEXTURE(ShapeTexture, t - float2(0, ey)).r - SAMPLE_TEXTURE(ShapeTexture, t + float2(0, ey)).r;
            bump -= (pin.BasisX * hx + pin.BasisY * hy) * volume.w;
        }
        float3 sprite = pin.BasisX * uv.x + pin.BasisY * uv.y + pin.BasisZ * sqrt(saturate(1.0 - dot(uv, uv)));
        if (volume.x > 0.0)
        {
            // Normals from one shared volume instead of each sprite's own hemisphere, so many particles
            // shade as one mass (one lit side, one rim) rather than a pile of balls. Cf. Unreal
            // Cascade's Emitter Normals Mode (Spherical / Cylindrical), Unity's renderer Normal Direction.
            float3 toEye = normalize(CameraPosition - pin.WorldPos);
            float3 d = pin.VolumeOffset.xyz;
            if (volume.z > 0.5)
            {
                d.y = 0.0;
                toEye = normalize(float3(toEye.x, 0.0, toEye.z));
            }
            float3 massNormal = normalize(d + toEye * volume.x);   // facing the eye at the centre, radial at the rim
            sprite = lerp(normalize(sprite), massNormal, volume.y);
        }
        float3 n = normalize(sprite + bump);
        float key = saturate((dot(n, KeyDirection) + 0.3) / 1.3);   // slight wrap: thin volumes
        // Point lights from the translucency lighting volume (TranslucencyVolume.fxh), not the clustered
        // loop: under the overdraw of smoke that loop per pixel was the costliest work on the GPU.
        float3 lit = pin.Color.rgb * (SceneLight(n, key) + VolumeLighting(pin.WorldPos, n));
        float3 toEye = normalize(CameraPosition - pin.WorldPos);
        if (reflectivity > 0.0)
        {
            // Liquids read by reflection, not diffuse shading: the body shows its transmitted colour
            // where it faces the viewer and mirrors the sky toward its rims (Schlick Fresnel, as in
            // engine water shading). The visible sky is the background colour.
            float f = 0.04 + 0.96 * pow(1.0 - saturate(dot(n, toEye)), 5.0);
            lit = lerp(lit, SkyColor, saturate(reflectivity * (0.25 + 0.75 * f * 4.0)));
        }
        if (gloss.x > 0.0)
        {
            // Wet highlight (Blinn-Phong): what makes water read as liquid rather than chalk.
            // Cf. Unity URP Particles/Lit Specular/Smoothness, Unreal lit translucency specular.
            float3 h = normalize(KeyDirection + toEye);
            lit += KeyColor * gloss.x * pow(saturate(dot(n, h)), gloss.y);
        }
        if (gloss.z + gloss.w > 0.0)
        {
            // Light scattered through thin matter toward the viewer: backlit spray and foam glow at
            // their thin edges. Barre-Brisebois & Bouchard, "Approximating Translucency for a Fast,
            // Cheap and Convincing Subsurface Scattering Look" (GDC 2011, Frostbite). Thickness from
            // the shape field: dense centres transmit less than wispy rims. The ambient part is
            // uniform: modulating it by thickness outlined every sprite's rim.
            float3 through = KeyDirection + n * 0.3;                  // normal distortion
            float scatter = pow(saturate(dot(toEye, -through)), 3.0);
            float thickness = 1.0 - 0.7 * saturate(field);
            lit += pin.Color.rgb * (KeyColor * gloss.z * scatter * thickness + gloss.w);
        }
        if (shape.w > 0.0)
        {
            // Burning matter (cf. the temperature channel of baked explosion flipbooks, Unreal's
            // Blackbody node): the puff's temperature, hotter toward the inside of its shape so rims
            // cool first, drives a smooth ramp through the palette in HDR. Hot pixels are fire; as the
            // temperature falls the lit albedo shows through, so the same puff becomes its smoke.
            float inner = saturate((field - threshold) / max(1.0 - threshold, 0.001));
            float temperature = pin.HardnessHeat.y * lerp(0.35, 1.0, inner);
            float band = saturate(temperature) * 3.0;
            float3 ramp = lerp(palette0.rgb, palette1.rgb, saturate(band));
            ramp = lerp(ramp, palette2.rgb, saturate(band - 1.0));
            ramp = lerp(ramp, palette3.rgb, saturate(band - 2.0));
            float glow = smoothstep(0.05, 0.4, temperature);       // fire vs smoke at this pixel
            lit = lerp(lit, ramp * shape.w * (0.4 + temperature), glow);
            color.a = lerp(color.a, 1.0, glow);                     // flame is dense; smoke keeps its albedo alpha
        }
        color.rgb = lit;
    }
    color.a *= alpha;
    if (base.w > 0.0)
    {
        // Soft particles: fade by the gap between this pixel and the opaque surface behind it, so a
        // sprite meets the ground, a log or a rock in a soft line instead of a hard cut (Unity Soft
        // Particles, Unreal DepthFade; Lorach, "Soft Particles", NVIDIA 2007). The scene depth is
        // read at this pixel's own position (Unreal's SvPosition, Godot's FRAGCOORD), at its texel centre
        // (floor + 0.5 holds whether the platform reports the pixel's corner or its centre).
        float2 screen = (floor(pixel) + 0.5) * SceneTexel;
        float scene = tex2Dlod(SceneDepthSampler, float4(screen, 0.0, 0.0)).r;
        color.a *= saturate((scene - distance(pin.WorldPos, CameraPosition)) / base.w);
    }
    color.rgb *= color.a;   // premultiplied
    if (base.x > 0.0)
    {
        // Additive in the premultiplied blend (alpha 0 = nothing occluded), scaled into HDR so the
        // brightest parts bloom (cf. Unity Particles/Unlit Additive with HDR colour, Unreal emissive).
        // With EmissiveOpacity it also covers the scene behind, so its own colour reads even over a
        // bright background (cf. Unity's Premultiply particle blend mode, Unreal translucent emissive
        // with opacity).
        color.rgb *= base.x;
        color.a *= base.y;
    }

    return color;
}

TECHNIQUE(ParticleEffect_Sprite, VSInstancedParticle, PSInstancedParticle);
TECHNIQUE(ParticleEffect_Ribbon, VSRibbon, PSInstancedParticle);

// -----------------------------------------------------------------------------
// Distortion (ParticleEmitter.Distortion): a separate pixel shader, i.e. a shader permutation, so
// the colour shader is unchanged (folded into it, the extra field taps exceed the GL profile's
// limits). The shape field is a height and the scene behind shifts along its slope: toward higher
// field for Distortion > 0 (magnifies), away for < 0 (pinches). The slope is taken in the sprite
// plane in world units and projected to the screen, so the shift shrinks with distance. Output is
// an RG offset in resolve UV space, blended additively (see PostProcess.fx). Supports the round
// shape and mask textures; polygon shapes and noise don't affect the field here.
// -----------------------------------------------------------------------------
float MaskHeight(float2 uv, float seed, float4 mask, float variants)
{
    return SAMPLE_TEXTURE(ShapeTexture, MaskUV(uv, seed, mask, variants)).r;
}

float4 PSDistortion(VSOutput pin) : SV_Target0
{
    float material = pin.VolumeOffset.w;
    float4 mask = MaterialRow(material, MATERIAL_MASK);
    float variants = MaterialRow(material, MATERIAL_SHAPE).x;
    float distortion = MaterialRow(material, MATERIAL_LIQUID).y;
    float2 slope;
    float coverage = 1.0;
    if (mask.z > 0.0)
    {
        // Mask as height: central differences (cf. Unreal NormalFromHeightmap). Erosion masks where
        // it counts, as it masks colour.
        const float e = 0.03;
        float seed = pin.Erosion.y;
        slope = float2(MaskHeight(pin.UV + float2(e, 0), seed, mask, variants) - MaskHeight(pin.UV - float2(e, 0), seed, mask, variants),
                       MaskHeight(pin.UV + float2(0, e), seed, mask, variants) - MaskHeight(pin.UV - float2(0, e), seed, mask, variants)) / (2.0 * e);
        float threshold = pin.Erosion.x;
        coverage = smoothstep(threshold, threshold + (1.0 - pin.HardnessHeat.x), MaskHeight(pin.UV, seed, mask, variants));
    }
    else
    {
        // Round sprite: a smooth lens bump h = (1 - r^2)^2, flat at the centre and the rim, so the
        // refraction has no seams. Its slope peaks at ~1.54 at r = 0.58.
        float r2 = dot(pin.UV, pin.UV);
        slope = r2 < 1.0 ? -4.0 * pin.UV * (1.0 - r2) : float2(0.0, 0.0);
    }
    float2 offset = (pin.ScreenBasis.xy * slope.x + pin.ScreenBasis.zw * slope.y) * (distortion * pin.Color.a * coverage);
    return float4(clamp(offset, -0.1, 0.1), 0.0, 0.0);
}

TECHNIQUE(ParticleEffect_Sprite_Distortion, VSInstancedParticle, PSDistortion);
