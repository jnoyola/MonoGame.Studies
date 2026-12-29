// Vfx.fx: every translucent effect, in one draw. Shapes are worked out in the pixel shader, so there are
// no textures and nothing to sort by material. Colours are HDR and premultiplied: alpha 0 adds light,
// alpha 1 covers what is behind.

#include "Macros.fxh"

float4x4 ViewProjection;

struct VSInput
{
    float4 Position : POSITION0;
    float4 Color : COLOR0;
    float4 Shape : TEXCOORD0;   // u, v (-1 to 1), kind, a number for the kind
};

struct VSOutput
{
    float4 PositionPS : SV_Position;
    float4 Color : TEXCOORD0;
    float4 Shape : TEXCOORD1;
};

VSOutput VSVfx(VSInput vin)
{
    VSOutput vout;
    vout.PositionPS = mul(vin.Position, ViewProjection);
    vout.Color = vin.Color;
    vout.Shape = vin.Shape;
    return vout;
}

float4 PSVfx(VSOutput pin) : SV_Target0
{
    float2 p = pin.Shape.xy;
    float kind = pin.Shape.z;
    float number = pin.Shape.w;
    float r = length(p);

    float disc = saturate(1 - r);
    disc *= disc;
    // A spark: a bright line, tapering to its ends.
    float streak = saturate(1 - abs(p.y)) * saturate(1 - abs(p.x));
    // An expanding wave: a thin bright front with a soft wake inside it. The number is its thickness.
    float front = saturate(1 - abs(r - (1 - number)) / number);
    float ring = front * front + saturate(r - 0.3) * step(r, 1 - number) * 0.25;
    // A glint: four long points.
    float star = saturate(1 - r) * saturate(0.06 / (abs(p.x * p.y) * 12 + 0.02) * 0.6);
    // A blade's trail: hard at the edge, trailing off behind and toward the hilt.
    float trail = saturate(p.y) * saturate(p.y) * saturate(p.x) + smoothstep(0.86, 0.98, p.y) * p.x * 1.5;

    float shape = kind < 0.5 ? disc : kind < 1.5 ? streak : kind < 2.5 ? ring : kind < 3.5 ? star : trail;
    return pin.Color * shape;
}

TECHNIQUE(Vfx, VSVfx, PSVfx);
