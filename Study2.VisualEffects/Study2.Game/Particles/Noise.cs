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

    // The field's lattice repeats every this many cells on each axis (a power of two, for wrapping by mask).
    // 32 cubed vectors is 384 KB, small enough to stay in cache; at the turbulence frequencies in use
    // (about 0.4 per unit) it repeats every 80 units, far wider than any one effect.
    private const int FieldPeriod = 32;
    private const int FieldMask = FieldPeriod - 1;


    // Three decorrelated noise channels at each lattice point, each in [-1, 1], baked once at startup.
    private static readonly Vector3[] FieldLattice = BakeFieldLattice();

    /// <summary>
    /// Vector field of three decorrelated value-noise channels, each in [-1, 1], tiling every
    /// <see cref="FieldPeriod"/> units. A baked vector lattice blended smoothly between its points:
    /// eight lookups instead of hashing every corner of every channel (about 3 to 4 times faster).
    /// Cf. Unreal's vector fields and Unity VFX Graph's Vector Field Force (tiling baked 3D vector
    /// grids); Perlin's reference noise likewise repeats its lattice (period 256).
    /// </summary>
    // TODO: if clumping becomes visible, consider curl noise (Bridson 2007; Niagara Curl Noise Force):
    // divergence-free, so no clumping. Baked into this same lattice (curl of the potential at each point)
    // it costs nothing extra per particle, with TurbulenceStrength rescaled (~0.4x). A look choice, not a
    // performance one: A/B it before switching.
    public static Vector3 Field(Vector3 p)
    {
        var ix = MathF.Floor(p.X);
        var iy = MathF.Floor(p.Y);
        var iz = MathF.Floor(p.Z);
        var fx = Smooth(p.X - ix);
        var fy = Smooth(p.Y - iy);
        var fz = Smooth(p.Z - iz);
        int x0 = (int)ix & FieldMask, x1 = (x0 + 1) & FieldMask;
        int y0 = (int)iy & FieldMask, y1 = (y0 + 1) & FieldMask;
        int z0 = (int)iz & FieldMask, z1 = (z0 + 1) & FieldMask;
        int r00 = (z0 * FieldPeriod + y0) * FieldPeriod;
        int r10 = (z0 * FieldPeriod + y1) * FieldPeriod;
        int r01 = (z1 * FieldPeriod + y0) * FieldPeriod;
        int r11 = (z1 * FieldPeriod + y1) * FieldPeriod;

        var lattice = FieldLattice;
        var x00 = Lerp(lattice[r00 + x0], lattice[r00 + x1], fx);
        var x10 = Lerp(lattice[r10 + x0], lattice[r10 + x1], fx);
        var x01 = Lerp(lattice[r01 + x0], lattice[r01 + x1], fx);
        var x11 = Lerp(lattice[r11 + x0], lattice[r11 + x1], fx);
        return Lerp(Lerp(x00, x10, fy), Lerp(x01, x11, fy), fz);
    }

    private static Vector3[] BakeFieldLattice()
    {
        var lattice = new Vector3[FieldPeriod * FieldPeriod * FieldPeriod];
        for (int z = 0; z < FieldPeriod; ++z)
        {
            for (int y = 0; y < FieldPeriod; ++y)
            {
                for (int x = 0; x < FieldPeriod; ++x)
                {
                    // Each channel hashes a different, far-off cell, so the three are uncorrelated.
                    var channels = new Vector3(Hash(x, y, z), Hash(x + 7919, y, z), Hash(x, y + 7919, z));
                    lattice[(z * FieldPeriod + y) * FieldPeriod + x] = channels * 2f - Vector3.One;
                }
            }
        }
        return lattice;
    }

    private static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a + (b - a) * t;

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
