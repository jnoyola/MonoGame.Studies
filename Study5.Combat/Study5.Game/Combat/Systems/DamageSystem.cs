using Arch.Core;
using Microsoft.Xna.Framework;
using Study5.Game.Characters;

namespace Study5.Game.Combat.Systems;

/// <summary>
/// Settles each of the step's hits: dodged, parried, blocked, or landed; what it takes, whether it
/// staggers or kills, how both fighters feel it, and what the player is told of it.
/// </summary>
public sealed class DamageSystem(CombatStore store)
{
    private readonly Entity[] _killed = new Entity[CombatStore.MaxFighters];
    private int _killedCount;

    /// <summary>Fighters killed since last asked, with the blow that did it, for their ragdolls.</summary>
    public readonly HitEvent[] Deaths = new HitEvent[CombatStore.MaxFighters];
    public int DeathCount;

    public void Step()
    {
        for (int i = 0; i < store.HitCount; ++i)
            Resolve(in store.Hits[i]);
        // Tagging moves an entity to another archetype, so it waits until every hit is settled.
        for (int i = 0; i < _killedCount; ++i)
            store.World.Add(_killed[i], new Dead());
        _killedCount = 0;
    }

    private void Resolve(in HitEvent hit)
    {
        var world = store.World;
        var settings = store.Settings;
        if (!store.IsAlive(hit.Victim))
            return;
        ref var vitals = ref world.Get<Vitals>(hit.Victim);
        if (vitals.Health <= 0f)
            return;
        ref var action = ref world.Get<ActionState>(hit.Victim);
        ref var clock = ref world.Get<LocalClock>(hit.Victim);
        ref var body = ref world.Get<CharacterBody>(hit.Victim);
        var fighter = world.Get<Fighter>(hit.Victim);
        var onPlayer = fighter.Side == 0;
        var profile = hit.Profile;
        var attackerAlive = store.IsAlive(hit.Attacker);

        // A finisher is between its two fighters: nothing touches the one striking, and only its own last
        // blow the one held.
        if (CombatStore.IsFinishing(in action) || (action.Kind == ActionKind.Held && profile != MoveLibrary.Finisher.Hit))
            return;

        // Dodged. An attack slipped at the last moment slows the enemies: the reward for waiting.
        if (action.Kind == ActionKind.Dodge && action.Time >= settings.DodgeSafeFrom && action.Time <= settings.DodgeSafeUntil)
        {
            if (onPlayer && !action.Rewarded && action.Time <= settings.PerfectDodgeUntil)
            {
                action.Rewarded = true;
                if (settings.SlowMotion)
                    store.WitchTime = 1.5f;
                Gain(hit.Victim, 0.5f);
                store.AddCue(new Cue { Kind = CueKind.PerfectDodge, Subject = hit.Victim, Position = body.Position + Vector3.Up, ByPlayer = true });
            }
            return;
        }
        if (vitals.Mercy > 0f)
            return;

        // Blocked, if it came from the front.
        var facing = CombatStore.Heading(body.Yaw);
        if (action.Kind == ActionKind.Block && !profile.Unblockable && Vector2.Dot(facing, CombatStore.Flat(hit.Direction)) < 0.25f)
        {
            Blocked(in hit, ref action, ref vitals, ref clock, attackerAlive);
            return;
        }

        var damage = profile.Damage * hit.DamageScale;
        vitals.Health -= damage;
        vitals.Poise -= profile.PoiseDamage * hit.DamageScale;
        vitals.SinceHit = 0f;
        var killed = vitals.Health <= 0f;
        var broken = vitals.Poise <= 0f;
        var armoured = action is { Kind: ActionKind.Attack, Move.Armoured: true };
        // Hits always interrupt someone already staggered, and never break through armour until poise is gone.
        var staggers = killed || broken || (!armoured && vitals.MaxPoise <= profile.PoiseDamage) || action.Kind is ActionKind.Stagger or ActionKind.Held;

        // Both fighters stop dead on contact, the weapon in the body, then it all lets go at once: the
        // classic of impact (Street Fighter II's hit stop; Sakurai's notes on Smash Bros.).
        if (settings.HitStop)
        {
            var stop = profile.HitStop * MathF.Sqrt(hit.DamageScale) * (killed ? 1.5f : 1f);
            clock.Freeze = MathF.Max(clock.Freeze, stop);
            if (attackerAlive && !profile.Ranged)
            {
                ref var theirs = ref world.Get<LocalClock>(hit.Attacker);
                theirs.Freeze = MathF.Max(theirs.Freeze, stop);
            }
        }

        var push = CombatStore.Flat(hit.Direction) * (profile.Knockback * (staggers ? 1f : 0.25f) / MathF.Sqrt(MathF.Max(fighter.Definition.Mass, 1f)));
        world.Get<Knockback>(hit.Victim).Velocity = onPlayer ? push * 1.4f : push;

        var byPlayer = attackerAlive && world.Get<Fighter>(hit.Attacker).Side == 0;
        if (byPlayer)
        {
            Gain(hit.Attacker, profile.EnergyGain);
            ++store.Combo;
            store.SinceCombo = 0f;
        }
        if (onPlayer)
        {
            store.Combo = 0;
            vitals.Mercy = settings.PlayerMercy;
        }

        if (staggers && !killed)
        {
            // A poise break on someone tough, or by a full charge, is an opening: longer than an ordinary
            // flinch, and a chance to finish them.
            var tough = vitals.MaxPoise > 50f;
            var length = profile.Stagger * (broken && tough ? 2f : 1f);
            if (broken && (tough || (hit.DamageScale >= 2f && !profile.Ranged)))
                vitals.Open = MathF.Max(vitals.Open, length);
            // Further hits don't cut an opening short.
            length = MathF.Max(length, vitals.Open);
            ActionSystem.Stagger(ref action, length);
            if (broken)
                vitals.Poise = vitals.MaxPoise;
        }
        if (killed)
        {
            vitals.Health = 0f;
            if (_killedCount < _killed.Length)
                _killed[_killedCount++] = hit.Victim;
            if (DeathCount < Deaths.Length)
                Deaths[DeathCount++] = hit;
        }
        store.AddCue(new Cue
        {
            Kind = killed ? CueKind.Kill : profile.HitStop * hit.DamageScale > 0.1f ? CueKind.HeavyHit : CueKind.Hit,
            Subject = hit.Victim, Position = hit.Point, Direction = hit.Direction, Swing = hit.Swing,
            Amount = damage, Trauma = profile.Trauma * (killed ? 1.3f : 1f), ByPlayer = byPlayer, OnPlayer = onPlayer,
        });
        if (profile == MoveLibrary.Finisher.Hit)
            store.SlowDown(0.5f, 0.25f);
        if (killed && onPlayer)
        {
            store.WitchTime = 0f;
            store.SlowDown(1.4f, 0.2f);
            store.AddCue(new Cue { Kind = CueKind.PlayerDown, Subject = hit.Victim, Position = body.Position });
        }
    }

    private void Blocked(in HitEvent hit, ref ActionState action, ref Vitals vitals, ref LocalClock clock, bool attackerAlive)
    {
        var world = store.World;
        var settings = store.Settings;
        var parried = action.Time <= settings.ParryWindow;
        var kind = parried ? CueKind.Parry : CueKind.Block;
        if (settings.HitStop)
            clock.Freeze = parried ? 0.1f : 0.05f;
        if (parried)
        {
            // Each good parry opens the window for the next, so a flurry can be parried on its rhythm.
            action.Time = 0f;
            Gain(hit.Victim, 1f);
            store.SlowDown(0.22f, 0.3f);
            vitals.Mercy = 0.15f;
        }
        else
        {
            vitals.Health = MathF.Max(1f, vitals.Health - hit.Profile.Damage * settings.BlockLeak);
            vitals.SinceHit = 0f;
            world.Get<Knockback>(hit.Victim).Velocity = CombatStore.Flat(hit.Direction) * 3f;
        }
        if (attackerAlive && !hit.Profile.Ranged)
        {
            ref var theirs = ref world.Get<ActionState>(hit.Attacker);
            if (settings.HitStop)
                world.Get<LocalClock>(hit.Attacker).Freeze = clock.Freeze;
            if (parried)
            {
                ActionSystem.Stagger(ref theirs, settings.ParriedStagger);
                world.Get<Knockback>(hit.Attacker).Velocity = -CombatStore.Flat(hit.Direction) * 4f;
                ref var parriedVitals = ref world.Get<Vitals>(hit.Attacker);
                parriedVitals.Poise = MathF.Min(parriedVitals.Poise, 1f);
                parriedVitals.Open = settings.ParriedStagger;
            }
        }
        store.AddCue(new Cue
        {
            Kind = kind, Subject = hit.Victim, Position = hit.Point, Direction = hit.Direction, Swing = hit.Swing,
            Trauma = parried ? 0.35f : 0.22f, OnPlayer = world.Get<Fighter>(hit.Victim).Side == 0,
        });
    }

    private void Gain(Entity entity, float amount)
    {
        if (amount <= 0f || !store.World.Has<Energy>(entity))
            return;
        ref var energy = ref store.World.Get<Energy>(entity);
        energy.Value = MathF.Min(energy.Max, energy.Value + amount);
    }
}
