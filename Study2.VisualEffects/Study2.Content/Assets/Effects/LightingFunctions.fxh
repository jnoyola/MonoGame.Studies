// LightingFunctions.fxh: needs LIGHTING_PARAMETERS (Lighting.fxh) declared first.

// Light reaching a surface with normal n; keyAmount is the (possibly stepped) key term in 0..1.
float3 SceneLight(float3 n, float keyAmount)
{
    float3 ambient = lerp(GroundAmbient, SkyAmbient, n.y * 0.5 + 0.5);
    return ambient + KeyColor * keyAmount;
}

// The texture coordinate of a pixel's cluster (ClusterBins.cs): its screen tile by pixel position, its
// depth slice by view depth. pixel: the pixel's position on the target (VPOS).
float2 ClusterCoordinate(float3 worldPos, float2 pixel)
{
    float depth = dot(worldPos - ClusterEye, ClusterForward);
    float slice = clamp(floor(log(max(depth, 1e-3)) * ClusterDepth.x + ClusterDepth.y), 0.0, ClusterGrid.z - 1.0);
    float2 tile = min(floor(pixel / ClusterGrid.w), ClusterGrid.xy - 1.0);
    float column = tile.y * ClusterGrid.x + tile.x;
    return float2((column + 0.5) * ClusterTexel.x, (slice + 0.5) / ClusterGrid.z);
}

// Where entry `entry` of a kind's cluster index lists is, four indices to a texel: the texel's coordinate
// (xy, for tex2Dlod) and a mask selecting its component (ClusterListIndex). Samplers are not passed as
// function parameters: on MonoGame they came out bound to the wrong texture.
float4 ClusterListTexel(float entry, out float4 select)
{
    float texel = floor(entry * 0.25);
    float component = entry - texel * 4.0;
    select = float4(component == 0.0, component == 1.0, component == 2.0, component == 3.0);
    float row = floor(texel * ClusterDepth.w);
    float column = texel - row / ClusterDepth.w;
    return float4((column + 0.5) * ClusterDepth.w, (row + 0.5) * ClusterTexel.y, 0.0, 0.0);
}

// The index read from a list texel. Indices are whole numbers; rounding guards against any error in how
// they were written.
float ClusterListIndex(float4 four, float4 select)
{
    return round(dot(four, select));
}

// Diffuse light from the point lights at a surface point: those listed in the pixel's cluster. The loop
// runs a fixed count and branches past the unused entries: a `break` out of it never exits on DesktopGL
// (MojoShader), so every pixel would read on into the next cluster's lists. Falloff is
// Unreal's windowed inverse square (Karis, "Real Shading in Unreal Engine 4", SIGGRAPH 2013): physically
// shaped near the light, reaching exactly zero at the radius, so lights outside the cluster add nothing
// anyway. pixel: the pixel's position on the target (VPOS).
float3 PointLighting(float3 worldPos, float3 n, float2 pixel)
{
    float2 range = round(tex2Dlod(ClusterSampler, float4(ClusterCoordinate(worldPos, pixel), 0.0, 0.0)).xy);
    float3 sum = 0;
    [loop]
    for (int i = 0; i < MAX_CLUSTER_LIGHTS; ++i)
    {
        if (i < range.y)
        {
            float4 select;
            float4 at = ClusterListTexel(range.x + i, select);
            float light = ClusterListIndex(tex2Dlod(ClusterIndexSampler, at), select);
            float u = (light + 0.5) * ClusterDepth.z;
            float4 positionRadius = tex2Dlod(ClusterLightSampler, float4(u, 0.25, 0.0, 0.0));
            float3 color = tex2Dlod(ClusterLightSampler, float4(u, 0.75, 0.0, 0.0)).rgb;

            float3 toLight = positionRadius.xyz - worldPos;
            float d2 = dot(toLight, toLight);
            float r = positionRadius.w;
            float x = d2 / (r * r);                       // (d / r)^2
            float window = saturate(1.0 - x * x);         // 1 - (d / r)^4
            float falloff = window * window / (d2 + 1.0);
            float nDotL = saturate(dot(n, toLight * rsqrt(max(d2, 1e-6))));
            sum += color * (falloff * nDotL);
        }
    }
    return sum;
}
