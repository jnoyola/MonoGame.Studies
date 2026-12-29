// Sky.fx: the sky behind everything.
#include "Common.fxh"

float4x4 InverseViewProjection;

struct SkyOutput
{
    float4 Position : SV_Position;
    float2 Screen : TEXCOORD0;
};

SkyOutput VSSky(float4 position : POSITION0)
{
    SkyOutput vout;
    vout.Position = float4(position.xy, 1, 1);
    vout.Screen = position.xy;
    return vout;
}

float4 PSSky(SkyOutput pin) : SV_Target0
{
    float4 far = mul(float4(pin.Screen, 1, 1), InverseViewProjection);
    float3 color = SkyColor(normalize(far.xyz / far.w));
    return float4(sqrt(color), 1);
}

TECHNIQUE(Sky, VSSky, PSSky)
