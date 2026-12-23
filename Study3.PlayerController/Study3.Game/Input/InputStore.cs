using Microsoft.Xna.Framework;

namespace Study3.Game.Input;

/// <summary>
/// The game's input actions, grouped in maps (contexts such as gameplay or a menu, enabled and disabled
/// as a whole), their bindings, and each action's value this frame. The game registers its actions at
/// load and reads only actions, never devices, so rebinding and new devices need no game changes (Unity
/// Input System action maps, Unreal Enhanced Input mapping contexts). <see cref="InputSystem"/> writes
/// the values once a frame. Data only.
/// </summary>
public sealed class InputStore
{
    public const int MaxMaps = 8;
    public const int MaxActions = 64;
    public const int MaxBindings = 256;

    // Maps.
    public readonly string[] MapNames = new string[MaxMaps];
    public readonly bool[] MapEnabled = new bool[MaxMaps];
    public int MapCount;

    // Actions.
    public readonly string[] ActionNames = new string[MaxActions];
    public readonly InputActionKind[] ActionKind = new InputActionKind[MaxActions];
    public readonly int[] ActionMap = new int[MaxActions];
    public int ActionCount;

    // Bindings, and the defaults they reset to.
    public readonly InputBinding[] Bindings = new InputBinding[MaxBindings];
    public int BindingCount;
    private readonly InputBinding[] _defaultBindings = new InputBinding[MaxBindings];
    private int _defaultBindingCount;

    /// <summary>Counts binding changes, so prompts and menus rebuild their text only when it changes.</summary>
    public int BindingVersion;

    // Each action's state this frame.

    /// <summary>
    /// The action's value: 0..1 in X for a button, the direction for a vector (sticks and keys, scaled:
    /// a rate, such as degrees per second for look).
    /// </summary>
    public readonly Vector2[] Value = new Vector2[MaxActions];

    /// <summary>The mouse's part of a vector action this frame: a displacement (degrees for look), not a rate.</summary>
    public readonly Vector2[] Delta = new Vector2[MaxActions];

    public readonly bool[] Held = new bool[MaxActions];
    public readonly bool[] WasHeld = new bool[MaxActions];

    /// <summary>Pressed or released this frame, for code that runs once a frame (menus, toggles).</summary>
    public readonly bool[] Pressed = new bool[MaxActions];
    public readonly bool[] Released = new bool[MaxActions];

    /// <summary>
    /// Presses not yet consumed, for a fixed-step simulation: a frame can run no step or several, so a
    /// press is kept until a step takes it (<see cref="ConsumePress"/>) and is never lost or seen twice.
    /// </summary>
    public readonly int[] PendingPresses = new int[MaxActions];

    /// <summary>Actions ignored until their controls are released (see <see cref="SetMapEnabled"/>).</summary>
    public readonly bool[] WaitForRelease = new bool[MaxActions];

    /// <summary>The device used last: prompts and menus show its controls.</summary>
    public InputDevice ActiveDevice;

    public int AddMap(string name, bool enabled)
    {
        MapNames[MapCount] = name;
        MapEnabled[MapCount] = enabled;
        return MapCount++;
    }

    public int AddAction(string name, InputActionKind kind, int map)
    {
        ActionNames[ActionCount] = name;
        ActionKind[ActionCount] = kind;
        ActionMap[ActionCount] = map;
        return ActionCount++;
    }

    public int AddBinding(in InputBinding binding)
    {
        Bindings[BindingCount] = binding;
        ++BindingVersion;
        return BindingCount++;
    }

    /// <summary>Remembers the bindings as registered, for <see cref="ResetToDefaults"/>.</summary>
    public void SaveDefaults()
    {
        Array.Copy(Bindings, _defaultBindings, BindingCount);
        _defaultBindingCount = BindingCount;
    }

    public void ResetToDefaults()
    {
        Array.Copy(_defaultBindings, Bindings, _defaultBindingCount);
        BindingCount = _defaultBindingCount;
        ++BindingVersion;
    }

    /// <summary>
    /// Adds the default bindings of actions that have none, such as actions added since the player's
    /// bindings were saved.
    /// </summary>
    public void AddMissingDefaults()
    {
        var count = BindingCount;
        for (int d = 0; d < _defaultBindingCount; ++d)
        {
            var bound = false;
            for (int i = 0; i < count && !bound; ++i)
                bound = Bindings[i].Action == _defaultBindings[d].Action;
            if (!bound)
                AddBinding(in _defaultBindings[d]);
        }
    }

    /// <summary>The first binding of an action on a device, or -1.</summary>
    public int FindBinding(int action, InputDevice device)
    {
        for (int i = 0; i < BindingCount; ++i)
        {
            if (Bindings[i].Action == action && Bindings[i].Device == device)
                return i;
        }
        return -1;
    }

    /// <summary>Takes a pending press of the action, if there is one.</summary>
    public bool ConsumePress(int action)
    {
        if (PendingPresses[action] == 0)
            return false;
        PendingPresses[action] = 0;
        return true;
    }

    /// <summary>
    /// Enables or disables a map. A disabled map's actions read as released, and their pending presses are
    /// dropped, so a press that opened a menu doesn't also act in it; an enabled map's actions wait for their
    /// controls to be released first.
    /// </summary>
    public void SetMapEnabled(int map, bool enabled)
    {
        MapEnabled[map] = enabled;
        for (int action = 0; action < ActionCount; ++action)
        {
            if (ActionMap[action] != map)
                continue;
            // A button still held when its map comes on (the one that closed a menu) acts only once
            // released and pressed again.
            WaitForRelease[action] = enabled && ActionKind[action] == InputActionKind.Button;
            Value[action] = Vector2.Zero;
            Delta[action] = Vector2.Zero;
            Held[action] = WasHeld[action] = Pressed[action] = Released[action] = false;
            PendingPresses[action] = 0;
        }
    }

    /// <summary>
    /// Binds a control in place of another, on one action. If another action of the same map already
    /// uses it, the two swap, so no control does two things and none is left unbound (as most games'
    /// rebinding menus do).
    /// </summary>
    public void Rebind(int bindingIndex, CompositePart? part, InputControl control)
    {
        ref var binding = ref Bindings[bindingIndex];
        var previous = part is { } p ? binding.Part(p) : binding.Control;
        var map = ActionMap[binding.Action];
        for (int i = 0; i < BindingCount; ++i)
        {
            ref var other = ref Bindings[i];
            if (ActionMap[other.Action] != map)
                continue;
            if (other.Kind == InputBindingKind.Control && other.Control == control && !(i == bindingIndex && part is null))
                other.Control = previous;
            else if (other.Kind == InputBindingKind.Composite)
            {
                for (var q = CompositePart.Up; q <= CompositePart.Right; ++q)
                {
                    if (other.Part(q) == control && !(i == bindingIndex && part == q))
                        other.SetPart(q, previous);
                }
            }
        }
        if (part is { } r)
            binding.SetPart(r, control);
        else
            binding.Control = control;
        ++BindingVersion;
    }
}
