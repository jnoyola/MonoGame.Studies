using Arch.Core;
using Microsoft.Xna.Framework;
using Study5.Game.Characters;
using Study5.Game.Physics;

namespace Study5.Game.Combat.Systems;

/// <summary>
/// Finds what weapons and shockwaves touch. While a move is active, the weapon is swept from where it was
/// last step to where it is now, in a few slices, against each enemy's body as an upright capsule: a fast
/// swing can't pass through someone between steps (the sweeps of For Honor and Unreal's trace notifies,
/// where a single overlap test per frame would miss).
/// </summary>
public sealed class HitDetectionSystem(CombatStore store)
{
    private const int Slices = 4;

    public void Step()
    {
        var world = store.World;
        for (int i = 0; i < store.FighterCount; ++i)
        {
            var entity = store.Fighters[i];
            ref var action = ref world.Get<ActionState>(entity);
            if (action.Kind != ActionKind.Attack || action.Move is not { } move || world.Get<LocalClock>(entity).Dt <= 0f)
                continue;
            ref var body = ref world.Get<CharacterBody>(entity);
            var fighter = world.Get<Fighter>(entity);

            if (move.ActiveEnd > 0f && action.Time > move.ActiveStart && action.PreviousTime < move.ActiveEnd)
                Sweep(entity, ref action, move, in body, in world.Get<PreviousBody>(entity).Value, in fighter);
            if (move.ShockAt >= 0f && !action.ShockDone && action.Time >= move.ShockAt)
            {
                action.ShockDone = true;
                Shock(entity, ref action, move, in body, in fighter);
            }
        }
    }

    private void Sweep(Entity attacker, ref ActionState action, MoveDefinition move, in CharacterBody body, in CharacterBody previous, in Fighter fighter)
    {
        var definition = fighter.Definition;
        for (int v = 0; v < store.FighterCount; ++v)
        {
            var victim = store.Fighters[v];
            var other = store.World.Get<Fighter>(victim);
            if (other.Side == fighter.Side || action.AlreadyHit(victim))
                continue;
            var stands = Stands(victim);
            var reach = (1.2f + definition.WeaponLength) * definition.Scale + other.Definition.HurtRadius + move.Thickness;
            if (Vector3.DistanceSquared(stands, body.Position) > reach * reach + 4f)
                continue;
            var radius = other.Definition.HurtRadius;
            var foot = stands + Vector3.Up * radius;
            var head = stands + Vector3.Up * (other.Definition.Movement.Height - radius);

            var lastTip = Vector3.Zero;
            for (int s = 0; s <= Slices; ++s)
            {
                var t = s / (float)Slices;
                var pose = WeaponPose.Blend(in action.PreviousPose, in action.Pose, t);
                pose.InWorld(Vector3.Lerp(previous.Position, body.Position, t), previous.Yaw + MathHelper.WrapAngle(body.Yaw - previous.Yaw) * t,
                    definition.Scale, definition.WeaponLength, out var grip, out var tip);
                // From near the attacker's body: someone pressed up close is inside the weapon's reach, not
                // safe behind it.
                var root = new Vector3((grip.X + body.Position.X) * 0.5f, grip.Y, (grip.Z + body.Position.Z) * 0.5f);
                var distance = MathF.Sqrt(CollisionMath.ClosestSegmentSegment(root, tip, foot, head, out var onWeapon, out var onBody));
                var swing = s == 0 ? Vector3.Zero : tip - lastTip;
                lastTip = tip;
                if (distance > radius + move.Thickness * definition.Scale)
                    continue;

                action.AddHit(victim);
                var away = CombatStore.Flat(stands - body.Position);
                var along = away.LengthSquared() > 1e-4f ? Vector2.Normalize(away) : CombatStore.Heading(body.Yaw);
                // Mostly away from the attacker, partly the way the blade was going, so each swing throws
                // its own way.
                if (swing.LengthSquared() < 1e-8f)
                    swing = Vector3.Transform(Vector3.Backward, Quaternion.CreateFromAxisAngle(Vector3.Up, body.Yaw));
                swing.Normalize();
                var push = along + new Vector2(swing.X, swing.Z) * 0.6f;
                push = push.LengthSquared() > 1e-4f ? Vector2.Normalize(push) : along;
                var toWeapon = onWeapon - onBody;
                var surface = toWeapon.LengthSquared() > 1e-6f ? Vector3.Normalize(toWeapon) : -new Vector3(along.X, 0f, along.Y);
                store.AddHit(new HitEvent
                {
                    Attacker = attacker,
                    Victim = victim,
                    Profile = move.Hit,
                    Point = onBody + surface * (radius * 0.8f),
                    Direction = new Vector3(push.X, 0f, push.Y),
                    Swing = swing,
                    DamageScale = action.DamageScale,
                });
                break;
            }
        }
    }

    /// <summary>
    /// Where a fighter counts as standing. A dodge covers a metre and a half before the blow it answers
    /// arrives, so judged by the body alone a perfect dodge would be a miss and never be noticed; early in
    /// a dodge the blow is tested against the spot the fighter left. Nothing can hurt them there: the
    /// damage system finds them dodging. <b>Experimental</b>; the common way is a wider trigger volume.
    /// </summary>
    private Vector3 Stands(Entity victim)
    {
        ref var action = ref store.World.Get<ActionState>(victim);
        return action.Kind == ActionKind.Dodge && action.Time <= store.Settings.PerfectDodgeUntil
            ? action.DodgedFrom
            : store.World.Get<CharacterBody>(victim).Position;
    }

    private void Shock(Entity attacker, ref ActionState action, MoveDefinition move, in CharacterBody body, in Fighter fighter)
    {
        var ahead = CombatStore.Heading(body.Yaw) * (move.ShockAhead * fighter.Definition.Scale);
        var centre = body.Position + new Vector3(ahead.X, 0f, ahead.Y);
        // A charged blow shakes a wider circle.
        var radius = move.ShockRadius * (1f + 0.35f * MathF.Min(action.Charge, 1f));
        var byPlayer = store.IsPlayer(attacker);
        store.AddCue(new Cue
        {
            Kind = move.ShockAhead > 0f ? CueKind.Shock : CueKind.Nova,
            Position = centre, Amount = radius, Subject = attacker, ByPlayer = byPlayer,
            Trauma = byPlayer ? 0.35f : 0.3f,
        });
        for (int v = 0; v < store.FighterCount; ++v)
        {
            var victim = store.Fighters[v];
            var other = store.World.Get<Fighter>(victim);
            if (other.Side == fighter.Side || action.AlreadyHit(victim))
                continue;
            var stands = Stands(victim);
            var to = CombatStore.Flat(stands - centre);
            var distance = to.Length();
            if (distance > radius + other.Definition.HurtRadius)
                continue;
            action.AddHit(victim);   // the weapon, still falling, doesn't hit them again
            var direction = distance > 0.1f ? to / distance : CombatStore.Heading(body.Yaw);
            store.AddHit(new HitEvent
            {
                Attacker = attacker,
                Victim = victim,
                Profile = move.Shock ?? move.Hit,
                Point = stands + Vector3.Up * 0.7f,
                Direction = new Vector3(direction.X, 0f, direction.Y),
                Swing = Vector3.Normalize(new Vector3(direction.X, 0.8f, direction.Y)),
                DamageScale = action.DamageScale,
            });
        }
    }
}
