using Microsoft.Xna.Framework;
using Study6.Game.Rendering;
using Study6.Game.Terrain;

namespace Study6.Game.Worlds;

/// <summary>A world and the style it is first shown in.</summary>
public sealed record WorldPreset(WorldRecipe Recipe, VisualStyle Style);

/// <summary>The study's worlds. Each is only data: see <see cref="WorldRecipe"/>.</summary>
public static class WorldLibrary
{
    private static SurfaceColors C(int low, int high) => new(Rgb(low), Rgb(high));
    private static Color Rgb(int hex) => new(hex >> 16 & 255, hex >> 8 & 255, hex & 255);

    /// <summary>Alpine valleys: meadows below, rock and snow above, lakes and rivers between.</summary>
    public static readonly WorldRecipe Highlands = new()
    {
        Name = "Highlands",
        Sea = SeaState.Breezy,
        Seed = 7,
        PeakHeight = 560f,
        LandScale = 1700f,
        LandAmount = 0.78f,
        Contrast = 1.7f,
        Rivers = 6,
        Lakes = 5,
        Detail = new DetailSettings { RockHeight = 13f, RockScale = 80f, SoilHeight = 1.5f },
        Palette = [C(0x34502a, 0x6d8a48), C(0x59683a, 0x92955c), C(0x4d3b2a, 0x83694a), C(0x9c8b66, 0xd6c79c), C(0x57564f, 0x99968b), C(0x4a4843, 0x9a958a), C(0xc9d6e6, 0xfafcff), C(0x6e5d46, 0xa8926d)],
        StrataAmount = 0.25f,
        StrataHeight = 70f,
        StrataColor = Rgb(0x6d6558),
        Rules =
        [
            new(Surface.Grass),
            new(Surface.Meadow) { Patches = 0.36f },
            new(Surface.Meadow) { HeightFrom = 170f, HeightSoft = 45f, HeightNoise = 60f, Strength = 0.85f },
            new(Surface.Dirt) { Patches = 0.16f, FinePatches = true, Strength = 0.8f },
            new(Surface.Dirt) { SlopeFrom = 27f, SlopeSoft = 5f, Patches = 0.6f, Strength = 0.75f },
            new(Surface.Gravel) { HeightFrom = 260f, HeightSoft = 30f, HeightNoise = 90f, SlopeFrom = 18f, SlopeSoft = 8f },
            new(Surface.Sand) { HeightTo = 1.6f, HeightSoft = 0.9f, HeightNoise = 1f, SlopeTo = 22f },
            new(Surface.Rock) { SlopeFrom = 40f, SlopeSoft = 5f },
            new(Surface.Snow) { HeightFrom = 335f, HeightSoft = 28f, HeightNoise = 85f, SlopeTo = 44f, SlopeSoft = 7f },
        ],
        SkyTop = Rgb(0x3a70be),
        SkyHorizon = Rgb(0xb2cde2),
        Hour = 9.2f,
    };

    /// <summary>Round green islands in a warm shallow sea.</summary>
    public static readonly WorldRecipe Isles = new()
    {
        Name = "Isles",
        Seed = 23,
        PeakHeight = 190f,
        LandScale = 900f,
        LandAmount = 0.46f,
        Contrast = 1.1f,
        Lowland = 0.3f,
        RiverCutting = 0.007f,
        Creep = 0.4f,
        Deposit = 0.7f,
        Rivers = 4,
        Lakes = 2,
        Detail = new DetailSettings { RockHeight = 10f, RockScale = 55f, SoilHeight = 1.8f, SoilScale = 46f, Terraces = 0.5f, TerraceStep = 24f, TerraceFrom = 12f },
        Palette = [C(0x4c9438, 0x8cc850), C(0x8fb544, 0xc8d868), C(0x8a6440, 0xb98e5c), C(0xe0c88c, 0xfaeec2), C(0x9a9484, 0xc9c2ae), C(0x85786c, 0xcdbfa8), C(0xe8f0f8, 0xffffff), C(0xc4a470, 0xe4cc98)],
        StrataAmount = 0.22f,
        StrataHeight = 60f,
        StrataColor = Rgb(0xb09880),
        Rules =
        [
            new(Surface.Grass),
            new(Surface.Meadow) { Patches = 0.42f },
            new(Surface.Dirt) { SlopeFrom = 31f, SlopeSoft = 3f, Strength = 0.9f },
            new(Surface.Sand) { HeightTo = 3.4f, HeightSoft = 0.8f, HeightNoise = 1.6f, SlopeTo = 26f },
            new(Surface.Rock) { SlopeFrom = 39f, SlopeSoft = 3f },
        ],
        SkyTop = Rgb(0x2f86dc),
        SkyHorizon = Rgb(0xb8e2f2),
        WaterShallow = Rgb(0x55d6c8),
        WaterDeep = Rgb(0x11639c),
        Hour = 10.5f,
        CloudCover = 0.5f,
    };

    /// <summary>Tablelands of banded red rock over dunes and dry washes.</summary>
    public static readonly WorldRecipe Canyon = new()
    {
        Name = "Canyon",
        Sea = SeaState.Still,
        Seed = 41,
        PeakHeight = 270f,
        LandScale = 1300f,
        LandAmount = 0.86f,
        Contrast = 1.25f,
        Lowland = 0.2f,
        RiverCutting = 0.009f,
        Talus = 1.5f,
        Plateau = 0.65f,
        Rivers = 3,
        Lakes = 1,
        Detail = new DetailSettings { RockHeight = 7f, RockScale = 48f, SoilHeight = 0.8f, DuneHeight = 7f, DuneScale = 95f, Terraces = 1f, TerraceStep = 38f, TerraceFrom = 18f },
        Palette = [C(0x7d7340, 0xada05c), C(0x9c7c48, 0xc8a868), C(0x8c4e30, 0xba7a4c), C(0xc87e48, 0xecb478), C(0x8a5a40, 0xc08c68), C(0x8e4028, 0xd07c4c), C(0xe8dcd0, 0xfff8f0), C(0xb07850, 0xd8a47c)],
        StrataAmount = 0.6f,
        StrataHeight = 90f,
        StrataColor = Rgb(0xdca27a),
        Rules =
        [
            new(Surface.Sand),
            new(Surface.Dirt) { Patches = 0.45f },
            new(Surface.Gravel) { SlopeFrom = 14f, SlopeSoft = 5f, Patches = 0.62f },
            new(Surface.Meadow) { FlowFrom = 0.32f, FlowSoft = 0.12f, SlopeTo = 18f, Patches = 0.6f, Strength = 0.8f },
            new(Surface.Grass) { FlowFrom = 0.6f, FlowSoft = 0.12f, SlopeTo = 16f, Strength = 0.8f },
            new(Surface.Rock) { SlopeFrom = 33f, SlopeSoft = 4f },
        ],
        SkyTop = Rgb(0x3f7cc0),
        SkyHorizon = Rgb(0xe6d2b8),
        Sun = Rgb(0xffeacc),
        WaterShallow = Rgb(0x6aa890),
        WaterDeep = Rgb(0x1f5a60),
        Hour = 16.2f,
        CloudCover = 0.2f,
        Visibility = 6500f,
    };

    /// <summary>Snowfields and frozen ridges.</summary>
    public static readonly WorldRecipe Tundra = new()
    {
        Name = "Tundra",
        Sea = SeaState.Rough,
        Seed = 58,
        PeakHeight = 380f,
        LandScale = 1400f,
        LandAmount = 0.8f,
        Contrast = 1.5f,
        Lowland = 0.18f,
        Rivers = 5,
        Lakes = 5,
        Detail = new DetailSettings { RockHeight = 11f, RockScale = 65f, SoilHeight = 1.9f, SoilScale = 44f, DuneHeight = 1.2f, DuneScale = 42f },
        Palette = [C(0x5c6a4c, 0x8c9468), C(0x7a7860, 0xa8a080), C(0x4c443c, 0x7c7060), C(0x8c8c88, 0xc0c4c4), C(0x5c6068, 0x9ca0a8), C(0x3f444e, 0x868c98), C(0xb8cce6, 0xf8fbff), C(0x8c8c90, 0xccd4dc)],
        StrataAmount = 0.2f,
        StrataHeight = 60f,
        StrataColor = Rgb(0x6c7686),
        Rules =
        [
            new(Surface.Snow),
            new(Surface.Meadow) { Patches = 0.2f, FinePatches = true, HeightTo = 70f, HeightSoft = 30f, Strength = 0.75f },
            new(Surface.Gravel) { SlopeFrom = 34f, SlopeSoft = 5f, Patches = 0.6f },
            new(Surface.Gravel) { HeightTo = 1.5f, HeightSoft = 0.7f, HeightNoise = 0.8f },
            new(Surface.Rock) { SlopeFrom = 41f, SlopeSoft = 5f },
        ],
        SkyTop = Rgb(0x5a86bc),
        SkyHorizon = Rgb(0xd4dfea),
        Sun = Rgb(0xffeedc),
        WaterShallow = Rgb(0x6fa8b4),
        WaterDeep = Rgb(0x1a3e58),
        Hour = 14.6f,
        CloudCover = 0.55f,
        Visibility = 3400f,
    };

    public static readonly WorldPreset[] All =
    [
        new(Highlands, VisualStyle.Natural),
        new(Isles, VisualStyle.Painted),
        new(Canyon, VisualStyle.Natural),
        new(Tundra, VisualStyle.Natural),
    ];
}
