// LightingVolume.fx: fills the translucency lighting volume (TranslucencyLightingVolume.cs,
// TranslucencyVolume.fxh). Each instance is one point light in one horizontal slice of the grid: a quad
// over the cells the light's sphere covers in that slice, whose pixels add the light at their cell
// centres into the targets (additive blending), so a cell ends up holding every light that reaches it.
#include "Macros.fxh"
#include "TranslucencyVolume.fxh"

float3 VolumeMin;        // world position of the grid's corner
float3 VolumeCellSize;   // world size of one cell

struct VSCornerInput
{
    float2 Corner : POSITION0;   // 0..1 across the quad
};

struct VSInstanceInput
{
    float4 PositionRadius : TEXCOORD0;   // the light: xyz position, w radius
    float4 ColorSlice : TEXCOORD1;       // rgb colour times intensity, w the slice
};

struct VSOutput
{
    float4 Position : SV_Position;
    float3 WorldPos : TEXCOORD0;
    float4 PositionRadius : TEXCOORD1;
    float3 Color : TEXCOORD2;
};

VSOutput VSInject(VSCornerInput vin, VSInstanceInput inst)
{
    float slice = inst.ColorSlice.w;
    float sliceY = VolumeMin.y + (slice + 0.5) * VolumeCellSize.y;
    // The sphere's circle in the plane through the slice's cell centres, then the cells it overlaps.
    float dy = sliceY - inst.PositionRadius.y;
    float r = sqrt(max(inst.PositionRadius.w * inst.PositionRadius.w - dy * dy, 0.0));
    float2 lo = clamp(floor((inst.PositionRadius.xz - r - VolumeMin.xz) / VolumeCellSize.xz), 0.0, VOLUME_DIM);
    float2 hi = clamp(ceil((inst.PositionRadius.xz + r - VolumeMin.xz) / VolumeCellSize.xz), 0.0, VOLUME_DIM);
    float2 cell = lerp(lo, hi, vin.Corner);
    float2 pixel = VolumeTile(slice) + cell;

    VSOutput vout;
    vout.Position = float4(pixel.x * 2.0 / VOLUME_ATLAS - 1.0, 1.0 - pixel.y * 2.0 / VOLUME_ATLAS, 0.0, 1.0);
    // At the cells' edges; each pixel centre interpolates to its cell's centre.
    vout.WorldPos = float3(VolumeMin.x + cell.x * VolumeCellSize.x, sliceY, VolumeMin.z + cell.y * VolumeCellSize.z);
    vout.PositionRadius = inst.PositionRadius;
    vout.Color = inst.ColorSlice.rgb;
    return vout;
}

// The light at the cell centre, with the falloff of the per-pixel loop (LightingFunctions.fxh: Unreal's
// windowed inverse square), and the direction toward it.
float3 LightAtCell(VSOutput pin, out float3 toward)
{
    float3 toLight = pin.PositionRadius.xyz - pin.WorldPos;
    float d2 = dot(toLight, toLight);
    float r = pin.PositionRadius.w;
    float x = d2 / (r * r);
    float window = saturate(1.0 - x * x);
    toward = toLight * rsqrt(max(d2, 1e-6));
    return pin.Color * (window * window / (d2 + 1.0));
}

float4 PSInjectLight(VSOutput pin) : SV_Target0
{
    float3 toward;
    return float4(LightAtCell(pin, toward), 0.0);
}

float4 PSInjectDirection(VSOutput pin) : SV_Target0
{
    float3 toward;
    float luminance = dot(LightAtCell(pin, toward), float3(0.2126, 0.7152, 0.0722));
    return float4(toward * luminance, luminance);
}

// One target per pass: with two render targets bound, MonoGame on DesktopGL blended only the second, so
// the first held the last light drawn into a cell instead of their sum.
TECHNIQUE(LightingVolumeLight, VSInject, PSInjectLight);
TECHNIQUE(LightingVolumeDirection, VSInject, PSInjectDirection);
