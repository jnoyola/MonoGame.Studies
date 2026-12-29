// Wipe.fx: clears part of a shadow atlas by drawing: nothing there, at the far end of its depth.
struct WipeOutput
{
    float4 Position : SV_Position;
};

WipeOutput VSWipe(float4 position : POSITION0)
{
    WipeOutput vout;
    vout.Position = float4(position.xy, 1, 1);
    return vout;
}

float4 PSWipe() : SV_Target0 { return 1; }

technique Wipe { pass { VertexShader = compile vs_3_0 VSWipe(); PixelShader = compile ps_3_0 PSWipe(); } }
