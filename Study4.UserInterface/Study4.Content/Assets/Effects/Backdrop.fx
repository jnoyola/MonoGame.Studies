#include "Macros.fxh"

// The blur behind glass panels: a dual-filter blur (Marius Bjorge, "Bandwidth-Efficient Rendering",
// SIGGRAPH 2015). Each pass halves the image and then doubles it back, with a few filtered taps each.

DECLARE_TEXTURE(Source, 0);

float2 HalfTexel;   // half a texel of the source

struct VSOutput
{
    float4 Position : SV_Position;
    float2 UV : TEXCOORD0;
};

VSOutput VS(float4 position : POSITION0, float2 uv : TEXCOORD0)
{
    VSOutput output;
    output.Position = position;
    output.UV = uv;
    return output;
}

float4 Copy(VSOutput input) : SV_Target0
{
    return SAMPLE_TEXTURE(Source, input.UV);
}

float4 Down(VSOutput input) : SV_Target0
{
    float2 h = HalfTexel;
    float4 sum = SAMPLE_TEXTURE(Source, input.UV) * 4.0;
    sum += SAMPLE_TEXTURE(Source, input.UV - h);
    sum += SAMPLE_TEXTURE(Source, input.UV + h);
    sum += SAMPLE_TEXTURE(Source, input.UV + float2(h.x, -h.y));
    sum += SAMPLE_TEXTURE(Source, input.UV - float2(h.x, -h.y));
    return sum / 8.0;
}

float4 Up(VSOutput input) : SV_Target0
{
    float2 h = HalfTexel;
    float4 sum = SAMPLE_TEXTURE(Source, input.UV + float2(-h.x * 2.0, 0.0));
    sum += SAMPLE_TEXTURE(Source, input.UV + float2(-h.x, h.y)) * 2.0;
    sum += SAMPLE_TEXTURE(Source, input.UV + float2(0.0, h.y * 2.0));
    sum += SAMPLE_TEXTURE(Source, input.UV + float2(h.x, h.y)) * 2.0;
    sum += SAMPLE_TEXTURE(Source, input.UV + float2(h.x * 2.0, 0.0));
    sum += SAMPLE_TEXTURE(Source, input.UV + float2(h.x, -h.y)) * 2.0;
    sum += SAMPLE_TEXTURE(Source, input.UV + float2(0.0, -h.y * 2.0));
    sum += SAMPLE_TEXTURE(Source, input.UV + float2(-h.x, -h.y)) * 2.0;
    return sum / 12.0;
}

TECHNIQUE(Copy, VS, Copy);
TECHNIQUE(Down, VS, Down);
TECHNIQUE(Up, VS, Up);
