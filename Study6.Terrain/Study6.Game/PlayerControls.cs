using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Study6.Game.Input;

namespace Study6.Game;

/// <summary>The game's actions and their bindings, on Study 3's input system: flying, and the study's own keys.</summary>
public sealed class PlayerControls
{
    public readonly InputStore Store = new();

    public readonly int Move, Look, Up, Down, Fast, Quit;
    public readonly int World, Style, Sea, Later, Earlier;
    public readonly int[] Toggles = new int[StudyToggle.Count];

    public PlayerControls()
    {
        var s = Store;
        var map = s.AddMap("Fly", enabled: true);

        int Button(string name, Keys key)
        {
            var action = s.AddAction(name, InputActionKind.Button, map);
            s.AddBinding(InputBinding.Button(action, InputControl.Key(key)));
            return action;
        }

        Move = s.AddAction("Move", InputActionKind.Vector2, map);
        s.AddBinding(InputBinding.Keys(Move, InputControl.Key(Keys.W), InputControl.Key(Keys.S), InputControl.Key(Keys.A), InputControl.Key(Keys.D)));
        s.AddBinding(InputBinding.Keys(Move, InputControl.Key(Keys.Up), InputControl.Key(Keys.Down), InputControl.Key(Keys.Left), InputControl.Key(Keys.Right)));
        Look = s.AddAction("Look", InputActionKind.Vector2, map);
        s.AddBinding(InputBinding.MouseDelta(Look, new Vector2(0.12f)));
        Up = Button("Up", Keys.Space);
        Down = Button("Down", Keys.LeftControl);
        Fast = Button("Faster", Keys.LeftShift);
        World = Button("World", Keys.F1);
        Style = Button("Style", Keys.F2);
        Sea = Button("Sea", Keys.F3);
        Later = Button("Later", Keys.OemCloseBrackets);
        Earlier = Button("Earlier", Keys.OemOpenBrackets);
        Quit = Button("Quit", Keys.Escape);

        for (int i = 0; i < Toggles.Length; ++i)
            Toggles[i] = Button(StudyToggle.Names[i], Keys.D1 + i);
    }
}

/// <summary>The study's switches, to compare with and without.</summary>
public static class StudyToggle
{
    public const int Levels = 0;
    public const int Freeze = 1;
    public const int Shadows = 2;
    public const int Plants = 3;
    public const int Grass = 4;
    public const int Water = 5;
    public const int Clock = 6;
    public const int Count = 7;

    public static readonly string[] Names = ["Show levels of detail", "Freeze levels of detail", "Sun shadows", "Trees and rocks",
        "Grass", "Water", "Time passes"];
    public static readonly bool[] Defaults = [false, false, true, true, true, true, false];
}
