// Common.fxh: the camera, light and air the ground and sky share. Set by SceneEffect.Begin (SceneFrame.cs).
// Positions are relative to the camera: float precision holds anywhere in a large world.

#define TECHNIQUE(name, vsname, psname) \
    technique name { pass { VertexShader = compile vs_3_0 vsname (); PixelShader = compile ps_3_0 psname (); } }

#define TEXTURE(name, address, filter, mip) \
    texture name; \
    sampler2D name##Sampler = sampler_state { Texture = <name>; MinFilter = filter; MagFilter = Linear; \
        MipFilter = mip; AddressU = address; AddressV = address; MaxAnisotropy = 8; };

float4x4 ViewProjection;
float3 Eye;                 // world position of the camera

static const float3 SunDirection = float3(-0.48, 0.68, -0.555);     // toward the sun
static const float3 SunColor = float3(1.0, 0.93, 0.80);
static const float3 Ambient = float3(0.30, 0.36, 0.44);
static const float3 SkyTop = float3(0.10, 0.25, 0.52), SkyHorizon = float3(0.52, 0.66, 0.78);

float3 SkyColor(float3 direction)
{
    return lerp(SkyHorizon, SkyTop, 1.0 - pow(1.0 - saturate(direction.y), 3.2));
}

// Haze toward the colour of the horizon, then from light to the screen's colours.
float4 ToScreen(float3 color, float3 rel)
{
    float haze = 1.0 - exp(-pow(length(rel) / 5200.0, 1.35) * 2.4);
    return float4(sqrt(saturate(lerp(color, SkyHorizon, haze))), 1);
}
