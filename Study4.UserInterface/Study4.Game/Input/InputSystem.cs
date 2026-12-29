using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Study4.Game.Input;

/// <summary>
/// Reads the devices once a frame and writes every enabled action's value, held state and presses into
/// the <see cref="InputStore"/>; tracks the device used last; captures the mouse for look; and finds the
/// next control pressed, for rebinding. Allocates nothing per frame.
/// </summary>
public sealed class InputSystem(InputStore store)
{
    // Mouse movement below this many pixels in a frame doesn't switch the active device (a bumped desk).
    private const float MouseDeviceSwitchPixels = 3f;
    private const float StickDeviceSwitch = 0.35f;
    // A captured cursor is returned to the window's centre once it is this far from it.
    private const int MouseRecentrePixels = 32;
    private const float TriggerPress = 0.5f;

    private static readonly Buttons[] PadButtons =
    [
        Buttons.A, Buttons.B, Buttons.X, Buttons.Y, Buttons.LeftShoulder, Buttons.RightShoulder,
        Buttons.LeftStick, Buttons.RightStick, Buttons.Start, Buttons.Back,
        Buttons.DPadUp, Buttons.DPadDown, Buttons.DPadLeft, Buttons.DPadRight,
    ];

    private KeyboardState _keyboard, _previousKeyboard;
    private MouseState _mouse, _previousMouse;
    private GamePadState _pad, _previousPad;
    private Vector2 _mouseDelta;
    private bool _wheelRead;
    private bool _mouseRead;   // no movement on the first frame: there is no previous position yet
    private readonly Keys[] _pressedKeys = new Keys[16];

    /// <summary>
    /// Hides the cursor's movement from the desktop: the cursor is returned to the window's centre each
    /// frame and only its movement is read, as mouse look needs.
    /// </summary>
    public bool CaptureMouse { get; set; }

    /// <summary>
    /// Reads the devices and updates the actions. When the window isn't focused every action reads as
    /// released, so input meant for another window doesn't move the player.
    /// </summary>
    public void Update(bool windowActive, Point windowCentre)
    {
        _previousKeyboard = _keyboard;
        _previousMouse = _mouse;
        _previousPad = _pad;
        if (windowActive)
        {
            _keyboard = Keyboard.GetState();
            _mouse = Mouse.GetState();
            _pad = GamePad.GetState(PlayerIndex.One, GamePadDeadZone.None);   // dead zones are the bindings'
        }
        else
        {
            _keyboard = default;
            _pad = default;
            _mouse = Mouse.GetState();
        }

        _mouseDelta = windowActive && _mouseRead
            ? new Vector2(_mouse.X - _previousMouse.X, _mouse.Y - _previousMouse.Y)
            : Vector2.Zero;
        _wheelRead = _mouseRead;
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

        UpdateActiveDevice();
        UpdateActions();
    }

    private void UpdateActiveDevice()
    {
        if (_keyboard.GetPressedKeyCount() > _previousKeyboard.GetPressedKeyCount()
            || _mouseDelta.LengthSquared() > MouseDeviceSwitchPixels * MouseDeviceSwitchPixels
            || AnyMouseButtonPressed())
        {
            store.ActiveDevice = InputDevice.KeyboardMouse;
            return;
        }
        if (!_pad.IsConnected)
            return;
        var padUsed = _pad.ThumbSticks.Left.LengthSquared() > StickDeviceSwitch * StickDeviceSwitch
            || _pad.ThumbSticks.Right.LengthSquared() > StickDeviceSwitch * StickDeviceSwitch
            || _pad.Triggers.Left > TriggerPress || _pad.Triggers.Right > TriggerPress;
        for (int i = 0; i < PadButtons.Length && !padUsed; ++i)
            padUsed = _pad.IsButtonDown(PadButtons[i]);
        if (padUsed)
            store.ActiveDevice = InputDevice.Gamepad;
    }

    private bool AnyMouseButtonPressed()
    {
        for (var button = MouseButton.Left; button <= MouseButton.X2; ++button)
        {
            if (IsDown(_mouse, button) && !IsDown(_previousMouse, button))
                return true;
        }
        return false;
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
            case InputSource.PadStick:
            {
                var raw = (PadStick)control.Code == PadStick.Left ? _pad.ThumbSticks.Left : _pad.ThumbSticks.Right;
                value = RadialDeadZone(raw, binding.InnerDeadZone, binding.OuterDeadZone, binding.Exponent) * binding.Scale;
                return;
            }
            case InputSource.MouseDelta:
                value = Vector2.Zero;
                // Screen Y grows downward; the action's Y is up.
                delta = new Vector2(_mouseDelta.X, -_mouseDelta.Y) * binding.Scale;
                return;
            case InputSource.PadTrigger:
            {
                var raw = (PadTrigger)control.Code == PadTrigger.Left ? _pad.Triggers.Left : _pad.Triggers.Right;
                value = new Vector2(AxialDeadZone(raw, binding.InnerDeadZone, binding.OuterDeadZone, binding.Exponent) * binding.Scale.X, 0f);
                return;
            }
            default:
                value = new Vector2(Read(control) * binding.Scale.X, 0f);
                return;
        }
    }

    /// <summary>A digital control's state, 1 or 0 (a trigger as a button: past half its pull).</summary>
    private float Read(InputControl control) => control.Source switch
    {
        InputSource.Key => _keyboard.IsKeyDown((Keys)control.Code) ? 1f : 0f,
        InputSource.MouseButton => IsDown(_mouse, (MouseButton)control.Code) ? 1f : 0f,
        InputSource.PadButton => _pad.IsButtonDown((Buttons)control.Code) ? 1f : 0f,
        InputSource.PadTrigger => ((PadTrigger)control.Code == PadTrigger.Left ? _pad.Triggers.Left : _pad.Triggers.Right) > TriggerPress ? 1f : 0f,
        _ => 0f,
    };

    /// <summary>
    /// Radial dead zone with remapping: the stick's magnitude from inner to outer becomes 0 to 1 and its
    /// direction is kept, so small deflections move slowly in any direction and there is no snapping to
    /// the axes (as a per-axis dead zone gives). Then the response curve.
    /// </summary>
    public static Vector2 RadialDeadZone(Vector2 raw, float inner, float outer, float exponent)
    {
        var magnitude = raw.Length();
        if (magnitude <= inner)
            return Vector2.Zero;
        var remapped = MathHelper.Clamp((magnitude - inner) / (outer - inner), 0f, 1f);
        if (exponent != 1f)
            remapped = MathF.Pow(remapped, exponent);
        return raw * (remapped / magnitude);
    }

    public static float AxialDeadZone(float raw, float inner, float outer, float exponent)
    {
        if (raw <= inner)
            return 0f;
        var remapped = MathHelper.Clamp((raw - inner) / (outer - inner), 0f, 1f);
        return exponent == 1f ? remapped : MathF.Pow(remapped, exponent);
    }

    /// <summary>
    /// The control first pressed this frame, for rebinding: a key, a mouse button, a gamepad button or a
    /// trigger. Sticks and mouse movement can't be bound this way.
    /// </summary>
    public bool TryCaptureControl(out InputControl control)
    {
        var keyCount = _keyboard.GetPressedKeyCount();
        if (keyCount > 0)
        {
            _keyboard.GetPressedKeys(_pressedKeys);
            for (int i = 0; i < Math.Min(keyCount, _pressedKeys.Length); ++i)
            {
                if (_previousKeyboard.IsKeyUp(_pressedKeys[i]))
                {
                    control = InputControl.Key(_pressedKeys[i]);
                    return true;
                }
            }
        }
        for (var button = MouseButton.Left; button <= MouseButton.X2; ++button)
        {
            if (IsDown(_mouse, button) && !IsDown(_previousMouse, button))
            {
                control = InputControl.Mouse(button);
                return true;
            }
        }
        for (int i = 0; i < PadButtons.Length; ++i)
        {
            if (_pad.IsButtonDown(PadButtons[i]) && !_previousPad.IsButtonDown(PadButtons[i]))
            {
                control = InputControl.Pad(PadButtons[i]);
                return true;
            }
        }
        if (_pad.Triggers.Left > TriggerPress && _previousPad.Triggers.Left <= TriggerPress)
        {
            control = InputControl.Trigger(PadTrigger.Left);
            return true;
        }
        if (_pad.Triggers.Right > TriggerPress && _previousPad.Triggers.Right <= TriggerPress)
        {
            control = InputControl.Trigger(PadTrigger.Right);
            return true;
        }
        control = InputControl.None;
        return false;
    }

    public bool GamepadConnected => _pad.IsConnected;

    /// <summary>
    /// The pointer, for menus: where it is in the window, whether the left button is down, and the wheel's
    /// notches this frame.
    /// </summary>
    public Vector2 Pointer => new(_mouse.X, _mouse.Y);
    public bool PointerHeld => _mouse.LeftButton == ButtonState.Pressed;
    public float Wheel => _wheelRead ? (_mouse.ScrollWheelValue - _previousMouse.ScrollWheelValue) / 120f : 0f;

    private static bool IsDown(in MouseState mouse, MouseButton button) => button switch
    {
        MouseButton.Left => mouse.LeftButton == ButtonState.Pressed,
        MouseButton.Right => mouse.RightButton == ButtonState.Pressed,
        MouseButton.Middle => mouse.MiddleButton == ButtonState.Pressed,
        MouseButton.X1 => mouse.XButton1 == ButtonState.Pressed,
        _ => mouse.XButton2 == ButtonState.Pressed,
    };
}
