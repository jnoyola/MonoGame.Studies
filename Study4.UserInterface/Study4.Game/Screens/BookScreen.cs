using Microsoft.Xna.Framework;
using Study4.Game.UI;

namespace Study4.Game.Screens;

public enum BookPage : byte { Equipment, Inventory, Map }

/// <summary>
/// One of the pages about the hero, with the others a tab away. The key that opens a page also closes it, and
/// turns to it from another.
/// </summary>
public abstract class BookScreen : Screen
{
    private static readonly string[] Names = ["Equipment", "Inventory", "Map"];

    private readonly BookPage _page;
    private readonly int[] _keys;       // by page
    private Element _panel = null!;

    protected GameMenus Menus { get; }
    protected GameControls Controls => Menus.Controls;

    /// <summary>The hero stands beside the page, which leaves the left of the screen free.</summary>
    public bool ShowsHero { get; }
    /// <summary>Came from another page, so the panel is there already.</summary>
    public bool Turned { get; init; }

    protected BookScreen(GameMenus menus, BookPage page, bool showsHero)
    {
        (Menus, _page, ShowsHero, Dims) = (menus, page, showsHero, !showsHero);
        _keys = [Controls.ToEquipment, Controls.ToInventory, Controls.ToMap];
    }

    /// <summary>Builds the page: a row of tabs, with something at its right end, over the body.</summary>
    protected void Build(Element body, params Element[] corner)
    {
        var header = new Row { Gap = 14f, Children = { new KeyPrompt(Controls.Store, Controls.PreviousTab) } };
        for (int i = 0; i < Names.Length; ++i)
        {
            var page = (BookPage)i;
            header.Children.Add(new Row
            {
                Look = t => t.Tab, Padding = (20f, 8f), Focusable = true, Selected = page == _page, OnClick = () => TurnTo(page),
                Children = { new Label(Names[i], t => t.Heading with { Size = 28f }) },
            });
        }
        header.Children.Add(new KeyPrompt(Controls.Store, Controls.NextTab));
        header.Children.Add(new Spacer { Height = 0f });
        foreach (var element in corner)
            header.Children.Add(element);

        _panel = new Column
        {
            Offset = new(0f, -24f), Height = Size.Percent(0.9f), Look = t => t.Panel, Padding = (40f, 30f), Gap = 20f,
            Children = { header, new Element { Look = t => t.Divider, Height = 1f }, body },
        };
        (_panel.Anchor, _panel.Width) = ShowsHero ? (Anchors.Right, 1180f) : (Anchors.Center, Size.Percent(0.97f));
        Children.Add(new SafeZone { Children = { _panel, Menus.Prompts() } });
    }

    private void TurnTo(BookPage page)
    {
        if (page != _page)
            Menus.Turn(page);
    }

    public override void OnTab(int direction) => TurnTo((BookPage)(((int)_page + direction + Names.Length) % Names.Length));

    public override bool OnShortcuts(ulong pressed)
    {
        for (int i = 0; i < _keys.Length; ++i)
        {
            if ((pressed >> _keys[i] & 1) == 0)
                continue;
            if (i == (int)_page)
                Close();
            else
                TurnTo((BookPage)i);
            return true;
        }
        return false;
    }

    public override void OnOpened()
    {
        base.OnOpened();
        if (!Turned)
            _panel.Play(Motion.RiseIn with { Translate = (new Vector2(ShowsHero ? 70f : 0f, ShowsHero ? 0f : 40f), Vector2.Zero) });
    }
}
