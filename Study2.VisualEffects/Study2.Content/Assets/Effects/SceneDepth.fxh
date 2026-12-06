// Scene depth for soft particles. The opaque pass draws into two targets at once: the colour, and each
// pixel's distance from the camera (a float target, cleared to far). Translucent shaders then read that
// distance and fade where they come close to the surface behind them (cf. Unity's _CameraDepthTexture
// and Soft Particles, Unreal's SceneDepth and DepthFade). MonoGame can't sample the depth buffer itself,
// so the distance is written as a colour; distance (not view z) is what fog already computes, and along
// one pixel's ray the difference between two distances is the gap between the surfaces.

struct OpaqueOutput
{
    float4 Color : SV_Target0;
    float4 Depth : SV_Target1;   // r = distance from the camera
};

OpaqueOutput OpaqueResult(float4 color, float distanceFromCamera)
{
    OpaqueOutput o;
    o.Color = color;
    o.Depth = float4(distanceFromCamera, 0.0, 0.0, 0.0);
    return o;
}

// Deferred path (DESIGN_performance.md): the opaque surfaces write a G-buffer instead of a shaded colour.
// Target 0 is the HDR scene, which takes only the emission (decal glow); the lighting pass then adds
// albedo times light from the albedo and normal targets. Target 1 is the scene distance, as above.
struct GBufferOutput
{
    float4 Emission : SV_Target0;
    float4 Depth : SV_Target1;    // r = distance from the camera
    float4 Albedo : SV_Target2;   // rgb albedo (after decals)
    float4 Normal : SV_Target3;   // xyz normal * 0.5 + 0.5
};

GBufferOutput GBufferResult(float3 albedo, float3 normal, float3 emission, float distanceFromCamera)
{
    GBufferOutput o;
    o.Emission = float4(emission, 1.0);
    o.Depth = float4(distanceFromCamera, 0.0, 0.0, 0.0);
    o.Albedo = float4(albedo, 1.0);
    o.Normal = float4(normal * 0.5 + 0.5, 1.0);
    return o;
}
