using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study4.ContentFramework.Models;

/// <summary>
/// Every font face and icon the UI draws, as signed distance fields in one texture. Each face, and the
/// icon set, is a page in its own colour channel, so text of any weight and icons share a draw call.
/// </summary>
public sealed class UiAtlas
{
    /// <summary>Distances, one page per channel: 0.5 is the outline, 0 and 1 are <see cref="Spread"/> texels outside and inside.</summary>
    public required Texture2D Texture;
    /// <summary>How far the field reaches either side of the outline, in texels.</summary>
    public required float Spread;
    /// <summary>Texels per em, and per icon side.</summary>
    public required float EmSize, IconSize;
    public required FontFace[] Faces;
    public required Dictionary<string, AtlasGlyph> Icons;

    public FontFace Face(string name) => Array.Find(Faces, f => f.Name == name)
        ?? throw new KeyNotFoundException($"The UI atlas has no font face '{name}'.");

    public AtlasGlyph Icon(string name) => Icons.TryGetValue(name, out var icon) ? icon
        : throw new KeyNotFoundException($"The UI atlas has no icon '{name}'.");
}

/// <summary>One glyph or icon: where its quad goes and where its field is.</summary>
public struct AtlasGlyph
{
    /// <summary>
    /// The quad (left, top, right, bottom), its field's margin included: in ems from the pen on the
    /// baseline for a glyph, in icon sides from the top left for an icon; Y down.
    /// </summary>
    public Vector4 Plane;
    /// <summary>The same corners in texture coordinates.</summary>
    public Vector4 Uv;
    /// <summary>How far the pen moves, in ems.</summary>
    public float Advance;
    public byte Channel;
    /// <summary>False for a space: nothing to draw.</summary>
    public readonly bool HasShape => Uv.Z > Uv.X;
}

/// <summary>A font face: metrics in ems, its glyphs, and kerning between each pair of them.</summary>
public sealed class FontFace
{
    /// <summary>Characters at or above this read as missing.</summary>
    public const int CharacterLimit = 0x2220;

    public required string Name;
    public required float Ascent, Descent, CapHeight;
    public required AtlasGlyph[] Glyphs;
    /// <summary>Each character's glyph; 0 is the replacement for characters the atlas lacks.</summary>
    public required byte[] CharacterToGlyph;
    /// <summary>Kerning in 1/4096 em, by left glyph * glyph count + right glyph.</summary>
    public required short[] Kerning;

    public int GlyphOf(char c) => c < CharacterLimit ? CharacterToGlyph[c] : 0;

    public float Kern(int left, int right) => Kerning[left * Glyphs.Length + right] * (1f / 4096f);
}
