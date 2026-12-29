using Arch.Core;
using Microsoft.Xna.Framework;
using Study5.Game.Cameras;
using Study5.Game.Characters;
using Study5.Game.Combat;

namespace Study5.Game.Presentation;

/// <summary>
/// Turns what the simulation reports into what the player sees, hears and feels. Every part of a hit's
/// weight that isn't hit stop is decided here: sparks along the cut, a flash of light, the body's jolt, the
/// camera, the sound and the number.
/// </summary>
public sealed class FeedbackSystem(CombatStore store, VfxStore vfx, CombatCamera camera, SoundBank sounds, DamageNumbers numbers, FighterPoseSystem poses)
{
    public static readonly Vector3 HeroColor = new(0.75f, 1.15f, 1.9f);
    public static readonly Vector3 EnemyColor = new(2.0f, 0.75f, 0.3f);
    private static readonly Vector3 Danger = new(2.6f, 0.25f, 0.2f);
    private static readonly Vector3 Spark = new(3.4f, 1.9f, 0.7f);

    public bool Effects = true;

    /// <summary>Blows shown in full in one frame. A nova through a crowd lands fifteen, whose light together would white out the screen.</summary>
    private const int FullBlows = 3;
    private int _struck;

    /// <summary>Seconds of red at the screen's edge, and of slow motion's grey.</summary>
    public float Hurt;
    public string Banner = "";
    public float BannerTime;

    public void Consume(Vector3 ear, Matrix view)
    {
        _struck = 0;
        for (int i = 0; i < store.CueCount; ++i)
            React(in store.Cues[i], ear, view);
        store.CueCount = 0;
    }

    private void React(in Cue cue, Vector3 ear, Matrix view)
    {
        var at = cue.Position;
        switch (cue.Kind)
        {
            case CueKind.Swing:
                sounds.Play(Sound.Swing, at, ear, view, cue.ByPlayer ? 0.55f : 0.4f, cue.ByPlayer ? 0.1f : -0.25f);
                break;
            case CueKind.HeavySwing:
                sounds.Play(Sound.HeavySwing, at, ear, view, 0.8f);
                break;

            case CueKind.Hit:
            case CueKind.HeavyHit:
            case CueKind.Kill:
                Struck(in cue, ear, view);
                break;

            case CueKind.Block:
                Burst(at, cue.Swing, 14, 6f, Spark, 0.02f);
                Star(at, new Vector3(1.8f, 1.4f, 0.8f), 0.4f);
                Light(at, new Vector3(1.6f, 1f, 0.5f), 4f, 0.12f);
                Jolt(cue.Subject, cue.Direction, 2.2f, 0f);
                camera.AddTrauma(cue.Trauma);
                sounds.Play(Sound.Block, at, ear, view, 0.8f);
                break;
            case CueKind.Parry:
                Burst(at, Vector3.Up, 46, 10f, new Vector3(3.6f, 3f, 1.8f), 0.026f);
                Star(at, new Vector3(4f, 3.6f, 2.6f), 1.5f);
                Ring(at, Vector3.Zero, new Vector3(2f, 1.7f, 1f), 0.2f, 1.7f, 0.3f, 0.16f);
                Light(at, new Vector3(3.5f, 2.8f, 1.6f), 8f, 0.3f);
                camera.AddTrauma(cue.Trauma);
                camera.PunchIn(5f, 0.35f);
                sounds.Play(Sound.Parry, at, ear, view, 1f);
                numbers.Word("PARRY", at + Vector3.Up * 0.5f, new Color(255, 226, 150));
                break;

            case CueKind.Shock:
                Ring(at + Vector3.Up * 0.05f, Vector3.Up, cue.ByPlayer ? HeroColor : EnemyColor, 0.3f, cue.Amount * 1.25f, 0.42f, 0.2f);
                Dust(at, cue.Amount, 26);
                Debris(at, cue.Amount * 0.5f, 18);
                Light(at + Vector3.Up * 0.6f, (cue.ByPlayer ? HeroColor : EnemyColor) * 1.4f, 7f, 0.28f);
                camera.AddTrauma(cue.Trauma * Nearness(at, ear, 14f));
                sounds.Play(Sound.Boom, at, ear, view, 0.85f);
                break;
            case CueKind.Nova:
                var blue = new Vector3(0.5f, 1.3f, 2.8f);
                Ring(at + Vector3.Up * 0.05f, Vector3.Up, blue * 1.3f, 0.3f, cue.Amount * 1.2f, 0.5f, 0.16f);
                Ring(at + Vector3.Up * 0.12f, Vector3.Up, blue, 0.2f, cue.Amount * 0.85f, 0.62f, 0.3f);
                Ring(at + Vector3.Up * 1f, Vector3.Zero, blue * 0.7f, 0.4f, cue.Amount * 0.7f, 0.32f, 0.3f);
                Rising(at, cue.Amount, 60, blue * 1.5f);
                Dust(at, cue.Amount, 40);
                Debris(at, cue.Amount * 0.6f, 26);
                Light(at + Vector3.Up, blue * 1.4f, 13f, 0.6f);
                camera.AddTrauma(0.55f);
                camera.PunchIn(-9f, 0.6f);
                sounds.Play(Sound.Boom, at, ear, view, 1f, 0.15f);
                break;

            case CueKind.Dodge:
                Dust(at, 0.5f, 7);
                sounds.Play(Sound.Dodge, at, ear, view, 0.55f);
                break;
            case CueKind.PerfectDodge:
                Ring(at - Vector3.Up * 0.94f, Vector3.Up, new Vector3(0.7f, 1f, 2.2f), 0.2f, 4.2f, 0.5f, 0.2f);
                camera.PunchIn(6f, 0.3f);
                sounds.Play(Sound.Slow, at, ear, view, 0.9f);
                numbers.Word("PERFECT", at + Vector3.Up * 1.2f, new Color(160, 205, 255));
                break;

            case CueKind.Finisher:
                sounds.Play(Sound.HeavySwing, at, ear, view, 0.8f, 0.15f);
                break;
            case CueKind.FinisherStab:
                Burst(at, cue.Direction, 30, 11f, Spark, 0.024f);
                Star(at, new Vector3(4.5f, 3.6f, 2.4f), 1.1f);
                Light(at, new Vector3(3f, 2.1f, 1.2f), 6f, 0.2f);
                Jolt(cue.Subject, cue.Direction, 6f, 0.11f);
                camera.AddTrauma(cue.Trauma);
                camera.Kick(cue.Swing, view, 0.5f);
                sounds.Play(Sound.HeavyHit, at, ear, view, 0.95f, 0.2f);
                break;

            case CueKind.Telegraph:
                Star(at, new Vector3(3.2f, 3f, 2.4f), 0.75f, 0.3f);
                sounds.Play(Sound.Warn, at, ear, view, 0.5f);
                break;
            case CueKind.TelegraphUnblockable:
                Star(at, Danger * 1.6f, 1.3f, 0.5f);
                Glow(at, Danger, 0.9f, 0.5f);
                Light(at, Danger, 5f, 0.5f);
                sounds.Play(Sound.WarnHeavy, at, ear, view, 0.8f);
                break;
            case CueKind.Charged:
                Star(at, HeroColor * 2f, 1.2f, 0.3f);
                Light(at, HeroColor, 5f, 0.3f);
                sounds.Play(Sound.Charged, at, ear, view, 0.7f);
                break;

            case CueKind.Cast:
                var cast = cue.ByPlayer ? new Vector3(0.6f, 1.4f, 2.8f) : new Vector3(0.9f, 2.4f, 0.7f);
                Star(at, cast, 0.8f);
                Burst(at, cue.Direction, 10, 7f, cast, 0.018f);
                Light(at, cast, 5f, 0.2f);
                sounds.Play(Sound.Cast, at, ear, view, 0.7f, cue.ByPlayer ? 0.1f : -0.4f);
                break;
            case CueKind.BoltHit:
                var bolt = cue.ByPlayer ? new Vector3(0.6f, 1.4f, 2.8f) : new Vector3(0.9f, 2.4f, 0.7f);
                Burst(at, cue.Direction, 26, 8f, bolt, 0.022f);
                Ring(at, Vector3.Zero, bolt, 0.1f, 1.2f, 0.25f, 0.25f);
                Glow(at, bolt, 0.8f, 0.16f);
                Light(at, bolt * 1.4f, 7f, 0.25f);
                camera.AddTrauma(cue.Trauma);
                sounds.Play(Sound.BoltHit, at, ear, view, 0.8f);
                break;

            case CueKind.Spawn:
                Ring(at + Vector3.Up * 0.04f, Vector3.Up, EnemyColor * 0.8f, 1.4f, 0.2f, 0.5f, 0.2f);
                Rising(at, 0.6f, 14, EnemyColor);
                sounds.Play(Sound.Spawn, at, ear, view, 0.5f);
                break;
            case CueKind.WaveStart:
                Say($"WAVE {(int)cue.Amount}", 1.8f);
                break;
            case CueKind.WaveClear:
                Say("CLEARED", 2.4f);
                sounds.Play(Sound.Clear, ear, ear, view, 0.7f);
                break;
            case CueKind.PlayerDown:
                Say("DEFEATED", 60f);
                break;
            case CueKind.NoEnergy:
                sounds.Play(Sound.Empty, at, ear, view, 0.6f);
                numbers.Word("NO ENERGY", at + Vector3.Up * 2f, new Color(150, 160, 180));
                break;
        }
    }

    private void Struck(in Cue cue, Vector3 ear, Matrix view)
    {
        var at = cue.Position;
        var heavy = cue.Kind != CueKind.Hit;
        var color = cue.OnPlayer ? new Vector3(3f, 0.6f, 0.4f) : Spark;

        // Sparks fly on the way the blade was going, in a narrow fan, with a few thrown wide.
        Burst(at, cue.Swing, heavy ? 34 : 18, heavy ? 12f : 9f, color, heavy ? 0.028f : 0.022f);
        Burst(at, cue.Direction + Vector3.Up * 0.6f, heavy ? 14 : 6, 5f, color * 0.7f, 0.016f);
        var full = ++_struck <= FullBlows;
        if (full)
            Star(at, heavy ? new Vector3(4.5f, 3.6f, 2.4f) : new Vector3(3.4f, 2.8f, 2f), heavy ? 1.35f : 0.8f);
        if (full)
            Ring(at, Vector3.Zero, color * 0.7f, 0.1f, heavy ? 1.7f : 0.95f, heavy ? 0.26f : 0.18f, 0.22f);
        // The cut itself, a line of light through the body for a few frames.
        if (Effects && full)
        {
            var swing = cue.Swing * (heavy ? 2.4f : 1.5f);
            vfx.Add(new VfxParticle
            {
                Position = at + swing * 0.5f, Velocity = swing * 6f, Color = new Vector4(5f, 4.6f, 4f, 0f), Size = heavy ? 0.075f : 0.05f, EndSize = 0f,
                Life = heavy ? 0.13f : 0.1f, Shape = VfxShape.Streak, Number = 1f / 6f, Drag = 12f,
            });
        }
        if (_struck == 1)
            Light(at, new Vector3(3f, 2.1f, 1.2f) * (heavy ? 1.5f : 0.9f), heavy ? 8f : 5f, heavy ? 0.22f : 0.14f);

        Jolt(cue.Subject, cue.Direction, heavy ? 8f : 5f, heavy ? 0.15f : 0.09f, cue.Swing);
        if (store.World.IsAlive(cue.Subject))
        {
            var visual = store.World.Get<Visual>(cue.Subject).Data;
            visual.Flash = 1f;
            visual.FlashColor = cue.OnPlayer ? new Vector3(1.6f, 0.35f, 0.3f) : new Vector3(1.7f, 1.6f, 1.5f);
        }

        camera.AddTrauma(cue.Trauma);
        camera.Kick(cue.Swing, view, (heavy ? 0.85f : 0.42f) * (cue.OnPlayer ? 1.4f : 1f));
        if (heavy)
            camera.PunchIn(cue.Kind == CueKind.Kill ? 4f : 5f, 0.35f);
        if (cue.OnPlayer)
            Hurt = 0.7f;
        else
            numbers.Add(cue.Amount, at + Vector3.Up * 0.35f, heavy);

        sounds.Play(cue.Kind switch { CueKind.Kill => Sound.Kill, CueKind.HeavyHit => Sound.HeavyHit, _ => Sound.Hit }, at, ear, view, cue.OnPlayer ? 1f : 0.85f,
            // A chain climbs in pitch as it goes on (most combo games' trick for keeping it exciting).
            cue.ByPlayer && !heavy ? MathF.Min(store.Combo * 0.03f, 0.3f) : 0f);
    }

    /// <summary>Lets a killed fighter fall, thrown by the blow that did it.</summary>
    public void Fall(in HitEvent blow)
    {
        if (!store.World.IsAlive(blow.Victim))
            return;
        var visual = store.World.Get<Visual>(blow.Victim).Data;
        var definition = store.World.Get<Fighter>(blow.Victim).Definition;
        var mass = MathF.Sqrt(MathF.Max(1f, definition.Mass));
        var throwing = blow.Direction * (blow.Profile.Knockback * 0.75f + 1.5f) + blow.Swing * 2.2f + Vector3.Up * blow.Profile.Lift;
        // The player's last moments stay in view: thrown a little, not across the arena.
        if (definition == Roster.Hero)
            throwing *= 0.5f;
        poses.BeginFall(visual, definition.Scale, store.World.Get<CharacterBody>(blow.Victim).Velocity * 0.4f, throwing * MathF.Sqrt(blow.DamageScale) / mass, blow.Point);
    }

    private void Jolt(Entity entity, Vector3 direction, float strength, float shudder, Vector3 swing = default)
    {
        if (!store.World.IsAlive(entity))
            return;
        var visual = store.World.Get<Visual>(entity).Data;
        var yaw = store.World.Get<CharacterBody>(entity).Yaw;
        // Which shoulder was struck turns the body: the swing's sideways part, as the victim sees it.
        var side = Vector3.Dot(swing, new Vector3(MathF.Cos(yaw), 0f, -MathF.Sin(yaw)));
        visual.ReelDirection = direction;
        visual.Strike(direction, strength / visual.Definition.Scale, yaw, -side);
        visual.Shudder = MathF.Max(visual.Shudder, shudder);
    }

    private void Say(string text, float seconds)
    {
        Banner = text;
        BannerTime = seconds;
    }

    private static float Nearness(Vector3 at, Vector3 ear, float reach) => MathHelper.Clamp(1.4f - Vector3.Distance(at, ear) / reach, 0.15f, 1f);

    // ------------------------------------------------------------ Effects

    private void Burst(Vector3 at, Vector3 direction, int count, float speed, Vector3 color, float size)
    {
        if (!Effects)
            return;
        direction = direction.LengthSquared() > 1e-6f ? Vector3.Normalize(direction) : Vector3.Up;
        for (int i = 0; i < count; ++i)
        {
            var wide = i % 4 == 0 ? 1.3f : 0.5f;
            var velocity = (direction + vfx.NextDirection() * wide) * (speed * vfx.Next(0.25f, 1.15f));
            vfx.Add(new VfxParticle
            {
                Position = at, Velocity = velocity, Color = new Vector4(color * vfx.Next(0.6f, 1.3f), 0f), Size = size * vfx.Next(0.7f, 1.4f), EndSize = size * 0.2f,
                Life = vfx.Next(0.16f, 0.5f), Gravity = 14f, Drag = 2.6f, Shape = VfxShape.Streak, Number = 0.035f, Bounces = true,
            });
        }
    }

    private void Star(Vector3 at, Vector3 color, float size, float life = 0.13f)
    {
        if (!Effects)
            return;
        vfx.Add(new VfxParticle { Position = at, Color = new Vector4(color, 0f), Size = size, EndSize = size * 0.35f, Life = life, Shape = VfxShape.Star, Number = vfx.Next(-0.5f, 0.5f) });
        Glow(at, color * 0.5f, size * 0.7f, life);
    }

    private void Glow(Vector3 at, Vector3 color, float size, float life)
    {
        if (Effects)
            vfx.Add(new VfxParticle { Position = at, Color = new Vector4(color, 0f), Size = size, EndSize = size * 0.6f, Life = life, Shape = VfxShape.Glow });
    }

    private void Ring(Vector3 at, Vector3 normal, Vector3 color, float from, float to, float life, float thickness)
    {
        if (Effects)
            vfx.Add(new VfxParticle { Position = at, Normal = normal, Color = new Vector4(color, 0f), Size = from, EndSize = to, Life = life, Shape = VfxShape.Ring, Number = thickness });
    }

    private void Dust(Vector3 at, float radius, int count)
    {
        if (!Effects)
            return;
        for (int i = 0; i < count; ++i)
        {
            var angle = vfx.Next(0f, MathHelper.TwoPi);
            var out_ = new Vector3(MathF.Sin(angle), 0f, MathF.Cos(angle));
            vfx.Add(new VfxParticle
            {
                Position = at + out_ * (radius * vfx.Next(0.1f, 0.6f)) + Vector3.Up * 0.12f, Velocity = out_ * (radius * vfx.Next(1f, 3f)) + Vector3.Up * vfx.Next(0.2f, 0.9f),
                Color = new Vector4(0.10f, 0.10f, 0.12f, 0.32f), Size = vfx.Next(0.15f, 0.3f), EndSize = vfx.Next(0.5f, 0.95f), Life = vfx.Next(0.35f, 0.8f), Drag = 4f, Shape = VfxShape.Glow,
            });
        }
    }

    private void Debris(Vector3 at, float radius, int count)
    {
        if (!Effects)
            return;
        for (int i = 0; i < count; ++i)
        {
            var away = vfx.NextDirection() with { Y = 0f };
            vfx.Add(new VfxParticle
            {
                Position = at + away * (radius * vfx.Next(0f, 1f)) + Vector3.Up * 0.05f, Velocity = away * vfx.Next(1f, 4f) + Vector3.Up * vfx.Next(3f, 7.5f),
                Color = new Vector4(0.13f, 0.13f, 0.16f, 1f), Size = vfx.Next(0.025f, 0.06f), EndSize = 0.02f, Life = vfx.Next(0.5f, 0.9f), Gravity = 18f, Shape = VfxShape.Glow, Bounces = true,
            });
        }
    }

    private void Rising(Vector3 at, float radius, int count, Vector3 color)
    {
        if (!Effects)
            return;
        for (int i = 0; i < count; ++i)
        {
            var angle = vfx.Next(0f, MathHelper.TwoPi);
            var distance = radius * MathF.Sqrt(vfx.Next(0f, 1f));
            vfx.Add(new VfxParticle
            {
                Position = at + new Vector3(MathF.Sin(angle) * distance, 0.05f, MathF.Cos(angle) * distance), Velocity = Vector3.Up * vfx.Next(1.5f, 6f),
                Color = new Vector4(color * vfx.Next(0.4f, 1f), 0f), Size = 0.02f, EndSize = 0.006f, Life = vfx.Next(0.3f, 0.75f), Drag = 2f, Shape = VfxShape.Streak, Number = 0.07f,
            });
        }
    }

    private void Light(Vector3 at, Vector3 color, float radius, float life)
    {
        if (Effects)
            vfx.AddLight(at, color, radius, life);
    }
}
