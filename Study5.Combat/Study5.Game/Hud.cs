using Arch.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Study5.Game.Characters;
using Study5.Game.Combat;
using Study5.Game.Combat.Systems;
using Study5.Game.Input;
using Study5.Game.Presentation;

namespace Study5.Game;

/// <summary>
/// The fight's readouts, the prompts for the device in use and the study's toggles. Text is rebuilt only
/// when it changes.
/// </summary>
public sealed class Hud(PlayerControls controls, CombatStore store, EncounterSystem encounter)
{
    private int _builtVersion = -1;
    private InputDevice _builtDevice;
    private string _prompts = "", _finish = "";
    private readonly string[] _toggleOn = Build(true);
    private readonly string[] _toggleOff = Build(false);
    private readonly string[] _combo = Enumerable.Range(0, 200).Select(i => $"{i} hits").ToArray();
    private readonly string[] _wave = Enumerable.Range(0, 100).Select(i => $"Wave {i}").ToArray();

    // What the health bars show: the white that catches up shows how much a blow took.
    private float _shownHealth = 1f;
    private float _comboPop;
    private int _lastCombo;

    private static string[] Build(bool on)
    {
        var lines = new string[StudyToggle.Count];
        for (int i = 0; i < lines.Length; ++i)
            lines[i] = $"{i + 1}  {StudyToggle.Names[i]}: {(on ? "on" : "off")}";
        return lines;
    }

    public void Draw(SpriteBatch batch, SpriteFont font, SpriteFont large, Texture2D white, Viewport viewport, bool[] toggles, FeedbackSystem feedback,
        Matrix view, Matrix projection, float dt)
    {
        var screen = viewport.Bounds;
        var unit = viewport.Height / 900f;
        EnemyBars(batch, white, viewport, view, projection, unit);
        LockMarker(batch, white, viewport, view, projection, unit);
        OpenMarkers(batch, font, white, viewport, view, projection, unit);
        PlayerBars(batch, white, screen, unit, dt);

        // The chain, at the side of the fight.
        if (store.Combo != _lastCombo)
        {
            _comboPop = store.Combo > _lastCombo ? 1f : 0f;
            _lastCombo = store.Combo;
        }
        _comboPop *= MathF.Exp(-12f * dt);
        if (store.Combo >= 3)
        {
            var text = _combo[Math.Min(store.Combo, _combo.Length - 1)];
            var alpha = MathHelper.Clamp((2.5f - store.SinceCombo) * 2f, 0f, 1f);
            var origin = large.MeasureString(text) * new Vector2(1f, 0.5f);
            var color = Color.Lerp(Color.White, new Color(255, 205, 90), MathHelper.Clamp(store.Combo / 20f, 0f, 1f)) * alpha;
            Text(batch, large, text, new Vector2(screen.Right - 50f * unit, screen.Height * 0.42f), color, origin,
                (0.75f + 0.3f * _comboPop) * unit);
        }

        if (feedback.BannerTime > 0f)
        {
            feedback.BannerTime -= dt;
            var alpha = MathHelper.Clamp(feedback.BannerTime * 2f, 0f, 1f);
            var origin = large.MeasureString(feedback.Banner) * 0.5f;
            Text(batch, large, feedback.Banner, new Vector2(screen.Center.X, screen.Height * 0.24f), Color.White * alpha, origin, 1.3f * unit);
        }
        var mode = encounter.Mode switch
        {
            EncounterMode.Training => "Training",
            EncounterMode.Duel => "Duel",
            EncounterMode.Crowd => "Crowd",
            EncounterMode.Alone => "",
            _ => _wave[Math.Min(encounter.Wave, _wave.Length - 1)],
        };
        Text(batch, font, mode, new Vector2(screen.Center.X, 20f * unit), Color.White * 0.8f, font.MeasureString(mode) * new Vector2(0.5f, 0f), 1f);

        Prompts(batch, font, white, screen);
        Toggles(batch, font, white, screen, toggles);
    }

    private void PlayerBars(SpriteBatch batch, Texture2D white, Rectangle screen, float unit, float dt)
    {
        if (!store.World.IsAlive(store.Player))
            return;
        var vitals = store.World.Get<Vitals>(store.Player);
        var energy = store.World.Get<Energy>(store.Player);
        var health = vitals.Health / vitals.MaxHealth;
        _shownHealth = health > _shownHealth ? health : MathHelper.Lerp(_shownHealth, health, 1f - MathF.Exp(-(vitals.SinceHit > 0.4f ? 6f : 0f) * dt));

        var width = 380f * unit;
        var at = new Vector2(screen.Center.X - width / 2f, screen.Bottom - 104f * unit);
        Bar(batch, white, at, width, 14f * unit, health, _shownHealth, health < 0.3f ? new Color(236, 70, 58) : new Color(120, 214, 130));
        // Energy in pips, each filling: a spell costs whole ones.
        var pips = (int)energy.Max;
        var gap = 6f * unit;
        var each = (width - gap * (pips - 1)) / pips;
        for (int i = 0; i < pips; ++i)
        {
            var fill = MathHelper.Clamp(energy.Value - i, 0f, 1f);
            Bar(batch, white, at + new Vector2(i * (each + gap), 20f * unit), each, 7f * unit, fill, fill, fill >= 1f ? new Color(110, 200, 255) : new Color(60, 104, 150));
        }
    }

    private void EnemyBars(SpriteBatch batch, Texture2D white, Viewport viewport, Matrix view, Matrix projection, float unit)
    {
        for (int i = 0; i < store.FighterCount; ++i)
        {
            var entity = store.Fighters[i];
            if (entity == store.Player || !store.IsAlive(entity))
                continue;
            var vitals = store.World.Get<Vitals>(entity);
            // Only the wounded: a bar over everyone is clutter.
            if (vitals.Health >= vitals.MaxHealth)
                continue;
            var definition = store.World.Get<Fighter>(entity).Definition;
            var over = store.World.Get<Visual>(entity).Data.RenderPosition + Vector3.Up * (2.05f * definition.Scale);
            var at = viewport.Project(over, projection, view, Matrix.Identity);
            if (at.Z is < 0f or > 1f)
                continue;
            var width = (definition.Health > 100f ? 92f : 60f) * unit;
            var left = new Vector2(at.X - width / 2f, at.Y);
            Bar(batch, white, left, width, 5f * unit, vitals.Health / vitals.MaxHealth, 0f, new Color(232, 92, 70));
            if (vitals.MaxPoise > 50f)
                Bar(batch, white, left + new Vector2(0f, 8f * unit), width, 3f * unit, MathF.Max(0f, vitals.Poise) / vitals.MaxPoise, 0f, new Color(240, 200, 110));
        }
    }

    private void LockMarker(SpriteBatch batch, Texture2D white, Viewport viewport, Matrix view, Matrix projection, float unit)
    {
        if (!store.World.IsAlive(store.Player) || store.World.Get<LockOn>(store.Player) is not { Active: true } lockOn || !store.IsAlive(lockOn.Target))
            return;
        var target = store.World.Get<Visual>(lockOn.Target).Data;
        var at = viewport.Project(target.RenderPosition + Vector3.Up * (1.15f * target.Definition.Scale), projection, view, Matrix.Identity);
        if (at.Z is < 0f or > 1f)
            return;
        for (int i = 0; i < 4; ++i)
        {
            var angle = MathHelper.PiOver4 + i * MathHelper.PiOver2;
            var corner = new Vector2(at.X, at.Y) + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (15f * unit);
            batch.Draw(white, corner, null, Color.White * 0.9f, angle, new Vector2(0.5f, 0.5f), new Vector2(9f, 2.5f) * unit, SpriteEffects.None, 0f);
        }
    }

    /// <summary>On whoever can be finished: a gold mark that closes as the chance runs out, and the button.</summary>
    private void OpenMarkers(SpriteBatch batch, SpriteFont font, Texture2D white, Viewport viewport, Matrix view, Matrix projection, float unit)
    {
        if (!store.IsAlive(store.Player))
            return;
        var player = store.World.Get<CharacterBody>(store.Player).Position;
        for (int i = 0; i < store.FighterCount; ++i)
        {
            var entity = store.Fighters[i];
            if (entity == store.Player || !store.IsOpen(entity))
                continue;
            var target = store.World.Get<Visual>(entity).Data;
            var at = viewport.Project(target.RenderPosition + Vector3.Up * (1.25f * target.Definition.Scale), projection, view, Matrix.Identity);
            if (at.Z is < 0f or > 1f)
                continue;
            var near = CombatStore.Flat(target.RenderPosition - player).Length() <= store.Settings.FinisherReach;
            var gold = new Color(255, 208, 96) * (near ? 1f : 0.45f);
            var open = MathHelper.Clamp(store.World.Get<Vitals>(entity).Open / store.Settings.ParriedStagger, 0f, 1f);
            var middle = new Vector2(at.X, at.Y);
            var half = new Vector2(0.5f, 0.5f);
            batch.Draw(white, middle, null, Color.Black * 0.55f, MathHelper.PiOver4, half, 20f * unit, SpriteEffects.None, 0f);
            batch.Draw(white, middle, null, gold, MathHelper.PiOver4, half, 13f * unit, SpriteEffects.None, 0f);
            for (int side = 0; side < 4; ++side)
            {
                var angle = MathHelper.PiOver4 + side * MathHelper.PiOver2;
                var edge = middle + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * ((14f + 22f * open) * unit);
                batch.Draw(white, edge, null, gold, angle, half, new Vector2(3f, 24f + 14f * open) * unit, SpriteEffects.None, 0f);
            }
            if (near)
                Text(batch, font, _finish, middle + new Vector2(0f, 62f * unit), Color.White, font.MeasureString(_finish) * 0.5f, 1.1f * unit);
        }
    }

    private static void Bar(SpriteBatch batch, Texture2D white, Vector2 at, float width, float height, float value, float trailing, Color color)
    {
        void Fill(float share, Color c) => batch.Draw(white, at, null, c, 0f, Vector2.Zero, new Vector2(width * MathHelper.Clamp(share, 0f, 1f), height), SpriteEffects.None, 0f);
        batch.Draw(white, at - new Vector2(2f), null, Color.Black * 0.6f, 0f, Vector2.Zero, new Vector2(width + 4f, height + 4f), SpriteEffects.None, 0f);
        Fill(trailing, Color.White * 0.75f);
        Fill(value, color);
    }

    private static void Text(SpriteBatch batch, SpriteFont font, string text, Vector2 at, Color color, Vector2 origin, float scale)
    {
        batch.DrawString(font, text, at + new Vector2(2f), Color.Black * (color.A / 255f * 0.7f), 0f, origin, scale, SpriteEffects.None, 0f);
        batch.DrawString(font, text, at, color, 0f, origin, scale, SpriteEffects.None, 0f);
    }

    private void Prompts(SpriteBatch batch, SpriteFont font, Texture2D white, Rectangle screen)
    {
        var s = controls.Store;
        if (s.BindingVersion != _builtVersion || s.ActiveDevice != _builtDevice)
        {
            _builtVersion = s.BindingVersion;
            _builtDevice = s.ActiveDevice;
            _prompts = BuildPrompts(s.ActiveDevice);
        }
        var size = font.MeasureString(_prompts);
        var scale = MathF.Min(1f, (screen.Width - 60f) / size.X);
        var position = new Vector2(screen.Center.X - size.X * scale / 2f, screen.Bottom - size.Y * scale - 14f);
        batch.Draw(white, new Rectangle((int)position.X - 12, (int)position.Y - 5, (int)(size.X * scale) + 24, (int)(size.Y * scale) + 10), Color.Black * 0.35f);
        batch.DrawString(font, _prompts, position, Color.White, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
    }

    private void Toggles(SpriteBatch batch, SpriteFont font, Texture2D white, Rectangle screen, bool[] toggles)
    {
        var listWidth = 0f;
        for (int i = 0; i < toggles.Length; ++i)
            listWidth = MathF.Max(listWidth, font.MeasureString(toggles[i] ? _toggleOn[i] : _toggleOff[i]).X);
        var origin = new Vector2(screen.Left + 16f, 12f);
        batch.Draw(white, new Rectangle((int)origin.X - 10, (int)origin.Y - 6, (int)listWidth + 20, toggles.Length * font.LineSpacing + 12), Color.Black * 0.35f);
        for (int i = 0; i < toggles.Length; ++i)
            batch.DrawString(font, toggles[i] ? _toggleOn[i] : _toggleOff[i], origin + new Vector2(0f, i * font.LineSpacing), toggles[i] ? Color.White : new Color(255, 200, 120));
    }

    private string BuildPrompts(InputDevice device)
    {
        string Name(int action)
        {
            var index = controls.Store.FindBinding(action, device);
            return index < 0 ? "" : ControlNames.Name(in controls.Store.Bindings[index]);
        }
        _finish = $"{Name(controls.Heavy)}  Finish";
        return string.Join("     ",
            $"{Name(controls.Light)}  Attack", $"{Name(controls.Heavy)}  Heavy (hold)", $"{Name(controls.Dodge)}  Dodge", $"{Name(controls.Block)}  Block / parry",
            $"{Name(controls.Bolt)}  Bolt", $"{Name(controls.Nova)}  Nova", $"{Name(controls.LockOn)}  Lock on", $"{Name(controls.Sprint)}  Sprint",
            $"{Name(controls.Mode)}  Mode", $"{Name(controls.Restart)}  Restart", $"{Name(controls.Pause)}  Controls");
    }
}
