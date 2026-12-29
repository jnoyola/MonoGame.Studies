using System.Globalization;
using Microsoft.Xna.Framework;
using Study6.Game.Terrain;

namespace Study6.Game;

/// <summary>What to start with, from the command line; for captures and profiles.</summary>
public sealed class LaunchOptions
{
    public int World;
    public int? Style;
    /// <summary>Which of <see cref="SeaState.All"/>, instead of the world's own.</summary>
    public int? Sea;
    public float? Hour;
    /// <summary>Start flying, from this place looking this way (degrees); Y is above the ground.</summary>
    public Vector3? Eye;
    public float Yaw, Pitch;
    /// <summary>Fly over the world by itself: the performance test.</summary>
    public bool Tour;
    /// <summary>Seconds into the tour to start.</summary>
    public float TourFrom;
    /// <summary>Hold each frame until everything it shows is loaded, so a run repeats exactly.</summary>
    public bool Wait;
    public bool HideHud;
    /// <summary>A square 16-bit RAW heightmap to give every world its land.</summary>
    public string? Heightmap;
    /// <summary>Kilometres across every world, instead of its own size: landforms and the simulated map grow with it.</summary>
    public float? Size;

    public static LaunchOptions Parse(string[] args)
    {
        var options = new LaunchOptions { Wait = args.Contains("--agenttools-capture") };
        for (int i = 0; i < args.Length; ++i)
        {
            float Next() => float.Parse(args[++i], CultureInfo.InvariantCulture);
            switch (args[i])
            {
                case "--world": options.World = (int)Next(); break;
                case "--style": options.Style = (int)Next(); break;
                case "--hour": options.Hour = Next(); break;
                case "--sea": options.Sea = (int)Next(); break;
                case "--eye":
                    var p = args[++i].Split(',');
                    options.Eye = new Vector3(float.Parse(p[0], CultureInfo.InvariantCulture),
                        float.Parse(p[1], CultureInfo.InvariantCulture), float.Parse(p[2], CultureInfo.InvariantCulture));
                    break;
                case "--yaw": options.Yaw = Next(); break;
                case "--pitch": options.Pitch = Next(); break;
                case "--tour": options.Tour = true; break;
                case "--tour-from": options.Tour = true; options.TourFrom = Next(); break;
                case "--stream": options.Wait = false; break;
                case "--heightmap": options.Heightmap = args[++i]; break;
                case "--size": options.Size = Next(); break;
                case "--no-hud": options.HideHud = true; break;
            }
        }
        return options;
    }

    /// <summary>A world as asked for here, under its own name, so that its saved edits are its own too.</summary>
    public WorldRecipe Adapt(WorldRecipe recipe)
    {
        if (Heightmap is not null)
            recipe = recipe with { Heightmap = Heightmap, Name = $"{recipe.Name} on {Path.GetFileNameWithoutExtension(Heightmap)}" };
        if (Size is { } kilometres)
        {
            var size = Math.Clamp(kilometres, 1f, 32f) * 1000f;
            var growth = size / recipe.WorldSize;
            recipe = recipe with
            {
                Name = $"{recipe.Name} {size / 1000f:0.#} km",
                WorldSize = size,
                LandScale = recipe.LandScale * MathF.Max(1f, MathF.Sqrt(growth)),
                MacroResolution = growth > 1.5f ? 1024 : recipe.MacroResolution,
            };
        }
        return recipe;
    }
}
