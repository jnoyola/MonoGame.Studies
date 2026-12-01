// Ground.fx
// Flat, lit ground plane with distance fog: the scene light, plus the point lights cast by effects.

#include "Macros.fxh"
#include "Lighting.fxh"

LIGHTING_PARAMETERS
#include "LightingFunctions.fxh"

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

float4 PSGround(VSOutput pin) : SV_Target0
{
    float3 n = float3(0.0, 1.0, 0.0);
    float3 rgb = Albedo * (SceneLight(n, saturate(dot(n, KeyDirection))) + PointLighting(pin.WorldPos, n));
    rgb = ApplyFog(rgb, distance(pin.WorldPos, CameraPosition));
    return float4(rgb, 1.0);
}

TECHNIQUE(Ground, VSGround, PSGround);
