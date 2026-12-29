// Common.fxh: the light, air and grading every surface shares, so that ground, plants, water and
// character belong to the same place whatever the style. Set by SceneEffect.Begin (SceneFrame.cs).
// Positions are relative to the camera: float precision holds anywhere in a large world.

#define TECHNIQUE(name, vsname, psname) \
    technique name { pass { VertexShader = compile vs_3_0 vsname (); PixelShader = compile ps_3_0 psname (); } }

#define TEXTURE(name, address, filter, mip) \
    texture name; \
    sampler2D name##Sampler = sampler_state { Texture = <name>; MinFilter = filter; MagFilter = Linear; \
        MipFilter = mip; AddressU = address; AddressV = address; MaxAnisotropy = 8; };

float4x4 ViewProjection;
float3 Eye;                 // world position of the camera
float Time;

float3 SunDirection;        // toward the sun
float3 SunColor;
float3 SkyAmbient, GroundAmbient;
float3 SkyTopColor, SkyHorizonColor;
float2 Fog;                 // one over the distance haze takes over, one over the height it thins by
float Clouds;               // cover, 0..1

// Style (VisualStyle.cs).
float4 Bands;               // steps of light (0 smooth), softness, wrap, rim
float4 Grade;               // exposure, saturation, filmic amount, shadow tint amount
float3 ShadowTint;

// Sun shadows: one light rotation, and a square of the light's plane for each cascade.
// Camera-relative to light space: right, up and depth (0..1). Not a matrix: the compiler gives one whose last
// column is unused three registers, and MonoGame writes four, over whatever comes next.
float4 ShadowAxes[3];
float4 Cascades[4];         // centre xy, one over half the width, depth to add since it was drawn
float2 ShadowTexel;         // of the atlas; and the depth bias
float3 HorizonFrame;        // world xz to the horizon map, and one over its size

TEXTURE(ShadowMap, Clamp, Point, None)
TEXTURE(HorizonMap, Clamp, Linear, None)
TEXTURE(NoiseMap, Wrap, Linear, Linear)

float3 ToLinear(float3 c) { return c * c * (c * 0.305306011 + 0.682171111) + c * 0.012522878; }

float ShadowTap(float2 uv, float depth)
{
    return step(depth, tex2Dlod(ShadowMapSampler, float4(uv, 0, 0)).r);
}

// Where the nearest cascade that holds the point keeps it: atlas coordinates and depth; how near its rim in w.
float4 CascadePlace(float3 rel, float3 n)
{
    // Pushed off the surface by about a texel, so it doesn't shade itself.
    float slope = 1.0 - saturate(dot(n, SunDirection));
    float2 at0 = float2(dot(float4(rel, 1), ShadowAxes[0]), dot(float4(rel, 1), ShadowAxes[1]));
    float4 inside;
    inside.x = max(abs(at0.x - Cascades[0].x), abs(at0.y - Cascades[0].y)) * Cascades[0].z;
    inside.y = max(abs(at0.x - Cascades[1].x), abs(at0.y - Cascades[1].y)) * Cascades[1].z;
    inside.z = max(abs(at0.x - Cascades[2].x), abs(at0.y - Cascades[2].y)) * Cascades[2].z;
    inside.w = max(abs(at0.x - Cascades[3].x), abs(at0.y - Cascades[3].y)) * Cascades[3].z;
    float4 cascade = Cascades[3];
    float2 corner = float2(0.5, 0.5);
    if (inside.z < 0.97) { cascade = Cascades[2]; corner = float2(0.0, 0.5); }
    if (inside.y < 0.97) { cascade = Cascades[1]; corner = float2(0.5, 0.0); }
    if (inside.x < 0.97) { cascade = Cascades[0]; corner = float2(0.0, 0.0); }

    float4 raised = float4(rel + n * (2.0 / 1536.0) / cascade.z * (0.8 + slope * 1.6), 1);
    float3 p = float3(dot(raised, ShadowAxes[0]), dot(raised, ShadowAxes[1]), dot(raised, ShadowAxes[2]));
    float2 local = (p.xy - cascade.xy) * cascade.z;
    float2 uv = (local * float2(0.5, -0.5) + 0.5) * 0.5 + corner;
    return float4(uv, p.z + cascade.w - ShadowTexel.y, inside.w);
}

// Filtered over 3x3 texels weighted as if sampled in between.
float CascadeShadow(float3 rel, float3 n)
{
    float4 place = CascadePlace(rel, n);
    float2 texel = place.xy / ShadowTexel.x - 0.5;
    float2 f = frac(texel);
    float2 base = (floor(texel) + 0.5) * ShadowTexel.x;
    float depth = place.z;
    float s = ShadowTexel.x;
    float3 a = float3(ShadowTap(base + float2(-s, -s), depth), ShadowTap(base + float2(0, -s), depth), ShadowTap(base + float2(s, -s), depth));
    float3 b = float3(ShadowTap(base + float2(-s, 0), depth), ShadowTap(base, depth), ShadowTap(base + float2(s, 0), depth));
    float3 c = float3(ShadowTap(base + float2(-s, s), depth), ShadowTap(base + float2(0, s), depth), ShadowTap(base + float2(s, s), depth));
    float3 weights = float3(1.0 - f.x, 1.0, f.x) * 0.5;
    float lit = dot(float3(dot(a, weights), dot(b, weights), dot(c, weights)), float3(1.0 - f.y, 1.0, f.y) * 0.5);
    // The last cascade fades into the horizon map alone.
    return lerp(lit, 1.0, saturate(place.w * 8.0 - 6.8));
}

// Over 2x2 texels, for surfaces too restless to show the difference.
float QuickShadow(float3 rel, float3 n)
{
    float4 place = CascadePlace(rel, n);
    float2 texel = place.xy / ShadowTexel.x - 0.5;
    float2 f = frac(texel);
    float2 base = (floor(texel) + 0.5) * ShadowTexel.x;
    float s = ShadowTexel.x;
    float2 a = float2(ShadowTap(base, place.z), ShadowTap(base + float2(s, 0), place.z));
    float2 b = float2(ShadowTap(base + float2(0, s), place.z), ShadowTap(base + s, place.z));
    float2 across = lerp(float2(a.x, b.x), float2(a.y, b.y), f.x);
    return lerp(lerp(across.x, across.y, f.y), 1.0, saturate(place.w * 8.0 - 6.8));
}

// Mountains shade far beyond the cascades: the horizon map holds the height below which the sun is hidden.
float HorizonShadow(float3 rel)
{
    float2 uv = (rel.xz + HorizonFrame.xy) * HorizonFrame.z;
    float height = tex2Dlod(HorizonMapSampler, float4(uv, 0, 0)).r;
    return saturate((rel.y + Eye.y - height) * 0.09 + 0.5);
}

float CloudShadow(float3 rel)
{
    float2 at = (rel.xz + Eye.xz) / 1900.0 + Time * 0.0035;
    float cloud = tex2D(NoiseMapSampler, at).r;
    return 1.0 - 0.55 * smoothstep(0.78 - Clouds * 0.5, 0.95 - Clouds * 0.4, cloud);
}

// Light arriving from the sun on a surface facing n, stepped into bands if the style asks.
float SunLight(float3 n, float shadow)
{
    float light = saturate((dot(n, SunDirection) + Bands.z) / (1.0 + Bands.z)) * shadow;
    float stepped = light * Bands.x;
    float whole = floor(stepped);
    stepped = (whole + smoothstep(0.5 - Bands.y, 0.5 + Bands.y, stepped - whole)) / max(Bands.x, 1.0);
    return Bands.x > 0.0 ? stepped : light;
}

float3 Ambient(float3 n, float light)
{
    float3 ambient = lerp(GroundAmbient, SkyAmbient, n.y * 0.5 + 0.5);
    return lerp(ambient, dot(ambient, 0.3333) * ShadowTint * 1.4, Grade.w * (1.0 - light));
}

float3 SkyColor(float3 direction)
{
    float up = saturate(direction.y);
    float3 sky = lerp(SkyHorizonColor, SkyTopColor, 1.0 - pow(1.0 - up, 3.2));
    float toward = saturate(dot(direction, SunDirection));
    return sky + SunColor * (0.10 * pow(toward, 6.0) + 0.12 * pow(toward, 64.0)) * (1.0 - up * 0.6);
}

// Haze: thicker with distance and near the ground, the colour of the horizon behind it. Alpha is how thick.
float4 Haze(float3 rel)
{
    float distance = length(rel);
    float3 direction = rel / max(distance, 1e-3);
    float thick = exp(-max(0.0, Eye.y + rel.y * 0.5) * Fog.y);
    float amount = 1.0 - exp(-pow(distance * Fog.x, 1.35) * 2.4 * lerp(0.35, 1.0, thick));
    direction.y = max(direction.y, 0.02);
    return float4(SkyColor(direction), amount);
}

float3 ApplyFog(float3 color, float3 rel)
{
    float4 haze = Haze(rel);
    return lerp(color, haze.rgb, haze.a);
}

// What every solid surface returns: its light through the haze, and how far away it is, for the water in front.
float4 ToScene(float3 color, float3 rel)
{
    return float4(min(ApplyFog(color, rel), 16.0), length(rel));
}

// For whatever casts a shadow: its place in a cascade, whose matrix is then ViewProjection, and its depth as a colour.
struct ShadowOutput
{
    float4 Position : SV_Position;
    float Depth : TEXCOORD0;
};

ShadowOutput ToShadow(float3 rel)
{
    ShadowOutput vout;
    vout.Position = mul(float4(rel, 1), ViewProjection);
    vout.Depth = vout.Position.z;
    return vout;
}

float4 PSShadow(ShadowOutput pin) : SV_Target0 { return float4(pin.Depth, 0, 0, 1); }

// A 4x4 ordered pattern for a pixel, 0 to 15/16: showing a share of the pixels, instead of blending.
float Bayer2(float2 a)
{
    a = floor(a);
    return frac(a.x * 0.5 + a.y * a.y * 0.75);
}

float DitherPattern(float4 screen, float2 viewport)
{
    float2 pixel = (screen.xy / screen.w * float2(0.5, -0.5) + 0.5) * viewport;
    return Bayer2(pixel * 0.5) * 0.25 + Bayer2(pixel);
}

// From light to the screen's colours, once, in Lens.fx.
float3 Finish(float3 color)
{
    color *= Grade.x;
    float grey = dot(color, float3(0.2126, 0.7152, 0.0722));
    color = max(0.0, lerp(grey.xxx, color, Grade.y));
    // Narkowicz's fit of the ACES film curve.
    float3 film = saturate(color * (2.51 * color + 0.03) / (color * (2.43 * color + 0.59) + 0.14));
    color = lerp(saturate(color), film, Grade.z);
    return pow(color, 1.0 / 2.2);
}
