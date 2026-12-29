using Microsoft.Xna.Framework;
using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>What a crowd's frames do each frame, to single out what each costs.</summary>
public enum CrowdMotion : byte
{
    /// <summary>Health changes, and every frame drifts: nameplates in a battle.</summary>
    Moving,
    /// <summary>Health changes, each frame's about once a second: raid frames in a grid.</summary>
    Changing,
    /// <summary>Nothing changes: a menu left open.</summary>
    Still,
}

/// <summary>
/// The testbed for performance: up to 1000 unit frames, each ten elements with a portrait, a name, a
/// level, a health bar, a number and two auras, bound to a unit of its own. R changes how many, and N
/// what they do; no part of the game.
/// </summary>
public sealed class Crowd : Element
{
    public static readonly int[] Sizes = [0, 100, 250, 500, 1000];
    private const int MaxHealth = 9999;
    private static readonly Vector2 Cell = new(218f, 92f);
    private static readonly string[] Names = ["Aldous", "Brannoch", "Cerise", "Dagny", "Eskil", "Fenna", "Garrick", "Hesper", "Ivo", "Jorun"];
    private static readonly string[] Icons = ["person", "crossed-swords", "shield", "wizard-staff", "high-shot", "healing"];
    private static readonly string[] Auras = ["fire-dash", "leaf-swirl", "ice-spear", "skull-crossed-bones"];

    private readonly int[] _health = new int[Sizes[^1]];
    private Vector2 _origin;
    private int _columns = 1;
    private float _scale = 1f;
    private float _time;
    private int _frame;

    public CrowdMotion Motion { get; set; }
    public int Count => Children.Count;

    public Crowd() => (Width, Height) = (Size.Grow(), Size.Grow());

    public void SetCount(int count)
    {
        Children.Clear();
        for (int i = 0; i < count; ++i)
        {
            _health[i] = MaxHealth - i * 997 % 7000;
            Children.Add(Frame(i));
        }
    }

    private Row Frame(int index)
    {
        var aura = index % Auras.Length;
        return new Row
        {
            Look = t => t.Slot, Width = 206f, Height = 80f, Padding = 9f, Gap = 10f,
            Children =
            {
                new Icon(Icons[index % Icons.Length], 46f) { Color = t => t.SceneAccent },
                new Column
                {
                    Width = Size.Grow(), Gap = 5f,
                    Children =
                    {
                        new Row
                        {
                            Gap = 6f,
                            Children =
                            {
                                new Label(Names[index % Names.Length], t => t.Overlay with { Size = 17f }) { Width = Size.Grow() },
                                new Icon(Auras[aura], 18f) { Color = t => t.Mana },
                                new Icon(Auras[(aura + 1) % Auras.Length], 18f) { Color = t => t.Heal },
                            },
                        },
                        new Bar { Height = 14f }.Bind(() => _health[index], (bar, health) => bar.Value = health / (float)MaxHealth),
                        new Label("", t => t.Small with { Size = 15f, Tabular = true }) { Color = t => t.SceneInkMuted }
                            .Bind(() => _health[index], (l, health) => l.Set(health, "N0")),
                    },
                },
            },
        };
    }

    /// <summary>Moves the units on: the game's part of the work.</summary>
    public void Simulate(float dt)
    {
        if (Count == 0 || Ui == null)
            return;
        _time += dt;
        ++_frame;
        var area = Box.Size * new Vector2(0.96f, 0.94f);
        _columns = Math.Max(1, (int)MathF.Ceiling(MathF.Sqrt(Count * Cell.Y / Cell.X * area.X / area.Y)));
        var rows = (Count + _columns - 1) / _columns;
        _scale = MathF.Min(1f, MathF.Min(area.X / (_columns * Cell.X), area.Y / (rows * Cell.Y)));
        _origin = (Box.Size - new Vector2(_columns, rows) * Cell * _scale) * 0.5f;

        // Each unit's health changes once in 60 frames, a 60th of them in each.
        if (Motion != CrowdMotion.Still)
        {
            for (int i = _frame % 60; i < Count; i += 60)
                _health[i] = _health[i] < 1500 ? MaxHealth : _health[i] - 400 - i * 31 % 900;
        }
        for (int i = 0; i < Count; ++i)
        {
            var frame = Children[i];
            var drift = Motion == CrowdMotion.Moving
                ? new Vector2(MathF.Sin(_time * 0.9f + i * 0.7f), MathF.Cos(_time * 1.1f + i * 0.4f)) * 6f
                : Vector2.Zero;
            // An element scales about its centre, so its corner moves in by half of what it loses.
            var inset = new Vector2(206f, 80f) * (1f - _scale) * 0.5f;
            frame.Scale = _scale;
            frame.Translate = Ui.WholePixels(_origin + new Vector2(i % _columns, i / _columns) * Cell * _scale + drift * _scale - inset);
        }
    }
}
