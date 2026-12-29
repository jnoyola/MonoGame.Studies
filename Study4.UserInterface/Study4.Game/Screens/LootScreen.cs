using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>
/// What is in a chest: a list to take from, one by one or all at once, and what the highlighted thing is, against what
/// the hero wears. It closes when the last thing is taken; opened after that, it only says so.
/// </summary>
public sealed class LootScreen : Screen
{
    private readonly GameMenus _menus;
    private readonly Chest _chest;
    private readonly Element _box, _space;
    private readonly Column _list;
    private readonly Label _full = new("Your bag has no room for the rest.", t => t.Strong) { Color = t => t.Worse, Visible = false };
    private readonly ItemDetails _details = new() { Width = 430f };
    private Find? _shown;

    public LootScreen(GameMenus menus, Chest chest)
    {
        (_menus, _chest) = (menus, chest);
        var scroll = new ScrollView { Content = { Gap = 6f } };
        _list = scroll.Content;
        foreach (var item in chest.Items)
            _list.Children.Add(new Find(this, item));
        if (chest.IsEmpty)
        {
            _list.Children.Add(new Row { Padding = (12f, 9f), Children = { new Label("(Empty)") { Color = t => t.InkMuted } } });
            _details.Show(null, empty: "");
        }
        else
            FirstFocus = _list.Children[0];
        Children.Add(_box = new Column
        {
            Anchor = Anchors.Center, Width = 1060f, Height = Size.Percent(0.82f), MaxSize = new(float.PositiveInfinity, 800f),
            Look = t => t.Panel, Padding = 34f, Gap = 18f,
            Children =
            {
                new Row
                {
                    Gap = 10f,
                    Children =
                    {
                        new Label(chest.Name, t => t.Heading) { Width = Size.Grow() },
                        (_space = new Row
                        {
                            Gap = 10f,
                            Children =
                            {
                                new Icon("backpack", 24f) { Color = t => t.InkMuted },
                                new Label("", t => t.Strong with { Tabular = true }) { Color = t => t.InkMuted }
                                    .Bind(() => menus.Bag.Version, (l, _) => l.Set(menus.Bag.Filled, after: $" / {Bag.Size}")),
                            },
                        }),
                    },
                },
                new Row { Height = Size.Grow(), Align = Align.Stretch, Gap = 24f, Children = { scroll, _details } },
                _full,
                new Row
                {
                    Gap = 14f,
                    Children =
                    {
                        // Each has its key, so without a pointer the highlight stays in the list.
                        menus.WithKey(new Button("Close", Close) { StandsFor = MenuInput.Cancel, PointerOnly = true, Width = Size.Grow() }),
                        menus.WithKey(new Button("Take", () => Take(_shown!))
                        {
                            StandsFor = MenuInput.Submit, PointerOnly = true, Enabled = !chest.IsEmpty, Width = Size.Grow(),
                        }),
                        menus.WithKey(new Button("Take all", TakeAll)
                        {
                            Shortcut = menus.Controls.TakeAll, PointerOnly = true, Enabled = !chest.IsEmpty, Look = t => t.Primary, Width = Size.Grow(),
                        }),
                    },
                },
            },
        });
    }

    public override void OnOpened()
    {
        base.OnOpened();
        _box.Play(Motion.Pop);
        _list.PlayChildren(Motion.RiseIn, delay: 0.06f);
    }

    private void Take(Find find)
    {
        if (!TryTake(find))
            return;
        _space.Play(Motion.Punch);
        if (_chest.IsEmpty)
            Close();
    }

    private void TakeAll()
    {
        foreach (var find in _list.Children.ToArray())
            TryTake((Find)find);
        if (_chest.IsEmpty)
            Close();
    }

    private bool TryTake(Find find)
    {
        if (!_chest.Take(find.Item, _menus.Bag, _menus.Game))
        {
            _full.Visible = true;
            return false;
        }
        var index = _list.Children.IndexOf(find);
        _list.Children.Remove(find);
        if (_list.Children.Count == 0)
            return true;
        // On to what moved up into its place, or up from the end.
        var next = (Find)_list.Children[Math.Min(index, _list.Children.Count - 1)];
        if (_shown == find)
            Show(next);
        if (!Ui!.Input.HasPointer)
            Ui.Input.Focus(next);
        return true;
    }

    private void Show(Find find)
    {
        if (_shown != null)
            _shown.Selected = false;
        _shown = find;
        find.Selected = true;     // still marked while the pointer is on a button
        _details.Show(find.Item, find.Item.Slot == null ? null : _menus.Bag.WornFor(find.Item));
    }

    /// <summary>The details stay with the last thing highlighted while the pointer goes to the buttons.</summary>
    public override void OnUpdated()
    {
        if (Ui?.Input.Focused is Find find && find != _shown)
            Show(find);
        else if (_shown == null && !_chest.IsEmpty)
            Show((Find)_list.Children[0]);
    }

    /// <summary>One thing in the chest. Pressing it takes it.</summary>
    private sealed class Find : Row
    {
        public Item Item { get; }

        public Find(LootScreen screen, Item item)
        {
            Item = item;
            (Look, Padding, Gap, Focusable, OnClick) = (t => t.Item, (12f, 9f), 16f, true, () => screen.Take(this));
            var icon = new ItemIcon();
            icon.Show(item);
            Children.Add(icon);
            Children.Add(new Column
            {
                Width = Size.Grow(), Gap = 1f,
                Children =
                {
                    new Label(item.Title, t => t.Strong) { Width = Size.Grow(), Wrap = true, Color = Rarities.OnPanel(item.Rarity) },
                    new Label(ItemDetails.KindOf(item), t => t.Small) { Color = t => t.InkMuted },
                },
            });
        }
    }
}
