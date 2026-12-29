using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study6.Game.Input;

namespace Study6.Game;

/// <summary>Prompts for the controls, what is shown and the study's switches. Text is rebuilt only when it changes.</summary>
public sealed class Hud(PlayerControls controls)
{
    private readonly string[] _on = Lines(true), _off = Lines(false);
    private bool? _promptsFor;
    private string _prompts = "";

    private static string[] Lines(bool on)
    {
        var lines = new string[StudyToggle.Count];
        for (int i = 0; i < lines.Length; ++i)
            lines[i] = $"{i + 1}  {StudyToggle.Names[i]}: {(on ? "on" : "off")}";
        return lines;
    }

    public void Draw(SpriteBatch batch, SpriteFont font, Texture2D white, Rectangle screen, bool[] toggles, bool sculpting, string title, string status)
    {
        if (sculpting != _promptsFor)
        {
            _promptsFor = sculpting;
            _prompts = Prompts(sculpting);
        }
        var size = font.MeasureString(_prompts);
        var scale = MathF.Min(1f, (screen.Width - 48f) / size.X);
        var at = new Vector2(screen.Center.X - size.X * scale / 2f, screen.Bottom - size.Y * scale - 18f);
        Panel(batch, white, at, size * scale);
        batch.DrawString(font, _prompts, at, Color.White, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);

        size = font.MeasureString(status);
        at = new Vector2(screen.Center.X - size.X / 2f, at.Y - size.Y - 18f);
        Panel(batch, white, at, size);
        batch.DrawString(font, status, at, new Color(255, 232, 170));

        var origin = new Vector2(screen.Left + 16f, 12f);
        var width = font.MeasureString(title).X;
        for (int i = 0; i < toggles.Length; ++i)
            width = MathF.Max(width, font.MeasureString(toggles[i] ? _on[i] : _off[i]).X);
        Panel(batch, white, origin, new Vector2(width, (toggles.Length + 1) * font.LineSpacing + 6f));
        batch.DrawString(font, title, origin, new Color(255, 232, 170));
        for (int i = 0; i < toggles.Length; ++i)
        {
            var color = toggles[i] == StudyToggle.Defaults[i] ? Color.White : new Color(255, 200, 120);
            batch.DrawString(font, toggles[i] ? _on[i] : _off[i], origin + new Vector2(0f, (i + 1) * font.LineSpacing + 6f), color);
        }
    }

    private static void Panel(SpriteBatch batch, Texture2D white, Vector2 at, Vector2 size)
        => batch.Draw(white, new Rectangle((int)at.X - 10, (int)at.Y - 6, (int)size.X + 20, (int)size.Y + 12), Color.Black * 0.4f);

    private string Prompts(bool sculpting)
    {
        var s = controls.Store;
        int[] actions = sculpting
            ? [controls.Move, controls.Up, controls.Down, controls.Fast, controls.Apply, controls.Undo, controls.NextBrush,
                controls.NextSurface, controls.Narrower, controls.Wider, controls.Mode, controls.World, controls.Style,
                controls.Sea, controls.Earlier, controls.Later]
            : [controls.Move, controls.Jump, controls.Fast, controls.Throw, controls.Roll, controls.Mode, controls.World,
                controls.Style, controls.Sea, controls.Earlier, controls.Later, controls.Respawn, controls.Quit];
        var parts = new List<string>();
        foreach (var action in actions)
        {
            var binding = s.FindBinding(action);
            if (binding >= 0)
                parts.Add($"{ControlNames.Name(in s.Bindings[binding])}  {s.ActionNames[action]}");
        }
        return string.Join("     ", parts);
    }
}
