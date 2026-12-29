using System.Text.Json;
using Microsoft.Xna.Framework.Content.Pipeline;

namespace Study4.Content.Importers;

/// <summary>
/// What a .uiatlas file says: the faces and the folders of icons and materials to pack, and how finely.
/// </summary>
public sealed record UiAtlasDescription(int Size, int EmSize, int IconSize, int Spread, UiAtlasFace[] Faces, string Icons, string Materials)
{
    /// <summary>The folder the description's paths start from.</summary>
    public string Folder { get; init; } = "";
}

public sealed record UiAtlasFace(string Name, string File);

[ContentImporter([".uiatlas"], DisplayName = "UI Atlas - MonoGame.Studies", DefaultProcessor = "UiAtlasProcessor")]
public class UiAtlasImporter : ContentImporter<UiAtlasDescription>
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public override UiAtlasDescription Import(string filename, ContentImporterContext context) =>
        JsonSerializer.Deserialize<UiAtlasDescription>(File.ReadAllText(filename), Options)! with
        {
            Folder = Path.GetDirectoryName(Path.GetFullPath(filename))!,
        };
}
