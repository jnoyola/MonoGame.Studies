using Microsoft.Xna.Framework;
using Study4.ContentFramework.Models;
using Study4.Game.Scene;
using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>
/// What a mark on a map stands for. The first ones are the <see cref="PlaceKind"/>s, in the same order.
/// </summary>
public enum MarkKind : byte { Quest, Treasure, Supplies, Camp, Gate, Foe, Waypoint, Hero }

/// <summary>
/// What each kind of mark looks like on the minimap, the compass, the map and its legend, the same in every
/// theme.
/// </summary>
public static class MarkKinds
{
    public static readonly (string Name, string Icon, Color Color)[] All =
    [
        ("Quest", "flying-flag", Paint.Rgb(0xFFD75E)),
        ("Treasure", "coins", Paint.Rgb(0xFFA94A)),
        ("Supplies", "backpack", Paint.Rgb(0x9BE38A)),
        ("Camp", "fire-dash", Paint.Rgb(0xFF8A6B)),
        ("Gate", "exit-door", Paint.Rgb(0xC3CCEC)),
        ("Opponents", "crossed-swords", Paint.Rgb(0xFF6A5E)),
        ("Waypoint", "map-pin", Paint.Rgb(0x7FE3FF)),
        ("You", "arrow", Color.White),
    ];

    public static AtlasGlyph[] Icons(UiAtlas atlas) => [.. All.Select(kind => atlas.Icon(kind.Icon))];

    /// <summary>
    /// Where a point of the world is on a map's picture, 0 to 1 from the top left. The picture can be any
    /// drawn with north up over the square that reaches <see cref="Arena.MapReach"/> metres each way.
    /// </summary>
    public static Vector2 OnPicture(Vector3 world) => new Vector2(0.5f) + Flat(world) / (Arena.MapReach * 2f);

    /// <summary>The world as a map lies: metres right (east) and down (south).</summary>
    public static Vector2 Flat(Vector3 world) => new(-world.X, -world.Z);
    public static Vector3 World(Vector2 flat) => new(-flat.X, 0f, -flat.Y);
}

/// <summary>What the player noted on the map.</summary>
public sealed class MapNotes
{
    /// <summary>Near enough to a waypoint to have arrived.</summary>
    private const float Arrival = 2f;

    public readonly bool[] Hidden = new bool[MarkKinds.All.Length];
    /// <summary>Counts changes to the waypoint, for what shows it.</summary>
    public int Version { get; private set; }

    public Vector3? Waypoint
    {
        get;
        set
        {
            field = value;
            ++Version;
        }
    }

    /// <summary>Clears the waypoint once the hero is there.</summary>
    public void Update(Vector3 hero)
    {
        if (Waypoint is { } waypoint && Vector3.DistanceSquared(waypoint, hero) < Arrival * Arrival)
            Waypoint = null;
    }
}
