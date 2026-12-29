// MapWrite.fx: a node's map, drawn from vertices, one per texel (NodeUploader.cs).
struct Texel
{
    float4 Position : POSITION0;
    float4 Shape : COLOR0;
};

struct Passed
{
    float4 Position : SV_Position;
    float4 Shape : TEXCOORD0;
};

Passed VSWrite(Texel vin)
{
    Passed vout;
    vout.Position = float4(vin.Position.xy, 0, 1);
    vout.Shape = vin.Shape;
    return vout;
}

float4 PSWrite(Passed pin) : SV_Target0
{
    return pin.Shape;
}

technique Write { pass { VertexShader = compile vs_3_0 VSWrite(); PixelShader = compile ps_3_0 PSWrite(); } }
