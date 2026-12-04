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
