// Lens.fx: the last steps, from the scene's light to the screen's colours, and their edges smoothed. When the
// camera is at the water, each pixel asks whether its own spot on the lens is under the surface: a view can be half in and half out.
#include "Common.fxh"
#include "WaterCommon.fxh"

TEXTURE(Scene, Clamp, Linear, None)     // distance in alpha

float4x4 InverseViewProjection;
float4 Lens;            // the view's forward, distance of the near plane
float4 Waterline;       // the surface here relative to the camera, and how it leans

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

float4 PSCopy(LensOutput pin) : SV_Target0
{
    return tex2Dlod(SceneSampler, float4(pin.Screen * float2(0.5, -0.5) + 0.5, 0, 0));
}

float4 ToDepth;         // half the view's width and height a metre ahead, and what turns distance ahead to depth

struct CopyOutput
{
    float4 Color : SV_Target0;
    float Depth : SV_Depth;
};

// With depth again from the distances, set back by more than their coarseness: what is well behind a hill needs no
// shading, and closer calls are for the shader that knows the distance.
CopyOutput PSBegin(LensOutput pin)
{
    CopyOutput copy;
    copy.Color = PSCopy(pin);
    float ahead = copy.Color.a / length(float3(pin.Screen * ToDepth.xy, 1)) * 1.004 + 0.05;
    copy.Depth = saturate(ToDepth.z + ToDepth.w / ahead);
    return copy;
}

// How bright it looks goes along, for smoothing the edges after.
float4 Graded(float3 color)
{
    color = Finish(color);
    return float4(color, dot(color, float3(0.299, 0.587, 0.114)));
}

float4 PSDry(LensOutput pin) : SV_Target0
{
    return Graded(PSCopy(pin).rgb);
}

float4 PSWet(LensOutput pin) : SV_Target0
{
    float2 uv = pin.Screen * float2(0.5, -0.5) + 0.5;
    float4 far = mul(float4(pin.Screen, 1, 1), InverseViewProjection);
    float3 direction = normalize(far.xyz / far.w);
    float3 spot = direction * Lens.w / dot(direction, Lens.xyz);
    float sunk = Waterline.x + dot(spot.xz, Waterline.yz) - spot.y;
    // Small ripples against the glass.
    sunk += (sin(spot.x * 41.0 + Time * 3.1) + sin(spot.z * 37.0 - Time * 2.7)) * 0.0011;
    float wet = smoothstep(-0.0006, 0.0006, sunk);
    float edge = exp(-abs(sunk) / 0.0035);

    // Water moves what is seen through it, and climbs the glass where it ends.
    float2 sway = float2(sin(uv.y * 17.0 + Time * 1.3), sin(uv.x * 13.0 + Time * 1.1)) * 0.0016 * wet;
    float4 scene = tex2Dlod(SceneSampler, float4(saturate(uv + sway + float2(0, (wet - 0.5) * edge * 0.05)), 0, 0));
    float distance = scene.a;
    float3 dry = scene.rgb;

    float3 seen = direction * distance;
    float below = max(Waterline.x - seen.y, 0.0);
    float net = Caustics(seen.xz + Eye.xz, below, 5.5, 0.0) - 0.7;
    float3 color = dry * (1.0 + net * 0.8 * smoothstep(0.05, 0.7, below) * exp(-below * 0.14) * saturate(1.4 - distance * 0.03));
    // Light is lost on its way down to a thing, and again on its way here.
    color *= exp(-(distance + min(below, 40.0) * 0.4) * Extinction * 0.55);

    float3 light = WaterLight(1.0) * exp(-max(Waterline.x, 0.0) * 0.05);
    float3 body = lerp(DeepColor, ShallowColor, saturate(0.42 + direction.y * 0.7)) * light;
    // Shafts: where the waves gather light, all the way down.
    float shafts = 0;
    float reach = min(distance, 16.0);
    for (int i = 0; i < 8; ++i)
    {
        float3 p = direction * reach * (i + 0.5) / 8.0;
        float deep = Waterline.x - p.y;
        shafts += saturate(Caustics(p.xz + Eye.xz, deep, 13.0, 2.0) - 0.8) * exp(-max(deep, 0.0) * 0.12);
    }
    float toward = 0.35 + 0.65 * pow(saturate(dot(direction, SunDirection) * 0.5 + 0.5), 3.0);
    body += ShallowColor * SunColor * shafts / 8.0 * toward * 0.5 * saturate(reach / 6.0);
    float amount = 1.0 - exp(-distance * 0.4 / WaterStyle.x);
    color += body * amount;

    color = lerp(dry, color, wet);
    // The skin of the water where it meets the glass: dark above, bright along the line.
    color = lerp(color, body * 0.55, edge * 0.7);
    color += body * 1.3 * exp(-abs(sunk - 0.0012) / 0.0007) * 0.6;
    return Graded(color);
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
TECHNIQUE(Begin, VSLens, PSBegin)
TECHNIQUE(Dry, VSLens, PSDry)
TECHNIQUE(Wet, VSLens, PSWet)
