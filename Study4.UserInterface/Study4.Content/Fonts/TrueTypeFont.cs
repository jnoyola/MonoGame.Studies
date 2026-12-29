using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Study4.Content.Fonts;

/// <summary>
/// The parts of a TrueType font a game needs: metrics, the character map, outlines, and pair kerning from
/// the GPOS table, where current fonts keep it (FreeType's own kerning call reads only the older kern
/// table). Outlines are quadratic (glyf); a font with PostScript outlines (CFF) isn't supported.
/// </summary>
public sealed class TrueTypeFont
{
    private readonly byte[] _data;
    private readonly Dictionary<string, int> _tables = [];
    private readonly bool _longOffsets;
    private readonly int _horizontalMetrics;
    private readonly List<int> _kernSubtables = [];

    public readonly int UnitsPerEm;
    public readonly int Ascent, Descent, CapHeight;

    public TrueTypeFont(byte[] data)
    {
        _data = data;
        var count = U16(4);
        for (int i = 0; i < count; ++i)
        {
            var record = 12 + i * 16;
            _tables[Encoding.ASCII.GetString(data, record, 4)] = (int)U32(record + 8);
        }
        if (!_tables.ContainsKey("glyf"))
            throw new NotSupportedException("Only TrueType outlines (glyf) are supported.");
        UnitsPerEm = U16(_tables["head"] + 18);
        _longOffsets = I16(_tables["head"] + 50) != 0;
        Ascent = I16(_tables["hhea"] + 4);
        Descent = -I16(_tables["hhea"] + 6);
        _horizontalMetrics = U16(_tables["hhea"] + 34);
        var os2 = _tables["OS/2"];
        CapHeight = U16(os2) >= 2 ? I16(os2 + 88) : (int)(UnitsPerEm * 0.7f);
        FindKerning();
    }

    public int Advance(int glyph) => U16(_tables["hmtx"] + Math.Min(glyph, _horizontalMetrics - 1) * 4);

    /// <summary>The glyph for a character, or 0 if the font lacks it (cmap format 4).</summary>
    public int GlyphOf(char character)
    {
        var cmap = _tables["cmap"];
        for (int i = 0; i < U16(cmap + 2); ++i)
        {
            var table = cmap + (int)U32(cmap + 4 + i * 8 + 4);
            if (U16(table) != 4)
                continue;
            var segments = U16(table + 6) / 2;
            var ends = table + 14;
            var starts = ends + segments * 2 + 2;
            var deltas = starts + segments * 2;
            var offsets = deltas + segments * 2;
            for (int s = 0; s < segments; ++s)
            {
                if (character > U16(ends + s * 2))
                    continue;
                var start = U16(starts + s * 2);
                if (character < start)
                    return 0;
                var delta = U16(deltas + s * 2);
                var offset = U16(offsets + s * 2);
                if (offset == 0)
                    return (character + delta) & 0xFFFF;
                var glyph = U16(offsets + s * 2 + offset + (character - start) * 2);
                return glyph == 0 ? 0 : (glyph + delta) & 0xFFFF;
            }
        }
        return 0;
    }

    /// <summary>A glyph's outline in font units, flipped to Y down.</summary>
    public Outline Outline(int glyph)
    {
        var outline = new Outline();
        AddGlyph(outline, glyph, Matrix3x2.CreateScale(1f, -1f));
        return outline;
    }

    private void AddGlyph(Outline outline, int glyph, Matrix3x2 transform)
    {
        var loca = _tables["loca"];
        var begin = _longOffsets ? (int)U32(loca + glyph * 4) : U16(loca + glyph * 2) * 2;
        var end = _longOffsets ? (int)U32(loca + glyph * 4 + 4) : U16(loca + glyph * 2 + 2) * 2;
        if (begin == end)
            return;
        var at = _tables["glyf"] + begin;
        var contours = I16(at);
        at += 10;
        if (contours < 0)
            AddComposite(outline, at, transform);
        else
            AddSimple(outline, at, contours, transform);
    }

    private void AddComposite(Outline outline, int at, Matrix3x2 transform)
    {
        int flags;
        do
        {
            flags = U16(at);
            var component = U16(at + 2);
            at += 4;
            float dx, dy;
            if ((flags & 1) != 0) { dx = I16(at); dy = I16(at + 2); at += 4; }
            else { dx = (sbyte)_data[at]; dy = (sbyte)_data[at + 1]; at += 2; }
            var m = Matrix3x2.Identity;
            float F2Dot14() { var v = I16(at) / 16384f; at += 2; return v; }
            if ((flags & 0x08) != 0) m.M11 = m.M22 = F2Dot14();
            else if ((flags & 0x40) != 0) { m.M11 = F2Dot14(); m.M22 = F2Dot14(); }
            else if ((flags & 0x80) != 0) { m.M11 = F2Dot14(); m.M12 = F2Dot14(); m.M21 = F2Dot14(); m.M22 = F2Dot14(); }
            m.Translation = new Vector2(dx, dy);
            AddGlyph(outline, component, m * transform);
        } while ((flags & 0x20) != 0);
    }

    private void AddSimple(Outline outline, int at, int contours, Matrix3x2 transform)
    {
        var ends = at;
        at += contours * 2;
        at += 2 + U16(at);   // hinting instructions
        var points = contours == 0 ? 0 : U16(ends + (contours - 1) * 2) + 1;
        var flags = new byte[points];
        for (int i = 0; i < points;)
        {
            var flag = _data[at++];
            var repeat = (flag & 8) != 0 ? _data[at++] : 0;
            for (int r = 0; r <= repeat; ++r)
                flags[i++] = flag;
        }
        var xs = Coordinates(ref at, flags, 0x02, 0x10);
        var ys = Coordinates(ref at, flags, 0x04, 0x20);

        var first = 0;
        for (int c = 0; c < contours; ++c)
        {
            var last = U16(ends + c * 2);
            var n = last - first + 1;
            Vector2 P(int i) => Vector2.Transform(new Vector2(xs[first + i % n], ys[first + i % n]), transform);
            bool On(int i) => (flags[first + i % n] & 1) != 0;

            // Start on an on-curve point; two off-curve points in a row imply one midway between them.
            var origin = 0;
            while (origin < n && !On(origin))
                ++origin;
            var start = origin < n ? P(origin) : (P(0) + P(n - 1)) / 2f;
            if (origin == n)
                origin = n - 1;
            outline.MoveTo(start);
            for (int i = 1; i <= n; ++i)
            {
                var p = P(origin + i);
                if (On(origin + i))
                {
                    outline.LineTo(p);
                    continue;
                }
                var next = i == n ? start : On(origin + i + 1) ? P(origin + i + 1) : (p + P(origin + i + 1)) / 2f;
                outline.QuadraticTo(p, next);
                if (i < n && On(origin + i + 1))
                    ++i;
            }
            outline.Close();
            first = last + 1;
        }
    }

    private float[] Coordinates(ref int at, byte[] flags, int shortBit, int sameBit)
    {
        var values = new float[flags.Length];
        var value = 0;
        for (int i = 0; i < flags.Length; ++i)
        {
            if ((flags[i] & shortBit) != 0)
                value += (flags[i] & sameBit) != 0 ? _data[at++] : -_data[at++];
            else if ((flags[i] & sameBit) == 0)
            {
                value += I16(at);
                at += 2;
            }
            values[i] = value;
        }
        return values;
    }

    // Kerning: GPOS pair adjustment, the lookups of the 'kern' feature.

    private void FindKerning()
    {
        if (!_tables.TryGetValue("GPOS", out var gpos))
            return;
        var features = gpos + U16(gpos + 6);
        var lookups = gpos + U16(gpos + 8);
        var used = new SortedSet<int>();
        for (int i = 0; i < U16(features); ++i)
        {
            var record = features + 2 + i * 6;
            if (Encoding.ASCII.GetString(_data, record, 4) != "kern")
                continue;
            var feature = features + U16(record + 4);
            for (int l = 0; l < U16(feature + 2); ++l)
                used.Add(U16(feature + 4 + l * 2));
        }
        foreach (var index in used)
        {
            var lookup = lookups + U16(lookups + 2 + index * 2);
            var type = U16(lookup);
            for (int s = 0; s < U16(lookup + 4); ++s)
            {
                var subtable = lookup + U16(lookup + 6 + s * 2);
                if (type == 9 && U16(subtable + 2) == 2)
                    _kernSubtables.Add(subtable + (int)U32(subtable + 4));
                else if (type == 2)
                    _kernSubtables.Add(subtable);
            }
        }
    }

    /// <summary>The adjustment to the advance between two glyphs, in font units.</summary>
    public int Kern(int left, int right)
    {
        foreach (var table in _kernSubtables)
        {
            var covered = Coverage(table + U16(table + 2), left);
            if (covered < 0)
                continue;
            var format1 = U16(table + 4);
            var format2 = U16(table + 6);
            var size1 = BitOperations.PopCount((uint)format1) * 2;
            var size2 = BitOperations.PopCount((uint)format2) * 2;
            // The advance follows the placement values the format has.
            var advance = BitOperations.PopCount((uint)format1 & 3) * 2;
            if (U16(table) == 1)
            {
                var set = table + U16(table + 10 + covered * 2);
                for (int i = 0; i < U16(set); ++i)
                {
                    var pair = set + 2 + i * (2 + size1 + size2);
                    if (U16(pair) == right)
                        return (format1 & 4) != 0 ? I16(pair + 2 + advance) : 0;
                }
            }
            else
            {
                var class1 = GlyphClass(table + U16(table + 8), left);
                var class2 = GlyphClass(table + U16(table + 10), right);
                var record = table + 16 + (class1 * U16(table + 14) + class2) * (size1 + size2);
                return (format1 & 4) != 0 ? I16(record + advance) : 0;
            }
        }
        return 0;
    }

    private int Coverage(int table, int glyph)
    {
        var count = U16(table + 2);
        if (U16(table) == 1)
        {
            for (int i = 0; i < count; ++i)
            {
                if (U16(table + 4 + i * 2) == glyph)
                    return i;
            }
            return -1;
        }
        for (int i = 0; i < count; ++i)
        {
            var range = table + 4 + i * 6;
            if (glyph >= U16(range) && glyph <= U16(range + 2))
                return U16(range + 4) + glyph - U16(range);
        }
        return -1;
    }

    private int GlyphClass(int table, int glyph)
    {
        if (U16(table) == 1)
        {
            var index = glyph - U16(table + 2);
            return index >= 0 && index < U16(table + 4) ? U16(table + 6 + index * 2) : 0;
        }
        for (int i = 0; i < U16(table + 2); ++i)
        {
            var range = table + 4 + i * 6;
            if (glyph >= U16(range) && glyph <= U16(range + 2))
                return U16(range + 4);
        }
        return 0;
    }

    private int U16(int at) => BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(at));
    private int I16(int at) => BinaryPrimitives.ReadInt16BigEndian(_data.AsSpan(at));
    private uint U32(int at) => BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(at));
}
