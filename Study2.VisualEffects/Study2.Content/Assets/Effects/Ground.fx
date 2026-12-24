// Ground.fx
// Flat, lit ground plane: the scene light, plus the point lights and decals cast by effects. Forward
// (Ground), or into the G-buffer for the deferred path (GroundGBuffer), with the reference grid's lines
// (GridGBuffer).

#include "Macros.fxh"
#include "Lighting.fxh"

LIGHTING_PARAMETERS
#include "LightingFunctions.fxh"
#include "Decals.fxh"
#include "SceneDepth.fxh"

float4x4 ViewProj;
float4x4 World;      // the grid's placement (GridGBuffer)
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

OpaqueOutput PSGround(VSOutput pin, float2 pixel : VPOS)
{
    float3 n = float3(0.0, 1.0, 0.0);
    float3 emission;
    float3 albedo = ApplyDecals(Albedo, pin.WorldPos, n, pixel, emission);
    float3 rgb = albedo * (SceneLight(n, saturate(dot(n, KeyDirection))) + PointLighting(pin.WorldPos, n, pixel)) + emission;
    float d = distance(pin.WorldPos, CameraPosition);
    return OpaqueResult(float4(rgb, 1.0), d);
}

// Deferred: albedo after decals, the up normal and the decals' glow; the lighting pass shades it.
GBufferOutput PSGroundGBuffer(VSOutput pin, float2 pixel : VPOS)
{
    float3 n = float3(0.0, 1.0, 0.0);
    float3 emission;
    float3 albedo = ApplyDecals(Albedo, pin.WorldPos, n, pixel, emission);
    return GBufferResult(albedo, n, emission, distance(pin.WorldPos, CameraPosition));
}

// The reference grid's lines in the G-buffer: black (so black once lit, as drawn forward), on the ground.
struct GridInput
{
    float4 Position : POSITION0;
    float4 Color : COLOR0;
};

VSOutput VSGrid(GridInput vin)
{
    VSOutput vout;
    float4 world = mul(vin.Position, World);
    vout.PositionPS = mul(world, ViewProj);
    vout.WorldPos = world.xyz;
    return vout;
}

GBufferOutput PSGridGBuffer(VSOutput pin)
{
    return GBufferResult(float3(0.0, 0.0, 0.0), float3(0.0, 1.0, 0.0), float3(0.0, 0.0, 0.0), distance(pin.WorldPos, CameraPosition));
}

TECHNIQUE(Ground, VSGround, PSGround);
TECHNIQUE(GroundGBuffer, VSGround, PSGroundGBuffer);
TECHNIQUE(GridGBuffer, VSGrid, PSGridGBuffer);
