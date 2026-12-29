using Microsoft.Xna.Framework;

namespace Study4.Game.UI;

/// <summary>
/// The themes that ship. Each is a palette, from which <see cref="Build"/> derives every style; what sets one
/// apart beyond that, it changes afterwards. A game with one look would write only one of these.
/// </summary>
public static class Themes
{
    /// <summary>What distinguishes one theme from another; the rest follows from it.</summary>
    private sealed record Palette
    {
        public required string Name;
        public required Color Ink, InkMuted, Accent, AccentDeep, OnAccent;
        // Over the scene, if not the same.
        public Color? SceneInk, SceneInkMuted, SceneAccent;
        public required Fill Surface;
        public required Fill Raised;
        public required Color Sunken, Line;
        public Fill Health = new(Paint.Rgb(0x8FE388), Paint.Rgb(0x3F9E58));
        public Fill Foe = new(Paint.Rgb(0xF4796B), Paint.Rgb(0xB5303A));
        public Fill Mana = new(Paint.Rgb(0x7FB6FF), Paint.Rgb(0x3B62D6));
        public Color Lost = Paint.Rgb(0xFFF1D6);

        // Faces, and how much to enlarge the ones that run small.
        public string Display = "Display", Medium = "Medium", Bold = "Bold";
        public float DisplaySize = 1f, TextSize = 1f;
        public bool Capitals;

        public required float Radius;
        public required float LineWidth;
        public CornerShape Corner;
        public bool Glass, Pale;
        public Finish PanelFinish, ControlFinish, SlotFinish;
        public Ornament Ornament;
    }

    /// <summary>Warm frosted glass: the quiet one, with no materials.</summary>
    public static readonly Theme Ember = Build(new Palette
    {
        Name = "Ember",
        Ink = Paint.Rgb(0xF4EFE4), InkMuted = Paint.Rgb(0xB3B4C2),
        Accent = Paint.Rgb(0xF2C46D), AccentDeep = Paint.Rgb(0xC98A35), OnAccent = Paint.Rgb(0x2A1A08),
        Surface = new Fill(Paint.Rgb(0x1C2133, 0.70f), Paint.Rgb(0x10131F, 0.82f)),
        Raised = Paint.Rgb(0xFFFFFF, 0.065f), Sunken = Paint.Rgb(0x05070D, 0.55f), Line = Paint.Rgb(0xFFE9C4, 0.16f),
        Radius = 12f, LineWidth = 1.5f, Glass = true,
    });

    /// <summary>Iron plates, soot and dried blood.</summary>
    public static readonly Theme Ironbound = Forge(Build(new Palette
    {
        Name = "Ironbound",
        Ink = Paint.Rgb(0xE3D8C6), InkMuted = Paint.Rgb(0xA3937E),
        Accent = Paint.Rgb(0xE08A3A), AccentDeep = Paint.Rgb(0x8A3A14), OnAccent = Paint.Rgb(0xFFF0DA),
        Surface = new Fill(Paint.Rgb(0x3A342E, 0.985f), Paint.Rgb(0x211D1A, 0.985f)),
        Raised = new Fill(Paint.Rgb(0x57493B), Paint.Rgb(0x362C24)), Sunken = Paint.Rgb(0x15110E), Line = Paint.Rgb(0x7D6E5C),
        Health = new Fill(Paint.Rgb(0xC9281B), Paint.Rgb(0x650D09)), Foe = new Fill(Paint.Rgb(0xD08A2E), Paint.Rgb(0x6E3A0E)),
        Mana = new Fill(Paint.Rgb(0x4E86A8), Paint.Rgb(0x1E3A52)), Lost = Paint.Rgb(0xE9C9A0),
        Display = "Blackletter", DisplaySize = 1.18f,
        Radius = 3f, LineWidth = 2.5f,
        PanelFinish = new Finish("grime", 0.42f, 460f) { Burn = 0.62f, Bevel = 0.75f },
        ControlFinish = new Finish("scratched", 0.4f, 300f) { Burn = 0.35f, Bevel = 0.7f },
        SlotFinish = new Finish("pitted", 0.45f, 260f) { Burn = 0.45f, Bevel = 0.6f },
        Ornament = new Ornament("corner-iron", 62f, new Fill(Paint.Rgb(0xA3917A), Paint.Rgb(0x5B4E40))),
    }));

    /// <summary>A traveller's journal: ink on torn, scorched paper.</summary>
    public static readonly Theme Chronicle = Write(Build(new Palette
    {
        Name = "Chronicle",
        Ink = Paint.Rgb(0x2B1C12), InkMuted = Paint.Rgb(0x6A4F35),
        Accent = Paint.Rgb(0x93291B), AccentDeep = Paint.Rgb(0x6E1A12), OnAccent = Paint.Rgb(0xFBEBCB),
        SceneInk = Paint.Rgb(0xF6E8CB), SceneInkMuted = Paint.Rgb(0xCDB995), SceneAccent = Paint.Rgb(0xE9B872),
        Surface = new Fill(Paint.Rgb(0xEAD7AE), Paint.Rgb(0xD6BC8B)),
        Raised = new Fill(Paint.Rgb(0xDEC697), Paint.Rgb(0xCDB07C)), Sunken = Paint.Rgb(0x4A3524), Line = Paint.Rgb(0x5C4028, 0.75f),
        Health = new Fill(Paint.Rgb(0xA52A1C), Paint.Rgb(0x7C1910)), Foe = new Fill(Paint.Rgb(0x3E3A52), Paint.Rgb(0x211E30)),
        Mana = new Fill(Paint.Rgb(0x2F6278), Paint.Rgb(0x1C4256)), Lost = Paint.Rgb(0xD98F63),
        Display = "Fell", DisplaySize = 1.06f, Medium = "Book Medium", Bold = "Book Bold", TextSize = 1.13f,
        Radius = 4f, LineWidth = 1.5f, Pale = true,
        PanelFinish = new Finish("paper", 0.1f, 620f) { Ragged = 9f, Burn = 0.62f },
        ControlFinish = new Finish("grime", 0.12f, 380f) { Ragged = 3f, Burn = 0.2f },
        SlotFinish = new Finish("leather", 0.3f, 300f) { Burn = 0.4f, Bevel = 0.3f },
    }));

    /// <summary>Night glass, drifting smoke and silver scrollwork.</summary>
    public static readonly Theme Astral = Weave(Build(new Palette
    {
        Name = "Astral",
        Ink = Paint.Rgb(0xEDE8FF), InkMuted = Paint.Rgb(0xAFA6D6),
        Accent = Paint.Rgb(0xCDB4FF), AccentDeep = Paint.Rgb(0x7E58D8), OnAccent = Paint.Rgb(0x1B0F3A),
        Surface = new Fill(Paint.Rgb(0x2C1F5C, 0.80f), Paint.Rgb(0x120C2C, 0.90f)),
        Raised = Paint.Rgb(0xB79CFF, 0.13f), Sunken = Paint.Rgb(0x0A0620, 0.72f), Line = Paint.Rgb(0xD9CCFF, 0.42f),
        Health = new Fill(Paint.Rgb(0x7FF5D4), Paint.Rgb(0x1E8E8C)), Foe = new Fill(Paint.Rgb(0xFF8AB0), Paint.Rgb(0xA32466)),
        Mana = new Fill(Paint.Rgb(0xA9A0FF), Paint.Rgb(0x5140C4)),
        Radius = 18f, LineWidth = 1.5f, Corner = CornerShape.Scooped, Glass = true,
        PanelFinish = new Finish("smoke", 0.62f, 760f) { Flows = true },
        ControlFinish = new Finish("smoke", 0.35f, 420f) { Flows = true },
        SlotFinish = new Finish("smoke", 0.5f, 420f) { Flows = true, Burn = 0.3f },
        Ornament = new Ornament("corner-filigree", 66f, new Fill(Paint.Rgb(0xEFE8FF, 0.95f), Paint.Rgb(0xA78BE8, 0.85f)), 9f),
    }));

    /// <summary>A pilot's display: cut corners, a hexagon mesh, and bars in segments.</summary>
    public static readonly Theme Signal = Rig(Build(new Palette
    {
        Name = "Signal",
        Ink = Paint.Rgb(0xEAF6FA), InkMuted = Paint.Rgb(0x9DB6C2),
        Accent = Paint.Rgb(0x5FE0E6), AccentDeep = Paint.Rgb(0x1F9FB4), OnAccent = Paint.Rgb(0x04222A),
        Surface = new Fill(Paint.Rgb(0x0D2C3A, 0.70f), Paint.Rgb(0x07141C, 0.86f)),
        Raised = Paint.Rgb(0x9FEAFF, 0.09f), Sunken = Paint.Rgb(0x02090D, 0.6f), Line = Paint.Rgb(0x8FEFFF, 0.3f),
        Health = new Fill(Paint.Rgb(0x6FF0C8), Paint.Rgb(0x27B892)), Foe = new Fill(Paint.Rgb(0xFF8A5C), Paint.Rgb(0xD9402E)),
        Mana = new Fill(Paint.Rgb(0x5CC4FF), Paint.Rgb(0x1F7FD6)),
        Display = "Tech Bold", Medium = "Tech Medium", Bold = "Tech Bold", DisplaySize = 0.94f, TextSize = 0.96f, Capitals = true,
        Radius = 12f, LineWidth = 1.5f, Corner = CornerShape.Cut, Glass = true,
        PanelFinish = new Finish("hex", 0.4f, 210f), ControlFinish = new Finish("hex", 0.22f, 150f), SlotFinish = new Finish("hex", 0.3f, 120f),
        Ornament = new Ornament("corner-bracket", 34f, Paint.Rgb(0x5FE0E6, 0.9f), -5f),
    }));

    /// <summary>For players who need it: solid backgrounds, white on black, and heavy outlines.</summary>
    public static readonly Theme Contrast = Build(new Palette
    {
        Name = "High contrast",
        Ink = Color.White, InkMuted = Paint.Rgb(0xE4E4E4),
        Accent = Paint.Rgb(0xFFE600), AccentDeep = Paint.Rgb(0xFFE600), OnAccent = Color.Black,
        Surface = Color.Black,
        Raised = Paint.Rgb(0x1A1A1A), Sunken = Paint.Rgb(0x262626), Line = Color.White,
        Display = "Bold", Radius = 4f, LineWidth = 2f,
    });

    public static readonly Theme[] All = [Chronicle, Ember, Ironbound, Astral, Signal, Contrast];

    /// <summary>Bars like blood smeared along an iron trough, and headings pressed into the plate.</summary>
    private static Theme Forge(Theme t) => t with
    {
        Title = t.Title with { Shadow = Color.Black.Alpha(0.9f) },
        Heading = t.Heading with { Shadow = Color.Black.Alpha(0.9f) },
        Panel = t.Panel with { BorderWidth = 5f },
        Tray = t.Tray with { BorderWidth = 3.5f },
        Bar = t.Bar with
        {
            Track = t.Bar.Track with
            {
                Fill = new Fill(Paint.Rgb(0x0B0807), Paint.Rgb(0x1C1511)), Border = Paint.Rgb(0x857460), BorderWidth = 2.5f,
                Finish = new Finish("scratched", 0.45f, 240f) { Bevel = 0.8f },
            },
            Inset = 3f, Radius = 1f, Finish = new Finish("flaked", 0.6f, 170f) { Ragged = 3.5f, Burn = 0.45f },
        },
    };

    /// <summary>Bars like strokes of a dry brush, and boxes drawn with a pen.</summary>
    private static Theme Write(Theme t) => t with
    {
        DrawnMap = true, MapTint = Color.White,
        Panel = t.Panel with { BorderWidth = 0f, InnerLine = 20f, Border = Paint.Rgb(0x5C4028, 0.55f) },
        Tray = t.Tray with { BorderWidth = 0f, Finish = t.Panel.Finish with { Ragged = 6f, Burn = 0.5f } },
        // In ink: the accent is a red that would warn rather than invite.
        Primary = t.Button with { Fill = new Fill(Paint.Rgb(0x5A4029), Paint.Rgb(0x3A2717)), Border = Paint.Rgb(0x2B1C12, 0.9f), Ink = Paint.Rgb(0xF8E9C8) },
        Card = t.Card with { Fill = Paint.Rgb(0x8A6A42, 0.12f), Border = Paint.Rgb(0x5C4028, 0.45f), Finish = default },
        Bar = t.Bar with
        {
            Track = t.Bar.Track with
            {
                Fill = Paint.Rgb(0xE2CC9F, 0.94f), Border = default, BorderWidth = 0f,
                Finish = new Finish("scratched", 0.2f, 330f) { Ragged = 4f, Burn = 0.5f },
            },
            Inset = 2.5f, Radius = 2f, Finish = new Finish("scratched", 0.55f, 260f) { Ragged = 7f },
        },
    };

    /// <summary>Bars like vials of something luminous, and a second line inside every frame.</summary>
    private static Theme Weave(Theme t) => t with
    {
        Panel = t.Panel with { InnerLine = 9f },
        Tray = t.Tray with { InnerLine = 6f },
        Bar = t.Bar with
        {
            Track = t.Bar.Track with { Radius = Corners.Round, Corner = CornerShape.Round }, Radius = Corners.Round, Corner = CornerShape.Round, Inset = 3f,
            Finish = new Finish("smoke", 0.75f, 190f) { Flows = true, Burn = 0.35f },
        },
    };

    /// <summary>Bars in segments.</summary>
    private static Theme Rig(Theme t) => t with
    {
        Bar = t.Bar with { Segment = 20f, Inset = 3f, Finish = new Finish("scratched", 0.25f, 260f) },
        Track = t.Track with { Radius = 2f, Corner = CornerShape.Round },
    };

    private static Theme Build(Palette p)
    {
        var radius = p.Radius;
        var glow = new Shadow(p.Accent.Alpha(0.42f), 20f);
        var none = new Shadow(p.Accent.Alpha(0f), 20f);
        var accent = new Fill(p.Accent, p.AccentDeep);
        var overlay = Paint.Rgb(0, 0.75f);
        // In a dark theme a tint of the accent shows on anything; on paper it takes more of it.
        var tint = p.Pale ? 1.5f : 1f;
        var sceneInk = p.SceneInk ?? p.Ink;
        var sceneAccent = p.SceneAccent ?? p.Accent;
        var isBlack = p.Surface.Top == Color.Black;

        var panel = new Style
        {
            Fill = p.Surface, Border = p.Line, BorderWidth = p.LineWidth, Radius = radius * 1.5f, Corner = p.Corner, Glass = p.Glass, Ink = p.Ink,
            Finish = p.PanelFinish, Ornament = p.Ornament, Shadow = new Shadow(Paint.Rgb(0, 0.5f), 34f, 12f),
        };
        var button = new Style
        {
            Fill = p.Raised, Border = p.Line, BorderWidth = p.LineWidth, Radius = radius * 0.75f, Corner = p.Corner,
            Finish = p.ControlFinish, Shadow = none, Ink = p.Ink,
            Selected = new() { Fill = p.Accent.Alpha(0.2f * tint), Border = p.Accent.Alpha(0.6f) },
            Focused = new() { Fill = accent, Border = p.Accent, Ink = p.OnAccent, Shadow = glow, Scale = 1.02f },
            Pressed = new() { Scale = 0.965f },
            Disabled = new() { Opacity = 0.4f },
        };
        var round = p.Radius >= 6f && p.Corner == CornerShape.Round;
        var track = new Style
        {
            Fill = p.Sunken, Border = p.Line, BorderWidth = 1f, Ink = Color.White,
            Radius = round ? Corners.Round : p.Corner == CornerShape.Round ? 2f : radius * 0.5f, Corner = p.Corner,
        };
        // The highlight can be on the line, or on a button inside it.
        var highlighted = new StyleChange { Fill = p.Accent.Alpha(isBlack ? 0.3f : 0.13f * tint), Border = p.Accent.Alpha(0.85f) };
        return new Theme
        {
            Name = p.Name, IsPale = p.Pale,
            Ink = p.Ink, InkMuted = p.InkMuted, Accent = p.Accent,
            SceneInk = sceneInk, SceneInkMuted = p.SceneInkMuted ?? p.InkMuted, SceneAccent = sceneAccent,
            Health = p.Health, Foe = p.Foe, Mana = p.Mana, Lost = p.Lost,
            Damage = Paint.Rgb(0xFFF6E8), Heal = Paint.Rgb(0x9BF09B), Critical = Paint.Rgb(0xFFC04D), Harm = Paint.Rgb(0xFF7362),
            Better = p.Pale ? Paint.Rgb(0x2C6B2A) : Paint.Rgb(0x9BF09B), Worse = p.Pale ? Paint.Rgb(0xA3271A) : Paint.Rgb(0xF4796B),
            MapTint = Color.Lerp(Color.White, p.Pale ? p.Surface.Top : sceneAccent, 0.45f),

            Title = new TextStyle(p.Display, 60f * p.DisplaySize) { LineHeight = 1.15f, Spacing = p.Capitals ? 0.04f : 0f },
            Heading = new TextStyle(p.Display, 34f * p.DisplaySize) { LineHeight = 1.2f, Spacing = p.Capitals ? 0.03f : 0f },
            Body = new TextStyle(p.Medium, 23f * p.TextSize),
            Strong = new TextStyle(p.Bold, 23f * p.TextSize),
            Small = new TextStyle(p.Medium, 19f * p.TextSize),
            Caption = new TextStyle(p.Bold, 17f * p.TextSize) { Spacing = 0.13f },
            Overlay = new TextStyle(p.Bold, 20f * p.TextSize) { Outline = overlay, OutlineWidth = 1.5f, Shadow = overlay },
            Combat = new TextStyle(p.Bold, 40f * p.TextSize) { Outline = Paint.Rgb(0x1C0A05, 0.9f), OutlineWidth = 3f, Tabular = true },

            Panel = panel,
            Tray = panel with
            {
                Ornament = p.Ornament with { Size = p.Ornament.Size * 0.5f, Inset = p.Ornament.Inset * 0.6f },
                Shadow = new Shadow(Paint.Rgb(0, 0.4f), 20f, 6f), Radius = radius,
            },
            Card = new Style
            {
                Fill = p.Raised.Top.A == 255 && p.PanelFinish.Material != null ? p.Sunken.Alpha(0.55f) : p.Raised,
                Border = p.Line.Alpha(p.Surface.Top.A < 255 ? 0.6f : 1f), BorderWidth = 1f,
                Radius = radius, Corner = p.Corner, Finish = p.SlotFinish, Ink = p.Ink,
            },
            Button = button,
            Primary = button with { Fill = p.Accent.Alpha(0.16f), Border = p.Accent.Alpha(0.7f), Ink = p.Accent },
            Tab = new Style
            {
                Radius = radius * 0.75f, Corner = p.Corner, Ink = p.InkMuted, Border = p.Accent.Alpha(0f), BorderWidth = p.LineWidth,
                Selected = new() { Fill = p.Accent.Alpha(0.16f * tint), Ink = p.Accent, Border = p.Accent.Alpha(0.5f) },
                Focused = new() { Fill = p.Accent.Alpha(0.28f * tint), Ink = p.Ink, Border = p.Accent },
                Pressed = new() { Scale = 0.97f },
            },
            Item = new Style
            {
                Radius = radius * 0.75f, Corner = p.Corner, Ink = p.Ink, Border = p.Accent.Alpha(0f), BorderWidth = p.LineWidth,
                Focused = highlighted, Selected = highlighted,
                Disabled = new() { Opacity = 0.4f },
            },
            Slot = new Style
            {
                Fill = p.Sunken, Border = p.Line, BorderWidth = p.LineWidth, Radius = radius, Corner = p.Corner,
                Finish = p.SlotFinish, Shadow = none, Ink = sceneInk,
                Selected = new() { Border = sceneAccent },
                Focused = new() { Border = sceneAccent, BorderWidth = 3f, Shadow = p.Pale ? new Shadow(p.Accent.Alpha(0.7f), 14f) : glow, Scale = 1.06f },
                Pressed = new() { Scale = 0.94f },
                Disabled = new() { Opacity = 0.35f },
            },
            Track = track,
            Bar = new BarStyle { Track = track, Radius = track.Radius, Corner = p.Corner },
            Knob = new Style { Fill = p.Ink, Radius = round ? Corners.Round : 3f, Shadow = new Shadow(Paint.Rgb(0, 0.5f), 8f, 2f) },
            Keycap = new Style
            {
                Fill = new Fill(Paint.Rgb(0x343A4D, 0.95f), Paint.Rgb(0x1D2130, 0.95f)), Border = Paint.Rgb(0xFFFFFF, 0.35f), BorderWidth = 1f,
                Radius = 6f, Ink = Paint.Rgb(0xFFFFFF),
            },
            Badge = new Style
            {
                Fill = isBlack ? Color.Black : p.Pale ? p.Surface : p.Surface.Bottom with { A = 242 },
                Border = p.Pale ? p.Line : p.Accent, BorderWidth = p.PanelFinish.Bevel > 0f ? 4f : 2f,
                Radius = Corners.Round, Ink = p.Accent, Finish = p.PanelFinish with { Ragged = 0f, Flows = false },
            },
            Divider = new Style { Fill = p.Line },
            Scrim = new Style { Fill = new Fill(Paint.Rgb(0x04060C, 0.55f), Paint.Rgb(0x04060C, 0.8f)) },
        };
    }
}
