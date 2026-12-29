// Lens.fx: the last steps, from the scene's light to the screen's colours, and their edges smoothed.
#include "Common.fxh"

TEXTURE(Scene, Clamp, Linear, None)

struct LensOutput
{
    float4 Position : SV_Position;
    float2 Screen : TEXCOORD0;
};

LensOutput VSLens(float4 position : POSITION0)
{
    LensOutput vout;
    vout.Position = float4(position.xy, 0, 1);
    vout.Screen = position.xy;
    return vout;
}

// How bright it looks goes along, for smoothing the edges after.
float4 Graded(float3 color)
{
    color = Finish(color);
    return float4(color, dot(color, float3(0.299, 0.587, 0.114)));
}

float4 PSGrade(LensOutput pin) : SV_Target0
{
    return Graded(tex2Dlod(SceneSampler, float4(pin.Screen * float2(0.5, -0.5) + 0.5, 0, 0)).rgb);
}

float2 Pixel;           // one over the screen's size

float Bright(float2 uv) { return tex2Dlod(SceneSampler, float4(uv, 0, 0)).a; }

// Lottes's FXAA (3.11, quality): finds the edge a pixel is on, follows it both ways to its ends, and blends
// across it by how far along the pixel is.
float4 PSSmooth(LensOutput pin) : SV_Target0
{
    float2 uv = pin.Screen * float2(0.5, -0.5) + 0.5;
    float4 here = tex2Dlod(SceneSampler, float4(uv, 0, 0));
    float m = here.a;
    float n = Bright(uv + Pixel * float2(0, -1)), s = Bright(uv + Pixel * float2(0, 1));
    float w = Bright(uv + Pixel * float2(-1, 0)), e = Bright(uv + Pixel * float2(1, 0));
    float brightest = max(m, max(max(n, s), max(w, e)));
    float range = brightest - min(m, min(min(n, s), min(w, e)));
    [branch] if (range < max(0.04, brightest * 0.11))
        return float4(here.rgb, 1);

    float nw = Bright(uv - Pixel), se = Bright(uv + Pixel);
    float ne = Bright(uv + Pixel * float2(1, -1)), sw = Bright(uv + Pixel * float2(-1, 1));
    float level = abs(nw - 2.0 * n + ne) + 2.0 * abs(w - 2.0 * m + e) + abs(sw - 2.0 * s + se);
    float upright = abs(nw - 2.0 * w + sw) + 2.0 * abs(n - 2.0 * m + s) + abs(ne - 2.0 * e + se);
    bool across = level >= upright;     // the edge runs left to right
    float a = across ? n : w, b = across ? s : e;
    float2 step1 = across ? float2(0, Pixel.y) : float2(Pixel.x, 0);
    float steepA = abs(a - m), steepB = abs(b - m);
    float2 toward = steepA >= steepB ? -step1 : step1;
    float edge = 0.5 * (m + (steepA >= steepB ? a : b));
    float enough = max(steepA, steepB) * 0.25;

    float2 along = across ? float2(Pixel.x, 0) : float2(0, Pixel.y);
    float2 from = uv + toward * 0.5;
    float back = 0.0, ahead = 0.0, endBack = 0.0, endAhead = 0.0;
    bool doneBack = false, doneAhead = false;
    float stride = 1.0;
    for (int i = 0; i < 9; ++i)
    {
        if (!doneBack)
        {
            back += stride;
            endBack = Bright(from - along * back) - edge;
            doneBack = abs(endBack) >= enough;
        }
        if (!doneAhead)
        {
            ahead += stride;
            endAhead = Bright(from + along * ahead) - edge;
            doneAhead = abs(endAhead) >= enough;
        }
        stride = i < 4 ? 1.0 : i < 7 ? 2.0 : 4.0;
    }
    bool nearBack = back < ahead;
    // Only on the side of the step that the edge gives way to.
    bool right = ((nearBack ? endBack : endAhead) < 0.0) != (m < edge);
    float share = right ? 0.5 - min(back, ahead) / (back + ahead) : 0.0;
    // Specks smaller than a pixel are softened too.
    float soft = saturate(abs((2.0 * (n + s + w + e) + nw + ne + sw + se) / 12.0 - m) / range);
    soft = soft * soft * (3.0 - 2.0 * soft);
    return float4(tex2Dlod(SceneSampler, float4(uv + toward * max(share, soft * soft * 0.6), 0, 0)).rgb, 1);
}

TECHNIQUE(Smooth, VSLens, PSSmooth)
TECHNIQUE(Grade, VSLens, PSGrade)
