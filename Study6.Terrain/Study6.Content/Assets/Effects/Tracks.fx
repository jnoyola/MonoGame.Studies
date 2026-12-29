// Tracks.fx: presses footprints and ruts into the track map (TrackMap.cs), and draws soft particles.
#include "Common.fxh"

struct StampInput
{
    float4 Position : POSITION0;    // clip space
    float4 Color : COLOR0;
    float2 Uv : TEXCOORD0;          // -1..1 across the stamp
};

struct StampOutput
{
    float4 Position : SV_Position;
    float4 Color : TEXCOORD0;
    float2 Uv : TEXCOORD1;
};

StampOutput VSStamp(StampInput vin)
{
    StampOutput vout;
    vout.Position = vin.Position;
    vout.Color = vin.Color;
    vout.Uv = vin.Uv;
    return vout;
}

float4 PSStamp(StampOutput pin) : SV_Target0
{
    float edge = 1.0 - smoothstep(0.55, 1.0, length(pin.Uv));
    return float4(pin.Color.rrr * edge, 1);
}

struct PuffOutput
{
    float4 Position : SV_Position;
    float4 Color : TEXCOORD0;
    float3 Uv : TEXCOORD1;    // and its own number
    float3 Rel : TEXCOORD2;
    float4 Screen : TEXCOORD3;
};

PuffOutput VSPuff(StampInput vin)
{
    PuffOutput vout;
    vout.Position = mul(float4(vin.Position.xyz, 1), ViewProjection);
    vout.Color = vin.Color;
    vout.Uv = float3(vin.Uv, vin.Position.w);
    vout.Rel = vin.Position.xyz;
    vout.Screen = vout.Position;
    return vout;
}

TEXTURE(Behind, Clamp, Point, None)     // what is solid, distance in alpha

float4 PSPuff(PuffOutput pin) : SV_Target0
{
    float body = saturate(1.0 - dot(pin.Uv.xy, pin.Uv.xy));
    // Torn, each in its own way.
    body = saturate(body * 1.7 - tex2D(NoiseMapSampler, pin.Uv.xy * 0.11 + pin.Uv.z * float2(7.3, 3.1)).g * 1.1);
    float alpha = pin.Color.a * body * (Bands.x > 0.0 ? step(0.25, body) : body);
    alpha *= saturate(length(pin.Rel) * 0.4 - 0.4);      // not a wall across the lens
    float3 color = ToLinear(pin.Color.rgb) * (SunColor * 0.6 + SkyAmbient);
    return float4(ApplyFog(color, pin.Rel) * alpha, alpha);
}

// Over water the solids' depth is not at hand; their distance is, and makes the meeting soft besides.
float4 PSPuffOver(PuffOutput pin) : SV_Target0
{
    float2 uv = pin.Screen.xy / pin.Screen.w * float2(0.5, -0.5) + 0.5;
    return PSPuff(pin) * saturate((tex2Dlod(BehindSampler, float4(uv, 0, 0)).a - length(pin.Rel)) * 4.0);
}

TECHNIQUE(PuffOver, VSPuff, PSPuffOver)
TECHNIQUE(Stamp, VSStamp, PSStamp)
TECHNIQUE(Puff, VSPuff, PSPuff)
