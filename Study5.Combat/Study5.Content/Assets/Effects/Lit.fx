// Lit.fx: the opaque scene, static and skinned. One sun, a sky and ground ambient, up to eight point
// lights (braziers, sparks, spells) and fog, per pixel, in HDR: PostProcess.fx blooms what passes 1.

#include "Macros.fxh"

#define MAX_BONES 72
#define MAX_LIGHTS 8

float4x4 World;
float4x4 ViewProjection;
float4x3 Bones[MAX_BONES];

float3 EyePosition;
float3 SunDirection;     // the way it shines
float3 SunColor;
float3 SkyColor;         // ambient from above
float3 GroundColor;      // ambient from below
float3 FogColor;
float2 FogRange;         // start, 1 / length

float4 LightPosition[MAX_LIGHTS];   // xyz, 1 / radius
float3 LightColor[MAX_LIGHTS];

float3 Tint;
float3 Glow;             // what a fighter's visor shines with, where its picture's alpha is 0
float3 RimColor;
float4 Flash;            // rgb, amount: the white-out of a hit
float Fade;              // dithered: 1 draws every pixel, 0 none
float2 ViewportSize;

DECLARE_TEXTURE(Albedo, 0);

struct VSOutput
{
    float4 PositionPS : SV_Position;
    float4 Color : COLOR0;
    float3 Normal : TEXCOORD0;
    float3 PositionWS : TEXCOORD1;
    float4 Screen : TEXCOORD2;
    float2 Texture : TEXCOORD3;
};

struct VSStaticInput
{
    float4 Position : POSITION0;
    float3 Normal : NORMAL0;
    float4 Color : COLOR0;   // alpha 0 glows: the colour is emitted, not lit
};

struct VSSkinnedInput
{
    float4 Position : POSITION0;
    uint4 BoneIndices : BLENDINDICES0;
    float4 BoneWeights : BLENDWEIGHT0;
    float3 Normal : NORMAL0;
    float2 Texture : TEXCOORD0;
};

VSOutput Finish(float4 position, float3 normal, float4 color, float2 uv)
{
    VSOutput vout;
    float4 world = mul(position, World);
    vout.PositionPS = mul(world, ViewProjection);
    vout.PositionWS = world.xyz;
    vout.Normal = mul(normal, (float3x3)World);
    vout.Color = color;
    vout.Screen = vout.PositionPS;
    vout.Texture = uv;
    return vout;
}

VSOutput VSStatic(VSStaticInput vin)
{
    return Finish(vin.Position, vin.Normal, vin.Color, 0);
}

VSOutput VSSkinned(VSSkinnedInput vin)
{
    float4x3 skin = Bones[vin.BoneIndices.x] * vin.BoneWeights.x
                  + Bones[vin.BoneIndices.y] * vin.BoneWeights.y
                  + Bones[vin.BoneIndices.z] * vin.BoneWeights.z
                  + Bones[vin.BoneIndices.w] * vin.BoneWeights.w;
    return Finish(float4(mul(vin.Position, skin), 1), mul(vin.Normal, (float3x3)skin), 1, vin.Texture);
}

// albedo's alpha is how much is lit; the rest shines by itself, with the colour given.
float3 Shade(VSOutput pin, float4 albedo, float3 shine)
{
    float3 n = normalize(pin.Normal);
    float3 view = EyePosition - pin.PositionWS;
    float3 v = normalize(view);
    float3 light = lerp(GroundColor, SkyColor, n.y * 0.5 + 0.5);
    light += SunColor * saturate(dot(n, -SunDirection));
    [unroll]
    for (int i = 0; i < MAX_LIGHTS; i++)
    {
        float3 to = LightPosition[i].xyz - pin.PositionWS;
        float distance = length(to);
        float reach = saturate(1 - distance * LightPosition[i].w);
        // Wrapped a little past the edge, so a light behind a body still outlines it.
        light += LightColor[i] * (reach * reach * saturate(dot(n, to / max(distance, 1e-3)) * 0.8 + 0.2));
    }
    float3 color = albedo.rgb * Tint * light;
    // A rim against the dark: fighters must stand out from the arena at a glance.
    float edge = 1 - saturate(dot(n, v));
    color += RimColor * (edge * edge * edge * saturate(n.y * 0.5 + 0.6));
    color = lerp(shine, color, albedo.a);
    color = lerp(color, Flash.rgb, Flash.a * (0.55 + 0.45 * edge));
    return lerp(color, FogColor, saturate((length(view) - FogRange.x) * FogRange.y));
}

float4 PSLit(VSOutput pin) : SV_Target0
{
    return float4(Shade(pin, float4(pin.Color.rgb, step(0.5, pin.Color.a)), pin.Color.rgb * 2.6), 1);
}

float4 PSLitTextured(VSOutput pin) : SV_Target0
{
    return float4(Shade(pin, SAMPLE_TEXTURE(Albedo, pin.Texture), Glow), 1);
}

// Ordered dither, from a 4x4 Bayer matrix computed without tables (Study 3's camera fade).
float Bayer2(float2 a)
{
    a = floor(a);
    return frac(a.x * 0.5 + a.y * a.y * 0.75);
}

void Dissolve(VSOutput pin)
{
    float2 pixel = (pin.Screen.xy / pin.Screen.w * float2(0.5, -0.5) + 0.5) * ViewportSize;
    clip(Fade - (Bayer2(pixel * 0.5) * 0.25 + Bayer2(pixel)) - 0.001);
}

float4 PSLitFaded(VSOutput pin) : SV_Target0
{
    Dissolve(pin);
    return PSLit(pin);
}

float4 PSLitTexturedFaded(VSOutput pin) : SV_Target0
{
    Dissolve(pin);
    return PSLitTextured(pin);
}

// A body flattened onto the ground along the sun: World already ends in that projection. Darkens once
// per pixel (the stencil sees to it).
float4 PSShadow(VSOutput pin) : SV_Target0
{
    return float4(0, 0, 0, Fade * 0.5);
}

TECHNIQUE(Static, VSStatic, PSLit);
TECHNIQUE(StaticFaded, VSStatic, PSLitFaded);
TECHNIQUE(StaticShadow, VSStatic, PSShadow);
TECHNIQUE(Skinned, VSSkinned, PSLitTextured);
TECHNIQUE(SkinnedFaded, VSSkinned, PSLitTexturedFaded);
TECHNIQUE(SkinnedShadow, VSSkinned, PSShadow);
