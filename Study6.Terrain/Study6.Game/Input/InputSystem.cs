using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Study6.Game.Input;

/// <summary>
/// Reads the keyboard and mouse once a frame, writes every enabled action's value, held state and presses
/// into the <see cref="InputStore"/>, and captures the mouse for look. Allocates nothing per frame.
/// </summary>
public sealed class InputSystem(InputStore store)
{
    // A captured cursor is returned to the window's centre once it is this far from it.
    private const int MouseRecentrePixels = 32;

    private KeyboardState _keyboard;
    private MouseState _mouse, _previousMouse;
    private Vector2 _mouseDelta;
    private bool _mouseRead;   // no movement on the first frame: there is no previous position yet

    /// <summary>
    /// Hides the cursor's movement from the desktop: the cursor is returned to the window's centre each
    /// frame and only its movement is read, as mouse look needs.
    /// </summary>
    public bool CaptureMouse { get; set; }

    /// <summary>
    /// Reads the keyboard and mouse and updates the actions. When the window isn't focused every action reads as
    /// released, so input meant for another window doesn't move the player.
    /// </summary>
    public void Update(bool windowActive, Point windowCentre)
    {
        _previousMouse = _mouse;
        if (windowActive)
        {
            _keyboard = Keyboard.GetState();
            _mouse = Mouse.GetState();
        }
        else
        {
            _keyboard = default;
            _mouse = Mouse.GetState();
        }

        _mouseDelta = windowActive && _mouseRead
            ? new Vector2(_mouse.X - _previousMouse.X, _mouse.Y - _previousMouse.Y)
            : Vector2.Zero;
        _mouseRead = true;
        // Re-centre only once the cursor has strayed. Movement is measured from the last reading, so a
        // position that reads a pixel off and back (MonoGame's SDL backend does, right after a warp) nets
        // to nothing; warping every frame would bank each stray pixel as look, and the camera creeps.
        if (windowActive && CaptureMouse
            && (Math.Abs(_mouse.X - windowCentre.X) > MouseRecentrePixels || Math.Abs(_mouse.Y - windowCentre.Y) > MouseRecentrePixels))
        {
            Mouse.SetPosition(windowCentre.X, windowCentre.Y);
            // Read back where the cursor is now: under a scripted or replayed mouse it stays where the
            // script put it, and the next frame's movement must be measured from there.
            _mouse = Mouse.GetState();
        }

        UpdateActions();
    }

    private void UpdateActions()
    {
        var count = store.ActionCount;
        for (int action = 0; action < count; ++action)
        {
            store.WasHeld[action] = store.Held[action];
            store.Value[action] = Vector2.Zero;
            store.Delta[action] = Vector2.Zero;
            store.Held[action] = false;
        }

        for (int i = 0; i < store.BindingCount; ++i)
        {
            ref readonly var binding = ref store.Bindings[i];
            var action = binding.Action;
            if (!store.MapEnabled[store.ActionMap[action]])
                continue;
            Evaluate(in binding, out var value, out var delta);
            // Several bindings on one action: the strongest value wins, and mouse movement adds up.
            if (value.LengthSquared() > store.Value[action].LengthSquared())
                store.Value[action] = value;
            store.Delta[action] += delta;
        }

        for (int action = 0; action < count; ++action)
        {
            var held = store.ActionKind[action] == InputActionKind.Button
                ? store.Value[action].X > 0f
                : store.Value[action] != Vector2.Zero || store.Delta[action] != Vector2.Zero;
            if (store.WaitForRelease[action])
            {
                if (held)
                {
                    store.Value[action] = Vector2.Zero;
                    store.Delta[action] = Vector2.Zero;
                    held = false;
                }
                else
                    store.WaitForRelease[action] = false;
            }
            store.Held[action] = held;
            store.Pressed[action] = held && !store.WasHeld[action];
            store.Released[action] = !held && store.WasHeld[action];
            if (store.Pressed[action])
                ++store.PendingPresses[action];
        }
    }

    private void Evaluate(in InputBinding binding, out Vector2 value, out Vector2 delta)
    {
        delta = Vector2.Zero;
        if (binding.Kind == InputBindingKind.Composite)
        {
            value = new Vector2(
                Read(binding.Right) - Read(binding.Left),
                Read(binding.Up) - Read(binding.Down));
            if (value.LengthSquared() > 1f)
                value.Normalize();   // diagonals no faster than straight
            value *= binding.Scale;
            return;
        }

        var control = binding.Control;
        switch (control.Source)
        {
            case InputSource.MouseDelta:
                value = Vector2.Zero;
                // Screen Y grows downward; the action's Y is up.
                delta = new Vector2(_mouseDelta.X, -_mouseDelta.Y) * binding.Scale;
                return;
            default:
                value = new Vector2(Read(control) * binding.Scale.X, 0f);
                return;
        }
    }

    /// <summary>A digital control's state, 1 or 0.</summary>
    private float Read(InputControl control) => control.Source switch
    {
        InputSource.Key => _keyboard.IsKeyDown((Keys)control.Code) ? 1f : 0f,
        InputSource.MouseButton => IsDown(_mouse, (MouseButton)control.Code) ? 1f : 0f,
        _ => 0f,
    };

    private static bool IsDown(in MouseState mouse, MouseButton button) => button switch
    {
        MouseButton.Left => mouse.LeftButton == ButtonState.Pressed,
        MouseButton.Right => mouse.RightButton == ButtonState.Pressed,
        MouseButton.Middle => mouse.MiddleButton == ButtonState.Pressed,
        MouseButton.X1 => mouse.XButton1 == ButtonState.Pressed,
        _ => mouse.XButton2 == ButtonState.Pressed,
    };
}
