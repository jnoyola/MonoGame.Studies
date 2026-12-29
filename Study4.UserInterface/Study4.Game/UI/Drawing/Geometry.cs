using Microsoft.Xna.Framework;

namespace Study4.Game.UI;

/// <summary>A rectangle in floats, Y down.</summary>
public struct RectF(float x, float y, float width, float height)
{
    public float X = x, Y = y, Width = width, Height = height;

    public readonly float Right => X + Width;
    public readonly float Bottom => Y + Height;
    public readonly Vector2 Position => new(X, Y);
    public readonly Vector2 Size => new(Width, Height);
    public readonly Vector2 Centre => new(X + Width * 0.5f, Y + Height * 0.5f);

    public readonly bool Contains(Vector2 p) => p.X >= X && p.Y >= Y && p.X < Right && p.Y < Bottom;
    public readonly RectF Grow(float by) => new(X - by, Y - by, Width + by * 2f, Height + by * 2f);
    public readonly RectF Shrink(Edges by) => new(X + by.Left, Y + by.Top, Width - by.Horizontal, Height - by.Vertical);
    public readonly RectF Move(float x, float y) => new(X + x, Y + y, Width, Height);
}

/// <summary>A length for each side: padding.</summary>
public readonly record struct Edges(float Left, float Top, float Right, float Bottom)
{
    public float Horizontal => Left + Right;
    public float Vertical => Top + Bottom;

    public static Edges Sides(float horizontal, float vertical) => new(horizontal, vertical, horizontal, vertical);
    public static implicit operator Edges(float all) => new(all, all, all, all);
    public static implicit operator Edges((float Horizontal, float Vertical) e) => Sides(e.Horizontal, e.Vertical);
}

/// <summary>A radius for each corner.</summary>
public readonly record struct Corners(float TopLeft, float TopRight, float BottomRight, float BottomLeft)
{
    /// <summary>Fully round: a circle, or a pill's ends. The shader limits a radius to half the box.</summary>
    public static readonly Corners Round = 9999f;
    public static implicit operator Corners(float all) => new(all, all, all, all);
}
