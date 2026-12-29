using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Study6.Game.Characters;
using Study6.Game.Input;

namespace Study6.Game;

/// <summary>
/// The game's actions and their bindings, on Study 3's input system: walking the world, flying over it to
/// sculpt, and the study's own keys.
/// </summary>
public sealed class PlayerControls
{
    public readonly InputStore Store = new();
    public readonly int Walk, Sculpt;

    // Always.
    public readonly int Move, Look, Fast, Mode, World, Style, Sea, Later, Earlier, Save, Load, Quit;
    // On foot.
    public readonly int Jump, Slow, Throw, Roll, Respawn;
    // Sculpting.
    public readonly int Up, Down, Apply, Undo, NextBrush, NextSurface, Wider, Narrower;
    public readonly int[] Toggles = new int[StudyToggle.Count];

    public PlayerControls()
    {
        var s = Store;
        var always = s.AddMap("Always", enabled: true);
        Walk = s.AddMap("Walk", enabled: true);
        Sculpt = s.AddMap("Sculpt", enabled: false);

        int Button(string name, int map, Keys key)
        {
            var action = s.AddAction(name, InputActionKind.Button, map);
            s.AddBinding(InputBinding.Button(action, InputControl.Key(key)));
            return action;
        }

        Move = s.AddAction("Move", InputActionKind.Vector2, always);
        s.AddBinding(InputBinding.Keys(Move, InputControl.Key(Keys.W), InputControl.Key(Keys.S), InputControl.Key(Keys.A), InputControl.Key(Keys.D)));
        s.AddBinding(InputBinding.Keys(Move, InputControl.Key(Keys.Up), InputControl.Key(Keys.Down), InputControl.Key(Keys.Left), InputControl.Key(Keys.Right)));
        Look = s.AddAction("Look", InputActionKind.Vector2, always);
        s.AddBinding(InputBinding.MouseDelta(Look, new Vector2(0.12f)));
        Fast = Button("Sprint", always, Keys.LeftShift);
        Mode = Button("Sculpt / walk", always, Keys.Tab);
        World = Button("World", always, Keys.F1);
        Style = Button("Style", always, Keys.F2);
        Sea = Button("Sea", always, Keys.F3);
        Later = Button("Later", always, Keys.OemCloseBrackets);
        Earlier = Button("Earlier", always, Keys.OemOpenBrackets);
        Save = Button("Save edits", always, Keys.F5);
        Load = Button("Load edits", always, Keys.F9);
        Quit = Button("Quit", always, Keys.Escape);

        Jump = Button("Jump", Walk, Keys.Space);
        Slow = Button("Walk", Walk, Keys.LeftControl);
        Throw = Button("Blast", Walk, Keys.F);
        s.AddBinding(InputBinding.Button(Throw, InputControl.Mouse(MouseButton.Left)));
        Roll = Button("Stone", Walk, Keys.G);
        s.AddBinding(InputBinding.Button(Roll, InputControl.Mouse(MouseButton.Right)));
        Respawn = Button("Respawn", Walk, Keys.R);

        Up = Button("Up", Sculpt, Keys.Space);
        Down = Button("Down", Sculpt, Keys.LeftControl);
        Apply = Button("Brush", Sculpt, Keys.F);
        s.AddBinding(InputBinding.Button(Apply, InputControl.Mouse(MouseButton.Left)));
        Undo = Button("Restore", Sculpt, Keys.G);
        s.AddBinding(InputBinding.Button(Undo, InputControl.Mouse(MouseButton.Right)));
        NextBrush = Button("Tool", Sculpt, Keys.Q);
        NextSurface = Button("Surface", Sculpt, Keys.E);
        Wider = Button("Wider", Sculpt, Keys.X);
        Narrower = Button("Narrower", Sculpt, Keys.Z);

        for (int i = 0; i < Toggles.Length; ++i)
            Toggles[i] = Button(StudyToggle.Names[i], always, Keys.D1 + i);
    }

    /// <summary>The move direction turned from the camera's view to the ground (Study 3).</summary>
    public CharacterCommand Command(float cameraYaw)
    {
        var s = Store;
        var input = s.Value[Move];
        var forward = new Vector2(MathF.Sin(cameraYaw), MathF.Cos(cameraYaw));
        var right = new Vector2(-forward.Y, forward.X);
        return new CharacterCommand
        {
            Move = right * input.X + forward * input.Y,
            JumpPressed = s.ConsumePress(Jump),
            JumpHeld = s.Held[Jump],
            Sprint = s.Held[Fast],
            Walk = s.Held[Slow],
        };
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
    public const int Tracks = 6;
    public const int Clock = 7;
    public const int Ledges = 8;
    public const int Count = 9;

    public static readonly string[] Names = ["Show levels of detail", "Freeze levels of detail", "Sun shadows", "Trees and rocks",
        "Grass", "Water", "Footprints", "Time passes", "Walk off ledges"];
    public static readonly bool[] Defaults = [false, false, true, true, true, true, true, false, true];
}
