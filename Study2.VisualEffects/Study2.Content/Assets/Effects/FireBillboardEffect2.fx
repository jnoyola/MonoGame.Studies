// FireBillboardEffect2.fx
// Banded billboard flame (HLSL port of a GLSL banded fire shader), driven by a packed RGB mask.
// Used by the campfire and the projectile spells. The original grayscale-mask technique
// (FireBillboardEffect.fx) is archived in git under the tag archive/grayscale-flame-shader.
// Instanced (Study2.Game/Effects/FireEffect2.cs): each flame's transform and settings are a per-instance
// vertex, handed to the pixel shader through interpolators (constant over the quad), so every flame with
// one mask is one draw.

#include "Macros.fxh"

DECLARE_TEXTURE(MaskTexture, 0);

float4x4 ViewProjection;

struct VSInput
{
    float4 Position : POSITION0;   // xy in plane, -0.5..0.5
    // Per instance (FlameInstance): the world transform's columns 0..2, then the settings.
    float4 World0 : TEXCOORD1;
    float4 World1 : TEXCOORD2;
    float4 World2 : TEXCOORD3;
    float4 TimeStepsNoiseXY : TEXCOORD4;   // Time, STEPS, NoiseScaleX, NoiseScaleY
    float4 ColorBaseNoiseT : TEXCOORD5;    // ColorBase, NoiseScaleT
    float4 ColorScaleNoise1 : TEXCOORD6;   // ColorScale, NoiseScale1
    float4 Warp : TEXCOORD7;               // WarpStrength, WarpScale, WarpSpeed
    float4 Noise2HeatWarp : TEXCOORD8;     // NoiseScale2, HeatTurbulence, HeatMix, WarpRadial
    float4 Swirl : TEXCOORD9;              // WarpSwirl, unused
};

// The settings, per flame (the meanings are those the per-flame uniforms had):
//   Time, STEPS          the flame's clock and colour band count
//   ColorBase/Scale      the HSV ramp
//   NoiseScaleX/Y/T/1/2  the clip noise's stretch, speed and octave scales
//   WarpStrength         mask-lookup displacement per axis, in uv units. (0,0) = no warp
//   WarpScale            spatial frequency of the warp field (1 = same stretch as the main noise)
//   WarpSpeed            how fast the warp field flows (multiplied by Time)
//   HeatTurbulence       how much noise-depth adds heat on top of the mask's G. Campfire 1.0, fireball 0.4
//   HeatMix              ALTERNATIVE heat model: 0 = depth model (default), 1 = raw-noise model
//   WarpRadial           ALTERNATIVE warp: radial ripple about the card centre (uv 0.5,0.5). 0 = off
//   WarpSwirl            ALTERNATIVE warp: swirl (differential rotation) about the centre. 0 = off
struct VSOutput
{
    float4 PositionPS : SV_POSITION;
    float4 UVTimeSteps : TEXCOORD0;        // uv, Time, STEPS
    float4 ColorBaseNoiseT : TEXCOORD1;
    float4 ColorScaleNoise1 : TEXCOORD2;
    float4 Warp : TEXCOORD3;
    float4 NoiseXY2Heat : TEXCOORD4;       // NoiseScaleX, NoiseScaleY, NoiseScale2, HeatTurbulence
    float4 HeatMixRadialSwirl : TEXCOORD5; // HeatMix, WarpRadial, WarpSwirl, unused
};

VSOutput VSBillboard(VSInput vin)
{
    VSOutput vout;
    float4 p = float4(vin.Position.xyz, 1.0);
    float4 worldPos = float4(dot(p, vin.World0), dot(p, vin.World1), dot(p, vin.World2), 1.0);
    vout.PositionPS = mul(worldPos, ViewProjection);
    // Vertex positions are -0.5..0.5; map to 0..1 UV and flip vertically.
    vout.UVTimeSteps = float4(0.5 + vin.Position.x, 0.5 - vin.Position.y, vin.TimeStepsNoiseXY.xy);
    vout.ColorBaseNoiseT = vin.ColorBaseNoiseT;
    vout.ColorScaleNoise1 = vin.ColorScaleNoise1;
    vout.Warp = vin.Warp;
    vout.NoiseXY2Heat = float4(vin.TimeStepsNoiseXY.zw, vin.Noise2HeatWarp.xy);
    vout.HeatMixRadialSwirl = float4(vin.Noise2HeatWarp.zw, vin.Swirl.x, 0.0);
    return vout;
}

// ----------------- stable value noise port -----------------
#define NOISE_SIMPLEX_1_DIV_289 0.00346020761245674740484429065744f

float mod289(float x)
{
    return x - floor(x * NOISE_SIMPLEX_1_DIV_289) * 289.0;
}

float2 mod289(float2 x)
{
    return x - floor(x * NOISE_SIMPLEX_1_DIV_289) * 289.0;
}

float3 mod289(float3 x)
{
    return x - floor(x * NOISE_SIMPLEX_1_DIV_289) * 289.0;
}

float4 mod289(float4 x)
{
    return x - floor(x * NOISE_SIMPLEX_1_DIV_289) * 289.0;
}


float permute(float x)
{
    return mod289(
        x*x*34.0 + x
    );
}

float2 permute(float2 x)
{
    return mod289(
        x*x*34.0 + x
    );
}

float3 permute(float3 x)
{
    return mod289(
        x*x*34.0 + x
    );
}

float4 permute(float4 x)
{
    return mod289(
        x*x*34.0 + x
    );
}


// ----------------------------------- 2D -------------------------------------

float snoise(float2 v)
{
    const float4 C = float4(
        0.211324865405187, // (3.0-sqrt(3.0))/6.0
        0.366025403784439, // 0.5*(sqrt(3.0)-1.0)
     -0.577350269189626, // -1.0 + 2.0 * C.x
        0.024390243902439  // 1.0 / 41.0
    );
  
// First corner
    float2 i = floor( v + dot(v, C.yy) );
    float2 x0 = v - i + dot(i, C.xx);
  
// Other corners

    float4 x12 = x0.xyxy + C.xxzz;
    int2 i1 = (x0.x > x0.y) ? float2(1.0, 0.0) : float2(0.0, 1.0);
    x12.xy -= i1;
  
// Permutations
    i = mod289(i); // Avoid truncation effects in permutation
    float3 p = permute(
        permute(
                i.y + float3(0.0, i1.y, 1.0 )
        ) + i.x + float3(0.0, i1.x, 1.0 )
    );
  
    float3 m = max(
        0.5 - float3(
            dot(x0, x0),
            dot(x12.xy, x12.xy),
            dot(x12.zw, x12.zw)
        ),
        0.0
    );
    m = m*m ;
    m = m*m ;
  
// Gradients: 41 points uniformly over a line, mapped onto a diamond.
// The ring size 17*17 = 289 is close to a multiple of 41 (41*7 = 287)
  
    float3 x = 2.0 * frac(p * C.www) - 1.0;
    float3 h = abs(x) - 0.5;
    float3 ox = floor(x + 0.5);
    float3 a0 = x - ox;

// Normalise gradients implicitly by scaling m
// Approximation of: m *= inversesqrt( a0*a0 + h*h );
    m *= 1.79284291400159 - 0.85373472095314 * ( a0*a0 + h*h );

// Compute final noise value at P
    float3 g;
    g.x = a0.x * x0.x + h.x * x0.y;
    g.yz = a0.yz * x12.xz + h.yz * x12.yw;
    return 130.0 * dot(m, g);
}

// ----------------- utility functions -----------------
float3 hsv2rgb(float3 c)
{
    float4 K = float4(1.0, 2.0/3.0, 1.0/3.0, 3.0);
    float3 p = abs(frac(c.xxx + K.xyz) * 6.0 - K.www);
    return c.z * lerp(K.xxx, clamp(p - K.xxx, 0.0, 1.0), c.y);
}

float getNoise(float2 uv, float t, float2 NoiseScaleXY, float NoiseScaleT, float NoiseScale1, float NoiseScale2)
{
    uv = uv * NoiseScaleXY;
    t = t * NoiseScaleT + 40.0; // Avoid weird stripes caused by discontinuities at low t values.
    float noise = snoise(float2(uv.x * NoiseScale1, uv.y * NoiseScale1 + t)) * 0.75;
    noise += snoise(float2(uv.x * NoiseScale2 + t, uv.y * NoiseScale2)) * 0.25;

    noise = noise * 0.25 + 0.75;
    return noise;
}

// ============================== mask-driven heat map ==============================
// MaskTexture: RGB, linear, uncompressed (no DXT, no mipmaps, no premultiply), LinearClamp.
// In every channel black = "nothing / neutral", so an empty background is black.
//
//   R  Solidity    How likely flame is to exist here. 1 = always, 0 = never.
//                  The noise eats the soft (gray) parts, so a wide gradient gives a
//                  ragged, flickering edge and a hard edge gives a stable silhouette.
//   G  Heat        Baseline heat, independent of noise. 0 = coolest band, 1 = hottest.
//   B  Looseness   How much the warp may move this part of the mask. 0 = pinned, 1 = free.
//                  Paint 0 over the head and ramp up SMOOTHLY, over a long distance, behind it:
//                  a short ramp kinks the body, a hard step tears it.
//
// heat = G + HeatTurbulence * X, where X = depth^2 and depth = how far the noise sits above the
// clip level (0..1). Your original campfire is R = 1 - originalMask, G = 0, B = 0.
//
// ---- CHOSEN DEFAULTS ------------------------------------------------------------------------
//  * Heat model: depth model (HeatMix = 0). The rim stays cool automatically.
//  * Warp: axis-aligned float2 noise warp (WarpStrength). Proven on the fireball.
//  * Colour: the HSV ramp ColorBase + band/STEPS * ColorScale.
//
// ---- ALTERNATIVES (all implemented, all off by default) -------------------------------------
//  * HeatMix 0..1      blends X toward raw noise (saturate(2*noise-1)). Gives a hot fringe, which
//                      suits energy edges. Cancelling its edge bias by hand needs signed G, so
//                      only use it where you want the hot edge.
//  * WarpRadial        radial ripple about the card centre: rings, shockwaves, pulses.
//  * WarpSwirl         swirl about the centre: runes turning against each other, vortices.
//                      Radial/swirl use WarpScale too (try 1.0 for a 2x2 ring card) and add to
//                      the float2 warp. Prototyped at (0.012, 0.03); amplitudes need live tuning.
//  * Not implemented:  a palette texture instead of the HSV ramp (needed for non-monotone palettes
//                      such as indigo -> violet -> cyan -> white); a painted per-pixel direction
//                      field (needs a second texture); an expanding-ring progress offset.
//
// ---- PER-EFFECT SETTINGS --------------------------------------------------------------------
//   fireball:  mask fireball_mask.png, quad Scale 2.0 x 4.0, HeatTurbulence 0.4, WarpStrength (0.15, 0),
//              WarpScale 0.35, WarpSpeed 0.3
//   campfire:  mask campfire_mask.png, HeatTurbulence 1.0, everything else 0 (reproduces the
//              original grayscale technique; verified identical except float-rounding pixels at band edges)
// Unset parameters read as 0, so with nothing set there is no warp and no turbulence.
float4 PSFireBillboardHeat(VSOutput pin) : SV_Target
{
    float2 uv = pin.UVTimeSteps.xy;
    float Time = pin.UVTimeSteps.z;
    float STEPS = pin.UVTimeSteps.w;
    float3 ColorBase = pin.ColorBaseNoiseT.xyz;
    float NoiseScaleT = pin.ColorBaseNoiseT.w;
    float3 ColorScale = pin.ColorScaleNoise1.xyz;
    float NoiseScale1 = pin.ColorScaleNoise1.w;
    float2 WarpStrength = pin.Warp.xy;
    float WarpScale = pin.Warp.z;
    float WarpSpeed = pin.Warp.w;
    float NoiseScaleX = pin.NoiseXY2Heat.x;
    float NoiseScaleY = pin.NoiseXY2Heat.y;
    float NoiseScale2 = pin.NoiseXY2Heat.z;
    float HeatTurbulence = pin.NoiseXY2Heat.w;
    float HeatMix = pin.HeatMixRadialSwirl.x;
    float WarpRadial = pin.HeatMixRadialSwirl.y;
    float WarpSwirl = pin.HeatMixRadialSwirl.z;

    float looseness = SAMPLE_TEXTURE(MaskTexture, uv).b;

    float tt = Time * WarpSpeed + 40.0;
    float2 disp = float2(0.0, 0.0);

    [branch] if (any(WarpStrength))
    {
        float2 p = uv * float2(NoiseScaleX, NoiseScaleY) * WarpScale;
        disp += WarpStrength * clamp(float2(snoise(p + float2(0.0, tt)),
                                            snoise(p + float2(17.3, tt * 1.1 + 5.1))), -1.0, 1.0);
    }
    [branch] if (WarpRadial != 0.0 || WarpSwirl != 0.0)
    {
        float2 d = uv - 0.5;
        float r = max(length(d), 1e-4);
        float2 rh = d / r;
        float2 th = float2(-rh.y, rh.x);
        float nr = clamp(snoise(rh * 2.0 * WarpScale + float2(0.0, tt)), -1.0, 1.0);   // varies with angle
        float nt = clamp(snoise(float2(r * 2.5 * WarpScale, tt + 9.0)), -1.0, 1.0);    // varies with radius
        disp += WarpRadial * nr * rh + WarpSwirl * nt * th;
    }

    float3 m = SAMPLE_TEXTURE(MaskTexture, uv + looseness * disp).rgb;   // clip noise below stays at the unwarped uv

    float cutoff = 1.0 - m.r;
    float noise = getNoise(uv, Time, float2(NoiseScaleX, NoiseScaleY), NoiseScaleT, NoiseScale1, NoiseScale2);
    clip(noise - cutoff);

    float depth = saturate((noise - cutoff) / max(1.0 - cutoff, 1e-4));
    float x = lerp(depth * depth, saturate(2.0 * noise - 1.0), HeatMix);
    float heat = (m.g + HeatTurbulence * x) * STEPS;
    float band = clamp(floor(heat), 0.0, STEPS);

    float3 hsv = ColorBase + (band / STEPS) * ColorScale;
    return float4(saturate(hsv2rgb(hsv)), 1.0);
}

TECHNIQUE(FireBillboardHeat, VSBillboard, PSFireBillboardHeat);
