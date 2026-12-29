using Study4.ContentFramework.Models;

namespace Study4.Content.WritableContent;

/// <summary>A <see cref="UiAtlas"/> before it has a graphics device: its texture is still pixels.</summary>
public sealed class UiAtlasContent
{
    public required int Size;
    /// <summary>RGBA, one distance field page per channel.</summary>
    public required byte[] Pixels;
    public required float Spread, EmSize, IconSize;
    public required FontFace[] Faces;
    public required Dictionary<string, AtlasGlyph> Icons;
    /// <summary>In the order of their channels: four to a texture.</summary>
    public required string[] MaterialNames;
    /// <summary>Each texture's mipmaps, the full size first, RGBA.</summary>
    public required byte[][][] Materials;
}
