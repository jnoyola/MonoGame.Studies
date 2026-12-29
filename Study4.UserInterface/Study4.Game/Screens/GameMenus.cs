using Study4.Game.Scene;
using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>What the settings screen changes outside the UI itself.</summary>
public sealed class Options
{
    public bool DamageNumbers = true, Nameplates = true, QuestTracker = true, Minimap = true, MapTurns = true, Compass = true, MuteInBackground = true;
    public float MasterVolume = 0.8f, MusicVolume = 0.6f, EffectsVolume = 0.9f, VoiceVolume = 1f;
}

/// <summary>Opens the game's screens, so each one needs to know only what it asks for.</summary>
public sealed class GameMenus(
    Ui ui, GameControls controls, Options options, Bag bag, Encounter game, Arena arena, MapPictures map, MapNotes notes, Chest chest,
    Action quit)
{
    public GameControls Controls => controls;
    public Action Quit => quit;
    public Encounter Game => game;
    public Bag Bag => bag;

    public void OpenPause() => ui.Screens.Open(new PauseScreen(this));
    public void Open(BookPage page) => ui.Screens.Open(Create(page));
    /// <summary>Goes from one page of the book to another.</summary>
    public void Turn(BookPage page) => ui.Screens.Replace(Create(page, turned: true));

    private BookScreen Create(BookPage page, bool turned = false) => page switch
    {
        BookPage.Equipment => new EquipmentScreen(this, arena.Doll) { Turned = turned },
        BookPage.Inventory => new InventoryScreen(this) { Turned = turned },
        _ => new MapScreen(this, arena, map, notes) { Turned = turned },
    };

    public void OpenChest()
    {
        chest.Opened = true;
        ui.Screens.Open(new LootScreen(this, chest));
    }

    public void OpenSettings() => ui.Screens.Open(new SettingsScreen(ui, this, options));

    /// <summary>
    /// Adds the key that presses a button (its <see cref="Element.Shortcut"/> or <see
    /// cref="Element.StandsFor"/>) at its right end.
    /// </summary>
    public T WithKey<T>(T button) where T : Button
    {
        var key = button.StandsFor switch { MenuInput.Submit => controls.Submit, MenuInput.Cancel => controls.Cancel, _ => button.Shortcut!.Value };
        button.Children.Add(new Spacer { Height = 0f });
        button.Children.Add(new KeyPrompt(controls.Store, key));
        return button;
    }

    /// <summary>What the select and back buttons are, for the bottom corner of a menu.</summary>
    public Element Prompts() => new Row
    {
        Anchor = Anchors.BottomRight, Gap = 28f,
        Children =
        {
            new KeyPrompt(controls.Store, controls.Submit, "Select"),
            new KeyPrompt(controls.Store, controls.Cancel, "Back"),
        },
    };
}
