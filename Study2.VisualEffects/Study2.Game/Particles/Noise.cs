using Microsoft.Xna.Framework;

namespace Study2.Game.Particles;

/// <summary>
/// Allocation-free, deterministic 3D value noise for CPU-side particle forces.
/// </summary>
public static class Noise
{
    /// <summary>Smooth value noise in [-1, 1].</summary>
    public static float Value(Vector3 p)
    {
        var ix = MathF.Floor(p.X);
        var iy = MathF.Floor(p.Y);
        var iz = MathF.Floor(p.Z);
        var fx = Smooth(p.X - ix);
        var fy = Smooth(p.Y - iy);
        var fz = Smooth(p.Z - iz);
        int x = (int)ix, y = (int)iy, z = (int)iz;

        var c000 = Hash(x, y, z);
        var c100 = Hash(x + 1, y, z);
        var c010 = Hash(x, y + 1, z);
        var c110 = Hash(x + 1, y + 1, z);
        var c001 = Hash(x, y, z + 1);
        var c101 = Hash(x + 1, y, z + 1);
        var c011 = Hash(x, y + 1, z + 1);
        var c111 = Hash(x + 1, y + 1, z + 1);

        var x00 = MathHelper.Lerp(c000, c100, fx);
        var x10 = MathHelper.Lerp(c010, c110, fx);
        var x01 = MathHelper.Lerp(c001, c101, fx);
        var x11 = MathHelper.Lerp(c011, c111, fx);
        return MathHelper.Lerp(MathHelper.Lerp(x00, x10, fy), MathHelper.Lerp(x01, x11, fy), fz) * 2f - 1f;
    }

    /// <summary>
    /// Vector field from three decorrelated noise channels, each in [-1, 1].
    /// </summary>
    // TODO(2.4): consider curl noise (Bridson 2007; Niagara Curl Noise Force): divergence-free, so no
    // clumping. Use analytic gradients, not finite differences (measured ~1.1x vs ~3.8x this cost), and
    // rescale TurbulenceStrength (~0.4x) to keep the same drift. A/B the look before switching.
    public static Vector3 Field(Vector3 p) => new(
        Value(p),
        Value(p + new Vector3(31.7f, 47.3f, 11.9f)),
        Value(p + new Vector3(-23.1f, 13.7f, 59.3f)));

    private static float Smooth(float t) => t * t * (3f - 2f * t);

    // Integer hash (lowbias32-style) mapped to [0, 1].
    private static float Hash(int x, int y, int z)
    {
        unchecked
        {
            var h = (uint)(x * 73856093 ^ y * 19349663 ^ z * 83492791);
            h ^= h >> 16; h *= 0x7feb352d;
            h ^= h >> 15; h *= 0x846ca68b;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777215f;
        }
    }
}
