using Microsoft.Xna.Framework;
using Study2.Game.Particles;

namespace Study2.Game.Vfx;

/// <summary>
/// Authored continuous fires: the toon campfire's particles (its flame is the mask-driven flame shader,
/// built in Game) and its counterpart as burning matter (<see cref="PyroStyle"/>).
/// </summary>
public static class CampfireDefinitions
{
    /// <summary>
    /// The toon campfire's particles around its flame-shader flame: a few bright embers and a slow, wide
    /// column of thin smoke drifting downwind. Emitters are relative to <paramref name="ground"/>, the
    /// centre of the logs at ground level.
    /// </summary>
    public static ParticleEmitter[] Toon(Vector3 ground) =>
    [
        // Embers.
        new ParticleEmitter
        {
            Position = ground + new Vector3(0, 0.75f, 0),
            Direction = Vector3.Up,
            Spread = 0.7f,
            Speed = new FloatCurve(3, 2),
            SpeedRandomness = 1,
            Size = new Vector2Curve(new Vector2(0.4f, 0.2f), new Vector2(0.1f, 0.05f)),
            SizeRandomness = new Vector2(0.05f, 0.05f),
            Color = new ColorCurve(new Color(255, 80, 60, 200)),
            ColorRandomness = new Color(10, 5, 5, 0),
            EdgeHardness = 0.75f,
            Lifetime = 1f,
            LifetimeRandomness = 0.25f,
            EmissionRate = 2,
            OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
        },
        // Smoke.
        new ParticleEmitter
        {
            Position = ground + new Vector3(0, 2.5f, 0),
            Direction = Vector3.Up,
            Spread = 0.5f,
            Speed = 0.5f,
            SpeedRandomness = 0.1f,
            RotationSpeedRandomness = 1f,
            WorldAcceleration = new Vector3(-0.2f, 0.05f, 0),
            Size = new Vector2Curve(new Vector2(2, 0.25f), new Vector2(8, 6)),
            SizeRandomness = new Vector2(0.5f, 0.25f),
            Color = new ColorCurve(
                new Color(35, 40, 40, 0),
                new ColorCurve.Key(0.2f, new Color(35, 40, 40, 30)),
                new ColorCurve.Key(0.5f, new Color(35, 40, 40, 60)),
                new Color(35, 40, 40, 0)
            ),
            ColorRandomness = new Color(2, 2, 2, 0),
            EdgeHardness = 0.4f,
            Lifetime = 8,
            LifetimeRandomness = 1,
            EmissionRate = 1,
            OrientationMode = ParticleOrientationMode.CameraFacing,
        },
    ];

    /// <summary>
    /// The incandescent fireball's burning puffs, held steady. Flames are born hot
    /// across the log bed, rise and stretch into tongues along their velocity, flicker in turbulence and
    /// cool as they climb, so their tips dim into soot; a faint lit smoke wisp carries on from the tip
    /// height, and glowing embers swirl up. Particle-built flames with a temperature/colour-over-life ramp
    /// are the standard campfire in Unity and Unreal (e.g. Unity's particle pack fires, Niagara fire).
    /// Emitters are relative to <paramref name="ground"/>, the centre of the logs at ground level.
    /// </summary>
    public static ParticleEmitter[] Pyro(Vector3 ground) =>
    [
        // Flames: velocity-aligned tongues (length along X), burning then cooling as they rise.
        PyroStyle.SoftSmoke(new ParticleEmitter
        {
            Position = ground + new Vector3(0f, 0.25f, 0f),
            Direction = Vector3.Up,
            Spread = 0.3f,
            ShapeRadius = 0.3f,                                // across the log bed, aimed up
            ShapeRing = true,
            Speed = new FloatCurve(2.0f, new FloatCurve.Key(0.5f, 2.8f), 1.8f),
            SpeedRandomness = 0.6f,
            Drag = 2f,
            WorldAcceleration = new Vector3(0f, 3f, 0f),       // buoyancy: they accelerate upward
            TurbulenceStrength = 7f,                           // the flicker: tongues sway and break
            TurbulenceFrequency = 0.9f,
            TurbulenceScrollSpeed = 1.5f,
            RadialPull = -1.2f,                                // drawn toward the middle by the rising air
            Size = new Vector2Curve(                           // X = length along velocity, Y = width: taper to a tip
                new Vector2(1.1f, 0.95f),                      // as tall as the toon flame (~2.5 u)
                new Vector2Curve.Key(0.35f, new Vector2(1.5f, 0.7f)),
                new Vector2Curve.Key(0.75f, new Vector2(1.0f, 0.3f)),
                new Vector2(0.5f, 0.1f)),                      // shrink to thin tips, so the fire ends in points
            SizeRandomness = new Vector2(0.4f, 0.2f),
            Color = new ColorCurve(                            // albedo and density; the fire is the glow on top
                new Color(PyroStyle.Soot, (byte)240),
                new ColorCurve.Key(0.6f, new Color(PyroStyle.Soot, (byte)200)),
                new ColorCurve.Key(0.85f, new Color(PyroStyle.Smoke, (byte)90)),
                new Color(PyroStyle.Smoke, (byte)0)),
            Lifetime = 0.85f,
            LifetimeRandomness = 0.25f,
            EmissionRate = 60f,
            SortOrder = 1,
            OrientationMode = ParticleOrientationMode.CameraFacingAxisLocked,
        }) with
        {
            Incandescence = 1.4f,
            HeatPalette = PyroStyle.Palette,
            Heat = new FloatCurve(1.0f, new FloatCurve.Key(0.35f, 0.7f), new FloatCurve.Key(0.75f, 0.2f), 0f), // hot base, cooling tips
            EdgeHardness = 0.3f,
            NoiseStrength = 0.65f,
            MaskBump = PyroStyle.SmokeBump,
            RotationRandomness = 0f,                           // keep the tongues aligned to their velocity
            AlignmentBias = 0.5f,                              // ...but upright: sway, don't lie down sideways
            VolumeNormalShape = VolumeNormalShape.Cylinder,     // one upright column of fire
            VolumeNormalRadius = 1f,
            VolumeNormalAmount = 0.6f,
        },

        // Smoke: a lit column continuing from the flame tips, bending downwind.
        PyroStyle.SoftSmoke(new ParticleEmitter
        {
            Position = ground + new Vector3(0f, 2.2f, 0f),
            Direction = Vector3.Up,
            Spread = 0.3f,
            Speed = new FloatCurve(1.2f, 0.8f),
            SpeedRandomness = 0.3f,
            Drag = 1f,
            // The breeze (-X, as on the toon campfire) builds with age, so the plume rises straight off the
            // flames, then bends gently and drifts downwind; buoyancy keeps it rising. The breeze alone sets
            // the direction: the turbulence is fine (cells well under the plume's width) and scrolls past
            // quickly, so it averages out into a waver along the plume rather than a steady push whose
            // direction would depend on where the fire stands.
            WorldAcceleration = new Vector3(-0.5f, 0.4f, 0f),
            TurbulenceStrength = 2.5f,
            TurbulenceFrequency = 1.6f,
            TurbulenceScrollSpeed = 1.5f,
            Size = new Vector2Curve(
                new Vector2(0.7f, 0.7f),
                new Vector2Curve.Key(0.3f, new Vector2(1.6f, 1.6f)),
                new Vector2(3.4f, 3.4f)),
            SizeRandomness = new Vector2(0.4f, 0.4f),
            Color = PyroStyle.SmokeColor(peakAlpha: 120, fadeIn: true), // fades in where the flame tips fade out
            Lifetime = 5.5f,                                   // long enough to carry the plume downwind
            LifetimeRandomness = 1f,
            EmissionRate = 7f,
            SortOrder = 0,
            OrientationMode = ParticleOrientationMode.CameraFacing,
        }) with { VolumeNormalAmount = 0f },

        // Embers: glowing motes swirling up out of the fire.
        new ParticleEmitter
        {
            Position = ground + new Vector3(0f, 0.5f, 0f),
            Direction = Vector3.Up,
            Spread = 0.9f,
            ShapeRadius = 0.25f,
            ShapeRing = true,
            Speed = new FloatCurve(2.5f, 0.4f),
            SpeedRandomness = 1f,
            Drag = 2f,
            WorldAcceleration = new Vector3(-0.2f, 1.5f, 0f),
            TurbulenceStrength = 8f,
            TurbulenceFrequency = 0.6f,
            TurbulenceScrollSpeed = 0.5f,
            Size = new Vector2Curve(new Vector2(0.08f, 0.08f), new Vector2(0.04f, 0.04f)),
            SizeRandomness = new Vector2(0.03f, 0.03f),
            Color = new ColorCurve(
                new Color(255, 220, 120, 255),
                new ColorCurve.Key(0.5f, new Color(255, 140, 60, 255)),
                new Color(230, 80, 40, 0)),
            EdgeHardness = 0.8f,
            Emissive = 1.3f,                                   // orange sparks; brighter bloomed to white
            Lifetime = 1.6f,
            LifetimeRandomness = 0.6f,
            EmissionRate = 7f,
            SortOrder = 2,
            OrientationMode = ParticleOrientationMode.CameraFacing,
        },
    ];
}
