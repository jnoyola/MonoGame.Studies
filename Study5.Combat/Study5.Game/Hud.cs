using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study5.Game.Input;

namespace Study5.Game;

/// <summary>The prompts for the device in use and the study's toggles. Text is rebuilt only when it changes.</summary>
public sealed class Hud(PlayerControls controls)
{
    private int _builtVersion = -1;
    private InputDevice _builtDevice;
    private string _prompts = "";
    private readonly string[] _toggleOn = Build(true);
    private readonly string[] _toggleOff = Build(false);

    private static string[] Build(bool on)
    {
        var lines = new string[StudyToggle.Count];
        for (int i = 0; i < lines.Length; ++i)
            lines[i] = $"{i + 1}  {StudyToggle.Names[i]}: {(on ? "on" : "off")}";
        return lines;
    }

    public void Draw(SpriteBatch batch, SpriteFont font, Texture2D white, Viewport viewport, bool[] toggles)
    {
        Prompts(batch, font, white, viewport.Bounds);
        Toggles(batch, font, white, viewport.Bounds, toggles);
    }

    private void Prompts(SpriteBatch batch, SpriteFont font, Texture2D white, Rectangle screen)
    {
        var s = controls.Store;
        if (s.BindingVersion != _builtVersion || s.ActiveDevice != _builtDevice)
        {
            _builtVersion = s.BindingVersion;
            _builtDevice = s.ActiveDevice;
            _prompts = BuildPrompts(s.ActiveDevice);
        }
        var size = font.MeasureString(_prompts);
        var scale = MathF.Min(1f, (screen.Width - 60f) / size.X);
        var position = new Vector2(screen.Center.X - size.X * scale / 2f, screen.Bottom - size.Y * scale - 14f);
        batch.Draw(white, new Rectangle((int)position.X - 12, (int)position.Y - 5, (int)(size.X * scale) + 24, (int)(size.Y * scale) + 10), Color.Black * 0.35f);
        batch.DrawString(font, _prompts, position, Color.White, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
    }

    private void Toggles(SpriteBatch batch, SpriteFont font, Texture2D white, Rectangle screen, bool[] toggles)
    {
        var listWidth = 0f;
        for (int i = 0; i < toggles.Length; ++i)
            listWidth = MathF.Max(listWidth, font.MeasureString(toggles[i] ? _toggleOn[i] : _toggleOff[i]).X);
        var origin = new Vector2(screen.Left + 16f, 12f);
        batch.Draw(white, new Rectangle((int)origin.X - 10, (int)origin.Y - 6, (int)listWidth + 20, toggles.Length * font.LineSpacing + 12), Color.Black * 0.35f);
        for (int i = 0; i < toggles.Length; ++i)
            batch.DrawString(font, toggles[i] ? _toggleOn[i] : _toggleOff[i], origin + new Vector2(0f, i * font.LineSpacing), toggles[i] ? Color.White : new Color(255, 200, 120));
    }

    private string BuildPrompts(InputDevice device)
    {
        string Name(int action)
        {
            var index = controls.Store.FindBinding(action, device);
            return index < 0 ? "" : ControlNames.Name(in controls.Store.Bindings[index]);
        }
        return string.Join("     ",
            $"{Name(controls.Light)}  Attack", $"{Name(controls.Heavy)}  Heavy (hold)", $"{Name(controls.Dodge)}  Dodge", $"{Name(controls.Block)}  Block",
            $"{Name(controls.Sprint)}  Sprint", $"{Name(controls.Restart)}  Restart", $"{Name(controls.Pause)}  Controls");
    }
}
