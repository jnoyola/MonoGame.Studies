using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>The menu over a paused game.</summary>
public sealed class PauseScreen : Screen
{
    private readonly Column _menu;

    public PauseScreen(GameMenus menus)
    {
        Children.Add(new SafeZone
        {
            Children =
            {
                new Column
                {
                    Anchor = Anchors.Left, Offset = new(90f, 0f), Align = Align.Start, Gap = 34f,
                    Children =
                    {
                        new Column
                        {
                            Gap = 2f,
                            Children =
                            {
                                new Label("PAUSED", t => t.Caption) { Color = t => t.SceneAccent },
                                new Label("Study 4", t => t.Title),
                            },
                        },
                        (_menu = new Column
                        {
                            Width = 440f, Gap = 12f, Wraps = true,
                            Children =
                            {
                                new Button("Resume", Close, "crossed-swords"),
                                new Button("Equipment", () => menus.Open(BookPage.Equipment), "breastplate"),
                                new Button("Inventory", () => menus.Open(BookPage.Inventory), "backpack"),
                                new Button("Map", () => menus.Open(BookPage.Map), "compass"),
                                new Button("Settings", menus.OpenSettings, "cog"),
                                new Button("Quit", () => AskToQuit(menus), "exit-door"),
                            },
                        }),
                    },
                },
                menus.Prompts(),
            },
        });
    }

    private void AskToQuit(GameMenus menus) =>
        Ui!.Screens.Open(new ConfirmScreen("Leave the fight?", "Progress since the last campfire will be lost.", "Quit", menus.Quit));

    public override void OnOpened()
    {
        base.OnOpened();
        _menu.PlayChildren(Motion.SlideIn, delay: 0.04f);
    }
}

/// <summary>Asks before doing something that can't be undone. The harmless answer has the highlight.</summary>
public sealed class ConfirmScreen : Screen
{
    private readonly Element _box;

    public ConfirmScreen(string title, string text, string yes, Action onYes, string no = "Stay")
    {
        IsDialog = true;
        FirstFocus = new Button(no, Close) { Width = Size.Grow(), Justify = Justify.Center };
        Children.Add(_box = new Column
        {
            Anchor = Anchors.Center, Width = 620f, Look = t => t.Panel, Padding = 38f, Gap = 14f,
            Children =
            {
                new Label(title, t => t.Heading),
                new Label(text) { Width = Size.Grow(), Wrap = true, Color = t => t.InkMuted },
                new Row
                {
                    Gap = 14f, Padding = new Edges(0f, 18f, 0f, 0f),
                    Children = { FirstFocus, new Button(yes, () => { Close(); onYes(); }) { Width = Size.Grow(), Justify = Justify.Center } },
                },
            },
        });
    }

    public override void OnOpened()
    {
        base.OnOpened();
        _box.Play(Motion.Pop);
    }
}
