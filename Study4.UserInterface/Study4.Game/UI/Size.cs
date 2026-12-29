using Microsoft.Xna.Framework;

namespace Study4.Game.UI;

public enum SizeKind : byte { Fit, Fixed, Grow, Percent }

/// <summary>
/// How long an element is along one axis: as its content, a fixed length, a share of the space left over,
/// or a part of its parent. A number on its own is a fixed length in UI units.
/// </summary>
public readonly record struct Size(SizeKind Kind, float Value)
{
    public static readonly Size Fit = new(SizeKind.Fit, 0f);
    public static Size Grow(float weight = 1f) => new(SizeKind.Grow, weight);
    /// <summary>A part of the parent's inner size, 0 to 1.</summary>
    public static Size Percent(float part) => new(SizeKind.Percent, part);
    public static implicit operator Size(float length) => new(SizeKind.Fixed, length);
}

/// <summary>How an element places its children.</summary>
public enum Flow : byte
{
    /// <summary>On top of each other, each where its <see cref="Element.Anchor"/> says.</summary>
    Stack,
    Row,
    Column,
    /// <summary>In rows of <see cref="Element.Columns"/>, every cell as wide as the others.</summary>
    Grid,
    /// <summary>In a row that goes on below when it is full, as words do. The gap is between those in a row.</summary>
    Wrap,
}

/// <summary>Where children go across the flow.</summary>
public enum Align : byte { Start, Center, End, Stretch }

/// <summary>Where children go along the flow, when there is space left.</summary>
public enum Justify : byte { Start, Center, End, SpaceBetween }

/// <summary>
/// A point of the parent that the same point of an element is held to, 0 to 1 on each axis: the top right
/// corner stays in the top right corner on any screen (Unity's and Godot's anchors).
/// </summary>
public static class Anchors
{
    public static readonly Vector2 TopLeft = new(0f, 0f), Top = new(0.5f, 0f), TopRight = new(1f, 0f);
    public static readonly Vector2 Left = new(0f, 0.5f), Center = new(0.5f, 0.5f), Right = new(1f, 0.5f);
    public static readonly Vector2 BottomLeft = new(0f, 1f), Bottom = new(0.5f, 1f), BottomRight = new(1f, 1f);
}
