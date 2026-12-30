using Arch.Core;
using Microsoft.Xna.Framework;
using Study5.Game.Characters;
using Study5.Game.Combat.Systems;
using Study5.Game.Presentation;

namespace Study5.Game.Combat;

/// <summary>Makes and removes fighter entities. Call only between queries: these move entities about in memory.</summary>
public sealed class FighterFactory(CombatStore store, VisualPool visuals)
{
    private int _seed;

    public Entity CreatePlayer(Vector3 position, float yaw)
    {
        var definition = Roster.Hero;
        var body = CharacterBody.At(position, yaw);
        store.Player = store.World.Create(
            new Fighter { Definition = definition, Side = Side.Hero },
            new ActionState { Pose = definition.Guard, PreviousPose = definition.Guard, From = definition.Guard },
            new FighterIntent(), body, new PreviousBody { Value = body }, new CharacterCommand(), new LocalClock(),
            new Vitals { Health = definition.Health, MaxHealth = definition.Health, Poise = definition.Poise, MaxPoise = definition.Poise },
            new Knockback(), new Energy { Value = 1f, Max = 3f }, new LockOn(), new PlayerControlled(),
            new Visual { Data = visuals.Take(definition) });
        return store.Player;
    }

    public Entity CreateEnemy(FighterDefinition definition, Vector3 position, float yaw, bool idle = false)
    {
        var random = new XorShiftRandom(++_seed);
        var body = CharacterBody.At(position, yaw);
        var entity = store.World.Create(
            new Fighter { Definition = definition, Side = Side.Enemy },
            new ActionState { Pose = definition.Guard, PreviousPose = definition.Guard, From = definition.Guard },
            new FighterIntent(), body, new PreviousBody { Value = body }, new CharacterCommand(), new LocalClock(),
            new Vitals { Health = definition.Health, MaxHealth = definition.Health, Poise = definition.Poise, MaxPoise = definition.Poise, Mercy = 0.5f },
            new Knockback(),
            new EnemyBrain
            {
                State = idle ? BrainState.Idle : BrainState.Waiting,
                Rest = 0.8f + random.NextSingle() * 1.5f,
                Random = random,
            },
            new Visual { Data = visuals.Take(definition) });
        store.AddCue(new Cue { Kind = CueKind.Spawn, Subject = entity, Position = position });
        return entity;
    }

    /// <summary>
    /// Makes, kills and removes a crowd before the first fight, so Arch has its storage for every kind of
    /// entity there will be, the fallen included, and nothing is allocated when the first one dies.
    /// </summary>
    public void Warm(int count)
    {
        var made = new Entity[count];
        for (int i = 0; i < count; ++i)
            made[i] = i == 0 ? CreatePlayer(Vector3.Zero, 0f) : CreateEnemy(Roster.Raider, Vector3.Zero, 0f);
        foreach (var entity in made)
            store.World.Add(entity, new Dead());
        foreach (var entity in made)
            Remove(entity);
        for (int i = 0; i < count; ++i)
            made[i] = store.World.Create(new Projectile());
        foreach (var entity in made)
            store.World.Destroy(entity);
        store.CueCount = 0;
        Array.Clear(store.Tally);
        ResetSeeds();
    }

    public void Remove(Entity entity)
    {
        visuals.Return(store.World.Get<Visual>(entity).Data);
        store.World.Destroy(entity);
    }

    /// <summary>Starts the brains' random sequences over, so a restarted fight plays out the same from the same input.</summary>
    public void ResetSeeds() => _seed = 0;
}
