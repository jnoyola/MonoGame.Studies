using Microsoft.Xna.Framework;
using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>
/// A thing's name, kind, numbers and story, which scroll if they need to; what is added goes below them.
/// </summary>
public sealed class ItemDetails : Column
{
    private readonly Label _name = new("", t => t.Heading) { Width = Size.Grow(), Wrap = true };
    private readonly Label _kind = new("", t => t.Caption);
    private readonly Icon _icon = new(null, 104f) { Anchor = Anchors.Center };
    private readonly Label _text = new("") { Wrap = true, Color = t => t.InkMuted };
    private readonly Element _divider = new() { Look = t => t.Divider, Height = 1f };
    private readonly Label _against = new("", t => t.Small) { Width = Size.Grow(), Wrap = true, Color = t => t.InkMuted };
    private readonly StatLines _stats = new();
    private Item? _item, _with;
    private bool _shown;

    public ItemDetails()
    {
        (Look, Width, Padding, Gap) = (t => t.Card, 350f, 26f, 12f);
        var picture = new Element { Height = 132f, Children = { _icon } };
        // With little room, the numbers matter more.
        this.Bind(() => Box.Height > 0f && Box.Height < 370f * Ui!.TextScale, (_, small) => picture.Visible = !small);
        Children.Add(new ScrollView
        {
            Padding = new Edges(0f, 0f, 12f, 0f),
            Content = { Gap = 12f, Children = { picture, new Column { Gap = 4f, Children = { _kind, _name } }, _divider, _stats, _against, _text } },
        });
    }

    public static string KindOf(Item item) => item.Kind == ItemKind.Money ? "Money" : $"{item.Rarity} {item.Kind.ToString().ToLowerInvariant()}";

    /// <summary>Shows a thing, and how its numbers differ from another's if that is given.</summary>
    /// <param name="empty">What to say when there is no thing.</param>
    /// <param name="sayWith">Names what it is compared with.</param>
    public void Show(Item? item, Item? with = null, string empty = "Empty", bool sayWith = true)
    {
        if (_shown && ReferenceEquals(item, _item) && ReferenceEquals(with, _with))
            return;
        var changed = !ReferenceEquals(item, _item);
        (_item, _with, _shown) = (item, with, true);
        _icon.Name = item?.Icon;
        _name.Text = item?.Name ?? "";
        _kind.Text = (item == null ? empty : KindOf(item)).ToUpperInvariant();
        _text.Text = item?.Text ?? "";
        _divider.Visible = item != null;
        if (item != null)
            _icon.Color = _kind.Color = Rarities.OnPanel(item.Rarity);
        else
            _kind.Color = t => t.InkMuted;
        var compares = item?.Slot != null && !ReferenceEquals(item, with);
        _stats.Show(item == null ? [] : Bag.Compare(item, compares ? with : item), compares);
        _against.Visible = compares && sayWith;
        _against.Text = with == null ? "You wear nothing there now." : $"Against your {with.Name}.";
        if (changed && item != null)
            _icon.Play(Motion.Pop with { Duration = 0.2f, Scale = (0.9f, 1f), Opacity = null });
    }
}

/// <summary>A thing's icon in a slot of its rarity's colour, for a line of a list.</summary>
public sealed class ItemIcon : Element
{
    private readonly Icon _icon = new(null, 42f) { Anchor = Anchors.Center };
    private readonly Label _count = new("", t => t.Overlay with { Size = 17f }) { Anchor = Anchors.BottomRight, Offset = new(-5f, 0f), Visible = false };

    public ItemIcon()
    {
        Resize(62f);
        Children.Add(_icon);
        Children.Add(_count);
    }

    public void Resize(float side)
    {
        (Width, Height) = (side, side);
        (_icon.Width, _icon.Height) = (side * 0.68f, side * 0.68f);
    }

    public void Show(Item? item)
    {
        _icon.Name = item?.Icon;
        Look = item == null ? t => t.Slot : Rarities.Slot(item.Rarity);
        _count.Visible = item is { Count: > 1, Kind: not ItemKind.Money };
        if (item == null)
            return;
        _icon.Color = Rarities.Fill(item.Rarity);
        _count.Set(item.Count);
    }
}

/// <summary>How much a number goes up or down: a chevron and by how much, or a dash.</summary>
public sealed class ChangeMark : Row
{
    private readonly Icon _way;
    private readonly Label _by;

    public ChangeMark(Func<Theme, TextStyle> type, float chevron)
    {
        Gap = chevron * 0.3f;
        Children.Add(_way = new Icon("chevron", chevron));
        Children.Add(_by = new Label("", type));
        _way.Bind(() => Ui!.TextScale, (way, scale) => way.Width = way.Height = chevron * scale);
    }

    public void Show(int change)
    {
        _way.Visible = change != 0;
        _way.Turn = change < 0 ? MathF.PI : 0f;
        _by.Text = change == 0 ? "–" : $"{Math.Abs(change)}";
        _way.Color = _by.Color = change > 0 ? t => t.Better : change < 0 ? t => t.Worse : t => t.InkMuted;
    }
}

/// <summary>Numbers, one to a line, and how much better or worse each is.</summary>
public sealed class StatLines : Column
{
    /// <summary>For little room: only the numbers that change say so, instead of a column for the changes.</summary>
    public bool Tight { get; set; }

    public StatLines() => Gap = 8f;

    public void Show(List<StatLine> lines, bool compares)
    {
        Visible = lines.Count > 0;
        while (Children.Count < lines.Count)
            Children.Add(new Line());
        for (int i = 0; i < Children.Count; ++i)
        {
            Children[i].Visible = i < lines.Count;
            if (i < lines.Count)
                ((Line)Children[i]).Show(lines[i], compares, Tight);
        }
    }

    private sealed class Line : Row
    {
        private readonly Label _name = new("") { Width = Size.Grow(), Color = t => t.InkMuted };
        private readonly Label _amount = new("", t => t.Strong);
        private readonly ChangeMark _change = new(t => t.Strong, 17f) { Justify = Justify.End };
        private bool _tight;

        public Line()
        {
            Gap = 10f;
            Children.Add(_name);
            Children.Add(_amount);
            Children.Add(_change);
            this.Bind(() => (_tight, Ui!.TextScale), (line, now) => line._change.Width = now._tight ? Size.Fit : 68f * now.TextScale);
        }

        public void Show(StatLine line, bool compares, bool tight)
        {
            _name.Text = line.Name;
            _amount.Set(line.Amount, "N0");
            _change.Visible = compares && !(tight && line.Change == 0);
            _tight = tight;
            _change.Show(line.Change);
        }
    }
}
