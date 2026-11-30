#include "Macros.fxh"

cbuffer Parameters : register(b0)
{
    float3 CameraPosition;
    float3 CameraForward;
    float4x4 ViewProj;
    float AlphaClip; // discard pixels below this alpha (0 = keep all); used by single-layer emitters
    float HeatBands; // > 0: colour comes from Palette0..3 in stepped bands by heat inside the shape
    float4 Palette0; // outermost / coolest band
    float4 Palette1;
    float4 Palette2;
    float4 Palette3; // innermost / hottest band
};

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
};

struct VSOutput
{
    float4 PositionPS : SV_Position;
    float2 UV : TEXCOORD0;
    float4 Color : COLOR0;
    float EdgeHardness : TEXCOORD1;
    float4 Erosion : TEXCOORD2;
    float Heat : TEXCOORD3;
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
    vout.EdgeHardness = inst.EdgeHardness;
    vout.Erosion = inst.Erosion;
    vout.Heat = inst.Heat;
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

VSOutput VSInstancedParticleViewAlignedAxisLocked(VSVertexInput vin, VSInstanceInput inst)
{
    float3 basisX = inst.Orientation;
    float3 basisY = normalize(CameraForward - dot(CameraForward, inst.Orientation) * inst.Orientation);
    basisY = cross(basisY, basisX);

    return ComputeVSOutput(vin, inst, basisX, basisY);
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

// Shape field at a sprite UV: 1 at the centre, 0 at the rim, optionally broken up by noise.
// TODO(2.4): replace the procedural noise with an authored, mipmapped erosion texture (the engine
// standard). Measured ~2.3x the no-noise pixel cost vs ~1x for a texture sample; matters under heavy
// overdraw and on integrated GPUs. A/B the look before switching.
float ShapeField(float2 uv, float4 erosion)
{
    float field = saturate(1.0 - length(uv));
    float noiseStrength = erosion.z;
    if (noiseStrength > 0.0)
    {
        float2 p = uv * erosion.w + erosion.y;
        float n = ValueNoise(p) * 0.65 + ValueNoise(p * 2.03 + 17.1) * 0.35;
        field *= lerp(1.0, n * 1.6, noiseStrength);
    }
    return field;
}

float4 PSInstancedParticle(VSOutput pin) : SV_Target0
{
    // --- Shape field: 1 at the centre, 0 at the rim, optionally broken up by noise ---
    float field = ShapeField(pin.UV, pin.Erosion);

    // --- Alpha erosion: threshold rises with age; EdgeHardness sets edge width ---
    // With erosion = 0 and no noise this equals smoothstep(1, EdgeHardness, dist).
    float threshold = pin.Erosion.x;
    float alpha = smoothstep(threshold, threshold + (1.0 - pin.EdgeHardness), field);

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
        float band = inner * pin.Heat * 4.0;
        float3 rgb = Palette0.rgb;
        if (band >= 1.0) rgb = Palette1.rgb;
        if (band >= 2.0) rgb = Palette2.rgb;
        if (band >= 3.0) rgb = Palette3.rgb;
        color.rgb = rgb;
    }
    color.a *= alpha;
    color.rgb *= color.a;   // premultiplied

    return color;
}

TECHNIQUE(ParticleEffect_CameraFacing, VSInstancedParticleCameraFacing, PSInstancedParticle);
TECHNIQUE(ParticleEffect_CameraFacingAxisLocked, VSInstancedParticleCameraFacingAxisLocked, PSInstancedParticle);
TECHNIQUE(ParticleEffect_ViewAligned, VSInstancedParticleViewAligned, PSInstancedParticle);
TECHNIQUE(ParticleEffect_ViewAlignedAxisLocked, VSInstancedParticleViewAlignedAxisLocked, PSInstancedParticle);
