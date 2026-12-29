using Microsoft.Xna.Framework;
using Study5.Game.Cameras;
using Study5.Game.Combat;

namespace Study5.Game.Presentation;

/// <summary>
/// Turns what the simulation reports into what the player sees, hears and feels: effects, the camera and
/// the sound.
/// </summary>
public sealed class FeedbackSystem(CombatStore store, VfxStore vfx, CombatCamera camera, SoundBank sounds)
{
    public static readonly Vector3 HeroColor = new(0.75f, 1.15f, 1.9f);

    public bool Effects = true;

    public void Consume(Vector3 ear, Matrix view)
    {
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
                sounds.Play(Sound.Swing, at, ear, view, 0.55f, 0.1f);
                break;
            case CueKind.HeavySwing:
                sounds.Play(Sound.HeavySwing, at, ear, view, 0.8f);
                break;
            case CueKind.Shock:
                Ring(at + Vector3.Up * 0.05f, Vector3.Up, HeroColor, 0.3f, cue.Amount * 1.25f, 0.42f, 0.2f);
                Dust(at, cue.Amount, 26);
                Debris(at, cue.Amount * 0.5f, 18);
                Light(at + Vector3.Up * 0.6f, HeroColor * 1.4f, 7f, 0.28f);
                camera.AddTrauma(cue.Trauma);
                sounds.Play(Sound.Boom, at, ear, view, 0.85f);
                break;
            case CueKind.Dodge:
                Dust(at, 0.5f, 7);
                sounds.Play(Sound.Dodge, at, ear, view, 0.55f);
                break;
            case CueKind.Charged:
                Star(at, HeroColor * 2f, 1.2f, 0.3f);
                Light(at, HeroColor, 5f, 0.3f);
                sounds.Play(Sound.Charged, at, ear, view, 0.7f);
                break;
        }
    }

    // ------------------------------------------------------------ Effects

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

    private void Light(Vector3 at, Vector3 color, float radius, float life)
    {
        if (Effects)
            vfx.AddLight(at, color, radius, life);
    }
}
