using Microsoft.Xna.Framework;
using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>
/// The hero's bag beside the hero: a grid to look through and rearrange, and what the highlighted thing
/// is, with what can be done to it. A thing moves by dragging it, or with keys or a gamepad by choosing it and
/// then its new place; a click only selects it, so the pointer can travel to the buttons. Splitting a stack goes
/// the same way, from the split button: drag from it or press it, and put the part somewhere.
/// </summary>
public sealed class InventoryScreen : BookScreen
{
    private readonly Bag _bag;
    private readonly BagSlot[] _slots = new BagSlot[Bag.Size];
    private readonly ItemDetails _details;
    private readonly Button _equip, _compare, _split, _drop;
    private readonly Icon _held = new(null, 64f)
    {
        Visible = false, Outline = 2f,
        Children = { new Label("?", t => t.Overlay with { Size = 30f }) { Anchor = Anchors.BottomRight, Offset = new(8f, 8f) } },
    };
    private readonly Element _hint;
    private int _carried = -1;
    private bool _splitting;        // part of the carried stack, not all of it
    private int _selected, _shown = -1;

    public InventoryScreen(GameMenus menus) : base(menus, BookPage.Inventory, showsHero: true)
    {
        _bag = menus.Bag;
        _equip = menus.WithKey(new Button("Equip", Equip, "breastplate") { Shortcut = Controls.Equip, Look = t => t.Primary });
        _compare = menus.WithKey(new Button("Compare", Compare, "eyeball") { Shortcut = Controls.Compare });
        _split = menus.WithKey(new SplitButton(this) { Shortcut = Controls.Split });
        _drop = menus.WithKey(new Button("Drop", Drop, "trash-can") { Shortcut = Controls.Drop });
        _details = new ItemDetails { Children = { _equip, _compare, _split, _drop } };
        var grid = new Element { Flow = Flow.Grid, Columns = 7, Gap = 10f };
        for (int i = 0; i < _slots.Length; ++i)
            grid.Children.Add(_slots[i] = new BagSlot(this, i));
        Build(
            new Row
            {
                Height = Size.Grow(), Align = Align.Stretch, Gap = 28f,
                Children = { new ScrollView { Content = { Children = { grid }, Padding = 8f } }, _details },
            },
            new Icon("coins", 28f) { Color = t => t.Accent },
            new Label("", t => t.Strong with { Tabular = true }).Bind(() => menus.Game.Gold, (l, gold) => l.Set(gold, "N0")),
            new Button("Sort", _bag.Sort, "book-cover"));
        Children.Add(new SafeZone
        {
            Children =
            {
                (_hint = new Column
                {
                    Anchor = Anchors.BottomLeft, Look = t => t.Tray, Padding = (24f, 16f), Gap = 4f, Visible = false,
                    Children =
                    {
                        new Label("Splitting a stack", t => t.Strong),
                        new Label("Put the part in an empty place,", t => t.Small), new Label("or with more of the same.", t => t.Small),
                    },
                }),
            },
        });
        Children.Add(_held);
        FirstFocus = _slots[0];
        this.Bind(() => _bag.Version, (_, _) => Refresh());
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
        {
            _slots[i].Show(_bag.Places[i], carried: i == _carried);
            _slots[i].Selected = i == _selected;
        }
        ShowDetails(_shown);
    }

    /// <summary>Marks a place, whose thing the buttons act on once the pointer leaves the grid.</summary>
    private void Select(int place)
    {
        _slots[_selected].Selected = false;
        _selected = place;
        _slots[place].Selected = true;
    }

    private void ShowDetails(int place)
    {
        _shown = place;
        if (place < 0)
            return;
        var item = _bag.Places[place];
        _details.Show(item, item == null ? null : _bag.WornFor(item));
        _equip.Visible = _compare.Visible = item?.Slot != null;
        _split.Visible = item is { Slot: null };
        _drop.Visible = item != null;
        _split.Enabled = _bag.CanSplit(place);
        _split.Selected = _splitting;
        _equip.Enabled = _compare.Enabled = _drop.Enabled = !_splitting;
    }

    private void Equip()
    {
        var place = _shown;
        Carry(-1);
        _bag.Equip(place);
        Select(place);
        _slots[place].Land();
    }

    private void Compare()
    {
        var place = _shown;
        Carry(-1);
        if (_bag.Places[place] is { Slot: not null } item)
            Ui!.Screens.Open(new CompareScreen(Menus, item, _bag.WornFor(item), () => { _bag.Equip(place); _slots[place].Land(); }));
    }

    /// <summary>Leaves what is shown behind; asks first if it is precious.</summary>
    private void Drop()
    {
        var place = _carried >= 0 ? _carried : _shown;
        if (_bag.Places[place] is not { } item)
            return;
        Carry(-1);
        if (item.Rarity < Rarity.Epic)
        {
            _bag.Discard(place);
            return;
        }
        var warning = $"It is {item.Rarity.ToString().ToLowerInvariant()}, and it won't be here when you come back.";
        Ui!.Screens.Open(new ConfirmScreen($"Drop {item.Name}?", warning, "Drop", () => _bag.Discard(place), no: "Keep it"));
            }

    /// <summary>Picks up part of the stack shown; how much is asked once it has a place. Again puts it back.</summary>
    private void Split()
    {
        if (_splitting)
        {
            Carry(-1);
            return;
        }
        var place = _shown;
        if (!_bag.CanSplit(place))
            return;
        Carry(place, part: true);
        // From the button back to the grid, to go on from the stack.
        if (!Ui!.Input.HasPointer)
            Ui.Input.Focus(_slots[place]);
    }

    /// <summary>Picks a place's thing up, all or part of it, or puts it down (-1).</summary>
    private void Carry(int place, bool part = false)
    {
        (_carried, _splitting) = (place, part);
        _held.Visible = place >= 0;
        _held.Children[0].Visible = _hint.Visible = part;
        if (place >= 0)
        {
            _held.Name = _bag.Places[place]!.Icon;
            _held.Color = Rarities.Fill(_bag.Places[place]!.Rarity);
            _held.Play(Motion.Pop with { Translate = null });
        }
        Refresh();
        OnUpdated();
    }

    /// <summary>A place was chosen: select or take what is there, or put down what is held.</summary>
    private void Choose(int place)
    {
        if (_carried < 0)
        {
            Select(place);
            if (_bag.Places[place] != null && !Ui!.Input.HasPointer)
                Carry(place);
            return;
        }
        if (_splitting)
        {
            PutPart(place);
            return;
        }
        _bag.Move(_carried, place);
        Select(place);
        _slots[place].Land();
        Carry(-1);
    }

    private void PutPart(int place)
    {
        var from = _carried;
        if (place == from)
            Carry(-1);
        else if (!_bag.CanSplit(from, place))
            _slots[place].Land();       // something else is there: still in hand
        else
        {
            Carry(-1);
            Ui!.Screens.Open(new SplitScreen(_bag.Places[from]!, _bag.Places[place], take =>
            {
                _bag.Split(from, place, take);
                Select(place);
                _slots[place].Land();
            }));
        }
    }

    /// <summary>
    /// Shows what is highlighted, or else what is selected, and keeps the held thing by the pointer or over the
    /// highlighted place.
    /// </summary>
    public override void OnUpdated()
    {
        if (Ui == null)
            return;
        var highlighted = Ui.Input.Focused as BagSlot;
        // Without a pointer there is no travelling over other places to the buttons: the highlight selects.
        if (highlighted != null && !Ui.Input.HasPointer && highlighted.Place != _selected)
            Select(highlighted.Place);
        var place = _splitting ? _carried : highlighted?.Place ?? _selected;
        if (place != _shown)
            ShowDetails(place);
        if (_carried < 0)
            return;
        var at = Ui.Input.HasPointer ? Ui.Input.Pointer / Ui.PixelsPerUnit + new Vector2(-32f)
            : Ui.Input.Focused is { } focused ? focused.ScreenRect.Centre / Ui.PixelsPerUnit + new Vector2(-32f, -58f)
            : _held.Translate;
        _held.Translate = at;
    }

    /// <summary>Splits by a press, or by dragging from it to where the part should go.</summary>
    private sealed class SplitButton : Button
    {
        private readonly InventoryScreen _screen;

        public SplitButton(InventoryScreen screen) : base("Split", screen.Split, "scroll-unfurled") => (_screen, CanDrag) = (screen, true);

        protected internal override void OnDragStart()
        {
            if (!_screen._splitting)
                _screen.Split();
        }

        protected internal override void OnDragEnd(Element? over)
        {
            if (over is BagSlot slot)
                _screen.Choose(slot.Place);
            else if (over != this)      // a press that slipped a little is still a press
                _screen.Carry(-1);
        }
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

        protected internal override void OnDragStart()
        {
            if (_screen._carried < 0)       // or else it is a press that slipped, with something in hand
                _screen.Carry(Place);
        }

        protected internal override void OnDragEnd(Element? over)
        {
            if (over is BagSlot slot)
                _screen.Choose(slot.Place);
            else
                _screen.Carry(-1);
        }
    }
}
