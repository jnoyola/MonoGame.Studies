// LitModel.fx
// Vertex-coloured opaque models lit like the ground: the scene light, the point lights cast by effects and
// decals (see Study2.Game/Rendering/LitModel.cs). Replaces BasicEffect, which has no point lights. Forward
// (LitModel), or into the G-buffer for the deferred path (LitModelGBuffer). Instanced: each copy's world
// transform is a per-instance vertex (the affine matrix's first three columns).

#include "Macros.fxh"
#include "Lighting.fxh"

LIGHTING_PARAMETERS
#include "LightingFunctions.fxh"
#include "Decals.fxh"
#include "SceneDepth.fxh"

float4x4 ViewProj;
float3 CameraPosition;

struct VSInput
{
    float4 Position : POSITION0;
    float3 Normal : NORMAL0;
    float4 Color : COLOR0;
    // The copy's world transform, columns 0..2 (uniform scale only: normals use its upper 3x3).
    float4 World0 : TEXCOORD5;
    float4 World1 : TEXCOORD6;
    float4 World2 : TEXCOORD7;
};

struct VSOutput
{
    float4 PositionPS : SV_Position;
    float3 WorldPos : TEXCOORD0;
    float3 Normal : TEXCOORD1;
    float4 Color : COLOR0;
};

VSOutput VSLitModel(VSInput vin)
{
    VSOutput vout;
    float4 p = float4(vin.Position.xyz, 1.0);
    float4 world = float4(dot(p, vin.World0), dot(p, vin.World1), dot(p, vin.World2), 1.0);
    vout.PositionPS = mul(world, ViewProj);
    vout.WorldPos = world.xyz;
    vout.Normal = float3(dot(vin.Normal, vin.World0.xyz), dot(vin.Normal, vin.World1.xyz), dot(vin.Normal, vin.World2.xyz));
    vout.Color = vin.Color;
    return vout;
}

OpaqueOutput PSLitModel(VSOutput pin, float2 pixel : VPOS)
{
    float3 n = normalize(pin.Normal);
    float3 light = SceneLight(n, saturate(dot(n, KeyDirection))) + PointLighting(pin.WorldPos, n, pixel);
    float3 emission;
    float3 albedo = ApplyDecals(pin.Color.rgb, pin.WorldPos, n, pixel, emission);
    float d = distance(pin.WorldPos, CameraPosition);
    return OpaqueResult(float4(albedo * light + emission, 1.0), d);
}

// Deferred: albedo after decals, the normal and the decals' glow; the lighting pass shades it.
GBufferOutput PSLitModelGBuffer(VSOutput pin, float2 pixel : VPOS)
{
    float3 n = normalize(pin.Normal);
    float3 emission;
    float3 albedo = ApplyDecals(pin.Color.rgb, pin.WorldPos, n, pixel, emission);
    return GBufferResult(albedo, n, emission, distance(pin.WorldPos, CameraPosition));
}

TECHNIQUE(LitModel, VSLitModel, PSLitModel);
TECHNIQUE(LitModelGBuffer, VSLitModel, PSLitModelGBuffer);
