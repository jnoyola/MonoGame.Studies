using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Study3.Game.Characters;
using Study3.Game.Input;

namespace Study3.Game;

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
/// simulation step: movement relative to the camera, a jump press kept until a step takes it, and sprint
/// held or toggled.
/// </summary>
public sealed class PlayerControls
{
    public readonly InputStore Store = new();

    // Maps.
    public readonly int Gameplay, Menu, Study;

    // Gameplay actions.
    public readonly int Move, Look, Jump, Sprint, Walk, Pause, Respawn;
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
        Jump = s.AddAction("Jump", InputActionKind.Button, Gameplay);
        Sprint = s.AddAction("Sprint", InputActionKind.Button, Gameplay);
        Walk = s.AddAction("Walk", InputActionKind.Button, Gameplay);
        Pause = s.AddAction("Pause", InputActionKind.Button, Gameplay);
        Respawn = s.AddAction("Respawn", InputActionKind.Button, Gameplay);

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
        s.AddBinding(InputBinding.Button(Jump, K(Keys.Space)));
        s.AddBinding(InputBinding.Button(Jump, P(Buttons.A)));
        s.AddBinding(InputBinding.Button(Sprint, K(Keys.LeftShift)));
        s.AddBinding(InputBinding.Button(Sprint, P(Buttons.LeftStick)));
        s.AddBinding(InputBinding.Button(Walk, K(Keys.LeftControl)));
        s.AddBinding(InputBinding.Button(Pause, K(Keys.Escape)));
        s.AddBinding(InputBinding.Button(Pause, P(Buttons.Start)));
        s.AddBinding(InputBinding.Button(Respawn, K(Keys.R)));
        s.AddBinding(InputBinding.Button(Respawn, P(Buttons.Back)));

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
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MonoGame.Studies", "Study3", "bindings.json");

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
        if (_sprintIdleTime > 0.25f || s.Held[Walk])
            _sprintOn = false;
    }

    /// <summary>
    /// The command for one simulation step: the move direction turned from the camera's view to the
    /// ground (forward is where the camera faces), and the jump press taken from the pending presses.
    /// </summary>
    public CharacterCommand Command(float cameraYaw)
    {
        var s = Store;
        var input = s.Value[Move];
        var forward = new Vector2(MathF.Sin(cameraYaw), MathF.Cos(cameraYaw));
        var right = new Vector2(-forward.Y, forward.X);   // the camera's right, on the ground (X, Z)
        return new CharacterCommand
        {
            Move = right * input.X + forward * input.Y,
            JumpPressed = s.ConsumePress(Jump),
            JumpHeld = s.Held[Jump],
            Sprint = _sprintOn,
            Walk = s.Held[Walk],
        };
    }

    public void ClearSprint() => _sprintOn = false;
}

/// <summary>The study's A/B toggles: each technique on (default) or off, to compare in motion.</summary>
public static class StudyToggle
{
    public const int JumpForgiveness = 0;
    public const int VariableJump = 1;
    public const int Interpolation = 2;
    public const int CameraHoldsHeight = 3;
    public const int CameraAutoFollow = 4;
    public const int LookAhead = 5;
    public const int FootPlacement = 6;
    public const int StepSmoothing = 7;
    public const int FootLocking = 8;
    public const int Count = 9;

    public static readonly string[] Names =
    [
        "Coyote time + jump buffer",
        "Variable jump height",
        "Render interpolation",
        "Camera holds height in jumps",
        "Camera turns to follow",
        "Camera look-ahead",
        "Foot placement (IK)",
        "Step smoothing",
        "Foot locking",
    ];
}
