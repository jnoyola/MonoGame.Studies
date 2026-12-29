using Microsoft.Xna.Framework;
using Study4.Game.Scene;
using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>
/// The parts of the UI that follow things in the world: a nameplate over each opponent, a number for each hit,
/// and what the hero can do with what is in reach. They move by <see cref="Element.Translate"/>, which draws
/// them elsewhere without a layout.
/// </summary>
public sealed class WorldLayer : Element
{
    private const int MaxNumbers = 24;

    private readonly Arena _arena;
    private readonly Nameplate[] _plates;
    private readonly HitNumber[] _numbers = new HitNumber[MaxNumbers];
    private int _nextNumber;
    private readonly Element _prompt;

    public WorldLayer(Encounter game, Arena arena, Options options, GameControls controls, Chest chest)
    {
        _arena = arena;
        (Width, Height) = (Size.Grow(), Size.Grow());
        _plates = new Nameplate[game.Enemies.Length];
        for (int i = 0; i < _plates.Length; ++i)
        {
            var index = i;
            Children.Add(_plates[i] = new Nameplate(game.Enemies[i]));
            _plates[i].Bind(() => game.Target == index, (plate, targeted) => plate.Scale = targeted ? 1.12f : 0.92f);
            _plates[i].Bind(() => options.Nameplates, (plate, on) => plate.Visible = on);
        }
        for (int i = 0; i < MaxNumbers; ++i)
            Children.Add(_numbers[i] = new HitNumber(this));
        Children.Add(_prompt = new Row
        {
            Look = t => t.Tray, Padding = new Edges(14f, 10f, 20f, 10f), Gap = 14f, Opacity = 0f,
            Children =
            {
                new KeyPrompt(controls.Store, controls.Interact, held: () => chest.Opening),
                new Column
                {
                    Children =
                    {
                        new Label("Open", t => t.Strong),
                        new Label("", t => t.Small) { Color = t => t.InkMuted }
                            .Bind(() => chest.IsEmpty, (l, empty) => l.Text = empty ? $"{chest.Name} (Empty)" : chest.Name),
                    },
                },
            },
        });
        this.Bind(() => arena.IsAtChest, (_, inReach) =>
        {
            if (inReach || _prompt.Opacity > 0f)
                _prompt.Play(inReach ? Motion.Pop : Motion.FadeOut);
        });
        game.OnHit += hit =>
        {
            if (!options.DamageNumbers)
                return;
            var actor = hit.Target < 0 ? arena.Player : arena.Enemies[hit.Target];
            _numbers[_nextNumber++ % MaxNumbers].Start(hit, actor.Head, _nextNumber);
        };
    }

    /// <summary>
    /// Keeps the nameplates over their owners, and the prompt over the chest; after the camera has moved,
    /// before drawing.
    /// </summary>
    public void Follow()
    {
        for (int i = 0; i < _plates.Length; ++i)
        {
            Hold(_plates[i], _arena.Enemies[i].Head + Vector3.Up * 0.12f, Vector2.Zero);
            _plates[i].Translate = Ui!.WholePixels(_plates[i].Translate);
        }
        if (_prompt.Opacity <= 0f)
            return;
        // The chest can be in reach but out of sight, beside or behind the camera: the prompt waits at the
        // edge, clear of the abilities and the target.
        Hold(_prompt, Arena.ChestTop, Vector2.Zero);
        var at = _prompt.Translate.X < -9000f ? new Vector2((Box.Width - _prompt.Box.Width) * 0.5f, Box.Height) : _prompt.Translate;
        var top = Hud.IsNarrow(Ui!) ? 340f : 180f;
        var most = Box.Size - _prompt.Box.Size - new Vector2(60f, 210f);
        _prompt.Translate = Ui!.WholePixels(new(Math.Clamp(at.X, 60f, MathF.Max(60f, most.X)), Math.Clamp(at.Y, top, MathF.Max(top, most.Y))));
    }

    /// <summary>Puts an element's bottom centre at a point of the world.</summary>
    internal void Hold(Element element, Vector3 world, Vector2 offset)
    {
        var inFront = _arena.Project(world, out var pixels);
        element.Translate = inFront
            ? pixels / Ui!.PixelsPerUnit - new Vector2(element.Box.Width * 0.5f, element.Box.Height) + offset
            : new Vector2(-10000f);
    }
}

/// <summary>An opponent's name and health, over their head.</summary>
public sealed class Nameplate : Column
{
    public Nameplate(Unit unit)
    {
        (Width, Gap, Align) = (190f, 4f, Align.Center);
        Children.Add(new Row
        {
            Gap = 8f,
            Children =
            {
                new Label("", t => t.Overlay with { Size = 17f }) { Color = t => t.SceneAccent }.Bind(() => unit.Level, (l, level) => l.Set(level)),
                new Label(unit.Name, t => t.Overlay with { Size = 18f }),
            },
        });
        Children.Add(new Bar { Width = Size.Grow(), Height = 12f, Color = t => t.Foe }.Bind(() => unit.HealthPart, (bar, part) => bar.Value = part));
        this.Bind(() => unit.Alive, (plate, alive) => plate.Play(alive ? Motion.FadeIn : Motion.FadeOut));
    }
}

/// <summary>A number that leaps from whoever was hit, and fades. Pooled: starting one makes nothing.</summary>
public sealed class HitNumber : Label
{
    private const float Life = 1.15f;

    private readonly WorldLayer _layer;
    private Vector3 _world;
    private float _age = Life, _drift, _size;

    public HitNumber(WorldLayer layer)
    {
        _layer = layer;
        Type = t => t.Combat;
        (Width, AlignText, Opacity) = (260f, 0.5f, 0f);
    }

    public void Start(Hit hit, Vector3 world, int sequence)
    {
        Set(hit.Amount, "N0", before: hit.Kind == HitKind.Heal ? "+" : "");
        Color = hit.Kind switch
        {
            HitKind.Heal => static t => t.Heal,
            HitKind.Critical => static t => t.Critical,
            _ => hit.Target < 0 ? static t => t.Harm : static t => t.Damage,
        };
        _size = hit.Kind == HitKind.Critical ? 1.45f : hit.Target < 0 ? 0.8f : 1f;
        _world = world;
        _age = 0f;
        // Neighbouring numbers part to different sides, so a quick run of them stays readable.
        _drift = (sequence * 0.618f % 1f - 0.5f) * 180f;
        Wake();
    }

    protected internal override bool Step(float dt)
    {
        base.Step(dt);
        _age += dt;
        if (_age >= Life)
        {
            Opacity = 0f;
            return false;
        }
        var t = _age / Life;
        var still = Ui!.ReduceMotion;
        Opacity = MathF.Min(1f, (1f - t) * 3f);
        Scale = _size * (still ? 1f : 1f + 0.5f * MathF.Pow(MathF.Max(0f, 1f - _age * 7f), 2f));
        var rise = still ? 40f : 130f * Ease.OutCubic(t) - 20f;
        _layer.Hold(this, _world, new Vector2(_drift * (still ? 1f : Ease.OutQuad(t)), -rise));
        return true;
    }
}
