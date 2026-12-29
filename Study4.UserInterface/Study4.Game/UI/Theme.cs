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

    // Colours.
    public required Color Ink { get; init; }
    public required Color InkMuted { get; init; }
    public required Color Accent { get; init; }
    public required Fill Health { get; init; }
    public required Fill Foe { get; init; }
    public required Fill Mana { get; init; }
    /// <summary>What a bar just lost.</summary>
    public required Fill Lost { get; init; }
    public required Color Damage { get; init; }
    public required Color Heal { get; init; }
    public required Color Critical { get; init; }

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
    public required Style Card { get; init; }
    public required Style Button { get; init; }
    public required Style Primary { get; init; }
    public required Style Tab { get; init; }
    /// <summary>A line of a list or a setting.</summary>
    public required Style Item { get; init; }
    /// <summary>A square that holds an icon: an ability or a thing in a bag.</summary>
    public required Style Slot { get; init; }
    public required Style Track { get; init; }
    public required Style Knob { get; init; }
    public required Style Keycap { get; init; }
    public required Style Badge { get; init; }
    public required Style Divider { get; init; }
    /// <summary>Darkens what is behind a menu.</summary>
    public required Style Scrim { get; init; }
}

public static class Themes
{
    /// <summary>What distinguishes one theme from another; the rest follows from it.</summary>
    private sealed record Palette
    {
        public required string Name;
        public required Color Ink, InkMuted, Accent, AccentDeep, OnAccent;
        public required Fill Surface;
        public required Color Raised, Sunken, Line;
        public required string DisplayFace;
        public required float Radius;
        public required float LineWidth;
        public bool Glass = true;
        public bool Capitals;
    }

    public static readonly Theme Ember = Build(new Palette
    {
        Name = "Ember",
        Ink = Paint.Rgb(0xF4EFE4), InkMuted = Paint.Rgb(0xB3B4C2),
        Accent = Paint.Rgb(0xF2C46D), AccentDeep = Paint.Rgb(0xC98A35), OnAccent = Paint.Rgb(0x2A1A08),
        Surface = new Fill(Paint.Rgb(0x1C2133, 0.70f), Paint.Rgb(0x10131F, 0.82f)),
        Raised = Paint.Rgb(0xFFFFFF, 0.065f), Sunken = Paint.Rgb(0x05070D, 0.55f), Line = Paint.Rgb(0xFFE9C4, 0.16f),
        DisplayFace = "Display", Radius = 12f, LineWidth = 1.5f,
    });

    public static readonly Theme Signal = Build(new Palette
    {
        Name = "Signal",
        Ink = Paint.Rgb(0xEAF6FA), InkMuted = Paint.Rgb(0x9DB6C2),
        Accent = Paint.Rgb(0x5FE0E6), AccentDeep = Paint.Rgb(0x1F9FB4), OnAccent = Paint.Rgb(0x04222A),
        Surface = new Fill(Paint.Rgb(0x0D2430, 0.66f), Paint.Rgb(0x07131B, 0.82f)),
        Raised = Paint.Rgb(0x9FEAFF, 0.075f), Sunken = Paint.Rgb(0x02090D, 0.6f), Line = Paint.Rgb(0x8FEFFF, 0.24f),
        DisplayFace = "Bold", Radius = 3f, LineWidth = 1.5f, Capitals = true,
    });

    /// <summary>For players who need it: solid backgrounds, white on black, and heavy outlines.</summary>
    public static readonly Theme Contrast = Build(new Palette
    {
        Name = "High contrast",
        Ink = Color.White, InkMuted = Paint.Rgb(0xE4E4E4),
        Accent = Paint.Rgb(0xFFE600), AccentDeep = Paint.Rgb(0xFFE600), OnAccent = Color.Black,
        Surface = Color.Black,
        Raised = Paint.Rgb(0x1A1A1A), Sunken = Paint.Rgb(0x262626), Line = Color.White,
        DisplayFace = "Bold", Radius = 4f, LineWidth = 2f, Glass = false,
    });

    public static readonly Theme[] All = [Ember, Signal, Contrast];

    private static Theme Build(Palette p)
    {
        var radius = p.Radius;
        var glow = new Shadow(p.Accent.Alpha(0.42f), 20f);
        var none = new Shadow(p.Accent.Alpha(0f), 20f);
        var accent = new Fill(p.Accent, p.AccentDeep);
        var overlay = Paint.Rgb(0, 0.75f);

        var button = new Style
        {
            Fill = p.Raised, Border = p.Line, BorderWidth = p.LineWidth, Radius = radius * 0.75f, Shadow = none, Ink = p.Ink,
            Selected = new() { Fill = p.Accent.Alpha(0.2f), Border = p.Accent.Alpha(0.6f) },
            Focused = new() { Fill = accent, Border = p.Accent, Ink = p.OnAccent, Shadow = glow, Scale = 1.02f },
            Pressed = new() { Scale = 0.965f },
            Disabled = new() { Opacity = 0.4f },
        };
        return new Theme
        {
            Name = p.Name,
            Ink = p.Ink, InkMuted = p.InkMuted, Accent = p.Accent,
            Health = new Fill(Paint.Rgb(0x8FE388), Paint.Rgb(0x3F9E58)),
            Foe = new Fill(Paint.Rgb(0xF4796B), Paint.Rgb(0xB5303A)),
            Mana = new Fill(Paint.Rgb(0x7FB6FF), Paint.Rgb(0x3B62D6)),
            Lost = Paint.Rgb(0xFFF1D6),
            Damage = Paint.Rgb(0xFFF6E8), Heal = Paint.Rgb(0x9BF09B), Critical = Paint.Rgb(0xFFC04D),

            Title = new TextStyle(p.DisplayFace, 60f) { LineHeight = 1.15f, Spacing = p.Capitals ? 0.04f : 0f },
            Heading = new TextStyle(p.DisplayFace, 34f) { LineHeight = 1.2f, Spacing = p.Capitals ? 0.03f : 0f },
            Body = new TextStyle("Medium", 23f),
            Strong = new TextStyle("Bold", 23f),
            Small = new TextStyle("Medium", 19f),
            Caption = new TextStyle("Bold", 17f) { Spacing = 0.13f },
            Overlay = new TextStyle("Bold", 20f) { Outline = overlay, OutlineWidth = 1.5f, Shadow = overlay },
            Combat = new TextStyle("Bold", 40f) { Outline = Paint.Rgb(0x1C0A05, 0.9f), OutlineWidth = 3f, Tabular = true },

            Panel = new Style
            {
                Fill = p.Surface, Border = p.Line, BorderWidth = p.LineWidth, Radius = radius * 1.5f, Glass = p.Glass,
                Shadow = new Shadow(Paint.Rgb(0, 0.5f), 34f, 12f),
            },
            Card = new Style { Fill = p.Raised, Border = p.Line.Alpha(p.Glass ? 0.6f : 1f), BorderWidth = 1f, Radius = radius },
            Button = button,
            Primary = button with { Fill = p.Accent.Alpha(0.16f), Border = p.Accent.Alpha(0.7f), Ink = p.Accent },
            Tab = new Style
            {
                Radius = radius * 0.75f, Ink = p.InkMuted, Border = p.Accent.Alpha(0f), BorderWidth = p.LineWidth,
                Selected = new() { Fill = p.Accent.Alpha(0.16f), Ink = p.Accent, Border = p.Accent.Alpha(0.5f) },
                Focused = new() { Fill = p.Accent.Alpha(0.28f), Ink = p.Ink, Border = p.Accent },
                Pressed = new() { Scale = 0.97f },
            },
            Item = new Style
            {
                Radius = radius * 0.75f, Ink = p.Ink, Border = p.Accent.Alpha(0f), BorderWidth = p.LineWidth,
                Focused = new() { Fill = p.Accent.Alpha(p.Glass ? 0.13f : 0.3f), Border = p.Accent.Alpha(0.85f) },
                Disabled = new() { Opacity = 0.4f },
            },
            Slot = new Style
            {
                Fill = p.Sunken, Border = p.Line, BorderWidth = p.LineWidth, Radius = radius, Shadow = none, Ink = p.Ink,
                Selected = new() { Border = p.Accent },
                Focused = new() { Border = p.Accent, BorderWidth = 3f, Shadow = glow, Scale = 1.06f },
                Pressed = new() { Scale = 0.94f },
                Disabled = new() { Opacity = 0.35f },
            },
            Track = new Style { Fill = p.Sunken, Border = p.Line, BorderWidth = 1f, Radius = p.Radius < 6f ? 2f : Corners.Round },
            Knob = new Style { Fill = p.Ink, Radius = p.Radius < 6f ? 3f : Corners.Round, Shadow = new Shadow(Paint.Rgb(0, 0.5f), 8f, 2f) },
            Keycap = new Style
            {
                Fill = new Fill(Paint.Rgb(0x343A4D, 0.95f), Paint.Rgb(0x1D2130, 0.95f)), Border = Paint.Rgb(0xFFFFFF, 0.35f), BorderWidth = 1f,
                Radius = 6f, Ink = Paint.Rgb(0xFFFFFF),
            },
            Badge = new Style { Fill = p.Glass ? Paint.Rgb(0x161A28, 0.94f) : Color.Black, Border = p.Accent, BorderWidth = 2f, Radius = Corners.Round, Ink = p.Accent },
            Divider = new Style { Fill = p.Line },
            Scrim = new Style { Fill = new Fill(Paint.Rgb(0x04060C, 0.55f), Paint.Rgb(0x04060C, 0.8f)) },
        };
    }
}
