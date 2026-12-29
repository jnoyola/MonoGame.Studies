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
    public readonly int NextTarget, Pause, Inventory;
    // Menus.
    public readonly int Navigate, Submit, Cancel, PreviousTab, NextTab;
    // The study's own.
    public readonly int Gallery, Theme, Crowd, Retained;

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
        Pause = Button("Menu", Gameplay, [Keys.Escape], [Buttons.Start]);
        Inventory = Button("Inventory", Gameplay, [Keys.I], [Buttons.Back]);

        Navigate = s.AddAction("Navigate", InputActionKind.Vector2, Menu);
        s.AddBinding(InputBinding.Keys(Navigate, K(Keys.Up), K(Keys.Down), K(Keys.Left), K(Keys.Right)));
        s.AddBinding(InputBinding.Keys(Navigate, K(Keys.W), K(Keys.S), K(Keys.A), K(Keys.D)));
        s.AddBinding(InputBinding.Keys(Navigate, P(Buttons.DPadUp), P(Buttons.DPadDown), P(Buttons.DPadLeft), P(Buttons.DPadRight)));
        s.AddBinding(InputBinding.Stick(Navigate, PadStick.Left, 0.5f, 0.9f, 1f, Vector2.One));
        Submit = Button("Select", Menu, [Keys.Enter, Keys.Space], [Buttons.A]);
        Cancel = Button("Back", Menu, [Keys.Escape, Keys.Back], [Buttons.B, Buttons.Start]);
        PreviousTab = Button("Previous tab", Menu, [Keys.Q], [Buttons.LeftShoulder]);
        NextTab = Button("Next tab", Menu, [Keys.E], [Buttons.RightShoulder]);

        Gallery = Button("Gallery", Study, [Keys.G], []);
        Theme = Button("Theme", Study, [Keys.T], []);
        Crowd = Button("Crowd", Study, [Keys.R], []);
        Retained = Button("Retained", Study, [Keys.C], []);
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
