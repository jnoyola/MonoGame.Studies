// DeferredLighting.fx
// The deferred path's lighting pass (DESIGN_performance.md): one full-screen pass reads the G-buffer the
// opaque surfaces wrote (albedo, normal, distance from the camera) and adds albedo times light - the
// scene light plus the clustered point lights, the same functions the forward shaders use - onto the
// scene, which already holds their emission. Pixels nothing opaque covered have no albedo and add nothing.

#include "Macros.fxh"
#include "Lighting.fxh"

LIGHTING_PARAMETERS
#include "LightingFunctions.fxh"

float2 TargetTexel;   // 1 / the G-buffer's size
float3 ViewRight;     // camera right times tan(horizontal half field of view)
float3 ViewUp;        // camera up times tan(vertical half field of view)

texture GBufferAlbedo;
sampler2D GBufferAlbedoSampler = sampler_state
{
    Texture = <GBufferAlbedo>;
    MinFilter = Point;
    MagFilter = Point;
    MipFilter = Point;
    AddressU = Clamp;
    AddressV = Clamp;
};
texture GBufferNormal;
sampler2D GBufferNormalSampler = sampler_state
{
    Texture = <GBufferNormal>;
    MinFilter = Point;
    MagFilter = Point;
    MipFilter = Point;
    AddressU = Clamp;
    AddressV = Clamp;
};
texture GBufferDistance;
sampler2D GBufferDistanceSampler = sampler_state
{
    Texture = <GBufferDistance>;
    MinFilter = Point;
    MagFilter = Point;
    MipFilter = Point;
    AddressU = Clamp;
    AddressV = Clamp;
};

struct VSInput
{
    float4 Position : POSITION0;   // clip space
};

struct VSOutput
{
    float4 Position : SV_Position;
};

VSOutput VSDeferred(VSInput vin)
{
    VSOutput vout;
    vout.Position = vin.Position;
    return vout;
}

float4 PSDeferred(VSOutput pin, float2 pixel : VPOS) : SV_Target0
{
    float4 uv = float4((floor(pixel) + 0.5) * TargetTexel, 0.0, 0.0);
    float3 albedo = tex2Dlod(GBufferAlbedoSampler, uv).rgb;
    float distanceFromCamera = tex2Dlod(GBufferDistanceSampler, uv).r;
    if (distanceFromCamera >= 1e5)
        return float4(0.0, 0.0, 0.0, 0.0);   // nothing opaque here (cleared to far)
    float3 n = normalize(tex2Dlod(GBufferNormalSampler, uv).xyz * 2.0 - 1.0);
    // Back along the pixel's view ray by its distance (the distance target holds distance, not view z).
    float2 ndc = float2(uv.x * 2.0 - 1.0, 1.0 - uv.y * 2.0);
    float3 ray = normalize(ClusterForward + ndc.x * ViewRight + ndc.y * ViewUp);
    float3 worldPos = ClusterEye + ray * distanceFromCamera;
    float3 light = SceneLight(n, saturate(dot(n, KeyDirection))) + PointLighting(worldPos, n, pixel);
    return float4(albedo * light, 0.0);
}

TECHNIQUE(DeferredLighting, VSDeferred, PSDeferred);
