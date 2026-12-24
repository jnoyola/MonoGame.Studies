// Lighting.fxh
// Shared scene lighting (see Study2.Game/Rendering/SceneLighting.cs and PointLights.cs): one
// directional key light plus hemispheric ambient, the point lights cast by effects (clustered),
// and the sky colour that glossy surfaces reflect. Usage: put LIGHTING_PARAMETERS inside the effect's
// parameter block (or at global scope), then include LightingFunctions.fxh after it.

#define MAX_CLUSTER_LIGHTS 32   // PointLightList.MaxLightsPerCluster: lights a pixel evaluates at most

// Clustered point lights (PointLights.cs): each light's data, each cluster's range of the index lists,
// and the index lists, as float textures read with exact texel lookups.
texture ClusterLightTexture;   // row 0: xyz position, w radius; row 1: rgb colour times intensity
sampler2D ClusterLightSampler = sampler_state
{
    Texture = <ClusterLightTexture>;
    MinFilter = Point;
    MagFilter = Point;
    MipFilter = Point;
    AddressU = Clamp;
    AddressV = Clamp;
};
texture ClusterTexture;        // x first index, y count; column = screen tile, row = depth slice
sampler2D ClusterSampler = sampler_state
{
    Texture = <ClusterTexture>;
    MinFilter = Point;
    MagFilter = Point;
    MipFilter = Point;
    AddressU = Clamp;
    AddressV = Clamp;
};
texture ClusterIndexTexture;   // light indices, four to a texel, row by row
sampler2D ClusterIndexSampler = sampler_state
{
    Texture = <ClusterIndexTexture>;
    MinFilter = Point;
    MagFilter = Point;
    MipFilter = Point;
    AddressU = Clamp;
    AddressV = Clamp;
};

#define LIGHTING_PARAMETERS \
    float3 KeyDirection;  /* unit vector toward the light */ \
    float3 KeyColor; \
    float3 SkyAmbient; \
    float3 GroundAmbient; \
    float3 SkyColor;      /* the background, which glossy surfaces reflect */ \
    float4 ClusterGrid;   /* x tiles across, y tiles down, z depth slices, w tile size in pixels */ \
    float4 ClusterDepth;  /* slice = log(view depth) * x + y; z = 1 / light texture width; w = 1 / index texture width */ \
    float2 ClusterTexel;  /* x = 1 / cluster texture width, y = 1 / index texture height */ \
    float3 ClusterEye;    /* camera position */ \
    float3 ClusterForward; /* camera forward */
