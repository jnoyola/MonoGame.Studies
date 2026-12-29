#include "Macros.fxh"

// Everything the UI draws, in one technique: boxes, shadows, glyphs, icons, images and glass, each an
// instance of one quad (UiBatch.cs). An instance says which it is, so any mix of them draws in order in
// one draw call. Sizes are in pixels.

DECLARE_TEXTURE(Atlas, 0);     // signed distance fields: a page of glyphs or icons per channel
DECLARE_TEXTURE(Backdrop, 1);  // the scene behind the UI, blurred (BackdropBlur.cs)
DECLARE_TEXTURE(Image, 2);     // the texture of the image instances in this draw

DECLARE_TEXTURE(MaterialsA, 3); // greyscale tiles, one to a channel (MaterialPacker.cs)
DECLARE_TEXTURE(MaterialsB, 4);

float2 InverseViewport;
float Time;                    // seconds, for materials that flow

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
    float4 Surface : COLOR3;       // box: material + 16 if it flows + 32 * corner shape; strength; glass: opacity; raggedness * 4
    float4 Relief : COLOR4;        // box: burn; bevel; inner line's inset * 4; where in the tile. Glyph, image: turn in xy
};
// Params.z: box, glass: the side of the material's tile; shadow: blur; glyph: pixels the field spans; image: corner radius.
// Params.w: box: the part of the full turn shown, clockwise, ending at the top; glyph: atlas channel.

struct VSOutput
{
    float4 Position : SV_Position;
    float4 Local : TEXCOORD0;      // xy: from the quad's centre; zw: its half size
    float4 Shape : TEXCOORD1;
    float4 Params : TEXCOORD2;
    float4 Coordinates : TEXCOORD3; // xy: atlas or image UV; zw: screen UV
    float4 Channel : TEXCOORD4;     // glyph: the atlas channel; box: the corner shape; glass's opacity
    float4 Surface : TEXCOORD5;     // xy: material UV; z: strength; w: raggedness
    float4 Relief : TEXCOORD6;      // material; burn; bevel; inner line's inset
    float4 Fill : COLOR0;
    float4 Edge : COLOR1;
};

VSOutput VS(VSInput input)
{
    VSOutput output;
    float kind = input.Params.x;
    // Room for the antialiased edge, or the blur. A glyph's margin is in its field.
    float margin = IS(kind, KIND_GLYPH) ? 0.0 : IS(kind, KIND_SHADOW) ? input.Params.z : 1.0;
    // A turned glyph's corners reach further out than its square. The quad stays upright, so that it can be
    // clipped, and the turn is made in what it samples.
    bool turns = IS(kind, KIND_GLYPH) || IS(kind, KIND_IMAGE);
    float turn = turns ? (input.Relief.x * 255.0 * 256.0 + input.Relief.y * 255.0) / 65536.0 * 6.2831853 : 0.0;
    margin += turn > 0.0 && IS(kind, KIND_GLYPH) ? input.Rect.z * 0.2072 : 0.0;
    float2 position = input.Rect.xy - margin + input.Corner * (input.Rect.zw + margin * 2.0);
    // Clipping moves the quad's corners; everything below follows from the position, so nothing else changes.
    position = clamp(position, input.Clip.xy, max(input.Clip.xy, input.Clip.zw));

    float2 screen = position * InverseViewport;
    output.Position = float4(screen.x * 2.0 - 1.0, 1.0 - screen.y * 2.0, 0.0, 1.0);
    float2 local = position - input.Rect.xy - input.Rect.zw * 0.5;
    float2 turned = turn > 0.0 ? float2(local.x * cos(turn) + local.y * sin(turn), local.y * cos(turn) - local.x * sin(turn)) : local;
    float2 across = turned / max(input.Rect.zw, 0.0001) + 0.5;
    output.Local = float4(IS(kind, KIND_GLYPH) ? turned : local, input.Rect.zw * 0.5);
    output.Shape = input.Shape;
    output.Params = input.Params;
    output.Coordinates = float4(lerp(input.Shape.xy, input.Shape.zw, across), screen);
    float channel = input.Params.w;
    output.Channel = float4(IS(channel, 0), IS(channel, 1), IS(channel, 2), IS(channel, 3));
    output.Fill = lerp(input.Fill, input.FillEnd, saturate(across.y));
    output.Edge = input.Edge;

    float packed = floor(input.Surface.x * 255.0 + 0.5);
    float shape = floor(packed / 32.0);
    packed -= shape * 32.0;
    float flows = floor(packed / 16.0);
    if (!turns)
        output.Channel = float4(shape, input.Surface.z, 0.0, 0.0);
    // Each element starts somewhere else in the tile, so a row of them doesn't repeat one scratch.
    float seed = input.Relief.w * 255.0;
    output.Surface.xy = (position - input.Rect.xy) / max(input.Params.z, 1.0) + frac(seed * float2(0.6180340, 0.7548777))
        + flows * Time * float2(-0.035, 0.014);
    output.Surface.zw = float2(turns ? 0.0 : input.Surface.y, input.Surface.w * 63.75);
    output.Relief = float4(packed - flows * 16.0, input.Relief.x, input.Relief.y, input.Relief.z * 63.75);
    return output;
}

// Distance to a rounded box, negative inside (Inigo Quilez, "2D distance functions").
float RoundedBox(float2 p, float2 halfSize, float radius)
{
    float2 q = abs(p) - halfSize + radius;
    return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - radius;
}

// The same with other corners: 1 cut straight across, 2 scooped out.
float Outline(float2 p, float2 halfSize, float radius, float shape)
{
    float2 q = abs(p) - halfSize;
    float square = max(q.x, q.y);
    float corner = shape < 1.5 ? (q.x + q.y + radius) * 0.7071068 : radius - length(q);
    return shape < 0.5 ? RoundedBox(p, halfSize, radius) : max(square, corner);
}

// Which way out of the box is, for the light on its edge.
float2 Outward(float2 p, float2 halfSize, float radius)
{
    float2 q = abs(p) - halfSize + radius;
    float2 n = min(q.x, q.y) > 0.0 ? normalize(q) : q.x > q.y ? float2(1.0, 0.0) : float2(0.0, 1.0);
    return n * sign(p);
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

    float4 tileA = SAMPLE_TEXTURE(MaterialsA, input.Surface.xy);
    float4 tileB = SAMPLE_TEXTURE(MaterialsB, input.Surface.xy);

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
        // Outside its square, where a turned glyph's quad reaches, the atlas holds other glyphs.
        color.a *= step(abs(p.x), halfSize.x + 0.01) * step(abs(p.y), halfSize.y + 0.01);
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

    float material = input.Relief.x;
    float grain = dot(tileA, float4(IS(material, 1), IS(material, 2), IS(material, 3), IS(material, 4)))
        + dot(tileB, float4(IS(material, 5), IS(material, 6), IS(material, 7), IS(material, 8)));
    float outline = Outline(p, halfSize, radius, input.Channel.x);
    // A ragged edge: the material's bright parts are worn away from the outside in.
    float distance = outline + input.Surface.w * grain;
    float opacity = 1.0;
    if (IS(kind, KIND_IMAGE))
        color *= image;
    if (IS(kind, KIND_GLASS))
    {
        opacity = input.Channel.y;
        color = float4(lerp(behind, color.rgb, color.a), 1.0);
    }
    float border = edgeWidth > 0.0 ? saturate(distance + edgeWidth + 0.5) : 0.0;
    float inner = input.Relief.w > 0.0 ? saturate(1.0 - abs(distance + input.Relief.w)) * 0.7 : 0.0;
    color = Over(float4(input.Edge.rgb, input.Edge.a * max(border, inner)), color);

    if (material > 0.5)
    {
        // Lit from the top left: the border stands up, and what it frames lies lower, in its shadow.
        float light = -dot(Outward(p, halfSize, radius), float2(0.35, 0.8));
        float well = saturate(1.0 + (distance + edgeWidth) / (edgeWidth * 2.0 + 3.0));
        float relief = input.Relief.z * light * (border - 0.6 * well * (1.0 - border));
        // Darker towards the edge, unevenly: scorched paper, soot in the corners.
        float reach = min(min(halfSize.x, halfSize.y) * 0.8, 110.0);
        float burnt = saturate(1.0 + distance / reach);
        color.rgb *= saturate(1.0 - input.Relief.y * burnt * burnt * (0.45 + grain) * float3(0.82, 1.0, 1.15));
        color.rgb = saturate(color.rgb * (1.0 + (grain * 2.0 - 1.0) * input.Surface.z) * (1.0 + relief));
    }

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
