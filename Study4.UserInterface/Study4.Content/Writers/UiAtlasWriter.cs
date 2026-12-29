using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Content.Pipeline.Serialization.Compiler;
using Study4.Content.WritableContent;
using Study4.ContentFramework.Models;
using Study4.ContentFramework.Readers;

namespace Study4.Content.Writers;

[ContentTypeWriter]
public class UiAtlasWriter : ContentTypeWriter<UiAtlasContent>
{
    public override string GetRuntimeReader(TargetPlatform targetPlatform) =>
        typeof(UiAtlasReader).AssemblyQualifiedName ?? throw new Exception("Failed to find UiAtlasReader.");

    public override string GetRuntimeType(TargetPlatform targetPlatform) =>
        typeof(UiAtlas).AssemblyQualifiedName ?? throw new Exception("Failed to find UiAtlas.");

    protected override void Write(ContentWriter output, UiAtlasContent value)
    {
        output.Write(value.Size);
        output.Write(value.Pixels);
        output.Write(value.Spread);
        output.Write(value.EmSize);
        output.Write(value.IconSize);

        output.Write(value.Faces.Length);
        foreach (var face in value.Faces)
        {
            output.Write(face.Name);
            output.Write(face.Ascent);
            output.Write(face.Descent);
            output.Write(face.CapHeight);
            output.Write(face.Glyphs.Length);
            foreach (var glyph in face.Glyphs)
                WriteGlyph(output, glyph);
            output.Write(face.CharacterToGlyph);
            foreach (var kern in face.Kerning)
                output.Write(kern);
        }

        output.Write(value.Icons.Count);
        foreach (var (name, icon) in value.Icons)
        {
            output.Write(name);
            WriteGlyph(output, icon);
        }

        output.Write(value.MaterialNames.Length);
        foreach (var name in value.MaterialNames)
            output.Write(name);
        foreach (var texture in value.Materials)
        {
            output.Write(texture.Length);
            foreach (var level in texture)
            {
                output.Write(level.Length);
                output.Write(level);
            }
        }
    }

    private static void WriteGlyph(ContentWriter output, AtlasGlyph glyph)
    {
        output.Write(glyph.Plane);
        output.Write(glyph.Uv);
        output.Write(glyph.Advance);
        output.Write(glyph.Channel);
    }
}
