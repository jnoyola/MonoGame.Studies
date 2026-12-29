using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Study5.Game.Cameras;
using Study5.Game.Input;

namespace Study5.Game;

/// <summary>
/// The pause menu: rebinding each action on keyboard and gamepad, sprint hold or toggle, inverted look,
/// swapped sticks and look speeds (the remapping and input options of the Xbox Accessibility Guidelines
/// 107 and 108), and resetting to defaults. Navigated by the Menu map, which is the only one enabled
/// while it is open.
/// </summary>
public sealed class ControlsMenu(PlayerControls controls, InputSystem input, FollowCameraSettings camera)
{
    private enum RowKind : byte { Resume, Binding, SprintMode, InvertY, SwapSticks, MouseSpeed, StickSpeed, Reset, Quit }

    private readonly record struct Row(RowKind Kind, string Label, int Action = -1, CompositePart? Part = null);

    // Navigation repeat while held (Unity UI's input module: 0.5 s delay, 0.1 s rate).
    private const float RepeatDelay = 0.4f;
    private const float RepeatInterval = 0.09f;

    private Row[] _rows = [];
    private int _selected;
    private bool _waitingForControl;
    private float _repeatTimer;
    private int _heldDirection;
    private int _builtVersion = -1;
    private readonly StringBuilder _text = new(2048);
    private string[] _labels = [], _keyboard = [], _gamepad = [];

    private static readonly float DefaultStickYawSpeed = new FollowCameraSettings().StickYawSpeed;

    public bool IsOpen { get; private set; }
    public bool QuitRequested { get; private set; }

    public void Open()
    {
        IsOpen = true;
        _selected = 0;
        _waitingForControl = false;
        var s = controls.Store;
        s.SetMapEnabled(controls.Gameplay, false);
        s.SetMapEnabled(controls.Study, false);
        s.SetMapEnabled(controls.Menu, true);
        BuildRows();
    }

    public void Close()
    {
        IsOpen = false;
        var s = controls.Store;
        s.SetMapEnabled(controls.Menu, false);
        s.SetMapEnabled(controls.Gameplay, true);
        s.SetMapEnabled(controls.Study, true);
        controls.ClearSprint();
    }

    private void BuildRows()
    {
        _rows =
        [
            new(RowKind.Resume, "Resume"),
            new(RowKind.Binding, "Attack", controls.Light),
            new(RowKind.Binding, "Heavy attack", controls.Heavy),
            new(RowKind.Binding, "Dodge", controls.Dodge),
            new(RowKind.Binding, "Block / parry", controls.Block),
            new(RowKind.Binding, "Bolt", controls.Bolt),
            new(RowKind.Binding, "Nova", controls.Nova),
            new(RowKind.Binding, "Lock on", controls.LockOn),
            new(RowKind.Binding, "Sprint", controls.Sprint),
            new(RowKind.Binding, "Restart", controls.Restart),
            new(RowKind.Binding, "Change mode", controls.Mode),
            new(RowKind.Binding, "Move forward", controls.Move, CompositePart.Up),
            new(RowKind.Binding, "Move back", controls.Move, CompositePart.Down),
            new(RowKind.Binding, "Move left", controls.Move, CompositePart.Left),
            new(RowKind.Binding, "Move right", controls.Move, CompositePart.Right),
            new(RowKind.SprintMode, "Sprint mode"),
            new(RowKind.InvertY, "Invert look up/down"),
            new(RowKind.SwapSticks, "Swap sticks"),
            new(RowKind.MouseSpeed, "Mouse look speed"),
            new(RowKind.StickSpeed, "Stick look speed"),
            new(RowKind.Reset, "Reset to defaults"),
            new(RowKind.Quit, "Quit"),
        ];
        _labels = new string[_rows.Length];
        _keyboard = new string[_rows.Length];
        _gamepad = new string[_rows.Length];
        _builtVersion = -1;
    }

    public void Update(float dt)
    {
        if (!IsOpen)
            return;
        var s = controls.Store;
        if (_waitingForControl)
        {
            if (input.TryCaptureControl(out var control))
            {
                // Escape and the gamepad's menu button cancel, and stay bound to the menu.
                if (control != InputControl.Key(Keys.Escape) && control != InputControl.Pad(Buttons.Start))
                    Rebind(_rows[_selected], control);
                _waitingForControl = false;
                // The captured press must not also act as Submit or Cancel.
                s.SetMapEnabled(controls.Menu, true);
            }
            return;
        }

        if (s.Pressed[controls.Cancel])
        {
            Close();
            return;
        }

        var direction = Step(s.Value[controls.Navigate], dt);
        if (direction.Y != 0)
            _selected = (_selected - direction.Y + _rows.Length) % _rows.Length;
        if (direction.X != 0)
            Adjust(_rows[_selected], direction.X);
        if (s.Pressed[controls.Submit])
            Submit(_rows[_selected]);
    }

    /// <summary>A navigation step: on the first push, then repeating while held.</summary>
    private Point Step(Vector2 value, float dt)
    {
        var direction = MathF.Abs(value.Y) > MathF.Abs(value.X)
            ? (value.Y > 0.5f ? 1 : value.Y < -0.5f ? 2 : 0)
            : (value.X > 0.5f ? 3 : value.X < -0.5f ? 4 : 0);
        if (direction == 0)
        {
            _heldDirection = 0;
            return Point.Zero;
        }
        if (direction != _heldDirection)
        {
            _heldDirection = direction;
            _repeatTimer = RepeatDelay;
        }
        else
        {
            _repeatTimer -= dt;
            if (_repeatTimer > 0f)
                return Point.Zero;
            _repeatTimer = RepeatInterval;
        }
        return direction switch { 1 => new(0, 1), 2 => new(0, -1), 3 => new(1, 0), _ => new(-1, 0) };
    }

    private void Submit(Row row)
    {
        switch (row.Kind)
        {
            case RowKind.Resume: Close(); break;
            case RowKind.Binding:
                _waitingForControl = true;
                break;
            case RowKind.Reset:
                controls.Store.ResetToDefaults();
                controls.SprintMode = SprintMode.Auto;
                camera.StickYawSpeed = DefaultStickYawSpeed;
                Save();
                break;
            case RowKind.Quit: QuitRequested = true; break;
            default: Adjust(row, 1); break;
        }
    }

    private void Adjust(Row row, int direction)
    {
        var s = controls.Store;
        switch (row.Kind)
        {
            case RowKind.SprintMode:
                controls.SprintMode = (SprintMode)(((int)controls.SprintMode + direction + 3) % 3);
                break;
            case RowKind.InvertY:
                ForEachLookBinding(index => s.Bindings[index].Scale.Y = -s.Bindings[index].Scale.Y);
                Save();
                break;
            case RowKind.SwapSticks:
            {
                var move = s.FindBinding(controls.Move, InputDevice.Gamepad);
                var look = s.FindBinding(controls.Look, InputDevice.Gamepad);
                if (move >= 0 && look >= 0)
                {
                    (s.Bindings[move].Control, s.Bindings[look].Control) = (s.Bindings[look].Control, s.Bindings[move].Control);
                    ++s.BindingVersion;
                    Save();
                }
                break;
            }
            case RowKind.MouseSpeed:
            {
                var mouse = MouseBinding();
                if (mouse >= 0)
                {
                    ref var scale = ref s.Bindings[mouse].Scale;
                    var magnitude = Math.Clamp(MathF.Round((MathF.Abs(scale.X) + direction * 0.02f) * 100f) / 100f, 0.02f, 0.6f);
                    scale = new Vector2(MathF.CopySign(magnitude, scale.X), MathF.CopySign(magnitude, scale.Y));
                    ++s.BindingVersion;
                    Save();
                }
                break;
            }
            case RowKind.StickSpeed:
                camera.StickYawSpeed = Math.Clamp(camera.StickYawSpeed + direction * 20f, 80f, 480f);
                break;
        }
    }

    private void Rebind(Row row, InputControl control)
    {
        var s = controls.Store;
        if (row.Part is not null && control.Device != InputDevice.KeyboardMouse)
            return;   // movement keys only; the gamepad moves with a stick
        var binding = s.FindBinding(row.Action, control.Device);
        if (binding < 0)
            binding = s.AddBinding(InputBinding.Button(row.Action, InputControl.None));
        s.Rebind(binding, row.Part, control);
        Save();
    }

    private void ForEachLookBinding(Action<int> apply)
    {
        var s = controls.Store;
        for (int i = 0; i < s.BindingCount; ++i)
        {
            if (s.Bindings[i].Action == controls.Look)
                apply(i);
        }
        ++s.BindingVersion;
    }

    private int MouseBinding()
    {
        var s = controls.Store;
        for (int i = 0; i < s.BindingCount; ++i)
        {
            if (s.Bindings[i].Action == controls.Look && s.Bindings[i].Control.Source == InputSource.MouseDelta)
                return i;
        }
        return -1;
    }

    private void Save() => InputBindingsFile.Save(controls.Store, PlayerControls.BindingsPath);

    /// <summary>Rebuilds the rows' text when bindings or options change: drawing then allocates nothing.</summary>
    private void RefreshText()
    {
        var s = controls.Store;
        var version = s.BindingVersion * 1000 + (int)controls.SprintMode * 100 + (int)(camera.StickYawSpeed / 20f);
        if (version == _builtVersion)
            return;
        _builtVersion = version;
        for (int i = 0; i < _rows.Length; ++i)
        {
            var row = _rows[i];
            _labels[i] = row.Label;
            _keyboard[i] = _gamepad[i] = "";
            switch (row.Kind)
            {
                case RowKind.Binding:
                    _keyboard[i] = BindingText(row, InputDevice.KeyboardMouse);
                    _gamepad[i] = row.Part is null ? BindingText(row, InputDevice.Gamepad) : StickText(controls.Move);
                    break;
                case RowKind.SprintMode:
                    _keyboard[i] = controls.SprintMode switch
                    {
                        SprintMode.Hold => "< Hold >",
                        SprintMode.Toggle => "< Toggle >",
                        _ => "< Hold on keyboard, toggle on gamepad >",
                    };
                    break;
                case RowKind.InvertY:
                    _keyboard[i] = MouseBinding() >= 0 && s.Bindings[MouseBinding()].Scale.Y < 0f ? "< On >" : "< Off >";
                    break;
                case RowKind.SwapSticks:
                {
                    var move = s.FindBinding(controls.Move, InputDevice.Gamepad);
                    _gamepad[i] = move >= 0 && (PadStick)s.Bindings[move].Control.Code == PadStick.Right ? "< On >" : "< Off >";
                    break;
                }
                case RowKind.MouseSpeed:
                    _keyboard[i] = MouseBinding() >= 0 ? $"< {MathF.Abs(s.Bindings[MouseBinding()].Scale.X):0.00} deg per pixel >" : "";
                    break;
                case RowKind.StickSpeed:
                    _gamepad[i] = $"< {camera.StickYawSpeed:0} deg/s >";
                    break;
            }
        }
    }

    private string BindingText(Row row, InputDevice device)
    {
        var s = controls.Store;
        var index = s.FindBinding(row.Action, device);
        if (index < 0)
            return "-";
        ref readonly var binding = ref s.Bindings[index];
        return row.Part is { } part ? ControlNames.Name(binding.Part(part)) : ControlNames.Name(binding.Control);
    }

    private string StickText(int action)
    {
        var index = controls.Store.FindBinding(action, InputDevice.Gamepad);
        return index < 0 ? "-" : ControlNames.Name(controls.Store.Bindings[index].Control);
    }

    public void Draw(SpriteBatch batch, SpriteFont font, Texture2D white, Rectangle screen)
    {
        if (!IsOpen)
            return;
        RefreshText();
        batch.Draw(white, screen, Color.Black * 0.6f);
        var lineHeight = font.LineSpacing + 6;
        var width = Math.Min(980, screen.Width - 80);
        var height = lineHeight * (_rows.Length + 4);
        var left = screen.Center.X - width / 2;
        var top = screen.Center.Y - height / 2;
        batch.Draw(white, new Rectangle(left - 20, top - 20, width + 40, height + 40), new Color(30, 34, 40) * 0.92f);

        batch.DrawString(font, "Paused: controls", new Vector2(left, top), Color.White);
        var columnKeyboard = left + (int)(width * 0.36f);
        var columnGamepad = left + (int)(width * 0.70f);
        var active = controls.Store.ActiveDevice;
        batch.DrawString(font, "Keyboard & mouse", new Vector2(columnKeyboard, top), active == InputDevice.KeyboardMouse ? Color.White : Color.Gray);
        batch.DrawString(font, "Gamepad", new Vector2(columnGamepad, top), active == InputDevice.Gamepad ? Color.White : Color.Gray);

        for (int i = 0; i < _rows.Length; ++i)
        {
            var y = top + lineHeight * (i + 2);
            var selected = i == _selected;
            if (selected)
                batch.Draw(white, new Rectangle(left - 8, y - 3, width + 16, lineHeight), new Color(70, 90, 120));
            var color = selected ? Color.White : new Color(200, 205, 212);
            batch.DrawString(font, _labels[i], new Vector2(left, y), color);
            if (selected && _waitingForControl)
            {
                batch.DrawString(font, _rows[i].Part is null ? "Press a key or button..." : "Press a key...", new Vector2(columnKeyboard, y), Color.Yellow);
                continue;
            }
            batch.DrawString(font, _keyboard[i], new Vector2(columnKeyboard, y), color);
            batch.DrawString(font, _gamepad[i], new Vector2(columnGamepad, y), color);
        }

        var footer = _waitingForControl
            ? "Esc or Menu button: cancel"
            : active == InputDevice.Gamepad ? "A: change    B: back    D-pad: choose and adjust" : "Enter: change    Esc: back    Arrows: choose and adjust";
        batch.DrawString(font, footer, new Vector2(left, top + lineHeight * (_rows.Length + 2) + 8), Color.Gray);
    }
}
