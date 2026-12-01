// LightingFunctions.fxh: needs LIGHTING_PARAMETERS (Lighting.fxh) declared first.

// Light reaching a surface with normal n; keyAmount is the (possibly stepped) key term in 0..1.
float3 SceneLight(float3 n, float keyAmount)
{
    float3 ambient = lerp(GroundAmbient, SkyAmbient, n.y * 0.5 + 0.5);
    return ambient + KeyColor * keyAmount;
}

// Diffuse light from the point lights at a surface point. Falloff is Unreal's windowed inverse square
// (Karis, "Real Shading in Unreal Engine 4", SIGGRAPH 2013): physically shaped near the light, reaching
// exactly zero at the radius. Unused slots have zero colour, so every slot is evaluated without branching.
float3 PointLighting(float3 worldPos, float3 n)
{
    float3 sum = 0;
    for (int i = 0; i < MAX_POINT_LIGHTS; ++i)
    {
        float3 toLight = PointLightPositionRadius[i].xyz - worldPos;
        float d2 = dot(toLight, toLight);
        float r = PointLightPositionRadius[i].w;
        float x = d2 / (r * r);                       // (d / r)^2
        float window = saturate(1.0 - x * x);         // 1 - (d / r)^4
        float falloff = window * window / (d2 + 1.0);
        float nDotL = saturate(dot(n, toLight * rsqrt(max(d2, 1e-6))));
        sum += PointLightColor[i].rgb * (falloff * nDotL);
    }
    return sum;
}

float3 ApplyFog(float3 rgb, float distanceToCamera)
{
    float f = saturate((distanceToCamera - FogRange.x) / max(FogRange.y - FogRange.x, 0.001));
    return lerp(rgb, FogColor, f);
}
