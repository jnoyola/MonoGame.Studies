#include "Macros.fxh"

// Everything the UI draws, in one technique: boxes, shadows, glyphs, icons, images and glass, each an
// instance of one quad (UiBatch.cs). An instance says which it is, so any mix of them draws in order in
// one draw call. Sizes are in pixels.

DECLARE_TEXTURE(Atlas, 0);     // signed distance fields: a page of glyphs or icons per channel
DECLARE_TEXTURE(Backdrop, 1);  // the scene behind the UI, blurred (BackdropBlur.cs)
DECLARE_TEXTURE(Image, 2);     // the texture of the image instances in this draw

float2 InverseViewport;

#define KIND_SHADOW 1
#define KIND_GLYPH 2
#define KIND_IMAGE 3
#define KIND_GLASS 4
#define IS(kind, value) (abs((kind) - (value)) < 0.5)

struct VSInput
{
    float2 Corner : POSITION0;     // 0..1 across the quad
    float4 Rect : TEXCOORD0;       // min, size
    float4 Shape : TEXCOORD1;      // box: corner radii (top left, top right, bottom right, bottom left); glyph, image: UV min and max
    float4 Params : TEXCOORD2;     // kind; border or outline width; and per kind, below
    float4 Clip : TEXCOORD3;       // min, max
    float4 Fill : COLOR0;          // top
    float4 FillEnd : COLOR1;       // bottom
    float4 Edge : COLOR2;          // border or outline
};
// Params.z: box: unused; shadow: blur; glyph: pixels the field spans; image: corner radius; glass: opacity.
// Params.w: box: the part of the full turn shown, clockwise, ending at the top; glyph: atlas channel.

struct VSOutput
{
    float4 Position : SV_Position;
    float4 Local : TEXCOORD0;      // xy: from the quad's centre; zw: its half size
    float4 Shape : TEXCOORD1;
    float4 Params : TEXCOORD2;
    float4 Coordinates : TEXCOORD3; // xy: atlas or image UV; zw: screen UV
    float4 Channel : TEXCOORD4;
    float4 Fill : COLOR0;
    float4 Edge : COLOR1;
};

VSOutput VS(VSInput input)
{
    VSOutput output;
    float kind = input.Params.x;
    // Room for the antialiased edge, or the blur. A glyph's margin is in its field.
    float margin = IS(kind, KIND_GLYPH) ? 0.0 : IS(kind, KIND_SHADOW) ? input.Params.z : 1.0;
    float2 position = input.Rect.xy - margin + input.Corner * (input.Rect.zw + margin * 2.0);
    // Clipping moves the quad's corners; everything below follows from the position, so nothing else changes.
    position = clamp(position, input.Clip.xy, max(input.Clip.xy, input.Clip.zw));

    float2 screen = position * InverseViewport;
    output.Position = float4(screen.x * 2.0 - 1.0, 1.0 - screen.y * 2.0, 0.0, 1.0);
    float2 across = (position - input.Rect.xy) / max(input.Rect.zw, 0.0001);
    output.Local = float4(position - input.Rect.xy - input.Rect.zw * 0.5, input.Rect.zw * 0.5);
    output.Shape = input.Shape;
    output.Params = input.Params;
    output.Coordinates = float4(lerp(input.Shape.xy, input.Shape.zw, across), screen);
    float channel = input.Params.w;
    output.Channel = float4(IS(channel, 0), IS(channel, 1), IS(channel, 2), IS(channel, 3));
    output.Fill = lerp(input.Fill, input.FillEnd, saturate(across.y));
    output.Edge = input.Edge;
    return output;
}

// Distance to a rounded box, negative inside (Inigo Quilez, "2D distance functions").
float RoundedBox(float2 p, float2 halfSize, float radius)
{
    float2 q = abs(p) - halfSize + radius;
    return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - radius;
}

// A colour over another, neither premultiplied by alpha.
float4 Over(float4 top, float4 bottom)
{
    float alpha = top.a + bottom.a * (1.0 - top.a);
    return float4(lerp(bottom.rgb * bottom.a, top.rgb, top.a) / max(alpha, 0.0001), alpha);
}

float4 PS(VSOutput input) : SV_Target0
{
    float4 field = SAMPLE_TEXTURE(Atlas, input.Coordinates.xy);
    float4 image = SAMPLE_TEXTURE(Image, input.Coordinates.xy);
    float3 behind = SAMPLE_TEXTURE(Backdrop, input.Coordinates.zw).rgb;

    float kind = input.Params.x;
    float2 p = input.Local.xy;
    float2 halfSize = input.Local.zw;
    float edgeWidth = input.Params.y;
    float4 color = input.Fill;

    if (IS(kind, KIND_GLYPH))
    {
        // Distance in pixels, positive inside: coverage is the distance across one pixel.
        float inside = (dot(field, input.Channel) - 0.5) * input.Params.z;
        float cover = saturate(inside + 0.5);
        float outer = saturate(inside + edgeWidth + 0.5);
        color = edgeWidth > 0.0 ? lerp(input.Edge, color, cover) : color;
        color.a *= edgeWidth > 0.0 ? outer : cover;
        return float4(color.rgb * color.a, color.a);
    }

    float2 side = float2(p.x < 0.0 ? 0.0 : 1.0, p.y < 0.0 ? 0.0 : 1.0);
    float radius = side.y < 0.5 ? (side.x < 0.5 ? input.Shape.x : input.Shape.y) : (side.x < 0.5 ? input.Shape.w : input.Shape.z);
    radius = IS(kind, KIND_IMAGE) ? input.Params.z : radius;
    radius = min(radius, min(halfSize.x, halfSize.y));

    if (IS(kind, KIND_SHADOW))
    {
        float blur = max(input.Params.z, 0.5);
        float shade = 1.0 - smoothstep(-blur, blur, RoundedBox(p, halfSize, max(radius, min(blur, min(halfSize.x, halfSize.y)))));
        color.a *= shade;
        return float4(color.rgb * color.a, color.a);
    }

    float distance = RoundedBox(p, halfSize, radius);
    float opacity = 1.0;
    if (IS(kind, KIND_IMAGE))
        color *= image;
    if (IS(kind, KIND_GLASS))
    {
        opacity = input.Params.z;
        color = float4(lerp(behind, color.rgb, color.a), 1.0);
    }
    float border = edgeWidth > 0.0 ? saturate(distance + edgeWidth + 0.5) : 0.0;
    color = Over(float4(input.Edge.rgb, input.Edge.a * border), color);

    float cover = saturate(0.5 - distance) * opacity;
    if (input.Params.w < 1.0 && !IS(kind, KIND_IMAGE))
    {
        // The sweep: how far clockwise from the top this pixel is, against where the shown part begins.
        float turn = atan2(-p.x, p.y) / 6.2831853 + 0.5;
        cover *= saturate((turn - (1.0 - input.Params.w)) * 6.2831853 * length(p) + 0.5) * (input.Params.w > 0.0 ? 1.0 : 0.0);
    }
    color.a *= cover;
    // Half a step of noise hides the bands in dark gradients (dithering).
    float noise = frac(52.9829189 * frac(dot(input.Coordinates.zw / InverseViewport, float2(0.06711056, 0.00583715)))) - 0.5;
    return float4(color.rgb * color.a + noise / 255.0 * color.a, color.a);
}

TECHNIQUE(UserInterface, VS, PS);
