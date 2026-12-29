using Microsoft.Xna.Framework;

namespace Study6.Game.Terrain;

/// <summary>A surface's colours in a world: the pattern's darker and lighter parts, as sRGB.</summary>
public readonly record struct SurfaceColors(Color Low, Color High);

/// <summary>
/// A world as data: the shape of its land, its surfaces, its colours and air. Nothing
/// here knows how it is drawn; that is the <see cref="Rendering.VisualStyle"/>, and any world works in any
/// style.
/// </summary>
public sealed record WorldRecipe
{
    public string Name = "World";
    public int Seed = 1;
    public float WorldSize = 4096f;
    /// <summary>Cells of the simulated map along each side.</summary>
    public int MacroResolution = 512;
    public const float SeaLevel = 0f;

    // Land.
    /// <summary>The highest peak, metres.</summary>
    public float PeakHeight = 420f;
    /// <summary>Width of the largest landforms, metres.</summary>
    public float LandScale = 1500f;
    /// <summary>Share of the map above the sea.</summary>
    public float LandAmount = 0.72f;
    /// <summary>How much mountains stand out: low is hills everywhere, high is ranges over plains.</summary>
    public float Contrast = 2f;
    /// <summary>Uplift of the lowest land against the highest, 0..1.</summary>
    public float Lowland = 0.12f;
    /// <summary>How hard rivers cut: high gives long valleys, low gives rounded highland.</summary>
    public float RiverCutting = 0.011f;
    /// <summary>Steepest simulated slope, rise over run.</summary>
    public float Talus = 1.15f;
    /// <summary>Rounding by soil creep, and filling of valley floors.</summary>
    public float Creep = 0.12f, Deposit = 0.5f;
    public int ErosionRounds = 9;
    /// <summary>
    /// 0 uses the eroded land as it is; above, squeezes the high ground up toward one level, for the
    /// tablelands of canyon country.
    /// </summary>
    public float Plateau;
    public DetailSettings Detail = new();
    public int Rivers = 5, Lakes = 3;
    public bool Road = true;
    /// <summary>An imported 16-bit RAW heightmap to use instead of the simulated land.</summary>
    public string? Heightmap;

    // Surfaces.
    public SurfaceRule[] Rules = [];
    public SurfaceColors[] Palette = [];
    /// <summary>Bands of another colour through the rock: how strong, and how thick the layers are.</summary>
    public float StrataAmount, StrataHeight = 60f;
    public Color StrataColor = Color.White;

    // Air and water.
    public Color SkyTop = new(58, 112, 190), SkyHorizon = new(178, 205, 226);
    public Color Sun = new(255, 240, 214);
    /// <summary>Distance at which haze takes over, metres.</summary>
    public float Visibility = 5200f;
    /// <summary>The sea the world opens with.</summary>
    public SeaState Sea = SeaState.Calm;
    public Color WaterShallow = new(74, 158, 150), WaterDeep = new(16, 56, 82);
    /// <summary>Hour of the day the world opens at.</summary>
    public float Hour = 10f;
    public float CloudCover = 0.45f;
}
