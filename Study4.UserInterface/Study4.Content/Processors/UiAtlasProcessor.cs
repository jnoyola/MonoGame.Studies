using System.Numerics;
using Microsoft.Xna.Framework.Content.Pipeline;
using Study4.Content.Fonts;
using Study4.Content.Importers;
using Study4.Content.WritableContent;
using Study4.ContentFramework.Models;

namespace Study4.Content.Processors;

/// <summary>
/// Packs font faces and SVG icons into one texture of signed distance fields: the faces share three colour
/// channels, and the icons have the last. Materials are packed a channel each, into textures of their own.
/// </summary>
[ContentProcessor(DisplayName = "UI Atlas - MonoGame.Studies")]
public class UiAtlasProcessor : ContentProcessor<UiAtlasDescription, UiAtlasContent>
{
    // Basic Latin and Latin-1 (English and Western European languages), and the punctuation and marks
    // interfaces use.
    private static readonly string Characters = string.Concat(
        Enumerable.Range(32, 95).Concat(Enumerable.Range(160, 96)).Select(c => (char)c)) + "–—‘’“”„…•‹›€™←↑→↓−";

    public override UiAtlasContent Process(UiAtlasDescription input, ContentProcessorContext context)
    {
        var pixels = new byte[input.Size * input.Size * 4];
        var faces = new FontFace[input.Faces.Length];
        var pages = new[] { new Page(input.Size, pixels, 0), new Page(input.Size, pixels, 1), new Page(input.Size, pixels, 2) };
        for (int f = 0; f < faces.Length; ++f)
        {
            var file = Path.GetFullPath(Path.Combine(input.Folder, input.Faces[f].File));
            context.AddDependency(file);
            faces[f] = BuildFace(input.Faces[f].Name, new TrueTypeFont(File.ReadAllBytes(file)), input, pages[f % 3]);
        }

        var icons = new Dictionary<string, AtlasGlyph>();
        var page = new Page(input.Size, pixels, 3);
        foreach (var file in Directory.GetFiles(Path.Combine(input.Folder, input.Icons), "*.svg").Order(StringComparer.Ordinal))
        {
            context.AddDependency(Path.GetFullPath(file));
            var (outline, size) = SvgPath.Load(file);
            var margin = (float)input.Spread / input.IconSize;
            var side = input.IconSize + input.Spread * 2;
            icons[Path.GetFileNameWithoutExtension(file)] = new AtlasGlyph
            {
                Plane = new(-margin, -margin, 1f + margin, 1f + margin),
                Uv = page.Add(outline.DistanceField(side, side, input.IconSize / size, new Vector2(-margin * size), input.Spread), side, side),
                Advance = 1f,
                Channel = 3,
            };
        }

        var (names, materials) = MaterialPacker.Pack(Path.Combine(input.Folder, input.Materials), context);
        return new UiAtlasContent
        {
            MaterialNames = names, Materials = materials,
            Size = input.Size, Pixels = pixels, Spread = input.Spread, EmSize = input.EmSize, IconSize = input.IconSize,
            Faces = faces, Icons = icons,
        };
    }

    private static FontFace BuildFace(string name, TrueTypeFont font, UiAtlasDescription input, Page page)
    {
        var map = new byte[FontFace.CharacterLimit];
        var fontGlyphs = new List<int>();
        void Include(char c)
        {
            var glyph = font.GlyphOf(c);
            if (glyph == 0)
                return;
            var index = fontGlyphs.IndexOf(glyph);
            if (index < 0)
            {
                index = fontGlyphs.Count;
                fontGlyphs.Add(glyph);
            }
            map[c] = checked((byte)index);
        }
        Include('?');   // glyph 0: what a character without a glyph shows
        foreach (var c in Characters)
            Include(c);

        var em = (float)font.UnitsPerEm;
        var scale = input.EmSize / em;
        var glyphs = new AtlasGlyph[fontGlyphs.Count];
        // Tallest first: the rows pack tightly.
        var shapes = fontGlyphs.Select((g, i) => (Index: i, Outline: font.Outline(g)))
            .Where(s => !s.Outline.IsEmpty)
            .Select(s => (s.Index, s.Outline, Bounds: s.Outline.Bounds()))
            .OrderByDescending(s => s.Bounds.Max.Y - s.Bounds.Min.Y);
        foreach (var (index, outline, bounds) in shapes)
        {
            var size = (bounds.Max - bounds.Min) * scale;
            var width = (int)MathF.Ceiling(size.X) + input.Spread * 2;
            var height = (int)MathF.Ceiling(size.Y) + input.Spread * 2;
            var origin = bounds.Min - new Vector2(input.Spread / scale);
            glyphs[index].Plane = new(origin.X / em, origin.Y / em, origin.X / em + width / (float)input.EmSize, origin.Y / em + height / (float)input.EmSize);
            glyphs[index].Uv = page.Add(outline.DistanceField(width, height, scale, origin, input.Spread), width, height);
        }

        var kerning = new short[glyphs.Length * glyphs.Length];
        for (int l = 0; l < glyphs.Length; ++l)
        {
            glyphs[l].Advance = font.Advance(fontGlyphs[l]) / em;
            glyphs[l].Channel = (byte)page.Channel;
            for (int r = 0; r < glyphs.Length; ++r)
                kerning[l * glyphs.Length + r] = (short)MathF.Round(font.Kern(fontGlyphs[l], fontGlyphs[r]) / em * 4096f);
        }
        return new FontFace
        {
            Name = name, Ascent = font.Ascent / em, Descent = font.Descent / em, CapHeight = font.CapHeight / em,
            Glyphs = glyphs, CharacterToGlyph = map, Kerning = kerning,
        };
    }

    /// <summary>One channel of the atlas, filled in rows.</summary>
    private sealed class Page(int size, byte[] pixels, int channel)
    {
        private int _x, _y, _rowHeight;

        public int Channel => channel;

        /// <summary>Places a field and returns its texture coordinates (left, top, right, bottom).</summary>
        public Microsoft.Xna.Framework.Vector4 Add(byte[] field, int width, int height)
        {
            if (_x + width > size)
            {
                _x = 0;
                _y += _rowHeight;
                _rowHeight = 0;
            }
            if (_y + height > size)
                throw new InvalidContentException($"Channel {channel} of the UI atlas is full: raise its size or lower its em or icon size.");
            for (int y = 0; y < height; ++y)
            {
                for (int x = 0; x < width; ++x)
                    pixels[((_y + y) * size + _x + x) * 4 + channel] = field[y * width + x];
            }
            var uv = new Microsoft.Xna.Framework.Vector4(_x, _y, _x + width, _y + height) / size;
            _x += width;
            _rowHeight = Math.Max(_rowHeight, height);
            return uv;
        }
    }
}
