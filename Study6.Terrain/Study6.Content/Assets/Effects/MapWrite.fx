// MapWrite.fx: a node's three maps, drawn from vertices, one per texel (NodeUploader.cs).
struct Texel
{
    float4 Position : POSITION0;
    float4 A : COLOR0;
    float4 B : COLOR1;
    float4 C : COLOR2;
};

struct Passed
{
    float4 Position : SV_Position;
    float4 A : TEXCOORD0;
    float4 B : TEXCOORD1;
    float4 C : TEXCOORD2;
};

struct Maps
{
    float4 A : SV_Target0;
    float4 B : SV_Target1;
    float4 C : SV_Target2;
};

Passed VSWrite(Texel vin)
{
    Passed vout;
    vout.Position = float4(vin.Position.xy, 0, 1);
    vout.A = vin.A;
    vout.B = vin.B;
    vout.C = vin.C;
    return vout;
}

Maps PSWrite(Passed pin)
{
    Maps maps;
    maps.A = pin.A;
    maps.B = pin.B;
    maps.C = pin.C;
    return maps;
}

technique Write { pass { VertexShader = compile vs_3_0 VSWrite(); PixelShader = compile ps_3_0 PSWrite(); } }
