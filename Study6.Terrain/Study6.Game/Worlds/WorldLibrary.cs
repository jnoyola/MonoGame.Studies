using Study6.Game.Terrain;

namespace Study6.Game.Worlds;

/// <summary>The study's worlds. Each is only data: see <see cref="WorldRecipe"/>.</summary>
public static class WorldLibrary
{
    /// <summary>Alpine valleys between rocky peaks.</summary>
    public static readonly WorldRecipe Highlands = new()
    {
        Name = "Highlands",
        Seed = 7,
        PeakHeight = 560f,
        LandScale = 1700f,
        LandAmount = 0.78f,
        Contrast = 1.7f,
        Rivers = 6,
        Lakes = 5,
        Detail = new DetailSettings { RockHeight = 13f, RockScale = 80f, SoilHeight = 1.5f },
    };
}
