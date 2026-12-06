// LitModel.fx
// Vertex-coloured opaque models lit like the ground: the scene light, the point lights cast by effects,
// decals, and distance fog (see Study2.Game/Rendering/LitModel.cs). Replaces BasicEffect, which has no point lights.

#include "Macros.fxh"
#include "Lighting.fxh"

LIGHTING_PARAMETERS
#include "LightingFunctions.fxh"
#include "Decals.fxh"
#include "SceneDepth.fxh"

float4x4 World;      // uniform scale only: normals use its upper 3x3
float4x4 ViewProj;
float3 CameraPosition;

struct VSInput
{
    float4 Position : POSITION0;
    float3 Normal : NORMAL0;
    float4 Color : COLOR0;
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
    float4 world = mul(vin.Position, World);
    vout.PositionPS = mul(world, ViewProj);
    vout.WorldPos = world.xyz;
    vout.Normal = mul(vin.Normal, (float3x3)World);
    vout.Color = vin.Color;
    return vout;
}

OpaqueOutput PSLitModel(VSOutput pin)
{
    float3 n = normalize(pin.Normal);
    float3 light = SceneLight(n, saturate(dot(n, KeyDirection))) + PointLighting(pin.WorldPos, n);
    float3 emission;
    float3 albedo = ApplyDecals(pin.Color.rgb, pin.WorldPos, n, emission);
    float d = distance(pin.WorldPos, CameraPosition);
    return OpaqueResult(float4(ApplyFog(albedo * light + emission, d), 1.0), d);
}

TECHNIQUE(LitModel, VSLitModel, PSLitModel);
