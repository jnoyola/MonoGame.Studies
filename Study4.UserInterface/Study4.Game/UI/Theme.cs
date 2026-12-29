using Microsoft.Xna.Framework;

namespace Study4.Game.UI;

/// <summary>
/// Every colour, text style and box style the screens use, by what it is for. Elements name one
/// (<c>Look = t => t.Button</c>), so a screen never holds a colour and a theme can change while it is open
/// (Godot's Theme, Unity's USS theme sheets, Unreal CommonUI's style assets).
/// </summary>
public sealed record Theme
{
    public required string Name { get; init; }

    // Colours. Ink is for text on a panel; what lies straight on the scene or a darkened one has its own,
    // because a panel can be pale.
    public required Color Ink { get; init; }
    public required Color InkMuted { get; init; }
    public required Color Accent { get; init; }
    public required Color SceneInk { get; init; }
    public required Color SceneInkMuted { get; init; }
    public required Color SceneAccent { get; init; }
    /// <summary>Panels are pale, so colours on them have to be deep.</summary>
    public bool IsPale { get; init; }
    public required Fill Health { get; init; }
    public required Fill Foe { get; init; }
    public required Fill Mana { get; init; }
    /// <summary>What a bar just lost.</summary>
    public required Fill Lost { get; init; }
    public required Color Damage { get; init; }
    public required Color Heal { get; init; }
    public required Color Critical { get; init; }
    /// <summary>Harm to the player, over the scene.</summary>
    public required Color Harm { get; init; }
    /// <summary>A gain and a loss, written on a panel.</summary>
    public required Color Better { get; init; }
    public required Color Worse { get; init; }
    /// <summary>The maps are the ones drawn in ink on paper, not the ones taken from above.</summary>
    public bool DrawnMap { get; init; }
    /// <summary>Laid over the map's picture.</summary>
    public required Color MapTint { get; init; }

    // Text.
    public required TextStyle Title { get; init; }
    public required TextStyle Heading { get; init; }
    public required TextStyle Body { get; init; }
    public required TextStyle Strong { get; init; }
    public required TextStyle Small { get; init; }
    /// <summary>Small spaced capitals over a group.</summary>
    public required TextStyle Caption { get; init; }
    /// <summary>Text over the scene, with nothing behind it.</summary>
    public required TextStyle Overlay { get; init; }
    public required TextStyle Combat { get; init; }

    // Boxes.
    public required Style Panel { get; init; }
    /// <summary>A smaller panel over the game: the abilities, a notice, the quest.</summary>
    public required Style Tray { get; init; }
    public required Style Card { get; init; }
    public required Style Button { get; init; }
    public required Style Primary { get; init; }
    public required Style Tab { get; init; }
    /// <summary>A line of a list or a setting.</summary>
    public required Style Item { get; init; }
    /// <summary>A square that holds an icon: an ability or a thing in a bag.</summary>
    public required Style Slot { get; init; }
    public required Style Track { get; init; }
    public required BarStyle Bar { get; init; }
    public required Style Knob { get; init; }
    public required Style Keycap { get; init; }
    public required Style Badge { get; init; }
    public required Style Divider { get; init; }
    /// <summary>Darkens what is behind a menu.</summary>
    public required Style Scrim { get; init; }
}

/// <summary>How a bar is drawn: its trough, and what fills it. The colour is the bar's own (health, mana).</summary>
public sealed record BarStyle
{
    public required Style Track { get; init; }
    /// <summary>How far the fill keeps from the trough's edge.</summary>
    public float Inset { get; init; } = 2f;
    public Corners Radius { get; init; }
    public CornerShape Corner { get; init; }
    public Finish Finish { get; init; }
    /// <summary>The length of one segment, for a bar that can be counted; 0 for a whole one.</summary>
    public float Segment { get; init; }
}
