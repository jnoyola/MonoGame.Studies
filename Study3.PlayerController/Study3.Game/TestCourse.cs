using Microsoft.Xna.Framework;
using Study3.Game.Rendering;

namespace Study3.Game;

/// <summary>
/// The course the controls are judged on: each piece tests one thing a controller and camera must get
/// right, with colours that say what should happen (green: walk onto it, warm: blocked or slides off).
/// The player starts at the centre facing +Z.
/// </summary>
public static class TestCourse
{
    public static readonly Vector3 Start = new(0f, 0f, -4f);
    /// <summary>Radians about +Y, 0 facing +Z.</summary>
    public const float StartYaw = 0f;

    private static readonly Color Walkable = new(128, 164, 132);
    private static readonly Color Blocked = new(196, 132, 112);
    private static readonly Color Ramp = new(140, 152, 176);
    private static readonly Color Stairs = new(176, 168, 150);
    private static readonly Color Platform = new(156, 144, 178);
    private static readonly Color Wall = new(164, 164, 170);
    private static readonly Color Tunnel = new(146, 140, 128);

    public static void Build(SceneGeometryBuilder b)
    {
        b.AddCheckerGround(halfSize: 40f, tile: 1f, light: new Color(124, 134, 146), dark: new Color(112, 122, 134));

        // A low wall round the edge keeps a long sprint on the course (and gives a long wall to slide along).
        const float edge = 40f, wallHeight = 1.2f, thickness = 0.5f;
        b.AddBox(new Vector3(0f, 0f, edge), new Vector3(2f * edge, wallHeight, thickness), 0f, Wall);
        b.AddBox(new Vector3(0f, 0f, -edge), new Vector3(2f * edge, wallHeight, thickness), 0f, Wall);
        b.AddBox(new Vector3(edge, 0f, 0f), new Vector3(thickness, wallHeight, 2f * edge), 0f, Wall);
        b.AddBox(new Vector3(-edge, 0f, 0f), new Vector3(thickness, wallHeight, 2f * edge), 0f, Wall);

        // Ahead: ledge heights either side of the step height (0.4 m): walk up the first three, jump the rest.
        float[] ledges = [0.15f, 0.3f, 0.4f, 0.55f, 0.85f];
        for (int i = 0; i < ledges.Length; ++i)
            b.AddBox(new Vector3(-6f + i * 3f, 0f, 3f), new Vector3(2f, ledges[i], 2f), 0f, ledges[i] <= 0.4f ? Walkable : Blocked);

        // Right (-X): ramps of 15, 30, 45 and 55 degrees up to 2.5 m platforms; the steepest slides you off.
        float[] slopes = [15f, 30f, 45f, 55f];
        for (int i = 0; i < slopes.Length; ++i)
        {
            const float height = 2.5f;
            var x = -10f - i * 4f;
            var length = height / MathF.Tan(MathHelper.ToRadians(slopes[i]));
            b.AddRamp(new Vector3(x, 0f, 6f), 3f, length, height, 0f, slopes[i] <= 46f ? Ramp : Blocked);
            b.AddBox(new Vector3(x, 0f, 6f + length + 1.5f), new Vector3(3f, height, 3f), 0f, Platform);
        }

        // Left (+X): stairs with 18 cm, 35 cm (still under the step height) and 50 cm (too tall) risers.
        b.AddStairs(new Vector3(10f, 0f, 6f), 2.5f, 0.18f, 0.3f, 12, 0f, Stairs);
        b.AddBox(new Vector3(10f, 0f, 6f + 12 * 0.3f + 1.5f), new Vector3(2.5f, 12 * 0.18f, 3f), 0f, Platform);
        b.AddStairs(new Vector3(14f, 0f, 6f), 2.5f, 0.35f, 0.32f, 6, 0f, Stairs);
        b.AddStairs(new Vector3(18f, 0f, 6f), 2.5f, 0.5f, 0.4f, 4, 0f, Blocked);

        // Further ahead: platforms 1 m up with gaps of 2, 3, 4 and 5 m (the last needs a sprint).
        var z = 14f;
        float[] gaps = [2f, 3f, 4f, 5f, 0f];
        foreach (var gap in gaps)
        {
            b.AddBox(new Vector3(0f, 0f, z + 1.5f), new Vector3(3f, 1f, 3f), 0f, Platform);
            z += 3f + gap;
        }

        // A tower 6 m tall with a long ramp up its side: drops for the camera to follow, and a ledge to
        // walk off (coyote time).
        b.AddBox(new Vector3(-12f, 0f, -14f), new Vector3(4f, 6f, 4f), 0f, Platform);
        b.AddRamp(new Vector3(-17f, 0f, -26f), 2f, 12f, 6f, 0f, Ramp);
        b.AddBox(new Vector3(-15f, 0f, -12f), new Vector3(6f, 6f, 4f), 0f, Platform);   // joins the ramp to the tower

        // Behind: a tunnel 3 m wide and 2.4 m tall (the camera's arm shortens and recovers), with a low
        // beam at 1.95 m inside it to bump into on a jump.
        for (var side = -1; side <= 1; side += 2)
            b.AddBox(new Vector3(side * 1.75f, 0f, -18f), new Vector3(0.5f, 2.4f, 10f), 0f, Tunnel);
        b.AddBox(new Vector3(0f, 2.4f, -18f), new Vector3(4f, 0.4f, 10f), 0f, Tunnel);
        b.AddBox(new Vector3(0f, 1.95f, -15f), new Vector3(3f, 0.2f, 0.4f), 0f, Blocked);

        // Pillars to run between: they come between the camera and the player.
        for (int row = 0; row < 4; ++row)
        {
            for (int column = 0; column < 3; ++column)
                b.AddBox(new Vector3(6f + column * 2.5f, 0f, -14f - row * 2.5f + (column % 2) * 1.25f), new Vector3(0.6f, 3f, 0.6f), 0f, Wall);
        }

        // Walls: a long one to slide along, and a sharp inside corner (30 degrees) that must not jitter.
        b.AddBox(new Vector3(24f, 0f, -6f), new Vector3(0.5f, 4f, 20f), 0f, Wall);
        b.AddBox(new Vector3(16f, 0f, -22f), new Vector3(0.5f, 3f, 8f), 15f, Wall);
        b.AddBox(new Vector3(18f, 0f, -22f), new Vector3(0.5f, 3f, 8f), -15f, Wall);
    }
}
