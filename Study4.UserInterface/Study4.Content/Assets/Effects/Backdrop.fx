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

float4 Copy(VSOutput input) : SV_Target0 { return SAMPLE_TEXTURE(Source, input.UV); }

float Luma(float2 uv) { return dot(SAMPLE_TEXTURE(Source, uv).rgb, float3(0.299, 0.587, 0.114)); }

// The scene on its way to the screen, with its edges smoothed: the short form of FXAA (Timothy Lottes,
// NVIDIA, 2009). It blurs along an edge, found from the brightness of the corners around the pixel. The UI
// is drawn over the result, so its text is never touched.
float4 Smooth(VSOutput input) : SV_Target0
{
    float2 h = HalfTexel;
    float4 middle = SAMPLE_TEXTURE(Source, input.UV);
    float m = dot(middle.rgb, float3(0.299, 0.587, 0.114));
    float nw = Luma(input.UV - h);
    float ne = Luma(input.UV + float2(h.x, -h.y));
    float sw = Luma(input.UV + float2(-h.x, h.y));
    float se = Luma(input.UV + h);
    float lowest = min(m, min(min(nw, ne), min(sw, se)));
    float highest = max(m, max(max(nw, ne), max(sw, se)));

    float2 along = float2(sw + se - nw - ne, nw + sw - ne - se);
    float reduce = max((nw + ne + sw + se) * 0.03125, 0.0078125);
    along = clamp(along / (min(abs(along.x), abs(along.y)) + reduce), -8.0, 8.0) * h * 2.0;

    float4 close = 0.5 * (SAMPLE_TEXTURE(Source, input.UV - along / 6.0) + SAMPLE_TEXTURE(Source, input.UV + along / 6.0));
    float4 wide = close * 0.5 + 0.25 * (SAMPLE_TEXTURE(Source, input.UV - along * 0.5) + SAMPLE_TEXTURE(Source, input.UV + along * 0.5));
    // Reached past the edge into something else: keep to the nearer samples.
    float l = dot(wide.rgb, float3(0.299, 0.587, 0.114));
    float4 soft = l < lowest || l > highest ? close : wide;
    return highest - lowest < max(0.03, highest * 0.1) ? middle : soft;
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
TECHNIQUE(Smooth, VS, Smooth);
TECHNIQUE(Down, VS, Down);
TECHNIQUE(Up, VS, Up);
