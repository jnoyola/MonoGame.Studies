// PostProcess.fx: resolves the HDR scene (see Rendering/PostProcessStack.cs).
//
// Distortion: the resolve samples the scene at UV + offset, read from a buffer that distortion
// effects draw signed offsets into (Unreal's distortion pass; Unity URP distortion particles).
//
// HDR bloom as in Unity URP / Unreal / Call of Duty: Advanced Warfare (Jorge Jimenez, "Next
// Generation Post Processing in Call of Duty: Advanced Warfare", SIGGRAPH 2014): threshold the HDR
// scene, build a mip chain with a 13-tap downsample, then walk back up with a 9-tap tent upsample,
// adding each level, and add the result to the scene.
//
// Only light above Threshold blooms. The scene is otherwise authored in 0..1, so bloom is opt-in:
// emissive particles (ParticleEmitter.Emissive > 1) are what glow.

#include "Macros.fxh"

DECLARE_TEXTURE(Source, 0);
DECLARE_TEXTURE(BloomTexture, 1);
DECLARE_TEXTURE(DistortionTexture, 2);   // RG = UV offset (CompositeDistorted only)

float2 TexelSize;   // of Source
float2 Threshold;   // x = threshold, y = soft knee width
float Intensity;    // composite only
float Radius;       // upsample tent radius, in source texels

struct VSInput
{
    float4 Position : POSITION0;
};

struct VSOutput
{
    float4 Position : SV_Position;
    float2 UV : TEXCOORD0;
};

VSOutput VSFullscreen(VSInput vin)
{
    VSOutput vout;
    vout.Position = float4(vin.Position.xy, 0.0, 1.0);
    vout.UV = vin.Position.xy * float2(0.5, -0.5) + 0.5;
    return vout;
}

float3 Tap(float2 uv) { return SAMPLE_TEXTURE(Source, uv).rgb; }

// 13 taps in overlapping 2x2 boxes, weighted (Jimenez 2014): no aliasing or pulsing as small bright
// sources move across texels.
float3 Downsample13(float2 uv)
{
    float2 t = TexelSize;
    float3 a = Tap(uv + t * float2(-2, -2));
    float3 b = Tap(uv + t * float2( 0, -2));
    float3 c = Tap(uv + t * float2( 2, -2));
    float3 d = Tap(uv + t * float2(-1, -1));
    float3 e = Tap(uv + t * float2( 1, -1));
    float3 f = Tap(uv + t * float2(-2,  0));
    float3 g = Tap(uv);
    float3 h = Tap(uv + t * float2( 2,  0));
    float3 i = Tap(uv + t * float2(-1,  1));
    float3 j = Tap(uv + t * float2( 1,  1));
    float3 k = Tap(uv + t * float2(-2,  2));
    float3 l = Tap(uv + t * float2( 0,  2));
    float3 m = Tap(uv + t * float2( 2,  2));
    return (d + e + i + j) * 0.125
         + (a + b + f + g) * 0.03125 + (b + c + g + h) * 0.03125
         + (f + g + k + l) * 0.03125 + (g + h + l + m) * 0.03125;
}

float4 PSPrefilter(VSOutput pin) : SV_Target0
{
    float3 c = Downsample13(pin.UV);
    // Soft-knee threshold (as Unity's bloom): a quadratic ramp over the knee, then linear.
    float brightness = max(c.r, max(c.g, c.b));
    float soft = clamp(brightness - Threshold.x + Threshold.y, 0.0, 2.0 * Threshold.y);
    soft = soft * soft / (4.0 * Threshold.y + 1e-5);
    float contribution = max(soft, brightness - Threshold.x) / max(brightness, 1e-5);
    return float4(c * contribution, 1.0);
}

float4 PSDownsample(VSOutput pin) : SV_Target0
{
    return float4(Downsample13(pin.UV), 1.0);
}

// 3x3 tent; drawn with additive blending onto the next larger level.
float4 PSUpsample(VSOutput pin) : SV_Target0
{
    float2 t = TexelSize * Radius;
    float3 s = Tap(pin.UV + t * float2(-1, -1)) + Tap(pin.UV + t * float2(1, -1))
             + Tap(pin.UV + t * float2(-1,  1)) + Tap(pin.UV + t * float2(1,  1));
    s += 2.0 * (Tap(pin.UV + t * float2(0, -1)) + Tap(pin.UV + t * float2(-1, 0))
              + Tap(pin.UV + t * float2(1,  0)) + Tap(pin.UV + t * float2(0,  1)));
    s += 4.0 * Tap(pin.UV);
    return float4(s / 16.0, 1.0);
}

float4 PSComposite(VSOutput pin) : SV_Target0
{
    float3 scene = SAMPLE_TEXTURE(Source, pin.UV).rgb;
    float3 bloom = SAMPLE_TEXTURE(BloomTexture, pin.UV).rgb;
    return float4(scene + bloom * Intensity, 1.0);
}

// Scene and bloom both read through the offset: the same as distorting the bloomed image.
float4 PSCompositeDistorted(VSOutput pin) : SV_Target0
{
    float2 uv = pin.UV + SAMPLE_TEXTURE(DistortionTexture, pin.UV).xy;
    float3 scene = SAMPLE_TEXTURE(Source, uv).rgb;
    float3 bloom = SAMPLE_TEXTURE(BloomTexture, uv).rgb;
    return float4(scene + bloom * Intensity, 1.0);
}

TECHNIQUE(Prefilter, VSFullscreen, PSPrefilter);
TECHNIQUE(Downsample, VSFullscreen, PSDownsample);
TECHNIQUE(Upsample, VSFullscreen, PSUpsample);
TECHNIQUE(Composite, VSFullscreen, PSComposite);
TECHNIQUE(CompositeDistorted, VSFullscreen, PSCompositeDistorted);
