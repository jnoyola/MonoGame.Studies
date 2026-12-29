using Microsoft.Xna.Framework;
using Study5.Game.Rendering;

namespace Study5.Game;

/// <summary>
/// Where the fighting happens: a round, flat court of worn stone, walled in, with braziers for light. Plain
/// on purpose, and darker than the fighters, so silhouettes and effects read against it.
/// </summary>
public static class Arena
{
    public const float Radius = 15f;
    public const int BrazierCount = 4;
    public static readonly Vector3 Start = new(0f, 0f, -6f);

    public static Vector3 Brazier(int i)
    {
        var angle = MathHelper.PiOver4 + i * MathHelper.PiOver2;
        return new Vector3(MathF.Sin(angle) * (Radius + 0.35f), 2.15f, MathF.Cos(angle) * (Radius + 0.35f));
    }

    public static void Build(SceneGeometryBuilder b)
    {
        b.AddGroundCollision(24f);
        var random = new XorShiftRandom(7);

        // The floor: rings of slabs, each its own shade, with two inlaid bands to judge distance by.
        float[] rings = [0f, 1.2f, 2.6f, 4.0f, 4.35f, 6.1f, 7.9f, 9.7f, 10.05f, 12.0f, 13.9f, 16f];
        for (int ring = 0; ring + 1 < rings.Length; ++ring)
        {
            var inlay = ring is 3 or 7;
            var slabs = ring == 0 ? 8 : inlay ? 48 : 8 + ring * 4;
            var offset = random.NextSingle();
            for (int i = 0; i < slabs; ++i)
            {
                var from = MathHelper.TwoPi * (i + offset) / slabs;
                var to = MathHelper.TwoPi * (i + 1 + offset) / slabs;
                var shade = 0.86f + random.NextSingle() * 0.26f;
                var color = inlay ? Tone(118, 92, 62, shade) : Tone(92, 94, 108, shade);
                Vector3 At(float angle, float radius) => new(MathF.Sin(angle) * radius, 0f, MathF.Cos(angle) * radius);
                b.AddQuad(At(from, rings[ring]), At(to, rings[ring]), At(to, rings[ring + 1]), At(from, rings[ring + 1]), Vector3.Up, color, collide: false);
            }
        }

        // The wall, with taller posts, and a post under each brazier.
        const int sides = 40;
        for (int i = 0; i < sides; ++i)
        {
            var angle = MathHelper.TwoPi * i / sides;
            var at = new Vector3(MathF.Sin(angle), 0f, MathF.Cos(angle)) * (Radius + 0.4f);
            var width = MathHelper.TwoPi * (Radius + 0.8f) / sides + 0.02f;
            var post = i % 5 == 0;
            b.AddBox(at, new Vector3(post ? 0.9f : width, post ? 1.9f : 1.15f + 0.1f * random.NextSingle(), post ? 0.95f : 0.7f), MathHelper.ToDegrees(angle),
                Tone(98, 92, 102, 0.8f + random.NextSingle() * 0.2f));
            if (post)
                b.AddBox(at, new Vector3(width, 1.2f, 0.7f), MathHelper.ToDegrees(angle), Tone(98, 92, 102, 0.85f));
        }
        // Unseen above it: the wall is low, and a camera drifting over would look in from outside.
        for (int i = 0; i < sides; ++i)
        {
            Vector3 Corner(int k, float y) => new(MathF.Sin(MathHelper.TwoPi * k / sides) * (Radius + 0.1f), y, MathF.Cos(MathHelper.TwoPi * k / sides) * (Radius + 0.1f));
            var middle = Corner(i, 0f) + Corner(i + 1, 0f);
            b.AddCollisionQuad(Corner(i, 0.5f), Corner(i + 1, 0.5f), Corner(i + 1, 12f), Corner(i, 12f), -Vector3.Normalize(middle));
        }
        for (int i = 0; i < BrazierCount; ++i)
        {
            var at = Brazier(i);
            b.AddBox(at - Vector3.Up * 0.25f, new Vector3(0.7f, 0.2f, 0.7f), 45f, new Color(52, 44, 44));
            b.AddBox(at - Vector3.Up * 0.07f, new Vector3(0.5f, 0.1f, 0.5f), 20f, new Color(255, 120, 34, 0));   // alpha 0: embers glow
        }

        // Broken columns beyond the wall: depth, and something for the camera to turn against.
        for (int i = 0; i < 14; ++i)
        {
            var angle = MathHelper.TwoPi * (i + 0.5f) / 14f;
            var distance = 19.5f + random.NextSingle() * 3f;
            var at = new Vector3(MathF.Sin(angle) * distance, -0.5f, MathF.Cos(angle) * distance);
            var height = 3.5f + random.NextSingle() * 6f;
            b.AddBox(at, new Vector3(1.7f, 1f, 1.7f), random.NextSingle() * 90f, Tone(74, 72, 88, 1f));
            b.AddBox(at, new Vector3(1.15f, height, 1.15f), random.NextSingle() * 90f, Tone(80, 78, 94, 0.9f + random.NextSingle() * 0.15f));
        }
    }

    private static Color Tone(int r, int g, int b, float shade) => new((int)(r * shade), (int)(g * shade), (int)(b * shade));
}
