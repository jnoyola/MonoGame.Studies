#include "Macros.fxh"

cbuffer Parameters : register(b0)
{
    float3 CameraPosition;
    float3 CameraForward;
    float4x4 ViewProj;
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
};

struct VSOutput
{
    float4 PositionPS : SV_Position;
    float2 UV : TEXCOORD0;
    float4 Color : COLOR0;
    float EdgeHardness : TEXCOORD1;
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
float4 PSInstancedParticle(VSOutput pin) : SV_Target0
{
    // --- Radial falloff ---
    float dist = length(pin.UV);
    float alpha = smoothstep(1.0, pin.EdgeHardness, dist);

    // --- Final color ---
    float4 color = pin.Color;
    color.a *= alpha;
    color.rgb *= color.a;

    return color;
}

TECHNIQUE(ParticleEffect_CameraFacing, VSInstancedParticleCameraFacing, PSInstancedParticle);
TECHNIQUE(ParticleEffect_CameraFacingAxisLocked, VSInstancedParticleCameraFacingAxisLocked, PSInstancedParticle);
TECHNIQUE(ParticleEffect_ViewAligned, VSInstancedParticleViewAligned, PSInstancedParticle);
TECHNIQUE(ParticleEffect_ViewAlignedAxisLocked, VSInstancedParticleViewAlignedAxisLocked, PSInstancedParticle);
