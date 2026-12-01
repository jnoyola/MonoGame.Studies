// Lighting.fxh
// Shared scene lighting (see Study2.Game/Rendering/SceneLighting.cs and PointLights.cs): one
// directional key light plus hemispheric ambient, up to MAX_POINT_LIGHTS point lights cast by effects,
// and distance fog. Usage: put LIGHTING_PARAMETERS inside the effect's parameter block (or at global
// scope), then include LightingFunctions.fxh after it.

#define MAX_POINT_LIGHTS 8   // PointLightList.Capacity

#define LIGHTING_PARAMETERS \
    float3 KeyDirection;  /* unit vector toward the light */ \
    float3 KeyColor; \
    float3 SkyAmbient; \
    float3 GroundAmbient; \
    float3 FogColor; \
    float2 FogRange;      /* start, end (world units from the camera) */ \
    float4 PointLightPositionRadius[MAX_POINT_LIGHTS]; /* xyz position, w radius */ \
    float4 PointLightColor[MAX_POINT_LIGHTS];          /* rgb colour times intensity; 0 = unused */
