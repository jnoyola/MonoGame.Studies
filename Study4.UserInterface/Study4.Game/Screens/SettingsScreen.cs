using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>The player's settings. Each acts at once, so the page is its own preview.</summary>
public sealed class SettingsScreen : Screen
{
    private static readonly float[] Scales = [0.8f, 0.9f, 1f, 1.1f, 1.2f, 1.35f];
    private static readonly float[] TextSizes = [0.9f, 1f, 1.15f, 1.3f, 1.5f];

    private readonly Tabs _tabs;
    private readonly Element _panel;

    public SettingsScreen(Ui ui, GameMenus menus, Options options)
    {
        var controls = menus.Controls;
        _tabs = new Tabs(new KeyPrompt(controls.Store, controls.PreviousTab), new KeyPrompt(controls.Store, controls.NextTab)) { Height = Size.Grow() }
            .Add("Interface", Page(
                FirstFocus = new ChoiceSetting("Theme", [.. Themes.All.Select(t => t.Name)],
                    () => Array.IndexOf(Themes.All, ui.Theme), i => ui.Theme = Themes.All[i]),
                new ChoiceSetting("Interface size", [.. Scales.Select(s => $"{s:P0}")], () => Nearest(Scales, ui.UserScale), i => ui.UserScale = Scales[i]),
                new ChoiceSetting("Text size", [.. TextSizes.Select(s => $"{s:P0}")], () => Nearest(TextSizes, ui.TextScale), i => ui.TextScale = TextSizes[i]),
                new SliderSetting("Screen margin", () => ui.SafeArea, v => ui.SafeArea = v, 0f, 0.1f, 0.005f, "P1"),
                new ToggleSetting("Reduce motion", () => ui.ReduceMotion, v => ui.ReduceMotion = v)))
            .Add("HUD", Page(
                new ToggleSetting("Damage numbers", () => options.DamageNumbers, v => options.DamageNumbers = v),
                new ToggleSetting("Nameplates", () => options.Nameplates, v => options.Nameplates = v),
                new ToggleSetting("Quest tracker", () => options.QuestTracker, v => options.QuestTracker = v),
                new ToggleSetting("Compass", () => options.Compass, v => options.Compass = v),
                new ToggleSetting("Minimap", () => options.Minimap, v => options.Minimap = v),
                new ToggleSetting("Turn the minimap with the view", () => options.MapTurns, v => options.MapTurns = v)))
            .Add("Audio", Page(
                new SliderSetting("Everything", () => options.MasterVolume, v => options.MasterVolume = v),
                new SliderSetting("Music", () => options.MusicVolume, v => options.MusicVolume = v),
                new SliderSetting("Effects", () => options.EffectsVolume, v => options.EffectsVolume = v),
                new SliderSetting("Voices", () => options.VoiceVolume, v => options.VoiceVolume = v),
                new ToggleSetting("Mute in the background", () => options.MuteInBackground, v => options.MuteInBackground = v)));
        Children.Add(new SafeZone
        {
            Children =
            {
                (_panel = new Column
                {
                    Anchor = Anchors.Center, Offset = new(0f, -20f), Width = 1040f, Height = 660f,
                    MaxSize = new(ui.Root.Box.Width * 0.94f, ui.Root.Box.Height * 0.86f),
                                        Look = t => t.Panel, Padding = (44f, 36f), Gap = 22f,
                    Children =
                    {
                        new Label("Settings", t => t.Title with { Size = 48f }),
                        _tabs,
                    },
                }),
                menus.Prompts(),
            },
        });
    }

    private static ScrollView Page(params Element[] settings)
    {
        var page = new ScrollView { Content = { Gap = 6f } };
        foreach (var setting in settings)
            page.Content.Children.Add(setting);
        return page;
    }

    private static int Nearest(float[] values, float value)
    {
        var best = 0;
        for (int i = 1; i < values.Length; ++i)
        {
            if (MathF.Abs(values[i] - value) < MathF.Abs(values[best] - value))
                best = i;
        }
        return best;
    }

    public override void OnTab(int direction) => _tabs.Move(direction);

    public override void OnOpened()
    {
        base.OnOpened();
        _panel.Play(Motion.RiseIn);
    }
}
