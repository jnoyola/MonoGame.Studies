// Character.fx: Study 1's skinned, vertex-coloured characters under this study's light, shadows and air.
#include "Common.fxh"

float4x3 World;             // to camera-relative space
float4x3 Bones[72];
float Fade;                 // 1 draws every pixel, 0 none, dithered between
float2 ViewportSize;

struct SkinInput
{
    float4 Position : POSITION0;
    uint4 BoneIndices : BLENDINDICES0;
    float4 BoneWeights : BLENDWEIGHT0;
    float3 Normal : NORMAL0;
    float4 Color : COLOR;
};

struct SkinOutput
{
    float4 Position : SV_Position;
    float3 Rel : TEXCOORD0;
    float3 Normal : TEXCOORD1;
    float3 Color : TEXCOORD2;
    float4 Screen : TEXCOORD3;
};

float4x3 Skinning(SkinInput vin)
{
    return Bones[vin.BoneIndices.x] * vin.BoneWeights.x + Bones[vin.BoneIndices.y] * vin.BoneWeights.y
        + Bones[vin.BoneIndices.z] * vin.BoneWeights.z + Bones[vin.BoneIndices.w] * vin.BoneWeights.w;
}

SkinOutput VSSkinned(SkinInput vin)
{
    SkinOutput vout;
    float4x3 skinning = Skinning(vin);
    vout.Rel = mul(float4(mul(vin.Position, skinning), 1), World);
    vout.Normal = normalize(mul(mul(vin.Normal, (float3x3)skinning), (float3x3)World));
    vout.Position = mul(float4(vout.Rel, 1), ViewProjection);
    vout.Color = vin.Color.rgb;
    vout.Screen = vout.Position;
    return vout;
}

float4 PSSkinned(SkinOutput pin) : SV_Target0
{
    float3 n = normalize(pin.Normal);
    float shadow = min(CascadeShadow(pin.Rel, n), HorizonShadow(pin.Rel)) * CloudShadow(pin.Rel);
    float light = SunLight(n, shadow);
    float edge = pow(1.0 - saturate(dot(n, normalize(-pin.Rel))), 3.0) * (0.15 + Bands.w);
    float3 color = pin.Color * (SunColor * light + Ambient(n, light)) + SkyAmbient * edge * 0.5;
    return ToScene(color, pin.Rel);
}

float4 PSSkinnedFading(SkinOutput pin) : SV_Target0
{
    clip(Fade - DitherPattern(pin.Screen, ViewportSize) - 0.001);
    return PSSkinned(pin);
}

ShadowOutput VSSkinnedShadow(SkinInput vin)
{
    return ToShadow(mul(float4(mul(vin.Position, Skinning(vin)), 1), World));
}

TECHNIQUE(Skinned, VSSkinned, PSSkinned)
TECHNIQUE(SkinnedFading, VSSkinned, PSSkinnedFading)
TECHNIQUE(SkinnedShadow, VSSkinnedShadow, PSShadow)
