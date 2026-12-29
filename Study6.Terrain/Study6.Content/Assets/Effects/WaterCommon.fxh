// WaterCommon.fxh: the clarity of water, shared by its surface (Water.fx) and by the lens that may be under it
// (Lens.fx).

// Tiles: slope of small waves (xy), light gathered on the bottom, foam (WaterPatterns.cs).
TEXTURE(WaterMap, Wrap, Linear, Linear)

float3 ShallowColor, DeepColor;
float3 Extinction;      // light lost per metre: red first, or the water's own colour's opposite
float4 WaterStyle;      // clarity (metres), strength of ripples, foam, flat colour steps (0 smooth)

// Light arriving under water, before what is in it colours it.
float3 WaterLight(float shadow) { return SunColor * (0.25 + 0.45 * shadow) + SkyAmbient * 0.8; }

// Two drifting nets of light; where both are bright is brightest, and neither is seen to slide.
float Caustics(float2 world, float below, float size, float blur)
{
    float2 at = (world + SunDirection.xz / max(SunDirection.y, 0.25) * below) / size;
    float a = tex2Dlod(WaterMapSampler, float4(at + Time * float2(0.021, 0.014), 0, blur)).b;
    float b = tex2Dlod(WaterMapSampler, float4(at.yx * 0.83 + Time * float2(-0.017, 0.019), 0, blur)).b;
    return min(a, b) * 4.0;
}
