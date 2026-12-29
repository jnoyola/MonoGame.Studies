// PostProcess.fx: resolves the HDR scene (see Rendering/PostProcess.cs; from Study 2).
//
// HDR bloom as in Unity URP / Unreal / Call of Duty: Advanced Warfare (Jorge Jimenez, "Next
// Generation Post Processing in Call of Duty: Advanced Warfare", SIGGRAPH 2014): threshold the HDR
// scene, build a mip chain with a 13-tap downsample, then walk back up with a 9-tap tent upsample,
// adding each level, and add the result to the scene.
//
// Only light above Threshold blooms. The scene is otherwise authored in 0..1, so bloom is opt-in:
// sparks, trails, visors and embers, whose colours pass 1, are what glow.

#include "Macros.fxh"

DECLARE_TEXTURE(Source, 0);
DECLARE_TEXTURE(BloomTexture, 1);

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

// The last word on the picture, in one pass: bloom, the punch of an impact (the image pushed out from its
// centre, colours splitting), the grey of slow motion and the red edge of being hurt.
float Punch;
float Grey;
float4 Edge;        // rgb, amount
float4 PSComposite(VSOutput pin) : SV_Target0
{
    float2 centred = pin.UV - 0.5;
    float2 push = centred * dot(centred, centred) * Punch;
    float3 scene;
    scene.r = SAMPLE_TEXTURE(Source, pin.UV - push * 1.5).r;
    scene.g = SAMPLE_TEXTURE(Source, pin.UV - push).g;
    scene.b = SAMPLE_TEXTURE(Source, pin.UV - push * 0.5).b;
    float3 color = scene + SAMPLE_TEXTURE(BloomTexture, pin.UV - push).rgb * Intensity;
    // A soft shoulder: bright colours roll off to white instead of clipping flat.
    color = 1 - exp(-color * 1.35);
    color = lerp(color, dot(color, float3(0.25, 0.6, 0.15)) * float3(0.86, 0.95, 1.1), Grey);
    float rim = saturate(dot(centred, centred) * 2.6 - 0.32);
    color *= 1 - rim * 0.45;
    color = lerp(color, Edge.rgb, rim * Edge.a);
    return float4(color, 1.0);
}

// Fast approximate antialiasing (Timothy Lottes, FXAA, 2009; the short form of his console version):
// find how brightness changes across the pixel, and blur a little along the edge, not across it. Runs on
// the finished picture, as edges are judged by eye.
float Luma(float3 c) { return dot(c, float3(0.299, 0.587, 0.114)); }

float4 PSAntialias(VSOutput pin) : SV_Target0
{
    float2 t = TexelSize;
    float3 middle = Tap(pin.UV);
    float nw = Luma(Tap(pin.UV + t * float2(-1, -1)));
    float ne = Luma(Tap(pin.UV + t * float2( 1, -1)));
    float sw = Luma(Tap(pin.UV + t * float2(-1,  1)));
    float se = Luma(Tap(pin.UV + t * float2( 1,  1)));
    float m = Luma(middle);
    float least = min(m, min(min(nw, ne), min(sw, se)));
    float most = max(m, max(max(nw, ne), max(sw, se)));

    float2 along = float2((sw + se) - (nw + ne), (nw + sw) - (ne + se));
    float reduce = max((nw + ne + sw + se) * 0.03125, 1.0 / 128.0);
    float scale = 1.0 / (min(abs(along.x), abs(along.y)) + reduce);
    along = clamp(along * scale, -8.0, 8.0) * t;

    float3 near = 0.5 * (Tap(pin.UV - along / 6.0) + Tap(pin.UV + along / 6.0));
    float3 wide = near * 0.5 + 0.25 * (Tap(pin.UV - along * 0.5) + Tap(pin.UV + along * 0.5));
    // The wide blur reached past the edge into something else: keep the narrow one.
    float w = Luma(wide);
    float3 color = (w < least || w > most) ? near : wide;
    return float4(color, 1.0);
}

TECHNIQUE(Prefilter, VSFullscreen, PSPrefilter);
TECHNIQUE(Downsample, VSFullscreen, PSDownsample);
TECHNIQUE(Upsample, VSFullscreen, PSUpsample);
TECHNIQUE(Composite, VSFullscreen, PSComposite);
TECHNIQUE(Antialias, VSFullscreen, PSAntialias);
