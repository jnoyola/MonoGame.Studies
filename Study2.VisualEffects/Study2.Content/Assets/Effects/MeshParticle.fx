// MeshParticle.fx
// Instanced mesh particles (cf. Niagara Mesh Renderer, Unity Particle System "Mesh" render mode).
// Geometry: positions only, pulled from a constant array by corner and variant (ParticleMeshSet.cs). Facet normals come from screen-space derivatives, so every mesh shades
// flat (low-poly look) regardless of how it was exported. Toon shading: N.L picks one of four
// palette colours in stepped bands, the same banded language as the sprite particles.

#include "Macros.fxh"
#include "Lighting.fxh"
#include "SceneDepth.fxh"

#define MAX_MESH_POSITIONS 160   // ParticleMeshSet.MaxPositions

cbuffer Parameters : register(b0)
{
    float4x4 ViewProj;
    float3 CameraPosition;
    float3 LightDirection;  // unit vector toward the light
    float4 Palette0;        // shadow
    float4 Palette1;
    float4 Palette2;
    float4 Palette3;        // highlight
    float Lit;              // > 0: scene light (Color = albedo) instead of the palette bands
    float3 Pivot;           // mesh-space offset added before scale/rotation (cf. Niagara Pivot Offset)
    float2 Specular;        // lit only: x = strength (0 = off), y = Blinn-Phong exponent
    float2 Transmission;    // lit only: x = forward scattering of the key, y = uniform ambient term
    float Reflectivity;     // lit only: Fresnel reflection of the sky (SkyColor), 0 = off
    float Emissive;         // > 0: additive light at this HDR intensity (blooms above 1)
    float4 MeshPositions[MAX_MESH_POSITIONS];   // every variant's positions (xyz); 0 = the origin
    LIGHTING_PARAMETERS
};
#include "LightingFunctions.fxh"

struct VSVertexInput
{
    // This triangle corner's position number in each variant, four variants to an input.
    float4 Variants0 : BLENDINDICES0;
    float4 Variants1 : BLENDINDICES1;
    float4 Variants2 : BLENDINDICES2;
    float4 Variants3 : BLENDINDICES3;
};

struct VSInstanceInput
{
    float3 Position : TEXCOORD0;
    float4 Rotation : TEXCOORD1;   // unit quaternion (xyz, w)
    float3 Scale : TEXCOORD2;
    float4 Color : COLOR0;
    float Variant : TEXCOORD3;
};

struct VSOutput
{
    float4 PositionPS : SV_Position;
    float3 WorldPos : TEXCOORD0;
    float4 Color : COLOR0;
};

float3 Rotate(float4 q, float3 v)
{
    float3 t = 2.0 * cross(q.xyz, v);
    return v + q.w * t + cross(q.xyz, t);
}

// Vertex pulling: one draw covers every variant of the mesh set, each instance fetching its own variant's
// corners (cf. Persson's merge-instancing, SIGGRAPH 2012; the array lookup is skinning's bone palette).
// Positions sit in constants because MonoGame's OpenGL effect compiler rejects vertex texture samplers.
VSOutput VSMeshParticle(VSVertexInput vin, VSInstanceInput inst)
{
    float group = floor(inst.Variant * 0.25);
    float4 four = group < 0.5 ? vin.Variants0 : group < 1.5 ? vin.Variants1 : group < 2.5 ? vin.Variants2 : vin.Variants3;
    float lane = inst.Variant - group * 4.0;
    float number = dot(four, float4(lane < 0.5, abs(lane - 1.0) < 0.5, abs(lane - 2.0) < 0.5, lane > 2.5));
    float3 local = MeshPositions[(int)(number + 0.5)].xyz;
    float3 world = inst.Position + Rotate(inst.Rotation, (local + Pivot) * inst.Scale);
    VSOutput vout;
    vout.PositionPS = mul(float4(world, 1.0), ViewProj);
    vout.WorldPos = world;
    vout.Color = inst.Color;
    return vout;
}

float4 Emit(float4 color)
{
    if (Emissive > 0.0)
    {
        color.rgb *= Emissive;
        color.a = 0.0;
    }
    return color;
}

float4 ShadeMeshParticle(VSOutput pin, float2 pixel)
{
    // Face normal from derivatives (constant across each triangle). Visible faces always face the
    // camera, so flip toward it: independent of winding and of the API's screen-space y direction.
    float3 n = normalize(cross(ddx(pin.WorldPos), ddy(pin.WorldPos)));
    if (dot(n, CameraPosition - pin.WorldPos) < 0.0)
        n = -n;
    if (Lit > 0.0)
    {
        float3 lit = pin.Color.rgb * (SceneLight(n, saturate(dot(n, KeyDirection))) + PointLighting(pin.WorldPos, n, pixel));
        float3 toEye = normalize(CameraPosition - pin.WorldPos);
        if (Reflectivity > 0.0)
        {
            // Glassy solids (ice): facets mirror the sky toward grazing angles (Schlick Fresnel).
            float f = 0.04 + 0.96 * pow(1.0 - saturate(dot(n, toEye)), 5.0);
            lit = lerp(lit, SkyColor, saturate(Reflectivity * (0.25 + 3.0 * f)));
        }
        if (Transmission.x + Transmission.y > 0.0)
        {
            // Light through translucent matter (Barre-Brisebois & Bouchard, GDC 2011).
            float scatter = pow(saturate(dot(toEye, -(KeyDirection + n * 0.3))), 3.0);
            lit += pin.Color.rgb * (KeyColor * Transmission.x * scatter + Transmission.y);
        }
        if (Specular.x > 0.0)
        {
            // Flat normals make whole facets flash: the glint language of cut crystal and ice.
            float3 h = normalize(KeyDirection + toEye);
            lit += KeyColor * Specular.x * pow(saturate(dot(n, h)), Specular.y);
        }
        return Emit(float4(lit * pin.Color.a, pin.Color.a));
    }
    float ndl = dot(n, LightDirection);

    float3 rgb = Palette0.rgb;
    if (ndl > -0.15) rgb = Palette1.rgb;
    if (ndl > 0.35) rgb = Palette2.rgb;
    if (ndl > 0.75) rgb = Palette3.rgb;

    float4 color = float4(rgb * pin.Color.rgb, pin.Color.a);
    color.rgb *= color.a;
    return Emit(color);
}

// Opaque meshes draw in the opaque pass and write their distance for soft particles; translucent ones
// draw with only the colour target bound, where the second output is ignored.
OpaqueOutput PSMeshParticle(VSOutput pin, float2 pixel : VPOS)
{
    return OpaqueResult(ShadeMeshParticle(pin, pixel), distance(pin.WorldPos, CameraPosition));
}

TECHNIQUE(MeshParticle, VSMeshParticle, PSMeshParticle);
