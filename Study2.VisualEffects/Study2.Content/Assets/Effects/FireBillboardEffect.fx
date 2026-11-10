// FireBillboardEffect.fx
// HLSL port of the provided GLSL banded fire shader for MonoGame

#include "Macros.fxh"

DECLARE_TEXTURE(MaskTexture, 0);

cbuffer Parameters : register(b0)
{
    float4x4 World;
    float4x4 ViewProjection;
    float Time;
    float STEPS;
    float3 ColorBase;
    float3 ColorScale;
    float NoiseScaleX;
    float NoiseScaleY;
    float NoiseScaleT;
    float NoiseScale1;
    float NoiseScale2;
};

struct VSInput
{
    float4 Position : POSITION0; // xy in plane
};

struct VSOutput
{
    float4 PositionPS : SV_POSITION;
    float2 UV : TEXCOORD0;
};

VSOutput VSBillboard(VSInput vin)
{
    VSOutput vout;
    float4 worldPos = mul(vin.Position, World);
    vout.PositionPS = mul(worldPos, ViewProjection);
    // Vertex positions are -0.5..0.5; map to 0..1 UV and flip vertically.
    vout.UV = float2(0.5 + vin.Position.x, 0.5 - vin.Position.y);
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
    // float2 i1 = (x0.x > x0.y) ? float2(1.0, 0.0) : float2(0.0, 1.0);
    // Lex-DRL: afaik, step() in GPU is faster than if(), so:
    // step(x, y) = x <= y

    // Optimization hint Dolkar
    //int xLessEqual = step(x0.x, x0.y); // x <= y ?
    //int2 i1 =
    //    int2(1, 0) * (1 - xLessEqual) // x > y
    //    + int2(0, 1) * xLessEqual // x <= y
    //;
    //float4 x12 = x0.xyxy + C.xxzz;
    //x12.xy -= i1;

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

float getNoise(float2 uv, float t)
{
    uv = uv * float2(NoiseScaleX, NoiseScaleY);
    t = t * NoiseScaleT + 40.0; // Avoid weird stripes caused by discontinuities at low t values.
    float noise = snoise(float2(uv.x * NoiseScale1, uv.y * NoiseScale1 + t)) * 0.75;
    noise += snoise(float2(uv.x * NoiseScale2 + t, uv.y * NoiseScale2)) * 0.25;

    noise = noise * 0.25 + 0.75;
    return noise;
}

float getDepth(float n, float cutoff)
{
    float SPACING = 2.0;
    float d = (n - cutoff) / (1.0 - cutoff);
    d = floor(pow(d, SPACING) * STEPS) / STEPS;
    return d;
}

float4 PSFireBillboard(VSOutput pin) : SV_Target
{
    float2 uv = pin.UV; // 0..1
    float noise = getNoise(uv, Time);
    float cutoff = SAMPLE_TEXTURE(MaskTexture, uv).r;

    clip(noise - cutoff);
    float d = getDepth(noise, cutoff);
    float3 hsv = ColorBase + float3(d * ColorScale.x, d * ColorScale.y, d * ColorScale.z);
    float3 col = hsv2rgb(hsv);

    return float4(col, 1.0);
}

TECHNIQUE(FireBillboard, VSBillboard, PSFireBillboard);
