using Microsoft.Xna.Framework;
using Study2.Game.Spells;

namespace Study2.Game;

/// <summary>
/// The testbed's view: the overview and the close-ups of each showcase effect, cycled with C, or the one
/// view of the crowd while it plays.
/// </summary>
internal sealed class Camera
{
    private enum Mode
    {
        /// <summary>The gameplay camera: the whole scene from above and behind.</summary>
        Overview,
        /// <summary>Beside the toon fireball as it flies; after impact it frames the explosion.</summary>
        ToonFireball,
        /// <summary>Fixed beside the toon fireball's target: the trail flies into frame and the explosion plays out.</summary>
        ToonImpact,
        /// <summary>Close-up of the toon campfire.</summary>
        ToonCampfire,
        /// <summary>The same three views of the incandescent fireball and campfire.</summary>
        PyroFireball,
        PyroImpact,
        PyroCampfire,
        /// <summary>The water geyser, framed whole from the front-right.</summary>
        Geyser,
        /// <summary>Arcane Blink, framed head-on so the departure and arrival read left to right.</summary>
        Blink,
        /// <summary>Earth Slam, framed whole from the front and a little above, so the crack reads.</summary>
        EarthSlam,
        /// <summary>Frost Nova, framed whole from the same high angle.</summary>
        FrostNova,
        /// <summary>Magic Missile from behind and beside the caster, framing the whole flight.</summary>
        MagicMissile,
        /// <summary>Chain Lightning from the same angle, framing the whole chain.</summary>
        ChainLightning,
    }

    private const int ModeCount = 13;

    public const float NearPlane = 0.1f;
    public const float FarPlane = 500f;
    public static readonly float FieldOfView = MathHelper.ToRadians(45);

    // Stage 2.1's overview direction (from (0, 7, -17) toward (0, 1.5, 0)), pulled back along it to
    // frame both rows, and slid so the effects' combined extent over a cycle sits centred on screen
    // (the incoming fireball lanes run off the left edge by design).
    private static readonly Vector3 OverviewTarget = new(-16f, 2.7f, 3.55f);
    private static readonly Vector3 OverviewPosition = OverviewTarget + Vector3.Normalize(new Vector3(0f, 5.5f, -17f)) * 41f;

    /// <summary>Height above the ground the crowd's framing leaves room for: most effects stay under it.</summary>
    private const float CrowdEffectHeight = 4f;

    /// <summary>Fraction of the screen's half-width and half-height the crowd's framing may use.</summary>
    private const float CrowdScreenFill = 0.94f;

    private Mode _mode = Mode.Overview;
    private Vector3 _crowdPosition;
    private Vector3 _crowdTarget;

    public Vector3 Position { get; private set; }
    public Matrix View { get; private set; }
    public Matrix Projection { get; private set; }

    /// <summary>The current camera, in the order C cycles through them; 0 is the overview.</summary>
    public int Index => (int)_mode;

    /// <summary>The next camera (C).</summary>
    public void Next() => _mode = (Mode)(((int)_mode + 1) % ModeCount);

    /// <summary>The projection for the screen's shape, and the crowd's view, which depends on it (at load).</summary>
    public void Initialize(float aspectRatio, Testbed testbed)
    {
        Projection = Matrix.CreatePerspectiveFieldOfView(FieldOfView, aspectRatio, NearPlane, FarPlane);
        FrameCrowd(testbed);
    }

    /// <summary>Places the camera for the current mode; the chase cameras follow their fireball every frame.</summary>
    public void Place(Testbed testbed)
    {
        Vector3 target;
        if (testbed.CrowdShown)
        {
            // The crowd has one view, framing it whole.
            Position = _crowdPosition;
            View = Matrix.CreateLookAt(Position, _crowdTarget, Vector3.Up);
            return;
        }
        switch (_mode)
        {
            case Mode.ToonFireball:
                ChaseCamera(testbed.ShowcaseFireball(ShowcaseEffect.ToonFireball), Testbed.ToonFireballStart, Testbed.ToonFireballTarget, out target);
                break;
            case Mode.PyroFireball:
                ChaseCamera(testbed.ShowcaseFireball(ShowcaseEffect.PyroFireball), Testbed.PyroFireballStart, Testbed.PyroFireballTarget, out target);
                break;
            case Mode.ToonImpact:
                ImpactCamera(Testbed.ToonFireballStart, Testbed.ToonFireballTarget, out target);
                break;
            case Mode.PyroImpact:
                ImpactCamera(Testbed.PyroFireballStart, Testbed.PyroFireballTarget, out target);
                break;
            case Mode.ToonCampfire:
                CampfireCamera(Testbed.ToonCampfirePosition, out target);
                break;
            case Mode.PyroCampfire:
                CampfireCamera(Testbed.PyroCampfirePosition, out target);
                break;
            case Mode.Geyser:
                target = Testbed.GeyserPosition + new Vector3(0f, 3.6f, 0f);
                // From the front-right, so the blink in front of it stays out of the shot.
                Position = target + Vector3.Normalize(new Vector3(-1f, 0.1f, -1f)) * 12.5f;
                break;
            case Mode.Blink:
                target = Testbed.BlinkPosition + new Vector3(1f, 1.1f, 0f);   // between the departure (+2 u) and the arrival
                Position = target + Vector3.Normalize(new Vector3(0f, 0.15f, -1f)) * 5.5f;
                break;
            case Mode.EarthSlam:
                target = Testbed.EarthSlamPosition + new Vector3(0f, 1.0f, 0f);
                Position = target + Vector3.Normalize(new Vector3(0f, 7f, -8f)) * 11f;
                break;
            case Mode.FrostNova:
                target = Testbed.FrostNovaPosition + new Vector3(0f, 0.8f, 0f);
                Position = target + Vector3.Normalize(new Vector3(0f, 7f, -8f)) * 11f;
                break;
            case Mode.MagicMissile:
                MissileCamera(Testbed.MagicMissileStart, Testbed.MagicMissileTarget, out target);
                break;
            case Mode.ChainLightning:
                // Centred on the whole chain, caster and targets.
                var chain = Testbed.ChainLightningTargets;
                target = (Testbed.ChainLightningStart + chain[0] + chain[1] + chain[2]) / 4f + new Vector3(0f, 0.8f, 0f);
                Position = target + Vector3.Normalize(new Vector3(0.6f, 0.45f, -1f)) * 15f;
                break;
            default:
                Position = OverviewPosition;
                target = OverviewTarget;
                break;
        }
        View = Matrix.CreateLookAt(Position, target, Vector3.Up);
    }

    /// <summary>Beside the fireball in flight, on the camera's side of its lane; after impact it frames the explosion.</summary>
    private void ChaseCamera(ProjectileEffect? fireball, Vector3 start, Vector3 end, out Vector3 target)
    {
        // Before the first launch (or while it isn't playing), wait at the start of the lane, aimed down it.
        var launched = fireball is not null && fireball.Target != fireball.Start;
        var p = launched ? fireball!.HeadPosition : start;
        var dir = Vector3.Normalize(end - start);
        Position = p + LaneSide(dir) * 8f + Vector3.Up * 1.5f;
        target = !launched || fireball!.InFlight ? p - dir * 1.5f : p + dir * 1.0f + Vector3.Up * 1.0f;
    }

    /// <summary>Fixed beside the target, so the trail flies into frame and the explosion plays against a still background.</summary>
    private void ImpactCamera(Vector3 start, Vector3 end, out Vector3 target)
    {
        var lane = Vector3.Normalize(end - start);
        target = end - lane * 1.0f + Vector3.Up * 2.0f;
        Position = target + LaneSide(lane) * 10f + Vector3.Up * 0.5f;
    }

    /// <summary>Behind and beside the caster, framing the whole flight.</summary>
    private void MissileCamera(Vector3 start, Vector3 end, out Vector3 target)
    {
        target = 0.5f * (start + end) + new Vector3(0f, 0.8f, 0f);
        Position = target + Vector3.Normalize(new Vector3(0.6f, 0.45f, -1f)) * 14f;
    }

    private void CampfireCamera(Vector3 campfire, out Vector3 target)
    {
        // Far enough back to frame the whole fire: logs, flames and the smoke column above them.
        Position = campfire + new Vector3(0f, 2.4f, 0f) + Vector3.Normalize(new Vector3(8, 0, -32)) * 8f;
        target = campfire + new Vector3(0f, 2.2f, 0f);
    }

    /// <summary>The side of a lane that faces the overview camera (toward -Z), so close-ups match the overview's view.</summary>
    private static Vector3 LaneSide(Vector3 lane)
    {
        var side = Vector3.Normalize(Vector3.Cross(lane, Vector3.Up));
        return side.Z > 0f ? -side : side;
    }

    /// <summary>
    /// Frames the whole crowd grid, the same view at every crowd size (smaller crowds fill its centre), so
    /// sizes compare like for like. From the front, about 37 degrees down (steeper than Study 1's 25, so
    /// the wide patch fills more of the screen's height): the closest view that fits the patch's corner
    /// cells, with room for the effects above them, inside the screen, centred. Under perspective
    /// the near corners spread widest, so the fit projects the patch's bounding box through the real
    /// camera rather than sizing by the patch's width (a zoom-to-fit, as editors frame a selection:
    /// Unity's Frame Selected, Unreal's Focus).
    /// </summary>
    private void FrameCrowd(Testbed testbed)
    {
        testbed.CrowdBounds(out var min, out var max);
        Span<Vector3> corners = stackalloc Vector3[8];
        for (int c = 0; c < 8; ++c)
            corners[c] = new Vector3((c & 1) == 0 ? min.X : max.X, (c & 2) == 0 ? 0f : CrowdEffectHeight, (c & 4) == 0 ? min.Z : max.Z);

        var direction = Vector3.Normalize(new Vector3(0f, 30f, -40f));   // about 37 degrees down
        var target = (min + max) * 0.5f;
        var distance = 0f;
        // The closest distance that fits, then a pan along the screen's vertical to centre the box; the pan
        // changes the fit slightly, so a few rounds.
        for (int round = 0; round < 4; ++round)
        {
            float near = 1f, far = 2000f;
            for (int step = 0; step < 32; ++step)
            {
                var mid = 0.5f * (near + far);
                if (ScreenExtent(corners, target, direction, mid, out _, out _))
                    far = mid;
                else
                    near = mid;
            }
            distance = far;
            ScreenExtent(corners, target, direction, distance, out var yMin, out var yMax);
            var view = Matrix.CreateLookAt(target + direction * distance, target, Vector3.Up);
            target += Matrix.Invert(view).Up * (0.5f * (yMin + yMax) * distance * MathF.Tan(FieldOfView * 0.5f));
        }
        _crowdTarget = target;
        _crowdPosition = target + direction * distance;
    }

    /// <summary>
    /// Whether <paramref name="points"/> fit the screen, seen from <paramref name="distance"/> along
    /// <paramref name="direction"/> from <paramref name="target"/>: within the fill across, and no taller
    /// than it (a vertical pan centres them); with their vertical extent in normalized device coordinates.
    /// </summary>
    private bool ScreenExtent(ReadOnlySpan<Vector3> points, Vector3 target, Vector3 direction, float distance, out float yMin, out float yMax)
    {
        var viewProjection = Matrix.CreateLookAt(target + direction * distance, target, Vector3.Up) * Projection;
        var x = 0f;
        yMin = float.MaxValue;
        yMax = float.MinValue;
        foreach (var p in points)
        {
            var clip = Vector4.Transform(new Vector4(p, 1f), viewProjection);
            if (clip.W <= NearPlane)
                return false;
            x = MathF.Max(x, MathF.Abs(clip.X / clip.W));
            yMin = MathF.Min(yMin, clip.Y / clip.W);
            yMax = MathF.Max(yMax, clip.Y / clip.W);
        }
        return x <= CrowdScreenFill && yMax - yMin <= 2f * CrowdScreenFill;
    }
}
