using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>Asks how many of a stack go to the place chosen for them, and shows both stacks as they would be.</summary>
public sealed class SplitScreen : Screen
{
    private readonly Element _box;
    private readonly Item _item;
    private int _take;

    /// <param name="there">More of the same that they join, if any.</param>
    public SplitScreen(Item item, Item? there, Action<int> onSplit)
    {
        IsDialog = true;
        (_item, _take) = (item, item.Count / 2);
        void Split()
        {
            Close();
            onSplit(_take);
        }
        var slider = new SliderSetting("Move", () => _take, take => _take = (int)take, 1f, item.Count - 1, 1f, "N0");
        // Pressed with a button it confirms; with a pointer it is only being dragged.
        slider.OnClick = () => { if (!Ui!.Input.HasPointer) Split(); };
        FirstFocus = slider;
        Children.Add(_box = new Column
        {
            Anchor = Anchors.Center, Width = 640f, Look = t => t.Panel, Padding = 38f, Gap = 20f,
            Children =
            {
                new Label($"Split {item.Name}", t => t.Heading),
                new Label("How many do you want to move there?") { Color = t => t.InkMuted },
                new Row
                {
                    Gap = 26f, Justify = Justify.Center, Padding = (0f, 6f),
                    Children =
                    {
                        Stack("STAYS", () => item.Count - _take),
                        new Icon("arrow", 34f) { Color = t => t.InkMuted, Turn = MathF.PI / 2f },
                        Stack(there == null ? "NEW STACK" : "JOINED", () => _take + (there?.Count ?? 0)),
                    },
                },
                slider,
                new Row
                {
                    Gap = 14f, Padding = new Edges(0f, 8f, 0f, 0f),
                    Children =
                    {
                        new Button("Cancel", Close) { Width = Size.Grow(), Justify = Justify.Center },
                        new Button("Split", Split) { Width = Size.Grow(), Justify = Justify.Center, Look = t => t.Primary },
                    },
                },
            },
        });
    }

    private Column Stack(string name, Func<int> count) => new()
    {
        Gap = 10f, Align = Align.Center, Width = 130f,
        Children =
        {
            new Element
            {
                Look = Rarities.Slot(_item.Rarity), Width = 100f, Height = 100f,
                Children =
                {
                    new Icon(_item.Icon, 62f) { Anchor = Anchors.Center, Color = Rarities.Fill(_item.Rarity) },
                    new Label("", t => t.Overlay with { Size = 24f }) { Anchor = Anchors.BottomRight, Offset = new(-10f, -3f) }.Bind(count, (l, n) => l.Set(n)),
                },
            },
            new Label(name, t => t.Caption) { Color = t => t.InkMuted },
        },
    };

    public override void OnOpened()
    {
        base.OnOpened();
        _box.Play(Motion.Pop);
    }
}
