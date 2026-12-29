using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Study4.Game.Input;

namespace Study4.Game;

/// <summary>The game's actions and their bindings, on Study 3's input system.</summary>
public sealed class GameControls
{
    public readonly InputStore Store = new();

    // Maps.
    public readonly int Gameplay, Menu, Study;

    // Gameplay.
    public readonly int[] Abilities = new int[5];
    public readonly int NextTarget, Interact, Pause, Inventory, Equipment, Map, Move, Turn;
    // Menus.
    public readonly int Navigate, Submit, Cancel, PreviousTab, NextTab;
    // Shortcuts to a menu's own controls (UI.Element.Shortcut).
    public readonly int ToInventory, ToEquipment, ToMap, Drop, Split, Equip, Compare, TakeOff, ZoomIn, ZoomOut, ClearWaypoint, TakeAll;
    public readonly int[] Shortcuts;
    // The study's own.
    public readonly int Gallery, Theme, Crowd, CrowdMotion;

    public GameControls()
    {
        var s = Store;
        Gameplay = s.AddMap("Gameplay", enabled: true);
        Menu = s.AddMap("Menu", enabled: false);
        Study = s.AddMap("Study", enabled: true);

        Buttons[] pad = [Buttons.X, Buttons.Y, Buttons.B, Buttons.RightShoulder, Buttons.LeftShoulder];
        for (int i = 0; i < Abilities.Length; ++i)
            Abilities[i] = Button($"Ability {i + 1}", Gameplay, [Keys.D1 + i], [pad[i]]);
        NextTarget = Button("Next target", Gameplay, [Keys.Tab], [Buttons.DPadRight]);
        Interact = Button("Interact", Gameplay, [Keys.F], [Buttons.A]);
        Pause = Button("Menu", Gameplay, [Keys.Escape], [Buttons.Start]);
        Inventory = Button("Inventory", Gameplay, [Keys.I], [Buttons.Back]);
        Equipment = Button("Equipment", Gameplay, [Keys.O], [Buttons.DPadLeft]);
        Map = Button("Map", Gameplay, [Keys.M], [Buttons.DPadUp]);

        Move = s.AddAction("Move", InputActionKind.Vector2, Gameplay);
        s.AddBinding(InputBinding.Keys(Move, K(Keys.W), K(Keys.S), K(Keys.A), K(Keys.D)));
        s.AddBinding(InputBinding.Stick(Move, PadStick.Left, 0.2f, 0.95f, 1f, Vector2.One));
        Turn = s.AddAction("Turn", InputActionKind.Vector2, Gameplay);
        s.AddBinding(InputBinding.Keys(Turn, K(Keys.Up), K(Keys.Down), K(Keys.Left), K(Keys.Right)));
        s.AddBinding(InputBinding.Stick(Turn, PadStick.Right, 0.2f, 0.95f, 1.5f, Vector2.One));

        Navigate = s.AddAction("Navigate", InputActionKind.Vector2, Menu);
        s.AddBinding(InputBinding.Keys(Navigate, K(Keys.Up), K(Keys.Down), K(Keys.Left), K(Keys.Right)));
        s.AddBinding(InputBinding.Keys(Navigate, K(Keys.W), K(Keys.S), K(Keys.A), K(Keys.D)));
        s.AddBinding(InputBinding.Keys(Navigate, P(Buttons.DPadUp), P(Buttons.DPadDown), P(Buttons.DPadLeft), P(Buttons.DPadRight)));
        s.AddBinding(InputBinding.Stick(Navigate, PadStick.Left, 0.5f, 0.9f, 1f, Vector2.One));
        Submit = Button("Select", Menu, [Keys.Space, Keys.Enter], [Buttons.A]);
        Cancel = Button("Back", Menu, [Keys.Tab, Keys.Escape, Keys.Back], [Buttons.B, Buttons.Start]);
        PreviousTab = Button("Previous tab", Menu, [Keys.Q], [Buttons.LeftShoulder]);
        NextTab = Button("Next tab", Menu, [Keys.E], [Buttons.RightShoulder]);
        // Some share a key: no screen has both.
        ToInventory = Button("Inventory page", Menu, [Keys.I], [Buttons.Back]);
        ToEquipment = Button("Equipment page", Menu, [Keys.O], []);
        ToMap = Button("Map page", Menu, [Keys.M], []);
        Drop = Button("Drop", Menu, [Keys.X, Keys.Delete], [Buttons.X]);
        Split = Button("Split", Menu, [Keys.C], [Buttons.Y]);
        Equip = Button("Equip", Menu, [Keys.F], []);
        s.AddBinding(InputBinding.Button(Equip, InputControl.Trigger(PadTrigger.Right)));
        Compare = Button("Compare", Menu, [Keys.V], []);
        s.AddBinding(InputBinding.Button(Compare, InputControl.Trigger(PadTrigger.Left)));
        TakeOff = Button("Take off", Menu, [Keys.X], [Buttons.X]);
        ZoomIn = Button("Zoom in", Menu, [Keys.OemPlus, Keys.Add], []);
        s.AddBinding(InputBinding.Button(ZoomIn, InputControl.Trigger(PadTrigger.Right)));
        ZoomOut = Button("Zoom out", Menu, [Keys.OemMinus, Keys.Subtract], []);
        s.AddBinding(InputBinding.Button(ZoomOut, InputControl.Trigger(PadTrigger.Left)));
        ClearWaypoint = Button("Clear waypoint", Menu, [Keys.X], [Buttons.X]);
        // On a keyboard, the key that opens a chest also empties it.
        TakeAll = Button("Take all", Menu, [Keys.F], [Buttons.X]);
        Shortcuts = [ToInventory, ToEquipment, ToMap, Drop, Split, Equip, Compare, TakeOff, ZoomIn, ZoomOut, ClearWaypoint, TakeAll];

        Gallery = Button("Gallery", Study, [Keys.G], []);
        Theme = Button("Theme", Study, [Keys.T], []);
        Crowd = Button("Crowd", Study, [Keys.R], []);
        CrowdMotion = Button("Crowd motion", Study, [Keys.N], []);
        s.SaveDefaults();
    }

    private int Button(string name, int map, Keys[] keys, Buttons[] buttons)
    {
        var action = Store.AddAction(name, InputActionKind.Button, map);
        foreach (var key in keys)
            Store.AddBinding(InputBinding.Button(action, K(key)));
        foreach (var button in buttons)
            Store.AddBinding(InputBinding.Button(action, P(button)));
        return action;
    }

    private static InputControl K(Keys key) => InputControl.Key(key);
    private static InputControl P(Buttons button) => InputControl.Pad(button);
}
