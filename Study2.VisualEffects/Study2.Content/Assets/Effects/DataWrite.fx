// DataWrite.fx: writes values into float render targets, one texel per quad (GpuDataTarget.cs). The
// values are each quad's vertex data, passed straight through; the quad's corners are already in clip
// space. Used where a texture's contents change every frame: MonoGame's Texture2D.SetData waits for the
// GPU on desktop OpenGL (GL.Finish), but drawing into a render target does not.
#include "Macros.fxh"

struct VSInput
{
    float2 Position : POSITION0;
    float4 Value : TEXCOORD0;
};

struct VSOutput
{
    float4 Position : SV_Position;
    float4 Value : TEXCOORD0;
};

VSOutput VSDataWrite(VSInput vin)
{
    VSOutput vout;
    vout.Position = float4(vin.Position, 0.0, 1.0);
    vout.Value = vin.Value;
    return vout;
}

float4 PSDataWrite(VSOutput pin) : SV_Target0
{
    return pin.Value;
}

TECHNIQUE(DataWrite, VSDataWrite, PSDataWrite);
