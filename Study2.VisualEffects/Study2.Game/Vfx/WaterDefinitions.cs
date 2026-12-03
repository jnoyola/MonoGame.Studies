using System.Linq;
using Microsoft.Xna.Framework;
using Study2.Game.Particles;

namespace Study2.Game.Vfx;

/// <summary>
/// Authored water effects, as data that <see cref="BurstEffect"/> runs. Water reads as liquid by its
/// motion, glints, transmitted colour and Fresnel reflection rather than diffuse shading; aerated
/// (high-pressure) water shows white, so froth is lit whitewater.
/// </summary>
public static class WaterDefinitions
{
    // Water: narrow value range (mid blue to white) so bands read as soft shading, not cartoon outlines.
    private static readonly HeatPalette WaterPalette = new(
        new Color(104, 172, 218), new Color(142, 200, 234), new Color(188, 226, 246), new Color(238, 249, 255));

    // Airborne layers start a little above the trigger point (the ground).
    private static readonly Vector3 Lift = new(0f, 0.25f, 0f);

    // Height-to-normal strength of froth lumps.
    private const float FrothBump = 2.6f;

    private static Color WithAlpha(Color c, byte a) => new(c.R, c.G, c.B, a);

    /// <summary>
    /// Base motion for <see cref="WaterGeyser"/>: water erupts from the ground in a
    /// sustained vertical column, blooms outward at its crest and rains back down. Base spray and foam
    /// churn while it runs; ripples pulse out along the ground. Water's language versus an earth impact:
    /// tall and continuous instead of wide and chunky, droplets that vanish on contact instead of
    /// resting. Layers: 0 ripples, 1 foam, 2 column body, 3 column core, 4 crest, 5 rain, 6 base spray.
    /// </summary>
    private static BurstLayer[] BaseWaterLayers() =>
        [
            // Ripples: a ring every 0.4 s while the geyser runs.
            new BurstLayer(Ripple(new Vector2Curve(new Vector2(1.2f, 1.2f), new Vector2Curve.Key(0.3f, new Vector2(3.4f, 3.4f)), new Vector2(4.8f, 4.8f)),
                alpha: 200, lifetime: 1.1f), Count: 1, Cycles: 3, Interval: 0.4f),

            // Foam: a noisy white patch churning at the base for the life of the column.
            new BurstLayer(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = 0f,
                Speed = 0f,
                Size = new Vector2Curve(new Vector2(1.2f, 1.2f), new Vector2Curve.Key(0.2f, new Vector2(2.0f, 2.0f)), new Vector2(2.4f, 2.4f)),
                RotationRandomness = MathHelper.TwoPi,
                RotationSpeedRandomness = 1.5f,
                Color = new Color(255, 255, 255, 225),
                EdgeHardness = 0.95f,
                NoiseStrength = 1.0f,
                NoiseScale = 3.0f,
                Erosion = new FloatCurve(0.1f, new FloatCurve.Key(0.6f, 0.25f), 0.95f),
                HeatBands = true,
                HeatPalette = WaterPalette,
                Heat = new FloatCurve(1.0f, 0.7f),
                Lifetime = 0.6f,
                LifetimeRandomness = 0.2f,
                EmissionRate = 0,
                SortOrder = -1,
                OrientationMode = ParticleOrientationMode.WorldAligned,
                SoftDistance = 0f,                  // lies on the ground
            }, Count: 1, Cycles: 4, Interval: 0.22f),

            // Column body: streaks fired straight up every frame for 0.7 s, drawn as one flat tone
            // (single layer, no bands) so the column reads as one mass, not stacked ovals. Each rises
            // to ~4.5 u and falls back slightly outward, stretching into strands that erode away.
            new BurstLayer(Column(new Vector2(1.1f, 0.62f), new Vector2(1.0f, 0.46f), new Vector2(1.2f, 0.12f),
                new Color(112, 180, 224, 245), sortOrder: 3), Count: 2, Cycles: 42, Interval: 1f / 60f),
            // Column core: the same motion, narrower and pale, drawn over the body as its highlight.
            new BurstLayer(Column(new Vector2(0.9f, 0.26f), new Vector2(0.8f, 0.2f), new Vector2(0.9f, 0.05f),
                new Color(214, 240, 252, 245), sortOrder: 4), Count: 1, Cycles: 42, Interval: 1f / 60f),

            // Crest: water spilling outward from the top of the column and arcing down (fountain bloom).
            new BurstLayer(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = 2.2f,
                EmitFromConeEdge = true,
                ShapeRadius = 0.3f,
                Speed = 3.5f,
                SpeedRandomness = 2f,
                WorldAcceleration = new Vector3(0f, -20f, 0f),
                GroundCollision = true,
                CollisionLifetimeLoss = 1f,
                Size = new Vector2Curve(new Vector2(0.5f, 0.2f), new Vector2(0.7f, 0.14f)),
                SizeRandomness = new Vector2(0.2f, 0.05f),
                Color = new Color(168, 212, 240, 235),   // flat tone: bands on small pieces read as cartoon outlines
                EdgeHardness = 0.85f,
                SingleLayer = true,
                Lifetime = 1.2f,
                EmissionRate = 0,
                SortOrder = 4,
                OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
            }, Count: 3, Delay: 0.4f, Offset: new Vector3(0f, 4.3f, 0f), Cycles: 10, Interval: 0.04f),

            // Rain: loose droplets falling from the crest. Flat colour, no bands: small beads read as
            // water by tone and motion; outlines made them look like cartoon bubbles.
            new BurstLayer(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = 2.6f,
                Speed = 4f,
                SpeedRandomness = 5f,
                WorldAcceleration = new Vector3(0f, -24f, 0f),
                GroundCollision = true,
                CollisionLifetimeLoss = 1f,
                Size = new Vector2(0.16f, 0.09f),
                SizeRandomness = new Vector2(0.06f, 0.03f),
                Color = new Color(206, 232, 248, 220),
                EdgeHardness = 0.8f,
                Lifetime = 1.5f,
                EmissionRate = 0,
                SortOrder = 5,
                OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
            }, Count: 3, Delay: 0.45f, Offset: new Vector3(0f, 4.0f, 0f), Cycles: 14, Interval: 0.04f),

            // Base spray: short streaks kicked out low around the foot of the column while it runs.
            new BurstLayer(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = 2.3f,
                EmitFromConeEdge = true,
                ShapeRadius = 0.35f,
                Speed = 5f,
                SpeedRandomness = 2.5f,
                WorldAcceleration = new Vector3(0f, -22f, 0f),
                GroundCollision = true,
                CollisionLifetimeLoss = 1f,
                Size = new Vector2Curve(new Vector2(0.55f, 0.2f), new Vector2(0.35f, 0.1f)),
                SizeRandomness = new Vector2(0.2f, 0.05f),
                Color = new Color(168, 212, 240, 235),   // flat tone: bands on small pieces read as cartoon outlines
                EdgeHardness = 0.85f,
                SingleLayer = true,
                Lifetime = 0.6f,
                EmissionRate = 0,
                SortOrder = 2,
                OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
            }, Count: 3, Offset: Lift * 0.4f, Cycles: 30, Interval: 0.025f),
        ];

    /// <summary>
    /// Lit layers for <see cref="WaterGeyser"/>: the column is lit glossy water (transmitted blue, Fresnel sky
    /// reflection, sun glints) and the foam is lit whitewater.
    /// </summary>
    private static BurstLayer[] LitWaterLayers()
    {
        var layers = SoftenedWater();
        var foam = Whitewater(layers[1].Emitter, WithAlpha(new Color(246, 250, 252), 170), lit: true);
        foam.Specular = 0.3f;
        foam.Smoothness = 0.35f;
        foam.Transmission = 2.5f;
        foam.TransmissionAmbient = 0.5f;
        layers[1] = layers[1] with { Emitter = foam };
        // A defined outer body (a fast jet has a clear silhouette) with a soft inner highlight, so the
        // strands' edges don't show inside the column.
        layers[2] = layers[2] with { Emitter = Glossy(layers[2].Emitter, new Color(118, 172, 208, 235), edgeHardness: 0.85f) };
        layers[3] = layers[3] with { Emitter = Glossy(layers[3].Emitter, new Color(186, 218, 236, 160), edgeHardness: 0.5f) };
        return layers;
    }

    /// <summary>
    /// Water Geyser: a blast of water. High-pressure water is aerated, so it shows white: a
    /// violent onset (an overshooting burst and a froth ring blown out at the base), a fast lit column
    /// whitening toward its top, a froth head that rides the front up into a wide froth cap (which also
    /// covers the strands turning over at the apex), and dense spray.
    /// </summary>
    public static BurstEffectDefinition WaterGeyser()
    {
        var layers = LitWaterLayers().ToList();
        // 0 ripples, 1 foam, 2 column body, 3 column core, 4 crest, 5 rain, 6 base spray

        // Faster column, same height: 18 u/s against -36 reaches ~4.5 u in 0.5 s (was 15 / -24 in 0.63 s).
        // Strands whiten as they age, i.e. toward the top, where the water is most aerated.
        Color white = new(236, 244, 250, 235);
        for (int k = 2; k <= 3; ++k)
        {
            var e = layers[k].Emitter;
            e.Speed = 18f;
            e.SpeedRandomness = 1.2f;   // tight apex band (~4.2-4.8 u) so the froth can cover the turn-over
            e.WorldAcceleration = new Vector3(0f, -36f, 0f);
            var c = e.Color.Evaluate(0f);
            e.Color = new ColorCurve(c, new ColorCurve.Key(0.55f, WithAlpha(white, c.A)), WithAlpha(white, c.A));
            // Dissolve into the froth as they reach the apex (~0.5 s), mostly gone before they turn over;
            // the froth, crest spray and rain carry the collapse.
            e.Lifetime = 0.62f;
            e.Erosion = new FloatCurve(0f, new FloatCurve.Key(0.6f, 0.12f), 1.0f);
            layers[k] = layers[k] with { Emitter = e };
        }
        var crestSpray = layers[4].Emitter;
        crestSpray.ShapeRadius = 0.6f;                            // leaves from the cap's edge
        layers[4] = layers[4] with { Emitter = crestSpray, Count = 4, Delay = 0.3f };   // crest spray, from the earlier apex
        layers[5] = layers[5] with { Count = 5, Delay = 0.35f };  // rain
        layers[6] = layers[6] with { Count = 6 };                 // base spray

        layers.AddRange(
        [
            // Onset: fast white streaks overshooting the column on the first frames (the blast).
            new BurstLayer(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Direction = Vector3.Up,
                Spread = 0.35f,
                ShapeRadius = 0.2f,
                Speed = 22f,
                SpeedRandomness = 8f,
                WorldAcceleration = new Vector3(0f, -36f, 0f),
                GroundCollision = true,
                CollisionLifetimeLoss = 1f,
                Size = new Vector2Curve(new Vector2(1.0f, 0.14f), new Vector2(0.6f, 0.08f)),
                SizeRandomness = new Vector2(0.4f, 0.05f),
                Color = new ColorCurve(new Color(240, 248, 252, 230), new ColorCurve.Key(0.6f, new Color(240, 248, 252, 200)), new Color(240, 248, 252, 0)),
                EdgeHardness = 0.45f,
                Lifetime = 1.0f,
                LifetimeRandomness = 0.2f,
                EmissionRate = 0,
                SortOrder = 5,
                OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
            }, Count: 7, Cycles: 3, Interval: 1f / 60f),

            // Onset: a ring of froth blown out low around the base.
            new BurstLayer(Froth(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Color = Color.White,
                EmissionRate = 0,
                Direction = Vector3.Up,
                Spread = MathHelper.Pi,
                EmitFromConeEdge = true,
                ShapeRing = true,
                ShapeRadius = 0.35f,
                Speed = new FloatCurve(7f, new FloatCurve.Key(0.3f, 1f), 0.2f),
                SpeedRandomness = 2f,
                Size = new Vector2Curve(new Vector2(0.5f, 0.4f), new Vector2Curve.Key(0.3f, new Vector2(1.2f, 0.9f)), new Vector2(1.5f, 1.0f)),
                SizeRandomness = new Vector2(0.2f, 0.15f),
                Lifetime = 0.6f,
                LifetimeRandomness = 0.15f,
            }), Count: 12, Offset: new Vector3(0f, 0.2f, 0f)),

            // Froth head: rides the front of the column up (same launch and gravity), swelling, then
            // tumbles back through the falling water.
            new BurstLayer(Froth(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Color = Color.White,
                EmissionRate = 0,
                Direction = Vector3.Up,
                Spread = 0.25f,
                ShapeRadius = 0.2f,
                Speed = 18f,
                SpeedRandomness = 2f,
                WorldAcceleration = new Vector3(0f, -36f, 0f),
                TurbulenceStrength = 3f,
                TurbulenceFrequency = 0.6f,
                Size = new Vector2Curve(new Vector2(0.45f, 0.45f), new Vector2Curve.Key(0.5f, new Vector2(0.9f, 0.85f)), new Vector2(1.1f, 1.0f)),
                SizeRandomness = new Vector2(0.25f, 0.25f),
                Lifetime = 0.9f,
                LifetimeRandomness = 0.15f,
            }), Count: 4, Cycles: 5, Interval: 0.03f, Offset: new Vector3(0f, 0.3f, 0f)),

            // Crest froth (the cap): churning at the top while the column runs, over the strands turning
            // over. Wide: radius 0.6 with broad puffs. A non-ring ShapeRadius places puffs along their
            // mostly upward launch direction (a dome), so the offset is lowered to keep the cap seated
            // on the column top.
            new BurstLayer(Froth(new ParticleEmitter
            {
                Position = Vector3.Zero,
                Color = Color.White,
                EmissionRate = 0,
                Direction = Vector3.Up,
                Spread = 2.2f,
                ShapeRadius = 0.6f,
                Speed = new FloatCurve(2.5f, 0.3f),
                SpeedRandomness = 1.5f,
                WorldAcceleration = new Vector3(0f, -4f, 0f),
                TurbulenceStrength = 3f,
                TurbulenceFrequency = 0.6f,
                Size = new Vector2Curve(new Vector2(0.72f, 0.5f), new Vector2Curve.Key(0.4f, new Vector2(1.3f, 0.9f)), new Vector2(1.5f, 1.0f)),
                SizeRandomness = new Vector2(0.3f, 0.3f),
                Lifetime = 0.55f,
                LifetimeRandomness = 0.15f,
            }), Count: 4, Delay: 0.4f, Offset: new Vector3(0f, 4.32f, 0f), Cycles: 17, Interval: 0.04f),
        ]);
        return new BurstEffectDefinition
        {
            Name = "Water Geyser",
            Layers = [.. layers],
            Bounds = new BoundingBox(new Vector3(-3f, 0f, -3f), new Vector3(3f, 7.5f, 3f)),
        };
    }

    /// <summary>Lit whitewater froth: soft billowy puffs that stay white on the shadow side.</summary>
    private static ParticleEmitter Froth(ParticleEmitter e)
    {
        e = Whitewater(e, new Color(246, 250, 252, 180), lit: true);
        e.EdgeHardness = 0.4f;                 // wispy: spray and foam, not a solid cloud
        e.NoiseStrength = 0.7f;
        e.TransmissionAmbient = 0.5f;          // light through the froth keeps it white
        e.Erosion = new FloatCurve(0.05f, new FloatCurve.Key(0.5f, 0.2f), 0.9f);
        e.Drag = 2f;
        e.SortOrder = 6;
        e.OrientationMode = ParticleOrientationMode.CameraFacing;
        return e;
    }

    /// <summary><see cref="BaseWaterLayers"/> softened: a faint ripple, a brief foam churn
    /// spreading from the base, and soft pale spray. Same layer order.</summary>
    private static BurstLayer[] SoftenedWater()
    {
        var layers = BaseWaterLayers();
        var ripple = layers[0].Emitter;
        ripple.HeatBands = false;                                   // one faint ring, no drawn bands
        ripple.Color = new Color(196, 226, 246, 110);
        ripple.EdgeHardness = 0.7f;
        layers[0] = layers[0] with { Emitter = ripple };

        var foam = layers[1].Emitter;
        foam.OrientationMode = ParticleOrientationMode.CameraFacing;
        foam.Spread = MathHelper.Pi * 0.5f;
        foam.EmitFromConeEdge = true;                               // horizontal ring of directions
        foam.ShapeRadius = 0.3f;
        foam.Speed = new FloatCurve(3.5f, 0.3f);
        foam.Drag = 2f;
        foam.Size = new Vector2Curve(new Vector2(0.6f, 0.45f), new Vector2Curve.Key(0.3f, new Vector2(1.0f, 0.7f)), new Vector2(1.1f, 0.6f));
        foam.Lifetime = 0.45f;
        foam.LifetimeRandomness = 0.15f;
        foam.Erosion = new FloatCurve(0.05f, new FloatCurve.Key(0.4f, 0.2f), 0.9f);
        layers[1] = layers[1] with { Emitter = foam, Count = 3, Cycles = 9, Interval = 0.08f, Offset = Lift * 0.6f };

        // Spray (crest, rain, base): soft pale streaks; soft edges read as motion blur, not beads.
        foreach (var k in new[] { 4, 5, 6 })
        {
            var e = layers[k].Emitter;
            e.Color = new Color(226, 240, 248, k == 5 ? 200 : 215);
            e.EdgeHardness = 0.45f;
            layers[k] = layers[k] with { Emitter = e };
        }
        return layers;
    }

    private static ParticleEmitter SoftStrand(ParticleEmitter e, Color color, float edgeHardness)
    {
        e.HeatBands = false;
        e.SingleLayer = false;                                      // overlapping strands blend into one jet
        e.Color = color;
        e.EdgeHardness = edgeHardness;
        return e;
    }

    private static ParticleEmitter Glossy(ParticleEmitter e, Color albedo, float edgeHardness)
    {
        e = SoftStrand(e, albedo, edgeHardness);
        e.Lit = true;
        e.Reflectivity = 0.3f;
        e.Transmission = 1.5f;                                      // glows where the sun is behind it
        e.TransmissionAmbient = 0.4f;                               // light through the water keeps it bright
        e.Specular = 0.8f;
        e.Smoothness = 0.75f;
        // Shade the whole jet as one cylinder (one sun side, one rim, one glint stripe) instead of
        // each strand as its own bead.
        e.VolumeNormalShape = VolumeNormalShape.Cylinder;
        e.VolumeNormalRadius = 0.5f;
        e.VolumeNormalAmount = 0.85f;
        return e;
    }

    private static ParticleEmitter Whitewater(ParticleEmitter e, Color color, bool lit)
    {
        e.Lit = lit;
        e.HeatBands = false;
        e.SingleLayer = false;                                      // overlapping froth builds density
        e.Color = color;
        e.TextureAsset = "Masks/smoke_masks";
        e.TextureVariants = 4;                                      // a different silhouette per puff
        e.MaskBump = FrothBump;
        e.EdgeHardness = 0.6f;
        e.NoiseStrength = 0.4f;
        e.NoiseScale = 3.0f;
        e.RotationRandomness = MathHelper.TwoPi;
        e.SoftDistance = 0.3f;
        return e;
    }

    private static ParticleEmitter Column(Vector2 start, Vector2 middle, Vector2 end, Color color, int sortOrder) => new()
    {
        Position = Vector3.Zero,
        Direction = Vector3.Up,
        Spread = 0.12f,
        ShapeRadius = 0.15f,
        Speed = 15f,
        SpeedRandomness = 3f,
        WorldAcceleration = new Vector3(0f, -24f, 0f),
        GroundCollision = true,
        CollisionLifetimeLoss = 1f,
        Size = new Vector2Curve(start, new Vector2Curve.Key(0.45f, middle), end),
        SizeRandomness = new Vector2(0.25f, 0.06f),
        Color = color,
        EdgeHardness = 0.9f,
        SingleLayer = true,
        NoiseStrength = 0.3f,
        NoiseScale = 2.0f,
        Erosion = new FloatCurve(0f, new FloatCurve.Key(0.5f, 0.05f), 0.8f),
        Lifetime = 1.2f,
        EmissionRate = 0,
        SortOrder = sortOrder,
        OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
    };

    private static ParticleEmitter Ripple(Vector2Curve size, byte alpha, float lifetime) => new()
    {
        Position = Vector3.Zero,
        Direction = Vector3.Up,
        Spread = 0f,
        Speed = 0f,
        Size = size,
        RotationRandomness = MathHelper.TwoPi,
        TextureAsset = "Masks/ripple_mask",
        Color = new Color((byte)255, (byte)255, (byte)255, alpha),
        EdgeHardness = 0.95f,
        Erosion = new FloatCurve(0.15f, new FloatCurve.Key(0.5f, 0.55f), 0.95f),
        HeatBands = true,
        HeatPalette = WaterPalette,
        Heat = new FloatCurve(1.0f, 0.6f),
        Lifetime = lifetime,
        EmissionRate = 0,
        SortOrder = -2,
        OrientationMode = ParticleOrientationMode.WorldAligned,
        SoftDistance = 0f,                          // lies on the ground
    };
}
