// Ground.fx
// Flat, lit ground plane with distance fog: the scene light, plus the point lights and decals cast by effects.

#include "Macros.fxh"
#include "Lighting.fxh"

LIGHTING_PARAMETERS
#include "LightingFunctions.fxh"
#include "Decals.fxh"
#include "SceneDepth.fxh"

float4x4 ViewProj;
float3 CameraPosition;
float3 Albedo;

struct VSInput
{
    float4 Position : POSITION0;
};

struct VSOutput
{
    float4 PositionPS : SV_Position;
    float3 WorldPos : TEXCOORD0;
};

VSOutput VSGround(VSInput vin)
{
    VSOutput vout;
    vout.PositionPS = mul(vin.Position, ViewProj);
    vout.WorldPos = vin.Position.xyz;
    return vout;
}

OpaqueOutput PSGround(VSOutput pin)
{
    float3 n = float3(0.0, 1.0, 0.0);
    float3 emission;
    float3 albedo = ApplyDecals(Albedo, pin.WorldPos, n, emission);
    float3 rgb = albedo * (SceneLight(n, saturate(dot(n, KeyDirection))) + PointLighting(pin.WorldPos, n)) + emission;
    float d = distance(pin.WorldPos, CameraPosition);
    return OpaqueResult(float4(ApplyFog(rgb, d), 1.0), d);
}

TECHNIQUE(Ground, VSGround, PSGround);
