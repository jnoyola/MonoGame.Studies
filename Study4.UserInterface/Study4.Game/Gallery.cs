using Microsoft.Xna.Framework;
using Study4.ContentFramework.Models;
using Study4.Game.UI;

namespace Study4.Game;

/// <summary>
/// Stage 4.1's page: every shape the UI is drawn with, straight from <see cref="UiBatch"/>, on a
/// 1920 by 1080 canvas scaled to the window.
/// </summary>
public sealed class Gallery(UiBatch batch)
{
    private static readonly Color Text = Paint.Rgb(0xF2EEE6);
    private static readonly Color Muted = Paint.Rgb(0xAEB4C4);
    private static readonly Color Gold = Paint.Rgb(0xF0C674);

    private static readonly BoxPaint Panel = new()
    {
        Fill = new Fill(Paint.Rgb(0x1A2033, 0.62f), Paint.Rgb(0x111523, 0.74f)),
        Border = Paint.Rgb(0xFFFFFF, 0.14f), BorderWidth = 1f, Radius = 18f, Glass = true,
        Shadow = new Shadow(Paint.Rgb(0, 0.45f), 36f, 14f),
    };

    private readonly FontFace _medium = batch.Atlas.Face("Medium"), _bold = batch.Atlas.Face("Bold"), _display = batch.Atlas.Face("Display");
    private readonly AtlasGlyph[] _icons = [.. batch.Atlas.Icons.OrderBy(i => i.Key).Select(i => i.Value)];

    public void Draw(int width, int height, float time)
    {
        var scale = MathF.Min(width / 1920f, height / 1080f);
        batch.State.Scale = scale;
        batch.State.Offset = new Vector2(width - 1920f * scale, height - 1080f * scale) * 0.5f;

        Write(_display, "Shapes and Text", 96, 128, new TextStyle("", 64f) { Shadow = Paint.Rgb(0, 0.6f) }, new Fill(Paint.Rgb(0xFFF4D8), Paint.Rgb(0xE3B45E)));
        Write(_medium, "One shader. One draw call. Sharp at any size.", 98, 172, new TextStyle("", 24f) { Shadow = Paint.Rgb(0, 0.5f) }, Muted);

        Materials(960, 66);
        Shapes(new RectF(96, 216, 832, 380));
        Letters(new RectF(960, 216, 864, 380));
        Icons(new RectF(96, 628, 1120, 372));
        Sweeps(new RectF(1248, 628, 576, 372), time);
    }

    private void Shapes(RectF r)
    {
        Card(r, "BOXES");
        var y = r.Y + 84;
        Cell(r.X + 40, y, "Gradient", new BoxPaint { Fill = new Fill(Paint.Rgb(0x6D8DFF), Paint.Rgb(0x3E52C9)), Radius = 14f });
        Cell(r.X + 196, y, "Border", new BoxPaint { Fill = Paint.Rgb(0x0D111C, 0.6f), Border = Gold, BorderWidth = 3f, Radius = 14f });
        Cell(r.X + 352, y, "Corners", new BoxPaint { Fill = Paint.Rgb(0x4FB286), Radius = new Corners(40f, 6f, 40f, 6f) });
        Cell(r.X + 508, y, "Round", new BoxPaint { Fill = new Fill(Paint.Rgb(0xF2788F), Paint.Rgb(0xB03A5B)), Radius = Corners.Round });
        Cell(r.X + 664, y, "Shadow", new BoxPaint { Fill = Paint.Rgb(0xEDE6D6), Radius = 14f, Shadow = new Shadow(Paint.Rgb(0, 0.8f), 22f, 12f) });

        // Glows, and a bar.
        var glow = new BoxPaint { Fill = Paint.Rgb(0x232B44), Border = Gold, BorderWidth = 2f, Radius = 10f, Shadow = new Shadow(Gold.Alpha(0.55f), 26f) };
        batch.Box(new RectF(r.X + 40, r.Y + 284, 240, 56), in glow);
        Write(_bold, "GLOW", r.X + 132, r.Y + 319, new TextStyle("", 20f) { Spacing = 0.08f }, Text);
        var track = new BoxPaint { Fill = Paint.Rgb(0x05070D, 0.8f), Radius = Corners.Round };
        var fill = new BoxPaint { Fill = new Fill(Paint.Rgb(0x8BE08F), Paint.Rgb(0x3C9A57)), Radius = Corners.Round };
        batch.Box(new RectF(r.X + 320, r.Y + 298, 472, 28), in track);
        batch.Box(new RectF(r.X + 324, r.Y + 302, 330, 20), in fill);
    }

    /// <summary>Each material on the same grey box, with a worn edge and light on its border.</summary>
    private void Materials(float x, float y)
    {
        foreach (var name in batch.Atlas.MaterialNames)
        {
            var paint = new BoxPaint
            {
                Fill = new Fill(Paint.Rgb(0x9A9183), Paint.Rgb(0x5E574E)), Border = Paint.Rgb(0xB9AD9A), BorderWidth = 3f, Radius = 6f,
                Finish = new Finish(name, 0.6f, 200f) { Ragged = 4f, Burn = 0.35f, Bevel = 0.7f },
            };
            batch.Box(new RectF(x, y, 94, 88), in paint);
            batch.TextCentred(name, new(x + 47, y + 116), new TextStyle("Medium", 20f) { Shadow = Paint.Rgb(0, 0.6f) }, Muted, onBaseline: true);
            x += 110;
        }
    }

    private void Cell(float x, float y, string name, BoxPaint paint)
    {
        batch.Box(new RectF(x, y, 128, 128), in paint);
        batch.TextCentred(name, new(x + 64, y + 160), new TextStyle("Medium", 22f), Muted, onBaseline: true);
    }

    private void Letters(RectF r)
    {
        Card(r, "TEXT");
        Write(_display, "Study 4", r.X + 40, r.Y + 150, new TextStyle("", 84f), Text);
        Write(_bold, "2,480", r.X + 560, r.Y + 150, new TextStyle("", 84f) { Outline = Paint.Rgb(0x3A1008), OutlineWidth = 5f },
            new Fill(Paint.Rgb(0xFFE08A), Paint.Rgb(0xF08A3C)));
        var y = r.Y + 196;
        foreach (var size in (ReadOnlySpan<float>)[34f, 26f, 20f, 16f, 13f])
        {
            Write(_medium, "Sphinx of black quartz, judge my vow. AVATAR Tyrol", r.X + 40, y += size * 0.62f, new TextStyle("", size), Text);
            y += size * 0.72f;
        }
    }

    private void Icons(RectF r)
    {
        Card(r, "ICONS");
        for (int i = 0; i < _icons.Length; ++i)
        {
            var at = new RectF(r.X + 40 + i % 16 * 65f, r.Y + 80 + i / 16 * 68f, 50f, 50f);
            batch.Icon(in _icons[i], at, new Fill(Paint.Rgb(0xF6EFE0), Paint.Rgb(0xC9B68E)));
        }
    }

    private void Sweeps(RectF r, float time)
    {
        Card(r, "SWEEPS");
        var left = 1f - time * 0.25f % 1f;
        var slot = new BoxPaint
        {
            Fill = new Fill(Paint.Rgb(0x4A65D8), Paint.Rgb(0x25337A)), Border = Paint.Rgb(0xFFFFFF, 0.3f), BorderWidth = 2f, Radius = 16f,
        };
        var cover = new BoxPaint { Fill = Paint.Rgb(0x05070F, 0.72f), Radius = 16f };
        var cooldown = new RectF(r.X + 56, r.Y + 120, 180, 180);
        batch.Box(cooldown, in slot);
        var icon = batch.Atlas.Icon("lightning-storm");
        batch.Icon(in icon, cooldown.Grow(-30f), Text);
        batch.Box(cooldown, in cover, left);

        var ring = new RectF(r.X + 316, r.Y + 110, 200, 200);
        var track = new BoxPaint { Border = Paint.Rgb(0x05070D, 0.7f), BorderWidth = 20f, Radius = Corners.Round };
        var arc = new BoxPaint { Border = Gold, BorderWidth = 20f, Radius = Corners.Round };
        batch.Box(ring, in track);
        batch.Box(ring, in arc, 1f - left);
        Span<char> digits = stackalloc char[8];
        ((int)((1f - left) * 100f)).TryFormat(digits, out var length);
        digits[length++] = '%';
        batch.TextCentred(digits[..length], new(ring.Centre.X, ring.Centre.Y + 16f), new TextStyle("Bold", 44f), Text, onBaseline: true);
    }

    private void Card(RectF r, string title)
    {
        batch.Box(r, in Panel);
        Write(_bold, title, r.X + 40, r.Y + 50, new TextStyle("", 18f) { Spacing = 0.14f }, Gold);
    }

    private void Write(FontFace face, string text, float x, float y, TextStyle style, Fill fill) =>
        batch.Text(face, text, new Vector2(x, y), in style, fill);
}
