namespace Study2.Game.Particles;

/// <summary>
/// A tiny seeded random sequence as a value type: re-seeding is free and allocates nothing, so an effect
/// can draw an exact, replayable sequence per event (one strike, one hop) from a seed. Marsaglia's
/// xorshift32 ("Xorshift RNGs", Journal of Statistical Software, 2003), with the seed scrambled first so
/// neighbouring seeds don't start alike. Not for anything statistical: for visual variation only.
/// </summary>
public struct XorShiftRandom
{
    private uint _state;

    public XorShiftRandom(int seed)
    {
        // Scramble (an integer hash finalizer) so seeds 0, 1, 2... give unrelated sequences; never zero.
        var x = (uint)seed;
        x = (x ^ 61u) ^ (x >> 16);
        x *= 9u;
        x ^= x >> 4;
        x *= 0x27d4eb2du;
        x ^= x >> 15;
        _state = x == 0u ? 0x9E3779B9u : x;
    }

    /// <summary>A value in [0, 1).</summary>
    public float NextSingle() => (NextUInt() >> 8) * (1f / 16777216f);

    /// <summary>
    /// An integer in [<paramref name="minInclusive"/>, <paramref name="maxExclusive"/>), or
    /// <paramref name="minInclusive"/> when the range is empty (as <see cref="System.Random.Next(int, int)"/>).
    /// </summary>
    public int Next(int minInclusive, int maxExclusive)
    {
        var range = (uint)(maxExclusive - minInclusive);
        var x = NextUInt();
        return range == 0u ? minInclusive : minInclusive + (int)(((ulong)x * range) >> 32);   // Lemire's multiply-shift
    }

    private uint NextUInt()
    {
        var x = _state;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        _state = x;
        return x;
    }
}
