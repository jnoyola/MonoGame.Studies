// Waves.fxh: the shape of the sea, the same sums as Sea.cs so that what floats rides what is drawn. Twelve Gerstner
// waves outside (Tessendorf's course notes, section 3), and breakers that follow the distance to the coast.
// Three registers each of: wave vectors x and z, heights, phases, and one over the distance each wave is gone at. In one
// array longer than a matrix: MonoGame lists arrays before matrices, the compiler the largest first.
float4 Waves[15];
#define WaveX(i) Waves[i]
#define WaveZ(i) Waves[3 + i]
#define WaveHeight(i) Waves[6 + i]
#define WavePhase(i) Waves[9 + i]
#define WaveFade(i) Waves[12 + i]
float4 SeaShape;                // sharpness, share lakes get, half the world, one over the depth waves are full in
float4 Breaking;                // height, phase at the shore, one over the period, lakes' slow lap
float4 SeaSets;                 // phases of the two envelopes that gather waves into sets; the wind's direction
float4 SeaLook;                 // whitecaps, how far crests lean over, one over the height of a high crest

struct Wave
{
    float3 Offset;
    float3 Normal;
    float Fold;             // how far a crest is drawn together: past a point it breaks
};

float BreakerBend(float2 world)
{
    return sin(dot(world, float2(0.021, 0.013))) * 0.2 + sin(dot(world, float2(-0.017, 0.037))) * 0.12;
}

// Which breaker is passing, and how much of it has. Waves slow down as the water shoals, so they crowd toward the
// shore: the time to reach it from a distance s over an even slope goes with the root of s.
float BreakerPhase(float2 world, float coast)
{
    return 2.9 * sqrt(max(coast, 0.0) + 0.6) * Breaking.z + Breaking.y + BreakerBend(world);
}

// How much of a breaker's height it has at a distance from the coast: high ones rise farther out.
float BreakerReach(float coast) { return 1.0 - smoothstep(24.0 + Breaking.x * 8.0, 70.0 + Breaking.x * 22.0, coast); }

float BreakerHeight(float2 world, float coast, float depth, float wave)
{
    float height = Breaking.x * (0.72 + 0.16 * sin(wave * 2.4 + dot(world, float2(0.031, -0.027))) + 0.18 * sin(wave * 4.1 + dot(world, float2(-0.083, 0.097))));
    return min(height * BreakerReach(coast), max(depth, 0.0) * 0.85);
}

// How far over a breaker is: from standing, where the water is deep for it, to pitching forward where it is not.
float BreakerTurn(float depth, float height) { return smoothstep(3.6, 1.9, depth / max(height + 0.12, 0.05)) * smoothstep(0.02, 0.25, height); }

// Waves come in sets, and no crest goes on for ever: slow envelopes along the wind and across it.
float SeaSet(float2 world)
{
    return 0.74 + 0.25 * sin(dot(world, float2(0.0091, 0.0058)) + SeaSets.x) + 0.25 * sin(dot(world, float2(-0.0067, 0.0131)) + SeaSets.y);
}

// coast: distance to it, and the direction away from it. sea: 1, or 0 for lakes and rivers.
Wave SeaWave(float2 world, float depth, float3 coast, float sea, float distance)
{
    float edge = saturate((SeaShape.z - max(abs(world.x), abs(world.y))) / 250.0);
    float share = max(sea * smoothstep(0.0, 70.0, coast.x) * edge * saturate(depth * SeaShape.w) * SeaSet(world), SeaShape.y * saturate(depth * 0.4) * edge);
    float3 offset = 0;
    float2 slope = 0;
    float3 bunch = 0;       // how the sideways offset changes: x along x, z along z, x along z
    float fold = 0;
    [unroll] for (int i = 0; i < 3; ++i)     // MojoShader has no indexed constants beside a swizzle
    {
        float4 at = world.x * WaveX(i) + world.y * WaveZ(i) + WavePhase(i);
        float4 high = WaveHeight(i) * share * saturate(2.0 - 2.0 * distance * WaveFade(i));
        float4 s, c;
        sincos(at, s, c);
        float4 steep = high * c;
        float4 k = sqrt(WaveX(i) * WaveX(i) + WaveZ(i) * WaveZ(i));
        float4 dx = WaveX(i) / k, dz = WaveZ(i) / k;
        offset += float3(dot(steep, dx), dot(high, s), dot(steep, dz));
        slope += float2(dot(steep, WaveX(i)), dot(steep, WaveZ(i)));
        float4 tight = high * s;
        bunch += float3(dot(tight, WaveX(i) * dx), dot(tight, WaveZ(i) * dz), dot(tight, WaveX(i) * dz));
        // Foam stays behind on the back of the wave that made it.
        fold += dot(high * k, max(s, 0.85 * sin(at + 0.8)));
    }
    offset.xz *= SeaShape.x;
    bunch *= -SeaShape.x;
    // The wind pushes crests over, the higher the farther.
    float over = max(offset.y, 0.0);
    offset.xz += SeaSets.zw * SeaLook.y * over * over;
    float2 push = SeaSets.zw * 2.0 * SeaLook.y * over;

    float near = saturate(2.0 - distance / 260.0) * edge;
    float phase = BreakerPhase(world, coast.x);
    float whole = floor(phase);
    float t = phase - whole;
    float crest = BreakerHeight(world, coast.x, depth, whole) * sea * near;
    float back = 1.0 - (t - 0.14) / 0.86;
    float front = saturate(t / 0.14);
    float shape = t < 0.14 ? front * front * (3.0 - 2.0 * front) : back * back;
    float change = t < 0.14 ? 6.0 * front * (1.0 - front) / 0.14 : -2.0 * back / 0.86;
    float along = crest * change * 1.45 / sqrt(max(coast.x, 0.0) + 0.6) * Breaking.z;       // slope, away from the coast
    float curl = BreakerTurn(depth, crest) * 1.15;
    offset.y += crest * (shape - 0.3);
    offset.xz -= coast.yz * curl * crest * shape * shape * shape;
    slope += coast.yz * along;
    float pitch = -curl * 3.0 * shape * shape * along;

    // At the water's edge each one runs up the sand and draws back. The highest have spent themselves farther out.
    float home = frac(BreakerPhase(world, 0.0) - 0.05);
    float run = smoothstep(0.0, 0.22, home) * (1.0 - smoothstep(0.25, 1.0, home));
    float lap = sin(Breaking.w + dot(world, float2(0.043, 0.061))) * 0.03;
    offset.y += lerp(lap, (run - 0.4) * min(Breaking.x, 3.4) * 0.3, sea) * saturate(1.0 - abs(depth) * 1.2) * near;

    float3 px = float3(1.0 + bunch.x + push.x * slope.x + coast.y * coast.y * pitch, slope.x, bunch.z + push.y * slope.x + coast.y * coast.z * pitch);
    float3 pz = float3(bunch.z + push.x * slope.y + coast.y * coast.z * pitch, slope.y, 1.0 + bunch.y + push.y * slope.y + coast.z * coast.z * pitch);
    Wave wave;
    wave.Offset = offset;
    wave.Normal = normalize(cross(pz, px) + float3(0, 1e-3, 0));
    wave.Fold = fold;
    return wave;
}
