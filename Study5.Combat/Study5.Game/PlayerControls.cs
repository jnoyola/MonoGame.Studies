using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Study5.Game.Characters;
using Study5.Game.Combat;
using Study5.Game.Input;

namespace Study5.Game;

/// <summary>How sprint is held: by holding its button, by clicking it on and off, or by device.</summary>
public enum SprintMode : byte
{
    /// <summary>Hold on keyboard, click on gamepad (a stick click is awkward to hold): most games' default.</summary>
    Auto,
    Hold,
    Toggle,
}

/// <summary>
/// The game's actions and their default bindings, and turning them into character commands each
/// simulation step: movement relative to the camera, presses kept until a step takes them, and sprint
/// held or toggled.
/// </summary>
public sealed class PlayerControls
{
    public readonly InputStore Store = new();

    // Maps.
    public readonly int Gameplay, Menu, Study;

    // Gameplay actions.
    public readonly int Move, Look, Light, Heavy, Dodge, Block, Bolt, Nova, LockOn, Sprint, Pause, Restart, Mode;
    // Menu actions.
    public readonly int Navigate, Submit, Cancel;
    // Study toggles (A/B comparisons of each technique).
    public readonly int[] Toggles = new int[StudyToggle.Count];

    public SprintMode SprintMode = SprintMode.Auto;
    private bool _sprintOn;
    private float _sprintIdleTime;

    public PlayerControls()
    {
        var s = Store;
        Gameplay = s.AddMap("Gameplay", enabled: true);
        Menu = s.AddMap("Menu", enabled: false);
        Study = s.AddMap("Study", enabled: true);

        Move = s.AddAction("Move", InputActionKind.Vector2, Gameplay);
        Look = s.AddAction("Look", InputActionKind.Vector2, Gameplay);
        Light = s.AddAction("Attack", InputActionKind.Button, Gameplay);
        Heavy = s.AddAction("Heavy attack", InputActionKind.Button, Gameplay);
        Dodge = s.AddAction("Dodge", InputActionKind.Button, Gameplay);
        Block = s.AddAction("Block", InputActionKind.Button, Gameplay);
        Bolt = s.AddAction("Bolt", InputActionKind.Button, Gameplay);
        Nova = s.AddAction("Nova", InputActionKind.Button, Gameplay);
        LockOn = s.AddAction("Lock on", InputActionKind.Button, Gameplay);
        Sprint = s.AddAction("Sprint", InputActionKind.Button, Gameplay);
        Pause = s.AddAction("Pause", InputActionKind.Button, Gameplay);
        Restart = s.AddAction("Restart", InputActionKind.Button, Gameplay);
        Mode = s.AddAction("Mode", InputActionKind.Button, Gameplay);

        Navigate = s.AddAction("Navigate", InputActionKind.Vector2, Menu);
        Submit = s.AddAction("Submit", InputActionKind.Button, Menu);
        Cancel = s.AddAction("Cancel", InputActionKind.Button, Menu);

        for (int i = 0; i < Toggles.Length; ++i)
            Toggles[i] = s.AddAction($"Toggle {i + 1}", InputActionKind.Button, Study);

        // Gameplay. Move: WASD, the arrows, the left stick (linear past its dead zone, so walking speed
        // follows the stick). Look: the mouse in degrees per pixel, and the right stick with a squared
        // response for fine aim near the centre.
        s.AddBinding(InputBinding.Keys(Move, K(Keys.W), K(Keys.S), K(Keys.A), K(Keys.D)));
        s.AddBinding(InputBinding.Keys(Move, K(Keys.Up), K(Keys.Down), K(Keys.Left), K(Keys.Right)));
        s.AddBinding(InputBinding.Stick(Move, PadStick.Left, 0.15f, 0.92f, 1f, Vector2.One));
        s.AddBinding(InputBinding.MouseDelta(Look, new Vector2(0.12f)));
        s.AddBinding(InputBinding.Stick(Look, PadStick.Right, 0.12f, 0.95f, 2f, Vector2.One));
        // Attacks sit under the fingers that aim: the mouse buttons, and the face buttons beside each other.
        void Bind(int action, InputControl keyboard, InputControl pad)
        {
            s.AddBinding(InputBinding.Button(action, keyboard));
            s.AddBinding(InputBinding.Button(action, pad));
        }
        Bind(Light, InputControl.Mouse(MouseButton.Left), P(Buttons.X));
        Bind(Heavy, InputControl.Mouse(MouseButton.Right), P(Buttons.Y));
        Bind(Dodge, K(Keys.Space), P(Buttons.A));
        Bind(Block, K(Keys.Q), P(Buttons.LeftShoulder));
        Bind(Bolt, K(Keys.E), P(Buttons.RightShoulder));
        Bind(Nova, K(Keys.F), P(Buttons.B));
        Bind(LockOn, K(Keys.Tab), P(Buttons.RightStick));
        Bind(Sprint, K(Keys.LeftShift), P(Buttons.LeftStick));
        Bind(Pause, K(Keys.Escape), P(Buttons.Start));
        Bind(Restart, K(Keys.R), P(Buttons.Back));
        Bind(Mode, K(Keys.T), P(Buttons.DPadUp));

        // Menu: arrows, WASD, the d-pad and the left stick (past half its throw, so it steps cleanly).
        s.AddBinding(InputBinding.Keys(Navigate, K(Keys.Up), K(Keys.Down), K(Keys.Left), K(Keys.Right)));
        s.AddBinding(InputBinding.Keys(Navigate, K(Keys.W), K(Keys.S), K(Keys.A), K(Keys.D)));
        s.AddBinding(InputBinding.Keys(Navigate, P(Buttons.DPadUp), P(Buttons.DPadDown), P(Buttons.DPadLeft), P(Buttons.DPadRight)));
        s.AddBinding(InputBinding.Stick(Navigate, PadStick.Left, 0.5f, 0.9f, 1f, Vector2.One));
        s.AddBinding(InputBinding.Button(Submit, K(Keys.Enter)));
        s.AddBinding(InputBinding.Button(Submit, K(Keys.Space)));
        s.AddBinding(InputBinding.Button(Submit, P(Buttons.A)));
        s.AddBinding(InputBinding.Button(Cancel, K(Keys.Escape)));
        s.AddBinding(InputBinding.Button(Cancel, K(Keys.Back)));
        s.AddBinding(InputBinding.Button(Cancel, P(Buttons.B)));
        s.AddBinding(InputBinding.Button(Cancel, P(Buttons.Start)));

        // Study toggles on the number keys.
        for (int i = 0; i < Toggles.Length; ++i)
            s.AddBinding(InputBinding.Button(Toggles[i], K(Keys.D1 + i)));

        s.SaveDefaults();
    }

    private static InputControl K(Keys key) => InputControl.Key(key);
    private static InputControl P(Buttons button) => InputControl.Pad(button);

    /// <summary>Where the player's bindings are saved between runs.</summary>
    public static string BindingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MonoGame.Studies", "Study5", "bindings.json");

    public bool SprintToggles => SprintMode == SprintMode.Toggle
        || (SprintMode == SprintMode.Auto && Store.ActiveDevice == InputDevice.Gamepad);

    /// <summary>
    /// Once a rendered frame, before the steps: sprint toggling reads presses at the frame's rate. A
    /// toggled sprint ends when the player stops (as most games do), so it never surprises on the next move.
    /// </summary>
    public void UpdateFrame(float dt)
    {
        var s = Store;
        if (!SprintToggles)
        {
            _sprintOn = s.Held[Sprint];
            return;
        }
        if (s.Pressed[Sprint])
            _sprintOn = !_sprintOn;
        _sprintIdleTime = s.Value[Move].LengthSquared() < 0.01f ? _sprintIdleTime + dt : 0f;
        if (_sprintIdleTime > 0.25f)
            _sprintOn = false;
    }

    /// <summary>
    /// What the player wants in one simulation step: movement turned from the camera's view to the ground,
    /// and each press taken once, whichever step gets to it first.
    /// </summary>
    public void Read(float cameraYaw, out CharacterCommand command, out FighterIntent intent)
    {
        var s = Store;
        var input = s.Value[Move];
        var forward = new Vector2(MathF.Sin(cameraYaw), MathF.Cos(cameraYaw));
        var right = new Vector2(-forward.Y, forward.X);   // the camera's right, on the ground (X, Z)
        var move = right * input.X + forward * input.Y;
        command = new CharacterCommand { Move = move, Sprint = _sprintOn };
        intent = new FighterIntent
        {
            Light = s.ConsumePress(Light),
            Heavy = s.ConsumePress(Heavy),
            Dodge = s.ConsumePress(Dodge),
            Bolt = s.ConsumePress(Bolt),
            Nova = s.ConsumePress(Nova),
            HeavyHeld = s.Held[Heavy],
            BlockHeld = s.Held[Block],
            Direction = move,
        };
    }

    public void ClearSprint() => _sprintOn = false;
}

/// <summary>The study's A/B toggles: each technique on (default) or off, to compare in motion.</summary>
public static class StudyToggle
{
    public const int HitStop = 0;
    public const int CameraKick = 1;
    public const int Reactions = 2;
    public const int Effects = 3;
    public const int Buffering = 4;
    public const int Cancels = 5;
    public const int AimAssist = 6;
    public const int SlowMotion = 7;
    public const int Sound = 8;
    public const int Count = 9;

    public static readonly string[] Names =
    [
        "Hit stop",
        "Camera shake and kick",
        "Hit reactions",
        "Trails, sparks, light",
        "Input buffering",
        "Cancels",
        "Aim assist",
        "Slow motion",
        "Sound",
    ];
}
