// Water.fx: seas, lakes and rivers, on the landscape's own nodes. Reads the finished scene and its distances
// (SceneTargets.cs): what is under the surface is bent and loses its red with every metre, what stands over
// it is mirrored, and foam gathers wherever something meets it or a wave breaks. Drawn opaque.
#include "Common.fxh"
#include "NodeVertex.fxh"
#include "WaterCommon.fxh"
#include "Waves.fxh"

TEXTURE(Behind, Clamp, Linear, None)    // the scene without water; distance in alpha

float4 Ripples[4];      // relative xz, age, strength
float4 Facing;          // the view's right and forward on the ground plane
float4 ToScreen[3];     // the view and projection's x, y and w: as a matrix its unused z would shift what follows

float Facets;           // 1 for flat triangles
float Submerged;        // 1 if the eye is under the surface, or about to be

struct SeaInput
{
    float3 Grid : POSITION0;
    float3 Heights : TEXCOORD1;
    float3 Coast : TEXCOORD2;
};

struct WaterOutput
{
    float4 Position : SV_Position;
    float4 Rel : TEXCOORD0;     // and the depth of water straight down
    float4 World : TEXCOORD1;   // place at rest, distance to the coast, how much of a sea this is
    float4 Screen : TEXCOORD2;
    float4 Wave : TEXCOORD3;    // normal, fold
};

WaterOutput VSWater(SeaInput vin)
{
    WaterOutput vout;
    float morph;
    // Against the mesh as drawn, settling included: the depth reaches nothing exactly where the two cross.
    NodeInput node;
    node.Grid = vin.Grid;
    node.Heights = vin.Heights;
    float3 ground = PlaceNode(node, morph);
    float depth = vin.Heights.z - ground.y - Eye.y;
    float3 rel = float3(ground.x, vin.Heights.z - Eye.y, ground.z);
    float2 world = rel.xz + Eye.xz;
    float sea = 1.0 - step(0.01, abs(vin.Heights.z));
    Wave wave = SeaWave(world, depth, vin.Coast, sea, length(rel));
    rel += wave.Offset;
    vout.Position = mul(float4(rel, 1), ViewProjection);
    vout.Rel = float4(rel, depth + wave.Offset.y);
    vout.World = float4(world, vin.Coast.x, sea);
    vout.Screen = vout.Position;
    vout.Wave = float4(wave.Normal, wave.Fold);
    return vout;
}

// Patterns laid over each other at odd angles and sizes: together they don't repeat within sight.
static const float2x2 Turned = float2x2(0.8, 0.6, -0.6, 0.8);
static const float2x2 Across = float2x2(-0.28, 0.96, -0.96, -0.28);

float2 ScreenOf(float3 clip) { return clip.xy / clip.z * float2(0.5, -0.5) + 0.5; }

float3 Project(float3 rel)
{
    float4 p = float4(rel, 1);
    return float3(dot(p, ToScreen[0]), dot(p, ToScreen[1]), dot(p, ToScreen[2]));
}

// Follows a mirrored ray across the screen until it passes behind something. Alpha is how sure it is. Short
// strides close by, where a missed trunk shows; past them one look far along the ray finds the hills.
float4 Mirror(float3 from, float3 direction)
{
    float reach = 0.8, last = 0.0;
    float found = 0.0;
    for (int i = 0; i < 8; ++i)
    {
        float3 p = from + direction * reach;
        float3 clip = Project(p);
        float2 uv = ScreenOf(clip);
        if (clip.z < 0.3 || abs(uv.x - 0.5) > 0.5 || abs(uv.y - 0.5) > 0.5)
            return 0;
        float behind = length(p) - tex2Dlod(BehindSampler, float4(uv, 0, 0)).a;
        if (behind > 0.0 && behind < (reach - last) * 1.5 + 0.2)
        {
            found = 1.0;
            break;
        }
        last = reach;
        reach *= 2.1;
    }
    if (found > 0.5)
    {
        for (int k = 0; k < 5; ++k)
        {
            float middle = (last + reach) * 0.5;
            float3 p = from + direction * middle;
            if (length(p) > tex2Dlod(BehindSampler, float4(ScreenOf(Project(p)), 0, 0)).a)
                reach = middle;
            else
                last = middle;
        }
    }
    else
        reach = max(900.0, length(from) * 5.0);
    float2 uv = ScreenOf(Project(from + direction * reach));
    float4 there = tex2Dlod(BehindSampler, float4(uv, 0, 0));
    float2 margin = saturate((0.5 - abs(uv - 0.5)) * float2(12.0, 8.0));
    // Far off, only what is truly beyond the last stride, and not the open sky (the mirror makes its own).
    float sure = found > 0.5 ? 1.0 : (there.a > last + length(from) * 0.5 && there.a < 50000.0 ? 1.0 : 0.0);
    return float4(there.rgb, margin.x * margin.y * sure);
}

float4 PSWater(WaterOutput pin) : SV_Target0
{
    float3 rel = pin.Rel.xyz;
    float distance = length(rel);
    float3 view = -rel / distance;
    float2 screen = ScreenOf(pin.Screen.xyw);
    float depth = max(pin.Rel.w, 0.0);

    // The waves of the mesh, then sheets of small ones crossing, calmer in the shallows. The largest sheet stands in
    // for waves too far off for the mesh to have.
    float2 slope = 0;
    float2 small = (tex2D(WaterMapSampler, pin.World.xy / 13.0 + Time * float2(0.031, 0.022)).rg - 0.5) * 0.9
        + (tex2D(WaterMapSampler, mul(Turned, pin.World.xy) / 5.3 + Time * float2(-0.052, 0.038)).gr - 0.5) * 0.7
        + (tex2D(WaterMapSampler, pin.World.xy / 1.9 + Time * float2(0.07, -0.11)).rg - 0.5) * 0.45;
    slope += small * WaterStyle.y * 0.55 * lerp(0.3, 1.0, saturate(depth * 0.7)) / (1.0 + distance * 0.004);
    // Two sizes, turned and bent by noise, so that the sun's glitter shows no tiles from high up.
    float2 turned = mul(Turned, pin.World.xy);
    float2 across = mul(Across, pin.World.xy);
    float2 bent2 = tex2D(NoiseMapSampler, across / 263.0).rg;
    slope += (tex2D(WaterMapSampler, turned / 150.0 + bent2 * 0.08 + Time * float2(0.006, 0.004)).rg
        + tex2D(WaterMapSampler, across / 410.0 + bent2 * 0.04 + Time * float2(-0.002, 0.003)).gr - 1.0) * WaterStyle.y * 0.35 * saturate(distance / 500.0 - 0.1) * pin.World.w;

    float rings = 0;
    for (int i = 0; i < 4; ++i)
    {
        [branch] if (Ripples[i].w <= 0.0)
            continue;
        float2 from = rel.xz - Ripples[i].xy;
        float reach = length(from);
        float wave = sin((reach - Ripples[i].z * 2.6) * 9.0) * exp(-abs(reach - Ripples[i].z * 2.6) * 2.2) * Ripples[i].w;
        slope += from / max(reach, 0.05) * wave * 0.5;
        rings += saturate(wave - 0.25);
    }
    float3 shape = normalize(pin.Wave.xyz);
    float3 n = normalize(shape + float3(-slope.x, 0, -slope.y));
    float3 facet = normalize(cross(ddx(rel), ddy(rel)));
    facet *= facet.y < 0.0 ? -1.0 : 1.0;
    n = normalize(lerp(n, facet + float3(n.x, 0, n.z) * 0.12, Facets));

    // What is behind, bent by the surface. Something nearer than the surface can't be seen through it.
    float4 straight = tex2Dlod(BehindSampler, float4(screen, 0, 0));
    float gap = max(straight.a - distance, 0.0);
    float shown = step(distance, straight.a);
    float below = Submerged * step(dot(facet, view), 0.0);      // seen from under the surface
    float2 bend = float2(dot(n.xz, Facing.xy), dot(n.xz, Facing.zw)) * lerp(0.11 * saturate(gap * 0.7) / (1.0 + distance * 0.05), 0.16, below);
    float4 bent = tex2Dlod(BehindSampler, float4(screen + bend, 0, 0));
    bent = bent.a < distance ? straight : bent;

    float open = HorizonShadow(rel);
    float shadow = min(QuickShadow(rel, float3(0, 1, 0)), open) * CloudShadow(rel);
    float3 light = WaterLight(shadow);
    float4 haze = Haze(rel);

    // From below: the world above fits in a cone overhead (Snell's window); past its rim the surface is a mirror
    // of the water.
    float down = saturate(dot(-n, view));
    float window = 1.0 - smoothstep(0.80, 1.02, 1.777 * (1.0 - down * down));
    float3 fromBelow = lerp(lerp(DeepColor, ShallowColor, 0.45 + 0.8 * abs(n.x + n.z)) * light, bent.rgb, window * 0.94);

    // Metres of water looked through. Far away the stored distances are too coarse, and the mesh's depth serves.
    float far = saturate((distance - 80.0) / 160.0);
    float through = lerp(max(bent.a - distance, 0.0), depth / max(view.y, 0.06), far);
    float amount = 1.0 - exp(-through / WaterStyle.x);
    if (WaterStyle.w > 0.0)
    {
        float level = amount * WaterStyle.w;
        float whole = floor(level);
        amount = min((whole + smoothstep(0.42, 0.58, level - whole)) / WaterStyle.w, 0.985);
        through = -log(1.0 - amount) * WaterStyle.x;
    }
    float3 bottom = bent.rgb;
    float3 seen = rel - view * (bent.a - distance);
    float under = max(rel.y - seen.y, 0.0);        // sky may be behind a wave, far above
    float net = Caustics(seen.xz + Eye.xz, under, 5.5, saturate(distance * 0.05) * 3.0) - 0.7;
    bottom *= 1.0 + net * 0.75 * shadow * smoothstep(0.05, 0.7, under) * exp(-under * 0.22) * saturate(1.5 - distance * 0.02) * saturate(WaterStyle.y + 0.2);
    float3 passed = exp(-through * Extinction) * saturate(1.0 + 0.15 * amount);
    float3 body = lerp(ShallowColor, DeepColor, amount) * light;
    // A slope toward the sun is lighter: the form of large waves, which ripples don't need.
    float form = max((dot(shape, SunDirection) + 0.35) / (max(SunDirection.y, 0.1) + 0.35), 0.35);
    body *= lerp(1.0, form, 0.75 * pin.World.w);
    // Light comes through the thin upper part of a wave.
    float lift = saturate((rel.y + Eye.y) * SeaLook.z) * pin.World.w * saturate(1.0 - view.y * 1.5);
    body += ShallowColor * SunColor * shadow * lift * 0.4;

    // Under the lip of a breaker the normal points away from the eye, which is no reason to mirror more.
    float fresnel = 0.02 + 0.98 * pow(1.0 - saturate(abs(dot(n, view))), 5.0) * 0.8;
    float3 mirrored = reflect(-view, n);
    mirrored.y = abs(mirrored.y) + 0.01;
    mirrored = normalize(mirrored);
    float3 sky = SkyColor(mirrored) * lerp(0.4, 1.0, open);
    // A sea rough enough for whitecaps breaks any picture up; bays and lakes still hold one.
    float holds = (1.0 - pin.World.w * saturate(SeaLook.x * 1.2) * smoothstep(30.0, 110.0, pin.World.z)) * (1.0 - below);
    [branch] if (fresnel * shown * holds > 0.05)
    {
        // Calmer than the waves are, or the picture breaks into noise.
        float3 calm = normalize(float3(n.x * 0.45, n.y, n.z * 0.45));
        float3 ray = reflect(-view, calm);
        ray.y = abs(ray.y) + 0.004;
        float4 image = Mirror(rel, normalize(ray));
        sky = lerp(sky, image.rgb, image.a * saturate(fresnel * holds * 25.0 - 1.25));
    }
    // From far off a pixel holds many waves, and the sun's light spreads into a sheen.
    float gloss = lerp(lerp(700.0, 160.0, saturate(distance / 250.0)), 24.0, saturate(distance / 900.0 - 0.1));
    float sun = pow(saturate(dot(mirrored, SunDirection)), gloss) * gloss * lerp(0.03, 0.007, saturate(distance / 700.0 - 0.1));
    float most = lerp(12.0, 0.2, sqrt(saturate(distance / 450.0 - 0.1)));
    most = lerp(most, 0.25, Facets);     // or a whole flat face turns white
    sun = sun / (1.0 + sun / most) * shadow;

    // Foam: lace at the water's edge and round whatever stands in it, breakers, and the caps of steep waves.
    float2 drift = small * 0.05 + Time * 0.008;
    float lace = lerp(tex2D(WaterMapSampler, pin.World.xy / 3.1 + drift).a, tex2D(WaterMapSampler, turned / 11.7 + drift).a, 0.35 + 0.5 * saturate(distance / 160.0));
    // Each size bends the next, which hides the grid the noise is made on.
    float2 bent1 = tex2D(NoiseMapSampler, turned / 87.0 + bent2 * 0.35).rg;
    float broad = (bent2.g + bent1.g + tex2D(NoiseMapSampler, pin.World.xy / 31.0 + bent1 * 0.45 + Time * 0.006).g) * 0.45 - 0.175;
    float collar = lerp(min(depth, gap * saturate(abs(view.y) + 0.15)), depth, far);
    float cover = saturate(1.0 - collar / (0.10 + 0.14 * broad)) * 0.85;

    // A breaker turns over where the water is little deeper than it is high, and leaves its foam to drift and thin.
    float phase = BreakerPhase(pin.World.xy, pin.World.z);
    float wave = floor(phase);
    float t = phase - wave;
    float height = Breaking.x * BreakerReach(pin.World.z);
    float turning = BreakerTurn(depth, height) * pin.World.w;
    float uneven = saturate(0.45 + 1.4 * sin(wave * 1.7 + dot(pin.World.xy, float2(0.047, -0.058))) * 0.5 + (broad - 0.5) * 1.8);
    float roller = smoothstep(0.03, 0.10, t) * (1.0 - smoothstep(0.12, 0.24, t));
    float trail = smoothstep(0.10, 0.16, t) * exp(-(t - 0.12) * lerp(4.5, 3.0, saturate(Breaking.x - 0.6))) * lerp(0.62, 0.85, saturate(Breaking.x - 0.6));
    cover = max(cover, turning * max(roller * lerp(lerp(0.7, 0.88, saturate(Breaking.x - 0.6)), 1.1, uneven), trail * uneven));

    // Whitecaps where the waves draw together, not on every crest; in a gale they leave foam all down their backs.
    float storm = saturate(SeaLook.x * 2.0 - 1.0);
    float cap = pin.Wave.w * lerp(2.7, 2.3, storm) - lerp(0.80, 0.58, storm) + (broad - 0.5) * 1.6 - (1.0 - SeaLook.x) * 0.35;
    cap = max(cap, saturate(0.12 + pin.Wave.w * 0.7 + (broad - 0.5) * 1.1) * 0.5 * storm);
    cap = min(saturate(cap), 0.86) * saturate(SeaLook.x * 3.0) * saturate(depth * 0.5) * pin.World.w;
    cover = saturate(max(cover, cap) * WaterStyle.z * 1.25 + rings * 0.7);
    float crisp = (Bands.x > 0.0 ? 0.06 : 0.3) + min(distance * 0.003, 0.7);
    float foam = smoothstep(1.0 - cover, 1.0 - cover + crisp, lace) * step(0.01, cover) * saturate(1.5 - distance * 0.0005);
    // Bubbles under the lace, a paler water.
    foam = max(foam, saturate(cover - 0.2) * (Bands.x > 0.0 ? 0.0 : 0.45));
    float3 froth = (SunColor * (0.35 + 0.6 * shadow) + SkyAmbient) * 0.75;
    // Thick foam is lumpy, and has a shaded side like any hill.
    froth *= lerp(1.0, lerp(0.55, 1.0, saturate(form)) * (0.72 + 0.4 * lace), 0.8 * pin.World.w);

    // The bottom is already hazed; the rest is hazed here.
    float3 clear = passed * (1.0 - fresnel) * (1.0 - foam);
    float3 surface = lerp(body * (1.0 - passed), sky, fresnel) + SunColor * sun;
    surface = lerp(surface, froth, foam);
    float3 color = surface * (1.0 - haze.a) + haze.rgb * haze.a * (1.0 - clear) + bottom * clear;
    // A film too thin to see at its very edge.
    color = lerp(straight.rgb, color, lerp(saturate(gap * 14.0), saturate(depth * 12.0), far));
    // Behind something solid: that, as it was.
    return lerp(straight, float4(lerp(color, fromBelow, below), distance), shown);
}

TECHNIQUE(Water, VSWater, PSWater)
