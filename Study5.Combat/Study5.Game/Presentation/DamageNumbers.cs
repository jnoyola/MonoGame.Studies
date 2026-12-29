using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Study5.Game.Presentation;

/// <summary>Numbers and words that pop off a hit and drift away. Their text is made once, at load.</summary>
public sealed class DamageNumbers
{
    private struct Popup
    {
        public Vector3 Position;
        public Vector2 Drift;
        public string Text;
        public Color Color;
        public float Age, Life, Scale;
    }

    private const int MaxPopups = 48, MaxCached = 200;
    private readonly Popup[] _popups = new Popup[MaxPopups];
    private int _count;
    private readonly string[] _text = Enumerable.Range(0, MaxCached).Select(i => i.ToString()).ToArray();
    private XorShiftRandom _random = new(31);

    public void Clear() => _count = 0;

    public void Add(float amount, Vector3 at, bool heavy) => Push(new Popup
    {
        Position = at, Text = _text[Math.Clamp((int)MathF.Round(amount), 0, MaxCached - 1)], Life = heavy ? 0.95f : 0.7f, Scale = heavy ? 1.05f : 0.62f,
        Color = heavy ? new Color(255, 205, 90) : Color.White, Drift = new Vector2(_random.NextSingle() * 90f - 45f, -80f),
    });

    public void Word(string text, Vector3 at, Color color) => Push(new Popup { Position = at, Text = text, Life = 0.9f, Scale = 0.7f, Color = color, Drift = new Vector2(0f, -46f) });

    private void Push(in Popup popup)
    {
        if (_count == MaxPopups)
        {
            Array.Copy(_popups, 1, _popups, 0, MaxPopups - 1);
            --_count;
        }
        _popups[_count++] = popup;
    }

    public void Update(float dt)
    {
        var kept = 0;
        for (int i = 0; i < _count; ++i)
        {
            _popups[i].Age += dt;
            if (_popups[i].Age < _popups[i].Life)
                _popups[kept++] = _popups[i];
        }
        _count = kept;
    }

    public void Draw(SpriteBatch batch, SpriteFont font, Viewport viewport, Matrix view, Matrix projection)
    {
        var unit = viewport.Height / 900f;
        for (int i = 0; i < _count; ++i)
        {
            ref readonly var p = ref _popups[i];
            var screen = viewport.Project(p.Position, projection, view, Matrix.Identity);
            if (screen.Z is < 0f or > 1f)
                continue;
            var t = p.Age / p.Life;
            // Lands big and settles: the eye is caught by the change of size, not the number.
            var pop = 1f + 0.9f * MathF.Exp(-p.Age * 22f);
            var ease = 1f - (1f - t) * (1f - t);
            var at = new Vector2(screen.X, screen.Y) + p.Drift * (ease * unit);
            var alpha = MathHelper.Clamp((1f - t) * 3f, 0f, 1f);
            var origin = font.MeasureString(p.Text) * 0.5f;
            var scale = p.Scale * pop * unit;
            batch.DrawString(font, p.Text, at + new Vector2(2f, 3f) * unit, Color.Black * (alpha * 0.7f), 0f, origin, scale, SpriteEffects.None, 0f);
            batch.DrawString(font, p.Text, at, p.Color * alpha, 0f, origin, scale, SpriteEffects.None, 0f);
        }
    }
}
