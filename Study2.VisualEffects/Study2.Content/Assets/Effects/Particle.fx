#include "Macros.fxh"
#include "Lighting.fxh"

DECLARE_TEXTURE(ShapeTexture, 0);   // optional shape mask (R), used when UseShapeTexture > 0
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

cbuffer Parameters : register(b0)
{
    float3 CameraPosition;
    float3 CameraForward;
    float4x4 ViewProj;
    float AlphaClip; // discard pixels below this alpha (0 = keep all); used by single-layer emitters
    float HeatBands; // > 0: colour comes from Palette0..3 in stepped bands by heat inside the shape
    float Incandescence; // lit + > 0: glows by temperature (Heat) through a smooth Palette ramp at this HDR intensity
    float4 Palette0; // outermost / coolest band
    float4 Palette1;
    float4 Palette2;
    float4 Palette3; // innermost / hottest band
    float UseShapeTexture; // > 0: the shape field is ShapeTexture.r instead of the radial falloff
    float TextureVariants; // ShapeTexture is a horizontal strip of this many masks; each particle picks one
    float Emissive;   // > 0: additive light at this HDR intensity (blooms above 1); unlit
    float EmissiveOpacity; // emissive only: how much it also covers what's behind (0 = purely additive)
    float Lit;        // > 0: shaded by the scene light and point lights with a hemisphere normal (Color = albedo)
    float MaskBump;   // lit + shape texture: > 0 = bend the normal by the mask's gradient (height-to-normal)
    float4 VolumeNormal; // lit only: xyz = volume centre (ribbons; sprites carry their own), w = radius (0 = off): normals from a shared volume
    float2 VolumeNormalParams; // x = blend toward the volume normal (0..1), y = shape (0 sphere, 1 vertical cylinder)
    float2 Specular;   // lit only: x = strength (0 = off), y = Blinn-Phong exponent
    float2 Transmission; // lit only: light scattered through thin matter: x = from the key (forward), y = ambient (0 = off)
    float Reflectivity; // lit only: Fresnel reflection of the sky (SkyColor) for liquids (0 = off)
    float2 SceneTexel; // 1 / the scene depth target's size: pixel position to its UV (soft particles)
    float SoftDistance; // > 0: fade out over this distance in front of the opaque scene (soft particles)
    float Distortion; // *_Distortion techniques: world units the scene shifts along the field's slope
    float Ribbon;     // > 0: drawing ribbons (ParticleEffect_Ribbon): UV.x runs along the band, UV.y = -1..1 across it
    LIGHTING_PARAMETERS
};
#include "LightingFunctions.fxh"

struct VSVertexInput
{
    float4 Position : POSITION0;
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
};

struct VSOutput
{
    float4 PositionPS : SV_Position;
    float2 UV : TEXCOORD0;
    float4 Color : COLOR0;
    float2 HardnessHeat : TEXCOORD1; // x = edge hardness, y = heat-band scale
    float4 Erosion : TEXCOORD2;
    float3 VolumeOffset : TEXCOORD3; // from the volume centre (lit volume normals); affine in position, so it interpolates exactly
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

VSOutput ComputeVSOutput(VSVertexInput vin, VSInstanceInput inst, float3 basisX, float3 basisY)
{
    float2 local = vin.Position.xy * inst.Size;
    float c = cos(inst.Rotation);
    float s = sin(inst.Rotation);
    float2 rotated = float2(
        local.x * c - local.y * s,
        local.x * s + local.y * c
    );

    float3 worldPos = inst.Position + basisX * rotated.x + basisY * rotated.y;

    VSOutput vout;
    vout.PositionPS = mul(float4(worldPos, 1.0), ViewProj);
    vout.UV = vin.Position.xy * 2.0;
    vout.Color = inst.Color;
    vout.HardnessHeat = float2(inst.EdgeHardness, inst.Heat);
    vout.Erosion = inst.Erosion;
    vout.VolumeOffset = worldPos - inst.VolumeCenter;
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
// Vertex Shaders
// -----------------------------------------------------------------------------
VSOutput VSInstancedParticleCameraFacing(VSVertexInput vin, VSInstanceInput inst)
{
    float3 forward = normalize(inst.Position - CameraPosition);
    float3 referenceUp = float3(0.0, 1.0, 0.0);
    if (abs(dot(referenceUp, forward)) > 0.999f)
        referenceUp = float3(1.0, 0.0, 0.0);

    float3 basisX = normalize(cross(referenceUp, forward));
    float3 basisY = cross(forward, basisX);

    return ComputeVSOutput(vin, inst, basisX, basisY);
}

VSOutput VSInstancedParticleCameraFacingAxisLocked(VSVertexInput vin, VSInstanceInput inst)
{
    float3 up = ComputeAxisBillboardUp(inst.Position, inst.Orientation);
    float3 basisX = inst.Orientation;
    float3 basisY = normalize(cross(inst.Orientation, up));

    return ComputeVSOutput(vin, inst, basisX, basisY);
}

VSOutput VSInstancedParticleViewAligned(VSVertexInput vin, VSInstanceInput inst)
{
    float3 referenceUp = float3(0.0, 1.0, 0.0);
    if (abs(dot(referenceUp, CameraForward)) > 0.999f)
        referenceUp = float3(1.0, 0.0, 0.0);

    float3 basisX = normalize(cross(referenceUp, CameraForward));
    float3 basisY = cross(CameraForward, basisX);

    return ComputeVSOutput(vin, inst, basisX, basisY);
}

// Fixed in the world: the quad lies in the plane whose normal is the particle's orientation (its
// emission direction), e.g. flat on the ground for Direction = up. Cf. Unity's Render Alignment
// World/Local, Niagara's Custom Facing Vector.
VSOutput VSInstancedParticleWorldAligned(VSVertexInput vin, VSInstanceInput inst)
{
    // Build the basis like the camera-facing modes (forward = into the quad), with forward pointing
    // away from the viewer so the quad is front-facing (not culled) from whichever side it is seen.
    float3 forward = -normalize(inst.Orientation);
    if (dot(forward, inst.Position - CameraPosition) < 0.0)
        forward = -forward;
    float3 helper = abs(forward.y) < 0.99 ? float3(0.0, 1.0, 0.0) : float3(0.0, 0.0, 1.0);
    float3 basisX = normalize(cross(helper, forward));
    float3 basisY = cross(forward, basisX);

    return ComputeVSOutput(vin, inst, basisX, basisY);
}

VSOutput VSInstancedParticleViewAlignedAxisLocked(VSVertexInput vin, VSInstanceInput inst)
{
    float3 basisX = inst.Orientation;
    float3 basisY = normalize(CameraForward - dot(CameraForward, inst.Orientation) * inst.Orientation);
    basisY = cross(basisY, basisX);

    return ComputeVSOutput(vin, inst, basisX, basisY);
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
    vout.VolumeOffset = vin.Position - VolumeNormal.xyz;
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

// Texture coordinate in the shape mask. With TextureVariants > 1 the mask is a horizontal strip and
// each particle uses one cell, picked from its seed (cf. Unity Texture Sheet Animation random frame).
float2 MaskUV(float2 uv, float seed)
{
    float2 t = uv * float2(0.5, -0.5) + 0.5;
    float count = max(TextureVariants, 1.0);
    float cell = min(floor(frac(seed * 0.618034) * count), count - 1.0);
    return float2((cell + t.x) / count, t.y);
}

// Shape field at a sprite UV: 1 at the centre, 0 at the rim, optionally broken up by noise.
// TODO(2.4): replace the procedural noise with an authored, mipmapped erosion texture (the engine
// standard). Measured ~2.3x the no-noise pixel cost vs ~1x for a texture sample; matters under heavy
// overdraw and on integrated GPUs. A/B the look before switching.
float ShapeField(float2 uv, float4 erosion)
{
    float field;
    if (Ribbon > 0.0)
    {
        // Across the band: 1 on its centre line, 0 at its edges. A mask spans the band's width, its U
        // running along the ribbon (wrapping when tiled).
        field = UseShapeTexture > 0.0
            ? SAMPLE_TEXTURE(ShapeTexture, float2(uv.x, 0.5 - 0.5 * uv.y)).r
            : saturate(1.0 - abs(uv.y));
    }
    else
    {
        field = saturate(1.0 - length(uv));
        if (UseShapeTexture > 0.0)
            field = SAMPLE_TEXTURE(ShapeTexture, MaskUV(uv, erosion.y)).r;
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
    // --- Shape field: 1 at the centre, 0 at the rim, optionally broken up by noise ---
    float field = ShapeField(pin.UV, pin.Erosion);

    // --- Alpha erosion: threshold rises with age; EdgeHardness sets edge width ---
    // With erosion = 0 and no noise this equals smoothstep(1, EdgeHardness, dist).
    float threshold = pin.Erosion.x;
    float alpha = smoothstep(threshold, threshold + (1.0 - pin.HardnessHeat.x), field);

    // --- Single-layer draws (AlphaClip > 0): binary coverage ---
    // The stencil lets exactly one particle write each pixel, so coverage must be all-or-nothing;
    // a partially transparent rim claiming a pixel over another particle's interior shows as a
    // lighter seam. Opacity then comes only from the particle colour (uniform, as in stencil
    // planar shadows).
    if (AlphaClip > 0.0)
    {
        clip(alpha - AlphaClip);
        alpha = 1.0;
    }

    // --- Final color ---
    float4 color = pin.Color;
    if (HeatBands > 0.0)
    {
        // Stepped colour bands (toon fire): how deep inside the eroded shape this pixel is,
        // scaled by the particle's heat, picks one of four palette colours. Puffs cool from the
        // inside out as Heat falls over their life.
        float inner = saturate((field - threshold) / max(1.0 - threshold, 0.001));
        float band = inner * pin.HardnessHeat.y * 4.0;
        float3 rgb = Palette0.rgb;
        if (band >= 1.0) rgb = Palette1.rgb;
        if (band >= 2.0) rgb = Palette2.rgb;
        if (band >= 3.0) rgb = Palette3.rgb;
        color.rgb = rgb;
    }
    if (Lit > 0.0)
    {
        // Lit matter (smoke, dust): treat the sprite as a hemisphere facing the camera so it has a
        // lit side and a shadow side, like the geometry around it. Cf. Unity URP Particles/Lit and
        // Unreal lit translucency with a spherical (normal-mapped) billboard.
        // Ribbons shade as tubes: round across the band, flat along it.
        float2 uv = Ribbon > 0.0 ? float2(0.0, clamp(pin.UV.y, -1.0, 1.0)) : clamp(pin.UV, -1.0, 1.0);
        float3 bump = 0;
        if (MaskBump > 0.0 && UseShapeTexture > 0.0 && Ribbon <= 0.0)
        {
            // Height-to-normal from the mask (cf. Unreal NormalFromHeightmap, normal-mapped lit smoke):
            // each lump of the puff tilts toward or away from the light on its own.
            float2 t = MaskUV(pin.UV, pin.Erosion.y);
            const float e = 1.0 / 96.0;                                // of one mask's width
            float ex = e / max(TextureVariants, 1.0);
            float hx = SAMPLE_TEXTURE(ShapeTexture, t + float2(ex, 0)).r - SAMPLE_TEXTURE(ShapeTexture, t - float2(ex, 0)).r;
            float hy = SAMPLE_TEXTURE(ShapeTexture, t - float2(0, e)).r - SAMPLE_TEXTURE(ShapeTexture, t + float2(0, e)).r;
            bump -= (pin.BasisX * hx + pin.BasisY * hy) * MaskBump;
        }
        float3 sprite = pin.BasisX * uv.x + pin.BasisY * uv.y + pin.BasisZ * sqrt(saturate(1.0 - dot(uv, uv)));
        if (VolumeNormal.w > 0.0)
        {
            // Normals from one shared volume instead of each sprite's own hemisphere, so many particles
            // shade as one mass (one lit side, one rim) rather than a pile of balls. Cf. Unreal
            // Cascade's Emitter Normals Mode (Spherical / Cylindrical), Unity's renderer Normal Direction.
            float3 toEye = normalize(CameraPosition - pin.WorldPos);
            float3 d = pin.VolumeOffset;
            if (VolumeNormalParams.y > 0.5)
            {
                d.y = 0.0;
                toEye = normalize(float3(toEye.x, 0.0, toEye.z));
            }
            float3 volume = normalize(d + toEye * VolumeNormal.w);   // facing the eye at the centre, radial at the rim
            sprite = lerp(normalize(sprite), volume, VolumeNormalParams.x);
        }
        float3 n = normalize(sprite + bump);
        float key = saturate((dot(n, KeyDirection) + 0.3) / 1.3);   // slight wrap: thin volumes
        float3 lit = pin.Color.rgb * (SceneLight(n, key) + PointLighting(pin.WorldPos, n, pixel));
        float3 toEye = normalize(CameraPosition - pin.WorldPos);
        if (Reflectivity > 0.0)
        {
            // Liquids read by reflection, not diffuse shading: the body shows its transmitted colour
            // where it faces the viewer and mirrors the sky toward its rims (Schlick Fresnel, as in
            // engine water shading). The visible sky is the background colour.
            float f = 0.04 + 0.96 * pow(1.0 - saturate(dot(n, toEye)), 5.0);
            lit = lerp(lit, SkyColor, saturate(Reflectivity * (0.25 + 0.75 * f * 4.0)));
        }
        if (Specular.x > 0.0)
        {
            // Wet highlight (Blinn-Phong): what makes water read as liquid rather than chalk.
            // Cf. Unity URP Particles/Lit Specular/Smoothness, Unreal lit translucency specular.
            float3 h = normalize(KeyDirection + toEye);
            lit += KeyColor * Specular.x * pow(saturate(dot(n, h)), Specular.y);
        }
        if (Transmission.x + Transmission.y > 0.0)
        {
            // Light scattered through thin matter toward the viewer: backlit spray and foam glow at
            // their thin edges. Barre-Brisebois & Bouchard, "Approximating Translucency for a Fast,
            // Cheap and Convincing Subsurface Scattering Look" (GDC 2011, Frostbite). Thickness from
            // the shape field: dense centres transmit less than wispy rims. The ambient part is
            // uniform: modulating it by thickness outlined every sprite's rim.
            float3 through = KeyDirection + n * 0.3;                  // normal distortion
            float scatter = pow(saturate(dot(toEye, -through)), 3.0);
            float thickness = 1.0 - 0.7 * saturate(field);
            lit += pin.Color.rgb * (KeyColor * Transmission.x * scatter * thickness + Transmission.y);
        }
        if (Incandescence > 0.0)
        {
            // Burning matter (cf. the temperature channel of baked explosion flipbooks, Unreal's
            // Blackbody node): the puff's temperature, hotter toward the inside of its shape so rims
            // cool first, drives a smooth ramp through the palette in HDR. Hot pixels are fire; as the
            // temperature falls the lit albedo shows through, so the same puff becomes its smoke.
            float inner = saturate((field - threshold) / max(1.0 - threshold, 0.001));
            float temperature = pin.HardnessHeat.y * lerp(0.35, 1.0, inner);
            float band = saturate(temperature) * 3.0;
            float3 ramp = lerp(Palette0.rgb, Palette1.rgb, saturate(band));
            ramp = lerp(ramp, Palette2.rgb, saturate(band - 1.0));
            ramp = lerp(ramp, Palette3.rgb, saturate(band - 2.0));
            float glow = smoothstep(0.05, 0.4, temperature);       // fire vs smoke at this pixel
            lit = lerp(lit, ramp * Incandescence * (0.4 + temperature), glow);
            color.a = lerp(color.a, 1.0, glow);                     // flame is dense; smoke keeps its albedo alpha
        }
        color.rgb = lit;
    }
    color.a *= alpha;
    if (SoftDistance > 0.0)
    {
        // Soft particles: fade by the gap between this pixel and the opaque surface behind it, so a
        // sprite meets the ground, a log or a rock in a soft line instead of a hard cut (Unity Soft
        // Particles, Unreal DepthFade; Lorach, "Soft Particles", NVIDIA 2007). The scene depth is
        // read at this pixel's own position (Unreal's SvPosition, Godot's FRAGCOORD), at its texel centre
        // (floor + 0.5 holds whether the platform reports the pixel's corner or its centre).
        float2 screen = (floor(pixel) + 0.5) * SceneTexel;
        float scene = tex2Dlod(SceneDepthSampler, float4(screen, 0.0, 0.0)).r;
        color.a *= saturate((scene - distance(pin.WorldPos, CameraPosition)) / SoftDistance);
    }
    color.rgb *= color.a;   // premultiplied
    if (Emissive > 0.0)
    {
        // Additive in the premultiplied blend (alpha 0 = nothing occluded), scaled into HDR so the
        // brightest parts bloom (cf. Unity Particles/Unlit Additive with HDR colour, Unreal emissive).
        // With EmissiveOpacity it also covers the scene behind, so its own colour reads even over a
        // bright background (cf. Unity's Premultiply particle blend mode, Unreal translucent emissive
        // with opacity).
        color.rgb *= Emissive;
        color.a *= EmissiveOpacity;
    }

    return color;
}

TECHNIQUE(ParticleEffect_CameraFacing, VSInstancedParticleCameraFacing, PSInstancedParticle);
TECHNIQUE(ParticleEffect_CameraFacingAxisLocked, VSInstancedParticleCameraFacingAxisLocked, PSInstancedParticle);
TECHNIQUE(ParticleEffect_ViewAligned, VSInstancedParticleViewAligned, PSInstancedParticle);
TECHNIQUE(ParticleEffect_ViewAlignedAxisLocked, VSInstancedParticleViewAlignedAxisLocked, PSInstancedParticle);
TECHNIQUE(ParticleEffect_WorldAligned, VSInstancedParticleWorldAligned, PSInstancedParticle);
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
float MaskHeight(float2 uv, float seed)
{
    return SAMPLE_TEXTURE(ShapeTexture, MaskUV(uv, seed)).r;
}

float4 PSDistortion(VSOutput pin) : SV_Target0
{
    float2 slope;
    float coverage = 1.0;
    if (UseShapeTexture > 0.0)
    {
        // Mask as height: central differences (cf. Unreal NormalFromHeightmap). Erosion masks where
        // it counts, as it masks colour.
        const float e = 0.03;
        float seed = pin.Erosion.y;
        slope = float2(MaskHeight(pin.UV + float2(e, 0), seed) - MaskHeight(pin.UV - float2(e, 0), seed),
                       MaskHeight(pin.UV + float2(0, e), seed) - MaskHeight(pin.UV - float2(0, e), seed)) / (2.0 * e);
        float threshold = pin.Erosion.x;
        coverage = smoothstep(threshold, threshold + (1.0 - pin.HardnessHeat.x), MaskHeight(pin.UV, seed));
    }
    else
    {
        // Round sprite: a smooth lens bump h = (1 - r^2)^2, flat at the centre and the rim, so the
        // refraction has no seams. Its slope peaks at ~1.54 at r = 0.58.
        float r2 = dot(pin.UV, pin.UV);
        slope = r2 < 1.0 ? -4.0 * pin.UV * (1.0 - r2) : float2(0.0, 0.0);
    }
    float2 offset = (pin.ScreenBasis.xy * slope.x + pin.ScreenBasis.zw * slope.y) * (Distortion * pin.Color.a * coverage);
    return float4(clamp(offset, -0.1, 0.1), 0.0, 0.0);
}

TECHNIQUE(ParticleEffect_CameraFacing_Distortion, VSInstancedParticleCameraFacing, PSDistortion);
TECHNIQUE(ParticleEffect_CameraFacingAxisLocked_Distortion, VSInstancedParticleCameraFacingAxisLocked, PSDistortion);
TECHNIQUE(ParticleEffect_ViewAligned_Distortion, VSInstancedParticleViewAligned, PSDistortion);
TECHNIQUE(ParticleEffect_ViewAlignedAxisLocked_Distortion, VSInstancedParticleViewAlignedAxisLocked, PSDistortion);
TECHNIQUE(ParticleEffect_WorldAligned_Distortion, VSInstancedParticleWorldAligned, PSDistortion);
