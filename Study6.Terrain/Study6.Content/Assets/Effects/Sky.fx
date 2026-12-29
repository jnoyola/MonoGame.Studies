// Sky.fx: the sky behind everything, with the sun, drifting clouds and stars.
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
    float3 direction = normalize(far.xyz / far.w);
    float3 color = SkyColor(direction);
    float toward = dot(direction, SunDirection);
    color += SunColor * smoothstep(0.99955, 0.9997, toward) * 6.0;

    // Clouds on a flat ceiling, as seen from below; lit through where they are thin.
    float rise = max(direction.y, 0.0) + 0.06;
    float2 at = direction.xz / rise * 0.16 + Eye.xz / 30000.0;
    float cover = tex2Dlod(NoiseMapSampler, float4(at + Time * 0.0006, 0, 0)).r * 0.68 + tex2Dlod(NoiseMapSampler, float4(at * 3.1 - Time * 0.0011, 0, 0)).g * 0.32;
    float cloud = smoothstep(0.80 - Clouds * 0.52, 1.02 - Clouds * 0.5, cover);
    float thin = tex2Dlod(NoiseMapSampler, float4(at + SunDirection.xz * 0.02 + Time * 0.0006, 0, 0)).r;
    if (Bands.x > 0.0)
        cloud = smoothstep(0.35, 0.35 + Bands.y * 1.4, cloud);
    float3 cloudColor = SunColor * (0.62 - 0.38 * thin + 0.5 * pow(saturate(toward), 8.0)) + SkyAmbient * 0.75;
    color = lerp(color, cloudColor, cloud * 0.9 * smoothstep(0.0, 0.16, direction.y));

    // Stars as the light goes.
    float night = saturate(1.0 - dot(SkyTopColor, 1.0) * 6.0);
    float2 star = direction.xz / (1.0 + abs(direction.y)) * 90.0;
    float2 cell = floor(star);
    float2 random = frac(sin(float2(dot(cell, float2(127.1, 311.7)), dot(cell, float2(269.5, 183.3)))) * 43758.5);
    float spark = saturate(1.0 - length(frac(star) - random * 0.8 - 0.1) * 11.0) * step(0.72, random.x);
    color += night * spark * (1.0 - cloud) * saturate(direction.y * 4.0) * random.y;
    return float4(min(color, 16.0), 60000.0);
}

TECHNIQUE(Sky, VSSky, PSSky)
