using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study4.Game.Scene;

/// <summary>
/// Two pictures of the same ground, which the maps can swap because they only need to cover the same square.
/// A painting loaded from a file would do as well.
/// </summary>
public sealed record MapPictures(Texture2D Seen, Texture2D Drawn)
{
    private static readonly Vector3 Paper = new(0.886f, 0.804f, 0.627f), Ink = new(0.29f, 0.196f, 0.118f);

    public Texture2D For(bool drawn) => drawn ? Drawn : Seen;

    /// <summary>
    /// Turns a picture from above into a drawing: an ink line wherever its colour changes at once, over a thin
    /// wash of the colours themselves on paper.
    /// </summary>
    internal static Color[] Draw(Color[] seen, int size, float pixelsPerMetre)
    {
        var step = Math.Max(1, size / 1000);
        var drawn = new Color[seen.Length];
        Parallel.For(0, size, y =>
        {
            for (int x = 0; x < size; ++x)
            {
                var here = seen[y * size + x].ToVector3();
                var change = MathF.Max(Difference(x + step, y, x - step, y), Difference(x, y + step, x, y - step));
                var ink = MathHelper.Clamp((change - 0.1f) * 7f, 0f, 0.8f);
                // Blotches a few metres wide, so the paper isn't flat.
                var (u, v) = (x / pixelsPerMetre, y / pixelsPerMetre);
                ink += 0.035f * (1f + MathF.Sin(u * 0.71f + 1.3f * MathF.Sin(v * 0.43f)) + MathF.Sin(v * 0.87f + 1.7f * MathF.Sin(u * 0.37f)));
                // The wash keeps the hue and drops most of the darkness.
                var light = MathF.Max(0.05f, (here.X + here.Y + here.Z) / 3f);
                var wash = Paper * Vector3.Lerp(Vector3.One, here / light, 0.3f) * MathHelper.Clamp(0.66f + light, 0.75f, 1.08f);
                drawn[y * size + x] = new Color(Vector3.Lerp(wash, Ink, MathHelper.Clamp(ink, 0f, 1f)));
            }
        });
        return drawn;

        float Difference(int x0, int y0, int x1, int y1)
        {
            var a = seen[Math.Clamp(y0, 0, size - 1) * size + Math.Clamp(x0, 0, size - 1)];
            var b = seen[Math.Clamp(y1, 0, size - 1) * size + Math.Clamp(x1, 0, size - 1)];
            return Vector3.Distance(a.ToVector3(), b.ToVector3());
        }
    }
}
