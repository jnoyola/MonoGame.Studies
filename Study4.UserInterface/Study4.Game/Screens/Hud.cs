using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study4.Game.Scene;
using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>
/// The heads-up display: the hero, the target, the compass, the map, the quest, the abilities and what was just
/// found, each held to its edge of the screen. The whole of it is declared here; bindings keep it up to date.
/// </summary>
public sealed class Hud : SafeZone
{
    private const int MaxFinds = 4;

    private readonly Column _finds;
    private readonly Queue<(string Icon, string Name)> _waiting = [];

    public Hud(Encounter game, GameControls controls, Options options, Arena arena, Texture2D portrait, MapPictures map, MapNotes notes, Chest chest)
    {
        Children.Add(HeroFrame(game, portrait));
        Children.Add(new Column
        {
            Anchor = Anchors.Top, Width = 620f, Gap = 14f, Align = Align.Center, Padding = new Edges(0f, 5f, 0f, 0f),
            Children =
            {
                new CompassBar(arena, game, notes).Bind(() => options.Compass, (compass, on) => compass.Visible = on),
                TargetFrame(game),
            },
        }
        // Where the screen has no room for it between the hero and the map, on a narrow one or at a large size,
        // it moves below them.
        .Bind(() => IsNarrow(Ui!), (middle, narrow) =>
        {
            middle.Offset = narrow ? new(0f, 180f) : Vector2.Zero;
            middle.Width = narrow ? 460f : 620f;
        }));
        Children.Add(new Column
        {
            Anchor = Anchors.TopRight, Gap = 26f, Align = Align.End, Padding = new Edges(0f, 8f, 0f, 0f),
            Children =
            {
                new Minimap(arena, game, options, map, notes).Bind(() => options.Minimap, (minimap, on) => minimap.Visible = on),
                QuestTracker(game).Bind(() => options.QuestTracker, (tracker, on) => tracker.Visible = on),
            },
        });
        Children.Add(AbilityBar(game, controls));
        Children.Add(_finds = new Column { Anchor = Anchors.BottomLeft, Gap = 10f });
        Children.Add(new Column
        {
            Anchor = Anchors.BottomRight, Gap = 10f, Align = Align.End,
            Children =
            {
                new KeyPrompt(controls.Store, controls.NextTarget, "Next target"),
                new KeyPrompt(controls.Store, controls.Inventory, "Inventory"),
                new KeyPrompt(controls.Store, controls.Equipment, "Equipment"),
                new KeyPrompt(controls.Store, controls.Map, "Map"),
                new KeyPrompt(controls.Store, controls.Pause, "Menu"),
            },
        });
        game.OnLoot += ShowFind;
        chest.OnTaken += item => ShowFind(item.Icon, item is { Count: > 1, Kind: not ItemKind.Money } ? $"{item.Title} ×{item.Count}" : item.Title);
    }

    internal static bool IsNarrow(Ui ui) => ui.Root.Box.Width < 1760f;

    private static Element HeroFrame(Encounter game, Texture2D portrait) => new Row
    {
        Anchor = Anchors.TopLeft, Gap = 18f,
        Children =
        {
            new Element
            {
                Width = 116f, Height = 116f,
                Children =
                {
                    new Element
                    {
                        Look = t => t.Badge, Width = 116f, Height = 116f, Padding = 5f,
                        Children = { new Image { Texture = portrait, Width = 106f, Height = 106f, Radius = 53f } },
                    },
                    new Element
                    {
                        Look = t => t.Badge, Anchor = Anchors.Bottom, Offset = new(0f, 10f), Padding = (12f, 0f), MinSize = new(40f, 30f),
                        Children =
                        {
                            new Label("", t => t.Small with { Face = "Bold" }) { Anchor = Anchors.Center }
                                .Bind(() => game.Hero.Level, (l, level) => l.Set(level)),
                        },
                    },
                },
            },
            new Column
            {
                Gap = 7f, Width = 400f,
                Children =
                {
                    new Label(game.Hero.Name, t => t.Heading with { Size = 30f, Shadow = Color.Black.Alpha(0.7f) }),
                    new Bar
                    {
                        Height = 28f,
                        Children =
                        {
                            new Label("", t => t.Overlay with { Size = 18f, Tabular = true }) { Anchor = Anchors.Center, Width = 300f, AlignText = 0.5f }
                                .Bind(() => game.Hero.Health, (l, health) => l.Set(health, "N0", after: $" / {game.Hero.MaxHealth:N0}")),
                        },
                    }.Bind(() => game.Hero.HealthPart, (bar, part) => bar.Value = part),
                    new Bar { Height = 16f, Width = Size.Percent(0.86f), Color = t => t.Mana }
                        .Bind(() => (int)game.Mana, (bar, mana) => bar.Value = mana / (float)Encounter.MaxMana),
                    AuraRow(game),
                },
            },
        },
    };

    private static Row AuraRow(Encounter game)
    {
        var row = new Row { Gap = 8f, Padding = new Edges(2f, 4f, 0f, 0f) };
        foreach (var aura in game.Auras)
        {
            row.Children.Add(new Row
            {
                Look = t => t.Slot with { Radius = t.Card.Radius.TopLeft * 0.7f, BorderWidth = 1.5f }, Padding = new Edges(6f, 4f, 10f, 4f), Gap = 6f,
                Children =
                {
                    new Icon(aura.Icon, 26f) { Color = aura.Harmful ? t => t.Harm : t => t.SceneAccent },
                    new Label("", t => t.Small with { Tabular = true }).Wide(34f)
                        .Bind(() => (int)MathF.Ceiling(aura.Remaining), (l, seconds) => l.Set(seconds, after: "s")),
                },
            });
        }
        return row;
    }

    private static Column TargetFrame(Encounter game) => new()
    {
        Width = Size.Grow(), Gap = 8f,
        Children =
        {
            new Row
            {
                Justify = Justify.Center, Gap = 12f,
                Children =
                {
                    new Icon("crossed-swords", 26f) { Color = t => t.Harm, Outline = 2f },
                    new Label("", t => t.Heading with { Size = 28f, Shadow = Color.Black.Alpha(0.7f) })
                        .Bind(() => game.TargetUnit.Name, (l, name) => l.Text = name),
                    new Label("", t => t.Overlay) { Color = t => t.SceneInkMuted }.Bind(() => game.TargetUnit.Level, (l, level) => l.Set(level, before: "Lv ")),
                },
            },
            new Bar
            {
                Height = 24f, Color = t => t.Foe,
                Children =
                {
                    new Label("", t => t.Overlay with { Size = 17f, Tabular = true }) { Anchor = Anchors.Center, Width = 200f, AlignText = 0.5f }
                        .Bind(() => game.TargetUnit.Health, (l, health) => l.Set(health, "N0")),
                },
            }
            .Bind(() => game.TargetUnit, (bar, unit) => bar.Jump(unit.HealthPart))
            .Bind(() => game.TargetUnit.HealthPart, (bar, part) => bar.Value = part),
        },
    };

    private static Element QuestTracker(Encounter game) => new Column
    {
        MinSize = new(340f, 0f), Look = t => t.Tray, Padding = (22f, 18f), Gap = 10f,
        Children =
        {
            new Label("QUEST", t => t.Caption) { Color = t => t.Accent },
            new Label("Clear the arena", t => t.Heading with { Size = 28f }),
            new Row
            {
                Gap = 10f,
                Children =
                {
                    new Icon("crossed-swords", 24f) { Color = t => t.InkMuted },
                    new Label("Opponents defeated", t => t.Small) { Width = Size.Grow() },
                    new Label("", t => t.Strong with { Size = 19f, Tabular = true })
                        .Bind(() => game.Defeated, (l, n) => l.Set(n, after: $" / {Encounter.DefeatGoal}")),
                },
            },
            new Bar { Height = 10f, Color = t => t.Accent }.Bind(() => game.Defeated, (bar, n) => bar.Value = n / (float)Encounter.DefeatGoal),
            new Row
            {
                Gap = 10f,
                Children =
                {
                    new Icon("coins", 24f) { Color = t => t.Accent },
                    new Label("Gold", t => t.Small) { Width = Size.Grow(), Color = t => t.InkMuted },
                    new Label("", t => t.Strong with { Size = 19f, Tabular = true }).Bind(() => game.Gold, (l, gold) => l.Set(gold, "N0")),
                },
            },
        },
    };

    private static Element AbilityBar(Encounter game, GameControls controls)
    {
        var bar = new Row { Anchor = Anchors.Bottom, Offset = new(0f, -18f), Look = t => t.Tray, Padding = (14f, 14f), Gap = 12f };
        for (int i = 0; i < game.Abilities.Length; ++i)
            bar.Children.Add(new AbilitySlot(game, game.Abilities[i], controls.Store, controls.Abilities[i]));
        return bar;
    }

    /// <summary>
    /// A line in the bottom left corner that slides in, stays a while and fades. When there are many, the rest
    /// wait their turn.
    /// </summary>
    private void ShowFind(string icon, string name)
    {
        if (_finds.Children.Count >= MaxFinds)
        {
            _waiting.Enqueue((icon, name));
            return;
        }
        var find = new Row
        {
            Look = t => t.Tray, Padding = new Edges(12f, 10f, 24f, 10f), Gap = 14f, MinSize = new(300f, 0f),
            Children =
            {
                new Element { Look = t => t.Slot, Padding = 7f, Children = { new Icon(icon, 34f) { Color = t => t.SceneAccent } } },
                new Column
                {
                    Children = { new Label("FOUND", t => t.Caption with { Size = 14f }) { Color = t => t.InkMuted }, new Label(name, t => t.Strong) },
                },
            },
        };
        _finds.Children.Add(find);
        find.Play(Motion.SlideIn, then: () => find.Play(Motion.FadeOut, delay: 3.5f, then: () =>
        {
            _finds.Children.Remove(find);
            if (_waiting.TryDequeue(out var next))
                ShowFind(next.Icon, next.Name);
        }));
    }
}
