using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>Something in the bag beside what the hero wears in its place.</summary>
public sealed class CompareScreen : Screen
{
    private readonly Element _box;

    public CompareScreen(GameMenus menus, Item item, Item? worn, Action onEquip)
    {
        IsDialog = true;
        var (now, then) = (new ItemDetails { Width = Size.Grow() }, new ItemDetails { Width = Size.Grow() });
        now.Show(worn, worn, empty: "Nothing worn");
        then.Show(item, worn, sayWith: false);
        var equip = menus.WithKey(new Button("Equip", () => { Close(); onEquip(); }, "breastplate")
        {
            Shortcut = menus.Controls.Equip, Look = t => t.Primary, Width = Size.Grow(),
        });
        FirstFocus = equip;
        Children.Add(_box = new Column
        {
            Anchor = Anchors.Center, Width = 880f, Height = Size.Percent(0.8f), MaxSize = new(float.PositiveInfinity, 760f),
            Look = t => t.Panel, Padding = 34f, Gap = 18f,
            Children =
            {
                new Row { Height = Size.Grow(), Align = Align.Stretch, Gap = 20f, Children = { Side("WORN NOW", now), Side("IN YOUR BAG", then) } },
                new Row { Gap = 14f, Children = { menus.WithKey(new Button("Close", Close) { StandsFor = MenuInput.Cancel, Width = Size.Grow() }), equip } },
            },
        });
    }

    private static Column Side(string name, ItemDetails details)
    {
        details.Height = Size.Grow();
        return new Column { Width = Size.Grow(), Gap = 10f, Children = { new Label(name, t => t.Caption) { Color = t => t.Accent }, details } };
    }

    public override void OnOpened()
    {
        base.OnOpened();
        _box.Play(Motion.Pop);
    }
}
