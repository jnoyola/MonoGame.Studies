using System.Text.Json;
using Microsoft.Xna.Framework.Content.Pipeline;

namespace Study5.Content.Importers;

/// <summary>What the weapon paths are worked out from: files under the content's root, and definitions by ID.</summary>
/// <param name="Cuts">Whose arm swings which one-handed cuts.</param>
public sealed record WeaponPathsSource(string Model, string Animations, Dictionary<string, string[]> Cuts);

[ContentImporter([".json"], DisplayName = "Weapon Paths - MonoGame.Studies", DefaultProcessor = "WeaponPathsProcessor")]
public class WeaponPathsImporter : ContentImporter<WeaponPathsSource>
{
    public override WeaponPathsSource Import(string filename, ContentImporterContext context) =>
        JsonSerializer.Deserialize<WeaponPathsSource>(File.ReadAllText(filename), JsonSerializerOptions.Web)
        ?? throw new InvalidContentException($"{filename} is empty.");
}
