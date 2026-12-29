using Microsoft.Xna.Framework;
using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>
/// The hero's bag beside the hero: a grid to look through and rearrange, and what the highlighted thing
/// is. A thing moves by dragging it, or by choosing it and then its new place, on any device.
/// </summary>
public sealed class InventoryScreen : Screen
{
    private readonly Bag _bag;
    private readonly GameControls _controls;
    private readonly BagSlot[] _slots = new BagSlot[Bag.Size];
    private readonly Element _panel;
    private readonly ItemDetails _details = new();
    private readonly Icon _held = new(null, 64f) { Visible = false, Outline = 2f };
    private int _carried = -1;

    public InventoryScreen(GameMenus menus, Bag bag, Encounter game)
    {
        (_bag, _controls) = (bag, menus.Controls);
        Dims = false;   // the hero stands beside it
        var grid = new Element { Flow = Flow.Grid, Columns = 7, Gap = 10f };
        for (int i = 0; i < _slots.Length; ++i)
            grid.Children.Add(_slots[i] = new BagSlot(this, i));
        var scroll = new ScrollView { Content = { Children = { grid }, Padding = 8f } };

        Children.Add(new SafeZone
        {
            Children =
            {
                (_panel = new Column
                {
                    Anchor = Anchors.Right, Offset = new(0f, -24f), Width = 1180f, Height = Size.Percent(0.9f), Look = t => t.Panel, Padding = (40f, 32f), Gap = 20f,
                    Children =
                    {
                        new Row
                        {
                            Gap = 14f,
                            Children =
                            {
                                new Label("Inventory", t => t.Title with { Size = 48f }) { Width = Size.Grow() },
                                new Icon("coins", 28f) { Color = t => t.Accent },
                                new Label("", t => t.Strong with { Tabular = true }).Bind(() => game.Gold, (l, gold) => l.Set(gold, "N0")),
                                new Element { Width = 10f },
                                new Button("Sort", bag.Sort, "book-cover"),
                            },
                        },
                        new Element { Look = t => t.Divider, Height = 1f },
                        new Row
                        {
                            Height = Size.Grow(), Align = Align.Stretch, Gap = 28f,
                            Children = { scroll, _details },
                        },
                    },
                }),
                menus.Prompts(),
            },
        });
        Children.Add(_held);
        FirstFocus = _slots[0];
        this.Bind(() => bag.Version, (_, _) => Refresh());
    }

    public override void OnOpened()
    {
        base.OnOpened();
        _panel.Play(Motion.RiseIn with { Translate = (new Vector2(70f, 0f), Vector2.Zero) });
    }

    public override void OnCancel()
    {
        if (_carried >= 0)
            Carry(-1);
        else
            Close();
    }

    private void Refresh()
    {
        for (int i = 0; i < _slots.Length; ++i)
            _slots[i].Show(_bag.Places[i], carried: i == _carried);
        if (Ui?.Input.Focused is BagSlot slot)
            _details.Show(_bag.Places[slot.Place]);
    }

    /// <summary>Picks a place's thing up, or puts it down (-1).</summary>
    private void Carry(int place)
    {
        _carried = place;
        _held.Visible = place >= 0;
        if (place >= 0)
        {
            _held.Name = _bag.Places[place]!.Icon;
            _held.Color = Rarities.Fill(_bag.Places[place]!.Rarity);
            _held.Play(Motion.Pop with { Translate = null });
        }
        Refresh();
        Follow();
    }

    /// <summary>A place was chosen: take what is there, or put down what is held.</summary>
    private void Choose(int place)
    {
        if (_carried < 0)
        {
            if (_bag.Places[place] != null)
                Carry(place);
            return;
        }
        _bag.Swap(_carried, place);
        _slots[place].Land();
        Carry(-1);
    }

    /// <summary>Keeps the held thing by the pointer, or over the highlighted place.</summary>
    public void Follow()
    {
        if (_carried < 0 || Ui == null)
            return;
        var at = Ui.Input.HasPointer ? Ui.Input.Pointer / Ui.PixelsPerUnit + new Vector2(-32f)
            : Ui.Input.Focused is { } focused ? focused.ScreenRect.Centre / Ui.PixelsPerUnit + new Vector2(-32f, -58f)
            : _held.Translate;
        _held.Translate = at;
    }

    /// <summary>A place in the bag.</summary>
    private sealed class BagSlot : Element
    {
        private readonly InventoryScreen _screen;
        private readonly Icon _icon = new(null, 58f) { Anchor = Anchors.Center };
        private readonly Label _count = new("", t => t.Overlay with { Size = 18f }) { Anchor = Anchors.BottomRight, Offset = new(-8f, -2f), Visible = false };
        private Rarity _rarity;

        public int Place { get; }

        public BagSlot(InventoryScreen screen, int place)
        {
            (_screen, Place) = (screen, place);
            (Height, Focusable) = (88f, true);
            Look = t => t.Slot;
            OnClick = () => screen.Choose(place);
            Children.Add(_icon);
            Children.Add(_count);
        }

        public void Show(Item? item, bool carried)
        {
            _icon.Name = item?.Icon;
            _icon.Opacity = carried ? 0.25f : 1f;
            CanDrag = item != null;
            _count.Visible = item is { Count: > 1 };
            if (item != null)
            {
                _count.Set(item.Count);
                _rarity = item.Rarity;
                _icon.Color = Rarities.Fill(item.Rarity);
            }
            Look = item == null ? t => t.Slot with { Fill = t.Slot.Fill.Top.Alpha(0.5f), Border = t.Slot.Border.Alpha(0.5f) }
                : Rarities.Slot(_rarity);
        }

        public void Land() => _icon.Play(Motion.Punch);

        protected internal override void OnFocused() => _screen._details.Show(_screen._bag.Places[Place]);
        protected internal override void OnDragStart() => _screen.Carry(Place);

        protected internal override void OnDragEnd(Element? over)
        {
            if (over is BagSlot slot)
                _screen.Choose(slot.Place);
            else
                _screen.Carry(-1);
        }
    }
}

/// <summary>What each rarity looks like, the same in every theme: players learn these colours.</summary>
public static class Rarities
{
    private static readonly uint[] Tops = [0xE9E6DE, 0xA8EFA0, 0x9CCBFF, 0xDDB0FF, 0xFFD98A];
    private static readonly uint[] Bottoms = [0xA9A9B0, 0x4DAF5C, 0x4683E0, 0x9450DD, 0xEE8F2E];

    private static readonly Func<Theme, Fill>[] Fills = [.. Enum.GetValues<Rarity>().Select(r => (Func<Theme, Fill>)(_ => new Fill(Paint.Rgb(Tops[(int)r]), Paint.Rgb(Bottoms[(int)r]))))];
    private static readonly Func<Theme, Style>[] Slots = [.. Enum.GetValues<Rarity>().Select(r => (Func<Theme, Style>)(t => t.Slot with
    {
        Fill = new Fill(t.Slot.Fill.Top, Paint.Rgb(Bottoms[(int)r], 0.34f)), Border = Paint.Rgb(Bottoms[(int)r], 0.7f),
    }))];

    public static Func<Theme, Fill> Fill(Rarity rarity) => Fills[(int)rarity];
    public static Func<Theme, Style> Slot(Rarity rarity) => Slots[(int)rarity];
}

/// <summary>The highlighted thing's name, kind, numbers and story.</summary>
public sealed class ItemDetails : Column
{
    private const int MaxStats = 3;

    private readonly Label _name = new("", t => t.Heading) { Width = Size.Grow(), Wrap = true };
    private readonly Label _kind = new("", t => t.Caption);
    private readonly Icon _icon = new(null, 120f) { Anchor = Anchors.Center };
    private readonly Label _text = new("") { Wrap = true, Color = t => t.InkMuted };
    private readonly Element _divider = new() { Look = t => t.Divider, Height = 1f };
    private readonly (Row Row, Label Name, Label Amount, Label Change)[] _stats = new (Row, Label, Label, Label)[MaxStats];
    private Item? _item;

    public ItemDetails()
    {
        (Look, Width, Padding, Gap) = (t => t.Card, 350f, 26f, 14f);
        Children.Add(new Element { Height = 170f, Children = { _icon } });
        Children.Add(new Column { Gap = 4f, Children = { _kind, _name } });
        Children.Add(_divider);
        for (int i = 0; i < MaxStats; ++i)
        {
            var stat = (Row: new Row { Gap = 12f }, Name: new Label("") { Width = Size.Grow(), Color = t => t.InkMuted }, Amount: new Label("", t => t.Strong), Change: new Label("", t => t.Strong) { Width = 62f, AlignText = 1f });
            stat.Row.Children.Add(stat.Name);
            stat.Row.Children.Add(stat.Amount);
            stat.Row.Children.Add(stat.Change);
            Children.Add(stat.Row);
            _stats[i] = stat;
        }
        Children.Add(_text);
        Show(null, force: true);
    }

    public void Show(Item? item, bool force = false)
    {
        if (item == _item && !force)
            return;
        _item = item;
        _icon.Name = item?.Icon;
        _name.Text = item?.Name ?? "";
        _kind.Text = item == null ? "EMPTY" : $"{item.Rarity} {item.Kind}".ToUpperInvariant();
        _text.Text = item?.Text ?? "";
        _divider.Visible = item != null;
        if (item != null)
            _icon.Color = _kind.Color = Rarities.Fill(item.Rarity);
        else
            _kind.Color = t => t.InkMuted;
        for (int i = 0; i < MaxStats; ++i)
        {
            var (row, name, amount, change) = _stats[i];
            row.Visible = item != null && i < item.Stats.Length;
            if (!row.Visible)
                continue;
            var stat = item!.Stats[i];
            name.Text = stat.Name;
            amount.Set(stat.Amount);
            change.Text = stat.Change == 0 ? "–" : $"{stat.Change:+0;−0}";
            change.Color = stat.Change > 0 ? t => t.Heal : stat.Change < 0 ? t => t.Foe : t => t.InkMuted;
        }
        if (item != null)
            _icon.Play(Motion.Pop with { Duration = 0.2f, Scale = (0.9f, 1f), Opacity = null });
    }
}
