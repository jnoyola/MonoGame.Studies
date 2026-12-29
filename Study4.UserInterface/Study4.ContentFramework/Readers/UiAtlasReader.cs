using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Study4.ContentFramework.Models;

namespace Study4.ContentFramework.Readers;

public class UiAtlasReader : ContentTypeReader<UiAtlas>
{
    protected override UiAtlas Read(ContentReader input, UiAtlas existingInstance)
    {
        var size = input.ReadInt32();
        var pixels = input.ReadBytes(size * size * 4);
        var device = ((IGraphicsDeviceService)input.ContentManager.ServiceProvider.GetService(typeof(IGraphicsDeviceService))!).GraphicsDevice;
        var texture = new Texture2D(device, size, size, false, SurfaceFormat.Color);
        texture.SetData(pixels);

        var spread = input.ReadSingle();
        var emSize = input.ReadSingle();
        var iconSize = input.ReadSingle();

        var faces = new FontFace[input.ReadInt32()];
        for (int f = 0; f < faces.Length; ++f)
        {
            var name = input.ReadString();
            var ascent = input.ReadSingle();
            var descent = input.ReadSingle();
            var capHeight = input.ReadSingle();
            var glyphs = new AtlasGlyph[input.ReadInt32()];
            for (int g = 0; g < glyphs.Length; ++g)
                glyphs[g] = ReadGlyph(input);
            var map = input.ReadBytes(FontFace.CharacterLimit);
            var kerning = new short[glyphs.Length * glyphs.Length];
            for (int k = 0; k < kerning.Length; ++k)
                kerning[k] = input.ReadInt16();
            faces[f] = new FontFace
            {
                Name = name, Ascent = ascent, Descent = descent, CapHeight = capHeight,
                Glyphs = glyphs, CharacterToGlyph = map, Kerning = kerning,
            };
        }

        var icons = new Dictionary<string, AtlasGlyph>();
        var iconCount = input.ReadInt32();
        for (int i = 0; i < iconCount; ++i)
        {
            var name = input.ReadString();
            icons[name] = ReadGlyph(input);
        }

        var materialNames = new string[input.ReadInt32()];
        for (int i = 0; i < materialNames.Length; ++i)
            materialNames[i] = input.ReadString();
        var materials = new Texture2D[UiAtlas.MaterialTextures];
        for (int i = 0; i < materials.Length; ++i)
        {
            var levels = input.ReadInt32();
            for (int level = 0; level < levels; ++level)
            {
                var bytes = input.ReadBytes(input.ReadInt32());
                var side = (int)MathF.Sqrt(bytes.Length / 4);
                materials[i] ??= new Texture2D(device, side, side, true, SurfaceFormat.Color);
                materials[i].SetData(level, null, bytes, 0, bytes.Length);
            }
        }
        return new UiAtlas
        {
            MaterialNames = materialNames, Materials = materials,
            Texture = texture, Spread = spread, EmSize = emSize, IconSize = iconSize, Faces = faces, Icons = icons,
        };
    }

    private static AtlasGlyph ReadGlyph(ContentReader input) => new()
    {
        Plane = input.ReadVector4(),
        Uv = input.ReadVector4(),
        Advance = input.ReadSingle(),
        Channel = input.ReadByte(),
    };
}
