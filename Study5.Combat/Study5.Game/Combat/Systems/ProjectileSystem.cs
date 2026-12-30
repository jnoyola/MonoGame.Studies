using Arch.Core;
using Microsoft.Xna.Framework;
using Study5.Game.Characters;
using Study5.Game.Physics;

namespace Study5.Game.Combat.Systems;

/// <summary>Flies spells: homing on their target, stopping at walls, and reporting whom they meet.</summary>
public sealed class ProjectileSystem(CombatStore store, CollisionWorld collision)
{
    private readonly Entity[] _spent = new Entity[64];

    /// <summary>Makes entities of the spells cast this step; no query may be running.</summary>
    public void Launch()
    {
        for (int i = 0; i < store.ShotCount; ++i)
            store.World.Create(store.Shots[i]);
        store.ShotCount = 0;
    }

    /// <summary>Removes every spell in flight, for a restart.</summary>
    public void Clear()
    {
        store.ShotCount = 0;
        var count = 0;
        foreach (ref var chunk in store.World.Query(in store.Projectiles).GetChunkIterator())
        {
            for (int i = 0; i < chunk.Count && count < _spent.Length; ++i)
                _spent[count++] = chunk.Entity(i);
        }
        for (int i = 0; i < count; ++i)
            store.World.Destroy(_spent[i]);
    }

    public void Step(float dt)
    {
        var spent = 0;
        foreach (ref var chunk in store.World.Query(in store.Projectiles).GetChunkIterator())
        {
            var projectiles = chunk.GetSpan<Projectile>();
            for (int i = 0; i < chunk.Count; ++i)
            {
                ref var p = ref projectiles[i];
                var step = p.Side != Side.Hero && store.WitchTime > 0f ? dt * CombatStore.WitchRate : dt;
                if (!Fly(ref p, step) && spent < _spent.Length)
                    _spent[spent++] = chunk.Entity(i);
            }
        }
        for (int i = 0; i < spent; ++i)
            store.World.Destroy(_spent[i]);
    }

    private bool Fly(ref Projectile p, float dt)
    {
        p.PreviousPosition = p.Position;
        p.Age += dt;
        if (p.Age > p.Shot.Life)
            return false;

        if (p.HasTarget && store.IsAlive(p.Target))
        {
            var aim = store.World.Get<CharacterBody>(p.Target).Position + Vector3.Up * 1.1f - p.Position;
            var speed = p.Velocity.Length();
            var heading = p.Velocity / speed;
            // Once past its target it flies on: a bolt that turns back can't be dodged.
            if (aim.LengthSquared() > 0.01f && Vector3.Dot(aim, heading) > 0f)
            {
                aim.Normalize();
                var angle = MathF.Acos(MathHelper.Clamp(Vector3.Dot(heading, aim), -1f, 1f));
                if (angle > 1e-4f)
                    p.Velocity = WeaponPose.TurnToward(heading, aim, MathF.Min(1f, p.Shot.Homing * dt / angle)) * speed;
            }
        }
        var move = p.Velocity * dt;
        var length = move.Length();
        if (length > 1e-5f && collision.Raycast(p.Position, move / length, length + p.Shot.Radius, out var wall))
        {
            store.AddCue(new Cue { Kind = CueKind.BoltHit, Position = wall.Point + wall.Normal * 0.05f, Direction = wall.Normal, ByPlayer = store.IsPlayer(p.Owner), Trauma = 0.1f });
            return false;
        }
        p.Position += move;

        for (int v = 0; v < store.FighterCount; ++v)
        {
            var victim = store.Fighters[v];
            var other = store.World.Get<Fighter>(victim);
            if (other.Side == p.Side)
                continue;
            var stands = store.World.Get<CharacterBody>(victim).Position;
            var radius = other.Definition.HurtRadius;
            var distance = MathF.Sqrt(CollisionMath.ClosestSegmentSegment(p.PreviousPosition, p.Position, stands + Vector3.Up * radius,
                stands + Vector3.Up * (other.Definition.Movement.Height - radius), out var onPath, out _));
            if (distance > radius + p.Shot.Radius)
                continue;
            var push = CombatStore.Flat(p.Velocity);
            push = push.LengthSquared() > 1e-4f ? Vector2.Normalize(push) : Vector2.UnitY;
            store.AddHit(new HitEvent
            {
                Attacker = p.Owner,
                Victim = victim,
                Profile = p.Move.Hit,
                Point = onPath,
                Direction = new Vector3(push.X, 0f, push.Y),
                Swing = Vector3.Normalize(p.Velocity),
                DamageScale = 1f,
            });
            store.AddCue(new Cue { Kind = CueKind.BoltHit, Position = onPath, Direction = -Vector3.Normalize(p.Velocity), ByPlayer = store.IsPlayer(p.Owner) });
            return false;
        }
        return true;
    }
}
