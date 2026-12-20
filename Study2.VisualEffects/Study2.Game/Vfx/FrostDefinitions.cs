using Microsoft.Xna.Framework;
using Study2.Game.Particles;

namespace Study2.Game.Vfx;

/// <summary>Frost effects: translucent faceted ice, cold mist and hoarfrost.</summary>
public static class FrostDefinitions
{
    // Airborne layers start a little above the trigger point (the ground).
    private static readonly Vector3 Lift = new(0f, 0.25f, 0f);

    // Ice is a pale, slightly saturated blue (it transmits blue); cold mist and frost are near white with
    // a cool cast, so the light, not the albedo, shapes them.
    private static readonly Color IceAlbedo = new(168, 212, 238);
    private static readonly Color MistAlbedo = new(226, 238, 248);
    private static readonly Color FrostAlbedo = new(220, 238, 250);

    // Timing: the spikes erupt in ~0.08 s, hold, then break up over ~0.16 s as shards burst off them;
    // fixed durations, so the hold length doesn't slow the erupt or the break-up. The whole nova fits
    // the showcase's 3 s cycle.
    private const float SpikeLife = 2.2f;
    private const float SpikeErupt = 0.08f;
    private const float SpikeBreak = 0.16f;
    private const float Shatter = SpikeLife - 0.1f;          // shards burst as the rings break up
    private const float FrostLife = 2.9f;                    // the frost outlasts the ice, then fades

    /// <summary>
    /// Frost Nova: a burst of cold from the caster's feet. A pale flash, a ring and a low wave of mist
    /// race out along the ground, hoarfrost spreads behind them, and translucent ice spikes erupt in an
    /// outward wave; they hold while cold fog wafts off them and drifts out along the ground, then
    /// shatter into tumbling shards. Cf. ARPG frost novas (Diablo, World of Warcraft, Path of Exile)
    /// and League of Legends' Ring of Frost: a fast radial read, then a frozen beat.
    /// </summary>
    public static BurstEffectDefinition FrostNova() => new()
    {
        Name = "Frost Nova",
        Bounds = new BoundingBox(new Vector3(-4.5f, 0f, -4.5f), new Vector3(4.5f, 2f, 4.5f)),
        // Hoarfrost: a gradient mask (bright = freezes first) spreads the frost outward behind the wave in
        // ~0.3 s, outlasts the ice, then fades as a whole: melting back from the rim read as the mark
        // retracting.
        Decals =
        [
            new DecalLayer
            {
                Mask = "Masks/frost_mask",
                Size = new Vector2(7.2f, 7.2f),
                // Translucent, so the ground shows through; holds, then fades over the last ~45%.
                Color = new ColorCurve(new Color(FrostAlbedo, (byte)165), new ColorCurve.Key(0.55f, new Color(FrostAlbedo, (byte)165)), new Color(FrostAlbedo, (byte)0)),
                EdgeHardness = 0.85f,
                Erosion = new FloatCurve(1.0f, new FloatCurve.Key(0.3f / FrostLife, 0.1f), 0.12f),
                Lifetime = FrostLife,
            },
        ],
        Layers =
        [
            // Shock ring: the leading edge of the nova, out to ~3.5 u in 0.2 s; a thin rim, not a disc.
            new BurstLayer(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = 0f,
                Speed = 0f,
                Size = new Vector2Curve(new Vector2(1.0f, 1.0f), new Vector2Curve.Key(0.4f, new Vector2(6.0f, 6.0f)), new Vector2(7.4f, 7.4f)),
                RotationRandomness = MathHelper.TwoPi,
                TextureAsset = "Masks/ripple_mask",
                Color = new ColorCurve(new Color(MistAlbedo, (byte)150), new Color(MistAlbedo, (byte)0)),
                EdgeHardness = 0.95f,
                Erosion = new FloatCurve(0.6f, new FloatCurve.Key(0.4f, 0.78f), 0.97f),
                Lifetime = 0.45f,
                EmissionRate = 0,
                SortOrder = -2,
                OrientationMode = ParticleOrientationMode.WorldAligned,
                SoftDistance = 0f,                  // lies on the ground
            }, Count: 1),

            // Flash: a flattened cold burst on the cast frame.
            new BurstLayer(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = 0f,
                Speed = 0f,
                Size = new Vector2Curve(new Vector2(1.6f, 0.7f), new Vector2(4.2f, 1.2f)),
                Color = new ColorCurve(new Color(236, 246, 255, 230), new Color(236, 246, 255, 0)),
                EdgeHardness = 0.55f,
                Lifetime = 0.12f,
                EmissionRate = 0,
                SortOrder = 6,
                OrientationMode = ParticleOrientationMode.CameraFacing,
            }, Count: 1, Offset: Lift),

            // Mist wave: cold air is dense, so it races out flat and low and sinks, unlike the Earth
            // Slam's billowing dust. Wider than tall.
            new BurstLayer(SoftGas.Dust(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = MathHelper.Pi,
                EmitFromConeEdge = true,
                ShapeRadius = 0.4f,
                Speed = new FloatCurve(15f, new FloatCurve.Key(0.2f, 2.5f), 0.3f),
                SpeedRandomness = 5f,
                Drag = 3f,
                WorldAcceleration = new Vector3(0f, -0.4f, 0f),
                TurbulenceStrength = 3f,
                TurbulenceFrequency = 0.4f,
                TurbulenceScrollSpeed = 0.3f,
                Size = new Vector2Curve(new Vector2(0.6f, 0.4f), new Vector2Curve.Key(0.25f, new Vector2(1.5f, 0.85f)), new Vector2(2.2f, 1.1f)),
                SizeRandomness = new Vector2(0.4f, 0.2f),
                Lifetime = 1.3f,
                LifetimeRandomness = 0.4f,
                EmissionRate = 0,
                SortOrder = 1,
                OrientationMode = ParticleOrientationMode.CameraFacing,
                Color = FadeCurve(MistAlbedo, 200, 0.4f, 150),
            }, SoftGas.DustEdge) with { TransmissionAmbient = 0.25f, VolumeNormalRadius = 3.5f }, Count: 36, Offset: Lift * 0.6f),

            // Ice spikes: three rings erupting outward with the wave (~16 u/s).
            SpikeRing(1.3f, 8, new Vector2(0.7f, 0.7f), delay: 0.04f),   // leaves the caster a clear circle
            SpikeRing(1.9f, 11, new Vector2(0.95f, 1.0f), delay: 0.09f),
            SpikeRing(2.8f, 15, new Vector2(0.8f, 0.8f), delay: 0.15f),

            // Cold fog wafting off each spike ring while the ice holds.
            FrostFog(1.3f),
            FrostFog(1.9f),
            FrostFog(2.8f),

            // Shatter: as the spikes break up, small ice shards burst off them and tumble.
            new BurstLayer(Ice(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = 1.8f,
                ShapeRadius = 1.9f,
                ShapeRing = true,
                Speed = 5f,
                SpeedRandomness = 4f,
                WorldAcceleration = new Vector3(0f, -24f, 0f),
                GroundCollision = true,
                GroundHeight = 0f,
                Size = new Vector2Curve(new Vector2(0.24f, 0.24f), new Vector2Curve.Key(0.7f, new Vector2(0.24f, 0.24f)), Vector2.Zero),
                SizeScaleRandomness = 0.8f,
                RotationRandomness = MathHelper.Pi,
                RotationSpeedRandomness = 18f,
                Lifetime = 0.9f,
                LifetimeRandomness = 0.3f,
                EmissionRate = 0,
                SortOrder = 5,
                OrientationMode = ParticleOrientationMode.CameraFacing,
                Color = Color.White,
            }, alpha: 255), Count: 40, Delay: Shatter, Offset: Lift * 1.5f),

            // Lingering cold: faint, flat mist hanging over the frost after the wave.
            new BurstLayer(SoftGas.Dust(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = MathHelper.Pi,
                EmitFromConeEdge = true,
                ShapeRadius = 2.0f,
                Speed = new FloatCurve(0.8f, 0.1f),
                SpeedRandomness = 0.5f,
                Drag = 2f,
                WorldAcceleration = new Vector3(0f, -0.2f, 0f),
                TurbulenceStrength = 1.5f,
                TurbulenceFrequency = 0.3f,
                TurbulenceScrollSpeed = 0.2f,
                Size = new Vector2Curve(new Vector2(1.4f, 0.7f), new Vector2(3.0f, 1.2f)),
                SizeRandomness = new Vector2(0.6f, 0.3f),
                Lifetime = 2.4f,
                LifetimeRandomness = 0.5f,
                EmissionRate = 0,
                SortOrder = 0,
                OrientationMode = ParticleOrientationMode.CameraFacing,
                Color = new ColorCurve(WithAlpha(MistAlbedo, 0), new ColorCurve.Key(0.25f, WithAlpha(MistAlbedo, 90)), WithAlpha(MistAlbedo, 0)),
            }, SoftGas.DustEdge * 0.8f) with { TransmissionAmbient = 0.25f, VolumeNormalRadius = 3.5f }, Count: 14, Delay: 0.15f, Offset: Lift * 0.6f),
        ],
    };

    /// <summary>
    /// Translucent faceted ice: solids are faceted and lit; ice adds sky reflection toward grazing facets,
    /// a key-light glint that flashes whole facets, and light transmitted through it.
    /// </summary>
    private static ParticleEmitter Ice(ParticleEmitter e, byte alpha)
    {
        e.MeshAsset = "Models/ice";
        e.Lit = true;
        e.Color = WithAlpha(IceAlbedo, alpha);
        e.Reflectivity = 0.35f;
        e.Specular = 1.2f;
        e.Smoothness = 0.7f;
        e.Transmission = 1.5f;
        e.TransmissionAmbient = 0.3f;
        return e;
    }

    /// <summary>One ring of ice spikes at <paramref name="radius"/>, aimed up and leaning outward.</summary>
    private static BurstLayer SpikeRing(float radius, int count, Vector2 size, float delay) => new(Ice(new ParticleEmitter
    {
        Position = Vector3.Zero,
        Direction = Vector3.Up,
        Spread = 1.0f,                     // lean 0..29 degrees from vertical, always outward
        ShapeRadius = radius,
        ShapeRing = true,
        Speed = 0f,
        MeshOrientation = MeshOrientation.AlongDirection,
        MeshPivot = new Vector3(0f, 0.42f, 0f),                     // base slightly below the ground
        // Erupt slightly oversized, settle while holding, then break up (shards take over).
        Size = new Vector2Curve(Vector2.Zero,
            new Vector2Curve.Key(SpikeErupt / SpikeLife, size * 1.1f),
            new Vector2Curve.Key(1f - SpikeBreak / SpikeLife, size),
            Vector2.Zero),
        SizeScaleRandomness = 0.6f,
        RotationRandomness = MathHelper.TwoPi,                      // roll, so facets catch the light differently
        Lifetime = SpikeLife,
        LifetimeRandomness = 0.2f,
        EmissionRate = 0,
        SortOrder = 4,
        TranslucentMesh = true,                                     // translucent; convex, so no single layer
        OrientationMode = ParticleOrientationMode.CameraFacing,
        Color = Color.White,
    }, alpha: 215), Count: count, Delay: delay);

    /// <summary>
    /// Cold fog wafting off a ring of ice spikes while they hold. Cold air is denser than the air around
    /// it, so the fog only moves down: it drifts slowly off the ice (terminal ~0.45 u/s), aimed outward
    /// (<see cref="ParticleEmitter.ShapeRing"/> aims each patch at its own azimuth), and keeps drifting
    /// ~0.7 u out along the ground, flattening as it spreads. Few, very large, nearly shapeless patches
    /// (soft edges, little lumpy shading or noise) overlap into one low bank, and each fades from early
    /// on so it gives way to the newer ones behind it. Cf. dry-ice / ground-fog sprites in Unity and Unreal.
    /// </summary>
    private static BurstLayer FrostFog(float radius)
    {
        var e = SoftGas.Dust(new ParticleEmitter
        {
            Position = Vector3.Zero,
            Direction = -Vector3.Up,
            Spread = 2.4f,                                       // up to ~69 degrees from straight down, outward
            ShapeRadius = radius,
            ShapeRing = true,
            Speed = 0.7f,
            SpeedRandomness = 0.3f,
            Drag = 0.9f,
            WorldAcceleration = new Vector3(0f, -0.4f, 0f),     // terminal ~0.45 u/s down: wafts, doesn't drop
            GroundCollision = true,
            GroundHeight = 0.35f,                                // lies on the ground, its lower part soft-faded into it
            TurbulenceStrength = 0.5f,
            TurbulenceFrequency = 0.6f,
            TurbulenceScrollSpeed = 0.25f,
            // Wide and low, flattening gradually over its life rather than squashing on landing.
            Size = new Vector2Curve(new Vector2(1.4f, 0.8f), new Vector2Curve.Key(0.5f, new Vector2(3.0f, 0.8f)), new Vector2(4.4f, 0.6f)),
            SizeRandomness = new Vector2(0.6f, 0.2f),
            Lifetime = 2.8f,
            LifetimeRandomness = 0.4f,
            EmissionRate = 0,
            SortOrder = 3,
            OrientationMode = ParticleOrientationMode.CameraFacing,
            Color = new ColorCurve(WithAlpha(MistAlbedo, 0), new ColorCurve.Key(0.2f, WithAlpha(MistAlbedo, 95)), new ColorCurve.Key(0.45f, WithAlpha(MistAlbedo, 70)), WithAlpha(MistAlbedo, 0)),
        }, SoftGas.DustEdge * 0.25f);                            // very soft edges
        e.RotationRandomness = 0.15f;                            // wide patches stay level, or they read as diagonal smears
        e.MaskBump = 0.6f;                                       // little lumpy shading: fog, not clouds
        e.NoiseStrength = 0.25f;
        e.Erosion = new FloatCurve(0.02f, new FloatCurve.Key(0.5f, 0.06f), 0.3f);
        e.SoftDistance = 0.3f;
        e.TransmissionAmbient = 0.5f;
        e.VolumeNormalRadius = 3.5f;
        e.VolumeNormalAmount = 0.4f;                             // more shaded the camera-side fog grey on grey
        return new BurstLayer(e, Count: 1, Delay: 0.2f, Offset: Lift * 2.8f,
            Cycles: (int)((Shatter - 0.4f) / 0.22f), Interval: 0.22f);
    }

    private static Color WithAlpha(Color c, byte a) => new(c.R, c.G, c.B, a);

    private static ColorCurve FadeCurve(Color albedo, byte start, float keyTime, byte keyAlpha) => new(
        WithAlpha(albedo, start), new ColorCurve.Key(keyTime, WithAlpha(albedo, keyAlpha)), WithAlpha(albedo, 0));
}
