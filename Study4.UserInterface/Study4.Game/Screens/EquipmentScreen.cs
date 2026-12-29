using Microsoft.Xna.Framework;
using Study4.Game.Scene;
using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>
/// What the hero wears, laid out round the hero (a paper doll, as in World of Warcraft and Diablo), with what
/// is in the bag for the chosen slot, and what the hero's numbers are and would be with whatever is
/// highlighted. Gear goes on by pressing it or by dropping it on the figure, and comes off by the button or by
/// dragging it away.
/// </summary>
public sealed class EquipmentScreen : BookScreen
{
    private readonly Bag _bag;
    private readonly DollView _doll;
    private readonly Label _slotName = new("", t => t.Caption) { Color = t => t.InkMuted };
    private readonly Label _wornName = new("", t => t.Heading) { Width = Size.Grow(), Wrap = true };
    private readonly Label _wornStats = new("", t => t.Small) { Width = Size.Grow(), Wrap = true, Color = t => t.InkMuted };
    private readonly Label _fits = new("", t => t.Caption) { Color = t => t.InkMuted };
    private readonly Column _list = new() { Gap = 6f };
    private readonly Button _takeOff;
    private readonly StatLines _totals = new();
    private readonly Icon _held = new(null, 64f) { Visible = false, Outline = 2f };
    private GearSlot _chosen = GearSlot.MainHand;
    private object? _previewed = new();      // what the totals show now; at first nothing that could be highlighted

    public EquipmentScreen(GameMenus menus, PaperDoll doll) : base(menus, BookPage.Equipment, showsHero: false)
    {
        _bag = menus.Bag;
        _doll = new DollView(this, doll);
        _takeOff = menus.WithKey(new Button("Take off", TakeOff, "knapsack") { Shortcut = Controls.TakeOff });
        // One column to scroll, so that at any size of text the whole of it can be reached.
        var middle = new ScrollView
        {
            Content =
            {
                Gap = 12f,
                Children =
                {
                    new Column { Look = t => t.Card, Padding = (22f, 16f), Gap = 4f, Children = { _slotName, _wornName, _wornStats } },
                    _takeOff, new Element { Height = 2f }, _fits, _list,
                },
            },
        };
        var totals = new Column
        {
            Look = t => t.Card, Padding = new Edges(24f, 24f, 12f, 24f), Gap = 14f,
            Children =
            {
                new Label(menus.Game.Hero.Name, t => t.Heading), new Label("With your gear", t => t.Small) { Color = t => t.InkMuted },
                new Element { Look = t => t.Divider, Height = 1f }, new ScrollView { Content = { Children = { _totals } } },
            },
        };
        this.Bind(() => Ui!.Root.Box.Width < 1650f, (_, narrow) =>
            (_doll.Width, totals.Width, _totals.Tight) = narrow ? (450f, 360f, true) : (600f, 340f, false));
        Build(new Row
        {
            Height = Size.Grow(), Align = Align.Stretch, Gap = 28f,
            Children = { _doll, middle, totals },
        });
        Children.Add(_held);
        FirstFocus = _doll[_chosen];
        this.Bind(() => _bag.Version, (_, _) => Refresh());
    }

    private void Choose(GearSlot slot)
    {
        if (slot == _chosen)
            return;
        _chosen = slot;
        Refresh();
    }

    private void Refresh()
    {
        var worn = _bag.Worn[(int)_chosen];
        var input = Ui!.Input;
        var lostFocus = Highlighted != null;
        foreach (var slot in _doll.Slots)
        {
            slot.Show(_bag.Worn[(int)slot.Slot]);
            slot.Selected = slot.Slot == _chosen;
        }
        _slotName.Text = DollView.NameOf(_chosen);
        _wornName.Text = worn?.Name ?? "Nothing";
        _wornName.Color = worn == null ? t => t.InkMuted : Rarities.OnPanel(worn.Rarity);
        _wornStats.Text = worn == null ? "Empty" : string.Join(", ", worn.Stats.Select(stat => $"{stat.Name} {stat.Amount}"));
        _list.Children.Clear();
        for (int i = 0; i < Bag.Size; ++i)
        {
            if (_bag.Places[i] is { } item && item.Fits(_chosen))
                _list.Children.Add(new Fit(this, i, item, Bag.Compare(item, worn)));
        }
        _fits.Text = _list.Children.Count > 0 ? "IN YOUR BAG" : "NOTHING IN YOUR BAG FITS HERE";
        _takeOff.Enabled = _bag.CanTakeOff(_chosen);
        if (lostFocus && !input.HasPointer)
            input.Focus(_doll[_chosen]);
        _previewed = new();
    }

    /// <summary>Puts on something from the list, in the chosen slot or in another that it fits.</summary>
    private void Equip(int place, GearSlot? slot = null)
    {
        if (slot is { } other && _bag.Places[place]!.Fits(other))
            Choose(other);
        _bag.Equip(place, _chosen);
        _doll[_chosen].Land();
    }

    /// <summary>What the highlight is on in the list, or on whose button.</summary>
    private Fit? Highlighted => Ui!.Input.Focused as Fit ?? Ui.Input.Focused?.Parent as Fit;

    /// <summary>What is highlighted beside what is worn in its place.</summary>
    private void Compare(Fit fit) =>
        Ui!.Screens.Open(new CompareScreen(Menus, fit.Item, _bag.Worn[(int)_chosen], () => Equip(fit.Place)));

    public override bool OnShortcuts(ulong pressed)
    {
        if ((pressed >> Controls.Compare & 1) == 0 || Highlighted is not { } fit)
            return base.OnShortcuts(pressed);
        fit.ShowCompare();
        Compare(fit);
        return true;
    }

    private void TakeOff() => _bag.TakeOff(_chosen);

    /// <summary>Shows what is being dragged by the pointer, or nothing.</summary>
    private void Hold(Item? item)
    {
        _held.Visible = item != null;
        if (item == null)
            return;
        _held.Name = item.Icon;
        _held.Color = Rarities.Fill(item.Rarity);
        _held.Play(Motion.Pop with { Translate = null });
    }

    /// <summary>Moves the highlight from the figure to what could go on it.</summary>
    private bool GoToList()
    {
        if (_list.Children.Count == 0)
            return false;
        Ui!.Input.FocusFirst(_list);
        Ui.Input.Focused?.Reveal();
        return true;
    }

    public override void OnUpdated()
    {
        if (Ui == null)
            return;
        _held.Translate = Ui.Input.Pointer / Ui.PixelsPerUnit + new Vector2(-32f);
        var focused = Ui.Input.Focused;
        // With keys or a gamepad, moving over the figure chooses a slot, as pressing does with a pointer.
        if (focused is DollSlot slot && !Ui.Input.HasPointer)
            Choose(slot.Slot);
        object? previewed = Highlighted ?? (focused == _takeOff && _takeOff.Enabled ? focused : null);
        if (previewed == _previewed)
            return;
        (_previewed as Fit)?.Highlight(false);
        (previewed as Fit)?.Highlight(true);
        _previewed = previewed;
        ShowTotals(previewed);
    }

    /// <summary>The hero's numbers, as they are or as they would be with what is highlighted.</summary>
    private void ShowTotals(object? previewed)
    {
        var changes = previewed == null ? [] : Bag.Compare((previewed as Fit)?.Item, _bag.Worn[(int)_chosen]);
        _totals.Show([.. Bag.Bare.Select(stat =>
        {
            var change = changes.Find(line => line.Name == stat.Name).Change;
            return new StatLine(stat.Name, _bag.Total(stat.Name) + change, change);
        })], compares: previewed != null);
    }

    /// <summary>
    /// The hero, whom dragging turns, between two columns of slots: armour from the head down, and
    /// what is held, over the jewellery with a gap between.
    /// </summary>
    private sealed class DollView : Element
    {
        private const int Rows = 6;
        private const float Largest = 100f, Name = 24f;

        // By GearSlot: its name, its column and row, and its shape when empty.
        private static readonly (string Name, int Column, int Row, string Icon)[] Places =
        [
            ("Head", 0, 0, "helmet"), ("Shoulders", 0, 1, "pauldrons"), ("Chest", 0, 2, "breastplate"),
            ("Hands", 0, 3, "gauntlet"), ("Legs", 0, 4, "greaves"), ("Feet", 0, 5, "boots"),
            ("Main hand", 1, 0, "broadsword"), ("Off hand", 1, 1, "shield"),
            ("Neck", 1, 3, "gem-pendant"), ("Ring", 1, 4, "ring"), ("Ring", 1, 5, "ring"),
        ];

        private readonly PaperDoll _doll;
        private float _grabbed, _side = Largest;

        public DollSlot[] Slots { get; }
        public DollSlot this[GearSlot slot] => Slots[(int)slot];
        public static string NameOf(GearSlot slot) => Places[(int)slot].Name.ToUpperInvariant();

        public DollView(EquipmentScreen screen, PaperDoll doll)
        {
            _doll = doll;
            doll.Turn = 0f;
            (Width, Height, Padding) = (600f, Size.Grow(), (6f, 0f));
            // Dragging the figure turns it, and what is dropped on it finds its own slot.
            (Focusable, PointerOnly, CanDrag) = (true, true, true);
            Slots = [.. Places.Select((place, slot) => new DollSlot(screen, (GearSlot)slot, place.Icon) { Anchor = new(place.Column, 0f) })];
            foreach (var slot in Slots)
                Children.Add(slot);
            this.Bind(() => (Box.Height, Ui!.TextScale), (view, room) => view.Arrange(room.Height, room.TextScale));
        }

        /// <summary>
        /// Makes the slots as large as the height lets them be, without their names if those leave too little.
        /// </summary>
        private void Arrange(float height, float textScale)
        {
            if (height <= 0f)
                return;
            var row = (height - 6f) / Rows;
            var named = row - Name * textScale >= 62f;
            var top = named ? Name * textScale : 8f;
            _side = MathF.Min(row - top, Largest);
            for (int i = 0; i < Slots.Length; ++i)
            {
                Slots[i].Offset = new(0f, Places[i].Row * row + top);
                Slots[i].Resize(_side, named);
            }
            InvalidatePaint();
        }

        /// <summary>
        /// The next slot in a column, or the one most level across the figure, which the distances on screen
        /// would sometimes put behind a tab.
        /// </summary>
        public GearSlot? Neighbour(GearSlot from, Point direction)
        {
            var (_, column, row, _) = Places[(int)from];
            if (direction.X == 0)
            {
                var next = (int)from + direction.Y;
                return next >= 0 && next < Places.Length && Places[next].Column == column ? (GearSlot)next : null;
            }
            if (direction.X > 0 == (column == 1))
                return null;
            var across = Enum.GetValues<GearSlot>().Where(slot => Places[(int)slot].Column != column);
            return across.MinBy(slot => Math.Abs(Places[(int)slot].Row - row));
        }

        protected internal override void OnPointerDown(Vector2 at) => _grabbed = at.X;

        protected internal override void OnPointerDrag(Vector2 at)
        {
            _doll.Turn += (at.X - _grabbed) * 0.012f;
            _grabbed = at.X;
        }

        protected override void OnPaint(UiBatch batch, RectF rect)
        {
            var theme = Ui!.Theme;
            var height = rect.Height - 10f;
            var figure = new RectF(rect.Centre.X - height * PaperDoll.Aspect * 0.5f, rect.Y, height * PaperDoll.Aspect, height);

            // A study's circle and square behind the figure.
            var line = new BoxPaint { Border = theme.InkMuted.Alpha(0.35f), BorderWidth = 1.5f };
            var side = MathF.Min(height * 0.8f, rect.Width - _side * 2f - 60f);
            batch.Box(new RectF(rect.Centre.X - side * 0.5f, figure.Bottom - side * 1.12f, side, side * 1.12f), in line);
            var circle = line with { Radius = Corners.Round, Fill = theme.InkMuted.Alpha(0.09f) };
            batch.Box(new RectF(rect.Centre.X - side * 0.56f, figure.Centre.Y - side * 0.62f, side * 1.12f, side * 1.12f), in circle);
            var ground = new BoxPaint { Radius = Corners.Round, Shadow = new Shadow(Color.Black.Alpha(0.45f), 16f) };
            batch.Box(new RectF(rect.Centre.X - height * 0.13f, figure.Bottom - height * 0.045f, height * 0.26f, 10f), in ground);

            batch.Image(_doll.Picture, figure);
        }
    }

    /// <summary>One slot by the figure: what is in it, or the shape of what could be.</summary>
    private sealed class DollSlot : Element
    {
        private readonly EquipmentScreen _screen;
        private readonly string _shape;
        private readonly Icon _icon = new(null, 60f) { Anchor = Anchors.Center };
        private readonly Label _name;
        private Item? _item;

        public GearSlot Slot { get; }

        public DollSlot(EquipmentScreen screen, GearSlot slot, string shape)
        {
            (_screen, Slot, _shape, Focusable) = (screen, slot, shape, true);
            Children.Add(_icon);
            Children.Add(_name = new Label(DollView.NameOf(slot), t => t.Caption with { Size = 13f }) { Anchor = Anchors.Top, Color = t => t.InkMuted });
        }

        public void Resize(float side, bool named)
        {
            (Width, Height, _name.Visible) = (side, side, named);
            _name.Offset = new(0f, -21f * Ui!.TextScale);
            (_icon.Width, _icon.Height) = (side * 0.68f, side * 0.68f);
        }

        public void Show(Item? item)
        {
            (_item, CanDrag) = (item, item != null);
            _icon.Name = item?.Icon ?? _shape;
            _icon.Opacity = item == null ? 0.28f : 1f;
            _icon.Color = item == null ? null : Rarities.Fill(item.Rarity);
            Look = item == null ? t => t.Slot : Rarities.Slot(item.Rarity);
        }

        public void Land() => _icon.Play(Motion.Punch);

        protected override void OnClicked()
        {
            _screen.Choose(Slot);
            if (!Ui!.Input.HasPointer)
                _screen.GoToList();
        }

        protected internal override void OnDragStart()
        {
            _screen.Choose(Slot);
            _screen.Hold(_item);
            _icon.Opacity = 0.25f;
        }

        protected internal override void OnDragEnd(Element? over)
        {
            _screen.Hold(null);
            _icon.Opacity = 1f;
            // Off the figure is off the hero.
            if (over is not (DollSlot or DollView) && Ui is { } ui && !_screen._doll.ScreenRect.Contains(ui.Input.Pointer))
                _screen.TakeOff();
        }

        protected internal override bool OnNavigate(Point direction)
        {
            if (_screen._doll.Neighbour(Slot, direction) is { } next)
                Ui!.Input.Focus(_screen._doll[next]);
            else if (direction.X > 0)
                _screen.GoToList();
            else
                return direction.X < 0;     // up and down lead out of the figure, to the tabs
            return true;
        }
    }

    /// <summary>
    /// Something in the bag that goes in the chosen slot. Pressing it, or dropping it on the figure, puts it
    /// on.
    /// </summary>
    private sealed class Fit : Row
    {
        private readonly EquipmentScreen _screen;
        private readonly Element _compare;

        public int Place { get; }
        public Item Item { get; }

        public Fit(EquipmentScreen screen, int place, Item item, List<StatLine> changes)
        {
            (_screen, Item, Place, CanDrag) = (screen, item, place, true);
            (Look, Padding, Gap, Focusable, OnClick) = (t => t.Item, (12f, 10f), 14f, true, () => screen.Equip(place));
            var icon = new ItemIcon();
            icon.Show(item);
            Children.Add(icon);
            // Each change stays in one piece when the line is full.
            var differences = new Element { Flow = Flow.Wrap, Width = Size.Grow(), Gap = 16f };
            foreach (var line in changes)
            {
                if (line.Change == 0)
                    continue;
                var mark = new ChangeMark(t => t.Small, 13f);
                mark.Show(line.Change);
                differences.Children.Add(new Row { Gap = 6f, Children = { new Label(line.Name, t => t.Small) { Color = t => t.InkMuted }, mark } });
            }
            Children.Add(new Column
            {
                Width = Size.Grow(), Gap = 2f,
                Children =
                {
                    new Label(item.Name, t => t.Strong) { Width = Size.Grow(), Wrap = true, Color = Rarities.OnPanel(item.Rarity) },
                    differences,
                },
            });
            // For the highlighted one only. Keys and gamepads press it by its shortcut, so the highlight stays
            // on the row.
            var name = new Label("Compare", t => t.Strong);
            Children.Add(_compare = new Row
            {
                Look = t => t.Button, Padding = (14f, 7f), Gap = 12f, Focusable = true, PointerOnly = true, Opacity = 0f, OnClick = () => screen.Compare(this),
                Children = { name, new KeyPrompt(screen.Controls.Store, screen.Controls.Compare) },
            });
            this.Bind(() => screen._totals.Tight, (row, tight) =>
            {
                name.Visible = !tight;
                (row.Gap, _compare.Padding) = tight ? (8f, (6f, 5f)) : (14f, (14f, 7f));
                icon.Resize(tight ? 46f : 62f);
            });
        }

        public void ShowCompare() => _compare.ShowPress();

        public void Highlight(bool on)
        {
            _compare.Opacity = on ? 1f : 0f;
            Selected = on;
        }

        protected internal override void OnDragStart() => _screen.Hold(Item);

        protected internal override void OnDragEnd(Element? over)
        {
            _screen.Hold(null);
            if (over is DollView or DollSlot)
                _screen.Equip(Place, (over as DollSlot)?.Slot);
        }

        /// <summary>Back to the slot it is for, not to whichever is level with it.</summary>
        protected internal override bool OnNavigate(Point direction)
        {
            if (direction.X >= 0)
                return false;
            Ui!.Input.Focus(_screen._doll[_screen._chosen]);
            return true;
        }
    }
}
