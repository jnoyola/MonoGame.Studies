using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>What the settings screen changes outside the UI itself.</summary>
public sealed class Options
{
    public bool DamageNumbers = true, Nameplates = true, QuestTracker = true, MuteInBackground = true;
    public float MasterVolume = 0.8f, MusicVolume = 0.6f, EffectsVolume = 0.9f, VoiceVolume = 1f;
}

/// <summary>Opens the game's screens, so each one needs to know only what it asks for.</summary>
public sealed class GameMenus(Ui ui, GameControls controls, Options options, Bag bag, Encounter game, Action quit)
{
    public GameControls Controls => controls;
    public Action Quit => quit;

    public void OpenPause() => ui.Screens.Open(new PauseScreen(this));
    public void OpenInventory() => ui.Screens.Open(new InventoryScreen(this, bag, game));
    public void OpenSettings() => ui.Screens.Open(new SettingsScreen(ui, this, options));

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
