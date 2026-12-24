using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study3.Game.Input;

namespace Study3.Game;

/// <summary>
/// On-screen prompts for the device in use (they switch the moment the player picks up the other one, as
/// the Xbox and PlayStation guidelines require), and the study's toggles. Text is rebuilt only when
/// bindings, device or toggles change.
/// </summary>
public sealed class Hud(PlayerControls controls)
{
    private int _builtVersion = -1;
    private InputDevice _builtDevice;
    private bool _builtToggles;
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

    public void Draw(SpriteBatch batch, SpriteFont font, Texture2D white, Rectangle screen, bool[] toggles)
    {
        var s = controls.Store;
        var togglesSprint = controls.SprintToggles;
        if (s.BindingVersion != _builtVersion || s.ActiveDevice != _builtDevice || togglesSprint != _builtToggles)
        {
            _builtVersion = s.BindingVersion;
            _builtDevice = s.ActiveDevice;
            _builtToggles = togglesSprint;
            _prompts = BuildPrompts(s.ActiveDevice, togglesSprint);
        }

        // Prompts along the bottom.
        var size = font.MeasureString(_prompts);
        var position = new Vector2(screen.Center.X - size.X / 2f, screen.Bottom - size.Y - 18f);
        batch.Draw(white, new Rectangle((int)position.X - 12, (int)position.Y - 6, (int)size.X + 24, (int)size.Y + 12), Color.Black * 0.35f);
        batch.DrawString(font, _prompts, position, Color.White);

        // Study toggles, top left (the top right is the development HUD's).
        var lineHeight = font.LineSpacing;
        var listWidth = 0f;
        for (int i = 0; i < toggles.Length; ++i)
            listWidth = MathF.Max(listWidth, font.MeasureString(toggles[i] ? _toggleOn[i] : _toggleOff[i]).X);
        var origin = new Vector2(screen.Left + 16f, 12f);
        batch.Draw(white, new Rectangle((int)origin.X - 10, (int)origin.Y - 6, (int)listWidth + 20, toggles.Length * lineHeight + 12), Color.Black * 0.35f);
        for (int i = 0; i < toggles.Length; ++i)
        {
            var line = toggles[i] ? _toggleOn[i] : _toggleOff[i];
            batch.DrawString(font, line, origin + new Vector2(0f, i * lineHeight), toggles[i] ? Color.White : new Color(255, 200, 120));
        }
    }

    private string BuildPrompts(InputDevice device, bool sprintToggles)
    {
        string Name(int action)
        {
            var index = controls.Store.FindBinding(action, device);
            return index < 0 ? "" : ControlNames.Name(in controls.Store.Bindings[index]);
        }
        var parts = new List<string>
        {
            $"{Name(controls.Move)}  Move",
            $"{Name(controls.Look)}  Look",
            $"{Name(controls.Jump)}  Jump",
            $"{Name(controls.Sprint)}  Sprint{(sprintToggles ? " (toggle)" : "")}",
        };
        var walk = Name(controls.Walk);
        if (walk.Length > 0)
            parts.Add($"{walk}  Walk");
        parts.Add($"{Name(controls.Respawn)}  Respawn");
        parts.Add($"{Name(controls.Pause)}  Controls");
        return string.Join("      ", parts);
    }
}
